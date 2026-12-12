using System.Globalization;

namespace Weather.Mobile;

/// <summary>
/// What the background worker needs and the few values the widget shows, kept in Preferences. This is display
/// state, never a forecast or a response: the station and unit the client chose, whether alerts notify, the
/// widget's temperature, sky, high, low and time read, and the alert IDs already notified.
/// </summary>
public sealed class PhoneState
{
    private const string StationIdName = "phone-station-id";
    private const string StationNameName = "phone-station-name";
    private const string CelsiusName = "phone-celsius";
    private const string AlertsEnabledName = "phone-alerts";
    private const string SeenAlertsName = "phone-seen-alerts";
    private const string TemperatureName = "widget-temperature-f";
    private const string IconName = "widget-icon";
    private const string HighName = "widget-high-f";
    private const string LowName = "widget-low-f";
    private const string ReadAtName = "widget-read-at";
    private const string ShownNameName = "widget-station-name";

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

    public IReadOnlySet<string> SeenAlerts
    {
        get => Store.Get(SeenAlertsName, "").Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        set => Store.Set(SeenAlertsName, string.Join('\n', value));
    }

    public WidgetValues Widget
    {
        get => new(
            Store.Get<string?>(ShownNameName, null),
            Number(TemperatureName),
            Store.Get<string?>(IconName, null),
            Number(HighName),
            Number(LowName),
            DateTimeOffset.TryParse(Store.Get(ReadAtName, ""), CultureInfo.InvariantCulture, DateTimeStyles.None, out var readAt) ? readAt : null);
        set
        {
            Store.Set(ShownNameName, value.StationName);
            SetNumber(TemperatureName, value.TemperatureF);
            Store.Set(IconName, value.Icon);
            SetNumber(HighName, value.HighF);
            SetNumber(LowName, value.LowF);
            Store.Set(ReadAtName, value.ReadAt?.ToString("O", CultureInfo.InvariantCulture));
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

/// <summary>What the widget shows. Temperatures are °F, as everywhere in Core; the widget converts for display.</summary>
public sealed record WidgetValues(string? StationName, double? TemperatureF, string? Icon, double? HighF, double? LowF, DateTimeOffset? ReadAt);
