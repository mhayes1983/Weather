using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Weather.Core.Models;

namespace Weather.Core.Sources;

/// <summary>
/// Visual Crossing's Timeline API, which answers without a key: then it gives hours for 2 days and daily totals to
/// 15, so its temperature column has about 2 days (its daily highs and lows run midnight to midnight and aren't used).
/// A key gives hours for every day. Hourly amounts are read as the hour ending at their time, like its solar values;
/// days without hours give their totals and strongest gust as one step.
/// </summary>
public sealed class VisualCrossingProvider(
    IHttpClientFactory httpClientFactory,
    WeatherCache cache,
    IOptions<WeatherOptions> options) : IStepProvider
{
    public const string Endpoint = "https://weather.visualcrossing.com/VisualCrossingWebServices/rest/services/timeline";

    // Visual Crossing asks anonymous callers to label their integration; this names the app, never a person.
    private const string AppId = "weather-table";

    public ColumnDescriptor Column => SourceColumns.VisualCrossing;

    public TimeSpan CacheDuration => TimeSpan.FromMinutes(Math.Max(1, options.Value.VisualCrossing.CacheMinutes));

    public IReadOnlyList<string> Views { get; } = [StormViews.Snow, StormViews.Rain, StormViews.Wind];

    public string? MissingSetup => null;

    public bool AppliesTo(ForecastLocation location) => true;

    public Task<IReadOnlyList<ForecastStep>> GetStepsAsync(ForecastLocation location, CancellationToken cancellationToken) =>
        StepCache.GetAsync(cache, this, location, async () =>
        {
            var key = options.Value.VisualCrossing.ApiKey;
            var access = string.IsNullOrWhiteSpace(key) ? $"appid={AppId}" : $"key={Uri.EscapeDataString(key)}";
            var url = string.Create(
                CultureInfo.InvariantCulture,
                $"{Endpoint}/{location.Latitude:0.####},{location.Longitude:0.####}/next15days?unitGroup=us&include=days,hours&elements=datetime,datetimeEpoch,temp,precip,snow,windgust&contentType=json&{access}");

            // Anonymous requests are refused without gzip.
            return Read(await Gzip.GetStringAsync(httpClientFactory, url, cancellationToken));
        });

    public static IReadOnlyList<ForecastStep> Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        var days = document.RootElement.GetProperty("days").EnumerateArray().ToList();
        var steps = new List<ForecastStep>();
        for (var index = 0; index < days.Count; index++)
        {
            var day = days[index];
            if (day.TryGetProperty("hours", out var hours) && hours.ValueKind == JsonValueKind.Array && hours.GetArrayLength() > 0)
            {
                foreach (var hour in hours.EnumerateArray())
                {
                    var time = DateTimeOffset.FromUnixTimeSeconds(hour.GetProperty("datetimeEpoch").GetInt64());
                    if (Number(hour, "temp") is { } temperature)
                    {
                        steps.Add(new ForecastStep(time, time.AddHours(1), temperature, temperature));
                    }

                    steps.Add(new ForecastStep(
                        time.AddHours(-1), time, SnowInches: Number(hour, "snow"), WaterInches: Number(hour, "precip"), GustMph: Number(hour, "windgust")));
                }

                continue;
            }

            // A day's epoch is its local midnight, so it ends at the next day's, which also keeps clock changes right.
            var start = DateTimeOffset.FromUnixTimeSeconds(day.GetProperty("datetimeEpoch").GetInt64());
            var end = index + 1 < days.Count
                ? DateTimeOffset.FromUnixTimeSeconds(days[index + 1].GetProperty("datetimeEpoch").GetInt64())
                : start.AddDays(1);
            steps.Add(new ForecastStep(start, end, SnowInches: Number(day, "snow"), WaterInches: Number(day, "precip"), GustMph: Number(day, "windgust")));
        }

        return steps;
    }

    private static double? Number(JsonElement data, string name) =>
        data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;
}
