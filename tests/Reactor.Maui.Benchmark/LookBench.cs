using System.Diagnostics;
using System.Text.Json;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiButton = Microsoft.Maui.Controls.Button;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Reactor.Maui.Benchmark;

/// <summary>Shared timing for the look and mixed-layout benchmarks (spec 905 §2.14 premises 6 and 7).</summary>
internal static class BenchTiming
{
    /// <summary>
    /// One measurement; <paramref name="First"/> says whether it ran first in its interleaved pair;
    /// <paramref name="Collections"/> counts the collections inside the timed region.
    /// </summary>
    public sealed record Sample(double RenderMs, double LayoutMs, long AllocatedBytes, long RenderAllocatedBytes = 0, bool? First = null, int Collections = 0)
    {
        /// <summary>Of <see cref="Collections"/>, those inside the layout's timer (the rest were in the render's).</summary>
        public int LayoutCollections { get; init; }

        /// <summary>Every repeat's layout, before <see cref="Fastest"/> kept the smallest (a diagnostic).</summary>
        public IReadOnlyList<double> LayoutRepeats { get; init; } = [];

        /// <summary>The collections in each repeat's render, in <see cref="LayoutRepeats"/>' order (a diagnostic).</summary>
        public IReadOnlyList<int> RenderCollectionRepeats { get; init; } = [];
    }

    /// <summary>How many settles the look leg repeated because its no-GC region ended during one (reported).</summary>
    public static int RegionRetries;

    // The look leg's no-collection budget: above any arm's render and layout allocation on every device (about 55 MB for
    // Android's 1,000-row mount).
    private const long NoGcBudget = 192L * 1024 * 1024;

    public static Size Layout(Grid host, Size bounds)
    {
        var view = (IView)host;
        var size = view.Measure(bounds.Width, bounds.Height);
        view.Arrange(new Rect(Point.Zero, bounds));
#if IOS || MACCATALYST
        (host.Handler?.PlatformView as UIKit.UIView)?.LayoutIfNeeded();
#elif WINDOWS
        (host.Handler?.PlatformView as Microsoft.UI.Xaml.UIElement)?.UpdateLayout();
#endif
        return size;
    }

    public static async Task Quiesce() => await Quiesce(noGcBudget: 0);

