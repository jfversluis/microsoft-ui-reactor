using System.Runtime.InteropServices;
using static Reactor.Maui.DeviceTests.FixtureContext;

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// Platform readback for spec 905 §4 (4d-3): flow direction, the native accessibility tree, transformed geometry and
/// gesture input. Every reader returns text for the log; the characterizations assert only that each instrument works.
/// </summary>
public static class A11yPlatform
{
    /// <summary>The handler's platform view (the control itself, never its wrapper).</summary>
    public static object? Native(IView view) => view.Handler?.PlatformView;

    /// <summary>The outermost native view: the wrapper MAUI adds for a clip or a shadow, else the platform view.</summary>
    public static object? Outer(IView view) => view.Handler is IViewHandler h ? h.ContainerView ?? h.PlatformView : null;

    /// <summary>The native layout direction: iOS's semantic content attribute and effective direction; Android's resolved direction.</summary>
    public static string Direction(IView view)
    {
#if IOS || MACCATALYST
        if (Native(view) is not UIKit.UIView v) return "-";
        var attr = v.SemanticContentAttribute switch
        {
            UIKit.UISemanticContentAttribute.ForceRightToLeft => "forceRTL",
            UIKit.UISemanticContentAttribute.ForceLeftToRight => "forceLTR",
            UIKit.UISemanticContentAttribute.Unspecified => "unspec",
            var other => other.ToString(),
        };
        return $"{attr}/{(v.EffectiveUserInterfaceLayoutDirection == UIKit.UIUserInterfaceLayoutDirection.RightToLeft ? "RTL" : "LTR")}";
#elif ANDROID
        if (Native(view) is not Android.Views.View v) return "-";
        return v.LayoutDirection == Android.Views.LayoutDirection.Rtl ? "RTL" : "LTR";
#elif WINDOWS
        // WinUI's FlowDirection is inherited: the value is the effective direction; a local value marks an explicit one.
        if (Native(view) is not Microsoft.UI.Xaml.FrameworkElement v) return "-";
        var local = v.ReadLocalValue(Microsoft.UI.Xaml.FrameworkElement.FlowDirectionProperty) != Microsoft.UI.Xaml.DependencyProperty.UnsetValue;
        return $"{(local ? "local" : "inherited")}/{(v.FlowDirection == Microsoft.UI.Xaml.FlowDirection.RightToLeft ? "RTL" : "LTR")}";
#else
        return "n/a";
#endif
    }

    /// <summary>Whether the native view lays out right to left.</summary>
    public static bool? IsRtl(IView view)
    {
#if IOS || MACCATALYST
        return Native(view) is UIKit.UIView v ? v.EffectiveUserInterfaceLayoutDirection == UIKit.UIUserInterfaceLayoutDirection.RightToLeft : null;
#elif ANDROID
        return Native(view) is Android.Views.View v ? v.LayoutDirection == Android.Views.LayoutDirection.Rtl : null;
#elif WINDOWS
        return Native(view) is Microsoft.UI.Xaml.FrameworkElement v ? v.FlowDirection == Microsoft.UI.Xaml.FlowDirection.RightToLeft : null;
#else
        return null;
#endif
    }

    /// <summary>Controls' managed effective direction, or "-" for a view that isn't a Controls element.</summary>
    public static string Effective(object view) => view is IVisualElementController c
        ? $"{((c.EffectiveFlowDirection & EffectiveFlowDirection.RightToLeft) != 0 ? "RTL" : "LTR")}{((c.EffectiveFlowDirection & EffectiveFlowDirection.Explicit) != 0 ? "!" : "")}"
        : "-";

    /// <summary>A text control's native horizontal alignment.</summary>
    public static string TextAlignment(IView view)
    {
#if IOS || MACCATALYST
        return Native(view) switch
        {
            UIKit.UILabel l => l.TextAlignment.ToString(),
            UIKit.UITextField f => f.TextAlignment.ToString(),
            UIKit.UITextView t => t.TextAlignment.ToString(),
            UIKit.UIButton b => b.HorizontalAlignment.ToString(),
            _ => "-",
        };
#elif ANDROID
        return Native(view) is Android.Widget.TextView t ? $"gravity {t.Gravity & Android.Views.GravityFlags.HorizontalGravityMask}, textAlignment {t.TextAlignment}, textDirection {t.TextDirection}" : "-";
#elif WINDOWS
        return Native(view) switch
        {
            Microsoft.UI.Xaml.Controls.TextBlock t => t.TextAlignment.ToString(),
            Microsoft.UI.Xaml.Controls.TextBox t => t.TextAlignment.ToString(),
            Microsoft.UI.Xaml.Controls.Control c => c.HorizontalContentAlignment.ToString(),
            _ => "-",
        };
#else
        return "-";
#endif
    }

