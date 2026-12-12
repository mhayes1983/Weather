namespace Weather.Core.Models;

/// <summary>
/// Rain or snow in the next hour, from Open-Meteo's 15-minute forecast. <c>Kind</c> is None, Starting,
/// Stopping or Continuing; <c>At</c> is local time with its offset, read as text by the client, and is
/// never more precise than the 15-minute steps.
/// </summary>
public sealed record NowcastReport(
    string StationName,
    SourceStatus Status,
    string? Message,
    string Kind,
    string? Precipitation,
    string? Intensity,
    string? At);

/// <summary>An air quality index (US AQI) and its category, 1 Good to 6 Hazardous.</summary>
public sealed record AirReading(
    int Aqi,
    int Category,
    string CategoryName,
    string? Pollutant,
    bool Modelled,
    string? Area,
    string? ObservedAt);

/// <summary>One hour of Open-Meteo's modelled AQI, in local time with its offset.</summary>
public sealed record AirHour(string Time, int Aqi, int Category);

/// <summary>AirNow's forecast for a date. <c>Aqi</c> is null when it gives only a category.</summary>
public sealed record AirForecastDay(DateOnly Date, int? Aqi, int Category, string CategoryName, string? Pollutant, bool ActionDay);

/// <summary>
/// Outdoor air: AirNow's observed AQI when there's a key and a reporting area nearby, otherwise
/// Open-Meteo's model, which is always marked as modelled. The hours are Open-Meteo's next 24.
/// </summary>
public sealed record AirReport(
    string StationName,
    SourceStatus Status,
    string? Message,
    AirReading? Current,
    IReadOnlyList<AirHour> Hours,
    IReadOnlyList<AirForecastDay> Forecast);

/// <summary>
/// Whether the aurora might be seen tonight, from SWPC's 3-day Kp forecast against the Kp the station's
/// magnetic latitude needs, and OVATION's chance in the sky now. Both are rough guides.
/// </summary>
public sealed record AuroraReport(
    string StationName,
    SourceStatus Status,
    string? Message,
    double? TonightKp,
    int? KpNeeded,
    bool PossibleTonight,
    bool Night,
    int? ChanceNow);

/// <summary>Flood stages in feet, null where the NWS defines none.</summary>
public sealed record RiverStages(double? Action, double? Minor, double? Moderate, double? Major);

/// <summary>The highest point still to come in the NWS river forecast.</summary>
public sealed record RiverCrest(double? StageFt, double? FlowCfs, DateTimeOffset At, string? Category);

/// <summary>
/// A river gauge near the station. Its name is public, so the page credits it, but never its coordinates.
/// <c>Category</c> is NWPS's flood category: no_flooding, action, minor, moderate, major or not_defined.
/// </summary>
public sealed record RiverGauge(
    string Id,
    string Name,
    double Miles,
    double? StageFt,
    double? FlowCfs,
    DateTimeOffset ObservedAt,
    string Category,
    RiverStages? Stages,
    RiverCrest? Crest);

public sealed record RiverReport(string StationName, SourceStatus Status, string? Message, IReadOnlyList<RiverGauge> Gauges);