    /// <summary>
    /// Collects, then settles. With a budget, a no-GC region starts before the settle, not after it: starting one
    /// collects, and on Android that collection's Java bridge work runs on after it, so a region started just before the
    /// timer put it inside (in every arm: about +90 ms on the Controls UpdateAll render, +120 ms on the direct UpdateAll
    /// layout; REACTOR_BENCH_MODE=modeprobe's <c>nogc</c> and <c>nogc-early</c> arms). Returns whether the region started.
    /// </summary>
    private static async Task<bool> Quiesce(long noGcBudget)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var region = noGcBudget > 0 && GC.TryStartNoGCRegion(noGcBudget);
        await Task.Delay(800);
        return region;
    }

    /// <summary>
    /// Times a render and the forced layout after it. With <paramref name="noCollections"/> both run in a no-GC region
    /// (the look leg, spec 905 §2.14): a collection is triggered by whatever allocated last, so on Android, where one costs
    /// about 150 ms with its Java bridge, an arm's few extra kilobytes moved one from the layout into the render; an
    /// untimed 1.5 MB of garbage before a literal tree's render did the same. Allocations are gated on their own. The
    /// region spans the settle before the timer (see <see cref="Quiesce(long)"/>) and must still hold when it starts.
    /// </summary>
    public static async Task<Sample> Time(Grid host, Size bounds, Action render, bool noCollections = false)
    {
        var region = await Quiesce(noCollections ? NoGcBudget : 0);
        // A collection during the settle (on Android, a first launch's) ends the region: settle again, a few times.
        for (var retry = 0; noCollections && !(region && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion); retry++)
        {
            if (retry == 4) throw new InvalidOperationException("The look leg's no-GC region could not start, or ended during the settle, five times.");
            RegionRetries++;
            region = await Quiesce(NoGcBudget);
        }
        var collections = GC.CollectionCount(0);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        render();
        var rendered = Stopwatch.GetTimestamp();
        var renderAllocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        var renderCollections = GC.CollectionCount(0) - collections;
        var layoutStart = rendered;
        if (noCollections)
        {
            // The layout's settle (spec 905 §2.18.6, REACTOR_BENCH_MODE=gapprobe), untimed and in every arm. On Android a
            // collection's aftermath (its Java bridge work) runs on for up to about a second, and the region doesn't hold
            // there (minor collections still happen inside it), so whether the render collected, which differs between
            // arms through the collector's heuristics, set the layout's speed: 50 or 200 ms on the same tree. A
            // collection, then a wait of a second for its aftermath, then a new region (its own small collection) and
            // half a second for that one's, with the UI thread blocked throughout (no native layout pass runs before the
            // timed one), then a 100 ms spin (after an idle wait the next layout is slower) lays out the same tree within
            // a few percent whatever the render collected, and with no collection inside the layout.
            if (region && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Thread.Sleep(1000);
            region = GC.TryStartNoGCRegion(NoGcBudget);
            Thread.Sleep(500);
            var spin = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(spin).TotalMilliseconds < 100) { }
            layoutStart = Stopwatch.GetTimestamp();
        }
        var layoutCollectionsBefore = GC.CollectionCount(0);
        var layoutAllocated = GC.GetAllocatedBytesForCurrentThread();
        Layout(host, bounds);
        var laidOut = Stopwatch.GetTimestamp();
        var layoutMs = Stopwatch.GetElapsedTime(layoutStart, laidOut).TotalMilliseconds;
        var sample = new Sample(Stopwatch.GetElapsedTime(start, rendered).TotalMilliseconds, layoutMs,
            renderAllocated + GC.GetAllocatedBytesForCurrentThread() - layoutAllocated, renderAllocated,
            Collections: renderCollections + GC.CollectionCount(0) - layoutCollectionsBefore)
        {
            LayoutCollections = GC.CollectionCount(0) - layoutCollectionsBefore,
            LayoutRepeats = (double[])[layoutMs],
            RenderCollectionRepeats = (int[])[renderCollections],
        };
        if (region && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
        return sample;
    }

    /// <summary>
    /// How many times each arm's measurement repeats within an iteration, keeping the fastest render and layout and the
    /// smallest allocation (spec 905 §2.14: a single run lands on one of the platform's timing modes).
    /// </summary>
    public static int Repeats => Iterations("REACTOR_BENCH_REPEAT", 3);

    public static Sample Fastest(Sample? best, Sample next) => best is null ? next : best with
    {
        RenderMs = Math.Min(best.RenderMs, next.RenderMs),
        LayoutMs = Math.Min(best.LayoutMs, next.LayoutMs),
        AllocatedBytes = Math.Min(best.AllocatedBytes, next.AllocatedBytes),
        RenderAllocatedBytes = Math.Min(best.RenderAllocatedBytes, next.RenderAllocatedBytes),
        Collections = Math.Max(best.Collections, next.Collections),
        LayoutCollections = Math.Max(best.LayoutCollections, next.LayoutCollections),
        LayoutRepeats = (double[])[.. best.LayoutRepeats, .. next.LayoutRepeats],
        RenderCollectionRepeats = (int[])[.. best.RenderCollectionRepeats, .. next.RenderCollectionRepeats],
    };

    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length == 0 ? double.NaN : sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
    }

    public static object Summary(IReadOnlyList<Sample> samples) => new
    {
        renderMs = Balanced(samples, s => s.RenderMs),
        layoutMs = Balanced(samples, s => s.LayoutMs),
        allocatedKB = Balanced(samples, s => s.AllocatedBytes) / 1024,
        renderAllocatedKB = Balanced(samples, s => s.RenderAllocatedBytes) / 1024,
        collections = samples.Sum(s => s.Collections),
        layoutCollections = samples.Sum(s => s.LayoutCollections),
        diagnostics = samples.Select(s => $"gc{s.Collections - s.LayoutCollections}/{s.LayoutCollections} layouts {string.Join(",", s.LayoutRepeats.Select((l, i) => $"{l:F1}r{(i < s.RenderCollectionRepeats.Count ? s.RenderCollectionRepeats[i] : -1)}"))}").ToArray(),
        samples = samples.Select(s => $"{(s.First switch { true => "1:", false => "2:", null => "" })}{s.RenderMs:F1}+{s.LayoutMs:F1}/{s.AllocatedBytes / 1024}KB").ToArray(),
    };

    /// <summary>
    /// The median, or for interleaved pairs the mean of the medians in each position: attaching on Mac Catalyst
    /// allocates a position-dependent amount (UIKit and MAUI state, present at 1a8d88c6 with no direct view), and
    /// the pairs alternate their order, so balancing the positions cancels it.
    /// </summary>
    private static double Balanced(IReadOnlyList<Sample> samples, Func<Sample, double> metric)
    {
        var first = samples.Where(s => s.First == true).Select(metric).ToList();
        var second = samples.Where(s => s.First == false).Select(metric).ToList();
        return first.Count > 0 && second.Count > 0 ? (Median(first) + Median(second)) / 2 : Median(samples.Select(metric));
    }

    public static int Iterations(string name, int fallback) =>
        int.TryParse(Environment.GetEnvironmentVariable(name), out var value) ? value : fallback;

    /// <summary>Everything runs on the UI thread; nothing is posted.</summary>
    public sealed class ImmediateScheduler : IRenderScheduler
    {
        public bool CheckAccess() => true;
        public void Post(Action work) => work();
    }
}

