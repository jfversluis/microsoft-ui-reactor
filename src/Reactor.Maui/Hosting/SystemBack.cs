using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Maui.Hosting;

/// <summary>
/// The <c>UseSystemBackButton</c> handlers and their dispatch (spec 903 §5.2). Handlers are kept per
/// window: a handler joins the window its tree is shown in (found as the window hooks find it). On
/// Android, a window with handlers gets one AndroidX <c>OnBackPressedCallback</c>, added after MAUI's
/// so it is asked first and enabled only while a handler is registered: it asks the handlers of the page
/// the user sees and, if none handles the back, passes the key on to MAUI (the navigation stack's or
/// Shell's guarded back, then the platform's default). Pages don't override <c>OnBackButtonPressed</c>
/// for this, so MAUI keeps the predictive back-to-home preview of a root without handlers.
/// </summary>
internal static class SystemBack
{
    private static long s_sequence;

    private static readonly BindableProperty StateProperty =
        BindableProperty.CreateAttached("ReactorSystemBack", typeof(WindowBack), typeof(SystemBack), null);

    internal sealed class Registration(Node node, Func<bool> handler, long sequence)
    {
        public Node Node { get; } = node;
        public Func<bool> Handler { get; } = handler;
        public long Sequence { get; } = sequence;
        public bool Removed { get; set; }
    }

    /// <summary>A handler for <paramref name="node"/>'s component; it is asked once it joins a window.</summary>
    public static Registration Create(Node node, Func<bool> handler) =>
        new(node, handler, Interlocked.Increment(ref s_sequence));

    public static void Join(Registration registration, Window window) => StateOf(window, create: true)!.Add(registration);

    public static void Leave(Registration registration, Window window) => StateOf(window, create: false)?.Remove(registration);

    /// <summary>
    /// The system back key in <paramref name="window"/>: the handlers first, then
    /// <paramref name="passOn"/> (MAUI's back handling) if none handled it.
    /// </summary>
    public static bool HandleBackKey(Window window, Func<bool> passOn)
    {
        if (StateOf(window, create: false) is not { } state) return passOn();
        if (state.TakeAskTurn() && Ask(window)) return true;
        state.PassingOn++;
        try
        {
            return passOn();
        }
        finally
        {
            state.PassingOn--;
        }
    }

    /// <summary>
    /// Spec 908: whether the system back reaches Reactor through the pages MAUI asks. On Windows the title bar's back
    /// button (the navigation view's <c>BackRequested</c>) calls <c>IWindow.BackButtonClicked</c>, which sends the back to
    /// the top modal, else the window's page; every Reactor page asks the handlers there (<see cref="PageBack"/>), once per
    /// back. Tests set it.
    /// </summary>
    internal static bool RoutesThroughPages { get => t_routesThroughPages ?? OperatingSystem.IsWindows(); set => t_routesThroughPages = value; }

    [ThreadStatic] private static bool? t_routesThroughPages;

    /// <summary>Test seam: back to the OS's default routing.</summary>
    internal static void ResetRouting() => t_routesThroughPages = null;

    /// <summary>
    /// A Reactor page's <c>OnBackButtonPressed</c> (Windows): the window's handlers first, then <paramref name="passOn"/>
    /// (the page's MAUI behaviour). A page MAUI reaches while a back is being passed on (a navigation page asking its
    /// current page) passes it on without asking again.
    /// </summary>
    public static bool PageBack(Window? window, Func<bool> passOn) =>
        RoutesThroughPages && window is not null ? HandleBackKey(window, passOn) : passOn();

    /// <summary>
    /// Whether a page's <c>OnBackButtonPressed</c> asks the handlers: on Android, where a Shell's own back
    /// callback can sit above Reactor's (MAUI adds it when the Shell item's view is created). iOS and Mac
    /// Catalyst call it for Shell's navigation-bar back, which must not ask them. Tests set it.
    /// </summary>
    internal static bool PagesAsk { get; set; } = OperatingSystem.IsAndroid();

    /// <summary>
    /// The back reached a Reactor page that MAUI asks directly (the Shell): asks the handlers, unless
    /// Reactor's callback asked them for this back and is passing it on to MAUI. Returns whether it
    /// asked, and in <paramref name="handled"/> whether a handler handled the back.
    /// </summary>
    public static bool AskFromPage(Window? window, out bool handled)
    {
        handled = false;
        if (!PagesAsk || window is null || StateOf(window, create: false) is not { Count: > 0, PassingOn: 0 }) return false;
        handled = Ask(window);
        return true;
    }

