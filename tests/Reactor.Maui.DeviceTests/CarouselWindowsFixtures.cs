using System.Collections.Specialized;
using System.Diagnostics;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MauiCarouselView = Microsoft.Maui.Controls.CarouselView;
#if WINDOWS
using W = Microsoft.UI.Xaml;
using WAuto = Microsoft.UI.Xaml.Automation;
using WC = Microsoft.UI.Xaml.Controls;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
#endif

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// Spec 908 §5.7 (phase 4g-3), on Windows: the carousel's port through Reactor. The initial placement and its isolation
/// (WCP6), its watchdog, the publication's first frame (WCP7c, WCP7e), app commands inside Reactor's own call (WCP13), MAUI's
/// answers kept quiet while app writes keep their scroll (WCP2), layout changes (WCP8), keyboard and wheel input (WCP1,
/// WCP4), and the items' UIA names (WCP12).
/// </summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> CarouselWindowsFixtures() =>
    [
        new("CarouselView_Placement_Watchdog_Windows", WinCarouselWatchdog, 180),
        .. Renderers.SelectMany(r => new Fixture[]
        {
            new($"CarouselView_Load_Windows [{r.Name}]", c => WinCarouselLoad(c, r.Create()), 300),
            new($"CarouselView_ItemsChange_FirstFrame_Windows [{r.Name}]", c => WinCarouselFirstFrame(c, r.Create()), 240),
            new($"CarouselView_OwnCallCommands_Windows [{r.Name}]", c => WinCarouselOwnCall(c, r.Create()), 180),
            new($"CarouselView_MauiQuiet_Windows [{r.Name}]", c => WinCarouselMauiQuiet(c, r.Create()), 300),
            new($"CarouselView_LayoutChange_Windows [{r.Name}]", c => WinCarouselLayoutChange(c, r.Create()), 120),
            new($"CarouselView_Keyboard_Windows [{r.Name}]", c => WinCarouselKeyboard(c, r.Create()), 90),
            new($"CarouselView_Wheel_Windows [{r.Name}]", c => WinCarouselWheel(c, r.Create()), 90),
            new($"CarouselView_ItemNames_Windows [{r.Name}]", c => WinCarouselItemNames(c, r.Create()), 90),
            new($"CarouselView_Reload_Windows [{r.Name}]", c => WinCarouselReload(c, r.Create()), 180),
            new($"CarouselView_AppScrollInFlight_Windows [{r.Name}]", c => WinCarouselAppScrollInFlight(c, r.Create()), 120),
            new($"CarouselView_WithoutUseReactor_Windows [{r.Name}]", c => WinCarouselWithoutUseReactor(c, r.Create()), 120),
            new($"CarouselView_Unmounted_IsCollected_Windows [{r.Name}]", c => WinCarouselCollected(c, r.Create()), 180),
            new($"CarouselView_ShrinkBelow_Stress_Windows [{r.Name}]", c => WinCarouselShrinkBelowStress(c, r.Create(), 50), 900, OnDemand: true),
            new($"CarouselView_Reload_Stress_Windows [{r.Name}]", c => WinCarouselReloadStress(c, r.Create(), 25), 900, OnDemand: true),
        }),
        new("CarouselView_MissingHandler_Windows", WinCarouselMissingHandler, 60),
        // Last of the Windows carousel fixtures: spec 908 §5.7's gate premise 4 over every carousel the run mounted.
        new("CarouselView_OwnershipPremise_Windows", WinCarouselOwnershipPremise, 30),
    ];

