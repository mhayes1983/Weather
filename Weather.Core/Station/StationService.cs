using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Weather.Core.Models;

namespace Weather.Core.Station;

public sealed class StationService(
    StationDirectory directory,
    WeatherCache cache,
    IOptions<WeatherOptions> options,
    TimeProvider timeProvider,
    StationSky skies,
    ILogger<StationService> logger)
{
    private static readonly TimeSpan LastGoodDuration = TimeSpan.FromHours(24);

    public Task<IReadOnlyList<StationSummary>> GetStationsAsync(CancellationToken cancellationToken = default) => directory.GetStationsAsync(cancellationToken);

    /// <summary>Returns null when the ID is badly formed.</summary>
    public async Task<StationReport?> GetReportAsync(string? id = null)
    {
        var station = await directory.FindAsync(id);
        if (station is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        if (!station.HasKeys)
        {
            return new StationReport(StationStatus.NeedsKey, "Needs key", now, station.Source, null, [], station.HistoryRange, null);
        }

        var current = await GetAsync(station, "current", station.CurrentCacheDuration, station.GetCurrentAsync);
        var history = await GetAsync(station, "history", station.HistoryCacheDuration, station.GetHistoryAsync);

        var offline = current is { Message: null, Value: { } reading }
            && now - reading.ObservedAt > station.OfflineAfter;
        var status = current.Message is not null ? StationStatus.Error
            : offline ? StationStatus.Offline
            : StationStatus.Ok;

        // A description of the sky now shouldn't sit beside readings that are hours old.
        var sky = status == StationStatus.Ok ? await skies.GetAsync(station) : null;
        if (status == StationStatus.Ok && current.Value is { } latest)
        {
            sky = await MeasuredSkyAsync(station, latest, history.Value ?? [], sky);
        }

        // A trend up to "now" would mislead the same way.
        var trends = status == StationStatus.Ok && current.Value is not null
            ? TrendCalculator.From(current.Value, history.Value ?? [])
            : null;
        var derived = status == StationStatus.Ok && current.Value is not null
            ? DerivedReadings.From(current.Value, trends)
            : null;

        return new StationReport(
            status,
            offline ? "The station has stopped reporting." : current.Message,
            now,
            station.Source,
            current.Value,
            history.Value ?? [],
            station.HistoryRange,
            history.Message,
            station.Modelled,
            station.HistoryMaxGapMinutes,
            sky,
            trends,
            derived);
    }

    /// <summary>Returns null when the ID is badly formed.</summary>
    public async Task<StationWeekHistory?> GetWeekHistoryAsync(string? id = null)
    {
        var station = await directory.FindAsync(id);
        if (station is null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        if (!station.HasKeys)
        {
            return new StationWeekHistory(StationStatus.NeedsKey, "Needs key", now, []);
        }

        if (!station.HasWeekHistory)
        {
            return new StationWeekHistory(StationStatus.Error, $"{station.Source} doesn't give a week of history for this station.", now, []);
        }

        // The page's own history is usually cached already, so a station that pages back can start
        // where it ends. Last good data isn't used, because the week would then have a gap.
        IReadOnlyList<StationHistoryPoint> latest = [];
        if (station.WeekHistoryExtendsRecent)
        {
            var recent = await GetAsync(station, "history", station.HistoryCacheDuration, station.GetHistoryAsync);
            latest = recent.Message is null ? recent.Value ?? [] : [];
        }

        // Ambient Weather pages back a day a call at one call a second, so this gets longer than a reading.
        var week = await GetAsync(
            station,
            "week",
            station.WeekHistoryCacheDuration,
            token => station.GetWeekHistoryAsync(latest, token),
            TimeSpan.FromSeconds(options.Value.WeekHistoryTimeoutSeconds));

        return new StationWeekHistory(
            week.Value is null ? StationStatus.Error : StationStatus.Ok,
            week.Message,
            now,
            week.Value ?? [],
            station.WeekHistoryMaxGapMinutes);
    }

    // Only for instruments: a modelled station has no sensor to measure with. The sensor can't see
    // rain, snow, fog or storms, so the model's description stays when it names one of those.
    private async Task<CurrentSky?> MeasuredSkyAsync(
        IWeatherStation station,
        StationReading current,
        IReadOnlyList<StationHistoryPoint> history,
        CurrentSky? modelled)
    {
        if (station.Modelled || current.SolarRadiationWm2 is null || !station.CanLocate)
        {
            return modelled;
        }

        if (modelled is not null && !DryIcons.Contains(modelled.Icon))
        {
            return modelled;
        }

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(options.Value.OpenMeteoStations.SkyTimeoutMilliseconds));
            var location = await skies.LocateAsync(station, timeout.Token);

            // Each period's highest reading would catch the sunny moments under broken cloud.
            var smoothing = station.HistorySolarIsPeak ? [] : history;
            return SolarSky.Describe(location, current.ObservedAt, current.SolarRadiationWm2, smoothing) ?? modelled;
        }
        catch (Exception exception)
        {
            logger.LogWarning("Measured sky for station {Id} failed: {Error}", station.Id, exception.GetType().Name);
            return modelled;
        }
    }

    private static readonly HashSet<string> DryIcons = ["clear", "mostly-clear", "partly-cloudy", "cloudy"];

    /// <summary>The latest reading, from the same cache as the station's page.</summary>
    /// <exception cref="Exception">The failure that stopped the reading being fetched.</exception>
    public async Task<StationReading> GetCurrentAsync(IWeatherStation station, CancellationToken cancellationToken)
    {
        var current = await GetAsync(station, "current", station.CurrentCacheDuration, station.GetCurrentAsync)
            .WaitAsync(cancellationToken);

        return current.Failure is null ? current.Value! : throw current.Failure;
    }

    private Task<Fetched<T>> GetAsync<T>(
        IWeatherStation station,
        string name,
        TimeSpan ttl,
        Func<CancellationToken, Task<T>> fetch,
        TimeSpan? timeoutAfter = null) where T : class =>
        cache.GetOrCreateAsync(
            $"station:{station.Id}:{name}",
            async () =>
            {
                var lastGoodKey = $"last-good:station:{station.Id}:{name}";

                // The result is shared through the cache, so this has its own timeout.
                using var timeout = new CancellationTokenSource(timeoutAfter ?? TimeSpan.FromSeconds(options.Value.SourceTimeoutSeconds));
                try
                {
                    var value = await fetch(timeout.Token);
                    cache.Set(lastGoodKey, value, LastGoodDuration);
                    return (new Fetched<T>(value, null, null), ttl);
                }
                catch (Exception exception)
                {
                    logger.LogWarning("Station {Id} {Name} failed: {Error}", station.Id, name, exception.GetType().Name);

                    var message = SourceFailure.Describe(exception);
                    var fetched = cache.TryGet<T>(lastGoodKey, out var lastGood)
                        ? new Fetched<T>(lastGood, $"Showing last good data. {message}", exception)
                        : new Fetched<T>(null, message, exception);
                    return (fetched, TimeSpan.FromMinutes(options.Value.ErrorRetryMinutes));
                }
            });

    private sealed record Fetched<T>(T? Value, string? Message, Exception? Failure);
}
