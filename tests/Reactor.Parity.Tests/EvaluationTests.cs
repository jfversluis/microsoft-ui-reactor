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
        // the exit code is enforced even when the device already reads the requested theme (rev 3.3)
        Assert.Throws<ThemeException>(() => ThemeControl.Apply(p, Theme.Dark, new FakeDevice(p) { State = Theme.Dark, SetExit = 1 }.Ops));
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
        // rev 3.5: Windows' reg query and Mac's defaults read (absent reads "light")
        Assert.Equal(Theme.Dark, ThemeControl.Parse(PlatformKind.Windows, "\r\nHKEY_CURRENT_USER\\...\\Personalize\r\n    AppsUseLightTheme    REG_DWORD    0x0\r\n"));
        Assert.Equal(Theme.Light, ThemeControl.Parse(PlatformKind.Windows, "    AppsUseLightTheme    REG_DWORD    0x1"));
        Assert.Null(ThemeControl.Parse(PlatformKind.Windows, "ERROR: The system was unable to find the specified registry key or value."));
        Assert.Equal(Theme.Dark, ThemeControl.Parse(PlatformKind.MacCatalyst, "Dark\n"));
        Assert.Equal(Theme.Light, ThemeControl.Parse(PlatformKind.MacCatalyst, "light"));
        // System Events' dark mode as a read-back; an error or an unexpected answer stays a failure
        Assert.Equal((0, "dark"), ThemeControl.MacDarkMode((0, "true\n")));
        Assert.Equal((0, "light"), ThemeControl.MacDarkMode((0, "false")));
        Assert.Equal(1, ThemeControl.MacDarkMode((0, "missing value")).Exit);
        Assert.Equal((1, "execution error: not allowed (-1743)"), ThemeControl.MacDarkMode((1, "execution error: not allowed (-1743)")));
    }

    [Fact] // rev 3.5: Windows' and Mac's theme is the signed-in user's setting, so the harness touches it only on a CI runner
    public void DesktopThemesAreControlledOnlyOnCiRunners()
    {
        Assert.False(ThemeControl.Controlled(PlatformKind.Windows, onCiRunner: false));
        Assert.False(ThemeControl.Controlled(PlatformKind.MacCatalyst, onCiRunner: false));
        Assert.True(ThemeControl.Controlled(PlatformKind.Windows, onCiRunner: true));
        Assert.True(ThemeControl.Controlled(PlatformKind.MacCatalyst, onCiRunner: true));
        Assert.True(ThemeControl.Controlled(PlatformKind.Android, onCiRunner: false));
        Assert.True(ThemeControl.Controlled(PlatformKind.Ios, onCiRunner: false));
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

    static readonly MutantSpec Noop = GateChecks.LoadMutants("""
        [{"name":"NC-noop-action","mutant":"nc-noop-action","oracle":"navigation","expect":"Inconclusive",
          "expectFailure":{"kind":"port-error","step":"WaitFor(fx_push)","cause":"NoSuchElementException"}}]
        """)[0];

    static Report Fresh(DateTimeOffset at, string mutant, params FlowFailure[] failures) =>
        new(new ReportHeader("c", null, at, "p", null, new Dictionary<string, string>(), new Dictionary<string, string> { ["portMutant"] = mutant }),
            [new MatrixCell("fixture", "Ios", CellStatus.Failed)], [], [], [], []) { FlowFailures = failures };

    static FlowFailure PortFailure(string kind, string step, string cause) =>
        new("fixture", "Ios", "nav", "port", kind, $"{cause}: missing id 'fx_push'") { Step = step, Cause = cause };

    [Fact] // K2 (rev 3.3): NC-noop-action is Inconclusive only from a fresh report of this mutant showing the declared
           // action, step and cause; no report, a stale report, another mutant's report, a session or theme failure, or
           // another step all come out InconclusiveOtherCause. Mutants: a missing report read as Inconclusive; the kind alone.
    public void AnExpectedInconclusiveNeedsFreshEvidenceOfItsCause()
    {
        var start = new DateTimeOffset(2027, 1, 1, 22, 0, 0, TimeSpan.Zero);
        var good = PortFailure("port-error", "3:WaitFor(fx_push)", "NoSuchElementException");
        string O(Report? r) => GateChecks.OutcomeOfRun(Noop, "Ios", r, start, "nc-noop-action", []);
        Assert.Equal("Inconclusive", O(Fresh(start.AddMinutes(1), "nc-noop-action", good)));
        Assert.Equal("InconclusiveOtherCause", O(null));
        Assert.Equal("InconclusiveOtherCause", O(Fresh(start.AddMinutes(-5), "nc-noop-action", good)));
        Assert.Equal("InconclusiveOtherCause", O(Fresh(start.AddMinutes(1), "nc-nav-back", good)));
        Assert.Equal("InconclusiveOtherCause", O(Fresh(start.AddMinutes(1), "nc-noop-action", PortFailure("session", "", "session"))));
        Assert.Equal("InconclusiveOtherCause", O(Fresh(start.AddMinutes(1), "nc-noop-action", PortFailure("theme", "", "theme"))));
        Assert.Equal("InconclusiveOtherCause", O(Fresh(start.AddMinutes(1), "nc-noop-action", PortFailure("port-error", "1:WaitFor(fx_go_nav)", "NoSuchElementException"))));
        Assert.Equal("InconclusiveOtherCause", O(Fresh(start.AddMinutes(1), "nc-noop-action", PortFailure("port-error", "3:WaitFor(fx_push)", "WebDriverTimeoutException"))));
    }

    [Fact] // K2: the runner path — a session or theme failure is its own kind with its cause, never a port error; a step
           // failure carries its step label
    public void SessionAndThemeFailuresHaveTheirOwnKinds()
    {
        var session = Clean with { Error = "WebDriverException: session: could not start", SetupFailure = "session" };
        Assert.Equal("session", Assert.Single(FlowEvaluation.SideFailures("fixture", "Ios", "nav", "port", session)).Kind);
        var theme = Clean with { Error = "ThemeException: asked for Light, the device reads 'dark'", SetupFailure = "theme" };
        Assert.Equal("theme", Assert.Single(FlowEvaluation.SideFailures("fixture", "Ios", "nav", "port", theme)).Kind);
        var step = Clean with { Error = "NoSuchElementException: missing id 'fx_push'", FailedStep = "3:WaitFor(fx_push)" };
        var f = Assert.Single(FlowEvaluation.SideFailures("fixture", "Ios", "nav", "port", step));
        Assert.Equal(("port-error", "3:WaitFor(fx_push)", "NoSuchElementException"), (f.Kind, f.Step, f.Cause));
        Assert.True(new ExpectedFailure("port-error", "WaitFor(fx_push)", "NoSuchElementException").Matches(f));
        Assert.Equal("3:WaitFor(fx_push)", Steps.Label(3, new WaitForStep("fx_push")));
        Assert.Equal("5:Tab(Favorites)", Steps.Label(5, new TabStep("Favorites")));
    }

    [Fact] // rev 3.3: an approved, inventoried skip doesn't make a control's run unclean; an unapproved one does
    public void AnApprovedSkipIsNotUnclean()
    {
        var skip = new FlowFailure("fixture", "MacCatalyst", "fields", "port", "skipped-step", "4:SetTheme");
        var r = new Report(new ReportHeader("c", null, DateTimeOffset.UnixEpoch, "p", null, new Dictionary<string, string>(), new Dictionary<string, string>()),
            [], [], [new CheckpointReport("fixture", "MacCatalyst", "fields", "initial", [new OracleRow(Oracle.State, true, [])], null)], [], []) { FlowFailures = [skip] };
        var approved = new GateChecks.SkipEntry("fixture", "macCatalyst", "fields", "SetTheme", "Mac2 can't", "owner");
        Assert.Equal(ControlOutcome.Survived, ControlVerdict.Judge(r, Oracle.State, [approved]).Outcome);
        Assert.Equal(ControlOutcome.Inconclusive, ControlVerdict.Judge(r, Oracle.State, [approved with { ApprovedBy = null }]).Outcome);
    }

    [Fact] // K1 (rev 3.3): a gated leg must have judged pixels, with thresholds of its own profile and evidence everywhere
    public void TheGateRejectsUnjudgedPixels()
    {
        Report Leg(string mode, string profile, string thresholdsProfile, string? calibrationRun, bool evidence) =>
            new(new ReportHeader("c", null, DateTimeOffset.UnixEpoch, profile, calibrationRun, new Dictionary<string, string>(),
                    new Dictionary<string, string> { ["pixels"] = mode, ["thresholdsProfile"] = thresholdsProfile }),
                [new MatrixCell("calculator", "Android", CellStatus.Passed)], [],
                [new CheckpointReport("calculator", "Android", "arithmetic", "start", [new OracleRow(Oracle.Text, true, [])],
                    evidence ? new PixelEvidence("o", "p", "d", new DiffResult(false, 0, 1, 0, 0, 0), new Thresholds(0, 0.01, 4, 0.05), new PixelVerdict(true, false, false, false, false)) : null)],
                [], []);
        Assert.Empty(GateChecks.Pixels([("a", Leg(PixelMode.Judged, "P1", "P1", "123", true))]));
        Assert.NotEmpty(GateChecks.Pixels([("a", Leg(PixelMode.Measure, "P1", "", null, true))]));
        Assert.NotEmpty(GateChecks.Pixels([("a", Leg(PixelMode.Uncalibrated, "P1", "", null, false))]));
        Assert.NotEmpty(GateChecks.Pixels([("a", Leg(PixelMode.Unversioned, "P1", "", null, true))]));
        Assert.NotEmpty(GateChecks.Pixels([("a", Leg(PixelMode.Judged, "P1", "P2", "123", true))]));
        Assert.NotEmpty(GateChecks.Pixels([("a", Leg(PixelMode.Judged, "P1", "P1", null, true))]));
        Assert.NotEmpty(GateChecks.Pixels([("a", Leg(PixelMode.Judged, "P1", "P1", "123", false))]));
        var legacy = Leg(PixelMode.Judged, "P1", "P1", "123", true);
        Assert.NotEmpty(GateChecks.Pixels([("a", legacy with { Header = legacy.Header with { Environment = new Dictionary<string, string>() } })]));
    }

    [Fact] // spec 910 PC8: a port's leg must have verified registry=direct on its launch element; an original's leg isn't asked.
    // Mutants: the check skipped (the controls leg passes); IsPort always false (no leg is checked)
    public void TheGateRequiresTheDirectRegistryOnPorts()
    {
        Report Leg(string app, string? launch) =>
            new(new ReportHeader("c", null, DateTimeOffset.UnixEpoch, "P", null, new Dictionary<string, string>(),
                    launch is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["portLaunch"] = launch }),
                [new MatrixCell(app, "Android", CellStatus.Passed)], [], [], [], []);
        Assert.Empty(GateChecks.PortRegistry([("a", Leg("calculator-port", PortLaunch.Direct))]));
        Assert.Empty(GateChecks.PortRegistry([("a", Leg("calculator", null))]));
        Assert.Single(GateChecks.PortRegistry([("a", Leg("calculator-port", "registry=controls"))]));
        Assert.Single(GateChecks.PortRegistry([("a", Leg("calculator-port", ""))]));
        Assert.Single(GateChecks.PortRegistry([("a", Leg("calculator-port", null))]));
        Assert.Equal("calculator", PortLaunch.AppOf("calculator-port"));
    }

    [Fact] // K1: the thresholds book is keyed by the profile's hard hash; a run of another profile finds nothing
    public void TheBookIsKeyedByProfile()
    {
        var soft = new Dictionary<string, string>();
        var hard = new Dictionary<string, string> { ["device"] = "pixel_7", ["os-runtime"] = "35", ["scale"] = "420", ["locale"] = "en-US", ["font-scale"] = "1.0", ["maui-version"] = "11.0.0", ["structural-masks"] = "v1:none" };
        var p1 = ProfileBuilder.Build(hard, soft, 1080, 2400, "light", "Release");
        var p2 = ProfileBuilder.Build(hard, soft, 1080, 2400, "light", "Debug");
        Assert.NotEqual(p1.HardHash, p2.HardHash);
        var book = ThresholdsBook.Load(ThresholdsBook.Save([new ThresholdsEntry(p1.HardHash, "Android", "42", p1.Hard, new Thresholds(0, 0.02, 6, 0.05))]));
        Assert.True(book.ContainsKey(p1.HardHash));
        Assert.False(book.ContainsKey(p2.HardHash));
        Assert.Equal("42", book[p1.HardHash].CalibrationRun);
    }

    [Fact] // §4.6: the reviewed book must equal the authoritative branch for every profile used. Mutants: the check skipped;
           // a field left out of the comparison (each case below differs in exactly one)
    public void TheReviewedBookMustEqualTheBranch()
    {
        var hard = new Dictionary<string, string> { ["device"] = "pixel_7" };
        var e = new ThresholdsEntry("P1", "Android", "42", hard, new Thresholds(0, 0.02, 6, 0.05));
        var book = ThresholdsBook.Load(ThresholdsBook.Save([e]));
        ThresholdsEntry? Branch(ThresholdsEntry? x, string p) => p == "P1" ? x : null;
        Assert.Empty(GateChecks.BookMatchesBranch(book, p => Branch(e, p), ["P1", "P1", ""]));
        Assert.NotEmpty(GateChecks.BookMatchesBranch(book, p => Branch(e with { CalibrationRun = "43" }, p), ["P1"]));
        Assert.NotEmpty(GateChecks.BookMatchesBranch(book, p => Branch(e with { Thresholds = e.Thresholds with { MaxBlob = 7 } }, p), ["P1"]));
        Assert.NotEmpty(GateChecks.BookMatchesBranch(book, p => Branch(e with { Hard = new Dictionary<string, string> { ["device"] = "pixel_8" } }, p), ["P1"]));
        Assert.NotEmpty(GateChecks.BookMatchesBranch(book, p => Branch(e, p), ["P2"]));           // not on the branch
        Assert.NotEmpty(GateChecks.BookMatchesBranch(ThresholdsBook.Load("[]"), p => Branch(e, p), ["P1"])); // not in the book
    }

    [Fact] // G4 (rev 3.5): with a book, the thresholds are resolved from the original's first capture, so the port's first
           // retry decision already judges pixels. Mutant: resolving only at comparison time (the control: before Resolve
           // there are no thresholds and a pixel-only mismatch would have allowed the retry).
    public void BookThresholdsAreResolvedBeforeTheFirstRetryDecision()
    {
        var soft = new Dictionary<string, string>();
        var hard = new Dictionary<string, string> { ["device"] = "pixel_7", ["os-runtime"] = "35", ["scale"] = "420", ["locale"] = "en-US", ["font-scale"] = "1.0", ["maui-version"] = "11.0.0", ["structural-masks"] = "v1:none" };
        CaptureProfile Of(int w, int h) => ProfileBuilder.Build(hard, soft, w, h, "light", "Release");
        var book = ThresholdsBook.Load(ThresholdsBook.Save([new ThresholdsEntry(Of(8, 8).HardHash, "Android", "42", Of(8, 8).Hard, new Thresholds(0, 0.01, 4, 0.05))]));
        var pixels = new RunPixels(PixelMode.Uncalibrated, null, book, Of);
        var pair = new CapturePair(Obs("15"), Obs("15"), () => RgbaImage.Solid(8, 8, 255, 255, 255), () => RgbaImage.Solid(8, 8, 0, 0, 0));
        var all = Enum.GetValues<Oracle>().ToHashSet();
        Assert.False(FlowEvaluation.AnyOracleFails([pair], M, all, pixels.Thresholds, "Android", [])); // the control

        pixels.Resolve(8, 8);
        Assert.Equal(PixelMode.Judged, pixels.Mode);
        Assert.Equal("42", pixels.Entry!.CalibrationRun);
        Assert.True(FlowEvaluation.AnyOracleFails([pair], M, all, pixels.Thresholds, "Android", []));
        var sighting = "ForeignWindowException: cp: foreign window before the observation: dialog in UserNotificationCenter: “hosted-compute-agent” would like to find and connect to devices on your local network. ; ";
        var c = Taxonomy.Classify(new ErrorEvent(sighting, Phase.Observe, "UserNotificationCenter"), new AppState(true, false));
        Assert.False(FlowEvaluation.MayRetry(c, 0, Clean with { Error = sighting }, FlowEvaluation.AnyOracleFails([pair], M, all, pixels.Thresholds, "Android", [])));

        // another profile stays uncalibrated, and the first capture fixes the profile for the run
        var other = new RunPixels(PixelMode.Uncalibrated, null, book, Of);
        other.Resolve(16, 16);
        other.Resolve(8, 8);
        Assert.Equal(PixelMode.Uncalibrated, other.Mode);
        Assert.Null(other.Thresholds);
    }
}
