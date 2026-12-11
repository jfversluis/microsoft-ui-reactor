using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Maui.Hosting;

/// <summary>
/// Opens Reactor windows (spec 908 WM1), with WinUI's names: <see cref="OpenWindow(WindowSpec, Func{Component}, ElementHandlerRegistry?)"/>,
/// <see cref="OpenWindow(WindowSpec, Func{RenderContext, Element}, ElementHandlerRegistry?)"/> and <see cref="Windows"/>, over MAUI's
/// <c>Application.OpenWindow</c>. The app's first window is still the one its <c>CreateWindow</c> returns
/// (<c>new ReactorWindow(...)</c>).
/// </summary>
/// <remarks>
/// Each window has its own tree, scheduler and dialog queue (WM2); closing one unmounts its tree, running every effect
/// cleanup once (WM3). Multiple windows exist on Windows, Mac Catalyst and iPadOS (with scenes enabled in the app's
/// <c>Info.plist</c>); elsewhere <see cref="OpenWindow(WindowSpec, Func{Component}, ElementHandlerRegistry?)"/> throws
/// <see cref="PlatformNotSupportedException"/>.
/// </remarks>
public static class ReactorApp
{
    /// <summary>The Reactor windows the MAUI application has open, in its order.</summary>
    public static IReadOnlyList<ReactorWindow> Windows =>
        Application.Current is { } app ? app.Windows.OfType<ReactorWindow>().ToArray() : Array.Empty<ReactorWindow>();

    /// <summary>
    /// Opens a window whose root is the component <paramref name="root"/> creates. UI thread only. Its tree renders with
    /// <paramref name="registry"/> (<c>MauiHandlers.CreateRegistry()</c> when <see langword="null"/>, as a
    /// <see cref="ReactorWindow"/>'s): pass <c>DirectHandlers.CreateRegistry()</c> for the direct renderer. A window
    /// never takes another window's registry implicitly.
    /// </summary>
    public static ReactorWindow OpenWindow(WindowSpec spec, Func<Component> root, ElementHandlerRegistry? registry = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(root);
        return Open(spec, RootOf(root), registry);
    }

    /// <summary>Opens a window whose root is the inline render function <paramref name="render"/>, with <paramref name="registry"/> as the other overload. UI thread only.</summary>
    public static ReactorWindow OpenWindow(WindowSpec spec, Func<RenderContext, Element> render, ElementHandlerRegistry? registry = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(render);
        return Open(spec, new FuncElement(render), registry);
    }

    private static ComponentElement RootOf(Func<Component> root) => new(typeof(Component)) { Factory = root };

    /// <summary>Whether this platform opens more than one window (test seam: the headless tests set it).</summary>
    internal static Func<bool> SupportsMultipleWindows { get => t_supports ?? DefaultSupport; set => t_supports = value; }

    /// <summary>Test seam: opens the window instead of MAUI's <c>Application.OpenWindow</c>.</summary>
    internal static Action<Application, Window>? OpenOverride { get => t_open; set => t_open = value; }

    [ThreadStatic] private static Func<bool>? t_supports;
    [ThreadStatic] private static Action<Application, Window>? t_open;

    private static ReactorWindow Open(WindowSpec spec, Element root, ElementHandlerRegistry? registry)
    {
        spec.Validate();
        if (!SupportsMultipleWindows())
            throw new PlatformNotSupportedException(
                "ReactorApp.OpenWindow: this platform shows one window (iPhone and Android). Multiple windows exist on Windows, Mac Catalyst and iPadOS (spec 908 WM1).");
        var app = Application.Current ?? throw new InvalidOperationException("ReactorApp.OpenWindow needs a running MAUI Application (Application.Current).");
        if (app.Dispatcher.IsDispatchRequired) throw new InvalidOperationException("ReactorApp.OpenWindow must be called on the UI thread.");
        var window = new ReactorWindow(root, spec, registry);
        if (OpenOverride is { } open) open(app, window);
        else app.OpenWindow(window);
        return window;
    }

    private static bool DefaultSupport()
    {
#if WINDOWS || MACCATALYST
        return true;
#elif IOS
        return DeviceInfo.Idiom == DeviceIdiom.Tablet && UIKit.UIApplication.SharedApplication.SupportsMultipleScenes;
#else
        return false;
#endif
    }
}
