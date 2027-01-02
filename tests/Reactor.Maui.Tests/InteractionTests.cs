using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>The platform side of interaction, recorded (spec 906 §3.6): native values come from the test.</summary>
internal sealed class RecordingInteractionPort : InteractionPort
{
    public double? NativeScale;
    public bool Pairs;
    public bool Tracks;
    public bool Ratio;
    public PanSample? NativePanSample;
    public Point TrackedVelocity;
    public TimeSpan Clock;
    public List<(TimeSpan Delay, Action Work)> Delays { get; } = [];
    public List<View> PointerRemovals { get; } = [];
    public List<View> CancelRequests { get; } = [];
    public Dictionary<View, bool> Focusable { get; } = new(ReferenceEqualityComparer.Instance);

    public override TimeSpan Now => Clock;
    public override void Delay(TimeSpan delay, Action work) => Delays.Add((delay, work));
    public override double? NativePinchScale(View view) => NativeScale;
    public override bool PairsPanWithPointer => Pairs;
    public override bool TracksPanPointer => Tracks;
    public override bool PinchScaleIsRatio => Ratio;
    public override PanSample? NativePan(View view) => NativePanSample;
    public bool ForeignPointer;
    /// <summary>A real tracker, fed the test's <see cref="Pointer"/> id and clock, as Windows' port feeds its own.</summary>
    public PointerVelocity? Tracker;
    public uint Pointer;
    /// <summary>The press watches the tracker asked for, by pointer id: invoking one is that pointer's release or cancellation.</summary>
    public Dictionary<uint, Action> PressWatches { get; } = [];
    public override Point? TrackPointer(View view, PointerEventArgs e, bool down, bool released = false)
    {
        if (Tracker is not { } tracker) return ForeignPointer ? null : TrackedVelocity;
        return tracker.Track(Pointer, Clock.TotalMilliseconds, e.GetPosition(null) ?? default, down, released, (id, ended) =>
        {
            PressWatches[id] = ended;
            return new Ends(() => PressWatches.Remove(id));
        });
    }
    public override void PanEnded(View view) => Tracker?.EndOwnership();
    public override void PointerRecognizerRemoved(View view) => PointerRemovals.Add(view);
    public bool? Buttons;
    public override bool? ButtonsDown(PointerEventArgs e) => Buttons;
    public bool GatesDisabled;
    public override bool GatesDisabledInput => GatesDisabled;
    public Action<Point, Point>? Followed;
    public int Follows;

    public override IDisposable? FollowPanPointer(View view, Action<Point, Point> moved)
    {
        if (!Tracks) return null;
        Follows++;
        Followed = moved;
        return new Ends(() => { Follows--; Followed = null; });
    }

    private sealed class Ends(Action end) : IDisposable
    {
        private Action? _end = end;

        public void Dispose()
        {
            var end = _end;
            _end = null;
            end?.Invoke();
        }
    }

    public override bool RequestDragCancel(View view)
    {
        CancelRequests.Add(view);
        return true;
    }

    public Action? DragEnded;
    public int DragEndObserversDisposed;

    /// <summary>
    /// Apple's shape (spec 906 §3.8.10): the window observer's ends by native identity, through the shared
    /// <see cref="NativeDragEnds"/>, for visits (by <see cref="VisitDropKey"/> and <see cref="VisitDragKey"/>); a
    /// source's session has no platform end (the drop side ends before the drag side's delegate is done with it).
    /// </summary>
    public bool NativeEnds;

    /// <summary>
    /// The views whose window the end-of-drag observer was ensured on (S6), when <see cref="RecordEnsures"/> (off by
    /// default: the allocation bounds measure the renderer, not this port).
    /// </summary>
    public HashSet<View> Ensured { get; } = new(ReferenceEqualityComparer.Instance);
    public bool RecordEnsures;

    public override void EnsureDragObserver(View view)
    {
        if (RecordEnsures) Ensured.Add(view);
    }
    public override void PrepareDragAndDrop(View view) => EnsureDragObserver(view);
    public object? VisitDropKey;
    public object? VisitDragKey;

    public override IDisposable? ObserveDragEnd(View source, object? nativeKey, Action ended)
    {
        if (NativeEnds) return null;
        DragEnded = ended;
        return new Disposer(() => DragEndObserversDisposed++);
    }

    private sealed class Disposer(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }

    public override bool? ReadFocusable(View view) => Focusable.TryGetValue(view, out var value) ? value : null;
    public override void WriteFocusable(View view, bool focusable) => Focusable[view] = focusable;

    /// <summary>When set, a tap on a view with no native waits for <see cref="Births"/> (Android's behaviour).</summary>
    public bool WaitsForNativeBirth;
    public Dictionary<View, Action<bool>> Births { get; } = new(ReferenceEqualityComparer.Instance);

    public override IDisposable? WatchNativeBirth(View view, Action<bool> born)
    {
        if (!WaitsForNativeBirth) return null;
        Births[view] = born;
        return new Disposer(() => Births.Remove(view));
    }

    /// <summary>The native identity the next drag start and completion carry (Apple's drag session).</summary>
    public object? StartKey;
    public object? EndKey;
    public override object? DragStartKey(DragStartingEventArgs e) => StartKey;
    public override object? DragEndKey(DropCompletedEventArgs e) => EndKey;

    /// <summary>Apple's refusal of a second lift (no drag items, MAUI's start not cancelled), counted.</summary>
    public int Refused;
    public override void RefuseDrag(DragStartingEventArgs e) => Refused++;

    public int Restricted;
    public override void RestrictDragToProcess(DragStartingEventArgs e) => Restricted++;

    /// <summary>Android's rule: a drag with no local state is from another app (tests mark one with this package).</summary>
    public DataPackage? ForeignPackage;
    public override bool IsForeignDrag(DragEventArgs e) => e.Data is null || ReferenceEquals(e.Data, ForeignPackage);

    /// <summary>DL1: each drag source's touch watch (Apple's), by view; disposed ones are removed.</summary>
    public Dictionary<View, Action<TouchPhase>> TouchWatches { get; } = new(ReferenceEqualityComparer.Instance);
    public bool WatchesTouches;
    public override bool WatchesSourceTouches => WatchesTouches;

    public override IDisposable? WatchSourceTouches(View source, Action<TouchPhase> phase)
    {
        if (!WatchesTouches) return null;
        TouchWatches[source] = phase;
        return new Disposer(() => TouchWatches.Remove(source));
    }

    /// <summary>CX1: each context-menu instance installed (view, host), and how many were retired (disposed).</summary>
    public List<(IView View, ContextMenuHost Host)> Menus { get; } = [];
    public List<ContextMenuHost> MenusRetired { get; } = [];
    public List<(View View, ContextMenuHost Host)> MenusShown { get; } = [];

    public override IDisposable? InstallContextMenu(IView view, ContextMenuHost host)
    {
        Menus.Add((view, host));
        return new Disposer(() => MenusRetired.Add(host));
    }

    public override void ShowContextMenu(View view, ContextMenuHost host) => MenusShown.Add((view, host));

    // ── The keyboard order (KA, KO): fake natives with an id and a forward link (Android's shape) ──

    internal sealed class FakeEndpoint(string name)
    {
        public string Name { get; } = name;
        public int Id = TabOrder.NoId;
        public int Next = TabOrder.NoId;
        public bool CanFocus = true;
        public override string ToString() => Name;
    }

    /// <summary>Endpoints by view, created for entries (and any view a test marks); Links: Android's shape.</summary>
    public Dictionary<IView, FakeEndpoint> Endpoints { get; } = new(ReferenceEqualityComparer.Instance);
    public bool Links;
    public bool Hosted = true;
    private int _ids = 100;
    public List<string> Focused { get; } = [];
    public List<Action> FocusMoves { get; } = [];
    public bool PageCurrent = true;

    public override object? FocusEndpoint(IView view)
    {
        if (Endpoints.TryGetValue(view, out var endpoint)) return NotEndpoints.Contains(endpoint.Name) ? null : endpoint;
        if (view is not (Microsoft.Maui.Controls.Entry or IEntry or Microsoft.Maui.Controls.Button)) return null;
        var name = view is Microsoft.Maui.Controls.Entry entry ? entry.Text : view is Microsoft.Maui.Controls.Button button ? button.Text : (view as IText)?.Text ?? "?";
        // A view whose handler hasn't come yet (Android creates them after the commit) has no endpoint.
        if (Unmaterialized.Contains(name)) return null;
        return Endpoints[view] = new FakeEndpoint(name);
    }

    /// <summary>Entries (by text) that currently aren't endpoints, though their native exists (Android: not focusable).</summary>
    public HashSet<string> NotEndpoints { get; } = [];

    /// <summary>Entries (by text) without an endpoint yet.</summary>
    public HashSet<string> Unmaterialized { get; } = [];

    /// <summary>KO3's endpoint watches, by view: invoking one is the view's handler changing.</summary>
    public Dictionary<IView, Action> EndpointWatches { get; } = new(ReferenceEqualityComparer.Instance);

    public override IDisposable WatchEndpoint(IView view, Action changed)
    {
        // The page's own handler: MAUI's real event (V2), through the shared subscription.
        if (view is Page) return base.WatchEndpoint(view, changed);
        EndpointWatches[view] = changed;
        return new Unwatch(() => EndpointWatches.Remove(view));
    }

    private sealed class Unwatch(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }

    public override bool WritesForwardLinks => Links;
    public override int EnsureFocusId(object endpoint)
    {
        var e = (FakeEndpoint)endpoint;
        if (e.Id == TabOrder.NoId) e.Id = ++_ids;
        return e.Id;
    }
    public override int ReadFocusId(object endpoint) => ((FakeEndpoint)endpoint).Id;
    public override void WriteFocusId(object endpoint, int id) => ((FakeEndpoint)endpoint).Id = id;
    public override int NewFocusId() => ++_ids;
    public override int ReadNextFocus(object endpoint) => ((FakeEndpoint)endpoint).Next;
    public override void WriteNextFocus(object endpoint, int id) => ((FakeEndpoint)endpoint).Next = id;
    public override bool RequestFocus(object endpoint)
    {
        Focused.Add(((FakeEndpoint)endpoint).Name);
        return true;
    }
    public override bool TabOrderHosted(Page page, out string reason)
    {
        reason = Hosted ? "" : "the test's host is off";
        return Hosted;
    }
    public bool AskReliable = true;
    public override bool HostVerdictReliableInAsk => AskReliable;
    public override bool Candidate(TabOrder.PageOrder order, TabOrder.Entry entry) => ((FakeEndpoint)entry.Endpoint).CanFocus;
    public override bool IsCurrentPage(Page page) => PageCurrent;

    public Action<object>? OnBecome;
    public override void BecomeFirstResponder(object endpoint)
    {
        Focused.Add(((FakeEndpoint)endpoint).Name);
        OnBecome?.Invoke(endpoint);
    }
    public override void PostFocusMove(Page page, Action move) => FocusMoves.Add(move);

    /// <summary>DL5: what the native session's location reads, per native key (missing: unread).</summary>
    public Dictionary<object, bool> LocationIsZero { get; } = [];
    public override bool? DragLocationIsZero(View source, object? nativeKey) =>
        nativeKey is not null && LocationIsZero.TryGetValue(nativeKey, out var zero) ? zero : null;

    public List<(View Target, Action Ended, bool Disposed)> VisitEnds { get; } = [];

    public override IDisposable? ObserveVisitEnd(View target, DragEventArgs e, Action ended)
    {
        if (NativeEnds) return NativeDragEnds.Register(VisitDropKey, VisitDragKey, ended);
        var index = VisitEnds.Count;
        VisitEnds.Add((target, ended, false));
        return new Disposer(() => VisitEnds[index] = VisitEnds[index] with { Disposed = true });
    }
}

/// <summary>A drag event at a position.</summary>
internal sealed class DragAt(DataPackage package, Point position) : DragEventArgs(package)
{
    public override Point? GetPosition(Microsoft.Maui.Controls.Element? relativeTo) => position;
}

/// <summary>Spec 906 §3.6, headless: pointer, pinch, pan, drag and drop, owners and the lease.</summary>
public sealed class InteractionTests : IDisposable
{
    private readonly RecordingInteractionPort _port = new();

    public InteractionTests()
    {
        InteractionPort.Override = _port;
        DragSessions.ResetForTests();
        Interaction.t_flushedPans = 0;
    }

    public void Dispose()
    {
        InteractionPort.Override = null;
        DragSessions.ResetForTests();
    }

    private static TestHost Controls() => new(MauiHandlers.CreateRegistry());
    private static TestHost Direct() => new(DirectHandlers.CreateRegistry());
    private static TestHost Host(string registry) => registry == "direct" ? Direct() : Controls();

    private static MauiLabel First(TestHost host) => (MauiLabel)((IList<IView>)host.RootView!)[0];
    internal static T One<T>(View view) => Assert.Single(view.GestureRecognizers.OfType<T>());

    private static string P(Point p) => $"{p.X:0.##},{p.Y:0.##}";

    // ── R1: the OnPan compile corpus (§3.6 step 1) ─────────────────────────

    private static void Consume(object value) => GC.KeepAlive(value);
    private static void Legacy(PanUpdatedEventArgs e) => GC.KeepAlive(e);
    private static void WinUI(PanGesture g) => GC.KeepAlive(g);

    [Fact]
    public void TheOnPanCorpus_BindsEveryCallThatCompiledBefore_ToMauisShape_AndPanGestureCalls_ToWinUIs()
    {
        static string Bound(LabelElement element) =>
            (element.Modifiers?.OnPan, element.Modifiers?.Pan) switch
            {
                ({ }, null) => "maui",
                (null, { }) => "winui",
                (null, null) => "none",
                _ => "both",
            };
        var a = Label("a");
        var cases = new (string Name, LabelElement Element, string Expected)[]
        {
            ("discard", a.OnPan(_ => { }), "maui"),
            ("empty", a.OnPan(e => { }), "maui"),
            ("object-consuming", a.OnPan(e => Consume(e)), "maui"),
            ("Console.WriteLine", a.OnPan(e => Console.Out.Write(e)), "maui"),
            ("typed maui", a.OnPan((PanUpdatedEventArgs e) => { }), "maui"),
            ("typed winui", a.OnPan((PanGesture g) => { }), "winui"),
            ("method group maui", a.OnPan(Legacy), "maui"),
            ("method group winui", a.OnPan(WinUI), "winui"),
            ("named onPan", a.OnPan(onPan: e => { }), "maui"),
            ("named onChanged", a.OnPan(onChanged: g => { }), "winui"),
            ("member maui", a.OnPan(e => _ = e.TotalX), "maui"),
            ("member winui", a.OnPan(g => _ = g.Translation), "winui"),
            ("winui extra argument", a.OnPan(g => { }, minimumDistance: 4), "winui"),
            ("winui second callback", a.OnPan(g => { }, g => { }), "winui"),
        };
        foreach (var (name, element, expected) in cases) Assert.True(Bound(element) == expected, $"{name}: {Bound(element)}");

        // null clears MAUI's shape: it binds there, not to a WinUI config holding a null callback.
        var cleared = a.OnPan(e => { }).OnPan(null!);
        Assert.Equal("none", Bound(cleared));
    }

    // ── Pointer (PT1, PT2, PT5) ────────────────────────────────────────────

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void PointerModifiers_ShareOneRecognizer_AddedOnce_CallbacksSwappedWithoutAWrite_RemovedWithTheLast(string registry)
    {
        var seen = new List<string>();
        var host = Host(registry).Render(VStack(Label("a").OnPointerPressed((s, e) => seen.Add($"first {e.Button}"))));
        var label = First(host);
        var pointer = One<PointerGestureRecognizer>(label);
        Assert.Equal(ButtonsMask.Primary | ButtonsMask.Secondary, pointer.Buttons);

        host.Render(VStack(Label("a")
            .OnPointerPressed((s, e) => seen.Add($"pressed {e.Button} {ReferenceEquals(s, label)} {P(e.GetPosition((Microsoft.Maui.Controls.Element)s)!.Value)}"))
            .OnPointerMoved((_, _) => seen.Add("moved"))
            .OnPointerReleased((_, _) => seen.Add("released"))
            .OnPointerEntered((_, _) => seen.Add("entered"))
            .OnPointerExited((_, _) => seen.Add("exited"))));
        Assert.Same(label, First(host));
        Assert.Same(pointer, One<PointerGestureRecognizer>(label));

        pointer.SendPointerEntered(label, _ => new Point(1, 2));
        pointer.SendPointerPressed(label, _ => new Point(3, 4), button: ButtonsMask.Secondary);
        pointer.SendPointerMoved(label, _ => new Point(5, 6));
        pointer.SendPointerReleased(label, _ => new Point(5, 6));
        pointer.SendPointerExited(label, _ => new Point(9, 9));
        Assert.Equal(["entered", "pressed Secondary True 3,4", "moved", "released", "exited"], seen);

        host.Render(VStack(Label("a").OnPointerExited((_, _) => { })));
        Assert.Same(pointer, One<PointerGestureRecognizer>(label));
        Assert.Empty(_port.PointerRemovals);
        host.Render(VStack(Label("a").OnTap(() => { })));
        Assert.Empty(label.GestureRecognizers.OfType<PointerGestureRecognizer>());
        Assert.Equal([label], _port.PointerRemovals);
    }

    [Fact]
    public void OnTheDirectRegistry_APointerModifier_RendersAControlsView_AndClearingItRendersTheDirectOneAgain()
    {
        var host = Direct().Render(VStack(Label("a").OnPointerEntered((_, _) => { })));
        Assert.IsType<MauiLabel>(((IList<IView>)host.RootView!)[0]);
        host.Render(VStack(Label("a")));
        Assert.IsType<DirectLabel>(((IList<IView>)host.RootView!)[0]);
    }

