using System.Collections.ObjectModel;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiEntry = Microsoft.Maui.Controls.Entry;

namespace Microsoft.UI.Reactor.Maui.Tests;

// Spec 907 §5 (4f-3): the engine contracts the MAUI wrapper generator emits against, tested on fakes. Each test names the
// mutant it catches.

/// <summary>A series: a non-visual BindableObject, as a chart's series is.</summary>
public sealed class FakeSeries : Microsoft.Maui.Controls.Element
{
    public static readonly BindableProperty LabelProperty = BindableProperty.Create(nameof(Label), typeof(string), typeof(FakeSeries));
    public string? Label { get => (string?)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
}

/// <summary>An observable collection that logs every operation, so a test sees the steps a sync took.</summary>
public sealed class RecordingCollection : ObservableCollection<FakeSeries>
{
    public List<string> Ops { get; } = [];
    protected override void InsertItem(int index, FakeSeries item) { Ops.Add($"Insert {index} {item.Label}"); base.InsertItem(index, item); }
    protected override void RemoveItem(int index) { Ops.Add($"RemoveAt {index}"); base.RemoveItem(index); }
    protected override void MoveItem(int oldIndex, int newIndex) { Ops.Add($"Move {oldIndex}->{newIndex}"); base.MoveItem(oldIndex, newIndex); }
    protected override void SetItem(int index, FakeSeries item) { Ops.Add($"Set {index}"); base.SetItem(index, item); }
    protected override void ClearItems() { Ops.Add("Clear"); base.ClearItems(); }
}

/// <summary>A plain list that logs its operations (no Move).</summary>
public sealed class RecordingList : System.Collections.ObjectModel.Collection<FakeSeries>
{
    public List<string> Ops { get; } = [];
    protected override void InsertItem(int index, FakeSeries item) { Ops.Add($"Insert {index} {item.Label}"); base.InsertItem(index, item); }
    protected override void RemoveItem(int index) { Ops.Add($"RemoveAt {index}"); base.RemoveItem(index); }
    protected override void SetItem(int index, FakeSeries item) { Ops.Add($"Set {index}"); base.SetItem(index, item); }
    protected override void ClearItems() { Ops.Add("Clear"); base.ClearItems(); }
}

/// <summary>A chart: a Controls view slot, an IView slot and two getter-only collections.</summary>
public sealed class FakeChart : ContentView
{
    public View? Body { get; set; }
    public IView? Header { get; set; }
    public RecordingCollection Series { get; } = [];
    public RecordingList Plain { get; } = [];
    public RecordingCollection NoMove { get; } = [];
}

public sealed record FakeSeriesElement(string Label) : ObjectElement;

public sealed record FakeChartElement : ViewElement
{
    public Element? Body { get; init; }
    public Element? Header { get; init; }
    public Element?[] Series { get; init; } = [];
    public Element?[] Plain { get; init; } = [];
    public Element?[] NoMove { get; init; } = [];
}

/// <summary>An element with no Controls form: its handler always renders a direct view.</summary>
public sealed record DirectOnlyElement : ViewElement;

internal sealed class DirectOnlyHandler : Microsoft.UI.Reactor.Hosting.IElementHandler<DirectOnlyElement, DirectLabel>
{
    public DirectLabel Mount(HandlerContext<DirectOnlyElement> context, DirectOnlyElement element) => new();
    public void Update(HandlerContext<DirectOnlyElement> context, DirectOnlyElement oldElement, DirectOnlyElement newElement, DirectLabel control) { }
}

public class WrapperSlotTests
{
    internal static ElementHandlerRegistry Registry(bool direct) => (direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry())
        .Register(ObjectDescriptor.Create<FakeSeriesElement, FakeSeries>().Property(FakeSeries.LabelProperty, static e => e.Label))
        .Register(ControlDescriptor.Create<FakeChartElement, FakeChart>().WithChildren(new Slots<FakeChartElement, FakeChart>()
            .ControlsView("Body", static e => e.Body, static (c, v) => c.Body = v)
            .View("Header", static e => e.Header, static (c, v) => c.Header = v)
            .Collection<FakeSeries>("Series", static e => e.Series, static c => c.Series)
            .Collection<FakeSeries>("Plain", static e => e.Plain, static c => c.Plain)
            .Collection<FakeSeries>("NoMove", static e => e.NoMove, static c => c.NoMove, move: false)))
        .Register(new DirectOnlyHandler());

    private static Element S(string label) => new FakeSeriesElement(label) { Key = label };

    private static FakeChartElement Chart(params Element?[] series) => new() { Series = series };

    // WG7c. Mutants: replace the collection's contents (Clear + re-add), or drop Move for RemoveAt + Insert: the logged
    // steps differ. The collection is the control's own instance throughout (getter-only: nothing can replace it).
    [Fact]
    public void CollectionSlot_AppliesTheKeyedDiff_AsInsertRemoveAtAndMove_OnTheExistingCollection()
    {
        var host = new TestHost(Registry(direct: false)).Render(Chart(S("a"), S("b"), S("c")));
        var chart = host.View<FakeChart>();
        var series = chart.Series;
        var (a, b, c) = (series[0], series[1], series[2]);
        Assert.Equal(["Insert 0 a", "Insert 1 b", "Insert 2 c"], series.Ops);

        series.Ops.Clear();
        host.Render(Chart(S("c"), S("a"), S("b")));
        Assert.Equal(["Move 2->0"], series.Ops);
        Assert.Equal([c, a, b], series);

        series.Ops.Clear();
        host.Render(Chart(S("c"), S("a")));
        Assert.Equal(["RemoveAt 2"], series.Ops);

        series.Ops.Clear();
        host.Render(Chart(S("c"), S("d"), S("a")));
        Assert.Equal(["Insert 1 d"], series.Ops);

        series.Ops.Clear();
        host.Render(Chart(S("a"), S("d"), S("c")));
        // Two of the three items change places: one move each way would be three steps; the minimum is two.
        Assert.Equal(2, series.Ops.Count);
        Assert.All(series.Ops, op => Assert.StartsWith("Move", op));
        Assert.Equal(["a", "d", "c"], series.Select(s => s.Label));
        Assert.Same(series, chart.Series);
        Assert.Same(a, series[0]);
        Assert.Same(c, series[2]);
    }

    // WG7c, a collection without Move: RemoveAt + Insert. Mutant: Move on a collection that has none would not compile;
    // the oracle is the steps (one removal and one insertion for one moved item).
    [Fact]
    public void CollectionSlot_WithoutMove_UsesRemoveAtAndInsert()
    {
        var host = new TestHost(Registry(direct: false)).Render(new FakeChartElement { Plain = [S("a"), S("b"), S("c")] });
        var plain = host.View<FakeChart>().Plain;
        plain.Ops.Clear();
        host.Render(new FakeChartElement { Plain = [S("b"), S("c"), S("a")] });
        Assert.Equal(["RemoveAt 0", "Insert 2 a"], plain.Ops);
        Assert.Equal(["b", "c", "a"], plain.Select(s => s.Label));
    }

    // Unkeyed children reconcile by position: the native at each position is updated in place.
    [Fact]
    public void CollectionSlot_UnkeyedChildren_UpdateByPosition()
    {
        var host = new TestHost(Registry(direct: false)).Render(Chart(new FakeSeriesElement("a"), new FakeSeriesElement("b")));
        var series = host.View<FakeChart>().Series;
        var first = series[0];
        series.Ops.Clear();
        host.Render(Chart(new FakeSeriesElement("x"), new FakeSeriesElement("b")));
        Assert.Empty(series.Ops);
        Assert.Same(first, series[0]);
        Assert.Equal("x", first.Label);
    }

    [Fact]
    public void CollectionSlot_RemovedChildren_LeaveTheCollection()
    {
        var host = new TestHost(Registry(direct: false)).Render(Chart(S("a"), S("b")));
        var series = host.View<FakeChart>().Series;
        host.Render(Chart());
        Assert.Empty(series);
    }

