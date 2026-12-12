using Microsoft.Extensions.Options;
using Weather.Core.Station;

namespace Weather.Core.Tests;

public class LookupLimiterTests
{
    internal sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    internal static (LookupLimiter Limiter, Clock Clock) Create(Action<RateLimitOptions>? configure = null)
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

public class LookupRequestTests
{
    private static LookupLimiter Limiter() =>
        LookupLimiterTestsAccess.Create(limits => limits.NewStationsPerWindow = 1);

    private static KeyValuePair<string, string?>[] Query(params (string Key, string? Value)[] pairs) =>
        [.. pairs.Select(pair => KeyValuePair.Create(pair.Key, pair.Value))];

    [Theory]
    [InlineData("id", "")]
    [InlineData("id", "home")]
    [InlineData("ID", "om-04086")]
    public void AnotherParameterCantHideTheStation(string key, string value)
    {
        var limiter = Limiter();
        Assert.Null(limiter.CheckRequest("c", "/api/alerts", Query(("station", "KNEW1"))));

        Assert.NotNull(limiter.CheckRequest("c", "/api/alerts", Query(("station", "KNEW2"), (key, value))));
        Assert.NotNull(limiter.CheckRequest("c", "/api/alerts", Query((key, value), ("station", "KNEW2"))));
    }

    [Fact]
    public void EveryValueAndCaseCounts()
    {
        var limiter = Limiter();
        Assert.Null(limiter.CheckRequest("c", "/api/station", Query(("id", "KNEW1"))));

        Assert.NotNull(limiter.CheckRequest("c", "/api/alerts", Query(("station", "home"), ("station", "KNEW2"))));
        Assert.NotNull(limiter.CheckRequest("c", "/api/alerts", Query(("STATION", " KNEW3 "))));
        Assert.Null(limiter.CheckRequest("c", "/api/alerts", Query(("Station", "kNeW1"))));
    }

    [Fact]
    public void OpenMeteoLookupsAreNotCounted()
    {
        var limiter = LookupLimiterTestsAccess.Create(limits => limits.LookupsPerWindow = 1);

        for (var call = 0; call < 5; call++)
        {
            Assert.Null(limiter.CheckRequest("c", "/api/stations/lookup", Query(("q", "04086"), ("source", "open-meteo"))));
        }

        Assert.Null(limiter.CheckRequest("c", "/api/stations/lookup", Query(("q", "04086"))));
        var refused = limiter.CheckRequest("c", "/API/Stations/Lookup/", Query(("q", "04086")));
        Assert.True(refused!.Lookup);

        // Any other source value is a Weather Underground lookup to the controller, so it counts.
        Assert.NotNull(limiter.CheckRequest("c", "/api/stations/lookup", Query(("q", "04086"), ("source", "Open-Meteo"))));
        Assert.NotNull(limiter.CheckRequest("c", "/api/stations/lookup", Query(("q", "04086"), ("source", "open-meteo"), ("source", "x"))));
    }

    [Fact]
    public void OtherRequestsPass()
    {
        var limiter = LookupLimiterTestsAccess.Create(limits => limits.NewStationsPerWindow = 0);

        Assert.Null(limiter.CheckRequest("c", "/api/stations", Query()));
        Assert.Null(limiter.CheckRequest("c", "/api/station", Query(("id", "home"))));
        Assert.Null(limiter.CheckRequest("c", "/api/forecast", Query(("zip", "04086"))));
    }

    [Theory]
    [InlineData(3600, true, 3600, "Too many station lookups from this address. Try again in 60 minutes.")]
    [InlineData(59.2, false, 60, "Too many new stations from this address. Try again in 1 minute.")]
    [InlineData(61, false, 61, "Too many new stations from this address. Try again in 2 minutes.")]
    public void RefusalsSayWhenToTryAgain(double seconds, bool lookup, int header, string detail)
    {
        var refusal = new LimitRefusal(lookup, TimeSpan.FromSeconds(seconds));

        Assert.Equal(header, refusal.RetryAfterSeconds);
        Assert.Equal(detail, refusal.Detail);
    }

    [Theory]
    [InlineData("192.168.1.20", "192.168.1.20")]
    [InlineData("::ffff:192.168.1.20", "192.168.1.20")]
    [InlineData("2001:db8:1:2:aaaa:bbbb:cccc:dddd", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2::/64")]
    public void ClientsAreIPv4AddressesOrIPv6Prefixes(string address, string key) =>
        Assert.Equal(key, LookupLimiter.ClientKey(System.Net.IPAddress.Parse(address)));
}

internal static class LookupLimiterTestsAccess
{
    public static LookupLimiter Create(Action<RateLimitOptions> configure) => LookupLimiterTests.Create(configure).Limiter;
}
