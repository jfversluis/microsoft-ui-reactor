using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// Identity normalization for managed visual-tree tools (spec 905 §2.11.1 rules 12 and 13). A direct view that
/// occupies a slot in a Controls layout appears in a managed walk as a Reactor bridge, a logical-only node that
/// represents it; <see cref="Resolve"/> maps it back to the view. Opt-in: Reactor never calls it on a tool's
/// behalf, and nothing changes for tools that don't call it. It normalizes identity only: it doesn't rewrite a
/// node's parent or children, and it can't add back a direct layout that a frame-based hit test omits.
/// Call it on the UI thread, like the tree it reads.
/// </summary>
public static class ReactorVisualTree
{
    /// <summary>
    /// The direct view a live Reactor bridge represents; any other node, itself (the same reference);
    /// <see langword="null"/> for <see langword="null"/> and for a retired bridge, which represents nothing live.
    /// Idempotent: a represented view is never a bridge.
    /// </summary>
    public static IVisualTreeElement? Resolve(IVisualTreeElement? node) => node is ReactorBridge bridge ? bridge.Presented : node;

    /// <summary>Whether <paramref name="node"/> is a Reactor bridge, live or retired.</summary>
    public static bool IsBridge(IVisualTreeElement? node) => node is ReactorBridge;
}