/// <summary>
/// Premise 6's in-process legs: a styled and themed tree against the same visuals declared as literals (both
/// registries); a theme switch of the styled tree against MAUI's own AppThemeBinding switch over the same views; and,
/// on Android, the default resolver's time in the first and later switches.
/// </summary>
internal static class LookBench
{
    private const int Rows = 1000;
    private static readonly Color Primary = Color.FromArgb("#512BD4");
    private static readonly AppThemeValue<Color> TextThemed = AppThemeValue.Of(Colors.Black, Colors.White);
    private static readonly AppThemeValue<Color> ButtonText = AppThemeValue.Of(Colors.White, Primary);
    private static readonly AppThemeValue<Color> ButtonBack = AppThemeValue.Of(Primary, Colors.White);

    // A registered family (MauiProgram), so every styled text view also runs the font evidence check (spec 905 §2.10).
    private const string Font = "OpenSansRegular";

    private static readonly ElementStyles Styles = ElementStyles.Empty
        .Add(Label("").FontFamily(Font).FontSize(14).TextColor(TextThemed))
        .Add(Button("").FontFamily(Font).FontSize(14).TextColor(ButtonText).BackgroundColor(ButtonBack));

    private static Element Row(int i, string value, bool literal) => literal
        ? HStack(8, Label($"Row {i}").Width(80).FontFamily(Font).FontSize(14).TextColor(Colors.Black), Label(value).FontFamily(Font).FontSize(14).TextColor(Colors.Black),
            Button("Edit").FontFamily(Font).FontSize(14).TextColor(Colors.White).BackgroundColor(Primary)).WithKey(i.ToString())
        : HStack(8, Label($"Row {i}").Width(80), Label(value), Button("Edit")).WithKey(i.ToString());

    private static string[] Rotate(string[] arms, int by) => [.. arms.Skip(by % arms.Length), .. arms.Take(by % arms.Length)];

    private static Element Tree(bool literal, int version, bool reversed)
    {
        var rows = new Element[Rows];
        for (var i = 0; i < Rows; i++)
            rows[reversed ? Rows - 1 - i : i] = Row(i, version == 0 ? $"v{i}" : $"value {i}, revision {version}", literal);
        var stack = VStack(2, rows);
        return literal ? stack : WithStyles(Styles, stack);
    }

