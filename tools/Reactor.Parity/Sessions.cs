using OpenQA.Selenium;
using OpenQA.Selenium.Appium;
using OpenQA.Selenium.Appium.Android;
using OpenQA.Selenium.Appium.iOS;
using OpenQA.Selenium.Appium.Mac;
using OpenQA.Selenium.Appium.Windows;

namespace Microsoft.UI.Reactor.Parity;

public enum Platform { Ios, Android, Mac, Windows }

/// <summary>One factory per platform (spec 909 PH3, §8). The capabilities measured in the characterization (§2): long
/// session-creation timeouts for WDA builds (K5), the variant handed to the app at launch, WinCore on Windows.</summary>
public static class Sessions
{
    public static Platform ParsePlatform(string s) => s.ToLowerInvariant() switch
    {
        "ios" => Platform.Ios,
        "android" => Platform.Android,
        "mac" or "maccatalyst" => Platform.Mac,
        "windows" => Platform.Windows,
        _ => throw new ArgumentException($"Unknown platform '{s}'."),
    };

    public sealed record Target(Uri Server, string App, string BundleId, string? Udid, string? WdaUrl, int? WdaPort, int SystemPort);

    public static AppiumDriver Create(Platform platform, Target t, IReadOnlyDictionary<string, string> env)
    {
        var o = new AppiumOptions();
        o.AddAdditionalAppiumOption("newCommandTimeout", 900);
        switch (platform)
        {
            case Platform.Ios:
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
            case Platform.Android:
                o.PlatformName = "Android"; o.AutomationName = "UiAutomator2"; o.App = t.App;
                if (t.Udid is { } serial) o.AddAdditionalAppiumOption("udid", serial);
                o.AddAdditionalAppiumOption("appPackage", t.BundleId);
                o.AddAdditionalAppiumOption("systemPort", t.SystemPort);
                o.AddAdditionalAppiumOption("uiautomator2ServerInstallTimeout", 120000);
                if (env.TryGetValue("PARITY_VARIANT", out var v)) o.AddAdditionalAppiumOption("optionalIntentArguments", $"--es variant {v}");
                return new AndroidDriver(t.Server, o, TimeSpan.FromMinutes(6));
            case Platform.Mac:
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
                return new WincoreDriver(t.Server, o, TimeSpan.FromMinutes(4));
        }
    }

    /// <summary>The driver's exact AutomationId strategy (§8): the resource id on Android, accessibility id elsewhere.</summary>
    public static By ById(Platform platform, string id) => platform == Platform.Android ? By.Id(id) : MobileBy.AccessibilityId(id);

    /// <summary>The per-element attributes a premise run reads for every manifest id (spec 909 §2.7's src, read and read?
    /// cells; V-2 decides which are observed).</summary>
    public static string[] CandidateAttributes(Platform platform) => platform switch
    {
        Platform.Ios => ["name", "label", "value", "enabled", "visible", "selected", "hasFocus", "accessible", "traits", "placeholderValue", "type"],
        Platform.Android => ["text", "content-desc", "checked", "selected", "enabled", "focused", "hint", "showing-hint", "heading", "displayed", "checkable", "class"],
        Platform.Mac => ["identifier", "label", "title", "value", "enabled", "selected", "hasKeyboardFocus", "help", "placeholderValue", "elementType"],
        _ => ["Name", "Value", "Value.Value", "LegacyValue", "IsEnabled", "HasKeyboardFocus", "HelpText", "HeadingLevel", "SelectionItem.IsSelected", "IsOffscreen", "ControlType", "LocalizedControlType", "ItemStatus", "Toggle.ToggleState", "ToggleState", "RangeValue.Value"],
    };
}
