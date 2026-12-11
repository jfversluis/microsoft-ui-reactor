namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>The carousel's platform port (spec 904 §5.4): what each platform reads and how it waits.</summary>
internal static class CarouselPorts
{
    /// <summary>
    /// Whether this platform has a port. Without one (the plain target, headless only) the controller has none: the position
    /// is written at mount and nothing else happens (spec 908 WCP10: the fallback retired).
    /// </summary>
#if IOS || MACCATALYST || ANDROID || WINDOWS
    public const bool IsSupported = true;
#else
    public const bool IsSupported = false;
#endif

    public static ICarouselPort? Create(ReactorCarouselView view)
    {
#if IOS || MACCATALYST
        return new UIKitCarouselPort(view);
#elif ANDROID
        return new AndroidCarouselPort(view);
#elif WINDOWS
        if (view.Handler is ReactorCarouselViewHandler handler && handler.PlatformView is Microsoft.UI.Xaml.Controls.ListViewBase list)
            return new WinUICarouselPort(view, handler, list);
        // Spec 908 §5.7.1 AB19 (PR #35's review, M3): without UseReactor() MAUI resolves its own CarouselViewHandler for
        // Reactor's carousel. MAUI 11.0.0 can't be told otherwise from the view: a registered handler for a base type wins over
        // an [ElementHandler] on the subclass (MauiHandlersFactory.GetHandler). So the failure is loud, at the first mount: an
        // error on the trace listeners (the debugger's output) and the warning on Reactor's event source, once per process.
        if (view.Handler is not null && !s_noHandlerLogged)
        {
            s_noHandlerLogged = true;
            var message = MissingHandlerMessage(view.Handler.GetType().FullName);
            MissingHandlerReports++;
            global::System.Diagnostics.Trace.TraceError(message);
            Microsoft.UI.Reactor.Core.Diagnostics.DiagnosticLog.Warning(Microsoft.UI.Reactor.Core.Diagnostics.LogCategory.Reactor, "CarouselView.Handler", message);
        }
        return null;
#else
        _ = view;
        return null;
#endif
    }

#if WINDOWS
    private static bool s_noHandlerLogged;

    /// <summary>How often the missing-handler error was raised (device tests).</summary>
    internal static int MissingHandlerReports { get; private set; }

    /// <summary>Lets a test raise the error again (it is once per process).</summary>
    internal static void ResetMissingHandlerReport() => s_noHandlerLogged = false;

    internal static string MissingHandlerMessage(string? handlerType) =>
        $"Reactor's CarouselView on Windows is rendered by {handlerType}, not Reactor's handler: call UseReactor() (or UseReactorDirectViews()) on the MauiAppBuilder. Without it the carousel's position is written at mount only: it never reports a swipe and never follows a declared change.";
#endif

    /// <summary>Spec 908 WCP8: after a publication that changed <c>Loop</c> or the spacing (Windows applies them; a no-op elsewhere).</summary>
    public static void AfterPublish(ReactorCarouselView view, bool loop, double spacing)
    {
#if WINDOWS
        (view.Handler as ReactorCarouselViewHandler)?.RefreshLayout(loop, spacing);
#else
        _ = view;
        _ = loop;
        _ = spacing;
#endif
    }

#if IOS || MACCATALYST
    /// <summary>
    /// UIKit: MAUI's CarouselView pages its items in UIKit's private orthogonal section scroller, whose
    /// delegate isn't MAUI's (MAUI's <c>IsDragging</c> never turns true), so the port reads the scroller
    /// found above a cell, and watches its pan recognizer.
    /// </summary>
    private sealed class UIKitCarouselPort(ReactorCarouselView view) : ICarouselPort
    {
        private Action? _onInteraction;
        private UIKit.UIScrollView? _watched;
        private Foundation.NSObject? _watchToken;

        // The port's own scroll on its way: its target offset (or, through MAUI's ScrollTo, its item) and when it started.
        private long _pendingSince;
        private double? _pendingOffset;
        private int _pendingIndex = -1;

        public object? Owner => view.Handler?.PlatformView;

