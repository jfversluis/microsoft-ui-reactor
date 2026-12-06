using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// The base of every <c>XamlHost</c> element: a MAUI <see cref="View"/> that Reactor hosts in its tree (spec 907 §3.1).
/// One handler renders the whole family, on both registries; the hosted view is always a Controls view.
/// </summary>
public abstract record XamlHostElementBase : ViewElement
{
    private protected XamlHostElementBase() { }

    /// <summary>Two hosts update in place only when their keys match; a changed key remounts (spec 907 XH10).</summary>
    public string? TypeKey { get; init; }

    /// <summary>
    /// The app owns the view (<c>.Retain()</c>, or the instance form): Reactor detaches it at unmount, never releases it,
    /// and keeps MAUI's own disconnect walks off it while it hosts it (spec 907 XH3, OW3, OW6).
    /// </summary>
    public bool Retain { get; init; }

    /// <summary>Creates (or, for the instance form, returns) the view, with the element's values written (XH2 steps 1–2).</summary>
    internal abstract View Create(HandlerContext<XamlHostElementBase> context);

    /// <summary>Writes what changed from <paramref name="previous"/> (XH4).</summary>
    internal abstract void Update(XamlHostElementBase previous, View view);

    /// <summary>Whether this element can update the view <paramref name="previous"/> mounted (XH10).</summary>
    internal virtual bool CanUpdate(XamlHostElementBase previous) => TypeKey == previous.TypeKey && Retain == previous.Retain;
}

/// <summary>
/// An untyped <c>XamlHost</c>: a view a factory makes (once per mount), or the app's own instance, with an optional
/// updater that runs after creation and on every render whose element differs from the last (spec 907 XH4).
/// </summary>
public sealed record XamlHostElement : XamlHostElementBase
{
    internal XamlHostElement(Func<View>? factory, View? instance, Action<View>? updater)
    {
        Factory = factory;
        Instance = instance;
        Updater = updater;
    }

    /// <summary>Makes the view at mount (the factory form); null for the instance form.</summary>
    public Func<View>? Factory { get; init; }

    /// <summary>The app's own view (the instance form, compared by reference); null for the factory form.</summary>
    public View? Instance { get; init; }

    /// <summary>Runs after creation and on every update whose element differs from the last render's.</summary>
    public Action<View>? Updater { get; init; }

    internal override View Create(HandlerContext<XamlHostElementBase> context)
    {
        var view = Instance ?? Factory!() ?? throw new InvalidOperationException("A XamlHost factory returned null.");
        Updater?.Invoke(view);
        return view;
    }

    internal override void Update(XamlHostElementBase previous, View view)
    {
        if (!Equals(previous)) Updater?.Invoke(view);
    }

    internal override bool CanUpdate(XamlHostElementBase previous) =>
        base.CanUpdate(previous) && previous is XamlHostElement other && ReferenceEquals(Instance, other.Instance);
}

/// <summary>
/// A typed <c>XamlHost</c> (spec 907 §3.1, decision Q3): typed props compared by value, a factory that receives a live
/// <see cref="XamlHostContext{TProps}"/> for native events, and an update that runs whenever the props change.
/// </summary>
public sealed record XamlHostElement<TView, TProps> : XamlHostElementBase, IXamlHostProps<TProps> where TView : View
{
    internal XamlHostElement(TProps props, Func<XamlHostContext<TProps>, TView> factory, Action<TView, TProps>? update)
    {
        Props = props;
        Factory = factory;
        UpdateView = update;
    }

    /// <summary>The values the view shows; a change (by <see cref="EqualityComparer{T}.Default"/>) runs the update.</summary>
    public TProps Props { get; init; }

    /// <summary>Makes the view at mount.</summary>
    public Func<XamlHostContext<TProps>, TView> Factory { get; init; }

    /// <summary>Writes the props to the view: after creation and whenever they change.</summary>
    public Action<TView, TProps>? UpdateView { get; init; }

    internal override View Create(HandlerContext<XamlHostElementBase> context)
    {
        var hostContext = new XamlHostContext<TProps>(context.Node);
        var view = Factory(hostContext) ?? throw new InvalidOperationException("A XamlHost factory returned null.");
        XamlHostNested.Register(view, hostContext.UnmountNested);
        UpdateView?.Invoke(view, Props);
        return view;
    }

    internal override void Update(XamlHostElementBase previous, View view)
    {
        if (previous is XamlHostElement<TView, TProps> before && EqualityComparer<TProps>.Default.Equals(before.Props, Props)) return;
        UpdateView?.Invoke((TView)view, Props);
    }

