namespace Microsoft.UI.Reactor.Parity;

/// <summary>§4.1: the noise of the original against itself. For each checkpoint, every pair of its N captures is diffed at
/// every tolerance 0 to the cap (each pair's per-pixel delta computed once), giving <see cref="Calibration.Derive"/>'s input.</summary>
public static class NoiseTable
{
    public static Dictionary<int, IReadOnlyDictionary<string, IReadOnlyList<Calibration.PairStat>>> Build(
        IReadOnlyDictionary<string, IReadOnlyList<RgbaImage>> capturesByCheckpoint, IReadOnlyList<PixelRect>? masks = null)
    {
        var byTol = Enumerable.Range(0, Thresholds.TolCap + 1).ToDictionary(t => t, _ => new Dictionary<string, List<Calibration.PairStat>>(StringComparer.Ordinal));
        foreach (var (checkpoint, images) in capturesByCheckpoint)
        {
            foreach (var t in byTol.Values) t[checkpoint] = [];
            for (int i = 0; i < images.Count; i++)
                for (int j = i + 1; j < images.Count; j++)
                {
                    var a = images[i];
                    var b = images[j];
                    if (a.Width != b.Width || a.Height != b.Height)
                    {
                        // A size change is never noise: record it as everything differing.
                        foreach (var t in byTol.Values) t[checkpoint].Add(new(100, a.Width * a.Height, 255, a.Width * a.Height, 255));
                        continue;
                    }
                    for (int tol = 0; tol <= Thresholds.TolCap; tol++)
                    {
                        var d = PixelDiff.Diff(a, b, tol, masks);
                        byTol[tol][checkpoint].Add(new(d.Pct, d.MaxCluster, d.MeanDelta, d.DiffPixels, d.MaxDelta));
                    }
                }
        }
        return byTol.ToDictionary(kv => kv.Key, kv => (IReadOnlyDictionary<string, IReadOnlyList<Calibration.PairStat>>)kv.Value.ToDictionary(x => x.Key, x => (IReadOnlyList<Calibration.PairStat>)x.Value));
    }
}
