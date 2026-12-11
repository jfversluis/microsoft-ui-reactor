using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 907 §3.6, headless: XamlHost (XH), retained views (OW3, OW6) and the mount-only hooks (OM).</summary>
public sealed class XamlHostTests : IDisposable
{
    private readonly RecordingInteractionPort _port = new();

    public XamlHostTests()
    {
        InteractionPort.Override = _port;
        DragSessions.ResetForTests();
    }

    public void Dispose()
    {
        InteractionPort.Override = null;
        DragSessions.ResetForTests();
    }

    private static TestHost Host(string registry = "controls", List<object>? released = null)
    {
        var registry_ = registry == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();
        if (released is not null) registry_.ReleaseNative = native => { released.Add(native); RemovedViews.Release(native); };
        return new TestHost(registry_);
    }

    private static IList<IView> Stack(TestHost host) => (IList<IView>)host.RootView!;

    private static bool Manual(View view) => HandlerProperties.GetDisconnectPolicy(view) == HandlerDisconnectPolicy.Manual;

    // ── XH2: initialization order ───────────────────────────────────────────

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void XH2_MountRunsFactoryUpdateModifiersOnMount_ThenInsertion_ThenTheClaim_AndAnUpdateRunsUpdateThenModifiers(string registry)
    {
        var log = new List<string>();
        MauiLabel? made = null;
        Element Tree(int n) => VStack(
            XamlHost(() =>
            {
                log.Add("factory");
                made = new MauiLabel();
                made.ParentChanged += (_, _) => log.Add(made.Parent is null ? "unparent" : "parent");
                made.PropertyChanged += (_, e) => { if (e.PropertyName == HandlerProperties.DisconnectPolicyProperty.PropertyName) log.Add("policy"); };
                return made;
            }, _ => log.Add($"update {n}"))
            .Retain()
            .Set<XamlHostElement, View>(_ => log.Add("modifier"))
            .OnMount(_ => log.Add("onmount")));
        var host = Host(registry).Render(Tree(1));
        Assert.Equal(["factory", "update 1", "modifier", "onmount", "parent", "policy"], log);
        Assert.Same(made, Stack(host)[0]);

        log.Clear();
        host.Render(Tree(2));
        Assert.Equal(["update 2", "modifier"], log);
    }

    // ── XH4: the updaters ───────────────────────────────────────────────────

    [Fact]
    public void XH4_TheUntypedUpdater_RunsAtMount_AndOnEveryRender_EvenForAnEqualElement()
    {
        var updates = 0;
        Func<View> factory = () => new MauiLabel();
        Action<View> updater = _ => updates++;
        var host = Host().Render(VStack(XamlHost(factory, updater)));
        Assert.Equal(1, updates);
        // The same closures, so an equal element: WinUI's semantics run it anyway (the updater can read anything).
        host.Render(VStack(XamlHost(factory, updater)));
        Assert.Equal(2, updates);
        var text = "b";
        host.Render(VStack(XamlHost(factory, v => { updates++; ((MauiLabel)v).Text = text; })));
        Assert.Equal(3, updates);
        Assert.Equal("b", ((MauiLabel)Stack(host)[0]).Text);
    }

    public sealed record ShownProps(string Text);

    /// <summary>An updater that reads the component's props through <c>this</c>: its delegate compares equal every render.</summary>
    public sealed class PropsReader : Component<ShownProps>
    {
        private static readonly Func<View> Make = static () => new MauiLabel();

        public override Element Render() => VStack(XamlHost(Make, Show));

        private void Show(View view) => ((MauiLabel)view).Text = Props.Text;
    }

    [Fact]
    public void XH4_AComponentsUpdaterReadingPropsThroughThis_ShowsEveryNewProps()
    {
        var host = Host().Render(Component<PropsReader, ShownProps>(new("a")));
        host.Render(Component<PropsReader, ShownProps>(new("b")));
        var label = (MauiLabel)((IList<IView>)host.RootView!)[0];
        Assert.Equal("b", label.Text);
    }

    [Fact]
    public void XH4_TheTypedUpdate_RunsAtMount_AndWhenThePropsChangeByValue_Only()
    {
        var updates = new List<string>();
        Element Tree(string text) => VStack(XamlHost(new LabelProps(text), _ => new MauiLabel(), (l, p) => { updates.Add(p.Text); l.Text = p.Text; }));
        var host = Host().Render(Tree("a"));
        host.Render(Tree("a")); // new closures and a new props record that is equal by value
        host.Render(Tree("b"));
        Assert.Equal(["a", "b"], updates);
        Assert.Equal("b", ((MauiLabel)Stack(host)[0]).Text);
    }

    public sealed record LabelProps(string Text, Action<string>? OnChange = null);

    // ── XH5, XH6: the owner's props, now and later ──────────────────────────

    [Fact]
    public void XH5_ANativeEventReadsTheCurrentOwnersProps_AndDefaultOnceUnmounted()
    {
        XamlHostContext<LabelProps>? ctx = null;
        Element Tree(string text) => VStack(XamlHost(new LabelProps(text), c => { ctx = c; return new MauiLabel(); }));
        var host = Host().Render(Tree("a"));
        Assert.Equal("a", ctx!.Props!.Text);
        host.Render(Tree("b"));
        Assert.Equal("b", ctx.Props!.Text);
        host.Render(VStack());
        Assert.Null(ctx.Props);
        Assert.False(ctx.IsMounted);
    }

    [Fact]
    public void XH6_ATicketTakenBeforeARebind_DeliversToNeitherItem_AndOneTakenAfter_ReachesTheNewItem()
    {
        XamlHostContext<LabelProps>? ctx = null;
        Element Tree(string item) => VStack(XamlHost(new LabelProps(item), c => { ctx = c; return new MauiLabel(); }));
        var host = Host().Render(Tree("item 1"));
        var stale = ctx!.Capture();
        Assert.True(stale.TryGetProps(out var before));
        Assert.Equal("item 1", before.Text);

        // A recycled cell's root shows another item on the same tree: the view stays, the epoch moves on.
        host.Root.RenderRebind(Tree("item 2"));
        Assert.False(stale.TryGetProps(out _));
        var fresh = ctx.Capture();
        Assert.True(fresh.TryGetProps(out var after));
        Assert.Equal("item 2", after.Text);

        // A native change (a type key remounts) and an unmount make a ticket stale too.
        host.Render(VStack(XamlHost(new LabelProps("item 2"), c => { ctx = c; return new MauiLabel(); }, typeKey: "other")));
        Assert.False(fresh.TryGetProps(out _));
        var third = ctx.Capture();
        Assert.True(third.TryGetProps(out _));
        host.Render(VStack());
        Assert.False(third.TryGetProps(out _));
    }

