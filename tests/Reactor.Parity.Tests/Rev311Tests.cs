namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 rev 3.11: the verdict after teardown, the launch-mismatch control, Android's content area.
public class RunVerdictTests
{
    sealed class Zone : IZoneDevice
    {
        public string Z = "America/New_York";
        public bool Sticks = true;
        public string ZoneFor(int o) => ClockFixture.IanaZone(o);
        public string Current() => Z;
        public void Set(string z) { if (Sticks || z != "America/New_York") Z = z; }
    }

    static (CellStatus, int, List<FlowFailure>) Finish(Zone dev)
    {
        var clock = new ClockSession(10, () => new DateTime(2027, 1, 2, 9, 30, 0, DateTimeKind.Utc), dev);
        clock.Before();
        var failures = new List<FlowFailure>();
        var (status, exit) = RunVerdict.Finish(failures, "fixture", "Android", [true, true, true], [],
            [new("theme", () => { }), new("clock", clock.Restore)]);
        return (status, exit, failures);
    }

    [Fact] // every checkpoint passed, but the clock zone's restore didn't take: the cell fails and the exit is nonzero
    public void ATeardownFailureFailsTheCellAndTheExit()
    {
        var (status, exit, failures) = Finish(new Zone { Sticks = false });
        Assert.Equal(CellStatus.Failed, status);
        Assert.NotEqual(0, exit);
        var f = Assert.Single(failures);
        Assert.Equal(("<teardown>", "clock"), (f.Flow, f.Kind));
    }

    [Fact] // the control: a restore that takes leaves the cell passed
    public void ACleanTeardownPasses()
    {
        var (status, exit, failures) = Finish(new Zone());
        Assert.Equal((CellStatus.Passed, 0), (status, exit));
        Assert.Empty(failures);
    }

    [Fact] // every step runs even when an earlier one throws
    public void EveryTeardownStepRuns()
    {
        var ran = new List<string>();
        var failures = new List<FlowFailure>();
        var (status, _) = RunVerdict.Finish(failures, "a", "Ios", [true], [],
            [new("theme", () => { ran.Add("theme"); throw new ThemeException("read back light"); }), new("clock", () => ran.Add("clock"))]);
        Assert.Equal(["theme", "clock"], ran);
        Assert.Equal(CellStatus.Failed, status);
    }
}

public class LaunchControlTests
{
    static string Root()
    {
        var root = new global::System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (!global::System.IO.File.Exists(global::System.IO.Path.Combine(root.FullName, "parity", "coverage-losses.json"))) root = root.Parent!;
        return root.FullName;
    }

    static readonly IReadOnlyList<MutantSpec> Fixture = GateChecks.LoadRegistry(Root(), "fixture");
    static MutantSpec Launch => Fixture.Single(m => m.Name == "NC-launch-config");
    static readonly DateTimeOffset Start = new(2027, 1, 2, 16, 0, 0, TimeSpan.Zero);
    static readonly string[] Platforms = ["Android", "Ios", "MacCatalyst", "Windows"];

    static Report Run(params FlowFailure[] failures) =>
        new(new ReportHeader("c", null, Start.AddMinutes(1), "p", null, new Dictionary<string, string>(), new Dictionary<string, string> { ["portMutant"] = "nc-launch-config" }),
            [new MatrixCell("fixture", "Android", failures.Length > 0 ? CellStatus.Failed : CellStatus.Passed)], [],
            failures.Length > 0 ? [] : [new CheckpointReport("fixture", "Android", "fields", "initial", [new OracleRow(Oracle.Text, true, [])], null)], [], [])
        { FlowFailures = failures };

    // the failure the runner records when the port's launch check fails (the runner path, FlowEvaluation)
    static FlowFailure LaunchFailure() => Assert.Single(FlowEvaluation.SideFailures("fixture", "Android", "fields", "port",
        new SideOutcome("LaunchConfigException: the app launched as 'variant=xaml;mutant=none', the configuration is 'variant=xaml;mutant=nc-launch-config'", [], [], [], null)
        { FailedStep = "0:VerifyLaunch(parity_launch)", SetupFailure = "launch" }));

