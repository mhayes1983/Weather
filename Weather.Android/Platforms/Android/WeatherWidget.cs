using System.Globalization;
using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Widget;

namespace Weather.Mobile;

/// <summary>
/// The home screen widget: the default station's temperature, sky and today's high and low, with the time of
/// the reading. It draws only from the values the worker saved, so it shows something straight after a
/// reboot, and tapping it opens the app.
/// </summary>
[BroadcastReceiver(Name = "com.mhayes1983.weather.WeatherWidget", Label = "Weather", Exported = true)]
[IntentFilter([AppWidgetManager.ActionAppwidgetUpdate])]
[MetaData("android.appwidget.provider", Resource = "@xml/weather_widget_info")]
public sealed class WeatherWidget : AppWidgetProvider
{
    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is null || appWidgetManager is null || appWidgetIds is null)
        {
            return;
        }

        var views = Build(context, new PhoneState());
        foreach (var id in appWidgetIds)
        {
            appWidgetManager.UpdateAppWidget(id, views);
        }
    }

    // The first widget starts the refresh, and the last one removed stops it unless alerts still need it.
    public override void OnEnabled(Context? context)
    {
        if (context is not null)
        {
            PhoneWork.Schedule(context, refreshNow: true);
        }
    }

    public override void OnDisabled(Context? context)
    {
        if (context is not null)
        {
            PhoneWork.Schedule(context);
        }
    }

    public static int Count(Context context) => Ids(context).Length;

    public static void Redraw(Context context)
    {
        var ids = Ids(context);
        if (ids.Length > 0)
        {
            AppWidgetManager.GetInstance(context)!.UpdateAppWidget(ids, Build(context, new PhoneState()));
        }
    }

    private static int[] Ids(Context context) =>
        AppWidgetManager.GetInstance(context)?.GetAppWidgetIds(new ComponentName(context, Java.Lang.Class.FromType(typeof(WeatherWidget)))) ?? [];

    private static RemoteViews Build(Context context, PhoneState state)
    {
        var values = state.Widget;
        var celsius = state.Celsius;
        var views = new RemoteViews(context.PackageName, Resource.Layout.weather_widget);

        views.SetTextViewText(Resource.Id.widget_sky, SkyEmoji(values.Icon));
        views.SetTextViewText(Resource.Id.widget_temperature, values.TemperatureF is { } temperature ? Degrees(temperature, celsius) : "--°");
        views.SetTextViewText(
            Resource.Id.widget_high_low,
            values.HighF is null && values.LowF is null
                ? ""
                : $"H {(values.HighF is { } high ? Degrees(high, celsius) : "--")}  L {(values.LowF is { } low ? Degrees(low, celsius) : "--")}");

        var read = values.ReadAt is { } readAt
            ? readAt.ToLocalTime().ToString("t", CultureInfo.CurrentCulture)
            : "Waiting for a reading";
        views.SetTextViewText(Resource.Id.widget_detail, values.StationName is { } name ? $"{name} · {read}" : read);

        var open = context.PackageManager!.GetLaunchIntentForPackage(context.PackageName!)!;
        var tap = PendingIntent.GetActivity(context, 0, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        views.SetOnClickPendingIntent(Resource.Id.widget_root, tap);
        return views;
    }

    public static string Degrees(double fahrenheit, bool celsius) =>
        string.Create(CultureInfo.CurrentCulture, $"{Math.Round(celsius ? (fahrenheit - 32) * 5 / 9 : fahrenheit):0}°");

    /// <summary>The temperature with its unit, such as 72°F, for notifications, where nothing else says which.</summary>
    public static string DegreesWithUnit(double fahrenheit, bool celsius) => Degrees(fahrenheit, celsius) + (celsius ? "C" : "F");

    /// <summary>The client's sky icon keys, from <c>WeatherConditions</c>, as emoji.</summary>
    public static string SkyEmoji(string? icon) => icon switch
    {
        "clear" => "☀️",
        "clear-night" => "🌙",
        "mostly-clear" => "🌤️",
        "mostly-clear-night" => "🌙",
        "partly-cloudy-night" => "☁️",
        "partly-cloudy" => "⛅",
        "cloudy" => "☁️",
        "fog" => "🌫️",
        "drizzle" or "rain" => "🌧️",
        "sleet" => "🌨️",
        "snow" => "❄️",
        "storm" => "⛈️",
        _ => "🌡️",
    };
}
