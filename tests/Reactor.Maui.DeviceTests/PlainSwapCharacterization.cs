using static Reactor.Maui.DeviceTests.FixtureContext;
using MLabel = Microsoft.Maui.Controls.Label;

namespace Reactor.Maui.DeviceTests;

/// <summary>Scratch (iOS stack overflow): plain MAUI, the window's page replaced while a NavigationPage pushes or pops.</summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> PlainSwapFixtures() =>
    [
        new("Characterize_PlainMaui_SwapDuringNavigation", PlainSwapDuringNavigation, 120, OnDemand: true),
        new("Characterize_PlainMaui_NavigationOnly", PlainNavigationOnly, 120, OnDemand: true),
        new("Characterize_PlainMaui_SwipeOnly", PlainSwipeOnly, 120, OnDemand: true),
    ];

    private static async Task PlainSwapDuringNavigation(FixtureContext c)
    {
        for (var round = 0; round < 8; round++)
        {
            var root = new NavigationPage(new ContentPage { Title = "home", Content = new MLabel { Text = "home" } });
            c.Window.Page = root;
            await c.WaitFor(() => root.IsLoaded, "the navigation page");
            await root.PushAsync(new ContentPage { Title = "detail", Content = new MLabel { Text = "detail" } }, true);
            await c.Settle(300);
            var pop = round % 2 == 0;
            var op = pop ? root.PopAsync(true) : root.PushAsync(new ContentPage { Title = "more", Content = new MLabel { Text = "more" } }, true);
            if (round >= 4) await Task.Delay(100);
            var replaced = new ContentPage { Content = new MLabel { Text = $"replaced {round}" } };
            c.Window.Page = replaced;
            try { await op; } catch (Exception e) { Console.WriteLine($"#   round {round}: the operation threw {e.GetType().Name}"); }
            await c.WaitFor(() => replaced.IsLoaded, "the replacement", 10000);
            Console.WriteLine($"#   round {round}: {(pop ? "pop" : "push")} swapped");
            await c.Settle(300);
        }
    }

#if IOS || MACCATALYST
    // The status bar's child chain, as UIKit walks it (childViewControllerForStatusBarHidden from the root), each frame:
    // the first chain that returns to a controller already in it is logged with every member's type.
    private static IDisposable WatchStatusBarChain()
    {
        var logged = new HashSet<string>();
        var last = "";
        var link = CoreAnimation.CADisplayLink.Create(() =>
        {
            var root = UIKit.UIApplication.SharedApplication.ConnectedScenes.ToArray().OfType<UIKit.UIWindowScene>()
                .SelectMany(s => s.Windows).FirstOrDefault(w => w.IsKeyWindow)?.RootViewController;
            var seen = new List<UIKit.UIViewController>();
            for (var vc = root; vc is not null && seen.Count < 40; vc = vc.ChildViewControllerForStatusBarHidden())
            {
                var at = seen.FindIndex(v => v.Handle == vc.Handle);
                if (at >= 0)
                {
                    var chain = string.Join(" -> ", seen.Select(Describe)) + $" -> back to #{at}";
                    if (logged.Add(chain)) Console.WriteLine($"#   STATUSBAR-CYCLE {chain}");
                    return;
                }
                seen.Add(vc);
            }
            var now = string.Join(" -> ", seen.Select(Describe));
            if (now != last) { last = now; Console.WriteLine($"#   STATUSBAR-CHAIN {now}"); }
        });
        link.AddToRunLoop(Foundation.NSRunLoop.Main, Foundation.NSRunLoopMode.Common);
        return new Unwatch(() => link.Invalidate());
    }

    private static string Describe(UIKit.UIViewController v)
    {
        var nav = v.ParentViewController as UIKit.UINavigationController;
        var index = nav is null ? "-" : Array.FindIndex(nav.ViewControllers ?? [], x => x.Handle == v.Handle).ToString();
        var top = nav is null ? "-" : (nav.TopViewController?.Handle == v.Handle).ToString();
        var childProp = v.GetType().GetProperty("Child", global::System.Reflection.BindingFlags.Instance | global::System.Reflection.BindingFlags.Public | global::System.Reflection.BindingFlags.NonPublic);
        var childText = "-";
        if (childProp?.GetValue(v) is Microsoft.Maui.Controls.Page page)
            childText = $"{page.GetType().Name} '{page.Title}' handler {(page.Handler is null ? "null" : page.Handler.GetType().Name)} vc {((page.Handler as Microsoft.Maui.IPlatformViewHandler)?.ViewController?.GetType().Name ?? "null")} parent {(page.Parent?.GetType().Name ?? "null")}";
        else if (childProp is not null) childText = "null";
        var navCount = nav is null ? "-" : (nav.ViewControllers?.Length ?? 0).ToString();
        var disposed = v.GetType().GetField("_disposed", global::System.Reflection.BindingFlags.Instance | global::System.Reflection.BindingFlags.NonPublic)?.GetValue(v)?.ToString() ?? "-";
        var weak = v.GetType().GetField("_childRef", global::System.Reflection.BindingFlags.Instance | global::System.Reflection.BindingFlags.NonPublic) is { } f ? (f.GetValue(v) is null ? "ref null" : "ref set") : "-";
        var mauiStack = Microsoft.Maui.Controls.Application.Current?.Windows.FirstOrDefault()?.Page is Microsoft.Maui.Controls.NavigationPage np ? string.Join("/", np.Navigation.NavigationStack.Select(x => x.Title)) : "-";
        childText += $", disposed {disposed}, {weak}, maui stack {mauiStack}, GCs {GC.CollectionCount(0)}/{GC.CollectionCount(2)}";
        return $"{v.GetType().Name}(parent {v.ParentViewController?.GetType().Name ?? "-"}, index {index}/{navCount}, top {top}, child {childText})";
    }

    private sealed class Unwatch(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }
