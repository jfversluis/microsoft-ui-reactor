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
    public void XH4_TheUntypedUpdater_RunsAtMount_AndForADifferingElement_NotForAnEqualOne()
    {
        var updates = 0;
        Func<View> factory = () => new MauiLabel();
        Action<View> updater = _ => updates++;
        var host = Host().Render(VStack(XamlHost(factory, updater)));
        Assert.Equal(1, updates);
        // The same closures: an equal element runs nothing, though it is a new record.
        host.Render(VStack(XamlHost(factory, updater)));
        Assert.Equal(1, updates);
        // The positive control: a closure over a changed value differs, and runs.
        var text = "b";
        host.Render(VStack(XamlHost(factory, v => { updates++; ((MauiLabel)v).Text = text; })));
        Assert.Equal(2, updates);
        Assert.Equal("b", ((MauiLabel)Stack(host)[0]).Text);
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
}
