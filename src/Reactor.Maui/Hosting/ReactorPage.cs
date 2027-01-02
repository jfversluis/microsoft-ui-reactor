using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;

namespace Microsoft.UI.Reactor.Maui.Hosting;

/// <summary>Values the hosts provide to every component they render.</summary>
public static class MauiContexts
{
    /// <summary>The window the tree is shown in, when known.</summary>
    public static readonly Context<Window?> Window = new(null);

    /// <summary>The page hosting the tree, for a tree rendered by a <see cref="ReactorPage"/>.</summary>
    public static readonly Context<Page?> Page = new(null);
}

/// <summary>
/// A window whose page is a Reactor element tree. The root element can be a view (shown in a
/// content page), a <c>Page</c>, a <c>NavigationStack</c>, <c>Tabs</c> or a <c>Flyout</c>. The tree is
/// unmounted, running every effect cleanup, when the window is destroyed.
/// </summary>
/// <remarks>
/// The tree renders with the window's services (spec 907 SV2): pass <c>CreateWindow</c>'s activation state, and it mounts
/// at once with MAUI's window scope; without one it mounts when MAUI connects the window (right after
/// <c>CreateWindow</c> returns), with the window handler's services, or at once with <see cref="ReactorServices.Default"/>.
/// </remarks>
public class ReactorWindow : Window
{
    private readonly ReactorRoot _root;
    private readonly WindowPageSetter _pages;
    private ContentPage? _viewHost;
    private List<Exception>? _destroyingErrors;
    private Element _declared;
    private ServiceScope? _scope;
    private bool _defaultReported;

    /// <summary>A window whose tree mounts when MAUI connects it (or at once with <see cref="ReactorServices.Default"/>).</summary>
    public ReactorWindow(Element root, ElementHandlerRegistry? registry = null) : this(root, (IActivationState?)null, registry) { }

    /// <summary>A window whose tree mounts at once with <paramref name="activationState"/>'s services (MAUI's window scope).</summary>
    public ReactorWindow(Element root, IActivationState? activationState, ElementHandlerRegistry? registry = null)
        : this(root, activationState, registry, WindowSpec.Empty)
    {
    }

    /// <summary>A window with <paramref name="spec"/>'s properties (spec 908 WW1), as <see cref="ReactorApp.OpenWindow(WindowSpec, Func{Component}, ElementHandlerRegistry?)"/> opens it.</summary>
    internal ReactorWindow(Element root, WindowSpec spec, ElementHandlerRegistry? registry)
        : this(root, null, registry, spec ?? throw new ArgumentNullException(nameof(spec)))
    {
    }

    private ReactorWindow(Element root, IActivationState? activationState, ElementHandlerRegistry? registry, WindowSpec spec)
    {
        ArgumentNullException.ThrowIfNull(root);
        Page = new Handlers.ReactorContentPage();
        _root = new ReactorRoot(registry ?? MauiHandlers.CreateRegistry(), new MauiRenderScheduler(Dispatcher), SetRootNative);
        _pages = new WindowPageSetter(this, _root.ReportHostError);
        _root.ThemeProbe = new WindowThemeProbe(() => this);
        // Spec 905 §2.9 rule 8: on Android its pages' backgrounds follow a runtime theme change while nothing sets one.
        AndroidDefaults.TrackPage((ContentPage)Page, _root);
        // Its queue subscribes to Destroying before the tree does, so a dialog a later Destroying
        // handler requests is settled at once instead of being shown on the dying window.
        DialogQueue.For(this);
        _declared = root;
        if (activationState?.Context?.Services is { } services) WindowScopes.Set(this, services);
        spec.Validate();
        WindowSpecWriter.Apply(this, WindowSpec.Empty, spec);
        _spec = spec;
        HandlerChanged += (_, _) =>
        {
            if (Handler is not null && _scope is null) ActivateTree();
        };
        ActivateTree();
    }

    private WindowSpec _spec = WindowSpec.Empty;

    /// <summary>The window's declared properties (spec 908 WW1): the last <see cref="Update"/>'s, or the spec it opened with.</summary>
    public WindowSpec Spec => _spec;

