using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Weather.Core.DailyForecast;
using Weather.Core.Models;
using Weather.Core.Station;

namespace Weather.Core.Tests;

public class WeatherUndergroundOutlookTests
{
    private static readonly DateOnly Today = new(2026, 10, 30);
    private static readonly DateOnly Tomorrow = new(2026, 10, 31);
    private static readonly DateOnly DayAfter = new(2026, 11, 1);

    // Open-Meteo has three days, and Weather Underground only the first two.
    private const string OpenMeteo = """
        {
            "timezone": "America/New_York",
            "utc_offset_seconds": -14400,
            "daily": {
                "time": ["2026-10-30", "2026-10-31", "2026-11-01"],
                "weather_code": [0, 0, 0],
                "temperature_2m_max": [50, 51, 52],
                "temperature_2m_min": [30, 31, 32],
                "sunrise": ["2026-10-30T07:14", "2026-10-31T07:15", "2026-11-01T07:16"],
                "sunset": ["2026-10-30T17:31", "2026-10-31T17:30", "2026-11-01T17:29"],
                "precipitation_sum": [0.5, 0.5, 0.5],
                "snowfall_sum": [0, 0, 0],
                "precipitation_probability_max": [5, 5, 5],
                "wind_speed_10m_max": [3, 3, 3],
                "wind_direction_10m_dominant": [10, 10, 10],
                "uv_index_max": [2, 2, 2]
            },
            "hourly": {
                "time": ["2026-10-30T13:00", "2026-10-30T16:00", "2026-10-30T20:00", "2026-10-31T12:00", "2026-11-01T12:00"],
                "weather_code": [0, 0, 0, 0, 0],
                "is_day": [1, 1, 0, 1, 1],
                "temperature_2m": [48, 49, 40, 50, 51]
            }
        }
        """;

    // Shaped like a live response of 2026-12-26.
    private const string Underground = """
        {
            "calendarDayTemperatureMax": [45, 49],
            "calendarDayTemperatureMin": [31, 28],
            "temperatureMax": [44, 47],
            "temperatureMin": [29, 34],
            "validTimeLocal": ["2026-10-30T07:00:00-0400", "2026-10-31T07:00:00-0400"],
            "daypart": [{
                "iconCode": [30, 29, 12, 16],
                "narrative": ["Sunny early. High 44F.", "Partly cloudy skies. Low 29F.", "Rain. High 47F.", "Snow. Low 34F."],
                "precipChance": [1, 7, 60, 90],
                "qpf": [0.0, 0.01, 0.2, 0.31],
                "qpfSnow": [0.0, 0.0, 0.0, 2.5],
                "temperature": [44, 29, 47, 34],
                "uvIndex": [1, 0, 3, 0],
                "windDirection": [222, 242, 17, 40],
                "windSpeed": [11, 7, 2, 8],
                "wxPhraseLong": ["Partly Cloudy", "Partly Cloudy", "Rain/Wind", "Snow"]
            }]
        }
        """;

    // What Weather Underground sends once today's day part is over: null for all of its values.
    private static readonly string Evening = Underground
        .Replace("\"temperatureMax\": [44, 47]", "\"temperatureMax\": [null, 47]")
        .Replace("[30, 29, 12, 16]", "[null, 29, 12, 16]")
        .Replace("\"Sunny early. High 44F.\"", "null")
        .Replace("[1, 7, 60, 90]", "[null, 7, 60, 90]")
        .Replace("[0.0, 0.01, 0.2, 0.31]", "[null, 0.01, 0.2, 0.31]")
        .Replace("[44, 29, 47, 34]", "[null, 29, 47, 34]")
        .Replace("[\"Partly Cloudy\", \"Partly Cloudy\",", "[null, \"Partly Cloudy\",");

    private const string Points = """{"properties":{"forecast":"https://api.weather.gov/gridpoints/GYX/80,72/forecast"}}""";

    private const string Periods = """
        {"properties":{"periods":[
            {"startTime":"2026-10-30T06:00:00-04:00","isDaytime":true,"detailedForecast":"NWS today."},
            {"startTime":"2026-10-30T18:00:00-04:00","isDaytime":false,"detailedForecast":"NWS tonight."},
            {"startTime":"2026-11-01T06:00:00-05:00","isDaytime":true,"detailedForecast":"NWS Sunday."}
        ]}}
        """;

