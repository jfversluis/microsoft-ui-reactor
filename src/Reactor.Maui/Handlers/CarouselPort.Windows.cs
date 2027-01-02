#if WINDOWS
using System.Collections.Specialized;
using Microsoft.UI.Reactor.Core.Diagnostics;
using Microsoft.UI.Reactor.Maui.Direct;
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
            _scrollViewer.ViewChanged -= ViewChangedOpen;
            _scrollViewer.ViewChanged -= ViewChangedClose;
            _scrollViewer = null;
        }
        base.DisconnectHandler(platformView);
        if (Owners is { } owners)
        {
            owners.Active = false;
            owners.Reset();
        }
    }

    /// <summary>A non-intermediate <c>ViewChanged</c> is being dispatched to MAUI's handler (its Scrolled answer runs inside).</summary>
    internal bool InFinalDispatch => _finalDispatch.Active;

    // A dispatch a handler threw out of (MAUI's HandleScroll after a disconnect) never reaches the closer: the opener's posted
    // clear resets the flag once the dispatch is over (verification round 3, Y3). High priority runs it ahead of normal work,
    // but it isn't ordered against input events: a request made from an input handler between an aborted dispatch and the
    // clear still takes its first final as the dispatched one, and the driver's per-frame probe then carries the scroll on
    // (a skipped final isn't its end).
    private readonly FinalDispatchFlag _finalDispatch = new(clear =>
        Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread()?.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.High, () => clear()));

    private void ViewChangedOpen(object? sender, WC.ScrollViewerViewChangedEventArgs e) => _finalDispatch.Open(e.IsIntermediate);

    private void ViewChangedClose(object? sender, WC.ScrollViewerViewChangedEventArgs e)
    {
        // A dispatch aborted between the opener and the closer, as a throw in MAUI's handler leaves it (a device test seam).
        if (!e.IsIntermediate && CarouselPlacementSeams.AbortFinalDispatchOnce)
        {
            CarouselPlacementSeams.AbortFinalDispatchOnce = false;
            CarouselPlacementSeams.AbortedFinalDispatch = InFinalDispatch;
            return;
        }
        _finalDispatch.Close();
    }

    protected override void OnScrollViewerFound(WC.ScrollViewer scrollViewer)
    {
        // MAUI's subscribes the scroll viewer's SizeChanged and ViewChanged inside.
        scrollViewer.SizeChanged += SizeOpen;
        scrollViewer.ViewChanged += ViewChangedOpen;
        base.OnScrollViewerFound(scrollViewer);
        scrollViewer.SizeChanged += SizeClose;
        scrollViewer.ViewChanged += ViewChangedClose;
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
            var index = CarouselViewHandler.RequestedIndex(view, args) ?? -1;
            var item = args.Mode == ScrollToMode.Element ? args.Item as ItemBox : null;
            // MAUI's CurrentItem mapping asks for the item's index in MAUI's own view of the items, which an app's write made
            // during a collection change (before MAUI's handler of it) finds stale: the item's index now.
            if (view.MappingCurrentItem is ItemBox current && view.Host.Items.IndexOf(current) is var now and >= 0)
            {
                index = now;
                item = current;
            }
            if (index >= 0 && port.AppScroll(index, args.IsAnimated, item)) return Task.CompletedTask;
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
}

/// <summary>
/// Spec 908 §5.7.1 AB32 (verification round 1, S2): Reactor's carousel gets its Windows handler without <c>UseReactor()</c>.
/// MAUI 11.0.0's <c>ToHandler</c> keeps a handler a view already has when its <c>MauiContext</c> is the one it is called
/// with; MAUI creates a child's handler inside its parent's (a layout's <c>SetVirtualView</c> adds its children), after the
/// parent's handler has its context. So when the parent's handler arrives (a Controls parent's <c>HandlerChanging</c>, a
/// direct layout's <c>HandlerChanged</c> through its bridge), or is already there when the carousel is added, the carousel
/// gets <see cref="ReactorCarouselViewHandler"/> with that context first. Only where MAUI's registrations would resolve
/// another handler (no <c>UseReactor()</c>); otherwise MAUI creates Reactor's as registered. Where it can't (no parent seen
/// before MAUI's <c>ToHandler</c>), the missing-handler error remains (AB19).
/// </summary>
internal sealed class CarouselHandlerBinding(ReactorCarouselView view)
{
    private Microsoft.Maui.Controls.Element? _watched;
    private DirectView? _watchedDirect;

    /// <summary>How often a handler was given ahead of MAUI (device tests).</summary>
    internal static int Assigned { get; private set; }

    /// <summary>Off: MAUI resolves the handler alone (device tests' positive control).</summary>
    internal static bool Disabled;

