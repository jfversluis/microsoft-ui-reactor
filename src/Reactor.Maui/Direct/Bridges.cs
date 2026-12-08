using Microsoft.Maui.Layouts;
using Microsoft.UI.Reactor.Core.Diagnostics;
using ControlsElement = Microsoft.Maui.Controls.Element;
using ControlsLayout = Microsoft.Maui.Controls.Layout;

namespace Microsoft.UI.Reactor.Maui.Direct;

/// <summary>
/// The bridge for one direct view (spec 905 §2.11.1). A logical-only <see cref="ControlsLayout"/> with no handler,
/// no native view and no views of its own:
/// <list type="bullet">
/// <item>in a Controls layout's logical children it holds its direct view's slot, which keeps MAUI's
/// <c>Layout.Insert</c> from misplacing <c>Element</c>s (dotnet/maui#40758);</item>
/// <item>it is the logical parent of the Controls views inside its direct layout, so resources, styles, themes,
/// <c>BindingContext</c>, enabling and input transparency reach them through MAUI's own inheritance;</item>
/// <item>in a stock layout's managed enumeration it represents its direct view: its visual children are the
/// direct view's own (rule 3).</item>
/// </list>
/// It is a <see cref="ControlsLayout"/> because MAUI's input-transparency cascade climbs <c>Parent</c> only through
/// the internal <c>IInputTransparentContainerElement</c>, which Controls' <c>Layout</c> implements. It is shielded
/// from app styles (rule 11) and fails fast if anything tries to give it a handler or lay it out (rule 4).
/// </summary>
internal sealed class ReactorBridge : ControlsLayout, IVisualTreeElement
{
    private static int s_materializations;
    private static int s_layoutCalls;

    private int _writing;

    private ReactorBridge(DirectView presented)
    {
        Presented = presented;
        // The node shield: private to this node, never published (rule 11).
        Resources = StyleShields.NodeDictionary(typeof(ReactorBridge));
        if (!string.IsNullOrEmpty(presented.AutomationId)) AutomationId = presented.AutomationId;
        WriteOwn(presented.OwnEnabled, presented.OwnTransparent);
        WriteDirection(presented.FlowDirection);
    }

    /// <summary>
    /// Carries the presented view's own direction as the bridge's local value (spec 905 §4.4.1 FD6), so Controls' managed
    /// propagation gives anchored Controls views the right effective direction, and stops at an explicit one (FD11, B2).
    /// </summary>
    internal void WriteDirection(FlowDirection direction)
    {
        if (direction == FlowDirection.MatchParent)
        {
            if (IsSet(FlowDirectionProperty)) ClearValue(FlowDirectionProperty);
        }
        else if (FlowDirection != direction || !IsSet(FlowDirectionProperty))
        {
            FlowDirection = direction;
        }
    }

    /// <summary>How many of Reactor's own writes to bridges ran; for tests.</summary>
    internal static int OwnWrites;

