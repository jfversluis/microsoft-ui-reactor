using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests.Animation;

[Collection(nameof(AnimationState))]
public sealed class AnimationSmokeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOpacityChange_Tweens_ToTheTarget(bool direct)
    {
        using var h = new AnimationHarness(direct);
        Element Tree(double opacity) => VStack(Label("x").AutomationId("x").Opacity(opacity).Animate(Curve.Linear(160)));
        h.Render(Tree(1));
        var x = h.Find<IView>("x");
        Assert.Equal(1, x.Opacity);
        h.Render(Tree(0));
        Assert.Equal(1, x.Opacity, 3);
        h.Tick(80);
        Assert.Equal(0.5, x.Opacity, 2);
        h.Tick(80);
        Assert.Equal(0, x.Opacity, 3);
        h.Tick(16);
        Assert.Equal(0, x.Opacity, 3);
    }
}
