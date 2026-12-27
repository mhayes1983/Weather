using Android.Content;
using Android.Content.PM;
using Weather.Core.Phone;
using AndroidSettings = Android.Provider.Settings;
using Uri = Android.Net.Uri;

namespace Weather.Mobile;

/// <summary>
/// Finds the app's newest GitHub release, downloads it and opens Android's installer, which always asks the person
/// before installing. The client only sees where that has got to. It never gives an address or a file. A download
/// carries on while Settings is closed, and one check or download runs at a time.
/// </summary>
public sealed class AppUpdater(AppHost host, PhoneState phone)
{
    private const string CouldNotCheck = "Updates couldn't be checked. Check your connection and try again.";

    private readonly Lock _lock = new();
    private UpdateState _state = UpdateState.Idle;
    private AppRelease? _release;
    private int _percent;
    private string? _message;

    // Android's installer reads the file from here. Caches aren't backed up, and Android can clear them.
    private static string ApkPath => Path.Combine(FileSystem.CacheDirectory, "updates", AppUpdates.ApkName);

    private static string Installed => AppInfo.Current.VersionString;

    public UpdateStatus Status()
    {
        // Someone who tapped the notification finds the new version already looked up.
        if (_state == UpdateState.Idle && AppUpdates.IsNewer(phone.NotifiedVersion, Installed))
        {
            StartCheck();
        }

        lock (_lock)
        {
            return new UpdateStatus(
                _state.ToString(),
                Installed,
                _release?.Version,
                _release?.PageUrl,
                _percent,
                _message,
                phone.UpdatesEnabled,
                AlertNotifier.CanNotify(Android.App.Application.Context),
                phone.WatchEnabled);
        }
    }

    public void StartCheck()
    {
        if (TryBegin(UpdateState.Checking))
        {
            _ = Task.Run(CheckAsync);
        }
    }

    public void StartInstall()
    {
        AppRelease? release;
        lock (_lock)
        {
            release = _release;
        }

        if (release is not null && TryBegin(UpdateState.Downloading))
        {
            _ = Task.Run(() => InstallAsync(release));
        }
    }

    /// <summary>
    /// Takes the newer version the daily check found, so Settings shows it even if an earlier check said the app was
    /// up to date or failed.
    /// </summary>
    public void Offer(AppRelease release)
    {
        lock (_lock)
        {
            if (_state is not (UpdateState.Checking or UpdateState.Downloading) && _release?.Version != release.Version)
            {
                (_state, _release, _message) = (UpdateState.Available, release, null);
            }
        }
    }

    /// <summary>Removes a download that Android cut short by closing the app. Only at startup, before one can begin.</summary>
    public static void RemovePartialDownload()
    {
        try
        {
            var part = AppUpdateService.PartPath(ApkPath);
            if (File.Exists(part))
            {
                File.Delete(part);
            }
        }
        catch (Exception exception)
        {
            Android.Util.Log.Warn("AppUpdater", exception.GetType().Name);
        }
    }

    /// <summary>Removes a downloaded APK once it's installed, or once a newer version was installed another way.</summary>
    public static void RemoveOldDownload(Context context)
    {
        try
        {
            if (File.Exists(ApkPath) && (Archive(context) is not { } apk || VersionCode(apk) <= VersionCode(InstalledPackage(context))))
            {
                File.Delete(ApkPath);
            }
        }
        catch (Exception exception)
        {
            Android.Util.Log.Warn("AppUpdater", exception.GetType().Name);
        }
    }

    private bool TryBegin(UpdateState state)
    {
        lock (_lock)
        {
            if (_state is UpdateState.Checking or UpdateState.Downloading)
            {
                return false;
            }

            (_state, _percent, _message) = (state, 0, null);
            return true;
        }
    }

    private void End(UpdateState state, string? message = null)
    {
        lock (_lock)
        {
            (_state, _message) = (state, message);
        }
    }

