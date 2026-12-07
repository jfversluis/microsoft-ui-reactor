#if IOS || MACCATALYST
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// MB2: a Reactor menu-bar item's native command, created by Reactor without MAUI's base (so MAUI's index never names it):
/// Reactor's selector, or for a disabled item one nobody implements (MB5: UIKit finds no target, so the item shows
/// disabled and its key is inert), and the item's token in the property list.
/// </summary>
internal sealed class ReactorMenuBarItemHandler : Microsoft.Maui.Handlers.MenuFlyoutItemHandler
{
    internal const string CommandSelector = "reactorMenuCommand:";
    internal const string DisabledSelector = "reactorMenuCommandDisabled:";

    protected override UIKit.UIMenuElement CreatePlatformElement()
    {
        var item = (ReactorMenuBarItem)VirtualView;
        var selector = new ObjCRuntime.Selector(item.Disabled ? DisabledSelector : CommandSelector);
        var token = new Foundation.NSString(item.Token);
        var image = item.IconFile is { Length: > 0 } file ? UIKit.UIImage.FromBundle(file) : null;
        UIKit.UICommand command;
        // Apple platforms use the first accelerator (AC2); MAUI's literal modifiers (AC1).
        if (item.KeyboardAccelerators.FirstOrDefault() is { Key: { Length: > 0 } key } accelerator)
        {
            UIKit.UIKeyModifierFlags flags = 0;
            if (accelerator.Modifiers.HasFlag(KeyboardAcceleratorModifiers.Shift)) flags |= UIKit.UIKeyModifierFlags.Shift;
            if (accelerator.Modifiers.HasFlag(KeyboardAcceleratorModifiers.Ctrl)) flags |= UIKit.UIKeyModifierFlags.Control;
            if (accelerator.Modifiers.HasFlag(KeyboardAcceleratorModifiers.Alt)) flags |= UIKit.UIKeyModifierFlags.Alternate;
            if (accelerator.Modifiers.HasFlag(KeyboardAcceleratorModifiers.Cmd)) flags |= UIKit.UIKeyModifierFlags.Command;
            // UIKeyCommand wants a lower-case letter (an upper-case one with Shift silently breaks the menu, MAUI #35279).
            var input = key.Length == 1 && char.IsAsciiLetter(key[0]) ? char.ToLowerInvariant(key[0]).ToString() : key;
            // MB12: a key equivalent the system's menus already use leaves UIKit's build without Reactor's menu at all
            // (⌘U, Underline, on the iPad): the item stays, its accelerator is left out, with a diagnostic.
            if (SystemKeys.Owner(input, flags) is { } owner)
            {
                MenuBars.AcceleratorDropped(item.Text, accelerator.Modifiers, key, owner);
                command = UIKit.UICommand.Create(item.Text, image, selector, token);
            }
            else command = UIKit.UIKeyCommand.Create(item.Text, image, selector, input, flags, token);
        }
        else command = UIKit.UICommand.Create(item.Text, image, selector, token);
        if (item.Disabled) command.Attributes = UIKit.UIMenuElementAttributes.Disabled;
        return command;
    }
}

/// <summary>
/// MB12: the key equivalents of the menus UIKit put in the builder MAUI's <c>BuildMenu</c> is filling (the system's own,
/// read once per build), so a Reactor accelerator that collides can be left out.
/// </summary>
internal static class SystemKeys
{
    private static readonly global::System.Reflection.PropertyInfo? BuilderProperty =
        typeof(Microsoft.Maui.MauiUIApplicationDelegate).GetProperty("MenuBuilder", global::System.Reflection.BindingFlags.Instance | global::System.Reflection.BindingFlags.NonPublic);

    private static IntPtr s_builder;
    private static Dictionary<(string Input, UIKit.UIKeyModifierFlags Flags), string>? s_keys;

    /// <summary>The title of the system command that already uses this key equivalent, or null (also when unknown).</summary>
    public static string? Owner(string input, UIKit.UIKeyModifierFlags flags)
    {
        if (Microsoft.Maui.MauiUIApplicationDelegate.Current is not { } app
            || BuilderProperty?.GetValue(app) is not UIKit.IUIMenuBuilder builder) return null;
        var handle = (builder as ObjCRuntime.INativeObject)?.Handle ?? IntPtr.Zero;
        if (s_keys is null || handle != s_builder)
        {
            s_builder = handle;
            s_keys = [];
            if (builder.GetMenu("com.apple.menu.root") is { } root) Collect(root, s_keys);
        }
        return s_keys.TryGetValue((input.ToLowerInvariant(), flags), out var title) ? title : null;
    }

