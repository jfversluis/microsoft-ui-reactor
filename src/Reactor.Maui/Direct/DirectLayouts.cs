using System.Collections;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Layouts;

namespace Microsoft.UI.Reactor.Maui.Direct;

/// <summary>
/// Base of the direct layouts: a child list that notifies MAUI's stock <see cref="LayoutHandler"/>,
/// measured and arranged by one of MAUI's own layout managers.
/// </summary>
public abstract class DirectLayout : DirectView, Microsoft.Maui.ILayout, IList<IView>
{
    static DirectLayout() => ZIndexRoute.EnsureInstalled();

    private readonly List<IView> _children = [];
    private ILayoutManager? _layoutManager;
    private Thickness _padding;

    public Thickness Padding => _padding;
    public bool ClipsToBounds => false;

    // Nested Controls layouts leave safe-area insets to the page (SafeAreaEdges.Container, via the
    // internal ISafeAreaView2). Without this, iOS pads every direct layout by the inset.
    public bool IgnoreSafeArea => true;

    protected abstract ILayoutManager CreateLayoutManager();

    public Size CrossPlatformMeasure(double widthConstraint, double heightConstraint) =>
        (_layoutManager ??= CreateLayoutManager()).Measure(widthConstraint, heightConstraint);

    public Size CrossPlatformArrange(Rect bounds)
    {
        // FD7 (spec 905 §4.4.1): anchored Controls children take this layout's direction before they are arranged, so
        // their own arrange mirrors in the same pass. Never re-entered: a write marks for layout, it doesn't arrange.
        if (_controlsChildren > 0 && !_repairing)
        {
            _repairing = true;
            try { FlowRepair.BeforeArrange(this); }
            finally { _repairing = false; }
        }
        return (_layoutManager ??= CreateLayoutManager()).ArrangeChildren(bounds);
    }

    // Controls children (anchored through the bridge), counted so a layout without any pays one check per arrange.
    private int _controlsChildren;
    private bool _repairing;

    internal void SetPadding(Thickness? padding)
    {
        var value = padding ?? default;
        if (_padding == value) return;
        _padding = value;
        Remap(nameof(IPadding.Padding));
        InvalidateMeasure();
    }

    public IView this[int index]
    {
        get => _children[index];
        set
        {
            Detach(_children[index]);
            _children[index] = value;
            Attach(value);
            Notify(nameof(ILayoutHandler.Update), index, value);
        }
    }

    public int Count => _children.Count;
    public bool IsReadOnly => false;

    private protected override IReadOnlyList<IVisualTreeElement> VisualChildren => (IVisualTreeElement[])[.. _children.OfType<IVisualTreeElement>()];

    public void Add(IView item) => Insert(_children.Count, item);

    public void Insert(int index, IView item)
    {
        _children.Insert(index, item);
        Attach(item);
        Notify(nameof(ILayoutHandler.Insert), index, item);
    }

    public void RemoveAt(int index)
    {
        var item = _children[index];
        _children.RemoveAt(index);
        Detach(item);
        Notify(nameof(ILayoutHandler.Remove), index, item);
    }

    public bool Remove(IView item)
    {
        var index = _children.IndexOf(item);
        if (index < 0) return false;
        RemoveAt(index);
        return true;
    }

    public void Clear()
    {
        foreach (var child in _children) Detach(child);
        _children.Clear();
        Handler?.Invoke(nameof(ILayoutHandler.Clear));
        InvalidateMeasure();
    }

    public bool Contains(IView item) => _children.Contains(item);
    public int IndexOf(IView item) => _children.IndexOf(item);
    public void CopyTo(IView[] array, int arrayIndex) => _children.CopyTo(array, arrayIndex);
    public IEnumerator<IView> GetEnumerator() => _children.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _children.GetEnumerator();

    // A Controls child's Parent is this layout's bridge (styles, resources, enabling); its visual parent, which
    // scrolling to it needs (spec 904 §2.6.1), is recorded here.
    private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<IView, DirectLayout> VisualParents = new();

    /// <summary>The direct layout a Controls view was attached to, or <see langword="null"/>.</summary>
    internal static DirectLayout? VisualParentOf(IView child) => VisualParents.TryGetValue(child, out var layout) ? layout : null;

    private void Attach(IView child)
    {
        if (child is not DirectView)
        {
            VisualParents.AddOrUpdate(child, this);
            _controlsChildren++;
        }
        BridgeTopology.Attached(this, child);
    }

    private void Detach(IView child)
    {
        // Only while it still names this layout: a child moved to another layout in the same pass
        // may have been attached there first.
        if (VisualParents.TryGetValue(child, out var owner) && ReferenceEquals(owner, this)) VisualParents.Remove(child);
        if (child is not DirectView) _controlsChildren--;
        BridgeTopology.Detached(this, child);
    }

