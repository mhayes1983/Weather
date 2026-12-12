using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using AndroidX.Core.App;
using AndroidX.Core.Content;
using Weather.Core.Models;

namespace Weather.Mobile;

/// <summary>
/// Posts a notification for each new NWS alert at the default station. Only a successful check gets here, so a
/// failure posts nothing and never looks like "no alerts". Each alert notifies once: its ID is remembered while
/// it's active, and forgotten once it's gone so the list stays small.
/// </summary>
public static class AlertNotifier
{
    public const string ChannelId = "weather-alerts";

    public static void Notify(Context context, PhoneState state, AlertReport report)
    {
        var seen = state.SeenAlerts;
        var active = report.Alerts.Select(alert => alert.Id).ToHashSet();
        if (!CanNotify(context))
        {
            // Without permission nothing shows, so nothing is marked seen: allowing it later shows what's active.
            return;
        }

        EnsureChannel(context);
        var manager = NotificationManagerCompat.From(context)!;
        foreach (var alert in report.Alerts.Where(alert => !seen.Contains(alert.Id)))
        {
            var open = context.PackageManager!.GetLaunchIntentForPackage(context.PackageName!)!;
            var tap = PendingIntent.GetActivity(context, alert.Id.GetHashCode(), open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
            var text = alert.Headline ?? $"{alert.Event} for {report.StationName}";
            var notification = new NotificationCompat.Builder(context, ChannelId)
                .SetSmallIcon(Resource.Drawable.ic_stat_weather)!
                .SetContentTitle(alert.Event)!
                .SetContentText(text)!
                .SetStyle(new NotificationCompat.BigTextStyle().BigText(text))!
                .SetCategory(NotificationCompat.CategoryEvent)!
                .SetContentIntent(tap)!
                .SetAutoCancel(true)!
                .Build()!;
            manager.Notify(alert.Id, 1, notification);
        }

        state.SeenAlerts = active;
    }

    public static bool CanNotify(Context context) =>
        OperatingSystem.IsAndroidVersionAtLeast(33)
            ? ContextCompat.CheckSelfPermission(context, Manifest.Permission.PostNotifications) == Permission.Granted
            : NotificationManagerCompat.From(context)!.AreNotificationsEnabled();

    private static void EnsureChannel(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            return;
        }

        var channel = new NotificationChannel(ChannelId, "Weather alerts", NotificationImportance.High)
        {
            Description = "National Weather Service warnings, watches and advisories for your default station",
        };
        ((NotificationManager)context.GetSystemService(Context.NotificationService)!).CreateNotificationChannel(channel);
    }
}
