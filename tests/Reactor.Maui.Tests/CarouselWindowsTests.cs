using Microsoft.UI.Reactor.Maui.Handlers;
using MauiCarouselView = Microsoft.Maui.Controls.CarouselView;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// Spec 908 WCP2: MAUI's own writes told apart by structure, on a real MAUI <c>CarouselView</c> (its notification, events,
/// mapping order and its queue of same-property sets) with a handler that plays MAUI's Windows mapping: <c>Position</c>'s
/// sets <c>CurrentItem</c> (<c>UpdatePosition</c>), <c>CurrentItem</c>'s scrolls (<c>UpdateCurrentItem</c>).
/// </summary>
public class MauiWriteOwnersTests
{
    private static readonly string[] Pages = ["p0", "p1", "p2", "p3", "p4"];

    private sealed class Sim
    {
        public readonly MauiCarouselView View = new() { ItemsSource = Pages };
        public readonly MauiWriteOwners Owners = new() { Active = true, Trace = [] };
        public readonly List<int> Scrolls = [];
        public int Mappings;

        public Sim(int position = 0)
        {
            View.Position = position;
            View.CurrentItem = Pages[position];
            View.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == MauiCarouselView.PositionProperty.PropertyName) Owners.Changed(MauiWriteOwners.Position, View.Position);
                else if (e.PropertyName == MauiCarouselView.CurrentItemProperty.PropertyName) Owners.Changed(MauiWriteOwners.CurrentItem, View.CurrentItem);
            };
            View.Handler = new StubViewHandler { OnUpdateValue = Map };
        }

        private void Map(string property)
        {
            if (property == MauiCarouselView.PositionProperty.PropertyName)
            {
                Mappings++;
                var skip = Owners.Begin(MauiWriteOwners.Position, View.Position);
                try
                {
                    if (!skip && View.Position is >= 0 and < 5) View.CurrentItem = Pages[View.Position];
                }
                finally
                {
                    Owners.End();
                }
            }
            else if (property == MauiCarouselView.CurrentItemProperty.PropertyName)
            {
                Mappings++;
                var skip = Owners.Begin(MauiWriteOwners.CurrentItem, View.CurrentItem);
                try
                {
                    if (!skip) Scrolls.Add(Array.IndexOf(Pages, View.CurrentItem));
                }
                finally
                {
                    Owners.End();
                }
            }
        }

        /// <summary>MAUI's handler code inside one of its bracketed entry points.</summary>
        public void InBracket(Action maui)
        {
            Owners.OpenBracket();
            try
            {
                maui();
            }
            finally
            {
                Owners.CloseBracket();
            }
        }

        public string Owner(string property, object? value) =>
            string.Join(",", Owners.Trace!.Where(t => t.Property == property && Equals(t.Value, value)).Select(t => t.Owner));
    }

    [Fact]
    public void TheHandlerMapsEveryChange_PositiveControl()
    {
        var sim = new Sim();
        sim.View.Position = 2; // an app write: its CurrentItem mapping scrolls
        Assert.True(sim.Mappings >= 2);
        Assert.Equal([2], sim.Scrolls);
        Assert.Equal("App", sim.Owner(MauiWriteOwners.Position, 2));
    }

    [Fact]
    public void MauisAnswerInABracket_IsMauis_AndItsScrollIsSkipped()
    {
        var sim = new Sim();
        sim.InBracket(() => sim.View.Position = 3); // CarouselScrolled's answer to a foreign scroll
        Assert.Equal("Maui", sim.Owner(MauiWriteOwners.Position, 3));
        Assert.Equal("Maui", sim.Owner(MauiWriteOwners.CurrentItem, "p3")); // UpdatePosition's write inherits
        Assert.Empty(sim.Scrolls);
        Assert.Equal(1, sim.Owners.MauiSkipped);
    }

    [Fact]
    public void TheCollectionAnswer_CurrentItemThenPosition_IsMauis()
    {
        var sim = new Sim(2);
        sim.InBracket(() =>
        {
            sim.View.CurrentItem = "p3"; // OnCollectionItemsSourceChanged: CurrentItem, then Position
            sim.View.Position = 3;
        });
        Assert.Equal("Maui", sim.Owner(MauiWriteOwners.CurrentItem, "p3"));
        Assert.Equal("Maui", sim.Owner(MauiWriteOwners.Position, 3));
        Assert.Empty(sim.Scrolls);
    }

    [Fact]
    public void AnAppWriteNestedInMausAnswer_IsTheApps_AndScrolls()
    {
        // (d) a PositionChanged handler nested in MAUI's answer writes 4.
        var sim = new Sim();
        var once = false;
        sim.View.PositionChanged += (_, _) =>
        {
            if (once) return;
            once = true;
            sim.View.Position = 4;
        };
        sim.InBracket(() => sim.View.Position = 3);
        Assert.Equal("Maui", sim.Owner(MauiWriteOwners.Position, 3));
        Assert.Equal("App", sim.Owner(MauiWriteOwners.Position, 4));
        Assert.Equal([4], sim.Scrolls);
        Assert.Equal(4, sim.View.Position);
    }

    [Fact]
    public void AnAppWriteQueuedBehindMausMapping_IsTheApps()
    {
        // (e) a CurrentItemChanged handler nested in MAUI's mapping writes p4: queued behind MAUI's own CurrentItem set.
        var sim = new Sim();
        var once = false;
        sim.View.CurrentItemChanged += (_, _) =>
        {
            if (once) return;
            once = true;
            sim.View.CurrentItem = "p4";
        };
        sim.InBracket(() => sim.View.Position = 3);
        Assert.Equal("App", sim.Owner(MauiWriteOwners.CurrentItem, "p4"));
        Assert.Contains(4, sim.Scrolls);
        Assert.DoesNotContain(3, sim.Scrolls);
    }

    [Fact]
    public void AnAppWriteOutsideABracket_IsTheApps_WhateverItsValue()
    {
        // (c)'s shape: an app Scrolled handler runs before the opener; it writes the derived centre.
        var sim = new Sim();
        sim.View.Position = 1;
        Assert.Equal("App", sim.Owner(MauiWriteOwners.Position, 1));
        Assert.Equal([1], sim.Scrolls);
    }

    [Fact]
    public void ASecondTopLevelChangeOfAPropertyInABracket_IsTheApps()
    {
        var sim = new Sim();
        sim.InBracket(() =>
        {
            sim.View.Position = 3; // MAUI's
            sim.View.Position = 1; // a second top-level change: an app's write queued behind MAUI's (W65.3)
        });
        Assert.Equal("Maui", sim.Owner(MauiWriteOwners.Position, 3));
        Assert.Equal("App", sim.Owner(MauiWriteOwners.Position, 1));
        Assert.Equal([1], sim.Scrolls);
    }

    [Fact]
    public void ReactorsSetter_OwnsItsOneChange_AndItsScrollIsSkipped()
    {
        var sim = new Sim();
        sim.Owners.OwnSet(MauiWriteOwners.Position, 2, () => sim.View.Position = 2);
        Assert.Equal("Reactor", sim.Owner(MauiWriteOwners.Position, 2));
        Assert.Equal("Reactor", sim.Owner(MauiWriteOwners.CurrentItem, "p2"));
        Assert.Empty(sim.Scrolls);
        Assert.Equal(1, sim.Owners.ReactorSkipped);
    }

    [Fact]
    public void B4_AWriteQueuedDuringReactorsSetter_AndDrainedBeforeItReturns_IsTheApps()
    {
        // gpt's sequence: Reactor sets Position = 2; the app's PositionChanged sets 4, which MAUI queues and drains before
        // Reactor's setter returns. Single-change ownership: the drained write is the app's, and it scrolls.
        var sim = new Sim();
        var drainedBeforeReturn = false;
        var once = false;
        sim.View.PositionChanged += (_, _) =>
        {
            if (once) return;
            once = true;
            sim.View.Position = 4;
        };
        sim.Owners.OwnSet(MauiWriteOwners.Position, 2, () =>
        {
            sim.View.Position = 2;
            drainedBeforeReturn = sim.View.Position == 4;
        });
        Assert.True(drainedBeforeReturn); // the premise: MAUI applied the queued set inside Reactor's setter call
        Assert.Equal("Reactor", sim.Owner(MauiWriteOwners.Position, 2));
        Assert.Equal("App", sim.Owner(MauiWriteOwners.Position, 4));
        Assert.Equal([4], sim.Scrolls);
    }

    [Fact]
    public void B4_AnAppWriteEqualToReactorsTarget_IsAnEqualSet()
    {
        var sim = new Sim();
        var once = false;
        sim.View.PositionChanged += (_, _) =>
        {
            if (once) return;
            once = true;
            sim.View.Position = 2; // queued, then drained: equal, MAUI drops it
        };
        sim.Owners.OwnSet(MauiWriteOwners.Position, 2, () => sim.View.Position = 2);
        Assert.Single(sim.Owners.Trace!, t => t.Property == MauiWriteOwners.Position);
        Assert.Empty(sim.Scrolls);
    }

    [Fact]
    public void B4_AnEqualReactorSet_ClosesItsToken_AndALaterChangeIsTheApps()
    {
        var sim = new Sim(2);
        sim.Owners.OwnSet(MauiWriteOwners.Position, 2, () => sim.View.Position = 2); // no change
        sim.View.Position = 2 + 1;
        Assert.Equal("App", sim.Owner(MauiWriteOwners.Position, 3));
        Assert.Equal([3], sim.Scrolls);
    }

    [Fact]
    public void ACurrentItemChangedSinceItsChange_IsMapped()
    {
        var sim = new Sim();
        sim.InBracket(() => sim.View.Position = 3);
        Assert.Equal(0, sim.Owners.MauiMappedChanged);
        Assert.Equal(1, sim.Owners.MauiSkipped);
    }

    [Fact]
    public void Inactive_TracksNothing_AndSkipsNothing()
    {
        var sim = new Sim();
        sim.Owners.Active = false;
        sim.InBracket(() => sim.View.Position = 3);
        Assert.Empty(sim.Owners.Trace!);
        Assert.Equal([3], sim.Scrolls);
    }
}

