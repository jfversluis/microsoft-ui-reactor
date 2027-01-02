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
            [F("fixture", "NC-a", "P1"), F("fixture", "NC-c", "P2"), F("fixture", "NC-d", "P1", unsettled: true), F("fixture", "NC-e", "P1", mutated: false)], "P1", T);
        Assert.Contains(problems, p => p.StartsWith("fixture/NC-b: missing"));
        Assert.Contains(problems, p => p.StartsWith("fixture/NC-c: of profile P2"));
        Assert.Contains(problems, p => p.StartsWith("fixture/NC-d: unreached or unsettled"));
        Assert.Contains(problems, p => p.StartsWith("fixture/NC-e: not caught"));
        Assert.DoesNotContain(problems, p => p.StartsWith("fixture/NC-a"));
        Assert.True(margins.Single(m => m.Name == "NC-a").Caught);
        var twice = PixelControls.Judge([("fixture", "NC-a")], [F("fixture", "NC-a", "P1"), F("fixture", "NC-a", "P1")], "P1", T);
        Assert.Contains(twice.Problems, p => p.Contains("present 2 times"));
        var unreached = PixelControls.Judge([("fixture", "NC-a")], [F("fixture", "NC-a", "P1", reached: false)], "P1", T);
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
    static ThemeReading R(string cp, Theme t, double before, double after, string s = "fx_status") => new(cp, s, t, before, after);

    [Fact] // M1/M3: a theme-invariant dark screen doesn't pass a switch to dark (it didn't move); a mid-grey themed screen
           // that moves does (the absolute cut-offs had it the other way round); a checkpoint with no validated sentinel is
           // invariant coverage, never a pass. Mutants: absolute cut-offs; an unvalidated sentinel judged.
    public void SentinelsAreJudgedAgainstThePreSwitchCapture()
    {
        double? Min(string s) => s == "fx_status" ? 40 : null;
        var invariantDark = ThemeSentinels.Judge([R("dark", Theme.Dark, 20, 21)], ["dark"], Min);
        Assert.Single(invariantDark.Failures);
        var midGrey = ThemeSentinels.Judge([R("dark", Theme.Dark, 160, 110)], ["dark"], Min);
        Assert.Empty(midGrey.Failures);
        Assert.Equal(["dark"], midGrey.Passed);
        var wrongWay = ThemeSentinels.Judge([R("light-again", Theme.Light, 110, 60)], ["light-again"], Min);
        Assert.Single(wrongWay.Failures);
        var none = ThemeSentinels.Judge([R("dark", Theme.Dark, 240, 20, "other")], ["dark", "list"], Min);
        Assert.Equal(["dark", "list"], none.Invariant);
        Assert.Empty(none.Passed);
    }

    [Fact] // calibration: every declared sentinel read, moving the right way every time, by at least the floor
    public void SentinelsAreValidatedAtCalibration()
    {
        var good = ThemeSentinels.Calibrate(["fx_status"], [R("dark", Theme.Dark, 240, 20), R("light-again", Theme.Light, 20, 238)]);
        Assert.Empty(good.Problems);
        Assert.Equal(218, good.Minimum["fx_status"]);
        Assert.NotEmpty(ThemeSentinels.Calibrate(["fx_status"], []).Problems);
        Assert.NotEmpty(ThemeSentinels.Calibrate(["fx_status"], [R("dark", Theme.Dark, 20, 240)]).Problems);
        Assert.NotEmpty(ThemeSentinels.Calibrate(["fx_status"], [R("dark", Theme.Dark, 120, 110)]).Problems);
    }

    [Fact]
    public void TheLaunchConfigurationIsDescribedAsTheFixtureWritesIt()
    {
        Assert.Equal("variant=direct;mutant=none", LaunchConfig.Describe("Direct", null));
        Assert.Equal("variant=xaml;mutant=nc-theme-dark", LaunchConfig.Describe("xaml", " NC-Theme-Dark "));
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
