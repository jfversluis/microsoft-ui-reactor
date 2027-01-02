#if WINDOWS
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using MauiCarouselView = Microsoft.Maui.Controls.CarouselView;
using WDependencyObject = Microsoft.UI.Xaml.DependencyObject;
using WScrollViewer = Microsoft.UI.Xaml.Controls.ScrollViewer;
using WTextBlock = Microsoft.UI.Xaml.Controls.TextBlock;
using InjectedTouch = global::Windows.UI.Input.Preview.Injection.InjectedInputTouchInfo;

namespace Reactor.Maui.DeviceTests;

/// <summary>The WinUI visual tree below an element, breadth first (spec 908, 4g).</summary>
internal static class WinUITree
{
    /// <summary>
    /// A rectangle in <paramref name="element"/>'s space mapped into <paramref name="to"/>'s (null: the window's content),
    /// as the box around its four mapped corners. A right-to-left element's transform mirrors (its origin is its top-right
    /// corner), and a box from the corners holds whatever the transform is.
    /// </summary>
    internal static global::Windows.Foundation.Rect Bounds(Microsoft.UI.Xaml.UIElement element, global::Windows.Foundation.Rect rect, Microsoft.UI.Xaml.UIElement? to = null)
    {
        var transform = element.TransformToVisual(to);
        var corners = new[]
        {
            transform.TransformPoint(new global::Windows.Foundation.Point(rect.Left, rect.Top)),
            transform.TransformPoint(new global::Windows.Foundation.Point(rect.Right, rect.Top)),
            transform.TransformPoint(new global::Windows.Foundation.Point(rect.Left, rect.Bottom)),
            transform.TransformPoint(new global::Windows.Foundation.Point(rect.Right, rect.Bottom)),
        };
        double left = corners.Min(p => p.X), top = corners.Min(p => p.Y), right = corners.Max(p => p.X), bottom = corners.Max(p => p.Y);
        return new global::Windows.Foundation.Rect(left, top, right - left, bottom - top);
    }

    internal static global::Windows.Foundation.Rect Bounds(Microsoft.UI.Xaml.FrameworkElement element, Microsoft.UI.Xaml.UIElement? to = null) =>
        Bounds(element, new global::Windows.Foundation.Rect(0, 0, element.ActualWidth, element.ActualHeight), to);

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
    public const string Input = "InputInjector touch (a real direct manipulation of the list's scroll viewer, spec 908 W54)";

    public static readonly string[] AccessibilityActions = [];

