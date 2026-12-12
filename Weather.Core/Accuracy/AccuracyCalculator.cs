using System.Globalization;
using System.Text.Json;
using Weather.Core.Models;

namespace Weather.Core.Accuracy;

/// <summary>
/// Scores each model's morning lows and afternoon highs, as the forecast tables give them, against
/// the station's own readings over the same hours.
/// </summary>
public static class AccuracyCalculator
{
    public const int Leads = 7;
    public const int NearLeads = 3;

    /// <summary>
    /// How far back the station's history must reach: the oldest date's low starts at 7pm the
    /// evening before it, up to 8 days and 5 hours ago.
    /// </summary>
    public static readonly TimeSpan HistoryReach = TimeSpan.FromDays(8.5);

    // The forecast is one value an hour, so the station is read once an hour too, at the reading
    // nearest the hour. Taking every 5-minute reading would widen its range between the hours and
    // make an exact forecast look cold on highs and warm on lows.
    private static readonly TimeSpan SampleTolerance = TimeSpan.FromMinutes(30);

    // The same windows as the forecast tables: 9am to 7pm for the high, 7pm the evening before to 9am for the low.
    private const int HighStartHour = 9;
    private const int HighHours = 10;
    private const int LowStartHour = 19;
    private const int LowHours = 14;

