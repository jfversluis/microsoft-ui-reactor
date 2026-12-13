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
        Renderers.Select(r => new Fixture($"Pinch_UIThreadBlocked_Windows [{r.Name}]", c => PinchUIThreadBlocked(c, r.Create())));

#if !WINDOWS
    private static Task PinchUIThreadBlocked(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
#else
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
