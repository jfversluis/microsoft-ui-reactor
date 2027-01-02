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
        Assert.Null(SentinelRegion.Check(new(12, 120, 369, 32), 1107, 96, 3, Screen, Chrome));

    [Fact] // a 2×2 sample: too small, however uniform. Mutant: the size floor dropped
    public void ATinySampleIsAMiss()
    {
        Assert.Contains("under", SentinelRegion.Check(new(12, 120, 2, 2), 2, 2, 1, Screen, Chrome));
        Assert.Contains("under", SentinelRegion.Check(new(12, 120, 369, 6), 1107, 18, 3, Screen, Chrome)); // under 24 px high
        Assert.Contains("half", SentinelRegion.Check(new(12, 120, 150, 32), 450, 96, 3, Screen, Chrome));  // under half the width
    }

    [Fact] // clipped: the screenshot isn't the element's bounds at a device scale (below the fold, or under a scroller's edge).
           // Mutant: the size-at-scale check dropped
    public void AClippedSampleIsAMiss()
    {
        Assert.Contains("clipped", SentinelRegion.Check(new(12, 120, 369, 32), 1107, 40, 3, Screen, Chrome));
        Assert.Contains("clipped", SentinelRegion.Check(new(12, 120, 369, 32), 1107, 94, 3, Screen, Chrome)); // 2 px short: fractional clipping
        Assert.Contains("inside", SentinelRegion.Check(new(12, 840, 369, 32), 1107, 96, 3, Screen, Chrome)); // past the screen's edge
    }

    [Fact] // a band under the tab bar follows the chrome's theme, not the page's. Mutant: chrome not excluded
    public void ASampleUnderTheChromeIsAMiss()
    {
        Assert.Contains("chrome", SentinelRegion.Check(new(12, 760, 369, 32), 1107, 96, 3, Screen, Chrome));
        Assert.Contains("chrome", SentinelRegion.Check(new(12, 40, 369, 32), 1107, 96, 3, Screen, Chrome));
    }
}

public class SentinelScaleTests
{
    static readonly Rect Screen = new(0, 0, 393, 852);

    [Fact] // rev 3.10 (R39-1): the scale comes from the platform, not the sample — a 2× capture judged at the device's 3× is a
           // miss, however self-consistent. Mutants: the scale inferred from the sample; an unknown scale accepted
    public void TheScaleIsTheDevicesNotTheSamples()
    {
        Assert.Null(SentinelRegion.Check(new(12, 120, 369, 32), 738, 64, 2, Screen, []));
        Assert.Contains("device scale 3", SentinelRegion.Check(new(12, 120, 369, 32), 738, 64, 3, Screen, []));
        Assert.Contains("device scale 1", SentinelRegion.Check(new(12, 120, 369, 32), 1107, 96, 1, Screen, []));
        Assert.Contains("unknown", SentinelRegion.Check(new(12, 120, 369, 32), 1107, 96, null, Screen, []));
        Assert.Null(SentinelRegion.Check(new(12, 120, 369, 32), 1108, 95, 3, Screen, [])); // within ±1 px
    }
}

