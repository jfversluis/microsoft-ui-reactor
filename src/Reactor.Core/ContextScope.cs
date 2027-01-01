
namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// Maintains the current context values during the reconciler's tree traversal.
/// Pushed on entering an element with ContextValues, popped on leaving.
/// Most recent entry for a given context wins (shadowing).
/// </summary>
internal sealed class ContextScope
{
    /// <summary>
    /// The context scope of the render under way on this thread: a component's
    /// <see cref="RenderContext.BeginRender(Action, ContextScope, IRenderOwner?)"/> records the scope it
    /// renders under, and a renderer swaps in its own around each entry. Code that resolves a context
    /// value outside a hook reads it (WinUI's built-in strings, <c>ReactorStrings</c>, upstream #1871).
    /// </summary>
    [ThreadStatic] private static ContextScope? t_current;

    internal static ContextScope? Current
    {
        get => t_current;
        set => t_current = value;
    }

    private List<(ContextBase Context, object? Value)> _stack = new();
    private long _version;

    internal void Push(IReadOnlyDictionary<ContextBase, object?> values)
    {
        foreach (var (ctx, val) in values.UnboxedEntries())
            _stack.Add((ctx, val));
        if (values.Count > 0) _everHadValues = true;
        _version++;
    }

    internal void Push(ContextBase context, object? value)
    {
        _stack.Add((context, value));
        _everHadValues = true;
        _version++;
    }

    internal void Pop(int count)
    {
        _stack.RemoveRange(_stack.Count - count, count);
        _version++;
    }

