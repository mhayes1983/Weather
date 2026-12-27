using System.Text.Json;
using System.Text.Json.Serialization;
using Weather.Core.Models;
using Weather.Core.Phone;

namespace Weather.Mobile;

/// <summary>
/// Everything from setup except the keys, which only ever live in secure storage. Settings saved by
/// older versions have no Ambient Weather lists, which read as null.
/// </summary>
public sealed record AppSettings(
    ForecastLocation Location,
    List<string> StationIds,
    List<string> AddedStationIds,
    List<string>? AmbientAccountIds = null,
    List<AmbientStationSetting>? AmbientStations = null);

public sealed record SetupStation(string Id, string Name, bool Selected);

public sealed record SetupAmbientAccount(string Id);

public sealed record SetupState(
    bool Complete,
    string? Zip,
    bool HasWeatherUnderground,
    bool HasAmbientWeather,
    bool HasWeatherApi,
    bool HasAirNow,
    bool HasMetNorway,
    bool HasPirateWeather,
    bool HasVisualCrossing,
    bool HasTomorrowIo,
    List<SetupStation> Stations,
    string AppVersion,
    List<SetupAmbientAccount> AmbientAccounts,
    List<AmbientStationSetting> AmbientStations);

/// <summary>
/// An Ambient Weather account in setup. A null ID is a new account. Null keys leave the saved
/// ones alone, so keys only ever cross the bridge going in.
/// </summary>
public sealed record SetupAmbientKeys(string? Id, string? ApiKey, string? ApplicationKey, bool Remove);

public sealed record AmbientDeviceChoice(string Id, string? Name);

/// <summary>A null key leaves the saved one alone, and a blank key removes it.</summary>
public sealed record SetupRequest(
    string Zip,
    string? WeatherUndergroundKey,
    string? WeatherApiKey,
    string? AirNowKey,
    string? MetNorwayUserAgent,
    string? PirateWeatherKey,
    string? VisualCrossingKey,
    string? TomorrowIoKey,
    List<string> StationIds,
    List<SetupAmbientKeys> AmbientAccounts,
    List<AmbientStationSetting> AmbientStations);

public sealed record SetupResult(bool Ok, string? Error);

public sealed record PhoneSettings(
    bool AlertsEnabled,
    bool NotificationsAllowed,
    bool StatusBarEnabled,
    bool MorningEnabled,
    string MorningTime,
    bool WatchEnabled,
    bool WatchShowsDays);

/// <summary>Where an update has got to. State is Idle, Checking, Current, Available, Downloading, Ready or Failed.</summary>
public sealed record UpdateStatus(
    string State,
    string InstalledVersion,
    string? NewVersion,
    string? PageUrl,
    int Percent,
    string? Message,
    bool NotifyEnabled,
    bool NotificationsAllowed,
    bool WatchEnabled);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(SetupState))]
[JsonSerializable(typeof(SetupRequest))]
[JsonSerializable(typeof(SetupResult))]
[JsonSerializable(typeof(PhoneSettings))]
[JsonSerializable(typeof(UpdateStatus))]
[JsonSerializable(typeof(List<SetupAmbientKeys>))]
[JsonSerializable(typeof(List<AmbientDeviceChoice>))]
[JsonSerializable(typeof(ExportResult))]
[JsonSerializable(typeof(ImportResult))]
[JsonSerializable(typeof(LocationResult))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(Dictionary<string, string?>))]
internal sealed partial class AppJson : JsonSerializerContext;

public sealed class SettingsStore
{
    public const string WeatherUndergroundKey = "weather-underground-key";
    public const string AmbientApiKey = "ambient-api-key";
    public const string AmbientApplicationKey = "ambient-application-key";
    public const string WeatherApiKey = "weatherapi-key";
    public const string AirNowKey = "airnow-key";

    /// <summary>Not a key, but it holds a contact, so it's kept with them and never sent to the client.</summary>
    public const string MetNorwayUserAgent = "metno-user-agent";
    public const string PirateWeatherKey = "pirateweather-key";
    public const string VisualCrossingKey = "visualcrossing-key";
    public const string TomorrowIoKey = "tomorrowio-key";

    /// <summary>The first Ambient Weather account, whose keys keep the names they had before there were several.</summary>
    public const string PrimaryAmbientAccount = "primary";

    public static string AmbientApiKeyFor(string account) =>
        account == PrimaryAmbientAccount ? AmbientApiKey : $"{AmbientApiKey}-{account}";

    public static string AmbientApplicationKeyFor(string account) =>
        account == PrimaryAmbientAccount ? AmbientApplicationKey : $"{AmbientApplicationKey}-{account}";

    /// <summary>The primary account first, then the others, whether or not their keys are still readable.</summary>
    public static List<string> AmbientAccounts(AppSettings? settings) =>
        [PrimaryAmbientAccount, .. settings?.AmbientAccountIds ?? []];

    public async Task<(string ApiKey, string ApplicationKey)?> GetAmbientKeysAsync(string account)
    {
        var apiKey = await GetKeyAsync(AmbientApiKeyFor(account));
        var applicationKey = await GetKeyAsync(AmbientApplicationKeyFor(account));
        return string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(applicationKey) ? null : (apiKey, applicationKey);
    }

    private const string SettingsName = "settings";

    public AppSettings? Load() =>
        Preferences.Default.Get<string?>(SettingsName, null) is { } json
            ? JsonSerializer.Deserialize(json, AppJson.Default.AppSettings)
            : null;

    public void Save(AppSettings settings) =>
        Preferences.Default.Set(SettingsName, JsonSerializer.Serialize(settings, AppJson.Default.AppSettings));

    public async Task<string?> GetKeyAsync(string name)
    {
        try
        {
            return await SecureStorage.Default.GetAsync(name);
        }
        catch (Exception)
        {
            // Android can lose the encryption key, for example after a restore. Setup can then ask again.
            return null;
        }
    }

    public async Task SetKeyAsync(string name, string? value)
    {
        if (value is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            SecureStorage.Default.Remove(name);
        }
        else
        {
            await SecureStorage.Default.SetAsync(name, value.Trim());
        }
    }
}