    private static void Collect(UIKit.UIMenuElement element, Dictionary<(string, UIKit.UIKeyModifierFlags), string> keys)
    {
        switch (element)
        {
            case UIKit.UIKeyCommand { Input: { Length: > 0 } input } command
                when command.Action is not { Name: ReactorMenuBarItemHandler.CommandSelector or ReactorMenuBarItemHandler.DisabledSelector }:
                keys.TryAdd((input.ToString().ToLowerInvariant(), command.ModifierFlags), command.Title);
                break;
            case UIKit.UIMenu menu:
                foreach (var child in menu.Children) Collect(child, keys);
                break;
        }
    }
}

/// <summary>
/// MB3: Reactor's selector on the app delegate's class, added once at run time (a new selector; nothing replaced or
/// overridden), which verifies each command's token (MB4). MB7's tracking observers (Mac) and MB8's activation request are
/// installed with it.
/// </summary>
internal static unsafe class MenuBarHost
{
    private static bool s_installed;
    private static string? s_failure;

    [DllImport("/usr/lib/libobjc.dylib")] private static extern IntPtr object_getClass(IntPtr obj);
    [DllImport("/usr/lib/libobjc.dylib")] private static extern byte class_addMethod(IntPtr cls, IntPtr name, IntPtr imp, string types);
    [DllImport("/usr/lib/libobjc.dylib")] private static extern byte class_respondsToSelector(IntPtr cls, IntPtr sel);
    [DllImport("/usr/lib/libobjc.dylib")] private static extern IntPtr sel_registerName(string name);

    /// <summary>Test seam: forces the next install to fail with this reason (device mutant C1).</summary>
    internal static string? ForcedFailure;

    /// <summary>Test seam: how many times the selector was added (MB3: once per app run).</summary>
    internal static int AddAttempts;

    public static bool Ensure(Page page, out string reason)
    {
        reason = "";
        if (ForcedFailure is { } forced) { reason = forced; return false; }
        if (s_installed) return true;
        if (s_failure is { } failure) { reason = failure; return false; }
        var factory = IPlatformApplication.Current?.Services?.GetService(typeof(IMauiHandlersFactory)) as IMauiHandlersFactory;
        if (factory?.GetHandlerType(typeof(ReactorMenuBarItem)) != typeof(ReactorMenuBarItemHandler))
        {
            reason = "Reactor's menu item handler isn't registered (call UseReactorDirectViews() on the MauiAppBuilder)";
            return false; // retried: the app may not be built yet
        }
        if (UIKit.UIApplication.SharedApplication.Delegate is not Foundation.NSObject appDelegate)
        {
            reason = "there is no app delegate yet";
            return false;
        }
        var cls = object_getClass(appDelegate.Handle);
        var selector = sel_registerName(ReactorMenuBarItemHandler.CommandSelector);
        if (class_respondsToSelector(cls, selector) != 0)
        {
            s_failure = $"the app delegate's class already responds to {ReactorMenuBarItemHandler.CommandSelector}";
            reason = s_failure;
            return false;
        }
        AddAttempts++;
        if (class_addMethod(cls, selector, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&OnCommand, "v@:@") == 0)
        {
            s_failure = $"{ReactorMenuBarItemHandler.CommandSelector} couldn't be added to the app delegate's class";
            reason = s_failure;
            return false;
        }
        s_installed = true;
        Observe();
        return true;
    }

    [UnmanagedCallersOnly]
    private static void OnCommand(IntPtr self, IntPtr selector, IntPtr sender)
    {
        try
        {
            var token = (ObjCRuntime.Runtime.GetNSObject(sender) as UIKit.UICommand)?.PropertyList?.ToString();
            MenuBars.Dispatch(token);
        }
        catch (Exception error)
        {
            Trace.TraceError($"Reactor: a menu-bar command failed: {error}");
        }
    }

    private static void Observe()
    {
        var center = Foundation.NSNotificationCenter.DefaultCenter;
#if MACCATALYST
        // MB7: AppKit posts its menu tracking on the process's default center.
        center.AddObserver(new Foundation.NSString("NSMenuDidBeginTrackingNotification"), _ => MenuBars.Tracking = true);
        center.AddObserver(new Foundation.NSString("NSMenuDidEndTrackingNotification"), _ => MenuBars.TrackingEnded());
#endif
        // MB8: a build without an active scene drops the page's menus and activation doesn't rebuild (I15f).
        center.AddObserver(UIKit.UIScene.DidActivateNotification, _ => MenuBars.SceneActivated(static () => UIKit.UIMenuSystem.MainSystem.SetNeedsRebuild()));
    }
}
#endif
