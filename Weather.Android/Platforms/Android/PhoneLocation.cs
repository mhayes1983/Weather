using Android.Content;
using Android.Locations;
using Android.OS;
using Location = Android.Locations.Location;

namespace Weather.Mobile;

/// <summary>
/// The phone's rough position, for setup's "Use my location". It's asked for once, with coarse location only,
/// and turned into a ZIP code straight away; the coordinates are never kept.
/// </summary>
internal static class PhoneLocation
{
    /// <summary>Coarse location only, so Android offers approximate location and never asks for precise.</summary>
    public sealed class CoarsePermission : Permissions.BasePlatformPermission
    {
        public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
            [(Android.Manifest.Permission.AccessCoarseLocation, true)];
    }

    /// <summary>A fresh fix where Android 11 and later can give one, else the last one known. Null if location is off.</summary>
    public static async Task<Location?> FindAsync(Context context, TimeSpan timeout)
    {
        var manager = (LocationManager)context.GetSystemService(Context.LocationService)!;
        var provider = OperatingSystem.IsAndroidVersionAtLeast(31) && manager.HasProvider(LocationManager.FusedProvider)
            ? LocationManager.FusedProvider
            : LocationManager.NetworkProvider;
        if (!manager.IsProviderEnabled(provider))
        {
            return null;
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            var found = new TaskCompletionSource<Location?>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var cancel = new CancellationSignal();
            manager.GetCurrentLocation(provider, cancel, context.MainExecutor!, new Found(found));
            if (await Task.WhenAny(found.Task, Task.Delay(timeout)) == found.Task && found.Task.Result is { } current)
            {
                return current;
            }

            cancel.Cancel();
        }

        return manager.GetLastKnownLocation(provider);
    }

    private sealed class Found(TaskCompletionSource<Location?> found) : Java.Lang.Object, Java.Util.Functions.IConsumer
    {
        public void Accept(Java.Lang.Object? value) => found.TrySetResult(value as Location);
    }
}
