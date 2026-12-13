using Microsoft.CodeAnalysis;

namespace Microsoft.UI.Reactor.Maui.Wrappers.Tests;

/// <summary>
/// Spec 907 §5.4: the emitted source per target of the validation set (the device tests' InteropWrappers.cs), generated
/// against the real packages, compared with Snapshots/. The generated code compiles without a warning (the compile test).
/// To accept a change of the emitter: REACTOR_UPDATE_SNAPSHOTS=1.
/// </summary>
public class MauiSnapshotTests
{
    public static readonly string[] Targets =
    [
        "SegmentedElement", "TextInputLayoutElement", "ShimmerElement", "CircularChartElement", "DoughnutSeriesElement",
        "CanvasElement", "MapViewElement", "PinElement", "ExpanderElement", "AvatarElement",
    ];

    private static readonly Lazy<(GeneratorDriverRunResult Result, Compilation Output)> Generated = new(() =>
        GeneratorHarness.Run(GeneratorHarness.Compilation(
            [File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Acceptance", "InteropWrappers.source"))],
            GeneratorHarness.Maui, "REACTOR_INTEROP")));

    public static TheoryData<string> TargetData() => [.. Targets];

    [Theory]
    [MemberData(nameof(TargetData))]
    public void TheEmittedSource_MatchesItsSnapshot(string element)
    {
        var actual = GeneratorHarness.Render(Generated.Value.Result, file => file == $"{element}.Maui.g.cs");
        Assert.Contains($"=== {element}.Maui.g.cs", actual);
        var snapshot = Path.Combine(GeneratorHarness.ProjectDirectory(), "Snapshots", $"{element}.snap");
        if (Environment.GetEnvironmentVariable("REACTOR_UPDATE_SNAPSHOTS") == "1")
        {
            File.WriteAllText(snapshot, actual);
            return;
        }
        Assert.Equal(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshots", $"{element}.snap")), actual);
    }

    [Fact]
    public void TheValidationSet_GeneratesEveryTarget_WithoutDiagnostics_AndCompilesWithoutWarnings()
    {
        var (result, output) = Generated.Value;
        Assert.Empty(result.Diagnostics);
        Assert.Equal(Targets.Order(StringComparer.Ordinal), result.GeneratedTrees.Select(t => Path.GetFileName(t.FilePath))
            .Where(f => f.EndsWith(".Maui.g.cs", StringComparison.Ordinal)).Select(f => f[..^".Maui.g.cs".Length]).Order(StringComparer.Ordinal));
        var problems = GeneratorHarness.GeneratedCodeProblems(output);
        Assert.True(problems.Length == 0, string.Join("\n", problems));
        // Review M19, the positive controls of the filter itself: an error in a generated (.g.cs) tree is reported, and the
        // same error in an input tree is not (it is the input's, which the test doesn't own).
        Microsoft.CodeAnalysis.SyntaxTree Broken(string path) => Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
            "internal static class BrokenOne { static int X = \"not an int\"; }", GeneratorHarness.Parse, path: path, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains(GeneratorHarness.GeneratedCodeProblems(output.AddSyntaxTrees(Broken("Broken.g.cs"))), p => p.Contains("CS0029", StringComparison.Ordinal));
        var brokenInput = output.AddSyntaxTrees(Broken("BrokenInput.cs"));
        Assert.Contains(brokenInput.GetDiagnostics(TestContext.Current.CancellationToken), d => d.Id == "CS0029");
        Assert.Empty(GeneratorHarness.GeneratedCodeProblems(brokenInput));
    }
}
