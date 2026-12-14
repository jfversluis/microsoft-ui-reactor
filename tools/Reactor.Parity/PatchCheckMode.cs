using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>`patch-check` (spec 909 PA2, PA3, PI1): applies the patch to a copy of the original's sources, checks every
/// patched file, and emits the manifest — per page, the union of the ids the original already declares and the ids the
/// patch adds. With no patch (ParityFixture) every id is <c>existing</c>, through the same code path.</summary>
public static class PatchCheckMode
{
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static int Run(Args a)
    {
        var source = Path.GetFullPath(a.Get("source"));
        var patch = a.Optional("patch") is { } p ? Path.GetFullPath(p) : null;
        var rules = new PatchRules(a.Get("prefix"), (a.Optional("item-keys") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet());
        var outPath = Path.GetFullPath(a.Get("out"));
        var workRoot = Path.Combine(Path.GetDirectoryName(outPath)!, ".patch-check-work");
        // Files that are not the original's (ParityFixture's Reactor variants are its "port").
        var exclude = (a.Optional("exclude") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);

        var patched = source;
        var violations = new List<string>();
        if (patch is not null && new FileInfo(patch).Length > 0)
        {
            if (Directory.Exists(workRoot)) Directory.Delete(workRoot, recursive: true);
            Copy(source, workRoot);
            foreach (var args in new[] { "apply --check", "apply" })
            {
                var (code, output) = Git(workRoot, $"{args} \"{patch}\"");
                if (code != 0) { Console.Error.WriteLine($"git {args} failed: {output}"); return 1; }
            }
            patched = workRoot;
        }

        var ids = new List<ManifestId>();
        foreach (var file in Sources(source))
        {
            var rel = Path.GetRelativePath(source, file).Replace('\\', '/');
            if (exclude.Contains(rel)) continue;
            var original = File.ReadAllText(file);
            var after = Path.Combine(patched, rel);
            var text = File.Exists(after) ? File.ReadAllText(after) : null;
            if (text is null) { violations.Add($"{rel}: deleted by the patch"); continue; }
            if (text == original) { ids.AddRange(PatchCheck.Existing(rel, original)); continue; }
            var r = PatchCheck.Check(rel, original, text, rules);
            violations.AddRange(r.Violations);
            ids.AddRange(r.Ids);
        }
        if (patched != source && ids.All(m => m.Origin != IdOrigin.Added) && violations.Count == 0)
            violations.Add("the patch changed no checked file (no added id)");
        if (patched != source)
            foreach (var file in Sources(patched).Select(f => Path.GetRelativePath(patched, f).Replace('\\', '/')).Where(rel => !File.Exists(Path.Combine(source, rel))))
                violations.Add($"{file}: added by the patch (PA2 allows no new file)");

        // PI3 at the source level: a non-template id declared twice on one page can't be unique at runtime.
        foreach (var g in ids.Where(m => m.Rule == ItemRule.None).GroupBy(m => (m.Page, m.Id)).Where(g => g.Count() > 1))
            violations.Add($"{g.Key.Page}: '{g.Key.Id}' declared {g.Count()} times ({string.Join(", ", g.Select(m => m.File))})");

        var manifest = new
        {
            prefix = rules.Prefix,
            itemKeys = rules.ItemKeys.Order(StringComparer.Ordinal),
            pages = ids.GroupBy(m => m.Page).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(m => new
            {
                id = m.Id, origin = m.Origin, type = m.ElementType, file = m.File,
                rule = m.Rule == ItemRule.None ? null : (ItemRule?)m.Rule, keyPath = m.KeyPath,
            })),
            violations,
        };
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        File.WriteAllText(outPath, JsonSerializer.Serialize(manifest, Json) + "\n");
        foreach (var v in violations) Console.Error.WriteLine(v);
        Console.WriteLine($"{outPath}: {ids.Count} id(s) on {manifest.pages.Count} page(s), {ids.Count(m => m.Origin == IdOrigin.Added)} added, {violations.Count} violation(s)");
        return violations.Count == 0 ? 0 : 1;
    }

    static IEnumerable<string> Sources(string root) =>
        Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .Where(f => !Path.GetRelativePath(root, f).Split(Path.DirectorySeparatorChar, '/').Any(s => s is "bin" or "obj"))
            .Order(StringComparer.Ordinal);

    static void Copy(string from, string to)
    {
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(from, f);
            if (rel.Split(Path.DirectorySeparatorChar, '/').Any(s => s is "bin" or "obj")) continue;
            var dest = Path.Combine(to, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(f, dest);
        }
    }

    static (int Code, string Output) Git(string cwd, string args)
    {
        var psi = new ProcessStartInfo("git", args) { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true };
        // The work copy lives inside this repository: stop git's discovery there, or `git apply` takes the outer
        // repository's root as its base and silently applies nothing.
        psi.Environment["GIT_CEILING_DIRECTORIES"] = Path.GetDirectoryName(Path.GetFullPath(cwd));
        using var proc = Process.Start(psi)!;
        var output = proc.StandardOutput.ReadToEnd() + proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        return (proc.ExitCode, output.Trim());
    }
}