    /// <summary>Writes a view's native attribute alone (Apple), as an app's ref could: no MAUI mapping, no propagation.</summary>
    public static void WriteNativeDirection(IView view, FlowDirection direction)
    {
#if IOS || MACCATALYST
        if (Native(view) is UIKit.UIView v)
            v.SemanticContentAttribute = direction switch
            {
                FlowDirection.RightToLeft => UIKit.UISemanticContentAttribute.ForceRightToLeft,
                FlowDirection.LeftToRight => UIKit.UISemanticContentAttribute.ForceLeftToRight,
                _ => UIKit.UISemanticContentAttribute.Unspecified,
            };
#endif
    }

    /// <summary>Emulates MAUI's own FlowDirection mapping for an explicit direction on a view whose IView can't declare one (a direct view today).</summary>
    public static void PrototypeDirection(IView view, FlowDirection direction)
    {
#if IOS || MACCATALYST
        if (Native(view) is not UIKit.UIView v) return;
        // MAUI's UpdateFlowDirection (ViewExtensions.cs 130–181), for a view whose IView.FlowDirection would be `direction`.
        var parentAttr = (view.Parent?.Handler?.PlatformView as UIKit.UIView)?.SemanticContentAttribute;
        var attr = direction switch
        {
            FlowDirection.RightToLeft => UIKit.UISemanticContentAttribute.ForceRightToLeft,
            FlowDirection.LeftToRight => UIKit.UISemanticContentAttribute.ForceLeftToRight,
            _ => parentAttr is UIKit.UISemanticContentAttribute.ForceRightToLeft or UIKit.UISemanticContentAttribute.ForceLeftToRight
                ? parentAttr.Value : UIKit.UISemanticContentAttribute.Unspecified,
        };
        if (attr == v.SemanticContentAttribute) return;
        v.SemanticContentAttribute = attr;
        if (view is ITextAlignment) view.Handler?.UpdateValue(nameof(ITextAlignment.HorizontalTextAlignment));
        // PropagateFlowDirection: only an explicit attribute propagates; each child re-reads its parent's attribute.
        if (attr is UIKit.UISemanticContentAttribute.ForceRightToLeft or UIKit.UISemanticContentAttribute.ForceLeftToRight)
        {
            IEnumerable<IView> children = view switch
            {
                IContainer container => container,
                IContentView { PresentedContent: IView content } => [content],
                _ => [],
            };
            foreach (var child in children)
                if (child.Handler?.PlatformView is UIKit.UIView cv) Microsoft.Maui.Platform.ViewExtensions.UpdateFlowDirection(cv, child);
        }
#elif ANDROID
        if (Native(view) is not Android.Views.View v) return;
        v.LayoutDirection = direction switch
        {
            FlowDirection.RightToLeft => Android.Views.LayoutDirection.Rtl,
            FlowDirection.LeftToRight => Android.Views.LayoutDirection.Ltr,
            _ => Android.Views.LayoutDirection.Inherit,
        };
#elif WINDOWS
        if (Native(view) is not Microsoft.UI.Xaml.FrameworkElement v) return;
        if (direction == FlowDirection.MatchParent) v.ClearValue(Microsoft.UI.Xaml.FrameworkElement.FlowDirectionProperty);
        else v.FlowDirection = direction == FlowDirection.RightToLeft ? Microsoft.UI.Xaml.FlowDirection.RightToLeft : Microsoft.UI.Xaml.FlowDirection.LeftToRight;
#endif
        view.InvalidateMeasure();
    }

    // ── Accessibility ─────────────────────────────────────────────────────

