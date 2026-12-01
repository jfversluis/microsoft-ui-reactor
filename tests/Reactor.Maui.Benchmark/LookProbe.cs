using System.Diagnostics;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Reactor.Maui.Benchmark;

/// <summary>
/// REACTOR_BENCH_MODE=lookprobe, two diagnostics behind spec 071 §2.18.6 (direct registry, 1,000 rows):
/// <list type="bullet">
/// <item>Where a collection lands (the look leg's no-GC region): the literal tree, the literal tree after an untimed
/// 1.5 MB of garbage (<c>literal+g1500</c>), and the styled tree, each timed as the look leg timed them before the
/// region, with the collections counted in the render and in the layout; <c>-nogc</c> arms run in the region.</item>
/// <item>REACTOR_BENCH_PREFIX=alloc: the default benchmark's unstyled mount, allocations with Android's default resolver
/// on and off, on fresh roots and on one root mounted repeatedly.</item>
/// </list>
/// REACTOR_BENCH_PREFIX lists the arms (default <c>literal,literal+g1500,styled,literal-nogc,styled-nogc</c>).
/// </summary>
internal static class LookProbe
{
    private const int Rows = 1000;
    private static readonly Color Primary = Color.FromArgb("#512BD4");
    private static readonly ElementStyles Styles = ElementStyles.Empty
        .Add(Label("").FontSize(14).TextColor(AppThemeValue.Of(Colors.Black, Colors.White)))
        .Add(Button("").FontSize(14).TextColor(AppThemeValue.Of(Colors.White, Primary)).BackgroundColor(AppThemeValue.Of(Primary, Colors.White)));

    private static object? s_sink;

    private static Element Tree(bool literal, bool styled)
    {
        var rows = new Element[Rows];
        for (var i = 0; i < Rows; i++)
            rows[i] = (literal
                ? HStack(8, Label($"Row {i}").Width(80).FontSize(14).TextColor(Colors.Black), Label($"v{i}").FontSize(14).TextColor(Colors.Black),
                    Button("Edit").FontSize(14).TextColor(Colors.White).BackgroundColor(Primary))
                : HStack(8, Label($"Row {i}").Width(80), Label($"v{i}"), Button("Edit"))).WithKey(i.ToString());
        var stack = VStack(2, rows);
        return styled ? WithStyles(Styles, stack) : stack;
    }

    public static async Task RunAsync(Grid host, Label status, Action<string> emit)
    {
        await Task.Delay(500);
        var bounds = new Size(host.Width > 0 ? host.Width : 400, host.Height > 0 ? host.Height : 800);
        Application.Current!.UserAppTheme = AppTheme.Light;
        await Task.Delay(300);
        void SetRoot(object? native)
        {
            host.Clear();
            if (native is not null) host.Add((IView)native);
        }
        var arms = Environment.GetEnvironmentVariable("REACTOR_BENCH_PREFIX") is { Length: > 0 } list ? list : "literal,literal+g1500,styled,literal-nogc,styled-nogc";
        if (arms == "alloc") await AllocAsync(host, bounds, SetRoot, emit);
        else await PlacementAsync(host, bounds, status, SetRoot, emit, arms.Split(','));
        emit("REACTOR_BENCH_DONE");
    }

