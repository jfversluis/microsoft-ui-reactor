namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 §4 and §5.4 "Calibration".
public class CalibrationTests
{
    static Calibration.CheckpointMax C(string n, double pct, int cluster = 0, double mean = 0) => new(n, pct, cluster, mean);

    [Fact] // mutant: a pure 10 × median rule, vacuous at a zero median (T8)
    public void ZeroMedianStillHasAFiniteFloorDerivedLimit()
    {
        var median = C("m", 0);
        Assert.True(Calibration.IsUnstable(C("noisy", 5 * Calibration.FloorPct), median));
        Assert.False(Calibration.IsUnstable(C("quiet", 2 * Calibration.FloorPct), median));
        Assert.True(Calibration.IsUnstable(C("blob", 0, 5 * Calibration.FloorBlob), median));
        Assert.True(Calibration.IsUnstable(C("mean", 0, 0, 5 * Calibration.FloorMean), median));
    }

    [Fact] // mutant: the 10 × median branch dropped
    public void NonZeroMedianScalesTheLimit()
    {
        var median = C("m", 0.1);
        Assert.False(Calibration.IsUnstable(C("a", 0.9), median));
        Assert.True(Calibration.IsUnstable(C("b", 1.1), median));
    }

    static IReadOnlyDictionary<string, IReadOnlyList<Calibration.PairStat>> Stats(params (string Cp, Calibration.PairStat[] Pairs)[] cps) =>
        cps.ToDictionary(c => c.Cp, c => (IReadOnlyList<Calibration.PairStat>)c.Pairs);

    [Fact] // mutants: floors dropped; outliers absorbed into the thresholds
    public void DeriveExcludesOutliersAndAppliesFloors()
    {
        var quiet = Enumerable.Repeat(new Calibration.PairStat(0, 0, 0), 45).ToArray();
        var noisy = Enumerable.Repeat(new Calibration.PairStat(2.0, 300, 3), 45).ToArray();
        var at0 = Stats(("a", quiet), ("b", quiet), ("c", quiet), ("animated", noisy));
        var r = Calibration.Derive(new Dictionary<int, IReadOnlyDictionary<string, IReadOnlyList<Calibration.PairStat>>> { [0] = at0 });
        Assert.Null(r.Failure);
        Assert.Equal(["animated"], r.Unstable);
        Assert.Equal(new Thresholds(0, Calibration.FloorPct, Calibration.FloorBlob, Calibration.FloorMean), r.Thresholds);
    }

    [Fact]
    public void DerivePicksTheSmallestToleranceWithNinetyNinePercentIdentical()
    {
        var noisyAt0 = Enumerable.Repeat(new Calibration.PairStat(0.002, 2, 0.01), 45).ToArray();
        var cleanAt3 = Enumerable.Repeat(new Calibration.PairStat(0, 0, 0.004), 45).ToArray();
        var r = Calibration.Derive(new Dictionary<int, IReadOnlyDictionary<string, IReadOnlyList<Calibration.PairStat>>>
        {
            [0] = Stats(("a", noisyAt0), ("b", noisyAt0)),
            [3] = Stats(("a", cleanAt3), ("b", cleanAt3)),
        });
        Assert.Equal(3, r.Tolerances["a"]);
        Assert.Equal(0, r.Thresholds!.Tol); // the base, for a checkpoint the book doesn't know (rev 3.11)
        Assert.Equal(Calibration.FloorMean, r.Thresholds.MaxMean);
    }

    [Fact]
    public void DeriveFailsWhenNoToleranceSettles()
    {
        var noisy = Enumerable.Repeat(new Calibration.PairStat(0.002, 2, 0.01), 45).ToArray();
        var r = Calibration.Derive(new Dictionary<int, IReadOnlyDictionary<string, IReadOnlyList<Calibration.PairStat>>> { [0] = Stats(("a", noisy), ("b", noisy)) });
        Assert.Null(r.Thresholds);
        Assert.NotNull(r.Failure);
    }

