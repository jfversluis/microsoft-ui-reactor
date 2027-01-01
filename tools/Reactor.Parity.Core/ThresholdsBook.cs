using System.Globalization;
using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>A reviewed set of calibrated thresholds keyed by capture profile (spec 909 PX7, §4.6; rev 3.3, K1):
/// <c>parity/thresholds.json</c> is the reviewed copy of the <c>parity-calibration</c> branch's entries.</summary>
public sealed record ThresholdsEntry(string Profile, string Platform, string CalibrationRun, IReadOnlyDictionary<string, string> Hard, Thresholds Thresholds);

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
