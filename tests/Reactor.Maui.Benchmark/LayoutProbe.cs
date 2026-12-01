using System.Diagnostics;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiButton = Microsoft.Maui.Controls.Button;
using MauiLabel = Microsoft.Maui.Controls.Label;
using ControlsElement = Microsoft.Maui.Controls.Element;

namespace Reactor.Maui.Benchmark;

/// <summary>
/// REACTOR_BENCH_MODE=layoutprobe, a diagnostic behind spec 071 §2.18.6 (the look leg's Android layout misses): the look
/// leg's styled and literal trees (1,000 rows, both registries, Mount, UpdateAll and Reverse), each timed as the look
/// leg times it, with what each arm does to the views counted: measure invalidations (Controls views'
/// <c>MeasureInvalidated</c>, direct views' hook), property changes on Controls views by name, native views left with a
/// layout requested after the render (Android), and the collections in the render and in the layout.
/// </summary>
internal static class LayoutProbe
{
    private const int Rows = 1000;
    private static readonly Color Primary = Color.FromArgb("#512BD4");
    private const string Font = "OpenSansRegular";
    private static readonly ElementStyles Styles = ElementStyles.Empty
        .Add(Label("").FontFamily(Font).FontSize(14).TextColor(AppThemeValue.Of(Colors.Black, Colors.White)))
        .Add(Button("").FontFamily(Font).FontSize(14).TextColor(AppThemeValue.Of(Colors.White, Primary)).BackgroundColor(AppThemeValue.Of(Primary, Colors.White)));

    private static Element Row(int i, string value, bool literal) => literal
        ? HStack(8, Label($"Row {i}").Width(80).FontFamily(Font).FontSize(14).TextColor(Colors.Black), Label(value).FontFamily(Font).FontSize(14).TextColor(Colors.Black),
            Button("Edit").FontFamily(Font).FontSize(14).TextColor(Colors.White).BackgroundColor(Primary)).WithKey(i.ToString())
        : HStack(8, Label($"Row {i}").Width(80), Label(value), Button("Edit")).WithKey(i.ToString());

    private static Element Tree(bool literal, int version, bool reversed)
    {
        var rows = new Element[Rows];
        for (var i = 0; i < Rows; i++)
            rows[reversed ? Rows - 1 - i : i] = Row(i, version == 0 ? $"v{i}" : $"value {i}, revision {version}", literal);
        var stack = VStack(2, rows);
        return literal ? stack : WithStyles(Styles, stack);
    }

