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