    /// <summary>
    /// Declares the window's properties (spec 908 WW1, WinUI's <c>ReactorWindow.Update</c>): what changed since the last
    /// spec is written, what is no longer declared is cleared back to MAUI's default, and an equal spec writes nothing.
    /// A size or position the user changed stays until the declaration changes.
    /// </summary>
    public void Update(WindowSpec next)
    {
        ArgumentNullException.ThrowIfNull(next);
        next.Validate();
        var previous = _spec;
        _spec = next;
        WindowSpecWriter.Apply(this, previous, next);
    }

    /// <summary>Closes the window (MAUI's <c>Application.CloseWindow</c>); its tree unmounts as it is destroyed.</summary>
    public void Close()
    {
        if (Application.Current is { } app) app.CloseWindow(this);
    }

    /// <summary>Brings the window to the front and gives it the keyboard (MAUI's <c>Application.ActivateWindow</c>).</summary>
    public void Activate()
    {
        if (Application.Current is { } app) app.ActivateWindow(this);
    }

    /// <summary>Test seam: the window gets <paramref name="services"/> as MAUI's connection would give them, and mounts.</summary>
    internal void ConnectForTests(IServiceProvider services)
    {
        WindowScopes.Set(this, services);
        ActivateTree();
    }

    /// <summary>The scope the tree was mounted with; null until it mounts. For tests.</summary>
    internal ServiceScope? Scope => _scope;

    internal ReactorRoot Root => _root;

    /// <summary>
    /// Unmounts the tree, running every effect cleanup. MAUI calls this after the <c>Destroying</c>
    /// event's handlers, so <c>UseWindowLifecycle</c>'s <c>onDestroying</c> runs while the tree is
    /// still mounted (spec 903 §5.4). Errors those callbacks threw are reported after the teardown.
    /// </summary>
    protected override void OnDestroying()
    {
        base.OnDestroying();
        Exception? teardown = null;
        try
        {
            _root.Unmount();
        }
        catch (Exception ex)
        {
            // Unmount rethrows cleanup errors when nothing handles UnhandledException.
            teardown = ex;
        }
        finally
        {
            _pages.Cancel();
        }

        var held = _destroyingErrors;
        _destroyingErrors = null;
        if (held is null)
        {
            if (teardown is not null) global::System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(teardown).Throw();
            return;
        }
        if (teardown is not null) held.Add(teardown);
        _root.ReportUnhandled(held.Count == 1 ? held[0] : new AggregateException("Callbacks failed while the window was being destroyed.", held));
    }

    /// <summary>Holds an <c>onDestroying</c> callback's error until the tree has been unmounted.</summary>
    internal void HoldDestroyingError(Exception error) => (_destroyingErrors ??= []).Add(error);

    /// <summary>Raised for errors no error boundary caught, after the tree has been unmounted.</summary>
    public event Action<Exception>? UnhandledException
    {
        add => _root.UnhandledException += value;
        remove => _root.UnhandledException -= value;
    }

    /// <summary>Re-renders with a new root element, keeping the state of everything that still matches.</summary>
    public void Render(Element root)
    {
        ArgumentNullException.ThrowIfNull(root);
        _declared = root;
        if (_scope is not null) RenderNow();
        else ActivateTree();
    }

    // SV3: no tree renders before its scope exists; the hosts' one readiness rule (SV2–SV4).
    private void ActivateTree()
    {
        if (_scope is not null || WindowScopes.Resolve(null, this, this, ref _defaultReported, out _) is not { } scope) return;
        _scope = scope;
        RenderNow();
    }

    private void RenderNow() => _root.Render(ReactorServices.Scope.Provide(_scope, MauiContexts.Window.Provide(this, _declared)));

    private void SetRootNative(object? native)
    {
        if (native is Page page)
        {
            _pages.Set(page);
            return;
        }
        if (_viewHost is null)
        {
            _viewHost = new Handlers.ReactorContentPage();
            AndroidDefaults.TrackPage(_viewHost, _root);
        }
        _viewHost.Content = native is null ? null : Props.AsView(native);
        _pages.Set(_viewHost);
    }
}

