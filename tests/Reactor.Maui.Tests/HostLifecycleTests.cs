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

    [Fact]
    public void RV3_UnloadedNeverUnmounts_ACoveredOrMovedViewKeepsItsTree()
    {
        var log = new List<string>();
        var view = new ReactorView(Component<HostProbe, HostProbeProps>(new(log, "a")), services: TestServices.Empty);
        var first = new Grid { view };
        first.Remove(view);
        var second = new Grid { view };
        Assert.Equal(["render a props a"], log);
        Assert.True(view.IsMounted);
        Assert.Same(second, view.Parent);
    }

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

    [Fact]
    public void SV3_UseServiceWithoutAScope_ThrowsTheNamedError_AndNoProviderIsAsked()
    {
        var errors = new List<Exception>();
        var host = new TestHost(MauiHandlers.CreateRegistry());
        host.Root.UnhandledException += errors.Add;
        host.Render(Component<ServiceProbe, ServiceProbeProps>(new([])));
        var error = Assert.IsType<InvalidOperationException>(Assert.Single(errors));
        Assert.Contains("found no services", error.Message);
        Assert.Contains("ReactorServices.Default", error.Message);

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
}

[CollectionDefinition(nameof(ServicesDefault), DisableParallelization = true)]
public sealed class ServicesDefault;
