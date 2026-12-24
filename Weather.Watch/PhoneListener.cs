using System.Text;
using Android.App;
using Android.Content;
using Android.Gms.Wearable;
using Weather.Core.Phone;

namespace Weather.Wear;

/// <summary>Saves what the phone sends, then asks the watch faces showing it to update.</summary>
[Service(Name = "com.mhayes1983.weather.PhoneListener", Exported = true)]
[IntentFilter(["com.google.android.gms.wearable.DATA_CHANGED"], DataScheme = "wear", DataHost = "*", DataPathPrefix = WatchDisplay.PathPrefix + "/")]
public sealed class PhoneListener : WearableListenerService
{
    public override void OnDataChanged(DataEventBuffer events)
    {
        var store = new WatchStore(this);
        foreach (var change in Events(events))
        {
            if (change.DataItem is not { Uri.Path: { } path } item)
            {
                continue;
            }

            // Type 1 is a change and 2 is a delete.
            store.Save(path, change.Type == DataEvent.TypeDeleted ? null : item.GetData() is { } data ? Encoding.UTF8.GetString(data) : null);
        }

        WeatherSource.UpdateAll(this);
    }

    private static IEnumerable<IDataEvent> Events(DataEventBuffer events)
    {
        for (var i = 0; i < events.Count; i++)
        {
            if (Android.Runtime.Extensions.JavaCast<IDataEvent>(events.Get(i) as Java.Lang.Object) is { } change)
            {
                yield return change;
            }
        }
    }
}
