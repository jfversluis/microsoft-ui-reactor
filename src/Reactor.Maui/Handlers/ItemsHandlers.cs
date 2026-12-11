using System.Collections.ObjectModel;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using MauiCarouselView = Microsoft.Maui.Controls.CarouselView;
using MauiCollectionView = Microsoft.Maui.Controls.CollectionView;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>One entry of the native items list: the item and the key it is matched by.</summary>
internal sealed record ItemBox(string Key, object? Item)
{
    // Spec 908 WIB1: WinUI names an item container after its data item's text for UI Automation (MAUI's ElementWrapper
    // passes the item's text through, else its own type name), so a record's printout ("ItemBox { Key = … }") was what
    // Narrator read for every cell. A box reads as the item it carries, as plain MAUI's list over the same items does.
    public override string ToString() => Item?.ToString() ?? string.Empty;
}

/// <summary>One group of a grouped list: an observable list of item boxes, as MAUI's grouped sources expect.</summary>
internal sealed class GroupBox(string key, object? group) : ObservableCollection<ItemBox>
{
    public string Key { get; } = key;

    /// <summary>The app's group object, updated in place so a header re-renders without a section reload.</summary>
    public object? Group { get; set; } = group;
}

/// <summary>What a <see cref="ReactorCell"/> renders.</summary>
internal enum CellRole
{
    Item,
    GroupHeader,
    GroupFooter,
}

/// <summary>
/// Shared by the CollectionView and CarouselView handlers: keeps the native items list in step
/// with the element's items, and renders each realized cell through a child tree.
/// </summary>
internal sealed class ItemsHost
{
    private readonly Func<Action<object?>, ReactorRoot> _createRoot;
    private readonly HashSet<ReactorCell> _cells = [];
    private readonly Dictionary<string, (ItemBox Box, GroupBox? Group)> _byKey = [];

    public ItemsHost(Func<Action<object?>, ReactorRoot> createRoot, Action<Exception> reportError)
    {
        _createRoot = createRoot;
        ReportError = reportError;
    }

    /// <summary>
    /// Reports an exception of app code the list calls when the platform binds a cell (its templates), to
    /// the error boundaries above the list, as a cell tree's own render error goes (spec 904 §4.16.4 item 2).
    /// </summary>
    public Action<Exception> ReportError { get; }

    public ObservableCollection<ItemBox> Items { get; } = [];
    public ObservableCollection<GroupBox> Groups { get; } = [];
    public Func<object?, ItemState, Element?> Template { get; set; } = static (_, _) => null;
    public Func<object?, Element?>? GroupHeaderTemplate { get; set; }
    public Func<object?, Element?>? GroupFooterTemplate { get; set; }
    public bool ReuseItemTrees { get; set; }

    /// <summary>The state an item renders with (spec 904 §3.3); set by the list's handler on every apply.</summary>
    public Func<string, ItemState> StateOf { get; set; } = static _ => default;

    /// <summary>Whether item cells keep the platform's selection highlight. Fixed for the list's lifetime.</summary>
    public bool ShowsSelectionHighlight { get; init; } = true;

    public ReactorRoot CreateRoot(Action<object?> setRootNative) => _createRoot(setRootNative);

    public DataTemplate CreateDataTemplate(CellRole role = CellRole.Item) => new(() => new ReactorCell(this, role));

    /// <summary>
    /// True once the list's element is unmounted. The platform can still create or bind cells after
    /// that (a page animating out keeps its content); they must not start new Reactor trees.
    /// </summary>
    public bool Stopped { get; private set; }

    internal void Register(ReactorCell cell)
    {
        if (!Stopped) _cells.Add(cell);
    }

    /// <summary>
    /// Brings <see cref="Items"/> to <paramref name="items"/> with the fewest moves, inserts and
    /// removals, so the native list animates changes and keeps its scroll position. Items whose key
    /// stays but whose value changed are replaced, which re-binds their cell.
    /// </summary>
    public void Sync(IReadOnlyList<object?> items, Func<object?, string> keyOf)
    {
        var keys = KeysOf(items, keyOf, new HashSet<string>(items.Count));
        var replaced = new HashSet<object>(ReferenceEqualityComparer.Instance);
        SyncItems(Items, items, keys, replaced);
        Index();
        RenderKept(replaced);
    }

