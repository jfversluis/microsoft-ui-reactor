using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>One negative control as declared in a <c>mutants.json</c> (§5.3).</summary>
/// <summary>The failure an expected-Inconclusive control must show (rev 3.3, K2): its kind, and when given the step (its name
/// and argument, e.g. <c>WaitFor(fx_push)</c>) and the cause (the exception type).</summary>
public sealed record ExpectedFailure(string Kind, string? Step = null, string? Cause = null)
{
    public bool Matches(FlowFailure f) => f.Side == "port" && f.Kind == Kind
        && (Step is null || (f.Step is { } s && s[(s.IndexOf(':') + 1)..] == Step))
        && (Cause is null || f.Cause == Cause);
}

public sealed record MutantSpec(string Name, string Oracle, string? Mutant, string? Patch, string? Flow, string? Change,
    Dictionary<string, string>? Aliased, List<string>? Platforms, List<string>? Uncovered, string? Expect, ExpectedFailure? ExpectFailure = null)
{
    /// <summary>The oracle that must catch it on a platform (its alias there, T2).</summary>
    public Oracle OracleFor(string platform) => Enum.Parse<Oracle>(
        Aliased?.FirstOrDefault(kv => string.Equals(kv.Key, platform, StringComparison.OrdinalIgnoreCase)).Value ?? Oracle, ignoreCase: true);

    static bool Has(List<string>? list, string platform) => list?.Any(p => string.Equals(p, platform, StringComparison.OrdinalIgnoreCase)) == true;

    public bool AppliesTo(string platform) => Platforms is null || Has(Platforms, platform);

    /// <summary>What the control must come out as on a platform: <c>Caught</c>; <c>Uncovered</c> where its field is a named
    /// coverage loss (it must survive); or what <c>expect</c> declares (<c>Inconclusive</c> for H2's no-op control).</summary>
    public string Required(string platform) => Expect ?? (Has(Uncovered, platform) ? "Uncovered" : "Caught");
}

/// <summary>Gate mode's checks beyond the checkpoint set (rev 3.1): the control set (H4), the flow failures and Failed
/// cells (H1), the skip inventory (H5), Release evidence (H6).</summary>
public static class GateChecks
{
    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static IReadOnlyList<MutantSpec> LoadMutants(string json) => JsonSerializer.Deserialize<List<MutantSpec>>(json, Json) ?? [];

    /// <summary>J3 (rev 3.2): the control apps whose negative controls the gate always requires (§5.1).</summary>
    public static readonly IReadOnlyList<string> MandatoryApps = ["fixture", "calculator", "weathertwentyone"];

    public static string RegistryPath(string repoRoot, string app) => app == "fixture"
        ? Path.Combine(repoRoot, "parity", "fixture", "mutants.json")
        : Path.Combine(repoRoot, "parity", "apps", app, "mutants", "mutants.json");

    /// <summary>J3: an app's control registry. A missing or empty registry is an error, never an app without controls.</summary>
    public static IReadOnlyList<MutantSpec> LoadRegistry(string repoRoot, string app)
    {
        var path = RegistryPath(repoRoot, app);
        if (!File.Exists(path)) throw new FileNotFoundException($"{app}: the control registry {path} is missing (J3)", path);
        var mutants = LoadMutants(File.ReadAllText(path));
        return mutants.Count > 0 ? mutants : throw new InvalidDataException($"{app}: the control registry {path} is empty (J3)");
    }

    /// <summary>The outcome a control run shows, given what it must be (§5.3, rev 3.0 S4): <c>Uncovered</c> when it must
    /// survive and did, <c>StaleUncovered</c> when it must survive and was caught.</summary>
    public static string Outcome(ControlOutcome verdict, string required) => (required, verdict) switch
    {
        ("Uncovered", ControlOutcome.Survived) => "Uncovered",
        ("Uncovered", ControlOutcome.Caught) => "StaleUncovered",
        _ => verdict.ToString(),
    };

    public static bool AsRequired(string outcome, string required) => outcome == required;

