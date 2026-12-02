using System.Reflection;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Animation;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests.Animation;

[Collection(nameof(AnimationState))]
public sealed class AnimationVerificationTests
{
    public sealed class CellState : Component<double>
    {
        public static Action<double>? SetScale;

        public override Element Render()
        {
            var (scale, setScale) = UseState(1.0);
            SetScale = setScale;
            return Label("cell").Opacity(Props).Scale(scale).Animate(Curve.Linear(640));
        }
    }

    public sealed class ListState : Component
    {
        public static Action<double>? SetOpacity;

        public override Element Render()
        {
            var (opacity, setOpacity) = UseState(1.0);
            SetOpacity = setOpacity;
            return CollectionView(new[] { "a" }, s => s, s => Component<CellState, double>(opacity));
        }
    }

    private static void OnThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }

    [Fact]
    public void ACommitBeforeTheMarshaledSetterRuns_DoesNotConsumeItsCapture()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Animated>());
        var x = h.Find<IView>("x");
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(80),
            () => OnThread(() => Animated.SetOpacity!(0)));
        Assert.False(done.IsCompleted);
        h.Render(Component<Animated>());
        var completedBeforeSetter = done.IsCompleted;
        h.Drain();
        var length = h.Current(x, AnimChannel.Opacity)!.Curve.LengthMs;
        Assert.True(!completedBeforeSetter && !done.IsCompleted && length == 80,
            $"task completed before setter={completedBeforeSetter}, after setter={done.IsCompleted}, curve={length}ms");
        h.Run(96);
        Assert.True(done.IsCompletedSuccessfully);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWaitingEnterWhoseHandlerConnectedBeforeRebind_DoesNotStartOnTheNewItem(bool direct)
    {
        using var h = new AnimationHarness(direct);
        AnimationDriver.ManagerOverride = null;
        Element Tree(string text) => VStack(Label(text).AutomationId("x")
            .Transition(Transition.Fade, Curve.Linear(160)));
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(160), () => h.Render(Tree("a")));
        h.Drain();
        var x = h.Find<IView>("x");
        Assert.NotNull(h.NodeOf(x).Anim!.WaitingEnter);
        AnimationDriver.ManagerOverride = h.Manager;
        if (x is DirectView d) d.Handler = new StubViewHandler();
        else ((VisualElement)x).Handler = new StubViewHandler();
        Assert.True(h.Host.Scheduler.Pending > 0);
        Assert.Null(h.NodeOf(x).Anim!.WaitingEnter);
        h.Host.Root.RenderRebind(Tree("b"));
        h.Drain();
        Assert.True(x.Opacity == 1 && done.IsCompleted,
            $"new item opacity={x.Opacity}; old enter waiter completed={done.IsCompleted}");
        Assert.True(h.Current(x, AnimChannel.Opacity) is not { Settled: false });
    }

    [Fact]
    public void ACellInsideAGhost_DoesNotRebindOrRunNewEffects()
    {
        using var h = new AnimationHarness();
        var log = new List<string>();
        Element Tree(bool show) => VStack(show
            ? CollectionView(new[] { "a", "b" }, k => k,
                k => Component<StateRow, StateRowProps>(new(k, false, log)))
                .AutomationId("list")
                .Transition(Transition.Exit(Transition.Fade), Curve.Linear(320))
            : null);
        h.Render(Tree(true));
        var list = h.Find<Microsoft.Maui.Controls.CollectionView>("list");
        var cell = Cells.Realize(list, 0);
        h.Drain();
        Assert.Equal("a plain 0", Cells.Text(cell));
        h.Render(Tree(false));
        Assert.True(h.NodeOf(list).Exiting);
        var before = log.Count;
        cell.BindingContext = Cells.Box(list, "b");
        h.Drain();
        Assert.True(Cells.Text(cell) == "a plain 0" && log.Count == before,
            $"ghost cell now '{Cells.Text(cell)}'; callbacks after exit: {string.Join(", ", log.Skip(before))}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADisabledFinalStepPostedFromAnotherThread_StillSettlesAfterMotionIsReenabled(bool direct)
    {
        using var h = new AnimationHarness(direct);
        Element Tree(bool show) => VStack(show ? Label("x").AutomationId("x")
            .Transition(Transition.Exit(Transition.Fade), Curve.Linear(5000)) : null);
        h.Render(Tree(true));
        var x = h.Find<IView>("x");
        h.Render(Tree(false));
        h.Run(64);
        var tween = h.Current(x, AnimChannel.Opacity)!;
        var before = x.Opacity;
        var step = typeof(ReactorRoot).GetMethod("Step", BindingFlags.NonPublic | BindingFlags.Instance)!;
        h.Manager.Ticker.SystemEnabled = false;
        OnThread(() => step.Invoke(h.Host.Root, [tween, 1.0]));
        Assert.Equal(before, x.Opacity);
        Assert.True(h.Host.Scheduler.Pending > 0);
        h.Manager.Ticker.SystemEnabled = true;
        h.Drain();
        Assert.True(tween.Settled && h.Host.Root.GhostCount == 0,
            $"final value={x.Opacity}, settled={tween.Settled}, reason={tween.Reason}, ghosts={h.Host.Root.GhostCount}");
    }

    [Fact]
    public void F2_AnAppFadeStartedAtTheDefaultValue_IsProbedBeforeItsFirstTick()
    {
        using var h = new AnimationHarness();
        Element Cell(string text) => VStack(Label(text).AutomationId("x"));
        h.Render(Cell("a"));
        var x = (VisualElement)h.Find<IView>("x");
        var fade = h.AppFade(x, 0, 1000);
        Assert.True(x.AnimationIsRunning("FadeToAsync"));
        h.Host.Root.RenderRebind(Cell("b"));
        Assert.True(fade.IsCompleted);
        h.Run(200);
        Assert.Equal(1, x.Opacity);
    }

    [Theory]
    [InlineData("Translation")]
    [InlineData("Scale")]
    [InlineData("Rotation")]
    public void F2_AnUndeclaredChannelAtItsDefault_IsProbedEvenOnAStoppedTicker(string name)
    {
        using var h = new AnimationHarness();
        Element Cell(string text) => VStack(Label(text).AutomationId("x"));
        h.Render(Cell("a"));
        var x = (VisualElement)h.Find<IView>("x");
        var channel = Enum.Parse<AnimChannel>(name);
        h.AppAnimate(x, AnimationDriver.Handle(channel), v =>
        {
            switch (channel)
            {
                case AnimChannel.Translation: x.TranslationY = v * 40; break;
                case AnimChannel.Scale: x.Scale = 1 + v; break;
                default: x.Rotation = v * 90; break;
            }
        }, 1000);
        Assert.True(x.AnimationIsRunning(AnimationDriver.Handle(channel)));
        h.Manager.Ticker.Stop();
        h.Host.Root.RenderRebind(Cell("b"));
        Assert.False(x.AnimationIsRunning(AnimationDriver.Handle(channel)));
        h.Manager.Ticker.Start();
        h.Run(200);
        Assert.Equal((0.0, 1.0, 0.0), (x.TranslationY, x.Scale, x.Rotation));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APostedDisabledFinalStep_FromThePreviousBindingWritesNothing(bool direct)
    {
        using var h = new AnimationHarness(direct);
        Element Tree(string text, double opacity) => VStack(Label(text).AutomationId("x")
            .Opacity(opacity).Animate(Curve.Linear(5000)));
        h.Render(Tree("a", 1));
        var x = h.Find<IView>("x");
        h.Render(Tree("a", 0));
        h.Run(64);
        var tween = h.Current(x, AnimChannel.Opacity)!;
        var step = typeof(ReactorRoot).GetMethod("Step", BindingFlags.NonPublic | BindingFlags.Instance)!;
        h.Manager.Ticker.SystemEnabled = false;
        OnThread(() => step.Invoke(h.Host.Root, [tween, 1.0]));
        h.Host.Root.RenderRebind(Tree("b", 0.7));
        h.Drain();
        Assert.Equal(SettleReason.Cancelled, tween.Reason);
        Assert.Equal(0.7, x.Opacity, 9);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AQueuedRebindAbort_DoesNotAbortTheGenerationStartedAfterTheRebind(bool direct)
    {
        using var h = new AnimationHarness(direct);
        Element Tree(string text, double opacity) => VStack(Label(text).AutomationId("x")
            .Opacity(opacity).Animate(Curve.Linear(320)));
        h.Render(Tree("a", 1));
        var x = h.Find<IView>("x");
        h.Render(Tree("a", 0));
        h.Run(64);
        var old = h.Current(x, AnimChannel.Opacity)!;
        AnimationDriver.EnterCallback();
        try { h.Host.Root.RenderRebind(Tree("b", 1)); }
        finally { AnimationDriver.ExitCallback(); }
        Assert.Equal(SettleReason.Cancelled, old.Reason);
        h.Render(Tree("c", 0.5));
        var current = h.Current(x, AnimChannel.Opacity)!;
        h.Drain();
        Assert.NotSame(old, current);
        Assert.False(current.Settled, $"a stale rebind abort settled the successor as {current.Reason}");
        h.Run(336);
        Assert.Equal(0.5, x.Opacity, 9);
    }

    [Fact]
    public void AChildWithItsOwnCapturedScope_StillContributesToItsParentScopesWaiter()
    {
        using var h = new AnimationHarness();
        h.Render(Component<ListState>());
        var cell = Cells.Realize((Microsoft.Maui.Controls.CollectionView)h.Host.RootView!, 0);
        h.Drain();
        var child = AnimationScope.WithAnimationAsync(Curve.Linear(320), () => CellState.SetScale!(0.5));
        var parent = AnimationScope.WithAnimationAsync(Curve.Linear(80), () => ListState.SetOpacity!(0));
        h.Host.Root.Render(Component<ListState>());
        h.Drain();
        var label = (VisualElement)cell.Content;
        Assert.False(child.IsCompleted);
        Assert.False(parent.IsCompleted,
            $"parent stopped waiting despite its cell still at opacity {label.Opacity} and scale {label.Scale}");
        h.Run(336);
        Assert.True(child.IsCompletedSuccessfully && parent.IsCompletedSuccessfully);
    }

    [Fact]
    public void S9_ConfiguredAndPlainHosts_HaveDistinctAbortPolicies()
    {
        using var h = new AnimationHarness();
        Element Tree(double opacity) => VStack(
            Label("plain").AutomationId("plain").Opacity(opacity),
            Label("configured").AutomationId("configured").Opacity(opacity).Animate(Curve.Linear(320), AnimateProperty.Scale));
        h.Render(Tree(1));
        var plain = (VisualElement)h.Find<IView>("plain");
        var configured = (VisualElement)h.Find<IView>("configured");
        var first = h.AppFade(plain, 0, 1000);
        var second = h.AppFade(configured, 0, 1000);
        h.Run(160);
        h.Render(Tree(0.5));
        Assert.False(first.IsCompleted);
        Assert.True(second.IsCompleted);
        h.Run(1200);
        Assert.Equal(0, plain.Opacity, 9);
        Assert.Equal(0.5, configured.Opacity, 9);
    }

    [Fact]
    public void ABranchingDrain_YieldsAtItsFallbackSnapshotInsteadOfDrainingNewWorkForever()
    {
        using var h = new AnimationHarness();
        var root = h.Host.Root;
        var enqueue = typeof(ReactorRoot).GetMethod("Enqueue", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var count = 0;
        void Work()
        {
            if (++count >= 10000) return;
            enqueue.Invoke(root, [(Action)Work]);
            enqueue.Invoke(root, [(Action)Work]);
        }
        enqueue.Invoke(root, [(Action)Work]);
        for (var i = 0; i < 8; i++) h.Host.Scheduler.RunOne();
        Assert.True(count < 1000, $"{count} callbacks ran without yielding");
        Assert.True(h.Host.Scheduler.Pending > 0);
        h.Drain();
        Assert.True(count >= 10000);
        Assert.Single(h.Reports, r => r.StartsWith("Drain", StringComparison.Ordinal));
    }

    // L1: a waiting enter's placeholder holds its waiter only until the watchdog's deadline; the enter still plays later.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWaitingEntersPlaceholder_ReleasesItsWaiterAtTheDeadline_AndTheEnterStillPlays(bool direct)
    {
        using var h = new AnimationHarness(direct);
        AnimationDriver.ManagerOverride = null;
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(160), () =>
            h.Render(VStack(Label("x").AutomationId("x").Transition(Transition.Fade, Curve.Linear(160)))));
        h.Drain();
        var x = h.Find<IView>("x");
        Assert.False(done.IsCompleted);
        Assert.Equal([AnimationDriver.WatchdogMs(160)], h.Timers.Select(t => t.DelayMs));
        h.FireTimers();
        Assert.True(done.IsCompletedSuccessfully, "a waiting enter held its waiter past the deadline");
        Assert.NotNull(h.NodeOf(x).Anim!.WaitingEnter);
        AnimationDriver.ManagerOverride = h.Manager;
        if (x is DirectView d) d.Handler = new StubViewHandler();
        else ((VisualElement)x).Handler = new StubViewHandler();
        h.Drain();
        h.Run(80);
        Assert.Equal(0.5, x.Opacity, 9);
        h.Run(96);
        Assert.Equal(1, x.Opacity, 9);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWaitingEntersDeadline_AfterTheEnterStarted_ReleasesNothing(bool direct)
    {
        using var h = new AnimationHarness(direct);
        AnimationDriver.ManagerOverride = null;
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(160), () =>
            h.Render(VStack(Label("x").AutomationId("x").Transition(Transition.Fade, Curve.Linear(160)))));
        h.Drain();
        var x = h.Find<IView>("x");
        var deadline = Assert.Single(h.Timers).Work;
        h.Timers.Clear();
        AnimationDriver.ManagerOverride = h.Manager;
        if (x is DirectView d) d.Handler = new StubViewHandler();
        else ((VisualElement)x).Handler = new StubViewHandler();
        h.Drain();
        h.Run(80);
        deadline();
        h.Drain();
        Assert.False(done.IsCompleted, "the placeholder's deadline released a waiter whose enter is mid-tween");
        h.Run(96);
        Assert.True(done.IsCompletedSuccessfully);
    }

    // V3: a contribution an earlier commit gave operations, then released by a marshaled no-op, still waits for them.
    [Fact]
    public void AMarshaledNoOpAfterAnEarlierCommit_KeepsWaitingForThatCommitsTween()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Animated>());
        var x = h.Find<IView>("x");
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(80), () =>
        {
            Animated.SetOpacity!(0);
            OnThread(() => Animated.SetOpacity!(0));
        });
        h.Drain();
        Assert.Equal(80u, h.Current(x, AnimChannel.Opacity)!.Curve.LengthMs);
        Assert.False(done.IsCompleted, "the no-op's release settled a waiter whose tween is running");
        h.Run(96);
        Assert.True(done.IsCompletedSuccessfully);
    }

    // V3: a contribution a not-yet-ready capture holds doesn't settle when an earlier commit's tween completes.
    [Fact]
    public void ATweenCompletingWhileALaterCaptureIsPending_DoesNotSettleTheWaiter()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Animated>());
        var x = h.Find<IView>("x");
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(80), () =>
        {
            Animated.SetOpacity!(0);
            OnThread(() => Animated.SetOpacity!(0.5));
        });
        h.Render(Component<Animated>());
        Assert.Equal(80u, h.Current(x, AnimChannel.Opacity)!.Curve.LengthMs);
        h.Manager.Advance(96);
        h.Drain();
        Assert.False(done.IsCompleted, "the first commit's tween completed the waiter before the marshaled setter's commit");
        Assert.False(h.Current(x, AnimChannel.Opacity)!.Settled);
        h.Run(96);
        Assert.True(done.IsCompletedSuccessfully);
        Assert.Equal(0.5, x.Opacity, 9);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference WaitingEnterThenUnmount(AnimationHarness h)
    {
        AnimationDriver.ManagerOverride = null;
        h.Render(VStack(Label("x").AutomationId("x").Transition(Transition.Fade, Curve.Linear(160))));
        var x = h.Find<IView>("x");
        Assert.NotNull(h.NodeOf(x).Anim!.WaitingEnter);
        h.Host.Root.Unmount();
        h.Drain();
        return new WeakReference(x);
    }

    // L1, as deviation 10 for the watchdog: the placeholder's pending deadline timer holds no torn-down view.
    [Fact]
    public void APendingEnterDeadline_KeepsATornDownViewNoLongerAlive()
    {
        using var h = new AnimationHarness();
        var weak = WaitingEnterThenUnmount(h);
        h.Writes.Clear();
        h.Releases.Clear();
        h.Aborts.Clear();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.NotEmpty(h.Timers);
        Assert.False(weak.IsAlive, "the pending deadline timer kept the torn-down view alive");
    }

    // V3 on MarkDirty's own marshaling: a capture made by an off-thread MarkDirty is taken only once its post runs.
    [Fact]
    public void AnOffThreadMarkDirtysCapture_IsNotTakenByACommitBeforeItsPostRuns()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Animated>());
        var node = h.NodeOf(h.Find<IView>("x"));
        while (!node.IsRenderable) node = node.Parent!;
        var done = AnimationScope.WithAnimationAsync(Curve.Linear(80), () => OnThread(() => h.Host.Root.MarkDirty(node)));
        h.Render(Component<Animated>());
        Assert.False(done.IsCompleted, "a commit before the posted MarkDirty ran took its capture");
        h.Drain();
        Assert.True(done.IsCompletedSuccessfully);
    }

    // V4: the child root's own curve wins for its writes; the owner's waiter still waits for them.
    [Fact]
    public void AChildWithItsOwnCapturedScope_AnimatesWithItsOwnCurve()
    {
        using var h = new AnimationHarness();
        h.Render(Component<ListState>());
        var cell = Cells.Realize((Microsoft.Maui.Controls.CollectionView)h.Host.RootView!, 0);
        h.Drain();
        var child = AnimationScope.WithAnimationAsync(Curve.Linear(320), () => CellState.SetScale!(0.5));
        var parent = AnimationScope.WithAnimationAsync(Curve.Linear(80), () => ListState.SetOpacity!(0));
        h.Host.Root.Render(Component<ListState>());
        h.Drain();
        var label = (VisualElement)cell.Content;
        h.Run(160);
        Assert.Equal(0.75, label.Scale, 9);
        Assert.False(parent.IsCompleted);
        h.Run(176);
        Assert.True(child.IsCompletedSuccessfully && parent.IsCompletedSuccessfully);
    }

    // V6 for finished: an off-thread finished carries whether the platform's animations were off when MAUI called it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOffThreadFinished_KeepsItsForceFinishEvidence(bool direct)
    {
        using var h = new AnimationHarness(direct);
        Element Tree(double opacity) => VStack(Label("x").AutomationId("x").Opacity(opacity).Animate(Curve.Linear(5000)));
        h.Render(Tree(1));
        var x = h.Find<IView>("x");
        h.Render(Tree(0));
        h.Run(64);
        var tween = h.Current(x, AnimChannel.Opacity)!;
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(ReactorRoot).GetMethod("Step", flags)!.Invoke(h.Host.Root, [tween, 1.0]);
        Assert.False(tween.Settled);
        h.Manager.Ticker.SystemEnabled = false;
        OnThread(() => typeof(ReactorRoot).GetMethod("Finished", flags)!.Invoke(h.Host.Root, [tween]));
        h.Manager.Ticker.SystemEnabled = true;
        h.Drain();
        Assert.Equal(SettleReason.ReducedMotion, tween.Reason);
    }
}