    public static async Task RunAsync(Grid host, Label status, Action<string> emit)
    {
        await Task.Delay(500);
        var bounds = new Size(host.Width > 0 ? host.Width : 400, host.Height > 0 ? host.Height : 800);
        var app = Application.Current!;
        app.UserAppTheme = AppTheme.Light;
        await Task.Delay(300);
        var warmup = BenchTiming.Iterations("REACTOR_BENCH_WARMUP", 2);
        var measured = BenchTiming.Iterations("REACTOR_BENCH_MEASURED", 7);
        // REACTOR_BENCH_LOOK_LEGS=styled|switch runs one leg (both by default): PR #29 R5 measures the theme switch alone.
        var legs = Environment.GetEnvironmentVariable("REACTOR_BENCH_LOOK_LEGS");
        var runStyled = string.IsNullOrEmpty(legs) || legs.Contains("styled", StringComparison.Ordinal);
        var runSwitch = string.IsNullOrEmpty(legs) || legs.Contains("switch", StringComparison.Ordinal);
        void SetRoot(object? native)
        {
            host.Clear();
            if (native is not null) host.Add((IView)native);
        }

        // 1. Styled and themed against literal, both registries, interleaved.
        var results = new Dictionary<string, List<BenchTiming.Sample>>();
        string[] scenarios = ["Mount", "UpdateAll", "Reverse"];
        for (var iteration = 0; runStyled && iteration < warmup + measured; iteration++)
            foreach (var (registryName, registry) in new[] { ("controls", (Func<ElementHandlerRegistry>)MauiHandlers.CreateRegistry), ("direct", DirectHandlers.CreateRegistry) })
                foreach (var scenario in scenarios)
                    // Three arms in a rotated order: the styled tree, the literal tree, and the literal tree again
                    // (`literal2`, the calibration: the leg's baseline-vs-baseline control, spec 905 §2.14).
                    foreach (var arm in Rotate(["styled", "literal", "literal2"], iteration))
                    {
                        var literal = arm != "styled";
                        status.Text = $"look {iteration + 1}/{warmup + measured}: {registryName} {scenario} {arm}";
                        BenchTiming.Sample? sample = null;
                        for (var repeat = 0; repeat < BenchTiming.Repeats; repeat++)
                        {
                            if (scenario == "Mount")
                            {
                                // As the mixed benchmark: an identical unmeasured mount first (MixedBench.RunAsync).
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
                        sample = BenchTiming.Fastest(sample, await BenchTiming.Time(host, bounds, () => root.Render(next), noCollections: true));
                        root.Unmount();
                        await Task.Delay(200);
                        }
                        if (iteration < warmup) continue;
                        var key = $"{registryName}/{scenario}/{arm}";
                        if (!results.TryGetValue(key, out var list)) results[key] = list = [];
                        list.Add(sample!);
                    }
        foreach (var (key, samples) in results)
            emit($"REACTOR_BENCH_RESULT {JsonSerializer.Serialize(new Dictionary<string, object> { ["leg"] = "styled", ["key"] = key, ["summary"] = BenchTiming.Summary(samples) })}");

        // 2. A theme switch: Reactor's styled tree (each registry) against MAUI's AppThemeBinding over the same views.
        var switches = new Dictionary<string, List<(double Total, double Resolver)>>();
        var resolver = new List<(int Round, double Ms, int Built, int Registered)>();
        for (var iteration = 0; runSwitch && iteration < warmup + measured; iteration++)
            foreach (var arm in iteration % 2 == 0 ? new[] { "maui", "controls", "direct" } : ["direct", "controls", "maui"])
            {
                status.Text = $"switch {iteration + 1}/{warmup + measured}: {arm}";
                ReactorRoot? root = null;
                if (arm == "maui") SetRoot(PlainTree());
                else
                {
                    root = new ReactorRoot(arm == "controls" ? MauiHandlers.CreateRegistry() : DirectHandlers.CreateRegistry(), new BenchTiming.ImmediateScheduler(), SetRoot);
                    root.Render(Tree(false, 0, false));
                }
                BenchTiming.Layout(host, bounds);
                await Task.Delay(300);
                await BenchTiming.Quiesce();
                var defaults = AndroidDefaults.Current;
                var (ticksBefore, builtBefore) = (defaults?.ElapsedTicks ?? 0, defaults?.ReferencesBuilt ?? 0);
                var start = Stopwatch.GetTimestamp();
                app.UserAppTheme = app.RequestedTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
                var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                var resolverMs = defaults is null ? 0 : Stopwatch.GetElapsedTime(0, defaults.ElapsedTicks - ticksBefore).TotalMilliseconds;
                if (defaults is not null && arm != "maui")
                    resolver.Add((iteration, resolverMs, defaults.ReferencesBuilt - builtBefore, defaults.RegisteredCount));
                await Task.Delay(300);
                root?.Unmount();
                SetRoot(null);
                await Task.Delay(200);
                if (iteration < warmup) continue;
                if (!switches.TryGetValue(arm, out var list)) switches[arm] = list = [];
                list.Add((elapsed, arm == "maui" ? 0 : resolverMs));
            }
        // The switch with and without the Android resolver's pass (spec 905 §2.14: Reactor's projection pass is bounded
        // against MAUI's AppThemeBinding; the resolver, work MAUI doesn't do, is bounded per registered view).
        foreach (var (arm, values) in switches)
            emit($"REACTOR_BENCH_RESULT {JsonSerializer.Serialize(new Dictionary<string, object> { ["leg"] = "switch", ["key"] = arm, ["medianMs"] = BenchTiming.Median(values.Select(v => v.Total)), ["medianExcludingResolverMs"] = BenchTiming.Median(values.Select(v => v.Total - v.Resolver)), ["samples"] = values.Select(v => $"{v.Total:F2}-{v.Resolver:F2}").ToArray() })}");
        if (resolver.Count > 0)
            emit($"REACTOR_BENCH_RESULT {JsonSerializer.Serialize(new Dictionary<string, object> { ["leg"] = "resolver", ["firstMs"] = resolver[0].Ms, ["firstBuilt"] = resolver[0].Built, ["firstRegistered"] = resolver[0].Registered, ["laterMedianMs"] = BenchTiming.Median(resolver.Skip(1).Select(r => r.Ms)), ["laterRegistered"] = (int)BenchTiming.Median(resolver.Skip(1).Select(r => (double)r.Registered)), ["samples"] = resolver.Select(r => $"{r.Ms:F2}ms/{r.Built}/{r.Registered}").ToArray() })}");
        emit($"REACTOR_BENCH_RESULT {JsonSerializer.Serialize(new Dictionary<string, object> { ["leg"] = "shape", ["styledHosts"] = Rows * 3, ["regionRetries"] = BenchTiming.RegionRetries })}");
        emit("REACTOR_BENCH_DONE");
        status.Text = "Done.";
    }

    // The same views in plain MAUI, themed by MAUI's own AppThemeBinding through implicit styles.
    private static View PlainTree()
    {
        var label = new Style(typeof(MauiLabel));
        label.Setters.Add(new Setter { Property = MauiLabel.FontFamilyProperty, Value = Font });
        label.Setters.Add(new Setter { Property = MauiLabel.FontSizeProperty, Value = 14.0 });
        label.Setters.Add(new Setter { Property = MauiLabel.TextColorProperty, Value = new AppThemeBinding { Light = Colors.Black, Dark = Colors.White } });
        var button = new Style(typeof(MauiButton));
        button.Setters.Add(new Setter { Property = MauiButton.FontFamilyProperty, Value = Font });
        button.Setters.Add(new Setter { Property = MauiButton.FontSizeProperty, Value = 14.0 });
        button.Setters.Add(new Setter { Property = MauiButton.TextColorProperty, Value = new AppThemeBinding { Light = Colors.White, Dark = Primary } });
        button.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = new AppThemeBinding { Light = Primary, Dark = Colors.White } });
        var stack = new VerticalStackLayout { Spacing = 2 };
        stack.Resources.Add(label);
        stack.Resources.Add(button);
        for (var i = 0; i < Rows; i++)
            stack.Add(new HorizontalStackLayout { Spacing = 8, Children = { new MauiLabel { Text = $"Row {i}", WidthRequest = 80 }, new MauiLabel { Text = $"v{i}" }, new MauiButton { Text = "Edit" } } });
        return stack;
    }
}

