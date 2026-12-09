using Microsoft.UI.Reactor.Hosting;
using System.Runtime.CompilerServices;
using MauiBehavior = Microsoft.Maui.Controls.Behavior;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// The behaviors Reactor attached to a view or page (spec 907 §4.1). Kept per native, not per node, so a view another node
/// takes over (a move, a recycled cell) keeps the behaviors whose identity both declarations share (BH1, BH7). Behaviors
/// the app added itself are never touched (BH2).
/// </summary>
internal static class ReactorBehaviors
{
    /// <summary>A behavior's identity: its key, or its type and its occurrence among the unkeyed ones of that type (BH1).</summary>
    internal readonly record struct Identity(Type Type, string? Key, int Occurrence);

    internal readonly record struct Attached(Identity Id, MauiBehavior Behavior);

    private sealed class State
    {
        public List<Attached> Items { get; set; } = [];
    }

    private static readonly ConditionalWeakTable<VisualElement, State> States = new();

    /// <summary>The behaviors Reactor attached to <paramref name="target"/>, in declaration order (tests and the journal).</summary>
    internal static Attached[] Of(VisualElement target) =>
        States.TryGetValue(target, out var state) ? [.. state.Items] : [];

    /// <summary>
    /// Brings <paramref name="target"/>'s Reactor behaviors to <paramref name="declared"/>: one whose identity is gone is
    /// removed (its <c>OnDetachingFrom</c> runs), one that stays is kept and, with <paramref name="update"/>, updated in
    /// place (BH5), and a new one is created, updated, then inserted after the declaration before it (BH2).
    /// </summary>
    public static void Reconcile(VisualElement target, DeclaredBehaviors? declared, bool update)
    {
        States.TryGetValue(target, out var state);
        if (declared is null && state is null) return;
        var items = declared?.Items ?? [];
        var ids = Identities(items);
        var attached = state?.Items ?? [];
        var behaviors = target.Behaviors;

        // Gone first, so a replaced unkeyed behavior (BH1's insertion case) detaches before its successor attaches.
        for (var i = attached.Count - 1; i >= 0; i--)
        {
            if (Array.IndexOf(ids, attached[i].Id) >= 0) continue;
            var gone = attached[i].Behavior;
            attached.RemoveAt(i);
            behaviors.Remove(gone);
        }

        if (items.Length > 0 && state is null)
        {
            state = new State { Items = attached };
            States.AddOrUpdate(target, state);
        }

        var ordered = new List<Attached>(items.Length);
        MauiBehavior? previous = null;
        try
        {
            for (var i = 0; i < items.Length; i++)
            {
                var kept = Find(attached, ids[i]);
                if (kept is { } existing)
                {
                    if (update) items[i].Update(existing.Behavior);
                    ordered.Add(existing);
                    previous = existing.Behavior;
                    continue;
                }
                var created = items[i].Create();
                items[i].Update(created);
                var index = previous is not null ? behaviors.IndexOf(previous) + 1 : FirstIndex(behaviors, attached);
                if (index <= 0 && previous is not null) index = behaviors.Count;
                behaviors.Insert(Math.Min(index, behaviors.Count), created);
                var entry = new Attached(ids[i], created);
                attached.Add(entry);
                ordered.Add(entry);
                previous = created;
            }
        }
        finally
        {
            // What is attached now, declaration order first (a failed create or update leaves the rest as they were).
            foreach (var entry in attached)
                if (!ordered.Contains(entry)) ordered.Add(entry);
            if (ordered.Count == 0) States.Remove(target);
            else if (state is not null) state.Items = ordered;
        }
    }

    /// <summary>Detaches every behavior Reactor attached to <paramref name="target"/> (BH3: the view leaves Reactor).</summary>
    public static void DetachAll(VisualElement target) => Reconcile(target, null, update: false);

    // PR #31 M2: the first mounts in flight that attach behaviors, innermost last.
    [ThreadStatic] private static List<(Node Node, VisualElement Target, Attached[]? Before)>? t_mounts;

    /// <summary>A mount without a takeover's journal is about to attach behaviors to <paramref name="target"/>.</summary>
    internal static void BeginMount(Node node, VisualElement target) => (t_mounts ??= []).Add((node, target, Snapshot(target)));

    /// <summary>
    /// The engine has <paramref name="node"/>'s mount: on success the record is dropped; on failure the behaviors it
    /// attached are removed and any it removed come back (an app-owned view outlives the failed mount).
    /// </summary>
    internal static void EndMount(Node node, bool failed, ref List<Exception>? errors)
    {
        if (t_mounts is not { Count: > 0 } mounts) return;
        for (var i = mounts.Count - 1; i >= 0; i--)
        {
            if (!ReferenceEquals(mounts[i].Node, node)) continue;
            var (_, target, before) = mounts[i];
            mounts.RemoveAt(i);
            if (!failed) continue;
            try
            {
                Restore(target, before);
            }
            catch (Exception ex)
            {
                (errors ??= []).Add(ex);
            }
        }
    }

    /// <summary>What a takeover's journal restores if the mount fails (spec 907 §3.8.2 item 21).</summary>
    internal static Attached[]? Snapshot(VisualElement target) =>
        States.TryGetValue(target, out var state) ? [.. state.Items] : null;

    /// <summary>
    /// Undoes a failed takeover's behavior changes: the behaviors it attached are removed and the ones it removed come back
    /// (the same instances, in their order after the ones still attached).
    /// </summary>
    internal static void Restore(VisualElement target, Attached[]? snapshot)
    {
        var before = snapshot ?? [];
        var now = Of(target);
        var behaviors = target.Behaviors;
        foreach (var entry in now)
            if (Array.IndexOf(before, entry) < 0) behaviors.Remove(entry.Behavior);
        foreach (var entry in before)
            if (!behaviors.Contains(entry.Behavior)) behaviors.Add(entry.Behavior);
        if (before.Length == 0) States.Remove(target);
        else States.AddOrUpdate(target, new State { Items = [.. before] });
    }

    private static Identity[] Identities(BehaviorDeclaration[] items)
    {
        if (items.Length == 0) return [];
        var ids = new Identity[items.Length];
        Dictionary<Type, int>? occurrences = null;
        for (var i = 0; i < items.Length; i++)
        {
            var type = items[i].BehaviorType;
            if (items[i].Key is { } key)
            {
                ids[i] = new Identity(type, key, 0);
                continue;
            }
            occurrences ??= [];
            occurrences.TryGetValue(type, out var n);
            occurrences[type] = n + 1;
            ids[i] = new Identity(type, null, n);
        }
        return ids;
    }

    private static Attached? Find(List<Attached> attached, Identity id)
    {
        foreach (var entry in attached)
            if (entry.Id == id) return entry;
        return null;
    }

    // A first declaration that is new goes before the Reactor behaviors already attached; with none, after the app's.
    private static int FirstIndex(IList<MauiBehavior> behaviors, List<Attached> attached)
    {
        var first = behaviors.Count;
        foreach (var entry in attached)
        {
            var index = behaviors.IndexOf(entry.Behavior);
            if (index >= 0 && index < first) first = index;
        }
        return first;
    }
}
