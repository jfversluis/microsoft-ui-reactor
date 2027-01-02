using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>The report (spec 909 §11): <c>report.json</c> (schema <c>parity-report/1</c>), <c>report.html</c> rendered from
/// it and a TAP file. Images are PNG files beside the HTML, referenced by relative path.</summary>
public sealed record Report(
    ReportHeader Header,
    IReadOnlyList<MatrixCell> Matrix,
    IReadOnlyList<CoverageEntry> Coverage,
    IReadOnlyList<CheckpointReport> Checkpoints,
    IReadOnlyList<ExceptionUse> Exceptions,
    IReadOnlyList<RetryRecord> Retries)
{
    public string Schema { get; init; } = "parity-report/1";

    /// <summary>The negative controls' verdicts (§5.3), one row per app × platform × mutant, merged from the legs (S4).</summary>
    public IReadOnlyList<ControlRow> Controls { get; init; } = [];

    /// <summary>Structured flow failures (rev 3.1, H1).</summary>
    public IReadOnlyList<FlowFailure> FlowFailures { get; init; } = [];
}

public sealed record ControlRow(string App, string Platform, string Name, string Oracle, string Outcome, string Detail)
{
    /// <summary>What the control had to come out as (§5.3): Caught, Uncovered, or its declared expectation.</summary>
    public string Required { get; init; } = "Caught";

    public bool AsRequired => Outcome == Required;
}

/// <summary>A named coverage loss (rev 3.0, S4): something the harness knowingly doesn't compare on a platform, with the
/// evidence and the control that keeps it honest. Listed in every consolidated report (§11), never silent.</summary>
public sealed record CoverageLoss(string Id, IReadOnlyList<string> Platforms, string What, string Why, string Evidence, string? Control)
{
    /// <summary>Rev 3.11: who approved it (the owner or the owner's delegate, with a date) — required for an unstable
    /// checkpoint's pixel loss (§4.2).</summary>
    public string? ApprovedBy { get; init; }
}

public sealed record ReportHeader(string Commit, string? WorkflowRun, DateTimeOffset Date, string ProfileHash, string? CalibrationRun,
    IReadOnlyDictionary<string, string> Apps, IReadOnlyDictionary<string, string> Environment);

public enum CellStatus { Passed, Failed, PassedAfterRetry, NotRun }

public sealed record MatrixCell(string App, string Platform, CellStatus Status);

public enum CoverageKind { Compared, NotObserved, Uncovered, NotPixelCompared, SkippedStep, Unverified, ApprovedRecord }

public sealed record CoverageEntry(string Platform, string Subject, CoverageKind Kind, string Detail);

public sealed record OracleRow(Oracle Oracle, bool Passed, IReadOnlyList<Difference> Differences);

public sealed record PixelEvidence(string Original, string Port, string Diff, DiffResult Numbers, Thresholds Thresholds, PixelVerdict Verdict);

public sealed record CheckpointReport(string App, string Platform, string Flow, string Checkpoint, IReadOnlyList<OracleRow> Oracles, PixelEvidence? Pixels)
{
    /// <summary>False for a diagnostic capture (rev 3.1, H2): the port's checkpoint taken after a validated navigation
    /// failure, compared for evidence but never a reached checkpoint, so it never passes.</summary>
    public bool Reached { get; init; } = true;

    /// <summary>Either app's capture didn't settle (PF5; rev 3.1, H5): the checkpoint fails as unsettled.</summary>
    public bool Unsettled { get; init; }

    public bool Passed => Reached && !Unsettled && Oracles.All(o => o.Passed) && (Pixels?.Verdict.Passed ?? true);
}

/// <summary>A structured flow failure (rev 3.1, H1): anything but a compared checkpoint that makes a run fail — a flow defect
/// on the original, a port error, a checkpoint not reached, an unsettled capture, a step the platform skipped, a stale
/// known-missing entry. Kept in the report so the merge and the gate can't pass over it.</summary>
public sealed record FlowFailure(string App, string Platform, string Flow, string Side, string Kind, string Detail)
{
    /// <summary>The step that failed, as <c>&lt;index&gt;:&lt;Step&gt;(&lt;id&gt;)</c> (rev 3.3, K2), when a step did.</summary>
    public string? Step { get; init; }

