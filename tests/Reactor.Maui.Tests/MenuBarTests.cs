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
}