    public void ParentSet()
    {
        Unwatch();
        IView? source = view.Parent is ReactorBridge bridge ? bridge.Presented : view.Parent as IView;
        switch (source)
        {
            case Microsoft.Maui.Controls.Element element:
                _watched = element;
                element.HandlerChanging += OnHandlerChanging;
                break;
            case DirectView direct:
                _watchedDirect = direct;
                direct.HandlerChanged += OnDirectHandlerChanged;
                break;
        }
        if (source?.Handler?.MauiContext is { } context) Assign(context);
    }

    private void OnHandlerChanging(object? sender, HandlerChangingEventArgs e)
    {
        if (e.NewHandler?.MauiContext is { } context) Assign(context);
    }

    private void OnDirectHandlerChanged()
    {
        if (_watchedDirect?.Handler?.MauiContext is { } context) Assign(context);
    }

    private void Unwatch()
    {
        if (_watched is not null) _watched.HandlerChanging -= OnHandlerChanging;
        if (_watchedDirect is not null) _watchedDirect.HandlerChanged -= OnDirectHandlerChanged;
        _watched = null;
        _watchedDirect = null;
    }

    private ReactorCarouselViewHandler? _owned;

    private void Assign(IMauiContext context)
    {
        if (Disabled) return;
        // A handler the app (or MAUI's registration) gave stays. One this binding gave, for another context (the carousel
        // moved to another window), would be dropped by MAUI's ToHandler for its stock handler: given again for the new
        // context (verification round 2, W3).
        if (view.Handler is not null && (!ReferenceEquals(view.Handler, _owned) || ReferenceEquals(_owned!.MauiContext, context))) return;
        if (context.Handlers.GetHandlerType(view.GetType()) is { } registered && typeof(ReactorCarouselViewHandler).IsAssignableFrom(registered)) return;
        var handler = new ReactorCarouselViewHandler();
        handler.SetMauiContext(context);
        Assigned++;
        _owned = handler;
        view.Handler = handler;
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

    /// <summary>
    /// The next final <c>ViewChanged</c>'s closer doesn't run, as a throw in MAUI's handler leaves the dispatch (verification
    /// round 3, Y3); <see cref="AbortedFinalDispatch"/> records whether the in-dispatch flag was set then.
    /// </summary>
    public static bool AbortFinalDispatchOnce;

    public static bool AbortedFinalDispatch;

    public static void Reset()
    {
        AbortFinalDispatchOnce = false;
        AbortedFinalDispatch = false;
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
    private bool _ownIssued;
    private readonly AppScrollDriver _app;
    private OwnedNativeValue? _landingHide;
    private bool _barrierHide;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _landingTimer;
    private (int Index, ItemBox? Item, bool Animate)? _deferredApp;
    private readonly PortBarriers _barriers = new();
    private bool _disposed;

    // ── The initial placement (WCP6) ──
    private CarouselPlacement? _placement;
    private bool _ready;
    private bool _replacing;
    private bool _unloaded;
    private double? _offsetAtUnload;
    private bool _reloadPending;
    private bool _layoutSeen;
    private bool _subtreeExcluded;
    private readonly WatchdogClock _watchdogClock = new();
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

    internal static int DiagCreated, DiagDisposed;
    internal static readonly List<(WeakReference Port, WeakReference View, WeakReference List)> DiagAll = [];
    internal static string DiagDescribe()
    {
        var ports = DiagAll.Count(d => d.Port.IsAlive);
        var views = DiagAll.Count(d => d.View.IsAlive);
        var lists = DiagAll.Count(d => d.List.IsAlive);
        var connected = DiagAll.Count(d => d.View.Target is ReactorCarouselView { Handler: not null });
        var undisposed = DiagAll.Count(d => d.Port.Target is WinUICarouselPort { _disposed: false });
        var loaded = DiagAll.Count(d => d.List.Target is WC.ListViewBase { IsLoaded: true });
        var inTree = DiagAll.Count(d => d.List.Target is WC.ListViewBase l && l.XamlRoot is not null);
        return $"ports created {DiagCreated}, disposed {DiagDisposed}; alive: ports {ports} (undisposed {undisposed}), views {views} (handler connected {connected}), lists {lists} (loaded {loaded}, with a XamlRoot {inTree})";
    }

    public WinUICarouselPort(ReactorCarouselView view, ReactorCarouselViewHandler handler, WC.ListViewBase list)
    {
        DiagCreated++;
        DiagAll.Add((new WeakReference(this), new WeakReference(view), new WeakReference(list)));
        _view = view;
        _handler = handler;
        _list = list;
        if (CarouselPlacementSeams.Trace) Trace = [];
        _app = new AppScrollDriver(new AppSurface(this), new AppScrollTarget(global::System.Diagnostics.Stopwatch.GetTimestamp, ScrollBridge.SettleBound));
        _userKey = OnUserKey;
        _userWheel = OnUserWheel;
        // MAUI's Scrolled answer is neutralized while the placement, a projection or an app's scroll is on its way, each
        // bounded: a projection by its pending signal (landed within the offset's resolution, or ScrollBridge.SettleBound),
        // an app's scroll by its own bound (PR #35's review, M1).
        view.Owners.Neutralizing = () => !_disposed && (Placing || _app.Active
            || _projection is { Superseded: false } && _sv is { } sv && _own.Pending(sv.HorizontalOffset));
        list.ContainerContentChanging += OnContainerContentChanging;
        list.Unloaded += OnListUnloaded;
        list.Loaded += OnListLoaded;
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
        sv.AddHandler(W.UIElement.KeyDownEvent, _userKey, true);
        sv.AddHandler(W.UIElement.PointerWheelChangedEvent, _userWheel, true);
        _offsetToken = sv.RegisterPropertyChangedCallback(WC.ScrollViewer.HorizontalOffsetProperty, OnOffset);
        if (sv.IsLoaded) BeginPlacement();
        else sv.Loaded += OnScrollViewerLoaded;
    }

    // PR #35's review, M12: the same native out of the tree and back. WinUI's list can load again at offset 0 (the declared
    // item lost, and its rest at 0 would read as input: run 48904960250). Hidden from the load (an owned Opacity, as the
    // barrier's) until its first layout shows whether the offset held: if it moved, the list is placed again, isolated, as a
    // rebuilt one is; if not (MAUI re-parenting the native in a wrapper keeps it), the hide is released before any frame.
    private void OnListUnloaded(object sender, W.RoutedEventArgs e)
    {
        // A re-parent can raise Loaded before the old parent's Unloaded: still in the tree (verification round 2, W4).
        if (_list.IsLoaded) return;
        _unloaded = true;
        _offsetAtUnload = _sv?.HorizontalOffset;
    }

    /// <summary>Raises the list's Unloaded handler now, as a re-parent's late Unloaded does (device tests, W4).</summary>
    internal void RaiseUnloadedForTest() => OnListUnloaded(_list, new W.RoutedEventArgs());

    private void OnListLoaded(object sender, W.RoutedEventArgs e)
    {
        if (!_unloaded) return;
        _unloaded = false;
        if (_disposed || !_ready || _placement is not null || _sv is not { } sv) return;
        if (_landingHide is null)
        {
            _landingHide = OwnedNativeValue.Take(WinUIValues.Instance, sv, W.UIElement.OpacityProperty, 0.0);
            _barrierHide = true;
        }
        var before = _offsetAtUnload ?? sv.HorizontalOffset;
        // Until decided the port samples nothing: a reset's rest at 0 would read as input.
        _reloadPending = true;
        // Decided at the first frame, after the load's layout (where WinUI resets the offset), still hidden.
        NextFrame(() =>
        {
            _reloadPending = false;
            if (_disposed || !_ready || _placement is not null || _sv is not { } now) return;
            var held = Math.Abs(now.HorizontalOffset - before) <= CarouselPaging.AlignTolerance(before);
            Log($"the list loaded again: offset {before:0.#} -> {now.HorizontalOffset:0.#}{(held ? " (held)" : "")}");
            if (held)
            {
                ReleaseLandingHide("the offset held");
                if (!_barriers.Pending) RunDeferredApp();
            }
            else PlaceAgain();
        });
    }

    private void OnScrollViewerLoaded(object sender, W.RoutedEventArgs e)
    {
        ((WC.ScrollViewer)sender).Loaded -= OnScrollViewerLoaded;
        BeginPlacement();
    }

    // The user's navigation key or wheel while the app's scroll is on its way: theirs now (verification round 1, V5).
    private readonly Microsoft.UI.Xaml.Input.KeyEventHandler _userKey;
    private readonly Microsoft.UI.Xaml.Input.PointerEventHandler _userWheel;

    private void OnUserKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case global::Windows.System.VirtualKey.Left:
            case global::Windows.System.VirtualKey.Right:
            case global::Windows.System.VirtualKey.Up:
            case global::Windows.System.VirtualKey.Down:
            case global::Windows.System.VirtualKey.PageUp:
            case global::Windows.System.VirtualKey.PageDown:
            case global::Windows.System.VirtualKey.Home:
            case global::Windows.System.VirtualKey.End:
                if (_app.UserInput()) UserInputEnded();
                break;
        }
    }