    // Equality is the props' (and the shared settings'): a new factory or update closure alone doesn't make the element
    // differ, so an equal render runs nothing (XH4).
    public bool Equals(XamlHostElement<TView, TProps>? other) =>
        other is not null && base.Equals(other) && EqualityComparer<TProps>.Default.Equals(Props, other.Props);

    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Props);
}

/// <summary>
/// What a typed <c>XamlHost</c>'s factory receives (spec 907 XH5, XH6): the current owner's props for a native event
/// handled synchronously, and tickets for work that runs later.
/// </summary>
public sealed class XamlHostContext<TProps>
{
    private readonly Node _node;

    internal XamlHostContext(Node node) => _node = node;

    /// <summary>
    /// The props of the element that owns the view now, for synchronous use in a native event handler; <c>default</c>
    /// once it is unmounted or exiting (XH5).
    /// </summary>
    public TProps? Props => IsMounted && _node.Element is IXamlHostProps<TProps> element ? element.Props : default;

    /// <summary>Whether the element is mounted and not exiting.</summary>
    public bool IsMounted => !_node.Unmounted && !_node.Exiting && !_node.MovedAway;

    /// <summary>
    /// A ticket for work that runs after the event (a posted report, an <c>await</c>, a timer): valid only while the
    /// view's owner is the one it was taken under (XH6). Stale work reaches neither the old item nor the new one.
    /// </summary>
    public XamlHostTicket<TProps> Capture() => new(_node, XamlHostOwner.Of(_node));

    /// <summary>
    /// A nested Reactor tree for content inside the hosted view: a child root of this element that inherits its
    /// contexts, window, services and error boundaries (spec 907 RV8).
    /// </summary>
    public Hosting.ReactorView CreateReactorView(Element content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var view = Hosting.ReactorView.CreateNested(_node, content);
        (_nested ??= []).Add(view);
        return view;
    }

    private List<Hosting.ReactorView>? _nested;

    /// <summary>Unmounts the nested trees this context created; their owner's view left Reactor.</summary>
    internal void UnmountNested()
    {
        if (_nested is not { } nested) return;
        _nested = null;
        foreach (var view in nested) view.Unmount();
    }

    /// <summary>Reports an error from the hosted view to the error boundaries above the element (XH12).</summary>
    public void ReportError(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        _node.Root.ReportHandlerError(_node, error);
    }
}

/// <summary>A typed host's props, read through the live node.</summary>
internal interface IXamlHostProps<out TProps>
{
    TProps Props { get; }
}

/// <summary>Work captured under one owner of a hosted view (spec 907 XH6).</summary>
public readonly struct XamlHostTicket<TProps>
{
    private readonly Node? _node;
    private readonly XamlHostOwner? _owner;

    internal XamlHostTicket(Node node, XamlHostOwner? owner)
    {
        _node = node;
        _owner = owner;
    }

    /// <summary>
    /// The props of the owner the ticket was taken under, if it still owns the view: false once the element was unmounted,
    /// started exiting, its root was rebound (a recycled cell shows another item), or its native was replaced or moved.
    /// </summary>
    public bool TryGetProps(out TProps props)
    {
        if (_node is not null && _owner is { } owner && XamlHostOwner.Of(_node) == owner && _node.Element is IXamlHostProps<TProps> element)
        {
            props = element.Props;
            return true;
        }
        props = default!;
        return false;
    }
}

/// <summary>
/// The ownership epoch of a hosted view (spec 906 OW1, 907 XH6): the node, the rebinds of its roots and its native. Any
/// change (a rebind, a native change, a move, an unmount, an exit start) makes a captured epoch stale.
/// </summary>
internal readonly record struct XamlHostOwner(Node Node, long Rebinds, object? Native)
{
    public static XamlHostOwner? Of(Node node)
    {
        if (node.Unmounted || node.Exiting || node.MovedAway) return null;
        long rebinds = 0;
        for (var root = node.Root; root is not null; root = root.ContextParent?.Root) rebinds += root.RebindGeneration;
        return new XamlHostOwner(node, rebinds, node.Native);
    }
}

/// <summary>The nested trees of each hosted view (spec 907 RV8), unmounted when the view leaves Reactor.</summary>
internal static class XamlHostNested
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<View, Action> s_unmount = new();

    public static void Register(View view, Action unmount) => s_unmount.AddOrUpdate(view, unmount);

    public static void Unmount(View view)
    {
        if (!s_unmount.TryGetValue(view, out var unmount)) return;
        s_unmount.Remove(view);
        unmount();
    }
}
