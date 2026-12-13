using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
using MColors = Microsoft.Maui.Graphics.Colors;
using MElement = Microsoft.Maui.Controls.Element;

namespace Reactor.Maui.DeviceTests;

// Spec 906 §3.6 (4e-1), device: pointer, pinch, pan, drag and drop, owners and the lease through Reactor's modifiers, on
// both registries. Oracles come from the drivers' input (points, paths, factors) and the platform's frames, never from
// the equations the renderer uses. Manual evidence (a Mac's real pointer, an iPad's hover) is printed PENDING-MANUAL and
// never counts as a pass. Filter: REACTOR_DEVICE_TEST_FILTER=Interaction_.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> DesktopFixtures() =>
    [
        .. new[] { "controls", "direct" }.SelectMany(r => new Fixture[]
        {
            new($"Interaction_Pointer_Events [{r}]", c => IxPointer(c, r), 150),
            new($"Interaction_Pinch_Values [{r}]", c => IxPinch(c, r), 200),
            new($"Interaction_Pan_Values [{r}]", c => IxPan(c, r), 240),
            new($"Interaction_DragDrop_Reactor [{r}]", c => IxDrag(c, r), 240),
            new($"Interaction_Gestures_Census [{r}]", c => IxCensus(c, r), 90),
        }),
        new("Interaction_Pinch_Dynamic", IxPinchDynamic, 240),
        new("Interaction_DragDrop_Negotiation", IxNegotiation, 300),
        new("Interaction_DragDrop_Lease", IxLease, 600),
        new("Interaction_Recycle", IxRecycle, 300),
        new("Interaction_Matrix", IxMatrix, 300),
        new("Interaction_DropTarget_Roots", IxDropTargetRoots, 120),
        .. Desktop2Fixtures(),
    ];

    private static ElementHandlerRegistry IxRegistry(string r) => r == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();

    private static void PendingManual(string what) => Console.WriteLine($"# PENDING-MANUAL {what}");

    private static string IxP(Point p) => $"{p.X:0.#},{p.Y:0.#}";

