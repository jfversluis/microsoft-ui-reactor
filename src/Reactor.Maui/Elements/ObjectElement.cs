namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// An element whose native is a non-visual <see cref="BindableObject"/> that isn't a view (spec 907 §5.2): a chart's
/// series, a map's pin. It has no <see cref="ViewModifiers"/> and no place in the visual tree: it can be the child only of
/// a collection slot of a visual parent (<see cref="Microsoft.UI.Reactor.Hosting.SlotKind.Collection"/>), where it mounts into the parent's
/// existing collection; anywhere else the engine reports an error naming the element. Its native is never laid out,
/// bridged or released (it has no handler): its unmount only removes it from the collection. Keys, refs
/// (<see cref="ObjectElementExtensions.Ref{TElement, TObject}"/>) and ownership epochs work as for views. Describe one with
/// an <see cref="Handlers.ObjectDescriptor{TElement, TObject}"/>; the wrapper generator emits both from
/// <c>[GenerateReactorObject(typeof(T))]</c>.
/// </summary>
public abstract record ObjectElement : Element, Microsoft.UI.Reactor.Hosting.IRefTarget
{
    internal Microsoft.UI.Reactor.Hosting.ElementRefCell? RefCell { get; init; }

    Microsoft.UI.Reactor.Hosting.ElementRefCell? Microsoft.UI.Reactor.Hosting.IRefTarget.RefCell => RefCell;
}

/// <summary>Modifiers of non-visual elements.</summary>
public static class ObjectElementExtensions
{
    /// <summary>
    /// Attaches <paramref name="target"/>, so its <c>Current</c> is this element's object (a pin, a series) while the
    /// element is mounted; <see langword="null"/> detaches. As a view's ref: set at mount, before effects run, and
    /// <see langword="null"/> after the unmount.
    /// </summary>
    public static TElement Ref<TElement, TObject>(this TElement element, Microsoft.UI.Reactor.Input.ElementRef<TObject>? target)
        where TElement : ObjectElement where TObject : BindableObject =>
        (TElement)((ObjectElement)element with { RefCell = target?.Cell });
}