/// <summary>
/// Premise 7: a Controls layout with a direct prefix and a 500-view Controls suffix, against the same edits on an
/// all-Controls layout: batch insertions, keyed moves and a reverse; native child operations counted per sync.
/// </summary>
internal static class MixedBench
{
    private static readonly int Prefix = BenchTiming.Iterations("REACTOR_BENCH_PREFIX", 20);
    private const int Suffix = 500;

    // Native child operations on Controls layouts, from MAUI's layout command mapper.
    private static readonly List<(string Op, int Index)> Ops = [];
    private static bool s_hooked;

    private static void Hook()
    {
        if (s_hooked) return;
        s_hooked = true;
        foreach (var command in new[] { "Add", "Remove", "Clear", "Insert", "Update" })
            Microsoft.Maui.Handlers.LayoutHandler.CommandMapper.AppendToMapping(command, (_, _, args) =>
                Ops.Add((command, args is Microsoft.Maui.Handlers.LayoutHandlerUpdate update ? update.Index : -1)));
    }

    private static Element Item(int key, bool direct) =>
        (direct ? Label($"p{key}") : Label($"s{key}").Set<LabelElement, MauiLabel>(static _ => { })).WithKey(key.ToString());

    private static Element Tree(bool mixed, IReadOnlyList<int> suffix)
    {
        var children = new List<Element>();
        for (var i = 0; i < Prefix; i++) children.Add(Item(-1 - i, direct: mixed));
        children.AddRange(suffix.Select(k => Item(k, direct: false)));
        return VStack([.. children]).Set<VStackElement, VerticalStackLayout>(static _ => { });
    }