    [Fact] // rev 3.6: the positive control at the calibrated tol — a control whose change is at or under tol drops to not
           // caught (calibration then fails the profile); one over it is caught with its margin; a size mismatch is no
           // evidence. Mutants: judging at tol 0; a size mismatch counted as caught.
    public void PixelControlsAreRejudgedAtTheCalibratedTolerance()
    {
        var page = RgbaImage.Solid(40, 40, 200, 200, 200);
        var red = page.Clone(); for (var x = 0; x < 20; x++) red.Set(x, 5, 255, 0, 0);          // 20 px, Δ200
        var faint = page.Clone(); for (var x = 0; x < 20; x++) faint.Set(x, 5, 202, 200, 200);  // 20 px, Δ2
        var t = new Thresholds(2, 0.01, 4, 0.05);
        var caught = ControlMargins.Judge("fixture", "NC-theme-dark", [("theme/dark", ControlMargins.Margin(page, red, t))]);
        Assert.True(caught.Caught);
        Assert.Equal(125, caught.Margin, 3); // the largest branch: 1.25 % of pixels against 0.01 %
        var lost = ControlMargins.Judge("fixture", "NC-faint", [("fields/initial", ControlMargins.Margin(page, faint, t))]);
        Assert.False(lost.Caught);
        Assert.True(ControlMargins.Judge("fixture", "NC-faint", [("fields/initial", ControlMargins.Margin(page, faint, t with { Tol = 0 }))]).Caught);
        Assert.False(ControlMargins.Judge("fixture", "NC-size", [("x", ControlMargins.Margin(page, RgbaImage.Solid(40, 41, 0, 0, 0), t))]).Caught);
        Assert.False(ControlMargins.Judge("fixture", "NC-none", []).Caught);
    }

    [Fact] // mutant: the 4× separation unchecked
    public void LadderRungMustExceedAThresholdFourfold()
    {
        var t = new Thresholds(0, 0.01, 4, 0.05);
        Assert.True(Calibration.RungClears(new DiffResult(false, 1, 10000, 17, 0, 9), t));
        Assert.False(Calibration.RungClears(new DiffResult(false, 1, 10000, 15, 0, 9), t));
    }
}

public class NoiseTableTests
{
    static List<RgbaImage> Flicker(int delta, int pixels) => Enumerable.Range(0, 10).Select(i =>
    {
        var m = RgbaImage.Solid(32, 32, 50, 50, 50);
        if (i % 2 == 1) for (var k = 0; k < pixels; k++) m.Set(k % 32, k / 32, (byte)(50 + delta), 50, 50);
        return m;
    }).ToList();

    [Fact] // §4.1/4.3: identical captures calibrate to tol 0 and the floors; a 1-px, Δ2 flicker needs tol 2 and is recorded as
           // absorbed; a 10-capture checkpoint gives 45 pairs. Mutant: pairs only adjacent (9), or one tolerance for all.
    public void AllPairsAtEveryTolerance()
    {
        var steady = Enumerable.Range(0, 10).Select(_ => RgbaImage.Solid(32, 32, 50, 50, 50)).ToList();
        var t = NoiseTable.Build(new Dictionary<string, IReadOnlyList<RgbaImage>> { ["a"] = steady, ["b"] = Flicker(2, 1) });
        Assert.Equal(45, t[0]["a"].Count);
        Assert.Equal(25, t[0]["b"].Count(p => p.Pct > 0)); // 5 odd × 5 even pairs differ
        Assert.All(t[2]["b"], p => Assert.Equal(0, p.Pct));
        var r = Calibration.Derive(t);
        Assert.Null(r.Failure);
        Assert.Equal((0, 2), (r.Tolerances["a"], r.Tolerances["b"]));
        Assert.Equal(Calibration.FloorPct, r.Thresholds!.MaxPct);
        Assert.Equal([new Calibration.Absorbed("b", 1, 2) { Tol = 2 }], r.Absorbed);
    }

