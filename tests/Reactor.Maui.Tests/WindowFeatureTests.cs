using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiTitleBar = Microsoft.Maui.Controls.TitleBar;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>A window's passthrough set for the headless tests: records every write and raises <c>Changed</c> synchronously for each writer (W26.1).</summary>
internal sealed class FakeRegions : IRegionSource
{
    private RegionRect[] _rects;

    public FakeRegions(params RegionRect[] initial) => _rects = initial;

    public List<string> Writes { get; } = [];

    public int ReactorWrites { get; private set; }

    public event Action? Changed;

    public int Subscribers => Changed?.GetInvocationList().Length ?? 0;

    public RegionRect[] Read() => [.. _rects];

    /// <summary>Reactor's write (through <see cref="IRegionSource"/>).</summary>
    public void Write(RegionRect[] rects) => Apply(rects, outside: false);

    /// <summary>A write by anyone else (MAUI's handler on a layout, foreign code): raised outside Reactor's scope.</summary>
    public void Outside(params RegionRect[] rects) => Apply(rects, outside: true);

    private void Apply(RegionRect[] rects, bool outside)
    {
        if (!outside) ReactorWrites++;
        _rects = [.. rects];
        Writes.Add((outside ? "outside " : "reactor ") + Show(rects));
        Changed?.Invoke();
    }

    public string Current => Show(_rects);

    public static string Show(RegionRect[] rects) => "[" + string.Join(" ", rects) + "]";
}

/// <summary>The title bar's platform, headless: one <see cref="FakeRegions"/> per window and MAUI's rect per view by its text.</summary>
internal sealed class FakeTitleBarPlatform : TitleBarPlatform
{
    public Dictionary<Window, FakeRegions> Windows { get; } = new(ReferenceEqualityComparer.Instance);

    public Dictionary<object, RegionRect> Rects { get; } = new(ReferenceEqualityComparer.Instance);

    public Dictionary<string, RegionRect> RectsByText { get; } = [];

    public override IRegionSource? Regions(Window window) => Windows.TryGetValue(window, out var regions) ? regions : null;

    public override RegionRect? Prove(IView view)
    {
        if (Rects.TryGetValue(view, out var rect)) return rect;
        return view is Button { Text: { } text } && RectsByText.TryGetValue(text, out var byText) ? byText : null;
    }
}

/// <summary>Spec 908 §5 (4g-2), headless: window properties (WW), multi-window (WM), the title bar's portal and regions (WT).</summary>
// The WM tests need an Application.Current, which EnablingTests (this collection) sets and restores: a class outside it
// depended on test order for one (it failed alone, and in the upstream sync 2 run).
[Collection(nameof(GlobalLookState))]
public sealed class WindowFeatureTests : IDisposable
{
    private readonly FakeTitleBarPlatform _platform = new();
    private readonly Application? _previousApplication = Application.Current;

    public WindowFeatureTests()
    {
        TitleBarRegions.Override = _platform;
        TitleBarRegions.Log = [];
        TitleBarSlots.Diagnostic = null;
        WindowSpecWriter.Writes = 0;
    }

    public void Dispose()
    {
        TitleBarRegions.Override = null;
        TitleBarRegions.Log = null;
        TitleBarSlots.Diagnostic = null;
        ReactorApp.SupportsMultipleWindows = null!;
        ReactorApp.OpenOverride = null;
        Application.Current = _previousApplication;
    }

    private static readonly RegionRect Z = new(0, 0, 0, 0);
    private static readonly RegionRect T = new(570, 0, 32, 32);
    private static readonly RegionRect L = new(40, 0, 32, 32);
    private static readonly RegionRect Foreign = new(100, 2, 10, 10);
    private static readonly RegionRect InsideT = new(575, 2, 10, 10);
    private static readonly RegionRect Prior = new(4, 2, 20, 20);

    private static ReactorWindow Window(Element root) => new(root, TestServices.Empty.Activation()) { Parent = DialogTests.App };

    // ── WW: window properties ───────────────────────────────────────────────

