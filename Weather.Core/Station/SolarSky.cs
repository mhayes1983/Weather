using Weather.Core.Models;

namespace Weather.Core.Station;

/// <summary>
/// The sky from the station's own solar sensor: the light it measures against what a clear sky
/// would give at that place and time. It can only tell how cloudy it is, not whether it's raining,
/// and only by day.
/// </summary>
public static class SolarSky
{
    /// <summary>Below this the sun is too low for the clear-sky estimate, or for shade, to be trusted.</summary>
    public const double MinimumElevationDegrees = 10;

    public const double SunnyFromRatio = 0.75;
    public const double PartlyCloudyFromRatio = 0.4;

    // A passing cloud shouldn't flip the description, so readings are averaged over this.
    private static readonly TimeSpan Smoothing = TimeSpan.FromMinutes(15);

    /// <summary>Returns null at night, with the sun low, or without solar readings.</summary>
    public static CurrentSky? Describe(
        GeoPoint location,
        DateTimeOffset at,
        double? currentWm2,
        IReadOnlyList<StationHistoryPoint> history)
    {
        var elevation = SunElevationDegrees(location, at);
        if (elevation < MinimumElevationDegrees)
        {
            return null;
        }

        var readings = history
            .Where(point => point.SolarRadiationWm2 is not null && point.Time <= at && at - point.Time <= Smoothing)
            .Select(point => point.SolarRadiationWm2!.Value)
            .ToList();
        if (currentWm2 is { } current)
        {
            readings.Add(current);
        }

        if (readings.Count == 0)
        {
            return null;
        }

        var ratio = readings.Average() / ClearSkyWm2(elevation);
        return ratio >= SunnyFromRatio ? new CurrentSky("Sunny", "clear", true)
            : ratio >= PartlyCloudyFromRatio ? new CurrentSky("Partly Cloudy", "partly-cloudy", true)
            : new CurrentSky("Cloudy", "cloudy", true);
    }

    /// <summary>Haurwitz's clear-sky global irradiance (1945), in W/m².</summary>
    public static double ClearSkyWm2(double elevationDegrees)
    {
        var cosZenith = Math.Sin(elevationDegrees * Math.PI / 180);
        return cosZenith <= 0 ? 0 : 1098 * cosZenith * Math.Exp(-0.057 / cosZenith);
    }

    /// <summary>The sun's height above the horizon, good to a fraction of a degree, which is plenty here.</summary>
    public static double SunElevationDegrees(GeoPoint location, DateTimeOffset at)
    {
        const double degrees = Math.PI / 180;

        // Days since noon UTC on 1 January 2000.
        var d = at.ToUnixTimeMilliseconds() / 86_400_000.0 + 2440587.5 - 2451545.0;

        var meanAnomaly = (357.529 + 0.98560028 * d) * degrees;
        var meanLongitude = 280.459 + 0.98564736 * d;
        var longitude = (meanLongitude + 1.915 * Math.Sin(meanAnomaly) + 0.020 * Math.Sin(2 * meanAnomaly)) * degrees;
        var obliquity = (23.439 - 0.00000036 * d) * degrees;

        var rightAscension = Math.Atan2(Math.Cos(obliquity) * Math.Sin(longitude), Math.Cos(longitude));
        var declination = Math.Asin(Math.Sin(obliquity) * Math.Sin(longitude));

        var siderealDegrees = (18.697374558 + 24.06570982441908 * d) * 15 + location.Longitude;
        var hourAngle = siderealDegrees * degrees - rightAscension;

        var latitude = location.Latitude * degrees;
        var sinElevation = Math.Sin(latitude) * Math.Sin(declination)
            + Math.Cos(latitude) * Math.Cos(declination) * Math.Cos(hourAngle);
        return Math.Asin(Math.Clamp(sinElevation, -1, 1)) / degrees;
    }
}
