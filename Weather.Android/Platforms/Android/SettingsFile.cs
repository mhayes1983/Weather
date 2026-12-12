using Android.Content;
using Android.Provider;

namespace Weather.Mobile;

/// <summary>Writes an exported settings file to the phone's Downloads folder, where the file picker can find it.</summary>
internal static class SettingsFile
{
    /// <summary>
    /// Returns the name it was saved under. Android 10 and later only: earlier versions need a storage permission
    /// for Downloads, which the app doesn't ask for.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android29.0")]
    public static async Task<string> SaveAsync(Context context, string name, string json)
    {
        // Downloads needs no storage permission from Android 10, and Android renames a clash with " (1)".
        using var values = new ContentValues();
        values.Put(MediaStore.IMediaColumns.DisplayName, name);
        values.Put(MediaStore.IMediaColumns.MimeType, "application/json");
        values.Put(MediaStore.IMediaColumns.RelativePath, Android.OS.Environment.DirectoryDownloads);
        var resolver = context.ContentResolver!;
        var uri = resolver.Insert(MediaStore.Downloads.ExternalContentUri, values) ?? throw new IOException("Downloads couldn't be written.");
        await using (var output = resolver.OpenOutputStream(uri) ?? throw new IOException("Downloads couldn't be written."))
        {
            await output.WriteAsync(System.Text.Encoding.UTF8.GetBytes(json));
        }

        // The name Android gave it, which differs when one was already there.
        using var cursor = resolver.Query(uri, [MediaStore.IMediaColumns.DisplayName], null, null, null);
        return cursor is not null && cursor.MoveToFirst() ? cursor.GetString(0) ?? name : name;
    }
}
