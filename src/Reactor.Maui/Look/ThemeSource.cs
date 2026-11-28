using Microsoft.UI.Reactor.Core.Diagnostics;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// The app-wide theme authority (spec 071 §2.5 rules 3–5, §2.6): the theme MAUI last announced through
/// <c>Application.RequestedThemeChanged</c>, published as one immutable <c>(Theme, Generation)</c> snapshot by a single
/// reference write. Generations only increase. Before its first announcement it holds <c>RequestedTheme</c> read when it
/// subscribed. It wakes each subscribed top root through that root's own scheduler; a notification carries no theme.
/// </summary>
internal sealed class ThemeSource
{
    internal sealed record Snapshot(AppTheme Theme, long Generation);

    private static ThemeSource? s_current;
    private static readonly Lock CurrentGate = new();

    private readonly Lock _gate = new();
    // Weak, so a root dropped without unmounting stays collectable.
    private readonly List<WeakReference<ReactorRoot>> _subscribers = [];
    private Snapshot _snapshot;
    private Application? _application;

    private ThemeSource(AppTheme initial) => _snapshot = new Snapshot(initial, 0);

    /// <summary>The app's source, created and subscribed when the first Reactor host needs it.</summary>
    public static ThemeSource Current => Volatile.Read(ref s_current) ?? Create();

    private static ThemeSource Create()
    {
        lock (CurrentGate)
        {
            if (s_current is { } existing)
            {
                existing.EnsureSubscribed();
                return existing;
            }
            var source = new ThemeSource(Application.Current?.RequestedTheme ?? AppTheme.Unspecified);
            source.EnsureSubscribed();
            Volatile.Write(ref s_current, source);
            return source;
        }
    }

    /// <summary><c>Application.RequestedTheme</c>, for the divergence diagnostic; a seam for headless tests.</summary>
    internal Func<AppTheme?> Requested { get; set; } = static () => Application.Current?.RequestedTheme;

    /// <summary>Subscribes to the current application once one exists (a host built before it).</summary>
    public void EnsureApplication() => EnsureSubscribed();

    /// <summary>Replaces the source for a test; the returned source announces through <see cref="Announce"/>.</summary>
    internal static ThemeSource ForTests(AppTheme initial = AppTheme.Light)
    {
        var source = new ThemeSource(initial) { _manual = true };
        Volatile.Write(ref s_current, source);
        return source;
    }

    private bool _manual;

    /// <summary>The current snapshot: read once and use both fields of it.</summary>
    public Snapshot Read() => Volatile.Read(ref _snapshot);

    /// <summary>Called between a reader's two observations; for the controlled-interleaving test.</summary>
    internal Action? BeforePublish { get; set; }

    private void EnsureSubscribed()
    {
        if (_manual || _application is not null || Application.Current is not { } app) return;
        _application = app;
        app.RequestedThemeChanged += OnRequestedThemeChanged;
    }

    private void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e) => Announce(e.RequestedTheme);

    /// <summary>Publishes an announcement and wakes every subscribed root (the test seam calls it directly).</summary>
    internal void Announce(AppTheme theme)
    {
        ReactorRoot[] subscribers;
        lock (_gate)
        {
            BeforePublish?.Invoke();
            Volatile.Write(ref _snapshot, new Snapshot(theme, _snapshot.Generation + 1));
            _subscribers.RemoveAll(static r => !r.TryGetTarget(out _));
            subscribers = [.. _subscribers.Select(static r => r.TryGetTarget(out var root) ? root : null).OfType<ReactorRoot>()];
        }
        foreach (var root in subscribers) root.WakeForTheme();
    }

    public void Subscribe(ReactorRoot root)
    {
        lock (_gate)
            if (SubscriberCountLocked(root) == 0) _subscribers.Add(new WeakReference<ReactorRoot>(root));
    }

    public void Unsubscribe(ReactorRoot root)
    {
        lock (_gate) _subscribers.RemoveAll(r => !r.TryGetTarget(out var target) || ReferenceEquals(target, root));
    }

    /// <summary>How many times <paramref name="root"/> is subscribed (0 or 1); for tests.</summary>
    internal int SubscriberCount(ReactorRoot root)
    {
        lock (_gate) return SubscriberCountLocked(root);
    }

    private int SubscriberCountLocked(ReactorRoot root) => _subscribers.Count(r => r.TryGetTarget(out var target) && ReferenceEquals(target, root));
}

