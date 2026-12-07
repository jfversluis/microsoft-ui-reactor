using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// Spec 906 §7.4.8, headless: DL, a lift that never becomes a drag (4e-1's erratum, Apple). DL1 the source's ended touch,
/// DL2 positive evidence first, DL3 the menu path's three conditions, DL4 disagreement, the DL0 switch.
/// </summary>
public sealed class DragLiftTests : IDisposable
{
    private readonly RecordingInteractionPort _port = new() { WatchesTouches = true, NativeEnds = true };

    public DragLiftTests()
    {
        InteractionPort.Override = _port;
        DragSessions.ResetForTests();
        DragLiftRules.MenuPathReliable = true;
        DragLiftRules.UndecidedMenuLifts = 0;
    }

    public void Dispose()
    {
        InteractionPort.Override = null;
        DragSessions.ResetForTests();
        DragLiftRules.MenuPathReliable = true;
    }

    private sealed record Card(string Name);

    private (TestHost Host, MauiLabel Source, MauiLabel Target, List<string> Ends) Board()
    {
        var ends = new List<string>();
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(VStack(
            Label("source").OnDragStart(() => new Card("c"), null, e => ends.Add(e.WasCancelled ? "cancelled" : $"{e.CompletedOperation}")),
            Label("target").OnDrop<LabelElement, Card>(_ => { })));
        var list = (IList<IView>)host.RootView!;
        return (host, (MauiLabel)list[0], (MauiLabel)list[1], ends);
    }

    private object Lift(MauiLabel source, object nativeKey)
    {
        _port.StartKey = nativeKey;
        var start = InteractionTests.Start(source);
        Assert.False(start.Cancel);
        return start;
    }

    private void Touch(MauiLabel source, TouchPhase phase) => _port.TouchWatches[source](phase);

    private static Interaction.State State(MauiLabel view) => Interaction.StateOf(view)!;

    [Fact]
    public void DL1_ATouchThatEnds_EndsItsLiftOnce_Posted_AndTheSourceLiftsAgain_ACancelledTouchEndsNothing()
    {
        var (host, source, _, ends) = Board();
        Assert.True(_port.TouchWatches.ContainsKey(source));

        // Cancelled (a drag began, or a menu took the touch): nothing ends.
        Touch(source, TouchPhase.Began);
        Lift(source, new object());
        Touch(source, TouchPhase.Cancelled);
        host.Scheduler.Drain();
        Assert.Single(DragSessions.Active);
        Assert.Empty(ends);
        Assert.NotNull(DragSessions.LeaseOf(source));
        InteractionTests.Complete(source); // its own end
        host.Scheduler.Drain();
        Assert.Empty(DragSessions.Active);
        ends.Clear();

        // Ended: the lift never began. Latched now, the terminal posted (nothing inside the touch's dispatch).
        Touch(source, TouchPhase.Began);
        Lift(source, new object());
        Touch(source, TouchPhase.Ended);
        Assert.Single(DragSessions.Active);
        Assert.Empty(ends);
        host.Scheduler.Drain();
        Assert.Empty(DragSessions.Active);
        Assert.Equal(["cancelled"], ends);
        Assert.Null(DragSessions.LeaseOf(source));

        // S1's slot is free: the source lifts again (positive control for the leak), and MAUI's late completion of the
        // ended lift is idempotent.
        Touch(source, TouchPhase.Began);
        Lift(source, new object());
        Assert.Single(DragSessions.Active);
        Assert.Equal(0, _port.Refused);
        InteractionTests.Complete(source);
        host.Scheduler.Drain();
        Assert.Equal(["cancelled", "cancelled"], ends);
        InteractionTests.Complete(source);
        host.Scheduler.Drain();
        Assert.Equal(2, ends.Count);
    }

    [Fact]
    public void DL1_EndsOnlyTheSessionOfItsOwnTouch()
    {
        var (host, source, _, ends) = Board();
        Touch(source, TouchPhase.Began);
        Lift(source, new object());
        Touch(source, TouchPhase.Cancelled); // a real drag: its touch cancelled, the session live
        Touch(source, TouchPhase.Began);     // another touch on the source, which starts nothing (S1 refuses a lift)
        Touch(source, TouchPhase.Ended);
        host.Scheduler.Drain();
        Assert.Single(DragSessions.Active);
        Assert.Empty(ends);
    }