/// <summary>Spec 908 WCP1, WCP3, WCP6: the Windows port's platform-neutral logic.</summary>
public class CarouselWindowsLogicTests
{
    [Fact]
    public void Nearest_IsTheContainerNearestTheCentre_NotTheFirst()
    {
        Assert.Equal(1, CarouselPaging.Nearest([-180, 20, 220]));
        Assert.Equal(0, CarouselPaging.Nearest([0.2, -0.2])); // a tie within rounding: the first, deterministically
        Assert.Equal(-1, CarouselPaging.Nearest([]));
    }

    [Theory]
    [InlineData(4, 0, 5, true, 1)]
    [InlineData(0, 4, 5, true, -1)]
    [InlineData(1, 3, 5, true, 2)]
    [InlineData(4, 0, 5, false, -4)]
    public void Steps_TakeTheShorterWayRound_WhenLooping(int from, int to, int count, bool loop, int expected) =>
        Assert.Equal(expected, CarouselPaging.Steps(from, to, count, loop));

    [Fact]
    public void Target_IsMeasuredFromTheShownItem_NotClampedToTheEstimatedExtent()
    {
        // At offset 610 showing item 2 ten DIPs right of the centre: item 4 is two pitches on, plus the ten.
        Assert.Equal(610 + 2 * 300 + 10, CarouselPaging.Target(610, 2, 10, 4, 5, false, 300));
        Assert.Equal(0, CarouselPaging.Target(100, 1, 0, 0, 5, false, 300)); // never below the start
        Assert.Equal(600, CarouselPaging.Target(388, 1, -88, 2, 3, false, 300)); // CI's "shrink below": past an estimated 388
        Assert.Equal(1300, CarouselPaging.Target(1000, 4, 0, 0, 5, true, 300)); // Loop: 4 → 0 is one pitch forward
        // Loop from a list rebuilt at virtual 0 (item 0): item 4 is one back, off the start: four forward instead.
        Assert.Equal(1200, CarouselPaging.Target(0, 0, 0, 4, 5, true, 300));
    }

