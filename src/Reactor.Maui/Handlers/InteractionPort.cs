using System.Diagnostics;
using Microsoft.Maui.Graphics;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>Whether a page is the one its window shows (KA3's page-current check).</summary>
internal static class PageVisibility
{
    /// <summary>Whether <paramref name="page"/> is shown through <paramref name="top"/> (system back's own walk: Shell, navigation, flyout, tabs).</summary>
    public static bool Shows(Page? top, Page page)
    {
        if (top is null) return false;
        if (ReferenceEquals(top, page)) return true;
        var visible = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Microsoft.UI.Reactor.Maui.Hosting.SystemBack.AddVisible(top, visible);
        return visible.Contains(page);
    }
}

/// <summary>A drag source's touch, as DL1 watches it (spec 906 §7.4.8).</summary>
internal enum TouchPhase { Began, Ended, Cancelled }

/// <summary>A native pan sample: the pointer in the view, and its velocity in DIP per millisecond (spec 906 §3.3.3 PN3, PN5).</summary>
internal readonly record struct PanSample(Point Position, Point Velocity);

/// <summary>
/// The platform side of interaction (spec 906 §3.3): the native pan and pinch recognizers' values, Android's pointer
/// pairing and velocity, the Mac's leftover right-click interaction, drag cancellation and Android focusability.
/// Headless tests replace it through <see cref="Override"/>.
/// </summary>
internal class InteractionPort
{
    [ThreadStatic] private static InteractionPort? t_override;
    private static readonly long s_start = Stopwatch.GetTimestamp();
    private static readonly InteractionPort s_platform = Create();

    /// <summary>Tests' port for the current thread.</summary>
    internal static InteractionPort? Override { get => t_override; set => t_override = value; }

    public static InteractionPort Current => t_override ?? s_platform;

    private static InteractionPort Create()
    {
#if IOS || MACCATALYST
        return new ApplePort();
#elif ANDROID
        return new AndroidPort();
#elif WINDOWS
        return new WindowsPort();
#else
        return new InteractionPort();
#endif
    }

    public virtual TimeSpan Now => Stopwatch.GetElapsedTime(s_start);

    public virtual void Delay(TimeSpan delay, Action work)
    {
        var dispatcher = Application.Current?.Dispatcher ?? Dispatcher.GetForCurrentThread();
        dispatcher?.DispatchDelayed(delay, work);
    }

    /// <summary>
    /// Spec 908 WI3: whether MAUI's pinch scale is already the fingers' ratio since the last update (Windows: WinUI's
    /// <c>ManipulationDelta.Delta.Scale</c>), so PI2's inversion of Android's <c>1 + (r − 1)·k</c> doesn't apply.
    /// </summary>
    public virtual bool PinchScaleIsRatio => false;

    /// <summary>UIKit's cumulative pinch scale (Apple), or <see langword="null"/> to invert MAUI's values (PI2).</summary>
    public virtual double? NativePinchScale(View view) => null;

    /// <summary>Whether a pan update waits for the pointer event of the same touch (Android, PN3).</summary>
    public virtual bool PairsPanWithPointer => false;

    /// <summary>
    /// Spec 908 WI3: whether the pan's position and velocity come from a pointer recognizer of Reactor's beside it, fed to
    /// <see cref="TrackPointer"/> (Windows: MAUI's pan reports only its translation). Unlike Android's pairing (PN3), each
    /// pan update is delivered at once with the latest pointer sample: WinUI raises the pointer event first.
    /// </summary>
    public virtual bool TracksPanPointer => false;

    /// <summary>The native pan recognizer's location and velocity (Apple), or <see langword="null"/>.</summary>
    public virtual PanSample? NativePan(View view) => null;

    /// <summary>
    /// Feeds a paired pointer event (a press, a move, or with <paramref name="released"/> the release) to the velocity
    /// tracker; returns the velocity in DIP per millisecond, or <see langword="null"/> when the event isn't the pan's
    /// pointer's (Windows, review M6: while the press's pointer is down, another touch's press, moves and release, or the
    /// mouse's, don't move the pan).
    /// </summary>
    public virtual Point? TrackPointer(View view, PointerEventArgs e, bool down, bool released = false) => new Point();

    /// <summary>
    /// The view's pan ended, completed or canceled (Windows: the tracker's pointer ownership ends; a cancellation raises
    /// no release). A no-op elsewhere.
    /// </summary>
    public virtual void PanEnded(View view) { }

    /// <summary>
    /// Spec 908 WI3 (Windows): follows the pointer of a running pan wherever it is in the window, with its position in the
    /// view's coordinates and the tracker's velocity. A mouse that leaves the view during a pan raises no more pointer events
    /// on it (no capture) while the manipulation goes on. <see langword="null"/> where the pan's pointer stays with the
    /// view (Android's touch) or isn't tracked.
    /// </summary>
    public virtual IDisposable? FollowPanPointer(View view, Action<Point, Point> moved) => null;

    /// <summary>Reactor removed its pointer recognizer: the Mac's leftover right-click interaction goes too (PT2).</summary>
    public virtual void PointerRecognizerRemoved(View view) { }

    /// <summary>
    /// Spec 908 WI3: whether a mouse button is still down during a pointer event, or <see langword="null"/> where the
    /// event doesn't tell (Apple, Android: a touch ends at its exit). On Windows a pressed mouse that leaves the view raises
    /// <c>Exited</c> and its press goes on (PT5: its moves after a rebind are the press owner's, not the next item's).
    /// </summary>
    public virtual bool? ButtonsDown(PointerEventArgs e) => null;

    /// <summary>
    /// Spec 908 WI3: whether Reactor refuses input to a view MAUI reads disabled, because the native doesn't (Windows).
    /// Apple's and Android's natives refuse it themselves (<c>UserInteractionEnabled</c>, <c>Enabled</c>).
    /// </summary>
    public virtual bool GatesDisabledInput => false;

    /// <summary>
    /// Observes the platform's own end of the drag a source started, a confirmation beside MAUI's <c>DropCompleted</c>
    /// (the primary terminal): Android, the window's <c>ACTION_DRAG_ENDED</c>. <see langword="null"/> on Apple: the drop
    /// side's end (the window observer's <c>sessionDidEnd</c>) comes before UIKit asks the drag interaction's delegate
    /// <c>willEndWithOperation</c>, whose cancel path reads the source's handler, so it can't release a source (spec 906
    /// §3.8.10: releasing there crashed MAUI's delegate). <paramref name="ended"/> must defer its work.
    /// </summary>
    public virtual IDisposable? ObserveDragEnd(View source, object? nativeKey, Action ended) => null;

    /// <summary>Asks the platform to cancel a running drag; false where there is no public cancellation (DD6).</summary>
    public virtual bool RequestDragCancel(View view) => false;

    /// <summary>
    /// Keeps a starting drag in the process (review of #25): Apple's drag item carries an empty item provider (no text
    /// and no snapshot for another app), Android's drag has no global flags.
    /// </summary>
    public virtual void RestrictDragToProcess(DragStartingEventArgs e) { }

    /// <summary>
    /// Whether a drag over a target came from outside the process: no MAUI package (Apple) or no local state (Android).
    /// In-process drags from plain MAUI sources aren't foreign.
    /// </summary>
    public virtual bool IsForeignDrag(DragEventArgs e) => e.Data is null;

    /// <summary>
    /// Refuses a second lift of a source whose drag is live (S1) without disturbing the first: MAUI's recognizer forgets a
    /// running drag when a start is cancelled (<c>SendDragStarting</c> clears its active flag and sets it only for a
    /// start that isn't), so the first drag's completion would never be reported. Apple: the start goes on with no drag
    /// items, so UIKit begins no drag. Elsewhere a cancel (Android has one drag system-wide: a source can't be lifted
    /// again while it runs).
    /// </summary>
    public virtual void RefuseDrag(DragStartingEventArgs e) => e.Cancel = true;

    /// <summary>
    /// DL1: watches the touches on a drag source's anchor passively (cancels and delays nothing), following the view to a
    /// new native; Apple only. Disposing removes it from the native it is on.
    /// </summary>
    public virtual IDisposable? WatchSourceTouches(View source, Action<TouchPhase> phase) => null;

    /// <summary>Whether <see cref="WatchSourceTouches"/> installs anything (Apple): elsewhere a drag source allocates nothing for it.</summary>
    public virtual bool WatchesSourceTouches => false;

    /// <summary>
    /// DL5: whether the native drag session's location in the source's window reads exactly (0, 0) — undocumented UIKit
    /// behaviour after a cancelled lift, used only to corroborate. <see langword="null"/> when it can't be read.
    /// </summary>
    public virtual bool? DragLocationIsZero(View source, object? nativeKey) => null;

    /// <summary>
    /// CX1: installs the platform's context-menu path for a view (Apple: a <c>UIContextMenuInteraction</c> of Reactor's on
    /// its anchor; Android: the native context click), which asks <paramref name="host"/> for the menu at each
    /// presentation. Disposing retires that instance (CX3).
    /// </summary>
    public virtual IDisposable? InstallContextMenu(IView view, ContextMenuHost host) => null;

    /// <summary>
    /// MB3: makes sure the menu-bar host exists (Apple: Reactor's selector added to the app delegate's class, and Reactor's
    /// item handler registered); false, with the reason, fails closed (C1). Elsewhere there is nothing to host.
    /// </summary>
    public virtual bool EnsureMenuBarHost(Page page, out string reason)
    {
        reason = "";
        return true;
    }

    /// <summary>Spec 908 WMB1b: whether a page's menu bar shows only inside a navigation toolbar's host (Windows).</summary>
    public virtual bool MenuBarNeedsToolbarHost => false;

    /// <summary>CX9: shows the view's menu now (Android's long press and context click: a popup anchored to the view).</summary>
    public virtual void ShowContextMenu(View view, ContextMenuHost host) { }

    // ── The keyboard order (spec 906 KA, KO) ────────────────────────────────

    /// <summary>KA4, KO8: the view's focus endpoint (its own native that takes focus, inside any wrapper), or none.</summary>
    public virtual object? FocusEndpoint(IView view) => null;

    /// <summary>KO3: whether the order is written into forward links (Android).</summary>
    public virtual bool WritesForwardLinks => false;

    /// <summary>
    /// Spec 908 WK1: whether the order is the platform's own, written as each endpoint's native <c>TabIndex</c> and
    /// <c>IsTabStop</c> (Windows), instead of KA/KO's page orders.
    /// </summary>
    public virtual bool WritesNativeTabOrder => false;

    /// <summary>WCX2, WK2: the native property values Reactor records and restores (Windows: dependency properties).</summary>
    public virtual INativeValuePort? NativeValues => null;

    /// <summary>WK1: the endpoint's native <c>TabIndex</c> property (Windows: <c>Control.TabIndexProperty</c>).</summary>
    public virtual object? TabIndexProperty => null;

    /// <summary>WK1: the endpoint's native <c>IsTabStop</c> property (Windows: <c>Control.IsTabStopProperty</c>).</summary>
    public virtual object? IsTabStopProperty => null;

    /// <summary>KO3: the endpoint's id, generated when it has none.</summary>
    public virtual int EnsureFocusId(object endpoint) => TabOrder.NoId;

    /// <summary>V1: the endpoint's id as it stands (<see cref="TabOrder.NoId"/> when it has none).</summary>
    public virtual int ReadFocusId(object endpoint) => TabOrder.NoId;

    /// <summary>V1: sets the endpoint's id (a generated unique one, or its recorded original back).</summary>
    public virtual void WriteFocusId(object endpoint, int id) { }

    /// <summary>V1: a new id no view has.</summary>
    public virtual int NewFocusId() => TabOrder.NoId;

    /// <summary>KO3: calls <paramref name="changed"/> when the view's handler (so its endpoint) changes, until disposed.</summary>
    public virtual IDisposable WatchEndpoint(IView view, Action changed) => HandlerEvents.Subscribe(view, changed);

    /// <summary>
    /// Spec 908 WK1 (verification M7): a native around <paramref name="endpoint"/> whose own <c>TabIndex</c> places it among
    /// its siblings (WinUI's <c>TabFocusNavigation = Local</c> scopes the endpoint's to inside it: a search bar's
    /// <c>AutoSuggestBox</c>), or <see langword="null"/>. Reactor writes the declared <c>TabIndex</c> there too.
    /// </summary>
    public virtual object? TabIndexScope(IView view, object endpoint) => null;

    public virtual int ReadNextFocus(object endpoint) => TabOrder.NoId;

    public virtual void WriteNextFocus(object endpoint, int id) { }

    /// <summary>KO2: moves focus to the endpoint.</summary>
    public virtual bool RequestFocus(object endpoint) => false;

    /// <summary>
    /// KA2: whether the page's host can serve an order (Reactor's page handler; Apple: a focus system), else why not (an
    /// empty reason: not yet known, nothing to report).
    /// </summary>
    public virtual bool TabOrderHosted(Page page, out string reason)
    {
        reason = "this platform has no keyboard order";
        return false;
    }

    /// <summary>
    /// KA2: whether <see cref="TabOrderHosted"/> can be trusted inside a focus update. iOS and iPadOS: no; a Tab creates a
    /// transient focus system for its own update, so a window without one outside the ask still reads as having one.
    /// </summary>
    public virtual bool HostVerdictReliableInAsk => true;

    /// <summary>KA3: the page's entry a focus item belongs to (Apple walks up from the item to an endpoint).</summary>
    public virtual TabOrder.Entry? EntryOf(TabOrder.PageOrder order, object item) =>
        order.ByEndpoint.TryGetValue(item, out var entry) ? entry : null;

    /// <summary>KA5: whether the entry's endpoint can take focus now.</summary>
    public virtual bool Candidate(TabOrder.PageOrder order, TabOrder.Entry entry) => true;

    /// <summary>KA3: whether the page is the one its window shows now (not covered, not navigated away).</summary>
    public virtual bool IsCurrentPage(Page page) => true;

    /// <summary>MB4: whether the page is in the window that has the keyboard (Apple: the foreground-active scene's key window).</summary>
    public virtual bool InKeyWindow(Page page) => true;

    public virtual void BecomeFirstResponder(object endpoint) { }

    /// <summary>KA3: posts the move to the next main-loop turn.</summary>
    public virtual void PostFocusMove(Page page, Action move) => page.Dispatcher.Dispatch(move);

    /// <summary>The platform's identity of a starting drag (Apple: the native drag session), or <see langword="null"/>.</summary>
    public virtual object? DragStartKey(DragStartingEventArgs e) => null;

    /// <summary>The platform's identity of the drag a completion ends (Apple: its native drag session), or <see langword="null"/>.</summary>
    public virtual object? DragEndKey(DropCompletedEventArgs e) => null;

    /// <summary>The platform's drop session of a drop (Apple), matched with the visit's (S1); <see langword="null"/> elsewhere.</summary>
    public virtual object? PlatformDropKey(DropEventArgs e) => null;

    /// <summary>The platform's drop session, as a visit's key when MAUI passes no package (Apple).</summary>
    public virtual object? PlatformDragKey(DragEventArgs e) => null;

    /// <summary>
    /// Observes the platform's own end of the drag a target is visited by, for a visit no Reactor session ends (Android:
    /// the window's <c>ACTION_DRAG_ENDED</c>, or the target's detachment, after which Android dispatches nothing to it;
    /// Apple: the window's observing drop interaction's <c>sessionDidEnd</c> for the visit's drop session, which UIKit
    /// reports even when MAUI's delegate forwards no leave or drop, as for a drop the target rejected). MAUI's leave and
    /// drop still end the visit first where they come. <paramref name="ended"/> must defer its work.
    /// </summary>
    public virtual IDisposable? ObserveVisitEnd(View target, DragEventArgs e, Action ended) => null;

    /// <summary>
    /// A drag source or drop target was set up: the platform's end-of-drag observer is installed on the window it is
    /// attached to, before any drag starts, and again on every attach (a view moved to another window, or a new native).
    /// </summary>
    public virtual void PrepareDragAndDrop(View view) { }

    /// <summary>
    /// Makes sure the window the view is in now has the end-of-drag observer (S6, "ensure on use"): called as a drag
    /// starts, as a visit begins and whenever a drag source or drop target is applied, besides the attach hooks.
    /// </summary>
    public virtual void EnsureDragObserver(View view) { }

    /// <summary>Test seam: whether the window the view is attached to has the end-of-drag observer, else <see langword="null"/>.</summary>
    internal virtual bool? HasRootDragTracker(View view) => null;

    /// <summary>
    /// Test seam (Apple): removes the window observers and stops installing them (<see langword="false"/>), or installs
    /// them again on the view's window (<see langword="true"/>), to characterize a drag with and without them.
    /// </summary>
    internal virtual void SetWindowObservers(View anyView, bool on) { }

    /// <summary>The native's focusability (Android), or <see langword="null"/> when there is no native yet or nothing to keep.</summary>
    public virtual bool? ReadFocusable(View view) => null;

    public virtual void WriteFocusable(View view, bool focusable) { }

    /// <summary>
    /// Reports the focusability of the view's native once it exists, after MAUI's gesture manager has set it up (Android:
    /// the view's <c>HandlerChanged</c>, raised after MAUI's own handler, which subscribed in the view's constructor).
    /// <see langword="null"/> when there is nothing to wait for.
    /// </summary>
    public virtual IDisposable? WatchNativeBirth(View view, Action<bool> born) => null;

#if IOS || MACCATALYST
    private sealed class ApplePort : InteractionPort
    {
        private static UIKit.UIView? Outer(IView view) =>
            view.Handler is IViewHandler handler ? (handler.ContainerView ?? handler.PlatformView) as UIKit.UIView : null;

        private static T? Find<T>(View view, string className) where T : UIKit.UIGestureRecognizer
        {
            if (Outer(view)?.GestureRecognizers is not { } recognizers) return null;
            T? idle = null;
            foreach (var recognizer in recognizers)
            {
                // MAUI's own recognizers are the plain UIKit classes; UIKit's private subclasses are skipped.
                if (recognizer is not T typed || recognizer.Class.Name != className) continue;
                if (typed.State is UIKit.UIGestureRecognizerState.Began or UIKit.UIGestureRecognizerState.Changed
                    or UIKit.UIGestureRecognizerState.Ended) return typed;
                idle ??= typed;
            }
            return idle;
        }

        public override double? NativePinchScale(View view) =>
            Find<UIKit.UIPinchGestureRecognizer>(view, "UIPinchGestureRecognizer")?.Scale;

        public override PanSample? NativePan(View view)
        {
            if (Find<UIKit.UIPanGestureRecognizer>(view, "UIPanGestureRecognizer") is not { } pan
                || view.Handler?.PlatformView is not UIKit.UIView inner) return null;
            var location = pan.LocationInView(inner);
            var velocity = pan.VelocityInView(null);
            return new PanSample(new Point(location.X, location.Y), new Point(velocity.X / 1000, velocity.Y / 1000));
        }

        public override void RestrictDragToProcess(DragStartingEventArgs e) =>
            e.PlatformArgs?.SetItemProvider(new Foundation.NSItemProvider());

        /// <summary>
        /// S2: a native session's identity holds its managed peer, so the object (and its handle) lives as long as the
        /// identity is kept; the runtime returns the same peer for the same live object, so identities compare by it.
        /// </summary>
        private static NativeIdentity? Identity(object? native) =>
            native is ObjCRuntime.INativeObject { Handle: var handle } && handle != ObjCRuntime.NativeHandle.Zero
                && ObjCRuntime.Runtime.GetNSObject(handle) is { } peer ? new NativeIdentity(peer, (nint)handle) : null;

        public override object? DragStartKey(DragStartingEventArgs e) => Identity(e.PlatformArgs?.DragSession);

        public override IDisposable? WatchSourceTouches(View source, Action<TouchPhase> phase) => new SourceTouchWatch(source, phase);

        public override bool WatchesSourceTouches => true;

        public override bool? DragLocationIsZero(View source, object? nativeKey)
        {
            if (nativeKey is not NativeIdentity { Native: Foundation.NSObject peer }
                || ObjCRuntime.Runtime.GetINativeObject<UIKit.IUIDragSession>(peer.Handle, false) is not { } session) return null;
            var window = Outer(source)?.Window;
            if (window is null) return null;
            var location = session.LocationInView(window);
            return location.X == 0 && location.Y == 0;
        }

        /// <summary>
        /// DL1's watch: a recognizer of Reactor's on the source's anchor that never recognizes, cancels and delays nothing
        /// and recognizes alongside every other; it reports its touches and moves with the view to a new native.
        /// </summary>
        private sealed class SourceTouchWatch : IDisposable
        {
            private readonly View _view;
            private readonly Watcher _watcher;
            private UIKit.UIView? _on;
            private bool _disposed;

            public SourceTouchWatch(View view, Action<TouchPhase> phase)
            {
                _view = view;
                _watcher = new Watcher(phase);
                view.HandlerChanged += OnHandlerChanged;
                Install();
            }

            private void OnHandlerChanged(object? sender, EventArgs e) => Install();

            private void Install()
            {
                if (_disposed) return;
                var outer = Outer(_view);
                if (ReferenceEquals(outer, _on)) return;
                _on?.RemoveGestureRecognizer(_watcher);
                _on = outer;
                _on?.AddGestureRecognizer(_watcher);
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                _view.HandlerChanged -= OnHandlerChanged;
                _on?.RemoveGestureRecognizer(_watcher);
                _on = null;
            }

            private sealed class Watcher : UIKit.UIGestureRecognizer
            {
                private readonly Action<TouchPhase> _phase;

                public Watcher(Action<TouchPhase> phase)
                {
                    _phase = phase;
                    CancelsTouchesInView = false;
                    DelaysTouchesBegan = false;
                    DelaysTouchesEnded = false;
                    ShouldRecognizeSimultaneously = static (_, _) => true;
                }

                public override void TouchesBegan(Foundation.NSSet touches, UIKit.UIEvent evt)
                {
                    base.TouchesBegan(touches, evt);
                    _phase(TouchPhase.Began);
                }

                public override void TouchesEnded(Foundation.NSSet touches, UIKit.UIEvent evt)
                {
                    base.TouchesEnded(touches, evt);
                    State = UIKit.UIGestureRecognizerState.Failed;
                    _phase(TouchPhase.Ended);
                }

                public override void TouchesCancelled(Foundation.NSSet touches, UIKit.UIEvent evt)
                {
                    base.TouchesCancelled(touches, evt);
                    State = UIKit.UIGestureRecognizerState.Failed;
                    _phase(TouchPhase.Cancelled);
                }
            }
        }

        public override void RefuseDrag(DragStartingEventArgs e)
        {
            if (e.PlatformArgs is { } platform) platform.SetDragItems([]);
            else e.Cancel = true;
        }

        public override object? DragEndKey(DropCompletedEventArgs e) =>
            Identity(e.PlatformArgs?.DragSession ?? e.PlatformArgs?.DropSession?.LocalDragSession);

        public override object? PlatformDragKey(DragEventArgs e) => Identity(e.PlatformArgs?.DropSession);

        public override object? PlatformDropKey(DropEventArgs e) => Identity(e.PlatformArgs?.DropSession);

        public override IDisposable? ObserveVisitEnd(View target, DragEventArgs e, Action ended)
        {
            WindowDropObserver.Ensure(Outer(target)?.Window);
            // The drop session, and the drag it carries (an in-process drag's), whichever the window's end names.
            var drop = e.PlatformArgs?.DropSession;
            return NativeDragEnds.Register(Identity(drop), Identity(drop?.LocalDragSession), ended);
        }

        public override void EnsureDragObserver(View view) => WindowDropObserver.Ensure(Outer(view)?.Window);

        private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<View, object> Prepared = new();

        public override void PrepareDragAndDrop(View view)
        {
            EnsureDragObserver(view);
            if (Prepared.TryGetValue(view, out _)) return;
            Prepared.Add(view, new object());
            // Every native the view gets, in every window it is loaded into (Loaded follows the native's window).
            view.HandlerChanged += static (s, _) => WindowDropObserver.Ensure(Outer((View)s!)?.Window);
            view.Loaded += static (s, _) => WindowDropObserver.Ensure(Outer((View)s!)?.Window);
        }

        internal override bool? HasRootDragTracker(View view) =>
            Outer(view)?.Window is { } window ? WindowDropObserver.Has(window) : null;

        internal override void SetWindowObservers(View anyView, bool on)
        {
            WindowDropObserver.Enabled = on;
            if (on) WindowDropObserver.Ensure(Outer(anyView)?.Window);
            else WindowDropObserver.RemoveAll();
        }

        /// <summary>
        /// The window's observing drop interaction (spec 906 §3.8.10, V4): MAUI's drag and drop delegate receives UIKit's
        /// ends of a session and forwards nothing, and its interactions' delegates are readonly. An interaction on the
        /// window itself, an ancestor of every view in it, leaves MAUI's untouched (characterization I11) and is told the
        /// end of every session that entered it (I11). It accepts only a session's first ask, so it is entered (where the
        /// drag first crosses an area no other drop interaction covers, typically at the lift) and told the end, then
        /// declines every later ask: an interaction on every view's ancestor that kept accepting is asked again when UIKit
        /// re-routes a drop over a default-height text field, takes it and cancels it (I12: an Entry's drop lost). It also
        /// declines an ask while the drag is over a view with a drop interaction of its own or a native text input (S4):
        /// there it would stand in for UIKit's own routing; a session that never crosses a plain area isn't observed, and
        /// Reactor targets fall back to MAUI's leave, drop and the session's completion. While it is the destination it
        /// proposes <c>Cancel</c>, as no target would,
        /// and it never performs a drop. One per window. Its ends release drop targets' visits only: a source's session waits
        /// for MAUI's completion, which follows the drag side's <c>willEndWithOperation</c> (the drop side ends first).
        /// </summary>
        private sealed class WindowDropObserver : UIKit.UIDropInteractionDelegate
        {
            private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<UIKit.UIWindow, Installed> Windows = new();
            private static readonly List<WeakReference<UIKit.UIWindow>> s_installed = [];

            internal static bool Enabled = true;

            // The drop sessions this window's observer has accepted, held (S2) until their end.
            private readonly HashSet<NativeIdentity> _accepted = [];

            private sealed class Installed(WindowDropObserver observer, UIKit.UIDropInteraction interaction)
            {
                // The interaction holds its delegate weakly: the window's entry keeps it alive.
                public WindowDropObserver Observer { get; } = observer;
                public UIKit.UIDropInteraction Interaction { get; } = interaction;
            }

            public static bool Has(UIKit.UIWindow window) => Windows.TryGetValue(window, out _);

            public static void Ensure(UIKit.UIWindow? window)
            {
                if (!Enabled || window is null || Windows.TryGetValue(window, out _)) return;
                var observer = new WindowDropObserver();
                var interaction = new UIKit.UIDropInteraction(observer);
                window.AddInteraction(interaction);
                Windows.Add(window, new Installed(observer, interaction));
                s_installed.Add(new WeakReference<UIKit.UIWindow>(window));
            }

            public static void RemoveAll()
            {
                foreach (var weak in s_installed)
                    if (weak.TryGetTarget(out var window) && Windows.TryGetValue(window, out var installed))
                    {
                        window.RemoveInteraction(installed.Interaction);
                        Windows.Remove(window);
                    }
                s_installed.Clear();
            }

            public override bool CanHandleSession(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session)
            {
                // DL2: every ask is evidence the drag began, whether this observer accepts it or declines.
                DragSessions.NoteAsked(Identity(session.LocalDragSession), "observer");
                if (Identity(session) is not { } identity || _accepted.Contains(identity)) return false;
                if (interaction.View is not UIKit.UIView window || !PlainAt(window, session.LocationInView(window), interaction)) return false;
                return _accepted.Add(identity);
            }

            /// <summary>
            /// S4: no view under the drag, up to the window, has a drop interaction of its own or is a native text input;
            /// there the observer accepting changes nothing UIKit would route.
            /// </summary>
            private static bool PlainAt(UIKit.UIView window, CoreGraphics.CGPoint location, UIKit.UIDropInteraction own)
            {
                for (var view = window.HitTest(location, null); view is not null && !ReferenceEquals(view, window); view = view.Superview)
                {
                    if (view is UIKit.UITextField or UIKit.UITextView or UIKit.IUITextInput) return false;
                    // Interactions of private classes come back as protocol wrappers: their peers name the bound class.
                    foreach (var other in view.Interactions)
                        if (other is ObjCRuntime.INativeObject { Handle: var handle } && handle != own.Handle
                            && ObjCRuntime.Runtime.GetNSObject(handle) is UIKit.UIDropInteraction) return false;
                }
                return true;
            }

            public override UIKit.UIDropProposal SessionDidUpdate(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session) =>
                new(UIKit.UIDropOperation.Cancel);

            public override void SessionDidEnd(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session)
            {
                var identity = Identity(session);
                if (identity is not null) _accepted.Remove(identity);
                NativeDragEnds.End(identity, Identity(session.LocalDragSession));
            }
        }

        // ── Context menus (spec 906 CX1–CX4) ────────────────────────────────


        public override IDisposable? InstallContextMenu(IView view, ContextMenuHost host) => new AppleContextMenu(view, host);

        public override bool EnsureMenuBarHost(Page page, out string reason) => MenuBarHost.Ensure(page, out reason);

        // ── The keyboard order (KA) ────────────────────────────────────────

        public override object? FocusEndpoint(IView view)
        {
            if (FocusEndpoints.IsContainer(view) || view.Handler?.PlatformView is not UIKit.UIView platform) return null;
            if (platform is UIKit.UITextField or UIKit.UITextView) return platform;
            // A control whose text input is inside it (a search bar): its own descendant, never another view's.
            var pending = new Stack<UIKit.UIView>(platform.Subviews);
            while (pending.Count > 0)
            {
                var candidate = pending.Pop();
                if (candidate is UIKit.UITextField or UIKit.UITextView) return candidate;
                foreach (var child in candidate.Subviews) pending.Push(child);
            }
            return null;
        }

        public override bool TabOrderHosted(Page page, out string reason)
        {
            reason = "";
            if (page.Handler is not ReactorPageHandler)
            {
                reason = "its page isn't one Reactor's page handler hosts (a page Reactor didn't create, or UseReactorDirectViews() not called)";
                return false;
            }
            // K-10: without a focus system (iPadOS with Full Keyboard Access off) UIKit skips the ask for some Tabs (I19a).
            if ((page.Handler.PlatformView as UIKit.UIView)?.Window is not { } window)
            {
                reason = ""; // not yet in a window: unknown, decided at a later recompute
                return false;
            }
            if (UIKit.UIFocusSystem.Create(window) is null)
            {
                reason = "the window has no focus system (iPadOS without Full Keyboard Access)";
                return false;
            }
            return true;
        }

#if !MACCATALYST
        public override bool HostVerdictReliableInAsk => false;

#endif
        public override TabOrder.Entry? EntryOf(TabOrder.PageOrder order, object item)
        {
            for (var view = item as UIKit.UIView; view is not null; view = view.Superview)
                if (order.ByEndpoint.TryGetValue(view, out var entry)) return entry;
            return null;
        }

        public override bool Candidate(TabOrder.PageOrder order, TabOrder.Entry entry)
        {
            if (entry.Endpoint is not UIKit.UIView { Window: not null } view || !(view.CanBecomeFirstResponder || view.CanBecomeFocused)) return false;
            // Hidden itself or under any hidden superview up to the page's own view: not focusable now (the page's
            // ancestors are the window's, and a page that isn't shown takes no Tab; each level is a native call, so the
            // walk stops there: a Tab's decision stays at its cost without the walk, §7.11.9).
            var pageView = order.Page.Handler?.PlatformView as UIKit.UIView;
            for (UIKit.UIView? v = view; v is not null; v = v.Superview)
            {
                if (v.Hidden) return false;
                if (ReferenceEquals(v, pageView)) break;
            }
            return true;
        }

        public override bool IsCurrentPage(Page page)
        {
            if (page.Handler is null || page.Window is not { } window) return false;
            var top = window.Navigation.ModalStack.LastOrDefault() ?? window.Page;
            return PageVisibility.Shows(top, page);
        }

        public override bool InKeyWindow(Page page)
        {
            if (page.Window?.Handler?.PlatformView is not UIKit.UIWindow window) return false;
            var windows = new List<KeyWindow.Candidate>();
            foreach (var scene in UIKit.UIApplication.SharedApplication.ConnectedScenes)
                if (scene is UIKit.UIWindowScene windowScene && windowScene.KeyWindow is { } key)
                    windows.Add(new(key, windowScene.ActivationState == UIKit.UISceneActivationState.ForegroundActive, key.IsKeyWindow,
                        key.TraitCollection.ActiveAppearance switch
                        {
                            UIKit.UIUserInterfaceActiveAppearance.Active => true,
                            UIKit.UIUserInterfaceActiveAppearance.Inactive => false,
                            _ => null,
                        }));
            var owner = KeyWindow.Owner(windows);
            if (owner is null && windows.Count > 1 && !_ambiguousSaid)
            {
                _ambiguousSaid = true;
                Trace.TraceWarning("Reactor: a menu-bar command ran nothing: no single window owns the keyboard among the app's scenes (spec 906 MB4).");
            }
            return ReferenceEquals(owner, window);
        }

        private static bool _ambiguousSaid;

        public override void BecomeFirstResponder(object endpoint) => (endpoint as UIKit.UIResponder)?.BecomeFirstResponder();

        public override void PostFocusMove(Page page, Action move) => UIKit.UIApplication.SharedApplication.BeginInvokeOnMainThread(move);

        /// <summary>
        /// CX1, CX3: one <c>UIContextMenuInteraction</c> of Reactor's on the view's anchor, its delegate held here (the
        /// interaction holds it weakly); it follows the view to a new native, and its retirement removes it from the native
        /// it was added to and dismisses its menu.
        /// </summary>
        private sealed class AppleContextMenu : IDisposable
        {
            private readonly IView _view;
            private readonly ContextMenuHost _host;
            private readonly ContextMenuDelegate _delegate;
            private readonly UIKit.UIContextMenuInteraction _interaction;
            private readonly IDisposable _handlerWatch;
            private UIKit.UIView? _on;
            private object? _lookedAgainFor;
            private bool _disposed;

            public AppleContextMenu(IView view, ContextMenuHost host)
            {
                _view = view;
                _host = host;
                _delegate = new ContextMenuDelegate(host);
                _interaction = new UIKit.UIContextMenuInteraction(_delegate);
                _handlerWatch = HandlerEvents.Subscribe(view, Install);
                Install();
            }

            private void Install()
            {
                if (_disposed) return;
                var anchor = Outer(_view);
                // A direct view announces its handler before MAUI has given the handler its native (ToHandler sets the
                // view's handler first): the native exists once that call returns, so look again after it.
                if (anchor is null && _view.Handler is { } handler && !ReferenceEquals(_lookedAgainFor, handler))
                {
                    _lookedAgainFor = handler;
                    _host.Node.Root.Post(Install);
                    return;
                }
                if (ReferenceEquals(anchor, _on)) return;
                _on?.RemoveInteraction(_interaction);
                _on = anchor;
                _on?.AddInteraction(_interaction);
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                _handlerWatch.Dispose();
                _interaction.DismissMenu();
                _on?.RemoveInteraction(_interaction);
                _on = null;
                _delegate.Host = null;
            }
        }

        private sealed class ContextMenuDelegate(ContextMenuHost host) : Foundation.NSObject, UIKit.IUIContextMenuInteractionDelegate
        {
            public ContextMenuHost? Host = host;
            private long? _presentation;

            public UIKit.UIContextMenuConfiguration? GetConfigurationForMenu(UIKit.UIContextMenuInteraction interaction, CoreGraphics.CGPoint location)
            {
                // CX2: built from the live records at each presentation; nothing to show is no menu (and UIKit may then
                // offer the click to MAUI's pointer interaction itself).
                if (Host?.Present() is not { } model) return null;
#if MACCATALYST
                ForwardSecondaryPress(interaction, location);
#endif
                _presentation = Host.PresentationBegan();
                var menu = Materialize(model, string.Empty);
                ContextMenuSeams.LastMenu = menu;
                return UIKit.UIContextMenuConfiguration.Create(null, null, _ => menu);
            }

#if MACCATALYST
            /// <summary>
            /// CX6: a right click is offered to one of the view's context-menu interactions. MAUI's
            /// <c>FakeRightClickPointerInteraction</c> (a secondary-button pointer recognizer's) delivers the press only when
            /// it is the one asked; when Reactor's is asked instead, it is asked here, first, so the press always happens
            /// and before the menu. Not asked again if it already delivered this click's press.
            /// </summary>
            private void ForwardSecondaryPress(UIKit.UIContextMenuInteraction interaction, CoreGraphics.CGPoint location)
            {
                if (Host?.View is not View view || Interaction.SecondaryPressOpen(view) || interaction.View is not { } native) return;
                foreach (var other in native.Interactions)
                {
                    if (other == interaction || other is not UIKit.UIContextMenuInteraction fake
                        || other.GetType().Name != "FakeRightClickPointerInteraction"
                        || fake.Delegate is not UIKit.UIContextMenuInteractionDelegate pointerDelegate) continue;
                    pointerDelegate.GetConfigurationForMenu(fake, location);
                    ContextMenuSeams.ForwardedPresses++;
                    return;
                }
            }
#endif

            [Foundation.Export("contextMenuInteraction:willEndForConfiguration:animator:")]
            public void WillEnd(UIKit.UIContextMenuInteraction interaction, UIKit.UIContextMenuConfiguration configuration, UIKit.IUIContextMenuInteractionAnimating? animator)
            {
                // DL3: decided after the end's animation (a drag that began from the preview has been routed by then, I22).
                var host = Host;
                var presentation = _presentation;
                _presentation = null;
                if (host is null) return;
                if (animator is null) host.PresentationEnded(presentation);
                else animator.AddCompletion(() => host.PresentationEnded(presentation));
            }

            private static UIKit.UIMenu Materialize(ContextMenuModel model, string title, UIKit.UIImage? image = null)
            {
                var children = new List<UIKit.UIMenuElement>();
                foreach (var group in model.Groups)
                {
                    var entries = group.Select(Entry).ToArray();
                    if (model.Groups.Count == 1) children.AddRange(entries);
                    else children.Add(UIKit.UIMenu.Create(string.Empty, null, UIKit.UIMenuIdentifier.None, UIKit.UIMenuOptions.DisplayInline, entries));
                }
                // UIMenuIdentifier.None: a title is never parsed into a system menu (I16a).
                return UIKit.UIMenu.Create(title, image, UIKit.UIMenuIdentifier.None, 0, children.ToArray());
            }

            private static UIKit.UIMenuElement Entry(ContextMenuEntry entry)
            {
                var image = entry.Icon is { Length: > 0 } icon ? UIKit.UIImage.FromBundle(icon) : null;
                if (entry.Sub is { } sub) return Materialize(sub, entry.Title, image);
                var invoke = entry.Invoke;
                var action = UIKit.UIAction.Create(entry.Title, image, null, _ => invoke?.Invoke());
                if (!entry.IsEnabled) action.Attributes = UIKit.UIMenuElementAttributes.Disabled;
                return action;
            }
        }

        public override void PointerRecognizerRemoved(View view)
        {
#if MACCATALYST
            // MAUI adds FakeRightClickPointerInteraction for a secondary-button pointer recognizer and never removes it.
            foreach (var recognizer in view.GestureRecognizers)
                if (recognizer is PointerGestureRecognizer { Buttons: var buttons } && (buttons & ButtonsMask.Secondary) != 0) return;
            if (Outer(view) is not { } platform) return;
            foreach (var interaction in platform.Interactions)
                if (interaction.GetType().Name == "FakeRightClickPointerInteraction") platform.RemoveInteraction(interaction);
#endif
        }
    }
#endif

#if WINDOWS
    /// <summary>
    /// Spec 908 WMB6–WMB7: the menu bar's dispatch guards on Windows. WinUI keeps a covered page's and an inactive
    /// window's menu items alive and invocable (W17.3, W17.7), so the base port's <see langword="true"/> would run them.
    /// </summary>
    private sealed class WindowsPort : InteractionPort
    {
        private static bool _ambiguousSaid;

        /// <summary>WCX1: Reactor's WinUI <c>MenuFlyout</c> as the native's <c>ContextFlyout</c>, restored by WCX2's rule.</summary>
        public override IDisposable? InstallContextMenu(IView view, ContextMenuHost host) => new WindowsContextMenu(view, host);

        public override bool TracksPanPointer => true;

        public override bool PinchScaleIsRatio => true;

        public override bool GatesDisabledInput => true;

        /// <summary>WI3: the WinUI element the drag started on; WinUI raises the drag's <c>DropCompleted</c> on it.</summary>
        public override object? DragStartKey(DragStartingEventArgs e) => e.PlatformArgs?.Sender;

        /// <summary>
        /// WI3: WinUI's own <c>DropCompleted</c> on the element the drag started on, beside MAUI's (the primary terminal).
        /// MAUI disposes a view's gesture manager when its window goes (an ancestor removed, the drop unmounting the
        /// source), so MAUI's <c>DropCompleted</c> never comes for such a source; WinUI still raises its own.
        /// </summary>
        public override IDisposable? ObserveDragEnd(View source, object? nativeKey, Action ended) =>
            nativeKey is Microsoft.UI.Xaml.UIElement element ? new WinDropCompletedWatch(element, ended) : null;

        private sealed class WinDropCompletedWatch : IDisposable
        {
            private Microsoft.UI.Xaml.UIElement? _element;
            private readonly Action _ended;

            public WinDropCompletedWatch(Microsoft.UI.Xaml.UIElement element, Action ended)
            {
                _element = element;
                _ended = ended;
                element.DropCompleted += OnDropCompleted;
            }

            private void OnDropCompleted(Microsoft.UI.Xaml.UIElement sender, Microsoft.UI.Xaml.DropCompletedEventArgs args) => _ended();

            public void Dispose()
            {
                if (_element is null) return;
                _element.DropCompleted -= OnDropCompleted;
                _element = null;
            }
        }

        public override bool? ButtonsDown(PointerEventArgs e) =>
            e.PlatformArgs?.PointerRoutedEventArgs?.GetCurrentPoint(null)?.Properties is { } p
                ? p.IsLeftButtonPressed || p.IsRightButtonPressed || p.IsMiddleButtonPressed
                : null;

        private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<View, PointerVelocity> Velocities = new();

        /// <summary>WI3: the pointer's velocity in DIP per millisecond, in window coordinates (the view's own movement isn't the pointer's).</summary>
        public override void PanEnded(View view)
        {
            if (Velocities.TryGetValue(view, out var tracker)) tracker.EndOwnership();
        }

        public override Point? TrackPointer(View view, PointerEventArgs e, bool down, bool released = false)
        {
            // WinUI's own point, as FollowPanPointer reads it: one move seen by both is one sample (same time, same place).
            Point at;
            double time;
            uint? pointer = null;
            if (e.PlatformArgs?.PointerRoutedEventArgs?.GetCurrentPoint(null) is { } point)
            {
                at = new Point(point.Position.X, point.Position.Y);
                time = point.Timestamp / 1000.0;
                pointer = point.PointerId;
            }
            else if (e.GetPosition(null) is { } position)
            {
                at = position;
                time = Stopwatch.GetElapsedTime(s_start).TotalMilliseconds;
            }
            else return new Point();
            var tracker = Velocities.GetValue(view, static _ => new PointerVelocity());
            return tracker.Track(pointer, time, at, down, released, (id, ended) => WatchPressEnd(view, id, ended));
        }

        /// <summary>
        /// Verification round 3: the owner's press lasts until its release or cancellation anywhere in the window (handled
        /// events too), whether or not a pan was recognized (a touch canceled before MAUI's first delta raises no pan end).
        /// </summary>
        private static IDisposable? WatchPressEnd(View view, uint pointer, Action ended)
        {
            if (view.Handler?.PlatformView is not Microsoft.UI.Xaml.UIElement native || native.XamlRoot?.Content is not Microsoft.UI.Xaml.UIElement root)
                return null;
            var handler = new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) =>
            {
                if (e.Pointer.PointerId == pointer) ended();
            });
            root.AddHandler(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent, handler, true);
            root.AddHandler(Microsoft.UI.Xaml.UIElement.PointerCanceledEvent, handler, true);
            return new ActionDisposable(() =>
            {
                root.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent, handler);
                root.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerCanceledEvent, handler);
            });
        }

        /// <summary>
        /// WI3: the window content's pointer moves, handled ones too, while a pan runs: the same samples as
        /// <see cref="TrackPointer"/> (one timestamp, one sample) and the ones outside the view.
        /// </summary>
        public override IDisposable? FollowPanPointer(View view, Action<Point, Point> moved)
        {
            if (view.Handler?.PlatformView is not Microsoft.UI.Xaml.UIElement native || native.XamlRoot?.Content is not Microsoft.UI.Xaml.UIElement root)
                return null;
            var tracker = Velocities.GetValue(view, static _ => new PointerVelocity());
            void Report(Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) =>
                moved(new Point(e.GetCurrentPoint(native).Position.X, e.GetCurrentPoint(native).Position.Y), tracker.Velocity);
            // Review M6: only the pan's pointer moves it; a move without movement reports nothing (verification T5).
            var move = new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) =>
            {
                var p = e.GetCurrentPoint(null);
                if (tracker.Add(p.PointerId, p.Timestamp / 1000.0, new Point(p.Position.X, p.Position.Y)) == PointerSample.Moved) Report(e);
            });
            // Review M5: its release outside the view counts too, and ends its ownership.
            var release = new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) =>
            {
                var p = e.GetCurrentPoint(null);
                if (tracker.Release(p.PointerId, p.Timestamp / 1000.0, new Point(p.Position.X, p.Position.Y))) Report(e);
            });
            // The owner's cancellation is the press watch's (TrackPointer's WatchPressEnd), which lives as long as the press.
            root.AddHandler(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, move, true);
            root.AddHandler(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent, release, true);
            return new ActionDisposable(() =>
            {
                root.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, move);
                root.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent, release);
            });
        }

        public override bool WritesNativeTabOrder => true;

        public override bool MenuBarNeedsToolbarHost => true;

        public override INativeValuePort NativeValues => WinUIValues.Instance;

        public override object TabIndexProperty => Microsoft.UI.Xaml.Controls.Control.TabIndexProperty;

        public override object IsTabStopProperty => Microsoft.UI.Xaml.Controls.Control.IsTabStopProperty;

        /// <summary>WK1: the native control that takes focus (the entry's text box, a button, a switch).</summary>
        public override object? FocusEndpoint(IView view) => WindowsFocus.Endpoint(view);

        public override IDisposable WatchEndpoint(IView view, Action changed) => WindowsFocus.Watch(view, changed);

        public override object? TabIndexScope(IView view, object endpoint) =>
            view.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.AutoSuggestBox box && !ReferenceEquals(box, endpoint) ? box : null;

        /// <summary>WMB6: as Apple's, through the system back's walk (Shell, navigation, flyout, tabs, modals).</summary>
        public override bool IsCurrentPage(Page page)
        {
            if (page.Handler is null || page.Window is not { } window) return false;
            var top = window.Navigation.ModalStack.LastOrDefault() ?? window.Page;
            return PageVisibility.Shows(top, page);
        }

        /// <summary>WMB7: the page's window is the one window WinUI last activated and hasn't deactivated.</summary>
        public override bool InKeyWindow(Page page)
        {
            if (page.Window?.Handler?.PlatformView is not Microsoft.UI.Xaml.Window native) return false;
            var natives = new List<object>();
            foreach (var window in Application.Current?.Windows ?? [])
                if (window.Handler?.PlatformView is Microsoft.UI.Xaml.Window n)
                {
                    WindowsActivation.Track(n);
                    natives.Add(n);
                }
            var owner = WindowsActivation.Log.Owner(natives);
            if (owner is null && natives.Count > 1 && !_ambiguousSaid)
            {
                _ambiguousSaid = true;
                Trace.TraceWarning("Reactor: a menu-bar command ran nothing: no single window is active (spec 908 WMB7).");
            }
            return ReferenceEquals(owner, native);
        }
    }
