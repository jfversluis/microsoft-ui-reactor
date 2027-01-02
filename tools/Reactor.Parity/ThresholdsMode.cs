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
        var registries = GateChecks.MandatoryApps.ToDictionary(app => app, app => GateChecks.LoadRegistry(a.Get("repo", "."), app), StringComparer.Ordinal);
        var found = FoundControls(roots).ToList();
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
            if (result.Failure is not null || result.Thresholds is null)
            {
                Console.Error.WriteLine($"profile {group.Key} ({platforms[0]}; {apps}): {result.Failure}: left out");
                failed = true;
                continue;
            }
            var hard = docs[0].Doc.RootElement.GetProperty("hard").Deserialize<Dictionary<string, string>>()!;
            var run = docs[0].Doc.RootElement.TryGetProperty("calibrationRun", out var cr) ? cr.GetString() ?? "local" : "local";
            // rev 3.11 (§4.2): tolerances per checkpoint; an unstable checkpoint is recorded as a named pixel coverage loss
            // (the gate requires the owner's approval of each), never a reason to leave the profile out
            var entry = new ThresholdsEntry(group.Key, platforms[0]!, run, hard, result.Thresholds)
            {
                StabilityTol = result.StabilityTol, Absorbed = result.Absorbed, Tolerances = result.Tolerances, Unstable = result.UnstableDetail,
            };
            foreach (var u in result.UnstableDetail)
                Console.WriteLine($"  unstable {u.Checkpoint} ({u.Pixels} px, Δ{u.MaxDelta}: {u.Reason}) — named loss {ThresholdsEntry.LossId(group.Key, u.Checkpoint)}");
            // §4.3a (rev 3.6, 3.7): the positive control at the calibrated tolerance — exactly the pixel-only controls the
            // registries declare for this platform, each present once, of this profile, reached, settled and still caught
            var expected = PixelControls.Expected(registries, platforms[0]!);
            var (margins, controlProblems) = PixelControls.Judge(expected, found, group.Key, entry.For);
            foreach (var m in margins) Console.WriteLine($"  control {m.App}/{m.Name}: {(m.Caught ? "caught" : "NOT caught")} ({m.Detail}){(m.BelowLadder ? " — below the ladder's 4×" : "")}");
            // rev 3.7: every declared theme sentinel validated on the original's light and dark launches
            var sentinelRecords = new Dictionary<string, SentinelRecord>(StringComparer.Ordinal);
            foreach (var (dir, doc) in docs)
            {
                var app = doc.RootElement.GetProperty("app").GetString()!;
                var declared = doc.RootElement.TryGetProperty("themeSentinels", out var ts) ? ts.Deserialize<List<string>>()! : [];
                if (declared.Count == 0) continue;
                var readings = doc.RootElement.TryGetProperty("themeReadings", out var tr) ? tr.Deserialize<List<ThemeReading>>(ReportWriter.Json)! : [];
                var misses = doc.RootElement.TryGetProperty("sentinelMisses", out var sm) ? sm.Deserialize<List<SentinelMiss>>(ReportWriter.Json)! : [];
                var sessions = doc.RootElement.TryGetProperty("sessions", out var ss) ? ss.GetInt32() : 0;
                var (records, sentinelProblems) = ThemeSentinels.Calibrate(declared, readings, misses, sessions);
                controlProblems = [.. controlProblems, .. sentinelProblems.Select(x => $"{app}: {x}")];
                foreach (var (id, rec) in records) sentinelRecords[$"{app}:{id}"] = rec;
            }
            if (expected.Count == 0 || controlProblems.Count > 0)
            {
                Console.Error.WriteLine($"profile {group.Key} ({platforms[0]}): {(expected.Count == 0 ? "the registries declare no pixel-only control here" : string.Join("; ", controlProblems))}: left out");
                failed = true;
                continue;
            }
            entries.Add(entry with { Controls = margins, ThemeSentinels = sentinelRecords });
            Console.WriteLine($"profile {group.Key} ({platforms[0]}; {apps}; {corpus.Count} checkpoints): {result.Thresholds}; per-checkpoint tolerances up to {result.StabilityTol}"
                + (result.Absorbed.Count > 0 ? $"; absorbed {string.Join(", ", result.Absorbed.Select(x => $"{x.Checkpoint} {x.Pixels} px at Δ{x.MaxDelta} (tol {x.Tol})"))}" : "")
                + (result.UnstableDetail.Count > 0 ? $"; {result.UnstableDetail.Count} unstable checkpoint(s), each a named loss" : ""));
        }
        File.WriteAllText(a.Get("out"), ThresholdsBook.Save(entries));
        return failed || entries.Count == 0 ? 1 : 0;
    }

    /// <summary>Every control run under the roots: its app (controls.json's, else its path's), name, report and images.</summary>
    static IEnumerable<PixelControls.Found> FoundControls(IEnumerable<string> roots)
    {
        foreach (var f in roots.SelectMany(r => Directory.EnumerateFiles(r, "controls.json", SearchOption.AllDirectories)).Order(StringComparer.Ordinal))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(f));
            var dir = Path.GetDirectoryName(Path.GetFullPath(f))!;
            var app = doc.RootElement.TryGetProperty("app", out var ap) ? ap.GetString()! : ReportMode.AppFromPath(f);
            foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
            {
                var name = r.GetProperty("Name").GetString()!;
                var reportPath = Path.Combine(dir, name, "report.json");
                if (!File.Exists(reportPath)) continue;
                var baseDir = Path.Combine(dir, name);
                yield return new(app, name, ReportWriter.Read(reportPath), rel => PixelControls.EvidencePath(baseDir, rel) is { } f ? RgbaImage.Load(f) : null);
            }
        }
    }
}