    [Fact] // rev 3.6 (§4.2): a large blob under the tolerance the platform needs (iOS 27's tab bar, 262 px at Δ2) is stable,
           // recorded as absorbed; the same blob at Δ8, above the cap of 3, is unstable and never absorbed. Mutants: stability
           // judged at tol 0 (the Δ2 blob unstable); the cap raised (the Δ8 blob absorbed).
    public void StabilityIsJudgedAtTheCappedTolerance()
    {
        var steady = Enumerable.Range(0, 10).Select(_ => RgbaImage.Solid(32, 32, 50, 50, 50)).ToList();
        var soft = Calibration.Derive(NoiseTable.Build(new Dictionary<string, IReadOnlyList<RgbaImage>> { ["a"] = steady, ["tabbar"] = Flicker(2, 262) }));
        Assert.Null(soft.Failure);
        Assert.Empty(soft.Unstable);
        Assert.Equal(2, soft.StabilityTol);
        Assert.Equal(2, soft.Tolerances["tabbar"]);
        Assert.Equal([new Calibration.Absorbed("tabbar", 262, 2) { Tol = 2 }], soft.Absorbed);

        var hard = Calibration.Derive(NoiseTable.Build(new Dictionary<string, IReadOnlyList<RgbaImage>>
            { ["a"] = steady, ["c"] = steady, ["d"] = steady, ["tabbar"] = Flicker(8, 262) }));
        Assert.Equal(["tabbar"], hard.Unstable);
        Assert.Equal(new Calibration.UnstableCheckpoint("tabbar", 262, 8, $"no tolerance up to 3 leaves 99 % of its pairs identical"), Assert.Single(hard.UnstableDetail));
        Assert.Equal(0, hard.StabilityTol);
        Assert.Equal(0, hard.Thresholds!.Tol);
        Assert.Empty(hard.Absorbed);
        Assert.Equal(3, Thresholds.TolCap);
    }
}

public class ClockFixtureTests
{
    [Theory] // the local hour lands on the target, whatever the UTC hour; the Etc sign is inverted
    [InlineData(3, 10, 7, "Etc/GMT-7")]
    [InlineData(20, 10, 14, "Etc/GMT-14")]
    [InlineData(23, 10, 11, "Etc/GMT-11")]
    [InlineData(22, 10, 12, "Etc/GMT-12")]
    [InlineData(1, 10, 9, "Etc/GMT-9")]
    [InlineData(21, 8, 11, "Etc/GMT-11")]
    [InlineData(0, 15, -9, "Etc/GMT+9")]
    [InlineData(10, 10, 0, "Etc/UTC")]
    public void TheOffsetPutsTheClockOnTheTargetHour(int utcHour, int target, int offset, string zone)
    {
        var utc = new DateTime(2027, 1, 1, utcHour, 37, 0, DateTimeKind.Utc);
        Assert.Equal(offset, ClockFixture.OffsetHours(utc, target));
        Assert.Equal(zone, ClockFixture.IanaZone(offset));
        Assert.Equal(target, utc.AddHours(offset).Hour);
    }

    [Fact] // every offset the fixture can pick has a Windows zone at that offset today, without daylight saving
    public void EveryOffsetHasAFixedWindowsZone()
    {
        for (var h = -12; h <= 14; h++)
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(ClockFixture.WindowsZone(h));
            Assert.Equal(TimeSpan.FromHours(h), zone.GetUtcOffset(DateTime.UtcNow));
            Assert.Equal(TimeSpan.FromHours(h), zone.GetUtcOffset(DateTime.UtcNow.AddMonths(6)));
        }
    }

    [Fact] // §4.1: a profile is recorded only with all three control apps (runs 53210097334, 53220181446 recorded ParityFixture alone)
    public void AProfileNeedsEveryControlApp()
    {
        Assert.Empty(Calibration.MissingApps(["weathertwentyone", "fixture", "calculator", "fixture"], GateChecks.MandatoryApps));
        Assert.Equal(["calculator", "weathertwentyone"], Calibration.MissingApps(["fixture"], GateChecks.MandatoryApps));
    }
}