#if WINDOWS
    /// <summary>
    /// Verification T5: the updates below the unit band, each matched one-to-one to a stall of the pan's own pointer (a
    /// step between two of its moving samples, from its press to its release, longer than <paramref name="stallMs"/>,
    /// moving right): the update arrived at the stall's late step (the trace held the move before it or the late move
    /// itself) and its X velocity is the stall's own speed within ±25 % (the speed is above 0, so 0 never matches).
    /// </summary>
    private static (bool Ok, int Matched, string Note) IxMatchStalls(PointerTrace trace, List<(Point V, int Moves)> below, double stallMs)
    {
        var stalls = trace.Stalls(stallMs);
        var used = new bool[stalls.Count];
        var matched = 0;
        var notes = new List<string>();
        foreach (var (v, moves) in below)
        {
            var hit = -1;
            for (var j = 0; j < stalls.Count && hit < 0; j++)
            {
                var st = stalls[j];
                if (!used[j] && st.SpeedX > 0 && (moves == st.Move || moves == st.Move - 1) && Math.Abs(v.X - st.SpeedX) <= 0.25 * st.SpeedX) hit = j;
            }
            notes.Add(FormattableString.Invariant($"{v.X:0.###} at move {moves} → {(hit < 0 ? "no stall" : $"stall {stalls[hit].Move} ({stalls[hit].ToMs - stalls[hit].FromMs:0} ms, {stalls[hit].SpeedX:0.###})")}"));
            if (hit < 0) return (false, matched, string.Join("; ", notes));
            used[hit] = true;
            matched++;
        }
        return (true, matched, FormattableString.Invariant($"stalls [{string.Join(" ", stalls.Select(st => $"move {st.Move} {st.ToMs - st.FromMs:0} ms {st.SpeedX:0.###}"))}]; below the band [{string.Join("; ", notes)}]"));
    }
#endif

    private static Point? IxAt(PointerEventArgs e, object sender) => e.GetPosition(sender as MElement);

    /// <summary>A window point mapped into the view's own (unscaled) coordinates through its presented frame.</summary>
    private static Point IxLocal(IView view, Point window)
    {
        var f = DesktopPlatform.Frame(view);
        return new Point((window.X - f.X) * view.Width / f.Width, (window.Y - f.Y) * view.Height / f.Height);
    }

    /// <summary>The window point of a view-local point, through the view's presented frame now.</summary>
    private static Point IxWindow(IView view, Point local)
    {
        var f = DesktopPlatform.Frame(view);
        return new Point(f.X + local.X * f.Width / view.Width, f.Y + local.Y * f.Height / view.Height);
    }

    private static void IxNear(Point expected, Point? actual, string what, double tolerance = 2)
    {
        Check(actual is { } a && Math.Abs(a.X - expected.X) <= tolerance && Math.Abs(a.Y - expected.Y) <= tolerance,
            $"{what}: expected {IxP(expected)} ± {tolerance}, got {(actual is { } p ? IxP(p) : "null")}");
    }

    private static async Task IxUntil(Func<bool> done, int timeoutMs)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!done() && clock.ElapsedMilliseconds < timeoutMs) await Task.Delay(50);
    }

    // ── Pointer_Events (§3.3.1) ────────────────────────────────────────────

    private sealed record IxPointerEvent(string Generation, string Kind, ButtonsMask Button, Point? At);

    private static async Task IxPointer(FixtureContext c, string registry)
    {
        var log = new List<string>();
        var events = new List<IxPointerEvent>();
        Element Tree(string gen) => VStack(
            Label("pointer").AutomationId("ixp").Width(240).Height(120).BackgroundColor(MColors.LightBlue)
                .OnPointerPressed((s, e) => events.Add(new(gen, "Pressed", e.Button, IxAt(e, s))))
                .OnPointerMoved((s, e) => events.Add(new(gen, "Moved", e.Button, IxAt(e, s))))
                .OnPointerReleased((s, e) => events.Add(new(gen, "Released", e.Button, IxAt(e, s))))
                .OnPointerEntered((s, e) => events.Add(new(gen, "Entered", e.Button, IxAt(e, s))))
                .OnPointerExited((s, e) => events.Add(new(gen, "Exited", e.Button, IxAt(e, s)))),
            Label("below").Height(200)).Padding(30);
        string Take()
        {
            var s = string.Join(", ", events.Select(e => $"{e.Generation}:{e.Kind}:{e.Button}@{(e.At is { } p ? IxP(p) : "-")}"));
            return $"[{s}]";
        }
        try
        {
            c.Show(Tree("first"), IxRegistry(registry));
            var view = await Loaded<IView>(c, "ixp");
            // Device mutant: callbacks read from the first element. Every later event must come from the second.
            c.Render(Tree("second"));
            await c.Drain();
            await c.Settle(400);
            var frame = DesktopPlatform.Frame(view);
            log.Add($"view {view.GetType().Name} frame {frame}; {DesktopPlatform.Attached(view)}");
            var inside = new Point(frame.X + 60, frame.Y + 40);
            var expected = IxLocal(view, inside);

            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
            {
                events.Clear();
                DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightDown, inside);
                await Task.Delay(80);
                DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightUp, inside);
                await IxUntil(() => events.Any(e => e.Kind == "Released"), 3000);
                await c.Settle(400);
                log.Add($"mac secondary click at {IxP(expected)} → {Take()}");
                var pressed = events.FirstOrDefault(e => e.Kind == "Pressed");
                Check(pressed is { Generation: "second", Button: ButtonsMask.Secondary }, "the secondary click reaches the current element's OnPointerPressed");
                IxNear(expected, pressed!.At, "the secondary press's view-local position");
                Check(events.All(e => e.Generation == "second"), "no event reaches the first element");
                PendingManual("Interaction_Pointer_Events: Mac hover (Entered, Moved, Exited) and a primary click with a real pointer");
                return;
            }
#if WINDOWS
            // Spec 908 WI3: the mouse by SendInput into the app's own window (W2, W32).
            if (OperatingSystem.IsWindows())
            {
                events.Clear();
                var clicked = await WinIx.Click(view, inside);
                await IxUntil(() => events.Any(e => e.Kind == "Released"), 3000);
                await c.Settle(300);
                log.Add($"{clicked} at {IxP(expected)} → {Take()}");
                var winPress = events.FirstOrDefault(e => e.Kind == "Pressed");
                var winRelease = events.FirstOrDefault(e => e.Kind == "Released");
                Check(winPress is { Generation: "second", Button: ButtonsMask.Primary }, "a real click raises the current element's OnPointerPressed (primary)");
                IxNear(expected, winPress!.At, "the press's view-local position");
                IxNear(expected, winRelease?.At, "the release's view-local position");
                Check(events.All(e => e.Generation == "second"), "no event reaches the first element");

                await WinIx.Hover(view, [new Point(frame.X - 30, frame.Bottom + 80)]);
                await c.Settle(200);
                events.Clear();
                var winPath = Enumerable.Range(0, 12).Select(i => new Point(frame.X - 30 + i * 30, frame.Center.Y)).ToList();
                var hovered = await WinIx.Hover(view, winPath);
                await c.Settle(500);
                log.Add($"hover across: {hovered} → {Take()}");
                var winEntered = events.FirstOrDefault(e => e.Kind == "Entered");
                Check(winEntered is not null, "a hovering pointer raises OnPointerEntered");
                IxNear(IxLocal(view, winPath.First(p => frame.Contains(p))), winEntered!.At, "Entered at the first point inside", 3);
                Check(events.Any(e => e.Kind == "Moved") && events.Last().Kind == "Exited", "hover moves, then OnPointerExited");

                events.Clear();
                var rightClicked = await WinIx.Click(view, inside, right: true);
                await IxUntil(() => events.Any(e => e.Kind == "Pressed"), 3000);
                await c.Settle(400);
                log.Add($"{rightClicked} → {Take()}");
                var winSecondary = events.FirstOrDefault(e => e.Kind == "Pressed");
                Check(winSecondary is { Button: ButtonsMask.Secondary }, "a secondary click reaches OnPointerPressed with the secondary button");
                IxNear(expected, winSecondary!.At, "the secondary press's position");
                return;
            }
#endif
            if (!DesktopPlatform.HostInput) throw new SkipException(DesktopPlatform.NoHostInput);

            if (DesktopPlatform.HostIos)
            {
                // The simulator's first host touch after launch can land before the app takes touches: one warm-up.
                DesktopPlatform.HostTap(view, new Point(frame.X + 5, frame.Bottom + 100));
                await c.Settle(1500);
            }
            events.Clear();
            Check(DesktopPlatform.HostTap(view, inside), "the host tap was requested");
            await IxUntil(() => events.Any(e => e.Kind == "Released"), 8000);
            var retried = false;
            if (events.Count == 0 && DesktopPlatform.HostIos)
            {
                // The first fixture can start while the window's page transition is still running: one retry, logged.
                log.Add("the first host tap reached nothing (the window still settling): retried");
                retried = true;
                await c.Settle(1500);
                DesktopPlatform.HostTap(view, inside);
                await IxUntil(() => events.Any(e => e.Kind == "Released"), 8000);
            }
            await c.Settle(300);
            log.Add($"real tap at {IxP(expected)} → {Take()}");
            var press = events.FirstOrDefault(e => e.Kind == "Pressed");
            var release = events.FirstOrDefault(e => e.Kind == "Released");
            Check(press is { Generation: "second", Button: ButtonsMask.Primary }, "a real tap raises the current element's OnPointerPressed (primary)");
            IxNear(expected, press!.At, "the press's view-local position");
            IxNear(expected, release?.At, "the release's view-local position");
            Check(events.All(e => e.Generation == "second"), "no event reaches the first element");
            if (retried)
            {
                // The unanswered first tap can still land late: let it, and start the next case without it.
                await c.Settle(2500);
                if (events.Count(e => e.Kind == "Pressed") > 1) log.Add($"a late first tap landed after the retry: {Take()}");
                events.Clear();
            }

            if (DeviceInfo.Platform == DevicePlatform.Android)
            {
                events.Clear();
                var y = frame.Center.Y;
                var path = Enumerable.Range(0, 12).Select(i => new Point(frame.X - 30 + i * 30, y)).ToList();
                var how = await DesktopPlatform.AndroidHoverPath(c.Window, path);
                await c.Settle(500);
                log.Add($"hover across: {how} → {Take()}");
                var entered = events.FirstOrDefault(e => e.Kind == "Entered");
                Check(entered is not null, "a hovering pointer raises OnPointerEntered");
                var firstInside = path.First(p => frame.Contains(p));
                IxNear(IxLocal(view, firstInside), entered!.At, "Entered at the first point inside", 3);
                Check(events.Any(e => e.Kind == "Moved") && events.Last().Kind == "Exited", "hover moves, then OnPointerExited");

                events.Clear();
                how = await DesktopPlatform.AndroidMouseClick(c.Window, inside, secondary: true);
                await c.Settle(400);
                log.Add($"secondary click: {how} → {Take()}");
                var secondary = events.FirstOrDefault(e => e.Kind == "Pressed");
                Check(secondary is { Button: ButtonsMask.Secondary }, "a secondary click reaches OnPointerPressed with the secondary button");
                IxNear(expected, secondary!.At, "the secondary press's position");
            }
            else
            {
                // PT3 (iOS): a press dragged out reports Exited at the edge and no Released.
                events.Clear();
                Check(A11yPlatform.HostDrag(view, 220, 600), "the host drag was requested");
                await IxUntil(() => events.Any(e => e.Kind is "Exited" or "Released"), 8000);
                await c.Settle(600);
                log.Add($"press dragged out (220 over 600 ms) → {Take()}");
                Check(events.FirstOrDefault()?.Kind == "Pressed" && events.Any(e => e.Kind == "Moved"), "the drag is a press and moves");
                Check(events.Any(e => e.Kind == "Exited") && events.All(e => e.Kind != "Released"), "MAUI's iOS semantics: Exited at the edge, no Released (PT3)");
                if (DesktopPlatform.IsPad) PendingManual("Interaction_Pointer_Events: iPad hover with a real pointer (Entered, Moved, Exited)");
            }
        }
        finally
        {
            A11yDump($"Interaction_Pointer_Events [{registry}]", log);
        }
    }

    // ── Pinch_Values (§3.3.2) ──────────────────────────────────────────────

    private static async Task IxPinch(FixtureContext c, string registry)
    {
        var log = new List<string>();
        var updates = new List<PinchGesture>();
        var step = 0;
        var beganAt = -1;
        var startedAt = -1;
        var lastRunningAt = -1;
        PinchGestureRecognizer? watched = null;
        // MAUI's own Started and last Running, read from the recognizer's events (not Reactor's values): the steps the
        // detector began and last measured on (Android's detector ends a pinch whose span drops below its minimum).
        void Watch(IView view)
        {
            if (Interaction.StateOf((View)view)?.Pinch is not { } pinch || ReferenceEquals(pinch, watched)) return;
            watched = pinch;
            pinch.PinchUpdated += (_, e) =>
            {
                if (e.Status == GestureStatus.Started) startedAt = step;
                if (e.Status == GestureStatus.Running) lastRunningAt = step;
            };
        }
        Element Tree(double scale) => VStack(
            Label("pinch").AutomationId("reactor-pinch-target").Width(240).Height(DeviceInfo.Platform == DevicePlatform.Android ? 560 : 240)
                .BackgroundColor(MColors.LightBlue).Scale(scale).Center()
                .OnPinch(updates.Add, onEnded: updates.Add, onBegan: g => { beganAt = step; updates.Add(g); }));
        try
        {
            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
            {
                PendingManual("Interaction_Pinch_Values: a Mac trackpad pinch (spec 906 §6 question 3)");
                throw new SkipException("no pinch driver on Mac Catalyst");
            }
            var windows = DeviceInfo.Platform == DevicePlatform.WinUI;
            if (!DesktopPlatform.HostInput && !windows) throw new SkipException(DesktopPlatform.NoHostInput);
            c.Show(Tree(1), IxRegistry(registry));
            var view = await Loaded<IView>(c, "reactor-pinch-target");
            foreach (var scale in new[] { 1.0, 2.0 })
            {
                c.Render(Tree(scale));
                await c.Drain();
                await c.Settle(500);
                Watch(view);
                // Windows' touch contacts must land on the 240-wide view (W48): the same ×2 and ×0.5 within it.
                var pairs = windows ? new[] { (80.0, 160.0), (160.0, 80.0) } : new[] { (240.0, 480.0), (480.0, 240.0) };
                foreach (var (from, to) in pairs)
                {
                    updates.Clear();
                    beganAt = -1;
                    startedAt = -1;
                    lastRunningAt = -1;
                    var spans = new Dictionary<int, double>();
                    string how;
                    double factor;
                    if (DeviceInfo.Platform == DevicePlatform.Android)
                    {
                        how = await DesktopPlatform.AndroidPinch(c.Window, DesktopPlatform.Frame(view).Center, from, to, 30, 16, vertical: true,
                            onStep: (i, span) => { step = i; spans[i] = span; });
                        await IxUntil(() => updates.Any(u => u.Phase == GesturePhase.Ended), 4000);
                        // The detector starts after its slop: the platform's factor is the last span over the span of the
                        // step whose move raised MAUI's Started.
                        factor = startedAt >= 0 && spans.TryGetValue(startedAt, out var startSpan) && spans.TryGetValue(lastRunningAt, out var endSpan)
                            ? endSpan / startSpan : double.NaN;
                    }
#if WINDOWS
                    else if (windows)
                    {
                        // Spec 908 WI3: two InputInjector contacts about the view's center (W48).
                        factor = to / from;
                        using (var trace = new PinchTrace(view, watched))
                        {
                            var diagMode = Environment.GetEnvironmentVariable("REACTOR_DIAG") ?? "";
                            var gc0 = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2), GC.GetTotalPauseDuration());
                            if (diagMode.Contains("ui-stall", StringComparison.Ordinal))
                                _ = Task.Run(async () => { await Task.Delay(250); Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() => Thread.Sleep(600)); });
                            how = await WinIx.Pinch(view, DesktopPlatform.Frame(view).Center, from, to, 30, 16);
                            log.Add($"  diag: GCs during the pinch {GC.CollectionCount(0) - gc0.Item1}/{GC.CollectionCount(1) - gc0.Item2}/{GC.CollectionCount(2) - gc0.Item3}, pause {(GC.GetTotalPauseDuration() - gc0.Item4).TotalMilliseconds:0} ms; injection max gap {WinTouch.LastMaxGapMs:0} ms");
                            await IxUntil(() => updates.Any(u => u.Phase == GesturePhase.Ended), 4000);
                            await Task.Delay(200);
                            List<double> inj;
                            lock (WinTouch.DiagInjections) inj = [.. WinTouch.DiagInjections];
                            var gaps = inj.Zip(inj.Skip(1), (x, y) => y - x).ToList();
                            log.Add($"  diag: injections {inj.Count}, gap max {(gaps.Count > 0 ? gaps.Max() : 0):0} ms, gaps>40 [{string.Join(" ", gaps.Select((g, i) => (g, i)).Where(t => t.g > 40).Select(t => $"{t.i + 1}:{t.g:0}"))}]");
                            log.Add($"  diag: inject at [{string.Join(" ", inj.Select(t => $"{t:0}"))}]");
                            log.Add($"  diag: events {trace}");
                        }
                    }
#endif
                    else
                    {
                        factor = to / from;
                        how = DesktopPlatform.HostPinch(factor, factor > 1 ? 1.5 : -1.5) ? $"xcuitest pinch {factor:0.##}" : "no host";
                        await IxUntil(() => updates.Any(u => u.Phase == GesturePhase.Ended), 10000);
                        if (updates.Count == 0)
                        {
                            // XCUITest can miss the element right after a render: one retry, logged.
                            await c.Settle(1500);
                            how += DesktopPlatform.HostPinch(factor, factor > 1 ? 1.5 : -1.5) ? "; retried" : "";
                            await IxUntil(() => updates.Any(u => u.Phase == GesturePhase.Ended), 10000);
                        }
                    }
                    await c.Settle(300);
                    var changed = updates.Where(u => u.Phase == GesturePhase.Changed).ToList();
                    var last = changed.LastOrDefault();
                    log.Add($"view Scale {scale}, {from}→{to}: {how}; Started at step {startedAt}, onBegan at {beganAt}, last Running at {lastRunningAt}; factor {factor:0.###}; {changed.Count} changes, "
                        + $"last Scale {last.Scale:0.###}; phases {string.Join("", updates.Select(u => u.Phase.ToString()[0]))}; end {updates.LastOrDefault()}");
                    Check(changed.Count > 0, "the pinch raised OnPinch");
                    Check(updates[0].Phase == GesturePhase.Began && updates[1].Phase == GesturePhase.Changed, "onBegan, then onChanged");
                    // XCUITest's pinch lands within a few percent of its nominal factor (the iPad's ×0.5 at 0.527); MAUI's own
                    // values miss by 24% (I3), so 8% still tells them apart.
                    var tolerance = DeviceInfo.Platform == DevicePlatform.Android ? 0.02 : 0.08;
                    Check(Math.Abs(last.Scale / factor - 1) <= tolerance,
                        $"the cumulative Scale {last.Scale:0.###} is within {tolerance:P0} of the pinch's factor {factor:0.###} (view Scale {scale})");
                    var product = changed.Aggregate(1.0, (p, u) => p * u.ScaleDelta);
                    Check(Math.Abs(product / last.Scale - 1) < 0.01, $"the ratios multiply to the cumulative scale ({product:0.###} vs {last.Scale:0.###})");
                    Check(updates[^1] is { Phase: GesturePhase.Ended, Scale: 1, ScaleDelta: 1 }, "onEnded with Scale 1 and ScaleDelta 1 (WinUI's end)");
                }
            }
        }
        finally
        {
            A11yDump($"Interaction_Pinch_Values [{registry}]", log);
        }
    }

    // ── Pinch_Dynamic (R6) ─────────────────────────────────────────────────

    private static async Task IxPinchDynamic(FixtureContext c)
    {
        var log = new List<string>();
        var updates = new List<string>();
        try
        {
            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst) throw new SkipException("no pinch driver on Mac Catalyst");
            var windows = DeviceInfo.Platform == DevicePlatform.WinUI;
            if (!DesktopPlatform.HostInput && !windows) throw new SkipException(DesktopPlatform.NoHostInput);
            var android = DeviceInfo.Platform == DevicePlatform.Android;
            var height = android ? 560 : 240;

            // The app scales the view by the pinch: onChanged renders the cumulative scale as the view's Scale.
            double viewScale = 1, lastScale = 1;
            var step = 0;
            var beganAt = -1;
            var spans = new Dictionary<int, double>();
            var shadowAt = int.MaxValue;
            var startedAt = -1;
            var endedAt = -1;
            PinchGestureRecognizer? watched = null;
            void Watch(IView v)
            {
                if (Interaction.StateOf((View)v)?.Pinch is not { } pinch || ReferenceEquals(pinch, watched)) return;
                watched = pinch;
                pinch.PinchUpdated += (_, e) => { if (e.Status == GestureStatus.Started) startedAt = step; };
            }
            Element Tree() => VStack(
                Label("pinch").AutomationId("reactor-pinch-target").Width(240).Height(height).BackgroundColor(MColors.LightBlue)
                    .Scale(viewScale).Center()
                    .Shadow(step >= shadowAt ? new Microsoft.Maui.Controls.Shadow { Radius = 6, Opacity = 0.5f, Brush = Brush.Black } : null)
                    .OnPinch(g =>
                    {
#if WINDOWS
                        if (windows) WinIx.Crumb($"Pinch_Dynamic onChanged {g.Scale:0.###}, rendering the view's Scale");
#endif
                        updates.Add($"C{g.Scale:0.###}@{step}");
                        lastScale = g.Scale;
                        viewScale = g.Scale;
                        c.Render(Tree());
                    }, onBegan: g => { beganAt = step; updates.Add($"B{g.Scale:0.###}"); }, onEnded: _ => { endedAt = step; updates.Add("E"); }, onCancelled: _ => updates.Add("X")));
            c.Show(Tree(), MauiHandlers.CreateRegistry());
            var view = await Loaded<IView>(c, "reactor-pinch-target");
            await c.Settle(500);

            async Task<double> Pinch(double from, double to, int cancelAt = 0)
            {
                updates.Clear();
                beganAt = -1;
                startedAt = -1;
                endedAt = -1;
                spans.Clear();
                Watch(view);
                if (android)
                {
                    var how = await DesktopPlatform.AndroidPinch(c.Window, DesktopPlatform.Frame(view).Center, from, to, 30, 16, vertical: true,
                        onStep: (i, span) => { step = i; spans[i] = span; if (i == shadowAt) c.Render(Tree()); }, cancelAt: cancelAt);
                    await IxUntil(() => updates.Contains("E") || updates.Contains("X") || cancelAt > 0, 3000);
                    await c.Settle(300);
                    log.Add($"{how}: [{string.Join(" ", updates)}]");
                    return startedAt >= 0 && spans.TryGetValue(startedAt, out var s0) ? to / s0 : double.NaN;
                }
#if WINDOWS
                if (windows)
                {
                    WinIx.Crumb($"Pinch_Dynamic pinch {from}→{to} starts; view Scale {viewScale}");
                    var winHow = await WinIx.Pinch(view, DesktopPlatform.Frame(view).Center, from, to, 30, 16);
                    WinIx.Crumb("Pinch_Dynamic pinch injected");
                    await IxUntil(() => updates.Contains("E") || updates.Contains("X"), 4000);
                    await c.Settle(300);
                    log.Add($"{winHow}: [{string.Join(" ", updates)}]");
                    return to / from;
                }
#endif
                var ok = DesktopPlatform.HostPinch(to / from, to > from ? 1.5 : -1.5);
                await IxUntil(() => updates.Contains("E") || updates.Contains("X"), 10000);
                await c.Settle(300);
                log.Add($"xcuitest pinch {to / from:0.##} ({(ok ? "requested" : "no host")}): [{string.Join(" ", updates)}]");
                return to / from;
            }

            var (pinchFrom, pinchTo) = windows ? (80.0, 160.0) : (240.0, 480.0);
            var factor = await Pinch(pinchFrom, pinchTo);
            var tolerance = android ? 0.02 : 0.08;
            Check(Math.Abs(lastScale / factor - 1) <= tolerance, $"with the view's Scale written mid-pinch the reported scale {lastScale:0.###} still tracks the factor {factor:0.###}");
            viewScale = 1;
            c.Render(Tree());
            await c.Settle(400);
            await Pinch(pinchFrom, pinchTo);
            var first = updates.FirstOrDefault(u => u.StartsWith('B'));
            Check(first is not null && double.Parse(first[1..].Split('@')[0], System.Globalization.CultureInfo.InvariantCulture) < 1.3,
                $"a second pinch starts again at 1 ({first})");

            if (android)
            {
                viewScale = 1;
                c.Render(Tree());
                await c.Settle(400);
                await Pinch(pinchFrom, pinchTo, cancelAt: 20);
                // MAUI's Android handler reports a cancelled pinch as completed (its detector's end): MAUI's semantics.
                log.Add($"ACTION_CANCEL mid-pinch ends the pinch with {(updates.Contains("X") ? "onCancelled" : updates.Contains("E") ? "onEnded (MAUI reports Completed)" : "nothing")}");
                Check(updates.Contains("X") || updates.Contains("E"), "ACTION_CANCEL mid-pinch ends the session");
                await Pinch(pinchFrom, pinchTo);
                var again = updates.FirstOrDefault(u => u.StartsWith('B'));
                Check(again is not null && double.Parse(again[1..], System.Globalization.CultureInfo.InvariantCulture) < 1.3, $"the pinch after a cancel starts at 1 ({again})");

                // A shadow added mid-pinch wraps the view in a new container: the open session is retired.
                viewScale = 1;
                shadowAt = 18;
                step = 0; // the last pinch left it at its end: the shadow comes at step 18 of this one, not now
                c.Render(Tree());
                await c.Settle(400);
                try
                {
                    await Pinch(pinchFrom, pinchTo);
                    var after = updates.Where(u => u.StartsWith('C') && int.Parse(u.Split('@')[1], System.Globalization.CultureInfo.InvariantCulture) > shadowAt).ToList();
                    log.Add($"shadow added at step {shadowAt}: {after.Count} changes after it, ended at step {endedAt}; container {A11yPlatform.Types(view)}");
                    Check(updates.Any(u => u.StartsWith('C')), "the pinch ran before the shadow (positive control)");
                    // Android reparents the native into its new container mid-touch and cancels the touch: MAUI ends the
                    // pinch at the change, under the owner it began with (Completed for a cancel, deviation 7). Nothing after.
                    Check(after.Count == 0 && endedAt <= shadowAt, $"no callback after the container changed (OW2; ended at step {endedAt})");
                }
                catch (ObjectDisposedException ex) when (ex.ObjectName?.Contains("TapAndPanGestureDetector", StringComparison.Ordinal) == true)
                {
                    // MAUI's Android gesture manager disposes its detector when the view gains a container, while the
                    // touch stream still reaches it: the next move throws inside MAUI (a crash with real input).
                    Console.WriteLine($"# MAUI-LIMITATION Interaction_Pinch_Dynamic: a container added mid-pinch: {ex.GetType().Name} in {ex.ObjectName}");
                    log.Add($"shadow added at step {shadowAt}: MAUI threw {ex.GetType().Name} in {ex.ObjectName}; Reactor's callbacks before it [{string.Join(" ", updates)}]");
                    // What Reactor controls still holds before MAUI's throw: no update after the container changed (OW2).
                    var stale = updates.Where(u => u.StartsWith('C') && u.Contains('@', StringComparison.Ordinal)
                        && int.Parse(u.Split('@')[1], System.Globalization.CultureInfo.InvariantCulture) > shadowAt).ToList();
                    Check(updates.Any(u => u.StartsWith('C')), "the pinch ran before the shadow (positive control)");
                    Check(stale.Count == 0 && endedAt <= shadowAt, $"no callback after the container changed, up to MAUI's throw ({string.Join(" ", stale)}; ended at {endedAt})");
                    await c.Settle(500);
                }
                shadowAt = int.MaxValue;
                viewScale = 1;
                c.Render(Tree());
                await c.Settle(400);
                await Pinch(pinchFrom, pinchTo);
                Check(updates.Contains("E"), "the next pinch works");
            }

            // Arbitration with a vertical scroll view: pinned as observed (characterized first, §3.3.2 PI6).
            updates.Clear();
            var scrolled = new List<double>();
            c.Render(ScrollView(VStack(
                Label("pinch").AutomationId("reactor-pinch-target").Width(android ? 400 : 240).Height(height).BackgroundColor(MColors.LightBlue).Center()
                    .OnPinch(g => updates.Add($"C{g.Scale:0.###}"), onEnded: _ => updates.Add("E")),
                Label("filler").Height(1600))).AutomationId("ixscroll")
                .Set<ScrollViewElement, ScrollView>(s => { s.Scrolled -= OnScrolled; s.Scrolled += OnScrolled; }));
            void OnScrolled(object? s, ScrolledEventArgs e) => scrolled.Add(e.ScrollY);
            await c.Drain();
            await c.Settle(600);
            view = c.ById<IView>("reactor-pinch-target");
            var scroll = c.ById<ScrollView>("ixscroll");
            var before = scroll.ScrollY;
            if (android)
            {
                // Pinned arbitration: fingers moving along the scroll axis are the scroll view's (it intercepts the
                // vertical moves and scrolls); a pinch across the axis is the target's.
                await Pinch(pinchFrom, pinchTo);
                log.Add($"in a vertical ScrollView, a vertical pinch: [{string.Join(" ", updates)}]; scroll {before} → {scroll.ScrollY}");
                await scroll.ScrollToAsync(0, 0, false);
                await c.Settle(500);
                before = scroll.ScrollY;
                updates.Clear();
                await DesktopPlatform.AndroidPinch(c.Window, DesktopPlatform.Frame(view).Center, 200, 360, 30, 16, vertical: false);
                await IxUntil(() => updates.Contains("E"), 3000);
                await c.Settle(300);
            }
            else await Pinch(pinchFrom, pinchTo);
            log.Add($"in a vertical ScrollView{(android ? ", a horizontal pinch" : "")}: [{string.Join(" ", updates)}]; scroll {before} → {scroll.ScrollY}");
            Check(updates.Contains("E") && Math.Abs(scroll.ScrollY - before) < 1, "the pinch across the scroll axis reaches the target inside a scroll view, and the scroll offset is unchanged");
        }
        finally
        {
            A11yDump("Interaction_Pinch_Dynamic", log);
        }
    }

    // ── Pan_Values (R2) ─────────────────────────────────────────────────────

    private static async Task IxPan(FixtureContext c, string registry)
    {
        var log = new List<string>();
        var updates = new List<(PanGesture G, Point Window, long Ms)>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        IView? target = null;
        // MAUI's own shape on the same recognizer records every platform step, gated or not: the oracle for onBegan's delta.
        var raw = new List<double>();
        var rawAtBegan = new List<double>();
        // Verification T5: the pan's own pointer's moving samples the window had recorded at each update (-1: no trace).
        var updateMoves = new List<int>();
        Func<int> traceMoves = () => -1;
        void Add(PanGesture g)
        {
            if (g.Phase == GesturePhase.Began) rawAtBegan = [.. raw];
            updates.Add((g, target is null ? default : IxWindow(target, g.Position), clock.ElapsedMilliseconds));
            updateMoves.Add(traceMoves());
        }
        Element Tree(double minimum, PanAxis axis, double scale = 1) => VStack(
            Label("pan").AutomationId("ixpan").Width(300).Height(160).BackgroundColor(MColors.LightBlue).Scale(scale)
                .OnPan((PanUpdatedEventArgs e) => { if (e.StatusType == GestureStatus.Running) raw.Add(e.TotalX); })
                .OnPan(Add, onEnded: Add, onBegan: Add, minimumDistance: minimum, axis: axis)).Padding(20, 60);
        string Trace() => string.Join(" ", updates.Select(u => $"{u.G.Phase.ToString()[0]}{IxP(u.G.Translation)}/d{IxP(u.G.Delta)}@{IxP(u.G.Position)}"));
        try
        {
            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
            {
                PendingManual("Interaction_Pan_Values: a Mac drag with a real pointer");
                throw new SkipException("no pan driver on Mac Catalyst (injected drags reach no recognizer, I10)");
            }
            var windows = DeviceInfo.Platform == DevicePlatform.WinUI;
            if (!DesktopPlatform.HostInput && !windows) throw new SkipException(DesktopPlatform.NoHostInput);
            var android = DeviceInfo.Platform == DevicePlatform.Android;
            c.Show(Tree(40, PanAxis.Both), IxRegistry(registry));
            target = await Loaded<IView>(c, "ixpan");
            await c.Settle(500);

#if WINDOWS
            PointerTrace? lastTrace = null;
#endif
            async Task Drag(double dx, double dy, int steps, int stepMs, int stallAtStep = 0, int stallMs = 0)
            {
                updates.Clear();
                updateMoves.Clear();
                raw.Clear();
                rawAtBegan.Clear();
                Interaction.t_flushedPans = 0;
                string how;
                if (android) how = await A11yPlatform.SyntheticDrag(c.Window, target, dx, dy, steps, stepMs);
#if WINDOWS
                else if (windows)
                {
                    // Spec 908 WI3: the mouse by SendInput (W48), with the window's pointer events traced (verification T5).
                    var start = DesktopPlatform.Frame(target).Center;
                    lastTrace?.Dispose();
                    var trace = lastTrace = WinIx.TracePointer(target);
                    traceMoves = () => trace.OwnerMoves;
                    how = await WinIx.Drag(target, start, new Point(start.X + dx, start.Y + dy), steps, stepMs, stallAtStep: stallAtStep, stallMs: stallMs);
                }
#endif
                else
                {
                    var from = DesktopPlatform.Frame(target).Center;
                    how = DesktopPlatform.HostLongDrag(target, from, new Point(from.X + dx, from.Y + dy), 60, steps * stepMs) ? "xcuitest drag" : "no host";
                }
                await IxUntil(() => updates.Any(u => u.G.Phase is GesturePhase.Ended or GesturePhase.Cancelled), 8000);
                await c.Settle(300);
#if WINDOWS
                if (lastTrace is { } traced)
                {
                    traced.Dispose();
                    traceMoves = () => -1;
                    how += $"; moves without movement {traced.StillMoves}";
                }
#endif
                log.Add($"drag {dx},{dy} in {steps}×{stepMs} ms: {how}; flushed {Interaction.t_flushedPans}\n      {Trace()}");
                // PN3: at most the drag's last update lacks a paired pointer event (it came after the last step).
                if (android) Check(Interaction.t_flushedPans <= 1, $"at most one update per drag is flushed without its pointer event ({Interaction.t_flushedPans})");
            }

            // The threshold trace: MinimumDistance 40, steps of 18 (Android: exact points; iOS: a real drag).
            await Drag(144, 0, 8, 16);
            // Apple: the delta oracle discriminates only when UIKit delivered a step below the minimum first (with one, the
            // latest increment is the whole translation either way); slower drags until it does, else inconclusive.
            for (var attempt = 0; !android && rawAtBegan.Count < 2 && attempt < 2; attempt++)
            {
                log.Add($"MAUI's steps up to onBegan: [{string.Join(" ", rawAtBegan)}]: one step, retried slower");
                await Drag(144, 0, 8, 40 + 40 * attempt);
            }
            var began = updates.FirstOrDefault(u => u.G.Phase == GesturePhase.Began).G;
            Check(updates.Count > 2 && updates[0].G.Phase == GesturePhase.Began && updates[1].G.Phase == GesturePhase.Changed, "onBegan, then onChanged");
            if (android)
            {
                Close(54, began.Translation.X, "onBegan's translation is the path's displacement at the third step", 2);
                Close(18, began.Delta.X, "onBegan's delta is one step, not the translation since the start", 2);
            }
            else
            {
                Check(began.Translation.X >= 40, $"no callback before the minimum distance ({began.Translation.X:0.#})");
                // UIKit delivers its first step past its own hysteresis, sometimes already past the minimum (then the
                // latest increment is the whole translation); MAUI's own values on the recognizer say which it was.
                var latest = rawAtBegan.Count == 0 ? double.NaN : rawAtBegan[^1] - (rawAtBegan.Count > 1 ? rawAtBegan[^2] : 0);
                log.Add($"MAUI's steps up to onBegan: [{string.Join(" ", rawAtBegan.Select(r => r.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)))}]");
                if (rawAtBegan.Count < 2)
                    Console.WriteLine($"# INCONCLUSIVE Interaction_Pan_Values: UIKit's first step was past the minimum in three drags; onBegan's delta isn't discriminated");
                else Check(Math.Abs(began.Delta.X - latest) <= 0.6 && began.Delta.X < began.Translation.X,
                    $"onBegan's delta ({began.Delta.X:0.#}) is the platform's latest increment ({latest:0.#}), not the translation since the start ({began.Translation.X:0.#})");
            }
            var lastChanged = updates.Last(u => u.G.Phase == GesturePhase.Changed).G;
            var ended = updates.Last().G;
            Check(ended.Phase == GesturePhase.Ended && ended.Translation == lastChanged.Translation && ended.Delta == Point.Zero,
                $"onEnded carries the last translation {IxP(lastChanged.Translation)} and a zero delta (MAUI's is 0): {IxP(ended.Translation)}");
            if (android)
            {
                var updatesSeen = updates.Count;
                log.Add($"Android pairing: {updatesSeen} deliveries, {Interaction.t_flushedPans} flushed without a paired pointer event");
            }

            // An axis-restricted diagonal.
            c.Render(Tree(0, PanAxis.Horizontal));
            await c.Drain();
            await c.Settle(300);
            await Drag(144, 72, 8, 16);
            Check(updates.Count > 2 && updates.All(u => u.G.Translation.Y == 0 && u.G.Delta.Y == 0), "every Translation.Y and Delta.Y is 0 on a horizontal pan");
            var lastX = updates.Last(u => u.G.Phase == GesturePhase.Changed).G.Translation.X;
            if (android) Close(144, lastX, "X follows the path", 2);
            else
            {
                // UIKit's hysteresis along the diagonal and the driver's timing decide where the recognized pan starts;
                // MAUI's own steps on the same recognizer are the platform's X, which the restricted axis keeps.
                Check(lastX > 40, $"the diagonal drag moved the pan ({lastX:0.#})");
                Check(raw.Count > 0 && Math.Abs(raw[^1] - lastX) <= 0.6, $"X is the platform's own X ({(raw.Count > 0 ? raw[^1] : double.NaN):0.#}) on a horizontal pan ({lastX:0.#})");
            }

            // A moving and scaled target: the position is the event's, mapped by the presented frame, not start + translation.
            c.Render(Tree(0, PanAxis.Both, 2));
            await c.Drain();
            await c.Settle(400);
            var startWindow = DesktopPlatform.Frame(target).Center;
            var moving = ((View)target).TranslateToAsync(90, 0, 900);
            await Drag(150, 0, 10, 60);
            await moving;
            var mid = updates.Where(u => u.G.Phase == GesturePhase.Changed).ToList();
            Check(mid.Count > 3, "the pan ran on the moving target");
            foreach (var (g, window, _) in mid)
            {
                Close(startWindow.Y, window.Y, "the event's position maps back to the finger's row", 3);
                Check(window.X >= startWindow.X - 3 && window.X <= startWindow.X + 150 + 3, $"the event's position maps back onto the finger's path ({window.X:0.#})");
            }
            var final = mid[^1].G;
            var naive = new Point(final.StartPosition.X + final.Translation.X, final.StartPosition.Y + final.Translation.Y);
            log.Add($"moving target: last Position {IxP(final.Position)}, StartPosition + Translation {IxP(naive)}");
            Check(Math.Abs(final.Position.X - naive.X) > 10, "the position isn't StartPosition + Translation on a moving target");
            ((View)target).TranslationX = 0;

            // Velocity: 150 units over 600 ms, a mean of 0.25 DIP/ms.
            c.Render(Tree(0, PanAxis.Both));
            await c.Drain();
            await c.Settle(400);
            // A real finger is sampled every frame: Android's tracker treats a 40 ms gap as a stop.
            Microsoft.UI.Reactor.Maui.Handlers.PointerVelocityDiag.Take();
            if (android) await Drag(150, 0, 37, 16);
            else await Drag(150, 0, 8, 75);
            CheckVelocities("");
#if WINDOWS
            if (windows)
            {
                // Verification T5's positive control: a deliberate stall (step 6 of 8 sent 450 ms late) must produce an
                // update held to the stall's own speed; a velocity 0 there (the residual's symptom) fails it.
                if ((Environment.GetEnvironmentVariable("REACTOR_DIAG") ?? "").Contains("pan-stall1", StringComparison.Ordinal))
                {
                    // Diagnostics: integration-1's case, a 571 ms stall before the first move.
                    Microsoft.UI.Reactor.Maui.Handlers.PointerVelocityDiag.Take();
                    await Drag(150, 0, 8, 75, stallAtStep: 1, stallMs: 571);
                    var first = CheckVelocities("with a stall before the first move: ");
                    log.Add($"  diag pan-stall1 matched {first}; trace {lastTrace}");
                }
                Microsoft.UI.Reactor.Maui.Handlers.PointerVelocityDiag.Take();
                await Drag(150, 0, 8, 75, stallAtStep: 6, stallMs: 450);
                var matched = CheckVelocities("with a deliberate stall: ");
                Check(matched >= 1, $"with a deliberate stall: an update at the stall is held to the stall's own speed (positive control; matched {matched})");
            }
#endif

            int CheckVelocities(string what)
            {
#if WINDOWS
                if (windows && Microsoft.UI.Reactor.Maui.Handlers.PointerVelocityDiag.On && Microsoft.UI.Reactor.Maui.Handlers.PointerVelocityDiag.Samples.Count > 0)
                    log.Add($"{what}tracker samples (first velocity's): {string.Join(" ", Microsoft.UI.Reactor.Maui.Handlers.PointerVelocityDiag.Samples.Take(14))}");
#endif
                var changed = Enumerable.Range(0, updates.Count).Where(i => updates[i].G.Phase == GesturePhase.Changed).ToList();
                var velocities = changed.Select(i => updates[i].G.Velocity).ToList();
                log.Add($"{what}velocities (DIP/ms): {string.Join(" ", velocities.Select(v => FormattableString.Invariant($"{v.X:0.###},{v.Y:0.###}")))}");
                Check(velocities.Count > 2, $"{what}the pan reported changes");
                var bandOk = velocities.All(v => v.X <= 1.0 && Math.Abs(v.Y) < 0.05);
                var below = changed.Where(i => updates[i].G.Velocity.X < 0.05).Select(i => (updates[i].G.Velocity, updateMoves[i])).ToList();
                // Review T5 and its verification: the injected drag sometimes stalls on the runner (one 75 ms step 430–525 ms
                // late), and the pointer's true speed over the stall is below the band. Such an update is matched one-to-one,
                // by when it arrived and by value, to a stall of the pan's own pointer (IxMatchStalls); none may be left over.
                var (stallsOk, matched, note) = (below.Count == 0, 0, "");
#if WINDOWS
                if (windows && lastTrace is { } tr) (stallsOk, matched, note) = IxMatchStalls(tr, below, 3 * 75);
#endif
                if (below.Count > 0) log.Add($"{what}{note}");
                Check(bandOk && stallsOk,
                    $"{what}every Changed velocity is in DIP per millisecond: X within [0.05, 1.0] or, at an injected-drag stall, that stall's own speed; |Y| below 0.05 (points per second would be 1000× out)"
#if WINDOWS
                    + (bandOk && stallsOk ? "" : $"; {note}; pointer trace {lastTrace}; tracker samples {Microsoft.UI.Reactor.Maui.Handlers.PointerVelocityDiag.Take()}")
#endif
                    );
                return matched;
            }
        }
        finally
        {
            A11yDump($"Interaction_Pan_Values [{registry}]", log);
        }
    }

    // ── Drag and drop (§3.3.4) ─────────────────────────────────────────────

    private sealed class IxToken(string name)
    {
        public string Name { get; } = name;
        public override string ToString() => Name;
    }

    private static async Task<bool> IxDragTo(IView source, Point from, Point to)
    {
#if WINDOWS
        // Spec 908 WI3: SendInput's button down, held, slow moves and up drive WinUI's drag loop (W32.7).
        Console.WriteLine($"#   drag {IxP(from)} → {IxP(to)}: {await WinIx.DragAndDrop(source, from, to)}");
        return true;
#else
        await Task.CompletedTask;
        return DeviceInfo.Platform == DevicePlatform.Android
            ? DesktopPlatform.HostDragAndDrop(source, from, to, 2500)
            : DesktopPlatform.HostLongDrag(source, from, to, 1200, 900);
#endif
    }

    private static void IxRequireDragDriver()
    {
        if (DeviceInfo.Platform == DevicePlatform.WinUI) return;
        if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
        {
            PendingManual("drag and drop on Mac Catalyst with a real pointer");
            throw new SkipException("no drag driver on Mac Catalyst (I4b)");
        }
        if (!DesktopPlatform.HostInput) throw new SkipException(DesktopPlatform.NoHostInput);
    }

    private static async Task IxDrag(FixtureContext c, string registry)
    {
        var log = new List<string>();
        var events = new List<string>();
        var ended = new List<DragEndContext>();
        try
        {
            IxRequireDragDriver();
            var token = new IxToken("card");
            object? dropped = null;
            Element Tree() => VStack(14,
                HStack(10,
                    Label("drag me").AutomationId("ixsrc").Width(150).Height(70).BackgroundColor(MColors.LightBlue)
                        .OnDragStart(() => token, onEnd: ended.Add),
                    Label("accepts").AutomationId("ixacc").Width(150).Height(90).BackgroundColor(MColors.LightGreen)
                        .OnDragEnter(_ => events.Add("acc:enter")).OnDragLeave(_ => events.Add("acc:leave"))
                        .OnDrop<LabelElement, IxToken>(t => { dropped = t; events.Add("acc:drop"); })),
                Label("rejects").AutomationId("ixrej").Width(200).Height(90).BackgroundColor(MColors.Pink)
                    .OnDragEnter(_ => events.Add("rej:enter")).OnDragOver(a => a.AcceptedOperation = DragOperations.None)
                    .OnDrop(_ => events.Add("rej:drop"))).Padding(20);
            c.Show(Tree(), IxRegistry(registry));
            var source = await Loaded<IView>(c, "ixsrc");
            var accept = c.ById<IView>("ixacc");
            var reject = c.ById<IView>("ixrej");
            await c.Settle(500);
            log.Add($"source {DesktopPlatform.Attached(source)}; target {DesktopPlatform.Attached(accept)}");
            // In process only: read what the start let out, after Reactor's handler (subscribed first) ran.
            var restriction = "none";
            ((View)source).GestureRecognizers.OfType<DragGestureRecognizer>().Single().DragStarting += (_, e) => restriction = DesktopPlatform.DragRestriction(e);

            async Task Run(string name, IView to)
            {
                events.Clear();
                ended.Clear();
                var how = await IxDragTo(source, DesktopPlatform.Frame(source).Center, DesktopPlatform.Frame(to).Center);
                await IxUntil(() => ended.Count > 0, 20000);
                await c.Settle(500);
                log.Add($"{name} ({(how ? "requested" : "no host")}): [{string.Join(", ", events)}]; onEnd [{string.Join(", ", ended)}]");
            }

            await Run("to the accepting target", accept);
#if WINDOWS
            if (DeviceInfo.Platform == DevicePlatform.WinUI)
            {
                // WinUI's package, read after MAUI's handler wrote into it; the reader's positive control: a package with text.
                var control = new global::Windows.ApplicationModel.DataTransfer.DataPackage();
                control.SetText("x");
                var seen = DesktopPlatform.DragPackageFormats(control);
                log.Add($"the reader on a package with text: {seen}");
                Check(seen == "formats [Text]", $"the package reader sees a text format (positive control: {seen})");
                restriction = restriction == "package kept" ? DesktopPlatform.DragPackageFormats() : restriction;
            }
#endif
            log.Add($"the drag's platform arguments: {restriction}");
            Check(restriction is "flags 0" or "provider []" or "formats []", $"nothing of the drag leaves the process ({restriction})");
            Check(ReferenceEquals(dropped, token), "the target receives the source's payload instance");
            Check(events.Count(e => e == "acc:enter") == 1, "OnDragEnter once for the visit");
            Check(ended is [{ CompletedOperation: DragOperations.Move, WasCancelled: false }], "onEnd once, with the committed Move");

            dropped = null;
            await Run("to the rejecting target", reject);
            Check(events.Count(e => e == "rej:enter") == 1, "OnDragEnter once on the rejecting target");
            Check(!events.Contains("rej:drop") && dropped is null, "a rejected drag drops nothing");
            Check(ended is [{ CompletedOperation: DragOperations.None, WasCancelled: true }], "onEnd once, cancelled: a proposal alone never commits");
            Check(DragSessions.Active.Count == 0, "no session left");
        }
        finally
        {
            A11yDump($"Interaction_DragDrop_Reactor [{registry}]", log);
        }
    }

    private static async Task IxNegotiation(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        var ended = new List<DragEndContext>();
        try
        {
            IxRequireDragDriver();
            var showFirst = true;
            // Windows' test window is shorter than the column at 80 a target: the final target's center fell below its
            // edge, so the drop landed outside the window (WinUI's leave, then None). The column is shorter there.
            var h = DeviceInfo.Platform == DevicePlatform.WinUI ? 56 : 80;
            Element Tree() => VStack(12,
                Label("drag me").AutomationId("ixsrc").Width(200).Height(60).BackgroundColor(MColors.LightBlue)
                    .OnDragStart(() => new IxToken("x"), onEnd: ended.Add),
                Label("rejects").AutomationId("ixrej").Width(200).Height(h).BackgroundColor(MColors.Pink)
                    .OnDragEnter(_ => events.Add("rej:enter")).OnDragOver(a => a.AcceptedOperation = DragOperations.None).OnDrop(_ => events.Add("rej:drop")),
                Label("accepts on hover").AutomationId("ixhover").Width(200).Height(h).BackgroundColor(MColors.LightGreen)
                    .OnDragEnter(_ => events.Add("hover:enter")).OnDragLeave(_ => events.Add("hover:leave")).OnDrop(_ => events.Add("hover:drop")),
                Label("blank").AutomationId("ixblank").Width(200).Height(h),
                showFirst
                    ? Label("removed mid-session").AutomationId("ixgone").Width(200).Height(h).BackgroundColor(MColors.Yellow)
                        .OnDragEnter(_ =>
                        {
                            events.Add("gone:enter");
                            showFirst = false;
                            MainThread.BeginInvokeOnMainThread(() => c.Render(Tree()));
                        })
                        .OnDragOver(_ => events.Add("gone:over")).OnDrop(_ => events.Add("gone:drop"))
                    : Label("(removed)").Width(200).Height(h).WithKey("removed"),
                Label("final").AutomationId("ixfinal").Width(200).Height(h).BackgroundColor(MColors.LightGreen)
                    .OnDragEnter(_ => events.Add("final:enter")).OnDrop<LabelElement, IxToken>(_ => events.Add("final:drop"))).Padding(20);
            c.Show(Tree(), MauiHandlers.CreateRegistry());
            var source = await Loaded<IView>(c, "ixsrc");
            await c.Settle(500);
            async Task Run(string name, Point to)
            {
                events.Clear();
                ended.Clear();
#if WINDOWS
                // The driver's own precondition: a drop point outside the window is no drop on a target.
                if (DeviceInfo.Platform == DevicePlatform.WinUI && to.Y >= WinIx.Root(source).ActualHeight)
                    throw new CheckFailedException($"{name}: the drop point {IxP(to)} is below the window's content ({WinIx.Root(source).ActualHeight:0})");
#endif
                await IxDragTo(source, DesktopPlatform.Frame(source).Center, to);
                await IxUntil(() => ended.Count > 0, 20000);
                await c.Settle(500);
                log.Add($"{name}: [{string.Join(", ", events)}]; onEnd [{string.Join(", ", ended)}]");
            }

            // Two consecutive rejected visits on one target.
            for (var i = 1; i <= 2; i++)
            {
                await Run($"rejected visit {i}", DesktopPlatform.Frame(c.ById<IView>("ixrej")).Center);
                Check(events.Count(e => e == "rej:enter") == 1 && !events.Contains("rej:drop"), $"visit {i}: OnDragEnter once, no drop");
                Check(ended is [{ CompletedOperation: DragOperations.None, WasCancelled: true }], $"visit {i}: onEnd cancelled");
            }

            // Accepted on hover, then dropped on a blank area past it.
            await Run("accepted on hover, dropped outside", DesktopPlatform.Frame(c.ById<IView>("ixblank")).Center);
            Check(events.Contains("hover:enter") && !events.Contains("hover:drop"), "the hover was accepted and nothing dropped there");
            Check(ended is [{ CompletedOperation: DragOperations.None, WasCancelled: true }], "onEnd cancelled: no commit without a drop");

            // A target removed by a render mid-session; the next target works.
            var native = new List<string>();
            var watches = new List<IDisposable>();
#if WINDOWS
            if (DeviceInfo.Platform == DevicePlatform.WinUI)
                foreach (var (id, name) in new[] { ("ixsrc", "source"), ("ixgone", "gone"), ("ixfinal", "final") })
                    watches.Add(WinIx.WatchDrag(c.ById<IView>(id), name, native));
#endif
            await Run("over a target removed mid-session, to the final target", DesktopPlatform.Frame(c.ById<IView>("ixfinal")).Center);
            foreach (var watch in watches) watch.Dispose();
            if (native.Count > 0) log.Add($"WinUI's own events: [{string.Join(", ", native)}]");
            var afterRemoval = events.SkipWhile(e => e != "gone:enter").Skip(1).Where(e => e.StartsWith("gone:", StringComparison.Ordinal)).ToList();
            Check(events.Contains("gone:enter"), "the drag entered the target that then went (positive control)");
            Check(afterRemoval.Count == 0, $"no callback on the removed target afterwards ({string.Join(", ", afterRemoval)})");
            Check(events.Contains("final:drop") && ended is [{ CompletedOperation: DragOperations.Move, WasCancelled: false }], "the final target takes the drop");
        }
        finally
        {
            A11yDump("Interaction_DragDrop_Negotiation", log);
        }
    }

    // ── DragDrop_Lease (R3) ─────────────────────────────────────────────────

    private static async Task IxLease(FixtureContext c)
    {
        var log = new List<string>();
        var failures = new List<string>();
        var invalid = new List<string>();
        void OnFirstChance(object? s, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            if (e.Exception is InvalidOperationException ioe && ioe.Message.Contains("modified", StringComparison.OrdinalIgnoreCase)) invalid.Add(ioe.Message);
        }
        AppDomain.CurrentDomain.FirstChanceException += OnFirstChance;
        try
        {
            IxRequireDragDriver();
            var cases = new[] { "source unmounted", "ancestor removed", "page replaced", "page popped", "OnDragStart cleared", "the drop unmounts the source", "cancel", "source exits" };
            foreach (var name in cases)
            {
                var ended = new List<DragEndContext>();
                var trace = new List<string>();
                var changed = false;
                View? sourceView = null;
                bool? connectedDuring = null;
                void Change()
                {
                    if (changed) return;
                    changed = true;
                    MainThread.BeginInvokeOnMainThread(async () =>
                    {
                        c.Render(Tree());
                        await Task.Delay(400);
                        connectedDuring = sourceView?.Handler is not null;
                        trace.Add($"after the change: handler {(connectedDuring == true ? "connected" : "gone")}, policy {(sourceView is null ? "-" : HandlerProperties.GetDisconnectPolicy(sourceView).ToString())}");
                    });
                }
                bool Keep(string part) => !changed || name switch
                {
                    "source unmounted" or "source exits" or "the drop unmounts the source" => part != "source",
                    "ancestor removed" => part != "ancestor",
                    _ => true,
                };
                ViewElement Source()
                {
                    var label = Label("drag me").AutomationId("ixsrc").Width(200).Height(60).BackgroundColor(MColors.LightBlue);
                    if (name == "source exits") label = label.Transition(Microsoft.UI.Reactor.Animation.Transition.Fade, Microsoft.UI.Reactor.Animation.Curve.Linear(2500));
                    return name == "OnDragStart cleared" && changed ? label : label.OnDragStart(() => new IxToken("x"), onEnd: ended.Add);
                }
                Element Body() => VStack(12,
                    Keep("ancestor") ? VStack(Keep("source") ? Source() : null).AutomationId("ixancestor") : null,
                    Label("trigger").AutomationId("ixtrigger").Width(200).Height(90).BackgroundColor(MColors.Yellow)
                        .OnDragEnter(_ => { if (name is not ("cancel" or "the drop unmounts the source")) Change(); }),
                    Label("drop here").AutomationId("ixdrop").Width(200).Height(90).BackgroundColor(MColors.LightGreen)
                        .OnDrop<LabelElement, IxToken>(_ => { trace.Add("dropped"); if (name == "the drop unmounts the source") Change(); }),
                    Label("blank").AutomationId("ixblank").Width(200).Height(90)).Padding(20);
                Element Tree() => name switch
                {
                    "page replaced" => changed ? Page("other", Label("another page")) : Page("lease", Body()),
                    "page popped" => NavigationStack(changed ? [Page("root", Label("root page"))] : [Page("root", Label("root page")), Page("pushed", Body())]),
                    _ => Body(),
                };
                c.Unmount(keepWindowPage: true);
                c.Show(Tree(), MauiHandlers.CreateRegistry());
                var source = await Loaded<IView>(c, "ixsrc");
                sourceView = (View)source;
                await c.Settle(600);
                var terminals = DragSessions.Terminals;
                invalid.Clear();
                var to = name == "cancel" ? DesktopPlatform.Frame(c.ById<IView>("ixblank")).Center : DesktopPlatform.Frame(c.ById<IView>("ixdrop")).Center;
                await IxDragTo(source, DesktopPlatform.Frame(source).Center, to);
                await IxUntil(() => DragSessions.Terminals > terminals, 25000);
                await c.Settle(600);
                var released = changed && name is not ("OnDragStart cleared" or "cancel");
                var stillMounted = name is "OnDragStart cleared" or "cancel";
                var handlerAfter = sourceView.Handler is not null;
                var policySet = sourceView.IsSet(HandlerProperties.DisconnectPolicyProperty);
                log.Add($"{name}: terminals {DragSessions.Terminals - terminals}; onEnd [{string.Join(", ", ended)}]; [{string.Join("; ", trace)}]; "
                    + $"after the terminal: handler {(handlerAfter ? "connected" : "disconnected")}, policy set {policySet}; recognizers {sourceView.GestureRecognizers.Count}; IOE {invalid.Count}");
                void Expect(bool ok, string what) { if (!ok) failures.Add($"{name}: {what}"); }
                Expect(DragSessions.Terminals - terminals == 1, "exactly one terminal");
                Expect(invalid.Count == 0, "no InvalidOperationException from MAUI's enumeration");
                Expect(!policySet, "the disconnect policy restored");
                Expect(DragSessions.Active.Count == 0, "no session left");
                if (name != "cancel" && name != "the drop unmounts the source") Expect(changed, "the change ran mid-session (positive control)");
                if (released && name != "source exits")
                {
                    if (name != "the drop unmounts the source") Expect(connectedDuring == true, "the source's handler stays connected during the session");
                    Expect(!handlerAfter, "the source's handler is disconnected after the terminal");
                    Expect(ended.Count == 0, "no onEnd for an unmounted source");
                }
                if (name == "source exits")
                {
                    await c.Settle(2600);
                    Expect(sourceView.Handler is null, "the exiting source is disconnected once both claims ended");
                    Expect(ended.Count == 0, "no onEnd for an exiting source");
                }
                if (name == "the drop unmounts the source")
                {
                    // H5 (review of #25): the case is the released path only if the drop happened and removed the source.
                    Expect(trace.Contains("dropped"), "the drop happened (positive control)");
                    Expect(changed, "the drop's render ran");
                    Expect(sourceView.Parent is null, "the drop's render removed the source");
                }
                if (stillMounted) Expect(handlerAfter, "a source that stays is still connected");
                if (name == "OnDragStart cleared") Expect(sourceView.GestureRecognizers.Count == 0 && ended.Count == 0, "the recognizer removed at the terminal, and no onEnd (no longer declared)");
                if (name == "cancel") Expect(ended is [{ WasCancelled: true }], "a cancel ends with onEnd cancelled");
            }
            Check(failures.Count == 0, string.Join("\n", failures));
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= OnFirstChance;
            A11yDump("Interaction_DragDrop_Lease", log);
        }
    }

    // ── Recycle_Interaction (R4) ───────────────────────────────────────────

    private static async Task IxRecycle(FixtureContext c)
    {
        var log = new List<string>();
        var calls = new List<string>();
        var ended = new List<string>();
        try
        {
            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst) throw new SkipException("no pan, pinch or drag driver on Mac Catalyst");
            var windows = DeviceInfo.Platform == DevicePlatform.WinUI;
            if (!DesktopPlatform.HostInput && !windows) throw new SkipException(DesktopPlatform.NoHostInput);
            var android = DeviceInfo.Platform == DevicePlatform.Android;
            var items = Enumerable.Range(0, 40).Select(i => i == 0 ? "A" : $"I{i}").ToArray();
            var shown = items;
            // Mid-sequence the list is scrolled far from the fixture: the touched cell is recycled and rebound to another item.
            var rebound = false;
            var trigger = "pan";
            CollectionView? list = null;
            IView? touched = null;
            void Rebind(string from)
            {
                if (rebound || from != trigger) return;
                rebound = true;
                // Windows: WinUI's list doesn't scroll a cell away under an OLE drag (the drag case kept 'row A' through five
                // scrolls), so the drag's rebind replaces the item in place too: the same cell shows another item.
                if (from == "cell target" || (windows && from == "drag"))
                {
                    // The cell stays under the pointer and shows another item: the first item replaced in place.
                    c.Window.Dispatcher.Dispatch(async () =>
                    {
                        shown = ["Z", .. items.Skip(1)];
                        c.Render(Tree());
                        await Task.Delay(150);
                        if ((touched as CLabel)?.Text is { } text && text != "row A") calls.Add("rebound");
                    });
                    return;
                }
                // Far, then elsewhere: the platform keeps a few detached cells unbound before it rebinds them.
                c.Window.Dispatcher.Dispatch(async () =>
                {
                    foreach (var index in new[] { 30, 12, 36, 20, 39 })
                    {
                        list?.ScrollTo(index, position: ScrollToPosition.Start, animate: false);
                        await Task.Delay(120);
                        if ((touched as CLabel)?.Text is { } text && text != "row A")
                        {
                            calls.Add("rebound");
                            break;
                        }
                    }
                });
            }
            Element Row(string id) => Label($"row {id}").AutomationId(id == "A" ? "ixrow0" : $"ixrow-{id}").Height(android ? 280 : 160).BackgroundColor(MColors.LightBlue)
                .OnPan(g => { calls.Add($"{id} pan {g.Phase}"); Rebind("pan"); }, onEnded: _ => calls.Add($"{id} pan end"))
                .OnPointerPressed((_, _) => calls.Add($"{id} pressed")).OnPointerMoved((_, _) => calls.Add($"{id} moved"))
                .OnPointerReleased((_, _) => calls.Add($"{id} released"))
                .OnPinch(g => { calls.Add($"{id} pinch {g.Phase}"); Rebind("pinch"); }, onEnded: _ => calls.Add($"{id} pinch end"))
                .OnDragStart(() => new IxToken(id), onEnd: e => ended.Add($"{id} {e}"))
                .OnDragEnter(_ => { calls.Add($"{id} enter"); if (id == "A") Rebind("cell target"); })
                .OnDrop<LabelElement, IxToken>(t => calls.Add($"{id} drop {t}"));
            object? targetDropped = null;
            Element Tree() => Grid("*,Auto", "*",
                (CollectionView(shown, i => i, Row) with { ReuseItemTrees = true }).AutomationId("ixlist"),
                HStack(Label("target").AutomationId("ixtarget").Width(200).Height(90).BackgroundColor(MColors.LightGreen)
                        .OnDragEnter(_ => Rebind("drag")).OnDrop<LabelElement, IxToken>(t => targetDropped = t),
                    Label("outside source").AutomationId("ixoutside").Width(200).Height(90).BackgroundColor(MColors.Yellow)
                        .OnDragStart(() => new IxToken("outside"), onEnd: e => ended.Add($"outside {e}"))).Grid(1, 0)).AutomationId("ixroot");
            async Task<IView> Mount(string on)
            {
                rebound = false;
                trigger = on;
                shown = items;
                calls.Clear();
                ended.Clear();
                c.Unmount(keepWindowPage: true);
                c.Show(Tree(), MauiHandlers.CreateRegistry());
                var row = await Loaded<IView>(c, "ixrow0");
                touched = row;
                list = c.ById<CollectionView>("ixlist");
                await c.Settle(600);
                return row;
            }
            string RowText(IView row) => (row as CLabel)?.Text ?? "?";

            // A pan open across the rebind: nothing reaches the item the cell shows next, and A's stop.
            var row = await Mount("pan");
            if (android) await A11yPlatform.SyntheticDrag(c.Window, row, 150, 0, 20, 30);
#if WINDOWS
            else if (windows) await WinIx.Drag(row, DesktopPlatform.Frame(row).Center, new Point(DesktopPlatform.Frame(row).Center.X + 150, DesktopPlatform.Frame(row).Center.Y), 30, 40);
#endif
            else A11yPlatform.HostDrag(row, 150, 1200);
            await c.Settle(android || windows ? 1500 : 4000);
            var now = RowText(row);
            log.Add($"pan across a rebind: A's native now shows '{now}'; [{string.Join(", ", calls)}]");
            Check(rebound && now != "row A", $"the touched cell was recycled and rebound to another item (positive control; it shows '{now}')");
            Check(calls.Any(x => x.StartsWith("A pan", StringComparison.Ordinal)), "A's pan began (positive control)");
            var other = now.Replace("row ", "", StringComparison.Ordinal);
            Check(!calls.Any(x => x.StartsWith(other + " ", StringComparison.Ordinal)), $"no callback reaches {other}, which the cell shows now");
            var aAfter = calls.SkipWhile(x => x != "rebound").Skip(1).Where(x => x.StartsWith("A ", StringComparison.Ordinal)).ToList();
            log.Add($"A's callbacks after the rebind was seen: [{string.Join(", ", aAfter)}]");
            Check(calls.Contains("rebound") && aAfter.Count == 0, "no callback reaches A once its cell was rebound");
            Check(!calls.Contains("A pan end"), "A's pan is retired, not ended: no onEnded");

            // A drag from A whose cell is rebound before the drop: the target gets A's payload, and no onEnd (A's owner changed).
            row = await Mount("drag");
            targetDropped = null;
            await IxDragTo(row, DesktopPlatform.Frame(row).Center, DesktopPlatform.Frame(c.ById<IView>("ixtarget")).Center);
            await IxUntil(() => DragSessions.Active.Count == 0 && targetDropped is not null, 20000);
            await c.Settle(800);
            now = RowText(row);
            log.Add($"drag from a rebound cell: A's native now shows '{now}'; dropped {targetDropped}; onEnd [{string.Join(", ", ended)}]");
            Check(rebound && now != "row A", $"the cell was rebound during the drag (positive control; it shows '{now}')");
            Check(targetDropped?.ToString() == "A", "the target receives A's pinned payload");
            Check(ended.Count == 0, "no onEnd reaches A or the item the cell shows now");

            // A drop target cell rebound mid-visit: the item it shows next takes no drop, and the source's drag ends cancelled.
            row = await Mount("cell target");
            var outside = c.ById<IView>("ixoutside");
            await IxDragTo(outside, DesktopPlatform.Frame(outside).Center, DesktopPlatform.Frame(row).Center);
            await IxUntil(() => DragSessions.Active.Count == 0 && ended.Count > 0, 20000);
            await c.Settle(800);
            now = RowText(row);
            log.Add($"a target cell rebound mid-visit: it shows '{now}'; [{string.Join(", ", calls)}]; onEnd [{string.Join(", ", ended)}]");
            Check(calls.Contains("A enter"), "the visit entered A (positive control)");
            if (!calls.Contains("rebound"))
            {
                // The platform showed the new item in another cell (iOS reloads into a dequeued cell): A's native wasn't
                // rebound under the pointer, so the new item's visit is a fresh one. The headless
                // ADropTargetReboundMidVisit… pins the rule; on this device the case can't be driven.
                Console.WriteLine($"# INCONCLUSIVE Interaction_Recycle: the target's item went to another cell, not A's native ({now})");
            }
            else
            {
                Check(!calls.Any(x => x.Contains(" drop ", StringComparison.Ordinal)), "no item's OnDrop runs on the rebound cell: the visit is stale");
                Check(ended is [var only] && only.Contains("WasCancelled = True", StringComparison.Ordinal), "the source's drag ends cancelled");
            }

            // Android: a pinch open across a rebind (in process; Apple's XCUITest pinch is atomic, so it isn't driven there).
            if (android)
            {
                row = await Mount("pinch");
                var how = await DesktopPlatform.AndroidPinch(c.Window, DesktopPlatform.Frame(row).Center, 200, 360, 30, 30, vertical: false);
                await c.Settle(1500);
                now = RowText(row);
                var other2 = now.Replace("row ", "", StringComparison.Ordinal);
                var aPinchAfter = calls.SkipWhile(x => x != "rebound").Skip(1).Where(x => x.StartsWith("A ", StringComparison.Ordinal)).ToList();
                log.Add($"pinch across a rebind ({how}): it shows '{now}'; [{string.Join(", ", calls)}]");
                Check(rebound && now != "row A" && calls.Any(x => x.StartsWith("A pinch", StringComparison.Ordinal)), $"A's pinch began and the cell was rebound (positive control; it shows '{now}')");
                Check(aPinchAfter.Count == 0 && !calls.Any(x => x.StartsWith(other2 + " ", StringComparison.Ordinal)), "nothing reaches A after the rebind, or the item the cell shows now");
            }
        }
        finally
        {
            A11yDump("Interaction_Recycle", log);
        }
    }

    // ── DropTarget_Roots (review of #25, V5) ───────────────────────────────

    private static async Task IxDropTargetRoots(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
#if !ANDROID
            throw new SkipException("Android's window-root end-of-drag observer only");
#else
            var port = InteractionPort.Current;
            c.Show(VStack(Label("target").AutomationId("ixroots").Width(200).Height(80).OnDrop(_ => { })).Padding(20), MauiHandlers.CreateRegistry());
            var target = (View)await Loaded<IView>(c, "ixroots");
            await c.Settle(400);
            var stack = (Layout)target.Parent;
            static string Root(View v) => (v.Handler?.PlatformView as Android.Views.View) is { IsAttachedToWindow: true } p ? $"{p.RootView?.GetType().Name}#{p.RootView?.GetHashCode()}" : "detached";
            log.Add($"mounted: root {Root(target)}, tracked {port.HasRootDragTracker(target)}");
            Check(port.HasRootDragTracker(target) == true, "the target's window root has the tracker once it is attached");

            // Detached, then attached to another window (a modal is its own window on Android).
            var modal = new ContentPage { Title = "roots", Content = new VerticalStackLayout { new Label { Text = "plain" } } };
            await c.Window.Navigation.PushModalAsync(modal, false);
            await c.WaitFor(() => modal.IsLoaded, "the modal");
            await c.Settle(400);
            var plain = (View)((VerticalStackLayout)modal.Content)[0];
            log.Add($"modal: root {Root(plain)}, tracked {port.HasRootDragTracker(plain)}");
            Check(port.HasRootDragTracker(plain) == false, "a window with no drop target has no tracker (positive control)");
            stack.Remove(target);
            await c.Settle(300);
            log.Add($"detached: {Root(target)}");
            ((VerticalStackLayout)modal.Content).Add(target);
            await c.Settle(500);
            log.Add($"moved to the modal: root {Root(target)}, tracked {port.HasRootDragTracker(target)}");
            Check(port.HasRootDragTracker(target) == true, "moved to another window, the target's new root has the tracker");

            // And back to the first window.
            ((VerticalStackLayout)modal.Content).Remove(target);
            await c.Window.Navigation.PopModalAsync(false);
            await c.Settle(400);
            stack.Add(target);
            await c.Settle(500);
            log.Add($"back: root {Root(target)}, tracked {port.HasRootDragTracker(target)}");
            Check(port.HasRootDragTracker(target) == true, "reattached to the first window, its root has the tracker");
#endif
        }
        finally
        {
            A11yDump("Interaction_DropTarget_Roots", log);
        }
    }

    // ── Interaction_Matrix (§3.3.7) ────────────────────────────────────────

    private static async Task IxMatrix(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
            var windows = DeviceInfo.Platform == DevicePlatform.WinUI;
            if (!DesktopPlatform.HostInput && DeviceInfo.Platform != DevicePlatform.MacCatalyst && !windows) throw new SkipException(DesktopPlatform.NoHostInput);
            var mac = DeviceInfo.Platform == DevicePlatform.MacCatalyst;
            async Task Tap(IView view, Point at)
            {
                if (mac)
                {
                    DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightDown, at);
                    await Task.Delay(80);
                    DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightUp, at);
                }
