using Android.App;
using Android.Content;
using Android.Gms.Extensions;
using Android.Gms.Wearable;
using Android.OS;
using Android.Widget;
using Weather.Core.Phone;

namespace Weather.Wear;

/// <summary>
/// Opened by tapping the weather: which station it is, when it was read, and a way to ask the phone for more.
/// It redraws when the phone's answer arrives.
/// </summary>
[Activity(Name = "com.mhayes1983.weather.StatusActivity", Label = "Personal Weather", MainLauncher = true, Exported = true, Theme = "@android:style/Theme.DeviceDefault")]
public sealed class StatusActivity : Activity, ISharedPreferencesOnSharedPreferenceChangeListener
{
    private WatchStore store = null!;
    private TextView message = null!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.status);
        store = new WatchStore(this);
        message = FindViewById<TextView>(Resource.Id.status_message)!;
        FindViewById<Button>(Resource.Id.status_refresh)!.Click += async (_, _) => await RefreshAsync();
    }

    protected override async void OnResume()
    {
        base.OnResume();
        GetSharedPreferences("weather", FileCreationMode.Private)!.RegisterOnSharedPreferenceChangeListener(this);
        message.Text = "";
        Draw();

        // Saving a part redraws this screen through the listener above; the faces have to be told.
        if (await PhoneData.FillMissingAsync(this))
        {
            WeatherSource.UpdateAll(this);
        }
    }

    protected override void OnPause()
    {
        GetSharedPreferences("weather", FileCreationMode.Private)!.UnregisterOnSharedPreferenceChangeListener(this);
        base.OnPause();
    }

    public void OnSharedPreferenceChanged(ISharedPreferences? sharedPreferences, string? key) =>
        RunOnUiThread(() =>
        {
            message.Text = "";
            Draw();
        });

    private void Draw()
    {
        var reading = store.Now;
        var current = WatchDisplay.Current(reading, store.Forecast, store.Settings, DateTimeOffset.Now);
        FindViewById<TextView>(Resource.Id.status_station)!.Text = reading?.StationName ?? "Personal Weather";
        FindViewById<TextView>(Resource.Id.status_weather)!.Text = current.Description;
        FindViewById<TextView>(Resource.Id.status_read)!.Text = reading is null
            ? ""
            : $"Read {Android.Text.Format.DateUtils.GetRelativeTimeSpanString(reading.ReadAt.ToUnixTimeMilliseconds())}";
    }

    private async Task RefreshAsync()
    {
        message.Text = "Asking your phone…";
        try
        {
            var nodes = await WearableClass.GetNodeClient(this)!.GetConnectedNodesAsync();
            if (nodes is null || nodes.Count == 0)
            {
                message.Text = "Your phone isn't connected.";
                return;
            }

            foreach (var node in nodes)
            {
                await WearableClass.GetMessageClient(this)!.SendMessageAsync(node!.Id!, WatchDisplay.RefreshPath, []);
            }

            message.Text = "Asked your phone.";
        }
        catch (Exception exception)
        {
            Android.Util.Log.Warn("StatusActivity", exception.GetType().Name);
            message.Text = "Your phone couldn't be reached.";
        }
    }
}
