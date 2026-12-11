#if WINDOWS
using System.Collections.Specialized;
using Microsoft.UI.Reactor.Core.Diagnostics;
using MauiCarouselView = Microsoft.Maui.Controls.CarouselView;
using MauiCarouselHandler = Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler;
using W = Microsoft.UI.Xaml;
using WAutomation = Microsoft.UI.Xaml.Automation;
using WC = Microsoft.UI.Xaml.Controls;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Spec 908 WCP2: MAUI's Windows carousel handler, subclassed for Reactor's carousel (registered by <c>UseReactor</c>). Its
/// three entry points into MAUI's answering code are bracketed by subscriptions made in the statement before and after
/// MAUI's own, so nothing else can be subscribed in between; its own mapper wraps <c>Position</c> and <c>CurrentItem</c>, so
/// MAUI's own writes are told apart (<see cref="MauiWriteOwners"/>) and their scroll skipped. During Reactor's projections
/// MAUI's <c>Scrolled</c> answer is neutralized at its source: the centre its handler reads is -1, for it alone.
/// </summary>
internal sealed class ReactorCarouselViewHandler : MauiCarouselHandler
{
    private static readonly PropertyMapper<MauiCarouselView, MauiCarouselHandler> s_mapper = new(MauiCarouselHandler.Mapper)
    {
        [MauiCarouselView.PositionProperty.PropertyName] = static (h, v) => Map(h, v, MauiWriteOwners.Position, MauiCarouselHandler.MapPosition),
        [MauiCarouselView.CurrentItemProperty.PropertyName] = static (h, v) => Map(h, v, MauiWriteOwners.CurrentItem, MauiCarouselHandler.MapCurrentItem),
    };

    private readonly Stack<int> _centres = new();
    private INotifyCollectionChanged? _source;
    private WC.ScrollViewer? _scrollViewer;

    public ReactorCarouselViewHandler() : base(s_mapper) { }

    /// <summary>The scroll viewer MAUI found in its list's template; <see langword="null"/> until then.</summary>
    internal WC.ScrollViewer? ScrollViewer => _scrollViewer;

    /// <summary>MAUI found its scroll viewer (the port waits for it).</summary>
    internal event Action<WC.ScrollViewer>? ScrollViewerFound;

    private MauiWriteOwners? Owners => (VirtualView as ReactorCarouselView)?.Owners;

    private static void Map(MauiCarouselHandler handler, MauiCarouselView view, string property, Action<MauiCarouselHandler, MauiCarouselView> maui)
    {
        if (view is not ReactorCarouselView reactor)
        {
            maui(handler, view);
            return;
        }
        var owners = reactor.Owners;
        var skip = owners.Begin(property, property == MauiWriteOwners.Position ? view.Position : view.CurrentItem);
        var outer = reactor.MappingCurrentItem;
        if (property == MauiWriteOwners.CurrentItem) reactor.MappingCurrentItem = view.CurrentItem;
        try
        {
            if (!skip) maui(handler, view);
        }
        finally
        {
            reactor.MappingCurrentItem = outer;
            owners.End();
        }
    }

    private void ScrolledOpen(object? sender, ItemsViewScrolledEventArgs e)
    {
        _centres.Push(e.CenterItemIndex);
        if (Owners is not { } owners) return;
        owners.OpenBracket();
        if (owners.Neutralizing())
        {
            e.CenterItemIndex = -1;
            owners.Neutralized++;
        }
    }

    private void ScrolledClose(object? sender, ItemsViewScrolledEventArgs e)
    {
        if (_centres.Count > 0) e.CenterItemIndex = _centres.Pop();
        Owners?.CloseBracket();
    }

    private void SizeOpen(object sender, W.SizeChangedEventArgs e) => Owners?.OpenBracket();

    private void SizeClose(object sender, W.SizeChangedEventArgs e) => Owners?.CloseBracket();

    private void ItemsOpen(object? sender, NotifyCollectionChangedEventArgs e) => Owners?.OpenBracket();

    private void ItemsClose(object? sender, NotifyCollectionChangedEventArgs e) => Owners?.CloseBracket();

    protected override void ConnectHandler(WC.ListViewBase platformView)
    {
        if (Owners is { } owners)
        {
            owners.Reset();
            owners.Active = true;
        }
        // MAUI's ConnectHandler subscribes Scrolled, then the list's SizeChanged, as its first statements.
        VirtualView.Scrolled += ScrolledOpen;
        platformView.SizeChanged += SizeOpen;
        base.ConnectHandler(platformView);
        VirtualView.Scrolled += ScrolledClose;
        platformView.SizeChanged += SizeClose;
    }

    protected override void DisconnectHandler(WC.ListViewBase platformView)
    {
        VirtualView.Scrolled -= ScrolledOpen;
        VirtualView.Scrolled -= ScrolledClose;
        platformView.SizeChanged -= SizeOpen;
        platformView.SizeChanged -= SizeClose;
        DetachSource();
        if (_scrollViewer is not null)
        {
            _scrollViewer.SizeChanged -= SizeOpen;
            _scrollViewer.SizeChanged -= SizeClose;
            _scrollViewer = null;
        }
        base.DisconnectHandler(platformView);
        if (Owners is { } owners)
        {
            owners.Active = false;
            owners.Reset();
        }
    }

