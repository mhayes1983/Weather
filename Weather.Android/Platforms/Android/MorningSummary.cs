using System.Globalization;
using Android.App;
using Android.Content;
using Android.Runtime;
using AndroidX.Core.App;
using AndroidX.Work;
using Java.Util.Concurrent;
using Weather.Core.Alerts;
using Weather.Core.DailyForecast;
using Weather.Core.Models;
using Weather.Core.Phone;

namespace Weather.Mobile;

/// <summary>
/// A notification at a chosen time each morning (7:00 by default) with today's forecast and alerts for the
/// default station. It's a one-time WorkManager job that schedules the next day's when it runs, so it comes
/// around the chosen time rather than exactly, and needs no exact-alarm permission.
/// </summary>
public static class MorningSummary
{
    public const string ChannelId = "weather-morning";
    private const string UniqueName = "morning-summary";
    private const int NotificationId = 3;

    /// <summary>
    /// <paramref name="policy"/> is Replace when the setting changes, Keep at startup (so a run that started the
    /// app isn't cancelled), and AppendOrReplace from the job itself, which is still running when it schedules.
    /// </summary>
    public static void Schedule(Context context, PhoneState state, ExistingWorkPolicy policy)
    {
        var manager = WorkManager.GetInstance(context);
        if (!state.MorningEnabled)
        {
            manager.CancelUniqueWork(UniqueName);
            return;
        }

        var delay = PhoneDisplay.UntilNext(DateTime.Now, state.MorningTime);
        var request = new OneTimeWorkRequest.Builder(Java.Lang.Class.FromType(typeof(MorningWorker)))
            .SetInitialDelay((long)delay.TotalMilliseconds, TimeUnit.Milliseconds!)!
            .SetConstraints(new Constraints.Builder().SetRequiredNetworkType(NetworkType.Connected!).Build())
            .Build();
        manager.EnqueueUniqueWork(UniqueName, policy, (OneTimeWorkRequest)request);
    }

    /// <summary>Returns false when the forecast failed, so the job can try again before posting without it.</summary>
    public static async Task<bool> PostAsync(Context context, AppHost host, PhoneState state, bool lastTry)
    {
        var stationId = state.StationId;
        var forecast = await Try(() => host.Get<DailyForecastService>().GetAsync(stationId));
        if (forecast is not { Status: SourceStatus.Ok } && !lastTry)
        {
            return false;
        }

        var alerts = await Try(() => host.Get<AlertService>().GetAsync(stationId));
        var name = state.StationName ?? forecast?.StationName ?? state.Widget.StationName ?? "Your station";
        var (title, text) = PhoneDisplay.MorningSummary(name, forecast, alerts, fahrenheit => WeatherWidget.Degrees(fahrenheit, state.Celsius));

        if (!AlertNotifier.CanNotify(context))
        {
            return true;
        }

        EnsureChannel(context);
        var open = context.PackageManager!.GetLaunchIntentForPackage(context.PackageName!)!;
        var tap = PendingIntent.GetActivity(context, NotificationId, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        var notification = new NotificationCompat.Builder(context, ChannelId)
            .SetSmallIcon(Resource.Drawable.ic_stat_weather)!
            .SetContentTitle(title)!
            .SetContentText(text)!
            .SetStyle(new NotificationCompat.BigTextStyle().BigText(text))!
            .SetCategory(NotificationCompat.CategoryRecommendation)!
            .SetContentIntent(tap)!
            .SetAutoCancel(true)!
            .Build()!;
        NotificationManagerCompat.From(context)!.Notify(NotificationId, notification);
        return true;
    }

    private static async Task<T?> Try<T>(Func<Task<T?>> load) where T : class
    {
        try
        {
            return await load();
        }
        catch (Exception exception)
        {
            Android.Util.Log.Warn("MorningSummary", exception.GetType().Name);
            return null;
        }
    }

    private static void EnsureChannel(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            return;
        }

        var channel = new NotificationChannel(ChannelId, "Morning summary", NotificationImportance.Default)
        {
            Description = "Today's forecast and alerts for your default station, each morning",
        };
        ((NotificationManager)context.GetSystemService(Context.NotificationService)!).CreateNotificationChannel(channel);
    }
}

/// <summary>The morning summary's job. Its Java name is fixed because WorkManager stores it with the schedule.</summary>
[Register("com.mhayes1983.weather.MorningWorker")]
public sealed class MorningWorker(Context context, WorkerParameters parameters) : Worker(context, parameters)
{
    // A failed forecast is tried again twice (WorkManager backs off from 30 seconds) before posting without it.
    private const int Tries = 3;

    public override Result DoWork()
    {
        var services = IPlatformApplication.Current!.Services;
        var state = services.GetRequiredService<PhoneState>();
        try
        {
            var lastTry = RunAttemptCount + 1 >= Tries;
            var posted = MorningSummary.PostAsync(ApplicationContext!, services.GetRequiredService<AppHost>(), state, lastTry)
                .GetAwaiter()
                .GetResult();
            if (!posted)
            {
                return Result.InvokeRetry()!;
            }
        }
        catch (Exception exception)
        {
            Android.Util.Log.Warn("MorningSummary", exception.GetType().Name);
        }

        MorningSummary.Schedule(ApplicationContext!, state, ExistingWorkPolicy.AppendOrReplace!);
        return Result.InvokeSuccess()!;
    }
}
