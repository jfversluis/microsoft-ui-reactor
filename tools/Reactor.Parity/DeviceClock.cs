using System.Diagnostics;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>V-12 (1) where the zone can't travel with the launch: Android's emulator takes it per run through
/// <c>adb root</c> (the google_apis image allows it) and <c>persist.sys.timezone</c>; Windows, whose .NET ignores
/// <c>TZ</c>, moves the clock by the same offset with <c>Set-Date -Adjust</c> and moves it back after. Returns the undo.</summary>
public static class DeviceClock
{
    public static Action Set(PlatformKind p, string? udid, string zone, int offsetHours, int targetHour, ref string note)
    {
        switch (p)
        {
            case PlatformKind.Android:
            {
                var adb = udid is null ? "" : $"-s {udid} ";
                var previous = Run("adb", adb + "shell getprop persist.sys.timezone").Trim();
                Run("adb", adb + "root"); Thread.Sleep(2000); Run("adb", adb + "wait-for-device");
                var set = Run("adb", adb + $"shell setprop persist.sys.timezone {zone}");
                Run("adb", adb + "shell am broadcast -a android.intent.action.TIMEZONE_CHANGED");
                note += $"; android: persist.sys.timezone {previous} → {zone} {set.Trim()}";
                return () => { if (previous.Length > 0) Run("adb", adb + $"shell setprop persist.sys.timezone {previous}"); };
            }
            case PlatformKind.Windows:
            {
                // .NET on Windows reads the system zone; moving the clock by the offset puts the local hour on the target.
                var localOffset = TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalHours;
                var shift = offsetHours - localOffset;
                var r = Run("powershell", $"-NoProfile -Command \"Set-Date -Adjust ([TimeSpan]::FromHours({shift.ToString(System.Globalization.CultureInfo.InvariantCulture)})) | Out-Null; (Get-Date).ToString('o')\"");
                note += $"; windows: clock moved {shift:+0.#;-0.#;0} h → {r.Trim()}";
                var started = Stopwatch.StartNew();
                return () => Run("powershell", $"-NoProfile -Command \"Set-Date -Adjust ([TimeSpan]::FromHours({(-shift).ToString(System.Globalization.CultureInfo.InvariantCulture)})) | Out-Null\"");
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