    // §5.2: a non-visual item's unmount takes it out of its collection, the host's own unmount included (in one sync, not
    // one per item). Mutant: no clear at the host's unmount (the items stay in the discarded chart's Series).
    [Fact]
    public void CollectionSlot_TheHostsUnmount_EmptiesTheCollection_Once_AfterTheRelease()
    {
        var registry = Registry(direct: false);
        var countAtRelease = -1;
        RecordingCollection? series = null;
        registry.ReleaseNative = _ => countAtRelease = series!.Count;
        var host = new TestHost(registry).Render(VStack(Label("a"), Chart(S("a"), S("b"), S("c"))));
        series = Assert.IsType<FakeChart>(Assert.IsType<VerticalStackLayout>(host.RootView)[1]).Series;
        series.Ops.Clear();
        host.Root.Unmount();
        Assert.Empty(series);
        Assert.Equal(["RemoveAt 2", "RemoveAt 1", "RemoveAt 0"], series.Ops);
        // After the release: a disconnected control removes no platform items (MAUI's Windows map crashes doing so).
        Assert.Equal(3, countAtRelease);

        // A host removed by an update empties its collection too.
        var again = new TestHost(Registry(direct: false)).Render(VStack(Chart(S("a"))));
        var kept = Assert.IsType<FakeChart>(Assert.IsType<VerticalStackLayout>(again.RootView)[0]).Series;
        again.Render(VStack());
        Assert.Empty(kept);
    }

    // §5.2's engine contract: an ObjectElement outside a collection slot is an error naming it. Mutant: drop the check
    // (the series would mount under a layout, or as the root, without an error).
    [Fact]
    public void ObjectElement_OutsideACollectionSlot_IsAnError_NamingIt()
    {
        var root = Assert.ThrowsAny<Exception>(() => new TestHost(Registry(direct: false)).Render(new FakeSeriesElement("a")));
        Assert.Contains("FakeSeriesElement", root.Message);
        Assert.Contains("a root", root.Message);

        var inLayout = Assert.ThrowsAny<Exception>(() => new TestHost(Registry(direct: false)).Render(VStack(new FakeSeriesElement("a"))));
        Assert.Contains("FakeSeriesElement", inLayout.Message);

        var inViewSlot = Assert.ThrowsAny<Exception>(() => new TestHost(Registry(direct: false)).Render(new FakeChartElement { Body = new FakeSeriesElement("a") }));
        Assert.Contains("FakeSeriesElement", inViewSlot.Message);
        Assert.Contains("FakeChart.Body", inViewSlot.Message);
    }

    // WG7a. Mutant: let the child choose its backend (drop the slot's Controls rule): the direct registry mounts a
    // DirectEntry, which the Controls slot can't take. WG7b's IView slot takes the direct view as itself.
    [Fact]
    public void ControlsViewSlot_MountsADirectCapableChild_AsItsControlsForm_AndAViewSlotLetsItChoose()
    {
        var host = new TestHost(Registry(direct: true)).Render(new FakeChartElement { Body = Entry("body"), Header = Entry("header") });
        var chart = host.View<FakeChart>();
        var body = Assert.IsType<MauiEntry>(chart.Body);
        Assert.Equal("body", body.Text);
        // WG7b: the direct entry stays direct, in the host view that presents it (a control may handle only Views).
        var header = Assert.IsAssignableFrom<View>(chart.Header);
        Assert.IsType<DirectEntry>(HostedDirect(header));

        // The backend is the slot's: an update keeps the Controls entry (no replacement).
        host.Render(new FakeChartElement { Body = Entry("body 2"), Header = Entry("header") });
        Assert.Same(body, chart.Body);
        Assert.Equal("body 2", body.Text);
    }

    // WG7a: the whole subtree is Controls (SfShimmer walks its CustomView's children as Views). Mutant: only the slot's
    // child forced (the stack's label stays direct).
    [Fact]
    public void ControlsViewSlot_MountsItsWholeSubtree_AsControls()
    {
        var host = new TestHost(Registry(direct: true)).Render(new FakeChartElement
        {
            Body = VStack(Label("a"), new FuncElement(_ => HStack(Entry("b")))),
            Header = VStack(Label("c")),
        });
        var chart = host.View<FakeChart>();
        var stack = Assert.IsType<VerticalStackLayout>(chart.Body);
        Assert.IsType<Microsoft.Maui.Controls.Label>(stack[0]);
        Assert.IsType<MauiEntry>(Assert.IsType<HorizontalStackLayout>(stack[1])[0]);
        // Outside the Controls slot the registry chooses: the header's stack is direct.
        Assert.IsAssignableFrom<DirectView>(HostedDirect(chart.Header!));
    }

    // The direct view a Controls host view presents (Props.AsView: a host grid around a bridge).
    private static DirectView? HostedDirect(IView host) =>
        Assert.IsType<Microsoft.UI.Reactor.Maui.Direct.ReactorBridge>(Assert.Single(((IVisualTreeElement)host).GetVisualChildren())).Presented;

    [Fact]
    public void ControlsViewSlot_AComponentChild_ResolvesToItsHostElement_MountedAsControls()
    {
        var host = new TestHost(Registry(direct: true)).Render(new FakeChartElement { Body = new FuncElement(_ => Entry("from a component")) });
        Assert.Equal("from a component", Assert.IsType<MauiEntry>(host.View<FakeChart>().Body).Text);
    }

    // Verification V3: a cached keyed element (the same object) moved between a View slot and the Controls slot mounts
    // again in the backend its new slot takes. Mutant: no slot-edge check (the identity shortcut keeps the DirectEntry,
    // which the Controls slot can't take). Positive control: kept in its slot, the same element keeps its view.
    [Fact]
    public void ControlsViewSlot_ACachedKeyedElement_MovedAcrossTheSlotsEdge_TakesItsNewSlotsBackend()
    {
        var cached = Entry("moved") with { Key = "k" };
        var host = new TestHost(Registry(direct: true)).Render(new FakeChartElement { Header = cached });
        var chart = host.View<FakeChart>();
        var hosted = Assert.IsType<DirectEntry>(HostedDirect(chart.Header!));
        host.Render(new FakeChartElement { Header = cached });
        Assert.Same(hosted, HostedDirect(chart.Header!));

        host.Render(new FakeChartElement { Body = cached });
        Assert.Equal("moved", Assert.IsType<MauiEntry>(chart.Body).Text);
        Assert.Null(chart.Header);

        host.Render(new FakeChartElement { Header = cached });
        Assert.IsType<DirectEntry>(HostedDirect(chart.Header!));
        Assert.Null(chart.Body);

        // A cached keyed component moved into the Controls slot: its host element mounts as Controls too.
        var component = new FuncElement(_ => Entry("component")) { Key = "c" };
        host.Render(new FakeChartElement { Header = component });
        Assert.IsType<DirectEntry>(HostedDirect(chart.Header!));
        host.Render(new FakeChartElement { Body = component });
        Assert.Equal("component", Assert.IsType<MauiEntry>(chart.Body).Text);
    }

    [Fact]
    public void ControlsViewSlot_TwoHostElements_IsAnError_NamingTheSlot()
    {
        var error = Assert.ThrowsAny<Exception>(() => new TestHost(Registry(direct: true)).Render(new FakeChartElement { Body = Group(Label("a"), Label("b")) }));
        Assert.Contains("FakeChart.Body", error.Message);
    }

    [Fact]
    public void ControlsViewSlot_AnElementWithNoControlsForm_IsAnError_NamingBoth()
    {
        var error = Assert.ThrowsAny<Exception>(() => new TestHost(Registry(direct: true)).Render(new FakeChartElement { Body = new DirectOnlyElement() }));
        Assert.Contains("FakeChart.Body", error.Message);
        Assert.Contains("DirectOnlyElement", error.Message);
    }

