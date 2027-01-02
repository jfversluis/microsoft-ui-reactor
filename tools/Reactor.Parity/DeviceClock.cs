using System.Diagnostics;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>V-12 (1) where the zone can't travel with the launch: Android's emulator takes it per run through
/// <c>adb root</c> (the google_apis image allows it) and <c>persist.sys.timezone</c>; Windows, whose .NET ignores
/// <c>TZ</c>, takes a fixed-offset system zone with <c>tzutil</c> and gets its own back after. Returns the undo.</summary>
public static class DeviceClock
{
    /// <summary>V-12's fixture **per launch** (rev 3.6): the offset is recomputed before every session, so a run or a
    /// calibration that crosses an hour still launches every session at the target hour (run 53244691588: WeatherTwentyOne's
    /// iOS calibration spanned two hours with one zone, and "Next 24 Hours" moved on in 6 of 10 sessions, 3,609 px).
    /// iOS and Mac Catalyst get it as the launch's <c>TZ</c>; Android and Windows on the device, set again only when the
    /// offset changes, and restored once at the end to the zone found at the first set.</summary>
    public sealed class PerLaunch(PlatformKind platform, string? clockHour, string? udid)
    {
        Action? _restore;
        int? _offset;
        public List<string> Notes { get; } = [];

        public IReadOnlyDictionary<string, string> Before(IReadOnlyDictionary<string, string> env)
        {
            if (clockHour is null) return env;
            var target = int.Parse(clockHour);
            var offset = ClockFixture.OffsetHours(DateTime.UtcNow, target);
            var zone = ClockFixture.IanaZone(offset);
            if (offset != _offset)
            {
                var note = $"clock: local hour {target} via {zone} (offset {offset:+0;-0;0} h) from {DateTime.UtcNow:HH:mm} UTC";
                if (platform is not (PlatformKind.Ios or PlatformKind.MacCatalyst)) _restore ??= Set(platform, udid, zone, offset, target, ref note);
                Notes.Add(note);
                _offset = offset;
            }
            return platform is PlatformKind.Ios or PlatformKind.MacCatalyst ? new Dictionary<string, string>(env) { ["TZ"] = zone } : env;
        }

        public void Restore() => _restore?.Invoke();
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
