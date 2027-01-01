namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 rev 3.2: J1–J4 and the non-blocking items of the rev 3.1 diff check.
public class EvaluationTests
{
    static readonly ManifestFile M = ManifestFile.Parse("""{"pages":{"p":[{"id":"calc_result","type":"Label"}]}}""");

    static Observation Obs(string text) => new("cp", NavSignature.Unobserved, FieldValue.NotObserved,
        new Dictionary<string, ElementRecord> { ["calc_result"] = new("calc_result", new Dictionary<Field, FieldValue> { [Field.Text] = FieldValue.Of(text) }) }, []);

    static SideOutcome Clean => new(null, [], [], [], null);

    static Report Passing() => new(new ReportHeader("c", null, DateTimeOffset.UnixEpoch, "p", null, new Dictionary<string, string>(), new Dictionary<string, string>()),
        [new MatrixCell("calculator", "Android", CellStatus.Passed)], [],
        [new CheckpointReport("calculator", "Android", "arithmetic", "fifteen", [new OracleRow(Oracle.Text, true, [])], null)], [], []);

    [Fact] // J1: a port expectation that failed mid-flow, followed by a final checkpoint equal in both apps, fails the flow.
           // Mutant: port expectations left as notes.
    public void AnIntermediatePortExpectationFailureIsStructured()
    {
        var port = Clean with { FailedExpectations = ["calc_result.Text: expected '15', got '16'"] };
        var f = Assert.Single(FlowEvaluation.SideFailures("calculator", "Android", "arithmetic", "port", port));
        Assert.Equal("expectation", f.Kind);
        var merged = Passing() with { FlowFailures = [f] };
        Assert.True(merged.Checkpoints.All(c => c.Passed));
        Assert.NotEmpty(GateChecks.Failures(merged, []));
        // the original's failed expectation stays a flow defect (PF7)
        Assert.Equal("flow-defect", Assert.Single(FlowEvaluation.SideFailures("calculator", "Android", "arithmetic", "original", port)).Kind);
    }

    [Fact] // J2: a pixel-only mismatch on a completed capture, then an allowlisted sighting: no retry, and the flow stays
           // failed. Mutants: pixels left out of the retry check; the retry's clean result replacing the failed attempt.
    public void APixelMismatchBeforeASightingIsNeverRetried()
    {
        var white = RgbaImage.Solid(8, 8, 255, 255, 255);
        var dark = RgbaImage.Solid(8, 8, 0, 0, 0);
        var pair = new CapturePair(Obs("15"), Obs("15"), () => white, () => dark);
        var th = new Thresholds(0, 0.01, 4, 0.05);
        var all = Enum.GetValues<Oracle>().ToHashSet();
        Assert.True(FlowEvaluation.AnyOracleFails([pair], M, all, th, "Android", []));
        Assert.False(FlowEvaluation.AnyOracleFails([pair], M, all.Where(o => o != Oracle.Pixels).ToHashSet(), th, "Android", []));
        Assert.True(FlowEvaluation.AnyOracleFails([new CapturePair(Obs("15"), Obs("16"))], M, all, null, "Android", []));
        var sighting = "ForeignWindowException: cp: foreign window before the observation: dialog in UserNotificationCenter: “hosted-compute-agent” would like to find and connect to devices on your local network. ; ";
        var c = Taxonomy.Classify(new ErrorEvent(sighting, Phase.Observe, "UserNotificationCenter"), new AppState(true, false));
        var attempt = Clean with { Error = sighting };
        Assert.True(FlowEvaluation.MayRetry(c, 0, attempt, anyOracleFails: false));
        Assert.False(FlowEvaluation.MayRetry(c, 0, attempt, anyOracleFails: true));
        // not retried: the attempt's error is the flow's result, a structured failure
        Assert.Contains(FlowEvaluation.SideFailures("calculator", "Android", "arithmetic", "port", attempt), x => x.Kind == "port-error");
    }

    [Fact] // J3: the three control apps' registries load through the real loader; a missing or empty one is an error
    public void ControlRegistriesAreRequired()
    {
        var root = new global::System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (!global::System.IO.File.Exists(global::System.IO.Path.Combine(root.FullName, "parity", "coverage-losses.json"))) root = root.Parent!;
        foreach (var app in GateChecks.MandatoryApps) Assert.NotEmpty(GateChecks.LoadRegistry(root.FullName, app));
        var bare = global::System.IO.Directory.CreateDirectory(global::System.IO.Path.Combine(AppContext.BaseDirectory, "registry-test")).FullName;
        Assert.Throws<global::System.IO.FileNotFoundException>(() => GateChecks.LoadRegistry(bare, "calculator"));
        var empty = GateChecks.RegistryPath(bare, "weathertwentyone");
        global::System.IO.Directory.CreateDirectory(global::System.IO.Path.GetDirectoryName(empty)!);
        global::System.IO.File.WriteAllText(empty, "[]");
        Assert.Throws<global::System.IO.InvalidDataException>(() => GateChecks.LoadRegistry(bare, "weathertwentyone"));
    }

