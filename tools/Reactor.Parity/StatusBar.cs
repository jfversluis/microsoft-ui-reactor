using System.Diagnostics;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>PX2: status bars normalized at the source for the run, the same for both apps, and released after. iOS: the
/// simulator's status-bar override at 9:41; Android: System UI demo mode (clock 12:00, full battery and Wi-Fi, no
/// notifications). Mac Catalyst and Windows capture the app window only (PX1).</summary>
public static class StatusBar
{
    public static IReadOnlyList<string> Normalize(PlatformKind p, string? udid) => p switch
    {
        PlatformKind.Ios =>
        [
            Run("xcrun", $"simctl status_bar {udid ?? "booted"} override --time 9:41 --dataNetwork wifi --wifiMode active --wifiBars 3 --cellularMode active --cellularBars 4 --batteryState charged --batteryLevel 100"),
        ],
        PlatformKind.Android =>
        [
            Adb(udid, "shell settings put global sysui_demo_allowed 1"),
            Adb(udid, "shell am broadcast -a com.android.systemui.demo -e command enter"),
            Adb(udid, "shell am broadcast -a com.android.systemui.demo -e command clock -e hhmm 1200"),
            Adb(udid, "shell am broadcast -a com.android.systemui.demo -e command battery -e level 100 -e plugged false"),
            Adb(udid, "shell am broadcast -a com.android.systemui.demo -e command network -e wifi show -e level 4 -e mobile hide"),
            Adb(udid, "shell am broadcast -a com.android.systemui.demo -e command notifications -e visible false"),
        ],
        _ => [],
    };

    public static void Release(PlatformKind p, string? udid)
    {
        if (p == PlatformKind.Ios) Run("xcrun", $"simctl status_bar {udid ?? "booted"} clear");
        else if (p == PlatformKind.Android) Adb(udid, "shell am broadcast -a com.android.systemui.demo -e command exit");
    }

    static string Adb(string? udid, string args) => Run("adb", (udid is null ? "" : $"-s {udid} ") + args);

    static string Run(string file, string args)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var output = (proc.StandardOutput.ReadToEnd() + proc.StandardError.ReadToEnd()).Trim();
            proc.WaitForExit();
            return $"{file} {args}: exit {proc.ExitCode} {output}";
        }
        catch (Exception ex) { return $"{file} {args}: {ex.Message}"; }
    }
}