    [Fact]
    public void Shown_IsTheItemCentredAtTheOffset_ByMausGeometry()
    {
        Assert.Equal((3, 3, 0.0), CarouselPaging.Shown(900, 5, false, 300));
        Assert.Equal((3, 3, -88.0), CarouselPaging.Shown(988, 5, false, 300)); // 88 past item 3's centre
        Assert.Equal((4, 4, -100.0), CarouselPaging.Shown(1300, 5, false, 300)); // past the end: the last item, 100 short of centre
        var (v, index, distance) = CarouselPaging.Shown(98_288_996, 5, true, 300);
        Assert.Equal((327_630, 0), (v, index)); // MAUI's loop middle: virtual 327,630 shows item 0 (CI's trace)
        Assert.Equal(4, distance, 3);
    }

    [Fact]
    public void PlacementTarget_IsTheDeclaredItem_LoopingTheNearestCopy()
    {
        Assert.Equal(900, CarouselPaging.PlacementTarget(0, 3, 5, false, 300));
        // Looping at virtual 327,630 (item 0): item 1 is the next copy, item 4 the previous.
        Assert.Equal(327_631 * 300.0, CarouselPaging.PlacementTarget(327_630 * 300.0, 1, 5, true, 300));
        Assert.Equal(327_629 * 300.0, CarouselPaging.PlacementTarget(327_630 * 300.0, 4, 5, true, 300));
    }

