using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Animation;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests.Animation;

[Collection(nameof(AnimationState))]
public sealed class AnimationReviewTests
{
    public sealed class AnimatedList : Component
    {
        public static Action<double>? SetOpacity;

        public override Element Render()
        {
            var (opacity, setOpacity) = UseState(1.0);
            SetOpacity = setOpacity;
            return CollectionView(new[] { "a" }, s => s,
                s => Label(s).Opacity(opacity).Animate(Curve.Linear(320)));
        }
    }

    [Fact]
    public void GhostStateChangeAsync_CompletesWithoutAnUnrelatedCommit()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        Element Tree(bool show) => VStack(show ? Component<Leaver, Func<Element>>(
            () => Label("x").AutomationId("x").Transition(Transition.Fade, Curve.Linear(160))).WithKey("x") : null);
        h.Render(Tree(true));
        h.Run(176);
        h.Render(Tree(false));
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(80), () => Leaver.Bump!());
        h.Drain();
        h.Run(400);
        Assert.Equal(0, h.Host.Root.GhostCount);
        Assert.True(done.IsCompleted, "scope hung after its ignored ghost update and all exits completed");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PendingEnter_AsyncWaiterWaitsUntilTheHandlerArrives(bool direct)
    {
        using var h = new AnimationHarness(direct);
        AnimationDriver.ManagerOverride = null;
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(160), () =>
            h.Render(VStack(Label("x").AutomationId("x").Transition(Transition.Fade, Curve.Linear(160)))));
        var x = h.Find<IView>("x");
        Assert.NotNull(h.NodeOf(x).Anim!.WaitingEnter);
        Assert.Equal(0, x.Opacity);
        h.Drain();
        var completedBeforeHandler = done.IsCompleted;
        AnimationDriver.ManagerOverride = h.Manager;
        if (x is DirectView d) d.Handler = new StubViewHandler();
        else ((VisualElement)x).Handler = new StubViewHandler();
        h.Drain();
        h.Run(80);
        Assert.Equal(0.5, x.Opacity, 9);
        Assert.False(completedBeforeHandler, "scope completed before the handler arrived; the enter is now mid-tween at opacity 0.5");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UpdatingAPendingEnter_ThenAttachingNeverRestartsFromTheObsoleteStart(bool direct)
    {
        using var h = new AnimationHarness(direct);
        AnimationDriver.ManagerOverride = null;
        Element Tree(double opacity) => VStack(Label("x").AutomationId("x").Opacity(opacity)
            .Transition(Transition.Fade, Curve.Linear(160)));
        h.Render(Tree(1));
        var x = h.Find<IView>("x");
        Assert.Equal(0, x.Opacity);
        h.Render(Tree(0.5));
        AnimationDriver.ManagerOverride = h.Manager;
        if (x is DirectView d) d.Handler = new StubViewHandler();
        else ((VisualElement)x).Handler = new StubViewHandler();
        h.Drain();
        h.Run(176);
        Assert.Equal(0.5, x.Opacity, 9);
    }

    [Fact]
    public void TwoMarshaledSetters_FirstNoOpDoesNotReleaseTheSecondChangesScope()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Animated>());
        var x = h.Find<IView>("x");
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(80), () =>
        {
            var thread = new Thread(() =>
            {
                Animated.SetConfigured!(true);
                Animated.SetOpacity!(0);
            });
            thread.Start();
            thread.Join();
        });
        Assert.False(done.IsCompleted);
        h.Drain();
        var length = h.Current(x, AnimChannel.Opacity)!.Curve.LengthMs;
        Assert.True(length == 80 && !done.IsCompleted,
            $"expected length 80 and pending task, got length {length} and completed task {done.IsCompleted}");
        h.Run(96);
        Assert.True(done.IsCompletedSuccessfully);
    }

    [Fact]
    public void ACellInsideAGhost_TakesNoStateDrivenReconciliation()
    {
        using var h = new AnimationHarness();
        var log = new List<string>();
        Element Tree(bool show) => VStack(show
            ? CollectionView(new[] { "a" }, k => k,
                k => Component<StateRow, StateRowProps>(new(k, false, log)))
                .AutomationId("list")
                .Transition(Transition.Exit(Transition.Fade), Curve.Linear(320))
            : null);
        h.Render(Tree(true));
        var list = h.Find<Microsoft.Maui.Controls.CollectionView>("list");
        var cell = Cells.Realize(list, 0);
        h.Drain();
        Assert.Equal("a plain 0", Cells.Text(cell));
        StateRow.SetCount["a"](1);
        h.Drain();
        Assert.Equal("a plain 1", Cells.Text(cell));
        h.Render(Tree(false));
        Assert.True(h.NodeOf(list).Exiting);
        StateRow.SetCount["a"](2);
        h.Drain();
        Assert.Equal("a plain 1", Cells.Text(cell));
    }

    [Fact]
    public void ACellInsideAGhost_DoesNotReportControlledInput()
    {
        using var h = new AnimationHarness();
        var reports = 0;
        Element Tree(bool show) => VStack(show
            ? CollectionView(new[] { "a" }, k => k,
                k => Entry("a") with { OnTextChanged = _ => reports++ })
                .AutomationId("list")
                .Transition(Transition.Exit(Transition.Fade), Curve.Linear(320))
            : null);
        h.Render(Tree(true));
        var list = h.Find<Microsoft.Maui.Controls.CollectionView>("list");
        var cell = Cells.Realize(list, 0);
        var entry = (Microsoft.Maui.Controls.Entry)cell.Content;
        entry.Text = "live";
        h.Drain();
        Assert.Equal(1, reports);
        h.Render(Tree(false));
        Assert.True(h.NodeOf(list).Exiting);
        entry.Text = "late platform event";
        h.Drain();
        Assert.Equal(1, reports);
    }

    [Fact]
    public void ScopeOnAParentStateChange_TracksTheCellAnimationsItCauses()
    {
        using var h = new AnimationHarness();
        h.Render(Component<AnimatedList>());
        var cell = Cells.Realize((Microsoft.Maui.Controls.CollectionView)h.Host.RootView!, 0);
        var x = (VisualElement)cell.Content;
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(80), () => AnimatedList.SetOpacity!(0));
        h.Drain();
        var completedAtCommit = done.IsCompleted;
        h.Run(96);
        Assert.True(!completedAtCommit && x.Opacity == 0,
            $"parent scope completed at commit={completedAtCommit}; cell opacity after 96 ms is {x.Opacity} instead of the scoped 80 ms target 0");
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference RemovedSibling(AnimationHarness h, bool animate)
    {
        Element Tree(bool show, double opacity) => VStack(
            animate ? Label("keep").AutomationId("keep").Opacity(opacity).Animate(Curve.Linear(80)) : Label("keep").AutomationId("keep").Opacity(opacity),
            show ? animate ? Label("remove").AutomationId("remove").Opacity(opacity).Animate(Curve.Linear(80)) : Label("remove").AutomationId("remove").Opacity(opacity) : null);
        h.Render(Tree(true, 1));
        h.Render(Tree(true, 0));
        h.Run(96);
        var weak = new WeakReference(h.Find<IView>("remove"));
        h.Render(Tree(false, 0));
        h.Drain();
        h.Writes.Clear();
        h.Releases.Clear();
        h.Timers.Clear();
        return weak;
    }

    [Fact]
    public void CompletedSharedOperation_DoesNotKeepAnUnmountedSiblingAlive()
    {
        using var h = new AnimationHarness();
        var plain = RemovedSibling(h, animate: false);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(plain.IsAlive, "positive control: an unanimated removed sibling can be collected");
        var animated = RemovedSibling(h, animate: true);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(animated.IsAlive, "the kept view's completed operation retained its removed animated sibling");
        // What the kept view's settled tween still reaches: a completed operation holding no waiter, no ghost, no tween.
        var operation = h.Current(h.Find<IView>("keep"), AnimChannel.Opacity)!.Operation!;
        Assert.True(operation.Completed);
        Assert.Empty(operation.Contributions);
        Assert.Null(operation.Ghost);
    }

    // G6: a state change on an unmounted node, inside a scope, commits nothing: its waiter settles, and its curve doesn't
    // reach the next, unrelated commit.
    [Fact]
    public void AScopedChangeOnAnUnmountedNode_SettlesItsWaiter_AndLeaksNoCurve()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        Element Tree(bool show, double opacity) => VStack(
            show ? Component<Leaver, Func<Element>>(() => Label("x").AutomationId("x")).WithKey("x") : null,
            Label("y").AutomationId("y").Opacity(opacity).Animate(Curve.Linear(160)));
        h.Render(Tree(true, 1));
        var bump = Leaver.Bump!;
        h.Render(Tree(false, 1));
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(1000), () => bump());
        h.Drain();
        Assert.True(done.IsCompletedSuccessfully, "the waiter hung on a change its unmounted node never commits");
        h.Render(Tree(false, 0));
        Assert.Equal(160u, h.Current(h.Find<IView>("y"), AnimChannel.Opacity)!.Curve.LengthMs);
    }

    // G6 (exiting): the same on a ghost, and the curve of its ignored change doesn't leak either.
    [Fact]
    public void AScopedChangeOnAGhost_LeaksNoCurveIntoTheNextCommit()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        Element Tree(bool show, double opacity) => VStack(
            show ? Component<Leaver, Func<Element>>(() => Label("x").AutomationId("x").Transition(Transition.Fade, Curve.Linear(320))).WithKey("x") : null,
            Label("y").AutomationId("y").Opacity(opacity).Animate(Curve.Linear(160)));
        h.Render(Tree(true, 1));
        h.Run(336);
        h.Render(Tree(false, 1));
        Assert.Equal(1, h.Host.Root.GhostCount);
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(1000), () => Leaver.Bump!());
        h.Drain();
        Assert.True(done.IsCompletedSuccessfully);
        h.Render(Tree(false, 0));
        Assert.Equal(160u, h.Current(h.Find<IView>("y"), AnimChannel.Opacity)!.Curve.LengthMs);
    }

    // G5's other half: a waiting enter that is abandoned (its view unmounted, or its cell rebound) releases its waiter.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void AnAbandonedWaitingEnter_ReleasesItsWaiter(bool direct, bool rebind)
    {
        using var h = new AnimationHarness(direct);
        AnimationDriver.ManagerOverride = null;
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(160), () =>
            h.Render(VStack(Label("x").AutomationId("x").Transition(Transition.Fade, Curve.Linear(160)))));
        h.Drain();
        Assert.False(done.IsCompleted);
        if (rebind) h.Host.Root.RenderRebind(VStack(Label("y").AutomationId("x").Transition(Transition.Fade, Curve.Linear(160))));
        else h.Render(VStack());
        h.Drain();
        Assert.True(done.IsCompletedSuccessfully, "an abandoned waiting enter kept its waiter open");
    }
}
