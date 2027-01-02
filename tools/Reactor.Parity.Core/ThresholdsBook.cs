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
}

/// <summary>A pixel-only negative control judged at a profile's calibrated thresholds (rev 3.6): caught or not, and its
/// margin — the largest ratio of a branch's value to its threshold (above 1 is caught).</summary>
public sealed record ControlMargin(string App, string Name, bool Caught, double Margin, string Detail);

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
