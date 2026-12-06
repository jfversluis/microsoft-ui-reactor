using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// The one handler of every <c>XamlHost</c> element (spec 907 XH1), registered for the derived types on both registries.
/// Mount follows XH2: the factory, then the updater, then the element's modifiers, then <c>.OnMount</c>; the engine then
/// inserts the view, and an app-owned view's claim is taken once it is in the native tree (OW3, OW6).
/// </summary>
internal sealed class XamlHostHandler : Reactor.Hosting.IElementHandler<XamlHostElementBase, View>, IRetainingHandler
{
    public View Mount(HandlerContext<XamlHostElementBase> context, XamlHostElementBase element)
    {
        var view = element.Create(context);
        ViewApplier.Apply(context, view, null, element.Modifiers, mounting: true);
        return view;
    }

    public void Update(HandlerContext<XamlHostElementBase> context, XamlHostElementBase oldElement, XamlHostElementBase newElement, View control)
    {
        newElement.Update(oldElement, control);
        ViewApplier.Apply(context, control, oldElement.Modifiers, newElement.Modifiers, mounting: false);
    }

    // RV8: the nested trees a hosted view's context created end with it.
    public void Unmount(View control) => XamlHostNested.Unmount(control);

    public bool CanUpdate(XamlHostElementBase oldElement, XamlHostElementBase newElement) => newElement.CanUpdate(oldElement);

    public bool Retains(Element element) => element is XamlHostElementBase { Retain: true };

    public void Claim(object native, Node node) => DisconnectClaims.Take((View)native, ClaimKind.Retained, node);

    public void Unclaim(object native, Node node) => DisconnectClaims.End((View)native, ClaimKind.Retained);
}
