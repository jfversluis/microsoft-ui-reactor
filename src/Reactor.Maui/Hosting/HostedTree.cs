using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Core.Diagnostics;
using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Maui.Hosting;

/// <summary>
/// The one <see cref="ServiceScope"/> per window (spec 907 SV1): its handler's <c>MauiContext.Services</c>, MAUI's window
/// scope, or the activation state's services a <see cref="ReactorWindow"/> was created with. Every host in a window
/// provides the same object, so its identity says "this window's services".
/// </summary>
internal static class WindowScopes
{
    private static readonly ConditionalWeakTable<Window, ServiceScope> s_scopes = new();

    public static void Set(Window window, IServiceProvider services) =>
        s_scopes.AddOrUpdate(window, new ServiceScope(services, "window"));

    /// <summary>The window's scope, or null while the window has no handler (and was given no services).</summary>
    public static ServiceScope? Of(Window? window)
    {
        if (window is null) return null;
        if (s_scopes.TryGetValue(window, out var scope)) return scope;
        if (window.Handler?.MauiContext?.Services is not { } services) return null;
        scope = new ServiceScope(services, "window");
        s_scopes.AddOrUpdate(window, scope);
        return scope;
    }

    /// <summary>
    /// The one readiness rule every host uses (SV2–SV4): the services it was given, else its window's, else
    /// <see cref="ReactorServices.Default"/> (named once per host by a diagnostic), else none: not ready.
    /// </summary>
    public static ServiceScope? Resolve(ServiceScope? given, Window? window, Microsoft.Maui.Controls.Element host, ref bool defaultReported, out bool fromWindow)
    {
        fromWindow = false;
        if (given is not null) return given;
        if (Of(window) is { } scope)
        {
            fromWindow = true;
            return scope;
        }
        if (ReactorServices.Default is not { } fallback) return null;
        if (!defaultReported)
        {
            defaultReported = true;
            DiagnosticLog.Warning(LogCategory.Reactor, "ReactorServices",
                $"{host.GetType().Name} uses ReactorServices.Default ({fallback}): it has no services of its own (spec 907 SV4).");
        }
        return fallback;
    }
}

/// <summary>
/// The lifecycle <see cref="ReactorView"/> and <see cref="ReactorPage"/> share (spec 907 RV1–RV9, RP1): a tree that
/// mounts once its host is ready (it has services), unmounts when MAUI disconnects the host (never at <c>Unloaded</c>)
/// and remounts fresh when MAUI connects it again, stays unmounted after an explicit <see cref="Unmount"/> until the next
/// render, and unmounts at its window's <c>Destroying</c>, before MAUI disposes the window's scope.
/// </summary>
internal sealed class HostedTree
{
    private readonly VisualElement _host;
    private readonly Func<ReactorRoot> _createRoot;
    private ReactorRoot? _root;
    private readonly ServiceScope? _given;
    private readonly bool _activateAtConnectionOnly;
    private readonly bool _inherits;
    private Func<Element?>? _content;
    private bool _mounted;
    private bool _explicitlyUnmounted;
    private bool _connectedOnce;
    private Window? _window;
    private ServiceScope? _scope;
    private bool _defaultReported;
    private bool _scopeFromWindow;

    /// <param name="host">The view or page that hosts the tree.</param>
    /// <param name="root">Its root, created at the first mount (so a XAML-set registry is in place, PR #28 H2).</param>
    /// <param name="services">Services given at construction; null to use the window's.</param>
    /// <param name="activateAtConnectionOnly">The parameterless XAML form (RV1): never mounts before its first connection.</param>
    /// <param name="inherits">
    /// A child root of a hosted element (RV8): it inherits its contexts and services from its owner, mounts at once, and
    /// unmounts with its owner, not at a disconnect.
    /// </param>
    public HostedTree(VisualElement host, Func<ReactorRoot> root, IServiceProvider? services, bool activateAtConnectionOnly, bool inherits = false)
    {
        _host = host;
        _createRoot = root;
        _given = services is null ? null : new ServiceScope(services, host.GetType().Name);
        _activateAtConnectionOnly = activateAtConnectionOnly;
        _inherits = inherits;
        if (inherits) return;
        host.HandlerChanged += OnHandlerChanged;
        host.PropertyChanged += OnPropertyChanged;
    }

