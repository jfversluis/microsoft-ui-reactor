#if WINDOWS
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using MauiCarouselView = Microsoft.Maui.Controls.CarouselView;
using WDependencyObject = Microsoft.UI.Xaml.DependencyObject;
using WScrollViewer = Microsoft.UI.Xaml.Controls.ScrollViewer;
using WTextBlock = Microsoft.UI.Xaml.Controls.TextBlock;

namespace Reactor.Maui.DeviceTests;

/// <summary>The WinUI visual tree below an element, breadth first (spec 908, 4g).</summary>
internal static class WinUITree
{
    internal static IEnumerable<WDependencyObject> Walk(WDependencyObject root)
    {
        var pending = new Queue<WDependencyObject>();
        pending.Enqueue(root);
        while (pending.Count > 0)
        {
            var next = pending.Dequeue();
            yield return next;
            var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(next);
            for (var i = 0; i < count; i++) pending.Enqueue(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(next, i));
        }
    }
}

/// <summary>
/// Spec 908 (4g): the carousel fixtures' Windows readback, through the WinUI ScrollViewer MAUI's Windows
/// handler pages the items with. In-process pointer input isn't ported yet: the drags skip, saying so.
/// </summary>
public static partial class CarouselPlatform
{
    public const string Input = "none on Windows yet: in-process pointer injection is 4g-1's (spec 908 WI1)";

    public static readonly string[] AccessibilityActions = [];

    private sealed class Motion
    {
        public bool Manipulating;
        public bool Intermediate;
    }

    private static readonly ConditionalWeakTable<WScrollViewer, Motion> s_motion = new();

    /// <summary>The scroll viewer that pages the items, tracked so <see cref="Moving"/> can tell a manipulation.</summary>
    public static WScrollViewer Scroller(IView carousel)
    {
        var root = carousel.Handler?.PlatformView as WDependencyObject ?? throw new CheckFailedException("no platform view");
        var scroller = WinUITree.Walk(root).OfType<WScrollViewer>().FirstOrDefault()
            ?? throw new CheckFailedException($"no ScrollViewer under {root.GetType().FullName}");
        s_motion.GetValue(scroller, Track);
        return scroller;
    }

    private static Motion Track(WScrollViewer scroller)
    {
        var motion = new Motion();
        scroller.DirectManipulationStarted += (_, _) => motion.Manipulating = true;
        scroller.DirectManipulationCompleted += (_, _) => motion.Manipulating = false;
        scroller.ViewChanged += (_, e) => motion.Intermediate = e.IsIntermediate;
        return motion;
    }

    private static bool Moving(MauiCarouselView carousel)
    {
        var motion = s_motion.GetValue(Scroller(carousel), Track);
        return motion.Manipulating || motion.Intermediate;
    }

    private static double OffsetValue(MauiCarouselView carousel) => Scroller(carousel).HorizontalOffset;

    public static string State(MauiCarouselView carousel)
    {
        if (carousel.Handler?.PlatformView is null) return "no view";
        var s = Scroller(carousel);
        var motion = s_motion.GetValue(s, Track);
        return $"native manip {(motion.Manipulating ? 1 : 0)} intermediate {(motion.Intermediate ? 1 : 0)} offset {s.HorizontalOffset:0.#} of {s.ScrollableWidth:0.#}";
    }

    /// <summary>The text of the text block nearest the viewport's center.</summary>
    public static string Centered(MauiCarouselView carousel)
    {
        // Before MAUI's list applies its template there is no scroll viewer yet: nothing is centered.
        if (carousel.Handler?.PlatformView is not WDependencyObject root || !WinUITree.Walk(root).OfType<WScrollViewer>().Any()) return "-";
        var s = Scroller(carousel);
        var center = s.ViewportWidth / 2;
        return WinUITree.Walk(s).OfType<WTextBlock>()
            .Where(t => t.ActualWidth > 0)
            .Select(t => (Text: t.Text, Mid: t.TransformToVisual(s).TransformPoint(default).X + t.ActualWidth / 2))
            .OrderBy(x => Math.Abs(x.Mid - center))
            .Select(x => x.Text ?? "")
            .FirstOrDefault() ?? "-";
    }

    public static string Describe(IView carousel)
    {
        var root = carousel.Handler?.PlatformView as WDependencyObject;
        if (root is null) return "no platform view";
        return root.GetType().FullName + ": " + string.Join("; ", WinUITree.Walk(root).OfType<WScrollViewer>().Select(s =>
            $"{s.GetType().Name} viewport {s.ViewportWidth:0}x{s.ViewportHeight:0} extent {s.ExtentWidth:0} snap {s.HorizontalSnapPointsType}"));
    }

