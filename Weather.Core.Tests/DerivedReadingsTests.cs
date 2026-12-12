using Weather.Core.Models;
using Weather.Core.Station;

namespace Weather.Core.Tests;

public class DerivedReadingsTests
{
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
}
