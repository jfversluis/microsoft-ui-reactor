using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using ControlsLayout = Microsoft.Maui.Controls.Layout;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MauiStack = Microsoft.Maui.Controls.VerticalStackLayout;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 905 §2.11.1: the bridge topology, insertion semantics, lifecycle and <see cref="ReactorVisualTree"/>.</summary>
[Collection(nameof(GlobalLookState))]
public sealed class BridgeTests : IDisposable
{
    public BridgeTests()
    {
        BridgeTopology.ResetForTests();
        StyleShields.ResetForTests();
        LookReports.ResetForTests();
    }

    public void Dispose()
    {
        BridgeTopology.ResetForTests();
        StyleShields.CurrentApplication = static () => Application.Current;
        StyleShields.ResetForTests();
        LookReports.Observer = null;
        LookReports.ResetForTests();
    }

    private static TestHost Host() => new(DirectHandlers.CreateRegistry());

    private static IReadOnlyList<Microsoft.Maui.Controls.Element> Logical(Microsoft.Maui.Controls.Element element) =>
        ((IElementController)element).LogicalChildren;

    // Layouts and bridges are enumerable, so xUnit's structural equality would call two empty ones equal: compare
    // by reference.
    private static void Same(IEnumerable<object?> expected, IEnumerable<object?> actual)
    {
        var e = expected.ToArray();
        var a = actual.ToArray();
        Assert.True(e.Length == a.Length && e.Zip(a).All(static p => ReferenceEquals(p.First, p.Second)),
            $"expected [{string.Join(", ", e.Select(Describe))}], actual [{string.Join(", ", a.Select(Describe))}]");
    }

    private static string Describe(object? node) => node switch
    {
        null => "null",
        ReactorBridge b => $"bridge({Describe(b.Presented)})",
        DirectLabel l => $"d:{l.Text}",
        Microsoft.Maui.Controls.VisualElement { AutomationId: { Length: > 0 } id } => id,
        _ => node.GetType().Name,
    };

    private static void Absent(object item, IEnumerable<object> collection) =>
        Assert.DoesNotContain(collection, x => ReferenceEquals(x, item));

    /// <summary>The logical slot each view should occupy: the view itself, or a direct view's bridge.</summary>
    private static object[] Slots(ControlsLayout layout) =>
        [.. layout.Select(static v => v is DirectView d ? d.Bridge! : (object)v)];

    // §2.1.10's tree through the direct registry: H (a Controls stack: OnTap needs Controls) → [A, D, C];
    // D → [B (Controls), E, F]; F → [G (Controls), I].
    private static Element Tree(string b = "B") =>
        VStack(Label("A"), VStack(Stepper(1).AutomationId(b), Label("E"), VStack(Stepper(2).AutomationId("G"), Label("I"))), Label("C")).OnTap(() => { });

    [Fact]
    public void Representation_ListsEverySlotOnce_InSlotOrder_EachParentItsEnumerator()
    {
        var host = Host().Render(Tree());
        var h = host.View<MauiStack>();
        var d = Assert.IsType<DirectStackLayout>(h[1]);
        var f = Assert.IsType<DirectStackLayout>(d[2]);

        var order = new List<IVisualTreeElement>();
        var mismatches = new List<string>();
        void Walk(IVisualTreeElement node, IVisualTreeElement? by)
        {
            order.Add(node);
            if (by is not null && !ReferenceEquals(node.GetVisualParent(), by)) mismatches.Add(node.ToString()!);
            foreach (var child in node.GetVisualChildren()) Walk(child, node);
        }
        Walk(h, null);

        // A direct child of the Controls stack is enumerated as its bridge; F has a Controls descendant, so it is too.
        Same([h, ((DirectView)h[0]).Bridge, d.Bridge, d[0], d[1], f.Bridge, f[0], f[1], ((DirectView)h[2]).Bridge], order);
        Assert.Empty(mismatches);
        Assert.Equal(order.Count, order.Distinct(ReferenceEqualityComparer.Instance).Count());
        // Normalized, every node is a real view.
        Same([h, h[0], d, d[0], d[1], f, f[0], f[1], h[2]], order.Select(ReactorVisualTree.Resolve));
    }

