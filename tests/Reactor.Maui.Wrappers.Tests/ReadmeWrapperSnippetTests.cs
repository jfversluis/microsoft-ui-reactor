using global::Reactor.Maui.DeviceTests.Wrappers;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using Syncfusion.Maui.Toolkit.Charts;
using Syncfusion.Maui.Toolkit.SegmentedControl;
using Microsoft.UI.Reactor.Maui;

namespace Microsoft.UI.Reactor.Maui.Wrappers.Tests;

/// <summary>
/// The README's generated-wrapper snippet (spec 907 §5), on the real packages' plain net builds, headless. The first test
/// compiles the README's fenced block itself, through the generator (review M0); the others run the validation set's
/// declarations (InteropWrappers.cs), which the block mirrors.
/// </summary>
public class ReadmeWrapperSnippetTests
{
    // The README's own block: its declarations as a file, each expression after "// In a component:" as a statement of a
    // method whose parameters are the block's free variables.
    private static string ReadmeBlock()
    {
        // A Windows checkout has CRLF line ends.
        var readme = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Acceptance", "README.md")).Replace("\r\n", "\n");
        var section = readme[readme.IndexOf("### Third-party controls: generated wrappers", StringComparison.Ordinal)..];
        var start = section.IndexOf("```csharp\n", StringComparison.Ordinal) + "```csharp\n".Length;
        return section[start..section.IndexOf("```", start, StringComparison.Ordinal)];
    }

    private static string[] Compile(string block)
    {
        var split = block.IndexOf("// In a component:", StringComparison.Ordinal);
        var declarations = block[..split];
        var usings = string.Join("\n", declarations.Split('\n').Where(l => l.StartsWith("using ", StringComparison.Ordinal)));
        var records = string.Join("\n", declarations.Split('\n').Where(l => !l.StartsWith("using ", StringComparison.Ordinal)));
        var statements = block[(split + "// In a component:".Length)..]
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(e => $"        _ = {e};");
        var source = $$"""
            {{usings}}
            using Microsoft.UI.Reactor.Maui;
            using static Microsoft.UI.Reactor.Maui.Factories;
            {{records}}
            internal static class ReadmeUsage
            {
                public static void Use(System.Collections.Generic.IList<Syncfusion.Maui.Toolkit.SegmentedControl.SfSegmentItem> segments, int index,
                    System.Action<int> setIndex, System.Collections.IEnumerable data, Microsoft.UI.Reactor.Input.ElementRef<PinType> amsterdam)
                {
            {{string.Join("\n", statements)}}
                }
            }
            """;
        var (result, output) = GeneratorHarness.Run(GeneratorHarness.Compilation([source], GeneratorHarness.Maui));
        return [.. result.Diagnostics.Concat(output.GetDiagnostics()).Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).Select(d => d.ToString())];
    }

    // Review M0: the block compiles as written. Mutant (the positive control): the block's bug before the review, naming
    // the chart through its type inside its own record (nameof binds the generated factory, CS0119).
    [Fact]
    public void TheReadmesBlock_CompilesAsWritten()
    {
        var block = ReadmeBlock();
        Assert.Contains("[WrapCollection(nameof(ChartType.Series))]", block);
        var errors = Compile(block);
        Assert.True(errors.Length == 0, string.Join("\n", errors));
        var broken = Compile(block.Replace("[WrapCollection(nameof(ChartType.Series))]", "[WrapCollection(nameof(SfCircularChart.Series))]")
            .Replace("[GenerateReactorWrapper(typeof(ChartType))]", "[GenerateReactorWrapper(typeof(SfCircularChart))]"));
        Assert.Contains(broken, e => e.Contains("CS0119", StringComparison.Ordinal));
    }

    private sealed class Immediate : IRenderScheduler
    {
        public bool CheckAccess() => true;
        public void Post(Action work) => work();
    }

    public sealed record Slice(string Name, double Value);

    private static (ReactorRoot Root, Func<object?> Native) Mount(Element element, bool direct = false)
    {
        object? native = null;
        var root = new ReactorRoot(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry(), new Immediate(), n => native = n);
        root.Render(element);
        return (root, () => native);
    }

    [Fact]
    public void TheChartSnippet_MountsTheSeries_IntoTheChartsOwnCollection_AndMovesThem()
    {
        var data = new List<Slice> { new("a", 3), new("b", 5) };
        Element Chart(params string[] keys) => CircularChartElement.SfCircularChart(series: [
            .. keys.Select(k => (Element?)(DoughnutSeriesElement.DoughnutSeries(itemsSource: data, xBindingPath: "Name", yBindingPath: "Value") with { Key = k })),
        ]).Height(200);
        var (root, native) = Mount(Chart("sales", "costs"));
        var chart = Assert.IsType<SfCircularChart>(native());
        var collection = chart.Series;
        Assert.Equal(2, collection.Count);
        var (sales, costs) = (collection[0], collection[1]);
        Assert.Same(data, sales.ItemsSource);
        Assert.Equal("Name", sales.XBindingPath);

        root.Render(Chart("costs", "sales"));
        Assert.Same(collection, chart.Series);
        Assert.Same(costs, collection[0]);
        Assert.Same(sales, collection[1]);
        root.Render(Chart("sales"));
        Assert.Same(sales, Assert.Single(collection));
        root.Unmount();
    }

    [Fact]
    public void TheSegmentedSnippet_WritesItemsAndSelection_AtTheFirstParent()
    {
        var segments = new List<SfSegmentItem> { new() { Text = "Light" }, new() { Text = "Dark" }, new() { Text = "System" } };
        var changes = new List<int?>();
        var index = 2;
        Element Tree() => SegmentedElement.SfSegmentedControl(itemsSource: segments, selectedIndex: index, onSelectedIndexChanged: i => { changes.Add(i); index = i ?? 0; });
        var (root, native) = Mount(Tree());
        var seg = Assert.IsType<SfSegmentedControl>(native());
        // WG11: nothing written before the control has a parent.
        Assert.Null(seg.ItemsSource);
        _ = new ContentView { Content = seg };
        Assert.Same(segments, seg.ItemsSource);
        Assert.Equal(2, seg.SelectedIndex);
        Assert.Empty(changes);

        // (Syncfusion raises SelectionChanged only once the control is loaded, so the echo and the user's changes are
        // the device fixture's, Wrappers_Segmented.) An update writes the new declaration at once.
        index = 1;
        root.Render(Tree());
        Assert.Equal(1, seg.SelectedIndex);
        root.Unmount();
    }
}
