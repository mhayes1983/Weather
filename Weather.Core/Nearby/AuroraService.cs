using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Weather.Core.Models;
using Weather.Core.Station;

namespace Weather.Core.Nearby;

/// <summary>
/// Whether the aurora might be seen tonight, from NOAA SWPC's 3-day Kp forecast and its OVATION
/// model of the next hour. Both are shared by every station, and a failure hides the line.
/// </summary>
public sealed class AuroraService(
    StationPlaces places,
    IHttpClientFactory httpClientFactory,
    WeatherCache cache,
    IOptions<WeatherOptions> options,
    TimeProvider timeProvider,
    ILogger<AuroraService> logger)
{
    public const string KpEndpoint = "https://services.swpc.noaa.gov/products/noaa-planetary-k-index-forecast.json";
    public const string OvationEndpoint = "https://services.swpc.noaa.gov/json/ovation_aurora_latest.json";

    // OVATION updates every 5 minutes and the Kp forecast a few times a day; both are about 1 MB together.
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);

    /// <summary>Returns null when the ID is badly formed.</summary>
    public async Task<AuroraReport?> GetAsync(string? stationId = null)
    {
        if (await places.FindAsync(stationId) is not { } place)
        {
            return null;
        }

        if (place.Location is not { } location)
        {
            return new AuroraReport(place.Station.Name, place.Status, place.Message, null, null, false, false, null);
        }

        try
        {
            var timeout = TimeSpan.FromSeconds(options.Value.SourceTimeoutSeconds);
            var kpTask = cache.GetOrCreateAsync("aurora-kp", async () => (Aurora.ReadKp(await GetAsync(KpEndpoint, timeout)), CacheDuration));
            var gridTask = cache.GetOrCreateAsync("aurora-ovation", async () => (Aurora.ReadOvation(await GetAsync(OvationEndpoint, timeout)), CacheDuration));
            await Task.WhenAll(kpTask, gridTask);

            var now = timeProvider.GetUtcNow();
            var (start, end) = Aurora.Tonight(location, now);
            var tonightKp = Aurora.MaxKp(kpTask.Result, start, end);
            var needed = Aurora.KpNeeded(location);
            var night = now >= start && now < end;
            int? chance = night ? Aurora.ChanceInView(gridTask.Result, location) : null;
            var possible = tonightKp is { } kp && Math.Round(kp, MidpointRounding.AwayFromZero) >= needed;
            return new AuroraReport(place.Station.Name, SourceStatus.Ok, null, tonightKp, needed, possible, night, chance);
        }
        catch (Exception exception)
        {
            logger.LogWarning("Aurora for {Id} failed: {Error}", place.Station.Id, exception.GetType().Name);
            return new AuroraReport(place.Station.Name, SourceStatus.Error, SourceFailure.Describe(exception), null, null, false, false, null);
        }
    }

    private async Task<string> GetAsync(string url, TimeSpan timeout)
    {
        using var source = new CancellationTokenSource(timeout);
        return await httpClientFactory.CreateClient(WeatherHttp.ClientName).GetStringAsync(url, source.Token);
    }
}

/// <summary>A 3-hour Kp period starting at <c>Start</c> (UTC).</summary>
public sealed record KpPeriod(DateTimeOffset Start, double Kp);

public static class Aurora
{
    // The geomagnetic north pole, IGRF-14 for 2025. A dipole is close enough for a rough guide.
    private const double PoleLatitude = 80.8;
    private const double PoleLongitude = -72.7;

    // How far the chance in view looks poleward: an aurora 100 km up can be seen low in the sky
    // several hundred miles away.
    private const int ViewDegrees = 7;

    private static readonly TimeSpan KpPeriodLength = TimeSpan.FromHours(3);

    /// <summary>
    /// The Kp at which the aurora usually reaches the horizon at this magnetic latitude. The oval's
    /// edge sits near 66.5° minus 2° per Kp, and it can be seen about 4° beyond that.
    /// </summary>
    public static int KpNeeded(GeoPoint location)
    {
        var magnetic = Math.Abs(MagneticLatitude(location));
        return Math.Clamp((int)Math.Ceiling((62.5 - magnetic) / 2), 0, 9);
    }