    /// <summary>
    /// Brings <see cref="Groups"/> to <paramref name="groups"/>, groups by key, then each group's items by
    /// key. Item keys are unique across the list. An item that moves to another group is removed from
    /// one and inserted in the other (a new box), as MAUI's grouped sources have no cross-section move.
    /// </summary>
    public void SyncGroups(IReadOnlyList<ItemGroup> groups, Func<object?, string> keyOf)
    {
        var groupKeys = new string[groups.Count];
        var wantedGroups = new HashSet<string>(groups.Count);
        var allItems = new HashSet<string>();
        var itemKeys = new string[groups.Count][];
        for (var g = 0; g < groups.Count; g++)
        {
            groupKeys[g] = groups[g].Key ?? throw new InvalidOperationException("A group's key must not be null.");
            if (!wantedGroups.Add(groupKeys[g]))
                throw new InvalidOperationException($"Two groups have the key '{groupKeys[g]}'. Group keys must be unique.");
            itemKeys[g] = KeysOf(groups[g].Items, keyOf, allItems);
        }

        for (var i = Groups.Count - 1; i >= 0; i--)
            if (!wantedGroups.Contains(Groups[i].Key)) Groups.RemoveAt(i);
        for (var g = 0; g < groups.Count; g++)
        {
            var at = IndexOf(Groups, groupKeys[g], g);
            if (at < 0) Groups.Insert(g, new GroupBox(groupKeys[g], groups[g].Group));
            else if (at != g) Groups.Move(at, g);
            Groups[g].Group = groups[g].Group;
        }

        var replaced = new HashSet<object>(ReferenceEqualityComparer.Instance);
        for (var g = 0; g < groups.Count; g++) SyncItems(Groups[g], groups[g].Items, itemKeys[g], replaced);
        Index();
        RenderKept(replaced);
    }

    private static string[] KeysOf(IReadOnlyList<object?> items, Func<object?, string> keyOf, HashSet<string> seen)
    {
        var keys = new string[items.Count];
        for (var i = 0; i < items.Count; i++)
        {
            keys[i] = keyOf(items[i]);
            if (!seen.Add(keys[i]))
                throw new InvalidOperationException($"Two items have the key '{keys[i]}'. Item keys must be unique.");
        }
        return keys;
    }

    private static int IndexOf(ObservableCollection<GroupBox> groups, string key, int from)
    {
        for (var j = from; j < groups.Count; j++)
            if (groups[j].Key == key) return j;
        return -1;
    }

    private static void SyncItems(ObservableCollection<ItemBox> target, IReadOnlyList<object?> items, string[] keys, HashSet<object> replaced)
    {
        var wanted = new HashSet<string>(keys);
        for (var i = target.Count - 1; i >= 0; i--)
            if (!wanted.Contains(target[i].Key)) target.RemoveAt(i);

        for (var i = 0; i < items.Count; i++)
        {
            var key = keys[i];
            if (i < target.Count && target[i].Key == key)
            {
                if (!Equals(target[i].Item, items[i])) Replace(target, i, new ItemBox(key, items[i]), replaced);
                continue;
            }

            var found = -1;
            for (var j = i + 1; j < target.Count; j++)
            {
                if (target[j].Key == key)
                {
                    found = j;
                    break;
                }
            }

            if (found < 0)
            {
                var box = new ItemBox(key, items[i]);
                target.Insert(i, box);
                replaced.Add(box);
            }
            else
            {
                target.Move(found, i);
                if (!Equals(target[i].Item, items[i])) Replace(target, i, new ItemBox(key, items[i]), replaced);
            }
        }
    }

    private static void Replace(ObservableCollection<ItemBox> target, int index, ItemBox box, HashSet<object> replaced)
    {
        target[index] = box;
        replaced.Add(box);
    }

    private void Index()
    {
        _byKey.Clear();
        foreach (var box in Items) _byKey[box.Key] = (box, null);
        foreach (var group in Groups)
            foreach (var box in group) _byKey[box.Key] = (box, group);
    }

    // The templates may read state that changed, so cells that kept their item (and group cells)
    // re-render too.
    private void RenderKept(HashSet<object> replaced)
    {
        foreach (var cell in _cells)
            if (cell.BindingContext is { } bound && !replaced.Contains(bound)) cell.Render();
    }

    /// <summary>The cells the platform created, for reading which one it shows (spec 904 §5.4).</summary>
    internal IEnumerable<ReactorCell> Cells => _cells;

    /// <summary>Re-renders every realized cell with its current item (no change is published).</summary>
    public void RenderRealized() => RenderKept(new HashSet<object>(ReferenceEqualityComparer.Instance));

    /// <summary>Whether syncing <paramref name="items"/> would change the native list: a key added, removed or moved, or an item replaced.</summary>
    public bool Differs(IReadOnlyList<object?> items, Func<object?, string> keyOf)
    {
        if (items.Count != Items.Count) return true;
        for (var i = 0; i < items.Count; i++)
            if (Items[i].Key != keyOf(items[i]) || !Equals(Items[i].Item, items[i])) return true;
        return false;
    }

    public ItemBox? Find(string? key) => key is not null && _byKey.TryGetValue(key, out var found) ? found.Box : null;

    public (ItemBox Box, GroupBox? Group)? FindWithGroup(string? key) =>
        key is not null && _byKey.TryGetValue(key, out var found) ? found : null;

    /// <summary>The native position of a box: its group's index (or 0) and its index in the group or list.</summary>
    public (int Section, int Item)? PositionOf(ItemBox box)
    {
        if (FindWithGroup(box.Key) is not { } found || !ReferenceEquals(found.Box, box)) return null;
        if (found.Group is { } group) return (Groups.IndexOf(group), group.IndexOf(box));
        return (0, Items.IndexOf(box));
    }

