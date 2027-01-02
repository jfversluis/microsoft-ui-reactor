namespace Microsoft.UI.Reactor.Parity;

/// <summary>Declares an app's theme sentinels (rev 3.7): AutomationIds whose rendered region must follow the theme —
/// ParityFixture's page surface behind <c>fx_status</c>. Put on the flows assembly, the app's flow configuration.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ThemeSentinelsAttribute(params string[] ids) : Attribute
{
    public IReadOnlyList<string> Ids { get; } = ids;
}

/// <summary>One sentinel's median luminance (0–255) just before a SetTheme and at a checkpoint after it.</summary>
public sealed record ThemeReading(string Checkpoint, string Sentinel, Theme Expected, double Before, double After)
{
    public double Move => After - Before;
}

/// <summary>The theme oracle (rev 3.7; it replaces rev 3.6's absolute cut-offs, which a theme-invariant dark screen passed
/// and a mid-grey themed one failed). A post-switch checkpoint is judged on its validated sentinels, relative to the
/// pre-switch capture, in the expected direction and by at least half the minimum calibration recorded for the sentinel.
/// A post-switch checkpoint with no validated sentinel is named theme-invariant coverage, never a pass.</summary>
public static class ThemeSentinels
{
    /// <summary>The smallest move (luminance, 0–255) calibration accepts for a sentinel between light and dark launches.</summary>
    public const double Floor = 24;

    public static double MedianLuminance(RgbaImage img)
    {
        var hist = new int[256];
        var p = img.Pixels;
        for (var i = 0; i < p.Length; i += 4) hist[(p[i] * 299 + p[i + 1] * 587 + p[i + 2] * 114) / 1000]++;
        int half = img.Width * img.Height / 2, acc = 0, median = 0;
        for (; median < 255; median++) { acc += hist[median]; if (acc > half) break; }
        return median;
    }

    static bool Expected(ThemeReading r, double minimum) => (r.Expected == Theme.Dark ? -r.Move : r.Move) >= minimum / 2;

    public sealed record Verdict(IReadOnlyList<string> Failures, IReadOnlyList<string> Invariant, IReadOnlyList<string> Passed);

    /// <param name="postSwitch">every checkpoint taken after a SetTheme</param>
    /// <param name="minimum">a sentinel's calibrated minimum move, or null when it isn't validated</param>
    public static Verdict Judge(IReadOnlyList<ThemeReading> readings, IReadOnlyList<string> postSwitch, Func<string, double?> minimum)
    {
        List<string> failures = [], invariant = [], passed = [];
        foreach (var cp in postSwitch)
        {
            var validated = readings.Where(r => r.Checkpoint == cp && minimum(r.Sentinel) is not null).ToList();
            if (validated.Count == 0) { invariant.Add(cp); continue; }
            var bad = validated.Where(r => !Expected(r, minimum(r.Sentinel)!.Value)).ToList();
            if (bad.Count == 0) passed.Add(cp);
            else failures.AddRange(bad.Select(r => $"{cp}: SetTheme({r.Expected}) but sentinel {r.Sentinel} moved {r.Move:+0;-0;0} (from {r.Before:0} to {r.After:0}; needs {(r.Expected == Theme.Dark ? "≤ −" : "≥ +")}{minimum(r.Sentinel)!.Value / 2:0})"));
        }
        return new(failures, invariant, passed);
    }

    /// <summary>Calibration (rev 3.7): each declared sentinel must have been read, move the expected way in every session,
    /// and by at least <see cref="Floor"/>; its minimum move is recorded. Anything else is a problem that fails the profile.</summary>
    public static (IReadOnlyDictionary<string, double> Minimum, IReadOnlyList<string> Problems) Calibrate(IReadOnlyList<string> declared, IReadOnlyList<ThemeReading> readings)
    {
        var min = new Dictionary<string, double>(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var s in declared)
        {
            var rs = readings.Where(r => r.Sentinel == s).ToList();
            if (rs.Count == 0) { problems.Add($"sentinel {s}: never read"); continue; }
            var wrong = rs.Where(r => r.Expected == Theme.Dark ? r.Move >= 0 : r.Move <= 0).ToList();
            if (wrong.Count > 0) { problems.Add($"sentinel {s}: moved the wrong way in {wrong.Count} of {rs.Count} reading(s), e.g. {wrong[0].Checkpoint} {wrong[0].Move:+0;-0;0}"); continue; }
            var least = rs.Min(r => Math.Abs(r.Move));
            if (least < Floor) { problems.Add($"sentinel {s}: its smallest move {least:0} is under the floor {Floor:0}"); continue; }
            min[s] = least;
        }
        return (min, problems);
    }
}

public sealed class LaunchConfigException(string message) : Exception(message);

/// <summary>Rev 3.7: how ParityFixture reports the configuration it launched with — a hidden element (<see cref="Id"/>)
/// whose accessibility description is <see cref="Describe"/>'s text (kept out of the manifest, so never compared).</summary>
public static class LaunchConfig
{
    public const string Id = "fx_launch";

    public static string Describe(string variant, string? mutant) =>
        $"variant={variant.Trim().ToLowerInvariant()};mutant={(string.IsNullOrWhiteSpace(mutant) ? "none" : mutant.Trim().ToLowerInvariant())}";
}