    internal sealed class Motion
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
        // The item container whose centre is nearest the viewport's, and the text it shows: the container is the item's slot
        // (the label in it may be narrower and placed anywhere in it; at a looping list's 8-DIP offset resolution a left-
        // aligned label 4–8 DIPs off put the next item's text nearer the centre: W74, 10 of 50 steps). The port reads the
        // list's index for the container; this reads what the container shows.
        if (WinUITree.Walk((WDependencyObject)carousel.Handler!.PlatformView!).OfType<Microsoft.UI.Xaml.Controls.ListViewBase>().FirstOrDefault()?.ItemsPanelRoot is { } panel)
        {
            var slot = panel.Children.OfType<Microsoft.UI.Xaml.Controls.ListViewItem>()
                .Where(item => item.ActualWidth > 0 && item.Visibility == Microsoft.UI.Xaml.Visibility.Visible)
                .Select(item => (Item: item, Left: item.TransformToVisual(s).TransformPoint(default).X))
                .Where(x => x.Left + x.Item.ActualWidth > 0 && x.Left < s.ViewportWidth)
                .OrderBy(x => Math.Abs(x.Left + x.Item.ActualWidth / 2 - center))
                .Select(x => x.Item)
                .FirstOrDefault();
            if (slot is not null)
                return string.Join("/", WinUITree.Walk(slot).OfType<WTextBlock>().Where(t => t.ActualWidth > 0).Select(t => t.Text ?? "")) is { Length: > 0 } text ? text : "-";
        }
        // Only the items' text: once the pointer has been over the list (a real click nearby), the scroll bars show,
        // and their arrow glyphs are text blocks too.
        var bars = WinUITree.Walk(s).OfType<Microsoft.UI.Xaml.Controls.Primitives.ScrollBar>().SelectMany(b => WinUITree.Walk(b)).ToHashSet();
        return WinUITree.Walk(s).OfType<WTextBlock>()
            .Where(t => t.ActualWidth > 0 && !bars.Contains(t))
            .Select(t => (Text: t.Text, Mid: t.TransformToVisual(s).TransformPoint(default).X + t.ActualWidth / 2))
            .OrderBy(x => Math.Abs(x.Mid - center))
            .Select(x => x.Text ?? "")
            .FirstOrDefault() ?? "-";
    }

    /// <summary>Diagnostic: the containers in view, by the list's index for each, their data and their text.</summary>
    public static string CellsInView(MauiCarouselView carousel)
    {
        var s = Scroller(carousel);
        var list = WinUITree.Walk((WDependencyObject)carousel.Handler!.PlatformView!).OfType<Microsoft.UI.Xaml.Controls.ListViewBase>().FirstOrDefault();
        if (list?.ItemsPanelRoot is not { } panel) return "no panel";
        var center = s.ViewportWidth / 2;
        return string.Join("; ", panel.Children.OfType<Microsoft.UI.Xaml.Controls.ListViewItem>()
            .Select(item => (Item: item, Left: item.TransformToVisual(s).TransformPoint(default).X))
            .Select(x =>
            {
                var texts = string.Join("/", WinUITree.Walk(x.Item).OfType<WTextBlock>().Where(t => t.ActualWidth > 0)
                    .Select(t => $"{t.Text}@{t.TransformToVisual(s).TransformPoint(default).X + t.ActualWidth / 2 - center:0.#}"));
                return $"#{list.IndexFromContainer(x.Item)} at {x.Left:0.#} w {x.Item.ActualWidth:0.#} {x.Item.Visibility} op {x.Item.Opacity} texts {texts}";
            })) + " | near the centre: " + string.Join("; ", WinUITree.Walk(s).OfType<WTextBlock>().Where(t => t.ActualWidth > 0)
                .Select(t => (Text: t, Mid: t.TransformToVisual(s).TransformPoint(default).X + t.ActualWidth / 2 - center))
                .Where(x => Math.Abs(x.Mid) < 60)
                .Select(x =>
                {
                    WDependencyObject? p = x.Text;
                    var chain = new List<string>();
                    while (p is not null && p != s && chain.Count < 12)
                    {
                        p = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(p);
                        if (p is Microsoft.UI.Xaml.Controls.ListViewItem lvi) { chain.Add($"LVI#{list.IndexFromContainer(lvi)}"); break; }
                        if (p is Microsoft.UI.Xaml.UIElement u && (u.Visibility != Microsoft.UI.Xaml.Visibility.Visible || u.Opacity < 1)) chain.Add($"{p.GetType().Name}({u.Visibility},{u.Opacity})");
                    }
                    return $"{x.Text.Text}@{x.Mid:0.#} [{string.Join(">", chain)}]";
                }));
    }

    public static string Describe(IView carousel)
    {
        var root = carousel.Handler?.PlatformView as WDependencyObject;
        if (root is null) return "no platform view";
        return root.GetType().FullName + ": " + string.Join("; ", WinUITree.Walk(root).OfType<WScrollViewer>().Select(s =>
            $"{s.GetType().Name} viewport {s.ViewportWidth:0}x{s.ViewportHeight:0} extent {s.ExtentWidth:0} snap {s.HorizontalSnapPointsType}"));
    }

    /// <summary>
    /// Spec 908 §5.7: an InputInjector touch drag across the carousel's centre (a real direct manipulation, W54). With a hold's
    /// work, the contact is re-injected at the end point while the work runs, and the drag fails if the manipulation closed
    /// before or during it (the work must run under a held finger); the release then carries no velocity.
    /// </summary>
    public static async Task Drag(MauiCarouselView carousel, Fixtures.Drag drag, Action<string> mark, Func<Task>? duringHold, bool allowSimulated = false)
    {
        _ = allowSimulated;
        var s = Scroller(carousel);
        var motion = s_motion.GetValue(s, Track);
        var element = (Microsoft.UI.Xaml.FrameworkElement)carousel.Handler!.PlatformView!;
        var injector = global::Windows.UI.Input.Preview.Injection.InputInjector.TryCreate() ?? throw new CheckFailedException("InputInjector.TryCreate returned null");
        await WinNative.RequireFront(WinInput.WindowOf(element), "touch input");
        var y = element.ActualHeight / 2;
        // Across the centre, or from the far edge when the drag is longer than the carousel (a long fling's contact must
        // start on it; it may leave it on the way).
        var startX = Math.Abs(drag.Dx) <= element.ActualWidth - 20 ? element.ActualWidth / 2 - drag.Dx / 2 : drag.Dx < 0 ? element.ActualWidth - 10 : 10;
        var from = new Point(startX, y);
        var to = new Point(startX + drag.Dx, y);
        if (TouchInjector.Available(out _))
        {
            await DragViaInjector(element, s, () => motion.Manipulating, from, to, y, drag, mark, duringHold);
            return;
        }
        Volatile.Write(ref s_liftGesture, null);
        const global::Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions Contact =
            global::Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.InRange | global::Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.InContact;
        global::Windows.UI.Input.Preview.Injection.InjectedInputTouchInfo Info(Point local, global::Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions options)
        {
            var p = WinInput.ScreenPoint(element, local);
            return new()
            {
                Contact = new global::Windows.UI.Input.Preview.Injection.InjectedInputRectangle { Left = 2, Right = 2, Top = 2, Bottom = 2 },
                PointerInfo = new global::Windows.UI.Input.Preview.Injection.InjectedInputPointerInfo
                {
                    PointerId = 1,
                    PointerOptions = options,
                    PixelLocation = new global::Windows.UI.Input.Preview.Injection.InjectedInputPoint { PositionX = p.X, PositionY = p.Y },
                },
                Pressure = 1.0,
                TouchParameters = global::Windows.UI.Input.Preview.Injection.InjectedInputTouchParameters.Pressure | global::Windows.UI.Input.Preview.Injection.InjectedInputTouchParameters.Contact,
            };
        }
        injector.InitializeTouchInjection(global::Windows.UI.Input.Preview.Injection.InjectedInputVisualizationMode.None);
        var lifted = false;
        try
        {
            var steps = Math.Max(4, drag.MoveMs / 16);
            var stepMs = Math.Max(1, drag.MoveMs / steps);
            // The move's frames, computed on this thread (the element's place now), are injected from a thread of their own,
            // each stepMs after the one before, as WinTouch.Drag's are (PR #37): a UI-thread stall no longer stretches the
            // move into a slower or lifted one, and a gap the injector itself suffered fails as the driver's premise, not as
            // the carousel's behaviour (the flake ledger: CarouselView_Fling's "the resting item, once: got 0").
            var moves = Enumerable.Range(1, steps)
                .Select(i => Info(new Point(from.X + (to.X - from.X) * i / steps, y), global::Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.Update | Contact))
                .ToArray();
            var down = Info(from, global::Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.PointerDown | Contact | global::Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.New);
            mark("finger down");
            var xs = Enumerable.Range(0, steps + 1).Select(i => from.X + (to.X - from.X) * i / steps).ToArray();
            // A swipe or fling without a hold is released by the injector, one step after its last move and inside its gap
            // check: released from a UI-thread continuation, a stall there rested the finger at the end and the release
            // carried no velocity (the likely CarouselView_Fling mechanism, "the resting item, once: got 0"; PR #38 review).
            var releaseByInjector = drag.HoldMs <= 0 && duringHold is null;
            InjectedTouch? up = releaseByInjector ? Info(to, global::Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.PointerUp) : null;
            var (moveGapMs, times) = await Task.Run(() => InjectMoves(injector, down, moves, stepMs, up));
            lifted = releaseByInjector;
            LastFrames = [.. times.Select((time, i) => (time, xs[i]))];
            mark($"moved: manipulating {motion.Manipulating}, frames at most {moveGapMs:0} ms apart");
            if (moveGapMs >= WinTouch.MaxGapMs)
                throw new CheckFailedException($"the touch driver's premise: its {(releaseByInjector ? "move and release" : "move")} frames were {moveGapMs:0} ms apart (at most {WinTouch.MaxGapMs:0})");
            if (releaseByInjector)
            {
                mark($"finger up at offset {s.HorizontalOffset:0.#}");
                await Task.Delay(30);
                return;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // The frames after the move come from this (UI) thread: the first of them 300 ms or more after the last move is a
            // driver's gap (a stall here), and the hold's largest gap is recorded.
            var lastFrameAt = times[^1];
            var firstAfterMove = true;
            var holdMaxGapMs = 0.0;
            void HoldFrame(global::Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions options)
            {
                var gap = global::System.Diagnostics.Stopwatch.GetElapsedTime(lastFrameAt).TotalMilliseconds;
                if (firstAfterMove && gap >= WinTouch.MaxGapMs)
                    throw new CheckFailedException($"the touch driver's premise: its first frame after the move came {gap:0} ms after the last move (at most {WinTouch.MaxGapMs:0})");
                firstAfterMove = false;
                holdMaxGapMs = Math.Max(holdMaxGapMs, gap);
                injector.InjectTouchInput([Info(to, options)]);
                lastFrameAt = global::System.Diagnostics.Stopwatch.GetTimestamp();
            }
            // Bounded (PR #35's review, L1): the hold ends after its deadline whatever its condition, and stops if the window
            // leaves the front (the contact would land on whatever is there).
            var holdDeadline = global::System.Diagnostics.Stopwatch.StartNew();
            async Task Held(Func<bool> until)
            {
                while (!until())
                {
                    if (holdDeadline.ElapsedMilliseconds > 10_000) throw new CheckFailedException("the touch's hold passed its 10 s deadline");
                    await WinNative.RequireFront(WinInput.WindowOf(element), "touch input (held)");
                    await Task.Delay(16);
                    HoldFrame(global::Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.Update | Contact);
                }
            }
            if (duringHold is not null)
            {
                // The content follows the contact a few frames behind: held until it stands still under the finger, so the
                // hold's work sees a carousel that only its own effect could move.
                var still = 0;
                var last = s.HorizontalOffset;
                await Held(() =>
                {
                    still = Math.Abs(s.HorizontalOffset - last) < 0.5 ? still + 1 : 0;
                    last = s.HorizontalOffset;
                    return still >= 4 || clock.ElapsedMilliseconds > 600;
                });
                if (!motion.Manipulating) throw new CheckFailedException("the touch's manipulation closed before the hold's work: that work wouldn't run under a held finger");
                var work = duringHold();
                await Held(() => work.IsCompleted);
                await work;
                if (!motion.Manipulating) throw new CheckFailedException($"the touch's manipulation closed during the hold's work (hold {drag.HoldMs} ms)");
                mark("hold work done under the finger");
            }
            await Held(() => clock.ElapsedMilliseconds >= drag.HoldMs);
            HoldFrame(global::Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.PointerUp);
            lifted = true;
            Volatile.Write(ref s_liftAt, global::System.Diagnostics.Stopwatch.GetTimestamp());
            mark($"finger up at offset {s.HorizontalOffset:0.#}; the hold's frames at most {holdMaxGapMs:0} ms apart");
            await Task.Delay(30);
        }
        finally
        {
            // A failure mid-gesture lifts the contact before injection ends (no contact left down for the next fixture).
            if (!lifted)
            {
                try
                {
                    injector.InjectTouchInput([Info(to, global::Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.PointerUp | global::Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.Canceled)]);
                }
                catch (Exception)
                {
                }
            }
            injector.UninitializeTouchInjection();
        }
    }

    /// <summary>
    /// <see cref="Drag"/> through the injector's own process (the flake ledger, round 3): its press, moves, hold and
    /// release keep their pace whatever this app's collector does; the hold's work runs here, under the held contact.
    /// </summary>
    private static async Task DragViaInjector(Microsoft.UI.Xaml.FrameworkElement element, WScrollViewer s, Func<bool> manipulating, Point from, Point to,
        double y, Fixtures.Drag drag, Action<string> mark, Func<Task>? duringHold)
    {
        var steps = Math.Max(4, drag.MoveMs / 16);
        var stepMs = Math.Max(1, drag.MoveMs / steps);
        var xs = Enumerable.Range(0, steps + 1).Select(i => from.X + (to.X - from.X) * i / steps).ToArray();
        var frames = xs.Select(x => new[] { WinInput.ScreenPoint(element, new Point(x, y)) }).ToList();
        // A swipe or fling without a hold is released by the injector one step after its last move (PR #38 review).
        var keep = drag.HoldMs > 0 || duringHold is not null;
        mark("finger down");
        var gesture = TouchInjector.Start(frames, stepMs, keep, WinInput.WindowOf(element));
        Volatile.Write(ref s_liftGesture, gesture);
        var released = false;
        try
        {
            var (moveGapMs, times) = await gesture.Moved();
            LastFrames = [.. times.Select((time, i) => (time, xs[i]))];
            mark($"moved: manipulating {manipulating()}, frames at most {moveGapMs:0} ms apart (the injector's process)");
            if (moveGapMs >= WinTouch.MaxGapMs)
                throw new CheckFailedException($"the touch driver's premise: its move frames were {moveGapMs:0} ms apart (at most {WinTouch.MaxGapMs:0}; the injector's process)");
            if (!keep)
            {
                var (gapMs, upAt) = await gesture.Released();
                released = true;
                Volatile.Write(ref s_liftAt, upAt);
                if (gapMs >= WinTouch.MaxGapMs)
                    throw new CheckFailedException($"the touch driver's premise: its move and release frames were {gapMs:0} ms apart (at most {WinTouch.MaxGapMs:0}; the injector's process)");
                mark($"finger up at offset {s.HorizontalOffset:0.#}");
                await Task.Delay(30);
                return;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // Bounded (PR #35's review, L1): the hold ends after its deadline whatever its condition, and stops if the window
            // leaves the front (the contact would land on whatever is there). The injector repeats the last frame meanwhile.
            var holdDeadline = System.Diagnostics.Stopwatch.StartNew();
            async Task Held(Func<bool> until)
            {
                while (!until())
                {
                    if (holdDeadline.ElapsedMilliseconds > 10_000) throw new CheckFailedException("the touch's hold passed its 10 s deadline");
                    await WinNative.RequireFront(WinInput.WindowOf(element), "touch input (held)");
                    await Task.Delay(16);
                }
            }
            if (duringHold is not null)
            {
                var still = 0;
                var last = s.HorizontalOffset;
                await Held(() =>
                {
                    still = Math.Abs(s.HorizontalOffset - last) < 0.5 ? still + 1 : 0;
                    last = s.HorizontalOffset;
                    return still >= 4 || clock.ElapsedMilliseconds > 600;
                });
                if (!manipulating()) throw new CheckFailedException("the touch's manipulation closed before the hold's work: that work wouldn't run under a held finger");
                var work = duringHold();
                await Held(() => work.IsCompleted);
                await work;
                if (!manipulating()) throw new CheckFailedException($"the touch's manipulation closed during the hold's work (hold {drag.HoldMs} ms)");
                mark("hold work done under the finger");
            }
            await Held(() => clock.ElapsedMilliseconds >= drag.HoldMs);
            gesture.Up();
            var (holdGapMs, liftAt) = await gesture.Released();
            released = true;
            Volatile.Write(ref s_liftAt, liftAt);
            mark($"finger up at offset {s.HorizontalOffset:0.#}; the gesture's frames at most {holdGapMs:0} ms apart (the injector's process)");
            if (holdGapMs >= WinTouch.MaxGapMs)
                throw new CheckFailedException($"the touch driver's premise: its frames were {holdGapMs:0} ms apart (at most {WinTouch.MaxGapMs:0}; the injector's process)");
            await Task.Delay(30);
        }
        finally
        {
            // A failure mid-gesture lifts the contact (no contact left down for the next fixture).
            if (!released)
            {
                if (keep) gesture.Up();
                try
                {
                    await gesture.Released().WaitAsync(TimeSpan.FromSeconds(5));
                }
                catch (Exception)
                {
                }
            }
        }
    }

    /// <summary>
    /// The last <see cref="Drag"/>'s press and move frames: each one's <see cref="global::System.Diagnostics.Stopwatch"/>
    /// timestamp and the finger's X in the carousel, in DIPs. A frame-by-frame oracle bounds the content's step between
    /// two rendered frames by the finger's own movement between them: the moves go on through a UI-thread stall, and the
    /// direct manipulation moves the content on the compositor, so the first frame after the stall shows all of it.
    /// </summary>
    internal static (long Time, double X)[] LastFrames { get; private set; } = [];

    private static long s_liftAt;
    private static TouchInjector.Gesture? s_liftGesture;

    /// <summary>
    /// The <see cref="global::System.Diagnostics.Stopwatch"/> timestamp of the last drag's release: while the injector's
    /// gesture is the current one, the release time it wrote to the shared state as it lifted the contact (PR #43 review,
    /// M6: the reply reaches this app's UI thread later, and frames in between aren't under the finger); otherwise the one
    /// recorded from the reply, or by the in-process injecting thread.
    /// </summary>
    internal static long LastLiftAt => Volatile.Read(ref s_liftGesture) is { UpAt: > 0 and var up } ? up : Volatile.Read(ref s_liftAt);

    /// <summary>The finger's X at <paramref name="time"/>: the last frame injected at or before it (the press's before any).</summary>
    internal static double FingerAt(long time)
    {
        var frames = LastFrames;
        if (frames.Length == 0) return double.NaN;
        var at = frames[0].X;
        foreach (var (t, x) in frames)
        {
            if (t > time) break;
            at = x;
        }
        return at;
    }

    /// <summary>The press, then the move's frames, each <paramref name="stepMs"/> after the one before; the largest gap and each frame's time.</summary>
    private static (double MaxGap, long[] Times) InjectMoves(global::Windows.UI.Input.Preview.Injection.InputInjector injector,
        global::Windows.UI.Input.Preview.Injection.InjectedInputTouchInfo down,
        global::Windows.UI.Input.Preview.Injection.InjectedInputTouchInfo[] moves, int stepMs, InjectedTouch? up)
    {
        // As in WinTouch: a blocking collection would suspend this thread too; any collection the region needs runs before
        // the press (a first version pressed first, and the region's collection, 330–660 ms with a 655,360-item loop's
        // heap, landed between the press and the first move).
        var noCollection = false;
        try
        {
            noCollection = GC.TryStartNoGCRegion(64L * 1024 * 1024);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentOutOfRangeException)
        {
        }
        try
        {
            var times = new long[moves.Length + 1];
            injector.InjectTouchInput([down]);
            var downAt = times[0] = global::System.Diagnostics.Stopwatch.GetTimestamp();
            var maxGap = 0.0;
            var previous = 0.0;
            for (var i = 0; i < moves.Length; i++)
            {
                while (global::System.Diagnostics.Stopwatch.GetElapsedTime(downAt).TotalMilliseconds - previous < stepMs) Thread.Sleep(1);
                var now = global::System.Diagnostics.Stopwatch.GetElapsedTime(downAt).TotalMilliseconds;
                maxGap = Math.Max(maxGap, now - previous);
                previous = now;
                injector.InjectTouchInput([moves[i]]);
                times[i + 1] = global::System.Diagnostics.Stopwatch.GetTimestamp();
            }
            if (up is { } release)
            {
                while (global::System.Diagnostics.Stopwatch.GetElapsedTime(downAt).TotalMilliseconds - previous < stepMs) Thread.Sleep(1);
                maxGap = Math.Max(maxGap, global::System.Diagnostics.Stopwatch.GetElapsedTime(downAt).TotalMilliseconds - previous);
                injector.InjectTouchInput([release]);
                Volatile.Write(ref s_liftAt, global::System.Diagnostics.Stopwatch.GetTimestamp());
            }
            return (maxGap, times);
        }
        finally
        {
            if (noCollection && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
        }
    }

    public static Task EnableAccessibilityRuntime() => Task.CompletedTask;

    /// <summary>Spec 908 §5.7 (W55.4, W60.20): UI Automation's ScrollItem.ScrollIntoView on the peeking neighbour.</summary>
    public static string Accessibility(MauiCarouselView carousel, string action)
    {
        var list = (Microsoft.UI.Xaml.Controls.ListViewBase)carousel.Handler!.PlatformView!;
        var peer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(list)
            ?? throw new CheckFailedException("the list has no automation peer");
        var children = peer.GetChildren() ?? throw new CheckFailedException("the list's peer has no children");
        var shown = carousel is Microsoft.UI.Reactor.Maui.Handlers.ReactorCarouselView reactor && reactor.Controller.Port?.Sample() is { } sample ? sample.Shown : 0;
        var next = children[Math.Min(shown + 1, children.Count - 1)];
        var provider = next.GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.ScrollItem) as Microsoft.UI.Xaml.Automation.Provider.IScrollItemProvider
            ?? throw new CheckFailedException($"the next item's peer '{next.GetName()}' has no ScrollItem pattern");
        provider.ScrollIntoView();
        return $"UIA ScrollItem.ScrollIntoView on '{next.GetName()}' ({action})";
    }

    public static string IndicatorState(IndicatorView indicator) =>
        indicator.Handler?.PlatformView?.GetType().FullName ?? "no platform view";

    /// <summary>
    /// A real click (SendInput, spec 908 WI1) on MAUI's Windows indicator dot for <paramref name="page"/>: the dot's
    /// PointerPressed sets the position. Started here and finished within the caller's settle (about 90 ms).
    /// </summary>
    public static string TapIndicator(IndicatorView indicator, int page)
    {
        var root = indicator.Handler?.PlatformView as WDependencyObject ?? throw new CheckFailedException("the indicator has no platform view");
        var dot = WinUITree.Walk(root).OfType<Microsoft.UI.Xaml.Shapes.Shape>().FirstOrDefault(s => s.Tag is int tag && tag == page)
            ?? throw new CheckFailedException($"no indicator dot tagged {page}: {string.Join(",", WinUITree.Walk(root).OfType<Microsoft.UI.Xaml.Shapes.Shape>().Select(s => s.Tag))}");
        async void Click()
        {
            try
            {
                await WinInput.Click(dot);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"#   the indicator click failed: {ex.GetType().Name}: {ex.Message}");
            }
        }
        Click();
        return "windows SendInput click on the dot";
    }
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
    private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    /// <summary>Whether the foreground window is one of this process's (where injected keys go).</summary>
    internal static bool ForegroundIsOurs()
    {
        var front = GetForegroundWindow();
        return front != 0 && GetWindowThreadProcessId(front, out var pid) != 0 && pid == (uint)Environment.ProcessId;
    }

    /// <summary>
    /// Brings <paramref name="hwnd"/> to the front and confirms it is there before any input is injected (PR #29 L11):
    /// SendInput goes to whatever window is in front, so input is never sent while another window is. Not in front, the
    /// check is skipped (a gate run fails an uninventoried skip).
    /// </summary>
    internal static async Task RequireFront(nint hwnd, string what)
    {
        if (GetForegroundWindow() != hwnd) SetForegroundWindow(hwnd);
        for (var i = 0; i < 50 && GetForegroundWindow() != hwnd; i++) await Task.Delay(20);
        if (GetForegroundWindow() != hwnd)
            throw new SkipException($"the test window isn't in the foreground (0x{GetForegroundWindow():X} is); {what} not injected");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint param, nint value, uint winIni);

    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private static int? s_originalLightTheme;

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern nint SendMessageTimeout(nint hwnd, uint msg, nint wParam, string lParam, uint flags, uint timeout, out nint result);

    /// <summary>The user's app theme (AppsUseLightTheme), then WM_SETTINGCHANGE "ImmersiveColorSet", as Settings sends it.</summary>
    internal static void SetAppsUseLightTheme(bool light)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Personalize);
        s_originalLightTheme ??= key.GetValue("AppsUseLightTheme") is int value ? value : 1;
        key.SetValue("AppsUseLightTheme", light ? 1 : 0, Microsoft.Win32.RegistryValueKind.DWord);
        SendMessageTimeout(0xFFFF, 0x001A, 0, "ImmersiveColorSet", 0x2, 2000, out _);
    }

    /// <summary>Puts back the app theme the run found, if a fixture changed it.</summary>
    internal static void RestoreAppsUseLightTheme()
    {
        if (s_originalLightTheme is not { } original) return;
        SetAppsUseLightTheme(original != 0);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint obj);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool BitBlt(nint dest, int x, int y, int width, int height, nint source, int sx, int sy, uint rop);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize; public int biWidth; public int biHeight; public ushort biPlanes; public ushort biBitCount;
        public uint biCompression; public uint biSizeImage; public int biXPelsPerMeter; public int biYPelsPerMeter;
        public uint biClrUsed; public uint biClrImportant;
    }

    /// <summary>The desktop's composed pixels (BGRA, top-down) of a screen rectangle: BitBlt from the screen DC.</summary>
    internal static byte[] CaptureScreen(int x, int y, int width, int height)
    {
        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, width, height);
        var old = SelectObject(memory, bitmap);
        try
        {
            if (!BitBlt(memory, 0, 0, width, height, screen, x, y, 0x00CC0020 | 0x40000000)) throw new CheckFailedException("BitBlt from the screen failed");
            SelectObject(memory, old);
            var info = new BITMAPINFOHEADER
            {
                biSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = width, biHeight = -height, biPlanes = 1, biBitCount = 32,
            };
            var bits = new byte[width * height * 4];
            if (GetDIBits(memory, bitmap, 0, (uint)height, bits, ref info, 0) == 0) throw new CheckFailedException("GetDIBits failed");
            return bits;
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    private static bool? s_originalClientAreaAnimation;

    /// <summary>
    /// The user's "Animation effects" (SPI_SETCLIENTAREAANIMATION), updated and broadcast. The value the run found is
    /// kept the first time, and <see cref="RestoreClientAreaAnimation"/> puts it back (PR #29 L12).
    /// </summary>
    internal static bool SetClientAreaAnimation(bool on)
    {
        s_originalClientAreaAnimation ??= ClientAreaAnimation();
        return SystemParametersInfo(0x1043, 0, on ? 1 : 0, 0x1 | 0x2);
    }

    /// <summary>Puts back the "Animation effects" the run found, if a fixture changed it; what was restored, or null.</summary>
    internal static bool? RestoreClientAreaAnimation()
    {
        if (s_originalClientAreaAnimation is not { } original) return null;
        SystemParametersInfo(0x1043, 0, original ? 1 : 0, 0x1 | 0x2);
        return original;
    }

    /// <summary>SPI_GETCLIENTAREAANIMATION: the user's "Animation effects" as the system holds it.</summary>
    internal static bool? ClientAreaAnimation()
    {
        var value = System.Runtime.InteropServices.Marshal.AllocHGlobal(4);
        try
        {
            System.Runtime.InteropServices.Marshal.WriteInt32(value, -1);
            if (!SystemParametersInfo(0x1042, 0, value, 0)) return null;
            return System.Runtime.InteropServices.Marshal.ReadInt32(value) != 0;
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(value);
        }
    }

    /// <summary>The Personalize key's AppsUseLightTheme as the registry holds it.</summary>
    internal static int? AppsUseLightTheme()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Personalize);
        return key?.GetValue("AppsUseLightTheme") as int?;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(nint hwnd);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct WINDOWINFO
    {
        public uint cbSize; public RECT rcWindow; public RECT rcClient; public uint dwStyle; public uint dwExStyle; public uint dwWindowStatus;
        public uint cxWindowBorders; public uint cyWindowBorders; public ushort atomWindowType; public ushort wCreatorVersion;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowInfo(nint hwnd, ref WINDOWINFO info);

    /// <summary>
    /// A point in the window's client area, physical left-to-right pixels (as XAML's coordinates scaled), to the screen.
    /// Not user32's ClientToScreen: MAUI mirrors a right-to-left window's layout (WS_EX_LAYOUTRTL), which mirrors client
    /// coordinates, while XAML's stay physical (W42). The client rectangle in screen coordinates isn't mirrored.
    /// </summary>
    internal static bool ClientToScreen(nint hwnd, ref POINT point)
    {
        var info = new WINDOWINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<WINDOWINFO>() };
        if (!GetWindowInfo(hwnd, ref info)) return false;
        point.X += info.rcClient.Left;
        point.Y += info.rcClient.Top;
        return true;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern int GetSystemMetrics(int index);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern uint GetDpiForWindow(nint hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint WindowFromPoint(POINT point);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern nint GetWindowLongPtr(nint hwnd, int index);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint GetAncestor(nint hwnd, uint flags);

    /// <summary>
    /// Whether the screen shows the element's whole box: its four corners (inset 2 px) are on the screen and the
    /// app's window is the one there (a window taller than the runner's screen lays rows out below its bottom, and the
    /// runner's console can cover the window's lower part).
    /// </summary>
    internal static bool ShowsWhole(Microsoft.UI.Xaml.FrameworkElement element, global::Windows.Foundation.Rect? box = null)
    {
        if (element.XamlRoot is not { } root) return false;
        var hwnd = WinInput.WindowOf(element);
        var scale = root.RasterizationScale;
        var b = box ?? WinUITree.Bounds(element);
        if (b.Width <= 4 || b.Height <= 4) return false;
        foreach (var (x, y) in new[] { (b.Left + 2, b.Top + 2), (b.Right - 2, b.Top + 2), (b.Left + 2, b.Bottom - 2), (b.Right - 2, b.Bottom - 2) })
        {
            var p = new POINT { X = (int)Math.Round(x * scale), Y = (int)Math.Round(y * scale) };
            ClientToScreen(hwnd, ref p);
            if (p.X < 0 || p.Y < 0 || p.X >= GetSystemMetrics(0) || p.Y >= GetSystemMetrics(1)) return false;
            if (GetAncestor(WindowFromPoint(p), 2) != hwnd) return false;
        }
        return true;
    }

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
        // Keys and buttons go to the window in front: never sent unless it is this app's (PR #29 L11). A plain move (the
        // pointer parked away from the window) is sent anywhere.
        const uint moveOnly = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK;
        if (inputs.Any(i => i.type == INPUT_KEYBOARD || i.type == INPUT_MOUSE && (i.u.mi.dwFlags & ~moveOnly) != 0) && !ForegroundIsOurs())
            throw new SkipException($"no window of the test app is in the foreground (0x{GetForegroundWindow():X} is); input not injected");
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

/// <summary>
/// Real input into the app's own window on Windows (spec 908 WI1, G-7): SendInput moves, clicks, drags, wheels and keys,
/// at points given in an element's DIPs. The window is brought to the foreground and confirmed there first (else the check
/// is skipped, L11); an input that isn't inserted fails the check, never passes silently.
/// </summary>
internal static class WinInput
{
    internal const uint MOUSEEVENTF_RIGHTDOWN = 0x8, MOUSEEVENTF_RIGHTUP = 0x10, MOUSEEVENTF_WHEEL = 0x800;

    /// <summary>The screen pixel of <paramref name="local"/> (DIPs in <paramref name="element"/>).</summary>
    internal static WinNative.POINT ScreenPoint(Microsoft.UI.Xaml.UIElement element, Point local)
    {
        var root = element.XamlRoot ?? throw new CheckFailedException("the element isn't in a XAML root");
        var window = WindowOf(element);
        var at = element.TransformToVisual(null).TransformPoint(new global::Windows.Foundation.Point(local.X, local.Y));
        var point = new WinNative.POINT { X = (int)Math.Round(at.X * root.RasterizationScale), Y = (int)Math.Round(at.Y * root.RasterizationScale) };
        WinNative.ClientToScreen(window, ref point);
        return point;
    }

    internal static nint WindowOf(Microsoft.UI.Xaml.UIElement element)
    {
        foreach (var w in Application.Current?.Windows ?? [])
            if (w.Handler?.PlatformView is Microsoft.UI.Xaml.Window native && ReferenceEquals(native.Content?.XamlRoot, element.XamlRoot))
                return WinRT.Interop.WindowNative.GetWindowHandle(native);
        throw new CheckFailedException("no window holds the element");
    }

    private static Task Foreground(Microsoft.UI.Xaml.UIElement element) => WinNative.RequireFront(WindowOf(element), "pointer input");

    // Keys go to the focused element of the window in front: it must be this app's (PR #29 L11).
    private static void RequireOwnFront(string what)
    {
        if (!WinNative.ForegroundIsOurs())
            throw new SkipException($"no window of the test app is in the foreground (0x{WinNative.GetForegroundWindow():X} is); {what} not injected");
    }

    private static void Sent((uint Sent, int Error) result, int expected, string what)
    {
        if (result.Sent != expected) throw new CheckFailedException($"SendInput inserted {result.Sent} of {expected} for {what} (error {result.Error})");
    }

    /// <summary>A left click at <paramref name="local"/> (default: the element's center).</summary>
    internal static async Task Click(Microsoft.UI.Xaml.FrameworkElement element, Point? local = null, bool right = false)
    {
        await Foreground(element);
        var p = ScreenPoint(element, local ?? new Point(element.ActualWidth / 2, element.ActualHeight / 2));
        Sent(WinNative.Send(WinNative.MoveTo(p.X, p.Y)), 1, "a move");
        await Task.Delay(30);
        var (down, up) = right ? (MOUSEEVENTF_RIGHTDOWN, MOUSEEVENTF_RIGHTUP) : (WinNative.MOUSEEVENTF_LEFTDOWN, WinNative.MOUSEEVENTF_LEFTUP);
        Sent(WinNative.Send(WinNative.Mouse(down)), 1, "a button down");
        await Task.Delay(30);
        Sent(WinNative.Send(WinNative.Mouse(up)), 1, "a button up");
        await Task.Delay(30);
    }

    /// <summary>A left-button drag from <paramref name="from"/> to <paramref name="to"/> (DIPs in the element), in steps.</summary>
    internal static async Task Drag(Microsoft.UI.Xaml.UIElement element, Point from, Point to, int steps = 12, int stepMs = 16, int holdBeforeUpMs = 0, int holdBeforeMoveMs = 0, int stallAtStep = 0, int stallMs = 0)
    {
        await Foreground(element);
        var a = ScreenPoint(element, from);
        Sent(WinNative.Send(WinNative.MoveTo(a.X, a.Y)), 1, "a move");
        await Task.Delay(30);
        Sent(WinNative.Send(WinNative.Mouse(WinNative.MOUSEEVENTF_LEFTDOWN)), 1, "a button down");
        if (holdBeforeMoveMs > 0) await Task.Delay(holdBeforeMoveMs);
        for (var i = 1; i <= steps; i++)
        {
            await Task.Delay(stepMs + (i == stallAtStep ? stallMs : 0)); // a deliberate stall: one step late (T5's control)
            var p = ScreenPoint(element, new Point(from.X + (to.X - from.X) * i / steps, from.Y + (to.Y - from.Y) * i / steps));
            Sent(WinNative.Send(WinNative.MoveTo(p.X, p.Y)), 1, "a drag move");
        }
        if (holdBeforeUpMs > 0) await Task.Delay(holdBeforeUpMs);
        Sent(WinNative.Send(WinNative.Mouse(WinNative.MOUSEEVENTF_LEFTUP)), 1, "a button up");
        await Task.Delay(30);
    }

    /// <summary>A left press held for <paramref name="ms"/> at <paramref name="local"/>, then released.</summary>
    internal static async Task Hold(Microsoft.UI.Xaml.UIElement element, Point local, int ms)
    {
        await Press(element, local);
        await Task.Delay(ms);
        Release();
        await Task.Delay(30);
    }

    /// <summary>A move to <paramref name="local"/> and the left button down there (left down until <see cref="Release"/>).</summary>
    internal static async Task Press(Microsoft.UI.Xaml.UIElement element, Point local)
    {
        await MoveTo(element, local);
        Sent(WinNative.Send(WinNative.Mouse(WinNative.MOUSEEVENTF_LEFTDOWN)), 1, "a button down");
    }

    internal static void Release() => Sent(WinNative.Send(WinNative.Mouse(WinNative.MOUSEEVENTF_LEFTUP)), 1, "a button up");

    /// <summary>A pointer move onto <paramref name="local"/> with no button (hover).</summary>
    internal static async Task MoveTo(Microsoft.UI.Xaml.UIElement element, Point local)
    {
        await Foreground(element);
        var p = ScreenPoint(element, local);
        Sent(WinNative.Send(WinNative.MoveTo(p.X, p.Y)), 1, "a move");
        await Task.Delay(30);
    }

    /// <summary>A mouse wheel turn over the element's center; positive scrolls up.</summary>
    internal static async Task Wheel(Microsoft.UI.Xaml.FrameworkElement element, int delta)
    {
        await MoveTo(element, new Point(element.ActualWidth / 2, element.ActualHeight / 2));
        Sent(WinNative.Send(WinNative.Mouse(MOUSEEVENTF_WHEEL, 0, 0) with { u = new() { mi = new() { mouseData = unchecked((uint)delta), dwFlags = MOUSEEVENTF_WHEEL } } }), 1, "a wheel");
        await Task.Delay(30);
    }

    /// <summary>Text typed as Unicode key events (KEYEVENTF_UNICODE), one character at a time, into the focused element.</summary>
    internal static async Task TypeText(string text)
    {
        const uint unicode = 0x4;
        RequireOwnFront("text");
        foreach (var ch in text)
        {
            WinNative.INPUT Char(bool up) => new() { type = WinNative.INPUT_KEYBOARD, u = new() { ki = new() { wScan = ch, dwFlags = unicode | (up ? WinNative.KEYEVENTF_KEYUP : 0) } } };
            Sent(WinNative.Send(Char(false), Char(true)), 2, $"the character '{ch}'");
            await Task.Delay(40);
        }
    }

    /// <summary>Keys pressed and released in order; modifiers held around <paramref name="vk"/>.</summary>
    internal static async Task Key(ushort vk, params ushort[] modifiers)
    {
        RequireOwnFront($"key 0x{vk:X2}");
        var inputs = new List<WinNative.INPUT>();
        foreach (var m in modifiers) inputs.Add(WinNative.Key(m, false));
        inputs.Add(WinNative.Key(vk, false));
        inputs.Add(WinNative.Key(vk, true));
        foreach (var m in modifiers.Reverse()) inputs.Add(WinNative.Key(m, true));
        Sent(WinNative.Send([.. inputs]), inputs.Count, $"key 0x{vk:X2}");
        await Task.Delay(30);
    }
}

/// <summary>
/// The touch injector's own process (tests/Reactor.Maui.DeviceTests.Injector; the flake ledger, round 3). A full
/// collection in this app pauses every managed thread for 300-900 ms, an injecting thread too, and a contact left
/// without a frame for about half a second is lifted: 7 of the last 13 Windows default-suite failures were the touch
/// drivers' own gap check firing during one. From another process the frames keep their pace, as a finger's would;
/// WinUI receives them when its threads run again. REACTOR_TOUCH_INJECTOR=inprocess keeps the in-process injector (the
/// mutant).
/// </summary>
internal static class TouchInjector
{
    private static readonly Lock s_gate = new();
    private static System.Diagnostics.Process? s_process;
    private static System.IO.MemoryMappedFiles.MemoryMappedFile? s_map;
    private static System.IO.MemoryMappedFiles.MemoryMappedViewAccessor? s_state;
    // The current injector process's pending replies: each process has its own, so a dead process's reader fails only its
    // own, never its replacement's (PR #43 verification round 1).
    private sealed class Pending
    {
        public readonly System.Collections.Concurrent.ConcurrentDictionary<long, TaskCompletionSource<string>> Replies = new();
        public volatile CheckFailedException? Ended;
    }

    private static Pending s_pending = new();
    private static long s_ids;
    private static string? s_unavailable;
    private static nint s_job;

    /// <summary>
    /// The injector's executable: REACTOR_TOUCH_INJECTOR (run.ps1 sets it to its build), or the injector project's build
    /// output next to this app's (tests\Reactor.Maui.DeviceTests.Injector\bin\&lt;configuration&gt;\...); null, with
    /// the reason, when neither exists (an IDE launch, run.ps1 -NoBuild): the gestures are then injected in process.
    /// </summary>
    private static string? Find(out string why)
    {
        const string Exe = "Reactor.Maui.DeviceTests.Injector.exe";
        var named = Environment.GetEnvironmentVariable("REACTOR_TOUCH_INJECTOR");
        if (named == "inprocess")
        {
            why = "REACTOR_TOUCH_INJECTOR=inprocess";
            return null;
        }
        if (!string.IsNullOrEmpty(named))
        {
            why = $"REACTOR_TOUCH_INJECTOR names no file ({named})";
            return File.Exists(named) ? named : null;
        }
        var own = AppContext.BaseDirectory;
        var marker = $"{Path.DirectorySeparatorChar}Reactor.Maui.DeviceTests{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}";
        var at = own.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            why = "this app isn't under the device tests' bin folder";
            return null;
        }
        var configuration = own[(at + marker.Length)..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Debug";
        var path = Path.Combine(own[..at], "Reactor.Maui.DeviceTests.Injector", "bin", configuration, "net11.0-windows10.0.19041.0", Exe);
        why = $"no injector build at {path}";
        return File.Exists(path) ? path : null;
    }

    /// <summary>Whether gestures go through the injector's process; why not, when they don't.</summary>
    public static bool Available(out string? why)
    {
        lock (s_gate)
        {
            if (s_process is { HasExited: false }) { why = null; return true; }
            if (s_unavailable is not null) { why = s_unavailable; return false; }
            var exe = Find(out var missing);
            if (exe is null)
            {
                why = s_unavailable = missing;
                return false;
            }
            var pid = Environment.ProcessId;
            var window = Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView is Microsoft.UI.Xaml.Window main
                ? WinRT.Interop.WindowNative.GetWindowHandle(main) : 0;
            s_map ??= System.IO.MemoryMappedFiles.MemoryMappedFile.CreateOrOpen($"Local\\ReactorTouchInjector-{pid}", 64);
            s_state ??= s_map.CreateViewAccessor();
            var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe,
                FormattableString.Invariant($"{pid} {(long)window}"))
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            })!;
            // Killed with this app, whatever ends it (the injector also ends on its own when its input or this process ends).
            KillWithThisProcess(process);
            if (!process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)).ContinueWith(t => t.IsCompletedSuccessfully && t.Result == "ready").Result)
            {
                try { process.Kill(); } catch (Exception) { }
                why = s_unavailable = "the injector didn't start";
                return false;
            }
            var pending = s_pending = new Pending();
            new Thread(() => Replies(process, pending)) { IsBackground = true, Name = "touch injector replies" }.Start();
            s_process = process;
            why = null;
            return true;
        }
    }

    // The injector's replies, until its output ends: then every pending reply fails (no await waits on a dead process).
    private static void Replies(System.Diagnostics.Process process, Pending pending)
    {
        try
        {
            while (process.StandardOutput.ReadLine() is { } line)
            {
                var parts = line.Split(' ', 3);
                if (parts.Length < 2 || !long.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out var id)) continue;
                if (parts[0] == "error")
                {
                    var failure = new CheckFailedException($"the touch injector stopped gesture {id}: {(parts.Length > 2 ? parts[2] : "no reason")}");
                    if (pending.Replies.TryRemove(id * 2, out var moved)) moved.TrySetException(failure);
                    if (pending.Replies.TryRemove(id * 2 + 1, out var released)) released.TrySetException(failure);
                    continue;
                }
                if (pending.Replies.TryRemove(id * 2 + (parts[0] == "moved" ? 0 : 1), out var reply)) reply.TrySetResult(line);
            }
        }
        catch (Exception)
        {
            // The pipe broke: as an end of output.
        }
        var ended = new CheckFailedException($"the touch injector's process ended{(process.HasExited ? $" (exit code {process.ExitCode})" : "")}");
        pending.Ended = ended;
        foreach (var key in pending.Replies.Keys)
            if (pending.Replies.TryRemove(key, out var reply)) reply.TrySetException(ended);
    }

    private static void KillWithThisProcess(System.Diagnostics.Process process)
    {
        try
        {
            if (s_job == 0)
            {
                var job = CreateJobObject(0, null);
                var limits = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION { BasicLimitInformation = new() { LimitFlags = 0x2000 } }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                if (job != 0 && SetInformationJobObject(job, 9, ref limits, (uint)System.Runtime.InteropServices.Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>()))
                    s_job = job;
            }
            if (s_job != 0) _ = AssignProcessToJobObject(s_job, process.Handle);
        }
        catch (Exception)
        {
            // The injector still ends when this process does (it watches this process and its own input).
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern nint CreateJobObject(nint attributes, string? name);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(nint job, int infoClass, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, uint length);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(nint job, nint process);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public nuint ProcessMemoryLimit;
        public nuint JobMemoryLimit;
        public nuint PeakProcessMemoryUsed;
        public nuint PeakJobMemoryUsed;
    }

    /// <summary>A gesture in flight in the injector's process.</summary>
    internal sealed class Gesture(long id, Task<string> moved, Task<string> released, TimeSpan bound)
    {
        public long Id => id;

        /// <summary>The largest interval between two frames up to the last move, and each frame's QPC time.</summary>
        public async Task<(double MaxGapMs, long[] Times)> Moved()
        {
            var parts = (await Bounded(moved, "its moves")).Split(' ');
            return (double.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture), [.. parts.Skip(3).Select(part => long.Parse(part, System.Globalization.CultureInfo.InvariantCulture))]);
        }

        /// <summary>The largest interval between two injections, press to release, and the release's QPC time.</summary>
        public async Task<(double MaxGapMs, long UpAt)> Released()
        {
            var parts = (await Bounded(released, "its release")).Split(' ');
            return (double.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture), long.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture));
        }

        private async Task<string> Bounded(Task<string> reply, string what)
        {
            try
            {
                return await reply.WaitAsync(bound);
            }
            catch (TimeoutException)
            {
                throw new CheckFailedException($"the touch injector didn't answer gesture {id}'s {what} within {bound.TotalSeconds:0} s");
            }
        }

        /// <summary>A kept gesture's release.</summary>
        public void Up() => Send($"up {id}");

        /// <summary>Whether its contacts are down now: pressed, and the injector hasn't begun its release.</summary>
        public bool IsDown => s_state is { } state && state.ReadInt64(0) == id && state.ReadInt64(8) != 0 && state.ReadInt64(16) == 0;

        /// <summary>The press's QPC time, once pressed (0 before).</summary>
        public long DownAt => s_state is { } state && state.ReadInt64(0) == id ? state.ReadInt64(8) : 0;

        /// <summary>The release's QPC time, written by the injector as it lifts the contacts (0 before, or once another gesture began).</summary>
        public long UpAt => s_state is { } state && state.ReadInt64(0) == id ? state.ReadInt64(16) : 0;
    }

    private static void Send(string line)
    {
        lock (s_gate)
        {
            try
            {
                s_process!.StandardInput.WriteLine(line);
                s_process.StandardInput.Flush();
            }
            catch (IOException)
            {
                // The process ended: its replies fail (Replies).
            }
        }
    }

    /// <summary>Sets a mouse script's signal <paramref name="slot"/> (0 or 1) to the QPC now, for its "f" op.</summary>
    public static void Signal(int slot) => s_state?.Write(24 + 8 * slot, System.Diagnostics.Stopwatch.GetTimestamp());

    /// <summary>Clears both signals, before a script that waits on them.</summary>
    public static void ClearSignals()
    {
        s_state?.Write(24, 0L);
        s_state?.Write(32, 0L);
    }

    /// <summary>
    /// Runs a mouse script in the injector's process (the flake ledger, round 4: a collection here paused the in-process
    /// driver's thread mid-drag): its ops (the injector's "mouse" command) are sent at their own times whatever this app's
    /// collector does. Returns the most any input went after its time, and each input's QPC time.
    /// </summary>
    public static async Task<(double LatestMs, long[] Times)> Mouse(string script, nint window, TimeSpan bound)
    {
        var id = Interlocked.Increment(ref s_ids);
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (s_gate)
        {
            var pending = s_pending;
            pending.Replies[id * 2 + 1] = done;
            if (pending.Ended is { } ended)
            {
                done.TrySetException(ended);
                pending.Replies.TryRemove(id * 2 + 1, out _);
            }
        }
        Send(FormattableString.Invariant($"mouse {id} {(long)window} {script}"));
        string line;
        try
        {
            line = await done.Task.WaitAsync(bound);
        }
        catch (TimeoutException)
        {
            throw new CheckFailedException($"the touch injector didn't answer mouse script {id} within {bound.TotalSeconds:0} s");
        }
        var parts = line.Split(' ');
        return (double.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture),
            [.. parts.Skip(3).Select(part => long.Parse(part, System.Globalization.CultureInfo.InvariantCulture))]);
    }

    /// <summary>
    /// Starts a gesture: <paramref name="frames"/> (each, the contacts' screen points), <paramref name="stepMs"/> apart, into
    /// <paramref name="window"/> (the injector cancels the gesture if that window goes away or leaves the front).
    /// </summary>
    public static Gesture Start(IReadOnlyList<WinNative.POINT[]> frames, double stepMs, bool keep, nint window)
    {
        var id = Interlocked.Increment(ref s_ids);
        var moved = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (s_gate)
        {
            var pending = s_pending;
            pending.Replies[id * 2] = moved;
            pending.Replies[id * 2 + 1] = released;
            // A process that already ended answers nothing: fail now, whatever its reader's sweep has taken (PR #43
            // verification round 2: the sweep may have removed one key and not the other).
            if (pending.Ended is { } ended)
            {
                moved.TrySetException(ended);
                released.TrySetException(ended);
                pending.Replies.TryRemove(id * 2, out _);
                pending.Replies.TryRemove(id * 2 + 1, out _);
            }
        }
        var points = string.Join(' ', frames.SelectMany(f => f).Select(p => FormattableString.Invariant($"{p.X} {p.Y}")));
        Send(FormattableString.Invariant($"gesture {id} {stepMs} {frames[0].Length} {frames.Count} {(keep ? 1 : 0)} {(long)window} {points}"));
        // The moves, plus a kept gesture's 10 s hold cap (the injector's), plus slack for this app's stalls.
        var bound = TimeSpan.FromMilliseconds(frames.Count * stepMs + (keep ? 10_000 : 0) + 10_000);
        return new Gesture(id, moved.Task, released.Task, bound);
    }
}

