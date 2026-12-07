using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

public sealed record HostProbeProps(List<string> Log, string Start = "default");

/// <summary>Logs its constructor, its renders (with the state it rendered), and its cleanup.</summary>
public sealed class HostProbe : Component<HostProbeProps>
{
    public static int Constructed;

    public HostProbe() => Interlocked.Increment(ref Constructed);

    public override Element Render()
    {
        // State initialized from the props (spec 907 RV1): the first render must already see them.
        var (value, _) = UseState(Props.Start);
        Props.Log.Add($"render {value} props {Props.Start}");
        UseEffect(() => () => Props.Log.Add("cleanup"), Array.Empty<object>());
        return Label(value);
    }
}

public sealed record Counter(int Id);

public sealed record ServiceProbeProps(List<string> Log, int Tick = 0);

/// <summary>Resolves a service and logs what it got, with the allocations of the hook after the first render.</summary>
public sealed class ServiceProbe : Component<ServiceProbeProps>
{
    public static long HookBytes;

    public override Element Render()
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var counter = UseService<Counter>();
        var after = GC.GetAllocatedBytesForCurrentThread();
        var (renders, _) = UseState(new int[1]);
        if (renders[0]++ > 0) HookBytes += after - before;
        Props.Log.Add($"service {counter.Id}");
        return Label($"{counter.Id}");
    }
}

/// <summary>Spec 907 §3.6, headless: ReactorView, ReactorPage and ReactorWindow (RV, RP) and the services (SV).</summary>
[Collection(nameof(ServicesDefault))]
public sealed class HostLifecycleTests : IDisposable
{
    public HostLifecycleTests() => ReactorServices.Default = null;

    public void Dispose() => ReactorServices.Default = null;

    private static void Connect(VisualElement host) => host.Handler = new CountingViewHandler();

    private static void Disconnect(VisualElement host) => host.Handler!.DisconnectHandler();

    // ── RV1–RV2: activation (R4) ────────────────────────────────────────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RV1_TheXamlForm_WithADefaultScope_ActivatesOnlyAtItsConnection_InEitherPropertyOrder_PropsBeforeTheFirstRender(bool typeFirst)
    {
        ReactorServices.Default = new ServiceScope(TestServices.Empty, "default");
        var log = new List<string>();
        var constructed = HostProbe.Constructed;
        var view = new ReactorView();
        if (typeFirst)
        {
            view.ComponentType = typeof(HostProbe);
            view.Props = new HostProbeProps(log, "from props");
        }
        else
        {
            view.Props = new HostProbeProps(log, "from props");
            view.ComponentType = typeof(HostProbe);
        }
        Assert.Empty(log);
        Assert.Equal(constructed, HostProbe.Constructed);
        Assert.False(view.IsMounted);

        Connect(view); // the positive control: the connection activates it, once
        Assert.Equal(["render from props props from props"], log);
        Assert.Equal(constructed + 1, HostProbe.Constructed);
        Assert.Equal("from props", ((MauiLabel)view.Content).Text);
    }

    [Fact]
    public void RV1_TheElementForm_WithADefaultScope_ActivatesAtConstruction_AndWithoutOne_AtItsConnection()
    {
        var log = new List<string>();
        var waiting = new ReactorView(Component<HostProbe, HostProbeProps>(new(log, "a")));
        Assert.Empty(log);
        Assert.False(waiting.IsMounted);

        ReactorServices.Default = new ServiceScope(TestServices.Empty, "default");
        var ready = new ReactorView(Component<HostProbe, HostProbeProps>(new(log, "b")));
        Assert.Equal(["render b props b"], log);
        Assert.Same(ReactorServices.Default, ready.Scope);

        log.Clear();
        Connect(waiting);
        Assert.Equal(["render a props a"], log);
    }

    [Fact]
    public void RV2_ANewPropsReRendersWithStateKept_AndANewComponentTypeRemounts()
    {
        var log = new List<string>();
        var view = new ReactorView { ComponentType = typeof(HostProbe), Props = new HostProbeProps(log, "first") };
        ReactorServices.Default = new ServiceScope(TestServices.Empty);
        Connect(view);
        view.Props = new HostProbeProps(log, "second");
        Assert.Equal(["render first props first", "render first props second"], log); // state kept, new props

        log.Clear();
        view.ComponentType = typeof(OtherProbe);
        Assert.Equal(["cleanup", "other"], log);
    }

    public sealed class OtherProbe : Component<HostProbeProps>
    {
        public override Element Render()
        {
            Props.Log.Add("other");
            return Label("other");
        }
    }

