using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using ControlsElement = Microsoft.Maui.Controls.Element;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>A native view's own direction attribute: iOS's semantic content attribute, as MAUI maps it.</summary>
internal enum NativeDirection : byte
{
    Unspecified,
    LeftToRight,
    RightToLeft,
}

/// <summary>
/// The platform side of flow direction (spec 905 §4.4.1): reads and writes a view's native attribute where MAUI leaves it
/// wrong (Apple platforms), and reads the resolved direction a ghost freezes (every platform).
/// </summary>
internal interface IFlowPort
{
    /// <summary>Whether Reactor completes MAUI's propagation here (FD4, FD7): Apple platforms only.</summary>
    bool Repairs { get; }

    bool TryRead(IView view, out NativeDirection direction);

    void Write(IView view, NativeDirection direction);

    /// <summary>The direction the view is laid out in now, inherited and locale-driven included; null if unknown.</summary>
    FlowDirection? Resolved(IView view);

    /// <summary>Whether the view's native is in a window (a connect maps it before it is).</summary>
    bool InWindow(IView view) => false;
}

/// <summary>
/// Completes MAUI's Apple propagation (spec 905 §4.4.1): the walk after a declared change (FD4) with Shell's page restore
/// (FD5), the anchored repair at a direct layout's arrange (FD7), late cells (FD4), and the ghost freeze (FD11).
/// </summary>
internal static class FlowRepair
{
    [ThreadStatic] private static IFlowPort? t_port;

    /// <summary>The platform port; tests replace it.</summary>
    internal static IFlowPort Port { get => t_port ??= new PlatformFlowPort(); set => t_port = value; }

    /// <summary>
    /// Native writes, walks, arrange checks (a layout with Controls children read its attribute at arrange), arrange repairs
    /// and connect repairs; for tests and the gate's counts.
    /// </summary>
    internal static int Writes, Walks, ArrangeChecks, ArrangeRepairs, ConnectRepairs;

    private static bool s_installed;

    /// <summary>
    /// FD7 at connect: MAUI resolves a Controls view's unset direction from its parent's handler, and a view anchored in a
    /// direct layout has a bridge there, so it maps unspecified. Right after MAUI's <c>FlowDirection</c> mapping such a
    /// view takes its direct layout's attribute: at connect that is before the view is in a window and before its text
    /// alignment maps, where a write at the first arrange cost a relayout (§4.12.6). The arrange repair stays for what
    /// changes later. Installed with the inclusion seam, on the same mappers, when the first root mounts.
    /// </summary>
    internal static void EnsureInstalled()
    {
        if (s_installed) return;
        s_installed = true;
        Install(Inclusion.Mappers());
    }

    internal static void Install(IEnumerable<IPropertyMapper> mappers) =>
        MapperWraps.Install(mappers, nameof(IView.FlowDirection), static (handler, view, previous) =>
        {
            previous?.Invoke(handler, view);
            AfterFlowMapping(view);
        });

    /// <summary>FD7 at connect: an anchored Controls view, not yet in a window, takes its direct layout's attribute.</summary>
    internal static void AfterFlowMapping(IView view)
    {
        var port = Port;
        if (!port.Repairs || view is DirectView || view.FlowDirection != FlowDirection.MatchParent) return;
        if (view is not ControlsElement { Parent: ReactorBridge } || DirectLayout.VisualParentOf(view) is not { } owner) return;
        // A later remap (a flip propagating through the bridge) is the walk's and the arrange's: the owner may be stale.
        if (port.InWindow(view)) return;
        if (!port.TryRead(owner, out var direction) || !port.TryRead(view, out var current) || current == direction) return;
        port.Write(view, direction);
        Writes++;
        ConnectRepairs++;
    }

    // The pages Reactor mounted, with the direction each declares (null: none): what FD5's restore puts back after iOS's
    // Shell writes its own; an app's own page isn't in it and is never touched.
    private static readonly ConditionalWeakTable<Page, StrongBox<FlowDirection?>> ReactorPages = new();

    internal static void MountedPage(Page page) => ReactorPages.GetValue(page, static _ => new StrongBox<FlowDirection?>());

    /// <summary>Records the direction Reactor declares for a page it mounted.</summary>
    internal static void DeclarePage(Page page, FlowDirection? declared) =>
        ReactorPages.GetValue(page, static _ => new StrongBox<FlowDirection?>()).Value = declared;

