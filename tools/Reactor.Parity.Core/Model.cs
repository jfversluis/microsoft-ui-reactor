namespace Microsoft.UI.Reactor.Parity;

public enum PlatformKind { Ios, Android, MacCatalyst, Windows }

/// <summary>The compared fields of an element (spec 909 PO1–PO9) and the oracle each belongs to.</summary>
public enum Field { Text, Value, Enabled, Checked, Selected, Visible, Range, Role, A11yLabel, A11yHint, Heading }

public enum Oracle { Text, State, Navigation, Role, Range, Accessibility, Focus, Pixels }

public static class Fields
{
    public static Oracle OracleOf(Field f) => f switch
    {
        Field.Text or Field.Value => Oracle.Text,
        Field.Enabled or Field.Checked or Field.Selected or Field.Visible => Oracle.State,
        Field.Range => Oracle.Range,
        Field.Role => Oracle.Role,
        _ => Oracle.Accessibility,
    };
}

/// <summary>One manifest element at a checkpoint: each field a value or NotObserved (PO1).</summary>
public sealed record ElementRecord(string Id, IReadOnlyDictionary<Field, FieldValue> Values)
{
    public FieldValue this[Field f] => Values.TryGetValue(f, out var v) ? v : FieldValue.NotObserved;
}

/// <summary>PO4's navigation signature; each field may be NotObserved until V-10 settles it.</summary>
public sealed record NavSignature(FieldValue Pages, FieldValue Title, FieldValue Back, FieldValue Tab, FieldValue Modal)
{
    public static readonly NavSignature Unobserved = new(FieldValue.NotObserved, FieldValue.NotObserved, FieldValue.NotObserved, FieldValue.NotObserved, FieldValue.NotObserved);

    /// <summary>The tab bar's item ids (rev 3.0, S1), apart from the current content page.</summary>
    public FieldValue Tabs { get; init; } = FieldValue.NotObserved;

    public IEnumerable<(string Name, FieldValue Value)> Parts()
    {
        yield return ("pages", Pages); yield return ("tabs", Tabs); yield return ("title", Title); yield return ("back", Back);
        yield return ("tab", Tab); yield return ("modal", Modal);
    }
}

/// <summary>An observation at a checkpoint (PO1): the manifest elements present, the navigation signature and the
/// focused manifest id. Duplicates found while building it are kept in <see cref="Ambiguous"/> (PI3).</summary>
public sealed record Observation(
    string Checkpoint,
    NavSignature Nav,
    FieldValue FocusedId,
    IReadOnlyDictionary<string, ElementRecord> Elements,
    IReadOnlyCollection<string> Ambiguous);

/// <summary>A difference one oracle found. <see cref="Kind"/>: value, missing-id, extra-id, ambiguous-id, harness-error.</summary>
public sealed record Difference(Oracle Oracle, string Subject, string Field, string? Original, string? Port, string Kind);

/// <summary>A field neither app could observe (reported in the coverage section, never a pass; principle 6).</summary>
public sealed record CoverageGap(string Subject, string Field);
