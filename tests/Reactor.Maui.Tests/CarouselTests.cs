using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiCarouselView = Microsoft.Maui.Controls.CarouselView;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>A carousel's platform for headless tests: the tests set what it shows and run its frames and barriers.</summary>
internal sealed class StubCarouselPort : ICarouselPort
{
    public object? Owner { get; set; } = new();
    public int Shown;
    public bool Aligned = true;
    public double Offset;
    public bool Moving;
    public bool User;
    public bool Laid = true;

    /// <summary>A ScrollTo lands at once (a jump), unless a test drives the motion itself.</summary>
    public bool AutoLand = true;

    /// <summary>The platform says the port's last scroll is still on its way (spec 904 §5.4, M5).</summary>
    public bool ScrollPending { get; set; }

    /// <summary>Scrolls through MAUI's <c>ItemsView.ScrollTo</c> as Android's port does, raising <c>ScrollToRequested</c>.</summary>
    public ReactorCarouselView? RaiseOn;

    public readonly List<(int Index, bool Animate)> Scrolls = [];

    /// <summary>Own scrolls the port withheld because an app command superseded the call (spec 908 WCP13).</summary>
    public readonly List<int> Withheld = [];

    /// <summary>Every native scroll in order: the port's own ("own:3") and MAUI's for an app command ("app:1").</summary>
    public readonly List<string> Native = [];

    /// <summary>App code that runs inside the port's call, once (spec 908 WCP13's fake).</summary>
    public Action<CarouselOwnCall>? During;

    /// <summary>
    /// Where the app's code runs relative to the port's native scroll: before it (Windows: in Reactor's Position setter,
    /// before the ChangeView) or after it is decided (Android: in the ScrollToRequested dispatch, before MAUI's handler issues
    /// the port's scroll).
    /// </summary>
    public bool AppBeforeNative = true;

    /// <summary>Spec 908 WCP7b: the port's answer (Windows: false).</summary>
    public bool JumpsInTheSameTurn { get; set; } = true;

    public readonly List<Action> Barriers = [];
    public readonly List<Action> Frames = [];
    public Action? Interaction;

    public CarouselSample? Sample() => Laid ? new CarouselSample(Shown, Aligned, Offset, Moving, User) : null;

    public void ScrollTo(int index, bool animate, CarouselOwnCall call)
    {
        if (AppBeforeNative) RunDuring(call);
        if (!call.TryIssue())
        {
            Withheld.Add(index);
            return;
        }
        if (RaiseOn is not null) call.ExpectRequest(index);
        RaiseOn?.ScrollTo(index, position: ScrollToPosition.Center, animate: animate);
        if (!AppBeforeNative) RunDuring(call);
        Scrolls.Add((index, animate));
        Native.Add($"own:{index}");
        Land(index);
    }

    private void RunDuring(CarouselOwnCall call)
    {
        var during = During;
        During = null;
        during?.Invoke(call);
    }

    /// <summary>MAUI's handler scrolling for an app command (a ref's ScrollTo, an app's Position write).</summary>
    public void AppScroll(int index)
    {
        Native.Add($"app:{index}");
        Land(index);
    }

    private void Land(int index)
    {
        if (!AutoLand) return;
        Shown = index;
        Aligned = true;
        Offset = 0;
    }

    public bool RefuseBarriers;

    public bool Barrier(Action completion)
    {
        if (RefuseBarriers) return false;
        Barriers.Add(completion);
        return true;
    }

    public void NextFrame(Action callback) => Frames.Add(callback);

    public void Watch(Action onInteraction) => Interaction = onInteraction;

    /// <summary>Runs one display frame's callbacks.</summary>
    public void Frame()
    {
        var frames = Frames.ToList();
        Frames.Clear();
        foreach (var frame in frames) frame();
    }

    public void CompleteBarrier(int index = 0)
    {
        var barrier = Barriers[index];
        Barriers.RemoveAt(index);
        barrier();
    }
}

/// <summary>Spec 904 §5.4: the carousel's controlled position, with a stub platform.</summary>
public class CarouselPositionTests
{
    // The position warnings of this test's carousel. The fallback's one-time notice ("This platform has no carousel port")
    // shares the operation name but is logged once per process by whichever test first mounts a carousel without a port,
    // on that test's thread, so a parallel test's notice could land in this listener (it did once on Windows CI). These
    // tests' carousels have a stub port and never take the fallback.
    private static WarningListener PositionWarnings() =>
        new("CarouselView.Position", static message => message.StartsWith("This platform has no carousel port", StringComparison.Ordinal));

    private sealed record AppProps(string[] Items, int Position, List<string> Log, bool Accept, Action<Harness> Expose);

    internal sealed class Harness
    {
        public TestHost Host = null!;
        public ReactorCarouselView View = null!;
        public StubCarouselPort Port = null!;
        public List<string> Log = null!;
        public Action<int> SetPosition = null!;
        public Action<string[]> SetItems = null!;
        public Action<int> Tick = null!;
        public Action<Action<int>> SetCallback = null!;

        /// <summary>Runs frames (and the posted reports and restores they cause) until nothing is pending.</summary>
        public void Settle(int maxFrames = 200)
        {
            for (var i = 0; i < maxFrames; i++)
            {
                Host.Scheduler.Drain();
                if (Port.Frames.Count == 0) return;
                Port.Frame();
            }
            Host.Scheduler.Drain();
        }

