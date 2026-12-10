using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Weather.Core.Climate;

/// <summary>No ACIS station within the widest search meets <see cref="ClimateStations"/>' rule.</summary>
public sealed class NoClimateStationException() : Exception("No active climate station with normals and 30 years of records is nearby.");

/// <summary>
/// Chooses one ACIS station for a location, shared by the forecast table's averages and the almanac so they
/// always agree. Every station must still report and have normals, so a closed station such as Brunswick
/// is never used. The nearest official NWS climate site (see <see cref="IsOfficial"/>) within
/// <see cref="OfficialMaxMiles"/> wins, because co-op sites can run colder or warmer than the records the
/// NWS reports (Durham's December lows were 5° below Portland's). Without one, it's the nearest station
/// with at least <see cref="MinimumRecordYears"/> years of records.
/// </summary>
public sealed class ClimateStations(IHttpClientFactory httpClientFactory, WeatherCache cache, IOptions<WeatherOptions> options)
{
    public const int MinimumRecordYears = 30;
    public const int OfficialRecordYears = 50;
    public const double OfficialMaxMiles = 40;

    // Co-op observers can report a few days late, so a station this recent still counts as active.
    private const int ActiveWithinDays = 7;

    private static readonly double[] SearchRadiiDegrees = [0.3, 0.75, 1.5, 3];
    private static readonly TimeSpan StationCacheDuration = TimeSpan.FromDays(30);

    // Having no station rarely changes, so the four searches aren't repeated every few minutes.
    private static readonly TimeSpan NoStationCacheDuration = TimeSpan.FromDays(1);

    /// <exception cref="NoClimateStationException">No suitable station is nearby.</exception>
    internal async Task<AcisStation> FindAsync(double latitude, double longitude, DateOnly today)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"climate-station:{latitude:F3},{longitude:F3}");
        var station = await cache.GetOrCreateAsync<AcisStation?>(key, async () =>
        {
            var found = await Acis.WithTimeoutAsync(
                TimeSpan.FromSeconds(options.Value.SourceTimeoutSeconds),
                token => SearchAsync(latitude, longitude, today, token));
            return (found, found is null ? NoStationCacheDuration : StationCacheDuration);
        });

        return station ?? throw new NoClimateStationException();
    }

    private async Task<AcisStation?> SearchAsync(double latitude, double longitude, DateOnly today, CancellationToken cancellationToken)
    {
        var yesterday = Acis.Date(today.AddDays(-1));
        AcisStation? fallback = null;

        // A degree of longitude is shorter than one of latitude, so each box is widened east and west to
        // reach as many miles as it does north and south. Then a box covers every station within
        // radius × MilesPerDegree, which the stop rule below relies on.
        var longitudeScale = 1 / Math.Cos(latitude * Math.PI / 180);
        foreach (var radius in SearchRadiiDegrees)
        {
            var longitudeRadius = radius * longitudeScale;
            var body = new JsonObject
            {
                ["bbox"] = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{longitude - longitudeRadius},{latitude - radius},{longitude + longitudeRadius},{latitude + radius}"),
                ["sdate"] = yesterday,
                ["edate"] = yesterday,
                ["elems"] = new JsonArray(
                    new JsonObject { ["name"] = "maxt" },
                    new JsonObject { ["name"] = "mint" },
                    Acis.NormalElement("maxt"),
                    Acis.NormalElement("mint")),
                ["meta"] = "name,sids,ll,valid_daterange",
            };

            using var document = await Acis.PostAsync(httpClientFactory, "MultiStnData", body, cancellationToken);
            var stations = document.RootElement.GetProperty("data").EnumerateArray()
                .Where(station => IsSuitable(station, today))
                .Select(station => (Station: Acis.ToStation(station), Official: IsOfficial(station, today)))
                .ToList();

            var official = stations
                .Where(candidate => candidate.Official
                    && Acis.DistanceMiles(latitude, longitude, candidate.Station) <= OfficialMaxMiles)
                .Select(candidate => candidate.Station)
                .MinBy(station => Acis.DistanceSquared(latitude, longitude, station));
            if (official is not null)
            {
                return official;
            }

            // The smallest search with any suitable station holds the nearest one.
            fallback ??= stations
                .Select(candidate => candidate.Station)
                .MinBy(station => Acis.DistanceSquared(latitude, longitude, station));

            // Once the search reaches past OfficialMaxMiles, a wider one can't find an official site in range.
            if (fallback is not null && radius * Acis.MilesPerDegree >= OfficialMaxMiles)
            {
                return fallback;
            }
        }

        return fallback;
    }

    // An official NWS climate site is a first-order station, which has a WBAN ID (ACIS type 1), such as
    // Portland Jetport. Its records must reach back OfficialRecordYears, which leaves out newer airport
    // stations such as Wiscasset's.
    internal static bool IsOfficial(JsonElement station, DateOnly today) =>
        station.GetProperty("meta").TryGetProperty("sids", out var sids)
        && sids.ValueKind == JsonValueKind.Array
        && sids.EnumerateArray().Any(sid => sid.GetString() is { } text && text.EndsWith(" 1", StringComparison.Ordinal))
        && HasRecords(station.GetProperty("meta"), today, OfficialRecordYears);

    // Normals come back in the data, and the measured highs' and lows' periods in valid_daterange.
    // Both normals are needed, so a station with only highs doesn't leave the lows unhighlighted.
    internal static bool IsSuitable(JsonElement station, DateOnly today)
    {
        var meta = station.GetProperty("meta");
        var data = station.GetProperty("data");
        if (!meta.TryGetProperty("ll", out _)
            || data.GetArrayLength() < 4 || !Acis.IsPresent(data[2]) || !Acis.IsPresent(data[3]))
        {
            return false;
        }

        return HasRecords(meta, today, MinimumRecordYears);
    }

    // The measured highs and lows (the first two valid_daterange entries) began at least `years` ago and
    // ran within the last ActiveWithinDays.
    private static bool HasRecords(JsonElement meta, DateOnly today, int years)
    {
        if (!meta.TryGetProperty("valid_daterange", out var ranges) || ranges.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var startedBy = today.AddYears(-years);
        var activeSince = today.AddDays(-ActiveWithinDays);
        return ranges.GetArrayLength() >= 2 && Enumerable.Range(0, 2).All(index =>
            ranges[index] is { ValueKind: JsonValueKind.Array } range && range.GetArrayLength() == 2
            && Acis.ParseDate(range[0]) is { } start && start <= startedBy
            && Acis.ParseDate(range[1]) is { } end && end >= activeSince);
    }
}
