using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;
using MauiButton = Microsoft.Maui.Controls.Button;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>App-wide theme settings of the MAUI renderer.</summary>
public static class ReactorTheme
{
    private static bool s_resolveAndroidDefaults = true;
    private static bool s_frozen;

    /// <summary>
    /// Whether Reactor re-resolves Android's theme-derived defaults (the colors a view shows when nothing sets them)
    /// after a theme change, natively, from MAUI's own view recipes (spec 905 §2.9), and, after a runtime night-mode
    /// switch, gives the pages Reactor creates the theme's window color while nothing sets their background (rule 8; a
    /// single page opts out with any background of its own, <c>Colors.Transparent</c> included). Read once, when the
    /// first root mounts; setting it afterwards throws, so a process never mixes repaired and unrepaired views. Ignored
    /// off Android.
    /// </summary>
    public static bool ResolveAndroidDefaults
    {
        get => s_resolveAndroidDefaults;
        set
        {
            if (s_frozen && value != s_resolveAndroidDefaults)
                throw new InvalidOperationException("ReactorTheme.ResolveAndroidDefaults is read when the first Reactor root mounts; set it before that.");
            s_resolveAndroidDefaults = value;
        }
    }

    /// <summary>Reads the setting for the process, once.</summary>
    internal static bool Freeze()
    {
        s_frozen = true;
        return s_resolveAndroidDefaults;
    }

    internal static void ResetForTests(bool value = true)
    {
        s_frozen = false;
        s_resolveAndroidDefaults = value;
    }
}

/// <summary>A theme-derived Android default Reactor repairs (spec 905 §2.9 rule 2; premise 3's stale properties).</summary>
internal enum DefaultKey
{
    LabelText,
    ButtonText,
    ButtonTint,

    /// <summary>
    /// A page Reactor creates, with no background: what shows behind it is the window's background, inflated once with
    /// the activity (spec 905 §2.9 rule 8).
    /// </summary>
    PageBackground,
}

/// <summary>The platform side of the default resolver; Android's, or a stub in headless tests.</summary>
internal interface IDefaultsPlatform
{
    /// <summary>The context a reference for <paramref name="handler"/> is built on (its base context), or null.</summary>
    object? ContextOf(object handler);

    /// <summary>Whether <paramref name="handler"/> is connected to <paramref name="view"/> with a platform view.</summary>
    bool IsConnected(object handler, IView view);

    /// <summary>The handler <paramref name="view"/> currently has (MAUI assigns it before the handler's first mappings).</summary>
    object? HandlerOf(IView view);

    /// <summary>Builds the reference view for <paramref name="key"/>'s recipe on <paramref name="context"/>, reads every state's list, disposes it.</summary>
    object Reference(DefaultKey key, object context);

    /// <summary>Writes <paramref name="list"/> natively (never through <c>UpdateValue</c>).</summary>
    void Write(object handler, DefaultKey key, object list);

    /// <summary>Rule 8: the window behind <paramref name="handler"/>'s page, or null while the page isn't in one.</summary>
    PageWindow? WindowOf(object handler);

    /// <summary>
    /// Rule 8: shows <paramref name="color"/> (a reference) as the page's native background, or with null removes the one
    /// Reactor showed. A background Reactor didn't write is never replaced or removed, except, on a modal page
    /// (<paramref name="modal"/>), a theme's window color MAUI gave it. Whether anything changed.
    /// </summary>
    bool ShowOnPage(object handler, object? color, bool modal);

    /// <summary>Rule 8: repairs <paramref name="page"/> each time its platform view is attached to a window (once per view).</summary>
    void RepairOnAttach(object handler, ContentPage page);
}

/// <summary>
/// Rule 8: the window a page is shown in. <paramref name="Stale"/>: the system's night mode differs from the one the window
/// was inflated in. <paramref name="ThemeDefault"/>: the window still shows the color its theme gave it then (not an app's
/// background, nor a background that isn't a color). <paramref name="Covered"/>: a view between the page and the window
/// has a background of its own (an app's navigation or tab page background). <paramref name="Modal"/>: the page is in a
/// window of its own (a modal), whose background MAUI gives the page itself.
/// </summary>
internal readonly record struct PageWindow(bool Stale, bool ThemeDefault, bool Covered, bool Modal = false);

