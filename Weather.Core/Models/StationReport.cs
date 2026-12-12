namespace Weather.Core.Models;

public enum StationStatus
{
    Ok,
    Offline,
    NeedsKey,
    Error,
}

public enum StationHistoryRange
{
    Last24Hours,
    Today,
}

public sealed record StationSummary(string Id, string Name, string? Zip = null);

public sealed record StationMatch(string Id, string Name, double? DistanceMi);

public sealed record StationReading
{
    public string? StationName { get; init; }
    public DateTimeOffset ObservedAt { get; init; }
    public double? TemperatureF { get; init; }
    public double? FeelsLikeF { get; init; }
    public double? DewPointF { get; init; }
    public double? HumidityPercent { get; init; }
    public double? IndoorTemperatureF { get; init; }
    public double? IndoorHumidityPercent { get; init; }
    public double? WindSpeedMph { get; init; }
    public double? WindGustMph { get; init; }
    public double? WindDirectionDegrees { get; init; }
    public double? MaxDailyGustMph { get; init; }
    public double? PressureInHg { get; init; }
    public double? RainRateInPerHour { get; init; }
    public double? EventRainIn { get; init; }
    public double? DailyRainIn { get; init; }
    public double? WeeklyRainIn { get; init; }
    public double? MonthlyRainIn { get; init; }
    public double? YearlyRainIn { get; init; }
    public DateTimeOffset? LastRain { get; init; }
    public double? UvIndex { get; init; }
    public double? SolarRadiationWm2 { get; init; }
    public bool? BatteryLow { get; init; }
    public double? WindSpeedAvg2mMph { get; init; }
    public double? WindDirectionAvg2mDegrees { get; init; }
    public double? WindSpeedAvg10mMph { get; init; }
    public double? WindDirectionAvg10mDegrees { get; init; }
    public double? WindGustDirectionDegrees { get; init; }
    public double? Rain24HourIn { get; init; }
    public double? TotalRainIn { get; init; }

    /// <summary>Add-on sensors, listed only when the station reports them.</summary>
    public IReadOnlyList<ExtraSensor> ExtraSensors { get; init; } = [];
    public IReadOnlyList<SoilSensor> SoilSensors { get; init; } = [];
    public IReadOnlyList<LeakSensor> LeakSensors { get; init; } = [];
    public AirQuality? AirQuality { get; init; }
    public Lightning? Lightning { get; init; }

    /// <summary>Names of other sensors (indoor, lightning, CO2, air quality, leak, soil) whose batteries are low.</summary>
    public IReadOnlyList<string> LowBatteries { get; init; } = [];
}

public sealed record ExtraSensor(int Channel, double? TemperatureF, double? HumidityPercent, bool? BatteryLow);

public sealed record SoilSensor(int Channel, double? TemperatureF, double? MoisturePercent);

public sealed record LeakSensor(int Channel, bool Leak);

public sealed record AirQuality(
    double? Pm25,
    double? Pm25Avg24h,
    double? IndoorPm25,
    double? IndoorAqi,
    double? Co2Ppm,
    double? IndoorCo2Ppm);

public sealed record Lightning(double? StrikesToday, double? StrikesLastHour, DateTimeOffset? LastStrike, double? LastDistanceMi);

public sealed record StationHistoryPoint(
    DateTimeOffset Time,
    double? TemperatureF,
    double? WindSpeedMph,
    double? WindGustMph,
    double? PressureInHg,
    double? RainRateInPerHour,
    double? HumidityPercent = null,
    double? DewPointF = null,
    double? UvIndex = null,
    double? SolarRadiationWm2 = null,
    double? IndoorTemperatureF = null);

public sealed record StationReport(
    StationStatus Status,
    string? Message,
    DateTimeOffset GeneratedAt,
    string Source,
    StationReading? Current,
    IReadOnlyList<StationHistoryPoint> History,
    StationHistoryRange HistoryRange,
    string? HistoryMessage,
    bool Modelled = false,
    int HistoryMaxGapMinutes = StationReport.DefaultHistoryMaxGapMinutes,
    CurrentSky? Sky = null,
    StationTrends? Trends = null,
    StationDerived? Derived = null)
{
    public const int DefaultHistoryMaxGapMinutes = 30;
}

/// <summary>
/// <see cref="Measured"/> is true when the station's own solar sensor gave the sky, and false when
/// it's Open-Meteo's model for the station's location.
/// </summary>
public sealed record CurrentSky(string Conditions, string Icon, bool Measured = false);

/// <summary>
/// Worked out from the reading and the trends. Degree days use the trends' high and low, so they
/// cover the same range as the charts. Growing degree days are given only from May to September.
/// </summary>
public sealed record StationDerived(
    double? WetBulbF,
    double? CloudBaseFt,
    double? HeatingDegreeDays,
    double? CoolingDegreeDays,
    double? GrowingDegreeDays);

/// <summary>
/// A station's last 7 days, fetched only when asked for, so the minute refresh stays small.
/// A <see cref="Message"/> with an Ok status means it's last good data, which must be shown as such.
/// </summary>
public sealed record StationWeekHistory(
    StationStatus Status,
    string? Message,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<StationHistoryPoint> History,
    int HistoryMaxGapMinutes = StationReport.DefaultHistoryMaxGapMinutes);

public enum PressureTrend
{
    RisingRapidly,
    Rising,
    Steady,
    Falling,
    FallingRapidly,
}

/// <summary>
/// Worked out from the history and the latest reading, so the high and low cover the same
/// range as the charts (<see cref="StationReport.HistoryRange"/>). The pressure change is over 3 hours.
/// </summary>
public sealed record StationTrends(
    double? HighF,
    DateTimeOffset? HighAt,
    double? LowF,
    DateTimeOffset? LowAt,
    double? PressureChangeInHg,
    PressureTrend? PressureTrend);
