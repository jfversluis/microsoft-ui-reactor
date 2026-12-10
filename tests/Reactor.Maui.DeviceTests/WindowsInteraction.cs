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

    public static async Task<string> Drag(IView anyView, Point from, Point to, int steps, int stepMs, int holdBeforeMoveMs = 0, int holdBeforeUpMs = 0, int stallAtStep = 0, int stallMs = 0)
    {
        await WinInput.Drag(Root(anyView), from, to, steps, stepMs, holdBeforeUpMs, holdBeforeMoveMs, stallAtStep, stallMs);
        return $"SendInput drag in {steps}x{stepMs} ms" + (stallAtStep > 0 ? $", step {stallAtStep} {stallMs} ms late" : "");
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

    /// <summary>Records the window content's pointer presses, moves and releases (handled ones too) while it is live.</summary>
    public static PointerTrace TracePointer(IView anyView) => new(Root(anyView));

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

/// <summary>
/// The window content's pointer events during a drag (review T5, verification T5): each press (<c>P</c>), move (<c>M</c>)
/// and release (<c>R</c>) with WinUI's timestamp in ms, its window position in DIPs and its pointer id.
/// </summary>
internal sealed class PointerTrace : IDisposable
{
    public readonly record struct Sample(char Kind, double Ms, double X, double Y, uint Id);

    /// <summary>A step of the pan's own pointer that took longer than the stall bound: its late sample is move <see cref="Move"/>.</summary>
    public readonly record struct Stall(int Move, double FromMs, double ToMs, double SpeedX);

    private readonly Microsoft.UI.Xaml.UIElement _root;
    private readonly Microsoft.UI.Xaml.Input.PointerEventHandler _pressed, _moved, _released;

    public List<Sample> Samples { get; } = [];

    public PointerTrace(Microsoft.UI.Xaml.UIElement root)
    {
        _root = root;
        Microsoft.UI.Xaml.Input.PointerEventHandler Record(char kind) => (_, e) =>
        {
            var p = e.GetCurrentPoint(null);
            Samples.Add(new(kind, p.Timestamp / 1000.0, p.Position.X, p.Position.Y, p.PointerId));
        };
        (_pressed, _moved, _released) = (Record('P'), Record('M'), Record('R'));
        root.AddHandler(Microsoft.UI.Xaml.UIElement.PointerPressedEvent, _pressed, true);
        root.AddHandler(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, _moved, true);
        root.AddHandler(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent, _released, true);
    }

    /// <summary>The pan's own pointer's samples from its press to its release; each move flagged if it moved.</summary>
    private List<(Sample S, bool Moved)> Owned()
    {
        var result = new List<(Sample, bool)>();
        var press = Samples.FindIndex(s => s.Kind == 'P');
        if (press < 0) return result;
        var owner = Samples[press].Id;
        Sample? last = null;
        for (var i = press; i < Samples.Count; i++)
        {
            var s = Samples[i];
            if (s.Id != owner) continue;
            var moved = s.Kind == 'M' && last is { } l && (l.X != s.X || l.Y != s.Y);
            result.Add((s, moved));
            if (s.Kind == 'P' || moved) last = s;
            if (s.Kind == 'R') break;
        }
        return result;
    }

    /// <summary>The pan's own pointer's moves that moved, recorded so far.</summary>
    public int OwnerMoves => Owned().Count(o => o.Moved);

    /// <summary>Moves of the pan's own pointer at its last position (WinUI raises one when what is under a resting pointer changes).</summary>
    public int StillMoves => Owned().Count(o => o.S.Kind == 'M' && !o.Moved);

    /// <summary>The stalls: steps between consecutive moving samples (from the press) longer than <paramref name="stallMs"/>, moving right.</summary>
    public List<Stall> Stalls(double stallMs)
    {
        var stalls = new List<Stall>();
        var moving = Owned().Where(o => o.S.Kind == 'P' || o.Moved).Select(o => o.S).ToList();
        for (var k = 1; k < moving.Count; k++)
        {
            var dt = moving[k].Ms - moving[k - 1].Ms;
            var dx = moving[k].X - moving[k - 1].X;
            if (dt > stallMs && dx > 0) stalls.Add(new(k, moving[k - 1].Ms, moving[k].Ms, dx / dt));
        }
        return stalls;
    }

    public override string ToString() =>
        string.Join(" ", Samples.Select(s => FormattableString.Invariant($"{s.Kind}{s.Ms:0.#}:{s.X:0.#},{s.Y:0.#}#{s.Id}")));

    public void Dispose()
    {
        _root.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerPressedEvent, _pressed);
        _root.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, _moved);
        _root.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent, _released);
    }
}
#endif
