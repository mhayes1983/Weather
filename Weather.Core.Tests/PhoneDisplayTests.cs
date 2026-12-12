using System.Globalization;
using Weather.Core.Models;
using Weather.Core.Phone;

namespace Weather.Core.Tests;

public class PhoneDisplayTests
{
    private static readonly DateOnly Today = new(2026, 12, 12);
    private static readonly DateTimeOffset Earlier = new(2026, 12, 12, 9, 0, 0, TimeSpan.FromHours(-5));
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 15, 0, 0, TimeSpan.FromHours(-5));

    private static readonly WidgetValues Previous = new("Home", 31, "cloudy", 40, 20, Earlier, Today);

    private static StationReport Report(StationStatus status, double? temperature, string? icon = "clear", string? name = "Backyard") =>
        new(
            status,
            null,
            Now,
            "Ambient Weather",
            new StationReading { StationName = name, ObservedAt = Now, TemperatureF = temperature },
            [],
            StationHistoryRange.Last24Hours,
            null,
            Sky: icon is null ? null : new CurrentSky("Sunny", icon));

    private static DailyForecastReport Forecast(SourceStatus status, DateOnly today, int? high = 44, int? low = 27) =>
        new("Home", status, null, today, status == SourceStatus.Ok
            ? [new ForecastDay(today, "Sunny", "clear", high, low, null, null, null, null, null, null, null, null, false)]
            : []);

    [Fact]
    public void FreshReadingAndForecastReplaceEverything()
    {
        var next = PhoneDisplay.Next(Previous, null, Report(StationStatus.Ok, 40.8), Forecast(SourceStatus.Ok, Today), Today);

        Assert.Equal(new WidgetValues("Backyard", 40.8, "clear", 44, 27, Now, Today), next);
    }

    [Theory]
    [InlineData(StationStatus.Offline)]
    [InlineData(StationStatus.Error)]
    public void FailedReadingKeepsTemperatureSkyAndTime(StationStatus status)
    {
        var next = PhoneDisplay.Next(Previous, null, Report(status, 50, "storm"), Forecast(SourceStatus.Ok, Today), Today);

        Assert.Equal((31d, "cloudy", Earlier), (next.TemperatureF!.Value, next.Icon!, next.ReadAt!.Value));
        Assert.Equal((44d, 27d), (next.HighF!.Value, next.LowF!.Value));
    }

    [Fact]
    public void MissingReadingKeepsTheLastValues()
    {
        var next = PhoneDisplay.Next(Previous, null, null, null, Today);

        Assert.Equal(Previous, next);
    }

    [Fact]
    public void SkyNeverComesFromTheForecast()
    {
        // The reading updated without a modelled sky, so the old sky would sit beside a new temperature.
        var next = PhoneDisplay.Next(Previous, null, Report(StationStatus.Ok, 40, icon: null), Forecast(SourceStatus.Ok, Today), Today);

        Assert.Null(next.Icon);
    }

    [Fact]
    public void FailedForecastKeepsTodaysHighAndLow()
    {
        var next = PhoneDisplay.Next(Previous, null, Report(StationStatus.Ok, 40), Forecast(SourceStatus.Error, Today), Today);

        Assert.Equal((40d, 20d, Today), (next.HighF!.Value, next.LowF!.Value, next.ForecastDate!.Value));
    }

    [Fact]
    public void FailedForecastAfterMidnightDropsYesterdaysHighAndLow()
    {
        var tomorrow = Today.AddDays(1);

        var next = PhoneDisplay.Next(Previous, null, Report(StationStatus.Ok, 30), Forecast(SourceStatus.Error, tomorrow), tomorrow);

        Assert.Equal((null, null, null), (next.HighF, next.LowF, next.ForecastDate));
        Assert.Equal(30, next.TemperatureF);
    }

    [Fact]
    public void StationsDateWinsOverThePhones()
    {
        // The phone has passed midnight but the station, further west, is still on the same day.
        var next = PhoneDisplay.Next(Previous, null, null, Forecast(SourceStatus.Ok, Today), Today.AddDays(1));

        Assert.Equal((44d, Today), (next.HighF!.Value, next.ForecastDate!.Value));
    }

    [Fact]
    public void GivenNameWinsOverTheServersName()
    {
        Assert.Equal("Garden", PhoneDisplay.Next(Previous, "Garden", Report(StationStatus.Ok, 40), null, Today).StationName);
        Assert.Equal("Backyard", PhoneDisplay.Next(Previous, null, Report(StationStatus.Ok, 40), null, Today).StationName);
        Assert.Equal("Home", PhoneDisplay.Next(Previous, null, Report(StationStatus.Error, null, name: null) with { Current = null }, null, Today).StationName);
    }

    private static WeatherAlert Alert(string id, string kind = "Winter Weather Advisory", params string[] replaces) =>
        new(id, kind, "Moderate", null, null, null, null, null, replaces.Length == 0 ? null : replaces);

    [Fact]
    public void NewAlertNotifiesOnce()
    {
        var (first, seen) = PhoneDisplay.NewAlerts(new Dictionary<string, string>(), [Alert("a")]);
        var (second, _) = PhoneDisplay.NewAlerts(seen, [Alert("a")]);

        Assert.Single(first);
        Assert.Empty(second);
    }

    [Fact]
    public void UpdateOfTheSameEventDoesNotNotifyAgain()
    {
        var seen = new Dictionary<string, string> { ["a"] = "Winter Weather Advisory" };

        var (notify, next) = PhoneDisplay.NewAlerts(seen, [Alert("b", replaces: "a")]);

        Assert.Empty(notify);
        Assert.Equal(["b"], next.Keys);
    }

    [Fact]
    public void UpgradeToAnotherEventNotifies()
    {
        var seen = new Dictionary<string, string> { ["a"] = "Winter Storm Watch" };

        var (notify, _) = PhoneDisplay.NewAlerts(seen, [Alert("b", "Winter Storm Warning", "a")]);

        Assert.Single(notify);
    }

    [Fact]
    public void UpdateOfAnAlertNeverSeenNotifies()
    {
        var (notify, _) = PhoneDisplay.NewAlerts(new Dictionary<string, string>(), [Alert("b", replaces: "a")]);

        Assert.Single(notify);
    }

    [Fact]
    public void EndedAlertsAreForgotten()
    {
        var seen = new Dictionary<string, string> { ["a"] = "Wind Advisory", ["old"] = "Flood Watch" };

        var (_, next) = PhoneDisplay.NewAlerts(seen, [Alert("a", "Wind Advisory")]);

        Assert.Equal(["a"], next.Keys);
    }

    private static string Degrees(double fahrenheit) => $"{fahrenheit:0}°";

    private static DailyForecastReport Day(string conditions, int? high, int? low, int? chance = null, double? rain = null, double? snow = null) =>
        new("Home", SourceStatus.Ok, null, Today,
            [new ForecastDay(Today, conditions, "clear", high, low, chance, rain, snow, null, null, null, null, null, false)]);

    private static AlertReport Alerts(params string[] events) =>
        new("Home", SourceStatus.Ok, null, events.Select((kind, index) => Alert($"a{index}", kind)).ToList());

    [Fact]
    public void MorningSummaryGivesSkyHighLowAndAlerts()
    {
        var (title, text) = PhoneDisplay.MorningSummary("Topsham, ME", Day("Sunny", 44, 27), Alerts(), Degrees);

        Assert.Equal("Topsham, ME today", title);
        Assert.Equal("Sunny, high 44°, low 27°. No alerts.", text);
    }

    [Fact]
    public void MorningSummaryGivesSnowBeforeRain()
    {
        var (_, text) = PhoneDisplay.MorningSummary("Home", Day("Snow", 30, 20, 90, 0.4, 3.5), Alerts("Winter Storm Warning", "Winter Storm Warning"), Degrees);

        Assert.Equal("Snow, high 30°, low 20°. Snow about 3.5 in. Alerts: Winter Storm Warning.", text);
    }

    [Theory]
    [InlineData(60, 0.25, "Rain, high 50°, low 40°. 60% chance of rain, about 0.25 in. No alerts.")]
    [InlineData(60, null, "Rain, high 50°, low 40°. 60% chance of rain. No alerts.")]
    [InlineData(20, 0.05, "Rain, high 50°, low 40°. No alerts.")]
    public void MorningSummaryMentionsLikelyRainOnly(int chance, double? rain, string expected)
    {
        var (_, text) = PhoneDisplay.MorningSummary("Home", Day("Rain", 50, 40, chance, rain), Alerts(), Degrees);

        Assert.Equal(expected, text);
    }

    [Fact]
    public void MorningSummarySaysWhatFailed()
    {
        var failed = new AlertReport("Home", SourceStatus.Error, "Timed out", []);

        var (_, text) = PhoneDisplay.MorningSummary("Home", Forecast(SourceStatus.Error, Today), failed, Degrees);

        Assert.Equal("Today's forecast couldn't be loaded. Alerts couldn't be checked.", text);
    }

    [Fact]
    public void MorningSummaryLeavesOutAMissingHigh()
    {
        var (_, text) = PhoneDisplay.MorningSummary("Home", Day("Clear", null, 27), null, Degrees);

        Assert.Equal("Clear, low 27°. Alerts couldn't be checked.", text);
    }

    private static readonly TimeZoneInfo Eastern = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    [Theory]
    [InlineData("2026-12-12T06:30:00-05:00", "07:00", 30)]
    [InlineData("2026-12-12T07:00:00-05:00", "07:00", 24 * 60)]
    [InlineData("2026-12-12T07:01:00-05:00", "07:00", 24 * 60 - 1)]
    [InlineData("2026-12-12T23:50:00-05:00", "00:10", 20)]
    // Clocks go forward at 2:00 on 14 March 2027 and back at 2:00 on 7 November 2027.
    [InlineData("2027-03-13T07:00:00-05:00", "07:00", 23 * 60)]
    [InlineData("2027-11-06T07:00:00-04:00", "07:00", 25 * 60)]
    // 2:30 doesn't exist on the spring-forward day, so it comes at 3:30 daylight time.
    [InlineData("2027-03-14T01:00:00-05:00", "02:30", 90)]
    // 1:30 happens twice on the fall-back day; the first, daylight, one is used.
    [InlineData("2027-11-07T01:00:00-04:00", "01:30", 30)]
    public void MorningSummaryWaitsForTheNextTime(string now, string time, int minutes)
    {
        var wait = PhoneDisplay.UntilNext(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture), TimeOnly.Parse(time, CultureInfo.InvariantCulture), Eastern);

        Assert.Equal(minutes, (int)Math.Round(wait.TotalMinutes));
    }

    [Theory]
    [InlineData("Snow Showers", 0.05)]
    [InlineData("Freezing Rain", null)]
    public void MorningSummaryCallsWintryPrecipitationPrecipitation(string conditions, double? snow)
    {
        var (_, text) = PhoneDisplay.MorningSummary("Home", Day(conditions, 30, 20, 60, 0.04, snow), Alerts(), Degrees);

        Assert.Equal($"{conditions}, high 30°, low 20°. 60% chance of precipitation, about 0.04 in. No alerts.", text);
    }

    [Fact]
    public void MorningSummaryUsesLastGoodDataForToday()
    {
        var lastGood = Day("Cloudy", 40, 30) with { Status = SourceStatus.Error, Message = "Showing last good data." };

        var (_, text) = PhoneDisplay.MorningSummary("Home", lastGood, Alerts(), Degrees);

        Assert.Equal("Cloudy, high 40°, low 30°. From an earlier forecast. No alerts.", text);
    }

    [Fact]
    public void LastGoodDataWithoutTodayIsNoForecast()
    {
        var yesterdays = new DailyForecastReport("Home", SourceStatus.Error, "Showing last good data.", Today,
            [new ForecastDay(Today.AddDays(1), "Cloudy", "cloudy", 40, 30, null, null, null, null, null, null, null, null, false)]);

        Assert.Null(PhoneDisplay.TodayIn(yesterdays));
    }
}
