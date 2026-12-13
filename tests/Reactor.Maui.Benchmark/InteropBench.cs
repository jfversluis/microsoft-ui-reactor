using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Reactor.Maui.Benchmark;

/// <summary>
/// Spec 907 §3.7 premise 7, REACTOR_BENCH_MODE=interop: rotated arms in one process, the median of the measured
/// iterations, allocations by <c>GC.GetAllocatedBytesForCurrentThread()</c> on the main thread. Both sides of every
/// comparison perform identical, verified, changing writes; no comparison against a no-op.
/// <list type="bullet">
/// <item>200 rows, each a Controls <c>Label</c> whose text changes on every update: <c>XamlHost(() =&gt; new Label(), …)</c>
/// against Reactor's own <c>Label(text)</c> on the Controls registry. Mount and update-all each within 1.25×; after each
/// sample every platform label's text is read back on both sides, and a sample whose texts don't all match fails the run;</item>
/// <item><c>UseService</c> in 200 components re-rendered: the hook's bytes per render after the first (boundary: the hook's
/// entry to its return; comparator: <c>UseState</c> read the same way): 0;</item>
/// <item>a <c>ReactorView</c> mount of a 200-label tree within 1.1× of the same tree in a <c>ReactorPage</c>, both given the
/// same services, the trees' platform texts verified.</item>
/// </list>
/// </summary>
internal static class InteropBench
{
    private const int Rows = 200;

    public static async Task RunAsync(Grid host, Label status, Action<string> emit)
    {
        await Task.Delay(500);
        var warmup = BenchTiming.Iterations("REACTOR_BENCH_WARMUP", 2);
        var measured = BenchTiming.Iterations("REACTOR_BENCH_MEASURED", 9);
        emit($"REACTOR_BENCH_ENV {JsonSerializer.Serialize(new Dictionary<string, object> { ["mode"] = "interop", ["platform"] = DeviceInfo.Platform.ToString(), ["model"] = DeviceInfo.Model, ["version"] = DeviceInfo.VersionString })}");
        var failures = new List<string>();
        var failed = new List<string>();

        // ── 200 rows: XamlHost against Reactor's Label ──────────────────────
        static Element Tree(string arm, int generation) => VStack([.. Enumerable.Range(0, Rows).Select(i =>
        {
            var text = $"row {i} g{generation}";
            return arm == "xamlhost"
                ? (Element)XamlHost(static () => new Label(), l => ((Label)l).Text = text).WithKey($"{i}")
                : Label(text).WithKey($"{i}");
        })]);
        var mount = new Dictionary<string, List<(double Ms, long Bytes)>> { ["xamlhost"] = [], ["label"] = [] };
        var update = new Dictionary<string, List<(double Ms, long Bytes)>> { ["xamlhost"] = [], ["label"] = [] };
        for (var iteration = 0; iteration < warmup + measured; iteration++)
        {
            status.Text = $"interop rows {iteration + 1}/{warmup + measured}";
            foreach (var arm in Rotate(["xamlhost", "label"], iteration))
            {
                var holder = new ContentView();
                host.Clear();
                host.Add(holder);
                var root = new ReactorRoot(MauiHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), native => holder.Content = (View?)native);
                await BenchTiming.Quiesce();
                var (ms, bytes) = Measure(() => root.Render(Tree(arm, 0)));
                await Task.Delay(50);
                // A sample counts only if both sides showed what they were given (premise 7); a discarded one fails the run.
                if (Verify(holder, 0, arm, "mount", failures) && iteration >= warmup) mount[arm].Add((ms, bytes));
                await BenchTiming.Quiesce();
                (ms, bytes) = Measure(() => root.Render(Tree(arm, 1)));
                await Task.Delay(50);
                if (Verify(holder, 1, arm, "update", failures) && iteration >= warmup) update[arm].Add((ms, bytes));
                root.Unmount();
            }
        }
        Result("rows", "mount", Compare(mount, 1.25, out var pass), pass);
        Result("rows", "update-all", Compare(update, 1.25, out pass), pass);

