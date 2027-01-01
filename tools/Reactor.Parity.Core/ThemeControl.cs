namespace Microsoft.UI.Reactor.Parity;

public sealed class ThemeException(string message) : Exception(message);

/// <summary>Theme control (PF3 `SetTheme`, PR1; rev 3.2, J4): a switch whose command must succeed and whose read-back must
/// show the requested theme, else the step fails; the device is put back to light before every launch (and at teardown),
/// so a theme never persists from one flow into the next, and the launch theme is part of the run's fingerprint.</summary>
public static class ThemeControl
{
    /// <summary>The platform's theme operations: set (exit code, output) and read back (exit code, output).</summary>
    public sealed record Ops(Func<Theme, (int Exit, string Output)> Set, Func<(int Exit, string Output)> Read);

    /// <summary>The theme a read-back shows, if it says: Android's <c>cmd uimode night</c> ("Night mode: yes|no"), the
    /// simulator's <c>simctl ui … appearance</c> ("dark"|"light").</summary>
    public static Theme? Parse(PlatformKind platform, string output)
    {
        var o = output.Trim().ToLowerInvariant();
        return platform switch
        {
            PlatformKind.Android => o.Contains("night mode: yes", StringComparison.Ordinal) ? Theme.Dark
                : o.Contains("night mode: no", StringComparison.Ordinal) ? Theme.Light : null,
            PlatformKind.Ios => o == "dark" ? Theme.Dark : o == "light" ? Theme.Light : null,
            _ => null,
        };
    }

    public static void Apply(PlatformKind platform, Theme theme, Ops ops)
    {
        var (exit, output) = ops.Set(theme);
        if (exit != 0) throw new ThemeException($"setting {theme} failed (exit {exit}): {output.Trim()}");
        var (rexit, read) = ops.Read();
        if (rexit != 0) throw new ThemeException($"reading the theme back failed (exit {rexit}): {read.Trim()}");
        if (Parse(platform, read) != theme) throw new ThemeException($"asked for {theme}, the device reads '{read.Trim()}'");
    }

    /// <summary>PR1: the launch theme, light, applied and verified before every launch and at teardown.</summary>
    public static void EnsureLaunchTheme(PlatformKind platform, Ops ops) => Apply(platform, Theme.Light, ops);

    /// <summary>Whether the harness controls the theme on a platform (Android, iOS); elsewhere `SetTheme` is a skipped step
    /// and the launch theme is the system's, recorded as not controlled.</summary>
    public static bool Controlled(PlatformKind platform) => platform is PlatformKind.Android or PlatformKind.Ios;
}