#endif

#if ANDROID
    private sealed class AndroidPort : InteractionPort
    {
        private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<View, global::Android.Views.VelocityTracker> Trackers = new();

        private static global::Android.Views.View? Outer(IView view) =>
            view.Handler is IViewHandler handler ? (handler.ContainerView ?? handler.PlatformView) as global::Android.Views.View : null;

        public override bool PairsPanWithPointer => true;

        public override Point? TrackPointer(View view, PointerEventArgs e, bool down, bool released = false)
        {
            if (e.PlatformArgs?.MotionEvent is not { } motion) return new Point();
            var tracker = Trackers.GetValue(view, static _ => global::Android.Views.VelocityTracker.Obtain()!);
            if (down) tracker.Clear();
            // Window coordinates: the view's own movement (a translation, an animation) isn't the pointer's.
            var copy = global::Android.Views.MotionEvent.Obtain(motion)!;
            copy.SetLocation(motion.RawX, motion.RawY);
            tracker.AddMovement(copy);
            copy.Recycle();
            tracker.ComputeCurrentVelocity(1);
            var density = Outer(view)?.Resources?.DisplayMetrics?.Density ?? 1f;
            return new Point(tracker.XVelocity / density, tracker.YVelocity / density);
        }

        public override IDisposable? ObserveDragEnd(View source, object? nativeKey, Action ended) =>
            RootDragTracker.For(WindowRoot(Outer(source)))?.Register(ended);

        /// <summary>The window root of an attached native; a detached one's RootView is only its own subtree's top.</summary>
        private static global::Android.Views.View? WindowRoot(global::Android.Views.View? platform) =>
            platform is { IsAttachedToWindow: true } ? platform.RootView : null;

        internal override bool? HasRootDragTracker(View view) =>
            WindowRoot(Outer(view)) is { } root ? RootDragTracker.Has(root) : null;

        public override void RestrictDragToProcess(DragStartingEventArgs e) =>
            e.PlatformArgs?.SetDragFlags((global::Android.Views.DragFlags)0);

        public override bool IsForeignDrag(DragEventArgs e) => e.Data is null || e.PlatformArgs?.DragEvent?.LocalState is null;

        public override void EnsureDragObserver(View view) => RootDragTracker.For(WindowRoot(Outer(view)));

        private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<View, object> Prepared = new();

        public override void PrepareDragAndDrop(View target)
        {
            EnsureDragObserver(target);
            if (Prepared.TryGetValue(target, out _)) return;
            Prepared.Add(target, new object());
            // Every native the view gets, on every attach: the window it is attached to has the tracker.
            global::Android.Views.View? hooked = null;
            void OnAttached(object? sender, global::Android.Views.View.ViewAttachedToWindowEventArgs e) => RootDragTracker.For(WindowRoot(hooked));
            void Hook()
            {
                // The platform view, not its container: it stays through a container change and attaches with it.
                var platform = target.Handler?.PlatformView as global::Android.Views.View;
                if (ReferenceEquals(platform, hooked)) return;
                if (hooked is not null) hooked.ViewAttachedToWindow -= OnAttached;
                hooked = platform;
                if (hooked is null) return;
                hooked.ViewAttachedToWindow += OnAttached;
                RootDragTracker.For(WindowRoot(hooked));
            }
            target.HandlerChanged += (_, _) => Hook();
            Hook();
        }

        // ── Context menus (spec 906 CX9) ────────────────────────────────────


        public override IDisposable? InstallContextMenu(IView view, ContextMenuHost host) => new AndroidContextMenu(view, host);

        // ── The keyboard order (KO) ────────────────────────────────────────

        public override object? FocusEndpoint(IView view)
        {
            if (FocusEndpoints.IsContainer(view) || view.Handler?.PlatformView is not global::Android.Views.View platform) return null;
            // H3: a control whose input is inside it: its first focusable descendant, depth first, never inside another
            // view's content (a MAUI layout or content host below it). A search view is focusable itself but hands focus
            // to its query editor, which is the view that holds focus; any other focusable control (a collection's
            // recycler, say) is its own endpoint.
            if ((!platform.Focusable || platform is AndroidX.AppCompat.Widget.SearchView or global::Android.Widget.SearchView)
                && FirstFocusable(platform) is { } inner) return inner;
            return platform.Focusable ? platform : null;

            static global::Android.Views.View? FirstFocusable(global::Android.Views.View parent)
            {
                if (parent is not global::Android.Views.ViewGroup group) return null;
                for (var i = 0; i < group.ChildCount; i++)
                {
                    if (group.GetChildAt(i) is not { Visibility: global::Android.Views.ViewStates.Visible } child
                        || child is Microsoft.Maui.Platform.LayoutViewGroup or Microsoft.Maui.Platform.ContentViewGroup) continue;
                    if (child.Focusable) return child;
                    if (FirstFocusable(child) is { } nested) return nested;
                }
                return null;
            }
        }

        public override bool WritesForwardLinks => true;

        public override int EnsureFocusId(object endpoint)
        {
            var view = (global::Android.Views.View)endpoint;
            if (view.Id == global::Android.Views.View.NoId) view.Id = global::Android.Views.View.GenerateViewId();
            return view.Id;
        }

        public override int ReadFocusId(object endpoint) => ((global::Android.Views.View)endpoint).Id;

        public override void WriteFocusId(object endpoint, int id) => ((global::Android.Views.View)endpoint).Id = id;

        public override int NewFocusId() => global::Android.Views.View.GenerateViewId();

        public override int ReadNextFocus(object endpoint) => ((global::Android.Views.View)endpoint).NextFocusForwardId;

        public override void WriteNextFocus(object endpoint, int id) => ((global::Android.Views.View)endpoint).NextFocusForwardId = id;

        public override bool RequestFocus(object endpoint) => ((global::Android.Views.View)endpoint).RequestFocus();

        public override bool TabOrderHosted(Page page, out string reason)
        {
            reason = page.Handler is ReactorPageHandler or null ? "" : "its page isn't one Reactor's page handler hosts (a page Reactor didn't create, or UseReactorDirectViews() not called)";
            return reason.Length == 0;
        }

        public override void ShowContextMenu(View view, ContextMenuHost host) => (host.Native as AndroidContextMenu)?.Show();

        /// <summary>
        /// CX9: the native context click (a mouse's secondary button) on the view's anchor, following it to a new native, and
        /// the popup the long press and the context click show, built from the live records at each show and dismissed by
        /// the instance's retirement.
        /// </summary>
        private sealed class AndroidContextMenu : IDisposable
        {
            private readonly IView _view;
            private readonly ContextMenuHost _host;
            private readonly IDisposable _handlerWatch;
            private global::Android.Views.View? _on;
            private global::AndroidX.AppCompat.Widget.PopupMenu? _popup;
            private bool _disposed;

            public AndroidContextMenu(IView view, ContextMenuHost host)
            {
                _view = view;
                _host = host;
                _handlerWatch = HandlerEvents.Subscribe(view, Install);
                Install();
            }

            private void Install()
            {
                if (_disposed) return;
                var anchor = Outer(_view);
                if (ReferenceEquals(anchor, _on)) return;
                if (_on is not null) _on.ContextClick -= OnContextClick;
                _on = anchor;
                if (_on is not null) _on.ContextClick += OnContextClick;
            }

            private void OnContextClick(object? sender, global::Android.Views.View.ContextClickEventArgs e) => e.Handled = Show();

            public bool Show()
            {
                if (_disposed || _on is not { Context: { } context } anchor || _host.Present() is not { } model) return false;
                _popup?.Dismiss();
                var popup = new global::AndroidX.AppCompat.Widget.PopupMenu(context, anchor);
                var actions = new List<Action?>();
                Fill(popup.Menu, model, actions);
                popup.MenuItemClick += (_, e) =>
                {
                    var id = e.Item?.ItemId ?? -1;
                    if (id >= 0 && id < actions.Count) actions[id]?.Invoke();
                };
                popup.DismissEvent += (_, _) => { if (ReferenceEquals(_popup, popup)) _popup = null; };
                _popup = popup;
                ContextMenuSeams.LastMenu = popup;
                popup.Show();
                return true;
            }

            private static void Fill(global::Android.Views.IMenu menu, ContextMenuModel model, List<Action?> actions)
            {
                for (var g = 0; g < model.Groups.Count; g++)
                {
                    foreach (var entry in model.Groups[g])
                    {
                        var id = actions.Count;
                        actions.Add(entry.Invoke);
                        if (entry.Sub is { } sub)
                        {
                            var subMenu = menu.AddSubMenu(g, id, global::Android.Views.IMenu.None, new Java.Lang.String(entry.Title))!;
                            Fill(subMenu, sub, actions);
                            continue;
                        }
                        menu.Add(g, id, global::Android.Views.IMenu.None, new Java.Lang.String(entry.Title))!.SetEnabled(entry.IsEnabled);
                    }
                    // Separators are group dividers.
                    if (OperatingSystem.IsAndroidVersionAtLeast(28)) menu.SetGroupDividerEnabled(true);
                }
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                _handlerWatch.Dispose();
                if (_on is not null) _on.ContextClick -= OnContextClick;
                _on = null;
                _popup?.Dismiss();
                _popup = null;
            }
        }

        public override IDisposable? ObserveVisitEnd(View target, DragEventArgs e, Action ended)
        {
            if (Outer(target) is not { } platform) return null;
            var once = new Once(ended);
            var registration = RootDragTracker.For(WindowRoot(platform))?.Register(once.Run);
            void OnDetached(object? sender, global::Android.Views.View.ViewDetachedFromWindowEventArgs e) => once.Run();
            platform.ViewDetachedFromWindow += OnDetached;
            return new Disposer(() =>
            {
                registration?.Dispose();
                platform.ViewDetachedFromWindow -= OnDetached;
            });
        }

        private sealed class Once(Action action)
        {
            private bool _done;

            public void Run()
            {
                if (_done) return;
                _done = true;
                action();
            }
        }

        private sealed class Disposer(Action dispose) : IDisposable
        {
            public void Dispose() => dispose();
        }

        /// <summary>
        /// The window root's drag listener: interested in every drag from its start, so the platform tells it every end,
        /// and nothing else (a drop that reaches the root, outside every target, is refused as it would be without it).
        /// One per window, shared by sources' sessions and targets' visits.
        /// </summary>
        private sealed class RootDragTracker : Java.Lang.Object, global::Android.Views.View.IOnDragListener
        {
            private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<global::Android.Views.View, RootDragTracker> Roots = new();
            private readonly List<Action> _ended = [];

            public static bool Has(global::Android.Views.View root) => Roots.TryGetValue(root, out _);

            public static RootDragTracker? For(global::Android.Views.View? root)
            {
                if (root is null) return null;
                return Roots.GetValue(root, static r =>
                {
                    var tracker = new RootDragTracker();
                    r.SetOnDragListener(tracker);
                    return tracker;
                });
            }

            public IDisposable Register(Action ended)
            {
                _ended.Add(ended);
                return new Disposer(() => _ended.Remove(ended));
            }

            public bool OnDrag(global::Android.Views.View? v, global::Android.Views.DragEvent? e)
            {
                switch (e?.Action)
                {
                    case global::Android.Views.DragAction.Started:
                        return true;
                    case global::Android.Views.DragAction.Ended:
                        var ended = _ended.ToArray();
                        _ended.Clear();
                        foreach (var action in ended) action();
                        return true;
                    default:
                        return false;
                }
            }
        }

        public override bool RequestDragCancel(View view)
        {
            if (Outer(view) is not { } platform) return false;
            platform.CancelDragAndDrop();
            return true;
        }

        public override bool? ReadFocusable(View view) => Outer(view)?.Focusable;

        public override void WriteFocusable(View view, bool focusable)
        {
            if (Outer(view) is { } platform) platform.Focusable = focusable;
        }

        public override IDisposable? WatchNativeBirth(View view, Action<bool> born)
        {
            void OnChanged(object? sender, EventArgs e)
            {
                if (Outer(view) is not { } platform) return;
                view.HandlerChanged -= OnChanged;
                born(platform.Focusable);
            }
            view.HandlerChanged += OnChanged;
            return new Disposer(() => view.HandlerChanged -= OnChanged);
        }
    }