/// <summary>
/// Android's theme-derived defaults (spec 905 §2.9). A view whose default shows (no source supplies the property) keeps
/// its inflation-time colors on Android after a theme change, and MAUI restores those stale colors when a value is
/// cleared. Reactor writes the current generation's reference lists natively: in the theme pass, and after MAUI's own
/// mapping of the key, through an appended mapping that rechecks live ownership on every invocation.
/// </summary>
internal sealed class AndroidDefaults(IDefaultsPlatform platform, Func<long> generation)
{
    private static AndroidDefaults? s_current;
    private static bool s_installed;

    // Every resolver's registrations, each knowing its owner: one table, so a handler change is routed by a shared
    // static delegate rather than one allocated per view (premise 6 (i): a mount on Android allocated 330 B per label
    // and button for the resolver).
    private static readonly ConditionalWeakTable<IView, Registration> s_registered = [];

    private static readonly EventHandler OnControlsHandlerChanged = static (sender, _) =>
    {
        if (sender is VisualElement view && s_registered.TryGetValue(view, out var registration)) registration.HandlerChanged(view.Handler);
    };

    // A direct view's registration lives on the view itself (DirectView.Defaults): no table entry, delegate or record per
    // view. Adopted, it holds the adoption record of the generation its handler first mapped in, one record per resolver
    // and generation shared by every view adopted then; the handler is the view's own (DirectView.Handler, assigned
    // before MAUI's first mappings). Its handler detach ends it; another handler is adopted afresh at its first mapping,
    // like the Controls path (the same handler announced again keeps its adoption).
    private static readonly Action<DirectView, object?> OnDirectHandlerChanged = static (view, previous) =>
    {
        if (view.Handler is null) OwnerOf(view)?.UnregisterDirect(view);
        else if (view.Defaults is DirectAdoption adoption && !ReferenceEquals(previous, view.Handler)) view.Defaults = adoption.Owner;
    };

    private sealed class DirectAdoption(AndroidDefaults owner, long generation)
    {
        public AndroidDefaults Owner { get; } = owner;
        public long Generation { get; } = generation;
    }

    private DirectAdoption? _adoption;

    private DirectAdoption AdoptionAt(long current) =>
        _adoption is { } adoption && adoption.Generation == current ? adoption : _adoption = new DirectAdoption(this, current);

    private static AndroidDefaults? OwnerOf(DirectView view) => view.Defaults switch
    {
        AndroidDefaults owner => owner,
        DirectAdoption adoption => adoption.Owner,
        _ => null,
    };

    // Spec 905 §2.9 rule 8: the pages Reactor creates (a page element's, a window's view host, a ReactorPage), weakly, each
    // with the root its errors are reported to.
    private static readonly ConditionalWeakTable<ContentPage, ReactorRoot> s_pages = [];
    private long _pagesGeneration = -1;

    /// <summary>Rule 8: the reference when the theme's window background isn't a color (nothing is shown then).</summary>
    internal static readonly object NotAColor = new();

    private static readonly DefaultKey[] LabelKeys = [DefaultKey.LabelText];
    private static readonly DefaultKey[] ButtonKeys = [DefaultKey.ButtonText, DefaultKey.ButtonTint];
    private ConditionalWeakTable<object, Dictionary<DefaultKey, object>> _snapshots = [];
    private long _snapshotGeneration = -1;

    /// <summary>The process's resolver, while the opt-out allows one; set when the first root mounts.</summary>
    public static AndroidDefaults? Current => Volatile.Read(ref s_current);

    // Counters for tests and the gate.
    public int Invocations { get; private set; }
    public int Writes { get; private set; }
    public int ReferencesBuilt { get; private set; }

    /// <summary>How many views this resolver has registered now; the gate's per-view bound (spec 905 §2.14).</summary>
    public int RegisteredCount { get; private set; }

    /// <summary>
    /// Time the resolver took, in stopwatch ticks, for the performance gate: each theme pass's whole loop over the
    /// registered hosts (references included), and the hook's repairs that write.
    /// </summary>
    public long ElapsedTicks { get; private set; }