    /// <summary>
    /// The Shell asked the handlers for this back and didn't handle it either: MAUI's Shell callback now
    /// passes the same back on to the activity's dispatcher, where Reactor's callback mustn't ask again.
    /// </summary>
    public static void ExpectPassedOnBack(Window? window)
    {
        if (window is not null) StateOf(window, create: false)?.ExpectPassedOnBack();
    }

    /// <summary>Makes <paramref name="dispatcher"/> end each back's turn in <paramref name="window"/> (tests).</summary>
    internal static void UseDispatcher(Window window, IDispatcher dispatcher) => StateOf(window, create: true)!.Dispatcher = dispatcher;

    /// <summary>Whether the window's Android back callback is enabled (tests).</summary>
    internal static bool HasEnabledCallback(Window window) => StateOf(window, create: false)?.CallbackEnabled == true;

#if ANDROID
    /// <summary>The window's Android back callback, if it has one (device tests reorder callbacks).</summary>
    internal static AndroidX.Activity.OnBackPressedCallback? CallbackOf(Window window) => StateOf(window, create: false)?.Callback;

    /// <summary>The back callbacks Reactor added to the window's modals' dialogs (device tests).</summary>
    internal static IEnumerable<AndroidX.Activity.OnBackPressedCallback> ModalCallbacksOf(Window window) =>
        StateOf(window, create: false)?.ModalCallbacks ?? [];
#endif

    private static WindowBack? StateOf(Window window, bool create)
    {
        var state = (WindowBack?)window.GetValue(StateProperty);
        if (state is null && create)
        {
            state = new WindowBack(window);
            window.SetValue(StateProperty, state);
        }
        return state;
    }

    /// <summary>Asks the eligible handlers once each; true when one handled the back.</summary>
    internal static bool Ask(Window window)
    {
        if (StateOf(window, create: false) is not { Count: > 0 } state) return false;
        // As MAUI routes the back: to the top modal, else the window's page.
        var modals = window.Navigation.ModalStack;
        var receiver = modals.Count > 0 ? modals[^1] : window.Page;
        var visible = new HashSet<object>(ReferenceEqualityComparer.Instance);
        AddVisible(receiver, visible);
        // A snapshot: each handler runs at most once, even if handlers mount or unmount others.
        var eligible = state.Registrations
            .Where(r => !r.Removed && !r.Node.Unmounted && (PageOf(r.Node) is not { } page || visible.Contains(page)))
            .OrderByDescending(r => Depth(r.Node))
            .ThenByDescending(r => r.Sequence)
            .ToList();
        foreach (var registration in eligible)
        {
            if (registration.Removed || registration.Node.Unmounted) continue;
            try
            {
                if (registration.Handler()) return true;
            }
            catch (Exception ex)
            {
                // Like a throwing navigation guard: the back is consumed, and the error goes to the
                // component's error boundary.
                registration.Node.Root.ReportCallbackError(registration.Node, ex);
                return true;
            }
        }
        return false;
    }

    /// <summary>The page the user sees through <paramref name="page"/>, and the containers it is shown in.</summary>
    internal static void AddVisible(Page? page, HashSet<object> visible)
    {
        if (page is null || !visible.Add(page)) return;
        switch (page)
        {
            case Shell shell:
                if (shell.CurrentItem is { } item)
                {
                    visible.Add(item);
                    if (item.CurrentItem is { } section)
                    {
                        visible.Add(section);
                        if (section.CurrentItem is { } content) visible.Add(content);
                    }
                }
                AddVisible(shell.CurrentPage, visible);
                break;
            case NavigationPage navigation:
                AddVisible(navigation.CurrentPage, visible);
                break;
            case FlyoutPage flyout:
                AddVisible(flyout.Detail, visible);
                if (flyout.IsPresented) AddVisible(flyout.Flyout, visible);
                break;
            case MultiPage<Page> tabs:
                AddVisible(tabs.CurrentPage, visible);
                break;
        }
    }

