using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Weather.Core.Models;
using Weather.Core.Nearby;
using Weather.Core.Station;

namespace Weather.Core.Tests;

public class NearbyTests
{
    private static readonly GeoPoint Topsham = new(43.9281, -69.9656);

    // TestData.Now is noon EDT on 30 October.
    private static ServiceProvider Services(Func<string, HttpResponseMessage> respond, Dictionary<string, string?>? settings = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["DefaultLocation:Zip"] = "04086",
            ["DefaultLocation:Place"] = "Topsham",
            ["DefaultLocation:State"] = "ME",
            ["DefaultLocation:Latitude"] = "43.9281",
            ["DefaultLocation:Longitude"] = "-69.9656",
            ["DefaultLocation:TimeZoneId"] = "America/New_York",
        };
        foreach (var (key, value) in settings ?? [])
        {
            values[key] = value;
        }

        return new ServiceCollection()
            .AddLogging()
            .AddSingleton<TimeProvider>(new FixedTime(TestData.Now))
            .AddWeatherCore(new ConfigurationBuilder().AddInMemoryCollection(values).Build())
            .AddSingleton<IHttpClientFactory>(new StubHttp(request => respond(request.RequestUri!.ToString())))
            .BuildServiceProvider();
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static HttpResponseMessage Failed() => new(HttpStatusCode.InternalServerError);

    // ---- Nowcast ----

    // Steps from 11:45 to 13:45 EDT, each the 15 minutes before its time.
    private static JsonElement Minutely(double[] water, double[]? snow = null)
    {
        var start = new DateTime(2026, 10, 30, 11, 45, 0);
        var json = new StringBuilder("""{"utc_offset_seconds":-14400,"minutely_15":{"time":[""");
        json.Append(string.Join(',', water.Select((_, i) => $"\"{start.AddMinutes(15 * i):yyyy-MM-dd'T'HH:mm}\"")));
        json.Append("],\"precipitation\":[").Append(string.Join(',', water.Select(value => value.ToString(CultureInfo.InvariantCulture)))).Append(']');
        if (snow is not null)
        {
            json.Append(",\"snowfall\":[").Append(string.Join(',', snow.Select(value => value.ToString(CultureInfo.InvariantCulture)))).Append(']');
        }

        return JsonDocument.Parse(json.Append("}}").ToString()).RootElement;
    }

    [Fact]
    public void RainStartingSaysWhen()
    {
        // Steps ending 11:45 and 12:00 are past; the one ending 12:15 is dry, then rain from 12:15.
        var result = Nowcast.Summarise(Minutely([0.05, 0.05, 0, 0.01, 0.01, 0.01, 0.01]), TestData.Now);

        Assert.Equal((Nowcast.Starting, "Rain", "Light", "2026-10-30T12:15-04:00"), result);
    }

    [Fact]
    public void RainStoppingSaysWhen()
    {
        var result = Nowcast.Summarise(Minutely([0, 0, 0.1, 0.1, 0, 0, 0]), TestData.Now);

        Assert.Equal((Nowcast.Stopping, "Rain", "Heavy", "2026-10-30T12:30-04:00"), result);
    }

    [Fact]
    public void RainAllHourIsContinuing()
    {
        var result = Nowcast.Summarise(Minutely([0, 0, 0.03, 0.03, 0.03, 0.03, 0.03]), TestData.Now);

        Assert.Equal((Nowcast.Continuing, "Rain", "Moderate", null), result);
    }

    [Fact]
    public void ATraceIsNothing()
    {
        Assert.Equal(Nowcast.None, Nowcast.Summarise(Minutely([0, 0.001, 0.002, 0, 0, 0]), TestData.Now).Kind);
    }

    [Fact]
    public void SnowAndMixAreToldApart()
    {
        var snow = Nowcast.Summarise(Minutely([0, 0, 0.02, 0.02, 0.02, 0.02, 0.02], [0, 0, 0.2, 0.2, 0.2, 0.2, 0.2]), TestData.Now);
        var mixed = Nowcast.Summarise(Minutely([0, 0, 0.02, 0.02, 0.02, 0.02, 0.02], [0, 0, 0.02, 0, 0, 0, 0]), TestData.Now);

        Assert.Equal(("Snow", "Moderate"), (snow.Precipitation, snow.Intensity));
        Assert.Equal("Mixed", mixed.Precipitation);
    }

