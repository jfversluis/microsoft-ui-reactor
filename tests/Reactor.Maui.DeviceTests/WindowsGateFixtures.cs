using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MColors = Microsoft.Maui.Graphics.Colors;
#if WINDOWS
using W = Microsoft.UI.Xaml;
using WC = Microsoft.UI.Xaml.Controls;
#endif

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// Spec 908's Windows gate fixtures (phase 4g-1) for rules whose oracle only exists on WinUI: the menu bar's retained
/// items (WMB6, WMB7) and the progress bar's cleared color (WPB1). Each asserts its positive control first.
/// </summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> WindowsGateFixtures() =>
    [
        .. Renderers.SelectMany(r => new Fixture[]
        {
            new($"MenuBar_RetainedTokens_Windows [{r.Name}]", c => MenuBarRetainedTokens(c, r.Create())),
            new($"ProgressColor_Clears_Windows [{r.Name}]", c => ProgressColorClears(c, r.Create())),
            new($"Items_ContainerNames_Windows [{r.Name}]", c => ItemsContainerNames(c, r.Create())),
        }),
    ];

#if !WINDOWS
    private static Task MenuBarRetainedTokens(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task ProgressColorClears(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
    private static Task ItemsContainerNames(FixtureContext c, ElementHandlerRegistry registry) => WinOnly();
#else
    /// <summary>
    /// WIB1 (PR #29 M9): WinUI names a list's item containers after the data item's text (MAUI's ElementWrapper), so
    /// Reactor's item box reads as its item: each container's UI Automation name equals plain MAUI's over the same items.
    /// </summary>
    private static async Task ItemsContainerNames(FixtureContext c, ElementHandlerRegistry registry)
    {
        string[] items = ["alpha", "beta", "gamma"];
        // MAUI 11's Windows list is an ItemsView: its containers are ItemContainers in an ItemsRepeater, read in item order.
        static List<string> Names(object? native)
        {
            if (native is not W.DependencyObject root) return [];
            var repeater = WinUITree.Walk(root).OfType<WC.ItemsRepeater>().FirstOrDefault();
            return [.. WinUITree.Walk(root).OfType<WC.ItemContainer>()
                .Select((container, order) => (container, index: repeater?.GetElementIndex(container) is int i and >= 0 ? i : 1000 + order))
                .OrderBy(e => e.index)
                .Select(e => W.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(e.container)?.GetName() ?? "(no peer)")];
        }
        var plain = new Microsoft.Maui.Controls.CollectionView
        {
            ItemsSource = items, HeightRequest = 300,
            ItemTemplate = new Microsoft.Maui.Controls.DataTemplate(() =>
            {
                var label = new Microsoft.Maui.Controls.Label { HeightRequest = 44 };
                label.SetBinding(Microsoft.Maui.Controls.Label.TextProperty, ".");
                return label;
            }),
        };
        c.ShowNative(new Microsoft.Maui.Controls.VerticalStackLayout { Children = { plain } });
        try
        {
            await c.WaitFor(() => Names(plain.Handler?.PlatformView).Count == items.Length, "plain MAUI's three containers");
        }
        catch (CheckFailedException ex)
        {
            throw new CheckFailedException($"{ex.Message} (containers {Names(plain.Handler?.PlatformView).Count}, native {plain.Handler?.PlatformView?.GetType().FullName})");
        }
        var plainNames = Names(plain.Handler!.PlatformView);
        Equal(string.Join(",", items), string.Join(",", plainNames), "plain MAUI names each container after its item (the oracle's positive control)");

        c.Show(VStack(CollectionView(items, s => s, s => Label(s).Height(44)).AutomationId("names").Height(300)), registry);
        var list = await Loaded<IView>(c, "names");
        await c.WaitFor(() => Names(list.Handler?.PlatformView).Count == items.Length, "Reactor's three containers");
        Equal(string.Join(",", plainNames), string.Join(",", Names(list.Handler!.PlatformView)), "Reactor's containers read as plain MAUI's");
    }
    private static async Task<string> Invoked(FixtureContext c, WC.MenuFlyoutItem? item, List<string> clicks)
    {
        if (item is null) throw new CheckFailedException("no WinUI menu item to invoke");
        clicks.Clear();
        // The item's own peer, as a UI Automation client gets it. WinUI's keyboard accelerator invokes through the element's
        // cached peer; with a peer constructed here instead, a GC between the two left the accelerator running nothing, so the
        // accelerator checks below failed after unrelated fixtures' allocations (merge report 2026-12-09: with a forced GC
        // after this call, a constructed peer fails them and the item's own peer passes, runs 48192853793 and 48192869594).
        if (W.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(item) is not W.Automation.Peers.MenuFlyoutItemAutomationPeer peer)
            throw new CheckFailedException("the menu item's own automation peer isn't a MenuFlyoutItemAutomationPeer");
        peer.Invoke();
        await c.Settle(300);
        return string.Join(",", clicks);
    }

    private static string Focused(Window window) =>
        NativeWindow(window).Content?.XamlRoot is { } root ? W.Input.FocusManager.GetFocusedElement(root)?.GetType().Name ?? "nothing" : "no root";

    // WMB6 and WMB7: a WinUI menu item captured while its page was current, invoked through UI Automation (the path an
    // assistive client takes, which WinUI keeps open for a retained item), runs nothing once its page is covered, its
    // window inactive or closed; the active owner's item, in the same state, runs its command once.
    private static async Task MenuBarRetainedTokens(FixtureContext c, ElementHandlerRegistry registry)
    {
        var app = Application.Current ?? throw new CheckFailedException("no application");
        var clicks = new List<string>();
        RouteStack<string>? stack = null;
        c.Show(Component<WinRetainedMenus, WinRetainedProps>(new(clicks, s => stack = s)), registry);
        await c.WaitFor(() => c.TryFind<ILabel>(l => l.Text == "W17 a") is { Handler.PlatformView: W.FrameworkElement { IsLoaded: true } }, "page a to load");
        await c.Settle(400);
        var first = Hwnd(c.Window);
        WinNative.SetForegroundWindow(first);
        await c.WaitFor(() => WinNative.GetForegroundWindow() == first, "the test window in the foreground");
        await c.Settle(300);

        var itemA = WinMenuItem(c.Window, "Copy a");
        Equal("a Copy", await Invoked(c, itemA, clicks), "page a current, its item (positive control)");

        stack!.Push("b");
        await c.WaitFor(() => c.TryFind<ILabel>(l => l.Text == "W17 b") is { Handler.PlatformView: W.FrameworkElement { IsLoaded: true } }, "page b to load");
        await c.Settle(600);
        Equal("", await Invoked(c, itemA, clicks), "b pushed over a: a's retained item runs nothing (WMB6)");
        Equal("b Copy", await Invoked(c, WinMenuItem(c.Window, "Copy b"), clicks), "b pushed over a: b's item (positive control)");
        var bKey = await WinCtrl(c, 0x4A, clicks);
        Console.WriteLine($"#   b pushed over a: {bKey}");
        Check(bKey.EndsWith("clicks [b Copy]", StringComparison.Ordinal), $"b's accelerator by SendInput fires once: {bKey} (this window 0x{first:X}, focus on {Focused(c.Window)})");

        stack.PopToRoot();
        await c.WaitFor(() => c.TryFind<ILabel>(l => l.Text == "W17 b") is null, "page b to go");
        await c.Settle(600);
        var itemA2 = WinMenuItem(c.Window, "Copy a");
        Equal("a Copy", await Invoked(c, itemA2, clicks), "back on a: its item (positive control)");

        var second = new ReactorWindow(NavigationStack([Page("W17 second", Label("W17 second"))
            .MenuBar(Menu("File", MenuItem("Probe", () => clicks.Add("second Probe"))))])) { Title = "W17 second" };
        app.OpenWindow(second);
        try
        {
            await c.WaitFor(() => second.Handler?.PlatformView is W.Window, "the second window", 10000);
            await c.Settle(1000);
            var secondHwnd = Hwnd(second);
            if (WinNative.GetForegroundWindow() != secondHwnd) WinNative.SetForegroundWindow(secondHwnd);
            await c.WaitFor(() => WinNative.GetForegroundWindow() == secondHwnd, "the second window in the foreground");
            await c.Settle(600);
            var probe = WinMenuItem(second, "Probe");
            Equal("", await Invoked(c, itemA2, clicks), "the first window inactive: its current page's item runs nothing (WMB7)");
            Equal("second Probe", await Invoked(c, probe, clicks), "the second window's own item (positive control)");

            WinNative.SetForegroundWindow(first);
            await c.WaitFor(() => WinNative.GetForegroundWindow() == first, "the first window back in the foreground");
            await c.Settle(600);
            Equal("a Copy", await Invoked(c, itemA2, clicks), "the first window reactivated: its item (positive control)");
            var focused = NativeWindow(c.Window).Content?.XamlRoot is { } aRoot ? W.Input.FocusManager.GetFocusedElement(aRoot)?.GetType().Name ?? "nothing" : "no root";
            var aKey = await WinCtrl(c, 0x4B, clicks);
            Console.WriteLine($"#   the first window reactivated (focus on {focused}): {aKey}");
            Check(aKey.EndsWith("clicks [a Copy]", StringComparison.Ordinal), $"a's accelerator by SendInput fires once: {aKey} (this window 0x{first:X})");

            app.CloseWindow(second);
            await c.WaitFor(() => !app.Windows.Contains(second), "the second window to close", 10000);
            await c.Settle(600);
            Equal("", await Invoked(c, probe, clicks), "the second window closed: its retained item runs nothing");
        }
        finally
        {
            if (app.Windows.Contains(second)) app.CloseWindow(second);
        }
    }

    // WPB1: a progress bar Reactor colored returns to the theme's foreground when the color is removed, in both themes;
    // a foreground another owner wrote after Reactor's is left alone.
    private static async Task ProgressColorClears(FixtureContext c, ElementHandlerRegistry registry)
    {
        Element Bars(bool colored) => VStack(
            (colored ? ProgressBar(0.5) with { ProgressColor = MColors.Green } : ProgressBar(0.5)).AutomationId("colored").Width(200),
            ProgressBar(0.5).AutomationId("fresh").Width(200));
        c.Show(Bars(colored: true), registry);
        var bar = (WC.ProgressBar)Native(await Loaded<IProgress>(c, "colored"));
        var fresh = (WC.ProgressBar)Native(await Loaded<IProgress>(c, "fresh"));
        await c.Settle(300);
        bool Local(WC.ProgressBar b) => b.ReadLocalValue(WC.Control.ForegroundProperty) != W.DependencyProperty.UnsetValue;
        Equal("#FF008000", WinBrush(bar.Foreground), "the declared color read back while set (positive control)");
        Check(WinBrush(fresh.Foreground) != "#FF008000", "a fresh bar's foreground differs from the declared color");

        c.Render(Bars(colored: false));
        await c.Drain();
        Check(!Local(bar), "the cleared bar has no local foreground");
        Equal(WinBrush(fresh.Foreground), WinBrush(bar.Foreground), "the cleared bar's foreground equals a fresh bar's");

        var content = (W.FrameworkElement)NativeWindow(c.Window).Content;
        var theme = content.RequestedTheme;
        var before = WinBrush(fresh.Foreground);
        content.RequestedTheme = content.ActualTheme == W.ElementTheme.Dark ? W.ElementTheme.Light : W.ElementTheme.Dark;
        try
        {
            await c.Settle(300);
            Console.WriteLine($"#   other theme: fresh {WinBrush(fresh.Foreground)} (was {before}), cleared {WinBrush(bar.Foreground)}");
            Check(WinBrush(fresh.Foreground) != before, "the theme flip changes a fresh bar's foreground (positive control)");
            Equal(WinBrush(fresh.Foreground), WinBrush(bar.Foreground), "in the other theme the cleared bar follows it");
        }
        finally
        {
            content.RequestedTheme = theme;
        }
        await c.Settle(300);
        Equal(WinBrush(fresh.Foreground), WinBrush(bar.Foreground), "back in the first theme the cleared bar follows it");

        // A newer owner: the app's own code writes the native foreground after Reactor's color; Reactor's removal leaves it.
        c.Render(Bars(colored: true));
        await c.Drain();
        Equal("#FF008000", WinBrush(bar.Foreground), "colored again");
        var foreign = new W.Media.SolidColorBrush(Microsoft.UI.Colors.Blue);
        bar.Foreground = foreign;
        c.Render(Bars(colored: false));
        await c.Drain();
        Check(ReferenceEquals(bar.ReadLocalValue(WC.Control.ForegroundProperty), foreign), "a newer owner's foreground is kept");
    }
#endif
}