    public static Task Drag(MauiCarouselView carousel, Fixtures.Drag drag, Action<string> mark, Func<Task>? duringHold, bool allowSimulated = false) =>
        throw new SkipException("Windows: in-process pointer input, which 4g-1 ports (spec 908 WI1)");

    public static Task EnableAccessibilityRuntime() => Task.CompletedTask;

    public static string Accessibility(MauiCarouselView carousel, string action) =>
        throw new SkipException("Windows: the carousel's UI Automation scroll actions aren't characterized yet (spec 908)");

    public static string IndicatorState(IndicatorView indicator) =>
        indicator.Handler?.PlatformView?.GetType().FullName ?? "no platform view";

    public static string TapIndicator(IndicatorView indicator, int page) =>
        throw new SkipException("Windows: the indicator's pointer path isn't ported (spec 908)");
}
#endif

#if WINDOWS
/// <summary>Win32 probes for the Windows characterization (spec 908 W1, W2): session, desktop, input injection.</summary>
internal static partial class WinNative
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    internal struct POINT { public int X; public int Y; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    internal struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public nint dwExtraInfo; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    internal struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public nint dwExtraInfo; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
    internal struct InputUnion { [System.Runtime.InteropServices.FieldOffset(0)] public MOUSEINPUT mi; [System.Runtime.InteropServices.FieldOffset(0)] public KEYBDINPUT ki; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    internal struct INPUT { public uint type; public InputUnion u; }

    internal const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
    internal const uint MOUSEEVENTF_MOVE = 0x1, MOUSEEVENTF_LEFTDOWN = 0x2, MOUSEEVENTF_LEFTUP = 0x4, MOUSEEVENTF_ABSOLUTE = 0x8000, MOUSEEVENTF_VIRTUALDESK = 0x4000;
    internal const uint KEYEVENTF_KEYUP = 0x2;

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    internal static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    internal static extern bool GetCursorPos(out POINT point);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetCursorPos(int x, int y);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(nint hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern bool ClientToScreen(nint hwnd, ref POINT point);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern int GetSystemMetrics(int index);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern uint GetDpiForWindow(nint hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    internal static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern bool CloseDesktop(nint desktop);

    [System.Runtime.InteropServices.DllImport("wtsapi32.dll", SetLastError = true)]
    internal static extern bool WTSQuerySessionInformationW(nint server, int session, int infoClass, out nint buffer, out int bytes);

    [System.Runtime.InteropServices.DllImport("wtsapi32.dll")]
    internal static extern void WTSFreeMemory(nint memory);

    /// <summary>The session's connect state (WTS_CONNECTSTATE_CLASS): Active, Disconnected, …</summary>
    internal static string SessionState()
    {
        string[] names = ["Active", "Connected", "ConnectQuery", "Shadow", "Disconnected", "Idle", "Listen", "Reset", "Down", "Init"];
        if (!WTSQuerySessionInformationW(0, -1, 8, out var buffer, out _)) return $"unknown (error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()})";
        try
        {
            var state = System.Runtime.InteropServices.Marshal.ReadInt32(buffer);
            return state >= 0 && state < names.Length ? names[state] : state.ToString();
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    internal static INPUT Mouse(uint flags, int dx = 0, int dy = 0) => new() { type = INPUT_MOUSE, u = new() { mi = new() { dx = dx, dy = dy, dwFlags = flags } } };

    internal static INPUT Key(ushort vk, bool up) => new() { type = INPUT_KEYBOARD, u = new() { ki = new() { wVk = vk, dwFlags = up ? KEYEVENTF_KEYUP : 0 } } };

    /// <summary>Sends <paramref name="inputs"/>; returns how many were inserted and the last error.</summary>
    internal static (uint Sent, int Error) Send(params INPUT[] inputs)
    {
        var sent = SendInput((uint)inputs.Length, inputs, System.Runtime.InteropServices.Marshal.SizeOf<INPUT>());
        return (sent, System.Runtime.InteropServices.Marshal.GetLastWin32Error());
    }

    /// <summary>An absolute move to a screen pixel, in SendInput's normalized virtual-desktop coordinates.</summary>
    internal static INPUT MoveTo(int x, int y)
    {
        int left = GetSystemMetrics(76), top = GetSystemMetrics(77), width = GetSystemMetrics(78), height = GetSystemMetrics(79);
        return Mouse(MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK,
            (int)Math.Round((x - left) * 65535.0 / Math.Max(1, width - 1)), (int)Math.Round((y - top) * 65535.0 / Math.Max(1, height - 1)));
    }
}
#endif
