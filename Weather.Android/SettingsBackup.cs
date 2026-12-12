using Weather.Core.Locations;
using Weather.Core.Station;

namespace Weather.Mobile;

/// <summary>
/// An exported settings file: the client's saved choices from localStorage, setup without any keys, and the phone
/// settings. Keys never go in it, so a phone it's imported on keeps its own.
/// </summary>
public sealed record SettingsBackup(
    string App,
    int Version,
    DateTimeOffset Exported,
    Dictionary<string, string> Browser,
    BackupSetup? Setup,
    BackupPhone? Phone);

/// <summary>Setup's choices. Ambient Weather device IDs come from the account's key, so they match only with the same keys.</summary>
public sealed record BackupSetup(
    string Zip,
    List<string> StationIds,
    List<string> AddedStationIds,
    List<AmbientStationSetting> AmbientStations);

public sealed record BackupPhone(bool AlertsEnabled, bool StatusBarEnabled, bool MorningEnabled, string MorningTime);

public sealed record ExportResult(bool Ok, string? FileName, string? Error);

/// <summary>Not ok with no error is a cancelled pick. Browser is what the client writes back to localStorage.</summary>
public sealed record ImportResult(bool Ok, string? Error, Dictionary<string, string>? Browser);

public sealed record LocationResult(string? Zip, string? Error);

public static class SettingsBackups
{
    public const string AppName = "personal-weather";
    public const int CurrentVersion = 1;

    /// <summary>Far larger than any real file, which is a few kilobytes.</summary>
    public const int MaxCharacters = 1_000_000;

    private const int MaxItems = 200;

    /// <summary>Why a file can't be imported, or null when every part of it is well formed. Nothing is written first.</summary>
    public static string? Problem(SettingsBackup? backup)
    {
        if (backup is null || backup.App != AppName || backup.Browser is null)
        {
            return "That isn't a Personal Weather settings file.";
        }

        if (backup.Version != CurrentVersion)
        {
            return "That settings file is from a newer version of the app. Update the app, then import it again.";
        }

        if (backup.Browser.Count > MaxItems)
        {
            return "That settings file couldn't be read.";
        }

        if (backup.Setup is { } setup)
        {
            if (setup.Zip is null || !LocationResolver.IsValidZip(setup.Zip)
                || setup.StationIds is null || setup.AddedStationIds is null || setup.AmbientStations is null
                || setup.StationIds.Count + setup.AddedStationIds.Count + setup.AmbientStations.Count > MaxItems
                || !setup.StationIds.Concat(setup.AddedStationIds).All(id => id is not null && StationDirectory.IsValidId(id))
                || !setup.AmbientStations.All(station => station is not null
                    && station.DeviceId is not null && AmbientCatalog.IsDeviceId(station.DeviceId)
                    && (station.Zip is null || LocationResolver.IsValidZip(station.Zip))
                    && (station.Name is null || station.Name.Length <= 100)))
            {
                return "That settings file couldn't be read.";
            }
        }

        if (backup.Phone is { } phone && (phone.MorningTime is null || !TimeOnly.TryParseExact(phone.MorningTime, "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _)))
        {
            return "That settings file couldn't be read.";
        }

        return null;
    }
}
