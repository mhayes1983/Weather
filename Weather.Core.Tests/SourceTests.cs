using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using Weather.Core.Models;
using Weather.Core.Snow;
using Weather.Core.Sources;

namespace Weather.Core.Tests;

public class SourceTests
{
    private static readonly FixedTime Time = new(TestData.Now);
    private static readonly DateTime HourlyStart = new(2026, 10, 29, 0, 0, 0);

    private static string Hourly(IReadOnlyList<double?> temperatures)
    {
        var times = Enumerable.Range(0, temperatures.Count).Select(hour => $"\"{HourlyStart.AddHours(hour):yyyy-MM-dd'T'HH:mm}\"");
        var values = temperatures.Select(value => value?.ToString(CultureInfo.InvariantCulture) ?? "null");
        return $$$"""{"hourly":{"time":[{{{string.Join(',', times)}}}],"temperature_2m":[{{{string.Join(',', values)}}}]}}""";
    }

    [Fact]
    public async Task OpenMeteoUsesTheAfternoonHighAndMorningLow()
    {
        // Three days of hours from midnight on Oct 29.
        var temperatures = Enumerable.Repeat<double?>(50, 72).ToArray();
        temperatures[22] = 41.4; // Oct 29, 10pm: the night before Oct 30
        temperatures[26] = 70;   // Oct 30, 2am: warm, but not the afternoon
        temperatures[38] = 64.6; // Oct 30, 2pm
        temperatures[46] = 30;   // Oct 30, 10pm: the night before Oct 31
        var http = StubHttp.Json(_ => Hourly(temperatures));
        var source = new OpenMeteoSource(new ColumnDescriptor("ecmwf", "ECMWF"), "ecmwf_ifs025", OpenMeteoSource.ForecastEndpoint, ["ecmwf_ifs025"], http, new WeatherCache(), TestData.Options(), Time);

        var result = await source.GetDailyTemperaturesAsync(TestData.Topsham, default);

        // Oct 29 has no low because its evening before isn't in the response.
        Assert.Equal(
            [
                new DailyTemperatures(new DateOnly(2026, 10, 29), 50, null),
                new DailyTemperatures(new DateOnly(2026, 10, 30), 65, 41),
                new DailyTemperatures(new DateOnly(2026, 10, 31), 50, 30),
            ],
            result.Days);
        Assert.Contains("models=ecmwf_ifs025", http.Requests[0].RequestUri!.Query);
        Assert.Contains("hourly=temperature_2m", http.Requests[0].RequestUri!.Query);
        Assert.Contains("past_days=1", http.Requests[0].RequestUri!.Query);
    }

    [Fact]
    public async Task OpenMeteoModelsShareOneCallAndReadTheirOwnSeries()
    {
        var times = string.Join(',', Enumerable.Range(0, 48).Select(hour => $"\"{HourlyStart.AddHours(hour):yyyy-MM-dd'T'HH:mm}\""));
        var http = StubHttp.Json(_ => $$$"""
            {"hourly":{"time":[{{{times}}}],
              "temperature_2m_gfs_seamless":[{{{string.Join(',', Enumerable.Repeat(40, 48))}}}],
              "temperature_2m_gem_seamless":[{{{string.Join(',', Enumerable.Repeat(60, 48))}}}]}}
            """);
        string[] models = ["gfs_seamless", "gem_seamless"];
        var cache = new WeatherCache();
        OpenMeteoSource Source(string model) =>
            new(new ColumnDescriptor(model, model), model, OpenMeteoSource.ForecastEndpoint, models, http, cache, TestData.Options(), Time);

        var gfs = await Source("gfs_seamless").GetDailyTemperaturesAsync(TestData.Topsham, default);
        var gem = await Source("gem_seamless").GetDailyTemperaturesAsync(TestData.Topsham, default);

        Assert.Equal(40, gfs.Days[^1].HighF);
        Assert.Equal(60, gem.Days[^1].HighF);
        Assert.Contains("models=gfs_seamless,gem_seamless", Assert.Single(http.Requests).RequestUri!.Query);
    }