    /// <summary>What the platform's accessibility exposes for one view: name, hint, heading, identifier and inclusion flags.</summary>
    public static string Describe(IView view)
    {
#if IOS || MACCATALYST
        if (Native(view) is not UIKit.UIView v) return "<no view>";
        var header = (v.AccessibilityTraits & UIKit.UIAccessibilityTrait.Header) != 0;
        return $"label={v.AccessibilityLabel ?? "null"} hint={v.AccessibilityHint ?? "null"} header={header} id={v.AccessibilityIdentifier ?? "null"} element={v.IsAccessibilityElement} hidden={v.AccessibilityElementsHidden} group={v.ShouldGroupAccessibilityChildren}";
#elif ANDROID
        if (Native(view) is not Android.Views.View v) return "<no view>";
        using var info = v.CreateAccessibilityNodeInfo();
        if (info is null) return "<no node info>";
        var heading = OperatingSystem.IsAndroidVersionAtLeast(28) && info.Heading;
        var hint = OperatingSystem.IsAndroidVersionAtLeast(26) ? info.HintText : null;
        return $"desc={info.ContentDescription?.ToString() ?? "null"} text={info.Text?.ToString() ?? "null"} hint={hint?.ToString() ?? "null"} heading={heading} viewId={info.ViewIdResourceName ?? "null"} raw-desc={v.ContentDescription ?? "null"} important={v.ImportantForAccessibility} isImportant={v.IsImportantForAccessibility}";
#elif WINDOWS
        // UI Automation's view of the element, through its automation peer (what Narrator reads).
        if (Native(view) is not Microsoft.UI.Xaml.UIElement v) return "<no view>";
        var peer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(v);
        if (peer is null) return "<no peer>";
        string Text(string? value) => string.IsNullOrEmpty(value) ? "null" : value;
        return $"name={Text(peer.GetName())} help={Text(peer.GetHelpText())} heading={peer.GetHeadingLevel()} id={Text(peer.GetAutomationId())} " +
            $"control={peer.IsControlElement()} content={peer.IsContentElement()} view={Microsoft.UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(v)}";
#else
        return "n/a";
#endif
    }

    /// <summary>
    /// The accessibility elements under <paramref name="root"/>, in the platform's order, as their names. iOS: UIKit's
    /// container rules (a hidden subtree is skipped; an element ends the walk; otherwise its <c>accessibilityElements</c>
    /// or subviews). Android: <c>addChildrenForAccessibility</c>, the framework's own flattening, from the root.
    /// </summary>
    public static List<string> Exposed(IView root)
    {
        var result = new List<string>();
#if IOS || MACCATALYST
        if (Outer(root) is UIKit.UIView v) WalkApple(v, result);
#elif ANDROID
        if (Outer(root) is Android.Views.View v) WalkAndroid(v, result, top: true);
#elif WINDOWS
        if (Outer(root) is Microsoft.UI.Xaml.UIElement v) WalkWindowsVisual(v, result);
#endif
        return result;
    }

#if WINDOWS
    // UI Automation's content view, as a screen reader walks it: a content element is read (its name), and its children
    // are walked too only when it has no name of its own (a named container is one stop).
    // A panel has no peer of its own (CreatePeerForElement returns null): its visual children are walked, each element with
    // a peer contributing its peer subtree, as UI Automation builds its tree.
    private static void WalkWindowsVisual(Microsoft.UI.Xaml.DependencyObject node, List<string> result)
    {
        if (node is Microsoft.UI.Xaml.UIElement element)
        {
            if (element.Visibility != Microsoft.UI.Xaml.Visibility.Visible) return;
            if (Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(element) is { } peer)
            {
                WalkWindows(peer, result);
                return;
            }
        }
        for (var i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node); i++)
            WalkWindowsVisual(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i), result);
    }

    private static void WalkWindows(Microsoft.UI.Xaml.Automation.Peers.AutomationPeer peer, List<string> result)
    {
        if (peer.IsOffscreen()) return;
        var named = peer.GetName() is { Length: > 0 };
        if (peer.IsContentElement() && named)
        {
            result.Add(peer.GetName());
            return;
        }
        foreach (var child in peer.GetChildren() ?? []) WalkWindows(child, result);
    }
#endif

