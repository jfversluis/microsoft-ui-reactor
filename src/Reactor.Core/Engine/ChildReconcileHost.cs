namespace Microsoft.UI.Reactor.Core;

/// <summary>
/// A renderer's view of one container's live native children, as the child reconciler edits them.
/// WinUI wraps a panel's <c>UIElementCollection</c>; MAUI wraps a layout's child list.
/// </summary>
/// <typeparam name="TNative">The renderer's native control type.</typeparam>
internal interface IChildList<TNative> where TNative : class
{
    int Count { get; }
    TNative Get(int index);
    void Insert(int index, TNative element);
    void RemoveAt(int index);

    /// <summary>Moves the child at <paramref name="oldIndex"/> so it ends up at <paramref name="newIndex"/>.</summary>
    void Move(int oldIndex, int newIndex);

    void Replace(int index, TNative element);

    int IndexOf(TNative element)
    {
        for (int i = 0; i < Count; i++)
        {
            if (ReferenceEquals(Get(i), element))
                return i;
        }
        return -1;
    }
}

internal static class ChildListExtensions
{
    /// <summary>
    /// Puts <paramref name="newControl"/> in the slot <paramref name="oldControl"/> held at
    /// <paramref name="index"/>, after <paramref name="oldControl"/> was unmounted. An unmount
    /// can detach the control itself (Win2D's <c>RemoveFromVisualTree</c> does), and replacing
    /// by index would then remove the next sibling, or throw when it was last, so this inserts
    /// into the gap instead.
    /// </summary>
    internal static void ReplaceUnmounted<TNative>(this IChildList<TNative> children, int index, TNative oldControl, TNative newControl)
        where TNative : class
    {
        if (index < children.Count && ReferenceEquals(children.Get(index), oldControl))
            children.Replace(index, newControl);
        else
            children.Insert(index, newControl);
    }
}