    public static (IReadOnlyList<DateOnly> Dates, IReadOnlyList<ModelAccuracy> Models) Score(
        JsonElement root,
        IReadOnlyList<(ColumnDescriptor Column, string Model)> models,
        IReadOnlyList<StationHistoryPoint> measured,
        DateTimeOffset now)
    {
        var zone = Zone(root);
        var responseOffset = TimeSpan.FromSeconds(root.TryGetProperty("utc_offset_seconds", out var seconds) ? seconds.GetInt32() : 0);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var readings = HourlySamples(measured, zone);

        // Only whole days that have passed, so every high and low is complete.
        var dates = Enumerable.Range(1, Leads).Select(back => today.AddDays(-back)).Reverse().ToList();
        var observed = dates.ToDictionary(date => date, date => (
            Low: MeasuredExtreme(readings, LowWindow(date), LowHours, Enumerable.Min),
            High: MeasuredExtreme(readings, HighWindow(date), HighHours, Enumerable.Max)));
        var scored = dates.Where(date => observed[date].Low is not null || observed[date].High is not null).ToList();

        var hourly = root.GetProperty("hourly");
        // Open-Meteo gives every hour today's UTC offset, so hours before a clock change are an hour
        // out until they're read with that offset and put back in the zone.
        var times = hourly.GetProperty("time").EnumerateArray()
            .Select(time => TimeZoneInfo.ConvertTime(
                new DateTimeOffset(DateTime.ParseExact(time.GetString()!, "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture), responseOffset),
                zone).DateTime)
            .ToList();

        var results = new List<ModelAccuracy>();
        foreach (var (column, model) in models)
        {
            var near = new Errors();
            var far = new Errors();
            for (var lead = 1; lead <= Leads; lead++)
            {
                if (!hourly.TryGetProperty($"temperature_2m_previous_day{lead}_{model}", out var series))
                {
                    continue;
                }

                var forecast = new Dictionary<DateTime, double?>();
                for (var i = 0; i < times.Count && i < series.GetArrayLength(); i++)
                {
                    forecast[times[i]] = series[i].ValueKind == JsonValueKind.Number ? series[i].GetDouble() : null;
                }

                var errors = lead <= NearLeads ? near : far;
                foreach (var date in scored)
                {
                    var (low, high) = observed[date];
                    if (low is not null && ForecastExtreme(forecast, LowWindow(date), LowHours, Enumerable.Min) is { } forecastLow)
                    {
                        errors.Low.Add(forecastLow - low.Value);
                    }

                    if (high is not null && ForecastExtreme(forecast, HighWindow(date), HighHours, Enumerable.Max) is { } forecastHigh)
                    {
                        errors.High.Add(forecastHigh - high.Value);
                    }
                }
            }

            var nearScore = near.Score();
            var farScore = far.Score();
            if (nearScore is not null || farScore is not null)
            {
                results.Add(new ModelAccuracy(column.Id, column.Label, nearScore, farScore));
            }
        }

        // Best first, by its nearer forecasts, which most people act on.
        var ranked = results
            .OrderBy(result => Combined(result.Near) ?? double.MaxValue)
            .ThenBy(result => Combined(result.Far) ?? double.MaxValue)
            .ToList();
        return (scored, ranked);
    }

    private static DateTime LowWindow(DateOnly date) => date.AddDays(-1).ToDateTime(new TimeOnly(LowStartHour, 0));

    private static DateTime HighWindow(DateOnly date) => date.ToDateTime(new TimeOnly(HighStartHour, 0));

    private static double? Combined(AccuracyScore? score) =>
        score is null ? null
        : score.LowError is { } low && score.HighError is { } high ? (low + high) / 2
        : score.LowError ?? score.HighError;

    // Like the tables, a window needs every hour but one, so a model that ends partway gives nothing.
    private static double? ForecastExtreme(Dictionary<DateTime, double?> forecast, DateTime start, int hours, Func<IEnumerable<double>, double> pick)
    {
        var window = Enumerable.Range(0, hours)
            .Select(hour => start.AddHours(hour))
            .Where(forecast.ContainsKey)
            .Select(time => forecast[time])
            .ToList();

        return window.Count >= hours - 1 && window.All(value => value is not null)
            ? pick(window.Select(value => value!.Value))
            : null;
    }

    // The station needs a sample in every hour but one, so an outage doesn't hide the real low or high.
    private static double? MeasuredExtreme(
        Dictionary<DateTime, double> samples,
        DateTime start,
        int hours,
        Func<IEnumerable<double>, double> pick)
    {
        var window = Enumerable.Range(0, hours)
            .Select(hour => start.AddHours(hour))
            .Where(samples.ContainsKey)
            .Select(time => samples[time])
            .ToList();

        return window.Count >= hours - 1 ? pick(window) : null;
    }

    // Each local hour gets the reading nearest it, within half an hour either side.
    private static Dictionary<DateTime, double> HourlySamples(IReadOnlyList<StationHistoryPoint> measured, TimeZoneInfo zone)
    {
        var samples = new Dictionary<DateTime, (TimeSpan Distance, double Value)>();
        foreach (var point in measured)
        {
            if (point.TemperatureF is not { } value)
            {
                continue;
            }

            var local = TimeZoneInfo.ConvertTime(point.Time, zone).DateTime;
            var hour = new DateTime(local.Year, local.Month, local.Day, local.Hour, 0, 0);
            foreach (var candidate in new[] { hour, hour.AddHours(1) })
            {
                var distance = (local - candidate).Duration();
                if (distance <= SampleTolerance && (!samples.TryGetValue(candidate, out var best) || distance < best.Distance))
                {
                    samples[candidate] = (distance, value);
                }
            }
        }

        return samples.ToDictionary(sample => sample.Key, sample => sample.Value.Value);
    }

    private static TimeZoneInfo Zone(JsonElement root)
    {
        if (root.TryGetProperty("timezone", out var id) && id.GetString() is { } name
            && TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone))
        {
            return zone;
        }

        var offset = root.TryGetProperty("utc_offset_seconds", out var seconds) ? seconds.GetInt32() : 0;
        return TimeZoneInfo.CreateCustomTimeZone("station", TimeSpan.FromSeconds(offset), "station", "station");
    }

    private sealed class Errors
    {
        public List<double> Low { get; } = [];

        public List<double> High { get; } = [];

        public AccuracyScore? Score() => Low.Count == 0 && High.Count == 0
            ? null
            : new AccuracyScore(
                Mean(Low.Select(Math.Abs)),
                Mean(Low),
                Low.Count,
                Mean(High.Select(Math.Abs)),
                Mean(High),
                High.Count);

        private static double? Mean(IEnumerable<double> values)
        {
            var list = values.ToList();
            return list.Count == 0 ? null : Math.Round(list.Average(), 1);
        }
    }
}