    private async Task CheckAsync()
    {
        try
        {
            var latest = await host.Get<AppUpdateService>().GetLatestAsync();
            var newer = AppUpdates.IsNewer(latest.Version, Installed);
            lock (_lock)
            {
                _release = newer ? latest : null;
            }

            End(newer ? UpdateState.Available : UpdateState.Current);
        }
        catch (Exception exception)
        {
            Android.Util.Log.Warn("AppUpdater", exception.GetType().Name);
            lock (_lock)
            {
                _release = null;
            }

            End(UpdateState.Failed, CouldNotCheck);
        }
    }

    private async Task InstallAsync(AppRelease release)
    {
        var context = Android.App.Application.Context;
        try
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(26) && !context.PackageManager!.CanRequestPackageInstalls())
            {
                var allow = new Intent(AndroidSettings.ActionManageUnknownAppSources, Uri.Parse($"package:{context.PackageName}"));
                await OpenAsync(context, allow);
                End(UpdateState.Available, "Android needs your permission first. Allow Personal Weather to install apps, then come back and press the button again.");
                return;
            }

            await host.Get<AppUpdateService>().DownloadAsync(release, ApkPath, percent =>
            {
                lock (_lock)
                {
                    _percent = percent;
                }
            });

            if (Problem(context) is { } problem)
            {
                File.Delete(ApkPath);
                End(UpdateState.Available, problem);
                return;
            }

            var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(context, $"{context.PackageName}.fileProvider", new Java.IO.File(ApkPath));
            var install = new Intent(Intent.ActionView);
            install.SetDataAndType(uri, "application/vnd.android.package-archive");
            install.AddFlags(ActivityFlags.GrantReadUriPermission);
            await OpenAsync(context, install);

            // Android doesn't open it if the person has left the app, or they may cancel, so the button stays.
            End(UpdateState.Ready);
        }
        catch (Exception exception)
        {
            Android.Util.Log.Warn("AppUpdater", exception.GetType().Name);
            End(UpdateState.Available, "The update couldn't be downloaded or opened. Check your connection and free space, then try again.");
        }
    }

    private static Task OpenAsync(Context context, Intent intent) =>
        MainThread.InvokeOnMainThreadAsync(() =>
        {
            intent.AddFlags(ActivityFlags.NewTask);
            context.StartActivity(intent);
        });

    // Android makes the same checks, but its message doesn't say why.
    private static string? Problem(Context context)
    {
        var installed = InstalledPackage(context);
        if (Archive(context) is not { } apk || apk.PackageName != context.PackageName || VersionCode(apk) <= VersionCode(installed))
        {
            return "The download isn't a newer version of this app.";
        }

        // Some Android versions can't read a file's certificate, which leaves this to the installer.
        return Signers(apk) is { } theirs && Signers(installed) is { } ours && !theirs.SetEquals(ours)
            ? "This copy wasn't installed from GitHub, so it can't be updated from there."
            : null;
    }

#pragma warning disable CA1422 // The replacements need Android 13, and these still work there.
    private static PackageInfoFlags SignerFlags =>
        OperatingSystem.IsAndroidVersionAtLeast(28) ? PackageInfoFlags.SigningCertificates : PackageInfoFlags.Signatures;

    private static PackageInfo InstalledPackage(Context context) =>
        context.PackageManager!.GetPackageInfo(context.PackageName!, SignerFlags)!;

    private static PackageInfo? Archive(Context context) =>
        context.PackageManager!.GetPackageArchiveInfo(ApkPath, SignerFlags);

    private static long VersionCode(PackageInfo package) =>
        OperatingSystem.IsAndroidVersionAtLeast(28) ? package.LongVersionCode : package.VersionCode;

    private static HashSet<string>? Signers(PackageInfo package)
    {
        var signatures = OperatingSystem.IsAndroidVersionAtLeast(28)
            ? package.SigningInfo?.GetApkContentsSigners()
            : package.Signatures;
        return signatures is { Count: > 0 } ? signatures.Select(signature => signature.ToCharsString()!).ToHashSet() : null;
    }
#pragma warning restore CA1422

    private enum UpdateState
    {
        Idle,
        Checking,
        Current,
        Available,
        Downloading,
        Ready,
        Failed,
    }
}
