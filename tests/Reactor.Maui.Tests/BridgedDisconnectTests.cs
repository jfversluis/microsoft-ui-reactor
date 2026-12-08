using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// Spec 907 RP2, N8's root cause: MAUI's <c>DisconnectHandlers</c> walks <c>Element.GetVisualChildren</c>, which is a
/// Controls layout's logical children, so it meets a direct view's bridge (no handler) and then the direct view's
/// children: the bridged direct view itself was never disconnected while its children were, and when MAUI reconnected it
/// with the same context it reused its stale handler and reconnected none of them.
/// </summary>
public class BridgedDisconnectTests
{
    [Fact]
    public void N8_MauisDisconnectWalk_FromABridgedDirectViewsControlsParent_DisconnectsTheDirectViewAndItsChildren_Once()
    {
        var label = new Microsoft.UI.Reactor.Maui.Direct.DirectLabel();
        var stack = new Microsoft.UI.Reactor.Maui.Direct.DirectStackLayout(StackOrientation.Vertical);
        stack.Add(label);
        var host = Props.AsView(stack);
        var (hostHandler, stackHandler, labelHandler) = (new CountingViewHandler(), new CountingViewHandler(), new CountingViewHandler());
        host.Handler = hostHandler;
        Connect(stack, stackHandler);
        Connect(label, labelHandler);

        host.DisconnectHandlers();

        Assert.Equal(1, hostHandler.Disconnects);   // the positive control: the walk ran
        Assert.Equal(1, labelHandler.Disconnects);
        Assert.Equal(1, stackHandler.Disconnects);
        Assert.Null(stack.Handler);
        Assert.Null(label.Handler);

        static void Connect(IView view, CountingViewHandler handler)
        {
            view.Handler = handler;
            handler.SetVirtualView(view);
        }
    }
}

/// <summary>
/// Spec 907 OW7 (found by <c>XamlHost_Retained [direct]</c>'s positive control, present in 4e-2): a removed direct view's
/// bridge retires at unmount, so a walk from the removed top-most native (Reactor's release, or MAUI's disconnect of a
/// page it pops) no longer reached the direct view or the Controls views it hosts: they kept their handlers.
/// </summary>
public class BridgedReleaseTests
{
    private static (TestHost Host, Microsoft.Maui.Controls.Label Owned, CountingViewHandler OwnedHandler, CountingViewHandler DirectHandler) Mount(Element tree, Microsoft.Maui.Controls.Label owned)
    {
        var host = new TestHost(Microsoft.UI.Reactor.Maui.Direct.DirectHandlers.CreateRegistry());
        host.Render(tree);
        var ownedHandler = new CountingViewHandler();
        owned.Handler = ownedHandler;
        IView direct = ((Microsoft.UI.Reactor.Maui.Direct.ReactorBridge)owned.Parent!).Presented!;
        var directHandler = new CountingViewHandler();
        direct.Handler = directHandler;
        directHandler.SetVirtualView(direct);
        return (host, owned, ownedHandler, directHandler);
    }

    [Fact]
    public void OW7_APoppedPagesDirectContent_IsDisconnectedWithThePage_NotBefore()
    {
        var owned = new Microsoft.Maui.Controls.Label();
        Element Stack(bool pushed) => NavigationStack(pushed
            ? [Page("root", Label("root")), Page("pushed", VStack(Label("direct"), XamlHost(() => owned)))]
            : [Page("root", Label("root"))]);
        var (host, _, ownedHandler, directHandler) = Mount(Stack(true), owned);
        var pushed = (ContentPage)((NavigationPage)host.RootView!).Navigation.NavigationStack.Last();
        var pageHandler = new CountingViewHandler();
        pushed.Handler = pageHandler;

        host.Render(Stack(false));
        Assert.Equal(0, ownedHandler.Disconnects); // the page still animates out: nothing goes before MAUI disconnects it
        Assert.Equal(0, directHandler.Disconnects);

        pushed.DisconnectHandlers(); // MAUI's disconnect of the popped page
        Assert.Equal(1, pageHandler.Disconnects); // the positive control: the walk ran
        Assert.Equal(1, directHandler.Disconnects);
        Assert.Equal(1, ownedHandler.Disconnects);
    }

