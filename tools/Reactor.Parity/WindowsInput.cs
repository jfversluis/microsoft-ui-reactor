using System.Runtime.InteropServices;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>Windows input normalization before a launch (V-9): the desktop's last input device decides whether WinUI shows
/// the initially focused element's focus rectangle.</summary>
public static partial class WindowsInput
{
    const byte VkShift = 0x10;
    const uint KeyUp = 0x0002;

    /// <summary>The normalization before each launch (V-9): a one-pixel mouse move and back, so the focus rectangle is
    /// never drawn (Calculator 12/12, W21 12/12 sessions, run 53195489938). <c>PARITY_WIN_INPUT=keyboard</c> takes a Shift
    /// tap instead, which draws it in every session (run 53191956541) — kept for measurement.</summary>
    public static void Normalize()
    {
        if (Environment.GetEnvironmentVariable("PARITY_WIN_INPUT") == "keyboard") ShiftTap(); else MouseNudge();
    }

    public static void MouseNudge()
    {
        if (!OperatingSystem.IsWindows()) return;
        mouse_event(0x0001 /* MOUSEEVENTF_MOVE */, 1, 0, 0, UIntPtr.Zero);
        mouse_event(0x0001, -1, 0, 0, UIntPtr.Zero);
        Thread.Sleep(50);
    }

    /// <summary>PR4a (rev 3.6): after a click the pointer is parked in the screen's bottom-right corner, off the app, so no
    /// hover state or pointer-revealed chrome depends on where the last click was. ParityFixture's list: the
    /// ScrollViewer's indicator showed under the resting pointer in one session and not the other (442 px, run 53244691588).</summary>
    public static void Park()
    {
        if (!OperatingSystem.IsWindows()) return;
        SetCursorPos(GetSystemMetrics(0 /* SM_CXSCREEN */) - 1, GetSystemMetrics(1 /* SM_CYSCREEN */) - 1);
        Thread.Sleep(50);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetCursorPos(int x, int y);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int nIndex);

    public static void ShiftTap()
    {
        if (!OperatingSystem.IsWindows()) return;
        keybd_event(VkShift, 0, 0, UIntPtr.Zero);
        keybd_event(VkShift, 0, KeyUp, UIntPtr.Zero);
        Thread.Sleep(50);
    }

    [LibraryImport("user32.dll")]
    private static partial void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);

    [LibraryImport("user32.dll")]
    private static partial void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
