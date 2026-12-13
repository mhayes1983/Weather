using Weather.Core.Models;

namespace Weather.Core.Station;

/// <summary>Readings worked out from what the station measures, so they cost no calls.</summary>
public static class DerivedReadings
{
    // Degree day bases in °F: 65 for heating and cooling, 50 for growing (with the usual 86 cap).
    private const double ComfortBaseF = 65;
    private const double GrowingBaseF = 50;
    private const double GrowingCapF = 86;

    // The dry adiabatic lapse rate less the dew point's: 4.4°F of spread for every 1,000 feet.
    private const double SpreadFPerThousandFeet = 4.4;

    /// <summary>Returns null when there's nothing to report.</summary>
    public static StationDerived? From(StationReading current, StationTrends? trends)
    {
        var wetBulb = WetBulbF(current.TemperatureF, current.HumidityPercent);
        var cloudBase = CloudBaseFt(current.TemperatureF, current.DewPointF);

        double? heating = null, cooling = null, growing = null;
        if (trends is { HighF: { } high, LowF: { } low })
        {
            var mean = (high + low) / 2;
            heating = Math.Round(Math.Max(0, ComfortBaseF - mean), 1);
            cooling = Math.Round(Math.Max(0, mean - ComfortBaseF), 1);

            if (current.ObservedAt.Month is >= 5 and <= 9)
            {
                var cappedHigh = Math.Clamp(high, GrowingBaseF, GrowingCapF);
                var flooredLow = Math.Clamp(low, GrowingBaseF, GrowingCapF);
                growing = Math.Round(Math.Max(0, (cappedHigh + flooredLow) / 2 - GrowingBaseF), 1);
            }
        }

        return wetBulb is null && cloudBase is null && heating is null && growing is null
            ? null
            : new StationDerived(wetBulb, cloudBase, heating, cooling, growing);
    }

    /// <summary>
    /// Stull's formula (2011), good to about 1°F for 5 to 99% humidity and -4 to 122°F.
    /// Outside that it returns null rather than a wrong value.
    /// </summary>
    public static double? WetBulbF(double? temperatureF, double? humidityPercent)
    {
        if (temperatureF is not { } fahrenheit || humidityPercent is not { } rh || rh is < 5 or > 99)
        {
            return null;
        }

        var t = (fahrenheit - 32) / 1.8;
        if (t is < -20 or > 50)
        {
            return null;
        }

        var wetBulb = t * Math.Atan(0.151977 * Math.Sqrt(rh + 8.313659))
            + Math.Atan(t + rh)
            - Math.Atan(rh - 1.676331)
            + 0.00391838 * Math.Pow(rh, 1.5) * Math.Atan(0.023101 * rh)
            - 4.686035;

        // It can never be above the air temperature.
        return Math.Round(Math.Min(wetBulb * 1.8 + 32, fahrenheit), 1);
    }

    /// <summary>The estimated base of cumulus cloud, rounded to 100 feet. Null when the air is saturated.</summary>
    public static double? CloudBaseFt(double? temperatureF, double? dewPointF)
    {
        if (temperatureF is not { } t || dewPointF is not { } td || t <= td)
        {
            return null;
        }

        return Math.Round((t - td) / SpreadFPerThousandFeet * 10) * 100;
    }
}
