using Microsoft.Maui.Controls.Shapes;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// PR #28 verification V1: the mounts a pass retired and the releases it accumulated are kept until the pass's real end,
/// not flushed by a replacement in place (a restyle that changes a host's backend) in the middle of its reconciliation.
/// </summary>
[Collection(nameof(GlobalLookState))]
public sealed class PassBoundaryTests : IDisposable
{
    private static readonly Brush Gradient = new LinearGradientBrush([new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1)]);
    private readonly ThemeSource _source = ThemeSource.ForTests(AppTheme.Light);

    public void Dispose() => ThemeSource.ForTests(AppTheme.Light);

    public static TheoryData<string[], string[]> Orders => new()
    {
        // The verification's repro: the restyled scope moves behind the new host.
        { ["old", "styles", "other"], ["new", "other", "styles"] },
        { ["old", "styles", "other"], ["styles", "new", "other"] },
        { ["styles", "old", "other"], ["new", "styles", "other"] },
        { ["old", "other", "styles"], ["other", "styles", "new"] },
    };

    [Theory]
    [MemberData(nameof(Orders))]
    public void V1_AReplacementInPlaceMidPass_KeepsTheRetiredMountAndTheCachedViewsHandler(string[] before, string[] after)
    {
        var label = new MauiLabel();
        var handler = new CountingViewHandler();
        label.Handler = handler;
        var host = new TestHost(DirectHandlers.CreateRegistry().Register(new CachedViewHandler()));
        var gradient = ElementStyles.Empty.Add(HStack().Background(Gradient));
        Element Child(string key, bool restyled) => key switch
        {
            // The removed old node's native is the cached view itself, so its release is the one in question.
            "old" or "new" => new CachedViewElement(label).WithKey(key),
            "styles" => WithStyles(restyled ? gradient : ElementStyles.Empty, HStack(Label("styled"))).WithKey(key),
            _ => Label(key).WithKey(key),
        };
        Element Tree(string[] keys, bool restyled) => VStack([.. keys.Select(k => Child(k, restyled))]);

        host.Render(Tree(before, restyled: false));
        var replacements = host.Root.Replacements;
        host.Render(Tree(after, restyled: true));

        // The premise: the restyle replaced a surviving host in place during this pass.
        Assert.Equal(replacements + 1, host.Root.Replacements);
        // The cached view moved to the new host and kept its handler: never released, in its new parent only.
        Assert.Equal(0, handler.Disconnects);
        Assert.Same(handler, label.Handler);
        Assert.Same(host.Root.RootNodeForTests!.Children[Array.IndexOf(after, "new")], MountRecords.Owner(label));

        // The positive control: removed for good, it is released once.
        host.Render(Tree([.. after.Where(k => k != "new")], restyled: true));
        Assert.Equal(1, handler.Disconnects);
    }
}
