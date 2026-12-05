using System.Diagnostics;
using Microsoft.Maui.Graphics;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>A native pan sample: the pointer in the view, and its velocity in DIP per millisecond (spec 072 §3.3.3 PN3, PN5).</summary>
internal readonly record struct PanSample(Point Position, Point Velocity);

/// <summary>
/// The platform side of interaction (spec 072 §3.3): the native pan and pinch recognizers' values, Android's pointer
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
    /// Observes the platform's own end of the drag a source started (Android: the window's <c>ACTION_DRAG_ENDED</c>), for a
    /// source MAUI no longer hears about; <see langword="null"/> where MAUI's report is enough.
    /// </summary>
    public virtual IDisposable? ObserveDragEnd(View source, Action ended) => null;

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

    /// <summary>The platform's identity of a starting drag (Apple: the native drag session), or <see langword="null"/>.</summary>
    public virtual object? DragStartKey(DragStartingEventArgs e) => null;

    /// <summary>The platform's identity of the drag a completion ends (Apple: its native drag session), or <see langword="null"/>.</summary>
    public virtual object? DragEndKey(DropCompletedEventArgs e) => null;

    /// <summary>The platform's drop session, as a visit's key when MAUI passes no package (Apple).</summary>
    public virtual object? PlatformDragKey(DragEventArgs e) => null;

    /// <summary>
    /// Observes the platform's own end of the drag a target is visited by, for a visit no Reactor session ends (Android:
    /// the window's <c>ACTION_DRAG_ENDED</c>, or the target's detachment, after which Android dispatches nothing to it).
    /// <see langword="null"/> where MAUI's leave or drop always ends the visit (Apple: UIKit tells the drop interaction
    /// the session exited even after its view was removed, §3.8.4 deviation 5).
    /// </summary>
    public virtual IDisposable? ObserveVisitEnd(View target, Action ended) => null;

    /// <summary>
    /// A drop target was set up: the platform's end-of-drag observer is installed on the window it is attached to, before
    /// any drag starts, and again on every attach (Android: a view moved to another window, or a new native).
    /// </summary>
    public virtual void PrepareDropTarget(View target) { }

    /// <summary>Test seam: whether the window the view is attached to has the end-of-drag observer (Android), else <see langword="null"/>.</summary>
    internal virtual bool? HasRootDragTracker(View view) => null;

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

        public override object? DragStartKey(DragStartingEventArgs e) =>
            e.PlatformArgs?.DragSession is ObjCRuntime.INativeObject session ? session.Handle : null;

        public override object? DragEndKey(DropCompletedEventArgs e) =>
            (e.PlatformArgs?.DragSession ?? e.PlatformArgs?.DropSession?.LocalDragSession) is ObjCRuntime.INativeObject session ? session.Handle : null;

        public override object? PlatformDragKey(DragEventArgs e) =>
            e.PlatformArgs?.DropSession is ObjCRuntime.INativeObject session ? session.Handle : null;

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

        public override IDisposable? ObserveDragEnd(View source, Action ended) =>
            RootDragTracker.For(WindowRoot(Outer(source)))?.Register(ended);

        /// <summary>The window root of an attached native; a detached one's RootView is only its own subtree's top.</summary>
        private static global::Android.Views.View? WindowRoot(global::Android.Views.View? platform) =>
            platform is { IsAttachedToWindow: true } ? platform.RootView : null;

        internal override bool? HasRootDragTracker(View view) =>
            WindowRoot(Outer(view)) is { } root ? RootDragTracker.Has(root) : null;

        public override void RestrictDragToProcess(DragStartingEventArgs e) =>
            e.PlatformArgs?.SetDragFlags((global::Android.Views.DragFlags)0);

        public override bool IsForeignDrag(DragEventArgs e) => e.Data is null || e.PlatformArgs?.DragEvent?.LocalState is null;

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<View, object> Prepared = new();

        public override void PrepareDropTarget(View target)
        {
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

        public override IDisposable? ObserveVisitEnd(View target, Action ended)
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
