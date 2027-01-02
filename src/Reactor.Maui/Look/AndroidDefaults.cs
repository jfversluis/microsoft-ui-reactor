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
    /// after a theme change, natively, from MAUI's own view recipes (spec 905 §2.9). Read once, when the first root
    /// mounts; setting it afterwards throws, so a process never mixes repaired and unrepaired views. Ignored off Android.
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
}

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

    // Spec 905 §2.9 rule 8: the pages Reactor creates (a page element's, a window's view host, a ReactorPage), weakly.
    private static readonly ConditionalWeakTable<ContentPage, object> s_pages = [];
    private static readonly object s_tracked = new();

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
        Volatile.Write(ref s_current, new AndroidDefaults(platform, static () => ThemeSource.Current.Read().Generation));
#if ANDROID
        InstallHook();
#endif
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
    /// Tracks a page Reactor creates, for its background (rule 8). Before the first root reads the opt-out every page is
    /// tracked; after it, only while there is a resolver (never off Android, never opted out).
    /// </summary>
    internal static void TrackPage(ContentPage page)
    {
        if (s_installed && Current is null) return;
        s_pages.AddOrUpdate(page, s_tracked);
    }

    /// <summary>The theme pass's repair of every tracked page that is connected (rule 8).</summary>
    public void RepairPages()
    {
        foreach (var (page, _) in s_pages) RepairPage(page, platform.HandlerOf(page));
    }

    /// <summary>MAUI mapped a page's background (the appended mapping, rule 8).</summary>
    public void OnPageMapped(object handler, IView view)
    {
        Invocations++;
        if (view is ContentPage page && s_pages.TryGetValue(page, out _) && ReferenceEquals(platform.HandlerOf(view), handler)) RepairPage(page, handler);
    }

    // The staleness test is the platform's (the window's background, not a generation): the window is inflated with the
    // activity, before any page, so a page connected after a theme change is behind a stale window too.
    private void RepairPage(ContentPage page, object? handler)
    {
        if (handler is null || !platform.IsConnected(handler, page) || !OwnedPage(page)) return;
        if (platform.ContextOf(handler) is not { } context) return;
        platform.Write(handler, DefaultKey.PageBackground, Snapshot(DefaultKey.PageBackground, context));
        Writes++;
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
    private static void InstallHook()
    {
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
            if (key == DefaultKey.PageBackground) return WindowBackgroundColor(android);
            if (key == DefaultKey.LabelText)
            {
                using var label = new Microsoft.Maui.Platform.MauiTextView(android);
                return label.TextColors!;
            }
            using var button = new Microsoft.Maui.Platform.MauiMaterialButton(android);
            return (key == DefaultKey.ButtonText ? button.TextColors : button.BackgroundTintList)!;
        }

        // The theme's window background now: the color the activity's window is inflated with in this theme (a launch in
        // dark shows it); the theme's colorBackground when the window background isn't a color.
        private static global::Android.Graphics.Color WindowBackgroundColor(global::Android.Content.Context context)
        {
            using (var window = context.Theme!.ObtainStyledAttributes([global::Android.Resource.Attribute.WindowBackground]))
            {
                using var drawable = window.GetDrawable(0);
                if (drawable is global::Android.Graphics.Drawables.ColorDrawable color) return color.Color;
            }
            using var background = context.Theme!.ObtainStyledAttributes([global::Android.Resource.Attribute.ColorBackground]);
            return background.GetColor(0, global::Android.Graphics.Color.White);
        }

        public void Write(object handler, DefaultKey key, object list)
        {
            if (key == DefaultKey.PageBackground)
            {
                WritePage((global::Android.Views.View)((IViewHandler)handler).PlatformView!, (global::Android.Graphics.Color)list);
                return;
            }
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

        // Nothing while the page shows the theme's color already: its own (an earlier repair), or, with no background of
        // its own, the window's (no theme change since the activity inflated it, so a page is as plain MAUI's). Otherwise
        // the page takes the color, over the window's stale one.
        private static void WritePage(global::Android.Views.View page, global::Android.Graphics.Color color)
        {
            var own = page.Background;
            if (own is global::Android.Graphics.Drawables.ColorDrawable current && current.Color == color) return;
            if (own is null && Microsoft.Maui.Platform.ContextExtensions.GetActivity(page.Context!)?.Window?.DecorView?.Background is global::Android.Graphics.Drawables.ColorDrawable window
                && window.Color == color) return;
            page.Background = new global::Android.Graphics.Drawables.ColorDrawable(color);
        }
    }
#endif
}
