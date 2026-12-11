namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// An element whose native is a non-visual <see cref="BindableObject"/> that isn't a view (spec 907 §5.2): a chart's
/// series, a map's pin. It has no <see cref="ViewModifiers"/> and no place in the visual tree: it can be the child only of
/// a collection slot of a visual parent (<see cref="Microsoft.UI.Reactor.Hosting.SlotKind.Collection"/>), where it mounts into the parent's
/// existing collection; anywhere else the engine reports an error naming the element. Its native is never laid out,
/// bridged or released (it has no handler): its unmount only removes it from the collection. Keys, refs and ownership
/// epochs work as for views. Describe one with an <see cref="Handlers.ObjectDescriptor{TElement, TObject}"/>; the wrapper
/// generator emits both from <c>[GenerateReactorObject(typeof(T))]</c>.
/// </summary>
public abstract record ObjectElement : Element;