    /// <summary>
    /// Writes the presented view's own enabling and transparency as the bridge's local values; MAUI's coercion combines
    /// them with the parent chain (§2.8 rules 3–4, §2.11.2 rule 2). Its own writes are never reported as input changes.
    /// </summary>
    internal void WriteOwn(bool enabled, bool transparent)
    {
        _writing++;
        try
        {
            OwnWrites++;
            // Only what differs from the current values: a bindable property's first write allocates its context, and a
            // fresh bridge already has MAUI's defaults (enabled, not transparent, cascading).
            if (IsEnabled != enabled || IsSet(IsEnabledProperty)) IsEnabled = enabled;
            if (InputTransparent != transparent || IsSet(InputTransparentProperty)) InputTransparent = transparent;
            if (!CascadeInputTransparent) CascadeInputTransparent = true;
        }
        finally
        {
            _writing--;
        }
    }

    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (_writing == 0 && Presented is { } view
            && (propertyName == IsEnabledProperty.PropertyName || propertyName == InputTransparentProperty.PropertyName))
            view.InputOwner?.Root.OnInputChanged(view.InputOwner);
    }

    /// <summary>Creates a bridge, ensuring the application-level constructor shield first (rule 11).</summary>
    public static ReactorBridge Create(DirectView presented)
    {
        StyleShields.EnsureConstructorShield(typeof(ReactorBridge));
        return new ReactorBridge(presented);
    }

    /// <summary>The direct view this bridge represents; <see langword="null"/> once retired.</summary>
    public DirectView? Presented { get; private set; }

    /// <summary>Attempts to give a bridge a handler (always refused). Debug instrumentation for the gate.</summary>
    internal static int Materializations => Volatile.Read(ref s_materializations);

    /// <summary>Calls into a bridge's layout manager (always refused). Debug instrumentation for the gate.</summary>
    internal static int LayoutCalls => Volatile.Read(ref s_layoutCalls);

    internal void Retire() => Presented = null;

    protected override ILayoutManager CreateLayoutManager() => InertLayoutManager.Instance;

    // N8 (spec 907 RP2): MAUI's DisconnectHandlers walks Element.GetVisualChildren, a Controls layout's logical children.
    // It meets this bridge (no handler) and then the presented view's children, so the presented view itself was never
    // disconnected while its children were; reconnected with the same context, MAUI reused its stale handler without
    // SetVirtualView and reconnected none of them (iOS, Mac Catalyst). When the parent's handler is disconnected, the
    // presented view's tree is disconnected with it, by the same walk (HandlerDisconnectPolicy.Manual still honored).
    private ControlsElement? _watchedParent;

    /// <summary>The last failure of a bridged view's disconnect; for diagnostics and tests.</summary>
    internal static Exception? LastDisconnectError;

    protected override void OnParentSet()
    {
        base.OnParentSet();
        if (ReferenceEquals(_watchedParent, Parent)) return;
        if (_watchedParent is not null) _watchedParent.HandlerChanging -= OnParentHandlerChanging;
        _watchedParent = Parent;
        if (_watchedParent is not null) _watchedParent.HandlerChanging += OnParentHandlerChanging;
    }

    private void OnParentHandlerChanging(object? sender, HandlerChangingEventArgs e)
    {
        if (e.OldHandler is null || e.NewHandler is not null || Presented is not { Handler: not null } presented) return;
        try
        {
            presented.DisconnectHandlers();
        }
        catch (Exception ex)
        {
            // Never into MAUI's own walk, which would stop disconnecting the rest of the tree.
            LastDisconnectError = ex;
            global::System.Diagnostics.Trace.TraceError($"Reactor: disconnecting a bridged direct view failed: {ex}");
        }
    }

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        if (args.NewHandler is not null)
        {
            Interlocked.Increment(ref s_materializations);
            throw new InvalidOperationException(
                "A Reactor bridge is a logical-only element and never gets a handler (spec 905 §2.11.1 rule 4).");
        }
        base.OnHandlerChanging(args);
    }

    // Representing (rule 3): the presented view's own visual children, empty for a leaf; a child direct view that has
    // a bridge is represented by that bridge.
    IReadOnlyList<IVisualTreeElement> IVisualTreeElement.GetVisualChildren() =>
        Presented is IVisualTreeElement presented
            ? (IVisualTreeElement[])[.. presented.GetVisualChildren().Select(static child => child is DirectView { Bridge: { } bridge } ? bridge : child)]
            : [];

    IVisualTreeElement? IVisualTreeElement.GetVisualParent() => Parent;

    private sealed class InertLayoutManager : ILayoutManager
    {
        public static readonly InertLayoutManager Instance = new();

        public Size Measure(double widthConstraint, double heightConstraint) => Refuse();

        public Size ArrangeChildren(Rect bounds) => Refuse();

        private static Size Refuse()
        {
            Interlocked.Increment(ref s_layoutCalls);
            throw new InvalidOperationException("A Reactor bridge is never measured or arranged (spec 905 §2.11.1 rule 4).");
        }
    }
}

/// <summary>
/// Reports a condition once per key, through Reactor's diagnostic log. Tests observe the reports through
/// <see cref="Observer"/>.
/// </summary>
internal static class LookReports
{
    private static readonly global::System.Collections.Concurrent.ConcurrentDictionary<string, byte> Seen = new();

    /// <summary>Called with the operation and message of each report; for tests.</summary>
    internal static Action<string, string>? Observer { get; set; }

