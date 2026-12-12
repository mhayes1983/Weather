using Android.App;
using Android.Content;
using Android.Graphics;
using Paint = Android.Graphics.Paint;
using Rect = Android.Graphics.Rect;
using AndroidX.Core.App;
using AndroidX.Core.Graphics.Drawable;
using Weather.Core.Phone;

namespace Weather.Mobile;

/// <summary>
/// The temperature in the status bar: a silent ongoing notification whose small icon is the temperature drawn
/// as text. Its channel is default importance with no sound or vibration, because Pixels hide low-importance
/// (silent) notifications' icons from the status bar. It shows the widget's saved values, so it's redrawn whenever they change, and is
/// off by default. It stays on the phone (not sent to a watch).
/// </summary>
public static class StatusBarTemperature
{
    private const string ChannelId = "weather-status-bar";

    // The first channel was low importance, which kept the icon out of the status bar. Importance can't be
    // raised once a channel exists, so it's replaced.
    private const string OldChannelId = "weather-status";
    private const int NotificationId = 2;

    public static void Update(Context context, PhoneState state)
    {
        var manager = NotificationManagerCompat.From(context)!;
        var values = state.Widget;
        if (!state.StatusBarEnabled || !AlertNotifier.CanNotify(context) || values.TemperatureF is not { } temperature)
        {
            manager.Cancel(NotificationId);
            return;
        }

        EnsureChannel(context);
        var degrees = WeatherWidget.Degrees(temperature, state.Celsius);
        var highLow = values.HighF is null && values.LowF is null
            ? null
            : $"High {(values.HighF is { } high ? WeatherWidget.Degrees(high, state.Celsius) : "--")}, low {(values.LowF is { } low ? WeatherWidget.Degrees(low, state.Celsius) : "--")}";
        var read = values.ReadAt is { } readAt ? $"read {readAt.ToLocalTime():t}" : null;

        var open = context.PackageManager!.GetLaunchIntentForPackage(context.PackageName!)!;
        var tap = PendingIntent.GetActivity(context, NotificationId, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        var notification = new NotificationCompat.Builder(context, ChannelId)
            .SetSmallIcon(IconCompat.CreateWithBitmap(Icon(degrees))!)!
            .SetContentTitle(values.StationName is { } name ? $"{degrees} at {name}" : degrees)!
            .SetContentText(string.Join(" · ", new[] { highLow, read }.OfType<string>()))!
            .SetOngoing(true)!
            .SetSilent(true)!
            .SetOnlyAlertOnce(true)!
            .SetShowWhen(false)!
            .SetLocalOnly(true)!
            .SetPriority(NotificationCompat.PriorityDefault)!
            .SetCategory(NotificationCompat.CategoryStatus)!
            .SetContentIntent(tap)!
            .Build()!;
        manager.Notify(NotificationId, notification);
    }

    /// <summary>
    /// Android draws status bar icons from their alpha alone, in a fixed square, so this is white text on a clear
    /// square, as large as fits. The size comes from the digits' own outline, not the font's line height, and a
    /// condensed bold face lets two or three digits stand taller. The degree sign is left off unless the
    /// temperature is one digit, because it widens the text and so shrinks it.
    /// </summary>
    private static Bitmap Icon(string text)
    {
        const int size = 128;
        const float fill = 0.98f;
        var bitmap = Bitmap.CreateBitmap(size, size, Bitmap.Config.Argb8888!)!;
        using var canvas = new Canvas(bitmap);
        using var paint = new Paint(PaintFlags.AntiAlias) { Color = Android.Graphics.Color.White };
        paint.SetTypeface(Typeface.Create("sans-serif-condensed", TypefaceStyle.Bold));

        var shown = text.TrimEnd('°').Length > 1 ? text.TrimEnd('°') : text;

        // Measure at a reference size, then scale so the outline fills the square's width or height.
        var bounds = new Rect();
        paint.TextSize = size;
        paint.GetTextBounds(shown, 0, shown.Length, bounds);
        paint.TextSize = size * Math.Min(size * fill / bounds.Width(), size * fill / bounds.Height());

        // Draw from the measured outline at the final size, so it's centred however the font sits on its baseline.
        paint.GetTextBounds(shown, 0, shown.Length, bounds);
        canvas.DrawText(shown, (size - bounds.Width()) / 2f - bounds.Left, (size - bounds.Height()) / 2f - bounds.Top, paint);
        return bitmap;
    }

    private static void EnsureChannel(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            return;
        }

        var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
        manager.DeleteNotificationChannel(OldChannelId);
        var channel = new NotificationChannel(ChannelId, "Temperature in the status bar", NotificationImportance.Default)
        {
            Description = "Your default station's temperature, shown in the status bar",
        };
        channel.SetSound(null, null);
        channel.EnableVibration(false);
        channel.SetShowBadge(false);
        manager.CreateNotificationChannel(channel);
    }
}