    // ── XH10: identity and remounts ─────────────────────────────────────────

    [Fact]
    public void XH10_TheFactoryForm_IsMountOnce_AndRemountsOnlyForATypeKeyOrKeyChange()
    {
        var calls = 0;
        View Make() { calls++; return new MauiLabel(); }
        var host = Host().Render(VStack(XamlHost(Make)));
        var first = Stack(host)[0];
        host.Render(VStack(XamlHost(() => { calls += 100; return new MauiLabel(); })));
        Assert.Equal(1, calls);
        Assert.Same(first, Stack(host)[0]);

        host.Render(VStack(XamlHost(Make, typeKey: "k")));
        Assert.Equal(2, calls);
        Assert.NotSame(first, Stack(host)[0]);

        var second = Stack(host)[0];
        host.Render(VStack(XamlHost(Make, typeKey: "k").WithKey("other")));
        Assert.Equal(3, calls);
        Assert.NotSame(second, Stack(host)[0]);
    }

    [Fact]
    public void XH10_TheInstanceForm_KeepsTheSameInstance_AndAnotherInstanceRemounts_TheOldOneDetachedNotReleased()
    {
        var released = new List<object>();
        var a = new MauiLabel();
        var b = new MauiLabel();
        var host = Host(released: released).Render(VStack(XamlHost(a)));
        Assert.True(Manual(a));
        host.Render(VStack(XamlHost(a)));
        Assert.Same(a, Stack(host)[0]);

        host.Render(VStack(XamlHost(b)));
        Assert.Same(b, Stack(host)[0]);
        Assert.Null(a.Parent);
        Assert.DoesNotContain(a, released);
        Assert.False(a.IsSet(HandlerProperties.DisconnectPolicyProperty));
        Assert.True(Manual(b));
    }

    // ── OW3: the retained view's lifetime ───────────────────────────────────

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void OW3_Leaf_ARetainedView_IsDetachedNotReleased_ItsPolicyBack_AndAReactorOwnedSiblingIsReleased(string registry)
    {
        var released = new List<object>();
        var kept = new MauiLabel();
        var owned = new MauiLabel();
        var host = Host(registry, released).Render(VStack(XamlHost(() => kept).Retain(), XamlHost(() => owned)));
        host.Render(VStack());
        Assert.Null(kept.Parent);
        Assert.DoesNotContain(kept, released);
        Assert.False(kept.IsSet(HandlerProperties.DisconnectPolicyProperty));
        Assert.Contains(owned, released);
    }