    /// <summary>Premise 7's diagnostic: one tree mounted repeatedly, to separate per-mount from amortized costs.</summary>
    public static async Task RepeatAsync(Grid host, Label status, Action<string> emit)
    {
        // REACTOR_BENCH_INJECT_NS doubles as this diagnostic's switch: "nohook" skips the command hook, "controls"
        // declares the prefix as Controls views.
        var variant = Environment.GetEnvironmentVariable("REACTOR_BENCH_INJECT_NS");
        if (variant != "nohook") Hook();
        await Task.Delay(500);
        var bounds = new Size(host.Width > 0 ? host.Width : 400, host.Height > 0 ? host.Height : 800);
        var mixed = Prefix > 0 && variant != "controls";
        var keys = Enumerable.Range(0, Suffix).ToArray();
        for (var i = 0; i < BenchTiming.Iterations("REACTOR_BENCH_MEASURED", 16); i++)
        {
            status.Text = $"repeat {i}";
            long attachStart = 0, attachEnd = 0;
            var root = new ReactorRoot(DirectHandlers.CreateRegistry(), new BenchTiming.ImmediateScheduler(), native =>
            {
                attachStart = GC.GetAllocatedBytesForCurrentThread();
                host.Clear();
                if (native is not null) host.Add((IView)native);
                attachEnd = GC.GetAllocatedBytesForCurrentThread();
            });
            var tree = Tree(mixed, keys);
            await BenchTiming.Quiesce();
            var start = GC.GetAllocatedBytesForCurrentThread();
            root.Render(tree);
            var end = GC.GetAllocatedBytesForCurrentThread();
            BenchTiming.Layout(host, bounds);
            emit($"REACTOR_BENCH_NOTE repeat {i} prefix {Prefix}: before {(attachStart - start) / 1024} KB, attach {(attachEnd - attachStart) / 1024} KB, after {(end - attachEnd) / 1024} KB");
            root.Unmount();
            await Task.Delay(200);
        }
        emit("REACTOR_BENCH_DONE");
    }

