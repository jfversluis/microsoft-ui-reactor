#if WINDOWS
namespace Reactor.Maui.DeviceTests;

/// <summary>
/// Spec 908 WI3: real input for 4e-1's interaction fixtures on Windows, in the window's content coordinates (DIPs) that
/// <c>DesktopPlatform.Frame</c> reports: the mouse by <c>SendInput</c> (pointer, pan, drag and drop) and touch by
/// <c>InputInjector</c> (pinch). Each call waits for its input to be inserted, with the app's window in front.
/// </summary>
internal static class WinIx
{
    /// <summary>The window's content element holding <paramref name="anyView"/>: its origin is <c>Frame</c>'s.</summary>
    internal static Microsoft.UI.Xaml.FrameworkElement Root(IView anyView)
    {
        var native = anyView.Handler?.PlatformView as Microsoft.UI.Xaml.UIElement
            ?? throw new CheckFailedException($"{anyView.GetType().Name} has no WinUI element");
        return native.XamlRoot?.Content as Microsoft.UI.Xaml.FrameworkElement
            ?? throw new CheckFailedException("the element's XAML root has no content element");
    }

    public static async Task<string> Click(IView anyView, Point window, bool right = false)
    {
        await WinInput.Click(Root(anyView), window, right);
        return right ? "SendInput right click" : "SendInput click";
    }

    public static async Task<string> Hover(IView anyView, IEnumerable<Point> path, int stepMs = 30)
    {
        var root = Root(anyView);
        var count = 0;
        foreach (var point in path)
        {
            await WinInput.MoveTo(root, point);
            await Task.Delay(stepMs);
            count++;
        }
        return $"SendInput hover, {count} moves";
    }

    public static async Task<string> Drag(IView anyView, Point from, Point to, int steps, int stepMs, int holdBeforeMoveMs = 0, int holdBeforeUpMs = 0)
    {
        await WinInput.Drag(Root(anyView), from, to, steps, stepMs, holdBeforeUpMs, holdBeforeMoveMs);
        return $"SendInput drag in {steps}x{stepMs} ms";
    }

    /// <summary>A drag and drop: the left button down on the source, held, slow moves to the target, held, released (W32.7).</summary>
    public static Task<string> DragAndDrop(IView anyView, Point from, Point to) =>
        Drag(anyView, from, to, steps: 30, stepMs: 30, holdBeforeMoveMs: 150, holdBeforeUpMs: 300);

    public static async Task<string> Pinch(IView anyView, Point center, double fromSpan, double toSpan, int steps, int stepMs, bool vertical = false)
    {
        await WinPinch.Run(Root(anyView), center, fromSpan, toSpan, steps, stepMs, vertical);
        return $"InputInjector pinch {fromSpan:0}→{toSpan:0} in {steps}x{stepMs} ms";
    }
}
#endif