    // Review L5: seeded random syncs over a collection that also holds items Reactor never put there. The oracle is
    // independent of the implementation: the final order of Reactor's items, the foreign items untouched in their order,
    // and an operation count no larger than removed + inserted + (kept − an O(n²) longest increasing run).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CollectionSync_RandomSyncs_ReachTheDesiredOrder_InAtMostTheMinimalSteps(bool move)
    {
        var random = new Random(4243);
        for (var round = 0; round < 400; round++)
        {
            var actual = new RecordingCollection();
            var owned = new HashSet<object>(ReferenceEqualityComparer.Instance);
            var pool = Enumerable.Range(0, random.Next(0, 9)).Select(i => new FakeSeries { Label = $"r{i}" }).ToList();
            var foreign = Enumerable.Range(0, random.Next(0, 4)).Select(i => new FakeSeries { Label = $"f{i}" }).ToList();
            CollectionSync.Apply(actual, pool.Where(_ => random.Next(2) == 0).OrderBy(_ => random.Next()).ToList(), owned, move);
            foreach (var f in foreign) actual.Insert(random.Next(actual.Count + 1), f);
            var foreignOrder = actual.Where(x => !owned.Contains(x)).ToList();
            var desired = pool.Where(_ => random.Next(3) > 0).OrderBy(_ => random.Next()).ToList();
            var present = actual.Where(owned.Contains).ToList();
            var kept = present.Where(desired.Contains).ToList();
            var removed = present.Count - kept.Count;
            var inserted = desired.Count(d => !present.Contains(d));
            var bound = removed + inserted + (kept.Count - LongestIncreasing(kept.Select(k => desired.IndexOf(k)).ToArray())) * (move ? 1 : 2);
            actual.Ops.Clear();
            CollectionSync.Apply(actual, desired, owned, move);
            Assert.Equal(desired, actual.Where(owned.Contains).ToList());
            Assert.Equal(foreignOrder, actual.Where(x => !owned.Contains(x)).ToList());
            Assert.True(actual.Ops.Count <= bound, $"round {round}: {actual.Ops.Count} ops > {bound} ({string.Join("; ", actual.Ops)})");
            if (!move) Assert.DoesNotContain(actual.Ops, op => op.StartsWith("Move", StringComparison.Ordinal));
        }

        static int LongestIncreasing(int[] values)
        {
            var best = new int[values.Length];
            var max = 0;
            for (var i = 0; i < values.Length; i++)
            {
                best[i] = 1;
                for (var j = 0; j < i; j++) if (values[j] < values[i]) best[i] = Math.Max(best[i], best[j] + 1);
                max = Math.Max(max, best[i]);
            }
            return max;
        }
    }

    // Review M6: a slot declared without Move syncs a reorder by RemoveAt + Insert on an observable collection (MAUI's
    // Map.Pins clears a moved pin's Parent on a Move). Mutant: the option ignored.
    [Fact]
    public void CollectionSlot_WithoutMove_ReordersAnObservableCollection_ByRemoveAtAndInsert()
    {
        var host = new TestHost(Registry(direct: false)).Render(new FakeChartElement { NoMove = [S("a"), S("b"), S("c")] });
        var chart = host.View<FakeChart>();
        var a = chart.NoMove[0];
        chart.NoMove.Ops.Clear();
        host.Render(new FakeChartElement { NoMove = [S("b"), S("c"), S("a")] });
        Assert.Equal(["b", "c", "a"], chart.NoMove.Select(x => x.Label));
        Assert.Same(a, chart.NoMove[2]);
        Assert.Equal(["RemoveAt 0", "Insert 2 a"], chart.NoMove.Ops);
    }

    // Review M7: items the control or the app put in the collection are neither moved nor removed, by a sync or by the
    // host's unmount. Mutant: every item treated as Reactor's.
    [Fact]
    public void CollectionSlot_LeavesTheItemsReactorDidntInsert()
    {
        var host = new TestHost(Registry(direct: false)).Render(VStack(Chart(S("a"), S("b"))));
        var chart = Assert.IsType<FakeChart>(Assert.IsType<VerticalStackLayout>(host.RootView)[0]);
        var own = new FakeSeries { Label = "own" };
        chart.Series.Insert(1, own);
        host.Render(VStack(Chart(S("b"))));
        Assert.Equal(["own", "b"], chart.Series.Select(x => x.Label));
        host.Render(VStack(Chart(S("b"), S("c"))));
        Assert.Equal(["own", "b", "c"], chart.Series.Select(x => x.Label));
        host.Root.Unmount();
        Assert.Equal([own], chart.Series);
    }
}

// ── WG4: process-wide registration ─────────────────────────────────────────────────────────────────────
public sealed record SharedOnlyElement(string Text) : ViewElement;
public sealed record SharedOverriddenElement(string Text) : ViewElement;
public abstract record SharedFamilyBase : ViewElement;
public sealed record SharedFamilyMember(string Text) : SharedFamilyBase;

public class SharedRegistrationTests
{
    private static ControlDescriptor<T, Microsoft.Maui.Controls.Label> LabelOf<T>(Func<T, string> text, string prefix = "") where T : ViewElement =>
        ControlDescriptor.Create<T, Microsoft.Maui.Controls.Label>().OneWay(text, (l, t) => l.Text = prefix + t);

    // A registration made after a lookup missed is seen by the next lookup. Mutant: cache a lookup's result forever.
    [Fact]
    public void ARegistrationAfterAMiss_IsResolved_OnBothRegistries()
    {
        var error = Assert.ThrowsAny<Exception>(() => new TestHost(MauiHandlers.CreateRegistry()).Render(new SharedOnlyElement("x")));
        Assert.Contains("SharedOnlyElement", error.Message);

        ElementHandlerRegistry.RegisterShared(LabelOf<SharedOnlyElement>(static e => e.Text));
        Assert.Equal("x", new TestHost(MauiHandlers.CreateRegistry()).Render(new SharedOnlyElement("x")).View<Microsoft.Maui.Controls.Label>().Text);
        Assert.Equal("y", new TestHost(DirectHandlers.CreateRegistry()).Render(new SharedOnlyElement("y")).View<Microsoft.Maui.Controls.Label>().Text);
    }

    // A root's own registration, exact or for derived types, wins over the process-wide one.
    [Fact]
    public void ARegistrysOwnRegistration_WinsOverTheSharedOne()
    {
        ElementHandlerRegistry.RegisterShared(LabelOf<SharedOverriddenElement>(static e => e.Text, "shared "));
        var own = MauiHandlers.CreateRegistry().Register(LabelOf<SharedOverriddenElement>(static e => e.Text, "own "));
        Assert.Equal("own x", new TestHost(own).Render(new SharedOverriddenElement("x")).View<Microsoft.Maui.Controls.Label>().Text);
        Assert.Equal("shared x", new TestHost(MauiHandlers.CreateRegistry()).Render(new SharedOverriddenElement("x")).View<Microsoft.Maui.Controls.Label>().Text);
    }

    [Fact]
    public void ASharedRegistrationForDerivedTypes_ResolvesAfterAMiss()
    {
        Assert.ThrowsAny<Exception>(() => new TestHost(MauiHandlers.CreateRegistry()).Render(new SharedFamilyMember("x")));
        ElementHandlerRegistry.RegisterSharedForDerivedTypes(LabelOf<SharedFamilyBase>(static e => ((SharedFamilyMember)e).Text));
        Assert.Equal("x", new TestHost(MauiHandlers.CreateRegistry()).Render(new SharedFamilyMember("x")).View<Microsoft.Maui.Controls.Label>().Text);
    }
}

// ── WG6: the armed, consumable, epoch-bound echo match ────────────────────────────────────────────────
/// <summary>
/// A segmented control as X2b measured it: its change event for a write is raised inside the write (Android) or later,
/// queued until <see cref="Flush"/> (iOS, "after load").
/// </summary>
public sealed class FakeSegmented : View
{
    private readonly Queue<int?> _late = new();
    private int? _selected;

