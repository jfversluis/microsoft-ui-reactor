using System.Reflection;
using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>`report` (spec 909 §11): merges every <c>report.json</c> under <c>--in</c> (comma-separated roots; negative
/// controls' reports under a <c>controls</c> directory are left out, they have their own verdicts) into one report in
/// <c>--out</c>, with the legs' flow failures, the control verdicts, the named coverage losses and the Mac watcher's
/// answers (PK5). Without <c>--gate</c> it exits 0 only when every checkpoint passed, no flow failed outside the skip
/// inventory and every control came out as required (H1). With <c>--gate</c> it also checks the exact checkpoint set
/// (<c>--expect app:platform:flows.dll,…</c>), the exact control set for those apps × platforms (H4), the coverage-loss
/// file's presence, Release evidence (H6) and the verdict against <c>--exit</c> (the legs' worst exit code).</summary>
public static class ReportMode
{
    // legs named <app>-<platform> (artifacts) or <app>-windows/…: the app is the directory's first segment before '-'
    static string AppFromPath(string controlsJson)
    {
        var parts = Path.GetFullPath(controlsJson).Replace('\\', '/').Split('/');
        var i = Array.FindLastIndex(parts, p => p == "controls" || p.EndsWith("-controls", StringComparison.Ordinal));
        return i > 0 ? parts[i - 1].Split('-')[0] : "?";
    }

    public static int Run(Args a)
    {
        var outDir = Directory.CreateDirectory(a.Get("out")).FullName;
        var roots = a.Get("in").Split(',', StringSplitOptions.RemoveEmptyEntries);
        var legs = roots
            .SelectMany(root => Directory.EnumerateFiles(root, "report.json", SearchOption.AllDirectories))
            .Where(f => !Path.GetFullPath(f).Replace('\\', '/').Split('/').Any(seg => seg == "controls" || seg.EndsWith("-controls", StringComparison.Ordinal)))
            .Where(f => Path.GetFullPath(Path.GetDirectoryName(f)!) != outDir)
            .Order(StringComparer.Ordinal)
            .Select(f => new ReportMerge.Leg(ReportWriter.Read(f), Path.GetDirectoryName(Path.GetFullPath(f))!)).ToList();
        var merged = ReportMerge.Merge(legs, outDir, Environment.GetEnvironmentVariable("GITHUB_SHA") ?? "local", Environment.GetEnvironmentVariable("GITHUB_RUN_ID"));

        var controls = new List<ControlRow>();
        foreach (var f in roots.SelectMany(root => Directory.EnumerateFiles(root, "controls.json", SearchOption.AllDirectories)).Order(StringComparer.Ordinal))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(f));
            var platform = doc.RootElement.GetProperty("platform").GetString()!;
            var app = doc.RootElement.TryGetProperty("app", out var ap) ? ap.GetString()! : AppFromPath(f);
            foreach (var r in doc.RootElement.GetProperty("results").EnumerateArray())
                controls.Add(new(app, platform, r.GetProperty("Name").GetString()!, r.GetProperty("oracle").GetString()!, r.GetProperty("outcome").GetString()!, r.GetProperty("Detail").GetString() ?? "")
                {
                    Required = r.TryGetProperty("required", out var req) ? req.GetString()! : "Caught",
                });
        }
        var lossesPath = a.Get("losses", "parity/coverage-losses.json");
        var losses = File.Exists(lossesPath) ? JsonSerializer.Deserialize<List<CoverageLoss>>(File.ReadAllText(lossesPath), ReportWriter.Json)! : [];
        merged = ReportMerge.WithLosses(merged, losses, controls);
        // PK5 (H3): the Mac watcher's answers are ledgered dismissals in the report
        var dismissals = roots.SelectMany(root => Directory.EnumerateFiles(root, "dialog-watch.jsonl", SearchOption.AllDirectories))
            .SelectMany(f => File.ReadLines(f).Where(l => l.Contains("\"answered\"", StringComparison.Ordinal))
                .Select(l => new RetryRecord(Path.GetRelativePath(outDir, f), "runner-agent-tcc-dialog (watcher)", 0, l))).ToList();
        merged = merged with { Retries = [.. merged.Retries, .. dismissals] };
        var inventoryPath = a.Get("skips", "parity/skip-inventory.json");
        var inventory = File.Exists(inventoryPath) ? JsonSerializer.Deserialize<List<GateChecks.SkipEntry>>(File.ReadAllText(inventoryPath), ReportWriter.Json)! : [];
        ReportWriter.Write(merged, outDir);

        var failures = GateChecks.Failures(merged, inventory);
        var controlsOff = controls.Where(c => !c.AsRequired).Select(c => $"control {c.App}/{c.Platform}/{c.Name}: {c.Outcome}, must be {c.Required}").ToList();
        Console.WriteLine($"merged {legs.Count} report(s): {merged.Checkpoints.Count(c => c.Passed)}/{merged.Checkpoints.Count} checkpoints passed; "
            + $"{failures.Count} flow failure(s)/failed cell(s); {controls.Count - controlsOff.Count}/{controls.Count} controls as required; {losses.Count} named coverage loss(es)");
        if (a.Optional("gate") is null)
        {
            foreach (var p in failures.Concat(controlsOff)) Console.Error.WriteLine(p);
            return merged.Checkpoints.All(c => c.Passed) && failures.Count == 0 && controlsOff.Count == 0 ? 0 : 1;
        }

        var expected = new List<CheckpointKey>();
        var expectedControls = new List<GateChecks.ExpectedControls>();
        foreach (var e in a.Get("expect").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = e.Split(':', 3);
            var platform = Sessions.ParsePlatform(parts[1]);
            var flows = FlowDiscovery.Discover(Assembly.LoadFrom(Path.GetFullPath(parts[2])));
            expected.AddRange(ReportMerge.Expected(parts[0], platform, flows));
            var mutantsPath = parts[0] == "fixture" ? "parity/fixture/mutants.json" : $"parity/apps/{parts[0]}/mutants/mutants.json";
            if (File.Exists(mutantsPath)) expectedControls.Add(new(parts[0], platform.ToString(), GateChecks.LoadMutants(File.ReadAllText(mutantsPath))));
        }
        var apps = expected.Select(k => k.App).ToHashSet(StringComparer.Ordinal);
        var verdict = ReportMerge.Gate(merged, expected, new HashSet<CheckpointKey>(), int.Parse(a.Get("exit", "0")));
        var extra = new List<string>();
        extra.AddRange(GateChecks.Failures(merged, inventory, apps));
        extra.AddRange(GateChecks.Controls(expectedControls, controls));
        if (!File.Exists(lossesPath)) extra.Add($"{lossesPath} is missing: the named coverage losses are part of the gate (H4)");
        extra.AddRange(GateChecks.Configurations(legs.Where(l => l.Report.Matrix.Any(m => apps.Contains(m.App))).Select(l => (l.Dir, l.Report.Header.Environment))));
        extra.AddRange(legs.Where(l => l.Report.Header.Environment.GetValueOrDefault("winInput") == "keyboard").Select(l => $"leg {l.Dir}: PARITY_WIN_INPUT=keyboard is measurement-only (PR4a)"));
        if (extra.Count > 0) verdict = new(false, [.. verdict.Problems, .. extra]);
        File.WriteAllText(Path.Combine(outDir, "gate.json"), JsonSerializer.Serialize(new { verdict.Passed, verdict.Problems, expected = expected.Count, controls = expectedControls.Sum(c => c.Mutants.Count(m => m.AppliesTo(c.Platform))) }, ReportWriter.Json));
        foreach (var p in verdict.Problems) Console.Error.WriteLine($"gate: {p}");
        Console.WriteLine(verdict.Passed ? $"gate passed: {expected.Count} checkpoint(s)" : $"gate FAILED: {verdict.Problems.Count} problem(s)");
        return verdict.Passed ? 0 : 1;
    }
}
