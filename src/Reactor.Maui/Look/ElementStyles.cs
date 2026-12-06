using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// Implicit styles for Reactor elements, by exact element type (spec 905 §2.4, §2.7). Immutable: <see cref="Add"/> and
/// <see cref="Remove"/> return a new instance. Two instances are equal when they have entries for the same types whose
/// styles and Disabled variants are equal records, so a <c>WithStyles</c> scope rendered with an equal instance (built
/// again inside <c>Render</c>, say) does nothing; comparing costs a record comparison per entry, building one allocates
/// it, so styles that don't change are best kept in a <c>static readonly</c> field.
/// </summary>
public sealed class ElementStyles : IEquatable<ElementStyles>
{
    private readonly Dictionary<Type, StyleEntry> _entries;

    private ElementStyles(Dictionary<Type, StyleEntry> entries) => _entries = entries;

    public static ElementStyles Empty { get; } = new([]);

    /// <summary>
    /// <paramref name="style"/>'s set look properties and theme bindings become the type's defaults;
    /// <paramref name="disabled"/>'s apply while the element is effectively disabled (a disabled variant can't set
    /// <c>IsEnabled</c>: one there is ignored and reported once). Replaces an earlier entry for the type.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <typeparamref name="TElement"/> is abstract, or <paramref name="style"/> or <paramref name="disabled"/> is of a
    /// type derived from it: a style applies to its exact element type only.
    /// </exception>
    public ElementStyles Add<TElement>(TElement style, TElement? disabled = null) where TElement : ViewElement
    {
        ArgumentNullException.ThrowIfNull(style);
        var type = ExactType<TElement>();
        if (style.GetType() != type) throw Mismatch(type, style.GetType(), nameof(style));
        if (disabled is not null && disabled.GetType() != type) throw Mismatch(type, disabled.GetType(), nameof(disabled));
        var entries = new Dictionary<Type, StyleEntry>(_entries) { [type] = new StyleEntry(type, style, disabled) };
        return new ElementStyles(entries);
    }

    /// <summary>Returns styles without an entry for <typeparamref name="TElement"/> (the type then falls through to an outer scope).</summary>
    /// <exception cref="ArgumentException"><typeparamref name="TElement"/> is abstract (no entry can have that type).</exception>
    public ElementStyles Remove<TElement>() where TElement : ViewElement
    {
        var type = ExactType<TElement>();
        if (!_entries.ContainsKey(type)) return this;
        var entries = new Dictionary<Type, StyleEntry>(_entries);
        entries.Remove(type);
        return new ElementStyles(entries);
    }

    internal IReadOnlyDictionary<Type, StyleEntry> Entries => _entries;

    public bool Equals(ElementStyles? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null || other._entries.Count != _entries.Count) return false;
        foreach (var (type, entry) in _entries)
            if (!other._entries.TryGetValue(type, out var theirs) || !entry.SameAs(theirs)) return false;
        return true;
    }

    public override bool Equals(object? obj) => obj is ElementStyles other && Equals(other);

    public override int GetHashCode()
    {
        var hash = _entries.Count;
        foreach (var type in _entries.Keys) hash ^= type.GetHashCode();
        return hash;
    }

    private const string ExactTypeRule = "A style applies to its exact element type only: pass a style (and Disabled variant) of the concrete element type, e.g. Add(Label(\"\")...).";

    private static Type ExactType<TElement>()
    {
        var type = typeof(TElement);
        if (type.IsAbstract)
            throw new ArgumentException($"{type.Name} is abstract. {ExactTypeRule}", nameof(TElement));
        return type;
    }

    private static ArgumentException Mismatch(Type declared, Type actual, string parameter) =>
        new($"The {parameter} is a {actual.Name}, not a {declared.Name}. {ExactTypeRule}", parameter);
}

/// <summary>One type's style and Disabled variant, with the descriptors each sets (literal or binding).</summary>
internal sealed class StyleEntry
{
    public StyleEntry(Type type, ViewElement style, ViewElement? disabled)
    {
        _type = type;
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
            LookReports.Once($"VariantIsEnabled:{type.FullName}", "ElementStyles",
                $"The Disabled variant of the {type.Name} style sets IsEnabled; it is ignored (a Disabled variant applies while the element is disabled, so it can't change that).");
        }
        DisabledSetters = variant;
        DisabledValues = ValuesOf(disabled, variant);
        DecidesBackend |= variant.Any(static p => p.DecidesBackend);
    }

    private readonly Type _type;

    /// <summary>Whether <paramref name="other"/> is for the same type with equal style and variant records.</summary>
    public bool SameAs(StyleEntry other) =>
        ReferenceEquals(this, other) || (_type == other._type && Style.Equals(other.Style) && Equals(Disabled, other.Disabled));

    /// <summary>Whether the style or its variant sets a property the direct registry's backend checks read.</summary>
    public bool DecidesBackend { get; }

    public ViewElement Style { get; }
    public ViewElement? Disabled { get; }
    public LookProperty[] Setters { get; }
    public LookProperty[] DisabledSetters { get; } = [];

    /// <summary>
    /// Each setter's value per theme, boxed once when the entry is made, and whether it is a binding (so the host is
    /// themed): a projection reads them without allocating (spec 905 §2.14 premise 6 (ii)).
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
/// A <c>WithStyles</c> scope's state (spec 905 §2.7 rules 2–5): its entries resolved over the enclosing scope's, the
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
        foreach (var type in resolved.Keys.ToArray())
        {
            // An entry equal to the one before is kept, so its members' projections are reused.
            if (Resolved.TryGetValue(type, out var before) && before.SameAs(resolved[type])) resolved[type] = before;
            else changed.Add(type);
        }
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
