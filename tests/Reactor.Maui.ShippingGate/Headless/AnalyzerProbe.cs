using Microsoft.UI.Reactor.Animation;

namespace ShipApp;

/// <summary>
/// The packed analyzers' check (run.sh greps the headless build): REACTOR_ANIM_003 must flag this async lambda, which
/// binds to WithAnimationAsync's Action as async void. Never called.
/// </summary>
internal static class AnalyzerProbe
{
    public static Task Misuse(Action<double> set) => AnimationScope.WithAnimationAsync(Curve.Linear(100), async () =>
    {
        await Task.Yield();
        set(1);
    });
}