    /// <summary>FD4: after a declared direction changed on <paramref name="node"/> (and MAUI mapped it), on Apple platforms.</summary>
    internal static void AfterDeclaredChange(object node)
    {
        var port = Port;
        if (!port.Repairs) return;
        if (node is Shell shell)
        {
            RestoreShellPages(shell);
            // iOS's Shell can write its pages again when it next lays out; check once more after that.
            shell.Dispatcher?.Dispatch(() =>
            {
                if (RestoreShellPages(shell) > 0) Walk(shell);
            });
        }
        Walk(node);
    }

    /// <summary>Puts back each realized Shell page's declared direction; returns how many it changed.</summary>
    internal static int RestoreShellPages(Shell shell)
    {
        var restored = 0;
        foreach (var page in ShellPages(shell))
        {
            if (!ReactorPages.TryGetValue(page, out var box)) continue;
            // A page that declares nothing: whatever is set came from the Shell.
            var declared = box.Value;
            if (declared is { } value)
            {
                if (page.FlowDirection != value) { page.FlowDirection = value; restored++; }
            }
            else if (page.IsSet(VisualElement.FlowDirectionProperty))
            {
                page.ClearValue(VisualElement.FlowDirectionProperty);
                restored++;
            }
        }
        return restored;
    }


    private static IEnumerable<Page> ShellPages(Shell shell)
    {
        foreach (var item in shell.Items)
            foreach (var section in item.Items)
                foreach (var content in section.Items)
                    if (((IShellContentController)content).Page is { } page) yield return page;
    }

    /// <summary>
    /// FD4's walk from <paramref name="root"/>: every node below it, through visual and logical children (a Shell's pages
    /// are its contents' logical children), realized cells and bridges, never pruning; it stops at a view with a declared
    /// direction of its own.
    /// </summary>
    internal static int Walk(object root)
    {
        var port = Port;
        if (!port.Repairs) return 0;
        Walks++;
        var parent = root is IView view && port.TryRead(view, out var own) ? own : NativeDirection.Unspecified;
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance) { root };
        var written = 0;
        foreach (var child in Children(root)) Visit(port, child, parent, visited, ref written);
        return written;
    }

    private static void Visit(IFlowPort port, object node, NativeDirection parent, HashSet<object> visited, ref int written)
    {
        if (node is ReactorBridge { Presented: { } presented }) node = presented;
        if (!visited.Add(node)) return;
        var next = parent;
        if (node is IView view)
        {
            // A declared direction owns its subtree (a frozen ghost included, FD11).
            if (view.FlowDirection != FlowDirection.MatchParent) return;
            if (port.TryRead(view, out var current))
            {
                if (current != parent)
                {
                    port.Write(view, parent);
                    Writes++;
                    written++;
                    if (view is ITextAlignment) view.Handler?.UpdateValue(nameof(ITextAlignment.HorizontalTextAlignment));
                }
            }
        }
        foreach (var child in Children(node)) Visit(port, child, next, visited, ref written);
    }

    private static IEnumerable<object> Children(object node)
    {
        if (node is IVisualTreeElement visual)
            foreach (var child in visual.GetVisualChildren())
                yield return child;
        if (node is ControlsElement element)
            foreach (var child in ((IElementController)element).LogicalChildren)
                yield return child;
        var host = node switch
        {
            ReactorCollectionView collection => collection.Host,
            ReactorCarouselView carousel => carousel.Host,
            _ => null,
        };
        if (host is not null)
            foreach (var cell in host.Cells)
                yield return cell;
    }

    /// <summary>
    /// FD4's late content: a cell bound, rebound or connected under an items view whose attribute is explicit gets its
    /// direction from it (MAUI's propagation reaches no cell on Apple platforms, A11).
    /// </summary>
    internal static void AfterCellBind(View cell)
    {
        var port = Port;
        if (!port.Repairs || cell.Parent is not IView items || !port.TryRead(items, out var direction) || direction == NativeDirection.Unspecified)
            return;
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var written = 0;
        Visit(port, cell, direction, visited, ref written);
    }

    /// <summary>
    /// FD7: before a direct layout arranges its children, each Controls child without a declared direction gets the
    /// layout's native attribute (its parent is a bridge, so MAUI resolves it to unspecified), and FD4's walk below it.
    /// Writes only on change; managed state is never touched here.
    /// </summary>
    internal static void BeforeArrange(DirectLayout layout)
    {
        var port = Port;
        if (!port.Repairs || !port.TryRead(layout, out var direction)) return;
        ArrangeChecks++;
        HashSet<object>? visited = null;
        var written = 0;
        for (var i = 0; i < layout.Count; i++)
        {
            var child = layout[i];
            if (child is DirectView || child.FlowDirection != FlowDirection.MatchParent || !port.TryRead(child, out var current)) continue;
            if (current == direction) continue;
            ArrangeRepairs++;
            // The walk's own visit: the write, the alignment remap and the subtree below it, one visited set per arrange.
            Visit(port, child, direction, visited ??= new HashSet<object>(ReferenceEqualityComparer.Instance), ref written);
        }
    }

    /// <summary>
    /// FD11: an exit root's resolved direction becomes its declared one, through the same path an app's
    /// <c>.FlowDirection</c> takes, so a direct root's bridge carries it too (B2).
    /// </summary>
    internal static void Freeze(object native)
    {
        if (native is not IView view || Port.Resolved(view) is not { } resolved) return;
        switch (native)
        {
            case DirectView direct:
                direct.SetOwnFlowDirection(resolved);
                break;
            case VisualElement element:
                element.FlowDirection = resolved;
                break;
        }
    }

    internal static void ResetCountersForTests() => Writes = Walks = ArrangeChecks = ArrangeRepairs = ConnectRepairs = 0;
}

