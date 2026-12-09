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
#elif WINDOWS
        // Spec 908: WinUI has no subtree hide (a Raw element's children are lifted into the nearest included ancestor's
        // view), so the whole subtree goes Raw, as the inclusion port isolates an exiting view after MAUI's mapping.
        if ((native as IView)?.Handler is IViewHandler handler && (handler.ContainerView ?? handler.PlatformView) is Microsoft.UI.Xaml.UIElement view)
        {
            Inclusion.Port.Isolate(view);
            if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(view) is Microsoft.UI.Xaml.UIElement parent
                && Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.FromElement(parent) is { } peer)
                peer.RaiseAutomationEvent(Microsoft.UI.Xaml.Automation.Peers.AutomationEvents.StructureChanged);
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
#elif WINDOWS
        // The focused element (a text box's inner parts included) within the native's visual subtree.
        if ((native as IView)?.Handler is IViewHandler handler && (handler.ContainerView ?? handler.PlatformView) is Microsoft.UI.Xaml.UIElement { XamlRoot: { } root } view)
        {
            for (var node = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) as Microsoft.UI.Xaml.DependencyObject; node is not null;
                 node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
                if (ReferenceEquals(node, view)) return true;
        }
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
#elif WINDOWS
        // A focused platform element the views' Unfocus didn't move (a text box's inner part, a native child) is left by
        // moving focus out of the subtree: WinUI has no "no focus", so the next focusable element after it takes it.
        if (FocusInside(native) && (native as IView)?.Handler is IViewHandler handler
            && (handler.ContainerView ?? handler.PlatformView) is Microsoft.UI.Xaml.UIElement { XamlRoot: { } root } subtree)
        {
            var next = Microsoft.UI.Xaml.Input.FocusManager.FindNextElement(Microsoft.UI.Xaml.Input.FocusNavigationDirection.Next,
                new Microsoft.UI.Xaml.Input.FindNextElementOptions { SearchRoot = root.Content });
            if (next is Microsoft.UI.Xaml.UIElement target && !IsWithin(target, subtree))
                target.Focus(Microsoft.UI.Xaml.FocusState.Programmatic);
        }

        static bool IsWithin(Microsoft.UI.Xaml.DependencyObject? node, Microsoft.UI.Xaml.DependencyObject ancestor)
        {
            for (; node is not null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
                if (ReferenceEquals(node, ancestor)) return true;
            return false;
        }
#endif
    }
}