    /// <summary>The platform a started resolver uses: Android's; none elsewhere. A seam for the opt-out's headless test.</summary>
    internal static Func<IDefaultsPlatform?> StartPlatform { get; set; } = DevicePlatform;

    private static IDefaultsPlatform? DevicePlatform() =>
#if ANDROID
        new AndroidDefaultsPlatform();
#else
        null;
#endif

    /// <summary>Called when a root first mounts: reads the opt-out once and, on Android, installs the hook.</summary>
    public static void EnsureStarted()
    {
        if (s_installed) return;
        s_installed = true;
        if (!ReactorTheme.Freeze() || StartPlatform() is not { } platform) return;
        var started = new AndroidDefaults(platform, static () => ThemeSource.Current.Read().Generation);
        Volatile.Write(ref s_current, started);
#if ANDROID
        InstallHook();
#endif
        // A page connected before the first root mounted (a ReactorPage whose services arrive with its window) was mapped
        // before the hook existed (rule 8).
        started.RepairPages(ThemeSource.Current.Read().Generation);
    }

    /// <summary>Replaces the resolver for a headless test.</summary>
    internal static AndroidDefaults? ForTests(IDefaultsPlatform? stub, Func<long>? generation = null)
    {
        // Started either way, so a root mounted by another test doesn't read the opt-out (ResetForTests does).
        s_installed = true;
        var defaults = stub is null ? null : new AndroidDefaults(stub, generation ?? (static () => ThemeSource.Current.Read().Generation));
        Volatile.Write(ref s_current, defaults);
        return defaults;
    }

    /// <summary>Forgets the start, so the next root reads the opt-out again; for its test.</summary>
    internal static void ResetForTests()
    {
        s_installed = false;
        StartPlatform = DevicePlatform;
        Volatile.Write(ref s_current, null);
    }

    internal static IReadOnlyList<DefaultKey> KeysFor(object native) => native switch
    {
        MauiLabel or DirectLabel => LabelKeys,
        MauiButton or DirectButton => ButtonKeys,
        _ => [],
    };

    /// <summary>
    /// Tracks a page Reactor creates, for its background (rule 8); <paramref name="root"/> gets its errors. Before the first
    /// root reads the opt-out every page is tracked; after it, only while there is a resolver (never off Android, never
    /// opted out).
    /// </summary>
    internal static void TrackPage(ContentPage page, ReactorRoot root)
    {
        if (s_installed && Current is null) return;
#if ANDROID
        ActivityWindows.Start();
#endif
        s_pages.AddOrUpdate(page, root);
    }

    /// <summary>The theme pass's repair of every tracked page, once per theme generation for all roots (rule 8).</summary>
    public void RepairPages(long generation)
    {
        if (generation <= _pagesGeneration) return;
        _pagesGeneration = generation;
        foreach (var (page, root) in s_pages) Guarded(page, root, platform.HandlerOf(page));
    }

    /// <summary>MAUI mapped a page's background (the appended mapping, rule 8).</summary>
    public void OnPageMapped(object handler, IView view)
    {
        Invocations++;
        if (view is ContentPage page && s_pages.TryGetValue(page, out var root) && ReferenceEquals(platform.HandlerOf(view), handler)) Guarded(page, root, handler);
    }

    /// <summary>A tracked page's platform view was attached to a window (rule 8).</summary>
    public void OnPageAttached(ContentPage page)
    {
        if (s_pages.TryGetValue(page, out var root)) Guarded(page, root, platform.HandlerOf(page));
    }

    // Each page is its own boundary: a failure is reported for its root, and the other pages are still repaired.
    private void Guarded(ContentPage page, ReactorRoot root, object? handler)
    {
        try
        {
            RepairPage(page, handler);
        }
        catch (Exception ex) when (!root.Rethrown(ex))
        {
            // Cosmetic: logged and reported, never a failure of the tree (the callback may be Java's attach event).
            root.ReportCosmetic("AndroidPageBackground", ex);
        }
    }

