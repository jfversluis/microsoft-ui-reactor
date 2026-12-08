using System.Diagnostics;
using Microsoft.Maui.Animations;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 905 §3.1 (4d-2): characterizations of MAUI's animation machinery on each platform, on plain Controls views and on
// Reactor's two registries through a prototype driver, before the animation engine is built. They log what they measure
// and assert only that each instrument works (each has a positive control). On demand: REACTOR_DEVICE_TEST_FILTER=Characterize_Anim.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> AnimationCharacterizationFixtures() =>
    [
        new("Characterize_Anim_C1_Rate", AnimRate, 120, OnDemand: true),
        new("Characterize_Anim_C2_Alignment", AnimAlignment, 60, OnDemand: true),
        .. new[] { "native", "controls", "direct" }.Select(v => new Fixture($"Characterize_Anim_C3_Start [{v}]", c => AnimStart(c, v), 120, OnDemand: true)),
        new("Characterize_Anim_C4_WriteDuringAppAnimation", AnimWriteDuring, 60, OnDemand: true),
        new("Characterize_Anim_C5_Cancellation", AnimCancellation, 90, OnDemand: true),
        new("Characterize_Anim_C6_Manager", AnimManager, 90, OnDemand: true),
        new("Characterize_Anim_C7_Direct", AnimDirect, 60, OnDemand: true),
        new("Characterize_Anim_C11_ReducedMotion", AnimReducedMotion, 120, OnDemand: true),
        new("Characterize_Anim_C12_Cost", AnimCost, 600, OnDemand: true),
        new("Characterize_Anim_C14_Exceptions", AnimExceptions, 60, OnDemand: true),
        new("Characterize_Anim_C15_Springs", AnimSprings, 90, OnDemand: true),
        new("Characterize_Anim_C17_Reentrancy", AnimReentrancy, 60, OnDemand: true),
        .. AnimationCharacterizationFixtures2(),
    ];

    private static ElementHandlerRegistry AnimRegistry(string variant) =>
        variant == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();

    private static MauiLabel AnimNativeLabel(string text, string id) =>
        new() { Text = text, BackgroundColor = MColors.CornflowerBlue, WidthRequest = 120, HeightRequest = 60, AutomationId = id };

    /// <summary>A plain Controls label in a stack, shown without Reactor, with a handler.</summary>
    private static async Task<MauiLabel> AnimNativeSubject(FixtureContext c, string id = "anim-subject")
    {
        var label = AnimNativeLabel("subject", id);
        c.ShowNative(new VerticalStackLayout { Spacing = 8, Padding = new Thickness(40), Children = { new MauiLabel { Text = "anchor" }, label } });
        await NativeLoaded(c, label);
        await c.Settle(250);
        return label;
    }

    private static TickerProbe AnimProbe(FixtureContext c, IView? view = null)
    {
        var manager = (view is null ? null : AnimPlatform.Manager(view)) ?? AnimPlatform.Manager(c.Window)
            ?? throw new CheckFailedException("no animation manager in the window's context");
        return new TickerProbe(manager);
    }

    private static void AnimDump(string title, List<string> log)
    {
        Note($"{title}:");
        foreach (var line in log) Note("    " + line);
        log.Clear();
    }

    private static string Stats(IEnumerable<double> values)
    {
        var list = values.Where(v => !double.IsNaN(v)).OrderBy(v => v).ToList();
        if (list.Count == 0) return "n=0";
        return $"n={list.Count} median {list[list.Count / 2]:0.###} p95 {list[(int)Math.Min(list.Count - 1, Math.Floor(list.Count * 0.95))]:0.###} max {list[^1]:0.###}";
    }

    /// <summary>
    /// C1: the display's real rate, a CADisplayLink's measured interval with the default and a raised preferred range, and
    /// MAUI's writes per display frame for FadeToAsync, TranslateToAsync and the driver at rate 16 and 1.
    /// </summary>
    private static async Task AnimRate(FixtureContext c)
    {
        var log = new List<string> { $"device: {DeviceInfo.Platform} {DeviceInfo.VersionString} {DeviceInfo.Model} ({DeviceInfo.DeviceType})", AnimPlatform.Display() };
        try
        {
            foreach (var fps in new float?[] { null, 120f })
            {
                using var s = new AnimSampler(() => [], () => 0, fps);
                await Task.Delay(1200);
                log.Add($"a sampler link alone (preferred {fps?.ToString() ?? "default"}): {s.FrameTimes.Count} callbacks in 1.2 s, median interval {s.MedianInterval(3):0.00} ms");
            }

            var label = await AnimNativeSubject(c);
            AnimMappers.Hook();
            using var probe = AnimProbe(c, label);
            log.Add($"ticker {probe.Ticker.GetType().FullName}, SystemEnabled {probe.Ticker.SystemEnabled}, MaxFps {probe.Ticker.MaxFps}, running at rest {probe.Ticker.IsRunning}");
            var control = 0;
            AnimMappers.Mapped = (v, k) => { if (ReferenceEquals(v, label) && k == "Opacity") control++; };
            label.Opacity = 0.9;
            label.Opacity = 0.9;
            AnimMappers.Mapped = null;
            label.Opacity = 1;
            log.Add($"mapper counter positive control: a write of a new value and an equal one mapped {control}× (expected 1)");
            Check(control == 1, "the mapper counter counts one write of a new value once, and none for an equal value");
            var fired = false;
            foreach (var fps in new float?[] { null, 120f })
            {
                foreach (var what in new[] { "FadeToAsync", "TranslateToAsync", "driver rate 16", "driver rate 1" })
                {
                    var channel = what.StartsWith("Translate", StringComparison.Ordinal) ? AnimChannel.TranslationX : AnimChannel.Opacity;
                    label.Opacity = 1;
                    label.TranslationX = 0;
                    await c.Settle(150);
                    var mapped = 0;
                    AnimMappers.Mapped = (v, k) => { if (ReferenceEquals(v, label) && k == (channel == AnimChannel.Opacity ? "Opacity" : "TranslationX")) mapped++; };
                    var driver = new ProtoDriver { Seq = () => probe.Seq };
                    using var s = new AnimSampler(() => [AnimPlatform.Read(label, channel)], () => probe.Seq, fps);
                    await Task.Delay(200);
                    s.Frames.Clear();
                    probe.Reset();
                    var frames0 = s.FrameTimes.Count;
                    var start = AnimClock.Ms;
                    _ = what switch
                    {
                        "FadeToAsync" => label.FadeToAsync(0, 1000),
                        "TranslateToAsync" => label.TranslateToAsync(100, 0, 1000),
                        _ => null,
                    };
                    if (what.StartsWith("driver", StringComparison.Ordinal))
                        driver.Start(label, AnimChannel.Opacity, 1, 0, 1000, rate: what.EndsWith(" 1", StringComparison.Ordinal) ? 1u : 16u);
                    await Task.Delay(1150);
                    var during = s.Frames.Where(f => f.WallMs >= start && f.WallMs <= start + 1000).ToList();
                    var changes = 0;
                    for (var i = 1; i < during.Count; i++) if (Math.Abs(during[i].Values[0] - during[i - 1].Values[0]) > 1e-6) changes++;
                    var displayFrames = s.FrameTimes.Count - frames0;
                    var fires = probe.FireWall.Count(w => w >= start && w <= start + 1000);
                    fired |= fires > 0 && changes > 0;
                    log.Add($"[{fps?.ToString() ?? "default"} sampler] {what}: display frames {displayFrames} (median {s.MedianInterval(1):0.00} ms), ticker fires in the 1 s {fires}, " +
                        $"attempted writes {(what.StartsWith("driver", StringComparison.Ordinal) ? driver.Attempted.ToString() : "n/a (MAUI's own)")}, mapper invocations {mapped}, " +
                        $"sampled frames {during.Count}, presentation changes {changes} ({(during.Count > 0 ? 100.0 * changes / during.Count : 0):0}% of sampled frames)");
                    AnimMappers.Mapped = null;
                }
            }
            Check(fired, "the probe saw the ticker fire and the sampler saw the presentation change (positive control)");
        }
        finally
        {
            AnimMappers.Mapped = null;
            AnimDump("C1 rate", log);
        }
    }

    /// <summary>
    /// C2: which frame shows a tick (the sampler's ordering validation), progress error against frame timestamps, catch-up
    /// after 50 ms and 200 ms main-thread stalls, and start latency.
    /// </summary>
    private static async Task AnimAlignment(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            var label = await AnimNativeSubject(c);
            using var probe = AnimProbe(c, label);
            var driver = new ProtoDriver { Seq = () => probe.Seq };
            using var s = new AnimSampler(() => [AnimPlatform.Read(label, AnimChannel.Opacity), AnimPlatform.Read(label, AnimChannel.Opacity, presented: false)], () => probe.Seq);
            await Task.Delay(200);
            s.Frames.Clear();
            const double length = 1500;
            var start = AnimClock.Ms;
            driver.Start(label, AnimChannel.Opacity, 1, 0, (uint)length, rate: 1);
            var stalls = new List<(double At, int Ms)>();
            _ = Task.Run(async () =>
            {
                await Task.Delay(400);
                await MainThread.InvokeOnMainThreadAsync(() => { stalls.Add((AnimClock.Ms, 50)); Thread.Sleep(50); });
                await Task.Delay(400);
                await MainThread.InvokeOnMainThreadAsync(() => { stalls.Add((AnimClock.Ms, 200)); Thread.Sleep(200); });
            });
            await Task.Delay((int)length + 300);
            var ticks = driver.Ticks.ToList();
            log.Add($"start: callback(0) synchronously at seq {ticks[0].Seq}; first ticker write {(ticks.Count > 1 ? $"{ticks[1].WallMs - start:0.0} ms after the start (seq {ticks[1].Seq}, t {ticks[1].T:0.000})" : "none")}");
            var frames = s.Frames.Where(f => f.WallMs > start && f.WallMs < start + length).ToList();
            int[] matches = [0, 0, 0];
            var counted = 0;
            foreach (var f in frames)
            {
                if (f.Seq < ticks[0].Seq + 2) continue;
                counted++;
                for (var d = 0; d < 3; d++)
                {
                    var tick = ticks.LastOrDefault(t => t.Seq <= f.Seq - d);
                    if (tick != default && Math.Abs(tick.Value - f.Values[0]) <= 1.0 / 255 + 1e-4) matches[d]++;
                }
            }
            log.Add($"ordering validation over {counted} frames: presented = the write of the latest tick at seq-0 in {matches[0]}, seq-1 in {matches[1]}, seq-2 in {matches[2]}");
            var modelSame = frames.Count(f => Math.Abs(f.Values[0] - f.Values[1]) < 1e-6);
            log.Add($"model = presented in {modelSame}/{frames.Count} frames (Android: always one value)");
            var errors = new List<double>();
            foreach (var f in frames)
            {
                if (stalls.Any(st => f.WallMs > st.At - 20 && f.WallMs < st.At + st.Ms + 40)) continue;
                var expected = 1 - Math.Clamp((f.WallMs - start) / length, 0, 1);
                errors.Add(Math.Abs(expected - f.Values[0]) * length);
            }
            log.Add($"|progress error| against the sampler's wall clock, in ms of animation time (stalls excluded): {Stats(errors)}");
            foreach (var (at, ms) in stalls)
            {
                var before = frames.LastOrDefault(f => f.WallMs < at);
                var after = frames.FirstOrDefault(f => f.WallMs > at + ms);
                if (before == default || after == default) continue;
                var window = frames.Where(f => f.WallMs >= before.WallMs && f.WallMs <= at + ms + 60).ToList();
                var jumps = window.Zip(window.Skip(1), (x, y) => (Gap: y.WallMs - x.WallMs, Jump: (x.Values[0] - y.Values[0]) * length)).ToList();
                log.Add($"{ms} ms stall at {at - start:0} ms: frame gap {after.WallMs - before.WallMs:0.0} ms; per-frame (gap→progress) around it: {string.Join(" ", jumps.Select(j => $"{j.Gap:0}→{j.Jump:0}"))} ms (catch-up by wall clock when a jump equals the gap)");
            }
            var spacing = ticks.Skip(1).Zip(ticks.Skip(2), (a, b) => b.WallMs - a.WallMs).ToList();
            log.Add($"tick spacing: {Stats(spacing)}; ticks {ticks.Count}, frames {frames.Count}");
            Check(counted > 10 && matches.Max() > counted / 2, "the sampler's ordering matches a fixed tick offset in most frames (instrument validation)");
        }
        finally
        {
            AnimDump("C2 alignment", log);
        }
    }

    private static readonly (AnimChannel Channel, double RestValue, double Target, double EnterFrom)[] AnimChannels =
    [
        (AnimChannel.Opacity, 1, 0.2, 0),
        (AnimChannel.TranslationX, 0, 80, 40),
        (AnimChannel.Scale, 1, 0.5, 0.5),
        (AnimChannel.Rotation, 0, 90, 45),
    ];

    private static LabelElement AnimDeclare(LabelElement label, AnimChannel channel, double value) => channel switch
    {
        AnimChannel.Opacity => label.Opacity(value),
        AnimChannel.TranslationX => label.Translation(value, 0),
        AnimChannel.Scale => label.Scale(value),
        _ => label.Rotation(value),
    };

    /// <summary>
    /// C3: for each channel, at a root's first mount (enter), at a later mount (enter) and at a later commit, the three
    /// start oracles: no target flash, the synchronous start write on its own, and frames that follow the ticks.
    /// </summary>
    private static async Task AnimStart(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var samples = 0;
        try
        {
            foreach (var (channel, rest, target, enterFrom) in AnimChannels)
            {
                foreach (var mode in new[] { "first mount", "later mount", "later commit" })
                {
                    c.Unmount();
                    await c.Settle(150);
                    IView? subject = null;
                    IView? anchor = null;
                    bool present = mode != "later mount";
                    double declared = rest;
                    Element Tree() => VStack(8,
                        Label("anchor").AutomationId("anim-anchor"),
                        present ? AnimDeclare(Label("subject").BackgroundColor(MColors.CornflowerBlue).Size(120, 60).AutomationId("anim-subject"), channel, declared) : null).Padding(40);
                    MauiLabel? nativeLabel = null;
                    VerticalStackLayout? nativeStack = null;
                    if (mode != "first mount")
                    {
                        if (variant == "native")
                        {
                            nativeStack = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(40), Children = { new MauiLabel { Text = "anchor" } } };
                            if (present) { nativeLabel = AnimNativeLabel("subject", "anim-subject"); nativeStack.Add(nativeLabel); }
                            c.ShowNative(nativeStack);
                            await NativeLoaded(c, (View)nativeStack.Children[0]);
                        }
                        else
                        {
                            c.Show(Tree(), AnimRegistry(variant));
                            anchor = await Loaded<IView>(c, "anim-anchor");
                        }
                        await c.Settle(300);
                    }
                    var manager = AnimPlatform.Manager(c.Window)!;
                    using var probe = new TickerProbe(manager);
                    var driver = new ProtoDriver { Seq = () => probe.Seq };
                    IView? sampled = null;
                    using var s = new AnimSampler(() => sampled is null ? [double.NaN] : [AnimPlatform.Read(sampled, channel)], () => probe.Seq);
                    await Task.Delay(150);
                    s.Frames.Clear();
                    var enter = mode != "later commit";
                    var from = enter ? enterFrom : rest;
                    var to = enter ? rest : target;
                    var actionWall = AnimClock.Ms;
                    var actionSeq = probe.Seq;
                    var actionFrame = s.FrameTimes.Count;
                    var writes = new List<string>();
                    // The action: the handler writes the declared value (the target, or rest for an enter), then in the same turn
                    // the driver writes `from` and starts.
                    if (variant == "native")
                    {
                        if (mode == "later commit") { nativeLabel!.SetValue(ProtoDriver.Property(channel), target); writes.Add("target(handler)"); subject = nativeLabel; }
                        else
                        {
                            nativeLabel = AnimNativeLabel("subject", "anim-subject");
                            if (mode == "first mount")
                            {
                                nativeStack = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(40), Children = { new MauiLabel { Text = "anchor" }, nativeLabel } };
                                c.ShowNative(nativeStack);
                            }
                            else nativeStack!.Add(nativeLabel);
                            subject = nativeLabel;
                            writes.Add("rest(handler)");
                        }
                    }
                    else
                    {
                        declared = mode == "later commit" ? target : rest;
                        present = true;
                        if (mode == "first mount") c.Show(Tree(), AnimRegistry(variant));
                        else c.Render(Tree());
                        subject = c.TryFind<IView>(v => v.AutomationId == "anim-subject");
                        writes.Add(mode == "later commit" ? "target(handler)" : "rest(handler)");
                    }
                    if (subject is null) { log.Add($"{channel} {mode}: the subject isn't findable at the end of its render (no visual tree yet); skipped"); continue; }
                    var hadNative = subject.Handler?.PlatformView is not null;
                    driver.Start(subject, channel, from, to, 400, manager: manager);
                    writes.Add("from(driver)");
                    sampled = subject;
                    // (b): the model value at the end of the start's turn, before any frame callback.
                    var model = AnimPlatform.Read(subject, channel, presented: false);
                    var framesBeforeEnd = s.FrameTimes.Count - actionFrame;
                    await Task.Delay(700);
                    var tol = AnimPlatform.Tolerance(subject, channel);
                    var ticks = driver.Ticks.ToList();
                    var firstTick = ticks.Skip(1).FirstOrDefault();
                    var frames = s.Frames.Where(f => f.WallMs >= actionWall).ToList();
                    samples += frames.Count;
                    // (a): no frame before the first tick is presented shows the target (for an enter, the rest).
                    var flashValue = enter ? rest : target;
                    var firstTickPresented = frames.FindIndex(f => firstTick != default && f.Seq >= firstTick.Seq + 1);
                    var early = firstTickPresented < 0 ? frames : frames.Take(firstTickPresented + 1).ToList();
                    var flashes = early.Count(f => Math.Abs(f.Values[0] - flashValue) <= tol && Math.Abs(flashValue - from) > tol);
                    // (c): each frame equals the latest tick written before it (offset 0 or 1 from the validated ordering).
                    var mismatch = new int[2];
                    var checkedFrames = 0;
                    foreach (var f in frames.Where(f => f.Seq >= actionSeq + 1 && f.WallMs <= actionWall + 400))
                    {
                        checkedFrames++;
                        for (var d = 0; d < 2; d++)
                        {
                            var tick = ticks.LastOrDefault(t => t.Seq <= f.Seq - d);
                            if (tick == default || Math.Abs(tick.Value - f.Values[0]) > tol) mismatch[d]++;
                        }
                    }
                    var firstFrames = string.Join(" ", frames.Take(4).Select(f => $"{f.Values[0]:0.###}@{f.Seq - actionSeq}"));
                    log.Add($"{channel} {mode}: native at start {hadNative}; writes [{string.Join(", ", writes)}]; (b) model at end of turn {model:0.###} (from {from}, {(Math.Abs(model - from) <= tol ? "= from" : Math.Abs(model - to) <= tol ? "= TARGET" : "other")}); " +
                        $"frame callbacks inside the turn {framesBeforeEnd}; (a) frames before the first tick presented {early.Count}, showing {(enter ? "rest" : "target")} {flashes}; " +
                        $"(c) {checkedFrames} frames, mismatches at offset 0: {mismatch[0]}, offset 1: {mismatch[1]}; first frames (value@seq) {firstFrames}; end {AnimPlatform.Read(subject, channel):0.###}");
                    await c.Settle(100);
                }
            }
            Check(samples > 20, "the sampler read the subject's presentation in the frames after each action (positive control)");
        }
        finally
        {
            AnimDump($"C3 start [{variant}]", log);
            c.Unmount();
        }
    }

    /// <summary>C4: FadeToAsync(1→0, 1000 ms) and at 300 ms a declared Opacity(0.5), written plainly and with an abort first.</summary>
    private static async Task AnimWriteDuring(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            var label = await AnimNativeSubject(c);
            using var probe = AnimProbe(c, label);
            foreach (var abortFirst in new[] { false, true })
            {
                label.Opacity = 1;
                await c.Settle(150);
                using var s = new AnimSampler(() => [AnimPlatform.Read(label, AnimChannel.Opacity)], () => probe.Seq);
                var task = label.FadeToAsync(0, 1000);
                await Task.Delay(300);
                s.Frames.Clear();
                var at = AnimClock.Ms;
                if (abortFirst) label.AbortAnimation("FadeToAsync");
                label.Opacity = 0.5;
                var sync = label.Opacity;
                await Task.Delay(120);
                var shown = string.Join(" ", s.Frames.Where(f => f.WallMs >= at).Take(8).Select(f => f.Values[0].ToString("0.00")));
                await Task.Delay(900);
                log.Add($"{(abortFirst ? "AbortAnimation then write" : "plain write (4d-1's Props.Set)")}: property right after the write {sync:0.00}; frames after: {shown}; final {label.Opacity:0.00} (presented {AnimPlatform.Read(label, AnimChannel.Opacity):0.00}); task {(task.IsCompleted ? task.Result.ToString() : "pending")}");
            }
            Check(probe.Fires > 0, "the ticker fired (positive control)");
        }
        finally
        {
            AnimDump("C4 a write during an app animation", log);
        }
    }

    /// <summary>C5: cancellation paths and a same-handle start, on MAUI's own animations and the prototype under MAUI's handle.</summary>
    private static async Task AnimCancellation(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            var label = await AnimNativeSubject(c);
            AnimMappers.Hook();
            using var probe = AnimProbe(c, label);
            var mapped = 0;
            AnimMappers.Mapped = (v, k) => { if (ReferenceEquals(v, label) && k == "Opacity") mapped++; };
            async Task Case(string name, Func<Task<bool>, CancellationTokenSource, Task> cancel)
            {
                label.Opacity = 1;
                await c.Settle(120);
                using var cts = new CancellationTokenSource();
                var task = label.FadeToAsync(0, 1000, Easing.Linear, cts.Token);
                await Task.Delay(300);
                var before = label.Opacity;
                mapped = 0;
                var at = AnimClock.Ms;
                await cancel(task, cts);
                var completedSync = task.IsCompleted;
                await Task.Delay(50);
                var afterValue = label.Opacity;
                var mappedAfter = mapped;
                var runningAfter = probe.Ticker.IsRunning;
                await Task.Delay(150);
                log.Add($"{name}: value before {before:0.00}, after {afterValue:0.00}; mapper calls in the 50 ms after {mappedAfter}; task completed synchronously {completedSync}, result {(task.IsCompleted ? task.Result.ToString() : "pending")}; ticker running 50 ms later {runningAfter}, 200 ms later {probe.Ticker.IsRunning}; AnimationIsRunning {label.AnimationIsRunning("FadeToAsync")}");
            }
            await Case("AbortAnimation", (_, _) => { label.AbortAnimation("FadeToAsync"); return Task.CompletedTask; });
            await Case("CancelAnimations", (_, _) => { label.CancelAnimations(); return Task.CompletedTask; });
            await Case("token on the UI thread", (_, cts) => { cts.Cancel(); return Task.CompletedTask; });
            await Case("token off the UI thread", (_, cts) => Task.Run(cts.Cancel));
            Task<bool>? second = null;
            await Case("a second same-handle FadeToAsync(0.5)", (_, _) => { second = label.FadeToAsync(0.5, 300); return Task.CompletedTask; });
            await Task.Delay(300);
            log.Add($"  the second: result {(second!.IsCompleted ? second.Result.ToString() : "pending")}, value {label.Opacity:0.00}");

            // The prototype under "FadeToAsync" against the app, both orders.
            label.Opacity = 1;
            await c.Settle(120);
            var driver = new ProtoDriver { Seq = () => probe.Seq };
            var app = label.FadeToAsync(0, 1000);
            await Task.Delay(200);
            driver.Start(label, AnimChannel.Opacity, label.Opacity, 0.8, 300);
            var appDoneAtStart = app.IsCompleted;
            await Task.Delay(500);
            log.Add($"app FadeToAsync, then the driver under its handle: app task completed at the driver's start {appDoneAtStart}, result {(app.IsCompleted ? app.Result.ToString() : "pending")}; final {label.Opacity:0.00} (driver's target 0.8); driver events [{string.Join("; ", driver.Events)}]");
            label.Opacity = 1;
            await c.Settle(120);
            driver = new ProtoDriver { Seq = () => probe.Seq };
            driver.Start(label, AnimChannel.Opacity, 1, 0.2, 1000);
            await Task.Delay(200);
            app = label.FadeToAsync(0.6, 300);
            var driverEventsAtAppStart = string.Join("; ", driver.Events);
            await Task.Delay(500);
            log.Add($"driver, then app FadeToAsync(0.6): driver events at the app's start [{driverEventsAtAppStart}]; app result {(app.IsCompleted ? app.Result.ToString() : "pending")}; final {label.Opacity:0.00}");
            Check(probe.Fires > 0, "the ticker fired (positive control)");
        }
        finally
        {
            AnimMappers.Mapped = null;
            AnimDump("C5 cancellation and handles", log);
        }
    }

    /// <summary>C6: which manager a view gets, and losing the handler mid-tween.</summary>
    private static async Task AnimManager(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            var label = await AnimNativeSubject(c);
            var window = AnimPlatform.Manager(c.Window);
            var app = Application.Current?.Handler?.MauiContext?.Services.GetService(typeof(IAnimationManager)) as IAnimationManager;
            log.Add($"window's context manager {AnimPlatform.Id(window)} (ticker {AnimPlatform.Id(window?.Ticker)}); application context's {AnimPlatform.Id(app)} (ticker {AnimPlatform.Id(app?.Ticker)})");
            log.Add($"attached Controls view: handler context {AnimPlatform.Id(AnimPlatform.Manager(label))}, MAUI's resolution {AnimPlatform.Id(AnimPlatform.MauiResolution(label, out var e1))}{e1}");
            var detached = new MauiLabel { Text = "detached" };
            log.Add($"a Controls view without handler or parent: MAUI's resolution {AnimPlatform.Id(AnimPlatform.MauiResolution(detached, out var e2))} {e2}");
            c.Show(VStack(Label("direct").AutomationId("anim-direct")), DirectHandlers.CreateRegistry());
            var direct = await Loaded<IView>(c, "anim-direct");
            log.Add($"a direct view ({direct.GetType().Name}): its handler context {AnimPlatform.Id(AnimPlatform.Manager(direct))}");
            c.Unmount();
            await c.Settle(200);

            // Losing the handler mid-tween, three ways.
            foreach (var how in new[] { "DisconnectHandler", "removed from its layout", "Reactor unmount (RemovedViews.Release)" })
            {
                IView subject;
                if (how.StartsWith("Reactor", StringComparison.Ordinal))
                {
                    c.Show(VStack(Label("x").AutomationId("anim-x").BackgroundColor(MColors.Orange)), MauiHandlers.CreateRegistry());
                    subject = await Loaded<IView>(c, "anim-x");
                }
                else subject = await AnimNativeSubject(c);
                await c.Settle(150);
                using var probe = AnimProbe(c, subject);
                var driver = new ProtoDriver { Seq = () => probe.Seq };
                var weak = new WeakReference(subject);
                driver.Start(subject, AnimChannel.Opacity, 1, 0, 800);
                await Task.Delay(300);
                var before = driver.Attempted;
                switch (how)
                {
                    case "DisconnectHandler": ((VisualElement)subject).Handler?.DisconnectHandler(); break;
                    case "removed from its layout": ((Layout)((VisualElement)subject).Parent!).Remove(subject); break;
                    default: c.Unmount(); break;
                }
                var handlerAfter = subject.Handler is not null;
                subject = null!;
                await Task.Delay(800);
                var runningAfter = probe.Ticker.IsRunning;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                log.Add($"{how} at 300 ms: handler afterwards {handlerAfter}; writes after {driver.Attempted - before}; events [{string.Join("; ", driver.Events)}]; escaped the ticker {probe.Escaped.Count} {probe.Escaped.FirstOrDefault()?.GetType().Name}; ticker running 800 ms later {runningAfter}; view collected after GC {!weak.IsAlive}");
                c.Unmount();
                await c.Settle(150);
            }
            Check(window is not null, "the window's context has an animation manager (positive control)");
        }
        finally
        {
            AnimDump("C6 managers and handler loss", log);
        }
    }

    /// <summary>C7: the driver on a direct view (field and remap) against a Controls view: platform value, mapper count, cost.</summary>
    private static async Task AnimDirect(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            AnimMappers.Hook();
            foreach (var variant in new[] { "controls", "direct" })
            {
                c.Show(VStack(8, Label("a"), Label("subject").BackgroundColor(MColors.CornflowerBlue).Size(120, 60).AutomationId("anim-subject")).Padding(40), AnimRegistry(variant));
                var subject = await Loaded<IView>(c, "anim-subject");
                await c.Settle(200);
                var mapped = new Dictionary<string, int>();
                AnimMappers.Mapped = (v, k) => { if (ReferenceEquals(v, subject)) mapped[k] = mapped.GetValueOrDefault(k) + 1; };
                var driver = new ProtoDriver();
                foreach (var (channel, value) in new[] { (AnimChannel.Opacity, 0.4), (AnimChannel.TranslationX, 30.0), (AnimChannel.Scale, 0.7), (AnimChannel.Rotation, 20.0) })
                {
                    mapped.Clear();
                    driver.Write(subject, channel, value);
                    var model = AnimPlatform.Read(subject, channel, presented: false);
                    driver.Write(subject, channel, value);
                    log.Add($"[{variant}] {channel} := {value}: model {model:0.###}; mapper calls for one write {string.Join(",", mapped.Select(m => $"{m.Key}×{m.Value}"))} (two writes, the second equal)");
                }
                const int n = 2000;
                mapped.Clear();
                var clock = Stopwatch.StartNew();
                var bytes = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < n; i++) ProtoDriver.WriteRaw(subject, AnimChannel.Opacity, 0.5 + (i % 2) * 0.1);
                var opacityUs = clock.Elapsed.TotalMicroseconds / n;
                var opacityBytes = (GC.GetAllocatedBytesForCurrentThread() - bytes) / (double)n;
                clock.Restart();
                bytes = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < n; i++) ProtoDriver.WriteRaw(subject, AnimChannel.TranslationX, 10 + i % 2);
                log.Add($"[{variant}] cost per write: opacity {opacityUs:0.00} µs, {opacityBytes:0} B; translation {clock.Elapsed.TotalMicroseconds / n:0.00} µs, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / (double)n:0} B; mapper calls {string.Join(",", mapped.Select(m => $"{m.Key}×{m.Value}"))}");
                AnimMappers.Mapped = null;
                c.Unmount();
                await c.Settle(150);
            }
            // A direct root (under DirectViewHost) and a direct child: a translation written in the mount's turn.
            foreach (var root in new[] { true, false })
            {
                if (root) c.Show(Label("root").BackgroundColor(MColors.CornflowerBlue).AutomationId("anim-subject"), DirectHandlers.CreateRegistry());
                else c.Show(VStack(Label("child").BackgroundColor(MColors.CornflowerBlue).AutomationId("anim-subject")), DirectHandlers.CreateRegistry());
                var subject = c.TryFind<IView>(v => v.AutomationId == "anim-subject");
                if (subject is not null) ProtoDriver.WriteRaw(subject, AnimChannel.TranslationX, 30);
                var atTurn = subject is null ? double.NaN : AnimPlatform.Read(subject, AnimChannel.TranslationX, presented: false);
                subject ??= await Loaded<IView>(c, "anim-subject");
                await c.Settle(300);
                log.Add($"direct {(root ? "root under DirectViewHost" : "child of a direct stack")}: found in the mount's turn {!double.IsNaN(atTurn)}, native then {subject.Handler?.PlatformView is not null}; translation 30 written in the mount's turn: model at end of turn {atTurn:0.##}, after layout {AnimPlatform.Read(subject, AnimChannel.TranslationX):0.##}; parent {subject.Parent?.GetType().Name}");
                c.Unmount();
                await c.Settle(150);
            }
        }
        finally
        {
            AnimMappers.Mapped = null;
            AnimDump("C7 direct views", log);
        }
    }

    /// <summary>The host's answer to REACTOR-ANIM-MOTION requests (run.sh): Android sets animator_duration_scale; iOS sets ReduceMotion.</summary>
    private static async Task<bool> AnimHostMotion(string value, Func<bool> applied, int timeoutMs = 6000)
    {
#if WINDOWS
        // Windows: the app sets the user's "Animation effects" itself (SPI_SETCLIENTAREAANIMATION, broadcast), what
        // MAUI's ticker reads (spec 908 E10); the gate's runner turned it on before the run.
        if (!WinNative.SetClientAreaAnimation(value == "on")) Console.WriteLine($"#   SPI_SETCLIENTAREAANIMATION {value} failed ({System.Runtime.InteropServices.Marshal.GetLastWin32Error()})");
#else
        Console.WriteLine($"REACTOR-ANIM-MOTION {value}");
#endif
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < timeoutMs)
        {
            if (applied()) return true;
            await Task.Delay(50);
        }
        return false;
    }

    /// <summary>C11: reduced motion at launch and mid-tween, through each platform's toggles.</summary>
    private static async Task AnimReducedMotion(FixtureContext c)
    {
        var log = new List<string>();
        var hostDriven = Environment.GetEnvironmentVariable("REACTOR_HOST_MOTION") == "1";
        try
        {
            var label = await AnimNativeSubject(c);
            using var probe = AnimProbe(c, label);
            var ticker = probe.Ticker;
            log.Add($"at the fixture's start: SystemEnabled {ticker.SystemEnabled}; {AnimPlatform.Display()}");
#if IOS || MACCATALYST
            log.Add($"UIAccessibility.IsReduceMotionEnabled {UIKit.UIAccessibility.IsReduceMotionEnabled}");
#endif
            async Task<string> UnderDisabled()
            {
                label.Opacity = 1;
                var parts = new List<string>();
                var fade = label.FadeToAsync(0.3, 500);
                parts.Add($"FadeToAsync while disabled: completed synchronously {fade.IsCompleted}, result {(fade.IsCompleted ? fade.Result.ToString() : "pending")}, value {label.Opacity:0.00}");
                var driver = new ProtoDriver { Seq = () => probe.Seq };
                var finishedDuringStart = false;
                var inStart = true;
                driver.Start(label, AnimChannel.Opacity, 1, 0.6, 500, finished: (_, _) => finishedDuringStart = inStart);
                inStart = false;
                parts.Add($"driver while disabled: ticks [{string.Join(" ", driver.Ticks.Select(t => t.T.ToString("0.##")))}], finished inside Animate {finishedDuringStart}, events [{string.Join("; ", driver.Events)}], value {label.Opacity:0.00}");
                var stepped = 0;
                var core = new Microsoft.Maui.Animations.Animation(_ => stepped++, 0, 1, Easing.Linear, () => parts.Add("core Animation Finished ran"));
                core.Commit(probe.Manager);
                await Task.Delay(300);
                parts.Add($"a core Animation added while disabled: steps {stepped}, HasFinished {core.HasFinished}");
                return string.Join("; ", parts);
            }
            if (!ticker.SystemEnabled) log.Add($"launched disabled: {await UnderDisabled()}");
            if (!hostDriven || !ticker.SystemEnabled)
            {
                log.Add(hostDriven ? "launched with motion reduced; the runtime switch isn't exercised" : "no host-driven toggles here (Mac Catalyst: the host's own setting is opt-in with REACTOR_HOST_MOTION=1)");
                return;
            }
            // Mid-tween: off.
            label.Opacity = 1;
            await c.Settle(120);
            var fade = label.FadeToAsync(0, 1500);
            var d = new ProtoDriver { Seq = () => probe.Seq };
            var mid = new MauiLabel { Text = "mid" };
            var stack = (VerticalStackLayout)label.Parent!;
            stack.Add(mid);
            await NativeLoaded(c, mid);
            d.Start(mid, AnimChannel.TranslationX, 0, 100, 1500);
            await Task.Delay(300);
            var at = AnimClock.Ms;
            var switched = await AnimHostMotion("off", () => !ticker.SystemEnabled);
            var took = AnimClock.Ms - at;
            await Task.Delay(100);
            log.Add($"switched off mid-tween: observed {switched} after {took:0} ms; FadeToAsync result {(fade.IsCompleted ? fade.Result.ToString() : "pending")}, value {label.Opacity:0.00}; driver ticks after the switch [{string.Join(" ", d.Ticks.Where(t => t.WallMs >= at).Select(t => t.T.ToString("0.##")))}], events [{string.Join("; ", d.Events)}], value {mid.TranslationX:0.#}; ticker running {ticker.IsRunning}");
            if (switched) log.Add($"while off: {await UnderDisabled()}");
            var back = await AnimHostMotion("on", () => ticker.SystemEnabled);
            log.Add($"switched back on: observed {back}");
#if ANDROID
            foreach (var scale in new[] { "0.5", "5" })
            {
                await AnimHostMotion(scale, () => true, 0);
                await Task.Delay(1500);
                label.Opacity = 1;
                var clock = Stopwatch.StartNew();
                await label.FadeToAsync(0.2, 500);
                log.Add($"animator_duration_scale {scale}: SystemEnabled {ticker.SystemEnabled}, a 500 ms FadeToAsync took {clock.ElapsedMilliseconds} ms; {AnimPlatform.Display()}");
            }
            await AnimHostMotion("1", () => true, 0);
            await Task.Delay(1000);
            await AnimHostMotion("lowpower-on", () => !ticker.SystemEnabled, 4000);
            log.Add($"battery saver on: SystemEnabled {ticker.SystemEnabled}; {AnimPlatform.Display()}");
            await AnimHostMotion("lowpower-off", () => ticker.SystemEnabled, 4000);
            log.Add($"battery saver off: SystemEnabled {ticker.SystemEnabled}");
#endif
            Check(probe.Fires > 0, "the ticker fired (positive control)");
        }
        finally
        {
            AnimDump("C11 reduced motion", log);
        }
    }

    /// <summary>C12: per-tick cost of N tweens (1, 10, 100, 300) per channel and registry, rate 16 and 1, against MAUI's own calls.</summary>
    private static async Task AnimCost(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            foreach (var variant in new[] { "controls", "direct" })
            {
                const int max = 300;
                c.Show(Grid(string.Join(",", Enumerable.Repeat("*", 20)), string.Join(",", Enumerable.Repeat("*", 15)),
                    [.. Enumerable.Range(0, max).Select(i => Label($"{i}").FontSize(8).Grid(i / 15, i % 15).AutomationId($"cost-{i}"))]), AnimRegistry(variant));
                await Loaded<IView>(c, $"cost-{max - 1}");
                await c.Settle(400);
                var views = Enumerable.Range(0, max).Select(i => c.ById<IView>($"cost-{i}")).ToArray();
                using var probe = AnimProbe(c, views[0]);
                foreach (var n in new[] { 1, 10, 100, 300 })
                {
                    foreach (var channel in new[] { AnimChannel.Opacity, AnimChannel.TranslationX, AnimChannel.Scale, AnimChannel.Rotation })
                    {
                        foreach (var how in variant == "controls" ? new[] { "maui", "driver16", "driver1" } : ["driver16", "driver1"])
                        {
                            foreach (var v in views.Take(n)) ProtoDriver.WriteRaw(v, channel, channel == AnimChannel.Opacity || channel == AnimChannel.Scale ? 1 : 0);
                            await Task.Delay(80);
                            using var s = new AnimSampler(() => [], () => 0);
                            await Task.Delay(60);
                            var driver = new ProtoDriver { KeepTicks = false };
                            probe.Reset();
                            probe.KeepWall = false;
                            for (var i = 0; i < n; i++)
                            {
                                var v = views[i];
                                if (how == "maui")
                                {
                                    var ve = (VisualElement)v;
                                    _ = channel switch
                                    {
                                        AnimChannel.Opacity => ve.FadeToAsync(0.3, 800),
                                        AnimChannel.TranslationX => ve.TranslateToAsync(20, 0, 800),
                                        AnimChannel.Scale => ve.ScaleToAsync(0.6, 800),
                                        _ => ve.RotateToAsync(45, 800),
                                    };
                                }
                                else driver.Start(v, channel, channel == AnimChannel.Opacity || channel == AnimChannel.Scale ? 1 : 0,
                                    channel switch { AnimChannel.Opacity => 0.3, AnimChannel.TranslationX => 20, AnimChannel.Scale => 0.6, _ => 45 }, 800, rate: how == "driver1" ? 1u : 16u);
                            }
                            await Task.Delay(900);
                            var nominal = s.MedianInterval();
                            var (longFrames, maxFrame) = s.LongFrames(nominal);
                            log.Add($"[{variant}] n={n} {channel} {how}: fires {probe.Fires}, {probe.FireMicros / Math.Max(1, probe.Fires):0.0} µs/fire ({probe.FireMicros / Math.Max(1, probe.Fires) / n:0.00} µs per tween), {probe.FireBytes / Math.Max(1, probe.Fires)} B/fire; writes {driver.Attempted}; frames {s.FrameTimes.Count} (median {nominal:0.0} ms), long {longFrames}, max {maxFrame:0.0} ms");
                        }
                    }
                }
                probe.KeepWall = true;
                c.Unmount();
                await c.Settle(200);
            }
        }
        finally
        {
            AnimDump("C12 cost", log);
        }
    }

    /// <summary>C14: a mapper that throws on the third opacity mapping, under FadeToAsync, a core Animation and the guarded driver.</summary>
    private static async Task AnimExceptions(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            AnimMappers.Hook();
            foreach (var how in new[] { "FadeToAsync", "core Animation", "guarded driver", "unguarded driver" })
            {
                var label = await AnimNativeSubject(c);
                using var probe = AnimProbe(c, label);
                var count = 0;
                AnimMappers.Mapped = (v, k) => { if (ReferenceEquals(v, label) && k == "Opacity" && ++count == 3) throw new InvalidOperationException("test mapper throws"); };
                var driver = new ProtoDriver { Seq = () => probe.Seq, Guarded = how == "guarded driver" };
                Task<bool>? task = null;
                Microsoft.Maui.Animations.Animation? core = null;
                var coreFinished = false;
                Exception? atStart = null;
                try
                {
                    switch (how)
                    {
                        case "FadeToAsync": task = label.FadeToAsync(0, 600); break;
                        case "core Animation":
                            core = new Microsoft.Maui.Animations.Animation(v => label.Opacity = 1 - v, 0, 0.6, Easing.Linear, () => coreFinished = true);
                            core.Commit(probe.Manager);
                            break;
                        default: driver.Start(label, AnimChannel.Opacity, 1, 0, 600); break;
                    }
                }
                catch (Exception ex)
                {
                    atStart = ex;
                }
                await Task.Delay(900);
                AnimMappers.Mapped = null;
                log.Add($"{how}: thrown at start {atStart?.GetType().Name ?? "none"}; escaped the ticker's Fire {probe.Escaped.Count}× ({probe.Escaped.FirstOrDefault()?.Message}); caught in the driver {driver.CaughtInCallback?.GetType().Name ?? "-"}; " +
                    $"mappings {count}; value {label.Opacity:0.00}; task {(task is null ? "-" : task.IsCompleted ? task.Result.ToString() : "pending")}; AnimationIsRunning {label.AnimationIsRunning("FadeToAsync")}; core finished {coreFinished} HasFinished {core?.HasFinished}; ticker running {probe.Ticker.IsRunning}; driver events [{string.Join("; ", driver.Events)}]");
                label.AbortAnimation("FadeToAsync");
                c.Unmount();
                await c.Settle(150);
            }
        }
        finally
        {
            AnimMappers.Mapped = null;
            AnimDump("C14 exceptions inside a tick", log);
        }
    }

    /// <summary>C15: spring trajectories through the driver against the closed form at the ticker's wall-clock times.</summary>
    private static async Task AnimSprings(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            var label = await AnimNativeSubject(c);
            using var probe = AnimProbe(c, label);
            var any = false;
            foreach (var zeta in new[] { 0, 0.05, 0.5, 0.8, 1, 1 - 1e-7, 1 + 1e-7, 2, 20 })
            {
                const double period = 0.4;
                const uint lengthMs = 1200;
                label.TranslationX = 0;
                await c.Settle(80);
                var driver = new ProtoDriver { Seq = () => probe.Seq };
                var start = AnimClock.Ms;
                driver.Start(label, AnimChannel.TranslationX, 0, 100, lengthMs, rate: 1, curve: t => AnimSpring.Response(zeta, period, t * lengthMs / 1000.0));
                await Task.Delay((int)lengthMs + 200);
                var errors = driver.Ticks.Skip(1).Select(t => Math.Abs(t.Value - 100 * AnimSpring.Response(zeta, period, (t.WallMs - start) / 1000.0))).ToList();
                var timeSkew = driver.Ticks.Skip(1).Select(t => t.T * lengthMs - (t.WallMs - start)).ToList();
                any |= driver.Ticks.Count > 5;
                log.Add($"ζ={zeta}: ticks {driver.Ticks.Count}, peak {driver.Ticks.Max(t => t.Value):0.##}, min {driver.Ticks.Min(t => t.Value):0.##}, end {driver.Ticks[^1].Value:0.###}; |value − r(wall time)| {Stats(errors)} units; Tweener time − wall time {Stats(timeSkew.Select(Math.Abs))} ms");
            }
            Check(any, "the driver sampled the spring (positive control)");
        }
        finally
        {
            AnimDump("C15 springs", log);
        }
    }

    /// <summary>C17: MAUI's two reentrancy hazards in plain MAUI (no Reactor involved).</summary>
    private static async Task AnimReentrancy(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            var label = await AnimNativeSubject(c);
            // (a) A same-handle Animate started from inside the final callback of a finishing animation.
            var oldFinished = new List<string>();
            var newSteps = 0;
            var newFinished = 0;
            var started = false;
            var ones = 0;
            label.Animate("c17a", v =>
            {
                label.Opacity = 1 - v * 0.5;
                // The callback sees 1 twice: the last update, then the final callback; the hazard is the second.
                if (v >= 1 && ++ones == 2 && !started)
                {
                    started = true;
                    label.Animate("c17a", w => { newSteps++; label.Opacity = 0.5 + w * 0.5; }, length: 200, finished: (_, _) => newFinished++);
                }
            }, length: 200, finished: (v, cancelled) => oldFinished.Add($"({v:0.##}, cancelled {cancelled})"));
            await Task.Delay(800);
            log.Add($"(a) started inside the final callback {started}; old finished invoked {oldFinished.Count}× [{string.Join(", ", oldFinished)}]; the new animation's steps {newSteps} (1 = only its synchronous start), its finished {newFinished}×; AnimationIsRunning {label.AnimationIsRunning("c17a")}; value {label.Opacity:0.00}");
            label.AbortAnimation("c17a");
            // (a') the same start from the last update (the callback's first t = 1), for contrast.
            oldFinished.Clear();
            newSteps = 0;
            newFinished = 0;
            started = false;
            ones = 0;
            label.Animate("c17c", v =>
            {
                label.Opacity = 1 - v * 0.5;
                if (v >= 1 && ++ones == 1 && !started)
                {
                    started = true;
                    label.Animate("c17c", w => { newSteps++; label.Opacity = 0.5 + w * 0.5; }, length: 200, finished: (_, _) => newFinished++);
                }
            }, length: 200, finished: (v, cancelled) => oldFinished.Add($"({v:0.##}, cancelled {cancelled})"));
            await Task.Delay(800);
            log.Add($"(a') started from the last update instead: old finished {oldFinished.Count}× [{string.Join(", ", oldFinished)}]; new steps {newSteps}, its finished {newFinished}×");

            // (b) An app finished that restarts the same handle synchronously when cancelled (capped at 5 restarts).
            var restarts = 0;
            void Start()
            {
                label.Animate("c17b", v => label.Opacity = v, length: 2000, finished: (_, cancelled) =>
                {
                    if (cancelled && restarts < 5) { restarts++; Start(); }
                });
            }
            Start();
            await Task.Delay(200);
            var clock = Stopwatch.StartNew();
            label.AbortAnimation("c17b");
            log.Add($"(b) one AbortAnimation looped through {restarts} restarts (capped at 5) in {clock.Elapsed.TotalMilliseconds:0.00} ms; AnimationIsRunning afterwards {label.AnimationIsRunning("c17b")}");
            label.AbortAnimation("c17b");
            Check(oldFinished.Count > 0, "the first animation finished (positive control)");
        }
        finally
        {
            AnimDump("C17 MAUI's reentrancy", log);
        }
    }
}
