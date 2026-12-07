using Microsoft.UI.Reactor.Animation;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Maui.Factories;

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

/// <summary>
/// Spec 908 WAN1: Reactor's hook rules on a MAUI component, through the packed package. REACTOR_HOOKS_001 must flag the
/// hook called under a condition (once, here); <see cref="AnalyzerProbeClean"/> is the negative control. Never rendered.
/// </summary>
internal sealed class AnalyzerProbeConditionalHook : Component
{
    public bool Show { get; init; }

    public override Element Render()
    {
        if (Show)
        {
            var (count, _) = UseState(0);
            return Label($"{count}");
        }
        return Label("hidden");
    }
}

/// <summary>WAN1's negative control: the same component with its hook called unconditionally draws nothing.</summary>
internal sealed class AnalyzerProbeClean : Component
{
    public bool Show { get; init; }

    public override Element Render()
    {
        var (count, _) = UseState(0);
        return Label(Show ? $"{count}" : "hidden");
    }
}