    protected override void OnScrollViewerFound(WC.ScrollViewer scrollViewer)
    {
        // MAUI's subscribes the scroll viewer's SizeChanged inside.
        scrollViewer.SizeChanged += SizeOpen;
        base.OnScrollViewerFound(scrollViewer);
        scrollViewer.SizeChanged += SizeClose;
        _scrollViewer = scrollViewer;
        ScrollViewerFound?.Invoke(scrollViewer);
    }

    protected override W.Data.CollectionViewSource CreateCollectionViewSource()
    {
        DetachSource();
        _source = VirtualView.ItemsSource as INotifyCollectionChanged;
        // MAUI's template collection subscribes to the items source inside base: the opener just before, the closer after.
        if (_source is not null) _source.CollectionChanged += ItemsOpen;
        var result = base.CreateCollectionViewSource();
        if (_source is not null) _source.CollectionChanged += ItemsClose;
        return result;
    }

    /// <summary>
    /// Spec 908 §5.7 as built: an index (or item) request on Reactor's carousel, once its port is ready, is served through the
    /// scroll viewer (<see cref="WinUICarouselPort.AppScroll"/>); before that, and for an item MAUI doesn't have, MAUI's own.
    /// </summary>
    protected override Task ScrollTo(ScrollToRequestEventArgs args)
    {
        if (VirtualView is ReactorCarouselView view && view.Controller.Port is WinUICarouselPort port)
        {
            var index = args.Mode == ScrollToMode.Position ? args.Index : args.Item is ItemBox box ? view.Host.Items.IndexOf(box) : -1;
            // MAUI's CurrentItem mapping asks for the item's index in MAUI's own view of the items, which an app's write made
            // during a collection change (before MAUI's handler of it) finds stale: the item's index now.
            if (view.MappingCurrentItem is ItemBox current && view.Host.Items.IndexOf(current) is var now and >= 0) index = now;
            if (index >= 0 && port.AppScroll(index, args.IsAnimated)) return Task.CompletedTask;
        }
        return base.ScrollTo(args);
    }

    private void DetachSource()
    {
        if (_source is null) return;
        _source.CollectionChanged -= ItemsOpen;
        _source.CollectionChanged -= ItemsClose;
        _source = null;
    }

    /// <summary>
    /// Spec 908 WCP8: MAUI's Windows handler ignores a new <c>Loop</c> and a new spacing after creation. The container style
    /// carries the spacing (MAUI's <c>GetItemContainerStyle</c> shape), the scroll bars hide for <c>Loop</c> (MAUI's
    /// <c>UpdateScrollBarVisibilityForLoop</c>), and MAUI's own <c>PeekAreaInsets</c> mapping rebuilds its item source with both.
    /// </summary>
    internal void RefreshLayout(bool loop, double spacing)
    {
        if (PlatformView is not { } list) return;
        var half = spacing > 0 ? spacing / 2 : 0;
        var style = new W.Style(typeof(WC.ListViewItem));
        style.Setters.Add(new W.Setter(WC.Control.PaddingProperty, new W.Thickness(half, 0, half, 0)));
        list.ItemContainerStyle = style;
        if (_scrollViewer is { } sv)
            sv.HorizontalScrollBarVisibility = loop ? WC.ScrollBarVisibility.Hidden : WC.ScrollBarVisibility.Auto;
        UpdateValue(MauiCarouselView.PeekAreaInsetsProperty.PropertyName);
    }
}

/// <summary>Test seams for the placement's forced cases (spec 908 §5.7, <c>CarouselView_Placement_Watchdog_Windows</c>).</summary>
internal static class CarouselPlacementSeams
{
    /// <summary>Holds the reveal back (the hidden period kept open for a check); the watchdog still runs unless disabled.</summary>
    public static bool HoldReveal;

    /// <summary>The watchdog off (with <see cref="HoldReveal"/>, the hidden period lasts as long as a test needs).</summary>
    public static bool NoWatchdog;

    /// <summary>The content never counts as bound.</summary>
    public static bool NeverBound;

    /// <summary>Each placement jump lands this many pages off, alternately ahead and behind (the jumps never converge).</summary>
    public static int JumpOffByPages;

    /// <summary>The port's layout handler is never attached (layout "stops" for the placement).</summary>
    public static bool NoLayout;

    /// <summary>Ports created while set keep a trace of their steps (<see cref="WinUICarouselPort.Trace"/>).</summary>
    public static bool Trace;

    /// <summary>Runs as a placement starts (a test stalls the UI thread from here).</summary>
    public static Action? OnPlacementStart;

    /// <summary>Runs as an items barrier is issued (a test stalls the UI thread before its completion from here).</summary>
    public static Action? OnBarrier;

    public static void Reset()
    {
        HoldReveal = false;
        NoWatchdog = false;
        NeverBound = false;
        JumpOffByPages = 0;
        NoLayout = false;
        OnPlacementStart = null;
        OnBarrier = null;
    }
}

/// <summary>
/// Spec 908 §5.7: the carousel's Windows port, on the <c>ListViewBase</c> MAUI creates (its <see cref="Owner"/>) and its
/// <c>ScrollViewer</c>. Projections go through <c>ChangeView</c> (WCP3); the initial placement isolates the list until it shows
/// the declared item (WCP6); the barrier is a low-priority callback with a layout (WCP7c).
/// </summary>
internal sealed class WinUICarouselPort : ICarouselPort, IDisposable
{
    internal const int WatchdogFrames = 30;
    internal static readonly TimeSpan WatchdogTime = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan WatchdogRecheck = TimeSpan.FromMilliseconds(50);
    private const int WatchdogMinFrames = 3;
    private static readonly TimeSpan s_barrierBound = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan s_frameFallback = TimeSpan.FromMilliseconds(250);

