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

    /// <summary>A note written straight to the streamed TAP file, so it survives a native crash (0xC000027B leaves no managed note).</summary>
    public static void Crumb(string text)
    {
        var line = $"#   crumb {DateTime.UtcNow:HH:mm:ss.fff} {text}";
        Console.WriteLine(line);
        if (Environment.GetEnvironmentVariable("REACTOR_DEVICE_TEST_TAP_FILE") is { Length: > 0 } stream)
        {
            try { File.AppendAllText(stream, line + Environment.NewLine); } catch (IOException) { }
        }
    }

    /// <summary>WinUI's own drag events on a view's native (handled ones too), as notes: what the platform raised.</summary>
    public static IDisposable WatchDrag(IView view, string name, List<string> log)
    {
        // MAUI's gestures live on the container when there is one (a background wraps a label): its drag events are there.
        var native = (view.Handler as IViewHandler)?.ContainerView as Microsoft.UI.Xaml.UIElement
            ?? view.Handler?.PlatformView as Microsoft.UI.Xaml.UIElement ?? throw new CheckFailedException($"{name} has no WinUI element");
        string? lastOver = null;
        var enter = new Microsoft.UI.Xaml.DragEventHandler((_, e) => { lastOver = null; log.Add($"{name} native enter"); });
        // Each change of the accepted operation (not every over): what the target answered as the drag moved.
        var overHandler = new Microsoft.UI.Xaml.DragEventHandler((_, e) =>
        {
            var now = e.AcceptedOperation.ToString();
            if (now != lastOver) log.Add($"{name} native over {now}");
            lastOver = now;
        });
        var leave = new Microsoft.UI.Xaml.DragEventHandler((_, e) => log.Add($"{name} native leave"));
        var drop = new Microsoft.UI.Xaml.DragEventHandler((_, e) => log.Add($"{name} native drop {e.AcceptedOperation}"));
        void Completed(Microsoft.UI.Xaml.UIElement sender, Microsoft.UI.Xaml.DropCompletedEventArgs e) => log.Add($"{name} native completed {e.DropResult}");
        native.AddHandler(Microsoft.UI.Xaml.UIElement.DragEnterEvent, enter, true);
        native.AddHandler(Microsoft.UI.Xaml.UIElement.DragOverEvent, overHandler, true);
        native.AddHandler(Microsoft.UI.Xaml.UIElement.DragLeaveEvent, leave, true);
        native.AddHandler(Microsoft.UI.Xaml.UIElement.DropEvent, drop, true);
        native.DropCompleted += Completed;
        return new Unwatch(() =>
        {
            native.RemoveHandler(Microsoft.UI.Xaml.UIElement.DragEnterEvent, enter);
            native.RemoveHandler(Microsoft.UI.Xaml.UIElement.DragOverEvent, overHandler);
            native.RemoveHandler(Microsoft.UI.Xaml.UIElement.DragLeaveEvent, leave);
            native.RemoveHandler(Microsoft.UI.Xaml.UIElement.DropEvent, drop);
            native.DropCompleted -= Completed;
        });
    }

    /// <summary>
    /// Counts the window content's pointer moves (handled too) at the previous move's position, and keeps every move as
    /// <c>ms:x,y#id</c> (WinUI's timestamp in ms, window DIPs, the pointer's id) for a failure's trace (review T5).
    /// </summary>
    public static IDisposable CountStillMoves(IView anyView, out Func<int> count, out Func<string> samples)
    {
        var root = Root(anyView);
        var still = 0;
        var trace = new List<string>();
        global::Windows.Foundation.Point? last = null;
        var handler = new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) =>
        {
            var point = e.GetCurrentPoint(null);
            var at = point.Position;
            if (last == at) still++;
            last = at;
            trace.Add(FormattableString.Invariant($"{point.Timestamp / 1000.0:0.#}:{at.X:0.#},{at.Y:0.#}#{point.PointerId}"));
        });
        root.AddHandler(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, handler, true);
        count = () => still;
        samples = () => string.Join(" ", trace);
        return new Unwatch(() => root.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, handler));
    }

    private sealed class Unwatch(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }

    public static async Task<string> Pinch(IView anyView, Point center, double fromSpan, double toSpan, int steps, int stepMs, bool vertical = false)
    {
        await WinPinch.Run(Root(anyView), center, fromSpan, toSpan, steps, stepMs, vertical);
        return $"InputInjector pinch {fromSpan:0}→{toSpan:0} in {steps}x{stepMs} ms";
    }
}
#endif