    private void OnUserWheel(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (_app.UserInput()) UserInputEnded();
    }

    /// <summary>App scrolls the user's navigation key or wheel ended (verification round 3, Y7: a device oracle).</summary>
    internal int UserInputEnds { get; private set; }

    private void UserInputEnded()
    {
        UserInputEnds++;
        _onInteraction?.Invoke();
    }

    private void OnManipulationStarted(object? sender, object e)
    {
        Log("manipulation started");
        _ownIssued = false;
        ReleaseLandingHide("a manipulation");
        _app.Clear();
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
        if (!e.IsIntermediate) _ownIssued = false;
        // The projection (or an app's scroll) landed or stopped: MAUI's Scrolled answers again (it reads the target, which its
        // Position already holds).
        // Within the offset's resolution (a looping list rests up to 4 DIPs off, AB2: PR #35's review, M1).
        if (!e.IsIntermediate && _own.Target is { } target && _sv is { } sv
            && Math.Abs(sv.HorizontalOffset - target) <= CarouselPaging.AlignTolerance(target)) _projection = null;
        // The app's scroll at its change's final (spec 908 AB20; verification round 1, V3: AppScrollDriver).
        if (!e.IsIntermediate && _app.OnFinal()) return;
        _onInteraction?.Invoke();
    }