    private readonly ReactorCarouselView _view;
    private readonly ReactorCarouselViewHandler _handler;
    private readonly WC.ListViewBase _list;
    private readonly ScrollViewerMotion _motion = new();
    private readonly OwnScrollPending _own = new(global::System.Diagnostics.Stopwatch.GetTimestamp, ScrollBridge.SettleBound);
    private readonly List<OwnedNativeValue> _isolation = [];
    private WC.ScrollViewer? _sv;
    private long _offsetToken = -1;
    private Action? _onInteraction;
    private CarouselOwnCall? _projection;
    private bool _ownJump;
    private int _ownRaw = -1;
    private double? _appTarget;
    private OwnedNativeValue? _landingHide;
    private bool _barrierHide;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _landingTimer;
    private int _appRetries;
    private (int Index, bool Animate)? _deferredApp;
    private bool _barrierPending;
    private bool _disposed;

    // ── The initial placement (WCP6) ──
    private CarouselPlacement? _placement;
    private bool _ready;
    private bool _layoutSeen;
    private bool _subtreeExcluded;
    private int _watchdogFrames;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _watchdogTimer;
    private bool _watchdogOnFrames;
    private int _layoutPasses;
    private double? _offsetAtJump;
    private int _jumpPass;
    private readonly long _created = global::System.Diagnostics.Stopwatch.GetTimestamp();

    /// <summary>The port's steps, when <see cref="CarouselPlacementSeams.Trace"/> was set at its creation (device tests).</summary>
    internal List<string>? Trace { get; }

    private void Log(string what)
    {
        if (Trace is not { Count: < 600 } trace) return;
        var ms = global::System.Diagnostics.Stopwatch.GetElapsedTime(_created).TotalMilliseconds;
        trace.Add($"{ms:0}ms {what}");
    }

    public WinUICarouselPort(ReactorCarouselView view, ReactorCarouselViewHandler handler, WC.ListViewBase list)
    {
        _view = view;
        _handler = handler;
        _list = list;
        if (CarouselPlacementSeams.Trace) Trace = [];
        view.Owners.Neutralizing = () => !_disposed && (Placing || _projection is { Superseded: false } && _own.Target is not null || _appTarget is not null);
        list.ContainerContentChanging += OnContainerContentChanging;
        if (handler.ScrollViewer is { } found) Attach(found);
        else handler.ScrollViewerFound += Attach;
    }

    public object? Owner => _view.Handler?.PlatformView;

    public bool JumpsInTheSameTurn => false;

    // Witnesses for the device tests.
    internal bool Placing => _placement is not null;
    internal bool Ready => _ready;
    internal int Expiries { get; private set; }
    internal string? LastExpiry { get; private set; }
    internal int PlacementJumps => _placement?.Jumps ?? _lastJumps;
    private int _lastJumps;
    internal WC.ScrollViewer? ScrollViewer => _sv;

    private void Attach(WC.ScrollViewer sv)
    {
        if (_disposed || ReferenceEquals(sv, _sv)) return;
        _handler.ScrollViewerFound -= Attach;
        _sv = sv;
        sv.DirectManipulationStarted += OnManipulationStarted;
        sv.DirectManipulationCompleted += OnManipulationCompleted;
        sv.ViewChanging += OnViewChanging;
        sv.ViewChanged += OnViewChanged;
        _offsetToken = sv.RegisterPropertyChangedCallback(WC.ScrollViewer.HorizontalOffsetProperty, OnOffset);
        if (sv.IsLoaded) BeginPlacement();
        else sv.Loaded += OnScrollViewerLoaded;
    }

    private void OnScrollViewerLoaded(object sender, W.RoutedEventArgs e)
    {
        ((WC.ScrollViewer)sender).Loaded -= OnScrollViewerLoaded;
        BeginPlacement();
    }

    private void OnManipulationStarted(object? sender, object e)
    {
        Log("manipulation started");
        ReleaseLandingHide("a manipulation");
        _appTarget = null;
        _motion.ManipulationStarted();
        _own.ManipulationStarted();
        _onInteraction?.Invoke();
    }

    private void OnManipulationCompleted(object? sender, object e)
    {
        Log("manipulation completed");
        _motion.ManipulationCompleted();
        _onInteraction?.Invoke();
    }

    private void OnViewChanging(object? sender, WC.ScrollViewerViewChangingEventArgs e)
    {
        _motion.ViewChanging(e.IsInertial);
        _onInteraction?.Invoke();
    }

