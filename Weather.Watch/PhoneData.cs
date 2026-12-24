using System.Text;
using Android.Content;
using Android.Gms.Extensions;
using Android.Gms.Wearable;
using Weather.Core.Phone;

namespace Weather.Wear;

/// <summary>
/// Reads what the phone has already sent. <see cref="PhoneListener"/> hears only of changes, so anything sent before
/// this app was installed, and not changed since, would otherwise never arrive.
/// </summary>
public static class PhoneData
{
    /// <summary>Shared with <see cref="PhoneListener"/>, so a change that arrives during a read wins.</summary>
    public static readonly WatchInbox Inbox = new();

    // The system gives up on a source that's slow to answer, so a face shows what's saved rather than wait longer.
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    /// <summary>Fills in the parts that are missing, and says whether it found any. It never replaces a saved part.</summary>
    public static async Task<bool> FillMissingAsync(Context context)
    {
        try
        {
            return await Inbox.FillMissingAsync(new WatchStore(context), () => ReadSentAsync(context)).WaitAsync(Limit);
        }
        catch (Exception exception)
        {
            Android.Util.Log.Warn("PhoneData", exception.GetType().Name);
            return false;
        }
    }

    private static async Task<IReadOnlyDictionary<string, string>> ReadSentAsync(Context context)
    {
        using var items = await WearableClass.GetDataClient(context)!.GetDataItems()!.AsAsync<DataItemBuffer>();
        var sent = new Dictionary<string, string>();
        for (var i = 0; i < items.Count; i++)
        {
            if (Android.Runtime.Extensions.JavaCast<IDataItem>(items.Get(i) as Java.Lang.Object) is { Uri.Path: { } path } item && item.GetData() is { } data)
            {
                sent[path] = Encoding.UTF8.GetString(data);
            }
        }

        items.Release();
        return sent;
    }
}
