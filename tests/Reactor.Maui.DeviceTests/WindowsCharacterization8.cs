using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
using MauiCarouselView = Microsoft.Maui.Controls.CarouselView;
#if WINDOWS
using W = Microsoft.UI.Xaml;
using WC = Microsoft.UI.Xaml.Controls;
#endif

namespace Reactor.Maui.DeviceTests;

// 4g-3 after PR #35's review: W73, the first swipe forward after Loop is turned on at runtime (WCP-R1), with plain MAUI's
// same toggle; W74, the ShownGeometry text oracle's misses at looping offsets; W75, the nested CurrentItem command, repeated.
// On demand.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> WindowsCharacterization8Fixtures() =>
    [
        new("Characterize_Win_W73_LoopOnSwipe_Reactor", WinR4Reactor, 600, OnDemand: true),
        new("Characterize_Win_W73_LoopOnSwipe_PlainMaui", WinR4Plain, 600, OnDemand: true),
        new("Characterize_Win_W74_ShownGeometryLoop", WinS1Geometry, 900, OnDemand: true),
        new("Characterize_Win_W75_NestedCurrentItem", WinQ1NestedCurrentItem, 900, OnDemand: true),
        new("Characterize_Win_W76_LoopSwipeDelivery", WinLoopSwipeDelivery, 900, OnDemand: true),
        new("Characterize_Win_W77_PeekSwipeCarry", WinPeekSwipeCarry, 900, OnDemand: true),
    ];

#if !WINDOWS
    private static Task WinR4Reactor(FixtureContext c) => WinOnly();
    private static Task WinR4Plain(FixtureContext c) => WinOnly();
    private static Task WinS1Geometry(FixtureContext c) => WinOnly();
    private static Task WinQ1NestedCurrentItem(FixtureContext c) => WinOnly();
    private static Task WinLoopSwipeDelivery(FixtureContext c) => WinOnly();
    private static Task WinPeekSwipeCarry(FixtureContext c) => WinOnly();