    [Fact]
    public void OW7_AlternatingBackendsOnAPoppedPage_EveryCrossingIsReleased_EachHandlerOnce()
    {
        // Page (Controls) → VStack (direct, bridged) → ScrollView (Controls) → VStack (direct, bridged) → XamlHost (Controls).
        var owned = new Microsoft.Maui.Controls.Label();
        Element Stack(bool pushed) => NavigationStack(pushed
            ? [Page("root", Label("root")), Page("pushed", VStack(Label("outer"), ScrollView(VStack(Label("inner"), XamlHost(() => owned)))))]
            : [Page("root", Label("root"))]);
        var host = new TestHost(Microsoft.UI.Reactor.Maui.Direct.DirectHandlers.CreateRegistry());
        host.Render(Stack(true));
        var pushed = (ContentPage)((NavigationPage)host.RootView!).Navigation.NavigationStack.Last();
        var outer = Unwrap(pushed.Content);
        var scroll = (Microsoft.Maui.Controls.ScrollView)((IList<IView>)outer)[1];
        var inner = Unwrap(scroll.Content);
        Assert.IsAssignableFrom<Microsoft.UI.Reactor.Maui.Direct.DirectView>(outer);
        Assert.IsAssignableFrom<Microsoft.UI.Reactor.Maui.Direct.DirectView>(inner);
        var handlers = new[] { (IView)pushed, outer, scroll, inner, owned }.Select(v =>
        {
            var h = new CountingViewHandler();
            v.Handler = h;
            h.SetVirtualView(v);
            return h;
        }).ToArray();

        host.Render(Stack(false));
        Assert.All(handlers, h => Assert.Equal(0, h.Disconnects)); // the page animates out: nothing goes before MAUI disconnects it

        pushed.DisconnectHandlers();
        Assert.Equal([1, 1, 1, 1, 1], handlers.Select(h => h.Disconnects));

        // A Controls page slot holds a host grid or a bridge; either presents the direct view.
        static IView Unwrap(object? view) => view switch
        {
            Microsoft.UI.Reactor.Maui.Direct.ReactorBridge bridge => (IView)bridge.Presented!,
            Microsoft.Maui.Controls.Grid { Count: 1 } grid when grid.GetType().Name == "DirectViewHost" => Unwrap(grid[0]),
            IView other => other,
            _ => throw new InvalidOperationException($"unexpected {view?.GetType().Name}"),
        };
    }

    public sealed record CachedDirectElement(Microsoft.UI.Reactor.Maui.Direct.DirectLabel View) : ViewElement;

    private sealed class CachedDirectHandler : Microsoft.UI.Reactor.Hosting.IElementHandler<CachedDirectElement, Microsoft.UI.Reactor.Maui.Direct.DirectLabel>
    {
        public Microsoft.UI.Reactor.Maui.Direct.DirectLabel Mount(Microsoft.UI.Reactor.Hosting.HandlerContext<CachedDirectElement> context, CachedDirectElement element) => element.View;
        public void Update(Microsoft.UI.Reactor.Hosting.HandlerContext<CachedDirectElement> context, CachedDirectElement oldElement, CachedDirectElement newElement, Microsoft.UI.Reactor.Maui.Direct.DirectLabel control) { }
        public bool CanUpdate(CachedDirectElement oldElement, CachedDirectElement newElement) => ReferenceEquals(oldElement.View, newElement.View);
    }