    [Fact]
    public async Task OpenMeteoLeavesOutAWindowTheModelDoesNotCover()
    {
        // The model ends at noon on Oct 30, partway through that afternoon.
        var temperatures = Enumerable.Range(0, 48).Select(hour => hour < 36 ? (double?)50 : null).ToArray();
        var http = StubHttp.Json(_ => Hourly(temperatures));
        var source = new OpenMeteoSource(new ColumnDescriptor("gem", "GEM"), "gem_seamless", OpenMeteoSource.ForecastEndpoint, ["gem_seamless"], http, new WeatherCache(), TestData.Options(), Time);

        var result = await source.GetDailyTemperaturesAsync(TestData.Topsham, default);

        Assert.Equal(
            [new DailyTemperatures(new DateOnly(2026, 10, 29), 50, null), new DailyTemperatures(new DateOnly(2026, 10, 30), null, 50)],
            result.Days);
    }

    [Fact]
    public async Task OpenMeteoEnsembleMeanUsesTheEnsembleEndpoint()
    {
        var http = StubHttp.Json(_ => Hourly(Enumerable.Repeat<double?>(50, 48).ToArray()));
        var source = new OpenMeteoSource(
            SourceColumns.WeatherNext,
            "google_weathernext2_ensemble_mean",
            OpenMeteoSource.EnsembleEndpoint,
            ["google_weathernext2_ensemble_mean"],
            http,
            new WeatherCache(),
            TestData.Options(),
            Time);

        var result = await source.GetDailyTemperaturesAsync(TestData.Topsham, default);

        Assert.Equal(new DailyTemperatures(new DateOnly(2026, 10, 30), 50, 50), result.Days[^1]);
        Assert.StartsWith("https://ensemble-api.open-meteo.com/v1/ensemble?", http.Requests[0].RequestUri!.ToString());
        Assert.Contains("models=google_weathernext2_ensemble_mean", http.Requests[0].RequestUri!.Query);
    }

    [Fact]
    public async Task NwsPutsEachNightsLowOnTheMorningItEnds()
    {
        var http = StubHttp.Json(url => url.Contains("/points/")
            ? """{"properties":{"forecast":"https://api.weather.gov/gridpoints/GYX/80,72/forecast"}}"""
            : """
            {"properties":{"periods":[
              {"isDaytime":false,"startTime":"2026-10-30T18:00:00-04:00","temperature":38},
              {"isDaytime":true,"startTime":"2026-10-31T06:00:00-04:00","temperature":52},
              {"isDaytime":false,"startTime":"2026-10-31T18:00:00-04:00","temperature":35}
            ]}}
            """);
        var source = new NwsSource(http, new WeatherCache(), TestData.Options(), Time);

        var result = await source.GetDailyTemperaturesAsync(TestData.Topsham, default);

        // An evening forecast has no high for today, and tonight's low belongs to tomorrow.
        Assert.Equal(
            [new DailyTemperatures(new DateOnly(2026, 10, 31), 52, 38), new DailyTemperatures(new DateOnly(2026, 11, 1), null, 35)],
            result.Days);
        Assert.Contains("/points/43.9281,-69.9656", http.Requests[0].RequestUri!.ToString());
    }

    [Fact]
    public async Task NwsKeepsAnOvernightPeriodAfterMidnightOnItsOwnDate()
    {
        var http = StubHttp.Json(url => url.Contains("/points/")
            ? """{"properties":{"forecast":"https://api.weather.gov/gridpoints/GYX/80,72/forecast"}}"""
            : """
            {"properties":{"periods":[
              {"isDaytime":false,"startTime":"2026-10-30T02:00:00-04:00","temperature":36},
              {"isDaytime":true,"startTime":"2026-10-30T06:00:00-04:00","temperature":55}
            ]}}
            """);
        var source = new NwsSource(http, new WeatherCache(), TestData.Options(), Time);

        var result = await source.GetDailyTemperaturesAsync(TestData.Topsham, default);

        Assert.Equal([new DailyTemperatures(new DateOnly(2026, 10, 30), 55, 36)], result.Days);
    }

