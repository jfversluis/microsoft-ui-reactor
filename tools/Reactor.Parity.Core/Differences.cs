namespace Microsoft.UI.Reactor.Parity;

/// <summary>An approved difference, mask or coverage record (spec 909 PO10, PX5): scoped to an oracle, ids and platforms.</summary>
public sealed record DifferenceEntry(string Name, Oracle Oracle, IReadOnlySet<string> Ids, IReadOnlySet<string> Platforms, string? ApprovedBy, DateOnly? ApprovedOn, string Reason);

public static class DifferenceRegistry
{
    public sealed record Result(IReadOnlyList<Difference> Remaining, IReadOnlyList<string> Used, IReadOnlyList<string> Stale, IReadOnlyList<string> Rejected)
    {
        /// <summary>Rev 3.5: where each entry applied — the entry and the element (with its field) it excused; the caller
        /// adds the flow and checkpoint, and the report lists them under the exception (§11).</summary>
        public IReadOnlyList<(string Entry, string Element)> Applied { get; init; } = [];
    }

    /// <summary>An entry covers exactly its oracle, ids and platform; an entry without an approval is rejected; an approved
    /// entry that covers nothing in the run is stale (both fail the run).</summary>
    public static Result Apply(IReadOnlyList<Difference> diffs, string platform, IReadOnlyList<DifferenceEntry> entries)
    {
        var rejected = entries.Where(e => string.IsNullOrWhiteSpace(e.ApprovedBy) || e.ApprovedOn is null).Select(e => e.Name).ToList();
        var valid = entries.Where(e => !rejected.Contains(e.Name) && e.Platforms.Contains(platform)).ToList();
        var used = new HashSet<string>(StringComparer.Ordinal);
        var remaining = new List<Difference>();
        var applied = new List<(string, string)>();
        foreach (var d in diffs)
        {
            var e = valid.FirstOrDefault(e => e.Oracle == d.Oracle && e.Ids.Contains(d.Subject));
            if (e is null) remaining.Add(d); else { used.Add(e.Name); applied.Add((e.Name, $"{d.Subject}.{d.Field}")); }
        }
        var stale = valid.Where(e => !used.Contains(e.Name)).Select(e => e.Name).ToList();
        return new(remaining, used.Order(StringComparer.Ordinal).ToList(), stale, rejected) { Applied = applied };
    }
}
