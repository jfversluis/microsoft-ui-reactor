namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 rev 3.7: the clock fixture per launch and relaunch, §4.3a's exact control set, the theme sentinels, calibration's
// failed expectations.
public class ClockSessionTests
{
    sealed class FakeZone : IZoneDevice
    {
        public string Zone = "Etc/UTC";
        public List<string> Sets = [];
        public bool Sticks = true;
        public string ZoneFor(int offsetHours) => ClockFixture.IanaZone(offsetHours);
        public string Current() => Zone;
        public void Set(string zone) { Sets.Add(zone); if (Sticks) Zone = zone; }
    }

    static DateTime Utc(int day, int hour, int minute) => new(2027, 1, day, hour, minute, 0, DateTimeKind.Utc);

    [Fact] // B1/M1: an hour boundary changes the offset, and the device is set again and read back. Mutant: `??=` (set once).
    public void EveryZoneChangeIsSetAndReadBack()
    {
        var now = Utc(2, 9, 30);
        var device = new FakeZone();
        var clock = new ClockSession(10, () => now, device);
        Assert.Equal("Etc/GMT-1", clock.Before());
        now = Utc(2, 10, 5);
        Assert.Equal("Etc/UTC", clock.Before());
        Assert.Equal(["Etc/GMT-1", "Etc/UTC"], device.Sets);
        Assert.Equal(2, clock.Notes.Count);
        Assert.Equal("Etc/UTC", clock.Before()); // no change, no set
        Assert.Equal(2, device.Sets.Count);
    }

    [Fact] // a device that doesn't take the zone fails the launch
    public void AZoneThatDoesntTakeFails()
    {
        var clock = new ClockSession(10, () => Utc(2, 9, 30), new FakeZone { Sticks = false });
        Assert.Throws<ClockException>(() => clock.Before());
    }

    [Fact] // M2 (gpt): UTC 19:59 → −9 and 20:01 → +14 reach 10h on different dates; the bucket keeps the first date (−10).
           // Mutant: the hour alone validated (the date moves on).
    public void TheDateAndHourBucketIsKept()
    {
        var now = Utc(2, 19, 59);
        var clock = new ClockSession(10, () => now, null);
        Assert.Equal("Etc/GMT+9", clock.Before());
        Assert.Equal((new DateOnly(2027, 1, 2), 10), clock.Bucket);
        now = Utc(2, 20, 1);
        Assert.Equal(14, ClockFixture.OffsetHours(now, 10)); // the plain pick would move to the 3rd
        Assert.Equal("Etc/GMT+10", clock.Before());
    }

    [Fact] // a run that outlived its bucket fails against the deadline instead of launching on another date
    public void ARunPastItsBucketFails()
    {
        var now = Utc(2, 2, 30);
        var clock = new ClockSession(10, () => now, null);
        clock.Before(); // +8: the 2nd, 10:30
        now = Utc(3, 3, 0); // the 2nd at 10h would need −17
        Assert.Throws<ClockException>(() => clock.Before());
    }

    [Fact] // rev 3.8 (P5): the clock is checked once the session is ready and at every capture — a session start that
           // crosses the hour takes the app out of the bucket (a clock failure), and the retry's launch lands back in it
    public void TheClockIsCheckedAfterTheSessionStarts()
    {
        var now = Utc(2, 9, 59);
        var clock = new ClockSession(10, () => now, null);
        Assert.Equal("Etc/GMT-1", clock.Before());
        clock.Check();
        now = Utc(2, 10, 1); // the session (WDA) took two minutes
        Assert.Throws<ClockException>(() => clock.Check());
        Assert.Equal("Etc/UTC", clock.Before()); // the retry
        clock.Check();
    }

    [Fact] // the first zone found is restored at the end
    public void TheFirstZoneIsRestored()
    {
        var now = Utc(2, 9, 30);
        var device = new FakeZone { Zone = "America/New_York" };
        var clock = new ClockSession(10, () => now, device);
        clock.Before();
        now = Utc(2, 10, 5);
        clock.Before();
        clock.Restore();
        Assert.Equal("America/New_York", device.Zone);
    }
}

public class PixelControlsTests
{
    static readonly Thresholds T = new(1, 0.01, 4, 0.05);

    static MutantSpec M(string name, string oracle = "pixels", List<string>? platforms = null, List<string>? uncovered = null, Dictionary<string, string>? aliased = null) =>
        new(name, oracle, name.ToLowerInvariant(), null, "fields", "", aliased, platforms, uncovered, null);

