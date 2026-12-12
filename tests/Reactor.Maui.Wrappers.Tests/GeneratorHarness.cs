using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.UI.Reactor.Wrappers.Generator;

namespace Microsoft.UI.Reactor.Maui.Wrappers.Tests;

/// <summary>Runs the wrapper generator over in-memory sources and renders its output in one comparable text.</summary>
internal static class GeneratorHarness
{
    public static readonly CSharpParseOptions Parse = new(LanguageVersion.Latest);

    private static readonly string[] Tpa = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator).Where(p => p.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToArray();

    // The MAUI suite's references: everything this test app references (MAUI, Reactor.Maui, the four libraries).
    // (Not this assembly: it compiles the same declarations.)
    public static readonly MetadataReference[] Maui = Tpa
        .Where(p => Path.GetFileName(p) != "Reactor.Maui.Wrappers.Tests.dll")
        .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToArray();

    // The WinUI corpus's references: no MAUI, Reactor or third-party assembly, as in a WinUI compilation (the stubs in each
    // input declare the WinUI types it needs); the authoring attributes resolve from Reactor.Wrappers.Abstractions.
    public static readonly MetadataReference[] WinUI = Tpa
        .Where(p => Path.GetFileName(p) is var name
            && !name.StartsWith("Microsoft.Maui", StringComparison.Ordinal)
            && !name.StartsWith("Microsoft.UI.Reactor", StringComparison.Ordinal)
            && !name.StartsWith("Syncfusion", StringComparison.Ordinal)
            && !name.StartsWith("SkiaSharp", StringComparison.Ordinal)
            && !name.StartsWith("CommunityToolkit", StringComparison.Ordinal)
            && !name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
            && !name.StartsWith("Reactor.Maui", StringComparison.Ordinal))
        .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToArray();

    public static CSharpCompilation Compilation(IEnumerable<string> sources, MetadataReference[] references, params string[] symbols) =>
        CSharpCompilation.Create("WrapperConsumer",
            sources.Select((s, i) => CSharpSyntaxTree.ParseText(s, Parse.WithPreprocessorSymbols(symbols), path: $"Input{i}.cs")),
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    public static (GeneratorDriverRunResult Result, Compilation Output) Run(Compilation input, IIncrementalGenerator? generator = null)
    {
        GeneratorDriver driver = CSharpGeneratorDriver.Create([(generator ?? new WrapperGenerator()).AsSourceGenerator()], parseOptions: (CSharpParseOptions)input.SyntaxTrees.First().Options);
        driver = driver.RunGeneratorsAndUpdateCompilation(input, out var output, out _);
        return (driver.GetRunResult(), output);
    }

    /// <summary>The generator's diagnostics and files, in one text (the corpus's and the snapshots' format).</summary>
    public static string Render(GeneratorDriverRunResult result, Func<string, bool>? files = null)
    {
        var sb = new StringBuilder();
        foreach (var d in result.Diagnostics.OrderBy(d => d.Id, StringComparer.Ordinal).ThenBy(d => d.Location.SourceSpan.Start))
            sb.Append("DIAG ").Append(d.Id).Append(' ').Append(d.Severity).Append(' ').Append(d.GetMessage()).Append(" @").Append(d.Location.SourceSpan).Append('\n');
        foreach (var t in result.GeneratedTrees.Where(t => files?.Invoke(Path.GetFileName(t.FilePath)) ?? true).OrderBy(t => t.FilePath, StringComparer.Ordinal))
            sb.Append("=== ").Append(Path.GetFileName(t.FilePath)).Append('\n').Append(t.GetText().ToString().Replace("\r\n", "\n"));
        return sb.ToString();
    }

    /// <summary>The diagnostics of the generator project's analyzers over <paramref name="compilation"/>.</summary>
    public static System.Collections.Immutable.ImmutableArray<Diagnostic> Analyze(Compilation compilation, params Microsoft.CodeAnalysis.Diagnostics.DiagnosticAnalyzer[] analyzers) =>
        compilation.WithAnalyzers([.. analyzers]).GetAnalyzerDiagnosticsAsync().GetAwaiter().GetResult();

    /// <summary>The errors and warnings of the generated code itself, compiled with its inputs.</summary>
    public static string[] GeneratedCodeProblems(Compilation output) => output.GetDiagnostics()
        .Where(d => d.Severity >= DiagnosticSeverity.Warning && d.Location.IsInSource && d.Location.SourceTree!.FilePath.EndsWith(".g.cs", StringComparison.Ordinal))
        .Select(d => d.ToString()).ToArray();

    /// <summary>Another build of the generator (the one before 4f-3, to record the corpus's goldens), in its own load context.</summary>
    public static IIncrementalGenerator Load(string path)
    {
        var context = new IsolatedGenerator(path);
        var assembly = context.LoadFromAssemblyPath(Path.GetFullPath(path));
        return (IIncrementalGenerator)Activator.CreateInstance(assembly.GetType("Microsoft.UI.Reactor.Wrappers.Generator.WrapperGenerator", throwOnError: true)!)!;
    }

    private sealed class IsolatedGenerator(string path) : AssemblyLoadContext($"generator:{path}")
    {
        // Only the generator is loaded again; Roslyn and everything else is shared with the test.
        protected override Assembly? Load(AssemblyName name) => null;
    }

    /// <summary>The test project's directory, for writing snapshots and goldens.</summary>
    public static string ProjectDirectory([System.Runtime.CompilerServices.CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