    [Fact]
    public void Pitch_IsTheViewportLessBothPeeks() => Assert.Equal(220, CarouselPaging.Pitch(300, 40, 40));

    [Fact]
    public void AlignTolerance_IsOneDip_ExceptWhereSinglePrecisionOffsetsAreCoarser()
    {
        Assert.Equal(1, CarouselPaging.AlignTolerance(1200));
        Assert.Equal(1, CarouselPaging.AlignTolerance(16_000_000));
        // MAUI's looping list starts near 9.8e7 DIPs: single-precision offsets there are 8 DIPs apart.
        Assert.Equal(8.5, CarouselPaging.AlignTolerance(98_304_736));
        Assert.True(CarouselPaging.AlignTolerance(98_304_736) > 4.05); // the misalignment measured on CI (run 48784764981)
    }

    [Fact]
    public void Motion_AHeldManipulationIsUserDragging_InertiaIsNot_AJumpIsNotMoving()
    {
        var m = new ScrollViewerMotion();
        m.ViewChanged(false);
        Assert.False(m.Moving); // a lone non-intermediate change: a jump
        m.ManipulationStarted();
        Assert.True(m.UserDragging); // held, no ViewChanging yet
        m.ViewChanging(isInertial: true);
        Assert.False(m.UserDragging);
        Assert.True(m.Moving);
        m.ManipulationCompleted();
        m.ViewChanged(true);
        Assert.True(m.Moving); // an animation under way
        m.ViewChanged(false);
        Assert.False(m.Moving);
        m.ManipulationStarted();
        Assert.True(m.UserDragging); // a new manipulation resets the inertial flag
    }

    [Fact]
    public void OwnScroll_PendingUntilLandedAndFinal_OrAManipulation_OrTheBound()
    {
        var now = 0L;
        var pending = new OwnScrollPending(() => now, TimeSpan.FromMilliseconds(1000));
        Assert.False(pending.Pending(0)); // nothing started
        pending.Start(600);
        Assert.True(pending.Pending(0)); // positive control: pending on the frame after the call
        Assert.True(pending.Pending(600)); // there, but no final ViewChanged yet
        pending.ViewChanged(isIntermediate: true);
        Assert.True(pending.Pending(600));
        pending.ViewChanged(isIntermediate: false);
        Assert.False(pending.Pending(599.7));

        pending.Start(900);
        pending.ManipulationStarted();
        Assert.False(pending.Pending(0));

        pending.Start(900);
        now += global::System.Diagnostics.Stopwatch.Frequency * 2;
        Assert.False(pending.Pending(0));
    }

    [Fact]
    public void Placement_JumpsByTheIndex_ThenRevealsOnlyOnceBound()
    {
        var p = new CarouselPlacement();
        Assert.Equal(PlacementStep.Jump, p.Step(centredIndex: 0, distance: 0, bound: false, declared: 3, count: 5, loop: false, pitch: 300));
        Assert.Equal(900, p.Jump);
        Assert.Equal(PlacementStep.Wait, p.Step(0, 0, false, 3, 5, false, 300, jumpPending: true)); // its layout pass isn't there yet
        // The right container, centred, its content still the recycled one: wait, don't jump.
        Assert.Equal(PlacementStep.Wait, p.Step(3, 0.4, bound: false, declared: 3, count: 5, loop: false, pitch: 300));
        Assert.Equal("never bound", p.ExpiryCase(layoutSeen: true));
        Assert.Equal(PlacementStep.Reveal, p.Step(3, 0.4, bound: true, declared: 3, count: 5, loop: false, pitch: 300));
    }

