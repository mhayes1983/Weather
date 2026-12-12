using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Weather.Core.Models;

namespace Weather.Core.Sources;

public sealed class OpenMeteoSource(
    ColumnDescriptor column,
    string model,
    string endpoint,
    IReadOnlyList<string> endpointModels,
    IHttpClientFactory httpClientFactory,
    WeatherCache cache,
    IOptions<WeatherOptions> options,
    TimeProvider timeProvider) : IForecastSource
{
    public const string ForecastEndpoint = "https://api.open-meteo.com/v1/forecast";
    public const string EnsembleEndpoint = "https://ensemble-api.open-meteo.com/v1/ensemble";

    public ColumnDescriptor Column => column;

    public TimeSpan CacheDuration => TimeSpan.FromMinutes(options.Value.FreeSourceCacheMinutes);

    public bool AppliesTo(ForecastLocation location) => true;

    public async Task<SourceResult> GetDailyTemperaturesAsync(ForecastLocation location, CancellationToken cancellationToken)
    {
        // The day before is included so today's morning low has its evening hours. Every model on this
        // endpoint comes back in one shared response, each as temperature_2m_{model}.
        var url = string.Create(
            CultureInfo.InvariantCulture,
            $"{endpoint}?latitude={location.Latitude}&longitude={location.Longitude}&hourly=temperature_2m&temperature_unit=fahrenheit&timezone={Uri.EscapeDataString(location.TimeZoneId)}&past_days=1&forecast_days={options.Value.ForecastDays}&models={string.Join(',', endpointModels)}");

        var json = await OpenMeteoRequests.GetSharedAsync(
            httpClientFactory, cache, $"om-temperature:{endpoint}:{location.Zip}", url, CacheDuration, cancellationToken);
        using var document = JsonDocument.Parse(json);

        // With one model, the series is just temperature_2m.
        var hourly = document.RootElement.GetProperty("hourly");
        var times = hourly.GetProperty("time");
        var values = hourly.TryGetProperty($"temperature_2m_{model}", out var series) ? series : hourly.GetProperty("temperature_2m");

        // Models that end before the requested range return null for the remaining hours.
        var temperatures = new Dictionary<DateTime, (double Low, double High)?>();
        for (var i = 0; i < times.GetArrayLength(); i++)
        {
            var time = DateTime.ParseExact(times[i].GetString()!, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
            temperatures[time] = values[i].ValueKind == JsonValueKind.Number ? (values[i].GetDouble(), values[i].GetDouble()) : null;
        }

        return SourceResult.Ok(HourlyWindows.Daily(temperatures), timeProvider.GetUtcNow());
    }
}
