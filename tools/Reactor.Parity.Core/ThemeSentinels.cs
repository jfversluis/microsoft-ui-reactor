namespace Microsoft.UI.Reactor.Parity;

/// <summary>Declares an app's theme sentinels (rev 3.7): AutomationIds whose rendered region must follow the theme —
/// ParityFixture's page surface behind <c>fx_status</c>. Put on the flows assembly, the app's flow configuration.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ThemeSentinelsAttribute(params string[] ids) : Attribute
{
    public IReadOnlyList<string> Ids { get; } = ids;
}

/// <summary>A sentinel's region as read (rev 3.8, 3.9): its median luminance, the fraction of its pixels within
/// <see cref="ThemeSentinels.UniformDelta"/> of that median (an ink-free surface is ~1), and — recorded with every
/// reading — the element's on-screen bounds and the sample's size in pixels.</summary>
public sealed record SentinelSample(double Median, double Uniform)
{
    public Rect? Bounds { get; init; }
    public int SampleWidth { get; init; }
    public int SampleHeight { get; init; }
}

/// <summary>A rectangle in the driver's coordinates (points on Apple, pixels elsewhere).</summary>
public readonly record struct Rect(double X, double Y, double W, double H)
{
    public bool Inside(Rect outer) => X >= outer.X - 0.5 && Y >= outer.Y - 0.5 && X + W <= outer.X + outer.W + 0.5 && Y + H <= outer.Y + outer.H + 0.5;
    public bool Overlaps(Rect o) => Math.Min(X + W, o.X + o.W) - Math.Max(X, o.X) > 0.5 && Math.Min(Y + H, o.Y + o.H) - Math.Max(Y, o.Y) > 0.5;
}

/// <summary>Rev 3.9: whether a sentinel's sample is the page surface it claims to be. A clipped or tiny sample is uniform by
/// construction, and a band under the chrome follows the chrome's theme, so a reading counts only when the screenshot is
/// the element's whole on-screen bounds at the device's scale, those bounds lie inside the visible content area (the
/// window or viewport) and overlap none of its chrome (status, navigation and tab bars), and the sample is at least
/// <see cref="MinHeight"/> px high, half the content area's width and <see cref="MinPixels"/> px. Anything else is a miss.</summary>
public static class SentinelRegion
{
    public const int MinHeight = 24, MinPixels = 2000;

    /// <returns>null when the sample counts; else why it doesn't</returns>
    public static string? Check(Rect bounds, int sampleWidth, int sampleHeight, Rect contentArea, IReadOnlyList<Rect> chrome)
    {
        if (bounds.W <= 0 || bounds.H <= 0) return $"empty bounds {bounds.W:0}×{bounds.H:0}";
        var scale = Math.Round(sampleWidth / bounds.W);
        if (scale is < 1 or > 3 || Math.Abs(sampleWidth - bounds.W * scale) > scale || Math.Abs(sampleHeight - bounds.H * scale) > scale)
            return $"the screenshot ({sampleWidth}×{sampleHeight}) isn't the element's bounds ({bounds.W:0}×{bounds.H:0}) at a device scale — clipped";
        if (!bounds.Inside(contentArea)) return $"bounds {bounds.X:0},{bounds.Y:0} {bounds.W:0}×{bounds.H:0} aren't inside the visible content area {contentArea.X:0},{contentArea.Y:0} {contentArea.W:0}×{contentArea.H:0}";
        if (chrome.FirstOrDefault(c => bounds.Overlaps(c)) is { W: > 0 } bar) return $"bounds overlap the chrome at {bar.X:0},{bar.Y:0} {bar.W:0}×{bar.H:0}";
        if (sampleHeight < MinHeight) return $"the sample is {sampleHeight} px high, under {MinHeight}";
        if (bounds.W < contentArea.W / 2) return $"the sample is {bounds.W:0} wide, under half the content area's {contentArea.W:0}";
        if ((long)sampleWidth * sampleHeight < MinPixels) return $"the sample is {sampleWidth * sampleHeight} px, under {MinPixels}";
        return null;
    }
}

/// <summary>One sentinel just before a SetTheme and at a checkpoint (<c>flow/checkpoint</c>) after it.</summary>
public sealed record ThemeReading(string Checkpoint, string Sentinel, Theme Expected, SentinelSample Before, SentinelSample After)
{
    public double Move => After.Median - Before.Median;
}

