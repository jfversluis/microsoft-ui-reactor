using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CButton = Microsoft.Maui.Controls.Button;
using CLabel = Microsoft.Maui.Controls.Label;
using CProgressBar = Microsoft.Maui.Controls.ProgressBar;
using CRadioButton = Microsoft.Maui.Controls.RadioButton;
using MColors = Microsoft.Maui.Graphics.Colors;
#if WINDOWS
using MAlertDialog = Microsoft.Maui.Controls.Platform.AlertDialog;
using W = Microsoft.UI.Xaml;
using WC = Microsoft.UI.Xaml.Controls;
using WInput = Microsoft.UI.Input;
#endif

namespace Reactor.Maui.DeviceTests;

// Spec 908 rev 1: the characterizations the review of rev 0 asked for (W16-W24), one per blocker or "also" item whose
// design needs Windows evidence. Like W1-W15 they log what they measure and assert only their positive controls.
public static partial class Fixtures
{
#if !WINDOWS
    private static Task WinDialogOccupancy(FixtureContext c) => WinOnly();
    private static Task WinMenuBarRetained(FixtureContext c) => WinOnly();
    private static Task WinTitleBarRegions(FixtureContext c) => WinOnly();
    private static Task WinRadioWidth(FixtureContext c) => WinOnly();
    private static Task WinScrollFinishes(FixtureContext c) => WinOnly();
    private static Task WinNavigationInterposition(FixtureContext c) => WinOnly();
    private static Task WinEntryTrace(FixtureContext c) => WinOnly();
    private static Task WinSelectionLateEcho(FixtureContext c) => WinOnly();
    private static Task WinRestoration(FixtureContext c) => WinOnly();
    private static Task WinEntryDrivers(FixtureContext c) => WinOnly();
    private static Task WinTitleBarWrites(FixtureContext c) => WinOnly();
#else
    private static string FirstLine(Exception ex) => $"{ex.GetType().Name} 0x{ex.HResult:X8}: {ex.Message.Split('\n')[0].Trim()}";

    private static int OpenPopups(W.XamlRoot root) => W.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Count;

    // ── W16: a foreign dialog shown in the same turn as Reactor's (blocker 6) ──

    private static async Task WinDialogOccupancy(FixtureContext c)
    {
        var page = new ContentPage { Content = new CLabel { Text = "W16" } };
        c.Pages.Set(page);
        await c.WaitFor(() => page.IsLoaded, "the page to load");
        var root = NativeWindow(c.Window).Content.XamlRoot;

        // Positive control: MAUI's public AlertDialog, alone, opens a popup the probe sees.
        var alone = new MAlertDialog { Title = "alone", CloseButtonText = "Close", XamlRoot = root };
        var aloneOperation = alone.ShowAsync().AsTask();
        await c.WaitFor(() => OpenPopups(root) > 0, "the lone alert dialog's popup");
        var alonePopups = OpenPopups(root);
        WNote("W16.1", $"MAUI's public AlertDialog ({typeof(MAlertDialog).FullName}, public {typeof(MAlertDialog).IsPublic}) alone: popups {alonePopups}");
        alone.Hide();
        await Task.WhenAny(aloneOperation, Task.Delay(3000));
        await c.WaitFor(() => OpenPopups(root) == 0, "the lone dialog to close");

        // The review's ordering: foreign.ShowAsync(); then, in the same turn, Reactor's presentation.
        var foreign = new WC.ContentDialog { Title = "foreign", CloseButtonText = "Close", XamlRoot = root };
        var foreignOperation = foreign.ShowAsync().AsTask();
        var sameTurn = $"popups {OpenPopups(root)}, foreign loaded {foreign.IsLoaded}, foreign operation {foreignOperation.Status}";
        var second = new MAlertDialog { Title = "second", CloseButtonText = "Close", XamlRoot = root };
        string outcome;
        Task<WC.ContentDialogResult>? secondOperation = null;
        try
        {
            secondOperation = second.ShowAsync().AsTask();
            outcome = $"returned ({secondOperation.Status})";
        }
        catch (Exception ex)
        {
            outcome = $"threw synchronously: {FirstLine(ex)}";
        }
        WNote("W16.2", $"same turn, right after foreign.ShowAsync(): {sameTurn}; a second ShowAsync (MAUI's AlertDialog) {outcome}");
        // Frame by frame: when the foreign popup appears, i.e. how long the reservation is invisible to a popup probe.
        var frames = new List<string>();
        var frame = 0;
        EventHandler<object> onFrame = (_, _) => { if (frame++ < 8) frames.Add($"f{frame}:{OpenPopups(root)}{(foreign.IsLoaded ? "L" : "")}"); };
        W.Media.CompositionTarget.Rendering += onFrame;
        await Task.Delay(400);
        W.Media.CompositionTarget.Rendering -= onFrame;
        if (secondOperation is not null)
        {
            await Task.WhenAny(secondOperation, Task.Delay(500));
            outcome = secondOperation.IsFaulted ? $"faulted: {FirstLine(secondOperation.Exception!.InnerException!)}" : $"{secondOperation.Status}";
        }
        WNote("W16.3", $"per frame (popups, L = foreign loaded) [{string.Join(" ", frames)}]; the second's operation then {outcome}; popups now {OpenPopups(root)}");

        // A retry while the foreign one is open (a scheduled check's re-presentation), then after it closes.
        string retry;
        try
        {
            var again = new MAlertDialog { Title = "retry", CloseButtonText = "Close", XamlRoot = root }.ShowAsync().AsTask();
            await Task.WhenAny(again, Task.Delay(300));
            retry = again.IsFaulted ? $"faulted: {FirstLine(again.Exception!.InnerException!)}" : again.Status.ToString();
        }
        catch (Exception ex)
        {
            retry = $"threw synchronously: {FirstLine(ex)}";
        }
        WNote("W16.4", $"a presentation while the foreign dialog is open: {retry}");
        foreign.Hide();
        await Task.WhenAny(foreignOperation, Task.Delay(3000));
        await c.WaitFor(() => OpenPopups(root) == 0, "the foreign dialog to close");
        var after = new MAlertDialog { Title = "after", CloseButtonText = "Close", XamlRoot = root };
        var afterOperation = after.ShowAsync().AsTask();
        await c.WaitFor(() => OpenPopups(root) > 0, "the dialog after the foreign one closed", 3000);
        WNote("W16.5", $"after the foreign dialog closed: presented, popups {OpenPopups(root)}");
        after.Hide();
        await Task.WhenAny(afterOperation, Task.Delay(3000));

        // A dialog being hidden: Hide(), then a presentation in the same turn.
        var closing = new MAlertDialog { Title = "closing", CloseButtonText = "Close", XamlRoot = root };
        var closingOperation = closing.ShowAsync().AsTask();
        await c.WaitFor(() => OpenPopups(root) > 0, "the closing dialog");
        closing.Hide();
        try
        {
            var next = new MAlertDialog { Title = "next", CloseButtonText = "Close", XamlRoot = root }.ShowAsync().AsTask();
            await Task.WhenAny(next, Task.Delay(500));
            WNote("W16.6", $"ShowAsync in the turn of the previous one's Hide(): {(next.IsFaulted ? $"faulted: {FirstLine(next.Exception!.InnerException!)}" : next.Status.ToString())}; popups {OpenPopups(root)}");
        }
        catch (Exception ex)
        {
            WNote("W16.6", $"ShowAsync in the turn of the previous one's Hide(): threw synchronously: {FirstLine(ex)}");
        }
        foreach (var popup in W.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(root)) if (popup.Child is WC.ContentDialog d) d.Hide();
        await Task.WhenAny(closingOperation, Task.Delay(2000));
        Check(alonePopups > 0, "the popup probe sees a dialog (positive control for W16.2-W16.6)");
    }

