using System.Globalization;
using System.IO.Compression;
using System.Net.Http.Headers;
using Microsoft.Extensions.Options;
using Weather.Core.Models;
using Weather.Core.Snow;

namespace Weather.Core.Sources;

/// <summary>
/// One stretch of a forecast, from <see cref="Start"/> to <see cref="End"/>: an hour, or a coarser step. The low and
/// high are the temperature range in it (both the reading for an hourly value), and the amounts are its totals:
/// snow as depth and water as all precipitation melted, rain plus snow, in inches. The gust is its strongest, in mph.
/// </summary>
public sealed record ForecastStep(
    DateTimeOffset Start,
    DateTimeOffset End,
    double? LowF = null,
    double? HighF = null,
    double? SnowInches = null,
    double? WaterInches = null,
    double? GustMph = null);

/// <summary>
/// A forecast service read once per location and shared by the Temperature Forecast column and the Storm Forecast
/// row, so both pages cost one call. Throws on failure, like the sources it feeds.
/// </summary>
public interface IStepProvider
{
    ColumnDescriptor Column { get; }

    TimeSpan CacheDuration { get; }

    /// <summary>The storm views it has data for. It has no snow depth, so never Depth.</summary>
    IReadOnlyList<string> Views { get; }

    /// <summary>"Needs key" or "Needs setup" while something it needs isn't set, otherwise null.</summary>
    string? MissingSetup { get; }

    bool AppliesTo(ForecastLocation location);

    Task<IReadOnlyList<ForecastStep>> GetStepsAsync(ForecastLocation location, CancellationToken cancellationToken);
}

/// <summary>Reads and caches one provider's steps per location, shared by both of its sources.</summary>
public static class StepCache
{
    public static Task<IReadOnlyList<ForecastStep>> GetAsync(
        WeatherCache cache, IStepProvider provider, ForecastLocation location, Func<Task<IReadOnlyList<ForecastStep>>> read) =>
        cache.GetOrCreateAsync(
            string.Create(CultureInfo.InvariantCulture, $"steps:{provider.Column.Id}:{location.Latitude:F4},{location.Longitude:F4}"),
            async () => (await read(), provider.CacheDuration));
}

/// <summary>A provider's morning lows and afternoon highs, by the same windows as the Open-Meteo columns.</summary>
public sealed class StepTemperatureSource(IStepProvider provider, TimeProvider timeProvider) : IForecastSource
{
    public ColumnDescriptor Column => provider.Column;

    public TimeSpan CacheDuration => provider.CacheDuration;

    public bool AppliesTo(ForecastLocation location) => provider.AppliesTo(location);

    public async Task<SourceResult> GetDailyTemperaturesAsync(ForecastLocation location, CancellationToken cancellationToken)
    {
        if (provider.MissingSetup is { } missing)
        {
            return SourceResult.NeedsKey(missing);
        }

        var steps = await provider.GetStepsAsync(location, cancellationToken);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(location.TimeZoneId);
        return SourceResult.Ok(HourlyWindows.Daily(steps, zone), timeProvider.GetUtcNow());
    }
}

/// <summary>A provider's snow, water and gusts for the Storm Forecast page.</summary>
public sealed class StepSnowSource(IStepProvider provider, TimeProvider timeProvider) : ISnowSource
{
    public ColumnDescriptor Column => provider.Column;

    public TimeSpan CacheDuration => provider.CacheDuration;

    public IReadOnlyList<string> Views => provider.Views;

    public bool AppliesTo(ForecastLocation location) => provider.AppliesTo(location);

    public async Task<SnowResult> GetSnowAsync(ForecastLocation location, CancellationToken cancellationToken)
    {
        if (provider.MissingSetup is { } missing)
        {
            return SnowResult.NeedsKey(missing);
        }

        var steps = await provider.GetStepsAsync(location, cancellationToken);
        var snow = steps.Where(step => step.SnowInches is not null)
            .Select(step => new SnowPeriod(step.Start, step.End, step.SnowInches!.Value, step.SnowInches.Value))
            .ToList();
        var water = steps.Where(step => step.WaterInches is not null)
            .Select(step => new SnowPeriod(step.Start, step.End, step.WaterInches!.Value, step.WaterInches.Value))
            .ToList();
        var gusts = steps.Where(step => step.GustMph is not null)
            .Select(step => new GustPeriod(step.Start, step.End, step.GustMph!.Value))
            .ToList();

        return SnowResult.Ok(
            snow,
            timeProvider.GetUtcNow(),
            liquid: Views.Contains(StormViews.Rain) ? water : null,
            gusts: Views.Contains(StormViews.Wind) && gusts.Count > 0 ? gusts : null);
    }
}

/// <summary>Unit conversions the providers share.</summary>
internal static class Units
{
    public const double MillimetresPerInch = 25.4;
    public const double CentimetresPerInch = 2.54;

    public static double Fahrenheit(double celsius) => celsius * 9 / 5 + 32;
}

internal static class Gzip
{
    /// <summary>
    /// Gets a body asking for gzip, which some services refuse to answer without, and decompresses it here because the
    /// shared client doesn't.
    /// </summary>
    public static async Task<string> GetStringAsync(IHttpClientFactory httpClientFactory, string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));
        using var response = await httpClientFactory.CreateClient(WeatherHttp.ClientName).SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var content = response.Content.Headers.ContentEncoding.Contains("gzip")
            ? new GZipStream(body, CompressionMode.Decompress)
            : body;
        using var reader = new StreamReader(content);
        return await reader.ReadToEndAsync(cancellationToken);
    }
}

internal static class ProviderOptions
{
    public static string? KeyMissing(IOptions<WeatherOptions> options, Func<WeatherOptions, KeyedSourceOptions> pick) =>
        string.IsNullOrWhiteSpace(pick(options.Value).ApiKey) ? "Needs key" : null;
}