    [Fact]
    public void OW3_Ancestor_ARetainedView_LeavesItsAncestorBeforeTheAncestorsRelease_WhichDisconnectsAReactorOwnedSibling()
    {
        var kept = new MauiLabel();
        var owned = new MauiLabel();
        var host = Host().Render(VStack(VStack(XamlHost(() => kept).Retain(), XamlHost(() => owned)), Label("other")));
        var (keptHandler, ownedHandler) = (new CountingViewHandler(), new CountingViewHandler());
        kept.Handler = keptHandler;
        owned.Handler = ownedHandler;
        var ancestor = (View)Stack(host)[0];
        ancestor.Handler = new CountingViewHandler(); // Reactor releases a view that has a handler

        host.Render(VStack(Label("other")));
        Assert.Equal(1, ownedHandler.Disconnects); // the ancestor's release walked its subtree
        Assert.Equal(0, keptHandler.Disconnects);
        Assert.Null(kept.Parent);
        Assert.DoesNotContain(kept, (IList<IView>)ancestor);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OW3_Page_MauisWalkFromThePage_SkipsTheHostedRetainedView_AndItsPolicyIsTheAppsAfterTheUnmount(bool appManual)
    {
        var kept = new MauiLabel();
        if (appManual) HandlerProperties.SetDisconnectPolicy(kept, HandlerDisconnectPolicy.Manual);
        var owned = new MauiLabel();
        var host = Host().Render(VStack(XamlHost(kept), XamlHost(() => owned)));
        var (keptHandler, ownedHandler) = (new CountingViewHandler(), new CountingViewHandler());
        kept.Handler = keptHandler;
        owned.Handler = ownedHandler;

        var page = new ContentPage { Content = (View)host.RootView! };
        page.DisconnectHandlers();
        Assert.Equal(1, ownedHandler.Disconnects);
        Assert.Equal(0, keptHandler.Disconnects);

        host.Root.Unmount();
        Assert.Equal(appManual, kept.IsSet(HandlerProperties.DisconnectPolicyProperty));
        Assert.Equal(appManual, Manual(kept));
        Assert.Equal(0, keptHandler.Disconnects);
    }

    // ── OW6: one counted claim per view ─────────────────────────────────────

    [Theory]
    [InlineData("host unmounts mid-drag")]
    [InlineData("drag ends first")]
    public void OW6_ARetainedDragSource_KeepsManualWhileEitherClaimLives_GetsTheAppsPolicyBackAfterTheLast_AndIsNeverReleased(string order)
    {
        var released = new List<object>();
        var source = new MauiLabel();
        var handler = new CountingViewHandler();
        var host = Host(released: released).Render(VStack(XamlHost(source).OnDragStart(() => new InteractionTests.Card("x")), Label("other")));
        source.Handler = handler;
        InteractionTests.Start(source);
        Assert.Equal(2, DisconnectClaims.Of(source)!.Count);

        if (order == "drag ends first")
        {
            InteractionTests.Complete(source);
            host.Scheduler.Drain();
            Assert.True(Manual(source)); // the retained claim still lives
            host.Render(VStack(Label("other")));
        }
        else
        {
            host.Render(VStack(Label("other")));
            Assert.True(Manual(source)); // the drag's claim still lives
            InteractionTests.Complete(source);
            host.Scheduler.Drain();
        }
        Assert.Null(DisconnectClaims.Of(source));
        Assert.False(source.IsSet(HandlerProperties.DisconnectPolicyProperty));
        Assert.Equal(0, handler.Disconnects);
        Assert.DoesNotContain(source, released);
    }

    [Fact]
    public void OW6_AReactorOwnedDragSource_RemovedMidDrag_IsReleasedOnce_AtTheDragsEnd()
    {
        var released = new List<object>();
        var host = Host(released: released).Render(VStack(Label("source").OnDragStart(() => new InteractionTests.Card("x")).WithKey("s"), Label("other").WithKey("o")));
        var source = (MauiLabel)Stack(host)[0];
        source.Handler = new CountingViewHandler();
        InteractionTests.Start(source);
        host.Render(VStack(Label("other").WithKey("o")));
        Assert.Equal(0, ((CountingViewHandler)source.Handler!).Disconnects);
        var handler = (CountingViewHandler)source.Handler!;
        InteractionTests.Complete(source);
        host.Scheduler.Drain();
        Assert.Empty(DragSessions.Active);
        Assert.Null(DisconnectClaims.Of(source));
        Assert.Equal(1, handler.Disconnects);
    }

    // ── XH12: errors stay with the element ──────────────────────────────────

    [Theory]
    [InlineData("factory")]
    [InlineData("updater")]
    [InlineData("typed update")]
    [InlineData("none")]
    public void XH12_AThrowingFactoryOrUpdate_ShowsTheBoundarysFallback_AndSiblingsOutsideMount(string thrower)
    {
        var errors = new List<Exception>();
        Element Hosted() => thrower switch
        {
            "factory" => XamlHost(() => throw new InvalidOperationException("boom")),
            "updater" => XamlHost(() => new MauiLabel(), _ => throw new InvalidOperationException("boom")),
            "typed update" => XamlHost(new LabelProps("a"), _ => new MauiLabel(), (_, _) => throw new InvalidOperationException("boom")),
            _ => XamlHost(() => new MauiLabel { Text = "hosted" }),
        };
        var host = Host();
        host.Root.UnhandledException += errors.Add;
        host.Render(VStack(ErrorBoundary(Hosted(), e => Label("fallback: " + e.Message)), Label("sibling")));
        Assert.Empty(errors);
        var stack = Stack(host);
        Assert.Equal(2, stack.Count);
        Assert.Equal(thrower == "none" ? "hosted" : "fallback: boom", ((MauiLabel)stack[0]).Text);
        Assert.Equal("sibling", ((MauiLabel)stack[1]).Text);
    }

    // ── OM1–OM3: mount-only hooks ───────────────────────────────────────────

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void OM1_OnMountRunsOncePerNative_AcrossRendersAndARebind_AndOnUnmountOnceBeforeTheRelease(string registry)
    {
        var log = new List<string>();
        var released = new List<object>();
        Element Tree(string text) => VStack(Label(text).OnMount(_ => log.Add("mount")).OnUnmount(v => log.Add($"unmount released={released.Contains(v)}")));
        var host = Host(registry, released).Render(Tree("a"));
        host.Render(Tree("b"));
        host.Render(Tree("c"));
        host.Root.RenderRebind(Tree("d"));
        Assert.Equal(["mount"], log);
        Assert.IsAssignableFrom<MauiLabel>(Stack(host)[0]); // OM2: a Controls view on either registry
        host.Render(VStack());
        Assert.Equal(["mount", "unmount released=False"], log);
        Assert.Single(released);
    }

    [Theory]
    [InlineData(true)]  // the new host is reconciled first: the old node is live when the view moves (MovedAway)
    [InlineData(false)] // the old host first: the old node unmounted earlier in the pass (H5's retired mount)
    public void H3_ATypedRetainedViewMovedBetweenHostsInOnePass_KeepsTheNewOwnersNestedTree_AndEndsTheOldOnes(bool newFirst)
    {
        var shared = new ContentView();
        var nested = new Dictionary<string, Hosting.ReactorView>();
        var unmounts = 0;
        Element Hosted(string tag) => XamlHost(tag, ctx =>
        {
            nested[tag] = ctx.CreateReactorView(Label(tag));
            return shared;
        }).Retain().OnUnmount(_ => unmounts++);
        Element Tree(bool moved)
        {
            var oldHost = VStack(moved ? null : Hosted("a")).WithKey("old");
            var newHost = VStack(moved ? Hosted("b") : null).WithKey("new");
            return newFirst ? VStack(newHost, oldHost) : VStack(oldHost, newHost);
        }
        var released = new List<object>();
        var host = Host(released: released).Render(Tree(false));
        Assert.True(nested["a"].IsMounted);

        host.Render(Tree(true));
        Assert.True(nested["b"].IsMounted);   // the new owner's nested tree is live
        Assert.False(nested["a"].IsMounted);  // the old context's ended with its mount
        var newStack = (Layout)Stack(host)[newFirst ? 0 : 1];
        Assert.Same(newStack, shared.Parent);
        Assert.DoesNotContain(shared, released); // the old nested tree's own label was released with it
        Assert.Equal(0, unmounts); // the view never left Reactor

        host.Render(VStack());   // the positive control: it leaves now
        Assert.Equal(1, unmounts);
        Assert.False(nested["b"].IsMounted);
    }

    [Fact]
    public void H6_ARetainedViewReHostedWithOtherCallbacks_RunsOnlyTheNewOnes_HasTheNewMenuAndOrder_AndLostTheOldModifiers()
    {
        var view = new MauiLabel();
        var log = new List<string>();
        var host = Host().Render(VStack(XamlHost(view)
            .OnTap(() => log.Add("old tap"))
            .WithContextFlyout(MenuItems(MenuItem("Old", () => log.Add("old menu"))))
            .TabIndex(1)
            .Margin(7)
            .Grid(2, 1)));
        Assert.Equal(new Thickness(7), view.Margin); // the positive controls: Reactor wrote them
        Assert.Equal(2, Microsoft.Maui.Controls.Grid.GetRow(view));
        Assert.Single(_port.Menus);

        // It leaves Reactor: what Reactor wrote and subscribed goes, as for a released view.
        host.Render(VStack());
        Assert.Null(view.Parent);
        Assert.False(view.IsSet(View.MarginProperty));
        Assert.False(view.IsSet(Microsoft.Maui.Controls.Grid.RowProperty));
        Assert.False(view.IsSet(Microsoft.Maui.Controls.Grid.ColumnProperty));
        Assert.Empty(view.GestureRecognizers);
        Assert.Null(Desktop.StateOf(view));
        Assert.Equal([_port.Menus[0].Host], _port.MenusRetired);

        // Re-hosted by another node with other callbacks.
        host.Render(VStack(XamlHost(view)
            .OnTap(() => log.Add("new tap"))
            .WithContextFlyout(MenuItems(MenuItem("New", () => log.Add("new menu"))))
            .TabIndex(3)));
        var tap = Assert.Single(view.GestureRecognizers.OfType<TapGestureRecognizer>());
        tap.SendTapped(view);
        Assert.Equal(["new tap"], log);
        var menu = Desktop.StateOf(view)!.Menu!;
        Assert.Same(_port.Menus[^1].Host, menu);
        var item = menu.Present()!.Groups.SelectMany(g => g).Single();
        Assert.Equal("New", item.Title);
        item.Invoke!();
        Assert.Equal(["new tap", "new menu"], log);
        Assert.Equal(3, Desktop.StateOf(view)!.TabIndex);
        Assert.False(view.IsSet(View.MarginProperty));
    }

    [Fact]
    public void H6_ARetainedViewMovedBetweenHostsInOnePass_TakesTheNewNodesTapAndMenu_AndTheOldMenuIsRetired()
    {
        var view = new MauiLabel();
        var log = new List<string>();
        Element Hosted(string tag) => XamlHost(view).OnTap(() => log.Add($"{tag} tap")).WithContextFlyout(MenuItems(MenuItem(tag, () => log.Add($"{tag} menu"))));
        // The new host is reconciled first, so the old node is live when the view moves (no Leave in between).
        Element Tree(bool moved) => VStack(VStack(moved ? Hosted("new") : null), VStack(moved ? null : Hosted("old")));
        var host = Host().Render(Tree(false));
        var oldMenu = Desktop.StateOf(view)!.Menu!;

        host.Render(Tree(true));
        Assert.Contains(oldMenu, _port.MenusRetired);
        var menu = Desktop.StateOf(view)!.Menu!;
        Assert.NotSame(oldMenu, menu);
        Assert.Equal("new", menu.Present()!.Groups.SelectMany(g => g).Single().Title);
        Assert.Single(view.GestureRecognizers.OfType<TapGestureRecognizer>()).SendTapped(view);
        Assert.Equal(["new tap"], log);
    }

    [Fact]
    public void OM1_ARetiredCell_RunsOnUnmountOnce()
    {
        var unmounts = 0;
        var host = Host().Render(CollectionView(new[] { "a" }, k => k, k => Label(k).OnUnmount(_ => unmounts++)));
        var view = (CollectionView)host.RootView!;
        var cell = Cells.Realize(view, 0);
        Assert.Equal(0, unmounts);
        cell.BindingContext = null; // the platform retires the cell
        Assert.Equal(1, unmounts);
        cell.BindingContext = null;
        Assert.Equal(1, unmounts);
    }

    [Fact]
    public void OM1_TheAddFormsCompose_TheExistingActionFirst()
    {
        var log = new List<string>();
        var host = Host().Render(VStack(Label("a").OnMount(_ => log.Add("m1")).OnMountAdd(_ => log.Add("m2")).OnUnmount(_ => log.Add("u1")).OnUnmountAdd(_ => log.Add("u2"))));
        host.Render(VStack());
        Assert.Equal(["m1", "m2", "u1", "u2"], log);
    }

    [Fact]
    public void OM3_AThrowingUnmountAction_IsReported_AndTheReleaseStillRuns()
    {
        var errors = new List<Exception>();
        var released = new List<object>();
        var host = Host(released: released);
        host.Root.UnhandledException += errors.Add;
        host.Render(VStack(Label("a").OnUnmount(_ => throw new InvalidOperationException("unmount failed"))));
        var label = Stack(host)[0];
        host.Render(VStack());
        Assert.Contains(errors, e => e.Message == "unmount failed");
        Assert.Contains(label, released);
    }

    [Fact]
    public void OM3_AThrowingMountAction_IsTheElementsRenderError()
    {
        var host = Host();
        host.Render(VStack(ErrorBoundary(Label("a").OnMount(_ => throw new InvalidOperationException("mount failed")), e => Label("fallback: " + e.Message))));
        Assert.Equal("fallback: mount failed", ((MauiLabel)Stack(host)[0]).Text);
    }

    // ── PR #28 verification, round 1 ────────────────────────────────────────

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void V2_AMoveToADeclarationWithoutTheOldOnes_TakesBackLayoutTapMenuAndOrder_InEitherOrder(bool newFirst, bool instance)
    {
        var view = new MauiLabel();
        var log = new List<string>();
        Element Old() => (instance ? XamlHost(view) : XamlHost(() => view))
            .OnTap(() => log.Add("old tap"))
            .WithContextFlyout(MenuItems(MenuItem("Old", () => log.Add("old menu"))))
            .TabIndex(1)
            .Margin(7)
            .Grid(2, 1);
        Element New() => instance ? XamlHost(view) : XamlHost(() => view);
        // newFirst: the new host is reconciled while the old node is live (it becomes moved-away, with no Leave); otherwise
        // the old node unmounts first and the new one takes over its retired mount.
        Element Tree(bool moved) => newFirst
            ? VStack(VStack(moved ? New() : null), VStack(moved ? null : Old()))
            : VStack(VStack(moved ? null : Old()), VStack(moved ? New() : null));
        var host = Host().Render(Tree(false));
        // The positive controls: the old declaration wrote and installed all of it.
        Assert.Equal(new Thickness(7), view.Margin);
        Assert.Equal(2, Microsoft.Maui.Controls.Grid.GetRow(view));
        Assert.Single(view.GestureRecognizers.OfType<TapGestureRecognizer>());
        var oldMenu = Desktop.StateOf(view)!.Menu!;
        Assert.Equal(1, Desktop.StateOf(view)!.TabIndex);

        host.Render(Tree(true));
        var destination = (IList<IView>)Stack(host)[newFirst ? 0 : 1];
        Assert.Same(view, Assert.Single(destination));
        Assert.False(view.IsSet(View.MarginProperty));
        Assert.False(view.IsSet(Microsoft.Maui.Controls.Grid.RowProperty));
        Assert.False(view.IsSet(Microsoft.Maui.Controls.Grid.ColumnProperty));
        Assert.Empty(view.GestureRecognizers.OfType<TapGestureRecognizer>());
        Assert.Contains(oldMenu, _port.MenusRetired);
        Assert.Null(Desktop.StateOf(view));
        Assert.Empty(log);
    }

    [Fact]
    public void V3_ARetainedHostLeavingReactor_LeavesAnIndependentTreeNestedInItsViewAlone()
    {
        var content = new ContentView();
        var inner = new TestHost(MauiHandlers.CreateRegistry());
        inner.RootNativeChanged = native => content.Content = (View?)native;
        inner.Render(Label("inner").WithContextFlyout(MenuItems(MenuItem("Inner", () => { }))).TabIndex(2));
        var label = Assert.IsType<MauiLabel>(content.Content);
        var innerMenu = Desktop.StateOf(label)!.Menu!;

        var outer = Host().Render(VStack(XamlHost(content).WithContextFlyout(MenuItems(MenuItem("Outer", () => { })))));
        var outerMenu = Desktop.StateOf(content)!.Menu!;
        outer.Render(VStack());
        // The outer host's own menu ends (the positive control); the inner tree's menu and order are the inner root's.
        Assert.Contains(outerMenu, _port.MenusRetired);
        Assert.DoesNotContain(innerMenu, _port.MenusRetired);
        Assert.Same(innerMenu, Desktop.StateOf(label)!.Menu);
        Assert.Equal(2, Desktop.StateOf(label)!.TabIndex);

        // Re-hosted: the inner tree is as it was, and still live.
        outer.Render(VStack(XamlHost(content)));
        Assert.Same(innerMenu, Desktop.StateOf(label)!.Menu);
        inner.Render(Label("inner 2").WithContextFlyout(MenuItems(MenuItem("Inner", () => { }))).TabIndex(4));
        Assert.Equal("inner 2", label.Text);
        Assert.Equal(4, Desktop.StateOf(label)!.TabIndex);
        // And it ends with its own root.
        inner.Root.Unmount();
        Assert.Contains(innerMenu, _port.MenusRetired);
    }

    [Fact]
    public void V4_LeavingTakesBackOnlyWhatStillHoldsReactorsValue()
    {
        var view = new MauiLabel();
        var host = Host().Render(VStack(XamlHost(view).Margin(7).BackgroundColor(Colors.Red).Grid(2, 1)));
        // The app writes two of them after Reactor.
        view.Margin = new Thickness(23);
        view.BackgroundColor = Colors.Blue;
        host.Render(VStack());
        Assert.Equal(new Thickness(23), view.Margin);
        Assert.Equal(Colors.Blue, view.BackgroundColor);
        // The positive control: what still holds Reactor's value is cleared.
        Assert.False(view.IsSet(Microsoft.Maui.Controls.Grid.RowProperty));
        Assert.False(view.IsSet(Microsoft.Maui.Controls.Grid.ColumnProperty));
    }

    [Fact]
    public void V5_AThrowingOnUnmount_StopsNeitherTheOtherHooksNorTheReleasesNorTheRecords_AndIsReported()
    {
        var released = new List<object>();
        var host = Host(released: released);
        var ran = new List<string>();
        host.Render(VStack(
            Label("a").OnUnmount(_ => { ran.Add("a"); throw new InvalidOperationException("a failed"); }),
            Label("b").OnUnmount(_ => ran.Add("b"))));
        var stack = (View)host.RootView!;
        var labels = Stack(host).Cast<MauiLabel>().ToArray();
        host.Root.UnhandledException += ex => throw ex; // a handler that rethrows
        var thrown = Assert.Throws<InvalidOperationException>(() => host.Root.Unmount());
        Assert.Equal("a failed", thrown.Message);
        Assert.Equal(["a", "b"], ran);
        // The release ran (the removed top-most native), and the pass's retired mounts were forgotten.
        Assert.Contains(stack, released);
        Assert.False(MountRecords.IsRetiredForTests(stack));
        foreach (var label in labels) Assert.False(MountRecords.IsRetiredForTests(label));
    }

    // ── PR #28 verification, round 2 ────────────────────────────────────────

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void N1_AMovedViewsNewDeclaration_HasTheLastWord_ItsSetAndOnMountRunAfterTheHandOver(bool newFirst, bool onMount)
    {
        var view = new MauiLabel();
        Element Old() => XamlHost(view).Margin(7).Grid(2, 1);
        Element New()
        {
            var declared = XamlHost(view).Margin(8);
            return onMount ? declared.OnMount(v => v.Margin = new Thickness(23))
                : declared.Set<XamlHostElement, View>(v => v.Margin = new Thickness(23));
        }
        Element Tree(bool moved) => newFirst
            ? VStack(VStack(moved ? New() : null), VStack(moved ? null : Old()))
            : VStack(VStack(moved ? null : Old()), VStack(moved ? New() : null));
        var host = Host().Render(Tree(false));
        Assert.Equal(new Thickness(7), view.Margin);

        host.Render(Tree(true));
        // Modifiers, then .Set / .OnMount: the declaration's configuration keeps the last word after a move too.
        Assert.Equal(new Thickness(23), view.Margin);
        // The hand-over still ran (the positive control): the old grid cell, which the new declaration drops, is gone.
        Assert.False(view.IsSet(Microsoft.Maui.Controls.Grid.RowProperty));
    }

    [Fact]
    public void N2_LeavingTakesBackSemanticsStyleClassAndToolTip_OnlyWhileTheyHoldReactorsValues()
    {
        Element Declared(View view) => XamlHost(view).Semantics("desc", "hint", SemanticHeadingLevel.Level1).StyleClass("reactor").ToolTip("tip");
        var appWrote = new MauiLabel();
        var untouched = new MauiLabel();
        var host = Host().Render(VStack(Declared(appWrote), Declared(untouched)));
        Assert.Equal("desc", SemanticProperties.GetDescription(untouched)); // the positive controls: Reactor wrote them
        Assert.Equal("tip", ToolTipProperties.GetText(untouched));
        Assert.Equal(["reactor"], untouched.StyleClass);

        SemanticProperties.SetDescription(appWrote, "app desc");
        SemanticProperties.SetHint(appWrote, "app hint");
        SemanticProperties.SetHeadingLevel(appWrote, SemanticHeadingLevel.Level2);
        appWrote.StyleClass = ["app"];
        ToolTipProperties.SetText(appWrote, "app tip");
        host.Render(VStack());

        Assert.Equal("app desc", SemanticProperties.GetDescription(appWrote));
        Assert.Equal("app hint", SemanticProperties.GetHint(appWrote));
        Assert.Equal(SemanticHeadingLevel.Level2, SemanticProperties.GetHeadingLevel(appWrote));
        Assert.Equal(["app"], appWrote.StyleClass);
        Assert.Equal("app tip", ToolTipProperties.GetText(appWrote));
        // What still held Reactor's values is taken back.
        Assert.Null(SemanticProperties.GetDescription(untouched));
        Assert.Null(SemanticProperties.GetHint(untouched));
        Assert.Equal(SemanticHeadingLevel.None, SemanticProperties.GetHeadingLevel(untouched));
        Assert.Empty(untouched.StyleClass ?? []);
        Assert.Null(ToolTipProperties.GetText(untouched));
    }

    [Fact]
    public void N4_ADeferredCellRootsFailure_GoesToTheBoundaryAboveItsCollection()
    {
        var host = Host();
        Element Tree(bool label) => VStack(ErrorBoundary(
            CollectionView(new[] { "a" }, k => k, k => label
                ? Label(k).OnUnmount(_ => throw new InvalidOperationException("cell unmount failed"))
                : Button(k, () => { })),
            e => Label("fallback: " + e.Message)));
        host.Render(Tree(true));
        var view = (CollectionView)Stack(host)[0];
        Cells.Realize(view, 0);

        // The new template re-renders the kept cell inside this render: the cell root's pass end waits for the outer one.
        host.Render(Tree(false));
        host.Scheduler.Drain();
        Assert.Equal("fallback: cell unmount failed", ((MauiLabel)Stack(host)[0]).Text);
    }

    [Fact]
    public void N4_EachRootsReportIsIsolated_AThrowingOuterHandlerDoesntSkipTheCellRootsReport()
    {
        var host = Host();
        Element Tree(bool before) => VStack(
            before ? Label("outer").OnUnmount(_ => throw new InvalidOperationException("outer unmount failed")) : null,
            ErrorBoundary(
                CollectionView(new[] { "a" }, k => k, k => before
                    ? Label(k).OnUnmount(_ => throw new InvalidOperationException("cell unmount failed"))
                    : Button(k, () => { })),
                e => Label("fallback: " + e.Message)));
        host.Render(Tree(true));
        var view = (CollectionView)Stack(host)[1];
        var cellRoot = ((ReactorCell)Cells.Realize(view, 0)).RootForTests!;
        var cellReports = new List<string>();
        cellRoot.UnhandledException += error => cellReports.Add(error.Message);
        var outerReports = new List<string>();
        host.Root.UnhandledException += error =>
        {
            outerReports.Add(error.Message);
            throw error; // a handler that rethrows, reported first (the outer root's own failure)
        };

        try
        {
            host.Render(Tree(false));
        }
        catch (InvalidOperationException)
        {
        }
        Assert.Contains("outer unmount failed", outerReports); // the positive control: the outer handler ran and threw
        Assert.Equal(["cell unmount failed"], cellReports);
    }

    [Theory]
    [InlineData("onMount")]
    [InlineData("set")]
    public void N5_AFailedTakeOverInABoundary_LeavesTheSurvivingOwnersMarginMenuOrderAndTapAsTheyWere(string failing)
    {
        var shared = new MauiLabel();
        var log = new List<string>();
        var a = Host().Render(VStack(XamlHost(shared)
            .Margin(7)
            .OnTap(() => log.Add("a tap"))
            .WithContextFlyout(MenuItems(MenuItem("A", () => log.Add("a menu"))))
            .TabIndex(5)));
        var owner = MountRecords.Owner(shared);
        Assert.NotNull(owner);

        // Another root tries to take the view over, without any of A's declarations and with its own margin, and fails
        // after the hand-over (in its mount hook, or in its configuration).
        var declared = XamlHost(shared).Margin(9);
        var failingDeclaration = failing == "onMount"
            ? declared.OnMount(_ => throw new InvalidOperationException("take-over failed"))
            : declared.Set<XamlHostElement, View>(_ => throw new InvalidOperationException("take-over failed"));
        var b = Host().Render(VStack(ErrorBoundary(failingDeclaration, e => Label("fallback: " + e.Message))));

        Assert.Equal("fallback: take-over failed", ((MauiLabel)Stack(b)[0]).Text);
        Assert.Same(owner, MountRecords.Owner(shared));
        Assert.Same(shared, Stack(a)[0]);
        Assert.Equal(new Thickness(7), shared.Margin);
        var menu = Desktop.StateOf(shared)!.Menu!;
        Assert.Equal("A", menu.Present()!.Groups.SelectMany(g => g).Single().Title);
        Assert.Equal(5, Desktop.StateOf(shared)!.TabIndex);
        Assert.Single(shared.GestureRecognizers.OfType<TapGestureRecognizer>()).SendTapped(shared);
        Assert.Equal(["a tap"], log);
    }

    // ── PR #28 verification, round 3b: the takeover is a journal ────────────

    private static TestHost Failing(Element declared) =>
        Host().Render(VStack(ErrorBoundary(declared, e => Label("fallback: " + e.Message))));

    [Fact]
    public void N6_AFailedTakeOver_LeavesAValueTheAppWroteAlone()
    {
        var shared = new MauiLabel();
        Host().Render(VStack(XamlHost(shared).Margin(7)));
        shared.Margin = new Thickness(23); // the app's, after Reactor's 7

        // A declaration without a margin takes over and fails: the hand-over leaves the app's 23 (V4), and so must the undo.
        var b = Failing(XamlHost(shared).OnMount(_ => throw new InvalidOperationException("failed")));
        Assert.Equal("fallback: failed", ((MauiLabel)Stack(b)[0]).Text);
        Assert.Equal(new Thickness(23), shared.Margin);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void N6_AFailedTakeOverWithItsOwnMargin_GivesTheOwnerItsValueBack_OrTheAppsIfTheAppChangedIt(bool appChanged)
    {
        var shared = new MauiLabel();
        Host().Render(VStack(XamlHost(shared).Margin(7)));
        if (appChanged) shared.Margin = new Thickness(23);

        Failing(XamlHost(shared).Margin(8).OnMount(_ => throw new InvalidOperationException("failed")));
        Assert.Equal(new Thickness(appChanged ? 23 : 7), shared.Margin);
    }

    [Fact]
    public void N6_TheUndoRestoresOnlyWhatStillHoldsTheTakeOversWrite()
    {
        var shared = new MauiLabel();
        Host().Render(VStack(XamlHost(shared).Margin(7).Grid(2, 1)));

        // The take-over writes 8; the failing hook writes 31 after it, then throws. The undo's guard leaves 31 (it no longer
        // holds the take-over's 8), and puts back what does: the grid cell the hand-over took.
        Failing(XamlHost(shared).Margin(8).OnMount(v =>
        {
            v.Margin = new Thickness(31);
            throw new InvalidOperationException("failed");
        }));
        Assert.Equal(new Thickness(31), shared.Margin);
        Assert.Equal(2, Microsoft.Maui.Controls.Grid.GetRow(shared));
        Assert.Equal(1, Microsoft.Maui.Controls.Grid.GetColumn(shared));
    }

    [Fact]
    public void N7_ASharedDeclarationWhoseSecondTakeOverFails_LeavesTheSourcesTapMenuAndOrderDispatchingToTheSource()
    {
        var shared = new MauiLabel();
        var log = new List<string>();
        var mounts = 0;
        // One element (one modifiers object) in both roots: the take-over's diff from the owner's modifiers is empty.
        var declared = XamlHost(shared)
            .OnTap(() => log.Add("tap"))
            .WithContextFlyout(MenuItems(MenuItem("Item", () => log.Add("menu"))))
            .TabIndex(5)
            .OnMount(_ =>
            {
                if (++mounts > 1) throw new InvalidOperationException("second mount failed");
            });
        Host().Render(VStack(declared));
        var owner = MountRecords.Owner(shared)!;

        var b = Failing(declared);
        Assert.Equal("fallback: second mount failed", ((MauiLabel)Stack(b)[0]).Text);
        Assert.Same(owner, MountRecords.Owner(shared));
        Assert.Same(owner, Interaction.StateOf(shared)!.Node);
        var state = Desktop.StateOf(shared)!;
        Assert.Same(owner, state.Node);
        Assert.Equal(5, state.TabIndex);
        var menu = state.Menu!;
        Assert.False(menu.Retired);
        Assert.Same(owner, menu.Node);
        Assert.Single(shared.GestureRecognizers.OfType<TapGestureRecognizer>()).SendTapped(shared);
        menu.Present()!.Groups.SelectMany(g => g).Single().Invoke!();
        Assert.Equal(["tap", "menu"], log);
    }

    [Fact]
    public void N7_TheInteractionStatesCopy_CarriesEveryField()
    {
        // The snapshot copies field by field; a field added later and left out of CopyFrom would not be restored.
        var fields = typeof(Interaction.State).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        var source = new Interaction.State();
        foreach (var field in fields)
        {
            var sample = Sample(field.FieldType);
            // The oracle needs a value a missing copy would lose: never the default.
            Assert.False(sample is null || Equals(sample, field.FieldType.IsValueType ? Activator.CreateInstance(field.FieldType) : null), field.Name);
            field.SetValue(source, sample);
        }
        var copy = source.Copy();
        foreach (var field in fields) Assert.True(Equals(field.GetValue(source), field.GetValue(copy)), field.Name);

        static object? Sample(Type type) =>
            type == typeof(bool) ? true
            : type == typeof(Point) ? new Point(3, 4)
            : type == typeof(Point?) ? new Point(5, 6)
            : type == typeof(TimeSpan) ? TimeSpan.FromSeconds(7)
            : type == typeof(IDisposable) ? new MemoryStream()
            : Nullable.GetUnderlyingType(type) is { } underlying ? Activator.CreateInstance(underlying)
            : type.IsArray ? Array.CreateInstance(type.GetElementType()!, 1)
            : type.IsValueType || type.IsAbstract || type.IsInterface ? null
            : System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
    }

    // ── PR #28 verification, round 3c: the journal's exception safety ───────

    [Fact]
    public void J1_ATakeOverFailingInsideATapCallback_LeavesNoQueuedRemovalOfTheSourcesTap()
    {
        var shared = new MauiLabel();
        var log = new List<string>();
        var a = Host().Render(VStack(XamlHost(shared).OnTap(() => log.Add("a tap"))));
        var b = Host();
        var trigger = new MauiLabel();
        var c = Host().Render(VStack(XamlHost(trigger).OnTap(() =>
            b.Render(VStack(ErrorBoundary(XamlHost(shared).OnMount(_ => throw new InvalidOperationException("failed")), e => Label("fallback: " + e.Message)))))));

        // Inside the trigger's tap dispatch, recognizer changes are queued: the take-over queues the removal of the source's tap.
        Assert.Single(trigger.GestureRecognizers.OfType<TapGestureRecognizer>()).SendTapped(trigger);
        Assert.Equal("fallback: failed", ((MauiLabel)Stack(b)[0]).Text);
        a.Scheduler.Drain();
        b.Scheduler.Drain();
        c.Scheduler.Drain();

        Assert.Single(shared.GestureRecognizers.OfType<TapGestureRecognizer>()).SendTapped(shared);
        Assert.Equal(["a tap"], log);
    }

    [Fact]
    public void J2_ATakeOverWriteWhoseChangeNotificationThrows_IsStillUndone()
    {
        // The owner declares no margin, so the undo clears the take-over's: MAUI's SetValueCore leaves the property marked
        // as being set when a change notification throws, and queues every later SetValue of it on that object for good
        // (spec 907 L-2), so only a clear can undo that write.
        var shared = new MauiLabel();
        Host().Render(VStack(XamlHost(shared).Grid(2, 1)));
        shared.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(View.Margin) && shared.Margin == new Thickness(8)) throw new InvalidOperationException("notification failed");
        };

        var b = Failing(XamlHost(shared).Margin(8));
        Assert.Equal("fallback: notification failed", ((MauiLabel)Stack(b)[0]).Text);
        Assert.False(shared.IsSet(View.MarginProperty));
        Assert.Equal(2, Microsoft.Maui.Controls.Grid.GetRow(shared)); // the positive control: the owner's own declaration
    }