    private sealed class Counters
    {
        public int Invalidations;
        public int DirectInvalidations;
        public readonly Dictionary<string, int> Changes = [];
        public readonly List<string> FirstRowSequence = [];
        public int LayoutRequested;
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
        var measured = BenchTiming.Iterations("REACTOR_BENCH_MEASURED", 5);
        var lines = new Dictionary<string, List<string>>();
        foreach (var (registryName, registry) in new[] { ("controls", (Func<ElementHandlerRegistry>)MauiHandlers.CreateRegistry), ("direct", DirectHandlers.CreateRegistry) })
            foreach (var scenario in new[] { "Mount", "UpdateAll", "Reverse" })
                for (var iteration = 0; iteration < 1 + measured; iteration++)
                    foreach (var arm in iteration % 2 == 0 ? new[] { "literal", "styled" } : ["styled", "literal"])
                    {
                        status.Text = $"layoutprobe {registryName} {scenario} {iteration} {arm}";
                        var literal = arm == "literal";
                        if (scenario == "Mount")
                        {
                            var warm = new ReactorRoot(registry(), new BenchTiming.ImmediateScheduler(), SetRoot);
                            warm.Render(Tree(literal, 0, false));
                            BenchTiming.Layout(host, bounds);
                            warm.Unmount();
                            await Task.Delay(200);
                        }
                        var root = new ReactorRoot(registry(), new BenchTiming.ImmediateScheduler(), SetRoot);
                        if (scenario != "Mount")
                        {
                            root.Render(Tree(literal, 0, false));
                            BenchTiming.Layout(host, bounds);
                        }
                        var next = scenario switch { "Mount" => Tree(literal, 0, false), "UpdateAll" => Tree(literal, 1, false), _ => Tree(literal, 0, true) };

                        var counters = new Counters();
                        var watched = new List<VisualElement>();
                        void Watch(VisualElement view)
                        {
                            watched.Add(view);
                            view.MeasureInvalidated += OnInvalidated;
                            view.PropertyChanged += OnChanged;
                        }
                        void OnInvalidated(object? sender, EventArgs e) => counters.Invalidations++;
                        void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
                        {
                            var name = $"{sender?.GetType().Name}.{e.PropertyName}";
                            counters.Changes[name] = counters.Changes.TryGetValue(name, out var n) ? n + 1 : 1;
                            if (sender is ControlsElement element && IsFirstRow(element)) counters.FirstRowSequence.Add(name);
                        }
                        void OnAdded(object? sender, ElementEventArgs e) { if (e.Element is VisualElement v) Watch(v); }
                        foreach (var v in Descendants(host)) Watch(v);
                        host.DescendantAdded += OnAdded;
                        DirectView.MeasureInvalidated = _ => counters.DirectInvalidations++;

                        var region = GC.TryStartNoGCRegion(192L * 1024 * 1024);
                        var before = GC.CollectionCount(0);
                        var start = Stopwatch.GetTimestamp();
                        root.Render(next);
                        var rendered = Stopwatch.GetTimestamp();
                        var inRender = GC.CollectionCount(0) - before;
                        counters.LayoutRequested = LayoutRequested(host);
                        var afterRender = (counters.Invalidations, counters.DirectInvalidations);
                        BenchTiming.Layout(host, bounds);
                        var laidOut = Stopwatch.GetTimestamp();
                        var inLayout = GC.CollectionCount(0) - before - inRender;
                        if (region && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();

                        host.DescendantAdded -= OnAdded;
                        DirectView.MeasureInvalidated = null;
                        foreach (var v in watched)
                        {
                            v.MeasureInvalidated -= OnInvalidated;
                            v.PropertyChanged -= OnChanged;
                        }
                        root.Unmount();
                        SetRoot(null);
                        await Task.Delay(200);
                        if (iteration == 0) continue;
                        var key = $"{registryName}/{scenario}/{arm}";
                        if (!lines.ContainsKey(key)) lines[key] = [];
                        var changes = string.Join(" ", counters.Changes.OrderByDescending(p => p.Value).Take(8).Select(p => $"{p.Key}={p.Value}"));
                        lines[key].Add($"{Stopwatch.GetElapsedTime(start, rendered).TotalMilliseconds:F0}+{Stopwatch.GetElapsedTime(rendered, laidOut).TotalMilliseconds:F0}ms gc{inRender}/{inLayout}{(region ? "" : " noregion")} " +
                            $"inval render {afterRender.Invalidations}+d{afterRender.DirectInvalidations} layout {counters.Invalidations - afterRender.Invalidations}+d{counters.DirectInvalidations - afterRender.DirectInvalidations} " +
                            $"layoutRequested {counters.LayoutRequested} changes [{changes}]" +
                            (iteration == 1 ? $" firstRow [{string.Join(" ", counters.FirstRowSequence.Take(40))}]" : ""));
                    }
        foreach (var (key, samples) in lines)
            foreach (var sample in samples)
                emit($"REACTOR_BENCH_NOTE layoutprobe {key}: {sample}");
        emit("REACTOR_BENCH_DONE");
    }

