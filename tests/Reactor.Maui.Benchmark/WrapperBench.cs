using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Reactor.Maui.Benchmark;

/// <summary>
/// Spec 907 §5.5 (review M12), REACTOR_BENCH_MODE=wrappers: what WG7a's slot walk costs a direct-registry update once a
/// generated wrapper is mounted. 1000 direct labels updated (every text changes), rotated arms in one process, medians of
/// the measured iterations, each sample's texts read back:
/// <list type="bullet">
/// <item><c>none</c>: no slotted host anywhere (the walk is skipped: the process-wide count is 0);</item>
/// <item><c>mounted</c>: a wrapper with slots mounted in another root (every direct host's choice walks its ancestors);</item>
/// <item><c>inside</c>: the labels inside the wrapper's <c>IView</c> slot (the walk finds the slotted host on each).</item>
/// </list>
/// </summary>
internal static class WrapperBench
{
    private const int Rows = 1000;

    private sealed record SlotHostElement(Element? Body) : ViewElement;

    private static readonly ControlDescriptor<SlotHostElement, ContentView> Slotted = ControlDescriptor.Create<SlotHostElement, ContentView>()
        .WithChildren(new Slots<SlotHostElement, ContentView>().View("Body", static e => e.Body, static (c, v) => c.Content = (View?)v));

    public static async Task RunAsync(Grid host, Label status, Action<string> emit)
    {
        await Task.Delay(500);
        var warmup = BenchTiming.Iterations("REACTOR_BENCH_WARMUP", 2);
        var measured = BenchTiming.Iterations("REACTOR_BENCH_MEASURED", 9);
        emit($"REACTOR_BENCH_ENV {JsonSerializer.Serialize(new Dictionary<string, object> { ["mode"] = "wrappers", ["platform"] = DeviceInfo.Platform.ToString(), ["model"] = DeviceInfo.Model, ["version"] = DeviceInfo.VersionString })}");
        var registry = DirectHandlers.CreateRegistry().Register(Slotted);
        var samples = new Dictionary<string, List<double>> { ["none"] = [], ["mounted"] = [], ["inside"] = [] };
        var failures = new List<string>();
        static Element Labels(int generation) => VStack([.. Enumerable.Range(0, Rows).Select(i => Label($"row {i} g{generation}").WithKey($"{i}"))]);
        for (var iteration = 0; iteration < warmup + measured; iteration++)
        {
            status.Text = $"wrappers {iteration + 1}/{warmup + measured}";
            foreach (var arm in Rotate(["none", "mounted", "inside"], iteration))
            {
                var holder = new ContentView();
                var other = new ContentView();
                host.Clear();
                host.Add(holder);
                host.Add(other);
                var root = new ReactorRoot(registry, new MauiRenderScheduler(host.Dispatcher), native => holder.Content = native is null ? null : Props.AsView(native));
                var otherRoot = new ReactorRoot(registry, new MauiRenderScheduler(host.Dispatcher), native => other.Content = native is null ? null : Props.AsView(native));
                if (arm == "mounted") otherRoot.Render(new SlotHostElement(Label("elsewhere")));
                Element Tree(int generation) => arm == "inside" ? new SlotHostElement(Labels(generation)) : Labels(generation);
                root.Render(Tree(0));
                await BenchTiming.Quiesce();
                var clock = Stopwatch.StartNew();
                root.Render(Tree(1));
                clock.Stop();
                await Task.Delay(30);
                if (Verify(holder, arm, failures) && iteration >= warmup) samples[arm].Add(clock.Elapsed.TotalMilliseconds);
                root.Unmount();
                otherRoot.Unmount();
            }
        }
        var none = Median(samples["none"]);
        var result = new
        {
            noneMs = none,
            mountedMs = Median(samples["mounted"]),
            insideMs = Median(samples["inside"]),
            mountedRatio = Median(samples["mounted"]) / none,
            insideRatio = Median(samples["inside"]) / none,
            samples = samples.ToDictionary(kv => kv.Key, kv => kv.Value.Count),
            failures = failures.Take(5).ToArray(),
        };
        emit($"REACTOR_BENCH_RESULT {JsonSerializer.Serialize(new Dictionary<string, object> { ["leg"] = "wrappers", ["key"] = "update-all-1000", ["summary"] = result })}");
        if (failures.Count > 0) emit($"REACTOR_BENCH_ERROR wrappers: {failures.Count} samples failed their read-back");
        emit("REACTOR_BENCH_DONE");
    }

    // Every label shows generation 1, read from the mounted views.
    private static bool Verify(ContentView holder, string arm, List<string> failures)
    {
        var labels = ((IVisualTreeElement)holder).GetVisualTreeDescendants().OfType<ILabel>().ToList();
        if (labels.Count != Rows || labels.Any(l => l.Text?.EndsWith(" g1", StringComparison.Ordinal) != true))
        {
            failures.Add($"{arm}: {labels.Count} labels, first '{labels.FirstOrDefault()?.Text}'");
            return false;
        }
        return true;
    }

    private static string[] Rotate(string[] arms, int by) => [.. arms.Skip(by % arms.Length), .. arms.Take(by % arms.Length)];

    private static double Median(List<double> values)
    {
        var list = values.Order().ToList();
        return list.Count == 0 ? double.NaN : list[list.Count / 2];
    }
}
