namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Reactor's page handler for the pages Reactor creates (spec 906 KA2, KO2): MAUI's, with the keyboard order's host on the
/// page's platform view — Apple's focus environment (a <c>PageViewController</c> whose content view asks
/// <see cref="TabOrder.ShouldUpdateFocus"/>), Android's key dispatcher (a <c>ContentViewGroup</c> whose
/// <c>DispatchKeyEvent</c> asks <see cref="TabOrder.DispatchTab"/>).
/// </summary>
internal sealed class ReactorPageHandler : Microsoft.Maui.Handlers.PageHandler
{
#if IOS || MACCATALYST
    protected override Microsoft.Maui.Platform.ContentView CreatePlatformView()
    {
        ViewController ??= new ReactorPageViewController(VirtualView, MauiContext!);
        return base.CreatePlatformView();
    }
#elif ANDROID
    protected override Microsoft.Maui.Platform.ContentViewGroup CreatePlatformView()
    {
        var view = new ReactorPageViewGroup(Context) { CrossPlatformLayout = VirtualView };
        view.SetClipChildren(false);
        return view;
    }
#endif
}

#if IOS || MACCATALYST
internal sealed class ReactorPageViewController(IView page, IMauiContext context) : Microsoft.Maui.Platform.PageViewController(page, context)
{
    protected override UIKit.UIView CreatePlatformView(IElement view) =>
        new ReactorPageContentView { CrossPlatformLayout = (IContentView)view, Page = view as Page };
}

/// <summary>KA2: MAUI's page content view, an ancestor of every view on the page, asked about every Tab (I19a).</summary>
internal sealed class ReactorPageContentView : Microsoft.Maui.Platform.ContentView
{
    public Page? Page { get; set; }

    public override bool ShouldUpdateFocus(UIKit.UIFocusUpdateContext context)
    {
        if (Page is { } page && !TabOrder.ShouldUpdateFocus(page, (FocusHeading)(int)context.FocusHeading, context.PreviouslyFocusedItem, context.NextFocusedItem))
            return false;
        return base.ShouldUpdateFocus(context);
    }
}
#elif ANDROID
/// <summary>KO2: MAUI's page view group, whose key dispatch runs before the focused view's listeners and MAUI's KeyPress.</summary>
internal sealed class ReactorPageViewGroup(global::Android.Content.Context context) : Microsoft.Maui.Platform.ContentViewGroup(context)
{
    public override bool DispatchKeyEvent(global::Android.Views.KeyEvent? e)
    {
        if (e is { KeyCode: global::Android.Views.Keycode.Tab } key && (key.MetaState & ~global::Android.Views.MetaKeyStates.ShiftMask & ~global::Android.Views.MetaKeyStates.NumLockOn & ~global::Android.Views.MetaKeyStates.CapsLockOn) == 0
            && TabOrder.HandlesTab(this, key)) return true;
        return base.DispatchKeyEvent(e);
    }
}
#endif
