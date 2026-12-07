using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 906 §7.6, headless: tooltips (TT1, TT2) and context menus (CX2–CX4, CX9).</summary>
public sealed class DesktopTests : IDisposable
{
    private readonly RecordingInteractionPort _port = new();

    public DesktopTests()
    {
        InteractionPort.Override = _port;
        DragSessions.ResetForTests();
        Desktop.ResetForTests();
        DesktopRules.ContextFlyoutNeedsControls = false;
    }

    public void Dispose()
    {
        InteractionPort.Override = null;
        DragSessions.ResetForTests();
        Desktop.ResetForTests();
        DesktopRules.ContextFlyoutNeedsControls = false;
    }

    private static TestHost Host(string registry) =>
        new(registry == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry());

    private static IView First(TestHost host) => ((IList<IView>)host.RootView!)[0];

    // ── Tooltips (TT1, TT2; R11) ───────────────────────────────────────────

    [Fact]
    public void AControlsToolTip_IsSetAndUpdated_AndNullOrEmpty_LeaveThePropertyUnset()
    {
        var host = Host("controls").Render(VStack(Label("a").ToolTip("one")));
        var label = (MauiLabel)First(host);
        Assert.Equal("one", ToolTipProperties.GetText(label));
        // An equal render writes nothing (a new modifiers record, the same text).
        var writes = new List<BindableProperty>();
        Props.Written = (_, property) => writes.Add(property);
        try
        {
            host.Render(VStack(Label("a").ToolTip("one")));
        }
        finally
        {
            Props.Written = null;
        }
        Assert.DoesNotContain(ToolTipProperties.TextProperty, writes);
        host.Render(VStack(Label("a").ToolTip("two")));
        Assert.Equal("two", ToolTipProperties.GetText(label));
        host.Render(VStack(Label("a").ToolTip(null)));
        Assert.False(label.IsSet(ToolTipProperties.TextProperty));
        host.Render(VStack(Label("a").ToolTip("three")));
        Assert.True(label.IsSet(ToolTipProperties.TextProperty)); // positive control for the clear below
        host.Render(VStack(Label("a").ToolTip("")));
        Assert.False(label.IsSet(ToolTipProperties.TextProperty));
    }

    [Fact]
    public void ADirectToolTip_FollowsWithOneRemapPerChange_NoneOnAnEqualRender_AndTheViewStaysDirect()
    {
        var writes = new List<string>();
        DirectView.Written = (_, property) => writes.Add(property);
        try
        {
            var host = Host("direct").Render(VStack(Label("a").ToolTip("one")));
            var view = First(host);
            Assert.IsAssignableFrom<DirectView>(view);
            Assert.Equal("one", ((IToolTipElement)view).ToolTip?.Content);
            writes.Clear();
            host.Render(VStack(Label("a").ToolTip("one")));
            Assert.DoesNotContain(nameof(IToolTipElement.ToolTip), writes);
            host.Render(VStack(Label("a").ToolTip("two")));
            Assert.Single(writes, nameof(IToolTipElement.ToolTip));
            Assert.Equal("two", ((IToolTipElement)view).ToolTip?.Content);
            host.Render(VStack(Label("a")));
            Assert.Null(((IToolTipElement)view).ToolTip);
            Assert.Same(view, First(host));
        }
        finally
        {
            DirectView.Written = null;
        }
    }

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void AnExitsStart_ClearsTheTooltip_AndRetiresTheMenu(string registry)
    {
        var host = Host(registry).Render(VStack(Label("a").ToolTip("tip").WithContextFlyout(MenuItems(MenuItem("Copy")))));
        var view = First(host);
        var (_, menu) = Assert.Single(_port.Menus);
        Desktop.Isolate([view]);
        Assert.True(menu.Retired);
        Assert.Equal([menu], _port.MenusRetired);
        Assert.Null(view is IToolTipElement element ? element.ToolTip?.Content : ToolTipProperties.GetText((BindableObject)view));
    }