    /// <summary>
    /// REACTOR_BENCH_MODE=gapprobe: what happens between a render and the layout timer, as the look leg times it (a no-GC
    /// region started before an 800 ms settle; the render's own collections, if the region doesn't hold, recorded). The
    /// literal tree, both registries, Mount and UpdateAll, with untimed steps between the render and the timed layout,
    /// rotated per iteration, each a collection, a synchronous 1 s wait (the UI thread blocked, so no native layout pass
    /// runs before the timed one) and a 100 ms spin before the timer: alone; with a second collection and a 150 or 500 ms
    /// wait after the first wait; with a no-GC region started after it, alone or with a 500 ms wait.
    /// </summary>
    public static async Task GapProbeAsync(Grid host, Label status, Action<string> emit)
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
        var gaps = new[] { "w1000", "w1000c150", "w1000c500", "w1000r", "w1000r500" };
        var measured = BenchTiming.Iterations("REACTOR_BENCH_MEASURED", 8);
        var results = new Dictionary<string, List<string>>();
        foreach (var (registryName, registry) in new[] { ("controls", (Func<ElementHandlerRegistry>)MauiHandlers.CreateRegistry), ("direct", DirectHandlers.CreateRegistry) })
            foreach (var scenario in new[] { "Mount", "UpdateAll" })
                for (var iteration = 0; iteration < 1 + measured; iteration++)
                    for (var g = 0; g < gaps.Length; g++)
                    {
                        var gap = gaps[(g + iteration) % gaps.Length];
                        status.Text = $"gapprobe {registryName} {scenario} {iteration} {gap}";
                        var root = new ReactorRoot(registry(), new BenchTiming.ImmediateScheduler(), SetRoot);
                        if (scenario != "Mount")
                        {
                            root.Render(Tree(true, 0, false));
                            BenchTiming.Layout(host, bounds);
                        }
                        var next = scenario == "Mount" ? Tree(true, 0, false) : Tree(true, 1, false);
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        GC.Collect();
                        var region = GC.TryStartNoGCRegion(192L * 1024 * 1024);
                        await Task.Delay(800);
                        var before = GC.CollectionCount(0);
                        root.Render(next);
                        var inRender = GC.CollectionCount(0) - before;
                        if (region && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
                        region = false;
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        Thread.Sleep(1000);
                        if (gap.StartsWith("w1000c", StringComparison.Ordinal))
                        {
                            GC.Collect();
                            GC.WaitForPendingFinalizers();
                            Thread.Sleep(gap.EndsWith("500", StringComparison.Ordinal) ? 500 : 150);
                        }
                        else if (gap.StartsWith("w1000r", StringComparison.Ordinal))
                        {
                            region = GC.TryStartNoGCRegion(192L * 1024 * 1024);
                            if (gap.EndsWith("500", StringComparison.Ordinal)) Thread.Sleep(500);
                        }
                        var spin = Stopwatch.GetTimestamp();
                        while (Stopwatch.GetElapsedTime(spin).TotalMilliseconds < 100) { }
                        before = GC.CollectionCount(0);
                        var start = Stopwatch.GetTimestamp();
                        BenchTiming.Layout(host, bounds);
                        var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                        var inLayout = GC.CollectionCount(0) - before;
                        if (region && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
                        root.Unmount();
                        SetRoot(null);
                        await Task.Delay(200);
                        if (iteration == 0) continue;
                        var key = $"{registryName}/{scenario}/{gap}";
                        if (!results.ContainsKey(key)) results[key] = [];
                        results[key].Add($"{ms:F1}(r{inRender}/l{inLayout})");
                    }
        foreach (var (key, samples) in results)
            emit($"REACTOR_BENCH_NOTE gapprobe {key}: {string.Join(" ", samples)}");
        emit("REACTOR_BENCH_DONE");
    }

    // The first row's views: a row's HStack is a child of the root stack; the first row's is at index 0.
    private static bool IsFirstRow(ControlsElement element)
    {
        for (var e = element; e is not null; e = e.Parent)
            if (e.Parent is VerticalStackLayout stack && stack.Parent is Grid) return stack.IndexOf((IView)e) == 0;
        return false;
    }

    private static IEnumerable<VisualElement> Descendants(ControlsElement root)
    {
        foreach (var child in ((IElementController)root).LogicalChildren)
        {
            if (child is VisualElement v) yield return v;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    private static int LayoutRequested(Grid host)
    {
#if ANDROID
        static int Count(Android.Views.View view)
        {
            var n = view.IsLayoutRequested ? 1 : 0;
            if (view is Android.Views.ViewGroup group)
                for (var i = 0; i < group.ChildCount; i++) n += Count(group.GetChildAt(i)!);
            return n;
        }
        return host.Handler?.PlatformView is Android.Views.View native ? Count(native) : -1;
#else
        return -1;
#endif
    }
}
