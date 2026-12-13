using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Reactor.Maui.Benchmark;

/// <summary>
/// Renders the same element tree through the Controls renderer and the direct renderer and
/// times each operation: the Reactor render (reconcile plus property writes and native view
/// creation) followed by a forced MAUI measure and arrange of the whole tree. Renderers are
/// interleaved so drift (thermal, JIT, GC) affects both equally.
/// </summary>
public sealed class BenchmarkPage : ContentPage
{
    private const int Rows = 1000;
    // Paired runs (spec 905 §2.14) launch the app once per sample and set fewer iterations per launch.
    private static readonly int Warmup = int.TryParse(Environment.GetEnvironmentVariable("REACTOR_BENCH_WARMUP"), out var w) ? w : 2;
    private static readonly int Measured = int.TryParse(Environment.GetEnvironmentVariable("REACTOR_BENCH_MEASURED"), out var m) ? m : 7;

    // UpdateOne lasts about 10 ms, so a single run lands on whichever of the platform's timing modes is current (on Mac
    // Catalyst they differ by a third), and Android's longer scenarios have heavy tails (a 25 ms Mount layout at 40 to
    // 75 ms in any arm). Paired runs (spec 905 §2.14) set REACTOR_BENCH_SHORT_REPEAT to run every scenario that many
    // times in a row and keep the fastest render and layout (and the smallest allocation).
    private static readonly int ShortRepeat = int.TryParse(Environment.GetEnvironmentVariable("REACTOR_BENCH_SHORT_REPEAT"), out var r) && r > 1 ? r : 1;
    private const int ChangedRow = Rows / 2;
    private const int SettleMs = 250;
    private const int GcSettleMs = 1000;

    private readonly Grid _host = [];
    private readonly Label _status = new() { Text = "Starting…", Margin = new Thickness(12) };
    private bool _started;