    [Fact]
    public async Task NowcastFailureIsAnError()
    {
        using var services = Services(_ => Failed());

        var report = await services.GetRequiredService<NowcastService>().GetAsync(AmbientWeatherStation.HomeId);

        Assert.Equal(SourceStatus.Error, report!.Status);
        Assert.Equal(Nowcast.None, report.Kind);
    }

    // ---- Air quality ----

    private const string ModelAir = """
        {"utc_offset_seconds":-14400,
         "current":{"time":"2026-10-30T12:00","us_aqi":61,"us_aqi_pm2_5":38,"us_aqi_pm10":12,"us_aqi_ozone":61,"us_aqi_nitrogen_dioxide":5,"us_aqi_carbon_monoxide":2,"us_aqi_sulphur_dioxide":1},
         "hourly":{"time":["2026-10-30T10:00","2026-10-30T11:00","2026-10-30T12:00","2026-10-30T13:00"],"us_aqi":[40,null,61,112]}}
        """;

    private const string AirNowCurrent = """
        [{"dateObserved":"2026-10-30","hourObserved":"11:00","localTimeZone":"EST","reportingAreaName":"Southwest Coast","siteID":"840230056606","siteName":"Portland Ocean Gateway","parameterName":"OZONE","nowcastAQI":30,"aqiCategoryName":"Good","lookupBehavior":"Closest Reading By Pollutant"},
         {"dateObserved":"2026-10-30","hourObserved":"11:00","localTimeZone":"EST","reportingAreaName":"Southwest Coast","siteID":"840230056606","siteName":"Portland Ocean Gateway","parameterName":"PM2.5","nowcastAQI":55,"aqiCategoryName":"Moderate","lookupBehavior":"Closest Reading By Pollutant"},
         {"dateObserved":"2026-10-30","hourObserved":"11:00","localTimeZone":"EST","reportingAreaName":"Southwest Coast","siteID":"230190017","siteName":"Bangor MSS","parameterName":"PM10","nowcastAQI":90,"aqiCategoryName":"Unavailable"}]
        """;

    private const string AirNowForecast = """
        [{"dateIssue":"2026-10-30","dateValid":"2026-10-31","reportingArea":"Southwest Coast","reportingAreaCode":"me002","stateCode":"ME","parameterName":"PM2.5","aqi":-1,"categoryNumber":2,"categoryName":"Moderate","actionDay":false,"discussion":""},
         {"dateIssue":"2026-10-30","dateValid":"2026-10-31","reportingArea":"Southwest Coast","reportingAreaCode":"me002","stateCode":"ME","parameterName":"OZONE","aqi":38,"categoryNumber":1,"categoryName":"Good","actionDay":false,"discussion":""},
         {"dateIssue":"2026-10-30","dateValid":"2026-10-30","reportingArea":"Southwest Coast","reportingAreaCode":"me002","stateCode":"ME","parameterName":"OZONE","aqi":44,"categoryNumber":1,"categoryName":"Good","actionDay":true,"discussion":""},
         {"dateIssue":"2026-10-30","dateValid":"2026-11-02","reportingArea":"Southwest Coast","reportingAreaCode":"me002","stateCode":"ME","parameterName":"OZONE","aqi":-1,"categoryNumber":1,"categoryName":"Good","actionDay":false,"discussion":""},
         {"dateIssue":"2026-10-30","dateValid":"2026-11-02","reportingArea":"Southwest Coast","reportingAreaCode":"me002","stateCode":"ME","parameterName":"PM2.5","aqi":-1,"categoryNumber":1,"categoryName":"Good","actionDay":false,"discussion":""},
         {"dateIssue":"2026-10-30","dateValid":"2026-11-01","reportingArea":"Southwest Coast","reportingAreaCode":"me002","stateCode":"ME","parameterName":"OZONE","aqi":-1,"categoryNumber":7,"categoryName":"Unavailable","actionDay":false,"discussion":""}]
        """;

    [Fact]
    public void ModelledAirIsLedByItsWorstPollutant()
    {
        var (current, hours) = OutdoorAir.ReadModel(JsonDocument.Parse(ModelAir).RootElement, TestData.Now);

        Assert.Equal(new AirReading(61, 2, "Moderate", "Ozone", true, null, "2026-10-30T12:00-04:00"), current);
        // From the hour now falls in, skipping missing hours.
        Assert.Equal([61, 112], hours.Select(hour => hour.Aqi));
        Assert.Equal(3, hours[1].Category);
    }