    [Fact]
    public void WW_DeclaredValuesAreWrittenOnce_AnEqualSpecWritesNothing_AndAChangeWritesOnlyItself()
    {
        var window = Window(Label("x"));
        var spec = new WindowSpec { Title = "Editor", Width = 800, Height = 600, MinWidth = 400, MaxHeight = 900, StartPosition = WindowStartPosition.Manual, ManualPosition = (10, 20) };
        window.Update(spec);
        Assert.Equal(7, WindowSpecWriter.Writes);
        Assert.Equal(("Editor", 800d, 600d, 400d, 900d, 10d, 20d), (window.Title, window.Width, window.Height, window.MinimumWidth, window.MaximumHeight, window.X, window.Y));

        WindowSpecWriter.Writes = 0;
        window.Update(spec with { });
        Assert.Equal(0, WindowSpecWriter.Writes); // WW7: an equal render writes nothing

        window.Update(spec with { Title = "Editor 2" });
        Assert.Equal(1, WindowSpecWriter.Writes); // positive control: a changed title writes
        Assert.Equal("Editor 2", window.Title);
    }

    [Fact]
    public void WW_BoundsThatRelaxAreWrittenBeforeTheSize_AndBoundsThatTightenAfterIt()
    {
        // The platform clamps a size written while an old bound still holds it and doesn't re-apply it once the bound
        // goes (review M1): a lowered minimum with a smaller size, a raised maximum with a larger one.
        var window = Window(Label("x"));
        var order = new List<string>();
        window.PropertyChanged += (_, e) => { if (e.PropertyName is { } name && name != "Page") order.Add(name); };
        window.Update(new WindowSpec { Width = 800, Height = 600, MinWidth = 600, MaxHeight = 700 });
        order.Clear();
        window.Update(new WindowSpec { Width = 400, Height = 900, MinWidth = 300, MaxHeight = 1000 });
        Assert.Equal(["MinimumWidth", "MaximumHeight", "Width", "Height"], order);

        // A bound that tightens (new, a higher minimum, a lower maximum) comes after the size.
        order.Clear();
        window.Update(new WindowSpec { Width = 500, Height = 600, MinWidth = 450, MaxHeight = 650 });
        Assert.Equal(["Width", "Height", "MinimumWidth", "MaximumHeight"], order);
        order.Clear();
        window.Update(new WindowSpec { Width = 500, Height = 600, MinWidth = 450, MaxHeight = 650, MaxWidth = 700 });
        Assert.Equal(["MaximumWidth"], order);
        // A cleared bound relaxes.
        order.Clear();
        window.Update(new WindowSpec { Width = 300, Height = 600 });
        Assert.Equal(["MinimumWidth", "MaximumWidth", "MaximumHeight", "Width"], order);
    }

    [Fact]
    public void WW_AValueNoLongerDeclared_IsCleared_NotWrittenAsADefault()
    {
        var window = Window(Label("x"));
        window.Update(new WindowSpec { Title = "t", MinWidth = 700, MinHeight = 500 });
        Assert.True(window.IsSet(Microsoft.Maui.Controls.Window.MinimumWidthProperty));
        window.Update(new WindowSpec { Title = "t" });
        // Cleared, so MAUI's default returns and the platform is freed (W3.7); a written default would stay a local value.
        Assert.False(window.IsSet(Microsoft.Maui.Controls.Window.MinimumWidthProperty));
        Assert.False(window.IsSet(Microsoft.Maui.Controls.Window.MinimumHeightProperty));
        window.Update(WindowSpec.Empty);
        Assert.False(window.IsSet(Microsoft.Maui.Controls.Window.TitleProperty));
    }

    [Fact]
    public void WW_TheUsersResizeAndMove_AreKept_UntilTheDeclarationChanges()
    {
        var window = Window(Label("x"));
        var spec = new WindowSpec { Width = 800, Height = 600, StartPosition = WindowStartPosition.Manual, ManualPosition = (10, 20) };
        window.Update(spec);
        // The platform reports the user's resize and move (MAUI's FrameChanged, W3.8).
        ((IWindow)window).FrameChanged(new Rect(200, 210, 640, 480));
        Assert.Equal((640d, 480d, 200d), (window.Width, window.Height, window.X));

        WindowSpecWriter.Writes = 0;
        window.Update(spec with { Title = "renamed" });
        Assert.Equal(1, WindowSpecWriter.Writes);
        Assert.Equal((640d, 480d, 200d, 210d), (window.Width, window.Height, window.X, window.Y)); // never fought

        window.Update(spec with { Title = "renamed", Height = 700 });
        Assert.Equal((640d, 700d), (window.Width, window.Height)); // only the changed declaration is written
    }

