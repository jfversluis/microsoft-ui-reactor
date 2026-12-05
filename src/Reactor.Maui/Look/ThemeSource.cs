using Microsoft.UI.Reactor.Core.Diagnostics;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// The app-wide theme authority (spec 905 §2.5 rules 3–5, §2.6): the theme MAUI last announced through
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
/// Projection and the look patch (spec 905 §2.3): a host's applied element is its declaration with its theme bindings
/// resolved for the current theme (a literal always wins); a look patch writes only the look properties that changed,
/// through their descriptors, and never runs the handler's <c>Update</c>.
/// </summary>
internal static class Look
{
    /// <summary>
    /// The applied element for <paramref name="declared"/> under <paramref name="theme"/> (spec 905 §2.5 rule 1, §2.7
    /// rule 1, §2.8 rule 7): per property, the declared literal, else the declared binding, else the style's literal,
    /// else the style's binding; while <paramref name="disabled"/>, the Disabled variant's values above all of them.
    /// <paramref name="themed"/> is whether a binding applies, i.e. whether a theme change can change the result.
    /// Returns the declaration itself when nothing is projected, and otherwise one copy filled in place.
    /// </summary>
    public static Element Project(Element declared, StyleEntry? entry, bool disabled, AppTheme theme, out bool themed)
    {
        var assignments = new List<(LookProperty, object?)>();
        themed = Collect(declared, entry, disabled, theme, assignments);
        if (assignments.Count == 0) return declared;
        var builder = new LookBuilder();
        builder.Begin(declared);
        builder.ApplyState(assignments);
        return builder.Current;
    }

    /// <summary>
    /// The values <see cref="Project"/> would write, in order (a later one for the same property wins), without copying
    /// anything. Returns whether a binding applies.
    /// </summary>
    internal static bool Collect(Element declared, StyleEntry? entry, bool disabled, AppTheme theme, List<(LookProperty Property, object? Value)> into)
    {
        into.Clear();
        var themed = false;
        var bindings = declared.ThemeBindings;
        if (entry is null && bindings is not { Count: > 0 }) return false;
        var bound = bindings as LookBindings;
        if (bound is not null)
            for (var i = 0; i < bound.Count; i++)
            {
                var property = bound.KeyAt(i);
                // A declared literal hides its binding (rule 1).
                if (!property.Applies(declared) || property.IsSet(declared)) continue;
                themed = true;
                into.Add((property, bound.ValueAt(i, theme)));
            }
        if (entry is null) return themed;
        var dark = theme == AppTheme.Dark;
        for (var i = 0; i < entry.Setters.Length; i++)
        {
            var property = entry.Setters[i];
            if (property.IsSet(declared) || (bound is not null && bound.IndexOf(property) >= 0)) continue;
            var (light, darkValue, isBinding) = entry.SetterValues[i];
            themed |= isBinding;
            into.Add((property, dark ? darkValue : light));
        }
        if (disabled && entry.Disabled is not null)
            for (var i = 0; i < entry.DisabledSetters.Length; i++)
            {
                var (light, darkValue, isBinding) = entry.DisabledValues[i];
                themed |= isBinding;
                into.Add((entry.DisabledSetters[i], dark ? darkValue : light));
            }
        return themed;
    }

    /// <summary>Copies made by projections on this thread, for the allocation bound's counting test (spec 905 §2.14 premise 6 (ii)).</summary>
    [ThreadStatic] internal static int ElementCopies;

    /// <summary>Copies of a host's <see cref="ViewModifiers"/> made by projections on this thread, counted apart.</summary>
    [ThreadStatic] internal static int ModifierCopies;


    /// <summary>Called for each primary patch write to a Controls view (spec 905 §2.13's write counts); for tests.</summary>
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

/// <summary>
/// A projection's one private copy of a declaration (spec 905 §2.14 premise 6 (ii)): created at the first value that
/// differs from the declaration, then filled in place through the descriptors' init-setter accessors. Successive states
/// (the eligibility envelope's themes and Disabled variant, then the applied state) reuse the same copy: a property an
/// earlier state wrote goes back to the declaration's value.
/// </summary>
internal sealed class LookBuilder
{
    private readonly List<LookProperty> _touched = [];
    private Element _declared = null!;
    private Element? _copy;
    private ViewModifiers? _modifiers;

    [ThreadStatic] private static LookBuilder? t_shared;

    /// <summary>The engine's builder, one per thread.</summary>
    public static LookBuilder Shared => t_shared ??= new LookBuilder();

    /// <summary>The host the builder was primed for by the eligibility check, so the projection that follows continues it.</summary>
    public object? PrimedFor { get; set; }

    public Element Declared => _declared;

    public bool HasCopy => _copy is not null;

    public void Begin(Element declared)
    {
        _declared = declared;
        _copy = null;
        _modifiers = null;
        _touched.Clear();
        PrimedFor = null;
    }

    /// <summary>Makes the copy show the declaration with exactly <paramref name="assignments"/> applied.</summary>
    public void ApplyState(List<(LookProperty Property, object? Value)> assignments)
    {
        foreach (var touched in _touched)
        {
            var assigned = false;
            foreach (var (property, _) in assignments)
                if (ReferenceEquals(property, touched)) { assigned = true; break; }
            if (!assigned) Write(touched, touched.Get(_declared));
        }
        foreach (var (property, value) in assignments)
        {
            Write(property, value);
            if (!_touched.Contains(property)) _touched.Add(property);
        }
    }

    public Element Current => _copy ?? _declared;

    /// <summary>Lets go of the declaration and the copy, so the shared builder keeps no tree alive.</summary>
    public void Release()
    {
        _declared = null!;
        _copy = null;
        _modifiers = null;
        _touched.Clear();
        PrimedFor = null;
    }

    private void Write(LookProperty property, object? value)
    {
        if (_copy is null)
        {
            _copy = _declared with { };
            Look.ElementCopies++;
        }
        if (!property.IsModifier)
        {
            property.Assign(_copy, value);
            return;
        }
        if (_modifiers is null)
        {
            var view = (ViewElement)_copy;
            _modifiers = (view.Modifiers ?? ViewModifiers.Empty) with { };
            Look.ModifierCopies++;
            LookAccessors.ViewElement_Modifiers(view, _modifiers);
        }
        property.AssignModifier(_modifiers, value);
    }
}
