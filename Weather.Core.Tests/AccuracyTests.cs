using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Weather.Core.Accuracy;
using Weather.Core.Models;
using Weather.Core.Station;

namespace Weather.Core.Tests;

public class AccuracyTests
{
    private static readonly TimeZoneInfo Eastern = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
    private static readonly DateTime FirstHour = new(2026, 10, 21, 0, 0, 0);
    private static readonly DateTime LastHour = new(2026, 10, 30, 23, 0, 0);

    private static readonly (ColumnDescriptor Column, string Model)[] Models =
    [
        (new ColumnDescriptor("m1", "Model 1"), "m1"),
        (new ColumnDescriptor("m2", "Model 2"), "m2"),
    ];

    // 30°F at midnight, rising a degree an hour to 53 at 11pm: lows are 30 at midnight, highs 48 at 6pm.
    private static double Measured(DateTime local) => 30 + local.Hour;

    private static IEnumerable<DateTime> Hours()
    {
        for (var hour = FirstHour; hour <= LastHour; hour = hour.AddHours(1))
        {
            yield return hour;
        }
    }

    private static string Runs(Dictionary<string, Func<DateTime, double?>> series)
    {
        var hours = Hours().ToList();
        var json = new StringBuilder("""{"timezone":"America/New_York","utc_offset_seconds":-14400,"hourly":{"time":[""");
        json.Append(string.Join(',', hours.Select(hour => $"\"{hour:yyyy-MM-dd'T'HH:mm}\"")));
        json.Append(']');
        foreach (var (name, value) in series)
        {
            json.Append($",\"{name}\":[");
            json.Append(string.Join(',', hours.Select(hour => value(hour) is { } v ? v.ToString(CultureInfo.InvariantCulture) : "null")));
            json.Append(']');
        }

        return json.Append("}}").ToString();
    }

    private static List<StationHistoryPoint> Station(Func<DateTime, bool>? missing = null) =>
        Hours()
            .Where(local => local < new DateTime(2026, 10, 30, 12, 0, 0) && missing?.Invoke(local) != true)
            .Select(local => new StationHistoryPoint(
                new DateTimeOffset(local, Eastern.GetUtcOffset(local)),
                Measured(local), null, null, null, null))
            .ToList();

    private static (IReadOnlyList<DateOnly> Dates, IReadOnlyList<ModelAccuracy> Models) Score(string runs, List<StationHistoryPoint> station)
    {
        using var document = JsonDocument.Parse(runs);
        return AccuracyCalculator.Score(document.RootElement, Models, station, TestData.Now);
    }

    private static readonly string StandardRuns = Runs(new()
    {
        ["temperature_2m_previous_day1_m1"] = hour => Measured(hour) + 2,
        ["temperature_2m_previous_day4_m1"] = hour => Measured(hour) - 3,
        ["temperature_2m_previous_day1_m2"] = hour => Measured(hour) + 1,
        ["temperature_2m_previous_day4_m2"] = _ => null,
    });

    [Fact]
    public void ScoresThePastWeekOfWholeDays()
    {
        var (dates, _) = Score(StandardRuns, Station());

        // Now is noon on 30 October, so the last whole day is the 29th.
        Assert.Equal(new DateOnly(2026, 10, 23), dates[0]);
        Assert.Equal(new DateOnly(2026, 10, 29), dates[^1]);
        Assert.Equal(7, dates.Count);
    }

    [Fact]
    public void ErrorsAndBiasesComeFromEachLead()
    {
        var (_, models) = Score(StandardRuns, Station());
        var first = models.Single(model => model.Id == "m1");

        Assert.Equal(new AccuracyScore(2, 2, 7, 2, 2, 7), first.Near);
        Assert.Equal(new AccuracyScore(3, -3, 7, 3, -3, 7), first.Far);
    }

    [Fact]
    public void BestNearForecastComesFirstAndMissingLeadsHaveNoScore()
    {
        var (_, models) = Score(StandardRuns, Station());

        Assert.Equal(["m2", "m1"], models.Select(model => model.Id));
        Assert.Null(models[0].Far);
    }

