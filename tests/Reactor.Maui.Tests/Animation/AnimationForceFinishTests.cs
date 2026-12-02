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
}
