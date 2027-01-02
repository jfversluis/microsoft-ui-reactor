using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Android;
using OpenQA.Selenium.Appium.iOS;
using OpenQA.Selenium.Appium.Mac;
using OpenQA.Selenium.Appium.Windows;

namespace Microsoft.UI.Reactor.Parity;


/// <summary>One factory per platform (spec 909 PH3, §8). The capabilities measured in the characterization (§2): long
/// session-creation timeouts for WDA builds (K5), the variant handed to the app at launch, WinCore on Windows.</summary>
public static class Sessions
{
    public static PlatformKind ParsePlatform(string s) => s.ToLowerInvariant() switch
    {
        "ios" => PlatformKind.Ios,
        "android" => PlatformKind.Android,
        "mac" or "maccatalyst" => PlatformKind.MacCatalyst,
        "windows" => PlatformKind.Windows,
        _ => throw new ArgumentException($"Unknown platform '{s}'."),
    };

    public sealed record Target(Uri Server, string App, string BundleId, string? Udid, string? WdaUrl, int? WdaPort, int SystemPort);

    /// <summary>Windows: launch the app from the harness and attach by window handle (PR4), instead of WinCore's launch.</summary>
    public static bool HarnessLaunch { get; set; }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AppiumDriver, System.Diagnostics.Process> Launched = new();

    public static int? LaunchedPid(AppiumDriver d) => Launched.TryGetValue(d, out var proc) ? proc.Id : null;