    static PixelControls.Found F(string app, string name, string profile, bool reached = true, bool unsettled = false, bool mutated = true)
    {
        var page = RgbaImage.Solid(20, 20, 200, 200, 200);
        var port = page.Clone();
        if (mutated) for (var x = 0; x < 10; x++) port.Set(x, 3, 255, 0, 0);
        var report = new Report(new ReportHeader("c", null, DateTimeOffset.UnixEpoch, profile, null, new Dictionary<string, string>(), new Dictionary<string, string>()),
            [new MatrixCell(app, "Android", CellStatus.Failed)], [],
            [new CheckpointReport(app, "Android", "fields", "initial", [], new PixelEvidence("o.png", "p.png", "d.png", new DiffResult(false, 0, 1, 0, 0, 0), T, new PixelVerdict(false, false, false, false, false)))
                { Reached = reached, Unsettled = unsettled }],
            [], []);
        return new(app, name, report, rel => rel == "o.png" ? page : rel == "p.png" ? port : null);
    }

    [Fact] // the expected set: applies to the platform, required Caught, caught by pixels there (aliases included)
    public void TheExpectedSetComesFromTheRegistries()
    {
        var registries = new Dictionary<string, IReadOnlyList<MutantSpec>>
        {
            ["fixture"] = [M("NC-theme-dark"), M("NC-text", "text"), M("NC-interior", uncovered: ["android"]), M("NC-win", platforms: ["windows"]),
                M("NC-alias", "state", aliased: new() { ["android"] = "pixels" })],
        };
        Assert.Equal([("fixture", "NC-theme-dark"), ("fixture", "NC-alias")], PixelControls.Expected(registries, "Android"));
    }

    [Fact] // B2/M5: each expected control once, of this profile, reached, settled, caught. Mutants: a missing control skipped;
           // another profile's report used; unsettled evidence rejudged.
    public void EveryExpectedControlMustBeCleanAndCaught()
    {
        (string, string)[] expected = [("fixture", "NC-a"), ("fixture", "NC-b"), ("fixture", "NC-c"), ("fixture", "NC-d"), ("fixture", "NC-e")];
        var (margins, problems) = PixelControls.Judge(expected,
            [F("fixture", "NC-a", "P1"), F("fixture", "NC-c", "P2"), F("fixture", "NC-d", "P1", unsettled: true), F("fixture", "NC-e", "P1", mutated: false)], "P1", (_, _) => (T, null));
        Assert.Contains(problems, p => p.StartsWith("fixture/NC-b: missing"));
        Assert.Contains(problems, p => p.StartsWith("fixture/NC-c: missing in this profile (only in P2)"));
        Assert.Contains(problems, p => p.StartsWith("fixture/NC-d: unreached or unsettled"));
        Assert.Contains(problems, p => p.StartsWith("fixture/NC-e: not caught"));
        Assert.DoesNotContain(problems, p => p.StartsWith("fixture/NC-a"));
        Assert.True(margins.Single(m => m.Name == "NC-a").Caught);
        var twice = PixelControls.Judge([("fixture", "NC-a")], [F("fixture", "NC-a", "P1"), F("fixture", "NC-a", "P1")], "P1", (_, _) => (T, null));
        Assert.Contains(twice.Problems, p => p.Contains("present 2 times in this profile"));
        // rev 3.8 (N2): the same control on two profiles (a calibration run's legs) is one per profile, accepted
        var twoProfiles = PixelControls.Judge([("fixture", "NC-a")], [F("fixture", "NC-a", "P1"), F("fixture", "NC-a", "P2")], "P1", (_, _) => (T, null));
        Assert.Empty(twoProfiles.Problems);
        var unreached = PixelControls.Judge([("fixture", "NC-a")], [F("fixture", "NC-a", "P1", reached: false)], "P1", (_, _) => (T, null));
        Assert.NotEmpty(unreached.Problems);
    }

    [Fact] // minor: a margin under the ladder's 4× is flagged
    public void AThinMarginIsFlagged()
    {
        Assert.True(new ControlMargin("f", "n", true, 3.9, "").BelowLadder);
        Assert.False(new ControlMargin("f", "n", true, 4.0, "").BelowLadder);
        Assert.False(new ControlMargin("f", "n", false, 0.5, "").BelowLadder);
    }
}

public class ThemeSentinelTests
{
    static readonly SentinelSample Flat = new(0, 1);
    static SentinelSample U(double median, double uniform = 1) => new(median, uniform);
    static ThemeReading R(string cp, Theme t, double before, double after, string s = "parity_surface", double uniform = 1) => new(cp, s, t, U(before, uniform), U(after, uniform));
    static Func<string, IReadOnlyDictionary<string, double>> At(params string[] checkpoints) =>
        cp => checkpoints.Contains(cp) ? new Dictionary<string, double> { ["parity_surface"] = 40 } : new Dictionary<string, double>();

