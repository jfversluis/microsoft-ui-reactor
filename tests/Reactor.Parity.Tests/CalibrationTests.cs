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
        Assert.Equal(3, r.Thresholds!.Tol);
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
    [Fact] // §4.1/4.3: identical captures calibrate to tol 0 and the floors; a 1-px, Δ8 flicker needs tol 8; a 10-capture
           // checkpoint gives 45 pairs. Mutant: pairs only adjacent (9), or one tolerance for all.
    public void AllPairsAtEveryTolerance()
    {
        var steady = Enumerable.Range(0, 10).Select(_ => RgbaImage.Solid(16, 16, 50, 50, 50)).ToList();
        var flicker = Enumerable.Range(0, 10).Select(i => { var m = RgbaImage.Solid(16, 16, 50, 50, 50); if (i % 2 == 1) m.Set(3, 3, 58, 50, 50); return m; }).ToList();
        var t = NoiseTable.Build(new Dictionary<string, IReadOnlyList<RgbaImage>> { ["a"] = steady, ["b"] = flicker });
        Assert.Equal(45, t[0]["a"].Count);
        Assert.Equal(25, t[0]["b"].Count(p => p.Pct > 0)); // 5 odd × 5 even pairs differ
        Assert.All(t[8]["b"], p => Assert.Equal(0, p.Pct));
        var r = Calibration.Derive(t);
        Assert.Null(r.Failure);
        Assert.Equal(8, r.Thresholds!.Tol);
        Assert.Equal(Calibration.FloorPct, r.Thresholds.MaxPct);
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
