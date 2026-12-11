using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 907 §4.1, headless: <c>.Behavior(...)</c> (BH1–BH7) and its place in the takeover journal.</summary>
public sealed class BehaviorTests : IDisposable
{
    private readonly RecordingInteractionPort _port = new();

    public BehaviorTests() => InteractionPort.Override = _port;

    public void Dispose() => InteractionPort.Override = null;

    /// <summary>A plain behavior that logs its attach and detach, and carries the value its update wrote.</summary>
    private sealed class Probe : Behavior<View>
    {
        public static int Created;
        public string Tag { get; set; } = "";
        public List<string> Log { get; } = [];
        public Func<string>? Detaching { get; set; }

        public Probe() => Created++;

        protected override void OnAttachedTo(View bindable)
        {
            base.OnAttachedTo(bindable);
            Log.Add("attach");
        }

        protected override void OnDetachingFrom(View bindable)
        {
            Log.Add("detach" + Detaching?.Invoke());
            base.OnDetachingFrom(bindable);
        }
    }

    private sealed class Other : Behavior<View>;

    private sealed class PageProbe : Behavior<Page>
    {
        public string Tag { get; set; } = "";
        public int Attached;
        public int Detached;

        protected override void OnAttachedTo(Page bindable)
        {
            base.OnAttachedTo(bindable);
            Attached++;
        }

        protected override void OnDetachingFrom(Page bindable)
        {
            Detached++;
            base.OnDetachingFrom(bindable);
        }
    }

    private static TestHost Host(string registry = "controls", List<object>? released = null)
    {
        var registry_ = registry == "direct" ? Direct.DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();
        if (released is not null) registry_.ReleaseNative = native => { released.Add(native); RemovedViews.Release(native); };
        return new TestHost(registry_);
    }

    private static IList<IView> Stack(TestHost host) => (IList<IView>)host.RootView!;

    private static View First(TestHost host) => (View)Stack(host)[0];

    // ── BH1, BH6: once per native, a Controls view ──────────────────────────

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void BH1_ABehaviorIsCreatedAndAttachedOncePerNative_AcrossRendersAndARebind_OnAControlsViewOnEitherRegistry(string registry)
    {
        var creates = 0;
        Element Tree(string text) => VStack(Label(text).Behavior(() => { creates++; return new Probe(); }, b => b.Tag = text));
        var host = Host(registry).Render(Tree("a"));
        var view = First(host);
        host.Render(Tree("b"));
        host.Render(Tree("c"));
        host.Root.RenderRebind(Tree("d"));

        Assert.IsAssignableFrom<MauiLabel>(view); // BH6: a Controls view on the direct registry too
        Assert.Same(view, First(host));
        Assert.Equal(1, creates);
        var probe = Assert.IsType<Probe>(Assert.Single(view.Behaviors));
        Assert.Equal(["attach"], probe.Log);
        Assert.Equal("d", probe.Tag); // updated in place (BH5), the rebound item's value (BH7)
    }

    [Fact]
    public void BH1_AnUnkeyedInsertionBeforeABehaviorOfTheSameType_ReplacesIt_AKeyedOneDoesnt()
    {
        static Probe Make() => new();
        // Unkeyed: the first Probe's identity is (Probe, 0). Declared second, the "a" declaration is (Probe, 1): a new one.
        var host = Host().Render(VStack(Label("x").Behavior(Make, b => b.Tag = "a")));
        var view = First(host);
        var a = Assert.IsType<Probe>(Assert.Single(view.Behaviors));
        host.Render(VStack(Label("x").Behavior(Make, b => b.Tag = "inserted").Behavior(Make, b => b.Tag = "a")));
        var unkeyed = view.Behaviors.Cast<Probe>().ToArray();
        Assert.Equal(2, unkeyed.Length);
        Assert.Same(a, unkeyed[0]);                 // the instance kept its identity, so it took the inserted declaration
        Assert.Equal("inserted", unkeyed[0].Tag);
        Assert.NotSame(a, unkeyed[1]);              // "a" is carried by a new instance: replaced
        Assert.Equal("a", unkeyed[1].Tag);

        // Keyed: the "a" behavior keeps its instance; the inserted one is new and goes before it, in declaration order.
        var keyedHost = Host().Render(VStack(Label("x").Behavior(Make, b => b.Tag = "a", key: "a")));
        var keyedView = First(keyedHost);
        var keyedA = Assert.IsType<Probe>(Assert.Single(keyedView.Behaviors));
        keyedHost.Render(VStack(Label("x").Behavior(Make, b => b.Tag = "inserted", key: "n").Behavior(Make, b => b.Tag = "a", key: "a")));
        var keyed = keyedView.Behaviors.Cast<Probe>().ToArray();
        Assert.Equal(2, keyed.Length);
        Assert.Same(keyedA, keyed[1]);
        Assert.Equal("a", keyed[1].Tag);
        Assert.Equal("inserted", keyed[0].Tag);
        Assert.Equal(["attach"], keyedA.Log);       // never detached
    }