    [Fact]
    public void AirNowTakesTheWorstPollutant()
    {
        var current = OutdoorAir.ReadAirNowCurrent(JsonDocument.Parse(AirNowCurrent).RootElement);

        // Unavailable readings are skipped, however high.
        Assert.Equal(new AirReading(55, 2, "Moderate", "PM2.5", false, "Southwest Coast (Portland Ocean Gateway)", "2026-10-30T11:00 EST"), current);
        Assert.Null(OutdoorAir.ReadAirNowCurrent(JsonDocument.Parse("[]").RootElement));
    }

    [Fact]
    public void AirNowForecastKeepsEachDatesWorst()
    {
        var days = OutdoorAir.ReadAirNowForecast(JsonDocument.Parse(AirNowForecast).RootElement);

        Assert.Equal(
            [
                new AirForecastDay(new DateOnly(2026, 10, 30), 44, 1, "Good", "Ozone", true),
                new AirForecastDay(new DateOnly(2026, 10, 31), null, 2, "Moderate", "PM2.5", false),
                // Two pollutants both forecast only as Good: neither leads.
                new AirForecastDay(new DateOnly(2026, 11, 2), null, 1, "Good", null, false),
            ],
            days);
    }

    [Fact]
    public async Task AirNowIsPreferredWithAKey()
    {
        var urls = new List<string>();
        using var services = Services(
            url =>
            {
                urls.Add(url);
                return Json(url.Contains("observation") ? AirNowCurrent : url.Contains("airnowapi") ? AirNowForecast : ModelAir);
            },
            new() { ["AirNow:ApiKey"] = "secret-airnow" });

        var report = await services.GetRequiredService<AirQualityService>().GetAsync(AmbientWeatherStation.HomeId);

        Assert.Equal(SourceStatus.Ok, report!.Status);
        Assert.False(report.Current!.Modelled);
        Assert.Equal(3, report.Forecast.Count);
        Assert.NotEmpty(report.Hours);
        Assert.Contains(urls, url => url.Contains("/aq/observation/current/ziplatLong?") && url.Contains("api_key=secret-airnow"));
        Assert.Contains(urls, url => url.Contains("/aq/forecast/current/?"));
    }

    [Fact]
    public async Task OneAirNowCallFailingKeepsTheOther()
    {
        var key = new Dictionary<string, string?> { ["AirNow:ApiKey"] = "secret-airnow" };
        using var forecastDown = Services(url => url.Contains("/forecast/") ? Failed() : Json(url.Contains("observation") ? AirNowCurrent : ModelAir), key);
        using var readingDown = Services(url => url.Contains("observation") ? Failed() : Json(url.Contains("airnowapi") ? AirNowForecast : ModelAir), key);

        var withoutForecast = await forecastDown.GetRequiredService<AirQualityService>().GetAsync(AmbientWeatherStation.HomeId);
        var withoutReading = await readingDown.GetRequiredService<AirQualityService>().GetAsync(AmbientWeatherStation.HomeId);

        // A measured reading is never swapped for the model because the forecast failed.
        Assert.False(withoutForecast!.Current!.Modelled);
        Assert.Empty(withoutForecast.Forecast);
        Assert.True(withoutReading!.Current!.Modelled);
        Assert.Equal(3, withoutReading.Forecast.Count);
    }

    [Fact]
    public async Task WithoutAKeyOrWhenAirNowFailsTheModelStandsIn()
    {
        using var keyless = Services(url => url.Contains("airnowapi") ? throw new InvalidOperationException("no calls") : Json(ModelAir));
        using var failing = Services(url => url.Contains("airnowapi") ? Failed() : Json(ModelAir), new() { ["AirNow:ApiKey"] = "secret-airnow" });

        var withoutKey = await keyless.GetRequiredService<AirQualityService>().GetAsync(AmbientWeatherStation.HomeId);
        var afterFailure = await failing.GetRequiredService<AirQualityService>().GetAsync(AmbientWeatherStation.HomeId);

        Assert.True(withoutKey!.Current!.Modelled);
        Assert.True(afterFailure!.Current!.Modelled);
        Assert.Empty(afterFailure.Forecast);
    }

