using Android.App;
using Android.Content.PM;
using Android.OS;

namespace Reactor.Maui.Benchmark;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // `adb shell am start -e REACTOR_BENCH_MODE anchor` (run.sh passes every REACTOR_BENCH_* setting on).
        foreach (var name in new[] { "REACTOR_BENCH_MODE", "REACTOR_BENCH_WARMUP", "REACTOR_BENCH_MEASURED", "REACTOR_BENCH_SHORT_REPEAT", "REACTOR_BENCH_INJECT_NS", "REACTOR_BENCH_INJECT_BYTES", "REACTOR_BENCH_PREFIX", "REACTOR_BENCH_SCENARIOS", "REACTOR_BENCH_LOOK_LEGS" })
            if (Intent?.GetStringExtra(name) is { Length: > 0 } value)
                System.Environment.SetEnvironmentVariable(name, value);
        base.OnCreate(savedInstanceState);
    }
}