    public static void Once(string key, string operation, string message)
    {
        if (!Seen.TryAdd(key, 0)) return;
        Observer?.Invoke(operation, message);
        DiagnosticLog.Warning(LogCategory.Reactor, operation, message);
    }

    internal static void ResetForTests() => Seen.Clear();
}

/// <summary>
/// The style shields of Reactor's own nodes, <see cref="ReactorBridge"/> and <c>DirectViewHost</c> (spec 905 §2.11.1
/// rule 11). MAUI resolves app-level implicit styles inside the base constructor, so the node type's key must
/// already resolve to an empty style then: the constructor shield, which Reactor owns in
/// <c>Application.Resources</c> under the reserved key (the node type's full name) and validates before every
/// construction. Each node then gets its own private shield, never published.
/// </summary>
internal static class StyleShields
{
    // UI thread only, like Application.Resources.
    private static readonly Dictionary<Type, Style> Owned = [];

    /// <summary>The application whose resources hold the constructor shields. A seam for headless tests.</summary>
    internal static Func<Application?> CurrentApplication { get; set; } = static () => Application.Current;

    /// <summary>The constructor shield Reactor currently owns for <paramref name="nodeType"/>; for tests.</summary>
    internal static Style? OwnedFor(Type nodeType) => Owned.TryGetValue(nodeType, out var style) ? style : null;

    /// <summary>
    /// Makes the reserved key resolve to Reactor's own, unmodified, empty style before a node of
    /// <paramref name="nodeType"/> is constructed. A missing entry is added silently; a foreign entry, or the owned
    /// one modified, is replaced by a fresh owned shield and reported once per key and cause (replace and report).
    /// The app's object is left as it is.
    /// </summary>
    public static void EnsureConstructorShield(Type nodeType)
    {
        if (CurrentApplication() is not { } app) return;
        var key = nodeType.FullName!;
        var resources = app.Resources;
        Owned.TryGetValue(nodeType, out var owned);
        if (resources.TryGetValue(key, out var found))
        {
            if (owned is not null && ReferenceEquals(found, owned) && IsPristine(owned, nodeType)) return;
            var cause = owned is not null && ReferenceEquals(found, owned) ? "modified" : "foreign";
            LookReports.Once($"shield:{key}:{cause}", "StyleShields.EnsureConstructorShield",
                cause == "modified"
                    ? $"Reactor's shield under the reserved resource key '{key}' was modified; Reactor replaced it. The key is reserved for Reactor (spec 905 §2.11.1)."
                    : $"Application.Resources has an entry under the reserved resource key '{key}'; Reactor replaced it with its own shield. The key is reserved for Reactor (spec 905 §2.11.1).");
        }
        owned = new Style(nodeType);
        Owned[nodeType] = owned;
        // The root dictionary's own entries take precedence over its merged dictionaries.
        resources[key] = owned;
    }

    /// <summary>A node's private shield: its own dictionary holding its own empty style.</summary>
    public static ResourceDictionary NodeDictionary(Type nodeType) => new() { new Style(nodeType) };

    internal static bool IsPristine(Style style, Type nodeType) =>
        style.TargetType == nodeType && style.Setters.Count == 0 && style.Behaviors.Count == 0
        && style.Triggers.Count == 0 && style.BasedOn is null && style.BaseResourceKey is null
        && string.IsNullOrEmpty(style.Class) && !style.ApplyToDerivedTypes;

    internal static void ResetForTests() => Owned.Clear();
}

/// <summary>How MAUI's <c>Layout.Insert</c> places an <c>Element</c> among the logical children (spec 905 §2.11.1 rule 8).</summary>
internal enum InsertSemantics
{
    /// <summary>The logical index is the view index (MAUI 11).</summary>
    ViewIndex,

    /// <summary>The logical index counts the <c>Element</c> views before the index (a fixed dotnet/maui#40758).</summary>
    ElementCount,

    /// <summary>Anything else; each insertion is re-placed and verified.</summary>
    Unknown,
}

/// <summary>
/// Places bridges and keeps memberships consistent (spec 905 §2.11.1 rules 1, 2, 7, 8, 9): the views of a
/// Controls layout and its logical children are slot-aligned; a direct layout's Controls children and child
/// bridges are its bridge's logical children; bridges retire when their view unmounts or loses its role.
/// </summary>
internal static class BridgeTopology
{
    private static InsertSemantics? s_semantics;

