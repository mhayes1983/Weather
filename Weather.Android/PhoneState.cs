using System.Globalization;
using Weather.Core.Phone;

namespace Weather.Mobile;

/// <summary>
/// What the background worker needs and the few values the widget shows, kept in Preferences. This is display
/// state, never a forecast or a response: the station and unit the client chose, whether alerts notify, the
/// widget's temperature, sky, high, low (with the date they're for) and time read, and the alerts and the app
/// version already notified.
/// </summary>
public sealed class PhoneState
{
    private const string StationIdName = "phone-station-id";
    private const string StationNameName = "phone-station-name";
    private const string CelsiusName = "phone-celsius";
    private const string AlertsEnabledName = "phone-alerts";
    private const string StatusBarName = "phone-status-bar";
    private const string MorningName = "phone-morning";
    private const string MorningTimeName = "phone-morning-time";
    private const string WatchName = "phone-watch";
    private const string WatchDaysName = "phone-watch-days";
    private const string UpdatesName = "phone-updates";
    private const string NotifiedVersionName = "phone-notified-version";
    private const string SeenAlertsName = "phone-seen-alerts";
    private const string TemperatureName = "widget-temperature-f";
    private const string IconName = "widget-icon";
    private const string HighName = "widget-high-f";
    private const string LowName = "widget-low-f";
    private const string ReadAtName = "widget-read-at";
    private const string ShownNameName = "widget-station-name";
    private const string ForecastDateName = "widget-forecast-date";

    private static IPreferences Store => Preferences.Default;

    /// <summary>The client's default station, which every page starts on.</summary>
    public string StationId
    {
        get => Store.Get(StationIdName, "home");
        set => Store.Set(StationIdName, value);
    }

    /// <summary>A name the person gave the station in the app, if any. Display only, like the client's.</summary>
    public string? StationName
    {
        get => Store.Get<string?>(StationNameName, null);
        set => Store.Set(StationNameName, value);
    }

    public bool Celsius
    {
        get => Store.Get(CelsiusName, false);
        set => Store.Set(CelsiusName, value);
    }

    public bool AlertsEnabled
    {
        get => Store.Get(AlertsEnabledName, false);
        set => Store.Set(AlertsEnabledName, value);
    }

    public bool StatusBarEnabled
    {
        get => Store.Get(StatusBarName, false);
        set => Store.Set(StatusBarName, value);
    }

    public bool MorningEnabled
    {
        get => Store.Get(MorningName, false);
        set => Store.Set(MorningName, value);
    }

    /// <summary>When the morning summary comes, in the phone's local time; 7:00 unless changed.</summary>
    public TimeOnly MorningTime
    {
        get => TimeOnly.TryParseExact(Store.Get(MorningTimeName, ""), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : new TimeOnly(7, 0);
        set => Store.Set(MorningTimeName, value.ToString("HH:mm", CultureInfo.InvariantCulture));
    }

    /// <summary>Whether the watch app is sent the default station's weather.</summary>
    public bool WatchEnabled
    {
        get => Store.Get(WatchName, false);
        set => Store.Set(WatchName, value);
    }

    /// <summary>Whether the watch face's columns show the next days rather than the next hours.</summary>
    public bool WatchShowsDays
    {
        get => Store.Get(WatchDaysName, false);
        set => Store.Set(WatchDaysName, value);
    }

    /// <summary>Whether a new version of the app is looked for each day and notified.</summary>
    public bool UpdatesEnabled
    {
        get => Store.Get(UpdatesName, false);
        set => Store.Set(UpdatesName, value);
    }

    /// <summary>The last new version of the app notified, so each notifies once. Null once it's installed.</summary>
    public string? NotifiedVersion
    {
        get => Store.Get<string?>(NotifiedVersionName, null);
        set => Store.Set(NotifiedVersionName, value);
    }

    /// <summary>The alerts already notified: each ID with its event, one per line, so an update can be told from an upgrade.</summary>
    public IReadOnlyDictionary<string, string> SeenAlerts
    {
        get => Store.Get(SeenAlertsName, "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('\t', 2))
            .DistinctBy(parts => parts[0])
            .ToDictionary(parts => parts[0], parts => parts.Length > 1 ? parts[1] : "");
        set => Store.Set(SeenAlertsName, string.Join('\n', value.Select(pair => $"{pair.Key}\t{pair.Value}")));
    }

    public WidgetValues Widget
    {
        get => new(
            Store.Get<string?>(ShownNameName, null),
            Number(TemperatureName),
            Store.Get<string?>(IconName, null),
            Number(HighName),
            Number(LowName),
            DateTimeOffset.TryParse(Store.Get(ReadAtName, ""), CultureInfo.InvariantCulture, DateTimeStyles.None, out var readAt) ? readAt : null,
            DateOnly.TryParseExact(Store.Get(ForecastDateName, ""), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null);
        set
        {
            Store.Set(ShownNameName, value.StationName);
            SetNumber(TemperatureName, value.TemperatureF);
            Store.Set(IconName, value.Icon);
            SetNumber(HighName, value.HighF);
            SetNumber(LowName, value.LowF);
            Store.Set(ReadAtName, value.ReadAt?.ToString("O", CultureInfo.InvariantCulture));
            Store.Set(ForecastDateName, value.ForecastDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
    }

    private static double? Number(string name) =>
        double.TryParse(Store.Get(name, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static void SetNumber(string name, double? value) =>
        Store.Set(name, value?.ToString(CultureInfo.InvariantCulture) ?? "");

    /// <summary>Weather Underground stations share the WU quota, so the worker waits longer for them.</summary>
    public static bool IsWeatherUnderground(string stationId) =>
        stationId != "home" && !stationId.StartsWith("amb-", StringComparison.Ordinal) && !stationId.StartsWith("om-", StringComparison.Ordinal);
}