    [Fact]
    public void J3_AFailingRestore_StopsNotTheOwnershipRestore_AndTheMountsErrorStaysPrimary()
    {
        var shared = new MauiLabel();
        var log = new List<string>();
        Host().Render(VStack(XamlHost(shared).Margin(7).OnTap(() => log.Add("a tap")).WithContextFlyout(MenuItems(MenuItem("A", () => log.Add("a menu")))).TabIndex(5)));
        var owner = MountRecords.Owner(shared)!;
        var armed = false;
        shared.PropertyChanged += (_, e) =>
        {
            // Throws when the undo puts the owner's 7 back.
            if (armed && e.PropertyName == nameof(View.Margin) && shared.Margin == new Thickness(7)) throw new InvalidOperationException("restore notification failed");
        };
        var b = Host();
        var reported = new List<string>();
        b.Root.UnhandledException += error => reported.Add(error.Message);
        armed = true;
        b.Render(VStack(ErrorBoundary(XamlHost(shared).Margin(8).OnMount(_ => throw new InvalidOperationException("take-over failed")), e => Label("fallback: " + e.Message))));

        Assert.Equal("fallback: take-over failed", ((MauiLabel)Stack(b)[0]).Text); // the mount's exception stays primary
        Assert.Contains("restore notification failed", reported);                    // the undo's own, reported after
        // The positive control: the ownership restore ran after the failing property restore.
        Assert.Same(owner, Desktop.StateOf(shared)!.Node);
        Assert.Same(owner, Interaction.StateOf(shared)!.Node);
        Assert.Equal(5, Desktop.StateOf(shared)!.TabIndex);
        Assert.Single(shared.GestureRecognizers.OfType<TapGestureRecognizer>()).SendTapped(shared);
        Desktop.StateOf(shared)!.Menu!.Present()!.Groups.SelectMany(g => g).Single().Invoke!();
        Assert.Equal(["a tap", "a menu"], log);
    }

