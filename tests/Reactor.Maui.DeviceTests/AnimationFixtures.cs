using System.Diagnostics;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MColors = Microsoft.Maui.Graphics.Colors;
using RDriver = Microsoft.UI.Reactor.Maui.Animation.AnimationDriver;
using RChannel = Microsoft.UI.Reactor.Maui.Animation.AnimChannel;

namespace Reactor.Maui.DeviceTests;

// Spec 905 §3.7 (4d-2): the animation engine on device, both registries. Waits accept only frames sampled after the
// action; each zero count has a positive control in the same fixture. The C-numbers are §3.1's characterizations.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> AnimationFixtures() =>
    [
        .. AnimVariants.Select(v => new Fixture($"Animate_Channels [{v}]", Motion(c => AnimateChannels(c, v)), 120)),
        .. AnimVariants.Select(v => new Fixture($"Animate_RenderMidTween [{v}]", Motion(c => AnimateRenderMidTween(c, v)), 60)),
        new("Animate_Interop [controls]", Motion(AnimateInterop), 90),
        .. AnimVariants.Select(v => new Fixture($"Transition_EnterExit [{v}]", Motion(c => TransitionEnterExit(c, v)), 180)),
        .. AnimVariants.Select(v => new Fixture($"Ghost_Isolation [{v}]", Motion(c => GhostIsolation(c, v)), 90)),
        .. AnimVariants.Select(v => new Fixture($"Geometry_Presented [{v}]", Motion(c => GeometryPresented(c, v)), 90)),
        .. AnimVariants.Select(v => new Fixture($"Transition_TornDown [{v}]", Motion(c => TransitionTornDown(c, v)), 90)),
        .. AnimVariants.Select(v => new Fixture($"Animation_Cells [{v}]", Motion(c => AnimationCells(c, v, reuse: false)), 120)),
        .. AnimVariants.Select(v => new Fixture($"Animation_CellsReuse [{v}]", Motion(c => AnimationCells(c, v, reuse: true)), 120)),
        .. AnimVariants.Select(v => new Fixture($"Animation_ReducedMotion [{v}]", Motion(c => AnimationReducedMotion(c, v)), 90)),
        .. AnimVariants.Select(v => new Fixture($"Animation_ThemeMidTween [{v}]", Motion(c => AnimationThemeMidTween(c, v)), 90)),
        new("Animation_Ports [controls]", Motion(AnimationPorts), 90),
    ];

    /// <summary>
    /// Every animation fixture needs the platform's animations on: with them off MAUI's ticker reports
    /// <c>SystemEnabled</c> false, every tween lands at once, and there is nothing to observe. That is the platform's
    /// state, not a product failure, so the fixture skips and says which setting did it.
    /// </summary>
    private static Func<FixtureContext, Task> Motion(Func<FixtureContext, Task> fixture) => c =>
    {
        if (AnimPlatform.Manager(c.Window) is { Ticker.SystemEnabled: false })
            throw new SkipException($"the platform's animations are off: {MotionOffReason()}; MAUI's ticker reports SystemEnabled false, so tweens land at once");
        return fixture(c);
    };

    private static string MotionOffReason()
    {
#if MACCATALYST
        return $"Reduce Motion is on (UIAccessibility.IsReduceMotionEnabled {UIKit.UIAccessibility.IsReduceMotionEnabled}; GitHub's macOS runner image turns it on)";
#elif IOS
        return $"Reduce Motion is on (UIAccessibility.IsReduceMotionEnabled {UIKit.UIAccessibility.IsReduceMotionEnabled})";
#elif ANDROID
        var context = Android.App.Application.Context;
        var scale = Android.Provider.Settings.Global.GetFloat(context.ContentResolver, Android.Provider.Settings.Global.AnimatorDurationScale, 1f);
        var power = (Android.OS.PowerManager?)context.GetSystemService(Android.Content.Context.PowerService);
        return $"animator_duration_scale {scale}, battery saver {(power?.IsPowerSaveMode == true ? "on" : "off")}";
#else
        return "the platform reports its animations disabled";
#endif
    }

    private static readonly string[] AnimVariants = ["controls", "direct"];

    private static LabelElement AnimSubject(string id = "anim-subject") =>
        Label("subject").BackgroundColor(MColors.CornflowerBlue).Size(120, 60).AutomationId(id);

    /// <summary>Records each value Reactor's driver writes, with the ticker sequence it ran in (C3's oracle (c)).</summary>
    private sealed class AnimWrites : IDisposable
    {
        public readonly List<(long Seq, double Value)> Values = [];
        public int Count;

        public AnimWrites(object target, RChannel channel, Func<long> seq)
        {
            RDriver.Written = (view, ch, value) =>
            {
                if (!ReferenceEquals(view, target) || ch != channel) return;
                Count++;
                Values.Add((seq(), value.X));
            };
        }

        public void Dispose() => RDriver.Written = null;
    }

    private static RChannel ToR(AnimChannel channel) => channel switch
    {
        AnimChannel.Opacity => RChannel.Opacity,
        AnimChannel.TranslationX => RChannel.Translation,
        AnimChannel.Scale => RChannel.Scale,
        _ => RChannel.Rotation,
    };

    /// <summary>
    /// <c>.Animate</c> on each channel: (a) no frame shows the target before the tween moves; (b) the start writes
    /// <c>from</c>, and at the end of the commit's turn the model holds the latest value written (C3's tick form: on
    /// Android a tick can land inside the start, C18); (c) each frame shows the latest written value (offset 0 or 1); a linear
    /// tween is monotonic; it ends at the declared value.
    /// </summary>
    private static async Task AnimateChannels(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            foreach (var (channel, rest, target, _) in AnimChannels)
            {
                var declared = rest;
                Element Tree() => VStack(8, Label("anchor").AutomationId("anim-anchor"),
                    AnimDeclare(AnimSubject(), channel, declared).Animate(Curve.Linear(500))).Padding(40);
                c.Show(Tree(), AnimRegistry(variant));
                var subject = await Loaded<IView>(c, "anim-subject");
                await c.Settle(300);
                var tol = AnimPlatform.Tolerance(subject, channel);
                Close(rest, AnimPlatform.Read(subject, channel), $"{channel}: the instrument reads the rest value before the change", tol);
                using var probe = AnimProbe(c, subject);
                using var writes = new AnimWrites(subject, ToR(channel), () => probe.Seq);
                using var s = new AnimSampler(() => [AnimPlatform.Read(subject, channel)], () => probe.Seq);
                await Task.Delay(150);
                var actionWall = AnimClock.Ms;
                var actionSeq = probe.Seq;
                var actionTicks = Environment.TickCount64;
                var tickerWasRunning = probe.Ticker.IsRunning;
                declared = target;
                c.Render(Tree());
                var model = AnimPlatform.Read(subject, channel, presented: false);
                var turnFires = probe.Seq - actionSeq;
                var turnTicks = Environment.TickCount64 - actionTicks;
                var turnWrites = writes.Values.Select(w => w.Value).ToList();
                await Task.Delay(800);
                var sampled = s.Frames.Where(f => f.WallMs >= actionWall).ToList();
                var frames = sampled.Select(f => (f.Seq, V: f.Values[0])).ToList();
                var firstMove = frames.FindIndex(f => Math.Abs(f.V - rest) > tol);
                Check(firstMove >= 0, $"{channel}: the presentation moved after the change");
                var snapped = Math.Abs(frames[firstMove].V - target) <= tol;
                var monotonic = true;
                for (var i = 1; i < frames.Count; i++)
                    if ((frames[i].V - frames[i - 1].V) * Math.Sign(target - rest) < -tol) monotonic = false;
                var mismatch = new int[2];
                var checkedFrames = 0;
                foreach (var f in frames.Where(f => f.Seq > actionSeq + 1 && writes.Values.Count > 0 && f.Seq <= writes.Values[^1].Seq))
                {
                    checkedFrames++;
                    for (var d = 0; d < 2; d++)
                    {
                        var w = writes.Values.LastOrDefault(w => w.Seq <= f.Seq - d);
                        if (w == default || Math.Abs(w.Value - f.V) > tol) mismatch[d]++;
                    }
                }
                // The end is read once the tween has had its time: on a loaded runner (Windows CI) the 800 ms window can close
                // before a stalled frame lands, so there the read waits up to 2 s more for the target (a tween stuck short
                // fails). Elsewhere the end is read at once, as before (PR #29 L13).
                var endWait = System.Diagnostics.Stopwatch.StartNew();
                var endGraceMs = OperatingSystem.IsWindows() ? 2000 : 0;
                while (Math.Abs(AnimPlatform.Read(subject, channel) - target) > tol && endWait.ElapsedMilliseconds < endGraceMs) await Task.Delay(50);
                var end = AnimPlatform.Read(subject, channel);
                if (endWait.ElapsedMilliseconds >= 50) log.Add($"{channel}: the end read waited {endWait.ElapsedMilliseconds} ms past the window");
                var changes = frames.Zip(frames.Skip(1)).Count(p => Math.Abs(p.First.V - p.Second.V) > 1e-6);
                // The count's positive control, as Transition_EnterExit's enter has it: the sampler saw the tween's span. A
                // stall of the UI thread for half the tween or more (from the change, the frames until the target) leaves a
                // real tween too few changes, as MAUI's ticker doesn't catch up (C2): on Windows CI 3 writes and 2 changes
                // (the flake ledger, round 2). There the count can't tell a tween from a jump, and (a) is the evidence: a jump
                // shows the target in its first moved frame.
                var toTarget = sampled.FindIndex(f => Math.Abs(f.Values[0] - target) <= tol);
                var stallMs = sampled.Count > 0 ? sampled[0].WallMs - actionWall : 0.0;
                for (var i = 1; i <= (toTarget < 0 ? sampled.Count - 1 : toTarget); i++) stallMs = Math.Max(stallMs, sampled[i].WallMs - sampled[i - 1].WallMs);
                var countObservable = stallMs < 250;
                if (!countObservable) log.Add($"{channel}: a {stallMs:0} ms stall before the target: the change count isn't observable, (a) is the evidence");
                log.Add($"{channel}: start turn: ticker {(tickerWasRunning ? "running" : "idle")}, fires {turnFires}, TickCount64 +{turnTicks} ms, writes [{string.Join(", ", turnWrites.Select(v => v.ToString("0.####")))}]");
                log.Add($"{channel}: motion {(probe.Ticker.SystemEnabled ? "on" : "OFF")}; model at the end of the turn {model:0.###} (from {rest}); first moving frame {firstMove} value {frames[firstMove].V:0.###}; " +
                    $"monotonic {monotonic}; (c) {checkedFrames} frames, mismatches offset 0: {mismatch[0]}, offset 1: {mismatch[1]}; writes {writes.Count}; changes {changes}; end {end:0.###}");
                Check(!double.IsNaN(model), $"{channel}: positive control: the model read works for a later commit");
                Check(checkedFrames >= 5, $"{channel} (c): positive control: {checkedFrames} frames were checked against the writes");
                Check(!snapped, $"{channel} (a): the first frame that moved shows the target: the change snapped");
                // (b) in C3's tick form: the start writes from, and the model holds the latest value written in the turn. On
                // Android the ticker's first fire runs inside the start (ValueAnimator.start updates synchronously), and
                // under load it carries elapsed time, as it does for plain MAUI's FadeToAsync (C18); a write needs a fire.
                Check(turnWrites.Count > 0 && Math.Abs(turnWrites[0] - rest) <= tol,
                    $"{channel} (b): the start's first write is {(turnWrites.Count > 0 ? turnWrites[0].ToString("0.###") : "missing")}, not from = {rest}");
                Check(double.IsNaN(model) || turnWrites.Count == 0 || Math.Abs(model - turnWrites[^1]) <= tol,
                    $"{channel} (b): the model holds {model:0.###} at the end of the commit's turn, not the latest write {(turnWrites.Count > 0 ? turnWrites[^1] : double.NaN):0.###}");
                Check(turnWrites.Count <= 1 + turnFires, $"{channel} (b): {turnWrites.Count} writes in the start's turn with {turnFires} ticker fires");
                Check(checkedFrames == 0 || Math.Min(mismatch[0], mismatch[1]) <= Math.Max(1, checkedFrames / 10),
                    $"{channel} (c): {Math.Min(mismatch[0], mismatch[1])} of {checkedFrames} frames don't show the latest written value");
                Check(monotonic, $"{channel}: a linear tween went backwards");
                // A jump to the end is one change (the oracle's mutant); a stalled ticker on a loaded runner (MAUI doesn't
                // catch up a stall, C2) leaves a real tween only a few: 5 writes and 4 changes once on Windows CI, so the
                // bar is 3 there and stays 5 elsewhere (PR #29 L13).
                var minChanges = OperatingSystem.IsWindows() ? 3 : 5;
                Check(!countObservable || changes >= minChanges, $"{channel}: only {changes} presentation changes (fewer than {minChanges}): it didn't animate");
                Close(target, end, $"{channel}: the end value", tol);
                c.Unmount();
                await c.Settle(150);
            }
        }
        finally
        {
            AnimDump($"Animate_Channels [{variant}]", log);
        }
    }

    /// <summary>Ten equal renders mid-tween: no attempted write and no mapping on the channel; the tween keeps moving.</summary>
    private static async Task AnimateRenderMidTween(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var opacity = 1.0;
        var other = 0;
        Element Tree() => VStack(Label($"other {other}").AutomationId("anim-other"), AnimSubject().Opacity(opacity).Animate(Curve.Linear(3000))).Padding(40);
        try
        {
            AnimMappers.Hook();
            c.Show(Tree(), AnimRegistry(variant));
            var subject = await Loaded<IView>(c, "anim-subject");
            await c.Settle(300);
            using var probe = AnimProbe(c, subject);
            using var s = new AnimSampler(() => [AnimPlatform.Read(subject, AnimChannel.Opacity)], () => probe.Seq);
            opacity = 0;
            c.Render(Tree());
            // Mid-tween: until the presented opacity is a tenth of the way down (300 ms of the 3000 ms tween), not a fixed
            // delay: on the iOS simulator CI a Task.Delay's continuation runs 100 ms late and sometimes far more, while the
            // UI thread animates on time. The long tween leaves the renders and the frames after them inside it.
            await c.WaitFor(() => AnimPlatform.Read(subject, AnimChannel.Opacity) <= 0.9, "the tween to be a tenth of the way", 3000);
            int handlerWrites = 0, mapped = 0;
            Props.Written = (o, p) => { if (ReferenceEquals(o, subject) && p == VisualElement.OpacityProperty) handlerWrites++; };
            DirectView.Written = (v, name) => { if (ReferenceEquals(v, subject) && name == nameof(IView.Opacity)) handlerWrites++; };
            AnimMappers.Mapped = (v, k) => { if (ReferenceEquals(v, subject) && k == "Opacity") mapped++; };
            try
            {
                for (var i = 0; i < 10; i++)
                {
                    other++;
                    c.Render(Tree());
                }
                var (writesDuring, mappedDuring) = (handlerWrites, mapped);
                var at = AnimClock.Ms;
                // Presented frames, not wall time (iOS once read "presentation changes in the next 300 ms 0": a late delay
                // before the renders had let the 1200 ms tween end). 18 frames are 300 ms at 60 Hz.
                while (s.Frames.Count(f => f.WallMs >= at) < 18 && AnimClock.Ms - at < 2500) await Task.Delay(16);
                var changesAfter = s.Frames.Where(f => f.WallMs >= at).Take(18).Zip(s.Frames.Where(f => f.WallMs >= at).Take(18).Skip(1)).Count(p => Math.Abs(p.First.Values[0] - p.Second.Values[0]) > 1e-6);
                var mappedAfter = mapped;
                // Positive control: a changed target is written (the handler's attempted write).
                opacity = 0.5;
                c.Render(Tree());
                var controlWrites = handlerWrites - writesDuring;
                log.Add($"ten equal renders mid-tween: attempted writes {writesDuring}, mapper invocations {mappedDuring} (the renders ran in one turn); presentation changes in the next 18 frames {changesAfter}; a changed target: {controlWrites} attempted writes");
                Equal(0, writesDuring, "attempted writes to the channel during ten equal renders");
                Equal(0, mappedDuring, "mapper invocations on the channel during ten equal renders");
                Check(changesAfter >= 3, "the tween kept moving after the renders");
                Check(controlWrites >= 1, "positive control: a changed target is an attempted write");
                Check(mappedAfter > mappedDuring, $"positive control: the mapper hook counts the tween's own writes ({mappedAfter - mappedDuring} in 18 frames)");
            }
            finally
            {
                Props.Written = null;
                DirectView.Written = null;
                AnimMappers.Mapped = null;
            }
        }
        finally
        {
            AnimDump($"Animate_RenderMidTween [{variant}]", log);
        }
    }

    /// <summary>S7–S9 with MAUI's own calls on a Reactor-animated Controls view, and CancelAnimations.</summary>
    private static async Task AnimateInterop(FixtureContext c)
    {
        var log = new List<string>();
        var opacity = 1.0;
        Element Tree() => VStack(AnimSubject().Opacity(opacity).Animate(Curve.Linear(1000))).Padding(40);
        try
        {
            c.Show(Tree());
            var subject = (VisualElement)await Loaded<IView>(c, "anim-subject");
            await c.Settle(300);
            using var probe = AnimProbe(c, subject);

            // S7: the app starts FadeToAsync while Reactor's tween runs: Reactor stops writing; the app's ends at its target.
            using (var writes = new AnimWrites(subject, RChannel.Opacity, () => probe.Seq))
            {
                opacity = 0;
                c.Render(Tree());
                await Task.Delay(250);
                Check(writes.Count > 0, "positive control: Reactor's tween wrote before the app took over");
                var app = subject.FadeToAsync(0.8, 400);
                var reactorBefore = writes.Count;
                await Task.Delay(700);
                log.Add($"S7: Reactor writes after the app's start {writes.Count - reactorBefore}; app task {(app.IsCompleted ? app.Result.ToString() : "pending")}; value {subject.Opacity:0.00}");
                Equal(0, writes.Count - reactorBefore, "Reactor writes after the app's same-handle start");
                Close(0.8, subject.Opacity, "the app's animation ends at its target", 0.01);
            }

            // S8 and S9: an app animation running; a declared change (immediate) aborts it and its value stays.
            var task = subject.FadeToAsync(0.2, 1000);
            await Task.Delay(250);
            opacity = 0.6;
            c.Render(VStack(AnimSubject().Opacity(opacity)).Padding(40));
            await Task.Delay(900);
            log.Add($"S9: the app's task {(task.IsCompleted ? task.Result.ToString() : "pending")} (true = cancelled); value {subject.Opacity:0.00}");
            Check(task.IsCompleted && task.Result, "S9: the declared change aborted the app's animation");
            Close(0.6, subject.Opacity, "S9: the declared value stays", 0.01);

            // CancelAnimations mid-tween: the value holds; the next change animates from it.
            c.Render(Tree());
            await c.Settle(200);
            opacity = 1;
            c.Render(Tree());
            await Task.Delay(300);
            subject.CancelAnimations();
            var held = subject.Opacity;
            await Task.Delay(400);
            var after = subject.Opacity;
            using (var writes = new AnimWrites(subject, RChannel.Opacity, () => probe.Seq))
            {
                opacity = 0;
                c.Render(Tree());
                await Task.Delay(200);
                var first = writes.Values.Count > 0 ? writes.Values[0].Value : double.NaN;
                log.Add($"CancelAnimations at 300 ms: held {held:0.00}, 400 ms later {after:0.00}; the next change's first write {first:0.00}");
                Close(held, after, "CancelAnimations holds the value", 0.01);
                Close(held, first, "the next change starts from the held presentation", 0.15);
            }
            await c.Settle(1000);
        }
        finally
        {
            AnimDump("Animate_Interop [controls]", log);
        }
    }

    /// <summary>A component whose cleanup time is recorded, wrapping the element it's given.</summary>
    private sealed class AnimCleanupProbe : Component<(string Id, Func<Element> Body)>
    {
        public static readonly Dictionary<string, double> CleanedAt = [];

        public override Element Render()
        {
            var id = Props.Id;
            UseEffect(() => () => CleanedAt[id] = AnimClock.Ms, Array.Empty<object>());
            return Props.Body();
        }
    }

    private static Element AnimInLayout(string layout, Element?[] kids)
    {
        kids = [.. kids.Select((k, i) => k is ViewElement ve
            ? layout == "Grid" ? (Element)(ve with { Modifiers = (ve.Modifiers ?? new()) with { GridColumn = i } })
            : layout == "AbsoluteLayout" ? ve with { Modifiers = (ve.Modifiers ?? new()) with { AbsoluteBounds = new Rect(i * 130, 0, 120, 160) } }
            : ve
            : k)];
        return layout switch
        {
            "VStack" => VStack(6, kids),
            "HStack" => HStack(6, kids),
            "Grid" => Grid("Auto", "Auto,Auto,Auto,Auto,Auto", kids),
            "FlexLayout" => FlexLayout(kids),
            _ => AbsoluteLayout(kids),
        };
    }

    /// <summary>
    /// Enters at the first and a later mount (C3's (a) and (b)), exits in each list layout (siblings keep their frames, one
    /// native removal at finalization, the cleanup after the exit), and a mixed-root ghost whose natives are each released once.
    /// </summary>
    private static async Task TransitionEnterExit(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            // Enters.
            foreach (var mode in new[] { "first mount", "later mount" })
            {
                var present = mode == "first mount";
                Element Tree() => VStack(8, Label("anchor").AutomationId("anim-anchor"),
                    present ? AnimSubject().Transition(Transition.Fade + Transition.Scale(0.5f), Curve.Linear((Environment.GetEnvironmentVariable("REACTOR_DIAG") ?? "").Contains("enter-2000", StringComparison.Ordinal) ? 2000 : 500)) : null).Padding(40);
                using var s0 = new AnimSampler(() => c.TryFind<IView>(v => v.AutomationId == "anim-subject") is { Handler: not null } v
                    ? [AnimPlatform.Read(v, AnimChannel.Opacity), AnimPlatform.Read(v, AnimChannel.Opacity, presented: false), AnimPlatform.Read(v, AnimChannel.Scale)]
                    : [double.NaN, double.NaN, double.NaN], () => 0);
                if (!present)
                {
                    c.Show(Tree(), AnimRegistry(variant));
                    await Loaded<IView>(c, "anim-anchor");
                    await c.Settle(300);
                }
                await Task.Delay(100);
                var at = AnimClock.Ms;
                present = true;
                if (mode == "first mount") c.Show(Tree(), AnimRegistry(variant));
                else c.Render(Tree());
                var subject = c.TryFind<IView>(v => v.AutomationId == "anim-subject");
                var model = subject is null ? double.NaN : AnimPlatform.Read(subject, AnimChannel.Opacity, presented: false);
                // The enter is read once it reached rest on the platform, not at a fixed delay: on a loaded Windows runner a
                // 500 ms enter was still at 0.46–0.91 800 ms after the render (the sampler seeing 15–23 frames where it sees
                // 50; the flake ledger, round 2). A tween that never reaches rest still fails below, after 5 s.
                await Task.Delay(800);
                var restWait = global::System.Diagnostics.Stopwatch.StartNew();
                while (restWait.ElapsedMilliseconds < 5000
                    && (c.TryFind<IView>(v => v.AutomationId == "anim-subject") is not { Handler: not null } shown
                        || AnimPlatform.Read(shown, AnimChannel.Opacity) < 0.99 || Math.Abs(AnimPlatform.Read(shown, AnimChannel.Scale) - 1) > 0.01))
                    await Task.Delay(16);
                if (restWait.ElapsedMilliseconds >= 50) log.Add($"enter at the {mode}: rest reached {restWait.ElapsedMilliseconds} ms past the 800 ms read");
                var sampled = s0.Frames.Where(f => f.WallMs >= at && !double.IsNaN(f.Values[0])).ToList();
                var frames = sampled.Select(f => f.Values[0]).ToList();
                var flashes = frames.TakeWhile(v => v < 0.999).Count() == 0 && frames.Count > 0 ? 1 : 0;
                var rising = frames.Count(v => v > 0.05 && v < 0.95);
                // The mid-way count's positive control: the sampler saw the tween's span. A stall of the UI thread as long as
                // most of the tween (once on the Windows runner: 18 frames in 800 ms, 0 then 1) leaves a real tween no frame
                // between start and rest, as MAUI's ticker doesn't catch up (C2); there the count can't tell a tween from a
                // jump, and the start frame (a) is the evidence: a jump shows the rest value first.
                var toRest = sampled.FindIndex(f => f.Values[0] >= 0.95);
                // From the render, not from the first sample: a mount that held the UI thread (the subject's first frame
                // came after the tween's start) is a stall too (Windows CI, twice: frames "0 1 1 1" and "0 0.91 0.91").
                var stallMs = sampled.Count > 0 ? sampled[0].WallMs - at : 0.0;
                for (var i = 1; i <= (toRest < 0 ? sampled.Count - 1 : toRest); i++) stallMs = Math.Max(stallMs, sampled[i].WallMs - sampled[i - 1].WallMs);
                var observable = stallMs < 300;
                if (!observable) log.Add($"enter at the {mode}: a {stallMs:0} ms stall before rest: the mid-way count isn't observable, the start frame is the evidence");
                subject ??= c.ById<IView>("anim-subject");
                log.Add($"enter at the {mode}: model at the end of the turn {model:0.###}; frames {frames.Count} (the first {(sampled.Count > 0 ? sampled[0].WallMs - at : double.NaN):0} ms after the render, the longest gap to rest {stallMs:0} ms), first {string.Join(" ", frames.Take(4).Select(v => v.ToString("0.##")))}, mid-way frames {rising}; end {AnimPlatform.Read(subject, AnimChannel.Opacity):0.##} scale {AnimPlatform.Read(subject, AnimChannel.Scale):0.##}");
                Check(flashes == 0, $"enter at the {mode} (a): the first presented frame shows the rest value (a flash)");
                Check(double.IsNaN(model) || model < 0.05, $"enter at the {mode} (b): the model holds {model:0.##} at the end of the turn, not the start state 0");
                Check(!observable || rising >= 5, $"enter at the {mode}: only {rising} frames between start and rest");
                Check(observable || frames.Count > 0 && frames[0] < 0.05, $"enter at the {mode}: after a stall, the first presented frame is {(frames.Count > 0 ? frames[0] : double.NaN):0.##}, not the start 0");
                // The enter's length, now that its end isn't read at a fixed time: the first frame at rest on both channels
                // comes within the tween's 500 ms plus the frames' lateness (each frame's delay past a 60 Hz period, which a
                // loaded runner's ticker doesn't make up) plus 250 ms. A tween two or more times as long, on either channel,
                // fails it on a healthy runner.
                var restIndex = sampled.FindIndex(f => f.Values[0] >= 0.99 && Math.Abs(f.Values[2] - 1) <= 0.01);
                var lateness = sampled.Count > 0 ? Math.Max(0, sampled[0].WallMs - at - 17) : 0.0;
                for (var i = 1; i <= restIndex; i++) lateness += Math.Max(0, sampled[i].WallMs - sampled[i - 1].WallMs - 17);
                var restMs = restIndex >= 0 ? sampled[restIndex].WallMs - at : double.NaN;
                var opacityRest = sampled.FindIndex(f => f.Values[0] >= 0.99);
                var scaleRest = sampled.FindIndex(f => Math.Abs(f.Values[2] - 1) <= 0.01);
                log.Add($"enter at the {mode}: at rest {restMs:0} ms after the render (opacity {(opacityRest >= 0 ? sampled[opacityRest].WallMs - at : double.NaN):0} ms, "
                    + $"scale {(scaleRest >= 0 ? sampled[scaleRest].WallMs - at : double.NaN):0} ms), the frames' lateness {lateness:0} ms");
                Check(restIndex >= 0, $"enter at the {mode}: no sampled frame at rest on both opacity and scale (the frames' lateness {lateness:0} ms): the enter ran long");
                Check(restMs <= 500 + lateness + 250,
                    $"enter at the {mode}: at rest {restMs:0} ms after the render, past 500 ms + {lateness:0} ms of late frames + 250 ms: the enter ran long");
                Close(1, AnimPlatform.Read(subject, AnimChannel.Opacity), $"enter at the {mode}: ends at rest", 0.01);
                Close(1, AnimPlatform.Read(subject, AnimChannel.Scale), $"enter at the {mode}: ends at rest scale", 0.01);
                c.Unmount();
                await c.Settle(150);
            }

            // Exits in each list layout. The exit's state is read once it is visibly playing, and its end once it finalized,
            // not at fixed delays: on the iOS simulator CI a Task.Delay's continuation runs about 100 ms late and sometimes
            // past a 500 ms exit's end while the UI thread animates on time (the ghost finalized at 513 ms, the "250 ms" read
            // found it gone). The 1500 ms exit leaves the polls' own lateness inside it.
            const int exitMs = 1500;
            foreach (var layout in new[] { "VStack", "HStack", "Grid", "FlexLayout", "AbsoluteLayout" })
            {
                var present = true;
                Element Tree() => VStack(AnimInLayout(layout,
                [
                    Label("a").AutomationId("a").Size(100, 50),
                    present ? Component<AnimCleanupProbe, (string, Func<Element>)>(("x", () => AnimSubject().Transition(Transition.Fade, Curve.Linear(exitMs)))).WithKey("x") : null,
                    Label("b").AutomationId("b").Size(100, 50),
                ])).Padding(30);
                AnimCleanupProbe.CleanedAt.Clear();
                c.Show(Tree(), AnimRegistry(variant));
                var subject = await Loaded<IView>(c, "anim-subject");
                var b = c.ById<IView>("b");
                // The fade is the subject's enter too: the exit starts from rest, once the enter has ended.
                await c.WaitFor(() => AnimPlatform.Read(subject, AnimChannel.Opacity) >= 0.999, $"{layout}: the subject's enter to end", exitMs + 3000);
                await c.Settle(300);
                var parent = (IVisualTreeElement)subject.Parent!;
                var countBefore = parent.GetVisualChildren().Count;
                var (frameA, frameB) = (Platform.WindowFrame(c.ById<IView>("a")), Platform.WindowFrame(b));
                var at = AnimClock.Ms;
                present = false;
                c.Render(Tree());
                // Until the presented opacity leaves the rest value: the exit is playing (NaN, a removed native, ends it too).
                while (AnimPlatform.Read(subject, AnimChannel.Opacity) >= 0.95 && AnimClock.Ms - at < exitMs) await Task.Delay(16);
                var readAt = AnimClock.Ms - at;
                var midOpacity = AnimPlatform.Read(subject, AnimChannel.Opacity);
                var kept = Platform.WindowFrame(c.ById<IView>("a")) == frameA && Platform.WindowFrame(b) == frameB;
                var countDuring = parent.GetVisualChildren().Count;
                var cleanedDuring = AnimCleanupProbe.CleanedAt.ContainsKey("x");
                // Again past the exit's middle: the ghost still holds its place deep into the exit, not only at its start.
                while (AnimPlatform.Read(subject, AnimChannel.Opacity) > 0.5 && AnimClock.Ms - at < exitMs) await Task.Delay(16);
                var lateAt = AnimClock.Ms - at;
                var lateOpacity = AnimPlatform.Read(subject, AnimChannel.Opacity);
                var keptLate = Platform.WindowFrame(c.ById<IView>("a")) == frameA && Platform.WindowFrame(b) == frameB;
                var countLate = parent.GetVisualChildren().Count;
                var cleanedLate = AnimCleanupProbe.CleanedAt.ContainsKey("x");
                // Until the ghost finalized (its cleanup ran and its native left), then a layout pass for b.
                while ((!AnimCleanupProbe.CleanedAt.ContainsKey("x") || parent.GetVisualChildren().Count == countBefore) && AnimClock.Ms - at < exitMs + 3000)
                    await Task.Delay(16);
                await c.Settle(200);
                var countAfter = parent.GetVisualChildren().Count;
                var cleanedAfter = AnimCleanupProbe.CleanedAt.TryGetValue("x", out var cleanedAt) ? cleanedAt - at : double.NaN;
                var bMoved = Platform.WindowFrame(b) != frameB;
                log.Add($"exit in {layout}: at {readAt:0} ms opacity {midOpacity:0.##}, at {lateAt:0} ms {lateOpacity:0.##}, siblings kept their frames {kept}/{keptLate}, children {countBefore} → {countDuring}/{countLate} → {countAfter}, cleanup during {cleanedDuring}/{cleanedLate}, cleanup at {cleanedAfter:0} ms; b moved after {bMoved}");
                Check(midOpacity is > 0.05 and < 0.95, $"{layout}: the exit is playing at {readAt:0} ms (opacity {midOpacity:0.##})");
                Check(lateOpacity is > 0.05 and <= 0.5, $"{layout}: the exit is past its middle and still playing at {lateAt:0} ms (opacity {lateOpacity:0.##})");
                Check(kept && keptLate, $"{layout}: the siblings moved during the exit (at its start {kept}, past its middle {keptLate})");
                Equal(countBefore, countDuring, $"{layout}: children during the exit");
                Equal(countBefore, countLate, $"{layout}: children past the exit's middle");
                Check(!cleanedLate, $"{layout}: the cleanup ran before the exit's middle");
                Equal(countBefore - 1, countAfter, $"{layout}: children after finalization (one native removed)");
                Check(!cleanedDuring && cleanedAfter >= exitMs * 0.9, $"{layout}: the cleanup ran at {cleanedAfter:0} ms, not after the exit");
                Check(layout is "AbsoluteLayout" || bMoved, $"{layout}: positive control: b moves once the ghost leaves");
                c.Unmount();
                await c.Settle(150);
            }

            // A mixed-root ghost whose parent dies late (F1): each native released once.
            var registry = AnimRegistry(variant);
            var release = registry.ReleaseNative;
            var released = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
            registry.ReleaseNative = native =>
            {
                released[native] = released.GetValueOrDefault(native) + 1;
                release?.Invoke(native);
            };
            var show = true;
            var stackShown = true;
            Element Mixed() => stackShown ? VStack(Label("anchor").AutomationId("anim-anchor"),
                show ? Component<AnimCleanupProbe, (string, Func<Element>)>(("mixed", () => Group(
                    Label("P").AutomationId("P"),
                    Label("X1").AutomationId("X1").Transition(Transition.Fade, Curve.Linear(200)),
                    Label("X2").AutomationId("X2").Transition(Transition.Fade, Curve.Linear(1500))))).WithKey("mixed") : null).Padding(30)
                : Label("gone").AutomationId("gone");
            c.Show(Mixed(), registry);
            await Loaded<IView>(c, "X2");
            var natives = new[] { "P", "X1", "X2" }.ToDictionary(id => id, id => (object)c.ById<IView>(id));
            await c.Settle(300);
            show = false;
            var hiddenAt = AnimClock.Ms;
            c.Render(Mixed());
            // The parent is replaced once X1's 200 ms exit ended (its native left the stack), while X2's 1500 ms exit plays:
            // not at a fixed 500 ms, which a loaded Windows runner passed with X1's exit still playing (X1 then went with
            // its ancestor: "X1 released through the ledger: 0"; the flake ledger, round 2).
            var stack = (IVisualTreeElement)c.ById<IView>("anim-anchor").Parent!;
            bool InStack(string id) => stack.GetVisualChildren().Any(v => ReferenceEquals(v, natives[id]));
            while (InStack("X1") && AnimClock.Ms - hiddenAt < 1200) await Task.Delay(16);
            var replacedAt = AnimClock.Ms - hiddenAt;
            Check(!InStack("X1") && InStack("X2"), $"F1's premise: X1's exit ended and X2's still plays when the parent is replaced ({replacedAt:0} ms; X1 in the stack {InStack("X1")}, X2 {InStack("X2")})");
            await Task.Delay(Math.Max(0, 500 - (int)replacedAt));
            replacedAt = AnimClock.Ms - hiddenAt;
            stackShown = false;
            c.Render(Mixed());
            await Task.Delay(400);
            var counts = natives.ToDictionary(kv => kv.Key, kv => released.GetValueOrDefault(kv.Value));
            var x2Handler = ((IView)natives["X2"]).Handler is not null;
            log.Add($"mixed-root ghost, parent replaced at {replacedAt:0} ms: releases {string.Join(", ", counts.Select(kv => $"{kv.Key} {kv.Value}"))} (X2 still attached: released with its ancestor, handler afterwards {x2Handler}); natives released twice {released.Count(kv => kv.Value > 1)}");
            // P (plain) and X1 (exit done) were detached into the ledger: released once each through it. X2 was still in
            // the native list: the ancestor's release takes it with its subtree, and the ledger doesn't release it again.
            Equal(1, counts["P"], "F1: P released through the ledger");
            Equal(1, counts["X1"], "F1: X1 released through the ledger");
            Check(counts["X2"] <= 1 && !x2Handler, $"F1: X2 released {counts["X2"]}×, handler afterwards {x2Handler}");
            Check(released.All(kv => kv.Value == 1), "F1: a native was released twice");
            c.Unmount();
        }
        finally
        {
            AnimDump($"Transition_EnterExit [{variant}]", log);
        }
    }

    /// <summary>
    /// C8 through the engine: taps at the ghost and its descendants reach nothing, the proxies don't list it, a focused
    /// Entry inside it loses focus, and a returning-key replacement beside it is listed, focusable and tappable.
    /// </summary>
    private static async Task GhostIsolation(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            var clicks = new Dictionary<string, int> { ["g-button"] = 0, ["r-button"] = 0, ["a"] = 0 };
            var mode = "ghost";
            Element Ghost() => VStack(Label("ghost label").AutomationId("g-label"), Button("g-button", () => clicks["g-button"]++).AutomationId("g-button"),
                Entry("ghost entry").AutomationId("g-entry")).BackgroundColor(MColors.LightPink).AutomationId("ghost").Transition(Transition.Fade, Curve.Linear(4000)).WithKey("g");
            Element Back() => VStack(Button("r-button", () => clicks["r-button"]++).AutomationId("r-button"), Entry("r-entry").AutomationId("r-entry")).AutomationId("back").WithKey("g");
            Element Tree() => VStack(6, Button("a", () => clicks["a"]++).AutomationId("a"),
                mode == "ghost" ? Ghost() : mode == "back" ? Back() : null, Label("b").AutomationId("b")).Padding(30);
            c.Show(Tree(), AnimRegistry(variant));
            var gEntry = await Loaded<IView>(c, "g-entry");
            var (a, b, ghost, gButton, gLabel) = (c.ById<IView>("a"), c.ById<IView>("b"), c.ById<IView>("ghost"), c.ById<IView>("g-button"), c.ById<IView>("g-label"));
            await c.Settle(300);
            var named = new Dictionary<string, IView> { ["a"] = a, ["b"] = b, ["ghost"] = ghost, ["g-button"] = gButton, ["g-label"] = gLabel, ["g-entry"] = gEntry };
            var tapBefore = await AnimTap(c, gButton, named, clicks);
            var exposedBefore = AnimExposed(gLabel);
            gEntry.Focus();
            await c.Settle(400);
            var focusedBefore = gEntry.IsFocused;

            mode = null!;
            c.Render(Tree());
            await c.Settle(300);
            var focusAfter = AnimFocus(gEntry);
            var tapGhost = await AnimTap(c, gButton, named, clicks);
            var tapLabel = await AnimTap(c, gLabel, named, clicks);
            var exposedDuring = $"label {AnimExposed(gLabel)}, button {AnimExposed(gButton)}";

            mode = "back";
            c.Render(Tree());
            var r = await Loaded<IView>(c, "r-button");
            var rEntry = await Loaded<IView>(c, "r-entry");
            await c.Settle(300);
            named["r-button"] = r;
            var ghostStill = c.TryFind<IView>(v => v.AutomationId == "ghost") is not null;
            var tapR = await AnimTap(c, r, named, clicks);
            var rFocus = rEntry.Focus();
            await c.Settle(300);
            var rFocused = rEntry.IsFocused;
            var exposedR = AnimExposed(r);
            rEntry.Unfocus();
            log.Add($"before: tap → {tapBefore}, label {exposedBefore}, entry focused {focusedBefore}; during the exit: entry {focusAfter}; tap at g-button → {tapGhost}, at g-label → {tapLabel}; {exposedDuring}; " +
                $"returning key beside the ghost (still there {ghostStill}): tap → {tapR}, Focus() {rFocus} focused {rFocused}, {exposedR}");
            Equal("g-button", tapBefore, "positive control: the ghost's button takes the tap before the exit");
            Check(exposedBefore.StartsWith("exposed", StringComparison.Ordinal), "positive control: the label is exposed before the exit");
            Check(focusedBefore, "positive control: the entry took focus before the exit");
            Check(!gEntry.IsFocused, $"the focused entry kept focus into the exit: {focusAfter}");
            Check(tapGhost != "g-button" && tapLabel != "g-button", $"a tap reached the ghost: {tapGhost}, {tapLabel}");
            Check(!AnimExposed(gLabel).StartsWith("exposed", StringComparison.Ordinal), $"the ghost's label is still exposed: {exposedDuring}");
            Check(ghostStill, "the ghost was still exiting when the returning key mounted");
            Equal("r-button", tapR, "the returning key's button takes the tap");
            Check(rFocused, "the returning key's entry takes focus");
            Check(exposedR.StartsWith("exposed", StringComparison.Ordinal), $"the returning key is exposed: {exposedR}");
        }
        finally
        {
            AnimDump($"Ghost_Isolation [{variant}]", log);
        }
    }

    /// <summary>C16's cases through <c>.Animate</c>: taps at transformed views' presented centres, and an arrange mid-tween (G4).</summary>
    private static async Task GeometryPresented(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var clicks = new Dictionary<string, int>();
        var moved = false;
        var sibling = 20.0;
        Element B(string id, Func<ButtonElement, ButtonElement> f)
        {
            clicks.TryAdd(id, 0);
            return f(Button(id, () => clicks[id]++).AutomationId(id).Size(80, 40)).Animate(Curve.Linear(300));
        }
        Element Tree() => VStack(10,
            HStack(10, B("T", b => b.Translation(moved ? 60 : 0, 0)), B("S", b => b.Scale(moved ? 0.6 : 1)), B("R", b => b.Rotation(moved ? 45 : 0))),
            VStack(Label("sibling").Height(sibling).BackgroundColor(MColors.LightYellow), B("M", b => b.Translation(moved ? 100 : 0, 0)))).Padding(20);
        try
        {
            c.Show(Tree(), AnimRegistry(variant));
            var m = await Loaded<IView>(c, "M");
            await c.Settle(400);
            var named = clicks.Keys.ToDictionary(k => k, k => c.ById<IView>(k));
            moved = true;
            c.Render(Tree());
            await c.Settle(700);
            foreach (var id in new[] { "T", "S", "R" })
            {
                var tap = await AnimTap(c, named[id], named, clicks);
                log.Add($"{id}: tap at the presented centre → {tap}; {AnimAccessibilityFrame(named[id])}");
                Equal(id, tap, $"a tap at {id}'s presented centre");
            }
            // G4: an arrange mid-tween keeps the presented translation.
            moved = false;
            c.Render(Tree());
            await c.Settle(500);
            using var probe = AnimProbe(c, m);
            using var s = new AnimSampler(() => [AnimPlatform.Read(m, AnimChannel.TranslationX)], () => probe.Seq);
            moved = true;
            c.Render(Tree());
            await Task.Delay(150);
            var at = AnimClock.Ms;
            sibling = 60;
            c.Render(Tree());
            await Task.Delay(400);
            var around = s.Frames.Where(f => f.WallMs > at - 30 && f.WallMs < at + 200).Select(f => f.Values[0]).ToList();
            var regressions = around.Zip(around.Skip(1)).Count(p => p.Second < p.First - 2);
            log.Add($"arrange mid-tween: presented translation per frame around it [{string.Join(" ", around.Select(v => v.ToString("0.#")))}]; regressions {regressions}; end {AnimPlatform.Read(m, AnimChannel.TranslationX):0.#}");
            Check(around.Count >= 3, "positive control: frames were sampled around the arrange");
            Check(regressions <= (DeviceInfo.Platform == DevicePlatform.iOS && variant == "direct" ? 1 : 0), $"the arrange reset the presented translation in {regressions} frames");
            Close(100, await AnimEnd(m, AnimChannel.TranslationX, 100, 1), "the tween ends at its target", 1);
        }
        finally
        {
            AnimDump($"Geometry_Presented [{variant}]", log);
        }
    }

    /// <summary>C9's removals mid-tween and mid-exit: nothing throws, Reactor stops writing, the natives are collected.</summary>
    private static async Task TransitionTornDown(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
#if WINDOWS
            // XAML keeps the element under the pointer, and through MAUI's handler the view and the stack holding it, alive
            // until the pointer moves: a plain MAUI stack removed whole under a resting pointer isn't collected either
            // (W43.4-6). An earlier fixture's input leaves the pointer over the window, so it goes to the screen's corner.
            WinNative.Send(WinNative.MoveTo(1, 1));
            await c.Settle(200);
#endif
            // The collection oracle's positive control: a plain MAUI label removed from its layout is collected within the
            // same rounds. Where it isn't (the platform keeps removed views alive), collection can't tell a leak from the
            // platform, and is recorded instead of asserted.
            var plainCollected = await PlainViewCollected(c);
            log.Add($"positive control: a removed plain MAUI label collected {plainCollected}");
            // The oracle needs its positive control. Where the platform keeps a removed plain view alive, collection can't
            // tell a leak from the platform: on Windows (W43: XAML keeps a tree under a resting pointer) that's a skip
            // after the other checks; elsewhere it's a failure, not a silent pass (PR #29 M3).
            if (!plainCollected && !OperatingSystem.IsWindows())
                throw new CheckFailedException("the positive control failed: a removed plain MAUI label wasn't collected");
            // Which part holds a view where an animated one isn't collected: the same subject through Reactor, not animated.
            log.Add($"a Reactor view unmounted without animation collected {await ReactorViewCollected(c, variant, replace: false)}; " +
                $"with the window's content then replaced, as the plain control's is, {await ReactorViewCollected(c, variant, replace: true)}");
            foreach (var what in new[] { "tween", "exit" })
            {
                var show = true;
                var opacity = 1.0;
                Element Tree() => VStack(show ? AnimSubject().Opacity(opacity).Animate(Curve.Linear(1500)).Transition(Transition.Fade, Curve.Linear(1500)) : null,
                    Label("anchor").AutomationId("anim-anchor")).Padding(30);
                c.Show(Tree(), AnimRegistry(variant));
                var weak = await AnimTornDownStart(c, what, () => { if (what == "tween") opacity = 0; else show = false; c.Render(Tree()); });
                var (writesAfter, errors) = (weak.WritesAfter, c.UnhandledErrors.Count);
                var collected = false;
                // WinUI releases a removed element's native object (and so its managed wrapper) only after XAML's own
                // passes let go of it, frames later: Windows waits longer for the same outcome (spec 908).
                var rounds = OperatingSystem.IsWindows() ? 25 : 6;
                var round = 0;
                for (; round < rounds && !collected; round++)
                {
                    await Task.Delay(200);
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    collected = !weak.Native.IsAlive;
                }
                log.Add($"{what} torn down by the root's unmount at 250 ms: writes after {writesAfter}, errors {errors}, collected {collected} (after {round} rounds)");
                Equal(0, errors, $"{what}: errors after the unmount");
                Equal(0, writesAfter, $"{what}: Reactor writes after the unmount");
                if (plainCollected) Check(collected, $"{what}: the native wasn't collected after the unmount");
            }
            if (!plainCollected)
                throw new SkipException("the collection oracle's positive control failed (a removed plain MAUI label stayed alive), so collection wasn't checked; errors and writes after the unmount were");
        }
        finally
        {
            AnimDump($"Transition_TornDown [{variant}]", log);
        }
    }

    private sealed record TornDown(WeakReference Native, int WritesAfter);

    /// <summary>
    /// A tween's end value, read once it has had its time: MAUI's ticker doesn't catch up a stall (C2), so on a loaded
    /// runner the end lands later than the duration says. Waits up to 2 s more for the target, then reads (a tween stuck
    /// short of it still fails).
    /// </summary>
    private static async Task<double> AnimEnd(IView view, AnimChannel channel, double target, double tolerance)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (Math.Abs(AnimPlatform.Read(view, channel) - target) > tolerance && clock.ElapsedMilliseconds < 2000) await Task.Delay(50);
        return AnimPlatform.Read(view, channel);
    }

    private static async Task<string> ReactorViewCollected(FixtureContext c, string variant, bool replace)
    {
        c.Show(VStack(AnimSubject(), Label("anchor").AutomationId("anim-anchor")).Padding(30), AnimRegistry(variant));
        var (weak, state) = await ReactorViewUnmounted(c);
        if (replace) c.ShowNative(new Microsoft.Maui.Controls.Label { Text = "between" });
        for (var round = 0; round < (OperatingSystem.IsWindows() ? 25 : 6); round++)
        {
            await Task.Delay(200);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if (!weak.IsAlive) return $"True ({state})";
        }
        return $"False ({state})";
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<(WeakReference, string)> ReactorViewUnmounted(FixtureContext c)
    {
        var subject = await Loaded<IView>(c, "anim-subject");
        await c.Settle(300);
        var weak = new WeakReference(subject);
        c.Unmount();
        await Task.Delay(800);
        // What the removal left: the handler (Reactor disconnects a removed view's handlers at its unload) and the load.
        var state = $"{subject.GetType().Name}: handler {(subject.Handler is null ? "disconnected" : "still connected")}, loaded {(subject as VisualElement)?.IsLoaded}";
        return (weak, state);
    }

    private static async Task<bool> PlainViewCollected(FixtureContext c)
    {
        var weak = await PlainViewShownThenRemoved(c);
        var rounds = OperatingSystem.IsWindows() ? 25 : 6;
        for (var round = 0; round < rounds; round++)
        {
            await Task.Delay(200);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if (!weak.IsAlive) return true;
        }
        return false;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> PlainViewShownThenRemoved(FixtureContext c)
    {
        var label = new Microsoft.Maui.Controls.Label { Text = "plain" };
        var layout = new VerticalStackLayout { Padding = new Thickness(30) };
        layout.Add(label);
        c.ShowNative(layout);
        await c.WaitFor(() => label.Handler?.PlatformView is not null && label.Width > 0, "the plain label to be laid out");
        await c.Settle(300);
        var weak = new WeakReference(label);
        layout.Remove(label);
        await Task.Delay(800);
        c.ShowNative(new Microsoft.Maui.Controls.Label { Text = "between" });
        return weak;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<TornDown> AnimTornDownStart(FixtureContext c, string what, Action change)
    {
        var subject = await Loaded<IView>(c, "anim-subject");
        await c.Settle(300);
        var weak = new WeakReference(subject);
        var count = 0;
        var during = 0;
        RDriver.Written = (view, _, _) => { if (ReferenceEquals(view, weak.Target)) count++; };
        try
        {
            change();
            await Task.Delay(250);
            during = count;
            Check(during > 0, $"{what}: positive control: Reactor wrote before the unmount");
            c.Unmount();
            await Task.Delay(800);
        }
        finally
        {
            RDriver.Written = null;
        }
        return new TornDown(weak, count - during);
    }

    /// <summary>
    /// C10: no tween survives a cell's rebind; an equal-target rebind shows B's declared values, also after app-only
    /// animations through the cell's view, mid-animation and after completion (F2).
    /// </summary>
    // Default cells remount per item (a keyed tree: retirement); ReuseItemTrees rebinds the same views (§3.4.6). One
    // fixture per mode, so a mode this platform can't reach skips on its own (pr-review).
    private static async Task AnimationCells(FixtureContext c, string variant, bool reuse)
    {
        var log = new List<string>();
        try
        {
            await AnimationCellsMode(c, variant, reuse, log);
        }
        finally
        {
            AnimDump($"Animation_Cells{(reuse ? "Reuse" : "")} [{variant}]", log);
        }
    }

    private static string? AnimItem(IView view) => (view as Microsoft.Maui.IText)?.Text;

    private static IView[] AnimCellViews(FixtureContext c) =>
        [.. c.FindAll<IView>(v => v.Handler is not null && AnimItem(v) is { } text && text.StartsWith("item ", StringComparison.Ordinal))];

    /// <summary>Scrolls the list to its end and to its middle, and checks that the scrolls realized the far items.</summary>
    private static async Task AnimScrollAway(FixtureContext c, Microsoft.Maui.Controls.CollectionView cv)
    {
        int Highest() => AnimCellViews(c).Select(v => int.Parse(AnimItem(v)!["item ".Length..], System.Globalization.CultureInfo.InvariantCulture)).DefaultIfEmpty(-1).Max();
        cv.ScrollTo(199, position: ScrollToPosition.End, animate: true);
        await c.WaitFor(() => Highest() >= 190, "the list to scroll to its end", 4000);
        await c.Settle(300);
        cv.ScrollTo(100, position: ScrollToPosition.Start, animate: true);
        await c.Settle(1000);
        await AnimCellsBound(c);
    }

    /// <summary>
    /// Until the list's cells kept their items from one turn to a later one, so the caller's reads (in its turn) see
    /// every bind committed. A cell the platform binds in the read's own turn (Mac Catalyst prefetches the next cells in
    /// idle turns) shows its new item only once Core Animation commits that turn: its presentation layer read there
    /// still holds the previous item's value (CI: "item 98 0.3", the model 1).
    /// </summary>
    private static async Task AnimCellsBound(FixtureContext c)
    {
        string Bindings() => string.Join(",", AnimCellViews(c).Select(v => $"{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(v)}:{AnimItem(v)}").Order());
        var previous = Bindings();
        for (var turns = 0; turns < 60; turns++)
        {
            await Task.Delay(32);
            var now = Bindings();
            if (now == previous) return;
            previous = now;
        }
        throw new CheckFailedException("the list kept rebinding cells for 2 s after the scroll");
    }

    private static async Task AnimationCellsMode(FixtureContext c, string variant, bool reuse, List<string> log)
    {
        var mode = reuse ? "ReuseItemTrees" : "default";
        var items = Enumerable.Range(0, 200).Select(i => $"item {i}").ToList();
        var dim = false;
        Element Tree() => CollectionView(items, s => s, s => Label(s).Height(44).Opacity(dim && s.EndsWith('0') ? 0.3 : 1).Animate(Curve.Linear(3000)).AutomationId(s))
            with { ReuseItemTrees = reuse };
        c.Show(Tree(), AnimRegistry(variant));
        await Loaded<IView>(c, "item 0");
        await c.Settle(500);
        var cv = c.Find<Microsoft.Maui.Controls.CollectionView>();
        IView[] Cells() => AnimCellViews(c);
        // A 3 s tween on every tenth cell; then the list scrolls away and back. No tween survives its view's retirement or
        // rebind: every bound view shows its own item's declared value (1 for the undimmed items).
        // A view's item is its text: MAUI sets an AutomationId once, so a view kept across a rebind keeps its first one.
        var before = Cells().ToDictionary(v => v, v => AnimItem(v)!);
        dim = true;
        c.Render(Tree());
        await Task.Delay(400);
        var midTween = c.ById<IView>("item 0").Opacity;
        await AnimScrollAway(c, cv);
        var now = Cells().ToHashSet();
        var moved = before.Count(kv => !now.Contains(kv.Key) || AnimItem(kv.Key) != kv.Value);
        var wrong = Cells().Where(v => !AnimItem(v)!.EndsWith('0') && Math.Abs(AnimPlatform.Read(v, AnimChannel.Opacity) - 1) > 0.01)
            .Select(v => $"{AnimItem(v)} {AnimPlatform.Read(v, AnimChannel.Opacity):0.##}").ToList();
        var reused = before.Count(kv => now.Contains(kv.Key) && AnimItem(kv.Key) != kv.Value);
        log.Add($"[{mode}] a 3 s tween on every tenth item (item 0 at {midTween:0.##} at 400 ms), scrolled: {moved} of {before.Count} views left the list or changed item ({reused} kept and rebound); undimmed cells not at 1: [{string.Join(", ", wrong)}]");
        Check(midTween is > 0.31 and < 0.99, $"[{mode}] positive control: the tween was mid-way when the list scrolled");
        if (moved == 0 && reuse)
        {
            // Programmatic scrolls didn't recycle a kept cell here; the default mode's run checked retirement on device.
            c.Unmount();
            await c.Settle(200);
            throw new SkipException("programmatic scrolls recycled no realized view on this platform: nothing to check in ReuseItemTrees mode");
        }
        Check(moved > 0, $"[{mode}] positive control: the scroll retired or rebound a view that had been realized");
        Check(wrong.Count == 0, $"[{mode}] a tween survived a retirement or rebind: {string.Join(", ", wrong)}");

        // App-only animations (F2) on rebound views: ReuseItemTrees keeps the views, and FadeToAsync and TranslateToAsync
        // need Controls views (they aren't defined on direct views).
        if (reuse && variant == "controls")
        {
            dim = false;
            c.Render(Tree());
            await c.Settle(3200);
            var reached = 0;
            foreach (var completed in new[] { false, true })
            {
                cv.ScrollTo(0, position: ScrollToPosition.Start, animate: false);
                await c.Settle(400);
                var views = AnimCellViews(c).OfType<VisualElement>().ToDictionary(v => v, v => AnimItem((IView)v)!);
                var tasks = views.Keys.SelectMany(v => new[] { v.FadeToAsync(0.2, 1000), v.TranslateToAsync(40, 0, 1000) }).ToList();
                await Task.Delay(completed ? 1200 : 400);
                var first = views.Keys.First();
                var shownBefore = $"{first.Opacity:0.##}/{first.TranslationX:0}";
                await AnimScrollAway(c, cv);
                var rebound = views.Where(kv => kv.Key.Handler is not null && AnimItem((IView)kv.Key) != kv.Value).Select(kv => kv.Key).ToList();
                if (rebound.Count == 0)
                {
                    // The platform recycled these cells through a null binding (A→null→B): fresh trees, no view kept
                    // across a rebind, so F2 has nothing to act on here (its headless tests cover RenderRebind).
                    log.Add($"[{mode}] app-only animations, {(completed ? "completed" : "mid-animation")}: no view was rebound directly from one item to another on this platform; F2 not reachable here");
                    continue;
                }
                await Task.Delay(700);
                await AnimCellsBound(c);
                var wrongViews = rebound.Where(v => Math.Abs(AnimPlatform.Read(v, AnimChannel.Opacity) - 1) > 0.01 || Math.Abs(AnimPlatform.Read(v, AnimChannel.TranslationX)) > 1)
                    .Select(v => $"{AnimItem((IView)v)} {AnimPlatform.Read(v, AnimChannel.Opacity):0.##}/{AnimPlatform.Read(v, AnimChannel.TranslationX):0}").ToList();
                log.Add($"[{mode}] app-only FadeToAsync/TranslateToAsync on {views.Count} cell views, {(completed ? "completed" : "mid-animation")} ({shownBefore}), then scrolled: {rebound.Count} rebound, not at B's values: [{string.Join(", ", wrongViews)}]; tasks done {tasks.Count(t => t.IsCompleted)}/{tasks.Count}");
                Check(rebound.Count > 0, $"[{mode}] positive control: the list rebound at least one animated view to another item");
                Check(wrongViews.Count == 0, $"[{mode}] rebound views don't show B's declared values (1/0): {string.Join(", ", wrongViews)}");
                reached++;
            }
            if (reached == 0)
            {
                c.Unmount();
                await c.Settle(200);
                throw new SkipException("no view was rebound directly from one item to another on this platform: F2's app-only case isn't reachable here (its headless tests cover RenderRebind)");
            }
        }
        c.Unmount();
        await c.Settle(200);
    }

    /// <summary>C11's toggles: with motion reduced a change lands at once; restored, it animates; switched mid-tween, it completes.</summary>
    private static async Task AnimationReducedMotion(FixtureContext c, string variant)
    {
        // run.sh answers REACTOR-ANIM-MOTION on Android and the iOS simulator when the run opted in (REACTOR_HOST_MOTION=1).
        // Windows toggles in process (AnimHostMotion), so always.
        var hostDriven = DeviceInfo.Platform == DevicePlatform.WinUI || (DeviceInfo.Platform is var platform && (platform == DevicePlatform.Android || platform == DevicePlatform.iOS)
            && Environment.GetEnvironmentVariable("REACTOR_HOST_MOTION") == "1");
        if (!hostDriven) throw new SkipException("no host-driven motion toggle here (the iOS simulator and Android need REACTOR_HOST_MOTION=1; Mac Catalyst has none)");
        var log = new List<string>();
        var opacity = 1.0;
        var leaving = false;
        Element Tree() => VStack(AnimSubject().Opacity(opacity).Animate(Curve.Linear(1500)),
            leaving ? Label("leaving").AutomationId("anim-leaving").Transition(Transition.Exit(Transition.Fade + Transition.Slide(Edge.Left)), Curve.Linear(1500)) : null)
            .Padding(40);
        try
        {
            c.Show(Tree(), AnimRegistry(variant));
            var subject = await Loaded<IView>(c, "anim-subject");
            await c.Settle(300);
            using var probe = AnimProbe(c, subject);
            var ticker = probe.Ticker;
            Check(ticker.SystemEnabled, "the fixture starts with motion enabled");
            // Mid-tween: switched off, the tween completes at its target.
            opacity = 0;
            c.Render(Tree());
            await Task.Delay(300);
            var mid = AnimPlatform.Read(subject, AnimChannel.Opacity);
            var off = await AnimHostMotion("off", () => !ticker.SystemEnabled);
            // Windows: the system setting changes (SPI and UISettings read it), but no UISettings change event reaches the
            // app, so MAUI's ticker, which reads the setting at startup and on that event, never sees it (W36.1).
            if (!off && OperatingSystem.IsWindows())
                throw new SkipException("MAUI's Windows ticker never sees a motion change made while the app runs (no UISettings change event, W36.1)");
            if (!off) throw new SkipException("the host didn't switch motion off");
            await c.Settle(300);
            var afterOff = AnimPlatform.Read(subject, AnimChannel.Opacity);
            // Android can cancel MAUI's ticker before MAUI sees the change, and then nothing force-finishes the tween
            // (§3.12.6, plain FadeToAsync too). Reactor's watchdog lands it at its deadline (deviation 16): 1500 + 1500 ms.
            var byWatchdog = false;
            if (DeviceInfo.Platform == DevicePlatform.Android && Math.Abs(afterOff) > 0.01)
            {
                await Task.Delay(3300);
                afterOff = AnimPlatform.Read(subject, AnimChannel.Opacity);
                byWatchdog = true;
            }
            // While off: a change lands at once — in the model in the render's turn, and on screen a few frames later (the
            // presentation layer follows the model only once Core Animation commits, which a busy run loop can delay
            // past the dispatcher barrier; a 1500 ms tween would show ≈ 0.05 there).
            opacity = 0.7;
            c.Render(Tree());
            var immediateModel = AnimPlatform.Read(subject, AnimChannel.Opacity, presented: false);
            await c.Drain();
            await Task.Delay(100);
            var immediate = AnimPlatform.Read(subject, AnimChannel.Opacity);
            var on = await AnimHostMotion("on", () => ticker.SystemEnabled);
            await c.Settle(300);
            opacity = 0.2;
            c.Render(Tree());
            await Task.Delay(300);
            var animating = AnimPlatform.Read(subject, AnimChannel.Opacity);
            log.Add($"mid-tween at {mid:0.##}, switched off: {afterOff:0.##}{(byWatchdog ? " (MAUI didn't force-finish; landed by the watchdog)" : "")}; while off a change → model {immediateModel:0.##} in its turn, shown {immediate:0.##} 100 ms later; switched back on ({on}): 300 ms into a change {animating:0.##}");
            Check(mid is > 0.05 and < 0.95, "positive control: the tween was mid-way when motion was switched off");
            Close(0, afterOff, "the tween completes at its target when motion is switched off", 0.01);
            Close(0.7, immediateModel, "with motion off a change lands at once (the model, in the render's turn)", 0.01);
            Close(0.7, immediate, "with motion off a change lands at once (shown 100 ms later, where a tween would be at ≈ 0.05)", 0.01);
            Check(animating is > 0.25 and < 0.69, $"with motion back on a change animates ({animating:0.##})");
            await c.Settle(1400);
            // Mid-exit (a compound exit): switched off, it finishes at once and the ghost leaves the layout.
            leaving = true;
            c.Render(Tree());
            await c.Settle(300);
            var leavingView = await Loaded<IView>(c, "anim-leaving");
            leaving = false;
            c.Render(Tree());
            await Task.Delay(300);
            var stillThere = c.FindAll<IView>(v => ReferenceEquals(v, leavingView)).Any();
            // Where MAUI runs its force-finish: the thread of a plain animation's last step and of its finished callback.
            var uiThread = Environment.CurrentManagedThreadId;
            int? stepThread = null, finishedThread = null;
            var probeView = (VisualElement)Application.Current!.Windows[0].Page!;
            new Microsoft.Maui.Controls.Animation(v => { if (v >= 1) stepThread = Environment.CurrentManagedThreadId; }, 0, 1)
                .Commit(probeView, "ReactorThreadProbe", 16, 5000, finished: (_, _) => finishedThread = Environment.CurrentManagedThreadId);
            await Task.Delay(50);
            var off2 = await AnimHostMotion("off", () => !ticker.SystemEnabled);
            await c.Settle(300);
            var gone = !c.FindAll<IView>(v => ReferenceEquals(v, leavingView)).Any();
            var shownOff = $"{AnimPlatform.Read(leavingView, AnimChannel.Opacity):0.##}/{AnimPlatform.Read(leavingView, AnimChannel.TranslationX):0}";
            var goneLater = gone;
            if (!gone)
            {
                await Task.Delay(3500);
                goneLater = !c.FindAll<IView>(v => ReferenceEquals(v, leavingView)).Any();
            }
            log.Add($"mid-exit: in its layout 300 ms in {stillThere}; switched off ({off2}): left the layout {gone} (shown {shownOff}; left 3.5 s later {goneLater}); " +
                $"a plain MAUI animation's force-finish: last step on {(stepThread is null ? "none" : stepThread == uiThread ? "the UI thread" : $"thread {stepThread}")}, finished on {(finishedThread is null ? "none" : finishedThread == uiThread ? "the UI thread" : $"thread {finishedThread}")}");
            Check(stillThere, "positive control: the exit was playing when motion was switched off");
            Check(off2 && gone, "a compound exit finishes when motion is switched off mid-exit, and the ghost leaves");
            await AnimHostMotion("on", () => ticker.SystemEnabled);
        }
        finally
        {
            await AnimHostMotion("on", () => true, 0);
            AnimDump($"Animation_ReducedMotion [{variant}]", log);
        }
    }

    /// <summary>C13: a theme switch over 300 themed labels during a tween, and a themed opacity that animates under its host's own configuration.</summary>
    private static async Task AnimationThemeMidTween(FixtureContext c, string variant)
    {
        var app = Application.Current!;
        var original = app.UserAppTheme;
        var log = new List<string>();
        var opacity = 1.0;
        var red = Color.FromArgb("#FF0000");
        var blue = Color.FromArgb("#0000FF");
        Element Tree() => VStack(
            AnimSubject().Opacity(opacity).Animate(Curve.Linear(600)),
            Label("themed opacity").Size(120, 30).AutomationId("anim-themed").Themed(LookProperties.View.Opacity, AppThemeValue.Of(1.0, 0.4)).Animate(Curve.Linear(600)),
            Grid(string.Join(",", Enumerable.Repeat("*", 20)), string.Join(",", Enumerable.Repeat("*", 15)),
                [.. Enumerable.Range(0, 300).Select(i => Label($"{i}").FontSize(8).TextColor(AppThemeValue.Of(red, blue)).Grid(i / 15, i % 15).AutomationId(i == 0 ? "themed-0" : $"t{i}"))]));
        try
        {
            app.UserAppTheme = AppTheme.Light;
            c.Show(Tree(), AnimRegistry(variant));
            var subject = await Loaded<IView>(c, "anim-subject");
            var themedOpacity = await Loaded<IView>(c, "anim-themed");
            var themed = await Loaded<IView>(c, "themed-0");
            await c.Settle(500);
            using var probe = AnimProbe(c, subject);
            using var s = new AnimSampler(() => [AnimPlatform.Read(subject, AnimChannel.Opacity), AnimPlatform.Read(themedOpacity, AnimChannel.Opacity)], () => probe.Seq);
            opacity = 0;
            c.Render(Tree());
            await Task.Delay(300);
            var switchAt = AnimClock.Ms;
            var writesInSwitch = 0;
            RDriver.Written = (view, _, _) => { if (ReferenceEquals(view, subject)) writesInSwitch++; };
            try
            {
                app.UserAppTheme = AppTheme.Dark;
            }
            finally
            {
                RDriver.Written = null;
            }
            await Task.Delay(700);
            var before = s.Frames.LastOrDefault(f => f.WallMs < switchAt);
            var after = s.Frames.FirstOrDefault(f => f.WallMs >= switchAt);
            // The progress the presentation advanced across the switch's frame gap, in ms of the 600 ms tween. MAUI's ticker
            // doesn't catch up a stall (C2), so it lies between none and the gap; backwards or beyond is a jump.
            var gap = before == default || after == default ? double.NaN : after.WallMs - before.WallMs;
            var advanced = before == default || after == default ? double.NaN : (before.Values[0] - after.Values[0]) * 600;
            var themedFrames = s.Frames.Where(f => f.WallMs >= switchAt).Select(f => f.Values[1]).ToList();
            var themedMid = themedFrames.Count(v => v is > 0.45 and < 0.95);
            var color = LookPlatform.TextColor(themed);
            log.Add($"switch at 300 ms of a 600 ms tween: Reactor writes to the subject inside the switch {writesInSwitch}; frame gap {gap:0.0} ms, progress advanced across it {advanced:0.0} ms; subject end {AnimPlatform.Read(subject, AnimChannel.Opacity):0.##}; " +
                $"themed opacity frames between 1 and 0.4: {themedMid}, end {AnimPlatform.Read(themedOpacity, AnimChannel.Opacity):0.##}; themed color {LookPlatform.Describe(color)}; errors {c.UnhandledErrors.Count}");
            Check(after != default, "positive control: the sampler ran across the switch");
            Equal(0, writesInSwitch, "Reactor writes to the tweening subject inside the theme switch");
            Check(double.IsNaN(advanced) || (advanced >= -2 && advanced <= gap + 20), $"the tween's progress moved {advanced:0} ms across a {gap:0} ms frame gap");
            Close(0, await AnimEnd(subject, AnimChannel.Opacity, 0, 0.01), "the tween ends at its target", 0.01);
            Check(themedMid >= 3, $"the themed opacity didn't animate under its host's configuration ({themedMid} mid-way frames)");
            // Read at its end, not at the tween's nominal end: under load the 600 ms tween ends after the 700 ms the sampler
            // ran (Mac Catalyst, 4f-1's report and the merge report 2026-12-09: 0.48 read, 55 mid-way frames).
            Close(0.4, await AnimEnd(themedOpacity, AnimChannel.Opacity, 0.4, 0.01), "the themed opacity ends at the dark value", 0.01);
            Check(color is { } col && col.Distance(Rgba.Of(blue)) < 0.05, $"the themed labels switched: {LookPlatform.Describe(color)}");
            Equal(0, c.UnhandledErrors.Count, "errors");
        }
        finally
        {
            app.UserAppTheme = original;
            AnimDump($"Animation_ThemeMidTween [{variant}]", log);
        }
    }

    /// <summary>§3.3's port mappings against the plain-MAUI calls they replace, started in the same turn: within one frame.</summary>
    private static async Task AnimationPorts(FixtureContext c)
    {
        var log = new List<string>();
        var open = false;
        Element Tree() => VStack(10,
            Label("scrim").Size(120, 40).BackgroundColor(MColors.Gray).AutomationId("scrim").Opacity(open ? 0.8 : 0).InputTransparent(!open).Animate(Curve.Ease(800, Easing.CubicOut)),
            Label("panel").Size(120, 40).BackgroundColor(MColors.Gray).AutomationId("panel").Translation(open ? 0 : 200, 0).Animate(Curve.Ease(800, Easing.CubicOut), AnimateProperty.Offset),
            Label("needle").Size(120, 10).BackgroundColor(MColors.Black).AutomationId("needle").Rotation(open ? 90 : 0).Animate(Curve.Ease(400, Easing.SpringOut))).Padding(30);
        try
        {
            c.Show(Tree());
            var (scrim, panel, needle) = (await Loaded<IView>(c, "scrim"), c.ById<IView>("panel"), c.ById<IView>("needle"));
            var native = new VerticalStackLayout { Spacing = 10 };
            var nScrim = new MauiLabel { Text = "scrim", WidthRequest = 120, HeightRequest = 40, Opacity = 0 };
            var nPanel = new MauiLabel { Text = "panel", WidthRequest = 120, HeightRequest = 40, TranslationX = 200 };
            var nNeedle = new MauiLabel { Text = "needle", WidthRequest = 120, HeightRequest = 10 };
            native.Add(nScrim);
            native.Add(nPanel);
            native.Add(nNeedle);
            // The plain views live beside Reactor's, under the same window ticker.
            ((Layout)((VisualElement)scrim).Parent!).Add(native);
            await NativeLoaded(c, nNeedle);
            await c.Settle(300);
            using var probe = AnimProbe(c, scrim);
            using var s = new AnimSampler(() =>
            [
                AnimPlatform.Read(scrim, AnimChannel.Opacity), AnimPlatform.Read(nScrim, AnimChannel.Opacity),
                AnimPlatform.Read(panel, AnimChannel.TranslationX), AnimPlatform.Read(nPanel, AnimChannel.TranslationX),
                AnimPlatform.Read(needle, AnimChannel.Rotation), AnimPlatform.Read(nNeedle, AnimChannel.Rotation),
            ], () => probe.Seq);
            await Task.Delay(150);
            var at = AnimClock.Ms;
            open = true;
            c.Render(Tree());
            _ = nScrim.FadeToAsync(0.8, 800, Easing.CubicOut);
            _ = nPanel.TranslateToAsync(0, 0, 800, Easing.CubicOut);
            _ = nNeedle.RotateToAsync(90, 400, Easing.SpringOut);
            await Task.Delay(1000);
            var frames = s.Frames.Where(f => f.WallMs >= at).ToList();
            foreach (var (name, i, scale) in new[] { ("scrim", 0, 0.8), ("panel", 2, 200.0), ("needle", 4, 90.0) })
            {
                double worst = 0, step = 0;
                for (var k = 1; k < frames.Count; k++)
                {
                    worst = Math.Max(worst, Math.Abs(frames[k].Values[i] - frames[k].Values[i + 1]));
                    step = Math.Max(step, Math.Abs(frames[k].Values[i + 1] - frames[k - 1].Values[i + 1]));
                }
                log.Add($"{name}: frames {frames.Count}, the largest difference from the plain-MAUI call {worst:0.###} ({100 * worst / scale:0.#}% of the move), MAUI's largest step per frame {step:0.###}; end {frames[^1].Values[i]:0.##} vs {frames[^1].Values[i + 1]:0.##}");
                Check(step > 0, $"{name}: positive control: the plain-MAUI call moved");
                Check(worst <= step + AnimPlatform.Tolerance(scrim, i == 0 ? AnimChannel.Opacity : i == 2 ? AnimChannel.TranslationX : AnimChannel.Rotation),
                    $"{name}: Reactor's mapping differs from the plain-MAUI call by more than one frame's step ({worst:0.###} > {step:0.###})");
            }
            // An awaited sequence.
            var clock = Stopwatch.StartNew();
            await AnimationScope.WithAnimationAsync(Curve.Ease(200), () => { open = false; c.Render(Tree()); });
            var took = clock.ElapsedMilliseconds;
            log.Add($"WithAnimationAsync(Curve.Ease(200)) completed after {took} ms with the scrim at {AnimPlatform.Read(scrim, AnimChannel.Opacity):0.##}");
            Check(took >= 150, $"WithAnimationAsync completed after {took} ms, before its tweens");
            Close(0, AnimPlatform.Read(scrim, AnimChannel.Opacity), "the awaited scope ends with its tweens at their targets", 0.01);
        }
        finally
        {
            AnimDump("Animation_Ports [controls]", log);
        }
    }
}
