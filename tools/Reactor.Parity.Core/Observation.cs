namespace Microsoft.UI.Reactor.Parity;

/// <summary>A field's value in an observation (spec 909 PO1): a normalized value, or <see cref="NotObserved"/> where the
/// platform can't read that field for that role. Two NotObserved values never compare equal (principle 6, PO3).</summary>
public readonly record struct FieldValue
{
    public string? Value { get; }
    public bool IsObserved { get; }

    FieldValue(string? value, bool observed) { Value = value; IsObserved = observed; }

    public static FieldValue Of(string? value) => new(value, true);
    public static readonly FieldValue NotObserved = new(null, false);

    public override string ToString() => IsObserved ? Value ?? "<absent>" : "<not observed>";
}