    public bool LateEcho { get; set; }
    /// <summary>Raises no event for a write at all (a control that only reports the user's choices).</summary>
    public bool NoEcho { get; set; }
    public int Writes { get; private set; }
    public event EventHandler<int?>? SelectionChanged;

    public int? SelectedIndex
    {
        get => _selected;
        set
        {
            Writes++;
            if (_selected == value) return;
            _selected = value;
            if (NoEcho) return;
            if (LateEcho) _late.Enqueue(value);
            else SelectionChanged?.Invoke(this, value);
        }
    }

    /// <summary>Raises the queued events, as iOS does after the control loads.</summary>
    public void Flush()
    {
        while (_late.TryDequeue(out var value)) SelectionChanged?.Invoke(this, value);
    }

    /// <summary>Drops the queued late events (a control that coalesces them).</summary>
    public void DropLate() => _late.Clear();

    /// <summary>Raises one late event for a value, as the control's coalesced echo.</summary>
    public void RaiseLate(int? value) => SelectionChanged?.Invoke(this, value);

    /// <summary>The user selects a segment (raised even when it is the current one, which a test needs).</summary>
    public void UserSelect(int? value)
    {
        _selected = value;
        SelectionChanged?.Invoke(this, value);
    }
}

public sealed record FakeSegmentedElement : ViewElement
{
    public int? SelectedIndex { get; init; }
    public Action<int?>? OnSelectedIndexChanged { get; init; }
    public bool Late { get; init; }
    public bool Silent { get; init; }
}

public class ArmedEchoTests
{
    internal static ControlDescriptor<FakeSegmentedElement, FakeSegmented> Descriptor() =>
        new ControlDescriptor<FakeSegmentedElement, FakeSegmented>(static e => new FakeSegmented { LateEcho = e.Late, NoEcho = e.Silent })
            .ControlledArmed<int?>(
                static e => e.SelectedIndex is not null,
                static e => e.SelectedIndex,
                static (c, v) => c.SelectedIndex = v,
                static (c, report) => c.SelectionChanged += (_, v) => report(v),
                static e => e.OnSelectedIndexChanged,
                static c => c.SelectedIndex);

    private sealed record Props(int Initial, bool Accept, bool Late, List<int?> Log, bool Silent = false);

    private sealed class App : Component<Props>
    {
        public static Action<int>? Set;

        public override Element Render()
        {
            var (value, setValue) = UseState(Props.Initial);
            Set = setValue;
            var log = Props.Log;
            var accept = Props.Accept;
            return new FakeSegmentedElement { SelectedIndex = value, Late = Props.Late, Silent = Props.Silent, OnSelectedIndexChanged = v => { log.Add(v); if (accept && v is { } i) setValue(i); } };
        }
    }

    private static ControlDescriptor<FakeSegmentedElement, FakeSegmented>? s_last;

    private static (TestHost Host, FakeSegmented View, List<int?> Log) Mount(bool late, bool accept = true, int initial = 0, bool silent = false)
    {
        var log = new List<int?>();
        s_last = Descriptor();
        var host = new TestHost(MauiHandlers.CreateRegistry().Register(s_last)).Render(Component<App, Props>(new(initial, accept, late, log, silent)));
        return (host, host.View<FakeSegmented>(), log);
    }

    // Mutant: a write-scope-only rule (the late echo is outside the write and would report).
    [Fact]
    public void TheLateEcho_OfAWriteAtCreation_IsConsumed_AndOnlyOnce()
    {
        var (_, view, log) = Mount(late: true);
        Assert.Equal(0, view.SelectedIndex);
        view.Flush();
        Assert.Empty(log);
        // Consumed once: a second event with the same value is the user's. Mutant: an arm that isn't consumed.
        view.UserSelect(0);
        Assert.Equal([0], log);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReactorsWrite_IsNotReported_InsideTheWriteOrAfterIt(bool late)
    {
        var (host, view, log) = Mount(late);
        view.Flush();
        App.Set!(2);
        host.Scheduler.Drain();
        Assert.Equal(2, view.SelectedIndex);
        view.Flush();
        Assert.Empty(log);
    }

    // The regression case: accepted user input 0 → 1 → 0 delivers both. Mutant: a blacklist of the last written value.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AcceptedUserInput_ZeroOneZero_DeliversBothChanges(bool late)
    {
        var (host, view, log) = Mount(late);
        view.Flush();
        view.UserSelect(1);
        host.Scheduler.Drain();
        view.Flush();
        view.UserSelect(0);
        host.Scheduler.Drain();
        view.Flush();
        Assert.Equal([1, 0], log);
        Assert.Equal(0, view.SelectedIndex);
    }

    // Review H1: two writes before their late echoes arrive are both consumed, in order, and the user's selection after
    // them is still reported. Mutant: one arm per native (the latest write's), which reports the first late echo.
    [Fact]
    public void TwoWrites_BeforeTheirLateEchoes_ReportNothing_AndTheUsersSelectionAfter_Reports()
    {
        var (host, view, log) = Mount(late: true);
        view.Flush();
        App.Set!(1);
        host.Scheduler.Drain();
        App.Set!(2);
        host.Scheduler.Drain();
        Assert.Equal(2, view.SelectedIndex);
        view.Flush();
        Assert.Empty(log);
        view.UserSelect(1);
        Assert.Equal([1], log);
    }

    // Echoes the control coalesces (only the latest value raised) consume the earlier arms with it.
    [Fact]
    public void ACoalescedEcho_ConsumesTheArmsUpToItsMatch()
    {
        var (host, view, log) = Mount(late: true);
        view.Flush();
        App.Set!(1);
        host.Scheduler.Drain();
        App.Set!(2);
        host.Scheduler.Drain();
        view.DropLate();
        view.RaiseLate(2);
        Assert.Empty(log);
        // Nothing outstanding: the user choosing 1 (an earlier write's value) reports.
        view.UserSelect(1);
        Assert.Equal([1], log);
    }

    // Verification V1: on a control that never raises an event for Reactor's writes, the user choosing an earlier written
    // value (the gauge pattern: write 1, write 2, the user picks 1) is reported, not taken for that write's late echo.
    // Mutant: an older arm matches whatever the control shows (the user's choice is swallowed). Positive control: the
    // writes themselves are applied and unreported.
    [Fact]
    public void OnAControlThatNeverEchoes_TheUserChoosingAnEarlierWrittenValue_IsReported()
    {
        var (host, view, log) = Mount(late: false, silent: true);
        App.Set!(1);
        host.Scheduler.Drain();
        App.Set!(2);
        host.Scheduler.Drain();
        Assert.Equal(2, view.SelectedIndex);
        Assert.Empty(log);
        view.UserSelect(1);
        Assert.Equal([1], log);
        host.Scheduler.Drain();
        view.UserSelect(0);
        Assert.Equal([1, 0], log);
    }

    // Verification X1: per-write late echoes of 1 → 2 → 1 (each write's own event, in order, while the control shows 1)
    // are each consumed and nothing is reported. Mutant: an older arm equal to the read-back never matches (V1's first rule:
    // the first echo of 1 takes the latest arm, and the echoes of 2 and 1 after it are reported). Positive control: the
    // user's choice after them is reported.
    [Fact]
    public void PerWriteLateEchoes_OfAWriteBackToAnEarlierValue_AreEachConsumed()
    {
        var (host, view, log) = Mount(late: true);
        view.Flush();
        foreach (var value in new[] { 1, 2, 1 })
        {
            App.Set!(value);
            host.Scheduler.Drain();
        }
        Assert.Equal(3, s_last!.ArmedOn(view));
        view.Flush();
        Assert.Empty(log);
        Assert.Equal(0, s_last.ArmedOn(view));
        view.UserSelect(2);
        Assert.Equal([2], log);
    }

    // Verification V1/X1: a coalesced echo of 1 → 2 → 1 (only the final value raised, while the control shows it) reports
    // nothing; it consumes the oldest arm, leaving [2, 1], which can't swallow the user's choice of 2 (the control then
    // shows 2, not the latest write's 1). Mutant: an older arm that matches whatever the control shows (the user's 2 is
    // swallowed).
    [Fact]
    public void ACoalescedEcho_OfAWriteBackToAnEarlierValue_ReportsNothing_AndTheUsersChoiceAfter_Reports()
    {
        var (host, view, log) = Mount(late: true);
        view.Flush();
        foreach (var value in new[] { 1, 2, 1 })
        {
            App.Set!(value);
            host.Scheduler.Drain();
        }
        Assert.Equal(3, s_last!.ArmedOn(view));
        view.DropLate();
        view.RaiseLate(1);
        Assert.Empty(log);
        Assert.Equal(2, s_last.ArmedOn(view));
        view.UserSelect(2);
        Assert.Equal([2], log);
        Assert.Equal(0, s_last.ArmedOn(view));
    }

    // Verification V1: the arms a native keeps are bounded (a control that never echoes would otherwise keep every write's).
    // Mutant: no bound (twelve). Positive control: below the bound every write is kept.
    [Fact]
    public void TheOutstandingArms_AreBounded()
    {
        var (host, view, _) = Mount(late: false, silent: true);
        for (var value = 1; value <= 3; value++)
        {
            App.Set!(value);
            host.Scheduler.Drain();
        }
        Assert.Equal(4, s_last!.ArmedOn(view));
        for (var value = 4; value <= 11; value++)
        {
            App.Set!(value);
            host.Scheduler.Drain();
        }
        Assert.Equal(11, view.SelectedIndex);
        Assert.Equal(8, s_last.ArmedOn(view));
    }

    // A mismatched event is the user's: it reports and clears the arm.
    [Fact]
    public void AMismatchedEvent_Reports_AndClearsTheArm()
    {
        var (host, view, log) = Mount(late: true, accept: false);
        view.Flush();
        App.Set!(2);
        host.Scheduler.Drain();
        view.UserSelect(1);
        Assert.Equal([1], log);
        // The arm is gone: the user selecting 2 now reports.
        view.UserSelect(2);
        Assert.Equal([1, 2], log);
    }

    // A write that changes nothing arms nothing: the same value raised next is the user's. Mutant: arm before comparing.
    [Fact]
    public void AWriteThatChangesNothing_ArmsNothing()
    {
        var log = new List<int?>();
        var host = new TestHost(MauiHandlers.CreateRegistry().Register(Descriptor()));
        host.Render(new FakeSegmentedElement { SelectedIndex = 1, OnSelectedIndexChanged = log.Add });
        var view = host.View<FakeSegmented>();
        var writes = view.Writes;
        host.Render(new FakeSegmentedElement { SelectedIndex = 1, OnSelectedIndexChanged = v => log.Add(v) });
        Assert.Equal(writes, view.Writes);
        view.UserSelect(1);
        Assert.Equal([1], log);
    }

    // An arm dies with a rebind (XH6's epoch). Mutant: an arm that survives the rebind.
    [Fact]
    public void AnArm_DiesWithARebind()
    {
        var log = new List<int?>();
        var host = new TestHost(MauiHandlers.CreateRegistry().Register(Descriptor()));
        host.Render(new FakeSegmentedElement { SelectedIndex = 1, Late = true, OnSelectedIndexChanged = log.Add });
        var view = host.View<FakeSegmented>();
        host.Root.RenderRebind(new FakeSegmentedElement { SelectedIndex = 1, Late = true, OnSelectedIndexChanged = log.Add });
        Assert.Same(view, host.RootView);
        view.Flush();
        Assert.Equal([1], log);
    }

    // A refused input is restored, and the restore's own echo (late) is consumed.
    [Fact]
    public void ARefusedInput_IsRestored_AndTheRestoresLateEcho_IsConsumed()
    {
        var (host, view, log) = Mount(late: true, accept: false);
        view.Flush();
        view.UserSelect(3);
        host.Scheduler.Drain();
        Assert.Equal(0, view.SelectedIndex);
        view.Flush();
        Assert.Equal([3], log);
    }
}

// ── WG11: writes that wait for the first parent ─────────────────────────────────────────────────────────
/// <summary>A control whose items throw when set before it has a parent (Syncfusion on Android, X2).</summary>
public sealed class ParentFirstView : View
{
    public List<string> Writes { get; } = [];
    private object? _items;

