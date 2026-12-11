#if WINDOWS
using WControl = Microsoft.UI.Xaml.Controls.Control;
using WDependencyObject = Microsoft.UI.Xaml.DependencyObject;
using WDependencyProperty = Microsoft.UI.Xaml.DependencyProperty;
using WMenuFlyout = Microsoft.UI.Xaml.Controls.MenuFlyout;
using WMenuFlyoutItem = Microsoft.UI.Xaml.Controls.MenuFlyoutItem;
using WMenuFlyoutItemBase = Microsoft.UI.Xaml.Controls.MenuFlyoutItemBase;
using WMenuFlyoutSeparator = Microsoft.UI.Xaml.Controls.MenuFlyoutSeparator;
using WMenuFlyoutSubItem = Microsoft.UI.Xaml.Controls.MenuFlyoutSubItem;
using WUIElement = Microsoft.UI.Xaml.UIElement;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>WCX2, WK2: WinUI's dependency properties as <see cref="INativeValuePort"/>.</summary>
internal sealed class WinUIValues : INativeValuePort
{
    public static readonly WinUIValues Instance = new();

    public object Unset => WDependencyProperty.UnsetValue;

    public object ReadLocal(object native, object property) =>
        ((WDependencyObject)native).ReadLocalValue((WDependencyProperty)property);

    public void Write(object native, object property, object value) =>
        ((WDependencyObject)native).SetValue((WDependencyProperty)property, value);

    public void Clear(object native, object property) =>
        ((WDependencyObject)native).ClearValue((WDependencyProperty)property);

    public IDisposable Watch(object native, object property, Action changed)
    {
        var target = (WDependencyObject)native;
        var key = (WDependencyProperty)property;
        var token = target.RegisterPropertyChangedCallback(key, (_, _) => changed());
        return new ActionDisposable(() => target.UnregisterPropertyChangedCallback(key, token));
    }
}

/// <summary>
/// WK1's endpoint on Windows, as KA4 (review M7): the view's own native when it is a control (an entry's text box, a
/// button), never a layout's, a content host's or a scroll view's (a <c>ScrollViewer</c> is a control too); a search bar's
/// is its <c>AutoSuggestBox</c>'s text box, the element that holds focus (null until its template applies; the endpoint's
/// watch re-resolves it at the native's <c>Loaded</c>).
/// </summary>
internal static class WindowsFocus
{
    public static object? Endpoint(IView view)
    {
        if (FocusEndpoints.IsContainer(view) || view.Handler?.PlatformView is not WControl control) return null;
        return control is Microsoft.UI.Xaml.Controls.AutoSuggestBox search ? FirstTextBox(search) : control;
    }

    private static Microsoft.UI.Xaml.Controls.TextBox? FirstTextBox(WDependencyObject parent)
    {
        var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is Microsoft.UI.Xaml.Controls.TextBox box) return box;
            if (FirstTextBox(child) is { } nested) return nested;
        }
        return null;
    }

    /// <summary>The endpoint can change without a handler change: a templated control's part appears at its <c>Loaded</c>.</summary>
    public static IDisposable Watch(IView view, Action changed)
    {
        Microsoft.UI.Xaml.FrameworkElement? hooked = null;
        void Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => changed();
        void Hook()
        {
            if (hooked is not null) hooked.Loaded -= Loaded;
            hooked = view.Handler?.PlatformView as Microsoft.UI.Xaml.FrameworkElement;
            if (hooked is not null) hooked.Loaded += Loaded;
        }
        Hook();
        var handler = HandlerEvents.Subscribe(view, () =>
        {
            Hook();
            changed();
        });
        return new ActionDisposable(() =>
        {
            handler.Dispose();
            if (hooked is not null) hooked.Loaded -= Loaded;
            hooked = null;
        });
    }
}

/// <summary>
/// Spec 908 WCX1: a view's context menu on Windows is a WinUI <see cref="WMenuFlyout"/> of Reactor's, set as the native's
/// <c>UIElement.ContextFlyout</c> (the property MAUI's own <c>FlyoutBase.ContextFlyout</c> reaches, W7). Its items are built
/// from the live records at every opening (CX2), each running the record captured for that presentation, epoch-checked
/// (CX4). The write is an <see cref="OwnedNativeValue"/> (WCX2): removal restores the prior value only while Reactor still
/// owns it, on the native it was written to; a new native (a handler change) gets Reactor's flyout and the old one is
/// restored.
/// </summary>
internal sealed class WindowsContextMenu : IDisposable
{
    private readonly IView _view;
    private readonly ContextMenuHost _host;
    private readonly IDisposable _watch;
    private OwnedNativeValue? _value;
    private WMenuFlyout? _flyout;
    private bool _disposed;

    public WindowsContextMenu(IView view, ContextMenuHost host)
    {
        _view = view;
        _host = host;
        _watch = HandlerEvents.Subscribe(view, Rebind);
        Rebind();
    }

    /// <summary>Test seam: the native Reactor's flyout is written to now.</summary>
    internal object? Native => _value?.Native;

    private void Rebind()
    {
        if (_disposed) return;
        var native = _view.Handler?.PlatformView as WUIElement;
        if (_value is not null && ReferenceEquals(_value.Native, native)) return;
        Unbind();
        if (native is null) return;
        var flyout = new WMenuFlyout();
        flyout.Opening += OnOpening;
        flyout.Opened += OnOpened;
        _flyout = flyout;
        _value = OwnedNativeValue.Take(WinUIValues.Instance, native, WUIElement.ContextFlyoutProperty, flyout);
    }

    private void Unbind()
    {
        _value?.Release();
        _value = null;
        if (_flyout is { } flyout)
        {
            flyout.Opening -= OnOpening;
            flyout.Opened -= OnOpened;
            _flyout = null;
        }
    }

    private void OnOpening(object? sender, object e)
    {
        if (sender is not WMenuFlyout flyout) return;
        flyout.Items.Clear();
        if (_disposed || _host.Present() is not { } model) return;
        Fill(flyout.Items, model);
        ContextMenuSeams.LastMenu = flyout;
    }

    // A presentation with nothing to show (no records, a retired instance) closes at once.
    private static void OnOpened(object? sender, object e)
    {
        if (sender is WMenuFlyout { Items.Count: 0 } flyout) flyout.Hide();
    }

    private static void Fill(IList<WMenuFlyoutItemBase> items, ContextMenuModel model)
    {
        for (var g = 0; g < model.Groups.Count; g++)
        {
            if (g > 0) items.Add(new WMenuFlyoutSeparator());
            foreach (var entry in model.Groups[g])
            {
                if (entry.Sub is { } sub)
                {
                    var subItem = new WMenuFlyoutSubItem { Text = entry.Title };
                    Fill(subItem.Items, sub);
                    items.Add(subItem);
                    continue;
                }
                var item = new WMenuFlyoutItem { Text = entry.Title, IsEnabled = entry.IsEnabled };
                var invoke = entry.Invoke;
                item.Click += (_, _) => invoke?.Invoke();
                items.Add(item);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _watch.Dispose();
        if (_flyout is { IsOpen: true } open) open.Hide();
        Unbind();
    }
}
#endif