#if WINDOWS
                else if (windows)
                {
                    // Spec 908 WI3: a real click by SendInput; a disabled or covered view may leave it unanswered.
                    await WinIx.Click(view, at);
                    await c.Settle(400);
                    return;
                }
#endif
                else DesktopPlatform.HostTap(view, at);
                await c.Settle(1200);
            }
            async Task PanDrag(IView view, double dx, int moveMs)
            {
#if WINDOWS
                if (windows)
                {
                    var from = DesktopPlatform.Frame(view).Center;
                    await WinIx.Drag(view, from, new Point(from.X + dx, from.Y), 20, moveMs / 20);
                    return;
                }
#endif
                A11yPlatform.HostDrag(view, dx, moveMs);
                await Task.CompletedTask;
            }
            // A tap that must land (a positive control): one that reached nothing is the driver's (a late or lost
            // touch), retried with its reason logged, never an assertion retried.
            async Task TapUntil(IView view, Func<Point> at, Func<bool> landed, string what)
            {
                for (var attempt = 1; ; attempt++)
                {
                    await Tap(view, at());
                    if (landed() || attempt == 3) return;
                    log.Add($"RETRY {what}: the host's tap {attempt} reached nothing (the driver's)");
                }
            }

            // 1. Inherited disabled through a mixed bridge: a disabled direct layout, a Controls child with pointer, pan and a drag source.
            var enabled = false;
            Element Disabled() => VStack(
                Label("child").AutomationId("ixchild").Width(220).Height(100).BackgroundColor(MColors.LightBlue)
                    .OnPointerPressed((_, _) => events.Add("child pressed")).OnPan(_ => events.Add("child pan"))
                    .OnDragStart(() => new IxToken("x"), onEnd: _ => events.Add("child end"))).IsEnabled(enabled).Padding(20);
            c.Show(Disabled(), DirectHandlers.CreateRegistry());
            var child = await Loaded<IView>(c, "ixchild");
            await c.Settle(500);
            events.Clear();
            await Tap(child, DesktopPlatform.Frame(child).Center);
            var nativeDisabled = IxNativeDisabled(child);
            log.Add($"disabled layout: a tap → [{string.Join(", ", events)}]; native reads disabled {nativeDisabled}; {DesktopPlatform.Attached(child)}");
            if (!mac)
            {
                var terminals = DragSessions.Terminals;
                await PanDrag(child, 120, 600);
                await c.Settle(2500);
                await IxDragTo(child, DesktopPlatform.Frame(child).Center, new Point(DesktopPlatform.Frame(child).Center.X, DesktopPlatform.Frame(child).Bottom + 150));
                await c.Settle(5000);
                log.Add($"disabled layout: a drag and a long-press drag → [{string.Join(", ", events)}]; sessions {DragSessions.Terminals - terminals}");
                Check(DragSessions.Terminals == terminals && DragSessions.Active.Count == 0, "a disabled ancestor: no drag session starts");
            }
            Check(events.Count == 0, "a disabled ancestor: real input raises nothing");
            Check(nativeDisabled, "the native reads disabled");
            enabled = true;
            c.Render(Disabled());
            await c.Drain();
            await c.Settle(500);
            await TapUntil(child, () => DesktopPlatform.Frame(child).Center, () => events.Contains("child pressed"), "re-enabled");
            log.Add($"re-enabled: a tap → [{string.Join(", ", events)}]");
            Check(events.Contains("child pressed"), "re-enabled, the same input works (positive control)");
            if (!mac)
            {
                // The disabled case's drag and pan, re-enabled: the same drivers reach the recognizers (positive controls).
                events.Clear();
                await PanDrag(child, 120, 600);
                await c.Settle(2500);
                var terminals = DragSessions.Terminals;
                await IxDragTo(child, DesktopPlatform.Frame(child).Center, new Point(DesktopPlatform.Frame(child).Center.X, DesktopPlatform.Frame(child).Bottom + 150));
                await IxUntil(() => DragSessions.Terminals > terminals, 20000);
                await c.Settle(800);
                log.Add($"re-enabled: a drag and a long-press drag → [{string.Join(", ", events)}]; sessions {DragSessions.Terminals - terminals}");
                Check(events.Contains("child pan"), "re-enabled, the same drag pans (positive control)");
                Check(DragSessions.Terminals > terminals, "re-enabled, the same long-press drag starts a session (positive control)");
            }

            // 2. InputTransparent on the view, then on its direct parent: the view beneath takes the tap.
            foreach (var on in new[] { "view", "parent" })
            {
                events.Clear();
                var top = Label("top").AutomationId("ixtop").Width(220).Height(100).BackgroundColor(MColors.Yellow.WithAlpha(0.6f))
                    .OnPointerPressed((_, _) => events.Add("top pressed"));
                c.Unmount(keepWindowPage: true);
                c.Show(Grid("Auto", "Auto",
                    Label("below").AutomationId("ixbelow").Width(220).Height(100).BackgroundColor(MColors.LightGreen)
                        .OnPointerPressed((_, _) => events.Add("below pressed")),
                    on == "view" ? top.InputTransparent(true) : Grid("Auto", "Auto", top).InputTransparent(true)).Padding(20), MauiHandlers.CreateRegistry());
                var below = await Loaded<IView>(c, "ixbelow");
                await c.Settle(500);
                await Tap(below, DesktopPlatform.Frame(below).Center);
                log.Add($"InputTransparent on the {on}: [{string.Join(", ", events)}]");
                var beneath = events.Contains("below pressed") && !events.Contains("top pressed");
                if (!beneath && DeviceInfo.Platform == DevicePlatform.WinUI && MauiBefore(11, 0, 10))
                {
                    // MAUI 11.0.0 on Windows makes only the platform view transparent, not the WrapperView a background puts
                    // around it (fixed upstream in 11.0.10, ViewHandler.MapInputTransparentToContainer). The oracle is then
                    // parity with plain MAUI's same tree: Reactor adds no interception of its own.
                    var plain = await PlainMauiTransparency(c, Tap, on);
                    log.Add($"KNOWN MAUI 11.0.0 (InputTransparent misses the container on Windows): plain MAUI's same tree [{plain}]");
                    // Review T1's positive control: the tap reached a view (the bug's, the top one), so equal outcomes aren't
                    // two lost clicks.
                    Check(plain.Contains("top pressed", StringComparison.Ordinal), $"InputTransparent on the {on}: plain MAUI's tap reached its top view, the 11.0.0 bug (positive control; got [{plain}])");
                    Check(plain == string.Join(", ", events), $"InputTransparent on the {on}: Reactor's outcome equals plain MAUI's ({plain})");
                    continue;
                }
                Check(beneath, $"InputTransparent on the {on}: the view beneath takes the input");
            }

            // 3. Direct ↔ Controls replacement: the recognizers are on the new native, none on the old.
            var interactive = true;
            Element Swap() => VStack(interactive
                ? Label("swap").AutomationId("ixswap").Width(220).Height(80).OnPointerPressed((_, _) => events.Add("swap pressed"))
                : Label("swap").AutomationId("ixswap").Width(220).Height(80)).Padding(20);
            c.Unmount(keepWindowPage: true);
            c.Show(Swap(), DirectHandlers.CreateRegistry());
            var controls = await Loaded<IView>(c, "ixswap");
            await c.Settle(400);
            var withRecognizer = DesktopPlatform.Attached(controls);
            var oldNative = A11yPlatform.Outer(controls);
            interactive = false;
            c.Render(Swap());
            await c.Drain();
            await c.Settle(400);
            var direct = c.ById<IView>("ixswap");
            log.Add($"replacement: Controls {controls.GetType().Name} [{withRecognizer}] → {direct.GetType().Name} [{DesktopPlatform.Attached(direct)}]; old after release [{DesktopPlatform.Attached(controls)}]");
            Check(!ReferenceEquals(controls, direct) && direct is DirectView, "the modifier's removal renders the direct view again");
            var leftOnOld = IxNativeRecognizers(oldNative);
            log.Add($"the old native's recognizers after the replacement: [{leftOnOld}]");
            Check(!leftOnOld.Contains("Hover", StringComparison.Ordinal) && !leftOnOld.Contains("CustomPress", StringComparison.Ordinal) && controls.Handler is null,
                "nothing of Reactor's is left live on the old native");
            // And back: the new Controls native carries the recognizer, and real input reaches it (falsifiable on Android
            // too, where no recognizer list can be read natively).
            interactive = true;
            c.Render(Swap());
            await c.Drain();
            await c.Settle(500);
            var again = c.ById<IView>("ixswap");
            events.Clear();
            await Tap(again, DesktopPlatform.Frame(again).Center);
            log.Add($"replacement back: {again.GetType().Name} [{DesktopPlatform.Attached(again)}] recognizers {(again as View)?.GestureRecognizers.Count}; a tap → [{string.Join(", ", events)}]");
            Check(again is View { GestureRecognizers.Count: > 0 } && !ReferenceEquals(again, direct), "the new Controls native has the pointer recognizer");
            Check(events.Contains("swap pressed"), "real input on the new native reaches the element");

            // 4. Animated transforms: a real tap mid-tween reports the view-local point under it. The oracle is the tap's
            // window point mapped through the presented frame sampled in the handler, at the instant the press is
            // delivered, so the tween's progress between the driver reading the frame and the touch landing doesn't
            // matter; the element is a 200 × 100 view, so the frame's size is its scale. The frame is the tween view's own,
            // never the sender's: a wrong sender (the mutant this exists for) mustn't move the expected point too.
            events.Clear();
            Point? at = null;
            View? tweenView = null;
            object? sender = null;
            Rect? delivered = null;
            var transform = "";
            c.Unmount(keepWindowPage: true);
            c.Show(VStack(Label("tween").AutomationId("ixtween").Width(200).Height(100).BackgroundColor(MColors.LightBlue)
                .OnPointerPressed((s, e) =>
                {
                    at = IxAt(e, s);
                    sender = s;
                    var v = tweenView!;
                    delivered = DesktopPlatform.Frame(v);
                    transform = $"translation {v.TranslationX:0.#},{v.TranslationY:0.#} scale {v.Scale:0.###}";
                    events.Add("tween pressed");
                })).Padding(40), MauiHandlers.CreateRegistry());
            var tween = tweenView = (View)await Loaded<IView>(c, "ixtween");
            await c.Settle(400);
            var animation = Task.WhenAll(tween.TranslateToAsync(80, 40, 7500), tween.ScaleToAsync(1.5, 7500));
            await Task.Delay(2700);
            var tapAt = default(Point);
            await TapUntil(tween, () => tapAt = DesktopPlatform.Frame(tween).Center, () => events.Contains("tween pressed"), "mid-tween");
            await animation;
            Check(delivered is { } d0 && d0.Width > 200 * 1.05, $"the press was delivered on a transformed view, so the oracle discriminates ({transform})");
            var f = delivered!.Value;
            var expected = new Point((tapAt.X - f.X) * 200 / f.Width, (tapAt.Y - f.Y) * 100 / f.Height);
            log.Add($"mid-tween tap at {IxP(tapAt)}: delivered on {transform}, presented {IxP(f.Location)} {f.Width:0.#}×{f.Height:0.#}; "
                + $"reported {(at is { } a ? IxP(a) : "none")}, the point under the tap {IxP(expected)}; sender {(ReferenceEquals(sender, tween) ? "the view" : sender?.GetType().Name)}");
            IxNear(expected, at, "the view-local point under a tap on a translated and scaled view", 3);

            // 5. Ghosts: input on an exiting view's presented frame raises nothing.
            events.Clear();
            var show = true;
            Element Ghost() => VStack(show
                ? Label("ghost").AutomationId("ixghost").Width(220).Height(100).BackgroundColor(MColors.Pink)
                    .Transition(Microsoft.UI.Reactor.Animation.Transition.Fade, Microsoft.UI.Reactor.Animation.Curve.Linear(4000))
                    .OnPointerPressed((_, _) => events.Add("ghost pressed")).OnDragStart(() => new IxToken("g"), onEnd: _ => events.Add("ghost end"))
                : null).Padding(20);
            c.Unmount(keepWindowPage: true);
            c.Show(Ghost(), MauiHandlers.CreateRegistry());
            var ghost = await Loaded<IView>(c, "ixghost");
            await c.Settle(400);
            await Tap(ghost, DesktopPlatform.Frame(ghost).Center);
            Check(events.Contains("ghost pressed"), "before the exit, a tap reaches the view (positive control)");
            events.Clear();
            show = false;
            c.Render(Ghost());
            await c.Drain();
            await c.Settle(300);
            await Tap(ghost, DesktopPlatform.Frame(ghost).Center);
            log.Add($"ghost: a tap during the exit → [{string.Join(", ", events)}]");
            Check(events.Count == 0, "a tap on a ghost raises nothing");
            if (mac) PendingManual("Interaction_Matrix: primary-pointer input (hover, click, drag) on the Mac");
        }
        finally
        {
            A11yDump("Interaction_Matrix", log);
        }
    }

    private static string IxNativeRecognizers(object? native)
    {
#if IOS || MACCATALYST
        return native is UIKit.UIView v ? string.Join(",", (v.GestureRecognizers ?? []).Select(r => r.GetType().Name).Concat(v.Interactions.Select(i => i.GetType().Name))) : "-";
#else
        return native?.GetType().Name ?? "-";
#endif
    }

    private static bool MauiBefore(int major, int minor, int patch)
    {
        var info = typeof(Microsoft.Maui.Handlers.ViewHandler).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "";
        var core = info.Split('+', '-')[0];
        return Version.TryParse(core, out var version) && version < new Version(major, minor, patch);
    }

    /// <summary>Plain MAUI's tree for Interaction_Matrix's InputTransparent case: a tap on the view beneath, what pressed.</summary>
    private static async Task<string> PlainMauiTransparency(FixtureContext c, Func<IView, Point, Task> tap, string on)
    {
        var events = new List<string>();
        CLabel Make(string text, Color color, bool transparent)
        {
            var label = new CLabel { Text = text, WidthRequest = 220, HeightRequest = 100, BackgroundColor = color, InputTransparent = transparent };
            var pointer = new PointerGestureRecognizer();
            pointer.PointerPressed += (_, _) => events.Add($"{text} pressed");
            label.GestureRecognizers.Add(pointer);
            return label;
        }
        var below = Make("below", MColors.LightGreen, false);
        var top = Make("top", MColors.Yellow.WithAlpha(0.6f), on == "view");
        View upper = on == "view" ? top : new Grid { InputTransparent = true, Children = { top } };
        c.Unmount(keepWindowPage: true);
        c.ShowNative(new Grid { Padding = 20, Children = { below, upper } });
        await c.WaitFor(() => below.Handler?.PlatformView is not null, "plain MAUI's labels");
        await c.Settle(500);
        await tap(below, DesktopPlatform.Frame(below).Center);
        return string.Join(", ", events);
    }

    private static bool IxNativeDisabled(IView view)
    {
#if IOS || MACCATALYST
        for (var v = A11yPlatform.Outer(view) as UIKit.UIView; v is not null; v = v.Superview)
            if (!v.UserInteractionEnabled || (v is UIKit.UIControl { Enabled: false })) return true;
        return false;
#elif ANDROID
        return A11yPlatform.Outer(view) is Android.Views.View { Enabled: false };
#elif WINDOWS
        // A disabled MAUI view on WinUI: a disabled control, or an element MAUI took out of hit testing, up the tree.
        for (var v = A11yPlatform.Outer(view) as Microsoft.UI.Xaml.DependencyObject; v is not null; v = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(v))
            if (v is Microsoft.UI.Xaml.Controls.Control { IsEnabled: false } || v is Microsoft.UI.Xaml.UIElement { IsHitTestVisible: false }) return true;
        // A TextBlock or a panel has no enabled state on WinUI: the view MAUI reads disabled is gated by Reactor (WI3).
        return view is View { IsEnabled: false } && Microsoft.UI.Reactor.Maui.Handlers.Interaction.InputDisabled((View)view);
#else
        return false;
#endif
    }

    // ── Gestures_Census (§3.5) ─────────────────────────────────────────────

    private static async Task IxCensus(FixtureContext c, string registry)
    {
        var log = new List<string>();
        var failures = new List<string>();
        try
        {
            var kinds = new (string Name, Func<LabelElement, LabelElement> Add)[]
            {
                ("pointer", e => e.OnPointerEntered((_, _) => { }).OnPointerPressed((_, _) => { })),
                ("pinch", e => e.OnPinch(_ => { })),
                ("pan", e => e.OnPan(_ => { }, minimumDistance: 4)),
                ("drag", e => e.OnDragStart(() => 1)),
                ("drop", e => e.OnDrop(_ => { })),
            };
            string[] reactorNative = ["UIHoverGestureRecognizer", "CustomPressGestureRecognizer", "UIPanGestureRecognizer", "UIPinchGestureRecognizer",
                "UIDragInteraction", "UIDropInteraction", "FakeRightClickPointerInteraction"];
            foreach (var (name, add) in kinds)
            {
                var on = false;
                Element Tree() => VStack(Label("anchor"), (on ? add(Label("subject")) : Label("subject")).AutomationId("ixsub").Width(200).Height(60)
                    .Set<LabelElement, CLabel>(_ => { })).Padding(20);
                c.Unmount(keepWindowPage: true);
                // Set keeps a Controls view on both registries, so the same native carries the modifier and its clearing.
                c.Show(Tree(), IxRegistry(registry));
                var view = await Loaded<IView>(c, "ixsub");
                await c.Settle(400);
                var initial = DesktopPlatform.Attached(view);
                on = true;
                c.Render(Tree());
                await c.Drain();
                await c.Settle(400);
                Check(ReferenceEquals(view, c.ById<IView>("ixsub")), "the same native carries the modifier");
                var before = DesktopPlatform.Attached(view);
                var recognizersOn = ((View)view).GestureRecognizers.Count;
                on = false;
                c.Render(Tree());
                await c.Drain();
                await c.Settle(400);
                var after = DesktopPlatform.Attached(view);
                log.Add($"{name}: initial [{initial}]\n      with [{before}]\n      cleared [{after}]");
                // UIKit's own feedback generator stays after a context-menu interaction (MAUI's right-click one) is removed:
                // an interaction with no recognizer, which UIKit leaves on any view; not MAUI's or Reactor's.
                static string WithoutUIKitResidue(string s) => s.Replace(",_UIClickPresentationFeedbackGenerator", "").Replace("_UIClickPresentationFeedbackGenerator", "");
                if (WithoutUIKitResidue(after) != WithoutUIKitResidue(initial)) failures.Add($"{name}: cleared [{after}] differs from the initial [{initial}]");
#if IOS || MACCATALYST
                if (!reactorNative.Any(before.Contains)) failures.Add($"{name}: no native recognizer or interaction attached");
                var left = reactorNative.Where(after.Contains).ToList();
                if (left.Count > 0) failures.Add($"{name}: left after clearing: {string.Join(", ", left)}");
#elif ANDROID
                if (recognizersOn == 0) failures.Add($"{name}: no recognizer with the modifier on (positive control)");
                if (((View)view).GestureRecognizers.Count != 0) failures.Add($"{name}: recognizers left");
#endif
            }
            Check(failures.Count == 0, string.Join("\n", failures));
        }
        finally
        {
            A11yDump($"Interaction_Gestures_Census [{registry}]", log);
        }
    }
}

