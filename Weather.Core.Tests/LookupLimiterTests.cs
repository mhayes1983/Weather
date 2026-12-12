using Microsoft.Extensions.Options;
using Weather.Core.Station;

namespace Weather.Core.Tests;

public class LookupLimiterTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static (LookupLimiter Limiter, Clock Clock) Create(Action<RateLimitOptions>? configure = null)
    {
        var http = new StubHttp(_ => throw new InvalidOperationException("No calls expected."));
        var options = TestData.Options(settings =>
        {
            settings.RateLimits = new RateLimitOptions { LookupsPerWindow = 2, NewStationsPerWindow = 2, WindowMinutes = 60 };
            configure?.Invoke(settings.RateLimits);
        });
        var directory = new StationDirectory(
            [TestData.AmbientHome(http, options), new WeatherUndergroundStation(new WeatherStationOptions { Id = "KMECONF1", Name = "Configured" }, http, options)],
            http,
            options,
            TestData.Locations(http, options),
            TimeProvider.System);
        var clock = new Clock(TestData.Now);
        return (new LookupLimiter(directory, options, clock), clock);
    }

    [Fact]
    public void LookupsStopAtTheLimitUntilTheWindowEnds()
    {
        var (limiter, clock) = Create();

        Assert.Null(limiter.CheckLookup("1.2.3.4"));
        Assert.Null(limiter.CheckLookup("1.2.3.4"));
        clock.Now += TimeSpan.FromMinutes(20);
        Assert.Equal(TimeSpan.FromMinutes(40), limiter.CheckLookup("1.2.3.4"));
        Assert.Null(limiter.CheckLookup("5.6.7.8"));

        clock.Now += TimeSpan.FromMinutes(40);
        Assert.Null(limiter.CheckLookup("1.2.3.4"));
    }

    [Fact]
    public void ALookedUpStationCostsOncePerWindow()
    {
        var (limiter, _) = Create();

        for (var call = 0; call < 10; call++)
        {
            Assert.Null(limiter.CheckStation("1.2.3.4", "KMEBRUNS1"));
        }

        Assert.Null(limiter.CheckStation("1.2.3.4", "kmebruns1"));
        Assert.Null(limiter.CheckStation("1.2.3.4", "KMEBRUNS2"));
        Assert.NotNull(limiter.CheckStation("1.2.3.4", "KMEBRUNS3"));

        // Stations already opened keep working once the limit is reached.
        Assert.Null(limiter.CheckStation("1.2.3.4", "KMEBRUNS1"));
    }

    [Theory]
    [InlineData("home")]
    [InlineData("KMECONF1")]
    [InlineData("amb-0123456789ab")]
    [InlineData("om-04086")]
    [InlineData(null)]
    public void OtherStationsAreNeverCounted(string? id)
    {
        var (limiter, _) = Create(limits => limits.NewStationsPerWindow = 0);

        Assert.Null(limiter.CheckStation("1.2.3.4", id));
    }

    [Fact]
    public void LimitsCanBeTurnedOff()
    {
        var (limiter, _) = Create(limits =>
        {
            limits.Enabled = false;
            limits.LookupsPerWindow = 0;
            limits.NewStationsPerWindow = 0;
        });

        Assert.Null(limiter.CheckLookup("1.2.3.4"));
        Assert.Null(limiter.CheckStation("1.2.3.4", "KMEBRUNS1"));
    }
}
