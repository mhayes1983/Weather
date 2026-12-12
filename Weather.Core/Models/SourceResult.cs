namespace Weather.Core.Models;

public enum SourceStatus
{
    Ok,
    NeedsKey,
    Error,
}

public sealed record SourceResult(
    SourceStatus Status,
    IReadOnlyList<DailyTemperatures> Days,
    DateTimeOffset? FetchedAt,
    string? Message)
{
    public static SourceResult Ok(IReadOnlyList<DailyTemperatures> days, DateTimeOffset fetchedAt) =>
        new(SourceStatus.Ok, days, fetchedAt, null);

    public static SourceResult NeedsKey(string message = "Needs key") =>
        new(SourceStatus.NeedsKey, [], null, message);

    public static SourceResult Error(string message) =>
        new(SourceStatus.Error, [], null, message);
}