    // The port as the app's scroll sees it (AppScrollDriver's seam; headless tests drive a fake).
    private sealed class AppSurface(WinUICarouselPort port) : IAppScrollSurface
    {
        public double Offset => port._sv?.HorizontalOffset ?? 0;

        public double ScrollableWidth => port._sv?.ScrollableWidth ?? 0;

        public bool Moving => port._motion.Moving;

        // Reactor's change issued and not final, superseded or not (an app's command supersedes the call before its request
        // reaches the port, while the animation still runs: device AppScrollInFlight (a0)).
        public bool OwnInFlight => port._ownIssued || port.OwnJumpShort;

        public bool InFinalDispatch => port._handler.InFinalDispatch;

        public (int Index, double Distance)? Shown() => port.Measure() is { } m ? (m.Index, m.Distance) : null;

        public double? Plan(int index, out string from)
        {
            from = "";
            return port._sv is { } sv ? port.PlanTarget(sv, index, out from) : null;
        }

        public void CancelOwn()
        {
            port._projection = null;
            port._own.Cancel();
        }

        public bool ChangeView(double offset, bool animate)
        {
            if (port._sv is not { } sv) return false;
            if (!animate)
            {
                port.JumpTo(sv, offset);
                return true;
            }
            return sv.ChangeView(offset, null, null, false);
        }

        public void Relayout()
        {
            // As AB14's chase: the panel's measure invalidated first, so the plan reads the containers where they are.
            port._list.ItemsPanelRoot?.InvalidateMeasure();
            port._sv?.InvalidateScrollInfo();
            port._list.UpdateLayout();
        }

        public void NextFrame(Action callback) => port.NextFrame(() =>
        {
            if (!port._disposed) callback();
        });

        public void Over()
        {
            port.FollowMauiPosition();
            port._onInteraction?.Invoke();
        }

        public double Tolerance(double offset) => CarouselPaging.AlignTolerance(offset);

        public void Log(string what) => port.Log(what);
    }

    // An app's scroll is over: MAUI's Position follows, as its own answer would (its write: a top-level change in a bracket).
    // Not written up front: inside an app's CurrentItem mapping that write would be the app's, and made in the middle of a
    // collection change it would be in MAUI's stale index space (run 48795377937).
    private void FollowMauiPosition()
    {
        if (Measure() is not { } landed || _view.Position == landed.Index) return;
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

    private void OnOffset(W.DependencyObject sender, W.DependencyProperty property) => _onInteraction?.Invoke();

    // ── Readings (WCP1) ──────────────────────────────────────────────────────

    private int Count => _view.Host.Items.Count;

    private double Pitch(WC.ScrollViewer sv) =>
        CarouselPaging.Pitch(sv.ViewportWidth, _view.PeekAreaInsets.Left, _view.PeekAreaInsets.Right);

    /// <summary>The list's own index of the container shown (looping: within the whole loop range). Device tests.</summary>
    internal int? ShownRaw => _disposed ? null : Measure()?.Raw;

    /// <summary>The container shown (device tests focus it).</summary>
    internal WC.ListViewItem? ShownContainer => _disposed ? null : Measure()?.Container;

    internal bool Disposed => _disposed;

    /// <summary>Reactor's own jump is short of its target (device tests, W7).</summary>
    internal bool OwnJumpShortNow => OwnJumpShort;

    // Reactor's own jump short of its target (the panel's estimated end held it; the controller or the chase asks it again):
    // motion still to come (verification round 2, W7).
    private bool OwnJumpShort => _ownJump && _own.Target is { } target && _sv is { } sv
        && Math.Abs(sv.HorizontalOffset - target) > CarouselPaging.AlignTolerance(target);

    /// <summary>An app's scroll is on its way (device tests).</summary>
    internal bool AppScrollActive => _app.Active;

    internal bool AppScrollSkipsFinal => _app.SkipsFinal;

    internal bool InFinalDispatch => _handler.InFinalDispatch;

    public CarouselSample? Sample()
    {
        if (_disposed || !_ready || _reloadPending || Measure() is not { } m || _sv is not { } sv) return null;
        // An app's scroll the port serves is motion until it is over (its animation may not move for a frame or two after the
        // ChangeView, and two still frames would read as a rest on the item it leaves: PR #35's review round, run 48902409585).
        return new CarouselSample(m.Index, Math.Abs(m.Distance) < CarouselPaging.AlignTolerance(sv.HorizontalOffset), m.Distance, _motion.Moving || _app.Active, _motion.UserDragging);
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
        var containers = new List<WC.ListViewItem>(8);
        var distances = new List<double>(8);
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
            containers.Add(container);
            distances.Add(left + container.ActualWidth / 2 - width / 2);
        }
        // The nearest by CarouselPaging.Nearest (ties: the first in the panel's order; PR #35's review, M6).
        var nearest = CarouselPaging.Nearest(distances);
        if (nearest < 0) return null;
        var best = containers[nearest];
        var bestDistance = distances[nearest];
        var raw = _list.IndexFromContainer(best);
        if (raw < 0) return null;
        var index = _view.Loop ? raw % count : raw;
        if (index >= count) return null;
        return (raw, index, bestDistance, best);
    }