    // ── W17: the menu bar's retained items (blocker 2) ──────────────────────────

    private sealed record WinRetainedProps(List<string> Clicks, Action<RouteStack<string>> Expose);

    private sealed class WinRetainedMenus : Component<WinRetainedProps>
    {
        public override Element Render()
        {
            var stack = UseRouteStack("a");
            Props.Expose(stack);
            return NavigationStack(stack.Items.Select(r => Page($"W17 {r}", Label($"W17 {r}"))
                .MenuBar(Menu("Edit", MenuItem($"Copy {r}", () => Props.Clicks.Add($"{r} Copy")) with
                {
                    KeyboardAccelerators = [Accelerator(r == "a" ? "K" : "J", KeyboardAcceleratorModifiers.Ctrl)],
                }))
                .WithKey(r)), stack.PopTo);
        }
    }

    private static WC.MenuFlyoutItem? WinMenuItem(Window window, string text) =>
        WinUITree.Walk(NativeWindow(window).Content).OfType<WC.MenuBar>().SelectMany(b => b.Items).SelectMany(i => i.Items)
            .OfType<WC.MenuFlyoutItem>().FirstOrDefault(i => i.Text == text);

    private static async Task<string> WinInvokeRetained(FixtureContext c, WC.MenuFlyoutItem? item, List<string> clicks)
    {
        if (item is null) return "no item";
        clicks.Clear();
        string how;
        try
        {
            new W.Automation.Peers.MenuFlyoutItemAutomationPeer(item).Invoke();
            how = "invoked";
        }
        catch (Exception ex)
        {
            how = $"invoke threw {FirstLine(ex)}";
        }
        await c.Settle(300);
        return $"{how} (in tree {item.XamlRoot is not null}); clicks [{string.Join(",", clicks)}]";
    }