    [Fact]
    public async Task NoAirAtAllIsAnError()
    {
        using var services = Services(_ => Failed());

        var report = await services.GetRequiredService<AirQualityService>().GetAsync(AmbientWeatherStation.HomeId);

        Assert.Equal(SourceStatus.Error, report!.Status);
        Assert.Null(report.Current);
    }

    // ---- Aurora ----

    [Fact]
    public void TopshamNeedsAboutKp5()
    {
        Assert.InRange(Aurora.MagneticLatitude(Topsham), 52.5, 54);
        Assert.Equal(5, Aurora.KpNeeded(Topsham));
        // Fairbanks sits under the oval, so almost any night will do.
        Assert.True(Aurora.KpNeeded(new GeoPoint(64.84, -147.72)) <= 1);
    }

    [Fact]
    public void TonightIsEightToFourSolarTime()
    {
        // Topsham's solar time is about 4h40m behind UTC, so 8pm solar is about 00:40 UTC.
        var (start, end) = Aurora.Tonight(Topsham, TestData.Now);
        Assert.Equal(new DateTimeOffset(2026, 10, 31, 0, 40, 0, TimeSpan.Zero), start, TimeSpan.FromMinutes(1));
        Assert.Equal(TimeSpan.FromHours(8), end - start);

        // At 2am solar the night already under way is tonight.
        var (lateStart, _) = Aurora.Tonight(Topsham, new DateTimeOffset(2026, 10, 31, 6, 40, 0, TimeSpan.Zero));
        Assert.Equal(start, lateStart);
    }

    [Fact]
    public void TheHighestOverlappingKpCounts()
    {
        var start = new DateTimeOffset(2026, 10, 31, 0, 40, 0, TimeSpan.Zero);
        KpPeriod[] periods =
        [
            new(new DateTimeOffset(2026, 10, 30, 21, 0, 0, TimeSpan.Zero), 7),
            new(new DateTimeOffset(2026, 10, 31, 0, 0, 0, TimeSpan.Zero), 4.33),
            new(new DateTimeOffset(2026, 10, 31, 6, 0, 0, TimeSpan.Zero), 5.67),
            new(new DateTimeOffset(2026, 10, 31, 9, 0, 0, TimeSpan.Zero), 8),
        ];

        Assert.Equal(5.67, Aurora.MaxKp(periods, start, start.AddHours(8)));
    }

    [Fact]
    public void TheChanceLooksPolewardWithinView()
    {
        var grid = new byte[360, 181];
        // 290°E is 70°W. A 30% band at 50°N is in view from 44°N; 60% at 55°N isn't.
        grid[290, 50 + 90] = 30;
        grid[290, 55 + 90] = 60;

        Assert.Equal(30, Aurora.ChanceInView(grid, Topsham));
    }

    private static string Kp(params (string Time, double Kp, string Kind)[] periods) =>
        "[" + string.Join(',', periods.Select(period =>
            string.Create(CultureInfo.InvariantCulture, $$"""{"time_tag":"{{period.Time}}","kp":{{period.Kp}},"observed":"{{period.Kind}}","noaa_scale":null}"""))) + "]";

    private const string Ovation = """{"Observation Time":"2026-10-30T15:50:00Z","coordinates":[[290,50,12],[290,44,0]]}""";

    [Fact]
    public async Task AStormTonightIsPossible()
    {
        var kp = Kp(("2026-10-30T15:00:00", 3, "observed"), ("2026-10-31T03:00:00", 6.33, "predicted"));
        using var services = Services(url => Json(url.Contains("k-index") ? kp : Ovation));

        var report = await services.GetRequiredService<AuroraService>().GetAsync(AmbientWeatherStation.HomeId);

        Assert.Equal(SourceStatus.Ok, report!.Status);
        Assert.Equal(6.33, report.TonightKp);
        Assert.Equal(5, report.KpNeeded);
        Assert.True(report.PossibleTonight);
        // Noon isn't night, so there's no chance now.
        Assert.False(report.Night);
        Assert.Null(report.ChanceNow);
    }

    [Fact]
    public async Task AQuietNightIsNotPossible()
    {
        var kp = Kp(("2026-10-31T03:00:00", 4.33, "predicted"));
        using var services = Services(url => Json(url.Contains("k-index") ? kp : Ovation));

        var report = await services.GetRequiredService<AuroraService>().GetAsync(AmbientWeatherStation.HomeId);

        Assert.False(report!.PossibleTonight);
    }

