namespace Microsoft.UI.Reactor.Parity;

/// <summary>One element's attributes in one snapshot: its source attributes (<c>src:</c>) and its supplementary reads
/// (<c>read:</c>), keyed by id; duplicates of an id keep their document order.</summary>
public sealed class PremiseSnapshot
{
    static readonly HashSet<string> Geometry = new(StringComparer.Ordinal)
    {
        "x", "y", "width", "height", "bounds", "rect", "frame", "RuntimeId", "ProcessId", "index", "hashCode", "window-id",
    };

    public Dictionary<string, List<Dictionary<string, string>>> Elements { get; } = new(StringComparer.Ordinal);

    public static PremiseSnapshot From(PlatformKind platform, string? sourceXml, IReadOnlyDictionary<string, Dictionary<string, string?>>? reads,
        Func<string, bool> isSubject, string appPackage = "")
    {
        var s = new PremiseSnapshot();
        if (sourceXml is not null)
        {
            foreach (var n in SourceParser.Parse(platform, sourceXml, appPackage))
            {
                if (n.Id is null || !isSubject(n.Id)) continue;
                var attrs = n.Attributes.Where(a => !Geometry.Contains(a.Key)).ToDictionary(a => "src:" + a.Key, a => a.Value, StringComparer.Ordinal);
                if (!s.Elements.TryGetValue(n.Id, out var list)) s.Elements[n.Id] = list = [];
                list.Add(attrs);
            }
        }
        if (reads is not null)
        {
            foreach (var (id, r) in reads)
            {
                if (!isSubject(id)) continue;
                if (!s.Elements.TryGetValue(id, out var list)) s.Elements[id] = list = [];
                if (list.Count == 0) list.Add(new Dictionary<string, string>(StringComparer.Ordinal));
                foreach (var (k, v) in r) list[0]["read:" + k] = v ?? "<null>";
            }
        }
        return s;
    }

    public string? Get(string id, string attribute) =>
        Elements.TryGetValue(id, out var l) && l.Count > 0 && l[0].TryGetValue(attribute, out var v) ? v : null;
}

/// <summary>How an attribute behaved across the flip (spec 909 V-2): initial s0, flipped s1, flipped back s2.</summary>
public enum FlipOutcome
{
    /// <summary>s0 ≠ s1 and s2 = s0: the attribute follows the field.</summary>
    Flips,
    /// <summary>s0 ≠ s1 but s2 ≠ s0: it moved, but not with the field (scroll, focus, a side effect).</summary>
    MovesOneWay,
    /// <summary>s0 = s1: it doesn't follow the field.</summary>
    Static,
    /// <summary>The read errored (a value starting with <c>!</c>) or the attribute is missing in a snapshot.</summary>
    Unreadable,
}

public sealed record FlipRow(string Id, string Attribute, FlipOutcome Outcome, string? S0, string? S1, string? S2);

public sealed record VariantDifference(string Snapshot, string Variant, string Id, string Attribute, string? Baseline, string? Other);

public static class PremiseAnalysis
{
    public static bool IsError(string? v) => v is not null && v.StartsWith('!');

    /// <summary>Every attribute of every subject classified across s0 → s1 → s2.</summary>
    public static IReadOnlyList<FlipRow> Flip(PremiseSnapshot s0, PremiseSnapshot s1, PremiseSnapshot s2)
    {
        var rows = new List<FlipRow>();
        foreach (var id in s0.Elements.Keys.Union(s1.Elements.Keys).Order(StringComparer.Ordinal))
        {
            var attrs = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var s in new[] { s0, s1, s2 })
                if (s.Elements.TryGetValue(id, out var l) && l.Count > 0) attrs.UnionWith(l[0].Keys);
            foreach (var a in attrs)
            {
                string? v0 = s0.Get(id, a), v1 = s1.Get(id, a), v2 = s2.Get(id, a);
                var outcome = v0 is null || v1 is null || v2 is null || IsError(v0) || IsError(v1) || IsError(v2) ? FlipOutcome.Unreadable
                    : v0 == v1 ? FlipOutcome.Static
                    : v2 == v0 ? FlipOutcome.Flips
                    : FlipOutcome.MovesOneWay;
                rows.Add(new(id, a, outcome, v0, v1, v2));
            }
        }
        return rows;
    }

    /// <summary>Every attribute where a variant differs from the baseline (Y2: the XAML variant), including an id present
    /// in only one of them and a different number of nodes for an id.</summary>
    public static IReadOnlyList<VariantDifference> Diff(string snapshot, string variant, PremiseSnapshot baseline, PremiseSnapshot other)
    {
        var diffs = new List<VariantDifference>();
        foreach (var id in baseline.Elements.Keys.Union(other.Elements.Keys).Order(StringComparer.Ordinal))
        {
            var a = baseline.Elements.GetValueOrDefault(id);
            var b = other.Elements.GetValueOrDefault(id);
            if (a is null || b is null)
            {
                diffs.Add(new(snapshot, variant, id, "@present", a is null ? "absent" : "present", b is null ? "absent" : "present"));
                continue;
            }
            if (a.Count != b.Count) diffs.Add(new(snapshot, variant, id, "@count", a.Count.ToString(), b.Count.ToString()));
            for (int i = 0; i < Math.Min(a.Count, b.Count); i++)
                foreach (var k in a[i].Keys.Union(b[i].Keys).Order(StringComparer.Ordinal))
                {
                    var va = a[i].GetValueOrDefault(k);
                    var vb = b[i].GetValueOrDefault(k);
                    if (va != vb) diffs.Add(new(snapshot, variant, id, k, va, vb));
                }
        }
        return diffs;
    }
}
