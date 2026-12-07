using System.Diagnostics;
using System.Text.Json;
using Microsoft.Maui.Animations;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Reactor.Maui.Benchmark;

/// <summary>
/// Spec 905 §3.8 premise 8, REACTOR_BENCH_MODE=anim: the animation engine's costs, each against its own control in
/// process, in rotated arms. Three legs:
/// <list type="bullet">
/// <item><c>tick</c>: the ticker's fire with N opacity tweens (1, 10, 100, 300) through Reactor (both registries) against
/// MAUI's own <c>FadeToAsync</c> over the same views and channel; time and bytes per fire.</item>
/// <item><c>fling</c>: 200 items scrolled for 3 s, with and without enter fades on the cells, both registries; frames
/// longer than 1.5× the nominal interval, the longest overall and without a garbage collection in it, the frames a
/// collection landed in, and the bytes allocated per fling.</item>
/// <item><c>rebind</c> and <c>retire</c>: a 12-host cell (4 hosts animated) rebound or unmounted with its 4 tweens in
/// flight, against the same cell with the same configuration and nothing in flight; the unanimated cell's rebind against
/// its plain render (4d-1's in-place cell update), with a second plain-render arm as the calibration.</item>
/// </list>
/// Gated by paired.py --anim.
/// </summary>
internal static class AnimBench
{
    private static readonly int[] Counts = [1, 10, 100, 300];

    public static async Task RunAsync(Grid host, Label status, Action<string> emit)
    {
        await Task.Delay(500);
        var window = host.Window ?? throw new InvalidOperationException("the benchmark page has no window");
        var manager = window.Handler?.MauiContext?.Services.GetService(typeof(IAnimationManager)) as IAnimationManager
            ?? throw new InvalidOperationException("no animation manager in the window's context");
        var warmup = BenchTiming.Iterations("REACTOR_BENCH_WARMUP", 1);
        var measured = BenchTiming.Iterations("REACTOR_BENCH_MEASURED", 5);
        emit($"REACTOR_BENCH_ENV {JsonSerializer.Serialize(new Dictionary<string, object> { ["mode"] = "anim", ["platform"] = DeviceInfo.Platform.ToString(), ["model"] = DeviceInfo.Model, ["version"] = DeviceInfo.VersionString, ["systemEnabled"] = manager.Ticker.SystemEnabled, ["maxFps"] = manager.Ticker.MaxFps })}");

        void SetRoot(object? native)
        {
            host.Clear();
            if (native is not null) host.Add((IView)native);
        }

        // ── tick ──
        var ticks = new Dictionary<string, List<(double Micros, double Bytes)>>();
        for (var iteration = 0; iteration < warmup + measured; iteration++)
            foreach (var n in Counts)
                foreach (var arm in Rotate(["maui", "controls", "direct"], iteration + n))
                {
                    status.Text = $"tick {iteration + 1}/{warmup + measured}: {n} {arm}";
                    var (micros, bytes) = await TickArm(host, manager, arm, n, SetRoot);
                    if (iteration < warmup) continue;
                    var key = $"{n}/{arm}";
                    if (!ticks.TryGetValue(key, out var list)) ticks[key] = list = [];
                    list.Add((micros, bytes));
                }
        foreach (var (key, samples) in ticks)
            emit(Line("tick", key, new
            {
                microsPerFire = Median(samples.Select(s => s.Micros)),
                bytesPerFire = Median(samples.Select(s => s.Bytes)),
                samples = samples.Select(s => new { s.Micros, s.Bytes }),
            }));

        // ── fling ──
        var flings = new Dictionary<string, List<FlingResult>>();
        var flingRuns = Math.Max(3, measured);
        for (var iteration = 0; iteration < 1 + flingRuns; iteration++)
            foreach (var registry in new[] { "controls", "direct" })
                foreach (var arm in Rotate(["none", "enter", "mauifade"], iteration))
                {
                    status.Text = $"fling {iteration + 1}/{1 + flingRuns}: {registry} {arm}";
                    var result = await FlingArm(host, registry, arm, SetRoot);
                    if (iteration == 0) continue;
                    var key = $"{registry}/{arm}";
                    if (!flings.TryGetValue(key, out var list)) flings[key] = list = [];
                    list.Add(result);
                }
        foreach (var (key, samples) in flings)
            emit(Line("fling", key, new
            {
                longFrames = Median(samples.Select(s => (double)s.Long)),
                maxFrameMs = samples.Max(s => s.Max),
                maxFrameNoGcMs = samples.Max(s => s.MaxNoGc),
                gcFrameMs = samples.SelectMany(s => s.GcFrames).Order().ToList(),
                allocatedKb = Median(samples.Select(s => s.AllocatedKb)),
                nominalMs = Median(samples.Select(s => s.Nominal)),
                frames = Median(samples.Select(s => (double)s.Frames)),
                samples = samples.Select(s => new { s.Long, s.Max, s.MaxNoGc, s.GcFrames, s.AllocatedKb, s.Nominal, s.Frames }),
            }));

        // ── rebind and retire ──
        var cells = new Dictionary<string, List<double>>();
        for (var iteration = 0; iteration < warmup + measured; iteration++)
            foreach (var registry in new[] { "controls", "direct" })
                foreach (var arm in Rotate(["plain-render", "plain-rebind", "plain-render2", "idle-rebind", "inflight-rebind", "idle-retire", "inflight-retire"], iteration))
                {
                    status.Text = $"cell {iteration + 1}/{warmup + measured}: {registry} {arm}";
                    var micros = await CellArm(host, window, registry, arm, SetRoot);
                    if (iteration < warmup) continue;
                    var key = $"{registry}/{arm}";
                    if (!cells.TryGetValue(key, out var list)) cells[key] = list = [];
                    list.AddRange(micros);
                }
        // The platform's own cost of stopping four running animations (MAUI's AbortAnimation on plain views): what any
        // rebind with tweens in flight pays before Reactor's code, the control for the in-flight arms.
        var aborts = new List<double>();
        for (var iteration = 0; iteration < warmup + measured; iteration++)
        {
            status.Text = $"abort control {iteration + 1}/{warmup + measured}";
            var micros = await MauiAbortArm(host, SetRoot);
            if (iteration >= warmup) aborts.AddRange(micros);
        }
        cells["maui/abort4"] = aborts;
        foreach (var (key, samples) in cells)
        {
            var sorted = samples.Order().ToList();
            emit(Line("cell", key, new
            {
                p50 = Percentile(sorted, 0.50),
                p95 = Percentile(sorted, 0.95),
                p99 = Percentile(sorted, 0.99),
                max = sorted[^1],
                count = sorted.Count,
            }));
        }
        emit("REACTOR_BENCH_DONE");
    }

