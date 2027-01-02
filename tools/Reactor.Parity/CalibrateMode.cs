using System.Reflection;
using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>`calibrate` (spec 909 §4): every flow of the original, N fresh sessions, then every pair of each checkpoint's
/// captures at every tolerance; thresholds derived by §4.2–§4.4 and written with the noise table. `--captures <dir>`
/// recomputes from an earlier run's captures without a device.</summary>
public static class CalibrateMode
{
    public static int Run(Args a)
    {
        var platform = Sessions.ParsePlatform(a.Get("platform"));
        Sessions.HarnessLaunch = a.Optional("harness-launch") is not null;
        Foreign.DeviceUdid = a.Optional("udid");
        var outRoot = Directory.CreateDirectory(a.Get("out")).FullName;
        var capturesRoot = a.Optional("captures") ?? Path.Combine(outRoot, "captures");
        // V-14: a calibration counts only when every flow finished in every session; a flow that failed is listed and
        // fails the calibration (5-1: WeatherTwentyOne's favorites failed 10/10 and calibration still exited 0).
        var errors = new List<string>();
        var clockRetries = new List<string>();
        var themeReadings = new List<ThemeReading>();
        var sentinelMisses = new List<SentinelMiss>();
        var sessionCount = 0;
        IReadOnlyList<string> sentinels = [];
        void Fail(string e) { errors.Add(e); Console.Error.WriteLine(e); }
        if (a.Optional("captures") is null)
        {
            var n = int.Parse(a.Get("n", "10"));
            sessionCount = n;
            var bundle = LaunchConfig.Bundle(a.Optional("bundle"), FlowDiscovery.IsParityFixture(Assembly.LoadFrom(Path.GetFullPath(a.Get("flows")))), platform);
            var target = new Sessions.Target(new Uri(a.Get("server", "http://127.0.0.1:4723")), a.Get("original"), bundle, a.Optional("udid"), a.Optional("wdaurl"),
                a.Optional("wdaport") is { } p ? int.Parse(p) : null, int.Parse(a.Get("systemport", "8221")));
            IReadOnlyDictionary<string, string> baseEnv = a.Optional("original-variant") is { } ov ? new Dictionary<string, string> { ["PARITY_VARIANT"] = ov } : new Dictionary<string, string>();
            // the same clock fixture as `run` (V-12), per launch: calibration measures the captures the runs will compare
            var clock = new DeviceClock.PerLaunch(platform, a.Optional("clock-hour"), a.Optional("udid"));
            var manifest = RunMode.LoadManifest(a.Get("manifest"));
            var matrix = a.Optional("observability") is { } o ? ObservabilityMatrix.Load(File.ReadAllText(o)) : ObservabilityMatrix.Empty;
            var idiom = Enum.Parse<Idiom>(a.Get("idiom", platform is PlatformKind.Windows or PlatformKind.MacCatalyst ? "Desktop" : "Phone"), ignoreCase: true);
            var flowsAssembly = Assembly.LoadFrom(Path.GetFullPath(a.Get("flows")));
            var flows = FlowDiscovery.Discover(flowsAssembly);
            sentinels = FlowDiscovery.ThemeSentinels(flowsAssembly);
            StatusBar.Normalize(platform, a.Optional("udid"));
            for (int i = 1; i <= n; i++)
                foreach (var (name, build) in FlowDiscovery.Select(flows, null, platform.ToString()))
                for (var attempt = 0; ; attempt++)
                {
                    OpenQA.Selenium.Appium.AppiumDriver d;
                    // PR1 (J4): light before every launch, verified
                    try { DeviceTheme.EnsureLaunchTheme(platform, a.Optional("udid")); }
                    catch (ThemeException ex) { Fail($"{name} #{i}: theme: {ex.Message}"); break; }
                    IReadOnlyDictionary<string, string> env;
                    try { env = clock.Before(baseEnv); }
                    catch (ClockException ex) { Fail($"{name} #{i}: {ex.Message}"); break; }
                    try { d = Sessions.Create(platform, target, env, maximize: true); }
                    catch (Exception ex) { Fail($"{name} #{i}: session: {ex.Message.Split('\n')[0]}"); break; }
                    var runner = new FlowRunner(d, platform, manifest, matrix, bundle, Path.Combine(capturesRoot, name, $"{i:00}"))
                    {
                        LaunchEnv = env, ThemeSentinelIds = sentinels, CheckClock = clock.Check, FixtureFlows = FlowDiscovery.IsParityFixture(flowsAssembly),
                        PrepareLaunch = () => clock.Before(baseEnv),
                        NewSession = old => Sessions.Recreate(old, platform, target, clock.Before(baseEnv)),
                    };
                    try
                    {
                        d.Manage().Timeouts().ImplicitWait = TimeSpan.Zero;
                        var r = runner.Run(name, build(new FlowBuilder(idiom)));
                        if (FlowEvaluation.MayRetryCalibrationClock(r.Outcome, attempt))
                        {
                            // the session's captures are discarded with it; the next attempt recomputes the zone
                            Console.Error.WriteLine($"{name} #{i}: retried after the clock left its bucket: {r.Outcome.Error}");
                            clockRetries.Add($"{name} #{i}: {r.Outcome.Error}");
                            try { Directory.Delete(Path.Combine(capturesRoot, name, $"{i:00}"), recursive: true); } catch (DirectoryNotFoundException) { }
                            continue;
                        }
                        foreach (var e in FlowEvaluation.CalibrationErrors(name, i, r.Outcome)) Fail(e);
                        themeReadings.AddRange(r.ThemeReadings);
                        sentinelMisses.AddRange(r.SentinelMisses);
                    }
                    finally { Sessions.Close(runner.Driver); }
                    break;
                }
            try { clock.Restore(); }
            catch (ClockException ex) { Fail($"teardown: {ex.Message}"); }
            foreach (var note in clock.Notes) Console.WriteLine(note);
            try { DeviceTheme.EnsureLaunchTheme(platform, a.Optional("udid")); }
            catch (ThemeException ex) { Fail($"teardown: theme: {ex.Message}"); }
        }

        var byCheckpoint = Captures(capturesRoot, "");
        // K1: the capture profile these captures belong to (the same fields `run` computes), so the thresholds are
        // looked up by exactly the runs they were measured for
        CaptureProfile? profile = null;
        if (byCheckpoint.Values.FirstOrDefault()?.FirstOrDefault() is { } first)
        {
            var (hard, soft) = DeviceFingerprint.Collect(platform, a.Optional("udid"), a.Get("maui-version", "unknown"));
            profile = ProfileBuilder.Build(hard, soft, first.Width, first.Height, ThemeControl.Controlled(platform) ? "light" : "system",
                a.Optional("original") is { } o ? GateChecks.ConfigurationOf(o) : "unknown");
        }
        var table = NoiseTable.Build(byCheckpoint);
        var result = Calibration.Derive(table);
        var noise = table[0].ToDictionary(kv => kv.Key, kv => Calibration.MaxOf(kv.Key, kv.Value));
        File.WriteAllText(Path.Combine(outRoot, "calibration.json"), JsonSerializer.Serialize(new
        {
            platform = platform.ToString(),
            app = a.Get("app-name", "fixture"),
            profile = profile?.HardHash,
            hard = profile?.Hard,
            soft = profile?.Soft,
            calibrationRun = Environment.GetEnvironmentVariable("GITHUB_RUN_ID") ?? "local",
            captures = byCheckpoint.ToDictionary(kv => kv.Key, kv => kv.Value.Count),
            thresholds = result.Thresholds,
            unstable = result.Unstable,
            failure = result.Failure,
            flowErrors = errors,
            clockRetries,
            themeSentinels = sentinels,
            themeReadings,
            sentinelMisses,
            sessions = sessionCount,
            noiseAtTol0 = noise,
        }, ReportWriter.Json));
        Console.WriteLine(result.Failure is null ? $"thresholds {result.Thresholds}; unstable: {string.Join(", ", result.Unstable)}" : $"calibration failed: {result.Failure}");
        if (errors.Count > 0) Console.WriteLine($"calibration incomplete: {errors.Count} flow error(s)");
        return result.Failure is null && result.Unstable.Count == 0 && errors.Count == 0 ? 0 : 1;
    }

    /// <summary>captures/&lt;flow&gt;/&lt;NN&gt;/&lt;checkpoint&gt;.png → checkpoint "&lt;prefix&gt;&lt;flow&gt;/&lt;checkpoint&gt;". The settle
    /// diagnostics' frames (<c>.unsettled-a/-b.png</c>) are not captures; a run that captured nothing has none.</summary>
    internal static Dictionary<string, IReadOnlyList<RgbaImage>> Captures(string capturesRoot, string prefix) =>
        (Directory.Exists(capturesRoot) ? Directory.EnumerateFiles(capturesRoot, "*.png", SearchOption.AllDirectories) : [])
            .Where(f => !f.EndsWith(".diff.png", StringComparison.Ordinal) && !f.EndsWith(".raw.png", StringComparison.Ordinal)
                && !f.EndsWith(".unsettled-a.png", StringComparison.Ordinal) && !f.EndsWith(".unsettled-b.png", StringComparison.Ordinal))
            .GroupBy(f => $"{prefix}{Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(f)))}/{Path.GetFileNameWithoutExtension(f)}")
            .ToDictionary(g => g.Key, g => (IReadOnlyList<RgbaImage>)g.Order(StringComparer.Ordinal).Select(RgbaImage.Load).ToList());
}
