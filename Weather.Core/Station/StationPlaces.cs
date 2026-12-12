using Microsoft.Extensions.Options;
using Weather.Core.Models;

namespace Weather.Core.Station;

/// <summary>A station and where it is, for the extras that need only its location.</summary>
public sealed record StationPlace(IWeatherStation Station, GeoPoint? Location, SourceStatus Status, string? Message);

/// <summary>
/// Finds a station's location for the reports that only add detail (nowcast, air, aurora, rivers),
/// so each says the same thing when a station can't be placed.
/// </summary>
public sealed class StationPlaces(StationDirectory directory, StationLocator locator, IOptions<WeatherOptions> options)
{
    /// <summary>Returns null when the ID is badly formed.</summary>
    public async Task<StationPlace?> FindAsync(string? stationId)
    {
        if (await directory.FindAsync(stationId) is not { } station)
        {
            return null;
        }

        if (!station.CanLocate)
        {
            return new StationPlace(station, null, SourceStatus.NeedsKey, "Needs key");
        }

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(options.Value.SourceTimeoutSeconds));
            return new StationPlace(station, await locator.GetAsync(station, timeout.Token), SourceStatus.Ok, null);
        }
        catch (Exception exception)
        {
            return new StationPlace(station, null, SourceStatus.Error, SourceFailure.Describe(exception));
        }
    }
}
