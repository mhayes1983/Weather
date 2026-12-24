using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Android.App;
using Android.Content;
using Android.Gms.Extensions;
using Android.Gms.Wearable;
using Weather.Core.Phone;

namespace Weather.Mobile;

/// <summary>
/// Sends the watch app what its face shows, through the Wear OS Data Layer, which delivers it when the watch is
/// next in reach and joins only apps with this one's ID and signing key. No key, ZIP code or coordinates are sent.
/// A phone with no watch, or without Google Play services, isn't an error.
/// </summary>
public static class WatchSync
{
    // Usually these answer at once. Failing usually means no Play services or no Wear OS app on the phone, where
    // there's no watch to send to.
    private static readonly WatchSendQueue Queue = new(
        TimeSpan.FromSeconds(10),
        exception => Android.Util.Log.Warn("WatchSync", exception.GetType().Name));

    /// <summary>The unit and what the columns show, or nothing at all when sending is off.</summary>
    public static Task SendSettingsAsync(Context context, PhoneState state)
    {
        return Queue.RunAsync(Steps());

        IEnumerable<Func<Task>> Steps()
        {
            if (state.WatchEnabled)
            {
                yield return () => PutSettingsAsync(context, state);
            }
            else
            {
                yield return () => DeleteAsync(context, WatchDisplay.SettingsPath);
                yield return () => DeleteAsync(context, WatchDisplay.NowPath);
                yield return () => DeleteAsync(context, WatchDisplay.ForecastPath);
            }
        }
    }

    /// <summary>Sends each part that's good. A null one leaves the watch what it has.</summary>
    public static Task SendWeatherAsync(Context context, PhoneState state, string stationId, WatchNow? now, WatchForecast? forecast)
    {
        // Without a watch, a refresh never waits for the queue.
        return state.WatchEnabled ? Queue.RunAsync(Steps()) : Task.CompletedTask;

        IEnumerable<Func<Task>> Steps()
        {
            // Checked again here, when the queue gets to it, because either can change while a refresh runs.
            if (!state.WatchEnabled || state.StationId != stationId)
            {
                yield break;
            }

            yield return () => PutSettingsAsync(context, state);
            if (now is not null)
            {
                yield return () => PutAsync(context, WatchDisplay.NowPath, now, WatchJson.Default.WatchNow);
            }

            if (forecast is not null)
            {
                yield return () => PutAsync(context, WatchDisplay.ForecastPath, forecast, WatchJson.Default.WatchForecast);
            }
        }
    }

    /// <summary>Removes the old station's weather when the default station changes.</summary>
    public static Task ClearWeatherAsync(Context context) =>
        Queue.RunAsync([() => DeleteAsync(context, WatchDisplay.NowPath), () => DeleteAsync(context, WatchDisplay.ForecastPath)]);

    private static Task PutSettingsAsync(Context context, PhoneState state) =>
        PutAsync(context, WatchDisplay.SettingsPath, new WatchSettings(state.Celsius, state.WatchShowsDays), WatchJson.Default.WatchSettings);

    // Urgent, because the Data Layer can otherwise hold an item for up to half an hour.
    private static async Task PutAsync<T>(Context context, string path, T value, JsonTypeInfo<T> type)
    {
        var request = PutDataRequest.Create(path)!.SetData(JsonSerializer.SerializeToUtf8Bytes(value, type))!.SetUrgent()!;
        await WearableClass.GetDataClient(context)!.PutDataItemAsync(request);
    }

    private static async Task DeleteAsync(Context context, string path) =>
        await WearableClass.GetDataClient(context)!.DeleteDataItemsAsync(Android.Net.Uri.Parse($"wear://*{path}")!);
}

/// <summary>Refreshes when the watch asks. The usual caches still apply, so asking often makes no extra calls.</summary>
[Service(Name = "com.mhayes1983.weather.WatchListener", Exported = true)]
[IntentFilter(["com.google.android.gms.wearable.MESSAGE_RECEIVED"], DataScheme = "wear", DataHost = "*", DataPath = WatchDisplay.RefreshPath)]
public sealed class WatchListener : WearableListenerService
{
    public override void OnMessageReceived(IMessageEvent message)
    {
        if (message.Path == WatchDisplay.RefreshPath && new PhoneState().WatchEnabled)
        {
            PhoneWork.Schedule(this, refreshNow: true);
        }
    }
}