    internal T Read<T>(Context<T> context)
    {
        // Walk backward (most recent first) for shadowing
        for (int i = _stack.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_stack[i].Context, context))
                return (T)_stack[i].Value!;
        }
        return context.DefaultValue;
    }

    /// <summary>
    /// Non-generic read for memo change detection. Returns the boxed value
    /// or the boxed default if no provider exists.
    /// </summary>
    internal object? Read(ContextBase context)
    {
        for (int i = _stack.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_stack[i].Context, context))
                return _stack[i].Value;
        }
        return context.DefaultValueBoxed;
    }

    /// <summary>Entries currently on the stack.</summary>
    internal int Count => _stack.Count;
    internal bool HasEntries => _stack.Count > 0;

    internal bool HasActiveValues => _stack.Count > 0 || (_replayDepth > 0 && _everHadValues);

    /// <summary>
    /// A host snapshot is being replayed, and it (or this scope) has held a provider. Rows
    /// reused under a replay may have been built from an older snapshot, so skip checks
    /// inside it stay on.
    /// </summary>
    internal bool IsReplayingValues => _replayDepth > 0 && (_everHadValues || _stack.Count > 0);

    // A replayed snapshot (Replace) can be EMPTY because the host's last provider was
    // removed, while the row being realized was built under that provider. With an empty
    // stack a reused row that is shallow-equal would keep the removed value, so while a
    // replay is active the checks stay on (HasActiveValues, IsReplayingValues) — but only
    // once this scope has ever seen a provider, so provider-free apps pay nothing during
    // row realization.
    private int _replayDepth;
    private bool _everHadValues;

    internal long Version => _version;

    /// <summary>
    /// Advances whenever an element's own provided values change between renders (a
    /// provider added, removed or re-valued). A host snapshot records the generation it
    /// was taken at; a mismatch means some provider changed since, and the snapshot is
    /// re-taken the next time the reconciler reaches the host. Unlike a check scoped to
    /// the pass that removed the provider, this survives until the host is reached —
    /// e.g. a nested host inside a recycled row that comes back in a later pass.
    /// </summary>
    internal long ProviderGeneration { get; private set; }

    internal void BumpProviderGeneration()
    {
        var before = ProviderGeneration++;
        if (_replayGenerations.Count == 0) return;
        // A provider changed inside a replayed subtree (e.g. a reused row dropped its own
        // .Provide): the replayed stack changed, so snapshots taken under it before the
        // change are no longer current. A replay that was current moves to the new live
        // generation; one that was already stale gets a value no live generation can
        // ever equal, so nothing captured from it is treated as current afterwards.
        int top = _replayGenerations.Count - 1;
        _replayGenerations[top] = _replayGenerations[top] == before ? ProviderGeneration : _staleReplaySeq--;
    }

    // Distinct negative generations for stale replays that saw a provider change.
    // Live generations are non-negative and ContextCapture uses long.MinValue for "none".
    private long _staleReplaySeq = -1;

    // Generations of the snapshots currently being replayed (innermost last). While a
    // replay is active the live stack IS that snapshot, so a nested host captured from it
    // must record the snapshot's generation — not the current one, which would mark
    // possibly-outdated replayed values as current.
    private readonly List<long> _replayGenerations = new();

    /// <summary>
    /// The generation the live stack's contents correspond to: the replayed snapshot's
    /// while a replay is active, otherwise <see cref="ProviderGeneration"/>.
    /// </summary>
    internal long SnapshotGeneration
        => _replayGenerations.Count > 0 ? _replayGenerations[^1] : ProviderGeneration;

    /// <summary>Appends the live stack to <paramref name="target"/>.</summary>
    internal void CopyTo(List<(ContextBase Context, object? Value)> target) => target.AddRange(_stack);

    /// <summary>Makes the live stack a copy of <paramref name="count"/> entries of <paramref name="source"/>.</summary>
    internal void Load(List<(ContextBase Context, object? Value)> source, int start, int count)
    {
        _stack.Clear();
        _stack.AddRange(global::System.Runtime.InteropServices.CollectionsMarshal.AsSpan(source).Slice(start, count));
        _version++;
    }

    internal void Clear() => _stack.Clear();

    internal (ContextBase Context, object? Value)[] Snapshot()
        => _stack.Count == 0 ? [] : _stack.ToArray();

    /// <summary>
    /// True when the live stack holds exactly <paramref name="snapshot"/>: same contexts,
    /// same value instances. Lets a refresh keep the existing snapshot array instead of
    /// allocating a new one on every reconcile of the host.
    /// </summary>
    internal bool Matches((ContextBase Context, object? Value)[] snapshot)
    {
        if (_stack.Count != snapshot.Length) return false;
        for (int i = 0; i < _stack.Count; i++)
        {
            if (!ReferenceEquals(_stack[i].Context, snapshot[i].Context)
                || !ReferenceEquals(_stack[i].Value, snapshot[i].Value))
                return false;
        }
        return true;
    }

    /// <summary>
    /// True when the live stack is a positional prefix of <paramref name="snapshot"/>
    /// (same contexts, equal values). The traversal pushes providers along the path,
    /// so at any ancestor of the node that took the snapshot the live stack is a
    /// prefix of it unless a provider at or above that ancestor changed value or was
    /// added. A <em>removed</em> provider leaves a shorter stack that is still a prefix,
    /// so callers must detect removal separately (see
    /// <see cref="ProviderGeneration"/>).
    /// </summary>
    internal bool IsPrefixOf((ContextBase Context, object? Value)[] snapshot)
    {
        if (_stack.Count > snapshot.Length) return false;
        for (int i = 0; i < _stack.Count; i++)
        {
            if (!ReferenceEquals(_stack[i].Context, snapshot[i].Context)
                || !Equals(_stack[i].Value, snapshot[i].Value))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Replaces the live stack with <paramref name="snapshot"/> and returns the stack it
    /// displaced, which the caller must hand back to <see cref="Restore"/>. Replacing
    /// (rather than pushing on top) keeps a re-entrant realization from observing the
    /// providers of whatever subtree the traversal happened to be in.
    /// </summary>
    internal List<(ContextBase Context, object? Value)> Replace((ContextBase Context, object? Value)[] snapshot)
        => Replace(snapshot, SnapshotGeneration);

    /// <summary>
    /// Replaces the live stack with <paramref name="snapshot"/>, recording the provider
    /// generation it was taken at (see <see cref="SnapshotGeneration"/>), and returns the
    /// displaced stack for <see cref="Restore"/>. Replaying an outdated snapshot gets a
    /// fresh token that no live generation and no other replay can ever equal, so a
    /// snapshot taken from it is never treated as current — not after the replay, and not
    /// by a later replay of the same outdated snapshot.
    /// </summary>
    /// <param name="snapshot">The provider entries to replay.</param>
    /// <param name="generation">The <see cref="ProviderGeneration"/> <paramref name="snapshot"/> was taken at.</param>
    internal List<(ContextBase Context, object? Value)> Replace((ContextBase Context, object? Value)[] snapshot, long generation)
    {
        var previous = _stack;
        _stack = new List<(ContextBase Context, object? Value)>(snapshot);
        _replayGenerations.Add(generation == ProviderGeneration ? generation : _staleReplaySeq--);
        _replayDepth++;
        _version++;
        return previous;
    }

    internal void Restore(List<(ContextBase Context, object? Value)> previous)
    {
        _stack = previous;
        _replayGenerations.RemoveAt(_replayGenerations.Count - 1);
        _replayDepth--;
        _version++;
    }
}
