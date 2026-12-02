using Microsoft.Maui.Animations;
using Microsoft.UI.Reactor.Maui.Animation;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests.Animation;

/// <summary>
/// S10 on MAUI's real <see cref="AnimationManager"/>: switching the platform's animations off mid-tween force-finishes
/// what runs (the ticker's one last fire, <c>Ticker.OnSystemEnabledChanged</c>), and Reactor's generations settle at
/// their targets — a tween, and a compound exit whose ghost then leaves.
/// </summary>
[Collection(nameof(AnimationState))]
public sealed class AnimationForceFinishTests
{
    /// <summary>A ticker the test pulses; <see cref="Disable"/> goes through MAUI's own SystemEnabled setter.</summary>
    private sealed class FakeTicker : Ticker
    {
        private bool _running;
        public override bool IsRunning => _running;
        public override void Start() => _running = true;
        public override void Stop() => _running = false;
        public void Pulse() => Fire?.Invoke();
        public void Disable() => SystemEnabled = false;

        // Off without the last fire that force-finishes: reported disabled, nothing more happens.
        private bool _quietlyOff;
        public void DisableQuietly() => _quietlyOff = true;
        public override bool SystemEnabled { get => !_quietlyOff && base.SystemEnabled; protected set => base.SystemEnabled = value; }
    }

    private static (AnimationHarness H, FakeTicker Ticker) Harness()
    {
        var h = new AnimationHarness();
        var ticker = new FakeTicker();
        AnimationDriver.ManagerOverride = new AnimationManager(ticker);
        return (h, ticker);
    }

    private static void Pulses(AnimationHarness h, FakeTicker ticker, int count)
    {
        for (var i = 0; i < count; i++)
        {
            Thread.Sleep(5);
            ticker.Pulse();
            h.Drain();
        }
    }

    [Fact]
    public void MotionSwitchedOffMidTween_LandsTheTarget()
    {
        var (h, ticker) = Harness();
        using var _ = h;
        Element Tree(double opacity) => VStack(Label("x").AutomationId("x").Opacity(opacity).Animate(Curve.Linear(5000)));
        h.Render(Tree(1));
        var x = h.Find<IView>("x");
        h.Render(Tree(0));
        var tween = h.Current(x, AnimChannel.Opacity)!;
        Pulses(h, ticker, 3);
        Assert.InRange(x.Opacity, 0.01, 0.999);
        ticker.Disable();
        h.Drain();
        Assert.Equal(0, x.Opacity, 9);
        Assert.Equal(SettleReason.ReducedMotion, tween.Reason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MotionSwitchedOffMidExit_FinishesTheCompoundExit_AndTheGhostLeaves(bool direct)
    {
        var h = new AnimationHarness(direct);
        using var _ = h;
        var ticker = new FakeTicker();
        AnimationDriver.ManagerOverride = new AnimationManager(ticker);
        var completed = 0;
        Microsoft.UI.Reactor.Hosting.ReactorRoot.OperationCompleted = o => { if (o.Kind == OperationKind.Exit) completed++; };
        try
        {
            Element Tree(bool show) => VStack(Label("a").AutomationId("a"),
                show ? Label("x").AutomationId("x").Transition(Transition.Exit(Transition.Fade + Transition.Slide(Edge.Left)), Curve.Linear(5000)) : null);
            h.Render(Tree(true));
            var x = h.Find<IView>("x");
            h.Render(Tree(false));
            Assert.Equal(1, h.Host.Root.GhostCount);
            Pulses(h, ticker, 3);
            Assert.Contains(x, h.FindAll());
            ticker.Disable();
            h.Drain();
            Assert.Equal(0, h.Host.Root.GhostCount);
            Assert.DoesNotContain(x, h.FindAll());
            Assert.Equal(1, completed);
        }
        finally
        {
            Microsoft.UI.Reactor.Hosting.ReactorRoot.OperationCompleted = null;
        }
    }

    // Android (round 6, device): MAUI force-finishes on the thread that delivered the duration-scale change, not the UI
    // thread. Reactor's callbacks are marshaled to its own thread: nothing is written from the other one.
    [Fact]
    public void AForceFinishOffTheUIThread_IsMarshaled_ThenLandsAndTheGhostLeaves()
    {
        var (h, ticker) = Harness();
        using var _ = h;
        Element Tree(bool show) => VStack(Label("a").AutomationId("a"),
            show ? Label("x").AutomationId("x").Transition(Transition.Exit(Transition.Fade + Transition.Slide(Edge.Left)), Curve.Linear(5000)) : null);
        h.Render(Tree(true));
        var x = h.Find<IView>("x");
        h.Render(Tree(false));
        Pulses(h, ticker, 3);
        var shown = x.Opacity;
        var platform = new Thread(ticker.Disable);
        platform.Start();
        platform.Join();
        Assert.Equal(shown, x.Opacity, 9);
        Assert.True(h.Host.Scheduler.Pending > 0);
        h.Drain();
        Assert.Equal(0, h.Host.Root.GhostCount);
        Assert.DoesNotContain(x, h.FindAll());
    }

    // Android (round 6, device): MAUI's force-finish there writes the end and never calls finished. With the ticker
    // disabled, the final step itself settles the generation (ReducedMotion), so an exit doesn't wait for its watchdog.
    [Fact]
    public void AForceFinishedStepWithoutFinished_SettlesTheExit()
    {
        var (h, ticker) = Harness();
        using var _ = h;
        Element Tree(bool show) => VStack(Label("a").AutomationId("a"),
            show ? Label("x").AutomationId("x").Transition(Transition.Exit(Transition.Fade), Curve.Linear(5000)) : null);
        h.Render(Tree(true));
        var x = h.Find<IView>("x");
        h.Render(Tree(false));
        Pulses(h, ticker, 2);
        var tween = h.Current(x, AnimChannel.Opacity)!;
        // MAUI's FinishImmediately as Android leaves it: the ticker is off, the last step runs, finished never comes.
        ticker.DisableQuietly();
        var step = typeof(Microsoft.UI.Reactor.Hosting.ReactorRoot).GetMethod("Step", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        step.Invoke(h.Host.Root, [tween, 1.0]);
        h.Drain();
        Assert.Equal(SettleReason.ReducedMotion, tween.Reason);
        Assert.Equal(0, h.Host.Root.GhostCount);
    }
}
