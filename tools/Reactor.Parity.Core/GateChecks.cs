using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>One negative control as declared in a <c>mutants.json</c> (§5.3).</summary>
public sealed record MutantSpec(string Name, string Oracle, string? Mutant, string? Patch, string? Flow, string? Change,
    Dictionary<string, string>? Aliased, List<string>? Platforms, List<string>? Uncovered, string? Expect, string? ExpectFailure = null)
{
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

    /// <summary>Rev 3.2: a control that must stay Inconclusive must be inconclusive for the declared reason — a port flow
    /// failure of its <c>expectFailure</c> kind (NC-noop-action: <c>port-error</c>) — else it is <c>InconclusiveOtherCause</c>.</summary>
    public static string Outcome(ControlOutcome verdict, MutantSpec m, string platform, Report report)
    {
        var outcome = Outcome(verdict, m.Required(platform));
        return outcome == "Inconclusive" && m.ExpectFailure is { } kind
            && !report.FlowFailures.Any(f => f.Side == "port" && f.Kind == kind) ? "InconclusiveOtherCause" : outcome;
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

    /// <summary>H6: the build configuration an app came from, by its output path (…/bin/Release/… or …/bin/Debug/…).</summary>
    public static string ConfigurationOf(string appPath)
    {
        var parts = Path.GetFullPath(appPath).Replace('\\', '/').Split('/');
        var i = Array.LastIndexOf(parts, "bin");
        return i >= 0 && i + 1 < parts.Length ? parts[i + 1] : "unknown";
    }

    /// <summary>H6: gate evidence comes from Release builds of both apps.</summary>
    public static IReadOnlyList<string> Configurations(IEnumerable<(string Leg, IReadOnlyDictionary<string, string> Environment)> legs) =>
        legs.SelectMany(l => new[] { "configuration", "portConfiguration" }
                .Select(k => (k, v: l.Environment.GetValueOrDefault(k)))
                .Where(x => x.v != "Release")
                .Select(x => $"leg {l.Leg}: {x.k} {x.v} (gate evidence is built in Release, H6)"))
            .ToList();
}
