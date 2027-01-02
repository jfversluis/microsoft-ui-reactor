using System.Globalization;
using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>A reviewed set of calibrated thresholds keyed by capture profile (spec 909 PX7, §4.6; rev 3.3, K1):
/// <c>parity/thresholds.json</c> is the reviewed copy of the <c>parity-calibration</c> branch's entries.</summary>
public sealed record ThresholdsEntry(string Profile, string Platform, string CalibrationRun, IReadOnlyDictionary<string, string> Hard, Thresholds Thresholds)
{
    /// <summary>Rev 3.6: the tolerance stability was judged at (§4.2).</summary>
    public int StabilityTol { get; init; }

    /// <summary>Rev 3.6: per checkpoint, the between-session noise the tolerance absorbs (pixels and largest delta at tol 0).</summary>
    public IReadOnlyList<Calibration.Absorbed> Absorbed { get; init; } = [];

    /// <summary>Rev 3.6: every pixel-only negative control of the calibration run, re-judged at these thresholds, with its
    /// margin; calibration fails for the profile if one required Caught isn't.</summary>
    public IReadOnlyList<ControlMargin> Controls { get; init; } = [];

    /// <summary>Rev 3.7, 3.8: each validated theme sentinel (<c>app:id</c>): its calibrated minimum move and the
    /// checkpoints (<c>flow/checkpoint</c>) it is obligated at.</summary>
    public IReadOnlyDictionary<string, SentinelRecord> ThemeSentinels { get; init; } = new Dictionary<string, SentinelRecord>();

    /// <summary>The sentinels obligated at a checkpoint for an app, with their minimum.</summary>
    public IReadOnlyDictionary<string, double> Obligations(string app, string checkpoint) =>
        ThemeSentinels.Where(kv => kv.Key.StartsWith(app + ":", StringComparison.Ordinal) && kv.Value.Checkpoints.Contains(checkpoint))
            .ToDictionary(kv => kv.Key[(app.Length + 1)..], kv => kv.Value.Minimum, StringComparer.Ordinal);
}

/// <summary>A pixel-only negative control judged at a profile's calibrated thresholds (rev 3.6): caught or not, and its
/// margin — the largest ratio of a branch's value to its threshold (above 1 is caught).</summary>
public sealed record ControlMargin(string App, string Name, bool Caught, double Margin, string Detail)
{
    /// <summary>Rev 3.7: caught, but by less than the mutant ladder's 4× (§4.5) — reported and flagged, not failed.</summary>
    public bool BelowLadder => Caught && Margin < 4;
}

/// <summary>§4.3a (rev 3.7): the pixel-only negative controls a profile's calibration must re-judge — exactly the set the
/// registries declare for the platform — and their judgement from the calibration run's own reports.</summary>
public static class PixelControls
{
    /// <summary>Every mandatory app's control that applies to the platform, is required Caught there and is caught by
    /// pixels there (its alias included).</summary>
    public static IReadOnlyList<(string App, string Name)> Expected(IReadOnlyDictionary<string, IReadOnlyList<MutantSpec>> registries, string platform) =>
        registries.OrderBy(r => r.Key, StringComparer.Ordinal)
            .SelectMany(r => r.Value.Where(m => m.AppliesTo(platform) && m.Required(platform) == "Caught" && m.OracleFor(platform) == Oracle.Pixels)
                .Select(m => (r.Key, m.Name)))
            .ToList();

    /// <summary>A control run found in the calibration run: its app, name, report and a loader for its images (by the
    /// report's relative path; null when missing).</summary>
    public sealed record Found(string App, string Name, Report Report, Func<string, RgbaImage?> Image);

    /// <summary>A report's evidence path on this machine, or null when the file is missing. A report written on Windows
    /// records <c>theme\original\dark.png</c>; read on Linux (the thresholds job) that named no file, so every Windows
    /// control's evidence read as missing (run 53334991257) — separators are normalized.</summary>
    public static string? EvidencePath(string baseDir, string relative)
    {
        var f = Path.Combine(baseDir, relative.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(f) ? f : null;
    }

    /// <summary>Each expected control must be present exactly once in this profile, with every checkpoint reached and
    /// settled and pixel evidence whose images load, and caught at the thresholds. Anything else is a problem.</summary>
    public static (IReadOnlyList<ControlMargin> Margins, IReadOnlyList<string> Problems) Judge(
        IReadOnlyList<(string App, string Name)> expected, IReadOnlyList<Found> found, string profile, Thresholds t)
    {
        var margins = new List<ControlMargin>();
        var problems = new List<string>();
        foreach (var (app, name) in expected)
        {
            var at = $"{app}/{name}";
            // rev 3.8 (N2): a calibration run holds every platform's legs, so the same control appears once per profile —
            // filtered by this profile first, then exactly one
            var all = found.Where(f => f.App == app && f.Name == name).ToList();
            var runs = all.Where(f => f.Report.Header.ProfileHash == profile).ToList();
            if (runs.Count != 1)
            {
                problems.Add($"{at}: {(runs.Count > 1 ? $"present {runs.Count} times in this profile" : all.Count > 0 ? $"missing in this profile (only in {string.Join(", ", all.Select(f => f.Report.Header.ProfileHash).Distinct())})" : "missing")}");
                continue;
            }
            var r = runs[0].Report;
            var unclean = r.Checkpoints.Where(c => !c.Reached || c.Unsettled).Select(c => $"{c.Flow}/{c.Checkpoint}").ToList();
            if (unclean.Count > 0) { problems.Add($"{at}: unreached or unsettled evidence at {string.Join(", ", unclean)}"); continue; }
            var withPixels = r.Checkpoints.Where(c => c.Pixels is not null).ToList();
            if (withPixels.Count == 0) { problems.Add($"{at}: no pixel evidence"); continue; }
            var cps = new List<(string, double?)>();
            var missingImage = false;
            foreach (var c in withPixels)
            {
                var o = runs[0].Image(c.Pixels!.Original);
                var p = runs[0].Image(c.Pixels.Port);
                if (o is null || p is null) { missingImage = true; break; }
                cps.Add(($"{c.Flow}/{c.Checkpoint}", ControlMargins.Margin(o, p, t)));
            }
            if (missingImage) { problems.Add($"{at}: its evidence's images are missing"); continue; }
            var m = ControlMargins.Judge(app, name, cps);
            margins.Add(m);
            if (!m.Caught) problems.Add($"{at}: not caught at tol {t.Tol} ({m.Detail})");
        }
        return (margins, problems);
    }
}

public static class ControlMargins
{
    /// <summary>One checkpoint of a control at the thresholds: its margin, or null when the sizes differ (a size mismatch
    /// is no evidence of the mutation).</summary>
    public static double? Margin(RgbaImage original, RgbaImage port, Thresholds t)
    {
        var d = PixelDiff.Diff(original, port, t.Tol);
        if (d.SizeMismatch) return null;
        return Math.Max(d.Pct / t.MaxPct, Math.Max(d.MaxCluster / (double)t.MaxBlob, d.MeanDelta / t.MaxMean));
    }

