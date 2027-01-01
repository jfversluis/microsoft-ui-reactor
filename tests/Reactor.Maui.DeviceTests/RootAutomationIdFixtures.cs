using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
using MShell = Microsoft.Maui.Controls.Shell;

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// The phase-5 parity harness's gap (spec 909, pending): a page-like root's <c>AutomationId</c> (<c>Tabs</c>,
/// <c>NavigationStack</c>, <c>Flyout</c>, <c>Shell</c>) reaches the platform where plain MAUI's <see cref="TabbedPage"/>,
/// <see cref="NavigationPage"/>, <see cref="FlyoutPage"/> or <see cref="MShell"/> with the same <c>AutomationId</c> puts it
/// (the oracle), on every platform (spec 904 §4.17).
/// </summary>
public static partial class Fixtures
{
    // Not a static field: Fixtures.All's initializer runs this, and a field in another partial file may not be initialized
    // yet (null, and the runner's task faults unobserved).
    private static IEnumerable<Fixture> RootAutomationIdFixtures() => new[] { "Tabs", "NavigationStack", "Flyout", "Shell" }.SelectMany(root => Renderers.Select(r =>
        new Fixture($"RootAutomationId_{root}_ReachesTheNative_AsPlainMaui [{r.Name}]", c => RootAutomationId(c, root, r.Create()))));

    private const string RootId = "parityRoot";

    private static async Task RootAutomationId(FixtureContext c, string root, ElementHandlerRegistry registry)
    {
        // The oracle: plain MAUI's root with the id. The reader's control: plain MAUI's root without it, a label inside it
        // carrying the id instead, is found there (the walk reaches the root's subtree) and only there.
        var (plain, plainFrom) = await PlainRootIdLocations(c, root, rootId: RootId, labelId: null);
        var (labelOnly, labelFrom) = await PlainRootIdLocations(c, root, rootId: null, labelId: RootId);

        c.Show(ReactorRoot(root), registry);
        var page = await LoadedRoot(c, root);
        await c.Settle(500);
        var (reactor, reactorFrom) = NativeIdLocations(c, page, RootId);
        Note($"{root}: plain MAUI with the id [{string.Join(", ", plain)}] (from {plainFrom}); plain without, its label carrying it [{string.Join(", ", labelOnly)}] (from {labelFrom}); Reactor [{string.Join(", ", reactor)}] (from {reactorFrom}), managed {page.AutomationId}");
        c.Unmount();

        // Characterized: plain MAUI's Shell puts no id on the Windows or Android native (MAUI's ShellHandler mapper is built on
        // ElementMapper, not ViewMapper: Windows run 53178650159, Android run at c8eb3f048); iOS and Mac Catalyst carry it (the
        // renderer maps ViewMapper). An upstream issue, pending approval. There Reactor must match it too (nothing), and the
        // reader's control and the managed id below still hold; if MAUI starts mapping it, this expectation fails and goes.
        if ((OperatingSystem.IsWindows() || OperatingSystem.IsAndroid()) && root == "Shell")
            Check(plain.Count == 0, $"{root}: plain MAUI's Shell puts no id on this platform's native (characterized: [{string.Join(", ", plain)}])");
        else
            Check(plain.Count > 0, $"{root}: plain MAUI puts the id on the platform (positive control: [{string.Join(", ", plain)}])");
        Check(labelOnly.Count > 0 && !labelOnly.Intersect(plain).Any(),
            $"{root}: the reader finds the id inside the root, apart from where the root's own goes (the reader's control: [{string.Join(", ", labelOnly)}])");
        Equal(RootId, page.AutomationId, $"{root}: the root page's AutomationId");
        Equal(plainFrom, reactorFrom, $"{root}: the same native root walked");
        Equal(string.Join(", ", plain), string.Join(", ", reactor), $"{root}: the id is where plain MAUI puts it");
    }

    private static Element ReactorRoot(string root) => root switch
    {
        "Tabs" => Tabs(0, null, Page("One", Label("one")).WithKey("one"), Page("Two", Label("two")).WithKey("two")) with { AutomationId = RootId },
        "NavigationStack" => NavigationStack([Page("One", Label("one"))]) with { AutomationId = RootId },
        "Flyout" => Flyout(Page("Menu", Label("menu")), Page("One", Label("one")), false) with { AutomationId = RootId },
        "Shell" => Shell("one", null, TabBar(ShellTab("one", "One", Page("One", Label("one"))))) with { AutomationId = RootId },
        _ => throw new ArgumentOutOfRangeException(nameof(root)),
    };

