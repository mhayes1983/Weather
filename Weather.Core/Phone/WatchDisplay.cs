using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Weather.Core.Models;
using Weather.Core.Station;

namespace Weather.Core.Phone;

/// <summary>The station's latest reading, as the phone sends it to the watch. °F, as everywhere in Core.</summary>
public sealed record WatchNow(string? StationName, double TemperatureF, string? Conditions, string? Icon, DateTimeOffset ReadAt);

public sealed record WatchHour(DateTimeOffset At, string Icon, double TemperatureF);

public sealed record WatchDay(DateOnly Date, string Icon, double? HighF, double? LowF);

/// <summary>Enough hours and days for the watch to keep its columns moving while the phone is out of range.</summary>
public sealed record WatchForecast(string TimeZoneId, IReadOnlyList<WatchHour> Hours, IReadOnlyList<WatchDay> Days);

public sealed record WatchSettings(bool Celsius, bool ShowDays);

/// <summary>One of the watch face's four weather columns. A null icon means there's nothing to show.</summary>
public sealed record WatchColumn(string Label, string? Icon, string Text);

/// <summary>
/// The watch face's current weather. <c>Detail</c> is the sky, or why there's no temperature, and <c>HighLow</c>
/// is today's, such as "H 45  L 28", or null when there's no forecast for today.
/// </summary>
public sealed record WatchCurrent(string Temperature, string? Icon, string Detail, string? HighLow = null)
{
    /// <summary>
    /// The face's line, such as "41°  H 45  L 28". There's no room for the sky too, and the icon beside it shows
    /// that, so the words appear only when there's no high and low.
    /// </summary>
    [JsonIgnore]
    public string Line => Temperature != WatchDisplay.Missing && HighLow is not null ? $"{Temperature}  {HighLow}" : Sky;

    /// <summary>Everything, for screen readers and the watch app's own screen, such as "41° Partly cloudy, H 45  L 28".</summary>
    [JsonIgnore]
    public string Description => Temperature != WatchDisplay.Missing && HighLow is not null ? $"{Sky}, {HighLow}" : Sky;

    private string Sky => Temperature == WatchDisplay.Missing ? Detail : $"{Temperature} {Detail}".TrimEnd();
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(WatchNow))]
[JsonSerializable(typeof(WatchForecast))]
[JsonSerializable(typeof(WatchSettings))]
public sealed partial class WatchJson : JsonSerializerContext;

/// <summary>
/// What the phone app sends the watch and what the watch face shows, with no Android code so it can be tested.
/// The reading, forecast and settings are sent separately, each only when it's good, so a failed forecast
/// never erases the last one. The watch decides what to show from the time, because it may not hear from the phone.
/// </summary>
public static class WatchDisplay
{
    /// <summary>The Data Layer paths, shared by both apps.</summary>
    public const string PathPrefix = "/weather";
    public const string NowPath = PathPrefix + "/now";
    public const string ForecastPath = PathPrefix + "/forecast";
    public const string SettingsPath = PathPrefix + "/settings";

    /// <summary>The message the watch sends to ask the phone for a refresh.</summary>
    public const string RefreshPath = "/weather-refresh";

    public const int Columns = 4;
    public const string Missing = "--";

    /// <summary>An older reading isn't shown, so it can never look current.</summary>
    public static readonly TimeSpan ReadingLasts = TimeSpan.FromHours(2);

    private const int HoursSent = 24;
    private const int DaysSent = 6;

    /// <summary>The reading to send, or null when there isn't a good one and the watch should keep what it has.</summary>
    public static WatchNow? Reading(string? givenName, StationReport? report) =>
        report is { Status: StationStatus.Ok, Current: { TemperatureF: { } temperature } current }
            ? new WatchNow(givenName ?? current.StationName, temperature, report.Sky?.Conditions, report.Sky?.Icon, current.ObservedAt)
            : null;

    /// <summary>
    /// The forecast to send. <paramref name="hours"/> are in order, with local times as text, and are given their
    /// real offsets here, so the watch can compare them with the time wherever it is.
    /// </summary>
    public static WatchForecast Forecast(IEnumerable<ForecastHour> hours, IEnumerable<ForecastDay> days, TimeZoneInfo zone, DateTimeOffset now) =>
        new(
            zone.Id,
            WithOffsets(hours, zone)
                .Where(hour => hour.At > now && hour.Hour.TemperatureF is not null)
                .Take(HoursSent)
                .Select(hour => new WatchHour(hour.At, hour.Hour.Icon, hour.Hour.TemperatureF!.Value))
                .ToList(),
            days.Take(DaysSent).Select(day => new WatchDay(day.Date, day.Icon, day.HighF, day.LowF)).ToList());

