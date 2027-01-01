using System.Reflection;
using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>`report` (spec 909 §11): merges every <c>report.json</c> under <c>--in</c> (comma-separated roots; negative
/// controls' reports under a <c>controls</c> directory are left out, they have their own verdicts) into one report in
/// <c>--out</c>. With <c>--gate</c>, the merged checkpoints must be exactly the expected set: <c>--expect
/// app:platform:flows.dll</c> (repeatable through commas), no skip outside <c>--skips</c> (a JSON list of keys), the
/// verdict agreeing with <c>--exit</c> (the legs' worst exit code). Exits 0 only when the gate passes (or, without
/// <c>--gate</c>, when every merged checkpoint passed).</summary>
public static class ReportMode
{
    public static int Run(Args a)
    {
        var outDir = Directory.CreateDirectory(a.Get("out")).FullName;
        var legs = a.Get("in").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(root => Directory.EnumerateFiles(root, "report.json", SearchOption.AllDirectories))
            .Where(f => !Path.GetFullPath(f).Replace('\\', '/').Split('/').Any(seg => seg == "controls" || seg.EndsWith("-controls", StringComparison.Ordinal)))
            .Where(f => Path.GetFullPath(Path.GetDirectoryName(f)!) != outDir)
            .Order(StringComparer.Ordinal)
            .Select(f => new ReportMerge.Leg(ReportWriter.Read(f), Path.GetDirectoryName(Path.GetFullPath(f))!)).ToList();
        var merged = ReportMerge.Merge(legs, outDir, Environment.GetEnvironmentVariable("GITHUB_SHA") ?? "local", Environment.GetEnvironmentVariable("GITHUB_RUN_ID"));
        ReportWriter.Write(merged, outDir);
        Console.WriteLine($"merged {legs.Count} report(s): {merged.Checkpoints.Count(c => c.Passed)}/{merged.Checkpoints.Count} checkpoints passed");
        if (a.Optional("gate") is null) return merged.Checkpoints.All(c => c.Passed) ? 0 : 1;

        var expected = new List<CheckpointKey>();
        foreach (var e in a.Get("expect").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = e.Split(':', 3);
            var flows = FlowDiscovery.Discover(Assembly.LoadFrom(Path.GetFullPath(parts[2])));
            expected.AddRange(ReportMerge.Expected(parts[0], Sessions.ParsePlatform(parts[1]), flows));
        }
        var skips = a.Optional("skips") is { } s
            ? JsonSerializer.Deserialize<List<CheckpointKey>>(File.ReadAllText(s), ReportWriter.Json)!.ToHashSet()
            : [];
        var verdict = ReportMerge.Gate(merged, expected, skips, int.Parse(a.Get("exit", "0")));
        File.WriteAllText(Path.Combine(outDir, "gate.json"), JsonSerializer.Serialize(new { verdict.Passed, verdict.Problems, expected = expected.Count }, ReportWriter.Json));
        foreach (var p in verdict.Problems) Console.Error.WriteLine($"gate: {p}");
        Console.WriteLine(verdict.Passed ? $"gate passed: {expected.Count} checkpoint(s)" : $"gate FAILED: {verdict.Problems.Count} problem(s)");
        return verdict.Passed ? 0 : 1;
    }
}
