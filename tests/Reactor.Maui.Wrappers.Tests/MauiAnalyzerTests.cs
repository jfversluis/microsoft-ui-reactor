using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.UI.Reactor.Wrappers.Generator;

namespace Microsoft.UI.Reactor.Maui.Wrappers.Tests;

/// <summary>
/// Review M17, M18: the generator project's analyzers on .NET MAUI targets, run as analyzers (not through the generator).
/// Each WinUI-only analyzer stays silent on a MAUI target, where the generator reports the annotation (REACTORGEN032, or
/// REACTORGEN033 for a [WrapControlled] naming nothing); the same misuse on a WinUI stub target is the positive control.
/// </summary>
public class MauiAnalyzerTests
{
    private const string MauiControl = """
        using Microsoft.Maui.Controls;
        using Microsoft.UI.Reactor.Wrappers;
        namespace Lib
        {
            public class Gauge : View
            {
                public static readonly BindableProperty CountProperty = BindableProperty.Create(nameof(Count), typeof(int), typeof(Gauge));
                public int Count { get => (int)GetValue(CountProperty); set => SetValue(CountProperty, value); }
                public event System.EventHandler? Pinged;
                public void Raise() => Pinged?.Invoke(this, System.EventArgs.Empty);
            }
        }
        """;

    private const string WinUIControl = """
        using Microsoft.UI.Reactor.Wrappers;
        namespace Microsoft.UI.Xaml
        {
            public class DependencyObject {}
            public class UIElement : DependencyObject {}
            public class FrameworkElement : UIElement {}
            public class RoutedEventArgs {}
            public delegate void RoutedEventHandler(object sender, RoutedEventArgs e);
        }
        namespace Microsoft.UI.Xaml.Controls { public class Control : Microsoft.UI.Xaml.FrameworkElement {} }
        namespace Lib
        {
            public class Gauge : Microsoft.UI.Xaml.Controls.Control
            {
                public int Count { get; set; }
        #pragma warning disable CS0067
                public event Microsoft.UI.Xaml.RoutedEventHandler? Pinged;
        #pragma warning restore CS0067
            }
        }
        """;

    private static readonly DiagnosticAnalyzer[] Analyzers =
    [
        new WrapAliasAnalyzer(), new WrapContentAnalyzer(), new WrapControlledAnalyzer(), new WrapConvertAnalyzer(),
        new WrapElementSlotAnalyzer(), new WrapLifecycleAnalyzer(), new WrapEventAnalyzer(), new WrapperIncludeExcludeAnalyzer(),
    ];

    private static (string[] Analyzer, string[] Generator) Run(string control, MetadataReference[] references, string annotations)
    {
        var compilation = GeneratorHarness.Compilation([control, $"using Microsoft.UI.Reactor.Wrappers;\n[GenerateReactorWrapper(typeof(Lib.Gauge))]\n{annotations}\npublic partial record GaugeElement;"], references);
        var analyzer = GeneratorHarness.Analyze(compilation, Analyzers).Select(d => d.Id).ToArray();
        var (result, _) = GeneratorHarness.Run(compilation);
        return (analyzer, result.Diagnostics.Select(d => d.Id).ToArray());
    }

    [Theory]
    [InlineData("[WrapAlias(\"Shown\", \"Nope\")]", "REACTORGEN005", "REACTORGEN032")]
    [InlineData("[WrapContent(\"Nope\")]", "REACTORGEN007", "REACTORGEN032")]
    [InlineData("[WrapControlled(\"Nope\")]", "REACTORGEN003", "REACTORGEN033")]
    [InlineData("[WrapConvert(\"Nope\")]", "REACTORGEN008", "REACTORGEN032")]
    [InlineData("[WrapElementSlot(\"Nope\")]", "REACTORGEN013", "REACTORGEN032")]
    [InlineData("[WrapLifecycle(\"Nope\")]", "REACTORGEN011", "REACTORGEN032")]
    [InlineData("[WrapEvent(\"Pinged\", Enables = \"Nope\")]", "REACTORGEN020", "REACTORGEN032")]
    public void AWinUIOnlyAnalyzer_IsSilentOnAMauiTarget_WhereTheGeneratorReportsIt(string annotation, string analyzerId, string generatorId)
    {
        var winUI = Run(WinUIControl, GeneratorHarness.WinUI, annotation);
        Assert.Contains(analyzerId, winUI.Analyzer);
        var maui = Run(MauiControl, GeneratorHarness.Maui, annotation);
        Assert.DoesNotContain(analyzerId, maui.Analyzer);
        Assert.Single(maui.Generator, id => id == generatorId);
    }

    // Verification V4: a [WrapOneWay] naming no public settable property of an object wrapper's target is REACTORGEN006,
    // once (the generator leaves it to the analyzer). Mutant: the analyzer reading only [GenerateReactorWrapper] (the
    // mistake is reported by nothing). Positive control: a real property name is accepted by both.
    [Theory]
    [InlineData("Nope", 1)]
    [InlineData("Label", 0)]
    public void WrapOneWay_OnAnObjectWrapper_NamingNoSettableProperty_IsReportedOnce(string name, int expected)
    {
        const string marker = """
            using Microsoft.Maui.Controls;
            namespace Lib
            {
                public class Marker : Element
                {
                    public static readonly BindableProperty LabelProperty = BindableProperty.Create(nameof(Label), typeof(string), typeof(Marker));
                    public string? Label { get => (string?)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
                }
            }
            """;
        var compilation = GeneratorHarness.Compilation([marker,
            $"using Microsoft.UI.Reactor.Wrappers;\n[GenerateReactorObject(typeof(Lib.Marker))]\n[WrapOneWay(\"{name}\")]\npublic partial record MarkerElement;"], GeneratorHarness.Maui);
        var analyzer = GeneratorHarness.Analyze(compilation, [new WrapOneWayAnalyzer()]);
        var (result, _) = GeneratorHarness.Run(compilation);
        var reported = analyzer.Concat(result.Diagnostics).Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.Equal(expected, reported.Length);
        if (expected > 0) Assert.Contains("'Nope'", Assert.Single(reported, d => d.Id == "REACTORGEN006").GetMessage());
    }

    // Review M17: Include/Exclude accept a MAUI target's event names, and still report a name that is neither.
    [Fact]
    public void IncludeExclude_OnAMauiTarget_AcceptsEventNames_AndReportsUnknownOnes()
    {
        var events = GeneratorHarness.Analyze(GeneratorHarness.Compilation([MauiControl,
            "using Microsoft.UI.Reactor.Wrappers;\n[GenerateReactorWrapper(typeof(Lib.Gauge), Exclude = new[] { \"Pinged\", \"Count\" })] public partial record GaugeElement;"], GeneratorHarness.Maui), Analyzers);
        Assert.DoesNotContain(events, d => d.Id == WrapperIncludeExcludeAnalyzer.DiagnosticId);
        var unknown = GeneratorHarness.Analyze(GeneratorHarness.Compilation([MauiControl,
            "using Microsoft.UI.Reactor.Wrappers;\n[GenerateReactorWrapper(typeof(Lib.Gauge), Exclude = new[] { \"Pinged\", \"Nope\" })] public partial record GaugeElement;"], GeneratorHarness.Maui), Analyzers);
        Assert.Contains("'Nope'", Assert.Single(unknown, d => d.Id == WrapperIncludeExcludeAnalyzer.DiagnosticId).GetMessage());
    }
}
