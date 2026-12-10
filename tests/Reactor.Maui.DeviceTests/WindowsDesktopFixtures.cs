using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MauiTitleBar = Microsoft.Maui.Controls.TitleBar;
#if WINDOWS
using W = Microsoft.UI.Xaml;
using WC = Microsoft.UI.Xaml.Controls;
using WInput = Microsoft.UI.Input;
#endif

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// Spec 908 §5 (phase 4g-2), on Windows: window properties (WW), a second window (WM), the title bar's portal and regions
/// (WT), the menu bar (WMB), the context flyout and Tab order ports (WCX, WK). Real input is <c>SendInput</c> (WI1); UI
/// Automation's invoke is an assistive client's path. Each fixture checks its positive control first.
/// </summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> WindowsDesktopFixtures() =>
    [
        new("Window_Spec_Windows", WinWindowSpec, 120),
        new("Windows_Second_ReactorWindow", WinSecondWindow, 120),
        new("TitleBar_Portal_Windows", WinTitleBarPortal, 120),
        new("TitleBar_Regions_Windows", WinTitleBarRegionsGate, 180),
        .. Renderers.SelectMany(r => new Fixture[]
        {
            new($"MenuBar_Windows [{r.Name}]", c => WinMenuBarGate(c, r.Create()), 120),
            new($"TabOrder_Windows [{r.Name}]", c => WinTabOrderGate(c, r.Create()), 120),
            new($"ContextMenu_Windows [{r.Name}]", c => WinContextMenuGate(c, r.Create()), 120),
        }),
    ];

