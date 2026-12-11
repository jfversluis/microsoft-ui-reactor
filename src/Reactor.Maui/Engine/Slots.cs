using System.Collections.ObjectModel;
using Microsoft.UI.Reactor.Core;

namespace Microsoft.UI.Reactor.Hosting;

/// <summary>What a slot of a <see cref="Slots{TElement, TControl}"/> strategy holds (spec 907 §5.2, WG7).</summary>
public enum SlotKind
{
    /// <summary>Any child: the strategy isn't slotted, or the slot puts no condition on its child.</summary>
    Any,

    /// <summary>
    /// WG7a: one child, always mounted as a Controls <see cref="View"/>: a direct-capable element (an <c>Entry</c>) is
    /// mounted as its Controls form, because a <see cref="View"/>-typed slot of a third-party control may need the view
    /// itself (SfTextInputLayout follows only an <c>Entry</c> that is its content).
    /// </summary>
    ControlsView,

    /// <summary>
    /// WG7b: one child on whatever backend it chooses (an <see cref="IView"/>-typed slot). A direct view goes in through
    /// the host view Reactor's Controls-only containers use, because controls that declare <see cref="IView"/> may still
    /// handle only a <see cref="Microsoft.Maui.Controls.View"/> (the toolkit's <c>Expander</c>).
    /// </summary>
    View,

    /// <summary>
    /// WG7c: the children of an existing collection of the control (a chart's <c>Series</c>, a map's <c>Pins</c>), which
    /// is never replaced: the keyed child diff is applied to it as <c>Insert</c>, <c>RemoveAt</c> and <c>Move</c>.
    /// Non-visual elements (<see cref="Maui.ObjectElement"/>) can be children only of such a slot.
    /// </summary>
    Collection,
}

/// <summary>The slots a host's children strategy declares, which the engine reads for each child (spec 907 WG7).</summary>
internal interface ISlotLayout
{
    /// <summary>The kind and name of the slot the declared child at <paramref name="index"/> fills.</summary>
    (SlotKind Kind, string Name) SlotAt(int index);
}

/// <summary>
/// A children strategy of named slots (spec 907 §5.2, WG7), the one generated wrappers use: <see cref="ControlsView"/>
/// and <see cref="View"/> slots hold one child each, <see cref="Collection{TItem}"/> slots the children of an existing
/// collection of the control. Each slot is one declared child of the host, so a collection's children are reconciled
/// (by key, else by position) among themselves.
/// </summary>
public sealed class Slots<TElement, TControl> : ISlottedChildrenStrategy<TElement, TControl>, ISlotLayout
    where TElement : Element
    where TControl : class
{
    private readonly List<Slot> _slots = [];

    /// <summary>A WG7a slot: one child, mounted as a Controls <see cref="Microsoft.Maui.Controls.View"/> (never bridged).</summary>
    public Slots<TElement, TControl> ControlsView(string name, Func<TElement, Element?> get, Action<TControl, View?> set)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        _slots.Add(new SingleSlot(name, SlotKind.ControlsView, get, (control, native) => set(control, native switch
        {
            null => null,
            Microsoft.Maui.Controls.View view => view,
            _ => throw new InvalidOperationException(
                $"{typeof(TControl).Name}.{name} takes a Controls view, but its child rendered a {native.GetType().Name}, which has no Controls form."),
        })));
        return this;
    }

    /// <summary>
    /// A WG7b slot: one child on whatever backend it chooses (an <see cref="IView"/>-typed property). A direct view is set
    /// through its host view (a Controls view presenting it), so a control that handles only Controls views shows it.
    /// </summary>
    public Slots<TElement, TControl> View(string name, Func<TElement, Element?> get, Action<TControl, IView?> set)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(set);
        _slots.Add(new SingleSlot(name, SlotKind.View, get, (control, native) => set(control, native switch
        {
            null => null,
            IView => Maui.Handlers.Props.AsView(native),
            _ => throw new InvalidOperationException(
                $"{typeof(TControl).Name}.{name} takes a view, but its child rendered a {native.GetType().Name}."),
        })));
        return this;
    }

    /// <summary>
    /// A WG7c slot: the children of the control's existing collection <paramref name="collection"/>, which is never
    /// replaced. A sync applies the minimal steps: removed items are taken out (<c>RemoveAt</c>), new ones inserted, and
    /// the items that change places moved (<c>Move</c> on an <see cref="ObservableCollection{T}"/>, else <c>RemoveAt</c>
    /// and <c>Insert</c>), keeping the longest run of items already in order where they are.
    /// </summary>
    public Slots<TElement, TControl> Collection<TItem>(string name, Func<TElement, IReadOnlyList<Element?>> get, Func<TControl, IList<TItem>> collection)
        where TItem : class
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(collection);
        _slots.Add(new CollectionSlot<TItem>(name, get, collection));
        return this;
    }

    IReadOnlyList<Element?> IChildrenStrategy<TElement, TControl>.GetChildren(TElement element)
    {
        var children = new Element?[_slots.Count];
        for (var i = 0; i < children.Length; i++) children[i] = _slots[i].Declared(element);
        return children;
    }

    void ISlottedChildrenStrategy<TElement, TControl>.SyncSlots(TElement element, TControl control, IReadOnlyList<IReadOnlyList<object>> slots)
    {
        for (var i = 0; i < _slots.Count; i++) _slots[i].Sync(control, i < slots.Count ? slots[i] : Array.Empty<object>());
    }

    (SlotKind Kind, string Name) ISlotLayout.SlotAt(int index) =>
        index >= 0 && index < _slots.Count ? (_slots[index].Kind, $"{typeof(TControl).Name}.{_slots[index].Name}") : (SlotKind.Any, "");

    private abstract class Slot(string name, SlotKind kind)
    {
        public string Name { get; } = name;
        public SlotKind Kind { get; } = kind;
        public abstract Element? Declared(TElement element);
        public abstract void Sync(TControl control, IReadOnlyList<object> natives);
    }

    private sealed class SingleSlot(string name, SlotKind kind, Func<TElement, Element?> get, Action<TControl, object?> set) : Slot(name, kind)
    {
        // The controls whose slot holds a view Reactor put there. An empty slot Reactor never filled is left alone: the
        // control's own content (an AvatarView's initials) stays until the element declares one.
        private readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<TControl, object> _filled = [];

        public override Element? Declared(TElement element) => get(element);

        // A component or group child resolves to its single host element; more is an error naming the slot.
        public override void Sync(TControl control, IReadOnlyList<object> natives)
        {
            if (natives.Count > 1)
                throw new InvalidOperationException(
                    $"{typeof(TControl).Name}.{Name} holds one view, but its child rendered {natives.Count}. Wrap them in a layout.");
            if (natives.Count == 0)
            {
                if (!_filled.TryGetValue(control, out _)) return;
                _filled.Remove(control);
                set(control, null);
                return;
            }
            set(control, natives[0]);
            _filled.AddOrUpdate(control, natives[0]);
        }
    }

    private sealed class CollectionSlot<TItem>(string name, Func<TElement, IReadOnlyList<Element?>> get, Func<TControl, IList<TItem>> collection)
        : Slot(name, SlotKind.Collection) where TItem : class
    {
        // One declared child per slot: the children are a group, reconciled among themselves.
        public override Element? Declared(TElement element) =>
            new GroupElement(get(element) is { } children ? children as Element?[] ?? [.. children] : []);

        public override void Sync(TControl control, IReadOnlyList<object> natives)
        {
            var desired = new TItem[natives.Count];
            for (var i = 0; i < desired.Length; i++)
                desired[i] = natives[i] as TItem ?? throw new InvalidOperationException(
                    $"{typeof(TControl).Name}.{Name} holds {typeof(TItem).Name} items, but a child rendered a {natives[i].GetType().Name}.");
            var actual = collection(control) ?? throw new InvalidOperationException($"{typeof(TControl).Name}.{Name} is null.");
            CollectionSync.Apply(actual, desired);
        }
    }
}

