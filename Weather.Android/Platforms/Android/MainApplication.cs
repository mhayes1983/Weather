using Android.App;
using Android.Runtime;

namespace Weather.Mobile;

[Application]
public class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    public override void OnCreate()
    {
        base.OnCreate();

        // Keeps the refresh scheduled across updates, or stops it if nothing needs it any more.
        PhoneWork.Schedule(this);
        var state = IPlatformApplication.Current!.Services.GetRequiredService<PhoneState>();
        MorningSummary.Schedule(this, state, AndroidX.Work.ExistingWorkPolicy.Keep!);
        UpdateCheck.Schedule(this, state);

        // After an update, its notification and download are no longer needed.
        UpdateCheck.ClearIfInstalled(this, state);
        AppUpdater.RemovePartialDownload();
        _ = Task.Run(() => AppUpdater.RemoveOldDownload(this));
    }
}
