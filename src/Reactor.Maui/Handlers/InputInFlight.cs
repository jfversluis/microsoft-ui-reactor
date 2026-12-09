using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Spec 908 WE4, WSel2: input the platform holds but hasn't reported yet. On Windows the native text box changes its
/// text before its <c>TextChanged</c> is delivered (W22.4), so a declared write in between would overwrite the user's
/// text and its late event would carry the declared value: the input lost, never reported. Before such a write the
/// handler asks here; a pending value is reported first (once) and the write waits for the app's answer. Apple and
/// Android report a native edit synchronously, so nothing is ever pending there.
/// </summary>
internal static class InputInFlight
{
    /// <summary>Headless tests' platform: the native value of a view, as Windows' text box would hold it.</summary>
    [ThreadStatic] internal static Func<IView, string?>? NativeOverride;

    /// <summary>The native text if it differs from <paramref name="reconciled"/> (the last text MAUI holds), else null.</summary>

    public static string? EntryText(IView view, string reconciled)
    {
        if (NativeOverride is { } fake) return fake(view) is { } value && value != reconciled ? value : null;
#if WINDOWS
        var native = view.Handler?.PlatformView switch
        {
            Microsoft.Maui.Platform.MauiPasswordTextBox { IsPassword: true } password => password.Password,
            Microsoft.UI.Xaml.Controls.TextBox box => box.Text,
            _ => null,
        };
        return native is not null && native != reconciled ? native : null;
#else
        return null;
#endif
    }

    /// <summary>Headless tests' platform: the native selection of a list, by key.</summary>
    [ThreadStatic] internal static Func<ReactorCollectionView, string[]?>? SelectionOverride;

    /// <summary>
    /// WSel2: the native list's selection by key, if the native list changed it since MAUI last reported and it differs
    /// from the one MAUI holds (the platform changed it and hasn't reported it yet: MAUI 11's Windows list forwards a native
    /// selection a turn later, W23.8), else null. A native list that hasn't yet taken MAUI's own selection (a list written
    /// before it loaded: MAUI applies the selection once it has, W34.1) raised no change, so it holds no input.
    /// </summary>
    public static string[]? Selection(ReactorCollectionView view)
    {
        string[]? native;
        if (SelectionOverride is { } fake) native = fake(view);
        else
        {
#if WINDOWS
            native = view.NativeChangedUnreported && view.SelectionMode != SelectionMode.None ? NativeSelection(view) : null;
#else
            native = null;
#endif
        }
        if (native is null) return null;
        string[] held = view.SelectionMode == SelectionMode.Multiple
            ? [.. view.SelectedItems?.OfType<ItemBox>().Select(static b => b.Key) ?? []]
            : view.SelectedItem is ItemBox box ? [box.Key] : [];
        return new HashSet<string>(held, StringComparer.Ordinal).SetEquals(native) ? null : native;
    }

#if WINDOWS
    /// <summary>
    /// WSel2: marks the list's native selection changes, until MAUI's next SelectionChanged reports. A native change
    /// inside Reactor's write (MAUI mapping the declaration, or a mode change clearing it) is the write's: MAUI forwards
    /// it a turn later (W23.8), and that report is recorded as the write's echo (WSel3) instead of marking input.
    /// </summary>
    public static void ObserveNativeSelection(ReactorCollectionView view)
    {
        void Changed()
        {
            if (view.Writing?.Invoke() == true) view.NativeEcho = NativeSelection(view) ?? [];
            else
            {
                view.NativeChangedUnreported = true;
                view.NativeEcho = null;
            }
        }
        switch (view.Handler?.PlatformView)
        {
            case Microsoft.UI.Xaml.Controls.ItemsView list:
                list.SelectionChanged += (_, _) => Changed();
                break;
            case Microsoft.UI.Xaml.Controls.ListViewBase list:
                list.SelectionChanged += (_, _) => Changed();
                break;
        }
    }

    private static string[]? NativeSelection(ReactorCollectionView view)
    {
        if (view.IsGrouped) return null;
        if (view.SelectionMode == SelectionMode.None) return [];
        var items = view.Host.Items;
        IEnumerable<int> indexes;
        switch (view.Handler?.PlatformView)
        {
            case Microsoft.UI.Xaml.Controls.ItemsView { ItemsSource: IList<object> source } list:
                indexes = list.SelectedItems.Select(source.IndexOf);
                break;
            case Microsoft.UI.Xaml.Controls.ListViewBase list:
                indexes = list.SelectedItems.Select(list.Items.IndexOf);
                break;
            default:
                return null;
        }
        return [.. indexes.Where(i => i >= 0 && i < items.Count).Select(i => items[i].Key)];
    }
#endif

    /// <summary>
    /// Reconciles the control with the pending native value without reporting it (<paramref name="adopt"/> runs in the
    /// write scope, so the platform's late event for the same value is an echo), then reports it once, outside the
    /// render, and restores the declaration if the app doesn't take it.
    /// </summary>
    public static void Report<TElement>(HandlerContext<TElement> context, object control, Action adopt, Action<TElement> report)
        where TElement : Element
    {
        context.WriteSuppressed(control, adopt);
        context.PostReport(() =>
        {
            if (context.Live is { } current) report(current);
        }, restore: true);
    }
}
