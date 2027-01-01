using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>`premises-analyze` (spec 909 §9.6): reads one platform's `premises` output — a single run, or the repetitions
/// r01, r02, … of `premises --repeat N` — and writes (V-2) the flip table of the XAML variant, which decides observability
/// (Y2), aggregated over the runs; every attribute where a Reactor variant differs from XAML; (V-1) the snapshot costs;
/// and (V-4) the identifier routes' records. It classifies; the field × role cells are decided by a person from these
/// tables and recorded in §2.7.</summary>
public static partial class PremisesAnalyze
{
    static readonly string[] Snapshots = ["s0", "s1", "s2", "tab1", "identity"];

    [GeneratedRegex(@"^r\d{2}$")]
    private static partial Regex RunDir();

    public static int Run(Args a)
    {
        var platform = Sessions.ParsePlatform(a.Get("platform"));
        var root = a.Get("in");
        var package = a.Get("package", "com.microsoft.reactor.parityfixture");
        var outPath = a.Get("out", Path.Combine(root, "analysis.md"));
        static bool IsSubject(string id) => id.StartsWith("fx_", StringComparison.Ordinal);

        var runs = Directory.EnumerateDirectories(root).Where(d => RunDir().IsMatch(Path.GetFileName(d))).Order(StringComparer.Ordinal).ToList();
        if (runs.Count == 0) runs = [root];

        PremiseSnapshot? Load(string run, string variant, string name)
        {
            var xml = Path.Combine(run, variant, name + ".xml");
            var reads = Path.Combine(run, variant, name + ".reads.json");
            if (!File.Exists(xml) && !File.Exists(reads)) return null;
            return PremiseSnapshot.From(platform, File.Exists(xml) ? File.ReadAllText(xml) : null,
                File.Exists(reads) ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string?>>>(File.ReadAllText(reads)) : null,
                IsSubject, package);
        }

        var md = new StringBuilder();
        md.AppendLine($"# Premises analysis: {platform}").AppendLine().AppendLine($"Input: `{root}`, {runs.Count} run(s)").AppendLine();

        // V-2: flips on the XAML variant, per run.
        var flips = new Dictionary<(string Id, string Attr), List<FlipRow>>();
        var incomplete = new List<string>();
        foreach (var run in runs)
        {
            var s = new[] { "s0", "s1", "s2" }.Select(n => Load(run, "xaml", n)).ToArray();
            if (s.Any(x => x is null)) { incomplete.Add(Path.GetFileName(run)); continue; }
            foreach (var r in PremiseAnalysis.Flip(s[0]!, s[1]!, s[2]!))
            {
                if (!flips.TryGetValue((r.Id, r.Attribute), out var l)) flips[(r.Id, r.Attribute)] = l = [];
                l.Add(r);
            }
        }
        var complete = runs.Count - incomplete.Count;
        md.AppendLine($"## V-2 flip table (XAML variant, {complete} complete run(s))").AppendLine();
        if (incomplete.Count > 0) md.AppendLine($"**incomplete runs** (no s0/s1/s2): {string.Join(", ", incomplete)}").AppendLine();
        md.AppendLine("Rows where some run saw anything but Static. `flips` counts runs where s0 ≠ s1 and s2 = s0.").AppendLine();
        md.AppendLine("| id | attribute | flips | one-way | unreadable | static | s0 → s1 → s2 (first run) |").AppendLine("|---|---|---|---|---|---|---|");
        foreach (var ((id, attr), rows) in flips.OrderBy(k => k.Key.Id, StringComparer.Ordinal).ThenBy(k => k.Key.Attr, StringComparer.Ordinal))
        {
            if (rows.All(r => r.Outcome == FlipOutcome.Static)) continue;
            if (rows.All(r => r.Outcome == FlipOutcome.Unreadable) && attr.StartsWith("read:", StringComparison.Ordinal) && rows[0].S0 is { } v && PremiseAnalysis.IsError(v))
            {
                continue; // a read that errors on every run is listed once below
            }
            int C(FlipOutcome o) => rows.Count(r => r.Outcome == o);
            var f = rows[0];
            md.AppendLine($"| {id} | {attr} | {C(FlipOutcome.Flips)}/{complete} | {C(FlipOutcome.MovesOneWay)} | {C(FlipOutcome.Unreadable)} | {C(FlipOutcome.Static)} | {Cell(f.S0)} → {Cell(f.S1)} → {Cell(f.S2)} |");
        }
        var dead = flips.Where(k => k.Value.All(r => r.Outcome == FlipOutcome.Unreadable && PremiseAnalysis.IsError(r.S0)) && k.Key.Attr.StartsWith("read:", StringComparison.Ordinal))
            .GroupBy(k => (k.Key.Attr, k.Value[0].S0)).Select(g => $"`{g.Key.Attr}` ({g.Key.S0}) on {g.Count()} id(s)").ToList();
        md.AppendLine().AppendLine($"Reads that error on every run: {(dead.Count == 0 ? "none" : string.Join("; ", dead))}").AppendLine();
        var present = runs.Select(r => Load(r, "xaml", "s0")).Where(s => s is not null).ToList();
        if (present.Count > 0)
        {
            var noNode = Premises.FieldsIds.Where(i => present.Any(s => !s!.Elements.TryGetValue(i, out var l) || l.All(e => !e.Keys.Any(k => k.StartsWith("src:", StringComparison.Ordinal))))).ToList();
            md.AppendLine($"Fields-page ids with no source node in some run: {(noNode.Count == 0 ? "none" : string.Join(", ", noNode))}").AppendLine();
            var extra = present.SelectMany(s => s!.Elements.Keys).Distinct().Where(i => !Premises.FieldsIds.Contains(i)).Order(StringComparer.Ordinal).ToList();
            if (extra.Count > 0) md.AppendLine($"Other `fx_` ids in the source: {string.Join(", ", extra)}").AppendLine();
        }

        // Y2: the Reactor variants diffed against XAML, attribute by attribute.
        md.AppendLine("## Variant differences against XAML (geometry excluded)").AppendLine();
        var variants = runs.SelectMany(r => Directory.Exists(r) ? Directory.EnumerateDirectories(r) : []).Select(Path.GetFileName)
            .Where(v => v is not null && v != "xaml" && !RunDir().IsMatch(v)).Distinct().Order(StringComparer.Ordinal).ToList();
        foreach (var variant in variants)
        {
            var diffs = new Dictionary<(string Snap, string Id, string Attr), List<VariantDifference>>();
            var missing = new List<string>();
            foreach (var run in runs)
                foreach (var n in Snapshots)
                {
                    var x = Load(run, "xaml", n);
                    var y = Load(run, variant!, n);
                    if (x is null || y is null) { missing.Add($"{Path.GetFileName(run)}/{n}"); continue; }
                    foreach (var d in PremiseAnalysis.Diff(n, variant!, x, y))
                    {
                        if (!diffs.TryGetValue((d.Snapshot, d.Id, d.Attribute), out var l)) diffs[(d.Snapshot, d.Id, d.Attribute)] = l = [];
                        l.Add(d);
                    }
                }
            md.AppendLine($"### {variant}: {diffs.Count} differing attribute(s)").AppendLine();
            if (missing.Count > 0) md.AppendLine($"Snapshots missing on either side: {string.Join(", ", missing)}").AppendLine();
            if (diffs.Count == 0) continue;
            md.AppendLine("| snapshot | id | attribute | runs | xaml | variant (first) |").AppendLine("|---|---|---|---|---|---|");
            foreach (var ((snap, id, attr), l) in diffs.OrderBy(k => k.Key.Id, StringComparer.Ordinal).ThenBy(k => k.Key.Attr, StringComparer.Ordinal).ThenBy(k => k.Key.Snap, StringComparer.Ordinal))
                md.AppendLine($"| {snap} | {id} | {attr} | {l.Count}/{runs.Count} | {Cell(l[0].Baseline)} | {Cell(l[0].Other)} |");
            md.AppendLine();
        }

        // V-3: bound item ids through recycling.
        md.AppendLine("## V-3 item identity (bound keys through recycling)").AppendLine();
        md.AppendLine("| run | variant | snapshot | visible items | first..last | duplicates | id ≠ text | hidden in source |").AppendLine("|---|---|---|---|---|---|---|---|");
        var v3Failures = 0;
        foreach (var run in runs)
            foreach (var variant in (Directory.Exists(run) ? Directory.EnumerateDirectories(run).Select(Path.GetFileName) : []).Order(StringComparer.Ordinal))
            {
                List<string>? top0 = null;
                foreach (var n in new[] { "tab1", "list_end", "list_top", "list_top_late" })
                {
                    var xml = Path.Combine(run, variant!, n + ".xml");
                    if (!File.Exists(xml)) { md.AppendLine($"| {Path.GetFileName(run)} | {variant} | {n} | missing | | | | |"); continue; }
                    var items = ListItems.Visible(platform, File.ReadAllText(xml), package);
                    var ids = items.Visible.Select(i => i.Id).ToList();
                    var dups = ids.GroupBy(i => i).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                    var wrong = items.Visible.Where(i => !i.TextMatches).Select(i => $"{i.Id}={i.Text}").ToList();
                    if (dups.Count > 0 || wrong.Count > 0 || ids.Count == 0) v3Failures++;
                    if (n == "tab1") top0 = ids;
                    var returned = n.StartsWith("list_top", StringComparison.Ordinal) && top0 is not null ? (top0.SequenceEqual(ids) ? " (= tab1)" : " (**≠ tab1**)") : "";
                    if (returned.Contains('≠')) v3Failures++;
                    md.AppendLine($"| {Path.GetFileName(run)} | {variant} | {n} | {ids.Count}{returned} | {ids.FirstOrDefault()}..{ids.LastOrDefault()} | {(dups.Count == 0 ? "–" : string.Join(" ", dups))} | {(wrong.Count == 0 ? "–" : string.Join(" ", wrong.Take(5)))} | {items.Hidden} |");
                }
            }
        md.AppendLine().AppendLine($"V-3 problems: {v3Failures}").AppendLine();

        // V-1 raw data and V-4 records from the logs.
        var events = runs.SelectMany(r => Directory.Exists(r) ? Directory.EnumerateDirectories(r) : [])
            .Select(d => Path.Combine(d, "premises.jsonl")).Where(File.Exists)
            .SelectMany(f => File.ReadLines(f).Select(l => (File: f, Doc: JsonDocument.Parse(l)))).ToList();
        var snaps = events.Where(e => e.Doc.RootElement.GetProperty("kind").GetString() == "snapshot").Select(e => e.Doc.RootElement.GetProperty("data")).ToList();
        var sessions = events.Where(e => e.Doc.RootElement.GetProperty("kind").GetString() == "session").Select(e => e.Doc.RootElement.GetProperty("data").GetProperty("ms").GetInt64()).ToList();
        md.AppendLine("## V-1 costs (ms)").AppendLine();
        if (snaps.Count > 0)
        {
            static string Stats(IEnumerable<long> v) { var s = v.Order().ToList(); return s.Count == 0 ? "–" : $"median {s[s.Count / 2]}, max {s[^1]} (n={s.Count})"; }
            md.AppendLine($"- session start: {Stats(sessions)}");
            md.AppendLine($"- page source: {Stats(snaps.Select(s => s.GetProperty("sourceMs").GetInt64()))}");
            md.AppendLine($"- every candidate read of a 16-id Fields snapshot: {Stats(snaps.Where(s => s.GetProperty("ids").GetInt32() == Premises.FieldsIds.Length).Select(s => s.GetProperty("readMs").GetInt64()))}");
            md.AppendLine("  (an upper bound for V-1: the harness reads only §2.7's **read** fields, not every candidate)").AppendLine();
        }
        var errors = events.Where(e => e.Doc.RootElement.GetProperty("kind").GetString() == "error").Select(e => $"`{Path.GetRelativePath(root, e.File)}`: {e.Doc.RootElement.GetProperty("data")}").ToList();
        md.AppendLine($"Errors: {(errors.Count == 0 ? "none" : "")}");
        foreach (var e in errors) md.AppendLine($"- {e}");
        md.AppendLine();
        var v4 = events.Where(e => e.Doc.RootElement.GetProperty("kind").GetString() is "route1" or "route2" or "accessibility-id-fx_sole").ToList();
        if (v4.Count > 0)
        {
            md.AppendLine("## V-4 identifier routes").AppendLine();
            foreach (var e in v4)
                md.AppendLine($"- `{Path.GetRelativePath(root, Path.GetDirectoryName(e.File)!)}` {e.Doc.RootElement.GetProperty("kind").GetString()}: `{e.Doc.RootElement.GetProperty("data")}`");
            md.AppendLine();
        }

        // D8 (impl-4f3's request): per order, what each entry showed right after typing and after the blur, and the
        // native editing-event log.
        var d8 = Path.Combine(root, "d8");
        if (Directory.Exists(d8))
        {
            md.AppendLine("## D8 (type xyz, both orders, blur, read back)").AppendLine();
            md.AppendLine("| run-order | column | typed: entry / echo | after blur: entry / echo |").AppendLine("|---|---|---|---|");
            foreach (var dir in Directory.EnumerateDirectories(d8).Order(StringComparer.Ordinal))
            {
                var f = Path.Combine(dir, "d8.jsonl");
                if (!File.Exists(f)) continue;
                var lines = File.ReadLines(f).Select(l => JsonDocument.Parse(l).RootElement).ToList();
                string Get(string kind, string col, string field) => lines.Where(l => l.GetProperty("kind").GetString() == kind)
                    .Select(l => l.GetProperty("data")).Where(d => d.TryGetProperty("column", out var c) && c.GetString() == col)
                    .Select(d => d.GetProperty(field).ToString()).FirstOrDefault() ?? "–";
                foreach (var col in new[] { "x", "rd", "rc" })
                    md.AppendLine($"| {Path.GetFileName(dir)} | {col} | {Get("typed", col, "entry")} / {Get("typed", col, "echo")} | {Get("after-blur", col, "entry")} / {Get("after-blur", col, "echo")} |");
                foreach (var l in lines.Where(l => l.GetProperty("kind").GetString() is "log" or "error"))
                    md.AppendLine($"| {Path.GetFileName(dir)} | {l.GetProperty("kind").GetString()} | `{l.GetProperty("data").ToString().Replace("|", "\\|")}` | |");
            }
            md.AppendLine();
        }

        // V-7/V-8: the caret's varying region across a focused entry's captures (union bounding box of every pixel that
        // differs between any capture and the first), per series.
        var caret = Path.Combine(root, "caret");
        if (Directory.Exists(caret))
        {
            md.AppendLine("## V-7 / V-8 caret (ten captures 150 ms apart, entry focused)").AppendLine();
            md.AppendLine("| run | variant | series | captures differing from the first | varying region (x, y, w × h) |").AppendLine("|---|---|---|---|---|");
            foreach (var v in Directory.EnumerateDirectories(caret, "*", SearchOption.AllDirectories).Where(d => Directory.EnumerateFiles(d, "*-00.png").Any()).Order(StringComparer.Ordinal))
                foreach (var series in new[] { "blink", "steady", "ended-escape", "ended-tab", "ended-tap", "ended-hide", "ended-tap-hide" })
                {
                    var files = Directory.EnumerateFiles(v, $"{series}-*.png").Order(StringComparer.Ordinal).ToList();
                    if (files.Count == 0) continue;
                    var first = RgbaImage.Load(files[0]);
                    int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1, differing = 0;
                    foreach (var f in files.Skip(1))
                    {
                        var img = RgbaImage.Load(f);
                        var r = PixelDiff.Diff(first, img, 0, null, out var on);
                        if (r.SizeMismatch || r.DiffPixels == 0) continue;
                        differing++;
                        for (int i = 0; i < on.Length; i++)
                            if (on[i]) { int x = i % first.Width, y = i / first.Width; minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y); }
                    }
                    var box = maxX < 0 ? "none" : $"({minX}, {minY}, {maxX - minX + 1} × {maxY - minY + 1})";
                    // An "ended" series must also equal the unfocused capture: editing ended, the caret gone.
                    var unfocused = Path.Combine(v, "unfocused.png");
                    if (series.StartsWith("ended", StringComparison.Ordinal) && File.Exists(unfocused))
                    {
                        var u = RgbaImage.Load(unfocused);
                        var same = files.Count(f => { var r = PixelDiff.Diff(u, RgbaImage.Load(f), 0); return !r.SizeMismatch && r.DiffPixels == 0; });
                        box += $"; equal to the unfocused capture: {same}/{files.Count}";
                    }
                    md.AppendLine($"| {Path.GetFileName(Path.GetDirectoryName(v))} | {Path.GetFileName(v)} | {series} | {differing}/{files.Count - 1} | {box} |");
                }
            md.AppendLine();
        }