    private void OnViewChanged(object? sender, WC.ScrollViewerViewChangedEventArgs e)
    {
        if (!e.IsIntermediate) Log($"view changed (final) at {_sv?.HorizontalOffset:0.#}");
        if (!e.IsIntermediate && _landingHide is not null && _projection is { } landing && Sample() is { Aligned: true } there && there.Shown == landing.Target)
            ReleaseLandingHide("landed");
        _motion.ViewChanged(e.IsIntermediate);
        _own.ViewChanged(e.IsIntermediate);
        // The projection (or an app's scroll) landed or stopped: MAUI's Scrolled answers again (it reads the target, which its
        // Position already holds).
        if (!e.IsIntermediate && _own.Target is { } target && _sv is { } sv && Math.Abs(sv.HorizontalOffset - target) <= 0.5) _projection = null;
        if (!e.IsIntermediate && _appTarget is { } appTarget && _sv is { } at && Math.Abs(at.HorizontalOffset - appTarget) > 0.5 && _appRetries < 2)
        {
            // An animation to an item the panel hadn't measured stops at its estimated end (run 48818160883: 776 for 1200):
            // asked again from there, as the controller asks its own projections again.
            _appRetries++;
            Log($"the app's scroll stopped at {at.HorizontalOffset:0.#} short of {appTarget:0.#}: asked again");
            at.ChangeView(appTarget, null, null, false);
            _onInteraction?.Invoke();
            return;
        }
        if (!e.IsIntermediate && _appTarget is not null)
        {
            _appTarget = null;
            // Landed: MAUI's Position follows, as its own answer would (its write: a top-level change in a bracket). Not
            // written up front: inside an app's CurrentItem mapping that write would be the app's, and made in the middle of
            // a collection change it would be in MAUI's stale index space (run 48795377937).
            if (Measure() is { } landed && _view.Position != landed.Index)
            {
                _view.Owners.OpenBracket();
                try
                {
                    _view.Position = landed.Index;
                }
                finally
                {
                    _view.Owners.CloseBracket();
                }
            }
        }
        _onInteraction?.Invoke();
    }

    private void OnOffset(W.DependencyObject sender, W.DependencyProperty property) => _onInteraction?.Invoke();

    // ── Readings (WCP1) ──────────────────────────────────────────────────────

    private int Count => _view.Host.Items.Count;

    private double Pitch(WC.ScrollViewer sv) =>
        CarouselPaging.Pitch(sv.ViewportWidth, _view.PeekAreaInsets.Left, _view.PeekAreaInsets.Right);

    public CarouselSample? Sample()
    {
        if (_disposed || !_ready || Measure() is not { } m || _sv is not { } sv) return null;
        return new CarouselSample(m.Index, Math.Abs(m.Distance) < CarouselPaging.AlignTolerance(sv.HorizontalOffset), m.Distance, _motion.Moving, _motion.UserDragging);
    }

    /// <summary>
    /// Spec 908 WCP1 as built: of the item containers in view, the one whose centre is nearest the viewport's, by the list's
    /// own index for it (<c>IndexFromContainer</c>; looping, modulo the count): its index and its centre's distance. Not the
    /// cells' items (a cell keeps a removed item until MAUI rebinds it), not containers out of view (recycled ones keep stale
    /// positions), not MAUI's geometry alone (the panel estimates its extent and anchors its content: run 48792035325).
    /// </summary>
    private (int Raw, int Index, double Distance, WC.ListViewItem Container)? Measure()
    {
        if (_sv is not { } sv || !_list.IsLoaded || sv.ViewportWidth <= 0 || _list.ItemsPanelRoot is not { } panel) return null;
        var count = Count;
        if (count == 0) return null;
        var width = sv.ViewportWidth;
        WC.ListViewItem? best = null;
        var bestDistance = double.MaxValue;
        foreach (var child in panel.Children)
        {
            if (child is not WC.ListViewItem container || container.ActualWidth <= 0 || container.Visibility != W.Visibility.Visible) continue;
            double left;
            try
            {
                left = container.TransformToVisual(sv).TransformPoint(default).X;
            }
            catch (ArgumentException)
            {
                continue;
            }
            if (left + container.ActualWidth <= 0 || left >= width) continue;
            var distance = left + container.ActualWidth / 2 - width / 2;
            if (Math.Abs(distance) < Math.Abs(bestDistance))
            {
                bestDistance = distance;
                best = container;
            }
        }
        if (best is null) return null;
        var raw = _list.IndexFromContainer(best);
        if (raw < 0) return null;
        var index = _view.Loop ? raw % count : raw;
        if (index >= count) return null;
        return (raw, index, bestDistance, best);
    }

    // Centres the list's item `raw` at `target`: directly where the scroll viewer reaches it, else realized first (the panel's
    // estimated extent can stop a jump short: run 48788311009, "shrink below", 388 for 600), then centred by its container.
    private void JumpTo(WC.ScrollViewer sv, int raw, double target)
    {
        if (target <= sv.ScrollableWidth + 0.5 || raw < 0 || raw >= _list.Items.Count || CarouselPlacementSeams.JumpOffByPages != 0)
        {
            sv.ChangeView(target, null, null, true);
            return;
        }
        Log($"{target:0.#} is past the estimated end {sv.ScrollableWidth:0.#}: item {raw} realized first");
        _list.ScrollIntoView(_list.Items[raw], WC.ScrollIntoViewAlignment.Leading);
        _list.UpdateLayout();
        if (_list.ContainerFromIndex(raw) is WC.ListViewItem container && container.ActualWidth > 0)
        {
            var left = container.TransformToVisual(sv).TransformPoint(default).X;
            sv.ChangeView(sv.HorizontalOffset + left + container.ActualWidth / 2 - sv.ViewportWidth / 2, null, null, true);
            return;
        }
        sv.ChangeView(target, null, null, true);
    }

