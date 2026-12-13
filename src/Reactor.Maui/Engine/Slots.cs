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

    /// <summary>Takes the items Reactor put in <paramref name="control"/>'s collection slots out of them; single slots are left.</summary>
    void ClearCollections(object control);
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
    /// replaced. A sync applies the minimal steps to the items Reactor put there (items the control or the app added stay
    /// where they are): removed items are taken out (<c>RemoveAt</c>), new ones inserted, and the items that change
    /// places moved, keeping the longest run of items already in order where they are. A move is <c>Move</c> on an
    /// <see cref="ObservableCollection{T}"/> unless <paramref name="move"/> is <see langword="false"/>, else
    /// <c>RemoveAt</c> and <c>Insert</c> (MAUI's <c>Map.Pins</c> clears a moved pin's <c>Parent</c> on a <c>Move</c>).
    /// </summary>
    public Slots<TElement, TControl> Collection<TItem>(string name, Func<TElement, IReadOnlyList<Element?>> get, Func<TControl, IList<TItem>> collection, bool move = true)
        where TItem : class
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(get);
        ArgumentNullException.ThrowIfNull(collection);
        _slots.Add(new CollectionSlot<TItem>(name, get, collection, move));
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

    void ISlotLayout.ClearCollections(object control)
    {
        if (control is not TControl typed) return;
        foreach (var slot in _slots) if (slot is ICollectionSlot collection) collection.Clear(typed);
    }

    private interface ICollectionSlot
    {
        void Clear(TControl control);
    }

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

    private sealed class CollectionSlot<TItem>(string name, Func<TElement, IReadOnlyList<Element?>> get, Func<TControl, IList<TItem>> collection, bool move)
        : Slot(name, SlotKind.Collection), ICollectionSlot where TItem : class
    {
        // The items Reactor put in each control's collection (review M7): only they are removed or moved.
        private readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<TControl, HashSet<object>> _owned = [];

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
            CollectionSync.Apply(actual, desired, _owned.GetValue(control, static _ => new(ReferenceEqualityComparer.Instance)), move);
        }

        public void Clear(TControl control)
        {
            if (!_owned.TryGetValue(control, out var owned) || owned.Count == 0) return;
            var actual = collection(control);
            if (actual is null) return;
            CollectionSync.Apply(actual, Array.Empty<TItem>(), owned, move);
        }
    }
}

/// <summary>WG7c's sync of an existing collection to the desired items, in the minimal steps (spec 907 §5.2).</summary>
internal static class CollectionSync
{
    /// <summary>
    /// Syncs the items Reactor put in <paramref name="actual"/> (<paramref name="owned"/>, kept up to date) to
    /// <paramref name="desired"/>. Other items stay where they are; Reactor's keep the longest run already in order and
    /// the rest move just before the item that follows them, or to the end.
    /// </summary>
    public static void Apply<TItem>(IList<TItem> actual, IReadOnlyList<TItem> desired, HashSet<object> owned, bool move = true) where TItem : class
    {
        // Items someone else took out are no longer Reactor's to place.
        if (owned.Count > 0) owned.IntersectWith(actual);
        // 1. Reactor's items no longer declared leave, from the end so the indices of the rest hold.
        if (owned.Count > 0)
        {
            var keep = new HashSet<object>(ReferenceEqualityComparer.Instance);
            foreach (var item in desired) keep.Add(item);
            for (var i = actual.Count - 1; i >= 0; i--)
            {
                var item = actual[i];
                if (!owned.Contains(item) || keep.Contains(item)) continue;
                actual.RemoveAt(i);
                owned.Remove(item);
            }
        }
        if (InOrder(actual, desired, owned)) return;
        if (owned.Count == 0)
        {
            // A first sync (or every item replaced): appended in order.
            foreach (var item in desired)
            {
                actual.Add(item);
                owned.Add(item);
            }
            return;
        }

        // 2. Reactor's items already present that stay where they are: the longest run of them already in the desired
        // order (the core reconciler's LIS; other items are skipped).
        var desiredIndex = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < desired.Count; i++) desiredIndex[desired[i]] = i;
        var order = new int[actual.Count];
        for (var i = 0; i < order.Length; i++) order[i] = owned.Contains(actual[i]) ? desiredIndex[actual[i]] : -1;
        var inRun = new bool[actual.Count];
        Microsoft.UI.Reactor.Core.ChildReconcilerShared.ComputeLISInto(order, order.Length, inRun);
        var stays = new HashSet<object>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < inRun.Length; i++) if (inRun[i]) stays.Add(actual[i]);

        // 3. From the end: each item that moves goes right before the item that follows it, already placed; each new
        // item is inserted there.
        var observable = move ? actual as ObservableCollection<TItem> : null;
        for (var i = desired.Count - 1; i >= 0; i--)
        {
            var item = desired[i];
            if (stays.Contains(item)) continue;
            var anchor = i == desired.Count - 1 ? actual.Count : IndexOf(actual, desired[i + 1]);
            if (!owned.Contains(item))
            {
                actual.Insert(anchor, item);
                owned.Add(item);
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

    // Reactor's items, in the collection's order, are the desired ones.
    private static bool InOrder<TItem>(IList<TItem> actual, IReadOnlyList<TItem> desired, HashSet<object> owned) where TItem : class
    {
        if (owned.Count != desired.Count) return false;
        var next = 0;
        foreach (var item in actual)
        {
            if (!owned.Contains(item)) continue;
            if (!ReferenceEquals(item, desired[next++])) return false;
        }
        return next == desired.Count;
    }

    private static int IndexOf<TItem>(IList<TItem> list, TItem item) where TItem : class
    {
        for (var i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], item)) return i;
        return -1;
    }
}
