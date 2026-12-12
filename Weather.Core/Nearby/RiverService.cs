using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Weather.Core.Models;
using Weather.Core.Station;

namespace Weather.Core.Nearby;

/// <summary>
/// River levels at the nearest NWS river gauges, from the National Water Prediction Service, which
/// needs no key. One call lists nearby gauges with their latest reading and flood category; flood
/// stages and the forecast crest are a call each per gauge. A failure hides the section.
/// </summary>
public sealed class RiverService(
    StationPlaces places,
    IHttpClientFactory httpClientFactory,
    WeatherCache cache,
    IOptions<WeatherOptions> options,
    TimeProvider timeProvider,
    ILogger<RiverService> logger)
{
    public const string Endpoint = "https://api.water.noaa.gov/nwps/v1/gauges";

    /// <summary>Further than this, a river probably isn't the one people nearby watch.</summary>
    public const double MaxMiles = 25;

    public const int MaxGauges = 3;

    private static readonly TimeSpan ListCacheDuration = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan StagesCacheDuration = TimeSpan.FromDays(30);
    private static readonly TimeSpan ForecastCacheDuration = TimeSpan.FromHours(1);

    /// <summary>Returns null when the ID is badly formed.</summary>
    public async Task<RiverReport?> GetAsync(string? stationId = null)
    {
        if (await places.FindAsync(stationId) is not { } place)
        {
            return null;
        }

        if (place.Location is not { } location)
        {
            return new RiverReport(place.Station.Name, place.Status, place.Message, []);
        }

        IReadOnlyList<Rivers.Listed> nearest;
        try
        {
            var json = await cache.GetOrCreateAsync(
                string.Create(CultureInfo.InvariantCulture, $"river-gauges:{location.Latitude:F4},{location.Longitude:F4}"),
                async () => (await GetStringAsync(ListUrl(location)), ListCacheDuration));
            nearest = Rivers.ReadNearest(json, location);
        }
        catch (Exception exception)
        {
            logger.LogWarning("River gauges for {Id} failed: {Error}", place.Station.Id, exception.GetType().Name);
            return new RiverReport(place.Station.Name, SourceStatus.Error, SourceFailure.Describe(exception), []);
        }

        var now = timeProvider.GetUtcNow();
        var gauges = await Task.WhenAll(nearest.Select(async gauge =>
        {
            // Stages and crests only add detail, so a gauge still shows its reading without them.
            var stages = await TryAsync(
                $"river-stages:{gauge.Id}",
                StagesCacheDuration,
                async () => Rivers.ReadStages(await GetStringAsync($"{Endpoint}/{Uri.EscapeDataString(gauge.Id)}")));
            var crest = gauge.HasForecast
                ? await TryAsync(
                    $"river-forecast:{gauge.Id}",
                    ForecastCacheDuration,
                    async () => Rivers.ReadForecast(await GetStringAsync($"{Endpoint}/{Uri.EscapeDataString(gauge.Id)}/stageflow/forecast")))
                : null;
            var future = crest?.Where(point => point.At > now).ToList() ?? [];
            var peak = Rivers.Highest(future);

            // A falling river's highest forecast point is below where it is now, which isn't a crest.
            if (peak is not null && !Rivers.Rises(peak, gauge))
            {
                peak = null;
            }
            return new RiverGauge(
                gauge.Id,
                gauge.Name,
                gauge.Miles,
                gauge.StageFt,
                gauge.FlowCfs,
                gauge.ObservedAt,
                gauge.Category,
                stages,
                peak is null ? null : peak with { Category = Rivers.CategoryOf(peak.StageFt, stages) });
        }));

        return new RiverReport(place.Station.Name, SourceStatus.Ok, null, gauges);
    }

    private static string ListUrl(GeoPoint location)
    {
        var latitude = MaxMiles / 69.0;
        var longitude = latitude / Math.Max(0.2, Math.Cos(location.Latitude * Math.PI / 180));
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Endpoint}?bbox.xmin={location.Longitude - longitude:F4}&bbox.ymin={location.Latitude - latitude:F4}&bbox.xmax={location.Longitude + longitude:F4}&bbox.ymax={location.Latitude + latitude:F4}&srid=EPSG_4326");
    }

    private async Task<T?> TryAsync<T>(string key, TimeSpan ttl, Func<Task<T>> fetch) where T : class
    {
        try
        {
            return await cache.GetOrCreateAsync(key, async () => (await fetch(), ttl));
        }
        catch (Exception exception)
        {
            logger.LogWarning("River detail {Key} failed: {Error}", key, exception.GetType().Name);
            return null;
        }
    }

    private async Task<string> GetStringAsync(string url)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.Value.SourceTimeoutSeconds));
        return await httpClientFactory.CreateClient(WeatherHttp.ClientName).GetStringAsync(url, timeout.Token);
    }
}

public static class Rivers
{
    // NWPS marks missing values with -999 (and -9999 for flows).
    private const double Missing = -998;

    public sealed record Listed(string Id, string Name, double Miles, double? StageFt, double? FlowCfs, DateTimeOffset ObservedAt, string Category, bool HasForecast);

