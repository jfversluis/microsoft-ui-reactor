namespace Microsoft.UI.Reactor.Parity;

/// <summary>Rev 3.11 (R310-1): a run's cell verdict and exit code are computed only after every teardown step (the
/// launch theme restored, the status bar released, the clock zone restored), so a failing teardown fails the run.</summary>
public static class RunVerdict
{
    public sealed record Step(string Kind, Action Run);

    /// <summary>Runs every teardown step; each one that throws adds a <c>&lt;teardown&gt;</c> failure of its kind.</summary>
    public static void Teardown(List<FlowFailure> failures, string app, string platform, IEnumerable<Step> steps)
    {
        foreach (var s in steps)
        {
            try { s.Run(); }
            catch (Exception ex) { failures.Add(new(app, platform, "<teardown>", "device", s.Kind, ex.Message.Split('\n')[0])); }
        }
    }

    /// <summary>Failed when any failure isn't an inventoried, approved skip, or any checkpoint failed.</summary>
    public static bool Failed(IEnumerable<FlowFailure> failures, IEnumerable<bool> checkpointsPassed, IReadOnlyList<GateChecks.SkipEntry> skips) =>
        failures.Any(f => GateChecks.Inventoried(f, skips) is null) || checkpointsPassed.Any(p => !p);

    /// <summary>The teardown, then the verdict: the cell's status and the process's exit code.</summary>
    public static (CellStatus Status, int Exit) Finish(List<FlowFailure> failures, string app, string platform, IEnumerable<bool> checkpointsPassed,
        IReadOnlyList<GateChecks.SkipEntry> skips, IEnumerable<Step> teardown)
    {
        Teardown(failures, app, platform, teardown);
        return Failed(failures, checkpointsPassed, skips) ? (CellStatus.Failed, 1) : (CellStatus.Passed, 0);
    }
}
