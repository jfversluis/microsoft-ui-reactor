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
}
