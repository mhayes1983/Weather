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
    // Sends and deletes run in order, so turning the watch off can't be overtaken by a refresh still sending.
    private static readonly SemaphoreSlim Running = new(1, 1);

    /// <summary>The unit and what the columns show, or nothing at all when sending is off.</summary>
    public static Task SendSettingsAsync(Context context, PhoneState state) =>
        RunAsync(async () =>
        {
            if (state.WatchEnabled)
            {
                await PutAsync(context, WatchDisplay.SettingsPath, new WatchSettings(state.Celsius, state.WatchShowsDays), WatchJson.Default.WatchSettings);
            }
            else
            {
                await DeleteAsync(context, WatchDisplay.SettingsPath);
                await DeleteAsync(context, WatchDisplay.NowPath);
                await DeleteAsync(context, WatchDisplay.ForecastPath);
            }
        });

    /// <summary>Sends each part that's good. A null one leaves the watch what it has.</summary>
    public static Task SendWeatherAsync(Context context, PhoneState state, string stationId, WatchNow? now, WatchForecast? forecast) =>
        RunAsync(async () =>
        {
            // Checked here, in the queue, because either can change while a refresh runs.
            if (!state.WatchEnabled || state.StationId != stationId)
            {
                return;
            }

            await PutAsync(context, WatchDisplay.SettingsPath, new WatchSettings(state.Celsius, state.WatchShowsDays), WatchJson.Default.WatchSettings);
            if (now is not null)
            {
                await PutAsync(context, WatchDisplay.NowPath, now, WatchJson.Default.WatchNow);
            }

            if (forecast is not null)
            {
                await PutAsync(context, WatchDisplay.ForecastPath, forecast, WatchJson.Default.WatchForecast);
            }
        });

    /// <summary>Removes the old station's weather when the default station changes.</summary>
    public static Task ClearWeatherAsync(Context context) =>
        RunAsync(async () =>
        {
            await DeleteAsync(context, WatchDisplay.NowPath);
            await DeleteAsync(context, WatchDisplay.ForecastPath);
        });

    private static async Task RunAsync(Func<Task> send)
    {
        await Running.WaitAsync();
        try
        {
            await send();
        }
        catch (Exception exception)
        {
            // Usually no Play services or no Wear OS app on the phone, where there's no watch to send to.
            Android.Util.Log.Warn("WatchSync", exception.GetType().Name);
        }
        finally
        {
            Running.Release();
        }
    }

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