    public static double MagneticLatitude(GeoPoint location)
    {
        static double Radians(double degrees) => degrees * Math.PI / 180;
        var sine = Math.Sin(Radians(location.Latitude)) * Math.Sin(Radians(PoleLatitude))
            + Math.Cos(Radians(location.Latitude)) * Math.Cos(Radians(PoleLatitude)) * Math.Cos(Radians(location.Longitude - PoleLongitude));
        return Math.Asin(sine) * 180 / Math.PI;
    }

    /// <summary>
    /// Tonight, 8pm to 4am local solar time: dark all year at US latitudes and around magnetic
    /// midnight, when the aurora is likeliest. Solar time needs only the longitude.
    /// </summary>
    public static (DateTimeOffset Start, DateTimeOffset End) Tonight(GeoPoint location, DateTimeOffset now)
    {
        var offset = TimeSpan.FromHours(location.Longitude / 15);
        var solar = now.UtcDateTime + offset;
        var evening = solar.Date.AddHours(solar.Hour < 4 ? -4 : 20);
        var start = new DateTimeOffset(evening - offset, TimeSpan.Zero);
        return (start, start.AddHours(8));
    }

    /// <summary>The highest Kp of any period overlapping the window, whether observed, estimated or predicted.</summary>
    public static double? MaxKp(IReadOnlyList<KpPeriod> periods, DateTimeOffset start, DateTimeOffset end)
    {
        var overlapping = periods.Where(period => period.Start < end && period.Start + KpPeriodLength > start).ToList();
        return overlapping.Count == 0 ? null : overlapping.Max(period => period.Kp);
    }

    /// <summary>The chance overhead, or low toward the pole within view, whichever is higher.</summary>
    public static int ChanceInView(byte[,] grid, GeoPoint location)
    {
        var poleward = location.Latitude >= 0 ? 1 : -1;
        var latitude = (int)Math.Round(location.Latitude);
        var longitude = (int)Math.Round(location.Longitude);
        var best = 0;
        for (var step = 0; step <= ViewDegrees; step++)
        {
            var row = Math.Clamp(latitude + step * poleward, -90, 90) + 90;
            for (var east = -3; east <= 3; east++)
            {
                var column = ((longitude + east) % 360 + 360) % 360;
                best = Math.Max(best, grid[column, row]);
            }
        }

        return best;
    }

    /// <summary>SWPC's Kp list: objects with time_tag (UTC) and kp.</summary>
    public static IReadOnlyList<KpPeriod> ReadKp(string json)
    {
        using var document = JsonDocument.Parse(json);
        var periods = new List<KpPeriod>();
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object
                && item.TryGetProperty("time_tag", out var tag) && tag.GetString() is { } text
                && item.TryGetProperty("kp", out var kp) && kp.ValueKind == JsonValueKind.Number
                && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var start))
            {
                periods.Add(new KpPeriod(new DateTimeOffset(start, TimeSpan.Zero), kp.GetDouble()));
            }
        }

        return periods.Count > 0 ? periods : throw new InvalidOperationException("SWPC returned no Kp forecast.");
    }

    /// <summary>OVATION's grid of [longitude 0–359, latitude -90–90, chance %].</summary>
    public static byte[,] ReadOvation(string json)
    {
        using var document = JsonDocument.Parse(json);
        var grid = new byte[360, 181];
        var count = 0;
        foreach (var point in document.RootElement.GetProperty("coordinates").EnumerateArray())
        {
            var longitude = (int)point[0].GetDouble();
            var latitude = (int)point[1].GetDouble();
            if (longitude is >= 0 and < 360 && latitude is >= -90 and <= 90)
            {
                grid[longitude, latitude + 90] = (byte)Math.Clamp(point[2].GetDouble(), 0, 100);
                count++;
            }
        }

        return count > 0 ? grid : throw new InvalidOperationException("SWPC returned no aurora grid.");
    }
}
