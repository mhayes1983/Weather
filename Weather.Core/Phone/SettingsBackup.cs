using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Weather.Core.Locations;
using Weather.Core.Station;

namespace Weather.Core.Phone;

/// <summary>An Ambient Weather device's settings in the app, by the ID Core gives it. Never its MAC address.</summary>
public sealed record AmbientStationSetting(string DeviceId, string? Name, string? Zip, bool Hidden, bool Home);

/// <summary>
/// The app's exported settings file: the client's saved choices from localStorage, setup, the phone settings and
/// the keys. Keys are only ever written to a file encrypted with the person's password (<see cref="SettingsCrypto"/>),
/// and only read from one, and they never reach the client.
/// </summary>
public sealed record SettingsBackup(
    string App,
    int Version,
    DateTimeOffset Exported,
    Dictionary<string, string?> Browser,
    BackupSetup? Setup,
    BackupPhone? Phone,
    BackupKeys? Keys = null);

/// <summary>
/// The keys saved in setup. A null key wasn't set when the file was saved, so importing leaves the phone's own.
/// MET Norway's User-Agent isn't a key, but it holds a contact, so it's kept with them.
/// </summary>
public sealed record BackupKeys(
    string? WeatherUnderground,
    string? WeatherApi,
    string? AirNow,
    string? MetNorwayUserAgent,
    string? PirateWeather,
    string? VisualCrossing,
    string? TomorrowIo,
    List<BackupAmbientKeys> Ambient);

/// <summary>An Ambient Weather account's two keys, the first account first.</summary>
public sealed record BackupAmbientKeys(string ApiKey, string ApplicationKey);

/// <summary>Setup's choices. Ambient Weather device IDs come from the account's key, so they match only with the same keys.</summary>
public sealed record BackupSetup(
    string Zip,
    List<string> StationIds,
    List<string> AddedStationIds,
    List<AmbientStationSetting> AmbientStations);

/// <summary>The watch and update settings came later, so a file without them reads as off, with hours.</summary>
public sealed record BackupPhone(
    bool AlertsEnabled,
    bool StatusBarEnabled,
    bool MorningEnabled,
    string MorningTime,
    bool WatchEnabled = false,
    bool WatchShowsDays = false,
    bool UpdatesEnabled = false);

/// <summary>How the file is read and written, here so the tests read files the way the app does.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(SettingsBackup))]
public sealed partial class BackupJson : JsonSerializerContext;

public static class SettingsBackups
{
    public const string AppName = "personal-weather";
    public const int CurrentVersion = 1;

    /// <summary>Far larger than any real file, which is a few kilobytes.</summary>
    public const int MaxCharacters = 1_000_000;

    /// <summary>The longest browser value the client accepts (readBrowserSettings in settingsBackup.ts).</summary>
    public const int MaxValueLength = 100_000;

    private const int MaxItems = 200;

    /// <summary>Far longer than any real key or User-Agent.</summary>
    public const int MaxKeyLength = 500;

    /// <summary>More Ambient Weather accounts than anyone has.</summary>
    public const int MaxAmbientAccounts = 20;

    /// <summary>
    /// Why a well-formed file can't be imported on this phone, or null. First-time setup can import a file in place of
    /// its steps, so the file then needs a setup of its own. Keys need one to be saved with too, because extra Ambient
    /// Weather accounts are listed in the settings.
    /// </summary>
    public static string? SetupProblem(SettingsBackup backup, bool phoneIsSetUp) =>
        backup.Setup is null && !phoneIsSetUp
            ? "That file has no location or stations. Finish setup on this phone, then import it from Settings."
            : null;

    private const string Unreadable = "That settings file couldn't be read.";

    /// <summary>
    /// Why a file can't be imported, or null when every part of it is well formed, including everything the client
    /// will check again, so an import is never half applied. Nothing is written before this. It's only given what
    /// <see cref="SettingsCrypto.Decrypt"/> opened, so every file it sees was encrypted.
    /// </summary>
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

        if (backup.Browser.Count > MaxItems || backup.Browser.Values.Any(value => value is null || value.Length > MaxValueLength))
        {
            return Unreadable;
        }

        if (backup.Setup is { } setup && !IsWellFormed(setup))
        {
            return Unreadable;
        }

        if (backup.Keys is { } keys && !IsWellFormed(keys))
        {
            return Unreadable;
        }

        if (backup.Phone is { } phone
            && (phone.MorningTime is null
                || !TimeOnly.TryParseExact(phone.MorningTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)))
        {
            return Unreadable;
        }

