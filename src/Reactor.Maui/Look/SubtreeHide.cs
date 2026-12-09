using System.Runtime.CompilerServices;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>The native tree a <see cref="SubtreeHide{TNode}"/> works on (WinUI's visual tree and its accessibility view).</summary>
internal interface ISubtreeHost<TNode> where TNode : class
{
    IEnumerable<TNode> Children(TNode node);

    TNode? Parent(TNode node);

    /// <summary>Whether the node is out of the accessibility tree (WinUI: its view is Raw).</summary>
    bool IsHidden(TNode node);

    /// <summary>The node's own local value, or <see cref="SubtreeHide{TNode}.Unset"/>.</summary>
    object Local(TNode node);

    void Hide(TNode node);

    /// <summary>Puts back <paramref name="prior"/>: clears the local value for <see cref="SubtreeHide{TNode}.Unset"/>.</summary>
    void Restore(TNode node, object prior);
}

/// <summary>
/// Spec 908 WX1: a declared exclusion hides its whole subtree where the platform has no subtree hide (WinUI lifts a Raw
/// element's children into the nearest included ancestor's view). Each excluded root records the descendants it hid,
/// with their prior local values; descendants added later are hidden at the next <see cref="Rehide"/>. Lifting restores
/// only what is still this record's: a descendant whose own declaration has claimed its value since (<see cref="Claim"/>)
/// keeps it, and a descendant under another root that is still excluded (inside or around) passes to that root's record
/// (PR #29 M1). Each hide is its own acquisition, held by object: a node hidden again after a claim has a new entry with
/// the value it had then, and only the node's current acquisition is ever restored (PR #29 R3).
/// </summary>
internal sealed class SubtreeHide<TNode>(ISubtreeHost<TNode> host) where TNode : class
{
    /// <summary>The prior value of a node that had no local value.</summary>
    public static readonly object Unset = new();

    private sealed class Record
    {
        public readonly List<Acquisition> Hidden = [];
    }

    /// <summary>One hide of one node: the record that owns it and the value the node had before it.</summary>
    private sealed class Acquisition(WeakReference<TNode> node, object prior, Record owner)
    {
        public readonly WeakReference<TNode> Node = node;
        public readonly object Prior = prior;
        public readonly Record Owner = owner;
    }

    private readonly ConditionalWeakTable<TNode, Record> _excluded = new();
    private readonly ConditionalWeakTable<TNode, Acquisition> _hiddenBy = new();

    public bool IsExcluded(TNode root) => _excluded.TryGetValue(root, out _);

    /// <summary>Starts (or continues) <paramref name="root"/>'s exclusion; returns whether it is new.</summary>
    public bool Exclude(TNode root)
    {
        var created = false;
        if (!_excluded.TryGetValue(root, out var record))
        {
            record = new Record();
            _excluded.AddOrUpdate(root, record);
            created = true;
        }
        HideDescendants(root, record);
        return created;
    }

    /// <summary>Hides what was added under an excluded root since (a layout pass).</summary>
    public void Rehide(TNode root)
    {
        if (_excluded.TryGetValue(root, out var record)) HideDescendants(root, record);
    }

    /// <summary>Ends <paramref name="root"/>'s exclusion; returns whether it was excluded.</summary>
    public bool Lift(TNode root)
    {
        if (!_excluded.TryGetValue(root, out var record)) return false;
        _excluded.Remove(root);
        foreach (var acquisition in record.Hidden)
        {
            // Only the node's current acquisition: an earlier one, claimed and since replaced by a re-hide, is stale.
            if (!acquisition.Node.TryGetTarget(out var node) || !_hiddenBy.TryGetValue(node, out var current) || !ReferenceEquals(current, acquisition)) continue;
            _hiddenBy.Remove(node);
            // Still Reactor's hide only: a local write since (not through Claim) is kept too.
            if (!host.IsHidden(node)) continue;
            if (StillExcluded(node) is { } inner)
            {
                var moved = new Acquisition(acquisition.Node, acquisition.Prior, inner);
                inner.Hidden.Add(moved);
                _hiddenBy.AddOrUpdate(node, moved);
                continue;
            }
            host.Restore(node, acquisition.Prior);
        }
        return true;
    }

    /// <summary>The node's own declaration now owns its value: no lift restores it.</summary>
    public void Claim(TNode node) => _hiddenBy.Remove(node);

    /// <summary>
    /// <paramref name="moved"/> left its place (a retained native detached, or another node took it; #30 MF2): each hide in
    /// its subtree whose excluding root is no longer an ancestor is given back, unless an exclusion where it is now covers
    /// it, which then owns it (with the value from before the first hide, for its own lift to restore).
    /// </summary>
    public void Reconcile(TNode moved)
    {
        var pending = new Stack<TNode>();
        pending.Push(moved);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            foreach (var child in host.Children(node)) pending.Push(child);
            if (!_hiddenBy.TryGetValue(node, out var acquisition) || UnderOwner(node, acquisition.Owner)) continue;
            if (StillExcluded(node) is { } here)
            {
                var rehomed = new Acquisition(acquisition.Node, acquisition.Prior, here);
                here.Hidden.Add(rehomed);
                _hiddenBy.AddOrUpdate(node, rehomed);
                continue;
            }
            _hiddenBy.Remove(node);
            // Still Reactor's hide only: a local write since (not through Claim) is kept.
            if (host.IsHidden(node)) host.Restore(node, acquisition.Prior);
        }
    }

    // Whether the record that hid the node is still an exclusion among its ancestors.
    private bool UnderOwner(TNode node, Record owner)
    {
        for (var ancestor = host.Parent(node); ancestor is not null; ancestor = host.Parent(ancestor))
            if (_excluded.TryGetValue(ancestor, out var record) && ReferenceEquals(record, owner)) return true;
        return false;
    }

    /// <summary>Hides <paramref name="root"/> and all of its subtree, recording nothing (a ghost's isolation).</summary>
    public void HideAll(TNode root)
    {
        var pending = new Stack<TNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (!host.IsHidden(node)) host.Hide(node);
            foreach (var child in host.Children(node)) pending.Push(child);
        }
    }

    private void HideDescendants(TNode root, Record record)
    {
        var pending = new Stack<TNode>(host.Children(root));
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (!host.IsHidden(node))
            {
                var acquisition = new Acquisition(new WeakReference<TNode>(node), host.Local(node), record);
                record.Hidden.Add(acquisition);
                _hiddenBy.AddOrUpdate(node, acquisition);
                host.Hide(node);
            }
            foreach (var child in host.Children(node)) pending.Push(child);
        }
    }

    // The nearest ancestor still excluded (inside the lifted root, or around it), if any.
    private Record? StillExcluded(TNode node)
    {
        for (var ancestor = host.Parent(node); ancestor is not null; ancestor = host.Parent(ancestor))
            if (_excluded.TryGetValue(ancestor, out var record)) return record;
        return null;
    }
}