/// <summary>
/// Projection and the look patch (spec 071 §2.3): a host's applied element is its declaration with its theme bindings
/// resolved for the current theme (a literal always wins); a look patch writes only the look properties that changed,
/// through their descriptors, and never runs the handler's <c>Update</c>.
/// </summary>
internal static class Look
{
    /// <summary>
    /// The applied element for <paramref name="declared"/> under <paramref name="theme"/> (spec 071 §2.5 rule 1, §2.7
    /// rule 1, §2.8 rule 7): per property, the declared literal, else the declared binding, else the style's literal,
    /// else the style's binding; while <paramref name="disabled"/>, the Disabled variant's values above all of them.
    /// <paramref name="themed"/> is whether a binding applies, i.e. whether a theme change can change the result.
    /// Returns the declaration itself when nothing is projected.
    /// </summary>
    public static Element Project(Element declared, StyleEntry? entry, bool disabled, AppTheme theme, out bool themed)
    {
        themed = false;
        var bindings = declared.ThemeBindings;
        if (entry is null && bindings is not { Count: > 0 }) return declared;
        var applied = declared;
        if (bindings is { Count: > 0 })
            foreach (var (property, value) in bindings)
            {
                // A declared literal hides its binding (rule 1).
                if (!property.Applies(declared) || property.IsSet(declared)) continue;
                themed = true;
                applied = property.Set(applied, ((IAppThemeValue)value).For(theme));
            }
        if (entry is null) return applied;
        foreach (var property in entry.Setters)
        {
            if (property.IsSet(declared) || bindings?.ContainsKey(property) == true) continue;
            applied = property.Set(applied, ValueOf(entry.Style, property, theme, ref themed));
        }
        if (disabled && entry.Disabled is { } variant)
            foreach (var property in entry.DisabledSetters)
                applied = property.Set(applied, ValueOf(variant, property, theme, ref themed));
        return applied;
    }

    // A style's (or variant's) value of a property it sets: its literal, else its binding resolved.
    private static object? ValueOf(Element source, LookProperty property, AppTheme theme, ref bool themed)
    {
        if (property.IsSet(source)) return property.Get(source);
        themed = true;
        return ((IAppThemeValue)source.ThemeBindings![property]).For(theme);
    }

    /// <summary>Called for each primary patch write to a Controls view (spec 071 §2.13's write counts); for tests.</summary>
    internal static Action<object, LookProperty>? PatchWritten { get; set; }

    /// <summary>Writes the look properties that differ between <paramref name="previous"/> and <paramref name="next"/>.</summary>
    public static void Patch(object native, Element previous, Element next)
    {
        switch (native)
        {
            case DirectView direct:
                PatchDirect(direct, previous, next);
                break;
            case BindableObject target:
                foreach (var property in LookProperties.For(next.GetType()))
                {
                    var after = property.Get(next);
                    if (property.ValueEquals(property.Get(previous), after)) continue;
                    PatchWritten?.Invoke(target, property);
                    property.WriteControls(target, after);
                }
                break;
        }
    }

    // A direct view's look setters compare field by field, so only changed look fields are written and re-mapped; none
    // of them touches a controlled value (text, checked state, a slider's value).
    private static void PatchDirect(DirectView view, Element previous, Element next)
    {
        switch (view)
        {
            case DirectLabel label: label.Apply((LabelElement)next); break;
            case DirectButton button: button.Apply((ButtonElement)next); break;
            case DirectEntry entry: entry.Apply((EntryElement)next); break;
            case DirectCheckBox checkBox: checkBox.Apply((CheckBoxElement)next); break;
            case DirectSwitch toggle: toggle.Apply((SwitchElement)next); break;
            case DirectSlider slider: slider.Apply((SliderElement)next); break;
            case DirectProgressBar progress: progress.Apply((ProgressBarElement)next); break;
            case DirectActivityIndicator spinner: spinner.Apply((ActivityIndicatorElement)next); break;
            case DirectImage image: image.Apply((ImageElement)previous, (ImageElement)next); break;
            case DirectStackLayout stack:
                stack.SetSpacing(next switch { VStackElement v => v.Spacing, HStackElement h => h.Spacing, _ => stack.Spacing });
                stack.SetPadding(((LayoutElement)next).Padding);
                break;
            case DirectGrid grid:
                grid.Apply((GridElement)next);
                grid.SetPadding(((LayoutElement)next).Padding);
                break;
            case DirectLayout layout: layout.SetPadding(((LayoutElement)next).Padding); break;
        }
        view.ApplyModifiers((previous as ViewElement)?.Modifiers, (next as ViewElement)?.Modifiers, mounting: false);
    }

    internal static void ReportSlowSettle() =>
        DiagnosticLog.Warning(LogCategory.Reactor, "ThemePass",
            "Theme changes kept arriving while Reactor applied them; the last pass was posted, so it lands after MAUI's frame.");
}
