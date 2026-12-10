using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Native dependency properties, headless: local values per (native, property), with synchronous change callbacks.</summary>
internal sealed class FakeNativeValues : INativeValuePort
{
    public static readonly object UnsetMarker = new();

    private readonly Dictionary<(object, object), object> _local = [];
    private readonly Dictionary<(object, object), List<Action>> _watchers = [];

    public List<string> Writes { get; } = [];

    public object Unset => UnsetMarker;

    public object ReadLocal(object native, object property) => _local.TryGetValue((native, property), out var value) ? value : UnsetMarker;

    public void Write(object native, object property, object value)
    {
        _local[(native, property)] = value;
        Writes.Add($"{native}.{property} = {value}");
        Raise(native, property);
    }

    public void Clear(object native, object property)
    {
        _local.Remove((native, property));
        Writes.Add($"{native}.{property} cleared");
        Raise(native, property);
    }

    public int Watchers(object native, object property) => _watchers.TryGetValue((native, property), out var list) ? list.Count : 0;

    public IDisposable Watch(object native, object property, Action changed)
    {
        if (!_watchers.TryGetValue((native, property), out var list)) _watchers[(native, property)] = list = [];
        list.Add(changed);
        return new Unwatch(() => list.Remove(changed));
    }

    private void Raise(object native, object property)
    {
        if (_watchers.TryGetValue((native, property), out var list))
            foreach (var watcher in list.ToArray()) watcher();
    }

    private sealed class Unwatch(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }
}

/// <summary>A native endpoint, named for the assertions.</summary>
internal sealed class NamedNative(string name)
{
    public override string ToString() => name;
}

/// <summary>Spec 908 §5.4–§5.5 (4g-2), headless: the restore rule (G-14), Windows' Tab order (WK), the menu bar's host diagnostic (WMB1b) and Windows' back (the title bar's back button).</summary>
public sealed class WindowsDesktopTests : IDisposable
{
    private sealed class WindowsLikePort : InteractionPort
    {
        public readonly FakeNativeValues Values = new();
        public readonly Dictionary<IView, object> Endpoints = new(ReferenceEqualityComparer.Instance);
        public readonly Dictionary<IView, Action> EndpointWatches = new(ReferenceEqualityComparer.Instance);

        public override bool WritesNativeTabOrder => true;

        public override bool MenuBarNeedsToolbarHost => true;

        public override INativeValuePort NativeValues => Values;

        public override object TabIndexProperty => "TabIndex";

        public override object IsTabStopProperty => "IsTabStop";

        public override object? FocusEndpoint(IView view)
        {
            if (!Endpoints.TryGetValue(view, out var endpoint)) Endpoints[view] = endpoint = new NamedNative(view is Entry { Text: { } text } ? text : "?");
            return endpoint;
        }

        public readonly Dictionary<IView, object> Scopes = new(ReferenceEqualityComparer.Instance);

        public override object? TabIndexScope(IView view, object endpoint) => Scopes.TryGetValue(view, out var scope) ? scope : null;

        public override IDisposable WatchEndpoint(IView view, Action changed)
        {
            EndpointWatches[view] = changed;
            return new Unwatch(() => EndpointWatches.Remove(view));
        }

        private sealed class Unwatch(Action dispose) : IDisposable
        {
            public void Dispose() => dispose();
        }
    }

    private readonly WindowsLikePort _port = new();

    public WindowsDesktopTests()
    {
        InteractionPort.Override = _port;
        TabOrder.ResetForTests();
        MenuBars.ResetForTests();
        NativeTabOrder.Writes = 0;
    }

    public void Dispose()
    {
        InteractionPort.Override = null;
        TabOrder.ResetForTests();
        MenuBars.ResetForTests();
        SystemBack.ResetRouting();
    }

    // ── G-14 / WCX2: the restore rule ───────────────────────────────────────