    /// <summary>
    /// Rule 8: shows the theme's window color on the page while it is owned and its window is stale (and still shows its
    /// theme's default, with nothing between covering it); otherwise takes back what Reactor showed. Whether it wrote.
    /// </summary>
    internal bool RepairPage(ContentPage page, object? handler)
    {
        if (handler is null || !platform.IsConnected(handler, page)) return false;
        platform.RepairOnAttach(handler, page);
        if (platform.WindowOf(handler) is not { } window) return false;
        object? color = null;
        // A modal page shows its own background (MAUI gives it its theme's window background when pushed, of the theme
        // then), so it is kept current whatever the activity's window shows; another page only while its window is stale.
        var shows = window.Modal || window is { Stale: true, ThemeDefault: true };
        if (OwnedPage(page) && shows && !window.Covered && platform.ContextOf(handler) is { } context
            && Snapshot(DefaultKey.PageBackground, context) is var reference && reference != NotAColor)
            color = reference;
        if (!platform.ShowOnPage(handler, color, window.Modal)) return false;
        Writes++;
        return true;
    }

    /// <summary>Whether no source supplies the page's background (rule 1): neither color, brush nor image.</summary>
    internal static bool OwnedPage(ContentPage page) =>
        !page.IsSet(VisualElement.BackgroundColorProperty) && !page.IsSet(VisualElement.BackgroundProperty) && !page.IsSet(Page.BackgroundImageSourceProperty);

    /// <summary>Registers a host's view at mount: live ownership for its repairable keys (rule 4).</summary>
    public void Register(Node node)
    {
        if (node.Native is not IView view || KeysFor(view).Count == 0) return;
        if (view is DirectView direct)
        {
            if (OwnerOf(direct) != this) RegisteredCount++;
            direct.Defaults = this;
            DirectView.HandlerChangedHook ??= OnDirectHandlerChanged;
            return;
        }
        var registration = new Registration(node, this);
        if (!s_registered.TryGetValue(view, out var existing) || existing.Owner != this) RegisteredCount++;
        s_registered.AddOrUpdate(view, registration);
        if (view is VisualElement controls) controls.HandlerChanged += OnControlsHandlerChanged;
        else DirectView.HandlerChangedHook ??= OnDirectHandlerChanged;
    }

    /// <summary>Removes the registration at unmount; a late mapping of the view writes nothing.</summary>
    public void Unregister(Node node)
    {
        if (node.Native is DirectView direct)
        {
            UnregisterDirect(direct);
            return;
        }
        if (node.Native is not IView view || !s_registered.TryGetValue(view, out var registration) || registration.Owner != this) return;
        s_registered.Remove(view);
        RegisteredCount--;
        if (view is VisualElement controls) controls.HandlerChanged -= OnControlsHandlerChanged;
    }

    private void UnregisterDirect(DirectView view)
    {
        if (OwnerOf(view) != this) return;
        view.Defaults = null;
        RegisteredCount--;
    }

    public bool IsRegistered(IView view) => view is DirectView direct
        ? OwnerOf(direct) == this
        : s_registered.TryGetValue(view, out var registration) && registration.Owner == this;

    /// <summary>MAUI mapped <paramref name="key"/> on <paramref name="view"/> (the appended mapping, rule 4).</summary>
    public void OnMapped(object handler, IView view, DefaultKey key)
    {
        Invocations++;
        if (view is DirectView direct)
        {
            if (OwnerOf(direct) != this || direct.InputOwner is not { } owner || !ReferenceEquals(platform.HandlerOf(view), handler)) return;
            if (direct.Defaults is not DirectAdoption adoption)
            {
                direct.Defaults = AdoptionAt(generation());
                return;
            }
            if (adoption.Generation == generation()) return;
            Repair(owner, handler, view, key, timed: true);
            return;
        }
        if (!s_registered.TryGetValue(view, out var registration) || registration.Owner != this) return;
        // The handler the view was registered with: adopted at its first mapping (a view mounts before it connects),
        // with the generation its platform view was inflated in.
        if (registration.Handler is null)
        {
            registration.Handler = handler;
            registration.Generation = generation();
        }
        if (!ReferenceEquals(registration.Handler, handler)) return;
        // Until the theme changes after inflation, the default MAUI restores is the current one: nothing to repair. (MAUI
        // re-maps a Controls label's TextColor with every Text change, so this is the common path.)
        if (registration.Generation == generation()) return;
        Repair(registration.Node, handler, view, key, timed: true);
    }

