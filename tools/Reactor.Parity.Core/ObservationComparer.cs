using System.Text;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>The exact oracles (spec 909 PO2–PO9): text, state, navigation, role, range, accessibility and focus, over the
/// page's manifest ids only (PI1). Two NotObserved values are a coverage gap, never a match; observed in one app and not
/// the other is a harness error; present versus absent is a value difference (Y6).</summary>
public static class ObservationComparer
{
    public sealed record Result(IReadOnlyList<Difference> Differences, IReadOnlyList<CoverageGap> Coverage)
    {
        public bool Passed(Oracle oracle) => !Differences.Any(d => d.Oracle == oracle);
    }

    public static Result Compare(Observation original, Observation port, IReadOnlyCollection<string> manifestIds, ISet<Oracle>? enabled = null)
    {
        enabled ??= Enum.GetValues<Oracle>().ToHashSet();
        var diffs = new List<Difference>();
        var gaps = new List<CoverageGap>();
        void Add(Difference d) { if (enabled.Contains(d.Oracle)) diffs.Add(d); }

        foreach (var id in manifestIds.Order(StringComparer.Ordinal))
        {
            if (original.Ambiguous.Contains(id) || port.Ambiguous.Contains(id))
            {
                Add(new(Oracle.Text, id, "id", Flag(original.Ambiguous.Contains(id)), Flag(port.Ambiguous.Contains(id)), "ambiguous-id"));
                continue;
            }
            var o = original.Elements.GetValueOrDefault(id);
            var p = port.Elements.GetValueOrDefault(id);
            if (o is null && p is null) continue; // not on this checkpoint in either app (the page's own manifest may differ)
            if (o is null || p is null)
            {
                Add(new(Oracle.Text, id, "id", o is null ? null : "present", p is null ? null : "present", o is null ? "extra-id" : "missing-id"));
                continue;
            }
            if (o[Field.Role] is { IsObserved: true } or && p[Field.Role] is { IsObserved: true } pr && or.Value != pr.Value)
            {
                // Different roles observe different fields: the role is the difference, the rest isn't comparable.
                Add(new(Oracle.Role, id, nameof(Field.Role), or.Value, pr.Value, "value"));
                continue;
            }
            foreach (var field in Enum.GetValues<Field>())
                CompareField(Fields.OracleOf(field), id, field.ToString(), o[field], p[field], Add, gaps);
        }

        foreach (var ((name, ov), (_, pv)) in original.Nav.Parts().Zip(port.Nav.Parts()))
            CompareField(Oracle.Navigation, "<navigation>", name, ov, pv, Add, gaps);
        CompareField(Oracle.Focus, "<focus>", "focused", original.FocusedId, port.FocusedId, Add, gaps);
        return new(diffs, gaps);
    }

    static void CompareField(Oracle oracle, string subject, string field, FieldValue o, FieldValue p, Action<Difference> add, List<CoverageGap> gaps)
    {
        if (!o.IsObserved && !p.IsObserved) { gaps.Add(new(subject, field)); return; }
        if (o.IsObserved != p.IsObserved) { add(new(oracle, subject, field, o.ToString(), p.ToString(), "harness-error")); return; }
        if (!string.Equals(Nfc(o.Value), Nfc(p.Value), StringComparison.Ordinal)) add(new(oracle, subject, field, o.Value, p.Value, "value"));
    }

    static string? Nfc(string? s) => s?.Normalize(NormalizationForm.FormC);

    static string? Flag(bool b) => b ? "ambiguous" : null;
}
