using System.Text.Json;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Reactor.Maui.Benchmark;

/// <summary>
/// Spec 072 §3.7 premise 8, REACTOR_BENCH_MODE=interaction: 200 rows, each with a pointer and a drag source, mounted against
/// the same rows with <c>.OnTap</c> (twice: the control and its calibration), in rotated arms, both registries; render and
/// forced layout time and allocations. Gate: within T = max(3%, 2 s) of the tap rows, s the tap-vs-tap noise. A diagnostic
/// arm (<c>bare</c>) mounts the rows with no recognizer, which attributes the recognizers' own cost; on the Controls
/// registry a second (<c>maui</c>) adds the same two MAUI recognizers by hand (<c>.Set</c>), which separates Reactor's
/// share of the rows' cost from MAUI's.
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
            // The direct registry's views aren't MAUI Labels (the .Set wouldn't run): the maui arm is the Controls registry's.
            string[] arms = registry == "controls" ? ["tap", "tap2", "ix", "bare", "maui"] : ["tap", "tap2", "ix", "bare"];
            for (var iteration = 0; iteration < warmup + measured; iteration++)
                foreach (var arm in Rotate(arms, iteration))
                {
                    status.Text = $"interaction {registry} {iteration + 1}/{warmup + measured}: {arm}";
                    SetRoot(null);
                    var root = new ReactorRoot(registry == "controls" ? MauiHandlers.CreateRegistry() : DirectHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), SetRoot);
                    var sample = await BenchTiming.Time(host, bounds, () => root.Render(Tree(arm)));
                    root.Unmount();
                    if (iteration < warmup) continue;
                    if (!samples.TryGetValue(arm, out var list)) samples[arm] = list = [];
                    list.Add(sample);
                }
            foreach (var metric in new[] { "render", "layout", "bytes" })
            {
                double Value(BenchTiming.Sample s) => metric switch { "render" => s.RenderMs, "layout" => s.LayoutMs, _ => s.AllocatedBytes };
                var ratios = Enumerable.Range(0, measured).Select(i => Value(samples["ix"][i]) / Value(samples["tap"][i]) - 1).ToList();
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
                    effect,
                    noise = s,
                    tolerance,
                    pass = effect <= tolerance,
                    // The rows' recognizers against none: what the pointer and drag source cost over a tap's.
                    tapOverBare = Median(Enumerable.Range(0, measured).Select(i => Value(samples["tap"][i]) / Value(samples["bare"][i]) - 1)),
                    ixOverBare = Median(Enumerable.Range(0, measured).Select(i => Value(samples["ix"][i]) / Value(samples["bare"][i]) - 1)),
                    // Reactor's rows against MAUI's own recognizers added by hand: Reactor's share (Controls only).
                    maui = samples.TryGetValue("maui", out var m) ? Median(m.Select(Value)) : (double?)null,
                    ixOverMaui = samples.TryGetValue("maui", out var m2)
                        ? Median(Enumerable.Range(0, measured).Select(i => Value(samples["ix"][i]) / Value(m2[i]) - 1)) : (double?)null,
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