    private static async Task PlacementAsync(Grid host, Size bounds, Label status, Action<object?> setRoot, Action<string> emit, string[] arms)
    {
        var lines = new Dictionary<string, List<string>>();
        var renders = new Dictionary<string, List<double>>();
        var layouts = new Dictionary<string, List<double>>();
        for (var iteration = 0; iteration < 2 + BenchTiming.Iterations("REACTOR_BENCH_MEASURED", 7); iteration++)
            for (var k = 0; k < arms.Length; k++)
            {
                var arm = arms[(k + iteration) % arms.Length];
                var styled = arm.StartsWith("styled");
                var garbageKb = arm.Contains("+g") ? int.Parse(arm[(arm.IndexOf("+g") + 2)..].Split('-')[0]) : 0;
                var noGc = arm.EndsWith("-nogc");
                status.Text = $"lookprobe {iteration} {arm}";
                // As the look leg: an identical unmeasured mount first.
                var warm = new ReactorRoot(DirectHandlers.CreateRegistry(), new BenchTiming.ImmediateScheduler(), setRoot);
                warm.Render(Tree(!styled, styled));
                BenchTiming.Layout(host, bounds);
                warm.Unmount();
                await Task.Delay(200);
                var root = new ReactorRoot(DirectHandlers.CreateRegistry(), new BenchTiming.ImmediateScheduler(), setRoot);
                var next = Tree(!styled, styled);
                await BenchTiming.Quiesce();
                for (var g = 0; g < garbageKb; g++) s_sink = new byte[1000];
                var region = noGc && GC.TryStartNoGCRegion(192L * 1024 * 1024);
                var before = GC.CollectionCount(0);
                var start = Stopwatch.GetTimestamp();
                root.Render(next);
                var rendered = Stopwatch.GetTimestamp();
                var inRender = GC.CollectionCount(0) - before;
                BenchTiming.Layout(host, bounds);
                var laidOut = Stopwatch.GetTimestamp();
                var inLayout = GC.CollectionCount(0) - before - inRender;
                if (region && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
                root.Unmount();
                await Task.Delay(200);
                if (iteration < 2) continue;
                var renderMs = Stopwatch.GetElapsedTime(start, rendered).TotalMilliseconds;
                var layoutMs = Stopwatch.GetElapsedTime(rendered, laidOut).TotalMilliseconds;
                if (!lines.ContainsKey(arm)) (lines[arm], renders[arm], layouts[arm]) = ([], [], []);
                lines[arm].Add($"{renderMs:F0}+{layoutMs:F0} gc{inRender}/{inLayout}{(noGc && !region ? " (no region)" : "")}");
                renders[arm].Add(renderMs);
                layouts[arm].Add(layoutMs);
            }
        foreach (var (arm, samples) in lines)
            emit($"REACTOR_BENCH_NOTE lookprobe {arm}: render {BenchTiming.Median(renders[arm]):F1} ms, layout {BenchTiming.Median(layouts[arm]):F1} ms " +
                $"[render+layout, collections in render/layout: {string.Join(", ", samples)}]");
    }

    private static async Task AllocAsync(Grid host, Size bounds, Action<object?> setRoot, Action<string> emit)
    {
        Element Unstyled()
        {
            var rows = new Element[Rows];
            for (var i = 0; i < Rows; i++)
                rows[i] = HStack(8, Label($"Row {i}").Width(80), Label($"v{i}"), Button("Edit")).WithKey(i.ToString());
            return VStack(2, rows);
        }
        async Task<string> Mounts(bool oneRoot)
        {
            var parts = new List<string>();
            var shared = new ReactorRoot(DirectHandlers.CreateRegistry(), new BenchTiming.ImmediateScheduler(), setRoot);
            for (var round = 0; round < 8; round++)
            {
                var root = oneRoot ? shared : new ReactorRoot(DirectHandlers.CreateRegistry(), new BenchTiming.ImmediateScheduler(), setRoot);
                var tree = Unstyled();
                await BenchTiming.Quiesce();
                var start = GC.GetAllocatedBytesForCurrentThread();
                root.Render(tree);
                var rendered = GC.GetAllocatedBytesForCurrentThread();
                BenchTiming.Layout(host, bounds);
                var laidOut = GC.GetAllocatedBytesForCurrentThread();
                parts.Add($"{(rendered - start) / 1024}+{(laidOut - rendered) / 1024}");
                root.Unmount();
                setRoot(null);
                await Task.Delay(200);
            }
            return $"{(oneRoot ? "one root" : "fresh roots")}, render+layout KB: {string.Join(", ", parts)}";
        }
        var on = AndroidDefaults.Current is not null;
        emit($"REACTOR_BENCH_NOTE lookprobe alloc, resolver {(on ? "on" : "off")}: {await Mounts(false)}; {await Mounts(true)}");
        if (!on) return;
        // The opt-out is read at the first mount; restart the resolver switched off.
        AndroidDefaults.ResetForTests();
        ReactorTheme.ResetForTests(false);
        emit($"REACTOR_BENCH_NOTE lookprobe alloc, resolver off: {await Mounts(false)}; {await Mounts(true)}");
    }
}