#if !WINDOWS
    private static Task WinCarouselWatchdog(FixtureContext c) => WinOnly();
    private static Task WinCarouselLoad(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinCarouselFirstFrame(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinCarouselOwnCall(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinCarouselMauiQuiet(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinCarouselLayoutChange(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinCarouselKeyboard(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinCarouselWheel(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinCarouselItemNames(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinCarouselReload(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinCarouselAppScrollInFlight(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinCarouselWithoutUseReactor(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinCarouselCollected(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinCarouselShrinkBelowStress(FixtureContext c, ElementHandlerRegistry registry, int runs) => WinOnly();
    private static Task WinCarouselReloadStress(FixtureContext c, ElementHandlerRegistry registry, int runs) => WinOnly();
    private static Task WinCarouselMissingHandler(FixtureContext c) => WinOnly();
    private static Task WinCarouselOwnershipPremise(FixtureContext c) => WinOnly();
#else
    // ── PR #35's review, M12: the same native unloaded and loaded again; a real handler replacement ─────────────────────

    // The same native out of its panel and back at the declared item 3 (Reload's first case).
    private static async Task ReloadCase(FixtureContext c, ElementHandlerRegistry registry)
    {
        CarouselPlacementSeams.Trace = true;
        var (view, state) = await ShowCarouselApp(c, registry, accept: true, position: 3);
        var native = view.Handler!.PlatformView;
        // The native itself out of its panel and back (either registry's layout: the direct one has no MAUI children).
        // The nearest panel that holds it, or the wrapper MAUI put around it, as a child.
        W.UIElement element = (W.FrameworkElement)native!;
        WC.Panel? panel = null;
        for (var node = (W.DependencyObject)element; node is not null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
        {
            if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node) is WC.Panel holder && node is W.UIElement child && holder.Children.Contains(child))
            {
                panel = holder;
                element = child;
                break;
            }
        }
        Check(panel is not null, "a panel holds the carousel's native (positive control)");
        var index = panel!.Children.IndexOf(element);
        var nativeElement = (W.FrameworkElement)native!;
        var port = WinPortOf(view);
        using var frames = new WinCarouselFrames(() => view);
        panel.Children.RemoveAt(index);
        await c.WaitFor(() => !nativeElement.IsLoaded, "unloaded", 5000);
        await c.Settle(300);
        panel.Children.Insert(index, element);
        await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "loaded again", 5000);
        await CarouselSettled(c, view);
        await c.Settle(300);
        await CarouselSettled(c, view);
        frames.Dispose();
        var visible = frames.Visible.ToList();
        Note($"unloaded and loaded again: same native {ReferenceEquals(native, view.Handler?.PlatformView)}, same port {ReferenceEquals(port, view.Controller.Port)}; frames {frames.Describe()}; shown {ShownKey(view)}, reports [{string.Join(",", state.Reports)}]; trace {WinTrace(view, 60)}");
        Check(ReferenceEquals(native, view.Handler?.PlatformView), "the same native (positive control)");
        Check(visible.Count > 0 && visible.All(k => k == "p3"), $"every visible frame shows the declared item ({string.Join(",", visible.Distinct())})");
        Equal("p3", ShownKey(view), "at rest: the declared item");
        Equal(0, state.Reports.Count, "nothing reported");
        state.SetPosition(1);
        await c.Drain();
        await CarouselSettled(c, view);
        Equal("p1", ShownKey(view), "a later declared change is projected");
        Equal(0, state.Reports.Count, "and not reported");
        c.Unmount();
    }

    // Verification round 3: a list loaded again whose placement didn't converge (gates 49065940297, 49072566927), repeated to
    // measure its rate. On demand.
    private static async Task WinCarouselReloadStress(FixtureContext c, ElementHandlerRegistry registry, int runs)
    {
        var failures = new List<string>();
        for (var r = 0; r < runs; r++)
        {
            try
            {
                await ReloadCase(c, registry);
            }
            catch (CheckFailedException e)
            {
                failures.Add($"#{r}: {e.Message}");
                c.Unmount();
            }
        }
        Note($"reload: {runs} runs, {failures.Count} failed{(failures.Count > 0 ? ": " + string.Join(" | ", failures) : "")}");
        Equal(0, failures.Count, "reload: every run shows the declared item on every visible frame");
    }

    private static async Task WinCarouselReload(FixtureContext c, ElementHandlerRegistry registry)
    {
        // The same native, removed from its layout and added back at the declared item: nothing reported, the declared item
        // on every visible frame, and a later declared change still projected.
        await ReloadCase(c, registry);

        // Verification round 3's gate (49065940297): a list loaded again whose placement didn't converge (forced here: each
        // jump lands a page off), revealed by the watchdog on another item. Its rest is the placement's: the controller
        // projects the declared item, and nothing is reported (AB35; at mount it is the same, the watchdog fixture's case).
        {
            CarouselPlacementSeams.Trace = true;
            var (view, state) = await ShowCarouselApp(c, registry, accept: true, position: 3);
            W.UIElement element = (W.FrameworkElement)view.Handler!.PlatformView!;
            WC.Panel? panel = null;
            for (var node = (W.DependencyObject)element; node is not null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
            {
                if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node) is WC.Panel holder && node is W.UIElement child && holder.Children.Contains(child))
                {
                    panel = holder;
                    element = child;
                    break;
                }
            }
            var nativeElement = (W.FrameworkElement)view.Handler!.PlatformView!;
            var port = WinPortOf(view);
            var index = panel!.Children.IndexOf(element);
            try
            {
                panel.Children.RemoveAt(index);
                await c.WaitFor(() => !nativeElement.IsLoaded, "unloaded", 5000);
                await c.Settle(300);
                CarouselPlacementSeams.JumpOffByPages = 1;
                panel.Children.Insert(index, element);
                await c.WaitFor(() => nativeElement.IsLoaded, "loaded again", 5000);
                try
                {
                    await c.WaitFor(() => port.Expiries > 0, "the re-placement's expiry", 5000);
                }
                catch (CheckFailedException e)
                {
                    // Diagnostics for an open failure (the flake ledger, round 3: 3 of 27 Windows runs, no stall): the port's trace.
                    throw new CheckFailedException($"{e.Message}; shown {ShownKey(view)}; trace {WinTrace(view, 30)}");
                }
            }
            finally
            {
                CarouselPlacementSeams.JumpOffByPages = 0;
            }
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"loaded again, its placement forced off: expiries {port.Expiries} ({port.LastExpiry}); shown {ShownKey(view)}, reports [{string.Join(",", state.Reports)}]; trace {WinTrace(view, 20)}");
            Equal(1, port.Expiries, "the re-placement expired (positive control: the jumps never converged)");
            Equal("p3", ShownKey(view), "at rest: the declared item");
            Equal(0, state.Reports.Count, "nothing reported");
            c.Unmount();
        }

        // Verification round 2, W4: a re-parent can raise the old parent's Unloaded after the new parent's Loaded. Raised
        // while the list is loaded, it isn't an unload: a later command isn't held for a reload that never comes.
        {
            CarouselPlacementSeams.Trace = true;
            var (view, state) = await ShowCarouselApp(c, registry, accept: true, position: 3);
            var port = WinPortOf(view);
            var list = (W.FrameworkElement)view.Handler!.PlatformView!;
            Check(list.IsLoaded, "the list is loaded (positive control)");
            port.RaiseUnloadedForTest();
            state.Ref.Current!.ScrollTo(1, position: ScrollToPosition.Center, animate: true);
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"Unloaded raised while loaded, then a ref ScrollTo(1): reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {WinTrace(view, 8)}");
            Equal("1", string.Join(",", state.Reports), "the command isn't held: reported once");
            Equal("p1", ShownKey(view), "and lands");
            c.Unmount();
        }

        // Verification round 1, V2: an app's command made while the list is out of the tree and loaded again (placed again if
        // its offset moved) is kept, and runs once the list is shown: it lands, reported once. Verification round 4, Z1: also as
        // a jump, which raises no moving frame after the re-placement cleared the controller's input.
        foreach (var animate in new[] { true, false })
        {
            CarouselPlacementSeams.Trace = true;
            var (view, state) = await ShowCarouselApp(c, registry, accept: true, position: 3);
            W.UIElement element = (W.FrameworkElement)view.Handler!.PlatformView!;
            WC.Panel? panel = null;
            for (var node = (W.DependencyObject)element; node is not null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
            {
                if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node) is WC.Panel holder && node is W.UIElement child && holder.Children.Contains(child))
                {
                    panel = holder;
                    element = child;
                    break;
                }
            }
            var nativeElement = (W.FrameworkElement)view.Handler!.PlatformView!;
            var index = panel!.Children.IndexOf(element);
            panel.Children.RemoveAt(index);
            await c.WaitFor(() => !nativeElement.IsLoaded, "unloaded", 5000);
            await c.Settle(300);
            panel.Children.Insert(index, element);
            state.Ref.Current!.ScrollTo(1, position: ScrollToPosition.Center, animate: animate);
            await c.WaitFor(() => nativeElement.IsLoaded, "loaded again", 5000);
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            var trace = WinTrace(view, 16);
            var waited = WinPortOf(view).Trace?.Any(t => t.Contains("waits for the list placed again", StringComparison.Ordinal)) ?? false;
            var placedAgain = WinPortOf(view).Trace?.Any(t => t.Contains("the list placed again", StringComparison.Ordinal)) ?? false;
            var how = animate ? "animated" : "a jump";
            Note($"a ref ScrollTo(1) ({how}) as the list loads again: waited {waited}, placed again {placedAgain}, reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {trace}");
            Equal("1", string.Join(",", state.Reports), $"({how}) the command is reported once");
            Equal("p1", ShownKey(view), $"({how}) and lands");
            Check(waited, $"({how}) the command waited for the list (made while it was out of the tree)");
            if (!animate) Check(placedAgain, "(a jump) the list was placed again before the command ran (positive control: the controller's input cleared)");
            c.Unmount();
        }

        // A real handler replacement (HandlerChanged: the old port retired, a new one created on the new native): the view
        // out of its layout, its handler disconnected, then added back (MAUI's own disconnect with the list still in the tree
        // throws from its scroll handler, run 48788311009).
        {
            CarouselPlacementSeams.Trace = true;
            var (view, state) = await ShowCarouselApp(c, registry, accept: true, position: 2);
            if (view.Parent is not Microsoft.Maui.Controls.Layout parent || !parent.Children.Contains(view))
            {
                // The direct registry's stack is a direct view: no MAUI layout holds the carousel to take it out and add it
                // back. The replacement path itself is the carousel's (a Controls view on either registry): [controls] runs it.
                Note($"a handler replacement: not on this registry (the carousel's parent {view.Parent?.GetType().Name ?? "none"} doesn't list it as a child)");
                c.Unmount();
                return;
            }
            var index = parent.Children.IndexOf(view);
            var oldPort = WinPortOf(view);
            var oldNative = view.Handler!.PlatformView;
            parent.Children.RemoveAt(index);
            await c.Settle(200);
            view.Handler?.DisconnectHandler();
            view.Handler = null;
            Check(oldPort.Disposed, "the old port retired with its handler");
            using var frames = new WinCarouselFrames(() => view);
            parent.Children.Insert(index, view);
            await c.WaitFor(() => view.Controller.Port is WinUICarouselPort { Ready: true } p && !ReferenceEquals(p, oldPort), "the new port placed", 10000);
            await CarouselSettled(c, view);
            frames.Dispose();
            var visible = frames.Visible.ToList();
            var newPort = WinPortOf(view);
            Note($"handler replaced: new native {!ReferenceEquals(oldNative, view.Handler?.PlatformView)}, new port {!ReferenceEquals(oldPort, newPort)}; frames {frames.Describe()}; shown {ShownKey(view)}, reports [{string.Join(",", state.Reports)}]; trace {WinTrace(view, 12)}");
            Check(!ReferenceEquals(oldNative, view.Handler?.PlatformView), "a new native (positive control)");
            Check(visible.Count > 0 && visible.All(k => k == "p2"), $"every visible frame shows the declared item ({string.Join(",", visible.Distinct())})");
            Equal("p2", ShownKey(view), "at rest: the declared item");
            Equal(0, state.Reports.Count, "nothing reported");
            state.SetPosition(4);
            await c.Drain();
            await CarouselSettled(c, view);
            Equal("p4", ShownKey(view), "a later declared change is projected by the new port");
            Equal(0, state.Reports.Count, "and not reported");
            c.Unmount();
        }
    }

    // ── PR #35's review, M3: without UseReactor(), the failure is loud ─────────────────────────────────────────────────

    private static async Task WinCarouselMissingHandler(FixtureContext c)
    {
        // Positive control: Reactor's own handler gets a port and raises nothing.
        var (shown, _) = await ShowCarouselApp(c, MauiHandlers.CreateRegistry());
        var context = shown.Handler!.MauiContext!;
        CarouselPorts.ResetMissingHandlerReport();
        var before = CarouselPorts.MissingHandlerReports;
        var control = CarouselPorts.Create(shown);
        (control as IDisposable)?.Dispose();
        Check(control is WinUICarouselPort, "Reactor's handler: a port (positive control)");
        Equal(before, CarouselPorts.MissingHandlerReports, "Reactor's handler: no error");
        c.Unmount();

        // MAUI's own handler on Reactor's carousel (what an app without UseReactor() gets): no port, and an error on the trace
        // listeners naming UseReactor(), once.
        var view = new ReactorCarouselView { ItemsSource = Pages };
        var plain = new Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler();
        plain.SetMauiContext(context);
        view.Handler = plain;
        var errors = new List<string>();
        var listener = new WinTraceCapture(errors);
        global::System.Diagnostics.Trace.Listeners.Add(listener);
        try
        {
            CarouselPorts.ResetMissingHandlerReport();
            var port = CarouselPorts.Create(view);
            var again = CarouselPorts.Create(view);
            Note($"MAUI's handler on Reactor's carousel: port {port?.GetType().Name ?? "none"}, reports {CarouselPorts.MissingHandlerReports - before}, trace [{string.Join(" | ", errors)}]");
            Check(port is null && again is null, "MAUI's handler: no port");
            Equal(before + 1, CarouselPorts.MissingHandlerReports, "the error is raised once");
            Check(errors.Any(e => e.Contains("UseReactor()", StringComparison.Ordinal) && e.Contains("CarouselViewHandler", StringComparison.Ordinal)), "the trace listeners get the error naming UseReactor() and the handler");
        }
        finally
        {
            global::System.Diagnostics.Trace.Listeners.Remove(listener);
            view.Handler = null;
        }
        await Task.CompletedTask;
    }

    private sealed class WinTraceCapture(List<string> lines) : global::System.Diagnostics.TraceListener
    {
        public override void Write(string? message) { if (message is not null) lines.Add(message); }

        public override void WriteLine(string? message) { if (message is not null) lines.Add(message); }
    }

    // ── Spec 908 §5.7 gate premise 4 (PR #35's review, M5) ─────────────────────────────────────────────────────────────

    private static Task WinCarouselOwnershipPremise(FixtureContext c)
    {
        _ = c;
        var skipped = MauiWriteOwners.SuiteMauiSkipped;
        var ran = MauiWriteOwners.SuiteMauiMappedChanged;
        Note($"over the run's carousels: MAUI-owned CurrentItem mappings skipped {skipped}, run {ran}");
        Note($"loop swipes {s_loopSwipes}, made again {s_loopSwipeRetries} (the input not delivered as a swipe, verification round 3, Y4)");
        Check(skipped > 0, "MAUI's own answers were seen and skipped during the run (positive control: the carousel fixtures ran first)");
        Equal(0, ran, "no MAUI-owned CurrentItem mapping ran (MAUI never answered with a scroll of its own)");
        return Task.CompletedTask;
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static WinUICarouselPort WinPortOf(ReactorCarouselView view) =>
        view.Controller.Port as WinUICarouselPort ?? throw new CheckFailedException($"the carousel's port is {view.Controller.Port?.GetType().Name ?? "none"}, not Windows' (is UseReactor() registered?)");

    private static string WinCentredKey(MauiCarouselView view) => CarouselPlatform.Centered(view).Replace(" *", "", StringComparison.Ordinal);

    // The port's trace (spec 908 §5.7's diagnostics: placement steps, barrier completions, projections, manipulations).
    private static string WinTrace(ReactorCarouselView view, int last = 40) =>
        view.Controller.Port is WinUICarouselPort { Trace: { } trace } ? string.Join(" | ", trace.TakeLast(last)) : "(no trace)";

    private static string WinOwnersTrace(ReactorCarouselView view) =>
        view.Owners.Trace is { } trace ? string.Join(" ", trace.TakeLast(30).Select(t => $"{t.Property}={(t.Value is ItemBox b ? b.Key : t.Value)}:{t.Owner}")) : "(no owners trace)";

    /// <summary>Every rendered frame from now: whether the list is isolated (hidden) and the item centred.</summary>
    private sealed class WinCarouselFrames : IDisposable
    {
        private readonly Func<MauiCarouselView?> _view;
        private readonly EventHandler<object> _rendering;
        public readonly List<(bool Hidden, string Key, MauiCarouselView View)> Frames = [];

        public WinCarouselFrames(Func<MauiCarouselView?> view)
        {
            _view = view;
            _rendering = (_, _) => Sample();
            W.Media.CompositionTarget.Rendering += _rendering;
        }

        private void Sample()
        {
            // Only a native on screen: one unloaded (out of the tree) shows nothing, whatever its containers' transforms say.
            if (_view() is not { Handler.PlatformView: W.FrameworkElement { IsLoaded: true } root } view) return;
            if (WinUITree.Walk(root).OfType<WC.ScrollViewer>().FirstOrDefault() is not { } sv) return;
            Frames.Add((sv.Opacity <= 0, WinCentredKey(view), view));
        }

        public IEnumerable<string> Visible => Frames.Where(f => !f.Hidden).Select(f => f.Key);

        public string Describe() => string.Join(" ", Frames.Select((f, i) => $"{i}:{(f.Hidden ? "(h)" : "")}{f.Key}").Take(80));

        public void Dispose() => W.Media.CompositionTarget.Rendering -= _rendering;
    }

    private static (int Control, int Content, List<string> Types) WinUiaWalk(W.UIElement root)
    {
        var peer = WAuto.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(root);
        int control = 0, content = 0;
        var types = new List<string>();
        var pending = new Stack<WAuto.Peers.AutomationPeer>();
        if (peer is not null) foreach (var child in peer.GetChildren() ?? []) pending.Push(child);
        var total = 0;
        while (pending.Count > 0 && total++ < 5000)
        {
            var p = pending.Pop();
            if (p.IsControlElement())
            {
                control++;
                types.Add(p.GetAutomationControlType().ToString());
            }
            if (p.IsContentElement()) content++;
            foreach (var child in p.GetChildren() ?? []) pending.Push(child);
        }
        return (control, content, types);
    }

    private static W.UIElement? WinFocused(W.UIElement inWindow) =>
        WInputFocus(inWindow.XamlRoot) as W.UIElement;

    private static object? WInputFocus(W.XamlRoot? root) => root is null ? null : Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root);

    // The interactive item template: a label, a button and an entry (W71).
    private sealed record InteractiveProps(CarouselState State, int Position, bool Loop = false);

    private sealed class InteractiveCarouselApp : Component<InteractiveProps>
    {
        public override Element Render()
        {
            var (position, setPosition) = UseState(Props.Position);
            var state = Props.State;
            state.SetPosition = setPosition;
            return VStack(
                Button("before", () => { }).AutomationId("before"),
                (CarouselView(Pages, k => k, (k, s) => VStack(Label(k), Button("press " + k, () => { }), Entry("", _ => { })).BackgroundColor(Colors.LightBlue), position, p =>
                {
                    state.Reports.Add($"{p}");
                    if (state.Accept) setPosition(p);
                }) with { Loop = Props.Loop })
                    .AutomationId("carousel").Height(200).Width(300).Ref(state.Ref),
                Button("after", () => { }).AutomationId("after"));
        }
    }

    // ── WCP6: the placement, from the first frame; the hidden list's isolation ───

    private static async Task WinCarouselLoad(FixtureContext c, ElementHandlerRegistry registry)
    {
        var cases = new (bool Loop, int Position)[] { (true, 0), (true, 1), (true, 3), (true, 4), (false, 0), (false, 3), (false, 4) };
        var summary = new List<string>();
        CarouselPlacementSeams.Trace = true;
        foreach (var peek in new[] { 0, 40 })
        {
            foreach (var (loop, position) in cases)
            {
                var state = new CarouselState { Accept = true };
                MauiCarouselView? found = null;
                using var frames = new WinCarouselFrames(() => found ??= c.TryFind<MauiCarouselView>(v => v.AutomationId == "carousel"));
                c.Show(Component<CarouselApp, CarouselProps>(new(state, Pages, position, loop, peek > 0 ? new Thickness(peek, 0) : null, peek > 0 ? 8 : 0)), registry);
                var view = (ReactorCarouselView)await Loaded<IView>(c, "carousel");
                found = view;
                await c.WaitFor(() => view.Controller.Port?.Sample() is not null, "the placement to reveal", 10000);
                await CarouselSettled(c, view);
                frames.Dispose();
                var expected = Pages[position];
                var visible = frames.Visible.ToList();
                var wrong = visible.Where(k => k != expected).ToList();
                var label = $"loop {loop}, position {position}, peek {peek}";
                summary.Add($"{label}: hidden {frames.Frames.Count(f => f.Hidden)}, visible {visible.Count}, wrong [{string.Join(",", wrong)}], jumps {WinPortOf(view).PlacementJumps}, expiries {WinPortOf(view).Expiries}");
                Note($"{label}: frames {frames.Describe()}; shown {ShownKey(view)} aligned {ShownAligned(view)}; reports [{string.Join(",", state.Reports)}]; trace {WinTrace(view, 30)}");
                Check(visible.Count > 0, $"{label}: a visible frame was sampled (positive control)");
                Equal(0, wrong.Count, $"{label}: no visible frame shows another item or none ({string.Join(",", wrong)})");
                Equal(expected, ShownKey(view), $"{label}: the declared item at rest");
                Check(ShownAligned(view), $"{label}: aligned");
                Equal(0, state.Reports.Count, $"{label}: nothing reported");
                Equal(0, WinPortOf(view).Expiries, $"{label}: the placement revealed (no expiry)");
                if (loop && position == 4 && peek == 40)
                {
                    // Spec 908 §5.7's performance premise (PR #35's review, L7): what one Sample() costs at rest (a walk of the
                    // panel's realized containers, one TransformToVisual each), reported.
                    var port = WinPortOf(view);
                    var costs = new List<double>();
                    for (var i = 0; i < 400; i++)
                    {
                        var clock = Stopwatch.StartNew();
                        _ = port.Sample();
                        costs.Add(clock.Elapsed.TotalMilliseconds);
                    }
                    costs.Sort();
                    Note($"Sample() at rest ({label}): median {costs[costs.Count / 2]:0.###} ms, p95 {costs[costs.Count * 95 / 100]:0.###} ms, max {costs[^1]:0.###} ms over {costs.Count}");
                }
                c.Unmount();
            }
        }
        Note(string.Join(" | ", summary));
        await WinCarouselIsolation(c, registry);
    }

    private static async Task WinCarouselIsolation(FixtureContext c, ElementHandlerRegistry registry)
    {
        CarouselPlacementSeams.Reset();
        CarouselPlacementSeams.HoldReveal = true;
        CarouselPlacementSeams.NoWatchdog = true;
        try
        {
            var state = new CarouselState { Accept = true };
            object? listPrior = null;
            c.Show(Component<InteractiveCarouselApp, InteractiveProps>(new(state, 3)), registry);
            var view = (ReactorCarouselView)await Loaded<IView>(c, "carousel");
            var list = (WC.ListViewBase)view.Handler!.PlatformView!;
            listPrior = list.ReadLocalValue(WAuto.AutomationProperties.AccessibilityViewProperty);
            await c.WaitFor(() => view.Controller.Port is WinUICarouselPort { Placing: true, ScrollViewer: not null }, "the placement to start", 10000);
            var port = WinPortOf(view);
            var sv = port.ScrollViewer!;
            for (var i = 0; i < 20; i++) await CarouselPlatform.NextFrame();
            Check(port.Placing, "the reveal is held (the seam)");

            // Hidden: nothing drawn, no pointer, no keyboard, nothing in UIA (the whole subtree: the items' buttons and entries).
            Equal(0.0, sv.Opacity, "hidden: the scroll viewer's opacity");
            Check(!sv.IsHitTestVisible, "hidden: not hit-testable");
            Check(!sv.IsEnabled, "hidden: not enabled (no keyboard focus)");
            var centre = new Point(list.ActualWidth / 2, list.ActualHeight / 2);
            var hit = WinHit.Top(list, centre);
            Check(!WinHit.IsWithin(hit, sv), $"hidden: a hit at the carousel's centre lands outside it ({hit?.GetType().Name})");
            var before = (W.Controls.Control)c.ById<IView>("before").Handler!.PlatformView!;
            var after = (W.Controls.Control)c.ById<IView>("after").Handler!.PlatformView!;
            before.Focus(W.FocusState.Programmatic);
            await WinInput.Key(0x09);
            // The injected key arrives asynchronously (gate 49070373359 read the focus before it moved): wait for the focus to
            // leave the button before, then judge where it went.
            await c.WaitFor(() => !WinHit.IsWithin(WinFocused(list), before), "hidden: the Tab to move the focus", 3000);
            var focused = WinFocused(list);
            Check(WinHit.IsWithin(focused, after), $"hidden: Tab from the button before lands on the button after ({focused?.GetType().Name})");
            var hiddenWalk = WinUiaWalk(list);
            Note($"hidden: UIA control {hiddenWalk.Control}, content {hiddenWalk.Content} [{string.Join(",", hiddenWalk.Types)}]");
            Equal(0, hiddenWalk.Control, "hidden: no control element under the list");
            Equal(0, hiddenWalk.Content, "hidden: no content element under the list");
            // A far jump while hidden realizes new containers; their subtrees go out at the next layout pass too.
            var pitch = sv.ViewportWidth;
            sv.ChangeView(0, null, null, true);
            list.UpdateLayout();
            await CarouselPlatform.NextFrame();
            await CarouselPlatform.NextFrame();
            var realizedWalk = WinUiaWalk(list);
            Note($"hidden, after a far jump: UIA control {realizedWalk.Control}, content {realizedWalk.Content} [{string.Join(",", realizedWalk.Types)}]; pitch {pitch:0}");
            Equal(0, realizedWalk.Control, "hidden, realized while hidden: no control element under the list");

            port.RevealNow();
            await CarouselSettled(c, view);
            Equal(1.0, sv.Opacity, "revealed: opacity back");
            Check(sv.IsHitTestVisible && sv.IsEnabled, "revealed: hit-testable and enabled again");
            Equal(WAuto.Peers.AccessibilityView.Raw, sv.ReadLocalValue(WAuto.AutomationProperties.AccessibilityViewProperty), "revealed: the scroll viewer's own local Raw (its template's) is back");
            Equal(listPrior, list.ReadLocalValue(WAuto.AutomationProperties.AccessibilityViewProperty), "revealed: the list's prior local value is back");
            var shownWalk = WinUiaWalk(list);
            Note($"revealed: UIA control {shownWalk.Control}, content {shownWalk.Content} [{string.Join(",", shownWalk.Types)}]");
            Check(shownWalk.Types.Contains("Button") && shownWalk.Types.Contains("Edit"), "revealed: the items' buttons and entries are control elements again");
            var hitAfter = WinHit.Top(list, centre);
            Check(WinHit.IsWithin(hitAfter, sv), $"revealed: the hit lands in the carousel ({hitAfter?.GetType().Name})");
            Equal("p3", ShownKey(view), "the declared item");
            Equal(0, state.Reports.Count, "nothing reported");
            // Last: Tab into the list focuses an item, which the list brings into view (the user's move, not checked here).
            before.Focus(W.FocusState.Programmatic);
            await WinInput.Key(0x09);
            await c.Drain();
            var focusedAfter = WinFocused(list);
            Check(WinHit.IsWithin(focusedAfter, list), $"revealed: Tab enters the carousel ({focusedAfter?.GetType().Name})");
        }
        finally
        {
            CarouselPlacementSeams.Reset();
            c.Unmount();
        }
    }

    // ── WCP6.4–6.5: the watchdog, and retirement before the reveal ──────────

    private static async Task WinCarouselWatchdog(FixtureContext c)
    {
        var registry = MauiHandlers.CreateRegistry();
        foreach (var (name, set, expected) in new (string, Action, string)[]
        {
            ("the content never binds", () => CarouselPlacementSeams.NeverBound = true, "never bound"),
            ("the jumps exhausted", () => CarouselPlacementSeams.JumpOffByPages = 1, "jumps exhausted"),
            ("layout stops", () => CarouselPlacementSeams.NoLayout = true, "layout stopped"),
        })
        {
            CarouselPlacementSeams.Reset();
            set();
            try
            {
                var state = new CarouselState { Accept = true };
                c.Show(Component<CarouselApp, CarouselProps>(new(state, Pages, 3)), registry);
                var view = (ReactorCarouselView)await Loaded<IView>(c, "carousel");
                var clock = Stopwatch.StartNew();
                await c.WaitFor(() => view.Controller.Port is WinUICarouselPort { Expiries: > 0 }, $"{name}: the watchdog to expire", 5000);
                var port = WinPortOf(view);
                var expiredAt = clock.ElapsedMilliseconds;
                CarouselPlacementSeams.Reset();
                var sv = port.ScrollViewer!;
                Note($"{name}: expired after about {expiredAt} ms: {port.LastExpiry}; jumps {port.PlacementJumps}");
                Equal(expected, port.LastExpiry, $"{name}: the diagnostic's case");
                Equal(1, port.Expiries, $"{name}: one expiry");
                Check(port.Ready, $"{name}: the port is ready after the expiry");
                Equal(1.0, sv.Opacity, $"{name}: released: opacity");
                Check(sv.IsHitTestVisible && sv.IsEnabled, $"{name}: released: hit test and focus");
                await CarouselSettled(c, view);
                Equal("p3", ShownKey(view), $"{name}: the controller's first rest lands the declared item");
                Equal(0, state.Reports.Count, $"{name}: nothing reported");
            }
            finally
            {
                CarouselPlacementSeams.Reset();
                c.Unmount();
            }
        }

        // A UI thread stalled past the bound as the placement starts (run 48858780973: 730 ms): the bound waits for frames, so
        // the placement completes on its own (no expiry) and no visible frame shows another item.
        {
            CarouselPlacementSeams.Reset();
            CarouselPlacementSeams.Trace = true;
            var stalled = false;
            try
            {
                var state = new CarouselState { Accept = true };
                MauiCarouselView? found = null;
                using var frames = new WinCarouselFrames(() => found ??= c.TryFind<MauiCarouselView>(v => v.AutomationId == "carousel"));
                CarouselPlacementSeams.OnPlacementStart = () =>
                {
                    CarouselPlacementSeams.OnPlacementStart = null;
                    Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().TryEnqueue(() =>
                    {
                        stalled = true;
                        global::System.Threading.Thread.Sleep(700);
                    });
                };
                c.Show(Component<CarouselApp, CarouselProps>(new(state, Pages, 3)), registry);
                var view = (ReactorCarouselView)await Loaded<IView>(c, "carousel");
                found = view;
                await c.WaitFor(() => view.Controller.Port is WinUICarouselPort { Ready: true }, "a stall: the placement to reveal", 10000);
                await CarouselSettled(c, view);
                frames.Dispose();
                var port = WinPortOf(view);
                var visible = frames.Visible.ToList();
                Note($"a stall of 700 ms at the placement's start: expiries {port.Expiries}; frames {frames.Describe()}; trace {WinTrace(view, 20)}");
                Check(stalled, "a stall: the UI thread was stalled (positive control)");
                Equal(0, port.Expiries, "a stall: the placement completed without the bound");
                Check(visible.Count > 0, "a stall: a visible frame was sampled (positive control)");
                Check(visible.All(k => k == "p3"), $"a stall: every visible frame shows the declared item ({string.Join(",", visible.Distinct())})");
            }
            finally
            {
                CarouselPlacementSeams.Reset();
                c.Unmount();
            }
        }

        // Retired before the reveal: unmounted, and separately the port retired in place (the path a handler replacement and
        // an owner change take: MAUI's own handler, disconnected with its list still in the tree, throws from its scroll
        // handler, run 48788311009, so the replacement isn't forced from outside).
        foreach (var how in new[] { "unmounted", "the port retired" })
        {
            CarouselPlacementSeams.Reset();
            CarouselPlacementSeams.HoldReveal = true;
            try
            {
                var state = new CarouselState { Accept = true };
                c.Show(Component<CarouselApp, CarouselProps>(new(state, Pages, 3)), registry);
                var view = (ReactorCarouselView)await Loaded<IView>(c, "carousel");
                await c.WaitFor(() => view.Controller.Port is WinUICarouselPort { Placing: true, ScrollViewer: not null }, "the placement to start", 10000);
                var port = WinPortOf(view);
                var sv = port.ScrollViewer!;
                Equal(0.0, sv.Opacity, $"{how}: hidden before the retirement (positive control)");
                if (how == "unmounted") c.Unmount();
                else port.Dispose();
                CarouselPlacementSeams.Reset();
                Equal(1.0, sv.Opacity, $"{how}: the old native's opacity restored");
                Check(sv.IsHitTestVisible && sv.IsEnabled, $"{how}: hit test and focus restored on the old native");
                Equal(WAuto.Peers.AccessibilityView.Raw, sv.ReadLocalValue(WAuto.AutomationProperties.AccessibilityViewProperty), $"{how}: the scroll viewer's local Raw restored");
                await Task.Delay(800);
                Equal(0, port.Expiries, $"{how}: the watchdog stopped (no expiry after the retirement)");
                Equal(1.0, sv.Opacity, $"{how}: nothing written to the old native after the retirement");
            }
            finally
            {
                CarouselPlacementSeams.Reset();
                c.Unmount();
            }
        }
    }

    // ── WCP7c, WCP7e: the publication's first frame ─────────────────────────

    // One items change of CarouselView_ItemsChange_FirstFrame_Windows: the carousel at `at`, the items replaced and `declared`
    // declared in the same render; every visible frame after it shows the declared item.
    private static async Task FirstFrameCase(FixtureContext c, ElementHandlerRegistry registry, string name, int at, string[] items, int declared)
    {
        var (view, state) = await ShowCarouselApp(c, registry, position: at);
        var expected = items[declared];
        var publications = view.Controller.Publications;
        var after = new List<string>();
        var centred = new List<string>();
        var sv = CarouselPlatform.Scroller(view);
        EventHandler<object> rendering = (_, _) =>
        {
            if (view.Controller.Publications <= publications) return;
            after.Add(ShownKey(view));
            // A frame the port keeps hidden (a stalled jump, §5.7.1 AB14) shows no item: it is recorded, not judged.
            centred.Add(sv.Opacity > 0 ? WinCentredKey(view) : "(hidden)");
        };
        W.Media.CompositionTarget.Rendering += rendering;
        var stalled = false;
        if (name.EndsWith("stalled before the barrier", StringComparison.Ordinal))
        {
            CarouselPlacementSeams.OnBarrier = () =>
            {
                CarouselPlacementSeams.OnBarrier = null;
                Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().TryEnqueue(() =>
                {
                    stalled = true;
                    global::System.Threading.Thread.Sleep(300);
                });
            };
        }
        try
        {
            state.SetItems(items);
            state.SetPosition(declared);
            // Twenty frames, and past a hidden stretch (at most the bound's 30 frames, checked below) to visible ones.
            await c.WaitFor(() => after.Count >= 20 && centred.Skip(after.Count - 5).All(k => k != "(hidden)") || after.Count >= 60,
                $"{name}: frames after the publication", 5000);
        }
        finally
        {
            W.Media.CompositionTarget.Rendering -= rendering;
            CarouselPlacementSeams.OnBarrier = null;
        }
        await CarouselSettled(c, view);
        if (name.EndsWith("stalled before the barrier", StringComparison.Ordinal)) Check(stalled, $"{name}: the UI thread was stalled (positive control)");
        Note($"{name}: frames after the publication: sampled [{string.Join(",", after)}], centred text [{string.Join(",", centred)}], at rest {ShownKey(view)}, reports [{string.Join(",", state.Reports)}], projections {view.Controller.Projections}; trace {WinTrace(view, 30)}");
        // What the frame shows: the item centred on screen, in the frames the list is visible.
        var visible = centred.Where(k => k != "(hidden)").ToList();
        Check(visible.Count > 0, $"{name}: a visible frame after the change (positive control)");
        Check(centred.Count(k => k == "(hidden)") <= 30, $"{name}: hidden at most for the bound ({centred.Count(k => k == "(hidden)")} frames)");
        Equal(expected, visible[0], $"{name}: the first visible frame after the change shows the declared item");
        Check(visible.All(k => k == expected), $"{name}: every visible frame after it too ({string.Join(",", visible.Distinct())})");
        Equal(expected, ShownKey(view), $"{name}: at rest");
        Equal(0, state.Reports.Count, $"{name}: nothing reported");
        c.Unmount();
    }

    // Verification round 3, Y5: "shrink below the position" (its stalled jump's chase stopped after one ask twice in the
    // gates), repeated with the port's trace on, to capture the mechanism. On demand.
    private static async Task WinCarouselShrinkBelowStress(FixtureContext c, ElementHandlerRegistry registry, int runs)
    {
        CarouselPlacementSeams.Trace = true;
        var failures = new List<string>();
        for (var r = 0; r < runs; r++)
        {
            try
            {
                await FirstFrameCase(c, registry, $"shrink below the position #{r}", 4, ["p0", "p1", "p2"], 2);
            }
            catch (CheckFailedException e)
            {
                failures.Add($"#{r}: {e.Message}");
                c.Unmount();
            }
        }
        Note($"shrink below the position: {runs} runs, {failures.Count} failed{(failures.Count > 0 ? ": " + string.Join(" | ", failures) : "")}");
        Equal(0, failures.Count, "shrink below the position: every run shows the declared item on every visible frame");
    }

    private static async Task WinCarouselFirstFrame(FixtureContext c, ElementHandlerRegistry registry)
    {
        var cases = new (string Name, int At, string[] Items, int Declared)[]
        {
            ("remove the current item", 2, ["p0", "p1", "p3", "p4"], 2),
            ("remove an earlier item", 3, ["p1", "p2", "p3", "p4"], 2),
            ("insert before the current", 2, ["new", "p0", "p1", "p2", "p3", "p4"], 3),
            ("shrink below the position", 4, ["p0", "p1", "p2"], 2),
            ("move the current item", 2, ["p2", "p0", "p1", "p3", "p4"], 0),
            ("append", 2, [.. Pages, "new"], 2),
            ("replace all", 3, ["y0", "y1", "y2"], 1),
            // The UI thread stalled between the publication and its barrier's completion (gate run 48846178239: 700 ms):
            // frames rendered before the completion are hidden, not MAUI's clamp (y2).
            ("replace all, stalled before the barrier", 3, ["y0", "y1", "y2"], 1),
        };
        CarouselPlacementSeams.Trace = true;
        foreach (var (name, at, items, declared) in cases) await FirstFrameCase(c, registry, name, at, items, declared);

        // A ref's command between the publication and the barrier's completion: the user's, reported once, not projected over.
        {
            var (view, state) = await ShowCarouselApp(c, registry, position: 2);
            NotifyCollectionChangedEventHandler? command = null;
            command = (_, _) =>
            {
                view.Host.Items.CollectionChanged -= command;
                // Normal priority: after the publication's turn, before the barrier's low-priority callback.
                view.Dispatcher.Dispatch(() => state.Ref.Current!.ScrollTo(1, position: ScrollToPosition.Center, animate: true));
            };
            view.Host.Items.CollectionChanged += command;
            state.SetItems(["new", .. Pages]);
            state.SetPosition(3);
            await c.Drain();
            await CarouselSettled(c, view);
            Note($"a ref ScrollTo(1) in the window: reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}");
            Equal("1", string.Join(",", state.Reports), "the ref's command in the window is reported once");
            Equal("p0", ShownKey(view), "and kept (accepted): not projected over");
            c.Unmount();
        }

        // PR #35's review, M2: an app's item request in the window waits as its item. A second publication in the window
        // moves the item's index (an insert before it): the scroll lands on the item, not on its old index.
        {
            CarouselPlacementSeams.Trace = true;
            var (view, state) = await ShowCarouselApp(c, registry, position: 0);
            var asked = false;
            NotifyCollectionChangedEventHandler? command = null;
            command = (_, _) =>
            {
                view.Host.Items.CollectionChanged -= command;
                view.Dispatcher.Dispatch(() =>
                {
                    asked = true;
                    view.ScrollTo(view.Host.Items.First(b => b.Key == "p3"), position: ScrollToPosition.Center, animate: true);
                    state.SetItems(["new", "p1", "p2", "p3", "p4"]);
                });
            };
            view.Host.Items.CollectionChanged += command;
            state.SetItems(["p1", "p2", "p3", "p4"]); // p0 removed: p3 is index 2 when asked for
            await c.Drain();
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"an item request in the window, then an insert before it: reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}, publications {view.Controller.Publications}; trace {WinTrace(view, 16)}");
            Check(asked, "the item was asked for in the window (positive control)");
            Equal("p3", ShownKey(view), "the item request lands on its item");
            Equal("3", string.Join(",", state.Reports), "reported once, at the item's index now");
            c.Unmount();
        }

        // Verification round 2, W2: an index request in the window keeps its kind: after the insert before it, it lands on
        // the index asked for, not on the item that was there when asked.
        {
            CarouselPlacementSeams.Trace = true;
            var (view, state) = await ShowCarouselApp(c, registry, position: 0);
            var asked = false;
            NotifyCollectionChangedEventHandler? command = null;
            command = (_, _) =>
            {
                view.Host.Items.CollectionChanged -= command;
                view.Dispatcher.Dispatch(() =>
                {
                    asked = true;
                    view.ScrollTo(2, position: ScrollToPosition.Center, animate: true);
                    state.SetItems(["new", "p1", "p2", "p3", "p4"]);
                });
            };
            view.Host.Items.CollectionChanged += command;
            state.SetItems(["p1", "p2", "p3", "p4"]); // index 2 is p3 when asked for, p2 after the insert
            await c.Drain();
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"an index request in the window, then an insert before it: reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {WinTrace(view, 16)}");
            Check(asked, "the index was asked for in the window (positive control)");
            Equal("p2", ShownKey(view), "the index request lands on its index");
            Equal("2", string.Join(",", state.Reports), "reported once");
            c.Unmount();
        }

        // Verification round 2, W2 (and V4's discriminating test): an item request in the window whose item's content then
        // changes under its key (MAUI's item is re-boxed): found by its key, it lands on it.
        {
            CarouselPlacementSeams.Trace = true;
            var state = new CarouselState { Accept = true };
            Action<Card[]> setCards = null!;
            c.Show(Component<CardCarouselApp, CardProps>(new(state, s => setCards = s)), registry);
            var view = (ReactorCarouselView)await Loaded<IView>(c, "carousel");
            await c.WaitFor(() => view.Controller.Port?.Sample() is not null, "the carousel to show", 10000);
            await CarouselSettled(c, view);
            var asked = false;
            ItemBox? askedBox = null;
            NotifyCollectionChangedEventHandler? command = null;
            command = (_, _) =>
            {
                view.Host.Items.CollectionChanged -= command;
                view.Dispatcher.Dispatch(() =>
                {
                    asked = true;
                    askedBox = view.Host.Items.First(b => b.Key == "p3");
                    view.ScrollTo(askedBox, position: ScrollToPosition.Center, animate: true);
                    setCards([new("p1", "p1"), new("p2", "p2"), new("p3", "p3 changed"), new("p4", "p4")]);
                });
            };
            view.Host.Items.CollectionChanged += command;
            setCards([new("p1", "p1"), new("p2", "p2"), new("p3", "p3"), new("p4", "p4")]);
            await c.Drain();
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            var reboxed = askedBox is not null && !view.Host.Items.Contains(askedBox);
            Note($"an item request in the window, then its content changed under its key: re-boxed {reboxed}, reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {WinTrace(view, 16)}");
            Check(asked && reboxed, "the item was asked for in the window and then re-boxed (positive control)");
            Equal("p3", ShownKey(view), "the item request lands on its item, found by its key");
            Equal("2", string.Join(",", state.Reports), "reported once");
            c.Unmount();
        }

        // PR #35's review, H2: two publications whose barriers overlap, the older completing first and the UI thread stalled
        // before the newer one completes. The older completion is obsolete: the hide holds until the newer one, so no frame
        // shows what MAUI's processing of the second change left (its clamp, y2) before the projection to y1.
        {
            CarouselPlacementSeams.Trace = true;
            var (view, state) = await ShowCarouselApp(c, registry, position: 3);
            var sv = CarouselPlatform.Scroller(view);
            var centred = new List<string>();
            var recording = false;
            var stalled = false;
            EventHandler<object> rendering = (_, _) =>
            {
                if (recording) centred.Add(sv.Opacity > 0 ? WinCentredKey(view) : "(hidden)");
            };
            var barriers = 0;
            CarouselPlacementSeams.OnBarrier = () =>
            {
                if (++barriers != 1) return;
                var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
                // The first barrier's completion is queued (low priority); after it a stall; the second publication runs
                // first (normal priority), so its completion is queued after the stall.
                queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                {
                    stalled = true;
                    global::System.Threading.Thread.Sleep(300);
                });
                queue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal, () =>
                {
                    state.SetItems(["y0", "y1", "y2"]);
                    state.SetPosition(1);
                });
            };
            W.Media.CompositionTarget.Rendering += rendering;
            try
            {
                var start = view.Controller.Publications;
                recording = true;
                state.SetItems(["x0", "x1", "x2", "x3", "x4"]);
                await c.WaitFor(() => view.Controller.Publications >= start + 2 && centred.Count >= 20, "two publications and twenty frames", 5000);
            }
            finally
            {
                W.Media.CompositionTarget.Rendering -= rendering;
                CarouselPlacementSeams.OnBarrier = null;
            }
            await CarouselSettled(c, view);
            var visible = centred.Where(k => k != "(hidden)").ToList();
            Note($"overlapping publications, the older barrier first, a stall between: barriers {barriers}, publications {view.Controller.Publications}, frames [{string.Join(",", centred)}], at rest {ShownKey(view)}, reports [{string.Join(",", state.Reports)}]; trace {WinTrace(view, 20)}");
            Check(stalled && barriers >= 2, "two barriers overlapped and the UI thread stalled between their completions (positive control)");
            Check(visible.Count > 0, "a visible frame (positive control)");
            Check(visible.All(k => k == "y1"), $"every visible frame shows the declared item ({string.Join(",", visible.Distinct())})");
            Equal("y1", ShownKey(view), "at rest");
            Equal(0, state.Reports.Count, "nothing reported");
            c.Unmount();
        }
    }

    // ── WCP13: an app command made inside Reactor's own Position setter ──────

    private static async Task WinCarouselOwnCall(FixtureContext c, ElementHandlerRegistry registry)
    {
        foreach (var accept in new[] { true, false })
        {
            // (a) PositionChanged writes Position = 4 during the projection to 2 (queued, drained before the setter returns).
            await OwnCallCase(c, registry, accept, "(a) Position = 4 inside Position = 2", target: 2, expectedReport: "4", expectedShown: accept ? "p4" : "p2",
                (view, arm) => view.PositionChanged += (_, e) => { if (arm() && e.CurrentPosition == 2) view.Position = 4; });
            // (b) the same handler calls ScrollTo(1) during the projection to 3.
            await OwnCallCase(c, registry, accept, "(b) ScrollTo(1) inside Position = 3", target: 3, expectedReport: "1", expectedShown: accept ? "p1" : "p3",
                (view, arm) => view.PositionChanged += (_, e) => { if (arm() && e.CurrentPosition == 3) view.ScrollTo(1, position: ScrollToPosition.Center, animate: true); });
            // (c) Position = 2 during the projection to 2: an equal set, nothing reported.
            await OwnCallCase(c, registry, accept, "(c) Position = 2 inside Position = 2", target: 2, expectedReport: "", expectedShown: "p2",
                (view, arm) => view.PositionChanged += (_, e) => { if (arm() && e.CurrentPosition == 2) view.Position = 2; });
            // (d) CurrentItemChanged writes CurrentItem = p4 during the projection to 2.
            await OwnCallCase(c, registry, accept, "(d) CurrentItem = p4 inside Position = 2", target: 2, expectedReport: "4", expectedShown: accept ? "p4" : "p2",
                (view, arm) => view.CurrentItemChanged += (_, _) => { if (arm() && view.CurrentItem is ItemBox { Key: "p2" }) view.CurrentItem = view.Host.Items[4]; });
        }
    }

    private static async Task OwnCallCase(FixtureContext c, ElementHandlerRegistry registry, bool accept, string name, int target, string expectedReport, string expectedShown,
        Action<ReactorCarouselView, Func<bool>> install)
    {
        CarouselPlacementSeams.Trace = true;
        var (view, state) = await ShowCarouselApp(c, registry, accept);
        view.Owners.Trace = [];
        var requests = new List<string>();
        view.ScrollToRequested += (_, e) => requests.Add($"{e.Index}{(e.IsAnimated ? "a" : "")}");
        var armed = false;
        var fired = 0;
        install(view, () =>
        {
            if (!armed) return false;
            armed = false;
            fired++;
            return true;
        });
        var keys = new List<string>();
        EventHandler<object> rendering = (_, _) => keys.Add(ShownKey(view));
        W.Media.CompositionTarget.Rendering += rendering;
        try
        {
            armed = true;
            state.SetPosition(target);
            await c.Drain();
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
        }
        finally
        {
            W.Media.CompositionTarget.Rendering -= rendering;
        }
        var label = $"{(accept ? "accepted" : "refused")} {name}";
        Note($"{label}: fired {fired}, reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}, frames [{string.Join(",", keys.Distinct())}], app commands {view.Controller.AppCommands}, replays {view.Controller.Replays}, owners skipped MAUI {view.Owners.MauiSkipped} Reactor {view.Owners.ReactorSkipped}; requests [{string.Join(",", requests)}]; owners {WinOwnersTrace(view)}; trace {WinTrace(view, 16)}");
        Equal(1, fired, $"{label}: the app's handler ran inside Reactor's setter (positive control)");
        Equal(expectedReport, string.Join(",", state.Reports), $"{label}: reported once");
        Equal(expectedShown, ShownKey(view), $"{label}: where it rests");
        // WCP13.4: the superseded projection issues no scroll on Windows, so the controller has nothing to re-issue (a
        // re-issue would mean the old target's scroll ran over the app's and was then repaired: device mutant m06).
        Equal(0, view.Controller.Replays, $"{label}: the superseded projection was withheld (no re-issue)");
        if (expectedReport.Length > 0 && accept)
        {
            // Once the app's item showed, no frame headed back to Reactor's superseded target.
            var at = keys.IndexOf(expectedShown);
            Check(at >= 0 && keys.Skip(at).All(k => k == expectedShown || k == "-"), $"{label}: no frame went back to the superseded target ({string.Join(",", keys.Distinct())})");
        }
        c.Unmount();
    }

    // ── WCP2: MAUI's answers quiet; app writes keep their scroll ────────────

    private sealed class QuietHooks
    {
        public bool Installed;
        public Action<MauiCarouselView>? OnHandlerChanging;
        public Action<MauiCarouselView, NotifyCollectionChangedEventArgs>? OnItemsChanged;
    }

    private sealed record QuietProps(CarouselState State, QuietHooks Hooks, int Position);

    private sealed class QuietCarouselApp : Component<QuietProps>
    {
        public override Element Render()
        {
            var (position, setPosition) = UseState(Props.Position);
            var (items, setItems) = UseState(Pages);
            var state = Props.State;
            var hooks = Props.Hooks;
            state.SetPosition = setPosition;
            state.SetItems = setItems;
            return VStack(
                CarouselView(items, k => k, (k, s) => Label(s.IsCurrent ? k + " *" : k).BackgroundColor(Colors.LightBlue), position, p =>
                {
                    state.Reports.Add($"{p}");
                    if (state.Accept) setPosition(p);
                })
                    .AutomationId("carousel").Height(200).Width(300).Ref(state.Ref)
                    .Set<CarouselViewElement, MauiCarouselView>(v =>
                    {
                        // At mount, before the handler: an app's HandlerChanging handler, and an app subscriber on the items
                        // source registered before MAUI's.
                        if (hooks.Installed) return;
                        hooks.Installed = true;
                        v.HandlerChanging += (_, _) => hooks.OnHandlerChanging?.Invoke(v);
                        if (v.ItemsSource is INotifyCollectionChanged source) source.CollectionChanged += (_, e) => hooks.OnItemsChanged?.Invoke(v, e);
                    }));
        }
    }

    private static async Task<(ReactorCarouselView View, CarouselState State, QuietHooks Hooks)> ShowQuiet(FixtureContext c, ElementHandlerRegistry registry, bool accept, Action<QuietHooks>? before = null)
    {
        var state = new CarouselState { Accept = accept };
        var hooks = new QuietHooks();
        before?.Invoke(hooks);
        c.Show(Component<QuietCarouselApp, QuietProps>(new(state, hooks, 0)), registry);
        var view = (ReactorCarouselView)await Loaded<IView>(c, "carousel");
        await c.WaitFor(() => view.Controller.Port?.Sample() is not null, "the carousel's cells to be laid out", 10000);
        await CarouselSettled(c, view);
        return (view, state, hooks);
    }

    private static async Task WinCarouselMauiQuiet(FixtureContext c, ElementHandlerRegistry registry)
    {
        // Refused: MAUI's answer to Reactor's projection. Declared 0 → 3 lands on 3 with one projection.
        {
            var (view, state) = await ShowCarouselApp(c, registry);
            var projections = view.Controller.Projections;
            state.SetPosition(3);
            await c.Drain();
            await CarouselSettled(c, view);
            Note($"declared 0 → 3: shown {ShownKey(view)}, projections {view.Controller.Projections - projections}, neutralized {view.Owners.Neutralized}, owners skipped MAUI {view.Owners.MauiSkipped} Reactor {view.Owners.ReactorSkipped}, MAUI mapped changed {view.Owners.MauiMappedChanged}");
            Equal("p3", ShownKey(view), "declared 0 → 3 lands on 3");
            Equal(1, view.Controller.Projections - projections, "with one projection (MAUI's answer didn't hijack it)");
            Equal(0, state.Reports.Count, "nothing reported");
            Check(view.Owners.Neutralized > 0, "MAUI's Scrolled answer was neutralized during the projection (positive witness)");

            // A touch drag: no frame moves the content more than the finger's step (W54.1's jump under a finger). The content,
            // not the offset: the list's panel re-estimates its extent when a manipulation starts and shifts the offset under
            // unchanged content (212 DIPs, run 48815434666).
            var sv = CarouselPlatform.Scroller(view);
            var list = (WC.ListViewBase)view.Handler!.PlatformView!;
            var offsets = new List<double>();
            var frameTimes = new List<long>();
            // Under the finger only: from the lift on, the snap point's animation moves the content (run 48945193548: 64 DIPs
            // in the frame after the lift).
            // The lift as the injecting thread saw it (PR #38 review): a stalled UI thread hears of it late.
            var dragStart = Stopwatch.GetTimestamp();
            EventHandler<object> rendering = (_, _) =>
            {
                if (CarouselPlatform.LastLiftAt > dragStart || list.ContainerFromIndex(3) is not W.UIElement item) return;
                offsets.Add(-item.TransformToVisual(sv).TransformPoint(default).X);
                frameTimes.Add(Stopwatch.GetTimestamp());
            };
            W.Media.CompositionTarget.Rendering += rendering;
            try
            {
                await CarouselPlatform.Drag(view, new Drag(-120, 600, 600), _ => { }, null);
            }
            finally
            {
                W.Media.CompositionTarget.Rendering -= rendering;
            }
            var maxStep = offsets.Zip(offsets.Skip(1), (a, b) => Math.Abs(b - a)).DefaultIfEmpty(0).Max();
            // Each step beyond the finger's own movement: the injector moves the finger through a UI-thread stall and the
            // direct manipulation follows it on the compositor, so a frame shortly after a stall shows the whole stall's
            // movement (PR #38 verification). The finger's movement is taken from a frame at least three frames and 50 ms
            // before the step: right after a stall the frames come in a burst (several within 6 ms), and the first of them
            // can still show the content where it was (a 500 ms block: 0, then 52 DIPs 8 ms later). A jump is content
            // moving without the finger.
            int Since(int i)
            {
                var j = i - 3;
                while (j > 0 && Stopwatch.GetElapsedTime(frameTimes[j], frameTimes[i]).TotalMilliseconds < 50) j--;
                return Math.Max(0, j);
            }
            // With no frame that far back (a stall before the first rendered frame: the burst opens the recording), the
            // reference is the press: until then the content rested where the finger went down.
            double FingerFrom(int i)
            {
                var j = Since(i);
                return j == 0 && Stopwatch.GetElapsedTime(frameTimes[0], frameTimes[i]).TotalMilliseconds < 50 && CarouselPlatform.LastFrames.Length > 0
                    ? CarouselPlatform.LastFrames[0].X
                    : CarouselPlatform.FingerAt(frameTimes[j]);
            }
            var excess = Enumerable.Range(1, Math.Max(0, offsets.Count - 1))
                .Select(i => (Step: Math.Abs(offsets[i] - offsets[i - 1]), Finger: Math.Abs(CarouselPlatform.FingerAt(frameTimes[i]) - FingerFrom(i)),
                    Ms: Stopwatch.GetElapsedTime(frameTimes[Since(i)], frameTimes[i]).TotalMilliseconds))
                .Select(x => (x.Step, x.Finger, x.Ms, Excess: x.Step - x.Finger))
                .DefaultIfEmpty((Step: 0.0, Finger: 0.0, Ms: 0.0, Excess: 0.0)).MaxBy(x => x.Excess);
            var longestFrameMs = Enumerable.Range(1, Math.Max(0, frameTimes.Count - 1)).Select(i => Stopwatch.GetElapsedTime(frameTimes[i - 1], frameTimes[i]).TotalMilliseconds).DefaultIfEmpty(0).Max();
            var travelled = offsets.Count == 0 ? 0 : offsets.Max() - offsets.Min();
            Note($"a touch drag of 120 DIPs in 600 ms: largest per-frame content move {maxStep:0.#}, the largest beyond the finger's {excess.Excess:0.#} "
                + $"(a step of {excess.Step:0.#} while the finger moved {excess.Finger:0.#} over the {excess.Ms:0} ms before it), the longest frame {longestFrameMs:0} ms, travelled {travelled:0.#}, "
                + $"scroll offset {sv.HorizontalOffset:0.#} (content positions {string.Join(",", offsets.Select(o => o.ToString("0", System.Globalization.CultureInfo.InvariantCulture)).Distinct().Take(40))})");
            Check(travelled >= 60, $"the finger moved the content (positive control: {travelled:0.#} DIPs)");
            Check(CarouselPlatform.LastFrames.Length > 1, "the driver recorded its injected frames (the oracle's input)");
            Check(excess.Excess <= 60, $"no frame jumped the content under the finger: a step of {excess.Step:0.#} while the finger moved {excess.Finger:0.#} over the {excess.Ms:0} ms before it");
            await CarouselSettled(c, view);
            c.Unmount();
        }

        // Accepted, each reported once; in a refusing app then back at the declaration, in an accepting app kept.
        foreach (var accept in new[] { false, true })
        {
            var label = accept ? "accepting" : "refusing";

            // Position = 1 during Reactor's projection to 2 (W70.2), and the projection's target during it (W70.3a).
            foreach (var (write, report, shownAccepting, shownRefusing) in new[] { (1, "1", "p1", "p2"), (2, "", "p2", "p2") })
            {
                CarouselPlacementSeams.Trace = true;
                var (view, state) = await ShowCarouselApp(c, registry, accept);
                view.Owners.Trace = [];
                state.SetPosition(2);
                await c.Drain(1);
                await c.WaitFor(() => view.Controller.Motion == CarouselMotion.OwnProjecting, "Reactor's projection under way", 2000);
                await CarouselPlatform.NextFrame();
                var motionAtWrite = view.Controller.Motion;
                state.Ref.Current!.Position = write;
                // PR #35's review, M10: the write is made while Reactor's projection is under way (W70.2, W70.3a's premise).
                Equal(CarouselMotion.OwnProjecting, motionAtWrite, $"{label}: Position = {write} written during the projection");
                await CarouselSettled(c, view);
                await c.Settle(300);
                await CarouselSettled(c, view);
                Note($"{label}: Position = {write} during the projection to 2: reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}, app commands {view.Controller.AppCommands}, owners skipped MAUI {view.Owners.MauiSkipped} Reactor {view.Owners.ReactorSkipped}; owners {WinOwnersTrace(view)}; trace {WinTrace(view, 16)}");
                Equal(report, string.Join(",", state.Reports), $"{label}: Position = {write} during the projection to 2: reported");
                Equal(accept ? shownAccepting : shownRefusing, ShownKey(view), $"{label}: Position = {write} during the projection to 2: rests");
                c.Unmount();
            }

            // Position = 2 at rest.
            {
                var (view, state) = await ShowCarouselApp(c, registry, accept);
                state.Ref.Current!.Position = 2;
                await CarouselSettled(c, view);
                await c.Settle(300);
                await CarouselSettled(c, view);
                Equal("2", string.Join(",", state.Reports), $"{label}: Position = 2 at rest, reported once");
                Equal(accept ? "p2" : "p0", ShownKey(view), $"{label}: Position = 2 at rest");
                c.Unmount();
            }

            // Position = 4 from an app Scrolled handler installed from HandlerChanging, during a foreign scroll.
            {
                var once = false;
                CarouselPlacementSeams.Trace = true;
                var (view, state, hooks) = await ShowQuiet(c, registry, accept, h => h.OnHandlerChanging = v => v.Scrolled += (_, _) =>
                {
                    if (once || !QuietArmed) return;
                    once = true;
                    v.Position = 4;
                });
                QuietArmed = true;
                try
                {
                    WinForeignScroll(view);
                    try
                    {
                        await CarouselSettled(c, view);
                        await c.Settle(300);
                        await CarouselSettled(c, view);
                    }
                    catch (CheckFailedException)
                    {
                        Note($"{label}: the Scrolled case didn't settle: {CarouselPlatform.State(view)}; trace {WinTrace(view, 30)}");
                        throw;
                    }
                }
                finally
                {
                    QuietArmed = false;
                }
                Note($"{label}: Position = 4 from a Scrolled handler installed in HandlerChanging: ran {once}, reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}, app commands {view.Controller.AppCommands}, owners skipped MAUI {view.Owners.MauiSkipped} Reactor {view.Owners.ReactorSkipped}; owners {WinOwnersTrace(view)}; trace {WinTrace(view, 20)}");
                Check(once, $"{label}: the app's Scrolled handler ran (positive control)");
                Equal("4", string.Join(",", state.Reports), $"{label}: Position = 4 from a Scrolled handler, reported once");
                Equal(accept ? "p4" : "p0", ShownKey(view), $"{label}: Position = 4 from a Scrolled handler");
                c.Unmount();
            }

            // Position = 4 from a PositionChanged handler nested in MAUI's answer to a foreign scroll.
            {
                CarouselPlacementSeams.Trace = true;
                var (view, state) = await ShowCarouselApp(c, registry, accept);
                view.Owners.Trace = [];
                var once = false;
                view.PositionChanged += (_, e) =>
                {
                    if (once || view.Controller.Motion == CarouselMotion.OwnProjecting || e.CurrentPosition == 4) return;
                    once = true;
                    view.Position = 4;
                };
                WinForeignScroll(view);
                await CarouselSettled(c, view);
                await c.Settle(300);
                await CarouselSettled(c, view);
                Note($"{label}: Position = 4 nested in MAUI's answer: ran {once}, reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}, app commands {view.Controller.AppCommands}, owners skipped MAUI {view.Owners.MauiSkipped} Reactor {view.Owners.ReactorSkipped}; owners {WinOwnersTrace(view)}; trace {WinTrace(view, 20)}");
                Check(once, $"{label}: MAUI answered the scroll (positive control)");
                Equal("4", string.Join(",", state.Reports), $"{label}: Position = 4 nested in MAUI's answer, reported once");
                Equal(accept ? "p4" : "p0", ShownKey(view), $"{label}: Position = 4 nested in MAUI's answer");
                c.Unmount();
            }

            // CurrentItem = p4 from a CurrentItemChanged handler nested in MAUI's mapping (queued behind MAUI's own set).
            {
                CarouselPlacementSeams.Trace = true;
                var (view, state) = await ShowCarouselApp(c, registry, accept);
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
                Note($"{label}: CurrentItem = p4 nested in MAUI's mapping: ran {once}, reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}, app commands {view.Controller.AppCommands}, owners skipped MAUI {view.Owners.MauiSkipped} Reactor {view.Owners.ReactorSkipped}; owners {WinOwnersTrace(view)}; trace {WinTrace(view, 20)}");
                Check(once, $"{label}: MAUI's mapping set CurrentItem (positive control)");
                Equal("4", string.Join(",", state.Reports), $"{label}: CurrentItem = p4 nested in MAUI's mapping, reported once");
                Equal(accept ? "p4" : "p0", ShownKey(view), $"{label}: CurrentItem = p4 nested in MAUI's mapping");
                c.Unmount();
            }

            // An app subscriber on the items source, registered before MAUI's, writing CurrentItem during an items change: another
            // item (reported once at the barrier's completion), and the item MAUI's handler then picks (the app's: reported once).
            foreach (var (what, key) in new[] { ("another item", "p4"), ("the item MAUI's handler then picks", "p3") })
            {
                var fired = false;
                CarouselPlacementSeams.Trace = true;
                var (view, state, hooks) = await ShowQuiet(c, registry, accept);
                view.Owners.Trace = [];
                state.SetPosition(2);
                await c.Drain();
                await CarouselSettled(c, view);
                state.Reports.Clear();
                hooks.OnItemsChanged = (v, e) =>
                {
                    if (fired || e.Action != NotifyCollectionChangedAction.Remove) return;
                    fired = true;
                    v.CurrentItem = ((ReactorCarouselView)v).Host.Items.First(b => b.Key == key);
                };
                state.SetItems(["p0", "p1", "p3", "p4"]); // the current item (p2) removed; the declaration stays index 2 ("p3")
                await c.Drain();
                await CarouselSettled(c, view);
                await c.Settle(300);
                await CarouselSettled(c, view);
                var expectedReport = key == "p4" ? "3" : "2";
                Note($"{label}: CurrentItem = {key} ({what}) from an items-source subscriber before MAUI's: ran {fired}, reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; owners {WinOwnersTrace(view)}; trace {WinTrace(view, 16)}");
                Check(fired, $"{label}: the app's items-source subscriber ran (positive control)");
                Equal(key == "p4" ? expectedReport : "", string.Join(",", state.Reports), $"{label}: CurrentItem = {key} ({what}): reported");
                Equal(accept || key == "p3" ? key : "p3", ShownKey(view), $"{label}: CurrentItem = {key} ({what}): rests");
                c.Unmount();
            }
        }

        // PR #35's review, M1: a looping list rests within its offset's resolution of a projection's target (up to 4 DIPs off,
        // AB2), not within 0.5 DIP. The projection's neutralization of MAUI's Scrolled ends at its landing: a scroll that isn't
        // Reactor's right after it (inside the pending signal's 1.5 s bound) has MAUI's Position follow, so the app's write of
        // the old position afterwards is a change MAUI maps, not an equal set it drops.
        {
            CarouselPlacementSeams.Trace = true;
            var (view, state) = await ShowCarouselApp(c, registry, accept: true, loop: true);
            var port = WinPortOf(view);
            var sv = CarouselPlatform.Scroller(view);
            // At 9.8e7 the offset's step is 8 DIPs and a page is 300 (4 mod 8): project the number of pages whose target
            // offset is off that step (one page from a start on it, two from a start 4 off it), so the projection rests off.
            var startOffset = sv.HorizontalOffset;
            var pages = Math.Abs((startOffset + sv.ViewportWidth) % 8) > 0.5 ? 1 : 2;
            var projectedTarget = startOffset + pages * sv.ViewportWidth;
            var started = Stopwatch.StartNew();
            state.SetPosition(pages);
            await c.Drain();
            // Landed as the scroll viewer shows it, not as the controller sees it: with a 0.5 DIP landing the controller stays
            // projecting until the pending signal's bound, which is what the case looks for.
            await c.WaitFor(() => port.Sample() is { Aligned: true, Moving: false } s && s.Shown == pages, $"the projection to {pages} landed", 3000);
            var landedAfter = started.ElapsedMilliseconds;
            await c.Settle(100);
            var offAfterProjection = sv.HorizontalOffset - projectedTarget;
            sv.ChangeView(sv.HorizontalOffset + sv.ViewportWidth, null, null, false); // a foreign scroll to the next item
            await c.WaitFor(() => state.Reports.Count > 0, "the foreign scroll's rest to be reported", 3000);
            await CarouselSettled(c, view);
            var mauiAfterScroll = view.Position;
            state.Ref.Current!.Position = pages;
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"Loop: projected {pages} page(s) from {startOffset:0.#} to {projectedTarget:0.#} (landed after {landedAfter} ms at {projectedTarget + offAfterProjection:0.#}, {offAfterProjection:0.#} off), a foreign scroll, then the ref's Position = {pages}: MAUI's Position after the scroll {mauiAfterScroll}; reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {WinTrace(view, 16)}");
            Check(landedAfter < 1500, $"Loop: the foreign scroll comes inside the pending signal's bound (positive control: {landedAfter} ms)");
            Check(Math.Abs(offAfterProjection) > 0.5, $"Loop: the projection rests off its target by the offset's resolution (the case's premise: {offAfterProjection:0.#} from {projectedTarget:0.#})");
            Equal($"{pages + 1}", state.Reports.FirstOrDefault(), "Loop: the foreign scroll's rest reported");
            Equal(pages + 1, mauiAfterScroll, "Loop: MAUI's Position followed the foreign scroll (its Scrolled answer no longer neutralized)");
            Equal($"{pages + 1},{pages}", string.Join(",", state.Reports), $"Loop: the ref's Position = {pages} afterwards is a command, reported once");
            Equal($"p{pages}", ShownKey(view), "Loop: and lands");
            c.Unmount();
        }
    }

    private static bool QuietArmed;

    // A scroll that isn't Reactor's: the scroll viewer animated to the third item, as W70.4 did.
    private static void WinForeignScroll(ReactorCarouselView view)
    {
        var sv = CarouselPlatform.Scroller(view);
        sv.ChangeView(2 * sv.ViewportWidth, null, null, false);
    }

    // ── WCP8: layout changes apply ──────────────────────────────────────────

    private sealed record Card(string Key, string Text);

    private sealed record CardProps(CarouselState State, Action<Action<Card[]>> Expose);

    private sealed class CardCarouselApp : Component<CardProps>
    {
        public override Element Render()
        {
            var (position, setPosition) = UseState(0);
            var (cards, setCards) = UseState<Card[]>([new("p0", "p0"), new("p1", "p1"), new("p2", "p2"), new("p3", "p3"), new("p4", "p4")]);
            var state = Props.State;
            state.SetPosition = setPosition;
            Props.Expose(setCards);
            return VStack(
                CarouselView(cards, k => k.Key, (k, s) => Label(k.Text).AutomationId("cell-" + k.Key).BackgroundColor(Colors.LightBlue), position, p =>
                {
                    state.Reports.Add($"{p}");
                    if (state.Accept) setPosition(p);
                })
                    .AutomationId("carousel").Height(200).Width(300).Ref(state.Ref));
        }
    }

    private sealed record LayoutProps(CarouselState State, Action<Action<bool>, Action<double>> Expose, Action<Action<Thickness?>>? ExposePeek = null);

    private sealed class LayoutCarouselApp : Component<LayoutProps>
    {
        public override Element Render()
        {
            var (position, setPosition) = UseState(4);
            var (loop, setLoop) = UseState(false);
            var (spacing, setSpacing) = UseState(0.0);
            var (peek, setPeek) = UseState<Thickness?>(null);
            var state = Props.State;
            state.SetPosition = setPosition;
            Props.Expose(setLoop, setSpacing);
            Props.ExposePeek?.Invoke(setPeek);
            return VStack(
                (CarouselView(Pages, k => k, (k, s) => Label(s.IsCurrent ? k + " *" : k).AutomationId("cell-" + k).BackgroundColor(Colors.LightBlue), position, p =>
                {
                    state.Reports.Add($"{p}");
                    if (state.Accept) setPosition(p);
                }) with { Loop = loop, ItemSpacing = spacing, PeekAreaInsets = peek })
                    .AutomationId("carousel").Height(200).Width(300).Ref(state.Ref));
        }
    }

    // The run's loop swipes and how many were made again (reported by CarouselView_OwnershipPremise_Windows, the run's last
    // carousel fixture: verification round 3, Y4).
    private static int s_loopSwipes;
    private static int s_loopSwipeRetries;

    // A swipe on a looping carousel at its ~9.8e7 DIP offsets. DirectManipulation sometimes engaged late and the content
    // moved under half a page (88–128 DIPs for 240: gates 49011858618, 49017626253, 49033461007), so it aligned back to the
    // same item: a swipe that didn't happen as one. Verification round 3, Y4: the retry is qualified by a witness of the
    // input's delivery independent of the product's verdict: the furthest the scroll viewer's ViewChanging carried the
    // content from the swipe's start (DirectManipulationStarted is noted: plain MAUI's content moved without it, W76). Only a
    // gesture the scroll viewer carried under half a page is made again, twice at most (plain MAUI shows such short carries
    // too: 63–86 DIPs for 240, W76); a gesture it carried half a page or more that aligned back is returned as it is, and
    // fails the caller's check.
    private static async Task<List<string>> LoopSwipe(FixtureContext c, ReactorCarouselView view, double dx)
    {
        var marks = new List<string>();
        var sv = CarouselPlatform.Scroller(view);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var before = sv.HorizontalOffset;
            var shownBefore = ShownKey(view);
            var lifted = double.NaN;
            var manipulated = false;
            var carried = 0.0;
            var reanchored = 0;
            EventHandler<object> started = (_, _) => manipulated = true;
            EventHandler<WC.ScrollViewerViewChangingEventArgs> changing = (_, e) =>
            {
                var d = Math.Abs(e.NextView.HorizontalOffset - before);
                // The panel re-anchoring the offset under unchanged content (by millions of DIPs) isn't travel.
                if (d > 5 * sv.ViewportWidth) reanchored++;
                else carried = Math.Max(carried, d);
            };
            sv.DirectManipulationStarted += started;
            sv.ViewChanging += changing;
            s_loopSwipes++;
            try
            {
                await CarouselPlatform.Drag(view, new Drag(dx, 400, 200), m =>
                {
                    marks.Add(m);
                    if (m.StartsWith("finger up", StringComparison.Ordinal)) lifted = sv.HorizontalOffset;
                }, null);
                await CarouselSettled(c, view);
            }
            finally
            {
                sv.DirectManipulationStarted -= started;
                sv.ViewChanging -= changing;
            }
            var travelled = Math.Abs(lifted - before);
            // Half a page and the offset's resolution on each side (at the looping offsets, offsets are 8 DIPs apart: AB2), so a
            // carry at half a page, where either item is the nearest within that resolution, isn't judged (gate 49072598957:
            // carried 160, the item 152 off, aligned back).
            // The page is the pitch: the viewport less both peeks (verification round 4, Z2: with peeks, half the viewport let a
            // delivered swipe past half the pitch count as undelivered and be made again).
            var pitch = CarouselPaging.Pitch(sv.ViewportWidth, view.PeekAreaInsets.Left, view.PeekAreaInsets.Right);
            var delivery = pitch / 2 + 2 * CarouselPaging.AlignTolerance(before);
            var delivered = carried >= delivery;
            marks.Add($"travelled {travelled:0} at the lift; manipulation {manipulated}, carried {carried:0} of {delivery:0} (half the pitch {pitch:0} and the offset's resolution){(reanchored > 0 ? $", re-anchored {reanchored}" : "")}");
            // Made again only when it moved nothing (the item shown is the one before; not by the offset: at these offsets the
            // panel re-anchors it under unchanged content, 49033461007) and the witness says the input wasn't delivered as a swipe.
            if (ShownKey(view) != shownBefore || attempt == 2) break;
            if (delivered)
            {
                marks.Add("aligned back to the same item after a delivered swipe: not made again");
                break;
            }
            s_loopSwipeRetries++;
            marks.Add("not delivered as a swipe (the scroll viewer carried it under half a page and the offset's resolution): made again");
        }
        return marks;
    }

    private static async Task WinCarouselLayoutChange(FixtureContext c, ElementHandlerRegistry registry)
    {
        CarouselPlacementSeams.Trace = true;
        var state = new CarouselState { Accept = true };
        Action<bool> setLoop = null!;
        Action<double> setSpacing = null!;
        Action<Thickness?> setPeek = null!;
        c.Show(Component<LayoutCarouselApp, LayoutProps>(new(state, (l, s) => { setLoop = l; setSpacing = s; }, p => setPeek = p)), registry);
        var view = (ReactorCarouselView)await Loaded<IView>(c, "carousel");
        await c.WaitFor(() => view.Controller.Port?.Sample() is not null, "the carousel to show", 10000);
        await CarouselSettled(c, view);
        var countBefore = ((WC.ListViewBase)view.Handler!.PlatformView!).Items.Count;

        // Verification round 1, S1 (AB31): MAUI applies Loop and the spacing only when it creates its list, and only its
        // creation centres a looping list in its range; a change of either remounts the carousel. The new view is placed at
        // the declared item from its first frame (every visible frame shows it), nothing is reported, and the list sits in the
        // middle of its loop range (WCP-R1 closed: before, it sat about 10 items from the range's start). The swipe comes as
        // soon as the new list is shown (the earliest a user can touch it).
        async Task<ReactorCarouselView> Remounted(ReactorCarouselView old, string what)
        {
            await c.WaitFor(() => state.Ref.Current is ReactorCarouselView now && !ReferenceEquals(now, old) && WinPortOf(now) is { Ready: true, Placing: false },
                $"{what}: the remounted carousel shown", 5000);
            return (ReactorCarouselView)state.Ref.Current!;
        }
        var old = view;
        var oldPort = WinPortOf(old);
        var frames = new WinCarouselFrames(() => state.Ref.Current);
        setLoop(true);
        await c.Drain();
        view = await Remounted(old, "Loop on");
        // The frames after its reveal (the first visible ones of the new carousel).
        for (var i = 0; i < 3; i++) await CarouselPlatform.NextFrame();
        frames.Dispose();
        var visible = frames.Visible.ToList();
        var list = (WC.ListViewBase)view.Handler!.PlatformView!;
        var raw = WinPortOf(view).ShownRaw ?? -1;
        Note($"Loop on: remounted {!ReferenceEquals(old, view)}, the old port retired {oldPort.Disposed}; items {countBefore} → {list.Items.Count}; shown {ShownKey(view)}, index {raw} in the loop range; frames {frames.Describe()}; reports [{string.Join(",", state.Reports)}]; trace {WinTrace(view, 20)}");
        Check(!ReferenceEquals(old, view) && oldPort.Disposed, "Loop on: a new carousel, the old one's port retired");
        Check(list.Items.Count > Pages.Length, $"Loop on: the list loops (items {list.Items.Count})");
        Check(raw > list.Items.Count / 4 && raw < list.Items.Count * 3 / 4, $"Loop on: the list sits in the middle of its loop range (index {raw} of {list.Items.Count})");
        Check(frames.Frames.Any(f => !f.Hidden && ReferenceEquals(f.View, view)), "Loop on: a visible frame of the new carousel was captured (positive control)");
        Check(visible.All(k => k == "p4"), $"Loop on: every visible frame shows the declared item ({string.Join(",", visible.Distinct())})");
        Equal("p4", ShownKey(view), "Loop on: the declared item shown");
        Equal(0, state.Reports.Count, "Loop on: nothing reported");
        // The swipe after the new carousel settled. The rebuild window a swipe "at once" probed (WCP-R1, W73) is gone with
        // the remount; a swipe within ~200 ms of a new native's reveal lost its first 100+ DIPs to DirectManipulation's
        // late start in 2 of 6 gate runs (verification round 2: 49004873610, 49011858618), the touch's, not the port's.
        await CarouselSettled(c, view);
        await c.Settle(300);
        await CarouselSettled(c, view);
        // Settled on its own, nothing moved it off the declared item after the reveal (the panel re-anchors its offset about
        // 150 ms after a remount's reveal, under the same item).
        Note($"Loop on, settled: reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {WinTrace(view, 8)}");
        Equal("p4", ShownKey(view), "Loop on: still the declared item once settled");
        Equal(0, state.Reports.Count, "Loop on: nothing reported once settled");
        var marks = await LoopSwipe(c, view, -240);
        Note($"Loop on, a swipe from the last item: reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; drag [{string.Join("; ", marks)}]; trace {WinTrace(view, 20)}");
        Equal("0", string.Join(",", state.Reports), "Loop on: a swipe from the last item shows item 0");
        Equal("p0", ShownKey(view), "Loop on: item 0");
        var backMarks = await LoopSwipe(c, view, 240);
        Note($"Loop on, a swipe back: reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; drag [{string.Join("; ", backMarks)}]; trace {WinTrace(view, 14)}");
        Equal("0,4", string.Join(",", state.Reports), "Loop on: a swipe back from item 0 shows item 4");
        Equal("p4", ShownKey(view), "Loop on: item 4");
        state.SetPosition(0);
        await c.Drain();
        await CarouselSettled(c, view);
        state.Reports.Clear();

        // Verification round 2, W1: a peek change on a looping carousel (MAUI's rebuild without centring) remounts too.
        old = view;
        var peekFrames = new WinCarouselFrames(() => state.Ref.Current);
        setPeek(new Thickness(30, 0, 30, 0));
        await c.Drain();
        view = await Remounted(old, "peek 30");
        for (var i = 0; i < 3; i++) await CarouselPlatform.NextFrame();
        peekFrames.Dispose();
        var peekVisible = peekFrames.Visible.ToList();
        list = (WC.ListViewBase)view.Handler!.PlatformView!;
        raw = WinPortOf(view).ShownRaw ?? -1;
        Note($"peek 30 on the looping carousel: remounted {!ReferenceEquals(old, view)}; index {raw} of {list.Items.Count}; frames {peekFrames.Describe()}; reports [{string.Join(",", state.Reports)}]");
        Check(!ReferenceEquals(old, view), "peek 30: a new carousel");
        Check(peekFrames.Frames.Any(f => !f.Hidden && ReferenceEquals(f.View, view)), "peek 30: a visible frame of the new carousel was captured (positive control)");
        Check(raw > list.Items.Count / 4 && raw < list.Items.Count * 3 / 4, $"peek 30: the list sits in the middle of its loop range (index {raw} of {list.Items.Count})");
        Check(peekVisible.All(k => k == "p0"), $"peek 30: every visible frame shows the declared item ({string.Join(",", peekVisible.Distinct())})");
        Equal(0, state.Reports.Count, "peek 30: nothing reported");
        await CarouselSettled(c, view);
        await c.Settle(300);
        await CarouselSettled(c, view);
        Equal("p0", ShownKey(view), "peek 30: still the declared item once settled");
        Equal(0, state.Reports.Count, "peek 30: nothing reported once settled");
        await LoopSwipe(c, view, 240);
        Note($"peek 30, a swipe back from item 0: reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}");
        Equal("4", string.Join(",", state.Reports), "peek 30: a swipe back from item 0 wraps to item 4");
        // Verification round 4, Z2: a short swipe past half the pitch (240 with peeks of 30) and under half the viewport (300)
        // plus the offset's resolution (it carries about 150-160 DIPs at the lift): delivered, it moves on (from 4 to 0,
        // wrapping). The witness judges it by the pitch (half the viewport took it for undelivered and made it again).
        await CarouselSettled(c, view);
        var shortMarks = await LoopSwipe(c, view, -150);
        Note($"peek 30, a short swipe forward (150 DIPs): reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; drag [{string.Join("; ", shortMarks)}]");
        Equal("4,0", string.Join(",", state.Reports), "peek 30: a swipe past half the pitch moves on");
        Equal("p0", ShownKey(view), "peek 30: item 0");
        state.SetPosition(0);
        await c.Drain();
        await CarouselSettled(c, view);
        state.Reports.Clear();

        old = view;
        setSpacing(10);
        await c.Drain();
        view = await Remounted(old, "ItemSpacing 10");
        await CarouselSettled(c, view);
        list = (WC.ListViewBase)view.Handler!.PlatformView!;
        var container = WinUITree.Walk(list).OfType<WC.ListViewItem>().FirstOrDefault();
        Note($"ItemSpacing 10: remounted {!ReferenceEquals(old, view)}; a container's padding {container?.Padding}; shown {ShownKey(view)}; reports [{string.Join(",", state.Reports)}]");
        Equal(5.0, container?.Padding.Left ?? -1, "ItemSpacing 10: the container's padding is 5 on each side");
        Equal("p0", ShownKey(view), "ItemSpacing 10: the declared item shown");
        Equal(0, state.Reports.Count, "ItemSpacing 10: nothing reported");
        c.Unmount();
    }

    // ── Verification round 1, V1: an app's request while motion is in flight ─────────────────────────────────────────

    private static async Task WinCarouselAppScrollInFlight(FixtureContext c, ElementHandlerRegistry registry)
    {
        // (a0) In the turn Reactor's projection to 3 is issued, before its animation moves, the app asks for the item
        // shown (0): the list is exactly there, so the request "changes nothing" by offset, yet the projection would carry the
        // list away; in flight it is issued.
        {
            var (view, state) = await ShowCarouselApp(c, registry, accept: true);
            var port = WinPortOf(view);
            var sv = CarouselPlatform.Scroller(view);
            var offsetAtCommand = double.NaN;
            var commanded = false;
            void Command()
            {
                if (commanded) return;
                if (!port.ScrollPending)
                {
                    view.Dispatcher.Dispatch(Command);
                    return;
                }
                commanded = true;
                offsetAtCommand = sv.HorizontalOffset;
                state.Ref.Current!.ScrollTo(0, position: ScrollToPosition.Center, animate: true);
            }
            state.SetPosition(3);
            view.Dispatcher.Dispatch(Command);
            await c.WaitFor(() => commanded, "the projection to 3 issued", 3000);
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"(a0) ScrollTo(0) in the projection's turn (offset {offsetAtCommand:0.#}): reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {WinTrace(view, 10)}");
            Check(Math.Abs(offsetAtCommand) <= CarouselPaging.AlignTolerance(0), $"the list hadn't moved yet (the request's offset change is none: {offsetAtCommand:0.#})");
            Equal("0", string.Join(",", state.Reports), "(a0) the app's command is reported once");
            Equal("p0", ShownKey(view), "(a0) and lands");
            c.Unmount();
        }

        // (a) The frame after Reactor's projection to 3 starts, the app asks for the item still centred (0): issued, it
        // retargets the animation; short-circuited as a no-op, the projection carried the list to 3 and the command was lost.
        {
            var (view, state) = await ShowCarouselApp(c, registry, accept: true);
            var port = WinPortOf(view);
            var sv = CarouselPlatform.Scroller(view);
            // At the first frame the projection is on its way, the app asks for the item centred there (item 0 unless the
            // animation already passed half a page).
            int? commanded = null;
            var offsetAtCommand = double.NaN;
            EventHandler<object> rendering = (_, _) =>
            {
                if (commanded is not null || !port.ScrollPending || port.Sample() is not { } now) return;
                commanded = now.Shown;
                offsetAtCommand = sv.HorizontalOffset;
                state.Ref.Current!.ScrollTo(now.Shown, position: ScrollToPosition.Center, animate: true);
            };
            W.Media.CompositionTarget.Rendering += rendering;
            try
            {
                state.SetPosition(3);
                await c.WaitFor(() => commanded is not null, "the projection to 3 to start", 3000);
            }
            finally
            {
                W.Media.CompositionTarget.Rendering -= rendering;
            }
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"(a) ScrollTo({commanded}) at the first frame of the projection to 3 (offset {offsetAtCommand:0.#}): reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {WinTrace(view, 12)}");
            Check(commanded is 0 or 1, $"the command is for an item the projection was leaving (positive control: {commanded} at offset {offsetAtCommand:0.#})");
            Equal($"{commanded}", string.Join(",", state.Reports), "(a) the app's command is reported once");
            Equal($"p{commanded}", ShownKey(view), "(a) and lands");
            c.Unmount();
        }

        // (c) Verification round 2, W7: Reactor's declared change as a jump, held short of its target by the panel's estimated
        // end (the controller asks it again): the app asks for the item shown there. Motion is still to come, so the request
        // is issued; taken as a no-op, the next ask carried the list to 4 and the command was lost.
        {
            var (view, state) = await ShowCarouselApp(c, registry, accept: true, animated: false);
            var port = WinPortOf(view);
            int? commanded = null;
            var heldShort = false;
            void Command()
            {
                if (commanded is not null) return;
                if (!port.OwnJumpShortNow || port.Sample() is not { } now)
                {
                    if (!port.ScrollPending && view.Controller.Motion != CarouselMotion.OwnProjecting) return;
                    view.Dispatcher.Dispatch(Command);
                    return;
                }
                heldShort = true;
                commanded = now.Shown;
                state.Ref.Current!.ScrollTo(now.Shown, position: ScrollToPosition.Center, animate: true);
            }
            state.SetPosition(4);
            view.Dispatcher.Dispatch(Command);
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"(c) a jump to 4 held short: observed {heldShort}, ScrollTo({commanded}) there; reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {WinTrace(view, 12)}");
            if (heldShort && commanded != 4)
            {
                Equal($"{commanded}", string.Join(",", state.Reports), "(c) the app's command is reported once");
                Equal($"p{commanded}", ShownKey(view), "(c) and lands");
            }
            else Note("(c) inconclusive: the jump wasn't held short on this run");
            c.Unmount();
        }

        // (d) Verification round 3, Y3: a final ViewChanged whose dispatch aborted between the opener and the closer (as a throw
        // in MAUI's handler leaves it). The app's next request, made after that dispatch and before any other event, isn't
        // taken as made inside it (its own first final would be skipped as "being dispatched").
        {
            var (view, state) = await ShowCarouselApp(c, registry, accept: true);
            var port = WinPortOf(view);
            bool? skips = null;
            try
            {
                CarouselPlacementSeams.AbortedFinalDispatch = false;
                CarouselPlacementSeams.AbortFinalDispatchOnce = true;
                state.Ref.Current!.ScrollTo(1, position: ScrollToPosition.Center, animate: true);
                await c.WaitFor(() => !CarouselPlacementSeams.AbortFinalDispatchOnce, "(d) a final ViewChanged, its closer skipped", 3000);
                state.Ref.Current!.ScrollTo(3, position: ScrollToPosition.Center, animate: true);
                skips = port.AppScrollSkipsFinal;
            }
            finally
            {
                CarouselPlacementSeams.AbortFinalDispatchOnce = false;
            }
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"(d) a dispatch aborted before its closer (the flag set then: {CarouselPlacementSeams.AbortedFinalDispatch}), then ScrollTo(3): skips its first final {skips}; reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {WinTrace(view, 12)}");
            Check(CarouselPlacementSeams.AbortedFinalDispatch, "(d) the in-dispatch flag was set when its closer didn't run (positive control)");
            Equal(false, skips, "(d) the next request isn't taken as made inside the aborted dispatch");
            // The second command came before the first scroll's rest was sampled: the first is superseded, as two commands
            // in a row are (only 3 is reported; 1 too if a frame at rest came between them).
            Check(state.Reports.LastOrDefault() == "3" && state.Reports.Count(r => r == "3") == 1, $"(d) the second command reported once, last ({string.Join(",", state.Reports)})");
            Equal("p3", ShownKey(view), "(d) and the second lands");
            c.Unmount();
        }

        // (b) Two identical animated requests in one turn, before the first moves, with a transaction waiting for the rest:
        // WinUI refuses the second (the imminent view's target); the scroll stays on its way, so no false rest publishes the
        // transaction over it.
        {
            var (view, state) = await ShowCarouselApp(c, registry, accept: true);
            state.Ref.Current!.ScrollTo(3, position: ScrollToPosition.Center, animate: true);
            state.Ref.Current!.ScrollTo(3, position: ScrollToPosition.Center, animate: true);
            state.SetItems([.. Pages, "p5"]);
            await c.Drain();
            var pendingAfter = view.Controller.TransactionPending;
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"(b) two ScrollTo(3) in one turn, then an items change: transaction pending after the turn {pendingAfter}; reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}, items {view.Host.Items.Count}; trace {WinTrace(view, 14)}");
            Check(pendingAfter, "(b) the items change waited for the rest (positive control)");
            Equal("3", string.Join(",", state.Reports), "(b) the app's command is reported once");
            Equal("p3", ShownKey(view), "(b) and lands");
            Equal(6, view.Host.Items.Count, "(b) the items published at the rest");
            c.Unmount();
        }
    }

    // ── The carousel's natives are collected after unmount (flake-hunter's census: 62 of 66 ports and lists held natively) ──

    private const int CollectedCarousels = 6;

    // One Reactor carousel mounted, placed, a declared change projected, then unmounted: weak references to what it made.
    // A separate method, so nothing of it stays in the fixture's own state machine.
    private static async Task<(WeakReference Port, WeakReference View, WeakReference List, string Trace)> MountAndUnmountReactorCarousel(FixtureContext c, ElementHandlerRegistry registry, int i)
    {
        var (view, state) = await ShowCarouselApp(c, registry, accept: true, position: i % Pages.Length);
        await CarouselSettled(c, view);
        state.SetPosition((i + 2) % Pages.Length);
        await c.Drain();
        await CarouselSettled(c, view);
        var port = view.Controller.Port;
        var list = view.Handler?.PlatformView;
        Check(port is WinUICarouselPort && list is WC.ListViewBase, $"carousel {i}: Reactor's port on MAUI's list (positive control)");
        var refs = (new WeakReference(port), new WeakReference(view), new WeakReference(list), $"{ShownKey(view)}");
        c.Unmount();
        await c.Drain();
        await c.Settle(200);
        return refs;
    }

    // The same native list through plain MAUI's carousel (no Reactor handler or port), its handler disconnected as Reactor's is.
    private static async Task<WeakReference> MountAndUnmountPlainCarousel(FixtureContext c)
    {
        var plain = new MauiCarouselView { ItemsSource = Pages, HeightRequest = 200, WidthRequest = 300, ItemTemplate = new DataTemplate(() => { var l = new Microsoft.Maui.Controls.Label(); l.SetBinding(Microsoft.Maui.Controls.Label.TextProperty, "."); return l; }) };
        c.ShowNative(new VerticalStackLayout { Children = { plain } });
        await c.WaitFor(() => plain.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the plain carousel to load", 10000);
        await c.Settle(500);
        plain.Position = 2;
        await c.Settle(600);
        var list = new WeakReference(plain.Handler!.PlatformView);
        c.ShowNative(new VerticalStackLayout());
        await c.Settle(200);
        plain.Handler?.DisconnectHandler();
        await c.Settle(200);
        return list;
    }

    private static async Task CollectFully(FixtureContext c)
    {
        // XAML releases its references to unloaded elements on the UI thread, between frames: collect, let frames run, again.
        for (var k = 0; k < 4; k++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            for (var f = 0; f < 3; f++) await CarouselPlatform.NextFrame();
            await c.Settle(150);
        }
    }

    private static async Task WinCarouselCollected(FixtureContext c, ElementHandlerRegistry registry)
    {
        // Positive control: plain MAUI's carousels, the same native list type, are collected once unmounted and collected.
        var plain = new List<WeakReference>();
        for (var i = 0; i < CollectedCarousels; i++) plain.Add(await MountAndUnmountPlainCarousel(c));
        c.Unmount();
        await CollectFully(c);
        var plainAlive = plain.Count(w => w.IsAlive);

        var reactor = new List<(WeakReference Port, WeakReference View, WeakReference List, string Shown)>();
        for (var i = 0; i < CollectedCarousels; i++) reactor.Add(await MountAndUnmountReactorCarousel(c, registry, i));
        await CollectFully(c);
        var ports = reactor.Count(r => r.Port.IsAlive);
        var views = reactor.Count(r => r.View.IsAlive);
        var lists = reactor.Count(r => r.List.IsAlive);
        Note($"after {CollectedCarousels} mounts each and forced collections: plain MAUI's lists alive {plainAlive}; Reactor's ports alive {ports}, views {views}, native lists {lists} (shown at unmount [{string.Join(",", reactor.Select(r => r.Shown))}])");
        Equal(0, plainAlive, "plain MAUI's unmounted carousels are collected (positive control: the instrument sees a collection)");
        Equal(0, ports, "Reactor's unmounted carousels' ports are collected");
        Equal(0, lists, "and their native lists");
        Equal(0, views, "and their views");
    }

    // ── Verification round 1, S2: the carousel's Windows handler without UseReactor() ─────────────────────────────────

    // MAUI's handlers as an app without UseReactor() has them: MAUI's own CarouselViewHandler for Reactor's carousel.
    private sealed class WithoutReactorHandlers(IMauiHandlersFactory inner) : IMauiHandlersFactory
    {
        public IElementHandler? GetHandler(Type type) =>
            typeof(ReactorCarouselView).IsAssignableFrom(type) ? new Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler() : inner.GetHandler(type);

        public IElementHandler? GetHandler<T>() where T : IElement => GetHandler(typeof(T));

        public Type? GetHandlerType(Type iview) =>
            typeof(ReactorCarouselView).IsAssignableFrom(iview) ? typeof(Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler) : inner.GetHandlerType(iview);

        public IMauiHandlersCollection GetCollection() => inner.GetCollection();

        public object? GetService(Type serviceType) => inner.GetService(serviceType);
    }

    private sealed class WithoutReactorServices(IServiceProvider inner, IMauiHandlersFactory handlers) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IMauiHandlersFactory) ? handlers : inner.GetService(serviceType);
    }

    private static async Task WinCarouselWithoutUseReactor(FixtureContext c, ElementHandlerRegistry registry)
    {
        // A Reactor tree in a ReactorView whose MAUI context resolves handlers as an app without UseReactor() does, shown in a
        // WinUI popup over the test page (no MAUI window: the view is given its services). With the binding, the carousel gets Reactor's handler ahead of MAUI's ToHandler (a
        // port, placed at the declared item, projecting a declared change); with it off (the positive control), MAUI's own.
        c.Show(Label("host").AutomationId("host"));
        var host = await Loaded<IView>(c, "host");
        var real = host.Handler!.MauiContext!;
        var hostNative = (W.FrameworkElement)host.Handler!.PlatformView!;
        await c.WaitFor(() => hostNative.IsLoaded && hostNative.XamlRoot is not null, "the host label loaded", 10000);
        var xamlRoot = hostNative.XamlRoot;
        var context = new MauiContext(new WithoutReactorServices(real.Services, new WithoutReactorHandlers(real.Handlers)));
        foreach (var bound in new[] { false, true })
        {
            CarouselHandlerBinding.Disabled = !bound;
            var assigned = CarouselHandlerBinding.Assigned;
            CarouselPlacementSeams.Trace = true;
            var state = new CarouselState { Accept = true };
            var reactorView = new Microsoft.UI.Reactor.Maui.Hosting.ReactorView(Component<CarouselApp, CarouselProps>(new(state, Pages, 2)), registry, real.Services)
            {
                WidthRequest = 320,
                HeightRequest = 260,
            };
            var popup = new WC.Primitives.Popup { XamlRoot = xamlRoot, HorizontalOffset = 10, VerticalOffset = 10 };
            try
            {
                popup.Child = (W.FrameworkElement)reactorView.ToPlatform(context);
                popup.IsOpen = true;
                try
                {
                    await c.WaitFor(() => state.Ref.Current is ReactorCarouselView { Handler.PlatformView: W.FrameworkElement { IsLoaded: true } }, "the carousel loaded in the popup", 10000);
                }
                catch (CheckFailedException)
                {
                    var carousel = state.Ref.Current;
                    Note($"binding {(bound ? "on" : "off")}: popup open {popup.IsOpen}, child loaded {(popup.Child as W.FrameworkElement)?.IsLoaded}, size {(popup.Child as W.FrameworkElement)?.ActualWidth:0}x{(popup.Child as W.FrameworkElement)?.ActualHeight:0}; ReactorView mounted {reactorView.IsMounted}, content {reactorView.Content?.GetType().Name ?? "none"} (handler {reactorView.Content?.Handler?.GetType().Name ?? "none"}); carousel {carousel?.GetType().Name ?? "none"}, its parent {(carousel as Microsoft.Maui.Controls.Element)?.Parent?.GetType().Name ?? "none"}, handler {carousel?.Handler?.GetType().Name ?? "none"}, native {carousel?.Handler?.PlatformView?.GetType().Name ?? "none"} loaded {(carousel?.Handler?.PlatformView as W.FrameworkElement)?.IsLoaded}");
                    throw;
                }
                var view = (ReactorCarouselView)state.Ref.Current!;
                var handler = view.Handler?.GetType().Name ?? "none";
                if (!bound)
                {
                    Note($"binding off (positive control): handler {handler}, port {view.Controller.Port?.GetType().Name ?? "none"}");
                    Equal("CarouselViewHandler", handler, "binding off: MAUI's own handler (positive control: the context resolves no Reactor handler)");
                    Check(view.Controller.Port is null, "binding off: no port");
                    continue;
                }
                await c.WaitFor(() => view.Controller.Port is WinUICarouselPort { Ready: true }, "the port placed", 10000);
                await CarouselSettled(c, view);
                var shownFirst = ShownKey(view);
                state.SetPosition(4);
                await c.Drain();
                await CarouselSettled(c, view);
                Note($"binding on: handler {handler}, given ahead {CarouselHandlerBinding.Assigned - assigned}, first shown {shownFirst}, after a declared 4 {ShownKey(view)}, reports [{string.Join(",", state.Reports)}]; trace {WinTrace(view, 10)}");
                Equal(nameof(ReactorCarouselViewHandler), handler, "binding on: Reactor's handler without UseReactor()");
                Equal(1, CarouselHandlerBinding.Assigned - assigned, "binding on: given ahead of MAUI's ToHandler, once");
                Equal("p2", shownFirst, "binding on: placed at the declared item");
                Equal("p4", ShownKey(view), "binding on: a declared change is projected");
                Equal(0, state.Reports.Count, "binding on: nothing reported");

                // Verification round 2, W3: the carousel moved to another MAUI context (as into another window: each has
                // its own), also without UseReactor(). MAUI's ToHandler drops a handler of another context; the binding
                // gives its own again for the new one, so the carousel keeps a port.
                var second = new MauiContext(new WithoutReactorServices(real.Services, new WithoutReactorHandlers(real.Handlers)));
                var assignedBefore = CarouselHandlerBinding.Assigned;
                var oldHandler = view.Handler;
                HandlerProperties.SetDisconnectPolicy(reactorView, HandlerDisconnectPolicy.Manual);
                popup.IsOpen = false;
                popup.Child = null;
                reactorView.Handler = null;
                var popup2 = new WC.Primitives.Popup { XamlRoot = xamlRoot, HorizontalOffset = 10, VerticalOffset = 10 };
                popup2.Child = (W.FrameworkElement)reactorView.ToPlatform(second);
                popup2.IsOpen = true;
                try
                {
                    await c.WaitFor(() => view.Handler is { PlatformView: W.FrameworkElement { IsLoaded: true } } && !ReferenceEquals(view.Handler, oldHandler), "the carousel loaded in the second context", 10000);
                    var moved = view.Handler!;
                    Note($"moved to a second context: same view {ReferenceEquals(state.Ref.Current, view)}, handler {moved.GetType().Name} (context {(ReferenceEquals(moved.MauiContext, second) ? "second" : "other")}), given ahead {CarouselHandlerBinding.Assigned - assignedBefore}, port {view.Controller.Port?.GetType().Name ?? "none"}; trace {WinTrace(view, 8)}");
                    Check(ReferenceEquals(state.Ref.Current, view) && ReferenceEquals(moved.MauiContext, second), "moved: the same carousel, its handler for the second context (positive control)");
                    Equal(nameof(ReactorCarouselViewHandler), moved.GetType().Name, "moved: Reactor's handler again, without UseReactor()");
                    await c.WaitFor(() => view.Controller.Port is WinUICarouselPort { Ready: true }, "moved: the port placed", 10000);
                    await CarouselSettled(c, view);
                    Equal("p4", ShownKey(view), "moved: the declared item");
                    state.SetPosition(1);
                    await c.Drain();
                    await CarouselSettled(c, view);
                    Equal("p1", ShownKey(view), "moved: a declared change is projected");
                    Equal(0, state.Reports.Count, "moved: nothing reported");
                }
                finally
                {
                    popup2.IsOpen = false;
                    popup2.Child = null;
                }
            }
            finally
            {
                CarouselHandlerBinding.Disabled = false;
                popup.IsOpen = false;
                popup.Child = null;
                HandlerProperties.SetDisconnectPolicy(reactorView, HandlerDisconnectPolicy.Automatic);
                reactorView.Unmount();
                reactorView.Handler?.DisconnectHandler();
            }
        }
        c.Unmount();
    }

    // ── WCP1, WCP4: keyboard and wheel ──────────────────────────────────────

    private static async Task WinCarouselKeyboard(FixtureContext c, ElementHandlerRegistry registry)
    {
        // Positive control: MAUI's own carousel moves to the next item on Right from a focused container (W60.17, from item 2).
        var controls = new List<string>();
        foreach (var (from, keep) in new[] { (0, false), (0, true) })
        {
            var plain = new MauiCarouselView { ItemsSource = Pages, HeightRequest = 200, WidthRequest = 300, Position = from, ItemTemplate = new DataTemplate(() => { var l = new Microsoft.Maui.Controls.Label(); l.SetBinding(Microsoft.Maui.Controls.Label.TextProperty, "."); return l; }) };
            if (keep) plain.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
            c.ShowNative(new VerticalStackLayout { Children = { plain } });
            await c.WaitFor(() => plain.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the plain carousel to load", 10000);
            await c.Settle(800);
            var plainList = (WC.ListViewBase)plain.Handler!.PlatformView!;
            var plainSv = CarouselPlatform.Scroller(plain);
            var before = plainSv.HorizontalOffset;
            var container = plainList.ContainerFromIndex((int)Math.Round(before / plainSv.ViewportWidth)) as WC.ListViewItem;
            container?.Focus(W.FocusState.Keyboard);
            await c.Drain();
            await WinInput.Key(0x27);
            await c.Settle(1200);
            controls.Add($"from {from}{(keep ? " with KeepScrollOffset" : "")}: offset {before:0} -> {plainSv.HorizontalOffset:0}, focus on index {plainList.IndexFromContainer(WinFocused(plainList) as W.DependencyObject ?? plainList)}");
            c.Unmount();
        }
        Note($"MAUI's own carousel, Right: {string.Join("; ", controls)}");

        foreach (var accept in new[] { true, false })
        {
            var (view, state) = await ShowCarouselApp(c, registry, accept);
            var start = view.Controller.Port?.Sample()?.Shown ?? 0;
            var list = (WC.ListViewBase)view.Handler!.PlatformView!;
            var keys = new List<string>();
            list.AddHandler(W.UIElement.KeyDownEvent, new Microsoft.UI.Xaml.Input.KeyEventHandler((_, e) => keys.Add($"{e.Key}{(e.Handled ? " handled" : "")} on {e.OriginalSource?.GetType().Name}")), true);
            var requests = new List<string>();
            list.BringIntoViewRequested += (_, e) => requests.Add($"{e.TargetElement?.GetType().Name} {e.TargetRect.X:0},{e.TargetRect.Width:0}{(e.Handled ? " handled" : "")} animate {e.AnimationDesired}");
            var shown = (WC.ListViewItem)list.ContainerFromIndex(start);
            var focused = shown.Focus(W.FocusState.Keyboard);
            // The focus brings its item into view asynchronously: let those requests run before the key, or they land after
            // the key's move and take it back (run 48812766812: Right reached 300, then item 0's requests returned to 0).
            await c.Settle(500);
            await WinInput.Key(0x27); // Right
            // The list brings the next item into view about 400 ms after the key (W60.17).
            try
            {
                await c.WaitFor(() => state.Reports.Count > 0, "the key's move to be reported", 3000);
            }
            catch (CheckFailedException)
            {
                var sv = CarouselPlatform.Scroller(view);
                var now = WinFocused(list);
                var offset = sv.HorizontalOffset;
                (now as W.UIElement)?.StartBringIntoView();
                await c.Settle(800);
                Note($"Right: focus {focused}, now on index {list.IndexFromContainer(now as W.DependencyObject ?? list)}; keys [{string.Join(", ", keys)}]; bring-into-view requests [{string.Join(", ", requests)}]; BringIntoViewOnFocusChange {WC.ScrollViewer.GetBringIntoViewOnFocusChange(list)}/{sv.BringIntoViewOnFocusChange}; StartBringIntoView on the focused: offset {offset:0} -> {sv.HorizontalOffset:0}; {CarouselPlatform.State(view)}; trace {WinTrace(view, 12)}");
                throw;
            }
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"{(accept ? "accepted" : "refused")} Right from {start}: reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}, aligned {ShownAligned(view)}");
            Equal("1", string.Join(",", state.Reports), "Right: reported once");
            Equal(accept ? "p1" : "p0", ShownKey(view), accept ? "Right: kept" : "Right: refused, back");
            Check(ShownAligned(view), "aligned");
            c.Unmount();
        }

        // Verification round 3, Y7: a navigation key during the app's scroll ends it (the port's key subscription,
        // handledEventsToo).
        {
            var (view, state) = await ShowCarouselApp(c, registry, accept: true);
            var port = WinPortOf(view);
            var list = (WC.ListViewBase)view.Handler!.PlatformView!;
            ((WC.ListViewItem)list.ContainerFromIndex(0)).Focus(W.FocusState.Keyboard);
            await c.Settle(500);
            state.Ref.Current!.ScrollTo(4, position: ScrollToPosition.Center, animate: true);
            var activeBefore = port.AppScrollActive;
            await WinInput.Key(0x25); // Left
            await c.WaitFor(() => port.UserInputEnds > 0 || !port.AppScrollActive, "(key) the app's scroll to end", 3000);
            var ends = port.UserInputEnds;
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"Left during the app's scroll to 4: active before {activeBefore}, ended by the user's input {ends}; reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {WinTrace(view, 12)}");
            Check(activeBefore, "(key) the app's scroll was on its way at the key (positive control)");
            Equal(1, ends, "(key) the user's key ended the app's scroll");
            Check(ShownAligned(view), "(key) aligned at rest");
            c.Unmount();
        }

        // PR #35's review, H1: an app's ScrollTo of the item shown, at rest, changes nothing (no ChangeView, so nothing would
        // end it); a key afterwards is the user's and isn't taken back, and a declared change after it is projected.
        {
            CarouselPlacementSeams.Trace = true;
            var (view, state) = await ShowCarouselApp(c, registry, accept: true);
            var port = WinPortOf(view);
            // Animated, WinUI refuses the no-op ChangeView (its result ends the scroll); as a jump the result isn't read, so the
            // scroll's own start rule is what ends it (device mutant r01).
            state.Ref.Current!.ScrollTo(0, position: ScrollToPosition.Center, animate: true);
            Check(!port.AppScrollActive, "an animated ScrollTo of the item shown starts no scroll (nothing would end it)");
            state.Ref.Current!.ScrollTo(0, position: ScrollToPosition.Center, animate: false);
            Check(!port.AppScrollActive, "a jump ScrollTo of the item shown starts no scroll (nothing would end it)");
            await CarouselSettled(c, view);
            var container = port.ShownContainer!;
            container.Focus(W.FocusState.Keyboard);
            await c.Settle(500);
            await WinInput.Key(0x27); // Right
            await c.WaitFor(() => state.Reports.Count > 0, "the key's move to be reported", 3000);
            await CarouselSettled(c, view);
            await c.Settle(500);
            await CarouselSettled(c, view);
            Note($"ScrollTo(the shown item) at rest, then Right: reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {WinTrace(view, 12)}");
            Equal("1", string.Join(",", state.Reports), "after an app's ScrollTo of the shown item: Right reported once");
            Equal("p1", ShownKey(view), "and kept: the earlier request doesn't take it back");
            state.SetPosition(3);
            await c.Drain();
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"then declared 3: reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {WinTrace(view, 8)}");
            Equal("p3", ShownKey(view), "a declared change after it is projected");
            Equal("1", string.Join(",", state.Reports), "nothing more reported");
            // Positive control, and the scroll's motion: an app's ScrollTo of another item starts a scroll, and the port's sample
            // reads it as motion from its ChangeView on (before WinUI's first ViewChanging: two still frames there read as a
            // rest on the item it leaves, run 48902409585).
            state.Ref.Current!.ScrollTo(1, position: ScrollToPosition.Center, animate: true);
            var active = port.AppScrollActive;
            var moving = port.Sample()?.Moving;
            Note($"ScrollTo(1) from 3: active {active}, sampled moving {moving}");
            Check(active, "a ScrollTo of another item starts a scroll (positive control)");
            Equal(true, moving, "an app's scroll is motion from its ChangeView");
            await CarouselSettled(c, view);
            Equal("p1", ShownKey(view), "and lands");
            c.Unmount();
        }
    }

    private static async Task WinCarouselWheel(FixtureContext c, ElementHandlerRegistry registry)
    {
        // Verification round 3, Y7: the wheel during the app's scroll ends it (the port's wheel subscription, handledEventsToo).
        {
            var (view, state) = await ShowCarouselApp(c, registry, accept: true);
            var port = WinPortOf(view);
            var list = (W.FrameworkElement)view.Handler!.PlatformView!;
            state.Ref.Current!.ScrollTo(4, position: ScrollToPosition.Center, animate: true);
            var activeBefore = port.AppScrollActive;
            await WinInput.Wheel(list, 120);
            await c.WaitFor(() => port.UserInputEnds > 0 || !port.AppScrollActive, "(wheel) the app's scroll to end", 3000);
            var ends = port.UserInputEnds;
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"the wheel during the app's scroll to 4: active before {activeBefore}, ended by the user's input {ends}; reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}; trace {WinTrace(view, 12)}");
            Check(activeBefore, "(wheel) the app's scroll was on its way at the wheel (positive control)");
            Equal(1, ends, "(wheel) the user's wheel ended the app's scroll");
            Check(ShownAligned(view), "(wheel) aligned at rest");
            c.Unmount();
        }
        {
            var (view, state) = await ShowCarouselApp(c, registry, accept: true);
            var list = (W.FrameworkElement)view.Handler!.PlatformView!;
            await WinInput.Wheel(list, -120);
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"one notch: reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}, aligned {ShownAligned(view)}, {CarouselPlatform.State(view)}");
            Equal(0, state.Reports.Count, "one notch: nothing reported");
            Equal("p0", ShownKey(view), "one notch: realigned to the declaration");
            Check(ShownAligned(view), "one notch: aligned");
            c.Unmount();
        }
        {
            var (view, state) = await ShowCarouselApp(c, registry, accept: true);
            var list = (W.FrameworkElement)view.Handler!.PlatformView!;
            var sv = CarouselPlatform.Scroller(view);
            // Past half a page in one gesture: four notches in one wheel event (between separate notches the controller sees a
            // rest short of half a page and aligns it back, run 48818160883).
            var notches = 4;
            await WinInput.Wheel(list, -120 * notches);
            await CarouselPlatform.NextFrame();
            await CarouselSettled(c, view);
            await c.Settle(300);
            await CarouselSettled(c, view);
            Note($"{notches} notches in one event (offset {sv.HorizontalOffset:0.#} after the gesture): reports [{string.Join(",", state.Reports)}], shown {ShownKey(view)}, aligned {ShownAligned(view)}");
            Equal("1", string.Join(",", state.Reports), "past half a page: reported once");
            Equal("p1", ShownKey(view), "past half a page: the next item, kept");
            Check(ShownAligned(view), "past half a page: aligned");
            c.Unmount();
        }
    }

    // ── WCP12: the items' UIA names ─────────────────────────────────────────

    private static async Task WinCarouselItemNames(FixtureContext c, ElementHandlerRegistry registry)
    {
        static List<string> Names(W.UIElement list) =>
            [.. (WAuto.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(list)?.GetChildren() ?? []).Select(p => p.GetName())];

        // Positive control: MAUI's own carousel names each item after its wrapper type (W55.0).
        var plain = new MauiCarouselView { ItemsSource = Pages, HeightRequest = 200, WidthRequest = 300, ItemTemplate = new DataTemplate(() => { var l = new Microsoft.Maui.Controls.Label(); l.SetBinding(Microsoft.Maui.Controls.Label.TextProperty, "."); return l; }) };
        c.ShowNative(new VerticalStackLayout { Children = { plain } });
        await c.WaitFor(() => plain.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the plain carousel to load", 10000);
        await c.Settle(500);
        var plainNames = Names((W.UIElement)plain.Handler!.PlatformView!);
        Note($"MAUI's carousel: [{string.Join(",", plainNames)}]");
        Check(plainNames.Any(n => n.Contains("ItemTemplateContext", StringComparison.Ordinal)), "MAUI's own carousel reads the wrapper's type name (positive control)");
        c.Unmount();

        var (view, _) = await ShowCarouselApp(c, registry);
        var names = Names((W.UIElement)view.Handler!.PlatformView!);
        Note($"Reactor's carousel: [{string.Join(",", names)}]");
        Check(names.Count > 0, "the items have peers");
        Check(names.All(n => Pages.Contains(n)), $"each item is named after its text ({string.Join(",", names)})");
        c.Unmount();
    }
#endif
}