    // A jump. A target past the panel's estimated end stops short of it: the placement's corrective jumps (WCP6.2), the
    // barrier's asks and the per-frame chase (AB14) take it the rest of the way. (AB4's realize-first path is removed after PR
    // #35's review, M11: no oracle told it apart, m22.)
    private void JumpTo(WC.ScrollViewer sv, double target)
    {
        if (target > sv.ScrollableWidth + 0.5) Log($"{target:0.#} is past the estimated end {sv.ScrollableWidth:0.#}");
        sv.ChangeView(target, null, null, true);
    }

    // The offset that centres `index`, measured from the container shown: one walk of the containers (PR #35's review, L4).
    private double? PlanTarget(WC.ScrollViewer sv, int index, out string from)
    {
        from = "";
        if (_disposed || !_ready || Measure() is not { } m || index < 0 || index >= Count) return null;
        from = $"{m.Index}@{m.Distance:0.#}";
        return CarouselPaging.Target(sv.HorizontalOffset, m.Index, m.Distance, index, Count, _view.Loop, Pitch(sv));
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
        if (_sv is not { } sv || PlanTarget(sv, index, out var from) is not { } target) return;
        // (i) the neutralization armed, tied to the call; (ii) Reactor's Position := target, one Reactor change, its
        // CurrentItem mapping skipped (app code can run here); (iii) superseded meanwhile: nothing issued; (iv) ChangeView.
        // Reactor's own scroll ends an app's scroll still recorded (PR #35's review, H1); one the app makes inside this call
        // (WCP13) starts after this.
        _app.Clear();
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
        Log($"scroll to {index} ({(animate ? "animated" : "jump")}) from {from}: offset {sv.HorizontalOffset:0.#} -> {target:0.#}{(call.Replay ? " (the app's, re-issued)" : "")}");
        // A change WinUI refuses (the current or imminent view) raises no final, so it isn't in flight.
        if (animate) _ownIssued = sv.ChangeView(target, null, null, false);
        else JumpTo(sv, target);
    }

    /// <summary>
    /// Spec 908 §5.7 as built: MAUI's <c>ScrollTo</c> for an item index on Reactor's carousel (an app's ref command, or MAUI's
    /// answer to an app's <c>Position</c> or <c>CurrentItem</c> write), served through the scroll viewer as Reactor's own
    /// projections are (WCP3): MAUI's commits the position, then jumps to the item, measures, jumps back and animates by the
    /// measured distance, and lands short or elsewhere when anything moves the list in between (runs 48788311009: 1030 for
    /// 1200, 812 then 600, 0 for 900). MAUI's <c>Scrolled</c> answers are neutralized until it lands, as its own
    /// <c>_gotoPosition</c> guard does for its scroll. Returns false where the port can't (not ready): MAUI's own runs.
    /// </summary>
    internal bool AppScroll(int index, bool animate, ItemBox? item = null)
    {
        if (_disposed || _sv is null) return false;
        // Verification round 1, V2: a list being placed again (reloaded or rebuilt) holds the request too, until it is shown.
        var replacing = _replacing && !_ready || _reloadPending || _unloaded && _ready;
        if ((_view.Publishing || _barriers.Pending) && _ready || replacing)
        {
            // An app's request made inside Reactor's publication (its items-source subscriber, before MAUI's handler of the
            // change): MAUI's handling would cut its scroll short (run 48798156162). After it, before the barrier's completion,
            // the list hasn't laid the change out: a scroll measured there lands on another item (run 48821210667). Either
            // runs at the barrier's completion, measured on the laid-out list.
            // An item request waits as its item, resolved at the completion (a later change in the window moves its index:
            // PR #35's review, M2); an index request as its index.
            Log($"the app's scroll to {index} waits for {(replacing ? "the list placed again" : "the publication's barrier")}");
            // Its kind kept: an item request as its item, an index request as its index (verification round 2, W2).
            _deferredApp = (index, item, animate);
            return true;
        }
        // Verification round 1, V1: a request that changes nothing ends at once only with nothing in flight (AppScrollDriver).
        return _app.Start(index, animate);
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
        var generation = _barriers.Issue();
        void Complete(bool fromTimer)
        {
            if (done) return;
            done = true;
            // Only the newest barrier closes the port's window (PR #35's review, H2): an older completion, arriving while a
            // newer barrier is pending, neither runs the deferred request nor releases the hide; the controller ignores it.
            var current = _barriers.Complete(generation);
            if (fromTimer) global::System.Diagnostics.Debug.WriteLine("Reactor carousel: the items barrier completed from its 500 ms bound");
            _list.UpdateLayout();
            Log($"barrier completes{(fromTimer ? " (from its bound)" : "")}: sample {Sample()}, offset {_sv?.HorizontalOffset:0.#}");
            // Not while the list is being placed again: its reveal runs the request (verification round 1, V2).
            if (current && _ready) RunDeferredApp();
            completion();
            if (!current)
            {
                Log("an older barrier completed (obsolete)");
                return;
            }
            // A jump issued by the completion applies before the next frame: laid out, and asked again (at most twice more)
            // while the panel's estimated extent held it short of its target (W69's barrier did the same).
            for (var i = 0; i < 3; i++)
            {
                _list.UpdateLayout();
                if (i == 2 || !_ownJump || _projection is not { Superseded: false } || _own.Target is not { } target || _sv is not { } sv
                    || Math.Abs(sv.HorizontalOffset - target) <= CarouselPaging.AlignTolerance(target)) break;
                AskOwnJumpAgain(sv, target);
            }
            Log($"after the completion: sample {Sample()}, offset {_sv?.HorizontalOffset:0.#}");
            // Still short: the panel's estimated end holds the jump until a later pass (run 48818160883, "shrink below": 388
            // for 600 through every ask). Hidden until the controller's projection lands, so no frame shows another item.
            if (_ownJump && _projection is { Superseded: false } && _own.Target is { } stalled && _sv is { } held
                && Math.Abs(held.HorizontalOffset - stalled) > CarouselPaging.AlignTolerance(stalled))
                HideUntilLanded(held);
            else if (_barrierHide) ReleaseLandingHide("the barrier completed");
        }
        if (!queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => Complete(false)))
        {
            _barriers.Withdraw(generation);
            return false;
        }
        // A frame rendered before the completion would show what MAUI's processing left (the list clamped to its new end, a
        // neighbour of the declared item: run 48846178239, "replace all", y2 for two frames while the UI thread was busy for
        // 700 ms): hidden until the completion, which normally runs before any frame (then nothing is ever hidden on screen).
        if (_ready && _placement is null && _landingHide is null && _sv is { } window)
        {
            _landingHide = OwnedNativeValue.Take(WinUIValues.Instance, window, W.UIElement.OpacityProperty, 0.0);
            _barrierHide = true;
        }
        CarouselPlacementSeams.OnBarrier?.Invoke();
        _view.Dispatcher.DispatchDelayed(s_barrierBound, () => Complete(true));
        return true;
    }

    // The app's request held by a barrier or a re-placement, run on the laid-out list: an item request as its item, found by its
    // key (MAUI's items are re-boxed when an item's content changes: verification round 1, V4); an index request as its index.
    private void RunDeferredApp()
    {
        if (_deferredApp is not { } app) return;
        _deferredApp = null;
        var index = app.Item is { } box ? IndexOfKey(box.Key) : app.Index;
        if (index >= 0 && index < Count)
        {
            // The command is input where it runs: a re-placement since it was made cleared the controller's input, and a jump
            // raises no moving frame to show it again (verification round 4, Z1).
            _view.Controller.HeldCommandRuns();
            AppScroll(index, app.Animate);
        }
        else Log($"the app's deferred scroll to {app.Item?.Key ?? app.Index.ToString(global::System.Globalization.CultureInfo.InvariantCulture)} is gone");
    }

    private int IndexOfKey(string key)
    {
        var items = _view.Host.Items;
        for (var i = 0; i < items.Count; i++)
            if (items[i].Key == key) return i;
        return -1;
    }


    // The controller's jump, stopped short of its target, asked again; then re-measured toward the call's item from where it
    // stopped (the panel may have re-estimated its extent).
    private void AskOwnJumpAgain(WC.ScrollViewer sv, double target)
    {
        Log($"the jump stopped at {sv.HorizontalOffset:0.#} short of {target:0.#}: asked again");
        JumpTo(sv, target);
        if (_projection is { } call && PlanTarget(sv, call.Target, out _) is { } replanned) _own.Start(replanned);
    }

    public void NextFrame(Action callback)
    {
        var done = false;
        EventHandler<object>? rendering = null;
        void Run()
        {
            if (done) return;
            done = true;
            W.Media.CompositionTarget.Rendering -= rendering;
            callback();
        }
        rendering = (_, _) => Run();
        W.Media.CompositionTarget.Rendering += rendering;
        _view.Dispatcher.DispatchDelayed(s_frameFallback, Run);
    }

    public void Watch(Action onInteraction) => _onInteraction = onInteraction;

    // ── The initial placement and its isolation (WCP6) ───────────────────────

    private void BeginPlacement()
    {
        if (_disposed || _sv is not { } sv || _placement is not null || _ready) return;
        _placement = new CarouselPlacement();
        _layoutPasses = 0;
        Isolate(sv);
        Log($"placement starts{(_replacing ? " again (the list rebuilt)" : "")}: declared {Declared()}, loop {_view.Loop}, offset {sv.HorizontalOffset:0.#}, viewport {sv.ViewportWidth:0.#}");
        if (Declared() is { } declared && Pitch(sv) is var pitch && pitch > 0)
        {
            if (!_view.Loop) PlacementJump(sv, declared * pitch + JumpError(pitch, 0));
        }
        if (!CarouselPlacementSeams.NoLayout) _list.LayoutUpdated += OnPlacementLayout;
        StartWatchdog();
        CarouselPlacementSeams.OnPlacementStart?.Invoke();
    }

    private static double JumpError(double pitch, int jump) =>
        CarouselPlacementSeams.JumpOffByPages * pitch * (jump % 2 == 0 ? 1 : -1);

    // MAUI's Position as it stands: the mounted declaration, or what an app wrote through the ref before ready. Placed again
    // after a rebuild: the controller's declaration (MAUI's Position may have followed the rebuilt list).
    private int? Declared()
    {
        var count = Count;
        if (count == 0) return null;
        if (_replacing && _view.Controller.DeclaredPosition is { } declared) return Math.Clamp(declared, 0, count - 1);
        return Math.Clamp(_view.Position, 0, count - 1);
    }

    /// <summary>
    /// Spec 908 WCP8 after PR #35's review (WCP-R1): MAUI rebuilds its item source for a new <c>Loop</c> or spacing and leaves
    /// the list at the start of its range, its extent re-estimated over several passes and its containers repositioned under
    /// the offset (W73: the shown item moved between 1 and 4 while nothing scrolled, and a swipe in that window landed on the
    /// item before). The rebuilt list is placed again as a new one (WCP6: isolated from input, hidden, under the watchdog),
    /// as is a list loaded again (M12).
    /// </summary>
    internal void PlaceAgain()
    {
        if (_disposed || _sv is null || _placement is not null || !_ready) return;
        Log("the list placed again");
        _projection = null;
        _own.Cancel();
        // An app's command accepted before it (on its way, or held by a barrier) is kept and run once the list is shown
        // (verification round 1, V2).
        if (_app.Active && _deferredApp is null) _deferredApp = (_app.Index, null, true);
        _app.Clear();
        ReleaseLandingHide("placed again");
        _ready = false;
        _replacing = true;
        // Its first rest after this is the placement's (an expiry may reveal another item): projected, not reported (AB35).
        _view.Controller.PlacedAgain();
        BeginPlacement();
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
        // The last jump's target was past the panel's estimated end and it stopped there: the panel's estimate (a list loaded
        // again re-estimates for several passes), so it doesn't count as a corrective jump (bounded: CarouselPlacement.Refund).
        if (!pending && _clampedJump is { } clamped)
        {
            _clampedJump = null;
            if (offset < clamped.Target - 0.5 && Math.Abs(offset - clamped.End) <= 1 && placement.Refund())
                Log($"the jump to {clamped.Target:0.#} stopped at the estimated end {clamped.End:0.#}: refunded");
        }
        var measured = Measure();
        var bound = measured is { } at && Bound(at.Container, declared);
        var step = placement.Step(measured?.Index ?? -1, measured?.Distance ?? 0, bound, declared, Count, _view.Loop, pitch, CarouselPaging.AlignTolerance(offset), pending);
        Log($"layout: offset {offset:0.#}, centred {measured?.Raw} ({measured?.Index}) at {measured?.Distance:0.#}, pending {pending}, bound {bound} -> {step}");
        switch (step)
        {
            case PlacementStep.Reveal:
                if (!CarouselPlacementSeams.HoldReveal) Reveal();
                break;
            case PlacementStep.Jump:
                // Looping, the shorter way round can run off the range's start (a list MAUI rebuilt sits at item 0 of it,
                // WCP-R1, run 48907008574: stuck at 0 asking for item 4 one back): the other way, then.
                var jump = placement.Jump;
                if (_view.Loop && offset + jump < -0.5) jump += Count * pitch;
                PlacementJump(sv, offset + jump + JumpError(pitch, placement.Jumps));
                break;
        }
    }

    private void PlacementJump(WC.ScrollViewer sv, double target)
    {
        target = Math.Max(0, target);
        _offsetAtJump = sv.HorizontalOffset;
        _jumpPass = _layoutPasses;
        Log($"placement jump to {target:0.#}");
        if (target > sv.ScrollableWidth + 0.5)
        {
            _clampedJump = (target, sv.ScrollableWidth);
            // The panel measured again at the next pass, so its estimate can grow toward the target (as AB14's chase does).
            _list.ItemsPanelRoot?.InvalidateMeasure();
            sv.InvalidateScrollInfo();
        }
        JumpTo(sv, target);
    }

    private (double Target, double End)? _clampedJump;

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
        _watchdogClock.Start(global::System.Diagnostics.Stopwatch.GetTimestamp());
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
        _watchdogClock.Frame(global::System.Diagnostics.Stopwatch.GetTimestamp());
        if (_watchdogClock.Frames >= WatchdogFrames) Expire();
    }

    // The 500 ms bound counts while frames flow: a UI thread stalled past it (run 48858780973: 730 ms, the placement's
    // layout pass delayed with it) fired the bound in the same burst as that pass and revealed the item before for two
    // frames. Nothing renders during a stall, so nothing waits to be shown; the bound waits for a few frames first.
    private void OnWatchdogTimer(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object e)
    {
        // Verification round 2's gate (49004864365): a 670 ms stall at a remount's start, and the bound fired 3 frames after
        // it, while the panel still bound its cells: one frame showed another item. After a stall the panel gets
        // WatchdogClock.MinFrames frames of its own before the bound (the frame cap still bounds it). The check reads the clock:
        // the timer can run before the first frame after a stall (verification round 3, Y1).
        if (!_watchdogClock.MayExpireOnTime(global::System.Diagnostics.Stopwatch.GetTimestamp()))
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
        _replacing = false;
        StopWatchdog();
        _list.LayoutUpdated -= OnPlacementLayout;
        if (_placement is { } placement) _lastJumps = placement.Jumps;
        _placement = null;
        ReleaseIsolation();
        _ready = true;
        if (!_barriers.Pending) RunDeferredApp();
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
        try
        {
            ChaseFrame();
        }
        catch (Exception ex)
        {
            // Never into the frame's dispatch; the hide's bound still releases it.
            Log($"the chase failed: {ex.GetType().Name}: {ex.Message}");
            DiagnosticLog.Warning(LogCategory.Reactor, "CarouselView.Chase", $"The carousel's stalled jump chase failed: {ex}");
        }
    });

