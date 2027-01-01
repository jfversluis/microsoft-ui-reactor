namespace Microsoft.UI.Reactor.Parity;

public enum ControlOutcome { Caught, Survived, Inconclusive }

/// <summary>A negative control's verdict (spec 909 §5.3): caught only when its target oracle failed at some checkpoint,
/// with the others ablated. A run that exited non-zero for another reason (a flow error, a checkpoint the port never
/// reached, a session that didn't start) is inconclusive, never caught — a crash is not an oracle.</summary>
public static class ControlVerdict
{
    public sealed record Result(ControlOutcome Outcome, string Detail);

    public static Result Judge(Report report, Oracle target, IReadOnlyList<GateChecks.SkipEntry>? inventory = null)
    {
        // Evidence (rev 3.1, H2, H5): a settled capture; a diagnostic capture (taken after a validated navigation failure)
        // counts for the navigation oracle only — for anything else the port simply went elsewhere.
        var failing = report.Checkpoints.Where(c => !c.Unsettled && (c.Reached || target == Oracle.Navigation))
            .Where(c => target == Oracle.Pixels
                ? c.Pixels is { Verdict.Passed: false }
                : c.Oracles.Any(o => o.Oracle == target && !o.Passed))
            .Select(c => $"{c.Flow}/{c.Checkpoint}").ToList();
        if (failing.Count > 0)
        {
            var first = report.Checkpoints.First(c => $"{c.Flow}/{c.Checkpoint}" == failing[0]);
            var why = target == Oracle.Pixels
                ? $"{first.Pixels!.Numbers.DiffPixels} px"
                : string.Join("; ", first.Oracles.Where(o => o.Oracle == target).SelectMany(o => o.Differences).Take(2).Select(d => $"{d.Subject}.{d.Field}: {d.Original ?? "∅"} | {d.Port ?? "∅"}"));
            return new(ControlOutcome.Caught, $"{failing.Count} checkpoint(s), e.g. {failing[0]}: {why}");
        }
        var notes = report.Header.Environment.GetValueOrDefault("notes") ?? "";
        // an approved, inventoried skip is coverage, not an unclean run (rev 3.3)
        var unclean = report.FlowFailures.Any(f => inventory is null || GateChecks.Inventoried(f, inventory) is null) || report.Checkpoints.Any(c => !c.Reached || c.Unsettled);
        return notes.Length > 0 || unclean || report.Checkpoints.Count == 0
            ? new(ControlOutcome.Inconclusive, notes.Length > 0 ? notes
                : report.FlowFailures.FirstOrDefault() is { } f ? $"{f.Flow}/{f.Side}: {f.Kind}: {f.Detail}"
                : report.Checkpoints.Count == 0 ? "no checkpoint compared" : "a diagnostic or unsettled capture")
            : new(ControlOutcome.Survived, $"{report.Checkpoints.Count} checkpoint(s) passed {target}");
    }
}
