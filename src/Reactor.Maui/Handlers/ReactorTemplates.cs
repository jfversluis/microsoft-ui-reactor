using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Hosting;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Spec 907 WG7d: a third-party control's <see cref="DataTemplate"/> made from a Reactor render function of the item.
/// Each templated view is a <see cref="ReactorView"/> that renders the item it is bound to (its
/// <see cref="BindableObject.BindingContext"/>) and renders again, keeping the state of what still matches, when the
/// control binds it to another item. A generated wrapper's <c>[WrapTemplate]</c> member uses it.
/// </summary>
public static class ReactorTemplates
{
    /// <summary>A template whose views render <paramref name="render"/>(item); <see langword="null"/> renders nothing.</summary>
    public static DataTemplate Create(Func<object?, Element?> render)
    {
        ArgumentNullException.ThrowIfNull(render);
        return new DataTemplate(() =>
        {
            var view = new ReactorView(EmptyElement.Instance);
            view.BindingContextChanged += (_, _) => view.Render(render(view.BindingContext) ?? EmptyElement.Instance);
            return view;
        });
    }
}
