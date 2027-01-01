namespace Microsoft.UI.Reactor.Parity;

/// <summary>`report` (spec 909 §11, §9 item 3): the per-leg reports (one app × platform each, from CI's jobs) merged into
/// one, image paths rebased onto the merged report's directory; in gate mode, the merged checkpoints checked against
/// the expected app × platform × flow × checkpoint set (<see cref="GateVerdict"/>).</summary>
public static class ReportMerge
{
    public sealed record Leg(Report Report, string Dir);

    /// <summary>S4: every named coverage loss as a coverage entry per platform, so the consolidated report lists them.</summary>
    public static Report WithLosses(Report r, IReadOnlyList<CoverageLoss> losses, IReadOnlyList<ControlRow> controls) => r with
    {
        Coverage = [.. r.Coverage, .. losses.SelectMany(l => l.Platforms.Select(p => new CoverageEntry(p, l.Id, CoverageKind.Uncovered,
            $"{l.What} — {l.Why} (evidence: {l.Evidence}{(l.Control is null ? "" : $"; control: {l.Control}")})")))],
        Controls = [.. r.Controls, .. controls],
    };

    public static Report Merge(IReadOnlyList<Leg> legs, string outDir, string commit, string? workflowRun)
    {
        if (legs.Count == 0) throw new InvalidOperationException("no reports to merge");
        // a Windows leg writes backslashes
        string Rebase(string dir, string rel) => Path.GetRelativePath(outDir, Path.GetFullPath(Path.Combine(dir, rel.Replace('\\', '/')))).Replace('\\', '/');
        var checkpoints = legs.SelectMany(l => l.Report.Checkpoints.Select(c => c.Pixels is null ? c : c with
        {
            Pixels = c.Pixels with { Original = Rebase(l.Dir, c.Pixels.Original), Port = Rebase(l.Dir, c.Pixels.Port), Diff = Rebase(l.Dir, c.Pixels.Diff) },
        })).ToList();
        // One matrix cell per app × platform: failed if any leg's cell failed, else the best status reported.
        var matrix = legs.SelectMany(l => l.Report.Matrix).GroupBy(m => (m.App, m.Platform))
            .Select(g => new MatrixCell(g.Key.App, g.Key.Platform,
                g.Any(m => m.Status == CellStatus.Failed) ? CellStatus.Failed
                : g.Any(m => m.Status == CellStatus.PassedAfterRetry) ? CellStatus.PassedAfterRetry
                : g.Any(m => m.Status == CellStatus.Passed) ? CellStatus.Passed : CellStatus.NotRun))
            .OrderBy(m => m.App, StringComparer.Ordinal).ThenBy(m => m.Platform, StringComparer.Ordinal).ToList();
        var apps = new Dictionary<string, string>(StringComparer.Ordinal);
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var l in legs)
        {
            var leg = string.Join("/", l.Report.Matrix.Select(m => $"{m.App}·{m.Platform}").Distinct());
            foreach (var (k, v) in l.Report.Header.Apps) apps.TryAdd(k, v);
            foreach (var (k, v) in l.Report.Header.Environment) env[$"{leg} {k}"] = v;
        }
        var profiles = legs.Select(l => l.Report.Header.ProfileHash).Distinct().ToList();
        var header = new ReportHeader(commit, workflowRun, DateTimeOffset.UtcNow, string.Join(",", profiles),
            string.Join(",", legs.Select(l => l.Report.Header.CalibrationRun).OfType<string>().Distinct()), apps, env);
        return new Report(header, matrix,
            legs.SelectMany(l => l.Report.Coverage).Distinct().ToList(), checkpoints,
            legs.SelectMany(l => l.Report.Exceptions).Distinct().ToList(),
            legs.SelectMany(l => l.Report.Retries).ToList())
        {
            FlowFailures = legs.SelectMany(l => l.Report.FlowFailures).ToList(),
        };
    }

    /// <summary>Gate mode over a merged report: the expected keys come from the flows (every non-diagnostic flow's
    /// checkpoints, per app and platform), the skips from the inventory, the exit code from the legs' worst.
    /// Only the expected apps are gated: ParityFixture's renderer comparisons (<c>fixture-direct</c>,
    /// <c>fixture-controls</c>) ride along in the merged report without being positive controls.</summary>
    public static GateVerdict.Result Gate(Report merged, IReadOnlyCollection<CheckpointKey> expected, IReadOnlySet<CheckpointKey> skipInventory, int exitCode)
    {
        var apps = expected.Select(k => k.App).ToHashSet(StringComparer.Ordinal);
        return GateVerdict.Check(expected,
            merged.Checkpoints.Where(c => apps.Contains(c.App)).Select(c => (new CheckpointKey(c.App, c.Platform, c.Flow, c.Checkpoint), c.Passed, false)).ToList(),
            skipInventory, exitCode);
    }

    /// <summary>The checkpoints a flow assembly declares for one app on one platform (idiom by platform, PF4).</summary>
    public static IEnumerable<CheckpointKey> Expected(string app, PlatformKind platform, IEnumerable<DiscoveredFlow> flows)
    {
        var idiom = platform is PlatformKind.Windows or PlatformKind.MacCatalyst ? Idiom.Desktop : Idiom.Phone;
        foreach (var f in FlowDiscovery.Select(flows, null, platform.ToString()))
            foreach (var c in f.Build(new FlowBuilder(idiom)).OfType<CheckpointStep>())
                yield return new CheckpointKey(app, platform.ToString(), f.Name, c.Name);
    }
}
