using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Android.Content;
using Weather.Core.Phone;

namespace Weather.Wear;

/// <summary>
/// The last reading, forecast and settings the phone sent, kept so the face can draw straight after a restart or
/// while the phone is out of range. Turning the watch off in the phone app removes them.
/// </summary>
public sealed class WatchStore(Context context) : IWatchParts
{
    private readonly ISharedPreferences store = context.GetSharedPreferences("weather", FileCreationMode.Private)!;

    public WatchNow? Now => Read(WatchDisplay.NowPath, WatchJson.Default.WatchNow);

    public WatchForecast? Forecast => Read(WatchDisplay.ForecastPath, WatchJson.Default.WatchForecast);

    public WatchSettings? Settings => Read(WatchDisplay.SettingsPath, WatchJson.Default.WatchSettings);

    public bool Has(string path) => store.Contains(path);

    /// <summary>Saves what arrived at a path, or removes it when <paramref name="json"/> is null. Only the inbox calls it.</summary>
    public void Save(string path, string? json)
    {
        using var edit = store.Edit()!;
        if (json is null)
        {
            edit.Remove(path);
        }
        else
        {
            edit.PutString(path, json);
        }

        // Commit, not Apply: the sources are asked to update straight after, and the process may end.
        edit.Commit();
    }

    private T? Read<T>(string path, JsonTypeInfo<T> type) where T : class
    {
        try
        {
            return store.GetString(path, null) is { } json ? JsonSerializer.Deserialize(json, type) : null;
        }
        catch (JsonException)
        {
            // From a phone app version with a different shape; the next refresh replaces it.
            return null;
        }
    }
}