    [Fact]
    public void WW_AnInconsistentSpec_IsRefused()
    {
        var window = Window(Label("x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => window.Update(new WindowSpec { Width = 0 }));
        Assert.Throws<ArgumentException>(() => window.Update(new WindowSpec { MinWidth = 500, MaxWidth = 400 }));
        // Review M9: WinUI's invariant, so one spelling works on both renderers.
        Assert.Throws<ArgumentException>(() => window.Update(new WindowSpec { ManualPosition = (10, 20) }));
        Assert.Throws<ArgumentException>(() => window.Update(new WindowSpec { StartPosition = WindowStartPosition.Manual }));
        Assert.Equal(WindowSpec.Empty, window.Spec);
        window.Update(new WindowSpec { StartPosition = WindowStartPosition.Manual, ManualPosition = (10, 20) }); // positive control
        Assert.Equal((10d, 20d), (window.X, window.Y));
    }

    // ── WM: opening, closing, epochs ────────────────────────────────────────

    private sealed class Effects(List<string> log) : Component
    {
        public override Element Render()
        {
            UseEffect(() =>
            {
                log.Add("mount");
                return () => log.Add("cleanup");
            }, Array.Empty<object>());
            return Label("second");
        }
    }

    [Fact]
    public void WM_OpenWindow_AppliesTheSpec_MountsTheRoot_AndClosingUnmountsItOnce()
    {
        Application.Current ??= new Application();
        ReactorApp.SupportsMultipleWindows = () => true;
        Window? opened = null;
        ReactorApp.OpenOverride = (app, window) =>
        {
            window.Parent = app;
            opened = window;
            ((ReactorWindow)window).ConnectForTests(TestServices.Empty);
        };
        var log = new List<string>();
        var window = ReactorApp.OpenWindow(new WindowSpec { Title = "Second", Width = 500 }, () => new Effects(log));
        Assert.Same(window, opened);
        Assert.Equal(("Second", 500d), (window.Title, window.Width));
        ((IWindow)window).Activated();
        Assert.Equal(["mount"], log);

        // WM3: a deactivation isn't a close; destroying unmounts once.
        ((IWindow)window).Deactivated();
        Assert.Equal(["mount"], log);
        ((IWindow)window).Destroying();
        Assert.Equal(["mount", "cleanup"], log);
    }

    [Fact]
    public void WT_IconFromAString_IsReadAsImageReadsIt_AndIconNullClearsIt()
    {
        // Review M8: .Icon(string) always used FromFile (a URL failed), and .Icon(null) was ambiguous.
        var web = TitleBar("t").Icon("https://example.com/app.png");
        Assert.Equal(new Uri("https://example.com/app.png"), Assert.IsType<UriImageSource>(web.Icon).Uri);
        Assert.Equal("app.png", Assert.IsType<FileImageSource>(TitleBar("t").Icon("app.png").Icon).File);
        Assert.Null(web.Icon(null).Icon);
    }

    [Fact]
    public void WM_OpenWindow_RendersWithTheRegistryItIsGiven_AndControlsWithoutOne()
    {
        // Review M3: a second window always rendered with Controls; a direct app's windows need its registry.
        Application.Current ??= new Application();
        ReactorApp.SupportsMultipleWindows = () => true;
        ReactorApp.OpenOverride = (app, window) =>
        {
            window.Parent = app;
            ((ReactorWindow)window).ConnectForTests(TestServices.Empty);
        };
        var direct = ReactorApp.OpenWindow(new WindowSpec(), _ => Label("direct"), Microsoft.UI.Reactor.Maui.Direct.DirectHandlers.CreateRegistry());
        Assert.IsType<DirectViewHost>(((ContentPage)direct.Page!).Content); // a direct root, wrapped for the page
        var controls = ReactorApp.OpenWindow(new WindowSpec(), _ => Label("controls"));
        Assert.IsType<Label>(((ContentPage)controls.Page!).Content); // positive control: no registry is Controls
    }

    [Fact]
    public void WM_OpenWindow_WithARenderFunction_AndOnAOneWindowPlatform_Throws()
    {
        Application.Current ??= new Application();
        ReactorApp.SupportsMultipleWindows = () => true;
        ReactorApp.OpenOverride = (app, window) =>
        {
            window.Parent = app;
            ((ReactorWindow)window).ConnectForTests(TestServices.Empty);
        };
        var window = ReactorApp.OpenWindow(new WindowSpec(), _ => Label("inline"));
        Assert.Equal("inline", Assert.IsType<Label>(((ContentPage)window.Page!).Content).Text);

        ReactorApp.SupportsMultipleWindows = () => false;
        Assert.Throws<PlatformNotSupportedException>(() => ReactorApp.OpenWindow(new WindowSpec(), _ => Label("x")));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            ReactorApp.SupportsMultipleWindows = () => true;
            ReactorApp.OpenWindow(new WindowSpec { Height = -1 }, _ => Label("x"));
        });
    }

