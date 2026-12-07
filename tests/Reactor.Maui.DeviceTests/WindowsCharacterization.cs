using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CButton = Microsoft.Maui.Controls.Button;
using CEntry = Microsoft.Maui.Controls.Entry;
using CLabel = Microsoft.Maui.Controls.Label;
using CMenuBarItem = Microsoft.Maui.Controls.MenuBarItem;
using CMenuFlyout = Microsoft.Maui.Controls.MenuFlyout;
using CMenuFlyoutItem = Microsoft.Maui.Controls.MenuFlyoutItem;
using CProgressBar = Microsoft.Maui.Controls.ProgressBar;
using MColors = Microsoft.Maui.Graphics.Colors;
#if WINDOWS
using W = Microsoft.UI.Xaml;
using WC = Microsoft.UI.Xaml.Controls;
#endif

namespace Reactor.Maui.DeviceTests;

// Spec 908 (4g): characterizations of WinUI-backed MAUI 11 and of the renderer on it, before 4g is designed. Like spec
// 906's, they log what they measure (W-rows, "#   W<n>.<k> ...") and assert only that each instrument works: every
// readback that could come back empty is paired with a positive control that shows the same probe can see a value. On
// demand: REACTOR_DEVICE_TEST_FILTER=Characterize_Win. Windows only (elsewhere they skip).
public static partial class Fixtures
{
    private static IEnumerable<Fixture> WindowsCharacterizationFixtures() =>
    [
        new("Characterize_Win_W1_Environment", WinEnvironment, 60, OnDemand: true),
        new("Characterize_Win_W2_InputInjection", WinInputInjection, 90, OnDemand: true),
        new("Characterize_Win_W3_WindowProperties", WinWindowProperties, 120, OnDemand: true),
        new("Characterize_Win_W4_TitleBar", WinTitleBar, 90, OnDemand: true),
        new("Characterize_Win_W5_MultiWindow", WinMultiWindow, 120, OnDemand: true),
        new("Characterize_Win_W6_MenuBar", WinMenuBar, 120, OnDemand: true),
        new("Characterize_Win_W7_ContextMenu", WinContextMenu, 90, OnDemand: true),
        new("Characterize_Win_W8_ToolTip", WinToolTip, 60, OnDemand: true),
        new("Characterize_Win_W9_TabOrder", WinTabOrder, 90, OnDemand: true),
        new("Characterize_Win_W10_ProgressColor", WinProgressColor, 60, OnDemand: true),
        new("Characterize_Win_W11_Carousel", WinCarousel, 90, OnDemand: true),
        new("Characterize_Win_W12_Animation", WinAnimation, 90, OnDemand: true),
        new("Characterize_Win_W13_EntryText", WinEntryText, 60, OnDemand: true),
        new("Characterize_Win_W14_NavigationTiming", WinNavigationTiming, 90, OnDemand: true),
        new("Characterize_Win_W15_Dialogs", WinDialogs, 90, OnDemand: true),
        // Rev 1 (the review of spec 908 rev 0): the evidence each blocker's design needs.
        new("Characterize_Win_W16_DialogOccupancy", WinDialogOccupancy, 90, OnDemand: true),
        new("Characterize_Win_W17_MenuBarRetainedTokens", WinMenuBarRetained, 150, OnDemand: true),
        new("Characterize_Win_W18_TitleBarRegions", WinTitleBarRegions, 90, OnDemand: true),
        new("Characterize_Win_W19_RadioContentWidth", WinRadioWidth, 60, OnDemand: true),
        new("Characterize_Win_W20_ScrollFinishes", WinScrollFinishes, 120, OnDemand: true),
        new("Characterize_Win_W21_NavigationInterposition", WinNavigationInterposition, 150, OnDemand: true),
        new("Characterize_Win_W22_ControlledEntryTrace", WinEntryTrace, 120, OnDemand: true),
        new("Characterize_Win_W23_SelectionLateEcho", WinSelectionLateEcho, 90, OnDemand: true),
        new("Characterize_Win_W24_Restoration", WinRestoration, 90, OnDemand: true),
        new("Characterize_Win_W25_EntryDrivers", WinEntryDrivers, 120, OnDemand: true),
        new("Characterize_Win_W26_TitleBarWrites", WinTitleBarWrites, 90, OnDemand: true),
    ];

    private static void WNote(string row, string line) => Console.WriteLine($"#   {row} {line}");

#if !WINDOWS
    private static Task WinOnly() => throw new SkipException("Windows only (spec 908)");
    private static Task WinEnvironment(FixtureContext c) => WinOnly();
    private static Task WinInputInjection(FixtureContext c) => WinOnly();
    private static Task WinWindowProperties(FixtureContext c) => WinOnly();
    private static Task WinTitleBar(FixtureContext c) => WinOnly();
    private static Task WinMultiWindow(FixtureContext c) => WinOnly();
    private static Task WinMenuBar(FixtureContext c) => WinOnly();
    private static Task WinContextMenu(FixtureContext c) => WinOnly();
    private static Task WinToolTip(FixtureContext c) => WinOnly();
    private static Task WinTabOrder(FixtureContext c) => WinOnly();
    private static Task WinProgressColor(FixtureContext c) => WinOnly();
    private static Task WinCarousel(FixtureContext c) => WinOnly();
    private static Task WinAnimation(FixtureContext c) => WinOnly();
    private static Task WinEntryText(FixtureContext c) => WinOnly();
    private static Task WinNavigationTiming(FixtureContext c) => WinOnly();
    private static Task WinDialogs(FixtureContext c) => WinOnly();
#else
    private static W.Window NativeWindow(Window window) =>
        window.Handler?.PlatformView as W.Window ?? throw new CheckFailedException("the window has no WinUI window");

    private static nint Hwnd(Window window) => WinRT.Interop.WindowNative.GetWindowHandle(NativeWindow(window));

    private static double Scale(Window window) => NativeWindow(window).Content?.XamlRoot?.RasterizationScale ?? double.NaN;

    private static W.FrameworkElement Native(IView view) =>
        view.Handler?.PlatformView as W.FrameworkElement ?? throw new CheckFailedException($"{view.GetType().Name} has no WinUI element");

    private static string WinBrush(W.Media.Brush? brush) => brush switch
    {
        null => "null",
        W.Media.SolidColorBrush s => $"#{s.Color.A:X2}{s.Color.R:X2}{s.Color.G:X2}{s.Color.B:X2}",
        var other => other.GetType().Name,
    };

