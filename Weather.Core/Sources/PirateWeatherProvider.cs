using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Weather.Core.Models;

namespace Weather.Core.Sources;

/// <summary>
/// Pirate Weather, a Dark Sky-style API: <c>extend=hourly</c> gives 168 hours. Its daily low is the night after the
/// date, so the columns use the hours and the shared windows instead. Each hour starts at its <c>time</c>; snow is
/// <c>snowAccumulation</c>, which only <c>version=2</c> returns, and water <c>precipIntensity</c>, which is always liquid
/// equivalent, over the hour.
/// </summary>
public sealed class PirateWeatherProvider(
    IHttpClientFactory httpClientFactory,
    WeatherCache cache,
    IOptions<WeatherOptions> options) : IStepProvider
{
    public const string Endpoint = "https://api.pirateweather.net/forecast";

    public ColumnDescriptor Column => SourceColumns.PirateWeather;

    public TimeSpan CacheDuration => TimeSpan.FromMinutes(Math.Max(1, options.Value.PirateWeather.CacheMinutes));

    public IReadOnlyList<string> Views { get; } = [StormViews.Snow, StormViews.Rain, StormViews.Wind];

    public string? MissingSetup => ProviderOptions.KeyMissing(options, settings => settings.PirateWeather);

    public bool AppliesTo(ForecastLocation location) => true;

    // The key is in the path, which is why the weather client doesn't log URLs.
    public Task<IReadOnlyList<ForecastStep>> GetStepsAsync(ForecastLocation location, CancellationToken cancellationToken) =>
        StepCache.GetAsync(cache, this, location, async () =>
        {
            var url = string.Create(
                CultureInfo.InvariantCulture,
                $"{Endpoint}/{Uri.EscapeDataString(options.Value.PirateWeather.ApiKey!)}/{location.Latitude:0.####},{location.Longitude:0.####}?units=us&extend=hourly&version=2&exclude=currently,minutely,daily,alerts,day_night");
            return Read(await httpClientFactory.CreateClient(WeatherHttp.ClientName).GetStringAsync(url, cancellationToken));
        });

    public static IReadOnlyList<ForecastStep> Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        var steps = new List<ForecastStep>();
        foreach (var hour in document.RootElement.GetProperty("hourly").GetProperty("data").EnumerateArray())
        {
            var start = DateTimeOffset.FromUnixTimeSeconds(hour.GetProperty("time").GetInt64());
            var temperature = Number(hour, "temperature");
            steps.Add(new ForecastStep(
                start,
                start.AddHours(1),
                temperature,
                temperature,
                Number(hour, "snowAccumulation"),
                Number(hour, "precipIntensity"),
                Number(hour, "windGust")));
        }

        return steps;
    }

    private static double? Number(JsonElement data, string name) =>
        data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;
}