    [Fact]
    public void KA4_ALayoutAContentHostOrAScrollView_IsNeverAFocusEndpoint_AControlIs()
    {
        // Review M7: Windows took any WinUI Control as the endpoint, a ScrollView's ScrollViewer too; every port now asks this.
        Assert.True(FocusEndpoints.IsContainer(new Microsoft.Maui.Controls.ScrollView()));
        Assert.True(FocusEndpoints.IsContainer(new Microsoft.Maui.Controls.Border()));
        Assert.True(FocusEndpoints.IsContainer(new Microsoft.Maui.Controls.ContentView()));
        Assert.True(FocusEndpoints.IsContainer(new Microsoft.Maui.Controls.Grid()));
        Assert.False(FocusEndpoints.IsContainer(new Microsoft.Maui.Controls.Entry()));
        Assert.False(FocusEndpoints.IsContainer(new Microsoft.Maui.Controls.SearchBar()));
        Assert.False(FocusEndpoints.IsContainer(new Microsoft.Maui.Controls.Button()));
    }


    [Fact]
    public void WCX2_NoPriorValue_IsClearedBack_ACustomPriorIsWrittenBack_ANewerOwnerIsLeft()
    {
        var values = new FakeNativeValues();
        var native = new NamedNative("text");
        var reactors = new object();

        var none = OwnedNativeValue.Take(values, native, "ContextFlyout", reactors);
        Assert.Same(reactors, values.ReadLocal(native, "ContextFlyout"));
        none.Release();
        Assert.Same(FakeNativeValues.UnsetMarker, values.ReadLocal(native, "ContextFlyout")); // the default returns (W24.4)

        var custom = new object();
        values.Write(native, "ContextFlyout", custom);
        var over = OwnedNativeValue.Take(values, native, "ContextFlyout", reactors);
        over.Release();
        Assert.Same(custom, values.ReadLocal(native, "ContextFlyout")); // W24.2's loss avoided (W24.3)

        var owned = OwnedNativeValue.Take(values, native, "ContextFlyout", reactors);
        var newer = new object();
        values.Write(native, "ContextFlyout", newer); // the app's code, MAUI's mapper: a newer owner
        Assert.True(owned.Superseded);
        owned.Release();
        Assert.Same(newer, values.ReadLocal(native, "ContextFlyout"));
        Assert.Equal(0, values.Watchers(native, "ContextFlyout")); // every callback unregistered
    }

    [Fact]
    public void WCX2_AValueTypeIsOwnedByEquality_AndARewriteWhileOwnedIsNotANewerOwner()
    {
        var values = new FakeNativeValues();
        var native = new NamedNative("box");
        var owned = OwnedNativeValue.Take(values, native, "TabIndex", 3);
        owned.Rewrite(4);
        Assert.False(owned.Superseded);
        Assert.True(owned.Owned);
        owned.Release();
        Assert.Same(FakeNativeValues.UnsetMarker, values.ReadLocal(native, "TabIndex"));
    }

    // ── WK: Windows' Tab order ──────────────────────────────────────────────

    private sealed record OrderProps(int? A, bool? BStop, bool C);

    private sealed class OrderApp : Component<OrderProps>
    {
        public override Element Render()
        {
            var p = Props;
            var a = Entry("a");
            var b = Entry("b");
            return VStack(
                p.A is { } index ? a.TabIndex(index) : a,
                p.BStop is { } stop ? b.IsTabStop(stop) : b,
                p.C ? Entry("c").TabIndex(1) : null);
        }
    }

    [Fact]
    public void WK1_TheDeclarationsGoOnEachEndpoint_AndWK2_RemovalRestoresThem()
    {
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Component<OrderApp, OrderProps>(new(3, false, true)));
        var stack = host.View<VerticalStackLayout>();
        var (a, b, c) = (_port.FocusEndpoint(stack[0])!, _port.FocusEndpoint(stack[1])!, _port.FocusEndpoint(stack[2])!);
        Assert.Equal(3, _port.Values.ReadLocal(a, "TabIndex"));
        Assert.Equal(false, _port.Values.ReadLocal(b, "IsTabStop"));
        Assert.Equal(1, _port.Values.ReadLocal(c, "TabIndex"));
        Assert.Same(FakeNativeValues.UnsetMarker, _port.Values.ReadLocal(a, "IsTabStop")); // only what's declared