    [Fact]
    public void J4_WritesToAnotherNativeDuringTheTakeOver_SurviveItsRollback_AndANestedTakeOverDoesntEndTheOuterJournal()
    {
        var shared = new MauiLabel();
        var other = new MauiLabel();
        var plain = new MauiLabel();
        Host().Render(VStack(XamlHost(shared).Margin(7).Grid(2, 1)));
        Host().Render(VStack(XamlHost(other).Margin(5)));
        var plainHost = Host().Render(VStack(XamlHost(plain).Margin(5)));
        var otherHost = Host();
        var nested = false;
        shared.PropertyChanged += (_, e) =>
        {
            if (nested || e.PropertyName != nameof(View.Margin) || shared.Margin != new Thickness(8)) return;
            nested = true;
            // A change notification of the take-over's write renders other roots: one updates its own view (no take-over),
            // the other takes another view over (a nested journal).
            plainHost.Render(VStack(XamlHost(plain).Margin(99)));
            otherHost.Render(VStack(XamlHost(other).Margin(99)));
        };

        var b = Failing(XamlHost(shared).Margin(8).Grid(3, 1).OnMount(_ => throw new InvalidOperationException("failed")));
        Assert.Equal("fallback: failed", ((MauiLabel)Stack(b)[0]).Text);
        Assert.True(nested); // the premise: the nested render ran inside the take-over
        // The other roots' writes are their own and stand.
        Assert.Equal(new Thickness(99), plain.Margin);
        Assert.Equal(new Thickness(99), other.Margin);
        Assert.Same(other, Stack(otherHost)[0]);
        // The outer take-over's writes after the nested one ended were still recorded, and undone.
        Assert.Equal(new Thickness(7), shared.Margin);
        Assert.Equal(2, Microsoft.Maui.Controls.Grid.GetRow(shared));
    }

