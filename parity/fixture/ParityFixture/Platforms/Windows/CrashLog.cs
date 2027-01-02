namespace ParityFixture.WinUI;

/// <summary>Writes an unhandled exception to <c>%TEMP%\parity-fixture-crash.txt</c>, which the harness reports when a
/// launch shows no window.</summary>
static class CrashLog
{
    public static void Write(Exception? ex)
    {
        try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "parity-fixture-crash.txt"), $"{DateTime.UtcNow:O} {Environment.CommandLine}\n{ex}\n\n"); }
        catch { }
    }
}
