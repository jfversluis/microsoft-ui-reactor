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
/// native controls, and gives components no native anchor (spec 900, spec 901 §11.1). A component
/// node's state is the shared core's <see cref="ComponentNode"/>, so the core's skip gate and render
/// kernel run on it (spec 901 §13).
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
        _nearestContext = above is null ? null : above.Kind is NodeKind.Provider or NodeKind.Styles ? above : above._nearestContext;
    }

    // The nearest provider or styles node above this node, fixed at creation. Both chains share the one link: most trees
    // have neither, and a host is 8 B smaller (spec 905 §2.14 premise 6 (i)).
    private readonly Node? _nearestContext;

    /// <summary>
    /// The nearest <c>WithStyles</c> scope above this node, fixed at creation like <see cref="NearestProvider"/>; a
    /// child root continues its owner's scope (spec 905 §2.7 rules 3 and 6).
    /// </summary>
    public Node? NearestScope
    {
        get
        {
            var node = _nearestContext;
            while (node is { Kind: NodeKind.Provider }) node = node._nearestContext;
            return node;
        }
    }

    /// <summary>A styles node's scope.</summary>
    public Maui.StyleScope? Scope
    {
        get => _look?.Scope;
        set { if (value is not null || _look is not null) Look.Scope = value; }
    }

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
    public bool NativeIsDirect { get => Has(Flag.NativeIsDirect); private set => Set(Flag.NativeIsDirect, value); }

    /// <summary>
    /// What the handler was last given (spec 905 §2.3): the declaration with its theme bindings resolved, or the
    /// declaration itself when nothing is projected. <see cref="Element"/> stays the declaration.
    /// </summary>
    public Element? Applied { get; set; }

    /// <summary>The theme generation <see cref="Applied"/> was projected for.</summary>
    public long ThemeGeneration
    {
        get => _look?.ThemeGeneration ?? 0;
        set { if (value != 0 || _look is not null) Look.ThemeGeneration = value; }
    }

    /// <summary>Whether the node is in its top root's theme set (it has a binding a theme change can change).</summary>
    public bool ThemeEnrolled { get => Has(Flag.ThemeEnrolled); set => Set(Flag.ThemeEnrolled, value); }

    // Enabling and input transparency (spec 905 §2.8, §2.11.2). Own: the applied element's value (declaration, binding,
    // style). Effective (direct hosts only): what Reactor writes to the direct view, the own value combined with the
    // parent's. ProjectedDisabled: the state the applied element's Disabled variant was resolved for.
    public bool OwnEnabled { get => !Has(Flag.OwnDisabled); set => Set(Flag.OwnDisabled, !value); }
    public bool OwnTransparent { get => Has(Flag.OwnTransparent); set => Set(Flag.OwnTransparent, value); }
    public bool EffectiveEnabled { get => !Has(Flag.EffectiveDisabled); set => Set(Flag.EffectiveDisabled, !value); }
    public bool EffectiveTransparent { get => Has(Flag.EffectiveTransparent); set => Set(Flag.EffectiveTransparent, value); }

    public bool ProjectedDisabled
    {
        get => _look?.ProjectedDisabled ?? false;
        set { if (value || _look is not null) Look.ProjectedDisabled = value; }
    }

    /// <summary>The own IsEnabled value (declaration, binding or style), unset as null.</summary>
    public bool? OwnEnabledDeclared
    {
        get => Has(Flag.OwnEnabledSet) ? Has(Flag.OwnEnabledValue) : null;
        set
        {
            Set(Flag.OwnEnabledSet, value.HasValue);
            Set(Flag.OwnEnabledValue, value == true);
        }
    }

    // What Applied was projected from, so an unchanged projection reuses it without a copy. Unset (no reuse) on a host
    // only the unstyled path has projected, which keeps no look state (premise 6 (i)).
    public Element? ProjectedFrom
    {
        get => _look?.ProjectedFrom;
        set { if (value is not null || _look is not null) Look.ProjectedFrom = value; }
    }

    public object? ProjectedEntry
    {
        get => _look?.ProjectedEntry;
        set { if (value is not null || _look is not null) Look.ProjectedEntry = value; }
    }

    public bool ProjectedDark
    {
        get => _look?.ProjectedDark ?? false;
        set { if (value || _look is not null) Look.ProjectedDark = value; }
    }

    /// <summary>For a host with a backend choice: whether it was mounted as a direct view (spec 905 §2.11).</summary>
    public bool DirectBackend { get => Has(Flag.DirectBackend); set => Set(Flag.DirectBackend, value); }

    /// <summary>Whether the host's view is registered with Android's default resolver (spec 905 §2.9).</summary>
    public bool DefaultsRegistered { get => Has(Flag.DefaultsRegistered); set => Set(Flag.DefaultsRegistered, value); }

    // Animations (spec 905 §3). Exiting: the node, or an ancestor, was removed and is playing its exit (§3.4.5 E2): no
    // reconciliation, no input, no passes. Detached: an exiting host's native was taken out of the native tree (E2, E4),
    // so CollectNatives skips it. Anim: the node's channels and, for a ghost, its exit; null until the first animation.
    // A child root (a realized cell, a slot) under an exiting node is exiting too (G2): its owner's state is read through
    // ContextParent, so its dirty processing, passes and handler liveness stop with the ghost's, and nothing runs early.
    public bool Exiting { get => Has(Flag.Exiting) || Root.ContextParent is { Exiting: true }; set => Set(Flag.Exiting, value); }
    public bool Detached { get => Has(Flag.Detached); set => Set(Flag.Detached, value); }

    // Ownership by object (spec 907 OW1). The node is its native's mount record: MountRecords maps a native to the live
    // node that mounts it. MovedAway: another node mounted this node's native while this one was live, so it no longer
    // places it (CollectNatives skips it) and its release never reaches it. AppOwned: a retained host's native, which
    // Reactor detaches at unmount and never releases. Synced: what the children strategy was last given (a list of
    // natives, or of slot groups), so a move can take one object out of the native tree as it is.
    public bool MovedAway { get => Has(Flag.MovedAway); set => Set(Flag.MovedAway, value); }
    public bool AppOwned { get => Has(Flag.AppOwned); set => Set(Flag.AppOwned, value); }
    /// <summary>An app-owned node's claim was taken (spec 907 OW6), so its unmount ends it.</summary>
    public bool RetainClaimed { get => Has(Flag.RetainClaimed); set => Set(Flag.RetainClaimed, value); }
    // PR #28 V2: the node's handler applies its element's ViewModifiers to the native (ViewApplier), so a node that takes
    // the native over can diff against what this one applied.
    public bool ModifiersApplied { get => Has(Flag.ModifiersApplied); set => Set(Flag.ModifiersApplied, value); }
    public object? Synced { get; set; }
    /// <summary>Cleanup bound to this mount (a typed XamlHost's nested trees, spec 907 RV8): runs at its unmount, once.</summary>
    public Action? MountCleanup { get; set; }
    public Maui.Animation.HostAnimation? Anim { get; set; }

    /// <summary>A Controls host's watch of its MAUI <c>IsEnabled</c>, while its style has a Disabled variant.</summary>
    public global::System.ComponentModel.PropertyChangedEventHandler? EnabledWatch
    {
        get => _look?.EnabledWatch;
        set { if (value is not null || _look is not null) Look.EnabledWatch = value; }
    }

    /// <summary>Whether the node carries look state (a style scope, a projection, a theme generation or a watch).</summary>
    public bool HasLook => _look is not null;

    // Premise 6 (i), unstyled trees at no measurable cost: the look state only a styled, themed or styles node uses lives
    // in one side object, created at its first non-default write, and the flags share one field, so an unstyled host's
    // node is 24 B larger than before 4d-1 rather than 64.
    private LookState? _look;
    private Flag _flags;

    private LookState Look => _look ??= new LookState();

    private bool Has(Flag flag) => (_flags & flag) != 0;

    private void Set(Flag flag, bool value) => _flags = value ? _flags | flag : _flags & ~flag;

    [Flags]
    private enum Flag : ushort
    {
        NativeIsDirect = 1,
        ThemeEnrolled = 2,
        OwnDisabled = 4,
        OwnTransparent = 8,
        EffectiveDisabled = 16,
        EffectiveTransparent = 32,
        OwnEnabledSet = 64,
        OwnEnabledValue = 128,
        DirectBackend = 256,
        DefaultsRegistered = 512,
        Exiting = 1024,
        Detached = 2048,
        MovedAway = 4096,
        AppOwned = 8192,
        RetainClaimed = 16384,
        ModifiersApplied = 32768,
    }

    private sealed class LookState
    {
        public Maui.StyleScope? Scope;
        public long ThemeGeneration;
        public bool ProjectedDisabled;
        public bool ProjectedDark;
        public Element? ProjectedFrom;
        public object? ProjectedEntry;
        public global::System.ComponentModel.PropertyChangedEventHandler? EnabledWatch;
    }

    /// <summary>The ref cell this host node bound, released when it unmounts (spec 904 §2.4).</summary>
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
    public Node? NearestProvider
    {
        get
        {
            var node = _nearestContext;
            while (node is { Kind: NodeKind.Styles }) node = node._nearestContext;
            return node;
        }
    }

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
