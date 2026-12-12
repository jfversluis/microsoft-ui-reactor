using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Describes how an element renders to a Controls view, as a list of entries, and implements its
/// handler (spec 901 §16). The verbs follow WinUI's <c>ControlDescriptor</c>: <see cref="Property"/>
/// and <see cref="OneWay"/> for values Reactor owns, <see cref="Initial"/> for values set once,
/// <see cref="Controlled"/> for a value the user can change and the element declares, and
/// <see cref="Event"/> for anything else the view reports. The element's shared modifiers
/// (<see cref="ViewModifiers"/>) are applied too, as on every built-in control.
/// </summary>
/// <remarks>
/// On mount, the view is created, every entry writes its initial value, the modifiers are applied,
/// and only then are events wired, so no initial write is reported as input. On update, each entry
/// writes only what changed. Register the descriptor like any handler:
/// <c>registry.Register(descriptor)</c>.
/// </remarks>
public sealed class ControlDescriptor<TElement, TView> : Reactor.Hosting.IElementHandler<TElement, TView>
    where TElement : ViewElement
    where TView : View
{
    private readonly DescriptorCore<TElement, TView> _core;

    /// <param name="create">Creates the view for an element. Don't write the element's values here; entries do.</param>
    public ControlDescriptor(Func<TElement, TView> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        _core = new(create);
    }

    /// <summary>How the view hosts child elements, or <see langword="null"/> for a leaf.</summary>
    public IChildrenStrategy<TElement, TView>? Children { get; private set; }

    /// <summary>
    /// Binds a bindable property to a value of the element. A changed value is written; a value that
    /// becomes <see langword="null"/> clears the property, so the control's default or its style applies.
    /// </summary>
    public ControlDescriptor<TElement, TView> Property<TValue>(
        BindableProperty property, Func<TElement, TValue> get, IEqualityComparer<TValue>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(get);
        DescriptorChecks.PropertyType<TValue>(property, nameof(get));
        return Add(new PropertyEntry<TElement, TView, TValue>(property, get, comparer ?? EqualityComparer<TValue>.Default) { Member = property.PropertyName });
    }

    /// <summary>Writes a value of the element through <paramref name="set"/> on mount, and again whenever it changes.</summary>
    public ControlDescriptor<TElement, TView> OneWay<TValue>(
        Func<TElement, TValue> get, Action<TView, TValue> set, IEqualityComparer<TValue>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        return Add(new OneWayEntry<TElement, TView, TValue>(get, set, comparer ?? EqualityComparer<TValue>.Default));
    }

    /// <summary>Writes a value of the element once, on mount. Later changes are ignored.</summary>
    public ControlDescriptor<TElement, TView> Initial<TValue>(Func<TElement, TValue> get, Action<TView, TValue> set)
    {
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        return Add(new InitialEntry<TElement, TView, TValue>(get, set));
    }

    /// <summary>
    /// A value the user can change and the element declares, such as a switch's state. The view always
    /// shows the declared value: Reactor's own writes are not reported, the user's changes are reported
    /// through <paramref name="callback"/>, and if the app doesn't accept one (its state doesn't change),
    /// the view returns to the declared value. The parameters follow WinUI's <c>Controlled</c>; MAUI
    /// needs no <c>unsubscribe</c>, because a view is never reused.
    /// </summary>
    /// <param name="get">The value the element declares.</param>
    /// <param name="set">Shows a value. Its change event must be raised inside the write.</param>
    /// <param name="subscribe">Subscribes to the view's change event, reporting the new value.</param>
    /// <param name="callback">The element's callback for a change, if it has one.</param>
    /// <param name="readBack">The value the view shows now. A write happens only when it differs from <paramref name="get"/>.</param>
    /// <param name="comparer">Compares the view's value with the declared one.</param>
    public ControlDescriptor<TElement, TView> Controlled<TValue>(
        Func<TElement, TValue> get,
        Action<TView, TValue> set,
        Action<TView, Action<TValue>> subscribe,
        Func<TElement, Action<TValue>?> callback,
        Func<TView, TValue> readBack,
        IEqualityComparer<TValue>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(subscribe);
        ArgumentNullException.ThrowIfNull(callback);
        ArgumentNullException.ThrowIfNull(readBack);
        return Add(new ControlledEntry<TElement, TView, TValue>(get, readBack, set, subscribe, callback, comparer ?? EqualityComparer<TValue>.Default));
    }

    /// <summary>
    /// A controlled value whose view may raise its change event for Reactor's own write after the write returns (spec
    /// 907 WG6; Syncfusion's <c>SelectionChanged</c> on iOS, X2b). Reactor's write arms a one-shot match on the value it
    /// wrote: the first change event with that value is its echo and is dropped, inside the write or later; the first
    /// with another value is the user's, is reported, and clears the arm. A write that changes nothing arms nothing, and
    /// an unmount, rebind or new write discards the arm. Otherwise as <see cref="Controlled{TValue}"/>.
    /// </summary>
    /// <param name="declared">Whether the element declares the value; when it doesn't, the view owns it and nothing is written.</param>
    /// <param name="get">The value the element declares.</param>
    /// <param name="set">Shows a value. Its change event may be raised inside the write or later.</param>
    /// <param name="subscribe">Subscribes to the view's change event, reporting the new value.</param>
    /// <param name="callback">The element's callback for a change, if it has one.</param>
    /// <param name="readBack">The value the view shows now. A write happens only when it differs from <paramref name="get"/>.</param>
    /// <param name="comparer">Compares values.</param>
    public ControlDescriptor<TElement, TView> ControlledArmed<TValue>(
        Func<TElement, bool> declared,
        Func<TElement, TValue> get,
        Action<TView, TValue> set,
        Action<TView, Action<TValue>> subscribe,
        Func<TElement, Action<TValue>?> callback,
        Func<TView, TValue> readBack,
        IEqualityComparer<TValue>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(declared);
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(subscribe);
        ArgumentNullException.ThrowIfNull(callback);
        ArgumentNullException.ThrowIfNull(readBack);
        return Add(new ArmedControlledEntry<TElement, TView, TValue>(declared, get, readBack, set, subscribe, callback, comparer ?? EqualityComparer<TValue>.Default));
    }

    /// <summary>
    /// A <see cref="DataTemplate"/> member whose views render a Reactor element for their item (spec 907 WG7d). Each
    /// view is a child tree of this element: it inherits the contexts and services above it, its errors reach the error
    /// boundaries above it, and it unmounts with it. A view bound to another item renders that item on the same tree;
    /// <paramref name="get"/> returning <see langword="null"/> clears the template. A new render function replaces the
    /// template, so pass a cached (static) one.
    /// </summary>
    /// <param name="get">The element's render function of an item; it may return <see langword="null"/> for nothing.</param>
    /// <param name="set">Sets the view's template member.</param>
    public ControlDescriptor<TElement, TView> Template(Func<TElement, Func<object?, Element?>?> get, Action<TView, DataTemplate?> set)
    {
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        return Add(new TemplateEntry<TElement, TView>(get, set));
    }

    /// <summary>
    /// Wires an event of the view, once, after the initial values are written. Invoke the element's
    /// callbacks through <see cref="HandlerContext{TElement}.Live"/>, which is <see langword="null"/>
    /// once the element is unmounted: <c>(context, view) =&gt; view.Completed += (_, _) =&gt; context.Live?.OnCompleted?.Invoke()</c>.
    /// </summary>
    public ControlDescriptor<TElement, TView> Event(Action<HandlerContext<TElement>, TView> wire)
    {
        ArgumentNullException.ThrowIfNull(wire);
        return Add(new EventEntry<TElement, TView>(wire));
    }

    /// <summary>
    /// Makes the entry added last write first at the view's first non-null <c>Parent</c> instead of at mount (spec 907
    /// WG11), for a member the control can't take before it has one. The deferred writes run in one turn, each after the
    /// one <paramref name="after"/> names, with the element's latest value; an unmount before the parent cancels them,
    /// and a write that throws is reported to the element's error boundaries.
    /// </summary>
    /// <param name="member">The member's name, for <paramref name="after"/> and error messages.</param>
    /// <param name="after">Another deferred member to write first.</param>
    public ControlDescriptor<TElement, TView> AfterParent(string member, string? after = null)
    {
        _core.AfterParent(member, after);
        return this;
    }

    /// <summary>Sets how the view hosts child elements. Children are reconciled after the view's own values are written.</summary>
    public ControlDescriptor<TElement, TView> WithChildren(IChildrenStrategy<TElement, TView> children)
    {
        Children = children ?? throw new ArgumentNullException(nameof(children));
        return this;
    }

    /// <summary>Releases what the view acquired outside the entries, when its element is unmounted.</summary>
    public ControlDescriptor<TElement, TView> WithUnmount(Action<TView> unmount)
    {
        _core.Unmounted = unmount ?? throw new ArgumentNullException(nameof(unmount));
        return this;
    }

    /// <summary>
    /// Decides whether a new element can update the view mounted for the old one. Return
    /// <see langword="false"/> when the change needs a new view; Reactor then remounts it.
    /// </summary>
    public ControlDescriptor<TElement, TView> WithCanUpdate(Func<TElement, TElement, bool> canUpdate)
    {
        _core.CanUpdate = canUpdate ?? throw new ArgumentNullException(nameof(canUpdate));
        return this;
    }

    /// <summary>For tests: whether <paramref name="view"/>'s writes at its first parent are still waiting.</summary>
    internal bool AwaitsParent(TView view) => _core.AwaitsParent(view);

    /// <summary>For tests: the views <paramref name="view"/>'s templates created that still hold a tree.</summary>
    internal int LiveTemplateViews(TView view) => _core.LiveTemplateViews(view);

    /// <summary>For tests: the outstanding armed echo matches on <paramref name="view"/> (WG6).</summary>
    internal int ArmedOn(TView view) => _core.ArmedOn(view);

    private ControlDescriptor<TElement, TView> Add(DescriptorEntry<TElement, TView> entry)
    {
        _core.Add(entry);
        return this;
    }

    TView Reactor.Hosting.IElementHandler<TElement, TView>.Mount(HandlerContext<TElement> context, TElement element)
    {
        var view = _core.Create(context, element);
        ViewApplier.Apply(context, view, null, element.Modifiers, mounting: true);
        _core.Wire(context, view, element);
        return view;
    }

    void Reactor.Hosting.IElementHandler<TElement, TView>.Update(HandlerContext<TElement> context, TElement oldElement, TElement newElement, TView control)
    {
        _core.Update(context, oldElement, newElement, control);
        ViewApplier.Apply(context, control, oldElement.Modifiers, newElement.Modifiers, mounting: false);
    }

    void Reactor.Hosting.IElementHandler<TElement, TView>.Unmount(TView control) => _core.Unmount(control);

    bool Reactor.Hosting.IElementHandler<TElement, TView>.CanUpdate(TElement oldElement, TElement newElement) =>
        _core.UpdatesInPlace(oldElement, newElement);
}

