using System.Text.Json;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Reactor.Maui.Benchmark;

/// <summary>
/// Spec 071 §4.8 premise 10, REACTOR_BENCH_MODE=flow: flow direction's costs, each against its own control in process.
/// <list type="bullet">
/// <item><c>rtl</c>: the same tree mounted LTR (twice: the control and its calibration) and under an explicit RTL, in
/// rotated arms, both registries; render and forced layout time and allocations. Gate: RTL within T = max(3%, 2 s) of LTR,
/// s the LTR-vs-LTR noise. A diagnostic arm mounts the RTL tree without Reactor's Apple repairs, which attributes the
/// RTL leg's cost (<c>repairsShare</c> = RTL / bare RTL - 1).</item>
/// <item><c>flips</c> (R6): a nested mixed tree (direct layouts three deep, each anchoring Controls children, some of them
/// layouts) whose root goes explicit RTL → inherit → explicit LTR → inherit, repeatedly; per flip the render and layout
/// time, the native direction writes, FD7's arrange repairs and FD4's walks; then an unchanged re-arrange, which must
/// write nothing, with at least one arrange check as its positive control (every anchoring layout is invalidated).</item>
/// <item><c>scroll</c>: a CollectionView scrolled 20 steps under an explicit RTL against LTR (cells realized late take
/// the list's direction at their bind), both registries; the time and the native writes.</item>
/// </list>
/// </summary>
internal static class FlowBench
{
    private const int Sections = 8;
    private const int PerSection = 12;

    private static Element Tree(FlowDirection? direction)
    {
        Element Leaf(int s, int i) => (i % 4) switch
        {
            0 => Label($"tap {s}.{i}").OnTap(static () => { }),
            1 => FlexLayout(Label($"flex {s}.{i}"), Label("b")).Height(24),
            _ => Label($"label {s}.{i}"),
        };
        var root = VStack(4, [.. Enumerable.Range(0, Sections).Select(s =>
            VStack(2,
                HStack(4, [.. Enumerable.Range(0, PerSection / 2).Select(i => Leaf(s, i))]),
                VStack(2,
                    HStack(4, [.. Enumerable.Range(PerSection / 2, PerSection / 2).Select(i => Leaf(s, i))]),
                    Label($"section {s}"))))]);
        return direction is { } d ? root.FlowDirection(d) : root;
    }

    public static async Task RunAsync(Grid host, Label status, Action<string> emit)
    {
        await Task.Delay(500);
        var warmup = BenchTiming.Iterations("REACTOR_BENCH_WARMUP", 2);
        var measured = BenchTiming.Iterations("REACTOR_BENCH_MEASURED", 9);
        emit($"REACTOR_BENCH_ENV {JsonSerializer.Serialize(new Dictionary<string, object> { ["mode"] = "flow", ["platform"] = DeviceInfo.Platform.ToString(), ["model"] = DeviceInfo.Model, ["version"] = DeviceInfo.VersionString, ["repairs"] = FlowRepair.Port.Repairs })}");
        var bounds = new Size(host.Width > 0 ? host.Width : 800, host.Height > 0 ? host.Height : 1200);

        void SetRoot(object? native)
        {
            host.Clear();
            if (native is not null) host.Add((IView)native);
        }

        // ── rtl ──
        foreach (var registry in new[] { "controls", "direct" })
        {
            var samples = new Dictionary<string, List<BenchTiming.Sample>>();
            for (var iteration = 0; iteration < warmup + measured; iteration++)
                foreach (var arm in Rotate(["ltr", "ltr2", "rtl", "rtlbare"], iteration))
                {
                    status.Text = $"rtl {registry} {iteration + 1}/{warmup + measured}: {arm}";
                    SetRoot(null);
                    var root = new ReactorRoot(registry == "controls" ? MauiHandlers.CreateRegistry() : DirectHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), SetRoot);
                    // rtlbare: the same RTL tree without Reactor's Apple repairs (FD4, FD7), to attribute the RTL leg's cost;
                    // its views end wrong, so it is a diagnostic arm, not a candidate.
                    var port = FlowRepair.Port;
                    if (arm == "rtlbare") FlowRepair.Port = new NoRepairs(port);
                    BenchTiming.Sample sample;
                    try
                    {
                        sample = await BenchTiming.Time(host, bounds, () => root.Render(Tree(arm.StartsWith("rtl", StringComparison.Ordinal) ? FlowDirection.RightToLeft : null)));
                    }
                    finally
                    {
                        FlowRepair.Port = port;
                    }
                    root.Unmount();
                    if (iteration < warmup) continue;
                    if (!samples.TryGetValue(arm, out var list)) samples[arm] = list = [];
                    list.Add(sample);
                }
            foreach (var metric in new[] { "render", "layout", "bytes" })
            {
                double Value(BenchTiming.Sample s) => metric switch { "render" => s.RenderMs, "layout" => s.LayoutMs, _ => s.AllocatedBytes };
                var ratios = Enumerable.Range(0, measured).Select(i => Value(samples["rtl"][i]) / Value(samples["ltr"][i]) - 1).ToList();
                var noise = Enumerable.Range(0, measured).Select(i => Math.Abs(Value(samples["ltr2"][i]) / Value(samples["ltr"][i]) - 1)).ToList();
                var effect = Median(ratios);
                var s = Median(noise);
                var tolerance = Math.Max(0.03, 2 * s);
                emit(Line("rtl", $"{registry}/{metric}", new
                {
                    ltr = Median(samples["ltr"].Select(Value)),
                    ltr2 = Median(samples["ltr2"].Select(Value)),
                    rtl = Median(samples["rtl"].Select(Value)),
                    effect,
                    noise = s,
                    tolerance,
                    pass = effect <= tolerance,
                    rtlbare = Median(samples["rtlbare"].Select(Value)),
                    repairsShare = Median(Enumerable.Range(0, measured).Select(i => Value(samples["rtl"][i]) / Value(samples["rtlbare"][i]) - 1)),
                }));
            }
        }

