using Android.Content;
using Microsoft.Extensions.Logging;
using Weather.Core.Alerts;
using Weather.Core.DailyForecast;
using Weather.Core.Models;
using Weather.Core.Station;

namespace Weather.Mobile;

/// <summary>
/// One background refresh: the default station's reading and today's forecast for the widget, and its alerts
/// for notifications. Each part fails on its own, so a failed forecast still updates the temperature.
/// </summary>
public static class PhoneRefresh
{
    public static async Task RunAsync(Context context, AppHost host, PhoneState state)
    {
        var stationId = state.StationId;
        var reading = Try(() => host.Get<StationService>().GetReportAsync(stationId));
        var forecast = Try(() => host.Get<DailyForecastService>().GetAsync(stationId));
        var alerts = state.AlertsEnabled ? Try(() => host.Get<AlertService>().GetAsync(stationId)) : Task.FromResult<AlertReport?>(null);
        await Task.WhenAll(reading, forecast, alerts);

        state.Widget = Next(state.Widget, state.StationName, await reading, await forecast);
        WeatherWidget.Redraw(context);

        if (await alerts is { Status: SourceStatus.Ok } report)
        {
            AlertNotifier.Notify(context, state, report);
        }
    }

    /// <summary>
    /// A failed or offline reading keeps the last temperature and its time, so the widget never shows an old
    /// value as new; a failed forecast keeps the last high and low.
    /// </summary>
    public static WidgetValues Next(WidgetValues previous, string? givenName, StationReport? report, DailyForecastReport? forecast)
    {
        var next = previous with { StationName = givenName ?? report?.Current?.StationName ?? forecast?.StationName ?? previous.StationName };

        if (report is { Status: StationStatus.Ok, Current: { TemperatureF: { } temperature } current })
        {
            next = next with { TemperatureF = temperature, ReadAt = current.ObservedAt, Icon = report.Sky?.Icon ?? next.Icon };
        }

        if (forecast is { Status: SourceStatus.Ok, Today: { } today } && forecast.Days.FirstOrDefault(day => day.Date == today) is { } day)
        {
            next = next with { HighF = day.HighF, LowF = day.LowF };
            if (report?.Sky is null)
            {
                next = next with { Icon = day.Icon };
            }
        }

        return next;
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
