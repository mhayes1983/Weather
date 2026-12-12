using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Weather.Core.Models;
using Weather.Core.Station;

namespace Weather.Core.Tests;

public class StationWeekHistoryTests
{
    private const string Mac = "00:11:22:33:44:55";
    private static readonly long NowMs = TestData.Now.ToUnixTimeMilliseconds();
    private static readonly long FiveMinutesMs = 300_000;

    private static readonly string Devices = $$"""
        [{ "macAddress": "{{Mac}}", "info": { "name": "Backyard" },
           "lastData": { "dateutc": {{NowMs}}, "tempf": 50, "solarradiation": 120.5 } }]
        """;

    private static IOptions<WeatherOptions> AmbientKeys() => TestData.Options(options =>
    {
        options.AmbientWeather.ApiKey = "secret-api";
        options.AmbientWeather.ApplicationKey = "secret-app";
        options.AmbientWeather.RequestSpacingMilliseconds = 0;
        options.WeatherUnderground.ApiKey = "secret-wu";
    });

    // 288 records before endDate (or now), newest first, as Ambient sends them.
    private static string AmbientPage(string url)
    {
        var query = new Uri(url).Query;
        var marker = "endDate=";
        var end = query.Contains(marker)
            ? long.Parse(query[(query.IndexOf(marker, StringComparison.Ordinal) + marker.Length)..].Split('&')[0])
            : NowMs + FiveMinutesMs;

        var records = new StringBuilder("[");
        for (var i = 1; i <= 288; i++)
        {
            records.Append(i == 1 ? "" : ",").Append($$"""{ "dateutc": {{end - i * FiveMinutesMs}}, "tempf": 40 }""");
        }

        return records.Append(']').ToString();
    }

    private static StationService Service(StubHttp http, IOptions<WeatherOptions> options, params IWeatherStation[] stations)
    {
        var time = new FixedTime(TestData.Now);
        return new StationService(
            new StationDirectory(stations, http, options, TestData.Locations(http, options), time),
            new WeatherCache(),
            options,
            time,
            TestData.Sky(http, options),
            NullLogger<StationService>.Instance);
    }

    [Fact]
    public async Task AmbientPagesBackAWeekByEndDate()
    {
        var options = AmbientKeys();
        var http = StubHttp.Json(url => url.Contains("/devices?") ? Devices : AmbientPage(url));
        var station = TestData.AmbientHome(http, options);

        var week = await Service(http, options, station).GetWeekHistoryAsync(AmbientWeatherStation.HomeId);

        Assert.Equal(StationStatus.Ok, week!.Status);
        var history = http.Requests.Where(request => request.RequestUri!.AbsolutePath.Contains(Uri.EscapeDataString(Mac))).ToList();
        Assert.Equal(7, history.Count);
        Assert.Equal(1, history.Count(request => !request.RequestUri!.Query.Contains("endDate")));

        // Every 5 minutes from 7 days ago to now, once each, oldest first.
        Assert.Equal(7 * 288, week.History.Count);
        Assert.True(week.History.First().Time >= TestData.Now.AddDays(-7));
        Assert.Equal(week.History.OrderBy(point => point.Time), week.History);
    }

    [Fact]
    public async Task AmbientStopsWhenTheStationHasNoOlderRecords()
    {
        var options = AmbientKeys();
        var http = StubHttp.Json(url => url.Contains("/devices?") ? Devices
            : url.Contains("endDate") ? "[]"
            : AmbientPage(url));
        var station = TestData.AmbientHome(http, options);

        var week = await Service(http, options, station).GetWeekHistoryAsync(AmbientWeatherStation.HomeId);

        Assert.Equal(288, week!.History.Count);
    }

