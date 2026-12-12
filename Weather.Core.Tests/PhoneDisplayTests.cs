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
}