        // ── UseService in 200 components ────────────────────────────────────
        {
            ServiceCounter.HookBytes = 0;
            ServiceCounter.StateBytes = 0;
            ServiceCounter.Renders = 0;
            ServiceCounter.Measured = 0;
            ServiceCounter.ControlBytes = 0;
            var services = new BenchServices();
            var scope = new ServiceScope(services);
            var holder = new ContentView();
            host.Clear();
            host.Add(holder);
            var root = new ReactorRoot(MauiHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), native => holder.Content = (View?)native);
            Element Services(int generation) => ReactorServices.Scope.Provide(scope,
                VStack([.. Enumerable.Range(0, Rows).Select(i => Component<ServiceCounter, int>(generation).WithKey($"{i}"))]));
            for (var generation = 0; generation < 10; generation++) root.Render(Services(generation));
            var hookPass = ServiceCounter.HookBytes == 0 && services.Resolutions == Rows && ServiceCounter.Renders == Rows * 10
                && ServiceCounter.Measured == Rows * 9 && ServiceCounter.ControlBytes >= ServiceCounter.Measured * 16L;
            Result("services", "hook-bytes", new
            {
                renders = ServiceCounter.Renders,
                measured = ServiceCounter.Measured,
                hookBytesAfterFirst = ServiceCounter.HookBytes,
                useStateBytesAfterFirst = ServiceCounter.StateBytes,
                controlBytesPerRender = ServiceCounter.Measured == 0 ? 0 : ServiceCounter.ControlBytes / ServiceCounter.Measured,
                resolutions = services.Resolutions,
                pass = hookPass,
            }, hookPass);
            root.Unmount();
        }

        // ── ReactorView against ReactorPage ─────────────────────────────────
        // HostsPerSample mounts per sample, so one sample is tens of milliseconds and the 1.10 bound is above the timer's
        // and the scheduler's noise (a single ~3 ms mount missed it by chance, PR #28's review).
        {
            const int HostsPerSample = 10;
            var services = new BenchServices();
            static Element Labels(string arm) => VStack([.. Enumerable.Range(0, Rows).Select(i => Label($"{arm} {i}").WithKey($"{i}"))]);
            var hosts = new Dictionary<string, List<(double Ms, long Bytes)>> { ["view"] = [], ["page"] = [] };
            for (var iteration = 0; iteration < warmup + measured; iteration++)
            {
                status.Text = $"interop hosts {iteration + 1}/{warmup + measured}";
                foreach (var arm in Rotate(["view", "page"], iteration))
                {
                    await BenchTiming.Quiesce();
                    var contents = new View[HostsPerSample];
                    var (ms, bytes) = Measure(() =>
                    {
                        for (var n = 0; n < HostsPerSample; n++)
                            contents[n] = arm == "view"
                                ? new ReactorView(Labels(arm), services: services)
                                : new ReactorPage(Labels(arm), services: services).Content;
                    });
                    // Verified once laid out: the page's content (not the page) goes in the window, as the view does.
                    var shown = new VerticalStackLayout();
                    foreach (var content in contents)
                    {
                        if (arm == "page" && content.Parent is ContentPage owner) owner.Content = null;
                        shown.Add(content);
                    }
                    host.Clear();
                    host.Add(new ScrollView { Content = shown });
                    await Task.Delay(120);
                    var verified = true;
                    foreach (var content in contents)
                        verified &= VerifyTexts(arm == "view" ? ((ReactorView)content).Content : content, i => $"{arm} {i}", arm, "host mount", failures);
                    if (verified && iteration >= warmup) hosts[arm].Add((ms / HostsPerSample, bytes / HostsPerSample));
                    host.Clear();
                }
            }
            Result("hosts", "mount", Compare(new() { ["xamlhost"] = hosts["view"], ["label"] = hosts["page"] }, 1.10, out var hostsPass), hostsPass);
        }