    /// <summary>MAUI's <c>Layout.Insert</c> semantics, probed once on a scratch layout.</summary>
    internal static InsertSemantics Semantics => s_semantics ??= Probe(static (layout, index, view) => layout.Insert(index, view));

    /// <summary>Replaces the probed semantics and the insertion itself; for tests.</summary>
    internal static Action<ControlsLayout, int, IView>? InsertOverride { get; set; }

    internal static void ResetForTests(InsertSemantics? semantics = null)
    {
        s_semantics = semantics;
        InsertOverride = null;
    }

    /// <summary>
    /// Classifies <paramref name="insert"/> on a scratch layout: a non-<c>Element</c> view, an <c>Element</c> A, then
    /// an <c>Element</c> E inserted at view index 1. <c>[A, E]</c>: view index; <c>[E, A]</c>: Element count.
    /// </summary>
    internal static InsertSemantics Probe(Action<ControlsLayout, int, IView> insert)
    {
        try
        {
            var layout = new Microsoft.Maui.Controls.VerticalStackLayout();
            layout.Add(new DirectLabel());
            var a = new Microsoft.Maui.Controls.Label();
            var e = new Microsoft.Maui.Controls.Label();
            layout.Add(a);
            insert(layout, 1, e);
            var logical = ((IElementController)layout).LogicalChildren;
            if (logical.Count == 2 && ReferenceEquals(logical[0], a) && ReferenceEquals(logical[1], e)) return InsertSemantics.ViewIndex;
            if (logical.Count == 2 && ReferenceEquals(logical[0], e) && ReferenceEquals(logical[1], a)) return InsertSemantics.ElementCount;
        }
        catch (Exception)
        {
            // Reported below, like any other unexpected result.
        }
        LookReports.Once("insert-semantics", "BridgeTopology.Probe",
            "MAUI's Layout.Insert placed a probe's logical children unexpectedly; Reactor re-places and verifies each insertion into a layout with direct children.");
        return InsertSemantics.Unknown;
    }

    /// <summary>
    /// Makes <paramref name="layout"/>'s views exactly <paramref name="natives"/>, in order, moving only what changed
    /// (the algorithm of <c>ChildrenStrategy.SyncList</c>), and keeps its logical children slot-aligned: each direct
    /// view's slot holds its bridge. Unaffected siblings are never removed, re-added or detached.
    /// </summary>
    public static void SyncLayout(ControlsLayout layout, IReadOnlyList<object> natives) =>
        Microsoft.UI.Reactor.Hosting.ChildrenStrategy.SyncList(layout, natives, HasDirectViews(layout, natives) ? BridgedLayout.Instance : null);

    // A layout's views with their logical slots: each removal and insertion keeps a direct view's bridge in its slot.
    private sealed class BridgedLayout : Microsoft.UI.Reactor.Hosting.IChildMover<IView>
    {
        public static readonly BridgedLayout Instance = new();

        public void RemoveAt(IList<IView> list, int index) => BridgeTopology.RemoveAt((ControlsLayout)list, index);

        public void Insert(IList<IView> list, int index, IView child) => BridgeTopology.Insert((ControlsLayout)list, index, child);
    }

    private static bool HasDirectViews(ControlsLayout layout, IReadOnlyList<object> natives)
    {
        // Indexed: enumerating either through its interface would allocate on every sync of every layout.
        for (var i = 0; i < natives.Count; i++)
            if (natives[i] is DirectView) return true;
        for (var i = 0; i < layout.Count; i++)
            if (layout[i] is DirectView) return true;
        return false;
    }

    private static void RemoveAt(ControlsLayout layout, int index)
    {
        var view = layout[index];
        layout.RemoveAt(index);
        if (view is not DirectView direct) return;
        if (direct.Bridge is { } bridge && ReferenceEquals(bridge.Parent, layout)) layout.RemoveLogicalChild(bridge);
        if (ReferenceEquals(direct.Parent, layout)) direct.Parent = null;
    }