#if WINDOWS
/// <summary>Diagnostics (maui/diag-flakes-2): a pinch target's WinUI pointer and manipulation events and MAUI's pinch statuses, timed on WinTouch's clock.</summary>
internal sealed class PinchTrace : IDisposable
{
    private readonly List<string> _events = [];
    private readonly List<Action> _undo = [];
    private readonly PinchGestureRecognizer? _pinch;
    private readonly EventHandler<PinchGestureUpdatedEventArgs>? _onPinch;
    private string T => $"{WinTouch.DiagClock.Elapsed.TotalMilliseconds:0}";

    public PinchTrace(IView view, PinchGestureRecognizer? pinch)
    {
        var platform = view.Handler?.PlatformView as Microsoft.UI.Xaml.UIElement;
        var container = (view.Handler as IViewHandler)?.ContainerView as Microsoft.UI.Xaml.UIElement;
        var root = platform?.XamlRoot?.Content as Microsoft.UI.Xaml.UIElement;
        Watch("p", platform);
        if (!ReferenceEquals(container, platform)) Watch("c", container);
        Watch("r", root);
        _pinch = pinch;
        if (pinch is not null)
        {
            _onPinch = (_, e) => { if (e.Status != GestureStatus.Running) _events.Add($"{T}:maui-{e.Status}"); };
            pinch.PinchUpdated += _onPinch;
        }
    }

