using System.Collections.ObjectModel;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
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
}

public sealed record FakeSeriesElement(string Label) : ObjectElement;

public sealed record FakeChartElement : ViewElement
{
    public Element? Body { get; init; }
    public Element? Header { get; init; }
    public Element?[] Series { get; init; } = [];
    public Element?[] Plain { get; init; } = [];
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
            .Collection<FakeSeries>("Plain", static e => e.Plain, static c => c.Plain)))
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

    [Fact]
    public void CollectionSync_LongestRun_IsAnIncreasingSubsequence_OfMaximalLength()
    {
        int[] values = [3, 0, 1, 4, 2, 5];
        var run = CollectionSync.LongestIncreasingRun(values).ToArray();
        Assert.Equal(4, run.Length);
        for (var i = 1; i < run.Length; i++) Assert.True(values[run[i - 1]] < values[run[i]]);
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
            if (LateEcho) _late.Enqueue(value);
            else SelectionChanged?.Invoke(this, value);
        }
    }

    /// <summary>Raises the queued events, as iOS does after the control loads.</summary>
    public void Flush()
    {
        while (_late.TryDequeue(out var value)) SelectionChanged?.Invoke(this, value);
    }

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
}

public class ArmedEchoTests
{
    internal static ControlDescriptor<FakeSegmentedElement, FakeSegmented> Descriptor() =>
        new ControlDescriptor<FakeSegmentedElement, FakeSegmented>(static e => new FakeSegmented { LateEcho = e.Late })
            .ControlledArmed<int?>(
                static e => e.SelectedIndex is not null,
                static e => e.SelectedIndex,
                static (c, v) => c.SelectedIndex = v,
                static (c, report) => c.SelectionChanged += (_, v) => report(v),
                static e => e.OnSelectedIndexChanged,
                static c => c.SelectedIndex);

    private sealed record Props(int Initial, bool Accept, bool Late, List<int?> Log);

    private sealed class App : Component<Props>
    {
        public static Action<int>? Set;

        public override Element Render()
        {
            var (value, setValue) = UseState(Props.Initial);
            Set = setValue;
            var log = Props.Log;
            var accept = Props.Accept;
            return new FakeSegmentedElement { SelectedIndex = value, Late = Props.Late, OnSelectedIndexChanged = v => { log.Add(v); if (accept && v is { } i) setValue(i); } };
        }
    }

    private static (TestHost Host, FakeSegmented View, List<int?> Log) Mount(bool late, bool accept = true, int initial = 0)
    {
        var log = new List<int?>();
        var host = new TestHost(MauiHandlers.CreateRegistry().Register(Descriptor())).Render(Component<App, Props>(new(initial, accept, late, log)));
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
