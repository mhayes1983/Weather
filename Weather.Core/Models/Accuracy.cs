namespace Weather.Core.Models;

/// <summary>
/// How Open-Meteo's models did over the last week at a station, against what the station measured.
/// <see cref="StationName"/> is the configured name, or the ID for a looked-up station, never a place.
/// </summary>
public sealed record AccuracyReport(
    string StationName,
    SourceStatus Status,
    string? Message,
    IReadOnlyList<DateOnly> Dates,
    IReadOnlyList<ModelAccuracy> Models);

/// <summary><see cref="Near"/> is forecasts made 1 to 3 days ahead, and <see cref="Far"/> 4 to 7.</summary>
public sealed record ModelAccuracy(string Id, string Label, AccuracyScore? Near, AccuracyScore? Far);

/// <summary>
/// Errors are the mean difference in °F, forecast minus measured, over that many comparisons: the
/// absolute one says how far off, and the bias whether it ran warm (above 0) or cold.
/// </summary>
public sealed record AccuracyScore(
    double? LowError,
    double? LowBias,
    int LowCount,
    double? HighError,
    double? HighBias,
    int HighCount);
