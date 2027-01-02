namespace Microsoft.UI.Reactor.Parity;

/// <summary>Spec 910 PC8: a port runs on the direct registry only; it reports the registry it was built with on its hidden
/// launch element (<see cref="LaunchConfig.Id"/>) as <c>registry=&lt;name&gt;</c>, and a port's report names the app
/// <c>&lt;app&gt;-port</c>.</summary>
public static class PortLaunch
{
    public const string Direct = "registry=direct";
    public const string Suffix = "-port";

    public static bool IsPort(string app) => app.EndsWith(Suffix, StringComparison.Ordinal);

    /// <summary>The original's app name for a port's (its theme sentinels and calibration are the original's).</summary>
    public static string AppOf(string app) => IsPort(app) ? app[..^Suffix.Length] : app;
}