    public object? Items
    {
        get => _items;
        set
        {
            if (Parent is null) throw new NullReferenceException("items before a parent");
            if (value is "boom") throw new InvalidOperationException("boom");
            _items = value;
            Writes.Add($"Items {value}");
        }
    }

    public string? Mode { get; set => Writes.Add($"Mode {field = value}"); }
}

public sealed record ParentFirstElement : ViewElement
{
    public string? Items { get; init; }
    public string? Mode { get; init; }
    public string? Other { get; init; }
}

public class AfterParentTests
{
    // Mode is declared first but written after Items (its dependency); Other is written at mount.
    internal static readonly ControlDescriptor<ParentFirstElement, ParentFirstView> Descriptor =
        ControlDescriptor.Create<ParentFirstElement, ParentFirstView>()
            .OneWay(static e => e.Mode, static (c, v) => c.Mode = v).AfterParent("Mode", after: "Items")
            .OneWay(static e => e.Items, static (c, v) => c.Items = v).AfterParent("Items")
            .OneWay(static e => e.Other, static (c, v) => c.Writes.Add($"Other {v}"));

    private static TestHost Host() => new(MauiHandlers.CreateRegistry().Register(Descriptor));

    // Mutant: write at mount (the Items setter throws without a parent).
    [Fact]
    public void DeferredWrites_RunAtTheFirstParent_DependenciesFirst()
    {
        var host = Host().Render(new ParentFirstElement { Items = "i1", Mode = "m1", Other = "o1" });
        var view = host.View<ParentFirstView>();
        Assert.Equal(["Other o1"], view.Writes);
        Assert.True(Descriptor.AwaitsParent(view));
        _ = new ContentView { Content = view };
        Assert.Equal(["Other o1", "Items i1", "Mode m1"], view.Writes);
        Assert.False(Descriptor.AwaitsParent(view));

        // After the parent: ordinary updates.
        host.Render(new ParentFirstElement { Items = "i2", Mode = "m1", Other = "o1" });
        Assert.Equal("Items i2", view.Writes[^1]);
    }

    // Mutant: replay every value declared before the parent.
    [Fact]
    public void AnUpdateBeforeTheParent_WritesOnlyTheLatestValue_Once()
    {
        var host = Host().Render(new ParentFirstElement { Items = "i1", Mode = "m1" });
        host.Render(new ParentFirstElement { Items = "i2", Mode = "m2" });
        host.Render(new ParentFirstElement { Items = "i3", Mode = "m2" });
        var view = host.View<ParentFirstView>();
        _ = new ContentView { Content = view };
        Assert.Equal(["Other ", "Items i3", "Mode m2"], view.Writes);
    }

    // Cancelled by an unmount before the parent; the handler is gone after it fires. Mutant: keep the handler.
    [Fact]
    public void AnUnmountBeforeTheParent_CancelsTheWrites_AndTheHandlerIsGoneAfterItFires()
    {
        var host = Host().Render(new ParentFirstElement { Items = "i1" });
        var retired = host.View<ParentFirstView>();
        host.Render(Label("gone"));
        _ = new ContentView { Content = retired };
        Assert.Equal(["Other "], retired.Writes);

        var live = Host().Render(new ParentFirstElement { Items = "i1" }).View<ParentFirstView>();
        var first = new ContentView { Content = live };
        Assert.Equal(["Other ", "Items i1", "Mode "], live.Writes);
        first.Content = null;
        _ = new ContentView { Content = live };
        Assert.Equal(["Other ", "Items i1", "Mode "], live.Writes);
    }