    [Fact] // the control is registered for every platform, expected Inconclusive for a `launch` failure of the launch check
    public void TheLaunchControlIsRegisteredEverywhere()
    {
        Assert.Equal("Inconclusive", Launch.Expect);
        Assert.Equal(new ExpectedFailure("launch", "VerifyLaunch(parity_launch)", "launch"), Launch.ExpectFailure);
        Assert.All(Platforms, p => Assert.True(Launch.AppliesTo(p)));
    }

    [Fact] // a run that failed the launch check is Inconclusive as declared; a check that always passed (the port compared,
           // every checkpoint equal) or another cause is not
    public void OnlyALaunchFailureCounts()
    {
        string O(Report r) => GateChecks.OutcomeOfRun(Launch, "Android", r, Start, "nc-launch-config", []);
        Assert.Equal("Inconclusive", O(Run(LaunchFailure())));
        Assert.Equal("Survived", O(Run()));
        Assert.Equal("InconclusiveOtherCause", O(Run(LaunchFailure() with { Kind = "session", Cause = "session" })));
        Assert.Equal("InconclusiveOtherCause", O(Run(LaunchFailure() with { Kind = "port-error", Cause = "NoSuchElementException" })));
    }

    [Fact] // the merged gate (H4 over the real fixture registry): the control once per platform, Inconclusive(launch)
    public void TheGateRequiresTheLaunchControlOncePerPlatform()
    {
        foreach (var platform in Platforms)
        {
            var expected = new[] { new GateChecks.ExpectedControls("fixture", platform, Fixture) };
            var rows = Fixture.Where(m => m.AppliesTo(platform))
                .Select(m => new ControlRow("fixture", platform, m.Name, m.Oracle, m.Required(platform), "") { Required = m.Required(platform) }).ToList();
            Assert.Empty(GateChecks.Controls(expected, rows));
            var without = rows.Where(r => r.Name != "NC-launch-config").ToList();
            Assert.Contains(GateChecks.Controls(expected, without), p => p.Contains("NC-launch-config: missing"));
            foreach (var wrong in new[] { "Survived", "InconclusiveOtherCause", "Caught" })
            {
                var off = rows.Select(r => r.Name == "NC-launch-config" ? r with { Outcome = wrong } : r).ToList();
                Assert.Contains(GateChecks.Controls(expected, off), p => p.Contains($"NC-launch-config: {wrong}, must be Inconclusive"));
            }
        }
    }
}

public class AndroidDisplayTests
{
    [Fact] // the display's size is the content area; missing or malformed is a miss, never a guess
    public void TheDisplayIsTheContentArea()
    {
        Assert.Equal((new Rect(0, 0, 1080, 2400), (string?)null), ChromeMetadata.AndroidDisplay(new Dictionary<string, object> { ["realDisplaySize"] = "1080x2400" }));
        Assert.NotNull(ChromeMetadata.AndroidDisplay(null).Error);
        Assert.NotNull(ChromeMetadata.AndroidDisplay(new Dictionary<string, object> { ["displayDensity"] = 420 }).Error);
        Assert.NotNull(ChromeMetadata.AndroidDisplay(new Dictionary<string, object> { ["realDisplaySize"] = "1080 by 2400" }).Error);
        Assert.NotNull(ChromeMetadata.AndroidDisplay(new Dictionary<string, object> { ["realDisplaySize"] = "0x2400" }).Error);
    }
}

public class BundleDefaultTests
{
    [Fact] // ParityFixture's id is the default only for ParityFixture's flows; another app names its own (Windows may not)
    public void AnOriginalAppIsNeverTakenForTheFixture()
    {
        Assert.Equal(LaunchConfig.FixtureBundle, LaunchConfig.Bundle(null, fixtureFlows: true, PlatformKind.Windows));
        Assert.False(LaunchConfig.MustVerify(false, LaunchConfig.Bundle(null, fixtureFlows: false, PlatformKind.Windows)));
        Assert.Equal("com.companyname.calculator", LaunchConfig.Bundle("com.companyname.calculator", fixtureFlows: false, PlatformKind.Windows));
        Assert.Throws<ArgumentException>(() => LaunchConfig.Bundle(null, fixtureFlows: false, PlatformKind.Ios));
    }
}

