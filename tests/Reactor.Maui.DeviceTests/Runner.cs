using System.Diagnostics;
using Microsoft.Maui.Dispatching;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;

namespace Reactor.Maui.DeviceTests;

/// <summary>A device fixture; <paramref name="TimeoutSeconds"/> is the runner's limit for it.</summary>
/// <summary>A device fixture. An <paramref name="OnDemand"/> one (a long characterization) runs only when a filter selects it.</summary>
public sealed record Fixture(string Name, Func<FixtureContext, Task> Run, int TimeoutSeconds = 30, bool OnDemand = false);

/// <summary>A failed check inside a fixture.</summary>
public sealed class CheckFailedException(string message) : Exception(message);

/// <summary>A fixture that doesn't apply on this platform; reported as TAP's <c># SKIP</c>.</summary>
public sealed class SkipException(string reason) : Exception(reason);

/// <summary>
/// Mounts one fixture's tree into the test window, through the real MAUI handlers of the platform
/// the app runs on, and gives the fixture ways to wait for and inspect the result.
/// </summary>
public sealed class FixtureContext(Window window)
{
    private ReactorRoot? _root;

    /// <summary>The root <see cref="Show"/> mounted; for fixtures that set its internal seams.</summary>
    internal ReactorRoot? RootForTests => _root;
    private readonly ContentPage _viewHost = new();
    private WindowPageSetter? _pages;

    /// <summary>The window-page setter ReactorWindow uses, so fixtures exercise its Android workaround.</summary>
    internal WindowPageSetter Pages => _pages ??= new(window, UnhandledErrors.Add);

    public Window Window => window;
    public List<Exception> UnhandledErrors { get; } = [];

    public void Show(Element element, ElementHandlerRegistry? registry = null)
    {
        _root = new ReactorRoot(registry ?? MauiHandlers.CreateRegistry(), new MauiRenderScheduler(window.Dispatcher), SetNative);
        _root.UnhandledException += UnhandledErrors.Add;
        Render(element);
    }

    public void Render(Element element) => _root!.Render(MauiContexts.Window.Provide(window, element));

    /// <summary>Shows a plain MAUI view, without Reactor, for characterizing MAUI itself.</summary>
    public void ShowNative(View view)
    {
        _viewHost.Content = view;
        Pages.Set(_viewHost);
    }

    private bool _keepWindowPage;

    /// <summary>Unmounts the tree. <paramref name="keepWindowPage"/> leaves its page in the window.</summary>
    public void Unmount(bool keepWindowPage = false)
    {
        _keepWindowPage = keepWindowPage;
        _root?.Unmount();
        _root = null;
    }

    private void SetNative(object? native)
    {
        if (native is null && _keepWindowPage) return;
        if (native is Page page)
        {
            Pages.Set(page);
            return;
        }
        _viewHost.Content = native is null ? null : Props.AsView(native);
        Pages.Set(_viewHost);
    }

    /// <summary>
    /// Waits until the work Reactor has queued on the UI thread has run: a render a state change
    /// scheduled, the reports and restores that render posted, and one more round of each. Reactor queues
    /// through the window's dispatcher, so a barrier dispatched the same way runs after everything queued
    /// before it. A plain delay doesn't order with that queue: on iOS and Mac Catalyst a
    /// <c>Task.Delay</c> continuation or <c>MainThread.InvokeOnMainThreadAsync</c> goes through the run
    /// loop, the dispatcher through the main GCD queue, and under load the first can run while a render
    /// is still waiting in the second.
    /// </summary>
    public async Task Drain(int rounds = 3)
    {
        for (var i = 0; i < rounds; i++)
            await window.Dispatcher.DispatchAsync(() => { });
    }

    /// <summary>Waits, letting the UI thread run, until <paramref name="condition"/> holds.</summary>
    /// <summary><see cref="WaitFor"/> for a condition that needs an asynchronous read (Windows' pixel capture).</summary>
    public async Task WaitForAsync(Func<Task<bool>> condition, string what, int timeoutMs = 5000)
    {
        var clock = global::System.Diagnostics.Stopwatch.StartNew();
        while (!await condition())
        {
            if (clock.ElapsedMilliseconds > timeoutMs) throw new CheckFailedException($"timed out after {timeoutMs} ms waiting for {what}");
            await Task.Delay(16);
        }
    }

