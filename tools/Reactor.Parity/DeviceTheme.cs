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
        PlatformKind.MacCatalyst when ThemeControl.Controlled(platform) => new(
            t => t == Theme.Dark
                ? Foreign.RunWithExit("defaults", ["write", "-g", "AppleInterfaceStyle", "Dark"])
                : Absent(Foreign.RunWithExit("defaults", ["delete", "-g", "AppleInterfaceStyle"]), "deleted"),
            () => Absent(Foreign.RunWithExit("defaults", ["read", "-g", "AppleInterfaceStyle"]), "light")),
        _ => null,
    };

    const string Personalize = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>`defaults` exits 1 when the key doesn't exist, which for AppleInterfaceStyle is light.</summary>
    static (int, string) Absent((int Exit, string Output) r, string asLight) =>
        r.Exit != 0 && r.Output.Contains("does not exist", StringComparison.OrdinalIgnoreCase) ? (0, asLight) : r;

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
