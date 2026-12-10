using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>Where a native's theme patch must wait for its load (spec 908 WTh1); tests replace it.</summary>
internal interface IDetachedPanelPort
{
    /// <summary>Whether <paramref name="native"/>'s outer native is a child of a panel outside the live tree.</summary>
    bool Holds(object native);

    /// <summary>Runs <paramref name="loaded"/> once, when the native next loads; disposing the result cancels it.</summary>
    IDisposable WhenLoaded(object native, Action loaded);
}

/// <summary>
/// Spec 908 WTh1: a view whose native sits in a layout panel that isn't in a live XAML tree yet (a tree Reactor mounted
/// for a page the window shows from its next layout). There XAML reports no parent (<c>FrameworkElement.Parent</c> and
/// the visual parent are both null), and MAUI's Windows container setup finds the panel through that parent only: a
/// write that gives the view a wrapper (a background, a shadow, a clip) leaves the native in the panel and throws
/// adding it to the wrapper (W45). Reactor's theme pass holds such a view's patch until its native loads. Other
/// platforms have no such state.
/// </summary>
internal static class DetachedPanel
{
    [ThreadStatic] private static IDetachedPanelPort? t_override;

    private static readonly IDetachedPanelPort s_platform =
#if WINDOWS
        new WindowsPort();
#else
        new NonePort();
#endif

    /// <summary>The platform's port; tests replace it.</summary>
    internal static IDetachedPanelPort Port { get => t_override ?? s_platform; set => t_override = value; }

    private sealed class Cancel(Action cancel) : IDisposable
    {
        private Action? _cancel = cancel;

        public void Dispose()
        {
            var cancel = _cancel;
            _cancel = null;
            cancel?.Invoke();
        }
    }

#if WINDOWS
    private sealed class WindowsPort : IDetachedPanelPort
    {
        public bool Holds(object native)
        {
            if (native is not IView { Handler: IViewHandler handler } view
                || (handler.ContainerView ?? handler.PlatformView) is not Microsoft.UI.Xaml.FrameworkElement outer
                || outer.IsLoaded || outer.Parent is not null) return false;
            var parent = DirectLayout.VisualParentOf(view) ?? (view as Microsoft.Maui.Controls.Element)?.Parent as IView;
            return parent?.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.Panel panel && panel.Children.Contains(outer);
        }

        public IDisposable WhenLoaded(object native, Action loaded)
        {
            if (native is not IView { Handler: IViewHandler handler }
                || (handler.ContainerView ?? handler.PlatformView) is not Microsoft.UI.Xaml.FrameworkElement outer) return new Cancel(static () => { });
            Microsoft.UI.Xaml.RoutedEventHandler? onLoaded = null;
            onLoaded = (_, _) =>
            {
                outer.Loaded -= onLoaded;
                loaded();
            };
            outer.Loaded += onLoaded;
            return new Cancel(() => outer.Loaded -= onLoaded);
        }
    }
#else
    private sealed class NonePort : IDetachedPanelPort
    {
        public bool Holds(object native) => false;

        public IDisposable WhenLoaded(object native, Action loaded) => new Cancel(static () => { });
    }
#endif
}
