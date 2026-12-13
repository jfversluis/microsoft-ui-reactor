namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 §5.4 "Diff engine" and "Thresholds". Each test names the mutant it must catch.
public class PixelDiffTests
{
    static RgbaImage Grey(int w = 20, int h = 20) => RgbaImage.Solid(w, h, 100, 100, 100);

    [Fact] // mutant: a comparator that returns equal
    public void IdenticalImagesHaveNoDifference()
    {
        var r = PixelDiff.Diff(Grey(), Grey(), 0);
        Assert.Equal(0, r.DiffPixels);
        Assert.Equal(400, r.ComparedPixels);
        var changed = Grey(); changed.Set(3, 4, 200, 100, 100);
        Assert.Equal(1, PixelDiff.Diff(Grey(), changed, 0).DiffPixels); // positive control
    }

    [Fact] // mutant: `>=` for `>` at the tolerance
    public void ToleranceIsExclusive()
    {
        var b = Grey(); b.Set(1, 1, 110, 100, 100);
        Assert.Equal(0, PixelDiff.Diff(Grey(), b, 10).DiffPixels);
        Assert.Equal(1, PixelDiff.Diff(Grey(), b, 9).DiffPixels);
    }

    [Fact] // mutant: the mask applied after counting
    public void MaskedChangesAreNotCounted()
    {
        var b = Grey(); b.Set(5, 5, 0, 0, 0);
        Assert.Equal(0, PixelDiff.Diff(Grey(), b, 0, [new PixelRect(4, 4, 3, 3)]).DiffPixels);
        Assert.Equal(1, PixelDiff.Diff(Grey(), b, 0, [new PixelRect(10, 10, 3, 3)]).DiffPixels); // the same change outside
        Assert.Equal(391, PixelDiff.Diff(Grey(), b, 0, [new PixelRect(4, 4, 3, 3)]).ComparedPixels);
    }

    [Fact] // mutant: 4-connectivity (R3's positive control: the two rules give different answers here)
    public void ClustersAreEightConnected()
    {
        var b = Grey(); b.Set(2, 2, 0, 0, 0); b.Set(3, 3, 0, 0, 0); // diagonal neighbours
        var r = PixelDiff.Diff(Grey(), b, 0);
        Assert.Equal(2, r.DiffPixels);
        Assert.Equal(2, r.MaxCluster); // 4-connected would say 1
        var apart = Grey(); apart.Set(2, 2, 0, 0, 0); apart.Set(4, 4, 0, 0, 0);
        Assert.Equal(1, PixelDiff.Diff(Grey(), apart, 0).MaxCluster);
    }

    [Fact] // mutant: alpha ignored
    public void AlphaOnlyDifferencesCount()
    {
        var b = Grey(); b.Set(0, 0, 100, 100, 100, 128);
        Assert.Equal(1, PixelDiff.Diff(Grey(), b, 0).DiffPixels);
    }

    [Fact]
    public void SizeMismatchFails()
    {
        var r = PixelDiff.Diff(Grey(20, 20), Grey(20, 21), 0);
        Assert.True(r.SizeMismatch);
        Assert.False(PixelDiff.Judge(r, new Thresholds(0, 100, 1000, 255)).Passed);
    }

    [Fact] // mutant: the mean branch dropped (a low-contrast global shift under tol, R8's L4)
    public void GlobalShiftUnderToleranceIsCaughtByTheMeanBranch()
    {
        var shifted = RgbaImage.Solid(20, 20, 106, 100, 100);
        var r = PixelDiff.Diff(Grey(), shifted, 16);
        Assert.Equal(0, r.DiffPixels);
        Assert.Equal(2.0, r.MeanDelta, 3);
        var v = PixelDiff.Judge(r, new Thresholds(16, 0.01, 4, 0.5));
        Assert.False(v.Passed);
        Assert.True(v.MeanExceeded);
        Assert.False(v.PctExceeded || v.BlobExceeded);
    }

    public static TheoryData<double, int, double, bool, bool, bool> Branches => new()
    {
        // pct, cluster, mean -> which branch fails alone
        { 0.5, 1, 0.0, true, false, false },
        { 0.0, 9, 0.0, false, true, false },
        { 0.0, 1, 0.6, false, false, true },
    };

    [Theory] // mutants: `or` for `and` (a branch ignored); a dropped branch
    [MemberData(nameof(Branches))]
    public void EachBranchFailsAlone(double pct, int cluster, double mean, bool pctFails, bool blobFails, bool meanFails)
    {
        var t = new Thresholds(0, 0.25, 8, 0.5);
        var r = new DiffResult(false, (int)Math.Round(pct * 100), 10000, cluster, mean, 255);
        var v = PixelDiff.Judge(r, t);
        Assert.False(v.Passed);
        Assert.Equal((pctFails, blobFails, meanFails), (v.PctExceeded, v.BlobExceeded, v.MeanExceeded));
    }

    [Fact] // mutant: `<` for `<=` at a threshold
    public void ThresholdsAreInclusive()
    {
        var t = new Thresholds(0, 0.25, 8, 0.5);
        Assert.True(PixelDiff.Judge(new DiffResult(false, 25, 10000, 8, 0.5, 9), t).Passed);
        Assert.False(PixelDiff.Judge(new DiffResult(false, 26, 10000, 8, 0.5, 9), t).Passed);
    }

    [Fact]
    public void PngRoundTripsThroughTheManagedCodec()
    {
        var img = Grey(7, 5); img.Set(2, 3, 1, 2, 3, 4);
        var path = global::System.IO.Path.Combine(global::System.IO.Path.GetTempPath(), $"parity-{Guid.NewGuid():N}.png");
        try
        {
            img.SavePng(path);
            var back = RgbaImage.Load(path);
            Assert.Equal(img.Pixels, back.Pixels);
        }
        finally { File.Delete(path); }
    }
}

public class WindowsCaptureTests
{
    [Fact] // PX1/N10 on the recorded hosted-Windows source: an 8 px frame, the caption row to y 32 → client 752×479 at (8, 32)
    public void TheClientCropExcludesFrameAndCaption()
    {
        var xml = global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(AppContext.BaseDirectory, "TestData", "windows-fixture-initial.xml"));
        var c = WindowsCapture.ClientCrop(xml)!;
        Assert.Equal(new PixelRect(8, 32, 752, 479), c.Client);
        Assert.Equal((32, 8), (c.CaptionBottom, c.FrameInset));
    }
}