    private static async Task<string> WinCtrl(FixtureContext c, ushort vk, List<string> clicks)
    {
        clicks.Clear();
        var (sent, error) = WinNative.Send(WinNative.Key(0x11, false), WinNative.Key(vk, false), WinNative.Key(vk, true), WinNative.Key(0x11, true));
        // The accelerator's command, waited for up to 2 s (a loaded runner once took longer than a fixed 400 ms after a
        // window's reactivation), then 400 ms more, so a second invocation would still be counted ("fires once").
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clicks.Count == 0 && clock.ElapsedMilliseconds < 2000) await Task.Delay(16);
        var firstAt = clock.ElapsedMilliseconds;
        await c.Settle(400);
        return $"SendInput Ctrl+{(char)vk}: inserted {sent} of 4 (error {error}); after {(clicks.Count == 0 ? "2000+" : firstAt.ToString())} ms; clicks [{string.Join(",", clicks)}]";
    }

    private static async Task WinMenuBarRetained(FixtureContext c)
    {
        var app = Application.Current ?? throw new CheckFailedException("no application");
        var clicks = new List<string>();
        var signals = new List<string>();
        RouteStack<string>? stack = null;
        c.Show(Component<WinRetainedMenus, WinRetainedProps>(new(clicks, s => stack = s)));
        await c.WaitFor(() => c.TryFind<ILabel>(l => l.Text == "W17 a") is VisualElement { IsLoaded: true }, "page a to load");
        await c.Settle(400);
        var first = Hwnd(c.Window);
        c.Window.Activated += (_, _) => signals.Add("first Activated");
        c.Window.Deactivated += (_, _) => signals.Add("first Deactivated");
        NativeWindow(c.Window).Activated += (_, e) => signals.Add($"first native {e.WindowActivationState}");
        WNote("W17.0", $"foreground {(WinNative.GetForegroundWindow() == first ? "this window" : "another")} (SetForegroundWindow {WinNative.SetForegroundWindow(first)})");
        var itemA = WinMenuItem(c.Window, "Copy a");
        var control = await WinInvokeRetained(c, itemA, clicks);
        WNote("W17.1", $"page a current, its item: {control}");
        WNote("W17.2", $"page a current, {await WinCtrl(c, 0x4B, clicks)}");

        stack!.Push("b");
        await c.WaitFor(() => c.TryFind<ILabel>(l => l.Text == "W17 b") is VisualElement { IsLoaded: true }, "page b to load");
        await c.Settle(600);
        WNote("W17.3", $"b pushed over a: menu bar {WinMenuBarState(c.Window)}; a's retained item: {await WinInvokeRetained(c, itemA, clicks)}");
        WNote("W17.4", $"b pushed over a: {await WinCtrl(c, 0x4B, clicks)} (a's accelerator); {await WinCtrl(c, 0x4A, clicks)} (b's)");
        stack.PopToRoot();
        await c.WaitFor(() => c.TryFind<ILabel>(l => l.Text == "W17 b") is null, "page b to go");
        await c.Settle(600);
        var itemA2 = WinMenuItem(c.Window, "Copy a");
        WNote("W17.5", $"back on a: the item is the same instance {ReferenceEquals(itemA, itemA2)}; {await WinInvokeRetained(c, itemA2, clicks)}");

        // Another window takes activation: the first's (current page's) item and accelerator.
        signals.Clear();
        var second = new ReactorWindow(NavigationStack([Page("W17 second", Label("W17 second"))
            .MenuBar(Menu("File", MenuItem("Probe", () => clicks.Add("second Probe"))))])) { Title = "W17 second" };
        second.Activated += (_, _) => signals.Add("second Activated");
        second.Deactivated += (_, _) => signals.Add("second Deactivated");
        app.OpenWindow(second);
        try
        {
            await c.WaitFor(() => second.Handler?.PlatformView is W.Window, "the second window", 10000);
            await c.Settle(1000);
            var secondHwnd = Hwnd(second);
            WNote("W17.6", $"second window open: foreground {(WinNative.GetForegroundWindow() == secondHwnd ? "second" : WinNative.GetForegroundWindow() == first ? "first" : "another")}; signals [{string.Join(", ", signals)}]");
            WNote("W17.7", $"first window inactive, its current page's item: {await WinInvokeRetained(c, itemA2, clicks)}");
            WNote("W17.8", $"first window inactive: {await WinCtrl(c, 0x4B, clicks)}");
            var probe = WinMenuItem(second, "Probe");
            WNote("W17.9", $"the second window's own item (positive control): {await WinInvokeRetained(c, probe, clicks)}");
            signals.Clear();
            WinNative.SetForegroundWindow(first);
            await c.Settle(600);
            WNote("W17.10", $"first reactivated: foreground {(WinNative.GetForegroundWindow() == first ? "first" : "another")}; signals [{string.Join(", ", signals)}]; {await WinCtrl(c, 0x4B, clicks)}");
            signals.Clear();
            app.CloseWindow(second);
            await c.WaitFor(() => !app.Windows.Contains(second), "the second window to close", 10000);
            await c.Settle(600);
            WNote("W17.11", $"second window closed: signals [{string.Join(", ", signals)}]; its retained item: {await WinInvokeRetained(c, probe, clicks)}");
        }
        finally
        {
            if (app.Windows.Contains(second)) app.CloseWindow(second);
        }
        Check(control.Contains("a Copy"), $"the current page's item dispatches when invoked (positive control): {control}");
    }

    // ── W18: the title bar's passthrough regions (blocker 3) ────────────────────

    private static async Task WinTitleBarRegions(FixtureContext c)
    {
        var window = c.Window;
        var source = WInput.InputNonClientPointerSource.GetForWindowId(NativeWindow(window).AppWindow.Id);
        global::Windows.Graphics.RectInt32[] Rects()
        {
            try { return source.GetRegionRects(WInput.NonClientRegionKind.Passthrough); }
            catch (NullReferenceException) { return []; }
        }
        string Show(global::Windows.Graphics.RectInt32[] rects) => $"{rects.Length}" + (rects.Length > 0 ? " [" + string.Join(" ", rects.Select(r => $"{r.X},{r.Y},{r.Width}x{r.Height}")) + "]" : "");
        c.Show(Label("W18"));
        await c.Drain();
        WNote("W18.0", $"no title bar: passthrough {Show(Rects())}");
        var foreign = new global::Windows.Graphics.RectInt32(4, 2, 20, 20);
        source.SetRegionRects(WInput.NonClientRegionKind.Passthrough, [foreign]);
        var withForeign = Rects();
        WNote("W18.1", $"a foreign region set through the public API: {Show(withForeign)}");
        var bar = new Microsoft.Maui.Controls.TitleBar { Title = "W18", TrailingContent = new CButton { Text = "T" } };
        try
        {
            window.TitleBar = bar;
            await c.WaitFor(() => bar.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the title bar to load");
            await c.Settle(500);
            var installed = Rects();
            var owned = installed.Except(withForeign).ToArray();
            WNote("W18.2", $"bar installed: {Show(installed)}; the foreign region kept {installed.Contains(foreign)}; added by the bar {Show(owned)}");
            bar.TrailingContent = null;
            await c.Settle(500);
            WNote("W18.3", $"content-slot removal (TrailingContent = null): {Show(Rects())}");
            bar.TrailingContent = new CButton { Text = "T2" };
            await c.Settle(500);
            var readded = Rects();
            WNote("W18.4", $"slot filled again: {Show(readded)}");
            owned = readded.Except(withForeign).ToArray();
            window.TitleBar = null;
            await c.Settle(500);
            WNote("W18.5", $"whole-bar removal (Window.TitleBar = null): {Show(Rects())}; the old bar's handler {(bar.Handler is null ? "disconnected" : "still connected")}");
            bar.Handler?.DisconnectHandler();
            await c.Settle(300);
            var afterDisconnect = Rects();
            WNote("W18.6", $"after DisconnectHandler(): {Show(afterDisconnect)}; handler {(bar.Handler is null ? "null" : "set")}");
            // The restoration rev 1 designs: remove exactly the rects the bar added, keep everything else.
            source.SetRegionRects(WInput.NonClientRegionKind.Passthrough, afterDisconnect.Except(owned).ToArray());
            WNote("W18.7", $"restored by the public API (current minus the bar's): {Show(Rects())}; the foreign region kept {Rects().Contains(foreign)}");
            // A newer bar: does a stale removal of the first's rects (by value) hit the newer one's?
            var newer = new Microsoft.Maui.Controls.TitleBar { Title = "W18 newer", TrailingContent = new CButton { Text = "T" } };
            window.TitleBar = newer;
            await c.WaitFor(() => newer.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the newer title bar to load");
            await c.Settle(500);
            var newerRects = Rects();
            WNote("W18.8", $"a newer bar installed: {Show(newerRects)}; its rects equal the first bar's by value {newerRects.Except(withForeign).OrderBy(r => r.X).SequenceEqual(owned.OrderBy(r => r.X))}");
        }
        finally
        {
            window.TitleBar = null;
            await c.Settle(200);
            source.ClearRegionRects(WInput.NonClientRegionKind.Passthrough);
        }
        Check(withForeign.Contains(foreign), "the readback sees a region set through the public API (positive control)");
    }

    // ── W19: the content-only radio button's width (blocker 5) ──────────────────

    private static async Task WinRadioWidth(FixtureContext c)
    {
        var content = new BoxView { WidthRequest = 72, HeightRequest = 30, Color = MColors.Orange };
        var radio = new CRadioButton { Content = content, ControlTemplate = new ControlTemplate(() => new ContentPresenter()) };
        var plain = new CRadioButton { Content = "plain" };
        c.ShowNative(new VerticalStackLayout { Children = { new HorizontalStackLayout { Children = { radio } }, new HorizontalStackLayout { Children = { plain } } } });
        await c.WaitFor(() => radio.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true } && radio.Width > 0, "the radio buttons to load");
        await c.Settle(300);
        var native = Native(radio);
        string Read(CRadioButton r, W.FrameworkElement n) =>
            $"{n.GetType().FullName}: MinWidth {n.MinWidth} (local {(n.ReadLocalValue(W.FrameworkElement.MinWidthProperty) == W.DependencyProperty.UnsetValue ? "unset" : "set")}), native {n.ActualWidth:0.#}x{n.ActualHeight:0.#}, MAUI {r.Width:0.#}x{r.Height:0.#}, padding {(n as WC.Control)?.Padding}";
        var glyphs = WinUITree.Walk(native).OfType<W.Shapes.Ellipse>().Select(e => $"{e.Visibility}/{e.ActualWidth:0}");
        WNote("W19.1", $"content-only (ContentPresenter template): {Read(radio, native)}; content {content.Width:0.#}; native content {((WC.ContentControl)native).Content?.GetType().Name}; ellipses [{string.Join(",", glyphs)}]");
        WNote("W19.2", $"default (string content): {Read(plain, Native(plain))}");
        var before = radio.Width;
        radio.MinimumWidthRequest = 0;
        await c.Settle(300);
        WNote("W19.3", $"MAUI MinimumWidthRequest = 0: {Read(radio, native)}");
        native.MinWidth = 0;
        ((IView)radio).InvalidateMeasure();
        await c.Settle(300);
        WNote("W19.4", $"native MinWidth = 0 (local): {Read(radio, native)}; content {content.Width:0.#}");
        content.WidthRequest = 90;
        await c.Settle(300);
        WNote("W19.5", $"content widened to 90: {Read(radio, native)}");
        Check(before > 0 && content.Width > 0, "the probe reads both widths (positive control)");
    }

    // ── W20: finishes from overlapping scrolls (B88/B99) ────────────────────────

    private static async Task WinScrollFinishes(FixtureContext c)
    {
        var sequential = -1;
        foreach (var (name, create) in Renderers)
        {
            c.Show(ScrollView(VStack(0, TallContent(90))).AutomationId("w20").Height(300), create());
            var scroll = (ReactorScrollView)await Loaded<IScrollView>(c, "w20");
            await c.WaitFor(() => scroll.ContentSize.Height > 1500, "the content to be laid out");
            await c.Settle(200);
            var viewer = Native(scroll) as WC.ScrollViewer ?? WinUITree.Walk(Native(scroll)).OfType<WC.ScrollViewer>().First();
            var finals = 0;
            viewer.ViewChanged += (_, e) => { if (!e.IsIntermediate) finals++; };
            async Task<string> Case(Func<Task<Task[]>> run)
            {
                await scroll.ScrollToAsync(0, 0, false);
                await c.Settle(300);
                var (finishes, views) = (scroll.FinishCount, finals);
                var tasks = await run();
                await c.Settle(2000);
                return $"finishes {scroll.FinishCount - finishes}, final ViewChanged {finals - views}, tasks [{string.Join(",", tasks.Select(t => t.Status))}], y {scroll.ScrollY:0}";
            }
            var seq = await Case(async () =>
            {
                var a = scroll.ScrollToAsync(0, 600, true);
                await Task.WhenAny(a, Task.Delay(3000));
                var b = scroll.ScrollToAsync(0, 1200, true);
                await Task.WhenAny(b, Task.Delay(3000));
                return [a, b];
            });
            if (name == "controls") sequential = int.Parse(seq.Split(' ')[1].TrimEnd(','));
            WNote("W20.1", $"[{name}] two sequential animated scrolls (positive control): {seq}");
            WNote("W20.2", $"[{name}] overlapping, 50 ms apart: {await Case(async () => { var a = scroll.ScrollToAsync(0, 600, true); await Task.Delay(50); return [a, scroll.ScrollToAsync(0, 1500, true)]; })}");
            WNote("W20.3", $"[{name}] overlapping, same turn: {await Case(() => Task.FromResult<Task[]>([scroll.ScrollToAsync(0, 600, true), scroll.ScrollToAsync(0, 1500, true)]))}");
            WNote("W20.4", $"[{name}] animated then unanimated, 50 ms apart: {await Case(async () => { var a = scroll.ScrollToAsync(0, 600, true); await Task.Delay(50); return [a, scroll.ScrollToAsync(0, 1500, false)]; })}");
            WNote("W20.5", $"[{name}] overlapping, 150 ms apart: {await Case(async () => { var a = scroll.ScrollToAsync(0, 600, true); await Task.Delay(150); return [a, scroll.ScrollToAsync(0, 1500, true)]; })}");
            WNote("W20.6", $"[{name}] unanimated twice, same turn: {await Case(() => Task.FromResult<Task[]>([scroll.ScrollToAsync(0, 600, false), scroll.ScrollToAsync(0, 1500, false)]))}");
            c.Unmount();
        }
        Equal(2, sequential, "two sequential scrolls finish twice (positive control for the counter)");
    }

    // ── W21: requests made while a navigation is in flight (W14/WN1) ────────────

    private static async Task WinNavigationInterposition(FixtureContext c)
    {
        var plain = "";
        async Task Case(string row, string name, Func<NavigationPage, Task?> interpose, bool inAppearing)
        {
            var root = new ContentPage { Title = "root", Content = new CLabel { Text = $"W21 root {row}" } };
            var navigation = new NavigationPage(root);
            c.Pages.Set(navigation);
            await c.WaitFor(() => root.IsLoaded, "the root to load");
            await c.Settle(300);
            var events = new List<string>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var detail = new ContentPage { Title = "detail", Content = new CLabel { Text = "detail" } };
            Task? interposed = null;
            void Run()
            {
                try { interposed = interpose(navigation); events.Add($"{clock.ElapsedMilliseconds}ms request made ({interposed?.Status.ToString() ?? "no task"})"); }
                catch (Exception ex) { events.Add($"{clock.ElapsedMilliseconds}ms request threw {FirstLine(ex)}"); }
            }
            var fired = false;
            detail.Appearing += (_, _) =>
            {
                events.Add($"{clock.ElapsedMilliseconds}ms detail Appearing");
                if (inAppearing && !fired) { fired = true; Run(); }
            };
            detail.NavigatedTo += (_, _) => events.Add($"{clock.ElapsedMilliseconds}ms detail NavigatedTo");
            detail.Disappearing += (_, _) => events.Add($"{clock.ElapsedMilliseconds}ms detail Disappearing");
            Task push;
            try { push = navigation.PushAsync(detail, true); }
            catch (Exception ex) { push = Task.FromException(ex); }
            if (!inAppearing) Run();
            var completed = await Task.WhenAny(push, Task.Delay(5000)) == push;
            events.Add($"{clock.ElapsedMilliseconds}ms push {(completed ? push.IsFaulted ? $"faulted {FirstLine(push.Exception!.InnerException!)}" : push.Status.ToString() : "pending after 5 s")}");
            await c.Settle(1200);
            if (interposed is not null) events.Add($"request {(interposed.IsFaulted ? $"faulted {FirstLine(interposed.Exception!.InnerException!)}" : interposed.Status.ToString())}");
            var result = $"stack [{string.Join(",", navigation.Navigation.NavigationStack.Select(p => p.Title))}], current {navigation.CurrentPage?.Title}, window page {(ReferenceEquals(c.Window.Page, navigation) ? "the navigation page" : c.Window.Page?.Title ?? c.Window.Page?.GetType().Name)}";
            if (row == "W21.0") plain = result;
            WNote(row, $"{name}: [{string.Join(", ", events)}]; {result}");
            await NativeDialogs.CloseAll(c.Window);
        }
        await Case("W21.0", "no request (positive control)", _ => null, inAppearing: false);
        await Case("W21.1", "PopAsync(false) inside detail.Appearing", n => n.PopAsync(false), inAppearing: true);
        await Case("W21.2", "PopAsync(true) inside detail.Appearing", n => n.PopAsync(true), inAppearing: true);
        await Case("W21.3", "PushAsync(another) inside detail.Appearing", n => n.PushAsync(new ContentPage { Title = "another" }, true), inAppearing: true);
        await Case("W21.4", "PopToRootAsync inside detail.Appearing", n => n.PopToRootAsync(false), inAppearing: true);
        await Case("W21.5", "window page replaced inside detail.Appearing", _ => { c.Pages.Set(new ContentPage { Title = "swapped", Content = new CLabel { Text = "swapped" } }); return null; }, inAppearing: true);
        await Case("W21.6", "DisplayAlertAsync inside detail.Appearing", n => n.CurrentPage.DisplayAlertAsync("W21", "during navigation", "OK"), inAppearing: true);
        await Case("W21.7", "PopAsync(false) in the PushAsync's turn", n => n.PopAsync(false), inAppearing: false);
        await Case("W21.8", "PushAsync(another) in the PushAsync's turn", n => n.PushAsync(new ContentPage { Title = "another" }, true), inAppearing: false);
        Check(plain.Contains("stack [root,detail]"), $"a plain push lands (positive control): {plain}");
    }

    // ── W22: the controlled entry, traced on both registries (B2/WE3) ───────────

    private sealed record WinEntryTraceProps(List<string> Log, System.Diagnostics.Stopwatch Clock, Action<Action<string>> Expose);

    private sealed class WinEntryTraceApp : Component<WinEntryTraceProps>
    {
        public override Element Render()
        {
            var (text, setText) = UseState("");
            Props.Expose(v => setText(v));
            Props.Log.Add($"{Props.Clock.ElapsedMilliseconds}ms render '{text}'");
            return VStack(
                Entry(text, value =>
                {
                    Props.Log.Add($"{Props.Clock.ElapsedMilliseconds}ms onChanged '{value}'");
                    setText(new string([.. value.ToUpperInvariant().Take(5)]));
                }).AutomationId("w22-entry"),
                Label($"State: {text}").AutomationId("w22-state"));
        }
    }

    private static async Task WinEntryTrace(FixtureContext c)
    {
        var anyChanged = false;
        foreach (var (name, create) in Renderers)
        {
            var log = new List<string>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Action<string>? set = null;
            c.Show(Component<WinEntryTraceApp, WinEntryTraceProps>(new(log, clock, s => set = s)), create());
            var entry = await Loaded<IEntry>(c, "w22-entry");
            var box = (WC.TextBox)Native(entry);
            box.TextChanged += (_, _) => log.Add($"{clock.ElapsedMilliseconds}ms TextBox.TextChanged '{box.Text}' (IEntry '{entry.Text}')");
            if (entry is Microsoft.Maui.Controls.Entry maui) maui.TextChanged += (_, e) => log.Add($"{clock.ElapsedMilliseconds}ms Entry.TextChanged '{e.OldTextValue}'->'{e.NewTextValue}'");
            async Task Step(string row, string what, Action act)
            {
                log.Clear();
                clock.Restart();
                act();
                var during = log.Count;
                await c.Settle(800);
                WNote(row, $"[{name}] {what} (IEntry {entry.GetType().Name}): [{string.Join("; ", log.Take(during))} | after: {string.Join("; ", log.Skip(during))}]; TextBox '{box.Text}', IEntry '{entry.Text}', state '{Platform.Text(c.ById<ILabel>("w22-state"))}'");
                anyChanged |= log.Any(l => l.Contains("onChanged", StringComparison.Ordinal));
            }
            await Step("W22.1", "TextBox.Text = 'hello world' (Platform.Type's path)", () => box.Text = "hello world");
            await Step("W22.2", "a declared value from state ('abc')", () => set!("abc"));
            box.Focus(W.FocusState.Programmatic);
            WinNative.SetForegroundWindow(Hwnd(c.Window));
            await c.Drain();
            await Step("W22.3", "real keys x, y (SendInput) at the end", () =>
            {
                box.SelectionStart = box.Text.Length;
                WinNative.Send(WinNative.Key(0x58, false), WinNative.Key(0x58, true), WinNative.Key(0x59, false), WinNative.Key(0x59, true));
            });
            await Step("W22.4", "a declared value, then input before its render ('QQ' then TextBox 'typed')", () => { set!("QQ"); box.Text = "typed"; });
            await Step("W22.5", "the same value declared again ('ABC' twice)", () => { set!("ABC"); set!("ABC"); });
            log.Clear();
            clock.Restart();
            box.Text = "retired";
            c.Unmount();
            await c.Settle(800);
            WNote("W22.6", $"[{name}] input, then unmounted in the same turn: [{string.Join("; ", log)}]");
        }
        Check(anyChanged, "the trace sees an onChanged on some path (positive control for the timeline)");
    }

    // ── W23: Reactor's declared selection against the late echo (B109) ──────────

    private sealed record WinSelectionProps(List<string> Reports, Action<Action<string?>, Action<string[]>> Expose);

    private sealed class WinSelectionApp : Component<WinSelectionProps>
    {
        public override Element Render()
        {
            var (key, setKey) = UseState<string?>(null);
            var (items, setItems) = UseState(Letters);
            Props.Expose(k => setKey(k), i => setItems(i));
            return (CollectionView(items, k => k, (k, s) => Label(s.IsSelected ? $"{k} selected" : k).AutomationId($"w23-{k}").Height(44)) with
            {
                SelectionMode = SelectionMode.Single,
                SelectedKey = key,
                OnSelectionChanged = keys =>
                {
                    Props.Reports.Add(keys.Count == 0 ? "-" : string.Join("+", keys));
                    setKey(keys.Count > 0 ? keys[0] : null);
                },
            }).AutomationId("w23").Height(300);
        }
    }

    private static async Task WinSelectionLateEcho(FixtureContext c)
    {
        var reports = new List<string>();
        Action<string?>? set = null;
        Action<string[]>? setItems = null;
        c.Show(Component<WinSelectionApp, WinSelectionProps>(new(reports, (s, i) => { set = s; setItems = i; })));
        await Loaded<IView>(c, "w23-c");
        await c.Settle(300);
        var list = c.Find<Microsoft.Maui.Controls.CollectionView>();
        var root = (W.DependencyObject)list.Handler!.PlatformView!;
        var native = root as WC.ItemsView ?? WinUITree.Walk(root).OfType<WC.ItemsView>().FirstOrDefault();
        var nativeEvents = 0;
        if (native is not null) native.SelectionChanged += (_, _) => nativeEvents++;
        var mauiEvents = new List<string>();
        list.SelectionChanged += (_, e) => mauiEvents.Add(string.Join("+", e.CurrentSelection.OfType<ItemBox>().Select(b => b.Key)));
        string Read() => $"reports [{string.Join(";", reports)}], virtual {(list.SelectedItem as ItemBox)?.Key ?? "-"}, native [{ItemsPlatform.NativeSelection(list)}], native events {nativeEvents}, MAUI SelectionChanged [{string.Join(";", mauiEvents)}]";
        async Task Step(string row, string what, Func<Task> act)
        {
            reports.Clear();
            mauiEvents.Clear();
            nativeEvents = 0;
            await act();
            var sameTurn = $"same turn: MAUI [{string.Join(";", mauiEvents)}], native events {nativeEvents}";
            await c.Settle(800);
            WNote(row, $"{what}: {sameTurn}; settled: {Read()}");
        }
        WNote("W23.0", $"native {root.GetType().FullName}, ItemsView {(native is null ? "not found" : native.GetType().FullName)}");
        await Step("W23.1", "declared b", () => { set!("b"); return Task.CompletedTask; });
        await Step("W23.2", "declared c, then d a frame later", async () => { set!("c"); await c.Drain(1); set!("d"); });
        await Step("W23.3", "declared e and f in one turn", () => { set!("e"); set!("f"); return Task.CompletedTask; });
        await Step("W23.4", "declared none", () => { set!(null); return Task.CompletedTask; });
        await Step("W23.5", "declared b, settled; then b removed from the items and the selection cleared in one render (B109's case)", async () =>
        {
            set!("b");
            await c.Settle(500);
            reports.Clear();
            mauiEvents.Clear();
            nativeEvents = 0;
            setItems!(["a", "c", "d", "e", "f"]);
            set!(null);
        });
        await Step("W23.6", "items restored, declared c, then c removed while still declared", async () =>
        {
            setItems!(Letters);
            set!("c");
            await c.Settle(500);
            reports.Clear();
            mauiEvents.Clear();
            nativeEvents = 0;
            setItems!(["a", "b", "d", "e", "f"]);
        });
        setItems!(Letters);
        set!(null);
        await c.Settle(500);
        var user = "";
        await Step("W23.7", "a native selection outside Reactor's write (ItemsView.Select(4), positive control)", () =>
        {
            native?.Select(4);
            return Task.CompletedTask;
        });
        user = string.Join(";", reports);
        await Step("W23.8", "declared a, then a native selection of b in the same turn (input before the echo)", () =>
        {
            set!("a");
            native?.Select(1);
            return Task.CompletedTask;
        });
        Check(user.Contains('e'), $"a native selection outside Reactor's write is reported (positive control): [{user}]");
    }

    // ── W26: when MAUI's title bar writes the regions (WT2, revision 2) ────────

    private static async Task WinTitleBarWrites(FixtureContext c)
    {
        var window = c.Window;
        var app = NativeWindow(window).AppWindow;
        var source = WInput.InputNonClientPointerSource.GetForWindowId(app.Id);
        global::Windows.Graphics.RectInt32[] Rects()
        {
            try { return source.GetRegionRects(WInput.NonClientRegionKind.Passthrough); }
            catch (NullReferenceException) { return []; }
        }
        string Show(global::Windows.Graphics.RectInt32[] rects) => "[" + string.Join(" ", rects.Select(r => $"{r.X},{r.Y},{r.Width}x{r.Height}")) + "]";
        var inWrite = false;
        var events = new List<string>();
        source.RegionsChanged += (_, e) => events.Add($"{(inWrite ? "during our write" : "outside")}: {string.Join(",", e.ChangedRegions)}");
        async Task<string> After(string what, Action act)
        {
            events.Clear();
            act();
            await c.Settle(500);
            return $"{what}: {Show(Rects())}; RegionsChanged [{string.Join("; ", events)}]";
        }
        void Write(global::Windows.Graphics.RectInt32[] rects)
        {
            inWrite = true;
            try { source.SetRegionRects(WInput.NonClientRegionKind.Passthrough, rects); }
            finally { inWrite = false; }
        }
        var label = new CLabel { Text = "W26 content" };
        c.ShowNative(new VerticalStackLayout { Children = { label } });
        await c.Drain();
        var foreign = new global::Windows.Graphics.RectInt32(4, 2, 20, 20);
        WNote("W26.1", await After("our write of a foreign-like region (the probe's positive control)", () => Write([foreign])));
        var first = Rects();
        var bar = new Microsoft.Maui.Controls.TitleBar { Title = "W26", TrailingContent = new CButton { Text = "T" } };
        try
        {
            WNote("W26.2", await After("MAUI's bar installed", () => window.TitleBar = bar));
            var maui = Rects();
            var reasserted = maui.Where(r => r.Width > 0 && r.Height > 0).Append(foreign).ToArray();
            WNote("W26.3", await After("our write after MAUI's (its rects plus the prior region)", () => Write(reasserted)));
            WNote("W26.4", await After("an unrelated layout (the page's label grows)", () => { label.Text = "W26 content, longer"; label.HeightRequest = 80; }));
            WNote("W26.5", await After("the bar's title changed", () => bar.Title = "W26 changed"));
            var size = app.Size;
            WNote("W26.6", await After("the window resized wider", () => app.Resize(new global::Windows.Graphics.SizeInt32(size.Width + 120, size.Height))));
            app.Resize(size);
            await c.Settle(500);
            var extra = new global::Windows.Graphics.RectInt32(100, 2, 10, 10);
            WNote("W26.7", await After("a foreign write (current plus one region), by code outside the probe's scope", () => source.SetRegionRects(WInput.NonClientRegionKind.Passthrough, [.. Rects(), extra])));
            WNote("W26.8", await After("then an unrelated layout", () => label.HeightRequest = 120));
            WNote("W26.9", await After("then the trailing slot removed", () => bar.TrailingContent = null));
            WNote("W26.10", await After("then a slot filled again", () => bar.TrailingContent = new CButton { Text = "T2" }));
            WNote("W26.11", await After("then the whole bar removed", () => window.TitleBar = null));
        }
        finally
        {
            window.TitleBar = null;
            await c.Settle(200);
            source.ClearRegionRects(WInput.NonClientRegionKind.Passthrough);
        }
        Check(first.Contains(foreign), "the probe reads back its own write (positive control)");
    }

    // ── W25: B2's driver: which typing path reaches the controlled entry ─────────

    private static async Task WinEntryDrivers(FixtureContext c)
    {
        var reached = false;
        foreach (var (name, create) in Renderers)
        {
            foreach (var driver in new[] { "TextBox.Text at load", "TextBox.Text after focus", "TextBox.Text after a settle", "SendInput keys" })
            {
                c.Show(Component<UppercaseEntry>(), create());
                var entry = await Loaded<IEntry>(c, "entry");
                var box = (WC.TextBox)Native(entry);
                var changes = 0;
                box.TextChanged += (_, _) => changes++;
                if (driver.Contains("focus") || driver.StartsWith("SendInput", StringComparison.Ordinal))
                {
                    WinNative.SetForegroundWindow(Hwnd(c.Window));
                    box.Focus(W.FocusState.Programmatic);
                    await c.Drain();
                }
                if (driver.Contains("settle")) await c.Settle(500);
                if (driver.StartsWith("SendInput", StringComparison.Ordinal))
                    WinNative.Send([.. "HELLOW".SelectMany(ch => new[] { WinNative.Key(ch, false), WinNative.Key(ch, true) })]);
                else
                    box.Text = "hello world";
                await c.Settle(1500);
                var state = Platform.Text(c.ById<ILabel>("state"));
                reached |= state == "State: HELLO";
                WNote("W25.1", $"[{name}] {driver}: native TextChanged {changes}, TextBox '{box.Text}', IEntry '{entry.Text}', {state}");
                c.Unmount();
            }
        }
        Check(reached, "some driver reaches the controlled entry (positive control)");
    }

    // ── W24: restoring a native value Reactor wrote (WCX2, WK2, G-9) ─────────────

    private static string LocalOf(W.DependencyObject o, W.DependencyProperty p) =>
        o.ReadLocalValue(p) is var v && v == W.DependencyProperty.UnsetValue ? "unset" : $"set ({v?.GetType().Name ?? "null"})";

    private static async Task WinRestoration(FixtureContext c)
    {
        var text = new CLabel { Text = "W24 text" };
        var entry = new Microsoft.Maui.Controls.Entry { WidthRequest = 200 };
        var bar = new CProgressBar { Progress = 0.5, WidthRequest = 200 };
        var fresh = new CProgressBar { Progress = 0.5, WidthRequest = 200 };
        var stack = new VerticalStackLayout { Children = { text, entry, bar, fresh } };
        c.ShowNative(stack);
        await c.WaitFor(() => fresh.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the views to load");
        await c.Settle(200);

        // WCX2: a text block's context flyout.
        var block = Native(text);
        var defaultFlyout = block.ContextFlyout;
        WNote("W24.1", $"TextBlock.ContextFlyout default {defaultFlyout?.GetType().Name ?? "null"} (local {LocalOf(block, W.UIElement.ContextFlyoutProperty)})");
        var custom = new WC.MenuFlyout();
        block.ContextFlyout = custom;
        var prior = block.ReadLocalValue(W.UIElement.ContextFlyoutProperty);
        var reactors = new WC.MenuFlyout();
        block.ContextFlyout = reactors;
        block.ClearValue(W.UIElement.ContextFlyoutProperty);
        WNote("W24.2", $"a custom prior value, Reactor's written over it, then ClearValue: {(ReferenceEquals(block.ContextFlyout, custom) ? "the custom one" : block.ContextFlyout?.GetType().Name ?? "null")} (the custom one lost: {!ReferenceEquals(block.ContextFlyout, custom)})");
        block.ContextFlyout = reactors;
        block.SetValue(W.UIElement.ContextFlyoutProperty, prior);
        WNote("W24.3", $"restored from the recorded local value: the custom one {ReferenceEquals(block.ContextFlyout, custom)}");
        block.ClearValue(W.UIElement.ContextFlyoutProperty);
        WNote("W24.4", $"cleared with no prior local value: {block.ContextFlyout?.GetType().Name ?? "null"}, the default instance {ReferenceEquals(block.ContextFlyout, defaultFlyout)} (local {LocalOf(block, W.UIElement.ContextFlyoutProperty)})");
        // MAUI's handler and a replacement: does a new handler rewrite or keep a Reactor-written native value?
        block.ContextFlyout = reactors;
        text.Handler?.DisconnectHandler();
        var replacement = Microsoft.Maui.Platform.ElementExtensions.ToPlatform(text, c.Window.Handler!.MauiContext!) as W.FrameworkElement;
        WNote("W24.5", $"handler replaced: a new native {(!ReferenceEquals(replacement, block))}; the old native keeps Reactor's flyout {ReferenceEquals(block.ContextFlyout, reactors)}; the new one's {replacement?.ContextFlyout?.GetType().Name ?? "null"}");

        // WK2: the text box's TabIndex, IsTabStop and IsEnabled.
        var box = (WC.TextBox)Native(entry);
        WNote("W24.6", $"TextBox defaults: TabIndex {box.TabIndex} (local {LocalOf(box, WC.Control.TabIndexProperty)}), IsTabStop {box.IsTabStop} (local {LocalOf(box, WC.Control.IsTabStopProperty)}), IsEnabled {box.IsEnabled} (local {LocalOf(box, WC.Control.IsEnabledProperty)})");
        box.TabIndex = 5;
        box.TabIndex = 9;
        box.ClearValue(WC.Control.TabIndexProperty);
        WNote("W24.7", $"custom prior TabIndex 5, Reactor's 9, ClearValue: {box.TabIndex} (the custom 5 lost {box.TabIndex != 5})");
        entry.IsEnabled = false;
        await c.Drain();
        WNote("W24.8", $"MAUI IsEnabled = false: native IsEnabled {box.IsEnabled} (local {LocalOf(box, WC.Control.IsEnabledProperty)})");
        entry.IsEnabled = true;
        await c.Drain();

        // G-9: the progress bar's foreground across a theme change.
        var nb = (WC.ProgressBar)Native(bar);
        var nf = (WC.ProgressBar)Native(fresh);
        var effective = nb.Foreground;
        bar.ProgressColor = MColors.Red;
        await c.Drain();
        var red = WinBrush(nb.Foreground);
        nb.ClearValue(WC.Control.ForegroundProperty);
        var content = (W.FrameworkElement)NativeWindow(c.Window).Content;
        var theme = content.RequestedTheme;
        WNote("W24.9", $"progress: default {WinBrush(effective)} (local {LocalOf(nf, WC.Control.ForegroundProperty)}), red {red}, ClearValue {WinBrush(nb.Foreground)}, fresh {WinBrush(nf.Foreground)}; theme {theme}");
        var other = Application.Current?.RequestedTheme == AppTheme.Dark ? W.ElementTheme.Light : W.ElementTheme.Dark;
        content.RequestedTheme = other;
        await c.Settle(300);
        var clearedAfter = WinBrush(nb.Foreground);
        var freshAfter = WinBrush(nf.Foreground);
        WNote("W24.10", $"theme {other}: cleared bar {clearedAfter}, fresh bar {freshAfter} (the theme brush changed {freshAfter != WinBrush(effective)}; the cleared bar follows {clearedAfter == freshAfter})");
        content.RequestedTheme = theme;
        await c.Settle(300);
        nb.Foreground = effective;
        content.RequestedTheme = other;
        await c.Settle(300);
        WNote("W24.11", $"restored by writing back the effective brush, theme {other}: {WinBrush(nb.Foreground)} vs fresh {WinBrush(nf.Foreground)} (stuck on the old theme {WinBrush(nb.Foreground) != WinBrush(nf.Foreground)})");
        content.RequestedTheme = theme;
        await c.Settle(200);
        Check(red != WinBrush(effective), "the readback sees the red (positive control)");
    }
#endif
}
