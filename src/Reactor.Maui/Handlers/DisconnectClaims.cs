using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>Why a view's handler is held (spec 907 OW6). Recorded for diagnostics and tests, never for precedence.</summary>
internal enum ClaimKind
{
    /// <summary>A retained <c>XamlHost</c> hosts the view (spec 907 OW3).</summary>
    Retained,
    /// <summary>A drag from the view is in flight (spec 906 DD5).</summary>
    DragSource,
    /// <summary>A drag visits the view as a drop target.</summary>
    DropVisit,
    /// <summary>A platform drop delegate holds the view until the drag's native end.</summary>
    DropHold,
}

/// <summary>
/// One counted record per view of everything that holds its handler through MAUI's disconnect walks (spec 907 OW6): a
/// retained host, a drag's source, a drop target's visit or hold. The first claim of any kind snapshots the view's
/// <c>HandlerDisconnectPolicy</c> (whether it was set, and its value) and sets <c>Manual</c>, which MAUI's
/// <c>DisconnectHandlers</c> skips with its subtree; later claims only count. No claim ends another's. The last end
/// restores the snapshot, then carries out a release that reached the view while it was claimed, only if Reactor owns the
/// view and no node mounts it now (OW2): a view an app owns is never released, whichever claim ended last.
/// </summary>
internal sealed class DisconnectClaims
{
    [ThreadStatic] private static Dictionary<View, DisconnectClaims>? t_claims;

    private readonly int[] _kinds = new int[4];

    private DisconnectClaims(View view, Node? node)
    {
        PolicyWasSet = view.IsSet(HandlerProperties.DisconnectPolicyProperty);
        PriorPolicy = HandlerProperties.GetDisconnectPolicy(view);
        Node = node;
    }

    /// <summary>The live claims, of every kind.</summary>
    public int Count { get; private set; }

    /// <summary>Whether the view's policy was set when the first claim took the snapshot.</summary>
    public bool PolicyWasSet { get; }

    /// <summary>The view's policy when the first claim took the snapshot.</summary>
    public HandlerDisconnectPolicy PriorPolicy { get; }

    /// <summary>A Reactor release reached the view while it was claimed (spec 906 DD5); carried out at the last end.</summary>
    public bool Released { get; set; }

    /// <summary>The node that mounted the view when it was first claimed: its unmount is a release too (a direct ancestor's).</summary>
    public Node? Node { get; private set; }

    /// <summary>A retained host claimed the view (diagnostics; the release decision is <see cref="MountRecords.MayRelease"/>'s).</summary>
    public bool AppOwned { get; private set; }

    public int CountOf(ClaimKind kind) => _kinds[(int)kind];

    /// <summary>The live drag claims (a source, visits and holds): what 4e-1's lease counted.</summary>
    public int DragCount => _kinds[(int)ClaimKind.DragSource] + _kinds[(int)ClaimKind.DropVisit] + _kinds[(int)ClaimKind.DropHold];

    /// <summary>The view's claims, or null when nothing holds it.</summary>
    public static DisconnectClaims? Of(View view) => t_claims is { } claims && claims.TryGetValue(view, out var record) ? record : null;

    /// <summary>Every claimed view on this thread; for <see cref="DragSessions.NoteRelease"/>.</summary>
    internal static IEnumerable<KeyValuePair<View, DisconnectClaims>> All =>
        t_claims is { Count: > 0 } claims ? claims : (KeyValuePair<View, DisconnectClaims>[])[];

    /// <summary>Takes a claim on <paramref name="view"/>; the first snapshots its policy and sets <c>Manual</c>.</summary>
    public static void Take(View view, ClaimKind kind, Node? node)
    {
        var claims = t_claims ??= new(ReferenceEqualityComparer.Instance);
        if (!claims.TryGetValue(view, out var record))
        {
            record = new DisconnectClaims(view, node);
            claims[view] = record;
            HandlerProperties.SetDisconnectPolicy(view, HandlerDisconnectPolicy.Manual);
        }
        else record.Node ??= node;
        if (kind == ClaimKind.Retained) record.AppOwned = true;
        record._kinds[(int)kind]++;
        record.Count++;
    }

    /// <summary>
    /// Ends one claim of <paramref name="kind"/>. The last restores the snapshot and releases the view if a release
    /// reached it meanwhile and Reactor owns it.
    /// </summary>
    public static void End(View view, ClaimKind kind)
    {
        if (Of(view) is not { } record || record._kinds[(int)kind] == 0) return;
        record._kinds[(int)kind]--;
        if (--record.Count > 0) return;
        t_claims!.Remove(view);
        if (record.PolicyWasSet) HandlerProperties.SetDisconnectPolicy(view, record.PriorPolicy);
        else view.ClearValue(HandlerProperties.DisconnectPolicyProperty);
        // A release held back now reaches the view (RemovedViews defers it to Unloaded if still loaded). The node says so
        // too when the release came through an ancestor Reactor's walk can't see through (a direct layout). OW2 decides:
        // never a view another node mounts now, never one an app owns (its mounting node is app-owned).
        if ((record.Released || record.Node is { Unmounted: true }) && MountRecords.MayRelease(view, record.Node))
            RemovedViews.Release(view);
    }

    internal static void ResetForTests() => t_claims?.Clear();
}