#else
    private static IDisposable? WatchStatusBarChain() => null;
#endif

    // Pushes only; the swipe is the only thing that pops.
    private static async Task PlainSwipeOnly(FixtureContext c)
    {
        using var watch = WatchStatusBarChain();
        var root = new NavigationPage(new ContentPage { Title = "home", Content = new MLabel { Text = "home" } });
        root.Popped += (_, e) => Console.WriteLine($"#   NAV popped '{e.Page.Title}' at {DateTime.Now:HH:mm:ss.fff}");
        root.Pushed += (_, e) => Console.WriteLine($"#   NAV pushed '{e.Page.Title}' at {DateTime.Now:HH:mm:ss.fff}");
        c.Window.Page = root;
        await c.WaitFor(() => root.IsLoaded, "the navigation page");
        for (var round = 0; round < 10; round++)
        {
            if (root.Navigation.NavigationStack.Count < 3)
                await root.PushAsync(new ContentPage { Title = "detail", Content = new MLabel { Text = "detail" } }, true);
            await Task.Delay(1500);
        }
        Console.WriteLine($"#   swipe-only: final stack {root.Navigation.NavigationStack.Count}");
    }

    // The control: the same navigations, no swap.
    private static async Task PlainNavigationOnly(FixtureContext c)
    {
        using var watch = WatchStatusBarChain();
        var root = new NavigationPage(new ContentPage { Title = "home", Content = new MLabel { Text = "home" } });
        root.Popped += (_, e) => Console.WriteLine($"#   NAV popped '{e.Page.Title}' at {DateTime.Now:HH:mm:ss.fff}");
        root.Pushed += (_, e) => Console.WriteLine($"#   NAV pushed '{e.Page.Title}' at {DateTime.Now:HH:mm:ss.fff}");
        c.Window.Page = root;
        await c.WaitFor(() => root.IsLoaded, "the navigation page");
        for (var round = 0; round < 8; round++)
        {
            await root.PushAsync(new ContentPage { Title = "detail", Content = new MLabel { Text = "detail" } }, true);
            await c.Settle(300);
            await root.PopAsync(true);
            await c.Settle(300);
        }
    }
}