    // ── Pinch (PI2, PI3, PI5, PI6) ─────────────────────────────────────────

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public void AndroidPinch_InvertsMauisValues_WithTheScaleCapturedAtStarted_AndWritingScaleMidPinchChangesNothing(double k)
    {
        var seen = new List<PinchGesture>();
        var host = Controls().Render(VStack(Label("a").Scale(k).OnPinch(seen.Add, onBegan: seen.Add, onEnded: seen.Add)));
        var label = First(host);
        var pinch = (IPinchGestureController)One<PinchGestureRecognizer>(label);
        double[] ratios = [1.10, 1.20, 0.90];
        pinch.SendPinchStarted(label, new Point(0.5, 0.5));
        Assert.Empty(seen);
        // The detector measures the fingers in the view's coordinates: with the view's scale S at an event and S' at the
        // previous one, MAUI's value is d = 1 + (r·S'/S − 1)·k, k the Scale at Started.
        var previous = label.Scale;
        var write = 3.0;
        foreach (var r in ratios)
        {
            var now = label.Scale;
            pinch.SendPinch(label, 1 + (r * previous / now - 1) * k, new Point(0.5, 0.25));
            previous = now;
            label.Scale = write++; // the app scales the view by the pinch: k stays what it was at Started
        }
        Assert.Equal([GesturePhase.Began, GesturePhase.Changed, GesturePhase.Changed, GesturePhase.Changed], seen.Select(g => g.Phase));
        var changed = seen.Where(g => g.Phase == GesturePhase.Changed).ToArray();
        for (var i = 0; i < ratios.Length; i++)
        {
            Assert.Equal(ratios[i], changed[i].ScaleDelta, 9);
            Assert.Equal(ratios.Take(i + 1).Aggregate(1.0, (x, y) => x * y), changed[i].Scale, 9);
        }
        Assert.Equal(seen[0] with { Phase = GesturePhase.Changed }, seen[1]);
        pinch.SendPinchEnded(label);
        Assert.Equal(new PinchGesture(1, 1, changed[^1].Center, GesturePhase.Ended, false), seen[^1]);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    public void WindowsPinch_TakesMauisValueAsTheRatio_AtAnyScale_AndWithAScaleWrittenMidPinch(double k)
    {
        _port.Ratio = true; // spec 908 WI3: MAUI passes WinUI's Delta.Scale
        var seen = new List<PinchGesture>();
        var host = Controls().Render(VStack(Label("a").Scale(k).OnPinch(seen.Add, onBegan: seen.Add, onEnded: seen.Add)));
        var label = First(host);
        var pinch = (IPinchGestureController)One<PinchGestureRecognizer>(label);
        double[] ratios = [1.10, 1.20, 0.90];
        pinch.SendPinchStarted(label, new Point(0.5, 0.5));
        // WinUI's Delta.Scale is the fingers' own ratio whatever the view's (compositor) Scale, written mid-pinch too: the
        // device's Pinch_Dynamic compounded into a crash when the written Scale was taken back out. k plays no part,
        // unlike Android's.
        var write = 3.0;
        foreach (var r in ratios)
        {
            pinch.SendPinch(label, r, new Point(0.5, 0.25));
            label.Scale = write++;
        }
        var changed = seen.Where(g => g.Phase == GesturePhase.Changed).ToArray();
        Assert.Equal(3, changed.Length);
        for (var i = 0; i < ratios.Length; i++)
        {
            Assert.Equal(ratios[i], changed[i].ScaleDelta, 9);
            Assert.Equal(ratios.Take(i + 1).Aggregate(1.0, (x, y) => x * y), changed[i].Scale, 9);
        }
        pinch.SendPinchEnded(label);
        Assert.Equal(new PinchGesture(1, 1, changed[^1].Center, GesturePhase.Ended, false), seen[^1]);
    }

    [Fact]
    public void ApplePinch_ReadsUIKitsCumulativeScale_AndItsRatios_NotMauisDifferences()
    {
        var seen = new List<PinchGesture>();
        var host = Controls().Render(VStack(Label("a").Scale(2).OnPinch(seen.Add)));
        var label = First(host);
        var pinch = (IPinchGestureController)One<PinchGestureRecognizer>(label);
        pinch.SendPinchStarted(label, Point.Zero);
        foreach (var native in new[] { 1.2, 1.5, 1.2 })
        {
            _port.NativeScale = native;
            pinch.SendPinch(label, 1.7, Point.Zero); // MAUI's own value is ignored on Apple
        }
        Assert.Equal([1.2, 1.5, 1.2], seen.Select(g => Math.Round(g.Scale, 9)));
        Assert.Equal([1.2, 1.25, 0.8], seen.Select(g => Math.Round(g.ScaleDelta, 9)));
    }

    [Fact]
    public void APinchThatNeverRan_RaisesNoEnd_AndAStartedWithAnOpenSession_CancelsItFirst_ThenStartsAtOne()
    {
        var seen = new List<string>();
        var host = Controls().Render(VStack(Label("a").OnPinch(g => seen.Add(FormattableString.Invariant($"changed {g.Scale:0.##}")),
            onEnded: g => seen.Add("ended"), onBegan: g => seen.Add("began"), onCancelled: g => seen.Add(FormattableString.Invariant($"cancelled {g.Scale:0.##}")))));
        var label = First(host);
        var pinch = (IPinchGestureController)One<PinchGestureRecognizer>(label);
        pinch.SendPinchStarted(label, Point.Zero);
        pinch.SendPinchEnded(label);
        pinch.SendPinchStarted(label, Point.Zero);
        pinch.SendPinchCanceled(label);
        Assert.Empty(seen);

        pinch.SendPinchStarted(label, Point.Zero);
        pinch.SendPinch(label, 1.5, Point.Zero);
        pinch.SendPinchStarted(label, Point.Zero); // a missing end
        pinch.SendPinch(label, 1.1, Point.Zero);
        Assert.Equal(["began", "changed 1.5", "cancelled 1.5", "began", "changed 1.1"], seen);
    }

    [Fact]
    public void APinch_IsRetired_WhenItsViewGetsANewHandler_AndTheNextPinchWorks()
    {
        var seen = new List<string>();
        var host = Controls().Render(VStack(Label("a").OnPinch(g => seen.Add(FormattableString.Invariant($"changed {g.Scale:0.##}")), onEnded: _ => seen.Add("ended"))));
        var label = First(host);
        var pinch = (IPinchGestureController)One<PinchGestureRecognizer>(label);
        pinch.SendPinchStarted(label, Point.Zero);
        pinch.SendPinch(label, 1.5, Point.Zero);
        label.Handler = new StubViewHandler(); // a new native or container: MAUI moves the recognizers
        pinch.SendPinch(label, 1.2, Point.Zero);
        pinch.SendPinchEnded(label);
        Assert.Equal(["changed 1.5"], seen);
        pinch.SendPinchStarted(label, Point.Zero);
        pinch.SendPinch(label, 1.2, Point.Zero);
        Assert.Equal(["changed 1.5", "changed 1.2"], seen);
    }

    // ── Pan (PN2–PN6) ──────────────────────────────────────────────────────

    [Fact]
    public void APan_IsGatedByMinimumDistance_AndItsFirstDelta_IsThePlatformsLatestIncrement()
    {
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onBegan: seen.Add, minimumDistance: 40)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 18, 0, 1);
        pan.SendPan(label, 36, 0, 1);
        Assert.Empty(seen);
        pan.SendPan(label, 54, 0, 1);
        Assert.Equal([GesturePhase.Began, GesturePhase.Changed], seen.Select(g => g.Phase));
        Assert.All(seen, g => Assert.Equal(new Point(54, 0), g.Translation));
        Assert.All(seen, g => Assert.Equal(new Point(18, 0), g.Delta));
        pan.SendPan(label, 60, 0, 1);
        Assert.Equal(new Point(6, 0), seen[^1].Delta);
    }

    [Fact]
    public void AnAxisRestriction_ZeroesTheOtherComponent_OnEveryEvent_AndGatesOnTheRestrictedLength()
    {
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, seen.Add, seen.Add, minimumDistance: 30, axis: PanAxis.Horizontal)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 10, 50, 1); // unrestricted length 51: gated on 10
        Assert.Empty(seen);
        pan.SendPan(label, 31, 60, 1);
        pan.SendPanCompleted(label, 1);
        Assert.Equal(3, seen.Count);
        Assert.All(seen, g => Assert.Equal(0, g.Translation.Y));
        Assert.All(seen, g => Assert.Equal(0, g.Delta.Y));
        Assert.Equal(21, seen[0].Delta.X);
    }

    [Fact]
    public void ApplePan_PositionAndVelocity_AreTheNativeRecognizers_NotStartPlusTranslation()
    {
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onEnded: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        _port.NativePanSample = new PanSample(new Point(10, 10), new Point(0, 0));
        pan.SendPanStarted(label, 1);
        // The view moves under the finger: the native position isn't the start plus the translation.
        _port.NativePanSample = new PanSample(new Point(12, 40), new Point(0.25, -0.01));
        pan.SendPan(label, 30, 0, 1);
        _port.NativePanSample = new PanSample(new Point(13, 41), new Point(0.2, 0));
        pan.SendPanCompleted(label, 1);
        Assert.Equal(new Point(10, 10), seen[0].StartPosition);
        Assert.Equal(new Point(12, 40), seen[0].Position);
        Assert.Equal(new Point(0.25, -0.01), seen[0].Velocity);
        Assert.NotEqual(new Point(40, 10), seen[0].Position);
        var end = seen[^1];
        Assert.Equal((GesturePhase.Ended, new Point(30, 0), new Point(0, 0), new Point(13, 41)), (end.Phase, end.Translation, end.Delta, end.Position));
    }

    [Fact]
    public void AndroidPan_WaitsForThePointerEventOfTheSameTouch_AndOneWithoutIt_IsFlushedWhenTheDispatchUnwinds()
    {
        _port.Pairs = true;
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onEnded: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);
        Assert.Equal(ButtonsMask.Primary, helper.Buttons);

        helper.SendPointerPressed(label, _ => new Point(4, 4));
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 20, 0, 1);
        Assert.Empty(seen);
        _port.TrackedVelocity = new Point(0.3, 0);
        helper.SendPointerMoved(label, _ => new Point(24, 5));
        var first = Assert.Single(seen);
        Assert.Equal((new Point(24, 5), new Point(4, 4), new Point(0.3, 0)), (first.Position, first.StartPosition, first.Velocity));

        pan.SendPan(label, 30, 0, 1); // no pointer event follows
        Assert.Single(seen);
        host.Scheduler.Drain();
        Assert.Equal(2, seen.Count);
        Assert.Equal(new Point(24, 5), seen[1].Position);
        Assert.Equal(1, Interaction.t_flushedPans);

        pan.SendPanCompleted(label, 1);
        helper.SendPointerReleased(label, _ => new Point(34, 6));
        Assert.Equal((GesturePhase.Ended, new Point(34, 6)), (seen[^1].Phase, seen[^1].Position));
        Assert.Equal(1, Interaction.t_flushedPans);
    }

    [Fact]
    public void WindowsPan_TakesItsPositionAndVelocityFromThePointerThatCameFirst_AndDeliversEachUpdateAtOnce()
    {
        _port.Tracks = true; // spec 908 WI3: WinUI raises the pointer event before MAUI's pan of the same move
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onEnded: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        helper.SendPointerPressed(label, _ => new Point(4, 4));
        pan.SendPanStarted(label, 1);
        _port.TrackedVelocity = new Point(0.25, 0);
        helper.SendPointerMoved(label, _ => new Point(24, 5));
        Assert.Empty(seen); // a pointer move alone delivers nothing
        pan.SendPan(label, 20, 0, 1);
        var first = Assert.Single(seen); // at once, not held for a later pointer event (Android's PN3)
        Assert.Equal((new Point(24, 5), new Point(4, 4), new Point(0.25, 0)), (first.Position, first.StartPosition, first.Velocity));

        _port.TrackedVelocity = new Point(0.3, 0.01);
        helper.SendPointerMoved(label, _ => new Point(34, 6));
        pan.SendPan(label, 30, 1, 1);
        Assert.Equal((new Point(34, 6), new Point(0.3, 0.01)), (seen[^1].Position, seen[^1].Velocity));
        Assert.Equal(0, host.Scheduler.Pending);

        // Without the tracking (the base port), no pointer recognizer exists and the velocity is 0 (README's old gap).
        _port.Tracks = false;
        var plain = Controls().Render(VStack(Label("b").OnPan(seen.Add)));
        Assert.Empty(First(plain).GestureRecognizers.OfType<PointerGestureRecognizer>());
    }

    [Fact]
    public void WindowsPan_FollowsItsPointerOutsideTheView_WhileItRuns_AndLetsGoAtItsEnd()
    {
        // A gate run's Interaction_Pan_Values: the mouse left the view during the pan, its pointer events stopped there
        // while the manipulation went on, so the updates kept a stale position and read velocity 0.
        _port.Tracks = true;
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onEnded: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        helper.SendPointerPressed(label, _ => new Point(4, 4));
        Assert.Equal(0, _port.Follows);
        pan.SendPanStarted(label, 1);
        Assert.Equal(1, _port.Follows);
        _port.TrackedVelocity = new Point(0.25, 0);
        helper.SendPointerMoved(label, _ => new Point(200, 4));
        pan.SendPan(label, 196, 0, 1);
        // Outside the view: only the window's moves arrive.
        _port.Followed!(new Point(281, 4), new Point(0.24, 0));
        pan.SendPan(label, 277, 0, 1);
        Assert.Equal((new Point(281, 4), new Point(0.24, 0)), (seen[^1].Position, seen[^1].Velocity));

        pan.SendPanCompleted(label, 1);
        Assert.Equal(0, _port.Follows); // let go at the end

        // A session whose pan goes mid-pan (re-rendered without it; MAUI raises no end) lets go too.
        helper.SendPointerPressed(label, _ => new Point(4, 4));
        pan.SendPanStarted(label, 2);
        var move = _port.Followed!;
        host.Render(VStack(Label("b")));
        move(new Point(300, 4), new Point(0.3, 0));
        Assert.Equal(0, _port.Follows);
    }

    [Fact]
    public void WindowsPan_AnUpdateBeforeAnyPointerMove_WaitsForIt_AndTakesItsTimestampedVelocity()
    {
        // W48: WinUI's first manipulation comes before the pointer move that caused it. The update waits for that move, whose
        // velocity the tracker times by the input's own timestamps: a UI-thread stall between the press and the update's
        // handling (the clock at 1500 ms for a 40 ms step) doesn't count (the flake ledger's Interaction_Pan_Values, round 3).
        _port.Tracks = true;
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onBegan: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        _port.Clock = TimeSpan.FromMilliseconds(1000);
        helper.SendPointerPressed(label, _ => new Point(4, 4));
        _port.Clock = TimeSpan.FromMilliseconds(1500);
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 20, 2, 1);
        Assert.Empty(seen); // waits for the move
        // W48b: after a stall, XAML raises the coalesced move in a later input pass, so dispatched work runs before it.
        host.Scheduler.Drain();
        Assert.Empty(seen);

        _port.TrackedVelocity = new Point(0.5, 0.05); // the tracker's: 20 DIP over the 40 ms between the press and the move
        helper.SendPointerMoved(label, _ => new Point(24, 6));
        Assert.Equal([GesturePhase.Began, GesturePhase.Changed], seen.Select(u => u.Phase));
        foreach (var update in seen) Assert.Equal(new Point(0.5, 0.05), update.Velocity);

        // Once the pointer moved, updates are delivered at once with its tracker's velocity, even 0 (a pointer that rested).
        _port.TrackedVelocity = default;
        helper.SendPointerMoved(label, _ => new Point(24, 6));
        pan.SendPan(label, 20, 2, 1);
        Assert.Equal(3, seen.Count);
        Assert.Equal(default, seen[^1].Velocity);
        foreach (var (_, work) in _port.Delays) work();
        Assert.Equal(3, seen.Count); // the backstop found nothing left to deliver
    }

    [Fact]
    public void WindowsPan_AnUpdateNoPointerMoveCompletes_IsDeliveredByTheTimedBackstop_TimedSinceThePress()
    {
        // The backstop: no pointer move comes (none is tracked) within the wait, so the update is delivered then, timed as
        // before by the handling clock since the press (20 DIP over 40 ms).
        _port.Tracks = true;
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onBegan: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        _port.Clock = TimeSpan.FromMilliseconds(1000);
        helper.SendPointerPressed(label, _ => new Point(4, 4));
        _port.Clock = TimeSpan.FromMilliseconds(1040);
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 20, 2, 1);
        Assert.Empty(seen);
        host.Scheduler.Drain();
        Assert.Empty(seen);
        var (wait, backstop) = Assert.Single(_port.Delays);
        Assert.Equal(Interaction.PanMoveWait, wait);
        _port.Clock = TimeSpan.FromMilliseconds(1140); // the wait's end: the estimate is the update's handling, not this
        backstop();
        Assert.Equal([GesturePhase.Began, GesturePhase.Changed], seen.Select(u => u.Phase));
        foreach (var update in seen) Assert.Equal(new Point(0.5, 0.05), update.Velocity);
    }

    [Fact]
    public void WindowsPan_AWaitingUpdate_FlushedByTheNextUpdate_BeforeAnyMove_IsTimedSinceThePress()
    {
        // The next manipulation update comes before the wait ends and before any move: the waiting update is delivered first,
        // timed by the handling clock since the press (20 DIP over 40 ms), not with the press sample's velocity.
        _port.Tracks = true;
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onBegan: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        _port.TrackedVelocity = new Point(9, 9); // the press sample's, which must not be reported
        _port.Clock = TimeSpan.FromMilliseconds(1000);
        helper.SendPointerPressed(label, _ => new Point(4, 4));
        _port.Clock = TimeSpan.FromMilliseconds(1040);
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 20, 2, 1);
        _port.Clock = TimeSpan.FromMilliseconds(1080);
        pan.SendPan(label, 40, 4, 1);
        Assert.Equal([GesturePhase.Began, GesturePhase.Changed], seen.Select(u => u.Phase));
        foreach (var update in seen) Assert.Equal(new Point(0.5, 0.05), update.Velocity);
    }

    [Fact]
    public void WindowsPan_TheMoveThatCausedTheFirstUpdate_RaisedBeforeThePanStarted_TimesItAtOnce()
    {
        // W48b: after a UI-thread stall XAML raises the move before the manipulation it caused, so before the pan's session.
        // The move has reached the update's translation, so it is that move: its timestamped velocity (the tracker's, 20 DIP
        // over 40 ms), at once, not the handling clock's estimate since the press (20 DIP over 500 ms).
        _port.Tracks = true;
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onBegan: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        _port.Clock = TimeSpan.FromMilliseconds(1000);
        helper.SendPointerPressed(label, _ => new Point(4, 4));
        _port.Clock = TimeSpan.FromMilliseconds(1500);
        _port.TrackedVelocity = new Point(0.5, 0.05);
        helper.SendPointerMoved(label, _ => new Point(24, 6));
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 20, 2, 1);
        Assert.Equal([GesturePhase.Began, GesturePhase.Changed], seen.Select(u => u.Phase));
        foreach (var update in seen) Assert.Equal(new Point(0.5, 0.05), update.Velocity);
        Assert.Equal(new Point(24, 6), seen[^1].Position);
    }

    [Fact]
    public void WindowsPan_AMoveBeforeThePanThatFallsShortOfItsTranslation_OrAnEarlierPresss_IsNotTheMoveThatCausedIt()
    {
        // An earlier press's move (far enough) and this press's jitter (not far enough) aren't the move that caused the
        // update: it waits for that move, which the manipulation came before as usual (W48).
        _port.Tracks = true;
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onBegan: seen.Add), Label("b").OnPan(seen.Add, onBegan: seen.Add)));
        var stack = host.View<VerticalStackLayout>();
        void Check(MauiLabel label, Action beforePan)
        {
            seen.Clear();
            var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
            var helper = One<PointerGestureRecognizer>(label);
            beforePan();
            pan.SendPanStarted(label, 1);
            pan.SendPan(label, 20, 2, 1);
            Assert.Empty(seen);
            _port.TrackedVelocity = new Point(0.5, 0.05);
            helper.SendPointerMoved(label, _ => new Point(24, 6));
            Assert.Equal([GesturePhase.Began, GesturePhase.Changed], seen.Select(u => u.Phase));
            foreach (var update in seen) Assert.Equal(new Point(0.5, 0.05), update.Velocity);
        }

        var a = (MauiLabel)stack.Children[0];
        var helperA = One<PointerGestureRecognizer>(a);
        Check(a, () =>
        {
            _port.TrackedVelocity = new Point(7, 7);
            helperA.SendPointerPressed(a, _ => new Point(4, 4));
            helperA.SendPointerMoved(a, _ => new Point(34, 4)); // far enough, but the earlier press's
            helperA.SendPointerPressed(a, _ => new Point(4, 4));
        });
        var b = (MauiLabel)stack.Children[1];
        var helperB = One<PointerGestureRecognizer>(b);
        Check(b, () =>
        {
            helperB.SendPointerPressed(b, _ => new Point(4, 4));
            _port.TrackedVelocity = new Point(9, 9);
            helperB.SendPointerMoved(b, _ => new Point(5, 4)); // this press's, but short of the translation
        });
    }

    [Fact]
    public void WindowsPan_ANewPressFlushingAWaitingUpdate_KeepsItsOwnPress_PositionAndVelocity()
    {
        // PR #45's review, L1: a new press flushes the update still waiting for its move with the estimate from its own
        // press (20 DIP over 40 ms) and its own session's position, not the new press's (whose time would give a negative
        // span, read 0).
        _port.Tracks = true;
        Interaction.t_estimatedPans = 0;
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onBegan: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        _port.Clock = TimeSpan.FromMilliseconds(1000);
        helper.SendPointerPressed(label, _ => new Point(4, 4));
        _port.Clock = TimeSpan.FromMilliseconds(1040);
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 20, 2, 1);
        Assert.Empty(seen);
        _port.Clock = TimeSpan.FromMilliseconds(2000);
        _port.TrackedVelocity = new Point(9, 9);
        helper.SendPointerPressed(label, _ => new Point(50, 50));
        Assert.Equal([GesturePhase.Began, GesturePhase.Changed], seen.Select(u => u.Phase));
        foreach (var update in seen)
        {
            Assert.Equal(new Point(0.5, 0.05), update.Velocity);
            Assert.Equal(new Point(4, 4), update.Position);
        }
        Assert.Equal(1, Interaction.t_estimatedPans);
    }

    [Fact]
    public void WindowsPan_AFirstMoveTheTimestampsCantTime_IsNotTheMove_TheUpdateTakesTheEstimate()
    {
        // W48c: the press's timestamp runs 17–30 ms late of the moves', so a shorter first step reads 0 (no positive span).
        // Such a move doesn't time the update: raised before the pan, it isn't taken as the move that caused it; raised
        // after, it delivers the update with the handling clock's estimate (20 DIP over 40 ms), and the next update still
        // waits for a move that can time it.
        _port.Tracks = true;
        Interaction.t_estimatedPans = 0;
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onBegan: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        _port.Clock = TimeSpan.FromMilliseconds(1000);
        helper.SendPointerPressed(label, _ => new Point(4, 4));
        _port.TrackedVelocity = default;
        helper.SendPointerMoved(label, _ => new Point(24, 6)); // before the pan, far enough, but untimed
        _port.Clock = TimeSpan.FromMilliseconds(1040);
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 20, 2, 1);
        Assert.Empty(seen);

        _port.Clock = TimeSpan.FromMilliseconds(1050);
        helper.SendPointerMoved(label, _ => new Point(25, 6)); // after, still untimed
        Assert.Equal([GesturePhase.Began, GesturePhase.Changed], seen.Select(u => u.Phase));
        foreach (var update in seen) Assert.Equal(new Point(0.5, 0.05), update.Velocity);
        Assert.Equal(1, Interaction.t_estimatedPans);

        pan.SendPan(label, 40, 4, 1);
        Assert.Equal(2, seen.Count); // waits again
        _port.TrackedVelocity = new Point(0.3, 0.03);
        helper.SendPointerMoved(label, _ => new Point(44, 8));
        Assert.Equal(3, seen.Count);
        Assert.Equal(new Point(0.3, 0.03), seen[^1].Velocity);
        Assert.Equal(1, Interaction.t_estimatedPans);
    }

    [Fact]
    public void WindowsPan_AFollowersMoveTheTimestampsCantTime_GivesTheEstimate_AndTheNextUpdateWaits()
    {
        // W48c through the follower (the pointer outside the view): an untimed move delivers the waiting update with the
        // estimate (20 DIP over 40 ms), and the next update waits for a move that can time it.
        _port.Tracks = true;
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onBegan: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        _port.Clock = TimeSpan.FromMilliseconds(1000);
        helper.SendPointerPressed(label, _ => new Point(4, 4));
        _port.Clock = TimeSpan.FromMilliseconds(1040);
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 20, 2, 1);
        _port.Followed!(new Point(24, 6), default);
        Assert.Equal([GesturePhase.Began, GesturePhase.Changed], seen.Select(u => u.Phase));
        Assert.Equal(new Point(0.5, 0.05), seen[^1].Velocity);
        pan.SendPan(label, 40, 4, 1);
        Assert.Equal(2, seen.Count);
        _port.Followed!(new Point(44, 8), new Point(0.3, 0.03));
        Assert.Equal(new Point(0.3, 0.03), seen[^1].Velocity);
    }

    [Fact]
    public void WindowsPan_AMoveBeforeAHorizontalPan_IsMeasuredAlongItsAxis()
    {
        // PR #45's review, L2: a horizontal pan's translation is restricted to X, so a move before it reaches it only along X:
        // (8, 30) from the press is 31 DIPs away but 8 along the axis, short of 20.
        _port.Tracks = true;
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onBegan: seen.Add, axis: PanAxis.Horizontal)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        helper.SendPointerPressed(label, _ => new Point(4, 4));
        _port.TrackedVelocity = new Point(9, 9);
        helper.SendPointerMoved(label, _ => new Point(12, 34));
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 20, 2, 1);
        Assert.Empty(seen);

        _port.TrackedVelocity = new Point(0.5, 0);
        helper.SendPointerMoved(label, _ => new Point(24, 34));
        Assert.Equal([GesturePhase.Began, GesturePhase.Changed], seen.Select(u => u.Phase));
        Assert.Equal(new Point(20, 0), seen[^1].Translation);
        Assert.Equal(new Point(0.5, 0), seen[^1].Velocity);
    }

    [Fact]
    public void WindowsPan_AWaitingUpdate_IsCompletedByTheFollowersMove_OutsideTheView()
    {
        // A mouse that left the view moves only through the follower: its sample completes the waiting update too.
        _port.Tracks = true;
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onBegan: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        _port.Clock = TimeSpan.FromMilliseconds(1000);
        helper.SendPointerPressed(label, _ => new Point(4, 4));
        _port.Clock = TimeSpan.FromMilliseconds(1500);
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 20, 2, 1);
        Assert.Empty(seen);
        _port.Followed!(new Point(24, 6), new Point(0.5, 0.05));
        Assert.Equal([GesturePhase.Began, GesturePhase.Changed], seen.Select(u => u.Phase));
        Assert.Equal(new Point(0.5, 0.05), seen[^1].Velocity);
    }

    [Fact]
    public void WindowsDisabledAncestor_GatesPointerPanPinchAndDrag_InReactor_AndReEnabledItAllFlows()
    {
        // WI3 (Interaction_Matrix on Windows): a TextBlock has no enabled state and MAUI's Windows gestures check it only
        // for a tap, so Reactor refuses input to a view MAUI reads disabled, through its ancestors.
        _port.GatesDisabled = true;
        var calls = new List<string>();
        var dropped = 0;
        Element Tree(bool enabled) => VStack(
            Label("child").OnPointerPressed((_, _) => calls.Add("pressed")).OnPan(_ => calls.Add("pan"))
                .OnPinch(_ => calls.Add("pinch")).OnDragStart(() => new Card("x")),
            Label("target").OnDrop<LabelElement, Card>(_ => dropped++)).IsEnabled(enabled);
        var host = Controls().Render(Tree(false));
        var stack = host.View<VerticalStackLayout>();
        var child = (MauiLabel)stack.Children[0];
        var target = (MauiLabel)stack.Children[1];
        Assert.False(child.IsEnabled); // MAUI's coercion through the parent
        void Drive()
        {
            One<PointerGestureRecognizer>(child).SendPointerPressed(child, _ => Point.Zero);
            var pan = (IPanGestureController)One<PanGestureRecognizer>(child);
            pan.SendPanStarted(child, 1);
            pan.SendPan(child, 30, 0, 1);
            pan.SendPanCompleted(child, 1);
            var pinch = (IPinchGestureController)One<PinchGestureRecognizer>(child);
            pinch.SendPinchStarted(child, Point.Zero);
            pinch.SendPinch(child, 1.2, Point.Zero);
            pinch.SendPinchEnded(child);
        }
        Drive();
        Assert.Empty(calls);
        var start = Start(child);
        Assert.True(start.Cancel);
        var over = new DragEventArgs(new DataPackage());
        One<DropGestureRecognizer>(target).SendDragOver(over);
        Assert.Equal(DataPackageOperation.None, over.AcceptedOperation);

        host.Render(Tree(true));
        Drive();
        Assert.Equal(["pan", "pinch", "pressed"], calls.Distinct().Order());
        start = Start(child);
        Assert.False(start.Cancel);
        over = new DragEventArgs(start.Data);
        One<DropGestureRecognizer>(target).SendDragOver(over);
        Assert.Equal(DataPackageOperation.Copy, over.AcceptedOperation);
        Complete(child);
        host.Scheduler.Drain();

        // Where the native refuses by itself (the base port), Reactor doesn't gate.
        _port.GatesDisabled = false;
        calls.Clear();
        host.Render(Tree(false));
        Drive();
        Assert.Equal(["pan", "pinch", "pressed"], calls.Distinct().Order());
    }

    [Fact]
    public void WindowsDisabledAfterAnAcceptedDragOver_TheDropRunsNothingAndCommitsNothing()
    {
        // Review M2: the disabled gate stopped DragOver; a drop after the last accepted over still ran and committed.
        _port.GatesDisabled = true;
        var dropped = 0;
        DragEndContext? ended = null;
        Element Tree(bool enabled) => VStack(
            Label("source").OnDragStart(() => new Card("x"), onEnd: e => ended = e),
            Label("target").OnDrop<LabelElement, Card>(_ => dropped++).IsEnabled(enabled));
        var host = Controls().Render(Tree(true));
        var stack = host.View<VerticalStackLayout>();
        var (source, target) = ((MauiLabel)stack.Children[0], (MauiLabel)stack.Children[1]);
        var start = Start(source);
        var over = new DragEventArgs(start.Data);
        One<DropGestureRecognizer>(target).SendDragOver(over);
        Assert.Equal(DataPackageOperation.Copy, over.AcceptedOperation); // positive control: accepted while enabled
        host.Render(Tree(false));
        One<DropGestureRecognizer>(target).SendDrop(new DropEventArgs(start.Data.View));
        Complete(source);
        host.Scheduler.Drain();
        Assert.Equal(0, dropped);
        Assert.Equal(new DragEndContext(DragOperations.None, true), ended);
    }

    [Fact]
    public void WindowsATargetItsOwnEnterDisabled_IsStale_AndItsDropRunsNothing()
    {
        // Review M2's low half: the enter can render its target disabled; the post-enter re-check counts it.
        _port.GatesDisabled = true;
        var dropped = 0;
        var enabled = true;
        DragEndContext? ended = null;
        TestHost? host = null;
        Element Tree() => VStack(
            Label("source").OnDragStart(() => new Card("x"), onEnd: e => ended = e),
            Label("target").OnDrop<LabelElement, Card>(_ => dropped++)
                .OnDragEnter(_ => { if (enabled) { enabled = false; host!.Render(Tree()); } }).IsEnabled(enabled));
        host = Controls().Render(Tree());
        var stack = host.View<VerticalStackLayout>();
        var (source, target) = ((MauiLabel)stack.Children[0], (MauiLabel)stack.Children[1]);
        var start = Start(source);
        var over = new DragEventArgs(start.Data);
        One<DropGestureRecognizer>(target).SendDragOver(over);
        Assert.False(enabled); // the enter ran and disabled its target
        Assert.Equal(DataPackageOperation.None, over.AcceptedOperation);
        One<DropGestureRecognizer>(target).SendDrop(new DropEventArgs(start.Data.View));
        Complete(source);
        host.Scheduler.Drain();
        Assert.Equal(0, dropped);
        Assert.Equal(new DragEndContext(DragOperations.None, true), ended);
    }

    [Fact]
    public void PointerVelocity_IsTheDisplacementOverTheLast100Ms_InDipPerMillisecond_AndAMoveWithoutMovementIsNoSample()
    {
        var tracker = new PointerVelocity();
        Assert.Equal(default, tracker.Velocity);
        for (var i = 0; i <= 8; i++) tracker.Add(1000 + i * 75, new Point(10 + i * 18.75, 50));
        Assert.Equal(0.25, tracker.Velocity.X, 3);
        Assert.Equal(0, tracker.Velocity.Y, 3);
        // Older samples don't count: a direction change shows within the window.
        tracker.Add(1000 + 9 * 75, new Point(10 + 7 * 18.75, 50));
        Assert.True(tracker.Velocity.X < 0);
        // A move without movement (WinUI raises one when what is under a resting pointer changes) is no sample; the next
        // move after the rest counts over the rest.
        tracker.Add(1000 + 9 * 75 + 30, new Point(10 + 7 * 18.75, 50));
        Assert.True(tracker.Velocity.X < 0);
        tracker.Add(1000 + 9 * 75 + 400, new Point(10 + 7 * 18.75 + 40, 50));
        Assert.Equal(40 / 400.0, tracker.Velocity.X, 6);
        tracker.Clear();
        Assert.Equal(default, tracker.Velocity);
    }

    [Fact]
    public void PointerVelocity_ASampleRepeatedAtOneTime_IsOneSample_AndAfterAPauseTheMoveCountsOverThePause()
    {
        // The device's Interaction_Pan_Values read 0 once: WinUI raised one move to two listeners (one timestamp), and a
        // pause past the window had dropped every older sample, leaving two samples at one time.
        var tracker = new PointerVelocity();
        tracker.Add(1000, new Point(0, 0));
        tracker.Add(1000, new Point(0, 0));
        tracker.Add(1250, new Point(19, 0)); // a stall: 250 ms to the next move
        tracker.Add(1250, new Point(19, 0)); // the same move, a second listener
        Assert.Equal(19 / 250.0, tracker.Velocity.X, 6);
        tracker.Add(1250, new Point(20, 0)); // one time, a later position: the newest sample, never a zero span
        Assert.Equal(20 / 250.0, tracker.Velocity.X, 6);
        // Steady moves after it: the window's samples again.
        tracker.Add(1325, new Point(38, 0));
        tracker.Add(1400, new Point(57, 0));
        Assert.Equal(19 / 75.0, tracker.Velocity.X, 6);
    }

    [Fact]
    public void PointerVelocity_APointerHeldStillLongerThanTheWindow_IsAtRest_AndItsReleaseEndsAtZero()
    {
        // Review M5: a pan that stopped and was released later reported its earlier velocity at Ended.
        var tracker = new PointerVelocity();
        tracker.Press(1, 1000, new Point(0, 0));
        for (var i = 1; i <= 6; i++) tracker.Add(1, 1000 + i * 16, new Point(i * 8, 0));
        tracker.Add(1, 1096 + 60, new Point(48, 0)); // still within the window after the last move: the move's velocity
        Assert.Equal(0.5, tracker.Velocity.X, 3);
        Assert.True(tracker.Release(1, 1096 + 150, new Point(48, 0))); // the release, 150 ms after the last move
        Assert.Equal(default, tracker.Velocity);
        tracker.Add(1, 1096 + 200, new Point(68, 0)); // a move after the rest counts over the rest again
        Assert.Equal(20 / 200.0, tracker.Velocity.X, 6);
    }

    [Fact]
    public void PointerVelocity_ThePressesPointerOwnsTheTracker_UntilItsRelease_AndAnotherPointersPressAndMovesAreRefused()
    {
        // Review M6 and its verification: a second contact's press used to clear the tracker and take the pan over.
        var tracker = new PointerVelocity();
        Assert.True(tracker.Press(7, 1000, new Point(0, 0))); // A
        Assert.Equal(PointerSample.Moved, tracker.Add(7, 1016, new Point(16, 0))); // the pan runs on A
        Assert.False(tracker.Press(9, 1020, new Point(500, 300))); // B presses while A is down: refused
        Assert.Equal(PointerSample.Refused, tracker.Add(9, 1024, new Point(520, 310))); // both move
        Assert.Equal(PointerSample.Moved, tracker.Add(7, 1032, new Point(32, 0)));
        Assert.Equal(PointerSample.Refused, tracker.Add(9, 1040, new Point(540, 320)));
        Assert.Equal((1d, 0d), (tracker.Velocity.X, tracker.Velocity.Y)); // A's samples only: 32 DIP in 32 ms
        Assert.False(tracker.Release(9, 1044, new Point(540, 320))); // B's release isn't A's
        Assert.Equal(PointerSample.Still, tracker.Add(7, 1048, new Point(32, 0))); // A at rest: it tells the time only
        Assert.Equal(PointerSample.Moved, tracker.Add(null, 1050, new Point(34, 0))); // an event without an id isn't refused
        Assert.True(tracker.Release(7, 1060, new Point(34, 0))); // A's release ends its ownership
        Assert.Equal(PointerSample.Moved, tracker.Add(9, 1070, new Point(560, 330))); // no owner now: B's move isn't refused
        Assert.True(tracker.Press(9, 2000, new Point(500, 300))); // positive control: after it, a new press takes it
        Assert.Equal(PointerSample.Refused, tracker.Add(7, 2016, new Point(0, 0)));
        Assert.Equal(PointerSample.Moved, tracker.Add(9, 2016, new Point(516, 300)));
    }

    [Fact]
    public void WindowsPan_CanceledWithoutARelease_EndsTheOwnership_SoTheNextTouchsPressTracks()
    {
        // Verification round 2: WinUI's PointerCanceled ends MAUI's pan (Canceled) with no release; the tracker kept the
        // old touch's id as owner, and every later touch (a new id) was refused for the view's life.
        _port.Tracks = true;
        _port.Tracker = new PointerVelocity();
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onEnded: seen.Add, onCancelled: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        _port.Pointer = 1; // touch A
        helper.SendPointerPressed(label, _ => new Point(10, 10));
        pan.SendPanStarted(label, 1);
        _port.Clock += TimeSpan.FromMilliseconds(16);
        helper.SendPointerMoved(label, _ => new Point(30, 10));
        pan.SendPan(label, 20, 0, 1);
        pan.SendPanCanceled(label, 1); // no PointerReleased follows
        Assert.Equal(GesturePhase.Cancelled, seen[^1].Phase);

        _port.Pointer = 2; // touch B: a new id
        _port.Clock += TimeSpan.FromMilliseconds(500);
        helper.SendPointerPressed(label, _ => new Point(100, 50));
        pan.SendPanStarted(label, 2);
        _port.Clock += TimeSpan.FromMilliseconds(16);
        helper.SendPointerMoved(label, _ => new Point(116, 50));
        pan.SendPan(label, 16, 0, 2);
        Assert.Equal((new Point(116, 50), new Point(100, 50)), (seen[^1].Position, seen[^1].StartPosition));
        Assert.Equal(1, seen[^1].Velocity.X, 6); // B's own samples: 16 DIP in 16 ms
    }

    [Fact]
    public void WindowsPan_APressCanceledBeforeAnyPan_EndsTheOwnership_SoTheNextTouchsPressTracks()
    {
        // Verification round 3: a touch canceled before MAUI's first delta raises no pan event at all (MAUI isn't panning
        // yet), so the ownership taken at the press must end with the press: the platform's watch on it.
        _port.Tracks = true;
        _port.Tracker = new PointerVelocity();
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onEnded: seen.Add, onCancelled: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        _port.Pointer = 1; // touch A: pressed, then canceled (WinUI's PointerCanceled); no pan event, no release
        helper.SendPointerPressed(label, _ => new Point(10, 10));
        Assert.True(_port.PressWatches.ContainsKey(1)); // positive control: the press is watched
        _port.PressWatches[1]();
        Assert.Empty(_port.PressWatches); // the watch unhooks itself
        Assert.Empty(seen);

        _port.Pointer = 2; // touch B
        _port.Clock += TimeSpan.FromMilliseconds(300);
        helper.SendPointerPressed(label, _ => new Point(100, 50));
        pan.SendPanStarted(label, 2);
        _port.Clock += TimeSpan.FromMilliseconds(16);
        helper.SendPointerMoved(label, _ => new Point(116, 50));
        pan.SendPan(label, 16, 0, 2);
        Assert.Equal((new Point(116, 50), new Point(100, 50)), (seen[^1].Position, seen[^1].StartPosition));
        Assert.Equal(1, seen[^1].Velocity.X, 6);
    }

    [Fact]
    public void WindowsPan_CanceledWhileItsViewIsDisabled_StillEndsTheOwnership()
    {
        // Verification round 3 (low): the disabled branch returned before the pan's end reached the port.
        _port.Tracks = true;
        _port.GatesDisabled = true;
        _port.Tracker = new PointerVelocity();
        var seen = new List<PanGesture>();
        Element Tree(bool enabled) => VStack(Label("a").OnPan(seen.Add, onEnded: seen.Add, onCancelled: seen.Add).IsEnabled(enabled));
        var host = Controls().Render(Tree(true));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);

        _port.Pointer = 1;
        helper.SendPointerPressed(label, _ => new Point(10, 10));
        pan.SendPanStarted(label, 1);
        _port.Clock += TimeSpan.FromMilliseconds(16);
        helper.SendPointerMoved(label, _ => new Point(30, 10));
        pan.SendPan(label, 20, 0, 1);
        host.Render(Tree(false));
        pan.SendPanCanceled(label, 1); // the press watch isn't fired: only the pan's end ends the ownership here
        host.Render(Tree(true));

        _port.Pointer = 2;
        _port.Clock += TimeSpan.FromMilliseconds(300);
        helper.SendPointerPressed(label, _ => new Point(100, 50));
        pan.SendPanStarted(label, 2);
        _port.Clock += TimeSpan.FromMilliseconds(16);
        helper.SendPointerMoved(label, _ => new Point(116, 50));
        pan.SendPan(label, 16, 0, 2);
        Assert.Equal((new Point(116, 50), new Point(100, 50)), (seen[^1].Position, seen[^1].StartPosition));
    }

    [Fact]
    public void WindowsPan_ItsRecognizerRemovedMidPan_EndsTheOwnership()
    {
        // Verification round 3 (low): the recognizer's removal ended the session without reaching the port.
        _port.Tracks = true;
        _port.Tracker = new PointerVelocity();
        var seen = new List<PanGesture>();
        Element Tree(bool panning) => VStack(panning ? Label("a").OnPan(seen.Add, onEnded: seen.Add) : Label("a"));
        var host = Controls().Render(Tree(true));
        var label = First(host);
        _port.Pointer = 1;
        One<PointerGestureRecognizer>(label).SendPointerPressed(label, _ => new Point(10, 10));
        ((IPanGestureController)One<PanGestureRecognizer>(label)).SendPanStarted(label, 1);
        host.Render(Tree(false)); // the pan's recognizers go mid-pan; the press watch isn't fired
        host.Render(Tree(true));

        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);
        _port.Pointer = 2;
        _port.Clock += TimeSpan.FromMilliseconds(300);
        helper.SendPointerPressed(label, _ => new Point(100, 50));
        pan.SendPanStarted(label, 2);
        _port.Clock += TimeSpan.FromMilliseconds(16);
        helper.SendPointerMoved(label, _ => new Point(116, 50));
        pan.SendPan(label, 16, 0, 2);
        Assert.Equal((new Point(116, 50), new Point(100, 50)), (seen[^1].Position, seen[^1].StartPosition));
    }

    [Fact]
    public void PointerVelocity_AMoveWithoutMovement_LeavesTheMovesVelocity_EvenPastTheWindow()
    {
        // Verification T5: a move without movement more than 100 ms into a stall used to report velocity 0 (through the
        // follow); it is Still, and the velocity as of the last move is unchanged. Velocity itself still tells the rest.
        var tracker = new PointerVelocity();
        tracker.Press(1, 1000, new Point(0, 0));
        tracker.Add(1, 1075, new Point(19, 0));
        Assert.Equal(PointerSample.Still, tracker.Add(1, 1300, new Point(19, 0)));
        Assert.Equal(19 / 75.0, tracker.MoveVelocity.X, 6);
        Assert.Equal(default, tracker.Velocity);
        Assert.Equal(PointerSample.Moved, tracker.Add(1, 1525, new Point(38, 0))); // the late step: the move over the stall
        Assert.Equal(19 / 450.0, tracker.Velocity.X, 6);
    }

    [Fact]
    public void WindowsPan_AnotherPointersEvent_DoesNotMoveThePan()
    {
        // Review M6, through Interaction: a pointer event the port refuses leaves the pan's position and velocity alone.
        _port.Tracks = true;
        _port.TrackedVelocity = new Point(1, 0);
        var seen = new List<PanGesture>();
        var host = Controls().Render(VStack(Label("a").OnPan(seen.Add, onEnded: seen.Add)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var helper = One<PointerGestureRecognizer>(label);
        helper.SendPointerPressed(label, _ => new Point(10, 10));
        pan.SendPanStarted(label, 1);
        helper.SendPointerMoved(label, _ => new Point(30, 10));
        pan.SendPan(label, 20, 0, 1);
        Assert.Equal((new Point(30, 10), new Point(1, 0)), (seen[^1].Position, seen[^1].Velocity));
        _port.ForeignPointer = true;
        _port.TrackedVelocity = new Point(-9, -9);
        helper.SendPointerMoved(label, _ => new Point(400, 300));
        pan.SendPan(label, 21, 0, 1);
        Assert.Equal((new Point(30, 10), new Point(1, 0)), (seen[^1].Position, seen[^1].Velocity));
        _port.ForeignPointer = false; // positive control: the press's pointer still moves it
        helper.SendPointerMoved(label, _ => new Point(32, 10));
        pan.SendPan(label, 22, 0, 1);
        Assert.Equal((new Point(32, 10), new Point(-9, -9)), (seen[^1].Position, seen[^1].Velocity));
    }

    [Fact]
    public void APanEnd_CarriesTheLastTranslation_AndNoEndIsRaisedWithoutBegan_AndTheStateResets()
    {
        var seen = new List<string>();
        var host = Controls().Render(VStack(Label("a").OnPan(g => seen.Add($"changed {g.Translation.X}"),
            onEnded: g => seen.Add($"ended {g.Translation.X} {g.Delta.X}"), onBegan: _ => seen.Add("began"),
            onCancelled: g => seen.Add($"cancelled {g.Translation.X}"), minimumDistance: 10)));
        var label = First(host);
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 5, 0, 1);
        pan.SendPanCompleted(label, 1);
        pan.SendPanStarted(label, 2);
        pan.SendPan(label, 4, 0, 2);
        pan.SendPanCanceled(label, 2);
        Assert.Empty(seen);

        pan.SendPanStarted(label, 3);
        pan.SendPan(label, 12, 0, 3);
        pan.SendPanCompleted(label, 3);
        pan.SendPanStarted(label, 4);
        pan.SendPan(label, 11, 0, 4);
        pan.SendPanCanceled(label, 4);
        Assert.Equal(["began", "changed 12", "ended 12 0", "began", "changed 11", "cancelled 11"], seen);
    }

    [Fact]
    public void BothPanShapes_ShareOneRecognizer_AndEachReceivesItsOwn()
    {
        var seen = new List<string>();
        var host = Controls().Render(VStack(Label("a").OnPan((PanUpdatedEventArgs e) => seen.Add($"maui {e.StatusType}"))));
        var label = First(host);
        var recognizer = One<PanGestureRecognizer>(label);
        host.Render(VStack(Label("a").OnPan((PanUpdatedEventArgs e) => seen.Add($"maui {e.StatusType}")).OnPan(g => seen.Add($"winui {g.Phase}"))));
        Assert.Same(recognizer, One<PanGestureRecognizer>(label));
        var pan = (IPanGestureController)recognizer;
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 3, 0, 1);
        Assert.Equal(["maui Started", "maui Running", "winui Changed"], seen);
        host.Render(VStack(Label("a").OnPan(g => { })));
        Assert.Same(recognizer, One<PanGestureRecognizer>(label));
        host.Render(VStack(Label("a")));
        Assert.Empty(label.GestureRecognizers);
    }

    // ── Drag and drop (DD2–DD6) ────────────────────────────────────────────

    internal sealed record Card(string Name);

    private static Element Board(Func<Card> payload, Action<DragEndContext>? onEnd, DropTargetConfig? target, bool source = true, DragOperations? allowed = null) =>
        VStack(
            source ? Label("source").OnDragStart(payload, allowed, onEnd) : Label("source"),
            Label("target") with { Modifiers = (Label("target").Modifiers ?? ViewModifiers.Empty) with { DropTarget = target } });

    private static (MauiLabel Source, MauiLabel Target) Views(TestHost host)
    {
        var list = (IList<IView>)host.RootView!;
        return ((MauiLabel)list[0], (MauiLabel)list[1]);
    }

    internal static DragStartingEventArgs Start(MauiLabel source) => One<DragGestureRecognizer>(source).SendDragStarting(source);

    internal static void Complete(MauiLabel source)
    {
        // As MAUI raises it: from inside an enumeration of the view's recognizers (DragAndDropDelegate.cs 140–153).
        foreach (var recognizer in source.GestureRecognizers)
            if (recognizer is DragGestureRecognizer drag) drag.SendDropCompleted(new DropCompletedEventArgs());
    }

    [Fact]
    public void ADrag_PinsGetDatasSingleResult_AndARenderOfTheSourceMidSession_DoesntChangeWhatTheTargetReads()
    {
        var calls = 0;
        Card? dropped = null;
        var target = Label("t").OnDrop<LabelElement, Card>(c => dropped = c).Modifiers!.DropTarget!;
        var host = Controls().Render(Board(() => new Card($"a{++calls}"), null, target));
        var (source, targetView) = Views(host);
        var start = Start(source);
        Assert.False(start.Cancel);
        host.Render(Board(() => new Card($"b{++calls}"), null, target));
        One<DropGestureRecognizer>(targetView).SendDragOver(new DragEventArgs(start.Data));
        One<DropGestureRecognizer>(targetView).SendDragOver(new DragEventArgs(start.Data));
        One<DropGestureRecognizer>(targetView).SendDrop(new DropEventArgs(start.Data.View));
        Assert.Equal(1, calls);
        Assert.Equal(new Card("a1"), dropped);
    }

    [Fact]
    public void CanDragFalse_CancelsTheDrag_AndAForeignPackagesText_ArrivesAsDragDataText()
    {
        var host = Controls().Render(VStack(Label("s").OnDragStart(() => 1).DraggableWhen(() => false),
            Label("t").OnDrop(args => { })));
        var list = (IList<IView>)host.RootView!;
        var source = (MauiLabel)list[0];
        Assert.True(Start(source).Cancel);
        Assert.Empty(DragSessions.Active);

        string? text = null;
        host.Render(VStack(Label("s"), Label("t").OnDragEnter(a => a.Data.TryGetText(out text))));
        var package = new DataPackage { Text = "from elsewhere" };
        One<DropGestureRecognizer>((MauiLabel)list[1]).SendDragOver(new DragEventArgs(package));
        Assert.Equal("from elsewhere", text);
    }

    [Fact]
    public void Negotiation_SetsTheDefaultBeforeTheCallback_AnExplicitNoneRejects_AndOnlyADropCommits()
    {
        var reads = new List<DragOperations>();
        DragEndContext? ended = null;
        var reject = false;
        var target = new DropTargetConfig
        {
            OnDragOver = a => { reads.Add(a.AcceptedOperation); if (reject) a.AcceptedOperation = DragOperations.None; },
            AcceptedOperations = DragOperations.Copy | DragOperations.Link,
        };
        var host = Controls().Render(Board(() => new Card("x"), e => ended = e, target, allowed: DragOperations.Move | DragOperations.Link));
        var (source, targetView) = Views(host);
        var start = Start(source);
        var over = new DragEventArgs(start.Data);
        One<DropGestureRecognizer>(targetView).SendDragOver(over);
        Assert.Equal([DragOperations.Link], reads);
        Assert.Equal(DataPackageOperation.Copy, over.AcceptedOperation);
        reject = true;
        over = new DragEventArgs(start.Data);
        One<DropGestureRecognizer>(targetView).SendDragOver(over);
        Assert.Equal(DataPackageOperation.None, over.AcceptedOperation);

        // Accepted on hover, then dropped elsewhere: a proposal alone never completes the session.
        reject = false;
        One<DropGestureRecognizer>(targetView).SendDragOver(new DragEventArgs(start.Data));
        Complete(source);
        host.Scheduler.Drain();
        Assert.Equal(new DragEndContext(DragOperations.None, true), ended);

        // A committed drop: WinUI's negotiation of the source's and the target's operations.
        start = Start(source);
        One<DropGestureRecognizer>(targetView).SendDragOver(new DragEventArgs(start.Data));
        One<DropGestureRecognizer>(targetView).SendDrop(new DropEventArgs(start.Data.View));
        Complete(source);
        host.Scheduler.Drain();
        Assert.Equal(new DragEndContext(DragOperations.Link, false), ended);
    }

    [Theory]
    [InlineData(DragOperations.All, DragOperations.All, DragOperations.Move)]
    [InlineData(DragOperations.Copy | DragOperations.Link, DragOperations.All, DragOperations.Copy)]
    [InlineData(DragOperations.Link, DragOperations.Copy, DragOperations.None)]
    public void TheDefault_IsWinUIsNegotiation_OfAllowedAndAccepted(DragOperations allowed, DragOperations accepted, DragOperations expected)
    {
        DragTargetArgs? seen = null;
        var host = Controls().Render(Board(() => new Card("x"), null, new DropTargetConfig { OnDragOver = a => seen = a, AcceptedOperations = accepted }, allowed: allowed));
        var (source, target) = Views(host);
        var over = new DragEventArgs(Start(source).Data);
        One<DropGestureRecognizer>(target).SendDragOver(over);
        Assert.Equal(expected, seen!.AcceptedOperation);
        Assert.Equal(allowed, seen.AllowedOperations);
        Assert.Equal(expected == DragOperations.None ? DataPackageOperation.None : DataPackageOperation.Copy, over.AcceptedOperation);
    }

    [Fact]
    public void AnEnterThatRendersTheDropTargetAway_RejectsNatively_AndRunsNoOver()
    {
        var log = new List<string>();
        TestHost? host = null;
        var accepting = true;
        Element Tree() => VStack(
            Label("source").OnDragStart(() => new Card("x")),
            accepting
                ? Label("target").OnDragEnter(_ => { log.Add("enter"); accepting = false; host!.Render(Tree()); }).OnDragOver(_ => log.Add("over"))
                : Label("target"));
        host = Controls().Render(Tree());
        var (source, target) = Views(host);
        var over = new DragEventArgs(Start(source).Data);
        One<DropGestureRecognizer>(target).SendDragOver(over);
        Assert.Equal(["enter"], log);
        Assert.Equal(DataPackageOperation.None, over.AcceptedOperation);
    }

    [Fact]
    public void APlatformsOwnEndOfDrag_EndsASessionMauiNeverReports_AndTheObserverIsDisposed()
    {
        var (host, source, handler, _) = Leased();
        Start(source);
        Assert.NotNull(_port.DragEnded);
        // The source's page goes; MAUI's DropCompleted never comes (no MAUI view hears Android's end).
        var page = new ContentPage { Content = (View)host.RootView! };
        RemovedViews.Release(page);
        page.DisconnectHandlers();
        Assert.Same(source, handler.VirtualView);
        _port.DragEnded!();
        _port.DragEnded!();
        host.Scheduler.Drain();
        Assert.Null(handler.VirtualView);
        Assert.Empty(DragSessions.Active);
        Assert.Equal(1, _port.DragEndObserversDisposed);
        Complete(source); // MAUI's late report changes nothing
        host.Scheduler.Drain();
        Assert.Equal(1, _port.DragEndObserversDisposed);
    }

    [Fact]
    public void TwoRejectedVisits_EachEnterOnce_AndARejectedDropsVisit_IsClearedAtTheTerminal()
    {
        var log = new List<string>();
        var target = new DropTargetConfig
        {
            OnDragEnter = a => log.Add($"enter {a.AcceptedOperation}"),
            OnDragOver = a => { log.Add("over"); a.AcceptedOperation = DragOperations.None; },
            OnDragLeave = _ => log.Add("leave"),
            OnDrop = _ => log.Add("drop"),
        };
        DragEndContext? ended = null;
        var host = Controls().Render(Board(() => new Card("x"), e => ended = e, target));
        var (source, targetView) = Views(host);
        var drop = One<DropGestureRecognizer>(targetView);
        var start = Start(source);
        drop.SendDragOver(new DragEventArgs(start.Data));
        drop.SendDragOver(new DragEventArgs(start.Data));
        drop.SendDragLeave(new DragEventArgs(start.Data));
        drop.SendDragOver(new DragEventArgs(start.Data));
        // Rejected and released: the platform raises neither Drop nor DragLeave, only the source's completion.
        Complete(source);
        Assert.NotNull(Interaction.StateOf(targetView)!.Visit);
        host.Scheduler.Drain();
        Assert.Null(Interaction.StateOf(targetView)!.Visit);
        Assert.Equal(["enter Move", "over", "over", "leave", "enter Move", "over"], log);
        Assert.Equal(new DragEndContext(DragOperations.None, true), ended);

        // The next drag starts a fresh visit.
        log.Clear();
        drop.SendDragOver(new DragEventArgs(Start(source).Data));
        Assert.Equal(["enter Move", "over"], log);
    }

    [Fact]
    public void ADropTarget_UnmountedMidVisit_RejectsNatively_AndItsVisitIsClearedAtTheTerminal()
    {
        var host = Controls().Render(Board(() => new Card("x"), null, new DropTargetConfig { OnDrop = _ => { } }));
        var (source, targetView) = Views(host);
        var start = Start(source);
        One<DropGestureRecognizer>(targetView).SendDragOver(new DragEventArgs(start.Data));
        host.Render(VStack(Label("source").OnDragStart(() => new Card("x"))));
        var over = new DragEventArgs(start.Data);
        One<DropGestureRecognizer>(targetView).SendDragOver(over);
        Assert.Equal(DataPackageOperation.None, over.AcceptedOperation);
        Complete(source);
        host.Scheduler.Drain();
        Assert.Null(Interaction.StateOf(targetView)!.Visit);
    }

    // ── The lease (DD5, DD6) ───────────────────────────────────────────────

    private static (TestHost Host, MauiLabel Source, StubViewHandler Handler, StubViewHandler StackHandler) Leased(Action<DragEndContext>? onEnd = null)
    {
        var host = Controls().Render(VStack(VStack(Label("source").OnDragStart(() => new Card("x"), onEnd: onEnd)), Label("other")));
        var outer = (VerticalStackLayout)host.RootView!;
        var inner = (VerticalStackLayout)outer[0];
        var source = (MauiLabel)inner[0];
        var handler = new StubViewHandler();
        source.Handler = handler;
        var stackHandler = new StubViewHandler();
        inner.Handler = stackHandler;
        return (host, source, handler, stackHandler);
    }

    [Theory]
    [InlineData("source")]
    [InlineData("ancestor")]
    [InlineData("page")]
    public void ARelease_DuringTheSession_LeavesTheSourceConnected_UntilTheTerminal_WhichDisconnectsIt(string released)
    {
        var (host, source, handler, stackHandler) = Leased();
        var start = Start(source);
        Assert.Equal(HandlerDisconnectPolicy.Manual, HandlerProperties.GetDisconnectPolicy(source));
        switch (released)
        {
            case "source":
                host.Render(VStack(VStack(), Label("other")));
                break;
            case "ancestor":
                host.Render(VStack(Label("other")));
                Assert.Null(stackHandler.VirtualView); // the ancestor itself was disconnected
                break;
            default:
                var page = new ContentPage { Content = (View)host.RootView! };
                RemovedViews.Release(page); // Reactor's release of a page: MAUI disconnects it once popped
                page.DisconnectHandlers();
                break;
        }
        Assert.Same(source, handler.VirtualView);
        Complete(source);
        Assert.Same(source, handler.VirtualView);
        host.Scheduler.Drain();
        Assert.Null(handler.VirtualView);
        Assert.False(source.IsSet(HandlerProperties.DisconnectPolicyProperty));
        Assert.Empty(DragSessions.Active);
        _ = start;
    }

    [Theory]
    [InlineData("leave")]
    [InlineData("terminal")]
    public void ADropTargetRemovedMidVisit_StaysConnected_UntilItsVisitEnds_ThenIsReleased(string end)
    {
        // MAUI's iOS drop delegate reads the target's handler when the session exits it (a crash once disconnected).
        var (host, source, _, _) = Leased();
        var showTarget = true;
        Element Tree() => VStack(VStack(Label("source").OnDragStart(() => new Card("x"))), showTarget ? Label("target").OnDrop(_ => { }) : null);
        host.Render(Tree());
        var target = (MauiLabel)((IList<IView>)host.RootView!)[1];
        var handler = new StubViewHandler();
        target.Handler = handler;
        var start = Start(source);
        One<DropGestureRecognizer>(target).SendDragOver(new DragEventArgs(start.Data));
        Assert.Equal(HandlerDisconnectPolicy.Manual, HandlerProperties.GetDisconnectPolicy(target));
        showTarget = false;
        host.Render(Tree());
        Assert.Same(target, handler.VirtualView);
        if (end == "leave") One<DropGestureRecognizer>(target).SendDragLeave(new DragEventArgs(start.Data));
        else Complete(source);
        Assert.Same(target, handler.VirtualView); // not inside the platform's dispatch
        host.Scheduler.Drain();
        Assert.Null(handler.VirtualView);
        Assert.False(target.IsSet(HandlerProperties.DisconnectPolicyProperty));
        Assert.Null(DragSessions.LeaseOf(target));
    }

    [Fact]
    public void ASourceNeverReleased_StaysConnected_AfterTheTerminal_WithItsPriorPolicyRestored()
    {
        var (host, source, handler, _) = Leased();
        HandlerProperties.SetDisconnectPolicy(source, HandlerDisconnectPolicy.Automatic);
        Start(source);
        Complete(source);
        host.Scheduler.Drain();
        Assert.Same(source, handler.VirtualView);
        Assert.True(source.IsSet(HandlerProperties.DisconnectPolicyProperty));
        Assert.Equal(HandlerDisconnectPolicy.Automatic, HandlerProperties.GetDisconnectPolicy(source));
    }

    [Fact]
    public void ClearingOnDragStartMidSession_KeepsTheRecognizer_UntilTheTerminal_WhichRemovesItAfterMauisEnumeration()
    {
        DragEndContext? ended = null;
        var host = Controls().Render(VStack(Label("source").OnDragStart(() => new Card("x"), onEnd: e => ended = e)));
        var source = First(host);
        var drag = One<DragGestureRecognizer>(source);
        Start(source);
        host.Render(VStack(Label("source")));
        Assert.Same(drag, One<DragGestureRecognizer>(source));

        // Latched inside MAUI's enumeration: no exception, the recognizer still there, the session Terminated.
        var session = Assert.Single(DragSessions.Active);
        Complete(source);
        Assert.True(session.Terminated);
        Assert.False(session.TerminalRan);
        Assert.Same(drag, One<DragGestureRecognizer>(source));
        // A second signal (MAUI's recognizer filters its own repeats, so it is raised past it) is ignored.
        DragSessions.OnDropCompleted(source, new DropCompletedEventArgs());
        Assert.Equal(1, host.Scheduler.Pending);
        host.Scheduler.Drain();
        Assert.Empty(source.GestureRecognizers);
        Assert.Null(ended); // the source no longer declares onEnd
    }

    [Fact]
    public void OnEnd_RunsOnce_AfterTheCleanup_OnlyForACurrentOwner_AndAThrowingOne_SkipsNoCleanup()
    {
        var order = new List<string>();
        MauiLabel? sourceView = null;
        var throwIt = false;
        var (host, source, handler, _) = Leased(e =>
        {
            order.Add($"onEnd {e.WasCancelled} manual={HandlerProperties.GetDisconnectPolicy(sourceView!) == HandlerDisconnectPolicy.Manual} active={DragSessions.Active.Count}");
            if (throwIt) throw new InvalidOperationException("boom");
        });
        sourceView = source;
        var errors = new List<Exception>();
        host.Root.UnhandledException += errors.Add;
        Start(source);
        var session = Assert.Single(DragSessions.Active);
        var terminals = DragSessions.Terminals;
        Complete(source);
        DragSessions.OnDropCompleted(source, new DropCompletedEventArgs());
        host.Scheduler.Drain();
        DragSessions.RunTerminal(session); // exactly once, whoever asks again
        host.Scheduler.Drain();
        Assert.Equal(["onEnd True manual=False active=0"], order);
        Assert.Equal(terminals + 1, DragSessions.Terminals);

        throwIt = true;
        Start(source);
        Complete(source);
        host.Scheduler.Drain();
        Assert.Equal(2, order.Count);
        Assert.IsType<InvalidOperationException>(Assert.Single(errors));
        Assert.Empty(DragSessions.Active);
        Assert.False(source.IsSet(HandlerProperties.DisconnectPolicyProperty));
        Assert.Empty(Interaction.StateOf(source)!.DragSessions ?? []);

        // Unmounted mid-session: the terminal releases the source, and no onEnd.
        order.Clear();
        throwIt = false;
        (host, source, handler, _) = Leased(e => order.Add("onEnd"));
        Assert.False(Start(source).Cancel);
        host.Render(VStack(VStack(), Label("other")));
        Complete(source);
        host.Scheduler.Drain();
        Assert.Empty(order);
        Assert.Null(handler.VirtualView);
    }

    [Fact]
    public void Inactivity_LogsOnce_AndRequestsCancellation_ButNeverReleasesTheLease()
    {
        var logged = new List<string>();
        DragSessions.Diagnostic = logged.Add;
        var (host, source, handler, _) = Leased();
        var start = Start(source);
        var (delay, check) = Assert.Single(_port.Delays);
        Assert.Equal(TimeSpan.FromSeconds(60), delay);

        // Activity at 15 s: the check at 60 s re-arms for the rest of the limit instead of logging.
        _port.Clock = TimeSpan.FromSeconds(15);
        Assert.Single(DragSessions.Active).LastActivity = _port.Clock;
        _port.Clock = TimeSpan.FromSeconds(60);
        check();
        Assert.Empty(logged);
        Assert.Equal(TimeSpan.FromSeconds(15), _port.Delays[^1].Delay);
        _port.Clock = TimeSpan.FromSeconds(75);
        _port.Delays[^1].Work();
        Assert.Single(logged);
        _port.Delays[^1].Work();
        Assert.Single(logged);
        Assert.Equal([source], _port.CancelRequests);
        host.Render(VStack(Label("other")));
        Assert.Same(source, handler.VirtualView);
        Assert.Equal(HandlerDisconnectPolicy.Manual, HandlerProperties.GetDisconnectPolicy(source));
        Assert.Single(DragSessions.Active);
        _ = start;
    }

    [Fact]
    public void ARenderInsideADragOrPanCallback_ChangesNoRecognizerWhileMauiEnumeratesThem_ThenAppliesAfterTheDispatch()
    {
        // MAUI raises DragOver, pans and taps from inside a foreach over the view's recognizers (Android's handlers).
        TestHost? host = null;
        var dropping = true;
        var panning = false;
        Element Tree() => VStack(
            Label("source").OnDragStart(() => new Card("x")),
            dropping
                ? Label("target").OnDragOver(_ => { dropping = false; host!.Render(Tree()); })
                : panning
                    ? Label("target").OnPan((PanGesture g) => { panning = false; host!.Render(Tree()); }).OnPointerEntered((_, _) => { })
                    : Label("target").OnPan((PanGesture g) => { panning = true; host!.Render(Tree()); }));
        host = Controls().Render(Tree());
        var (source, target) = Views(host);
        var start = Start(source);
        foreach (var recognizer in target.GestureRecognizers)
            if (recognizer is DropGestureRecognizer drop) drop.SendDragOver(new DragEventArgs(start.Data));
        Assert.Single(target.GestureRecognizers.OfType<DropGestureRecognizer>()); // still there inside the dispatch
        host.Scheduler.Drain();
        Assert.Empty(target.GestureRecognizers.OfType<DropGestureRecognizer>());
        var pan = One<PanGestureRecognizer>(target);

        // A pan callback whose render adds a recognizer.
        foreach (var recognizer in target.GestureRecognizers)
            if (recognizer is IPanGestureController controller)
            {
                controller.SendPanStarted(target, 1);
                controller.SendPan(target, 5, 0, 1);
            }
        Assert.Empty(target.GestureRecognizers.OfType<PointerGestureRecognizer>());
        Assert.True(panning);
        host.Scheduler.Drain();
        Assert.Same(pan, One<PanGestureRecognizer>(target));
        Assert.Single(target.GestureRecognizers.OfType<PointerGestureRecognizer>());
    }

    // ── Owners (OW1–OW3) ───────────────────────────────────────────────────

    private static readonly List<string> Calls = [];

    private static Element Row(string id) =>
        Label(id)
            .OnPan(g => Calls.Add($"{id} pan {g.Phase}"))
            .OnPinch(g => Calls.Add($"{id} pinch {g.Phase}"))
            .OnPointerMoved((_, _) => Calls.Add($"{id} moved"))
            .OnPointerReleased((_, _) => Calls.Add($"{id} released"))
            .OnDrop<LabelElement, Card>(c => Calls.Add($"{id} drop {c.Name}"));

    private static (TestHost Host, ContentView Cell, System.Collections.IList Items) Cells()
    {
        Calls.Clear();
        var host = Controls().Render(CollectionView(new[] { "A", "B" }, i => i, Row) with { ReuseItemTrees = true });
        var view = host.View<CollectionView>();
        var cell = (ContentView)view.ItemTemplate.CreateContent();
        var items = (System.Collections.IList)view.ItemsSource;
        cell.BindingContext = items[0];
        host.Scheduler.Drain();
        return (host, cell, items);
    }

    [Fact]
    public void TheOwner_Changes_WithARebind_ANewNativeOrHandler_ARetirement_AnUnmount()
    {
        var (host, cell, items) = Cells();
        var label = (MauiLabel)cell.Content;
        var node = Interaction.StateOf(label)!.Node;
        var before = InteractionOwner.Of(node, label);
        Assert.NotNull(before);
        Assert.Equal(before, InteractionOwner.Of(node, label));
        cell.BindingContext = items[1];
        host.Scheduler.Drain();
        Assert.Same(label, cell.Content);
        var rebound = InteractionOwner.Of(node, label);
        Assert.NotNull(rebound);
        Assert.NotEqual(before, rebound);
        label.Handler = new StubViewHandler();
        Assert.NotEqual(rebound, InteractionOwner.Of(node, label));
        cell.BindingContext = null;
        host.Scheduler.Drain();
        Assert.Null(InteractionOwner.Of(node, label));

        var direct = Direct().Render(VStack(Label("a").OnPinch(_ => { })));
        var controls = First(direct);
        var directNode = Interaction.StateOf(controls)!.Node;
        Assert.NotNull(InteractionOwner.Of(directNode, controls));
        direct.Render(VStack(Label("a")));
        Assert.Null(InteractionOwner.Of(directNode, controls));
        direct.Render(VStack());
        Assert.True(directNode.Unmounted);
    }

    [Fact]
    public void AModifierRecordCopy_CarriesTheNineInteractionFieldsAsOneReference_AndEqualityIsUnchanged()
    {
        // Spec 906 §3.8.7: a ViewModifiers copy (one per modifier call, on every element) was 544 bytes at 4d-3; 4e-1's
        // nine fields add one reference, not nine. A new field changes this number: update it deliberately.
        Action<object, PointerEventArgs> pressed = static (_, _) => { };
        var withInteraction = new ViewModifiers { Width = 1, OnPointerPressed = pressed };
        var before = GC.GetAllocatedBytesForCurrentThread();
        var copy = withInteraction with { Width = 2 };
        // 4e-2's four desktop fields add one more reference (spec 906 §7): 560. 4f-1's two mount hooks one more (spec 907 OM): 568.
        Assert.Equal(568, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Same(pressed, copy.OnPointerPressed);

        // Equality (and so the reconciler's skip) is the nine values', as it was with the fields inline.
        Assert.Equal(new ViewModifiers { Width = 1 }, new ViewModifiers { Width = 1, OnPointerPressed = null, Pinch = null });
        Assert.Equal(new ViewModifiers { Width = 1 }, withInteraction with { OnPointerPressed = null });
        Assert.False((withInteraction with { OnPointerPressed = null }).HasInteraction);
        Assert.Equal(withInteraction, new ViewModifiers { Width = 1, OnPointerPressed = pressed });
        Assert.NotEqual(withInteraction, new ViewModifiers { Width = 1, OnPointerPressed = static (_, _) => { } });
        Assert.NotEqual(withInteraction, withInteraction with { OnPointerMoved = pressed });
        Assert.Equal(withInteraction.GetHashCode(), new ViewModifiers { Width = 1, OnPointerPressed = pressed }.GetHashCode());
    }

    [Fact]
    public void AnUpdateOfViewsWithRecognizers_AllocatesNothingMoreThanTheSameUpdateWithout()
    {
        // Gate premise 8's per-row state: the gesture pass keeps its recognizers and allocates no closure per update.
        static Element Rows(double width, bool interactive) => VStack([.. Enumerable.Range(0, 50).Select(i =>
        {
            var label = Label($"row {i}").Width(width);
            return interactive
                ? label.OnPointerPressed(static (_, _) => { }).OnPan(static (PanGesture _) => { }).OnDragStart(() => i)
                    .OnDrop(static _ => { }).OnTap(static () => { })
                : (Element)label;
        })]);
        static long Update(bool interactive)
        {
            var host = Controls().Render(Rows(80, interactive));
            host.Render(Rows(81, interactive));
            var next = Rows(82, interactive);
            var before = GC.GetAllocatedBytesForCurrentThread();
            host.Render(next);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Update(true);
        Assert.Equal(Update(false), Update(true));
    }

    [Fact]
    public void ARecycledCell_RebindsWithoutNewSessionStateOrRecognizers()
    {
        // Gate premise 8's structural half: a rebind costs the owner's generation, nothing per interaction.
        var (host, cell, items) = Cells();
        var label = (MauiLabel)cell.Content;
        var state = Interaction.StateOf(label);
        var recognizers = label.GestureRecognizers.ToArray();
        for (var i = 0; i < 50; i++)
        {
            cell.BindingContext = items[i % 2 == 0 ? 1 : 0];
            host.Scheduler.Drain();
        }
        Assert.Same(state, Interaction.StateOf(label));
        Assert.Equal(recognizers, label.GestureRecognizers.ToArray());
        Assert.Null(state!.PanSession);
        Assert.Null(state.PinchSession);
        Assert.Null(state.PendingPan);
        Assert.Null(state.Visit);
        Assert.Equal(0, host.Scheduler.Pending);
    }

    [Fact]
    public void SequencesOpenAcrossARebind_DeliverNothingAfterwards_ToEitherElement()
    {
        var (host, cell, items) = Cells();
        var label = (MauiLabel)cell.Content;
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        var pinch = (IPinchGestureController)One<PinchGestureRecognizer>(label);
        var pointer = One<PointerGestureRecognizer>(label);
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 5, 0, 1);
        pinch.SendPinchStarted(label, Point.Zero);
        pinch.SendPinch(label, 1.1, Point.Zero);
        pointer.SendPointerPressed(label, _ => Point.Zero);
        pointer.SendPointerMoved(label, _ => Point.Zero);
        Assert.Equal(["A pan Changed", "A pinch Changed", "A moved"], Calls);

        cell.BindingContext = items[1];
        host.Scheduler.Drain();
        Calls.Clear();
        pan.SendPan(label, 9, 0, 1);
        pan.SendPanCompleted(label, 1);
        pinch.SendPinch(label, 1.2, Point.Zero);
        pinch.SendPinchEnded(label);
        pointer.SendPointerMoved(label, _ => Point.Zero);
        pointer.SendPointerReleased(label, _ => Point.Zero);
        Assert.Empty(Calls);

        // The next sequences belong to B.
        pan.SendPanStarted(label, 2);
        pan.SendPan(label, 5, 0, 2);
        pointer.SendPointerPressed(label, _ => Point.Zero);
        pointer.SendPointerReleased(label, _ => Point.Zero);
        Assert.Equal(["B pan Changed", "B released"], Calls);
    }

    [Fact]
    public void ADropTargetReboundMidVisit_RejectsEveryLaterOver_AndRefusesItsDrop()
    {
        var (host, cell, items) = Cells();
        var label = (MauiLabel)cell.Content;
        var package = new DataPackage();
        var session = new DragSession { Data = DragData.Typed(new Card("x")), Allowed = DragOperations.All };
        package.Properties[DragSessions.PackageKey] = session;
        var drop = One<DropGestureRecognizer>(label);
        var over = new DragEventArgs(package);
        drop.SendDragOver(over);
        Assert.Equal(DataPackageOperation.Copy, over.AcceptedOperation);

        cell.BindingContext = items[1];
        host.Scheduler.Drain();
        over = new DragEventArgs(package);
        drop.SendDragOver(over);
        Assert.Equal(DataPackageOperation.None, over.AcceptedOperation);
        var dropped = new DropEventArgs(package.View);
        drop.SendDrop(dropped);
        Assert.True(dropped.Handled);
        Assert.DoesNotContain(Calls, c => c.Contains("drop"));
        Assert.Equal(DragOperations.None, session.Committed);
    }

    // ── Review of #25 ──────────────────────────────────────────────────────

    [Fact]
    public void ADragMauiHasNoPackageFor_IsRefusedNatively_WithNoCallback_AndTheTargetIsHeldUntilItsLeave()
    {
        // H1: on Apple MAUI passes no package for a drag it didn't start (a file, another app, a text field's).
        var calls = new List<string>();
        var host = Controls().Render(VStack(Label("t").OnDragEnter(_ => calls.Add("enter")).OnDragOver(_ => calls.Add("over"))
            .OnDragLeave(_ => calls.Add("leave")).OnDrop(_ => calls.Add("drop"))));
        var target = First(host);
        var handler = new StubViewHandler();
        target.Handler = handler;
        var over = new DragEventArgs(null!);
        One<DropGestureRecognizer>(target).SendDragOver(over);
        One<DropGestureRecognizer>(target).SendDragOver(new DragEventArgs(null!));
        Assert.Equal(DataPackageOperation.None, over.AcceptedOperation);
        Assert.Equal(1, DragSessions.LeaseOf(target)?.Count); // MAUI's iOS delegate reads the handler on any session's exit
        One<DropGestureRecognizer>(target).SendDragLeave(new DragEventArgs(null!));
        host.Scheduler.Drain();
        Assert.Null(DragSessions.LeaseOf(target));
        var drop = new DropEventArgs(new DataPackage().View);
        One<DropGestureRecognizer>(target).SendDrop(drop);
        Assert.True(drop.Handled);
        Assert.Empty(calls);
    }

    [Fact]
    public void AnotherAppsDrag_IsRefused_AndAPlainMauiDragInProcess_IsStillText_AndAReactorDragStaysInProcess()
    {
        // In process only: Android marks a drag with no local state as another app's.
        var calls = new List<string>();
        var host = Controls().Render(VStack(Label("s").OnDragStart(() => new Card("x")),
            Label("t").OnDragEnter(a => calls.Add(a.Data.TryGetText(out var t) ? t : "-"))));
        var list = (IList<IView>)host.RootView!;
        var target = (MauiLabel)list[1];
        var foreign = new DataPackage { Text = "from another app" };
        _port.ForeignPackage = foreign;
        var over = new DragEventArgs(foreign);
        One<DropGestureRecognizer>(target).SendDragOver(over);
        Assert.Equal(DataPackageOperation.None, over.AcceptedOperation);
        Assert.Empty(calls);
        One<DropGestureRecognizer>(target).SendDragLeave(new DragEventArgs(foreign));
        One<DropGestureRecognizer>(target).SendDragOver(new DragEventArgs(new DataPackage { Text = "plain maui" }));
        Assert.Equal(["plain maui"], calls);
        Assert.False(Start((MauiLabel)list[0]).Cancel);
        Assert.Equal(1, _port.Restricted);
    }

    [Theory]
    [InlineData("canDrag clears")]
    [InlineData("getData clears")]
    [InlineData("getData unmounts")]
    public void ASourceItsOwnCallbackRendersAway_CancelsTheStart_AndLeavesNoSessionOrLease(string how)
    {
        // H2: CanDrag and GetData run before the session exists; a synchronous render inside them is revalidated.
        TestHost? host = null;
        var mode = "on";
        var payloads = 0;
        Element Tree() => VStack(mode switch
        {
            "on" => Label("s").OnDragStart(() =>
            {
                payloads++;
                if (how.StartsWith("getData", StringComparison.Ordinal))
                {
                    mode = how.EndsWith("clears", StringComparison.Ordinal) ? "cleared" : "gone";
                    host!.Render(Tree());
                }
                return new Card("x");
            }).DraggableWhen(() =>
            {
                if (how.StartsWith("canDrag", StringComparison.Ordinal))
                {
                    mode = "cleared";
                    host!.Render(Tree());
                }
                return true;
            }),
            "cleared" => Label("s"),
            _ => null,
        }, Label("other"));
        host = Controls().Render(Tree());
        var source = First(host);
        var start = Start(source);
        Assert.True(start.Cancel);
        Assert.Equal(how.StartsWith("canDrag", StringComparison.Ordinal) ? 0 : 1, payloads); // no GetData of a source gone
        Assert.Empty(DragSessions.Active);
        Assert.Null(DragSessions.LeaseOf(source));
        Assert.False(start.Data.Properties.ContainsKey(DragSessions.PackageKey));
        host.Scheduler.Drain();
        Assert.Empty(Interaction.StateOf(source)!.DragSessions ?? []);
        if (how.EndsWith("clears", StringComparison.Ordinal)) Assert.Empty(source.GestureRecognizers.OfType<DragGestureRecognizer>());
        else Assert.False(source.IsSet(HandlerProperties.DisconnectPolicyProperty)); // released as any removed view
    }

    [Theory]
    [InlineData("leave")]
    [InlineData("the platform's end")]
    public void ARejectedVisitByAPlainMauiDrag_HoldsTheUnmountedTarget_UntilTheNativeEnd_ThenReleasesIt(string end)
    {
        // H3: no Reactor session ends this visit; only the platform's own end may release the target.
        var show = true;
        Element Tree() => VStack(show ? Label("t").OnDragOver(a => a.AcceptedOperation = DragOperations.None) : null, Label("other"));
        var host = Controls().Render(Tree());
        var target = First(host);
        var handler = new StubViewHandler();
        target.Handler = handler;
        var package = new DataPackage { Text = "plain maui" };
        var over = new DragEventArgs(package);
        One<DropGestureRecognizer>(target).SendDragOver(over);
        Assert.Equal(DataPackageOperation.None, over.AcceptedOperation);
        show = false;
        host.Render(Tree());
        host.Scheduler.Drain();
        Assert.Same(target, handler.VirtualView);
        Assert.Equal(HandlerDisconnectPolicy.Manual, HandlerProperties.GetDisconnectPolicy(target));
        var observed = _port.VisitEnds.Single(v => v.Target == target);
        if (end == "leave") One<DropGestureRecognizer>(target).SendDragLeave(new DragEventArgs(package));
        else observed.Ended();
        Assert.Same(target, handler.VirtualView); // deferred past the platform's dispatch
        host.Scheduler.Drain();
        Assert.Null(handler.VirtualView);
        Assert.False(target.IsSet(HandlerProperties.DisconnectPolicyProperty));
        Assert.Null(DragSessions.LeaseOf(target));
        Assert.True(_port.VisitEnds.Single(v => v.Target == target).Disposed);
    }

    [Fact]
    public void ApplesWindowEnd_ReleasesOnlyTheRejectedVisitsOfItsOwnDrag_AfterItsDispatch()
    {
        // V4 (Apple's shape): MAUI forwards no end for a drop the target rejected; the window observer's end, by the
        // drop session or the drag it carries, releases that drag's visits only, deferred past UIKit's dispatch.
        _port.NativeEnds = true;
        var show = true;
        Element Tree() => VStack(show ? Label("t1").OnDragOver(a => a.AcceptedOperation = DragOperations.None) : null,
            show ? Label("t2").OnDragOver(a => a.AcceptedOperation = DragOperations.None) : null, Label("other"));
        var host = Controls().Render(Tree());
        var stack = (VerticalStackLayout)host.RootView!;
        var t1 = (MauiLabel)stack[0];
        var t2 = (MauiLabel)stack[1];
        var h1 = new StubViewHandler();
        var h2 = new StubViewHandler();
        t1.Handler = h1;
        t2.Handler = h2;
        (_port.VisitDropKey, _port.VisitDragKey) = ("drop 1", "drag 1");
        One<DropGestureRecognizer>(t1).SendDragOver(new DragEventArgs(new DataPackage { Text = "one" }));
        (_port.VisitDropKey, _port.VisitDragKey) = ("drop 2", "drag 2");
        One<DropGestureRecognizer>(t2).SendDragOver(new DragEventArgs(new DataPackage { Text = "two" }));
        show = false;
        host.Render(Tree());
        host.Scheduler.Drain();
        Assert.Same(t1, h1.VirtualView);
        Assert.Same(t2, h2.VirtualView);
        Assert.Equal(2, NativeDragEnds.Waiting);

        NativeDragEnds.End("drop 2", "drag 2");
        Assert.Same(t2, h2.VirtualView); // inside UIKit's dispatch: nothing released yet
        Assert.NotNull(DragSessions.LeaseOf(t2));
        host.Scheduler.Drain();
        Assert.Null(h2.VirtualView);
        Assert.Null(DragSessions.LeaseOf(t2));
        Assert.Same(t1, h1.VirtualView); // another drag's visit stays held
        Assert.NotNull(DragSessions.LeaseOf(t1));

        NativeDragEnds.End("another window's drop", "drag 1"); // the drag it carries names it too
        host.Scheduler.Drain();
        Assert.Null(h1.VirtualView);
        Assert.False(t1.IsSet(HandlerProperties.DisconnectPolicyProperty));
        Assert.Equal(0, NativeDragEnds.Waiting);
    }

    [Fact]
    public void MauisPanShape_IsOwnedLikeWinUIs_ASequenceAcrossARebindReachesNeither_AndTheNextReachesB()
    {
        // H4: the legacy shape was invoked before the owner check.
        var calls = new List<string>();
        var host = Controls().Render(CollectionView(new[] { "A", "B" }, i => i,
            id => Label(id).OnPan((PanUpdatedEventArgs e) => calls.Add($"{id} {e.StatusType}"))) with { ReuseItemTrees = true });
        var view = host.View<CollectionView>();
        var cell = (ContentView)view.ItemTemplate.CreateContent();
        var items = (System.Collections.IList)view.ItemsSource;
        cell.BindingContext = items[0];
        host.Scheduler.Drain();
        var label = (MauiLabel)cell.Content;
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 5, 0, 1);
        Assert.Equal(["A Started", "A Running"], calls);
        cell.BindingContext = items[1];
        host.Scheduler.Drain();
        calls.Clear();
        pan.SendPan(label, 9, 0, 1);
        pan.SendPanCompleted(label, 1);
        Assert.Empty(calls);
        pan.SendPanStarted(label, 2);
        pan.SendPan(label, 3, 0, 2);
        pan.SendPanCompleted(label, 2);
        Assert.Equal(["B Started", "B Running", "B Completed"], calls);
    }

    [Fact]
    public void AHoverAcrossARebind_ReachesNeitherElement_AndTheNextHoverIsB()
    {
        // PT5: a hover sequence belongs to the owner it entered under.
        var calls = new List<string>();
        var host = Controls().Render(CollectionView(new[] { "A", "B" }, i => i,
            id => Label(id).OnPointerEntered((_, _) => calls.Add($"{id} entered")).OnPointerMoved((_, _) => calls.Add($"{id} moved"))
                .OnPointerExited((_, _) => calls.Add($"{id} exited"))) with { ReuseItemTrees = true });
        var view = host.View<CollectionView>();
        var cell = (ContentView)view.ItemTemplate.CreateContent();
        var items = (System.Collections.IList)view.ItemsSource;
        cell.BindingContext = items[0];
        host.Scheduler.Drain();
        var label = (MauiLabel)cell.Content;
        var pointer = One<PointerGestureRecognizer>(label);
        pointer.SendPointerEntered(label, _ => Point.Zero);
        cell.BindingContext = items[1];
        host.Scheduler.Drain();
        pointer.SendPointerMoved(label, _ => Point.Zero);
        pointer.SendPointerExited(label, _ => Point.Zero);
        Assert.Equal(["A entered"], calls);
        pointer.SendPointerEntered(label, _ => Point.Zero);
        pointer.SendPointerMoved(label, _ => Point.Zero);
        Assert.Equal(["A entered", "B entered", "B moved"], calls);
    }

    [Fact]
    public void AWindowsMousePressThatLeavesAndReentersAcrossARebind_StaysAsPressOwners_UntilItsButtonIsUp()
    {
        // WI3 (Recycle on Windows): the pressed mouse leaves the cell, the cell is rebound, the mouse re-enters it; WinUI
        // raises Exited and Entered while the button is down, and the press, not the hover, owns those moves.
        var calls = new List<string>();
        var host = Controls().Render(CollectionView(new[] { "A", "B" }, i => i,
            id => Label(id).OnPointerPressed((_, _) => calls.Add($"{id} pressed")).OnPointerMoved((_, _) => calls.Add($"{id} moved"))
                .OnPointerReleased((_, _) => calls.Add($"{id} released"))) with { ReuseItemTrees = true });
        var view = host.View<CollectionView>();
        var cell = (ContentView)view.ItemTemplate.CreateContent();
        var items = (System.Collections.IList)view.ItemsSource;
        cell.BindingContext = items[0];
        host.Scheduler.Drain();
        var label = (MauiLabel)cell.Content;
        var pointer = One<PointerGestureRecognizer>(label);
        _port.Buttons = true;
        pointer.SendPointerEntered(label, _ => Point.Zero);
        pointer.SendPointerPressed(label, _ => Point.Zero);
        pointer.SendPointerExited(label, _ => Point.Zero);
        cell.BindingContext = items[1];
        host.Scheduler.Drain();
        pointer.SendPointerEntered(label, _ => Point.Zero);
        pointer.SendPointerMoved(label, _ => Point.Zero);
        pointer.SendPointerReleased(label, _ => Point.Zero);
        Assert.Equal(["A pressed"], calls);

        // A press released outside the view: the next move with no button down is B's hover.
        pointer.SendPointerPressed(label, _ => Point.Zero);
        pointer.SendPointerExited(label, _ => Point.Zero);
        cell.BindingContext = items[0];
        host.Scheduler.Drain();
        _port.Buttons = false;
        pointer.SendPointerEntered(label, _ => Point.Zero);
        pointer.SendPointerMoved(label, _ => Point.Zero);
        Assert.Equal(["A pressed", "B pressed", "A moved"], calls);

        // Where the event doesn't tell (Apple, Android), an exit ends the press as before.
        _port.Buttons = null;
        calls.Clear();
        pointer.SendPointerPressed(label, _ => Point.Zero);
        pointer.SendPointerExited(label, _ => Point.Zero);
        cell.BindingContext = items[1];
        host.Scheduler.Drain();
        pointer.SendPointerEntered(label, _ => Point.Zero);
        pointer.SendPointerMoved(label, _ => Point.Zero);
        Assert.Equal(["A pressed", "B moved"], calls);
    }

    [Fact]
    public void ASourcesHandlerOrContainerChangingMidSession_KeepsItsOnEnd()
    {
        // A drag outlives a container change of its view (a shadow added mid-drag): onEnd follows the element.
        var ended = new List<DragEndContext>();
        var (host, source, _, _) = Leased(e => ended.Add(e));
        Start(source);
        source.Handler = new StubViewHandler();
        Complete(source);
        host.Scheduler.Drain();
        Assert.Single(ended);
    }

    [Fact]
    public void ASecondLiftWhileTheFirstDragIsLive_IsCancelled_AndTheFirstEndsByItsOwnCompletion()
    {
        // S1: one live drag per source. UIKit's multi-touch second lift is refused at its start; the first is untouched
        // (its end isn't synthesized) and ends by its own completion; then the source can be dragged again.
        var ended = new List<DragEndContext>();
        var (host, source, handler, _) = Leased(e => ended.Add(e));
        _port.StartKey = "first";
        var first = Start(source);
        _port.StartKey = "second";
        var second = Start(source);
        Assert.False(first.Cancel);
        Assert.Equal(1, _port.Refused); // refused natively (Apple: no drag items), MAUI's start not cancelled…
        Assert.False(second.Cancel);    // …so its recognizer still reports the first drag's completion
        Assert.False(second.Data.Properties.ContainsKey(DragSessions.PackageKey));
        var live = Assert.Single(DragSessions.Active);
        Assert.Equal("first", live.NativeKey);
        Assert.False(live.Terminated);
        Assert.Equal(1, DragSessions.LeaseOf(source)?.Count);

        _port.EndKey = "second"; // a completion naming another drag latches nothing
        DragSessions.OnDropCompleted(source, new DropCompletedEventArgs());
        host.Scheduler.Drain();
        Assert.Empty(ended);
        _port.EndKey = "first";
        Complete(source);
        host.Scheduler.Drain();
        Assert.Equal([new DragEndContext(DragOperations.None, true)], ended);
        Assert.Empty(DragSessions.Active);
        Assert.Null(DragSessions.LeaseOf(source));

        _port.StartKey = "third";
        Assert.False(Start(source).Cancel); // the source is free again
        Assert.Same(source, handler.VirtualView);
    }

    [Fact]
    public void ATargetWithALiveVisit_RefusesAnotherDrag_AndTheFirstDragsDropLands_LeavingTheOtherUntouched()
    {
        // S1: Over(A), Over(B), Drop(A) lands A; B is refused with no callback and never touches A's visit; B's drop
        // after A's visit ended starts nothing either (it never had a visit).
        var calls = new List<string>();
        var host = Controls().Render(VStack(
            Label("a").OnDragStart(() => new Card("A")),
            Label("b").OnDragStart(() => new Card("B")),
            Label("t").OnDragEnter(a => calls.Add($"enter {Payload(a)}")).OnDragOver(a => calls.Add($"over {Payload(a)}"))
                .OnDrop(a => calls.Add($"drop {Payload(a)}"))));
        static string Payload(DragTargetArgs a) => a.Data.TryGetTypedPayload<Card>(out var c) ? c.Name : "?";
        var stack = (VerticalStackLayout)host.RootView!;
        var (a, b, target) = ((MauiLabel)stack[0], (MauiLabel)stack[1], (MauiLabel)stack[2]);
        var startA = Start(a);
        var startB = Start(b);
        var drop = One<DropGestureRecognizer>(target);
        drop.SendDragOver(new DragEventArgs(startA.Data));
        var overB = new DragEventArgs(startB.Data);
        drop.SendDragOver(overB);
        Assert.Equal(DataPackageOperation.None, overB.AcceptedOperation);
        Assert.Equal(["enter A", "over A"], calls);
        Assert.Same(startA.Data.Properties[DragSessions.PackageKey], Interaction.StateOf(target)!.Visit?.Session);

        drop.SendDrop(new DropEventArgs(startB.Data.View)); // B's drop while A's visit is live: nothing
        Assert.Equal(["enter A", "over A"], calls);
        Assert.NotNull(Interaction.StateOf(target)!.Visit);
        drop.SendDrop(new DropEventArgs(startA.Data.View));
        Assert.Equal(["enter A", "over A", "drop A"], calls);
        Assert.Null(Interaction.StateOf(target)!.Visit);
        var sessionA = (DragSession)startA.Data.Properties[DragSessions.PackageKey];
        Assert.NotEqual(DragOperations.None, sessionA.Committed);
        Assert.Equal(DragOperations.None, ((DragSession)startB.Data.Properties[DragSessions.PackageKey]).Committed);
    }

    [Theory]
    [InlineData("canDrag")]
    [InlineData("getData")]
    public void ACellReboundByItsOwnDragCallback_CancelsTheStart_AndNoOnEndReachesEitherItem(string where)
    {
        // V1: the owner is compared with the one captured before the callback, not only checked to exist.
        var ended = new List<string>();
        TestHost? host = null;
        ContentView? cell = null;
        System.Collections.IList? items = null;
        var rebound = false;
        void Rebind(string at)
        {
            if (where != at || rebound) return;
            rebound = true;
            cell!.BindingContext = items![1];
            host!.Scheduler.Drain();
        }
        host = Controls().Render(CollectionView(new[] { "A", "B" }, i => i, id => Label(id)
            .OnDragStart(() => { Rebind("getData"); return new Card(id); }, onEnd: e => ended.Add($"{id} {e.WasCancelled}"))
            .DraggableWhen(() => { Rebind("canDrag"); return true; })) with { ReuseItemTrees = true });
        var view = host.View<CollectionView>();
        cell = (ContentView)view.ItemTemplate.CreateContent();
        items = (System.Collections.IList)view.ItemsSource;
        cell.BindingContext = items[0];
        host.Scheduler.Drain();
        var label = (MauiLabel)cell.Content;
        var start = Start(label);
        Assert.True(rebound);
        Assert.True(start.Cancel);
        Assert.Empty(DragSessions.Active);
        Assert.Null(DragSessions.LeaseOf(label));
        Complete(label);
        host.Scheduler.Drain();
        Assert.Empty(ended);
    }

    [Theory]
    [InlineData("text")]
    [InlineData("custom")]
    public void AThrowingTextProvider_CancelsTheStart_ReportsTheError_AndPublishesNothing(string which)
    {
        // V2: every user-supplied value is resolved inside the start's guarded preparation, before anything is published.
        var (host, source, handler, _) = Leased();
        var payload = which == "text"
            ? new DragData().WithText(() => throw new InvalidOperationException("text"))
            : new DragData().WithCustomFormat("x-card", () => throw new InvalidOperationException("text"));
        host.Render(VStack(VStack(Label("source").OnDragStart(() => payload)), Label("other")));
        var errors = new List<Exception>();
        host.Root.UnhandledException += errors.Add;
        var start = Start(source);
        Assert.True(start.Cancel);
        Assert.Empty(DragSessions.Active);
        Assert.Null(DragSessions.LeaseOf(source));
        Assert.False(start.Data.Properties.ContainsKey(DragSessions.PackageKey));
        Assert.False(source.IsSet(HandlerProperties.DisconnectPolicyProperty));
        Assert.Equal(0, _port.Restricted);
        host.Scheduler.Drain();
        Assert.Equal("text", Assert.IsType<InvalidOperationException>(Assert.Single(errors)).Message);
        Assert.Same(source, handler.VirtualView);
    }

    [Fact]
    public void ATapReplacedInOneCallback_KeepsTheRecord_AndItsRemovalRestoresTheNativesFocusability()
    {
        // V7: the old tap's queued removal mustn't reset the record the new tap took over.
        var host = Controls().Render(VStack(Label("a")));
        var label = First(host);
        _port.Focusable[label] = false;
        var replace = false;
        Element Tree(bool tap) => VStack(Label("a").OnPan((PanGesture _) =>
        {
            if (!replace) return;
            replace = false;
            host!.Render(Tree(tap: false)); // the tap cleared…
            host.Render(Tree(tap: true));   // …and a new one added, in one callback
        }).OnTap(tap ? () => { } : null!));
        host.Render(Tree(tap: true));
        var oldTap = One<TapGestureRecognizer>(label);
        _port.Focusable[label] = true; // MAUI made it focusable for the tap
        replace = true;
        var pan = (IPanGestureController)One<PanGestureRecognizer>(label);
        pan.SendPanStarted(label, 1);
        pan.SendPan(label, 5, 0, 1);
        host.Scheduler.Drain();
        Assert.NotSame(oldTap, One<TapGestureRecognizer>(label));
        _port.Focusable[label] = true; // MAUI's write for the new tap
        host.Render(VStack(Label("a").OnPan((PanGesture _) => { })));
        host.Scheduler.Drain();
        Assert.False(_port.Focusable[label]);
    }

    [Fact]
    public void ASourceInADirectLayoutRemovedMidSession_IsDisconnectedAtTheTerminal()
    {
        // The release of a direct layout doesn't reach a Controls child through MAUI's tree: the node says it went.
        var host = Direct().Render(VStack(VStack(Label("s").OnDragStart(() => new Card("x"))), Label("other")));
        var inner = (IList<IView>)((IList<IView>)host.RootView!)[0];
        var source = (MauiLabel)inner[0];
        var handler = new StubViewHandler();
        source.Handler = handler;
        Start(source);
        host.Render(VStack(Label("other")));
        Assert.Same(source, handler.VirtualView);
        Complete(source);
        host.Scheduler.Drain();
        Assert.Null(handler.VirtualView);
        Assert.False(source.IsSet(HandlerProperties.DisconnectPolicyProperty));
    }

    [Fact]
    public async Task DragData_ResolvesProviders_AndItsAsyncReadsMatchTheSyncOnes()
    {
        var token = TestContext.Current.CancellationToken;
        var calls = 0;
        var data = new DragData().WithText(() => $"t{++calls}").WithCustomFormat("app/x", () => (object)42);
        Assert.True(data.HasFormat(DragData.TextFormatId));
        Assert.Equal(0, calls);
        Assert.True(data.TryGetText(out var text));
        Assert.Equal("t1", text);
        Assert.Equal("t2", await data.GetTextAsync(token));
        Assert.Equal(42, await data.GetCustomFormatAsync<int>("app/x", token));
        Assert.Null(await data.GetCustomFormatAsync<string>("app/missing", token));
        Assert.Null(await new DragData().GetTextAsync(token));
    }

    // ── Android focusability (§3.3.6) ──────────────────────────────────────

    [Fact]
    public void TheNativesFocusability_IsRecordedBeforeTheTap_AndRestoredWhenTheTapGoes_WhateverElseStays()
    {
        var host = Controls().Render(VStack(Label("a")));
        var label = First(host);
        _port.Focusable[label] = false;
        host.Render(VStack(Label("a").OnTap(() => { }).OnPointerEntered((_, _) => { })));
        _port.Focusable[label] = true; // MAUI makes it focusable for the tap and never restores it
        host.Render(VStack(Label("a").OnPointerEntered((_, _) => { })));
        Assert.False(_port.Focusable[label]); // the tap went: restored, though the pointer stays
        _port.Focusable[label] = true;
        host.Render(VStack(Label("a")));
        Assert.True(_port.Focusable[label]); // only the tap is MAUI's focusable recognizer: nothing else writes it
    }

    [Fact]
    public void ATapOnAViewWithNoNative_WaitsForItsBirth_RecordsItsOwnFocusability_ThenAddsTheTap()
    {
        _port.WaitsForNativeBirth = true;
        var tapped = 0;
        var host = Controls().Render(VStack(Label("a").OnTap(() => tapped++)));
        var label = First(host);
        Assert.Empty(label.GestureRecognizers.OfType<TapGestureRecognizer>());
        _port.Births[label](false); // the native is born, MAUI's manager set up with no tap: its own value
        var tap = Assert.Single(label.GestureRecognizers.OfType<TapGestureRecognizer>());
        tap.SendTapped(label);
        Assert.Equal(1, tapped);
        _port.Focusable[label] = true; // MAUI's tap made it focusable
        host.Render(VStack(Label("a")));
        Assert.False(_port.Focusable[label]);
        Assert.Empty(label.GestureRecognizers.OfType<TapGestureRecognizer>());
    }

    [Fact]
    public void ATapRemovedBeforeItsNativesBirth_DisposesItsWatcher_AndALateBirthRecordsNothing()
    {
        // S7: the record (and its watcher) is the tap's before the watcher is installed.
        _port.WaitsForNativeBirth = true;
        var host = Controls().Render(VStack(Label("a").OnTap(() => { })));
        var label = First(host);
        var born = _port.Births[label];
        host.Render(VStack(Label("a")));
        host.Scheduler.Drain();
        Assert.False(_port.Births.ContainsKey(label)); // the watcher went with the tap
        born(true); // a birth the disposed watcher would have reported
        var state = Interaction.StateOf(label)!;
        Assert.False(state.FocusableRecorded);
        Assert.Null(state.FocusableFor);
        Assert.Empty(label.GestureRecognizers.OfType<TapGestureRecognizer>());
        Assert.False(_port.Focusable.ContainsKey(label)); // nothing written back for a tap that was never added
    }

    // ── Verification round 2 (S2, S3, S5, S6) ──────────────────────────────

    private sealed class FakeNative;

    [Theory]
    [InlineData("its exit")]
    [InlineData("the window's end")]
    [InlineData("its terminal")]
    public void ABusyTargetHoldsItsNative_ForADragItRefused_UntilThatDragsOwnEnd_AfterItsVisitEndedAndItWasUnmounted(string end)
    {
        // R1: A's visit is the one with callbacks; B, refused meanwhile, gets no visit but UIKit still calls MAUI's delegate
        // for it, which reads the target's handler on B's exit. The target stays leased for B until B's own end.
        _port.NativeEnds = true;
        var show = true;
        var calls = new List<string>();
        Element Tree() => VStack(Label("a").OnDragStart(() => new Card("A")), Label("b").OnDragStart(() => new Card("B")),
            show ? Label("t").OnDragOver(_ => calls.Add("over")).OnDrop(_ => calls.Add("drop")) : null);
        var host = Controls().Render(Tree());
        var stack = (VerticalStackLayout)host.RootView!;
        var (a, b, target) = ((MauiLabel)stack[0], (MauiLabel)stack[1], (MauiLabel)stack[2]);
        var handler = new StubViewHandler();
        target.Handler = handler;
        var startA = Start(a);
        var startB = Start(b);
        var drop = One<DropGestureRecognizer>(target);
        var keyA = new NativeIdentity(new FakeNative(), 1);
        var keyB = new NativeIdentity(new FakeNative(), 2);
        (_port.VisitDropKey, _port.VisitDragKey) = (keyA, null);
        drop.SendDragOver(new DragEventArgs(startA.Data));
        (_port.VisitDropKey, _port.VisitDragKey) = (keyB, null);
        var overB = new DragEventArgs(startB.Data);
        drop.SendDragOver(overB);
        drop.SendDragOver(new DragEventArgs(startB.Data)); // B again: one hold, however many updates
        Assert.Equal(DataPackageOperation.None, overB.AcceptedOperation);
        Assert.Equal(["over"], calls);
        Assert.Equal(2, DragSessions.LeaseOf(target)?.Count);

        drop.SendDragLeave(new DragEventArgs(startA.Data)); // A's visit ends
        host.Scheduler.Drain();
        Assert.Null(Interaction.StateOf(target)!.Visit);
        show = false;
        host.Render(Tree()); // the target unmounted while UIKit still has B over it
        host.Scheduler.Drain();
        Assert.Same(target, handler.VirtualView);
        Assert.Equal(HandlerDisconnectPolicy.Manual, HandlerProperties.GetDisconnectPolicy(target));

        switch (end)
        {
            case "its exit": drop.SendDragLeave(new DragEventArgs(startB.Data)); break;
            case "the window's end": NativeDragEnds.End(keyB, null); break;
            default: _port.EndKey = null; Complete(b); break;
        }
        Assert.Same(target, handler.VirtualView); // after the platform's dispatch
        host.Scheduler.Drain();
        Assert.Null(handler.VirtualView);
        Assert.False(target.IsSet(HandlerProperties.DisconnectPolicyProperty));
        Assert.Null(DragSessions.LeaseOf(target));
        Assert.Empty(Interaction.StateOf(target)!.Holds ?? []);

        // Idempotent: B's other ends after the release change nothing.
        drop.SendDragLeave(new DragEventArgs(startB.Data));
        NativeDragEnds.End(keyB, null);
        host.Scheduler.Drain();
        Assert.Null(DragSessions.LeaseOf(target));
        Assert.Equal(["over"], calls);
    }

    [Fact]
    public void ARefusedDragReEnteringBeforeItsHoldsCleanup_GetsAFreshHold_ThatLastsUntilItsNextExit()
    {
        // Final review: Over(A), Over(B), Leave(B), Over(B) before the queued cleanup runs. The exit retires that hold
        // now; the cleanup releases that instance only, so B's re-entry holds the target again.
        var show = true;
        Element Tree() => VStack(Label("a").OnDragStart(() => new Card("A")), Label("b").OnDragStart(() => new Card("B")),
            show ? Label("t").OnDrop(_ => { }) : null);
        var host = Controls().Render(Tree());
        var stack = (VerticalStackLayout)host.RootView!;
        var (a, b, target) = ((MauiLabel)stack[0], (MauiLabel)stack[1], (MauiLabel)stack[2]);
        var handler = new StubViewHandler();
        target.Handler = handler;
        var startA = Start(a);
        var startB = Start(b);
        var drop = One<DropGestureRecognizer>(target);
        drop.SendDragOver(new DragEventArgs(startA.Data));
        drop.SendDragOver(new DragEventArgs(startB.Data));
        drop.SendDragLeave(new DragEventArgs(startB.Data));
        drop.SendDragOver(new DragEventArgs(startB.Data)); // back over before the cleanup ran
        host.Scheduler.Drain();
        Assert.Equal(2, DragSessions.LeaseOf(target)?.Count); // A's visit and B's fresh hold
        Assert.Single(Interaction.StateOf(target)!.Holds!);

        drop.SendDragLeave(new DragEventArgs(startA.Data));
        host.Scheduler.Drain();
        show = false;
        host.Render(Tree());
        host.Scheduler.Drain();
        Assert.Same(target, handler.VirtualView); // B hovers again: still held
        Assert.Equal(HandlerDisconnectPolicy.Manual, HandlerProperties.GetDisconnectPolicy(target));
        drop.SendDragLeave(new DragEventArgs(startB.Data));
        host.Scheduler.Drain();
        Assert.Null(handler.VirtualView);
        Assert.Null(DragSessions.LeaseOf(target));
    }

    [Fact]
    public void AVisitReEnteringBeforeItsReleaseRuns_IsHeldAgain_UntilItsNextExit()
    {
        // The same pattern for a visit: Leave(A), Over(A) before the deferred release; the release lets go of the ended
        // visit's own hold, not the new visit's.
        var show = true;
        Element Tree() => VStack(Label("a").OnDragStart(() => new Card("A")), show ? Label("t").OnDrop(_ => { }) : null);
        var host = Controls().Render(Tree());
        var stack = (VerticalStackLayout)host.RootView!;
        var (a, target) = ((MauiLabel)stack[0], (MauiLabel)stack[1]);
        var handler = new StubViewHandler();
        target.Handler = handler;
        var startA = Start(a);
        var drop = One<DropGestureRecognizer>(target);
        drop.SendDragOver(new DragEventArgs(startA.Data));
        drop.SendDragLeave(new DragEventArgs(startA.Data));
        drop.SendDragOver(new DragEventArgs(startA.Data));
        host.Scheduler.Drain();
        Assert.NotNull(Interaction.StateOf(target)!.Visit);
        Assert.Equal(1, DragSessions.LeaseOf(target)?.Count);
        show = false;
        host.Render(Tree());
        host.Scheduler.Drain();
        Assert.Same(target, handler.VirtualView);
        drop.SendDragLeave(new DragEventArgs(startA.Data));
        host.Scheduler.Drain();
        Assert.Null(handler.VirtualView);
        Assert.Null(DragSessions.LeaseOf(target));
    }

    [Fact]
    public void ANativeIdentity_MatchesOnlyItsOwnObject_NotAnotherAtTheSameHandle_AndIsDroppedAtTheTerminal()
    {
        // S2: identities hold the native object and compare by it, never by the handle (which the platform reuses once
        // the object is freed); a session's identity is let go at its terminal.
        _port.NativeEnds = true;
        var ended = new List<DragEndContext>();
        var (host, source, _, _) = Leased(ended.Add);
        var first = new FakeNative();
        _port.StartKey = new NativeIdentity(first, 0x42);
        Start(source);
        var session = Assert.Single(DragSessions.Active);
        _port.EndKey = new NativeIdentity(new FakeNative(), 0x42); // another object at the same address
        DragSessions.OnDropCompleted(source, new DropCompletedEventArgs());
        host.Scheduler.Drain();
        Assert.Empty(ended);
        Assert.False(session.Terminated);

        var target = (MauiLabel)((VerticalStackLayout)host.RootView!)[1];
        host.Render(VStack(VStack(Label("source").OnDragStart(() => new Card("x"), onEnd: ended.Add)), Label("other").OnDragOver(a => a.AcceptedOperation = DragOperations.None)));
        (_port.VisitDropKey, _port.VisitDragKey) = (new NativeIdentity(new FakeNative(), 0x77), null);
        var visitKey = (NativeIdentity)_port.VisitDropKey!;
        One<DropGestureRecognizer>(target).SendDragOver(new DragEventArgs(new DataPackage { Text = "plain" }));
        NativeDragEnds.End(new NativeIdentity(new FakeNative(), 0x77), null); // same handle, another object
        host.Scheduler.Drain();
        Assert.NotNull(Interaction.StateOf(target)!.Visit);
        NativeDragEnds.End(new NativeIdentity(visitKey.Native, 0x77), null);
        host.Scheduler.Drain();
        Assert.Null(Interaction.StateOf(target)!.Visit);

        _port.EndKey = new NativeIdentity(first, 0x42);
        Complete(source);
        host.Scheduler.Drain();
        Assert.Single(ended);
        Assert.Null(session.NativeKey);
    }

    [Fact]
    public void AHandlerReplacedByTheSourcesOwnGetData_CancelsTheStart()
    {
        // S3: before the session is published the start is the native's too: the full owner, handler included.
        var replace = false;
        MauiLabel? source = null;
        var host = Controls().Render(VStack(Label("s").OnDragStart(() =>
        {
            if (replace) source!.Handler = new StubViewHandler();
            return new Card("x");
        }), Label("other")));
        source = First(host);
        source.Handler = new StubViewHandler();
        var control = Start(source);
        Assert.False(control.Cancel); // positive control: the same start, no replacement
        Complete(source);
        host.Scheduler.Drain();

        replace = true;
        var start = Start(source);
        Assert.True(start.Cancel);
        Assert.Empty(DragSessions.Active);
        Assert.Null(DragSessions.LeaseOf(source));
        Assert.False(start.Data.Properties.ContainsKey(DragSessions.PackageKey));
    }

    [Fact]
    public void AReactorSessionsVisit_EndsAtTheWindowsEndOfItsDrag_WhileTheSessionRuns_AndLeavesItsList()
    {
        // S5: a Reactor-backed visit registers for the platform's end of its drag too, independently of its source; an
        // ended visit (that end, or a leave) leaves the session's list.
        _port.NativeEnds = true;
        var host = Controls().Render(VStack(Label("s").OnDragStart(() => new Card("x")), Label("t").OnDrop(_ => { }), Label("u").OnDrop(_ => { })));
        var stack = (VerticalStackLayout)host.RootView!;
        var (source, t, u) = ((MauiLabel)stack[0], (MauiLabel)stack[1], (MauiLabel)stack[2]);
        var start = Start(source);
        var session = (DragSession)start.Data.Properties[DragSessions.PackageKey];
        var key = new NativeIdentity(new FakeNative(), 1);
        (_port.VisitDropKey, _port.VisitDragKey) = (key, null);
        One<DropGestureRecognizer>(t).SendDragOver(new DragEventArgs(start.Data));
        Assert.NotNull(DragSessions.LeaseOf(t));
        NativeDragEnds.End(key, null);
        host.Scheduler.Drain();
        Assert.Null(Interaction.StateOf(t)!.Visit);
        Assert.Null(DragSessions.LeaseOf(t));
        Assert.DoesNotContain(Interaction.StateOf(t)!, session.Visited);
        Assert.Same(session, Assert.Single(DragSessions.Active)); // the source's session is the platform's to end

        One<DropGestureRecognizer>(u).SendDragOver(new DragEventArgs(start.Data));
        Assert.Contains(Interaction.StateOf(u)!, session.Visited);
        One<DropGestureRecognizer>(u).SendDragLeave(new DragEventArgs(start.Data));
        Assert.Empty(session.Visited);
    }

    [Fact]
    public void TheEndOfDragObserver_IsEnsuredOnTheViewsCurrentWindow_AtApply_AtTheStart_AndAtAVisit()
    {
        // S6, ensure on use: besides the attach hooks, every use names the window the view is in now.
        _port.RecordEnsures = true;
        var host = Controls().Render(VStack(Label("s").OnDragStart(() => new Card("x")), Label("t").OnDrop(_ => { })));
        var stack = (VerticalStackLayout)host.RootView!;
        var (source, target) = ((MauiLabel)stack[0], (MauiLabel)stack[1]);
        Assert.Contains(source, _port.Ensured);
        Assert.Contains(target, _port.Ensured);
        _port.Ensured.Clear();
        host.Render(VStack(Label("s").OnDragStart(() => new Card("x")), Label("t").OnDrop(_ => { })));
        Assert.Contains(target, _port.Ensured); // an update applies it again
        _port.Ensured.Clear();
        var start = Start(source);
        Assert.Contains(source, _port.Ensured);
        Assert.DoesNotContain(target, _port.Ensured);
        One<DropGestureRecognizer>(target).SendDragOver(new DragEventArgs(start.Data));
        Assert.Contains(target, _port.Ensured);
    }
}

