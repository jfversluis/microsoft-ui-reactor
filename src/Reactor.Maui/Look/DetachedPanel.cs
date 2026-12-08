#if WINDOWS
using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// Spec 908 WTh1: a view whose native sits in a layout panel that isn't in a live XAML tree yet (a tree Reactor mounted
/// for a page the window shows from its next layout). There XAML reports no parent (<c>FrameworkElement.Parent</c> and
/// the visual parent are both null), and MAUI's Windows container setup finds the panel through that parent only: a
/// write that gives the view a wrapper (a background, a shadow, a clip) leaves the native in the panel and throws
/// adding it to the wrapper (W45). Reactor's theme pass holds such a view's patch until its native loads.
/// </summary>
internal static class DetachedPanel
{
    /// <summary>Whether <paramref name="native"/>'s outer native is a child of a panel outside the live tree.</summary>
    public static bool Holds(object native)
    {
        if (native is not IView { Handler: IViewHandler handler } view
            || (handler.ContainerView ?? handler.PlatformView) is not Microsoft.UI.Xaml.FrameworkElement outer
            || outer.IsLoaded || outer.Parent is not null) return false;
        var parent = DirectLayout.VisualParentOf(view) ?? (view as Microsoft.Maui.Controls.Element)?.Parent as IView;
        return parent?.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.Panel panel && panel.Children.Contains(outer);
    }

    /// <summary>Runs <paramref name="loaded"/> once, when <paramref name="native"/>'s outer native next loads.</summary>
    public static void WhenLoaded(object native, Action loaded)
    {
        if (native is not IView { Handler: IViewHandler handler }
            || (handler.ContainerView ?? handler.PlatformView) is not Microsoft.UI.Xaml.FrameworkElement outer) return;
        Microsoft.UI.Xaml.RoutedEventHandler? onLoaded = null;
        onLoaded = (_, _) =>
        {
            outer.Loaded -= onLoaded;
            loaded();
        };
        outer.Loaded += onLoaded;
    }
}
#endif
