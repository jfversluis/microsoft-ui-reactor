using Microsoft.UI.Reactor.Core;

namespace Microsoft.UI.Reactor.Hosting;

internal enum NodeKind
{
    Empty,
    Group,
    Component,
    Func,
    Memo,
    Provider,
    Boundary,
    Styles,
    Host,
}

/// <summary>
/// One mounted element. The MAUI renderer keeps this tree itself instead of attaching state to
/// native controls, and gives components no native anchor (spec 065, spec 067 §11.1). A component
/// node's state is the shared core's <see cref="ComponentNode"/>, so the core's skip gate and render
/// kernel run on it (spec 067 §13).
/// </summary>
internal sealed class Node : ComponentNode, ILiveElement
{
    public Node(Element element, Node? parent, NodeKind kind, ReactorRoot root)
    {
        base.Element = element;
        Parent = parent;
        Kind = kind;
        Root = root;
        Depth = parent is null ? 0 : parent.Depth + 1;
        // Fixed for the node's lifetime: its ancestors never change (a child root's ContextParent
        // is set before it mounts anything).
        var above = parent ?? root.ContextParent;
        NearestProvider = above is null ? null : above.Kind == NodeKind.Provider ? above : above.NearestProvider;
        NearestScope = above is null ? null : above.Kind == NodeKind.Styles ? above : above.NearestScope;
    }

    /// <summary>
    /// The nearest <c>WithStyles</c> scope above this node, fixed at creation like <see cref="NearestProvider"/>; a
    /// child root continues its owner's scope (spec 071 §2.7 rules 3 and 6).
    /// </summary>
    public Node? NearestScope { get; }

    /// <summary>A styles node's scope.</summary>
    public Maui.StyleScope? Scope { get; set; }

    /// <summary>The element this node currently renders.</summary>
    public new Element Element { get => (Element)base.Element!; set => base.Element = value; }

    /// <summary>The class component instance (component nodes only).</summary>
    public new Component? Component { get => (Component?)base.Component; set => base.Component = value; }

    public Node? Parent { get; }
    public ReactorRoot Root { get; }
    public int Depth { get; }
    public NodeKind Kind { get; }
    public List<Node> Children { get; set; } = [];

    /// <summary>The child elements the last reconcile mounted <see cref="Children"/> for, nulls and empties included.</summary>
    public Element[] ChildElements { get; set; } = [];

    /// <summary><see cref="Children"/> as the core's child diff edits it.</summary>
    public IChildList<Node> ChildList => _childList ??= new NodeChildList(this);
    private NodeChildList? _childList;

    // Host nodes only.
    public IHandlerAdapter? Handler { get; set; }
    public object? Native
    {
        get => _native;
        set
        {
            _native = value;
            NativeIsDirect = value is Microsoft.UI.Reactor.Maui.Direct.DirectView;
        }
    }

    private object? _native;

    /// <summary>Whether <see cref="Native"/> is a direct view; tested once, since every update of every host asks.</summary>
    public bool NativeIsDirect { get; private set; }

    /// <summary>
    /// What the handler was last given (spec 071 §2.3): the declaration with its theme bindings resolved, or the
    /// declaration itself when nothing is projected. <see cref="Element"/> stays the declaration.
    /// </summary>
    public Element? Applied { get; set; }

    /// <summary>The theme generation <see cref="Applied"/> was projected for.</summary>
    public long ThemeGeneration { get; set; }

    /// <summary>Whether the node is in its top root's theme set (it has a binding a theme change can change).</summary>
    public bool ThemeEnrolled { get; set; }

    // Enabling and input transparency (spec 071 §2.8, §2.11.2). Own: the applied element's value (declaration, binding,
    // style). Effective (direct hosts only): what Reactor writes to the direct view, the own value combined with the
    // parent's. ProjectedDisabled: the state the applied element's Disabled variant was resolved for.
    public bool OwnEnabled { get; set; } = true;
    public bool OwnTransparent { get; set; }
    public bool EffectiveEnabled { get; set; } = true;
    public bool EffectiveTransparent { get; set; }
    public bool ProjectedDisabled { get; set; }

    /// <summary>The own IsEnabled value (declaration, binding or style), unset as null.</summary>
    public bool? OwnEnabledDeclared { get; set; }

    // What Applied was projected from, so an unchanged projection reuses it without a copy.
    public Element? ProjectedFrom { get; set; }
    public object? ProjectedEntry { get; set; }
    public bool ProjectedDark { get; set; }

    /// <summary>For a host with a backend choice: whether it was mounted as a direct view (spec 071 §2.11).</summary>
    public bool DirectBackend { get; set; }

    /// <summary>Whether the host's view is registered with Android's default resolver (spec 071 §2.9).</summary>
    public bool DefaultsRegistered { get; set; }

    /// <summary>A Controls host's watch of its MAUI <c>IsEnabled</c>, while its style has a Disabled variant.</summary>
    public System.ComponentModel.PropertyChangedEventHandler? EnabledWatch { get; set; }

    /// <summary>The ref cell this host node bound, released when it unmounts (spec 070 §2.4).</summary>
    public ElementRefCell? BoundRef { get; set; }

    // Component, function and memo nodes: the callback their hooks' setters call. Created once.
    public Action? Rerender { get; set; }

    /// <summary>The hook storage of a component, function or memo node.</summary>
    public RenderContext? HookContext => base.Component?.Context ?? Context;

    // Provider nodes: the value as the core's context scope takes it, and the components that read it.
    public Dictionary<ContextBase, object?>? Provided { get; set; }
    public HashSet<Node>? Subscribers { get; set; }

    // Component nodes: the providers this component reads, so it can unsubscribe on unmount.
    public HashSet<Node>? Subscriptions { get; set; }

    // Boundary nodes: the error currently shown through the fallback, if any.
    public Exception? Error { get; set; }

    public bool Dirty { get; set; }
    public bool Unmounted { get; set; }

    public bool IsRenderable => Kind is NodeKind.Component or NodeKind.Func or NodeKind.Memo;

    /// <summary>
    /// The nearest provider above this node; a child root's tree continues at the element that
    /// created it. Each provider links to the next one up, so context lookups walk providers only.
    /// </summary>
    public Node? NearestProvider { get; }

    private sealed class NodeChildList(Node parent) : IChildList<Node>
    {
        public int Count => parent.Children.Count;
        public Node Get(int index) => parent.Children[index];
        public void Insert(int index, Node element) => parent.Children.Insert(index, element);
        public void RemoveAt(int index) => parent.Children.RemoveAt(index);
        public void Replace(int index, Node element) => parent.Children[index] = element;

        public void Move(int oldIndex, int newIndex)
        {
            var node = parent.Children[oldIndex];
            parent.Children.RemoveAt(oldIndex);
            parent.Children.Insert(newIndex, node);
        }
    }
}