    // A rebind (a recycled cell showing another item) keeps the mount: the latest item's values are written at the parent.
    // Mutant: an epoch that a rebind ends (the writes would be dropped).
    [Fact]
    public void ARebindBeforeTheParent_WritesTheLatestItemsValues()
    {
        var host = Host().Render(new ParentFirstElement { Items = "first item" });
        var view = host.View<ParentFirstView>();
        host.Root.RenderRebind(new ParentFirstElement { Items = "second item" });
        Assert.Same(view, host.RootView);
        _ = new ContentView { Content = view };
        Assert.Contains("Items second item", view.Writes);
        Assert.DoesNotContain("Items first item", view.Writes);
    }

    // A throwing deferred write is reported to the boundaries with the member named; the writes after it are skipped.
    // Mutant: throw into MAUI's ParentChanged callback (the parent assignment below would throw).
    [Fact]
    public void AThrowingDeferredWrite_IsReported_NamingTheMember_AndTheRestIsSkipped()
    {
        var host = Host().Render(new ParentFirstElement { Items = "boom", Mode = "m1" });
        var errors = new List<Exception>();
        host.Root.UnhandledException += errors.Add;
        var view = host.View<ParentFirstView>();
        _ = new ContentView { Content = view };
        host.Scheduler.Drain();
        var error = Assert.Single(errors);
        Assert.Contains("ParentFirstView.Items", error.Message);
        Assert.DoesNotContain(view.Writes, w => w.StartsWith("Mode", StringComparison.Ordinal));
    }
}

// ── WG8: reports from another thread ───────────────────────────────────────────────────────────────────
public sealed class TickingView : View
{
    public event EventHandler<int>? Ticked;
    public void Tick(int value) => Ticked?.Invoke(this, value);
}

public sealed record TickingElement : ViewElement
{
    public Action<int>? OnTicked { get; init; }
}

public class ReportTests
{
    private static void OnAnotherThread(Action work)
    {
        var thread = new Thread(() => work());
        thread.Start();
        thread.Join();
    }

    private static readonly ControlDescriptor<TickingElement, TickingView> Descriptor =
        ControlDescriptor.Create<TickingElement, TickingView>()
            .Event(static (context, c) => c.Ticked += (_, v) => context.Report(e => e.OnTicked?.Invoke(v)));

    [Fact]
    public void AnEventOnTheRenderThread_ReportsAtOnce_AndFromAnotherThread_IsPosted()
    {
        var log = new List<int>();
        var host = new TestHost(MauiHandlers.CreateRegistry().Register(Descriptor)).Render(new TickingElement { OnTicked = log.Add });
        var view = host.View<TickingView>();
        view.Tick(1);
        Assert.Equal([1], log);
        OnAnotherThread(() => view.Tick(2));
        Assert.Equal([1], log);
        host.Scheduler.Drain();
        Assert.Equal([1, 2], log);
    }

    // XH6's epoch: a posted report whose mount ended runs nothing.
    [Fact]
    public void APostedReport_OfAnUnmountedElement_RunsNothing()
    {
        var log = new List<int>();
        var host = new TestHost(MauiHandlers.CreateRegistry().Register(Descriptor)).Render(new TickingElement { OnTicked = log.Add });
        var view = host.View<TickingView>();
        OnAnotherThread(() => view.Tick(2));
        host.Render(Label("gone"));
        host.Scheduler.Drain();
        Assert.Empty(log);
    }

    // XH6's epoch across a rebind (a recycled cell showing another item): the posted report reaches neither the old item
    // nor the new one. Mutant: the posted report without its epoch check (the new item's callback gets the old event).
    [Fact]
    public void APostedReport_AcrossARebind_RunsNothing()
    {
        var (before, after) = (new List<int>(), new List<int>());
        var host = new TestHost(MauiHandlers.CreateRegistry().Register(Descriptor)).Render(new TickingElement { OnTicked = before.Add });
        var view = host.View<TickingView>();
        OnAnotherThread(() => view.Tick(2));
        host.Root.RenderRebind(new TickingElement { OnTicked = after.Add });
        Assert.Same(view, host.RootView);
        host.Scheduler.Drain();
        Assert.Empty(before);
        Assert.Empty(after);
        // The positive control: an event after the rebind reaches the new item.
        OnAnotherThread(() => view.Tick(3));
        host.Scheduler.Drain();
        Assert.Equal([3], after);
    }
}

public class SlotOwnershipTests
{
    // An empty slot Reactor never filled keeps the control's own view; one Reactor filled is cleared when the element
    // drops it. Mutant: write the empty slot (null) at every sync.
    [Fact]
    public void AnEmptySlot_LeavesTheControlsOwnView_UntilReactorFillsIt()
    {
        var own = new Microsoft.Maui.Controls.Label { Text = "the control's own" };
        var registry = MauiHandlers.CreateRegistry()
            .Register(new ControlDescriptor<FakeChartElement, FakeChart>(_ => new FakeChart { Body = own }).WithChildren(new Slots<FakeChartElement, FakeChart>()
                .ControlsView("Body", static e => e.Body, static (c, v) => c.Body = v)));
        var host = new TestHost(registry).Render(new FakeChartElement());
        var chart = host.View<FakeChart>();
        Assert.Same(own, chart.Body);

        host.Render(new FakeChartElement { Body = Label("declared") });
        Assert.Equal("declared", Assert.IsType<Microsoft.Maui.Controls.Label>(chart.Body).Text);

        host.Render(new FakeChartElement());
        Assert.Null(chart.Body);
    }
}

// ── WG8: handlers held for the control's lifetime ─────────────────────────────────────────────────────────
/// <summary>A control whose event goes through MAUI's WeakEventManager, as the toolkit's Expander does.</summary>
public sealed class WeakEventView : View
{
    private readonly WeakEventManager _events = new();
    public event EventHandler<int> Pinged { add => _events.AddEventHandler(value); remove => _events.RemoveEventHandler(value); }
    public void Ping(int value) => _events.HandleEvent(this, value, nameof(Pinged));
}

public sealed record WeakEventElement : ViewElement
{
    public Action<int>? OnPinged { get; init; }
}

public class HeldHandlerTests
{
    // Mutant: subscribe the lambda without HeldHandlers.Hold (the weak manager loses it at the next collection).
    [Fact]
    public void AHandlerSubscribedToAWeakEvent_SurvivesACollection()
    {
        var log = new List<int>();
        var descriptor = ControlDescriptor.Create<WeakEventElement, WeakEventView>()
            .Event(static (context, c) => c.Pinged += HeldHandlers.Hold(c, new EventHandler<int>((_, v) => context.Report(e => e.OnPinged?.Invoke(v)))));
        var host = new TestHost(MauiHandlers.CreateRegistry().Register(descriptor)).Render(new WeakEventElement { OnPinged = log.Add });
        var view = host.View<WeakEventView>();
        view.Ping(1);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        view.Ping(2);
        Assert.Equal([1, 2], log);
    }

    // The positive control: an unheld lambda is collected (so the test above can fail).
    [Fact]
    public void AnUnheldLambda_IsLostByTheWeakEvent()
    {
        var log = new List<int>();
        var view = new WeakEventView();
        Subscribe(view, log);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        view.Ping(2);
        Assert.Empty(log);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Subscribe(WeakEventView view, List<int> log) => view.Pinged += (_, v) => log.Add(v);
    }
}

// ── Review H3/H4: a removed host's collections empty when its release completes, and only if it still owns its native ──
[Collection(nameof(RemovedViewsSeams))]
public class CollectionReleaseTests
{
    private static Element S(string label) => new FakeSeriesElement(label) { Key = label };