#if IOS || MACCATALYST
    // The accessible name only; an element without one shows as <unnamed Type>, its identifier kept apart as a
    // diagnostic (spec 905 §4 review R8: identity isn't a name).
    private static string Name(UIKit.UIView v) =>
        v.AccessibilityLabel is { Length: > 0 } label ? label
        : v is UIKit.UILabel { Text: { Length: > 0 } text } ? text
        : $"<unnamed {v.GetType().Name}{(v.AccessibilityIdentifier is { Length: > 0 } id ? " id=" + id : "")}>";

    private static void WalkApple(UIKit.UIView v, List<string> result)
    {
        if (v.Hidden || v.Alpha < 0.01 || v.AccessibilityElementsHidden) return;
        if (v.IsAccessibilityElement)
        {
            result.Add(Name(v));
            return;
        }
        if (v.ValueForKey(new Foundation.NSString("accessibilityElements")) is Foundation.NSArray elements)
        {
            for (nuint i = 0; i < elements.Count; i++)
            {
                var e = elements.GetItem<Foundation.NSObject>(i);
                if (e is UIKit.UIView ev) WalkApple(ev, result);
                else if (e is not null) result.Add(e.ValueForKey(new Foundation.NSString("accessibilityLabel"))?.ToString() ?? e.GetType().Name);
            }
            return;
        }
        foreach (var child in v.Subviews) WalkApple(child, result);
    }

    [DllImport("/usr/lib/libAccessibility.dylib", EntryPoint = "_AXSSetAutomationEnabled")]
    private static extern void SetAutomationEnabled(int enabled);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern void SendNint(IntPtr receiver, IntPtr selector, nint value);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern void SendTranslation(IntPtr receiver, IntPtr selector, CoreGraphics.CGPoint translation, IntPtr view);

    [DllImport("/usr/lib/libAccessibility.dylib", EntryPoint = "_AXSAutomationEnabled")]
    private static extern int AutomationEnabled();

    private static int? s_priorAutomation;

    /// <summary>
    /// Loads UIKit's accessibility runtime, as UI test frameworks do (spec 904 §5's carousel fixtures). The switch is a
    /// persisted preference (<c>com.apple.Accessibility AutomationEnabled</c>; a simulator keeps it across launches,
    /// checked on the iPad: 1 after a run), so its prior value is saved here and put back when the run ends.
    /// </summary>
    public static async Task EnableAccessibilityRuntime()
    {
        s_priorAutomation ??= AutomationEnabled();
        SetAutomationEnabled(1);
        await Task.Delay(500);
    }

    /// <summary>Puts the automation switch back to what it was before the run's first enable.</summary>
    public static void RestoreAccessibilityRuntime()
    {
        if (s_priorAutomation is not { } prior) return;
        SetAutomationEnabled(prior);
        s_priorAutomation = null;
    }
#elif ANDROID
    // The node's own name (what TalkBack reads: MAUI's delegate drops a content description equal to the
    // AutomationId); an unnamed node shows its view id apart, as a diagnostic.
    private static string Name(Android.Views.View v)
    {
        using var info = v.CreateAccessibilityNodeInfo();
        return info?.ContentDescription?.ToString() is { Length: > 0 } d ? d
            : info?.Text?.ToString() is { Length: > 0 } t ? t
            : $"<unnamed {v.GetType().Name}{(info?.ViewIdResourceName is { Length: > 0 } id ? " id=" + id[(id.LastIndexOf('/') + 1)..] : "")}>";
    }

    private static void WalkAndroid(Android.Views.View v, List<string> result, bool top)
    {
        if (v.Visibility != Android.Views.ViewStates.Visible) return;
        if (top && !v.IsImportantForAccessibility && v.ImportantForAccessibility == Android.Views.ImportantForAccessibility.NoHideDescendants) return;
        if (v.IsImportantForAccessibility) result.Add(Name(v));
        if (v is not Android.Views.ViewGroup group) return;
        var children = new Android.Runtime.JavaList<Android.Views.View>();
        group.AddChildrenForAccessibility(children);
        foreach (var child in children) if (child is not null) WalkAndroid(child, result, top: false);
    }

    public static Task EnableAccessibilityRuntime() => Task.CompletedTask;

    public static void RestoreAccessibilityRuntime() { }
#else
    public static Task EnableAccessibilityRuntime() => Task.CompletedTask;

    public static void RestoreAccessibilityRuntime() { }