    /// <summary>The box at a native position, or <see langword="null"/>.</summary>
    public ItemBox? At(int section, int item)
    {
        if (Groups.Count > 0)
            return section >= 0 && section < Groups.Count && item >= 0 && item < Groups[section].Count ? Groups[section][item] : null;
        return section == 0 && item >= 0 && item < Items.Count ? Items[item] : null;
    }

    public void UnmountAll()
    {
        Stopped = true;
        foreach (var cell in _cells)
        {
            CellContent.Release(cell);
            cell.Unmount();
#if IOS || MACCATALYST
            cell.Shell = null;
#endif
        }
        _cells.Clear();
    }

#if IOS || MACCATALYST
    /// <summary>
    /// Holds a realized cell's native cell (its managed peer) while the list is mounted (see <see cref="CellContent"/>):
    /// the platform can let go of a cell whose content is still Reactor's, which must not lose its peer meanwhile. The
    /// list already keeps every cell it registered (and its tree) until its unmount; the hold adds the cell around it.
    /// </summary>
    internal void Hold(ReactorCell cell)
    {
        if (Stopped || cell.Shell is not null || cell.Handler?.PlatformView is not UIKit.UIView native) return;
        var (shell, _) = NativeCell.Find(native.Handle);
        if (shell != IntPtr.Zero) cell.Shell = ObjCRuntime.Runtime.TryGetNSObject(shell);
    }
#endif
}

/// <summary>
/// iOS and Mac Catalyst: a released list's item content leaves its platform cells before its trees unmount (spec 905
/// §4.12). Once the list lets go of a cell, the native cell is owned only by its managed peer; the GC can collect that
/// peer while the native release it queues hasn't run yet, and MAUI's cells (<c>TemplatedCell2</c> and its
/// supplementary views) have no handle constructor, so they can't be marshaled again. A layout pass over content still
/// under such a cell then throws from MAUI's safe-area walk (<c>UIView.Superview</c>), and on Mac Catalyst the
/// exception lands in AppKit's commit observer, which spins. While the list is mounted, it holds each realized cell's
/// peer (<c>ItemsHost.Hold</c>); at its unmount the content is taken out of its cell first, so its walk ends at
/// itself.
/// </summary>
internal static class CellContent
{
    /// <summary>Sees each view released, before the platform detach; for tests.</summary>
    [ThreadStatic] internal static Action<View, bool>? ReleasedForTests;

    /// <param name="view">A cell (its content) or a slot's view; nothing when <see langword="null"/>.</param>
    /// <param name="inCell">
    /// False for a view MAUI puts in the collection view itself (the empty view, in a wrapper MAUI disposes at its
    /// teardown while the wrapper may still be in the hierarchy): only ours leaves that wrapper. A walk to "its cell"
    /// would find an outer list's.
    /// </param>
    public static void Release(View? view, bool inCell = true)
    {
        if (view is null) return;
        ReleasedForTests?.Invoke(view, inCell);
#if IOS || MACCATALYST
        if (!inCell)
        {
            if (view.Handler?.PlatformView is UIKit.UIView own) NativeCell.RemoveFromSuperview(own.Handle);
            return;
        }
        // By handle: a cell nothing held may have lost its managed peer, and marshaling it would throw.
        if (view.Handler?.PlatformView is not UIKit.UIView native) return;
        var (_, content) = NativeCell.Find(native.Handle);
        if (content == IntPtr.Zero) return;
        // Ours leaves MAUI's wrapper too (a header's GeneralWrapperView): a wrapper whose peer goes first would
        // otherwise be the dead ancestor of our content.
        if (content != native.Handle) NativeCell.RemoveFromSuperview(native.Handle);
        NativeCell.RemoveFromSuperview(content);
#endif
    }
}