    /// <summary>A control is caught when any of its checkpoints' margin exceeds 1 (the same as <see cref="PixelDiff.Judge"/>).</summary>
    public static ControlMargin Judge(string app, string name, IEnumerable<(string Checkpoint, double? Margin)> checkpoints)
    {
        var list = checkpoints.ToList();
        var best = list.Where(c => c.Margin is not null).OrderByDescending(c => c.Margin).FirstOrDefault();
        if (best.Margin is not { } m) return new(app, name, false, 0, list.Count == 0 ? "no pixel evidence" : "every checkpoint's sizes differ");
        return new(app, name, m > 1, m, $"{best.Checkpoint}: ×{m:0.##}");
    }
}

public static class ThresholdsBook
{
    public static IReadOnlyDictionary<string, ThresholdsEntry> Load(string json) =>
        (JsonSerializer.Deserialize<List<ThresholdsEntry>>(json, ReportWriter.Json) ?? []).ToDictionary(e => e.Profile, StringComparer.Ordinal);

    public static string Save(IEnumerable<ThresholdsEntry> entries) =>
        JsonSerializer.Serialize(entries.OrderBy(e => e.Platform, StringComparer.Ordinal).ThenBy(e => e.Profile, StringComparer.Ordinal).ToList(), ReportWriter.Json) + "\n";
}

/// <summary>How a run judged pixels (K1), recorded in its report's header: <c>judged</c> (thresholds calibrated for this
/// run's own profile), <c>measure</c> (numbers recorded, nothing judged), <c>uncalibrated</c> (no thresholds for the
/// profile), <c>unversioned</c> (a thresholds file without a profile), <c>off</c> (pixels not enabled).</summary>
public static class PixelMode
{
    public const string Judged = "judged", Measure = "measure", Uncalibrated = "uncalibrated", Unversioned = "unversioned", Off = "off";
}

public static class ProfileBuilder
{
    /// <summary>The run's capture profile (PX7): the device fields the harness collected, plus what only the run knows — the
    /// capture size, the launch theme, the build configuration.</summary>
    public static CaptureProfile Build(IReadOnlyDictionary<string, string> hard, IReadOnlyDictionary<string, string> soft, int width, int height, string theme, string configuration)
    {
        var h = new Dictionary<string, string>(hard, StringComparer.Ordinal)
        {
            ["capture-size"] = string.Create(CultureInfo.InvariantCulture, $"{width}x{height}"),
            ["theme"] = theme,
            ["configuration"] = configuration,
        };
        return new(h, soft);
    }
}

/// <summary>A run's pixel judgement (K1, rev 3.5 G4): the mode, and the thresholds once the run's capture profile is
/// known. With a book, the profile comes from the first capture's size, so <see cref="Resolve"/> must run as soon as the
/// original has a capture — before the port's first retry decision, which judges pixels with <see cref="Thresholds"/>.</summary>
public sealed class RunPixels(string mode, Thresholds? thresholds, IReadOnlyDictionary<string, ThresholdsEntry>? book, Func<int, int, CaptureProfile> profileOf)
{
    public string Mode { get; private set; } = mode;
    public Thresholds? Thresholds { get; private set; } = thresholds;
    public CaptureProfile? Profile { get; private set; }
    public ThresholdsEntry? Entry { get; private set; }

    /// <summary>Fixes the profile from the first capture's size (later calls are no-ops) and, with a book, takes the
    /// thresholds calibrated for exactly that profile; a profile the book lacks stays <c>uncalibrated</c>.</summary>
    public void Resolve(int width, int height)
    {
        if (Profile is not null) return;
        Profile = profileOf(width, height);
        if (book is not null && book.TryGetValue(Profile.HardHash, out var e)) { Entry = e; Thresholds = e.Thresholds; Mode = PixelMode.Judged; }
    }
}
