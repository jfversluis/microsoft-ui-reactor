using System.Runtime.CompilerServices;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Spec 908 WMB7: each window's latest activation, held by window object (never by handle or position), and the one
/// window that owns the keyboard: exactly one active window, else none (<see cref="KeyWindow.Owner"/>'s fail-closed
/// rule). Platform-neutral so it is testable headless; Windows feeds it from WinUI's <c>Window.Activated</c>.
/// </summary>
internal sealed class WindowActivationLog
{
    private readonly ConditionalWeakTable<object, StrongBox<bool>> _states = new();

    public bool IsTracked(object window) => _states.TryGetValue(window, out _);

    public void Record(object window, bool active) => _states.AddOrUpdate(window, new StrongBox<bool>(active));

    /// <summary>The single active window among <paramref name="windows"/>; untracked windows don't count.</summary>
    public object? Owner(IEnumerable<object> windows)
    {
        var candidates = new List<KeyWindow.Candidate>();
        foreach (var window in windows)
            if (_states.TryGetValue(window, out var state))
                candidates.Add(new(window, ForegroundActive: state.Value, IsKey: true, Active: null));
        return KeyWindow.Owner(candidates);
    }
}

#if WINDOWS
/// <summary>WinUI's side of <see cref="WindowActivationLog"/>: every native window's <c>Activated</c>, from its creation.</summary>
internal static partial class WindowsActivation
{
    internal static readonly WindowActivationLog Log = new();
    private static readonly ConditionalWeakTable<Microsoft.UI.Xaml.Window, object> s_tracked = new();

    /// <summary>
    /// Starts following <paramref name="window"/>'s activation. Seeded from whether it is the foreground window now:
    /// at creation (<c>UseReactor</c>'s lifecycle hook) that is false until WinUI activates it; for a window first seen
    /// later, it is its state at that moment.
    /// </summary>
    internal static void Track(Microsoft.UI.Xaml.Window window)
    {
        if (s_tracked.TryGetValue(window, out _)) return;
        s_tracked.Add(window, new object());
        Log.Record(window, GetForegroundWindow() == WinRT.Interop.WindowNative.GetWindowHandle(window));
        window.Activated += (_, e) => Log.Record(window, e.WindowActivationState != Microsoft.UI.Xaml.WindowActivationState.Deactivated);
    }

    [global::System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();
}
#endif
