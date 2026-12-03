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

    /// <summary>The native's focusability (Android), or <see langword="null"/> when there is no native yet or nothing to keep.</summary>
    public virtual bool? ReadFocusable(View view) => null;

    public virtual void WriteFocusable(View view, bool focusable) { }

    /// <summary>The view's recognizers were added before its native existed: write the native class's own default (§3.3.6).</summary>
    public virtual void RestoreDefaultFocusable(View view) { }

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

        public override IDisposable? ObserveDragEnd(View source, Action ended)
        {
            if (Outer(source)?.RootView is not { } root) return null;
            var observer = new DragEndObserver(root, ended);
            root.SetOnDragListener(observer);
            return observer;
        }

        /// <summary>
        /// The window root's drag listener for one drag: interested from its start, so the platform tells it the end,
        /// and nothing else (a drop that reaches the root, outside every target, is refused as it would be without it).
        /// </summary>
        private sealed class DragEndObserver(global::Android.Views.View root, Action ended)
            : Java.Lang.Object, global::Android.Views.View.IOnDragListener, IDisposable
        {
            private bool _done;

            public bool OnDrag(global::Android.Views.View? v, global::Android.Views.DragEvent? e)
            {
                switch (e?.Action)
                {
                    case global::Android.Views.DragAction.Started:
                        return true;
                    case global::Android.Views.DragAction.Ended:
                        if (!_done)
                        {
                            _done = true;
                            ended();
                        }
                        return true;
                    default:
                        return false;
                }
            }

            void IDisposable.Dispose()
            {
                _done = true;
                root.SetOnDragListener(null);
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

        public override void RestoreDefaultFocusable(View view)
        {
            if (Outer(view) is not { } platform) return;
            try
            {
                // A fresh native of the same class says what MAUI's tap recognizer overwrote.
                var constructor = platform.Class.GetConstructor(Java.Lang.Class.FromType(typeof(global::Android.Content.Context)));
                if (platform.Context is { } context && constructor.NewInstance(context) is global::Android.Views.View fresh) platform.Focusable = fresh.Focusable;
            }
            catch (Java.Lang.Exception)
            {
                // No (Context) constructor: leave the platform's value.
            }
        }
    }
#endif
}