    private static string Line(string leg, string key, object summary) =>
        $"REACTOR_BENCH_RESULT {JsonSerializer.Serialize(new Dictionary<string, object> { ["leg"] = leg, ["key"] = key, ["summary"] = summary })}";

    private static string[] Rotate(string[] arms, int by) => [.. arms.Skip(by % arms.Length), .. arms.Take(by % arms.Length)];

    private static double Median(IEnumerable<double> values)
    {
        var list = values.Order().ToList();
        return list.Count == 0 ? double.NaN : list[list.Count / 2];
    }

    private static double Percentile(List<double> sorted, double p) => sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(p * sorted.Count) - 1)];

    private const int Views = 300;

    /// <summary>N of 300 labels fade over 4 s; the fires between 0.5 and 2 s are measured (time and bytes per fire).</summary>
    private static async Task<(double Micros, double Bytes)> TickArm(Grid host, IAnimationManager manager, string arm, int n, Action<object?> setRoot)
    {
        var columns = string.Join(",", Enumerable.Repeat("*", 15));
        var rows = string.Join(",", Enumerable.Repeat("*", 20));
        ReactorRoot? root = null;
        List<VisualElement>? plain = null;
        var faded = false;
        Element Tree() => Grid(rows, columns, [.. Enumerable.Range(0, Views).Select(i =>
            Label($"{i}").FontSize(8).Grid(i / 15, i % 15).Opacity(faded && i < n ? 0 : 1).Animate(Curve.Linear(4000)))]);
        if (arm == "maui")
        {
            var grid = new Microsoft.Maui.Controls.Grid();
            for (var r = 0; r < 20; r++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            for (var col = 0; col < 15; col++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            plain = [];
            for (var i = 0; i < Views; i++)
            {
                var label = new MauiLabel { Text = $"{i}", FontSize = 8 };
                Microsoft.Maui.Controls.Grid.SetRow(label, i / 15);
                Microsoft.Maui.Controls.Grid.SetColumn(label, i % 15);
                grid.Add(label);
                plain.Add(label);
            }
            setRoot(grid);
        }
        else
        {
            root = new ReactorRoot(arm == "controls" ? MauiHandlers.CreateRegistry() : DirectHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), setRoot);
            root.Render(Tree());
        }
        await Task.Delay(600);
        using var probe = new FireProbe(manager);
        if (plain is not null)
            for (var i = 0; i < n; i++) _ = plain[i].FadeToAsync(0, 4000, Easing.Linear);
        else
        {
            faded = true;
            root!.Render(Tree());
        }
        await Task.Delay(500);
        probe.Start();
        await Task.Delay(1500);
        var result = probe.Stop();
        foreach (var view in plain ?? []) view.AbortAnimation("FadeToAsync");
        root?.Unmount();
        setRoot(null);
        await Task.Delay(300);
        return result;
    }

    /// <summary>Wraps the ticker's fire: elapsed time and allocated bytes per fire, while started.</summary>
    private sealed class FireProbe : IDisposable
    {
        private readonly ITicker _ticker;
        private readonly Action? _original;
        private bool _on;
        private readonly List<double> _micros = [];
        private readonly List<double> _bytes = [];

        public FireProbe(IAnimationManager manager)
        {
            _ticker = manager.Ticker;
            _original = _ticker.Fire;
            _ticker.Fire = Fire;
        }

        private void Fire()
        {
            if (!_on)
            {
                _original?.Invoke();
                return;
            }
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            _original?.Invoke();
            _micros.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
            _bytes.Add(GC.GetAllocatedBytesForCurrentThread() - bytes);
        }

        public void Start() => _on = true;

        public (double Micros, double Bytes) Stop()
        {
            _on = false;
            return (Median(_micros), _bytes.Count == 0 ? double.NaN : _bytes.Average());
        }

        public void Dispose() => _ticker.Fire = _original;
    }

    private static readonly List<string> Items = [.. Enumerable.Range(0, 200).Select(i => $"item {i}")];

    /// <summary>200 cells scrolled down and back over 3 s; long frames counted from the display's frame callbacks.</summary>
    /// <summary>
    /// One fling: long frames over all frames; the longest frame overall and the longest without a garbage collection in
    /// it (the ceiling's measure, spec 905 §3.12.7); the frames a collection landed in; the bytes allocated meanwhile.
    /// </summary>
    private sealed record FlingResult(int Long, double Max, double MaxNoGc, List<double> GcFrames, double AllocatedKb, double Nominal, int Frames);

    /// <param name="arm">
    /// <c>none</c>; <c>enter</c>, Reactor's enter fade; <c>mauifade</c>, the control: no Reactor animation, the cell's
    /// label (a Controls label on both registries, the only kind <c>FadeToAsync</c> takes) faded in by MAUI's own
    /// <c>FadeToAsync</c> the first time it is configured, as an enter would be.
    /// </param>
    private static async Task<FlingResult> FlingArm(Grid host, string registry, string arm, Action<object?> setRoot)
    {
        var root = new ReactorRoot(registry == "controls" ? MauiHandlers.CreateRegistry() : DirectHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), setRoot);
        var faded = new System.Runtime.CompilerServices.ConditionalWeakTable<MauiLabel, object>();
        root.Render(CollectionView(Items, s => s, s => arm switch
        {
            "enter" => Label(s).Height(44).Transition(Transition.Fade, Curve.Ease(300)),
            "mauifade" => Label(s).Height(44).Set<LabelElement, MauiLabel>(label =>
            {
                if (faded.TryGetValue(label, out _)) return;
                faded.Add(label, label);
                label.Opacity = 0;
                _ = label.FadeToAsync(1, 300, Easing.CubicInOut);
            }),
            _ => Label(s).Height(44),
        }));
        await Task.Delay(1000);
        var list = FindCollectionView(host) ?? throw new InvalidOperationException("no CollectionView");
        using var frames = new FrameTimes();
        list.ScrollTo(199, position: ScrollToPosition.End, animate: true);
        await Task.Delay(1500);
        list.ScrollTo(0, position: ScrollToPosition.Start, animate: true);
        await Task.Delay(1500);
        var result = frames.LongFrames();
        root.Unmount();
        setRoot(null);
        await Task.Delay(400);
        return result;
    }

    private static Microsoft.Maui.Controls.CollectionView? FindCollectionView(IVisualTreeElement element)
    {
        if (element is Microsoft.Maui.Controls.CollectionView list) return list;
        foreach (var child in element.GetVisualChildren())
            if (FindCollectionView(child) is { } found) return found;
        return null;
    }

    private const int CellHosts = 12;
    private const int Animated = 4;
    private const int CellRounds = 60;

    private static readonly Curve Tweening = Curve.Linear(5000);

    // A zero duration writes at once: the idle arms keep the same .Animate configuration as the in-flight arm, so the
    // arms differ only in whether tweens run (pr-review).
    private static readonly Curve AtOnce = Curve.Linear(0);

    /// <summary>A 12-host cell: 4 labels declaring an opacity (with .Animate(curve) in animated cells), the rest plain.</summary>
    private static Element Cell(string item, Curve? curve, double opacity) => VStack(
        [.. Enumerable.Range(0, CellHosts - 1).Select(i => i < Animated
            ? curve is not null ? (Element)Label($"{item} {i}").Opacity(opacity).Animate(curve) : Label($"{item} {i}").Opacity(opacity)
            : Label($"{item} {i}"))]);

    /// <summary>
    /// One arm of the cell leg: <see cref="CellRounds"/> timed operations, each on a freshly prepared cell (its tweens
    /// started and ticking for 100 ms where the arm has them in flight). Returns microseconds per operation.
    /// </summary>
    private static async Task<List<double>> CellArm(Grid host, Window window, string registry, string arm, Action<object?> setRoot)
    {
        var times = new List<double>(CellRounds);
        var animated = arm.StartsWith("idle", StringComparison.Ordinal) || arm.StartsWith("inflight", StringComparison.Ordinal);
        var inflight = arm.StartsWith("inflight", StringComparison.Ordinal);
        for (var round = 0; round < CellRounds; round++)
        {
            var root = new ReactorRoot(registry == "controls" ? MauiHandlers.CreateRegistry() : DirectHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), setRoot);
            // Every arm makes the same renders and waits the same 100 ms before its timed operation: mount at 1, then change
            // the four hosts to 0.2 (tweening in the in-flight arms, written at once in the others), so the cell has been laid
            // out and written alike in each. (Measurement fixes: a first version yielded instead of waiting in the arms without
            // tweens, and a second rendered the change only in the in-flight arm; on Mac Catalyst a text change on a laid-out
            // label costs about three times more, and on Android the extra render made the in-flight arm the faster one.)
            var config = animated ? Tweening : null;
            root.Render(Cell("a", config, 1));
            if (round == 0) await Task.Delay(200);
            var second = inflight ? Tweening : animated ? AtOnce : null;
            root.Render(Cell("a", second, 0.2));
            await Task.Delay(100);
            // B's declared opacity and configuration equal A's, so the rebind's own work is the same in every arm but the tweens.
            var next = Cell("b", second, 0.2);
            var start = Stopwatch.GetTimestamp();
            switch (arm)
            {
                case "plain-render" or "plain-render2":
                    root.Render(next);
                    break;
                case "plain-rebind" or "idle-rebind" or "inflight-rebind":
                    root.RenderRebind(next);
                    break;
                default:
                    root.Unmount();
                    break;
            }
            times.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
            if (!arm.EndsWith("retire", StringComparison.Ordinal)) root.Unmount();
            setRoot(null);
        }
        await Task.Delay(100);
        return times;
    }

    /// <summary>12 plain labels, 4 of them running FadeToAsync for 100 ms; the time to abort those 4 animations.</summary>
    private static async Task<List<double>> MauiAbortArm(Grid host, Action<object?> setRoot)
    {
        var times = new List<double>(CellRounds);
        for (var round = 0; round < CellRounds; round++)
        {
            var stack = new VerticalStackLayout();
            var labels = Enumerable.Range(0, CellHosts - 1).Select(i => new MauiLabel { Text = $"a {i}" }).ToList();
            foreach (var label in labels) stack.Add(label);
            setRoot(stack);
            if (round == 0) await Task.Delay(200);
            for (var i = 0; i < Animated; i++) _ = labels[i].FadeToAsync(0.2, 5000);
            await Task.Delay(100);
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < Animated; i++) labels[i].AbortAnimation("FadeToAsync");
            times.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
            setRoot(null);
        }
        await Task.Delay(100);
        return times;
    }

    /// <summary>The display's frame times (CADisplayLink on Apple platforms, Choreographer on Android).</summary>
    private sealed class FrameTimes : IDisposable
    {
        private readonly List<(double Ms, int Collections, long Bytes)> _times = [];

        private void Add(double ms) => _times.Add((ms, GC.CollectionCount(0), GC.GetTotalAllocatedBytes(false)));
        private bool _stopped;
#if IOS || MACCATALYST
        private readonly CoreAnimation.CADisplayLink _link;

        public FrameTimes()
        {
            _link = CoreAnimation.CADisplayLink.Create(() => { if (!_stopped) Add(_link!.Timestamp * 1000); });
            _link.AddToRunLoop(Foundation.NSRunLoop.Main, Foundation.NSRunLoopMode.Common);
        }

        public void Dispose()
        {
            _stopped = true;
            _link.Invalidate();
        }
#elif ANDROID
        private readonly Callback _callback;

        public FrameTimes()
        {
            _callback = new Callback(this);
            Android.Views.Choreographer.Instance!.PostFrameCallback(_callback);
        }

        private sealed class Callback(FrameTimes owner) : Java.Lang.Object, Android.Views.Choreographer.IFrameCallback
        {
            public void DoFrame(long frameTimeNanos)
            {
                if (owner._stopped) return;
                owner.Add(frameTimeNanos / 1e6);
                Android.Views.Choreographer.Instance!.PostFrameCallback(this);
            }
        }

        public void Dispose() => _stopped = true;
#elif WINDOWS
        // Spec 908 (4g): XAML's per-frame event, with the frame's rendering time.
        private readonly EventHandler<object> _rendering;

        public FrameTimes()
        {
            _rendering = (_, e) =>
            {
                if (!_stopped && e is Microsoft.UI.Xaml.Media.RenderingEventArgs r) Add(r.RenderingTime.TotalMilliseconds);
            };
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += _rendering;
        }

        public void Dispose()
        {
            _stopped = true;
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= _rendering;
        }
#else
        public void Dispose() => _stopped = true;
#endif

        public FlingResult LongFrames()
        {
            var intervals = new List<(double Ms, bool Gc)>();
            for (var i = 1; i < _times.Count; i++) intervals.Add((_times[i].Ms - _times[i - 1].Ms, _times[i].Collections != _times[i - 1].Collections));
            if (intervals.Count == 0) return new(0, 0, 0, [], 0, double.NaN, 0);
            var nominal = intervals.Select(v => v.Ms).Order().ElementAt(intervals.Count / 2);
            var clean = intervals.Where(v => !v.Gc).Select(v => v.Ms).ToList();
            return new(intervals.Count(v => v.Ms > 1.5 * nominal), intervals.Max(v => v.Ms), clean.Count > 0 ? clean.Max() : double.NaN,
                [.. intervals.Where(v => v.Gc).Select(v => Math.Round(v.Ms, 1))], (_times[^1].Bytes - _times[0].Bytes) / 1024.0, nominal, _times.Count);
        }
    }
}