    /// <summary>Whether the tree is mounted now.</summary>
    public bool IsMounted => _mounted;

    /// <summary>The root, once the first mount created it.</summary>
    public ReactorRoot? RootIfCreated => _root;

    private ReactorRoot Root => _root ??= _createRoot();

    /// <summary>The scope the mounted tree was given; null while unmounted.</summary>
    public ServiceScope? Scope => _mounted ? _scope : null;

    /// <summary>
    /// Wraps the content with the host's contexts (window, page) before the scope is provided around it. The shape must
    /// not depend on the values (a null window is provided too), so a value change re-renders and never remounts.
    /// </summary>
    public Func<Element, Window?, Element> Wrap { get; set; } = static (element, _) => element;

    /// <summary>Sets what the tree renders and renders it, or mounts it if the host is ready (RV2, RV4).</summary>
    public void Show(Func<Element?> content)
    {
        _content = content;
        _explicitlyUnmounted = false;
        if (_mounted) RenderNow();
        else TryMount();
    }

    /// <summary>Re-renders with the current content (a new <c>Props</c>).</summary>
    public void Refresh()
    {
        if (_mounted) RenderNow();
        else if (!_explicitlyUnmounted) TryMount();
    }

    /// <summary>The explicit end (RV4): every cleanup runs, and the tree stays unmounted until the next <see cref="Show"/>.</summary>
    public void Unmount()
    {
        _explicitlyUnmounted = true;
        End();
    }

    /// <summary>Mounts at construction when the host is ready then (RV1: the element-constructor form).</summary>
    public void ActivateIfReady()
    {
        if (!_activateAtConnectionOnly) TryMount();
    }

    private void TryMount()
    {
        if (_mounted || _explicitlyUnmounted || _content is null) return;
        if (_inherits)
        {
            _mounted = true;
            RenderNow();
            return;
        }
        if (_activateAtConnectionOnly && !_connectedOnce) return;
        // SV3: a host with no scope isn't ready; it mounts at its connection, or once its window is known.
        if (WindowScopes.Resolve(_given, _host.Window, _host, ref _defaultReported, out var fromWindow) is not { } scope) return;
        _scope = scope;
        _scopeFromWindow = fromWindow;
        _mounted = true;
        RenderNow();
    }

    private void RenderNow()
    {
        var content = _content?.Invoke() ?? EmptyElement.Instance;
        if (_inherits)
        {
            Root.Render(content);
            return;
        }
        Root.Render(ReactorServices.Scope.Provide(_scope, Wrap(content, _host.Window)));
    }

    private void End()
    {
        if (!_mounted) return;
        _mounted = false;
        _scope = null;
        _scopeFromWindow = false;
        _root?.Unmount();
    }

    private void OnHandlerChanged(object? sender, EventArgs e)
    {
        if (_host.Handler is not null)
        {
            _connectedOnce = true;
            Watch(_host.Window);
            TryMount();
            return;
        }
        // RV4: MAUI disconnected the host (a popped page, a replaced window page, an app's DisconnectHandlers). A Manual
        // host keeps its tree; otherwise it unmounts now and remounts fresh if MAUI connects it again.
        if (HandlerProperties.GetDisconnectPolicy(_host) == HandlerDisconnectPolicy.Manual) return;
        End();
    }

    private void OnPropertyChanged(object? sender, global::System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(VisualElement.Window)) return;
        Watch(_host.Window);
        if (_mounted)
        {
            // RV7: the window context follows the host. Only a move from one window's scope to another's switches the
            // services (SV5 remounts the subtree): a tree mounted with given services or with Default keeps them when it
            // first joins a window (SV4), so it mounts once (PR #28's review).
            if (_scopeFromWindow && WindowScopes.Of(_host.Window) is { } scope && !ReferenceEquals(scope, _scope)) _scope = scope;
            RenderNow();
        }
        else if (_host.Handler is not null) TryMount();
    }

    private void Watch(Window? window)
    {
        if (ReferenceEquals(window, _window)) return;
        if (_window is not null) _window.Destroying -= OnWindowDestroying;
        _window = window;
        if (_window is not null) _window.Destroying += OnWindowDestroying;
    }

    // RV5, SV6: MAUI raises Destroying before it disconnects the window and disposes its scope (Window.cs 572–593).
    private void OnWindowDestroying(object? sender, EventArgs e) => End();
}