#endif

    // ── Inclusion layers (spec 905 §4 review R1) ───────────────────────────

    /// <summary>The native inclusion flags: iOS IsAccessibilityElement and AccessibilityElementsHidden; Android the raw importance.</summary>
    public readonly record struct Flags(bool Element, bool Hidden, int Importance)
    {
        public override string ToString() => DeviceInfo.Platform == DevicePlatform.Android
            ? $"importance {(Importance switch { 0 => "Auto", 1 => "Yes", 2 => "No", 4 => "NoHide", _ => Importance.ToString() })}"
            : $"element {Element} hidden {Hidden}";
    }

    public static Flags ReadFlags(IView view)
    {
#if IOS || MACCATALYST
        return Native(view) is UIKit.UIView v ? new(v.IsAccessibilityElement, v.AccessibilityElementsHidden, 0) : default;
#elif ANDROID
        return Native(view) is Android.Views.View v ? new(false, false, (int)v.ImportantForAccessibility) : default;
#elif WINDOWS
        // WinUI's inclusion is the element's accessibility view: Content (read), Control, or Raw (not exposed).
        return Native(view) is Microsoft.UI.Xaml.UIElement v
            ? new(Microsoft.UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(v) == Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Content,
                Microsoft.UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(v) == Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw,
                (int)Microsoft.UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(v))
            : default;
#else
        return default;
#endif
    }

    public static void WriteFlags(IView view, Flags flags)
    {
#if IOS || MACCATALYST
        if (Native(view) is not UIKit.UIView v) return;
        v.IsAccessibilityElement = flags.Element;
        v.AccessibilityElementsHidden = flags.Hidden;
#elif ANDROID
        if (Native(view) is Android.Views.View v) v.ImportantForAccessibility = (Android.Views.ImportantForAccessibility)flags.Importance;
#elif WINDOWS
        if (Native(view) is Microsoft.UI.Xaml.UIElement v)
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(v, (Microsoft.UI.Xaml.Automation.Peers.AccessibilityView)flags.Importance);
#endif
    }

    /// <summary>The declared inclusion, each nullable flag on its own (MAUI's per-platform meaning).</summary>
    public static void ApplyDeclared(IView view, bool? inTree, bool? excluded)
    {
#if IOS || MACCATALYST
        if (Native(view) is not UIKit.UIView v) return;
        if (inTree is { } t) v.IsAccessibilityElement = t;
        if (excluded is { } e) v.AccessibilityElementsHidden = e;
#elif ANDROID
        if (Native(view) is not Android.Views.View v) return;
        if (excluded == true) v.ImportantForAccessibility = Android.Views.ImportantForAccessibility.NoHideDescendants;
        else if (inTree is { } t) v.ImportantForAccessibility = t ? Android.Views.ImportantForAccessibility.Yes : Android.Views.ImportantForAccessibility.No;
#endif
    }

    /// <summary>
    /// R1's three layers on a native: the intrinsic default (captured on a fresh native of the same kind with no
    /// semantics), then MAUI's semantic promotion recomputed (Semantics remapped), then the declared inclusion.
    /// </summary>
    public static void ThreeLayer(IView view, Flags intrinsic, bool? inTree, bool? excluded)
    {
        WriteFlags(view, intrinsic);
#if ANDROID
        // MAUI's promotion also installs an AndroidX delegate, and clearing it through ViewCompat installs a default one,
        // which keeps an Auto view important. The fresh native has none: remove it, and let the remap re-install it.
        if (Native(view) is Android.Views.View av) av.SetAccessibilityDelegate(null);
#endif
        view.Handler?.UpdateValue(nameof(IView.Semantics));
        ApplyDeclared(view, inTree, excluded);
    }

    /// <summary>
    /// B1 (the confirmation round): the three layers keeping the delegate chain. Android unwinds only MAUI's semantic
    /// wrapper (<c>MauiAccessibilityDelegateCompat</c>) when it is the top delegate: its wrapped delegate goes back, and a
    /// raw null only when it wrapped none. Any other delegate (a RecyclerView's, the Controls tap delegate) stays.
    /// </summary>
    public static void ThreeLayerChain(IView view, Flags intrinsic, bool? inTree, bool? excluded)
    {
        WriteFlags(view, intrinsic);
        UnwindMauiDelegate(view);
        view.Handler?.UpdateValue(nameof(IView.Semantics));
        ApplyDeclared(view, inTree, excluded);
    }

    /// <summary>Removes MAUI's semantic wrapper when it is the top delegate, putting back what it wrapped (Android).</summary>
    public static void UnwindMauiDelegate(IView view)
    {
#if ANDROID
        if (Native(view) is not Android.Views.View av) return;
        var element = SemanticElement(av);
        foreach (var target in element == av ? new[] { av } : new[] { av, element })
        {
            if (AndroidX.Core.View.ViewCompat.GetAccessibilityDelegate(target) is not Microsoft.Maui.Platform.MauiAccessibilityDelegateCompat maui) continue;
            maui.Handler = null;
            if (maui.WrappedDelegate is { } wrapped) AndroidX.Core.View.ViewCompat.SetAccessibilityDelegate(target, wrapped);
            else target.SetAccessibilityDelegate(null);
        }
#endif
    }