#if REACTOR_BENCH_TOOLKIT
        // ── 200 rows each with one IconTintColorBehavior (spec 907 §4.5) ────
        // .Behavior against the same rows written by hand: .OnMount adds the behavior (with the color) and .Set writes its
        // TintColor on every update. Both sides write the same changing color on every render (each generation moves every
        // row's color), and both are verified after each sample: every row's behavior read back with the declared color.
        {
            var glyph = new FontImageSource { Glyph = "\u25CF", FontFamily = "OpenSansRegular", Size = 16, Color = Colors.Black };
            Color[] palette = [Colors.Red, Colors.Green, Colors.Blue, Colors.Orange, Colors.Purple];
            Color ColorOf(int row, int generation) => palette[(row + generation) % palette.Length];
            Element Tinted(string arm, int generation) => VStack([.. Enumerable.Range(0, Rows).Select(i =>
            {
                var color = ColorOf(i, generation);
                var image = Image(glyph).AccessibilityHidden().Width(16).Height(16).WithKey($"{i}");
                return arm == "behavior"
                    ? (Element)image.Behavior(() => new CommunityToolkit.Maui.Behaviors.IconTintColorBehavior(), b => b.TintColor = color)
                    : image
                        .OnMount(v => v.Behaviors.Add(new CommunityToolkit.Maui.Behaviors.IconTintColorBehavior { TintColor = color }))
                        .Set<ImageElement, Image>(v => { if (v.Behaviors.Count > 0) ((CommunityToolkit.Maui.Behaviors.IconTintColorBehavior)v.Behaviors[0]).TintColor = color; });
            })]);
            bool VerifyTints(ContentView holder, int generation, string arm, string phase)
            {
                if (holder.Content is not Layout layout || layout.Count != Rows)
                {
                    failures.Add($"{arm} {phase}: {Rows} rows expected");
                    return false;
                }
                for (var i = 0; i < Rows; i++)
                {
                    var behaviors = ((Image)layout[i]).Behaviors;
                    if (behaviors.Count != 1 || behaviors[0] is not CommunityToolkit.Maui.Behaviors.IconTintColorBehavior tint || !Equals(tint.TintColor, ColorOf(i, generation)))
                    {
                        failures.Add($"{arm} {phase}: row {i} has {behaviors.Count} behaviors, tint {(behaviors.FirstOrDefault() as CommunityToolkit.Maui.Behaviors.IconTintColorBehavior)?.TintColor}, expected {ColorOf(i, generation)}");
                        return false;
                    }
                }
                return true;
            }
            var bmount = new Dictionary<string, List<(double Ms, long Bytes)>> { ["xamlhost"] = [], ["label"] = [] };
            var bupdate = new Dictionary<string, List<(double Ms, long Bytes)>> { ["xamlhost"] = [], ["label"] = [] };
            for (var iteration = 0; iteration < warmup + measured; iteration++)
            {
                status.Text = $"interop behaviors {iteration + 1}/{warmup + measured}";
                foreach (var arm in Rotate(["behavior", "hand"], iteration))
                {
                    var key = arm == "behavior" ? "xamlhost" : "label";
                    var holder = new ContentView();
                    host.Clear();
                    host.Add(holder);
                    var root = new ReactorRoot(MauiHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), native => holder.Content = (View?)native);
                    await BenchTiming.Quiesce();
                    var (ms, bytes) = Measure(() => root.Render(Tinted(arm, 0)));
                    await Task.Delay(50);
                    if (VerifyTints(holder, 0, arm, "mount") && iteration >= warmup) bmount[key].Add((ms, bytes));
                    for (var generation = 1; generation <= 3; generation++)
                    {
                        await BenchTiming.Quiesce();
                        (ms, bytes) = Measure(() => root.Render(Tinted(arm, generation)));
                        await Task.Delay(30);
                        if (VerifyTints(holder, generation, arm, "update") && iteration >= warmup) bupdate[key].Add((ms, bytes));
                    }
                    root.Unmount();
                }
            }
            // "xamlhost" is the candidate's slot in Compare (here .Behavior), "label" the comparator's (the hand-written rows).
            Result("behaviors", "mount", Compare(bmount, 1.25, out var bpass), bpass);
            Result("behaviors", "update-all", Compare(bupdate, 1.25, out bpass), bpass);
        }