        host.Render(Component<OrderApp, OrderProps>(new(5, null, true)));
        Assert.Equal(5, _port.Values.ReadLocal(a, "TabIndex"));
        Assert.Same(FakeNativeValues.UnsetMarker, _port.Values.ReadLocal(b, "IsTabStop")); // restored, not written true

        host.Render(Component<OrderApp, OrderProps>(new(null, null, false)));
        Assert.Same(FakeNativeValues.UnsetMarker, _port.Values.ReadLocal(a, "TabIndex"));
        Assert.Same(FakeNativeValues.UnsetMarker, _port.Values.ReadLocal(c, "TabIndex")); // a removed view's endpoint too
        Assert.DoesNotContain(_port.Values.Writes, w => w.Contains("IsEnabled", StringComparison.Ordinal));
    }

    [Fact]
    public void WK1_ATabIndexScopeAroundTheEndpoint_TakesTheTabIndexToo_AndIsRestoredByTheSameRule()
    {
        // Verification M7: WinUI's TabFocusNavigation=Local scopes a search bar's inner text box's TabIndex to its
        // AutoSuggestBox (TabOrder_Windows, run 48645207622: s3 -> s1 -> search); the scope takes the TabIndex too.
        var host = new TestHost(MauiHandlers.CreateRegistry());
        host.Render(Component<OrderApp, OrderProps>(new(null, null, false)));
        var entryA = host.View<VerticalStackLayout>()[0];
        var scope = new NamedNative("a's scope");
        _port.Scopes[entryA] = scope;
        _port.Values.Write(scope, "TabIndex", 4); // a prior on the scope
        host.Render(Component<OrderApp, OrderProps>(new(9, null, false)));
        Assert.Equal(9, _port.Values.ReadLocal(_port.FocusEndpoint(entryA)!, "TabIndex"));
        Assert.Equal(9, _port.Values.ReadLocal(scope, "TabIndex"));
        host.Render(Component<OrderApp, OrderProps>(new(2, null, false)));
        Assert.Equal(2, _port.Values.ReadLocal(scope, "TabIndex"));
        host.Render(Component<OrderApp, OrderProps>(new(null, null, false)));
        Assert.Equal(4, _port.Values.ReadLocal(scope, "TabIndex")); // the prior comes back

        // A scope that goes away (the template replaced) is restored at once; the endpoint keeps the declaration.
        host.Render(Component<OrderApp, OrderProps>(new(6, null, false)));
        Assert.Equal(6, _port.Values.ReadLocal(scope, "TabIndex"));
        _port.Scopes.Remove(entryA);
        _port.EndpointWatches[entryA]();
        Assert.Equal(4, _port.Values.ReadLocal(scope, "TabIndex"));
        Assert.Equal(6, _port.Values.ReadLocal(_port.FocusEndpoint(entryA)!, "TabIndex"));
    }

    [Fact]
    public void WK2_ACustomPriorComesBack_ANewerOwnerIsLeft_AndAHandlerChangeMovesTheValues()
    {
        var host = new TestHost(MauiHandlers.CreateRegistry());
        host.Render(Component<OrderApp, OrderProps>(new(null, null, false)));
        var entryA = host.View<VerticalStackLayout>()[0];
        var a = _port.FocusEndpoint(entryA)!;
        _port.Values.Write(a, "TabIndex", 5); // the app's own TabIndex before Reactor's (W24.7)
        host.Render(Component<OrderApp, OrderProps>(new(9, null, false)));
        Assert.Equal(9, _port.Values.ReadLocal(a, "TabIndex"));
        host.Render(Component<OrderApp, OrderProps>(new(null, null, false)));
        Assert.Equal(5, _port.Values.ReadLocal(a, "TabIndex"));

        host.Render(Component<OrderApp, OrderProps>(new(9, null, false)));
        _port.Values.Write(a, "TabIndex", 7); // a newer owner
        host.Render(Component<OrderApp, OrderProps>(new(null, null, false)));
        Assert.Equal(7, _port.Values.ReadLocal(a, "TabIndex"));

        // A handler change: a new endpoint gets the declaration; the recorded old one is restored, not the new one.
        _port.Values.Clear(a, "TabIndex");
        host.Render(Component<OrderApp, OrderProps>(new(9, null, false)));
        var fresh = new NamedNative("a, new native");
        _port.Endpoints[entryA] = fresh;
        _port.EndpointWatches[entryA]();
        Assert.Same(FakeNativeValues.UnsetMarker, _port.Values.ReadLocal(a, "TabIndex"));
        Assert.Equal(9, _port.Values.ReadLocal(fresh, "TabIndex"));
        host.Render(Component<OrderApp, OrderProps>(new(null, null, false)));
        Assert.Same(FakeNativeValues.UnsetMarker, _port.Values.ReadLocal(fresh, "TabIndex"));
        Assert.False(_port.EndpointWatches.ContainsKey(entryA)); // the watch ends with the declarations
    }

    [Fact]
    public void ADirectViewsHandlerChange_BeforeItsNativeExists_IsReportedOnceItDoes()
    {
        // MAUI's ToHandler sets a direct view's Handler before SetVirtualView creates the native: reporting the change at
        // once found no native, so a replaced handler's new native never got Reactor's flyout or tab order (the device's
        // ContextMenu_Windows [direct]).
        var posted = new List<Action>();
        HandlerEvents.DeferForTests = posted.Add;
        try
        {
            var host = new TestHost(Microsoft.UI.Reactor.Maui.Direct.DirectHandlers.CreateRegistry());
            host.Render(Label("x"));
            var view = Assert.IsAssignableFrom<Microsoft.UI.Reactor.Maui.Direct.DirectView>(host.RootView);
            var calls = 0;
            var subscription = HandlerEvents.Subscribe(view, () => calls++);
            var connecting = new StubViewHandler { PlatformView = null };
            view.Handler = connecting;
            Assert.Equal(0, calls);
            connecting.PlatformView = new object();
            Assert.Single(posted)();
            Assert.Equal(1, calls);

            view.Handler = new StubViewHandler(); // its native exists: reported at once (positive control)
            Assert.Equal(2, calls);
            Assert.Single(posted);

            view.Handler = new StubViewHandler { PlatformView = null };
            subscription.Dispose();
            posted[^1]();
            Assert.Equal(2, calls); // a change posted before the subscription ended reports nothing after it
        }
        finally
        {
            HandlerEvents.DeferForTests = null;
        }
    }

    [Fact]
    public void WK3_WindowsWritesNoPageOrder()
    {
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Page("p", Component<OrderApp, OrderProps>(new(3, false, true))));
        Assert.Null(TabOrder.OrderOf(host.View<ContentPage>())); // no KA/KO page order on Windows
        Assert.True(NativeTabOrder.Writes > 0);
    }

    // ── WMB1b: the menu bar's host ──────────────────────────────────────────

    [Fact]
    public void WMB1b_AMenuBarOnABarePage_SaysOnce_AndInANavigationStackSaysNothing()
    {
        var said = new List<string>();
        MenuBars.Diagnostic = said.Add;
        var bare = new TestHost(MauiHandlers.CreateRegistry()).Render(Page("bare", Label("x")).MenuBar(Menu("File", MenuItem("Open"))));
        MenuBars.CheckToolbarHost(bare.View<ContentPage>());
        Assert.Single(said);
        Assert.Contains("WMB1b", said[0], StringComparison.Ordinal);

        said.Clear();
        var stacked = new TestHost(MauiHandlers.CreateRegistry()).Render(NavigationStack([Page("nav", Label("x")).MenuBar(Menu("File", MenuItem("Open")))]));
        var navigation = stacked.View<NavigationPage>();
        var page = (Page)navigation.RootPage;
        Assert.True(MenuBars.HasToolbarHost(page)); // positive control: the walk finds the host
        MenuBars.CheckToolbarHost(page);
        Assert.Empty(said);

        // W47: a Flyout's or Tabs' own page shows no menu bar on Windows; one inside a NavigationStack there does.
        var flyout = new TestHost(MauiHandlers.CreateRegistry()).Render(Flyout(Page("menu", Label("m")), Page("detail", Label("d")).MenuBar(Menu("File", MenuItem("Open"))), false));
        var detail = flyout.View<FlyoutPage>().Detail;
        Assert.False(MenuBars.HasToolbarHost(detail));
        MenuBars.CheckToolbarHost(detail);
        Assert.Single(said);
        var tabs = new TestHost(MauiHandlers.CreateRegistry()).Render(Tabs(0, null, NavigationStack([Page("tab", Label("t")).MenuBar(Menu("File", MenuItem("Open")))])));
        Assert.True(MenuBars.HasToolbarHost(((NavigationPage)tabs.View<TabbedPage>().Children[0]).RootPage));
    }

    [Fact]
    public void WMB2_ADisabledRecordsItemIsDisabled()
    {
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Page("p", Label("x")).MenuBar(Menu("Edit", MenuItem("Cut") with { IsEnabled = false }, MenuItem("Copy"))));
        var menu = host.View<ContentPage>().MenuBarItems[0];
        Assert.False(((MenuFlyoutItem)menu[0]).IsEnabled);
        Assert.True(((MenuFlyoutItem)menu[1]).IsEnabled);
    }
}

