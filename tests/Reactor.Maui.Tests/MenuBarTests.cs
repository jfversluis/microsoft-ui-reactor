using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 906 §7.6, headless: the menu bar (MB2–MB7, C1) and accelerators (AC1, AC2).</summary>
public sealed class MenuBarTests : IDisposable
{
    private sealed class HostPort : InteractionPort
    {
        public string? Failure;
        public int Asks;
        public bool PageShown = true;

        public override bool IsCurrentPage(Page page) => PageShown;

        public Microsoft.Maui.Controls.Window? KeyWindow;

        /// <summary>V3: the app's scenes, by their key window (Apple's port reads these natively).</summary>
        public List<KeyWindow.Candidate>? Scenes;

        /// <summary>Spec 908 WMB7: Windows' rule, each window's latest activation by object.</summary>
        public WindowActivationLog? Activation;

        public override bool InKeyWindow(Page page) => Activation is { } log
            ? page.Window is { } window && ReferenceEquals(log.Owner(AllWindows), window)
            : Scenes is { } scenes
            ? ReferenceEquals(Handlers.KeyWindow.Owner(scenes), page.Window)
            : KeyWindow is null || ReferenceEquals(page.Window, KeyWindow);

        public List<object> AllWindows = [];

        public override bool EnsureMenuBarHost(Page page, out string reason)
        {
            Asks++;
            reason = Failure ?? "";
            return Failure is null;
        }
    }

    private readonly HostPort _port = new();

    public MenuBarTests()
    {
        InteractionPort.Override = _port;
        MenuBars.ResetForTests();
    }

    public void Dispose()
    {
        InteractionPort.Override = null;
        MenuBars.ResetForTests();
    }