    // ── RV3–RV4: the two kinds of end ───────────────────────────────────────

    [Fact]
    public void RV4_ADisconnectUnmounts_AReconnectRemountsFresh_ManualKeeps_AndAnExplicitUnmountOutlivesAReconnect()
    {
        var log = new List<string>();
        var view = new ReactorView(Component<HostProbe, HostProbeProps>(new(log, "a")), services: TestServices.Empty);
        Connect(view);
        log.Clear();

        Disconnect(view);
        Assert.Equal(["cleanup"], log);
        Assert.False(view.IsMounted);
        Connect(view);
        Assert.Equal(["cleanup", "render a props a"], log);

        log.Clear();
        HandlerProperties.SetDisconnectPolicy(view, HandlerDisconnectPolicy.Manual);
        Disconnect(view);
        Assert.Empty(log);
        Assert.True(view.IsMounted);
        view.ClearValue(HandlerProperties.DisconnectPolicyProperty);
        Connect(view);

        view.Unmount();
        Assert.Equal(["cleanup"], log);
        Disconnect(view);
        Connect(view);
        Assert.Equal(["cleanup"], log); // still unmounted
        view.Render(Component<HostProbe, HostProbeProps>(new(log, "b")));
        Assert.Equal(["cleanup", "render b props b"], log);
    }

    // RV3 (Unloaded never unmounts) has no headless form: MAUI raises Unloaded from the platform only. The device fixtures
    // ReactorView_Lifecycle and ReactorPage_Lifecycle cover it (a cover and a move between layouts keep the tree).

    // ── RV5, SV6: the window's Destroying ───────────────────────────────────

    [Theory]
    [InlineData("view")]
    [InlineData("page")]
    public void RV5_TheWindowsDestroying_UnmountsTheTree_BeforeMauiDisposesTheScope(string host)
    {
        var log = new List<string>();
        Element Tree() => Component<HostProbe, HostProbeProps>(new(log, "a"));
        Page page = host == "page"
            ? new ReactorPage(Tree(), services: TestServices.Empty)
            : new ContentPage { Content = new ReactorView(Tree(), services: TestServices.Empty) };
        var window = new Window(page) { Parent = DialogTests.App };
        if (host == "view") Connect((View)((ContentPage)page).Content); // its window is known once connected
        else Connect(page);
        log.Clear();
        ((IWindow)window).Destroying();
        log.Add("scope disposed"); // MAUI disposes the window's scope after Destroying (Window.cs 586–593)
        Assert.Equal(["cleanup", "scope disposed"], log);
    }

    // ── RP1: ReactorPage ────────────────────────────────────────────────────

    [Fact]
    public void RP1_APageWithoutServices_MountsNothing_UntilItHasAScope_AndADisconnectUnmountsIt()
    {
        var log = new List<string>();
        var page = new ReactorPage(Component<HostProbe, HostProbeProps>(new(log, "a")));
        Connect(page); // connected, but no window and no default: not ready (SV3)
        Assert.Empty(log);
        Assert.False(page.IsMounted);

        ReactorServices.Default = new ServiceScope(TestServices.Empty);
        page.Render(Component<HostProbe, HostProbeProps>(new(log, "b")));
        Assert.Equal(["render b props b"], log);
        Disconnect(page);
        Assert.Equal(["render b props b", "cleanup"], log);
        Connect(page);
        Assert.Equal(["render b props b", "cleanup", "render b props b"], log);
    }

    // ── SV1, SV3, SV5: services ─────────────────────────────────────────────

    [Fact]
    public void SV1_OneResolutionPerComponentPerScope_AcrossRenders_AndTheHookAllocatesNothingAfterTheFirst()
    {
        var services = new TestServices();
        var made = 0;
        services.Factories[typeof(Counter)] = () => new Counter(++made);
        var log = new List<string>();
        ServiceProbe.HookBytes = 0;
        var page = new ReactorPage(Component<ServiceProbe, ServiceProbeProps>(new(log)), services: services);
        for (var i = 1; i <= 10; i++) page.Render(Component<ServiceProbe, ServiceProbeProps>(new(log, i)));
        Assert.Equal(1, services.Requests.Count(t => t == typeof(Counter)));
        Assert.Equal(1, made);
        Assert.Equal(11, log.Count);
        Assert.All(log, entry => Assert.Equal("service 1", entry));
        Assert.Equal(0, ServiceProbe.HookBytes);
    }

    private sealed class RecordingApp(TestServices services) : IPlatformApplication
    {
        public IServiceProvider Services => services;
        public IApplication Application => DialogTests.App;
    }