#if IOS || MACCATALYST
/// <summary>A view's platform cell, read by handle, so a cell without a managed peer is never marshaled.</summary>
internal static class NativeCell
{
    [System.Runtime.InteropServices.DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [System.Runtime.InteropServices.DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern byte Send(IntPtr receiver, IntPtr selector, IntPtr argument);

    private static readonly IntPtr s_superview = ObjCRuntime.Selector.GetHandle("superview");
    private static readonly IntPtr s_removeFromSuperview = ObjCRuntime.Selector.GetHandle("removeFromSuperview");
    private static readonly IntPtr s_isKindOfClass = ObjCRuntime.Selector.GetHandle("isKindOfClass:");
    private static readonly IntPtr s_retainCount = ObjCRuntime.Selector.GetHandle("retainCount");
    private static readonly IntPtr s_cellClass = ObjCRuntime.Class.GetHandle(typeof(UIKit.UICollectionViewCell));
    private static readonly IntPtr s_listClass = ObjCRuntime.Class.GetHandle(typeof(UIKit.UICollectionView));

    // A list's own content is at most this far below its cell: an item's root in the cell's content view, a header's
    // or footer's root in MAUI's wrapper there.
    private const int MaxDepth = 4;

    /// <summary>
    /// The cell of <paramref name="view"/>'s own list, and the view in that cell's content view. The walk never leaves
    /// the list: a collection view before any cell (an empty view, a nested list's content) or a cell further up than
    /// <see cref="MaxDepth"/> is another list's, and the result is none.
    /// </summary>
    public static (IntPtr Cell, IntPtr Content) Find(IntPtr view)
    {
        IntPtr content = IntPtr.Zero, below = view, up = Send(view, s_superview);
        for (var depth = 1; up != IntPtr.Zero && depth <= MaxDepth; depth++, content = below, below = up, up = Send(up, s_superview))
        {
            if (Send(up, s_isKindOfClass, s_cellClass) != 0) return (up, content);
            if (Send(up, s_isKindOfClass, s_listClass) != 0) break;
        }
        return (IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>The native object's retain count: 1 when its managed peer's reference is the only one.</summary>
    public static nint RetainCount(IntPtr handle) => Send(handle, s_retainCount);

    public static void RemoveFromSuperview(IntPtr view) => Send(view, s_removeFromSuperview);
}
#endif

/// <summary>A cell of a virtualized list. Its content is a child Reactor tree rendering the cell's item or group.</summary>
internal sealed class ReactorCell : ContentView
{
    private readonly ItemsHost _host;
    private readonly CellRole _role;
    private ReactorRoot? _root;

    /// <summary>The cell's child root, once it rendered; for tests.</summary>
    internal ReactorRoot? RootForTests => _root;

#if IOS || MACCATALYST
    /// <summary>The platform cell this cell's content is in, held while the list is mounted (<see cref="ItemsHost.Hold"/>).</summary>
    internal Foundation.NSObject? Shell { get; set; }
#endif

    public ReactorCell(ItemsHost host, CellRole role = CellRole.Item)
    {
        _host = host;
        _role = role;
        // MAUI skips the platform's selection highlight when the item's root view has a Selected visual
        // state that sets a background (iOS TemplatedCell2, Android TemplatedItemViewHolder).
        if (role == CellRole.Item && !host.ShowsSelectionHighlight) VisualStateManager.SetVisualStateGroups(this, SelectionStates());
        host.Register(this);
    }

    internal static VisualStateGroupList SelectionStates()
    {
        var selected = new VisualState { Name = VisualStateManager.CommonStates.Selected };
        selected.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Transparent });
        var group = new VisualStateGroup { Name = nameof(VisualStateManager.CommonStates) };
        group.States.Add(new VisualState { Name = VisualStateManager.CommonStates.Normal });
        group.States.Add(selected);
        return [group];
    }

    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        Render(rebind: true);
    }

    /// <param name="rebind">The cell shows another item on the same tree: an ownership reset (spec 905 §3.4.6).</param>
    public void Render(bool rebind = false)
    {
        if (_host.Stopped)
        {
            // Bound after the list's unmount: nothing holds its cell, so its content leaves the cell now.
            CellContent.Release(this);
            return;
        }
#if IOS || MACCATALYST
        // Before the template runs, so a cell whose template throws or whose item retires is held too.
        _host.Hold(this);
#endif
        Element? element;
        string key;
        try
        {
            switch (_role, BindingContext)
            {
                case (CellRole.Item, ItemBox box):
                    element = _host.Template(box.Item, _host.StateOf(box.Key));
                    key = box.Key;
                    break;
                case (CellRole.GroupHeader, GroupBox group):
                    element = _host.GroupHeaderTemplate?.Invoke(group.Group);
                    key = group.Key;
                    break;
                case (CellRole.GroupFooter, GroupBox group):
                    element = _host.GroupFooterTemplate?.Invoke(group.Group);
                    key = group.Key;
                    break;
                default:
                    // Retired: MAUI cleared the cell's item (iOS and Mac Catalyst's TemplatedCell2.Unbind sets
                    // it to null). Its tree unmounts, running cleanups and releasing refs; a later item mounts
                    // a fresh one, with or without ReuseItemTrees (spec 904 §2.4).
                    Unmount();
                    return;
            }
        }
        catch (Exception error)
        {
            // Called while the platform binds the cell: thrown, it would escape into the platform's cell
            // realization rather than reach the boundaries above the list. A recycled cell lets go of the
            // tree of the item it showed before, which it no longer shows.
            Unmount();
            _host.ReportError(error);
            return;
        }
        _root ??= _host.CreateRoot(native => Content = native is null ? null : Props.AsView(native));
        element ??= EmptyElement.Instance;
        // Keyed by item, so a cell recycled for another item remounts instead of keeping that
        // item's component state.
        if (!_host.ReuseItemTrees) element = element with { Key = key };
        if (rebind) _root.RenderRebind(element);
        else _root.Render(element);
        if (Handler is not null) FlowRepair.AfterCellBind(this);
    }

    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
        // A cell connected after its bind takes its items view's explicit direction (spec 905 §4.4.1 FD4, late content).
        if (Handler is not null) FlowRepair.AfterCellBind(this);
    }

    public void Unmount()
    {
        _root?.Unmount();
        _root = null;
    }
}

/// <summary>A child tree rendered into a CollectionView slot (header, footer or empty view).</summary>
internal sealed class SlotRoot(ItemsHost host, Action<View?> assign, bool inCell = true)
{
    private ReactorRoot? _root;
    private View? _view;