    public static async Task RunAsync(Grid host, Label status, Action<string> emit)
    {
        Hook();
        emit($"REACTOR_BENCH_NOTE mixed prefix {Prefix}");
        await Task.Delay(500);
        var bounds = new Size(host.Width > 0 ? host.Width : 400, host.Height > 0 ? host.Height : 800);
        var warmup = BenchTiming.Iterations("REACTOR_BENCH_WARMUP", 2);
        var measured = BenchTiming.Iterations("REACTOR_BENCH_MEASURED", 7);
        long attachBytes = 0, attachTotal = 0;
        int attachGcs = 0;
        void SetRoot(object? native)
        {
            var gcs = GC.CollectionCount(0);
            var total = GC.GetTotalAllocatedBytes(true);
            var before = GC.GetAllocatedBytesForCurrentThread();
            host.Clear();
            if (native is not null) host.Add((IView)native);
            attachBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            attachTotal = GC.GetTotalAllocatedBytes(true) - total;
            attachGcs = GC.CollectionCount(0) - gcs;
        }

        // A scenario's keys for a suffix of `count` views and `edits` insertions and moves (the heavier arm scales both).
        static (int[] Base, int[] Inserted, int[] Moved, int[] Reversed) Keys(int count, int edits)
        {
            var baseKeys = Enumerable.Range(0, count).ToArray();
            var random = new Random(7);
            var inserted = baseKeys.ToList();
            foreach (var position in Enumerable.Range(0, edits).Select(_ => random.Next(count)).Order().Reverse())
                inserted.Insert(position, 10_000 + position * 7 + inserted.Count);
            var moved = baseKeys.ToList();
            foreach (var _ in Enumerable.Range(0, edits))
            {
                var from = random.Next(moved.Count);
                var item = moved[from];
                moved.RemoveAt(from);
                moved.Insert(random.Next(moved.Count + 1), item);
            }
            return (baseKeys, [.. inserted], [.. moved], [.. baseKeys.Reverse()]);
        }
        var normal = Keys(Suffix, 50);
        var heavy = Keys(Suffix * 13 / 10, 65);
        string[] scenarios = ["Mount", "Insert50", "Move50", "Reverse"];
        static int[]? Next(string scenario, (int[] Base, int[] Inserted, int[] Moved, int[] Reversed) keys) => scenario switch
        {
            "Insert50" => keys.Inserted,
            "Move50" => keys.Moved,
            "Reverse" => keys.Reversed,
            _ => null,
        };

        // Four arms, in a seeded random order per iteration and scenario (premise 7 is gated like premise 6, in process):
        // `controls` and `controls2` (the same all-Controls tree twice: the baseline-vs-baseline calibration), `mixed`
        // (the direct prefix with its bridges) and `heavier` (all-Controls, 30% more views and edits in every scenario:
        // the positive control the gate must flag). Random, not a fixed square: attaching on Mac Catalyst allocates a
        // sequence-dependent step, and a fixed cycle can put one arm on the same side of it every time.
        string[] arms = ["controls", "controls2", "mixed", "heavier"];
        var shuffle = new Random(4);
        Element ArmTree(string arm, int[] keys) => Tree(arm == "mixed", keys);

        var results = new Dictionary<string, List<BenchTiming.Sample>>();
        var ops = new Dictionary<string, string>();
        for (var iteration = 0; iteration < warmup + measured; iteration++)
            foreach (var name in scenarios)
                foreach (var arm in arms.OrderBy(_ => shuffle.Next()).ToArray())
                {
                    var keys = arm == "heavier" ? heavy : normal;
                    var (baseKeys, next) = (keys.Base, Next(name, keys));
                    status.Text = $"mixed {iteration + 1}/{warmup + measured}: {name}";
                    // Every arm on the direct registry, so the comparison isolates the bridges: the all-Controls arms'
                    // prefix is Controls views (a no-op Configure), the mixed arm's direct views.
                    BenchTiming.Sample? sample = null;
                    var counted = new List<(string Op, int Index)>();
                    for (var repeat = 0; repeat < BenchTiming.Repeats; repeat++)
                    {
                        if (next is null)
                        {
                            // Attaching to the host allocates a sequence-dependent amount on Mac Catalyst (UIKit and MAUI
                            // state that alternates between a few values, present at 1a8d88c6 and with no direct view at
                            // all): an identical unmeasured mount first puts each arm in the same state.
                            var warm = new ReactorRoot(DirectHandlers.CreateRegistry(), new BenchTiming.ImmediateScheduler(), SetRoot);
                            warm.Render(ArmTree(arm, baseKeys));
                            BenchTiming.Layout(host, bounds);
                            warm.Unmount();
                            await Task.Delay(200);
                    }
                    var root = new ReactorRoot(DirectHandlers.CreateRegistry(), new BenchTiming.ImmediateScheduler(), SetRoot);
                    if (next is not null)
                    {
                        root.Render(ArmTree(arm, baseKeys));
                        BenchTiming.Layout(host, bounds);
                    }
                    Ops.Clear();
                    var run = await BenchTiming.Time(host, bounds, () => root.Render(ArmTree(arm, next ?? baseKeys)));
                    sample = BenchTiming.Fastest(sample, run);
                    counted = Ops.ToList();
                    if (name == "Mount" && iteration >= warmup) emit($"REACTOR_BENCH_NOTE mount {arm}: attach {attachBytes / 1024} KB (process {attachTotal / 1024} KB, gen0 GCs {attachGcs}) of render {run.RenderAllocatedBytes / 1024} KB");
                    root.Unmount();
                    await Task.Delay(200);
                    }
                    if (iteration < warmup) continue;
                    var key = $"{name}/{arm}";
                    if (!results.TryGetValue(key, out var list)) results[key] = list = [];
                    list.Add(sample!);
                    // Native operations on the layout: the multiset of commands, and the most any index was inserted at.
                    var maxTouches = counted.Where(o => o.Op == "Insert").GroupBy(o => o.Index).Select(g => g.Count()).DefaultIfEmpty(0).Max();
                    ops[key] = $"{string.Join(",", counted.GroupBy(o => o.Op).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"))};maxInsertsAtOneIndex:{maxTouches}";
                }
        // Each key's samples in iteration order, so the gate pairs the arms by iteration (paired.py --mixed).
        foreach (var (key, samples) in results)
            emit($"REACTOR_BENCH_RESULT {JsonSerializer.Serialize(new Dictionary<string, object> { ["leg"] = "mixed", ["key"] = key, ["summary"] = BenchTiming.Summary(samples), ["ops"] = ops[key], ["render"] = samples.Select(x => x.RenderMs).ToArray(), ["layout"] = samples.Select(x => x.LayoutMs).ToArray(), ["alloc"] = samples.Select(x => x.AllocatedBytes / 1024.0).ToArray() })}");
        emit("REACTOR_BENCH_DONE");
        status.Text = "Done.";
    }
}