    public async Task WaitFor(Func<bool> condition, string what, int timeoutMs = 5000)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.ElapsedMilliseconds > timeoutMs) throw new CheckFailedException($"timed out after {timeoutMs} ms waiting for {what}");
            await Task.Delay(16);
        }
    }

    /// <summary>Lets animations and posted work finish, so a later check sees the settled state.</summary>
    public Task Settle(int milliseconds = 400) => Task.Delay(milliseconds);

    public T Find<T>(Func<T, bool>? predicate = null) where T : class =>
        FindAll(predicate).FirstOrDefault() ?? throw new CheckFailedException($"no {typeof(T).Name} found on screen");

    public T? TryFind<T>(Func<T, bool>? predicate = null) where T : class => FindAll(predicate).FirstOrDefault();

    public T ById<T>(string automationId) where T : class, IView =>
        Find<T>(v => v.AutomationId == automationId);

    public IEnumerable<T> FindAll<T>(Func<T, bool>? predicate = null) where T : class
    {
        var pending = new Stack<IVisualTreeElement>();
        pending.Push(window);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            // A Reactor bridge stands for the direct view it represents (spec 905 §2.11.1 rule 12).
            if (ReactorVisualTree.Resolve(node) is T match && (predicate is null || predicate(match))) yield return match;
            var children = node.GetVisualChildren();
            for (var i = children.Count - 1; i >= 0; i--) pending.Push(children[i]);
        }
    }

    public static void Check(bool condition, string message)
    {
        if (!condition) throw new CheckFailedException(message);
    }

    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new CheckFailedException($"{what}: expected <{expected}>, got <{actual}>");
    }

    public static void Close(double expected, double actual, string what, double tolerance = 1)
    {
        if (double.IsNaN(actual) || Math.Abs(expected - actual) > tolerance)
            throw new CheckFailedException($"{what}: expected {expected:0.##} ± {tolerance}, got {actual:0.##}");
    }
}

/// <summary>Runs the fixtures one by one and reports TAP on stdout and in a file.</summary>
public static class Runner
{
    public const string DoneMarker = "# REACTOR-DEVICE-TESTS-DONE";

