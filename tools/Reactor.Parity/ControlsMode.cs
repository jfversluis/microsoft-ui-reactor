using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>`controls` (spec 909 §5.3, §9 item 4): every negative control of a control app against its unmutated original,
/// with only its target oracle enabled, judged by <see cref="ControlVerdict"/>. A mutant is either selected at launch
/// (ParityFixture, <c>"mutant"</c>) or a separately built app (<c>--mutant-apps &lt;dir&gt;/&lt;name&gt;</c>). Where a mutant's
/// field is aliased on a platform (<c>"aliased"</c>), the oracle named there is the one that must catch it. Writes
/// controls.json; exits 0 only when every mutant is caught.</summary>
public static class ControlsMode
{
    static readonly string[] Own = ["mutants", "mutant-apps", "out", "only"];

    public static int Run(Args a)
    {
        var platform = Sessions.ParsePlatform(a.Get("platform"));
        var outRoot = Directory.CreateDirectory(a.Get("out")).FullName;
        var mutants = GateChecks.LoadMutants(File.ReadAllText(a.Get("mutants")));
        var only = a.Optional("only")?.Split(',').ToHashSet(StringComparer.OrdinalIgnoreCase);
        var results = new List<object>();
        var skipsPath = a.Get("skips", "parity/skip-inventory.json");
        var skips = File.Exists(skipsPath) ? GateChecks.LoadSkips(File.ReadAllText(skipsPath)) : [];
        var allCaught = true;
        // a platform-scoped mutant (NC-chrome-win, NC-offset-win) runs only where it applies (§5.3)
        foreach (var m in mutants.Where(m => (only is null || only.Contains(m.Name)) && m.AppliesTo(platform.ToString())))
        {
            var oracle = m.OracleFor(platform.ToString());
            var dir = Path.Combine(outRoot, m.Name);
            // K2: a fresh report or none — an earlier run's report never stands in for this one
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            var startedAt = DateTimeOffset.UtcNow;
            string identity;
            var args = a.All.Where(kv => !Own.Contains(kv.Key)).SelectMany(kv => new[] { "--" + kv.Key, kv.Value }).ToList();
            args.AddRange(["--out", dir, "--oracles", oracle.ToString().ToLowerInvariant()]);
            if (m.Flow is { } flow) args.AddRange(["--flow", flow]);
            if (m.Mutant is { } sel) { args.AddRange(["--port-mutant", sel]); identity = sel; }
            else
            {
                var app = Path.Combine(a.Get("mutant-apps"), m.Name);
                // <name>.apk (UiAutomator2 rejects a path without the extension), <name>.app, <name>, or <name>.path naming it
                var resolved = new[] { app + ".apk", app + ".app", app }.FirstOrDefault(c => File.Exists(c) || Directory.Exists(c))
                    ?? (File.Exists(app + ".path") ? File.ReadAllText(app + ".path").Trim() : app);
                args.AddRange(["--port", resolved]);
                identity = resolved;
            }
            // a pixel control judges with the run's calibrated book when given (gate), else the floors (feedback)
            if (oracle == Parity.Oracle.Pixels && a.Optional("thresholds") is null && a.Optional("thresholds-book") is null) args.AddRange(["--thresholds", a.Get("default-thresholds")]);
            int exit;
            try { exit = RunMode.Run(new Args(args)); }
            catch (Exception ex) { Console.Error.WriteLine($"{m.Name}: {ex.Message}"); exit = -1; }
            var reportPath = Path.Combine(dir, "report.json");
            var report = File.Exists(reportPath) ? ReportWriter.Read(reportPath) : null;
            var verdict = report is not null ? ControlVerdict.Judge(report, oracle, skips) : new(ControlOutcome.Inconclusive, "no report");
            // §5.3: a control comes out as required — Caught; Uncovered where its field is a named coverage loss (it still
            // runs, so a platform that starts observing it makes the record stale); or what it declares (NC-noop-action
            // must stay Inconclusive for its declared failure, from a fresh report, K2).
            var required = m.Required(platform.ToString());
            var outcome = GateChecks.OutcomeOfRun(m, platform.ToString(), report, startedAt, identity, skips);
            allCaught &= GateChecks.AsRequired(outcome, required);
            results.Add(new { m.Name, oracle = oracle.ToString(), outcome, required, verdict.Detail, exit, m.Change });
            Console.WriteLine($"{m.Name} ({oracle}): {outcome} — {verdict.Detail}");
        }
        File.WriteAllText(Path.Combine(outRoot, "controls.json"), JsonSerializer.Serialize(new { platform = platform.ToString(), app = a.Get("app-name", "fixture"), results }, new JsonSerializerOptions { WriteIndented = true }));
        return allCaught ? 0 : 1;
    }
}
