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
    /// after a theme change, natively, from MAUI's own view recipes (spec 071 §2.9). Read once, when the first root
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

/// <summary>A theme-derived Android default Reactor repairs (spec 071 §2.9 rule 2; premise 3's stale properties).</summary>
internal enum DefaultKey
{
    LabelText,
    ButtonText,
    ButtonTint,
}

/// <summary>The platform side of the default resolver; Android's, or a stub in headless tests.</summary>
internal interface IDefaultsPlatform
{
    /// <summary>The context a reference for <paramref name="handler"/> is built on (its base context), or null.</summary>
    object? ContextOf(object handler);

    /// <summary>Whether <paramref name="handler"/> is connected to <paramref name="view"/> with a platform view.</summary>
    bool IsConnected(object handler, IView view);

    /// <summary>Builds the reference view for <paramref name="key"/>'s recipe on <paramref name="context"/>, reads every state's list, disposes it.</summary>
    object Reference(DefaultKey key, object context);

    /// <summary>Writes <paramref name="list"/> natively (never through <c>UpdateValue</c>).</summary>
    void Write(object handler, DefaultKey key, object list);
}

/// <summary>
/// Android's theme-derived defaults (spec 071 §2.9). A view whose default shows (no source supplies the property) keeps
/// its inflation-time colors on Android after a theme change, and MAUI restores those stale colors when a value is
/// cleared. Reactor writes the current generation's reference lists natively: in the theme pass, and after MAUI's own
/// mapping of the key, through an appended mapping that rechecks live ownership on every invocation.
/// </summary>
internal sealed class AndroidDefaults(IDefaultsPlatform platform, Func<long> generation)
{
    private static AndroidDefaults? s_current;
    private static bool s_installed;

    private readonly ConditionalWeakTable<IView, Registration> _registered = [];
    private ConditionalWeakTable<object, Dictionary<DefaultKey, object>> _snapshots = [];
    private long _snapshotGeneration = -1;

    /// <summary>The process's resolver, while the opt-out allows one; set when the first root mounts.</summary>
    public static AndroidDefaults? Current => Volatile.Read(ref s_current);

    // Counters for tests and the gate.
    public int Invocations { get; private set; }
    public int Writes { get; private set; }
    public int ReferencesBuilt { get; private set; }

    /// <summary>
    /// Time the resolver took, in stopwatch ticks, for the performance gate: each theme pass's whole loop over the
    /// registered hosts (references included), and the hook's repairs that write.
    /// </summary>
    public long ElapsedTicks { get; private set; }

    /// <summary>Called when a root first mounts: reads the opt-out once and, on Android, installs the hook.</summary>
    public static void EnsureStarted()
    {
        if (s_installed) return;
        s_installed = true;
        if (!ReactorTheme.Freeze()) return;
#if ANDROID
        Volatile.Write(ref s_current, new AndroidDefaults(new AndroidDefaultsPlatform(), static () => ThemeSource.Current.Read().Generation));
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
        Volatile.Write(ref s_current, null);
    }

    internal static IReadOnlyList<DefaultKey> KeysFor(object native) => native switch
    {
        MauiLabel or DirectLabel => [DefaultKey.LabelText],
        MauiButton or DirectButton => [DefaultKey.ButtonText, DefaultKey.ButtonTint],
        _ => [],
    };

    /// <summary>Registers a host's view at mount: live ownership for its repairable keys (rule 4).</summary>
    public void Register(Node node)
    {
        if (node.Native is not IView view || KeysFor(view).Count == 0) return;
        var registration = new Registration(node);
        _registered.AddOrUpdate(view, registration);
        switch (view)
        {
            case VisualElement controls:
                controls.HandlerChanged += registration.OnHandlerChanged;
                break;
            case DirectView direct:
                direct.HandlerChanged += registration.OnDirectHandlerChanged;
                break;
        }
        registration.Owner = this;
    }

    /// <summary>Removes the registration at unmount; a late mapping of the view writes nothing.</summary>
    public void Unregister(Node node)
    {
        if (node.Native is not IView view || !_registered.TryGetValue(view, out var registration)) return;
        _registered.Remove(view);
        switch (view)
        {
            case VisualElement controls:
                controls.HandlerChanged -= registration.OnHandlerChanged;
                break;
            case DirectView direct:
                direct.HandlerChanged -= registration.OnDirectHandlerChanged;
                break;
        }
    }

    public bool IsRegistered(IView view) => _registered.TryGetValue(view, out _);

    /// <summary>MAUI mapped <paramref name="key"/> on <paramref name="view"/> (the appended mapping, rule 4).</summary>
    public void OnMapped(object handler, IView view, DefaultKey key)
    {
        Invocations++;
        if (!_registered.TryGetValue(view, out var registration)) return;
        // The handler the view was registered with: adopted at its first mapping (a view mounts before it connects).
        registration.Handler ??= new WeakReference<object>(handler);
        if (!registration.Handler.TryGetTarget(out var registered) || !ReferenceEquals(registered, handler)) return;
        Repair(registration, handler, view, key, timed: true);
    }

    /// <summary>The theme pass's repair of one host: every owned key, for the current generation.</summary>
    public void RepairNode(Node node)
    {
        if (node.Unmounted || node.Native is not IView view || !_registered.TryGetValue(view, out var registration)) return;
        if (registration.Handler is null || !registration.Handler.TryGetTarget(out var handler)) return;
        foreach (var key in KeysFor(view)) Repair(registration, handler, view, key, timed: false);
    }

    // The theme pass times its whole loop (AddPassTicks); the hook times only the repairs that write, so the timer
    // itself doesn't add two clock reads to every mapping MAUI makes (premise 6's resolver bound).
    private void Repair(Registration registration, object handler, IView view, DefaultKey key, bool timed)
    {
        if (registration.Node.Unmounted || !platform.IsConnected(handler, view) || !Owned(registration.Node, view, key)) return;
        if (platform.ContextOf(handler) is not { } context) return;
        var start = timed ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        var list = Snapshot(key, context);
        platform.Write(handler, key, list);
        Writes++;
        if (timed) ElapsedTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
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

    private sealed class Registration(Node node)
    {
        public Node Node { get; } = node;
        public WeakReference<object>? Handler { get; set; }
        public AndroidDefaults? Owner { get; set; }

        // A handler detach ends the registration (rule 4).
        public void OnHandlerChanged(object? sender, EventArgs e)
        {
            if (sender is VisualElement { Handler: null }) Owner?.Unregister(Node);
        }

        public void OnDirectHandlerChanged()
        {
            if (Node.Native is DirectView { Handler: null }) Owner?.Unregister(Node);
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
    }

    /// <summary>Android: references from MAUI's own creation recipes on the handler's base context (§2.1.6).</summary>
    private sealed class AndroidDefaultsPlatform : IDefaultsPlatform
    {
        public object? ContextOf(object handler) => (handler as IViewHandler)?.MauiContext?.Context;

        public bool IsConnected(object handler, IView view) =>
            handler is IViewHandler { PlatformView: not null } connected && ReferenceEquals(connected.VirtualView, view);

        public object Reference(DefaultKey key, object context)
        {
            var android = (global::Android.Content.Context)context;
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
    }
#endif
}