#endif
}

/// <summary>
/// A platform object's identity (spec 906 §3.8.11, S2): it holds the object itself, strongly, for as long as the identity
/// is kept (a session's key until its terminal, a visit's until it ends, a registration until it runs), so the object
/// can't be freed and its handle reused by another while anything compares with it. Identities are equal when they hold
/// the same object; the handle is for diagnostics only and is never compared.
/// </summary>
internal sealed class NativeIdentity(object native, nint handle)
{
    public object Native { get; } = native;
    public nint Handle { get; } = handle;

    public override bool Equals(object? obj) => obj is NativeIdentity other && ReferenceEquals(Native, other.Native);

    public override int GetHashCode() => global::System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Native);

    public override string ToString() => $"native 0x{Handle:x}";
}

/// <summary>
/// The platform's own ends of drags, by native identity (spec 906 §3.8.10, V4): Apple's window observers report each
/// drop session's end with the drag session it carries, and each registration (a source's session by its drag session,
/// a target's visit by its drop session or the drag in it) runs once, for its own drag only. A registration must defer its
/// work (the end runs inside UIKit's dispatch) and be idempotent: MAUI's own report may have ended it already.
/// </summary>
internal static class NativeDragEnds
{
    private sealed class Registration(object? key, object? alternate, Action ended) : IDisposable
    {
        public object? Key { get; } = key;
        public object? Alternate { get; } = alternate;
        public Action Ended { get; } = ended;

