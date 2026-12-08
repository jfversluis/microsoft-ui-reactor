using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
using MauiCollectionView = Microsoft.Maui.Controls.CollectionView;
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
        new("Characterize_Win_W30_ShellPending", WinShellPending, 90, OnDemand: true),
        new("Characterize_Win_W31_ShellRestoreSignals", WinShellRestoreSignals, 120, OnDemand: true),
        new("Characterize_Win_W32_RecognizerInput", WinRecognizerInput, 180, OnDemand: true),
        new("Characterize_Win_W33_SwipeView", WinSwipeView, 180, OnDemand: true),
        new("Characterize_Win_W34_ListSelectionTrace", WinListSelectionTrace, 180, OnDemand: true),
        new("Characterize_Win_W35_FlyoutBehaviorPresentation", WinFlyoutBehaviorPresentation, 120, OnDemand: true),
        new("Characterize_Win_W36_SystemToggles", WinSystemToggles, 120, OnDemand: true),
        new("Characterize_Win_W37_Clip", WinClip, 120, OnDemand: true),
        new("Characterize_Win_W38_ListSelectionBeforeLoad", WinListSelectionBeforeLoad, 120, OnDemand: true),
        new("Characterize_Win_W39_ProgressBarHeight", WinProgressBarHeight, 120, OnDemand: true),
        new("Characterize_Win_W40_Retention", WinRetention, 300, OnDemand: true),
        new("Characterize_Win_W41_ThemedContainer", WinThemedContainer, 120, OnDemand: true),
        new("Characterize_Win_W42_RtlCoordinates", WinRtlCoordinates, 120, OnDemand: true),
        new("Characterize_Win_W43_RetentionAfterInput", WinRetentionAfterInput, 300, OnDemand: true),
        new("Characterize_Win_W44_RetentionAfterLists", WinRetentionAfterLists, 300, OnDemand: true),
        new("Characterize_Win_W45_ThemeAtMount", WinThemeAtMount, 120, OnDemand: true),
        new("Characterize_Win_W46_LocaleDirection", WinLocaleDirection, 120, OnDemand: true),
    ];

    private sealed record WinGroup(string Name, string[] Items);