    /// <summary>The theme pass's repair of one host: every owned key, for the current generation.</summary>
    public void RepairNode(Node node)
    {
        if (node.Unmounted || node.Native is not IView view) return;
        object? handler;
        if (view is DirectView direct) handler = direct.Defaults is DirectAdoption adoption && adoption.Owner == this ? platform.HandlerOf(view) : null;
        else handler = s_registered.TryGetValue(view, out var registration) && registration.Owner == this ? registration.Handler : null;
        if (handler is null) return;
        foreach (var key in KeysFor(view)) Repair(node, handler, view, key, timed: false);
    }

    // The theme pass times its whole loop (AddPassTicks); the hook times only the repairs that write, so the timer
    // itself doesn't add two clock reads to every mapping MAUI makes (premise 6's resolver bound).
    private void Repair(Node node, object handler, IView view, DefaultKey key, bool timed)
    {
        if (node.Unmounted || !platform.IsConnected(handler, view) || !Owned(node, view, key)) return;
        if (platform.ContextOf(handler) is not { } context) return;
        var start = timed ? global::System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        var list = Snapshot(key, context);
        platform.Write(handler, key, list);
        Writes++;
        if (timed) ElapsedTicks += global::System.Diagnostics.Stopwatch.GetTimestamp() - start;
    }

    /// <summary>Adds a theme pass's time in the resolver (its whole loop over the registered hosts).</summary>
    public void AddPassTicks(long ticks) => ElapsedTicks += ticks;

    /// <summary>Whether no source supplies the property, so the platform default shows (rule 1).</summary>
    internal static bool Owned(Node node, IView view, DefaultKey key)
    {
        switch (view)
        {
            case MauiLabel label:
                return !label.IsSet(MauiLabel.TextColorProperty);
            case MauiButton button:
                return key == DefaultKey.ButtonText
                    ? !button.IsSet(MauiButton.TextColorProperty)
                    : !button.IsSet(VisualElement.BackgroundColorProperty) && !button.IsSet(VisualElement.BackgroundProperty);
            case DirectView:
                var applied = node.Applied ?? node.Element;
                return key switch
                {
                    DefaultKey.LabelText => ((LabelElement)applied).TextColor is null,
                    DefaultKey.ButtonText => ((ButtonElement)applied).TextColor is null,
                    _ => ((ButtonElement)applied).Modifiers is not { } m || (m.BackgroundColor is null && Handlers.BrushComparer.Normalize(m.Background) is null),
                };
            default:
                return false;
        }
    }

    // One reference per recipe and context per generation (rule 3); a new generation drops the previous snapshots.
    private object Snapshot(DefaultKey key, object context)
    {
        var current = generation();
        if (current != _snapshotGeneration)
        {
            _snapshots = [];
            _snapshotGeneration = current;
        }
        var lists = _snapshots.GetOrCreateValue(context);
        if (lists.TryGetValue(key, out var list)) return list;
        list = platform.Reference(key, context);
        ReferencesBuilt++;
        lists[key] = list;
        return list;
    }

    private sealed class Registration(Node node, AndroidDefaults owner)
    {
        public Node Node { get; } = node;
        public AndroidDefaults Owner { get; } = owner;

        // Held directly, not weakly: the view holds its handler anyway, and a handler change clears it.
        public object? Handler { get; set; }

        /// <summary>The theme generation the platform view was inflated in (taken when its handler is adopted).</summary>
        public long Generation { get; set; }

        // A handler detach ends the registration (rule 4). Another handler is adopted at its next mapping; the one already
        // adopted stays (MAUI runs a handler's first mappings, where it is adopted, before it raises the change).
        public void HandlerChanged(object? handler)
        {
            if (handler is null) Owner.Unregister(Node);
            else if (!ReferenceEquals(Handler, handler)) Handler = null;
        }
    }

#if ANDROID
    private static bool s_hooked;