    private static void Insert(ControlsLayout layout, int index, IView view)
    {
        if (view is DirectView direct)
        {
            layout.Insert(index, direct);
            direct.Parent = layout;
            var bridge = direct.Bridge ??= ReactorBridge.Create(direct);
            DetachFromParent(bridge);
            layout.InsertLogicalChild(index, bridge);
            return;
        }

        if (InsertOverride is { } insert) insert(layout, index, view);
        else layout.Insert(index, view);
        if (view is ControlsElement element && Semantics != InsertSemantics.ViewIndex)
        {
            // Re-place only the just-inserted Element at its slot, before it loads; siblings are untouched.
            var logical = ((IElementController)layout).LogicalChildren;
            if (index >= logical.Count || !ReferenceEquals(logical[index], element))
            {
                layout.RemoveLogicalChild(element);
                layout.InsertLogicalChild(Math.Min(index, ((IElementController)layout).LogicalChildren.Count), element);
            }
        }
    }

    /// <summary>A child entering a direct layout (rule 7, attach).</summary>
    public static void Attached(DirectLayout owner, IView child)
    {
        switch (child)
        {
            case DirectView direct:
                direct.Parent = owner;
                // A child with a role of its own (Controls descendants) hangs its bridge under this layout's bridge.
                if (direct.Bridge is { } bridge) Place(owner, bridge);
                break;
            case ControlsElement element:
                var ownerBridge = BridgeFor(owner);
                if (ReferenceEquals(element.Parent, ownerBridge)) break;
                if (element.Parent is ReactorBridge previous) previous.RemoveLogicalChild(element);
                ownerBridge.AddLogicalChild(element);
                break;
        }
    }

    /// <summary>A child leaving a direct layout (rule 7, detach). Only memberships that still name this layout are removed.</summary>
    public static void Detached(DirectLayout owner, IView child)
    {
        switch (child)
        {
            case DirectView direct:
                if (ReferenceEquals(direct.Parent, owner)) direct.Parent = null;
                if (direct.Bridge is { } bridge && owner.Bridge is { } ownerBridge && ReferenceEquals(bridge.Parent, ownerBridge))
                    ownerBridge.RemoveLogicalChild(bridge);
                break;
            case ControlsElement element:
                if (owner.Bridge is { } own && ReferenceEquals(element.Parent, own)) own.RemoveLogicalChild(element);
                break;
        }
        RetireIfIdle(owner);
    }

    /// <summary>Retires the bridge of an unmounted direct view (rule 7): out of every logical list, its view reference cleared.</summary>
    public static void Retire(DirectView view)
    {
        if (view.Bridge is not { } bridge) return;
        view.Bridge = null;
        DetachFromParent(bridge);
        var logical = ((IElementController)bridge).LogicalChildren;
        for (var i = logical.Count - 1; i >= 0; i--) bridge.RemoveLogicalChild(logical[i]);
        bridge.Retire();
    }

    /// <summary>A direct layout's bridge, created on demand and placed under its direct parent's bridge (rule 2).</summary>
    private static ReactorBridge BridgeFor(DirectLayout owner)
    {
        if (owner.Bridge is { } existing) return existing;
        var bridge = owner.Bridge = ReactorBridge.Create(owner);
        if (owner.Parent is DirectLayout parent) Place(parent, bridge);
        return bridge;
    }

    private static void Place(DirectLayout owner, ReactorBridge bridge)
    {
        var ownerBridge = BridgeFor(owner);
        if (ReferenceEquals(bridge.Parent, ownerBridge)) return;
        DetachFromParent(bridge);
        ownerBridge.AddLogicalChild(bridge);
    }

    private static void DetachFromParent(ReactorBridge bridge)
    {
        if (bridge.Parent is { } parent) parent.RemoveLogicalChild(bridge);
    }

    // A bridge left with no role (no logical children and not in a Controls slot) retires, recursively up the chain.
    private static void RetireIfIdle(DirectLayout owner)
    {
        for (var layout = owner; layout is { Bridge: { } bridge }; layout = layout.Parent as DirectLayout)
        {
            if (((IElementController)bridge).LogicalChildren.Count > 0 || layout.Parent is ControlsLayout) return;
            Retire(layout);
        }
    }
}