    [Theory]
    [InlineData("observer")]
    [InlineData("target")]
    public void DL2_ASessionAskedAbout_IsNeverEndedByItsTouch_NorByTheMenu_EvenAtZero(string by)
    {
        var (host, source, target, ends) = Board();
        var key = new object();
        Touch(source, TouchPhase.Began);
        DragSessions.MenuPresentationBegan(source);
        var start = (DragStartingEventArgs)Lift(source, key);
        if (by == "observer") DragSessions.NoteAsked(key, "observer");
        else InteractionTests.One<DropGestureRecognizer>(target).SendDragOver(new DragEventArgs(start.Data));
        Assert.True(DragSessions.Active[0].SeenBegun);
        _port.LocationIsZero[key] = true;
        Touch(source, TouchPhase.Ended);
        DragSessions.OnMenuEnded(source, State(source).Lift!.MenuPresentation);
        host.Scheduler.Drain();
        Assert.Single(DragSessions.Active);
        Assert.Empty(ends);
        Assert.Equal(1, DragLiftRules.UndecidedMenuLifts); // asked but (0, 0): a disagreement, counted
    }

    [Fact]
    public void DL2_AnAskAboutAnEndedSessionsNativeMarksNothing_AndAnAskAboutAnotherNativeMarksNothing()
    {
        var (host, source, _, _) = Board();
        var first = new object();
        Touch(source, TouchPhase.Began);
        Lift(source, first);
        Touch(source, TouchPhase.Ended);
        host.Scheduler.Drain();
        Assert.Empty(DragSessions.Active);
        var second = new object();
        Touch(source, TouchPhase.Began);
        Lift(source, second);
        DragSessions.NoteAsked(first, "observer");
        DragSessions.NoteAsked(new object(), "observer");
        Assert.False(DragSessions.Active[0].SeenBegun);
        DragSessions.NoteAsked(second, "observer");
        Assert.True(DragSessions.Active[0].SeenBegun);
    }

    [Fact]
    public void DL3_AtTheMenusEnd_UnaskedAndZero_Releases_UnaskedAndAPoint_IsKeptAndCounted_OnlyThisPresentationsSessions()
    {
        var (host, source, _, ends) = Board();

        // Unasked and (0, 0): the lift the menu took never began. Released, posted.
        var key = new object();
        Touch(source, TouchPhase.Began);
        DragSessions.MenuPresentationBegan(source);
        var presentation = State(source).Lift!.MenuPresentation;
        Lift(source, key);
        Touch(source, TouchPhase.Cancelled); // the menu took the touch
        _port.LocationIsZero[key] = true;
        DragSessions.OnMenuEnded(source, presentation);
        Assert.Single(DragSessions.Active);
        host.Scheduler.Drain();
        Assert.Empty(DragSessions.Active);
        Assert.Equal(["cancelled"], ends);
        Assert.Equal(0, DragLiftRules.UndecidedMenuLifts);

        // Unasked but a real point: kept, one diagnostic, counted.
        var diagnostics = new List<string>();
        DragSessions.Diagnostic = diagnostics.Add;
        key = new object();
        Touch(source, TouchPhase.Began);
        DragSessions.MenuPresentationBegan(source);
        presentation = State(source).Lift!.MenuPresentation;
        Lift(source, key);
        Touch(source, TouchPhase.Cancelled);
        _port.LocationIsZero[key] = false;
        DragSessions.OnMenuEnded(source, presentation);
        host.Scheduler.Drain();
        Assert.Single(DragSessions.Active);
        Assert.Equal(1, DragLiftRules.UndecidedMenuLifts);
        Assert.Single(diagnostics);

        // An earlier presentation's end touches nothing of this one's.
        InteractionTests.Complete(source);
        host.Scheduler.Drain();
        key = new object();
        Touch(source, TouchPhase.Began);
        DragSessions.MenuPresentationBegan(source);
        var current = State(source).Lift!.MenuPresentation;
        Lift(source, key);
        _port.LocationIsZero[key] = true;
        DragSessions.OnMenuEnded(source, current - 1);
        host.Scheduler.Drain();
        Assert.Single(DragSessions.Active);
        DragSessions.OnMenuEnded(source, current);
        host.Scheduler.Drain();
        Assert.Empty(DragSessions.Active);
    }

