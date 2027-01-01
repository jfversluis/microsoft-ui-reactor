using System.Globalization;
using System.Runtime.InteropServices;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>PR3/PX7 (rev 3.3, K1): the device fingerprint's fields, collected the same way by `run` and `calibrate`, so a
/// run finds the thresholds calibrated for its own profile. Fields a platform can't report are named as such, never
/// guessed; stable across hosted runs (no host names, no timestamps).</summary>
public static class DeviceFingerprint
{
    public static (Dictionary<string, string> Hard, Dictionary<string, string> Soft) Collect(PlatformKind p, string? udid, string mauiVersion)
    {
        var hard = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["maui-version"] = mauiVersion,
            ["structural-masks"] = "v1:none",
        };
        string Adb(params string[] args) => Foreign.RunWithExit("adb", [.. udid is null ? Array.Empty<string>() : ["-s", udid], .. args]).Output.Trim();
        string Sh(string file, params string[] args) => Foreign.RunWithExit(file, args).Output.Trim();
        switch (p)
        {
            case PlatformKind.Android:
                hard["device"] = $"{Adb("shell", "getprop", "ro.product.model")} / {Adb("shell", "getprop", "ro.product.device")}";
                hard["os-runtime"] = Adb("shell", "getprop", "ro.build.fingerprint");
                hard["scale"] = Adb("shell", "wm", "density");
                hard["locale"] = Adb("shell", "getprop", "persist.sys.locale") is { Length: > 0 } l ? l : Adb("shell", "getprop", "ro.product.locale");
                hard["font-scale"] = Adb("shell", "settings", "get", "system", "font_scale");
                break;
            case PlatformKind.Ios:
            {
                var list = Sh("xcrun", "simctl", "list", "devices", "-j");
                hard["device"] = IosDevice(list, udid, out var runtime);
                hard["os-runtime"] = runtime;
                hard["scale"] = "simulator";
                hard["locale"] = udid is null ? "unknown" : Sh("xcrun", "simctl", "spawn", udid, "defaults", "read", "-g", "AppleLocale") is var loc && loc.Contains("does not exist", StringComparison.Ordinal) ? "default" : loc;
                hard["font-scale"] = "default";
                break;
            }
            case PlatformKind.MacCatalyst:
                hard["device"] = Sh("sysctl", "-n", "hw.model");
                hard["os-runtime"] = $"{Sh("sw_vers", "-productVersion")} ({Sh("sw_vers", "-buildVersion")})";
                hard["scale"] = "default";
                hard["locale"] = Sh("defaults", "read", "-g", "AppleLocale") is var ml && ml.Contains("does not exist", StringComparison.Ordinal) ? "default" : ml;
                hard["font-scale"] = "default";
                break;
            default:
                hard["device"] = Environment.GetEnvironmentVariable("ImageOS") ?? "windows";
                hard["os-runtime"] = Environment.OSVersion.VersionString;
                hard["scale"] = "100%";
                hard["locale"] = CultureInfo.CurrentUICulture.Name;
                hard["font-scale"] = "default";
                break;
        }
        var soft = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["runner-image"] = Environment.GetEnvironmentVariable("ImageVersion") ?? "local",
            ["sdk"] = RuntimeInformation.FrameworkDescription,
            ["workload-set"] = Environment.GetEnvironmentVariable("PARITY_WORKLOAD") ?? "unknown",
            ["appium"] = Environment.GetEnvironmentVariable("PARITY_APPIUM") ?? "unknown",
            ["drivers"] = Environment.GetEnvironmentVariable("PARITY_DRIVERS") ?? "unknown",
            ["client"] = typeof(OpenQA.Selenium.Appium.AppiumDriver).Assembly.GetName().Version?.ToString() ?? "unknown",
        };
        return (hard, soft);
    }

    static string IosDevice(string json, string? udid, out string runtime)
    {
        runtime = "unknown";
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            foreach (var r in doc.RootElement.GetProperty("devices").EnumerateObject())
                foreach (var dev in r.Value.EnumerateArray())
                    if (dev.GetProperty("udid").GetString() == udid)
                    {
                        runtime = r.Name;
                        return dev.GetProperty("name").GetString() ?? "unknown";
                    }
        }
        catch (Exception) { }
        return "unknown";
    }
}
