using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiButton = Microsoft.Maui.Controls.Button;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MauiStack = Microsoft.Maui.Controls.VerticalStackLayout;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 905 §2.9: Android's theme-derived defaults, against a stub platform.</summary>
[Collection(nameof(GlobalLookState))]
public sealed class AndroidDefaultsTests : IDisposable
{
    private readonly ThemeSource _source = ThemeSource.ForTests(AppTheme.Light);
    private readonly StubPlatform _platform = new();
    private readonly AndroidDefaults _defaults;

    public AndroidDefaultsTests() => _defaults = AndroidDefaults.ForTests(_platform)!;

    public void Dispose()
    {
        AndroidDefaults.ForTests(null);
        ReactorTheme.ResetForTests();
        ThemeSource.ForTests(AppTheme.Light);
    }

    /// <summary>A connected handler stand-in: the context it builds references on, and whether it is connected.</summary>
    public sealed class StubHandler(IView view, object context)
    {
        public IView View { get; } = view;
        public object Context { get; } = context;
        public bool Connected { get; set; } = true;
    }

    internal sealed record Reference(DefaultKey Key, object Context, long Generation);

    private sealed class StubPlatform : IDefaultsPlatform
    {
        public List<(StubHandler Handler, DefaultKey Key, Reference List)> Written { get; } = [];
        public int Built;

        public object? ContextOf(object handler) => ((StubHandler)handler).Context;

        public bool IsConnected(object handler, IView view) => handler is StubHandler { Connected: true } h && ReferenceEquals(h.View, view);

        // Each view's current handler: the one it was last connected to (MAUI assigns a view's handler before mapping).
        public Dictionary<IView, StubHandler> Current { get; } = new(ReferenceEqualityComparer.Instance);

        public object? HandlerOf(IView view) => Current.GetValueOrDefault(view);

        public object Reference(DefaultKey key, object context)
        {
            Built++;
            if (key == DefaultKey.PageBackground) return PageReference ?? new Reference(key, context, ThemeSource.Current.Read().Generation);
            return new Reference(key, context, ThemeSource.Current.Read().Generation);
        }

        public void Write(object handler, DefaultKey key, object list) => Written.Add(((StubHandler)handler, key, (Reference)list));

        // Rule 8: each page handler's window (null: not in one), what each page shows, and the pages watched for attach.
        public Dictionary<StubHandler, PageWindow?> Windows { get; } = [];
        public Dictionary<StubHandler, object?> Shown { get; } = [];
        public List<(StubHandler Handler, object? Color)> Shows { get; } = [];
        public HashSet<StubHandler> Watched { get; } = [];
        public object? PageReference { get; set; }
        public Func<StubHandler, Exception?> ShowFails { get; set; } = static _ => null;

        public PageWindow? WindowOf(object handler) => Windows.GetValueOrDefault((StubHandler)handler, new PageWindow(Stale: true, ThemeDefault: true, Covered: false));

        public bool ShowOnPage(object handler, object? color, bool modal)
        {
            var stub = (StubHandler)handler;
            if (ShowFails(stub) is { } error) throw error;
            if (Equals(Shown.GetValueOrDefault(stub), color)) return false;
            Shown[stub] = color;
            Shows.Add((stub, color));
            return true;
        }

        public void RepairOnAttach(object handler, ContentPage page) => Watched.Add((StubHandler)handler);
    }

    private static readonly object ContextA = new();
    private static readonly object ContextB = new();

    private (TestHost Host, IList<IView> Views) Mount(bool direct, Element tree)
    {
        var host = new TestHost(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry()).Render(tree);
        return (host, (IList<IView>)host.RootView!);
    }

    // A handler's first mappings, in the generation the view is inflated in (it adopts the handler).
    private StubHandler Connect(IView view, object? context = null)
    {
        var handler = new StubHandler(view, context ?? ContextA);
        _platform.Current[view] = handler;
        Remap(handler, view);
        return handler;
    }

