using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
using CMenuBarItem = Microsoft.Maui.Controls.MenuBarItem;
using CMenuFlyoutItem = Microsoft.Maui.Controls.MenuFlyoutItem;
using MColors = Microsoft.Maui.Graphics.Colors;
#if WINDOWS
using DataPackageOperation = Microsoft.Maui.Controls.DataPackageOperation;
using W = Microsoft.UI.Xaml;
using WC = Microsoft.UI.Xaml.Controls;
#endif

namespace Reactor.Maui.DeviceTests;

// Spec 908 4g-2 step 0: the characterizations its rules needed beyond W1-W46 (on demand, like them): which hosts show a
// page's menu bar (WMB1b, W47), what Windows' recognizers report for injected input (WI3, W48), and the window position's
// unit above 100% scaling (Q-2, W49; meaningful only on a scaled display, the workflow's display_scale input).
public static partial class Fixtures
{
    private static IEnumerable<Fixture> WindowsCharacterization4Fixtures() =>
    [
        new("Characterize_Win_W47_MenuBarHosts", WinMenuBarHosts, 120, OnDemand: true),
        new("Characterize_Win_W48_InteractionInput", WinInteractionInput, 240, OnDemand: true),
        new("Characterize_Win_W49_PositionUnits", WinPositionUnits, 120, OnDemand: true),
        new("Characterize_Win_W50_TargetRemovedMidDrag", WinTargetRemovedMidDrag, 120, OnDemand: true),
    ];

#if !WINDOWS
    private static Task WinMenuBarHosts(FixtureContext c) => WinOnly();
    private static Task WinInteractionInput(FixtureContext c) => WinOnly();
    private static Task WinPositionUnits(FixtureContext c) => WinOnly();
    private static Task WinTargetRemovedMidDrag(FixtureContext c) => WinOnly();
#else
    private static ContentPage MenuPage(string title)
    {
        var page = new ContentPage { Title = title, Content = new CLabel { Text = $"W47 {title}" } };
        var file = new CMenuBarItem { Text = "File" };
        file.Add(new CMenuFlyoutItem { Text = $"Open {title}" });
        page.MenuBarItems.Add(file);
        return page;
    }

    // ── W47: which hosts show a page's menu bar (WMB1b) ───────────────────────

    private static async Task WinMenuBarHosts(FixtureContext c)
    {
        async Task<string> Shown(string name, Page root, ContentPage menuPage)
        {
            c.Unmount();
            c.Pages.Set(root);
            await c.WaitFor(() => menuPage.IsLoaded, $"{name}: the page to load", 8000);
            await c.Settle(500);
            var state = WinMenuBarState(c.Window);
            WNote("W47", $"{name}: {state}");
            return state;
        }
        var navPage = MenuPage("nav");
        var navState = await Shown("a NavigationPage (positive control)", new NavigationPage(navPage), navPage);
        var shellPage = MenuPage("shell");
        var shell = new Microsoft.Maui.Controls.Shell();
        shell.Items.Add(new Microsoft.Maui.Controls.ShellContent { Content = shellPage });
        await Shown("a Shell", shell, shellPage);
        var detail = MenuPage("flyout detail");
        await Shown("a FlyoutPage's ContentPage detail", new Microsoft.Maui.Controls.FlyoutPage { Flyout = new ContentPage { Title = "menu" }, Detail = detail }, detail);
        var navDetail = MenuPage("flyout nav detail");
        await Shown("a FlyoutPage's NavigationPage detail", new Microsoft.Maui.Controls.FlyoutPage { Flyout = new ContentPage { Title = "menu" }, Detail = new NavigationPage(navDetail) }, navDetail);
        var tab = MenuPage("tab");
        await Shown("a TabbedPage's ContentPage child", new Microsoft.Maui.Controls.TabbedPage { Children = { tab } }, tab);
        var navTab = MenuPage("nav tab");
        await Shown("a TabbedPage's NavigationPage child", new Microsoft.Maui.Controls.TabbedPage { Children = { new NavigationPage(navTab) { Title = "nav" } } }, navTab);
        var bare = MenuPage("bare");
        await Shown("a bare ContentPage", bare, bare);
        c.Pages.Set(new ContentPage());
        Check(navState.Contains("MenuBar visible Visible", StringComparison.Ordinal), "the readback sees a navigation page's menu bar (positive control)");
    }

    // ── W48: the recognizers' values for injected input (WI3) ─────────────────

