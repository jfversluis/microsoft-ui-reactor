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

    [Fact]
    public void OM1_AnExitTransition_RunsOnUnmountOnce_AtTheExitsEnd()
    {
        using var h = new AnimationHarness();
        var unmounts = 0;
        Element Tree(bool shown) => VStack(shown ? Label("x").Transition(Transition.Fade, Curve.Linear(400)).OnUnmount(_ => unmounts++) : null);
        h.Render(Tree(true));
        h.Run(500);
        h.Render(Tree(false));
        h.Drain();
        h.Run(200);
        Assert.Equal(0, unmounts); // still on screen, exiting
        Assert.Equal(1, h.Host.Root.GhostCount);
        h.Run(500);
        Assert.Equal(0, h.Host.Root.GhostCount); // the positive control: the exit ended
        Assert.Equal(1, unmounts);
    }

    public sealed record ShownProps(string Text);

    [Fact]
    public void XH5_XH6_DuringAnExit_TheContextReadsNoProps_AndATicketTakenBeforeIsStale()
    {
        using var h = new AnimationHarness();
        Microsoft.UI.Reactor.Maui.XamlHostContext<ShownProps>? ctx = null;
        Element Tree(bool shown) => VStack(shown
            ? XamlHost(new ShownProps("a"), c => { ctx = c; return new MauiLabel(); }).Transition(Transition.Fade, Curve.Linear(400))
            : null);
        h.Render(Tree(true));
        h.Run(500);
        var ticket = ctx!.Capture();
        Assert.True(ticket.TryGetProps(out var before)); // the positive control
        Assert.Equal("a", before.Text);
        Assert.Equal("a", ctx.Props!.Text);

        h.Render(Tree(false));
        h.Drain();
        Assert.Equal(1, h.Host.Root.GhostCount); // exiting, still on screen
        Assert.Null(ctx.Props);
        Assert.False(ctx.IsMounted);
        Assert.False(ticket.TryGetProps(out _));
        Assert.False(ctx.Capture().TryGetProps(out _));
    }
}