    private static void InstallHook()
    {
        // Once per process: a test that starts the resolver again (ResetForTests) must not append the hooks twice.
        if (s_hooked) return;
        s_hooked = true;
        // A chained mapper caches the actions it resolved (MAUI's PropertyMapper), so the direct label's own mapper is
        // hooked first, wrapping the base action before the base gets its own hook.
        DirectLabelHandler.DirectMapper.AppendToMapping(nameof(ITextStyle.TextColor),
            static (handler, view) => Current?.OnMapped(handler, view, DefaultKey.LabelText));
        Microsoft.Maui.Handlers.LabelHandler.Mapper.AppendToMapping(nameof(ITextStyle.TextColor),
            static (handler, view) => Current?.OnMapped(handler, view, DefaultKey.LabelText));
        Microsoft.Maui.Handlers.ButtonHandler.Mapper.AppendToMapping(nameof(ITextStyle.TextColor),
            static (handler, view) => Current?.OnMapped(handler, view, DefaultKey.ButtonText));
        Microsoft.Maui.Handlers.ButtonHandler.Mapper.AppendToMapping(nameof(IView.Background),
            static (handler, view) => Current?.OnMapped(handler, view, DefaultKey.ButtonTint));
        // Reactor's page handler (UseReactorDirectViews) derives from MAUI's and maps through this mapper.
        Microsoft.Maui.Handlers.PageHandler.Mapper.AppendToMapping(nameof(IView.Background),
            static (handler, view) => Current?.OnPageMapped(handler, view));
    }

    /// <summary>Android: references from MAUI's own creation recipes on the handler's base context (§2.1.6).</summary>
    private sealed class AndroidDefaultsPlatform : IDefaultsPlatform
    {
        public object? ContextOf(object handler) => (handler as IViewHandler)?.MauiContext?.Context;

        public bool IsConnected(object handler, IView view) =>
            handler is IViewHandler { PlatformView: not null } connected && ReferenceEquals(connected.VirtualView, view);

        public object? HandlerOf(IView view) => view.Handler;

        public object Reference(DefaultKey key, object context)
        {
            var android = (global::Android.Content.Context)context;
            if (key == DefaultKey.PageBackground) return ActivityWindows.WindowColor(android) is { } window ? window : NotAColor;
            if (key == DefaultKey.LabelText)
            {
                using var label = new Microsoft.Maui.Platform.MauiTextView(android);
                return label.TextColors!;
            }
            using var button = new Microsoft.Maui.Platform.MauiMaterialButton(android);
            return (key == DefaultKey.ButtonText ? button.TextColors : button.BackgroundTintList)!;
        }

        public void Write(object handler, DefaultKey key, object list)
        {
            var colors = (global::Android.Content.Res.ColorStateList)list;
            switch (((IViewHandler)handler).PlatformView, key)
            {
                case (global::Android.Widget.TextView text, DefaultKey.LabelText or DefaultKey.ButtonText):
                    text.SetTextColor(colors);
                    break;
                case (global::Android.Views.View view, DefaultKey.ButtonTint):
                    view.BackgroundTintList = colors;
                    break;
            }
        }

        public PageWindow? WindowOf(object handler)
        {
            var view = (global::Android.Views.View)((IViewHandler)handler).PlatformView!;
            if (!view.IsAttachedToWindow || Microsoft.Maui.Platform.ContextExtensions.GetActivity(view.Context!) is not { } activity
                || activity.Window?.DecorView is not { } decor) return null;
            var inflated = ActivityWindows.Note(activity);
            var stale = inflated.Night != ActivityWindows.Night(activity);
            var themeDefault = inflated.Color is { } color && decor.Background is global::Android.Graphics.Drawables.ColorDrawable shown && shown.Color.ToArgb() == color;
            var covered = false;
            // Up to the root of the window the page is in (the activity's decor, or a modal's own window), exclusive.
            var root = view.RootView;
            for (var parent = view.Parent as global::Android.Views.View; parent is not null && !ReferenceEquals(parent, root); parent = parent.Parent as global::Android.Views.View)
            {
                if (parent.Background is null or global::Android.Graphics.Drawables.ColorDrawable { Alpha: 0 }) continue;
                covered = true;
                break;
            }
            return new PageWindow(stale, themeDefault, covered, Modal: !ReferenceEquals(root, decor));
        }