    [Fact]
    public async Task WeatherUndergroundAsksForSevenDaysOfHours()
    {
        var options = AmbientKeys();
        var body = $$"""
            { "observations": [
                { "obsTimeUtc": "{{TestData.Now.AddDays(-3):O}}", "humidityAvg": 50, "imperial": { "tempAvg": 41.5 } },
                { "obsTimeUtc": "{{TestData.Now.AddHours(-1):O}}", "imperial": { "tempAvg": 45 } }
            ] }
            """;
        var http = StubHttp.Json(_ => body);
        var station = new WeatherUndergroundStation(new WeatherStationOptions { Id = "KMEBRUNS32", Name = "Test" }, http, options);

        var week = await Service(http, options, station).GetWeekHistoryAsync("KMEBRUNS32");

        Assert.Contains("/hourly/7day", Assert.Single(http.Requests).RequestUri!.AbsolutePath);
        Assert.Equal([41.5, 45.0], week!.History.Select(point => point.TemperatureF!.Value));
        Assert.Equal(90, week.HistoryMaxGapMinutes);
    }

    [Fact]
    public async Task OpenMeteoAsksForSevenPastDays()
    {
        var options = TestData.Options();
        var hour = TestData.Now.AddHours(-100).ToUnixTimeSeconds();
        var http = StubHttp.Json(url => url.Contains("zippopotam")
            ? """{"places":[{"place name":"Topsham","state abbreviation":"ME","latitude":"43.9","longitude":"-69.9"}]}"""
            : url.Contains("timezone")
                ? """{"timezone":"America/New_York"}"""
                : $$"""{ "hourly": { "time": [{{hour}}], "temperature_2m": [40] } }""");

        var week = await Service(http, options).GetWeekHistoryAsync("om-04086");

        Assert.Equal(StationStatus.Ok, week!.Status);
        Assert.Contains(http.Requests, request => request.RequestUri!.Query.Contains("past_days=7"));
        Assert.Single(week.History);
    }