    // When clocks go back an hour comes twice: first in daylight time, then in standard time.
    private static IEnumerable<(DateTimeOffset At, ForecastHour Hour)> WithOffsets(IEnumerable<ForecastHour> hours, TimeZoneInfo zone)
    {
        string? previous = null;
        foreach (var hour in hours)
        {
            var local = DateTime.ParseExact(hour.Time, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);
            var offset = !zone.IsAmbiguousTime(local) ? zone.GetUtcOffset(local)
                : hour.Time == previous ? zone.GetAmbiguousTimeOffsets(local).Min()
                : zone.GetAmbiguousTimeOffsets(local).Max();
            previous = hour.Time;
            yield return (new DateTimeOffset(local, offset), hour);
        }
    }

    /// <summary>
    /// The current weather, with today's high and low when the forecast has them. No settings means the phone has
    /// never sent anything, or sending is turned off there.
    /// </summary>
    public static WatchCurrent Current(WatchNow? reading, WatchForecast? forecast, WatchSettings? settings, DateTimeOffset now) =>
        settings is null ? new WatchCurrent(Missing, null, "Turn on in phone app")
        : reading is null ? new WatchCurrent(Missing, null, "Waiting for phone")
        : now - reading.ReadAt > ReadingLasts ? new WatchCurrent(Missing, null, "No recent reading")
        : new WatchCurrent(Degrees(reading.TemperatureF, settings.Celsius), reading.Icon, reading.Conditions ?? "", HighLow(forecast, settings.Celsius, now));

    private static string? HighLow(WatchForecast? forecast, bool celsius, DateTimeOffset now)
    {
        if (forecast is null)
        {
            return null;
        }

        var today = Today(forecast, now);
        return forecast.Days.FirstOrDefault(day => day.Date == today) is { } day && (day.HighF ?? day.LowF) is not null
            ? $"H {Whole(day.HighF, celsius)}  L {Whole(day.LowF, celsius)}"
            : null;
    }

    // The date at the station, which may not be the watch's.
    private static DateOnly Today(WatchForecast forecast, DateTimeOffset now) =>
        DateOnly.FromDateTime((TimeZoneInfo.TryFindSystemTimeZoneById(forecast.TimeZoneId, out var zone)
            ? TimeZoneInfo.ConvertTime(now, zone)
            : now).DateTime);

    private static string Whole(double? fahrenheit, bool celsius) =>
        fahrenheit is { } value ? Degrees(value, celsius).TrimEnd('°') : Missing;

    /// <summary>
    /// The four columns: the next hours still to come, or the days after today, whichever the settings say. Always
    /// four, with blanks for any the forecast doesn't reach.
    /// </summary>
    public static IReadOnlyList<WatchColumn> ColumnsAt(WatchForecast? forecast, WatchSettings? settings, DateTimeOffset now, bool use24Hour)
    {
        var columns = forecast is null || settings is null ? []
            : settings.ShowDays ? DayColumns(forecast, settings.Celsius, now)
            : HourColumns(forecast, settings.Celsius, now, use24Hour);
        return columns
            .Take(Columns)
            .Concat(Enumerable.Repeat(new WatchColumn(Missing, null, Missing), Columns))
            .Take(Columns)
            .ToList();
    }

    private static IEnumerable<WatchColumn> HourColumns(WatchForecast forecast, bool celsius, DateTimeOffset now, bool use24Hour) =>
        forecast.Hours
            .Where(hour => hour.At > now)
            .Select(hour => new WatchColumn(
                hour.At.ToString(use24Hour ? "HH':00'" : "htt", CultureInfo.InvariantCulture),
                hour.Icon,
                Degrees(hour.TemperatureF, celsius)));

    // High over low, without degree signs: a watch face's short text has room for seven characters.
    private static IEnumerable<WatchColumn> DayColumns(WatchForecast forecast, bool celsius, DateTimeOffset now)
    {
        var today = Today(forecast, now);
        return forecast.Days
            .Where(day => day.Date > today)
            .Select(day => new WatchColumn(
                day.Date.ToString("ddd", CultureInfo.InvariantCulture).ToUpperInvariant(),
                day.Icon,
                $"{Whole(day.HighF, celsius)}/{Whole(day.LowF, celsius)}"));
    }

    /// <summary>A °F temperature in the person's unit, such as 72°. Adding 0 turns a rounded -0 into 0.</summary>
    public static string Degrees(double fahrenheit, bool celsius) =>
        string.Create(CultureInfo.CurrentCulture, $"{Math.Round(celsius ? (fahrenheit - 32) * 5 / 9 : fahrenheit) + 0.0:0}°");
}
