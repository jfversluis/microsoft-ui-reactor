namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>Platform switches of spec 906 §7 that headless tests set.</summary>
internal static class DesktopRules
{
    /// <summary>K-8: on Android a context flyout's long press is MAUI's recognizer, so it needs a Controls view.</summary>
    internal static bool ContextFlyoutNeedsControls
    {
        get => t_contextFlyoutNeedsControls ?? OperatingSystem.IsAndroid();
        set => t_contextFlyoutNeedsControls = value;
    }

    [ThreadStatic] private static bool? t_contextFlyoutNeedsControls;
}
