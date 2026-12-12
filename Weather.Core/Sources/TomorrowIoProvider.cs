using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Weather.Core.Models;

namespace Weather.Core.Sources;

/// <summary>
/// Tomorrow.io's forecast: 120 hours. Each hour's amounts cover the hour starting at its time: live, they were
/// non-zero exactly in the hours whose own rain rate was (checked on 2026-12-12), and they're per hour, not running. Snow is <c>snowAccumulation</c> (depth); water is rain plus the liquid equivalent of snow, sleet and
/// ice, since rain alone would drop a snowstorm's water.
/// </summary>
public sealed class TomorrowIoProvider(
    IHttpClientFactory httpClientFactory,
    WeatherCache cache,
    IOptions<WeatherOptions> options) : IStepProvider
{
    public const string Endpoint = "https://api.tomorrow.io/v4/weather/forecast";

    private static readonly string[] WaterFields = ["rainAccumulation", "snowAccumulationLwe", "sleetAccumulationLwe", "iceAccumulationLwe"];

    public ColumnDescriptor Column => SourceColumns.TomorrowIo;

    public TimeSpan CacheDuration => TimeSpan.FromMinutes(Math.Max(1, options.Value.TomorrowIo.CacheMinutes));

    public IReadOnlyList<string> Views { get; } = [StormViews.Snow, StormViews.Rain, StormViews.Wind];

    public string? MissingSetup => ProviderOptions.KeyMissing(options, settings => settings.TomorrowIo);

    public bool AppliesTo(ForecastLocation location) => true;

    // The key is in the query string, which is why the weather client doesn't log URLs.
    public Task<IReadOnlyList<ForecastStep>> GetStepsAsync(ForecastLocation location, CancellationToken cancellationToken) =>
        StepCache.GetAsync(cache, this, location, async () =>
        {
            var url = string.Create(
                CultureInfo.InvariantCulture,
                $"{Endpoint}?location={location.Latitude:0.####},{location.Longitude:0.####}&timesteps=1h&units=imperial&apikey={Uri.EscapeDataString(options.Value.TomorrowIo.ApiKey!)}");
            return Read(await Gzip.GetStringAsync(httpClientFactory, url, cancellationToken));
        });

    public static IReadOnlyList<ForecastStep> Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        var steps = new List<ForecastStep>();
        foreach (var hour in document.RootElement.GetProperty("timelines").GetProperty("hourly").EnumerateArray())
        {
            var time = DateTimeOffset.Parse(hour.GetProperty("time").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            var values = hour.GetProperty("values");
            var temperature = Number(values, "temperature");
            var water = WaterFields.Select(field => Number(values, field)).Where(value => value is not null).ToList();
            steps.Add(new ForecastStep(
                time,
                time.AddHours(1),
                temperature,
                temperature,
                Number(values, "snowAccumulation"),
                water.Count == 0 ? null : water.Sum(),
                Number(values, "windGust")));
        }

        return steps;
    }

    private static double? Number(JsonElement data, string name) =>
        data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;
}