/// <summary>The platform port: UIKit's semantic content attribute; Android's resolved layout direction.</summary>
internal sealed class PlatformFlowPort : IFlowPort
{
#if IOS || MACCATALYST
    public bool Repairs => true;

    public bool TryRead(IView view, out NativeDirection direction)
    {
        if (view.Handler?.PlatformView is not UIKit.UIView native)
        {
            direction = default;
            return false;
        }
        direction = native.SemanticContentAttribute switch
        {
            UIKit.UISemanticContentAttribute.ForceLeftToRight => NativeDirection.LeftToRight,
            UIKit.UISemanticContentAttribute.ForceRightToLeft => NativeDirection.RightToLeft,
            _ => NativeDirection.Unspecified,
        };
        return true;
    }

    public void Write(IView view, NativeDirection direction)
    {
        if (view.Handler?.PlatformView is not UIKit.UIView native) return;
        native.SemanticContentAttribute = direction switch
        {
            NativeDirection.LeftToRight => UIKit.UISemanticContentAttribute.ForceLeftToRight,
            NativeDirection.RightToLeft => UIKit.UISemanticContentAttribute.ForceRightToLeft,
            _ => UIKit.UISemanticContentAttribute.Unspecified,
        };
    }

    public FlowDirection? Resolved(IView view) => view.Handler?.PlatformView is UIKit.UIView native
        ? native.EffectiveUserInterfaceLayoutDirection == UIKit.UIUserInterfaceLayoutDirection.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
        : null;

    public bool InWindow(IView view) => view.Handler?.PlatformView is UIKit.UIView { Window: not null };
#else
    public bool Repairs => false;

    public bool TryRead(IView view, out NativeDirection direction)
    {
        direction = default;
        return false;
    }

    public void Write(IView view, NativeDirection direction) { }

#if ANDROID
    public FlowDirection? Resolved(IView view) => view.Handler?.PlatformView is global::Android.Views.View native
        ? native.LayoutDirection == global::Android.Views.LayoutDirection.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
        : null;
#elif WINDOWS
    // XAML's FlowDirection inherits through the visual tree: a native's value is its effective direction, a direct
    // view's included (it has no Controls EffectiveFlowDirection).
    public FlowDirection? Resolved(IView view) => (view.Handler is IViewHandler handler ? handler.ContainerView ?? handler.PlatformView : null) is Microsoft.UI.Xaml.FrameworkElement native
        ? native.FlowDirection == Microsoft.UI.Xaml.FlowDirection.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight
        : null;
#else
    public FlowDirection? Resolved(IView view) => view is IVisualElementController controller ? (controller.EffectiveFlowDirection & EffectiveFlowDirection.RightToLeft) != 0 ? FlowDirection.RightToLeft : FlowDirection.LeftToRight : null;
#endif
#endif
}