    public void Render(Element? element)
    {
        if (element is null)
        {
            if (_root is null) return;
            _root.Unmount();
            _root = null;
            assign(_view = null);
            return;
        }
        if (host.Stopped) return;
        _root ??= host.CreateRoot(native => assign(_view = native is null ? null : Props.AsView(native)));
        _root.Render(element);
    }

    /// <summary>
    /// The list's unmount: a header or footer sits in a platform cell too (see <see cref="CellContent"/>); the empty
    /// view sits in a wrapper in the collection view itself, not in a cell (<c>inCell</c> false).
    /// </summary>
    public void Unmount()
    {
        CellContent.Release(_view, inCell);
        _root?.Unmount();
        _root = null;
    }
}

/// <summary>The declared selection, by spec 904 §3.3's rules, shared by the item state and the selection write.</summary>
internal static class SelectionRules
{
    /// <summary>Whether a key is selected by the declaration, existing or not.</summary>
    public static Func<string, bool> Declared(CollectionViewElement element)
    {
        switch (element.SelectionMode)
        {
            case SelectionMode.Single when element.SelectedKey is { } selected:
                return key => key == selected;
            case SelectionMode.Multiple when element.SelectedKeys is { Count: > 0 } keys:
                var set = new HashSet<string>(keys);
                return set.Contains;
            default:
                return static _ => false;
        }
    }

    /// <summary>The boxes the declaration selects that exist, in declared order.</summary>
    public static List<ItemBox> Effective(CollectionViewElement element, ItemsHost host)
    {
        var boxes = new List<ItemBox>();
        switch (element.SelectionMode)
        {
            case SelectionMode.Single:
                if (host.Find(element.SelectedKey) is { } box) boxes.Add(box);
                break;
            case SelectionMode.Multiple:
                foreach (var key in element.SelectedKeys ?? [])
                    if (host.Find(key) is { } found && !boxes.Contains(found)) boxes.Add(found);
                break;
        }
        return boxes;
    }
}

internal sealed class ReactorCollectionView : MauiCollectionView
{
    public ItemsHost Host = null!;
    public SlotRoot HeaderSlot = null!, FooterSlot = null!, EmptySlot = null!;
    public NativeSelectionVerifier Verifier = null!;

    /// <summary>WSel2: the native list changed its selection since MAUI last reported one (Windows).</summary>
    internal bool NativeChangedUnreported;

    /// <summary>WSel3: the native selection a Reactor write produced, which MAUI reports a turn later (Windows).</summary>
    internal string[]? NativeEcho;

    /// <summary>Whether Reactor's write is in progress (the handler's echo scope).</summary>
    internal Func<bool>? Writing;

    /// <summary>WSel3: whether MAUI's report carries the native selection Reactor's write produced; consumes the record.</summary>
    internal bool TakeNativeEcho(string[] keys)
    {
        var echo = NativeEcho is { } expected && new HashSet<string>(expected, StringComparer.Ordinal).SetEquals(keys);
        NativeEcho = null;
        return echo;
    }

#if WINDOWS
    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
        NativeChangedUnreported = false;
        InputInFlight.ObserveNativeSelection(this);
    }
#endif
}

internal sealed class CollectionViewHandler : ViewHandler<CollectionViewElement, ReactorCollectionView>
{
    protected override ReactorCollectionView Create(HandlerContext<CollectionViewElement> context, CollectionViewElement element)
    {
        var view = new ReactorCollectionView();
        var host = new ItemsHost(context.CreateChildRoot, context.ReportError) { ShowsSelectionHighlight = element.ShowsSelectionHighlight };
        view.Host = host;
        view.HeaderSlot = new SlotRoot(host, header => view.Header = header);
        view.FooterSlot = new SlotRoot(host, footer => view.Footer = footer);
        view.EmptySlot = new SlotRoot(host, empty => view.EmptyView = empty, inCell: false);
        view.IsGrouped = element.Groups is not null;
        view.ItemsSource = element.Groups is null ? host.Items : host.Groups;
        view.ItemTemplate = host.CreateDataTemplate();
        var liveContext = context;
        view.Verifier = new NativeSelectionVerifier(view, () => liveContext.Live, write => liveContext.WriteSuppressed(view, write));

        view.Writing = () => liveContext.IsEchoing(view);
        view.SelectionChanged += (_, e) =>
        {
            view.NativeChangedUnreported = false;
            if (context.IsEchoing(view)) return;
            // Captured from the notification's arguments, never read back later (spec 904 §3.4). User
            // input makes any pending native correction stale.
            var keys = e.CurrentSelection.OfType<ItemBox>().Select(static b => b.Key).ToArray();
            // WSel3: MAUI's late report of the native selection Reactor's own write produced (Windows) isn't input.
            if (view.TakeNativeEcho(keys)) return;
            view.Verifier.Invalidate();
            context.Live?.OnSelectionChanged?.Invoke(keys);
            context.RestoreAfterEvent();
        };
        view.RemainingItemsThresholdReached += (_, _) => context.Live?.OnRemainingItemsThresholdReached?.Invoke();
        return view;
    }