    [Fact]
    public void BH1_AKeyRepeatedForOneType_IsAnError_AndTheSameKeyOnAnotherType_IsAnotherBehavior()
    {
        var label = Label("x").Behavior(() => new Probe(), key: "k");
        var error = Assert.Throws<ArgumentException>(() => label.Behavior(() => new Probe(), key: "k"));
        Assert.Contains("'k'", error.Message);

        var host = Host().Render(VStack(label.Behavior(() => new Other(), key: "k")));
        Assert.Equal([typeof(Probe), typeof(Other)], First(host).Behaviors.Select(b => b.GetType()));
    }

    // ── BH2: order, and the app's own behaviors ─────────────────────────────

    [Fact]
    public void BH2_TheAppsOwnBehaviorsAreNeverTouched_AndNewOnesFollowTheirDeclarations()
    {
        var mine = new Other();
        Element Tree(params string[] keys)
        {
            var label = Label("x").OnMount(v => v.Behaviors.Add(mine));
            foreach (var key in keys) label = label.Behavior(() => new Probe { Tag = key }, key: key);
            return VStack(label);
        }
        var host = Host().Render(Tree("a", "b"));
        var view = First(host);
        Assert.Equal(["a", "b", "app"], Tags(view)); // Reactor's at mount, then the app's from .OnMount

        host.Render(Tree("a", "c", "b"));
        Assert.Equal(["a", "c", "b", "app"], Tags(view));

        host.Render(Tree("c", "b"));
        Assert.Equal(["c", "b", "app"], Tags(view));

        host.Render(Tree());
        Assert.Equal(["app"], Tags(view));
        Assert.Same(mine, view.Behaviors[0]);

        static string[] Tags(View view) => [.. view.Behaviors.Select(b => b is Probe p ? p.Tag : "app")];
    }

    // ── BH3: detached at unmount, before the release ────────────────────────

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void BH3_AtUnmount_EachReactorBehaviorDetaches_AfterOnUnmount_AndBeforeTheRelease_TheAppsStays(string registry)
    {
        var released = new List<object>();
        var log = new List<string>();
        var mine = new Other();
        Probe? probe = null;
        var host = Host(registry, released).Render(VStack(Label("x")
            .OnMount(v => v.Behaviors.Add(mine))
            .OnUnmount(_ => log.Add("onUnmount"))
            .Behavior(() => probe = new Probe())));
        var view = First(host);
        probe!.Detaching = () => $" released={released.Contains(view)}";

        host.Render(VStack());
        Assert.Equal(["attach", "detach released=False"], probe.Log);
        Assert.Contains(view, released);
        Assert.Equal(["onUnmount"], log);
        Assert.Same(mine, Assert.Single(view.Behaviors)); // the app's behavior: never Reactor's to remove
        Assert.Empty(ReactorBehaviors.Of(view));
    }

