using System.Collections;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// A value per app theme, written by the renderer and rewritten at a theme change, without rendering (spec 905 §2.4).
/// MAUI's vocabulary (its <c>AppThemeBinding</c>); WinUI's <c>ThemeRef</c> is a resource key, a different abstraction.
/// </summary>
public readonly record struct AppThemeValue<T>(T Light, T Dark) : IAppThemeValue
{
    /// <summary>Dark for <see cref="AppTheme.Dark"/>, Light otherwise (MAUI's AppThemeBinding rule).</summary>
    public T For(AppTheme theme) => theme == AppTheme.Dark ? Dark : Light;

    object? IAppThemeValue.For(AppTheme theme) => For(theme);
}

/// <summary>Creates <see cref="AppThemeValue{T}"/>s.</summary>
public static class AppThemeValue
{
    public static AppThemeValue<T> Of<T>(T light, T dark) => new(light, dark);
}

/// <summary>The resolution of a boxed <see cref="AppThemeValue{T}"/>.</summary>
internal interface IAppThemeValue
{
    object? For(AppTheme theme);
}

/// <summary>
/// An element's theme bindings, keyed by descriptor (spec 905 §2.5): one binding per property, compared by descriptor
/// and value, so two renders that bind the same values are equal. Immutable; <see cref="With"/> returns a copy.
/// </summary>
internal sealed class LookBindings : IReadOnlyDictionary<LookProperty, object>, IEquatable<LookBindings>
{
    private readonly KeyValuePair<LookProperty, object>[] _entries;

    // Each binding's two values, boxed once here (the element is built outside a render), so a projection that reads
    // a value-type binding allocates nothing (spec 905 §2.14 premise 6 (ii)).
    private readonly (object? Light, object? Dark)[] _values;

    private LookBindings(KeyValuePair<LookProperty, object>[] entries)
    {
        _entries = entries;
        _values = new (object?, object?)[entries.Length];
        for (var i = 0; i < entries.Length; i++)
        {
            var value = (IAppThemeValue)entries[i].Value;
            _values[i] = (value.For(AppTheme.Light), value.For(AppTheme.Dark));
            DecidesBackend |= entries[i].Key.DecidesBackend;
        }
    }

    /// <summary>Whether a binding is of a property the direct registry's backend checks read.</summary>
    internal bool DecidesBackend { get; }

    internal LookProperty KeyAt(int index) => _entries[index].Key;

    /// <summary>The binding at <paramref name="index"/> resolved for <paramref name="theme"/>, boxed once.</summary>
    internal object? ValueAt(int index, AppTheme theme) => theme == AppTheme.Dark ? _values[index].Dark : _values[index].Light;

    internal int IndexOf(LookProperty property)
    {
        for (var i = 0; i < _entries.Length; i++)
            if (ReferenceEquals(_entries[i].Key, property)) return i;
        return -1;
    }

    /// <summary>Binds <paramref name="property"/>, replacing an earlier binding of it.</summary>
    public static LookBindings With(IReadOnlyDictionary<LookProperty, object>? bindings, LookProperty property, object value)
    {
        var existing = (bindings as LookBindings)?._entries ?? [];
        var index = Array.FindIndex(existing, e => ReferenceEquals(e.Key, property));
        var entries = index < 0 ? [.. existing, new(property, value)] : (KeyValuePair<LookProperty, object>[])existing.Clone();
        if (index >= 0) entries[index] = new(property, value);
        return new LookBindings(entries);
    }

    public object this[LookProperty key] => TryGetValue(key, out var value) ? value : throw new KeyNotFoundException(key.Name);
    public IEnumerable<LookProperty> Keys => _entries.Select(static e => e.Key);
    public IEnumerable<object> Values => _entries.Select(static e => e.Value);
    public int Count => _entries.Length;

    public bool ContainsKey(LookProperty key) => TryGetValue(key, out _);

    public bool TryGetValue(LookProperty key, out object value)
    {
        foreach (var entry in _entries)
        {
            if (!ReferenceEquals(entry.Key, key)) continue;
            value = entry.Value;
            return true;
        }
        value = null!;
        return false;
    }

    public IEnumerator<KeyValuePair<LookProperty, object>> GetEnumerator() => ((IEnumerable<KeyValuePair<LookProperty, object>>)_entries).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool Equals(LookBindings? other)
    {
        if (other is null || other._entries.Length != _entries.Length) return false;
        foreach (var entry in _entries)
            if (!other.TryGetValue(entry.Key, out var value) || !Equals(entry.Value, value)) return false;
        return true;
    }

    public override bool Equals(object? obj) => obj is LookBindings other && Equals(other);

    public override int GetHashCode()
    {
        var hash = 0;
        foreach (var entry in _entries) hash ^= HashCode.Combine(entry.Key, entry.Value);
        return hash;
    }
}