    [Fact] // a theme-invariant dark screen doesn't pass a switch to dark; a mid-grey themed screen that moves does; a
           // checkpoint where nothing was validated is invariant, never a pass. Mutant: absolute cut-offs.
    public void SentinelsAreJudgedAgainstThePreSwitchCapture()
    {
        Assert.Single(ThemeSentinels.Judge([R("theme/dark", Theme.Dark, 20, 21)], [], ["theme/dark"], At("theme/dark")).Failures);
        var midGrey = ThemeSentinels.Judge([R("theme/dark", Theme.Dark, 160, 110)], [], ["theme/dark"], At("theme/dark"));
        Assert.Empty(midGrey.Failures);
        Assert.Equal(["theme/dark"], midGrey.Passed);
        Assert.Single(ThemeSentinels.Judge([R("theme/light-again", Theme.Light, 110, 60)], [], ["theme/light-again"], At("theme/light-again")).Failures);
        var none = ThemeSentinels.Judge([R("theme/dark", Theme.Dark, 240, 20)], [], ["theme/dark", "list/list"], At());
        Assert.Equal(["theme/dark", "list/list"], none.Invariant);
        Assert.Empty(none.Passed);
    }

    [Fact] // rev 3.8 (N1/N4/P1): where a sentinel was validated, a missing reading fails — whichever side it is (both sides
           // are judged by this one function); where nothing was validated it is invariant coverage. Mutant: a miss read as
           // invariant.
    public void AMissingReadingWhereValidatedFails()
    {
        var missed = ThemeSentinels.Judge([], [new("theme/dark", "parity_surface", "no screenshot: element not interactable")], ["theme/dark"], At("theme/dark"));
        Assert.Contains("not read (no screenshot", Assert.Single(missed.Failures));
        Assert.Empty(missed.Invariant);
        Assert.Contains("not read (no reading)", Assert.Single(ThemeSentinels.Judge([], [], ["theme/dark"], At("theme/dark")).Failures));
        var neverValidated = ThemeSentinels.Judge([], [new("list/list", "parity_surface", "not found")], ["list/list"], At("theme/dark"));
        Assert.Empty(neverValidated.Failures);
        Assert.Equal(["list/list"], neverValidated.Invariant);
    }

    [Fact] // rev 3.8 (P2): the region must be ink-free; content that changes without a theme change neither validates at
           // calibration nor passes in a run. Mutant: uniformity ignored (the text-bearing region passes).
    public void ContentThatChangesWithoutTheThemeNeverValidatesOrPasses()
    {
        var text = R("theme/dark", Theme.Dark, 240, 180, uniform: 0.7); // text appeared: the median moved, the region isn't flat
        Assert.Single(ThemeSentinels.Judge([text], [], ["theme/dark"], At("theme/dark")).Failures);
        var (records, problems) = ThemeSentinels.Calibrate(["parity_surface"], Enumerable.Repeat(text, 10).ToList(), [], 10);
        Assert.Empty(records);
        Assert.Contains("not uniform", Assert.Single(problems));
        // an ink-free page surface: uniform in both, far apart
        var page = RgbaImage.Solid(40, 20, 243, 243, 243);
        Assert.Equal(1, ThemeSentinels.Sample(page).Uniform);
        var withText = page.Clone(); for (var y = 5; y < 15; y++) for (var x = 0; x < 40; x++) withText.Set(x, y, 20, 20, 20);
        Assert.True(ThemeSentinels.Sample(withText).Uniform < ThemeSentinels.UniformShare);
    }

    [Fact] // calibration: read in every session, uniform, the expected way, over the floor — recorded with its checkpoints; a
           // duplicated id is refused
    public void SentinelsAreValidatedAtCalibration()
    {
        var sessions = Enumerable.Range(0, 10).SelectMany(_ => new[] { R("theme/dark", Theme.Dark, 240, 20), R("theme/light-again", Theme.Light, 20, 238) }).ToList();
        var good = ThemeSentinels.Calibrate(["parity_surface"], sessions, [], 10);
        Assert.Empty(good.Problems);
        Assert.Equal(218, good.Records["parity_surface"].Minimum);
        Assert.Equal(["theme/dark", "theme/light-again"], good.Records["parity_surface"].Checkpoints);
        Assert.Contains("read in 9 of 10", Assert.Single(ThemeSentinels.Calibrate(["parity_surface"], sessions.Skip(1).Where(r => r.Checkpoint == "theme/dark").ToList(), [], 10).Problems));
        Assert.NotEmpty(ThemeSentinels.Calibrate(["parity_surface"], [], [], 10).Problems);
        Assert.NotEmpty(ThemeSentinels.Calibrate(["parity_surface"], Enumerable.Repeat(R("theme/dark", Theme.Dark, 20, 240), 10).ToList(), [], 10).Problems);
        Assert.NotEmpty(ThemeSentinels.Calibrate(["parity_surface"], Enumerable.Repeat(R("theme/dark", Theme.Dark, 120, 110), 10).ToList(), [], 10).Problems);
        Assert.Contains("duplicated", Assert.Single(ThemeSentinels.Calibrate(["parity_surface"], sessions, [new("theme/dark", "parity_surface", "duplicated (2 elements)")], 10).Problems));
    }

