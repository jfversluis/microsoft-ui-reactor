using Microsoft.UI.Reactor.Maui.Hosting;

namespace Microsoft.UI.Reactor.Maui;

public static partial class Factories
{
    /// <summary>
    /// Hosts a MAUI view in the tree (spec 907 §3.1; WinUI's <c>XamlHost</c>). <paramref name="factory"/> runs once per
    /// mount; <paramref name="updater"/> runs after creation and on every render whose element differs from the last.
    /// Reactor owns the view and releases it at unmount; <c>.Retain()</c> makes it the app's. Two hosts update in place
    /// only when their <paramref name="typeKey"/>s match.
    /// </summary>
    public static XamlHostElement XamlHost(Func<View> factory, Action<View>? updater = null, string? typeKey = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        return new XamlHostElement(factory, null, updater) { TypeKey = typeKey };
    }

    /// <summary>
    /// Hosts the app's own view (spec 907 XH10): the app owns it, so Reactor never releases it. Compared by reference on
    /// every render: another instance unmounts this one and hosts that one.
    /// </summary>
    public static XamlHostElement XamlHost(View view, string? typeKey = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        return new XamlHostElement(null, view, null) { TypeKey = typeKey, Retain = true };
    }

    /// <summary>
    /// Hosts a MAUI view with typed props (spec 907 §3.1): <paramref name="factory"/> runs once per mount and receives a
    /// live context for native events; <paramref name="update"/> runs after creation and whenever the props change.
    /// </summary>
    public static XamlHostElement<TView, TProps> XamlHost<TView, TProps>(
        TProps props, Func<XamlHostContext<TProps>, TView> factory, Action<TView, TProps>? update = null, string? typeKey = null)
        where TView : View
    {
        ArgumentNullException.ThrowIfNull(factory);
        return new XamlHostElement<TView, TProps>(props, factory, update) { TypeKey = typeKey };
    }
}

public static partial class ViewElementExtensions
{
    /// <summary>
    /// The factory returns a view the app keeps (spec 907 XH3): Reactor detaches it at unmount and never releases it, and
    /// MAUI's own disconnect walks skip it while Reactor hosts it. The factory still runs once per mount.
    /// </summary>
    public static T Retain<T>(this T element) where T : XamlHostElementBase => element with { Retain = true };

    /// <summary>Runs <paramref name="action"/> once per native view, at its mount, after the modifiers (spec 907 OM1).</summary>
    public static T OnMount<T>(this T element, Action<View> action) where T : ViewElement =>
        Modify(element, m => m with { OnMount = action });

    /// <summary>Adds <paramref name="action"/> after the element's existing mount action.</summary>
    public static T OnMountAdd<T>(this T element, Action<View> action) where T : ViewElement =>
        Modify(element, m => m with { OnMount = Compose(m.OnMount, action) });

    /// <summary>Runs <paramref name="action"/> once, when the native view leaves Reactor, before its release (spec 907 OM1).</summary>
    public static T OnUnmount<T>(this T element, Action<View> action) where T : ViewElement =>
        Modify(element, m => m with { OnUnmount = action });

    /// <summary>Adds <paramref name="action"/> after the element's existing unmount action.</summary>
    public static T OnUnmountAdd<T>(this T element, Action<View> action) where T : ViewElement =>
        Modify(element, m => m with { OnUnmount = Compose(m.OnUnmount, action) });

    private static Action<View> Compose(Action<View>? first, Action<View> then)
    {
        ArgumentNullException.ThrowIfNull(then);
        return first is null ? then : view =>
        {
            first(view);
            then(view);
        };
    }
}
