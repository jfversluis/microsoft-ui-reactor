namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 §11: the report round-trips through report.json, and the HTML/TAP show failures with both values; the diff
// image marks exactly the pixels the comparator counted.
public class ReportTests
{
    static Report Sample(bool pixelsPass) => new(
        new("abc123", "49170250402", new DateTimeOffset(2026, 12, 13, 23, 0, 0, TimeSpan.Zero), "prof", "cal-1",
            new Dictionary<string, string> { ["calculator/original"] = "com.x 1.0" }, new Dictionary<string, string> { ["appium"] = "4.0.2" }),
        [new("calculator", "ios", CellStatus.Failed)],
        [new("ios", "calc_c", CoverageKind.NotObserved, "F12 hint")],
        [new("calculator", "ios", "arith", "after-7", [new(Oracle.Text, false, [new(Oracle.Text, "calc_display", "Text", "7", "<script>8", "value")]), new(Oracle.State, true, [])],
            new("o.png", "p.png", "d.png", new(false, 3, 100, 2, 0.5, 40), new(8, 1, 4, 1), new(pixelsPass, !pixelsPass, false, false, false)))],
        [new("c-label", "difference", "calc_c ios", "owner", false)],
        [new("ios/arith", "wda-startup-timeout", 1, "ledger/2026-12-13/1.json")]);

    [Fact] // mutants: a checkpoint passing with a failed oracle; values not escaped; schema missing
    public void ReportRoundTripsAndShowsFailures()
    {
        var dir = global::System.IO.Path.Combine(AppContext.BaseDirectory, "report-test");
        ReportWriter.Write(Sample(pixelsPass: true), dir);
        var back = ReportWriter.Read(global::System.IO.Path.Combine(dir, "report.json"));
        Assert.Equal("parity-report/1", back.Schema);
        Assert.False(back.Checkpoints[0].Passed);
        Assert.Equal("<script>8", back.Checkpoints[0].Oracles[0].Differences[0].Port);
        var html = global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(dir, "report.html"));
        Assert.Contains("&lt;script&gt;8", html);
        Assert.DoesNotContain("<script>8", html);
        var tap = ReportWriter.Tap(back);
        Assert.Contains("not ok 1 - calculator ios arith/after-7", tap);
        Assert.Contains("calc_display.Text: 7 | <script>8", tap);
    }

    [Fact] // a checkpoint with every oracle passing still fails on pixels
    public void PixelsAloneFailACheckpoint()
    {
        var r = Sample(pixelsPass: false) with { Checkpoints = [Sample(false).Checkpoints[0] with { Oracles = [new(Oracle.Text, true, [])] }] };
        Assert.False(r.Checkpoints[0].Passed);
        Assert.Contains("# pixels:", ReportWriter.Tap(r));
    }

    [Fact] // mutant: the diff image computed separately from the comparator (red pixels disagree with the count)
    public void DiffImageMarksExactlyTheCountedPixels()
    {
        var a = RgbaImage.Solid(20, 10, 200, 200, 200);
        var b = a.Clone();
        b.Set(3, 3, 0, 0, 0); b.Set(15, 5, 200, 200, 210); b.Set(10, 8, 0, 0, 0);
        var masks = new[] { new PixelRect(9, 7, 3, 3) };
        var d = DiffImage.Render(a, b, tol: 16, masks);
        int red = 0;
        for (int i = 0; i < d.Pixels.Length; i += 4) if (d.Pixels[i] == 255 && d.Pixels[i + 1] == 0 && d.Pixels[i + 2] == 0) red++;
        Assert.Equal(PixelDiff.Diff(a, b, 16, masks).DiffPixels, red);
        Assert.Equal(1, red);
    }
}

public class ControlVerdictTests
{
    static Report R(IReadOnlyList<CheckpointReport> cps, string notes = "") => new(
        new("c", null, DateTimeOffset.UnixEpoch, "p", null, new Dictionary<string, string>(), new Dictionary<string, string> { ["notes"] = notes }),
        [], [], cps, [], []);

