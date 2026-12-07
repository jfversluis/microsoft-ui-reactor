using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;

namespace Microsoft.UI.Reactor.Maui.Hosting;

/// <summary>
/// Reactor inside a XAML page or layout (spec 907 RV; WinUI's <c>ReactorHostControl</c> under MAUI's view naming). It
/// measures as a <see cref="ContentView"/> of its content and provides <see cref="MauiContexts.Window"/>,
/// <see cref="MauiContexts.Page"/> and <see cref="ReactorServices.Scope"/> (its window's services, or those it was given).
/// </summary>
/// <remarks>
/// From XAML, set <see cref="ComponentType"/> (or <see cref="ComponentFactory"/>, which wins) and <see cref="Props"/>: the
/// view activates at its first handler connection, so every property XAML assigns is in place, and the component receives
/// <see cref="Props"/> before its first render. <c>Unloaded</c> never unmounts the tree; MAUI's disconnect of the view does
/// (unless its <c>HandlerDisconnectPolicy</c> is <c>Manual</c>), and a reconnect remounts it fresh. <see cref="Unmount"/>
/// ends it until the next <see cref="Render"/> or <see cref="Mount(Component)"/>.
/// </remarks>
public class ReactorView : ContentView
{
    /// <summary>The props the component receives (WinUI's <c>Props</c>); a new value re-renders it with its state kept.</summary>
    public static readonly BindableProperty PropsProperty;

    // IL2111 (a trimmed or AOT consumer of ReactorView): BindableProperty.Create's declaring-type annotation marks this
    // type's public properties as reflected on, ComponentType's annotated setter among them. ComponentType isn't bindable,
    // so MAUI never sets it by reflection: compiled XAML and code call the setter, whose annotation keeps the constructor.
    [UnconditionalSuppressMessage("Trimming", "IL2111", Justification = "ComponentType isn't a bindable property; compiled XAML and code call its annotated setter.")]
    static ReactorView() =>
        PropsProperty = BindableProperty.Create(nameof(Props), typeof(object), typeof(ReactorView), null,
            propertyChanged: static (b, _, _) => ((ReactorView)b).OnPropsChanged());

    private readonly ReactorRoot? _childRoot;
    private ElementHandlerRegistry? _registry;
    private Action<Exception>? _unhandled;
    private readonly HostedTree _tree;
    private Func<Component>? _componentFactory;
    private int _generation;
    private Element? _element;
    private bool _usesComponent;

    /// <summary>For XAML: set <see cref="ComponentType"/> or <see cref="ComponentFactory"/>, and <see cref="Props"/>.</summary>
    public ReactorView() : this(null, null, null, xaml: true) { }

    /// <summary>Hosts <paramref name="root"/>: mounted now if <paramref name="services"/> (or <see cref="ReactorServices.Default"/>) is given, else at the first handler connection.</summary>
    public ReactorView(Element root, ElementHandlerRegistry? registry = null, IServiceProvider? services = null)
        : this(root ?? throw new ArgumentNullException(nameof(root)), registry, services, xaml: false) { }

    private ReactorView(Element? root, ElementHandlerRegistry? registry, IServiceProvider? services, bool xaml, ReactorRoot? childRoot = null)
    {
        _registry = registry;
        _childRoot = childRoot;
        _tree = new HostedTree(this, CreateRoot, services, activateAtConnectionOnly: xaml, inherits: childRoot is not null)
        {
            Wrap = (element, window) => MauiContexts.Page.Provide(NearestPage(), MauiContexts.Window.Provide(window, element)),
        };
        if (root is not null)
        {
            _element = root;
            _tree.Show(() => _element);
        }
    }

    /// <summary>A view whose tree is a child root of <paramref name="owner"/> (spec 907 RV8): it inherits its contexts and boundaries.</summary>
    internal static ReactorView CreateNested(Node owner, Element content)
    {
        ReactorView? view = null;
        var child = owner.Root.CreateChildRoot(owner, native => view!.SetRootNative(native));
        view = new ReactorView(null, null, null, xaml: false, child) { Nested = true };
        view._element = content;
        view._tree.Show(() => view._element);
        return view;
    }

    /// <summary>Whether the tree is a child root of a hosted element (it inherits its services from there).</summary>
    internal bool Nested { get; private init; }

    /// <summary>Whether the tree is mounted now; for tests and diagnostics.</summary>
    internal bool IsMounted => _tree.IsMounted;

    /// <summary>The services the mounted tree was given; for tests.</summary>
    internal ServiceScope? Scope => _tree.Scope;

    /// <summary>
    /// The registry the tree is built with (the Controls registry when null). The root is created when the view first
    /// mounts, so XAML and object initializers can set it; setting another registry afterwards throws.
    /// </summary>
    public ElementHandlerRegistry? Registry
    {
        get => _registry;
        set
        {
            if (ReferenceEquals(_registry, value)) return;
            if (_tree.RootIfCreated is not null && _childRoot is null)
                throw new InvalidOperationException("ReactorView.Registry is read when the view first mounts; set it before then.");
            _registry = value;
        }
    }

    private ReactorRoot CreateRoot()
    {
        var root = _childRoot ?? new ReactorRoot(_registry ?? MauiHandlers.CreateRegistry(), new MauiRenderScheduler(Dispatcher), SetRootNative);
        root.ThemeProbe ??= new WindowThemeProbe(() => Window);
        // Subscribers added before the root existed (an object initializer, XAML) move to it.
        if (_unhandled is { } subscribed) root.UnhandledException += subscribed;
        return root;
    }

