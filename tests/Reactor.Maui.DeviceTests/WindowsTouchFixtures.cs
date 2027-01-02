using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MColors = Microsoft.Maui.Graphics.Colors;
using Clock = global::System.Diagnostics.Stopwatch;

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// The Windows touch driver's own regression (PR #37 review M5): a pinch survives the UI thread stalling mid-gesture.
/// A contact the injector leaves without a frame for about half a second is lifted, and the pinch begins again; the
/// driver paces its frames from its own thread, so a stall of the thread that receives them changes nothing.
/// </summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> WindowsTouchFixtures() =>
    [
        .. Renderers.Select(r => new Fixture($"Pinch_UIThreadBlocked_Windows [{r.Name}]", c => PinchUIThreadBlocked(c, r.Create()))),
        .. Renderers.Select(r => new Fixture($"Pinch_CollectionsMidGesture_Windows [{r.Name}]", c => PinchCollectionsMidGesture(c, r.Create()))),
        new("Touch_InjectorWindowGuard_Windows", InjectorWindowGuard),
    ];

#if !WINDOWS
    private static Task PinchUIThreadBlocked(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();

    private static Task PinchCollectionsMidGesture(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();

    private static Task InjectorWindowGuard(FixtureContext c) => WinOnly();
#else
    /// <summary>
    /// The touch injector's window guard (PR #43 verification round 1): a held gesture goes on while its window (or one it
    /// owns) is in front and is cancelled, with an error reply, once another window of the app is. Positive control: the
    /// same held gesture with the main window in front is released normally.
    /// </summary>
    private static async Task InjectorWindowGuard(FixtureContext c)
    {
        if (!TouchInjector.Available(out var why)) throw new SkipException($"the touch injector's process isn't used here ({why}): the guard is the injector's");
        c.ShowNative(new Microsoft.Maui.Controls.VerticalStackLayout
        {
            Children = { new Microsoft.Maui.Controls.Label { Text = "guard", AutomationId = "guard-target", WidthRequest = 240, HeightRequest = 240, BackgroundColor = MColors.LightBlue } },
        });
        var view = await Loaded<IView>(c, "guard-target");
        await c.Settle(300);
        var element = view.Handler?.PlatformView as Microsoft.UI.Xaml.UIElement ?? throw new CheckFailedException("the view has no WinUI element");
        var main = WinInput.WindowOf(element);
        WinNative.POINT[][] Frames() => [.. Enumerable.Range(0, 8).Select(i => new[] { WinInput.ScreenPoint(element, new Microsoft.Maui.Graphics.Point(60 + i * 10, 120)) })];

        // Proceeds: the main window in front through a 400 ms hold.
        await WinNative.RequireFront(main, "touch input");
        var kept = TouchInjector.Start(Frames(), 16, keep: true, main);
        await kept.Moved();
        await Task.Delay(400);
        kept.Up();
        var (_, releasedAt) = await kept.Released();
        Check(releasedAt != 0, "with the main window in front, the held gesture is released normally (positive control)");

        // Cancels: a second window of the app brought in front during the hold.
        Microsoft.Maui.Controls.Window? second = null;
        try
        {
            second = new Microsoft.Maui.Controls.Window(new Microsoft.Maui.Controls.ContentPage { Content = new Microsoft.Maui.Controls.Label { Text = "second" } }) { Title = "guard 2" };
            Microsoft.Maui.Controls.Application.Current!.OpenWindow(second);
            await c.WaitFor(() => second.Handler?.PlatformView is Microsoft.UI.Xaml.Window, "the second window", 10_000);
            var other = WinRT.Interop.WindowNative.GetWindowHandle((Microsoft.UI.Xaml.Window)second.Handler!.PlatformView!);
            await WinNative.RequireFront(main, "touch input");
            var held = TouchInjector.Start(Frames(), 16, keep: true, main);
            await held.Moved();
            WinNative.SetForegroundWindow(other);
            await c.WaitFor(() => WinNative.GetForegroundWindow() == other, "the second window in front", 5000);
            string? error = null;
            try
            {
                await held.Released();
            }
            catch (CheckFailedException e)
            {
                error = e.Message;
            }
            Note($"second window in front during the hold: {error ?? "released"}");
            Check(error is not null && error.Contains("another window of the app is in front", StringComparison.Ordinal),
                $"another window of the app in front cancels the held gesture: {error ?? "it was never cancelled"}");
        }
        finally
        {
            if (second is not null) Microsoft.Maui.Controls.Application.Current!.CloseWindow(second);
            await c.Settle(500);
        }
    }

    /// <summary>
    /// The touch injector's process (the flake ledger, round 3): one full collection of 400 ms or more once the pinch is
    /// under way pauses every managed thread in this app, as the collections that landed in the Windows suite's gestures
    /// did (7 of its last 13 failures, the driver's own gap check; 300-900 ms each there). A ballast of small objects
    /// makes a collection that long here. The frames come from another process, so the pinch is one (began once, ended
    /// once) and the driver's largest gap stays under its 300 ms premise. Positive control: that collection's pause, 400 ms
    /// or more, begun between the press and the release. With REACTOR_TOUCH_INJECTOR=inprocess (the mutant) the injecting
    /// thread is paused too, and the driver fails its premise. A machine whose collections the ballast can't make that
    /// long (at most 40 M objects) skips it as inconclusive (PR #43 review, M11): the control can't be set up there.
    /// </summary>
    private static async Task PinchCollectionsMidGesture(FixtureContext c, ElementHandlerRegistry registry)
    {
        var updates = new List<PinchGesture>();
        c.Show(VStack(Label("pinch").AutomationId("collected-pinch").Width(240).Height(240).BackgroundColor(MColors.LightBlue).Center()
            .OnPinch(updates.Add, onEnded: updates.Add, onBegan: updates.Add)), registry);
        var view = await Loaded<IView>(c, "collected-pinch");
        await c.Settle(500);
        var native = view.Handler?.PlatformView as Microsoft.UI.Xaml.UIElement ?? throw new CheckFailedException("the view has no WinUI element");
        var root = native.XamlRoot?.Content ?? throw new CheckFailedException("the view's XAML root has no content");
        var center = DesktopPlatform.Frame(view).Center;
        // A ballast that makes one full collection last 400 ms or more (more small objects until it does, at most 40 M).
        // Calibrated to 600 ms: the collection inside the gesture compacts a heap the calibration just compacted and
        // takes 70-87% as long. Once PR #45 let the suite's leaked carousels go (a 20 MB heap, not 52 MB), calibrating to
        // 450 ms (450-525 measured) left it at 349-398 ms, under the control's 400, in 20 of 22 executions
        // (integration-4's Windows runs).
        var ballast = new List<object[]>();
        var collectMs = 0.0;
        while (collectMs < 600 && ballast.Count < 20)
        {
            var chunk = new object[2_000_000];
            for (var i = 0; i < chunk.Length; i++) chunk[i] = new object();
            ballast.Add(chunk);
            var timed = Clock.StartNew();
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            collectMs = timed.Elapsed.TotalMilliseconds;
        }
        if (collectMs < 400)
        {
            var made = ballast.Count;
            ballast.Clear();
            GC.Collect();
            throw new SkipException($"inconclusive: a ballast of {made * 2} M objects made a full collection of only {collectMs:0} ms (the control needs 400 ms or more)");
        }
        var pause = 0.0;
        var collectedAt = 0L;
        var gesture = WinTouch.Gestures;
        using var observing = new CancellationTokenSource();
        var token = observing.Token;
        var collecting = Task.Run(async () =>
        {
            while (WinTouch.Gestures == gesture || WinTouch.FramesInjected < 8)
            {
                if (token.IsCancellationRequested) return;
                await Task.Delay(1);
            }
            var before = GC.GetTotalPauseDuration();
            collectedAt = Clock.GetTimestamp();
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            pause = (GC.GetTotalPauseDuration() - before).TotalMilliseconds;
        });
        string? driver = null;
        try
        {
            await WinPinch.Run(root, center, 80, 160, 30, 16);
        }
        catch (CheckFailedException e) when (e.Message.StartsWith("the touch driver's premise", StringComparison.Ordinal))
        {
            driver = e.Message;
        }
        finally
        {
            observing.Cancel();
            await collecting;
        }
        var chunks = ballast.Count;
        GC.KeepAlive(ballast);
        // Freed here, not in the next fixture's time.
        ballast.Clear();
        GC.Collect();
        await c.WaitFor(() => updates.Any(u => u.Phase == GesturePhase.Ended), "the pinch to end", 4000);
        await c.Settle(300);
        var phases = string.Join("", updates.Select(u => u.Phase.ToString()[0]));
        Note($"a ballast of {chunks * 2} M objects, a collection {collectMs:0} ms before the gesture; one {pause:0} ms inside it; frames at most {WinTouch.LastMaxGapMs:0} ms apart, injected {WinTouch.LastInjector}; phases {phases}");
        if (pause < 400) throw new SkipException($"inconclusive: the collection inside the gesture paused the app only {pause:0} ms (the control needs 400 ms or more)");
        var (pressedAt, releasedAt) = WinTouch.LastFrames;
        Check(collectedAt > pressedAt && collectedAt < releasedAt,
            $"the collection began between the press and the release (positive control): {Clock.GetElapsedTime(pressedAt, collectedAt).TotalMilliseconds:0} ms after the press, the release {Clock.GetElapsedTime(pressedAt, releasedAt).TotalMilliseconds:0} ms after it");
        Check(driver is null, driver ?? "");
        Check(updates.Count(u => u.Phase == GesturePhase.Began) == 1 && updates.Count(u => u.Phase == GesturePhase.Ended) == 1,
            $"one pinch, began once and ended once: phases {phases}");
    }

    private static async Task PinchUIThreadBlocked(FixtureContext c, ElementHandlerRegistry registry)
    {
        var updates = new List<PinchGesture>();
        c.Show(VStack(Label("pinch").AutomationId("blocked-pinch").Width(240).Height(240).BackgroundColor(MColors.LightBlue).Center()
            .OnPinch(updates.Add, onEnded: updates.Add, onBegan: updates.Add)), registry);
        var view = await Loaded<IView>(c, "blocked-pinch");
        await c.Settle(500);
        var native = view.Handler?.PlatformView as Microsoft.UI.Xaml.UIElement ?? throw new CheckFailedException("the view has no WinUI element");
        var root = native.XamlRoot?.Content ?? throw new CheckFailedException("the view's XAML root has no content");
        var center = DesktopPlatform.Frame(view).Center;
        // The UI thread blocked for 600 ms once the driver injected 8 of the gesture's 31 frames (it takes about half a
        // second): the contacts are down and most of the gesture is still to come.
        long requested = 0, blockStart = 0, blockEnd = 0;
        var gesture = WinTouch.Gestures;
        // The observer ends with this fixture, whatever happens to the gesture: one that failed or never started must not
        // block the UI thread under a later fixture's gesture (PR #37 verification P2).
        using var observing = new CancellationTokenSource();
        var token = observing.Token;
        var injecting = Task.Run(async () =>
        {
            while (WinTouch.Gestures == gesture || WinTouch.FramesInjected < 8)
            {
                if (token.IsCancellationRequested) return;
                await Task.Delay(1);
            }
            requested = Clock.GetTimestamp();
            Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
            {
                blockStart = Clock.GetTimestamp();
                Thread.Sleep(600);
                blockEnd = Clock.GetTimestamp();
            });
        });
        try
        {
            await WinPinch.Run(root, center, 80, 160, 30, 16);
        }
        finally
        {
            observing.Cancel();
            await injecting;
            // A block already requested runs on this thread before the fixture ends.
            if (Interlocked.Read(ref requested) != 0)
                while (Interlocked.Read(ref blockEnd) == 0) await Task.Delay(10);
        }
        await c.WaitFor(() => updates.Any(u => u.Phase == GesturePhase.Ended), "the pinch to end", 4000);
        await c.Settle(300);
        var (first, last) = WinTouch.LastFrames;
        var phases = string.Join("", updates.Select(u => u.Phase.ToString()[0]));
        var changed = updates.Where(u => u.Phase == GesturePhase.Changed).ToList();
        var unavailableMs = Clock.GetElapsedTime(requested, blockEnd).TotalMilliseconds;
        var requestedAtMs = Clock.GetElapsedTime(first, requested).TotalMilliseconds;
        var gestureMs = Clock.GetElapsedTime(first, last).TotalMilliseconds;
        Note($"the UI thread unavailable {unavailableMs:0} ms from {requestedAtMs:0} ms into the gesture ({gestureMs:0} ms long; the block ran "
            + $"{Clock.GetElapsedTime(blockStart, blockEnd).TotalMilliseconds:0} ms); frames at most {WinTouch.LastMaxGapMs:0} ms apart, no-GC region "
            + $"{WinTouch.LastNoGCRegion}; phases {phases}; last Scale {(changed.Count > 0 ? changed[^1].Scale : double.NaN):0.###}");
        // Positive control: from a moment the contacts were down, the UI thread received nothing for 500 ms or more.
        Check(requested > first && requested < last && unavailableMs >= 500, $"the UI thread was unavailable {unavailableMs:0} ms, from {requestedAtMs:0} ms into the gesture");
        // The oracle is the gesture's continuity: one pinch, not two. Its value when the stall covers the release isn't this
        // fixture's (once on Windows CI the queued moves arrived as one change, at 1.5, before the end).
        Check(updates.Count(u => u.Phase == GesturePhase.Began) == 1 && changed.Count > 0 && updates[^1].Phase == GesturePhase.Ended
            && updates.Count(u => u.Phase == GesturePhase.Ended) == 1, $"one pinch, began once and ended once: phases {phases}");
    }
#endif
}
