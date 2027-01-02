namespace Microsoft.UI.Reactor.Parity;

/// <summary>Threshold calibration (spec 909 §4).</summary>
public static class Calibration
{
    /// <summary>The floors of §4.4 (percent, pixels, channel units).</summary>
    public const double FloorPct = 0.01, FloorMean = 0.05;
    public const int FloorBlob = 4;

    /// <param name="Pixels">The pair's differing pixels, and <paramref name="MaxDelta"/> its largest channel delta (rev 3.6,
    /// for the record of what the tolerance absorbed).</param>
    public sealed record PairStat(double Pct, int Cluster, double Mean, int Pixels = 0, int MaxDelta = 0);

    /// <summary>Rev 3.6: a checkpoint's between-session noise at tolerance 0 that the calibrated tolerance absorbs.</summary>
    public sealed record Absorbed(string Checkpoint, int Pixels, int MaxDelta)
    {
        /// <summary>Rev 3.11: the checkpoint's own tolerance that absorbs it.</summary>
        public int Tol { get; init; }
    }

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

    public sealed record Result(Thresholds? Thresholds, IReadOnlyList<string> Unstable, string? Failure)
    {
        /// <summary>Rev 3.11 (§4.2): each stable checkpoint's own tolerance — the smallest ≤ <see cref="Thresholds.TolCap"/>
        /// at which 99 % of its pairs are identical. <see cref="Thresholds"/>'s <c>Tol</c> is 0, for a checkpoint the book
        /// doesn't know.</summary>
        public IReadOnlyDictionary<string, int> Tolerances { get; init; } = new Dictionary<string, int>();

        /// <summary>The largest per-checkpoint tolerance (the report's summary; rev 3.6's single stability tolerance).</summary>
        public int StabilityTol => Tolerances.Count == 0 ? 0 : Tolerances.Values.Max();

        /// <summary>Per checkpoint with a tolerance above 0, the tolerance-0 noise it absorbs (rev 3.6), for the reports.</summary>
        public IReadOnlyList<Absorbed> Absorbed { get; init; } = [];

        /// <summary>Rev 3.11: each unstable checkpoint with its tolerance-0 noise (pixels, largest delta) and why.</summary>
        public IReadOnlyList<UnstableCheckpoint> UnstableDetail { get; init; } = [];
    }

    /// <summary>Rev 3.11: a checkpoint whose between-session noise no tolerance up to the cap absorbs (or whose noise at its
    /// tolerance is an outlier, T8) — its pixels are a named per-checkpoint coverage loss on the profile (§4.2).</summary>
    public sealed record UnstableCheckpoint(string Checkpoint, int Pixels, int MaxDelta, string Reason);

    /// <summary>Rev 3.11 (§4.2): the smallest tolerance ≤ the cap at which 99 % of a checkpoint's pairs are identical, or
    /// null when none is — that checkpoint is unstable.</summary>
    public static int? CheckpointTol(IReadOnlyDictionary<int, IReadOnlyDictionary<string, IReadOnlyList<PairStat>>> statsByTol, string checkpoint)
    {
        foreach (var t in statsByTol.Keys.Where(t => t <= Thresholds.TolCap).Order())
            if (statsByTol[t].TryGetValue(checkpoint, out var pairs) && pairs.Count > 0 && pairs.Count(p => p.Pct == 0) / (double)pairs.Count >= 0.99)
                return t;
        return null;
    }

    /// <summary>§4.2–§4.4 (rev 3.11): a tolerance **per checkpoint** (<see cref="CheckpointTol"/>), so one noisy checkpoint
    /// never loosens another; a checkpoint no tolerance up to the cap settles is unstable, and so is one whose noise at its
    /// tolerance is an outlier (T8, against the median of the stable ones); the shared thresholds are 2 × the stable
    /// pairs' maxima, each at its checkpoint's tolerance, with the floors.</summary>
    public static Result Derive(IReadOnlyDictionary<int, IReadOnlyDictionary<string, IReadOnlyList<PairStat>>> statsByTol)
    {
        if (!statsByTol.TryGetValue(0, out var at0)) return new(null, [], "no tolerance-0 statistics");
        static UnstableCheckpoint Noise(string cp, IReadOnlyList<PairStat> pairs, string why) =>
            new(cp, pairs.Count == 0 ? 0 : pairs.Max(p => p.Pixels), pairs.Count == 0 ? 0 : pairs.Max(p => p.MaxDelta), why);
        var tols = new Dictionary<string, int>(StringComparer.Ordinal);
        var unstable = new List<UnstableCheckpoint>();
        foreach (var cp in at0.Keys.Order(StringComparer.Ordinal))
        {
            if (CheckpointTol(statsByTol, cp) is { } t) tols[cp] = t;
            else unstable.Add(Noise(cp, at0[cp], $"no tolerance up to {Thresholds.TolCap} leaves 99 % of its pairs identical"));
        }
        var atOwn = tols.Select(kv => MaxOf(kv.Key, statsByTol[kv.Value][kv.Key])).ToList();
        var median = Median(atOwn);
        foreach (var c in atOwn.Where(c => IsUnstable(c, median)).ToList())
        {
            unstable.Add(Noise(c.Checkpoint, at0[c.Checkpoint], "an outlier at its tolerance (T8)"));
            tols.Remove(c.Checkpoint);
        }
        var unstableNames = unstable.Select(u => u.Checkpoint).Order(StringComparer.Ordinal).ToList();
        if (tols.Count == 0) return new(null, unstableNames, "no stable checkpoint") { UnstableDetail = unstable };
        var stablePairs = tols.SelectMany(kv => statsByTol[kv.Value][kv.Key]).ToList();
        var thresholds = new Thresholds(0,
            Math.Max(FloorPct, 2 * stablePairs.Max(p => p.Pct)),
            Math.Max(FloorBlob, 2 * stablePairs.Max(p => p.Cluster)),
            Math.Max(FloorMean, 2 * stablePairs.Max(p => p.Mean)));
        var absorbed = tols.Where(kv => kv.Value > 0)
            .Select(kv => new Absorbed(kv.Key, at0[kv.Key].Max(p => p.Pixels), at0[kv.Key].Max(p => p.MaxDelta)) { Tol = kv.Value })
            .OrderBy(x => x.Checkpoint, StringComparer.Ordinal).ToList();
        return new(thresholds, unstableNames, null) { Tolerances = tols, Absorbed = absorbed, UnstableDetail = unstable.OrderBy(u => u.Checkpoint, StringComparer.Ordinal).ToList() };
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
