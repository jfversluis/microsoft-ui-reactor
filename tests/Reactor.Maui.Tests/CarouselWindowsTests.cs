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
    public void MausAnswerWhoseValueStillHolds_IsSkipped_PositiveControl()
    {
        var sim = new Sim();
        sim.InBracket(() => sim.View.Position = 3);
        Assert.Equal(0, sim.Owners.MauiMappedChanged);
        Assert.Equal(1, sim.Owners.MauiSkipped);
    }

    [Fact]
    public void ACurrentItemChangedSinceMausChange_IsMapped_NotSkipped()
    {
        // MAUI's CurrentItem change, and before its mapping runs the property holds another value (a write queued behind it):
        // the mapping scrolls to what the property holds now.
        var owners = new MauiWriteOwners { Active = true };
        owners.OpenBracket();
        owners.Changed(MauiWriteOwners.CurrentItem, "p3");
        owners.CloseBracket();
        Assert.False(owners.Begin(MauiWriteOwners.CurrentItem, "p4"));
        owners.End();
        Assert.Equal(1, owners.MauiMappedChanged);
        Assert.Equal(0, owners.MauiSkipped);
        // The same change, its value still held: skipped (the guard's positive control).
        owners.OpenBracket();
        owners.Changed(MauiWriteOwners.CurrentItem, "p2");
        owners.CloseBracket();
        Assert.True(owners.Begin(MauiWriteOwners.CurrentItem, "p2"));
        owners.End();
        Assert.Equal(1, owners.MauiSkipped);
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
    public void Pitch_IsTheViewportLessBothPeeks() => Assert.Equal(220, CarouselPaging.Pitch(300, 40, 40));

    // ── PR #35's review, H1: the app's scroll ends ──

    private static (AppScrollTarget Scroll, Func<long> Advance) AppScroll()
    {
        long now = 0;
        var scroll = new AppScrollTarget(() => now, TimeSpan.FromMilliseconds(1000));
        return (scroll, () => now += global::System.Diagnostics.Stopwatch.Frequency * 2);
    }

    [Fact]
    public void H1_AScrollThatChangesNothing_NeverStarts()
    {
        var (scroll, _) = AppScroll();
        Assert.False(scroll.Start(600, 600.4, 1));
        Assert.False(scroll.Active);
        Assert.True(scroll.Start(600, 900, 1)); // positive control
        Assert.True(scroll.Active);
    }

    [Fact]
    public void H1_AStopShortOnItsPath_IsAskedAgainTwice_ThenOver()
    {
        var (scroll, _) = AppScroll();
        scroll.Start(0, 1200, 1, index: 4);
        Assert.Equal(AppScrollFinal.AskAgain, scroll.Final(776, 1, onItem: false));
        scroll.Retarget(776, 1200);
        Assert.Equal(AppScrollFinal.AskAgain, scroll.Final(1000, 1, onItem: false));
        scroll.Retarget(1000, 1200);
        Assert.Equal(AppScrollFinal.Done, scroll.Final(1100, 1, onItem: false));
        Assert.False(scroll.Active);
    }

    [Fact]
    public void H1_AChangeOffItsPath_IsSomeoneElses_AndEndsIt_WithoutAnAsk()
    {
        var (scroll, _) = AppScroll();
        scroll.Start(600, 600 + 300, 1);
        Assert.Equal(AppScrollFinal.Done, scroll.Final(300, 1, onItem: false)); // a key moved the list back
        Assert.Equal(AppScrollFinal.None, scroll.Final(600, 1, onItem: false)); // over: a later change is nobody's to undo
        // Past the target on its own path, its item not there: asked again (verification round 3: the panel re-anchored its
        // content under the scroll, gate 49065932445; the user's key or wheel ends the scroll by its event, V5).
        scroll.Start(600, 900, 1);
        Assert.Equal(AppScrollFinal.AskAgain, scroll.Final(1200, 1, onItem: false));
        scroll.Start(600, 900, 1);
        Assert.Equal(AppScrollFinal.Done, scroll.Final(899.5, 1, onItem: true)); // landed on its item
    }

    [Fact]
    public void H1_TheTargetOffsetReachedWithAnotherItemThere_IsAskedAgain()
    {
        // The panel anchored its content under the offset while the scroll ran (W75): the offset is the target's, the item
        // there isn't the scroll's.
        var (scroll, _) = AppScroll();
        scroll.Start(98_304_912, 98_304_612, 8.5, index: 2);
        Assert.Equal(AppScrollFinal.AskAgain, scroll.Final(98_304_608, 8.5, onItem: false));
        Assert.Equal(AppScrollFinal.Done, scroll.Final(98_304_828, 8.5, onItem: true));
    }

    [Fact]
    public void H1_AnAskTheScrollViewerClampedWhereItWas_IsAskedAgain()
    {
        // Asked again from the panel's estimated end, the scroll viewer stays there (no movement at all): short, not elsewhere.
        var (scroll, _) = AppScroll();
        scroll.Start(0, 1200, 1, index: 4);
        Assert.Equal(AppScrollFinal.AskAgain, scroll.Final(988, 1, onItem: false));
        scroll.Retarget(988, 1200);
        Assert.Equal(AppScrollFinal.AskAgain, scroll.Final(988, 1, onItem: false));
    }

    [Fact]
    public void H1_TheScrollEndsAtItsBound_AndOnClear()
    {
        var (scroll, advance) = AppScroll();
        scroll.Start(0, 1200, 1);
        advance();
        Assert.False(scroll.Active);
        Assert.Equal(AppScrollFinal.None, scroll.Final(776, 1, onItem: false));
        scroll.Start(0, 1200, 1);
        scroll.Clear();
        Assert.Equal(AppScrollFinal.None, scroll.Final(776, 1, onItem: false));
    }

    [Fact]
    public void WatchdogClock_AfterAStall_TheTimeBoundWaitsForTheFramesOfThePanelsOwn()
    {
        // Gate 49004864365: a 670 ms stall at a remount's start; the bound fired 3 frames after it and showed another item.
        long t = 0;
        var frame = global::System.Diagnostics.Stopwatch.Frequency / 60;
        var clock = new WatchdogClock();
        clock.Start(t);
        for (var i = 0; i < WatchdogClock.MinFrames + 2; i++) clock.Frame(t += frame); // frames before it count for nothing after
        t += global::System.Diagnostics.Stopwatch.Frequency * 67 / 100; // the stall
        clock.Frame(t);
        for (var i = 0; i < 3; i++) clock.Frame(t += frame);
        Assert.False(clock.MayExpireOnTime(t));
        for (var i = 0; i < WatchdogClock.MinFrames - 3; i++) clock.Frame(t += frame);
        Assert.True(clock.MayExpireOnTime(t));

        // Positive control: frames flowing from the start, the bound may expire once MinFrames have rendered.
        var steady = new WatchdogClock();
        long u = 0;
        steady.Start(u);
        for (var i = 0; i < WatchdogClock.MinFrames; i++) steady.Frame(u += frame);
        Assert.True(steady.MayExpireOnTime(u + frame / 2));
    }

    [Fact]
    public void Y1_TheTimersCheckBeforeTheFirstFrameAfterAStall_DoesntExpireOnTheFramesBeforeIt()
    {
        // Verification round 3, Y1: frames flowed (MinFrames and more), then a stall; the timer runs before the first frame
        // after it. The frames before the stall count for nothing: it looks again.
        long t = 0;
        var frame = global::System.Diagnostics.Stopwatch.Frequency / 60;
        var clock = new WatchdogClock();
        clock.Start(t);
        for (var i = 0; i < WatchdogClock.MinFrames + 2; i++) clock.Frame(t += frame);
        Assert.True(clock.MayExpireOnTime(t + frame / 2)); // positive control: no stall, it may expire
        var stalled = new WatchdogClock();
        long u = 0;
        stalled.Start(u);
        for (var i = 0; i < WatchdogClock.MinFrames + 2; i++) stalled.Frame(u += frame);
        Assert.False(stalled.MayExpireOnTime(u + global::System.Diagnostics.Stopwatch.Frequency * 67 / 100));
    }

    [Fact]
    public void Y1_RenderingStoppedWhileTheUIThreadIsFree_ExpiresAfterTheTimersOwnChecks()
    {
        // No frame comes between the timer's checks (each 50 ms apart, the UI thread free): rendering stopped, and the bound
        // expires after StoppedChecks checks, not never.
        long t = 0;
        var check = global::System.Diagnostics.Stopwatch.Frequency / 20;
        var clock = new WatchdogClock();
        clock.Start(t);
        for (var i = 1; i < WatchdogClock.StoppedChecks; i++) Assert.False(clock.MayExpireOnTime(t += check));
        Assert.True(clock.MayExpireOnTime(t += check));

        // Positive control: a frame between the checks starts the count again.
        var flowing = new WatchdogClock();
        long u = 0;
        flowing.Start(u);
        for (var i = 1; i < WatchdogClock.StoppedChecks; i++) Assert.False(flowing.MayExpireOnTime(u += check));
        flowing.Frame(u += 1);
        Assert.False(flowing.MayExpireOnTime(u += check));
    }

    [Fact]
    public void V5_ANavigationKeyOrTheWheelDuringTheAppsScroll_EndsIt_ItsStopIsNotAskedAgain()
    {
        // A key in the same direction during the app's scroll to 4 stops it at 600, short on its path: the user's input, so
        // the scroll is over at the key, and its stop isn't asked again (verification round 1, V5).
        var (driver, surface) = Driver();
        driver.Start(4, animate: true);
        Assert.True(driver.UserInput());
        surface.Offset = 600;
        Assert.False(driver.OnFinal());
        Assert.Single(surface.Changes);
        Assert.False(driver.Active);

        // Positive control: the same stop without the user's input is the scroll's own (the panel re-estimated its extent
        // under it: gate 49045508679, 935 for 1200), asked again.
        var (own, at) = Driver();
        own.Start(4, animate: true);
        at.Offset = 600;
        Assert.True(own.OnFinal());
        Assert.Equal(2, at.Changes.Count);
    }

    // ── Verification round 1, V1 and V3: the app's scroll orchestration (AppScrollDriver) ──

    private sealed class Surface : IAppScrollSurface
    {
        public double Offset { get; set; }
        public double ScrollableWidth { get; set; } = 1500;
        public bool Moving { get; set; }
        public bool OwnInFlight { get; set; }
        public bool InFinalDispatch { get; set; }
        public (int Index, double Distance)? ShownNow = (0, 0);
        public Func<int, double?> Planner = index => index * 300;
        public Func<double, bool> Change = _ => true;
        public readonly List<double> Changes = [];
        public readonly List<Action> Frames = [];
        public readonly List<string> Logs = [];
        public Action? OnRelayout;
        public int Overs;
        public int Cancels;

        public (int Index, double Distance)? Shown() => ShownNow;
        public double? Plan(int index, out string from)
        {
            from = "";
            return Planner(index);
        }
        public void CancelOwn() => Cancels++;
        public bool ChangeView(double offset, bool animate)
        {
            Changes.Add(offset);
            return Change(offset);
        }
        public void Relayout() => OnRelayout?.Invoke();
        public void NextFrame(Action callback) => Frames.Add(callback);
        public void Over() => Overs++;
        public double Tolerance(double offset) => 1;
        public void Log(string what) => Logs.Add(what);

        public void RunFrames()
        {
            var due = Frames.ToList();
            Frames.Clear();
            foreach (var frame in due) frame();
        }
    }

    private static (AppScrollDriver Driver, Surface Surface) Driver(Func<long>? ticks = null)
    {
        var surface = new Surface();
        return (new AppScrollDriver(surface, new AppScrollTarget(ticks ?? (() => 0), TimeSpan.FromSeconds(10))), surface);
    }

    [Fact]
    public void V1_AScrollToWhereTheListIs_WhileAProjectionIsInFlight_IsIssued_AndIsOnItsWay()
    {
        // The frame after Reactor's projection to 3 started, the app asks for the item still centred: the projection would
        // carry the list to 3 and the app's command would be lost (verification round 1, V1).
        var (driver, surface) = Driver();
        surface.OwnInFlight = true;
        Assert.True(driver.Start(0, animate: true));
        Assert.Equal([0.0], surface.Changes);
        Assert.True(driver.Active);
        Assert.Equal(0, surface.Overs);
        Assert.Equal(1, surface.Cancels);

        // Positive control: at rest the same request changes nothing and is over at once.
        var (idle, still) = Driver();
        Assert.True(idle.Start(0, animate: true));
        Assert.Empty(still.Changes);
        Assert.False(idle.Active);
        Assert.Equal(1, still.Overs);
    }

    [Fact]
    public void V1_ATwinRequestBeforeTheFirstMoves_IsTheImminentViews_AndStaysOnItsWay()
    {
        // WinUI refuses a ChangeView to the current or imminent view: the second of two identical requests made before the
        // first animation moved is refused, and the scroll is still on its way to that target.
        var (driver, surface) = Driver();
        Assert.True(driver.Start(3, animate: true));
        surface.Change = _ => false;
        Assert.True(driver.Start(3, animate: true));
        Assert.Equal([900.0, 900.0], surface.Changes);
        Assert.True(driver.Active);
        Assert.Equal(0, surface.Overs);

        // Positive control: refused at the current view (a projection in flight elsewhere, the list already at item 3's
        // offset), nothing will be raised: it is over.
        var (alone, at) = Driver();
        at.OwnInFlight = true;
        at.Offset = 900;
        at.Change = _ => false;
        Assert.True(alone.Start(3, animate: true));
        Assert.False(alone.Active);
        Assert.Equal(1, at.Overs);
    }

    [Fact]
    public void V3_AFinalRaisedInsideTheAsksLayoutPass_IsTheStopBeingAskedAbout()
    {
        // Run 48920792455: the ask's layout pass raised a final at the same stop, and it spent the second ask.
        var (driver, surface) = Driver();
        driver.Start(4, animate: true);
        surface.Offset = 776;
        surface.ScrollableWidth = 776;
        surface.ShownNow = (3, 18);
        var nested = new List<bool>();
        surface.OnRelayout = () =>
        {
            nested.Add(driver.OnFinal());
            surface.ScrollableWidth = 1500; // the panel measured again: its extent grew
        };
        Assert.True(driver.OnFinal());
        Assert.Equal([true], nested);
        Assert.Equal(1, driver.Target.Asks);
        Assert.Equal([1200.0, 1200.0], surface.Changes);
        Assert.True(driver.Active);
    }

    [Fact]
    public void V3_AnAskIsReplannedFromTheItemShown()
    {
        // The panel re-estimated while the scroll ran: from item 3 at 18 DIPs, item 4 is at 1094, not the first plan's 1200.
        var (driver, surface) = Driver();
        driver.Start(4, animate: true);
        surface.Offset = 776;
        surface.ScrollableWidth = 776;
        surface.ShownNow = (3, 18);
        surface.Planner = index => index == 4 ? 1094 : null;
        Assert.True(driver.OnFinal());
        Assert.Equal([1200.0, 1094.0], surface.Changes);
        Assert.Equal(1094, driver.Target.Target);
    }

    [Fact]
    public void V3_AnAskWhoseAnimationHasntStartedAtItsProbe_StaysOnItsWay()
    {
        // Gates 48920792455 and 49017616294: the ask's animation hadn't moved by the next frame. Its probe issues it again,
        // WinUI refuses it as the imminent view's, and the scroll waits for its final (it ended at 776 before).
        var (driver, surface) = Driver();
        driver.Start(4, animate: true);
        surface.Offset = 776;
        surface.ScrollableWidth = 776;
        surface.OnRelayout = () => surface.ScrollableWidth = 1500;
        Assert.True(driver.OnFinal());
        Assert.NotEmpty(surface.Frames);
        surface.Change = _ => false; // the imminent view's target
        surface.RunFrames();
        Assert.True(driver.Active);
        Assert.Equal(0, surface.Overs);
        Assert.Equal(1, driver.Target.Asks);
        surface.Offset = 1200;
        surface.ShownNow = (4, 0);
        surface.RunFrames(); // the next probe finds it at its target, on its item: over
        Assert.False(driver.Active);
        Assert.Equal(1, surface.Overs);
    }

    [Fact]
    public void V3_AnAskThatRaisesNothing_IsProbedEachFrame_ThenWatchedUntilItsBound()
    {
        // Run 48907019860: asked from the panel's estimated end (988) towards 1200, the scroll viewer stays there and raises
        // nothing. Each frame the panel is laid out again and re-planned; the same change under the same extent isn't issued
        // again. After MaxProbes frames it is only watched, still the app's, until its bound (verification round 3, Y2: before,
        // it was over after MaxProbes frames, and an accepted animation starting later lost its ownership).
        long now = 0;
        var (driver, surface) = Driver(() => now);
        driver.Start(4, animate: true);
        surface.Offset = 988;
        surface.ScrollableWidth = 988;
        surface.ShownNow = (3, 88);
        Assert.True(driver.OnFinal());
        var changes = surface.Changes.Count;
        for (var i = 0; i < AppScrollDriver.MaxProbes + 5; i++)
        {
            surface.RunFrames();
            Assert.True(driver.Active);
        }
        Assert.Equal(changes, surface.Changes.Count);
        Assert.Equal(0, surface.Overs);
        now = global::System.Diagnostics.Stopwatch.Frequency * 11; // past its 10 s bound
        surface.RunFrames();
        Assert.False(driver.Active);
        Assert.Equal(1, surface.Overs);
        Assert.Equal(1, driver.Target.Asks);
        surface.RunFrames();
        Assert.Empty(surface.Frames); // over: nothing more scheduled
    }

    [Fact]
    public void Y3_ADispatchAbortedBeforeItsCloser_IsClearedByTheOpenersPostedClear()
    {
        var posted = new List<Action>();
        var flag = new FinalDispatchFlag(posted.Add);
        flag.Open(isIntermediate: false);
        Assert.True(flag.Active); // positive control: set during the dispatch
        // A handler throws: the closer never runs. The posted clear runs after the dispatch, before the app's next request.
        foreach (var clear in posted) clear();
        Assert.False(flag.Active);
    }

    [Fact]
    public void Y3_AnOlderDispatchsPostedClear_LeavesANewerDispatchSet()
    {
        var posted = new List<Action>();
        var flag = new FinalDispatchFlag(posted.Add);
        flag.Open(isIntermediate: false);
        flag.Close();
        flag.Open(isIntermediate: false); // a newer dispatch, its closer not run yet
        posted[0]();
        Assert.True(flag.Active);
        posted[1]();
        Assert.False(flag.Active); // positive control: its own clear resets it
        flag.Open(isIntermediate: true);
        Assert.False(flag.Active);
        Assert.Equal(2, posted.Count); // an intermediate change posts nothing
    }

    [Fact]
    public void Y_AStopPastItsReplannedTargetOnTheWrongItem_IsAskedAgain()
    {
        // Gate 49065932445 (OwnCallCommands (d)): the app's scroll to 4 stopped at the panel's end (935), was asked again, the
        // probe's re-plan moved to 969.7, and the panel re-anchored its content under the animation: it stopped at 1181.7 with
        // item 3 shown, past the target. That stop is on the scroll's own path: asked again from the item shown.
        var (driver, surface) = Driver();
        driver.Start(4, animate: true);
        surface.Offset = 935;
        surface.ScrollableWidth = 988;
        surface.ShownNow = (3, -141);
        surface.Planner = _ => 1094;
        Assert.True(driver.OnFinal()); // the first ask
        surface.Offset = 1181.7;
        surface.ShownNow = (3, -69.7);
        surface.Planner = _ => 1412;
        Assert.True(driver.OnFinal()); // past the target, item 3: the second ask
        Assert.Equal(1412, surface.Changes[^1]);
        Assert.True(driver.Active);
        Assert.Equal(2, driver.Target.Asks);

        // Positive control: a stop against the scroll's direction is someone else's: over without an ask.
        var (other, at) = Driver();
        other.Start(4, animate: true);
        at.Offset = 935;
        at.ShownNow = (3, -141);
        Assert.True(other.OnFinal());
        at.Offset = 600;
        at.ShownNow = (2, 0);
        Assert.False(other.OnFinal());
        Assert.False(other.Active);
    }

    [Fact]
    public void AB36_AJumpTheEstimatedEndStoppedShort_IsRefunded_Bounded()
    {
        // A list loaded again: each jump stops at the panel's estimated end. Refunded, those don't count as corrective jumps,
        // at most MaxRefunds times; without refunds the placement waits after maxJumps (positive control).
        var placement = new CarouselPlacement(maxJumps: 3);
        var jumps = 0;
        while (jumps < 100 && placement.Step(1, 0, false, 3, 5, false, 300) == PlacementStep.Jump)
        {
            jumps++;
            placement.Refund();
        }
        Assert.Equal(3 + CarouselPlacement.MaxRefunds, jumps);

        var plain = new CarouselPlacement(maxJumps: 3);
        var plainJumps = 0;
        while (plain.Step(1, 0, false, 3, 5, false, 300) == PlacementStep.Jump) plainJumps++;
        Assert.Equal(3, plainJumps);
        Assert.False(new CarouselPlacement().Refund()); // nothing to refund before a jump
    }

    [Fact]
    public void Y2_AProbeIssuesAgainOnlyWhenThePlanOrTheExtentMoved()
    {
        var (driver, surface) = Driver();
        driver.Start(4, animate: true);
        surface.RunFrames();
        Assert.Equal([1200.0], surface.Changes); // the same plan, the same extent: not issued again
        surface.Planner = index => index * 300 - 50; // the panel re-estimated: item 4 is at 1150 now
        surface.RunFrames();
        Assert.Equal([1200.0, 1150.0], surface.Changes); // positive control: a plan that moved is issued
        surface.ScrollableWidth = 1400;
        surface.RunFrames();
        Assert.Equal([1200.0, 1150.0, 1150.0], surface.Changes); // the extent changed: issued again (a clamp may lift)
        Assert.True(driver.Active);
    }

    [Fact]
    public void Y2_AValidAnimationStartingAfterMaxProbes_StaysTheApps_AndEndsAtItsFinal()
    {
        var (driver, surface) = Driver();
        driver.Start(4, animate: true);
        for (var i = 0; i < AppScrollDriver.MaxProbes + 3; i++) surface.RunFrames();
        Assert.True(driver.Active);
        Assert.Equal(0, surface.Overs);
        surface.Moving = true; // the accepted animation starts late
        surface.RunFrames();
        surface.Offset = 1200;
        surface.ShownNow = (4, 0);
        surface.Moving = false;
        Assert.False(driver.OnFinal()); // its final, on its item: over once
        Assert.False(driver.Active);
        Assert.Equal(1, surface.Overs);
    }

    [Fact]
    public void Y2_AScrollClearedInsideAProbesLayoutPass_IsntIssuedAgain()
    {
        var (driver, surface) = Driver();
        driver.Start(4, animate: true);
        surface.Planner = index => index * 300 - 50; // a moved plan: the probe would issue it
        surface.OnRelayout = () =>
        {
            surface.OnRelayout = null;
            driver.Clear(); // Reactor's own scroll, a manipulation: the scroll is over inside the layout pass
        };
        surface.RunFrames();
        Assert.Equal([1200.0], surface.Changes);
        Assert.False(driver.Active);
        surface.RunFrames();
        Assert.Equal(0, surface.Overs);
        Assert.Empty(surface.Frames);
    }

    [Fact]
    public void Y2_ANewRequestInsideAProbesLayoutPass_IsntOverwrittenByTheOld()
    {
        var (driver, surface) = Driver();
        driver.Start(4, animate: true);
        surface.Planner = index => index * 300 - 50;
        surface.OnRelayout = () =>
        {
            surface.OnRelayout = null;
            driver.Start(2, animate: true); // the app's next request, made inside the layout pass
        };
        surface.RunFrames();
        Assert.Equal([1200.0, 550.0], surface.Changes);
        Assert.Equal(2, driver.Index);
        Assert.Equal(550, driver.Target.Target);
        Assert.True(driver.Active);
    }

    [Fact]
    public void Y2_ThePortRetiredInsideAProbesLayoutPass_NothingRunsAgain()
    {
        var (driver, surface) = Driver();
        driver.Start(4, animate: true);
        surface.Planner = index => index * 300 - 50;
        surface.OnRelayout = () => driver.Dispose();
        surface.RunFrames();
        surface.RunFrames();
        Assert.Equal([1200.0], surface.Changes);
        Assert.Equal(0, surface.Overs);
        Assert.False(driver.Active);
        driver.OnFinal();
        Assert.Equal([1200.0], surface.Changes);
    }

    [Fact]
    public void Y2_AScrollClearedInsideAnAsksLayoutPass_IsntAskedAgain()
    {
        // A stop short at the panel's end is asked again; the ask's layout pass ends the scroll (Reactor's own, a
        // manipulation): nothing is issued for the old target.
        var (driver, surface) = Driver();
        driver.Start(4, animate: true);
        surface.Offset = 776;
        surface.ScrollableWidth = 776;
        surface.ShownNow = (3, 18);
        surface.OnRelayout = () =>
        {
            surface.OnRelayout = null;
            driver.Clear();
        };
        Assert.False(driver.OnFinal());
        Assert.Equal([1200.0], surface.Changes);
        Assert.False(driver.Active);

        // Positive control: not cleared, the stop is asked again.
        var (own, at) = Driver();
        own.Start(4, animate: true);
        at.Offset = 776;
        at.ScrollableWidth = 776;
        at.ShownNow = (3, 18);
        Assert.True(own.OnFinal());
        Assert.Equal([1200.0, 1200.0], at.Changes);
    }

    [Fact]
    public void Y2_AScrollClearedInsideItsOwnChangeView_SchedulesNothing()
    {
        // The app's ChangeView raises, re-entrantly, a manipulation's start (the scroll is over): the driver doesn't take the
        // scroll as issued, so no probe later reports it over.
        var (driver, surface) = Driver();
        surface.Change = _ =>
        {
            surface.Change = _ => true;
            driver.Clear();
            return true;
        };
        driver.Start(4, animate: true);
        Assert.False(driver.Active);
        Assert.False(driver.ChangeIssued); // not in flight for the next request
        surface.RunFrames();
        Assert.Equal(0, surface.Overs);
        Assert.Empty(surface.Frames);

        // Positive control: not cleared, the scroll is issued and probed.
        var (own, at) = Driver();
        own.Start(4, animate: true);
        Assert.NotEmpty(at.Frames);
    }

    [Fact]
    public void V3_TheFinalBeingDispatchedWhenTheRequestWasMade_IsNotItsStop()
    {
        // Gate 48956348346: an app's Position = 4 written in MAUI's Scrolled answer to a final (dispatched to MAUI's handler
        // before the port's) took that final, at the panel's edge, for its own stop and spent both asks.
        var (driver, surface) = Driver();
        surface.Offset = 564;
        surface.ScrollableWidth = 564;
        surface.ShownNow = (2, -70);
        surface.InFinalDispatch = true;
        driver.Start(4, animate: true);
        surface.InFinalDispatch = false;
        Assert.True(driver.OnFinal()); // the final being dispatched: still on its way, no ask
        Assert.Equal(0, driver.Target.Asks);
        Assert.Single(surface.Changes);
        Assert.True(driver.Active);
        Assert.True(driver.OnFinal()); // its own stop at the edge: asked again (positive control)
        Assert.Equal(1, driver.Target.Asks);
    }

    [Fact]
    public void V1_AScrollToWhereTheListIs_WhileTheAppsOwnScrollIsOnItsWay_IsIssued()
    {
        // The app's scroll to 4 is issued and hasn't moved; the app then asks for item 0, where the list still is: issued
        // (the scroll to 4 would carry the list away), not a no-op.
        var (driver, surface) = Driver();
        driver.Start(4, animate: true);
        Assert.True(driver.Start(0, animate: true));
        Assert.Equal([1200.0, 0.0], surface.Changes);
        Assert.True(driver.Active);
        Assert.Equal(0, driver.Index);
        Assert.Equal(0, surface.Overs);
    }

    [Fact]
    public void V3_ARecheckMadeObsoleteByANewRequest_DoesNothing()
    {
        var (driver, surface) = Driver();
        driver.Start(4, animate: true);
        surface.Offset = 988;
        surface.ScrollableWidth = 988;
        surface.ShownNow = (3, 88);
        driver.OnFinal();
        Assert.NotEmpty(surface.Frames);
        driver.Start(2, animate: false); // the app's next request, a jump (no animated change awaited)
        var changes = surface.Changes.Count;
        surface.RunFrames();
        Assert.Equal(changes, surface.Changes.Count);
        Assert.Equal(0, driver.Target.Asks);
        Assert.Equal(2, driver.Index);
        Assert.True(driver.Active);
    }

    [Fact]
    public void M1_AnOwnScrollAtALoopingOffset_LandsWithinTheOffsetsResolution()
    {
        // MAUI's looping list sits near 9.8e7 DIPs, where offsets are 8 DIPs apart: a projection there rests 4 off its target.
        long now = 0;
        var own = new OwnScrollPending(() => now, TimeSpan.FromSeconds(1));
        own.Start(98_304_604);
        own.ViewChanged(isIntermediate: false);
        Assert.False(own.Pending(98_304_608));
        own.Start(1200);
        own.ViewChanged(isIntermediate: false);
        Assert.True(own.Pending(1204)); // off the target where offsets are exact: still on its way (positive control)
    }

    // ── PR #35's review, H2: the port's barriers by generation ──

    [Fact]
    public void H2_OnlyTheNewestBarriersCompletion_ClosesTheWindow()
    {
        var barriers = new PortBarriers();
        var first = barriers.Issue();
        var second = barriers.Issue();
        Assert.False(barriers.Complete(first)); // obsolete: the newer one is pending
        Assert.True(barriers.Pending);
        Assert.True(barriers.Complete(second));
        Assert.False(barriers.Pending);
        Assert.False(barriers.Complete(second)); // once
    }

    [Fact]
    public void H2_AWithdrawnBarrier_LeavesNothingPending_ButNotANewerOne()
    {
        var barriers = new PortBarriers();
        var first = barriers.Issue();
        barriers.Withdraw(first);
        Assert.False(barriers.Pending);
        var second = barriers.Issue();
        barriers.Withdraw(first);
        Assert.True(barriers.Pending);
        Assert.True(barriers.Complete(second));
    }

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
    public void WCP7e_AnObsoleteCompletion_ProjectsNothing_AndLeavesTheNewerWindowOpen()
    {
        var h = Windows();
        h.View.Handler = new StubViewHandler();
        h.View.Controller.Port = h.Port;
        h.Settle();
        h.SetItems(["x", .. Five]);
        h.Host.Scheduler.Drain();
        Assert.Equal(1, h.View.Controller.Publications);
        var obsolete = h.Port.Barriers[0];
        h.Port.Barriers.RemoveAt(0);
        h.Port.Shown = 3;
        h.SetItems(["y", "x", .. Five]);
        h.Host.Scheduler.Drain();
        Assert.Equal(2, h.View.Controller.Publications); // the second transaction published: the first epoch is obsolete
        Assert.Single(h.Port.Barriers);
        var scrolls = h.Port.Scrolls.Count;
        obsolete();
        Assert.Equal(scrolls, h.Port.Scrolls.Count);
        Assert.True(h.View.Controller.BarrierPending);
        h.Port.CompleteBarrier(); // the current one projects (positive control)
        Assert.Equal(scrolls + 1, h.Port.Scrolls.Count);
        Assert.False(h.View.Controller.BarrierPending);
        h.Settle();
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
    public void WCP13_ACommandMadeInsideTheReplay_IsReplayedInTurn_TheNewestCommandIsTheLastNativeScroll()
    {
        var h = ForCommands(android: true);
        // The app redirects 3 → 1 inside Reactor's call, then 1 → 4 inside the replay of its own command (Android's order:
        // the app's ScrollToRequested subscriber before MAUI's handler issues the call's native scroll).
        h.Port.During = _ =>
        {
            h.View.ScrollTo(1, position: ScrollToPosition.Center, animate: true);
            h.Port.AppScroll(1);
            h.Port.During = _ =>
            {
                h.View.ScrollTo(4, position: ScrollToPosition.Center, animate: true);
                h.Port.AppScroll(4);
            };
        };
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        Assert.Equal(["app:1", "own:3", "app:4", "own:1", "own:4"], h.Port.Native);
        Assert.Equal(2, h.View.Controller.Replays);
        h.Settle();
        Assert.Equal(4, h.Port.Shown);
        Assert.Equal(["4"], h.Log);
    }

    [Fact]
    public void WCP13_AHandlerRedirectingForever_IsReplayedAtMostMaxReplaysTimes()
    {
        var h = ForCommands(android: true);
        var next = 1;
        void Redirect(CarouselOwnCall _)
        {
            var to = next;
            next = next == 1 ? 2 : 1;
            h.View.ScrollTo(to, position: ScrollToPosition.Center, animate: true);
            h.Port.AppScroll(to);
            h.Port.During = Redirect;
        }
        h.Port.During = Redirect;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        h.Port.During = null;
        Assert.Equal(CarouselPositionController.MaxReplays, h.View.Controller.Replays);
    }

    [Fact]
    public void ARefScrollToByItem_IsAnAppCommand_ReportedOnce()
    {
        var h = ForCommands(accept: true);
        h.View.ScrollTo(h.View.Host.Items[1], position: ScrollToPosition.Center, animate: true);
        Assert.Equal(1, h.View.Controller.AppCommands);
        Assert.Equal(CarouselMotion.Watching, h.View.Controller.Motion);
        h.Port.Shown = 1;
        h.Settle();
        Assert.Equal(["1"], h.Log);
    }

    [Fact]
    public void WCP13_AnAppRequestByItem_EqualToTheTarget_IsOneInput_NoDoubleReport()
    {
        var h = ForCommands(android: true);
        h.Port.During = _ => h.View.ScrollTo(h.View.Host.Items[3], position: ScrollToPosition.Center, animate: true);
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        Assert.Equal(1, h.View.Controller.AppCommands);
        h.Settle();
        Assert.Equal(3, h.Port.Shown);
        Assert.Empty(h.Log);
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