        public bool Matches(object? a, object? b) =>
            (Key is not null && (Equals(Key, a) || Equals(Key, b))) || (Alternate is not null && (Equals(Alternate, a) || Equals(Alternate, b)));

        public void Dispose() => t_waiting?.Remove(this);
    }

    [ThreadStatic] private static List<Registration>? t_waiting;

    /// <summary>Test seam: the registrations waiting on this thread.</summary>
    internal static int Waiting => t_waiting?.Count ?? 0;

    internal static void ResetForTests() => t_waiting?.Clear();

    /// <summary>Runs <paramref name="ended"/> once when a drag named by either key ends; <see langword="null"/> with no key.</summary>
    public static IDisposable? Register(object? key, object? alternate, Action ended)
    {
        if (key is null && alternate is null) return null;
        var registration = new Registration(key, alternate, ended);
        (t_waiting ??= []).Add(registration);
        return registration;
    }

    /// <summary>The platform ended the drag named by <paramref name="key"/> (and <paramref name="alternate"/>).</summary>
    public static void End(object? key, object? alternate)
    {
        if (t_waiting is not { Count: > 0 } waiting) return;
        List<Registration>? ended = null;
        for (var i = waiting.Count - 1; i >= 0; i--)
            if (waiting[i].Matches(key, alternate))
            {
                (ended ??= []).Add(waiting[i]);
                waiting.RemoveAt(i);
            }
        if (ended is null) return;
        for (var i = ended.Count - 1; i >= 0; i--) ended[i].Ended();
    }
}

