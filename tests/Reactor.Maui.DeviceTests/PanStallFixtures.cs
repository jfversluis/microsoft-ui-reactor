using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Input;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// The pan's velocity through a UI-thread stall (the flake ledger's Interaction_Pan_Values round 3: a collection between the
// press and the first update): input sent from a background thread at a steady speed, the UI thread blocked right after the
// press is handled, the first move sent during the block. Every update's velocity must be timed by the input's own
// timestamps, not by when the update was handled: the first is the timestamps' speed over its step, the steady stretch the
// finger's speed within 25%.
public static partial class Fixtures
{
#if !WINDOWS
    private static Task IxPanStall(FixtureContext c, string registry) => WinOnly();
#else
    private static async Task IxPanStall(FixtureContext c, string registry)
    {
        const int Steps = 8;
        const double StepDip = 18;
        const int StepMs = 60;
        const int StallMs = 450;
        const double Speed = StepDip / StepMs; // 0.3 DIP/ms
        var clockStart = System.Diagnostics.Stopwatch.GetTimestamp();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var changed = new List<(PanGesture G, long Ms)>();
        void Add(PanGesture g)
        {
            if (g.Phase == GesturePhase.Changed) lock (changed) changed.Add((g, clock.ElapsedMilliseconds));
        }
        c.Show(VStack(Label("pan").AutomationId("panstall").Width(360).Height(160).BackgroundColor(MColors.LightBlue)
            .OnPan(Add, minimumDistance: 0)).Padding(20, 60), IxRegistry(registry));
        var target = await Loaded<IView>(c, "panstall");
        await c.Settle(500);
        var native = (Microsoft.UI.Xaml.UIElement)target.Handler!.PlatformView!;
        // The press lands on MAUI's wrapper (the label's background is the container's), not the text block.
        var hit = (Microsoft.UI.Xaml.UIElement)((target.Handler as IViewHandler)?.ContainerView ?? native);
        await WinNative.RequireFront(WinInput.WindowOf(native), "pointer input");
        var points = Enumerable.Range(0, Steps + 1).Select(i => WinInput.ScreenPoint(native, new Point(30 + i * StepDip, 80))).ToArray();

        // The block: queued right after the press's own dispatch, so the press is handled (its time recorded) before it.
        var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        var stallBegan = new ManualResetEventSlim();
        var stallOver = new ManualResetEventSlim();
        long stallStart = -1, stallEnd = -1;
        var stalled = false;
        var onPress = new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) =>
        {
            if (stalled) return;
            stalled = true;
            queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.High, () =>
            {
                stallStart = clock.ElapsedMilliseconds;
                TouchInjector.Signal(0);
                stallBegan.Set();
                Thread.Sleep(StallMs);
                stallEnd = clock.ElapsedMilliseconds;
                TouchInjector.Signal(1);
                stallOver.Set();
            });
        });
        hit.AddHandler(Microsoft.UI.Xaml.UIElement.PointerPressedEvent, onPress, true);
        // What the tracker is fed: each event's input timestamp and position, and when it was handled.
        var raw = new List<(bool Pressed, double X, double Stamp, long Handled)>();
        var onRaw = new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) =>
        {
            var p = e.GetCurrentPoint(null);
            raw.Add((p.Properties.IsLeftButtonPressed, p.Position.X, p.Timestamp / 1000.0, clock.ElapsedMilliseconds));
        });
        hit.AddHandler(Microsoft.UI.Xaml.UIElement.PointerPressedEvent, onRaw, true);
        hit.AddHandler(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, onRaw, true);
        var sends = new List<(int Step, long Ms)>();
        // The mouse from the injector's process when it runs (the flake ledger, round 4: a 271 ms collection paused the
        // in-process driver's thread in the steady stretch, and one update's velocity read 0.199 for 0.3); in process
        // otherwise (REACTOR_TOUCH_INJECTOR=inprocess, the mutant).
        var viaInjector = TouchInjector.Available(out var inProcessWhy);
        var driverLateMs = 0.0;
        try
        {
            if (viaInjector)
            {
                TouchInjector.ClearSignals();
                var ops = new List<string> { $"m {points[0].X} {points[0].Y}", "w 40", "d", $"w {StepMs}", "f 0 5", $"m {points[1].X} {points[1].Y}", "f 1 0" };
                for (var i = 2; i <= Steps; i++)
                {
                    ops.Add($"w {StepMs}");
                    ops.Add($"m {points[i].X} {points[i].Y}");
                }
                ops.Add("w 40");
                ops.Add("u");
                var (late, times) = await TouchInjector.Mouse(string.Join(";", ops),
                    WinInput.WindowOf(native), TimeSpan.FromSeconds(15));
                driverLateMs = late;
                // The inputs: move 0, the press, then moves 1 to Steps, then the release.
                long Ms(long qpc) => (long)System.Diagnostics.Stopwatch.GetElapsedTime(clockStart, qpc).TotalMilliseconds;
                sends.Add((0, Ms(times[1])));
                for (var i = 1; i <= Steps; i++) sends.Add((i, Ms(times[i + 1])));
            }
            else await Task.Run(() =>
            {
                void Until(long ms)
                {
                    while (clock.ElapsedMilliseconds < ms) Thread.SpinWait(200);
                }
                WinNative.Send(WinNative.MoveTo(points[0].X, points[0].Y));
                Thread.Sleep(40);
                var down = clock.ElapsedMilliseconds;
                WinNative.Send(WinNative.Mouse(WinNative.MOUSEEVENTF_LEFTDOWN));
                sends.Add((0, down));
                // Move 1 during the block: a step after the press, and only once the block has begun (PR #45's review, L3).
                stallBegan.Wait(2000);
                Until(Math.Max(down + StepMs, Volatile.Read(ref stallStart) + 5));
                WinNative.Send(WinNative.MoveTo(points[1].X, points[1].Y));
                sends.Add((1, clock.ElapsedMilliseconds));
                // The finger rests until the block ends (so the first update's translation is move 1's alone), then goes on at
                // the same speed.
                stallOver.Wait(2000);
                var resume = clock.ElapsedMilliseconds;
                for (var i = 2; i <= Steps; i++)
                {
                    Until(resume + (i - 1) * StepMs);
                    WinNative.Send(WinNative.MoveTo(points[i].X, points[i].Y));
                    sends.Add((i, clock.ElapsedMilliseconds));
                }
                Until(clock.ElapsedMilliseconds + 40);
                WinNative.Send(WinNative.Mouse(WinNative.MOUSEEVENTF_LEFTUP));
            });
            await c.Settle(600);
        }
        finally
        {
            hit.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerPressedEvent, onPress);
            hit.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerPressedEvent, onRaw);
            hit.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerMovedEvent, onRaw);
        }
        List<(PanGesture G, long Ms)> updates;
        lock (changed) updates = [.. changed];
        var move1 = sends.FirstOrDefault(s => s.Step == 1).Ms;
        Note($"sends [{string.Join(" ", sends.Select(s => $"{s.Step}@{s.Ms}"))}]; stall {stallStart}–{stallEnd} ms; Changed [{string.Join(" ", updates.Select(u => $"{u.G.Translation.X:0.#}:{u.G.Velocity.X:0.###}@{u.Ms}"))}]; speed {Speed:0.###} DIP/ms; events (x@timestamp, h handled) [{string.Join(" ", raw.Take(14).Select(r => $"{(r.Pressed ? "" : "~")}{r.X:0.#}@{r.Stamp:0.#}h{r.Handled}"))}]");
        Note($"mouse driver: {(viaInjector ? $"the injector's process, inputs at most {driverLateMs:0.0} ms after their times" : $"in process ({inProcessWhy})")}");
        // The driver's own premise, as the touch drivers' gap check: its inputs at their times. A step 5 ms short of its 60
        // already moves its speed 9% (10 ms late read 26% over the finger's: the steady check's whole band).
        if (driverLateMs >= 5) throw new CheckFailedException($"the mouse driver's premise: an input went {driverLateMs:0.0} ms after its time (at most 5; the injector's process)");
        Check(stallStart >= 0 && move1 > stallStart && move1 < stallEnd, $"move 1 was sent during the UI thread's block (positive control: {move1} in {stallStart}–{stallEnd})");
        Check(updates.Count >= 3, $"the pan reported its updates ({updates.Count})");
        bool Near(double v) => v >= Speed * 0.75 && v <= Speed * 1.25;
        // The first update is move 1's: its velocity is the one the input's own timestamps give over the first step (press to
        // move 1), whatever the handling's delay. Not the injected speed within 25%: the press's timestamp runs about a frame
        // late of the moves' (W48c: 30–43 ms read for a 60 ms step, the moves' own steps exact), which no handler can correct;
        // the handling clock's estimate this replaces read a tenth of it (0.03 for 0.3).
        var press = raw.FindIndex(r => r.Pressed);
        var step = press < 0 ? -1 : raw.FindIndex(press + 1, r => r.Pressed && r.X > raw[press].X);
        var stamped = step < 0 ? double.NaN : (raw[step].X - raw[press].X) / (raw[step].Stamp - raw[press].Stamp);
        Check(stamped >= Speed * 0.5 && stamped <= Speed * 3, $"the input's timestamps give the first step a speed near the finger's (positive control: {stamped:0.###} for {Speed:0.###})");
        var first = updates[0];
        Check(Math.Abs(first.G.Velocity.X - stamped) <= stamped * 0.1, $"the first update's velocity is the input's timestamped speed within 10% ({first.G.Velocity.X:0.###} for {stamped:0.###}; the finger's {Speed:0.###}, translation {first.G.Translation.X:0.#})");
        // The steady stretch after the finger resumed: updates from move 3 on (move 2's velocity spans the finger's rest),
        // chosen by translation, not by when they were handled (PR #45's review, L4).
        var steady = updates.Where(u => u.G.Translation.X >= first.G.Translation.X + 2 * StepDip - 1).ToList();
        Check(steady.Count >= 3, $"updates of the steady stretch ({steady.Count})");
        var off = steady.Where(u => !Near(u.G.Velocity.X)).Select(u => $"{u.G.Velocity.X:0.###}").ToList();
        Check(off.Count == 0, $"every steady update's velocity is the finger's speed within 25% (off: [{string.Join(", ", off)}])");
    }
#endif
}