    [Fact]
    public async Task AuroraFailureIsAnError()
    {
        using var services = Services(url => url.Contains("k-index") ? Failed() : Json(Ovation));

        var report = await services.GetRequiredService<AuroraService>().GetAsync(AmbientWeatherStation.HomeId);

        Assert.Equal(SourceStatus.Error, report!.Status);
        Assert.False(report.PossibleTonight);
    }

    // ---- Rivers ----

    private static string Gauge(string id, string name, double latitude, double longitude, string pedts, double primary, string unit, double secondary, string category, double forecast = -999) =>
        string.Create(CultureInfo.InvariantCulture, $$$"""
            {"lid":"{{{id}}}","name":"{{{name}}}","latitude":{{{latitude}}},"longitude":{{{longitude}}},"pedts":{"observed":"{{{pedts}}}","forecast":"X"},
             "status":{"observed":{"primary":{{{primary}}},"primaryUnit":"{{{unit}}}","secondary":{{{secondary}}},"secondaryUnit":"kcfs","floodCategory":"{{{category}}}","validTime":"2026-10-30T15:15:00Z"},
                       "forecast":{"primary":{{{forecast}}},"primaryUnit":"ft","secondary":-999,"secondaryUnit":"kcfs","floodCategory":"no_flooding","validTime":"2026-10-30T18:00:00Z"}}
            }
            """);

    private static readonly string GaugeList = "{\"gauges\":[" + string.Join(',',
        Gauge("AUBM1", "Androscoggin River at Auburn", 44.0722, -70.2081, "HGIRG", 3.82, "ft", 4.54, "no_flooding", 3.7),
        Gauge("BAHM1", "Bath Tide Gage (MLLW)", 43.8943, -69.81, "HMIRZ", 2.2, "ft", -999, "no_flooding"),
        Gauge("CPEM1", "Atlantic Coast at Saco (IN MLLW)", 43.46, -70.38, "HGIRG", 3.5, "ft", -999, "no_flooding"),
        Gauge("TCRM1", "Nezinscot River at Turner Center", 44.27, -70.24, "HGIRG", -999, "", -999, "obs_not_current"),
        Gauge("NWFM1", "Sheepscot River at North Whitefield", 44.10, -69.70, "HGIRG", 2.57, "ft", -999, "no_flooding"),
        Gauge("WBXM1", "Saco River at West Buxton", 43.66, -70.6, "QTIRZ", 2.481, "kcfs", -999, "no_flooding"),
        Gauge("HALM1", "Kennebec River at Hallowell", 44.15, -69.85, "HGIRG", 1.32, "ft", -999, "action"),
        Gauge("BHLM1", "Androscoggin River at Bethel", 44.4, -70.79, "HGIRG", 4.64, "ft", -999, "not_defined")) + "]}";

    [Fact]
    public void TheNearestRiverGaugesWithReadingsAreKept()
    {
        var gauges = Rivers.ReadNearest(GaugeList, Topsham);

        // Tide and coastal gauges, a gauge without a current reading and gauges beyond 25 miles are left out.
        Assert.Equal(["AUBM1", "HALM1", "NWFM1"], gauges.Select(gauge => gauge.Id));
        Assert.Equal(3.82, gauges[0].StageFt);
        Assert.Equal(4540, gauges[0].FlowCfs);
        Assert.True(gauges[0].HasForecast);
        Assert.False(gauges[1].HasForecast);
    }

    [Fact]
    public void AFlowOnlyGaugeGivesCfs()
    {
        var list = "{\"gauges\":[" + Gauge("WBXM1", "Saco River at West Buxton", 43.9, -70.0, "QTIRZ", 2.481, "kcfs", -999, "no_flooding") + "]}";

        var gauge = Assert.Single(Rivers.ReadNearest(list, Topsham));

        Assert.Null(gauge.StageFt);
        Assert.Equal(2481, gauge.FlowCfs);
    }

    private const string Detail = """{"flood":{"stageUnits":"ft","categories":{"major":{"stage":20,"flow":76800},"moderate":{"stage":17,"flow":63647},"minor":{"stage":14,"flow":48968},"action":{"stage":11,"flow":33700}}}}""";