/// <summary>
/// Touch into the app's own window (spec 908 WI1): <c>InputInjector</c>'s touch injection, which an unpackaged app may
/// use (W2.5), from <see cref="TouchInjector"/>'s process when it is available. For what WinUI handles for touch only: a
/// swipe control's swipe, a pinch, a pull to refresh.
/// </summary>
internal static class WinTouch
{
    private static Windows.UI.Input.Preview.Injection.InjectedInputTouchInfo Info(uint id, WinNative.POINT p, Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions options) => new()
    {
        Contact = new Windows.UI.Input.Preview.Injection.InjectedInputRectangle { Left = 2, Right = 2, Top = 2, Bottom = 2 },
        PointerInfo = new Windows.UI.Input.Preview.Injection.InjectedInputPointerInfo
        {
            PointerId = id,
            PointerOptions = options,
            PixelLocation = new Windows.UI.Input.Preview.Injection.InjectedInputPoint { PositionX = p.X, PositionY = p.Y },
        },
        Pressure = 1.0,
        TouchParameters = Windows.UI.Input.Preview.Injection.InjectedInputTouchParameters.Pressure | Windows.UI.Input.Preview.Injection.InjectedInputTouchParameters.Contact,
    };

    /// <summary>The longest interval between two injected frames of the last <see cref="Drag"/>, in ms.</summary>
    internal static double LastMaxGapMs { get; private set; }

