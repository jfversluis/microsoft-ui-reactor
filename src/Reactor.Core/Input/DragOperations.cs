namespace Microsoft.UI.Reactor.Input;

/// <summary>
/// Drag-and-drop operation flags. Source declares what it allows via
/// <c>ElementExtensions.OnDragStart</c>; target negotiates the final
/// operation by setting <c>DragTargetArgs.AcceptedOperation</c>.
/// </summary>
[Flags]
public enum DragOperations
{
    /// <summary>No operation — used to reject a drop.</summary>
    None = 0,
    /// <summary>Copy the payload, leaving the source intact.</summary>
    Copy = 1 << 0,
    /// <summary>Move the payload — source should remove the item on successful drop.</summary>
    Move = 1 << 1,
    /// <summary>Create a link/reference to the payload.</summary>
    Link = 1 << 2,
    /// <summary>Any of Copy, Move, or Link.</summary>
    All = Copy | Move | Link,
}

/// <summary>
/// Delivered to the source's <c>onEnd</c> callback when the drag concludes. Distinguishes
/// successful completion from cancellation, and identifies the final operation the
/// target accepted so the source can apply the matching side-effect (e.g. remove on Move).
/// </summary>
/// <param name="CompletedOperation">Final operation negotiated with the target, or <see cref="DragOperations.None"/> on cancellation.</param>
/// <param name="WasCancelled">True when the drag was cancelled (ESC key, dropped outside any valid target, system abort).</param>
public readonly record struct DragEndContext(
    DragOperations CompletedOperation,
    bool WasCancelled);

/// <summary>
/// Negotiation helpers shared by the reconciler and tests.
/// </summary>
public static class DragOperationNegotiation
{
    /// <summary>
    /// Returns the first of <see cref="DragOperations.Move"/> / <see cref="DragOperations.Copy"/>
    /// / <see cref="DragOperations.Link"/> that both source and target agree on. The preference
    /// order (Move before Copy before Link) matches the Windows shell's default.
    /// </summary>
    public static DragOperations Negotiate(DragOperations source, DragOperations target)
    {
        var intersection = source & target;
        if ((intersection & DragOperations.Move) != 0) return DragOperations.Move;
        if ((intersection & DragOperations.Copy) != 0) return DragOperations.Copy;
        if ((intersection & DragOperations.Link) != 0) return DragOperations.Link;
        return DragOperations.None;
    }
}