    /// <summary>The Windows app's process: the one the harness launched, else the owner of the session's window (WinCore's
    /// own launch; rev 3.1 — without it the foreign-window detector saw the app itself as foreign).</summary>
    public static int? AppPid(AppiumDriver d)
    {
        if (LaunchedPid(d) is { } pid) return pid;
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            var h = d.CurrentWindowHandle;
            var hwnd = new IntPtr(h.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? long.Parse(h[2..], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture)
                : long.Parse(h, System.Globalization.CultureInfo.InvariantCulture));
            return Foreign.ProcessOf(hwnd);
        }
        catch (Exception) { return null; }
    }

    /// <summary>Ends a session and, for a harness-launched Windows app, the app with it.</summary>
    public static void Close(AppiumDriver? d)
    {
        if (d is null) return;
        // iOS: end on the home screen, or the next app launched shows a "◀ <previous app>" breadcrumb in the status bar
        // (Calculator after ParityFixture, run 49194431096: 5,329 px).
        if (d is OpenQA.Selenium.Appium.iOS.IOSDriver) { try { d.ExecuteScript("mobile: pressButton", new Dictionary<string, object> { ["name"] = "home" }); } catch { } }
        try { d.Quit(); } catch { }
        if (Launched.TryGetValue(d, out var proc)) { try { proc.Kill(entireProcessTree: true); proc.WaitForExit(10000); } catch { } }
    }

    /// <summary>The Android intent extras for a launch configuration (the fixture's variant and mutant).</summary>
    public static IEnumerable<(string Key, string Value)> AndroidExtras(IReadOnlyDictionary<string, string> env) =>
        new[] { ("PARITY_VARIANT", "variant"), ("PARITY_MUTANT", "mutant") }.Where(k => env.ContainsKey(k.Item1)).Select(k => (k.Item2, env[k.Item1]));

    /// <summary>PF3 (rev 3.5): SetTheme's relaunch, with the session's launch configuration. A bare activate would start
    /// the app without its variant and mutant (run 53220181446: the direct and Controls legs' dark checkpoints showed the
    /// XAML variant, which the stale known-missing fx_tabs gave away).</summary>
    public static void Relaunch(AppiumDriver d, PlatformKind p, string appId, IReadOnlyDictionary<string, string> env)
    {
        if (p == PlatformKind.Android)
        {
            var activity = ((OpenQA.Selenium.Appium.Android.AndroidDriver)d).CurrentActivity;
            d.ExecuteScript("mobile: terminateApp", new Dictionary<string, object> { ["appId"] = appId });
            d.ExecuteScript("mobile: startActivity", new Dictionary<string, object>
            {
                ["intent"] = activity.Contains('/') ? activity : $"{appId}/{(activity.StartsWith('.') ? appId + activity : activity)}",
                ["extras"] = AndroidExtras(env).Select(e => new object[] { "s", e.Key, e.Value }).ToArray(),
                ["wait"] = true,
            });
        }
        else if (p == PlatformKind.MacCatalyst)
        {
            // rev 3.5: Mac2's own terminate/launch; the new process reads AppleInterfaceStyle, and its window is normalized again
            d.ExecuteScript("macos: terminateApp", new Dictionary<string, object> { ["bundleId"] = appId });
            d.ExecuteScript("macos: launchApp", new Dictionary<string, object> { ["bundleId"] = appId, ["environment"] = env.ToDictionary(k => k.Key, k => (object)k.Value) });
            Thread.Sleep(1000);
            NormalizeMacWindow(appId);
        }
        else if (p == PlatformKind.Ios)
        {
            d.ExecuteScript("mobile: terminateApp", new Dictionary<string, object> { ["bundleId"] = appId });
            d.ExecuteScript("mobile: launchApp", new Dictionary<string, object> { ["bundleId"] = appId, ["environment"] = env.ToDictionary(k => k.Key, k => (object)k.Value) });
        }
        else throw new InvalidOperationException("a Windows relaunch needs a new session (FlowRunner.NewSession)");
    }

    /// <summary>PX1 on Mac Catalyst: the window's frame varied between sessions (run 53224664399: one session's window
    /// captured 1024 × 674, every other 1024 × 677), so both apps' windows get the same position and size at launch. Rev 3.6:
    /// 677 didn't hold — a window that launched at 674 could only be set to 676 (run 53247985791) — so the frame fits the
    /// runner's visible area (menu bar and Dock) with room to spare, and is verified after it's set.
    /// Rev 3.11 (the seam experiment): Catalyst draws the iPad idiom at 77 %, and on the hosted runner's 1× display
    /// single-pixel rows at content y 7, 238, 392, 469 (9.1 pt + k × 100 pt at 77 %) flipped between two states across
    /// sessions (run 53322688861). The window is sized so the scaled dimensions are integral: 1001 = 13 × 77 wide and a
    /// 616 = 8 × 77 content area under the 31-pt title bar (1300 × 800 iPad points).</summary>
    public const int MacWindowWidth = 1001, MacWindowHeight = 647;

    static void NormalizeMacWindow(string bundleId)
    {
        var script = new[]
        {
            "tell application \"System Events\"",
            $"  set p to first application process whose bundle identifier is \"{bundleId}\"",
            "  set w to window 1 of p",
            "  set {bw, bh} to size of w",
            "  set position of w to {0, 25}",
            $"  set size of w to {{{MacWindowWidth}, {MacWindowHeight}}}",
            "  set {aw, ah} to size of w",
            "  set {ax, ay} to position of w",
            "  return (bw as text) & \"x\" & (bh as text) & \" -> \" & (aw as text) & \"x\" & (ah as text) & \" at \" & (ax as text) & \",\" & (ay as text)",
            "end tell",
        };
        // the app's process or window can take a moment to appear after the session starts (run 53269337460: Calculator's
        // operators session read "Can't get window 1"), and a set can answer empty (run 53282773000), so it is asked again
        // for up to 10 s until the frame is the target
        var result = "";
        for (var i = 0; i < 10; i++)
        {
            if (i > 0) Thread.Sleep(1000);
            result = Foreign.Run("osascript", script.SelectMany(l => new[] { "-e", l })).Trim();
            if (result.Contains($"-> {MacWindowWidth}x{MacWindowHeight} ", StringComparison.Ordinal)) break;
        }
        Console.Error.WriteLine($"PX1 (Mac window): {result}");
        // the frame must be exactly the target, else every capture of the session has another size (fail, not compare)
        if (!result.Contains($"-> {MacWindowWidth}x{MacWindowHeight} ", StringComparison.Ordinal))
            throw new InvalidOperationException($"PX1: the Mac window couldn't be set to {MacWindowWidth}x{MacWindowHeight}: {result}");
        Thread.Sleep(500);
    }

    /// <summary>Rev 3.5: a new session for the same target and configuration, the old one closed first, without PR1's
    /// reset — a relaunch in the middle of a flow keeps the app's data.</summary>
    public static AppiumDriver Recreate(AppiumDriver old, PlatformKind platform, Target t, IReadOnlyDictionary<string, string> env)
    {
        Close(old);
        var reset = ResetBeforeLaunch;
        ResetBeforeLaunch = false;
        try { return Create(platform, t, env, maximize: true); }
        finally { ResetBeforeLaunch = reset; }
    }

    /// <summary>PR1's reset before every launch (on by default; premises runs that measure a launch itself may turn it off).</summary>
    public static bool ResetBeforeLaunch { get; set; } = true;

    /// <summary>What the last reset did, for the report.</summary>
    public static string LastReset { get; private set; } = "";

    public static AppiumDriver Create(PlatformKind platform, Target t, IReadOnlyDictionary<string, string> env, bool maximize = false)
    {
        // V-13: every session's start time in the log (the first one per job is the budgeted one)
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var d = CreateCore(platform, t, env, maximize);
        Console.Error.WriteLine($"V-13: {platform} session started in {sw.Elapsed.TotalSeconds:0.0} s");
        return d;
    }

    static AppiumDriver CreateCore(PlatformKind platform, Target t, IReadOnlyDictionary<string, string> env, bool maximize)
    {
        // A missing value after --app parses as "true"; never hand a driver a path that isn't there.
        if (t.App is { } app && !File.Exists(app) && !Directory.Exists(app))
            throw new FileNotFoundException($"--app '{app}' does not exist");
        // PR1: the app-scoped reset before every launch (V-11 proves it through the fixture's contamination flow)
        if (ResetBeforeLaunch) LastReset = Resets.Before(platform, t.BundleId, t.Udid, t.App);
        var o = new AppiumOptions();
        o.AddAdditionalAppiumOption("newCommandTimeout", 900);
        switch (platform)
        {
            case PlatformKind.Ios:
                o.PlatformName = "iOS"; o.AutomationName = "XCUITest"; o.App = t.App;
                if (t.Udid is { } udid) o.AddAdditionalAppiumOption("udid", udid);
                if (t.WdaUrl is { } url) o.AddAdditionalAppiumOption("webDriverAgentUrl", url);
                else o.AddAdditionalAppiumOption("wdaLocalPort", t.WdaPort ?? 8120);
                o.AddAdditionalAppiumOption("wdaLaunchTimeout", 900000);
                // V-13: a WDA built before the sessions (CI's Appium step) is used as is
                if (Environment.GetEnvironmentVariable("PARITY_WDA_DERIVED") is { Length: > 0 } derived && t.WdaUrl is null)
                {
                    o.AddAdditionalAppiumOption("usePrebuiltWDA", true);
                    o.AddAdditionalAppiumOption("derivedDataPath", derived);
                }
                o.AddAdditionalAppiumOption("wdaConnectionTimeout", 900000);
                // XCUITest waits for the app to go idle before every source and screenshot (10 s by default); an app that
                // animates continuously never does (run 53282773000: WeatherTwentyOne's home page, 46–92 s per source, so
                // PF5's 10-s settle could never see two reads). The harness's own settle decides stability.
                o.AddAdditionalAppiumOption("waitForIdleTimeout", 0);
                o.AddAdditionalAppiumOption("noReset", true);
                o.AddAdditionalAppiumOption("forceAppLaunch", true);
                // PA4: the original and the port share a bundle id and version, so without this the driver skips the
                // install and the "port" is whichever app is already there (Android's NC-text "survived" that way).
                o.AddAdditionalAppiumOption("enforceAppInstall", true);
                o.AddAdditionalAppiumOption("processArguments", new Dictionary<string, object> { ["env"] = env.ToDictionary(k => k.Key, k => (object)k.Value) });
                return new IOSDriver(t.Server, o, TimeSpan.FromMinutes(15));
            case PlatformKind.Android:
                o.PlatformName = "Android"; o.AutomationName = "UiAutomator2"; o.App = t.App;
                if (t.Udid is { } serial) o.AddAdditionalAppiumOption("udid", serial);
                o.AddAdditionalAppiumOption("appPackage", t.BundleId);
                o.AddAdditionalAppiumOption("enforceAppInstall", true); // PA4, as on iOS
                o.AddAdditionalAppiumOption("systemPort", t.SystemPort);
                o.AddAdditionalAppiumOption("uiautomator2ServerInstallTimeout", 120000);
                var extras = string.Join(" ", AndroidExtras(env).Select(e => $"--es {e.Key} {e.Value}"));
                if (extras.Length > 0) o.AddAdditionalAppiumOption("optionalIntentArguments", extras);
                return new AndroidDriver(t.Server, o, TimeSpan.FromMinutes(6));
            case PlatformKind.MacCatalyst:
                o.PlatformName = "Mac"; o.AutomationName = "Mac2";
                o.AddAdditionalAppiumOption("bundleId", t.BundleId);
                o.AddAdditionalAppiumOption("appPath", t.App);
                o.AddAdditionalAppiumOption("systemPort", t.SystemPort);
                o.AddAdditionalAppiumOption("serverStartupTimeout", 900000);
                o.AddAdditionalAppiumOption("environment", env.ToDictionary(k => k.Key, k => (object)k.Value));
                var mac = new MacDriver(t.Server, o, TimeSpan.FromMinutes(15));
                NormalizeMacWindow(t.BundleId);
                return mac;
            default:
                o.PlatformName = "Windows"; o.AutomationName = "Wincore";
                var arguments = string.Join(" ", new[] { ("PARITY_VARIANT", "--variant"), ("PARITY_MUTANT", "--mutant") }
                    .Where(k => env.ContainsKey(k.Item1)).Select(k => $"{k.Item2} {env[k.Item1]}"));
                if (HarnessLaunch)
                {
                    // PR4: the harness launches the app and attaches to its top-level window; WinCore's own launch can't
                    // find an untitled window (Calculator's, characterization run 49142662683).
                    // V-9: WinUI draws the initial focus element's focus rectangle only when the desktop's last input
                    // was the keyboard, which varied between sessions (W21's Home flyout item: 298 vs 546 light pixels,
                    // runs 53179472509, 53189383136). A mouse nudge before every launch makes it never drawn.
                    WindowsInput.Normalize();
                    // PR1: no instance of the app may outlive its session (a crashed one can linger); one that did is ended
                    foreach (var stale in System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(t.App)))
                        try { stale.Kill(entireProcessTree: true); stale.WaitForExit(10000); Console.Error.WriteLine($"PR1: ended a lingering {stale.ProcessName} ({stale.Id})"); } catch { }
                    var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(t.App, arguments) { UseShellExecute = false })!;
                    var hwnd = IntPtr.Zero;
                    for (var until = DateTime.UtcNow.AddSeconds(60); hwnd == IntPtr.Zero && DateTime.UtcNow < until; Thread.Sleep(500))
                    {
                        proc.Refresh();
                        hwnd = proc.MainWindowHandle;
                    }
                    if (hwnd == IntPtr.Zero)
                    {
                        // what the process did, and any crash dialog on the desktop (run 53212550512: NC-noop-action's
                        // launch after NC-nav-modal's closed window found none), so the report says which it was
                        var state = proc.HasExited ? $"exited with 0x{proc.ExitCode:X8}" : "running without a main window";
                        var wer = System.Diagnostics.Process.GetProcessesByName("WerFault").Length;
                        var others = System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(t.App)).Count(x => x.Id != proc.Id);
                        try { proc.Kill(entireProcessTree: true); } catch { }
                        var crashFile = Path.Combine(Path.GetTempPath(), "parity-fixture-crash.txt");
                        var log = File.Exists(crashFile) ? File.ReadAllText(crashFile).Replace('\n', ' ').Replace('\r', ' ') : "";
                        var crash = log.Length > 0 ? " crash log: " + log[^Math.Min(1500, log.Length)..] : "";
                        throw new InvalidOperationException($"{t.App}: no top-level window within 60 s ({state}; WerFault processes: {wer}; other instances: {others}){crash}");
                    }
                    Thread.Sleep(1500);
                    o.AddAdditionalAppiumOption("appTopLevelWindow", hwnd.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture)); // the driver parses it with JS Number(): decimal, never bare hex
                    var attached = new WincoreDriver(t.Server, o, TimeSpan.FromMinutes(4));
                    Launched.AddOrUpdate(attached, proc);
                    if (maximize) { try { attached.Manage().Window.Maximize(); } catch (WebDriverException) { } }
                    return attached;
                }
                o.App = t.App;
                o.AddAdditionalAppiumOption("ms:waitForAppLaunch", 60);
                if (arguments.Length > 0) o.AddAdditionalAppiumOption("appArguments", arguments);
                var w = new WincoreDriver(t.Server, o, TimeSpan.FromMinutes(4));
                // PX1 (S7): maximized, so both apps' client areas have the screen's size.
                if (maximize) { try { w.Manage().Window.Maximize(); } catch (WebDriverException) { } }
                return w;
        }
    }

    /// <summary>PK2/H3: is the app under test still running (before any retry)? null when the driver can't say.</summary>
    public static bool? AppAlive(AppiumDriver d, PlatformKind p, string appId)
    {
        try
        {
            if (p == PlatformKind.Windows)
                return LaunchedPid(d) is { } pid ? !System.Diagnostics.Process.GetProcessById(pid).HasExited : null;
            var (script, key) = p switch
            {
                PlatformKind.MacCatalyst => ("macos: queryAppState", "bundleId"),
                PlatformKind.Android => ("mobile: queryAppState", "appId"),
                _ => ("mobile: queryAppState", "bundleId"),
            };
            var state = Convert.ToInt32(d.ExecuteScript(script, new Dictionary<string, object> { [key] = appId }), System.Globalization.CultureInfo.InvariantCulture);
            return state >= 3; // 3 running in the background, 4 in the foreground
        }
        catch (Exception) { return null; }
    }

    /// <summary>The driver's exact AutomationId strategy (§8): the resource id on Android, accessibility id elsewhere.</summary>
    public static By ById(PlatformKind platform, string id) => platform == PlatformKind.Android ? By.Id(id) : MobileBy.AccessibilityId(id);

    /// <summary>The per-element attributes a premise run reads for every manifest id (spec 909 §2.7's src, read and read?
    /// cells; V-2 decides which are observed).</summary>
    public static string[] CandidateAttributes(PlatformKind platform) => platform switch
    {
        PlatformKind.Ios => ["name", "label", "value", "enabled", "visible", "selected", "hasFocus", "accessible", "traits", "placeholderValue", "type"],
        PlatformKind.Android => ["text", "content-desc", "checked", "selected", "enabled", "focused", "hint", "showing-hint", "heading", "displayed", "checkable", "class"],
        PlatformKind.MacCatalyst => ["identifier", "label", "title", "value", "enabled", "selected", "hasKeyboardFocus", "help", "placeholderValue", "elementType"],
        _ => ["Name", "Value", "Value.Value", "LegacyValue", "IsEnabled", "HasKeyboardFocus", "HelpText", "HeadingLevel", "SelectionItem.IsSelected", "IsOffscreen", "ControlType", "LocalizedControlType", "ItemStatus", "Toggle.ToggleState", "ToggleState", "RangeValue.Value"],
    };

    /// <summary>`--reads minimal`: only the supplementary reads the first V-2 run showed a platform needs (fields that flip
    /// in a read but are absent from the source). iOS and Android carry every observed field in the source, and so does Mac
    /// Catalyst (first V-2 pass, run 49173843430); Windows needs the W3C selected state, the slider's legacy value, the
    /// heading level and the radio's selection.</summary>
    public static (string[] Attributes, bool W3cSelected) MinimalReads(PlatformKind platform) => platform switch
    {
        PlatformKind.Ios or PlatformKind.Android or PlatformKind.MacCatalyst => ([], false),
        _ => (["LegacyValue", "HeadingLevel", "SelectionItem.IsSelected"], true),
    };

    /// <summary>PX4.1 on Mac Catalyst (rev 2.5): a tap doesn't end editing there, so EndFocus is a key press through Mac2.
    /// Escape is U+001B, Tab U+0009 (XCUIKeyboardKeyEscape / XCUIKeyboardKeyTab).</summary>
    public static void MacKey(AppiumDriver d, string key) =>
        d.ExecuteScript("macos: keys", new Dictionary<string, object> { ["keys"] = new object[] { key } });

    public const string MacEscape = "\u001b", MacTab = "\t";
}