/// <summary>
/// A <see cref="ContentPage"/> whose content is a Reactor element tree, for hosting Reactor inside an
/// existing app (a Shell route, a XAML navigation stack). The root element must render a view.
/// </summary>
/// <remarks>
/// Spec 907 RP1: the tree mounts once the page has services (the <c>services</c> argument or
/// <see cref="ReactorServices.Default"/> at construction, else its window's when MAUI connects it), unmounts when MAUI
/// disconnects the page (a pop, a replaced window page; never when it is merely covered), and remounts fresh if MAUI
/// connects it again. A page that must keep its tree across a pop sets <c>HandlerDisconnectPolicy.Manual</c>.
/// </remarks>
public class ReactorPage : ContentPage
{
    private readonly ReactorRoot _root;
    private readonly HostedTree _tree;
    private Element _declared;

    public ReactorPage(Element root, ElementHandlerRegistry? registry = null, IServiceProvider? services = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        _root = new ReactorRoot(
            registry ?? MauiHandlers.CreateRegistry(),
            new MauiRenderScheduler(Dispatcher),
            native =>
            {
                if (native is Page)
                    throw new InvalidOperationException("A ReactorPage hosts a view. Use ReactorWindow to host pages and navigation.");
                Content = native is null ? null : Props.AsView(native);
            });
        _root.ThemeProbe = new WindowThemeProbe(() => Window);
        // Spec 905 §2.9 rule 8: on Android its background follows a runtime theme change while nothing sets one.
        AndroidDefaults.TrackPage(this, _root);
        // A back handler above every view of this tree belongs to this page (spec 903 §5.2).
        _root.HostPage = this;
        _tree = new HostedTree(this, () => _root, services, activateAtConnectionOnly: false)
        {
            Wrap = (element, window) => MauiContexts.Page.Provide(this, MauiContexts.Window.Provide(window, element)),
        };
        _declared = root;
        _tree.Show(() => _declared);
    }

    /// <summary>Whether the tree is mounted now; for tests and diagnostics.</summary>
    internal bool IsMounted => _tree.IsMounted;

#if !ANDROID
    // Not on Android: MAUI enables its back callback for a page that overrides this (Page.HasBackButtonPressedOverride),
    // which takes Android's predictive back-to-home preview away from a root without a handler (SystemBack_PageAndTabsRoots).
    /// <summary>Spec 908: Windows' back reaches the handlers first (<see cref="SystemBack.PageBack"/>).</summary>
    protected override bool OnBackButtonPressed() => SystemBack.PageBack(Window, base.OnBackButtonPressed);
#endif

    /// <summary>The services the mounted tree was given; for tests.</summary>
    internal ServiceScope? Scope => _tree.Scope;

    /// <summary>A Shell or navigation template that creates a <see cref="ReactorPage"/> for <paramref name="root"/>.</summary>
    public static DataTemplate Template(Func<Element> root, Func<ElementHandlerRegistry>? registry = null) =>
        new(() => new ReactorPage(root(), registry?.Invoke()));

    /// <summary>Raised for errors no error boundary caught, after the tree has been unmounted.</summary>
    public event Action<Exception>? UnhandledException
    {
        add => _root.UnhandledException += value;
        remove => _root.UnhandledException -= value;
    }

    /// <summary>Re-renders the page with a new root element, keeping the state of everything that still matches.</summary>
    public void Render(Element root)
    {
        ArgumentNullException.ThrowIfNull(root);
        _declared = root;
        _tree.Show(() => _declared);
    }

    /// <summary>
    /// Unmounts the tree and runs every effect cleanup; it stays unmounted until the next <see cref="Render"/>. A page
    /// MAUI disconnects (popped, or replaced as the window's page) unmounts by itself.
    /// </summary>
    public void Unmount() => _tree.Unmount();
}

internal sealed class MauiRenderScheduler(IDispatcher? dispatcher) : IRenderScheduler
{
    private readonly IDispatcher _dispatcher = dispatcher ?? throw new InvalidOperationException(
        "Reactor hosts must be created on a thread with a MAUI dispatcher (the UI thread).");

    public bool CheckAccess() => !_dispatcher.IsDispatchRequired;

    public void Post(Action work)
    {
        if (!_dispatcher.Dispatch(work))
            throw new InvalidOperationException("The MAUI dispatcher refused the render work; the app is probably shutting down.");
    }
}
