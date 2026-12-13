using System.Collections.ObjectModel;
using System.Diagnostics;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
using MauiCarouselView = Microsoft.Maui.Controls.CarouselView;
using MColors = Microsoft.Maui.Graphics.Colors;
#if WINDOWS
using W = Microsoft.UI.Xaml;
using WAuto = Microsoft.UI.Xaml.Automation;
using WC = Microsoft.UI.Xaml.Controls;
#endif

namespace Reactor.Maui.DeviceTests;

// Spec 908 4g-3 step 1: what MAUI's Windows CarouselView is and does, for the carousel's Windows port (spec 904 §5.4). On
// demand, like W1-W51: each row logs what it measures ("#   W<n>.<k> ...") and asserts only that its instrument works.
// The carousels here are plain MAUI, shaped as Reactor's handler shapes them (Loop off, a horizontal LinearItemsLayout
// snapping MandatorySingle to the center, its spacing, its peek), so what they show is MAUI's, not the renderer's.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> WindowsCharacterization5Fixtures() =>
    [
        new("Characterize_Win_W52_CarouselLoad", WinCarouselLoad, 180, OnDemand: true),
        new("Characterize_Win_W53_CarouselProjections", WinCarouselProjections, 240, OnDemand: true),
        new("Characterize_Win_W54_CarouselInput", WinCarouselInput, 300, OnDemand: true),
        new("Characterize_Win_W55_CarouselAccessibility", WinCarouselAccessibility, 180, OnDemand: true),
        new("Characterize_Win_W56_CarouselItemsChange", WinCarouselItemsChange, 600, OnDemand: true),
        new("Characterize_Win_W57_CarouselLoop", WinCarouselLoop, 180, OnDemand: true),
        new("Characterize_Win_W58_CarouselGeometry", WinCarouselGeometry, 180, OnDemand: true),
        // Round 2: MAUI's own scrolls in answer to its Position and CurrentItem (W52-W54) suppressed, as a port could.
        new("Characterize_Win_W59_QuietLoad", WinQuietLoad, 180, OnDemand: true),
        new("Characterize_Win_W60_QuietMotion", WinQuietMotion, 420, OnDemand: true),
        new("Characterize_Win_W61_QuietItemsChange", WinQuietItemsChange, 600, OnDemand: true),
        new("Characterize_Win_W62_LayoutChanges", WinLayoutChanges, 240, OnDemand: true),
        new("Characterize_Win_W63_InitialPosition", WinInitialPosition, 180, OnDemand: true),
    ];

#if !WINDOWS
    private static Task WinCarouselLoad(FixtureContext c) => WinOnly();
    private static Task WinCarouselProjections(FixtureContext c) => WinOnly();
    private static Task WinCarouselInput(FixtureContext c) => WinOnly();
    private static Task WinCarouselAccessibility(FixtureContext c) => WinOnly();
    private static Task WinCarouselItemsChange(FixtureContext c) => WinOnly();
    private static Task WinCarouselLoop(FixtureContext c) => WinOnly();
    private static Task WinCarouselGeometry(FixtureContext c) => WinOnly();
    private static Task WinQuietLoad(FixtureContext c) => WinOnly();
    private static Task WinQuietMotion(FixtureContext c) => WinOnly();
    private static Task WinQuietItemsChange(FixtureContext c) => WinOnly();
    private static Task WinLayoutChanges(FixtureContext c) => WinOnly();
    private static Task WinInitialPosition(FixtureContext c) => WinOnly();