    private void ChaseFrame()
    {
        if (_disposed || _landingHide is null)
        {
            Log($"the chase ends: {(_disposed ? "disposed" : "shown")}");
            return;
        }
        if (!_ownJump || _projection is not { Superseded: false } call || _own.Target is not { } target || _sv is not { } sv)
        {
            Log($"the chase ends: own jump {_ownJump}, projection {(_projection is null ? "none" : _projection.Superseded ? "superseded" : "open")}, target {_own.Target:0.#}");
            return;
        }
        if (Math.Abs(sv.HorizontalOffset - target) > CarouselPaging.AlignTolerance(target))
        {
            _list.ItemsPanelRoot?.InvalidateMeasure();
            sv.InvalidateScrollInfo();
            _list.UpdateLayout();
            AskOwnJumpAgain(sv, target);
            _list.UpdateLayout();
        }
        else Log($"the chase: at {sv.HorizontalOffset:0.#} for {target:0.#}, sample {Sample()}");
        if (Sample() is { Aligned: true } there && there.Shown == call.Target) ReleaseLandingHide("landed");
        else ChaseStalled();
    }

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
        DiagDisposed++;
        StopWatchdog();
        ReleaseLandingHide("retired");
        _list.LayoutUpdated -= OnPlacementLayout;
        _list.ContainerContentChanging -= OnContainerContentChanging;
        _list.Unloaded -= OnListUnloaded;
        _list.Loaded -= OnListLoaded;
        _handler.ScrollViewerFound -= Attach;
        if (_placement is not null)
        {
            _placement = null;
            ReleaseIsolation();
        }
        _disposed = true;
        _app.Dispose();
        _projection = null;
        if (_sv is { } sv)
        {
            sv.Loaded -= OnScrollViewerLoaded;
            sv.DirectManipulationStarted -= OnManipulationStarted;
            sv.DirectManipulationCompleted -= OnManipulationCompleted;
            sv.ViewChanging -= OnViewChanging;
            sv.ViewChanged -= OnViewChanged;
            sv.RemoveHandler(W.UIElement.KeyDownEvent, _userKey);
            sv.RemoveHandler(W.UIElement.PointerWheelChangedEvent, _userWheel);
            if (_offsetToken >= 0) sv.UnregisterPropertyChangedCallback(WC.ScrollViewer.HorizontalOffsetProperty, _offsetToken);
        }
    }
}
#endif