    [Fact]
    public void Placement_Loop_TakesTheShorterWay_AndStopsAfterThreeJumps()
    {
        var p = new CarouselPlacement();
        Assert.Equal(PlacementStep.Jump, p.Step(4, 0, false, 0, 5, true, 300));
        Assert.Equal(300, p.Jump);
        Assert.Equal(PlacementStep.Jump, p.Step(1, 0, false, 0, 5, true, 300));
        Assert.Equal(PlacementStep.Jump, p.Step(1, 0, false, 0, 5, true, 300));
        Assert.Equal(PlacementStep.Wait, p.Step(1, 0, false, 0, 5, true, 300));
        Assert.Equal("jumps exhausted", p.ExpiryCase(true));
        Assert.Equal("layout stopped", p.ExpiryCase(false));
    }

    [Fact]
    public void Placement_AtLoopOffsets_UsesThePlatformsResolution()
    {
        var p = new CarouselPlacement();
        Assert.Equal(PlacementStep.Reveal, p.Step(0, 4.05, true, 0, 5, true, 300, CarouselPaging.AlignTolerance(98_288_996)));
        Assert.Equal(PlacementStep.Jump, new CarouselPlacement().Step(0, 4.05, true, 0, 5, true, 300, tolerance: 1));
    }

    [Fact]
    public void Placement_NothingLaidOut_Waits() =>
        Assert.Equal(PlacementStep.Wait, new CarouselPlacement().Step(-1, 0, false, 2, 5, false, 300));
}

/// <summary>Spec 908 WCP7b, WCP7e, WCP13: the shared controller's changes for the Windows port.</summary>
public class CarouselControllerWindowsTests
{
    private static readonly string[] Five = ["a", "b", "c", "d", "e"];

    private static CarouselPositionTests.Harness Windows(int position = 2, bool accept = false)
    {
        var h = CarouselPositionTests.Mount(position: position, accept: accept);
        h.Port.JumpsInTheSameTurn = false;
        return h;
    }

    // ── WCP7b ──

    [Fact]
    public void WCP7b_WithoutSameTurnJumps_ATransactionIssuesNoScrollInItsTurn()
    {
        var h = Windows();
        h.SetItems(["x", .. Five]); // "c" moves from 2 to 3
        h.Host.Scheduler.Drain();
        Assert.Equal(1, h.View.Controller.Publications);
        Assert.Empty(h.Port.Scrolls);
        Assert.Single(h.Port.Barriers);
    }

    [Fact]
    public void WCP7b_WithSameTurnJumps_TheJumpIsIssued_PositiveControl()
    {
        var h = CarouselPositionTests.Mount(position: 2);
        h.SetItems(["x", .. Five]);
        h.Host.Scheduler.Drain();
        Assert.Equal([(2, false)], h.Port.Scrolls); // the declared index, in the publication's turn
    }

    // ── WCP7e ──

    private static CarouselPositionTests.Harness Published()
    {
        var h = Windows();
        h.View.Handler = new StubViewHandler();
        h.View.Controller.Port = h.Port;
        h.Settle();
        h.SetItems(["x", .. Five]); // the declaration stays index 2 ("b"); the list keeps showing "c", now index 3
        h.Host.Scheduler.Drain();
        h.Port.Shown = 3;
        h.View.Controller.OnTrigger(); // MAUI's own notification of the change: Watching, no input
        Assert.Equal(CarouselMotion.Watching, h.View.Controller.Motion);
        return h;
    }

    [Fact]
    public void WCP7e_AnInputFreeCompletionFromWatching_JumpsAtOnce_Unreported()
    {
        var h = Published();
        h.Port.CompleteBarrier(); // before any poll frame
        Assert.Equal([(2, false)], h.Port.Scrolls); // one jump to the declaration, in the completion's turn
        h.Settle();
        Assert.Empty(h.Log);
        Assert.Equal(2, h.Port.Shown);
    }