    public BenchmarkPage()
    {
        // The projection's injected overhead (a candidate-only test switch, internal to Reactor), set before any render.
        long.TryParse(Environment.GetEnvironmentVariable("REACTOR_BENCH_INJECT_NS"), out var injectNs);
        int.TryParse(Environment.GetEnvironmentVariable("REACTOR_BENCH_INJECT_BYTES"), out var injectBytes);
        Microsoft.UI.Reactor.Hosting.ReactorRoot.InjectProjectionCost(injectNs, injectBytes);
        Content = new Grid
        {
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)],
            Children = { _status, _host },
        };
        Microsoft.Maui.Controls.Grid.SetRow(_host, 1);
        Loaded += async (_, _) =>
        {
            if (_started) return;
            _started = true;
            try
            {
                switch (Environment.GetEnvironmentVariable("REACTOR_BENCH_MODE"))
                {
                    case "look":
                        await LookBench.RunAsync(_host, _status, Emit);
                        break;
                    case "mixed":
                        await MixedBench.RunAsync(_host, _status, Emit);
                        break;
                    case "repeat":
                        await MixedBench.RepeatAsync(_host, _status, Emit);
                        break;
                    case "probe":
                        await ProbeBench.RunAsync(_host, _status, Emit);
                        break;
                    case "lookprobe":
                        await LookProbe.RunAsync(_host, _status, Emit);
                        break;
                    case "layoutprobe":
                        await LayoutProbe.RunAsync(_host, _status, Emit);
                        break;
                    case "gapprobe":
                        await LayoutProbe.GapProbeAsync(_host, _status, Emit);
                        break;
                    case "modeprobe":
                        await ModeProbeAsync();
                        break;
                    case "anim":
                        await AnimBench.RunAsync(_host, _status, Emit);
                        break;
                    case "flow":
                        await FlowBench.RunAsync(_host, _status, Emit);
                        break;
                    case "desktop":
                        await DesktopBench.RunAsync(_host, _status, Emit);
                        break;
                    case "interaction":
                        await InteractionBench.RunAsync(_host, _status, Emit);
                        break;
                    case "interop":
                        await InteropBench.RunAsync(_host, _status, Emit);
                        break;
                    case "wrappers":
                        await WrapperBench.RunAsync(_host, _status, Emit);
                        break;
                    default:
                        await RunAsync();
                        break;
                }
            }
            catch (Exception ex)
            {
                Emit($"REACTOR_BENCH_ERROR {ex}");
                _status.Text = ex.ToString();
            }
        };
    }

    private sealed record Renderer(string Name, ReactorRoot Root, Shape Shape);

    /// <summary>How rows are built. Default compares the two renderers; anchor mode compares component shapes.</summary>
    private enum Shape { PlainRows, ComponentRows, AnchoredComponentRows }

    // REACTOR_BENCH_MODE=anchor measures what a native anchor per component (spec 901 §5) would
    // cost: both legs use the direct renderer and render each row as a component; the anchored leg
    // wraps each component's output in a single-child pass-through layout, as an anchor would.
    private static readonly bool AnchorMode = Environment.GetEnvironmentVariable("REACTOR_BENCH_MODE") == "anchor";

    private sealed record RowProps(int Index, string Value, bool Anchored);

    private sealed class RowComponent : Component<RowProps>
    {
        public override Element Render()
        {
            var row = HStack(8, Label($"Row {Props.Index}").Width(80), Label(Props.Value), Button("Edit"));
            return Props.Anchored ? VStack(row) : row;
        }
    }

    /// <summary>Layout facts that must be identical across renderers; they prove both did the same work.</summary>
    private sealed record Check(double LabelWidth, double LabelFrameWidth, double LastRowY, double TotalHeight);

    // Writes: Android's resolver's repairs inside the timed region; Generation: the theme generation after it (diagnostics).
    private sealed record Sample(double RenderMs, double LayoutMs, long AllocatedBytes, int Collections, Check Check, int Writes = 0, long Generation = 0)
    {
        public double TotalMs => RenderMs + LayoutMs;
    }

    private enum Scenario { Mount, UpdateAll, UpdateOne, Reverse }

    private async Task RunAsync()
    {
        await Task.Delay(500);
        // Layout is forced at the host's real size, so it is the same pass the next frame would run.
        // Measuring at another size would make the forced and real passes invalidate each other's
        // native measure caches, adding a full re-measure to whichever one runs next.
        var bounds = new Size(_host.Width > 0 ? _host.Width : 400, _host.Height > 0 ? _host.Height : 800);
        var scheduler = new ImmediateScheduler();
        var renderers = AnchorMode
            ? new[]
            {
                new Renderer("components", new ReactorRoot(DirectHandlers.CreateRegistry(), scheduler, SetRoot), Shape.ComponentRows),
                new Renderer("anchored", new ReactorRoot(DirectHandlers.CreateRegistry(), scheduler, SetRoot), Shape.AnchoredComponentRows),
            }
            : new[]
            {
                new Renderer("controls", new ReactorRoot(MauiHandlers.CreateRegistry(), scheduler, SetRoot), Shape.PlainRows),
                new Renderer("direct", new ReactorRoot(DirectHandlers.CreateRegistry(), scheduler, SetRoot), Shape.PlainRows),
            };

        var results = new Dictionary<(string, Scenario), List<Sample>>();
        var scenarios = Scenarios();
        for (var iteration = 0; iteration < Warmup + Measured; iteration++)
        {
            foreach (var scenario in scenarios)
            {
                // Alternate which renderer goes first, so neither always runs on a warmer cache.
                var order = iteration % 2 == 0 ? renderers : renderers.AsEnumerable().Reverse();
                foreach (var renderer in order)
                {
                    _status.Text = $"Iteration {iteration + 1}/{Warmup + Measured}: {scenario} ({renderer.Name})";
                    var sample = ShortRepeat > 1
                        ? await FastestOfAsync(renderer, scenario, bounds)
                        : await RunScenarioAsync(renderer, scenario, bounds);
                    if (iteration >= Warmup)
                    {
                        if (!results.TryGetValue((renderer.Name, scenario), out var list))
                            results[(renderer.Name, scenario)] = list = [];
                        list.Add(sample);
                    }
                }
            }
        }

        Report(results, bounds, renderers[0].Name, renderers[1].Name);
    }

    /// <summary>The scenarios to run: all, or the comma-separated REACTOR_BENCH_SCENARIOS (a focused paired leg).</summary>
    private static Scenario[] Scenarios()
    {
        var names = Environment.GetEnvironmentVariable("REACTOR_BENCH_SCENARIOS");
        return string.IsNullOrWhiteSpace(names)
            ? Enum.GetValues<Scenario>()
            : [.. names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Enum.Parse<Scenario>)];
    }

    private async Task<Sample> FastestOfAsync(Renderer renderer, Scenario scenario, Size bounds)
    {
        var samples = new List<Sample>();
        for (var i = 0; i < ShortRepeat; i++) samples.Add(await RunScenarioAsync(renderer, scenario, bounds));
        return samples[0] with
        {
            RenderMs = samples.Min(s => s.RenderMs),
            LayoutMs = samples.Min(s => s.LayoutMs),
            AllocatedBytes = samples.Min(s => s.AllocatedBytes),
            Writes = samples.Max(s => s.Writes),
            Generation = samples.Max(s => s.Generation),
        };
    }

    private async Task<Sample> RunScenarioAsync(Renderer renderer, Scenario scenario, Size bounds, NoGc noGc = NoGc.None, Action<string>? probe = null)
    {
        var (name, root, shape) = (renderer.Name, renderer.Root, renderer.Shape);
        // Untimed setup: every scenario except Mount starts from a mounted, laid-out tree.
        IView? lastRowBefore = null;
        if (scenario != Scenario.Mount)
        {
            root.Render(Tree(shape, version: 0, changedRowVersion: 0, reversed: false));
            Layout(bounds);
            lastRowBefore = RowView(Rows - 1);
            await Task.Delay(SettleMs);
        }

        var next = scenario switch
        {
            Scenario.Mount => Tree(shape, 0, 0, false),
            Scenario.UpdateAll => Tree(shape, 1, 1, false),
            Scenario.UpdateOne => Tree(shape, 0, 1, false),
            _ => Tree(shape, 0, 0, true),
        };

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        // On Android each .NET GC also starts a concurrent Java GC on another thread. With
        // thousands of views alive it runs for hundreds of milliseconds, and the UI thread blocks
        // on it at its next JNI peer access, which would land inside the timer. Let it finish.
        var region = noGc == NoGc.BeforeSettle && GC.TryStartNoGCRegion(192L * 1024 * 1024);
        await Task.Delay(GcSettleMs);

        if (probe is not null) probe(ProbeEnvironment());
        region |= noGc == NoGc.AfterSettle && GC.TryStartNoGCRegion(192L * 1024 * 1024);
        var regionHeld = !region || System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion;
        var writesBefore = AndroidDefaults.Current?.Writes ?? 0;
        var collectionsBefore = GC.CollectionCount(0);
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        BeginTrace($"bench {name} {scenario} render");
        root.Render(next);
        EndTrace();
        var rendered = Stopwatch.GetTimestamp();
        BeginTrace($"bench {name} {scenario} layout");
        var size = Layout(bounds);
        EndTrace();
        var laidOut = Stopwatch.GetTimestamp();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        var collections = GC.CollectionCount(0) - collectionsBefore;
        if (region && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
        if (noGc != NoGc.None && !(region && regionHeld)) throw new InvalidOperationException("The no-GC region could not start or ended before the timer.");

        var sample = new Sample(
            Stopwatch.GetElapsedTime(start, rendered).TotalMilliseconds,
            Stopwatch.GetElapsedTime(rendered, laidOut).TotalMilliseconds,
            allocated,
            collections,
            Validate(scenario, shape, size, lastRowBefore),
            (AndroidDefaults.Current?.Writes ?? 0) - writesBefore,
            ThemeSource.Current.Read().Generation);

        // Untimed teardown, and a pause so the platform can process removals and draw.
        root.Unmount();
        await Task.Delay(SettleMs);
        return sample;
    }

    /// <summary>Where a diagnostic no-GC region starts: none, after the settle (just before the timer), or before it.</summary>
    private enum NoGc { None, AfterSettle, BeforeSettle }

    private static double s_spinSink;

    /// <summary>
    /// Untimed facts about the moment before a timed region: a fixed managed loop's time (the CPU the UI thread
    /// gets) and, on Android, one JNI call on the host's peer (it blocks while a Java collection is running).
    /// </summary>
    private string ProbeEnvironment()
    {
        var start = Stopwatch.GetTimestamp();
        var x = 1.0;
        for (var i = 0; i < 200_000; i++) x = x * 1.0000001 + 1e-9;
        s_spinSink = x;
        var spinUs = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        var jniUs = 0.0;
#if ANDROID
        if (_host.Handler?.PlatformView is Android.Views.View view)
        {
            start = Stopwatch.GetTimestamp();
            _ = view.IsAttachedToWindow;
            jniUs = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        }
#endif
        return $"spin {spinUs:F0}us jni {jniUs:F0}us";
    }

    /// <summary>
    /// REACTOR_BENCH_MODE=modeprobe (spec 905 §2.14): the paired protocol's two bimodal metrics on Android,
    /// UpdateOne/direct and UpdateAll/controls, timed REACTOR_BENCH_MEASURED times (default 24) as the default
    /// benchmark times them, rotating plain timing (<c>plain</c>), a no-GC region started just before the timer
    /// (<c>nogc</c>, as the look leg first did) and one started before the GC settle (<c>nogc-early</c>), each sample
    /// with the probe above, so a slow sample can be told apart: a collection, a running Java collection, or less CPU
    /// for the UI thread.
    /// </summary>
    private async Task ModeProbeAsync()
    {
        await Task.Delay(500);
        var bounds = new Size(_host.Width > 0 ? _host.Width : 400, _host.Height > 0 ? _host.Height : 800);
        var scheduler = new ImmediateScheduler();
        var controls = new Renderer("controls", new ReactorRoot(MauiHandlers.CreateRegistry(), scheduler, SetRoot), Shape.PlainRows);
        var direct = new Renderer("direct", new ReactorRoot(DirectHandlers.CreateRegistry(), scheduler, SetRoot), Shape.PlainRows);
        var count = int.TryParse(Environment.GetEnvironmentVariable("REACTOR_BENCH_MEASURED"), out var n) && n > 0 ? n : 24;
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < 2; i++)
        {
            await RunScenarioAsync(direct, Scenario.UpdateOne, bounds);
            await RunScenarioAsync(controls, Scenario.UpdateAll, bounds);
        }
        for (var i = 0; i < count; i++)
            foreach (var (renderer, scenario) in new[] { (direct, Scenario.UpdateOne), (controls, Scenario.UpdateAll) })
                foreach (var noGc in Enumerable.Range(0, 3).Select(k => (NoGc)((k + i) % 3)))
                {
                    var arm = noGc switch { NoGc.None => "plain", NoGc.AfterSettle => "nogc", _ => "nogc-early" };
                    _status.Text = $"modeprobe {i + 1}/{count} {renderer.Name} {scenario} {arm}";
                    var environment = "";
                    var sample = await RunScenarioAsync(renderer, scenario, bounds, noGc, e => environment = e);
                    Emit($"REACTOR_BENCH_NOTE modeprobe t={clock.Elapsed.TotalSeconds:F0}s {scenario}/{renderer.Name} {arm} " +
                        $"render {sample.RenderMs:F2} layout {sample.LayoutMs:F2} gc {sample.Collections} {environment}");
                }
        Emit("REACTOR_BENCH_DONE");
    }

    private IView RowView(int index) => ((IList<IView>)_host[0])[index];

    // The row's own HStack, inside the anchor when there is one.
    private IList<IView> RowContent(int index, Shape shape)
    {
        var row = RowView(index);
        return (IList<IView>)(shape == Shape.AnchoredComponentRows ? ((IList<IView>)row)[0] : row);
    }

    /// <summary>
    /// Checks, outside the timer, that the operation really completed: the changed label shows the
    /// expected text, it and the last row were arranged, and a reorder moved the existing native rows.
    /// Any failure aborts the run. The returned facts are compared across renderers in the report.
    /// </summary>
    private Check Validate(Scenario scenario, Shape shape, Size size, IView? lastRowBefore)
    {
        var rowIndex = scenario == Scenario.UpdateOne ? ChangedRow : 0;
        var row = RowContent(rowIndex, shape);
        var label = row[1];
        var expectedRow = scenario == Scenario.Reverse ? Rows - 1 - rowIndex : rowIndex;
        var expectedText = scenario is Scenario.UpdateAll or Scenario.UpdateOne
            ? $"value {expectedRow}, revision 1"
            : $"v{expectedRow}";
        var actualText = ((ILabel)label).Text;
        if (actualText != expectedText)
            throw new InvalidOperationException($"{scenario}: row {rowIndex} shows '{actualText}', expected '{expectedText}'.");

        if (scenario == Scenario.Reverse && !ReferenceEquals(RowView(0), lastRowBefore))
            throw new InvalidOperationException("Reverse: the first row is not the native view that was last before the reorder.");

        var lastRow = RowView(Rows - 1);
        if (label.Frame.Width <= 0 || lastRow.Frame.Y <= 0)
            throw new InvalidOperationException(
                $"{scenario}: layout did not complete (label frame {label.Frame}, last row frame {lastRow.Frame}).");

        return new Check(label.DesiredSize.Width, label.Frame.Width, lastRow.Frame.Y, size.Height);
    }

    private Size Layout(Size bounds)
    {
        var host = (IView)_host;
        var size = host.Measure(bounds.Width, bounds.Height);
        host.Arrange(new Rect(Point.Zero, bounds));
#if IOS || MACCATALYST
        // On iOS, Arrange only sets the host's bounds; descendants are arranged in LayoutSubviews.
        // Run that pass now so it is inside the timer. Android arranges children inside Arrange.
        (_host.Handler?.PlatformView as UIKit.UIView)?.LayoutIfNeeded();
#elif WINDOWS
        // On Windows (spec 908 §7.3), MAUI's layout panel measures and arranges its children in XAML's own layout pass;
        // run that pass now, so it is inside the timer as on the other platforms.
        (_host.Handler?.PlatformView as Microsoft.UI.Xaml.UIElement)?.UpdateLayout();
#endif
        return size;
    }

    private void SetRoot(object? native)
    {
        _host.Clear();
        if (native is not null) _host.Add((IView)native);
    }

    // Each row's value text differs in length between versions, so an update changes its measured size.
    private static Element Tree(Shape shape, int version, int changedRowVersion, bool reversed)
    {
        var rows = new Element[Rows];
        for (var i = 0; i < Rows; i++)
        {
            var rowVersion = i == ChangedRow ? changedRowVersion : version;
            var value = rowVersion == 0 ? $"v{i}" : $"value {i}, revision {rowVersion}";
            rows[reversed ? Rows - 1 - i : i] = shape == Shape.PlainRows
                ? HStack(8, Label($"Row {i}").Width(80), Label(value), Button("Edit")).WithKey(i.ToString())
                : Component<RowComponent, RowProps>(new(i, value, shape == Shape.AnchoredComponentRows)).WithKey(i.ToString());
        }
        return VStack(2, rows);
    }

    private void Report(Dictionary<(string Renderer, Scenario Scenario), List<Sample>> results, Size bounds, string baseline, string variant)
    {
        var platform = DeviceInfo.Current;
        var environment = new
        {
            platform = platform.Platform.ToString(),
            device = $"{platform.Manufacturer} {platform.Model}",
            deviceType = platform.DeviceType.ToString(),
            os = platform.VersionString,
            runtime = RuntimeInformation.FrameworkDescription,
            dynamicCode = RuntimeFeature.IsDynamicCodeCompiled,
            mode = AnchorMode ? "anchor" : "renderers",
            baseline,
            variant,
            rows = Rows,
            measured = Measured,
            width = bounds.Width,
            height = bounds.Height,
        };
        Emit($"REACTOR_BENCH_ENV {JsonSerializer.Serialize(environment)}");

        var table = new StringBuilder();
        table.AppendLine($"{environment.device} · {environment.platform} {environment.os} · {Rows} rows · median of {Measured}");
        foreach (var scenario in Scenarios())
        {
            var a = Summarize(results[(baseline, scenario)]);
            var b = Summarize(results[(variant, scenario)]);
            var line = new Dictionary<string, object>
            {
                ["scenario"] = scenario.ToString(),
                [baseline] = a,
                [variant] = b,
                ["totalDelta"] = Delta(a.TotalMs, b.TotalMs),
                ["allocDelta"] = Delta(a.AllocatedKB, b.AllocatedKB),
                ["layoutMatches"] = a.Checks.Count == 1 && a.Checks.SetEquals(b.Checks),
            };
            Emit($"REACTOR_BENCH_RESULT {JsonSerializer.Serialize(line)}");
            table.AppendLine($"{scenario}: {baseline} {a.TotalMs:F1} ms / {a.AllocatedKB:F0} KB, {variant} {b.TotalMs:F1} ms / {b.AllocatedKB:F0} KB ({line["totalDelta"]}, alloc {line["allocDelta"]}){((bool)line["layoutMatches"] ? "" : " LAYOUT MISMATCH")}");
        }
        Emit("REACTOR_BENCH_DONE");
        _status.Text = table.ToString();
    }

    private static Summary Summarize(List<Sample> samples) => new(
        Median(samples.Select(s => s.RenderMs)),
        Median(samples.Select(s => s.LayoutMs)),
        Median(samples.Select(s => s.TotalMs)),
        Median(samples.Select(s => (double)s.AllocatedBytes)) / 1024,
        samples.Min(s => s.TotalMs),
        samples.Max(s => s.TotalMs),
        samples.Select(s => s.Check).ToHashSet(),
        samples.Select(s => $"{s.RenderMs:F0}+{s.LayoutMs:F0}/gc{s.Collections}/w{s.Writes}/g{s.Generation}").ToArray());

    // Checks holds every distinct layout outcome; a healthy run has exactly one, shared by both renderers.
    private sealed record Summary(double RenderMs, double LayoutMs, double TotalMs, double AllocatedKB, double MinMs, double MaxMs, HashSet<Check> Checks, string[] SamplesMs);

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
    }

    private static string Delta(double baseline, double value) =>
        baseline == 0 ? "n/a" : $"{(value - baseline) / baseline * 100:+0;-0}%";

    internal static void Emit(string line) => Console.WriteLine(line);

    // Sections show up in Perfetto/systrace captures on Android, to attribute time inside a phase.
    private static void BeginTrace(string name)
    {
#if ANDROID
        Android.OS.Trace.BeginSection(name);
#endif
    }

    private static void EndTrace()
    {
#if ANDROID
        Android.OS.Trace.EndSection();
#endif
    }

    /// <summary>Everything runs on the UI thread and no state is set, so nothing is ever posted.</summary>
    private sealed class ImmediateScheduler : IRenderScheduler
    {
        public bool CheckAccess() => true;
        public void Post(Action work) => work();
    }
}