    [Fact]
    public void SV3_UseServiceWithoutAScope_ThrowsTheNamedError_AndNoProviderIsAsked()
    {
        // The app's root provider is there to be asked, and records every request: SV3 says nothing falls back to it.
        var appServices = new TestServices();
        appServices.Factories[typeof(Counter)] = () => new Counter(99);
        var previous = IPlatformApplication.Current;
        IPlatformApplication.Current = new RecordingApp(appServices);
        try
        {
            var errors = new List<Exception>();
            var host = new TestHost(MauiHandlers.CreateRegistry());
            host.Root.UnhandledException += errors.Add;
            host.Render(Component<ServiceProbe, ServiceProbeProps>(new([])));
            var error = Assert.IsType<InvalidOperationException>(Assert.Single(errors));
            Assert.Contains("found no services", error.Message);
            Assert.Contains("ReactorServices.Default", error.Message);
            Assert.Contains("ReactorServices.Scope.Provide", error.Message);
            Assert.Empty(appServices.Requests);
            // The recorder's positive control: a request through the platform application is recorded.
            _ = IPlatformApplication.Current!.Services.GetService(typeof(Counter));
            Assert.Equal([typeof(Counter)], appServices.Requests);
        }
        finally
        {
            IPlatformApplication.Current = previous;
        }

        // The positive control: a host given services resolves from them.
        var services = new TestServices();
        services.Factories[typeof(Counter)] = () => new Counter(7);
        var log = new List<string>();
        _ = new ReactorPage(Component<ServiceProbe, ServiceProbeProps>(new(log)), services: services);
        Assert.Equal(["service 7"], log);
    }

    [Fact]
    public void SV5_AnotherScopeObject_RemountsTheSubtree_TheSameObjectChangesNothing()
    {
        var log = new List<string>();
        var one = new ServiceScope(TestServices.Empty, "one");
        var two = new ServiceScope(TestServices.Empty, "two");
        var host = new TestHost(MauiHandlers.CreateRegistry());
        Element Tree(ServiceScope scope, string start) => ReactorServices.Scope.Provide(scope, Component<HostProbe, HostProbeProps>(new(log, start)));
        host.Render(Tree(one, "a"));
        host.Render(Tree(one, "b"));
        Assert.Equal(["render a props a", "render a props b"], log); // state kept

        log.Clear();
        host.Render(Tree(two, "c"));
        Assert.Equal(["cleanup", "render c props c"], log); // a fresh UseState
    }

    // ── RV8: nested trees ───────────────────────────────────────────────────

    [Fact]
    public void RV8_ANestedViewInheritsTheHostsScopeAndContexts_AndUnmountsWithItsOwner()
    {
        var services = new TestServices();
        services.Factories[typeof(Counter)] = () => new Counter(3);
        var log = new List<string>();
        ReactorView? nested = null;
        Element Tree(bool shown) => VStack(shown
            ? XamlHost(0, ctx => { nested = ctx.CreateReactorView(Component<ServiceProbe, ServiceProbeProps>(new(log))); return new ContentView { Content = nested }; })
            : null);
        var page = new ReactorPage(Tree(true), services: services);
        Assert.Equal(["service 3"], log);
        Assert.True(nested!.IsMounted);
        page.Render(Tree(false));
        Assert.False(nested.IsMounted);
    }

    // ── ReactorWindow (SV2) ─────────────────────────────────────────────────

    [Fact]
    public void SV2_AReactorWindow_WithAnActivationState_MountsAtOnceWithItsServices_AndWithoutOne_WaitsForItsConnection()
    {
        var log = new List<string>();
        var services = new TestServices();
        var given = new ReactorWindow(Component<HostProbe, HostProbeProps>(new(log, "a")), services.Activation()) { Parent = DialogTests.App };
        Assert.Equal(["render a props a"], log);
        Assert.NotNull(given.Scope);
        Assert.Equal("window", given.Scope!.Name);
        Assert.Same(given.Scope, WindowScopes.Of(given)); // the one scope every host in the window provides

        log.Clear();
        var waiting = new ReactorWindow(Component<HostProbe, HostProbeProps>(new(log, "b"))) { Parent = DialogTests.App };
        Assert.Empty(log);
        Assert.Null(waiting.Scope);
    }

    // ── PR #28's review ──────────────────────────────────────────────────────