    private const string Forecast = """
        {"primaryUnits":"ft","secondaryUnits":"kcfs","data":[
          {"validTime":"2026-10-30T12:00:00Z","primary":16,"secondary":60},
          {"validTime":"2026-10-30T18:00:00Z","primary":9,"secondary":30},
          {"validTime":"2026-10-31T06:00:00Z","primary":14.5,"secondary":50},
          {"validTime":"2026-10-31T18:00:00Z","primary":12,"secondary":40}]}
        """;

    [Fact]
    public void FloodStagesAndCategoriesAreRead()
    {
        var stages = Rivers.ReadStages(Detail);

        Assert.Equal(new RiverStages(11, 14, 17, 20), stages);
        Assert.Equal("minor", Rivers.CategoryOf(14.5, stages));
        Assert.Equal("action", Rivers.CategoryOf(11, stages));
        Assert.Equal("no_flooding", Rivers.CategoryOf(3, stages));
        Assert.Equal("not_defined", Rivers.CategoryOf(3, new RiverStages(null, null, null, null)));
    }

    [Fact]
    public async Task TheCrestIsTheHighestPointStillToCome()
    {
        using var services = Services(url =>
            url.Contains("stageflow") ? Json(Forecast)
            : url.Contains("/gauges/") ? Json(Detail)
            : Json(GaugeList));

        var report = await services.GetRequiredService<RiverService>().GetAsync(AmbientWeatherStation.HomeId);

        Assert.Equal(SourceStatus.Ok, report!.Status);
        var auburn = report.Gauges[0];
        // The 16 ft point is already past.
        Assert.Equal(new RiverCrest(14.5, 50000, new DateTimeOffset(2026, 10, 31, 6, 0, 0, TimeSpan.Zero), "minor"), auburn.Crest);
        Assert.Equal(14, auburn.Stages!.Minor);
        Assert.Null(report.Gauges[1].Crest);
    }

    [Fact]
    public void ACrestIsRankedByStageOrFlowNeverBoth()
    {
        var at = TestData.Now.AddHours(3);
        RiverCrest[] mixed = [new(12.0, null, at, null), new(null, 1200, at.AddHours(1), null), new(13.5, 900, at.AddHours(2), null)];
        RiverCrest[] flows = [new(null, 1200, at, null), new(null, 1500, at.AddHours(1), null)];

        Assert.Equal(13.5, Rivers.Highest(mixed)!.StageFt);
        Assert.Equal(1500, Rivers.Highest(flows)!.FlowCfs);
        Assert.Null(Rivers.Highest([]));
    }

    [Fact]
    public void AFallingRiverHasNoCrest()
    {
        var gauge = new Rivers.Listed("AUBM1", "Auburn", 15.6, 3.82, 4540, TestData.Now, "no_flooding", true);

        Assert.False(Rivers.Rises(new RiverCrest(3.7, 4280, TestData.Now.AddHours(2), null), gauge));
        Assert.True(Rivers.Rises(new RiverCrest(4.1, 5000, TestData.Now.AddHours(2), null), gauge));
    }

    [Fact]
    public async Task AGaugeShowsWithoutItsDetail()
    {
        using var services = Services(url => url.Contains("/gauges/") ? Failed() : Json(GaugeList));

        var report = await services.GetRequiredService<RiverService>().GetAsync(AmbientWeatherStation.HomeId);

        Assert.Equal(SourceStatus.Ok, report!.Status);
        Assert.Equal(3, report.Gauges.Count);
        Assert.All(report.Gauges, gauge => Assert.Null(gauge.Stages));
    }

    [Fact]
    public async Task AFailedGaugeListIsAnError()
    {
        using var services = Services(_ => Failed());

        var report = await services.GetRequiredService<RiverService>().GetAsync(AmbientWeatherStation.HomeId);

        Assert.Equal(SourceStatus.Error, report!.Status);
        Assert.Empty(report.Gauges);
    }

    [Fact]
    public async Task ABadIdIsNullForEveryReport()
    {
        using var services = Services(_ => Failed());

        Assert.Null(await services.GetRequiredService<NowcastService>().GetAsync("not/valid"));
        Assert.Null(await services.GetRequiredService<AirQualityService>().GetAsync("not/valid"));
        Assert.Null(await services.GetRequiredService<AuroraService>().GetAsync("not/valid"));
        Assert.Null(await services.GetRequiredService<RiverService>().GetAsync("not/valid"));
    }
}
