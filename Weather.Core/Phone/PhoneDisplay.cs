using System.Globalization;
using Weather.Core.Models;

namespace Weather.Core.Phone;

/// <summary>
/// What the Android widget shows. Temperatures are °F, as everywhere in Core; the widget converts for display.
/// The high and low carry the date they're for, so yesterday's are never shown as today's.
/// </summary>
public sealed record WidgetValues(
    string? StationName,
    double? TemperatureF,
    string? Icon,
    double? HighF,
    double? LowF,
    DateTimeOffset? ReadAt,
    DateOnly? ForecastDate = null)
{
    public static readonly WidgetValues Empty = new(null, null, null, null, null, null);
}

/// <summary>
/// The app's background refresh decides here, with no Android code, so the failure cases can be tested.
/// </summary>
public static class PhoneDisplay
{
    /// <summary>
    /// A failed or offline reading keeps the last temperature, sky and time read, so an old value never looks new
    /// and the sky never changes beside an old temperature. The sky comes only from the reading's own modelled sky,
    /// never the forecast's daily icon, which is a daytime icon even at night. A failed forecast keeps the last
    /// high and low only while they're for today. <paramref name="today"/> is the phone's date, used when the
    /// forecast can't say what today is at the station.
    /// </summary>
    public static WidgetValues Next(
        WidgetValues previous,
        string? givenName,
        StationReport? report,
        DailyForecastReport? forecast,
        DateOnly today)
    {
        var next = previous with
        {
            StationName = givenName ?? report?.Current?.StationName ?? forecast?.StationName ?? previous.StationName,
        };

        if (report is { Status: StationStatus.Ok, Current: { TemperatureF: { } temperature } current })
        {
            next = next with { TemperatureF = temperature, ReadAt = current.ObservedAt, Icon = report.Sky?.Icon };
        }

        if (forecast is { Status: SourceStatus.Ok, Today: { } stationToday })
        {
            today = stationToday;
            if (forecast.Days.FirstOrDefault(day => day.Date == stationToday) is { } day)
            {
                next = next with { HighF = day.HighF, LowF = day.LowF, ForecastDate = stationToday };
            }
        }

        return next.ForecastDate == today ? next : next with { HighF = null, LowF = null, ForecastDate = null };
    }

    /// <summary>
    /// Which alerts to notify of, and what to remember: each active alert's ID with its event. Only a successful
    /// check gets here. An alert notifies once. An update of one already notified (it lists that ID in
    /// <see cref="WeatherAlert.Replaces"/>) for the same event, such as an extended advisory, is remembered without
    /// notifying again, while one that changes the event, such as a watch upgraded to a warning, notifies. IDs no
    /// longer active are forgotten, so the list stays small.
    /// </summary>
    public static (IReadOnlyList<WeatherAlert> Notify, IReadOnlyDictionary<string, string> Seen) NewAlerts(
        IReadOnlyDictionary<string, string> seen,
        IReadOnlyList<WeatherAlert> alerts)
    {
        var notify = alerts
            .Where(alert => !seen.ContainsKey(alert.Id)
                && !(alert.Replaces?.Any(id => seen.TryGetValue(id, out var seenEvent) && seenEvent == alert.Event) ?? false))
            .ToList();
        return (notify, alerts.DistinctBy(alert => alert.Id).ToDictionary(alert => alert.Id, alert => alert.Event));
    }

    /// <summary>
    /// The morning summary: today's sky, high and low, any snow or likely rain, and the alerts. Temperatures are
    /// °F here, so <paramref name="degrees"/> formats them in the person's unit. A failed alert check says so,
    /// because a summary that leaves alerts out must never read as "no alerts".
    /// </summary>
    public static (string Title, string Text) MorningSummary(
        string stationName,
        DailyForecastReport? forecast,
        AlertReport? alerts,
        Func<double, string> degrees)
    {
        var parts = new List<string>();
        if (forecast is { Status: SourceStatus.Ok, Today: { } today } && forecast.Days.FirstOrDefault(day => day.Date == today) is { } day)
        {
            var temperatures = (day.HighF, day.LowF) switch
            {
                ({ } high, { } low) => $", high {degrees(high)}, low {degrees(low)}",
                ({ } high, null) => $", high {degrees(high)}",
                (null, { } low) => $", low {degrees(low)}",
                _ => "",
            };
            parts.Add($"{day.Conditions}{temperatures}.");

            if (day.SnowIn is >= 0.1 and var snow)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"Snow about {snow:0.#} in."));
            }
            else if (day.PrecipChancePercent is >= 30 and var chance)
            {
                parts.Add(day.PrecipIn is >= 0.01 and var rain
                    ? string.Create(CultureInfo.InvariantCulture, $"{chance}% chance of rain, about {rain:0.##} in.")
                    : $"{chance}% chance of rain.");
            }
        }
        else
        {
            parts.Add("Today's forecast couldn't be loaded.");
        }

        parts.Add(alerts switch
        {
            { Status: SourceStatus.Ok, Alerts.Count: 0 } => "No alerts.",
            { Status: SourceStatus.Ok } => $"Alerts: {string.Join(", ", alerts.Alerts.Select(alert => alert.Event).Distinct())}.",
            _ => "Alerts couldn't be checked.",
        });

        return ($"{stationName} today", string.Join(' ', parts));
    }

    /// <summary>How long until the next <paramref name="time"/>, today if it's still ahead, otherwise tomorrow.</summary>
    public static TimeSpan UntilNext(DateTime now, TimeOnly time)
    {
        var next = now.Date + time.ToTimeSpan();
        return (next > now ? next : next.AddDays(1)) - now;
    }
}
