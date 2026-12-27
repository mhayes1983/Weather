using Android.App;
using Android.Content;
using Android.Runtime;
using AndroidX.Core.App;
using AndroidX.Work;
using Java.Util.Concurrent;
using Weather.Core.Phone;

namespace Weather.Mobile;

/// <summary>
/// Looks for a new version of the app about once a day, only while its switch in Settings is on, and notifies once
/// for each. It never downloads anything: that waits for the button in Settings.
/// </summary>
public static class UpdateCheck
{
    private const string ChannelId = "app-updates";
    private const string UniqueName = "app-update-check";
    private const int NotificationId = 4;

    public static void Schedule(Context context, PhoneState state)
    {
        var manager = WorkManager.GetInstance(context);
        if (!state.UpdatesEnabled)
        {
            manager.CancelUniqueWork(UniqueName);
            return;
        }

        var request = new PeriodicWorkRequest.Builder(Java.Lang.Class.FromType(typeof(UpdateWorker)), 24, TimeUnit.Hours!)
            .SetConstraints(new Constraints.Builder().SetRequiredNetworkType(NetworkType.Connected!).Build())
            .Build();

        // Keep, because opening the app mustn't restart the day.
        manager.EnqueueUniquePeriodicWork(UniqueName, ExistingPeriodicWorkPolicy.Keep!, (PeriodicWorkRequest)request);
    }

    public static async Task RunAsync(Context context, AppHost host, PhoneState state, AppUpdater updater)
    {
        if (!state.UpdatesEnabled || !AlertNotifier.CanNotify(context))
        {
            // Nothing could be shown, so nothing is asked.
            return;
        }

        var latest = await host.Get<AppUpdateService>().GetLatestAsync();
        if (!AppUpdates.ShouldNotify(latest.Version, AppInfo.Current.VersionString, state.NotifiedVersion))
        {
            return;
        }

        updater.Offer(latest);
        EnsureChannel(context);
        var open = context.PackageManager!.GetLaunchIntentForPackage(context.PackageName!)!;
        var tap = PendingIntent.GetActivity(context, NotificationId, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        var notification = new NotificationCompat.Builder(context, ChannelId)
            .SetSmallIcon(Resource.Drawable.ic_stat_update)!
            .SetContentTitle($"Personal Weather {latest.Version} is available")!
            .SetContentText("Open Settings in the app to install it.")!
            .SetCategory(NotificationCompat.CategoryRecommendation)!
            .SetContentIntent(tap)!
            .SetAutoCancel(true)!
            .Build()!;
        NotificationManagerCompat.From(context)!.Notify(NotificationId, notification);
        state.NotifiedVersion = latest.Version;
    }

    /// <summary>Clears a notification for a version that's now installed.</summary>
    public static void ClearIfInstalled(Context context, PhoneState state)
    {
        if (state.NotifiedVersion is { } notified && !AppUpdates.IsNewer(notified, AppInfo.Current.VersionString))
        {
            NotificationManagerCompat.From(context)!.Cancel(NotificationId);
            state.NotifiedVersion = null;
        }
    }

    private static void EnsureChannel(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            return;
        }

        var channel = new NotificationChannel(ChannelId, "App updates", NotificationImportance.Default)
        {
            Description = "New versions of Personal Weather",
        };
        ((NotificationManager)context.GetSystemService(Context.NotificationService)!).CreateNotificationChannel(channel);
    }
}

/// <summary>The daily update check's job. Its Java name is fixed because WorkManager stores it with the schedule.</summary>
[Register("com.mhayes1983.weather.UpdateWorker")]
public sealed class UpdateWorker(Context context, WorkerParameters parameters) : Worker(context, parameters)
{
    public override Result DoWork()
    {
        try
        {
            var services = IPlatformApplication.Current!.Services;
            UpdateCheck.RunAsync(
                    ApplicationContext!,
                    services.GetRequiredService<AppHost>(),
                    services.GetRequiredService<PhoneState>(),
                    services.GetRequiredService<AppUpdater>())
                .GetAwaiter()
                .GetResult();
        }
        catch (Exception exception)
        {
            Android.Util.Log.Warn("UpdateWorker", exception.GetType().Name);
        }

        // A failed check posts nothing and waits for the next day.
        return Result.InvokeSuccess()!;
    }
}
