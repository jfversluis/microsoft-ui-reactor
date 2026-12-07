using Microsoft.UI.Reactor.Maui.Handlers;
using MauiScrollView = Microsoft.Maui.Controls.ScrollView;

namespace Reactor.Maui.DeviceTests;

/// <summary>Platform readback and input for the spec 904 fixtures (focus, scrolling, selection, refresh).</summary>
public static class RefPlatform
{
    private static object? Native(IView view) => view.Handler?.PlatformView;

#if ANDROID
    private static double Density(Android.Views.View view) => view.Context?.Resources?.DisplayMetrics?.Density ?? 1;
#elif WINDOWS
    private static Microsoft.UI.Xaml.Controls.ScrollViewer? Scroller(object? native) => native switch
    {
        Microsoft.UI.Xaml.Controls.ScrollViewer viewer => viewer,
        Microsoft.UI.Xaml.DependencyObject root => WinUITree.Walk(root).OfType<Microsoft.UI.Xaml.Controls.ScrollViewer>().FirstOrDefault(),
        _ => null,
    };

    private static bool IsWithin(Microsoft.UI.Xaml.DependencyObject? node, Microsoft.UI.Xaml.DependencyObject root)
    {
        for (; node is not null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, root)) return true;
        return false;
    }
#endif

    /// <summary>What has platform focus in the view's window (for failure notes).</summary>
    public static string FocusedDescription(IView view) => Native(view) switch
    {
#if WINDOWS
        Microsoft.UI.Xaml.UIElement { XamlRoot: { } root } => Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) switch
        {
            Microsoft.UI.Xaml.FrameworkElement fe => $"{fe.GetType().Name} '{fe.Name}' ({(fe as Microsoft.UI.Xaml.Controls.Control)?.FocusState})",
            { } other => other.GetType().Name,
            null => "nothing",
        },
#endif
        { } native => native.GetType().Name,
        null => "no native",
    };

    /// <summary>Why a native might refuse focus (for failure notes): its state, and a direct programmatic Focus.</summary>
    public static string FocusDiagnosis(IView view)
    {
#if WINDOWS
        if (Native(view) is not Microsoft.UI.Xaml.Controls.Control control) return "no control";
        var root = control.XamlRoot;
        var window = (Microsoft.Maui.Controls.Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView as Microsoft.UI.Xaml.Window);
        var hitTest = true;
        for (Microsoft.UI.Xaml.DependencyObject? d = control; d is not null; d = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(d))
            if (d is Microsoft.UI.Xaml.UIElement { IsHitTestVisible: false }) hitTest = false;
        var direct = control.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
        return $"loaded {control.IsLoaded}, enabled {control.IsEnabled}, tab stop {control.IsTabStop}, visible {control.Visibility}, hit-testable chain {hitTest}, " +
            $"window root {(window?.Content?.XamlRoot is { } wr && ReferenceEquals(wr, root))}, foreground {WinNative.GetForegroundWindow() == (window is null ? 0 : WinRT.Interop.WindowNative.GetWindowHandle(window))}, " +
            $"a direct Focus(Programmatic) {direct}, then {FocusedDescription(view)}";
#else
        return "n/a";
#endif
    }

    public static bool IsFocused(IView view) => Native(view) switch
    {
#if IOS || MACCATALYST
        UIKit.UIView native => native.IsFirstResponder,
#elif ANDROID
        Android.Views.View native => native.IsFocused,
#elif WINDOWS
        // The focused element is the native or inside it (a text box's inner parts).
        Microsoft.UI.Xaml.UIElement { XamlRoot: { } root } native =>
            IsWithin(Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) as Microsoft.UI.Xaml.DependencyObject, native),
