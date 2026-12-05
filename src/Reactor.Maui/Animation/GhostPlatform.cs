using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui.Animation;

/// <summary>
/// Ghost isolation's platform side (spec 905 §3.4.5 E9, C8): hides an exit root's subtree from assistive technology,
/// announces the change, and finds and clears focus inside it. Tests observe it through <see cref="Observer"/>.
/// </summary>
internal static class GhostPlatform
{
    [ThreadStatic] private static Action<string, object>? t_observer;
    [ThreadStatic] private static Func<object, bool>? t_focusOverride;

    /// <summary>Called with each isolation step and the native it applied to; for tests.</summary>
    internal static Action<string, object>? Observer { get => t_observer; set => t_observer = value; }

    /// <summary>Tests answer whether focus is inside a native (headless views have no platform focus).</summary>
    internal static Func<object, bool>? FocusOverride { get => t_focusOverride; set => t_focusOverride = value; }

    public static void HideFromAccessibility(object native)
    {
        Observer?.Invoke("hide", native);
#if IOS || MACCATALYST
        if ((native as IView)?.Handler is IViewHandler handler && (handler.ContainerView ?? handler.PlatformView) is UIKit.UIView view)
        {
            view.AccessibilityElementsHidden = true;
            UIKit.UIAccessibility.PostNotification(UIKit.UIAccessibilityPostNotification.LayoutChanged, null);
        }
#elif ANDROID
        if ((native as IView)?.Handler is IViewHandler handler && (handler.ContainerView ?? handler.PlatformView) is global::Android.Views.View view)
        {
            view.ImportantForAccessibility = global::Android.Views.ImportantForAccessibility.NoHideDescendants;
            (view.Parent as global::Android.Views.View)?.SendAccessibilityEvent(global::Android.Views.Accessibility.EventTypes.WindowContentChanged);
        }
#endif
    }

    /// <summary>Whether the platform's focus (first responder, FindFocus) is inside the native's subtree.</summary>
    public static bool FocusInside(object native)
    {
        if (FocusOverride is { } focus) return focus(native);
#if IOS || MACCATALYST
        if ((native as IView)?.Handler is IViewHandler handler && (handler.ContainerView ?? handler.PlatformView) is UIKit.UIView view)
            return FirstResponderIn(view);
        return false;

        static bool FirstResponderIn(UIKit.UIView v)
        {
            if (v.IsFirstResponder) return true;
            foreach (var child in v.Subviews)
                if (FirstResponderIn(child)) return true;
            return false;
        }
#elif ANDROID
        if ((native as IView)?.Handler is IViewHandler handler && (handler.ContainerView ?? handler.PlatformView) is global::Android.Views.View view)
            return view.HasFocus || view.FindFocus() is not null;
        return false;
#else
        return false;
#endif
    }

    /// <summary>Clears focus inside the native's subtree, dismissing the keyboard; the platform picks the next focus.</summary>
    public static void ClearFocus(object native, IEnumerable<IView> views)
    {
        Observer?.Invoke("unfocus", native);
        foreach (var view in views)
            if (view.IsFocused) view.Unfocus();
#if IOS || MACCATALYST
        if ((native as IView)?.Handler is IViewHandler handler && (handler.ContainerView ?? handler.PlatformView) is UIKit.UIView root)
            Resign(root);

        // Resigning the first responder dismisses the keyboard (UIView.EndEditing's effect, done directly).
        static void Resign(UIKit.UIView v)
        {
            if (v.IsFirstResponder) v.ResignFirstResponder();
            foreach (var child in v.Subviews) Resign(child);
        }
#elif ANDROID
        if ((native as IView)?.Handler is IViewHandler handler && (handler.ContainerView ?? handler.PlatformView) is global::Android.Views.View root
            && root.FindFocus() is { } focused)
        {
            focused.ClearFocus();
            var imm = (global::Android.Views.InputMethods.InputMethodManager?)focused.Context?.GetSystemService(global::Android.Content.Context.InputMethodService);
            imm?.HideSoftInputFromWindow(focused.WindowToken, global::Android.Views.InputMethods.HideSoftInputFlags.None);
        }
#endif
    }
}