    public override bool CanUpdate(CollectionViewElement oldElement, CollectionViewElement newElement) =>
        (oldElement.Groups is null) == (newElement.Groups is null)
        && oldElement.ShowsSelectionHighlight == newElement.ShowsSelectionHighlight;

    protected override void Apply(HandlerContext<CollectionViewElement> context, ReactorCollectionView view, CollectionViewElement? previous, CollectionViewElement next)
    {
        var host = view.Host;
        host.Template = next.ItemTemplate;
        host.GroupHeaderTemplate = next.GroupHeaderTemplate;
        host.GroupFooterTemplate = next.GroupFooterTemplate;
        host.ReuseItemTrees = next.ReuseItemTrees;
        var declared = SelectionRules.Declared(next);
        host.StateOf = key => new ItemState(declared(key));

        if (previous is null || previous.Arrangement != next.Arrangement || previous.Span != next.Span || previous.ItemSpacing != next.ItemSpacing)
            view.ItemsLayout = CreateLayout(next);
        if (view.RemainingItemsThreshold != next.RemainingItemsThreshold) view.RemainingItemsThreshold = next.RemainingItemsThreshold;
        Props.Set(view, MauiCollectionView.ItemSizingStrategyProperty, previous?.ItemSizingStrategy, next.ItemSizingStrategy);
        if (next.Groups is not null)
        {
            if ((previous?.GroupHeaderTemplate is null) != (next.GroupHeaderTemplate is null))
                view.GroupHeaderTemplate = next.GroupHeaderTemplate is null ? null : host.CreateDataTemplate(CellRole.GroupHeader);
            if ((previous?.GroupFooterTemplate is null) != (next.GroupFooterTemplate is null))
                view.GroupFooterTemplate = next.GroupFooterTemplate is null ? null : host.CreateDataTemplate(CellRole.GroupFooter);
        }

        var wroteSelection = false;
        // WSel2: a native selection the platform hasn't reported yet is reported before the declared one is written.
        var pending = ReferenceEquals(previous, next) || next.Groups is not null ? null : InputInFlight.Selection(view);
        context.WriteSuppressed(view, () =>
        {
            // MAUI raises SelectionChanged when a mode change changes the effective selection.
            if (view.SelectionMode != next.SelectionMode)
            {
                view.SelectionMode = next.SelectionMode;
                wroteSelection = true;
            }
            // Restoring a controlled value re-applies the same element; the items did not change then.
            if (!ReferenceEquals(previous, next))
            {
                if (next.Groups is { } groups) host.SyncGroups(groups, next.ItemKey);
                else host.Sync(next.Items, next.ItemKey);
            }
            if (pending is null) wroteSelection |= ApplySelection(view, next);
            else AdoptSelection(view, pending);
        });
        if (pending is not null)
        {
            var chosen = pending;
            context.PostReport(() => context.Live?.OnSelectionChanged?.Invoke(chosen), restore: true);
        }

        view.HeaderSlot.Render(next.Header);
        view.FooterSlot.Render(next.Footer);
        view.EmptySlot.Render(next.EmptyView);

        // A commit that wrote the selection or its mode, or one after user input, verifies the native
        // selection behind MAUI's pending batches (spec 904 §3.4).
        view.Verifier.Schedule(wroteSelection);
    }

    public override void Unmount(ReactorCollectionView control)
    {
        control.Verifier.Retire();
        control.Host.UnmountAll();
        control.HeaderSlot.Unmount();
        control.FooterSlot.Unmount();
        control.EmptySlot.Unmount();
    }

    /// <summary>WSel2: MAUI's selection set to the native one (in the write scope, so its late event is an echo).</summary>
    private static void AdoptSelection(ReactorCollectionView view, string[] keys)
    {
        var boxes = keys.Select(k => view.Host.Items.FirstOrDefault(b => b.Key == k)).OfType<ItemBox>().ToList();
        if (view.SelectionMode == SelectionMode.Multiple) view.SelectedItems = [.. boxes];
        else view.SelectedItem = boxes.FirstOrDefault();
    }

    /// <summary>Writes the declared selection; returns whether anything was written.</summary>
    private static bool ApplySelection(ReactorCollectionView view, CollectionViewElement element)
    {
        var wanted = SelectionRules.Effective(element, view.Host);
        switch (element.SelectionMode)
        {
            case SelectionMode.Single:
            {
                var box = wanted.Count > 0 ? wanted[0] : null;
                if (ReferenceEquals(view.SelectedItem, box)) return false;
                view.SelectedItem = box;
                return true;
            }
            case SelectionMode.Multiple:
            {
                // Compared as sets: a native order that differs from the declared one isn't a change.
                var current = view.SelectedItems?.OfType<ItemBox>() ?? [];
                if (new HashSet<ItemBox>(current, ReferenceEqualityComparer.Instance).SetEquals(wanted)) return false;
                view.SelectedItems = [.. wanted];
                return true;
            }
            default:
                return false;
        }
    }