    /// <summary>A control run's outcome (§5.3; rev 3.2, 3.3 K2), from its own report: there must be one, written for this
    /// run and this mutant (<paramref name="identity"/>: the launch-selected mutant, or the built port's path, as the
    /// header records it) — else nothing is evidence and an expected-Inconclusive control is <c>InconclusiveOtherCause</c>.
    /// An expected Inconclusive must also be inconclusive for its declared reason: a port failure of the expected kind,
    /// step and cause.</summary>
    public static string OutcomeOfRun(MutantSpec m, string platform, Report? report, DateTimeOffset startedAt, string identity, IReadOnlyList<SkipEntry> inventory)
    {
        var required = m.Required(platform);
        var fresh = report is not null && report.Header.Date >= startedAt
            && (report.Header.Environment.GetValueOrDefault("portMutant") == identity || report.Header.Environment.GetValueOrDefault("portApp") == identity);
        if (!fresh) return required == "Inconclusive" ? "InconclusiveOtherCause" : "Inconclusive";
        var outcome = Outcome(ControlVerdict.Judge(report!, m.OracleFor(platform), inventory).Outcome, required);
        return outcome == "Inconclusive" && m.ExpectFailure is { } ef && !report!.FlowFailures.Any(ef.Matches) ? "InconclusiveOtherCause" : outcome;
    }

    public sealed record ExpectedControls(string App, string Platform, IReadOnlyList<MutantSpec> Mutants);

    /// <summary>H4: every applicable mutant of every expected app × platform exactly once, as required; an expected app ×
    /// platform with no control rows at all fails too.</summary>
    public static IReadOnlyList<string> Controls(IReadOnlyList<ExpectedControls> expected, IReadOnlyList<ControlRow> rows)
    {
        var problems = new List<string>();
        foreach (var e in expected)
        {
            var mine = rows.Where(r => r.App == e.App && string.Equals(r.Platform, e.Platform, StringComparison.OrdinalIgnoreCase)).ToList();
            var applicable = e.Mutants.Where(m => m.AppliesTo(e.Platform)).ToList();
            if (applicable.Count > 0 && mine.Count == 0) { problems.Add($"controls {e.App}/{e.Platform}: none ran"); continue; }
            foreach (var m in applicable)
            {
                var got = mine.Where(r => r.Name == m.Name).ToList();
                var required = m.Required(e.Platform);
                if (got.Count == 0) problems.Add($"control {e.App}/{e.Platform}/{m.Name}: missing");
                else if (got.Count > 1) problems.Add($"control {e.App}/{e.Platform}/{m.Name}: {got.Count} results");
                else if (!AsRequired(got[0].Outcome, required)) problems.Add($"control {e.App}/{e.Platform}/{m.Name}: {got[0].Outcome}, must be {required}");
            }
            foreach (var r in mine.Where(r => applicable.All(m => m.Name != r.Name))) problems.Add($"control {e.App}/{e.Platform}/{r.Name}: not declared");
        }
        return problems;
    }

    /// <summary>An inventoried skipped step (PF3, PO10; rev 3.2): it needs an approver to count, and is listed under
    /// coverage in every report.</summary>
    public sealed record SkipEntry(string App, string Platform, string Flow, string Step, string Reason, string? ApprovedBy = null);

    public static IReadOnlyList<SkipEntry> LoadSkips(string json) => JsonSerializer.Deserialize<List<SkipEntry>>(json, Json) ?? [];

    /// <summary>A skipped-step failure the inventory names (app, platform, flow, step) with an approver.</summary>
    public static SkipEntry? Inventoried(FlowFailure f, IReadOnlyList<SkipEntry> inventory)
    {
        if (f.Kind != "skipped-step") return null;
        var step = f.Detail.Contains(':') ? f.Detail[(f.Detail.IndexOf(':') + 1)..] : f.Detail;
        return inventory.FirstOrDefault(s => s.App == f.App && string.Equals(s.Platform, f.Platform, StringComparison.OrdinalIgnoreCase)
            && s.Flow == f.Flow && s.Step == step && !string.IsNullOrWhiteSpace(s.ApprovedBy));
    }