    [Fact]
    public void L3_WithoutABoundary_TheMountsErrorIsReportedFirst_WithTheUndosFailuresBehindIt()
    {
        var shared = new MauiLabel();
        Host().Render(VStack(XamlHost(shared).Margin(7)));
        var armed = false;
        shared.PropertyChanged += (_, e) =>
        {
            if (armed && e.PropertyName == nameof(View.Margin) && shared.Margin == new Thickness(7)) throw new InvalidOperationException("restore failed");
        };
        var b = Host();
        var reported = new List<Exception>();
        b.Root.UnhandledException += error =>
        {
            reported.Add(error);
            throw error; // a handler that rethrows: only its first report goes out
        };
        armed = true;
        Assert.ThrowsAny<Exception>(() => b.Render(VStack(XamlHost(shared).Margin(8).OnMount(_ => throw new InvalidOperationException("take-over failed")))));

        var first = Assert.Single(reported);
        var aggregate = Assert.IsType<AggregateException>(first);
        Assert.Equal("take-over failed", aggregate.InnerExceptions[0].Message);
        Assert.Contains(aggregate.InnerExceptions, e => e.Message == "restore failed");
    }
    // ── #30 MF2: the inclusion port hears a native that moved or left ─────────────────────────────────────────────────

    private sealed class MovedPort : IInclusionPort
    {
        public readonly List<IView> Moved = [];
        public InclusionFlags Read(object native) => default;
        public void Write(object native, InclusionFlags flags) { }
        public bool CanReadIntrinsic(object native) => true;
        public InclusionFlags DocumentedDefault(object native) => default;
        public void UnwindSemanticDelegate(object native) { }
        public void ApplyDeclared(object native, bool? inTree, bool? excluded) { }
        public void Isolate(object native) { }
        void IInclusionPort.Moved(IView view) => Moved.Add(view);
    }

    [Fact]
    public void MF2_AViewAnotherRootTakes_AndARetainedViewThatLeaves_AreReportedOnceEach_AnUpdateIsNot()
    {
        var port = new MovedPort();
        var previous = Inclusion.Port;
        Inclusion.Port = port;
        try
        {
            var shared = new MauiLabel();
            var a = Host().Render(VStack(XamlHost(shared)));
            a.Render(VStack(XamlHost(shared).Margin(3)));
            Assert.Empty(port.Moved); // a mount and an update move nothing

            var b = Host().Render(VStack(XamlHost(shared)));
            Assert.Same(shared, Stack(b)[0]);
            Assert.Equal([shared], port.Moved);

            port.Moved.Clear();
            var kept = new MauiLabel();
            var c = Host().Render(VStack(XamlHost(() => kept).Retain()));
            c.Render(VStack());
            Assert.Null(kept.Parent);
            Assert.Equal([kept], port.Moved);
        }
        finally
        {
            Inclusion.Port = previous;
        }
    }
}