        // V-5: foreign windows — clean observations report nothing, injections are detected.
        var foreign = Path.Combine(root, "foreign", "foreign.jsonl");
        if (File.Exists(foreign))
        {
            var probes = File.ReadLines(foreign).Select(l => JsonDocument.Parse(l).RootElement).Where(e => e.GetProperty("kind").GetString() == "probe").Select(e => e.GetProperty("data")).ToList();
            md.AppendLine("## V-5 foreign windows").AppendLine();
            foreach (var kind in new[] { "foreground", "alert" })
            {
                var k = probes.Where(p => p.GetProperty("injection").GetString() == kind).ToList();
                var cleanOk = k.Count(p => p.GetProperty("clean").ValueKind == JsonValueKind.Null);
                var caught = k.Count(p => p.GetProperty("detected").ValueKind != JsonValueKind.Null);
                var shown = k.Count(p => !(p.GetProperty("injectedOutput").GetString() ?? "").Contains("NOT found", StringComparison.Ordinal));
                md.AppendLine($"- {kind}: clean observations with nothing reported {cleanOk}/{k.Count}; injection shown {shown}/{k.Count}; detected {caught}/{k.Count}");
                foreach (var p in k.Take(2)) md.AppendLine($"  - e.g. clean `{p.GetProperty("clean")}`, after injection `{p.GetProperty("detected")}`");
            }
            md.AppendLine();
        }