    private void Remap(StubHandler handler, IView view)
    {
        foreach (var key in AndroidDefaults.KeysFor(view)) _defaults.OnMapped(handler, view, key);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AViewWithNoSource_IsWrittenInTheThemePass_AndAtLaterMappings(bool direct)
    {
        var (_, views) = Mount(direct, VStack(Label("a"), Button("b")));
        var label = Connect(views[0]);
        var button = Connect(views[1]);
        // Until the theme changes after inflation, MAUI's own restore is the current default: nothing is written,
        // however often MAUI maps (a Controls label re-maps its text color with every text change).
        Remap(label, views[0]);
        Assert.Empty(_platform.Written);

        _source.Announce(AppTheme.Dark);

        Assert.Equal([(label, DefaultKey.LabelText), (button, DefaultKey.ButtonText), (button, DefaultKey.ButtonTint)],
            _platform.Written.Select(w => (w.Handler, w.Key)).OrderBy(w => w.Key));
        Assert.All(_platform.Written, w => Assert.Equal(1L, w.List.Generation));

        // After the change, MAUI's mappings restore its stale cached default: each is repaired.
        _platform.Written.Clear();
        Remap(label, views[0]);
        Remap(button, views[1]);
        Assert.Equal(3, _platform.Written.Count);
    }

    [Fact]
    public void ADirectViewWithAValue_IsNotWritten()
    {
        var (_, views) = Mount(true, VStack(Label("a").TextColor(Colors.Red), Button("b").BackgroundColor(Colors.Red)));
        Connect(views[0]);
        Connect(views[1]);
        _source.Announce(AppTheme.Dark);
        // Only the button's text has no value.
        Assert.Equal([DefaultKey.ButtonText], _platform.Written.Select(w => w.Key));
    }

    [Fact]
    public void AControlsViewWithAnyMauiSource_IsNeverWritten()
    {
        var implicitHost = Mount(false, VStack(Label("implicit")));
        var implicitLabel = (MauiLabel)implicitHost.Views[0];
        ((MauiStack)implicitHost.Host.RootView!).Resources.Add(new Style(typeof(MauiLabel)) { Setters = { new Setter { Property = MauiLabel.TextColorProperty, Value = Colors.Green } } });
        var (_, views) = Mount(false, VStack(
            Label("explicit").Set<LabelElement, MauiLabel>(l => l.Style = new Style(typeof(MauiLabel)) { Setters = { new Setter { Property = MauiLabel.TextColorProperty, Value = Colors.Green } } }),
            Label("binding").Set<LabelElement, MauiLabel>(l => l.SetAppThemeColor(MauiLabel.TextColorProperty, Colors.Black, Colors.White)),
            Label("none")));
        var handlers = new[] { Connect(implicitLabel), Connect(views[0]), Connect(views[1]) };
        var none = Connect(views[2]);
        _source.Announce(AppTheme.Dark);
        _platform.Written.Clear();
        Remap(handlers[0], implicitLabel);
        Remap(handlers[1], views[0]);
        Remap(handlers[2], views[1]);
        Assert.Empty(_platform.Written);
        // Positive control: the label with no source.
        Remap(none, views[2]);
        Assert.Single(_platform.Written);
    }

    [Fact]
    public void AReactorOverrideClearedBackToAStyle_IsNotRepaired()
    {
        var host = new TestHost(MauiHandlers.CreateRegistry());
        host.Render(VStack(Label("a").TextColor(Colors.Red), Label("b").TextColor(Colors.Red)));
        var stack = (MauiStack)host.RootView!;
        var styled = (MauiLabel)stack[0];
        var plain = (MauiLabel)stack[1];
        styled.Style = new Style(typeof(MauiLabel)) { Setters = { new Setter { Property = MauiLabel.TextColorProperty, Value = Colors.Green } } };
        var styledHandler = Connect(styled);
        var plainHandler = Connect(plain);
        _source.Announce(AppTheme.Dark);
        Assert.Empty(_platform.Written);

        host.Render(VStack(Label("a"), Label("b")));
        _defaults.OnMapped(styledHandler, styled, DefaultKey.LabelText);
        _defaults.OnMapped(plainHandler, plain, DefaultKey.LabelText);

        Assert.Equal(Colors.Green, styled.TextColor);
        // Positive control: cleared with no style, repaired.
        Assert.Equal([plainHandler], _platform.Written.Select(w => w.Handler));
    }

    [Fact]
    public void AFirstRepair_WritesTheCurrentGenerationsReference_AfterASetterReleasesTheProperty()
    {
        // (F1 a) A view mounted while a setter supplies the property; a theme change while it holds; then released.
        var (_, views) = Mount(false, VStack(Label("a")));
        var label = (MauiLabel)views[0];
        label.Style = new Style(typeof(MauiLabel)) { Setters = { new Setter { Property = MauiLabel.TextColorProperty, Value = Colors.Yellow } } };
        var handler = Connect(label);
        _source.Announce(AppTheme.Dark);
        Assert.Empty(_platform.Written);

        label.Style = null;
        _defaults.OnMapped(handler, label, DefaultKey.LabelText);

        var write = Assert.Single(_platform.Written);
        Assert.Equal(_source.Read().Generation, write.List.Generation);
    }

    [Fact]
    public void NoRetainedList_IsReplayed_AfterASetterHeldThePropertyAcrossAChange()
    {
        // (F1 b) Repaired in Dark; a setter takes over; Dark → Light while it holds; released: Light's reference.
        var (_, views) = Mount(false, VStack(Label("a")));
        var label = (MauiLabel)views[0];
        var handler = Connect(label);
        _source.Announce(AppTheme.Dark);
        var dark = _platform.Written[^1].List;
        label.Style = new Style(typeof(MauiLabel)) { Setters = { new Setter { Property = MauiLabel.TextColorProperty, Value = Colors.Yellow } } };
        _platform.Written.Clear();
        _source.Announce(AppTheme.Light);
        Assert.Empty(_platform.Written);

        label.Style = null;
        _defaults.OnMapped(handler, label, DefaultKey.LabelText);

        var light = Assert.Single(_platform.Written).List;
        Assert.NotEqual(dark, light);
        Assert.Equal(2L, light.Generation);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnUnmountedView_OrAnotherHandler_IsNotWritten(bool direct)
    {
        // (F1 c)
        var host = new TestHost(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry());
        host.Render(VStack(Label("a").WithKey("a"), Label("b").WithKey("b")));
        var stack = (IList<IView>)host.RootView!;
        var gone = stack[0];
        var kept = stack[1];
        var goneHandler = Connect(gone);
        var keptHandler = Connect(kept);
        _source.Announce(AppTheme.Dark);
        _platform.Written.Clear();

        host.Render(VStack(Label("b").WithKey("b")));
        Assert.False(_defaults.IsRegistered(gone));
        Assert.Same(kept, stack[0]);
        _defaults.OnMapped(goneHandler, gone, DefaultKey.LabelText);
        // A different handler than the one the view was registered with: nothing.
        _defaults.OnMapped(new StubHandler(kept, ContextA), kept, DefaultKey.LabelText);
        // A disconnected handler: nothing.
        keptHandler.Connected = false;
        _defaults.OnMapped(keptHandler, kept, DefaultKey.LabelText);
        Assert.Empty(_platform.Written);

        keptHandler.Connected = true;
        _defaults.OnMapped(keptHandler, kept, DefaultKey.LabelText);
        Assert.Single(_platform.Written);
    }

    [Fact]
    public void ADirectView_AdoptsAReplacedHandler_AndAHandlerDetachEndsItsRegistration()
    {
        var host = new TestHost(DirectHandlers.CreateRegistry());
        host.Render(VStack(Label("a")));
        var label = (DirectLabel)((IList<IView>)host.RootView!)[0];
        Connect(label);
        // The view's handler is replaced: the next handler's first mapping adopts it, in its inflation generation.
        label.Handler = new DirectLabelHandler();
        var next = Connect(label);
        _source.Announce(AppTheme.Dark);
        Assert.Equal([next], _platform.Written.Select(w => w.Handler));

        // A handler replaced after the change inflates its view in the current generation: its first mappings write
        // nothing (the old adoption's generation isn't kept).
        _platform.Written.Clear();
        label.Handler = new DirectLabelHandler();
        next = Connect(label);
        Assert.Empty(_platform.Written);
        // Positive control: its later mappings after another change are repaired, the same handler announced again
        // keeping its adoption.
        _source.Announce(AppTheme.Light);
        _platform.Written.Clear();
        label.Handler = label.Handler;
        Remap(next, label);
        Assert.Equal([next], _platform.Written.Select(w => w.Handler));

        label.Handler = null;
        Assert.False(_defaults.IsRegistered(label));
        _platform.Written.Clear();
        _defaults.OnMapped(next, label, DefaultKey.LabelText);
        Assert.Empty(_platform.Written);
    }

    // Premise 6 (i): adopting a direct view's handler allocates nothing per view (the generation's record is shared).
    [Fact]
    public void ADirectViewsAdoption_AllocatesNothingPerView()
    {
        const int Count = 500;
        var (warmHost, warm) = Mount(true, VStack(Label("warm")));
        Connect(warm[0]);
        var (host, views) = Mount(true, VStack([.. Enumerable.Range(0, Count).Select(i => Label($"{i}"))]));
        var handlers = views.Select(view => _platform.Current[view] = new StubHandler(view, ContextA)).ToArray();

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < Count; i++) _defaults.OnMapped(handlers[i], views[i], DefaultKey.LabelText);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Positive control: every view was adopted (a theme change repairs each).
        _source.Announce(AppTheme.Dark);
        Assert.Equal(Count + 1, _platform.Written.Count);
        Assert.True(allocated < 1024, $"{allocated} B for {Count} adoptions");
        GC.KeepAlive(warmHost);
        GC.KeepAlive(host);
    }

    // A root that mounts and unmounts with no theme change keeps its resolver list bounded by its live hosts (the
    // unmounted ones aren't kept alive until the next theme pass).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARootRemountingWithNoThemeChange_KeepsItsHostListBounded(bool direct)
    {
        const int Count = 100;
        var host = new TestHost(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry());
        for (var round = 0; round < 10; round++)
        {
            host.Render(VStack([.. Enumerable.Range(0, Count).Select(i => Label($"{i}").WithKey($"{round}/{i}"))]));
            Assert.Equal(Count, _defaults.RegisteredCount);
            host.Render(Button("none"));
        }
        Assert.InRange(host.Root.DefaultHostSlotsForTests, 1, 2 * Count + 33);

        // Positive control: a theme pass still repairs exactly the live hosts.
        host.Render(VStack([.. Enumerable.Range(0, Count).Select(i => Label($"{i}"))]));
        var views = (IList<IView>)host.RootView!;
        foreach (var view in views) Connect(view);
        _source.Announce(AppTheme.Dark);
        Assert.Equal(Count, _platform.Written.Count);
    }

    [Fact]
    public void Snapshots_AreKeyedByContext_AndDroppedByANewGeneration()
    {
        var (_, views) = Mount(false, VStack(Label("a"), Label("b"), Label("c")));
        Connect(views[0], ContextA);
        Connect(views[1], ContextA);
        Connect(views[2], ContextB);
        Assert.Equal(0, _platform.Built);

        _source.Announce(AppTheme.Dark);
        Assert.Equal(2, _platform.Built);

        _source.Announce(AppTheme.Light);
        Assert.Equal(4, _platform.Built);
    }

    // ── Rule 8: the page behind the repaired views ─────────────────────────────

    private (ContentPage Page, StubHandler Handler) ConnectPage(ContentPage page, PageWindow? window = null, bool inWindow = true)
    {
        var handler = new StubHandler(page, ContextA);
        _platform.Current[page] = handler;
        if (window is not null || !inWindow) _platform.Windows[handler] = window;
        _defaults.OnPageMapped(handler, page);
        return (page, handler);
    }

    private ContentPage MountPage(bool direct, Element? page = null) =>
        (ContentPage)new TestHost(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry()).Render(page ?? Page("p", Label("a"))).RootView!;

    private object? ShownOn(StubHandler handler) => _platform.Shown.GetValueOrDefault(handler);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APageReactorCreates_ShowsTheThemeColor_OnlyWhileItsWindowIsStale(bool direct)
    {
        var (page, handler) = ConnectPage(MountPage(direct), new PageWindow(Stale: false, ThemeDefault: true, Covered: false));
        // Its window is current (no runtime change since it was inflated): nothing is shown, as plain MAUI's page.
        Assert.Empty(_platform.Shows);
        Assert.Contains(handler, _platform.Watched);

        // A runtime change: the window is stale, and the pass shows the current generation's reference.
        _platform.Windows[handler] = new PageWindow(Stale: true, ThemeDefault: true, Covered: false);
        var writes = _defaults.Writes;
        _source.Announce(AppTheme.Dark);
        var shown = Assert.IsType<Reference>(ShownOn(handler));
        Assert.Equal((DefaultKey.PageBackground, 1L), (shown.Key, shown.Generation));
        Assert.Equal(writes + 1, _defaults.Writes);

        // Back to the theme the window was inflated in: Reactor's color is taken back.
        _platform.Windows[handler] = new PageWindow(Stale: false, ThemeDefault: true, Covered: false);
        _source.Announce(AppTheme.Light);
        Assert.Null(ShownOn(handler));
        Assert.Equal([shown, null], _platform.Shows.Select(s => s.Color));

        // Another handler's late mapping, or a disconnected handler, does nothing.
        _platform.Windows[handler] = new PageWindow(Stale: true, ThemeDefault: true, Covered: false);
        _defaults.OnPageMapped(new StubHandler(page, ContextA), page);
        handler.Connected = false;
        _defaults.OnPageMapped(handler, page);
        Assert.Equal(2, _platform.Shows.Count);
    }

    // H1/M2: a window the app set (a color, or a background that isn't one), a window whose theme background isn't a color,
    // and a container's own background are never painted over, even when stale; a page not in a window yet waits for it.
    [Theory]
    [InlineData("app window")]
    [InlineData("theme not a color")]
    [InlineData("covered")]
    [InlineData("not in a window")]
    public void APageIsNotPainted_OverAnAppOrContainerBackground_OrOutsideAWindow(string @case)
    {
        var window = @case switch
        {
            "app window" => new PageWindow(Stale: true, ThemeDefault: false, Covered: false),
            "covered" => new PageWindow(Stale: true, ThemeDefault: true, Covered: true),
            "not in a window" => (PageWindow?)null,
            _ => new PageWindow(Stale: true, ThemeDefault: true, Covered: false),
        };
        if (@case == "theme not a color") _platform.PageReference = AndroidDefaults.NotAColor;
        var (page, handler) = ConnectPage(MountPage(false), window, inWindow: window is not null);
        _source.Announce(AppTheme.Dark);
        Assert.DoesNotContain(_platform.Shows, s => s.Color is not null);
        Assert.Contains(handler, _platform.Watched);

        // Positive control: the same page, in a stale window of its theme's color, not covered, is painted (at its next
        // attach, with the next generation's reference).
        _platform.PageReference = null;
        _platform.Windows[handler] = new PageWindow(Stale: true, ThemeDefault: true, Covered: false);
        _source.Announce(AppTheme.Light);
        _defaults.OnPageAttached(page);
        Assert.IsType<Reference>(ShownOn(handler));
    }

    // Verification round 1: a modal page shows its own background (MAUI gives it the theme's window background when it is
    // pushed), so it is kept at the current theme's whatever the activity's window shows; the platform leaves it when it
    // already shows that color. Covered or app-set, it isn't.
    [Fact]
    public void AModalPage_IsGivenTheCurrentReference_EvenWithTheActivitysWindowCurrent()
    {
        var (page, handler) = ConnectPage(MountPage(false), new PageWindow(Stale: false, ThemeDefault: true, Covered: false, Modal: true));
        Assert.IsType<Reference>(ShownOn(handler));

        var (_, covered) = ConnectPage(MountPage(false), new PageWindow(Stale: false, ThemeDefault: true, Covered: true, Modal: true));
        Assert.Null(ShownOn(covered));
        page.BackgroundColor = Colors.Yellow;
        _defaults.OnPageMapped(handler, page);
        Assert.Null(ShownOn(handler));
    }

    public static TheoryData<string> PageBackgroundSources => ["color", "brush", "image", "element", "cleared to null"];

    [Theory]
    [MemberData(nameof(PageBackgroundSources))]
    public void APageWithABackgroundFromAnySource_OrOneReactorDidntCreate_IsNeverPainted(string source)
    {
        var page = MountPage(false, source == "element" ? Page("p", Label("a")) with { BackgroundColor = Colors.Yellow } : null);
        var plain = new ContentPage();
        var (_, handler) = ConnectPage(page);
        var (_, plainHandler) = ConnectPage(plain);
        if (source == "element") Assert.Null(ShownOn(handler));
        else Assert.IsType<Reference>(ShownOn(handler));
        Assert.DoesNotContain(_platform.Shows, s => s.Handler == plainHandler);

        // L2: a source taking the page's background over takes Reactor's color back (MAUI may leave it: a null color).
        switch (source)
        {
            case "color": page.BackgroundColor = Colors.Yellow; break;
            case "brush": page.Background = new SolidColorBrush(Colors.Yellow); break;
            case "image": page.BackgroundImageSource = ImageSource.FromFile("bg.png"); break;
            case "cleared to null": page.BackgroundColor = null; break;
        }
        _defaults.OnPageMapped(handler, page);
        _source.Announce(AppTheme.Dark);
        _defaults.OnPageMapped(plainHandler, plain);
        if (source == "element") Assert.DoesNotContain(_platform.Shows, s => s.Handler == handler);
        else Assert.Null(_platform.Shows.Where(s => s.Handler == handler).Select(s => s.Color).Last());
        Assert.Null(ShownOn(handler));
        Assert.DoesNotContain(_platform.Shows, s => s.Handler == plainHandler);
    }

    // M3: a ReactorPage (Reactor's page for hosting a tree in an app's own navigation) is a page Reactor creates.
    [Fact]
    public void AReactorPage_IsTracked_AndAnAppSetBackgroundOnItIsKept()
    {
        var hosted = new ReactorPage(Label("a"), services: TestServices.Empty);
        var colored = new ReactorPage(Label("b"), services: TestServices.Empty) { BackgroundColor = Colors.Yellow };
        var (_, handler) = ConnectPage(hosted);
        var (_, coloredHandler) = ConnectPage(colored);
        Assert.IsType<Reference>(ShownOn(handler));
        Assert.Null(ShownOn(coloredHandler));
    }

    // H3: a ReactorPage whose services come with its window is mapped before its root mounts, so before the first root
    // starts the resolver and installs the mapping hook: the start repairs the pages already connected.
    [Fact]
    public void TheResolversStart_RepairsAPageConnectedBeforeIt()
    {
        AndroidDefaults.ResetForTests();
        ReactorTheme.ResetForTests();
        var platform = new StubPlatform();
        AndroidDefaults.StartPlatform = () => platform;
        // No services yet: its root mounts when MAUI connects it, after its first mappings.
        var page = new ReactorPage(Label("a"));
        var handler = new StubHandler(page, ContextA);
        platform.Current[page] = handler;
        Assert.Null(AndroidDefaults.Current);

        AndroidDefaults.EnsureStarted();
        Assert.IsType<Reference>(platform.Shown.GetValueOrDefault(handler));
    }

    // M1: one sweep of the tracked pages per theme generation, however many roots pass; only real changes count as writes;
    // a page that throws is its root's failure, and the other pages are still repaired.
    [Fact]
    public void Pages_AreRepairedOncePerGeneration_AndEachPageIsItsOwnBoundary()
    {
        // A fails with a handler on its root that itself throws, C fails with none (neither must throw), and B, tracked
        // last (the sweep visits pages in the order they were tracked), is repaired after both.
        var hostA = new TestHost(MauiHandlers.CreateRegistry()).Render(Page("a", Label("a")));
        var hostC = new TestHost(MauiHandlers.CreateRegistry()).Render(Page("c", Label("c")));
        var hostB = new TestHost(MauiHandlers.CreateRegistry()).Render(Page("b", Label("b")));
        var failures = new List<Exception>();
        hostA.Root.UnhandledException += failures.Add;
        hostA.Root.UnhandledException += _ => throw new InvalidOperationException("a throwing subscriber");
        var pageA = (ContentPage)hostA.RootView!;
        var pageC = (ContentPage)hostC.RootView!;
        var current = new PageWindow(Stale: false, ThemeDefault: true, Covered: false);
        var (_, a) = ConnectPage(pageA, current);
        var (_, c) = ConnectPage(pageC, current);
        var (_, b) = ConnectPage((ContentPage)hostB.RootView!, current);
        var writes = _defaults.Writes;
        var built = _platform.Built;
        _defaults.OnPageMapped(a, pageA);
        Assert.Equal(writes, _defaults.Writes);

        _platform.Windows[a] = _platform.Windows[b] = _platform.Windows[c] = new PageWindow(Stale: true, ThemeDefault: true, Covered: false);
        var boomA = new InvalidOperationException("page a");
        var boomC = new InvalidOperationException("page c");
        _platform.ShowFails = h => h == a ? boomA : h == c ? boomC : null;
        _source.Announce(AppTheme.Dark);
        Assert.Equal([boomA], failures);
        Assert.Single(_platform.Shows, s => s.Handler == b);
        Assert.Equal(writes + 1, _defaults.Writes);
        Assert.Equal(built + 1, _platform.Built);
        // A cosmetic failure leaves both trees mounted.
        Assert.Same(pageA, hostA.RootView);
        Assert.Same(pageC, hostC.RootView);
        Assert.NotNull(pageA.Content);
        Assert.NotNull(pageC.Content);

        // The attach callback (Java's) doesn't throw either.
        _defaults.OnPageAttached(pageC);

        // Both roots passed: still one sweep.
        _platform.ShowFails = static _ => null;
        _defaults.RepairPages(ThemeSource.Current.Read().Generation);
        Assert.DoesNotContain(_platform.Shows, s => s.Handler == a);
    }

    [Fact]
    public void TheOptOut_IsReadOnce_AtTheFirstMount()
    {
        // Off: no resolver, though the platform could make one.
        AndroidDefaults.ResetForTests();
        AndroidDefaults.StartPlatform = () => new StubPlatform();
        ReactorTheme.ResetForTests();
        ReactorTheme.ResolveAndroidDefaults = false;
        new TestHost(MauiHandlers.CreateRegistry()).Render(Label("a"));
        Assert.Null(AndroidDefaults.Current);
        Assert.Throws<InvalidOperationException>(() => ReactorTheme.ResolveAndroidDefaults = true);
        // Setting the value it already has doesn't throw.
        ReactorTheme.ResolveAndroidDefaults = false;

        // On (the positive control): the first mount starts one, and later mounts keep it.
        AndroidDefaults.ResetForTests();
        AndroidDefaults.StartPlatform = () => new StubPlatform();
        ReactorTheme.ResetForTests();
        new TestHost(MauiHandlers.CreateRegistry()).Render(Label("a"));
        var started = AndroidDefaults.Current;
        Assert.NotNull(started);
        new TestHost(MauiHandlers.CreateRegistry()).Render(Label("b"));
        Assert.Same(started, AndroidDefaults.Current);
        Assert.Throws<InvalidOperationException>(() => ReactorTheme.ResolveAndroidDefaults = false);

        // Off Android the platform makes none, whatever the setting.
        AndroidDefaults.ResetForTests();
        ReactorTheme.ResetForTests();
        new TestHost(MauiHandlers.CreateRegistry()).Render(Label("c"));
        Assert.Null(AndroidDefaults.Current);
    }
}