/// <summary>Spec 908: Windows' back (the title bar's back button calls <c>IWindow.BackButtonClicked</c>) asks the handlers once, first.</summary>
[Collection("MauiShell")]
public sealed class WindowsBackTests : IDisposable
{
    public WindowsBackTests() => SystemBack.RoutesThroughPages = true;

    public void Dispose() => SystemBack.ResetRouting();

    private sealed class Shown
    {
        public TestHost Host { get; } = new(MauiHandlers.CreateRegistry());
        public Window Window { get; } = new() { Parent = DialogTests.App };

        public Shown(Element element)
        {
            Host.Render(MauiContexts.Window.Provide(Window, element));
            Host.Scheduler.Drain();
            Window.Page = (Page)Host.RootView!;
        }

        /// <summary>MAUI's Windows back: the navigation view's <c>BackRequested</c> calls this.</summary>
        public bool Back() => ((IWindow)Window).BackButtonClicked();

        public void Settle(Func<bool> done)
        {
            for (var i = 0; i < 200 && !done(); i++)
            {
                Host.Scheduler.Drain();
                Thread.Sleep(5);
            }
            Host.Scheduler.Drain();
        }
    }

    private static Element Probe(string name, BackLog log) => Component<BackProbe, BackProbeProps>(new(name, log));