    /// <summary>H1/H5: every Failed matrix cell and every flow failure fails, except a skipped step the inventory names
    /// (by app, platform, flow and step name).</summary>
    public static IReadOnlyList<string> Failures(Report r, IReadOnlyList<SkipEntry> inventory, IReadOnlySet<string>? apps = null)
    {
        bool Mine(string app) => apps is null || apps.Contains(app);
        var problems = r.Matrix.Where(c => Mine(c.App) && c.Status == CellStatus.Failed).Select(c => $"failed cell: {c.App}/{c.Platform}").ToList();
        foreach (var f in r.FlowFailures.Where(f => Mine(f.App)))
        {
            if (Inventoried(f, inventory) is not null) continue;
            problems.Add($"flow failure: {f.App}/{f.Platform}/{f.Flow}/{f.Side}: {f.Kind}: {f.Detail}");
        }
        return problems;
    }

    /// <summary>K1 (rev 3.3): a gated leg's pixels must have been judged — mode <c>judged</c>, thresholds calibrated for the
    /// leg's own profile, and pixel evidence on every checkpoint. Measure mode, no pixel evidence, or another profile's
    /// thresholds fail; until calibration exists, the gate fails for exactly this reason.</summary>
    public static IReadOnlyList<string> Pixels(IEnumerable<(string Leg, Report Report)> legs)
    {
        var problems = new List<string>();
        foreach (var (leg, r) in legs)
        {
            var env = r.Header.Environment;
            var mode = env.GetValueOrDefault("pixels") ?? "unrecorded";
            if (mode != PixelMode.Judged) { problems.Add($"leg {leg}: pixels {mode}, not judged with calibrated thresholds (K1)"); continue; }
            if (env.GetValueOrDefault("thresholdsProfile") is not { Length: > 0 } tp || tp != r.Header.ProfileHash)
                problems.Add($"leg {leg}: thresholds of profile '{env.GetValueOrDefault("thresholdsProfile")}' for a run of profile '{r.Header.ProfileHash}' (K1)");
            if (string.IsNullOrEmpty(r.Header.CalibrationRun)) problems.Add($"leg {leg}: no calibration run recorded (K1)");
            foreach (var c in r.Checkpoints.Where(c => c.Pixels is null)) problems.Add($"leg {leg}: {c.Flow}/{c.Checkpoint} has no pixel evidence (K1)");
        }
        return problems;
    }

