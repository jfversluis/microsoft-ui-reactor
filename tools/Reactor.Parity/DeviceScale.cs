using System.Runtime.InteropServices;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>Rev 3.10: the device scale, established independently of any screenshot — Mac's main screen backing scale
/// factor (AppKit through JXA, no permission needed), Windows' system DPI / 96. Null when it can't be read (a miss).</summary>
public static partial class DeviceScale
{
    public static double? Mac()
    {
        var o = Foreign.Run("osascript", ["-l", "JavaScript", "-e", "ObjC.import('AppKit'); $.NSScreen.mainScreen.backingScaleFactor"]).Trim();
        return double.TryParse(o, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v : null;
    }

    public static double? Windows()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try { var dpi = GetDpiForSystem(); return dpi > 0 ? dpi / 96.0 : null; }
        catch (Exception) { return null; }
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForSystem();
}
