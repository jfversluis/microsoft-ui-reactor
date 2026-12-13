namespace Microsoft.UI.Reactor.Parity;

public sealed record CheckpointKey(string App, string Platform, string Flow, string Checkpoint);

/// <summary>Gate mode's fail-closed rules (spec 909 §9.3): every expected app × platform × flow × checkpoint exactly once,
/// no skip outside the inventory, the verdict and the exit code agreeing.</summary>
public static class GateVerdict
{
    public sealed record Result(bool Passed, IReadOnlyList<string> Problems);

    public static Result Check(IReadOnlyCollection<CheckpointKey> expected, IReadOnlyList<(CheckpointKey Key, bool Passed, bool Skipped)> results,
        IReadOnlySet<CheckpointKey> skipInventory, int exitCode)
    {
        var problems = new List<string>();
        var seen = results.GroupBy(r => r.Key).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var k in expected)
        {
            if (!seen.TryGetValue(k, out var rs)) problems.Add($"missing: {k}");
            else if (rs.Count > 1) problems.Add($"duplicate: {k}");
        }
        foreach (var k in seen.Keys.Where(k => !expected.Contains(k))) problems.Add($"unexpected: {k}");
        foreach (var r in results.Where(r => r.Skipped && !skipInventory.Contains(r.Key))) problems.Add($"skip not inventoried: {r.Key}");
        foreach (var r in results.Where(r => !r.Passed && !r.Skipped)) problems.Add($"failed: {r.Key}");
        var passed = problems.Count == 0;
        if (passed != (exitCode == 0)) problems.Add($"exit code {exitCode} disagrees with the verdict");
        return new(problems.Count == 0, problems);
    }
}
