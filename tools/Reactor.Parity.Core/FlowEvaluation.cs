namespace Microsoft.UI.Reactor.Parity;

/// <summary>What one side (original or port) of a flow produced, as the evaluation needs it (rev 3.2).</summary>
public sealed record SideOutcome(string? Error, IReadOnlyList<string> FailedExpectations, IReadOnlyList<string> Unsettled, IReadOnlyList<string> Skipped, string? Diverged);

/// <summary>One checkpoint captured by both sides, with its screenshots loaded on demand.</summary>
public sealed record CapturePair(Observation Original, Observation Port, Func<RgbaImage>? OriginalImage = null, Func<RgbaImage>? PortImage = null);

/// <summary>The run's pure decisions about a flow (spec 909 PF7, PK4; rev 3.2): which structured failures a side produced
/// (J1), whether completed captures already show an assertion under every enabled oracle, pixels included (J2), and
/// whether a sighting may be retried.</summary>
public static class FlowEvaluation
{
    /// <summary>J1: every failure a side can produce, structured. On the original any error, failed expectation or unsettled
    /// capture is a flow defect (PF7); on the port each failed expectation is its own failure, whatever the checkpoints
    /// show afterwards, as is each unsettled capture, the error and each skipped step.</summary>
    public static IReadOnlyList<FlowFailure> SideFailures(string app, string platform, string flow, string side, SideOutcome o)
    {
        var f = new List<FlowFailure>();
        void Add(string kind, string detail) => f.Add(new(app, platform, flow, side, kind, detail));
        if (side == "original")
        {
            if (o.Error is not null) Add("flow-defect", o.Error);
            foreach (var e in o.FailedExpectations) Add("flow-defect", $"expectation: {e}");
            foreach (var u in o.Unsettled) Add("flow-defect", $"unsettled: {u}");
        }
        else
        {
            if (o.Error is not null) Add(o.Diverged is null ? "port-error" : "navigation-diverged", o.Error);
            foreach (var e in o.FailedExpectations) Add("expectation", e);
            foreach (var u in o.Unsettled) Add("unsettled", u);
        }
        foreach (var s in o.Skipped) Add("skipped-step", s);
        return f;
    }

    /// <summary>J2: does any enabled oracle fail on the checkpoints both sides completed — the exact oracles after the
    /// known-missing excuse, and pixels judged with the run's thresholds when pixels are enabled?</summary>
    public static bool AnyOracleFails(IEnumerable<CapturePair> pairs, ManifestFile manifest, IReadOnlySet<Oracle> enabled, Thresholds? thresholds,
        string platform, IReadOnlyList<KnownMissingId> known)
    {
        foreach (var pair in pairs)
        {
            var cmp = ObservationComparer.Compare(pair.Original, pair.Port, manifest.Comparable(pair.Original, pair.Port), enabled.ToHashSet());
            if (KnownMissing.Apply(cmp.Differences, platform, known, []).Remaining.Count > 0) return true;
            if (enabled.Contains(Oracle.Pixels) && thresholds is not null && pair.OriginalImage is { } oi && pair.PortImage is { } pi
                && !PixelDiff.Judge(PixelDiff.Diff(oi(), pi(), thresholds.Tol), thresholds).Passed) return true;
        }
        return false;
    }

    /// <summary>PK4 (rev 3.2): a sighting is retried only when it is allowlisted infrastructure, within the retry budget, and
    /// no assertion was observed in the attempt — no failed expectation, no unsettled capture, and every enabled oracle
    /// (pixels included) passing on the captures it completed.</summary>
    public static bool MayRetry(Classification c, int attempt, SideOutcome o, bool anyOracleFails) =>
        Taxonomy.MayRetry(c, attempt, o.FailedExpectations.Count > 0 || o.Unsettled.Count > 0 || anyOracleFails);
}
