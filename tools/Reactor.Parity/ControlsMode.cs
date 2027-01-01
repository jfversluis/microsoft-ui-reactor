using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>`controls` (spec 909 §5.3, §9 item 4): every negative control of a control app against its unmutated original,
/// with only its target oracle enabled, judged by <see cref="ControlVerdict"/>. A mutant is either selected at launch
/// (ParityFixture, <c>"mutant"</c>) or a separately built app (<c>--mutant-apps &lt;dir&gt;/&lt;name&gt;</c>). Where a mutant's
/// field is aliased on a platform (<c>"aliased"</c>), the oracle named there is the one that must catch it. Writes
/// controls.json; exits 0 only when every mutant is caught.</summary>
public static class ControlsMode
{
    sealed record MutantSpec(string Name, string Oracle, string? Mutant, string? Flow, string? Change, Dictionary<string, string>? Aliased, List<string>? Platforms, List<string>? Uncovered);

    static readonly string[] Own = ["mutants", "mutant-apps", "out", "only"];

    public static int Run(Args a)
    {
        var platform = Sessions.ParsePlatform(a.Get("platform"));
        var outRoot = Directory.CreateDirectory(a.Get("out")).FullName;
        var mutants = JsonSerializer.Deserialize<List<MutantSpec>>(File.ReadAllText(a.Get("mutants")), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var only = a.Optional("only")?.Split(',').ToHashSet(StringComparer.OrdinalIgnoreCase);
        var results = new List<object>();
        var allCaught = true;
        // a platform-scoped mutant (NC-chrome-win, NC-offset-win) runs only where it applies (§5.3)
        foreach (var m in mutants.Where(m => (only is null || only.Contains(m.Name))
            && (m.Platforms is null || m.Platforms.Any(p => string.Equals(p, platform.ToString(), StringComparison.OrdinalIgnoreCase)))))
        {
            var oracleName = m.Aliased?.FirstOrDefault(kv => string.Equals(kv.Key, platform.ToString(), StringComparison.OrdinalIgnoreCase)).Value ?? m.Oracle;
            var oracle = Enum.Parse<Oracle>(oracleName, ignoreCase: true);
            var dir = Path.Combine(outRoot, m.Name);
            var args = a.All.Where(kv => !Own.Contains(kv.Key)).SelectMany(kv => new[] { "--" + kv.Key, kv.Value }).ToList();
            args.AddRange(["--out", dir, "--oracles", oracle.ToString().ToLowerInvariant()]);
            if (m.Flow is { } flow) args.AddRange(["--flow", flow]);
            if (m.Mutant is { } sel) args.AddRange(["--port-mutant", sel]);
            else
            {
                var app = Path.Combine(a.Get("mutant-apps"), m.Name);
                // <name>.apk (UiAutomator2 rejects a path without the extension), <name>.app, <name>, or <name>.path naming it
                var resolved = new[] { app + ".apk", app + ".app", app }.FirstOrDefault(c => File.Exists(c) || Directory.Exists(c))
                    ?? (File.Exists(app + ".path") ? File.ReadAllText(app + ".path").Trim() : app);
                args.AddRange(["--port", resolved]);
            }
            if (oracle == Parity.Oracle.Pixels && a.Optional("thresholds") is null) args.AddRange(["--thresholds", a.Get("default-thresholds")]);
            int exit;
            try { exit = RunMode.Run(new Args(args)); }
            catch (Exception ex) { Console.Error.WriteLine($"{m.Name}: {ex.Message}"); exit = -1; }
            var reportPath = Path.Combine(dir, "report.json");
            var verdict = File.Exists(reportPath) ? ControlVerdict.Judge(ReportWriter.Read(reportPath), oracle) : new(ControlOutcome.Inconclusive, "no report");
            // §5.3: where the target field isn't observed and pixels mustn't stand in (accessibility metadata), the mutant is
            // reported uncovered — and still run, so a platform that starts observing it makes the record stale.
            var uncovered = m.Uncovered?.Any(p => string.Equals(p, platform.ToString(), StringComparison.OrdinalIgnoreCase)) == true;
            var outcome = !uncovered ? verdict.Outcome.ToString()
                : verdict.Outcome == ControlOutcome.Survived ? "Uncovered"
                : verdict.Outcome == ControlOutcome.Caught ? "StaleUncovered" : verdict.Outcome.ToString();
            allCaught &= outcome is "Caught" or "Uncovered";
            results.Add(new { m.Name, oracle = oracle.ToString(), outcome, verdict.Detail, exit, m.Change });
            Console.WriteLine($"{m.Name} ({oracle}): {outcome} — {verdict.Detail}");
        }
        File.WriteAllText(Path.Combine(outRoot, "controls.json"), JsonSerializer.Serialize(new { platform = platform.ToString(), app = a.Get("app-name", "fixture"), results }, new JsonSerializerOptions { WriteIndented = true }));
        return allCaught ? 0 : 1;
    }
}
