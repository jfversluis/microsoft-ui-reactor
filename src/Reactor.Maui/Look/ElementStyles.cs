using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// Implicit styles for Reactor elements, by exact element type (spec 071 §2.4, §2.7). Immutable: <see cref="Add"/> and
/// <see cref="Remove"/> return a new instance. A render of a <c>WithStyles</c> scope with the same instance does nothing.
/// </summary>
public sealed class ElementStyles
{
    private readonly Dictionary<Type, StyleEntry> _entries;

    private ElementStyles(Dictionary<Type, StyleEntry> entries) => _entries = entries;

    public static ElementStyles Empty { get; } = new([]);

    /// <summary>
    /// <paramref name="style"/>'s set look properties and theme bindings become the type's defaults;
    /// <paramref name="disabled"/>'s apply while the element is effectively disabled (a disabled variant can't set
    /// <c>IsEnabled</c>: one there is ignored and reported once). Replaces an earlier entry for the type.
    /// </summary>
    public ElementStyles Add<TElement>(TElement style, TElement? disabled = null) where TElement : ViewElement
    {
        ArgumentNullException.ThrowIfNull(style);
        var entries = new Dictionary<Type, StyleEntry>(_entries) { [typeof(TElement)] = new StyleEntry(typeof(TElement), style, disabled) };
        return new ElementStyles(entries);
    }

    /// <summary>Returns styles without an entry for <typeparamref name="TElement"/> (the type then falls through to an outer scope).</summary>
    public ElementStyles Remove<TElement>() where TElement : ViewElement
    {
        if (!_entries.ContainsKey(typeof(TElement))) return this;
        var entries = new Dictionary<Type, StyleEntry>(_entries);
        entries.Remove(typeof(TElement));
        return new ElementStyles(entries);
    }

    internal IReadOnlyDictionary<Type, StyleEntry> Entries => _entries;
}

/// <summary>One type's style and Disabled variant, with the descriptors each sets (literal or binding).</summary>
internal sealed class StyleEntry
{
    public StyleEntry(Type type, ViewElement style, ViewElement? disabled)
    {
        Style = style;
        Disabled = disabled;
        Setters = SettersOf(type, style);
        SetterValues = ValuesOf(style, Setters);
        DecidesBackend = Setters.Any(static p => p.DecidesBackend);
        if (disabled is null) return;
        var variant = SettersOf(type, disabled);
        if (variant.Contains(LookProperties.View.IsEnabled))
        {
            variant = [.. variant.Where(static p => p != LookProperties.View.IsEnabled)];
            LookReports.Once($"VariantIsEnabled:{RuntimeHelpers.GetHashCode(this)}", "ElementStyles",
                $"The Disabled variant of the {type.Name} style sets IsEnabled; it is ignored (a Disabled variant applies while the element is disabled, so it can't change that).");
        }
        DisabledSetters = variant;
        DisabledValues = ValuesOf(disabled, variant);
        DecidesBackend |= variant.Any(static p => p.DecidesBackend);
    }

    /// <summary>Whether the style or its variant sets a property the direct registry's backend checks read.</summary>
    public bool DecidesBackend { get; }

    public ViewElement Style { get; }
    public ViewElement? Disabled { get; }
    public LookProperty[] Setters { get; }
    public LookProperty[] DisabledSetters { get; } = [];

    /// <summary>
    /// Each setter's value per theme, boxed once when the entry is made, and whether it is a binding (so the host is
    /// themed): a projection reads them without allocating (spec 071 §2.14 premise 6 (ii)).
    /// </summary>
    public (object? Light, object? Dark, bool Themed)[] SetterValues { get; }
    public (object? Light, object? Dark, bool Themed)[] DisabledValues { get; } = [];

    /// <summary>Whether a value of the entry (style or variant) is theme-bound, so a theme change can change it.</summary>
    public bool Themed => Style.ThemeBindings is { Count: > 0 } || Disabled?.ThemeBindings is { Count: > 0 };

    // A style's value of a property it sets: its literal, else its binding resolved.
    private static (object?, object?, bool)[] ValuesOf(Element source, LookProperty[] setters) =>
        [.. setters.Select(p => p.IsSet(source)
            ? (p.Get(source), p.Get(source), false)
            : (((IAppThemeValue)source.ThemeBindings![p]).For(AppTheme.Light), ((IAppThemeValue)source.ThemeBindings![p]).For(AppTheme.Dark), true))];

    private static LookProperty[] SettersOf(Type type, Element source) =>
        [.. LookProperties.For(type).Where(p => p.IsSet(source) || source.ThemeBindings?.ContainsKey(p) == true)];
}

/// <summary>Provides <see cref="ElementStyles"/> to a subtree; created by <c>WithStyles</c>. A composition primitive.</summary>
public sealed record StylesElement(ElementStyles Styles, Element? Child) : Element;

/// <summary>
/// A <c>WithStyles</c> scope's state (spec 071 §2.7 rules 2–5): its entries resolved over the enclosing scope's, the
/// hosts below it by exact type (whether or not their type has an entry), and its inner scopes.
/// </summary>
internal sealed class StyleScope(StyleScope? outer)
{
    public StyleScope? Outer { get; } = outer;

    /// <summary>The scope's own styles, as last rendered.</summary>
    public ElementStyles Styles { get; private set; } = ElementStyles.Empty;
    public IReadOnlyDictionary<Type, StyleEntry> Resolved { get; private set; } = new Dictionary<Type, StyleEntry>();
    public Dictionary<Type, HashSet<Microsoft.UI.Reactor.Hosting.Node>> Members { get; } = [];
    public HashSet<StyleScope> Inner { get; } = [];

    /// <summary>How many times a scope's table was resolved; for the "resolved once per scope" test.</summary>
    internal static int Resolutions;

    /// <summary>Recomputes the table from <paramref name="styles"/> over the outer scope's; returns the types whose entry changed.</summary>
    public HashSet<Type> Resolve(ElementStyles styles)
    {
        Resolutions++;
        Styles = styles;
        var resolved = Outer is { } outer ? new Dictionary<Type, StyleEntry>(outer.Resolved) : [];
        foreach (var (type, entry) in styles.Entries) resolved[type] = entry;
        var changed = new HashSet<Type>();
        foreach (var (type, entry) in resolved)
            if (!Resolved.TryGetValue(type, out var before) || !ReferenceEquals(before, entry)) changed.Add(type);
        foreach (var type in Resolved.Keys)
            if (!resolved.ContainsKey(type)) changed.Add(type);
        Resolved = resolved;
        return changed;
    }

    public StyleEntry? For(Type type) => Resolved.TryGetValue(type, out var entry) ? entry : null;

    public void Join(Microsoft.UI.Reactor.Hosting.Node host)
    {
        var type = host.Element.GetType();
        if (!Members.TryGetValue(type, out var set)) Members[type] = set = [];
        set.Add(host);
    }

    public void Leave(Microsoft.UI.Reactor.Hosting.Node host)
    {
        if (Members.TryGetValue(host.Element.GetType(), out var set)) set.Remove(host);
    }
}
