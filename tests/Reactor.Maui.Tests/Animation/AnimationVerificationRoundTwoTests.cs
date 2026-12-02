using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Animation;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests.Animation;

[Collection(nameof(AnimationState))]
public sealed class AnimationVerificationRoundTwoTests
{
    private static void OnThread(Action work)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { work(); }
            catch (Exception ex) { error = ex; }
        });
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANoOpSetter_DoesNotChangeAnAlreadyPendingScopedAnimation(bool marshalNoOp)
    {
        using var h = new AnimationHarness();
        h.Render(Component<Animated>());
        var x = h.Find<IView>("x");
        var changed = AnimationScope.WithAnimationAsync(Curve.Linear(80),
            () => OnThread(() => Animated.SetOpacity!(0)));
        var unchanged = AnimationScope.WithAnimationAsync(Curve.Linear(1000), () =>
        {
            if (marshalNoOp) OnThread(() => Animated.SetConfigured!(true));
            else Animated.SetConfigured!(true);
        });
        h.Drain();
        var length = h.Current(x, AnimChannel.Opacity)!.Curve.LengthMs;
        Assert.True(length == 80 && unchanged.IsCompleted,
            $"no-op was marshaled={marshalNoOp}: real change uses {length}ms, no-op task completed={unchanged.IsCompleted}");
        Assert.False(changed.IsCompleted);
        h.Run(96);
        Assert.True(changed.IsCompletedSuccessfully);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnExpiredEnterPlaceholder_DoesNotSettleAnotherRunningOperation(bool direct)
    {
        using var h = new AnimationHarness(direct);
        AnimationDriver.ManagerOverride = null;
        var ready = true;
        Element Tree() => VStack(
            ready ? Label("waiting").AutomationId("waiting").Transition(Transition.Fade, Curve.Linear(160)) : null,
            Label("running").AutomationId("running").Opacity(1).Animate(Curve.Linear(160)));
        h.Render(VStack(Label("running").AutomationId("running").Opacity(1).Animate(Curve.Linear(160)).WithKey("running")));
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(160), () => h.Render(Tree()));
        h.Drain();
        var waiting = h.Find<IView>("waiting");
        var deadline = Assert.Single(h.Timers).Work;
        h.Timers.Clear();
        AnimationDriver.ManagerOverride = h.Manager;
        var running = h.Find<IView>("running");
        if (running is DirectView d) d.Handler = new StubViewHandler();
        else ((VisualElement)running).Handler = new StubViewHandler();
        var other = AnimationScope.WithAnimationAsync(Curve.Linear(320), () =>
            h.Render(VStack(
                Label("waiting").AutomationId("waiting").Transition(Transition.Fade, Curve.Linear(160)),
                Label("running").AutomationId("running").Opacity(0).Animate(Curve.Linear(320)))));
        h.Run(80);
        Assert.False(done.IsCompleted);
        Assert.False(other.IsCompleted);
        deadline();
        h.Drain();
        Assert.True(done.IsCompletedSuccessfully);
        Assert.False(other.IsCompleted);
        Assert.True(running.Opacity is > 0 and < 1);
        h.Run(256);
        Assert.True(other.IsCompletedSuccessfully);
        Assert.Equal(0, running.Opacity, 9);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEnterDeadlinePostedBeforeRebind_CannotReleaseTheNewBindingsEnter(bool direct)
    {
        using var h = new AnimationHarness(direct);
        AnimationDriver.ManagerOverride = null;
        Element Tree(string text) => VStack(Label(text).AutomationId("x")
            .Transition(Transition.Fade, Curve.Linear(160)));
        var old = AnimationScope.WithAnimationAsync(Curve.Linear(160), () => h.Render(Tree("a")));
        h.Drain();
        var deadline = Assert.Single(h.Timers).Work;
        h.Timers.Clear();
        deadline();
        h.Host.Root.RenderRebind(Tree("b"));
        h.Drain();
        Assert.True(old.IsCompletedSuccessfully);
        var x = h.Find<IView>("x");
        Assert.Equal(1, x.Opacity, 9);
        Assert.Null(h.NodeOf(x).Anim!.WaitingEnter);
        AnimationDriver.ManagerOverride = h.Manager;
        if (x is DirectView d) d.Handler = new StubViewHandler();
        else ((VisualElement)x).Handler = new StubViewHandler();
        h.Drain();
        Assert.Equal(1, x.Opacity, 9);
    }

    // V7: a marshaled setter that marks an already-dirty node did ask for a render; its scope waits for that commit.
    [Fact]
    public void AMarshaledSetterOnAnAlreadyDirtyNode_KeepsItsCapture()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Animated>());
        var x = h.Find<IView>("x");
        var marshaled = AnimationScope.WithAnimationAsync(Curve.Linear(1000), () => OnThread(() => Animated.SetOpacity!(0.5)));
        var local = AnimationScope.WithAnimationAsync(Curve.Linear(80), () => Animated.SetOpacity!(0));
        h.Drain();
        Assert.NotNull(h.Current(x, AnimChannel.Opacity));
        Assert.False(marshaled.IsCompleted, "the marshaled setter's scope stopped waiting for the commit it asked for");
        h.Run(96);
        Assert.True(marshaled.IsCompletedSuccessfully && local.IsCompletedSuccessfully);
        Assert.Equal(0.5, x.Opacity, 9);
    }

    // V7: a marshaled setter whose mark a ghost rejects asked for nothing; its scope completes without another commit.
    [Fact]
    public void AMarshaledSetterOnAGhost_CompletesItsScopeWithoutAnUnrelatedCommit()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        Element Tree(bool show) => VStack(show ? Component<Leaver, Func<Element>>(
            () => Label("x").AutomationId("x").Transition(Transition.Fade, Curve.Linear(160))).WithKey("x") : null);
        h.Render(Tree(true));
        h.Run(176);
        h.Render(Tree(false));
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(80), () => OnThread(() => Leaver.Bump!()));
        h.Drain();
        Assert.True(done.IsCompletedSuccessfully, "a marshaled setter rejected by a ghost kept its scope waiting");
        h.Run(176);
        Assert.Equal(0, h.Host.Root.GhostCount);
    }
}
