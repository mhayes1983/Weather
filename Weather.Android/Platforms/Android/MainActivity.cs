using Android.App;
using Android.Content.PM;
using Android.OS;

namespace Weather.Mobile;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // MAUI has switched from the splash theme to its main theme by now. The pickers get readable buttons
        // without changing the app's colorPrimary, which sets the status bar's icons.
        Theme!.ApplyStyle(Resource.Style.WeatherPickers, true);
    }
}