    /// <summary>The failure's cause, the exception's type name (rev 3.3, K2).</summary>
    public string? Cause { get; init; }
}

public sealed record ExceptionUse(string Name, string Kind, string Scope, string? ApprovedBy, bool Stale)
{
    /// <summary>Rev 3.5: every place the exception applied, as <c>flow/checkpoint: element.field</c>.</summary>
    public IReadOnlyList<string> Where { get; init; } = [];
}

public sealed record RetryRecord(string Where, string Signature, int Attempt, string LedgerRecord);

public static class ReportWriter
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static void Write(Report r, string dir)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "report.json"), JsonSerializer.Serialize(r, Json) + "\n");
        File.WriteAllText(Path.Combine(dir, "report.html"), Html(r));
        File.WriteAllText(Path.Combine(dir, "report.tap"), Tap(r));
    }

    public static Report Read(string path) => JsonSerializer.Deserialize<Report>(File.ReadAllText(path), Json)
        ?? throw new InvalidDataException($"{path}: not a report");

    /// <summary>One TAP line per checkpoint; a checkpoint passes only when every oracle and the pixels pass.</summary>
    public static string Tap(Report r)
    {
        var sb = new StringBuilder().AppendLine("TAP version 13").AppendLine($"1..{r.Checkpoints.Count + r.FlowFailures.Count}");
        var n = 0;
        foreach (var c in r.Checkpoints)
        {
            sb.AppendLine($"{(c.Passed ? "ok" : "not ok")} {++n} - {c.App} {c.Platform} {c.Flow}/{c.Checkpoint}{(c.Reached ? "" : " (diagnostic capture)")}{(c.Unsettled ? " (unsettled)" : "")}");
            foreach (var o in c.Oracles.Where(o => !o.Passed))
                foreach (var d in o.Differences) sb.AppendLine($"  # {o.Oracle} {d.Subject}.{d.Field}: {d.Original ?? "∅"} | {d.Port ?? "∅"} ({d.Kind})");
            if (c.Pixels is { Verdict.Passed: false } p)
                sb.AppendLine($"  # pixels: {p.Numbers.Pct:0.###}% (max {p.Thresholds.MaxPct}), cluster {p.Numbers.MaxCluster} (max {p.Thresholds.MaxBlob}), mean {p.Numbers.MeanDelta:0.###} (max {p.Thresholds.MaxMean})");
        }
        foreach (var f in r.FlowFailures) sb.AppendLine($"not ok {++n} - {f.App} {f.Platform} {f.Flow} {f.Side}: {f.Kind}: {f.Detail}");
        return sb.ToString();
    }

    static string E(string? s) => WebUtility.HtmlEncode(s ?? "∅");

    public static string Html(Report r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!doctype html><html><head><meta charset=\"utf-8\"><title>Parity report</title><style>")
          .AppendLine("body{font:14px system-ui,sans-serif;margin:24px}table{border-collapse:collapse;margin:8px 0}td,th{border:1px solid #ccc;padding:4px 8px;text-align:left;vertical-align:top}")
          .AppendLine(".passed{background:#e6f4ea}.failed{background:#fce8e6}.passedAfterRetry{background:#fef7e0}.notRun{background:#eee}")
          .AppendLine(".trio{display:flex;gap:8px}.trio figure{margin:0}.trio img{max-width:320px;border:1px solid #999}.overlay{position:relative}.overlay img+img{position:absolute;left:0;top:0;opacity:0}.overlay:hover img+img{opacity:1}")
          .AppendLine("</style></head><body>");
        var h = r.Header;
        sb.AppendLine($"<h1>Parity report</h1><p>Commit <code>{E(h.Commit)}</code>, run {E(h.WorkflowRun)}, {h.Date:u}; profile <code>{E(h.ProfileHash)}</code> calibrated by {E(h.CalibrationRun)}.</p>");
        sb.AppendLine("<table><tr><th>app</th><th>identity, build, packages</th></tr>");
        foreach (var (k, v) in h.Apps) sb.AppendLine($"<tr><td>{E(k)}</td><td><code>{E(v)}</code></td></tr>");
        sb.AppendLine("</table><table><tr><th>environment</th><th></th></tr>");
        foreach (var (k, v) in h.Environment) sb.AppendLine($"<tr><td>{E(k)}</td><td><code>{E(v)}</code></td></tr>");
        sb.AppendLine("</table>");

        sb.AppendLine("<h2>Matrix</h2><table><tr><th>app</th>");
        var platforms = r.Matrix.Select(m => m.Platform).Distinct().ToList();
        foreach (var p in platforms) sb.Append($"<th>{E(p)}</th>");
        sb.AppendLine("</tr>");
        foreach (var app in r.Matrix.Select(m => m.App).Distinct())
        {
            sb.Append($"<tr><td>{E(app)}</td>");
            foreach (var p in platforms)
            {
                var c = r.Matrix.FirstOrDefault(m => m.App == app && m.Platform == p);
                var s = c?.Status ?? CellStatus.NotRun;
                var cls = JsonNamingPolicy.CamelCase.ConvertName(s.ToString());
                sb.Append($"<td class=\"{cls}\">{E(cls)}</td>");
            }
            sb.AppendLine("</tr>");
        }
        sb.AppendLine("</table>");

        sb.AppendLine("<h2>Coverage</h2><table><tr><th>platform</th><th>subject</th><th>kind</th><th>detail</th></tr>");
        foreach (var c in r.Coverage) sb.AppendLine($"<tr><td>{E(c.Platform)}</td><td>{E(c.Subject)}</td><td>{E(c.Kind.ToString())}</td><td>{E(c.Detail)}</td></tr>");
        sb.AppendLine("</table>");

        sb.AppendLine("<h2>Checkpoints</h2>");
        foreach (var c in r.Checkpoints)
        {
            sb.AppendLine($"<h3 class=\"{(c.Passed ? "passed" : "failed")}\">{E(c.App)} · {E(c.Platform)} · {E(c.Flow)}/{E(c.Checkpoint)}</h3>");
            sb.AppendLine("<table><tr><th>oracle</th><th>result</th><th>id.field</th><th>original</th><th>port</th><th>kind</th></tr>");
            foreach (var o in c.Oracles)
            {
                if (o.Passed || o.Differences.Count == 0) { sb.AppendLine($"<tr class=\"{(o.Passed ? "passed" : "failed")}\"><td>{o.Oracle}</td><td>{(o.Passed ? "passed" : "failed")}</td><td colspan=4></td></tr>"); continue; }
                foreach (var d in o.Differences)
                    sb.AppendLine($"<tr class=\"failed\"><td>{o.Oracle}</td><td>failed</td><td>{E(d.Subject)}.{E(d.Field)}</td><td><code>{E(d.Original)}</code></td><td><code>{E(d.Port)}</code></td><td>{E(d.Kind)}</td></tr>");
            }
            if (c.Pixels is { } px)
            {
                var n = px.Numbers;
                var t = px.Thresholds;
                sb.AppendLine($"<tr class=\"{(px.Verdict.Passed ? "passed" : "failed")}\"><td>Pixels</td><td>{(px.Verdict.Passed ? "passed" : "failed")}</td><td colspan=4>"
                    + $"{n.Pct:0.###}% / {t.MaxPct}% · cluster {n.MaxCluster} / {t.MaxBlob} · mean {n.MeanDelta:0.###} / {t.MaxMean} · tol {t.Tol}{(px.Verdict.SizeMismatch ? " · <b>size mismatch</b>" : "")}</td></tr>");
            }
            sb.AppendLine("</table>");
            if (c.Pixels is { } p)
                sb.AppendLine($"<div class=\"trio\"><figure><img src=\"{E(p.Original)}\"><figcaption>original</figcaption></figure><figure><img src=\"{E(p.Port)}\"><figcaption>port</figcaption></figure>"
                    + $"<figure><img src=\"{E(p.Diff)}\"><figcaption>diff</figcaption></figure><figure class=\"overlay\"><img src=\"{E(p.Original)}\"><img src=\"{E(p.Port)}\"><figcaption>hover: original → port</figcaption></figure></div>");
        }

        if (r.FlowFailures.Count > 0)
        {
            sb.AppendLine("<h2>Flow failures</h2><table><tr><th>app</th><th>platform</th><th>flow</th><th>side</th><th>kind</th><th>detail</th></tr>");
            foreach (var f in r.FlowFailures)
                sb.AppendLine($"<tr class=\"failed\"><td>{E(f.App)}</td><td>{E(f.Platform)}</td><td>{E(f.Flow)}</td><td>{E(f.Side)}</td><td>{E(f.Kind)}</td><td>{E(f.Detail)}</td></tr>");
            sb.AppendLine("</table>");
        }

        if (r.Controls.Count > 0)
        {
            sb.AppendLine("<h2>Negative controls</h2><table><tr><th>app</th><th>platform</th><th>mutant</th><th>oracle</th><th>outcome</th><th>detail</th></tr>");
            foreach (var c in r.Controls)
                sb.AppendLine($"<tr class=\"{(c.AsRequired ? "passed" : "failed")}\"><td>{E(c.App)}</td><td>{E(c.Platform)}</td><td>{E(c.Name)}</td><td>{E(c.Oracle)}</td><td>{E(c.Outcome)} (required {E(c.Required)})</td><td>{E(c.Detail)}</td></tr>");
            sb.AppendLine("</table>");
        }

        sb.AppendLine("<h2>Exceptions</h2><table><tr><th>name</th><th>kind</th><th>scope</th><th>approved by</th><th>stale</th><th>applied at</th></tr>");
        foreach (var x in r.Exceptions) sb.AppendLine($"<tr class=\"{(x.Stale || x.ApprovedBy is null ? "failed" : "")}\"><td>{E(x.Name)}</td><td>{E(x.Kind)}</td><td>{E(x.Scope)}</td><td>{E(x.ApprovedBy)}</td><td>{(x.Stale ? "stale" : "")}</td><td>{E(string.Join("; ", x.Where))}</td></tr>");
        sb.AppendLine("</table><h2>Retries and dismissals</h2><table><tr><th>where</th><th>signature</th><th>attempt</th><th>ledger record</th></tr>");
        foreach (var x in r.Retries) sb.AppendLine($"<tr><td>{E(x.Where)}</td><td>{E(x.Signature)}</td><td>{x.Attempt}</td><td><code>{E(x.LedgerRecord)}</code></td></tr>");
        sb.AppendLine("</table></body></html>");
        return sb.ToString();
    }
}