        public CarouselSample? Sample()
        {
            // Not ready until MAUI has made its initial positioning (it sets CurrentItem then): until
            // then MAUI ignores the platform's position and, about 100 ms after the first layout, scrolls
            // to its own Position, which would undo a projection made before it (§5.13).
            if (view.CurrentItem is null) return null;
            if (view.Handler?.PlatformView is not UIKit.UIView root || root.Window is null || root.Bounds.Width <= 0) return null;
            var center = root.ConvertPointToView(new CoreGraphics.CGPoint(root.Bounds.Width / 2, root.Bounds.Height / 2), null);
            UIKit.UIView? best = null;
            ItemBox? bestBox = null;
            var bestDistance = double.MaxValue;
            foreach (var cell in view.Host.Cells)
            {
                if (cell.BindingContext is not ItemBox box || cell.Handler?.PlatformView is not UIKit.UIView native || !IsShown(native, root)) continue;
                var middle = native.ConvertPointToView(new CoreGraphics.CGPoint(native.Bounds.Width / 2, native.Bounds.Height / 2), null);
                var distance = middle.X - center.X;
                if (Math.Abs(distance) < Math.Abs(bestDistance))
                {
                    bestDistance = distance;
                    best = native;
                    bestBox = box;
                }
            }
            if (best is null || bestBox is null) return null;
            var index = view.Host.Items.IndexOf(bestBox);
            if (index < 0) return null;
            var scroller = Scroller(best);
            Watch(scroller);
            var moving = scroller is not null && (scroller.Tracking || scroller.Dragging || scroller.Decelerating);
            var user = scroller is not null && (scroller.Tracking || scroller.Dragging);
            return new CarouselSample(index, Math.Abs(bestDistance) < 1, bestDistance, moving, user);
        }

        // In the window, not hidden, and horizontally inside the carousel: UIKit keeps reusable cells around.
        private static bool IsShown(UIKit.UIView native, UIKit.UIView root)
        {
            if (native.Window is null) return false;
            for (var v = native; v is not null && !ReferenceEquals(v, root); v = v.Superview)
                if (v.Hidden) return false;
            var frame = native.ConvertRectToView(native.Bounds, root);
            return frame.Right > 0 && frame.Left < root.Bounds.Width;
        }

        private static UIKit.UIScrollView? Scroller(UIKit.UIView cell)
        {
            for (var v = cell.Superview; v is not null; v = v.Superview)
                if (v is UIKit.UIScrollView scroll) return scroll;
            return null;
        }

        private void Watch(UIKit.UIScrollView? scroller)
        {
            if (scroller is null || ReferenceEquals(scroller, _watched) || _onInteraction is not { } notify) return;
            if (_watched is not null && _watchToken is not null) _watched.PanGestureRecognizer.RemoveTarget(_watchToken, null);
            _watched = scroller;
            _watchToken = scroller.PanGestureRecognizer.AddTarget(() => notify());
        }

        // Through the page scroller's offset, measured from the shown item: MAUI's ScrollTo does nothing on
        // iOS and Mac Catalyst when the layout has an ItemSpacing and no peek (measured, §5.13), and a
        // Position write is debounced. MAUI's ScrollTo remains the fallback.
        public bool JumpsInTheSameTurn => true;

        public void ScrollTo(int index, bool animate, CarouselOwnCall call)
        {
            _pendingOffset = null;
            _pendingIndex = -1;
            if (OffsetScroll(index, animate, call)) return;
            if (!call.TryIssue()) return;
            // Spec 908 WCP13: MAUI raises a ScrollToRequested for this: the call's own.
            call.ExpectRequest(index);
            view.ScrollTo(index, position: ScrollToPosition.Center, animate: animate);
            _pendingIndex = index;
            _pendingSince = global::System.Diagnostics.Stopwatch.GetTimestamp();
        }

        // UIKit animates setContentOffset toward the offset the port computed: pending until the scroller
        // is there, a finger takes it, or the bound (above UIKit's animation) passes.
        public bool ScrollPending
        {
            get
            {
                if (_pendingOffset is null && _pendingIndex < 0) return false;
                var done = global::System.Diagnostics.Stopwatch.GetElapsedTime(_pendingSince) > ScrollBridge.SettleBound
                    || _watched is { Tracking: true }
                    || (_pendingOffset is { } offset
                        ? _watched is null || Math.Abs(_watched.ContentOffset.X - offset) <= 0.5
                        : Sample() is { } sample && sample.Shown == _pendingIndex && sample.Aligned);
                if (!done) return true;
                _pendingOffset = null;
                _pendingIndex = -1;
                return false;
            }
        }