    [Fact]
    public void WCP7e_ARefCommandInTheWindow_IsReportedOnce_NotProjectedOver()
    {
        var h = Published();
        h.View.ScrollTo(1, position: ScrollToPosition.Center, animate: true);
        h.Port.AppScroll(1);
        h.Port.CompleteBarrier();
        Assert.Empty(h.Port.Scrolls);
        h.Settle();
        Assert.Equal(["1"], h.Log);
    }

    [Fact]
    public void WCP7e_AFingerInTheSampleAtCompletion_IsNotProjectedOver()
    {
        var h = Published();
        h.Port.User = true;
        h.Port.Moving = true;
        h.Port.CompleteBarrier();
        Assert.Empty(h.Port.Scrolls);
        h.Port.Shown = 1;
        h.Port.User = false;
        h.Port.Moving = false;
        h.Settle();
        Assert.Equal(["1"], h.Log);
    }

    [Fact]
    public void WCP7e_MotionPolledBeforeTheCompletion_IsReported_NotProjectedOver()
    {
        var h = Published();
        h.Port.Moving = true;
        h.Frames(2);
        h.Port.Moving = false;
        h.Port.Shown = 1;
        h.Port.CompleteBarrier();
        Assert.Empty(h.Port.Scrolls);
        h.Settle();
        Assert.Equal(["1"], h.Log);
    }

    [Fact]
    public void WCP7e_AnObsoleteCompletionWhileWatching_DoesNothing()
    {
        var h = Published();
        h.SetItems(["y", "x", .. Five]); // a second transaction waits for rest... the first window's still open
        h.Host.Scheduler.Drain();
        var obsolete = h.Port.Barriers[0];
        h.Port.Barriers.RemoveAt(0);
        var scrolls = h.Port.Scrolls.Count;
        // Make the second transaction current: complete the first only after it published.
        h.Port.Barriers.Clear();
        h.View.Controller.OnTrigger();
        obsolete();
        Assert.Equal(scrolls, h.Port.Scrolls.Count);
        Assert.Empty(h.Log);
    }

    [Fact]
    public void WCP7e_ACompletionWithNothingLaidOut_ProjectsAtTheFirstRest_Unreported()
    {
        // A layout change rebuilds MAUI's item source: at the completion no cell is laid out yet. The first verified rest
        // projects the declaration (a Decide on nothing would leave the list at item 0, with no poll to look again).
        var h = Windows();
        h.SetItems(["x", .. Five]);
        h.Host.Scheduler.Drain();
        h.Settle();
        Assert.False(h.View.Controller.Polling); // nothing watching: only the completion can look again
        h.Port.Laid = false;
        h.Port.CompleteBarrier();
        Assert.Empty(h.Port.Scrolls);
        Assert.True(h.View.Controller.Polling);
        h.Port.Laid = true;
        h.Port.Shown = 0;
        h.Settle();
        Assert.Equal([(2, false)], h.Port.Scrolls);
        Assert.Empty(h.Log);
    }

    [Fact]
    public void WCP7e_TheRestIsUnknownAfterATransaction_SoTheKeptItemsNewIndexIsNotReported()
    {
        // Without a same-turn jump the indices moved with the items: the old rest (2) taken as known would report the
        // kept item's new index (3) at the next rest. No barrier here (no native view for a moment): the rest decides.
        var h = Windows();
        h.Port.RefuseBarriers = true;
        h.SetItems(["x", .. Five]);
        h.Host.Scheduler.Drain();
        h.Port.Shown = 3;
        h.View.Controller.OnTrigger();
        h.Settle();
        Assert.Empty(h.Log);
        Assert.Equal(2, h.Port.Shown); // projected to the declaration
    }

    // ── WCP13 ──

    private static CarouselPositionTests.Harness ForCommands(bool accept = true, bool android = false)
    {
        var h = CarouselPositionTests.Mount(position: 0, accept: accept);
        h.View.Handler = new StubViewHandler();
        h.View.Controller.Port = h.Port;
        if (android)
        {
            h.Port.RaiseOn = h.View;
            h.Port.AppBeforeNative = false;
        }
        h.Settle();
        return h;
    }