#if !WINDOWS
    private static Task WinWindowSpec(FixtureContext c) => WinOnly();
    private static Task WinSecondWindow(FixtureContext c) => WinOnly();
    private static Task WinTitleBarPortal(FixtureContext c) => WinOnly();
    private static Task WinTitleBarRegionsGate(FixtureContext c) => WinOnly();
    private static Task WinMenuBarGate(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinTabOrderGate(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task WinContextMenuGate(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
#else
    private static string AppWindowState(Microsoft.UI.Windowing.AppWindow app) =>
        $"title '{app.Title}' pos {app.Position.X},{app.Position.Y} size {app.Size.Width}x{app.Size.Height}";

    // ── WW: a ReactorWindow's spec, read back on the platform window ─────────

    private sealed class SizeProbe(List<string> sizes) : Component
    {
        public override Element Render()
        {
            var size = UseWindowSize();
            if (size.Width > 0) sizes.Add($"{size.Width:0}x{size.Height:0}");
            return VStack(Label($"spec window {size.Width:0}x{size.Height:0}").AutomationId("spec-size"));
        }
    }

    private static async Task<ReactorWindow> OpenAndLoad(FixtureContext c, WindowSpec spec, Func<Component> root, string what)
    {
        var before = ReactorApp.Windows.Count;
        var window = ReactorApp.OpenWindow(spec, root);
        await c.WaitFor(() => window.Handler?.PlatformView is W.Window { Content.XamlRoot: not null }, $"{what} to open");
        await c.Settle(500);
        Equal(before + 1, ReactorApp.Windows.Count, $"ReactorApp.Windows lists {what}");
        return window;
    }

    private static async Task CloseAndWait(FixtureContext c, ReactorWindow window)
    {
        window.Close();
        await c.WaitFor(() => !ReactorApp.Windows.Contains(window), "the window to close", 8000);
        await c.Settle(300);
        WinNative.SetForegroundWindow(Hwnd(c.Window));
        await c.Settle(200);
    }

    /// <summary>
    /// WW1–WW4, WW7: each declared property read back on <c>AppWindow</c>; an undeclared minimum frees a platform resize; a
    /// platform resize (the user's path) is reported once and never undone by a later equal or unrelated update.
    /// </summary>
    private static async Task WinWindowSpec(FixtureContext c)
    {
        var sizes = new List<string>();
        var spec = new WindowSpec { Title = "WW spec", Width = 700, Height = 520, MinWidth = 600, MinHeight = 400, StartPosition = WindowStartPosition.Manual, ManualPosition = (90, 80) };
        var window = await OpenAndLoad(c, spec, () => new SizeProbe(sizes), "the spec window");
        try
        {
            var app = ((W.Window)window.Handler!.PlatformView!).AppWindow;
            var scale = ((W.Window)window.Handler!.PlatformView!).Content.XamlRoot.RasterizationScale;
            // Expected pixels are the declared DIPs × the window's scale (WW5, Q-2), so the fixture holds under display_scale.
            int Px(double dip) => (int)Math.Round(dip * scale);
            WNote("WW.1", $"opened: {AppWindowState(app)} (scale {scale}); MAUI {window.Width}x{window.Height} at {window.X},{window.Y}");
            Equal("WW spec", app.Title, "the declared title on AppWindow (positive control: MAUI's own read back)");
            Equal((Px(700), Px(520)), (app.Size.Width, app.Size.Height), "the declared outer size, in DIPs × scale");
            Equal((Px(90), Px(80)), (app.Position.X, app.Position.Y), "the declared position, in DIPs × scale");

            // WW4: MAUI enforces the minimum; a platform resize below it is clamped (W3.4).
            app.Resize(new global::Windows.Graphics.SizeInt32(Px(400), Px(300)));
            await c.Settle(500);
            WNote("WW.2", $"platform resize to 400x300 under the minimum: {AppWindowState(app)}");
            Equal((Px(600), Px(400)), (app.Size.Width, app.Size.Height), "the declared minimum holds");

            // WW2: the minimum no longer declared is cleared, so the same resize holds (W3.7).
            WindowSpecWriter.Writes = 0;
            window.Update(spec with { MinWidth = null, MinHeight = null });
            Equal(2, WindowSpecWriter.Writes, "only the two minimums written (cleared)");
            Check(!window.IsSet(Microsoft.Maui.Controls.Window.MinimumWidthProperty), "the undeclared minimum is cleared, not written as a default");
            app.Resize(new global::Windows.Graphics.SizeInt32(Px(400), Px(300)));
            await c.Settle(500);
            WNote("WW.3", $"the minimum cleared, then the same resize: {AppWindowState(app)}");
            Equal((Px(400), Px(300)), (app.Size.Width, app.Size.Height), "a cleared minimum frees the platform");

            // WW3: the user's resize and move (AppWindow's path) are reported, and an update that doesn't change the size
            // or position writes neither back.
            sizes.Clear();
            app.MoveAndResize(new global::Windows.Graphics.RectInt32(150, 140, 640, 480));
            await c.WaitFor(() => sizes.Contains("640x480"), "UseWindowSize to report the user's resize");
            await c.Settle(400);
            WNote("WW.4", $"the user's resize and move: {AppWindowState(app)}; UseWindowSize reported [{string.Join(", ", sizes)}]");
            WindowSpecWriter.Writes = 0;
            window.Update(spec with { MinWidth = null, MinHeight = null });
            Equal(0, WindowSpecWriter.Writes, "an equal spec writes nothing (WW7)");
            window.Update(spec with { MinWidth = null, MinHeight = null, Title = "WW renamed" });
            await c.Settle(400);
            Equal(1, WindowSpecWriter.Writes, "an unrelated change writes only itself");
            WNote("WW.5", $"after equal and title-only updates: {AppWindowState(app)}");
            Equal("WW renamed", app.Title, "the changed title");
            Equal((640, 480, 150, 140), (app.Size.Width, app.Size.Height, app.Position.X, app.Position.Y), "the user's size and position are never fought");

            // Review M1: a bound that relaxes is written before the size it allows; one that tightens after it.
            var tight = spec with { Title = "WW renamed", MinWidth = 600, MinHeight = 400 };
            window.Update(tight);
            await c.Settle(400);
            window.Update(tight with { MinWidth = 300, MinHeight = 200, Width = 350, Height = 250 });
            await c.Settle(500);
            WNote("WW.6", $"the minimum lowered and the size shrunk in one update: {AppWindowState(app)}");
            Equal((Px(350), Px(250)), (app.Size.Width, app.Size.Height), "a lowered minimum doesn't clamp the smaller size written with it");
            var capped = tight with { MinWidth = 300, MinHeight = 200, Width = 350, Height = 250, MaxWidth = 500, MaxHeight = 400 };
            window.Update(capped);
            await c.Settle(400);
            window.Update(capped with { MaxWidth = 900, MaxHeight = 700, Width = 800, Height = 600 });
            await c.Settle(500);
            WNote("WW.7", $"the maximum raised and the size grown in one update: {AppWindowState(app)}");
            Equal((Px(800), Px(600)), (app.Size.Width, app.Size.Height), "a raised maximum doesn't clamp the larger size written with it");
        }
        finally
        {
            await CloseAndWait(c, window);
        }
    }

    // ── WM: a second ReactorWindow ──────────────────────────────────────────

    private sealed record SecondProps(List<string> Log, string Name);

    private sealed class SecondWindowApp : Component<SecondProps>
    {
        public override Element Render()
        {
            var (log, name) = (Props.Log, Props.Name);
            var size = UseWindowSize();
            UseEffect(() =>
            {
                log.Add($"{name} mount");
                return () => log.Add($"{name} cleanup");
            }, Array.Empty<object>());
            return NavigationStack([
                Page(name, VStack(Label($"{name} window").AutomationId($"{name}-label"), Label($"{name} size {size.Width:0}").AutomationId($"{name}-size")))
                    .MenuBar(Menu("Edit", MenuItem("Copy", () => log.Add($"{name} Copy")))),
            ]);
        }
    }

    /// <summary>A window root for <c>ReactorApp.OpenWindow</c>'s factory: the props through the element, as any component.</summary>
    private sealed class SecondRoot(SecondProps props) : Component
    {
        public override Element Render() => Component<SecondWindowApp, SecondProps>(props);
    }

    /// <summary>
    /// WM1–WM6: the second window renders, its effect runs once and cleans up once at close; the first window's tree and
    /// hooks are untouched; two windows with identical menus never run each other's command (WM5).
    /// </summary>
    private static async Task WinSecondWindow(FixtureContext c)
    {
        var log = new List<string>();
        c.Show(Component<SecondWindowApp, SecondProps>(new(log, "first")));
        await c.WaitFor(() => c.TryFind<ILabel>(l => l.Text == "first window") is { Handler.PlatformView: W.FrameworkElement { IsLoaded: true } }, "the first window's tree");
        await c.Settle(400);
        var firstSize = c.TryFind<ILabel>(l => l.AutomationId == "first-size")?.Text;

        var second = await OpenAndLoad(c, new WindowSpec { Title = "WM second", Width = 520, Height = 420 },
            () => new SecondRoot(new SecondProps(log, "second")), "the second window");
        try
        {
            var secondNative = (W.Window)second.Handler!.PlatformView!;
            await c.WaitFor(() => WinUITree.Walk(secondNative.Content).OfType<WC.TextBlock>().Any(t => t.Text == "second window"), "the second window's label");
            await c.WaitFor(() => WinUITree.Walk(secondNative.Content).OfType<WC.TextBlock>().Any(t => t.Text == "second size 520"), "the second window's UseWindowSize");
            WNote("WM.1", $"windows {ReactorApp.Windows.Count}; hwnd distinct {Hwnd(second) != Hwnd(c.Window)}; log [{string.Join(", ", log)}]");
            Equal("first mount,second mount", string.Join(",", log), "each window's effect ran once (positive control)");
            Equal(firstSize, c.TryFind<ILabel>(l => l.AutomationId == "first-size")?.Text, "the first window's UseWindowSize never saw the second (WM6)");

            // WM5: identical menus, one per window; the second's item (its window active) runs only the second's command.
            second.Activate();
            await c.WaitFor(() => WinNative.GetForegroundWindow() == Hwnd(second), "the second window to come to the front");
            await c.Settle(300);
            log.Clear();
            var secondItem = WinUITree.Walk(secondNative.Content).OfType<WC.MenuBar>().SelectMany(WinMenuItems).FirstOrDefault(i => i.Text == "Copy");
            Check(secondItem is not null, "the second window's WinUI menu item");
            (W.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(secondItem!) as W.Automation.Peers.MenuFlyoutItemAutomationPeer)!.Invoke();
            await c.Settle(300);
            Equal("second Copy", string.Join(",", log), "the second window's command, once; never the first's (WM5)");

            // WM3: deactivation isn't closing: the first window to the front deactivates the second, which keeps its tree.
            log.Clear();
            var deactivated = 0;
            void OnDeactivated(object? sender, EventArgs e) => deactivated++;
            second.Deactivated += OnDeactivated;
            WinNative.SetForegroundWindow(Hwnd(c.Window));
            await c.WaitFor(() => WinNative.GetForegroundWindow() == Hwnd(c.Window), "the first window to come to the front");
            await c.Settle(400);
            second.Deactivated -= OnDeactivated;
            WNote("WM.3", $"the first window in front: the second deactivated {deactivated}x; log [{string.Join(", ", log)}]");
            Check(deactivated > 0, "the second window was deactivated (positive control)");
            Equal("", string.Join(",", log), "a deactivated window keeps its tree: no cleanup before its close (WM3)");
            Check(WinUITree.Walk(secondNative.Content).OfType<WC.TextBlock>().Any(t => t.Text == "second window"), "the second window's tree still shown");

            log.Clear();
        }
        finally
        {
            await CloseAndWait(c, second);
        }
        WNote("WM.2", $"closed: windows {ReactorApp.Windows.Count}; log [{string.Join(", ", log)}]");
        Equal("second cleanup", string.Join(",", log), "closing unmounts the second window's tree once (WM3), the first untouched");
        Check(c.TryFind<ILabel>(l => l.Text == "first window") is { Handler: not null }, "the first window's tree still mounted");
    }

    // ── WT: the title bar's portal (WT1, WT4, WT5, WT7) ─────────────────────

    private sealed record PortalProps(string Title, bool Trailing, bool Show, List<string> Clicks);

    private sealed class PortalApp : Component<PortalProps>
    {
        public override Element Render()
        {
            var p = Props;
            return VStack(
                Label("portal content").AutomationId("portal-content"),
                p.Show ? TitleBar(p.Title).Subtitle("sub").RightHeader(p.Trailing ? Button("T", () => p.Clicks.Add("T")).AutomationId("portal-trailing") : null) : null);
        }
    }

    private static global::Windows.Graphics.RectInt32[] Passthrough(Window window)
    {
        var source = WInput.InputNonClientPointerSource.GetForWindowId(NativeWindow(window).AppWindow.Id);
        try
        {
            return source.GetRegionRects(WInput.NonClientRegionKind.Passthrough);
        }
        catch (NullReferenceException)
        {
            return [];
        }
    }

    private static string Show(IEnumerable<global::Windows.Graphics.RectInt32> rects) => "[" + string.Join(" ", rects.Select(r => $"{r.X},{r.Y},{r.Width}x{r.Height}")) + "]";

    private static RegionRect? Proven(IView view) => TitleBarRegions.Prove((View)view);

    /// <summary>
    /// WT1: the bar shows in the window's caption (MAUI's <c>Window.TitleBar</c>), not in place; its texts are written live
    /// (WT4); the trailing button's rect is a passthrough region and a real click there reaches the button, not the caption
    /// (WT5); removal empties the slot and disconnects the bar's handler, and MAUI's default extension stays (WT7).
    /// </summary>
    /// <summary>Waits for the window's bar to load; on a timeout, says what the portal reached and what failed.</summary>
    private static async Task BarLoaded(FixtureContext c, string what)
    {
        try
        {
            await c.WaitFor(() => c.Window.TitleBar is MauiTitleBar { Handler.PlatformView: W.FrameworkElement { IsLoaded: true } }, what);
        }
        catch (CheckFailedException)
        {
            var bar = c.Window.TitleBar as MauiTitleBar;
            var holder = TitleBarSlots.HolderOf(c.Window);
            WNote("WT.diag", $"Window.TitleBar {(c.Window.TitleBar?.GetType().Name ?? "null")}; handler {bar?.Handler?.GetType().Name ?? "none"}; "
                + $"native {(bar?.Handler?.PlatformView is W.FrameworkElement fe ? $"{fe.GetType().Name} loaded {fe.IsLoaded}" : "none")}; "
                + $"slot holder {(holder is null ? "none" : holder.Bar is null ? "a portal without a bar" : "a portal with a bar")}; "
                + $"errors [{string.Join(" | ", c.UnhandledErrors.Select(e => $"{e.GetType().Name}: {e.Message} @ {e.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}"))}]");
            throw;
        }
    }

    private static async Task WinTitleBarPortal(FixtureContext c)
    {
        var clicks = new List<string>();
        c.Show(Component<PortalApp, PortalProps>(new("Portal", true, true, clicks)));
        await BarLoaded(c, "the title bar to load");
        await c.Settle(600);
        var bar = (MauiTitleBar)c.Window.TitleBar!;
        var native = (W.FrameworkElement)bar.Handler!.PlatformView!;
        var texts = WinUITree.Walk(native).OfType<WC.TextBlock>().Select(t => t.Text).Where(t => t.Length > 0).ToList();
        WNote("WT.1", $"Window.TitleBar {bar.GetType().Name}, native {native.GetType().Name} {native.ActualWidth:0}x{native.ActualHeight:0}, texts [{string.Join(",", texts)}]");
        Check(texts.Contains("Portal") && texts.Contains("sub"), "the bar's title and subtitle in the caption's tree (positive control)");
        var stack = c.Find<VerticalStackLayout>();
        Equal(1, stack.Children.Count, "nothing rendered in place (WT1)");

        var trailing = bar.TrailingContent ?? throw new CheckFailedException("the bar's trailing slot is empty");
        var rect = Proven(trailing);
        var set = Passthrough(c.Window);
        WNote("WT.2", $"passthrough {Show(set)}; Reactor's computed rect for the trailing button {rect}");
        Check(rect is { Width: > 0 } r && set.Any(s => s.X == r.X && s.Y == r.Y && s.Width == r.Width && s.Height == r.Height),
            "MAUI's passthrough set holds the trailing button's rect, equal to the one Reactor computes (WT5, WT2.3)");

        await WinInput.Click((W.FrameworkElement)trailing.Handler!.PlatformView!);
        await c.Settle(300);
        Equal("T", string.Join(",", clicks), "a real click on the trailing button reaches it through the caption (WT5)");

        c.Render(Component<PortalApp, PortalProps>(new("Portal changed", true, true, clicks)));
        await c.Drain();
        await c.WaitFor(() => WinUITree.Walk(native).OfType<WC.TextBlock>().Any(t => t.Text == "Portal changed"), "the changed title on screen (WT4)");

        c.Render(Component<PortalApp, PortalProps>(new("Portal changed", true, false, clicks)));
        await c.Drain();
        await c.Settle(500);
        var app = NativeWindow(c.Window).AppWindow;
        WNote("WT.3", $"removed: Window.TitleBar {(c.Window.TitleBar is null ? "null" : "set")}; the bar's handler {(bar.Handler is null ? "disconnected" : "connected")}; extends into the title bar {app.TitleBar.ExtendsContentIntoTitleBar}; passthrough {Show(Passthrough(c.Window))}");
        Check(c.Window.TitleBar is null, "the slot is empty after removal");
        Check(bar.Handler is null, "the removed bar's captured handler is disconnected (W18.5's leak)");
        Check(app.TitleBar.ExtendsContentIntoTitleBar, "MAUI's default extension into the title bar is left as it was (WT7)");
        Check(rect is { } gone && !Passthrough(c.Window).Any(s => s.X == gone.X && s.Y == gone.Y && s.Width == gone.Width && s.Height == gone.Height),
            "the removed bar's button rect is no longer a passthrough region");
    }

    // ── WT2 on the device: Reactor's own writes, logged by the seam ───────────

    private sealed record RegionProps(bool Trailing, bool Show, int Height = 40);

    private sealed class RegionApp : Component<RegionProps>
    {
        public override Element Render()
        {
            var p = Props;
            return VStack(
                Label("regions content").Height(p.Height),
                p.Show ? TitleBar("Regions").RightHeader(p.Trailing ? Button("T").AutomationId("region-trailing") : null) : null);
        }
    }

    private static void ForeignWrite(Window window, params global::Windows.Graphics.RectInt32[] extra)
    {
        var source = WInput.InputNonClientPointerSource.GetForWindowId(NativeWindow(window).AppWindow.Id);
        source.SetRegionRects(WInput.NonClientRegionKind.Passthrough, [.. Passthrough(window), .. extra]);
    }

    private static bool Holds(global::Windows.Graphics.RectInt32[] set, global::Windows.Graphics.RectInt32 rect) =>
        set.Any(s => s.X == rect.X && s.Y == rect.Y && s.Width == rect.Width && s.Height == rect.Height);

    private static bool Holds(global::Windows.Graphics.RectInt32[] set, RegionRect rect) =>
        set.Any(s => s.X == rect.X && s.Y == rect.Y && s.Width == rect.Width && s.Height == rect.Height);

    /// <summary>
    /// WT2 (revision 4) with MAUI's real writes: the positive controls (the stale rect gone and kept gone across MAUI's
    /// rewrites, Reactor's rect equal to MAUI's, the rest kept); a foreign rect inside the bar survives an immediate slot
    /// removal and a whole removal; no baseline write over an unknown set; A → B → none with A's cleanup delayed.
    /// </summary>
    private static async Task WinTitleBarRegionsGate(FixtureContext c)
    {
        var log = TitleBarRegions.Log = [];
        var source = WInput.InputNonClientPointerSource.GetForWindowId(NativeWindow(c.Window).AppWindow.Id);
        source.ClearRegionRects(WInput.NonClientRegionKind.Passthrough);
        var baseline = new global::Windows.Graphics.RectInt32(4, 2, 20, 20);
        source.SetRegionRects(WInput.NonClientRegionKind.Passthrough, [baseline]);
        try
        {
            // 1. Positive controls: the slot removal's stale rect goes and stays gone (durable repair), the rest stays.
            c.Show(Component<RegionApp, RegionProps>(new(true, true)));
            await BarLoaded(c, "the bar to load");
            await c.Settle(600);
            var bar = (MauiTitleBar)c.Window.TitleBar!;
            var stale = Proven(bar.TrailingContent ?? throw new CheckFailedException("the bar's trailing slot is empty"));
            WNote("WT2.1", $"installed: {Show(Passthrough(c.Window))}; Reactor's computed trailing rect {stale}");
            Check(stale is { } s1 && Holds(Passthrough(c.Window), s1), "MAUI's set holds Reactor's computed rect (the equality the subtraction needs)");
            Check(!Holds(Passthrough(c.Window), baseline), "MAUI's install replaced the window's set (W18.2): Restorable is false from here");
            log.Clear();
            c.Render(Component<RegionApp, RegionProps>(new(false, true)));
            await c.Drain();
            await c.Settle(500);
            WNote("WT2.2", $"trailing slot removed: {Show(Passthrough(c.Window))}; Reactor's writes [{string.Join("; ", log)}]");
            Check(log.Count >= 1, "Reactor subtracted (its write logged)");
            Check(!Holds(Passthrough(c.Window), stale!.Value), "the stale rect is gone");
            log.Clear();
            c.Render(Component<RegionApp, RegionProps>(new(false, true, 90)));
            await c.Drain();
            await c.Settle(600);
            WNote("WT2.3", $"an unrelated layout (MAUI rewrites, W26.9): {Show(Passthrough(c.Window))}; Reactor's writes [{string.Join("; ", log)}]");
            Check(!Holds(Passthrough(c.Window), stale.Value), "the stale rect stays gone after MAUI's rewrite (durable repair, WT2.4b)");
            Check(log.Count >= 1, "the repair is Reactor's write, logged (the rewrite happened)");

            // 2. A foreign rect inside the bar, then an immediate slot removal: kept; no baseline write.
            c.Render(Component<RegionApp, RegionProps>(new(true, true)));
            await c.Drain();
            await c.Settle(600);
            var inside = new global::Windows.Graphics.RectInt32(100, 2, 10, 10);
            ForeignWrite(c.Window, inside);
            log.Clear();
            c.Render(Component<RegionApp, RegionProps>(new(false, true)));
            await c.Drain();
            WNote("WT2.4", $"a foreign rect inside the bar, then the slot removed at once: {Show(Passthrough(c.Window))}; Reactor's writes [{string.Join("; ", log)}]");
            Check(Holds(Passthrough(c.Window), inside), "the foreign rect survives Reactor's subtraction");
            Check(log.All(w => !w.Contains("4,2,20x20", StringComparison.Ordinal)), "no baseline write");

            // 3. A foreign write, an unrelated layout, whole removal: the foreign rect survives every Reactor write; no baseline.
            c.Render(Component<RegionApp, RegionProps>(new(true, true)));
            await c.Drain();
            await c.Settle(600);
            ForeignWrite(c.Window, inside);
            c.Render(Component<RegionApp, RegionProps>(new(true, true, 70)));
            await c.Drain();
            await c.Settle(500);
            ForeignWrite(c.Window, inside);
            log.Clear();
            c.Render(Component<RegionApp, RegionProps>(new(true, false, 70)));
            await c.Drain();
            await c.Settle(500);
            WNote("WT2.5", $"a foreign write, a layout, then whole removal: {Show(Passthrough(c.Window))}; Reactor's writes [{string.Join("; ", log)}]; the bar's handler {(bar.Handler is null ? "disconnected" : "connected")}");
            Check(Holds(Passthrough(c.Window), inside), "the foreign rect survives the whole removal");
            Check(log.All(w => !w.Contains("4,2,20x20", StringComparison.Ordinal)), "no baseline write over an unknown set");
            Check(c.Window.TitleBar is null, "the slot is empty");

            // 4. A → B → none with A's cleanup delayed (Reactor's API directly: its portal always cleans A up first).
            var a = new MauiTitleBar { Title = "A", TrailingContent = new Microsoft.Maui.Controls.Button { Text = "A" } };
            var b = new MauiTitleBar { Title = "B", LeadingContent = new Microsoft.Maui.Controls.Button { Text = "B" } };
            TitleBarRegions.Install(c.Window, a);
            await c.WaitFor(() => a.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "bar A to load");
            await c.Settle(500);
            var aRect = Proven(a.TrailingContent!);
            TitleBarRegions.Install(c.Window, b);
            await c.WaitFor(() => b.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "bar B to load");
            await c.Settle(500);
            var bRect = Proven(b.LeadingContent!);
            log.Clear();
            TitleBarRegions.Remove(c.Window, a);
            Equal(0, log.Count, "A's delayed cleanup writes no region (B owns the record)");
            Check(ReferenceEquals(c.Window.TitleBar, b), "A's cleanup leaves B in the slot");
            ForeignWrite(c.Window, inside);
            // Review T3's positive control: B's rect is in the set before its removal, so "subtracted" below is a change.
            Check(bRect is { } present && Holds(Passthrough(c.Window), present), $"B's rect {bRect} is in the set before B's removal (positive control): {Show(Passthrough(c.Window))}");
            TitleBarRegions.Remove(c.Window, b);
            await c.Settle(300);
            WNote("WT2.6", $"A {aRect} → B {bRect} → none: {Show(Passthrough(c.Window))}; Reactor's writes [{string.Join("; ", log)}]");
            Check(bRect is { } br && !Holds(Passthrough(c.Window), br), "B's rect subtracted");
            Check(Holds(Passthrough(c.Window), inside), "the foreign rect kept");
            Check(log.All(w => !w.Contains("4,2,20x20", StringComparison.Ordinal)), "never the first baseline written");
            Check(aRect is not { } ar || log.All(w => !w.Contains(ar.ToString(), StringComparison.Ordinal)), "A's regions never written back");
        }
        finally
        {
            TitleBarRegions.Log = null;
            c.Unmount();
            c.Window.TitleBar = null;
            await c.Settle(200);
            source.ClearRegionRects(WInput.NonClientRegionKind.Passthrough);
        }
    }

    // ── WMB: the menu bar on Windows ────────────────────────────────────────

    private sealed record MenuGateProps(List<string> Clicks, string Version, bool Bare);

    private sealed class MenuGateApp : Component<MenuGateProps>
    {
        public override Element Render()
        {
            var (clicks, version) = (Props.Clicks, Props.Version);
            var page = Page("menus", Label("menu bar gate")).MenuBar(
                Menu("Edit",
                    MenuItem($"Copy {version}", () => clicks.Add($"copy {version}")) with { KeyboardAccelerators = [Accelerator("K", KeyboardAcceleratorModifiers.Ctrl)] },
                    MenuItem("Cut", () => clicks.Add("cut")) with { IsEnabled = false }));
            return Props.Bare ? page : NavigationStack([page]);
        }
    }

    private static WC.MenuBar? WinMenuBarOf(Window window) =>
        WinUITree.Walk(NativeWindow(window).Content).OfType<WC.MenuBar>().FirstOrDefault(m => m.Visibility == W.Visibility.Visible && m.ActualHeight > 0);

    private static IEnumerable<WC.MenuFlyoutItem> WinMenuItems(WC.MenuBar bar) =>
        bar.Items.SelectMany(i => i.Items).OfType<WC.MenuFlyoutItem>();

    private static async Task<string> UiaInvoke(FixtureContext c, WC.MenuFlyoutItem item, List<string> clicks)
    {
        clicks.Clear();
        var peer = W.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(item) as W.Automation.Peers.MenuFlyoutItemAutomationPeer
            ?? throw new CheckFailedException("the item has no MenuFlyoutItemAutomationPeer");
        try
        {
            peer.Invoke();
        }
        catch (Exception ex)
        {
            // UI Automation refuses to invoke a disabled element (UIA_E_ELEMENTNOTENABLED); recorded, never a pass by itself.
            clicks.Add($"refused ({ex.GetType().Name})");
        }
        await c.Settle(300);
        return string.Join(",", clicks);
    }

    /// <summary>
    /// WMB1–WMB5: in a navigation stack Reactor's menus are WinUI's <c>MenuBar</c>; a UIA invoke runs the captured record; a
    /// retired build's item runs nothing; a disabled item doesn't run; an accelerator (SendInput) fires once; on a bare page
    /// the bar is invisible and one diagnostic says so (WMB1b).
    /// </summary>
    private static async Task WinMenuBarGate(FixtureContext c, ElementHandlerRegistry registry)
    {
        var clicks = new List<string>();
        var said = new List<string>();
        MenuBars.Diagnostic = said.Add;
        try
        {
            c.Show(Component<MenuGateApp, MenuGateProps>(new(clicks, "1", false)), registry);
            await c.WaitFor(() => WinMenuBarOf(c.Window) is not null, "the WinUI MenuBar in the navigation stack");
            await c.Settle(500);
            var winBar = WinMenuBarOf(c.Window)!;
            var items = WinMenuItems(winBar).ToList();
            WNote("WMB.1", $"menu bar [{string.Join(", ", winBar.Items.Select(m => $"{m.Title}[{string.Join(",", m.Items.OfType<WC.MenuFlyoutItem>().Select(i => $"{i.Text}{(i.IsEnabled ? "" : " disabled")}"))}]"))}]");
            var copy1 = items.FirstOrDefault(i => i.Text == "Copy 1") ?? throw new CheckFailedException("no 'Copy 1' item");
            Equal("copy 1", await UiaInvoke(c, copy1, clicks), "a UIA invoke runs the captured record (positive control)");
            var cut = items.FirstOrDefault(i => i.Text == "Cut") ?? throw new CheckFailedException("no 'Cut' item");
            Check(!cut.IsEnabled, "the disabled record's WinUI item is disabled (WMB2)");
            Check(!(await UiaInvoke(c, cut, clicks)).Contains("cut", StringComparison.Ordinal), "a disabled item doesn't run its command");

            WinNative.SetForegroundWindow(Hwnd(c.Window));
            await c.WaitFor(() => WinNative.GetForegroundWindow() == Hwnd(c.Window), "the test window in the foreground");
            clicks.Clear();
            await WinInput.Key(0x4B, 0x11);
            await c.Settle(400);
            Equal("copy 1", string.Join(",", clicks), "the accelerator by SendInput fires once (WMB3)");

            c.Render(Component<MenuGateApp, MenuGateProps>(new(clicks, "2", false)));
            await c.Drain();
            await c.WaitFor(() => WinMenuBarOf(c.Window) is { } b && WinMenuItems(b).Any(i => i.Text == "Copy 2"), "the rebuilt bar");
            Equal("", await UiaInvoke(c, copy1, clicks), "the retired build's item runs nothing (WMB4)");
            var copy2 = WinMenuItems(WinMenuBarOf(c.Window)!).First(i => i.Text == "Copy 2");
            Equal("copy 2", await UiaInvoke(c, copy2, clicks), "the live build's item runs (positive control)");
            Check(said.Count == 0, $"no diagnostic in a navigation stack: [{string.Join("; ", said)}]");

            c.Unmount();
            await c.Settle(300);
            c.Show(Component<MenuGateApp, MenuGateProps>(new(clicks, "bare", true)), registry);
            await c.WaitFor(() => c.TryFind<ILabel>(l => l.Text == "menu bar gate") is { Handler.PlatformView: W.FrameworkElement { IsLoaded: true } }, "the bare page");
            await c.Settle(500);
            WNote("WMB.2", $"bare page: WinUI MenuBar {(WinMenuBarOf(c.Window) is null ? "none" : "shown")}; diagnostics [{string.Join("; ", said)}]");
            Check(WinMenuBarOf(c.Window) is null, "a bare page shows no menu bar (W6.3)");
            Equal(1, said.Count(s => s.Contains("WMB1b", StringComparison.Ordinal)), "one diagnostic names the missing host (WMB1b)");
        }
        finally
        {
            MenuBars.Diagnostic = null;
        }
    }

    // ── WK: Tab order on WinUI's own properties ─────────────────────────────

    private sealed record OrderGateProps(bool Declared);

    private sealed class OrderGateApp : Component<OrderGateProps>
    {
        public override Element Render()
        {
            Element E(string id, int? index, bool? stop = null)
            {
                var entry = Entry("", _ => { }).AutomationId(id).Width(160);
                if (!Props.Declared) return entry;
                if (index is { } i) entry = entry.TabIndex(i);
                if (stop is { } s) entry = entry.IsTabStop(s);
                return entry;
            }
            return VStack(E("order-a", 3), E("order-b", 1), E("order-c", null, false), E("order-d", 2));
        }
    }

    private static WC.Control Endpoint(FixtureContext c, string id) =>
        c.ById<IView>(id).Handler?.PlatformView as WC.Control ?? throw new CheckFailedException($"{id} has no WinUI control");

    private static string Traversal(FixtureContext c, string start, int moves)
    {
        var ids = new[] { "order-a", "order-b", "order-c", "order-d" };
        var natives = ids.ToDictionary(id => (object)Endpoint(c, id), id => id[^1..], ReferenceEqualityComparer.Instance);
        Endpoint(c, start).Focus(W.FocusState.Keyboard);
        var path = new List<string> { start[^1..] };
        for (var i = 0; i < moves; i++)
        {
            W.Input.FocusManager.TryMoveFocus(W.Input.FocusNavigationDirection.Next, new W.Input.FindNextElementOptions { SearchRoot = NativeWindow(c.Window).Content.XamlRoot.Content });
            var focused = W.Input.FocusManager.GetFocusedElement(NativeWindow(c.Window).Content.XamlRoot);
            path.Add(focused is not null && natives.TryGetValue(focused, out var name) ? name : focused?.GetType().Name ?? "none");
        }
        return string.Join(" -> ", path);
    }

    /// <summary>
    /// WK1–WK3: each entry's text box carries the declared <c>TabIndex</c> and <c>IsTabStop</c>; <c>TryMoveFocus(Next)</c> and
    /// a real Tab follow the declared order (b, d, a; c skipped); removal restores WinUI's defaults (no local value); a custom
    /// prior <c>TabIndex</c> comes back; <c>IsEnabled</c> (MAUI's local value) is never touched.
    /// </summary>
    private static async Task WinTabOrderGate(FixtureContext c, ElementHandlerRegistry registry)
    {
        c.Show(Component<OrderGateApp, OrderGateProps>(new(false)), registry);
        await c.WaitFor(() => c.TryFind<IView>(v => v.AutomationId == "order-d") is { Handler.PlatformView: W.FrameworkElement { IsLoaded: true } }, "the entries to load");
        await c.Settle(400);
        var undeclared = Traversal(c, "order-a", 4);
        WNote("WK.0", $"undeclared: {undeclared}");
        Equal("a -> b -> c -> d -> a", undeclared, "reading order without declarations (the instrument's positive control, W9.2)");
        var c0 = Endpoint(c, "order-c");
        var enabledLocal = c0.ReadLocalValue(WC.Control.IsEnabledProperty);
        Endpoint(c, "order-d").SetValue(WC.Control.TabIndexProperty, 7); // a custom prior value under Reactor's

        c.Render(Component<OrderGateApp, OrderGateProps>(new(true)));
        await c.Drain();
        await c.Settle(300);
        var natives = string.Join(", ", new[] { "a", "b", "c", "d" }.Select(n => { var e = Endpoint(c, $"order-{n}"); return $"{n} {e.TabIndex}/{e.IsTabStop}"; }));
        WNote("WK.1", $"declared: {natives}");
        Equal((3, 1, 2), (Endpoint(c, "order-a").TabIndex, Endpoint(c, "order-b").TabIndex, Endpoint(c, "order-d").TabIndex), "the declared TabIndex on each text box (WK1)");
        Check(!Endpoint(c, "order-c").IsTabStop, "IsTabStop(false) on the endpoint");
        var declared = Traversal(c, "order-b", 3);
        WNote("WK.2", $"TryMoveFocus(Next): {declared}");
        Equal("b -> d -> a -> b", declared, "WinUI's traversal follows the declared order, c skipped");

        Endpoint(c, "order-b").Focus(W.FocusState.Keyboard);
        await c.Settle(200);
        WinNative.SetForegroundWindow(Hwnd(c.Window));
        await c.WaitFor(() => WinNative.GetForegroundWindow() == Hwnd(c.Window), "the test window in the foreground");
        var tabbed = new List<string>();
        var root = NativeWindow(c.Window).Content.XamlRoot;
        foreach (var _ in Enumerable.Range(0, 3))
        {
            await WinInput.Key(0x09);
            await c.Settle(150);
            var focused = W.Input.FocusManager.GetFocusedElement(root);
            tabbed.Add(new[] { "a", "b", "c", "d" }.FirstOrDefault(n => ReferenceEquals(Endpoint(c, $"order-{n}"), focused)) ?? focused?.GetType().Name ?? "none");
        }
        WNote("WK.3", $"real Tab (SendInput) from b: {string.Join(" -> ", tabbed)}");
        Equal("d -> a -> b", string.Join(" -> ", tabbed), "a real Tab follows the declared order");

        c.Render(Component<OrderGateApp, OrderGateProps>(new(false)));
        await c.Drain();
        await c.Settle(300);
        var a = Endpoint(c, "order-a");
        WNote("WK.4", $"removed: a local TabIndex {(a.ReadLocalValue(WC.Control.TabIndexProperty) == W.DependencyProperty.UnsetValue ? "unset" : "set")}, c IsTabStop local {(Endpoint(c, "order-c").ReadLocalValue(WC.Control.IsTabStopProperty) == W.DependencyProperty.UnsetValue ? "unset" : "set")}, d TabIndex {Endpoint(c, "order-d").TabIndex}");
        Check(a.ReadLocalValue(WC.Control.TabIndexProperty) == W.DependencyProperty.UnsetValue && a.TabIndex == int.MaxValue, "no prior: WinUI's default comes back (no local value)");
        Check(Endpoint(c, "order-c").ReadLocalValue(WC.Control.IsTabStopProperty) == W.DependencyProperty.UnsetValue, "IsTabStop's default comes back");
        Equal(7, Endpoint(c, "order-d").TabIndex, "a custom prior TabIndex comes back (W24.7)");
        Check(Equals(c0.ReadLocalValue(WC.Control.IsEnabledProperty), enabledLocal), "IsEnabled's local value (MAUI's) untouched");
        Equal("a -> b -> c -> d -> a", Traversal(c, "order-a", 4), "reading order again after removal");

        // KA4 (review M7): a search bar's endpoint is its AutoSuggestBox's text box; a scroll view (a WinUI Control) is none.
        // Reading order s1, search, s3; the declared order s3 (1), search (2), s1 (3): Tab must follow the declaration
        // through the search bar (verification M7: where the value lands isn't enough; WinUI's TabFocusNavigation=Local
        // could scope the inner text box's TabIndex to the AutoSuggestBox).
        c.Render(VStack(
            Entry("", _ => { }).AutomationId("order-s1").TabIndex(3).Width(160),
            SearchBar("", _ => { }).AutomationId("order-search").TabIndex(2).Width(200),
            Entry("", _ => { }).AutomationId("order-s3").TabIndex(1).Width(160),
            ScrollView(Label("scrolled")).AutomationId("order-scroll").TabIndex(6).Height(40)));
        await c.WaitFor(() => c.TryFind<IView>(v => v.AutomationId == "order-search")?.Handler?.PlatformView is WC.AutoSuggestBox { IsLoaded: true }, "the search bar to load");
        await c.Settle(300);
        var search = (WC.AutoSuggestBox)c.ById<IView>("order-search").Handler!.PlatformView!;
        var inner = Descendants(search).OfType<WC.TextBox>().FirstOrDefault() ?? throw new CheckFailedException("the AutoSuggestBox has no text box");
        var scroller = (W.DependencyObject)c.ById<IView>("order-scroll").Handler!.PlatformView!;
        static string Local(W.DependencyObject o, W.DependencyProperty p) => o.ReadLocalValue(p) == W.DependencyProperty.UnsetValue ? "unset" : $"{o.GetValue(p)}";
        WNote("WK.5", $"search: inner TextBox TabIndex {inner.TabIndex}; AutoSuggestBox TabIndex local {Local(search, WC.Control.TabIndexProperty)}, IsTabStop {search.IsTabStop}, TabFocusNavigation {search.TabFocusNavigation}; scroll view {scroller.GetType().Name} TabIndex local {Local(scroller, WC.Control.TabIndexProperty)}");
        await c.WaitFor(() => inner.TabIndex == 2, "the search bar's TabIndex on its inner text box (KA4)");
        // Verification M7, measured (run 48645207622): the AutoSuggestBox's TabFocusNavigation is Local, so its own TabIndex
        // places the search bar among its siblings; Reactor writes it there too.
        Equal(2, search.TabIndex, "the search bar's TabIndex on its AutoSuggestBox too (its TabFocusNavigation scopes the inner one)");
        Check(scroller.ReadLocalValue(WC.Control.TabIndexProperty) == W.DependencyProperty.UnsetValue, "a scroll view's ScrollViewer is not an endpoint (KA4)");
        var names = new Dictionary<object, string>(ReferenceEqualityComparer.Instance)
        {
            [Endpoint(c, "order-s1")] = "s1", [inner] = "search", [Endpoint(c, "order-s3")] = "s3",
        };
        Endpoint(c, "order-s3").Focus(W.FocusState.Keyboard);
        var path = new List<string> { "s3" };
        for (var i = 0; i < 3; i++)
        {
            W.Input.FocusManager.TryMoveFocus(W.Input.FocusNavigationDirection.Next, new W.Input.FindNextElementOptions { SearchRoot = NativeWindow(c.Window).Content.XamlRoot.Content });
            var focused = W.Input.FocusManager.GetFocusedElement(NativeWindow(c.Window).Content.XamlRoot);
            path.Add(focused is not null && names.TryGetValue(focused, out var name) ? name : focused?.GetType().Name ?? "none");
        }
        WNote("WK.6", $"TryMoveFocus(Next) through the search bar: {string.Join(" -> ", path)}");
        Equal("s3 -> search -> s1 -> s3", string.Join(" -> ", path), "Tab follows the declared order through the search bar's text box (KA4)");
    }

    private static IEnumerable<W.DependencyObject> Descendants(W.DependencyObject parent)
    {
        var count = W.Media.VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = W.Media.VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    // ── WCX: the context flyout on WinUI's own ContextFlyout ────────────────

    private sealed record FlyoutGateProps(List<string> Clicks, string? Version);

    private sealed class FlyoutGateApp : Component<FlyoutGateProps>
    {
        public override Element Render()
        {
            var (clicks, version) = (Props.Clicks, Props.Version);
            var label = Label("context target").AutomationId("cx-target").Height(60).Width(220);
            return VStack(version is null ? label : label.WithContextFlyout(MenuItems(
                MenuItem($"Copy {version}", () => clicks.Add($"copy {version}")),
                MenuSeparator(),
                MenuSubItem("More", MenuItem($"Deep {version}", () => clicks.Add($"deep {version}"))))));
        }
    }

    private static string FlyoutItems(WC.MenuFlyout flyout) =>
        string.Join(",", flyout.Items.Select(i => i switch
        {
            WC.MenuFlyoutItem item => item.Text,
            WC.MenuFlyoutSubItem sub => $"{sub.Text}[{string.Join(",", sub.Items.OfType<WC.MenuFlyoutItem>().Select(x => x.Text))}]",
            WC.MenuFlyoutSeparator => "|",
            _ => i.GetType().Name,
        }));

    private static async Task<WC.MenuFlyout> OpenFlyout(FixtureContext c, W.FrameworkElement target)
    {
        var flyout = target.ContextFlyout as WC.MenuFlyout ?? throw new CheckFailedException($"the native's ContextFlyout is {target.ContextFlyout?.GetType().Name ?? "null"}, not a MenuFlyout");
        flyout.ShowAt(target);
        await c.WaitFor(() => flyout.IsOpen, "the flyout to open");
        await c.Settle(200);
        return flyout;
    }

    /// <summary>
    /// WCX1–WCX3: the native's <c>ContextFlyout</c> is Reactor's <c>MenuFlyout</c>, rebuilt from the live records at each
    /// opening; a UIA invoke runs the record; a retired presentation's item runs nothing; a real right-click (SendInput)
    /// opens it; removal restores the prior value (none: the default <c>TextCommandBarFlyout</c> instance; a custom one); a
    /// handler replacement restores the old native and gives the new one Reactor's flyout; a newer owner is left.
    /// </summary>
    private static async Task WinContextMenuGate(FixtureContext c, ElementHandlerRegistry registry)
    {
        var clicks = new List<string>();
        c.Show(Component<FlyoutGateApp, FlyoutGateProps>(new(clicks, null)), registry);
        await c.WaitFor(() => c.TryFind<IView>(v => v.AutomationId == "cx-target") is { Handler.PlatformView: W.FrameworkElement { IsLoaded: true } }, "the label to load");
        var view = c.ById<IView>("cx-target");
        var target = (W.FrameworkElement)view.Handler!.PlatformView!;
        var defaultFlyout = target.ContextFlyout;
        WNote("WCX.0", $"undeclared: ContextFlyout {defaultFlyout?.GetType().Name ?? "null"} (local {(target.ReadLocalValue(W.UIElement.ContextFlyoutProperty) == W.DependencyProperty.UnsetValue ? "unset" : "set")})");

        c.Render(Component<FlyoutGateApp, FlyoutGateProps>(new(clicks, "1")));
        await c.Drain();
        var flyout = await OpenFlyout(c, target);
        WNote("WCX.1", $"declared: {flyout.GetType().Name} items [{FlyoutItems(flyout)}]");
        Equal("Copy 1,|,More[Deep 1]", FlyoutItems(flyout), "Reactor's flyout, built from the live records (positive control)");
        var copy1 = flyout.Items.OfType<WC.MenuFlyoutItem>().First();
        Equal("copy 1", await UiaInvoke(c, copy1, clicks), "a UIA invoke runs the record");
        flyout.Hide();
        await c.Settle(200);

        c.Render(Component<FlyoutGateApp, FlyoutGateProps>(new(clicks, "2")));
        await c.Drain();
        flyout = await OpenFlyout(c, target);
        Equal("Copy 2,|,More[Deep 2]", FlyoutItems(flyout), "the next opening reads the new records (CX2)");
        // CX4: the owner (node, rebinds, handler, native) is unchanged by a render, so an item the user saw runs the record
        // it showed, not the live one (K-4); only a retired declaration's item runs nothing (below).
        Equal("copy 1", await UiaInvoke(c, copy1, clicks), "an earlier presentation's item runs the record it showed (CX4, K-4)");
        var copy2 = flyout.Items.OfType<WC.MenuFlyoutItem>().First();
        flyout.Hide();
        await c.Settle(200);

        WinNative.SetForegroundWindow(Hwnd(c.Window));
        await c.WaitFor(() => WinNative.GetForegroundWindow() == Hwnd(c.Window), "the test window in the foreground");
        await WinInput.Click(target, right: true);
        await c.WaitFor(() => flyout.IsOpen, "a real right-click (SendInput) to open Reactor's flyout", 3000);
        WNote("WCX.2", $"right-click: open {flyout.IsOpen}, items [{FlyoutItems(flyout)}]");
        flyout.Hide();
        await c.Settle(200);

        c.Render(Component<FlyoutGateApp, FlyoutGateProps>(new(clicks, null)));
        await c.Drain();
        WNote("WCX.3", $"removed: ContextFlyout {target.ContextFlyout?.GetType().Name ?? "null"}, the default instance {ReferenceEquals(target.ContextFlyout, defaultFlyout)}, local {(target.ReadLocalValue(W.UIElement.ContextFlyoutProperty) == W.DependencyProperty.UnsetValue ? "unset" : "set")}");
        Check(target.ReadLocalValue(W.UIElement.ContextFlyoutProperty) == W.DependencyProperty.UnsetValue, "no prior value: ClearValue (no local value)");
        Check(ReferenceEquals(target.ContextFlyout, defaultFlyout), "WinUI's default flyout instance is back (W24.4)");
        Equal("", await UiaInvoke(c, copy2, clicks), "a retired declaration's item runs nothing (CX4)");

        // A custom prior value comes back.
        var custom = new WC.MenuFlyout();
        target.ContextFlyout = custom;
        c.Render(Component<FlyoutGateApp, FlyoutGateProps>(new(clicks, "3")));
        await c.Drain();
        Check(target.ContextFlyout is WC.MenuFlyout m && !ReferenceEquals(m, custom), "Reactor's flyout over the custom one");
        c.Render(Component<FlyoutGateApp, FlyoutGateProps>(new(clicks, null)));
        await c.Drain();
        Check(ReferenceEquals(target.ContextFlyout, custom), "the custom prior value is restored (W24.2's loss avoided)");
        target.ClearValue(W.UIElement.ContextFlyoutProperty);

        // A newer owner is left.
        c.Render(Component<FlyoutGateApp, FlyoutGateProps>(new(clicks, "4")));
        await c.Drain();
        var newer = new WC.MenuFlyout();
        target.ContextFlyout = newer;
        c.Render(Component<FlyoutGateApp, FlyoutGateProps>(new(clicks, null)));
        await c.Drain();
        Check(ReferenceEquals(target.ContextFlyout, newer), "a newer owner's flyout is left");
        target.ClearValue(W.UIElement.ContextFlyoutProperty);

        // A handler replacement: the old native restored, the new one gets Reactor's flyout, and removal restores it.
        c.Render(Component<FlyoutGateApp, FlyoutGateProps>(new(clicks, "5")));
        await c.Drain();
        view.Handler?.DisconnectHandler();
        var replacement = Microsoft.Maui.Platform.ElementExtensions.ToPlatform(view, c.Window.Handler!.MauiContext!) as W.FrameworkElement
            ?? throw new CheckFailedException("no replacement native");
        await c.Settle(200);
        WNote("WCX.4", $"handler replaced: a new native {!ReferenceEquals(replacement, target)}; the old one's {target.ContextFlyout?.GetType().Name ?? "null"} (local {(target.ReadLocalValue(W.UIElement.ContextFlyoutProperty) == W.DependencyProperty.UnsetValue ? "unset" : "set")}); the new one's {replacement.ContextFlyout?.GetType().Name ?? "null"}");
        Check(target.ReadLocalValue(W.UIElement.ContextFlyoutProperty) == W.DependencyProperty.UnsetValue, "the old native restored (the cleanup ran on the recorded native)");
        Check(replacement.ContextFlyout is WC.MenuFlyout, "the new native has Reactor's flyout");
        c.Render(Component<FlyoutGateApp, FlyoutGateProps>(new(clicks, null)));
        await c.Drain();
        Check(replacement.ReadLocalValue(W.UIElement.ContextFlyoutProperty) == W.DependencyProperty.UnsetValue, "removal restores the new native");
    }
#endif
}

