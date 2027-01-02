using System.Diagnostics;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>V-12 (1): the clock fixture's device side — the launch's <c>TZ</c> on iOS and Mac Catalyst, Android's
/// <c>persist.sys.timezone</c> through <c>adb root</c> (the google_apis image allows it), Windows' <c>tzutil</c>.</summary>
public static class DeviceClock
{
    /// <summary>V-12's fixture per launch and relaunch (rev 3.6, 3.7; <see cref="ClockSession"/>): iOS and Mac Catalyst
    /// take the zone as the launch's <c>TZ</c>; Android and Windows on the device, set at every change and read back.</summary>
    public sealed class PerLaunch(PlatformKind platform, string? clockHour, string? udid)
    {
        readonly ClockSession? _session = clockHour is null ? null : new ClockSession(int.Parse(clockHour), () => DateTime.UtcNow,
            platform switch { PlatformKind.Android => new AndroidZone(udid), PlatformKind.Windows => new WindowsZone(), _ => null });

        public IReadOnlyList<string> Notes => _session?.Notes ?? [];

        /// <summary>Before a launch or relaunch: the environment to launch with (with <c>TZ</c> where it travels with it).
        /// Throws <see cref="ClockException"/> when the bucket can't be kept or the device doesn't take the zone.</summary>
        public IReadOnlyDictionary<string, string> Before(IReadOnlyDictionary<string, string> env)
        {
            if (_session is null) return env;
            var zone = _session.Before();
            return platform is PlatformKind.Ios or PlatformKind.MacCatalyst ? new Dictionary<string, string>(env) { ["TZ"] = zone } : env;
        }

        public void Check() => _session?.Check();

        /// <summary>The first zone set back and read back; throws <see cref="ClockException"/> if it doesn't take.</summary>
        public void Restore() => _session?.Restore();
    }

    /// <summary>Android's zone: <c>persist.sys.timezone</c> through <c>adb root</c>. No TIMEZONE_CHANGED broadcast: every
    /// session launches the app afresh, which reads the property, and the broadcast made SystemUI redraw its clock out of
    /// demo mode (W21 Android, run 53187234539: 306 px at favorites).</summary>
    sealed class AndroidZone(string? udid) : IZoneDevice
    {
        string Adb => udid is null ? "" : $"-s {udid} ";
        bool _root;
        public string ZoneFor(int offsetHours) => ClockFixture.IanaZone(offsetHours);
        public string Current() => Run("adb", Adb + "shell getprop persist.sys.timezone").Trim();
        public void Set(string zone)
        {
            if (!_root) { Run("adb", Adb + "root"); Thread.Sleep(2000); Run("adb", Adb + "wait-for-device"); _root = true; }
            Run("adb", Adb + $"shell setprop persist.sys.timezone {zone}");
        }
    }

    /// <summary>Windows' zone through <c>tzutil</c>: its .NET reads the system zone, not <c>TZ</c>, and the clock itself can't
    /// be moved on a hosted VM (run 53179472509).</summary>
    sealed class WindowsZone : IZoneDevice
    {
        public string ZoneFor(int offsetHours) => ClockFixture.WindowsZone(offsetHours);
        public string Current() => Run("tzutil", "/g").Trim();
        public void Set(string zone) => Run("tzutil", $"/s \"{zone}\"");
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