    // The nearest item container above a cell's platform view, inside this list.
    private WC.ListViewItem? Container(W.FrameworkElement native)
    {
        for (W.DependencyObject? node = native; node is not null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
        {
            if (node is WC.ListViewItem item) return item;
            if (ReferenceEquals(node, _list)) return null;
        }
        return null;
    }

    // ── Projections (WCP3, WCP2.5, WCP13) ────────────────────────────────────

    public void ScrollTo(int index, bool animate, CarouselOwnCall call)
    {
        if (_disposed || _sv is not { } sv || Sample() is not { } shown || Measure() is not { } m) return;
        var count = Count;
        if (index < 0 || index >= count) return;
        var target = CarouselPaging.Target(sv.HorizontalOffset, shown.Shown, shown.Offset, index, count, _view.Loop, Pitch(sv));
        var raw = m.Raw + (int)Math.Round((target - sv.HorizontalOffset - shown.Offset) / Pitch(sv));
        // (i) the neutralization armed, tied to the call; (ii) Reactor's Position := target, one Reactor change, its
        // CurrentItem mapping skipped (app code can run here); (iii) superseded meanwhile: nothing issued; (iv) ChangeView.
        _projection = call;
        _own.Start(target);
        _ownJump = !animate;
        _view.Owners.OwnSet(MauiWriteOwners.Position, index, () => _view.Position = index);
        if (!call.TryIssue())
        {
            Log($"scroll to {index} superseded by the app's command to {call.AppIndex}: withheld");
            _projection = null;
            _own.Cancel();
            return;
        }
        Log($"scroll to {index} ({(animate ? "animated" : "jump")}) from {shown.Shown}@{shown.Offset:0.#}: offset {sv.HorizontalOffset:0.#} -> {target:0.#}{(call.Replay ? " (the app's, re-issued)" : "")}");
        _ownRaw = raw;
        if (animate) sv.ChangeView(target, null, null, false);
        else JumpTo(sv, raw, target);
    }

    /// <summary>
    /// Spec 908 §5.7 as built: MAUI's <c>ScrollTo</c> for an item index on Reactor's carousel (an app's ref command, or MAUI's
    /// answer to an app's <c>Position</c> or <c>CurrentItem</c> write), served through the scroll viewer as Reactor's own
    /// projections are (WCP3): MAUI's commits the position, then jumps to the item, measures, jumps back and animates by the
    /// measured distance, and lands short or elsewhere when anything moves the list in between (runs 48788311009: 1030 for
    /// 1200, 812 then 600, 0 for 900). MAUI's <c>Scrolled</c> answers are neutralized until it lands, as its own
    /// <c>_gotoPosition</c> guard does for its scroll. Returns false where the port can't (not ready): MAUI's own runs.
    /// </summary>
    internal bool AppScroll(int index, bool animate)
    {
        if (_disposed || _sv is not { } sv) return false;
        if ((_view.Publishing || _barrierPending) && _ready)
        {
            // An app's request made inside Reactor's publication (its items-source subscriber, before MAUI's handler of the
            // change): MAUI's handling would cut its scroll short (run 48798156162). After it, before the barrier's completion,
            // the list hasn't laid the change out: a scroll measured there lands on another item (run 48821210667). Either
            // runs at the barrier's completion, measured on the laid-out list.
            Log($"the app's scroll to {index} waits for the publication's barrier");
            _deferredApp = (index, animate);
            return true;
        }
        if (Sample() is not { } shown || Measure() is not { } m || index < 0 || index >= Count) return false;
        var target = CarouselPaging.Target(sv.HorizontalOffset, shown.Shown, shown.Offset, index, Count, _view.Loop, Pitch(sv));
        var raw = m.Raw + (int)Math.Round((target - sv.HorizontalOffset - shown.Offset) / Pitch(sv));
        _projection = null;
        _own.Cancel();
        _appTarget = target;
        _appRetries = 0;
        Log($"the app's scroll to {index} ({(animate ? "animated" : "jump")}) from {shown.Shown}@{shown.Offset:0.#}: offset {sv.HorizontalOffset:0.#} -> {target:0.#}");
        if (animate) sv.ChangeView(target, null, null, false);
        else JumpTo(sv, raw, target);
        return true;
    }

    public bool ScrollPending
    {
        get
        {
            if (_projection is { Superseded: true }) _own.Cancel();
            return _sv is { } sv && _own.Pending(sv.HorizontalOffset);
        }
    }

    // ── The barrier (WCP7c) ──────────────────────────────────────────────────

    public bool Barrier(Action completion)
    {
        if (_disposed || _list.DispatcherQueue is not { } queue) return false;
        var done = false;
        Microsoft.UI.Dispatching.DispatcherQueueTimer? timer = null;
        void Complete(bool fromTimer)
        {
            if (done) return;
            done = true;
            _barrierPending = false;
            timer?.Stop();
            if (fromTimer) global::System.Diagnostics.Debug.WriteLine("Reactor carousel: the items barrier completed from its 500 ms bound");
            _list.UpdateLayout();
            Log($"barrier completes{(fromTimer ? " (from its bound)" : "")}: sample {Sample()}, offset {_sv?.HorizontalOffset:0.#}");
            RecentreLoop();
            if (_deferredApp is { } app)
            {
                _deferredApp = null;
                AppScroll(app.Index, app.Animate);
            }
            completion();
            // A jump issued by the completion applies before the next frame: laid out, and asked again (at most twice more)
            // while the panel's estimated extent held it short of its target (W69's barrier did the same).
            for (var i = 0; i < 3; i++)
            {
                _list.UpdateLayout();
                if (i == 2 || !_ownJump || _projection is not { Superseded: false } || _own.Target is not { } target || _sv is not { } sv
                    || Math.Abs(sv.HorizontalOffset - target) <= 0.5) break;
                AskOwnJumpAgain(sv, target);
            }
            Log($"after the completion: sample {Sample()}, offset {_sv?.HorizontalOffset:0.#}");
            // Still short: the panel's estimated end holds the jump until a later pass (run 48818160883, "shrink below": 388
            // for 600 through every ask). Hidden until the controller's projection lands, so no frame shows another item.
            if (_ownJump && _projection is { Superseded: false } && _own.Target is { } stalled && _sv is { } held
                && Math.Abs(held.HorizontalOffset - stalled) > 0.5)
                HideUntilLanded(held);
            else if (_barrierHide) ReleaseLandingHide("the barrier completed");
        }
        if (!queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => Complete(false))) return false;
        _barrierPending = true;
        // A frame rendered before the completion would show what MAUI's processing left (the list clamped to its new end, a
        // neighbour of the declared item: run 48846178239, "replace all", y2 for two frames while the UI thread was busy for
        // 700 ms): hidden until the completion, which normally runs before any frame (then nothing is ever hidden on screen).
        if (_ready && _placement is null && _landingHide is null && _sv is { } window)
        {
            _landingHide = OwnedNativeValue.Take(WinUIValues.Instance, window, W.UIElement.OpacityProperty, 0.0);
            _barrierHide = true;
        }
        CarouselPlacementSeams.OnBarrier?.Invoke();
        timer = queue.CreateTimer();
        timer.Interval = s_barrierBound;
        timer.IsRepeating = false;
        timer.Tick += (_, _) => Complete(true);
        timer.Start();
        return true;
    }

    // A looping list that MAUI rebuilt (Loop turned on, or its items changed) sits at the start of its loop range, where the
    // panel's estimated extent stops a swipe forward a little past the item (run 48885789587: 132 DIPs, bounced back) and a
    // swipe back soon reaches the range's start. MAUI's own creation centres it in the range (W63): the same item in the
    // middle of the range is jumped to, the same content, before the completion projects from there.
    private void RecentreLoop()
    {
        if (!_view.Loop || _sv is not { } sv || Measure() is not { } at) return;
        var count = Count;
        var total = _list.Items.Count;
        if (count == 0 || total < count * 16) return;
        var margin = count * 4;
        if (at.Raw >= margin && at.Raw < total - margin) return;
        var raw = total / 2 / count * count + at.Index;
        var pitch = Pitch(sv);
        Log($"the loop recentred: raw {at.Raw} -> {raw}");
        JumpTo(sv, raw, raw * pitch);
        _list.UpdateLayout();
    }

    /// <summary>The list's own index of the container shown (looping: within the whole loop range).</summary>
    internal int? ShownRaw => _disposed ? null : Measure()?.Raw;

    // The controller's jump, stopped short of its target, asked again; then re-measured toward the call's item from where it
    // stopped (the panel may have re-estimated its extent).
    private void AskOwnJumpAgain(WC.ScrollViewer sv, double target)
    {
        Log($"the jump stopped at {sv.HorizontalOffset:0.#} short of {target:0.#}: asked again");
        JumpTo(sv, _ownRaw, target);
        if (_projection is { } call && Sample() is { } landed && Measure() is { } at)
        {
            _own.Start(CarouselPaging.Target(sv.HorizontalOffset, landed.Shown, landed.Offset, call.Target, Count, _view.Loop, Pitch(sv)));
            _ownRaw = at.Raw + (int)Math.Round((_own.Target!.Value - sv.HorizontalOffset - landed.Offset) / Pitch(sv));
        }
    }

    public void NextFrame(Action callback)
    {
        var done = false;
        Microsoft.UI.Dispatching.DispatcherQueueTimer? timer = null;
        EventHandler<object>? rendering = null;
        void Run()
        {
            if (done) return;
            done = true;
            W.Media.CompositionTarget.Rendering -= rendering;
            timer?.Stop();
            callback();
        }
        rendering = (_, _) => Run();
        W.Media.CompositionTarget.Rendering += rendering;
        if (_list.DispatcherQueue is { } queue)
        {
            timer = queue.CreateTimer();
            timer.Interval = s_frameFallback;
            timer.IsRepeating = false;
            timer.Tick += (_, _) => Run();
            timer.Start();
        }
    }

    public void Watch(Action onInteraction) => _onInteraction = onInteraction;

    // ── The initial placement and its isolation (WCP6) ───────────────────────

    private void BeginPlacement()
    {
        if (_disposed || _sv is not { } sv || _placement is not null || _ready) return;
        _placement = new CarouselPlacement();
        _layoutPasses = 0;
        Isolate(sv);
        Log($"placement starts: declared {Declared()}, loop {_view.Loop}, offset {sv.HorizontalOffset:0.#}, viewport {sv.ViewportWidth:0.#}");
        if (!_view.Loop && Declared() is { } declared && Pitch(sv) is var pitch && pitch > 0)
            PlacementJump(sv, declared * pitch + JumpError(pitch, 0), declared);
        if (!CarouselPlacementSeams.NoLayout) _list.LayoutUpdated += OnPlacementLayout;
        StartWatchdog();
        CarouselPlacementSeams.OnPlacementStart?.Invoke();
    }

    private static double JumpError(double pitch, int jump) =>
        CarouselPlacementSeams.JumpOffByPages * pitch * (jump % 2 == 0 ? 1 : -1);

    // MAUI's Position as it stands: the mounted declaration, or what an app wrote through the ref before ready.
    private int? Declared()
    {
        var count = Count;
        return count == 0 ? null : Math.Clamp(_view.Position, 0, count - 1);
    }

    private void Isolate(WC.ScrollViewer sv)
    {
        var values = WinUIValues.Instance;
        _isolation.Add(OwnedNativeValue.Take(values, sv, W.UIElement.OpacityProperty, 0.0));
        _isolation.Add(OwnedNativeValue.Take(values, sv, W.UIElement.IsHitTestVisibleProperty, false));
        _isolation.Add(OwnedNativeValue.Take(values, sv, WC.Control.IsEnabledProperty, false));
        _isolation.Add(OwnedNativeValue.Take(values, _list, WAutomation.AutomationProperties.AccessibilityViewProperty, WAutomation.Peers.AccessibilityView.Raw));
        PlatformInclusionPort.ExcludeSubtreeOf(sv);
        _subtreeExcluded = true;
    }

    private void ReleaseIsolation()
    {
        foreach (var value in _isolation) value.Release();
        _isolation.Clear();
        if (_subtreeExcluded && _sv is { } sv)
        {
            _subtreeExcluded = false;
            PlatformInclusionPort.LiftSubtreeOf(sv);
        }
    }

    private void OnPlacementLayout(object? sender, object e)
    {
        if (_disposed || _placement is not { } placement || _sv is not { } sv) return;
        _layoutSeen = true;
        _layoutPasses++;
        if (Declared() is not { } declared)
        {
            Reveal();
            return;
        }
        var pitch = Pitch(sv);
        if (pitch <= 0 || sv.ViewportWidth <= 0) return;
        var offset = sv.HorizontalOffset;
        // A jump on its way: the offset hasn't moved since it was issued, and its layout pass hasn't come (a jump the panel's
        // estimated extent stopped short is retried at the next pass).
        var pending = _offsetAtJump is { } before && Math.Abs(offset - before) < 0.5 && _layoutPasses - _jumpPass < 2;
        if (_offsetAtJump is { } moved && Math.Abs(offset - moved) >= 0.5) _offsetAtJump = null;
        var measured = Measure();
        var bound = measured is { } at && Bound(at.Container, declared);
        var step = placement.Step(measured?.Index ?? -1, measured?.Distance ?? 0, bound, declared, Count, _view.Loop, pitch, CarouselPaging.AlignTolerance(offset), pending);
        Log($"layout: offset {offset:0.#}, centred {measured?.Raw} ({measured?.Index}) at {measured?.Distance:0.#}, pending {pending}, bound {bound} -> {step}");
        switch (step)
        {
            case PlacementStep.Reveal:
                if (!CarouselPlacementSeams.HoldReveal) Reveal();
                break;
            case PlacementStep.Jump when measured is { } from:
                var raw = from.Raw + (int)Math.Round((placement.Jump - from.Distance) / pitch);
                PlacementJump(sv, offset + placement.Jump + JumpError(pitch, placement.Jumps), raw);
                break;
        }
    }

    private void PlacementJump(WC.ScrollViewer sv, double target, int raw = -1)
    {
        target = Math.Max(0, target);
        _offsetAtJump = sv.HorizontalOffset;
        _jumpPass = _layoutPasses;
        Log($"placement jump to {target:0.#}");
        JumpTo(sv, raw, target);
    }

    // The container holds a cell bound to the declared item (its content is current).
    private bool Bound(WC.ListViewItem container, int declared)
    {
        if (CarouselPlacementSeams.NeverBound || declared >= Count) return false;
        var wanted = _view.Host.Items[declared];
        foreach (var cell in _view.Host.Cells)
        {
            if (cell.BindingContext is ItemBox box && Equals(box, wanted) && cell.Handler?.PlatformView is W.FrameworkElement native
                && ReferenceEquals(Container(native), container))
                return true;
        }
        return false;
    }

    private void StartWatchdog()
    {
        if (CarouselPlacementSeams.NoWatchdog) return;
        _watchdogFrames = 0;
        _layoutSeen = false;
        _watchdogOnFrames = true;
        W.Media.CompositionTarget.Rendering += OnWatchdogFrame;
        if (_list.DispatcherQueue is { } queue)
        {
            _watchdogTimer = queue.CreateTimer();
            _watchdogTimer.Interval = WatchdogTime;
            _watchdogTimer.IsRepeating = false;
            _watchdogTimer.Tick += OnWatchdogTimer;
            _watchdogTimer.Start();
        }
    }

    private void StopWatchdog()
    {
        if (_watchdogOnFrames)
        {
            _watchdogOnFrames = false;
            W.Media.CompositionTarget.Rendering -= OnWatchdogFrame;
        }
        if (_watchdogTimer is { } timer)
        {
            timer.Stop();
            timer.Tick -= OnWatchdogTimer;
            _watchdogTimer = null;
        }
    }

    private void OnWatchdogFrame(object? sender, object e)
    {
        if (++_watchdogFrames >= WatchdogFrames) Expire();
    }

    // The 500 ms bound counts while frames flow: a UI thread stalled past it (run 48858780973: 730 ms, the placement's
    // layout pass delayed with it) fired the bound in the same burst as that pass and revealed the item before for two
    // frames. Nothing renders during a stall, so nothing waits to be shown; the bound waits for a few frames first.
    private void OnWatchdogTimer(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object e)
    {
        if (_watchdogFrames < WatchdogMinFrames)
        {
            sender.Interval = WatchdogRecheck;
            sender.Start();
            return;
        }
        Expire();
    }

    private void Expire()
    {
        if (_disposed || _placement is not { } placement) return;
        var reason = placement.ExpiryCase(_layoutSeen);
        Expiries++;
        LastExpiry = reason;
        DiagnosticLog.Warning(LogCategory.Reactor, "CarouselView.Placement",
            $"The carousel's initial placement at item {Declared()} didn't complete ({reason}); it is shown as it is, and the controller aligns it at its first rest.");
        Reveal();
    }

    private void Reveal()
    {
        Log($"reveal at offset {_sv?.HorizontalOffset:0.#}");
        StopWatchdog();
        _list.LayoutUpdated -= OnPlacementLayout;
        if (_placement is { } placement) _lastJumps = placement.Jumps;
        _placement = null;
        ReleaseIsolation();
        _ready = true;
        _onInteraction?.Invoke();
    }

    /// <summary>Test seam: ends a held placement now (the reveal it held back).</summary>
    internal void RevealNow()
    {
        if (_placement is not null) Reveal();
    }

    // ── A publication's stalled jump: hidden until it lands (§5.7.1 AB14) ──────

    private void HideUntilLanded(WC.ScrollViewer sv)
    {
        if (_landingHide is not null && !_barrierHide) return;
        _barrierHide = false;
        Log($"hidden until the projection lands (stalled at {sv.HorizontalOffset:0.#})");
        _landingHide ??= OwnedNativeValue.Take(WinUIValues.Instance, sv, W.UIElement.OpacityProperty, 0.0);
        if (_list.DispatcherQueue is { } queue)
        {
            _landingTimer = queue.CreateTimer();
            _landingTimer.Interval = WatchdogTime;
            _landingTimer.IsRepeating = false;
            _landingTimer.Tick += (_, _) => ReleaseLandingHide("its bound");
            _landingTimer.Start();
        }
        ChaseStalled();
    }

    // While hidden, the stalled jump is asked again each frame: the panel lets it through once a later pass re-estimates its
    // extent (run 48830952266: still at 388 at the 500 ms bound when only the controller's next projection asked, at 1.6 s).
    private void ChaseStalled() => NextFrame(() =>
    {
        if (_disposed || _landingHide is null || !_ownJump || _projection is not { Superseded: false } call || _own.Target is not { } target
            || _sv is not { } sv) return;
        if (Math.Abs(sv.HorizontalOffset - target) > 0.5)
        {
            _list.ItemsPanelRoot?.InvalidateMeasure();
            sv.InvalidateScrollInfo();
            _list.UpdateLayout();
            AskOwnJumpAgain(sv, target);
            _list.UpdateLayout();
        }
        if (Sample() is { Aligned: true } there && there.Shown == call.Target) ReleaseLandingHide("landed");
        else ChaseStalled();
    });

    private void ReleaseLandingHide(string why)
    {
        if (_landingHide is not { } hide) return;
        _landingHide = null;
        _barrierHide = false;
        _landingTimer?.Stop();
        _landingTimer = null;
        hide.Release();
        Log($"shown again ({why})");
    }

    // ── Item names for UI Automation (WCP12) ─────────────────────────────────

    private static void OnContainerContentChanging(WC.ListViewBase sender, WC.ContainerContentChangingEventArgs e)
    {
        if (e.ItemContainer is not { } container) return;
        var text = (e.Item as Microsoft.Maui.Controls.Platform.ItemTemplateContext)?.Item is ItemBox box ? box.ToString() : null;
        if (string.IsNullOrEmpty(text)) container.ClearValue(WAutomation.AutomationProperties.NameProperty);
        else WAutomation.AutomationProperties.SetName(container, text);
    }

    // ── Retirement (WCP6.5) ──────────────────────────────────────────────────

    /// <summary>A handler replacement, an unmount or a new owner: the watchdog stops, the isolation is released.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        StopWatchdog();
        ReleaseLandingHide("retired");
        _list.LayoutUpdated -= OnPlacementLayout;
        _list.ContainerContentChanging -= OnContainerContentChanging;
        _handler.ScrollViewerFound -= Attach;
        if (_placement is not null)
        {
            _placement = null;
            ReleaseIsolation();
        }
        _disposed = true;
        _projection = null;
        if (_sv is { } sv)
        {
            sv.Loaded -= OnScrollViewerLoaded;
            sv.DirectManipulationStarted -= OnManipulationStarted;
            sv.DirectManipulationCompleted -= OnManipulationCompleted;
            sv.ViewChanging -= OnViewChanging;
            sv.ViewChanged -= OnViewChanged;
            if (_offsetToken >= 0) sv.UnregisterPropertyChangedCallback(WC.ScrollViewer.HorizontalOffsetProperty, _offsetToken);
        }
    }
}
#endif