    // H3: a loaded control's release waits for its Unloaded; its collection empties after MAUI disconnects it, never
    // while it is connected (MAUI's Windows map crashes removing a pin from a connected map). Mutant: emptied at the pass
    // end, whether or not the control is still connected.
    [Fact]
    public void ADeferredRelease_EmptiesTheCollection_OnlyOnceTheControlIsDisconnected()
    {
        var unloaded = new List<Action>();
        FakeChart? chart = null;
        var (isLoaded, atNext) = (RemovedViews.IsLoaded, RemovedViews.AtNextUnloaded);
        RemovedViews.IsLoaded = view => ReferenceEquals(view, chart) || isLoaded(view);
        RemovedViews.AtNextUnloaded = (view, action) =>
        {
            if (ReferenceEquals(view, chart)) unloaded.Add(action);
            else atNext(view, action);
        };
        try
        {
            var host = new TestHost(WrapperSlotTests.Registry(direct: false));
            host.Render(VStack(Label("x"), new FakeChartElement { Series = [S("a"), S("b")] }));
            chart = Assert.IsType<FakeChart>(Assert.IsType<VerticalStackLayout>(host.RootView)[1]);
            var handler = new CountingViewHandler();
            chart.Handler = handler;
            handler.SetVirtualView(chart);
            var connectedAtRemoval = new List<bool>();
            chart.Series.CollectionChanged += (_, _) => connectedAtRemoval.Add(chart.Handler is not null);

            host.Render(VStack(Label("x")));
            // The positive control for "nothing yet": the release is pending, and the collection is untouched.
            Assert.Single(unloaded);
            Assert.Equal(2, chart.Series.Count);

            unloaded[0]();
            Assert.Equal(1, handler.Disconnects);
            Assert.Empty(chart.Series);
            Assert.Equal([false, false], connectedAtRemoval);
        }
        finally
        {
            (RemovedViews.IsLoaded, RemovedViews.AtNextUnloaded) = (isLoaded, atNext);
        }
    }

    // H4: a remount of the same native in the same pass (a descriptor that hands out one view) keeps the replacement's
    // collection and single slots. Mutant: no ownership check when the clear runs.
    [Fact]
    public void ASameNativeRemount_KeepsTheReplacementsCollection_AndItsSingleSlots()
    {
        var shared = new FakeChart();
        var registry = MauiHandlers.CreateRegistry()
            .Register(ObjectDescriptor.Create<FakeSeriesElement, FakeSeries>().Property(FakeSeries.LabelProperty, static e => e.Label))
            .Register(new ControlDescriptor<FakeChartElement, FakeChart>(_ => shared).WithChildren(new Slots<FakeChartElement, FakeChart>()
                .ControlsView("Body", static e => e.Body, static (c, v) => c.Body = v)
                .Collection<FakeSeries>("Series", static e => e.Series, static c => c.Series)));
        var host = new TestHost(registry);
        host.Render(VStack(new FakeChartElement { Body = Label("one"), Series = [S("a"), S("b")] } with { Key = "1" }));
        host.Render(VStack(new FakeChartElement { Body = Label("two"), Series = [S("c")] } with { Key = "2" }));
        Assert.Equal(["c"], shared.Series.Select(x => x.Label));
        Assert.Equal("two", Assert.IsType<Microsoft.Maui.Controls.Label>(shared.Body).Text);
    }

    // Verification V5/V6: a deferred release still waiting for the disconnect when a later pass mounts the same native
    // again: the claim ends the wait and its subscription (which would otherwise keep the old host node alive as long as
    // the native), and the disconnect after it keeps the replacement's items. Mutants: no cancel at the claim (still
    // waiting); a cancel that doesn't unsubscribe (the old node survives a collection); neither the unsubscribe nor the
    // ownership check at the disconnect (the replacement's items are emptied). Positive controls: waiting, and the old
    // node held, before the remount.
    [Fact]
    public void ARemountBeforeADeferredReleasesDisconnect_EndsTheWait_AndKeepsTheReplacementsItems()
    {
        var shared = new FakeChart();
        var unloaded = new List<Action>();
        var (isLoaded, atNext) = (RemovedViews.IsLoaded, RemovedViews.AtNextUnloaded);
        RemovedViews.IsLoaded = view => ReferenceEquals(view, shared) || isLoaded(view);
        RemovedViews.AtNextUnloaded = (view, action) =>
        {
            if (ReferenceEquals(view, shared)) unloaded.Add(action);
            else atNext(view, action);
        };
        try
        {
            var registry = MauiHandlers.CreateRegistry()
                .Register(ObjectDescriptor.Create<FakeSeriesElement, FakeSeries>().Property(FakeSeries.LabelProperty, static e => e.Label))
                .Register(new ControlDescriptor<FakeChartElement, FakeChart>(_ => shared).WithChildren(new Slots<FakeChartElement, FakeChart>()
                    .Collection<FakeSeries>("Series", static e => e.Series, static c => c.Series)));
            var host = new TestHost(registry);
            host.Render(VStack(Label("x"), new FakeChartElement { Series = [S("a"), S("b")] }));
            var handler = new CountingViewHandler();
            shared.Handler = handler;
            handler.SetVirtualView(shared);
            var oldNode = WeakOwner(shared);

            host.Render(VStack(Label("x")));
            Assert.Single(unloaded);
            Assert.True(PendingCollectionClears.IsWaiting(shared));
            Assert.False(Collected(oldNode));

            host.Render(VStack(Label("x"), new FakeChartElement { Series = [S("c")] }));
            Assert.Equal(["c"], shared.Series.Select(x => x.Label));
            Assert.False(PendingCollectionClears.IsWaiting(shared));
            Assert.True(Collected(oldNode));

            shared.Handler = null;
            Assert.Equal(["c"], shared.Series.Select(x => x.Label));
        }
        finally
        {
            (RemovedViews.IsLoaded, RemovedViews.AtNextUnloaded) = (isLoaded, atNext);
        }
    }

    // Verification X2: an earlier HandlerChanged subscriber that mounts the native again during the Handler -> null
    // dispatch: the claim unsubscribes the deferred clear, but the in-flight multicast still calls it, and only its
    // ownership check keeps the replacement's items. Mutant: no ownership check at the disconnect (V5b: the items are
    // emptied). Positive controls: the remount ran inside the dispatch, and the clear was waiting before it.
    [Fact]
    public void ARemountInsideTheDisconnectDispatch_KeepsTheReplacementsItems()
    {
        var shared = new FakeChart();
        var unloaded = new List<Action>();
        var (isLoaded, atNext) = (RemovedViews.IsLoaded, RemovedViews.AtNextUnloaded);
        RemovedViews.IsLoaded = view => ReferenceEquals(view, shared) || isLoaded(view);
        RemovedViews.AtNextUnloaded = (view, action) =>
        {
            if (ReferenceEquals(view, shared)) unloaded.Add(action);
            else atNext(view, action);
        };
        try
        {
            var registry = MauiHandlers.CreateRegistry()
                .Register(ObjectDescriptor.Create<FakeSeriesElement, FakeSeries>().Property(FakeSeries.LabelProperty, static e => e.Label))
                .Register(new ControlDescriptor<FakeChartElement, FakeChart>(_ => shared).WithChildren(new Slots<FakeChartElement, FakeChart>()
                    .Collection<FakeSeries>("Series", static e => e.Series, static c => c.Series)));
            var host = new TestHost(registry);
            host.Render(VStack(Label("x"), new FakeChartElement { Series = [S("a"), S("b")] }));
            var handler = new CountingViewHandler();
            shared.Handler = handler;
            handler.SetVirtualView(shared);
            var remountedInDispatch = false;
            // Subscribed before the removal, so it runs before the deferred clear in the same dispatch.
            shared.HandlerChanged += (_, _) =>
            {
                if (shared.Handler is not null || remountedInDispatch) return;
                remountedInDispatch = true;
                host.Render(VStack(Label("x"), new FakeChartElement { Series = [S("c")] }));
            };

            host.Render(VStack(Label("x")));
            Assert.True(PendingCollectionClears.IsWaiting(shared));

            shared.Handler = null;
            Assert.True(remountedInDispatch);
            Assert.Equal(["c"], shared.Series.Select(x => x.Label));
        }
        finally
        {
            (RemovedViews.IsLoaded, RemovedViews.AtNextUnloaded) = (isLoaded, atNext);
        }
    }

