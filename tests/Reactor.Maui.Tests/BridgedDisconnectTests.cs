using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.UI.Reactor.Maui.Handlers;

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