    [Fact]
    public async Task WeatherUndergroundUsesDayPartsForTheAfternoonHighAndMorningLow()
    {
        // Today's day part is null in the evening. Each night's low is the next date's morning low.
        var http = StubHttp.Json(_ => """
            {"validTimeLocal":["2026-10-30T07:00:00-0400","2026-10-31T07:00:00-0400"],
             "calendarDayTemperatureMax":[70,66],"calendarDayTemperatureMin":[30,30],
             "daypart":[{"dayOrNight":[null,"N","D","N"],"temperature":[null,41,66,39]}]}
            """);
        var options = TestData.Options(o => o.WeatherUnderground.ApiKey = "test-key");

        var result = await new WeatherUndergroundSource(http, new WeatherCache(), options, Time).GetDailyTemperaturesAsync(TestData.Topsham, default);

        Assert.Equal(
            [new DailyTemperatures(new DateOnly(2026, 10, 31), 66, 41), new DailyTemperatures(new DateOnly(2026, 11, 1), null, 39)],
            result.Days);
        Assert.Contains("postalKey=04086:US", http.Requests[0].RequestUri!.Query);
    }

    [Fact]
    public async Task WeatherUndergroundReportsNeedsKeyWithoutCallingOut()
    {
        var http = StubHttp.Json(_ => throw new InvalidOperationException("No request expected."));

        var result = await new WeatherUndergroundSource(http, new WeatherCache(), TestData.Options(), Time).GetDailyTemperaturesAsync(TestData.Topsham, default);

        Assert.Equal(SourceStatus.NeedsKey, result.Status);
        Assert.Empty(http.Requests);
    }

    // 7pm EDT on Oct 29, so the first 14 hours are Oct 30's morning-low window and the next 10 its afternoon high.
    private static readonly DateTimeOffset EveningUtc = new(2026, 10, 29, 23, 0, 0, TimeSpan.Zero);

    private static string Invariant(double value) => value.ToString(CultureInfo.InvariantCulture);