public class ChromeExtractionTests
{
    static string Data(string name) => global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(AppContext.BaseDirectory, "TestData", name));

    static Chrome.Layout L(PlatformKind p, string file)
    {
        var (layout, error) = Chrome.Extract(p, Data(file));
        Assert.Null(error);
        return layout!;
    }

    [Fact] // recorded Android source: the screen, the app bar and the top tabs
    public void AndroidFromARecordedSource()
    {
        var l = L(PlatformKind.Android, "android-nav-level1.xml");
        Assert.Equal(new Rect(0, 0, 1080, 2400), l.Content);
        Assert.Contains(new Rect(0, 0, 1080, 409), l.Bars);
        Assert.Contains(new Rect(0, 283, 1080, 126), l.Bars);
    }

    [Fact] // recorded iOS source: the window, the tab and navigation bars; the full-window "Toolbar" wrapper is not chrome
    public void IosFromARecordedSource()
    {
        var l = L(PlatformKind.Ios, "ios-nav-level1.xml");
        Assert.Equal(new Rect(0, 0, 402, 874), l.Content);
        Assert.Contains(new Rect(0, 791, 402, 83), l.Bars);
        Assert.Contains(new Rect(0, 62, 402, 54), l.Bars);
        Assert.DoesNotContain(l.Bars, b => b.H >= 874 / 2.0);
    }

    [Fact] // recorded Mac Catalyst source (ParityFixture's fields page): the window, its 31-pt title bar and the tab bar
    public void MacFromARecordedSource()
    {
        var l = L(PlatformKind.MacCatalyst, "mac-fixture-initial.xml");
        Assert.Equal(new Rect(0, 31, 1024, 674), l.Content);
        Assert.Contains(new Rect(0, 31, 1024, 31), l.Bars);  // the title bar
        Assert.Contains(l.Bars, b => b.Y == 650 && b.H == 56); // the tab bar
        // a sentinel right under the title bar, over the page, counts; one across the title bar doesn't
        Assert.Null(SentinelRegion.Check(new(9, 89, 1006, 32), 1006, 32, 1, l.Content, l.Bars));
        Assert.Contains("chrome", SentinelRegion.Check(new(9, 50, 1006, 32), 1006, 32, 1, l.Content, l.Bars));
    }

    [Fact] // rev 3.10 (R39-2): recorded Windows source — the title row (AppTitle, caption controls), the NavigationView tabs
           // (TabItem, Microsoft.UI.Xaml.Controls.NavigationViewItem) and the command bar, as rows of the window.
           // Mutant: the old //Tab and 'NavigationViewItem' selector (the tabs escaped)
    public void WindowsFromARecordedSource()
    {
        var l = L(PlatformKind.Windows, "windows-nav-level1.xml");
        Assert.Equal(new Rect(8, 8, 1024, 720), l.Content);
        Assert.Contains(new Rect(8, 16, 1024, 16), l.Bars); // AppTitle's row
        Assert.Contains(new Rect(8, 42, 1024, 44), l.Bars); // a tab item's row
        Assert.Contains(new Rect(8, 55, 1024, 19), l.Bars); // the command bar's row
        Assert.Contains("chrome", SentinelRegion.Check(new(20, 60, 1000, 32), 1000, 32, 1, l.Content, l.Bars));
        Assert.Null(SentinelRegion.Check(new(20, 136, 1000, 32), 1000, 32, 1, l.Content, l.Bars));
    }
}

public class ChromeMetadataTests
{
    static Dictionary<string, object> Bar(bool visible, double y, double h) => new() { ["visible"] = visible, ["x"] = 0, ["y"] = y, ["width"] = 1080, ["height"] = h };

    [Fact] // rev 3.10 (R39-3): Android's system bars must be described; missing or malformed is a miss, never "no chrome"
    public void AndroidSystemBarsAreRequired()
    {
        var ok = ChromeMetadata.AndroidSystemBars(new Dictionary<string, object> { ["statusBar"] = Bar(true, 0, 63), ["navigationBar"] = Bar(false, 2337, 63) });
        Assert.Null(ok.Error);
        Assert.Equal([new Rect(0, 0, 1080, 63)], ok.Bars); // the hidden bar described, not chrome
        Assert.NotNull(ChromeMetadata.AndroidSystemBars(null).Error);
        Assert.NotNull(ChromeMetadata.AndroidSystemBars(new Dictionary<string, object> { ["statusBar"] = Bar(true, 0, 63) }).Error);
        Assert.NotNull(ChromeMetadata.AndroidSystemBars(new Dictionary<string, object> { ["statusBar"] = new Dictionary<string, object> { ["x"] = "a" }, ["navigationBar"] = Bar(true, 2337, 63) }).Error);
    }

    [Fact] // iOS's status bar and scale must be described
    public void IosScreenInfoIsRequired()
    {
        var ok = ChromeMetadata.IosScreen(new Dictionary<string, object> { ["scale"] = 3L, ["statusBarSize"] = new Dictionary<string, object> { ["width"] = 402L, ["height"] = 62L } });
        Assert.Null(ok.Error);
        Assert.Equal(3, ok.Scale);
        Assert.Equal(new Rect(0, 0, 402, 62), ok.StatusBar);
        Assert.NotNull(ChromeMetadata.IosScreen(null).Error);
        Assert.NotNull(ChromeMetadata.IosScreen(new Dictionary<string, object> { ["scale"] = 3L }).Error);
        Assert.NotNull(ChromeMetadata.IosScreen(new Dictionary<string, object> { ["statusBarSize"] = new Dictionary<string, object> { ["width"] = 402L, ["height"] = 62L } }).Error);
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