    private static Page PlainRoot(string root, string? labelId)
    {
        ContentPage Content(string title)
        {
            var label = new CLabel { Text = title.ToLowerInvariant() };
            if (labelId is not null && title == "One") label.AutomationId = labelId;
            return new ContentPage { Title = title, Content = label };
        }
        return root switch
        {
            "Tabs" => new TabbedPage { Children = { Content("One"), Content("Two") } },
            "NavigationStack" => new NavigationPage(Content("One")),
            "Flyout" => new FlyoutPage { Flyout = Content("Menu"), Detail = Content("One"), IsPresented = false },
            "Shell" => new MShell { Items = { new TabBar { Items = { new ShellContent { Title = "One", Content = Content("One") } } } } },
            _ => throw new ArgumentOutOfRangeException(nameof(root)),
        };
    }

    private static async Task<Page> LoadedRoot(FixtureContext c, string root)
    {
        bool Is(Page? p) => root switch
        {
            "Tabs" => p is TabbedPage,
            "NavigationStack" => p is NavigationPage,
            "Flyout" => p is FlyoutPage,
            "Shell" => p is MShell,
            _ => false,
        };
        await c.WaitFor(() => Is(c.Window.Page) && c.Window.Page!.IsLoaded, $"the {root} root to load");
        return c.Window.Page!;
    }

    private static async Task<(List<string> Found, string From)> PlainRootIdLocations(FixtureContext c, string root, string? rootId, string? labelId)
    {
        var page = PlainRoot(root, labelId);
        if (rootId is not null) page.AutomationId = rootId;
        c.Pages.Set(page);
        await c.WaitFor(() => c.Window.Page == page && page.IsLoaded, $"the plain {root} to load");
        await c.Settle(500);
        return NativeIdLocations(c, page, RootId);
    }

    // Where on the platform the id is: the native objects, from the root page's own platform view (or its view controller's
    // view on Apple; the window's content where the page has no view of its own), whose automation identity is the id, by
    // type and depth, in tree order.
    private static (List<string> Found, string From) NativeIdLocations(FixtureContext c, Page page, string id)
    {
        var found = new List<string>();
        var from = "none";
#if IOS || MACCATALYST
        void Walk(UIKit.UIView v, int depth)
        {
            if (v.AccessibilityIdentifier == id) found.Add($"{v.GetType().Name}@{depth}");
            foreach (var child in v.Subviews) Walk(child, depth + 1);
        }
        UIKit.UIView? root = null;
        if (page.Handler?.PlatformView is UIKit.UIView own) (root, from) = (own, "the page's view");
        else if ((page.Handler as IPlatformViewHandler)?.ViewController?.View is { } controller) (root, from) = (controller, "the page's controller's view");
        else if ((c.Window.Handler?.PlatformView as UIKit.UIWindow)?.RootViewController?.View is { } window) (root, from) = (window, "the window's root view");
        if (root is not null) Walk(root, 0);
#elif ANDROID
        void Walk(Android.Views.View v, int depth)
        {
            if (v.ContentDescription == id) found.Add($"{v.GetType().Name}@{depth} (content description)");
            if (v.Tag?.ToString() == id) found.Add($"{v.GetType().Name}@{depth} (tag)");
            if (v is Android.Views.ViewGroup group)
                for (var i = 0; i < group.ChildCount; i++) Walk(group.GetChildAt(i)!, depth + 1);
        }
        Android.Views.View? root = null;
        if (page.Handler?.PlatformView is Android.Views.View own) (root, from) = (own, "the page's view");
        else if (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window?.DecorView is { } decor) (root, from) = (decor, "the window's decor view");
        if (root is not null) Walk(root, 0);
#elif WINDOWS
        void Walk(Microsoft.UI.Xaml.DependencyObject node, int depth)
        {
            if (Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(node) == id) found.Add($"{node.GetType().Name}@{depth}");
            var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < count; i++) Walk(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i), depth + 1);
        }
        Microsoft.UI.Xaml.DependencyObject? root = null;
        if (page.Handler?.PlatformView is Microsoft.UI.Xaml.DependencyObject own) (root, from) = (own, "the page's view");
        else if ((c.Window.Handler?.PlatformView as Microsoft.UI.Xaml.Window)?.Content is { } content) (root, from) = (content, "the window's content");
        if (root is not null) Walk(root, 0);
#endif
        return (found, from);
    }
}