    /// <summary>Where the last <see cref="Drag"/>'s frames came from: the injector's process, or this one (and why).</summary>
    internal static string LastInjector { get; private set; } = "none yet";

    // The gesture the injector's process is playing: its count, the gesture, its pace and its frames.
    private sealed record Current(int Gesture, TouchInjector.Gesture Injected, double StepMs, int Frames);

    private static volatile Current? s_current;

    /// <summary>Whether the last <see cref="Drag"/> ran in a no-GC region.</summary>
    internal static bool LastNoGCRegion { get; private set; }

    /// <summary>The <see cref="global::System.Diagnostics.Stopwatch"/> timestamps of the last <see cref="Drag"/>'s first and last frames.</summary>
    internal static (long First, long Last) LastFrames { get; private set; }

    private static int s_framesInjected;
    private static int s_gestures;

    /// <summary>The gestures <see cref="Drag"/> has started injecting (read from any thread).</summary>
    internal static int Gestures => Volatile.Read(ref s_gestures);

    /// <summary>The frames the current or last <see cref="Drag"/> has injected (read from any thread).</summary>
    internal static int FramesInjected
    {
        get
        {
            // The injector's process paces its frames from its press: their count, by the time since.
            if (s_current is not { } current) return Volatile.Read(ref s_framesInjected);
            var down = current.Injected.DownAt;
            return down == 0 ? 0 : Math.Min(current.Frames, 1 + (int)(global::System.Diagnostics.Stopwatch.GetElapsedTime(down).TotalMilliseconds / current.StepMs));
        }
    }

