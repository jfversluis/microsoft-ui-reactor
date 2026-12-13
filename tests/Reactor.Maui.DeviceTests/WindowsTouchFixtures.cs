using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MColors = Microsoft.Maui.Graphics.Colors;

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
        // The UI thread blocked for 600 ms, 250 ms into the gesture (its 30 frames take about half a second).
        long blockStart = 0, blockEnd = 0;
        _ = Task.Run(async () =>
        {
            await Task.Delay(250);
            Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
            {
                blockStart = global::System.Diagnostics.Stopwatch.GetTimestamp();
                Thread.Sleep(600);
                blockEnd = global::System.Diagnostics.Stopwatch.GetTimestamp();
            });
        });
        await WinPinch.Run(root, center, 80, 160, 30, 16);
        await c.WaitFor(() => updates.Any(u => u.Phase == GesturePhase.Ended), "the pinch to end", 4000);
        await c.Settle(300);
        var (first, last) = WinTouch.LastFrames;
        var phases = string.Join("", updates.Select(u => u.Phase.ToString()[0]));
        var changed = updates.Where(u => u.Phase == GesturePhase.Changed).ToList();
        var blockedMs = global::System.Diagnostics.Stopwatch.GetElapsedTime(blockStart, blockEnd).TotalMilliseconds;
        Note($"UI thread blocked {blockedMs:0} ms, from {global::System.Diagnostics.Stopwatch.GetElapsedTime(first, blockStart).TotalMilliseconds:0} ms into the gesture " +
            $"({global::System.Diagnostics.Stopwatch.GetElapsedTime(first, last).TotalMilliseconds:0} ms long); frames at most {WinTouch.LastMaxGapMs:0} ms apart, " +
            $"no-GC region {WinTouch.LastNoGCRegion}; phases {phases}; last Scale {(changed.Count > 0 ? changed[^1].Scale : double.NaN):0.###}");
        // Positive control: the block landed inside the gesture, while its contacts were down.
        Check(blockStart > first && blockStart < last && blockedMs >= 500, $"the UI thread's block ({blockedMs:0} ms) landed inside the gesture");
        Check(updates.Count(u => u.Phase == GesturePhase.Began) == 1 && updates[^1].Phase == GesturePhase.Ended
            && updates.Count(u => u.Phase == GesturePhase.Ended) == 1, $"one pinch, began once and ended once: phases {phases}");
        Check(changed.Count > 0 && Math.Abs(changed[^1].Scale / 2 - 1) <= 0.08, $"the cumulative Scale {(changed.Count > 0 ? changed[^1].Scale : double.NaN):0.###} is within 8% of the pinch's factor 2");
    }
#endif
}
