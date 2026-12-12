using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Weather.Core.Models;
using Weather.Core.Sources;
using Weather.Core.Station;

namespace Weather.Core.Nearby;

/// <summary>
/// Rain or snow in the next hour, from Open-Meteo's 15-minute forecast (HRRR's own 15-minute steps in
/// the US). It only adds detail, so a failure hides it.
/// </summary>
public sealed class NowcastService(
    StationPlaces places,
    IHttpClientFactory httpClientFactory,
    WeatherCache cache,
    TimeProvider timeProvider,
    ILogger<NowcastService> logger)
{
    // Each step's value is the 15 minutes before its time, and HRRR runs every 15 minutes.
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(15);

    /// <summary>Returns null when the ID is badly formed.</summary>
    public async Task<NowcastReport?> GetAsync(string? stationId = null)
    {
        if (await places.FindAsync(stationId) is not { } place)
        {
            return null;
        }

        if (place.Location is not { } location)
        {
            return new NowcastReport(place.Station.Name, place.Status, place.Message, Nowcast.None, null, null, null);
        }

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var url = string.Create(
                CultureInfo.InvariantCulture,
                $"{OpenMeteoSource.ForecastEndpoint}?latitude={location.Latitude:F4}&longitude={location.Longitude:F4}&minutely_15=precipitation,snowfall&forecast_minutely_15=8&past_minutely_15=1&timezone=auto&precipitation_unit=inch");
            var json = await OpenMeteoRequests.GetSharedAsync(
                httpClientFactory,
                cache,
                string.Create(CultureInfo.InvariantCulture, $"nowcast:{location.Latitude:F4},{location.Longitude:F4}"),
                url,
                CacheDuration,
                timeout.Token);

            // The summary is worked out on each request, so a cached forecast never says "starting" for a time that's passed.
            using var document = JsonDocument.Parse(json);
            var (kind, precipitation, intensity, at) = Nowcast.Summarise(document.RootElement, timeProvider.GetUtcNow());
            return new NowcastReport(place.Station.Name, SourceStatus.Ok, null, kind, precipitation, intensity, at);
        }
        catch (Exception exception)
        {
            logger.LogWarning("Nowcast for {Id} failed: {Error}", place.Station.Id, exception.GetType().Name);
            return new NowcastReport(place.Station.Name, SourceStatus.Error, SourceFailure.Describe(exception), Nowcast.None, null, null, null);
        }
    }
}

public static class Nowcast
{
    public const string None = "None";
    public const string Starting = "Starting";
    public const string Stopping = "Stopping";
    public const string Continuing = "Continuing";

    // 0.1 mm in 15 minutes; anything less is a trace the model spreads about.
    private const double WetInches = 0.004;
    private static readonly TimeSpan Step = TimeSpan.FromMinutes(15);

    // The step now falls in, then the next hour.
    private const int StepsAhead = 5;

    /// <summary>What the next hour holds. Times are local with the response's offset.</summary>
    public static (string Kind, string? Precipitation, string? Intensity, string? At) Summarise(JsonElement root, DateTimeOffset now)
    {
        var offset = TimeSpan.FromSeconds(root.GetProperty("utc_offset_seconds").GetInt32());
        var minutely = root.GetProperty("minutely_15");
        var times = minutely.GetProperty("time");
        var rain = minutely.GetProperty("precipitation");
        var snow = minutely.TryGetProperty("snowfall", out var snowfall) ? snowfall : default;

        var steps = new List<(DateTimeOffset End, double Water, double Snow)>();
        for (var i = 0; i < times.GetArrayLength() && i < rain.GetArrayLength(); i++)
        {
            var end = new DateTimeOffset(DateTime.ParseExact(times[i].GetString()!, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture), offset);
            if (end > now && rain[i].ValueKind == JsonValueKind.Number)
            {
                var snowInches = snow.ValueKind == JsonValueKind.Array && i < snow.GetArrayLength() && snow[i].ValueKind == JsonValueKind.Number
                    ? snow[i].GetDouble()
                    : 0;
                steps.Add((end, rain[i].GetDouble(), snowInches));
            }
        }

        steps = steps.OrderBy(step => step.End).Take(StepsAhead).ToList();
        var wet = steps.Where(step => step.Water >= WetInches).ToList();
        if (steps.Count < 2 || wet.Count == 0)
        {
            return (None, null, null, null);
        }

        var (precipitation, intensity) = Describe(wet);
        var firstWet = steps.FindIndex(step => step.Water >= WetInches);
        if (firstWet > 0)
        {
            return (Starting, precipitation, intensity, Text(steps[firstWet].End - Step));
        }

        var firstDry = steps.FindIndex(step => step.Water < WetInches);
        return firstDry < 0
            ? (Continuing, precipitation, intensity, null)
            : (Stopping, precipitation, intensity, Text(steps[firstDry].End - Step));
    }

    // Snow depth runs about ten times its water, so mostly-snow steps are snow and a little is a mix.
    // Rates use the Storm Forecast's bands: rain light under 0.1 in/hr and heavy from 0.3, snow light under 0.25 and heavy from 1.
    private static (string Precipitation, string Intensity) Describe(List<(DateTimeOffset End, double Water, double Snow)> wet)
    {
        var water = wet.Sum(step => step.Water);
        var snow = wet.Sum(step => step.Snow);
        var kind = snow >= water * 5 ? "Snow" : snow > 0 ? "Mixed" : "Rain";

        var hourly = kind == "Snow" ? wet.Max(step => step.Snow) * 4 : wet.Max(step => step.Water) * 4;
        var (light, heavy) = kind == "Snow" ? (0.25, 1.0) : (0.1, 0.3);
        var intensity = hourly < light ? "Light" : hourly >= heavy ? "Heavy" : "Moderate";
        return (kind, intensity);
    }

    private static string Text(DateTimeOffset time) => time.ToString("yyyy-MM-dd'T'HH:mmzzz", CultureInfo.InvariantCulture);
}
