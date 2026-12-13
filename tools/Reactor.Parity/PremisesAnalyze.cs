using System.Text;
using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>`premises-analyze` (spec 909 §9.6, V-2): reads one platform's `premises` output and writes the flip table of
/// the XAML variant (Y2: observability is decided there) and every attribute where a Reactor variant differs from it.
/// It classifies; the field × role cells are decided by a person from this table and recorded in §2.7.</summary>
public static class PremisesAnalyze
{
    static readonly string[] Snapshots = ["s0", "s1", "s2", "tab1", "identity"];

    public static int Run(Args a)
    {
        var platform = Sessions.ParsePlatform(a.Get("platform"));
        var root = a.Get("in");
        var package = a.Get("package", "com.microsoft.reactor.parityfixture");
        var outPath = a.Get("out", Path.Combine(root, "analysis.md"));
        bool IsSubject(string id) => id.StartsWith("fx_", StringComparison.Ordinal);

        PremiseSnapshot? Load(string variant, string name)
        {
            var xml = Path.Combine(root, variant, name + ".xml");
            var reads = Path.Combine(root, variant, name + ".reads.json");
            if (!File.Exists(xml) && !File.Exists(reads)) return null;
            return PremiseSnapshot.From(platform, File.Exists(xml) ? File.ReadAllText(xml) : null,
                File.Exists(reads) ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string?>>>(File.ReadAllText(reads)) : null,
                IsSubject, package);
        }

        var md = new StringBuilder();
        md.AppendLine($"# Premises analysis: {platform}").AppendLine().AppendLine($"Input: `{root}`").AppendLine();

        var s = new[] { "s0", "s1", "s2" }.Select(n => Load("xaml", n)).ToArray();
        md.AppendLine("## V-2 flip table (XAML variant)").AppendLine();
        if (s.Any(x => x is null)) md.AppendLine("**missing**: the XAML variant has no s0/s1/s2 snapshots.").AppendLine();
        else
        {
            md.AppendLine("| id | attribute | outcome | s0 | s1 | s2 |").AppendLine("|---|---|---|---|---|---|");
            foreach (var r in PremiseAnalysis.Flip(s[0]!, s[1]!, s[2]!).Where(r => r.Outcome != FlipOutcome.Static))
                md.AppendLine($"| {r.Id} | {r.Attribute} | {r.Outcome} | {Cell(r.S0)} | {Cell(r.S1)} | {Cell(r.S2)} |");
            var ids = s[0]!.Elements.Keys.Union(s[1]!.Elements.Keys).Order(StringComparer.Ordinal).ToList();
            md.AppendLine().AppendLine($"Ids present: {string.Join(", ", ids)}").AppendLine();
            var absent = Premises.FieldsIds.Where(i => !s[0]!.Elements.TryGetValue(i, out var l) || l.All(e => !e.Keys.Any(k => k.StartsWith("src:", StringComparison.Ordinal)))).ToList();
            md.AppendLine($"Fields-page ids with no source node: {(absent.Count == 0 ? "none" : string.Join(", ", absent))}").AppendLine();
        }

        md.AppendLine("## Variant differences against XAML (geometry excluded)").AppendLine();
        foreach (var variant in Directory.EnumerateDirectories(root).Select(Path.GetFileName).Where(v => v is not null && v != "xaml").Order())
        {
            var diffs = new List<VariantDifference>();
            var missing = new List<string>();
            foreach (var n in Snapshots)
            {
                var x = Load("xaml", n);
                var y = Load(variant!, n);
                if (x is null || y is null) { missing.Add(n); continue; }
                diffs.AddRange(PremiseAnalysis.Diff(n, variant!, x, y));
            }
            md.AppendLine($"### {variant}: {diffs.Count} difference(s){(missing.Count > 0 ? $"; snapshots missing on either side: {string.Join(", ", missing)}" : "")}").AppendLine();
            if (diffs.Count == 0) continue;
            md.AppendLine("| snapshot | id | attribute | xaml | variant |").AppendLine("|---|---|---|---|---|");
            foreach (var d in diffs) md.AppendLine($"| {d.Snapshot} | {d.Id} | {d.Attribute} | {Cell(d.Baseline)} | {Cell(d.Other)} |");
            md.AppendLine();
        }

        File.WriteAllText(outPath, md.ToString());
        Console.WriteLine(outPath);
        return 0;
    }

    static string Cell(string? v) => v is null ? "∅" : v.Length > 60 ? "`" + v[..57].Replace("|", "\\|") + "…`" : "`" + v.Replace("|", "\\|") + "`";
}
