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
        // The runner-per-window mutant (the flake ledger, round 4).
        if (Intent?.GetStringExtra("REACTOR_RUNNER_PER_WINDOW") == "1")
            System.Environment.SetEnvironmentVariable("REACTOR_RUNNER_PER_WINDOW", "1");
        // Why a process gets a second window: each activity's creation and end, with what Android says about it.
        System.Console.WriteLine($"REACTOR-ACTIVITY created {System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this)} task {TaskId}, restored {savedInstanceState is not null}, flags 0x{(int)(Intent?.Flags ?? 0):X}");
        base.OnCreate(savedInstanceState);
    }

    // Every key event the window dispatches, after the keyboard app (IME) has seen it: whether a key the run script
    // injected reached the app, and when (the flake ledger, round 4).
    public override bool DispatchKeyEvent(Android.Views.KeyEvent? e)
    {
        if (e is not null) DesktopPlatform.AndroidKeyDispatched(e);
        return base.DispatchKeyEvent(e);
    }

    protected override void OnNewIntent(Android.Content.Intent? intent)
    {
        System.Console.WriteLine($"REACTOR-ACTIVITY new intent {System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this)}");
        base.OnNewIntent(intent);
    }

    protected override void OnDestroy()
    {
        System.Console.WriteLine($"REACTOR-ACTIVITY destroyed {System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this)}, finishing {IsFinishing}, changing configurations {IsChangingConfigurations}");
        base.OnDestroy();
    }
}