#else
    // The swipe, measured: the furthest offset the manipulation reached, and the scroller's extent at its start.
    private static async Task<string> R4Swipe(FixtureContext c, MauiCarouselView view, Func<string> shown)
    {
        var sv = CarouselPlatform.Scroller(view);
        var start = sv.HorizontalOffset;
        var max = start;
        var atStart = $"offset {start:0.#}, extent {sv.ExtentWidth:0.#}, scrollable {sv.ScrollableWidth:0.#}";
        EventHandler<WC.ScrollViewerViewChangingEventArgs> changing = (_, e) => max = Math.Max(max, e.NextView.HorizontalOffset);
        sv.ViewChanging += changing;
        try
        {
            await CarouselPlatform.Drag(view, new Drag(-240, 400, 200), _ => { }, null);
            await c.Settle(900);
        }
        finally
        {
            sv.ViewChanging -= changing;
        }
        return $"before the swipe {atStart}; travelled {max - start:0.#} (max {max:0.#}); rests at {sv.HorizontalOffset:0.#} (scrollable {sv.ScrollableWidth:0.#}); shown {shown()}";
    }

    // ── W73, Reactor: Loop turned on at runtime, then a swipe forward from the last item ──────────────────────────────

    private static async Task WinR4Reactor(FixtureContext c)
    {
        CarouselPlacementSeams.Trace = true;
        var registry = MauiHandlers.CreateRegistry();
        var bounced = new Dictionary<string, int>();
        var runs = new Dictionary<string, int>();
        // "settled": the fixture's own timing (a verified rest, then the swipe); "immediate": the swipe one frame after
        // the re-render; "late": a second after the rest.
        foreach (var timing in new[] { "immediate", "settled", "immediate", "settled", "immediate", "settled", "immediate", "settled", "late", "late" })
        {
            var state = new CarouselState { Accept = true };
            Action<bool> setLoop = null!;
            c.Show(Component<LayoutCarouselApp, LayoutProps>(new(state, (l, _) => setLoop = l)), registry);
            var view = (ReactorCarouselView)await Loaded<IView>(c, "carousel");
            await c.WaitFor(() => view.Controller.Port?.Sample() is not null, "the carousel to show", 10000);
            await CarouselSettled(c, view);
            setLoop(true);
            await c.Drain();
            // "immediate": the first frame the list can be touched (placed again after the rebuild, WCP-R1: isolated until then).
            if (timing == "immediate") await c.WaitFor(() => WinPortOf(view) is { Ready: true, Placing: false }, "the list shown again", 5000);
            else await CarouselSettled(c, view);
            if (timing == "late") await c.Settle(1000);
            var list = (WC.ListViewBase)view.Handler!.PlatformView!;
            var swipe = await R4Swipe(c, view, () => ShownKey(view));
            await CarouselSettled(c, view);
            var ok = ShownKey(view) == "p0";
            runs[timing] = runs.GetValueOrDefault(timing) + 1;
            if (!ok) bounced[timing] = bounced.GetValueOrDefault(timing) + 1;
            WNote("W73", $"Reactor, {timing}: items {list.Items.Count}, raw {WinPortOf(view).ShownRaw}; {swipe}; reports [{string.Join(",", state.Reports)}]; {(ok ? "ok" : "BOUNCED")}; trace {WinTrace(view, 24)}");
            c.Unmount();
        }
        WNote("W73", $"Reactor: bounced {string.Join(", ", runs.Select(r => $"{r.Key} {bounced.GetValueOrDefault(r.Key)}/{r.Value}"))}");
    }

    // ── W73, plain MAUI: MAUI's own Loop mapping at runtime (no Reactor), then the same swipe ─────────────────────────

    private static async Task WinR4Plain(FixtureContext c)
    {
        var bounced = new Dictionary<string, int>();
        var runs = new Dictionary<string, int>();
        // How the list reaches the last item after MAUI's rebuild: MAUI's own Position (its ScrollTo), WinUI's ChangeView
        // to item 4 (Reactor's jump), or nothing (MAUI's rest after its own rebuild; swiped from there).
        foreach (var how in new[] { "position", "changeview", "position", "changeview", "position", "changeview", "none", "none" })
        {
            c.Unmount();
            var view = new MauiCarouselView { ItemsSource = WPages };
            WinShape(view, false, 0, 0);
            view.Position = 4;
            c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = "W73 plain" }, view } });
            await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true } && WinUITree.Walk((W.DependencyObject)view.Handler.PlatformView).OfType<WC.ScrollViewer>().Any(), "the carousel to load", 10000);
            await c.Settle(800);
            var list = (WC.ListViewBase)view.Handler!.PlatformView!;
            var sv = CarouselPlatform.Scroller(view);
            var before = $"items {list.Items.Count}, offset {sv.HorizontalOffset:0.#}, Position {view.Position}";
            view.Loop = true;
            await c.Settle(400);
            var after = $"items {list.Items.Count}, offset {sv.HorizontalOffset:0.#}, extent {sv.ExtentWidth:0.#}, Position {view.Position}, centred {CarouselPlatform.Centered(view)}";
            switch (how)
            {
                case "position":
                    view.Position = 3;
                    await c.Settle(600);
                    view.Position = 4;
                    break;
                case "changeview":
                    sv.ChangeView(4 * sv.ViewportWidth, null, null, true);
                    break;
            }
            await c.Settle(600);
            var at = CarouselPlatform.Centered(view).Replace(" *", "", StringComparison.Ordinal);
            var target = at switch { "p4" => "p0", "p0" => "p1", "p1" => "p2", "p2" => "p3", _ => "p4" };
            var swipe = await R4Swipe(c, view, () => CarouselPlatform.Centered(view));
            var ok = CarouselPlatform.Centered(view).Replace(" *", "", StringComparison.Ordinal) == target;
            runs[how] = runs.GetValueOrDefault(how) + 1;
            if (!ok) bounced[how] = bounced.GetValueOrDefault(how) + 1;
            WNote("W73", $"plain MAUI, {how}: before Loop {before}; after Loop {after}; at {at} before the swipe; {swipe}; expected {target}: {(ok ? "ok" : "BOUNCED")}");
        }
        c.Unmount();
        WNote("W73", $"plain MAUI: bounced {string.Join(", ", runs.Select(r => $"{r.Key} {bounced.GetValueOrDefault(r.Key)}/{r.Value}"))}");
    }

    // ── W74: the shown item against the platform's centred text, looping, many projections ───────────────────────────

    private static async Task WinS1Geometry(FixtureContext c)
    {
        var registry = MauiHandlers.CreateRegistry();
        var misses = 0;
        var steps = 0;
        for (var r = 1; r <= 5; r++)
        {
            var (view, state) = await ShowCarouselApp(c, registry, loop: true, spacing: 8);
            foreach (var target in new[] { 2, 4, 0, 1, 3, 0, 4, 1, 2, 0 })
            {
                state.SetPosition(target);
                await c.Drain();
                await CarouselSettled(c, view);
                steps++;
                var centred = CarouselPlatform.Centered(view).Replace(" *", "", StringComparison.Ordinal);
                if (centred == Pages[target] && ShownKey(view) == Pages[target]) continue;
                misses++;
                var sv = CarouselPlatform.Scroller(view);
                WNote("W74", $"run {r}, declared {target}: shown {ShownKey(view)}, centred text {centred}, offset {sv.HorizontalOffset:0.#}, extent {sv.ExtentWidth:0.#}: {CarouselPlatform.CellsInView(view)}; trace {WinTrace(view, 12)}");
                await c.Settle(1000);
                WNote("W74", $"run {r}, a second later: shown {ShownKey(view)}, centred text {CarouselPlatform.Centered(view)}: {CarouselPlatform.CellsInView(view)}");
            }
            c.Unmount();
        }
        WNote("W74", $"misses {misses} of {steps} steps");
    }

    // ── W75: CurrentItem = p4 written by a CurrentItemChanged handler nested in MAUI's mapping, repeated ──────────────

    private static async Task WinQ1NestedCurrentItem(FixtureContext c)
    {
        var lost = 0;
        var runs = 0;
        foreach (var renderer in Renderers)
        {
            for (var r = 1; r <= 10; r++)
            {
                CarouselPlacementSeams.Trace = true;
                var (view, state) = await ShowCarouselApp(c, renderer.Create(), true);
                view.Owners.Trace = [];
                var once = false;
                view.CurrentItemChanged += (_, _) =>
                {
                    if (once || view.Controller.Motion == CarouselMotion.OwnProjecting || view.CurrentItem is ItemBox { Key: "p4" }) return;
                    once = true;
                    view.CurrentItem = view.Host.Items[4];
                };
                WinForeignScroll(view);
                await CarouselSettled(c, view);
                await c.Settle(300);
                await CarouselSettled(c, view);
                runs++;
                var ok = string.Join(",", state.Reports) == "4" && ShownKey(view) == "p4";
                if (!ok) lost++;
                WNote("W75", $"{renderer.Name} r{r}: ran {once}, reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}, app commands {view.Controller.AppCommands}; {(ok ? "ok" : "LOST")}; owners {WinOwnersTrace(view)}; trace {WinTrace(view, 24)}");
                c.Unmount();
            }
        }
        WNote("W75", $"lost {lost} of {runs}");
    }

    // ── W76 (verification round 3, Y4): a swipe's delivery on a looping carousel, plain MAUI against Reactor ─────────────

    // One swipe forward, witnessed by the scroll viewer's own manipulation: whether DirectManipulation started, and the
    // furthest its ViewChanging carried the content (re-anchors excluded); then whether the item shown moved on.
    private static async Task<(bool Manipulated, double Carried, bool Moved, string Line)> W76Swipe(FixtureContext c, MauiCarouselView view, Func<string> shown)
    {
        var sv = CarouselPlatform.Scroller(view);
        var before = sv.HorizontalOffset;
        var from = shown();
        var manipulated = false;
        var carried = 0.0;
        EventHandler<object> started = (_, _) => manipulated = true;
        EventHandler<WC.ScrollViewerViewChangingEventArgs> changing = (_, e) =>
        {
            var d = Math.Abs(e.NextView.HorizontalOffset - before);
            if (d <= 5 * sv.ViewportWidth) carried = Math.Max(carried, d);
        };
        sv.DirectManipulationStarted += started;
        sv.ViewChanging += changing;
        try
        {
            await CarouselPlatform.Drag(view, new Drag(-240, 400, 200), _ => { }, null);
            await c.Settle(1200);
        }
        finally
        {
            sv.DirectManipulationStarted -= started;
            sv.ViewChanging -= changing;
        }
        var to = shown();
        return (manipulated, carried, to != from, $"offset {before:0.#}: {from} -> {to}, manipulation {manipulated}, carried {carried:0}");
    }

    private static async Task WinLoopSwipeDelivery(FixtureContext c)
    {
        const int swipes = 20;
        var summary = new List<string>();
        // Plain MAUI: a looping carousel created at item 4 (where MAUI's initial position puts it), then moved to Reactor's
        // ~9.8e7 DIP offsets (a jump to the same item there).
        foreach (var arm in new[] { "as created", "at Reactor's offsets" })
        {
            var view = new MauiCarouselView { ItemsSource = WPages };
            WinShape(view, true, 0, 0);
            view.Position = 4;
            c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = "W76 plain" }, view } });
            await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true } && WinUITree.Walk((W.DependencyObject)view.Handler.PlatformView).OfType<WC.ScrollViewer>().Any(), "the carousel to load", 10000);
            await c.Settle(1500);
            if (arm == "at Reactor's offsets")
            {
                var sv = CarouselPlatform.Scroller(view);
                var page = sv.ViewportWidth;
                var target = Math.Round(98_303_912 / page / 5) * 5 * page + 4 * page;
                sv.ChangeView(target, null, null, true);
                await c.Settle(800);
                WNote("W76", $"plain MAUI moved to {sv.HorizontalOffset:0.#} (asked {target:0.#}), centred {CarouselPlatform.Centered(view)}");
            }
            int undelivered = 0, delivered = 0, deliveredBack = 0, undeliveredMoved = 0;
            for (var i = 0; i < swipes; i++)
            {
                var r = await W76Swipe(c, view, () => CarouselPlatform.Centered(view).Replace(" *", "", StringComparison.Ordinal));
                var isDelivered = r.Manipulated && r.Carried >= CarouselPlatform.Scroller(view).ViewportWidth / 2;
                if (isDelivered) { delivered++; if (!r.Moved) deliveredBack++; }
                else { undelivered++; if (r.Moved) undeliveredMoved++; }
                WNote("W76", $"plain MAUI ({arm}) {i}: {r.Line}");
            }
            summary.Add($"plain MAUI ({arm}): {swipes} swipes, not delivered as a swipe {undelivered} (moved anyway {undeliveredMoved}), delivered {delivered} (aligned back {deliveredBack})");
            c.Unmount();
        }
        // Reactor: the same carousel declared looping, at item 4.
        {
            CarouselPlacementSeams.Trace = true;
            var registry = MauiHandlers.CreateRegistry();
            var (view, state) = await ShowCarouselApp(c, registry, accept: true, position: 4, loop: true);
            await CarouselSettled(c, view);
            await c.Settle(1500);
            int undelivered = 0, delivered = 0, deliveredBack = 0, undeliveredMoved = 0;
            for (var i = 0; i < swipes; i++)
            {
                var r = await W76Swipe(c, view, () => ShownKey(view));
                await CarouselSettled(c, view);
                var isDelivered = r.Manipulated && r.Carried >= CarouselPlatform.Scroller(view).ViewportWidth / 2;
                if (isDelivered) { delivered++; if (!r.Moved) deliveredBack++; }
                else { undelivered++; if (r.Moved) undeliveredMoved++; }
                WNote("W76", $"Reactor {i}: {r.Line}; reports [{string.Join(",", state.Reports.TakeLast(3))}]{(r.Moved ? "" : $"; trace {WinTrace(view, 12)}")}");
            }
            summary.Add($"Reactor: {swipes} swipes, not delivered as a swipe {undelivered} (moved anyway {undeliveredMoved}), delivered {delivered} (aligned back {deliveredBack})");
            c.Unmount();
        }
        foreach (var line in summary) WNote("W76", line);
    }

    // ── W77 (verification round 4, Z2): a looping carousel with peeks of 30 (pitch 240): what a drag carries ─────────────

    private static async Task WinPeekSwipeCarry(FixtureContext c)
    {
        CarouselPlacementSeams.Trace = true;
        var registry = MauiHandlers.CreateRegistry();
        var (view, state) = await ShowCarouselApp(c, registry, accept: true, position: 0, loop: true, peek: new Thickness(30, 0, 30, 0));
        await CarouselSettled(c, view);
        await c.Settle(800);
        var sv = CarouselPlatform.Scroller(view);
        foreach (var dx in new[] { -90, -100, -110, -120, -130, -140, -150, -90, -100, -110, -120, -130, -140, -150 })
        {
            state.SetPosition(0);
            await c.Drain();
            await CarouselSettled(c, view);
            await c.Settle(300);
            var before = sv.HorizontalOffset;
            var from = ShownKey(view);
            var carried = 0.0;
            var lifted = double.NaN;
            var atCompleted = double.NaN;
            EventHandler<WC.ScrollViewerViewChangingEventArgs> changing = (_, e) =>
            {
                var d = Math.Abs(e.NextView.HorizontalOffset - before);
                if (d <= 5 * sv.ViewportWidth) carried = Math.Max(carried, d);
            };
            EventHandler<object> completed = (_, _) => atCompleted = Math.Abs(sv.HorizontalOffset - before);
            sv.ViewChanging += changing;
            sv.DirectManipulationCompleted += completed;
            try
            {
                await CarouselPlatform.Drag(view, new Drag(dx, 400, 200), m =>
                {
                    if (m.StartsWith("finger up", StringComparison.Ordinal)) lifted = Math.Abs(sv.HorizontalOffset - before);
                }, null);
                await CarouselSettled(c, view);
            }
            finally
            {
                sv.ViewChanging -= changing;
                sv.DirectManipulationCompleted -= completed;
            }
            WNote("W77", $"dx {dx}: {from} -> {ShownKey(view)}; at the lift {lifted:0}, at the manipulation's completion {atCompleted:0}, carried {carried:0}; reports [{string.Join(",", state.Reports.TakeLast(2))}]");
        }
        c.Unmount();
    }
#endif
}