        // V-15: theme switching per platform — dark must differ from light; light twice must match (tol 0, unmasked).
        var theme = Path.Combine(root, "theme");
        if (Directory.Exists(theme))
        {
            md.AppendLine("## V-15 theme switching (light → dark → light)").AppendLine();
            md.AppendLine("| run | variant | light vs dark | light vs light2 |").AppendLine("|---|---|---|---|");
            foreach (var v in Directory.EnumerateDirectories(theme, "*", SearchOption.AllDirectories).Where(d => File.Exists(Path.Combine(d, "light.png"))).Order(StringComparer.Ordinal))
            {
                string D(string a, string b)
                {
                    var pa = Path.Combine(v, a); var pb = Path.Combine(v, b);
                    if (!File.Exists(pa) || !File.Exists(pb)) return "missing";
                    var r = PixelDiff.Diff(RgbaImage.Load(pa), RgbaImage.Load(pb), 0);
                    return r.SizeMismatch ? "size mismatch" : $"{r.Pct:0.###} % (mean {r.MeanDelta:0.##})";
                }
                md.AppendLine($"| {Path.GetFileName(Path.GetDirectoryName(v))} | {Path.GetFileName(v)} | {D("light.png", "dark.png")} | {D("light.png", "light2.png")} |");
            }
            md.AppendLine();
        }

        File.WriteAllText(outPath, md.ToString());
        Console.WriteLine(outPath);
        return incomplete.Count == 0 ? 0 : 1;
    }

    static string Cell(string? v) => v is null ? "∅" : v.Length > 60 ? "`" + v[..57].Replace("|", "\\|") + "…`" : "`" + v.Replace("|", "\\|") + "`";
}