        // The drawable Reactor showed on each page view and the color it showed, weakly (rule 8). MAUI writes a solid
        // background color into the view's existing ColorDrawable in place (View.setBackgroundColor), so the drawable is
        // Reactor's only while it is the same object and still shows that color.
        private sealed record Shown(global::Android.Graphics.Drawables.ColorDrawable Drawable, int Argb);

        private static readonly ConditionalWeakTable<global::Android.Views.View, Shown> s_shown = [];

        public bool ShowOnPage(object handler, object? color, bool modal)
        {
            var viewHandler = (IViewHandler)handler;
            var view = (global::Android.Views.View)viewHandler.PlatformView!;
            var current = view.Background;
            s_shown.TryGetValue(view, out var own);
            var ours = own is not null && ReferenceEquals(current, own.Drawable) && own.Drawable.Color.ToArgb() == own.Argb;
            if (!ours && own is not null) s_shown.Remove(view);
            if (modal && !ours) NoteModalDefault(view, current);
            if (color is null)
            {
                if (!ours) return false;
                s_shown.Remove(view);
                // Taken back only while nothing paints the page: a source that took it over keeps what it shows.
                if (viewHandler.VirtualView?.Background is { } paint && !paint.IsNullOrEmpty()) return false;
                view.Background = null;
                return true;
            }
            var argb = (int)color;
            var activity = Microsoft.Maui.Platform.ContextExtensions.GetActivity(view.Context!);
            if (activity is not null) ActivityWindows.Note(activity).Seen(ActivityWindows.Night(activity), argb);
            if (ours && own!.Argb == argb) return false;
            if (current is not null && !ours)
            {
                // Only a theme's window background MAUI gave a modal page is replaced, and only when stale: on any other
                // page a drawable Reactor didn't write is an app's, whatever its color.
                if (!modal || activity is null || !WindowDefault(view, activity, current, out var shownArgb) || shownArgb == argb) return false;
            }
            var drawable = new global::Android.Graphics.Drawables.ColorDrawable(new global::Android.Graphics.Color(argb));
            view.Background = drawable;
            s_shown.AddOrUpdate(view, new Shown(drawable, argb));
            return true;
        }

        // The drawable MAUI gave each modal page (ModalNavigationManager's SetWindowBackground, resolved when it is pushed),
        // weakly, recorded when Reactor first sees the page's background, and only if it is the theme's then: its constant
        // state is the theme's window background's, or failing that its color is the theme's window color. A modal page
        // whose first background isn't the theme's gets a record of nothing, so no later drawable is taken for MAUI's.
        private sealed record ModalDefault(global::Android.Graphics.Drawables.ColorDrawable? Drawable);

        private static readonly ConditionalWeakTable<global::Android.Views.View, ModalDefault> s_modalDefaults = [];

        private static void NoteModalDefault(global::Android.Views.View view, global::Android.Graphics.Drawables.Drawable? current)
        {
            if (current is null || s_modalDefaults.TryGetValue(view, out _)) return;
            s_modalDefaults.AddOrUpdate(view, new ModalDefault(current is global::Android.Graphics.Drawables.ColorDrawable color && IsThemes(view, color) ? color : null));
        }

        private static bool IsThemes(global::Android.Views.View view, global::Android.Graphics.Drawables.ColorDrawable drawable)
        {
            var context = view.Context!;
            using var attributes = context.Theme!.ObtainStyledAttributes([global::Android.Resource.Attribute.WindowBackground]);
            using var theme = attributes.GetDrawable(0);
            if (theme?.GetConstantState() is { } state && drawable.GetConstantState() is { } shown && state.Equals(shown)) return true;
            return ActivityWindows.WindowColor(context) == drawable.Color.ToArgb();
        }

        // Replaceable on a modal page: only the very drawable MAUI gave it (recorded above), and only while it still shows a
        // color the activity's theme has had for a night mode (at inflation, or seen since). Any other drawable is an app's.
        private static bool WindowDefault(global::Android.Views.View view, global::Android.App.Activity activity, global::Android.Graphics.Drawables.Drawable current, out int shownArgb)
        {
            shownArgb = 0;
            if (current is not global::Android.Graphics.Drawables.ColorDrawable shown) return false;
            if (!s_modalDefaults.TryGetValue(view, out var recorded) || !ReferenceEquals(recorded.Drawable, shown)) return false;
            shownArgb = shown.Color.ToArgb();
            return ActivityWindows.Note(activity).IsThemeColor(shownArgb);
        }

