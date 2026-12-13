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
        MorningSummary.Schedule(this, IPlatformApplication.Current!.Services.GetRequiredService<PhoneState>(), AndroidX.Work.ExistingWorkPolicy.Keep!);
    }
}