    private sealed class ServicesHandler(IServiceProvider services) : IElementHandler
    {
        public object? PlatformView => null;
        public IElement? VirtualView { get; private set; }
        public IMauiContext? MauiContext { get; private set; } = new MauiContext(services);
        public void SetMauiContext(IMauiContext mauiContext) => MauiContext = mauiContext;
        public void SetVirtualView(IElement view) => VirtualView = view;
        public void UpdateValue(string property) { }
        public void Invoke(string command, object? args = null) { }
        public void DisconnectHandler() => VirtualView = null;
    }

    [Fact]
    public void H2_ARegistrySetAfterTheParameterlessConstructor_BuildsTheTree_AndACustomHandlerRenders()
    {
        ReactorServices.Default = new ServiceScope(TestServices.Empty);
        var registry = Direct.DirectHandlers.CreateRegistry();
        registry.Register(new FlakyHandler());
        var view = new ReactorView { Registry = registry };
        view.Mount(_ => VStack(Label("direct"), new FlakyElement(new ThrowingProps(false, false))));
        Connect(view);
        Assert.True(view.IsMounted);
        Assert.Equal("DirectViewHost", view.Content.GetType().Name); // a direct stack, hosted
        var resolved = ((IVisualTreeElement)view.Content).GetVisualTreeDescendants().Select(ReactorVisualTree.Resolve).ToList();
        Assert.Contains(resolved, v => v is Direct.DirectView);
        Assert.Contains(resolved, v => v?.GetType() == typeof(Grid)); // the custom-only handler's Grid
        // Read at the first mount: another registry afterwards is an error, not silently ignored.
        Assert.Throws<InvalidOperationException>(() => view.Registry = MauiHandlers.CreateRegistry());
    }

    [Fact]
    public void H7_AReactorWindowWithoutAnActivationState_MountsOnceAtItsConnection_WithItsHandlersServices()
    {
        var log = new List<string>();
        var services = new TestServices();
        var window = new ReactorWindow(Component<HostProbe, HostProbeProps>(new(log, "w"))) { Parent = DialogTests.App };
        Assert.Empty(log);
        Assert.Null(window.Scope);

        window.Handler = new ServicesHandler(services);
        Assert.Equal(["render w props w"], log);
        Assert.Equal("window", window.Scope!.Name);
        _ = window.Scope.Provider.GetService(typeof(Counter)); // MAUI's context wraps the handler's services
        Assert.Equal([typeof(Counter)], services.Requests);

        window.Handler = new ServicesHandler(new TestServices()); // another handler change: no second mount
        Assert.Equal(["render w props w"], log);
    }

    public sealed class OptionalProbe : Component<ServiceProbeProps>
    {
        public override Element Render()
        {
            var counter = UseOptionalService<Counter>();
            Props.Log.Add(counter is null ? "none" : $"service {counter.Id}");
            return Label("");
        }
    }

    [Fact]
    public void H8_UseOptionalService_UnregisteredIsDefault_Memoized_RegisteredOnce_AndNoScopeIsTheNamedError()
    {
        var log = new List<string>();
        var missing = new TestServices();
        var page = new ReactorPage(Component<OptionalProbe, ServiceProbeProps>(new(log)), services: missing);
        for (var i = 1; i <= 3; i++) page.Render(Component<OptionalProbe, ServiceProbeProps>(new(log, i)));
        Assert.Equal(["none", "none", "none", "none"], log);
        Assert.Equal(1, missing.Requests.Count(t => t == typeof(Counter))); // the miss is cached too

        log.Clear();
        var present = new TestServices();
        var made = 0;
        present.Factories[typeof(Counter)] = () => new Counter(++made);
        var other = new ReactorPage(Component<OptionalProbe, ServiceProbeProps>(new(log)), services: present);
        other.Render(Component<OptionalProbe, ServiceProbeProps>(new(log, 1)));
        Assert.Equal(["service 1", "service 1"], log);
        Assert.Equal(1, made);

        var errors = new List<Exception>();
        var host = new TestHost(MauiHandlers.CreateRegistry());
        host.Root.UnhandledException += errors.Add;
        host.Render(Component<OptionalProbe, ServiceProbeProps>(new([])));
        Assert.Contains("found no services", Assert.IsType<InvalidOperationException>(Assert.Single(errors)).Message);
    }

    public sealed class RefCounter : Component
    {
        public static List<string> Log = [];

        public override Element Render()
        {
            var renders = UseRef(0);
            renders.Current++;
            Log.Add($"render {renders.Current}");
            return Label("counter");
        }
    }