    private static async Task WinInteractionInput(FixtureContext c)
    {
        var log = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string T() => $"{clock.ElapsedMilliseconds}ms";
        Element Tree(double scale) => VStack(12,
            Label("pointer").AutomationId("w48-pointer").Width(240).Height(70).BackgroundColor(MColors.LightBlue)
                .OnPointerPressed((_, e) => log.Add($"{T()} reactor pressed {e.Button}"))
                .OnPointerReleased((_, e) => log.Add($"{T()} reactor released {e.Button}")),
            Label("pan").AutomationId("w48-pan").Width(300).Height(100).BackgroundColor(MColors.LightGreen)
                .OnPan(g => log.Add($"{T()} reactor pan {g.Phase} t {g.Translation.X:0.#},{g.Translation.Y:0.#} d {g.Delta.X:0.#} v {g.Velocity.X:0.###},{g.Velocity.Y:0.###} at {g.Position.X:0.#},{g.Position.Y:0.#}"),
                    onBegan: g => log.Add($"{T()} reactor pan Began t {g.Translation.X:0.#}"), onEnded: g => log.Add($"{T()} reactor pan Ended")),
            Label("pinch").AutomationId("w48-pinch").Width(240).Height(200).BackgroundColor(MColors.Pink).Scale(scale)
                .OnPinch(g => log.Add($"{T()} reactor pinch {g.Phase} scale {g.Scale:0.###} delta {g.ScaleDelta:0.###}"),
                    onBegan: g => log.Add($"{T()} reactor pinch Began"), onEnded: g => log.Add($"{T()} reactor pinch Ended")));
        c.Show(Tree(1));
        var pointer = await Loaded<IView>(c, "w48-pointer");
        var pan = c.ById<IView>("w48-pan");
        var pinch = c.ById<IView>("w48-pinch");
        await c.Settle(500);
        void Manipulations(IView view, string name)
        {
            if (view.Handler?.PlatformView is not W.UIElement element) return;
            var container = W.Media.VisualTreeHelper.GetParent(element) as W.UIElement ?? element;
            container.AddHandler(W.UIElement.ManipulationDeltaEvent, new W.Input.ManipulationDeltaEventHandler((_, e) =>
                log.Add($"{T()} {name} manipulation delta scale {e.Delta.Scale:0.####} translate {e.Delta.Translation.X:0.#} cumulative {e.Cumulative.Translation.X:0.#}/{e.Cumulative.Scale:0.###} velocity {e.Velocities.Linear.X:0.####},{e.Velocities.Linear.Y:0.####} at {e.Position.X:0.#},{e.Position.Y:0.#}")), true);
        }
        Manipulations(pan, "pan");
        Manipulations(pinch, "pinch");
        string Take()
        {
            var text = string.Join("; ", log);
            log.Clear();
            return text;
        }

        await WinInput.Click(Native(pointer), right: true);
        await c.Settle(300);
        WNote("W48.1", $"SendInput right click on Reactor's pointer handlers: [{Take()}]");
        await WinInput.Click(Native(pointer));
        await c.Settle(300);
        WNote("W48.2", $"SendInput left click (positive control): [{Take()}]");

        foreach (var (steps, ms) in new[] { (8, 16), (30, 16), (8, 75) })
        {
            await WinInput.Drag(Native(pan), new Point(40, 50), new Point(190, 50), steps, ms);
            await c.Settle(400);
            WNote("W48.3", $"SendInput drag 150 in {steps}x{ms} ms: [{Take()}]");
        }
        await WinTouch.Drag(Native(pan), [new Point(40, 50)], [new Point(190, 50)], 30, 16);
        await c.Settle(400);
        WNote("W48.4", $"InputInjector one-contact drag 150 in 30x16 ms: [{Take()}]");

        foreach (var scale in new[] { 1.0, 2.0 })
        {
            c.Render(Tree(scale));
            await c.Drain();
            await c.Settle(400);
            Manipulations(c.ById<IView>("w48-pinch"), "pinch");
            foreach (var (steps, ms) in new[] { (20, 16), (40, 30) })
            {
                await WinPinch.Run(Native(c.ById<IView>("w48-pinch")), new Point(120, 100), 60, 120, steps, ms);
                await c.Settle(500);
                WNote("W48.5", $"InputInjector pinch 60→120 ({steps}x{ms} ms), view Scale {scale}: [{Take()}]");
            }
        }
        Check(true, "logged");
    }