    [Fact]
    public void AModelWithNoForecastsIsLeftOut()
    {
        var runs = Runs(new() { ["temperature_2m_previous_day1_m1"] = hour => Measured(hour) });

        var (_, models) = Score(runs, Station());

        Assert.Equal(["m1"], models.Select(model => model.Id));
    }

    [Fact]
    public void AnOutageLeavesThatDayOut()
    {
        // Three hours missing in the afternoon of the 25th means its high might have been missed.
        var station = Station(local => local.Date == new DateTime(2026, 10, 25) && local.Hour is >= 12 and < 15);

        var (_, models) = Score(StandardRuns, station);
        var first = models.Single(model => model.Id == "m1");

        Assert.Equal(6, first.Near!.HighCount);
        Assert.Equal(7, first.Near.LowCount);
    }

    private static ServiceProvider Services(string body)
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
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(new FixedTime(TestData.Now));
        services.AddWeatherCore(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        services.AddSingleton<IHttpClientFactory>(StubHttp.Json(_ => body));
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task AModelledStationHasNothingToCompare()
    {
        using var services = Services("{}");

        var report = await services.GetRequiredService<AccuracyService>().GetAsync("om-04086");

        Assert.Equal(SourceStatus.Error, report!.Status);
        Assert.Contains("model", report.Message);
        Assert.Empty(report.Models);
    }

    [Fact]
    public async Task AStationWithoutKeysNeedsThem()
    {
        using var services = Services("{}");

        var report = await services.GetRequiredService<AccuracyService>().GetAsync(AmbientWeatherStation.HomeId);

        Assert.Equal(SourceStatus.NeedsKey, report!.Status);
    }

    [Fact]
    public async Task ABadIdIsNull()
    {
        using var services = Services("{}");

        Assert.Null(await services.GetRequiredService<AccuracyService>().GetAsync("not/valid"));
    }

    [Fact]
    public async Task ReportsAreScoredAgainstTheStationsWeek()
    {
        // A Weather Underground station whose week is hourly readings, and runs 2° warm for every model.
        var observations = string.Join(',', Station().Select(point =>
            "{\"obsTimeUtc\":\"" + point.Time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
            + "\",\"imperial\":{\"tempAvg\":" + point.TemperatureF!.Value.ToString(CultureInfo.InvariantCulture) + "}}"));
        var week = $$"""{"observations":[{{observations}}]}""";
        var current = "{\"observations\":[{\"obsTimeUtc\":\"" + TestData.Now.ToString("O", CultureInfo.InvariantCulture)
            + "\",\"lat\":43.93,\"lon\":-69.97,\"imperial\":{\"temp\":50}}]}";
        var runs = Runs(new() { ["temperature_2m_previous_day1_ecmwf_ifs025"] = hour => Measured(hour) + 2 });
        var http = new StubHttp(request =>
        {
            var url = request.RequestUri!.ToString();
            var body = url.Contains("previous-runs") ? runs : url.Contains("hourly/7day") ? week : current;
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) };
        });
        using var scoped = new ServiceCollection()
            .AddLogging()
            .AddSingleton<TimeProvider>(new FixedTime(TestData.Now))
            .AddWeatherCore(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DefaultLocation:Zip"] = "04086",
                ["DefaultLocation:Latitude"] = "43.9281",
                ["DefaultLocation:Longitude"] = "-69.9656",
                ["DefaultLocation:TimeZoneId"] = "America/New_York",
                ["WeatherUnderground:ApiKey"] = "secret-wu",
                ["Stations:0:Id"] = "KMEBRUNS32",
                ["Stations:0:Name"] = "Brunswick",
            }).Build())
            .AddSingleton<IHttpClientFactory>(http)
            .BuildServiceProvider();

        var report = await scoped.GetRequiredService<AccuracyService>().GetAsync("KMEBRUNS32");

        Assert.Equal(SourceStatus.Ok, report!.Status);
        Assert.Equal("Brunswick", report.StationName);
        var ecmwf = Assert.Single(report.Models);
        Assert.Equal("ecmwf", ecmwf.Id);
        Assert.Equal(2, ecmwf.Near!.HighBias);
        Assert.Single(http.Requests, request => request.RequestUri!.Host.StartsWith("previous-runs", StringComparison.Ordinal));
    }
}
