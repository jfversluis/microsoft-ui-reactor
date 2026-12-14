using Microsoft.Maui.Handlers;
using Microsoft.UI.Reactor.Animation;
using Microsoft.UI.Reactor.Maui.Animation;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;
using Microsoft.UI.Reactor.Maui.Tests.Animation;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MauiPage = Microsoft.Maui.Controls.Page;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>A flow port over a dictionary: a view is "connected" when it has an entry (spec 905 §4.7's recording stub).</summary>
internal sealed class RecordingFlowPort : IFlowPort
{
    public Dictionary<IView, NativeDirection> Attributes { get; } = new(ReferenceEqualityComparer.Instance);
    public List<(IView View, NativeDirection Direction)> Writes { get; } = [];
    public List<IView> Reads { get; } = [];
    public FlowDirection? ResolvedDirection { get; set; } = FlowDirection.RightToLeft;
    public bool Repairs => true;

    public bool TryRead(IView view, out NativeDirection direction)
    {
        Reads.Add(view);
        return Attributes.TryGetValue(view, out direction);
    }

    public void Write(IView view, NativeDirection direction)
    {
        Writes.Add((view, direction));
        Attributes[view] = direction;
    }

    public FlowDirection? Resolved(IView view) => ResolvedDirection;

    public HashSet<IView> Windowed { get; } = new(ReferenceEqualityComparer.Instance);

    public bool InWindow(IView view) => Windowed.Contains(view);
}

/// <summary>
/// An inclusion port whose natives are plain objects with flags, and whose promotion follows MAUI's (A8): a description
/// or hint makes a native an element (Apple) and important (Android); nothing ever demotes it.
/// </summary>
internal sealed class RecordingInclusionPort : IInclusionPort
{
    public Dictionary<object, InclusionFlags> Flags { get; } = new(ReferenceEqualityComparer.Instance);
    public List<string> Log { get; } = [];
    public InclusionFlags Default { get; set; } = new(false, false, 0);
    public bool InWindow { get; set; } = true;

    public InclusionFlags Read(object native) => Flags.TryGetValue(native, out var f) ? f : Default;

    public void Write(object native, InclusionFlags flags)
    {
        Log.Add("intrinsic");
        Flags[native] = flags;
    }

    public bool CanReadIntrinsic(object native) => InWindow;

    public InclusionFlags DocumentedDefault(object native)
    {
        Log.Add("default");
        return Default;
    }

    public void UnwindSemanticDelegate(object native) => Log.Add("unwind");

    /// <summary>Natives MAUI demotes itself (iOS's promoted layouts).</summary>
    public HashSet<object> SelfDemoting { get; } = new(ReferenceEqualityComparer.Instance);

    public bool DemotesItself(IView view, object native) => SelfDemoting.Contains(native);

    public void ApplyDeclared(object native, bool? inTree, bool? excluded)
    {
        Log.Add("declared");
        var f = Read(native);
        if (inTree is { } t) f = f with { Element = t, Importance = t ? 1 : 2 };
        if (excluded is { } e) f = f with { Hidden = e, Importance = e ? 4 : f.Importance };
        Flags[native] = f;
    }

    public void Isolate(object native)
    {
        Log.Add("isolate");
        Flags[native] = Read(native) with { Hidden = true, Importance = 4 };
    }

    /// <summary>MAUI's own mapping, between the seam's two halves: promotion, never demotion.</summary>
    public void Promote(object native, Semantics? semantics)
    {
        Log.Add("maui");
        if (!string.IsNullOrWhiteSpace(semantics?.Description) || !string.IsNullOrWhiteSpace(semantics?.Hint))
            Flags[native] = Read(native) with { Element = true, Importance = 1 };
    }
}

public sealed class FlowAndAccessibilityTests : IDisposable
{
    private readonly RecordingFlowPort _flow = new();
    private readonly RecordingInclusionPort _inclusion = new();

    public FlowAndAccessibilityTests()
    {
        FlowRepair.Port = _flow;
        Inclusion.Port = _inclusion;
        Inclusion.ResetForTests();
    }

    public void Dispose()
    {
        FlowRepair.Port = new PlatformFlowPort();
        Inclusion.Port = new PlatformInclusionPort();
        Inclusion.Observer = null;
        DirectView.Written = null;
        DirectView.MeasureInvalidated = null;
    }

    private static TestHost Controls() => new(MauiHandlers.CreateRegistry());
    private static TestHost Direct() => new(DirectHandlers.CreateRegistry());

    // ── The API (§4.3) ──────────────────────────────────────────────────────

    [Fact]
    public void MatchParent_StoresNull_AndTheAliasesSetOneSemanticFieldEach()
    {
        Assert.Null(Label("x").FlowDirection(FlowDirection.MatchParent).Modifiers!.FlowDirection);
        Assert.Equal(Label("x").Margin(1), Label("x").Margin(1).FlowDirection(FlowDirection.MatchParent));
        Assert.Equal(FlowDirection.RightToLeft, Label("x").FlowDirection(FlowDirection.RightToLeft).Modifiers!.FlowDirection);
        Assert.Equal(Page("p", null), Page("p", null).FlowDirection(FlowDirection.MatchParent));
        Assert.False(Label("x").AccessibilityHidden().Modifiers!.IsInAccessibleTree);
        Assert.True(Label("x").ExcludedWithChildren().Modifiers!.ExcludedWithChildren);

        var named = Label("x").Semantics("d", "h", SemanticHeadingLevel.Level2).AutomationName("n").HelpText("t");
        Assert.Equal(("n", "t", SemanticHeadingLevel.Level2), (named.Modifiers!.SemanticDescription, named.Modifiers.SemanticHint, named.Modifiers.SemanticHeadingLevel));
        Assert.Null(named.HeadingLevel(SemanticHeadingLevel.None).Modifiers!.SemanticHeadingLevel);
    }

    [Fact]
    public void Semantics_WritesOnlyTheFieldsItIsGiven_InEitherOrderWithTheAliases()
    {
        static (string?, string?, SemanticHeadingLevel?) Fields(ViewElement e) =>
            (e.Modifiers!.SemanticDescription, e.Modifiers.SemanticHint, e.Modifiers.SemanticHeadingLevel);
        Assert.Equal(("n", "h", SemanticHeadingLevel.Level1), Fields(Label("x").AutomationName("n").HeadingLevel(SemanticHeadingLevel.Level1).Semantics(hint: "h")));
        Assert.Equal(("n", "h", SemanticHeadingLevel.Level1), Fields(Label("x").Semantics(hint: "h").AutomationName("n").HeadingLevel(SemanticHeadingLevel.Level1)));
        // A field it is given replaces the alias's.
        Assert.Equal(("d", null, null), Fields(Label("x").AutomationName("n").Semantics("d")));
        // A blank name or hint is none, given through either form; a blank given to .Semantics clears an alias's.
        Assert.Equal((null, null, null), Fields(Label("x").Semantics("", " ")));
        Assert.Equal((null, null, null), Fields(Label("x").AutomationName(" ").HelpText("")));
        Assert.Equal((null, "h", null), Fields(Label("x").AutomationName("n").HelpText("h").Semantics("")));
    }

    // ── FD2, FD3: the value on both registries ─────────────────────────────

    [Fact]
    public void ControlsDirection_IsSetUpdatedAndClearedWithOneWriteEach()
    {
        var host = Controls().Render(Label("x").FlowDirection(FlowDirection.RightToLeft));
        var label = host.View<MauiLabel>();
        Assert.Equal(FlowDirection.RightToLeft, label.FlowDirection);
        var writes = 0;
        label.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(VisualElement.FlowDirection)) writes++; };
        host.Render(Label("x").FlowDirection(FlowDirection.LeftToRight));
        Assert.Equal((FlowDirection.LeftToRight, 1), (label.FlowDirection, writes));
        host.Render(Label("x").FlowDirection(FlowDirection.LeftToRight));
        Assert.Equal(1, writes);
        host.Render(Label("x"));
        Assert.False(label.IsSet(VisualElement.FlowDirectionProperty));
    }

    [Fact]
    public void DirectDirection_IsAFieldMappedOnce_AndInvalidatesMeasure()
    {
        var host = Direct().Render(Label("x").FlowDirection(FlowDirection.RightToLeft));
        var label = host.View<DirectLabel>();
        Assert.Equal(FlowDirection.RightToLeft, ((IView)label).FlowDirection);
        var mapped = new List<string>();
        label.Handler = new StubViewHandler { OnUpdateValue = mapped.Add };
        var invalidated = 0;
        DirectView.MeasureInvalidated = v => { if (ReferenceEquals(v, label)) invalidated++; };

        host.Render(Label("x").FlowDirection(FlowDirection.LeftToRight));
        Assert.Equal(1, mapped.Count(p => p == nameof(IView.FlowDirection)));
        Assert.True(invalidated >= 1);
        mapped.Clear();
        host.Render(Label("x").FlowDirection(FlowDirection.LeftToRight));
        Assert.DoesNotContain(nameof(IView.FlowDirection), mapped);
        host.Render(Label("x"));
        Assert.Equal(FlowDirection.MatchParent, ((IView)label).FlowDirection);
        Assert.Contains(nameof(IView.FlowDirection), mapped);
    }

    [Fact]
    public void TheBridge_CarriesADirectViewsDirection_ToItsControlsChildren()
    {
        Element Tree(FlowDirection? direction)
        {
            var stack = VStack(Label("tapped").OnTap(static () => { }));
            return direction is { } d ? stack.FlowDirection(d) : stack;
        }
        var host = Direct().Render(Tree(FlowDirection.RightToLeft));
        var stack = host.View<DirectStackLayout>();
        var child = Assert.IsType<MauiLabel>(stack[0]);
        var bridge = Assert.IsType<ReactorBridge>(child.Parent);
        Assert.Equal(FlowDirection.RightToLeft, bridge.FlowDirection);
        Assert.True(((IVisualElementController)child).EffectiveFlowDirection.HasFlag(EffectiveFlowDirection.RightToLeft));
        host.Render(Tree(null));
        Assert.False(bridge.IsSet(VisualElement.FlowDirectionProperty));
        Assert.False(((IVisualElementController)child).EffectiveFlowDirection.HasFlag(EffectiveFlowDirection.RightToLeft));
        Assert.Null(bridge.Handler);
    }

    // ── FD4: the walk ───────────────────────────────────────────────────────

    [Fact]
    public void TheWalk_ReachesEveryUnsetView_StopsAtExplicitOnes_AndNeverPrunesOnAMatch()
    {
        // A direct stack (the root, cleared to inherit) with: a direct label; a nested explicit LTR stack with a child; a
        // Controls layout (anchored) with a Controls label; and a direct stack whose attribute already matches, above a
        // label that doesn't.
        var host = Direct().Render(VStack(
            Label("a"),
            VStack(Label("b")).FlowDirection(FlowDirection.LeftToRight),
            VStack(Label("c")).OnTap(static () => { }),
            VStack(Label("d"))));
        var root = host.View<DirectStackLayout>();
        var a = root[0];
        var nested = (DirectStackLayout)root[1];
        var b = nested[0];
        var controls = (Microsoft.Maui.Controls.Layout)root[2];
        var c = controls[0];
        var matching = (DirectStackLayout)root[3];
        var d = matching[0];
        foreach (var view in new[] { a, nested, b, controls, c, matching, d }) _flow.Attributes[view] = NativeDirection.RightToLeft;
        _flow.Attributes[root] = NativeDirection.Unspecified;
        _flow.Attributes[matching] = NativeDirection.Unspecified;

        var written = FlowRepair.Walk(root);

        Assert.Equal(NativeDirection.Unspecified, _flow.Attributes[a]);
        Assert.Equal(NativeDirection.Unspecified, _flow.Attributes[controls]);
        Assert.Equal(NativeDirection.Unspecified, _flow.Attributes[c]);
        Assert.Equal(NativeDirection.Unspecified, _flow.Attributes[d]);
        // The explicit subtree is MAUI's own.
        Assert.Equal(NativeDirection.RightToLeft, _flow.Attributes[nested]);
        Assert.Equal(NativeDirection.RightToLeft, _flow.Attributes[b]);
        // Writes only where the attribute differed: the matching stack itself isn't written.
        Assert.Equal(4, written);
        Assert.DoesNotContain(_flow.Writes, w => ReferenceEquals(w.View, matching));
    }

    [Fact]
    public void TheWalk_ReachesRealizedCells_AndLateCellsTakeAnExplicitItemsViewsDirection()
    {
        var host = Controls().Render(CollectionView(new[] { "a", "b" }, s => s, s => Label(s)));
        var list = host.View<ReactorCollectionView>();
        var cell = (View)list.Host.CreateDataTemplate().CreateContent();
        _flow.Attributes[list] = NativeDirection.RightToLeft;
        _flow.Attributes[cell] = NativeDirection.Unspecified;

        FlowRepair.Walk(list);
        Assert.Equal(NativeDirection.RightToLeft, _flow.Attributes[cell]);

        // A late cell under an explicit items view, then under an unspecified one (zero writes; the first is the control).
        var late = (View)list.Host.CreateDataTemplate().CreateContent();
        late.Parent = list;
        _flow.Attributes[late] = NativeDirection.Unspecified;
        FlowRepair.AfterCellBind(late);
        Assert.Equal(NativeDirection.RightToLeft, _flow.Attributes[late]);
        _flow.Attributes[list] = NativeDirection.Unspecified;
        _flow.Attributes[late] = NativeDirection.LeftToRight;
        var before = _flow.Writes.Count;
        FlowRepair.AfterCellBind(late);
        Assert.Equal(before, _flow.Writes.Count);
    }

    [Fact]
    public void AShellChange_RestoresItsPagesDeclaredDirection_BeforeTheWalk()
    {
        Element Tree(FlowDirection? shellDirection, FlowDirection? pageDirection)
        {
            var page = pageDirection is { } p ? Page("A", Label("a")).FlowDirection(p) : Page("A", Label("a"));
            var shell = Shell(null, null, FlyoutItem(null, ShellTab("a", null, page)));
            return shellDirection is { } s ? shell.FlowDirection(s) : shell;
        }
        var host = Controls().Render(Tree(FlowDirection.RightToLeft, null));
        var shell = host.View<Microsoft.Maui.Controls.Shell>();
        var page = shell.Items[0].Items[0].Items.Select(c => ((IShellContentController)c).Page).Single();
        // iOS's Shell writes its own direction onto the page (A11).
        page.FlowDirection = FlowDirection.RightToLeft;
        host.Render(Tree(null, null));
        Assert.False(page.IsSet(VisualElement.FlowDirectionProperty));

        host.Render(Tree(FlowDirection.RightToLeft, FlowDirection.LeftToRight));
        page.FlowDirection = FlowDirection.RightToLeft;
        host.Render(Tree(null, FlowDirection.LeftToRight));
        Assert.Equal(FlowDirection.LeftToRight, page.FlowDirection);
    }

    // ── FD4 through the production call sites ──────────────────────────────

    public static IEnumerable<object[]> CallSites() => [["controls"], ["direct"], ["page"]];

    private static IView? FindById(object node, string id)
    {
        if (node is IView { AutomationId: var a } view && a == id) return view;
        var children = node is IVisualTreeElement visual ? visual.GetVisualChildren().Cast<object>() : [];
        if (node is Microsoft.Maui.Controls.ContentPage { Content: { } content }) children = children.Append(content);
        foreach (var child in children)
            if (FindById(child, id) is { } found) return found;
        return null;
    }

    [Theory]
    [MemberData(nameof(CallSites))]
    public void ADeclaredChange_WalksThroughTheRegistrysOwnCallSite_AndAMountOrAnEqualRenderDoesnt(string site)
    {
        Element Tree(FlowDirection? d)
        {
            var stack = VStack(Label("a").AutomationId("a"));
            if (site == "page")
                return d is { } p ? Page("p", stack).FlowDirection(p) : Page("p", stack);
            return d is { } v ? stack.FlowDirection(v) : stack;
        }
        var host = (site == "direct" ? Direct() : Controls()).Render(Tree(FlowDirection.RightToLeft));
        IView Child() => FindById(host.RootView!, "a")!;
        // The walk reads its root first: none at the mount (MAUI maps a fresh tree) nor at an equal render.
        var root = (IView)host.RootView!;
        Assert.DoesNotContain(root, _flow.Reads);
        host.Render(Tree(FlowDirection.RightToLeft));
        Assert.DoesNotContain(root, _flow.Reads);
        Assert.DoesNotContain(Child(), _flow.Reads);
        host.Render(Tree(null));
        Assert.Contains(root, _flow.Reads);
        Assert.Contains(Child(), _flow.Reads);
    }

    [Fact]
    public void AReactorCell_TakesItsListsDirection_WhenItConnects_AndWhenItBindsWithAHandler()
    {
        var host = Controls().Render(CollectionView(new[] { "a", "b" }, s => s, s => Label(s)));
        var list = host.View<ReactorCollectionView>();
        var cell = (View)list.Host.CreateDataTemplate().CreateContent();
        cell.Parent = list;
        _flow.Attributes[list] = NativeDirection.RightToLeft;
        _flow.Attributes[cell] = NativeDirection.Unspecified;
        // Connect: the handler arrives after the bind.
        cell.Handler = new StubViewHandler();
        Assert.Equal(NativeDirection.RightToLeft, _flow.Attributes[cell]);
        // A bind (a recycled cell takes another item) with its handler in place.
        _flow.Attributes[cell] = NativeDirection.Unspecified;
        cell.BindingContext = ((System.Collections.IEnumerable)list.ItemsSource).Cast<object>().First();
        Assert.Equal(NativeDirection.RightToLeft, _flow.Attributes[cell]);
    }

    [Fact]
    public void TheWalk_PassesThroughANodeWithoutAnAttribute_AndRemapsEachChangedTextViewsAlignment()
    {
        var host = Direct().Render(VStack(VStack(Label("deep").OnTap(static () => { }))));
        var root = host.View<DirectStackLayout>();
        var middle = (DirectStackLayout)root[0];
        var deep = middle[0];
        var remaps = new List<string>();
        ((IElement)deep).Handler = new StubViewHandler { OnUpdateValue = remaps.Add };
        _flow.Attributes[root] = NativeDirection.RightToLeft;
        // The middle stack has no native the port can read (no attribute): the walk still goes through it.
        _flow.Attributes[deep] = NativeDirection.LeftToRight;
        FlowRepair.Walk(root);
        Assert.Equal(NativeDirection.RightToLeft, _flow.Attributes[deep]);
        Assert.Equal([nameof(ITextAlignment.HorizontalTextAlignment)], remaps);
        // A walk with nothing to change remaps nothing.
        FlowRepair.Walk(root);
        Assert.Single(remaps);
    }

    [Fact]
    public void TheWalk_ReachesAShellPage_ThroughItsShellContentsLogicalChildren()
    {
        var page = new Microsoft.Maui.Controls.ContentPage { Content = new MauiLabel { Text = "in the page" } };
        var content = new Microsoft.Maui.Controls.ShellContent { ContentTemplate = new Microsoft.Maui.Controls.DataTemplate(() => page) };
        var shell = new Microsoft.Maui.Controls.Shell { Items = { new Microsoft.Maui.Controls.ShellItem { Items = { new Microsoft.Maui.Controls.ShellSection { Items = { content } } } } } };
        _ = ((IShellContentController)content).GetOrCreateContent();
        var label = (IView)page.Content;
        _flow.Attributes[shell] = NativeDirection.RightToLeft;
        _flow.Attributes[label] = NativeDirection.Unspecified;
        FlowRepair.Walk(shell);
        Assert.Equal(NativeDirection.RightToLeft, _flow.Attributes[label]);
    }

    // ── FD7: the anchored repair at arrange ───────────────────────────────

    [Fact]
    public void TheArrangeRepair_WritesUnsetControlsChildrenOnce_ReachesLeafBridges_AndSkipsExplicitOnes()
    {
        var host = Direct().Render(VStack(
            VStack(Label("leaf")).OnTap(static () => { }),
            Label("explicit").OnTap(static () => { }).FlowDirection(FlowDirection.LeftToRight),
            Label("direct"),
            Label("tapped").OnTap(static () => { })));
        var layout = host.View<DirectStackLayout>();
        var anchored = (Microsoft.Maui.Controls.Layout)layout[0];
        var leaf = anchored[0];
        var @explicit = layout[1];
        var remaps = new List<string>();
        ((IElement)leaf).Handler = new StubViewHandler { OnUpdateValue = remaps.Add };
        var tapped = layout[3];
        var tappedRemaps = new List<string>();
        ((IElement)tapped).Handler = new StubViewHandler { OnUpdateValue = tappedRemaps.Add };
        _flow.Attributes[tapped] = NativeDirection.Unspecified;
        _flow.Attributes[layout] = NativeDirection.RightToLeft;
        _flow.Attributes[anchored] = NativeDirection.Unspecified;
        _flow.Attributes[leaf] = NativeDirection.Unspecified;
        _flow.Attributes[@explicit] = NativeDirection.LeftToRight;

        ((Microsoft.Maui.ILayout)layout).CrossPlatformArrange(new Rect(0, 0, 300, 300));
        Assert.Equal(NativeDirection.RightToLeft, _flow.Attributes[anchored]);
        Assert.Equal(NativeDirection.RightToLeft, _flow.Attributes[leaf]);
        Assert.Equal(NativeDirection.LeftToRight, _flow.Attributes[@explicit]);
        Assert.Equal(3, _flow.Writes.Count);
        // Each changed text view's alignment is remapped once: an anchored label, and a leaf below an anchored layout.
        Assert.Equal([nameof(ITextAlignment.HorizontalTextAlignment)], tappedRemaps);
        Assert.Equal([nameof(ITextAlignment.HorizontalTextAlignment)], remaps);
        // The first arrange is the positive control; an unchanged re-arrange writes nothing.
        ((Microsoft.Maui.ILayout)layout).CrossPlatformArrange(new Rect(0, 0, 300, 300));
        Assert.Equal(3, _flow.Writes.Count);
        // Managed state is never written during the arrange.
        Assert.False(((BindableObject)anchored).IsSet(VisualElement.FlowDirectionProperty));
    }

    [Fact]
    public void TheConnectRepair_GivesAnAnchoredControlsViewItsDirectLayoutsAttribute_SoTheArrangeHasNothingLeft()
    {
        var host = Direct().Render(VStack(
            Label("tap").OnTap(static () => { }),
            Label("explicit").OnTap(static () => { }).FlowDirection(FlowDirection.LeftToRight),
            Label("direct")));
        var layout = host.View<DirectStackLayout>();
        var anchored = layout[0];
        var @explicit = layout[1];
        var direct = layout[2];
        _flow.Attributes[layout] = NativeDirection.RightToLeft;
        _flow.Attributes[anchored] = NativeDirection.Unspecified;
        _flow.Attributes[@explicit] = NativeDirection.LeftToRight;
        _flow.Attributes[direct] = NativeDirection.Unspecified;
        // A mapper standing for the handlers' own, its FlowDirection key MAUI's (nothing on a headless host).
        var mapper = new PropertyMapper<IView, IViewHandler> { [nameof(IView.FlowDirection)] = static (_, _) => { } };
        FlowRepair.Install([mapper]);

        foreach (var view in new[] { anchored, @explicit, direct })
            mapper.UpdateProperty(new StubViewHandler(), view, nameof(IView.FlowDirection));
        Assert.Equal(NativeDirection.RightToLeft, _flow.Attributes[anchored]);
        Assert.Equal(NativeDirection.LeftToRight, _flow.Attributes[@explicit]);
        Assert.Equal(NativeDirection.Unspecified, _flow.Attributes[direct]);
        Assert.Single(_flow.Writes);

        // A second mapping and the first arrange find nothing left to write.
        mapper.UpdateProperty(new StubViewHandler(), anchored, nameof(IView.FlowDirection));
        ((Microsoft.Maui.ILayout)layout).CrossPlatformArrange(new Rect(0, 0, 300, 300));
        Assert.Single(_flow.Writes);

        // In a window, a remap (a flip reaching it through the bridge) is left to the walk and the arrange.
        _flow.Windowed.Add(anchored);
        _flow.Attributes[anchored] = NativeDirection.Unspecified;
        mapper.UpdateProperty(new StubViewHandler(), anchored, nameof(IView.FlowDirection));
        Assert.Single(_flow.Writes);
    }

    [Fact]
    public void TheConnectRepair_RunsOncePerMappingPass_ThroughAViewMapperAndAConcreteOne()
    {
        var host = Direct().Render(VStack(Label("tap").OnTap(static () => { })));
        var layout = host.View<DirectStackLayout>();
        var anchored = layout[0];
        _flow.Attributes[layout] = NativeDirection.RightToLeft;
        _flow.Attributes[anchored] = NativeDirection.Unspecified;
        var parent = new PropertyMapper<IView, IViewHandler> { [nameof(IView.FlowDirection)] = static (_, _) => { } };
        var concrete = new PropertyMapper<IView, IViewHandler>(parent);
        FlowRepair.Install([parent, concrete]);
        concrete.UpdateProperty(new StubViewHandler(), anchored, nameof(IView.FlowDirection));
        Assert.Equal(1, _flow.Reads.Count(v => ReferenceEquals(v, anchored)));
        Assert.Equal(NativeDirection.RightToLeft, _flow.Attributes[anchored]);
    }

    [Fact]
    public void ALayoutWithoutControlsChildren_NeverReadsADirectionAtArrange()
    {
        var host = Direct().Render(VStack(Label("a"), Label("b")));
        var layout = host.View<DirectStackLayout>();
        _flow.Attributes[layout] = NativeDirection.RightToLeft;
        ((Microsoft.Maui.ILayout)layout).CrossPlatformArrange(new Rect(0, 0, 300, 300));
        Assert.Empty(_flow.Reads);

        // Positive control: one Controls child, one repair.
        host.Render(VStack(Label("a"), Label("b").OnTap(static () => { })));
        _flow.Attributes[layout[1]] = NativeDirection.Unspecified;
        ((Microsoft.Maui.ILayout)layout).CrossPlatformArrange(new Rect(0, 0, 300, 300));
        Assert.Single(_flow.Writes);
    }

    // ── FD11: the ghost freeze ─────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnExitRoot_FreezesItsResolvedDirection_AndADirectRootsBridgeCarriesIt(bool direct)
    {
        using var h = new AnimationHarness(direct);
        Element Tree(bool show, FlowDirection? page = null) => VStack(
            Label("keep").AutomationId("keep"),
            show ? VStack(Label("anchored").OnTap(static () => { }).AutomationId("anchored")).AutomationId("x").Transition(Transition.Fade, Curve.Linear(160)) : null);
        h.Render(Tree(true));
        var x = h.Find<IView>("x");
        Assert.Equal(FlowDirection.MatchParent, x.FlowDirection);
        // Inherited RTL (nothing declared): the freeze writes the resolved direction, not the declared one.
        _flow.ResolvedDirection = FlowDirection.RightToLeft;
        h.Render(Tree(false));
        Assert.Equal(FlowDirection.RightToLeft, x.FlowDirection);
        if (x is DirectView { Bridge: { } bridge }) Assert.Equal(FlowDirection.RightToLeft, bridge.FlowDirection);
        // FD4's walk stops at it.
        _flow.Attributes[x] = NativeDirection.RightToLeft;
        FlowRepair.Walk(h.Host.RootView!);
        Assert.DoesNotContain(_flow.Writes, w => ReferenceEquals(w.View, x));
    }

    // ── AX1, AX2: semantic clears ──────────────────────────────────────────

    [Fact]
    public void ADirectSemanticClear_WritesAnEmptySemantics_AndANeverSetViewKeepsNull()
    {
        var host = Direct().Render(Label("x").Semantics("d", "h", SemanticHeadingLevel.Level1));
        var label = host.View<DirectLabel>();
        var mapped = new List<string>();
        label.Handler = new StubViewHandler { OnUpdateValue = mapped.Add };
        host.Render(Label("x"));
        var semantics = ((IView)label).Semantics;
        Assert.NotNull(semantics);
        Assert.Equal((null, null, SemanticHeadingLevel.None), (semantics!.Description, semantics.Hint, semantics.HeadingLevel));
        Assert.Single(mapped, nameof(IView.Semantics));

        var plain = Direct().Render(Label("y")).View<DirectLabel>();
        Assert.Null(((IView)plain).Semantics);
    }

    [Fact]
    public void AControlsHeadingClear_WritesNone_SoMauisSemanticsStaysNonNull()
    {
        var host = Controls().Render(Label("x").Semantics(headingLevel: SemanticHeadingLevel.Level2));
        var label = host.View<MauiLabel>();
        host.Render(Label("x"));
        Assert.True(label.IsSet(SemanticProperties.HeadingLevelProperty));
        Assert.Equal(SemanticHeadingLevel.None, SemanticProperties.GetHeadingLevel(label));
        Assert.NotNull(((IView)label).Semantics);
    }

    // ── AX5, AX6: the three layers and the seam ───────────────────────────

    // Controls' mapper sends a SemanticProperties change to MapSemantics under the attached property's name.
    private static bool IsSemanticKey(string key) =>
        key is nameof(IView.Semantics) or "Description" or "Hint" or "HeadingLevel";

    // One pass of MAUI's Semantics mapping, as the seam sees it: the prepend, MAUI's promotion, the append.
    private void MapSemantics(IViewHandler handler, IView view)
    {
        Inclusion.Before(handler, view);
        _inclusion.Promote(handler.PlatformView!, view.Semantics);
        Inclusion.After(handler, view);
    }

    // I1: an empty description (MAUI promotes only on a non-blank description or hint) and a heading kept alone.
    private static readonly string?[] Descriptions = [null, "D", ""];
    private static readonly SemanticHeadingLevel?[] Headings = [null, SemanticHeadingLevel.Level1];
    private static readonly bool?[] Flags = [null, true, false];

    private static IEnumerable<object?[]> States() =>
        from d in Descriptions from h in Headings from t in Flags from e in Flags select new object?[] { d, h, t, e };

    public static IEnumerable<object?[]> FinalStates() =>
        from r in new[] { "controls", "direct" } from state in States() select new object?[] { r, state[0], state[1], state[2], state[3] };

    // The fresh native the final state is compared with: the stub's intrinsic, MAUI's promotion, then the declaration.
    private static InclusionFlags Fresh(InclusionFlags intrinsic, string? description, bool? inTree, bool? excluded)
    {
        var port = new RecordingInclusionPort();
        var native = new object();
        port.Flags[native] = intrinsic;
        port.Promote(native, new Semantics { Description = description });
        port.ApplyDeclared(native, inTree, excluded);
        return port.Flags[native];
    }

    [Theory]
    [MemberData(nameof(FinalStates))]
    public void EveryFinalState_ReachedFromADirtyNative_EqualsAFreshOne(string registry, string? description, SemanticHeadingLevel? heading, bool? inTree, bool? excluded)
    {
        var intrinsic = new InclusionFlags(false, false, 0);
        // From every start, the same native throughout (the registries' views map Semantics through the stub handler).
        foreach (var start in States())
        {
            var host = (registry == "direct" ? Direct() : Controls()).Render(Label("x"));
            var label = host.View<IView>();
            var handler = new StubViewHandler { PlatformView = new object() };
            ((IElement)label).Handler = handler;
            _inclusion.Flags[handler.PlatformView!] = intrinsic;
            handler.OnUpdateValue = p => { if (IsSemanticKey(p)) MapSemantics(handler, label); };
            host.Render(Subject((string?)start[0], (SemanticHeadingLevel?)start[1], (bool?)start[2], (bool?)start[3]));
            host.Render(Subject(description, heading, inTree, excluded));
            var expected = Fresh(intrinsic, description, inTree, excluded);
            Assert.True(expected == _inclusion.Flags[handler.PlatformView!],
                $"from {string.Join("/", start)}: {_inclusion.Flags[handler.PlatformView!]}, fresh {expected}");
        }

        static Element Subject(string? description, SemanticHeadingLevel? heading, bool? inTree, bool? excluded)
        {
            var label = Label("x").Semantics(description);
            if (heading is { } h) label = label.HeadingLevel(h);
            if (inTree is { } t) label = label.IsInAccessibleTree(t);
            if (excluded is { } e) label = label.ExcludedWithChildren(e);
            return label;
        }
    }

    [Fact]
    public void TheLayers_RunInOrder_AroundMauisMapping()
    {
        var host = Direct().Render(Label("x"));
        var label = host.View<DirectLabel>();
        var handler = new StubViewHandler { PlatformView = new object() };
        label.Handler = handler;
        handler.OnUpdateValue = p => { if (p == nameof(IView.Semantics)) MapSemantics(handler, label); };
        // One pass: the semantic change maps Semantics once, and the declaration rides on it. The view asks for semantics,
        // so its native isn't read as clean: the intrinsic comes from the documented default here (I2).
        host.Render(Label("x").Semantics("D").AccessibilityHidden());
        Assert.Equal(["default", "intrinsic", "unwind", "maui", "declared"], _inclusion.Log);
    }

    [Fact]
    public void ANativeMauiDemotesItself_TakesLayerOneAfterMausMapping_WhenNothingPromotes()
    {
        var host = Controls().Render(VStack(Label("a")).Semantics(hint: "H"));
        var layout = host.View<Microsoft.Maui.Controls.VerticalStackLayout>();
        var handler = new StubViewHandler { PlatformView = new object() };
        ((IElement)layout).Handler = handler;
        handler.OnUpdateValue = p => { if (IsSemanticKey(p)) MapSemantics(handler, layout); };
        _inclusion.SelfDemoting.Add(handler.PlatformView!);
        List<string> Steps() => [.. _inclusion.Log.Where(e => e != "default")];
        _inclusion.Log.Clear();
        // The clear promotes nothing: MAUI demotes the promoted layout itself, then layer 1.
        host.Render(VStack(Label("a")));
        Assert.Equal(["unwind", "maui", "intrinsic", "declared"], Steps());
        // A pass that promotes keeps layer 1 first (positive control).
        _inclusion.Log.Clear();
        host.Render(VStack(Label("a")).Semantics("D"));
        Assert.Equal(["intrinsic", "unwind", "maui", "declared"], Steps());
        // A blank description from outside Reactor promotes nothing either (MAUI's rule).
        host.Render(VStack(Label("a")));
        _inclusion.Log.Clear();
        SemanticProperties.SetDescription(layout, " ");
        Assert.Equal(["unwind", "maui", "intrinsic", "declared"], Steps());
    }

    [Fact]
    public void TheSeam_IsInstalledOnMausViewMapper_AndRunsAroundMapSemantics()
    {
        var host = Direct().Render(Label("x").AccessibilityHidden());
        var label = host.View<DirectLabel>();
        var handler = new StubViewHandler { PlatformView = new object() };
        label.Handler = handler;
        var steps = new List<string>();
        Inclusion.Observer = (step, view) => { if (ReferenceEquals(view, label)) steps.Add(step); };
        ViewHandler.ViewMapper.UpdateProperty(handler, label, nameof(IView.Semantics));
        Assert.Equal(["intrinsic", "declared"], steps);
    }

    [Fact]
    public void TheSeam_ReachesAMapperThatResolvedSemanticsBeforeTheInstall_AndRunsOncePerPass()
    {
        // Deviation 1 (§4.12.3): a concrete mapper chained to a parent mapper, which a handler used before Reactor's
        // first root. Wrapping the parent alone doesn't reach what the concrete one resolved (MAUI's chain caches it:
        // the premise, checked first); wrapping both does, and a pass through both wraps runs the layers once.
        var host = Direct().Render(Label("x").AccessibilityHidden());
        var label = host.View<DirectLabel>();
        var handler = new StubViewHandler { PlatformView = new object() };
        label.Handler = handler;
        var steps = new List<string>();
        Inclusion.Observer = (step, view) => { if (ReferenceEquals(view, label)) steps.Add(step); };
        PropertyMapper<IView, IViewHandler> Concrete(out PropertyMapper<IView, IViewHandler> parent)
        {
            parent = new PropertyMapper<IView, IViewHandler> { [nameof(IView.Semantics)] = static (_, _) => { } };
            var concrete = new PropertyMapper<IView, IViewHandler>(parent);
            concrete.UpdateProperty(handler, label, nameof(IView.Semantics));
            return concrete;
        }

        var cachedA = Concrete(out var parentA);
        Inclusion.Install([parentA]);
        cachedA.UpdateProperty(handler, label, nameof(IView.Semantics));
        Assert.Empty(steps);

        var cachedB = Concrete(out var parentB);
        Inclusion.Install([parentB, cachedB]);
        cachedB.UpdateProperty(handler, label, nameof(IView.Semantics));
        Assert.Equal(["intrinsic", "declared"], steps);
    }

    [Fact]
    public void TheSeam_CoversTheConcreteMappersOfTheGatesKinds()
    {
        var mappers = Inclusion.Mappers().ToList();
        Assert.Contains(ViewHandler.ViewMapper, mappers);
        foreach (var mapper in new IPropertyMapper[] { Microsoft.Maui.Handlers.LabelHandler.Mapper, Microsoft.Maui.Handlers.ImageHandler.Mapper, Microsoft.Maui.Handlers.ButtonHandler.Mapper, Microsoft.Maui.Handlers.LayoutHandler.Mapper, DirectLabelHandler.DirectMapper, DirectEntryHandler.DirectMapper })
            Assert.Contains(mapper, mappers);
    }

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void ADeclarationOnlyChange_EnforcesOnce_AndAnEqualRenderNothing(string registry)
    {
        var host = (registry == "direct" ? Direct() : Controls()).Render(Label("x"));
        var label = host.View<IView>();
        var mapped = new List<string>();
        ((IElement)label).Handler = new StubViewHandler { OnUpdateValue = mapped.Add };
        host.Render(Label("x").AccessibilityHidden());
        Assert.Single(mapped, nameof(IView.Semantics));
        mapped.Clear();
        host.Render(Label("x").AccessibilityHidden());
        Assert.Empty(mapped);
        // A view that never declared and never cleared semantics doesn't take part.
        Assert.False(Inclusion.IsManaged(Direct().Render(Label("y").Semantics("D")).View<DirectLabel>()));
    }

    [Fact]
    public void ANewNative_TakesItsOwnIntrinsic_AndALaterSemanticWriteStillEndsHidden()
    {
        var host = Controls().Render(Label("x").AccessibilityHidden());
        var label = host.View<MauiLabel>();
        var first = new StubViewHandler { PlatformView = new object() };
        _inclusion.Flags[first.PlatformView!] = new(true, false, 1);
        MapSemantics(first, label);
        Assert.False(_inclusion.Flags[first.PlatformView!].Element);

        // A late SemanticProperties write with Reactor's declaration unchanged: MAUI promotes, the append hides again.
        SemanticProperties.SetDescription(label, "late");
        MapSemantics(first, label);
        Assert.False(_inclusion.Flags[first.PlatformView!].Element);

        // A reconnect: a new native's own flags are read as its intrinsic.
        var second = new StubViewHandler { PlatformView = new object() };
        _inclusion.Flags[second.PlatformView!] = new(true, false, 1);
        _inclusion.Log.Clear();
        MapSemantics(second, label);
        Assert.False(_inclusion.Flags[second.PlatformView!].Element);
        Assert.DoesNotContain("default", _inclusion.Log);
    }

    [Fact]
    public void TheKindTable_SeparatesRegistriesAndManagedTypes_SharingAHandlerAndANative()
    {
        // B3: a direct and a Controls view with the same handler type and the same platform-view type.
        var direct = Direct().Render(Label("x")).View<DirectLabel>();
        var controls = Controls().Render(Label("y")).View<MauiLabel>();
        var directNative = new object();
        var directHandler = new StubViewHandler { PlatformView = directNative };
        _inclusion.Flags[directNative] = new(true, false, 1);
        Inclusion.Prepare(direct, ViewModifiers.Empty, new ViewModifiers { IsInAccessibleTree = false }, mounting: false);
        Inclusion.Before(directHandler, direct);
        var directKind = new InclusionKind(true, typeof(DirectLabel), typeof(StubViewHandler), typeof(object));
        Assert.Equal(new InclusionFlags(true, false, 1), Inclusion.KnownIntrinsic(directKind));

        // The Controls view mounts declared (not clean), out of a window: the direct entry must not answer for it.
        _inclusion.InWindow = false;
        var controlsHandler = new StubViewHandler { PlatformView = new object() };
        Inclusion.Prepare(controls, ViewModifiers.Empty, new ViewModifiers { IsInAccessibleTree = false }, mounting: true);
        _inclusion.Log.Clear();
        Inclusion.Before(controlsHandler, controls);
        Assert.Contains("default", _inclusion.Log);
        Assert.Null(Inclusion.KnownIntrinsic(new InclusionKind(false, typeof(MauiLabel), typeof(StubViewHandler), typeof(object))));
    }

    [Fact]
    public void ACleanUnmanagedNative_RecordsItsKind_SoALaterClearRestoresItsIntrinsic()
    {
        // A label mounted plain: its first mapping records the kind's intrinsic (Android's TextView reads Yes).
        var plain = Direct().Render(Label("x")).View<DirectLabel>();
        var plainHandler = new StubViewHandler { PlatformView = new object() };
        _inclusion.Flags[plainHandler.PlatformView!] = new(false, false, 1);
        MapSemantics(plainHandler, plain);
        // A described label of the same kind is cleared later: not clean, so its intrinsic comes from the table.
        var host = Direct().Render(Label("y").Semantics("D"));
        var described = host.View<DirectLabel>();
        var handler = new StubViewHandler { PlatformView = new object() };
        described.Handler = handler;
        _inclusion.Flags[handler.PlatformView!] = new(true, false, 1);
        handler.OnUpdateValue = p => { if (p == nameof(IView.Semantics)) MapSemantics(handler, described); };
        _inclusion.Log.Clear();
        host.Render(Label("y"));
        Assert.DoesNotContain("default", _inclusion.Log);
        Assert.Equal(1, _inclusion.Flags[handler.PlatformView!].Importance);
        // A described native never records: its flags are promoted.
        Assert.Equal(new InclusionFlags(false, false, 1), Inclusion.KnownIntrinsic(new InclusionKind(true, typeof(DirectLabel), typeof(StubViewHandler), typeof(object))));
    }

    // ── I2: the kind table only takes provably clean natives ──────────────

    // A Controls label whose stub handler maps Semantics as MAUI would, the native starting at the stub's intrinsic.
    private (TestHost Host, MauiLabel Label, object Native) WiredLabel(string text, InclusionFlags intrinsic)
    {
        var host = Controls().Render(Label(text));
        var label = host.View<MauiLabel>();
        var handler = new StubViewHandler { PlatformView = new object() };
        ((IElement)label).Handler = handler;
        _inclusion.Flags[handler.PlatformView!] = intrinsic;
        handler.OnUpdateValue = p => { if (IsSemanticKey(p)) MapSemantics(handler, label); };
        return (host, label, handler.PlatformView!);
    }

    [Fact]
    public void AStyledDescription_ThenADeclarationOnlyChange_DoesNotTeachTheKindItsPromotedFlags()
    {
        var intrinsic = new InclusionFlags(false, false, 0);
        _inclusion.Default = intrinsic;
        // A style (any producer outside Reactor) describes the label; MAUI promotes its native.
        var (styledHost, styled, _) = WiredLabel("styled", intrinsic);
        SemanticProperties.SetDescription(styled, "from a style");
        // A declaration-only change makes it take part: its promoted native must not be read as the kind's intrinsic.
        styledHost.Render(Label("styled").AccessibilityHidden());

        // A sibling of the same kind, described and cleared by Reactor, ends as a fresh one.
        var (host, _, native) = WiredLabel("sibling", intrinsic);
        host.Render(Label("sibling").Semantics("D"));
        host.Render(Label("sibling"));
        Assert.Equal(intrinsic, _inclusion.Flags[native]);
    }

    [Fact]
    public void AnExternalSetAndClear_InAWindow_DoesNotTeachTheKindItsPromotedFlags()
    {
        var intrinsic = new InclusionFlags(false, false, 0);
        _inclusion.Default = intrinsic;
        // An app's own SemanticProperties set and cleared on a view Reactor never manages.
        var (_, external, _) = WiredLabel("external", intrinsic);
        SemanticProperties.SetDescription(external, "set by the app");
        SemanticProperties.SetDescription(external, null);
        Assert.Null(Inclusion.KnownIntrinsic(new InclusionKind(false, typeof(MauiLabel), typeof(StubViewHandler), typeof(object))));

        // A Reactor view of the same kind, described and hidden, then cleared of both: as fresh.
        var (host, _, native) = WiredLabel("reactor", intrinsic);
        host.Render(Label("reactor").Semantics("D").AccessibilityHidden());
        host.Render(Label("reactor"));
        Assert.Equal(intrinsic, _inclusion.Flags[native]);
    }

    [Fact]
    public void ANativePromotedOutsideTheSeam_IsNotRecorded_WhileItsViewAsksForSemantics()
    {
        // A mapping Reactor never saw (a handler that mapped before the install) left the native promoted; the view
        // still asks for a description, so nothing proves the native clean.
        var (host, label, native) = WiredLabel("x", new InclusionFlags(true, false, 1));
        SemanticProperties.SetDescription(label, "D");
        Assert.Null(Inclusion.KnownIntrinsic(new InclusionKind(false, typeof(MauiLabel), typeof(StubViewHandler), typeof(object))));
        // Positive control: a plain label of the kind records its flags.
        WiredLabel("y", new InclusionFlags(false, false, 2)).Host.View<MauiLabel>().Handler!.UpdateValue(nameof(IView.Semantics));
        Assert.Equal(new InclusionFlags(false, false, 2), Inclusion.KnownIntrinsic(new InclusionKind(false, typeof(MauiLabel), typeof(StubViewHandler), typeof(object))));
        _ = host;
    }

    [Fact]
    public void AManagedRead_FillsAMissingKindEntry_ButNeverReplacesOne()
    {
        var kind = new InclusionKind(false, typeof(MauiLabel), typeof(StubViewHandler), typeof(object));
        var (firstHost, _, _) = WiredLabel("a", new InclusionFlags(false, false, 1));
        firstHost.Render(Label("a").AccessibilityHidden());
        Assert.Equal(new InclusionFlags(false, false, 1), Inclusion.KnownIntrinsic(kind));
        var (secondHost, _, _) = WiredLabel("b", new InclusionFlags(false, false, 2));
        secondHost.Render(Label("b").AccessibilityHidden());
        Assert.Equal(new InclusionFlags(false, false, 1), Inclusion.KnownIntrinsic(kind));
    }

    // ── I2, verification round: unknown history, and AutomationProperties ──

    private static InclusionKind StubLabelKind => new(false, typeof(MauiLabel), typeof(StubViewHandler), typeof(object));

    [Fact]
    public void APreInstallDescription_ThenAPostInstallClear_NeverTeachesTheKind()
    {
        var intrinsic = new InclusionFlags(false, false, 0);
        _inclusion.Default = intrinsic;
        // An app's label described before the seam was installed: MAUI promoted its native, and the seam never saw it.
        var (_, early, earlyNative) = WiredLabel("early", intrinsic);
        var earlyHandler = (StubViewHandler)early.Handler!;
        var seam = earlyHandler.OnUpdateValue;
        earlyHandler.OnUpdateValue = null;
        SemanticProperties.SetDescription(early, "pre");
        _inclusion.Promote(earlyNative, ((IView)early).Semantics);
        Assert.True(_inclusion.Flags[earlyNative].Element);
        // The seam's first sight of that native is partway through its life (not MAUI's connect pass): the clear.
        earlyHandler.OnUpdateValue = seam;
        earlyHandler.IsConnecting = false;
        SemanticProperties.SetDescription(early, null);
        Assert.Null(Inclusion.KnownIntrinsic(StubLabelKind));

        // A Reactor label of that kind, described and cleared: as fresh, not the early native's promoted flags.
        var (host, _, native) = WiredLabel("reactor", intrinsic);
        host.Render(Label("reactor").Semantics("D"));
        host.Render(Label("reactor"));
        Assert.Equal(intrinsic, _inclusion.Flags[native]);

        // Positive control: a plain label seen from its connect pass teaches the kind its flags.
        var (_, plain, _) = WiredLabel("plain", new InclusionFlags(false, false, 2));
        plain.Handler!.UpdateValue(nameof(IView.Semantics));
        Assert.Equal(new InclusionFlags(false, false, 2), Inclusion.KnownIntrinsic(StubLabelKind));
    }

    /// <summary>A real MAUI handler over a plain object: its connect pass is MAUI's own (SetVirtualView).</summary>
    private sealed class ObjectHandler(IPropertyMapper mapper) : Microsoft.Maui.Handlers.ViewHandler<IView, object>(mapper)
    {
        protected override object CreatePlatformView() => new();
    }

    [Fact]
    public void TheConnectProbe_ReadsMauisConnectPass()
    {
        var seen = new List<bool>();
        var mapper = new PropertyMapper<IView, IViewHandler> { [nameof(IView.Semantics)] = (h, _) => seen.Add(HandlerStates.IsConnecting(h)) };
        var label = new MauiLabel();
        var handler = new ObjectHandler(mapper);
        ((IElement)label).Handler = handler;
        handler.UpdateValue(nameof(IView.Semantics));
        Assert.Equal([true, false], seen);
    }

    // The probe's shape against MAUI members that aren't there: a type renamed or moved, and an assembly gone.
    [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, Name = "IsConnectingHandler")]
    private static extern bool MissingType(
        [System.Runtime.CompilerServices.UnsafeAccessorType("Microsoft.Maui.NoSuchHandlerExtensions, Microsoft.Maui")] object? owner, IElementHandler? handler);

    [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, Name = "IsConnectingHandler")]
    private static extern bool MissingAssembly(
        [System.Runtime.CompilerServices.UnsafeAccessorType("Microsoft.Maui.InternalElementHandlerExtensions, No.Such.Maui.Assembly")] object? owner, IElementHandler? handler);

    [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, Name = "NoSuchMethod")]
    private static extern bool MissingMethod(
        [System.Runtime.CompilerServices.UnsafeAccessorType("Microsoft.Maui.InternalElementHandlerExtensions, Microsoft.Maui")] object? owner, IElementHandler? handler);

    public static IEnumerable<object[]> MissingBindings() =>
    [
        ["type", (Func<IElementHandler?, bool>)(h => MissingType(null, h))],
        ["assembly", (Func<IElementHandler?, bool>)(h => MissingAssembly(null, h))],
        ["method", (Func<IElementHandler?, bool>)(h => MissingMethod(null, h))],
    ];

    [Theory]
    [MemberData(nameof(MissingBindings))]
    public void AProbeThatCantBind_ReadsUnknown_AndNeverThrows(string missing, Func<IElementHandler?, bool> accessor)
    {
        var probe = new ConnectProbe(accessor);
        var handler = new ObjectHandler(new PropertyMapper<IView, IViewHandler>());
        ((IElement)new MauiLabel()).Handler = handler;
        Assert.False(probe.IsConnecting(handler), missing);
        Assert.True(probe.Unavailable, missing);
        Assert.False(probe.IsConnecting(handler), missing);
        // Positive control: the real binding's shape on the same handler binds and reads.
        var real = new ConnectProbe(static h => HandlerStatesShape(h));
        Assert.False(real.IsConnecting(handler));
        Assert.False(real.Unavailable);
    }

    [System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.StaticMethod, Name = "IsConnectingHandler")]
    private static extern bool HandlerStatesShape(
        [System.Runtime.CompilerServices.UnsafeAccessorType("Microsoft.Maui.InternalElementHandlerExtensions, Microsoft.Maui")] object? owner, IElementHandler? handler);

    private static bool HandlerStatesShape(IElementHandler? handler) => HandlerStatesShape(null, handler);

    public enum AutomationCase { Mapped, MappedOutsideTheWrap, SetThenRemoved }

    [Theory]
    [InlineData(AutomationCase.Mapped)]
    [InlineData(AutomationCase.MappedOutsideTheWrap)]
    [InlineData(AutomationCase.SetThenRemoved)]
    public void AStyledExclusion_ThenIsInAccessibleTree_DoesNotTeachTheKindHiddenFlags(AutomationCase which)
    {
        var intrinsic = new InclusionFlags(false, false, 0);
        _inclusion.Default = intrinsic;
        var (styledHost, styled, styledNative) = WiredLabel("styled", intrinsic);
        var handler = (StubViewHandler)styled.Handler!;
        // MAUI's mapping of the AutomationProperties keys (Element.Mapper.cs: they map under their own names, never
        // through Semantics): it writes a set flag and never restores an unset one. The wrap's hook runs after it,
        // except for a concrete mapper that resolved the key before the wrap was installed.
        handler.OnUpdateValue = key =>
        {
            if (IsSemanticKey(key)) MapSemantics(handler, styled);
            else if (key is "ExcludedWithChildren" or "IsInAccessibleTree")
            {
                if (styled.IsSet(AutomationProperties.ExcludedWithChildrenProperty))
                    _inclusion.Flags[styledNative] = _inclusion.Flags[styledNative] with { Hidden = AutomationProperties.GetExcludedWithChildren(styled) == true, Importance = 4 };
                if (which != AutomationCase.MappedOutsideTheWrap) Inclusion.AutomationMapped(handler, styled);
            }
        };
        styled.Style = new Style(typeof(MauiLabel)) { Setters = { new Setter { Property = AutomationProperties.ExcludedWithChildrenProperty, Value = true } } };
        Assert.True(_inclusion.Flags[styledNative].Hidden);
        if (which == AutomationCase.SetThenRemoved)
        {
            styled.Style = null;
            Assert.False(styled.IsSet(AutomationProperties.ExcludedWithChildrenProperty));
        }
        styledHost.Render(Label("styled").IsInAccessibleTree(true));
        Assert.Null(Inclusion.KnownIntrinsic(StubLabelKind));

        // A Reactor label of the same kind, described and cleared: as fresh, not hidden.
        var (host, _, native) = WiredLabel("sibling", intrinsic);
        host.Render(Label("sibling").Semantics("D"));
        host.Render(Label("sibling"));
        Assert.Equal(intrinsic, _inclusion.Flags[native]);
    }

    [Fact]
    public void TheAutomationKeys_AreWrapped_AndASetKeyMarksTheNative()
    {
        // The wrap on a mapper of the AutomationProperties keys: a set value's mapping marks the native; an unset one's
        // doesn't (every connect pass maps every key).
        var mapper = new PropertyMapper<IView, IViewHandler>
        {
            ["IsInAccessibleTree"] = static (_, _) => { },
            ["ExcludedWithChildren"] = static (_, _) => { },
        };
        Inclusion.InstallAutomation([mapper]);
        var plain = new MauiLabel();
        var plainHandler = new ObjectHandler(mapper);
        ((IElement)plain).Handler = plainHandler;
        Assert.False(Inclusion.IsTouched(plainHandler.PlatformView!));
        var set = new MauiLabel();
        AutomationProperties.SetIsInAccessibleTree(set, true);
        var setHandler = new ObjectHandler(mapper);
        ((IElement)set).Handler = setHandler;
        Assert.True(Inclusion.IsTouched(setHandler.PlatformView!));
        Assert.Contains(ViewHandler.ViewMapper, Inclusion.Mappers());
    }

    // ── AX7: ghosts ─────────────────────────────────────────────────────────

    [Fact]
    public void AGhostsNative_TakesIsolationAtEveryMapping_AndNoLayers()
    {
        var host = Direct().Render(Label("x").AccessibilityHidden());
        var label = host.View<DirectLabel>();
        var handler = new StubViewHandler { PlatformView = new object() };
        Inclusion.MarkExiting(label);
        _inclusion.Log.Clear();
        MapSemantics(handler, label);
        Assert.Equal(["maui", "isolate"], _inclusion.Log);
        Assert.True(_inclusion.Flags[handler.PlatformView!].Hidden);
        // A reconnect of the ghost: the new native is isolated too, and no intrinsic is read from it.
        var second = new StubViewHandler { PlatformView = new object() };
        _inclusion.Log.Clear();
        MapSemantics(second, label);
        Assert.Equal(["maui", "isolate"], _inclusion.Log);
    }

    [Fact]
    public void AReconnectedNative_KeepsItsOwnIntrinsic_ThroughALaterClear()
    {
        var a = new InclusionFlags(false, false, 1);
        var b = new InclusionFlags(false, false, 2);
        var (host, label, _) = WiredLabel("x", a);
        host.Render(Label("x").AccessibilityHidden());
        // A reconnect: a new native of the same kind with another intrinsic, while the view asks for no semantics.
        var second = new StubViewHandler { PlatformView = new object() };
        _inclusion.Flags[second.PlatformView!] = b;
        ((IElement)label).Handler = second;
        second.OnUpdateValue = p => { if (IsSemanticKey(p)) MapSemantics(second, label); };
        MapSemantics(second, label);
        // Described, then everything cleared: the second native's own intrinsic, not the first's (nor the kind's).
        host.Render(Label("x").AccessibilityHidden().Semantics("D"));
        host.Render(Label("x"));
        Assert.Equal(b, _inclusion.Flags[second.PlatformView!]);
    }

    [Fact]
    public void ARealGhost_ReconnectedOnANewNative_IsIsolated_AndTakesNoLayers()
    {
        using var h = new AnimationHarness(direct: true);
        Element Tree(bool show) => VStack(Label("keep"), show ? Label("ghost").AccessibilityHidden().AutomationId("g").Transition(Transition.Fade, Curve.Linear(160)) : null);
        h.Render(Tree(true));
        var ghost = h.Find<IView>("g");
        h.Render(Tree(false));
        var reconnected = new StubViewHandler { PlatformView = new object() };
        _inclusion.Log.Clear();
        MapSemantics(reconnected, ghost);
        Assert.Equal(["maui", "isolate"], _inclusion.Log);
    }

    [Fact]
    public void TheModifiers_LeaveMausAttachedPropertiesUnset()
    {
        var label = Controls().Render(Label("x").AccessibilityHidden().ExcludedWithChildren()).View<MauiLabel>();
        Assert.False(label.IsSet(AutomationProperties.IsInAccessibleTreeProperty));
        Assert.False(label.IsSet(AutomationProperties.ExcludedWithChildrenProperty));
    }

    // ── GS3: swipe and pan, on both registries ─────────────────────────────

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void OnSwipe_AddsFourRecognizersOnce_CallsTheCurrentCallback_AndRemovesThem(string registry)
    {
        var seen = new List<string>();
        var host = (registry == "direct" ? Direct() : Controls()).Render(VStack(Label("a").OnSwipe(d => seen.Add($"first {d}"))));
        var label = (MauiLabel)((IList<IView>)host.RootView!)[0];
        var swipes = label.GestureRecognizers.OfType<SwipeGestureRecognizer>().ToList();
        Assert.Equal(4, swipes.Count);
        host.Render(VStack(Label("a").OnSwipe(d => seen.Add($"second {d}"))));
        Assert.Equal(swipes, label.GestureRecognizers.OfType<SwipeGestureRecognizer>());
        var right = swipes.Single(s => s.Direction == SwipeDirection.Right);
        ((ISwipeGestureController)right).SendSwipe(label, 200, 0);
        Assert.True(((ISwipeGestureController)right).DetectSwipe(label, SwipeDirection.Right));
        Assert.Equal(["second Right"], seen);
        host.Render(VStack(Label("a")));
        // The direct registry renders a direct view again once nothing needs Controls (§2.11).
        if (registry == "direct") Assert.IsType<DirectLabel>(((IList<IView>)host.RootView!)[0]);
        else Assert.Empty(label.GestureRecognizers.OfType<SwipeGestureRecognizer>());
    }

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void OnPan_AddsOneRecognizerOnce_CallsTheCurrentCallback_AndRemovesIt(string registry)
    {
        var seen = new List<string>();
        var host = (registry == "direct" ? Direct() : Controls()).Render(VStack(Label("a").OnPan(e => seen.Add($"first {e.StatusType}"))));
        var label = (MauiLabel)((IList<IView>)host.RootView!)[0];
        var pan = Assert.Single(label.GestureRecognizers.OfType<PanGestureRecognizer>());
        host.Render(VStack(Label("a").OnPan(e => seen.Add($"second {e.StatusType} {e.TotalX}"))));
        Assert.Same(pan, Assert.Single(label.GestureRecognizers.OfType<PanGestureRecognizer>()));
        ((IPanGestureController)pan).SendPanStarted(label, 1);
        ((IPanGestureController)pan).SendPan(label, 30, 0, 1);
        Assert.Equal(["second Started 0", "second Running 30"], seen);
        host.Render(VStack(Label("a")));
        if (registry == "direct") Assert.IsType<DirectLabel>(((IList<IView>)host.RootView!)[0]);
        else Assert.Empty(label.GestureRecognizers.OfType<PanGestureRecognizer>());
    }

    // ── LM1: z-index ───────────────────────────────────────────────────────

    [Fact]
    public void ADirectZIndex_InvokesTheCommandOnce_AndMapsNoProperty()
    {
        var host = Direct().Render(Label("x"));
        var label = host.View<DirectLabel>();
        var mapped = new List<string>();
        var handler = new StubViewHandler { OnUpdateValue = mapped.Add };
        label.Handler = handler;
        host.Render(Label("x").ZIndex(2));
        Assert.Single(handler.Commands, c => c.Command == nameof(IView.ZIndex));
        Assert.DoesNotContain(nameof(IView.ZIndex), mapped);
        host.Render(Label("x").ZIndex(2));
        Assert.Single(handler.Commands, c => c.Command == nameof(IView.ZIndex));
    }

    [Fact]
    public void AnAnchoredControlsChildsZIndex_IsRoutedToItsVisualOwner_Once()
    {
        var host = Direct().Render(Grid("*", "*", Button("a").OnTap(static () => { }), Label("b")));
        var grid = host.View<DirectGrid>();
        var button = Assert.IsAssignableFrom<VisualElement>(grid[0]);
        var owner = new StubViewHandler();
        grid.Handler = owner;
        ZIndexRoute.Route((IView)button);
        var routed = Assert.Single(owner.Commands);
        Assert.Equal((nameof(ILayoutHandler.UpdateZIndex), (object)button), (routed.Command, routed.Args));

        // A direct child's parent is the layout itself: MAUI's own MapZIndex reaches it, so the append doesn't route.
        owner.Commands.Clear();
        ZIndexRoute.Route(grid[1]);
        Assert.Empty(owner.Commands);
    }
}
