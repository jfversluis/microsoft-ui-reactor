namespace Microsoft.UI.Reactor.Parity;

/// <summary>Threshold calibration (spec 909 §4).</summary>
public static class Calibration
{
    /// <summary>The floors of §4.4 (percent, pixels, channel units).</summary>
    public const double FloorPct = 0.01, FloorMean = 0.05;
    public const int FloorBlob = 4;

    public sealed record PairStat(double Pct, int Cluster, double Mean);

    public sealed record CheckpointMax(string Checkpoint, double Pct, int Cluster, double Mean);

    public static CheckpointMax MaxOf(string checkpoint, IEnumerable<PairStat> pairs)
    {
        var list = pairs.ToList();
        return new(checkpoint, list.Count == 0 ? 0 : list.Max(p => p.Pct), list.Count == 0 ? 0 : list.Max(p => p.Cluster), list.Count == 0 ? 0 : list.Max(p => p.Mean));
    }

    /// <summary>§4.2 (T8): unstable when any maximum exceeds max(10 × the platform's median checkpoint, 4 × that metric's
    /// floor), so a zero median still has a finite limit.</summary>
    public static bool IsUnstable(CheckpointMax c, CheckpointMax platformMedian) =>
        c.Pct > Math.Max(10 * platformMedian.Pct, 4 * FloorPct)
        || c.Cluster > Math.Max(10 * platformMedian.Cluster, 4 * FloorBlob)
        || c.Mean > Math.Max(10 * platformMedian.Mean, 4 * FloorMean);

    public static CheckpointMax Median(IReadOnlyList<CheckpointMax> all)
    {
        static double Med(IEnumerable<double> xs) { var s = xs.Order().ToArray(); return s.Length == 0 ? 0 : s.Length % 2 == 1 ? s[s.Length / 2] : (s[s.Length / 2 - 1] + s[s.Length / 2]) / 2; }
        return new("<median>", Med(all.Select(c => c.Pct)), (int)Math.Round(Med(all.Select(c => (double)c.Cluster))), Med(all.Select(c => c.Mean)));
    }

    public sealed record Result(Thresholds? Thresholds, IReadOnlyList<string> Unstable, string? Failure);

    /// <summary>§4.3–§4.4: from each tolerance's pair statistics per checkpoint, the smallest tol (≤ 16) at which at least
    /// 99 % of the stable pairs show no differing pixel, then 2 × the stable maxima with floors.</summary>
    public static Result Derive(IReadOnlyDictionary<int, IReadOnlyDictionary<string, IReadOnlyList<PairStat>>> statsByTol)
    {
        if (!statsByTol.ContainsKey(0)) return new(null, [], "no tolerance-0 statistics");
        var at0 = statsByTol[0].Select(kv => MaxOf(kv.Key, kv.Value)).ToList();
        var median = Median(at0);
        var unstable = at0.Where(c => IsUnstable(c, median)).Select(c => c.Checkpoint).ToHashSet(StringComparer.Ordinal);
        for (int tol = 0; tol <= Thresholds.TolCap; tol++)
        {
            if (!statsByTol.TryGetValue(tol, out var byCheckpoint)) continue;
            var stablePairs = byCheckpoint.Where(kv => !unstable.Contains(kv.Key)).SelectMany(kv => kv.Value).ToList();
            if (stablePairs.Count == 0) return new(null, unstable.Order().ToList(), "no stable checkpoint");
            var zero = stablePairs.Count(p => p.Pct == 0) / (double)stablePairs.Count;
            if (zero < 0.99) continue;
            var t = new Thresholds(tol,
                Math.Max(FloorPct, 2 * stablePairs.Max(p => p.Pct)),
                Math.Max(FloorBlob, 2 * stablePairs.Max(p => p.Cluster)),
                Math.Max(FloorMean, 2 * stablePairs.Max(p => p.Mean)));
            return new(t, unstable.Order().ToList(), null);
        }
        return new(null, unstable.Order().ToList(), $"no tolerance up to {Thresholds.TolCap} leaves 99 % of pairs identical");
    }

    /// <summary>§4.5: a ladder rung clears when it exceeds at least one threshold by 4×.</summary>
    public static bool RungClears(DiffResult rung, Thresholds t) =>
        rung.SizeMismatch || rung.Pct > 4 * t.MaxPct || rung.MaxCluster > 4 * t.MaxBlob || rung.MeanDelta > 4 * t.MaxMean;

    /// <summary>§4.1: the control apps a profile's corpus lacks (a profile is recorded only with all of them).</summary>
    public static IReadOnlyList<string> MissingApps(IEnumerable<string> calibrated, IEnumerable<string> required)
    {
        var have = calibrated.ToHashSet(StringComparer.Ordinal);
        return required.Where(r => !have.Contains(r)).Order(StringComparer.Ordinal).ToList();
    }
}
