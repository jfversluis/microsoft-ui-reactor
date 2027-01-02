using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>`thresholds` (spec 909 §4, PX7; rev 3.3, K1): every calibration under <c>--in</c> grouped by capture profile —
/// the three control apps' N = 10 captures of one profile are one corpus (§4.1) — and each profile's thresholds derived
/// from its corpus. Writes a thresholds book (<c>--out</c>) for review; the reviewed copy is <c>parity/thresholds.json</c>.
/// A profile whose corpus is unstable, failed, incomplete (flow errors) or mixes platforms is reported and left out.</summary>
public static class ThresholdsMode
{
    public static int Run(Args a)
    {
        var entries = new List<ThresholdsEntry>();
        var required = a.Get("require-apps", string.Join(",", GateChecks.MandatoryApps)).Split(',', StringSplitOptions.RemoveEmptyEntries);
        var failed = false;
        var roots = a.Get("in").Split(',', StringSplitOptions.RemoveEmptyEntries);
        var calibrations = roots
            .SelectMany(root => Directory.EnumerateFiles(root, "calibration.json", SearchOption.AllDirectories))
            .Select(f => (Dir: Path.GetDirectoryName(Path.GetFullPath(f))!, Doc: JsonDocument.Parse(File.ReadAllText(f))))
            .ToList();
        foreach (var group in calibrations.GroupBy(c => c.Doc.RootElement.TryGetProperty("profile", out var p) ? p.GetString() ?? "" : ""))
        {
            if (group.Key.Length == 0) { Console.Error.WriteLine($"{group.Count()} calibration(s) without a profile: left out"); failed = true; continue; }
            var docs = group.ToList();
            var platforms = docs.Select(c => c.Doc.RootElement.GetProperty("platform").GetString()).Distinct().ToList();
            var errors = docs.SelectMany(c => c.Doc.RootElement.TryGetProperty("flowErrors", out var e) ? e.EnumerateArray().Select(x => x.GetString()) : []).ToList();
            if (platforms.Count != 1 || errors.Count > 0)
            {
                Console.Error.WriteLine($"profile {group.Key}: {(platforms.Count != 1 ? "mixed platforms" : $"{errors.Count} flow error(s)")}: left out");
                failed = true;
                continue;
            }
            // §4.1: the three control apps of a profile are one corpus — a run that calibrated only some of them never
            // records the profile (runs 53210097334 and 53220181446 overwrote Android's with ParityFixture alone)
            var missing = Calibration.MissingApps(docs.Select(c => c.Doc.RootElement.GetProperty("app").GetString() ?? ""), required);
            if (missing.Count > 0)
            {
                Console.Error.WriteLine($"profile {group.Key} ({platforms[0]}): incomplete corpus, no calibration of {string.Join(", ", missing)}: left out");
                failed = true;
                continue;
            }
            var corpus = new Dictionary<string, IReadOnlyList<RgbaImage>>(StringComparer.Ordinal);
            foreach (var (dir, doc) in docs)
                foreach (var (k, v) in CalibrateMode.Captures(Path.Combine(dir, "captures"), $"{doc.RootElement.GetProperty("app").GetString()}:"))
                    corpus[k] = v;
            var result = Calibration.Derive(NoiseTable.Build(corpus));
            var apps = string.Join(", ", docs.Select(c => c.Doc.RootElement.GetProperty("app").GetString()).Distinct());
            if (result.Failure is not null || result.Unstable.Count > 0 || result.Thresholds is null)
            {
                Console.Error.WriteLine($"profile {group.Key} ({platforms[0]}; {apps}): {result.Failure ?? "unstable: " + string.Join(", ", result.Unstable)}: left out");
                failed = true;
                continue;
            }
            var hard = docs[0].Doc.RootElement.GetProperty("hard").Deserialize<Dictionary<string, string>>()!;
            var run = docs[0].Doc.RootElement.TryGetProperty("calibrationRun", out var cr) ? cr.GetString() ?? "local" : "local";
            // rev 3.6: the positive control at the calibrated tolerance — every pixel-only negative control of this profile,
            // required Caught, must still be caught at these thresholds; one that isn't fails the profile
            var margins = PixelControls(roots, group.Key, result.Thresholds).ToList();
            var lost = margins.Where(m => !m.Caught).ToList();
            foreach (var m in margins) Console.WriteLine($"  control {m.App}/{m.Name}: {(m.Caught ? "caught" : "NOT caught")} ({m.Detail})");
            if (margins.Count == 0 || lost.Count > 0)
            {
                Console.Error.WriteLine($"profile {group.Key} ({platforms[0]}): {(margins.Count == 0 ? "no pixel-only control ran in this profile" : $"{string.Join(", ", lost.Select(m => $"{m.App}/{m.Name}"))} not caught at tol {result.Thresholds.Tol}")}: left out");
                failed = true;
                continue;
            }
            entries.Add(new(group.Key, platforms[0]!, run, hard, result.Thresholds) { StabilityTol = result.StabilityTol, Absorbed = result.Absorbed, Controls = margins });
            Console.WriteLine($"profile {group.Key} ({platforms[0]}; {apps}; {corpus.Count} checkpoints): {result.Thresholds}; stability judged at tol {result.StabilityTol}"
                + (result.Absorbed.Count > 0 ? $"; tol absorbs {string.Join(", ", result.Absorbed.Select(x => $"{x.Checkpoint} {x.Pixels} px at Δ{x.MaxDelta}"))}" : ""));
        }
        File.WriteAllText(a.Get("out"), ThresholdsBook.Save(entries));
        return failed || entries.Count == 0 ? 1 : 0;
    }

    /// <summary>Every pixel-only negative control (oracle Pixels, required Caught) whose report is of this profile, each
    /// checkpoint re-diffed from its images at the calibrated thresholds.</summary>
    static IEnumerable<ControlMargin> PixelControls(IEnumerable<string> roots, string profile, Thresholds t)
    {
        foreach (var f in roots.SelectMany(r => Directory.EnumerateFiles(r, "controls.json", SearchOption.AllDirectories)).Order(StringComparer.Ordinal))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(f));
            var dir = Path.GetDirectoryName(Path.GetFullPath(f))!;
            foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            {
                if (!string.Equals(r.GetProperty("oracle").GetString(), "Pixels", StringComparison.OrdinalIgnoreCase)) continue;
                if ((r.TryGetProperty("required", out var req) ? req.GetString() : "Caught") != "Caught") continue;
                var name = r.GetProperty("Name").GetString()!;
                var reportPath = Path.Combine(dir, name, "report.json");
                if (!File.Exists(reportPath)) continue;
                var report = ReportWriter.Read(reportPath);
                if (report.Header.ProfileHash != profile) continue;
                var app = report.Matrix.FirstOrDefault()?.App ?? "?";
                var cps = report.Checkpoints.Where(c => c.Pixels is not null).Select(c =>
                {
                    var o = Path.Combine(dir, name, c.Pixels!.Original);
                    var p = Path.Combine(dir, name, c.Pixels.Port);
                    return ($"{c.Flow}/{c.Checkpoint}", File.Exists(o) && File.Exists(p) ? ControlMargins.Margin(RgbaImage.Load(o), RgbaImage.Load(p), t) : null);
                });
                yield return ControlMargins.Judge(app, name, cps);
            }
        }
    }
}