#else
    private static readonly string[] WPages = ["p0", "p1", "p2", "p3", "p4"];

    /// <summary>
    /// A plain MAUI carousel as Reactor's handler builds it (spec 904 §5.13): Loop off unless asked, a horizontal layout
    /// snapping MandatorySingle to the center, with its spacing and peek; the position set before the handler exists.
    /// </summary>
    private static MauiCarouselView WinCarouselOf(ObservableCollection<string> items, int position, bool loop = false, double peek = 0, double spacing = 0, bool quiet = false)
    {
        if (quiet) WinInstallQuiet();
        var view = quiet ? new WinQuietCarousel() : new MauiCarouselView();
        view.ItemsSource = items;
        WinShape(view, loop, peek, spacing);
        view.Position = position;
        return view;
    }

    private static void WinShape(MauiCarouselView view, bool loop, double peek, double spacing, bool template = true)
    {
        if (template) view.ItemTemplate = new DataTemplate(() =>
        {
            var l = new CLabel { BackgroundColor = MColors.LightBlue, HorizontalTextAlignment = TextAlignment.Center };
            l.SetBinding(CLabel.TextProperty, ".");
            return l;
        });
        view.Loop = loop;
        view.PeekAreaInsets = new Thickness(peek, 0);
        view.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal)
        {
            SnapPointsType = SnapPointsType.MandatorySingle,
            SnapPointsAlignment = SnapPointsAlignment.Center,
            ItemSpacing = spacing,
        };
        view.HeightRequest = 200;
        view.WidthRequest = 300;
        view.HorizontalOptions = LayoutOptions.Start;
    }

    /// <summary>
    /// A carousel whose handler doesn't scroll in answer to a Position or CurrentItem change MAUI or the fixture makes
    /// itself: while <see cref="QuietWhen"/> holds, the mapper entries for both are skipped (counted). What a port could do
    /// to stop MAUI's feedback (W53.1: a programmatic scroll's own Scrolled sets Position, whose mapping scrolls).
    /// </summary>
    private sealed class WinQuietCarousel : MauiCarouselView
    {
        public Func<bool> QuietWhen = () => true;
        public int Suppressed;
        public int Passed;
    }

    private static bool s_winQuietInstalled;

    private static void WinInstallQuiet()
    {
        if (s_winQuietInstalled) return;
        s_winQuietInstalled = true;
        foreach (var key in new[] { MauiCarouselView.PositionProperty.PropertyName, MauiCarouselView.CurrentItemProperty.PropertyName })
        {
            Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler.Mapper.ModifyMapping(key, (handler, view, previous) =>
            {
                if (view is WinQuietCarousel q)
                {
                    if (q.QuietWhen()) { q.Suppressed++; return; }
                    q.Passed++;
                }
                previous?.Invoke(handler, view);
            });
        }
    }

    /// <summary>
    /// Everything a Windows carousel port could observe, timestamped and numbered by display frame: MAUI's events (each
    /// ScrollToRequested tagged with whether it was raised inside MAUI's own Scrolled dispatch, bracketed by a handler
    /// subscribed before MAUI's and one after, or inside the fixture's own write), the ScrollViewer's events, the list's
    /// pointer events, and per frame the item whose container is nearest the viewport's center.
    /// </summary>
    private sealed class WinCarTrace
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        public readonly List<string> Events = [];
        public readonly MauiCarouselView View;
        public WC.ScrollViewer? Scroller;
        public bool InScrolled;
        public bool InWrite;
        public bool Manipulating;
        public bool Intermediate;
        public bool LastInertial;
        public int Frame;
        public int ViewChangingInFrame;
        public int ScrollToRequests;
        public int ScrollToRequestsInsideScrolled;
        public int ScrollToRequestsInWrite;
        public int PositionChanges;
        public bool Ready;
        public int OffsetCallbacks;
        public int ViewChangedCount;
        public int ViewChangingCount;
        public int ManipulationStarts;
        public int ScrolledCount;

        public WinCarTrace(MauiCarouselView view)
        {
            View = view;
            // Subscribed before the handler exists: runs before MAUI's own Scrolled handler (CarouselScrolled).
            view.Scrolled += (_, e) =>
            {
                InScrolled = true;
                ScrolledCount++;
                Add($"Scrolled center {e.CenterItemIndex} [{e.FirstVisibleItemIndex}..{e.LastVisibleItemIndex}] off {e.HorizontalOffset:0.#}");
            };
            view.PositionChanged += (_, e) => { PositionChanges++; Add($"PositionChanged {e.PreviousPosition}->{e.CurrentPosition}{Tags()}"); };
            view.CurrentItemChanged += (_, e) => Add($"CurrentItemChanged {e.PreviousItem}->{e.CurrentItem}{Tags()}");
            view.ScrollToRequested += (_, e) =>
            {
                ScrollToRequests++;
                if (InScrolled) ScrollToRequestsInsideScrolled++;
                if (InWrite) ScrollToRequestsInWrite++;
                Add($"ScrollToRequested {e.Mode} index {e.Index} item {e.Item} animate {e.IsAnimated} {e.ScrollToPosition}{Tags()}");
            };
            // After the handler connects (it subscribes CarouselScrolled then): a second handler closes the bracket.
            view.HandlerChanged += (_, _) =>
            {
                view.Scrolled -= CloseBracket;
                view.Scrolled += CloseBracket;
                Add($"HandlerChanged {view.Handler?.GetType().Name ?? "null"}");
            };
            view.Loaded += (_, _) => Add("Loaded");
            view.SizeChanged += (_, _) => Add($"SizeChanged {view.Width:0}x{view.Height:0}");
        }

        private void CloseBracket(object? sender, ItemsViewScrolledEventArgs e) => InScrolled = false;

        private string Tags() => (InScrolled ? " [inside Scrolled]" : "") + (InWrite ? " [in-write]" : "");

        public long Ms => _clock.ElapsedMilliseconds;

        public void Add(string what) => Events.Add($"{_clock.ElapsedMilliseconds}ms f{Frame} {what}");

        public void Restart()
        {
            Events.Clear();
            _clock.Restart();
            Frame = 0;
            ScrollToRequests = ScrollToRequestsInsideScrolled = ScrollToRequestsInWrite = PositionChanges = 0;
            OffsetCallbacks = ViewChangedCount = ViewChangingCount = ManipulationStarts = ScrolledCount = 0;
        }

        public WC.ListViewBase List => View.Handler?.PlatformView as WC.ListViewBase ?? throw new CheckFailedException($"no ListViewBase: {View.Handler?.PlatformView?.GetType().FullName}");

        /// <summary>Finds and watches the scroll viewer (once).</summary>
        public WC.ScrollViewer Attach()
        {
            if (Scroller is not null) return Scroller;
            var s = WinUITree.Walk(List).OfType<WC.ScrollViewer>().FirstOrDefault() ?? throw new CheckFailedException("no ScrollViewer yet");
            Scroller = s;
            s.RegisterPropertyChangedCallback(WC.ScrollViewer.HorizontalOffsetProperty, (_, _) => OffsetCallbacks++);
            s.ViewChanging += (_, e) =>
            {
                ViewChangingCount++;
                ViewChangingInFrame++;
                LastInertial = e.IsInertial;
            };
            s.ViewChanged += (_, e) =>
            {
                ViewChangedCount++;
                Intermediate = e.IsIntermediate;
                Add($"ViewChanged off {s.HorizontalOffset:0.#} intermediate {e.IsIntermediate}{Tags()}");
            };
            s.DirectManipulationStarted += (_, _) => { Manipulating = true; ManipulationStarts++; Add("DirectManipulationStarted"); };
            s.DirectManipulationCompleted += (_, _) => { Manipulating = false; Add("DirectManipulationCompleted"); };
            var list = List;
            list.AddHandler(W.UIElement.PointerPressedEvent, new W.Input.PointerEventHandler((_, e) => Add($"PointerPressed {e.Pointer.PointerDeviceType}")), true);
            list.AddHandler(W.UIElement.PointerReleasedEvent, new W.Input.PointerEventHandler((_, e) => Add($"PointerReleased {e.Pointer.PointerDeviceType}")), true);
            list.AddHandler(W.UIElement.PointerCaptureLostEvent, new W.Input.PointerEventHandler((_, e) => Add($"PointerCaptureLost {e.Pointer.PointerDeviceType}")), true);
            list.AddHandler(W.UIElement.PointerCanceledEvent, new W.Input.PointerEventHandler((_, e) => Add($"PointerCanceled {e.Pointer.PointerDeviceType}")), true);
            list.AddHandler(W.UIElement.KeyDownEvent, new W.Input.KeyEventHandler((_, e) => Add($"KeyDown {e.Key} handled {e.Handled}")), true);
            return s;
        }

        /// <summary>The realized containers: (item index in the source, virtual index, center minus the viewport's center, width).</summary>
        public List<(int Item, int Virtual, double Delta, double Width, string Text)> Containers()
        {
            var s = Attach();
            var list = List;
            var count = (View.ItemsSource as System.Collections.IList)?.Count ?? 0;
            var center = s.ViewportWidth / 2;
            var result = new List<(int, int, double, double, string)>();
            foreach (var item in WinUITree.Walk(s).OfType<WC.ListViewItem>())
            {
                if (item.ActualWidth <= 0 || item.Visibility != W.Visibility.Visible) continue;
                var x = item.TransformToVisual(s).TransformPoint(default).X;
                if (x + item.ActualWidth < -1 || x > s.ViewportWidth + 1) continue;
                var index = list.IndexFromContainer(item);
                var text = WinUITree.Walk(item).OfType<WC.TextBlock>().FirstOrDefault()?.Text ?? "?";
                result.Add((count > 0 && index >= 0 ? index % count : index, index, x + item.ActualWidth / 2 - center, item.ActualWidth, text));
            }
            return result;
        }

        /// <summary>The item whose container is nearest the center, its distance, and the pitch (a container's width).</summary>
        public (int Item, int Virtual, double Delta, double Pitch, string Text)? Shown()
        {
            var all = Containers();
            if (all.Count == 0) return null;
            var best = all.OrderBy(x => Math.Abs(x.Delta)).First();
            return (best.Item, best.Virtual, best.Delta, best.Width, best.Text);
        }

        public string Sample()
        {
            var s = Attach();
            var shown = Shown();
            var flags = (Manipulating ? "m" : "") + (Intermediate ? "i" : "") + (ViewChangingInFrame > 0 ? "c" : "") + (Manipulating && !LastInertial ? "f" : "");
            return shown is { } x ? $"{x.Text}:{s.HorizontalOffset:0.#}@{x.Delta:0.#}{flags}" : $"-:{s.HorizontalOffset:0.#}{flags}";
        }

        /// <summary>Samples every display frame until <paramref name="stop"/> or <paramref name="maxMs"/>; consecutive equal samples merged.</summary>
        public async Task<string> Frames(int maxMs, Func<bool>? stop = null, bool untilRest = false)
        {
            var seen = new List<(string Sample, int Count)>();
            var start = Ms;
            string? last = null;
            var still = 0;
            while (Ms - start < maxMs && stop?.Invoke() != true)
            {
                ViewChangingInFrame = 0;
                await CarouselPlatform.NextFrame();
                Frame++;
                var now = Sample();
                if (seen.Count > 0 && seen[^1].Sample == now) seen[^1] = (now, seen[^1].Count + 1);
                else seen.Add((now, 1));
                still = !Manipulating && !Intermediate && ViewChangingInFrame == 0 && now == last ? still + 1 : 0;
                last = now;
                if (untilRest && still >= 6) break;
            }
            return string.Join(" ", seen.Select(x => x.Count > 1 ? $"{x.Sample}×{x.Count}" : x.Sample));
        }

        public string Drain()
        {
            var text = string.Join("; ", Events);
            Events.Clear();
            return text;
        }

        public string Signals() =>
            $"signals: ViewChanging {ViewChangingCount}, ViewChanged {ViewChangedCount}, DManip {ManipulationStarts}, HorizontalOffset callbacks {OffsetCallbacks}, Scrolled {ScrolledCount}, PositionChanged {PositionChanges}, ScrollToRequested {ScrollToRequests}"
            + (View is WinQuietCarousel q ? $", mappings suppressed {q.Suppressed} passed {q.Passed}" : "");

        /// <summary>The offset that centers <paramref name="index"/> by the pitch alone: index × pitch (W58.1, no loop).</summary>
        public double AbsoluteOffsetOf(int index) => index * (Shown()?.Pitch ?? Attach().ViewportWidth);

        public string State()
        {
            var s = Attach();
            return $"offset {s.HorizontalOffset:0.#} of {s.ScrollableWidth:0.#} (viewport {s.ViewportWidth:0.#}, extent {s.ExtentWidth:0.#}); MAUI Position {View.Position}, CurrentItem {View.CurrentItem}; IsDragging {View.IsDragging}, IsScrolling {View.IsScrolling}; shown {Shown()}";
        }

        /// <summary>The offset that centers <paramref name="index"/>, from the shown container and the pitch.</summary>
        public double OffsetOf(int index)
        {
            var s = Attach();
            var shown = Shown() ?? throw new CheckFailedException("no container shown");
            return s.HorizontalOffset + (index - shown.Item) * shown.Pitch + shown.Delta;
        }

        public void Write(Action write)
        {
            InWrite = true;
            try { write(); }
            finally { InWrite = false; }
        }
    }

    private static object? WinInitialPositionSet(IView view)
    {
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        for (var type = view.Handler?.GetType(); type is not null; type = type.BaseType)
            if (type.GetProperty("InitialPositionSet", any | System.Reflection.BindingFlags.DeclaredOnly) is { } p)
                return p.GetValue(view.Handler);
        return null;
    }

    private static async Task<WinCarTrace> WinShowCarousel(FixtureContext c, ObservableCollection<string> items, int position, bool loop = false, double peek = 0, double spacing = 0, int settleMs = 1200, string? row = null, bool quiet = false)
    {
        var view = WinCarouselOf(items, position, loop, peek, spacing, quiet);
        var trace = new WinCarTrace(view);
        // Quiet: MAUI's mappings don't scroll for a change inside MAUI's own Scrolled dispatch or the fixture's write.
        if (view is WinQuietCarousel q) q.QuietWhen = () => trace.InScrolled || trace.InWrite || !trace.Ready;
        c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = row ?? "W5x" }, view } });
        await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true } && WinUITree.Walk((W.DependencyObject)view.Handler.PlatformView).OfType<WC.ScrollViewer>().Any(), "the carousel to load", 10000);
        trace.Attach();
        if (settleMs > 0) await trace.Frames(settleMs, untilRest: false);
        trace.Ready = true;
        return trace;
    }

    // ── W52: what backs the carousel, and what it does while it loads ────────────

    private static async Task WinCarouselLoad(FixtureContext c)
    {
        // The structure, once (W52.0).
        {
            var t = await WinShowCarousel(c, new(WPages), 1, peek: 40, spacing: 8, row: "W52.0");
            var list = t.List;
            var s = t.Scroller!;
            var panel = list.ItemsPanelRoot;
            var transitions = list.ItemContainerTransitions is { } tc ? string.Join(",", tc.Select(x => x.GetType().Name)) : "null";
            var snap = panel as WC.Primitives.IScrollSnapPointsInfo;
            string snaps = "no IScrollSnapPointsInfo";
            if (snap is not null)
            {
                var regular = snap.AreHorizontalSnapPointsRegular;
                if (regular)
                {
                    var spacingPoints = snap.GetRegularSnapPoints(WC.Orientation.Horizontal, WC.Primitives.SnapPointsAlignment.Center, out var first);
                    snaps = $"regular, every {spacingPoints:0.#} from {first:0.#}";
                }
                else snaps = "irregular: " + string.Join(",", snap.GetIrregularSnapPoints(WC.Orientation.Horizontal, WC.Primitives.SnapPointsAlignment.Center).Select(x => x.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)));
            }
            var container = WinUITree.Walk(list).OfType<WC.ListViewItem>().FirstOrDefault();
            WNote("W52.0", $"list {list.GetType().FullName} (style ListView {list is WC.ListView}), panel {panel?.GetType().FullName}, ItemContainerTransitions [{transitions}], panel ChildrenTransitions [{(panel?.ChildrenTransitions is { } ct ? string.Join(",", ct.Select(x => x.GetType().Name)) : "null")}], padding {list.Padding}, SelectionMode {(list as WC.ListView)?.SelectionMode}, IsItemClickEnabled {list.IsItemClickEnabled}, IsSwipeEnabled {list.IsSwipeEnabled}, CanDragItems {list.CanDragItems}, IsTabStop {list.IsTabStop}, TabNavigation {list.TabNavigation}, items {list.Items.Count}");
            WNote("W52.0", $"scroller: viewport {s.ViewportWidth:0.#}x{s.ViewportHeight:0.#}, extent {s.ExtentWidth:0.#}, scrollable {s.ScrollableWidth:0.#}, snap {s.HorizontalSnapPointsType}/{s.HorizontalSnapPointsAlignment}, inertia {s.IsScrollInertiaEnabled}, mode {s.HorizontalScrollMode}, bar {s.HorizontalScrollBarVisibility}, rails {s.IsHorizontalRailEnabled}, deferred {s.IsDeferredScrollingEnabled}, zoom {s.ZoomMode}; panel snap points: {snaps}");
            WNote("W52.0", $"container {container?.GetType().Name} width {container?.ActualWidth:0.#} padding {container?.Padding} content {container?.ContentTemplateRoot?.GetType().Name}; containers {string.Join(" ", t.Containers().Select(x => $"{x.Text}[{x.Virtual}]@{x.Delta:0.#}/{x.Width:0.#}"))}; {t.State()}");
            Check(t.Shown() is not null, "the trace sees the containers (positive control)");
        }

        // The load timeline per declared position (W52.1-W52.5): every event and frame from construction until rest.
        foreach (var (row, position, loop, peek, spacing) in new[] { ("W52.1", 0, false, 0d, 0d), ("W52.2", 1, false, 0d, 0d), ("W52.3", 3, false, 0d, 0d), ("W52.4", 3, false, 40d, 8d), ("W52.5", 1, true, 0d, 0d) })
        {
            c.Unmount();
            var view = WinCarouselOf(new(WPages), position, loop, peek, spacing);
            var trace = new WinCarTrace(view);
            var flips = new List<string>();
            object? lastSet = null;
            c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = row }, view } });
            var samples = new List<string>();
            for (var i = 0; i < 150; i++)
            {
                await CarouselPlatform.NextFrame();
                trace.Frame++;
                var set = WinInitialPositionSet(view);
                if (!Equals(set, lastSet)) { flips.Add($"f{trace.Frame} {trace.Ms}ms InitialPositionSet {set}"); lastSet = set; }
                if (trace.Scroller is null && view.Handler?.PlatformView is W.FrameworkElement fe && WinUITree.Walk(fe).OfType<WC.ScrollViewer>().Any()) { trace.Attach(); samples.Add($"f{trace.Frame} scroller found"); }
                if (trace.Scroller is not null)
                {
                    var now = trace.Sample();
                    if (samples.Count == 0 || !samples[^1].EndsWith(now, StringComparison.Ordinal)) samples.Add($"f{trace.Frame} {now}");
                }
            }
            WNote(row, $"Position {position} loop {loop} peek {peek} spacing {spacing}: flips [{string.Join("; ", flips)}]; frames [{string.Join(" ", samples)}]");
            WNote(row, $"events [{trace.Drain()}]");
            WNote(row, $"at rest: {(trace.Scroller is null ? "no scroller" : trace.State())}; ScrollToRequests {trace.ScrollToRequests} (inside Scrolled {trace.ScrollToRequestsInsideScrolled})");
        }

        // Unloaded and loaded again at another item (W52.6): what MAUI does to the position.
        {
            c.Unmount();
            var items = new ObservableCollection<string>(WPages);
            var t = await WinShowCarousel(c, items, 0, row: "W52.6");
            t.View.ScrollTo(3, position: ScrollToPosition.Center, animate: false);
            await t.Frames(800);
            WNote("W52.6", $"before the unload: {t.State()}");
            t.Restart();
            var host = (VerticalStackLayout)t.View.Parent;
            host.Children.Remove(t.View);
            await c.Settle(300);
            host.Children.Add(t.View);
            var frames = await t.Frames(1500);
            WNote("W52.6", $"removed and added again: frames [{frames}]; events [{t.Drain()}]; {t.State()}");
        }
    }

    // ── W53: what moves the carousel programmatically, frame by frame ─────────────

    private static async Task WinCarouselProjections(FixtureContext c)
    {
        foreach (var (peek, spacing) in new[] { (0d, 0d), (40d, 8d) })
        {
            var row = peek > 0 ? "W53p" : "W53";
            c.Unmount();
            var t = await WinShowCarousel(c, new(WPages), 0, peek: peek, spacing: spacing, row: row);
            var s = t.Scroller!;
            async Task Run(string sub, string what, Action act, int ms = 1500)
            {
                await t.Frames(300, untilRest: true);
                t.Restart();
                t.Write(act);
                var frames = await t.Frames(ms);
                WNote($"{row}.{sub}", $"{what}: frames [{frames}]; events [{t.Drain()}]; ScrollToRequests {t.ScrollToRequests} (inside Scrolled {t.ScrollToRequestsInsideScrolled}, in-write {t.ScrollToRequestsInWrite}); {t.State()}");
            }
            await Run("1", "ChangeView to item 3, animated", () => s.ChangeView(t.OffsetOf(3), null, null, false));
            await Run("2", "ChangeView to item 1, a jump", () => s.ChangeView(t.OffsetOf(1), null, null, true));
            await Run("3", "MAUI ScrollTo(4, Center, animated)", () => t.View.ScrollTo(4, position: ScrollToPosition.Center, animate: true));
            await Run("4", "MAUI ScrollTo(2, Center, jump)", () => t.View.ScrollTo(2, position: ScrollToPosition.Center, animate: false));
            await Run("5", "Position = 0", () => t.View.Position = 0);
            await Run("6", "two animated ChangeViews in one turn (3, then 4)", () =>
            {
                var three = t.OffsetOf(3);
                var four = t.OffsetOf(4);
                s.ChangeView(three, null, null, false);
                s.ChangeView(four, null, null, false);
            });
            await Run("7", "an animated ChangeView to 1, another to 3 40 ms later", () =>
            {
                var one = t.OffsetOf(1);
                var three = t.OffsetOf(3);
                s.ChangeView(one, null, null, false);
                _ = Task.Delay(40).ContinueWith(_ => MainThread.BeginInvokeOnMainThread(() => t.Write(() => s.ChangeView(three, null, null, false))), TaskScheduler.Default);
            });
            await Run("8", "an animated ChangeView 0.4 of a page past item 1 (between pages)", () => s.ChangeView(t.OffsetOf(1) + 0.4 * (t.Shown()?.Pitch ?? 300), null, null, false));
            await Run("9", "a ChangeView jump 0.4 of a page past item 2 (between pages)", () => s.ChangeView(t.OffsetOf(2) + 0.4 * (t.Shown()?.Pitch ?? 300), null, null, true));
            await Run("10", "MAUI ScrollTo(0, animated), then in the same turn an animated ChangeView to item 3", () =>
            {
                var three = t.OffsetOf(3);
                t.View.ScrollTo(0, position: ScrollToPosition.Center, animate: true);
                s.ChangeView(three, null, null, false);
            });
            await Run("11", "ChangeView to item 1 animated, ScrollTo(4, animated) 60 ms later outside the write (a ref command)", () =>
            {
                s.ChangeView(t.OffsetOf(1), null, null, false);
                _ = Task.Delay(60).ContinueWith(_ => MainThread.BeginInvokeOnMainThread(() => t.View.ScrollTo(4, position: ScrollToPosition.Center, animate: true)), TaskScheduler.Default);
            });
            Check(t.Shown() is not null, "the trace sees the containers (positive control)");
        }
    }

    // ── W54: what input does, and what of it a port can see ───────────────────────

    /// <summary>
    /// A "during the hold" row's premise: the touch injector paces itself on its own thread, so a stalled UI thread can run
    /// the row's next continuation after the contacts were released. Such a row is marked premise-unmet (a skip, recorded in
    /// the row's result), never read as the hold's behaviour.
    /// </summary>
    private static void HeldContacts(int gesture, string at)
    {
        if (!WinTouch.IsDown(gesture))
            throw new SkipException($"PREMISE UNMET: the held contacts were already up {at} (gesture {gesture}, {WinTouch.FramesInjected} frames injected); this row is invalid");
    }

    private static async Task WinCarouselInput(FixtureContext c)
    {
        async Task<WinCarTrace> Fresh(string row, int position = 1, double peek = 0)
        {
            c.Unmount();
            return await WinShowCarousel(c, new(WPages), position, peek: peek, row: row);
        }

        async Task Gesture(WinCarTrace t, string row, string what, Func<W.FrameworkElement, Task> input, int afterMs = 2500)
        {
            await t.Frames(300, untilRest: true);
            t.Restart();
            var done = false;
            var sampling = t.Frames(30000, () => done);
            string result;
            try
            {
                await input(t.List);
                result = "ok";
            }
            catch (Exception ex) when (ex is SkipException or CheckFailedException or InvalidOperationException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
            {
                result = $"{ex.GetType().Name}: {ex.Message}";
            }
            var released = t.Ms;
            await Task.Delay(afterMs);
            done = true;
            var frames = await sampling;
            WNote(row, $"{what} ({result}; released at {released}ms): frames [{frames}]; events [{t.Drain()}]; ScrollToRequests {t.ScrollToRequests} (inside Scrolled {t.ScrollToRequestsInsideScrolled}); PositionChanged {t.PositionChanges}; {t.State()}");
        }

        var t = await Fresh("W54.1");
        await Gesture(t, "W54.1", "a touch swipe to the next item (InputInjector, 180 DIPs in 6x8 ms)",
            e => WinTouch.Drag(e, [new Point(220, 100)], [new Point(40, 100)], steps: 6, stepMs: 8));
        t = await Fresh("W54.2");
        await Gesture(t, "W54.2", "a touch drag of 160 DIPs in 20x20 ms, held 2500 ms, released without velocity",
            e => WinTouch.Drag(e, [new Point(230, 100)], [new Point(70, 100)], steps: 20, stepMs: 20, holdBeforeUpMs: 2500), afterMs: 2000);
        t = await Fresh("W54.3");
        await Gesture(t, "W54.3", "a slow touch drag of 90 DIPs (under half a page), held 500 ms, released",
            e => WinTouch.Drag(e, [new Point(200, 100)], [new Point(110, 100)], steps: 15, stepMs: 30, holdBeforeUpMs: 500));
        t = await Fresh("W54.4");
        await Gesture(t, "W54.4", "a long touch fling (260 DIPs in 5x8 ms)",
            e => WinTouch.Drag(e, [new Point(280, 100)], [new Point(20, 100)], steps: 5, stepMs: 8), afterMs: 3500);
        t = await Fresh("W54.5", peek: 40);
        await Gesture(t, "W54.5", "with peek 40: a touch swipe to the next item",
            e => WinTouch.Drag(e, [new Point(220, 100)], [new Point(40, 100)], steps: 6, stepMs: 8));
        t = await Fresh("W54.6");
        await Gesture(t, "W54.6", "the mouse wheel, one notch down (vertical, -120)", e => WinInput.Wheel(e, -120));
        t = await Fresh("W54.7");
        await Gesture(t, "W54.7", "the horizontal mouse wheel, one notch right (+120)", async e =>
        {
            await WinInput.MoveTo(e, new Point(e.ActualWidth / 2, e.ActualHeight / 2));
            const uint hwheel = 0x1000;
            var sent = WinNative.Send(WinNative.Mouse(hwheel) with { u = new() { mi = new() { mouseData = 120, dwFlags = hwheel } } });
            if (sent.Sent != 1) throw new CheckFailedException($"SendInput inserted {sent.Sent} of 1 for a horizontal wheel (error {sent.Error})");
            await Task.Delay(30);
        });
        t = await Fresh("W54.8");
        await Gesture(t, "W54.8", "a left-button mouse drag of 180 DIPs", e => WinInput.Drag(e, new Point(220, 100), new Point(40, 100), steps: 12, stepMs: 16, holdBeforeUpMs: 200));
        t = await Fresh("W54.9");
        await Gesture(t, "W54.9", "a click on the item, then the Right arrow key", async e =>
        {
            await WinInput.Click(e, new Point(150, 100));
            await Task.Delay(300);
            t.Add($"focused {W.Input.FocusManager.GetFocusedElement(e.XamlRoot)?.GetType().Name}");
            await WinInput.Key(0x27);
            await Task.Delay(600);
            t.Add($"focused {W.Input.FocusManager.GetFocusedElement(e.XamlRoot)?.GetType().Name}");
        });
        t = await Fresh("W54.10");
        await Gesture(t, "W54.10", "the item's container focused from code (Keyboard), then Right, Right", async e =>
        {
            var container = WinUITree.Walk(e).OfType<WC.ListViewItem>().FirstOrDefault(x => t.List.IndexFromContainer(x) == 1);
            t.Add($"focus {(container?.Focus(W.FocusState.Keyboard))}");
            await Task.Delay(300);
            await WinInput.Key(0x27);
            await Task.Delay(600);
            await WinInput.Key(0x27);
            await Task.Delay(300);
            t.Add($"focused {W.Input.FocusManager.GetFocusedElement(e.XamlRoot)?.GetType().Name}");
        });
        t = await Fresh("W54.11");
        await Gesture(t, "W54.11", "the scroll bar's thumb dragged 40 DIPs with the mouse", async e =>
        {
            await WinInput.MoveTo(e, new Point(150, 190));
            await Task.Delay(1200);
            var thumb = WinUITree.Walk(t.Scroller!).OfType<WC.Primitives.Thumb>().FirstOrDefault(x => x.ActualWidth > 0 && x.ActualWidth < 300)
                ?? throw new CheckFailedException($"no visible thumb: bars {string.Join(",", WinUITree.Walk(t.Scroller!).OfType<WC.Primitives.ScrollBar>().Select(b => $"{b.Orientation} {b.Visibility} {b.IndicatorMode} {b.ActualWidth:0}x{b.ActualHeight:0}"))}");
            t.Add($"thumb {thumb.ActualWidth:0.#}x{thumb.ActualHeight:0.#}");
            await WinInput.Drag(thumb, new Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2), new Point(thumb.ActualWidth / 2 + 40, thumb.ActualHeight / 2), steps: 10, stepMs: 20, holdBeforeUpMs: 300);
        });
        t = await Fresh("W54.12");
        // A finger held, then MAUI asked to scroll (its CurrentItem path) and the layout changed under it.
        await Gesture(t, "W54.12", "a touch drag held 2500 ms; during the hold MAUI's ScrollTo(3, animated) and a ChangeView jump", async e =>
        {
            var gesture = WinTouch.Gestures + 1;
            var drag = WinTouch.Drag(e, [new Point(230, 100)], [new Point(120, 100)], steps: 15, stepMs: 20, holdBeforeUpMs: 2500);
            try
            {
                // Each read or write comes first and the check after it: the contacts only ever go from down to up, so down
                // after it means it happened during the hold.
                await Task.Delay(800);
                var first = t.State();
                HeldContacts(gesture, "after the first read");
                t.Add($"during the hold (contacts down): {first}");
                t.View.ScrollTo(3, position: ScrollToPosition.Center, animate: true);
                HeldContacts(gesture, "after ScrollTo");
                await Task.Delay(500);
                var afterScrollTo = t.State();
                HeldContacts(gesture, "after the read that follows ScrollTo");
                t.Add($"after ScrollTo during the hold: {afterScrollTo}");
                t.Scroller!.ChangeView(t.OffsetOf(4), null, null, true);
                HeldContacts(gesture, "after the ChangeView jump");
                while (WinTouch.IsDown(gesture)) Thread.Sleep(10); Thread.Sleep(100); // Diagnostics: a late stall past the release.
                await Task.Delay(500);
                var afterJump = t.State();
                HeldContacts(gesture, "after the read that follows the ChangeView jump");
                t.Add($"after a ChangeView jump during the hold: {afterJump}");
            }
            finally
            {
                await drag;
            }
        }, afterMs: 2000);
        Check(t.Shown() is not null, "the trace sees the containers (positive control)");
    }

    // ── W55: UI Automation's scroll actions (what Narrator and other clients invoke) ─

    private static async Task WinCarouselAccessibility(FixtureContext c)
    {
        foreach (var (sub, what, act) in new (string, string, Func<WinCarTrace, string>)[]
        {
            ("1", "the list's IScrollProvider.Scroll(LargeIncrement)", t => Scroll(t, WAuto.ScrollAmount.LargeIncrement)),
            ("2", "the list's IScrollProvider.Scroll(SmallIncrement)", t => Scroll(t, WAuto.ScrollAmount.SmallIncrement)),
            ("3", "the list's IScrollProvider.SetScrollPercent(75)", t =>
            {
                var p = ScrollProvider(t);
                p.SetScrollPercent(75, WAuto.ScrollPatternIdentifiers.NoScroll);
                return "set";
            }),
            ("4", "the next item's IScrollItemProvider.ScrollIntoView (peek 40)", t => ItemAction(t, 2, WAuto.Peers.PatternInterface.ScrollItem, o => ((WAuto.Provider.IScrollItemProvider)o).ScrollIntoView())),
            ("5", "the next item's ISelectionItemProvider.Select (peek 40)", t => ItemAction(t, 2, WAuto.Peers.PatternInterface.SelectionItem, o => ((WAuto.Provider.ISelectionItemProvider)o).Select())),
        })
        {
            c.Unmount();
            var t = await WinShowCarousel(c, new(WPages), 1, peek: 40, row: $"W55.{sub}");
            t.Restart();
            string result;
            try
            {
                result = act(t);
            }
            catch (Exception ex) when (ex is InvalidCastException or NullReferenceException or InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException or CheckFailedException)
            {
                result = $"{ex.GetType().Name}: {ex.Message}";
            }
            var frames = await t.Frames(1800);
            WNote($"W55.{sub}", $"{what} ({result}): frames [{frames}]; events [{t.Drain()}]; ScrollToRequests {t.ScrollToRequests}; {t.State()}");
        }
        c.Unmount();
        var probe = await WinShowCarousel(c, new(WPages), 1, peek: 40, row: "W55.0");
        var listPeer = WAuto.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(probe.List);
        var children = listPeer?.GetChildren() ?? [];
        WNote("W55.0", $"the list's peer {listPeer?.GetType().Name} ({listPeer?.GetAutomationControlType()}), patterns: scroll {listPeer?.GetPattern(WAuto.Peers.PatternInterface.Scroll) is not null}, selection {listPeer?.GetPattern(WAuto.Peers.PatternInterface.Selection) is not null}; children {children.Count}: {string.Join(", ", children.Select(p => $"{p.GetType().Name} '{p.GetName()}' scrollItem {p.GetPattern(WAuto.Peers.PatternInterface.ScrollItem) is not null} selectionItem {p.GetPattern(WAuto.Peers.PatternInterface.SelectionItem) is not null} offscreen {p.IsOffscreen()}"))}");
        Check(listPeer is not null, "the list has an automation peer (positive control)");

        static WAuto.Provider.IScrollProvider ScrollProvider(WinCarTrace t) =>
            WAuto.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(t.List)?.GetPattern(WAuto.Peers.PatternInterface.Scroll) as WAuto.Provider.IScrollProvider
            ?? throw new CheckFailedException("no IScrollProvider on the list's peer");

        static string Scroll(WinCarTrace t, WAuto.ScrollAmount amount)
        {
            var p = ScrollProvider(t);
            var before = $"scrollable {p.HorizontallyScrollable}, percent {p.HorizontalScrollPercent:0.#}, view {p.HorizontalViewSize:0.#}";
            p.Scroll(amount, WAuto.ScrollAmount.NoAmount);
            return before;
        }

        static string ItemAction(WinCarTrace t, int childIndex, WAuto.Peers.PatternInterface pattern, Action<object> invoke)
        {
            var peer = WAuto.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(t.List) ?? throw new CheckFailedException("no list peer");
            var children = peer.GetChildren();
            if (children.Count <= childIndex) throw new CheckFailedException($"only {children.Count} item peers");
            var child = children[childIndex];
            var provider = child.GetPattern(pattern) ?? throw new CheckFailedException($"no {pattern} on '{child.GetName()}'");
            invoke(provider);
            return $"on '{child.GetName()}' ({childIndex} of {children.Count})";
        }
    }

    // ── W56: items changes, and what lands after them ───────────────────────────

    /// <summary>The collection operations Reactor's keyed sync makes (ItemsHost.SyncItems): removals from the end, then inserts and moves in order.</summary>
    private static void WinSyncLikeReactor(ObservableCollection<string> target, string[] items)
    {
        var wanted = items.ToHashSet();
        for (var i = target.Count - 1; i >= 0; i--)
            if (!wanted.Contains(target[i])) target.RemoveAt(i);
        for (var i = 0; i < items.Length; i++)
        {
            if (i < target.Count && target[i] == items[i]) continue;
            var found = -1;
            for (var j = i + 1; j < target.Count; j++)
                if (target[j] == items[i]) { found = j; break; }
            if (found < 0) target.Insert(i, items[i]);
            else target.Move(found, i);
        }
    }

    private static async Task WinCarouselItemsChange(FixtureContext c)
    {
        var cases = new (string Name, int At, string[] Items, int Declared)[]
        {
            ("remove the current", 2, ["p0", "p1", "p3", "p4"], 2),
            ("remove an earlier", 3, ["p1", "p2", "p3", "p4"], 2),
            ("insert before", 2, ["new", "p0", "p1", "p2", "p3", "p4"], 3),
            ("shrink below", 4, ["p0", "p1", "p2"], 2),
            ("move the current", 2, ["p2", "p0", "p1", "p3", "p4"], 0),
            ("append", 2, ["p0", "p1", "p2", "p3", "p4", "new"], 2),
            ("replace all", 3, ["y0", "y1", "y2"], 1),
        };
        var shapes = new[] { "MAUI alone", "port jump same turn", "MAUI ScrollTo jump same turn", "port jump after the barrier" };
        var summary = new List<string>();
        foreach (var mode in new[] { ItemsUpdatingScrollMode.KeepItemsInView, ItemsUpdatingScrollMode.KeepScrollOffset })
        {
            foreach (var shape in shapes)
            {
                foreach (var (name, at, next, declared) in cases)
                {
                    c.Unmount();
                    var items = new ObservableCollection<string>(WPages);
                    var t = await WinShowCarousel(c, items, at, settleMs: 0, row: "W56");
                    t.View.ItemsUpdatingScrollMode = mode;
                    await t.Frames(1500, untilRest: true);
                    if (t.Shown() is not { } before || before.Item != at)
                    {
                        // MAUI's load moved it elsewhere: bring it to the case's start first.
                        t.Scroller!.ChangeView(t.OffsetOf(at), null, null, true);
                        await t.Frames(600, untilRest: true);
                    }
                    var pitch = t.Shown()?.Pitch ?? 300;
                    var start = t.Shown();
                    t.Restart();
                    var expected = next[declared];
                    string barrier = "";
                    t.Write(() =>
                    {
                        WinSyncLikeReactor(items, next);
                        if (shape == "port jump same turn") t.Scroller!.ChangeView(declared * pitch, null, null, true);
                        if (shape == "MAUI ScrollTo jump same turn") t.View.ScrollTo(declared, position: ScrollToPosition.Center, animate: false);
                    });
                    if (shape == "port jump after the barrier")
                    {
                        // A barrier candidate: MAUI's dispatcher work (queued at Normal) drained by a Low-priority item, then
                        // the layout, then two frames with no ScrollViewer event and no offset change.
                        var queued = new TaskCompletionSource();
                        t.List.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => queued.TrySetResult());
                        await queued.Task;
                        var drainedAt = t.Ms;
                        t.List.UpdateLayout();
                        var sv = t.Scroller!;
                        var quiet = 0;
                        var lastOffset = sv.HorizontalOffset;
                        var events = t.Events.Count;
                        for (var i = 0; i < 120 && quiet < 2; i++)
                        {
                            t.ViewChangingInFrame = 0;
                            await CarouselPlatform.NextFrame();
                            t.Frame++;
                            var offset = sv.HorizontalOffset;
                            quiet = Math.Abs(offset - lastOffset) < 0.5 && t.Events.Count == events && !t.Intermediate && t.ViewChangingInFrame == 0 ? quiet + 1 : 0;
                            lastOffset = offset;
                            events = t.Events.Count;
                        }
                        barrier = $"; barrier: queue drained at {drainedAt}ms, quiet at {t.Ms}ms";
                        t.Write(() => sv.ChangeView(t.OffsetOf(declared), null, null, true));
                    }
                    var frames = await t.Frames(900);
                    var end = t.Shown();
                    var ok = end is { } e && e.Text == expected && Math.Abs(e.Delta) < 1;
                    var shownItems = frames.Split(' ').Select(f => f.Split(':')[0]).Distinct().ToList();
                    var flashedFirst = expected != next[0] && shownItems.Contains(next[0]);
                    summary.Add($"{mode}/{shape}/{name}: {(ok ? "right" : $"WRONG ({end?.Text}@{end?.Delta:0.#})")}{(flashedFirst ? ", showed the first item" : "")}");
                    WNote("W56", $"{mode} | {shape} | {name} (from {start?.Text}, declared {expected}): {(ok ? "right" : "WRONG")}{barrier}; frames [{frames}]; events [{t.Drain()}]; ScrollToRequests {t.ScrollToRequests} (in-write {t.ScrollToRequestsInWrite}, inside Scrolled {t.ScrollToRequestsInsideScrolled}); {t.State()}");
                }
            }
        }
        WNote("W56.summary", string.Join(" | ", summary));
        Check(summary.Count == 56, "every case ran (positive control)");
    }

    // ── W57: Loop ───────────────────────────────────────────────────────────────

    private static async Task WinCarouselLoop(FixtureContext c)
    {
        var t = await WinShowCarousel(c, new(WPages), 1, loop: true, row: "W57");
        var s = t.Scroller!;
        WNote("W57.1", $"loop at 1: list items {t.List.Items.Count}; containers {string.Join(" ", t.Containers().Select(x => $"{x.Text}[{x.Virtual}]@{x.Delta:0.#}"))}; {t.State()}");
        async Task Run(string sub, string what, Action act, int ms = 1500)
        {
            await t.Frames(300, untilRest: true);
            t.Restart();
            t.Write(act);
            var frames = await t.Frames(ms);
            WNote($"W57.{sub}", $"{what}: frames [{frames}]; events [{t.Drain()}]; containers {string.Join(" ", t.Containers().Select(x => $"{x.Text}[{x.Virtual}]@{x.Delta:0.#}"))}; {t.State()}");
        }
        await Run("2", "MAUI ScrollTo(4, animated)", () => t.View.ScrollTo(4, position: ScrollToPosition.Center, animate: true));
        await Run("3", "ChangeView one page forward from 4 (animated)", () => s.ChangeView(s.HorizontalOffset + (t.Shown()?.Pitch ?? 300), null, null, false));
        await Run("4", "MAUI ScrollTo(0, animated) from the wrapped 0 (no move expected)", () => t.View.ScrollTo(0, position: ScrollToPosition.Center, animate: true));
        await Run("5", "MAUI ScrollTo(3, jump)", () => t.View.ScrollTo(3, position: ScrollToPosition.Center, animate: false));
        await t.Frames(300, untilRest: true);
        t.Restart();
        var done = false;
        var sampling = t.Frames(20000, () => done);
        await WinTouch.Drag(t.List, [new Point(220, 100)], [new Point(40, 100)], steps: 6, stepMs: 8);
        await t.Frames(1);
        await Task.Delay(2500);
        done = true;
        WNote("W57.6", $"a touch swipe forward from 3: frames [{await sampling}]; events [{t.Drain()}]; {t.State()}");
        await Run("7", "Position = 2", () => t.View.Position = 2);
        Check(t.Shown() is not null, "the trace sees the containers (positive control)");
    }

    // ── W58: geometry: peek, spacing, where items rest ──────────────────────────

    private static async Task WinCarouselGeometry(FixtureContext c)
    {
        foreach (var (peek, spacing) in new[] { (0d, 8d), (40d, 0d), (40d, 10d) })
        {
            c.Unmount();
            var t = await WinShowCarousel(c, new(WPages), 0, peek: peek, spacing: spacing, row: "W58");
            var s = t.Scroller!;
            var rows = new List<string>();
            foreach (var target in new[] { 0, 1, 2, 3, 4 })
            {
                s.ChangeView(t.OffsetOf(target), null, null, true);
                await t.Frames(600, untilRest: true);
                var shown = t.Shown();
                var label = WinUITree.Walk(s).OfType<WC.TextBlock>().FirstOrDefault(x => x.Text == WPages[target]);
                var labelBounds = label is null ? default : WinUITree.Bounds(label, s);
                rows.Add($"{target}: offset {s.HorizontalOffset:0.#} shown {shown?.Text}@{shown?.Delta:0.#} pitch {shown?.Pitch:0.#} label {labelBounds.X:0.#}+{labelBounds.Width:0.#}; containers {string.Join(" ", t.Containers().Select(x => $"{x.Text}@{x.Delta:0.#}/{x.Width:0.#}"))}");
            }
            WNote("W58.1", $"peek {peek} spacing {spacing}: scrollable {s.ScrollableWidth:0.#}, extent {s.ExtentWidth:0.#}; {string.Join(" | ", rows)}");
            // Where a touch swipe rests from the middle item: the platform's snap target against the computed center.
            s.ChangeView(t.OffsetOf(2), null, null, true);
            await t.Frames(600, untilRest: true);
            foreach (var (dir, from, to) in new[] { ("forward", 220d, 40d), ("forward", 220d, 40d), ("back", 80d, 260d) })
            {
                t.Restart();
                await WinTouch.Drag(t.List, [new Point(from, 100)], [new Point(to, 100)], steps: 6, stepMs: 8);
                await t.Frames(2500, untilRest: true);
                var shown = t.Shown();
                WNote("W58.2", $"peek {peek} spacing {spacing}: a touch swipe {dir} rests at offset {s.HorizontalOffset:0.#}, shown {shown?.Text}@{shown?.Delta:0.#}; events [{t.Drain()}]");
            }
            Check(t.Shown() is not null, "the trace sees the containers (positive control)");
        }
    }
    // ── Round 2 (W59-W62): MAUI's answering scrolls suppressed ─────────────────────

    /// <summary>Snaps the scroll viewer to single pages, centered: what the layout declares and MAUI's Windows handler never applies (W52.0).</summary>
    private static void WinSnap(WinCarTrace t)
    {
        var s = t.Attach();
        s.HorizontalSnapPointsType = WC.SnapPointsType.MandatorySingle;
        s.HorizontalSnapPointsAlignment = WC.Primitives.SnapPointsAlignment.Center;
    }

    private static async Task WinQuietLoad(FixtureContext c)
    {
        // W59.1-W59.4: quiet from construction (MAUI's initial positioning suppressed too); W59.5-W59.7: only MAUI's
        // answering scrolls suppressed (inside its Scrolled dispatch), its initial positioning allowed.
        foreach (var (row, position, loop, peek, spacing, loadQuiet) in new[]
        {
            ("W59.1", 3, false, 0d, 0d, true), ("W59.2", 3, false, 40d, 8d, true), ("W59.3", 1, true, 0d, 0d, true), ("W59.4", 0, false, 0d, 0d, true),
            ("W59.5", 3, false, 0d, 0d, false), ("W59.6", 3, false, 40d, 8d, false), ("W59.7", 1, false, 0d, 0d, false),
        })
        {
            c.Unmount();
            var view = WinCarouselOf(new(WPages), position, loop, peek, spacing, quiet: true);
            var trace = new WinCarTrace(view) { Ready = !loadQuiet };
            ((WinQuietCarousel)view).QuietWhen = () => trace.InScrolled || trace.InWrite || !trace.Ready;
            c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = row }, view } });
            var samples = new List<string>();
            for (var i = 0; i < 90; i++)
            {
                await CarouselPlatform.NextFrame();
                trace.Frame++;
                if (trace.Scroller is null && view.Handler?.PlatformView is W.FrameworkElement fe && WinUITree.Walk(fe).OfType<WC.ScrollViewer>().Any()) { trace.Attach(); samples.Add($"f{trace.Frame} scroller found"); }
                if (trace.Scroller is not null)
                {
                    var now = trace.Sample();
                    if (samples.Count == 0 || !samples[^1].EndsWith(now, StringComparison.Ordinal)) samples.Add($"f{trace.Frame} {now}");
                }
            }
            WNote(row, $"quiet load (MAUI's initial positioning {(loadQuiet ? "suppressed" : "allowed")}), Position {position} loop {loop} peek {peek} spacing {spacing}: frames [{string.Join(" ", samples)}]; events [{trace.Drain()}]; {trace.Signals()}; {trace.State()}");
            // Ready: the declared position projected as a port would, a jump measured from the shown container.
            trace.Ready = true;
            trace.Restart();
            trace.Write(() => trace.Scroller!.ChangeView(trace.OffsetOf(position), null, null, true));
            var frames = await trace.Frames(900);
            WNote(row, $"then a jump to the declared {position}: frames [{frames}]; events [{trace.Drain()}]; {trace.Signals()}; {trace.State()}");
        }
        Check(s_winQuietInstalled, "the quiet mapping is installed (positive control)");
    }

    private static async Task WinQuietMotion(FixtureContext c)
    {
        foreach (var snapped in new[] { false, true })
        {
            var tag = snapped ? "snap" : "maui";
            async Task<WinCarTrace> Fresh(int position = 2, double peek = 0, double spacing = 0)
            {
                c.Unmount();
                var t = await WinShowCarousel(c, new(WPages), position, peek: peek, spacing: spacing, quiet: true, row: "W60");
                if (snapped) WinSnap(t);
                // The quiet load leaves MAUI where it was; start every row on the given item, at rest.
                t.Scroller!.ChangeView(t.OffsetOf(position), null, null, true);
                await t.Frames(600, untilRest: true);
                return t;
            }
            async Task Act(WinCarTrace t, string row, string what, Func<W.FrameworkElement, Task> act, int afterMs = 2000)
            {
                await t.Frames(300, untilRest: true);
                t.Restart();
                var done = false;
                var sampling = t.Frames(30000, () => done);
                string result = "ok";
                try { await act(t.List); }
                catch (Exception ex) when (ex is SkipException or CheckFailedException or InvalidOperationException or System.Runtime.InteropServices.COMException or InvalidCastException or NullReferenceException or ArgumentException)
                {
                    result = $"{ex.GetType().Name}: {ex.Message}";
                }
                var released = t.Ms;
                await Task.Delay(afterMs);
                done = true;
                var frames = await sampling;
                var shown = t.Shown();
                WNote($"{row}.{tag}", $"{what} ({result}; done at {released}ms): rests {shown?.Text}@{shown?.Delta:0.#} (aligned {(shown is { } x && Math.Abs(x.Delta) < 1)}); frames [{frames}]; events [{t.Drain()}]; {t.Signals()}; {t.State()}");
            }
            WinCarTrace t;
            // Projections (the port's candidate: ChangeView from the shown container).
            t = await Fresh();
            await Act(t, "W60.1", "ChangeView to item 4, animated", e => { t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(4), null, null, false)); return Task.CompletedTask; });
            await Act(t, "W60.2", "ChangeView to item 0, animated (four pages)", e => { t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(0), null, null, false)); return Task.CompletedTask; });
            await Act(t, "W60.3", "ChangeView to item 4, a jump (items not realized)", e => { t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(4), null, null, true)); return Task.CompletedTask; });
            await Act(t, "W60.4", "two animated ChangeViews in one turn (1, then 2)", e =>
            {
                var one = t.OffsetOf(1);
                var two = t.OffsetOf(2);
                t.Write(() => { t.Scroller!.ChangeView(one, null, null, false); t.Scroller!.ChangeView(two, null, null, false); });
                return Task.CompletedTask;
            });
            await Act(t, "W60.5", "an animated ChangeView to 0, superseded by one to 3 after 60 ms", async e =>
            {
                var three = t.OffsetOf(3);
                t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(0), null, null, false));
                await Task.Delay(60);
                t.Write(() => t.Scroller!.ChangeView(three, null, null, false));
            });
            await Act(t, "W60.6", "a ref's ScrollTo(1, animated), outside the write", e => { t.View.ScrollTo(1, position: ScrollToPosition.Center, animate: true); return Task.CompletedTask; });
            await Act(t, "W60.7", "a ref's Position = 3, outside the write", e => { t.View.Position = 3; return Task.CompletedTask; });
            // Input.
            t = await Fresh();
            await Act(t, "W60.10", "a touch swipe forward", e => WinTouch.Drag(e, [new Point(220, 100)], [new Point(40, 100)], steps: 6, stepMs: 8));
            t = await Fresh();
            await Act(t, "W60.11", "a touch drag of 160 DIPs held 2500 ms, released without velocity", e => WinTouch.Drag(e, [new Point(230, 100)], [new Point(70, 100)], steps: 20, stepMs: 20, holdBeforeUpMs: 2500));
            t = await Fresh();
            await Act(t, "W60.12", "a slow touch drag of 90 DIPs, held 500 ms, released", e => WinTouch.Drag(e, [new Point(200, 100)], [new Point(110, 100)], steps: 15, stepMs: 30, holdBeforeUpMs: 500));
            t = await Fresh();
            await Act(t, "W60.13", "a long touch fling back", e => WinTouch.Drag(e, [new Point(20, 100)], [new Point(280, 100)], steps: 5, stepMs: 8), afterMs: 3000);
            t = await Fresh(peek: 40, spacing: 8);
            await Act(t, "W60.14", "peek 40 spacing 8: a touch swipe forward", e => WinTouch.Drag(e, [new Point(220, 100)], [new Point(40, 100)], steps: 6, stepMs: 8));
            t = await Fresh();
            await Act(t, "W60.15", "the mouse wheel, one notch down", e => WinInput.Wheel(e, -120));
            await Act(t, "W60.16", "the horizontal wheel, one notch right", async e =>
            {
                await WinInput.MoveTo(e, new Point(e.ActualWidth / 2, e.ActualHeight / 2));
                const uint hwheel = 0x1000;
                WinNative.Send(WinNative.Mouse(hwheel) with { u = new() { mi = new() { mouseData = 120, dwFlags = hwheel } } });
                await Task.Delay(30);
            });
            t = await Fresh();
            await Act(t, "W60.17", "the shown container focused (Keyboard), then Right", async e =>
            {
                var shown = t.Shown()!.Value;
                var container = WinUITree.Walk(e).OfType<WC.ListViewItem>().FirstOrDefault(x => t.List.IndexFromContainer(x) == shown.Virtual);
                t.Add($"focus {container?.Focus(W.FocusState.Keyboard)}");
                await Task.Delay(400);
                await WinInput.Key(0x27);
            });
            t = await Fresh();
            await Act(t, "W60.18", "the scroll bar's thumb dragged 30 DIPs", async e =>
            {
                await WinInput.MoveTo(e, new Point(150, 190));
                await Task.Delay(1200);
                var thumb = WinUITree.Walk(t.Scroller!).OfType<WC.Primitives.Thumb>().FirstOrDefault(x => x.ActualWidth > 0 && x.ActualWidth < 300)
                    ?? throw new CheckFailedException("no visible thumb");
                await WinInput.Drag(thumb, new Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2), new Point(thumb.ActualWidth / 2 + 30, thumb.ActualHeight / 2), steps: 10, stepMs: 20, holdBeforeUpMs: 300);
            });
            t = await Fresh(peek: 40);
            await Act(t, "W60.19", "UIA: the list's Scroll(LargeIncrement)", e =>
            {
                var p = (WAuto.Provider.IScrollProvider)WAuto.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(e)!.GetPattern(WAuto.Peers.PatternInterface.Scroll);
                p.Scroll(WAuto.ScrollAmount.LargeIncrement, WAuto.ScrollAmount.NoAmount);
                return Task.CompletedTask;
            });
            await Act(t, "W60.20", "UIA: the next item's ScrollItem.ScrollIntoView", e =>
            {
                var peer = WAuto.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(e)!;
                var shown = t.Shown()!.Value.Item;
                ((WAuto.Provider.IScrollItemProvider)peer.GetChildren()[Math.Min(shown + 1, peer.GetChildren().Count - 1)].GetPattern(WAuto.Peers.PatternInterface.ScrollItem)).ScrollIntoView();
                return Task.CompletedTask;
            });
            await Act(t, "W60.21", "UIA: SetScrollPercent(30)", e =>
            {
                var p = (WAuto.Provider.IScrollProvider)WAuto.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(e)!.GetPattern(WAuto.Peers.PatternInterface.Scroll);
                p.SetScrollPercent(30, WAuto.ScrollPatternIdentifiers.NoScroll);
                return Task.CompletedTask;
            });
            // A finger held while a write arrives: the write moves the content under it (W54.12), quiet or not.
            t = await Fresh();
            await Act(t, "W60.22", "a touch hold with an animated ChangeView to item 4 during it", async e =>
            {
                var gesture = WinTouch.Gestures + 1;
                var drag = WinTouch.Drag(e, [new Point(230, 100)], [new Point(150, 100)], steps: 10, stepMs: 20, holdBeforeUpMs: 2000);
                try
                {
                    // Read or write first, check after (as in W54.12).
                    await Task.Delay(700);
                    var before = t.Sample();
                    HeldContacts(gesture, "after the first read");
                    t.Add($"during the hold (contacts down): {before}");
                    t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(4), null, null, false));
                    HeldContacts(gesture, "after the write");
                    while (WinTouch.IsDown(gesture)) Thread.Sleep(10); Thread.Sleep(100); // Diagnostics: a late stall past the release.
                    await Task.Delay(500);
                    var after = t.Sample();
                    HeldContacts(gesture, "after the read that follows the write");
                    t.Add($"after the write, during the hold: {after}");
                }
                finally
                {
                    await drag;
                }
            });
        }
        Check(s_winQuietInstalled, "the quiet mapping is installed (positive control)");
    }

    private static async Task WinQuietItemsChange(FixtureContext c)
    {
        var cases = new (string Name, int At, string[] Items, int Declared)[]
        {
            ("remove the current", 2, ["p0", "p1", "p3", "p4"], 2),
            ("remove an earlier", 3, ["p1", "p2", "p3", "p4"], 2),
            ("insert before", 2, ["new", "p0", "p1", "p2", "p3", "p4"], 3),
            ("shrink below", 4, ["p0", "p1", "p2"], 2),
            ("move the current", 2, ["p2", "p0", "p1", "p3", "p4"], 0),
            ("append", 2, ["p0", "p1", "p2", "p3", "p4", "new"], 2),
            ("replace all", 3, ["y0", "y1", "y2"], 1),
        };
        // The controller's shape: a same-turn jump with the publication, then, at the barrier, a jump again only if the
        // declared item isn't shown centered. And each half alone.
        var shapes = new[] { "same-turn jump, then the barrier's check", "same-turn jump only", "barrier jump only" };
        var summary = new List<string>();
        foreach (var mode in new[] { ItemsUpdatingScrollMode.KeepItemsInView, ItemsUpdatingScrollMode.KeepScrollOffset })
        {
            foreach (var shape in shapes)
            {
                foreach (var (name, at, next, declared) in cases)
                {
                    c.Unmount();
                    var items = new ObservableCollection<string>(WPages);
                    var t = await WinShowCarousel(c, items, at, settleMs: 300, row: "W61", quiet: true);
                    t.View.ItemsUpdatingScrollMode = mode;
                    t.Scroller!.ChangeView(t.OffsetOf(at), null, null, true);
                    await t.Frames(800, untilRest: true);
                    var start = t.Shown();
                    var pitch = start?.Pitch ?? 300;
                    t.Restart();
                    var expected = next[declared];
                    var jumps = 0;
                    t.Write(() =>
                    {
                        WinSyncLikeReactor(items, next);
                        if (shape != "barrier jump only") { t.Scroller!.ChangeView(declared * pitch, null, null, true); jumps++; }
                    });
                    var queued = new TaskCompletionSource();
                    t.List.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => queued.TrySetResult());
                    await queued.Task;
                    var drainedAt = t.Ms;
                    var sv = t.Scroller!;
                    var quiet = 0;
                    var lastSample = "";
                    var events = t.Events.Count;
                    var shownDuring = new List<string>();
                    for (var i = 0; i < 120 && quiet < 2; i++)
                    {
                        t.ViewChangingInFrame = 0;
                        await CarouselPlatform.NextFrame();
                        t.Frame++;
                        var sample = t.Sample();
                        shownDuring.Add(sample);
                        quiet = sample == lastSample && t.Events.Count == events && !t.Intermediate && t.ViewChangingInFrame == 0 ? quiet + 1 : 0;
                        lastSample = sample;
                        events = t.Events.Count;
                    }
                    var barrierAt = t.Ms;
                    var atBarrier = t.Shown();
                    if (shape != "same-turn jump only" && (atBarrier is not { } b || b.Text != expected || Math.Abs(b.Delta) >= 1))
                    {
                        t.Write(() => sv.ChangeView(t.OffsetOf(declared), null, null, true));
                        jumps++;
                    }
                    var frames = await t.Frames(700);
                    var end = t.Shown();
                    var ok = end is { } e && e.Text == expected && Math.Abs(e.Delta) < 1;
                    var seen = shownDuring.Concat(frames.Split(' ')).Select(f => f.Split(':')[0]).Distinct().ToList();
                    var flashedFirst = expected != next[0] && seen.Contains(next[0]);
                    summary.Add($"{mode}/{shape}/{name}: {(ok ? "right" : $"WRONG ({end?.Text}@{end?.Delta:0.#})")}{(flashedFirst ? ", showed the first item" : "")}, jumps {jumps}");
                    WNote("W61", $"{mode} | {shape} | {name} (from {start?.Text}, declared {expected}): {(ok ? "right" : "WRONG")}; queue drained {drainedAt}ms, quiet {barrierAt}ms, at the barrier {atBarrier?.Text}@{atBarrier?.Delta:0.#}; until the barrier [{string.Join(" ", shownDuring)}]; after [{frames}]; events [{t.Drain()}]; {t.Signals()}; {t.State()}");
                }
            }
        }
        WNote("W61.summary", string.Join(" | ", summary));
        Check(summary.Count == 42, "every case ran (positive control)");
    }

    private static async Task WinLayoutChanges(FixtureContext c)
    {
        foreach (var (sub, what, change) in new (string, string, Action<WinCarTrace>)[]
        {
            ("1", "PeekAreaInsets 0 → 40", t => t.View.PeekAreaInsets = new Thickness(40, 0)),
            ("2", "ItemsLayout replaced with ItemSpacing 10", t => WinShape(t.View, t.View.Loop, t.View.PeekAreaInsets.Left, 10, template: false)),
            ("3", "Loop false → true", t => t.View.Loop = true),
            ("4", "Loop false → true, then the handler's PeekAreaInsets mapping run (UpdateValue)", t => { t.View.Loop = true; t.View.Handler?.UpdateValue(nameof(MauiCarouselView.PeekAreaInsets)); }),
            ("5", "ItemSpacing 10 and a container style with its padding, then UpdateValue(PeekAreaInsets)", t =>
            {
                WinShape(t.View, t.View.Loop, t.View.PeekAreaInsets.Left, 10, template: false);
                var style = new W.Style(typeof(WC.ListViewItem));
                style.Setters.Add(new W.Setter(WC.Control.PaddingProperty, new W.Thickness { Left = 5, Right = 5 }));
                t.List.ItemContainerStyle = style;
                t.View.Handler?.UpdateValue(nameof(MauiCarouselView.PeekAreaInsets));
            }),
        })
        {
            c.Unmount();
            var t = await WinShowCarousel(c, new(WPages), 3, quiet: true, row: $"W62.{sub}");
            t.Scroller!.ChangeView(t.OffsetOf(3), null, null, true);
            await t.Frames(800, untilRest: true);
            var native = t.View.Handler?.PlatformView;
            var before = $"padding {t.List.Padding}, containers {string.Join(" ", t.Containers().Select(x => $"{x.Text}[{x.Virtual}]@{x.Delta:0.#}/{x.Width:0.#}"))}, items {t.List.Items.Count}, {t.State()}";
            t.Restart();
            t.Write(() => change(t));
            var frames = await t.Frames(1200);
            var container = WinUITree.Walk(t.List).OfType<WC.ListViewItem>().FirstOrDefault();
            WNote($"W62.{sub}", $"{what}: before: {before}; frames [{frames}]; events [{t.Drain()}]; after: same native {ReferenceEquals(native, t.View.Handler?.PlatformView)}, padding {t.List.Padding}, container padding {container?.Padding}, containers {string.Join(" ", t.Containers().Select(x => $"{x.Text}[{x.Virtual}]@{x.Delta:0.#}/{x.Width:0.#}"))}, items {t.List.Items.Count}, {t.Signals()}; {t.State()}");
        }
        Check(s_winQuietInstalled, "the quiet mapping is installed (positive control)");
    }
    /// <summary>
    /// W63: the declared position placed by a port before the first frame shows anything, with MAUI quiet from construction
    /// (W59.1): which hook is early enough that no rendered frame shows item 0. Each rendered frame is sampled from the
    /// first one (CompositionTarget.Rendering), whatever the trace sees.
    /// </summary>
    private static async Task WinInitialPosition(FixtureContext c)
    {
        foreach (var hook in new[] { "the list's Loaded", "the scroll viewer's Loaded", "the scroll viewer's first SizeChanged", "the list's first LayoutUpdated with a viewport" })
        {
            foreach (var (position, loop, peek) in new[] { (3, false, 0d), (3, false, 40d), (1, true, 0d) })
            {
                c.Unmount();
                var view = WinCarouselOf(new(WPages), position, loop, peek, 0, quiet: true);
                var trace = new WinCarTrace(view);
                ((WinQuietCarousel)view).QuietWhen = () => trace.InScrolled || trace.InWrite || !trace.Ready;
                var frames = new List<string>();
                var placed = "";
                var done = false;
                void Place(string why)
                {
                    if (placed.Length > 0) return;
                    var list = (WC.ListViewBase)view.Handler!.PlatformView!;
                    var sv = WinUITree.Walk(list).OfType<WC.ScrollViewer>().FirstOrDefault();
                    if (sv is null || sv.ViewportWidth <= 0) return;
                    var pitch = sv.ViewportWidth - view.PeekAreaInsets.Left - view.PeekAreaInsets.Right;
                    var target = loop ? double.NaN : position * pitch;
                    var changed = !loop && sv.ChangeView(target, null, null, true);
                    placed = $"{why} at {trace.Ms}ms: viewport {sv.ViewportWidth:0}, offset {sv.HorizontalOffset:0.#}, target {target:0.#}, ChangeView {changed}";
                }
                EventHandler<object> rendering = (_, _) =>
                {
                    if (done) return;
                    trace.Frame++;
                    if (view.Handler?.PlatformView is WC.ListViewBase l && WinUITree.Walk(l).OfType<WC.ScrollViewer>().Any())
                    {
                        trace.Attach();
                        var now = trace.Sample();
                        if (frames.Count == 0 || !frames[^1].EndsWith(now, StringComparison.Ordinal)) frames.Add($"f{trace.Frame} {now}");
                    }
                    else if (frames.Count == 0 || frames[^1] != $"no scroller") frames.Add("no scroller");
                };
                Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += rendering;
                view.HandlerChanged += (_, _) =>
                {
                    if (view.Handler?.PlatformView is not WC.ListViewBase list) return;
                    switch (hook)
                    {
                        case "the list's Loaded":
                            list.Loaded += (_, _) => Place("list Loaded");
                            break;
                        case "the scroll viewer's Loaded":
                            list.Loaded += (_, _) =>
                            {
                                var sv = WinUITree.Walk(list).OfType<WC.ScrollViewer>().FirstOrDefault();
                                if (sv is null) { placed = "no scroll viewer at the list's Loaded"; return; }
                                if (sv.IsLoaded) Place("scroll viewer already loaded");
                                else sv.Loaded += (_, _) => Place("scroll viewer Loaded");
                            };
                            break;
                        case "the scroll viewer's first SizeChanged":
                            list.Loaded += (_, _) =>
                            {
                                var sv = WinUITree.Walk(list).OfType<WC.ScrollViewer>().FirstOrDefault();
                                if (sv is null) { placed = "no scroll viewer at the list's Loaded"; return; }
                                if (sv.ViewportWidth > 0) Place("scroll viewer sized at the list's Loaded");
                                else sv.SizeChanged += (_, _) => Place("scroll viewer SizeChanged");
                            };
                            break;
                        default:
                            list.LayoutUpdated += (_, _) => Place("list LayoutUpdated");
                            break;
                    }
                };
                c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = "W63" }, view } });
                await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the carousel to load", 10000);
                await Task.Delay(900);
                done = true;
                Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= rendering;
                trace.Ready = true;
                var first = frames.FirstOrDefault(f => f.StartsWith('f')) ?? "-";
                var expected = WPages[position];
                var wrongFrames = frames.Where(f => f.StartsWith('f') && !f.Contains($" {expected}:", StringComparison.Ordinal)).ToList();
                WNote("W63", $"{hook} | Position {position} loop {loop} peek {peek}: placed [{(placed.Length > 0 ? placed : "never")}]; first frame {first}; frames not showing {expected}: {wrongFrames.Count} [{string.Join(" ", wrongFrames)}]; frames [{string.Join(" ", frames)}]; events [{trace.Drain()}]; {(trace.Scroller is null ? "" : trace.State())}");
            }
        }
        Check(s_winQuietInstalled, "the quiet mapping is installed (positive control)");
    }
#endif
}