/// <summary>
/// MB4 (V3): the window that owns the keyboard, among each connected scene's key window. With several foreground-active
/// scenes (an iPad's split view, a Mac's windows) each has a key window: the owner is the one that is foreground-active,
/// the app's key window and not drawn inactive; where the active appearance tells the windows apart, the one drawn
/// active. None, or more than one: <see langword="null"/>, and a menu command runs nothing (fail closed).
/// </summary>
internal static class KeyWindow
{
    /// <param name="Window">The scene's key window.</param>
    /// <param name="ForegroundActive">Its scene's activation state is foreground-active.</param>
    /// <param name="IsKey">The window reports itself the key window.</param>
    /// <param name="Active">Its trait collection's active appearance: drawn active, inactive, or unspecified.</param>
    internal readonly record struct Candidate(object Window, bool ForegroundActive, bool IsKey, bool? Active);

    internal static object? Owner(IReadOnlyList<Candidate> windows)
    {
        object? only = null, activeOnly = null;
        int count = 0, active = 0;
        foreach (var w in windows)
        {
            if (!w.ForegroundActive || !w.IsKey || w.Active == false) continue;
            count++;
            only = w.Window;
            if (w.Active == true)
            {
                active++;
                activeOnly = w.Window;
            }
        }
        if (active > 0) return active == 1 ? activeOnly : null;
        return count == 1 ? only : null;
    }
}

