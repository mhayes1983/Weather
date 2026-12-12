using Weather.Core.Models;
using Weather.Core.Station;

namespace Weather.Core.Tests;

public class DerivedReadingsTests
{
    private static readonly GeoPoint Topsham = new(43.9281, -69.9656);

    private static StationReading Reading(double? temperature = 68, double? humidity = 50, double? dewPoint = 48.6, int month = 10) => new()
    {
        ObservedAt = new DateTimeOffset(2026, month, 15, 16, 0, 0, TimeSpan.Zero),
        TemperatureF = temperature,
        HumidityPercent = humidity,
        DewPointF = dewPoint,
    };

    private static StationTrends Trends(double high, double low) => new(high, null, low, null, null, null);

    [Fact]
    public void WetBulbMatchesStullsWorkedExample()
    {
        // Stull (2011): 20°C at 50% humidity has a wet bulb of 13.7°C, which is 56.7°F.
        Assert.Equal(56.7, DerivedReadings.WetBulbF(68, 50)!.Value, 0.2);
    }

    [Theory]
    [InlineData(68.0, 2.0)]
    [InlineData(68.0, 100.0)]
    [InlineData(130.0, 50.0)]
    public void WetBulbOutsideTheFormulasRangeIsLeftOut(double temperature, double humidity)
    {
        Assert.Null(DerivedReadings.WetBulbF(temperature, humidity));
    }

    [Fact]
    public void WetBulbNeverExceedsTheAirTemperature()
    {
        Assert.True(DerivedReadings.WetBulbF(40, 99) <= 40);
    }

    [Theory]
    [InlineData(70.0, 50.0, 4500.0)]
    [InlineData(50.0, 48.0, 500.0)]
    public void CloudBaseComesFromTheSpread(double temperature, double dewPoint, double expected)
    {
        Assert.Equal(expected, DerivedReadings.CloudBaseFt(temperature, dewPoint));
    }

    [Fact]
    public void SaturatedAirHasNoCloudBase()
    {
        Assert.Null(DerivedReadings.CloudBaseFt(50, 50));
    }

    [Fact]
    public void DegreeDaysUseTheTrendsHighAndLow()
    {
        var derived = DerivedReadings.From(Reading(), Trends(60, 40));

        Assert.Equal(15, derived!.HeatingDegreeDays);
        Assert.Equal(0, derived.CoolingDegreeDays);
    }

    [Fact]
    public void GrowingDegreeDaysCapTheHighAndShowOnlyInTheSeason()
    {
        Assert.Equal(23, DerivedReadings.From(Reading(month: 7), Trends(90, 60))!.GrowingDegreeDays);
        Assert.Null(DerivedReadings.From(Reading(month: 1), Trends(90, 60))!.GrowingDegreeDays);
    }

    [Fact]
    public void NothingToWorkOutIsNull()
    {
        Assert.Null(DerivedReadings.From(Reading(null, null, null), null));
    }

    [Fact]
    public void SunIsHighAtNoonOnTheSolsticeAndDownAtMidnight()
    {
        // Solar noon in Topsham is about 16:40 UTC, when the sun is 90 - 43.9 + 23.4 = 69.5° up.
        Assert.Equal(69.5, SolarSky.SunElevationDegrees(Topsham, new DateTimeOffset(2026, 6, 21, 16, 40, 0, TimeSpan.Zero)), 1.0);
        Assert.True(SolarSky.SunElevationDegrees(Topsham, new DateTimeOffset(2026, 6, 21, 4, 40, 0, TimeSpan.Zero)) < 0);
    }

    [Theory]
    [InlineData(900.0, "Sunny")]
    [InlineData(500.0, "Partly Cloudy")]
    [InlineData(150.0, "Cloudy")]
    public void MeasuredSkyComparesTheSensorWithAClearSky(double wm2, string expected)
    {
        var noon = new DateTimeOffset(2026, 6, 21, 16, 40, 0, TimeSpan.Zero);

        var sky = SolarSky.Describe(Topsham, noon, wm2, []);

        Assert.Equal(expected, sky!.Conditions);
        Assert.True(sky.Measured);
    }

    [Fact]
    public void MeasuredSkyAveragesTheLastFifteenMinutes()
    {
        var noon = new DateTimeOffset(2026, 6, 21, 16, 40, 0, TimeSpan.Zero);
        var history = new[]
        {
            new StationHistoryPoint(noon.AddMinutes(-10), null, null, null, null, null, SolarRadiationWm2: 900),
            new StationHistoryPoint(noon.AddMinutes(-5), null, null, null, null, null, SolarRadiationWm2: 900),
            new StationHistoryPoint(noon.AddMinutes(-60), null, null, null, null, null, SolarRadiationWm2: 0),
        };

        // One cloudy reading among sunny ones doesn't make it cloudy, and the older one isn't counted.
        Assert.Equal("Sunny", SolarSky.Describe(Topsham, noon, 600, history)!.Conditions);
    }

    [Fact]
    public void LowSunGivesNoMeasuredSky()
    {
        var dusk = new DateTimeOffset(2026, 6, 22, 0, 30, 0, TimeSpan.Zero);

        Assert.Null(SolarSky.Describe(Topsham, dusk, 20, []));
    }
}