/// <summary>Argument checks the descriptors share.</summary>
internal static class DescriptorChecks
{
    // A value of the wrong type compiles, and MAUI would drop the write at run time.
    public static void PropertyType<TValue>(BindableProperty property, string parameter)
    {
        var valueType = Nullable.GetUnderlyingType(typeof(TValue)) ?? typeof(TValue);
        if (!property.ReturnType.IsAssignableFrom(valueType))
            throw new ArgumentException(
                $"{property.PropertyName} holds {property.ReturnType.Name} values, but the element gives {valueType.Name}.", parameter);
    }

    public static void AfterParent<TElement, TNative>(List<DescriptorEntry<TElement, TNative>> entries, string member)
        where TElement : Element
        where TNative : BindableObject
    {
        ArgumentException.ThrowIfNullOrEmpty(member);
        if (entries.Count == 0) throw new InvalidOperationException("AfterParent applies to the entry added last; add one first.");
        if (entries[^1] is EventEntry<TElement, TNative>) throw new InvalidOperationException("AfterParent applies to a value entry, not an event.");
        if (entries[^1].AtParent) throw new InvalidOperationException($"The entry added last is already written at the parent ({entries[^1].Member}).");
    }
}

/// <summary>Creates <see cref="ControlDescriptor{TElement, TView}"/>s.</summary>
public static class ControlDescriptor
{
    /// <summary>A descriptor whose views are created with <typeparamref name="TView"/>'s parameterless constructor.</summary>
    public static ControlDescriptor<TElement, TView> Create<TElement, TView>()
        where TElement : ViewElement
        where TView : View, new() => new(static _ => new TView());
}

/// <summary>Entries for the settings every text element shares.</summary>
public static class ControlDescriptorExtensions
{
    /// <summary>
    /// Binds a text element's font and text color (<see cref="TextViewElement"/>) to the bindable
    /// properties every Controls text view shares.
    /// </summary>
    public static ControlDescriptor<TElement, TView> TextProperties<TElement, TView>(this ControlDescriptor<TElement, TView> descriptor)
        where TElement : TextViewElement
        where TView : View, Microsoft.Maui.Controls.Internals.IFontElement, Microsoft.Maui.Controls.ITextElement =>
        descriptor
            .Property(Label.FontSizeProperty, static e => e.FontSize)
            .Property(Label.FontAttributesProperty, static e => e.FontAttributes)
            .Property(Label.FontFamilyProperty, static e => e.FontFamily)
            .Property(Label.TextColorProperty, static e => e.TextColor)
            .Property(Label.CharacterSpacingProperty, static e => e.CharacterSpacing);
}