    /// <summary>
    /// The component type to mount (from XAML: <c>ComponentType="{x:Type local:Counter}"</c>); <see cref="ComponentFactory"/>
    /// wins if both are set. A plain property, as WinUI's: compiled XAML calls its setter, whose annotation keeps the type's
    /// constructor in a trimmed app (a bindable property's <c>SetValue</c> would carry no annotation).
    /// </summary>
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
    public Type? ComponentType
    {
        [UnconditionalSuppressMessage("Trimming", "IL2078", Justification = "Only the annotated setter writes the field.")]
        get => _componentType;
        set
        {
            if (_componentType == value) return;
            if (value is not null) ValidateComponentType(value);
            _componentType = value;
            OnComponentChanged();
        }
    }

    // WinUI's ReactorHostControl.ValidateComponentType: rejected before any constructor runs.
    private static void ValidateComponentType(Type type)
    {
        if (!typeof(Component).IsAssignableFrom(type))
            throw new ArgumentException(
                $"ReactorView.ComponentType must derive from {typeof(Component).FullName}; '{type.FullName}' does not.", nameof(ComponentType));
        if (type.IsAbstract || type.ContainsGenericParameters)
            throw new ArgumentException(
                $"ReactorView.ComponentType must be a concrete, closed component type; '{type.FullName}' is {(type.IsAbstract ? "abstract" : "an open generic")}.",
                nameof(ComponentType));
    }

    // Unannotated: a base type's type-level annotation reflects on this type's fields (IL2114 on an annotated field).
    private Type? _componentType;

    /// <summary>The props the component receives, before its first render and on every change.</summary>
    public object? Props
    {
        get => GetValue(PropsProperty);
        set => SetValue(PropsProperty, value);
    }

    /// <summary>Creates the component to mount; wins over <see cref="ComponentType"/>. A new factory remounts.</summary>
    public Func<Component>? ComponentFactory
    {
        get => _componentFactory;
        set
        {
            if (ReferenceEquals(_componentFactory, value)) return;
            _componentFactory = value;
            OnComponentChanged();
        }
    }

    /// <summary>Raised for errors no error boundary caught, after the tree has been unmounted.</summary>
    public event Action<Exception>? UnhandledException
    {
        add
        {
            if (_tree.RootIfCreated is { } root) root.UnhandledException += value;
            else _unhandled += value;
        }
        remove
        {
            if (_tree.RootIfCreated is { } root) root.UnhandledException -= value;
            _unhandled -= value;
        }
    }

    /// <summary>Renders <paramref name="root"/>, keeping the state of everything that still matches (RV2).</summary>
    public void Render(Element root)
    {
        ArgumentNullException.ThrowIfNull(root);
        _usesComponent = false;
        _element = root;
        _tree.Show(() => _element);
    }

    /// <summary>Mounts <paramref name="component"/> (this instance), replacing what was there.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "The element carries a Factory, so the engine never constructs the type; it only names the instance.")]
    public void Mount(Component component)
    {
        ArgumentNullException.ThrowIfNull(component);
        _usesComponent = false;
        // Each mount (a reconnect remounts, RV4) starts the instance with fresh hook state.
        _element = new ComponentElement(component.GetType()) { Factory = () => Fresh(component), Key = $"reactor-view-{++_generation}" };
        _tree.Show(() => _element);
    }

    /// <summary>Mounts an inline function component, replacing what was there.</summary>
    public void Mount(Func<RenderContext, Element> render)
    {
        ArgumentNullException.ThrowIfNull(render);
        _usesComponent = false;
        _element = new FuncElement(render) { Key = $"reactor-view-{++_generation}" };
        _tree.Show(() => _element);
    }

    /// <summary>Unmounts the tree, running every cleanup; it stays unmounted until the next render or mount (RV4).</summary>
    public void Unmount() => _tree.Unmount();

    private void OnComponentChanged()
    {
        _usesComponent = ComponentFactory is not null || ComponentType is not null;
        if (!_usesComponent) return;
        _generation++;
        _element = null;
        _tree.Show(ComponentElementNow);
    }

    private void OnPropsChanged()
    {
        if (_usesComponent) _tree.Refresh();
    }

    private Element? ComponentElementNow()
    {
        if (_element is not null) return _element;
        // A factory's type is known only once it runs: the element names the base type, and each mount calls the factory.
        if (ComponentFactory is { } factory)
            return new ComponentElement(typeof(Component), Props) { Factory = factory, Key = $"reactor-view-{_generation}" };
        return ComponentType is { } type ? new ComponentElement(type, Props) { Key = $"reactor-view-{_generation}" } : null;
    }

    private static Component Fresh(Component component)
    {
        component.Context = new RenderContext();
        return component;
    }

    private Page? NearestPage()
    {
        for (var parent = Parent; parent is not null; parent = parent.Parent)
            if (parent is Page page) return page;
        return null;
    }

    private void SetRootNative(object? native)
    {
        if (native is Page)
            throw new InvalidOperationException("A ReactorView hosts a view. Use ReactorWindow to host pages and navigation.");
        Content = native is null ? null : Microsoft.UI.Reactor.Maui.Handlers.Props.AsView(native);
    }
}