    // ── WT1, WT3, WT4: the portal ───────────────────────────────────────────

    private sealed record BarProps(string Title, bool Trailing, bool Second, bool Show = true);

    private sealed class BarApp : Component<BarProps>
    {
        public override Element Render()
        {
            var p = Props;
            Element? bar = p.Show ? TitleBar(p.Title).Subtitle("sub").RightHeader(p.Trailing ? Button("T") : null) : null;
            return VStack(Label("content"), bar, p.Second ? TitleBar("second") : null);
        }
    }

    private static ReactorWindow BarWindow(BarProps props, out Action<BarProps> render)
    {
        var window = Window(Component<BarApp, BarProps>(props));
        render = next => window.Render(Component<BarApp, BarProps>(next));
        return window;
    }

    [Fact]
    public void WT1_TheBarGoesToTheWindowsSlot_NotItsParent_AndItsPropertiesAreWrittenOnChange()
    {
        var window = BarWindow(new("Title", Trailing: true, Second: false), out var render);
        var bar = Assert.IsType<MauiTitleBar>(window.TitleBar);
        Assert.Equal(("Title", "sub"), (bar.Title, bar.Subtitle));
        Assert.Equal("T", Assert.IsType<Button>(bar.TrailingContent).Text);
        var stack = Assert.IsType<VerticalStackLayout>(((ContentPage)window.Page!).Content);
        Assert.Single(stack.Children); // nothing in place

        render(new("Changed", Trailing: false, Second: false));
        Assert.Same(bar, window.TitleBar);
        Assert.Equal("Changed", bar.Title);
        Assert.Null(bar.TrailingContent);

        render(new("Changed", Trailing: false, Second: false, Show: false));
        Assert.Null(window.TitleBar);
    }

    private sealed record SlotProps(string? Subtitle, string? Icon, string? Left, string? Middle, string? Right);

    private sealed class SlotApp : Component<SlotProps>
    {
        public override Element Render()
        {
            var p = Props;
            var bar = TitleBar("t").Subtitle(p.Subtitle)
                .LeftHeader(p.Left is { } l ? Button(l) : null)
                .Content(p.Middle is { } m ? Entry(m) : null)
                .RightHeader(p.Right is { } r ? Label(r) : null);
            return VStack(Label("content"), p.Icon is { } icon ? bar.Icon(icon) : bar);
        }
    }

    [Fact]
    public void WT4_TheSubtitleIconAndSlots_AreWrittenUpdatedInPlaceAndCleared()
    {
        var window = Window(Component<SlotApp, SlotProps>(new("sub", "a.png", "L", "M", "R")));
        void Render(SlotProps p) => window.Render(Component<SlotApp, SlotProps>(p));
        var bar = Assert.IsType<MauiTitleBar>(window.TitleBar);
        Assert.Equal("sub", bar.Subtitle);
        Assert.Equal("a.png", Assert.IsType<FileImageSource>(bar.Icon).File);
        var left = Assert.IsType<Button>(bar.LeadingContent);
        var middle = Assert.IsType<Entry>(bar.Content);
        Assert.Equal(("L", "M", "R"), (left.Text, middle.Text, Assert.IsType<Label>(bar.TrailingContent).Text));

        Render(new("sub 2", "b.png", "L2", "M2", "R2"));
        Assert.Equal("sub 2", bar.Subtitle);
        Assert.Equal("b.png", Assert.IsType<FileImageSource>(bar.Icon).File);
        Assert.Same(left, bar.LeadingContent); // updated in place, not remounted
        Assert.Same(middle, bar.Content);
        Assert.Equal(("L2", "M2", "R2"), (left.Text, middle.Text, ((Label)bar.TrailingContent!).Text));

        Render(new(null, null, null, null, null));
        Assert.Null(bar.Subtitle);
        Assert.Null(bar.Icon);
        Assert.Null(bar.LeadingContent);
        Assert.Null(bar.Content);
        Assert.Null(bar.TrailingContent);
        Assert.Same(bar, window.TitleBar);
    }