    [global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference WeakOwner(object native) => new(MountRecords.Owner(native) ?? throw new InvalidOperationException("no owner"));

    private static bool Collected(WeakReference reference)
    {
        for (var i = 0; i < 3 && reference.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        return !reference.IsAlive;
    }
}

// ── Review H2: WG7d's template views are child roots of the element ─────────────────────────────────────
public sealed class FakeTemplated : ContentView
{
    public DataTemplate? ItemTemplate { get; set; }
}

public sealed record FakeTemplatedElement : ViewElement
{
    public Func<object?, Element?>? ItemTemplate { get; init; }
}


public class TemplateSlotTests
{
    internal static readonly ControlDescriptor<FakeTemplatedElement, FakeTemplated> Descriptor =
        ControlDescriptor.Create<FakeTemplatedElement, FakeTemplated>().Template(static e => e.ItemTemplate, static (c, v) => c.ItemTemplate = v);

    private static ElementHandlerRegistry Registry() => MauiHandlers.CreateRegistry().Register(Descriptor);

    private static readonly Func<object?, Element?> Row = static item => item switch
    {
        Item i => Component<ItemRow, Item>(i),
        "throw" => throw new InvalidOperationException("template failed"),
        _ => null,
    };

    private static ContentView Realize(FakeTemplated control, object? item)
    {
        var view = Assert.IsAssignableFrom<ContentView>(control.ItemTemplate!.CreateContent());
        view.BindingContext = item;
        return view;
    }

    private static string? Text(ContentView view) => (view.Content as Microsoft.Maui.Controls.Label)?.Text;

    // Renders its item, inherits the context provided above the element, keeps state when bound to another item, and
    // renders nothing for null. Mutant: a standalone top root per view (no context, so the accent reads "none").
    [Fact]
    public void ATemplateView_RendersItsItem_WithTheContextAbove_KeepsStateOnARebind_AndNullIsEmpty()
    {
        var host = new TestHost(Registry()).Render(Accent.Color.Provide("red", new FakeTemplatedElement { ItemTemplate = Row }));
        var control = host.View<FakeTemplated>();
        var view = Realize(control, new Item("a", "A"));
        Assert.Equal("A red 0", Text(view));
        ItemRow.SetCount["a"](5);
        host.Scheduler.Drain();
        Assert.Equal("A red 5", Text(view));
        view.BindingContext = new Item("b", "B");
        Assert.Equal("B red 5", Text(view));
        view.BindingContext = "nothing";
        Assert.Null(view.Content);
    }

    // A throwing template reaches the error boundary above the element instead of escaping into the control's binding.
    // Mutant: the render called unguarded (it throws out of BindingContext's setter).
    [Fact]
    public void AThrowingTemplate_ReachesTheBoundaryAboveTheElement()
    {
        var host = new TestHost(Registry()).Render(VStack(ErrorBoundary(new FakeTemplatedElement { ItemTemplate = Row }, e => Label("fallback: " + e.Message))));
        var control = Assert.IsType<FakeTemplated>(Assert.IsType<VerticalStackLayout>(host.RootView)[0]);
        var view = Realize(control, "throw");
        host.Scheduler.Drain();
        Assert.Null(view.Content);
        Assert.Equal("fallback: template failed", Assert.IsType<Microsoft.Maui.Controls.Label>(Assert.IsType<VerticalStackLayout>(host.RootView)[0]).Text);
    }

    // The views' trees unmount with the element; a null item unmounts a view's tree. Mutant: no unmount with the element.
    [Fact]
    public void TheTemplateViews_UnmountWithTheElement()
    {
        var host = new TestHost(Registry()).Render(VStack(new FakeTemplatedElement { ItemTemplate = Row }));
        var control = Assert.IsType<FakeTemplated>(Assert.IsType<VerticalStackLayout>(host.RootView)[0]);
        var (one, two) = (Realize(control, new Item("u1", "U1")), Realize(control, new Item("u2", "U2")));
        Assert.Equal(2, Descriptor.LiveTemplateViews(control));
        two.BindingContext = null;
        Assert.Equal(1, Descriptor.LiveTemplateViews(control));
        host.Render(VStack());
        Assert.Equal(0, Descriptor.LiveTemplateViews(control));
        Assert.Null(one.Content);
    }

    // Verification V2: a view is the element's from its first bind, not from its creation: views created A then B and
    // only A bound still unmount with the element. Mutant: views tracked at creation with only the latest kept (A's tree
    // outlives the element). Positive control: A renders while mounted.
    [Fact]
    public void AViewCreatedBeforeAnother_AndBoundAfter_UnmountsWithTheElement()
    {
        var host = new TestHost(Registry()).Render(VStack(new FakeTemplatedElement { ItemTemplate = Row }));
        var control = Assert.IsType<FakeTemplated>(Assert.IsType<VerticalStackLayout>(host.RootView)[0]);
        var a = Assert.IsAssignableFrom<ContentView>(control.ItemTemplate!.CreateContent());
        _ = control.ItemTemplate!.CreateContent();
        a.BindingContext = new Item("ca", "CA");
        Assert.Equal("CA none 0", Text(a));
        Assert.Equal(1, Descriptor.LiveTemplateViews(control));
        host.Render(VStack());
        Assert.Null(a.Content);
        Assert.Equal(0, Descriptor.LiveTemplateViews(control));
    }

    // Verification V2: a template replaced (a render function made anew each render) ends its views' trees, and a view of
    // the replaced template renders nothing when bound again; the new template's views render. Mutant: no retirement (the
    // old view keeps its tree, one per item per render).
    [Fact]
    public void AReplacedTemplate_EndsItsViewsTrees()
    {
        var host = new TestHost(Registry()).Render(VStack(new FakeTemplatedElement { ItemTemplate = new Func<object?, Element?>(Row.Invoke) }));
        var control = Assert.IsType<FakeTemplated>(Assert.IsType<VerticalStackLayout>(host.RootView)[0]);
        var old = Realize(control, new Item("r1", "R1"));
        Assert.Equal("R1 none 0", Text(old));

        host.Render(VStack(new FakeTemplatedElement { ItemTemplate = new Func<object?, Element?>(Row.Invoke) }));
        Assert.Null(old.Content);
        Assert.Equal(0, Descriptor.LiveTemplateViews(control));
        old.BindingContext = new Item("r2", "R2");
        Assert.Null(old.Content);
        Assert.Equal(0, Descriptor.LiveTemplateViews(control));

        var fresh = Realize(control, new Item("r3", "R3"));
        Assert.Equal("R3 none 0", Text(fresh));
        Assert.Equal(1, Descriptor.LiveTemplateViews(control));
    }

    [Fact]
    public void Template_RejectsNullArguments()
    {
        var descriptor = ControlDescriptor.Create<FakeTemplatedElement, FakeTemplated>();
        Assert.Throws<ArgumentNullException>(() => descriptor.Template(null!, static (c, v) => c.ItemTemplate = v));
        Assert.Throws<ArgumentNullException>(() => descriptor.Template(static e => e.ItemTemplate, null!));
    }
}

// ── Review L6: a non-visual element's ref ───────────────────────────────────────────────────────────────
public class ObjectRefTests
{
    // Mutant: ObjectElement not a ref target (the ref stays null).
    [Fact]
    public void AnObjectElementsRef_NamesItsObject_WhileMounted()
    {
        var pin = TypedElementRef.Create<FakeSeries>();
        var host = new TestHost(WrapperSlotTests.Registry(direct: false));
        host.Render(new FakeChartElement { Series = [new FakeSeriesElement("a").Ref(pin)] });
        var chart = host.View<FakeChart>();
        Assert.Same(chart.Series[0], pin.Current);
        host.Render(new FakeChartElement());
        Assert.Null(pin.Current);
    }
}