    private static int s_downGesture;

    /// <summary>
    /// Whether gesture <paramref name="gesture"/> (the <see cref="Gestures"/> count it took) has its contacts down: from its
    /// first frame until just before its release frame. The injector paces itself, so a caller that acts "during the hold"
    /// from UI-thread continuations checks this at each act: a stalled UI thread can run them after the release.
    /// </summary>
    internal static bool IsDown(int gesture) => s_current is { } current && current.Gesture == gesture
        ? current.Injected.IsDown
        : Volatile.Read(ref s_downGesture) == gesture;

    /// <summary>The driver's premise: no two frames further apart than this (a contact is lifted after about half a second).</summary>
    internal const double MaxGapMs = 300;

    /// <summary>
    /// One or more contacts moving together from <paramref name="from"/> to <paramref name="to"/> (DIPs in the element, at
    /// its place when the gesture starts). The frames are injected from a thread of their own, each <paramref name="stepMs"/>
    /// after the one before: a contact the injector leaves without a frame for about half a second is lifted by the system
    /// and the next frame presses a new one, so a pinch paced by the UI thread's continuations broke in two whenever that
    /// thread stalled (Windows CI: a 559 ms gap at step 26, then a second Began; Interaction_Pinch_Values [direct]; the
    /// flake ledger, round 2). The UI thread only receives the input, as it would from a finger.
    /// </summary>
    internal static async Task Drag(Microsoft.UI.Xaml.UIElement element, Point[] from, Point[] to, int steps = 12, int stepMs = 16, int holdBeforeUpMs = 0)
    {
        await WinNative.RequireFront(WinInput.WindowOf(element), "touch input");
        WinNative.POINT[] At(double t) => [.. from.Select((f, i) => WinInput.ScreenPoint(element, new Point(f.X + (to[i].X - f.X) * t, f.Y + (to[i].Y - f.Y) * t)))];
        var frames = new List<WinNative.POINT[]> { At(0) };
        for (var step = 1; step <= steps; step++) frames.Add(At((double)step / steps));
        // Held still: repeated frames at the end, so the release carries no velocity.
        for (var held = 0; held < holdBeforeUpMs; held += stepMs) frames.Add(frames[^1]);
        if (TouchInjector.Available(out var why))
        {
            LastInjector = "its own process";
            // Until this gesture's Current is published, FramesInjected reads the in-process count: none.
            Volatile.Write(ref s_framesInjected, 0);
            var gesture = Interlocked.Increment(ref s_gestures);
            var injected = TouchInjector.Start(frames, stepMs, keep: false, WinInput.WindowOf(element));
            s_current = new Current(gesture, injected, stepMs, frames.Count);
            try
            {
                var (_, times) = await injected.Moved();
                var (maxGap, upAt) = await injected.Released();
                LastMaxGapMs = maxGap;
                LastFrames = (times[0], upAt);
                LastNoGCRegion = false;
            }
            finally
            {
                s_current = null;
            }
        }
        else
        {
            LastInjector = $"in process ({why})";
            LastMaxGapMs = await Task.Run(() => Inject(frames, stepMs));
        }
        await Task.Delay(30);
        // A gap the system may have lifted the contacts in is the driver's failure, not the gesture's.
        if (LastMaxGapMs >= MaxGapMs)
            throw new CheckFailedException($"the touch driver's premise: its frames were {LastMaxGapMs:0} ms apart (at most {MaxGapMs:0}; injected {LastInjector}, no-GC region {(LastNoGCRegion ? "taken" : "not taken")})");
    }