/// <summary>
/// Everything the framework-neutral child reconciler (spec 901) needs from a renderer: mounting,
/// updating and unmounting children, and the renderer's skip, transition and animation policy.
/// Implemented by a <c>struct</c> and passed through a generic constraint, so the JIT specializes
/// the reconciler for each renderer and these calls are direct, not interface dispatch.
/// </summary>
/// <typeparam name="TElement">The renderer's element base type.</typeparam>
/// <typeparam name="TNative">The renderer's native control type.</typeparam>
internal interface IChildReconcileHost<TElement, TNative> : IDirtyPathProbe<TNative>
    where TElement : ReactorElement
    where TNative : class
{
    // ── Mount / update / unmount ───────────────────────────────────────────

    /// <summary>Mounts <paramref name="element"/>, or returns null when it produces no control.</summary>
    TNative? Mount(TElement element, Action requestRerender);

    /// <summary>
    /// Updates <paramref name="control"/> from <paramref name="oldElement"/> to
    /// <paramref name="newElement"/>. Returns a replacement control when the update had to remount,
    /// with <paramref name="unmountedByUpdate"/> telling whether the old control was already unmounted.
    /// <paramref name="childIndex"/> is the child's index in the new child list (WinUI staggers an
    /// update's implicit transitions by it).
    /// </summary>
    TNative? UpdateChildTracked(TElement oldElement, TElement newElement, TNative control, Action requestRerender, out bool unmountedByUpdate, int childIndex);

    void UnmountChild(TNative control);

    /// <summary>Whether <paramref name="newElement"/> can update the control <paramref name="oldElement"/> mounted.</summary>
    bool CanUpdate(TElement oldElement, TElement newElement);

    // ── Skip policy ────────────────────────────────────────────────────────

    /// <summary>Whether an unchanged child may skip its update entirely.</summary>
    bool CanSkipUpdate(TElement oldElement, TElement newElement);

    /// <summary>Hot reload is forcing a render through every wrapper (no structural skip).</summary>
    bool ForceFullRenderActive { get; }

    /// <summary>Whether <paramref name="newElement"/> must render even though it is unchanged.</summary>
    bool ForceRenderThroughWrapper(TElement newElement);

    /// <summary>
    /// Whether a skip has to ask <see cref="ShouldDeclineSkip(TNative, TElement)"/>: a consumer below a
    /// skipped child may read a different context value in this pass (WinUI: a provider or theme
    /// on the current path changed, or a snapshot is being replayed).
    /// </summary>
    bool MayHaveChangedContext { get; }

    /// <summary>Whether the container <paramref name="control"/> must not take a structural skip of its children.</summary>
    bool ShouldDeclineSkip(TNative control);

    /// <summary>
    /// Whether the skip of <paramref name="skipped"/>, which mounted <paramref name="control"/>, must
    /// be declined because a consumer below it needs the pass.
    /// </summary>
    bool ShouldDeclineSkip(TNative control, TElement skipped);

    /// <summary>
    /// Whether <paramref name="child"/>, reference-equal to the child it mounted, would still need
    /// the full walk's skip arm (to refresh its callbacks, say), so a dirty-only visit of its
    /// container must fall back to the full walk.
    /// </summary>
    bool NeedsFullWalkWhenSkipped(TElement child);

    /// <summary>
    /// Whether a skipped child still needs <see cref="RefreshSkippedChildState"/> (for example to
    /// point its event trampolines at the new render's callbacks).
    /// </summary>
    bool NeedsRefreshOnSkip(TElement oldElement, TElement newElement);

    void RefreshSkippedChildState(TNative control, TElement oldElement, TElement newElement);

    /// <summary>Diagnostics: <paramref name="count"/> children were skipped.</summary>
    void CountSkipped(int count);

    /// <summary>Diagnostics: a container's children were visited dirty-only (the same children array).</summary>
    void CountDirtyOnlyPass();

    /// <summary>
    /// A memoizing producer's structural hint (spec 034 §C): when it names exactly which indices of
    /// <paramref name="newChildren"/> differ from <paramref name="oldChildren"/> and every other index
    /// is reference-equal and needs no re-resolution, returns those indices.
    /// </summary>
    bool TryGetChangedIndices(TElement[] oldChildren, TElement[] newChildren, out int[] changedIndices);

    // ── Pending work below unchanged children ──────────────────────────────

    DirtyChildIndices ResolveDirtyChildIndices(TNative? parentControl, IChildList<TNative> children);

    // ── Exit transitions ───────────────────────────────────────────────────

    /// <summary>Whether any control anywhere is playing an exit transition.</summary>
    bool HasExitingControls { get; }

    bool HoldsExitingControlIn(IChildList<TNative> children);

    bool IsExiting(TNative control);

    void RemoveChildWithExitTransition(IChildList<TNative> children, int index);

    /// <summary>
    /// Replaces the child at <paramref name="index"/> with <paramref name="newControl"/>. Returns
    /// true when an exit transition re-inserted the old control right after it (the list grew by one).
    /// </summary>
    bool ReplaceChildWithExitTransition(IChildList<TNative> children, int index, TNative newControl);

    // ── Keys ───────────────────────────────────────────────────────────────

    /// <summary>The key of the element <paramref name="control"/> renders, when the renderer tracks it.</summary>
    bool TryGetMountedKey(TNative control, out string? key);

    void ReportDuplicateSiblingKeys(TElement[] children, TNative? parentControl);

    // ── Filtering ──────────────────────────────────────────────────────────

    /// <summary>Whether <paramref name="element"/> renders nothing and is dropped from the child list.</summary>
    bool IsEmpty(TElement element);

    // ── Ambient animation (spec 042 §6) ────────────────────────────────────

    /// <summary>Whether an ambient animation transaction is active for this reconcile.</summary>
    bool HasAmbientAnimation { get; }

    /// <summary>A child was mounted and inserted under an ambient transaction.</summary>
    void OnInsertedUnderAmbient(TNative control, TElement element);

    /// <summary>A child was moved under an ambient transaction.</summary>
    void OnMovedUnderAmbient(TNative control);
}

