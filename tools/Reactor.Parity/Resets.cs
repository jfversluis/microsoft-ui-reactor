namespace Microsoft.UI.Reactor.Parity;

/// <summary>PR1 (R13, V-11): the app-scoped reset before every launch — never a simulator- or emulator-wide erase (the
/// simulator's WDA and the shared devices survive). iOS: the app uninstalled (its container with it; Appium installs it
/// again); Android: <c>pm clear</c>; Mac Catalyst: the app's preferences, container and Application Support folder;
/// Windows unpackaged: the app's folders under <c>%LOCALAPPDATA%</c> named after its id or its executable. Returns what
/// it did, for the report; a failed step is reported, and V-11's contamination flow proves the reset.</summary>
public static class Resets
{
    public static string Before(PlatformKind p, string bundle, string? udid, string? appPath)
    {
        var log = new List<string>();
        void Do(string file, params string[] args)
        {
            var (exit, output) = Foreign.RunWithExit(file, args);
            log.Add($"{file} {string.Join(' ', args)}: exit {exit}{(exit == 0 ? "" : " " + output.Trim().Split('\n')[0])}");
        }
        switch (p)
        {
            case PlatformKind.Ios:
                Do("xcrun", "simctl", "uninstall", udid ?? "booted", bundle);
                break;
            case PlatformKind.Android:
                Do("adb", [.. udid is null ? Array.Empty<string>() : ["-s", udid], "shell", "pm", "clear", bundle]);
                break;
            case PlatformKind.MacCatalyst:
            {
                Do("osascript", "-e", $"tell application id \"{bundle}\" to quit");
                Do("defaults", "delete", bundle);
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                foreach (var dir in new[] { Path.Combine(home, "Library", "Containers", bundle), Path.Combine(home, "Library", "Application Support", bundle) })
                    if (Directory.Exists(dir)) { try { Directory.Delete(dir, recursive: true); log.Add($"removed {dir}"); } catch (Exception ex) { log.Add($"{dir}: {ex.GetType().Name}"); } }
                break;
            }
            default:
            {
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var names = new[] { bundle, appPath is null ? null : Path.GetFileNameWithoutExtension(appPath) }.OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (Directory.Exists(local))
                    foreach (var dir in Directory.EnumerateDirectories(local).Concat(Directory.EnumerateDirectories(local).SelectMany(SafeChildren)))
                        if (names.Contains(Path.GetFileName(dir))) { try { Directory.Delete(dir, recursive: true); log.Add($"removed {dir}"); } catch (Exception ex) { log.Add($"{dir}: {ex.GetType().Name}"); } }
                break;
            }
        }
        return string.Join("; ", log);
    }

    static IEnumerable<string> SafeChildren(string dir)
    {
        try { return Directory.EnumerateDirectories(dir).ToList(); } catch (Exception) { return []; }
    }
}
