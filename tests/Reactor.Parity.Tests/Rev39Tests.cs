namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 rev 3.9: the sentinel's region, the clock around a capture, the sentinel records' authority, fixture identity.
public class SentinelRegionTests
{
    static readonly Rect Screen = new(0, 0, 393, 852);          // an iPhone, points
    static readonly Rect TabBar = new(0, 769, 393, 83);
    static readonly Rect StatusBar = new(0, 0, 393, 54);
    static readonly Rect[] Chrome = [TabBar, StatusBar];

    [Fact] // the page surface at the top, whole, at 3×: counts
    public void AWholeVisibleSurfaceCounts() =>
        Assert.Null(SentinelRegion.Check(new(12, 120, 369, 32), 1107, 96, Screen, Chrome));

    [Fact] // a 2×2 sample: too small, however uniform. Mutant: the size floor dropped
    public void ATinySampleIsAMiss()
    {
        Assert.Contains("under", SentinelRegion.Check(new(12, 120, 2, 2), 2, 2, Screen, Chrome));
        Assert.Contains("under", SentinelRegion.Check(new(12, 120, 369, 6), 1107, 18, Screen, Chrome)); // under 24 px high
        Assert.Contains("half", SentinelRegion.Check(new(12, 120, 150, 32), 450, 96, Screen, Chrome));  // under half the width
    }

    [Fact] // clipped: the screenshot isn't the element's bounds at a device scale (below the fold, or under a scroller's edge).
           // Mutant: the size-at-scale check dropped
    public void AClippedSampleIsAMiss()
    {
        Assert.Contains("clipped", SentinelRegion.Check(new(12, 120, 369, 32), 1107, 40, Screen, Chrome));
        Assert.Contains("inside", SentinelRegion.Check(new(12, 840, 369, 32), 1107, 96, Screen, Chrome)); // past the screen's edge
    }

    [Fact] // a band under the tab bar follows the chrome's theme, not the page's. Mutant: chrome not excluded
    public void ASampleUnderTheChromeIsAMiss()
    {
        Assert.Contains("chrome", SentinelRegion.Check(new(12, 760, 369, 32), 1107, 96, Screen, Chrome));
        Assert.Contains("chrome", SentinelRegion.Check(new(12, 40, 369, 32), 1107, 96, Screen, Chrome));
    }
}

public class ClockBracketTests
{
    [Fact] // the fake clock crosses the hour during the settle: the capture is a clock failure, not a kept capture.
           // Mutant: the check only before the capture
    public void ACaptureThatCrossesTheHourFails()
    {
        var now = new DateTime(2027, 1, 2, 9, 59, 50, DateTimeKind.Utc);
        var clock = new ClockSession(10, () => now, null);
        clock.Before(); // +1: 10:59:50 local
        var kept = false;
        Assert.Throws<ClockException>(() => ClockBracket.Capture(clock.Check, () => { now = now.AddSeconds(20); kept = true; return 1; }));
        Assert.True(kept); // the capture ran, and was refused after it
        now = new DateTime(2027, 1, 2, 9, 59, 0, DateTimeKind.Utc);
        var clock2 = new ClockSession(10, () => now, null);
        clock2.Before();
        Assert.Equal(2, ClockBracket.Capture(clock2.Check, () => 2));
    }
}

public class SentinelAuthorityTests
{
    static ThresholdsEntry E(IReadOnlyDictionary<string, SentinelRecord> s) =>
        new("P1", "Android", "42", new Dictionary<string, string> { ["device"] = "pixel" }, new Thresholds(0, 0.01, 4, 0.05)) { ThemeSentinels = s };

    static readonly IReadOnlyDictionary<string, SentinelRecord> Branch = new Dictionary<string, SentinelRecord>
        { ["fixture:parity_surface"] = new(200, ["theme/dark", "theme/light-again"]) };

    static IReadOnlyList<string> Check(IReadOnlyDictionary<string, SentinelRecord> book) =>
        GateChecks.BookMatchesBranch(ThresholdsBook.Load(ThresholdsBook.Save([E(book)])), p => p == "P1" ? E(Branch) : null, ["P1"]);

    [Fact] // rev 3.9 (R38-3): the sentinel records are part of the authority check. Mutant: only the thresholds compared
    public void TheSentinelRecordsMustMatchTheBranch()
    {
        Assert.Empty(Check(Branch));
        Assert.NotEmpty(Check(new Dictionary<string, SentinelRecord> { ["fixture:parity_surface"] = new(150, ["theme/dark", "theme/light-again"]) }));
        Assert.NotEmpty(Check(new Dictionary<string, SentinelRecord> { ["fixture:parity_surface"] = new(200, ["theme/dark"]) }));
        Assert.NotEmpty(Check(new Dictionary<string, SentinelRecord>()));
    }
}

public class Rev39MinorTests
{
    [Fact] // ParityFixture's flows mean verification even under another bundle id
    public void FixtureFlowsForceTheLaunchCheck()
    {
        Assert.True(LaunchConfig.MustVerify(true, "com.example.other"));
        Assert.True(LaunchConfig.MustVerify(false, LaunchConfig.FixtureBundle));
        Assert.False(LaunchConfig.MustVerify(false, "com.companyname.WeatherTwentyOne"));
    }

    sealed class Zone : IZoneDevice
    {
        public string Z = "America/New_York";
        public bool Sticks = true;
        public string ZoneFor(int o) => ClockFixture.IanaZone(o);
        public string Current() => Z;
        public void Set(string z) { if (Sticks || z != "America/New_York") Z = z; }
    }

    [Fact] // Restore reads the zone back
    public void ARestoreThatDoesntTakeFails()
    {
        var dev = new Zone { Sticks = false };
        var clock = new ClockSession(10, () => new DateTime(2027, 1, 2, 9, 30, 0, DateTimeKind.Utc), dev);
        clock.Before();
        Assert.Throws<ClockException>(() => clock.Restore());
        var ok = new Zone();
        var clock2 = new ClockSession(10, () => new DateTime(2027, 1, 2, 9, 30, 0, DateTimeKind.Utc), ok);
        clock2.Before();
        clock2.Restore();
        Assert.Equal("America/New_York", ok.Z);
    }
}