    [Fact]
    public void ALeafBridge_EnumeratesNothing_AndCarriesTheViewsAutomationId()
    {
        var host = Host().Render(VStack(Label("A"), Label("leaf").AutomationId("leaf-id"), Image((ImageSource?)null)).OnTap(() => { }));
        var h = host.View<MauiStack>();
        Same(Slots(h), Logical(h));
        foreach (var view in h.OfType<DirectView>())
        {
            Assert.Empty(((IVisualTreeElement)view.Bridge!).GetVisualChildren());
            Assert.Same(h, ((IVisualTreeElement)view.Bridge!).GetVisualParent());
        }
        Assert.Equal("leaf-id", ((DirectView)h[1]).Bridge!.AutomationId);
    }

    [Fact]
    public void ControlsViewsInsideDirectLayouts_InheritThroughTheBridges()
    {
        var host = Host().Render(Tree());
        var h = host.View<MauiStack>();
        var d = (DirectStackLayout)h[1];
        var b = (Microsoft.Maui.Controls.Stepper)d[0];
        var g = (Microsoft.Maui.Controls.Stepper)((DirectStackLayout)d[2])[0];

        h.BindingContext = "ctx";
        Assert.Equal("ctx", b.BindingContext);
        Assert.Equal("ctx", g.BindingContext);
        h.BindingContext = "ctx2";
        Assert.Equal("ctx2", g.BindingContext);

        // MAUI's own propagation reaches every bridge through the stock enumeration: no pull (rule 6).
        h.IsEnabled = false;
        Assert.False(b.IsEnabled);
        Assert.False(g.IsEnabled);
        h.IsEnabled = true;
        Assert.True(g.IsEnabled);

        h.InputTransparent = true;
        Assert.True(b.InputTransparent);
        Assert.True(g.InputTransparent);
        h.CascadeInputTransparent = false;
        Assert.False(g.InputTransparent);
    }

    [Fact]
    public void ImplicitStylesReachControlsViewsInsideDirectLayouts()
    {
        var style = new Style(typeof(Microsoft.Maui.Controls.Stepper));
        style.Setters.Add(new Setter { Property = Microsoft.Maui.Controls.Stepper.IncrementProperty, Value = 7.0 });
        var page = new ContentPage();
        page.Resources.Add(style);
        var host = new TestHost(DirectHandlers.CreateRegistry()) { RootNativeChanged = native => page.Content = native as View };
        host.Render(Tree());
        var d = (DirectStackLayout)host.View<MauiStack>()[1];
        Assert.Equal(7.0, ((Microsoft.Maui.Controls.Stepper)d[0]).Increment);
    }

    private static void UseSemantics(bool elementCount)
    {
        BridgeTopology.ResetForTests(elementCount ? InsertSemantics.ElementCount : InsertSemantics.ViewIndex);
        if (elementCount)
        {
            // A fixed dotnet/maui#40758: the logical index counts the Element views before the index.
            BridgeTopology.InsertOverride = static (layout, index, view) =>
            {
                layout.Insert(index, view);
                if (view is not Microsoft.Maui.Controls.Element element) return;
                var elements = layout.Take(index).Count(static v => v is Microsoft.Maui.Controls.Element);
                layout.RemoveLogicalChild(element);
                layout.InsertLogicalChild(elements, element);
            };
        }
    }

    public sealed record MixedProps(string[] Items);

    public sealed class Mixed : Component<MixedProps>
    {
        // Keys starting with "d" render a direct label, others a Controls stepper; OnTap keeps the stack Controls.
        public override Element Render() =>
            VStack([.. Props.Items.Select(static k => (k.StartsWith('d') ? (Element)Label(k) : Stepper(k.Length).AutomationId(k)).WithKey(k))]).OnTap(() => { });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MixedLayouts_InsertRemoveMove_KeepSlotsAligned_AndNeverTouchUnaffectedSiblings(bool elementCount)
    {
        UseSemantics(elementCount);
        var host = Host().Render(Component<Mixed, MixedProps>(new(["d1", "c1", "d2", "c2"])));
        var h = host.View<MauiStack>();
        var parentChanges = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        void Watch()
        {
            foreach (var view in h)
                if (view is Microsoft.Maui.Controls.Element e && !parentChanges.ContainsKey(e))
                {
                    parentChanges[e] = 0;
                    e.ParentChanged += (_, _) => parentChanges[e]++;
                }
        }
        Watch();
        var c1 = h[1];

        string[][] steps =
        [
            ["c0", "d1", "c1", "d2", "c2"],          // an Element before a direct view
            ["c0", "d1", "d0", "c1", "d2", "c2"],    // a direct view between
            ["c0", "d1", "d0", "c1", "c3", "d2", "c2"],
            ["c0", "d0", "c1", "c3", "d2", "c2"],    // a direct view removed
            ["c0", "d0", "c1", "c3", "c2"],
            ["c2", "c3", "c1", "d0", "c0"],          // a reverse
            ["c2", "d5", "d6", "c3", "c1", "d0", "c0"],
        ];
        for (var i = 0; i < steps.Length; i++)
        {
            host.Render(Component<Mixed, MixedProps>(new(steps[i])));
            host.Scheduler.Drain();
            Assert.Equal(steps[i], h.Select(static v => v is DirectLabel l ? l.Text : ((Microsoft.Maui.Controls.VisualElement)v).AutomationId).ToArray());
            Same(Slots(h), Logical(h));
            // c1 is never removed or re-added by the first five steps; the reverse moves it, like any keyed move.
            if (i == 4) Assert.Equal(0, parentChanges[c1]);
        }
    }

