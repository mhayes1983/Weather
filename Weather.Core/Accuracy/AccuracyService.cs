using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Weather.Core.Models;
using Weather.Core.Sources;
using Weather.Core.Station;

namespace Weather.Core.Accuracy;

/// <summary>The Open-Meteo models scored, the same list the forecast tables use.</summary>
public sealed record AccuracyModels(IReadOnlyList<(ColumnDescriptor Column, string Model)> Items);

/// <summary>
/// How each Open-Meteo model's forecasts from 1 to 7 days ahead compared with the station over the
/// last week. Open-Meteo keeps its old runs, so nothing is stored here. Other sources would need
/// their forecasts kept, which the in-memory rule doesn't allow, so they aren't scored.
/// </summary>
public sealed class AccuracyService(
    StationDirectory directory,
    StationLocator locator,
    StationService stations,
    AccuracyModels models,
    IHttpClientFactory httpClientFactory,
    WeatherCache cache,
    IOptions<WeatherOptions> options,
    TimeProvider timeProvider,
    ILogger<AccuracyService> logger)
{
    public const string Endpoint = "https://previous-runs-api.open-meteo.com/v1/forecast";

    // Each model runs every few hours at most, and last week's runs never change.
    private static readonly TimeSpan RunsCacheDuration = TimeSpan.FromHours(6);

    /// <summary>Returns null when the ID is badly formed.</summary>
    public async Task<AccuracyReport?> GetAsync(string? stationId = null)
    {
        if (await directory.FindAsync(stationId) is not { } station)
        {
            return null;
        }

        if (station.Modelled)
        {
            return Unavailable(station, SourceStatus.Error, "This station's values come from a model, so there's nothing measured to compare forecasts with.");
        }

        if (!station.HasKeys)
        {
            return Unavailable(station, SourceStatus.NeedsKey, "Needs key");
        }

        if (!station.CanLocate)
        {
            return Unavailable(station, SourceStatus.Error, "This station has no location for forecasts. Give it a ZIP code to compare them.");
        }

        if (!station.HasWeekHistory)
        {
            return Unavailable(station, SourceStatus.Error, $"{station.Source} doesn't give a week of history for this station.");
        }

        var week = await stations.GetWeekHistoryAsync(station.Id, AccuracyCalculator.HistoryReach);
        if (week is null || week.Status != StationStatus.Ok)
        {
            return Unavailable(station, SourceStatus.Error, $"The station's history couldn't be loaded. {week?.Message}".Trim());
        }

        IReadOnlyList<DateOnly> dates;
        IReadOnlyList<ModelAccuracy> scored;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.Value.SourceTimeoutSeconds));
            var location = await locator.GetAsync(station, timeout.Token);
            var runs = await GetRunsAsync(location, timeout.Token);

            // An unexpected response is a failure like any other, not a server error.
            using var document = JsonDocument.Parse(runs);
            (dates, scored) = AccuracyCalculator.Score(document.RootElement, models.Items, week.History, timeProvider.GetUtcNow());
        }
        catch (Exception exception)
        {
            logger.LogWarning("Accuracy for station {Id} failed: {Error}", station.Id, exception.GetType().Name);
            return Unavailable(station, SourceStatus.Error, SourceFailure.Describe(exception));
        }

        // Last good station history is still a fair comparison, but the page should say it's older.
        return new AccuracyReport(station.Name, SourceStatus.Ok, week.Message, dates, scored);
    }

    private static AccuracyReport Unavailable(IWeatherStation station, SourceStatus status, string message) =>
        new(station.Name, status, message, [], []);

    // One call for every model and lead, shared by stations at the same place. Open-Meteo answers
    // bursts with 429, so it goes through the same limiter as the tables.
    private Task<string> GetRunsAsync(GeoPoint location, CancellationToken cancellationToken)
    {
        var leads = Enumerable.Range(1, AccuracyCalculator.Leads).Select(lead => $"temperature_2m_previous_day{lead}");
        var url = string.Create(
            CultureInfo.InvariantCulture,
            $"{Endpoint}?latitude={location.Latitude:F4}&longitude={location.Longitude:F4}&hourly={string.Join(',', leads)}&models={string.Join(',', models.Items.Select(item => item.Model))}&temperature_unit=fahrenheit&timezone=auto&past_days=8&forecast_days=1");

        return OpenMeteoRequests.GetSharedAsync(
            httpClientFactory,
            cache,
            string.Create(CultureInfo.InvariantCulture, $"accuracy:{location.Latitude:F4},{location.Longitude:F4}"),
            url,
            RunsCacheDuration,
            cancellationToken);
    }
}
