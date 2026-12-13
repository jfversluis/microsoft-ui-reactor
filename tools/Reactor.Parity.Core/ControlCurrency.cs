using System.Security.Cryptography;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>Control currency (spec 909 §6, T10, D-2, Y4, U1): one content hash per control app over its scenario and
/// configuration closure. Inputs are repository-relative paths (a directory means every file under it, bin/obj
/// excluded) and named values (the profile's hard fields, a submodule SHA). A missing input is hashed as missing, so a
/// renamed or deleted input changes the hash rather than silently dropping out of it.</summary>
public static class ControlCurrency
{
    public static readonly string[] Harness = ["tools/Reactor.Parity", "tools/Reactor.Parity.Core", "parity/toolchain.json"];

    /// <summary>The renderer and its build and props files: in ParityFixture's hash only (D-2).</summary>
    public static readonly string[] Renderer =
    [
        "src/Reactor.Maui", "src/Reactor.Core", "src/Reactor.Maui.Packaging.props", "Directory.Build.props",
        "Directory.Build.targets", "Directory.Packages.props", "global.json", "nuget.config",
    ];

    public static IReadOnlyList<string> PathsFor(string app) => app == "fixture"
        ? [.. Harness, "parity/fixture", .. Renderer]
        : [.. Harness, $"parity/apps/{app}"];

    public static Dictionary<string, string> Collect(string repoRoot, IEnumerable<string> paths)
    {
        var inputs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var p in paths)
        {
            var full = Path.Combine(repoRoot, p);
            if (File.Exists(full)) inputs[p] = FileHash(full);
            else if (Directory.Exists(full))
            {
                foreach (var f in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories))
                {
                    var rel = Path.GetRelativePath(repoRoot, f).Replace('\\', '/');
                    if (rel.Split('/').Any(s => s is "bin" or "obj" or ".patch-check-work")) continue;
                    inputs[rel] = FileHash(f);
                }
            }
            else inputs[p] = "<missing>";
        }
        return inputs;
    }

    public static string Hash(string repoRoot, string app, IReadOnlyDictionary<string, string> values)
    {
        var inputs = Collect(repoRoot, PathsFor(app));
        foreach (var (k, v) in values) inputs["value:" + k] = v;
        return Hashing.OfInputs(inputs);
    }

    static string FileHash(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(s));
    }
}