/// <summary>WG7c's sync of an existing collection to the desired items, in the minimal steps (spec 907 §5.2).</summary>
internal static class CollectionSync
{
    public static void Apply<TItem>(IList<TItem> actual, IReadOnlyList<TItem> desired) where TItem : class
    {
        // 1. Items no longer declared leave, from the end so the indices of the rest hold.
        if (actual.Count > 0)
        {
            var keep = new HashSet<object>(ReferenceEqualityComparer.Instance);
            foreach (var item in desired) keep.Add(item);
            for (var i = actual.Count - 1; i >= 0; i--)
                if (!keep.Contains(actual[i])) actual.RemoveAt(i);
        }
        if (SameOrder(actual, desired)) return;
        if (actual.Count == 0)
        {
            // A first sync (or every item replaced): appended in order.
            foreach (var item in desired) actual.Add(item);
            return;
        }

        // 2. The items already present that stay where they are: the longest run of them already in the desired order.
        var desiredIndex = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < desired.Count; i++) desiredIndex[desired[i]] = i;
        var order = new int[actual.Count];
        for (var i = 0; i < order.Length; i++) order[i] = desiredIndex[actual[i]];
        var stays = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var i in LongestIncreasingRun(order)) stays.Add(actual[i]);
        var present = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var item in actual) present.Add(item);

        // 3. From the end: each item that moves goes right before the item that follows it, already placed; each new
        // item is inserted there.
        var observable = actual as ObservableCollection<TItem>;
        for (var i = desired.Count - 1; i >= 0; i--)
        {
            var item = desired[i];
            if (present.Contains(item) && stays.Contains(item)) continue;
            var anchor = i == desired.Count - 1 ? actual.Count : IndexOf(actual, desired[i + 1]);
            if (!present.Contains(item))
            {
                actual.Insert(anchor, item);
                continue;
            }
            var from = IndexOf(actual, item);
            var to = from < anchor ? anchor - 1 : anchor;
            if (from == to) continue;
            if (observable is not null) observable.Move(from, to);
            else
            {
                actual.RemoveAt(from);
                actual.Insert(to, item);
            }
        }
    }

    private static bool SameOrder<TItem>(IList<TItem> actual, IReadOnlyList<TItem> desired) where TItem : class
    {
        if (actual.Count != desired.Count) return false;
        for (var i = 0; i < desired.Count; i++) if (!ReferenceEquals(actual[i], desired[i])) return false;
        return true;
    }

    private static int IndexOf<TItem>(IList<TItem> list, TItem item) where TItem : class
    {
        for (var i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], item)) return i;
        return -1;
    }

    /// <summary>The positions in <paramref name="values"/> of one longest strictly increasing subsequence.</summary>
    internal static IEnumerable<int> LongestIncreasingRun(int[] values)
    {
        if (values.Length == 0) return Array.Empty<int>();
        var tails = new List<int>();
        var previous = new int[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            int lo = 0, hi = tails.Count;
            while (lo < hi)
            {
                var mid = (lo + hi) / 2;
                if (values[tails[mid]] < values[i]) lo = mid + 1;
                else hi = mid;
            }
            previous[i] = lo > 0 ? tails[lo - 1] : -1;
            if (lo == tails.Count) tails.Add(i);
            else tails[lo] = i;
        }
        var run = new int[tails.Count];
        for (int k = run.Length - 1, at = tails[^1]; k >= 0; k--, at = previous[at]) run[k] = at;
        return run;
    }
}