    private static (TestHost Host, ContentPage Page) Show(params MenuBarItemData[] menus)
    {
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Page("p", Label("x")).MenuBar(menus));
        return (host, (ContentPage)host.RootView!);
    }

    private static void Render(TestHost host, params MenuBarItemData[] menus) => host.Render(Page("p", Label("x")).MenuBar(menus));

    private static ReactorMenuBarItem Item(ContentPage page, int menu, int item) => (ReactorMenuBarItem)page.MenuBarItems[menu][item];

    [Fact]
    public void Items_AreReactorsOwnCommands_WithFreshTokens_ThatMauisIndexNeverNames()
    {
        var (host, page) = Show(Menu("File", MenuItem("Open"), MenuSeparator(), MenuSubItem("Recent", MenuItem("a.txt"))));
        var open = Item(page, 0, 0);
        Assert.IsType<MenuFlyoutSeparator>(page.MenuBarItems[0][1]);
        var recent = Assert.IsType<MenuFlyoutSubItem>(page.MenuBarItems[0][2]);
        var nested = Assert.IsType<ReactorMenuBarItem>(recent[0]);
        Assert.NotEqual(open.Token, nested.Token);
        // A token is never reused, across 10 000 builds (an index would repeat).
        var seen = new HashSet<string>();
        for (var i = 0; i < 10_000; i++)
        {
            Render(host, Menu("File", MenuItem($"Open {i}")));
            Assert.True(seen.Add(Item(page, 0, 0).Token));
        }
    }

    [Fact]
    public void ARetainedCommandOfAReplacedBuild_RunsNothing_TheCurrentBuildsRuns()
    {
        var runs = new List<string>();
        var (host, page) = Show(Menu("File", MenuItem("A1", () => runs.Add("A1")), MenuItem("B1", () => runs.Add("B1"))));
        var retained = Item(page, 0, 0).Token;
        MenuBars.Dispatch(retained);
        Assert.Equal(["A1"], runs); // positive control
        Render(host, Menu("File", MenuItem("A2", () => runs.Add("A2")), MenuItem("B2", () => runs.Add("B2"))));
        MenuBars.Dispatch(retained);
        Assert.Equal(["A1"], runs); // I18a's alias: never A2
        MenuBars.Dispatch(Item(page, 0, 0).Token);
        Assert.Equal(["A1", "A2"], runs);
        // Navigated away (the page retained, not current): nothing runs; back again, it does.
        _port.PageShown = false;
        MenuBars.Dispatch(Item(page, 0, 0).Token);
        Assert.Equal(["A1", "A2"], runs);
        _port.PageShown = true;
        // The page released (navigated away, unmounted): its build's tokens are gone synchronously.
        var current = Item(page, 0, 1).Token;
        host.Render(Label("gone"));
        MenuBars.Dispatch(current);
        Assert.Equal(["A1", "A2"], runs);
        Assert.Empty(MenuBars.LiveTokens);
    }

    [Fact]
    public void AnEqualRender_WritesNothing_ACallbackOnlyChange_RebindsWithoutAReplacement_AnyOtherChangeReplaces()
    {
        var runs = new List<string>();
        var (host, page) = Show(Menu("File", MenuItem("Open", () => runs.Add("one"))));
        var replacements = MenuBars.Replacements;
        var item = Item(page, 0, 0);
        Render(host, Menu("File", MenuItem("Open", () => runs.Add("two"))));
        Assert.Equal(replacements, MenuBars.Replacements);
        Assert.Same(item, Item(page, 0, 0));
        MenuBars.Dispatch(item.Token);
        Assert.Equal(["two"], runs);
        // Text, structure, accelerators and enabling replace with new objects.
        Render(host, Menu("File", MenuItem("Open…", () => runs.Add("two"))));
        Assert.Equal(replacements + 1, MenuBars.Replacements);
        Assert.NotSame(item, Item(page, 0, 0));
        item = Item(page, 0, 0);
        Render(host, Menu("File", MenuItem("Open…") with { IsEnabled = false }));
        Assert.NotSame(item, Item(page, 0, 0));
        item = Item(page, 0, 0);
        Render(host, Menu("File", MenuItem("Open…") with { KeyboardAccelerators = [Accelerator("O", KeyboardAcceleratorModifiers.Cmd)] }));
        Assert.NotSame(item, Item(page, 0, 0));
        Assert.Equal(replacements + 3, MenuBars.Replacements);
    }

    [Fact]
    public void ADisabledItem_HasNoTarget_AndItsTokenRunsNothing()
    {
        var runs = 0;
        var (host, page) = Show(Menu("File", MenuItem("Open", () => runs++) with { IsEnabled = false }));
        var item = Item(page, 0, 0);
        Assert.True(item.Disabled);
        Assert.False(item.IsEnabled);
        MenuBars.Dispatch(item.Token);
        Assert.Equal(0, runs);
        Render(host, Menu("File", MenuItem("Open", () => runs++)));
        Assert.False(Item(page, 0, 0).Disabled);
        MenuBars.Dispatch(Item(page, 0, 0).Token);
        Assert.Equal(1, runs);
    }

    [Fact]
    public void WithoutTheHost_NoReactorItemIsInstalled_OneDiagnostic_AndTheFailureCounted()
    {
        _port.Failure = "the selector exists already";
        var diagnostics = new List<string>();
        MenuBars.Diagnostic = diagnostics.Add;
        var (host, page) = Show(Menu("File", MenuItem("Open")));
        Assert.Empty(page.MenuBarItems);
        Assert.Equal(1, MenuBars.InstallFailures);
        Assert.Single(diagnostics);
        Render(host, Menu("File", MenuItem("Save")));
        Assert.Empty(page.MenuBarItems);
        Assert.Equal(2, MenuBars.InstallFailures);
        Assert.Single(diagnostics);
        // Positive control: with the host, items install.
        _port.Failure = null;
        Render(host, Menu("File", MenuItem("Close")));
        Assert.IsType<ReactorMenuBarItem>(page.MenuBarItems[0][0]);
    }

    [Fact]
    public void ASceneActivation_RequestsOneRebuild_OnlyWhileAReactorMenuBarIsLive()
    {
        var requests = 0;
        MenuBars.SceneActivated(() => requests++);
        Assert.Equal(0, requests);
        var (host, _) = Show(Menu("File", MenuItem("Open")));
        MenuBars.SceneActivated(() => requests++);
        Assert.Equal(1, requests);
        Render(host);
        MenuBars.SceneActivated(() => requests++);
        Assert.Equal(1, requests);
    }

    [Fact]
    public void ACollidingAccelerator_IsCounted_AndSaidOncePerKey()
    {
        var diagnostics = new List<string>();
        MenuBars.Diagnostic = diagnostics.Add;
        MenuBars.AcceleratorDropped("Bold text", KeyboardAcceleratorModifiers.Cmd, "U", "Underline");
        MenuBars.AcceleratorDropped("Bold text", KeyboardAcceleratorModifiers.Cmd, "U", "Underline");
        Assert.Equal(2, MenuBars.DroppedAccelerators);
        var said = Assert.Single(diagnostics);
        Assert.Contains("Cmd+U", said, StringComparison.Ordinal);
        Assert.Contains("Underline", said, StringComparison.Ordinal);
        // Another key is said too (positive control).
        MenuBars.AcceleratorDropped("Copy all", KeyboardAcceleratorModifiers.Cmd, "C", "Copy");
        Assert.Equal(2, diagnostics.Count);
    }

    [Fact]
    public void Accelerators_PassThroughInOrder_WithMausLiteralModifiers()
    {
        var (_, page) = Show(Menu("File", MenuItem("Add") with
        {
            KeyboardAccelerators = [Accelerator("A", KeyboardAcceleratorModifiers.Cmd | KeyboardAcceleratorModifiers.Shift), Accelerator("A", KeyboardAcceleratorModifiers.Ctrl)],
        }));
        var item = Item(page, 0, 0);
        Assert.Equal([("A", KeyboardAcceleratorModifiers.Cmd | KeyboardAcceleratorModifiers.Shift), ("A", KeyboardAcceleratorModifiers.Ctrl)],
            item.KeyboardAccelerators.Select(a => (a.Key, a.Modifiers)));
    }

    [Fact]
    public void WhileAMenuTracks_TheNewestReplacementWaits_AndIsAppliedOncePostedAfterTheEnd_TheShownBuildStaysLiveUntilThen()
    {
        var runs = new List<string>();
        var (host, page) = Show(Menu("File", MenuItem("A1", () => runs.Add("A1"))));
        var shown = Item(page, 0, 0).Token;
        MenuBars.Tracking = true;
        Render(host, Menu("File", MenuItem("A2", () => runs.Add("A2"))));
        Render(host, Menu("File", MenuItem("A3", () => runs.Add("A3"))));
        Assert.Equal("A1", Item(page, 0, 0).Text);
        var replacements = MenuBars.Replacements;
        // The click AppKit delivers before its end notification.
        MenuBars.Dispatch(shown);
        MenuBars.TrackingEnded();
        // ... and one right after it: the shown build is live until the posted apply.
        MenuBars.Dispatch(shown);
        Assert.Equal(["A1", "A1"], runs);
        host.Scheduler.Drain();
        Assert.Equal("A3", Item(page, 0, 0).Text);
        Assert.Equal(replacements + 1, MenuBars.Replacements);
        MenuBars.Dispatch(shown);
        Assert.Equal(["A1", "A1"], runs); // after the apply: retired
    }

    private static IEnumerable<ReactorMenuBarItem> Items(IEnumerable<IMenuElement> elements)
    {
        foreach (var element in elements)
        {
            if (element is ReactorMenuBarItem item) yield return item;
            else if (element is MenuFlyoutSubItem sub)
                foreach (var nested in Items(sub)) yield return nested;
        }
    }

    private static List<ReactorMenuBarItem> AllItems(ContentPage page) => [.. page.MenuBarItems.SelectMany(m => Items(m))];

    private static MenuBarItemData Structure(string tag, List<string> runs, params string[] names) =>
        Menu("File", [.. names.Take(1).Select(n => (MenuFlyoutItemBase)MenuItem(n, () => runs.Add($"{n} {tag}"))), MenuSeparator(),
            MenuSubItem("More", [.. names.Skip(1).Select(n => (MenuFlyoutItemBase)MenuItem(n, () => runs.Add($"{n} {tag}")))])]);

    [Fact]
    public void ACallbackOnlyChange_RebindsEveryItemThroughSeparatorsAndSubmenus_EachTokenRunsItsOwnItemsNewCallback()
    {
        var runs = new List<string>();
        var (host, page) = Show(Structure("v1", runs, "A", "B", "C"));
        var before = MenuBars.Replacements;
        Render(host, Structure("v2", runs, "A", "B", "C"));
        Assert.Equal(before, MenuBars.Replacements);
        foreach (var item in AllItems(page)) MenuBars.Dispatch(item.Token);
        Assert.Equal(["A v2", "B v2", "C v2"], runs);
    }

    [Fact]
    public void H1_ACallbackOnlyChangeOfAHeldReplacement_UpdatesTheHeld_AndTheShownBuildsTokensKeepTheirOwnRecords()
    {
        var runs = new List<string>();
        var (host, page) = Show(Structure("old", runs, "A", "B", "C"));
        var shown = AllItems(page);
        MenuBars.Tracking = true;
        // A structural change waits for the menu's end ...
        Render(host, Structure("held", runs, "X", "Y", "Z", "W"));
        Assert.True(MenuBars.HasHeld(page));
        // ... then a callback-only change of it (equal to the held structure, not to the shown one).
        Render(host, Structure("newest", runs, "X", "Y", "Z", "W"));
        foreach (var item in shown) MenuBars.Dispatch(item.Token);
        Assert.Equal(["A old", "B old", "C old"], runs);
        runs.Clear();
        MenuBars.TrackingEnded();
        host.Scheduler.Drain();
        foreach (var item in AllItems(page)) MenuBars.Dispatch(item.Token);
        Assert.Equal(["X newest", "Y newest", "Z newest", "W newest"], runs);
    }

    [Fact]
    public void H2_AHeldReplacement_IsDroppedWhenANewerRenderReplacesFirst_AndLeavesNoOrphanTokens()
    {
        var runs = new List<string>();
        var (host, page) = Show(Menu("File", MenuItem("A1", () => runs.Add("A1"))));
        MenuBars.Tracking = true;
        Render(host, Menu("File", MenuItem("B2", () => runs.Add("B2"))));
        MenuBars.TrackingEnded();
        // A newer render before the posted apply runs: it replaces at once.
        Render(host, Menu("File", MenuItem("C3", () => runs.Add("C3"))));
        var replacements = MenuBars.Replacements;
        host.Scheduler.Drain();
        Assert.Equal(replacements, MenuBars.Replacements); // the stale held apply did nothing
        Assert.Equal("C3", Item(page, 0, 0).Text);
        Assert.Equal([Item(page, 0, 0).Token], MenuBars.LiveTokens);
        Assert.False(MenuBars.HasHeld(page));
        // The shown build takes a later callback-only change (no stale hold in the way).
        Render(host, Menu("File", MenuItem("C3", () => runs.Add("C3 again"))));
        MenuBars.Dispatch(Item(page, 0, 0).Token);
        Assert.Equal(["C3 again"], runs);
    }

    [Fact]
    public void H2_AHeldReplacement_IsDroppedWhenItsPageIsReleasedFirst_AndLeavesNoTokens()
    {
        var (host, page) = Show(Menu("File", MenuItem("A1")));
        MenuBars.Tracking = true;
        Render(host, Menu("File", MenuItem("B2")));
        MenuBars.TrackingEnded();
        host.Render(Label("no page"));
        Assert.False(MenuBars.HasHeld(page));
        host.Scheduler.Drain();
        Assert.Empty(MenuBars.LiveTokens);
        Assert.Equal("A1", ((ReactorMenuBarItem)page.MenuBarItems[0][0]).Text); // never applied to the released page
    }

    [Fact]
    public void ANestedPagesBuild_IsRetiredWhenItsAncestorIsReleased()
    {
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(NavigationStack([Page("inner", Label("x")).MenuBar(Menu("File", MenuItem("A")))]));
        Assert.NotEmpty(MenuBars.LiveTokens); // positive control
        host.Render(Label("gone"));
        Assert.Empty(MenuBars.LiveTokens);
    }

    [Fact]
    public void MB4_OnlyThePageInTheKeyWindowRuns_AnotherWindowsTokenDoesNothing()
    {
        var runs = new List<string>();
        var (_, first) = Show(Menu("File", MenuItem("One", () => runs.Add("one"))));
        var (_, second) = Show(Menu("File", MenuItem("Two", () => runs.Add("two"))));
        var keyWindow = new Microsoft.Maui.Controls.Window(first);
        _ = new Microsoft.Maui.Controls.Window(second);
        _port.KeyWindow = keyWindow;
        MenuBars.Dispatch(Item(second, 0, 0).Token);
        Assert.Empty(runs);
        MenuBars.Dispatch(Item(first, 0, 0).Token);
        Assert.Equal(["one"], runs);
    }

    [Fact]
    public void WMB7_OnlyTheActiveWindowsTokenRuns_AndActivationIsFollowedByObject()
    {
        var runs = new List<string>();
        var (_, first) = Show(Menu("File", MenuItem("One", () => runs.Add("one"))));
        var (_, second) = Show(Menu("File", MenuItem("Two", () => runs.Add("two"))));
        var w1 = new Microsoft.Maui.Controls.Window(first);
        var w2 = new Microsoft.Maui.Controls.Window(second);
        var log = new WindowActivationLog();
        _port.Activation = log;
        _port.AllWindows = [w1, w2];
        void Both()
        {
            MenuBars.Dispatch(Item(first, 0, 0).Token);
            MenuBars.Dispatch(Item(second, 0, 0).Token);
        }
        // W17.6: the second window activated, the first deactivated: only the second's command runs.
        log.Record(w1, false);
        log.Record(w2, true);
        Both();
        Assert.Equal(["two"], runs);
        // W17.10: the first reactivated (and the second deactivated): only the first's (positive control both ways).
        runs.Clear();
        log.Record(w2, false);
        log.Record(w1, true);
        Both();
        Assert.Equal(["one"], runs);
        // Neither active (another app in front), or both claiming it: nothing runs (fail closed).
        runs.Clear();
        log.Record(w1, false);
        Both();
        log.Record(w1, true);
        log.Record(w2, true);
        Both();
        Assert.Empty(runs);
        // A window the log never saw doesn't count: the only tracked, active one owns the keyboard.
        var untracked = new WindowActivationLog();
        untracked.Record(w1, true);
        _port.Activation = untracked;
        Both();
        Assert.Equal(["one"], runs);
    }

    [Fact]
    public void WMB6_ACoveredPagesRetainedToken_RunsNothing_UntilItsPageIsCurrentAgain()
    {
        var runs = new List<string>();
        var (_, page) = Show(Menu("Edit", MenuItem("Copy", () => runs.Add("copy"))));
        var token = Item(page, 0, 0).Token;
        _port.PageShown = false;
        MenuBars.Dispatch(token);
        Assert.Empty(runs);
        _port.PageShown = true;
        MenuBars.Dispatch(token);
        Assert.Equal(["copy"], runs);
    }

    [Fact]
    public void V3_WithSeveralActiveScenes_OnlyTheWindowThatOwnsTheKeyboardRuns_AndAnAmbiguousOneRunsNothing()
    {
        var runs = new List<string>();
        var (_, first) = Show(Menu("File", MenuItem("One", () => runs.Add("one"))));
        var (_, second) = Show(Menu("File", MenuItem("Two", () => runs.Add("two"))));
        var w1 = new Microsoft.Maui.Controls.Window(first);
        var w2 = new Microsoft.Maui.Controls.Window(second);
        void Both()
        {
            MenuBars.Dispatch(Item(first, 0, 0).Token);
            MenuBars.Dispatch(Item(second, 0, 0).Token);
        }
        // Two foreground-active scenes, each with its key window; the second is drawn inactive (a Mac's other window).
        _port.Scenes = [new(w1, true, true, true), new(w2, true, true, false)];
        Both();
        Assert.Equal(["one"], runs);
        // The appearance tells them apart where it is set: the active one, whichever its scene's order.
        runs.Clear();
        _port.Scenes = [new(w1, true, true, null), new(w2, true, true, true)];
        Both();
        Assert.Equal(["two"], runs);
        // One foreground-active scene, the other in the background (an iPad's other app beside it): the active one.
        runs.Clear();
        _port.Scenes = [new(w1, false, true, null), new(w2, true, true, null)];
        Both();
        Assert.Equal(["two"], runs);
        // Ambiguous: two windows drawn active, or two the appearance doesn't tell apart: nothing runs (fail closed).
        runs.Clear();
        _port.Scenes = [new(w1, true, true, true), new(w2, true, true, true)];
        Both();
        _port.Scenes = [new(w1, true, true, null), new(w2, true, true, null)];
        Both();
        // A key window that isn't the app's: not the owner.
        _port.Scenes = [new(w1, true, false, null), new(w2, true, false, null)];
        Both();
        // The only window drawn inactive (a Mac app that isn't frontmost): nothing runs.
        _port.Scenes = [new(w1, true, true, false)];
        Both();
        Assert.Empty(runs);
        // Of two scenes' key windows, the one that is the app's key window (positive control for the two above).
        _port.Scenes = [new(w1, true, false, null), new(w2, true, true, null)];
        Both();
        Assert.Equal(["two"], runs);
    }

    [Fact]
    public void AnEqualIconSource_IsNoChange_AndANonFileIconSource_IsSaidOnce()
    {
        var (host, page) = Show(Menu("File", MenuItem("Open") with { IconSource = "a.png" }));
        var replacements = MenuBars.Replacements;
        Render(host, Menu("File", MenuItem("Open") with { IconSource = "a.png" }));
        Assert.Equal(replacements, MenuBars.Replacements);
        Assert.Equal("a.png", Item(page, 0, 0).IconFile);
        var diagnostics = new List<string>();
        MenuBars.Diagnostic = diagnostics.Add;
        Render(host, Menu("File", MenuItem("Open") with { IconSource = new UriImageSource { Uri = new Uri("https://example.com/a.png") } }));
        Render(host, Menu("File", MenuItem("Save") with { IconSource = new UriImageSource { Uri = new Uri("https://example.com/b.png") } }));
        Assert.Single(diagnostics, d => d.Contains("IconSource", StringComparison.Ordinal));
    }

    [Fact]
    public void ASubItemsIcon_IsItsNativeImage()
    {
        var (_, page) = Show(Menu("File", MenuSubItem("Recent", MenuItem("a.txt")) with { Icon = "recent.png" }));
        var sub = Assert.IsType<MenuFlyoutSubItem>(page.MenuBarItems[0][0]);
        Assert.Equal("recent.png", (sub.IconImageSource as FileImageSource)?.File);
    }

    [Fact]
    public void AnEqualRender_AllocatesNothingInTheDiffAndTheRebind()
    {
        var runs = new List<string>();
        var (host, page) = Show(Structure("v1", runs, "A", "B", "C"));
        MenuBarItemData[] previous = [Structure("v1", runs, "A", "B", "C")];
        MenuBars.Rebind(page, previous);
        MenuBarItemData[] next = [Structure("v2", runs, "A", "B", "C")];
        // Warm: the same path once, so the JIT's own work is outside the measurement.
        _ = MenuBars.Same(previous, next);
        MenuBars.Rebind(page, next);
        MenuBarItemData[] again = [Structure("v3", runs, "A", "B", "C")];
        var before = GC.GetAllocatedBytesForCurrentThread();
        var same = MenuBars.Same(next, again);
        MenuBars.Rebind(page, again);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(same);
        Assert.Equal(0, bytes);
        // The rebind took effect (positive control).
        MenuBars.Dispatch(AllItems(page)[0].Token);
        Assert.Equal(["A v3"], runs);
    }
}
