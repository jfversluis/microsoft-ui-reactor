using System.Diagnostics;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>V-12 (1) where the zone can't travel with the launch: Android's emulator takes it per run through
/// <c>adb root</c> (the google_apis image allows it) and <c>persist.sys.timezone</c>; Windows, whose .NET ignores
/// <c>TZ</c>, takes a fixed-offset system zone with <c>tzutil</c> and gets its own back after. Returns the undo.</summary>
public static class DeviceClock
{
    /// <summary>The clock fixture for a run (PF8, identical for both apps): the zone that puts the local hour on
    /// <paramref name="clockHour"/>. On iOS and Mac Catalyst it travels with each launch as <c>TZ</c> (returned for the
    /// caller's launch environment); on Android and Windows it is set on the device now and undone by the returned action.</summary>
    public static (Action Restore, string Note, string? LaunchTz) Fixture(PlatformKind platform, string? clockHour, string? udid)
    {
        if (clockHour is null) return (() => { }, "", null);
        var target = int.Parse(clockHour);
        var offset = ClockFixture.OffsetHours(DateTime.UtcNow, target);
        var zone = ClockFixture.IanaZone(offset);
        var note = $"clock: local hour {target} via {zone} (offset {offset:+0;-0;0} h)";
        if (platform is PlatformKind.Ios or PlatformKind.MacCatalyst) return (() => { }, note, zone);
        var restore = Set(platform, udid, zone, offset, target, ref note);
        return (restore, note, null);
    }

    public static Action Set(PlatformKind p, string? udid, string zone, int offsetHours, int targetHour, ref string note)
    {
        switch (p)
        {
            case PlatformKind.Android:
            {
                var adb = udid is null ? "" : $"-s {udid} ";
                var previous = Run("adb", adb + "shell getprop persist.sys.timezone").Trim();
                Run("adb", adb + "root"); Thread.Sleep(2000); Run("adb", adb + "wait-for-device");
                // No TIMEZONE_CHANGED broadcast: every session launches the app afresh, which reads the property, and the
                // broadcast made SystemUI redraw its clock out of demo mode (W21 Android, run 53187234539: the status
                // bar showed the real minute in both apps, 306 px at favorites, calibration failed on it).
                var set = Run("adb", adb + $"shell setprop persist.sys.timezone {zone}");
                note += $"; android: persist.sys.timezone {previous} → {zone} {set.Trim()}";
                return () => { if (previous.Length > 0) Run("adb", adb + $"shell setprop persist.sys.timezone {previous}"); };
            }
            case PlatformKind.Windows:
            {
                // .NET on Windows reads the system zone (not TZ); the clock itself can't be moved on a hosted VM.
                var previous = Run("tzutil", "/g").Trim();
                var target = ClockFixture.WindowsZone(offsetHours);
                var set = Run("tzutil", $"/s \"{target}\"").Trim();
                var now = Run("powershell", "-NoProfile -Command \"(Get-Date).ToString('o')\"").Trim();
                note += $"; windows: zone {previous} → {target} {set} (local {now})";
                return () => { if (previous.Length > 0 && !previous.StartsWith("error", StringComparison.Ordinal)) Run("tzutil", $"/s \"{previous}\""); };
            }
            default:
                return () => { };
        }
    }

    static string Run(string file, string args)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false })!;
            var o = proc.StandardOutput.ReadToEnd() + proc.StandardError.ReadToEnd();
            proc.WaitForExit(30000);
            return o;
        }
        catch (Exception ex) { return "error: " + ex.Message; }
    }
}