        private static readonly ConditionalWeakTable<global::Android.Views.View, object> s_watched = [];

        public void RepairOnAttach(object handler, ContentPage page)
        {
            var view = (global::Android.Views.View)((IViewHandler)handler).PlatformView!;
            if (s_watched.TryGetValue(view, out _)) return;
            var weak = new WeakReference<ContentPage>(page);
            s_watched.AddOrUpdate(view, weak);
            view.ViewAttachedToWindow += (_, _) =>
            {
                if (weak.TryGetTarget(out var target)) Current?.OnPageAttached(target);
            };
        }
    }
#endif
}

#if ANDROID
/// <summary>
/// Spec 905 §2.9 rule 8: what each activity's window was inflated with — the system's night mode and the theme's window
/// background color then (none when it isn't a color). Recorded when an activity is created, once Reactor watches
/// (<c>UseReactor</c> starts watching before the first activity; otherwise the first Reactor page or root does, and an
/// activity that already exists is recorded when Reactor first sees it). Only a runtime night-mode change makes the
/// window stale: MAUI's activity handles it without re-inflating the window.
/// </summary>
internal static class ActivityWindows
{
    /// <summary>
    /// The window's night mode and theme color at inflation, and the theme's window color seen for each night mode since
    /// (a modal MAUI pushed in either shows that mode's).
    /// </summary>
    internal sealed class Inflated(bool night, int? color)
    {
        private int? _light = night ? null : color;
        private int? _dark = night ? color : null;

        public bool Night { get; } = night;
        public int? Color { get; } = color;

        public void Seen(bool inNight, int argb)
        {
            if (inNight) _dark = argb;
            else _light = argb;
        }

        public bool IsThemeColor(int argb) => argb == _light || argb == _dark;
    }

    private static readonly ConditionalWeakTable<global::Android.App.Activity, Inflated> s_inflated = [];
    private static bool s_started;

    /// <summary>Starts watching activity creation (once), and records the current activity if there is one.</summary>
    public static void Start()
    {
        if (!s_started)
        {
            s_started = true;
            if (global::Android.App.Application.Context is global::Android.App.Application application)
                application.RegisterActivityLifecycleCallbacks(new Watcher());
        }
        if (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity is { } current) Note(current);
    }

    /// <summary>The activity's record: the one taken at its creation, or now, when Reactor first sees it.</summary>
    public static Inflated Note(global::Android.App.Activity activity) =>
        s_inflated.GetValue(activity, static a => new Inflated(Night(a), WindowColor(a)));

    public static bool Night(global::Android.Content.Context context) =>
        (context.Resources!.Configuration!.UiMode & global::Android.Content.Res.UiMode.NightMask) == global::Android.Content.Res.UiMode.NightYes;

    /// <summary>The theme's window background now, as an ARGB color, or null when it isn't a color.</summary>
    public static int? WindowColor(global::Android.Content.Context context)
    {
        using var attributes = context.Theme!.ObtainStyledAttributes([global::Android.Resource.Attribute.WindowBackground]);
        using var drawable = attributes.GetDrawable(0);
        return drawable is global::Android.Graphics.Drawables.ColorDrawable color ? color.Color.ToArgb() : null;
    }

    private sealed class Watcher : Java.Lang.Object, global::Android.App.Application.IActivityLifecycleCallbacks
    {
        public void OnActivityCreated(global::Android.App.Activity activity, global::Android.OS.Bundle? savedInstanceState) => Note(activity);
        public void OnActivityDestroyed(global::Android.App.Activity activity) { }
        public void OnActivityPaused(global::Android.App.Activity activity) { }
        public void OnActivityResumed(global::Android.App.Activity activity) { }
        public void OnActivitySaveInstanceState(global::Android.App.Activity activity, global::Android.OS.Bundle outState) { }
        public void OnActivityStarted(global::Android.App.Activity activity) { }
        public void OnActivityStopped(global::Android.App.Activity activity) { }
    }
}
#endif