    private static IItemsLayout CreateLayout(CollectionViewElement element) => element.Arrangement switch
    {
        ItemsArrangement.HorizontalList => new LinearItemsLayout(ItemsLayoutOrientation.Horizontal) { ItemSpacing = element.ItemSpacing },
        ItemsArrangement.VerticalGrid => new GridItemsLayout(element.Span, ItemsLayoutOrientation.Vertical)
        {
            VerticalItemSpacing = element.ItemSpacing,
            HorizontalItemSpacing = element.ItemSpacing,
        },
        ItemsArrangement.HorizontalGrid => new GridItemsLayout(element.Span, ItemsLayoutOrientation.Horizontal)
        {
            VerticalItemSpacing = element.ItemSpacing,
            HorizontalItemSpacing = element.ItemSpacing,
        },
        _ => new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = element.ItemSpacing },
    };
}

internal sealed class ReactorCarouselView : MauiCarouselView
{
    public ItemsHost Host = null!;
    public CarouselPositionController Controller = null!;

    /// <summary>
    /// No platform port exists here (Windows until 4g): the position falls back to writing
    /// <c>Position</c> and reporting <c>PositionChanged</c>, without the drag safety of spec 904 §5.4.
    /// </summary>
    internal bool Portless { get; set; }

    /// <summary>
    /// Spec 908 WCar2: the fallback reports MAUI's <c>Position</c> changes only once the native list has loaded and laid
    /// out; before that a change is MAUI's own load-time reset (Windows resets a declared position to 0, W11.1), not input.
    /// </summary>
    internal bool FallbackSettled { get; set; }

    /// <summary>Settles the fallback now (the load sequence's last step; headless tests call it directly).</summary>
    internal Action SettleFallback = static () => { };

    /// <summary>
    /// Unsettles the fallback: an unload or a new handler loads the list again, and MAUI resets the position again (PR
    /// #29 L1); headless tests call it as the unload does.
    /// </summary>
    internal void UnsettleFallback() => FallbackSettled = false;

    /// <summary>The element whose items and layout MAUI has (spec 904 §5.4 rule 3: published only at rest).</summary>
    public CarouselViewElement? Published;
}

/// <summary>
/// The carousel (spec 904 §5). Its position is controlled by <see cref="CarouselPositionController"/>:
/// MAUI's <c>Position</c> is written once, before the handler exists; later declarations scroll there
/// at rest, and the item the platform rests on is reported when it differs.
/// </summary>
internal sealed class CarouselViewHandler : ViewHandler<CarouselViewElement, ReactorCarouselView>
{
    protected override ReactorCarouselView Create(HandlerContext<CarouselViewElement> context, CarouselViewElement element)
    {
        var view = new ReactorCarouselView();
        var host = new ItemsHost(context.CreateChildRoot, context.ReportError);
        view.Host = host;
        view.ItemsSource = host.Items;
        view.ItemTemplate = host.CreateDataTemplate();
        var live = context;
        view.Controller = new CarouselPositionController(
            declared: () => Clamp(live.Live?.Position, host.Items.Count),
            animated: () => live.Live?.IsScrollAnimated ?? true,
            writeSuppressed: write => live.WriteSuppressed(view, write),
            report: (shown, seq) =>
            {
                // The shown index is in the published items; the app's are the element's (they differ only
                // while a transaction waits): mapped by key. An item that's gone isn't reported.
                var key = shown < host.Items.Count ? host.Items[shown].Key : null;
                live.PostReport(() =>
                {
                    view.Controller.ReportRan(seq);
                    if (live.Live is not { } current || key is null) return;
                    var index = IndexOfKey(current, key);
                    if (index >= 0) current.OnPositionChanged?.Invoke(index);
                }, restore: true);
            },
            publish: () =>
            {
                if (live.Live is { } current) Publish(live, view, current);
            },
            mounted: Clamp(element.Position, element.Items.Count) ?? 0);
        view.Portless = !CarouselPorts.IsSupported;
        // MAUI's events are signals to look at the platform, never the reported value (rule 4).
        view.PositionChanged += (_, _) =>
        {
            if (!Fallback(view)) view.Controller.OnTrigger();
            else if (view.FallbackSettled) ReportFallback(live, view);
        };
        // WCar2: once loaded and laid out (a turn after the first sized layout, past MAUI's load-time reset), the
        // fallback settles: the declared position is written back if MAUI moved off it, and changes report from then on.
        view.SettleFallback = () => SettleFallback(live, view);
        EventHandler settle = (_, _) =>
        {
            if (!Fallback(view) || view.FallbackSettled || !view.IsLoaded || view.Width <= 0) return;
            view.Dispatcher.Dispatch(view.SettleFallback);
        };
        view.Loaded += settle;
        view.SizeChanged += settle;
        view.Unloaded += (_, _) => view.UnsettleFallback();
        view.CurrentItemChanged += (_, _) => view.Controller.OnTrigger();
        view.Scrolled += (_, _) => view.Controller.OnTrigger();
        view.ScrollToRequested += (_, _) => view.Controller.OnScrollToRequested();
        view.HandlerChanged += (_, _) =>
        {
            view.UnsettleFallback();
            var port = view.Handler is null ? null : CarouselPorts.Create(view);
            if (port is not null) view.Portless = false;
            view.Controller.Port = port;
        };
        return view;
    }