/// <summary>
/// A pointer's velocity from its recent samples (spec 908 WI3, Windows' pan): the displacement over the samples of the last
/// <see cref="Window"/> milliseconds divided by their time span, in DIP per millisecond (spec 906 PN5's unit). Older
/// samples are dropped, but the two newest always count: after a pause the velocity is the move over the pause. Samples
/// at one timestamp (WinUI raising one move to two listeners) are one sample, and a sample that didn't move is none, but
/// it tells the time: a pointer that rested longer than the window has velocity 0 (review M5: a pan held still, then
/// released, ends at rest). The press's pointer owns the tracker from its press to its release: another pointer's press,
/// moves and release are refused meanwhile (review M6), and after the release a new press takes it.
/// </summary>
/// <summary>Diagnostics (not for merge): REACTOR_DIAG pan-samples, the trackers' samples as they came.</summary>
public static class PointerVelocityDiag
{
    public static readonly bool On = (Environment.GetEnvironmentVariable("REACTOR_DIAG") ?? "").Contains("pan-samples", StringComparison.Ordinal);
    public static readonly global::System.Collections.Concurrent.ConcurrentQueue<string> Samples = new();

    internal static void Add(string what)
    {
        if (!On) return;
        Samples.Enqueue(what);
        while (Samples.Count > 400 && Samples.TryDequeue(out _)) { }
    }