/// <summary>A sentinel that couldn't be read at a post-switch checkpoint (rev 3.8): not found, duplicated, or no
/// screenshot — at a checkpoint where it is obligated, a failure.</summary>
public sealed record SentinelMiss(string Checkpoint, string Sentinel, string Reason);

/// <summary>What calibration validated for a sentinel (rev 3.8): its minimum move and the checkpoints it is obligated at.</summary>
public sealed record SentinelRecord(double Minimum, IReadOnlyList<string> Checkpoints);

/// <summary>The theme oracle (rev 3.7, 3.8). A post-switch checkpoint is judged on the sentinels calibration validated
/// **there**: each must have been read (a miss is a failure), on a uniform region in both readings, and have moved the
/// expected way by at least half its calibrated minimum. A post-switch checkpoint where no sentinel was validated is named
/// theme-invariant coverage, never a pass.</summary>
public static class ThemeSentinels
{
    /// <summary>The smallest move (luminance, 0–255) calibration accepts for a sentinel between light and dark launches.</summary>
    public const double Floor = 24;

    /// <summary>A sentinel region is uniform when at least <see cref="UniformShare"/> of its pixels are within this of its median.</summary>
    public const int UniformDelta = 8;
    public const double UniformShare = 0.95;

    static int Luma(byte[] p, int i) => (p[i] * 299 + p[i + 1] * 587 + p[i + 2] * 114) / 1000;

    public static double MedianLuminance(RgbaImage img) => Sample(img).Median;

    public static SentinelSample Sample(RgbaImage img)
    {
        var hist = new int[256];
        var p = img.Pixels;
        for (var i = 0; i < p.Length; i += 4) hist[Luma(p, i)]++;
        int n = img.Width * img.Height, half = n / 2, acc = 0, median = 0;
        for (; median < 255; median++) { acc += hist[median]; if (acc > half) break; }
        var near = 0;
        for (var l = Math.Max(0, median - UniformDelta); l <= Math.Min(255, median + UniformDelta); l++) near += hist[l];
        return new(median, n == 0 ? 0 : near / (double)n);
    }

    static bool IsUniform(SentinelSample s) => s.Uniform >= UniformShare;

    static bool Expected(ThemeReading r, double minimum) => (r.Expected == Theme.Dark ? -r.Move : r.Move) >= minimum / 2;

    public sealed record Verdict(IReadOnlyList<string> Failures, IReadOnlyList<string> Invariant, IReadOnlyList<string> Passed);

    /// <param name="postSwitch">every checkpoint (<c>flow/checkpoint</c>) taken after a SetTheme</param>
    /// <param name="obligations">the sentinels validated at a checkpoint, with their minimum</param>
    public static Verdict Judge(IReadOnlyList<ThemeReading> readings, IReadOnlyList<SentinelMiss> misses, IReadOnlyList<string> postSwitch,
        Func<string, IReadOnlyDictionary<string, double>> obligations)
    {
        List<string> failures = [], invariant = [], passed = [];
        foreach (var cp in postSwitch)
        {
            var due = obligations(cp);
            if (due.Count == 0) { invariant.Add(cp); continue; }
            var before = failures.Count;
            foreach (var (id, min) in due)
            {
                var r = readings.FirstOrDefault(x => x.Checkpoint == cp && x.Sentinel == id);
                if (r is null)
                {
                    var why = misses.FirstOrDefault(m => m.Checkpoint == cp && m.Sentinel == id)?.Reason ?? "no reading";
                    failures.Add($"{cp}: sentinel {id} validated here but not read ({why})");
                }
                else if (!IsUniform(r.Before) || !IsUniform(r.After))
                    failures.Add($"{cp}: sentinel {id}'s region isn't uniform ({r.Before.Uniform:P0} before, {r.After.Uniform:P0} after; needs {UniformShare:P0} within Δ{UniformDelta})");
                else if (!Expected(r, min))
                    failures.Add($"{cp}: SetTheme({r.Expected}) but sentinel {id} moved {r.Move:+0;-0;0} (from {r.Before.Median:0} to {r.After.Median:0}; needs {(r.Expected == Theme.Dark ? "≤ −" : "≥ +")}{min / 2:0})");
            }
            if (failures.Count == before) passed.Add(cp);
        }
        return new(failures, invariant, passed);
    }

