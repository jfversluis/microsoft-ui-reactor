using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>PR3/N6 (V-5): is something other than the app in front at an observation? Each platform's own notion of the
/// foreground: Android's focused window's package, iOS's active app and any alert, Mac Catalyst's frontmost process,
/// Windows' foreground window's process. Returns null when the app is in front, else what is.</summary>
public static partial class Foreign
{
    public static string? Detect(AppiumDriver d, PlatformKind p, string appId, string? udid, int? appPid)
    {
        try
        {
            switch (p)
            {
                case PlatformKind.Android:
                {
                    var focus = Run("adb", $"{(udid is null ? "" : $"-s {udid} ")}shell dumpsys window").Split('\n').FirstOrDefault(l => l.Contains("mCurrentFocus")) ?? "";
                    return focus.Contains(appId, StringComparison.Ordinal) ? null : focus.Trim();
                }
                case PlatformKind.Ios:
                {
                    var info = d.ExecuteScript("mobile: activeAppInfo") as IDictionary<string, object>;
                    var bundle = info?.TryGetValue("bundleId", out var b) == true ? b?.ToString() : null;
                    if (bundle != appId) return $"active app {bundle}";
                    try { var text = d.ExecuteScript("mobile: alert", new Dictionary<string, object> { ["action"] = "getText" }); return text is null ? null : $"alert: {text}"; }
                    catch (WebDriverException) { return null; }
                }
                case PlatformKind.MacCatalyst:
                {
                    var front = Run("osascript", "-e \"tell application \\\"System Events\\\" to get bundle identifier of first application process whose frontmost is true\"").Trim();
                    var dialogs = Run("osascript", "-e \"tell application \\\"System Events\\\" to get name of every process whose visible is true and (exists (window 1 whose subrole is \\\"AXDialog\\\"))\"").Trim();
                    if (front != appId) return $"frontmost {front}";
                    return dialogs.Length > 0 && !dialogs.StartsWith("execution error", StringComparison.Ordinal) ? $"dialog in {dialogs}" : null;
                }
                default:
                {
                    if (!OperatingSystem.IsWindows()) return null;
                    var hwnd = GetForegroundWindow();
                    GetWindowThreadProcessId(hwnd, out var pid);
                    return appPid is { } app && pid == app ? null : $"foreground pid {pid} ({SafeName((int)pid)})";
                }
            }
        }
        catch (Exception ex) { return $"detector error: {ex.Message.Split('\n')[0]}"; }
    }

    static string SafeName(int pid) { try { return Process.GetProcessById(pid).ProcessName; } catch { return "?"; } }

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    /// <summary>Bounded: an injected window (a message box, notepad) can inherit the output pipe and keep it open, so the
    /// output is read asynchronously and the wait is capped (the first Windows V-5 run hung on ReadToEnd).</summary>
    internal static string Run(string file, string args)
    {
        try
        {
            using var proc = new Process { StartInfo = new ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false } };
            var sb = new System.Text.StringBuilder();
            proc.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (sb) sb.AppendLine(e.Data); };
            proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (sb) sb.AppendLine(e.Data); };
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            if (!proc.WaitForExit(15000)) { lock (sb) sb.AppendLine("(still running after 15 s; not waited for)"); }
            lock (sb) return sb.ToString();
        }
        catch (Exception ex) { return "error: " + ex.Message; }
    }

    /// <summary>V-5's injections: a foreground change (another app brought to the front) and a system alert from another
    /// process. Returns what was done, for the record.</summary>
    public static string Inject(PlatformKind p, string kind, string? udid)
    {
        var adb = $"{(udid is null ? "" : $"-s {udid} ")}";
        return (p, kind) switch
        {
            (PlatformKind.Android, "foreground") => Run("adb", adb + "shell am start -a android.settings.SETTINGS"),
            (PlatformKind.Android, "alert") => Run("adb", adb + "shell am start -a android.intent.action.DELETE -d package:com.android.chrome"),
            (PlatformKind.Ios, "foreground") => Run("xcrun", $"simctl launch {udid ?? "booted"} com.apple.Preferences"),
            (PlatformKind.Ios, "alert") => Run("xcrun", $"simctl openurl {udid ?? "booted"} tel:5551234"),
            (PlatformKind.MacCatalyst, "foreground") => Run("open", "-a TextEdit"),
            (PlatformKind.MacCatalyst, "alert") => Run("sh", "-c \"osascript -e 'tell application \\\"System Events\\\" to display dialog \\\"parity V-5\\\" giving up after 20' >/dev/null 2>&1 &\""),
            (_, "foreground") => Run("cmd", "/c start notepad"),
            _ => Run("powershell", "-NoProfile -Command \"Start-Process powershell -ArgumentList '-NoProfile','-Command','Add-Type -AssemblyName PresentationFramework; [System.Windows.MessageBox]::Show(\\\"parity V-5\\\")'\""),
        };
    }

    /// <summary>Undoes an injection so the next one starts clean.</summary>
    public static void Clear(PlatformKind p, string? udid)
    {
        switch (p)
        {
            case PlatformKind.Android: Run("adb", $"{(udid is null ? "" : $"-s {udid} ")}shell input keyevent KEYCODE_BACK"); break;
            case PlatformKind.MacCatalyst: Run("osascript", "-e \"tell application \\\"TextEdit\\\" to quit saving no\""); Run("pkill", "-f \"display dialog\""); break;
            case PlatformKind.Windows:
                foreach (var name in new[] { "notepad", "Notepad" }) foreach (var pr in Process.GetProcessesByName(name)) { try { pr.Kill(); } catch { } }
                break;
        }
    }
}