        private bool OffsetScroll(int index, bool animate, CarouselOwnCall call)
        {
            if (Sample() is not { } sample || _watched is not { } scroller || Collection() is not { } collection) return false;
            var count = (int)collection.NumberOfItemsInSection(0);
            if (count <= 0) return false;
            var spacing = (view.ItemsLayout as LinearItemsLayout)?.ItemSpacing ?? 0;
            var pitch = (scroller.ContentSize.Width + spacing) / count;
            if (pitch <= 0) return false;
            var target = scroller.ContentOffset.X + (index - sample.Shown) * pitch + sample.Offset;
            var min = -scroller.AdjustedContentInset.Left;
            var max = scroller.ContentSize.Width - scroller.Bounds.Width + scroller.AdjustedContentInset.Right;
            if (target < min - 0.5 || target > max + 0.5) return false;
            // Superseded: nothing more to issue (the offset path was the one to take).
            if (!call.TryIssue()) return true;
            scroller.SetContentOffset(new CoreGraphics.CGPoint(target, scroller.ContentOffset.Y), animate);
            if (animate)
            {
                _pendingOffset = target;
                _pendingSince = global::System.Diagnostics.Stopwatch.GetTimestamp();
            }
            return true;
        }

        public bool Barrier(Action completion) => UIKitCollections.Barrier(view, completion);

        private UIKit.UICollectionView? Collection() => UIKitCollections.Find(view);

        public void NextFrame(Action callback)
        {
            CoreAnimation.CADisplayLink? link = null;
            link = CoreAnimation.CADisplayLink.Create(() =>
            {
                link?.Invalidate();
                callback();
            });
            link.AddToRunLoop(Foundation.NSRunLoop.Main, Foundation.NSRunLoopMode.Common);
        }

        public void Watch(Action onInteraction) => _onInteraction = onInteraction;
    }
#endif

#if ANDROID
    /// <summary>Android: the <c>RecyclerView</c>'s scroll state and its children's positions.</summary>
    private sealed class AndroidCarouselPort(ReactorCarouselView view) : ICarouselPort
    {
        private AndroidX.RecyclerView.Widget.RecyclerView? _watched;
        private Action? _onInteraction;

        public object? Owner => view.Handler?.PlatformView;

        private AndroidX.RecyclerView.Widget.RecyclerView? Recycler() => view.Handler?.PlatformView as AndroidX.RecyclerView.Widget.RecyclerView;

        // The port's own scroll on its way: when it started (MAUI's Android ScrollTo is synchronous: a smooth
        // scroller started, or a jump's layout requested, before it returns).
        private long _pendingSince;
        private bool _pending;

        // MAUI's Android carousel sets its initial position synchronously when the handler connects
        // (SetUpNewElement), so unlike iOS there's no later positioning to wait for.
        public CarouselSample? Sample()
        {
            if (Recycler() is not { } rv || !rv.IsAttachedToWindow || rv.Width <= 0) return null;
            Watch(rv);
            var density = rv.Context?.Resources?.DisplayMetrics?.Density ?? 1;
            var at = new int[2];
            rv.GetLocationInWindow(at);
            var center = at[0] + rv.Width / 2f;
            ItemBox? bestBox = null;
            global::Android.Views.View? best = null;
            var bestDistance = double.MaxValue;
            foreach (var cell in view.Host.Cells)
            {
                if (cell.BindingContext is not ItemBox box || cell.Handler?.PlatformView is not global::Android.Views.View native) continue;
                if (!native.IsAttachedToWindow || !native.IsShown || native.Width <= 0) continue;
                native.GetLocationInWindow(at);
                if (at[0] + native.Width <= center - rv.Width / 2f || at[0] >= center + rv.Width / 2f) continue;
                var distance = (at[0] + native.Width / 2f - center) / density;
                if (Math.Abs(distance) < Math.Abs(bestDistance))
                {
                    bestDistance = distance;
                    bestBox = box;
                    best = native;
                }
            }
            if (bestBox is null || best is null) return null;
            var index = view.Host.Items.IndexOf(bestBox);
            if (index < 0) return null;
            var state = rv.ScrollState;
            var aligned = Math.Abs(bestDistance) < 1 || SnapAligned(rv, best);
            return new CarouselSample(index, aligned, bestDistance,
                state != AndroidX.RecyclerView.Widget.RecyclerView.ScrollStateIdle,
                state == AndroidX.RecyclerView.Widget.RecyclerView.ScrollStateDragging);
        }