        return null;
    }

    private static bool IsWellFormed(BackupKeys keys) =>
        new[] { keys.WeatherUnderground, keys.WeatherApi, keys.AirNow, keys.MetNorwayUserAgent, keys.PirateWeather, keys.VisualCrossing, keys.TomorrowIo }
            .All(key => key is null || IsKey(key))
        && keys.Ambient is not null && keys.Ambient.Count <= MaxAmbientAccounts
        && keys.Ambient.All(account => account is not null && IsKey(account.ApiKey) && IsKey(account.ApplicationKey));

    // Keys go into query strings and headers, so control characters are refused outright.
    private static bool IsKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) && key.Length <= MaxKeyLength && !key.Any(char.IsControl);

    /// <summary>
    /// The file's Ambient Weather accounts this phone doesn't have yet, matched by API key, in the file's order.
    /// The phone's own accounts stay as they are, so their device IDs and station settings don't change.
    /// </summary>
    public static List<BackupAmbientKeys> NewAmbientAccounts(IEnumerable<string> phoneApiKeys, IEnumerable<BackupAmbientKeys> imported)
    {
        var known = phoneApiKeys.Select(key => key.Trim()).ToHashSet(StringComparer.Ordinal);
        return imported
            .Select(account => new BackupAmbientKeys(account.ApiKey.Trim(), account.ApplicationKey.Trim()))
            .Where(account => known.Add(account.ApiKey))
            .ToList();
    }

    private static bool IsWellFormed(BackupSetup setup) =>
        setup.Zip is not null && LocationResolver.IsValidZip(setup.Zip)
        && setup.StationIds is not null && setup.AddedStationIds is not null && setup.AmbientStations is not null
        && setup.StationIds.Count + setup.AddedStationIds.Count + setup.AmbientStations.Count <= MaxItems
        && setup.StationIds.Concat(setup.AddedStationIds).All(id => id is not null && StationDirectory.IsValidId(id))
        && setup.AmbientStations.All(station => station is not null
            && AmbientCatalog.IsDeviceId(station.DeviceId)
            && (string.IsNullOrWhiteSpace(station.Zip) || LocationResolver.IsValidZip(station.Zip.Trim()))
            && (station.Name is null || station.Name.Length <= 100));

    /// <summary>
    /// Trims names and ZIPs, turns blanks into null, and keeps the first entry for each device, as setup saves them.
    /// </summary>
    public static List<AmbientStationSetting> Normalize(IEnumerable<AmbientStationSetting> stations) =>
        stations
            .Where(station => AmbientCatalog.IsDeviceId(station.DeviceId))
            .DistinctBy(station => station.DeviceId, StringComparer.OrdinalIgnoreCase)
            .Select(station => station with
            {
                Name = string.IsNullOrWhiteSpace(station.Name) ? null : station.Name.Trim(),
                Zip = string.IsNullOrWhiteSpace(station.Zip) ? null : station.Zip.Trim(),
            })
            .ToList();

    /// <summary>
    /// An import's Ambient Weather station settings joined with the phone's own. Device IDs come from each account's
    /// key, so a file from another account names other devices: the phone's entries the file doesn't mention stay,
    /// and the file wins for a device both name. The file's home choice applies only when it's a device this phone
    /// already has settings for, or the phone has chosen no home, so another account's home can't displace this one.
    /// </summary>
    public static List<AmbientStationSetting> MergeAmbient(IEnumerable<AmbientStationSetting>? current, IEnumerable<AmbientStationSetting> imported)
    {
        var mine = Normalize(current ?? []);
        var theirs = Normalize(imported);
        var known = mine.Select(station => station.DeviceId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var theirHome = theirs.FirstOrDefault(station => station.Home)?.DeviceId;
        var ownHome = mine.FirstOrDefault(station => station.Home)?.DeviceId;
        var home = theirHome is not null && (known.Contains(theirHome) || ownHome is null) ? theirHome : ownHome;

        var byId = theirs.ToDictionary(station => station.DeviceId, StringComparer.OrdinalIgnoreCase);
        var merged = mine
            .Select(station => byId.Remove(station.DeviceId, out var replacement) ? replacement : station)
            .Concat(theirs.Where(station => byId.ContainsKey(station.DeviceId)))
            .ToList();

        return merged
            .Select(station => station with { Home = string.Equals(station.DeviceId, home, StringComparison.OrdinalIgnoreCase) })
            .ToList();
    }
}
