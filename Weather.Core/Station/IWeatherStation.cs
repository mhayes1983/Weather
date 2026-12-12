using Weather.Core.Models;

namespace Weather.Core.Station;

public interface IWeatherStation
{
    string Id { get; }

    string Name { get; }

    string Source { get; }

    StationHistoryRange HistoryRange { get; }

    TimeSpan CurrentCacheDuration { get; }

    TimeSpan HistoryCacheDuration { get; }

    TimeSpan OfflineAfter { get; }

    bool HasKeys { get; }

    bool CanLocate { get; }

    /// <summary>True when the values come from a weather model rather than instruments.</summary>
    bool Modelled => false;

    /// <summary>The ZIP the Temperature Forecast page starts on, when the station has one.</summary>
    string? Zip => null;

    /// <summary>A longer gap between history points shows as a break in the charts.</summary>
    int HistoryMaxGapMinutes => StationReport.DefaultHistoryMaxGapMinutes;

    Task<GeoPoint> GetCoordinatesAsync(CancellationToken cancellationToken);

    Task<StationReading> GetCurrentAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<StationHistoryPoint>> GetHistoryAsync(CancellationToken cancellationToken);

    /// <summary>False when the station's source can't give a week of history.</summary>
    bool HasWeekHistory => false;

    TimeSpan WeekHistoryCacheDuration => TimeSpan.FromMinutes(30);

    int WeekHistoryMaxGapMinutes => HistoryMaxGapMinutes;

    /// <summary>True when the week pages back from the page's own history, which is then passed in.</summary>
    bool WeekHistoryExtendsRecent => false;

    /// <summary>
    /// The last 7 days, oldest first. Only called when <see cref="HasWeekHistory"/> is true.
    /// <paramref name="recent"/> is the page's own fresh history, or empty, so a station that pages
    /// back can start where it ends rather than fetch it again.
    /// </summary>
    Task<IReadOnlyList<StationHistoryPoint>> GetWeekHistoryAsync(IReadOnlyList<StationHistoryPoint> recent, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    /// <summary>
    /// True when history's solar radiation is each period's highest reading rather than a reading,
    /// so it can't be averaged for the measured sky.
    /// </summary>
    bool HistorySolarIsPeak => false;
}