    sealed class FakeDevice(PlatformKind p)
    {
        public Theme State = Theme.Light;
        public int SetExit;
        public bool Sticky; // the switch reports success and changes nothing
        public ThemeControl.Ops Ops => new(
            t => { if (SetExit == 0 && !Sticky) State = t; return (SetExit, SetExit == 0 ? "" : "cmd: unknown command"); },
            () => (0, p == PlatformKind.Android ? $"Night mode: {(State == Theme.Dark ? "yes" : "no")}" : State == Theme.Dark ? "dark" : "light"));
    }

    [Theory] // J4: a failing command, a switch that doesn't take, and a theme left from the previous flow
    [InlineData(PlatformKind.Android)]
    [InlineData(PlatformKind.Ios)]
    public void SetThemeIsEnforcedAndResetAtEveryLaunch(PlatformKind p)
    {
        var d = new FakeDevice(p);
        ThemeControl.Apply(p, Theme.Dark, d.Ops);
        Assert.Equal(Theme.Dark, d.State);
        // the next flow's launch puts it back, verified
        ThemeControl.EnsureLaunchTheme(p, d.Ops);
        Assert.Equal(Theme.Light, d.State);
        Assert.Throws<ThemeException>(() => ThemeControl.Apply(p, Theme.Dark, new FakeDevice(p) { SetExit = 1 }.Ops));
        Assert.Throws<ThemeException>(() => ThemeControl.Apply(p, Theme.Dark, new FakeDevice(p) { Sticky = true }.Ops));
        var stuckDark = new FakeDevice(p) { State = Theme.Dark, Sticky = true };
        Assert.Throws<ThemeException>(() => ThemeControl.EnsureLaunchTheme(p, stuckDark.Ops));
    }

    [Fact]
    public void ThemeReadBacksParse()
    {
        Assert.Equal(Theme.Dark, ThemeControl.Parse(PlatformKind.Android, "Night mode: yes\n"));
        Assert.Equal(Theme.Light, ThemeControl.Parse(PlatformKind.Android, "Night mode: no"));
        Assert.Null(ThemeControl.Parse(PlatformKind.Android, "Night mode: auto"));
        Assert.Equal(Theme.Dark, ThemeControl.Parse(PlatformKind.Ios, "dark\n"));
        Assert.Null(ThemeControl.Parse(PlatformKind.Ios, "unsupported"));
        Assert.False(ThemeControl.Controlled(PlatformKind.Windows));
    }

    [Fact] // rev 3.2: an inventoried skip counts only with an approver, and then isn't a failure
    public void AnInventoriedSkipNeedsAnApprover()
    {
        var f = new FlowFailure("fixture", "MacCatalyst", "theme", "original", "skipped-step", "3:SetTheme");
        var unapproved = new GateChecks.SkipEntry("fixture", "macCatalyst", "theme", "SetTheme", "Mac2 can't switch the appearance");
        Assert.Null(GateChecks.Inventoried(f, [unapproved]));
        Assert.NotNull(GateChecks.Inventoried(f, [unapproved with { ApprovedBy = "owner, 2027-01-01" }]));
        Assert.Empty(GateChecks.Failures(Passing() with { FlowFailures = [f with { App = "calculator" }] },
            [unapproved with { App = "calculator", ApprovedBy = "owner" }]));
    }

    [Fact] // rev 3.2: NC-noop-action is Inconclusive only for its declared reason (a port error), else InconclusiveOtherCause
    public void AnExpectedInconclusiveNeedsItsFailureKind()
    {
        var m = GateChecks.LoadMutants("""[{"name":"NC-noop-action","oracle":"navigation","expect":"Inconclusive","expectFailure":"port-error"}]""")[0];
        var portError = Passing() with { FlowFailures = [new FlowFailure("fixture", "Ios", "nav", "port", "port-error", "NoSuchElementException: missing id 'fx_push'")] };
        var otherCause = Passing() with { FlowFailures = [new FlowFailure("fixture", "Ios", "nav", "port", "not-reached", "root")] };
        Assert.Equal("Inconclusive", GateChecks.Outcome(ControlOutcome.Inconclusive, m, "Ios", portError));
        Assert.Equal("InconclusiveOtherCause", GateChecks.Outcome(ControlOutcome.Inconclusive, m, "Ios", otherCause));
        Assert.Equal("Caught", GateChecks.Outcome(ControlOutcome.Caught, m, "Ios", portError));
    }
}