    public static string Take()
    {
        var all = string.Join(" ", Samples);
        Samples.Clear();
        return all;
    }
}

internal sealed class PointerVelocity
{
    /// <summary>How far back the estimate looks, in milliseconds (Android's tracker uses about 100 ms).</summary>
    internal const double Window = 100;

    private readonly List<(double Time, Point At)> _samples = [];
    private double _latest = double.NegativeInfinity;
    /// <summary>The owner: the pressed pointer, from its press to its release (null: none, or a press without an id).</summary>
    private uint? _pointer;
    /// <summary>The platform's watch on the owner's press: its release or cancellation anywhere ends the ownership.</summary>
    private IDisposable? _pressWatch;

    public void Clear()
    {
        _samples.Clear();
        _latest = double.NegativeInfinity;
        Disown();
    }

    private void Disown()
    {
        _pointer = null;
        var watch = _pressWatch;
        _pressWatch = null;
        watch?.Dispose();
    }

    /// <summary>
    /// A pointer event, as the Windows port feeds it: a press (<paramref name="down"/>), a release or a move. Returns the
    /// velocity, or null when it isn't the owner's. An accepted press with an id is watched through
    /// <paramref name="watchPressEnd"/> (the id, the callback to run at its release or cancellation) until the ownership ends,
    /// so a press whose pan never started, or ended without a release, still lets the next press take it (verification
    /// round 3).
    /// </summary>
    public Point? Track(uint? pointer, double timeMs, Point at, bool down, bool released, Func<uint, Action, IDisposable?>? watchPressEnd)
    {
        if (down)
        {
            if (!Press(pointer, timeMs, at)) return null;
            if (pointer is { } id && watchPressEnd is not null) _pressWatch = watchPressEnd(id, () => EndOwnership(id));
            return Velocity;
        }
        if (released) return Release(pointer, timeMs, at) ? Velocity : null;
        return Add(pointer, timeMs, at) switch
        {
            PointerSample.Moved => Velocity,
            // A move without movement changes nothing (verification T5: one more than 100 ms into a stall read 0).
            PointerSample.Still => MoveVelocity,
            _ => null,
        };
    }

