using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>A window's view of the theme, for the divergence diagnostic (spec 905 §2.5 rule 5).</summary>
internal interface IThemeProbe
{
    /// <summary>The window the check is about; reports are once per kind and window.</summary>
    object Window { get; }

    /// <summary>Runs <paramref name="callback"/> on the window's thread after <paramref name="frames"/> frame callbacks.</summary>
    void AfterFrames(int frames, Action callback);

    /// <summary>The window's platform appearance, or null when it can't be read.</summary>
    AppTheme? PlatformTheme();
}

/// <summary>
/// Reports, never repairs, a disagreement between the announced theme, <c>RequestedTheme</c> and the window's
/// platform appearance, read from a settled observation: two frame callbacks after the announcement, and only while
/// the generation hasn't moved (spec 905 §2.5 rules 4–5).
/// </summary>
internal static class ThemeDivergence
{
    internal const string NestedSet = "nested-set";
    internal const string StalePlatform = "stale-platform";

    private static readonly ConditionalWeakTable<object, HashSet<string>> Reported = [];

    public static void Schedule(IThemeProbe probe, ThemeSource source, ThemeSource.Snapshot announced) =>
        probe.AfterFrames(2, () => Check(probe, source, announced));

    internal static void Check(IThemeProbe probe, ThemeSource source, ThemeSource.Snapshot announced)
    {
        // A newer announcement is still propagating: its own check reports.
        if (source.Read().Generation != announced.Generation) return;
        var dark = announced.Theme == AppTheme.Dark;
        if (source.Requested() is { } requested && requested == AppTheme.Dark != dark)
            Report(probe, NestedSet,
                $"MAUI announced {announced.Theme} but RequestedTheme reads {requested}: a UserAppTheme set made during a theme change was suppressed. Reactor's themed views follow the announced theme. Set UserAppTheme from a posted callback instead.");
        else if (probe.PlatformTheme() is { } platform && platform == AppTheme.Dark != dark)
            Report(probe, StalePlatform,
                $"MAUI announced {announced.Theme} but the window's platform appearance is {platform}. Reactor's themed views follow the announced theme.");
    }

    private static void Report(IThemeProbe probe, string kind, string message)
    {
        var kinds = Reported.GetOrCreateValue(probe.Window);
        lock (kinds)
            if (!kinds.Add(kind)) return;
        LookReports.Observer?.Invoke("ThemeDivergence", message);
        Core.Diagnostics.DiagnosticLog.Warning(Core.Diagnostics.LogCategory.Reactor, "ThemeDivergence", message);
    }
}

/// <summary>The platform probe of a MAUI window: its appearance and the platform's frame callbacks.</summary>
internal sealed class WindowThemeProbe(Func<Window?> window) : IThemeProbe
{
    private readonly object _key = new();

    public object Window => window() ?? _key;

    public void AfterFrames(int frames, Action callback)
    {
        if (frames <= 0)
        {
            callback();
            return;
        }
#if IOS || MACCATALYST
        CoreAnimation.CADisplayLink? link = null;
        link = CoreAnimation.CADisplayLink.Create(() =>
        {
            link?.Invalidate();
            AfterFrames(frames - 1, callback);
        });
        link.AddToRunLoop(Foundation.NSRunLoop.Main, Foundation.NSRunLoopMode.Common);
#elif ANDROID
        global::Android.Views.Choreographer.Instance!.PostFrameCallback(new FrameCallback(() => AfterFrames(frames - 1, callback)));
#elif WINDOWS
        // Spec 908: XAML's per-frame callback.
        EventHandler<object>? onFrame = null;
        onFrame = (_, _) =>
        {
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= onFrame;
            AfterFrames(frames - 1, callback);
        };
        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += onFrame;
#else
        // No frame source: the check reads the appearance as unknown, so only RequestedTheme is compared.
        callback();
#endif
    }

    public AppTheme? PlatformTheme()
    {
#if IOS || MACCATALYST
        if (window()?.Handler?.PlatformView is not UIKit.UIWindow platform) return null;
        // MAUI applies UserAppTheme as the root view controller's override, so the window's own traits can lag; the
        // root view's are what the window's content shows.
        var traits = platform.RootViewController?.View?.TraitCollection ?? platform.TraitCollection;
        return traits.UserInterfaceStyle switch
        {
            UIKit.UIUserInterfaceStyle.Dark => AppTheme.Dark,
            UIKit.UIUserInterfaceStyle.Light => AppTheme.Light,
            _ => null,
        };
#elif ANDROID
        if (window()?.Handler?.PlatformView is not global::Android.App.Activity activity
            || activity.Resources?.Configuration is not { } configuration) return null;
        return (configuration.UiMode & global::Android.Content.Res.UiMode.NightMask) switch
        {
            global::Android.Content.Res.UiMode.NightYes => AppTheme.Dark,
            global::Android.Content.Res.UiMode.NightNo => AppTheme.Light,
            _ => null,
        };
#elif WINDOWS
        // The theme the window's content resolves (MAUI applies UserAppTheme as the root's RequestedTheme).
        if ((window()?.Handler?.PlatformView as Microsoft.UI.Xaml.Window)?.Content is not Microsoft.UI.Xaml.FrameworkElement content) return null;
        return content.ActualTheme switch
        {
            Microsoft.UI.Xaml.ElementTheme.Dark => AppTheme.Dark,
            Microsoft.UI.Xaml.ElementTheme.Light => AppTheme.Light,
            _ => null,
        };
#else
        return null;
#endif
    }

#if ANDROID
    private sealed class FrameCallback(Action callback) : Java.Lang.Object, global::Android.Views.Choreographer.IFrameCallback
    {
        public void DoFrame(long frameTimeNanos) => callback();
    }
#endif
}
