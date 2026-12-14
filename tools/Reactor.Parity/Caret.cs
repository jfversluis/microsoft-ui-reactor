using System.Runtime.InteropServices;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>PX4.2 (V-8): the caret's blink at the source on Windows. <c>SetCaretBlinkTime</c> is per-desktop; the harness
/// sets it for the session and restores it after.</summary>
public static partial class Caret
{
    const uint Infinite = 0xFFFFFFFF;

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetCaretBlinkTime(uint uMSeconds);

    [LibraryImport("user32.dll")]
    private static partial uint GetCaretBlinkTime();

    /// <summary>Disables blinking; returns the previous blink time to restore, or null off Windows or on failure.</summary>
    public static uint? StopBlinking()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var previous = GetCaretBlinkTime();
        return SetCaretBlinkTime(Infinite) ? previous : null;
    }

    public static void Restore(uint? previous)
    {
        if (previous is { } p && OperatingSystem.IsWindows()) SetCaretBlinkTime(p);
    }

    public static uint? Current() => OperatingSystem.IsWindows() ? GetCaretBlinkTime() : null;
}