    [Fact]
    public void H9_ComponentFactory_WinsOverComponentType_AndANewFactoryRemounts()
    {
        ReactorServices.Default = new ServiceScope(TestServices.Empty);
        var log = new List<string>();
        var view = new ReactorView { ComponentType = typeof(HostProbe), Props = new HostProbeProps(log, "p") };
        view.ComponentFactory = () => new OtherProbe();
        Connect(view);
        Assert.Equal(["other"], log); // the factory won

        log.Clear();
        view.ComponentFactory = () => new HostProbe();
        Assert.Equal(["render p props p"], log); // a new factory remounts with the new component
        log.Clear();
        view.ComponentFactory = () => new HostProbe();
        Assert.Equal(["cleanup", "render p props p"], log);
    }

    [Fact]
    public void H9_MountComponent_StartsFreshHookStateOnEachReconnect_MountRenderReplaces_AndBothRecoverFromAnExplicitUnmount()
    {
        ReactorServices.Default = new ServiceScope(TestServices.Empty);
        RefCounter.Log = [];
        var instance = new RefCounter();
        var view = new ReactorView();
        view.Mount(instance);
        Connect(view);
        Assert.Equal(["render 1"], RefCounter.Log);
        Disconnect(view);
        Connect(view);
        Assert.Equal(["render 1", "render 1"], RefCounter.Log); // the same instance, fresh hooks

        view.Mount(_ => Label("one"));
        Assert.Equal("one", ((MauiLabel)view.Content).Text);
        view.Mount(_ => Label("two"));
        Assert.Equal("two", ((MauiLabel)view.Content).Text);

        view.Unmount();
        Assert.False(view.IsMounted);
        view.Mount(_ => Label("three"));
        Assert.True(view.IsMounted);
        Assert.Equal("three", ((MauiLabel)view.Content).Text);
        view.Unmount();
        view.Mount(instance);
        Assert.Equal(["render 1", "render 1", "render 1"], RefCounter.Log);
    }

    public abstract class AbstractProbe : Component;

    public sealed class GenericProbe<T> : Component
    {
        public override Element Render() => Label(typeof(T).Name);
    }

    [Fact]
    public void ComponentType_RejectsANonComponentAnAbstractAndAnOpenGenericType_BeforeAnyConstructorRuns()
    {
        var view = new ReactorView();
        Assert.Throws<ArgumentException>(() => view.ComponentType = typeof(string));
        Assert.Throws<ArgumentException>(() => view.ComponentType = typeof(AbstractProbe));
        Assert.Throws<ArgumentException>(() => view.ComponentType = typeof(GenericProbe<>));
        Assert.Null(view.ComponentType);
        view.ComponentType = typeof(GenericProbe<int>); // the positive control: a closed generic is fine
        Assert.Equal(typeof(GenericProbe<int>), view.ComponentType);
    }

    [Fact]
    public void SV4_AViewMountedWithDefault_KeepsItWhenItJoinsAWindow_MountingOnce_AndAWindowToWindowMoveSwitches()
    {
        var log = new List<string>();
        ReactorServices.Default = new ServiceScope(TestServices.Empty, "default");
        var view = new ReactorView(Component<HostProbe, HostProbeProps>(new(log, "a")));
        Assert.Equal(["render a props a"], log);
        // The window has its services before the view joins it, so the join could switch scopes.
        var page = new ContentPage();
        var window = new Window(page) { Parent = DialogTests.App };
        window.Handler = new ServicesHandler(new TestServices());
        Assert.NotNull(WindowScopes.Of(window));
        page.Content = view;
        Connect(view);
        Assert.Same(window, view.Window);
        Assert.DoesNotContain("cleanup", log); // re-rendered for its window, never remounted
        Assert.Same(ReactorServices.Default, view.Scope);

        // The positive control: a tree mounted with a window's scope switches when it moves to another window (SV5).
        ReactorServices.Default = null;
        log.Clear();
        var one = new ContentPage();
        var two = new ContentPage();
        var first = new Window(one) { Parent = DialogTests.App };
        var second = new Window(two) { Parent = DialogTests.App };
        first.Handler = new ServicesHandler(new TestServices());
        second.Handler = new ServicesHandler(new TestServices());
        var moving = new ReactorView(Component<HostProbe, HostProbeProps>(new(log, "m")));
        one.Content = moving;
        Connect(moving);
        Assert.Equal(["render m props m"], log);
        Assert.Same(WindowScopes.Of(first), moving.Scope);
        one.Content = null;
        two.Content = moving;
        Assert.Contains("cleanup", log);
        Assert.Same(WindowScopes.Of(second), moving.Scope);
    }
}

[CollectionDefinition(nameof(ServicesDefault), DisableParallelization = true)]
public sealed class ServicesDefault;
