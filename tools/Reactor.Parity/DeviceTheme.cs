namespace Microsoft.UI.Reactor.Parity;

/// <summary>The device-side theme operations for <see cref="ThemeControl"/> (rev 3.2, J4): Android's <c>cmd uimode night</c>
/// through adb, the iOS simulator's <c>simctl ui … appearance</c>.</summary>
public static class DeviceTheme
{
    public static ThemeControl.Ops? Ops(PlatformKind platform, string? udid) => platform switch
    {
        PlatformKind.Android => new(
            t => Foreign.RunWithExit("adb", [.. Adb(udid), "shell", "cmd", "uimode", "night", t == Theme.Dark ? "yes" : "no"]),
            () => Foreign.RunWithExit("adb", [.. Adb(udid), "shell", "cmd", "uimode", "night"])),
        PlatformKind.Ios => new(
            t => Foreign.RunWithExit("xcrun", ["simctl", "ui", udid ?? "booted", "appearance", t == Theme.Dark ? "dark" : "light"]),
            () => Foreign.RunWithExit("xcrun", ["simctl", "ui", udid ?? "booted", "appearance"])),
        // rev 3.5, CI runners only (ThemeControl.Controlled): the signed-in user's app theme, read by a new process at launch
        PlatformKind.Windows when ThemeControl.Controlled(platform) => new(
            t => Foreign.RunWithExit("reg", ["add", Personalize, "/v", "AppsUseLightTheme", "/t", "REG_DWORD", "/d", t == Theme.Dark ? "0" : "1", "/f"]),
            () => Foreign.RunWithExit("reg", ["query", Personalize, "/v", "AppsUseLightTheme"])),
        // rev 3.6: `defaults write -g AppleInterfaceStyle Dark` read back Dark but new processes still launched light (run
        // 53247985791), so the system appearance itself, through System Events (the runner already lets osascript drive it)
        PlatformKind.MacCatalyst when ThemeControl.Controlled(platform) => new(
            t => Foreign.RunWithExit("osascript", ["-e", $"tell application \"System Events\" to tell appearance preferences to set dark mode to {(t == Theme.Dark ? "true" : "false")}"]),
            () => ThemeControl.MacDarkMode(Foreign.RunWithExit("osascript", ["-e", "tell application \"System Events\" to tell appearance preferences to get dark mode"]))),
        _ => null,
    };

    const string Personalize = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";


    static string[] Adb(string? udid) => udid is null ? [] : ["-s", udid];

    /// <summary>PR1: light before a launch (and at teardown), verified; a no-op where the harness doesn't control the theme.</summary>
    public static void EnsureLaunchTheme(PlatformKind platform, string? udid)
    {
        if (Ops(platform, udid) is { } ops) ThemeControl.EnsureLaunchTheme(platform, ops);
    }

    public static string Fingerprint(PlatformKind platform) => ThemeControl.Controlled(platform)
        ? "light, applied and read back before every launch and at teardown (PR1)"
        : "the system's (not controlled; SetTheme is a skipped step here)";
}