#if ANDROID
    // MAUI's PlatformInterop.getSemanticPlatformElement (internal): a SearchView's text field, a TextInputLayout's EditText.
    private static Android.Views.View SemanticElement(Android.Views.View view) => view switch
    {
        AndroidX.AppCompat.Widget.SearchView search => search.FindViewById(Resource.Id.search_src_text) ?? view,
        Google.Android.Material.TextField.TextInputLayout layout when layout.EditText is { } edit => edit,
        _ => view,
    };
#endif

    /// <summary>The accessibility delegate chain, outermost first (Android); "-" elsewhere.</summary>
    public static string DelegateChain(IView view)
    {
#if ANDROID
        if (Native(view) is not Android.Views.View v) return "<no view>";
        var element = SemanticElement(v);
        var names = new List<string>();
        var d = AndroidX.Core.View.ViewCompat.GetAccessibilityDelegate(element);
        for (var i = 0; d is not null && i < 8; i++)
        {
            names.Add(d.GetType().Name);
            d = (d as Microsoft.Maui.Platform.AccessibilityDelegateCompatWrapper)?.WrappedDelegate;
        }
        return names.Count == 0 ? "none" : string.Join(" > ", names);
#else
        return "-";
#endif
    }

    /// <summary>The node's collection info and its actions (Android): what a delegate chain contributes.</summary>
    public static string NodeExtras(IView view)
    {
#if ANDROID
        if (Native(view) is not Android.Views.View v) return "<no view>";
        using var info = v.CreateAccessibilityNodeInfo();
        if (info is null) return "<no node info>";
        var collection = info.GetCollectionInfo() is { } ci ? $"collection {ci.RowCount}x{ci.ColumnCount}" : "no collection";
        var actions = (info.ActionList ?? []).Select(a => a.Id switch
        {
            0x10 => "click",
            0x1000 => "scrollForward",
            0x2000 => "scrollBackward",
            0x1 => "focus",
            0x40 => "a11yFocus",
            0x80 => "clearA11yFocus",
            0x4 => "select",
            0x20 => "longClick",
            _ => a.Id < 0x1000000 ? $"0x{a.Id:x}" : Android.App.Application.Context.Resources?.GetResourceEntryName(a.Id) ?? $"0x{a.Id:x}",
        });
        return $"{collection}; actions [{string.Join(",", actions)}]; important={v.IsImportantForAccessibility}";
#else
        return "-";
#endif
    }

    // ── Geometry ──────────────────────────────────────────────────────────

    /// <summary>The presented bounds in window coordinates (transforms applied), device-independent units.</summary>
    public static Rect Presented(IView view)
    {
#if IOS || MACCATALYST
        if (Outer(view) is not UIKit.UIView v) return Rect.Zero;
        var f = v.ConvertRectToView(v.Bounds, null);
        return new Rect(f.X, f.Y, f.Width, f.Height);
#elif ANDROID
        if (Outer(view) is not Android.Views.View v || v.Parent is not Android.Views.View parent) return Rect.Zero;
        var d = v.Context?.Resources?.DisplayMetrics?.Density ?? 1;
        var r = new Android.Graphics.RectF(0, 0, v.Width, v.Height);
        v.Matrix!.MapRect(r);
        var at = new int[2];
        parent.GetLocationInWindow(at);
        return new Rect((at[0] + v.Left + r.Left) / d, (at[1] + v.Top + r.Top) / d, r.Width() / d, r.Height() / d);
#elif WINDOWS
        // The element's bounds through its render transform, in the window's content coordinates (DIPs).
        if (Outer(view) is not Microsoft.UI.Xaml.FrameworkElement v || v.XamlRoot is null) return Rect.Zero;
        var b = v.TransformToVisual(null).TransformBounds(new global::Windows.Foundation.Rect(0, 0, v.ActualWidth, v.ActualHeight));
        return new Rect(b.X, b.Y, b.Width, b.Height);
#else
        return Rect.Zero;
#endif
    }

    /// <summary>The native types: platform view, and its wrapper when there is one.</summary>
    public static string Types(IView view) =>
        $"{view.GetType().Name}→{Native(view)?.GetType().Name ?? "none"}{(view.Handler is IViewHandler { ContainerView: { } cv } ? $" in {cv.GetType().Name}" : "")}";

    /// <summary>The native z order of a view among its siblings: iOS's subview index and layer zPosition; Android's child index, Z and drawing order.</summary>
    public static string ZOrder(IView view)
    {
#if IOS || MACCATALYST
        if (Outer(view) is not UIKit.UIView v || v.Superview is not { } s) return "-";
        return $"index {Array.IndexOf(s.Subviews, v)}/{s.Subviews.Length} zPosition {v.Layer.ZPosition}";
#elif ANDROID
        if (Outer(view) is not Android.Views.View v || v.Parent is not Android.Views.ViewGroup g) return "-";
        return $"index {g.IndexOfChild(v)}/{g.ChildCount} z {v.GetZ()}";
#elif WINDOWS
        if (Outer(view) is not Microsoft.UI.Xaml.UIElement v || Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(v) is not Microsoft.UI.Xaml.Controls.Panel p) return "-";
        return $"index {p.Children.IndexOf(v)}/{p.Children.Count} zIndex {Microsoft.UI.Xaml.Controls.Canvas.GetZIndex(v)}";
#else
        return "-";
#endif
    }

    // ── Gesture input ─────────────────────────────────────────────────────

    /// <summary>Whether the iOS host driver performs real touches for this run (host-gestures.py).</summary>
    public static bool HostGestures => DeviceInfo.Platform == DevicePlatform.iOS && Environment.GetEnvironmentVariable("REACTOR_HOST_GESTURES") == "1";

