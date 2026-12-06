using Microsoft.UI.Reactor.Maui.Animation;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests.Animation;

/// <summary>Spec 907 OW5, headless: a retained view that moves while its old node plays an exit.</summary>
[Collection(nameof(AnimationState))]
public sealed class AnimationRetainedTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)] // the new parent is reconciled first: the view moves before the old node's exit is decided
    [InlineData(true, true)]
    public void OW5_ARetainedViewMountedElsewhereMidExit_EndsTheExitAtOnce_WithoutARelease_InTheNewParentOnly(bool direct, bool newParentFirst)
    {
        Leaver.Reset();
        using var h = new AnimationHarness(direct);
        var kept = new MauiLabel { Text = "kept" };
        Element Old(int at) => VStack(at == 0 ? Component<Leaver, Func<Element>>(() => XamlHost(kept).Transition(Transition.Fade, Curve.Linear(400))).WithKey("x") : null);
        Element New(int at) => VStack(at == 1 ? XamlHost(kept) : null);
        Element Tree(int at) => newParentFirst ? VStack(New(at), Old(at)) : VStack(Old(at), New(at));
        h.Render(Tree(0));
        h.Run(500); // its enter (the fade's other side) completes
        Assert.Equal(1, kept.Opacity);
        var stacks = (IList<IView>)h.Host.RootView!;
        var (from, to) = newParentFirst ? ((IList<IView>)stacks[1], (IList<IView>)stacks[0]) : ((IList<IView>)stacks[0], (IList<IView>)stacks[1]);
        Assert.Contains(kept, from);
        var exiting = h.NodeOf(kept);

        h.Render(Tree(1));
        h.Drain();
        // The exit ended at once: its cleanups ran, its node is unmounted, and no exit ghost is left.
        Assert.True(exiting.Unmounted);
        Assert.Equal(1, Leaver.Cleanups);
        Assert.Equal(0, h.Host.Root.GhostCount);
        Assert.DoesNotContain(kept, h.Releases);
        Assert.Contains(kept, to);
        Assert.DoesNotContain(kept, from);
        Assert.Equal(1, DisconnectClaims.Of(kept)!.Count); // the new host's claim only

        h.Run(500);
        Assert.Equal(1, kept.Opacity); // never faded out under its new parent // never faded out under its new parent
        Assert.DoesNotContain(kept, h.Releases);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OW5_ARetainedViewTheExitDetachedIntoItsLedger_MountedElsewhereLater_IsNeverReleasedByTheLedger(bool direct)
    {
        Leaver.Reset();
        using var h = new AnimationHarness(direct);
        var kept = new MauiLabel { Text = "kept" };
        // The fading sibling is the exit's root; the retained view, without a transition, is detached into the ledger.
        Element Tree(bool old, bool moved) => VStack(
            VStack(old ? Component<Leaver, Func<Element>>(() => Group(Label("fading").Transition(Transition.Fade, Curve.Linear(400)), XamlHost(kept))).WithKey("x") : null),
            VStack(moved ? XamlHost(kept) : null));
        h.Render(Tree(true, false));
        h.Run(500);
        h.Render(Tree(false, false));
        h.Run(100); // the exit plays
        Assert.Equal(0, Leaver.Cleanups);
        Assert.DoesNotContain(kept, h.Releases);

        h.Render(Tree(false, true));
        h.Drain();
        h.Run(500);
        Assert.Equal(1, Leaver.Cleanups);
        Assert.DoesNotContain(kept, h.Releases);
        Assert.Contains(kept, (IList<IView>)((IList<IView>)h.Host.RootView!)[1]);
        Assert.Equal(1, DisconnectClaims.Of(kept)!.Count);
    }
}