/// <summary>Spec 906 §3.3.6, headless: an exiting view takes no input, and a leased source that exits.</summary>
[Collection(nameof(Animation.AnimationState))]
public sealed class InteractionGhostTests : IDisposable
{
    public InteractionGhostTests()
    {
        InteractionPort.Override = new RecordingInteractionPort();
        DragSessions.ResetForTests();
    }

    public void Dispose()
    {
        InteractionPort.Override = null;
        DragSessions.ResetForTests();
    }

    [Fact]
    public void AnExitingViews_Callbacks_NeverRunAfterExitStart_AndALeasedSourceThatExits_IsReleasedAfterBothClaims()
    {
        var log = new List<string>();
        using var h = new Animation.AnimationHarness();
        Element Tree(bool show) => VStack(show
            ? Label("x").AutomationId("x").Transition(Microsoft.UI.Reactor.Animation.Transition.Fade, Microsoft.UI.Reactor.Animation.Curve.Linear(160))
                .OnPointerMoved((_, _) => log.Add("moved")).OnPan(_ => log.Add("pan")).OnPinch(_ => log.Add("pinch"))
                .OnDragStart(() => new InteractionTests.Card("x"), onEnd: _ => log.Add("end")).OnDrop(_ => log.Add("drop"))
            : null, show
            ? Label("y").AutomationId("y").Transition(Microsoft.UI.Reactor.Animation.Transition.Fade, Microsoft.UI.Reactor.Animation.Curve.Linear(160))
                .OnDragStart(() => new InteractionTests.Card("y"), onEnd: _ => log.Add("end y"))
            : null);
        h.Render(Tree(true));
        var x = h.Find<MauiLabel>("x");
        var y = h.Find<MauiLabel>("y");
        var handler = new StubViewHandler();
        x.Handler = handler;
        InteractionTests.One<PointerGestureRecognizer>(x).SendPointerMoved(x, _ => Point.Zero);
        Assert.Equal(["moved"], log);
        var start = InteractionTests.Start(x);

        h.Render(Tree(false));
        Assert.True(h.NodeOf(x).Exiting);
        InteractionTests.One<PointerGestureRecognizer>(x).SendPointerMoved(x, _ => Point.Zero);
        var pan = (IPanGestureController)InteractionTests.One<PanGestureRecognizer>(x);
        pan.SendPanStarted(x, 1);
        pan.SendPan(x, 3, 0, 1);
        var pinch = (IPinchGestureController)InteractionTests.One<PinchGestureRecognizer>(x);
        pinch.SendPinchStarted(x, Point.Zero);
        pinch.SendPinch(x, 1.2, Point.Zero);
        var over = new DragEventArgs(start.Data);
        InteractionTests.One<DropGestureRecognizer>(x).SendDragOver(over);
        Assert.Equal(DataPackageOperation.None, over.AcceptedOperation);
        Assert.True(InteractionTests.Start(y).Cancel); // no drag starts on a ghost
        Assert.Equal(["moved"], log);

        // The exit finishes first: its ledger release is held by the lease; the terminal releases it.
        h.Run(200);
        Assert.Contains(x, h.Releases);
        Assert.True(Assert.Single(DragSessions.Active).ReleasedWhileLeased);
        Assert.Same(x, handler.VirtualView);
        InteractionTests.Complete(x);
        h.Host.Scheduler.Drain();
        Assert.Null(handler.VirtualView);
        Assert.Equal(["moved"], log);
    }
}

