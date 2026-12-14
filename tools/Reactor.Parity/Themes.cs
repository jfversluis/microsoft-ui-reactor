using System.Diagnostics;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>PF3's SetTheme (spec 909 V-15), applied by the host the app runs on, the same for both apps: the iOS
/// simulator's appearance (simctl), Android's night mode (cmd uimode), macOS's dark mode (System Events), Windows'
/// app theme (the per-user AppsUseLightTheme value, which WinUI apps follow live). Measured by V-15 before any flow
/// relies on it.</summary>
public static class Themes
{
    public static (int Code, string Output) Set(PlatformKind p, Theme theme, string? udid)
    {
        var dark = theme == Theme.Dark;
        return p switch
        {
            PlatformKind.Ios => Run("xcrun", $"simctl ui {udid ?? "booted"} appearance {(dark ? "dark" : "light")}"),
            PlatformKind.Android => Run("adb", $"{(udid is null ? "" : $"-s {udid} ")}shell cmd uimode night {(dark ? "yes" : "no")}"),
            PlatformKind.MacCatalyst => Run("osascript", $"-e \"tell application \\\"System Events\\\" to tell appearance preferences to set dark mode to {(dark ? "true" : "false")}\""),
            _ => Run("reg", $"add HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize /v AppsUseLightTheme /t REG_DWORD /d {(dark ? 0 : 1)} /f"),
        };
    }

    static (int, string) Run(string file, string args)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var output = proc.StandardOutput.ReadToEnd() + proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            return (proc.ExitCode, output.Trim());
        }
        catch (Exception ex) { return (-1, ex.Message); }
    }
}
