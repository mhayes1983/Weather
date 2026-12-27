using System.Text.Json;
using Weather.Core.Models;
using Weather.Core.Phone;

namespace Weather.Core.Tests;

public class WatchDisplayTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 8, 17, 0, TimeSpan.FromHours(-5));
    private static readonly WatchSettings Hours = new(false, false);
    private static readonly WatchSettings Days = new(false, true);
    private static readonly WatchNow Reading = new("Home", 40.8, "Partly cloudy", "partly-cloudy", Now);

    private static ForecastHour Hour(string time, int? temperature, string icon = "clear") =>
        new(time, "Clear", icon, temperature, null, null, null, null, null, null, null, null, null, null);

    private static ForecastDay Day(DateOnly date, int? high, int? low) =>
        new(date, "Sunny", "clear", high, low, null, null, null, null, null, null, null, null, true);

    private static WatchForecast Forecast(DateTime start, int hours, int days = 6) =>
        WatchDisplay.Forecast(
            Enumerable.Range(0, hours).Select(i => Hour(start.AddHours(i).ToString("yyyy-MM-ddTHH:mm"), 30 + i)),
            Enumerable.Range(0, days).Select(i => Day(DateOnly.FromDateTime(start).AddDays(i), 40 + i, 20 + i)),
            Zone,
            Now);

    private static string Labels(WatchForecast? forecast, WatchSettings? settings, DateTimeOffset now, bool use24Hour = false) =>
        string.Join(' ', WatchDisplay.ColumnsAt(forecast, settings, now, use24Hour).Select(column => column.Label));

    private static string Texts(WatchForecast? forecast, WatchSettings? settings, DateTimeOffset now) =>
        string.Join(' ', WatchDisplay.ColumnsAt(forecast, settings, now, false).Select(column => column.Text));

    [Fact]
    public void HoursStartAfterNow()
    {
        var forecast = Forecast(new DateTime(2026, 12, 24, 8, 0, 0), 30);

        Assert.Equal("9AM 10AM 11AM 12PM", Labels(forecast, Hours, Now));
        Assert.Equal("09:00 10:00 11:00 12:00", Labels(forecast, Hours, Now, use24Hour: true));
        Assert.Equal("31° 32° 33° 34°", Texts(forecast, Hours, Now));
    }

    [Fact]
    public void HoursMoveOnWithoutThePhoneAndPastMidnight()
    {
        var forecast = Forecast(new DateTime(2026, 12, 24, 8, 0, 0), 30);

        Assert.Equal("11PM 12AM 1AM 2AM", Labels(forecast, Hours, Now.AddHours(14)));
    }

    [Fact]
    public void ColumnsPastTheForecastAreBlank()
    {
        var forecast = Forecast(new DateTime(2026, 12, 24, 8, 0, 0), 3);

        Assert.Equal("9AM 10AM -- --", Labels(forecast, Hours, Now));
        Assert.Equal("-- -- -- --", Labels(forecast, Hours, Now.AddDays(1)));
        Assert.Null(WatchDisplay.ColumnsAt(forecast, Hours, Now, false)[3].Icon);
    }

    [Fact]
    public void NothingFromThePhoneIsFourBlanks()
    {
        Assert.Equal("-- -- -- --", Labels(null, Hours, Now));
        Assert.Equal("-- -- -- --", Labels(Forecast(new DateTime(2026, 12, 24, 8, 0, 0), 30), null, Now));
    }

    [Fact]
    public void DaysStartTomorrowAndMoveOnAtTheStationsMidnight()
    {
        var forecast = Forecast(new DateTime(2026, 12, 24, 8, 0, 0), 30);

        Assert.Equal("FRI SAT SUN MON", Labels(forecast, Days, Now));
        Assert.Equal("41/21 42/22 43/23 44/24", Texts(forecast, Days, Now));

        // 04:30 UTC on the 25th is still the 24th at the station, and 05:30 is the 25th.
        Assert.Equal("FRI SAT SUN MON", Labels(forecast, Days, new DateTimeOffset(2026, 12, 25, 4, 30, 0, TimeSpan.Zero)));
        Assert.Equal("SAT SUN MON TUE", Labels(forecast, Days, new DateTimeOffset(2026, 12, 25, 5, 30, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void DayMissingAHighOrLowShowsTheOther()
    {
        var forecast = WatchDisplay.Forecast([], [Day(new DateOnly(2026, 12, 25), null, 21)], Zone, Now);

        Assert.Equal("--/21 -- -- --", Texts(forecast, Days, Now));
    }

    [Fact]
    public void RepeatedHourWhenClocksGoBackIsTwoDifferentTimes()
    {
        var forecast = WatchDisplay.Forecast(
            [Hour("2026-11-01T00:00", 1), Hour("2026-11-01T01:00", 2), Hour("2026-11-01T01:00", 3), Hour("2026-11-01T02:00", 4)],
            [],
            Zone,
            new DateTimeOffset(2026, 10, 31, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal([4, 5, 6, 7], forecast.Hours.Select(hour => hour.At.UtcDateTime.Hour));

        // Half past the first 1AM: the second is still to come.
        Assert.Equal("1AM 2AM -- --", Labels(forecast, Hours, new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void ReadingShowsForTwoHoursThenNeverLooksCurrent()
    {
        Assert.Equal("41° Partly cloudy", WatchDisplay.Current(Reading, null, Hours, Now.AddHours(2)).Line);

        var old = WatchDisplay.Current(Reading, null, Hours, Now.AddHours(2).AddMinutes(1));

        Assert.Equal((WatchDisplay.Missing, null, "No recent reading"), (old.Temperature, old.Icon, old.Line));
    }

    [Fact]
    public void ReadingWithoutASkyIsJustTheTemperature() =>
        Assert.Equal("41°", WatchDisplay.Current(Reading with { Conditions = null, Icon = null }, null, Hours, Now).Line);

    [Fact]
    public void CurrentShowsTodaysHighAndLowInPlaceOfTheSky()
    {
        var forecast = Forecast(new DateTime(2026, 12, 24, 8, 0, 0), 30);
        var current = WatchDisplay.Current(Reading, forecast, Hours, Now);

        Assert.Equal("41°  H 40  L 20", current.Line);
        Assert.Equal("41° Partly cloudy, H 40  L 20", current.Description);
        Assert.Equal("5°  H 4  L -7", WatchDisplay.Current(Reading, forecast, Hours with { Celsius = true }, Now).Line);
    }

    [Fact]
    public void HighAndLowMoveOnAtTheStationsMidnight()
    {
        var forecast = Forecast(new DateTime(2026, 12, 24, 8, 0, 0), 30);
        string LineAt(DateTimeOffset time) => WatchDisplay.Current(Reading with { ReadAt = time }, forecast, Hours, time).Line;

        // 04:30 UTC on the 25th is still the 24th at the station, and 05:30 is the 25th.
        Assert.Equal("41°  H 40  L 20", LineAt(new DateTimeOffset(2026, 12, 25, 4, 30, 0, TimeSpan.Zero)));
        Assert.Equal("41°  H 41  L 21", LineAt(new DateTimeOffset(2026, 12, 25, 5, 30, 0, TimeSpan.Zero)));

        // The phone has been away for longer than the forecast covers.
        Assert.Equal("41° Partly cloudy", LineAt(Now.AddDays(10)));
    }

    [Theory]
    [InlineData(null, 21, "41°  H --  L 21")]
    [InlineData(45, null, "41°  H 45  L --")]
    [InlineData(null, null, "41° Partly cloudy")]
    public void MissingHighOrLowShowsTheOther(int? high, int? low, string expected)
    {
        var forecast = WatchDisplay.Forecast([], [Day(new DateOnly(2026, 12, 24), high, low)], Zone, Now);

        Assert.Equal(expected, WatchDisplay.Current(Reading, forecast, Hours, Now).Line);
    }

    [Fact]
    public void HighAndLowNeverReplaceTheReasonThereIsNoReading()
    {
        var forecast = Forecast(new DateTime(2026, 12, 24, 8, 0, 0), 30);

        Assert.Equal("Waiting for phone", WatchDisplay.Current(null, forecast, Hours, Now).Line);
        Assert.Equal("No recent reading", WatchDisplay.Current(Reading, forecast, Hours, Now.AddHours(3)).Description);
    }

    [Fact]
    public void SaysWhenThePhoneHasSentNothing()
    {
        Assert.Equal("Turn on in phone app", WatchDisplay.Current(Reading, null, null, Now).Line);
        Assert.Equal("Waiting for phone", WatchDisplay.Current(null, null, Hours, Now).Line);
    }

    [Theory]
    [InlineData(40.8, false, "41°")]
    [InlineData(40.8, true, "5°")]
    [InlineData(31.9, true, "0°")]
    [InlineData(-0.4, false, "0°")]
    [InlineData(-10, false, "-10°")]
    public void DegreesFollowTheUnitAndNeverShowMinusZero(double fahrenheit, bool celsius, string expected) =>
        Assert.Equal(expected, WatchDisplay.Degrees(fahrenheit, celsius));

    [Theory]
    [InlineData(StationStatus.Ok, 40.8, true)]
    [InlineData(StationStatus.Ok, null, false)]
    [InlineData(StationStatus.Offline, 40.8, false)]
    [InlineData(StationStatus.Error, 40.8, false)]
    public void OnlyAGoodReadingIsSent(StationStatus status, double? temperature, bool sent)
    {
        var report = new StationReport(
            status,
            null,
            Now,
            "Ambient Weather",
            new StationReading { StationName = "Backyard", ObservedAt = Now, TemperatureF = temperature },
            [],
            StationHistoryRange.Last24Hours,
            null,
            Sky: new CurrentSky("Partly cloudy", "partly-cloudy"));

        Assert.Equal(sent ? Reading with { StationName = "Backyard" } : null, WatchDisplay.Reading(null, report));
        Assert.Equal(sent ? Reading : null, WatchDisplay.Reading("Home", report));
    }

    [Fact]
    public void ForecastSurvivesTheTripToTheWatch()
    {
        var forecast = Forecast(new DateTime(2026, 12, 24, 8, 0, 0), 48, 16);
        var json = JsonSerializer.SerializeToUtf8Bytes(forecast, WatchJson.Default.WatchForecast);
        var read = JsonSerializer.Deserialize(json, WatchJson.Default.WatchForecast)!;

        Assert.Equal((24, 6), (read.Hours.Count, read.Days.Count));
        Assert.Equal(Texts(forecast, Hours, Now), Texts(read, Hours, Now));
        Assert.Equal(Texts(forecast, Days, Now), Texts(read, Days, Now));

        // The Data Layer takes at most 100 KB an item.
        Assert.True(json.Length < 10_000);
    }
}
