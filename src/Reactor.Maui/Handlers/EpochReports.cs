using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Reactor's own deferred reports from a hosted native (spec 907 XH6; HW1's raw messages, 4f-3's generated events): the
/// report is posted with the view's ownership epoch taken when the platform raised it, and delivered only if the epoch
/// hasn't moved, to the element that owner declares then. A rebind (a recycled cell showing another item), a native
/// replacement, a move, an exit or an unmount in between drops it: delivered to neither the old item nor the new one.
/// </summary>
internal static class EpochReports
{
    public static void Post<TElement, TValue>(HandlerContext<TElement> context, TValue value, Action<TElement, TValue> report)
        where TElement : Element
    {
        var node = context.Node;
        if (XamlHostOwner.Of(node) is not { } owner) return;
        context.PostReport(() =>
        {
            if (XamlHostOwner.Of(node) != owner || node.Element is not TElement element) return;
            report(element, value);
        });
    }
}
