using Microsoft.UI.Reactor.Maui.Animation;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests.Animation;

/// <summary>
/// Spec 071 §3.6's property matrix: for each of the four channels on both registries, an animated step set under
/// <c>.Animate</c>, updated mid-tween, an equal render mid-tween, cleared mid-tween, and a themed change that animates
/// under the host's own configuration only. Translation's one-axis cases are in <c>AnimationOwnershipTests</c> (D4).
/// </summary>
[Collection(nameof(AnimationState))]
public sealed class AnimationMatrixTests
{
    public static TheoryData<string, bool> Cases()
    {
        var data = new TheoryData<string, bool>();
        foreach (var channel in new[] { "Opacity", "Translation", "Scale", "Rotation" })
            foreach (var direct in new[] { false, true })
                data.Add(channel, direct);
        return data;
    }

    private static AnimChannel Channel(string name) => Enum.Parse<AnimChannel>(name);

    // Rest, a target, a second target: distinct, so every step changes the value.
    private static (double At, double Target, double Second) Values(string channel) => channel switch
    {
        "Opacity" => (1, 0.2, 0.6),
        "Translation" => (0, 80, 30),
        "Scale" => (1, 0.5, 0.8),
        _ => (0, 90, 30),
    };

    private static LabelElement Declare(LabelElement label, string channel, double? value) => value is not { } v ? label : channel switch
    {
        "Opacity" => label.Opacity(v),
        "Translation" => label.Translation(v, 0),
        "Scale" => label.Scale(v),
        _ => label.Rotation(v),
    };

    private static double Read(IView view, string channel) => channel switch
    {
        "Opacity" => view.Opacity,
        "Translation" => view.TranslationX,
        "Scale" => view.Scale,
        _ => view.Rotation,
    };

    private static Element Tree(string channel, double? value) =>
        VStack(Declare(Label("x").AutomationId("x"), channel, value).Animate(Curve.Linear(160)));

    [Theory]
    [MemberData(nameof(Cases))]
    public void EachChannel_AnimatesSetUpdateEqualAndClear(string channel, bool direct)
    {
        using var h = new AnimationHarness(direct);
        var (rest, target, second) = Values(channel);
        var ch = Channel(channel);
        h.Render(Tree(channel, rest));
        var x = h.Find<IView>("x");
        Assert.Null(h.Current(x, ch));

        // Set under .Animate: a generation from the presentation toward the target.
        h.Render(Tree(channel, target));
        var first = h.Current(x, ch)!;
        h.Run(64);
        var mid = Read(x, channel);
        Assert.True(Math.Min(rest, target) < mid && mid < Math.Max(rest, target), $"{channel}: {mid} isn't between {rest} and {target}");

        // An equal render mid-tween: zero attempted writes to the channel.
        var handlerWrites = h.WritesTo(x, channel, "handler");
        for (var i = 0; i < 5; i++) h.Render(Tree(channel, target));
        Assert.Equal(handlerWrites, h.WritesTo(x, channel, "handler"));
        Assert.Same(first, h.Current(x, ch));

        // Updated mid-tween: a new generation, starting where the view is.
        var shown = Read(x, channel);
        h.Render(Tree(channel, second));
        var retarget = h.Current(x, ch)!;
        Assert.NotSame(first, retarget);
        Assert.Equal(shown, Read(x, channel), 9);
        h.Run(32);

        // Cleared mid-tween: immediate, the default shows and nothing runs.
        h.Render(Tree(channel, null));
        h.Drain();
        Assert.Equal(channel is "Opacity" or "Scale" ? 1 : 0, Read(x, channel), 9);
        Assert.True(retarget.Settled);
        var writes = h.WritesTo(x, channel, "driver");
        h.Run(200);
        Assert.Equal(writes, h.WritesTo(x, channel, "driver"));
        if (x is DirectView view) Assert.Null(view.PresentedGeneration(ch));
    }

    private static LookProperty<ViewElement, double> Look(string channel) => channel switch
    {
        "Opacity" => LookProperties.View.Opacity,
        "Translation" => LookProperties.View.TranslationX,
        "Scale" => LookProperties.View.Scale,
        _ => LookProperties.View.Rotation,
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void EachChannel_AThemedChangeAnimatesOnlyUnderTheHostsOwnConfiguration(string channel, bool direct)
    {
        var source = ThemeSource.ForTests(AppTheme.Light);
        try
        {
            using var h = new AnimationHarness(direct);
            var (rest, target, _) = Values(channel);
            var ch = Channel(channel);
            h.Render(VStack(
                Label("own").AutomationId("own").Themed(Look(channel), rest, target).Animate(Curve.Linear(160)),
                Label("none").AutomationId("none").Themed(Look(channel), rest, target)));
            var (own, none) = (h.Find<IView>("own"), h.Find<IView>("none"));
            AnimationScope.WithAnimation(Curve.Linear(1000), () => source.Announce(AppTheme.Dark));
            h.Drain();
            Assert.Equal(160u, h.Current(own, ch)!.Curve.LengthMs);
            Assert.Null(h.Current(none, ch));
            Assert.Equal(target, Read(none, channel), 9);
            h.Run(176);
            Assert.Equal(target, Read(own, channel), 9);
        }
        finally
        {
            ThemeSource.ForTests(AppTheme.Light);
        }
    }
}
