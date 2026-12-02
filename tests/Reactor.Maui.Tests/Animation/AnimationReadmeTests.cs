using Microsoft.Maui;
using Microsoft.UI.Reactor.Maui.Animation;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests.Animation;

/// <summary>The README's animation snippets, compiled with the package's global usings and rendered.</summary>
[Collection(nameof(AnimationState))]
public sealed class AnimationReadmeTests
{
    private sealed record Item(string Id, string Title);

    private sealed class Snippets : Component
    {
        public static Action<bool>? SetOpen;
        public static Action<double>? SetOpacity;

        public override Element Render()
        {
            var (open, setOpen) = UseState(false);
            var (opacity, setOpacity) = UseState(1.0);
            SetOpen = setOpen;
            SetOpacity = setOpacity;
            var saved = open;
            var angle = open ? 90.0 : 0;
            Item[] items = open ? [new("1", "One")] : [new("1", "One"), new("2", "Two")];
            return VStack(
                Label("Saved").AutomationId("saved").Opacity(saved ? 1 : 0).Animate(Curve.Ease(250, Easing.CubicOut)),
                Border(Label("panel")).AutomationId("panel").Translation(open ? 0 : 320, 0).Animate(Curve.Ease(800, Easing.CubicOut), AnimateProperty.Offset),
                Label("▲").AutomationId("needle").Rotation(angle).Animate(Curve.Spring(dampingRatio: 0.5f, period: 0.3f)),
                VStack(items.Select(item => (Element)Label(item.Title).AutomationId(item.Id).WithKey(item.Id)
                    .Transition(Transition.Fade + Transition.Slide(Edge.Left), Curve.Ease(300))).ToArray()),
                Label("x").AutomationId("x").Opacity(opacity));
        }
    }

    [Fact]
    public async Task TheSnippets_AnimateAsTheReadmeSays()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Snippets>());
        var (saved, panel, needle, two) = (h.Find<IView>("saved"), h.Find<IView>("panel"), h.Find<IView>("needle"), h.Find<IView>("2"));
        Snippets.SetOpen!(true);
        h.Drain();
        Assert.Equal(250u, h.Current(saved, AnimChannel.Opacity)!.Curve.LengthMs);
        Assert.IsType<MauiEaseCurve>(((ViewElement)h.NodeOf(panel).Element).Modifiers!.AnimationConfig!.Curve);
        Assert.Equal(800u, h.Current(panel, AnimChannel.Translation)!.Curve.LengthMs);
        Assert.NotNull(h.Current(needle, AnimChannel.Rotation));
        Assert.Equal(1, h.Host.Root.GhostCount);
        h.Run(3100);
        Assert.Equal((1.0, 0.0, 90.0), (saved.Opacity, panel.TranslationX, needle.Rotation));
        Assert.Equal(0, h.Host.Root.GhostCount);
        Assert.DoesNotContain(two, h.FindAll());

        var x = h.Find<IView>("x");
        var done = AnimationScope.WithAnimationAsync(Curve.Ease(200), () => Snippets.SetOpacity!(0));
        h.Drain();
        Assert.False(done.IsCompleted);
        h.Run(224);
        await done;
        Assert.Equal(0, x.Opacity, 9);
    }
}
