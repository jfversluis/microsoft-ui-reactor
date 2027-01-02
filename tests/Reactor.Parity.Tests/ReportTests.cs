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

    [Fact] // rev 3.1 (H2): a diagnostic capture (after a validated navigation divergence) is evidence for navigation only;
           // a no-op mutant whose flow failed on an action has no capture and stays Inconclusive, never Caught; an
           // unsettled capture is never evidence (H5). Mutants: diagnostic captures counted for every oracle.
    public void DiagnosticAndUnsettledCapturesAreNotReachedCheckpoints()
    {
        var diag = Cp(Oracle.Text, false) with { Reached = false };
        Assert.False(diag.Passed);
        Assert.Equal(ControlOutcome.Inconclusive, ControlVerdict.Judge(R([diag]), Oracle.Text).Outcome);
        var nav = new CheckpointReport("fixture", "ios", "nav", "level1", [new(Oracle.Navigation, false, [new(Oracle.Navigation, "<navigation>", "pages", "a", "b", "value")])], null) { Reached = false };
        Assert.Equal(ControlOutcome.Caught, ControlVerdict.Judge(R([nav]), Oracle.Navigation).Outcome);
        var noop = R([]) with { FlowFailures = [new FlowFailure("fixture", "ios", "nav", "port", "port-error", "NoSuchElementException: missing id 'fx_push'")] };
        Assert.Equal(ControlOutcome.Inconclusive, ControlVerdict.Judge(noop, Oracle.Navigation).Outcome);
        var unsettled = Cp(Oracle.State, false) with { Unsettled = true };
        Assert.False(unsettled.Passed);
        Assert.Equal(ControlOutcome.Inconclusive, ControlVerdict.Judge(R([unsettled]), Oracle.State).Outcome);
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

    [Fact] // rev 3.1 (H1): every expected checkpoint present and passing, yet a step failed (or the flow failed after its
           // last checkpoint, or a cell is Failed) -> the merge and the gate fail. Mutants: flow failures ignored; Failed
           // cells ignored.
    public void AFlowFailureFailsTheMergeAndTheGate()
    {
        var ok = Leg("calc", "Windows", Cp("calc", "Windows", "f", "one", true));
        Assert.Empty(GateChecks.Failures(ok, []));
        var stepFailed = ok with { FlowFailures = [new FlowFailure("calc", "Windows", "f", "port", "port-error", "NoSuchElementException: missing id 'calc_7'")] };
        Assert.NotEmpty(GateChecks.Failures(stepFailed, []));
        var afterLast = ok with { FlowFailures = [new FlowFailure("calc", "Windows", "f", "port", "port-error", "a step after the last checkpoint")] };
        Assert.NotEmpty(GateChecks.Failures(ReportMerge.Merge([new(afterLast, global::System.IO.Path.GetFullPath("leg"))], global::System.IO.Path.GetFullPath("out"), "c", null), []));
        var failedCell = ok with { Matrix = [new MatrixCell("calc", "Windows", CellStatus.Failed)] };
        Assert.NotEmpty(GateChecks.Failures(failedCell, []));
        // only the expected apps are gated
        Assert.Empty(GateChecks.Failures(stepFailed, [], new HashSet<string> { "fixture" }));
    }

    [Fact] // H5: a skipped step fails unless the inventory names it (app, platform, flow, step)
    public void ASkippedStepFailsUnlessInventoried()
    {
        var r = Leg("fixture", "MacCatalyst", Cp("fixture", "MacCatalyst", "f", "one", true)) with
        {
            FlowFailures = [new FlowFailure("fixture", "MacCatalyst", "theme", "original", "skipped-step", "3:SetTheme")],
        };
        Assert.NotEmpty(GateChecks.Failures(r, []));
        Assert.Empty(GateChecks.Failures(r, [new GateChecks.SkipEntry("fixture", "macCatalyst", "theme", "SetTheme", "Mac2 can't switch the appearance", "owner")]));
        Assert.NotEmpty(GateChecks.Failures(r, [new GateChecks.SkipEntry("fixture", "macCatalyst", "theme", "Resize", "other", "owner")]));
    }

    [Fact] // H4: the gate wants every applicable control of every expected app × platform exactly once, as required
    public void TheGateWantsTheExactControlSet()
    {
        var mutants = GateChecks.LoadMutants("""
            [{"name":"NC-a","oracle":"text"},{"name":"NC-win","oracle":"pixels","platforms":["windows"]},
             {"name":"NC-hint","oracle":"accessibility","uncovered":["ios"]},{"name":"NC-noop","oracle":"navigation","expect":"Inconclusive"}]
            """);
        ControlRow Row(string name, string outcome, string required) => new("fx", "Ios", name, "x", outcome, "") { Required = required };
        var expected = new[] { new GateChecks.ExpectedControls("fx", "Ios", mutants) };
        var exact = new[] { Row("NC-a", "Caught", "Caught"), Row("NC-hint", "Uncovered", "Uncovered"), Row("NC-noop", "Inconclusive", "Inconclusive") };
        Assert.Empty(GateChecks.Controls(expected, exact));
        Assert.Contains(GateChecks.Controls(expected, exact[..2]), p => p.Contains("NC-noop: missing"));
        Assert.Contains(GateChecks.Controls(expected, [.. exact, exact[0]]), p => p.Contains("2 results"));
        Assert.Contains(GateChecks.Controls(expected, [Row("NC-a", "Survived", "Caught"), exact[1], exact[2]]), p => p.Contains("must be Caught"));
        Assert.Contains(GateChecks.Controls(expected, [exact[0], Row("NC-hint", "StaleUncovered", "Uncovered"), exact[2]]), p => p.Contains("must be Uncovered"));
        Assert.Contains(GateChecks.Controls(expected, []), p => p.Contains("none ran"));
        Assert.Contains(GateChecks.Controls(expected, [.. exact, Row("NC-win", "Caught", "Caught")]), p => p.Contains("not declared"));
        Assert.Equal("Uncovered", GateChecks.Outcome(ControlOutcome.Survived, "Uncovered"));
        Assert.Equal("StaleUncovered", GateChecks.Outcome(ControlOutcome.Caught, "Uncovered"));
    }

    [Fact] // H6: gate evidence is built in Release (either app); a leg without the field fails too
    public void GateEvidenceIsRelease()
    {
        IReadOnlyDictionary<string, string> E(string c, string pc) => new Dictionary<string, string> { ["configuration"] = c, ["portConfiguration"] = pc };
        Assert.Empty(GateChecks.Configurations([("a", E("Release", "Release"))]));
        Assert.NotEmpty(GateChecks.Configurations([("a", E("Debug", "Debug"))]));
        Assert.NotEmpty(GateChecks.Configurations([("a", E("Release", "Debug"))]));
        Assert.NotEmpty(GateChecks.Configurations([("a", new Dictionary<string, string>())]));
        Assert.Equal("Release", GateChecks.ConfigurationOf("/x/bin/Release/net11.0-android/app-Signed.apk"));
        Assert.Equal("Debug", GateChecks.ConfigurationOf("/x/bin/Debug/net11.0-ios/iossimulator-arm64/Parity Fixture.app"));
        Assert.Equal("Release", GateChecks.ConfigurationOf("/x/bin/x64/Release/net11.0-windows10.0.19041.0/win-x64/ParityFixture.exe"));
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

    [Fact] // rev 3.4: a platform-scoped flow (the theme flow) is expected, and run, only on its platforms; elsewhere it's coverage
    public void PlatformScopedFlowsAreExpectedOnlyOnTheirPlatforms()
    {
        var flows = new[]
        {
            new DiscoveredFlow("a", false, f => f.Launch().Checkpoint("c").Build()),
            new DiscoveredFlow("theme", false, f => f.Launch().SetTheme(Theme.Dark).Checkpoint("dark").Build()) { Platforms = ["Android", "Ios"] },
        };
        Assert.Equal(["a/c", "theme/dark"], ReportMerge.Expected("app", PlatformKind.Android, flows).Select(k => $"{k.Flow}/{k.Checkpoint}"));
        Assert.Equal(["a/c"], ReportMerge.Expected("app", PlatformKind.Windows, flows).Select(k => $"{k.Flow}/{k.Checkpoint}"));
        Assert.Equal(["theme"], FlowDiscovery.NotRunOn(flows, null, "MacCatalyst").Select(f => f.Name));
        Assert.Empty(FlowDiscovery.NotRunOn(flows, null, "ios"));

        // rev 3.5: a flow not run on a platform fails like a skipped step unless the inventory names it with an approver
        var skipped = FlowDiscovery.SkippedFlow("fixture", "Windows", flows[1]);
        var approved = new GateChecks.SkipEntry("fixture", "Windows", "theme", "Flow", "theme not controlled", "owner");
        var report = new Report(new("s", null, DateTimeOffset.UtcNow, "p", null, new Dictionary<string, string>(), new Dictionary<string, string>()),
            [], [], [], [], []) { FlowFailures = [skipped] };
        Assert.NotEmpty(GateChecks.Failures(report, []));
        Assert.NotEmpty(GateChecks.Failures(report, [approved with { ApprovedBy = null }]));
        Assert.NotEmpty(GateChecks.Failures(report, [approved with { Platform = "MacCatalyst" }]));
        Assert.Empty(GateChecks.Failures(report, [approved]));
    }
}
