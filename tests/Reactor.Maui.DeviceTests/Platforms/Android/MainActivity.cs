using Android.App;
using Android.Content.PM;
using Android.OS;

namespace Reactor.Maui.DeviceTests;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // `adb shell am start -e REACTOR_DEVICE_TEST_FILTER '<a>|<b>'` (run.sh passes it on, quoted for the device shell).
        if (Intent?.GetStringExtra("REACTOR_DEVICE_TEST_FILTER") is { Length: > 0 } filter)
            System.Environment.SetEnvironmentVariable("REACTOR_DEVICE_TEST_FILTER", filter);
        // run.sh passes REACTOR_HOST_MOTION=1 on when it may change the device's motion settings (opt-in).
        if (Intent?.GetStringExtra("REACTOR_HOST_MOTION") == "1")
            System.Environment.SetEnvironmentVariable("REACTOR_HOST_MOTION", "1");
        if (Intent?.GetStringExtra("REACTOR_HOST_A11Y_DUMP") == "1")
            System.Environment.SetEnvironmentVariable("REACTOR_HOST_A11Y_DUMP", "1");
        base.OnCreate(savedInstanceState);
    }
}