    [Fact]
    public void BH3_OnUnmountRunsBeforeTheBehaviorsDetach()
    {
        var log = new List<string>();
        var probe = new Probe();
        var host = Host().Render(VStack(Label("x").OnUnmount(v => log.Add($"onUnmount sees {v.Behaviors.Count}")).Behavior(() => probe)));
        probe.Detaching = () => { log.Add("detach"); return ""; };
        host.Render(VStack());
        Assert.Equal(["onUnmount sees 1", "detach"], log);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BH3_ARetainedViewMovedBetweenHostsInOnePass_KeepsItsBehavior_AndLeavingReactorDetachesIt(bool newFirst)
    {
        var shared = new ContentView();
        var creates = 0;
        Element Hosted() => XamlHost(shared).Behavior(() => { creates++; return new Probe(); });
        Element Tree(bool moved)
        {
            var oldHost = VStack(moved ? null : Hosted()).WithKey("old");
            var newHost = VStack(moved ? Hosted() : null).WithKey("new");
            return newFirst ? VStack(newHost, oldHost) : VStack(oldHost, newHost);
        }
        var host = Host().Render(Tree(false));
        var probe = Assert.IsType<Probe>(Assert.Single(shared.Behaviors));

        host.Render(Tree(true));
        Assert.Same(probe, Assert.Single(shared.Behaviors));
        Assert.Equal(["attach"], probe.Log);
        Assert.Equal(1, creates);

        // The positive control: the retained view leaves Reactor, and Reactor's behavior with it.
        host.Render(VStack());
        Assert.Empty(shared.Behaviors);
        Assert.Equal(["attach", "detach"], probe.Log);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BH1_AViewMovedToADeclarationWithoutBehaviors_LosesThePreviousOwnersOnce_AndKeepsTheAppsOwn(bool newFirst)
    {
        var shared = new ContentView();
        var mine = new Other();
        shared.Behaviors.Add(mine);
        var probe = new Probe();
        Element Tree(bool moved)
        {
            var oldHost = VStack(moved ? null : XamlHost(shared).Behavior(() => probe)).WithKey("old");
            var newHost = VStack(moved ? XamlHost(shared) : null).WithKey("new");
            return newFirst ? VStack(newHost, oldHost) : VStack(oldHost, newHost);
        }
        var host = Host().Render(Tree(false));
        Assert.Equal([mine, probe], shared.Behaviors);

        host.Render(Tree(true));
        Assert.Same(mine, Assert.Single(shared.Behaviors));
        Assert.Equal(["attach", "detach"], probe.Log);
        Assert.Empty(ReactorBehaviors.Of(shared));
    }

    // ── BH4: late insertion ─────────────────────────────────────────────────

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void BH4_ABehaviorALaterRenderAdds_AttachesOnceAtTheAdd_AndDetachesOnceAtRemoval_TheControlUntouched(string registry)
    {
        var control = new Probe { Tag = "control" };
        Probe? late = null;
        Element Tree(bool withLate)
        {
            var label = Label("x").OnMount(v => v.Behaviors.Add(control));
            return VStack(withLate ? label.Behavior(() => late = new Probe { Tag = "late" }) : label);
        }
        var host = Host(registry).Render(Tree(false));
        var view = First(host);
        host.Render(Tree(true));
        Assert.Same(view, First(host)); // the same native: .OnMount made it a Controls view already
        Assert.Equal(["attach"], late!.Log);

        host.Render(Tree(true));
        host.Render(Tree(false));
        Assert.Equal(["attach", "detach"], late.Log);
        Assert.Equal(["attach"], control.Log);
        Assert.Same(control, Assert.Single(view.Behaviors));
    }

    // ── BH5: updated in place ───────────────────────────────────────────────

    [Fact]
    public void BH5_UpdateRunsAtMountAndOnEveryRender_InPlace_EvenWhenTheDeclarationIsEqual()
    {
        // XH4's rule as PR #28 H4 amended it: an update closure over state that outlives the render (a component's
        // Props, through `this`) compares equal from render to render while what it reads changes.
        var source = new Holder { Value = "red" };
        var updates = new List<string>();
        Func<Probe> create = () => new Probe();
        Action<Probe> update = b => { b.Tag = source.Value; updates.Add(source.Value); };
        var host = Host().Render(VStack(Label("x").Behavior(create, update)));
        var view = First(host);
        var probe = Assert.IsType<Probe>(Assert.Single(view.Behaviors));
        Assert.Equal(["red"], updates); // at mount, before the add (the attach sees it)

        source.Value = "blue";
        host.Render(VStack(Label("x").Behavior(create, update))); // an equal declaration
        Assert.Equal(["red", "blue"], updates);
        Assert.Equal("blue", probe.Tag);

        host.Render(VStack(Label("x").Behavior(create, b => { b.Tag = "green"; updates.Add("green"); })));
        Assert.Equal(["red", "blue", "green"], updates);
        Assert.Same(probe, Assert.Single(view.Behaviors)); // never recreated
        Assert.Equal("green", probe.Tag);
        Assert.Equal(["attach"], probe.Log);
    }

    private sealed class Holder
    {
        public string Value = "";
    }

    // ── Pages ───────────────────────────────────────────────────────────────

    [Fact]
    public void APageBehavior_IsAttachedOnce_UpdatedInPlace_AndDetachedWhenThePageLeaves()
    {
        var creates = 0;
        Element Tree(string tag) => Page("p", Label("x")).Behavior(() => { creates++; return new PageProbe(); }, b => b.Tag = tag);
        var host = Host().Render(Tree("a"));
        var page = host.View<ContentPage>();
        host.Render(Tree("b"));
        var probe = Assert.IsType<PageProbe>(Assert.Single(page.Behaviors));
        Assert.Equal(1, creates);
        Assert.Equal("b", probe.Tag);
        Assert.Equal(1, probe.Attached);

        host.Root.Unmount();
        Assert.Equal(1, probe.Detached);
        Assert.Empty(page.Behaviors);
    }

    // ── The takeover journal (spec 907 §3.8.2 item 21) ──────────────────────

    [Fact]
    public void AFailedTakeOver_GivesTheOwnerItsBehaviorsBack_TheSameInstances_AndRemovesTheTakeOversOwn()
    {
        var shared = new MauiLabel();
        var ownerProbe = new Probe { Tag = "owner" };
        Host().Render(VStack(XamlHost(shared).Behavior(() => ownerProbe, key: "owner")));

        var b = new TestHost(MauiHandlers.CreateRegistry()).Render(VStack(ErrorBoundary(
            XamlHost(shared).Behavior(() => new Probe { Tag = "takeover" }, key: "takeover").OnMount(_ => throw new InvalidOperationException("failed")),
            e => Label("fallback: " + e.Message))));
        Assert.Equal("fallback: failed", ((MauiLabel)Stack(b)[0]).Text);
        Assert.Same(ownerProbe, Assert.Single(shared.Behaviors));
        Assert.Same(ownerProbe, Assert.Single(ReactorBehaviors.Of(shared)).Behavior);
        Assert.Equal(["attach", "detach", "attach"], ownerProbe.Log); // the takeover removed it; the undo put it back
    }

    // ── PR #31's review ─────────────────────────────────────────────────────

    [Fact]
    public void M1_SharedModifiers_StillRunTheUpdate_WhenWhatItReadsChanged()
    {
        // `template with { … }` keeps the template's modifiers object, so the applier's equal-modifiers shortcut applies.
        var source = new Holder { Value = "red" };
        var template = Label("x").Behavior(() => new Probe(), b => b.Tag = source.Value);
        var host = Host().Render(VStack(template with { Text = "a" }));
        var probe = Assert.IsType<Probe>(Assert.Single(First(host).Behaviors));
        Assert.Equal("red", probe.Tag);

        source.Value = "blue";
        host.Render(VStack(template with { Text = "b" }));
        Assert.Equal("blue", probe.Tag);
        Assert.Same(probe, Assert.Single(First(host).Behaviors));
    }

    [Theory]
    [InlineData("onMount")]       // the mount hook throws after the behaviors attached
    [InlineData("createThrows")]  // a later behavior's factory throws
    [InlineData("createNull")]    // a later behavior's factory returns null
    [InlineData("updateThrows")]  // a later behavior's update throws (before that one is attached)
    public void M2_AFailedFirstMountOfAnAppOwnedView_TakesItsBehaviorsBack_AndTheAppsStay(string failure)
    {
        var shared = new MauiLabel();
        var mine = new Other();
        shared.Behaviors.Add(mine);
        var first = new Probe();
        var declared = XamlHost(shared).Behavior(() => first, key: "first");
        declared = failure switch
        {
            "onMount" => declared.OnMount(_ => throw new InvalidOperationException("failed")),
            "createThrows" => declared.Behavior<XamlHostElement, Probe>(() => throw new InvalidOperationException("failed"), key: "second"),
            "createNull" => declared.Behavior<XamlHostElement, Probe>(() => null!, key: "second"),
            _ => declared.Behavior(() => new Probe(), _ => throw new InvalidOperationException("failed"), key: "second"),
        };
        var host = Host().Render(VStack(ErrorBoundary(declared, e => Label("fallback: " + e.GetType().Name))));

        Assert.StartsWith("fallback:", Assert.IsType<MauiLabel>(Stack(host)[0]).Text);
        Assert.Same(mine, Assert.Single(shared.Behaviors));
        Assert.Equal(["attach", "detach"], first.Log);
        Assert.Empty(ReactorBehaviors.Of(shared));
    }

    [Fact]
    public void M5_AFailedTakeOver_GivesASharedIdentityTheOwnersValuesBack()
    {
        var shared = new MauiLabel();
        var probe = new Probe();
        Host().Render(VStack(XamlHost(shared).Behavior(() => probe, b => b.Tag = "owner", key: "k")));
        Assert.Equal("owner", probe.Tag);

        // The same identity in the takeover's declaration: the instance is kept and updated with the takeover's value.
        var b = new TestHost(MauiHandlers.CreateRegistry()).Render(VStack(ErrorBoundary(
            XamlHost(shared).Behavior(() => new Probe(), p => p.Tag = "takeover", key: "k").OnMount(_ => throw new InvalidOperationException("failed")),
            e => Label("fallback: " + e.Message))));
        Assert.Equal("fallback: failed", ((MauiLabel)Stack(b)[0]).Text);
        Assert.Same(probe, Assert.Single(shared.Behaviors));
        Assert.Equal("owner", probe.Tag);
    }

    [Fact]
    public void T1_APageBehaviorDroppedByARender_IsDetached_WhileThePageStays()
    {
        var probe = new PageProbe();
        var host = Host().Render(Page("p", Label("x")).Behavior(() => probe));
        var page = host.View<ContentPage>();
        Assert.Same(probe, Assert.Single(page.Behaviors));

        host.Render(Page("p", Label("y")));
        Assert.Same(page, host.View<ContentPage>());
        Assert.Empty(page.Behaviors);
        Assert.Equal(1, probe.Detached);
    }

    [Theory]
    [InlineData("createThrows")]
    [InlineData("updateThrows")]
    public void M2_AFailedPageMount_DetachesThePageBehaviorsAttachedBeforeTheFailure(string failure)
    {
        var first = new PageProbe();
        var page = Page("p", Label("x")).Behavior(() => first, key: "first");
        page = failure == "createThrows"
            ? page.Behavior<PageProbe>(() => throw new InvalidOperationException("failed"), key: "second")
            : page.Behavior(() => new PageProbe(), _ => throw new InvalidOperationException("failed"), key: "second");
        var host = Host().Render(ErrorBoundary(page, e => Label("fallback: " + e.Message)));

        Assert.Equal("fallback: failed", host.View<MauiLabel>().Text);
        Assert.Equal(1, first.Attached); // the positive control: it was attached before the failure
        Assert.Equal(1, first.Detached);
    }

    // ── Known limitation L-4 (spec 907 §3.8.6, §4.6.5) ──────────────────────

    [Theory]
    [InlineData(true)]   // the owner declares an update: the rollback gives its values back (M5)
    [InlineData(false)]  // the owner configures the behavior only in create: the takeover's update writes stay (L-4)
    public void L4_AFailedTakeOver_RestoresASharedBehaviorsValuesOnlyThroughTheOwnersUpdate(bool ownerUpdates)
    {
        var shared = new MauiLabel();
        var probe = new Probe { Tag = "owner" };
        var owner = ownerUpdates
            ? XamlHost(shared).Behavior(() => probe, b => b.Tag = "owner", key: "k")
            : XamlHost(shared).Behavior(() => probe, key: "k");
        Host().Render(VStack(owner));

        new TestHost(MauiHandlers.CreateRegistry()).Render(VStack(ErrorBoundary(
            XamlHost(shared).Behavior(() => new Probe(), p => p.Tag = "takeover", key: "k").OnMount(_ => throw new InvalidOperationException("failed")),
            e => Label("fallback: " + e.Message))));

        Assert.Same(probe, Assert.Single(shared.Behaviors)); // identity kept either way: create is never replayed
        Assert.Equal(ownerUpdates ? "owner" : "takeover", probe.Tag);
    }
}