    /// <summary>§4.6 (rev 2.3): the `parity-calibration` branch is authoritative. For every profile a gated leg judged with,
    /// the reviewed book's entry (<c>parity/thresholds.json</c>) must equal the branch's (<c>thresholds/&lt;profile&gt;.json</c>):
    /// the same calibration run, hard fields and thresholds; a profile missing on either side fails.</summary>
    public static IReadOnlyList<string> BookMatchesBranch(IReadOnlyDictionary<string, ThresholdsEntry> book, Func<string, ThresholdsEntry?> branch, IEnumerable<string> usedProfiles)
    {
        var problems = new List<string>();
        foreach (var p in usedProfiles.Where(p => p.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var b = branch(p);
            if (b is null) { problems.Add($"profile {p}: not on the parity-calibration branch, which is authoritative (§4.6)"); continue; }
            if (!book.TryGetValue(p, out var r)) { problems.Add($"profile {p}: missing from parity/thresholds.json (§4.6)"); continue; }
            if (r.CalibrationRun != b.CalibrationRun || r.Thresholds != b.Thresholds || r.Platform != b.Platform
                || r.Hard.Count != b.Hard.Count || r.Hard.Any(kv => b.Hard.GetValueOrDefault(kv.Key) != kv.Value))
                problems.Add($"profile {p}: parity/thresholds.json (run {r.CalibrationRun}, {r.Thresholds}) differs from the parity-calibration branch (run {b.CalibrationRun}, {b.Thresholds}) (§4.6)");
            // rev 3.9: the theme sentinels' records are authoritative too — the same sentinels, minima and validated checkpoints
            foreach (var key in r.ThemeSentinels.Keys.Union(b.ThemeSentinels.Keys).Order(StringComparer.Ordinal))
            {
                var mine = r.ThemeSentinels.GetValueOrDefault(key);
                var theirs = b.ThemeSentinels.GetValueOrDefault(key);
                if (mine is null || theirs is null)
                    problems.Add($"profile {p}: sentinel {key} is {(mine is null ? "missing from parity/thresholds.json" : "not on the parity-calibration branch")} (§4.6)");
                else if (mine.Minimum != theirs.Minimum || !mine.Checkpoints.SequenceEqual(theirs.Checkpoints, StringComparer.Ordinal))
                    problems.Add($"profile {p}: sentinel {key} differs (minimum {mine.Minimum} at {string.Join(",", mine.Checkpoints)} here, {theirs.Minimum} at {string.Join(",", theirs.Checkpoints)} on the branch) (§4.6)");
            }
            // rev 3.11: the per-checkpoint tolerances and the unstable checkpoints are authoritative too
            foreach (var key in r.Tolerances.Keys.Union(b.Tolerances.Keys).Order(StringComparer.Ordinal))
                if (r.Tolerances.GetValueOrDefault(key, -1) != b.Tolerances.GetValueOrDefault(key, -1))
                    problems.Add($"profile {p}: {key}'s tolerance differs ({Show(r.Tolerances, key)} here, {Show(b.Tolerances, key)} on the branch) (§4.6)");
            if (!r.Unstable.Select(u => u.Checkpoint).Order(StringComparer.Ordinal).SequenceEqual(b.Unstable.Select(u => u.Checkpoint).Order(StringComparer.Ordinal), StringComparer.Ordinal))
                problems.Add($"profile {p}: the unstable checkpoints differ ({string.Join(",", r.Unstable.Select(u => u.Checkpoint))} here, {string.Join(",", b.Unstable.Select(u => u.Checkpoint))} on the branch) (§4.6)");
        }
        return problems;
        static string Show(IReadOnlyDictionary<string, int> t, string k) => t.TryGetValue(k, out var v) ? v.ToString(System.Globalization.CultureInfo.InvariantCulture) : "none";
    }

    /// <summary>Rev 3.11 (§4.2): every unstable checkpoint of a profile the gated legs used is a named pixel coverage loss
    /// that the owner approved in <c>parity/coverage-losses.json</c> (its id, an approver). An unapproved one fails the gate.</summary>
    public static IReadOnlyList<string> UnstableLossesApproved(IReadOnlyDictionary<string, ThresholdsEntry> book, IEnumerable<string> usedProfiles, IReadOnlyList<CoverageLoss> losses) =>
        usedProfiles.Where(p => p.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Where(book.ContainsKey)
            .SelectMany(p => book[p].Unstable.Select(u => (u, Id: ThresholdsEntry.LossId(p, u.Checkpoint))))
            .Where(x => losses.FirstOrDefault(l => l.Id == x.Id) is not { ApprovedBy: { Length: > 0 } })
            .Select(x => $"{x.Id} ({x.u.Pixels} px, Δ{x.u.MaxDelta}): an unstable checkpoint's pixels, not approved in parity/coverage-losses.json (§4.2)")
            .ToList();

    /// <summary>H6: the build configuration an app came from, by its output path (…/bin/Release/… or …/bin/Debug/…).</summary>
    public static string ConfigurationOf(string appPath)
    {
        // …/bin/Release/…, or …/bin/x64/Release/… with a platform folder (run 53210097334 read "x64")
        var parts = Path.GetFullPath(appPath).Replace('\\', '/').Split('/');
        var i = Array.LastIndexOf(parts, "bin");
        return i < 0 ? "unknown" : parts.Skip(i + 1).FirstOrDefault(x => x is "Release" or "Debug") ?? "unknown";
    }

    /// <summary>H6: gate evidence comes from Release builds of both apps.</summary>
    public static IReadOnlyList<string> Configurations(IEnumerable<(string Leg, IReadOnlyDictionary<string, string> Environment)> legs) =>
        legs.SelectMany(l => new[] { "configuration", "portConfiguration" }
                .Select(k => (k, v: l.Environment.GetValueOrDefault(k)))
                .Where(x => x.v != "Release")
                .Select(x => $"leg {l.Leg}: {x.k} {x.v} (gate evidence is built in Release, H6)"))
            .ToList();
}