    // ── Context menus (CX2–CX4) ────────────────────────────────────────────

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void AMenu_IsBuiltFromTheLiveRecords_AtEachPresentation_AndNothingToShowIsNoMenu(string registry)
    {
        var host = Host(registry).Render(VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Copy"), MenuSeparator(), MenuSubItem("File", MenuItem("42"))))));
        var (_, menu) = Assert.Single(_port.Menus);
        if (registry == "direct") Assert.IsAssignableFrom<DirectView>(First(host)); // CX1: no Controls view on Apple
        var built = ContextMenuHost.Presentations;
        var first = menu.Present()!;
        Assert.Equal(["Copy"], first.Groups[0].Select(e => e.Title));
        // Titles are plain titles: a sub-menu titled File, an item titled 42 (I16a).
        Assert.Equal("File", first.Groups[1][0].Title);
        Assert.Equal("42", first.Groups[1][0].Sub!.Groups[0][0].Title);

        host.Render(VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Paste"), MenuItem("Cut")))));
        Assert.Single(_port.Menus); // installed once
        var second = menu.Present()!;
        Assert.Equal(["Paste", "Cut"], second.Groups[0].Select(e => e.Title));
        Assert.Equal(built + 2, ContextMenuHost.Presentations);

        host.Render(VStack(Label("a").WithContextFlyout(MenuItems())));
        Assert.Null(menu.Present());
        Assert.False(menu.Retired);
    }

    [Fact]
    public void ARetiredMenuHost_CanBeCollected_ADeclaredOneIsKept()
    {
        var host = Host("controls").Render(VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Copy")))));
        var weak = WeakHost();
        Collect();
        Assert.True(IsAlive(weak)); // positive control: declared, the view's state holds it
        host.Render(VStack(Label("a")));
        _port.Menus.Clear(); // the test port's own records
        _port.MenusRetired.Clear();
        Collect();
        Assert.False(IsAlive(weak));

        static void Collect()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private WeakReference<ContextMenuHost> WeakHost() => new(_port.Menus.Single().Host);

    // Not inlined: a Debug build keeps an inlined out-variable's target alive to the method's end.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool IsAlive(WeakReference<ContextMenuHost> weak) => weak.TryGetTarget(out _);

    [Fact]
    public void AContextMenuItemsAccelerators_AreLeftOut_WithOneDiagnosticPerRun()
    {
        var diagnostics = new List<string>();
        ContextMenuModel.Diagnostic = diagnostics.Add;
        var host = Host("controls").Render(VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Copy")))));
        var (_, menu) = Assert.Single(_port.Menus);
        menu.Present();
        Assert.Empty(diagnostics); // positive control: no accelerator, nothing said
        host.Render(VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Copy") with { KeyboardAccelerators = [Accelerator("C", KeyboardAcceleratorModifiers.Cmd)] }))));
        menu.Present();
        menu.Present();
        Assert.Single(diagnostics, d => d.Contains("KeyboardAccelerators", StringComparison.Ordinal));
    }

    [Fact]
    public void AContextMenuIconSource_IsIgnored_WithOneDiagnosticPerRun_AndAnIconFileIsShown()
    {
        var diagnostics = new List<string>();
        ContextMenuModel.Diagnostic = diagnostics.Add;
        var host = Host("controls").Render(VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Copy") with { Icon = "copy.png" }))));
        var (_, menu) = Assert.Single(_port.Menus);
        Assert.Equal("copy.png", menu.Present()!.Groups[0][0].Icon);
        Assert.Empty(diagnostics); // positive control: an Icon file name says nothing
        host.Render(VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Copy") with { IconSource = "copy.png" }))));
        Assert.Null(menu.Present()!.Groups[0][0].Icon);
        menu.Present();
        Assert.Single(diagnostics);
    }

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void ClearingTheFlyout_RetiresThatInstanceOnce_AndARedeclaration_InstallsANewOne(string registry)
    {
        var host = Host(registry).Render(VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Copy")))));
        var (_, first) = Assert.Single(_port.Menus);
        host.Render(VStack(Label("a")));
        Assert.True(first.Retired);
        Assert.Equal([first], _port.MenusRetired);
        Assert.Null(first.Present());
        host.Render(VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Copy")))));
        Assert.Equal(2, _port.Menus.Count);
        Assert.NotSame(first, _port.Menus[1].Host);
        Assert.Single(_port.MenusRetired);
        // An unmount retires the live instance.
        host.Render(VStack());
        Assert.Equal([first, _port.Menus[1].Host], _port.MenusRetired);
    }

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void AnItem_RunsTheRecordItWasBuiltFrom_OnlyWhileThePresentationsOwnerIsCurrent(string registry)
    {
        var runs = new List<string>();
        Element Tree(string which, bool shown = true, bool enabled = true) => VStack(shown
            ? Label("a").WithContextFlyout(MenuItems(MenuItem("Copy", () => runs.Add(which)) with { IsEnabled = enabled }))
            : null);
        var host = Host(registry).Render(Tree("first"));
        var (_, menu) = Assert.Single(_port.Menus);
        var shown = menu.Present()!;
        shown.Groups[0][0].Invoke!();
        Assert.Equal(["first"], runs); // positive control

        // The captured record, not the live one (K-4): the menu the user saw.
        host.Render(Tree("second"));
        shown.Groups[0][0].Invoke!();
        Assert.Equal(["first", "first"], runs);
        menu.Present()!.Groups[0][0].Invoke!();
        Assert.Equal(["first", "first", "second"], runs);

        // A disabled item runs nothing.
        host.Render(Tree("third", enabled: false));
        menu.Present()!.Groups[0][0].Invoke!();
        Assert.Equal(3, runs.Count);

        // A view removed after the presentation: its retained action runs nothing (I21h).
        host.Render(Tree("fourth"));
        var retained = menu.Present()!;
        host.Render(Tree("fourth", shown: false));
        retained.Groups[0][0].Invoke!();
        Assert.Equal(3, runs.Count);
    }

    [Fact]
    public void AnItemBuiltBeforeARebind_RunsNothing()
    {
        var runs = 0;
        Element Tree() => VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Copy", () => runs++))));
        var host = Host("controls").Render(Tree());
        var (_, menu) = Assert.Single(_port.Menus);
        var shown = menu.Present()!;
        menu.Node.Root.RenderRebind(Tree());
        shown.Groups[0][0].Invoke!();
        Assert.Equal(0, runs);
        menu.Present()!.Groups[0][0].Invoke!();
        Assert.Equal(1, runs);
    }

    // ── Android (CX9, K-8) ─────────────────────────────────────────────────

    [Fact]
    public void OnAndroid_AFlyout_NeedsAControlsView_WithMausLongPress_ThatShowsTheMenu_AndGoesWithIt()
    {
        DesktopRules.ContextFlyoutNeedsControls = true;
        var host = Host("direct").Render(VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Copy")))));
        var label = Assert.IsType<MauiLabel>(First(host));
        var longPress = InteractionTests.One<LongPressGestureRecognizer>(label);
        var (_, menu) = Assert.Single(_port.Menus);
        longPress.SendLongPressed(label);
        Assert.Equal([(label, menu)], _port.MenusShown.Select(m => ((View)m.View, m.Host)));
        host.Render(VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Paste")))));
        Assert.Single(label.GestureRecognizers.OfType<LongPressGestureRecognizer>());
        host.Render(VStack(Label("a").OnTap(() => { })));
        Assert.Empty(label.GestureRecognizers.OfType<LongPressGestureRecognizer>());
        Assert.True(menu.Retired);
    }

    [Fact]
    public void OnApple_AFlyoutKeepsADirectView_AndAddsNoRecognizer()
    {
        var host = Host("direct").Render(VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Copy")))));
        Assert.IsAssignableFrom<DirectView>(First(host));
        host = Host("controls").Render(VStack(Label("a").WithContextFlyout(MenuItems(MenuItem("Copy")))));
        Assert.Empty(((MauiLabel)First(host)).GestureRecognizers);
    }

    // ── DL3's wiring: a menu presentation on a drag source ─────────────────

    [Fact]
    public void AMenuPresentationOnADragSource_StartsAndEndsTheSourcesPresentation_ForDL3()
    {
        var host = Host("controls").Render(VStack(Label("a").OnDragStart(() => 1).WithContextFlyout(MenuItems(MenuItem("Copy")))));
        var label = (MauiLabel)First(host);
        var (_, menu) = Assert.Single(_port.Menus);
        Assert.NotNull(menu.Present());
        var id = menu.PresentationBegan();
        Assert.NotNull(id);
        Assert.True(Interaction.StateOf(label)!.Lift!.MenuPresenting);
        menu.PresentationEnded(id);
        Assert.True(Interaction.StateOf(label)!.Lift!.MenuPresenting); // posted, not inside UIKit's callback
        host.Scheduler.Drain();
        Assert.False(Interaction.StateOf(label)!.Lift!.MenuPresenting);
    }
}