        // MAUI's snap helper (a PagerSnapHelper) centers an item's decorated bounds. MAUI's carousel
        // decorates the first and last item with peek more on the outer side, so those can't be centered:
        // the list ends before. Aligned is where the platform rests: at its snap target, or as close to it
        // as the list scrolls (the item's own center is then a few points off, toward the middle).
        private static bool SnapAligned(AndroidX.RecyclerView.Widget.RecyclerView rv, global::Android.Views.View native)
        {
            if (rv.GetOnFlingListener() is not AndroidX.RecyclerView.Widget.SnapHelper snap || rv.GetLayoutManager() is not { } layout) return false;
            var child = native;
            while (child.Parent is global::Android.Views.View parent && !ReferenceEquals(parent, rv)) child = parent;
            if (!ReferenceEquals(child.Parent, rv)) return false;
            return snap.CalculateDistanceToFinalSnap(layout, child) is { Length: >= 1 } d
                && (Math.Abs(d[0]) <= 1 || !rv.CanScrollHorizontally(Math.Sign(d[0])));
        }

        private void Watch(AndroidX.RecyclerView.Widget.RecyclerView rv)
        {
            if (ReferenceEquals(rv, _watched) || _onInteraction is not { } notify) return;
            _watched = rv;
            rv.AddOnScrollListener(new Listener(notify));
        }

        public bool JumpsInTheSameTurn => true;

        public void ScrollTo(int index, bool animate, CarouselOwnCall call)
        {
            if (!call.TryIssue()) return;
            _pending = true;
            _pendingSince = global::System.Diagnostics.Stopwatch.GetTimestamp();
            // Spec 908 WCP13: MAUI raises a ScrollToRequested for this: the call's own.
            call.ExpectRequest(index);
            view.ScrollTo(index, position: ScrollToPosition.Center, animate: animate);
        }

        // The layout manager's smooth scroller runs, its remaining scroll settles (the scroller stops itself
        // once the target is laid out and hands the rest to the RecyclerView's flinger: measured), or the
        // jump's layout is pending; a finger, the end of all three, or the bound ends it.
        public bool ScrollPending
        {
            get
            {
                if (!_pending) return false;
                _pending = Recycler() is { } rv
                    && global::System.Diagnostics.Stopwatch.GetElapsedTime(_pendingSince) <= ScrollBridge.SettleBound
                    && rv.ScrollState != AndroidX.RecyclerView.Widget.RecyclerView.ScrollStateDragging
                    && (rv.GetLayoutManager()?.IsSmoothScrolling == true || rv.IsLayoutRequested || rv.IsComputingLayout
                        || rv.ScrollState == AndroidX.RecyclerView.Widget.RecyclerView.ScrollStateSettling);
                return _pending;
            }
        }

        // After MAUI's deferred handling of the change (its Dispatch, posted earlier), the layout, and
        // the RecyclerView's item animations: a ScrollTo during those lands one item off (§5.1).
        public bool Barrier(Action completion)
        {
            if (Recycler() is not { } rv) return false;
            void Step()
            {
                if (!ReferenceEquals(Recycler(), rv)) { completion(); return; }
                if (rv.IsLayoutRequested || rv.IsComputingLayout)
                {
                    rv.Post(Step);
                    return;
                }
                if (rv.GetItemAnimator() is { } animator && animator.InvokeIsRunning(new Finished(() => rv.Post(Step)))) return;
                completion();
            }
            view.Dispatcher.Dispatch(() => rv.Post(Step));
            return true;
        }

        public void NextFrame(Action callback) => global::Android.Views.Choreographer.Instance!.PostFrameCallback(new Frame(callback));

        public void Watch(Action onInteraction) => _onInteraction = onInteraction;

        private sealed class Listener(Action notify) : AndroidX.RecyclerView.Widget.RecyclerView.OnScrollListener
        {
            public override void OnScrollStateChanged(AndroidX.RecyclerView.Widget.RecyclerView recyclerView, int newState) => notify();

            public override void OnScrolled(AndroidX.RecyclerView.Widget.RecyclerView recyclerView, int dx, int dy) => notify();
        }

        private sealed class Finished(Action done) : Java.Lang.Object, AndroidX.RecyclerView.Widget.RecyclerView.ItemAnimator.IItemAnimatorFinishedListener
        {
            public void OnAnimationsFinished() => done();
        }

        private sealed class Frame(Action callback) : Java.Lang.Object, global::Android.Views.Choreographer.IFrameCallback
        {
            public void DoFrame(long frameTimeNanos) => callback();
        }
    }
#endif
}
