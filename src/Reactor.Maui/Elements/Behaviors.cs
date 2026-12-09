using MauiBehavior = Microsoft.Maui.Controls.Behavior;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// One <c>.Behavior(...)</c> declaration (spec 907 §4.1): how to create the behavior, how to write the element's values to it,
/// and its identity. Reactor adds a behavior once per native view and keeps it while a declaration with its identity stays
/// (BH1).
/// </summary>
internal abstract class BehaviorDeclaration : IEquatable<BehaviorDeclaration>
{
    private protected BehaviorDeclaration(string? key) => Key = key;

    /// <summary>The identity the app gave; without one, the type and its occurrence among the element's unkeyed ones.</summary>
    public string? Key { get; }

    public abstract Type BehaviorType { get; }

    public abstract MauiBehavior Create();

    public abstract void Update(MauiBehavior behavior);

    public abstract bool Equals(BehaviorDeclaration? other);

    public override bool Equals(object? obj) => obj is BehaviorDeclaration other && Equals(other);

    public abstract override int GetHashCode();
}

internal sealed class BehaviorDeclaration<TBehavior>(Func<TBehavior> create, Action<TBehavior>? update, string? key)
    : BehaviorDeclaration(key) where TBehavior : MauiBehavior
{
    private readonly Func<TBehavior> _create = create;
    private readonly Action<TBehavior>? _update = update;

    public override Type BehaviorType => typeof(TBehavior);

    public override MauiBehavior Create() =>
        _create() ?? throw new InvalidOperationException($"A .Behavior factory for {typeof(TBehavior).Name} returned null.");

    public override void Update(MauiBehavior behavior) => _update?.Invoke((TBehavior)behavior);

    // Delegates compare by target and method (spec 907 §2.2.1, N1's equal re-render), so a declaration built from the same
    // closures is equal. Equality only decides whether the element changed; an update runs on every render that reaches it.
    public override bool Equals(BehaviorDeclaration? other) =>
        other is BehaviorDeclaration<TBehavior> o && Key == o.Key && Equals(_create, o._create) && Equals(_update, o._update);

    public override int GetHashCode() => HashCode.Combine(typeof(TBehavior), Key, _create, _update);
}

/// <summary>An element's behavior declarations, in order, compared by value.</summary>
internal sealed class DeclaredBehaviors : IEquatable<DeclaredBehaviors>
{
    private DeclaredBehaviors(BehaviorDeclaration[] items) => Items = items;

    public BehaviorDeclaration[] Items { get; }

    /// <summary><paramref name="existing"/> with <paramref name="added"/> after its declarations; a repeated key is an error.</summary>
    public static DeclaredBehaviors Add(DeclaredBehaviors? existing, BehaviorDeclaration added)
    {
        var items = existing?.Items ?? [];
        if (added.Key is { } key)
            foreach (var item in items)
                if (item.Key == key && item.BehaviorType == added.BehaviorType)
                    throw new ArgumentException($"The element already declares a {added.BehaviorType.Name} behavior with the key '{key}'.", nameof(added));
        var next = new BehaviorDeclaration[items.Length + 1];
        items.CopyTo(next, 0);
        next[^1] = added;
        return new DeclaredBehaviors(next);
    }

    public bool Equals(DeclaredBehaviors? other) =>
        other is not null && (ReferenceEquals(this, other) || Items.AsSpan().SequenceEqual(other.Items));

    public override bool Equals(object? obj) => obj is DeclaredBehaviors other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var item in Items) hash.Add(item);
        return hash.ToHashCode();
    }
}

public static partial class ViewElementExtensions
{
    /// <summary>
    /// Attaches a MAUI behavior to the element's view (spec 907 §4.1): <paramref name="create"/> runs once per native view
    /// (BH1), <paramref name="update"/> at mount and on every render that reaches the element, in place (BH5, XH4's rule). The behavior is detached when the
    /// view leaves Reactor, before its release (BH3), and behaviors the app added itself are never touched (BH2). Without a
    /// <paramref name="key"/>, a behavior's identity is its type and its place among the element's unkeyed behaviors of that
    /// type, so key behaviors whose position changes. Makes the element a Controls view (BH6).
    /// </summary>
    public static T Behavior<T, TBehavior>(this T element, Func<TBehavior> create, Action<TBehavior>? update = null, string? key = null)
        where T : ViewElement where TBehavior : MauiBehavior
    {
        ArgumentNullException.ThrowIfNull(create);
        return Modify(element, m => m with { Behaviors = DeclaredBehaviors.Add(m.Behaviors, new BehaviorDeclaration<TBehavior>(create, update, key)) });
    }

    /// <summary>
    /// Attaches a MAUI behavior to the page (spec 907 §4.1; a page behavior such as the toolkit's <c>StatusBarBehavior</c>),
    /// with the rules of the view form: created once per page, updated at mount and on every render that reaches the element, detached at unmount.
    /// </summary>
    public static PageElement Behavior<TBehavior>(this PageElement page, Func<TBehavior> create, Action<TBehavior>? update = null, string? key = null)
        where TBehavior : MauiBehavior
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(create);
        return page with { Behaviors = DeclaredBehaviors.Add(page.Behaviors, new BehaviorDeclaration<TBehavior>(create, update, key)) };
    }
}