#endif
        _ => false,
    };

    /// <summary>The scroll position in MAUI's cross-platform coordinates (the inset rest position is 0).</summary>
    public static Point ScrollOffset(IScrollView scroll)
    {
        switch (Native(scroll))
        {
#if IOS || MACCATALYST
            case UIKit.UIScrollView native:
                return new Point(native.ContentOffset.X + native.AdjustedContentInset.Left, native.ContentOffset.Y + native.AdjustedContentInset.Top);
#elif ANDROID
            case Android.Views.View native:
                var horizontal = FindHorizontal(native);
                var density = Density(native);
                return new Point((horizontal?.ScrollX ?? native.ScrollX) / density, native.ScrollY / density);
#elif WINDOWS
            case object native when Scroller(native) is { } viewer:
                return new Point(viewer.HorizontalOffset, viewer.VerticalOffset);
#endif
            default:
                throw new CheckFailedException("no platform scroll view");
        }
    }

    /// <summary>The native vertical offset, insets included, for comparing two scroll views.</summary>
    public static double NativeOffsetY(MauiScrollView scroll) => Native(scroll) switch
    {
#if IOS || MACCATALYST
        UIKit.UIScrollView native => native.ContentOffset.Y,
#elif ANDROID
        Android.Views.View native => native.ScrollY / Density(native),
#elif WINDOWS
        object native when Scroller(native) is { } viewer => viewer.VerticalOffset,
#endif
        _ => throw new CheckFailedException("no platform scroll view"),
    };

    public static bool ShowsVerticalIndicator(IScrollView scroll) => Native(scroll) switch
    {
#if IOS || MACCATALYST
        UIKit.UIScrollView native => native.ShowsVerticalScrollIndicator,
#elif ANDROID
        Android.Views.View native => native.VerticalScrollBarEnabled,
#elif WINDOWS
        object native when Scroller(native) is { } viewer => viewer.VerticalScrollBarVisibility is not
            (Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Hidden or Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Disabled),
#endif
        _ => throw new CheckFailedException("no platform scroll view"),
    };

    /// <summary>The top of <paramref name="target"/> in the scroll view's content, measured on the platform.</summary>
    public static double ContentY(MauiScrollView scroll, IView target)
    {
        var content = Native((IView)scroll.Content!) ?? throw new CheckFailedException("no platform content");
        switch (Native(target), content)
        {
#if IOS || MACCATALYST
            case (UIKit.UIView view, UIKit.UIView contentView):
                return view.ConvertRectToView(view.Bounds, contentView).Y + contentView.Frame.Y;
#elif ANDROID
            case (Android.Views.View view, Android.Views.View contentView):
                int[] a = new int[2], b = new int[2];
                view.GetLocationInWindow(a);
                contentView.GetLocationInWindow(b);
                return (a[1] - b[1]) / Density(view) + contentView.Top / Density(view);
#elif WINDOWS
            // In the content's coordinates: its position under the viewport plus the offset scrolled.
            case (Microsoft.UI.Xaml.UIElement view, _) when Scroller(Native(scroll)) is { } viewer:
                return view.TransformToVisual(viewer).TransformPoint(default).Y + viewer.VerticalOffset;
#endif
            default:
                throw new CheckFailedException("no platform target");
        }
    }

    public static double ViewHeight(IView view) => Platform.Size(view).Height;

    /// <summary>UIKit's adjusted top content inset; 0 where the platform has none.</summary>
    public static double AdjustedTopInset(MauiScrollView scroll) => Native(scroll) switch
    {
#if IOS || MACCATALYST
        UIKit.UIScrollView native => native.AdjustedContentInset.Top,
#endif
        _ => 0,
    };

    public static double ViewportHeight(MauiScrollView scroll) => scroll.Height;

    /// <summary>Adds UIKit content insets, so the viewport differs from the frame. False where there is no such inset.</summary>
    public static bool SetContentInsets(MauiScrollView scroll, double top, double bottom)
    {
#if IOS || MACCATALYST
        if (Native(scroll) is UIKit.UIScrollView native)
        {
            native.ContentInset = new UIKit.UIEdgeInsets((nfloat)top, 0, (nfloat)bottom, 0);
            return true;
        }
#endif
        return false;
    }

    // ── Selection ───────────────────────────────────────────────────────────

    public static (int, int) Selection(IEntry entry) =>
        PlatformSelection.Read(entry) is { } state ? (state.Cursor, state.Length) : throw new CheckFailedException("no platform selection");

    /// <summary>Selects on the platform view, as a tap or a drag does.</summary>
    public static void Select(IEntry entry, int start, int length)
    {
        switch (Native(entry))
        {
#if IOS || MACCATALYST
            case UIKit.UITextField field:
                var from = field.GetPosition(field.BeginningOfDocument, start)!;
                var to = field.GetPosition(from, length)!;
                field.SelectedTextRange = field.GetTextRange(from, to);
                break;
#elif ANDROID
            case Android.Widget.EditText edit:
                edit.SetSelection(start, start + length);
                break;
#elif WINDOWS
            case Microsoft.UI.Xaml.Controls.TextBox box:
                box.Select(start, length);
                break;
#endif
            default:
                throw new CheckFailedException("cannot select");
        }
    }

    /// <summary>Types at the caret, as the keyboard does: the text changes and the caret moves past it.</summary>
    public static void TypeAtCaret(IEntry entry, string text)
    {
        switch (Native(entry))
        {
#if IOS || MACCATALYST
            case UIKit.UITextField field:
                field.InsertText(text);
                break;
#elif ANDROID
            case Android.Widget.EditText edit:
                edit.EditableText?.Insert(Math.Max(0, edit.SelectionStart), new Java.Lang.String(text));
                break;
#elif WINDOWS
            // What a keystroke does to a WinUI text box: the selection replaced, the caret after the inserted text.
            case Microsoft.UI.Xaml.Controls.TextBox box:
                var at = Math.Max(0, box.SelectionStart);
                box.Text = box.Text.Remove(at, box.SelectionLength).Insert(at, text);
                box.SelectionStart = at + text.Length;
                break;
#endif
            default:
                throw new CheckFailedException("cannot type");
        }
    }

    /// <summary>Replaces the platform text, as a paste would.</summary>
    public static void SetText(IEntry entry, string text) => Platform.Type(entry, text);

    public static string ReturnKey(IEntry entry) => Native(entry) switch
    {
#if IOS || MACCATALYST
        UIKit.UITextField field => field.ReturnKeyType.ToString(),
#elif ANDROID
        Android.Widget.EditText edit => (edit.ImeOptions & Android.Views.InputMethods.ImeAction.ImeMaskAction).ToString(),
#elif WINDOWS
        // MAUI's Windows entry maps only Search, as an input scope name (TextBoxExtensions.UpdateInputScope).
        Microsoft.UI.Xaml.Controls.TextBox box => box.InputScope?.Names.Any(n => n.NameValue == Microsoft.UI.Xaml.Input.InputScopeNameValue.Search) == true ? "Search" : "Default",
#endif
        _ => throw new CheckFailedException("no platform entry"),
    };

    public static string History(IView web)
    {
#if ANDROID
        if (Native(web) is Android.Webkit.WebView native && native.CopyBackForwardList() is { } list)
        {
            var urls = Enumerable.Range(0, list.Size).Select(i => list.GetItemAtIndex(i)?.Url ?? "?");
            return $"native history [{string.Join(", ", urls)}] at {list.CurrentIndex}, canGoBack {native.CanGoBack()}";
        }
#elif IOS || MACCATALYST
        if (Native(web) is WebKit.WKWebView native)
            return $"native back list {native.BackForwardList.BackList.Length}, canGoBack {native.CanGoBack}";
#endif
        return "no history";
    }

    // ── Refresh ─────────────────────────────────────────────────────────────

    public static bool? IsSpinning(IRefreshView refresh) => Native(refresh) switch
    {
#if IOS || MACCATALYST
        Microsoft.Maui.Platform.MauiRefreshView native => native.RefreshControl.Refreshing,
#elif ANDROID
        AndroidX.SwipeRefreshLayout.Widget.SwipeRefreshLayout native => native.Refreshing,
#elif WINDOWS
        Microsoft.UI.Xaml.Controls.RefreshContainer native => native.Visualizer?.State is Microsoft.UI.Xaml.Controls.RefreshVisualizerState.Refreshing,
#endif
        _ => null,
    };

    /// <summary>
    /// Interrupts a running scroll animation the way a user's touch does: on UIKit, a non-animated
    /// offset write at the current position (what a drag's first touch does to an animation); on
    /// Android, a short drag dispatched to the scroll view. Returns how.
    /// </summary>
    public static async Task<string> InterruptScroll(MauiScrollView scroll)
    {
        switch (Native(scroll))
        {
#if IOS || MACCATALYST
            case UIKit.UIScrollView native:
                native.SetContentOffset(native.ContentOffset, false);
                await Task.Yield();
                return "a non-animated SetContentOffset at the current offset";
#elif ANDROID
            case Android.Views.View native:
                var x = native.Width / 2f;
                var time = Android.OS.SystemClock.UptimeMillis();
                void Send(Android.Views.MotionEventActions action, float y, long at)
                {
                    using var e = Android.Views.MotionEvent.Obtain(time, at, action, x, y, 0)!;
                    native.DispatchTouchEvent(e);
                }
                Send(Android.Views.MotionEventActions.Down, 400, time);
                for (var i = 1; i <= 5; i++)
                {
                    Send(Android.Views.MotionEventActions.Move, 400 + i * 30, time + i * 16);
                    await Task.Delay(16);
                }
                // Held still before lifting, so the velocity at the lift is zero and no fling starts.
                for (var i = 6; i <= 12; i++)
                {
                    Send(Android.Views.MotionEventActions.Move, 550, time + i * 16);
                    await Task.Delay(16);
                }
                Send(Android.Views.MotionEventActions.Up, 550, time + 13 * 16);
                return "a dispatched touch drag, held before the lift";
#elif WINDOWS
            case object native when Scroller(native) is { } viewer:
                viewer.ChangeView(null, viewer.VerticalOffset, null, disableAnimation: true);
                await Task.Yield();
                return "an unanimated ChangeView at the current offset";
#endif
            default:
                throw new CheckFailedException("no platform scroll view");
        }
    }

    /// <summary>Starts a refresh the way a pull does; returns how, or null if the platform offers none.</summary>
    public static async Task<string?> PullToRefresh(IRefreshView refresh, FixtureContext c)
    {
        switch (Native(refresh))
        {
#if IOS || MACCATALYST
            case Microsoft.Maui.Platform.MauiRefreshView native:
                if (native.RefreshControl.Superview is null) return null;
                native.RefreshControl.BeginRefreshing();
                native.RefreshControl.SendActionForControlEvents(UIKit.UIControlEvent.ValueChanged);
                return "the UIRefreshControl's value-changed action";
#elif ANDROID
            case AndroidX.SwipeRefreshLayout.Widget.SwipeRefreshLayout native:
                var x = native.Width / 2f;
                var time = Android.OS.SystemClock.UptimeMillis();
                void Send(Android.Views.MotionEventActions action, float y, long at)
                {
                    using var e = Android.Views.MotionEvent.Obtain(time, at, action, x, y, 0)!;
                    native.DispatchTouchEvent(e);
                }
                Send(Android.Views.MotionEventActions.Down, 20, time);
                for (var i = 1; i <= 20; i++)
                {
                    Send(Android.Views.MotionEventActions.Move, 20 + i * 40, time + i * 16);
                    await Task.Delay(16);
                }
                Send(Android.Views.MotionEventActions.Up, 820, time + 21 * 16);
                await Task.Yield();
                return "a pull gesture on the SwipeRefreshLayout";
#elif WINDOWS
            case Microsoft.UI.Xaml.Controls.RefreshContainer native:
                native.RequestRefresh();
                await Task.Yield();
                return "RefreshContainer.RequestRefresh (what its pull invokes)";
#endif
            default:
                await Task.Yield();
                return null;
        }
    }

#if ANDROID
    private static Android.Widget.HorizontalScrollView? FindHorizontal(Android.Views.View view)
    {
        if (view is Android.Widget.HorizontalScrollView horizontal) return horizontal;
        if (view is not Android.Views.ViewGroup group) return null;
        for (var i = 0; i < group.ChildCount; i++)
            if (group.GetChildAt(i) is { } child && FindHorizontal(child) is { } found) return found;
        return null;
    }
#endif
}