    [Fact]
    public void WCP13_AnAppPositionWriteInsideReactorsSetter_Supersedes_LandsAndIsReportedOnce()
    {
        // gpt's sequence: the app's Position = 4, queued and drained inside Reactor's Position = 2, maps to ScrollTo(4).
        var h = ForCommands();
        h.Port.During = _ =>
        {
            h.View.ScrollTo(4, position: ScrollToPosition.Center, animate: true);
            h.Port.AppScroll(4);
        };
        h.SetPosition(2);
        h.Host.Scheduler.Drain();
        Assert.Equal([2], h.Port.Withheld); // the call returned without issuing 2
        Assert.Empty(h.Port.Scrolls);
        Assert.Equal(CarouselMotion.Watching, h.View.Controller.Motion);
        h.Settle();
        Assert.Equal(["4"], h.Log);
        Assert.Equal(4, h.Port.Shown);
        Assert.Empty(h.Port.Scrolls); // no rest projected 2
    }

    [Fact]
    public void WCP13_ARefScrollToInsideTheCall_LandsAndIsReportedOnce()
    {
        // Claude's sequence: ScrollTo(1) while Reactor projects to 3.
        var h = ForCommands();
        h.Port.During = _ =>
        {
            h.View.ScrollTo(1, position: ScrollToPosition.Center, animate: true);
            h.Port.AppScroll(1);
        };
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        h.Settle();
        Assert.Equal(["1"], h.Log);
        Assert.Equal(1, h.Port.Shown);
        Assert.Equal(["app:1"], h.Port.Native);
    }

    [Fact]
    public void WCP13_OnAnAndroidShapedPort_TheAppsCommandIsReissuedLast()
    {
        var h = ForCommands(android: true);
        h.Port.During = _ =>
        {
            h.View.ScrollTo(1, position: ScrollToPosition.Center, animate: true);
            h.Port.AppScroll(1);
        };
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        Assert.Equal(["app:1", "own:3", "own:1"], h.Port.Native); // MAUI's handler issued 3 after the app's 1: re-issued
        Assert.Equal(1, h.View.Controller.Replays);
        h.Settle();
        Assert.Equal(["1"], h.Log);
        Assert.Equal(1, h.Port.Shown);
    }

    [Fact]
    public void WCP13_TheOwnRequestAlone_IsConsumed_PositiveControl()
    {
        var h = ForCommands(android: true);
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        h.Settle();
        Assert.Empty(h.Log);
        Assert.Equal(0, h.View.Controller.AppCommands);
        Assert.Equal(["own:3"], h.Port.Native);
    }

    [Fact]
    public void WCP13_AnAppRequestEqualToTheTarget_IsOneInput_LandsOnTheDeclaration_NoDoubleReport()
    {
        var h = ForCommands(android: true);
        h.Port.During = _ => h.View.ScrollTo(3, position: ScrollToPosition.Center, animate: true);
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        Assert.Equal(1, h.View.Controller.AppCommands);
        h.Settle();
        Assert.Equal(3, h.Port.Shown);
        Assert.Empty(h.Log); // a rest on the declared item isn't a change (spec 904): never reported twice
    }

    [Fact]
    public void WCP13_AnAppRequestATurnLater_SupersedesTheProjectionInFlight()
    {
        var h = ForCommands();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        Assert.Equal(CarouselMotion.OwnProjecting, h.View.Controller.Motion);
        h.Port.ScrollPending = true;
        h.Frames(1);
        h.View.ScrollTo(1, position: ScrollToPosition.Center, animate: true);
        Assert.Equal(CarouselMotion.Watching, h.View.Controller.Motion);
        h.Port.ScrollPending = false;
        h.Port.Shown = 1;
        h.Settle();
        Assert.Equal(["1"], h.Log);
        Assert.Equal([(3, true)], h.Port.Scrolls);
    }

    [Fact]
    public void WCP13_ARequestForAnItemMauiDoesntHave_IsIgnored()
    {
        var h = ForCommands();
        h.View.ScrollTo(new object(), position: ScrollToPosition.Center, animate: true);
        Assert.Equal(0, h.View.Controller.AppCommands);
        Assert.Equal(CarouselMotion.Resting, h.View.Controller.Motion);
    }
}