#endif

        Result("verify", "texts", new { failures = failures.Count, first = failures.Take(5).ToArray(), pass = failures.Count == 0 }, failures.Count == 0);
        // run.sh exits non-zero on an error line: any premise that failed fails the run.
        if (failed.Count > 0) emit($"REACTOR_BENCH_ERROR interop premises failed: {string.Join(", ", failed)}");
        emit("REACTOR_BENCH_DONE");

        void Result(string leg, string key, object summary, bool passed)
        {
            emit(Line(leg, key, summary));
            if (!passed) failed.Add($"{leg}/{key}");
        }
    }

    private static (double Ms, long Bytes) Measure(Action work)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew();
        work();
        clock.Stop();
        return (clock.Elapsed.TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static object Compare(Dictionary<string, List<(double Ms, long Bytes)>> samples, double bound, out bool pass)
    {
        var candidateMs = Median(samples["xamlhost"].Select(s => s.Ms));
        var baselineMs = Median(samples["label"].Select(s => s.Ms));
        // Every measured iteration verified on both sides, or the comparison is not a measurement.
        pass = samples["xamlhost"].Count > 0 && samples["xamlhost"].Count == samples["label"].Count && candidateMs <= baselineMs * bound;
        return new
        {
            candidateMs, baselineMs, ratio = candidateMs / baselineMs, bound,
            samples = samples["xamlhost"].Count,
            candidateBytes = Median(samples["xamlhost"].Select(s => (double)s.Bytes)),
            baselineBytes = Median(samples["label"].Select(s => (double)s.Bytes)),
            pass,
        };
    }

    private static bool Verify(ContentView holder, int generation, string arm, string phase, List<string> failures) =>
        VerifyTexts(holder.Content, i => $"row {i} g{generation}", arm, phase, failures);

    private static bool VerifyTexts(object? stack, Func<int, string> expected, string arm, string phase, List<string> failures)
    {
        if (stack is not Layout layout || layout.Count != Rows)
        {
            failures.Add($"{arm} {phase}: {Rows} rows expected, found {(stack as Layout)?.Count.ToString() ?? stack?.GetType().Name ?? "null"}");
            return false;
        }
        for (var i = 0; i < Rows; i++)
        {
            var text = PlatformText(layout[i]);
            if (text != expected(i))
            {
                failures.Add($"{arm} {phase}: row {i} shows '{text}', expected '{expected(i)}'");
                return false;
            }
        }
        return true;
    }

    private static string? PlatformText(IView view) => view.Handler?.PlatformView switch
    {
#if IOS || MACCATALYST
        UIKit.UILabel label => label.Text,
#elif ANDROID
        Android.Widget.TextView text => text.Text,
#endif
        _ => null,
    };

    // A comparison whose samples were all rejected by its read-back has NaN medians; it is reported (and fails), not thrown.
    private static readonly JsonSerializerOptions LineOptions = new() { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

    private static string Line(string leg, string key, object summary) =>
        $"REACTOR_BENCH_RESULT {JsonSerializer.Serialize(new Dictionary<string, object> { ["leg"] = leg, ["key"] = key, ["summary"] = summary }, LineOptions)}";

    private static string[] Rotate(string[] arms, int by) => [.. arms.Skip(by % arms.Length), .. arms.Take(by % arms.Length)];

    private static double Median(IEnumerable<double> values)
    {
        var list = values.Order().ToList();
        return list.Count == 0 ? double.NaN : list[list.Count / 2];
    }

    internal sealed record Greeting(int Id);

    private sealed class BenchServices : IServiceProvider
    {
        public int Resolutions;
        private readonly Greeting _greeting = new(1);

        public object? GetService(Type serviceType)
        {
            if (serviceType != typeof(Greeting)) return null;
            Resolutions++;
            return _greeting;
        }
    }

    private sealed class ServiceCounter : Component<int>
    {
        public static long HookBytes;
        public static long StateBytes;
        public static int Renders;
        public static int Measured;
        public static long ControlBytes;
        private bool _rendered;

        public override Element Render()
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var greeting = UseService<Greeting>();
            var middle = GC.GetAllocatedBytesForCurrentThread();
            UseState(true);
            var after = GC.GetAllocatedBytesForCurrentThread();
            // The zero reads' positive control: the same instrument around a known 24-byte allocation.
            var control = new object();
            var controlAfter = GC.GetAllocatedBytesForCurrentThread();
            GC.KeepAlive(control);
            // A field, not state: a state flip would schedule an extra render per component.
            if (_rendered)
            {
                HookBytes += middle - before;
                StateBytes += after - middle;
                ControlBytes += controlAfter - after;
                Measured++;
            }
            _rendered = true;
            Renders++;
            return Label($"{greeting.Id} {Props}");
        }
    }
}