    // Without a port (Windows until 4g), MAUI's own Position is the value: written on change, reported
    // from PositionChanged outside the echo scope, restored after the callback.
    private static bool Fallback(ReactorCarouselView view) => view.Portless && view.Controller.Port is null;

    private static void ReportFallback(HandlerContext<CarouselViewElement> context, ReactorCarouselView view)
    {
        if (context.IsEchoing(view)) return;
        var position = view.Position;
        var key = position >= 0 && position < view.Host.Items.Count ? view.Host.Items[position].Key : null;
        context.PostReport(() =>
        {
            if (context.Live is not { } current || key is null) return;
            var index = IndexOfKey(current, key);
            if (index >= 0) current.OnPositionChanged?.Invoke(index);
        }, restore: true);
    }

    private static void SettleFallback(HandlerContext<CarouselViewElement> context, ReactorCarouselView view)
    {
        if (view.FallbackSettled || !Fallback(view)) return;
        view.FallbackSettled = true;
        if (context.Live is { } current && Clamp(current.Position, current.Items.Count) is { } position && view.Position != position)
            context.WriteSuppressed(view, () => view.Position = position);
    }

    private static bool s_fallbackLogged;

    private static void ApplyFallback(HandlerContext<CarouselViewElement> context, ReactorCarouselView view, CarouselViewElement next)
    {
        if (!s_fallbackLogged)
        {
            s_fallbackLogged = true;
            Microsoft.UI.Reactor.Core.Diagnostics.DiagnosticLog.Warning(Microsoft.UI.Reactor.Core.Diagnostics.LogCategory.Reactor, "CarouselView.Position",
                "This platform has no carousel port yet: the position is written and reported as MAUI reports it, without the drag safety of iOS and Android (that arrives with the Windows port, phase 4g).");
        }
        Publish(context, view, next);
        if (Clamp(next.Position, next.Items.Count) is { } position && view.Position != position)
            context.WriteSuppressed(view, () => view.Position = position);
    }

    private static int IndexOfKey(CarouselViewElement element, string key)
    {
        for (var i = 0; i < element.Items.Count; i++)
            if (element.ItemKey(element.Items[i]) == key) return i;
        return -1;
    }

    /// <summary>The declaration clamped to the items: <see langword="null"/> for none.</summary>
    internal static int? Clamp(int? position, int count) =>
        position is not { } p || count == 0 ? null : Math.Clamp(p, 0, count - 1);

    protected override void Apply(HandlerContext<CarouselViewElement> context, ReactorCarouselView view, CarouselViewElement? previous, CarouselViewElement next)
    {
        var host = view.Host;
        host.Template = next.ItemTemplate;
        var currentKey = Clamp(next.Position, next.Items.Count) is { } at ? next.ItemKey(next.Items[at]) : null;
        host.StateOf = key => new ItemState(false) { IsCurrent = key == currentKey };

        if (previous is null)
        {
            // Mount, before the handler: the platform starts at the declared position (§5.1).
            Publish(context, view, next);
            context.WriteSuppressed(view, () => view.Position = Clamp(next.Position, next.Items.Count) ?? 0);
            return;
        }
        if (Fallback(view))
        {
            ApplyFallback(context, view, next);
            return;
        }
        if (ReferenceEquals(previous, next))
        {
            // A restore after a report: the answer's commit.
            view.Controller.Commit(transaction: false);
            return;
        }
        var transaction = Differs(view, next);
        // Without a transaction, syncing only re-renders cells; with one, cells re-render now and the
        // items are published at rest (rule 3).
        if (!transaction) context.WriteSuppressed(view, () => host.Sync(next.Items, next.ItemKey));
        else host.RenderRealized();
        view.Controller.Commit(transaction);
    }

    private static bool Differs(ReactorCarouselView view, CarouselViewElement next)
    {
        var published = view.Published!;
        return published.Loop != next.Loop
            || !Equals(published.PeekAreaInsets, next.PeekAreaInsets)
            || published.ItemSpacing != next.ItemSpacing
            || view.Host.Differs(next.Items, next.ItemKey);
    }

    /// <summary>Gives MAUI the element's items and layout, in the echo scope.</summary>
    private static void Publish(HandlerContext<CarouselViewElement> context, ReactorCarouselView view, CarouselViewElement element)
    {
        var previous = view.Published;
        context.WriteSuppressed(view, () =>
        {
            if (view.Loop != element.Loop) view.Loop = element.Loop;
            Props.Set(view, MauiCarouselView.PeekAreaInsetsProperty, previous?.PeekAreaInsets, element.PeekAreaInsets);
            // The default carousel layout is a shared static instance, so spacing gets a layout of its own.
            if (previous is null || previous.ItemSpacing != element.ItemSpacing)
            {
                view.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal)
                {
                    SnapPointsType = SnapPointsType.MandatorySingle,
                    SnapPointsAlignment = SnapPointsAlignment.Center,
                    ItemSpacing = element.ItemSpacing,
                };
            }
            view.Host.Sync(element.Items, element.ItemKey);
        });
        view.Published = element;
    }

    public override void Unmount(ReactorCarouselView control)
    {
        control.Controller.Retire();
        control.Host.UnmountAll();
    }
}
