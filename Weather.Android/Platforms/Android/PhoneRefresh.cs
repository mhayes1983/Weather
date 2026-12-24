using Android.Content;
using Weather.Core.Alerts;
using Weather.Core.DailyForecast;
using Weather.Core.Models;
using Weather.Core.Phone;
using Weather.Core.Station;

namespace Weather.Mobile;

/// <summary>
/// One background refresh: the default station's reading and today's forecast for the widget, and its alerts
/// for notifications, and the watch. Each part fails on its own, so a failed forecast still updates the temperature. What to
/// keep and what to notify is decided in Core (<see cref="PhoneDisplay"/>), where it's tested.
/// </summary>
public static class PhoneRefresh
{
    // The schedule's first run and a "refresh now" can start together, so refreshes run one at a time.
    private static readonly SemaphoreSlim Running = new(1, 1);

    /// <summary>
    /// Held while the saved values are checked and written, here and when the client changes the default station,
    /// so a refresh for the old station can't write over the new one.
    /// </summary>
    public static readonly Lock Gate = new();

    public static async Task RunAsync(Context context, AppHost host, PhoneState state)
    {
        await Running.WaitAsync();
        try
        {
            var stationId = state.StationId;
            var reading = Try(() => host.Get<StationService>().GetReportAsync(stationId));
            var forecast = Try(() => host.Get<DailyForecastService>().GetAsync(stationId));
            var alerts = state.AlertsEnabled ? Try(() => host.Get<AlertService>().GetAsync(stationId)) : Task.FromResult<AlertReport?>(null);
            var watchForecast = state.WatchEnabled ? Try(() => host.Get<DailyForecastService>().GetWatchForecastAsync(stationId)) : Task.FromResult<WatchForecast?>(null);
            await Task.WhenAll(reading, forecast, alerts, watchForecast);
            var (report, outlook, alertReport) = (await reading, await forecast, await alerts);

            lock (Gate)
            {
                if (state.StationId != stationId)
                {
                    // The default changed while this ran; the new station's own refresh fills the widget.
                    return;
                }

                state.Widget = PhoneDisplay.Next(state.Widget, state.StationName, report, outlook, DateOnly.FromDateTime(DateTime.Now));
                if (alertReport is { Status: SourceStatus.Ok } && state.AlertsEnabled)
                {
                    AlertNotifier.Notify(context, state, alertReport);
                }
            }

            WeatherWidget.Redraw(context);
            StatusBarTemperature.Update(context, state);
            await WatchSync.SendWeatherAsync(context, state, stationId, WatchDisplay.Reading(state.StationName, report), await watchForecast);
        }
        finally
        {
            Running.Release();
        }
    }

    private static async Task<T?> Try<T>(Func<Task<T?>> load) where T : class
    {
        try
        {
            return await load();
        }
        catch (Exception exception)
        {
            // Services already turn source failures into statuses; this catches anything else, such as setup
            // that's still loading. URLs aren't logged, because keys travel in some query strings.
            Android.Util.Log.Warn("WeatherWorker", exception.GetType().Name);
            return null;
        }
    }
}