/// <summary>The report's diff image (spec 909 §11): the pixels the comparator counted (the same <see cref="PixelDiff"/> pass,
/// so the picture can't disagree with the numbers) in red over the original dimmed to a third, masked regions hatched.
/// Images of different sizes render the original dimmed with a red frame.</summary>
public static class DiffImage
{
    public static RgbaImage Render(RgbaImage original, RgbaImage port, int tol, IReadOnlyList<PixelRect>? masks = null)
    {
        var r = PixelDiff.Diff(original, port, tol, masks, out var differing);
        int w = original.Width, h = original.Height;
        var o = new RgbaImage(w, h);
        var a = original.Pixels;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                if (r.SizeMismatch && (x < 4 || y < 4 || x >= w - 4 || y >= h - 4)) { o.Set(x, y, 255, 0, 0); continue; }
                if (masks is not null && masks.Any(m => m.Contains(x, y)))
                {
                    var stripe = (x + y) / 4 % 2 == 0;
                    o.Set(x, y, stripe ? (byte)0x80 : (byte)0x30, stripe ? (byte)0x80 : (byte)0x30, stripe ? (byte)0xC0 : (byte)0x50);
                    continue;
                }
                if (!r.SizeMismatch && differing[y * w + x]) { o.Set(x, y, 255, 0, 0); continue; }
                var l = (byte)((a[i] * 30 + a[i + 1] * 59 + a[i + 2] * 11) / 300);
                o.Set(x, y, l, l, l);
            }
        return o;
    }
}