    private static bool IsUnderground(HttpRequestMessage request) => request.RequestUri!.AbsolutePath.StartsWith("/v3/wx/forecast/");

    private static StubHttp Http(string? underground = Underground) => new(request =>
    {
        var url = request.RequestUri!.ToString();
        if (IsUnderground(request) && underground is null)
        {
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        }

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                IsUnderground(request) ? underground!
                : url.Contains("api.open-meteo.com") ? OpenMeteo
                : url.Contains("/points/") ? Points
                : url.Contains("gridpoints") ? Periods
                : "{}"),
        };
    });

    // Noon in New York unless given.
    private static DailyForecastService Service(IHttpClientFactory http, string? key = "secret-wu", DateTimeOffset? now = null)
    {
        var options = TestData.Options(options => options.WeatherUnderground.ApiKey = key);
        var time = new FixedTime(now ?? TestData.Now);
        var cache = new WeatherCache();
        return new DailyForecastService(
            new StationDirectory([TestData.AmbientHome(http, options, time)], http, options, TestData.Locations(http, options), time),
            new StationLocator(cache),
            new OpenMeteoOutlook(http, options),
            new WeatherUndergroundOutlook(http, options),
            new NwsDescriptions(http, cache),
            new NwsDiscussion(http, cache),
            new UsnoMoon(http),
            new SolsticeDaylight(http),
            cache,
            options,
            time,
            NullLogger<DailyForecastService>.Instance);
    }

    [Fact]
    public async Task ReplacesTheDaysItHasAndLeavesTheRest()
    {
        var http = Http();
        var report = (await Service(http).GetAsync())!;

        Assert.Equal((SourceStatus.Ok, null), (report.Status, report.Message));
        Assert.Equal([true, true, false], report.Days.Select(day => day.WeatherUnderground));
        Assert.Equal([44, 47, 52], report.Days.Select(day => day.HighF));
        Assert.Equal([29, 34, 32], report.Days.Select(day => day.LowF));

        // For the almanac.
        Assert.Equal([45, 49, 52], report.Days.Select(day => day.CalendarHighF));
        Assert.Equal([31, 28, 32], report.Days.Select(day => day.CalendarLowF));

        var tomorrow = report.Days[1];
        Assert.Equal(("Rain / Wind", "rain"), (tomorrow.Conditions, tomorrow.Icon));
        Assert.Equal((90, 0.51, 2.5), (tomorrow.PrecipChancePercent, tomorrow.PrecipIn, tomorrow.SnowIn));
        Assert.Equal((8d, 40, 3d), (tomorrow.WindMph, tomorrow.WindDirectionDegrees, tomorrow.UvIndex));
        Assert.Equal("2026-10-31T07:15", tomorrow.Sunrise);
        Assert.True(tomorrow.HasHourly);

        var query = Assert.Single(http.Requests, IsUnderground).RequestUri!;
        Assert.Contains("/daily/5day", query.AbsolutePath);
        Assert.Contains("geocode=43.9281,-69.9656", Uri.UnescapeDataString(query.Query));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("secret-wu", false)]
    [InlineData("secret-wu", true, "{\"unexpected\":true}")]
    public async Task WithoutItEveryDayIsOpenMeteosAndNothingFails(string? key, bool answers, string body = Underground)
    {
        var http = Http(answers ? body : null);
        var service = Service(http, key);
        var report = (await service.GetAsync())!;

        Assert.Equal((SourceStatus.Ok, null), (report.Status, report.Message));
        Assert.DoesNotContain(report.Days, day => day.WeatherUnderground);
        Assert.Equal([50, 51, 52], report.Days.Select(day => day.HighF));
        Assert.NotNull(await service.GetWatchForecastAsync());
        Assert.Equal(key is null ? 0 : 1, http.Requests.Count(IsUnderground));

        var detail = (await service.GetDayAsync(Today))!;
        Assert.Equal(("NWS today.", false), (detail.DayDescription, detail.DayFromWeatherUnderground));
    }

    [Fact]
    public async Task ItIsAskedAtTheSameTimeAsOpenMeteo()
    {
        var report = (await Service(new OpenMeteoWaitsForUnderground()).GetAsync().WaitAsync(TimeSpan.FromSeconds(10)))!;

        Assert.Equal(SourceStatus.Ok, report.Status);
        Assert.True(report.Days[0].WeatherUnderground);
    }

    /// <summary>Open-Meteo answers only once Weather Underground has been asked, so asking in turn would never finish.</summary>
    private sealed class OpenMeteoWaitsForUnderground : HttpMessageHandler, IHttpClientFactory
    {
        private readonly TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (IsUnderground(request))
            {
                asked.TrySetResult();
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Underground) };
            }

            await asked.Task.WaitAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(OpenMeteo) };
        }
    }

    [Fact]
    public async Task StationLookedUpAsOpenMeteoNeverSpendsTheQuota()
    {
        var http = Http();

        await Service(http).GetAsync("om-04086");

        Assert.DoesNotContain(http.Requests, IsUnderground);
    }

    [Fact]
    public async Task TodaysSkyIsItsDayPartUntilThatEnds()
    {
        var noon = (await Service(Http()).GetAsync())!.Days[0];
        Assert.Equal(("Partly Cloudy", 7, 0.01), (noon.Conditions, noon.PrecipChancePercent, noon.PrecipIn));

        // 4pm, after the day part has gone but before sunset: only the high and low are Weather Underground's,
        // and the high is the calendar day's.
        var afternoon = (await Service(Http(Evening), now: TestData.Now.AddHours(4)).GetAsync())!.Days[0];
        Assert.Equal((45, 29, true), (afternoon.HighF, afternoon.LowF, afternoon.WeatherUnderground));
        Assert.Equal(("Sunny", "clear", 5, 0.5, 3d), (afternoon.Conditions, afternoon.Icon, afternoon.PrecipChancePercent, afternoon.PrecipIn, afternoon.WindMph));

        // 6pm with a day part still cached: it's never shown after sunset.
        var evening = (await Service(Http(), now: TestData.Now.AddHours(6)).GetAsync())!.Days[0];
        Assert.Equal(("Clear", "clear-night", 44), (evening.Conditions, evening.Icon, evening.HighF));
    }

    [Fact]
    public async Task DescriptionsBringTheirOwnAmountsAndNeedNoNwsCall()
    {
        var http = Http();
        var detail = (await Service(http).GetDayAsync(Tomorrow))!;

        Assert.Equal(("Rain. High 47F.", "Snow. Low 34F."), (detail.DayDescription, detail.NightDescription));
        Assert.Equal((true, true), (detail.DayFromWeatherUnderground, detail.NightFromWeatherUnderground));
        Assert.Equal(new PeriodPrecip(60, 0.2, 0), detail.DayPrecip);
        Assert.Equal(new PeriodPrecip(90, 0.31, 2.5), detail.NightPrecip);
        Assert.DoesNotContain(http.Requests, request => request.RequestUri!.Host == "api.weather.gov");
    }

    [Fact]
    public async Task NwsDescribesWhateverItDoesNot()
    {
        var today = (await Service(Http(Evening), now: TestData.Now.AddHours(4)).GetDayAsync(Today))!;
        Assert.Equal(("NWS today.", "Partly cloudy skies. Low 29F."), (today.DayDescription, today.NightDescription));
        Assert.Equal((false, true), (today.DayFromWeatherUnderground, today.NightFromWeatherUnderground));

        var later = (await Service(Http()).GetDayAsync(DayAfter))!;
        Assert.Equal(("NWS Sunday.", false), (later.DayDescription, later.DayFromWeatherUnderground));
    }

    [Fact]
    public async Task TheWatchGetsTheSameHighsAndLows()
    {
        var forecast = (await Service(Http()).GetWatchForecastAsync())!;

        Assert.Equal([44d, 47d, 52d], forecast.Days.Select(day => day.HighF!.Value));
        Assert.Equal("rain", forecast.Days[1].Icon);
    }

    [Fact]
    public void EveryIconCodeIsASkyExceptWindFrigidAndMissing()
    {
        string[] known =
        [
            "clear", "clear-night", "mostly-clear", "mostly-clear-night", "partly-cloudy", "partly-cloudy-night",
            "cloudy", "fog", "drizzle", "rain", "sleet", "snow", "storm",
        ];

        var none = Enumerable.Range(0, 48).Where(code => WeatherUndergroundOutlook.Icon(code) is null);
        Assert.Equal([23, 24, 25, 44], none);
        Assert.All(Enumerable.Range(0, 48).Select(code => WeatherUndergroundOutlook.Icon(code)).OfType<string>(), icon => Assert.Contains(icon, known));
        Assert.Null(WeatherUndergroundOutlook.Icon(null));
    }
}