/// <summary>
/// Gate premise 8's per-row budget, measured alone (the flake ledger, round 4): a parallel test's allocations brought a
/// collection between the measured mounts, and the collection made the earlier mounts' entries in Reactor's shared
/// weak tables dead, so the next mount's fill compacted a table instead of reusing it (about 1.1 KB on that mount). The
/// estimator's floor was then a single mount of five, and that one extra compaction read 341–344 B a row.
/// </summary>
[Collection(nameof(GlobalLookState))]
public sealed class InteractionBudgetTests : IDisposable
{
    private readonly RecordingInteractionPort _port = new();

    public InteractionBudgetTests()
    {
        InteractionPort.Override = _port;
        DragSessions.ResetForTests();
    }

    public void Dispose()
    {
        InteractionPort.Override = null;
        DragSessions.ResetForTests();
    }

    [Fact]
    public void MountingRowsWithAPointerAndADragSource_CostsAtMost340BytesARowOverTheSameRecognizersByHand()
    {
        // Gate premise 8's per-row state (§3.8.7): 296 bytes measured in this Debug build at 4e-1 (the least of three
        // pairs; 381 with a table's growth landing in it), 304–308 at 4e-2 by each arm's least of five; the elements are
        // built outside the measurement. One capturing recognizer callback (a closure and its delegate) is 80 more (RV-MT: 376).
        static Element Rows(bool reactor) => VStack([.. Enumerable.Range(0, 50).Select(i =>
        {
            var row = Label($"row {i}").Height(24);
            return reactor
                ? row.OnPointerEntered(static (_, _) => { }).OnPointerPressed(static (_, _) => { }).OnDragStart(() => i)
                : (Element)row.Set<LabelElement, MauiLabel>(static label =>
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
                });
        })]);
        // Every measured host stays alive to the end, and each mount starts after a full collection: no measured entry
        // dies mid-series (a dead entry turns a shared table's next fill into a compaction), and what a collection costs
        // the next mount (caches rebuilt, about 1.1 KB) lands on every mount of both arms alike. The class runs alone
        // (GlobalLookState), so no other test's allocations bring a collection into a mount.
        var held = new List<TestHost>();
        long Mount(bool reactor)
        {
            var tree = Rows(reactor);
            var host = new TestHost(MauiHandlers.CreateRegistry());
            held.Add(host);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            var before = GC.GetAllocatedBytesForCurrentThread();
            host.Render(tree);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Mount(true);
        Mount(false);
        // Each arm's least of twelve: a shared table's growth (a doubling) still lands on whichever mount crosses its
        // boundary, in either arm, and only ever adds. Re-measured at integration-4 (the flake ledger, round 4): 320 B,
        // Debug and Release, alone and in the suite, with a floor in about 7 of 12 mounts of each arm.
        var reactor = Enumerable.Range(0, 12).Select(_ => Mount(true)).ToList();
        var byHand = Enumerable.Range(0, 12).Select(_ => Mount(false)).ToList();
        var perRow = (reactor.Min() - byHand.Min()) / 50;
        Assert.True(perRow is >= 0 and <= 340,
            $"{perRow} B a row; Reactor's mounts [{string.Join(", ", reactor)}], by hand [{string.Join(", ", byHand)}], gen0 collections {GC.CollectionCount(0)}");
        GC.KeepAlive(held);
    }
}