    /// <summary>
    /// The page a component belongs to: the page it renders (a route's component that returns
    /// <c>Page(…)</c>, or one that returns a <c>NavigationHost</c>), else the nearest page (or Shell
    /// item, tab or content) above it, across list cells, else the <c>ReactorPage</c> hosting its tree.
    /// A component that renders the tree's root page is above every page: <see langword="null"/> in a
    /// <c>ReactorWindow</c>'s tree (always asked, even while a modal is shown).
    /// </summary>
    internal static object? PageOf(Node node)
    {
        var top = node.Root.TopRoot;
        var rendered = node;
        while (rendered.Kind != NodeKind.Host && rendered.Children.Count == 1) rendered = rendered.Children[0];
        if (rendered.Kind == NodeKind.Host && rendered.Native is Page or BaseShellItem)
            return ReferenceEquals(rendered.Native, top.RootNative) ? top.HostPage : rendered.Native;
        for (var n = Up(node); n is not null; n = Up(n))
            if (n.Kind == NodeKind.Host && n.Native is Page or BaseShellItem) return n.Native;
        return top.HostPage;
    }

    private static Node? Up(Node node) => node.Parent ?? node.Root.ContextParent;

    private static int Depth(Node node) => node.Depth + (node.Root.ContextParent is { } owner ? Depth(owner) + 1 : 0);

    /// <summary>The handlers of one window, and on Android its back callback.</summary>
    private sealed class WindowBack
    {
        private readonly Window _window;
        private readonly List<Registration> _registrations = [];

        public WindowBack(Window window)
        {
            _window = window;
#if ANDROID
            // An activity recreated: the callback goes to the new one, after MAUI's (which MAUI adds at
            // the end of OnCreate, after the window's handler changes), so the add is posted.
            window.HandlerChanged += (_, _) =>
            {
                if (window.Dispatcher is not { } dispatcher || !dispatcher.Dispatch(Update)) Update();
            };
#endif
        }

        public int Count => _registrations.Count;

        /// <summary>Set while Reactor passes a back on to MAUI, so the pages it reaches don't ask again.</summary>
        public int PassingOn { get; set; }

        // Set when the Shell's back path asked the handlers and passed the back on: that same back
        // reaches Reactor's callback next, which takes the mark instead of asking.
        private bool _passedOnByShell;

        /// <summary>Whether Reactor's callback asks the handlers for this back (once per back, not per turn).</summary>
        public bool TakeAskTurn()
        {
            if (PassingOn > 0) return false;
            if (!_passedOnByShell) return true;
            _passedOnByShell = false;
            return false;
        }

        public void ExpectPassedOnBack()
        {
            _passedOnByShell = true;
            // MAUI's Shell callback passes the back on at once; if it didn't reach Reactor's callback, the
            // mark mustn't outlive this turn.
            if ((Dispatcher ?? _window.Dispatcher) is not { IsDispatchRequired: false } dispatcher || !dispatcher.Dispatch(() => _passedOnByShell = false))
                _passedOnByShell = false;
        }

        /// <summary>The dispatcher that ends a turn of the UI thread: the window's; tests replace it.</summary>
        public IDispatcher? Dispatcher { get; set; }

        public IReadOnlyList<Registration> Registrations => _registrations;

        public void Add(Registration registration)
        {
            if (!_registrations.Contains(registration)) _registrations.Add(registration);
            Update();
        }

        public void Remove(Registration registration)
        {
            _registrations.Remove(registration);
            Update();
        }

#if ANDROID
        private AndroidX.Activity.ComponentActivity? _activity;
        private BackCallback? _callback;
        private bool _passingOn;
        private bool _subscribedModals;
        private int _modalRetries;

        // A MAUI modal is a dialog (a ComponentDialog) with its own back dispatcher, which takes the key
        // while the modal is shown and never reaches the activity's: each one gets a Reactor callback too.
        private readonly Dictionary<Page, (AndroidX.Activity.ComponentDialog Dialog, BackCallback Callback)> _modals =
            new(ReferenceEqualityComparer.Instance);

        public AndroidX.Activity.OnBackPressedCallback? Callback => _callback;

        public bool CallbackEnabled => _callback?.Enabled == true;

        /// <summary>The callbacks of the modals shown, by modal page (device tests).</summary>
        public IEnumerable<AndroidX.Activity.OnBackPressedCallback> ModalCallbacks => _modals.Values.Select(m => (AndroidX.Activity.OnBackPressedCallback)m.Callback);