public class SettleQuietTests
{
    // a page whose scroll indicator holds for 1 s, then fades out over the next second (WinUI's, run 53327281615)
    static Settle.Probe Fading(Func<TimeSpan> now, Action<TimeSpan> advance) => new(() => "s", () =>
    {
        var t = now().TotalSeconds;
        var i = RgbaImage.Solid(8, 8, 244, 244, 244);
        var shade = t < 1 ? 135 : t < 2 ? (byte)(135 + (t - 1) * 109) : 244;
        if (shade < 244) i.Set(7, 3, (byte)shade, (byte)shade, (byte)shade);
        return i;
    }, advance, now);

    static (Settle.Result R, RgbaImage Final) Run(TimeSpan? quiet)
    {
        var now = TimeSpan.Zero;
        var probe = Fading(() => now, d => now += d);
        var r = Settle.Wait(probe, [], TimeSpan.FromSeconds(10), quiet);
        return (r, probe.Screenshot());
    }

    [Fact] // 250 ms apart, the two frames match while the indicator still holds: "settled" on a transient
    public void ShortFramesSettleOnTheTransient()
    {
        var (r, final) = Run(null);
        Assert.True(r.Settled);
        Assert.True(r.Took < TimeSpan.FromSeconds(1));
    }

    [Fact] // Windows' quiet gap: the indicator must be gone before the page counts as settled
    public void TheQuietGapOutlastsTheIndicator()
    {
        var (r, _) = Run(Settle.WindowsQuiet);
        Assert.True(r.Settled);
        Assert.True(r.Took >= TimeSpan.FromSeconds(2), $"settled at {r.Took}");
    }
}

public class EvidencePathTests
{
    [Fact] // a report written on Windows names its evidence with backslashes; the thresholds job (Linux) must still find it
    public void AWindowsReportsEvidenceIsFoundAnywhere()
    {
        var dir = global::System.IO.Directory.CreateDirectory(global::System.IO.Path.Combine(AppContext.BaseDirectory, "evidence-test", "theme", "original")).FullName;
        global::System.IO.File.WriteAllBytes(global::System.IO.Path.Combine(dir, "dark.png"), [1]);
        var root = global::System.IO.Path.Combine(AppContext.BaseDirectory, "evidence-test");
        Assert.NotNull(PixelControls.EvidencePath(root, @"theme\original\dark.png"));
        Assert.NotNull(PixelControls.EvidencePath(root, "theme/original/dark.png"));
        Assert.Null(PixelControls.EvidencePath(root, @"theme\original\light.png"));
    }
}

public class CalibrationClockRetryTests
{
    static SideOutcome Clock => new("ClockException: clock: at 2027-01-02 18:02 UTC ... outside the bucket", [], [], [], null) { SetupFailure = "clock" };

    [Fact] // a calibration session that only lost its clock bucket runs again, twice at most
    public void ALostBucketIsRetried()
    {
        Assert.True(FlowEvaluation.MayRetryCalibrationClock(Clock, 0));
        Assert.False(FlowEvaluation.MayRetryCalibrationClock(Clock, Taxonomy.MaxRetries));
        Assert.False(FlowEvaluation.MayRetryCalibrationClock(Clock with { SetupFailure = "session" }, 0));
    }

    [Fact] // never when the attempt already showed something of the original's own
    public void AnOriginalsDefectIsNeverDiscarded()
    {
        Assert.False(FlowEvaluation.MayRetryCalibrationClock(Clock with { Unsettled = ["launched"] }, 0));
        Assert.False(FlowEvaluation.MayRetryCalibrationClock(Clock with { FailedExpectations = ["w21_temp: text"] }, 0));
        Assert.False(FlowEvaluation.MayRetryCalibrationClock(Clock with { Skipped = ["3:SetTheme"] }, 0));
    }
}

public class PerCheckpointToleranceTests
{
    static readonly List<RgbaImage> Steady = Enumerable.Range(0, 10).Select(_ => RgbaImage.Solid(32, 32, 50, 50, 50)).ToList();