    /// <summary>
    /// A layout's native child operations, per view: what MAUI's <c>Layout</c> sends its handler for each add, insert
    /// and removal (the platform's add and remove at a position).
    /// </summary>
    private sealed class NativeOps : IViewHandler
    {
        public readonly Dictionary<object, (int Adds, int Removes)> PerView = new(ReferenceEqualityComparer.Instance);

        public (int Adds, int Removes) Of(object view) => PerView.TryGetValue(view, out var ops) ? ops : default;

        public int Adds => PerView.Values.Sum(static o => o.Adds);
        public int Removes => PerView.Values.Sum(static o => o.Removes);

        public void Invoke(string command, object? args = null)
        {
            if (args is not Microsoft.Maui.Handlers.LayoutHandlerUpdate update) return;
            var (adds, removes) = Of(update.View);
            PerView[update.View] = command switch
            {
                nameof(ILayoutHandler.Add) or nameof(ILayoutHandler.Insert) => (adds + 1, removes),
                nameof(ILayoutHandler.Remove) => (adds, removes + 1),
                _ => throw new InvalidOperationException($"unexpected {command}"),
            };
        }

        public void Clear() => PerView.Clear();

        public bool HasContainer { get; set; }
        public object? ContainerView => null;
        public IView? VirtualView { get; private set; }
        IElement? IElementHandler.VirtualView => VirtualView;
        public object? PlatformView => null;
        public IMauiContext? MauiContext => null;
        public Size GetDesiredSize(double widthConstraint, double heightConstraint) => Size.Zero;
        public void PlatformArrange(Rect frame) { }
        public void SetMauiContext(IMauiContext mauiContext) { }
        public void SetVirtualView(IElement view) => VirtualView = (IView)view;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() => VirtualView = null;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeOperations_NInsertsAreNAdds_AKeyedMoveIsOneRemoveAndOneAdd_UnaffectedSiblingsSeeNone(bool elementCount)
    {
        UseSemantics(elementCount);
        var host = Host().Render(Component<Mixed, MixedProps>(new(["d1", "c1", "d2", "c2"])));
        var h = host.View<MauiStack>();
        var ops = new NativeOps();
        h.Handler = ops;
        object[] Views() => [.. h];
        var before = Views();

        // Three inserts, direct and Controls, between and around existing siblings.
        host.Render(Component<Mixed, MixedProps>(new(["d3", "d1", "c1", "c3", "d2", "d4", "c2"])));
        Assert.Equal((3, 0), (ops.Adds, ops.Removes));
        foreach (var sibling in before) Assert.Equal((0, 0), ops.Of(sibling));

        // A keyed move of a direct view, then of a Controls view: one remove and one add each, on it alone.
        foreach (var (order, moved) in new[] { (new[] { "d2", "d3", "d1", "c1", "c3", "d4", "c2" }, 4), (new[] { "d2", "c2", "d3", "d1", "c1", "c3", "d4" }, 6) })
        {
            var views = Views();
            var target = views[moved];
            ops.Clear();
            host.Render(Component<Mixed, MixedProps>(new(order)));
            Assert.Equal((1, 1), ops.Of(target));
            Assert.Equal((1, 1), (ops.Adds, ops.Removes));
            foreach (var sibling in views.Where(v => !ReferenceEquals(v, target))) Assert.Equal((0, 0), ops.Of(sibling));
        }
        Same(Slots(h), Logical(h));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFirstDirectChild_IsOneInsertion_AndNoSiblingChangesParent(bool elementCount)
    {
        UseSemantics(elementCount);
        var host = Host().Render(Component<Mixed, MixedProps>(new(["c1", "c2", "c3"])));
        var h = host.View<MauiStack>();
        var changes = 0;
        foreach (var view in h) ((Microsoft.Maui.Controls.Element)view).ParentChanged += (_, _) => changes++;

        host.Render(Component<Mixed, MixedProps>(new(["c1", "d1", "c2", "c3"])));

        Assert.Same(h, host.View<MauiStack>());
        Assert.Equal(0, changes);
        Same(Slots(h), Logical(h));
        // Positive control: inserting an Element after the direct child also lands in its slot.
        host.Render(Component<Mixed, MixedProps>(new(["c1", "d1", "c0", "c2", "c3"])));
        Same(Slots(h), Logical(h));
    }

    [Fact]
    public void WithoutReplacement_ElementCountSemantics_Misorder()
    {
        // Positive control for the re-placement: MAUI's own index under Element-count semantics lands an Element
        // before a bridge.
        var layout = new MauiStack();
        var d = new DirectLabel();
        layout.Add(d);
        layout.AddLogicalChild(ReactorBridge.Create(d));
        var a = new MauiLabel();
        layout.Add(a);
        var e = new MauiLabel();
        layout.Insert(1, e);
        layout.RemoveLogicalChild(e);
        layout.InsertLogicalChild(0, e);
        Assert.NotSame(e, Logical(layout)[1]);
    }

    [Fact]
    public void TheProbe_ClassifiesBothSemantics_AndReportsAnythingElseOnce()
    {
        Assert.Equal(InsertSemantics.ViewIndex, BridgeTopology.Probe(static (l, i, v) => l.Insert(i, v)));
        Assert.Equal(InsertSemantics.ElementCount, BridgeTopology.Probe(static (l, i, v) =>
        {
            l.Insert(i, v);
            var element = (Microsoft.Maui.Controls.Element)v;
            l.RemoveLogicalChild(element);
            l.InsertLogicalChild(0, element);
        }));
        var reports = new List<string>();
        LookReports.Observer = (operation, _) => reports.Add(operation);
        Assert.Equal(InsertSemantics.Unknown, BridgeTopology.Probe(static (_, _, _) => throw new InvalidOperationException()));
        Assert.Equal(InsertSemantics.Unknown, BridgeTopology.Probe(static (_, _, _) => { }));
        Assert.Single(reports);
        // MAUI 11 itself.
        Assert.Equal(InsertSemantics.ViewIndex, BridgeTopology.Semantics);
    }

    [Fact]
    public void Lifecycle_RemovedViewsLeaveEveryLogicalList_AndRetiredBridgesAreCollected()
    {
        var host = Host().Render(Tree());
        var h = host.View<MauiStack>();
        var d = (DirectStackLayout)h[1];
        var f = (DirectStackLayout)d[2];
        var b = (Microsoft.Maui.Controls.Stepper)d[0];
        var bridgeD = d.Bridge!;
        var bridgeF = f.Bridge!;

        // F removed from D: its bridge leaves D's bridge, and is retired with F's unmount.
        host.Render(VStack(Label("A"), VStack(Stepper(1).AutomationId("B"), Label("E")), Label("C")).OnTap(() => { }));
        Absent(bridgeF, Logical(bridgeD));
        Assert.Null(bridgeF.Parent);
        Assert.Null(ReactorVisualTree.Resolve(bridgeF));
        Assert.True(ReactorVisualTree.IsBridge(bridgeF));
        Assert.Empty(Logical(bridgeF));

        // D removed from H: D's bridge leaves H, B leaves D's bridge.
        host.Render(VStack(Label("A"), Label("C")).OnTap(() => { }));
        Absent(bridgeD, Logical(h));
        Assert.Null(bridgeD.Parent);
        Assert.Null(b.Parent);
        Same(Slots(h), Logical(h));
        // Toggling H reaches nothing retired.
        var toggled = 0;
        bridgeD.PropertyChanged += (_, _) => toggled++;
        b.PropertyChanged += (_, _) => toggled++;
        h.IsEnabled = false;
        h.BindingContext = "x";
        Assert.Equal(0, toggled);
    }

    [Fact]
    public void RetiredBridges_AreCollectable()
    {
        var (host, weak) = MountAndRemove();
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.False(weak.TryGetTarget(out _));
        GC.KeepAlive(host);

        static (TestHost, WeakReference<ReactorBridge>) MountAndRemove()
        {
            var host = Host().Render(Tree());
            var d = (DirectStackLayout)host.View<MauiStack>()[1];
            var weak = new WeakReference<ReactorBridge>(d.Bridge!);
            host.Render(VStack(Label("A"), Label("C")).OnTap(() => { }));
            return (host, weak);
        }
    }

    [Fact]
    public void ALiveBridge_IsNotCollected()
    {
        var host = Host().Render(Tree());
        var weak = new WeakReference<ReactorBridge>(((DirectStackLayout)host.View<MauiStack>()[1]).Bridge!);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Assert.True(weak.TryGetTarget(out _));
        GC.KeepAlive(host);
    }

    [Fact]
    public void ADirectLayoutLosingItsLastControlsChild_RetiresItsBridge_WhenNotInAControlsSlot()
    {
        var host = Host().Render(ScrollView(VStack(Label("x"), VStack(Stepper(1)))));
        var outer = (DirectStackLayout)((Grid)host.View<ScrollView>().Content!)[0];
        var inner = (DirectStackLayout)outer[1];
        var innerBridge = inner.Bridge!;
        Assert.Same(outer.Bridge, innerBridge.Parent);

        host.Render(ScrollView(VStack(Label("x"), VStack(Label("y")))));

        Assert.Null(inner.Bridge);
        Assert.Null(innerBridge.Parent);
        // The outer layout keeps its bridge: it is in a Controls slot (the scroll view's host).
        Assert.NotNull(outer.Bridge);
        Assert.Empty(Logical(outer.Bridge!));
    }

    [Fact]
    public void Resolve_Contract()
    {
        Assert.Null(ReactorVisualTree.Resolve(null));
        Assert.False(ReactorVisualTree.IsBridge(null));
        var host = Host().Render(Tree());
        var h = host.View<MauiStack>();
        var d = (DirectStackLayout)h[1];
        var b = (Microsoft.Maui.Controls.Stepper)d[0];
        // Pass-through, the same reference.
        Assert.Same(h, ReactorVisualTree.Resolve(h));
        Assert.Same(d, ReactorVisualTree.Resolve(d));
        Assert.Same(b, ReactorVisualTree.Resolve(b));
        // A live bridge resolves to its view; idempotent.
        Assert.Same(d, ReactorVisualTree.Resolve(d.Bridge));
        Assert.Same(d, ReactorVisualTree.Resolve(ReactorVisualTree.Resolve(d.Bridge)));
        // Parents aren't rewritten: B's parent is the bridge, which resolves to D.
        var parent = ((IVisualTreeElement)b).GetVisualParent();
        Assert.True(ReactorVisualTree.IsBridge(parent));
        Assert.Same(d, ReactorVisualTree.Resolve(parent));
    }

    [Fact]
    public void ABridgeRefusesAHandler_AndALayoutPass()
    {
        var bridge = ReactorBridge.Create(new DirectLabel());
        var before = ReactorBridge.Materializations;
        Assert.Throws<InvalidOperationException>(() => bridge.Handler = new Microsoft.Maui.Handlers.LayoutHandler());
        Assert.Equal(before + 1, ReactorBridge.Materializations);
        var layoutCalls = ReactorBridge.LayoutCalls;
        Assert.Throws<InvalidOperationException>(() => ((Microsoft.Maui.ILayout)bridge).CrossPlatformMeasure(100, 100));
        Assert.Equal(layoutCalls + 1, ReactorBridge.LayoutCalls);
    }

    [Fact]
    public void MountingRendersAndRerendersNeverMaterializeABridge()
    {
        var materializations = ReactorBridge.Materializations;
        var layoutCalls = ReactorBridge.LayoutCalls;
        var host = Host().Render(Tree());
        host.Render(Tree("B2"));
        ((IVisualTreeElement)host.View<MauiStack>()).GetVisualTreeDescendants();
        Assert.Equal(materializations, ReactorBridge.Materializations);
        Assert.Equal(layoutCalls, ReactorBridge.LayoutCalls);
    }
}

/// <summary>Tests that change process-wide look state (shields, probe, reports) run one at a time.</summary>
[CollectionDefinition(nameof(GlobalLookState), DisableParallelization = true)]
public sealed class GlobalLookState;