        private void Update()
        {
            var activity = _window.Handler?.PlatformView as AndroidX.Activity.ComponentActivity;
            if (!ReferenceEquals(activity, _activity))
            {
                _callback?.Remove();
                _callback = null;
                _activity = activity;
            }
            var wanted = _registrations.Count > 0;
            if (wanted && _callback is null && activity is not null)
            {
                _callback = new BackCallback(OnBack);
                activity.OnBackPressedDispatcher.AddCallback(activity, _callback);
            }
            if (_callback is not null && !_passingOn) _callback.Enabled = wanted;
            UpdateModals(activity, wanted);
        }

        private void UpdateModals(AndroidX.Activity.ComponentActivity? activity, bool wanted)
        {
            if (!_subscribedModals && wanted)
            {
                _subscribedModals = true;
                _window.ModalPushed += (_, _) => Post(Update);
                _window.ModalPopped += (_, _) => Post(Update);
            }
            var shown = _window.Navigation.ModalStack;
            foreach (var gone in _modals.Keys.Where(m => !shown.Contains(m)).ToList())
            {
                _modals[gone].Callback.Remove();
                _modals.Remove(gone);
            }
            var unresolved = false;
            if (wanted && activity is not null)
            {
                foreach (var modal in shown)
                {
                    if (_modals.ContainsKey(modal)) continue;
                    if (DialogOf(modal, activity) is not { } dialog)
                    {
                        unresolved = true;
                        continue;
                    }
                    var callback = new BackCallback(OnBack);
                    dialog.OnBackPressedDispatcher.AddCallback(dialog, callback);
                    _modals[modal] = (dialog, callback);
                }
            }
            foreach (var (_, callback) in _modals.Values)
                if (!_passingOn) callback.Enabled = wanted;
            // The modal's dialog is created after ModalPushed; look again for a while.
            if (unresolved && _modalRetries++ < 60) _window.Dispatcher?.DispatchDelayed(TimeSpan.FromMilliseconds(50), Update);
            else if (!unresolved) _modalRetries = 0;
        }

        // The dialog whose window shows the modal page: a DialogFragment's, in the activity's fragments.
        private static AndroidX.Activity.ComponentDialog? DialogOf(Page modal, AndroidX.Activity.ComponentActivity activity)
        {
            if (modal.Handler?.PlatformView is not global::Android.Views.View { RootView: { } root }
                || activity is not AndroidX.Fragment.App.FragmentActivity fragments)
                return null;
            return Find(fragments.SupportFragmentManager);

            AndroidX.Activity.ComponentDialog? Find(AndroidX.Fragment.App.FragmentManager manager)
            {
                foreach (var fragment in manager.Fragments)
                {
                    if (fragment is AndroidX.Fragment.App.DialogFragment { Dialog: AndroidX.Activity.ComponentDialog dialog }
                        && root.Equals(dialog.Window?.DecorView))
                        return dialog;
                    if (fragment.IsAdded && Find(fragment.ChildFragmentManager) is { } nested) return nested;
                }
                return null;
            }
        }

        private void Post(Action work)
        {
            if (_window.Dispatcher is not { } dispatcher || !dispatcher.Dispatch(work)) work();
        }

        private void OnBack(BackCallback callback)
        {
            var dispatcher = _modals.Values.FirstOrDefault(m => ReferenceEquals(m.Callback, callback)).Dialog?.OnBackPressedDispatcher
                ?? _activity?.OnBackPressedDispatcher;
            if (dispatcher is null) return;
            try
            {
                HandleBackKey(_window, () =>
                {
                    // Nothing handled it: MAUI (the modal's own callback, or the activity's) or the
                    // platform's default gets the key, as without Reactor.
                    _passingOn = true;
                    callback.Enabled = false;
                    dispatcher.OnBackPressed();
                    return true;
                });
            }
            finally
            {
                _passingOn = false;
                Update();
            }
        }

        private sealed class BackCallback(Action<BackCallback> onBack) : AndroidX.Activity.OnBackPressedCallback(true)
        {
            public override void HandleOnBackPressed() => onBack(this);
        }
#else
        public bool CallbackEnabled => false;

        private static void Update()
        {
        }
#endif
    }
}
