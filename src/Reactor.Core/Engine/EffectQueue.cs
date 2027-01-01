namespace Microsoft.UI.Reactor.Core;

/// <summary>A component whose effects wait in an <see cref="EffectQueue{TEntry}"/>, and the render that queued them.</summary>
internal interface IQueuedEffect
{
    ComponentNode Node { get; }

    /// <summary>What <see cref="EffectQueue{TEntry}.BeginRender"/> returned for the render that queued the entry.</summary>
    int Render { get; }
}

/// <summary>
/// The order component effects run in, for every renderer (spec 901 §13.8, upstream #1918/#1959). A render
/// queues its component once it has rendered, before its output is reconciled, and the queue runs after the
/// commit in that order: a parent before its children, siblings in the order they rendered. A component that
/// renders again before the queue runs moves to its latest render's place; its earlier entry is skipped.
/// What an entry records besides its node, and what runs it, is the renderer's.
/// </summary>
internal sealed class EffectQueue<TEntry> where TEntry : struct, IQueuedEffect
{
    private readonly List<TEntry> _entries = new();

    /// <summary>
    /// Called when <paramref name="node"/> starts a render attempt (the hot-reload retry is a second one): the
    /// effects an earlier render queued don't run any more. Returns the number its entry will carry.
    /// </summary>
    internal static int BeginRender(ComponentNode node)
    {
        node.QueuedEffect = -1;
        return ++node.Renders;
    }

    /// <summary>
    /// Whether the render numbered <paramref name="render"/> is <paramref name="node"/>'s latest and left effects
    /// pending: a render effect can have rendered the component again, and then the effects belong to that render.
    /// </summary>
    internal static bool ShouldQueue(ComponentNode node, int render)
        => node.Renders == render && node.RenderContext is { HasPendingEffects: true };

    internal int Count => _entries.Count;

    internal TEntry this[int index] => _entries[index];

    /// <summary>Appends <paramref name="entry"/>, which <see cref="ShouldQueue"/> accepted.</summary>
    internal void Add(in TEntry entry)
    {
        entry.Node.QueuedEffect = _entries.Count;
        _entries.Add(entry);
    }

    /// <summary><see cref="ShouldQueue"/>, then <see cref="Add"/>. Returns whether it queued.</summary>
    internal bool TryAdd(in TEntry entry)
    {
        if (!ShouldQueue(entry.Node, entry.Render)) return false;
        Add(entry);
        return true;
    }

    /// <summary>Whether the entry at <paramref name="index"/> is its node's latest, the one that runs.</summary>
    internal bool IsCurrent(int index) => _entries[index].Node.QueuedEffect == index;

    /// <summary>Empties the queue, trimming a backing list that grew past <paramref name="keptCapacity"/>.</summary>
    internal void Clear(int keptCapacity = int.MaxValue)
    {
        _entries.Clear();
        if (_entries.Capacity > keptCapacity) _entries.Capacity = 0;
    }
}