    [Fact] // rev 3.8 (N3/P4): ParityFixture is verified by identity, whatever the flags (defaults xaml, none) — a mutant-only
           // run included
    public void TheLaunchConfigurationIsExpectedByFixtureIdentity()
    {
        Assert.Equal("variant=direct;mutant=none", LaunchConfig.Describe("Direct", null));
        Assert.Equal("variant=xaml;mutant=nc-theme-dark", LaunchConfig.Expected(new Dictionary<string, string> { ["PARITY_MUTANT"] = "nc-theme-dark" }));
        Assert.Equal("variant=xaml;mutant=none", LaunchConfig.Expected(new Dictionary<string, string>()));
        Assert.True(LaunchConfig.IsFixture("com.microsoft.reactor.parityfixture"));
        // rev 3.8: the harness's ids stay outside ParityFixture's compared id formats (run 53271997980 compared fx_launch)
        var dir = new global::System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (!global::System.IO.File.Exists(global::System.IO.Path.Combine(dir!.FullName, "parity", "fixture", "manifest.json"))) dir = dir.Parent;
        var manifest = ManifestFile.Parse(global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(dir.FullName, "parity", "fixture", "manifest.json")));
        Assert.True(manifest.IsBoundItem("fx_launch")); // the control: the old name was a bound item
        Assert.False(manifest.IsBoundItem(LaunchConfig.Id));
        Assert.False(manifest.IsBoundItem("parity_surface"));
        Assert.False(LaunchConfig.IsFixture("com.companyname.WeatherTwentyOne"));
    }
}

public class RetryAssertionTests
{
    static readonly SideOutcome Clean = new(null, [], [], [], null);
    const string Sighting = "ForeignWindowException: cp: foreign window before the observation: dialog in UserNotificationCenter: “hosted-compute-agent” would like to find and connect to devices on your local network. ; ";

    [Fact] // rev 3.8 (P3): a sentinel failure, then an infrastructure sighting: no retry, so no clean retry can replace the
           // failed attempt. Mutant: the sentinel verdict judged only after the retries.
    public void ASentinelFailureIsNeverRetriedAway()
    {
        var c = Taxonomy.Classify(new ErrorEvent(Sighting, Phase.Observe, "UserNotificationCenter"), new AppState(true, false));
        var attempt = Clean with { Error = Sighting };
        Assert.True(FlowEvaluation.MayRetry(c, 0, attempt, false, []));
        Assert.False(FlowEvaluation.MayRetry(c, 0, attempt, false, ["theme/dark: sentinel parity_surface moved +0"]));
    }

    [Fact] // rev 3.8 (P5): a clock failure is retried within the budget, never over an observed assertion
    public void AClockFailureIsRetriedOnlyWithoutAnAssertion()
    {
        var clock = Clean with { Error = "ClockException: …", SetupFailure = "clock" };
        Assert.True(FlowEvaluation.MayRetryClock(0, clock, false, []));
        Assert.False(FlowEvaluation.MayRetryClock(Taxonomy.MaxRetries, clock, false, []));
        Assert.False(FlowEvaluation.MayRetryClock(0, clock with { FailedExpectations = ["x"] }, false, []));
        Assert.False(FlowEvaluation.MayRetryClock(0, clock, false, ["theme/dark: …"]));
        Assert.False(FlowEvaluation.MayRetryClock(0, Clean with { Error = "x", SetupFailure = "theme" }, false, []));
    }
}

public class CalibrationEvaluationTests
{
    [Fact] // M4/M3: calibration rejects every failed expectation of the original, as it does errors, unsettled and skipped
    public void EveryFailedExpectationFailsTheSession()
    {
        var clean = new SideOutcome(null, [], [], [], null);
        Assert.Empty(FlowEvaluation.CalibrationErrors("reset", 3, clean));
        var e = FlowEvaluation.CalibrationErrors("reset", 3, clean with { FailedExpectations = ["fx_stored.Text: expected 'none/nofile', got 'written/file'"] });
        Assert.Equal(["reset #3: expectation failed: fx_stored.Text: expected 'none/nofile', got 'written/file'"], e);
        Assert.Equal(3, FlowEvaluation.CalibrationErrors("f", 1, clean with { Error = "x", Unsettled = ["a"], Skipped = ["2:SetTheme"] }).Count);
    }
}