    [Fact]
    public void WT1_ASecondBar_WaitsWithOneDiagnostic_AndTakesTheSlotWhenTheFirstGoes()
    {
        var said = new List<string>();
        TitleBarSlots.Diagnostic = said.Add;
        var window = BarWindow(new("first", false, Second: true), out var render);
        Assert.Equal("first", ((MauiTitleBar)window.TitleBar!).Title);
        Assert.Single(said);
        render(new("first renamed", false, Second: true));
        Assert.Equal("first renamed", ((MauiTitleBar)window.TitleBar!).Title);
        Assert.Single(said);

        render(new("first", false, Second: true, Show: false));
        Assert.Equal("second", ((MauiTitleBar)window.TitleBar!).Title);
    }

    [Fact]
    public void WT1_RemovalClearsOnlyItsOwnInstance_ANewerBarSurvives()
    {
        var window = BarWindow(new("mine", false, false), out var render);
        var foreignBar = new MauiTitleBar { Title = "the app's" };
        window.TitleBar = foreignBar;
        render(new("mine", false, false, Show: false));
        Assert.Same(foreignBar, window.TitleBar);
    }

    private sealed record HostedBarProps(bool Show);

    private sealed class HostedBar : Component<HostedBarProps>
    {
        public override Element Render() => VStack(Label("hosted"), Props.Show ? TitleBar("hosted bar") : null);
    }

    [Fact]
    public void WT3_ABarInAHostedPage_FollowsThePageFromWindowToWindow()
    {
        var page = new ReactorPage(Component<HostedBar, HostedBarProps>(new(true)), services: TestServices.Empty);
        var first = new Microsoft.Maui.Controls.Window(page) { Parent = DialogTests.App };
        Assert.Equal("hosted bar", ((MauiTitleBar)first.TitleBar!).Title);
        first.Page = null;
        var second = new Microsoft.Maui.Controls.Window(page) { Parent = DialogTests.App };
        Assert.Null(first.TitleBar);
        Assert.Equal("hosted bar", ((MauiTitleBar)second.TitleBar!).Title);
    }

    // ── WT2: the regions, by subtraction ────────────────────────────────────

    private (Window Window, FakeRegions Regions) RegionWindow(params RegionRect[] initial)
    {
        var window = new Microsoft.Maui.Controls.Window { Parent = DialogTests.App };
        var regions = new FakeRegions(initial);
        _platform.Windows[window] = regions;
        return (window, regions);
    }

