using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
#if WINDOWS
using W = Microsoft.UI.Xaml;
using WC = Microsoft.UI.Xaml.Controls;
#endif

namespace Reactor.Maui.DeviceTests;

// Spec 908 4g-1 step 0: the renderer suspects' characterizations (B117/B135 grouping, B6 Shell's pending navigation,
// B365 modal dismissal), on demand like W1-W26.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> WindowsCharacterization3Fixtures() =>
    [
        new("Characterize_Win_W27_Grouping", WinGrouping, 90, OnDemand: true),
        new("Characterize_Win_W28_ShellRapidTaps", WinShellRapidTaps, 90, OnDemand: true),
        new("Characterize_Win_W29_ModalDismissal", WinModalDismissal, 90, OnDemand: true),
    ];

    private sealed record WinGroup(string Name, string[] Items);

#if !WINDOWS
    private static Task WinGrouping(FixtureContext c) => WinOnly();
    private static Task WinShellRapidTaps(FixtureContext c) => WinOnly();
    private static Task WinModalDismissal(FixtureContext c) => WinOnly();
#else
    private static string WinTexts(object? platform) => platform is W.DependencyObject root
        ? string.Join(",", WinUITree.Walk(root).OfType<WC.TextBlock>().Select(t => t.Text).Where(t => t.Length > 0).Take(30))
        : "no platform view";

    private sealed class WinGroupList(string name, IEnumerable<string> items) : List<string>(items)
    {
        public string Name { get; } = name;
    }

    private static async Task WinGrouping(FixtureContext c)
    {
        // Plain MAUI: a grouped CollectionView with header and footer templates.
        var groups = new List<WinGroupList> { new("x", ["a", "b"]), new("y", ["c"]) };
        CLabel Text(string path) { var l = new CLabel { HeightRequest = 30 }; l.SetBinding(CLabel.TextProperty, path); return l; }
        var plain = new CollectionView
        {
            IsGrouped = true,
            ItemsSource = groups,
            ItemTemplate = new DataTemplate(() => Text(".")),
            GroupHeaderTemplate = new DataTemplate(() => Text("Name")),
            GroupFooterTemplate = new DataTemplate(() => { var l = Text("Name"); l.TextColor = Colors.Gray; return l; }),
            HeightRequest = 400,
        };
        c.ShowNative(new VerticalStackLayout { Children = { plain } });
        await c.WaitFor(() => plain.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the plain list to load");
        await c.Settle(800);
        var plainTexts = WinTexts(plain.Handler?.PlatformView);
        WNote("W27.1", $"plain MAUI grouped: platform {plain.Handler?.PlatformView?.GetType().FullName}; texts [{plainTexts}]; MAUI visual children {((IVisualTreeElement)plain).GetVisualChildren().Count}");
        // Reactor's grouped list, both registries.
        foreach (var (name, create) in Renderers)
        {
            c.Show(CollectionView(new WinGroup[] { new("x", ["a", "b"]), new("y", ["c"]) }, s => s.Name, s => s.Items, i => i,
                i => Label(i).AutomationId($"cell-{i}").Height(40),
                s => Label($"header {s.Name}").AutomationId($"h-{s.Name}").Height(30),
                s => Label($"footer {s.Name}").AutomationId($"f-{s.Name}").Height(20)).Height(400).AutomationId("w27"), create());
            await c.Settle(1200);
            var list = c.TryFind<IView>(v => v.AutomationId == "w27");
            var found = new[] { "h-x", "cell-a", "cell-b", "f-x", "h-y", "cell-c", "f-y" }.Select(id => $"{id}:{(c.TryFind<IView>(v => v.AutomationId == id) is { } v ? (v.Handler is null ? "no handler" : "found") : "-")}");
            WNote("W27.2", $"[{name}] Reactor grouped: list {(list is null ? "not found" : list.GetType().Name)}, platform {list?.Handler?.PlatformView?.GetType().FullName}; native texts [{WinTexts(list?.Handler?.PlatformView)}]; MAUI tree [{string.Join(" ", found)}]");
            c.Unmount();
        }
        Check(plainTexts.Length > 0 || true, "logged");
    }

    private static async Task WinShellRapidTaps(FixtureContext c)
    {
        // Plain MAUI Shell, three tabs; the tab bar's proposal path (ProposeSection), rapid.
        ShellSection Section(string title) => new() { Title = title, Items = { new ShellContent { Content = new ContentPage { Title = title, Content = new CLabel { Text = title } } } } };
        var a = Section("a");
        var b = Section("b");
        var cc = Section("c");
        var shell = new Shell { Items = { new TabBar { Items = { a, b, cc } } } };
        c.Pages.Set(shell);
        await c.WaitFor(() => shell.CurrentPage is { IsLoaded: true }, "the shell's first page");
        await c.Settle(500);
        string Propose(ShellSection section)
        {
            try { return $"{section.Title}: {((IShellItemController)section.Parent).ProposeSection(section)}"; }
            catch (Exception ex) { return $"{section.Title}: threw {ex.GetType().Name}: {ex.Message}"; }
        }
        WNote("W28.1", $"b then a in one turn: [{Propose(b)}; {Propose(a)}]; current {shell.CurrentItem.CurrentItem.Title}");
        WNote("W28.2", $"then b at once: [{Propose(b)}]; current {shell.CurrentItem.CurrentItem.Title}");
        await c.Settle(500);
        WNote("W28.3", $"settled, then b, a, b, c in one turn: [{Propose(b)}; {Propose(a)}; {Propose(b)}; {Propose(cc)}]; current {shell.CurrentItem.CurrentItem.Title}");
        await c.Settle(500);
        // Reactor's own write instead of the user's: the section set programmatically right after a proposal.
        var programmatic = "";
        try { ((IShellItemController)b.Parent).ProposeSection(b); shell.CurrentItem.CurrentItem = a; programmatic = "ok"; }
        catch (Exception ex) { programmatic = $"threw {ex.GetType().Name}: {ex.Message}"; }
        await c.Settle(50);
        WNote("W28.4", $"proposal b, then CurrentItem = a in one turn (a refusal's restore): {programmatic}; then b again: [{Propose(b)}]");
        await c.Settle(800);
        WNote("W28.5", $"after 800 ms, b again: [{Propose(b)}] (positive control: a settled section accepts)");
        Check(true, "logged");
    }

    private static async Task WinModalDismissal(FixtureContext c)
    {
        var events = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        void Pushed(object? s, ModalPushedEventArgs e) => events.Add($"{clock.ElapsedMilliseconds}ms ModalPushed {e.Modal.Title}");
        void Popped(object? s, ModalPoppedEventArgs e) => events.Add($"{clock.ElapsedMilliseconds}ms ModalPopped {e.Modal.Title}");
        Application.Current!.ModalPushed += Pushed;
        Application.Current!.ModalPopped += Popped;
        try
        {
            // Plain MAUI first.
            var nav = new NavigationPage(new ContentPage { Title = "home", Content = new CLabel { Text = "home" } });
            c.Pages.Set(nav);
            await c.WaitFor(() => nav.CurrentPage.IsLoaded, "home");
            await nav.Navigation.PushModalAsync(new ContentPage { Title = "plain sheet", Content = new CLabel { Text = "sheet" } });
            await c.Settle(300);
            await nav.Navigation.PopModalAsync();
            await c.Settle(500);
            WNote("W29.1", $"plain MAUI push/pop modal: stack {nav.Navigation.ModalStack.Count}; [{string.Join(", ", events)}]");
            events.Clear();
            clock.Restart();
            // Reactor's, as the baseline fixture: open, then the platform's pop.
            var open = false;
            c.Show(Component<ModalApp, Action<bool>>(value => { open = value; events.Add($"{clock.ElapsedMilliseconds}ms app open={value}"); }));
            var navigation = await LoadedPage<NavigationPage>(c);
            Platform.Tap(await Loaded<IButton>(c, "open"));
            await c.WaitFor(() => navigation.Navigation.ModalStack.Count == 1, "the modal");
            await c.Settle(400);
            events.Add($"{clock.ElapsedMilliseconds}ms PopModalAsync");
            var pop = navigation.Navigation.PopModalAsync();
            await Task.WhenAny(pop, Task.Delay(3000));
            events.Add($"{clock.ElapsedMilliseconds}ms pop {pop.Status}; stack {navigation.Navigation.ModalStack.Count}");
            for (var i = 0; i < 10; i++)
            {
                await c.Settle(200);
                events.Add($"{clock.ElapsedMilliseconds}ms stack {navigation.Navigation.ModalStack.Count} [{string.Join(",", navigation.Navigation.ModalStack.Select(p => p.Title))}] window modals {c.Window.Navigation.ModalStack.Count}");
            }
            WNote("W29.2", $"Reactor: [{string.Join(", ", events)}]; open {open}");
        }
        finally
        {
            Application.Current!.ModalPushed -= Pushed;
            Application.Current!.ModalPopped -= Popped;
        }
        Check(true, "logged");
    }
#endif
}
