using Microsoft.Maui.Handlers;

namespace Reactor.Maui.DeviceTests;

// Spec 906 §7 revision 2 (rows I18–I21): prototypes that the characterizations need registered as MAUI handlers. They are
// test-only stand-ins for designs under review, labelled "prototype" wherever they're logged; none is product code.
//   ProbeMenuItem         a menu-bar item whose native command carries its own identity token and selector (B1)
//   ProbeHostPage         a page whose native host is the prototype's own: a focus environment on Apple (B3), a key
//                         dispatcher on Android (B4)
public static class CharacterizationProbes
{
    public static MauiAppBuilder UseCharacterizationProbes(this MauiAppBuilder builder) =>
        builder.ConfigureMauiHandlers(handlers =>
        {
#if IOS || MACCATALYST
            handlers.AddHandler<ProbeMenuItem, ProbeMenuItemHandler>();
            handlers.AddHandler<ProbeHostPage, ProbeFocusPageHandler>();
#elif ANDROID
            handlers.AddHandler<ProbeHostPage, ProbeKeyPageHandler>();
#elif WINDOWS
            // Spec 908 revision 8 (W70): a carousel handler of the shape the port would register.
            handlers.AddHandler<Fixtures.WinOwnedCarousel, Fixtures.WinOwnedCarouselHandler>();
#endif
        });
}

/// <summary>A menu-bar item whose native command (prototype) carries <see cref="Token"/> and is sent to <see cref="Selector"/>.</summary>
public sealed class ProbeMenuItem : MenuFlyoutItem
{
    public string Token { get; set; } = "";
    public string Selector { get; set; } = "reactorProbeMenu:";

    /// <summary>The native command is created with the disabled attribute (no validation of the prototype's own).</summary>
    public bool Disabled { get; set; }
}

/// <summary>A page whose native host is the prototype's (Apple: a focus environment; Android: a key dispatcher).</summary>
public sealed class ProbeHostPage : ContentPage
{
    /// <summary>Apple: called for every focus update the page's host is asked about; true lets UIKit proceed.</summary>
    public Func<object, bool>? ShouldUpdateFocus { get; set; }
    public Action<object>? DidUpdateFocus { get; set; }

    /// <summary>Android: called for every key event the page's host dispatches; true consumes it.</summary>
    public Func<object, bool>? DispatchKey { get; set; }

    /// <summary>Whether the platform view is the prototype's host (a positive control).</summary>
    public bool HostAttached { get; set; }
}

#if IOS || MACCATALYST
public sealed class ProbeMenuItemHandler : MenuFlyoutItemHandler
{
    /// <summary>Every native command the prototype created, with its token, oldest first.</summary>
    public static List<(string Token, UIKit.UICommand Command)> Created { get; } = [];

    /// <summary>Every handler-based action the prototype created, with its token.</summary>
    public static List<(string Token, UIKit.UIAction Action)> CreatedActions { get; } = [];

    protected override UIKit.UIMenuElement CreatePlatformElement()
    {
        var item = (ProbeMenuItem)VirtualView;
        var token = new Foundation.NSString(item.Token);
        if (item.Selector == "action")
        {
            // A handler-based action: no selector, no responder chain; the closure is the identity.
            UIKit.UIAction? action = null;
            action = UIKit.UIAction.Create(item.Text, null, null, a => DesktopPlatform.ProbeCommandFired?.Invoke("a UIAction's own handler", a));
            action.DiscoverabilityTitle = item.Token;
            CreatedActions.Add((item.Token, action));
            return action;
        }
        var selector = new ObjCRuntime.Selector(item.Selector);
        UIKit.UICommand command;
        if (item.KeyboardAccelerators.FirstOrDefault() is { } accelerator)
        {
            UIKit.UIKeyModifierFlags flags = 0;
            if (accelerator.Modifiers.HasFlag(KeyboardAcceleratorModifiers.Cmd)) flags |= UIKit.UIKeyModifierFlags.Command;
            if (accelerator.Modifiers.HasFlag(KeyboardAcceleratorModifiers.Ctrl)) flags |= UIKit.UIKeyModifierFlags.Control;
            if (accelerator.Modifiers.HasFlag(KeyboardAcceleratorModifiers.Shift)) flags |= UIKit.UIKeyModifierFlags.Shift;
            if (accelerator.Modifiers.HasFlag(KeyboardAcceleratorModifiers.Alt)) flags |= UIKit.UIKeyModifierFlags.Alternate;
            command = UIKit.UIKeyCommand.Create(item.Text, null, selector, (accelerator.Key ?? "").ToLowerInvariant(), flags, token);
        }
        else command = UIKit.UICommand.Create(item.Text, null, selector, token);
        if (item.Disabled) command.Attributes = UIKit.UIMenuElementAttributes.Disabled;
        Created.Add((item.Token, command));
        return command;
    }
}

public sealed class ProbeFocusPageHandler : PageHandler
{
    protected override Microsoft.Maui.Platform.ContentView CreatePlatformView()
    {
        ViewController ??= new ProbeFocusPageViewController(VirtualView, MauiContext!);
        var view = base.CreatePlatformView();
        if (VirtualView is ProbeHostPage page) page.HostAttached = view is ProbeFocusContentView;
        return view;
    }
}

internal sealed class ProbeFocusPageViewController(IView page, IMauiContext context) : Microsoft.Maui.Platform.PageViewController(page, context)
{
    protected override UIKit.UIView CreatePlatformView(IElement view) =>
        new ProbeFocusContentView { CrossPlatformLayout = (IContentView)view, Page = view as ProbeHostPage };
}

/// <summary>The prototype's page content view: MAUI's, plus the focus-environment overrides that call the page's hooks.</summary>
public sealed class ProbeFocusContentView : Microsoft.Maui.Platform.ContentView
{
    public ProbeHostPage? Page { get; set; }

    public override bool ShouldUpdateFocus(UIKit.UIFocusUpdateContext context) =>
        Page?.ShouldUpdateFocus?.Invoke(context) ?? base.ShouldUpdateFocus(context);

    public override void DidUpdateFocus(UIKit.UIFocusUpdateContext context, UIKit.UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        Page?.DidUpdateFocus?.Invoke(context);
    }
}
#endif

#if ANDROID
public sealed class ProbeKeyPageHandler : PageHandler
{
    protected override Microsoft.Maui.Platform.ContentViewGroup CreatePlatformView()
    {
        var view = new ProbeKeyContentViewGroup(Context) { CrossPlatformLayout = VirtualView, Page = VirtualView as ProbeHostPage };
        view.SetClipChildren(false);
        if (VirtualView is ProbeHostPage page) page.HostAttached = true;
        return view;
    }
}

/// <summary>The prototype's page view: MAUI's, plus a key dispatch that the page's hook can consume.</summary>
public sealed class ProbeKeyContentViewGroup(Android.Content.Context context) : Microsoft.Maui.Platform.ContentViewGroup(context)
{
    public ProbeHostPage? Page { get; set; }

    public override bool DispatchKeyEvent(Android.Views.KeyEvent? e) =>
        (e is not null && Page?.DispatchKey?.Invoke(e) == true) || base.DispatchKeyEvent(e);
}
#endif