/// <summary>A diagnostic: what one direct view in an attached Controls layout allocates, step by step.</summary>
internal static class ProbeBench
{
    private static long Bytes(Action action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    public static async Task RunAsync(Grid host, Label status, Action<string> emit)
    {
        await Task.Delay(500);
        for (var round = 0; round < 3; round++)
        {
            var layout = new VerticalStackLayout();
            host.Clear();
            host.Add(layout);
            await Task.Delay(200);
            for (var i = 0; i < 500; i++) layout.Add(new MauiLabel { Text = $"s{i}" });
            await Task.Delay(300);
            var controlsLabel = Bytes(() => layout.Insert(0, new MauiLabel { Text = "c" }));
            var direct = new DirectLabel();
            var directInsert = Bytes(() => layout.Insert(0, direct));
            var bridge = Bytes(() => ReactorBridge.Create(new DirectLabel()));
            var direct2 = new DirectLabel();
            var sync = Bytes(() => BridgeTopology.SyncLayout(layout, (object[])[direct2, .. layout.Cast<object>()]));
            var natives = layout.Cast<object>().ToList();
            var resync = Bytes(() => BridgeTopology.SyncLayout(layout, natives));
            // Attaching a built layout (handler creation for the whole tree): all Controls, and one direct view first.
            long Attach(bool withDirect)
            {
                var built = new VerticalStackLayout();
                var natives = new List<object>();
                if (withDirect) natives.Add(new DirectLabel());
                for (var i = 0; i < (withDirect ? 500 : 501); i++) natives.Add(new MauiLabel { Text = $"s{i}" });
                BridgeTopology.SyncLayout(built, natives);
                host.Clear();
                GC.Collect();
                return Bytes(() => host.Add(built));
            }
            var attachControls = Attach(false);
            var attachMixed = Attach(true);
            // Through Reactor: render detached, then attach.
            (long Render, long Attach) Reactor(bool mixed)
            {
                object? rendered = null;
                var root = new ReactorRoot(DirectHandlers.CreateRegistry(), new BenchTiming.ImmediateScheduler(), native => rendered = native);
                var children = new List<Element> { mixed ? Factories.Label("p") : Factories.Label("p").Set<LabelElement, MauiLabel>(static _ => { }) };
                children.AddRange(Enumerable.Range(0, 500).Select(i => (Element)Factories.Label($"s{i}").Set<LabelElement, MauiLabel>(static _ => { })));
                var tree = Factories.VStack([.. children]).Set<VStackElement, VerticalStackLayout>(static _ => { });
                host.Clear();
                GC.Collect();
                var render = Bytes(() => root.Render(tree));
                GC.Collect();
                var attach = Bytes(() => host.Add((IView)rendered!));
                host.Clear();
                root.Unmount();
                return (render, attach);
            }
            var reactorControls = Reactor(false);
            var reactorMixed = Reactor(true);
            // As the benchmark mounts: the root attaches inside the render; the attach itself measured apart.
            (long Total, long Attach) Inline(bool mixed)
            {
                long attach = 0;
                var root = new ReactorRoot(DirectHandlers.CreateRegistry(), new BenchTiming.ImmediateScheduler(), native =>
                {
                    host.Clear();
                    if (native is not null) attach = Bytes(() => host.Add((IView)native));
                });
                var children = new List<Element> { (mixed ? Factories.Label("p") : Factories.Label("p").Set<LabelElement, MauiLabel>(static _ => { })).WithKey("-1") };
                children.AddRange(Enumerable.Range(0, 500).Select(i => (Element)Factories.Label($"s{i}").Set<LabelElement, MauiLabel>(static _ => { }).WithKey(i.ToString())));
                var tree = Factories.VStack([.. children]).Set<VStackElement, VerticalStackLayout>(static _ => { });
                GC.Collect();
                var total = Bytes(() => root.Render(tree));
                root.Unmount();
                host.Clear();
                return (total, attach);
            }
            var inlineControls = Inline(false);
            var inlineMixed = Inline(true);
            emit($"REACTOR_BENCH_RESULT {{\"leg\":\"probe-inline\",\"round\":{round},\"totalControls\":{inlineControls.Total},\"totalMixed\":{inlineMixed.Total},\"attachControls\":{inlineControls.Attach},\"attachMixed\":{inlineMixed.Attach}}}");
            emit($"REACTOR_BENCH_RESULT {{\"leg\":\"probe-reactor\",\"round\":{round},\"renderControls\":{reactorControls.Render},\"renderMixed\":{reactorMixed.Render},\"attachControls\":{reactorControls.Attach},\"attachMixed\":{reactorMixed.Attach}}}");
            emit($"REACTOR_BENCH_RESULT {{\"leg\":\"probe\",\"round\":{round},\"attachControls\":{attachControls},\"attachMixed\":{attachMixed},\"controlsLabelInsert\":{controlsLabel},\"directInsert\":{directInsert},\"bridgeCreate\":{bridge},\"syncOneDirect\":{sync},\"resyncUnchanged\":{resync}}}");
        }
        emit("REACTOR_BENCH_DONE");
    }
}
