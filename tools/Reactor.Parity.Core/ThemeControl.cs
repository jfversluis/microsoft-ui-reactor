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
            PlatformKind.Ios or PlatformKind.MacCatalyst => o == "dark" ? Theme.Dark : o == "light" ? Theme.Light : null,
            // reg query …\Personalize /v AppsUseLightTheme: "AppsUseLightTheme    REG_DWORD    0x0"
            PlatformKind.Windows => System.Text.RegularExpressions.Regex.Match(o, @"appsuselighttheme\s+reg_dword\s+0x([0-9a-f]+)") is { Success: true } m
                ? (m.Groups[1].Value.TrimStart('0') == "" ? Theme.Dark : Theme.Light) : null,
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

    /// <summary>Whether the harness controls the theme on a platform: always on Android and iOS (a device); on Windows and
    /// Mac Catalyst (rev 3.5) only on an ephemeral CI runner, since the switch is the signed-in user's own setting —
    /// never a developer machine's. Elsewhere `SetTheme` is a skipped step and the launch theme is the system's.</summary>
    public static bool Controlled(PlatformKind platform) => Controlled(platform, OnCiRunner);

    public static bool Controlled(PlatformKind platform, bool onCiRunner) =>
        platform is PlatformKind.Android or PlatformKind.Ios || (onCiRunner && platform is PlatformKind.Windows or PlatformKind.MacCatalyst);

    /// <summary>System Events' <c>dark mode of appearance preferences</c> ("true"/"false") as a read-back (rev 3.6).</summary>
    public static (int Exit, string Output) MacDarkMode((int Exit, string Output) r) =>
        r.Exit != 0 ? r : r.Output.Trim() switch { "true" => (0, "dark"), "false" => (0, "light"), var o => (1, $"unexpected dark mode '{o}'") };

    /// <summary>Rev 3.6: which theme a capture rendered in, by its median luminance (dark below 96, light above 160, else
    /// undecided) — the check that a theme switch reached the pixels, not just the setting (Mac's `defaults` route read
    /// back Dark while the app rendered light, run 53247985791).</summary>
    public static (Theme? Theme, int Median) Rendered(RgbaImage img)
    {
        var hist = new int[256];
        var p = img.Pixels;
        for (var i = 0; i < p.Length; i += 4) hist[(p[i] * 299 + p[i + 1] * 587 + p[i + 2] * 114) / 1000]++;
        int half = img.Width * img.Height / 2, acc = 0, median = 0;
        for (; median < 256; median++) { acc += hist[median]; if (acc > half) break; }
        return (median < 96 ? Theme.Dark : median > 160 ? Theme.Light : null, median);
    }

    /// <summary>A CI runner: <c>CI=true</c> or <c>GITHUB_ACTIONS=true</c>.</summary>
    public static bool OnCiRunner =>
        string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase)
        || string.Equals(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "true", StringComparison.OrdinalIgnoreCase);
}