#if IOS || ANDROID
    private static int s_gestures = 9000;
#endif

    /// <summary>
    /// Asks the host for a real horizontal drag from <paramref name="view"/>'s presented centre (iOS: XCUITest through
    /// host-gestures.py, window points; Android: run.sh's <c>input motionevent</c>, screen pixels). Returns false when no
    /// host driver is available.
    /// </summary>
    public static bool HostDrag(IView view, double dx, int moveMs)
    {
        var c = Presented(view).Center;
#if IOS
        if (!HostGestures) return false;
        Console.WriteLine($"REACTOR-GESTURE {++s_gestures} {c.X:0} {c.Y:0} {dx:0} {moveMs} 0");
        return true;
#elif ANDROID
        if (Outer(view) is not Android.Views.View v) return false;
        var d = v.Context?.Resources?.DisplayMetrics?.Density ?? 1;
        var decor = (v.RootView ?? v);
        var origin = new int[2];
        decor.GetLocationOnScreen(origin);
        Console.WriteLine($"REACTOR-GESTURE {++s_gestures} {origin[0] + c.X * d:0} {origin[1] + c.Y * d:0} {dx * d:0} {moveMs} 0");
        return true;
#else
        return false;
#endif
    }

    /// <summary>
    /// A synthesized drag in process: Android's touch events dispatched to the decor view at the presented centre;
    /// on Apple platforms MAUI's own recognizers driven through their states (a swipe recognizer of the matching
    /// direction is recognized; the pan recognizer gets a translation per step). Returns what it drove.
    /// </summary>
    public static async Task<string> SyntheticDrag(Window window, IView view, double dx, double dy, int steps = 8, int stepMs = 16)
    {
#if ANDROID
        if (Outer(view) is not Android.Views.View v) return "no native";
        var activity = (Android.App.Activity)window.Handler!.PlatformView!;
        var decor = activity.Window!.DecorView;
        var d = v.Context?.Resources?.DisplayMetrics?.Density ?? 1;
        var origin = new int[2];
        decor.GetLocationInWindow(origin);
        var c = Presented(view).Center;
        float x0 = (float)(c.X * d) - origin[0], y0 = (float)(c.Y * d) - origin[1];
        var down = Android.OS.SystemClock.UptimeMillis();
        var t = down;
        void Send(Android.Views.MotionEventActions action, float x, float y)
        {
            using var e = Android.Views.MotionEvent.Obtain(down, t, action, x, y, 0)!;
            decor.DispatchTouchEvent(e);
        }
        Send(Android.Views.MotionEventActions.Down, x0, y0);
        for (var i = 1; i <= steps; i++)
        {
            await Task.Delay(stepMs);
            t += stepMs;
            Send(Android.Views.MotionEventActions.Move, x0 + (float)(dx * d) * i / steps, y0 + (float)(dy * d) * i / steps);
        }
        t += 8;
        Send(Android.Views.MotionEventActions.Up, x0 + (float)(dx * d), y0 + (float)(dy * d));
        await Task.Delay(50);
        return "android touch events";
#elif IOS || MACCATALYST
        if (Native(view) is not UIKit.UIView v) return "no native";
        // MAUI attaches recognizers to the wrapper when the view has one.
        var recognizers = (v.GestureRecognizers ?? []).Concat((Outer(view) as UIKit.UIView)?.GestureRecognizers ?? []).Distinct().ToArray();
        var setState = ObjCRuntime.Selector.GetHandle("setState:");
        var driven = new List<string>();
        // A swipe: the recognizer whose configured direction matches the drag's dominant axis.
        var dir = Math.Abs(dx) >= Math.Abs(dy)
            ? (dx >= 0 ? UIKit.UISwipeGestureRecognizerDirection.Right : UIKit.UISwipeGestureRecognizerDirection.Left)
            : (dy >= 0 ? UIKit.UISwipeGestureRecognizerDirection.Down : UIKit.UISwipeGestureRecognizerDirection.Up);
        foreach (var swipe in recognizers.OfType<UIKit.UISwipeGestureRecognizer>().Where(s => s.Direction == dir))
        {
            SendNint(swipe.Handle, setState, (nint)(long)UIKit.UIGestureRecognizerState.Recognized);
            await Task.Delay(30);
            SendNint(swipe.Handle, setState, (nint)(long)UIKit.UIGestureRecognizerState.Possible);
            driven.Add($"swipe {dir}");
        }
        var setTranslation = ObjCRuntime.Selector.GetHandle("setTranslation:inView:");
        foreach (var pan in recognizers.OfType<UIKit.UIPanGestureRecognizer>())
        {
            SendTranslation(pan.Handle, setTranslation, new CoreGraphics.CGPoint(0, 0), v.Handle);
            SendNint(pan.Handle, setState, (nint)(long)UIKit.UIGestureRecognizerState.Began);
            await Task.Delay(stepMs);
            for (var i = 1; i <= steps; i++)
            {
                SendTranslation(pan.Handle, setTranslation, new CoreGraphics.CGPoint(dx * i / steps, dy * i / steps), v.Handle);
                SendNint(pan.Handle, setState, (nint)(long)UIKit.UIGestureRecognizerState.Changed);
                await Task.Delay(stepMs);
            }
            SendNint(pan.Handle, setState, (nint)(long)UIKit.UIGestureRecognizerState.Ended);
            await Task.Delay(30);
            SendNint(pan.Handle, setState, (nint)(long)UIKit.UIGestureRecognizerState.Possible);
            driven.Add("pan");
        }
        return driven.Count == 0 ? $"no recognizer on {v.GetType().Name} ({recognizers.Length} attached)" : "states: " + string.Join(", ", driven);
#elif WINDOWS
        // A real mouse drag from the presented centre (spec 908 WI1): MAUI's Windows pan and swipe recognizers read pointer
        // input, so the same path a user's drag takes.
        if (Outer(view) is not Microsoft.UI.Xaml.FrameworkElement v) return "no native";
        // The drag is physical (dx, dy on screen): both ends are window points mapped into the element's own space (a
        // rotated element's local axes aren't the screen's), where WinInput takes them; a linear map keeps it straight.
        var p = Presented(view).Center;
        var toLocal = v.TransformToVisual(null).Inverse;
        var from = toLocal.TransformPoint(new global::Windows.Foundation.Point(p.X, p.Y));
        var to = toLocal.TransformPoint(new global::Windows.Foundation.Point(p.X + dx, p.Y + dy));
        await WinInput.Drag(v, new Point(from.X, from.Y), new Point(to.X, to.Y), steps, stepMs);
        return "windows SendInput drag";
#else
        await Task.CompletedTask;
        return "n/a";
#endif
    }

    /// <summary>The recognizers attached to the native view, by type (and a swipe's direction).</summary>
    public static string Recognizers(IView view)
    {
#if IOS || MACCATALYST
        if (Native(view) is not UIKit.UIView v) return "-";
        var all = (v.GestureRecognizers ?? []).Concat((Outer(view) as UIKit.UIView)?.GestureRecognizers ?? []).Distinct();
        return string.Join(",", all.Select(r => r is UIKit.UISwipeGestureRecognizer s ? $"swipe:{s.Direction}" : r.GetType().Name));
#elif ANDROID
        return Native(view) is Android.Views.View ? "touch listener (MAUI's GesturePlatformManager)" : "-";
#elif WINDOWS
        return Native(view) is Microsoft.UI.Xaml.UIElement ? "pointer and manipulation handlers (MAUI's GesturePlatformManager)" : "-";
#else
        return "-";
#endif
    }
}