    private void Watch(string tag, Microsoft.UI.Xaml.UIElement? e)
    {
        if (e is null) { _events.Add($"{tag}=null"); return; }
        _events.Add($"{tag}={e.GetType().Name}");
        void P(Microsoft.UI.Xaml.RoutedEvent ev, string name)
        {
            var h = new Microsoft.UI.Xaml.Input.PointerEventHandler((_, a) => _events.Add($"{T}:{tag}.{name}#{a.Pointer.PointerId}{(a.Handled ? "h" : "")}"));
            e.AddHandler(ev, h, true);
            _undo.Add(() => e.RemoveHandler(ev, h));
        }
        P(Microsoft.UI.Xaml.UIElement.PointerPressedEvent, "Pressed");
        P(Microsoft.UI.Xaml.UIElement.PointerReleasedEvent, "Released");
        P(Microsoft.UI.Xaml.UIElement.PointerCanceledEvent, "Canceled");
        P(Microsoft.UI.Xaml.UIElement.PointerCaptureLostEvent, "CaptureLost");
        P(Microsoft.UI.Xaml.UIElement.PointerExitedEvent, "Exited");
        var ms = new Microsoft.UI.Xaml.Input.ManipulationStartedEventHandler((_, a) => _events.Add($"{T}:{tag}.MStarted"));
        var mc = new Microsoft.UI.Xaml.Input.ManipulationCompletedEventHandler((_, a) => _events.Add($"{T}:{tag}.MCompleted{(a.IsInertial ? "-inertial" : "")}"));
        var mi = new Microsoft.UI.Xaml.Input.ManipulationInertiaStartingEventHandler((_, a) => _events.Add($"{T}:{tag}.MInertia"));
        e.AddHandler(Microsoft.UI.Xaml.UIElement.ManipulationStartedEvent, ms, true);
        e.AddHandler(Microsoft.UI.Xaml.UIElement.ManipulationCompletedEvent, mc, true);
        e.AddHandler(Microsoft.UI.Xaml.UIElement.ManipulationInertiaStartingEvent, mi, true);
        _undo.Add(() => { e.RemoveHandler(Microsoft.UI.Xaml.UIElement.ManipulationStartedEvent, ms); e.RemoveHandler(Microsoft.UI.Xaml.UIElement.ManipulationCompletedEvent, mc); e.RemoveHandler(Microsoft.UI.Xaml.UIElement.ManipulationInertiaStartingEvent, mi); });
    }

    public override string ToString() => string.Join(" ", _events);

    public void Dispose()
    {
        foreach (var u in _undo) u();
        if (_pinch is not null && _onPinch is not null) _pinch.PinchUpdated -= _onPinch;
    }
}
#endif