    private static double Inject(List<WinNative.POINT[]> frames, int stepMs)
    {
        var injector = Windows.UI.Input.Preview.Injection.InputInjector.TryCreate() ?? throw new CheckFailedException("InputInjector.TryCreate returned null");
        injector.InitializeTouchInjection(Windows.UI.Input.Preview.Injection.InjectedInputVisualizationMode.None);
        // A blocking collection suspends this thread too: a 433 ms gen-2 pause during a pinch on Windows CI left a 398 ms gap
        // between frames, which a longer one turns into a lifted contact. Collections wait until the contacts are up; any
        // collection the region needs runs before the first frame.
        var noCollection = false;
        try
        {
            noCollection = GC.TryStartNoGCRegion(64L * 1024 * 1024);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentOutOfRangeException)
        {
        }
        LastNoGCRegion = noCollection;
        try
        {
            const Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions Contact =
                Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.InRange | Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.InContact;
            Volatile.Write(ref s_framesInjected, 0);
            var gesture = Interlocked.Increment(ref s_gestures);
            void Frame(WinNative.POINT[] points, Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions options)
            {
                injector.InjectTouchInput([.. points.Select((p, i) => Info((uint)i + 1, p, options))]);
                Interlocked.Increment(ref s_framesInjected);
            }
            var clock = global::System.Diagnostics.Stopwatch.StartNew();
            var first = global::System.Diagnostics.Stopwatch.GetTimestamp();
            var last = 0.0;
            var maxGap = 0.0;
            Frame(frames[0], Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.PointerDown | Contact | Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.New);
            Volatile.Write(ref s_downGesture, gesture);
            for (var k = 1; k < frames.Count; k++)
            {
                while (clock.Elapsed.TotalMilliseconds - last < stepMs) Thread.Sleep(1);
                var now = clock.Elapsed.TotalMilliseconds;
                maxGap = Math.Max(maxGap, now - last);
                last = now;
                Frame(frames[k], Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.Update | Contact);
            }
            Volatile.Write(ref s_downGesture, 0);
            Frame(frames[^1], Windows.UI.Input.Preview.Injection.InjectedInputPointerOptions.PointerUp);
            LastFrames = (first, global::System.Diagnostics.Stopwatch.GetTimestamp());
            return maxGap;
        }
        finally
        {
            Volatile.Write(ref s_downGesture, 0);
            injector.UninitializeTouchInjection();
            if (noCollection && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
        }
    }
}

/// <summary>Spec 908 WI1: a two-contact pinch about a centre, the contacts on one axis.</summary>
internal static class WinPinch
{
    /// <summary>Contacts <paramref name="startSpan"/> apart moving to <paramref name="endSpan"/> (DIPs), along X or Y.</summary>
    internal static Task Run(Microsoft.UI.Xaml.UIElement element, Point center, double startSpan, double endSpan, int steps = 20, int stepMs = 16, bool vertical = false)
    {
        Point At(double span, int sign) => vertical ? new Point(center.X, center.Y + sign * span / 2) : new Point(center.X + sign * span / 2, center.Y);
        return WinTouch.Drag(element, [At(startSpan, -1), At(startSpan, 1)], [At(endSpan, -1), At(endSpan, 1)], steps, stepMs);
    }
}

/// <summary>Windows hit testing (spec 908 WI1's readbacks): what the window's top hit-testable element is at a point.</summary>
internal static class WinHit
{
    private static Microsoft.UI.Xaml.UIElement? Root(Microsoft.UI.Xaml.UIElement element)
    {
        foreach (var w in Application.Current?.Windows ?? [])
            if (w.Handler?.PlatformView is Microsoft.UI.Xaml.Window native && ReferenceEquals(native.Content?.XamlRoot, element.XamlRoot))
                return native.Content;
        return element.XamlRoot?.Content;
    }

