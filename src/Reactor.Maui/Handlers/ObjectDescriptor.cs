using Microsoft.UI.Reactor.Hosting;
namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Describes how a non-visual element (<see cref="ObjectElement"/>) renders to a <see cref="BindableObject"/> that isn't
/// a view (spec 907 §5.2): the entries of <see cref="ControlDescriptor{TElement, TView}"/>, with no modifiers and no
/// release. Register it like any handler: <c>registry.Register(descriptor)</c>, or process-wide with
/// <see cref="Microsoft.UI.Reactor.Hosting.ElementHandlerRegistry.RegisterShared{TElement, TControl}"/>.
/// </summary>
public sealed class ObjectDescriptor<TElement, TObject> : Reactor.Hosting.IElementHandler<TElement, TObject>
    where TElement : ObjectElement
    where TObject : BindableObject
{
    private readonly DescriptorCore<TElement, TObject> _core;

    /// <param name="create">Creates the object for an element. Don't write the element's values here; entries do.</param>
    public ObjectDescriptor(Func<TElement, TObject> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        _core = new(create);
    }

    /// <summary>How the object hosts child elements (its view slots or collections), or <see langword="null"/>.</summary>
    public IChildrenStrategy<TElement, TObject>? Children { get; private set; }

    /// <summary>Binds a bindable property to a value of the element; <see langword="null"/> clears it.</summary>
    public ObjectDescriptor<TElement, TObject> Property<TValue>(
        BindableProperty property, Func<TElement, TValue> get, IEqualityComparer<TValue>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(get);
        DescriptorChecks.PropertyType<TValue>(property, nameof(get));
        return Add(new PropertyEntry<TElement, TObject, TValue>(property, get, comparer ?? EqualityComparer<TValue>.Default) { Member = property.PropertyName });
    }

    /// <summary>Writes a value of the element through <paramref name="set"/> on mount, and again whenever it changes.</summary>
    public ObjectDescriptor<TElement, TObject> OneWay<TValue>(
        Func<TElement, TValue> get, Action<TObject, TValue> set, IEqualityComparer<TValue>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        return Add(new OneWayEntry<TElement, TObject, TValue>(get, set, comparer ?? EqualityComparer<TValue>.Default));
    }

    /// <summary>Writes a value of the element once, on mount.</summary>
    public ObjectDescriptor<TElement, TObject> Initial<TValue>(Func<TElement, TValue> get, Action<TObject, TValue> set)
    {
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        return Add(new InitialEntry<TElement, TObject, TValue>(get, set));
    }

    /// <summary>A controlled value with WG6's armed echo match (<see cref="ControlDescriptor{TElement, TView}.ControlledArmed"/>).</summary>
    public ObjectDescriptor<TElement, TObject> ControlledArmed<TValue>(
        Func<TElement, bool> declared,
        Func<TElement, TValue> get,
        Action<TObject, TValue> set,
        Action<TObject, Action<TValue>> subscribe,
        Func<TElement, Action<TValue>?> callback,
        Func<TObject, TValue> readBack,
        IEqualityComparer<TValue>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(declared);
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(subscribe);
        ArgumentNullException.ThrowIfNull(callback);
        ArgumentNullException.ThrowIfNull(readBack);
        return Add(new ArmedControlledEntry<TElement, TObject, TValue>(declared, get, readBack, set, subscribe, callback, comparer ?? EqualityComparer<TValue>.Default));
    }

    /// <summary>
    /// A <see cref="DataTemplate"/> member whose views render a Reactor element for their item (spec 907 WG7d). Each
    /// view is a child tree of this element: it inherits the contexts and services above it, its errors reach the error
    /// boundaries above it, and it unmounts with it. A view bound to another item renders that item on the same tree;
    /// <paramref name="get"/> returning <see langword="null"/> clears the template. A new render function replaces the
    /// template, so pass a cached (static) one.
    /// </summary>
    /// <param name="get">The element's render function of an item; it may return <see langword="null"/> for nothing.</param>
    /// <param name="set">Sets the object's template member.</param>
    public ObjectDescriptor<TElement, TObject> Template(Func<TElement, Func<object?, Element?>?> get, Action<TObject, DataTemplate?> set)
    {
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        return Add(new TemplateEntry<TElement, TObject>(get, set));
    }

    /// <summary>Wires an event of the object, once, after the initial values are written (see <see cref="HandlerContext{TElement}.Report"/>).</summary>
    public ObjectDescriptor<TElement, TObject> Event(Action<HandlerContext<TElement>, TObject> wire)
    {
        ArgumentNullException.ThrowIfNull(wire);
        return Add(new EventEntry<TElement, TObject>(wire));
    }

    /// <summary>The entry added last writes first at the object's first parent (spec 907 WG11); see <see cref="ControlDescriptor{TElement, TView}.AfterParent"/>.</summary>
    public ObjectDescriptor<TElement, TObject> AfterParent(string member, string? after = null)
    {
        _core.AfterParent(member, after);
        return this;
    }

    /// <summary>Sets how the object hosts child elements.</summary>
    public ObjectDescriptor<TElement, TObject> WithChildren(IChildrenStrategy<TElement, TObject> children)
    {
        Children = children ?? throw new ArgumentNullException(nameof(children));
        return this;
    }

    /// <summary>Releases what the object acquired outside the entries, when its element is unmounted.</summary>
    public ObjectDescriptor<TElement, TObject> WithUnmount(Action<TObject> unmount)
    {
        _core.Unmounted = unmount ?? throw new ArgumentNullException(nameof(unmount));
        return this;
    }

    /// <summary>Decides whether a new element can update the object mounted for the old one; <see langword="false"/> remounts it.</summary>
    public ObjectDescriptor<TElement, TObject> WithCanUpdate(Func<TElement, TElement, bool> canUpdate)
    {
        _core.CanUpdate = canUpdate ?? throw new ArgumentNullException(nameof(canUpdate));
        return this;
    }

    private ObjectDescriptor<TElement, TObject> Add(DescriptorEntry<TElement, TObject> entry)
    {
        _core.Add(entry);
        return this;
    }

    TObject Reactor.Hosting.IElementHandler<TElement, TObject>.Mount(HandlerContext<TElement> context, TElement element)
    {
        var native = _core.Create(context, element);
        _core.Wire(context, native, element);
        return native;
    }

    void Reactor.Hosting.IElementHandler<TElement, TObject>.Update(HandlerContext<TElement> context, TElement oldElement, TElement newElement, TObject control) =>
        _core.Update(context, oldElement, newElement, control);

    void Reactor.Hosting.IElementHandler<TElement, TObject>.Unmount(TObject control) => _core.Unmount(control);

    bool Reactor.Hosting.IElementHandler<TElement, TObject>.CanUpdate(TElement oldElement, TElement newElement) =>
        _core.UpdatesInPlace(oldElement, newElement);
}

/// <summary>Creates <see cref="ObjectDescriptor{TElement, TObject}"/>s.</summary>
public static class ObjectDescriptor
{
    /// <summary>A descriptor whose objects are created with <typeparamref name="TObject"/>'s parameterless constructor.</summary>
    public static ObjectDescriptor<TElement, TObject> Create<TElement, TObject>()
        where TElement : ObjectElement
        where TObject : BindableObject, new() => new(static _ => new TObject());
}