    /// <summary>
    /// The nearest river gauges with a current reading. Tide and coastal gauges (PEDTS starting HM, or
    /// "MLLW" in the name) are left out, because the almanac's tides cover them.
    /// </summary>
    public static IReadOnlyList<Listed> ReadNearest(string json, GeoPoint location)
    {
        using var document = JsonDocument.Parse(json);
        var gauges = new List<Listed>();
        foreach (var gauge in document.RootElement.GetProperty("gauges").EnumerateArray())
        {
            var id = Text(gauge, "lid");
            var name = Text(gauge, "name");
            var observedCode = gauge.TryGetProperty("pedts", out var pedts) ? Text(pedts, "observed") ?? "" : "";
            if (id is null || name is null
                || observedCode.StartsWith("HM", StringComparison.OrdinalIgnoreCase)
                || name.Contains("MLLW", StringComparison.OrdinalIgnoreCase)
                || Number(gauge, "latitude") is not { } latitude
                || Number(gauge, "longitude") is not { } longitude
                || !gauge.TryGetProperty("status", out var status)
                || !status.TryGetProperty("observed", out var observed))
            {
                continue;
            }

            var category = Text(observed, "floodCategory") ?? "not_defined";
            var (stage, flow) = Reading(observed);
            if (category is "obs_not_current" or "out_of_service"
                || (stage is null && flow is null)
                || !DateTimeOffset.TryParse(Text(observed, "validTime"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var observedAt))
            {
                continue;
            }

            var miles = GeoDistance.Miles(location.Latitude, location.Longitude, latitude, longitude);
            if (miles > RiverService.MaxMiles)
            {
                continue;
            }

            var hasForecast = status.TryGetProperty("forecast", out var forecast) && Number(forecast, "primary") is not null;
            gauges.Add(new Listed(id, name, Math.Round(miles, 1), stage, flow, observedAt, category, hasForecast));
        }

        return gauges.OrderBy(gauge => gauge.Miles).Take(RiverService.MaxGauges).ToList();
    }

    /// <summary>Flood stages from a gauge's detail, in feet.</summary>
    public static RiverStages ReadStages(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!root.TryGetProperty("flood", out var flood) || !flood.TryGetProperty("categories", out var categories))
        {
            return new RiverStages(null, null, null, null);
        }

        double? Stage(string name) => categories.TryGetProperty(name, out var category) ? Number(category, "stage") : null;
        return new RiverStages(Stage("action"), Stage("minor"), Stage("moderate"), Stage("major"));
    }

    /// <summary>The forecast's points, stage in feet or flow in cfs (NWPS gives flows in kcfs).</summary>
    public static IReadOnlyList<RiverCrest> ReadForecast(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var stageIsPrimary = string.Equals(Text(root, "primaryUnits"), "ft", StringComparison.OrdinalIgnoreCase);
        var flowUnits = stageIsPrimary ? Text(root, "secondaryUnits") : Text(root, "primaryUnits");
        var points = new List<RiverCrest>();
        foreach (var point in root.GetProperty("data").EnumerateArray())
        {
            if (!DateTimeOffset.TryParse(Text(point, "validTime"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
            {
                continue;
            }

            var stage = stageIsPrimary ? Number(point, "primary") : null;
            var flow = Cfs(stageIsPrimary ? Number(point, "secondary") : Number(point, "primary"), flowUnits);
            if (stage is not null || flow is not null)
            {
                points.Add(new RiverCrest(stage, flow, at, null));
            }
        }

        return points;
    }

    /// <summary>
    /// The highest forecast point, by stage when any point has one, otherwise by flow, so feet and cubic feet a second are
    /// never ranked against each other. Null when no point has the measure used.
    /// </summary>
    public static RiverCrest? Highest(IReadOnlyList<RiverCrest> points) =>
        points.Any(point => point.StageFt is not null)
            ? points.Where(point => point.StageFt is not null).MaxBy(point => point.StageFt)
            : points.Where(point => point.FlowCfs is not null).MaxBy(point => point.FlowCfs);

    /// <summary>Whether a forecast point is above the gauge's latest reading, by stage where both have one.</summary>
    public static bool Rises(RiverCrest point, Listed gauge) =>
        point.StageFt is { } stage && gauge.StageFt is { } now ? stage > now
        : point.FlowCfs is { } flow && gauge.FlowCfs is { } current ? flow > current
        : true;

    /// <summary>A stage's flood category against the gauge's stages, decided here like all highlighting.</summary>
    public static string? CategoryOf(double? stage, RiverStages? stages)
    {
        if (stage is not { } value || stages is null)
        {
            return null;
        }

        return stages.Major <= value ? "major"
            : stages.Moderate <= value ? "moderate"
            : stages.Minor <= value ? "minor"
            : stages.Action <= value ? "action"
            : stages.Minor is null && stages.Action is null ? "not_defined"
            : "no_flooding";
    }

    private static (double? Stage, double? Flow) Reading(JsonElement observed)
    {
        var primary = Number(observed, "primary");
        var primaryUnit = Text(observed, "primaryUnit");
        var secondary = Number(observed, "secondary");
        var secondaryUnit = Text(observed, "secondaryUnit");
        return string.Equals(primaryUnit, "ft", StringComparison.OrdinalIgnoreCase)
            ? (primary, Cfs(secondary, secondaryUnit))
            : (null, Cfs(primary, primaryUnit));
    }

    private static double? Cfs(double? value, string? unit) => value is not { } flow ? null
        : string.Equals(unit, "kcfs", StringComparison.OrdinalIgnoreCase) ? Math.Round(flow * 1000)
        : string.Equals(unit, "cfs", StringComparison.OrdinalIgnoreCase) ? Math.Round(flow)
        : null;

    private static double? Number(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.GetDouble() > Missing ? value.GetDouble() : null;

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