        // ── flips (R6) ──
        foreach (var registry in new[] { "controls", "direct" })
        {
            SetRoot(null);
            var root = new ReactorRoot(registry == "controls" ? MauiHandlers.CreateRegistry() : DirectHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), SetRoot);
            root.Render(Tree(null));
            BenchTiming.Layout(host, bounds);
            await Task.Delay(500);
            var sequence = new FlowDirection?[] { FlowDirection.RightToLeft, null, FlowDirection.LeftToRight, null };
            var flips = new List<(string To, double RenderMs, double LayoutMs, int Writes, int Repairs, int Walks, int RearrangeWrites, int RearrangeChecks)>();
            for (var iteration = 0; iteration < warmup + measured; iteration++)
                foreach (var to in sequence)
                {
                    status.Text = $"flips {registry} {iteration + 1}/{warmup + measured}: {to?.ToString() ?? "inherit"}";
                    var (writes, repairs, walks) = (FlowRepair.Writes, FlowRepair.ArrangeRepairs, FlowRepair.Walks);
                    var sample = await BenchTiming.Time(host, bounds, () => root.Render(Tree(to)));
                    await Task.Delay(300);
                    var settled = (FlowRepair.Writes - writes, FlowRepair.ArrangeRepairs - repairs, FlowRepair.Walks - walks);
                    // An unchanged re-arrange: every layout anchoring Controls views is invalidated and the tree laid out
                    // again with nothing changed; the arrange checks are the positive control (the repair did run).
                    var (before, checks) = (FlowRepair.Writes, FlowRepair.ArrangeChecks);
                    if (host.Children.FirstOrDefault() is IView rootView) InvalidateLayouts(rootView);
                    BenchTiming.Layout(host, bounds);
                    await Task.Delay(200);
                    var rearrange = FlowRepair.Writes - before;
                    if (iteration >= warmup)
                        flips.Add((to?.ToString() ?? "inherit", sample.RenderMs, sample.LayoutMs, settled.Item1, settled.Item2, settled.Item3, rearrange, FlowRepair.ArrangeChecks - checks));
                }
            foreach (var group in flips.GroupBy(f => f.To))
                emit(Line("flips", $"{registry}/{group.Key}", new
                {
                    renderMs = Median(group.Select(f => f.RenderMs)),
                    layoutMs = Median(group.Select(f => f.LayoutMs)),
                    writes = Median(group.Select(f => (double)f.Writes)),
                    maxWrites = group.Max(f => f.Writes),
                    arrangeRepairs = Median(group.Select(f => (double)f.Repairs)),
                    walks = Median(group.Select(f => (double)f.Walks)),
                    rearrangeWrites = group.Max(f => f.RearrangeWrites),
                    rearrangeChecks = group.Min(f => f.RearrangeChecks),
                    // Where Reactor repairs (Apple platforms): the re-arrange ran the repair and wrote nothing.
                    pass = !FlowRepair.Port.Repairs || (group.Min(f => f.RearrangeChecks) > 0 && group.Max(f => f.RearrangeWrites) == 0),
                }));
            root.Unmount();
        }
        // ── scroll: a CollectionView scrolled under RTL against LTR (late cells, FD4's bind hook) ──
        foreach (var registry in new[] { "controls", "direct" })
        {
            var samples = new Dictionary<string, List<double>>();
            var writes = new Dictionary<string, List<int>>();
            for (var iteration = 0; iteration < warmup + measured; iteration++)
                foreach (var arm in Rotate(["ltr", "ltr2", "rtl"], iteration))
                {
                    status.Text = $"scroll {registry} {iteration + 1}/{warmup + measured}: {arm}";
                    SetRoot(null);
                    var root = new ReactorRoot(registry == "controls" ? MauiHandlers.CreateRegistry() : DirectHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), SetRoot);
                    root.Render(ScrollTree(arm == "rtl" ? FlowDirection.RightToLeft : null));
                    BenchTiming.Layout(host, bounds);
                    await Task.Delay(300);
                    var list = FindList(host.Children.FirstOrDefault());
                    var before = FlowRepair.Writes;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    for (var step = 1; step <= 20 && list is not null; step++)
                    {
                        list.ScrollTo(step * 20, position: ScrollToPosition.Start, animate: false);
                        await Task.Delay(16);
                    }
                    var elapsed = clock.Elapsed.TotalMilliseconds;
                    var written = FlowRepair.Writes - before;
                    root.Unmount();
                    if (iteration < warmup) continue;
                    (samples.TryGetValue(arm, out var l) ? l : samples[arm] = []).Add(elapsed);
                    (writes.TryGetValue(arm, out var w) ? w : writes[arm] = []).Add(written);
                }
            var effect = Median(Enumerable.Range(0, measured).Select(i => samples["rtl"][i] / samples["ltr"][i] - 1));
            var noise = Median(Enumerable.Range(0, measured).Select(i => Math.Abs(samples["ltr2"][i] / samples["ltr"][i] - 1)));
            emit(Line("scroll", registry, new
            {
                ltr = Median(samples["ltr"]),
                rtl = Median(samples["rtl"]),
                effect,
                noise,
                tolerance = Math.Max(0.03, 2 * noise),
                pass = effect <= Math.Max(0.03, 2 * noise),
                rtlWrites = Median(writes["rtl"].Select(x => (double)x)),
                ltrWrites = Median(writes["ltr"].Select(x => (double)x)),
            }));
        }
        emit("REACTOR_BENCH_DONE");
    }

    private static Element ScrollTree(FlowDirection? direction)
    {
        var items = Enumerable.Range(0, 500).Select(i => $"row {i}").ToList();
        var root = VStack(CollectionView(items, s => s, s => HStack(4, Label(s), Label("·").OnTap(static () => { }))).Height(600));
        return direction is { } d ? root.FlowDirection(d) : root;
    }

    private static Microsoft.Maui.Controls.CollectionView? FindList(object? node)
    {
        if (node is Microsoft.Maui.Controls.CollectionView list) return list;
        if (node is IVisualTreeElement visual)
            foreach (var child in visual.GetVisualChildren())
                if (FindList(child) is { } found) return found;
        return null;
    }

    private static void InvalidateLayouts(IView view)
    {
        if (view is DirectLayout or Microsoft.Maui.ILayout) view.InvalidateMeasure();
        if (view is IVisualTreeElement visual)
            foreach (var child in visual.GetVisualChildren())
                if (child is IView v) InvalidateLayouts(v);
    }

    private sealed class NoRepairs(IFlowPort inner) : IFlowPort
    {
        public bool Repairs => false;
        public bool TryRead(IView view, out NativeDirection direction) => inner.TryRead(view, out direction);
        public void Write(IView view, NativeDirection direction) => inner.Write(view, direction);
        public FlowDirection? Resolved(IView view) => inner.Resolved(view);
    }

    private static string Line(string leg, string key, object summary) =>
        $"REACTOR_BENCH_RESULT {JsonSerializer.Serialize(new Dictionary<string, object> { ["leg"] = leg, ["key"] = key, ["summary"] = summary })}";

    private static string[] Rotate(string[] arms, int by) => [.. arms.Skip(by % arms.Length), .. arms.Take(by % arms.Length)];

    private static double Median(IEnumerable<double> values)
    {
        var list = values.Order().ToList();
        return list.Count == 0 ? double.NaN : list[list.Count / 2];
    }
}