    internal static bool IsWithin(Microsoft.UI.Xaml.DependencyObject? node, Microsoft.UI.Xaml.DependencyObject root)
    {
        for (; node is not null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, root)) return true;
        return false;
    }

    /// <summary>The topmost hit-testable element at <paramref name="local"/> (DIPs in <paramref name="element"/>), searched from the window's content.</summary>
    internal static Microsoft.UI.Xaml.UIElement? Top(Microsoft.UI.Xaml.UIElement element, Point local)
    {
        if (Root(element) is not { } root) return null;
        var at = element.TransformToVisual(root).TransformPoint(new global::Windows.Foundation.Point(local.X, local.Y));
        var scale = element.XamlRoot?.RasterizationScale ?? 1;
        // Host coordinates are the root's, in DIPs scaled by the rasterization scale for the window.
        return Microsoft.UI.Xaml.Media.VisualTreeHelper.FindElementsInHostCoordinates(
            new global::Windows.Foundation.Point(at.X * scale, at.Y * scale), root, includeAllElements: false).FirstOrDefault()
            ?? Microsoft.UI.Xaml.Media.VisualTreeHelper.FindElementsInHostCoordinates(at, root, includeAllElements: false).FirstOrDefault();
    }

    /// <summary>"yes at x …" when the window's top element at the element's center is inside it, else why not.</summary>
    internal static string Shown(Microsoft.UI.Xaml.FrameworkElement element, double x)
    {
        if (element.XamlRoot is null || !element.IsLoaded) return $"no (detached, x {x:0})";
        var hit = Top(element, new Point(element.ActualWidth / 2, element.ActualHeight / 2));
        if (hit is not null && (IsWithin(hit, element) || IsWithin(element, hit) && hit is not Microsoft.UI.Xaml.Controls.Panel)) return $"yes at x {x:0}";
        return $"no (x {x:0}, hit {hit?.GetType().Name ?? "nothing"})";
    }
}
#endif