    [Fact]
    public async Task FailureIsAnErrorWithNoHistory()
    {
        var options = AmbientKeys();
        var http = new StubHttp(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
        var station = new WeatherUndergroundStation(new WeatherStationOptions { Id = "KMEBRUNS32", Name = "Test" }, http, options);

        var week = await Service(http, options, station).GetWeekHistoryAsync("KMEBRUNS32");

        Assert.Equal(StationStatus.Error, week!.Status);
        Assert.NotNull(week.Message);
        Assert.Empty(week.History);
    }

    [Fact]
    public async Task BadIdIsNull()
    {
        var options = TestData.Options();
        var http = StubHttp.Json(_ => "{}");

        Assert.Null(await Service(http, options).GetWeekHistoryAsync("not/valid"));
    }

    [Fact]
    public async Task AmbientWithASolarSensorMeasuresTheSky()
    {
        // 120.5 W/m² at noon in late October is well under the 520 or so a clear sky gives.
        var options = AmbientKeys();
        var http = StubHttp.Json(url => url.Contains("/devices?") ? Devices
            : url.Contains("weather_code") ? """{"current":{"weather_code":0,"is_day":1}}"""
            : "[]");
        var station = TestData.AmbientHome(http, options);

        var report = await Service(http, options, station).GetReportAsync(AmbientWeatherStation.HomeId);

        Assert.Equal(new CurrentSky("Cloudy", "cloudy", true), report!.Sky);
    }

    [Fact]
    public async Task ModelledRainIsKeptOverTheSensor()
    {
        var options = AmbientKeys();
        var http = StubHttp.Json(url => url.Contains("/devices?") ? Devices
            : url.Contains("weather_code") ? """{"current":{"weather_code":63,"is_day":1}}"""
            : "[]");
        var station = TestData.AmbientHome(http, options);

        var report = await Service(http, options, station).GetReportAsync(AmbientWeatherStation.HomeId);

        Assert.Equal(new CurrentSky("Rain", "rain"), report!.Sky);
    }

    [Fact]
    public async Task AmbientWeekStartsBeforeTheCachedDay()
    {
        var options = AmbientKeys();
        var http = StubHttp.Json(url => url.Contains("/devices?") ? Devices : AmbientPage(url));
        var station = TestData.AmbientHome(http, options);
        var service = Service(http, options, station);

        await service.GetReportAsync(AmbientWeatherStation.HomeId);
        var week = await service.GetWeekHistoryAsync(AmbientWeatherStation.HomeId);

        // The report's day is the first page, so the week adds 6 calls and asks nothing twice.
        var history = http.Requests.Where(request => request.RequestUri!.AbsolutePath.Contains(Uri.EscapeDataString(Mac))).ToList();
        Assert.Equal(7, history.Count);
        Assert.Single(history, request => !request.RequestUri!.Query.Contains("endDate"));
        Assert.Equal(7 * 288, week!.History.Count);
    }

    [Fact]
    public async Task WeatherUndergroundWeekDoesNotFetchTheDay()
    {
        var options = AmbientKeys();
        var http = StubHttp.Json(_ => """{ "observations": [] }""");
        var station = new WeatherUndergroundStation(new WeatherStationOptions { Id = "KMEBRUNS32", Name = "Test" }, http, options);

        await Service(http, options, station).GetWeekHistoryAsync("KMEBRUNS32");

        Assert.DoesNotContain(http.Requests, request => request.RequestUri!.AbsolutePath.Contains("all/1day"));
    }

    [Fact]
    public async Task FailedRefreshSaysTheWeekIsLastGoodData()
    {
        var options = AmbientKeys();
        var failing = false;
        var http = new StubHttp(_ => failing
            ? new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""{ "observations": [{ "obsTimeUtc": "{{TestData.Now.AddHours(-1):O}}", "imperial": { "tempAvg": 45 } }] }"""),
            });
        var station = new WeatherUndergroundStation(new WeatherStationOptions { Id = "KMEBRUNS32", Name = "Test" }, http, options);
        var time = new FixedTime(TestData.Now);
        var cache = new WeatherCache();
        var service = new StationService(
            new StationDirectory([station], http, options, TestData.Locations(http, options), time),
            cache,
            options,
            time,
            TestData.Sky(http, options),
            NullLogger<StationService>.Instance);

        await service.GetWeekHistoryAsync("KMEBRUNS32");
        failing = true;
        cache.Remove("station:KMEBRUNS32:week");
        var week = await service.GetWeekHistoryAsync("KMEBRUNS32");

        Assert.Equal(StationStatus.Ok, week!.Status);
        Assert.StartsWith("Showing last good data", week.Message);
        Assert.Single(week.History);
    }

    [Fact]
    public async Task WeatherUndergroundMeasuresTheSkyFromTheReadingAlone()
    {
        // History's 900s are each period's peak; the instant reading of 120 is what the sky is now.
        var options = AmbientKeys();
        var current = $$"""
            { "observations": [{ "obsTimeUtc": "{{TestData.Now:O}}", "solarRadiation": 120, "lat": 43.93, "lon": -69.97,
              "imperial": { "temp": 50 } }] }
            """;
        var history = $$"""
            { "observations": [
                { "obsTimeUtc": "{{TestData.Now.AddMinutes(-10):O}}", "solarRadiationHigh": 900, "imperial": { "tempAvg": 50 } },
                { "obsTimeUtc": "{{TestData.Now.AddMinutes(-5):O}}", "solarRadiationHigh": 900, "imperial": { "tempAvg": 50 } }
            ] }
            """;
        var http = StubHttp.Json(url => url.Contains("weather_code") ? """{"current":{"weather_code":1,"is_day":1}}"""
            : url.Contains("all/1day") ? history
            : current);
        var station = new WeatherUndergroundStation(new WeatherStationOptions { Id = "KMEBRUNS32", Name = "Test", Zip = "04086" }, http, options);

        var report = await Service(http, options, station).GetReportAsync("KMEBRUNS32");

        Assert.Equal(new CurrentSky("Cloudy", "cloudy", true), report!.Sky);
    }
}