    [Fact]
    public void WT_InstallRemoveCycles_LeaveNoRegionOrDestroyingSubscriptionBehind()
    {
        // Review M4: each cycle used to leave a Changed handler on the native source and one on window.Destroying.
        var (window, regions) = RegionWindow(Prior);
        var destroying = typeof(Window).GetField("Destroying", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        int DestroyingHandlers() => ((Delegate?)destroying.GetValue(window))?.GetInvocationList().Length ?? 0;
        var before = DestroyingHandlers();
        for (var i = 0; i < 5; i++)
        {
            var bar = Bar(T);
            TitleBarRegions.Install(window, bar);
            Assert.Equal(1, regions.Subscribers); // positive control: an installed bar listens
            Assert.Equal(before + 1, DestroyingHandlers());
            TitleBarRegions.Remove(window, bar);
        }
        Assert.Equal(0, regions.Subscribers);
        Assert.Equal(before, DestroyingHandlers());
    }

    private MauiTitleBar Bar(RegionRect trailing, string text = "T")
    {
        var button = new Button { Text = text };
        _platform.Rects[button] = trailing;
        return new MauiTitleBar { TrailingContent = button };
    }

    private static void RemoveTrailing(MauiTitleBar bar)
    {
        var proven = TitleBarRegions.Prove((View)bar.TrailingContent!);
        bar.TrailingContent = null;
        TitleBarRegions.SlotRemoved(bar, proven);
    }

    [Fact]
    public void WT2_AForeignRectInsideTheBar_ThenAnImmediateSlotRemoval_IsPreserved_AndNoBaselineIsWritten()
    {
        var (window, regions) = RegionWindow(Prior);
        var bar = Bar(T);
        TitleBarRegions.Install(window, bar);
        regions.Outside(Z, Z, T); // MAUI's install (W26.2)
        regions.Outside(Z, Z, T, Foreign, InsideT); // a foreign write inside the bar, and inside the slot
        RemoveTrailing(bar);
        Assert.Equal("[0,0,0x0 0,0,0x0 100,2,10x10 575,2,10x10]", regions.Current);
        Assert.Equal(1, regions.ReactorWrites);

        TitleBarRegions.Remove(window, bar);
        Assert.Equal("[0,0,0x0 0,0,0x0 100,2,10x10 575,2,10x10]", regions.Current); // nothing proven left; no baseline
        Assert.Equal(1, regions.ReactorWrites);
    }

    [Fact]
    public void WT2_AForeignRectInsideTheBar_ThenAnImmediateWholeRemoval_SubtractsOnlyTheBarsRects()
    {
        var (window, regions) = RegionWindow(Prior);
        var bar = Bar(T);
        TitleBarRegions.Install(window, bar);
        Assert.Same(bar, window.TitleBar);
        regions.Outside(Z, Z, T);
        regions.Outside(Z, Z, T, Foreign);
        TitleBarRegions.Remove(window, bar);
        Assert.Null(window.TitleBar);
        Assert.Equal("[0,0,0x0 0,0,0x0 100,2,10x10]", regions.Current);
        Assert.Equal(["write: [0,0,0x0 0,0,0x0 100,2,10x10]"], TitleBarRegions.Log!);
    }

    [Fact]
    public void WT2_6_WholeRemoval_DisconnectsTheOwnersCapturedHandler_AndOnlyIfItIsStillTheBars()
    {
        // W18.5: MAUI leaves the bar's handler connected after Window.TitleBar = null. Reactor's own unmount disconnects
        // a bar it renders, so this is the rule's only oracle: the record's removal, with nothing else disconnecting.
        var (window, _) = RegionWindow(Prior);
        var bar = Bar(T);
        TitleBarRegions.Install(window, bar);
        var handler = new StubViewHandler();
        bar.Handler = handler; // MAUI connects the bar's handler once the window maps it
        Assert.Same(bar, handler.VirtualView);
        TitleBarRegions.Remove(window, bar);
        Assert.Null(handler.VirtualView);

        // A captured handler that serves another view by now is left alone.
        var other = Bar(T);
        TitleBarRegions.Install(window, other);
        var first = new StubViewHandler();
        other.Handler = first;
        var elsewhere = new Microsoft.Maui.Controls.Label();
        first.SetVirtualView(elsewhere);
        TitleBarRegions.Remove(window, other);
        Assert.Same(elsewhere, first.VirtualView);
    }

    [Fact]
    public void WT2_AThenBThenNone_ADelayedCleanupWritesNothing_BsRectsGoExactly_AndTheOriginalBaselineOnlyWithoutAnOutsideWrite()
    {
        var B = new RegionRect(600, 0, 40, 32);
        // With an outside write after Reactor's last own write: subtraction only.
        var (window, regions) = RegionWindow(Prior);
        var a = Bar(T);
        var b = Bar(B, "B");
        TitleBarRegions.Install(window, a);
        regions.Outside(Z, T);
        TitleBarRegions.Install(window, b); // A replaced before its cleanup ran
        regions.Outside(Z, B);
        TitleBarRegions.Remove(window, a);
        Assert.Equal(0, regions.ReactorWrites);
        Assert.Same(b, window.TitleBar);
        TitleBarRegions.Remove(window, b);
        Assert.Equal("[0,0,0x0]", regions.Current); // never A's regions, never the baseline over an unknown set
        Assert.Null(window.TitleBar);

        // With no outside write since the record's capture (headless only: MAUI's install writes on a device), B's
        // removal writes the original baseline, never A's.
        var (quiet, quietRegions) = RegionWindow(Prior);
        var a2 = Bar(T);
        var b2 = Bar(B, "B");
        TitleBarRegions.Install(quiet, a2);
        TitleBarRegions.Install(quiet, b2);
        TitleBarRegions.Remove(quiet, a2);
        Assert.Equal(0, quietRegions.ReactorWrites);
        TitleBarRegions.Remove(quiet, b2);
        Assert.Equal(["reactor [4,2,20x20]"], quietRegions.Writes);
    }

    [Fact]
    public void WT2_BInheritsTheOriginalBaseline_EvenAfterReactorsOwnSubtractionChangedTheSetBeforeB()
    {
        // Baseline [Prior, T, L] (stale rects of earlier bars, W18.0) and no outside write at all (headless): A's slot
        // removal subtracts T, B replaces A, B's slot removal subtracts L (Reactor's last own write), and B's whole removal
        // restores the original baseline, never one captured when B came.
        var (window, regions) = RegionWindow(Prior, T, L);
        var a = Bar(T);
        var leading = new Button { Text = "B" };
        _platform.Rects[leading] = L;
        var b = new MauiTitleBar { LeadingContent = leading };
        TitleBarRegions.Install(window, a);
        RemoveTrailing(a);
        Assert.Equal("[4,2,20x20 40,0,32x32]", regions.Current);
        TitleBarRegions.Install(window, b);
        TitleBarRegions.Remove(window, a);
        var proven = TitleBarRegions.Prove(leading);
        b.LeadingContent = null;
        TitleBarRegions.SlotRemoved(b, proven);
        Assert.Equal("[4,2,20x20]", regions.Current);
        TitleBarRegions.Remove(window, b);
        Assert.Equal("[4,2,20x20 570,0,32x32 40,0,32x32]", regions.Current);
    }

    [Fact]
    public void WT2_ADelayedCleanup_NeverSubtracts_EvenARectTheNewOwnerShares()
    {
        // W18.8: a newer bar's rect can equal an older one's by value; A's late cleanup must not take B's.
        var (window, regions) = RegionWindow();
        var a = Bar(T);
        var b = Bar(T, "B");
        TitleBarRegions.Install(window, a);
        regions.Outside(Z, T);
        TitleBarRegions.Install(window, b);
        regions.Outside(Z, T);
        TitleBarRegions.Remove(window, a);
        Assert.Equal(0, regions.ReactorWrites);
        Assert.Equal("[0,0,0x0 570,0,32x32]", regions.Current);
        Assert.Same(b, window.TitleBar);
    }

    [Fact]
    public void WT2_AForeignWrite_AnUnrelatedLayout_SlotRemoval_WholeRemoval_LeaveTheForeignRects_AndWriteNoBaseline()
    {
        var (window, regions) = RegionWindow(Prior);
        var bar = Bar(T);
        TitleBarRegions.Install(window, bar);
        regions.Outside(Z, Z, T);
        regions.Outside(Z, Z, T, Foreign);
        regions.Outside(Z, Z, T, Foreign); // an unrelated layout: MAUI rewrites the same set
        RemoveTrailing(bar);
        TitleBarRegions.Remove(window, bar);
        Assert.All(regions.Writes.Where(w => w.StartsWith("reactor", StringComparison.Ordinal)), w => Assert.Contains("100,2,10x10", w));
        Assert.DoesNotContain(regions.Writes, w => w == "reactor [4,2,20x20]");
        Assert.Equal("[0,0,0x0 0,0,0x0 100,2,10x10]", regions.Current);
    }

    [Fact]
    public void WT2_RestoreEligibility_AForeignWriteThenSlotAndWholeRemoval_NeverMakesTheSetRestorable()
    {
        var (window, regions) = RegionWindow(Prior);
        var bar = Bar(T);
        TitleBarRegions.Install(window, bar);
        regions.Outside(Prior, T, Foreign); // the first outside write ends Restorable
        Assert.False(TitleBarRegions.Inspect(window).Restorable);
        RemoveTrailing(bar); // Reactor's subtraction over an unknown set: Restorable stays false
        Assert.False(TitleBarRegions.Inspect(window).Restorable);
        TitleBarRegions.Remove(window, bar);
        Assert.Equal("[4,2,20x20 100,2,10x10]", regions.Current);
        Assert.Equal(["reactor [4,2,20x20 100,2,10x10]"], regions.Writes.Where(w => w.StartsWith("reactor", StringComparison.Ordinal)));
    }

    [Fact]
    public void WT2_DurableRepair_OneExactSubtractionPerOutsideRewrite_NoneForItsOwnNotification_NoneAfterRetirement()
    {
        var (window, regions) = RegionWindow();
        var bar = Bar(T);
        TitleBarRegions.Install(window, bar);
        regions.Outside(Z, Z, T, Foreign);
        RemoveTrailing(bar);
        Assert.Equal(1, regions.ReactorWrites);

        // MAUI's next layout rewrites the stale rect (W26.9).
        regions.Outside(Z, Z, T, Foreign);
        Assert.Equal(2, regions.ReactorWrites); // one repair, not one per notification of its own write
        Assert.Equal("[0,0,0x0 0,0,0x0 100,2,10x10]", regions.Current);

        // An outside write without the stale rect: nothing to repair.
        regions.Outside(Z, Z, Foreign);
        Assert.Equal(2, regions.ReactorWrites);

        // Filling the slot again ends the repair (MAUI recomputes, W26.10).
        bar.TrailingContent = new Button { Text = "T2" };
        TitleBarRegions.SlotFilled(bar);
        regions.Outside(Z, Z, T);
        Assert.Equal(2, regions.ReactorWrites);

        // After retirement (whole removal) an outside write triggers nothing.
        RemoveTrailing(bar);
        TitleBarRegions.Remove(window, bar);
        var written = regions.ReactorWrites;
        regions.Outside(Z, Z, T);
        Assert.Equal(written, regions.ReactorWrites);
        Assert.False(TitleBarRegions.Inspect(window).Exists);
    }

    [Fact]
    public void WT2_PositiveControls_TheStaleRectGoesExactly_AndTheBaselineReturnsOverReactorsOwnSet()
    {
        var (window, regions) = RegionWindow(Prior);
        var bar = new MauiTitleBar { LeadingContent = new Button { Text = "L" }, TrailingContent = new Button { Text = "T" } };
        _platform.RectsByText["L"] = L;
        _platform.RectsByText["T"] = T;
        TitleBarRegions.Install(window, bar);
        regions.Outside(L, Z, T);
        RemoveTrailing(bar);
        Assert.Equal("[40,0,32x32 0,0,0x0]", regions.Current); // the stale rect gone, the rest kept

        // The baseline returns when the set is still restorable and exactly Reactor's (no outside write at all).
        var (quiet, quietRegions) = RegionWindow(Prior);
        var quietBar = Bar(T);
        TitleBarRegions.Install(quiet, quietBar);
        Assert.True(TitleBarRegions.Inspect(quiet).Restorable);
        TitleBarRegions.Remove(quiet, quietBar);
        Assert.Equal(["reactor [4,2,20x20]"], quietRegions.Writes);
    }

    [Fact]
    public void WT2_TheWindowsDestroying_DropsTheRecord_AndItsRepair()
    {
        var (window, regions) = RegionWindow();
        var bar = Bar(T);
        TitleBarRegions.Install(window, bar);
        regions.Outside(Z, T);
        RemoveTrailing(bar);
        ((IWindow)window).Destroying();
        Assert.False(TitleBarRegions.Inspect(window).Exists);
        var written = regions.ReactorWrites;
        regions.Outside(Z, T);
        Assert.Equal(written, regions.ReactorWrites);
    }

    [Fact]
    public void WT2_ThePortal_TellsTheRegionsAboutItsSlots()
    {
        var window = BarWindow(new("Title", Trailing: true, Second: false), out var render);
        var regions = new FakeRegions();
        _platform.Windows[window] = regions;
        _platform.RectsByText["T"] = T;
        // The record was created at mount without regions; a fresh one with them: reinstall through a hide and show.
        render(new("Title", Trailing: true, Second: false, Show: false));
        render(new("Title", Trailing: true, Second: false));
        regions.Outside(Z, Z, T);
        render(new("Title", Trailing: false, Second: false));
        Assert.Equal("[0,0,0x0 0,0,0x0]", regions.Current);
        regions.Outside(Z, Z, T); // MAUI's stale rewrite
        Assert.Equal("[0,0,0x0 0,0,0x0]", regions.Current);
        render(new("Title", Trailing: true, Second: false));
        regions.Outside(Z, Z, T);
        Assert.Equal("[0,0,0x0 0,0,0x0 570,0,32x32]", regions.Current); // a filled slot is MAUI's again
    }
}