    // ── W1: the environment the renderer runs in ───────────────────────────────

    private static async Task WinEnvironment(FixtureContext c)
    {
        var maui = typeof(Window).Assembly;
        WNote("W1.1", $"MAUI {maui.GetName().Version} ({maui.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false).OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion})");
        var xaml = System.Diagnostics.Process.GetCurrentProcess().Modules.Cast<System.Diagnostics.ProcessModule>()
            .FirstOrDefault(m => string.Equals(m.ModuleName, "Microsoft.UI.Xaml.dll", StringComparison.OrdinalIgnoreCase));
        WNote("W1.2", $"WinUI {xaml?.FileVersionInfo.FileVersion} from {xaml?.FileName}");
        WNote("W1.3", $"session {System.Diagnostics.Process.GetCurrentProcess().SessionId} {WinNative.SessionState()}; packaged {Microsoft.Maui.ApplicationModel.AppInfo.PackagingModel}");
        var desktop = WinNative.OpenInputDesktop(0, false, 0x0100 /* DESKTOP_SWITCHDESKTOP */);
        WNote("W1.4", $"input desktop {(desktop != 0 ? "open" : $"unavailable (error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()})")}");
        if (desktop != 0) WinNative.CloseDesktop(desktop);
        var hwnd = Hwnd(c.Window);
        WNote("W1.5", $"dpi {WinNative.GetDpiForWindow(hwnd)}, rasterization scale {Scale(c.Window)}, foreground {(WinNative.GetForegroundWindow() == hwnd ? "this window" : "another window")}");
        var settings = new global::Windows.UI.ViewManagement.UISettings();
        WNote("W1.6", $"UISettings.AnimationsEnabled {settings.AnimationsEnabled}; MAUI ticker SystemEnabled {(c.Window.Handler?.MauiContext?.Services.GetService(typeof(Microsoft.Maui.Animations.ITicker)) as Microsoft.Maui.Animations.ITicker)?.SystemEnabled.ToString() ?? "no ticker service"}; app theme {Application.Current?.RequestedTheme}");
        // Whether XAML renders frames in this session (a disconnected one may not): frames counted over 500 ms.
        var frames = 0;
        EventHandler<object> onFrame = (_, _) => frames++;
        W.Media.CompositionTarget.Rendering += onFrame;
        c.Show(Label("frames"));
        await Task.Delay(500);
        W.Media.CompositionTarget.Rendering -= onFrame;
        WNote("W1.7", $"CompositionTarget.Rendering frames in 500 ms: {frames}");
        Check(xaml is not null, "the WinUI module is loaded (the instrument reads modules)");
    }

    // ── W2: can the app inject input into itself? ──────────────────────────────

    private static async Task WinInputInjection(FixtureContext c)
    {
        var moves = 0;
        var keys = new List<string>();
        Microsoft.UI.Xaml.Input.PointerEventHandler onMove = (_, _) => moves++;
        var box = new CEntry { AutomationId = "w2-entry", WidthRequest = 200 };
        c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = "W2 target", HeightRequest = 200, AutomationId = "w2-target" }, box } });
        await c.WaitFor(() => box.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the entry to load");
        var target = Native(c.ById<CLabel>("w2-target"));
        var root = NativeWindow(c.Window).Content as W.UIElement ?? throw new CheckFailedException("no window content");
        root.AddHandler(W.UIElement.PointerMovedEvent, onMove, true);
        var text = (WC.TextBox)Native(box);
        text.TextChanged += (_, _) => keys.Add(text.Text);
        try
        {
            var hwnd = Hwnd(c.Window);
            WNote("W2.1", $"session {WinNative.SessionState()}; foreground {(WinNative.GetForegroundWindow() == hwnd ? "this window" : "another")}; SetForegroundWindow {WinNative.SetForegroundWindow(hwnd)}");
            var hasCursor = WinNative.GetCursorPos(out var cursor);
            WNote("W2.2", $"GetCursorPos {(hasCursor ? $"{cursor.X},{cursor.Y}" : $"failed (error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()})")}");
            // The target's center in screen pixels.
            var scale = Scale(c.Window);
            var center = target.TransformToVisual(root).TransformPoint(new global::Windows.Foundation.Point(target.ActualWidth / 2, target.ActualHeight / 2));
            var point = new WinNative.POINT { X = (int)(center.X * scale), Y = (int)(center.Y * scale) };
            WinNative.ClientToScreen(hwnd, ref point);
            // Positive control for the counter: a pointer event XAML raises itself is counted.
            var (sent, error) = WinNative.Send(WinNative.MoveTo(point.X, point.Y), WinNative.MoveTo(point.X + 5, point.Y + 5));
            await Task.Delay(400);
            WNote("W2.3", $"SendInput mouse moves to {point.X},{point.Y}: inserted {sent} of 2 (error {error}); PointerMoved seen {moves}");
            // The keyboard: focus the entry, then 'A' down and up.
            var focused = text.Focus(W.FocusState.Programmatic);
            await c.Drain();
            var (keySent, keyError) = WinNative.Send(WinNative.Key(0x41, false), WinNative.Key(0x41, true));
            await Task.Delay(400);
            WNote("W2.4", $"focus {focused} ({text.FocusState}); SendInput key A: inserted {keySent} of 2 (error {keyError}); text now '{text.Text}', changes {keys.Count}");
            // Windows.UI.Input.Preview.Injection, which an unpackaged app may use without a capability.
            try
            {
                var injector = global::Windows.UI.Input.Preview.Injection.InputInjector.TryCreate();
                if (injector is null) WNote("W2.5", "InputInjector.TryCreate: null");
                else
                {
                    var before = moves;
                    injector.InjectMouseInput([new global::Windows.UI.Input.Preview.Injection.InjectedInputMouseInfo { DeltaX = 3, DeltaY = 3, MouseOptions = global::Windows.UI.Input.Preview.Injection.InjectedInputMouseOptions.Move }]);
                    await Task.Delay(300);
                    WNote("W2.5", $"InputInjector created; injected move: PointerMoved +{moves - before}");
                }
            }
            catch (Exception ex)
            {
                WNote("W2.5", $"InputInjector: {ex.GetType().Name}: {ex.Message.Split('\n')[0]}");
            }
            // UI Automation's patterns, the in-process path the tests already use for buttons.
            var peer = W.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(text);
            var value = peer?.GetPattern(W.Automation.Peers.PatternInterface.Value) as W.Automation.Provider.IValueProvider;
            value?.SetValue("via UIA");
            await c.Drain();
            WNote("W2.6", $"UIA ValueProvider on the entry ({peer?.GetType().Name ?? "no peer"}): {(value is null ? "none" : $"SetValue -> MAUI Entry.Text '{box.Text}'")}");
            if (hasCursor) WinNative.SetCursorPos(cursor.X, cursor.Y);
            Check(peer is not null, "the UIA probe found the text box's automation peer (positive control for W2.6)");
        }
        finally
        {
            root.RemoveHandler(W.UIElement.PointerMovedEvent, onMove);
        }
    }

    // ── W3: window properties ──────────────────────────────────────────────────

    private static async Task WinWindowProperties(FixtureContext c)
    {
        var window = c.Window;
        var app = NativeWindow(window).AppWindow;
        var scale = Scale(window);
        string Read() => $"MAUI title '{window.Title}' x {window.X:0.#} y {window.Y:0.#} w {window.Width:0.#} h {window.Height:0.#} min {window.MinimumWidth:0.#}x{window.MinimumHeight:0.#} max {window.MaximumWidth:0.#}x{window.MaximumHeight:0.#}"
            + $" | AppWindow title '{app.Title}' pos {app.Position.X},{app.Position.Y} size {app.Size.Width}x{app.Size.Height} client {app.ClientSize.Width}x{app.ClientSize.Height} (px, scale {scale})";
        var sizeChanges = 0;
        window.SizeChanged += (_, _) => sizeChanges++;
        var original = (window.Title, window.X, window.Y, window.Width, window.Height);
        c.Show(Label("W3"));
        await c.Drain();
        WNote("W3.0", "initial: " + Read());
        try
        {
            window.Title = "W3 title";
            await c.Drain();
            WNote("W3.1", "Title set: " + Read());
            window.Width = 800;
            window.Height = 600;
            await c.Drain();
            await c.Settle(300);
            WNote("W3.2", "Width 800 Height 600: " + Read());
            window.X = 100;
            window.Y = 120;
            await c.Drain();
            await c.Settle(300);
            WNote("W3.3", "X 100 Y 120: " + Read());
            window.MinimumWidth = 700;
            window.MinimumHeight = 500;
            await c.Drain();
            app.Resize(new global::Windows.Graphics.SizeInt32((int)(400 * scale), (int)(300 * scale)));
            await c.Settle(300);
            WNote("W3.4", "Minimum 700x500, then AppWindow.Resize to 400x300 DIP: " + Read());
            var presenter = app.Presenter;
            string Pref(string name) => presenter.GetType().GetProperty(name)?.GetValue(presenter)?.ToString() ?? "null";
            WNote("W3.5", $"presenter {presenter.Kind}: PreferredMinimumWidth {Pref("PreferredMinimumWidth")} PreferredMinimumHeight {Pref("PreferredMinimumHeight")} PreferredMaximumWidth {Pref("PreferredMaximumWidth")}");
            window.MaximumWidth = 900;
            window.MaximumHeight = 700;
            await c.Drain();
            app.Resize(new global::Windows.Graphics.SizeInt32((int)(1200 * scale), (int)(1000 * scale)));
            await c.Settle(300);
            WNote("W3.6", "Maximum 900x700, then AppWindow.Resize to 1200x1000 DIP: " + Read() + $"; presenter PreferredMaximumWidth {Pref("PreferredMaximumWidth")}");
            // What a user's move and resize report back (the platform changing it, not MAUI).
            var before = sizeChanges;
            window.ClearValue(Window.MaximumWidthProperty);
            window.ClearValue(Window.MaximumHeightProperty);
            window.ClearValue(Window.MinimumWidthProperty);
            window.ClearValue(Window.MinimumHeightProperty);
            await c.Drain();
            WNote("W3.7", "min and max cleared: " + Read() + $"; presenter PreferredMinimumWidth {Pref("PreferredMinimumWidth")} PreferredMaximumWidth {Pref("PreferredMaximumWidth")}");
            app.Resize(new global::Windows.Graphics.SizeInt32((int)(640 * scale), (int)(480 * scale)));
            app.Move(new global::Windows.Graphics.PointInt32(200, 210));
            await c.Settle(500);
            WNote("W3.8", $"AppWindow.Resize 640x480 DIP and Move 200,210 px (the user's path): {Read()}; SizeChanged +{sizeChanges - before}");
            Check(app.Title == "W3 title", "the AppWindow readback sees MAUI's title (positive control)");
        }
        finally
        {
            window.Title = original.Title;
            window.Width = original.Width;
            window.Height = original.Height;
            window.X = original.X;
            window.Y = original.Y;
            await c.Drain();
        }
    }

    // ── W4: the title bar ──────────────────────────────────────────────────────

    private static async Task WinTitleBar(FixtureContext c)
    {
        var window = c.Window;
        var native = NativeWindow(window);
        var app = native.AppWindow;
        string Regions(Microsoft.UI.Input.NonClientRegionKind kind)
        {
            try
            {
                var rects = Microsoft.UI.Input.InputNonClientPointerSource.GetForWindowId(app.Id).GetRegionRects(kind);
                return $"{rects.Length}" + (rects.Length > 0 ? " [" + string.Join(" ", rects.Select(r => $"{r.X},{r.Y},{r.Width}x{r.Height}")) + "]" : "");
            }
            catch (Exception ex)
            {
                return ex.GetType().Name;
            }
        }
        string Read() => $"Window.ExtendsContentIntoTitleBar {native.ExtendsContentIntoTitleBar}; AppWindow.TitleBar.ExtendsContentIntoTitleBar {app.TitleBar.ExtendsContentIntoTitleBar} height option {app.TitleBar.PreferredHeightOption} height {app.TitleBar.Height}px; passthrough {Regions(Microsoft.UI.Input.NonClientRegionKind.Passthrough)}; caption {Regions(Microsoft.UI.Input.NonClientRegionKind.Caption)}";
        c.Show(Label("W4"));
        await c.Drain();
        WNote("W4.0", $"no TitleBar (MAUI's own): {Read()}");
        var trailing = new CButton { Text = "T" };
        var bar = new Microsoft.Maui.Controls.TitleBar { Title = "W4 title", Subtitle = "sub", TrailingContent = trailing };
        try
        {
            window.TitleBar = bar;
            await c.WaitFor(() => bar.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the title bar to load");
            await c.Settle(300);
            var platform = (W.FrameworkElement)bar.Handler!.PlatformView!;
            var texts = WinUITree.Walk(platform).OfType<WC.TextBlock>().Select(t => t.Text).Where(t => t.Length > 0).ToList();
            WNote("W4.1", $"TitleBar set: {platform.GetType().FullName} {platform.ActualWidth:0}x{platform.ActualHeight:0}, texts [{string.Join(",", texts)}]; {Read()}");
            bar.Title = "W4 changed";
            await c.Drain();
            WNote("W4.2", $"Title changed: texts [{string.Join(",", WinUITree.Walk(platform).OfType<WC.TextBlock>().Select(t => t.Text).Where(t => t.Length > 0))}]");
            bar.TrailingContent = null;
            await c.Settle(300);
            WNote("W4.3", $"TrailingContent removed: {Read()}");
            window.TitleBar = null;
            await c.Settle(300);
            WNote("W4.4", $"TitleBar removed (null): {Read()}; the old bar's handler {(bar.Handler is null ? "disconnected" : "still connected")}, still in the tree {platform.XamlRoot is not null && platform.IsLoaded}");
            Check(texts.Contains("W4 title"), "the tree readback sees the title (positive control)");
        }
        finally
        {
            window.TitleBar = null;
        }
    }

    // ── W5: a second window ────────────────────────────────────────────────────

    private sealed record WinEffectProps(List<string> Log);

    private sealed class WinEffectView : Component<WinEffectProps>
    {
        public override Element Render()
        {
            UseEffect(() =>
            {
                Props.Log.Add("mount");
                return () => Props.Log.Add("cleanup");
            }, Array.Empty<object>());
            return Label("second window").AutomationId("w5-label");
        }
    }

    private static async Task WinMultiWindow(FixtureContext c)
    {
        var app = Application.Current ?? throw new CheckFailedException("no application");
        var log = new List<string>();
        var events = new List<string>();
        var second = new ReactorWindow(Component<WinEffectView, WinEffectProps>(new(log))) { Title = "W5 second" };
        second.Created += (_, _) => events.Add("second Created");
        second.Activated += (_, _) => events.Add("second Activated");
        second.Deactivated += (_, _) => events.Add("second Deactivated");
        second.Destroying += (_, _) => events.Add("second Destroying");
        c.Window.Activated += (_, _) => events.Add("first Activated");
        c.Window.Deactivated += (_, _) => events.Add("first Deactivated");
        var before = app.Windows.Count;
        c.Show(Label("W5 first"));
        app.OpenWindow(second);
        try
        {
            await c.WaitFor(() => second.Handler?.PlatformView is W.Window, "the second window's handler", 10000);
            await c.Settle(800);
            var first = Hwnd(c.Window);
            var hwnd = Hwnd(second);
            var label = second.Page is { } page ? FindIn<ILabel>(page, l => l.Text == "second window") : null;
            WNote("W5.1", $"windows {before} -> {app.Windows.Count}; hwnd distinct {first != hwnd}; same dispatcher {ReferenceEquals(second.Dispatcher, c.Window.Dispatcher)}, dispatch required {second.Dispatcher.IsDispatchRequired}; label {(label is null ? "not found" : $"found, loaded {((VisualElement)label).IsLoaded}")}; effects [{string.Join(",", log)}]; events [{string.Join(", ", events)}]");
            WNote("W5.2", $"second AppWindow title '{NativeWindow(second).AppWindow.Title}', size {NativeWindow(second).AppWindow.Size.Width}x{NativeWindow(second).AppWindow.Size.Height}");
            second.Render(Label("second window, re-rendered").AutomationId("w5-label"));
            await c.Drain();
            WNote("W5.3", $"re-render: label '{(second.Page is { } p2 ? FindIn<ILabel>(p2, _ => true)?.Text : null)}'");
            events.Clear();
            app.CloseWindow(second);
            await c.WaitFor(() => log.Contains("cleanup"), "the second window's effect cleanup", 10000);
            await c.Settle(300);
            WNote("W5.4", $"closed: windows {app.Windows.Count}; effects [{string.Join(",", log)}]; events [{string.Join(", ", events)}]");
            Check(log.Contains("mount"), "the effect ran in the second window (positive control for the cleanup)");
        }
        finally
        {
            if (app.Windows.Contains(second)) app.CloseWindow(second);
        }
    }

    private static T? FindIn<T>(IVisualTreeElement root, Func<T, bool> predicate) where T : class
    {
        var pending = new Stack<IVisualTreeElement>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (ReactorVisualTree.Resolve(node) is T match && predicate(match)) return match;
            foreach (var child in node.GetVisualChildren()) pending.Push(child);
        }
        return null;
    }

    // ── W6: the menu bar ───────────────────────────────────────────────────────

    private static string WinMenuBarState(Window window)
    {
        var bars = WinUITree.Walk(NativeWindow(window).Content).OfType<WC.MenuBar>().ToList();
        return bars.Count == 0 ? "no WinUI MenuBar" : string.Join(" | ", bars.Select(b =>
            $"MenuBar visible {b.Visibility} {b.ActualWidth:0}x{b.ActualHeight:0}: " + string.Join("; ", b.Items.Select(i =>
                $"{i.Title}[{string.Join(",", i.Items.Select(x => x is WC.MenuFlyoutItem f ? $"{f.Text}{(f.KeyboardAccelerators.Count > 0 ? "(" + string.Join("+", f.KeyboardAccelerators.Select(k => $"{k.Modifiers}-{k.Key}")) + ")" : "")}{(f.IsEnabled ? "" : " disabled")}" : x.GetType().Name))}]"))));
    }

    private static async Task<string> WinInvokeMenuBar(Window window, string title, string text)
    {
        var item = WinUITree.Walk(NativeWindow(window).Content).OfType<WC.MenuBar>().SelectMany(b => b.Items).Where(i => i.Title == title)
            .SelectMany(i => i.Items).OfType<WC.MenuFlyoutItem>().FirstOrDefault(i => i.Text == text);
        if (item is null) return "item not found";
        new W.Automation.Peers.MenuFlyoutItemAutomationPeer(item).Invoke();
        await Task.Delay(200);
        return "invoked";
    }

    private static async Task WinMenuBar(FixtureContext c)
    {
        var clicks = new List<string>();
        // Plain MAUI first: a page's MenuBarItems.
        var open = new CMenuFlyoutItem { Text = "Open" };
        open.KeyboardAccelerators.Add(new KeyboardAccelerator { Modifiers = KeyboardAcceleratorModifiers.Ctrl, Key = "O" });
        open.Clicked += (_, _) => clicks.Add("maui Open");
        var page = new ContentPage { Content = new CLabel { Text = "W6 MAUI" } };
        page.MenuBarItems.Add(new CMenuBarItem { Text = "File" });
        ((CMenuBarItem)page.MenuBarItems[0]).Add(open);
        c.Pages.Set(page);
        await c.WaitFor(() => page.IsLoaded, "the MAUI page to load");
        await c.Settle(300);
        var mauiBar = WinMenuBarState(c.Window);
        WNote("W6.1", $"MAUI page MenuBarItems: {mauiBar}");
        WNote("W6.2", $"invoke File/Open (UIA): {await WinInvokeMenuBar(c.Window, "File", "Open")}; clicks [{string.Join(",", clicks)}]");
        // Reactor's menu bar (spec 906 §7.4.2) on Windows.
        clicks.Clear();
        Action<bool>? setDisabled = null;
        c.Show(Component<WinMenuPage, WinMenuProps>(new(clicks, s => setDisabled = s)));
        await LoadedPage<ContentPage>(c);
        await c.Settle(300);
        WNote("W6.3", $"Reactor Page(...).MenuBar(...): {WinMenuBarState(c.Window)}");
        WNote("W6.4", $"invoke Edit/Copy (UIA): {await WinInvokeMenuBar(c.Window, "Edit", "Copy")}; clicks [{string.Join(",", clicks)}]");
        setDisabled!(true);
        await c.Settle(300);
        WNote("W6.5", $"rebuilt (Copy removed, Paste added): {WinMenuBarState(c.Window)}");
        clicks.Clear();
        WNote("W6.6", $"invoke Edit/Paste (UIA): {await WinInvokeMenuBar(c.Window, "Edit", "Paste")}; clicks [{string.Join(",", clicks)}]");
        c.Render(Page("no menus", Label("W6 none")));
        await c.Settle(300);
        WNote("W6.7", $"menus removed: {WinMenuBarState(c.Window)}");
        // MAUI's Windows menu bar lives in the toolbar a NavigationPage (or Shell) provides: the same pages inside one.
        clicks.Clear();
        var hosted = new ContentPage { Content = new CLabel { Text = "W6 hosted" } };
        var file = new CMenuBarItem { Text = "File" };
        var hostedOpen = new CMenuFlyoutItem { Text = "Open" };
        hostedOpen.KeyboardAccelerators.Add(new KeyboardAccelerator { Modifiers = KeyboardAcceleratorModifiers.Ctrl, Key = "O" });
        hostedOpen.Clicked += (_, _) => clicks.Add("maui Open (navigation page)");
        file.Add(hostedOpen);
        hosted.MenuBarItems.Add(file);
        c.Unmount();
        c.Pages.Set(new NavigationPage(hosted));
        await c.WaitFor(() => hosted.IsLoaded, "the hosted MAUI page to load");
        await c.Settle(300);
        mauiBar = WinMenuBarState(c.Window);
        WNote("W6.8", $"MAUI page in a NavigationPage: {mauiBar}");
        WNote("W6.9", $"invoke File/Open (UIA): {await WinInvokeMenuBar(c.Window, "File", "Open")}; clicks [{string.Join(",", clicks)}]");
        clicks.Clear();
        c.Show(Component<WinMenuStack, WinMenuProps>(new(clicks, s => setDisabled = s)));
        await c.WaitFor(() => c.TryFind<ILabel>(l => l.Text == "W6 Reactor") is VisualElement { IsLoaded: true }, "the Reactor page in a stack to load");
        await c.Settle(300);
        WNote("W6.10", $"Reactor Page(...).MenuBar(...) in a NavigationStack: {WinMenuBarState(c.Window)}");
        WNote("W6.11", $"invoke Edit/Copy (UIA): {await WinInvokeMenuBar(c.Window, "Edit", "Copy")}; clicks [{string.Join(",", clicks)}]");
        setDisabled!(true);
        await c.Settle(300);
        clicks.Clear();
        WNote("W6.12", $"rebuilt: {WinMenuBarState(c.Window)}; invoke Edit/Paste: {await WinInvokeMenuBar(c.Window, "Edit", "Paste")}; clicks [{string.Join(",", clicks)}]");
        Check(mauiBar.Contains("MenuBar"), "the readback finds MAUI's own menu bar in a navigation page (positive control for W6.1-W6.12)");
    }

    private sealed record WinMenuProps(List<string> Clicks, Action<Action<bool>> Expose);

    private sealed class WinMenuPage : Component<WinMenuProps>
    {
        public override Element Render()
        {
            var (rebuilt, setRebuilt) = UseState(false);
            Props.Expose(setRebuilt);
            var copy = MenuItem("Copy", () => Props.Clicks.Add("reactor Copy")) with { KeyboardAccelerators = [Accelerator("C", KeyboardAcceleratorModifiers.Ctrl)] };
            var paste = MenuItem("Paste", () => Props.Clicks.Add("reactor Paste")) with { KeyboardAccelerators = [Accelerator("V", KeyboardAcceleratorModifiers.Ctrl)] };
            return Page("W6 Reactor", Label("W6 Reactor")).MenuBar(Menu("Edit", rebuilt ? paste : copy));
        }
    }

    private sealed class WinMenuStack : Component<WinMenuProps>
    {
        public override Element Render()
        {
            var (rebuilt, setRebuilt) = UseState(false);
            Props.Expose(setRebuilt);
            var copy = MenuItem("Copy", () => Props.Clicks.Add("reactor Copy")) with { KeyboardAccelerators = [Accelerator("C", KeyboardAcceleratorModifiers.Ctrl)] };
            var paste = MenuItem("Paste", () => Props.Clicks.Add("reactor Paste")) with { KeyboardAccelerators = [Accelerator("V", KeyboardAcceleratorModifiers.Ctrl)] };
            return NavigationStack([Page("W6 Reactor", Label("W6 Reactor")).MenuBar(Menu("Edit", rebuilt ? paste : copy))]);
        }
    }

    // ── W7: context menus ──────────────────────────────────────────────────────

    private static string WinFlyout(W.FrameworkElement element) => element.ContextFlyout switch
    {
        null => "no ContextFlyout",
        WC.MenuFlyout menu => $"MenuFlyout [{string.Join(",", menu.Items.Select(i => i is WC.MenuFlyoutItem f ? f.Text : i.GetType().Name))}]",
        var other => other.GetType().Name,
    };

    private static async Task WinContextMenu(FixtureContext c)
    {
        var clicks = new List<string>();
        var copy = new CMenuFlyoutItem { Text = "Copy" };
        copy.Clicked += (_, _) => clicks.Add("maui Copy");
        var label = new CLabel { Text = "W7 MAUI", AutomationId = "w7-maui" };
        FlyoutBase.SetContextFlyout(label, new CMenuFlyout { copy });
        c.ShowNative(new VerticalStackLayout { Children = { label } });
        await c.WaitFor(() => label.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the label to load");
        var native = Native(label);
        WNote("W7.1", $"MAUI FlyoutBase.ContextFlyout on {native.GetType().Name}: {WinFlyout(native)}");
        if (native.ContextFlyout is WC.MenuFlyout menu && menu.Items.FirstOrDefault() is WC.MenuFlyoutItem first)
        {
            menu.ShowAt(native);
            await c.Settle(300);
            WNote("W7.2", $"ShowAt: open {menu.IsOpen}; open popups {W.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(native.XamlRoot).Count}");
            new W.Automation.Peers.MenuFlyoutItemAutomationPeer(first).Invoke();
            await c.Settle(300);
            WNote("W7.3", $"invoke Copy (UIA): clicks [{string.Join(",", clicks)}]; open {menu.IsOpen}");
            menu.Hide();
        }
        // Reactor's .WithContextFlyout(...) on Windows.
        clicks.Clear();
        c.Show(Label("W7 Reactor").AutomationId("w7-reactor").WithContextFlyout(MenuItems(MenuItem("Delete", () => clicks.Add("reactor Delete")))));
        var reactor = await Loaded<ILabel>(c, "w7-reactor");
        await c.Settle(200);
        var rnative = Native(reactor);
        WNote("W7.4", $"Reactor WithContextFlyout on {rnative.GetType().Name}: {WinFlyout(rnative)}");
        if (rnative.ContextFlyout is WC.MenuFlyout rmenu && rmenu.Items.OfType<WC.MenuFlyoutItem>().FirstOrDefault() is { } del)
        {
            new W.Automation.Peers.MenuFlyoutItemAutomationPeer(del).Invoke();
            await c.Settle(300);
            WNote("W7.5", $"invoke Delete (UIA): clicks [{string.Join(",", clicks)}]");
        }
        c.Render(Label("W7 Reactor").AutomationId("w7-reactor"));
        await c.Settle(200);
        WNote("W7.6", $"menu removed by re-render: {WinFlyout(Native(reactor))}");
        Check(native.ContextFlyout is not null, "the readback sees MAUI's own context flyout (positive control)");
    }

    // ── W8: tooltips ───────────────────────────────────────────────────────────

    private static string WinTip(W.DependencyObject element) => WC.ToolTipService.GetToolTip(element) switch
    {
        null => "null",
        string s => $"'{s}'",
        WC.ToolTip t => $"ToolTip '{t.Content}'",
        var other => other.GetType().Name + " " + other,
    };

    private static async Task WinToolTip(FixtureContext c)
    {
        var button = new CButton { Text = "W8", AutomationId = "w8" };
        ToolTipProperties.SetText(button, "tip one");
        c.ShowNative(new VerticalStackLayout { Children = { button } });
        await c.WaitFor(() => button.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the button to load");
        var native = Native(button);
        var first = WinTip(native);
        WNote("W8.1", $"MAUI ToolTipProperties.Text: {first}");
        ToolTipProperties.SetText(button, "tip two");
        await c.Drain();
        WNote("W8.2", $"changed: {WinTip(native)}");
        ToolTipProperties.SetText(button, null!);
        await c.Drain();
        WNote("W8.3", $"set null: {WinTip(native)}");
        c.Show(Button("W8 Reactor", () => { }).AutomationId("w8r").ToolTip("reactor tip"));
        var reactor = await Loaded<IButton>(c, "w8r");
        WNote("W8.4", $"Reactor .ToolTip: {WinTip(Native(reactor))}");
        c.Render(Button("W8 Reactor", () => { }).AutomationId("w8r"));
        await c.Drain();
        WNote("W8.5", $"Reactor tooltip removed by re-render: {WinTip(Native(reactor))}");
        Check(first.Contains("tip one"), "the readback sees MAUI's own tooltip (positive control for W8.4, W8.5)");
    }

    // ── W9: tab order ──────────────────────────────────────────────────────────

    private static async Task WinTabOrder(FixtureContext c)
    {
        c.Show(VStack(
            Entry("", _ => { }).AutomationId("a").TabIndex(3),
            Entry("", _ => { }).AutomationId("b").TabIndex(1),
            Entry("", _ => { }).AutomationId("c").IsTabStop(false),
            Entry("", _ => { }).AutomationId("d").TabIndex(2)));
        var ids = new[] { "a", "b", "c", "d" };
        foreach (var id in ids) await Loaded<IEntry>(c, id);
        await c.Settle(200);
        var natives = ids.ToDictionary(id => id, id => (WC.Control)Native(c.ById<IEntry>(id)));
        WNote("W9.1", "native TabIndex/IsTabStop: " + string.Join(", ", ids.Select(id => $"{id} {natives[id].TabIndex}/{natives[id].IsTabStop}")));
        var root = NativeWindow(c.Window).Content.XamlRoot;
        var focused = natives["b"].Focus(W.FocusState.Keyboard);
        await c.Drain();
        var order = new List<string>();
        for (var i = 0; i < 5; i++)
        {
            var now = W.Input.FocusManager.GetFocusedElement(root);
            order.Add(natives.FirstOrDefault(p => ReferenceEquals(p.Value, now)).Key ?? now?.GetType().Name ?? "null");
            W.Input.FocusManager.TryMoveFocus(W.Input.FocusNavigationDirection.Next, new W.Input.FindNextElementOptions { SearchRoot = NativeWindow(c.Window).Content });
            await c.Drain();
        }
        WNote("W9.2", $"focus b ({focused}), then TryMoveFocus(Next) x4: [{string.Join(" -> ", order)}]");
        c.Render(VStack(
            Entry("", _ => { }).AutomationId("a"),
            Entry("", _ => { }).AutomationId("b"),
            Entry("", _ => { }).AutomationId("c"),
            Entry("", _ => { }).AutomationId("d")));
        await c.Drain();
        WNote("W9.3", "modifiers removed by re-render: " + string.Join(", ", ids.Select(id => $"{id} {natives[id].TabIndex}/{natives[id].IsTabStop}")));
        Check(focused, "programmatic keyboard focus took (positive control for the traversal)");
    }

    // ── W10: the progress bar's color ──────────────────────────────────────────

    private static async Task WinProgressColor(FixtureContext c)
    {
        var bar = new CProgressBar { Progress = 0.5, WidthRequest = 200 };
        c.ShowNative(new VerticalStackLayout { Children = { bar } });
        await c.WaitFor(() => bar.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the bar to load");
        var native = (WC.ProgressBar)Native(bar);
        string Read() => $"Foreground {WinBrush(native.Foreground)} (local {(native.ReadLocalValue(WC.Control.ForegroundProperty) == W.DependencyProperty.UnsetValue ? "unset" : "set")})";
        var initial = Read();
        WNote("W10.1", $"default: {initial}");
        bar.ProgressColor = MColors.Red;
        await c.Drain();
        var red = Read();
        WNote("W10.2", $"ProgressColor red: {red}");
        bar.ProgressColor = null;
        await c.Drain();
        WNote("W10.3", $"ProgressColor null: {Read()}; equals the default {Read() == initial}");
        c.Show((ProgressBar(0.5) with { ProgressColor = MColors.Green }).AutomationId("w10r"));
        var reactor = (WC.ProgressBar)Native(await Loaded<IProgress>(c, "w10r"));
        WNote("W10.4", $"Reactor ProgressColor green: Foreground {WinBrush(reactor.Foreground)}");
        c.Render(ProgressBar(0.5).AutomationId("w10r"));
        await c.Drain();
        WNote("W10.5", $"Reactor ProgressColor removed: Foreground {WinBrush(reactor.Foreground)} (local {(reactor.ReadLocalValue(WC.Control.ForegroundProperty) == W.DependencyProperty.UnsetValue ? "unset" : "set")})");
        Check(red != initial, "the readback sees the red (positive control)");
    }

    // ── W11: the carousel ──────────────────────────────────────────────────────

    private static async Task WinCarousel(FixtureContext c)
    {
        var events = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var carousel = new CarouselView
        {
            ItemsSource = Enumerable.Range(0, 5).Select(i => $"item {i}").ToList(),
            ItemTemplate = new DataTemplate(() => { var l = new CLabel(); l.SetBinding(CLabel.TextProperty, "."); return l; }),
            HeightRequest = 200,
            WidthRequest = 300,
        };
        carousel.PositionChanged += (_, e) => events.Add($"{clock.ElapsedMilliseconds}ms Position {e.PreviousPosition}->{e.CurrentPosition}");
        carousel.CurrentItemChanged += (_, e) => events.Add($"{clock.ElapsedMilliseconds}ms CurrentItem {e.CurrentItem}");
        var indicator = new IndicatorView { HeightRequest = 20 };
        carousel.IndicatorView = indicator;
        c.ShowNative(new VerticalStackLayout { Children = { carousel, indicator } });
        await c.WaitFor(() => carousel.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the carousel to load");
        await c.Settle(500);
        WNote("W11.1", $"platform: {CarouselPlatform.Describe(carousel)}; indicator {CarouselPlatform.IndicatorState(indicator)}; state {CarouselPlatform.State(carousel)}; centered {CarouselPlatform.Centered(carousel)}; events [{string.Join(", ", events)}]");
        events.Clear();
        clock.Restart();
        carousel.ScrollTo(3, position: ScrollToPosition.Center, animate: true);
        await c.Settle(1500);
        WNote("W11.2", $"ScrollTo(3, animated): events [{string.Join(", ", events)}]; Position {carousel.Position}; state {CarouselPlatform.State(carousel)}; centered {CarouselPlatform.Centered(carousel)}");
        events.Clear();
        clock.Restart();
        carousel.Position = 1;
        await c.Settle(1500);
        WNote("W11.3", $"Position = 1: events [{string.Join(", ", events)}]; Position {carousel.Position}; state {CarouselPlatform.State(carousel)}; centered {CarouselPlatform.Centered(carousel)}");
        events.Clear();
        clock.Restart();
        var scroller = CarouselPlatform.Scroller(carousel);
        scroller.ChangeView(scroller.ViewportWidth * 2, null, null, disableAnimation: true);
        await c.Settle(1500);
        WNote("W11.4", $"ScrollViewer.ChangeView to page 2 (a platform scroll): events [{string.Join(", ", events)}]; Position {carousel.Position}; state {CarouselPlatform.State(carousel)}");
        Check(CarouselPlatform.Centered(carousel) != "-", "the readback finds the item texts (positive control)");
    }

    // ── W12: animations ────────────────────────────────────────────────────────

    private static async Task WinAnimation(FixtureContext c)
    {
        var label = new CLabel { Text = "W12", AutomationId = "w12" };
        c.ShowNative(new VerticalStackLayout { Children = { label } });
        await c.WaitFor(() => label.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the label to load");
        var native = Native(label);
        var samples = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var fade = label.FadeToAsync(0.2, 600);
        while (!fade.IsCompleted && clock.ElapsedMilliseconds < 3000)
        {
            samples.Add($"{clock.ElapsedMilliseconds}:{native.Opacity:0.##}");
            await Task.Delay(60);
        }
        var finished = await fade;
        WNote("W12.1", $"FadeToAsync(0.2, 600): finished {!finished} after {clock.ElapsedMilliseconds} ms; native opacity samples [{string.Join(" ", samples)}]; final {native.Opacity:0.##}");
        WNote("W12.2", $"native transform {native.RenderTransform?.GetType().Name}, Translation {native.Translation}, Scale {native.Scale}, Rotation {native.Rotation}");
        Check(samples.Count > 1, "the sampler ran during the animation");
    }

    // ── W13: entry text: platform coercion and the event timing ───────────────

    private static async Task WinEntryText(FixtureContext c)
    {
        var events = new List<string>();
        var entry = new CEntry { MaxLength = 3, Text = "abcdef", WidthRequest = 200 };
        entry.TextChanged += (_, e) => events.Add($"Entry.TextChanged '{e.OldTextValue}'->'{e.NewTextValue}'");
        c.ShowNative(new VerticalStackLayout { Children = { entry } });
        await c.WaitFor(() => entry.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the entry to load");
        var box = (WC.TextBox)Native(entry);
        box.TextChanged += (_, _) => events.Add($"TextBox.TextChanged '{box.Text}'");
        WNote("W13.1", $"MaxLength 3, Text 'abcdef' before load: Entry '{entry.Text}', TextBox '{box.Text}' (MaxLength {box.MaxLength}); events [{string.Join(", ", events)}]");
        events.Clear();
        entry.Text = "xyz123";
        var synchronous = string.Join(", ", events);
        await c.Drain();
        await c.Settle(200);
        WNote("W13.2", $"Entry.Text = 'xyz123' after load: Entry '{entry.Text}', TextBox '{box.Text}'; during the setter [{synchronous}]; after [{string.Join(", ", events)}]");
        events.Clear();
        box.Text = "hello world";
        synchronous = string.Join(", ", events);
        await c.Drain();
        await c.Settle(200);
        WNote("W13.3", $"TextBox.Text = 'hello world' (Platform.Type's path): Entry '{entry.Text}', TextBox '{box.Text}'; during the setter [{synchronous}]; after [{string.Join(", ", events)}]");
        Check(box.Text.Length > 0, "the readback sees the text box's text (positive control)");
    }

    // ── W14: navigation timing ─────────────────────────────────────────────────

    private static async Task WinNavigationTiming(FixtureContext c)
    {
        var root = new ContentPage { Title = "root", Content = new CLabel { Text = "root" } };
        var navigation = new NavigationPage(root);
        c.Pages.Set(navigation);
        await c.WaitFor(() => root.IsLoaded, "the root to load");
        await c.Settle(300);
        var events = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var detail = new ContentPage { Title = "detail", Content = new CLabel { Text = "detail" } };
        detail.Appearing += (_, _) => events.Add($"{clock.ElapsedMilliseconds}ms detail Appearing");
        detail.Loaded += (_, _) => events.Add($"{clock.ElapsedMilliseconds}ms detail Loaded");
        root.Disappearing += (_, _) => events.Add($"{clock.ElapsedMilliseconds}ms root Disappearing");
        var push = navigation.PushAsync(detail, animated: true);
        events.Add($"{clock.ElapsedMilliseconds}ms PushAsync returned (completed {push.IsCompleted}); CurrentPage {navigation.CurrentPage.Title}");
        await push;
        events.Add($"{clock.ElapsedMilliseconds}ms PushAsync completed");
        await c.Settle(800);
        WNote("W14.1", $"animated push: [{string.Join(", ", events)}]");
        events.Clear();
        clock.Restart();
        var pop = navigation.PopAsync(animated: true);
        events.Add($"{clock.ElapsedMilliseconds}ms PopAsync returned (completed {pop.IsCompleted}); CurrentPage {navigation.CurrentPage.Title}");
        await pop;
        events.Add($"{clock.ElapsedMilliseconds}ms PopAsync completed");
        WNote("W14.2", $"animated pop: [{string.Join(", ", events)}]");
        Check(navigation.CurrentPage == root, "the stack went back (positive control)");
    }

    // ── W15: dialogs ───────────────────────────────────────────────────────────

    private static async Task WinDialogs(FixtureContext c)
    {
        var page = new ContentPage { Content = new CLabel { Text = "W15" } };
        c.Pages.Set(page);
        await c.WaitFor(() => page.IsLoaded, "the page to load");
        var root = NativeWindow(c.Window).Content.XamlRoot;
        var sheet = page.DisplayActionSheetAsync("Share", "Cancel", null, "Mail", "Copy");
        await c.Settle(600);
        var popups = W.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Count;
        foreach (var popup in W.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(root))
        {
            if (popup.Child is null) continue;
            var tree = WinUITree.Walk(popup.Child).Take(60).Select(n => n is WC.TextBlock t ? $"TextBlock'{t.Text}'" : n is WC.Button b ? $"Button'{b.Content}'" : n.GetType().Name);
            WNote("W15.1", $"action sheet popup {popup.Child?.GetType().FullName}: {string.Join(" ", tree)}");
        }
        foreach (var popup in W.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(root)) popup.IsOpen = false;
        await c.Settle(300);
        WNote("W15.2", $"action sheet after closing its popup: completed {sheet.IsCompleted}, result '{(sheet.IsCompleted ? sheet.Result : "-")}'");
        // WinUI's rule: one open ContentDialog per XAML root. Ours, awaited, so the failure can't crash the app.
        var first = new WC.ContentDialog { Title = "first", CloseButtonText = "Close", XamlRoot = root };
        var shown = first.ShowAsync();
        await c.Settle(400);
        var second = new WC.ContentDialog { Title = "second", CloseButtonText = "Close", XamlRoot = root };
        string outcome;
        try
        {
            var task = second.ShowAsync().AsTask();
            await Task.WhenAny(task, Task.Delay(1000));
            outcome = task.IsFaulted ? $"failed: {task.Exception!.InnerException!.GetType().Name}: {task.Exception.InnerException.Message.Split('\n')[0]}" : task.IsCompleted ? "completed" : "pending (queued?)";
            second.Hide();
        }
        catch (Exception ex)
        {
            outcome = $"threw: {ex.GetType().Name}: {ex.Message.Split('\n')[0]}";
        }
        WNote("W15.3", $"a second ContentDialog while one is open: {outcome}");
        first.Hide();
        await c.Settle(300);
        WNote("W15.4", $"MAUI's DisplayAlertAsync awaits ContentDialog.ShowAsync in an async void handler (AlertManager.Windows OnAlertRequested): a failure there is unobservable and ends the process (baseline: Dialogs_AnAlertOutsideTheQueue crashed with 0xC000027B)");
        Check(popups > 0, "the action sheet was found among the open popups (positive control for W15.1)");
    }
#endif
}
