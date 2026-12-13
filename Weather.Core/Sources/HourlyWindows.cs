using Weather.Core.Models;

namespace Weather.Core.Sources;

/// <summary>
/// Each date's morning low and afternoon high from local hours, the windows every hourly source shares. The daily
/// min and max cover midnight to midnight, so a front can put a day's "high" at 2am or its "low" late that night;
/// these windows give the afternoon high and the morning low people mean instead.
/// </summary>
public static class HourlyWindows
{
    public const int HighStartHour = 9;
    public const int HighHours = 10; // 9am to 7pm
    public const int LowStartHour = 19;
    public const int LowHours = 14; // 7pm the evening before to 9am

    /// <summary>
    /// Each local hour's lowest and highest temperature, null where the source has the hour but no value. An hourly
    /// reading is both; a coarser step's min and max cover each of its hours.
    /// </summary>
    public static IReadOnlyList<DailyTemperatures> Daily(IReadOnlyDictionary<DateTime, (double Low, double High)?> hours)
    {
        var results = new List<DailyTemperatures>();
        foreach (var date in hours.Keys.Select(DateOnly.FromDateTime).Distinct().Order())
        {
            var high = Extreme(hours, date.ToDateTime(new TimeOnly(HighStartHour, 0)), HighHours, values => values.Max(value => value.High));
            var low = Extreme(hours, date.AddDays(-1).ToDateTime(new TimeOnly(LowStartHour, 0)), LowHours, values => values.Min(value => value.Low));
            if (high is not null || low is not null)
            {
                results.Add(new DailyTemperatures(date, high, low));
            }
        }

        return results;
    }

    /// <summary>The windows from forecast steps, each step's low and high spread over the local hours it covers.</summary>
    public static IReadOnlyList<DailyTemperatures> Daily(IEnumerable<ForecastStep> steps, TimeZoneInfo zone)
    {
        var hours = new Dictionary<DateTime, (double Low, double High)?>();
        foreach (var step in steps)
        {
            if (step.LowF is not { } low || step.HighF is not { } high)
            {
                continue;
            }

            for (var time = step.Start; time < step.End; time = time.AddHours(1))
            {
                var local = TimeZoneInfo.ConvertTime(time, zone).DateTime;
                var hour = new DateTime(local.Year, local.Month, local.Day, local.Hour, 0, 0);
                hours[hour] = hours.TryGetValue(hour, out var existing) && existing is { } seen
                    ? (Math.Min(seen.Low, low), Math.Max(seen.High, high))
                    : (low, high);
            }
        }

        return Daily(hours);
    }

    // A window needs every hour, so a forecast that ends partway through it doesn't give a partial value.
    // One missing hour is allowed, for the hour a spring clock change skips.
    private static int? Extreme(
        IReadOnlyDictionary<DateTime, (double Low, double High)?> hours,
        DateTime start,
        int count,
        Func<IEnumerable<(double Low, double High)>, double> pick)
    {
        var window = Enumerable.Range(0, count)
            .Select(hour => start.AddHours(hour))
            .Where(hours.ContainsKey)
            .Select(time => hours[time])
            .ToList();

        return window.Count >= count - 1 && window.All(value => value is not null)
            ? Temperature.ToWholeDegrees(pick(window.Select(value => value!.Value)))
            : null;
    }
}