    [Fact]
    public void TheHandlersAreAskedOncePerBack_First_AndAnUnhandledBackPops()
    {
        var log = new BackLog();
        var shown = new Shown(NavigationStack([Page("below", Probe("below", log)), Page("top", Probe("top", log)).WithKey("top")]));
        var stack = (NavigationPage)shown.Window.Page!;
        shown.Settle(() => stack.Navigation.NavigationStack.Count == 2);
        log.Handles.Add("top");
        Assert.True(shown.Back());
        Assert.Equal("top", log.Take()); // not again from the navigation page's current page
        Assert.Equal(2, stack.Navigation.NavigationStack.Count);

        log.Handles.Clear();
        shown.Back();
        Assert.Equal("top", log.Take());
        shown.Settle(() => stack.Navigation.NavigationStack.Count == 1);
        Assert.Single(stack.Navigation.NavigationStack);
    }

    [Fact]
    public void AtTheRoot_AHandlerKeepsTheBack_AndWithoutOneMAUIsDefaultRuns()
    {
        var log = new BackLog();
        var shown = new Shown(Page("root", Probe("root", log)));
        log.Handles.Add("root");
        Assert.True(shown.Back());
        Assert.Equal("root", log.Take());
        log.Handles.Clear();
        Assert.False(shown.Back()); // MAUI's default at the root: nothing
        Assert.Equal("root", log.Take());

        SystemBack.RoutesThroughPages = false; // the mutant: Windows' back never reaches the handlers
        shown.Back();
        Assert.Equal("", log.Take());
    }
}