    // one session in ten differs (Android's Calculator nine-times-four, run 53327281615: 2,520 px at Δ3 or less)
    static List<RgbaImage> OneOff(int delta, int pixels) => Enumerable.Range(0, 10).Select(i =>
    {
        var m = RgbaImage.Solid(32, 32, 50, 50, 50);
        if (i == 3) for (var k = 0; k < pixels; k++) m.Set(k % 32, k / 32, (byte)(50 + delta), 50, 50);
        return m;
    }).ToList();

    [Fact] // a noisy checkpoint at Δ3 gets tolerance 3 and is recorded as absorbed; its neighbours stay at 0. Mutant: one
           // tolerance for the profile (rev 3.6's rule left the profile out: the Δ3 checkpoint read unstable at tol 0).
    public void ANoisyCheckpointDoesntRaiseItsNeighbours()
    {
        var r = Calibration.Derive(NoiseTable.Build(new Dictionary<string, IReadOnlyList<RgbaImage>>
            { ["calculator:operators/nine-times-four"] = OneOff(3, 60), ["calculator:arithmetic/start"] = Steady, ["fixture:fields/initial"] = Steady }));
        Assert.Null(r.Failure);
        Assert.Empty(r.Unstable);
        Assert.Equal(3, r.Tolerances["calculator:operators/nine-times-four"]);
        Assert.Equal(0, r.Tolerances["calculator:arithmetic/start"]);
        Assert.Equal(0, r.Tolerances["fixture:fields/initial"]);
        Assert.Equal([new Calibration.Absorbed("calculator:operators/nine-times-four", 60, 3) { Tol = 3 }], r.Absorbed);
        var entry = new ThresholdsEntry("p", "Android", "1", new Dictionary<string, string>(), r.Thresholds!) { Tolerances = r.Tolerances };
        Assert.Equal(3, entry.For("calculator", "operators/nine-times-four").At!.Tol);
        Assert.Equal(0, entry.For("calculator", "arithmetic/start").At!.Tol);
        Assert.Equal(0, entry.For("weathertwentyone", "home/new").At!.Tol); // never calibrated: the strictest
    }

    [Fact] // a checkpoint whose noise needs more than the cap is unstable: a named loss with its noise, never compared
    public void NoiseAboveTheCapIsANamedLoss()
    {
        var r = Calibration.Derive(NoiseTable.Build(new Dictionary<string, IReadOnlyList<RgbaImage>>
            { ["fixture:nav/level2"] = OneOff(11, 494), ["fixture:fields/initial"] = Steady }));
        Assert.Null(r.Failure);
        var u = Assert.Single(r.UnstableDetail);
        Assert.Equal(("fixture:nav/level2", 494, 11), (u.Checkpoint, u.Pixels, u.MaxDelta));
        var entry = new ThresholdsEntry("afc3774ec50c4c52a96", "MacCatalyst", "1", new Dictionary<string, string>(), r.Thresholds!) { Tolerances = r.Tolerances, Unstable = r.UnstableDetail };
        var (at, loss) = entry.For("fixture", "nav/level2");
        Assert.Null(at);
        Assert.Equal("loss:pixels-unstable:afc3774ec50c:fixture/nav/level2", loss);
        Assert.Null(entry.For("fixture", "fields/initial").Loss);
    }

    static PixelControls.Found Control(string checkpoint, int delta)
    {
        var page = RgbaImage.Solid(20, 20, 200, 200, 200);
        var port = page.Clone();
        for (var x = 0; x < 10; x++) port.Set(x, 3, (byte)(200 + delta), 200, 200);
        var t = new Thresholds(0, 0.01, 4, 0.05);
        var parts = checkpoint.Split('/');
        var report = new Report(new ReportHeader("c", null, DateTimeOffset.UnixEpoch, "P", null, new Dictionary<string, string>(), new Dictionary<string, string>()),
            [new MatrixCell("calculator", "Android", CellStatus.Failed)], [],
            [new CheckpointReport("calculator", "Android", parts[0], parts[1], [], new PixelEvidence("o.png", "p.png", "d.png", new DiffResult(false, 0, 1, 0, 0, 0), t, new PixelVerdict(false, false, false, false, false)))],
            [], []);
        return new("calculator", "NC-x", report, rel => rel == "o.png" ? page : rel == "p.png" ? port : null);
    }