    static CheckpointReport Cp(Oracle o, bool passed, PixelEvidence? px = null) =>
        new("fixture", "ios", "fields", "initial", [new(o, passed, passed ? [] : [new(o, "fx_switch", "Checked", "0", "1", "value")])], px);

    [Fact] // mutants: any non-zero exit counted as caught; a failure on another oracle counted; pixels ignored
    public void OnlyTheTargetOracleCatches()
    {
        Assert.Equal(ControlOutcome.Caught, ControlVerdict.Judge(R([Cp(Oracle.State, false)]), Oracle.State).Outcome);
        Assert.Equal(ControlOutcome.Survived, ControlVerdict.Judge(R([Cp(Oracle.State, true)]), Oracle.State).Outcome);
        Assert.Equal(ControlOutcome.Survived, ControlVerdict.Judge(R([Cp(Oracle.Text, false)]), Oracle.State).Outcome);
        Assert.Equal(ControlOutcome.Inconclusive, ControlVerdict.Judge(R([Cp(Oracle.State, true)], "nav: port: NoSuchElementException"), Oracle.State).Outcome);
        Assert.Equal(ControlOutcome.Inconclusive, ControlVerdict.Judge(R([]), Oracle.State).Outcome);
        var px = new PixelEvidence("o", "p", "d", new(false, 50, 100, 50, 1, 80), new(0, 0.01, 4, 0.05), new(false, true, true, true, false));
        Assert.Equal(ControlOutcome.Caught, ControlVerdict.Judge(R([Cp(Oracle.Text, true, px)]), Oracle.Pixels).Outcome);
    }
}

public class ReportMergeTests
{
    static CheckpointReport Cp(string app, string platform, string flow, string cp, bool passed) =>
        new(app, platform, flow, cp, [new OracleRow(Oracle.Text, passed, passed ? [] : [new Difference(Oracle.Text, "x", "Text", "a", "b", "value")])],
            new PixelEvidence($"{flow}/original/{cp}.png", $"{flow}/port/{cp}.png", $"{flow}/{cp}.diff.png", new DiffResult(false, 0, 1, 0, 0, 0), new Thresholds(0, 1, 1, 1), new PixelVerdict(true, false, false, false, false)));

    static Report Leg(string app, string platform, params CheckpointReport[] cps) =>
        new(new ReportHeader("c", null, DateTimeOffset.UnixEpoch, "p", null, new Dictionary<string, string>(), new Dictionary<string, string> { ["notes"] = "" }),
            [new MatrixCell(app, platform, cps.All(c => c.Passed) ? CellStatus.Passed : CellStatus.Failed)], [], cps, [], []);

    [Fact] // images rebased onto the merged report; one matrix cell per app × platform, failed if any leg failed
    public void MergeRebasesImagesAndKeepsEveryLeg()
    {
        var root = global::System.IO.Path.GetFullPath("merge-out");
        var a = new ReportMerge.Leg(Leg("calc", "Windows", Cp("calc", "Windows", "f", "one", true)), global::System.IO.Path.Combine(root, "..", "legs", "calc-windows"));
        var b = new ReportMerge.Leg(Leg("calc", "Android", Cp("calc", "Android", "f", "one", false)), global::System.IO.Path.Combine(root, "..", "legs", "calc-android"));
        var m = ReportMerge.Merge([a, b], root, "sha", "1");
        Assert.Equal(2, m.Checkpoints.Count);
        Assert.Equal("../legs/calc-windows/f/original/one.png", m.Checkpoints[0].Pixels!.Original);
        Assert.Equal([CellStatus.Failed, CellStatus.Passed], m.Matrix.OrderBy(c => c.Platform).Select(c => c.Status));
    }

