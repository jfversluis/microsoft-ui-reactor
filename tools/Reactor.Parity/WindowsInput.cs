using System.Runtime.InteropServices;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>Windows input normalization before a launch (V-9): the desktop's last input device decides whether WinUI shows
/// the initially focused element's focus rectangle.</summary>
public static partial class WindowsInput
{
    const byte VkShift = 0x10;
    const uint KeyUp = 0x0002;

    public static void ShiftTap()
    {
        if (!OperatingSystem.IsWindows()) return;
        keybd_event(VkShift, 0, 0, UIntPtr.Zero);
        keybd_event(VkShift, 0, KeyUp, UIntPtr.Zero);
        Thread.Sleep(50);
    }

    [LibraryImport("user32.dll")]
    private static partial void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
