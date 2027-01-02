using System.Diagnostics;

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// The runner's stall witness: while a fixture runs, a background thread posts a no-op to the main thread and measures
/// how long each one waits (the UI thread's latency), a second thread measures how late its own 10 ms sleeps wake (the
/// whole process or the machine stalling), and both note the garbage collector's pause time and collections around
/// each sample. A fixture's line names its longest main-thread wait and what the process was doing meanwhile, so a
/// failure can be read against a stall, and a stall against its cause.
/// </summary>
internal sealed class StallMonitor : IDisposable
{
    private readonly Thread _ui;
    private readonly Thread _ticker;
    private volatile bool _stop;
    // One per monitor: Dispose cancels it, which ends both probes' waits (PR #43 verification round 1: no kernel handle per probe).
    private readonly CancellationTokenSource _stopping = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Lock _gate = new();
    private Stall _worstUi;
    private Stall _worstTick;
    private readonly long _pauseAtStart = (long)GC.GetTotalPauseDuration().TotalMilliseconds;
    private readonly int[] _countsAtStart = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
    private readonly long _heapAtStart = GC.GetTotalMemory(false);
    private int _uiStalls;

    /// <summary>A wait of at least this long counts as a stall.</summary>
    internal const int StallMs = 200;

    /// <summary>One wait: when it began (ms into the fixture), how long, and the GC's pause time and collections within it.</summary>
    internal readonly record struct Stall(double AtMs, double Ms, double GcPauseMs, int Gen0, int Gen1, int Gen2);

    public StallMonitor()
    {
        _ui = new Thread(ProbeUi) { IsBackground = true, Name = "stall monitor (UI)", Priority = ThreadPriority.AboveNormal };
        _ticker = new Thread(ProbeTicks) { IsBackground = true, Name = "stall monitor (ticks)", Priority = ThreadPriority.AboveNormal };
        _ui.Start();
        _ticker.Start();
    }