/// <summary>Whether a control lies on the path to a component that updated its own state.</summary>
internal interface IDirtyPathProbe<TNative> where TNative : class
{
    bool IsOnDirtyAncestorPath(TNative control);
}

/// <summary>
/// The indices of a container's children that lead to a component which updated its own state,
/// resolved once per container reconcile. The child-skip arms of the reconciler must descend into
/// these even when their elements are unchanged. <c>default</c> is the common case: no such child.
/// </summary>
internal readonly struct DirtyChildIndices
{
    // The single dirty index plus one, so that default(DirtyChildIndices) names no index.
    private readonly int _indexPlusOne;
    private readonly int[]? _indices;
    private readonly bool _probeEachChild;

    private DirtyChildIndices(int indexPlusOne, int[]? indices, bool probeEachChild)
    {
        _indexPlusOne = indexPlusOne;
        _indices = indices;
        _probeEachChild = probeEachChild;
    }

    /// <summary>
    /// The dirty children could not be located by index, so each skip-eligible child's control
    /// has to be checked against the dirty-ancestor path instead.
    /// </summary>
    internal static DirtyChildIndices ProbeEachChild => new(0, null, probeEachChild: true);

    internal static DirtyChildIndices At(int index) => new(index + 1, null, probeEachChild: false);

    /// <summary>Several dirty children. Sorts <paramref name="indices"/> in place so lookups can binary-search them.</summary>
    internal static DirtyChildIndices AtAll(int[] indices)
    {
        Array.Sort(indices);
        return new(0, indices, probeEachChild: false);
    }

    /// <summary>True when no child of the container leads to pending work.</summary>
    internal bool IsEmpty => _indexPlusOne == 0 && _indices is null && !_probeEachChild;

    /// <summary>
    /// The dirty indices in ascending order, or <see langword="null"/> for
    /// <see cref="ProbeEachChild"/>. Empty when nothing is dirty.
    /// </summary>
    internal int[]? ToIndices() =>
        _probeEachChild ? null
        : _indexPlusOne != 0 ? [_indexPlusOne - 1]
        : _indices ?? [];

    /// <summary>
    /// Whether the child at <paramref name="panelIndex"/> leads to a self-triggered component.
    /// Only <see cref="ProbeEachChild"/> reads the child's control; it stores it in
    /// <paramref name="control"/> so the caller does not read it twice.
    /// </summary>
    internal bool Contains<TNative, TProbe>(int panelIndex, IChildList<TNative> children, TProbe probe, ref TNative? control)
        where TNative : class
        where TProbe : IDirtyPathProbe<TNative>
        => Contains(panelIndex, panelIndex, children, probe, ref control);

    /// <summary>
    /// As the overload above, for a child whose index when this was resolved
    /// (<paramref name="resolvedIndex"/>) differs from where its control sits now
    /// (<paramref name="liveIndex"/>).
    /// </summary>
    internal bool Contains<TNative, TProbe>(int resolvedIndex, int liveIndex, IChildList<TNative> children, TProbe probe, ref TNative? control)
        where TNative : class
        where TProbe : IDirtyPathProbe<TNative>
    {
        if (_indexPlusOne != 0)
            return resolvedIndex == _indexPlusOne - 1;
        if (_indices is not null)
            return Array.BinarySearch(_indices, resolvedIndex) >= 0;
        if (!_probeEachChild || (uint)liveIndex >= (uint)children.Count)
            return false;
        return probe.IsOnDirtyAncestorPath(control ??= children.Get(liveIndex));
    }

    public override string ToString() =>
        _indexPlusOne != 0 ? $"At({_indexPlusOne - 1})"
        : _indices is not null ? $"AtAll({string.Join(",", _indices)})"
        : _probeEachChild ? nameof(ProbeEachChild)
        : "None";
}