    /// <summary>Calibration (rev 3.7, 3.8): per declared sentinel, the post-switch checkpoints where it validated — read in
    /// every session, uniform in both readings, moving the expected way, by at least <see cref="Floor"/> — and its
    /// minimum move. A declared sentinel validated nowhere, or read but failing at a checkpoint, is a problem.</summary>
    public static (IReadOnlyDictionary<string, SentinelRecord> Records, IReadOnlyList<string> Problems) Calibrate(
        IReadOnlyList<string> declared, IReadOnlyList<ThemeReading> readings, IReadOnlyList<SentinelMiss> misses, int sessions)
    {
        var records = new Dictionary<string, SentinelRecord>(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var s in declared)
        {
            var dup = misses.Where(m => m.Sentinel == s && m.Reason.StartsWith("duplicated", StringComparison.Ordinal)).ToList();
            if (dup.Count > 0) { problems.Add($"sentinel {s}: {dup[0].Reason}"); continue; }
            var validated = new List<string>();
            double least = double.MaxValue;
            foreach (var g in readings.Where(r => r.Sentinel == s).GroupBy(r => r.Checkpoint))
            {
                var rs = g.ToList();
                var why = rs.Count < sessions ? $"read in {rs.Count} of {sessions} sessions"
                    : rs.FirstOrDefault(r => !IsUniform(r.Before) || !IsUniform(r.After)) is { } nu ? $"not uniform ({nu.Before.Uniform:P0}/{nu.After.Uniform:P0})"
                    : rs.FirstOrDefault(r => r.Expected == Theme.Dark ? r.Move >= 0 : r.Move <= 0) is { } w ? $"moved the wrong way ({w.Move:+0;-0;0})"
                    : rs.Min(r => Math.Abs(r.Move)) < Floor ? $"moved {rs.Min(r => Math.Abs(r.Move)):0}, under the floor {Floor:0}"
                    : null;
                if (why is not null) { problems.Add($"sentinel {s} at {g.Key}: {why}"); continue; }
                validated.Add(g.Key);
                least = Math.Min(least, rs.Min(r => Math.Abs(r.Move)));
            }
            if (validated.Count == 0) { if (!problems.Any(p => p.StartsWith($"sentinel {s} ", StringComparison.Ordinal))) problems.Add($"sentinel {s}: validated at no checkpoint (never read)"); continue; }
            records[s] = new(least, validated.Order(StringComparer.Ordinal).ToList());
        }
        return (records, problems);
    }
}

/// <summary>Rev 3.9: marks ParityFixture's flows assembly, so the harness knows it drives ParityFixture whatever the bundle.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ParityFixtureFlowsAttribute : Attribute;

public sealed class LaunchConfigException(string message) : Exception(message);

/// <summary>Rev 3.7: how ParityFixture reports the configuration it launched with — a hidden element (<see cref="Id"/>)
/// whose accessibility description is <see cref="Describe"/>'s text (kept out of the manifest, so never compared).</summary>
public static class LaunchConfig
{
    /// <remarks>Not <c>fx_…</c>: ParityFixture's bound-key format <c>fx_{0}</c> would make it a compared list item, and the
    /// variants differ here by design (run 53271997980: XAML vs direct failed on it).</remarks>
    public const string Id = "parity_launch";

    /// <summary>ParityFixture's bundle id: its launch configuration is verified whatever the run's flags (rev 3.8).</summary>
    public const string FixtureBundle = "com.microsoft.reactor.parityfixture";

    public static bool IsFixture(string bundleId) => string.Equals(bundleId, FixtureBundle, StringComparison.OrdinalIgnoreCase);

    /// <summary>Rev 3.9: verified when the flows are ParityFixture's (<see cref="ParityFixtureFlowsAttribute"/>) or the bundle
    /// is, so a <c>--bundle</c> override can't skip it.</summary>
    public static bool MustVerify(bool fixtureFlows, string bundleId) => fixtureFlows || IsFixture(bundleId);

    /// <summary>What ParityFixture must report for a launch environment: its variant (default xaml) and mutant (default none).</summary>
    public static string Expected(IReadOnlyDictionary<string, string> env) =>
        Describe(env.GetValueOrDefault("PARITY_VARIANT") ?? "xaml", env.GetValueOrDefault("PARITY_MUTANT"));

    public static string Describe(string variant, string? mutant) =>
        $"variant={variant.Trim().ToLowerInvariant()};mutant={(string.IsNullOrWhiteSpace(mutant) ? "none" : mutant.Trim().ToLowerInvariant())}";
}