    [Fact]
    public void DL3_AskedWithARealPoint_IsKeptAndNotCounted_AnUnreadLocation_IsKeptAndCountedOnce()
    {
        var (host, source, _, ends) = Board();
        // Asked and a real point: both say it began; kept, no disagreement.
        var asked = new object();
        Touch(source, TouchPhase.Began);
        DragSessions.MenuPresentationBegan(source);
        Lift(source, asked);
        DragSessions.NoteAsked(asked, "observer");
        _port.LocationIsZero[asked] = false;
        Touch(source, TouchPhase.Cancelled);
        DragSessions.OnMenuEnded(source, State(source).Lift!.MenuPresentation);
        host.Scheduler.Drain();
        Assert.Single(DragSessions.Active);
        Assert.Equal(0, DragLiftRules.UndecidedMenuLifts);
        InteractionTests.Complete(source);
        host.Scheduler.Drain();
        Assert.Empty(DragSessions.Active);
        ends.Clear();

        // Unasked and the location unread: no evidence either way; kept, counted once (not again at a later end).
        var unread = new object();
        Touch(source, TouchPhase.Began);
        DragSessions.MenuPresentationBegan(source);
        Lift(source, unread);
        Touch(source, TouchPhase.Cancelled);
        var presentation = State(source).Lift!.MenuPresentation;
        DragSessions.OnMenuEnded(source, presentation);
        host.Scheduler.Drain();
        Assert.Single(DragSessions.Active);
        Assert.Empty(ends);
        Assert.Equal(1, DragLiftRules.UndecidedMenuLifts);
        DragSessions.OnMenuEnded(source, presentation);
        Assert.Equal(1, DragLiftRules.UndecidedMenuLifts);
    }

    [Fact]
    public void DL3_ASessionThatStartedOutsideAPresentation_IsNotTheMenusToEnd()
    {
        var (host, source, _, _) = Board();
        var key = new object();
        Touch(source, TouchPhase.Began);
        Lift(source, key);
        Touch(source, TouchPhase.Cancelled);
        DragSessions.MenuPresentationBegan(source);
        _port.LocationIsZero[key] = true;
        DragSessions.OnMenuEnded(source, State(source).Lift!.MenuPresentation);
        host.Scheduler.Drain();
        Assert.Single(DragSessions.Active);
    }

    [Fact]
    public void DL0_WithTheAsksUnreliable_TheMenuPathReleasesNothing()
    {
        var (host, source, _, ends) = Board();
        DragLiftRules.MenuPathReliable = false;
        var key = new object();
        Touch(source, TouchPhase.Began);
        DragSessions.MenuPresentationBegan(source);
        Lift(source, key);
        Touch(source, TouchPhase.Cancelled);
        _port.LocationIsZero[key] = true;
        DragSessions.OnMenuEnded(source, State(source).Lift!.MenuPresentation);
        host.Scheduler.Drain();
        Assert.Single(DragSessions.Active);
        Assert.Empty(ends);
        Assert.Equal(0, DragLiftRules.UndecidedMenuLifts);
    }

    [Fact]
    public void DL1_TheTouchWatchIsTheDragSources_RetiredWithIt_AndNotInstalledWithoutOne()
    {
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(VStack(Label("plain").OnPointerPressed((_, _) => { })));
        Assert.Empty(_port.TouchWatches);
        host.Render(VStack(Label("plain").OnPointerPressed((_, _) => { }).OnDragStart(() => new Card("c"))));
        var view = (MauiLabel)((IList<IView>)host.RootView!)[0];
        Assert.True(_port.TouchWatches.ContainsKey(view));
        host.Render(VStack(Label("plain").OnPointerPressed((_, _) => { })));
        Assert.Empty(_port.TouchWatches);
    }
}
