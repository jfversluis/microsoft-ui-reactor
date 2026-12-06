using System.Text.Json;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Reactor.Maui.Benchmark;

/// <summary>
/// Spec 906 §3.7 premise 8 (as decided in §3.8.7), REACTOR_BENCH_MODE=interaction: 200 rows, each with a pointer and a drag
/// source, mounted against the same rows with the same two MAUI recognizers added by hand (<c>maui</c>, through
/// <c>.Set</c>), in rotated arms, both registries; render and forced layout time and allocations. Gate: within
/// T = max(3%, 2 s) of the maui rows, s the noise of two identical tap arms. Attribution arms: <c>tap</c> (one recognizer:
/// the distance to maui is MAUI's second recognizer) and <c>bare</c> (none); the element records' bytes are measured apart.
/// </summary>
internal static class InteractionBench
{
    private const int Rows = 200;

    private static Element Tree(string arm) => VStack(2, [.. Enumerable.Range(0, Rows).Select(i =>
    {
        var row = Label($"row {i}").Height(24);
        return arm switch
        {
            "ix" => row.OnPointerEntered(static (_, _) => { }).OnPointerPressed(static (_, _) => { }).OnDragStart(() => i),
            "bare" => row,
            "maui" => row.Set<LabelElement, Label>(static label =>
            {
                if (label.GestureRecognizers.Count > 0) return;
                var pointer = new PointerGestureRecognizer { Buttons = ButtonsMask.Primary | ButtonsMask.Secondary };
                pointer.PointerPressed += static (_, _) => { };
                pointer.PointerMoved += static (_, _) => { };
                pointer.PointerReleased += static (_, _) => { };
                pointer.PointerEntered += static (_, _) => { };
                pointer.PointerExited += static (_, _) => { };
                label.GestureRecognizers.Add(pointer);
                var drag = new DragGestureRecognizer();
                drag.DragStarting += static (_, _) => { };
                drag.DropCompleted += static (_, _) => { };
                label.GestureRecognizers.Add(drag);
            }),
            _ => row.OnTap(static () => { }),
        };
    })]);

    public static async Task RunAsync(Grid host, Label status, Action<string> emit)
    {
        await Task.Delay(500);
        var warmup = BenchTiming.Iterations("REACTOR_BENCH_WARMUP", 2);
        var measured = BenchTiming.Iterations("REACTOR_BENCH_MEASURED", 9);
        emit($"REACTOR_BENCH_ENV {JsonSerializer.Serialize(new Dictionary<string, object> { ["mode"] = "interaction", ["platform"] = DeviceInfo.Platform.ToString(), ["model"] = DeviceInfo.Model, ["version"] = DeviceInfo.VersionString })}");
        var bounds = new Size(host.Width > 0 ? host.Width : 800, host.Height > 0 ? host.Height : 1200);

        void SetRoot(object? native)
        {
            host.Clear();
            if (native is not null) host.Add((IView)native);
        }

        foreach (var registry in new[] { "controls", "direct" })
        {
            var samples = new Dictionary<string, List<BenchTiming.Sample>>();
            var elementBytes = new Dictionary<string, List<double>>();
            // .Set renders a Controls view on the direct registry too (as the recognizers do): the maui arm is both registries'.
            string[] arms = ["tap", "tap2", "ix", "bare", "maui"];
            for (var iteration = 0; iteration < warmup + measured; iteration++)
                foreach (var arm in Rotate(arms, iteration))
                {
                    status.Text = $"interaction {registry} {iteration + 1}/{warmup + measured}: {arm}";
                    SetRoot(null);
                    var root = new ReactorRoot(registry == "controls" ? MauiHandlers.CreateRegistry() : DirectHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), SetRoot);
                    // The rows' element records alone, outside the timed window (which builds them too): the attribution's
                    // "records" share.
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    _ = Tree(arm);
                    var built = GC.GetAllocatedBytesForCurrentThread() - before;
                    var sample = await BenchTiming.Time(host, bounds, () => root.Render(Tree(arm)));
                    root.Unmount();
                    if (iteration < warmup) continue;
                    if (!samples.TryGetValue(arm, out var list)) samples[arm] = list = [];
                    list.Add(sample);
                    if (!elementBytes.TryGetValue(arm, out var bytes)) elementBytes[arm] = bytes = [];
                    bytes.Add(built);
                }
            foreach (var metric in new[] { "render", "layout", "bytes" })
            {
                double Value(BenchTiming.Sample s) => metric switch { "render" => s.RenderMs, "layout" => s.LayoutMs, _ => s.AllocatedBytes };
                // The gate (spec 906 §3.8.7): Reactor's rows against the same MAUI recognizers added by hand. Against the
                // tap rows (ixOverTap) the difference is mostly MAUI's: two recognizers against one.
                var ratios = Enumerable.Range(0, measured).Select(i => Value(samples["ix"][i]) / Value(samples["maui"][i]) - 1).ToList();
                var noise = Enumerable.Range(0, measured).Select(i => Math.Abs(Value(samples["tap2"][i]) / Value(samples["tap"][i]) - 1)).ToList();
                var effect = Median(ratios);
                var s = Median(noise);
                var tolerance = Math.Max(0.03, 2 * s);
                emit(Line("rows", $"{registry}/{metric}", new
                {
                    tap = Median(samples["tap"].Select(Value)),
                    tap2 = Median(samples["tap2"].Select(Value)),
                    ix = Median(samples["ix"].Select(Value)),
                    bare = Median(samples["bare"].Select(Value)),
                    maui = Median(samples["maui"].Select(Value)),
                    effect,
                    noise = s,
                    tolerance,
                    pass = effect <= tolerance,
                    // The rows' recognizers against none: what the pointer and drag source cost over a tap's.
                    tapOverBare = Median(Enumerable.Range(0, measured).Select(i => Value(samples["tap"][i]) / Value(samples["bare"][i]) - 1)),
                    ixOverBare = Median(Enumerable.Range(0, measured).Select(i => Value(samples["ix"][i]) / Value(samples["bare"][i]) - 1)),
                    ixOverTap = Median(Enumerable.Range(0, measured).Select(i => Value(samples["ix"][i]) / Value(samples["tap"][i]) - 1)),
                    mauiOverTap = Median(Enumerable.Range(0, measured).Select(i => Value(samples["maui"][i]) / Value(samples["tap"][i]) - 1)),
                    // Per row: the element records' bytes of the ix and maui arms (their difference is Reactor's records).
                    ixElementBytesPerRow = Median(elementBytes["ix"]) / Rows,
                    mauiElementBytesPerRow = Median(elementBytes["maui"]) / Rows,
                }));
            }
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
}