    private bool Foreign(uint? pointer) => _pointer is { } owner && pointer is { } id && id != owner;

    /// <summary>
    /// A press: the tracker starts over, owned by <paramref name="pointer"/> (null: any pointer's samples count), unless
    /// the owner is still down and this is another pointer's press (refused: false).
    /// </summary>
    public bool Press(uint? pointer, double timeMs, Point at)
    {
        PointerVelocityDiag.Add($"P{timeMs:0.0}#{pointer}{(Foreign(pointer) ? "refused" : "")}");
        if (Foreign(pointer)) return false;
        Clear();
        _pointer = pointer;
        Add(timeMs, at);
        return true;
    }

    /// <summary>Adds a move unless it is another pointer's than the owner's; says whether it moved.</summary>
    public PointerSample Add(uint? pointer, double timeMs, Point at)
    {
        if (Foreign(pointer)) { PointerVelocityDiag.Add($"F{timeMs:0.0}#{pointer}"); return PointerSample.Refused; }
        return Add(timeMs, at) ? PointerSample.Moved : PointerSample.Still;
    }

    /// <summary>The owner's release: its sample counts and the ownership ends. Another pointer's is refused (false).</summary>
    public bool Release(uint? pointer, double timeMs, Point at)
    {
        PointerVelocityDiag.Add($"R{timeMs:0.0}#{pointer}");
        if (Foreign(pointer)) return false;
        Add(timeMs, at);
        Disown();
        return true;
    }

    /// <summary>
    /// The ownership ends without a release (the pan ended or was canceled): the next press, any pointer's, takes it. With
    /// <paramref name="pointer"/>, only if that pointer is the owner.
    /// </summary>
    public void EndOwnership(uint? pointer = null)
    {
        if (pointer is null || !Foreign(pointer)) Disown();
    }

    /// <summary>Adds a sample; returns whether it moved (a new position, or a later position at the newest one's time).</summary>
    public bool Add(double timeMs, Point at)
    {
        _latest = Math.Max(_latest, timeMs);
        // A second sample at the newest one's time replaces it (one move raised to two listeners), and a sample at the
        // newest one's position is no sample: WinUI raises a move without movement when what is under a resting pointer
        // changes (a render). Either would leave the window with no movement in it, and the velocity 0 (the device's
        // Interaction_Pan_Values read 0 for an update in gate runs).
        bool moved;
        if (_samples.Count > 0 && _samples[^1].Time == timeMs)
        {
            moved = _samples[^1].At != at;
            _samples[^1] = (timeMs, at);
            PointerVelocityDiag.Add($"={timeMs:0.0}:{at.X:0.####},{at.Y:0.####}");
        }
        else if (_samples.Count > 0 && _samples[^1].At == at)
        {
            PointerVelocityDiag.Add($"s{timeMs:0.0}");
            return false;
        }
        else
        {
            moved = true;
            _samples.Add((timeMs, at));
        }
        var drop = 0;
        while (_samples.Count - drop > 2 && timeMs - _samples[drop].Time > Window) drop++;
        if (drop > 0) _samples.RemoveRange(0, drop);
        if (PointerVelocityDiag.On)
            PointerVelocityDiag.Add($"+{timeMs:0.0}:{at.X:0.####},{at.Y:0.####}[{string.Join(";", _samples.Select(x => $"{x.Time:0.0}:{x.At.X:0.####}"))}]v{MoveVelocity.X:0.###}");
        return moved;
    }

    /// <summary>The velocity, 0 once the pointer has rested longer than <see cref="Window"/> since its last move.</summary>
    public Point Velocity => _samples.Count > 0 && _latest - _samples[^1].Time > Window ? default : MoveVelocity;

    /// <summary>The velocity over the samples, as of the last move (a rest since then not counted).</summary>
    public Point MoveVelocity
    {
        get
        {
            if (_samples.Count < 2) return default;
            var (first, last) = (_samples[0], _samples[^1]);
            var span = last.Time - first.Time;
            if (span <= 0) return default;
            return new Point((last.At.X - first.At.X) / span, (last.At.Y - first.At.Y) / span);
        }
    }
}

/// <summary>What <see cref="PointerVelocity.Add(uint?, double, Point)"/> made of a sample.</summary>
internal enum PointerSample
{
    /// <summary>Another pointer's than the owner's: not counted.</summary>
    Refused,

    /// <summary>The owner's, at its last position: it tells the time only.</summary>
    Still,

    /// <summary>The owner's, moved.</summary>
    Moved,
}