#if !WINDOWS
    private static Task WinGrouping(FixtureContext c) => WinOnly();
    private static Task WinShellRapidTaps(FixtureContext c) => WinOnly();
    private static Task WinModalDismissal(FixtureContext c) => WinOnly();
    private static Task WinShellPending(FixtureContext c) => WinOnly();
    private static Task WinShellRestoreSignals(FixtureContext c) => WinOnly();
    private static Task WinRecognizerInput(FixtureContext c) => WinOnly();
    private static Task WinSwipeView(FixtureContext c) => WinOnly();
    private static Task WinListSelectionTrace(FixtureContext c) => WinOnly();
    private static Task WinFlyoutBehaviorPresentation(FixtureContext c) => WinOnly();
    private static Task WinSystemToggles(FixtureContext c) => WinOnly();
    private static Task WinClip(FixtureContext c) => WinOnly();
    private static Task WinListSelectionBeforeLoad(FixtureContext c) => WinOnly();
    private static Task WinProgressBarHeight(FixtureContext c) => WinOnly();
    private static Task WinRetention(FixtureContext c) => WinOnly();
    private static Task WinThemedContainer(FixtureContext c) => WinOnly();
    private static Task WinRtlCoordinates(FixtureContext c) => WinOnly();
    private static Task WinRetentionAfterInput(FixtureContext c) => WinOnly();
    private static Task WinRetentionAfterLists(FixtureContext c) => WinOnly();
    private static Task WinThemeAtMount(FixtureContext c) => WinOnly();
    private static Task WinLocaleDirection(FixtureContext c) => WinOnly();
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
        static string Id(object o) => $"#{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o) % 10000:0000}";
        void Pushed(object? s, ModalPushedEventArgs e) => events.Add($"{clock.ElapsedMilliseconds}ms ModalPushed {e.Modal.Title}{Id(e.Modal)} (window modals {c.Window.Navigation.ModalStack.Count})");
        // ModalPushing is raised synchronously at the push's start, so its stack names who pushed.
        void Pushing(object? s, ModalPushingEventArgs e) => events.Add($"{clock.ElapsedMilliseconds}ms ModalPushing {e.Modal.Title}{Id(e.Modal)} (window modals {c.Window.Navigation.ModalStack.Count})\n{string.Join("\n", Environment.StackTrace.Split('\n').Skip(2).Take(24).Select(l => "      " + l.Trim()))}");
        void Popping(object? s, ModalPoppingEventArgs e) => events.Add($"{clock.ElapsedMilliseconds}ms ModalPopping {e.Modal.Title}{Id(e.Modal)}\n{string.Join("\n", Environment.StackTrace.Split('\n').Skip(2).Take(16).Select(l => "      " + l.Trim()))}");
        void Popped(object? s, ModalPoppedEventArgs e) => events.Add($"{clock.ElapsedMilliseconds}ms ModalPopped {e.Modal.Title}{Id(e.Modal)} (window modals {c.Window.Navigation.ModalStack.Count})");
        Application.Current!.ModalPushed += Pushed;
        Application.Current!.ModalPopped += Popped;
        Application.Current!.ModalPushing += Pushing;
        Application.Current!.ModalPopping += Popping;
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
            // Every line of a stack gets the TAP comment prefix, or the runner drops it.
            foreach (var e in events) foreach (var line in e.TrimEnd().Split('\n')) Console.WriteLine($"#   W29.2 {line.TrimEnd()}");
            WNote("W29.2", $"Reactor: open {open}");
        }
        finally
        {
            Application.Current!.ModalPushed -= Pushed;
            Application.Current!.ModalPopped -= Popped;
            Application.Current!.ModalPushing -= Pushing;
            Application.Current!.ModalPopping -= Popping;
        }
        Check(true, "logged");
    }

    // B6: what keeps a Shell section's navigation pending after a refused tab tap through Reactor (W28 shows plain MAUI
    // recovers within 50 ms). Reads MAUI's private pending state by reflection: a diagnostic only.
    private static string WinSectionPending(ShellSection section)
    {
        var fields = typeof(ShellSection).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Where(f => f.Name.Contains("Navigat", StringComparison.OrdinalIgnoreCase) || f.Name.Contains("Pending", StringComparison.OrdinalIgnoreCase));
        return string.Join(" ", fields.Select(f => $"{f.Name}={Describe(f.GetValue(section))}"));
        static string Describe(object? v) => v switch
        {
            null => "null",
            System.Threading.Tasks.Task t => $"Task({t.Status})",
            System.Collections.ICollection col => $"{v.GetType().Name}[{col.Count}]",
            _ => v.GetType().Name,
        };
    }

    private static async Task WinShellPending(FixtureContext c)
    {
        // Plain MAUI with a navigation in flight on b when the app switches back to a (what Reactor's section navigator does?).
        ShellSection Section(string title) => new() { Title = title, Items = { new ShellContent { Content = new ContentPage { Title = title, Content = new CLabel { Text = title } } } } };
        var a = Section("a");
        var b = Section("b");
        var shell = new Shell { Items = { new TabBar { Items = { a, b } } } };
        c.Pages.Set(shell);
        await c.WaitFor(() => shell.CurrentPage is { IsLoaded: true }, "the shell");
        await c.Settle(400);
        WNote("W30.0", $"idle: b {WinSectionPending(b)}");
        ((IShellItemController)b.Parent).ProposeSection(b);
        WNote("W30.1", $"b proposed: b {WinSectionPending(b)}");
        _ = b.Navigation.PushAsync(new ContentPage { Title = "b1" }, false);
        shell.CurrentItem.CurrentItem = a;
        WNote("W30.2", $"push on b in flight, a selected: b {WinSectionPending(b)}");
        for (var i = 0; i < 6; i++)
        {
            await c.Settle(200);
            WNote("W30.3", $"+{(i + 1) * 200} ms: b {WinSectionPending(b)}");
        }
        string tap;
        try { tap = $"{((IShellItemController)b.Parent).ProposeSection(b)}"; } catch (Exception ex) { tap = $"threw {ex.GetType().Name}: {ex.Message}"; }
        WNote("W30.4", $"b proposed again: {tap}");
        await c.Settle(400);
        // Reactor's Shell lab, as Shell_TabTap: a refused tap on b, undone.
        var (lab, rshell) = await ShowShell(c, l => l.Accept = false);
        var rb = SectionOf(rshell, "b");
        WNote("W30.5", $"Reactor idle: b {WinSectionPending(rb)}");
        UserTaps(rshell, "b");
        WNote("W30.6", $"Reactor, b proposed: b {WinSectionPending(rb)}");
        await c.WaitFor(() => lab.Selected.Count == 1, "the tap reported");
        await ShellShows(c, rshell, "a", "a0", "the refused tap undone");
        for (var i = 0; i < 6; i++)
        {
            WNote("W30.7", $"after the undo +{i * 200} ms: b {WinSectionPending(rb)}; b stack {rb.Stack.Count}, navigator idle {SectionIdle(rb)}");
            await c.Settle(200);
        }
        try { tap = $"{UserTaps(rshell, "b")}"; } catch (Exception ex) { tap = $"threw {ex.GetType().Name}: {ex.Message}"; }
        WNote("W30.8", $"Reactor, b again: {tap}");
        Check(true, "logged");
    }

    // WS1: which public signal of the proposed section's own navigation lets a switch back leave it idle. For each signal
    // a fresh plain Shell: b proposed (as a tab tap), then a selected at the signal; later b proposed again (accepted or
    // "Pending Navigations still processing"). The private pending state is read by reflection as a diagnostic only.
    private static async Task WinShellRestoreSignals(FixtureContext c)
    {
        ShellSection Section(string title) => new() { Title = title, Items = { new ShellContent { Content = new ContentPage { Title = title, Content = new CLabel { Text = title } } } } };
        async Task Case(string row, string signal)
        {
            var a = Section("a");
            var b = Section("b");
            var shell = new Shell { Items = { new TabBar { Items = { a, b } } } };
            c.Pages.Set(shell);
            await c.WaitFor(() => shell.CurrentPage is { IsLoaded: true }, "the shell");
            await c.Settle(400);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var log = new List<string>();
            var restored = false;
            var bPage = (ContentPage)((IShellContentController)b.CurrentItem).GetOrCreateContent();
            void Restore(string why)
            {
                if (restored) return;
                restored = true;
                log.Add($"{clock.ElapsedMilliseconds}ms restore at {why}: b {WinSectionPending(b)}");
                shell.CurrentItem.CurrentItem = a;
            }
            void OnLoaded(object? s, EventArgs e)
            {
                log.Add($"{clock.ElapsedMilliseconds}ms b Loaded: b {WinSectionPending(b)}");
                if (signal == "loaded") Restore("b's page Loaded");
                if (signal == "loaded+turn") c.Window.Dispatcher.Dispatch(() => Restore("the turn after b's page Loaded"));
                if (signal == "loaded+frame")
                {
                    void OnFrame(object? sender, object args)
                    {
                        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= OnFrame;
                        Restore("the frame after b's page Loaded");
                    }
                    Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += OnFrame;
                }
            }
            void OnAppearing(object? s, EventArgs e) { log.Add($"{clock.ElapsedMilliseconds}ms b Appearing"); if (signal == "appearing") Restore("b's page Appearing"); }
            void OnNavigatedTo(object? s, NavigatedToEventArgs e)
            {
                log.Add($"{clock.ElapsedMilliseconds}ms b NavigatedTo: b {WinSectionPending(b)}");
                if (signal == "navigatedto") Restore("b's page NavigatedTo");
                if (signal == "navigatedto+turn") c.Window.Dispatcher.Dispatch(() => Restore("the turn after b's page NavigatedTo"));
            }
            void OnNavigated(object? s, ShellNavigatedEventArgs e) { log.Add($"{clock.ElapsedMilliseconds}ms Shell.Navigated {e.Source}"); if (signal == "shellnavigated") Restore("Shell.Navigated"); }
            bPage.Loaded += OnLoaded;
            bPage.Appearing += OnAppearing;
            bPage.NavigatedTo += OnNavigatedTo;
            shell.Navigated += OnNavigated;
            try
            {
                ((IShellItemController)b.Parent).ProposeSection(b);
            }
            catch (Exception ex)
            {
                log.Add($"{clock.ElapsedMilliseconds}ms the proposal threw {ex.GetType().Name}: {ex.Message}");
            }
            log.Add($"{clock.ElapsedMilliseconds}ms proposed: b {WinSectionPending(b)}");
            if (signal == "sameturn") Restore("the proposal's turn");
            if (signal == "nextturn") c.Window.Dispatcher.Dispatch(() => Restore("the next dispatched turn"));
            if (signal == "idle")
            {
                // The positive control: restore once MAUI's private state reads idle (diagnostic reflection).
                await c.WaitFor(() => WinSectionPending(b).Contains("_handlerBasedNavigationCompletionSource=null", StringComparison.Ordinal), "b's navigation to complete");
                Restore("b idle");
            }
            await c.Settle(800);
            string again;
            try { again = $"{((IShellItemController)b.Parent).ProposeSection(b)}"; } catch (Exception ex) { again = $"threw {ex.GetType().Name}: {ex.Message}"; }
            bPage.Loaded -= OnLoaded;
            bPage.Appearing -= OnAppearing;
            bPage.NavigatedTo -= OnNavigatedTo;
            shell.Navigated -= OnNavigated;
            WNote(row, $"{signal}: [{string.Join("; ", log)}]; settled: b {WinSectionPending(b)}; b proposed again: {again}");
            await c.Settle(300);
        }
        await Case("W31.0", "idle");
        await Case("W31.1", "sameturn");
        await Case("W31.2", "nextturn");
        await Case("W31.3", "appearing");
        await Case("W31.4", "loaded");
        await Case("W31.5", "navigatedto");
        await Case("W31.6", "shellnavigated");
        await Case("W31.7", "loaded+turn");
        await Case("W31.8", "loaded+frame");
        await Case("W31.9", "navigatedto+turn");
        Check(true, "logged");
    }

    // WI3 step 0: which of the injected inputs (SendInput mouse, InputInjector touch) reach plain MAUI's recognizers on
    // Windows: pointer (hover, press, release, secondary), pan (mouse drag, one touch contact), pinch (two contacts) and
    // drag and drop (a mouse drag from a DragGestureRecognizer to a DropGestureRecognizer: WinUI's OLE loop).
    private static async Task WinRecognizerInput(FixtureContext c)
    {
        var events = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        void Log(string e) => events.Add($"{clock.ElapsedMilliseconds}ms {e}");
        CLabel Box(string text, Color color) => new() { Text = text, WidthRequest = 220, HeightRequest = 110, BackgroundColor = color };
        var pointerBox = Box("pointer", Colors.LightBlue);
        var pointer = new PointerGestureRecognizer();
        pointer.PointerEntered += (_, e) => Log($"pointer Entered @{e.GetPosition(pointerBox)}");
        pointer.PointerMoved += (_, e) => { if (!events.LastOrDefault("").Contains("Moved", StringComparison.Ordinal)) Log($"pointer Moved @{e.GetPosition(pointerBox)}"); };
        pointer.PointerExited += (_, e) => Log("pointer Exited");
        pointer.PointerPressed += (_, e) => Log($"pointer Pressed {e.Button} @{e.GetPosition(pointerBox)}");
        pointer.PointerReleased += (_, e) => Log($"pointer Released {e.Button}");
        pointerBox.GestureRecognizers.Add(pointer);
        var panBox = Box("pan", Colors.LightGreen);
        var pan = new PanGestureRecognizer();
        pan.PanUpdated += (_, e) => { if (e.StatusType != GestureStatus.Running || !events.LastOrDefault("").Contains("pan Running", StringComparison.Ordinal)) Log($"pan {e.StatusType} {e.TotalX:0.#},{e.TotalY:0.#}"); };
        panBox.GestureRecognizers.Add(pan);
        var pinchBox = Box("pinch", Colors.Yellow);
        var pinch = new PinchGestureRecognizer();
        pinch.PinchUpdated += (_, e) => { if (e.Status != GestureStatus.Running || !events.LastOrDefault("").Contains("pinch Running", StringComparison.Ordinal)) Log($"pinch {e.Status} {e.Scale:0.###}"); };
        pinchBox.GestureRecognizers.Add(pinch);
        var source = Box("drag", Colors.Pink);
        var drag = new DragGestureRecognizer();
        drag.DragStarting += (_, e) => { Log("drag DragStarting"); e.Data.Properties["token"] = "x"; };
        drag.DropCompleted += (_, e) => Log("drag DropCompleted");
        source.GestureRecognizers.Add(drag);
        var target = Box("drop", Colors.Orange);
        var drop = new DropGestureRecognizer { AllowDrop = true };
        drop.DragOver += (_, e) => { if (!events.LastOrDefault("").Contains("DragOver", StringComparison.Ordinal)) Log("drop DragOver"); };
        drop.DragLeave += (_, e) => Log("drop DragLeave");
        drop.Drop += (_, e) => Log($"drop Drop {(e.Data.Properties.TryGetValue("token", out var t) ? t : "-")}");
        target.GestureRecognizers.Add(drop);
        var layout = new VerticalStackLayout { Padding = 20, Spacing = 12, Children = { pointerBox, panBox, pinchBox, new HorizontalStackLayout { Spacing = 20, Children = { source, target } } } };
        c.ShowNative(layout);
        await c.WaitFor(() => target.IsLoaded && Platform.Size(target).Height > 0, "the boxes to load");
        await c.Settle(500);
        var root = (W.FrameworkElement)NativeWindow(c.Window).Content;
        Point Center(View v) { var f = A11yPlatform.Presented(v); return new Point(f.Center.X, f.Center.Y); }
        async Task Step(string row, string what, Func<Task> act, int settle = 600)
        {
            events.Clear();
            clock.Restart();
            string error = "";
            try { await act(); } catch (Exception ex) { error = $" (threw {ex.GetType().Name}: {ex.Message.Split('\n')[0]})"; }
            await c.Settle(settle);
            WNote(row, $"{what}{error}: [{string.Join("; ", events)}]");
        }
        var p = Center(pointerBox);
        WNote("W32.0", $"foreground {(WinNative.GetForegroundWindow() == Hwnd(c.Window) ? "this window" : "another")}; pointer box at {p}");
        await Step("W32.1", "SendInput hover across the pointer box", async () =>
        {
            for (var x = p.X - 160; x <= p.X + 160; x += 40) await Reactor.Maui.DeviceTests.WinInput.MoveTo(root, new Point(x, p.Y));
        });
        await Step("W32.2", "SendInput left click on the pointer box", () => Reactor.Maui.DeviceTests.WinInput.Click(root, p));
        await Step("W32.3", "SendInput right click on the pointer box", () => Reactor.Maui.DeviceTests.WinInput.Click(root, p, right: true));
        var q = Center(panBox);
        await Step("W32.4", "SendInput mouse drag 150 on the pan box", () => Reactor.Maui.DeviceTests.WinInput.Drag(root, q, new Point(q.X + 150, q.Y), 10, 16));
        await Step("W32.5", "InputInjector one-contact drag 150 on the pan box", () => WinTouch.Drag(root, [q], [new Point(q.X + 150, q.Y)], 10, 16));
        var r = Center(pinchBox);
        await Step("W32.6", "InputInjector two contacts 60 → 120 apart on the pinch box", () => WinTouch.Drag(root,
            [new Point(r.X - 30, r.Y), new Point(r.X + 30, r.Y)], [new Point(r.X - 60, r.Y), new Point(r.X + 60, r.Y)], 20, 16));
        var from = Center(source);
        var to = Center(target);
        await Step("W32.7", "SendInput mouse drag from the drag source to the drop target (slow)", () => Reactor.Maui.DeviceTests.WinInput.Drag(root, from, to, 30, 30, holdBeforeUpMs: 300), 1500);
        await Step("W32.8", "InputInjector touch drag from the source to the target, held first", () => WinTouch.Drag(root, [from], [to], 30, 30, holdBeforeUpMs: 300), 1500);
        Check(true, "logged");
    }

    // The SwipeView fixtures' premises on Windows: MAUI's programmatic Open (documented as unsupported on WinUI's
    // SwipeControl), the touch swipe distances that reveal a side and that execute an Execute side, plain MAUI.
    private static async Task WinSwipeView(FixtureContext c)
    {
        var invoked = new List<string>();
        Microsoft.Maui.Controls.SwipeView Make()
        {
            var done = new SwipeItem { Text = "Done", BackgroundColor = Colors.Green };
            done.Invoked += (_, _) => invoked.Add("done");
            var archive = new SwipeItem { Text = "Archive", BackgroundColor = Colors.Orange };
            archive.Invoked += (_, _) => invoked.Add("archive");
            return new Microsoft.Maui.Controls.SwipeView
            {
                LeftItems = new SwipeItems { done } ,
                RightItems = new SwipeItems { archive },
                Threshold = 100,
                Content = new CLabel { Text = "row", HeightRequest = 80, BackgroundColor = Colors.LightGray },
                WidthRequest = 360,
            };
        }
        var swipe = Make();
        swipe.LeftItems.Mode = SwipeMode.Execute;
        c.ShowNative(new VerticalStackLayout { swipe });
        await c.WaitFor(() => swipe.IsLoaded && swipe.Width > 0, "the swipe view");
        await c.Settle(300);
        swipe.Open(OpenSwipeItem.RightItems, animated: false);
        await c.Settle(500);
        WNote("W33.1", $"Open(RightItems): content offset {ItemsPlatform.ContentOffsetX(swipe):0.#}");
        swipe.Close(animated: false);
        await c.Settle(300);
        foreach (var dx in new[] { -60.0, -120, -200, -300 })
        {
            await ItemsPlatform.Swipe(swipe, dx);
            await c.Settle(600);
            WNote("W33.2", $"reveal side, touch swipe {dx}: offset {ItemsPlatform.ContentOffsetX(swipe):0.#}, invoked [{string.Join(",", invoked)}]");
            swipe.Close(animated: false);
            await c.Settle(400);
        }
        foreach (var dx in new[] { 60.0, 120, 160, 200, 260, 320 })
        {
            invoked.Clear();
            await ItemsPlatform.Swipe(swipe, dx);
            await c.Settle(800);
            WNote("W33.3", $"execute side, touch swipe +{dx}: offset {ItemsPlatform.ContentOffsetX(swipe):0.#}, invoked [{string.Join(",", invoked)}]");
            swipe.Close(animated: false);
            await c.Settle(400);
        }
        Check(true, "logged");
    }

    // B118-B120's sequences traced through Reactor (both registries): the overlapping off-window writes, a user's tap after
    // them, and entering SelectionMode None; each MAUI SelectionChanged and native ItemsView event with its time, whether
    // it came inside Reactor's write (the log's own in-write flag is the app callback's turn), and Reactor's reports.
    private static async Task WinListSelectionTrace(FixtureContext c)
    {
        foreach (var (name, create) in Renderers)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var events = new List<string>();
            var log = new ListSelectionLog([]);
            void Trace(MauiCollectionView list)
            {
                list.SelectionChanged += (_, e) => events.Add($"{clock.ElapsedMilliseconds}ms MAUI SelectionChanged [{string.Join("+", e.CurrentSelection.OfType<ItemBox>().Select(b => b.Key))}] prev [{string.Join("+", e.PreviousSelection.OfType<ItemBox>().Select(b => b.Key))}]");
                list.HandlerChanged += (_, _) =>
                {
                    if (list.Handler?.PlatformView is W.DependencyObject root
                        && (root as WC.ItemsView ?? WinUITree.Walk(root).OfType<WC.ItemsView>().FirstOrDefault()) is { } native)
                        native.SelectionChanged += (_, _) => events.Add($"{clock.ElapsedMilliseconds}ms native SelectionChanged [{ItemsPlatform.NativeSelection(list)}]");
                };
            }
            string Reports() => string.Join(";", log.Reports.Select(r => $"'{r}'"));

            // 1. Off-window a, then b once in the window (OverlappingSelection_Programmatic).
            var detached = OffWindow(c, create());
            detached.Root.Render(SelectableList(Letters, SelectionMode.Single, "a", log, null));
            var list = detached.List()!;
            Trace(list);
            events.Add($"{clock.ElapsedMilliseconds}ms rendered a off-window (handler {(list.Handler is null ? "none" : "set")})");
            c.ShowNative(detached.Holder);
            detached.Root.Render(SelectableList(Letters, SelectionMode.Single, "b", log, null));
            events.Add($"{clock.ElapsedMilliseconds}ms rendered b in the window");
            await c.WaitFor(() => list.IsLoaded, "the list to load");
            await c.Settle(800);
            WNote("W34.1", $"[{name}] off-window a, then b: reports [{Reports()}], native [{ItemsPlatform.NativeSelection(list)}]; [{string.Join("; ", events)}]");
            detached.Root.Unmount();

            // 2. The user's tap on b after an off-window a (OverlappingSelection_User).
            events.Clear();
            log.Reports.Clear();
            clock.Restart();
            detached = OffWindow(c, create());
            string? selected = "a";
            void Render() => detached.Root.Render(SelectableList(Letters, SelectionMode.Single, selected, log, k => { selected = k; Render(); }));
            Render();
            list = detached.List()!;
            Trace(list);
            c.ShowNative(detached.Holder);
            await c.WaitFor(() => list.Handler?.PlatformView is not null, "the list's platform view");
            await c.WaitFor(() => ItemsPlatform.TapItem(list, 1), "the cell to be realized for the tap");
            events.Add($"{clock.ElapsedMilliseconds}ms tapped b");
            await c.Settle(800);
            WNote("W34.2", $"[{name}] user tap b after off-window a: reports [{Reports()}], native [{ItemsPlatform.NativeSelection(list)}]; [{string.Join("; ", events)}]");
            detached.Root.Unmount();

            // 3. b selected and loaded, then SelectionMode None (CollectionView_EnterNone).
            events.Clear();
            log.Reports.Clear();
            clock.Restart();
            detached = OffWindow(c, create());
            detached.Root.Render(SelectableList(Letters, SelectionMode.Single, "b", log, null));
            list = detached.List()!;
            Trace(list);
            c.ShowNative(detached.Holder);
            await c.WaitFor(() => list.IsLoaded && ItemsPlatform.NativeSelection(list) == "0:1", "b on the platform");
            await c.Settle(300);
            events.Add($"{clock.ElapsedMilliseconds}ms rendering None");
            detached.Root.Render(SelectableList(Letters, SelectionMode.None, "b", log, null));
            await c.Settle(800);
            WNote("W34.3", $"[{name}] Single b to None: reports [{Reports()}], native [{ItemsPlatform.NativeSelection(list)}]; [{string.Join("; ", events)}]");
            detached.Root.Unmount();
            c.ShowNative(new CLabel { Text = "between" });
            await c.Settle(200);
        }
        Check(true, "logged");
    }

    // Shell_FlyoutBehaviors_DeclaredOpen (Locked → Flyout, declared open): plain MAUI's FlyoutIsPresented writes after each
    // behavior change, with the time since the change, the writing MAUI frames, and the native NavigationView's pane events
    // and display mode, to place the platform's write (synchronous in the mapper, a later pane event, or a layout pass).
    private static async Task WinFlyoutBehaviorPresentation(FixtureContext c)
    {
        var header = new CLabel { Text = "header" };
        var shell = new Microsoft.Maui.Controls.Shell
        {
            FlyoutHeader = header,
            FlyoutBehavior = FlyoutBehavior.Flyout,
            Items = { new FlyoutItem { Title = "one", Items = { new ShellContent { Content = new ContentPage { Content = new CLabel { Text = "one" } } } } } },
        };
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var events = new List<string>();
        static string Frames() => string.Join(" < ", new System.Diagnostics.StackTrace().GetFrames()
            .Select(f => f.GetMethod()).Where(m => m?.DeclaringType?.Namespace?.StartsWith("Microsoft.Maui", StringComparison.Ordinal) == true)
            .Take(6).Select(m => $"{m!.DeclaringType!.Name}.{m.Name}"));
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == Microsoft.Maui.Controls.Shell.FlyoutIsPresentedProperty.PropertyName)
                events.Add($"+{clock.ElapsedMilliseconds}ms presented {shell.FlyoutIsPresented} [{Frames()}]");
        };
        c.Pages.Set(shell);
        await c.WaitFor(() => shell.CurrentPage is { IsLoaded: true }, "the shell");
        await c.Settle(400);
        var nav = WinUITree.Walk((W.DependencyObject)shell.Handler!.PlatformView!).OfType<WC.NavigationView>().FirstOrDefault();
        if (nav is not null)
        {
            nav.PaneOpened += (_, _) => events.Add($"+{clock.ElapsedMilliseconds}ms native PaneOpened");
            nav.PaneClosed += (_, _) => events.Add($"+{clock.ElapsedMilliseconds}ms native PaneClosed [{Frames()}]");
            nav.PaneClosing += (_, _) => events.Add($"+{clock.ElapsedMilliseconds}ms native PaneClosing");
            nav.RegisterPropertyChangedCallback(WC.NavigationView.PaneDisplayModeProperty, (_, _) => events.Add($"+{clock.ElapsedMilliseconds}ms native mode {nav.PaneDisplayMode}"));
            nav.RegisterPropertyChangedCallback(WC.NavigationView.IsPaneOpenProperty, (_, _) => events.Add($"+{clock.ElapsedMilliseconds}ms native IsPaneOpen {nav.IsPaneOpen} [{Frames()}]"));
            nav.LayoutUpdated += (_, _) => { if (events.Count < 200 && events.LastOrDefault()?.Contains("layout") != true) events.Add($"+{clock.ElapsedMilliseconds}ms layout"); };
        }
        WNote("W35.0", $"native {(nav is null ? "none" : $"{nav.GetType().Name} mode {nav.PaneDisplayMode} open {nav.IsPaneOpen}")}");
        (FlyoutBehavior Behavior, bool? Presented)[] steps =
        [
            (FlyoutBehavior.Locked, null), (FlyoutBehavior.Flyout, true), (FlyoutBehavior.Disabled, null), (FlyoutBehavior.Flyout, true),
            (FlyoutBehavior.Locked, null), (FlyoutBehavior.Flyout, null),
        ];
        foreach (var (behavior, presented) in steps)
        {
            events.Clear();
            clock.Restart();
            var before = $"presented {shell.FlyoutIsPresented}";
            shell.FlyoutBehavior = behavior;
            // Declared open written in the same turn as the change, as Reactor's policy does at the end of its render.
            if (presented is { } p) shell.FlyoutIsPresented = p;
            events.Add($"+{clock.ElapsedMilliseconds}ms change returned (presented {shell.FlyoutIsPresented})");
            await c.Settle(900);
            WNote("W35.1", $"{before} → {behavior}{(presented is { } q ? $" + presented {q}" : "")}: now presented {shell.FlyoutIsPresented}, shown {ShellFlyoutShown(shell, header)}, native {(nav is null ? "-" : $"{nav.PaneDisplayMode}/{nav.IsPaneOpen}")}; [{string.Join("; ", events)}]");
        }
        Check(true, "logged");
    }

    // Animation_ReducedMotion and Theme_SystemAppearance skipped on CI: the in-process toggles (SPI_SETCLIENTAREAANIMATION;
    // AppsUseLightTheme with the ImmersiveColorSet broadcast) weren't seen. Each layer after each toggle, for 3 s: what the
    // system holds, a fresh UISettings, a UISettings event subscribed here, and what MAUI reads (its ticker's SystemEnabled;
    // Application.RequestedTheme, the window content's ActualTheme).
    private static async Task WinSystemToggles(FixtureContext c)
    {
        var label = await AnimNativeSubject(c);
        using var probe = AnimProbe(c, label);
        var app = Application.Current!;
        var content = (c.Window.Handler!.PlatformView as W.Window)?.Content as W.FrameworkElement;
        var settings = new global::Windows.UI.ViewManagement.UISettings();
        var events = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            settings.AnimationsEnabledChanged += (_, _) => events.Add($"+{clock.ElapsedMilliseconds}ms AnimationsEnabledChanged");
        settings.ColorValuesChanged += (_, _) => events.Add($"+{clock.ElapsedMilliseconds}ms ColorValuesChanged");
        app.RequestedThemeChanged += (_, e) => events.Add($"+{clock.ElapsedMilliseconds}ms MAUI RequestedThemeChanged {e.RequestedTheme}");
        string Motion() => $"SPI {WinNative.ClientAreaAnimation()}, UISettings {(new global::Windows.UI.ViewManagement.UISettings().AnimationsEnabled)}, MAUI ticker {probe.Ticker.SystemEnabled}";
        string Theme() => $"registry {WinNative.AppsUseLightTheme()}, UISettings background {(new global::Windows.UI.ViewManagement.UISettings().GetColorValue(global::Windows.UI.ViewManagement.UIColorType.Background))}, MAUI {app.RequestedTheme}, WinUI app {W.Application.Current.RequestedTheme}, content {content?.ActualTheme}";
        async Task Watch(string id, string what, Func<string> read)
        {
            events.Clear();
            clock.Restart();
            var samples = new List<string> { $"+0ms {read()}" };
            for (var i = 0; i < 6; i++)
            {
                await Task.Delay(500);
                samples.Add($"+{clock.ElapsedMilliseconds}ms {read()}");
            }
            WNote(id, $"{what}: [{string.Join("; ", samples)}]; events [{string.Join("; ", events)}]");
        }
        try
        {
            WNote("W36.0", $"start: motion {Motion()}; theme {Theme()}");
            WNote("W36.1a", $"SPI off returned {WinNative.SetClientAreaAnimation(false)}");
            await Watch("W36.1", "motion off", Motion);
            WNote("W36.2a", $"SPI on returned {WinNative.SetClientAreaAnimation(true)}");
            await Watch("W36.2", "motion on", Motion);
            var light = WinNative.AppsUseLightTheme() != 0;
            app.UserAppTheme = AppTheme.Unspecified;
            WinNative.SetAppsUseLightTheme(!light);
            await Watch("W36.3", $"apps theme to {(light ? "dark" : "light")}", Theme);
            WinNative.RestoreAppsUseLightTheme();
            await Watch("W36.4", "apps theme restored", Theme);
        }
        finally
        {
            WinNative.RestoreClientAreaAnimation();
            WinNative.RestoreAppsUseLightTheme();
        }
        Check(true, "logged");
    }

    // Geometry_Modifiers' clip (left half kept) read red on both halves through Reactor. Plain MAUI, the same label in a
    // white 200x80 grid with a RectangleGeometry(0, 0, 50, 60) clip: at mount and set after mount; the screen's pixels at
    // x 25 and 75, and what MAUI built (the container view, the visual's clip).
    private static async Task WinClip(FixtureContext c)
    {
        foreach (var atMount in new[] { true, false })
        {
            var label = new CLabel { Text = "c", BackgroundColor = Colors.Red, WidthRequest = 100, HeightRequest = 60, HorizontalOptions = LayoutOptions.Start };
            if (atMount) label.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry(new Rect(0, 0, 50, 60));
            var grid = new Grid { WidthRequest = 200, HeightRequest = 80, BackgroundColor = Colors.White, HorizontalOptions = LayoutOptions.Start, Children = { label } };
            c.ShowNative(new VerticalStackLayout { Padding = new Thickness(20), BackgroundColor = Colors.White, Children = { grid } });
            await c.WaitFor(() => label.Handler?.PlatformView is not null && label.Width > 0, "the label");
            await c.Settle(400);
            if (!atMount)
            {
                label.Clip = new Microsoft.Maui.Controls.Shapes.RectangleGeometry(new Rect(0, 0, 50, 60));
                await c.Settle(400);
            }
            var shot = await Snapshot.CaptureScreenAsync(grid);
            var handler = (IViewHandler)label.Handler!;
            // MAUI's WrapperView clips its child's visual (a Win2D path geometry, WrapperView.UpdateClip).
            var child = handler.PlatformView as W.UIElement;
            var visual = child is null ? null : Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(child);
            WNote("W37.1", $"clip {(atMount ? "at mount" : "after mount")}: x25 {shot.At(25 / 200.0, 30 / 80.0)}, x75 {shot.At(75 / 200.0, 30 / 80.0)}; container {handler.ContainerView?.GetType().Name ?? "none"}, child visual clip {visual?.Clip?.GetType().Name ?? "none"}");
        }
        // Both the clip and a font image go through Win2D's shared device.
        string device;
        try
        {
            var shared = Microsoft.Graphics.Canvas.CanvasDevice.GetSharedDevice();
            device = $"ok (lost {shared.IsDeviceLost(0)}, max bitmap {shared.MaximumBitmapSizeInPixels})";
        }
        catch (Exception ex)
        {
            device = $"threw {ex.GetType().Name}: {ex.Message}";
        }
        WNote("W37.2", $"Win2D CanvasDevice.GetSharedDevice: {device}");
        Check(true, "logged");
    }

    // CollectionView_OverlappingSelection_User on Windows lost the user's B (native back to A, nothing reported). Plain
    // MAUI, the same order: a list given SelectedItem A before it is in the window, shown, and B selected natively as soon
    // as its cell is realized; then the same with B selected once A shows natively. MAUI's events and the end state.
    private static async Task WinListSelectionBeforeLoad(FixtureContext c)
    {
        foreach (var waitForA in new[] { false, true })
        {
            var items = new List<string> { "a", "b", "c" };
            var list = new MauiCollectionView { ItemsSource = items, SelectionMode = SelectionMode.Single, HeightRequest = 300,
                ItemTemplate = new DataTemplate(() => { var l = new CLabel(); l.SetBinding(CLabel.TextProperty, "."); return l; }) };
            var holder = new ContentView { HeightRequest = 400 };
            _ = Microsoft.Maui.Platform.ElementExtensions.ToPlatform(holder, c.Window.Handler!.MauiContext!);
            holder.Content = list;
            list.SelectedItem = "a";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var events = new List<string>();
            list.SelectionChanged += (_, e) => events.Add($"+{clock.ElapsedMilliseconds}ms MAUI [{string.Join("+", e.CurrentSelection)}] prev [{string.Join("+", e.PreviousSelection)}]");
            c.ShowNative(holder);
            await c.WaitFor(() => list.Handler?.PlatformView is not null, "the platform view");
            if (waitForA) await c.WaitFor(() => ItemsPlatform.NativeSelection(list) == "0:0", "A natively");
            var nativeAtTap = ItemsPlatform.NativeSelection(list);
            await c.WaitFor(() => ItemsPlatform.TapItem(list, 1), "the cell for the tap");
            events.Add($"+{clock.ElapsedMilliseconds}ms tapped b (native before [{nativeAtTap}], loaded {list.IsLoaded})");
            await c.Settle(800);
            WNote("W38.1", $"{(waitForA ? "after A showed" : "at once")}: virtual {list.SelectedItem ?? "-"}, native [{ItemsPlatform.NativeSelection(list)}]; [{string.Join("; ", events)}]");
        }
        Check(true, "logged");
    }

    // ProgressBar_Platform [direct]: the direct bar laid out 200x0 (its native desired 0 high) where the Controls bar is
    // laid out. Both registries' bars and a plain MAUI one in a stack: each native's template, style, desired size (its own
    // and a fresh infinite measure), min height, and the view's frame, desired size and height requests.
    private static async Task WinProgressBarHeight(FixtureContext c)
    {
        string Describe(string name, IView view)
        {
            var native = view.Handler?.PlatformView as WC.ProgressBar;
            if (native is null) return $"{name}: no native";
            var templated = W.Media.VisualTreeHelper.GetChildrenCount(native);
            var before = native.DesiredSize;
            native.Measure(new global::Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            var requests = view is VisualElement ve ? $", requests {ve.WidthRequest}x{ve.HeightRequest} min {ve.MinimumHeightRequest}" : $", view min {view.MinimumHeight} max {view.MaximumHeight} height {view.Height}";
            return $"{name}: template children {templated}, style {(native.Style is null ? "none" : "set")}, desired {before.Width}x{before.Height} -> infinite {native.DesiredSize.Width}x{native.DesiredSize.Height}, " +
                $"min height {native.MinHeight}, actual {native.ActualWidth}x{native.ActualHeight}; view frame {view.Frame}, desired {view.DesiredSize}{requests}";
        }
        foreach (var (name, create) in Renderers)
        {
            c.Show(VStack(12, ProgressBar(0.4).AutomationId("pb").Width(200), Label("after").AutomationId("after")).Padding(20), create());
            var bar = await Loaded<IView>(c, "pb");
            await c.Settle(600);
            WNote("W39.1", Describe($"[{name}] {bar.GetType().Name}", bar));
            c.Unmount();
            await c.Settle(200);
        }
        var plain = new Microsoft.Maui.Controls.ProgressBar { Progress = 0.4, WidthRequest = 200 };
        c.ShowNative(new VerticalStackLayout { Padding = new Thickness(20), Children = { plain, new CLabel { Text = "after" } } });
        await c.WaitFor(() => plain.Handler?.PlatformView is not null && plain.IsLoaded, "the plain bar");
        await c.Settle(600);
        WNote("W39.2", Describe("plain MAUI", plain));
        Check(true, "logged");
    }
    // W40: which removal shape leaves a view uncollected on Windows (Transition_TornDown's Reactor views aren't collected
    // where a plain label removed from its layout is). Each case reports the MAUI view, its handler and its native.
    private sealed record WinWeak(WeakReference View, WeakReference? Handler, WeakReference? Native, string State);

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WinWeak WinWeakOf(IView view, string state) => new(new WeakReference(view),
        view.Handler is { } h ? new WeakReference(h) : null, view.Handler?.PlatformView is { } n ? new WeakReference(n) : null, state);

    private static async Task<string> WinCollected(Func<Task<WinWeak>> make)
    {
        var weak = await make();
        var round = 0;
        for (; round < 25 && weak.View.IsAlive; round++)
        {
            await Task.Delay(200);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
        string Alive(WeakReference? r) => r is null ? "-" : r.IsAlive ? "alive" : "collected";
        return $"view {Alive(weak.View)} (round {round}), handler {Alive(weak.Handler)}, native {Alive(weak.Native)}; at removal {weak.State}";
    }

    private static string WinState(IView v) => $"handler {(v.Handler is null ? "disconnected" : "connected")}, loaded {(v as VisualElement)?.IsLoaded}";

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<WinWeak> WinPlain(FixtureContext c, string shape)
    {
        var label = new CLabel { Text = "plain" };
        var layout = new VerticalStackLayout { Padding = new Thickness(30) };
        layout.Add(label);
        c.ShowNative(layout);
        await c.WaitFor(() => label.Handler?.PlatformView is not null && label.Width > 0, "the plain label");
        await c.Settle(300);
        if (shape == "remove-from-layout") layout.Remove(label);
        else c.ShowNative(new CLabel { Text = "between" });
        await Task.Delay(800);
        if (shape == "replace-content+disconnect") label.Handler?.DisconnectHandler();
        await Task.Delay(200);
        var weak = WinWeakOf(label, WinState(label));
        c.ShowNative(new CLabel { Text = "after" });
        return weak;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<WinWeak> WinReactor(FixtureContext c, Microsoft.UI.Reactor.Hosting.ElementHandlerRegistry registry, string shape)
    {
        var show = true;
        Element Tree() => VStack(show ? Label("subject").AutomationId("ret-subject") : null, Label("anchor").AutomationId("ret-anchor")).Padding(30);
        c.Show(Tree(), registry);
        var subject = await Loaded<IView>(c, "ret-subject");
        await c.Settle(300);
        if (shape == "child-removed")
        {
            show = false;
            c.Render(Tree());
            await c.Drain();
        }
        else c.Unmount();
        await Task.Delay(1000);
        var weak = WinWeakOf(subject, WinState(subject));
        if (shape == "child-removed") c.Unmount();
        c.ShowNative(new CLabel { Text = "after" });
        return weak;
    }

    private static async Task WinRetention(FixtureContext c)
    {
        foreach (var shape in new[] { "remove-from-layout", "replace-content", "replace-content+disconnect" })
            WNote("W40.1", $"plain MAUI label, {shape}: {await WinCollected(() => WinPlain(c, shape))}");
        foreach (var (name, create) in Renderers)
            foreach (var shape in new[] { "child-removed", "root-unmounted" })
                WNote("W40.2", $"[{name}] Reactor label, {shape}: {await WinCollected(() => WinReactor(c, create(), shape))}");
        Check(true, "logged");
    }
    // W41: Theme_Eligibility's COMException (0x800F1000 in WrapperView.set_Child, from MAUI's SetupContainer for a
    // themed gradient): where the label's native sits when MAUI wraps it, through Reactor (direct registry, as the
    // fixture) and plain MAUI with the same background writes.
    private static string WinNativePlace(IView view)
    {
        if (view.Handler is not IViewHandler h) return "no handler";
        var native = h.PlatformView as W.FrameworkElement;
        var visual = native is null ? null : W.Media.VisualTreeHelper.GetParent(native);
        return $"native {native?.GetType().Name}, logical parent {native?.Parent?.GetType().Name ?? "none"}, visual parent {visual?.GetType().Name ?? "none"}, " +
            $"container {h.ContainerView?.GetType().Name ?? "none"}" +
            (native?.Parent is WC.Panel p ? $", index in parent {p.Children.IndexOf(native)}" : "") +
            (h.ContainerView is W.FrameworkElement cv ? $", container parent {cv.Parent?.GetType().Name ?? "none"}" : "");
    }

    private static async Task WinThemedContainer(FixtureContext c)
    {
        var app = Application.Current!;
        var original = app.UserAppTheme;
        var gradient = new LinearGradientBrush([new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1)]);
        try
        {
            foreach (var (name, styled) in new[] { ("direct, styles", true), ("direct", false), ("direct, styles, again", true), ("direct, again", false) })
            {
                app.UserAppTheme = AppTheme.Light;
                await c.Settle(300);
                c.UnhandledErrors.Clear();
                Element body = VStack(4, Label("themed").Background(AppThemeValue.Of<Brush>(null!, gradient)).AutomationId("w41"), Button("late", () => { }).AutomationId("w41-late"));
                c.Show(styled ? WithStyles(ElementStyles.Empty, body) : body, Microsoft.UI.Reactor.Maui.Direct.DirectHandlers.CreateRegistry());
                var label = await Loaded<IView>(c, "w41");
                string Texts()
                {
                    var content = (c.Window.Handler?.PlatformView as W.Window)?.Content;
                    var blocks = content is null ? [] : WinUITree.Walk(content).OfType<WC.TextBlock>().Where(t => t.Text == "themed").ToList();
                    var mine = label.Handler?.PlatformView;
                    var stack = c.TryFind<IView>(v => v is Microsoft.UI.Reactor.Maui.Direct.DirectLayout);
                    return $"'themed' blocks in the window {blocks.Count} (the label's {(blocks.Any(b => ReferenceEquals(b, mine)) ? "among them" : "not among them")}), " +
                        $"handler {label.Handler?.GetHashCode()}, same MauiContext as the stack {ReferenceEquals(label.Handler?.MauiContext, stack?.Handler?.MauiContext)}";
                }
                var trace = new List<string> { $"mounted {label.GetType().Name}: {WinNativePlace(label)}; {Texts()}" };
                await c.Settle(300);
                trace.Add($"settled: {WinNativePlace(label)}; {Texts()}");
                Microsoft.Maui.Controls.PropertyChangingEventHandler changing = (_, e) => { if (e.PropertyName == "Background") trace.Add($"Background writing: {WinNativePlace(label)}"); };
                global::System.ComponentModel.PropertyChangedEventHandler changed = (_, e) => { if (e.PropertyName == "Background") trace.Add($"Background written ({(label as VisualElement)?.Background?.GetType().Name ?? "null"}): {WinNativePlace(label)}"); };
                if (label is BindableObject b) { b.PropertyChanging += changing; b.PropertyChanged += changed; }
                foreach (var theme in new[] { AppTheme.Dark, AppTheme.Light, AppTheme.Dark })
                {
                    app.UserAppTheme = theme;
                    await c.Settle(400);
                    trace.Add($"after {theme}: {WinNativePlace(label)}; errors {c.UnhandledErrors.Count}");
                }
                if (label is BindableObject b2) { b2.PropertyChanging -= changing; b2.PropertyChanged -= changed; }
                WNote("W41.1", $"[{name}] " + string.Join(" | ", trace) + (c.UnhandledErrors.Count > 0 ? " | first error: " + c.UnhandledErrors[0].ToString().Replace("\r", "").Replace("\n", " ⏎ ") : ""));
                c.Unmount();
                await c.Settle(200);
            }
            app.UserAppTheme = AppTheme.Light;
            await c.Settle(300);
            var plain = new CLabel { Text = "themed" };
            c.ShowNative(new VerticalStackLayout { Spacing = 4, Children = { plain, new Microsoft.Maui.Controls.Button { Text = "late" } } });
            await c.WaitFor(() => plain.Handler?.PlatformView is not null && plain.IsLoaded, "the plain label");
            var plainTrace = new List<string> { $"mounted: {WinNativePlace(plain)}" };
            var errors = new List<string>();
            foreach (var (theme, brush) in new[] { (AppTheme.Dark, (Brush?)gradient), (AppTheme.Light, null), (AppTheme.Dark, gradient) })
            {
                app.UserAppTheme = theme;
                try { plain.Background = brush; } catch (Exception e) { errors.Add(e.GetType().Name + " " + e.Message); }
                await c.Settle(400);
                plainTrace.Add($"after {theme}: {WinNativePlace(plain)}");
            }
            WNote("W41.2", "plain MAUI, background written in the theme change's turn: " + string.Join(" | ", plainTrace) + $"; errors [{string.Join("; ", errors)}]");
            Check(true, "logged");
        }
        finally
        {
            app.UserAppTheme = original;
            c.Unmount();
            await c.Settle(300);
        }
    }
    // W42: where XAML's coordinates put an element under a right-to-left Shell, against where the screen shows its ink:
    // TransformToVisual(null) and TransformToVisual(the window's content), the content's direction, and the ink's columns
    // across the whole window at the label's row.
    private static async Task WinRtlCoordinates(FixtureContext c)
    {
        foreach (var rtl in new[] { false, true })
        {
            var shell = Shell(null, null, TabBar(
                ShellTab("a", "Alpha", Page("Alpha", VStack(Label("alpha text").FontSize(20).TextColor(Colors.Black).BackgroundColor(Colors.White).Width(300)
                    .HorizontalOptions(LayoutOptions.Start).AutomationId("w42")).Padding(20)))));
            c.Show(rtl ? shell.FlowDirection(FlowDirection.RightToLeft) : shell);
            var label = await Loaded<IView>(c, "w42");
            await c.Settle(800);
            var native = (W.FrameworkElement)label.Handler!.PlatformView!;
            var outer = (label.Handler as IViewHandler)?.ContainerView as W.FrameworkElement ?? native;
            var content = (W.FrameworkElement)native.XamlRoot!.Content;
            static string Box(global::Windows.Foundation.Rect r) => $"{r.X:0}..{r.X + r.Width:0} x {r.Y:0}..{r.Y + r.Height:0}";
            var toNull = WinUITree.Bounds(outer);
            var toContent = WinUITree.Bounds(outer, content);
            var raw = outer.TransformToVisual(null).TransformPoint(default);
            var chain = new List<string>();
            for (W.DependencyObject? node = outer; node is not null; node = W.Media.VisualTreeHelper.GetParent(node))
                if (node is W.FrameworkElement fe && fe.FlowDirection == W.FlowDirection.RightToLeft && (W.Media.VisualTreeHelper.GetParent(node) is not W.FrameworkElement p || p.FlowDirection != W.FlowDirection.RightToLeft))
                    chain.Add(fe.GetType().Name);
            // The ink across the window's width at the label's vertical centre (physical, from the screen), the window in front.
            var hwnd = WinInput.WindowOf(native);
            if (WinNative.GetForegroundWindow() != hwnd) WinNative.SetForegroundWindow(hwnd);
            await c.Settle(400);
            var front = WinNative.GetForegroundWindow() == hwnd;
            var rootView = WinUITree.Walk(content).OfType<W.FrameworkElement>().FirstOrDefault(e => e.GetType().Name == "WindowRootView");
            var scale = native.XamlRoot.RasterizationScale;
            var y = toNull.Y + toNull.Height / 2;
            var origin = new WinNative.POINT { X = 0, Y = (int)Math.Round(y * scale) };
            WinNative.ClientToScreen(hwnd, ref origin);
            var width = (int)Math.Round(content.ActualWidth * scale);
            var px = WinNative.CaptureScreen(origin.X, origin.Y, width, 1);
            var dark = Enumerable.Range(0, width).Where(i => px[i * 4] + px[i * 4 + 1] + px[i * 4 + 2] < 200).ToList();
            var ink = dark.Count == 0 ? "none" : $"{dark.Min() / scale:0}..{dark.Max() / scale:0}";
            // The whole client area, for looking at.
            var full = new WinNative.POINT();
            WinNative.ClientToScreen(hwnd, ref full);
            var fullHeight = (int)Math.Round(content.ActualHeight * scale);
            var bgra = WinNative.CaptureScreen(full.X, full.Y, width, fullHeight);
            var rgba = new byte[bgra.Length];
            for (var i = 0; i < width * fullHeight; i++) { rgba[i * 4] = bgra[i * 4 + 2]; rgba[i * 4 + 1] = bgra[i * 4 + 1]; rgba[i * 4 + 2] = bgra[i * 4]; rgba[i * 4 + 3] = 255; }
            Snapshot.FromRgba(rgba, width, fullHeight, "client").SaveForInspection($"w42-{(rtl ? "rtl" : "ltr")}-client");
            WNote("W42.1", $"[{(rtl ? "RTL" : "LTR")}] window in front {front}; content {content.GetType().Name} {content.FlowDirection} width {content.ActualWidth:0}, root view width {rootView?.ActualWidth:0} at {(rootView is null ? "-" : Box(WinUITree.Bounds(rootView)))}; RTL roots [{string.Join(", ", chain)}]; " +
                $"outer {outer.GetType().Name}: to null {Box(toNull)} (origin {raw.X:0},{raw.Y:0}), to content {Box(toContent)}; text block {Box(WinUITree.Bounds(native))}; ink on screen {ink}");
            c.Unmount();
            await c.Settle(300);
        }
        // W42.2: plain MAUI's TranslationX under an explicit RTL layout: which way the presented box moves.
        foreach (var rtl in new[] { false, true })
        {
            var box = new BoxView { Color = Colors.Red, WidthRequest = 80, HeightRequest = 40, HorizontalOptions = LayoutOptions.Start };
            var stack = new VerticalStackLayout { Padding = new Thickness(20), Children = { box }, FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
            c.ShowNative(stack);
            await c.WaitFor(() => box.Handler?.PlatformView is W.FrameworkElement { ActualWidth: > 0 }, "the plain box");
            await c.Settle(300);
            var native = (W.FrameworkElement)box.Handler!.PlatformView!;
            var before = WinUITree.Bounds(native);
            box.TranslationX = 30;
            await c.Settle(300);
            var after = WinUITree.Bounds(native);
            box.Rotation = 30;
            await c.Settle(300);
            var transform = native.TransformToVisual(null);
            var corner = transform.TransformPoint(new global::Windows.Foundation.Point(native.ActualWidth, 0));
            WNote("W42.2", $"plain MAUI [{(rtl ? "RTL" : "LTR")}]: TranslationX 30 moves the presented centre {after.X + after.Width / 2 - (before.X + before.Width / 2):0.#}; " +
                $"render transform {native.RenderTransform?.GetType().Name}; with Rotation 30 the local top-right corner presents at {corner.X:0},{corner.Y:0}");
        }
        Check(true, "logged");
    }
    // W43: Transition_TornDown's Reactor views aren't collected after earlier fixtures with real input (bisection: the
    // indicator click, the collection and swipe fixtures, the ghost fixtures), and are alone (W40). Which preceding act
    // leaves them alive, and which of the view, its native and its root stay alive.
    private sealed record WinHeld(WeakReference View, WeakReference Native, WeakReference Root, string State);

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<WinHeld> WinReactorHeld(FixtureContext c, Microsoft.UI.Reactor.Hosting.ElementHandlerRegistry registry)
    {
        c.Show(VStack(Label("subject").AutomationId("held-subject"), Label("anchor")).Padding(30), registry);
        var subject = await Loaded<IView>(c, "held-subject");
        await c.Settle(300);
        var root = c.RootForTests!;
        var held = new WinHeld(new WeakReference(subject), new WeakReference(subject.Handler!.PlatformView), new WeakReference(root), "");
        c.Unmount();
        await Task.Delay(1000);
        c.ShowNative(new CLabel { Text = "after" });
        return held with { State = WinState(subject) };
    }

    private static async Task<string> WinHeldReport(Func<Task<WinHeld>> make)
    {
        var held = await make();
        var round = 0;
        for (; round < 25 && held.View.IsAlive; round++)
        {
            await Task.Delay(200);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
        string Alive(WeakReference r) => r.IsAlive ? "alive" : "collected";
        return $"view {Alive(held.View)} (round {round}), native {Alive(held.Native)}, root {Alive(held.Root)}; at removal {held.State}";
    }

    private static async Task WinRetentionAfterInput(FixtureContext c)
    {
        var (name, create) = Renderers.First();
        WNote("W43.1", $"[{name}] nothing before: {await WinHeldReport(() => WinReactorHeld(c, create()))}");
        // A programmatic focus on a plain entry, no input.
        var entry = new Microsoft.Maui.Controls.Entry { Text = "focus" };
        c.ShowNative(new VerticalStackLayout { Padding = new Thickness(30), Children = { entry } });
        await c.WaitFor(() => entry.IsLoaded, "the plain entry");
        await c.Settle(300);
        entry.Focus();
        await c.Settle(300);
        WNote("W43.2", $"[{name}] after a programmatic focus on a plain entry ({entry.IsFocused}): {await WinHeldReport(() => WinReactorHeld(c, create()))}");
        // A real click on a plain button (no Reactor involved).
        var clicks = 0;
        var button = new Microsoft.Maui.Controls.Button { Text = "click" };
        button.Clicked += (_, _) => clicks++;
        c.ShowNative(new VerticalStackLayout { Padding = new Thickness(30), Children = { button } });
        await c.WaitFor(() => button.Handler?.PlatformView is W.FrameworkElement { ActualWidth: > 0 }, "the plain button");
        await c.Settle(300);
        await WinInput.Click((W.FrameworkElement)button.Handler!.PlatformView!);
        await c.Settle(300);
        WNote("W43.3", $"[{name}] after a real click on a plain button (clicks {clicks}): {await WinHeldReport(() => WinReactorHeld(c, create()))}");
        // The cursor moved away from the window's content, then again.
        var content = (W.FrameworkElement)((W.Window)c.Window.Handler!.PlatformView!).Content;
        await WinInput.Click(content, new Point(content.ActualWidth - 5, content.ActualHeight - 5));
        await c.Settle(300);
        WNote("W43.4", $"[{name}] after a click on the content's empty corner: {await WinHeldReport(() => WinReactorHeld(c, create()))}");
        // The hypothesis: XAML keeps the element under the pointer (the full-size stack, which holds its children) until
        // the pointer moves. A plain MAUI stack, removed whole from the page while the pointer rests over it:
        WNote("W43.5", $"plain MAUI stack removed whole, the pointer over it: {await WinCollected(() => WinPlainWhole(c))}");
        // The pointer moved off the window first:
        WinNative.Send(WinNative.MoveTo(1, 1));
        await c.Settle(300);
        WNote("W43.6", $"[{name}] the pointer moved to the screen's corner (0,0) first: {await WinHeldReport(() => WinReactorHeld(c, create()))}");
        Check(true, "logged");
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<WinWeak> WinPlainWhole(FixtureContext c)
    {
        var label = new CLabel { Text = "plain" };
        var layout = new VerticalStackLayout { Padding = new Thickness(30), Children = { label } };
        c.ShowNative(layout);
        await c.WaitFor(() => label.Handler?.PlatformView is not null && label.Width > 0, "the plain label");
        await c.Settle(300);
        var weak = WinWeakOf(label, "");
        c.ShowNative(new CLabel { Text = "between" });
        await Task.Delay(800);
        return weak with { State = WinState(label) };
    }

    private static async Task WinRetentionAfterLists(FixtureContext c)
    {
        var (name, create) = Renderers.First();
        WNote("W44.1", $"[{name}] nothing before: {await WinHeldReport(() => WinReactorHeld(c, create()))}");
        // A plain MAUI CollectionView shown, then replaced (the bisection's common factor: an items view before).
        var plainList = new MauiCollectionView { ItemsSource = new[] { "a", "b", "c" } };
        c.ShowNative(new VerticalStackLayout { Padding = new Thickness(30), Children = { plainList } });
        await c.WaitFor(() => plainList.Handler?.PlatformView is W.FrameworkElement { ActualHeight: > 0 }, "the plain list");
        await c.Settle(500);
        WNote("W44.2", $"[{name}] after a plain MAUI CollectionView: {await WinHeldReport(() => WinReactorHeld(c, create()))}");
        WNote("W44.3", $"[{name}] the same, once more: {await WinHeldReport(() => WinReactorHeld(c, create()))}");
        // A Reactor CollectionView shown and unmounted.
        c.Show(VStack(CollectionView(new[] { "x", "y", "z" }, s => s, s => Label(s).Height(40)).Height(200).AutomationId("held-list")).Padding(30), create());
        await Loaded<IView>(c, "held-list");
        await c.Settle(500);
        c.Unmount();
        await c.Settle(300);
        WNote("W44.4", $"[{name}] after a Reactor CollectionView: {await WinHeldReport(() => WinReactorHeld(c, create()))}");
        Check(true, "logged");
    }
    // W45: Theme_Eligibility's crash needs the theme switch before the label's native is in its panel (W41: a later
    // switch is fine). The switch in the mount's own turn, and right after the label first has a native; at the
    // background write, whether the text block can be parented (a probe border takes it and gives it back).
    private static string WinProbe(W.FrameworkElement n)
    {
        var border = new WC.Border();
        try
        {
            border.Child = n;
            border.Child = null;
            return "free";
        }
        catch (Exception e)
        {
            return $"held (0x{e.HResult:X8})";
        }
    }

    private static async Task WinThemeAtMount(FixtureContext c)
    {
        var app = Application.Current!;
        var original = app.UserAppTheme;
        var gradient = new LinearGradientBrush([new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1)]);
        try
        {
            foreach (var when in new[] { "the mount's turn", "first native", "first native", "the mount's turn" })
            {
                app.UserAppTheme = AppTheme.Light;
                await c.Settle(300);
                c.UnhandledErrors.Clear();
                var trace = new List<string>();
                c.Show(VStack(4, Label("themed").Background(AppThemeValue.Of<Brush>(null!, gradient)).AutomationId("w45"), Button("late", () => { })),
                    Microsoft.UI.Reactor.Maui.Direct.DirectHandlers.CreateRegistry());
                IView? label = c.TryFind<IView>(v => v.AutomationId == "w45");
                if (when == "first native") label = await Loaded<IView>(c, "w45");
                string Place()
                {
                    if (label?.Handler?.PlatformView is not W.FrameworkElement n) return $"label {(label is null ? "not found" : "has no native")}";
                    var visual = W.Media.VisualTreeHelper.GetParent(n);
                    return $"parent {n.Parent?.GetType().Name ?? "none"}/{visual?.GetType().Name ?? "none"}, loaded {n.IsLoaded}, root {(n.XamlRoot is null ? "none" : "set")}, container {label.Handler is IViewHandler h && h.ContainerView is not null}";
                }
                trace.Add($"at the switch: {Place()}");
                Microsoft.Maui.Controls.PropertyChangingEventHandler changing = (_, e) =>
                {
                    if (e.PropertyName == "Background" && label?.Handler?.PlatformView is W.FrameworkElement n)
                    {
                        // Where the text block is held: the stack's panel, its children, any panel in the window holding it.
                        var stack = c.TryFind<IView>(v => v is Microsoft.UI.Reactor.Maui.Direct.DirectLayout);
                        var panel = stack?.Handler?.PlatformView as WC.Panel;
                        var content = (c.Window.Handler?.PlatformView as W.Window)?.Content;
                        var holders = content is null ? "no content" : string.Join(",", WinUITree.Walk(content).OfType<WC.Panel>().Where(p => p.Children.Contains(n)).Select(p => p.GetType().Name));
                        trace.Add($"background writing: {Place()}, probe {WinProbe(n)}; stack {stack?.GetType().Name ?? "none"} panel {panel?.GetType().Name ?? "none"} " +
                            $"(children {panel?.Children.Count}, holds it {panel?.Children.Contains(n)}, loaded {panel?.IsLoaded}, parent {(panel is null ? "-" : W.Media.VisualTreeHelper.GetParent(panel)?.GetType().Name ?? "none")}); panels in the window holding it [{holders}]");
                    }
                };
                if (label is BindableObject b) b.PropertyChanging += changing;
                app.UserAppTheme = AppTheme.Dark;
                await c.Settle(600);
                if (label is BindableObject b2) b2.PropertyChanging -= changing;
                trace.Add($"after: {Place()}; errors {c.UnhandledErrors.Count}");
                WNote("W45.1", $"[{when}] {string.Join(" | ", trace)}" + (c.UnhandledErrors.Count > 0 ? " | " + c.UnhandledErrors[0].GetType().Name + " " + c.UnhandledErrors[0].Message.Replace("\r", "").Replace("\n", " ") : ""));
                c.Unmount();
                await c.Settle(200);
            }
            // W45.2: plain MAUI, the same timing: a label with a themed background (AppThemeBinding, Light none, Dark the
            // gradient) in a stack shown and the theme switched in the same turn; and a background set directly then.
            foreach (var how in new[] { "theme binding", "direct write" })
            {
                app.UserAppTheme = AppTheme.Light;
                await c.Settle(300);
                var errors = new List<string>();
                var plain = new CLabel { Text = "themed" };
                if (how == "theme binding") plain.SetAppTheme<Brush?>(VisualElement.BackgroundProperty, null, gradient);
                var stack = new VerticalStackLayout { Spacing = 4, Children = { plain, new Microsoft.Maui.Controls.Button { Text = "late" } } };
                c.ShowNative(stack);
                var state = plain.Handler?.PlatformView is W.FrameworkElement n0 ? $"native parent {n0.Parent?.GetType().Name ?? "none"}, loaded {n0.IsLoaded}" : "no native yet";
                try
                {
                    if (how == "theme binding") app.UserAppTheme = AppTheme.Dark;
                    else plain.Background = gradient;
                }
                catch (Exception e)
                {
                    errors.Add($"{e.GetType().Name} 0x{e.HResult:X8} {e.Message.Replace("\r", "").Replace("\n", " ")}");
                }
                await c.Settle(600);
                WNote("W45.2", $"plain MAUI, {how} in the show's turn ({state}): errors [{string.Join("; ", errors)}]; after: " +
                    (plain.Handler?.PlatformView is W.FrameworkElement n1 ? $"parent {n1.Parent?.GetType().Name ?? "none"}, container {(plain.Handler as IViewHandler)?.ContainerView?.GetType().Name ?? "none"}" : "no native"));
            }
            Check(true, "logged");
        }
        finally
        {
            app.UserAppTheme = original;
            c.Unmount();
            await c.Settle(300);
        }
    }
    // W46: what an app launched in a right-to-left language (run with REACTOR_APP_LOCALE=ar) does on Windows: MAUI's
    // reading of the locale, its window's and page's directions, the native root's, and where a plain MAUI stack and
    // Reactor's place their first child.
    private static async Task WinLocaleDirection(FixtureContext c)
    {
        var window = c.Window;
        var native = window.Handler?.PlatformView as W.Window;
        var content = native?.Content as W.FrameworkElement;
        var hwnd = native is null ? 0 : WinRT.Interop.WindowNative.GetWindowHandle(native);
        WNote("W46.1", $"{A11yLocale()}; MAUI window FlowDirection {window.FlowDirection} (effective {((IVisualElementController)window.Page!).EffectiveFlowDirection}); " +
            $"native content {content?.GetType().Name} {content?.FlowDirection}; HWND layout RTL {(WinNative.GetWindowLongPtr(hwnd, -20) & 0x400000) != 0}");
        var first = new BoxView { Color = Colors.Red, WidthRequest = 40, HeightRequest = 30 };
        var stack = new HorizontalStackLayout { WidthRequest = 300, HorizontalOptions = LayoutOptions.Start, Children = { first, new BoxView { Color = Colors.Blue, WidthRequest = 40, HeightRequest = 30 } } };
        c.ShowNative(new VerticalStackLayout { Padding = new Thickness(10), Children = { stack } });
        await c.WaitFor(() => first.Handler?.PlatformView is W.FrameworkElement { ActualWidth: > 0 }, "the plain stack");
        await c.Settle(400);
        var sx = Platform.WindowFrame(stack).X;
        WNote("W46.2", $"plain MAUI: page effective {((IVisualElementController)c.Window.Page!).EffectiveFlowDirection}, stack effective {((IVisualElementController)stack).EffectiveFlowDirection}, " +
            $"native {(stack.Handler?.PlatformView as W.FrameworkElement)?.FlowDirection}; first child at {Platform.WindowFrame(first).X - sx:0} of 300");
        c.Show(VStack(HStack(0, BoxView(Colors.Red).Size(40, 30).AutomationId("w46-first"), BoxView(Colors.Blue).Size(40, 30)).Width(300).HorizontalOptions(LayoutOptions.Start).AutomationId("w46-stack")).Padding(10));
        var rfirst = await Loaded<IView>(c, "w46-first");
        await c.Settle(400);
        var rstack = c.ById<IView>("w46-stack");
        WNote("W46.3", $"Reactor: stack native {(rstack.Handler?.PlatformView as W.FrameworkElement)?.FlowDirection}; first child at {Platform.WindowFrame(rfirst).X - Platform.WindowFrame(rstack).X:0} of 300");
        Check(true, "logged");
    }
#endif
}
