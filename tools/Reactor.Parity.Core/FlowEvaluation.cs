namespace Microsoft.UI.Reactor.Parity;

/// <summary>What one side (original or port) of a flow produced, as the evaluation needs it (rev 3.2).</summary>
public sealed record SideOutcome(string? Error, IReadOnlyList<string> FailedExpectations, IReadOnlyList<string> Unsettled, IReadOnlyList<string> Skipped, string? Diverged)
{
    /// <summary>The step that failed (<c>&lt;index&gt;:&lt;Step&gt;(&lt;id&gt;)</c>), when a step did (K2).</summary>
    public string? FailedStep { get; init; }

    /// <summary>Where the side failed before any step ran (K2): <c>session</c> (the driver couldn't start the app) or
    /// <c>theme</c> (the launch theme couldn't be set); null when it ran.</summary>
    public string? SetupFailure { get; init; }
}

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
            if (o.Error is not null) f.Add(new(app, platform, flow, side, o.SetupFailure ?? "flow-defect", o.Error) { Step = o.FailedStep });
            foreach (var e in o.FailedExpectations) Add("flow-defect", $"expectation: {e}");
            foreach (var u in o.Unsettled) Add("flow-defect", $"unsettled: {u}");
        }
        else
        {
            if (o.Error is not null)
            {
                // K2: a session or theme failure is its own kind, never a port error
                var kind = o.SetupFailure ?? (o.Diverged is null ? "port-error" : "navigation-diverged");
                var cause = o.Error.Split(':', 2)[0].Trim();
                f.Add(new(app, platform, flow, side, kind, o.Error) { Step = o.FailedStep, Cause = o.SetupFailure is null ? cause : o.SetupFailure });
            }
            foreach (var e in o.FailedExpectations) Add("expectation", e);
            foreach (var u in o.Unsettled) Add("unsettled", u);
        }
        foreach (var s in o.Skipped) Add("skipped-step", s);
        return f;
    }

    /// <summary>Rev 3.7: what makes a calibration session unusable — the original must run clean there as in a run (PF7):
    /// an error, **every failed expectation**, an unsettled capture, a skipped step.</summary>
    /// <summary>Rev 3.11: a calibration session whose clock left its bucket (a long calibration crosses hours: run
    /// 53322688861's WeatherTwentyOne, two of ten sessions) is run again — infrastructure — unless the attempt already
    /// showed something of the original's own (a failed expectation, an unsettled checkpoint, a skipped step), which a
    /// retry must never discard.</summary>
    public static bool MayRetryCalibrationClock(SideOutcome o, int attempt) =>
        o.SetupFailure == "clock" && attempt < Taxonomy.MaxRetries && o.FailedExpectations.Count == 0 && o.Unsettled.Count == 0 && o.Skipped.Count == 0;

    public static IReadOnlyList<string> CalibrationErrors(string flow, int session, SideOutcome o)
    {
        var e = new List<string>();
        if (o.Error is not null) e.Add($"{flow} #{session}: {o.Error}");
        e.AddRange(o.FailedExpectations.Select(x => $"{flow} #{session}: expectation failed: {x}"));
        e.AddRange(o.Unsettled.Select(u => $"{flow} #{session}: {u} unsettled (PF5)"));
        e.AddRange(o.Skipped.Select(sk => $"{flow} #{session}: step {sk} skipped (PF3)"));
        return e;
    }

    /// <summary>J2: does any enabled oracle fail on the checkpoints both sides completed — the exact oracles after the
    /// known-missing excuse, and pixels judged with the run's thresholds when pixels are enabled?</summary>
    /// <param name="thresholdsAt">A checkpoint's pixel thresholds (rev 3.11: its own tolerance), or null when its pixels
    /// aren't judged (no thresholds, or an unstable checkpoint's named loss).</param>
    public static bool AnyOracleFails(IEnumerable<CapturePair> pairs, ManifestFile manifest, IReadOnlySet<Oracle> enabled, Func<string, Thresholds?> thresholdsAt,
        string platform, IReadOnlyList<KnownMissingId> known)
    {
        foreach (var pair in pairs)
        {
            var cmp = ObservationComparer.Compare(pair.Original, pair.Port, manifest.Comparable(pair.Original, pair.Port), enabled.ToHashSet());
            if (KnownMissing.Apply(cmp.Differences, platform, known, []).Remaining.Count > 0) return true;
            if (enabled.Contains(Oracle.Pixels) && thresholdsAt(pair.Original.Checkpoint) is { } thresholds && pair.OriginalImage is { } oi && pair.PortImage is { } pi
                && !PixelDiff.Judge(PixelDiff.Diff(oi(), pi(), thresholds.Tol), thresholds).Passed) return true;
        }
        return false;
    }

    /// <summary>PK4 (rev 3.2): a sighting is retried only when it is allowlisted infrastructure, within the retry budget, and
    /// no assertion was observed in the attempt — no failed expectation, no unsettled capture, and every enabled oracle
    /// (pixels included) passing on the captures it completed.</summary>
    public static bool MayRetry(Classification c, int attempt, SideOutcome o, bool anyOracleFails) =>
        Taxonomy.MayRetry(c, attempt, AssertionObserved(o, anyOracleFails, []));

    /// <summary>Rev 3.8: was an assertion observed in the attempt — a failed expectation, an unsettled capture, a failing
    /// oracle on its completed captures, or a theme-sentinel failure? One that was is never retried away.</summary>
    public static bool AssertionObserved(SideOutcome o, bool anyOracleFails, IReadOnlyList<string> sentinelFailures) =>
        o.FailedExpectations.Count > 0 || o.Unsettled.Count > 0 || anyOracleFails || sentinelFailures.Count > 0;

    /// <summary>Rev 3.8: a sighting, with the sentinel verdict in the assertion state (P3).</summary>
    public static bool MayRetry(Classification c, int attempt, SideOutcome o, bool anyOracleFails, IReadOnlyList<string> sentinelFailures) =>
        Taxonomy.MayRetry(c, attempt, AssertionObserved(o, anyOracleFails, sentinelFailures));

    /// <summary>Rev 3.8: a <c>clock</c> failure (the wall clock left the bucket before a capture, e.g. during a long session
    /// start) is infrastructure: retried within the budget, but only when no assertion was observed in the attempt.</summary>
    public static bool MayRetryClock(int attempt, SideOutcome o, bool anyOracleFails, IReadOnlyList<string> sentinelFailures) =>
        o.SetupFailure == "clock" && attempt < Taxonomy.MaxRetries && !AssertionObserved(o, anyOracleFails, sentinelFailures);
}