    [Fact] // §4.3a at the tolerance of the checkpoint a control fires on: on a tol-3 checkpoint a Δ2 change isn't caught
           // (calibration fails the profile), a Δ40 change is, with its margin; on an unstable checkpoint nothing is evidence.
           // Mutant: the controls judged at tolerance 0 (the Δ2 change read as caught).
    public void AControlOnATol3CheckpointMustStillBeCaught()
    {
        var entry = new ThresholdsEntry("P", "Android", "1", new Dictionary<string, string>(), new Thresholds(0, 0.01, 4, 0.05))
        {
            Tolerances = new Dictionary<string, int> { ["calculator:operators/nine-times-four"] = 3 },
            Unstable = [new("calculator:operators/percent", 64, 7, "above the cap")],
        };
        (string, string)[] expected = [("calculator", "NC-x")];
        var faint = PixelControls.Judge(expected, [Control("operators/nine-times-four", 2)], "P", entry.For);
        Assert.Contains(faint.Problems, p => p.StartsWith("calculator/NC-x: not caught"));
        var strong = PixelControls.Judge(expected, [Control("operators/nine-times-four", 40)], "P", entry.For);
        Assert.Empty(strong.Problems);
        Assert.Contains("at tol 3", Assert.Single(strong.Margins).Detail);
        var onUnstable = PixelControls.Judge(expected, [Control("operators/percent", 40)], "P", entry.For);
        Assert.Contains(onUnstable.Problems, p => p.StartsWith("calculator/NC-x: not caught"));
    }
}

public class UnstableLossApprovalTests
{
    static readonly ThresholdsEntry Mac = new("afc3774ec50c4c52", "MacCatalyst", "1", new Dictionary<string, string>(), new Thresholds(0, 0.01, 4, 0.05))
    {
        Unstable = [new("fixture:nav/level2", 494, 11, "above the cap")],
        Tolerances = new Dictionary<string, int> { ["fixture:fields/initial"] = 0 },
    };

    static CoverageLoss Loss(string? approvedBy) => new("loss:pixels-unstable:afc3774ec50c:fixture/nav/level2", ["macCatalyst"], "pixels", "Δ11 across sessions", "run 1", null) { ApprovedBy = approvedBy };

    [Fact] // the gate needs each unstable checkpoint of a used profile approved as a named loss
    public void AnUnstableCheckpointNeedsAnApprovedLoss()
    {
        var book = new Dictionary<string, ThresholdsEntry> { [Mac.Profile] = Mac };
        Assert.Contains(GateChecks.UnstableLossesApproved(book, [Mac.Profile], []), p => p.StartsWith("loss:pixels-unstable:afc3774ec50c:fixture/nav/level2 (494 px, Δ11)"));
        Assert.NotEmpty(GateChecks.UnstableLossesApproved(book, [Mac.Profile], [Loss(null)]));
        Assert.Empty(GateChecks.UnstableLossesApproved(book, [Mac.Profile], [Loss("orchestrator, 2027-01-02")]));
        Assert.Empty(GateChecks.UnstableLossesApproved(book, ["another"], []));
    }

    [Fact] // the tolerances and the unstable checkpoints are authoritative: a book that differs from the branch fails
    public void TolerancesAndUnstableCheckpointsMatchTheBranch()
    {
        var book = new Dictionary<string, ThresholdsEntry> { [Mac.Profile] = Mac };
        Assert.Empty(GateChecks.BookMatchesBranch(book, _ => Mac, [Mac.Profile]));
        Assert.Contains(GateChecks.BookMatchesBranch(book, _ => Mac with { Tolerances = new Dictionary<string, int> { ["fixture:fields/initial"] = 3 } }, [Mac.Profile]), p => p.Contains("tolerance differs"));
        Assert.Contains(GateChecks.BookMatchesBranch(book, _ => Mac with { Unstable = [] }, [Mac.Profile]), p => p.Contains("unstable checkpoints differ"));
    }
}