    // ── W49: Q-2, the window position's unit above 100% scaling ───────────────

    private static async Task WinPositionUnits(FixtureContext c)
    {
        var native = NativeWindow(c.Window);
        var app = native.AppWindow;
        var hwnd = Hwnd(c.Window);
        var scale = Scale(c.Window);
        var (x, y, width, height) = (c.Window.X, c.Window.Y, c.Window.Width, c.Window.Height);
        WNote("W49.0", $"dpi {WinNative.GetDpiForWindow(hwnd)}, rasterization scale {scale}; screen {WinNative.GetSystemMetrics(0)}x{WinNative.GetSystemMetrics(1)}");
        WNote("W49.1", $"before: MAUI x {c.Window.X} y {c.Window.Y} w {c.Window.Width} h {c.Window.Height} | AppWindow pos {app.Position.X},{app.Position.Y} size {app.Size.Width}x{app.Size.Height}");
        c.Window.X = 100;
        c.Window.Y = 120;
        c.Window.Width = 800;
        c.Window.Height = 600;
        await c.Settle(500);
        WNote("W49.2", $"MAUI X 100 Y 120 W 800 H 600: AppWindow pos {app.Position.X},{app.Position.Y} size {app.Size.Width}x{app.Size.Height}; MAUI reads x {c.Window.X} y {c.Window.Y} w {c.Window.Width} h {c.Window.Height}");
        app.Move(new global::Windows.Graphics.PointInt32(300, 240));
        await c.Settle(500);
        WNote("W49.3", $"AppWindow.Move to 300,240 px (the user's path): MAUI x {c.Window.X} y {c.Window.Y}");
        app.Resize(new global::Windows.Graphics.SizeInt32(900, 700));
        await c.Settle(500);
        WNote("W49.4", $"AppWindow.Resize to 900x700 px: MAUI w {c.Window.Width} h {c.Window.Height}");
        c.Window.X = x;
        c.Window.Y = y;
        c.Window.Width = width;
        c.Window.Height = height;
        await c.Settle(300);
        Check(scale > 0, "the rasterization scale is read (positive control)");
    }

    // ── W50: a drop target removed mid-drag, then a drop on another (plain MAUI; Negotiation's last case) ─────