    private void Notify(string action, int index, IView child)
    {
        Handler?.Invoke(action, new LayoutHandlerUpdate(index, child));
        InvalidateMeasure();
    }
}

/// <summary>A vertical or horizontal stack, laid out by MAUI's stack layout managers.</summary>
public sealed class DirectStackLayout(StackOrientation orientation) : DirectLayout, IStackLayout
{
    private double _spacing;

    public StackOrientation Orientation { get; } = orientation;
    public double Spacing => _spacing;

    protected override ILayoutManager CreateLayoutManager() => Orientation == StackOrientation.Vertical
        ? new VerticalStackLayoutManager(this)
        : new HorizontalStackLayoutManager(this);

    internal void SetSpacing(double spacing)
    {
        if (_spacing.Equals(spacing)) return;
        _spacing = spacing;
        InvalidateMeasure();
    }
}

/// <summary>A grid, laid out by MAUI's <see cref="GridLayoutManager"/>.</summary>
public sealed class DirectGrid : DirectLayout, IGridLayout
{
    private sealed record Definition(GridLength Length) : IGridRowDefinition, IGridColumnDefinition
    {
        public GridLength Height => Length;
        public GridLength Width => Length;
    }

    private string _rows = "", _columns = "";
    private IReadOnlyList<IGridRowDefinition> _rowDefinitions = [];
    private IReadOnlyList<IGridColumnDefinition> _columnDefinitions = [];
    private double _rowSpacing, _columnSpacing;

    public IReadOnlyList<IGridRowDefinition> RowDefinitions => _rowDefinitions;
    public IReadOnlyList<IGridColumnDefinition> ColumnDefinitions => _columnDefinitions;
    public double RowSpacing => _rowSpacing;
    public double ColumnSpacing => _columnSpacing;

    protected override ILayoutManager CreateLayoutManager() => new GridLayoutManager(this);

    // Direct children keep their placement on themselves; Controls children use the attached properties.
    public int GetRow(IView view) => view is DirectView d ? d.GridRow : (int)((BindableObject)view).GetValue(Microsoft.Maui.Controls.Grid.RowProperty);
    public int GetRowSpan(IView view) => view is DirectView d ? d.GridRowSpan : (int)((BindableObject)view).GetValue(Microsoft.Maui.Controls.Grid.RowSpanProperty);
    public int GetColumn(IView view) => view is DirectView d ? d.GridColumn : (int)((BindableObject)view).GetValue(Microsoft.Maui.Controls.Grid.ColumnProperty);
    public int GetColumnSpan(IView view) => view is DirectView d ? d.GridColumnSpan : (int)((BindableObject)view).GetValue(Microsoft.Maui.Controls.Grid.ColumnSpanProperty);

    internal void Apply(GridElement element)
    {
        var changed = false;
        if (_rows != element.Rows)
        {
            _rows = element.Rows;
            _rowDefinitions = (IGridRowDefinition[])[.. GridLengths.Parse(element.Rows).Select(static l => new Definition(l))];
            changed = true;
        }
        if (_columns != element.Columns)
        {
            _columns = element.Columns;
            _columnDefinitions = (IGridColumnDefinition[])[.. GridLengths.Parse(element.Columns).Select(static l => new Definition(l))];
            changed = true;
        }
        if (_rowSpacing != element.RowSpacing || _columnSpacing != element.ColumnSpacing)
        {
            _rowSpacing = element.RowSpacing;
            _columnSpacing = element.ColumnSpacing;
            changed = true;
        }
        if (changed) InvalidateMeasure();
    }
}

/// <summary>
/// Spec 905 §4.4.3 LM1: MAUI's <c>ZIndex</c> command asks <c>view.Parent</c> for its layout's handler, which a Controls
/// view anchored in a direct layout doesn't have (its parent is the bridge). The append routes it to the view's visual
/// layout owner, whose layout command moves the outermost native (a clip or shadow wrapper included).
/// </summary>
internal static class ZIndexRoute
{
    private static volatile bool s_installed;
    private static readonly Lock s_installGate = new();

    /// <summary>Routed calls; for tests.</summary>
    internal static int Routed;

    internal static void EnsureInstalled()
    {
        if (s_installed) return;
        // As Inclusion.EnsureInstalled: the mapper is process-wide; another thread waits for the install.
        lock (s_installGate)
        {
            if (s_installed) return;
            ViewHandler.ViewCommandMapper.AppendToMapping<IView, IViewHandler>(nameof(IView.ZIndex), static (_, view, _) => Route(view));
            s_installed = true;
        }
    }

    internal static void Route(IView view)
    {
        if (view.Parent is Microsoft.Maui.ILayout { Handler: not null }) return;
        if (DirectLayout.VisualParentOf(view) is not { Handler: { } owner }) return;
        Routed++;
        owner.Invoke(nameof(ILayoutHandler.UpdateZIndex), view);
    }
}
