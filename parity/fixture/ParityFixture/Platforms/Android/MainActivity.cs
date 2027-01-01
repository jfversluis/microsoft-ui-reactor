using Android.App;
using Android.Content.PM;
using Android.OS;

namespace ParityFixture;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // The variant comes as an intent extra on Android (Appium: optionalIntentArguments "--es variant direct").
        Variant.Set(Intent?.GetStringExtra("variant"));
        Mutant.Set(Intent?.GetStringExtra("mutant"));
        base.OnCreate(savedInstanceState);
    }
}
