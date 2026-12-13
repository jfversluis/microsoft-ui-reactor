using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Hosting;

/// <summary>
/// The live mount of every native the engine mounted, by object (spec 907 OW1): the host node that mounts it now. Shared
/// by every root, so a native that moves between roots is one object with one owner. The node is the mount record: an
/// entry exists while its node is live and still places the native, so a release (OW2) asks whether another node mounts
/// the object now, not whether the node that removed it was the last. A direct view holds its owner in a field; any
/// other native in a weak table, so an abandoned tree stays collectable.
/// </summary>
internal static class MountRecords
{
    private static readonly ConditionalWeakTable<object, Node> s_owners = new();

    /// <summary>The live node that mounts <paramref name="native"/>, or null.</summary>
    public static Node? Owner(object native) =>
        native is DirectView direct ? direct.MountOwner : s_owners.TryGetValue(native, out var node) ? node : null;

    // Mounts that ended in the current pass of their root, until it ends (PR #28 H5): a node unmounted before another node
    // mounts the same object in that pass (a removal reconciled first, a replace, SV5's remount) still places it in its
    // old parent until that parent's synchronization, so the new mount must detach it from there first.
    private static readonly ConditionalWeakTable<object, Node> s_retired = new();

    /// <summary>
    /// Records <paramref name="node"/> as its native's live mount. Returns the node that placed it before, if any: a live
    /// node, or one that unmounted earlier in its root's current pass. Either still places it in its old native parent.
    /// </summary>
    public static Node? Claim(Node node)
    {
        var native = node.Native!;
        PendingCollectionClears.Cancel(native);
        Node? previous;
        if (native is DirectView direct)
        {
            previous = direct.MountOwner;
            direct.MountOwner = node;
        }
        else
        {
            s_owners.TryGetValue(native, out previous);
            s_owners.AddOrUpdate(native, node);
        }
        if (previous is null && s_retired.TryGetValue(native, out var retired))
        {
            s_retired.Remove(native);
            previous = retired;
        }
        return previous is null || ReferenceEquals(previous, node) ? null : previous;
    }

    /// <summary>Ends <paramref name="node"/>'s mount, if it is still its native's live one; it is remembered until its root's pass ends.</summary>
    public static void Retire(Node node)
    {
        if (node.Native is not { } native) return;
        if (native is DirectView direct)
        {
            if (!ReferenceEquals(direct.MountOwner, node)) return;
            direct.MountOwner = null;
        }
        else if (s_owners.TryGetValue(native, out var owner) && ReferenceEquals(owner, node)) s_owners.Remove(native);
        else return;
        s_retired.AddOrUpdate(native, node);
        (node.Root.RetiredThisPass ??= []).Add(node);
    }

    /// <summary>
    /// The node that placed <paramref name="native"/> before a mount claims it: its live owner, or a mount that ended
    /// earlier in its root's pass. What <see cref="Claim"/> will return, asked before it (PR #28 N1: a handler applying
    /// the new node's modifiers hands over from this one's before its configuration and mount hooks run).
    /// </summary>
    public static Node? Previous(object native, Node claimant)
    {
        var previous = Owner(native) ?? (s_retired.TryGetValue(native, out var retired) ? retired : null);
        return ReferenceEquals(previous, claimant) ? null : previous;
    }

    /// <summary>Whether a mount of <paramref name="native"/> that ended is still remembered (its root's pass hasn't ended); for tests.</summary>
    internal static bool IsRetiredForTests(object native) => s_retired.TryGetValue(native, out _);

    /// <summary>Forgets the mounts that ended in a root's pass, once the pass (and every synchronization in it) is over.</summary>
    public static void EndPass(List<Node>? retired)
    {
        if (retired is null) return;
        foreach (var node in retired)
            if (node.Native is { } native && s_retired.TryGetValue(native, out var held) && ReferenceEquals(held, node)) s_retired.Remove(native);
    }

    /// <summary>
    /// Whether a release that <paramref name="removed"/>'s removal requested may disconnect its native now (OW2): no other
    /// node mounts the native, and Reactor owns it. Both release paths ask: the engine's, once its pass (or an exit) ends,
    /// and the deferred one, at the native's <c>Unloaded</c> (<paramref name="removed"/> null: no node may mount it).
    /// </summary>
    public static bool MayRelease(object native, Node? removed) =>
        removed is not { AppOwned: true } && (Owner(native) is not { } owner || ReferenceEquals(owner, removed));
}