    public static async Task RunAsync(Window window, string? filter)
    {
        var fixtures = Fixtures.All
            // "a|b" runs the fixtures matching either substring, in their usual order.
            .Where(f => string.IsNullOrEmpty(filter)
                ? !f.OnDemand
                : filter.Split('|').Any(part => part.Length > 0 && f.Name.Contains(part, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        // Repeat runs (diagnostics): the selected fixtures N times in one process, in their order.
        if (int.TryParse(Environment.GetEnvironmentVariable("REACTOR_DEVICE_TEST_REPEAT"), out var repeat) && repeat > 1)
            fixtures = [.. Enumerable.Range(0, repeat).SelectMany(_ => fixtures)];
        // GC stress (diagnostics): a full collection every N ms from a background thread, so a window in which a managed
        // peer can be collected while its native object is still in use is reached far more often than by chance.
        if (int.TryParse(Environment.GetEnvironmentVariable("REACTOR_GC_STRESS_MS"), out var stressMs) && stressMs > 0)
            new Thread(() =>
            {
                while (true)
                {
                    Thread.Sleep(stressMs);
                    GC.Collect();
                }
            }) { IsBackground = true, Name = "GC stress" }.Start();
        GcEvents.Start();
        var report = new List<string>();
        // Spec 908 (4g): a host that can't read the app's console (a WinUI app launched into another session)
        // names a file that each line is appended to as it is emitted, so a crash keeps the report so far.
        var stream = Environment.GetEnvironmentVariable("REACTOR_DEVICE_TEST_TAP_FILE");
        void Emit(string line)
        {
            report.Add(line);
            Console.WriteLine(line);
            if (!string.IsNullOrEmpty(stream)) File.AppendAllText(stream, line + Environment.NewLine);
        }

        // For a host that answers this run's requests (host-gestures.py): their ids start again each run, so they are
        // keyed by this run's id. Not a TAP line.
        Console.WriteLine($"REACTOR-RUN {Guid.NewGuid():N}");
        Emit($"# Reactor MAUI device tests on {DeviceInfo.Platform} {DeviceInfo.VersionString} ({DeviceInfo.Idiom}, {DeviceInfo.DeviceType})");
        Emit($"1..{fixtures.Count}");
#if WINDOWS
        // Spec 908 WR2: the gate's prerequisites, measured in the app's own session by the APIs the fixtures use.
        var desktop = WinNative.OpenInputDesktop(0, false, 0x0100);
        if (desktop != 0) WinNative.CloseDesktop(desktop);
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle((Microsoft.UI.Xaml.Window)window.Handler!.PlatformView!);
        Emit($"# windows prerequisites: animations {(new global::Windows.UI.ViewManagement.UISettings().AnimationsEnabled)}; input desktop {(desktop != 0 ? "open" : "unavailable")}; foreground {WinNative.GetForegroundWindow() == hwnd}");
#endif
#if IOS
        Emit($"# keyboard warm-up: {await KeyboardWarmup.RunAsync()}");
#endif
        // DIAG (round 4, not for merge): a ballast of small objects kept for the whole run, so every full collection is as
        // long as the suite's (a fresh app's take a few ms).
        var ballastMb = int.TryParse(Environment.GetEnvironmentVariable("REACTOR_DIAG_BALLAST_M"), out var ballastM) ? ballastM : 0;
        var ballast = Enumerable.Range(0, ballastMb).Select(_ => { var a = new object[1_000_000]; for (var k = 0; k < a.Length; k++) a[k] = new object(); return a; }).ToList();
        if (ballastMb > 0)
        {
            var before = GC.GetTotalPauseDuration();
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: false);
            Emit($"# diag ballast: {ballastMb} M objects; a full collection {(GC.GetTotalPauseDuration() - before).TotalMilliseconds:0} ms");
        }
        var failures = 0;
        var skips = 0;
        // The leak census: each fixture's context (its tree, its pages) should be collectable once it's over.
        var finished = new List<(int Index, string Name, WeakReference Context)>();
        // Spec 908 (4g): a host that restarts the app after a crash names the fixture to resume at (1-based, same
        // filter, so the numbers match) and a file that holds the fixture now running, so the crash is attributed.
        var from = int.TryParse(Environment.GetEnvironmentVariable("REACTOR_DEVICE_TEST_FROM"), out var start) ? start : 1;
        var current = Environment.GetEnvironmentVariable("REACTOR_DEVICE_TEST_CURRENT_FILE");
        for (var i = Math.Max(0, from - 1); i < fixtures.Count; i++)
        {
            var fixture = fixtures[i];
            if (!string.IsNullOrEmpty(current)) File.WriteAllText(current, $"{i + 1}\t{fixture.Name}");
            // For a host that supervises the app (run.sh on Mac Catalyst): not a TAP line, so the report leaves it out.
            Console.WriteLine($"REACTOR-FIXTURE-START {i + 1} {fixture.TimeoutSeconds} {fixture.Name}");
            var context = new FixtureContext(window);
            var clock = Stopwatch.StartNew();
            var stalls = new StallMonitor();
            string? stallWitness = null;
            string? failure = null;
            string? skipped = null;
            try
            {
                var run = fixture.Run(context);
                if (await Task.WhenAny(run, Task.Delay(fixture.TimeoutSeconds * 1000)) != run)
                {
                    failure = $"timed out after {fixture.TimeoutSeconds} s";
                    // Still running, it would act on the next fixture's screen (rotate it, navigate it):
                    // its own waits end it soon, so the teardown waits for that first.
                    if (await Task.WhenAny(run, Task.Delay(30_000)) != run) failure += "; still running 30 s later";
                }
                else await run;
            }
            catch (SkipException skip)
            {
                skipped = skip.Message;
            }
            catch (Exception ex)
            {
                failure = ex is CheckFailedException ? ex.Message : ex.ToString();
            }
            finally
            {
                // The fixture's own time only: the teardown's waits are the runner's.
                stalls.Dispose();
                stallWitness = stalls.Summary(always: failure is not null);
                // A dialog left on screen would hold back every later fixture's dialogs: close it first.
                if (NativeDialogs.Count(window) > 0 && !await NativeDialogs.CloseAll(window))
                    failure ??= $"teardown: a native dialog could not be closed: {NativeDialogs.Describe(window)}";
                try
                {
                    context.Unmount();
                }
                catch (Exception ex)
                {
                    failure ??= "unmount failed: " + ex;
                }
                // Through the fixture's setter, which waits for a navigation the fixture left running
                // (replacing the page under it crashes MAUI on Android); a swap still waiting after
                // that is dropped, so it can't land on the next fixture's page.
                var blank = new ContentPage();
                context.Pages.Set(blank);
                var settle = Stopwatch.StartNew();
                while (!ReferenceEquals(window.Page, blank) && settle.ElapsedMilliseconds < 10_000) await Task.Delay(16);
                if (!ReferenceEquals(window.Page, blank))
                {
                    failure ??= "teardown: the window page was not replaced within 10 s";
                    context.Pages.Cancel();
                    window.Page = blank;
                }
                await Task.Delay(100);
                try
                {
                    if (await Fixtures.IsolateFromTheNextFixture(context, n => Emit($"# teardown after {fixture.Name}: {n}")) is { } background)
                        failure ??= background;
                }
                catch (Exception ex)
                {
                    failure ??= "teardown: isolating the next fixture failed: " + ex.Message;
                }
#if WINDOWS
                // A fixture that minimized the window, opened another or showed a dialog can leave the test window
                // inactive, and WinUI then gives programmatic focus to nothing: the next fixture starts in front, logged.
                if (WinNative.GetForegroundWindow() != hwnd)
                {
                    WinNative.SetForegroundWindow(hwnd);
                    Emit($"# teardown after {fixture.Name}: the test window brought back to the foreground ({(WinNative.GetForegroundWindow() == hwnd ? "now in front" : "still behind")})");
                }
#endif
                // An iPad left rotated (or with a rotation still on its way) would lay out the next
                // fixture in the wrong orientation.
                try
                {
                    if (await Fixtures.RestorePortrait(context) is { } restored) Emit($"# teardown after {fixture.Name}: {restored}");
                }
                catch (Exception ex)
                {
                    failure ??= "teardown: restoring portrait failed: " + ex.Message;
                }
            }
            finished.Add((i + 1, fixture.Name, new WeakReference(context)));
            if (Environment.GetEnvironmentVariable("REACTOR_DIAG_GC_PROBE") == "every") Emit($"# gc probe after fixture {i + 1} {fixture.Name}: {GcProbe()}");
            if ((i + 1) % 25 == 0 || i == fixtures.Count - 1)
            {
                Emit(Census(finished, i + 1, fixtures.Count));
                // DIAG (round 4, item 0; not for merge): what a forced gen1 and gen2 cost here, with the handles alive now.
                if (Environment.GetEnvironmentVariable("REACTOR_DIAG_GC_PROBE") == "1") Emit($"# gc probe after fixture {i + 1}: {GcProbe()}");
            }
            // Checked after teardown: unmounting runs effect cleanups, which can fail too.
            if (failure is null && context.UnhandledErrors.Count > 0) failure = "unhandled render error: " + context.UnhandledErrors[0];

            if (failure is null && skipped is not null)
            {
                skips++;
                Emit($"ok {i + 1} - {fixture.Name} # SKIP {skipped}");
            }
            else if (failure is null)
            {
                Emit($"ok {i + 1} - {fixture.Name} # {clock.ElapsedMilliseconds} ms");
            }
            else
            {
                failures++;
                Emit($"not ok {i + 1} - {fixture.Name}");
                foreach (var line in failure.Split('\n')) Emit("#   " + line.TrimEnd());
            }
            if (stallWitness is not null) Emit($"# stall witness, {fixture.Name}: {stallWitness}");
        }

        static string GcProbe()
        {
            static double Time(int gen)
            {
                var before = GC.GetTotalPauseDuration();
                GC.Collect(gen, GCCollectionMode.Forced, blocking: true, compacting: false);
                return (GC.GetTotalPauseDuration() - before).TotalMilliseconds;
            }
            var g1 = Time(1);
            var g2a = Time(2);
            var g2b = Time(2);
            return string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"gen1 {g1:0} ms, gen2 {g2a:0} then {g2b:0} ms; GC handles {GcEvents.HeapStats.Handles}, heap {GC.GetTotalMemory(false) / 1048576.0:0} MB; {DiagShells.Alive()}; last gen2 {GcEvents.LastSteps}");
        }

        string Census(List<(int Index, string Name, WeakReference Context)> finished, int at, int total)
        {
            // Only contexts 20 fixtures back or more: a recent one can still be waiting on a dispatched callback.
            var old = finished.Where(f => f.Index <= at - 20).ToList();
            var alive = old.Where(f => f.Context.IsAlive).ToList();
            var (handles, pinned, promoted) = GcEvents.HeapStats;
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            var contexts = $"# leak census after fixture {at}: fixture contexts still alive {alive.Count} of {old.Count} (20 or more fixtures back)"
                + (alive.Count > 0 ? ": " + string.Join(", ", (at == total ? alive : alive.Skip(Math.Max(0, alive.Count - 6))).Select(f => $"{f.Index} {f.Name}")) : "");
            var heap = string.Create(culture, $"last GC: GC handles {handles}, pinned objects {pinned}, promoted {promoted / 1048576.0:0.0} MB; gen2 collections {GC.CollectionCount(2)}, heap {GC.GetTotalMemory(false) / 1048576.0:0} MB");
            return $"{contexts}; {heap}";
        }

        if (fixtures.Count == 0)
        {
            // A filter that matches nothing must not read as a pass.
            failures++;
            Emit($"not ok 1 - no fixture matches the filter '{filter}'");
        }

        // The accessibility runtime's automation switch is a persisted preference (the simulators keep it): put it back.
        A11yPlatform.RestoreAccessibilityRuntime();
#if WINDOWS
        // The user's settings a fixture changed, put back as the run found them (PR #29 L12).
        if (WinNative.RestoreClientAreaAnimation() is { } motion) Emit($"# teardown: animation effects restored to {motion}");
        WinNative.RestoreAppsUseLightTheme();
#endif
        Emit($"# the run's GC events: {GcEvents.Describe(0)}");
        Emit($"# the run's GC events by kind: {GcEvents.Histogram()}");
        Emit($"# the run's GC phases: {GcEvents.Phases()}");
        GC.KeepAlive(ballast);
        Emit(FormattableString.Invariant($"# the run's GC: pause {GC.GetTotalPauseDuration().TotalMilliseconds:0} ms, collections {GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)}, heap {GC.GetTotalMemory(false) / 1048576.0:0} MB, committed {GC.GetGCMemoryInfo().TotalCommittedBytes / 1048576.0:0} MB, server {System.Runtime.GCSettings.IsServerGC}, latency {System.Runtime.GCSettings.LatencyMode}"));
        Emit($"# passed {fixtures.Count - (from - 1) - failures - skips}, skipped {skips}, failed {failures}");
        Emit($"{DoneMarker} exit={(failures == 0 ? 0 : 1)}");
        try
        {
            File.WriteAllLines(Path.Combine(FileSystem.AppDataDirectory, "device-tests.tap"), report);
        }
        catch (IOException)
        {
        }

        if (Environment.GetEnvironmentVariable("REACTOR_DEVICE_TESTS_STAY") != "1")
        {
            await Task.Delay(200);
            Environment.Exit(failures == 0 ? 0 : 1);
        }
    }
}
