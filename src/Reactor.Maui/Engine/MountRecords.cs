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

    /// <summary>Records <paramref name="node"/> as its native's live mount; returns another node that mounted it, if live.</summary>
    public static Node? Claim(Node node)
    {
        var native = node.Native!;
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
        return previous is null || ReferenceEquals(previous, node) ? null : previous;
    }

    /// <summary>Ends <paramref name="node"/>'s mount, if it is still its native's live one.</summary>
    public static void Retire(Node node)
    {
        if (node.Native is not { } native) return;
        if (native is DirectView direct)
        {
            if (ReferenceEquals(direct.MountOwner, node)) direct.MountOwner = null;
        }
        else if (s_owners.TryGetValue(native, out var owner) && ReferenceEquals(owner, node)) s_owners.Remove(native);
    }

    /// <summary>
    /// Whether a release that <paramref name="removed"/>'s removal requested may disconnect its native now (OW2): no other
    /// node mounts the native, and Reactor owns it. Both release paths ask: the engine's, once its pass (or an exit) ends,
    /// and the deferred one, at the native's <c>Unloaded</c> (<paramref name="removed"/> null: no node may mount it).
    /// </summary>
    public static bool MayRelease(object native, Node? removed) =>
        removed is not { AppOwned: true } && (Owner(native) is not { } owner || ReferenceEquals(owner, removed));
}