    private static string MetNorway()
    {
        // 50°F every hour but a 32°F night hour and a 68°F afternoon hour, then four 6-hour blocks for Oct 31.
        var hours = Enumerable.Range(0, 24).Select(hour =>
        {
            var celsius = hour == 5 ? 0 : hour == 18 ? 20 : 10;
            var rain = hour == 2 ? 2.54 : 0;
            return "{\"time\":\"" + EveningUtc.AddHours(hour).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) + "\",\"data\":{\"instant\":{\"details\":{\"air_temperature\":" + celsius + "}},\"next_1_hours\":{\"details\":{\"precipitation_amount\":" + Invariant(rain) + "}}}}";
        });
        (double Min, double Max)[] blocks = [(2, 6), (-1, 3), (1, 12), (8, 15)];
        var sixHours = blocks.Select((block, index) =>
            "{\"time\":\"" + EveningUtc.AddHours(24 + index * 6).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) + "\",\"data\":{\"instant\":{\"details\":{\"air_temperature\":5}},\"next_6_hours\":{\"details\":{\"air_temperature_min\":" + Invariant(block.Min) + ",\"air_temperature_max\":" + Invariant(block.Max) + ",\"precipitation_amount\":0}}}}");
        return $$$"""{"properties":{"timeseries":[{{{string.Join(',', hours.Concat(sixHours))}}}]}}""";
    }

    [Fact]
    public async Task MetNorwayUsesHoursThenItsSixHourExtremes()
    {
        var http = StubHttp.Json(_ => MetNorway());
        var provider = new MetNorwayProvider(http, new WeatherCache(), TestData.Options(o => o.MetNorway.UserAgent = "TestApp/1.0 test@example.com"));

        var result = await new StepTemperatureSource(provider, Time).GetDailyTemperaturesAsync(TestData.Topsham, default);

        // Oct 31's low is the coldest block minimum (-1°C), its high the warmest block maximum covering 9am to 7pm (15°C).
        Assert.Equal(
            [new DailyTemperatures(new DateOnly(2026, 10, 30), 68, 32), new DailyTemperatures(new DateOnly(2026, 10, 31), 59, 30)],
            result.Days);
        Assert.Equal("TestApp/1.0 test@example.com", http.Requests[0].Headers.UserAgent.ToString());
        Assert.Contains("lat=43.9281&lon=-69.9656", http.Requests[0].RequestUri!.Query);
    }

    [Fact]
    public async Task MetNorwayGivesRainOnlyAndOneCallServesBothPages()
    {
        var http = StubHttp.Json(_ => MetNorway());
        var provider = new MetNorwayProvider(http, new WeatherCache(), TestData.Options(o => o.MetNorway.UserAgent = "TestApp/1.0 test@example.com"));
        var storm = new StepSnowSource(provider, Time);

        var snow = await storm.GetSnowAsync(TestData.Topsham, default);
        await new StepTemperatureSource(provider, Time).GetDailyTemperaturesAsync(TestData.Topsham, default);

        Assert.Equal([StormViews.Rain], storm.Views);
        Assert.Empty(snow.Periods);
        Assert.Null(snow.Gusts);
        Assert.Equal(0.1, snow.Liquid!.Single(period => period.HighInches > 0).HighInches, 6);
        Assert.Single(http.Requests);
    }

    [Fact]
    public void MetNorwaySkipsPointsInsideAStepAlreadyRead()
    {
        // If hourly spacing ever carried 6-hour blocks, each block would overlap the next and count its rain again.
        static string Point(int hour, string forecast) =>
            "{\"time\":\"2026-10-30T" + hour.ToString("00", CultureInfo.InvariantCulture) + ":00:00Z\",\"data\":{\"instant\":{\"details\":{\"air_temperature\":5}}," + forecast + "}}";
        const string Block = "\"next_6_hours\":{\"details\":{\"air_temperature_min\":1,\"air_temperature_max\":9,\"precipitation_amount\":6}}";
        var json = "{\"properties\":{\"timeseries\":["
            + string.Join(',', Point(0, "\"next_1_hours\":{\"details\":{\"precipitation_amount\":1}}"), Point(1, Block), Point(2, Block), Point(7, Block))
            + "]}}";

        var steps = MetNorwayProvider.Read(json);

        var midnight = new DateTimeOffset(2026, 10, 30, 0, 0, 0, TimeSpan.Zero);
        Assert.Equal([midnight, midnight.AddHours(1), midnight.AddHours(7)], steps.Select(step => step.Start));
        Assert.All(steps.Zip(steps.Skip(1)), pair => Assert.True(pair.First.End <= pair.Second.Start));
    }

    [Fact]
    public async Task MetNorwayNeedsItsUserAgentSet()
    {
        var http = StubHttp.Json(_ => throw new InvalidOperationException("No request expected."));
        var provider = new MetNorwayProvider(http, new WeatherCache(), TestData.Options());

        var temperatures = await new StepTemperatureSource(provider, Time).GetDailyTemperaturesAsync(TestData.Topsham, default);
        var snow = await new StepSnowSource(provider, Time).GetSnowAsync(TestData.Topsham, default);

        Assert.Equal((SourceStatus.NeedsKey, "Needs setup"), (temperatures.Status, temperatures.Message));
        Assert.Equal(SourceStatus.NeedsKey, snow.Status);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task AFailingStepProviderFailsBothSourcesAndIsNotCached()
    {
        // Sources throw on failure so the table services can show an error or last good data.
        var calls = 0;
        var http = new StubHttp(_ => ++calls <= 2
            ? new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"hourly\":{\"data\":[{\"time\":" + EveningUtc.ToUnixTimeSeconds() + ",\"temperature\":40,\"precipIntensity\":0.1}]}}"),
            });
        var provider = new PirateWeatherProvider(http, new WeatherCache(), TestData.Options(o => o.PirateWeather.ApiKey = "pirate-key"));
        var column = new StepTemperatureSource(provider, Time);
        var storm = new StepSnowSource(provider, Time);

        await Assert.ThrowsAnyAsync<Exception>(() => column.GetDailyTemperaturesAsync(TestData.Topsham, default));
        await Assert.ThrowsAnyAsync<Exception>(() => storm.GetSnowAsync(TestData.Topsham, default));

        // The failures weren't kept, so the next request calls again and both pages share its answer.
        var snow = await storm.GetSnowAsync(TestData.Topsham, default);
        await column.GetDailyTemperaturesAsync(TestData.Topsham, default);
        Assert.Equal(0.1, snow.Liquid!.Single().HighInches, 6);
        Assert.Equal(3, http.Requests.Count);
    }

    [Fact]
    public async Task PirateWeatherUsesItsHoursForTheWindowsAndStorms()
    {
        var hours = Enumerable.Range(0, 24).Select(hour =>
            $$$"""{"time":{{{EveningUtc.AddHours(hour).ToUnixTimeSeconds()}}},"temperature":{{{(hour == 5 ? 28 : hour == 18 ? 61 : 45)}}},"snowAccumulation":{{{(hour == 3 ? "1.5" : "0")}}},"precipIntensity":{{{(hour == 3 ? "0.12" : "0")}}},"windGust":{{{(hour == 3 ? "38.5" : "10")}}}}""");
        var http = StubHttp.Json(_ => $$$"""{"hourly":{"data":[{{{string.Join(',', hours)}}}]}}""");
        var provider = new PirateWeatherProvider(http, new WeatherCache(), TestData.Options(o => o.PirateWeather.ApiKey = "pirate-key"));

        var result = await new StepTemperatureSource(provider, Time).GetDailyTemperaturesAsync(TestData.Topsham, default);
        var snow = await new StepSnowSource(provider, Time).GetSnowAsync(TestData.Topsham, default);

        Assert.Equal([new DailyTemperatures(new DateOnly(2026, 10, 30), 61, 28)], result.Days);
        Assert.Contains(new SnowPeriod(EveningUtc.AddHours(3), EveningUtc.AddHours(4), 1.5, 1.5), snow.Periods);
        Assert.Contains(new SnowPeriod(EveningUtc.AddHours(3), EveningUtc.AddHours(4), 0.12, 0.12), snow.Liquid!);
        Assert.Equal(38.5, snow.Gusts!.Max(gust => gust.Mph));
        Assert.StartsWith("/forecast/pirate-key/43.9281,-69.9656", http.Requests[0].RequestUri!.AbsolutePath);
        Assert.Contains("extend=hourly", http.Requests[0].RequestUri!.Query);
        Assert.Contains("version=2", http.Requests[0].RequestUri!.Query);
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task KeyedProvidersNeedTheirKeysWithoutCallingOut()
    {
        var http = StubHttp.Json(_ => throw new InvalidOperationException("No request expected."));
        var options = TestData.Options();
        IStepProvider[] providers = [new PirateWeatherProvider(http, new WeatherCache(), options), new TomorrowIoProvider(http, new WeatherCache(), options)];

        foreach (var provider in providers)
        {
            Assert.Equal(SourceStatus.NeedsKey, (await new StepTemperatureSource(provider, Time).GetDailyTemperaturesAsync(TestData.Topsham, default)).Status);
            Assert.Equal(SourceStatus.NeedsKey, (await new StepSnowSource(provider, Time).GetSnowAsync(TestData.Topsham, default)).Status);
        }

        Assert.Empty(http.Requests);
    }

    private const string VisualCrossingJson = """
        {"days":[
          {"datetime":"2026-10-30","datetimeEpoch":1793332800,"hours":[
            {"datetime":"00:00:00","datetimeEpoch":1793332800,"temp":40.0,"precip":0.0,"snow":0.0,"windgust":9.0},
            {"datetime":"01:00:00","datetimeEpoch":1793336400,"temp":39.0,"precip":0.2,"snow":1.0,"windgust":null}]},
          {"datetime":"2026-10-31","datetimeEpoch":1793419200,"precip":0.5,"snow":3.0,"windgust":41.0},
          {"datetime":"2026-11-01","datetimeEpoch":1793505600,"precip":0.0,"snow":0.0,"windgust":12.0}]}
        """;

    private static StubHttp Gzipped(string body) =>
        new(_ =>
        {
            using var buffer = new MemoryStream();
            using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
            {
                gzip.Write(Encoding.UTF8.GetBytes(body));
            }

            var content = new ByteArrayContent(buffer.ToArray());
            content.Headers.ContentEncoding.Add("gzip");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });

    [Fact]
    public async Task VisualCrossingWorksWithoutAKeyAndReadsGzip()
    {
        var http = Gzipped(VisualCrossingJson);
        var provider = new VisualCrossingProvider(http, new WeatherCache(), TestData.Options());

        var steps = await provider.GetStepsAsync(TestData.Topsham, default);
        var snow = await new StepSnowSource(provider, Time).GetSnowAsync(TestData.Topsham, default);

        var midnight = DateTimeOffset.FromUnixTimeSeconds(1793332800);
        // An hour covers the hour from its time, readings and amounts alike, as Visual Crossing's daily totals do.
        Assert.Contains(new ForecastStep(midnight.AddHours(1), midnight.AddHours(2), 39, 39, 1, 0.2), steps);
        Assert.Contains(new SnowPeriod(midnight.AddHours(1), midnight.AddHours(2), 1, 1), snow.Periods);
        Assert.DoesNotContain(snow.Periods, period => period.Start < midnight);
        // A day without hours is one step, to the next day's midnight, with no temperature.
        Assert.Contains(new SnowPeriod(DateTimeOffset.FromUnixTimeSeconds(1793419200), DateTimeOffset.FromUnixTimeSeconds(1793505600), 3, 3), snow.Periods);
        Assert.Equal(41, snow.Gusts!.Max(gust => gust.Mph));
        Assert.DoesNotContain(steps, step => step.Start >= DateTimeOffset.FromUnixTimeSeconds(1793419200) && step.HighF is not null);

        var query = http.Requests[0].RequestUri!.Query;
        Assert.Contains("appid=weather-table", query);
        Assert.DoesNotContain("key=", query.Replace("appid", ""));
        Assert.Contains("gzip", http.Requests[0].Headers.AcceptEncoding.ToString());
    }

    [Fact]
    public async Task VisualCrossingUsesAKeyWhenSet()
    {
        var http = StubHttp.Json(_ => VisualCrossingJson);
        var provider = new VisualCrossingProvider(http, new WeatherCache(), TestData.Options(o => o.VisualCrossing.ApiKey = "vc-key"));

        await provider.GetStepsAsync(TestData.Topsham, default);

        Assert.Contains("key=vc-key", http.Requests[0].RequestUri!.Query);
        Assert.DoesNotContain("appid", http.Requests[0].RequestUri!.Query);
    }

    [Fact]
    public async Task TomorrowIoAddsMeltedSnowToRain()
    {
        var http = Gzipped("""
            {"timelines":{"hourly":[
              {"time":"2026-10-30T12:00:00Z","values":{"temperature":31.5,"rainAccumulation":0.02,"snowAccumulation":0.8,"snowAccumulationLwe":0.08,"sleetAccumulationLwe":0,"iceAccumulationLwe":0,"windGust":22.4}},
              {"time":"2026-10-30T13:00:00Z","values":{"temperature":32.1,"rainAccumulation":0,"snowAccumulation":0,"windGust":18}}]}}
            """);
        var provider = new TomorrowIoProvider(http, new WeatherCache(), TestData.Options(o => o.TomorrowIo.ApiKey = "tmrw-key"));

        var snow = await new StepSnowSource(provider, Time).GetSnowAsync(TestData.Topsham, default);
        var steps = await provider.GetStepsAsync(TestData.Topsham, default);

        var noon = new DateTimeOffset(2026, 10, 30, 12, 0, 0, TimeSpan.Zero);
        // Amounts cover the hour from their time, like the rate beside them.
        Assert.Contains(new SnowPeriod(noon, noon.AddHours(1), 0.8, 0.8), snow.Periods);
        Assert.Equal(0.1, snow.Liquid!.First().HighInches, 6);
        Assert.Contains(new ForecastStep(noon, noon.AddHours(1), 31.5, 31.5, 0.8, 0.1, 22.4), steps);
        Assert.Contains("apikey=tmrw-key", http.Requests[0].RequestUri!.Query);
        Assert.Contains("timesteps=1h", http.Requests[0].RequestUri!.Query);
    }

    [Fact]
    public void EveryColumnHeaderFitsAndIdsAreUnique()
    {
        Assert.All(SourceColumns.All, column => Assert.True(column.Label.Length <= SourceColumns.MaxLabelLength, column.Id));
        Assert.Equal(SourceColumns.All.Count, SourceColumns.All.Select(column => column.Id).Distinct().Count());
    }
}
