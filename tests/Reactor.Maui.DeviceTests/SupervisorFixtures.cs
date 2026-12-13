namespace Reactor.Maui.DeviceTests;

// run.sh's Mac Catalyst supervisor: its hang path's positive control. On demand only (it fails by design):
// REACTOR_DEVICE_TEST_FILTER=Diag_Supervisor_Hang REACTOR_HANG_GRACE=10 run.sh maccatalyst reports "not ok 1", hangs 1
// and exit=1.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> SupervisorFixtures() =>
    [
        new("Diag_Supervisor_Hang", SupervisorHang, 5, OnDemand: true),
    ];

    private static Task SupervisorHang(FixtureContext c)
    {
#if MACCATALYST
        // The UI thread stops, as in the stall: the runner's own limit can't fire, only the supervisor sees it.
        Thread.Sleep(Timeout.Infinite);
        return Task.CompletedTask;
#else
        throw new SkipException("the hang supervisor is run.sh's Mac Catalyst path");
#endif
    }
}