    private static async Task WinTargetRemovedMidDrag(FixtureContext c)
    {
        async Task<string> Run(bool remove, bool synchronously = false, bool keepHandler = false, bool goneRejects = false)
        {
            var events = new List<string>();
            var native = new List<string>();
            var stack = new VerticalStackLayout { Spacing = 12, Padding = 20 };
            CLabel Box(string text, Color color, double height) => new() { Text = text, WidthRequest = 200, HeightRequest = height, BackgroundColor = color };
            var source = Box("drag me", MColors.LightBlue, 60);
            var drag = new DragGestureRecognizer();
            drag.DropCompleted += (_, _) => events.Add("source completed");
            source.GestureRecognizers.Add(drag);
            var gone = Box("removed mid-session", MColors.Yellow, 80);
            var goneDrop = new DropGestureRecognizer();
            var removed = false;
            goneDrop.DragOver += (_, e) =>
            {
                events.Add("gone over");
                if (goneRejects) e.AcceptedOperation = DataPackageOperation.None;
                if (!remove || removed) return;
                removed = true;
                void Remove()
                {
                    var at = stack.IndexOf(gone);
                    stack.RemoveAt(at);
                    stack.Insert(at, Box("(removed)", MColors.Transparent, 80));
                    events.Add("gone removed");
                }
                // Inside the target's own drag event (as a Reactor callback's synchronous render does), or posted after it.
                if (synchronously) Remove();
                else c.Window.Dispatcher.Dispatch(Remove);
            };
            gone.GestureRecognizers.Add(goneDrop);
            // As Reactor's visit lease does (DD5): the removed target keeps its handler, and MAUI's drop wiring with it.
            if (keepHandler) HandlerProperties.SetDisconnectPolicy(gone, HandlerDisconnectPolicy.Manual);
            var final = Box("final", MColors.LightGreen, 80);
            var finalDrop = new DropGestureRecognizer();
            var overs = 0;
            finalDrop.DragOver += (_, e) => { if (overs++ == 0) events.Add($"final over {e.AcceptedOperation}"); };
            finalDrop.Drop += (_, _) => events.Add("final drop");
            final.GestureRecognizers.Add(finalDrop);
            foreach (var view in new View[] { source, Box("spacer", MColors.Transparent, 80), gone, final }) stack.Add(view);
            c.ShowNative(stack);
            await c.WaitFor(() => final.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the plain labels");
            await c.Settle(500);
            using (WinIx.WatchDrag(final, "final", native))
            {
                await WinIx.DragAndDrop(source, DesktopPlatform.Frame(source).Center, DesktopPlatform.Frame(final).Center);
                await IxUntil(() => events.Contains("source completed"), 8000);
                await c.Settle(500);
            }
            return $"[{string.Join(", ", events)}]; WinUI's [{string.Join(", ", native)}]";
        }
        var control = await Run(remove: false);
        WNote("W50.1", $"plain MAUI, no target removed (positive control): {control}");
        var removedRun = await Run(remove: true);
        WNote("W50.2", $"plain MAUI, the target under the drag removed mid-session (posted), then a drop on the next: {removedRun}");
        var inside = await Run(remove: true, synchronously: true);
        WNote("W50.3", $"plain MAUI, the target removed inside its own DragOver, then a drop on the next: {inside}");
        var held = await Run(remove: true, synchronously: true, keepHandler: true);
        WNote("W50.4", $"the same with the removed target's handler kept (Manual, as Reactor's visit lease): {held}");
        var heldPosted = await Run(remove: true, keepHandler: true);
        WNote("W50.5", $"the handler kept, the removal posted: {heldPosted}");
        var rejectsRemoved = await Run(remove: true, synchronously: true, goneRejects: true);
        WNote("W50.6", $"the removed target rejects (None) as it goes, as Reactor's stale visit does: {rejectsRemoved}");
        var rejects = await Run(remove: false, goneRejects: true);
        WNote("W50.7", $"over a rejecting target (None), not removed, then the drop on the next: {rejects}");

        // The same paths with Reactor's own source and targets (Negotiation's last case, part by part).
        foreach (var (name, reject, removeIt) in new[] { ("over a rejecting target", true, false), ("over a target removed by its enter", false, true), ("over a plain target", false, false) })
        {
            var events = new List<string>();
            var native = new List<string>();
            var shown = true;
            Element Tree() => VStack(12,
                Label("drag me").AutomationId("w51-src").Width(200).Height(60).BackgroundColor(MColors.LightBlue)
                    .OnDragStart(() => "x", onEnd: e => events.Add($"end {e.CompletedOperation}")),
                shown
                    ? Label("middle").AutomationId("w51-mid").Width(200).Height(80).BackgroundColor(MColors.Yellow)
                        .OnDragEnter(_ =>
                        {
                            events.Add("mid:enter");
                            if (!removeIt) return;
                            shown = false;
                            c.Render(Tree());
                        })
                        .OnDragOver(a => { if (reject) a.AcceptedOperation = Microsoft.UI.Reactor.Input.DragOperations.None; })
                        .OnDrop(_ => events.Add("mid:drop"))
                    : Label("(removed)").Width(200).Height(80).WithKey("removed"),
                Label("final").AutomationId("w51-final").Width(200).Height(80).BackgroundColor(MColors.LightGreen)
                    .OnDragEnter(_ => events.Add("final:enter")).OnDragLeave(_ => events.Add("final:leave"))
                    .OnDrop(_ => events.Add("final:drop"))).Padding(20);
            c.Unmount(keepWindowPage: true);
            c.Show(Tree(), MauiHandlers.CreateRegistry());
            await c.WaitFor(() => c.TryFind<IView>(v => v.AutomationId == "w51-final") is { Handler.PlatformView: W.FrameworkElement { IsLoaded: true } }, "W51's tree");
            await c.Settle(500);
            var source = c.ById<IView>("w51-src");
            var final = c.ById<IView>("w51-final");
            using (WinIx.WatchDrag(final, "final", native))
            {
                await WinIx.DragAndDrop(source, DesktopPlatform.Frame(source).Center, DesktopPlatform.Frame(final).Center);
                await IxUntil(() => events.Any(e => e.StartsWith("end", StringComparison.Ordinal)), 8000);
                await c.Settle(500);
            }
            WNote("W51", $"Reactor, {name}, then the drop on the next: [{string.Join(", ", events)}]; WinUI's [{string.Join(", ", native)}]");
        }
        Check(control.Contains("final drop", StringComparison.Ordinal), "without the removal the final target takes the drop (positive control)");
    }
#endif
}