    private static (double Pause, int G0, int G1, int G2) Gc() =>
        (GC.GetTotalPauseDuration().TotalMilliseconds, GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));

    private Stall Measure(double at, double ms, (double Pause, int G0, int G1, int G2) before)
    {
        var after = Gc();
        return new Stall(at, ms, after.Pause - before.Pause, after.G0 - before.G0, after.G1 - before.G1, after.G2 - before.G2);
    }

    private void ProbeUi()
    {
        try
        {
            while (!_stop)
            {
                // A slim event waits by spinning and a monitor: no kernel handle unless something asks for its WaitHandle.
                var done = new ManualResetEventSlim();
                var before = Gc();
                var at = _clock.Elapsed.TotalMilliseconds;
                Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(done.Set);
                // Bounded: a main thread that never answers is the supervisor's hang, not this witness's. The stop ends the
                // wait: the runner disposes this monitor on the main thread, which can't answer the probe meanwhile (PR #43
                // review, M9).
                bool answered;
                try
                {
                    answered = done.Wait(30_000, _stopping.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                // Answered: nothing sets it again. An unanswered one is left to the collector (the main thread may still set it),
                // and its wait is recorded as measured: a longer block then reads at least 30 s, never only what follows it
                // (PR #43 verification round 2).
                if (answered) done.Dispose();
                var ms = _clock.Elapsed.TotalMilliseconds - at;
                var stall = Measure(at, ms, before);
                lock (_gate)
                {
                    if (ms >= StallMs) _uiStalls++;
                    if (ms > _worstUi.Ms) _worstUi = stall;
                }
                Thread.Sleep(16);
            }
        }
        finally
        {
            Release();
        }
    }

    private void ProbeTicks()
    {
        try
        {
            while (!_stop)
            {
                var before = Gc();
                var at = _clock.Elapsed.TotalMilliseconds;
                Thread.Sleep(10);
                var late = _clock.Elapsed.TotalMilliseconds - at - 10;
                var stall = Measure(at, late, before);
                lock (_gate)
                {
                    if (late > _worstTick.Ms) _worstTick = stall;
                }
            }
        }
        finally
        {
            Release();
        }
    }

    // The token source is disposed by the last of the two probes and Dispose, whichever ends last: never waited for.
    private int _users = 3;

    private void Release()
    {
        if (Interlocked.Decrement(ref _users) == 0) _stopping.Dispose();
    }

    /// <summary>The GCs since this fixture started, as the runtime's events report them (see <see cref="GcEvents"/>).</summary>
    private readonly int _gcEventsAtStart = GcEvents.Count;
    private readonly DateTime _startedAt = DateTime.UtcNow;

    /// <summary>The fixture's line, or null when its main thread never waited <see cref="StallMs"/> or longer.</summary>
    public string? Summary(bool always = false)
    {
        Stall ui, tick;
        int stalls;
        lock (_gate)
        {
            (ui, tick, stalls) = (_worstUi, _worstTick, _uiStalls);
        }
        if (!always && ui.Ms < StallMs && tick.Ms < StallMs) return null;
        var pause = GC.GetTotalPauseDuration().TotalMilliseconds - _pauseAtStart;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var main = string.Create(culture, $"main thread's longest wait {ui.Ms:0} ms at {ui.AtMs / 1000:0.0} s (GC pause {ui.GcPauseMs:0} ms, collections {ui.Gen0}/{ui.Gen1}/{ui.Gen2}), waits of {StallMs} ms or more {stalls}");
        var background = string.Create(culture, $"a background thread's latest wake {tick.Ms:0} ms late at {tick.AtMs / 1000:0.0} s (GC pause {tick.GcPauseMs:0} ms)");
        var gc = string.Create(culture, $"the fixture's GC pause {pause:0} ms, collections {GC.CollectionCount(0) - _countsAtStart[0]}/{GC.CollectionCount(1) - _countsAtStart[1]}/{GC.CollectionCount(2) - _countsAtStart[2]}, heap {_heapAtStart / 1048576.0:0} → {GC.GetTotalMemory(false) / 1048576.0:0} MB");
        return $"{main}; {background}; {gc}; {GcEvents.Describe(_gcEventsAtStart, _startedAt)}";
    }

    /// <summary>Stops both probes without waiting for them: each ends at its next check (background threads, never joined).</summary>
    public void Dispose()
    {
        if (_stop) return;
        _stop = true;
        _stopping.Cancel();
        Release();
    }
}

/// <summary>
/// The runtime's own GC events, in process: each collection's generation, reason and type (GCStart), and its pause, from
/// the suspension's start to the restart's end, split into the suspension (the threads reaching a safe point) and the
/// rest. The reason tells a collection the allocator needed (AllocSmall) from one something asked for (Induced: a
/// GC.Collect, or a host such as XAML's reference tracker requesting one).
/// </summary>
internal sealed class GcEvents : System.Diagnostics.Tracing.EventListener
{
    private static readonly Lock s_gate = new();
    private static readonly List<Gc> s_gcs = [];
    private static GcEvents? s_listener;
    private DateTime _suspendStart, _suspendEnd, _gcStart, _gcEnd, _restartBegin;
    // DIAG (round 4): the collection's phases, from the GCMarkWithType events' own times (each one ends a mark step).
    private readonly List<(string Step, DateTime At)> _marks = [];
    private static readonly List<(int Generation, double PauseMs, (string Step, double Ms)[] Steps)> s_phases = [];
    private static readonly string[] MarkTypes = ["Stack", "FinalizeQueue", "Handles", "Older", "SizedRef", "Overflow", "DependentHandles", "NewFQ", "Steal", "BGCRoots"];
    private int _gen = -1, _reason = -1, _type = -1;

    internal readonly record struct Gc(int Generation, string Reason, int Type, double SuspendMs, double PauseMs, DateTime At);

    public static void Start() => s_listener ??= new GcEvents();

    /// <summary>The last GC's heap statistics: GC handles (a COM wrapper, a XAML peer, a pinned buffer each hold one), pinned objects.</summary>
    public static (long Handles, long Pinned, long Promoted) HeapStats { get; private set; }

    public static int Count
    {
        get
        {
            lock (s_gate) return s_gcs.Count;
        }
    }

    private static readonly string[] Reasons =
        ["AllocSmall", "Induced", "LowMemory", "Empty", "AllocLarge", "OutOfSpaceSOH", "OutOfSpaceLOH", "InducedNotForced",
            "Internal", "InducedLowMemory", "InducedCompacting", "LowMemoryHost", "PMFullGC", "LowMemoryHostBlocking"];

    protected override void OnEventSourceCreated(System.Diagnostics.Tracing.EventSource source)
    {
        if (source.Name == "Microsoft-Windows-DotNETRuntime")
            EnableEvents(source, System.Diagnostics.Tracing.EventLevel.Informational, (System.Diagnostics.Tracing.EventKeywords)0x1);
    }

    protected override void OnEventWritten(System.Diagnostics.Tracing.EventWrittenEventArgs e)
    {
        // The event's own time: events reach a listener later, on another thread.
        var now = e.TimeStamp;
        long FieldLong(string name) => e.PayloadNames?.IndexOf(name) is >= 0 and var j ? Convert.ToInt64(e.Payload![j], System.Globalization.CultureInfo.InvariantCulture) : -1;
        int Field(string name) => e.PayloadNames?.IndexOf(name) is >= 0 and var i ? Convert.ToInt32(e.Payload![i], System.Globalization.CultureInfo.InvariantCulture) : -1;
        var name = e.EventName ?? "";
        // Without the version suffix: the names differ between runtimes ("GCStart_V2" or "GCStart").
        if (name.IndexOf("_V", StringComparison.Ordinal) is > 0 and var v) name = name[..v];
        switch (name)
        {
            case "GCSuspendEEBegin":
                _suspendStart = now;
                _gen = _reason = _type = -1;
                break;
            case "GCSuspendEEEnd":
                _suspendEnd = now;
                break;
            case "GCMarkWithType":
                var type = Field("Type");
                _marks.Add((type >= 0 && type < MarkTypes.Length ? MarkTypes[type] : $"mark{type}", now));
                break;
            case "GCEnd":
                _gcEnd = now;
                break;
            case "GCRestartEEBegin":
                _restartBegin = now;
                break;
            case "GCHeapStats":
                HeapStats = (FieldLong("GCHandleCount"), FieldLong("PinnedObjectCount"), FieldLong("TotalPromotedSize0") + FieldLong("TotalPromotedSize1") + FieldLong("TotalPromotedSize2"));
                break;
            case "GCStart":
                _gcStart = now;
                _marks.Clear();
                _gen = Field("Depth");
                _reason = Field("Reason");
                _type = Field("Type");
                break;
            case "GCRestartEEEnd":
                if (_suspendStart == default || _gen < 0) break;
                var gc = new Gc(_gen, _reason >= 0 && _reason < Reasons.Length ? Reasons[_reason] : _reason.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    _type, (_suspendEnd - _suspendStart).TotalMilliseconds, (now - _suspendStart).TotalMilliseconds, _suspendStart);
                lock (s_gate) s_gcs.Add(gc);
                if (_gcStart != default)
                {
                    var steps = new List<(string, double)>();
                    var last = _gcStart;
                    var first = true;
                    foreach (var (step, at) in _marks)
                    {
                        steps.Add((first ? $"start→{step}" : step, (at - last).TotalMilliseconds));
                        first = false;
                        last = at;
                    }
                    if (_gcEnd > last) steps.Add(("after the marks→GCEnd", (_gcEnd - last).TotalMilliseconds));
                    steps.Add(("suspension", (_suspendEnd - _suspendStart).TotalMilliseconds));
                    if (_suspendEnd != default) steps.Add(("suspended→GCStart", (_gcStart - _suspendEnd).TotalMilliseconds));
                    if (_gcEnd != default && _restartBegin > _gcEnd) steps.Add(("GCEnd→RestartEEBegin", (_restartBegin - _gcEnd).TotalMilliseconds));
                    if (_gcEnd != default && now > _gcEnd) steps.Add(("GCEnd→restart", (now - _gcEnd).TotalMilliseconds));
                    lock (s_gate) s_phases.Add((gc.Generation, gc.PauseMs, [.. steps]));
                    if (gc.Generation == 2) LastSteps = string.Join(", ", steps.Where(x => x.Item2 >= 1).Select(x => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{x.Item1} {x.Item2:0}")));
                }
                _gcStart = _gcEnd = _restartBegin = default;
                _suspendStart = default;
                break;
        }
    }

    /// <summary>DIAG (round 4): where the long gen2s' time went: each step's median and largest, over gen2s of 100 ms or more.</summary>
    public static string LastSteps { get; private set; } = "";

    public static string Phases()
    {
        List<(int Generation, double PauseMs, (string Step, double Ms)[] Steps)> phases;
        lock (s_gate) phases = [.. s_phases];
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        string Of(IEnumerable<(int Generation, double PauseMs, (string Step, double Ms)[] Steps)> set, string label)
        {
            var list = set.ToList();
            if (list.Count == 0) return $"{label}: none";
            var steps = list.SelectMany(p => p.Steps).GroupBy(s => s.Step).Select(g =>
            {
                var v = g.Select(x => x.Ms).OrderBy(x => x).ToList();
                return (Step: g.Key, Median: v[v.Count / 2], Max: v[^1], Sum: v.Sum());
            }).OrderByDescending(x => x.Sum);
            return string.Create(culture, $"{label} ({list.Count}, median pause {list.Select(p => p.PauseMs).OrderBy(x => x).ElementAt(list.Count / 2):0} ms): ")
                + string.Join(", ", steps.Select(x => string.Create(culture, $"{x.Step} median {x.Median:0.0} max {x.Max:0.0}")));
        }
        return Of(phases.Where(p => p.Generation == 2 && p.PauseMs >= 100), "gen2 of 100 ms or more") + " | "
            + Of(phases.Where(p => p.Generation == 2 && p.PauseMs < 100), "gen2 under 100 ms") + " | "
            + Of(phases.Where(p => p.Generation < 2), "gen0/1");
    }

    /// <summary>DIAG (round 4): every GC by generation, reason and type (0 blocking, 1 background, 2 foreground): count, median and largest pause.</summary>
    public static string Histogram()
    {
        List<Gc> gcs;
        lock (s_gate) gcs = [.. s_gcs];
        return string.Join("; ", gcs.GroupBy(g => (g.Generation, g.Reason, g.Type)).OrderByDescending(g => g.Count()).Select(g =>
        {
            var p = g.Select(x => x.PauseMs).OrderBy(x => x).ToList();
            return string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"gen{g.Key.Generation} {g.Key.Reason} type {g.Key.Type}: {p.Count}, median {p[p.Count / 2]:0} ms, max {p[^1]:0} ms, total {p.Sum():0} ms");
        }));
    }

    /// <summary>The GCs from index <paramref name="from"/> on: by generation and reason, with the longest pauses.</summary>
    public static string Describe(int from, DateTime? since = null)
    {
        List<Gc> gcs;
        lock (s_gate) gcs = s_gcs.Skip(from).ToList();
        if (gcs.Count == 0) return "runtime GC events: none";
        var groups = string.Join(", ", gcs.GroupBy(g => (g.Generation, g.Reason)).OrderByDescending(g => g.Count())
            .Select(g => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{g.Count()}× gen{g.Key.Generation} {g.Key.Reason}")));
        var longest = string.Join(", ", gcs.OrderByDescending(g => g.PauseMs).Take(3)
            .Select(g => string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"gen{g.Generation} {g.Reason} {g.PauseMs:0} ms (suspension {g.SuspendMs:0}){(since is { } t ? $" at {(g.At.ToUniversalTime() - t).TotalSeconds:0.0} s" : "")}")));
        var total = gcs.Sum(g => g.PauseMs);
        var gen2 = gcs.Where(g => g.Generation == 2).Sum(g => g.PauseMs);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"runtime GC events: {groups}; paused {total:0} ms ({gen2:0} in gen2); longest {longest}");
    }
}
