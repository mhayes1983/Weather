using Android.Content;
using Android.Runtime;
using AndroidX.Work;
using Java.Util.Concurrent;

namespace Weather.Mobile;

/// <summary>
/// Schedules the background refresh, which runs only while there's a widget, or alert notifications or the
/// status bar temperature are on, or a watch is sent the weather.
/// WorkManager's minimum is 15 minutes, and a Weather Underground default station waits 30 for the shared quota.
/// </summary>
public static class PhoneWork
{
    private const string PeriodicName = "weather-refresh";
    private const string NowName = "weather-refresh-now";

    public static void Schedule(Context context, bool refreshNow = false)
    {
        var state = new PhoneState();
        var manager = WorkManager.GetInstance(context);
        if (!state.AlertsEnabled && !state.StatusBarEnabled && !state.WatchEnabled && WeatherWidget.Count(context) == 0)
        {
            manager.CancelUniqueWork(PeriodicName);
            return;
        }

        var constraints = new Constraints.Builder().SetRequiredNetworkType(NetworkType.Connected!).Build();
        var minutes = PhoneState.IsWeatherUnderground(state.StationId) ? 30 : 15;
        var periodic = new PeriodicWorkRequest.Builder(Java.Lang.Class.FromType(typeof(WeatherWorker)), minutes, TimeUnit.Minutes!)
            .SetConstraints(constraints)
            .Build();

        // Update keeps the schedule's place but takes a new interval when the default station changes.
        manager.EnqueueUniquePeriodicWork(PeriodicName, ExistingPeriodicWorkPolicy.Update!, (PeriodicWorkRequest)periodic);

        if (refreshNow)
        {
            var once = new OneTimeWorkRequest.Builder(Java.Lang.Class.FromType(typeof(WeatherWorker)))
                .SetConstraints(constraints)
                .Build();
            manager.EnqueueUniqueWork(NowName, ExistingWorkPolicy.Replace!, (OneTimeWorkRequest)once);
        }
    }
}

/// <summary>
/// The refresh WorkManager runs. Its Java name is fixed because WorkManager stores it with the schedule, so a
/// renamed class would leave the old schedule pointing at nothing after an update.
/// </summary>
[Register("com.mhayes1983.weather.WeatherWorker")]
public sealed class WeatherWorker(Context context, WorkerParameters parameters) : Worker(context, parameters)
{
    public override Result DoWork()
    {
        try
        {
            // The app's own startup has run, because WorkManager starts the process through MainApplication.
            var services = IPlatformApplication.Current!.Services;
            PhoneRefresh.RunAsync(ApplicationContext!, services.GetRequiredService<AppHost>(), services.GetRequiredService<PhoneState>())
                .GetAwaiter()
                .GetResult();
        }
        catch (Exception exception)
        {
            Android.Util.Log.Warn("WeatherWorker", exception.GetType().Name);
        }

        // A failure waits for the next scheduled run rather than retrying sooner, to spare the quotas.
        return Result.InvokeSuccess()!;
    }
}
