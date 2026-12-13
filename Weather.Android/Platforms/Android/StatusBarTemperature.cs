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
        var degrees = WeatherWidget.DegreesWithUnit(temperature, state.Celsius);
        var highLow = values.HighF is null && values.LowF is null
            ? null
            : $"High {(values.HighF is { } high ? WeatherWidget.DegreesWithUnit(high, state.Celsius) : "--")}, low {(values.LowF is { } low ? WeatherWidget.DegreesWithUnit(low, state.Celsius) : "--")}";
        var read = values.ReadAt is { } readAt ? $"read {readAt.ToLocalTime():t}" : null;

        var open = context.PackageManager!.GetLaunchIntentForPackage(context.PackageName!)!;
        var tap = PendingIntent.GetActivity(context, NotificationId, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        var notification = new NotificationCompat.Builder(context, ChannelId)
            .SetSmallIcon(IconCompat.CreateWithBitmap(Icon(WeatherWidget.Degrees(temperature, state.Celsius), state.Celsius ? "C" : "F"))!)!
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
    /// square, as large as fits. The degree sign and unit sit after the number, stacked as ° over F at half its size,
    /// so they take the least width; two digits were already as wide as the square, so they're about a quarter
    /// smaller than without the unit. The size comes from the text's own outline, not the font's line height, and a
    /// condensed bold face lets two or three digits stand taller.
    /// </summary>
    private static Bitmap Icon(string degrees, string unit)
    {
        const int size = 128;
        const float fill = 0.98f;

        // The unit's size against the number's, and the gap between them, as parts of the number's text size.
        const float unitScale = 0.5f;
        const float gap = 0.03f;
        var number = degrees.TrimEnd('°');

        var bitmap = Bitmap.CreateBitmap(size, size, Bitmap.Config.Argb8888!)!;
        using var canvas = new Canvas(bitmap);
        using var paint = new Paint(PaintFlags.AntiAlias) { Color = Android.Graphics.Color.White };
        paint.SetTypeface(Typeface.Create("sans-serif-condensed", TypefaceStyle.Bold));

        // Measure at a reference size: the number, and the unit's two marks stacked at half that size.
        var numberBounds = new Rect();
        var degreeBounds = new Rect();
        var unitBounds = new Rect();
        void Measure(float textSize)
        {
            paint.TextSize = textSize;
            paint.GetTextBounds(number, 0, number.Length, numberBounds);
            paint.TextSize = textSize * unitScale;
            paint.GetTextBounds("°", 0, 1, degreeBounds);
            paint.GetTextBounds(unit, 0, unit.Length, unitBounds);
        }

        Measure(size);
        var width = numberBounds.Width() + size * gap + Math.Max(degreeBounds.Width(), unitBounds.Width());
        var textSize = size * Math.Min(size * fill / width, size * fill / numberBounds.Height());

        // Draw from the measured outlines at the final size, so it's centred however the font sits on its baseline.
        Measure(textSize);
        var unitWidth = Math.Max(degreeBounds.Width(), unitBounds.Width());
        var totalWidth = numberBounds.Width() + textSize * gap + unitWidth;
        var left = (size - totalWidth) / 2f;
        var top = (size - numberBounds.Height()) / 2f;

        paint.TextSize = textSize;
        canvas.DrawText(number, left - numberBounds.Left, top - numberBounds.Top, paint);

        // The degree sign at the top of the number, then the unit under it, both centred in their column.
        var unitLeft = left + numberBounds.Width() + textSize * gap;
        paint.TextSize = textSize * unitScale;
        canvas.DrawText("°", unitLeft + (unitWidth - degreeBounds.Width()) / 2f - degreeBounds.Left, top - degreeBounds.Top, paint);
        var unitTop = top + degreeBounds.Height() + textSize * gap;
        canvas.DrawText(unit, unitLeft + (unitWidth - unitBounds.Width()) / 2f - unitBounds.Left, unitTop - unitBounds.Top, paint);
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
