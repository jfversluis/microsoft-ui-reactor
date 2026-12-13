using System.Runtime.CompilerServices;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Keeps an event handler alive as long as the object whose event it subscribes to (spec 907 WG8). Some controls raise
/// their events through a <c>WeakEventManager</c> (the toolkit's <c>Expander.ExpandedChanged</c>), which holds a
/// handler only weakly: a lambda subscribed to it is collected with nothing else referencing it, and the event stops
/// reaching the element. Generated wrappers subscribe through <see cref="Hold"/>.
/// </summary>
public static class HeldHandlers
{
    private static readonly ConditionalWeakTable<object, List<Delegate>> s_held = [];

    /// <summary>Returns <paramref name="handler"/>, held until <paramref name="owner"/> is collected.</summary>
    public static T Hold<T>(object owner, T handler) where T : Delegate
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(handler);
        var held = s_held.GetValue(owner, static _ => []);
        lock (held) held.Add(handler);
        return handler;
    }
}
