using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// The phase-5 parity harness's gap (spec 909): a <c>Tabs</c> element's <c>AutomationId</c> reaches the platform as a plain
/// MAUI <see cref="TabbedPage"/> with the same <c>AutomationId</c> puts it there (the oracle), on every platform.
/// </summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> TabsAutomationIdFixtures() => Renderers.Select(r =>
        new Fixture($"Tabs_AutomationId_ReachesTheNative_AsPlainMaui [{r.Name}]", c => TabsAutomationId(c, r.Create())));

    private const string TabsId = "parityTabs";

    private static async Task TabsAutomationId(FixtureContext c, ElementHandlerRegistry registry)
    {
        // The oracle: plain MAUI's TabbedPage with the id, and (the positive control) without it.
        var plain = await PlainTabsIdLocations(c, TabsId);
        var plainWithout = await PlainTabsIdLocations(c, null);

        c.Show(Tabs(0, null, Page("One", Label("one")).WithKey("one"), Page("Two", Label("two")).WithKey("two")) with { AutomationId = TabsId }, registry);
        var tabs = await LoadedPage<TabbedPage>(c);
        await c.Settle(500);
        var reactor = NativeIdLocations(tabs, TabsId);
        Note($"plain MAUI with the id: [{string.Join(", ", plain)}]; without: [{string.Join(", ", plainWithout)}]; Reactor's Tabs: [{string.Join(", ", reactor)}], managed {tabs.AutomationId}");
        c.Unmount();

        Check(plain.Count > 0, $"plain MAUI's TabbedPage puts the id on the platform (positive control: [{string.Join(", ", plain)}])");
        Check(plainWithout.Count == 0, $"without the id nothing carries it (the reader's control: [{string.Join(", ", plainWithout)}])");
        Equal(TabsId, tabs.AutomationId, "the tabbed page's AutomationId");
        Equal(string.Join(", ", plain), string.Join(", ", reactor), "the id is where plain MAUI puts it");
    }

    private static async Task<List<string>> PlainTabsIdLocations(FixtureContext c, string? id)
    {
        var page = new TabbedPage { Children = { new ContentPage { Title = "One", Content = new Microsoft.Maui.Controls.Label { Text = "one" } }, new ContentPage { Title = "Two", Content = new Microsoft.Maui.Controls.Label { Text = "two" } } } };
        if (id is not null) page.AutomationId = id;
        c.Pages.Set(page);
        await c.WaitFor(() => c.Window.Page == page && page.IsLoaded, "the plain TabbedPage to load");
        await c.Settle(500);
        return NativeIdLocations(page, TabsId);
    }

    // Where on the platform the id is: the native objects of the page's own platform view and its subtree (and on Apple its
    // view controller's view) whose automation identity is the id, by type, in tree order.
    private static List<string> NativeIdLocations(Page page, string id)
    {
        var found = new List<string>();
#if IOS || MACCATALYST
        void Walk(UIKit.UIView v, int depth)
        {
            if (v.AccessibilityIdentifier == id) found.Add($"{v.GetType().Name}@{depth}");
            foreach (var child in v.Subviews) Walk(child, depth + 1);
        }
        var root = page.Handler?.PlatformView as UIKit.UIView ?? (page.Handler as IPlatformViewHandler)?.ViewController?.View;
        if (root is not null) Walk(root, 0);
#elif ANDROID
        void Walk(Android.Views.View v, int depth)
        {
            if (v.ContentDescription == id) found.Add($"{v.GetType().Name}@{depth} (content description)");
            if (v.Tag?.ToString() == id) found.Add($"{v.GetType().Name}@{depth} (tag)");
            if (v is Android.Views.ViewGroup group)
                for (var i = 0; i < group.ChildCount; i++) Walk(group.GetChildAt(i)!, depth + 1);
        }
        if (page.Handler?.PlatformView is Android.Views.View root) Walk(root, 0);
#elif WINDOWS
        void Walk(Microsoft.UI.Xaml.DependencyObject node, int depth)
        {
            if (Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(node) == id) found.Add($"{node.GetType().Name}@{depth}");
            var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < count; i++) Walk(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i), depth + 1);
        }
        if (page.Handler?.PlatformView is Microsoft.UI.Xaml.DependencyObject root) Walk(root, 0);
#endif
        return found;
    }
}
