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

    public static AppiumDriver Create(PlatformKind platform, Target t, IReadOnlyDictionary<string, string> env, bool maximize = false)
    {
        // A missing value after --app parses as "true"; never hand a driver a path that isn't there.
        if (t.App is { } app && !File.Exists(app) && !Directory.Exists(app))
            throw new FileNotFoundException($"--app '{app}' does not exist");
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
                o.AddAdditionalAppiumOption("wdaConnectionTimeout", 900000);
                o.AddAdditionalAppiumOption("noReset", true);
                o.AddAdditionalAppiumOption("forceAppLaunch", true);
                o.AddAdditionalAppiumOption("processArguments", new Dictionary<string, object> { ["env"] = env.ToDictionary(k => k.Key, k => (object)k.Value) });
                return new IOSDriver(t.Server, o, TimeSpan.FromMinutes(15));
            case PlatformKind.Android:
                o.PlatformName = "Android"; o.AutomationName = "UiAutomator2"; o.App = t.App;
                if (t.Udid is { } serial) o.AddAdditionalAppiumOption("udid", serial);
                o.AddAdditionalAppiumOption("appPackage", t.BundleId);
                o.AddAdditionalAppiumOption("systemPort", t.SystemPort);
                o.AddAdditionalAppiumOption("uiautomator2ServerInstallTimeout", 120000);
                if (env.TryGetValue("PARITY_VARIANT", out var v)) o.AddAdditionalAppiumOption("optionalIntentArguments", $"--es variant {v}");
                return new AndroidDriver(t.Server, o, TimeSpan.FromMinutes(6));
            case PlatformKind.MacCatalyst:
                o.PlatformName = "Mac"; o.AutomationName = "Mac2";
                o.AddAdditionalAppiumOption("bundleId", t.BundleId);
                o.AddAdditionalAppiumOption("appPath", t.App);
                o.AddAdditionalAppiumOption("systemPort", t.SystemPort);
                o.AddAdditionalAppiumOption("serverStartupTimeout", 900000);
                o.AddAdditionalAppiumOption("environment", env.ToDictionary(k => k.Key, k => (object)k.Value));
                return new MacDriver(t.Server, o, TimeSpan.FromMinutes(15));
            default:
                o.PlatformName = "Windows"; o.AutomationName = "Wincore"; o.App = t.App;
                o.AddAdditionalAppiumOption("ms:waitForAppLaunch", 60);
                if (env.TryGetValue("PARITY_VARIANT", out var wv)) o.AddAdditionalAppiumOption("appArguments", $"--variant {wv}");
                var w = new WincoreDriver(t.Server, o, TimeSpan.FromMinutes(4));
                // PX1 (S7): maximized, so both apps' client areas have the screen's size.
                if (maximize) { try { w.Manage().Window.Maximize(); } catch (WebDriverException) { } }
                return w;
        }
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