        public void Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                Port.Frame();
                Host.Scheduler.Drain();
            }
        }
    }

    private sealed class App : Component<AppProps>
    {
        public override Element Render()
        {
            var (position, setPosition) = UseState(Props.Position);
            var (items, setItems) = UseState(Props.Items);
            var (tick, setTick) = UseState(0);
            var (callback, setCallback) = UseState<Action<int>?>(null);
            var harness = new Harness();
            var props = Props;
            props.Expose(harness);
            harness.SetPosition = setPosition;
            harness.SetItems = setItems;
            harness.Tick = setTick;
            harness.SetCallback = c => setCallback(c);
            _ = tick;
            return CarouselView(items, k => k, (k, state) => Label(state.IsCurrent ? k + " *" : k), position, p =>
            {
                if (callback is not null) callback(p);
                props.Log.Add($"{p}");
                if (props.Accept) setPosition(p);
            });
        }
    }

    private static readonly string[] Five = ["a", "b", "c", "d", "e"];

    internal static Harness Mount(string[]? items = null, int position = 0, bool accept = false, bool port = true, bool laid = true)
    {
        Harness? last = null;
        var log = new List<string>();
        items ??= Five;
        var props = new AppProps(items, position, log, accept, h => last = h);
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Component<App, AppProps>(props));
        host.Scheduler.Drain();
        var harness = last!;
        harness.Host = host;
        harness.Log = log;
        harness.View = host.View<ReactorCarouselView>();
        harness.Port = new StubCarouselPort { Shown = items.Length == 0 ? 0 : Math.Clamp(position, 0, items.Length - 1), Laid = laid };
        if (port) harness.View.Controller.Port = harness.Port;
        harness.Settle();
        // State setters are stable across renders: the first render's harness keeps working.
        return harness;
    }

    // ── Reports only at rest ─────────────────────────────────────────────────

    [Fact]
    public void Input_IsReportedOnceAtRest_NeverWhileMoving()
    {
        var h = Mount();
        h.Port.Moving = true;
        h.Port.User = true;
        h.Port.Shown = 2;
        for (var i = 0; i < 3; i++) h.View.Controller.OnTrigger();
        h.Frames(10);
        Assert.Empty(h.Log);
        Assert.NotEmpty(h.Port.Frames); // positive witness: the poll is running, looking

        h.Port.Moving = false;
        h.Port.User = false;
        h.Settle();
        Assert.Equal(["2"], h.Log);

        // More signals at the same rest report nothing more.
        h.View.Controller.OnTrigger();
        h.Settle();
        Assert.Equal(["2"], h.Log);
    }

    [Fact]
    public void ASignalBeforeTheAnswer_NeitherScrollsNorReportsAgain()
    {
        var h = Mount(accept: true);
        h.Port.Shown = 3;
        h.View.Controller.OnTrigger();
        while (h.Port.Frames.Count > 0) h.Port.Frame();
        Assert.Empty(h.Log); // reported, the callback posted, not yet run

        // MAUI's late events at the same rest, before the app answered: no projection of the old declaration.
        h.View.Controller.OnTrigger();
        while (h.Port.Frames.Count > 0) h.Port.Frame();
        Assert.Empty(h.Port.Scrolls);

        h.Settle();
        Assert.Equal(["3"], h.Log);
        Assert.Empty(h.Port.Scrolls);
        Assert.Equal(3, h.Port.Shown);
    }

    [Fact]
    public void ADragBackToTheSameItem_WhileTheDeclarationChanged_IsProjectedNotReported()
    {
        var h = Mount();
        h.Port.Moving = true;
        h.Port.User = true;
        h.Port.Shown = 1;
        h.View.Controller.OnTrigger();
        h.Frames(3);
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        Assert.Empty(h.Port.Scrolls); // nothing written while the user moves it

        // Released where it started: no input to report; the new declaration is projected.
        h.Port.Shown = 0;
        h.Port.Moving = false;
        h.Port.User = false;
        h.Settle();
        Assert.Empty(h.Log);
        Assert.Equal([(3, true)], h.Port.Scrolls);
        Assert.Equal(3, h.Port.Shown);
    }

    [Fact]
    public void ARefusal_ScrollsBackAtRest_AndTheLandingIsNotReported()
    {
        var h = Mount(accept: false);
        h.Port.Shown = 3;
        h.View.Controller.OnTrigger();
        h.Settle();

        Assert.Equal(["3"], h.Log);
        Assert.Equal([(0, true)], h.Port.Scrolls);
        Assert.Equal(0, h.Port.Shown);
    }

    [Fact]
    public void AnAcceptance_WritesNothing_AndMovesIsCurrentWithoutRemounting()
    {
        var h = Mount(accept: true);
        var cellA = Cells.Bind(h.View.ItemTemplate, h.View.Host.Items[0]);
        var cellD = Cells.Bind(h.View.ItemTemplate, h.View.Host.Items[3]);
        var labelD = cellD.Content;
        Assert.Equal(("a *", "d"), (Cells.Text(cellA), Cells.Text(cellD)));

        h.Port.Shown = 3;
        h.View.Controller.OnTrigger();
        h.Settle();

        Assert.Equal(["3"], h.Log);
        Assert.Empty(h.Port.Scrolls);
        Assert.Equal(("a", "d *"), (Cells.Text(cellA), Cells.Text(cellD)));
        Assert.Same(labelD, cellD.Content);
    }

    [Fact]
    public void AJumpWithoutMotion_IsReported()
    {
        var h = Mount();
        // VoiceOver's scroll-to-visible: the platform shows item 1, no motion flag, one MAUI event.
        h.Port.Shown = 1;
        h.View.Controller.OnTrigger();
        h.Settle();
        Assert.Equal(["1"], h.Log);
    }

    [Fact]
    public void TheReport_ReachesTheCurrentCallback_AndNothingAfterUnmount()
    {
        var h = Mount(accept: true);
        var seen = new List<string>();
        h.SetCallback(p => seen.Add($"second {p}"));
        h.Host.Scheduler.Drain();
        h.Port.Shown = 2;
        h.View.Controller.OnTrigger();
        h.Settle();
        Assert.Equal(["second 2"], seen);

        // A signal before unmount, its poll and checks after it: nothing.
        h.Port.Shown = 4;
        h.View.Controller.OnTrigger();
        h.Host.Root.Unmount();
        var scrolls = h.Port.Scrolls.Count;
        h.Settle();
        Assert.Equal(["2"], h.Log);
        Assert.Equal(scrolls, h.Port.Scrolls.Count);
    }

    // ── Writes only at rest ──────────────────────────────────────────────────

    [Fact]
    public void ADeclaredChange_IsProjected_AndItsOwnSettleIsNotReported()
    {
        var h = Mount();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        Assert.Equal([(3, true)], h.Port.Scrolls);

        // The animation (the port's own scroll on its way): MAUI-like signals while it moves, then the landing.
        h.Port.ScrollPending = true;
        h.Port.Moving = true;
        h.Port.Shown = 2;
        h.Port.Aligned = false;
        h.View.Controller.OnTrigger();
        h.Frames(3);
        h.Port.ScrollPending = false;
        h.Port.Moving = false;
        h.Port.Shown = 3;
        h.Port.Aligned = true;
        h.Settle();

        Assert.Empty(h.Log);
        Assert.Single(h.Port.Scrolls);
    }

    [Fact]
    public void ALongHold_WithUnrelatedRenders_WritesNothing_AndTheReleaseReportsOnce()
    {
        var h = Mount();
        h.Port.Moving = true;
        h.Port.User = true;
        h.Port.Shown = 1;
        h.Port.Aligned = false;
        h.View.Controller.OnTrigger();
        for (var i = 1; i <= 3; i++)
        {
            h.Tick(i);
            h.Host.Scheduler.Drain();
            h.Frames(2);
        }
        Assert.Empty(h.Port.Scrolls);
        Assert.Empty(h.Log);

        h.Port.Moving = false;
        h.Port.User = false;
        h.Settle();
        Assert.Equal(["1"], h.Log);
    }

    [Fact]
    public void ItemsAndADeclarationDuringAHold_WaitForRest()
    {
        var h = Mount(accept: true);
        h.Port.Moving = true;
        h.Port.User = true;
        h.View.Controller.OnTrigger();
        var nativeItems = string.Join(",", h.View.Host.Items.Select(b => b.Key));

        h.SetItems(["z", "a", "b", "c", "d", "e"]);
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        h.Frames(4);

        Assert.Equal(nativeItems, string.Join(",", h.View.Host.Items.Select(b => b.Key)));
        Assert.Equal(0, h.View.Controller.Publications);
        Assert.Empty(h.Port.Scrolls);
        Assert.Empty(h.Log);

        // The finger lifts where it started: the items land, then the declaration (jumps).
        h.Port.Moving = false;
        h.Port.User = false;
        h.Settle();
        Assert.Equal("z,a,b,c,d,e", string.Join(",", h.View.Host.Items.Select(b => b.Key)));
        Assert.Equal([(3, false)], h.Port.Scrolls); // the same-turn jump
        h.Port.CompleteBarrier();
        h.Settle();
        Assert.Empty(h.Log);
        Assert.Equal(3, h.Port.Shown);
    }

    [Fact]
    public void AMoveDuringAHoldWithAnItemsChange_IsReportedFirst_MappedByKey()
    {
        var h = Mount(accept: true);
        h.Port.Moving = true;
        h.Port.User = true;
        h.View.Controller.OnTrigger();
        h.SetItems(["z", "a", "b", "c", "d", "e"]);
        h.Host.Scheduler.Drain();

        // The user rests on "c" (index 2 of the published items, 3 of the app's).
        h.Port.Shown = 2;
        h.Port.Moving = false;
        h.Port.User = false;
        h.Settle();
        Assert.Equal(["3"], h.Log);
        Assert.Equal("z,a,b,c,d,e", string.Join(",", h.View.Host.Items.Select(b => b.Key)));
        h.Port.CompleteBarrier();
        h.Settle();
        Assert.Equal(3, h.Port.Shown);
        Assert.Equal(["3"], h.Log);
    }

    [Fact]
    public void ASupersededProjection_SettlesUnreported_AndTheNewestIsProjected()
    {
        var h = Mount(accept: true);
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        h.Port.ScrollPending = true;
        h.Port.Moving = true;
        h.View.Controller.OnTrigger();
        h.Frames(2);
        h.SetPosition(4);
        h.Host.Scheduler.Drain();
        Assert.Equal([(3, true)], h.Port.Scrolls); // nothing written while it moves

        h.Port.ScrollPending = false;
        h.Port.Moving = false;
        h.Port.Shown = 3;
        h.Port.AutoLand = true;
        h.Settle();
        Assert.Equal([(3, true), (4, true)], h.Port.Scrolls);
        Assert.Equal(4, h.Port.Shown);
        Assert.Empty(h.Log);
    }

    [Fact]
    public void AProjectionStoppedShort_WithNoPlatformEvent_IsHandledByThePoll()
    {
        var h = Mount();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        // Interrupted between items, no flag, no MAUI event: only the frame poll sees it. The retry lands.
        h.Port.Shown = 1;
        h.Port.Aligned = false;
        h.Port.Offset = 120;
        h.Port.AutoLand = true;
        h.Settle();
        Assert.Equal([(3, true), (3, true)], h.Port.Scrolls);
        Assert.Empty(h.Log);
    }

    [Fact]
    public void AProjectionLandingOffCenter_IsAskedAgain()
    {
        var h = Mount();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        // On its item, but stopped between pages (an interrupted animation).
        h.Port.Shown = 3;
        h.Port.Aligned = false;
        h.Port.Offset = 30;
        h.Port.AutoLand = true;
        h.Settle();
        Assert.Equal([(3, true), (3, true)], h.Port.Scrolls);
        Assert.True(h.Port.Aligned);
        Assert.Empty(h.Log);
    }

    [Fact]
    public void APlatformThatNeverLands_IsAskedThreeTimes_ThenWarned()
    {
        using var warnings = PositionWarnings();
        var h = Mount();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Settle(2000);
        Assert.Equal([(3, true), (3, true), (3, true)], h.Port.Scrolls);
        Assert.Empty(h.Port.Frames); // stopped looking
        Assert.Single(warnings.Warnings);
        Assert.Empty(h.Log);
    }

    [Fact]
    public void ARestBetweenItems_AtTheDeclaredOne_IsAlignedWithoutAReport()
    {
        var h = Mount();
        h.Port.Aligned = false;
        h.Port.Offset = 80;
        h.View.Controller.OnTrigger();
        h.Settle();
        Assert.Empty(h.Log);
        Assert.Equal([(0, true)], h.Port.Scrolls);
    }

    [Fact]
    public void Mount_WritesThePositionClamped_AndLaterDeclarationsNeverWritePosition()
    {
        var h = Mount(items: ["a", "b", "c"], position: 7);
        Assert.Equal(2, h.View.Position);
        var writes = 0;
        h.View.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MauiCarouselView.Position)) writes++; };

        h.SetPosition(0);
        h.Host.Scheduler.Drain();
        h.Settle();
        Assert.Equal([(0, true)], h.Port.Scrolls);
        Assert.Equal(0, writes);

        h.SetPosition(9);
        h.Host.Scheduler.Drain();
        h.Settle();
        Assert.Equal((2, true), h.Port.Scrolls[^1]);

        // An empty list projects nothing.
        var count = h.Port.Scrolls.Count;
        h.SetItems([]);
        h.Host.Scheduler.Drain();
        h.Settle();
        Assert.Equal(count, h.Port.Scrolls.Count);
    }

    [Fact]
    public void IsScrollAnimated_DecidesADeclaredChange_ItemsChangesAlwaysJump()
    {
        var log = new List<string>();
        CarouselViewElement Carousel(int position, bool animated, params string[] items) =>
            CarouselView(items, k => k, k => Label(k), position, p => log.Add($"{p}")) with { IsScrollAnimated = animated };
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Carousel(0, false, Five));
        var view = host.View<ReactorCarouselView>();
        var port = new StubCarouselPort();
        view.Controller.Port = port;
        port.Frame();
        port.Frame();
        port.Frame();

        host.Render(Carousel(2, false, Five));
        host.Render(Carousel(3, true, Five));
        while (port.Frames.Count > 0) port.Frame();
        Assert.Equal([(2, false), (3, true)], port.Scrolls);

        host.Render(Carousel(3, true, ["z", .. Five]));
        Assert.Equal((3, false), port.Scrolls[^1]);
        Assert.Empty(log);
    }

    [Fact]
    public void AnItemsChangesProjection_StillOnItsWayAtTheBarrier_RetriesAsAJump()
    {
        var h = Mount(position: 2);
        h.Port.AutoLand = false;
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        Assert.Equal([(2, false)], h.Port.Scrolls); // the same-turn jump, which hasn't landed
        h.Port.Shown = 0; // MAUI's processing shows the first item meanwhile

        // MAUI's work finishes before the jump's rest; the platform rests short of it: asked again, still a jump.
        h.Port.CompleteBarrier();
        h.Port.AutoLand = true;
        h.Settle();
        Assert.Equal([(2, false), (2, false)], h.Port.Scrolls);
        Assert.Empty(h.Log);
    }

    // ── Items and layout transactions ────────────────────────────────────────

    [Fact]
    public void Barriers_BelongToTheirEpoch()
    {
        var h = Mount(accept: true);
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        h.Settle(); // at rest: the second transaction applies at once
        h.SetItems(["y", "z", .. Five]);
        h.Host.Scheduler.Drain();
        Assert.Equal(2, h.Port.Barriers.Count);
        Assert.Equal(2, h.View.Controller.Publications);
        var scrolls = h.Port.Scrolls.Count; // the two same-turn jumps
        h.Port.Shown = 4; // where the platform happens to show something else

        // A position-only commit waits behind the pending barrier.
        h.SetPosition(1);
        h.Host.Scheduler.Drain();
        Assert.Equal(scrolls, h.Port.Scrolls.Count);

        // The obsolete completion neither projects nor releases.
        h.Port.CompleteBarrier(0);
        h.Settle();
        Assert.Equal(scrolls, h.Port.Scrolls.Count);
        Assert.True(h.View.Controller.BarrierPending);
        Assert.Empty(h.Log);

        // The current one projects the latest declaration, once.
        h.Port.CompleteBarrier(0);
        h.Settle();
        Assert.Equal((1, false), h.Port.Scrolls[^1]);
        Assert.Equal(scrolls + 1, h.Port.Scrolls.Count);
        Assert.Empty(h.Log);
    }

    [Fact]
    public void AnObsoleteCompletion_ReissuesTheCurrentBarrier_WhenNoneIsOutstanding()
    {
        var h = Mount();
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        h.Settle();
        var first = h.Port.Barriers[0];
        h.Port.Barriers.Clear();
        // The second transaction's barrier can't be issued (no native view for a moment).
        h.Port.RefuseBarriers = true;
        h.SetItems(["y", "z", .. Five]);
        h.Host.Scheduler.Drain();
        Assert.Empty(h.Port.Barriers);
        h.Port.RefuseBarriers = false;

        first();
        Assert.Single(h.Port.Barriers); // the current epoch's, reissued
    }

    [Fact]
    public void ADragDuringTheWindow_CancelsTheProjection_AndIsReported()
    {
        var h = Mount(accept: true);
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        var scrolls = h.Port.Scrolls.Count;
        h.Port.Moving = true;
        h.Port.User = true;
        h.Port.Shown = 4;
        h.View.Controller.OnTrigger();
        h.Frames(3);
        h.Port.Moving = false;
        h.Port.User = false;
        h.Port.CompleteBarrier();
        h.Settle();
        Assert.Equal(scrolls, h.Port.Scrolls.Count);
        Assert.Equal(["4"], h.Log);
    }

    [Fact]
    public void ARefCommandDuringTheWindow_IsReported_AMotionlessJumpIsOverwritten()
    {
        // The ref's ScrollTo raises ScrollToRequested (MAUI needs a handler for that).
        var h = Mount(accept: true);
        h.View.Handler = new StubViewHandler();
        h.View.Controller.Port = h.Port;
        h.Settle();
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        h.View.ScrollTo(4, position: ScrollToPosition.Center, animate: false);
        h.Port.Shown = 4;
        h.Port.CompleteBarrier();
        h.Settle();
        Assert.Equal(["4"], h.Log);

        // The documented limitation: a jump with no request in the window is overwritten.
        h.Log.Clear();
        h.SetItems(["y", "z", .. Five]);
        h.Host.Scheduler.Drain();
        h.Port.Shown = 1;
        h.Port.CompleteBarrier();
        h.Settle();
        Assert.Empty(h.Log);
        Assert.Equal((4, false), h.Port.Scrolls[^1]);
        Assert.Equal(4, h.Port.Shown);
    }

    [Fact]
    public void AHandlerReplacement_RetiresTheOldBarrier()
    {
        var h = Mount();
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        var old = h.Port;
        var replacement = new StubCarouselPort { Shown = 1 };
        h.View.Controller.Port = replacement;
        h.Port = replacement; // the harness runs the new view's frames
        h.Settle();
        // The new view starts at MAUI's position: projected, as a jump, not reported.
        Assert.Equal([(0, false)], replacement.Scrolls);
        var (oldScrolls, newScrolls) = (old.Scrolls.Count, replacement.Scrolls.Count);

        // The old view's completion arrives late, the old view showing something else.
        old.Shown = 3;
        old.CompleteBarrier();
        h.Settle();
        Assert.Equal(oldScrolls, old.Scrolls.Count);
        Assert.Equal(newScrolls, replacement.Scrolls.Count);
        Assert.Empty(h.Log);
        Assert.False(h.View.Controller.BarrierPending);
    }

    [Fact]
    public void ItemsAndKeys_SyncByKey_KeepingBoxes()
    {
        var h = Mount();
        var c = h.View.Host.Items[2];
        h.SetItems(["e", "d", "c", "b", "a"]);
        h.Host.Scheduler.Drain();
        Assert.Same(c, h.View.Host.Items[2]);
        Assert.Equal("e,d,c,b,a", string.Join(",", h.View.Host.Items.Select(b => b.Key)));
        h.Settle();
        h.Port.CompleteBarrier();
        h.SetItems(["e", "c"]);
        h.Host.Scheduler.Drain();
        h.Settle();
        Assert.Equal("e,c", string.Join(",", h.View.Host.Items.Select(b => b.Key)));
        Assert.Same(c, h.View.Host.Items[1]);
    }

    [Fact]
    public void ARecycledCell_RendersItsNewItemsState()
    {
        var h = Mount(position: 1);
        var cell = Cells.Bind(h.View.ItemTemplate, h.View.Host.Items[1]);
        Assert.Equal("b *", Cells.Text(cell));
        cell.BindingContext = h.View.Host.Items[3];
        Assert.Equal("d", Cells.Text(cell));
    }

    // ── Review of d7f8d28f: each probe a regression test (spec 904 §5.4's state machine) ──

    private static string Keys(Harness h) => string.Join(",", h.View.Host.Items.Select(b => b.Key));

    [Fact]
    public void H1_AnAccessibilityJump_AfterTheBarrierCompletedAtRest_IsReported()
    {
        var h = Mount(accept: true);
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        h.Settle(); // the same-turn jump's poll rests first
        h.Port.CompleteBarrier(); // then MAUI's work finishes, the declared item shown
        h.Settle();
        var scrolls = h.Port.Scrolls.Count;

        // VoiceOver's scroll-to-visible: a motionless jump, one MAUI event.
        h.Port.Shown = 2;
        h.View.Controller.OnTrigger();
        h.Settle();
        Assert.Equal(["2"], h.Log);
        Assert.Equal(scrolls, h.Port.Scrolls.Count);
        Assert.Equal(2, h.Port.Shown);
    }

    [Fact]
    public void H2_AnAccessibilitySettleInTheBarrierWindow_IsReported()
    {
        var h = Mount(accept: true);
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        var scrolls = h.Port.Scrolls.Count;

        // TalkBack's scroll forward: the platform settles a page, no finger, no scroll of Reactor's.
        h.Port.Moving = true;
        h.Port.Shown = 1;
        h.View.Controller.OnTrigger();
        h.Frames(3);
        h.Port.Moving = false;
        h.Port.CompleteBarrier();
        h.Settle();
        Assert.Equal(["1"], h.Log);
        Assert.Equal(scrolls, h.Port.Scrolls.Count);
        Assert.Equal(1, h.Port.Shown);
    }

    [Fact]
    public void H3_ADragInterruptingAnOwnProjection_WithADeferredItemsChange_IsReportedFirst()
    {
        var h = Mount(accept: true);
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        h.Port.ScrollPending = true;
        h.Port.Moving = true;
        h.View.Controller.OnTrigger();
        h.Frames(2);

        // The user takes it over; meanwhile the app inserts an item.
        h.Port.ScrollPending = false;
        h.Port.User = true;
        h.Port.Shown = 1;
        h.Frames(2);
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        Assert.Equal(0, h.View.Controller.Publications);

        h.Port.Moving = false;
        h.Port.User = false;
        h.Port.AutoLand = true;
        h.Settle();
        // "b" first (index 2 of the app's new items), then the items land.
        Assert.Equal(["2"], h.Log);
        Assert.Equal(1, h.View.Controller.Publications);
        Assert.Equal("z,a,b,c,d,e", Keys(h));
        h.Port.CompleteBarrier();
        h.Settle();
        Assert.Equal(2, h.Port.Shown);
        Assert.Equal(["2"], h.Log);
        Assert.Single(h.Port.Scrolls, s => s == (3, true));
    }

    [Fact]
    public void H4_ItemsArrivingWhileNothingIsLaidOut_ArePublished()
    {
        var h = Mount(items: [], laid: false);
        h.SetItems(Five);
        h.Host.Scheduler.Drain();
        // At once: nothing laid out can't move under a finger.
        Assert.Equal("a,b,c,d,e", Keys(h));
        Assert.Equal(1, h.View.Controller.Publications);
        h.Settle(1000);
        Assert.Empty(h.Log);
    }

    [Fact]
    public void H4_ATransactionDeferredByMotion_AppliesWhenTheViewIsNoLongerLaidOut()
    {
        var h = Mount();
        h.Port.Moving = true;
        h.Port.User = true;
        h.View.Controller.OnTrigger();
        h.Frames(2);
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        Assert.Equal(0, h.View.Controller.Publications);

        // The view leaves (no cells laid out any more): the poll gives up, and the transaction applies.
        h.Port.Laid = false;
        h.Settle(1000);
        Assert.Equal(1, h.View.Controller.Publications);
        Assert.Equal("z,a,b,c,d,e", Keys(h));
    }

    [Fact]
    public void H7_ADragInterruptingAnOwnProjection_IsReported_AndNotProjectedOver()
    {
        var h = Mount(accept: true);
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        h.Port.ScrollPending = true;
        h.Port.Moving = true;
        h.Port.Shown = 1;
        h.View.Controller.OnTrigger();
        h.Frames(2);

        h.Port.ScrollPending = false;
        h.Port.User = true; // the finger takes it
        h.Frames(2);
        h.Port.Moving = false;
        h.Port.User = false;
        h.Settle();
        Assert.Equal(["1"], h.Log);
        Assert.Equal([(3, true)], h.Port.Scrolls);
        Assert.Equal(1, h.Port.Shown);
    }

    [Fact]
    public void M2_AnUnrelatedRenderQueuedBeforeTheReport_DoesNotAnswerIt()
    {
        var h = Mount(accept: true);
        h.Port.Shown = 3;
        h.View.Controller.OnTrigger();
        // An unrelated render is queued before the rest is found and the report posted.
        h.Tick(1);
        while (h.Port.Frames.Count > 0) h.Port.Frame();
        // The unrelated flush runs, then display frames, before the report is delivered.
        h.Host.Scheduler.RunOne();
        for (var i = 0; i < 10; i++) h.Port.Frame();
        Assert.Empty(h.Port.Scrolls);
        h.Host.Scheduler.Drain();
        h.Settle();
        Assert.Equal(["3"], h.Log);
        Assert.Empty(h.Port.Scrolls); // no bounce back to the old declaration
        Assert.Equal(3, h.Port.Shown);
    }

    [Fact]
    public void M3_ItemsPublishedBeforeThePort_AreProjectedNotReported()
    {
        var h = Mount(position: 2, port: false);
        h.SetItems(["z", .. Five]);
        h.SetPosition(3);
        h.Host.Scheduler.Drain();

        // The platform view arrives showing MAUI's stale position.
        h.Port.Shown = 0;
        h.View.Controller.Port = h.Port;
        h.Settle();
        Assert.Empty(h.Log);
        Assert.Equal([(3, false)], h.Port.Scrolls);
    }

    [Fact]
    public void M4_AfterGivingUp_ATriggerScrollsNothing_UntilANewDeclaration()
    {
        using var warnings = PositionWarnings();
        var h = Mount();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Settle(2000);
        Assert.Equal(3, h.Port.Scrolls.Count);

        h.View.Controller.OnTrigger(); // a MAUI event at the same rest
        h.Settle(2000);
        Assert.Equal(3, h.Port.Scrolls.Count);
        Assert.Single(warnings.Warnings);
        Assert.Empty(h.Log);

        h.Port.AutoLand = true;
        h.SetPosition(4);
        h.Settle();
        Assert.Equal((4, true), h.Port.Scrolls[^1]);

        // A new declaration cleared the give-up: the first one is projected again when declared again.
        h.SetPosition(3);
        h.Settle();
        Assert.Equal((3, true), h.Port.Scrolls[^1]);
        Assert.Equal(3, h.Port.Shown);
    }

    [Fact]
    public void M5_AProjectionThatHasntStartedMoving_IsNotTakenForARest()
    {
        var h = Mount();
        h.Port.AutoLand = false;
        h.Port.ScrollPending = true; // the platform says its scroll is on its way; nothing moves yet
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        h.Frames(30); // a quarter second at 120 Hz
        Assert.Single(h.Port.Scrolls);

        h.Port.ScrollPending = false;
        h.Port.Shown = 3;
        h.Settle();
        Assert.Single(h.Port.Scrolls);
        Assert.Empty(h.Log);
    }

    [Fact]
    public void M6_AnOwnProjectionsScrollToRequested_IsNotInput()
    {
        var h = Mount();
        h.View.Handler = new StubViewHandler();
        h.View.Controller.Port = h.Port;
        h.Port.RaiseOn = h.View; // Android's port scrolls through MAUI's ScrollTo
        h.Settle();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        // It stops short at 2: Reactor's own scroll (asked again), not a ref command to report.
        h.Port.Shown = 2;
        h.Port.AutoLand = true;
        h.Settle();
        Assert.Empty(h.Log);
        Assert.Equal([(3, true), (3, true)], h.Port.Scrolls);
    }

    [Fact]
    public void M6_ARefScrollTo_CancelsAnOwnProjectionInFlight()
    {
        var h = Mount(accept: true);
        h.View.Handler = new StubViewHandler();
        h.View.Controller.Port = h.Port;
        h.Settle();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        h.Port.ScrollPending = true;
        h.Port.Moving = true;
        h.View.Controller.OnTrigger();
        h.Frames(2);

        // The app's ref scrolls to 1 while Reactor's projection animates.
        h.View.ScrollTo(1, position: ScrollToPosition.Center, animate: true);
        h.Port.ScrollPending = false;
        h.Port.Moving = false;
        h.Port.Shown = 1;
        h.Settle();
        Assert.Equal(["1"], h.Log);
        Assert.Equal([(3, true)], h.Port.Scrolls);
    }

    [Fact]
    public void V1_ARefCommandBackToTheLastRest_DuringAProjection_IsReported()
    {
        // Verification round 1, V1(a): the frame after Reactor's projection to 3 starts, the app's ref asks for the item still
        // shown (0, the last verified rest). It rests there: the app's command, reported once, not projected over.
        var h = Mount(accept: true);
        h.View.Handler = new StubViewHandler();
        h.View.Controller.Port = h.Port;
        h.Settle();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        h.Port.ScrollPending = true;
        h.Port.Moving = true;
        h.View.Controller.OnTrigger();
        h.Frames(1);

        h.View.ScrollTo(0, position: ScrollToPosition.Center, animate: true);
        h.Port.ScrollPending = false;
        h.Port.Moving = false;
        h.Port.Shown = 0;
        h.Settle();
        Assert.Equal(["0"], h.Log);
        Assert.Equal([(3, true)], h.Port.Scrolls);
    }

    [Theory]
    [InlineData(2, new string[0])]
    [InlineData(3, new[] { "3" })]
    public void W5_ARefCommandWithATransactionWaiting_IsReportedOnlyOffTheDeclaredItem(int to, string[] expected)
    {
        // Verification round 2, W5: a ref command to the item already shown (the declared one) while an items change waits for
        // the rest isn't a change of position; to another item it is (the positive control, 3).
        var h = Mount(position: 2, accept: true);
        h.View.Handler = new StubViewHandler();
        h.View.Controller.Port = h.Port;
        h.Settle();
        h.Port.Shown = 2;
        h.Port.Moving = true;
        h.View.Controller.OnTrigger();
        h.Frames(1);
        h.SetItems([.. Five, "f"]);
        h.Host.Scheduler.Drain();
        Assert.True(h.View.Controller.TransactionPending);

        h.View.ScrollTo(to, position: ScrollToPosition.Center, animate: true);
        h.Port.Moving = false;
        h.Port.Shown = to;
        h.Settle();
        Assert.Equal(expected, h.Log);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AB35_AListPlacedAgain_ItsFirstRest_IsProjectedNotReported(bool placedAgain)
    {
        // Gate 49065940297 (Reload [controls]): a list loaded again was placed again, its jumps didn't converge, and the
        // watchdog's expiry revealed item 2 for the declared 3; the controller, at rest on 3 before, took 2 for a move and
        // reported it. The port's re-placement makes that rest the placement's, as a new port's first is.
        var h = Mount(position: 3, accept: true);
        h.View.Handler = new StubViewHandler();
        h.View.Controller.Port = h.Port;
        h.Port.Shown = 3;
        h.Settle();
        Assert.Empty(h.Log);
        var scrolls = h.Port.Scrolls.Count;
        if (placedAgain) h.View.Controller.PlacedAgain();
        h.Port.Shown = 2;
        h.View.Controller.OnTrigger();
        h.Settle();
        if (placedAgain)
        {
            Assert.Empty(h.Log);
            Assert.Contains(h.Port.Scrolls.Skip(scrolls), s => s.Index == 3);
        }
        else Assert.Equal(["2"], h.Log); // positive control: without it the rest is a move, reported
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Z1_AHeldCommandRunAfterAPlacementAgain_IsReported_EvenAsAJump(bool stated)
    {
        // Verification round 4, Z1: a ref command made while the list was out of the tree is held; the list is placed again
        // (PlacedAgain clears the input) and then the held command runs as a jump: no moving frame comes. Stated by the port, it
        // is input: reported. Not stated, the rest is taken for the placement's and projected over (positive control).
        var h = Mount(position: 3, accept: true);
        h.View.Handler = new StubViewHandler();
        h.View.Controller.Port = h.Port;
        h.Port.Shown = 3;
        h.Settle();
        h.View.Controller.OnScrollToRequested(1, animate: false); // the command, held by the port
        h.Settle();                                               // a rest at 3 consumes its input while held
        h.View.Controller.PlacedAgain();
        if (stated) h.View.Controller.HeldCommandRuns();
        h.Port.Shown = 1;                                         // the held jump lands: no moving frame
        h.View.Controller.OnTrigger();
        h.Settle();
        if (stated) Assert.Equal(["1"], h.Log);
        else
        {
            Assert.Empty(h.Log);
            Assert.Equal(3, h.Port.Scrolls[^1].Index);
        }
    }

    [Fact]
    public void M7_AnAcceptedRestBetweenPages_IsAligned()
    {
        var h = Mount(accept: true);
        h.Port.User = true;
        h.Port.Moving = true;
        h.Port.Shown = 2;
        h.Port.Aligned = false;
        h.Port.Offset = 40;
        h.View.Controller.OnTrigger();
        h.Frames(3);
        h.Port.User = false;
        h.Port.Moving = false;
        h.Settle();
        Assert.Equal(["2"], h.Log);
        Assert.Equal([(2, true)], h.Port.Scrolls);
        Assert.True(h.Port.Aligned);
    }

    [Fact]
    public void L1_ARefusalAfterAnItemsChange_AnimatesBack()
    {
        var h = Mount();
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        h.Settle();

        // A drag starts just as MAUI's work finishes: the completion sees it moving.
        h.Port.User = true;
        h.Port.Moving = true;
        h.Port.CompleteBarrier();
        h.Port.Shown = 2;
        h.View.Controller.OnTrigger();
        h.Frames(3);
        h.Port.User = false;
        h.Port.Moving = false;
        h.Settle(); // refused: back to the declaration, animated (it isn't the items change's projection)
        Assert.Equal(["2"], h.Log);
        Assert.Equal((0, true), h.Port.Scrolls[^1]);
    }

    [Fact]
    public void ASupersededProjection_StoppingShortOfItsOldTarget_ProjectsTheNewest()
    {
        var h = Mount(accept: true);
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        h.Port.ScrollPending = true;
        h.Port.Moving = true;
        h.View.Controller.OnTrigger();
        h.Frames(2);
        h.SetPosition(4);
        h.Host.Scheduler.Drain();

        // It stops at 2, short of the old target: the newest declaration is projected, the old one isn't retried.
        h.Port.ScrollPending = false;
        h.Port.Moving = false;
        h.Port.Shown = 2;
        h.Port.AutoLand = true;
        h.Settle();
        Assert.Equal([(3, true), (4, true)], h.Port.Scrolls);
        Assert.Empty(h.Log);
    }

    [Fact]
    public void AMoveToTheDeclaredIndexOfTheNewItems_DuringAHold_IsStillReported()
    {
        var h = Mount(accept: true);
        h.Port.Moving = true;
        h.Port.User = true;
        h.View.Controller.OnTrigger();
        h.Frames(2);
        // During the hold the app inserts "z" and declares index 1 ("a"); the finger rests on "b",
        // published index 1 too: the same number, another item.
        h.SetItems(["z", .. Five]);
        h.SetPosition(1);
        h.Host.Scheduler.Drain();
        h.Port.Shown = 1;
        h.Port.Moving = false;
        h.Port.User = false;
        h.Settle();
        Assert.Equal(["2"], h.Log); // "b" in the app's items
    }

    [Fact]
    public void AJumpWithoutAnEvent_IsVerifiedBeforeADeclaredChangeIsProjected()
    {
        var h = Mount();
        // The platform shows 2 and raised nothing; then the app declares 3.
        h.Port.Shown = 2;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        Assert.Empty(h.Port.Scrolls); // not projected over an unverified change
        h.Settle();
        Assert.Equal(["2"], h.Log);
    }

    [Fact]
    public void ADeclaredChangeAfterAnItemsChange_Animates()
    {
        var h = Mount();
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        h.Settle();
        h.Port.CompleteBarrier(); // MAUI done, the declared item shown: no projection needed
        h.Settle();
        h.SetPosition(3);
        h.Settle();
        Assert.Equal((3, true), h.Port.Scrolls[^1]);
    }

    [Fact]
    public void AnObsoleteCompletionAfterTheCurrent_ReopensNothing()
    {
        var h = Mount();
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        h.Settle();
        h.SetItems(["y", "z", .. Five]);
        h.Host.Scheduler.Drain();
        h.Settle();
        Assert.Equal(2, h.Port.Barriers.Count);
        h.Port.CompleteBarrier(1); // the current epoch's, first
        h.Port.CompleteBarrier(0); // then the obsolete one, late
        h.Settle();
        Assert.Empty(h.Port.Barriers);
        Assert.False(h.View.Controller.BarrierPending);
        Assert.Equal(2, h.View.Controller.BarriersIssued);
    }

    [Fact]
    public void AnOwnJumpRestingShortInsideTheWindow_WaitsForTheCompletion()
    {
        var h = Mount(position: 2);
        h.Port.AutoLand = false;
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        h.Port.Shown = 0; // MAUI's processing shows the first item
        h.Settle(); // the jump's rest, inside the window
        Assert.Single(h.Port.Scrolls); // no retry while MAUI's work is pending

        h.Port.AutoLand = true;
        h.Port.CompleteBarrier();
        h.Settle();
        Assert.Equal([(2, false), (2, false)], h.Port.Scrolls);
        Assert.Empty(h.Log);
    }

    [Fact]
    public void AnInputRestInsideTheWindow_IsReportedAtTheCompletion()
    {
        var h = Mount(accept: true);
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        h.Port.Moving = true;
        h.Port.User = true;
        h.Port.Shown = 3;
        h.View.Controller.OnTrigger();
        h.Frames(3);
        h.Port.Moving = false;
        h.Port.User = false;
        h.Settle(); // the drag rests while MAUI's work is still pending
        Assert.Empty(h.Log);

        var scrolls = h.Port.Scrolls.Count;
        h.Port.CompleteBarrier();
        h.Settle();
        Assert.Equal(["3"], h.Log); // "c" in the app's items
        Assert.Equal(scrolls, h.Port.Scrolls.Count);
        Assert.Equal(3, h.Port.Shown);
    }

    [Fact]
    public void AMotionlessJumpInTheWindow_AfterTheJumpRested_IsOverwritten()
    {
        var h = Mount(accept: true);
        h.SetItems(["z", .. Five]);
        h.SetPosition(4);
        h.Host.Scheduler.Drain();
        h.Settle(); // the same-turn jump to 4 rests inside the window
        // The documented limitation: a jump without motion in the window can't be told from MAUI's processing.
        h.Port.Shown = 1;
        h.Port.CompleteBarrier();
        h.Settle();
        Assert.Empty(h.Log);
        Assert.Equal((4, false), h.Port.Scrolls[^1]);
        Assert.Equal(4, h.Port.Shown);
    }

    [Fact]
    public void ADeclaredChangeWhileAFingerMovesIt_BeforeAnyEvent_WritesNothing()
    {
        var h = Mount();
        h.Port.Moving = true;
        h.Port.User = true;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        Assert.Empty(h.Port.Scrolls);

        h.Port.Shown = 1;
        h.Port.Moving = false;
        h.Port.User = false;
        h.Settle();
        Assert.Equal(["1"], h.Log); // the drag's rest, then (refused) the declaration
        Assert.Equal([(3, true)], h.Port.Scrolls);
    }

    [Fact]
    public void AHandlerReplacement_ProjectsTheDeclaration_AsAJump_NotReported()
    {
        var h = Mount(position: 1);
        // The new view shows MAUI's position (2), and its first jump stops short.
        var replacement = new StubCarouselPort { Shown = 2, AutoLand = false };
        h.View.Controller.Port = replacement;
        h.Port = replacement;
        while (replacement.Scrolls.Count == 0 && replacement.Frames.Count > 0) replacement.Frame();
        replacement.AutoLand = true;
        h.Settle();
        Assert.Empty(h.Log);
        Assert.Equal([(1, false), (1, false)], replacement.Scrolls); // the retry jumps too
        Assert.Equal(1, replacement.Shown);
    }

    [Fact]
    public void APlatformThatLandsButNeverAligns_IsAskedThreeTimes_ThenWarned()
    {
        using var warnings = PositionWarnings();
        var h = Mount();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        h.Port.Shown = 3;
        h.Port.Aligned = false;
        h.Port.Offset = 30;
        h.Settle(2000);
        Assert.Equal(3, h.Port.Scrolls.Count);
        Assert.Single(warnings.Warnings);
        Assert.Empty(h.Log);
    }

    // ── Verification round on cac03cbd ──

    [Fact]
    public void V1_AfterGivingUp_AWorkingReplacementView_ProjectsTheDeclaration()
    {
        using var warnings = PositionWarnings();
        var h = Mount();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Settle(2000);
        Assert.Equal(3, h.Port.Scrolls.Count); // the old view never landed: given up

        var replacement = new StubCarouselPort { Shown = 0 };
        h.View.Controller.Port = replacement;
        h.Port = replacement;
        h.Settle();
        Assert.Equal([(3, false)], replacement.Scrolls);
        Assert.Empty(h.Log);
    }

    [Fact]
    public void V2_TheAnswer_WaitsForARefScrollWithoutMotionFlagsToRest()
    {
        var h = Mount(accept: true);
        h.View.Handler = new StubViewHandler();
        h.View.Controller.Port = h.Port;
        h.Settle();
        h.Port.Shown = 1;
        h.View.Controller.OnTrigger();
        while (h.Port.Frames.Count > 0) h.Port.Frame(); // rested on 1: the report is posted, not yet run

        // A ref's animated ScrollTo starts: no motion flag, only the offset moving.
        h.View.ScrollTo(3, position: ScrollToPosition.Center, animate: true);
        h.Port.Aligned = false;
        h.Port.Offset = 10;
        h.Port.Frame();
        h.Port.Offset = 30;
        h.Host.Scheduler.Drain(); // the accepting answer
        Assert.Empty(h.Port.Scrolls); // nothing projected into the ref's animation

        h.Port.Shown = 3;
        h.Port.Offset = 0;
        h.Port.Aligned = true;
        h.Settle();
        Assert.Equal(["1", "3"], h.Log);
        Assert.Empty(h.Port.Scrolls);
    }

    [Fact]
    public void V2_InputWhileTheReportIsOut_IsKept_AcrossANewView()
    {
        var h = Mount(); // refuses
        h.Port.Shown = 1;
        h.View.Controller.OnTrigger();
        while (h.Port.Frames.Count > 0) h.Port.Frame(); // the report of 1 is out

        // A new platform view arrives (its rest unknown), then the user drags it to 2 before the answer.
        var replacement = new StubCarouselPort { Shown = 1 };
        h.View.Controller.Port = replacement;
        h.Port = replacement;
        replacement.User = true;
        replacement.Moving = true;
        replacement.Shown = 2;
        replacement.Frame();
        replacement.User = false;
        replacement.Moving = false;
        h.Settle();
        Assert.Equal(["1", "2"], h.Log); // the drag is reported, not overwritten by the refusal
    }

    [Fact]
    public void V3_GivingUp_StillAppliesADeferredTransaction()
    {
        var h = Mount();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        h.Port.ScrollPending = true;
        h.Port.Moving = true;
        h.View.Controller.OnTrigger();
        h.Frames(2);
        h.SetItems(["z", .. Five]); // queued while the projection runs
        h.Host.Scheduler.Drain();
        h.Port.ScrollPending = false;
        h.Port.Moving = false;
        h.Settle(2000); // three attempts that never land, then the give-up
        Assert.False(h.View.Controller.TransactionPending);
        Assert.Equal(1, h.View.Controller.Publications);
        Assert.Equal("z,a,b,c,d,e", Keys(h));
    }

    [Fact]
    public void V3_ARefusedMoveAfterGivingUp_IsRestored()
    {
        var h = Mount();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Settle(2000);
        Assert.Equal(3, h.Port.Scrolls.Count); // given up on 3

        // The user swipes to 1; the app refuses: back to the declaration, once.
        h.Port.AutoLand = true;
        h.Port.User = true;
        h.Port.Moving = true;
        h.Port.Shown = 1;
        h.View.Controller.OnTrigger();
        h.Frames(3);
        h.Port.User = false;
        h.Port.Moving = false;
        h.Settle();
        Assert.Equal(["1"], h.Log);
        Assert.Equal(4, h.Port.Scrolls.Count);
        Assert.Equal((3, true), h.Port.Scrolls[^1]);
        Assert.Equal(3, h.Port.Shown);
    }

    [Fact]
    public void V3_ARefusedMotionlessJumpAfterGivingUp_IsRestored()
    {
        var h = Mount();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Settle(2000);
        Assert.Equal(3, h.Port.Scrolls.Count); // given up on 3

        // VoiceOver's scroll-to-visible: a jump to 1 with no motion flag; the app refuses.
        h.Port.AutoLand = true;
        h.Port.Shown = 1;
        h.View.Controller.OnTrigger();
        h.Settle();
        Assert.Equal(["1"], h.Log);
        Assert.Equal((3, true), h.Port.Scrolls[^1]);
        Assert.Equal(3, h.Port.Shown);
    }

    [Fact]
    public void V3_AUserMoveOntoTheGivenUpItem_IsAligned()
    {
        var h = Mount();
        h.Port.AutoLand = false;
        h.SetPosition(3);
        h.Settle(2000);
        Assert.Equal(3, h.Port.Scrolls.Count); // given up on 3

        // The user drags it onto 3 themselves, between pages: no report (it's the declaration), aligned.
        h.Port.AutoLand = true;
        h.Port.User = true;
        h.Port.Moving = true;
        h.Port.Shown = 3;
        h.Port.Aligned = false;
        h.Port.Offset = 40;
        h.View.Controller.OnTrigger();
        h.Frames(3);
        h.Port.User = false;
        h.Port.Moving = false;
        h.Settle();
        Assert.Empty(h.Log);
        Assert.Equal((3, true), h.Port.Scrolls[^1]);
        Assert.True(h.Port.Aligned);
    }

    [Fact]
    public void V4_InputInAWindow_SurvivesASecondTransaction_AndIsReportedFirst()
    {
        var h = Mount(accept: true);
        h.SetItems(["z", .. Five]);
        h.Host.Scheduler.Drain();
        h.Settle(); // the first window's jump rests
        h.Port.User = true;
        h.Port.Moving = true;
        h.Port.Shown = 2;
        h.View.Controller.OnTrigger();
        h.Frames(3);
        h.Port.User = false;
        h.Port.Moving = false;
        h.Settle(); // the drag rests on "b", inside window 1

        h.SetItems(["y", "z", .. Five]); // a second insertion before completion 1
        h.Host.Scheduler.Drain();
        h.Settle();
        for (var i = 0; i < 5 && h.Port.Barriers.Count > 0; i++)
        {
            h.Port.CompleteBarrier();
            h.Settle();
        }
        Assert.Equal(["3"], h.Log); // "b" in the app's latest items
        Assert.Equal("y,z,a,b,c,d,e", Keys(h));
        Assert.Equal(3, h.Port.Shown);
    }

    [Fact]
    public void V5_APortPendingForever_DoesNotKeepThePollGoing()
    {
        var h = Mount();
        var ticks = 0L;
        h.View.Controller.Ticks = () => ticks += global::System.Diagnostics.Stopwatch.Frequency / 10; // 100 ms per reading
        h.Port.AutoLand = false;
        h.Port.ScrollPending = true; // never turns false
        h.SetPosition(3);
        h.Host.Scheduler.Drain();
        for (var i = 0; i < 5000 && h.Port.Frames.Count > 0; i++)
        {
            h.Port.Frame();
            h.Host.Scheduler.Drain();
        }
        Assert.False(h.View.Controller.Polling);
        Assert.Equal(CarouselPositionController.MaxScrolls, h.Port.Scrolls.Count);
    }

    [Fact]
    public void WCP10_WithoutAPort_PositionIsWrittenAtMount_AndNothingIsReported()
    {
        // Spec 908 WCP10: the fallback retired. Where no platform exists (this target) the controller has no port.
        var log = new List<string>();
        CarouselViewElement Carousel(int position) => CarouselView(Five, k => k, k => Label(k), position, p => log.Add($"{p}"));
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Carousel(1));
        var view = host.View<ReactorCarouselView>();
        Assert.Null(view.Controller.Port);
        Assert.Equal(1, view.Position); // written at mount

        view.Position = 4; // a PositionChanged outside the echo scope: a signal, never a value (rule 4)
        host.Scheduler.Drain();
        Assert.Empty(log);

        host.Render(Carousel(3));
        host.Scheduler.Drain();
        Assert.Empty(log);
        Assert.Equal(4, view.Position); // nothing written after mount without a port
    }
}

/// <summary>Spec 904 §5.5: the indicator's controlled position is clamped to its count.</summary>
public class IndicatorViewTests
{
    [Fact]
    public void ThePosition_IsClampedToTheCount()
    {
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(IndicatorView(3, 9));
        var view = host.View<Microsoft.Maui.Controls.IndicatorView>();
        Assert.Equal((3, 2), (view.Count, view.Position));
        host.Render(IndicatorView(0, 2));
        Assert.Equal((0, 0), (view.Count, view.Position));
        host.Render(IndicatorView(5, -1));
        Assert.Equal(0, view.Position);
    }
}