    [Fact] // gate mode: a missing checkpoint, a duplicate and an unexpected one each fail it; the exact set passes.
           // Mutants: expected keys ignored; duplicates allowed.
    public void TheGateWantsExactlyTheExpectedCheckpoints()
    {
        CheckpointKey K(string cp) => new("calc", "Windows", "f", cp);
        var ok = Leg("calc", "Windows", Cp("calc", "Windows", "f", "one", true), Cp("calc", "Windows", "f", "two", true));
        Assert.True(ReportMerge.Gate(ok, [K("one"), K("two")], new HashSet<CheckpointKey>(), 0).Passed);
        Assert.Contains(ReportMerge.Gate(ok, [K("one"), K("two"), K("three")], new HashSet<CheckpointKey>(), 0).Problems, p => p.StartsWith("missing: ", StringComparison.Ordinal));
        var dup = Leg("calc", "Windows", Cp("calc", "Windows", "f", "one", true), Cp("calc", "Windows", "f", "one", true));
        Assert.False(ReportMerge.Gate(dup, [K("one")], new HashSet<CheckpointKey>(), 0).Passed);
        Assert.False(ReportMerge.Gate(ok, [K("one")], new HashSet<CheckpointKey>(), 0).Passed);
        Assert.False(ReportMerge.Gate(ok, [K("one"), K("two")], new HashSet<CheckpointKey>(), 1).Passed); // the exit code disagrees
    }

    [Fact] // S4: every named coverage loss becomes an Uncovered entry per platform; control verdicts ride along.
           // Mutant: losses dropped from the consolidated report.
    public void NamedCoverageLossesAreListed()
    {
        var r = ReportMerge.WithLosses(Leg("calc", "Windows", Cp("calc", "Windows", "f", "one", true)),
            [new CoverageLoss("loss:x", ["ios", "android"], "what", "why", "run 1", "NC-x")],
            [new ControlRow("fixture", "Windows", "NC-x", "pixels", "Uncovered", "")]);
        Assert.Equal(["android", "ios"], r.Coverage.Where(c => c.Subject == "loss:x" && c.Kind == CoverageKind.Uncovered).Select(c => c.Platform).Order());
        Assert.Single(r.Controls);
        Assert.Contains("Negative controls", ReportWriter.Html(r));
    }

    [Fact] // the repository's losses file parses, and every loss names its evidence
    public void TheRepositorysLossesParse()
    {
        var dir = AppContext.BaseDirectory;
        while (!global::System.IO.File.Exists(global::System.IO.Path.Combine(dir, "parity", "coverage-losses.json"))) dir = global::System.IO.Path.GetDirectoryName(dir)!;
        var losses = global::System.Text.Json.JsonSerializer.Deserialize<List<CoverageLoss>>(global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(dir, "parity", "coverage-losses.json")), ReportWriter.Json)!;
        Assert.Contains(losses, l => l.Id == "loss:stepper-interior-value" && l.Platforms.Count == 4);
        Assert.All(losses, l => Assert.False(string.IsNullOrWhiteSpace(l.Evidence)));
    }

    [Fact] // expected checkpoints come from the flows, per idiom, diagnostic flows excluded
    public void ExpectedCheckpointsComeFromTheFlows()
    {
        var flows = new[]
        {
            new DiscoveredFlow("a", false, f => f.Launch().On(Idiom.Phone, p => p.Checkpoint("phone")).On(Idiom.Desktop, d => d.Checkpoint("desk")).Build()),
            new DiscoveredFlow("diag", true, f => f.Launch().Checkpoint("x").Build()),
        };
        Assert.Equal(["a/desk"], ReportMerge.Expected("app", PlatformKind.Windows, flows).Select(k => $"{k.Flow}/{k.Checkpoint}"));
        Assert.Equal(["a/phone"], ReportMerge.Expected("app", PlatformKind.Android, flows).Select(k => $"{k.Flow}/{k.Checkpoint}"));
    }
}