    [Theory]
    [InlineData("remounted")] // mounted again on the root page before the popped page disconnects: never released
    [InlineData("manual")]    // the popped page is Manual: MAUI's walk skips it, so it never disconnects, nor does its content
    [InlineData("control")]   // the positive control: released when the page disconnects
    public void OW7_TheDeferredPageRelease_AsksAgainWhenThePageGoes(string scenario)
    {
        var direct = new Microsoft.UI.Reactor.Maui.Direct.DirectLabel();
        var registry = Microsoft.UI.Reactor.Maui.Direct.DirectHandlers.CreateRegistry().Register(new CachedDirectHandler());
        var host = new TestHost(registry);
        Element Stack(bool pushed, bool onRoot) => NavigationStack(pushed
            ? [Page("root", VStack(Label("root"))), Page("pushed", new CachedDirectElement(direct))]
            : [Page("root", VStack(Label("root"), onRoot ? new CachedDirectElement(direct) : null))]);
        host.Render(Stack(true, false));
        var pushed = (ContentPage)((NavigationPage)host.RootView!).Navigation.NavigationStack.Last();
        pushed.Handler = new CountingViewHandler();
        var handler = new CountingViewHandler();
        ((IView)direct).Handler = handler;
        handler.SetVirtualView(direct);
        if (scenario == "manual") HandlerProperties.SetDisconnectPolicy(pushed, HandlerDisconnectPolicy.Manual);

        host.Render(Stack(false, false));
        Assert.Equal(0, handler.Disconnects);
        // Mounted again in a later pass, while the popped page still animates out (its release is pending).
        if (scenario == "remounted") host.Render(Stack(false, true));
        pushed.DisconnectHandlers();
        Assert.Equal(scenario == "control" ? 1 : 0, handler.Disconnects);
        if (scenario == "remounted") Assert.NotNull(direct.MountOwner);
    }

    [Fact]
    public void OW7_ADirectViewUnderARemovedControlsAncestor_IsReleasedWithIt()
    {
        var owned = new Microsoft.Maui.Controls.Label();
        Element Tree(bool shown) => VStack(Label("other"), shown ? ScrollView(VStack(Label("direct"), XamlHost(() => owned))).WithKey("s") : null);
        var (host, _, ownedHandler, directHandler) = Mount(Tree(true), owned);
        var scroll = (View)((IList<IView>)host.RootView!)[1];
        var scrollHandler = new CountingViewHandler();
        scroll.Handler = scrollHandler;

        host.Render(Tree(false));
        Assert.Equal(1, scrollHandler.Disconnects); // the positive control: the ancestor's own release ran
        Assert.Equal(1, directHandler.Disconnects);
        Assert.Equal(1, ownedHandler.Disconnects);
    }

    [Fact]
    public void N3_AThrowingBridgedReleaseUnderADisconnectedPage_IsReportedAfterTheLaterReleases()
    {
        var log = new List<string>();
        var registry = Microsoft.UI.Reactor.Maui.Direct.DirectHandlers.CreateRegistry();
        registry.ReleaseNative = native =>
        {
            log.Add($"release {native.GetType().Name}");
            if (native is Microsoft.UI.Reactor.Maui.Direct.DirectView) throw new InvalidOperationException("bridged release failed");
            RemovedViews.Release(native);
        };
        var host = new TestHost(registry);
        host.Root.UnhandledException += error =>
        {
            log.Add($"reported {error.Message}");
            throw error; // a handler that rethrows
        };
        Element Stack(bool pushed) => NavigationStack(pushed
            ? [Page("root", Label("root")), Page("pushed", VStack(Label("direct")))]
            : [Page("root", Label("root"))]);
        host.Render(Stack(true));
        var pushed = (ContentPage)((NavigationPage)host.RootView!).Navigation.NavigationStack.Last();
        Assert.Null(pushed.Handler); // the premise: the page has no handler (MAUI disconnected it), so its release is due now

        try
        {
            host.Render(Stack(false));
        }
        catch (Exception)
        {
            // The rethrown report fails the root; its teardown's own release failures join that report (L-3's fix).
        }
        // The bridged direct content's release failed; the page's release, later in the same pass end, still ran before
        // the failure was reported.
        var failed = log.IndexOf("release DirectStackLayout");
        var page = log.IndexOf($"release {pushed.GetType().Name}");
        var reported = log.IndexOf("reported bridged release failed");
        Assert.True(failed >= 0 && page > failed && reported > page, string.Join(" | ", log));
    }
}

