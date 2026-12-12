using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Weather.Core.Models;

namespace Weather.Core.Sources;

/// <summary>
/// MET Norway's Locationforecast <c>complete</c>: hourly for about 3 days, then 6-hour steps to about 9 days. The
/// 6-hour steps give their own minimum and maximum, which cover each of their hours, so the windows reach that far.
/// It has precipitation but no snow amount or gusts, so it gives the Rain view only. Live, the hourly steps end
/// exactly where the 6-hour ones begin (checked on 2026-12-12); a point inside a step already read is skipped, so
/// a change in spacing can't count rain twice.
/// </summary>
public sealed class MetNorwayProvider(
    IHttpClientFactory httpClientFactory,
    WeatherCache cache,
    IOptions<WeatherOptions> options) : IStepProvider
{
    public const string Endpoint = "https://api.met.no/weatherapi/locationforecast/2.0/complete";

    public ColumnDescriptor Column => SourceColumns.MetNorway;

    public TimeSpan CacheDuration => TimeSpan.FromMinutes(Math.Max(1, options.Value.MetNorway.CacheMinutes));

    public IReadOnlyList<string> Views { get; } = [StormViews.Rain];

    public string? MissingSetup => string.IsNullOrWhiteSpace(options.Value.MetNorway.UserAgent) ? "Needs setup" : null;

    public bool AppliesTo(ForecastLocation location) => true;

    public Task<IReadOnlyList<ForecastStep>> GetStepsAsync(ForecastLocation location, CancellationToken cancellationToken) =>
        StepCache.GetAsync(cache, this, location, async () =>
        {
            // MET asks for no more than 4 decimals, so its own cache can serve nearby requests.
            var url = string.Create(CultureInfo.InvariantCulture, $"{Endpoint}?lat={location.Latitude:0.####}&lon={location.Longitude:0.####}");
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            // MET asks for a contact such as an email, which isn't a strict User-Agent product token, so it isn't validated.
            request.Headers.TryAddWithoutValidation("User-Agent", options.Value.MetNorway.UserAgent);
            using var response = await httpClientFactory.CreateClient(WeatherHttp.ClientName).SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            return Read(await response.Content.ReadAsStringAsync(cancellationToken));
        });

    // Each time has its instant reading, and the next hour's or next 6 hours' summary. An hourly time's reading is
    // its hour's temperature; a 6-hour time's minimum and maximum cover its 6 hours. Amounts come from the same block.
    public static IReadOnlyList<ForecastStep> Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        var steps = new List<ForecastStep>();
        foreach (var entry in document.RootElement.GetProperty("properties").GetProperty("timeseries").EnumerateArray())
        {
            var start = DateTimeOffset.Parse(entry.GetProperty("time").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            if (steps.Count > 0 && start < steps[^1].End)
            {
                continue;
            }

            var data = entry.GetProperty("data");
            if (data.TryGetProperty("next_1_hours", out var hour))
            {
                var temperature = Number(data.GetProperty("instant").GetProperty("details"), "air_temperature") is { } celsius
                    ? Units.Fahrenheit(celsius)
                    : (double?)null;
                steps.Add(new ForecastStep(start, start.AddHours(1), temperature, temperature, WaterInches: Inches(hour)));
            }
            else if (data.TryGetProperty("next_6_hours", out var block))
            {
                var details = block.GetProperty("details");
                steps.Add(new ForecastStep(
                    start,
                    start.AddHours(6),
                    Number(details, "air_temperature_min") is { } min ? Units.Fahrenheit(min) : null,
                    Number(details, "air_temperature_max") is { } max ? Units.Fahrenheit(max) : null,
                    WaterInches: Inches(block)));
            }
        }

        return steps;
    }

    private static double? Inches(JsonElement block) =>
        block.TryGetProperty("details", out var details) && Number(details, "precipitation_amount") is { } millimetres
            ? millimetres / Units.MillimetresPerInch
            : null;

    private static double? Number(JsonElement data, string name) =>
        data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;
}
