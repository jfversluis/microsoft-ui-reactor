using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>An immutable retry or dismissal record (spec 909 PK5).</summary>
public sealed record LedgerRecord(
    string Run, string Job, int Attempt, string App, string Platform, string Flow, string Step, string Phase,
    string Signature, string Owner, string Kind, string Outcome, DateTimeOffset At);

public static class Ledger
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public static string ToJsonLine(LedgerRecord r) => JsonSerializer.Serialize(r, Json);

    public static LedgerRecord FromJsonLine(string line) =>
        JsonSerializer.Deserialize<LedgerRecord>(line, Json) ?? throw new FormatException("Empty ledger line.");

    /// <summary>Appending never rewrites: the result is the history followed by the new records, which must be newer than
    /// the history's last record (PK5's append-only branch, as a pure function).</summary>
    public static IReadOnlyList<LedgerRecord> Append(IReadOnlyList<LedgerRecord> history, IReadOnlyList<LedgerRecord> records)
    {
        if (history.Count > 0 && records.Any(r => r.At < history[^1].At))
            throw new InvalidOperationException("A ledger append can't predate the history (records are immutable and ordered).");
        return [.. history, .. records];
    }

    /// <summary>PK6: signatures seen at least 3 times in the 30 days before <paramref name="now"/>.</summary>
    public static IReadOnlyList<string> NeedingRootCause(IEnumerable<LedgerRecord> history, DateTimeOffset now) =>
        history.Where(r => r.At > now.AddDays(-30) && r.At <= now)
            .GroupBy(r => r.Signature).Where(g => g.Count() >= 3).Select(g => g.Key).Order(StringComparer.Ordinal).ToList();
}
