using System.Diagnostics;
using Microsoft.Maui.Graphics;

namespace Microsoft.UI.Reactor.Maui.Handlers;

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

    /// <summary>UIKit's cumulative pinch scale (Apple), or <see langword="null"/> to invert MAUI's values (PI2).</summary>
    public virtual double? NativePinchScale(View view) => null;

    /// <summary>Whether a pan update waits for the pointer event of the same touch (Android, PN3).</summary>
    public virtual bool PairsPanWithPointer => false;

    /// <summary>The native pan recognizer's location and velocity (Apple), or <see langword="null"/>.</summary>
    public virtual PanSample? NativePan(View view) => null;

    /// <summary>Feeds a paired pointer event to the velocity tracker; returns the velocity in DIP per millisecond (Android).</summary>
    public virtual Point TrackPointer(View view, PointerEventArgs e, bool down) => default;

    /// <summary>Reactor removed its pointer recognizer: the Mac's leftover right-click interaction goes too (PT2).</summary>
    public virtual void PointerRecognizerRemoved(View view) { }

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
        private static UIKit.UIView? Outer(View view) =>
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

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<View, object> Prepared = new();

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
            private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UIKit.UIWindow, Installed> Windows = new();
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

#if ANDROID
    private sealed class AndroidPort : InteractionPort
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<View, global::Android.Views.VelocityTracker> Trackers = new();

        private static global::Android.Views.View? Outer(View view) =>
            view.Handler is IViewHandler handler ? (handler.ContainerView ?? handler.PlatformView) as global::Android.Views.View : null;

        public override bool PairsPanWithPointer => true;

        public override Point TrackPointer(View view, PointerEventArgs e, bool down)
        {
            if (e.PlatformArgs?.MotionEvent is not { } motion) return default;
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

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<View, object> Prepared = new();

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
            private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<global::Android.Views.View, RootDragTracker> Roots = new();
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

    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Native);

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
