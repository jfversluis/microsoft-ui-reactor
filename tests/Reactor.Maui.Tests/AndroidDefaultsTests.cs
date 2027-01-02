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
            return new Reference(key, context, ThemeSource.Current.Read().Generation);
        }

        public void Write(object handler, DefaultKey key, object list) => Written.Add(((StubHandler)handler, key, (Reference)list));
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

    // Rule 8: a page Reactor creates, with no background, is written in the theme pass and after MAUI maps its background
    // (the platform decides whether the window behind it is stale); a background from any source, or a page Reactor
    // didn't create, never is.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APageReactorCreates_WithNoBackground_IsWrittenInThePassAndAtItsMapping(bool direct)
    {
        var host = new TestHost(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry()).Render(Page("p", Label("a")));
        var page = (ContentPage)host.RootView!;
        var handler = new StubHandler(page, ContextA);
        _platform.Current[page] = handler;

        _defaults.OnPageMapped(handler, page);
        Assert.Equal([(handler, DefaultKey.PageBackground)], _platform.Written.Select(w => (w.Handler, w.Key)));

        _platform.Written.Clear();
        _source.Announce(AppTheme.Dark);
        var written = Assert.Single(_platform.Written, w => w.Key == DefaultKey.PageBackground);
        Assert.Same(handler, written.Handler);
        Assert.Equal(1L, written.List.Generation);

        // Another handler's late mapping, or a disconnected handler, writes nothing.
        _platform.Written.Clear();
        _defaults.OnPageMapped(new StubHandler(page, ContextA), page);
        handler.Connected = false;
        _defaults.OnPageMapped(handler, page);
        _source.Announce(AppTheme.Light);
        Assert.DoesNotContain(_platform.Written, w => w.Key == DefaultKey.PageBackground);
    }

    public static TheoryData<string> PageBackgroundSources => ["color", "brush", "image", "element"];

    [Theory]
    [MemberData(nameof(PageBackgroundSources))]
    public void APageWithABackgroundFromAnySource_OrOneReactorDidntCreate_IsNeverWritten(string source)
    {
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(source == "element"
            ? Page("p", Label("a")) with { BackgroundColor = Colors.Yellow }
            : Page("p", Label("a")));
        var page = (ContentPage)host.RootView!;
        switch (source)
        {
            case "color": page.BackgroundColor = Colors.Yellow; break;
            case "brush": page.Background = new SolidColorBrush(Colors.Yellow); break;
            case "image": page.BackgroundImageSource = ImageSource.FromFile("bg.png"); break;
        }
        var plain = new ContentPage();
        var handler = new StubHandler(page, ContextA);
        var plainHandler = new StubHandler(plain, ContextA);
        _platform.Current[page] = handler;
        _platform.Current[plain] = plainHandler;

        _defaults.OnPageMapped(handler, page);
        _defaults.OnPageMapped(plainHandler, plain);
        _source.Announce(AppTheme.Dark);
        Assert.DoesNotContain(_platform.Written, w => w.Key == DefaultKey.PageBackground);

        // Positive control: the same page, its background cleared, is written at its next mapping.
        page.ClearValue(VisualElement.BackgroundColorProperty);
        page.ClearValue(VisualElement.BackgroundProperty);
        page.ClearValue(Microsoft.Maui.Controls.Page.BackgroundImageSourceProperty);
        _defaults.OnPageMapped(handler, page);
        Assert.Equal([handler], _platform.Written.Where(w => w.Key == DefaultKey.PageBackground).Select(w => w.Handler));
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
