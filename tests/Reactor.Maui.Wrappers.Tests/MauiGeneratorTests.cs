using Microsoft.CodeAnalysis;

namespace Microsoft.UI.Reactor.Maui.Wrappers.Tests;

/// <summary>
/// Spec 907 §5.3: the MAUI mode's rules on targets declared in source (WG1–WG11), with the diagnostics. Every generated
/// file must compile without a warning against the real MAUI and Reactor assemblies.
/// </summary>
public class MauiGeneratorTests
{
    private const string Controls = """
        using Microsoft.Maui;
        using Microsoft.Maui.Controls;
        using Microsoft.UI.Reactor.Wrappers;
        namespace Lib
        {
            public class Item : Element { }
            public sealed class ValueArgs(int? value) : System.EventArgs { public int? NewValue { get; } = value; public string Note => ""; }
            public delegate void CustomHandler(object sender, int value);
            public class VendorBase : View
            {
                public static readonly BindableProperty VendorProperty = BindableProperty.Create(nameof(Vendor), typeof(double), typeof(VendorBase));
                public double Vendor { get => (double)GetValue(VendorProperty); set => SetValue(VendorProperty, value); }
            }
            public class Gauge : VendorBase
            {
                public static readonly BindableProperty ValueProperty = BindableProperty.Create(nameof(Value), typeof(int?), typeof(Gauge));
                public int? Value { get => (int?)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
                public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(Gauge), defaultBindingMode: BindingMode.TwoWay);
                public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
                public static readonly BindableProperty BodyProperty = BindableProperty.Create(nameof(Body), typeof(View), typeof(Gauge));
                public View? Body { get => (View?)GetValue(BodyProperty); set => SetValue(BodyProperty, value); }
                public static readonly BindableProperty HeaderProperty = BindableProperty.Create(nameof(Header), typeof(IView), typeof(Gauge));
                public IView? Header { get => (IView?)GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }
                public static readonly BindableProperty ItemTemplateProperty = BindableProperty.Create(nameof(ItemTemplate), typeof(DataTemplate), typeof(Gauge));
                public DataTemplate? ItemTemplate { get => (DataTemplate?)GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
                public System.Collections.Generic.IList<Item> Items { get; } = new System.Collections.ObjectModel.ObservableCollection<Item>();
                public string? HostPage { get; set; }
                [System.Obsolete("old")] public static readonly BindableProperty OldProperty = BindableProperty.Create("Old", typeof(int), typeof(Gauge));
                [System.Obsolete("old")] public int Old { get => (int)GetValue(OldProperty); set => SetValue(OldProperty, value); }
                public static readonly BindableProperty CountProperty = BindableProperty.Create(nameof(Count), typeof(int), typeof(Gauge));
                public int Count { get => (int)GetValue(CountProperty); set => SetValue(CountProperty, value); }
                public event System.EventHandler<ValueArgs>? ValueChosen;
                public event System.EventHandler? Pinged;
                public event System.EventHandler<int>? CountChanged;
                public event CustomHandler? Custom;
                public void Raise() { ValueChosen?.Invoke(this, new(1)); Pinged?.Invoke(this, System.EventArgs.Empty); CountChanged?.Invoke(this, 1); Custom?.Invoke(this, 1); }
            }
            public class Meter : View
            {
                public static readonly BindableProperty LevelProperty = BindableProperty.Create(nameof(Level), typeof(int), typeof(Meter));
                public int Level { get => (int)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
                public event System.EventHandler<int>? LevelChosen;
                public event System.EventHandler? LevelChanged;
                public void Raise() { LevelChosen?.Invoke(this, 1); LevelChanged?.Invoke(this, System.EventArgs.Empty); }
            }
            public class Marker : Element
            {
                public static readonly BindableProperty LabelProperty = BindableProperty.Create(nameof(Label), typeof(string), typeof(Marker));
                public string? Label { get => (string?)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
            }
            public class NotAView : BindableObject { }
            public abstract class AbstractView : View { }
            public class NoCtor : View { public NoCtor(int x) { } }
        }
        """;

    private static (GeneratorDriverRunResult Result, string Source, string[] Problems) Generate(string declarations, string file = "GaugeElement.Maui.g.cs")
    {
        var (result, output) = GeneratorHarness.Run(GeneratorHarness.Compilation([Controls, "using Microsoft.UI.Reactor.Wrappers;\n" + declarations], GeneratorHarness.Maui));
        var tree = result.GeneratedTrees.SingleOrDefault(t => Path.GetFileName(t.FilePath) == file);
        return (result, tree?.GetText().ToString() ?? "", GeneratorHarness.GeneratedCodeProblems(output));
    }

    private static void NoProblems(string[] problems) => Assert.True(problems.Length == 0, string.Join("\n", problems));

    private static string[] Ids(GeneratorDriverRunResult result) => [.. result.Diagnostics.Select(d => d.Id).Order(StringComparer.Ordinal)];

    // WG1: the three bases, named in REACTORGEN001's message.
    [Theory]
    [InlineData("[GenerateReactorWrapper(typeof(Lib.NotAView))] public partial record GaugeElement;")]
    [InlineData("[GenerateReactorWrapper(typeof(Lib.AbstractView))] public partial record GaugeElement;")]
    [InlineData("[GenerateReactorWrapper(typeof(Lib.NoCtor))] public partial record GaugeElement;")]
    [InlineData("[GenerateReactorWrapper(typeof(Lib.Marker))] public partial record GaugeElement;")]
    [InlineData("[GenerateReactorObject(typeof(Lib.Gauge))] public partial record GaugeElement;")]
    [InlineData("[GenerateReactorObject(typeof(string))] public partial record GaugeElement;")]
    [InlineData("[GenerateReactorWrapper(typeof(string))] public partial record GaugeElement;")]
    public void AnUnsupportedTarget_IsREACTORGEN001_NamingTheBases(string declaration)
    {
        var (result, source, _) = Generate(declaration);
        var d = Assert.Single(result.Diagnostics);
        Assert.Equal("REACTORGEN001", d.Id);
        Assert.Contains("Microsoft.Maui.Controls.View", d.GetMessage());
        Assert.Contains("Microsoft.Maui.Controls.BindableObject", d.GetMessage());
        Assert.Equal("", source);
    }

    [Fact]
    public void AVisualTarget_IsAViewElement_WithAControlDescriptor_RegisteredProcessWide()
    {
        var (result, source, problems) = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))] public partial record GaugeElement;");
        NoProblems(problems);
        Assert.Contains("partial record GaugeElement : global::Microsoft.UI.Reactor.Maui.ViewElement", source);
        Assert.Contains("ControlDescriptor<GaugeElement, global::Lib.Gauge> Descriptor = new", source);
        Assert.Contains("static GaugeElement() => global::Microsoft.UI.Reactor.Hosting.ElementHandlerRegistry.RegisterShared(Descriptor);", source);
        Assert.Contains("public static GaugeElement Gauge(", source);
        // WG2: the vendor base's property is surfaced unless a cutoff says otherwise; View's own are not.
        Assert.Contains(".Property(global::Lib.VendorBase.VendorProperty, static e => e.Vendor)", source);
        Assert.DoesNotContain("e.WidthRequest", source);
        // WG9: no reflection in emitted code.
        Assert.DoesNotContain("typeof(", source);
        Assert.DoesNotContain("GetType(", source);
        Assert.Equal(["REACTORGEN030"], Ids(result));
    }

    [Fact]
    public void InheritanceCutoff_DropsTheVendorBasesProperties()
    {
        var (_, source, problems) = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge), InheritanceCutoff = typeof(Lib.VendorBase))] public partial record GaugeElement;");
        NoProblems(problems);
        Assert.DoesNotContain("Vendor", source);
        Assert.Contains("e.Value", source);
    }

    // WG3: a CLR-only member only when annotated.
    [Fact]
    public void ACLROnlyMember_IsSurfaced_OnlyWhenAnnotated()
    {
        Assert.DoesNotContain("HostPage", Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))] public partial record GaugeElement;").Source);
        var oneWay = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapOneWay(\"HostPage\")] public partial record GaugeElement;");
        NoProblems(oneWay.Problems);
        Assert.Contains(".OneWay(static e => e.HostPage, static (c, v) => { if (v is { } x) c.HostPage = x; })", oneWay.Source);
        var initial = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapInitial(\"HostPage\")] public partial record GaugeElement;");
        Assert.Contains(".Initial(static e => e.HostPage, static (c, v) => { if (v is { } x) c.HostPage = x; })", initial.Source);
    }

    // WG7a–WG7d: slots by declared type; templates and collections only when annotated.
    [Fact]
    public void Slots_FollowTheDeclaredType_AndTemplatesAndCollections_NeedAnAnnotation()
    {
        var plain = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))] public partial record GaugeElement;").Source;
        Assert.Contains(".ControlsView(\"Body\", static e => e.Body, static (c, v) => c.Body = v!)", plain);
        Assert.Contains(".View(\"Header\", static e => e.Header, static (c, v) => c.Header = v!)", plain);
        Assert.DoesNotContain("ItemTemplate", plain);
        Assert.DoesNotContain("Items", plain);

        var (result, source, problems) = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapCollection(\"Items\")][WrapTemplate(\"ItemTemplate\")] public partial record GaugeElement;");
        NoProblems(problems);
        Assert.Contains(".Collection<global::Lib.Item>(\"Items\", static e => e.Items, static c => c.Items)", source);
        Assert.Contains("params global::Microsoft.UI.Reactor.Core.Element?[] items", source);
        Assert.Contains(".Template(static e => e.ItemTemplate, static (c, v) => c.ItemTemplate = v)", source);
        Assert.DoesNotContain("REACTORGEN032", Ids(result));
    }

    // Review M3: an annotation naming something that doesn't exist, or a property that can't be surfaced as asked, is an
    // error naming the part that failed; a WinUI-only annotation is REACTORGEN032 (a warning). One diagnostic each.
    [Fact]
    public void AnAnnotationNamingSomethingThatDoesntFit_IsREACTORGEN033_NamingThePart()
    {
        var (result, _, _) = Generate("""
            [GenerateReactorWrapper(typeof(Lib.Gauge))]
            [WrapCollection("Count")]
            [WrapTemplate("Title")]
            [WrapControlled("Value", ChangedEvent = "NoSuchEvent")]
            [WrapControlled("NoSuchProperty")]
            [WrapInitial("Nothing")]
            [WrapAfterParent("Missing")]
            [WrapContent("Body")]
            public partial record GaugeElement;
            """);
        string Message(string part) => Assert.Single(result.Diagnostics, d => d.Id == "REACTORGEN033" && d.GetMessage().Contains(part, StringComparison.Ordinal)).GetMessage();
        Assert.Contains("isn't a readable collection", Message("WrapCollection(\"Count\")"));
        Assert.Contains("isn't a settable DataTemplate", Message("WrapTemplate(\"Title\")"));
        Assert.Contains("has no public event 'NoSuchEvent'", Message("WrapControlled(\"Value\")"));
        Assert.Contains("has no public property 'NoSuchProperty'", Message("WrapControlled(\"NoSuchProperty\")"));
        Assert.Contains("has no public property 'Nothing'", Message("WrapInitial"));
        Assert.Contains("has no public property 'Missing'", Message("WrapAfterParent"));
        Assert.Equal(6, result.Diagnostics.Count(d => d.Id == "REACTORGEN033"));
        Assert.All(result.Diagnostics.Where(d => d.Id == "REACTORGEN033"), d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        var winUIOnly = Assert.Single(result.Diagnostics, d => d.Id == "REACTORGEN032");
        Assert.Contains("WrapContent", winUIOnly.GetMessage());
    }

    // [WrapOneWay] naming no settable property is REACTORGEN006's (the analyzer), not also REACTORGEN033's; one naming a
    // property the record declares itself is the generator's.
    [Fact]
    public void AnUnknownWrapOneWay_IsLeftToTheAnalyzer_AndAnUnsurfacedOne_IsREACTORGEN033()
    {
        Assert.DoesNotContain("REACTORGEN033", Ids(Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapOneWay(\"Nothing\")] public partial record GaugeElement;").Result));
        var declared = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapOneWay(\"HostPage\")] public partial record GaugeElement { public string? HostPage { get; init; } }");
        Assert.Contains("isn't surfaced", Assert.Single(declared.Result.Diagnostics, d => d.Id == "REACTORGEN033").GetMessage());
    }

    // Review L1: After names a surfaced member; anything else is REACTORGEN033, and no string reaches the output.
    [Fact]
    public void AfterNamingNoMember_IsREACTORGEN033_AndIsntEmitted()
    {
        var (result, source, problems) = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapAfterParent(\"Value\", After = \"x\\\") + \\\"\")] public partial record GaugeElement;");
        NoProblems(problems);
        Assert.Contains("isn't a surfaced member", Assert.Single(result.Diagnostics, d => d.Id == "REACTORGEN033").GetMessage());
        Assert.Contains(".AfterParent(\"Value\")", source);
        Assert.DoesNotContain("after:", source);
    }

    // Review M2, M4: the WinUI mode's arguments set on a MAUI target are REACTORGEN032.
    [Fact]
    public void WinUIOnlyArguments_OnAMauiTarget_AreREACTORGEN032()
    {
        var (result, _, _) = Generate("""
            [GenerateReactorWrapper(typeof(Lib.Gauge), GenerateModifiers = false, RegisterAssembly = true)]
            [WrapControlled("Value", ChangedEvent = "ValueChosen", Arg = "NewValue", Deferred = true)]
            [WrapControlled("Count", Events = new[] { "CountChanged" })]
            [WrapEvent("Pinged", Enables = "Count")]
            public partial record GaugeElement;
            """);
        var messages = result.Diagnostics.Where(d => d.Id == "REACTORGEN032").Select(d => d.GetMessage()).ToList();
        Assert.Equal(5, messages.Count);
        Assert.Contains(messages, m => m.StartsWith("GenerateModifiers", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.StartsWith("RegisterAssembly", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Contains("Deferred applies to WinUI", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Contains("Events applies to WinUI", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Contains("Enables applies to WinUI", StringComparison.Ordinal));
    }

    // Review M2: the MAUI mode's annotations on a WinUI target are REACTORGEN034, and the WinUI output is the same as
    // without them (the positive control: the same input without them generates the source compared).
    [Fact]
    public void MauiOnlyAnnotations_OnAWinUITarget_AreREACTORGEN034_AndChangeNoOutput()
    {
        var input = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "WinUICorpus", Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "WinUICorpus"), "068-*.cs").Select(Path.GetFileName).Single()!));
        var annotated = input.Replace(
            "[Microsoft.UI.Reactor.Wrappers.WrapControlled(\"IsOn\", ChangedEvent = \"Toggled\")]",
            "[Microsoft.UI.Reactor.Wrappers.WrapControlled(\"IsOn\", ChangedEvent = \"Toggled\", Arg = \"X\")][Microsoft.UI.Reactor.Wrappers.WrapCollection(\"A\")][Microsoft.UI.Reactor.Wrappers.WrapTemplate(\"B\")][Microsoft.UI.Reactor.Wrappers.WrapInitial(\"C\")][Microsoft.UI.Reactor.Wrappers.WrapAfterParent(\"D\")]")
            .Replace("GenerateReactorWrapper(typeof(App.Toggle))", "GenerateReactorWrapper(typeof(App.Toggle), InheritanceCutoff = typeof(object))");
        Assert.NotEqual(input, annotated);
        var (plain, _) = GeneratorHarness.Run(GeneratorHarness.Compilation([input], GeneratorHarness.WinUI));
        var (marked, _) = GeneratorHarness.Run(GeneratorHarness.Compilation([annotated], GeneratorHarness.WinUI));
        Assert.Equal(6, marked.Diagnostics.Count(d => d.Id == "REACTORGEN034"));
        Assert.DoesNotContain("REACTORGEN034", Ids(plain));
        static string Files(GeneratorDriverRunResult r) => string.Join("\n", r.GeneratedTrees.Select(t => $"=== {Path.GetFileName(t.FilePath)}\n{t.GetText()}"));
        Assert.NotEmpty(plain.GeneratedTrees);
        Assert.Equal(Files(plain), Files(marked));
    }

    // Review M1: an explicit one-way or mount-only annotation wins over the {P}/{P}Changed pairing.
    [Fact]
    public void WrapOneWayAndWrapInitial_WinOverThePropertyChangedPair()
    {
        var oneWay = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapOneWay(\"Count\")] public partial record GaugeElement;");
        NoProblems(oneWay.Problems);
        Assert.Contains(".Property(global::Lib.Gauge.CountProperty, static e => e.Count)", oneWay.Source);
        Assert.DoesNotContain("ControlledArmed<int>", oneWay.Source);
        var initial = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapInitial(\"Count\")] public partial record GaugeElement;");
        NoProblems(initial.Problems);
        Assert.Contains(".Initial(static e => e.Count, static (c, v) => { if (v is { } x) c.Count = x; })", initial.Source);
        Assert.DoesNotContain("ControlledArmed<int>", initial.Source);
    }

    // Review M5: a controlled P whose event is another one, beside an event named {P}Changed: one OnPChanged, no CS0102.
    [Fact]
    public void AnotherPropertyChangedEvent_BesideAControlledValue_IsntSurfaced()
    {
        var (result, source, problems) = Generate("[GenerateReactorWrapper(typeof(Lib.Meter))][WrapControlled(\"Level\", ChangedEvent = \"LevelChosen\")] public partial record MeterElement;", "MeterElement.Maui.g.cs");
        NoProblems(problems);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(source, @"OnLevelChanged \{ get; init; \}"));
        Assert.Contains(result.Diagnostics, d => d.Id == "REACTORGEN032" && d.GetMessage().Contains("LevelChanged", StringComparison.Ordinal));
    }

    // Review M6: [WrapCollection(Move = false)] reaches the slot.
    [Fact]
    public void ACollectionWithoutMove_IsEmittedSo()
    {
        var (_, source, problems) = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapCollection(\"Items\", Move = false)] public partial record GaugeElement;");
        NoProblems(problems);
        Assert.Contains(".Collection<global::Lib.Item>(\"Items\", static e => e.Items, static c => c.Items, move: false)", source);
    }

    // WG5 and WG6: an annotated controlled value with its event's value, armed; else read back.
    [Fact]
    public void AControlledValue_IsArmed_WithTheEventsValue_OrTheControlsReadBack()
    {
        var (_, source, problems) = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapControlled(\"Value\", ChangedEvent = \"ValueChosen\", Arg = \"NewValue\")] public partial record GaugeElement;");
        NoProblems(problems);
        Assert.Contains(".ControlledArmed<int?>(", source);
        // WG8: held for the control's lifetime (a weak event would drop the lambda).
        Assert.Contains("__c.ValueChosen += global::Microsoft.UI.Reactor.Maui.Handlers.HeldHandlers.Hold(__c, new global::System.EventHandler<", source);
        Assert.Contains("ValueArgs>((_, __a) => __report(__a.NewValue)))", source);
        Assert.Contains("public global::System.Action<int?>? OnValueChanged { get; init; }", source);
        // The controlled value's event reports through On{P}Changed, not a second callback.
        Assert.DoesNotContain("OnValueChosen", source);

        var readBack = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapControlled(\"Value\", ChangedEvent = \"Pinged\")] public partial record GaugeElement;").Source;
        Assert.Contains("__c.Pinged += global::Microsoft.UI.Reactor.Maui.Handlers.HeldHandlers.Hold(__c, new global::System.EventHandler((_, _) => __report(__c.Value)))", readBack);
    }

    [Fact]
    public void AControlledValue_WhoseArgIsMissingOrDoesntConvert_IsREACTORGEN033()
    {
        var (result, source, _) = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapControlled(\"Value\", ChangedEvent = \"ValueChosen\", Arg = \"Note\")] public partial record GaugeElement;");
        Assert.Contains("doesn't convert to 'Value'", Assert.Single(result.Diagnostics, d => d.Id == "REACTORGEN033").GetMessage());
        Assert.DoesNotContain("ControlledArmed<int?>", source);
        var missing = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapControlled(\"Value\", ChangedEvent = \"ValueChosen\", Arg = \"Nope\")] public partial record GaugeElement;");
        Assert.Contains("'ValueArgs' has no public property 'Nope'", Assert.Single(missing.Result.Diagnostics, d => d.Id == "REACTORGEN033").GetMessage());
    }

    // WinUI's {P}/{P}Changed pairing stays as the fallback.
    [Fact]
    public void ThePropertyChangedPair_IsControlled_ByTheFallback()
    {
        var source = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))] public partial record GaugeElement;").Source;
        Assert.Contains(".ControlledArmed<int>(", source);
        Assert.Contains("static e => e.Count.GetValueOrDefault(),", source);
        Assert.Contains("__c.CountChanged += global::Microsoft.UI.Reactor.Maui.Handlers.HeldHandlers.Hold(__c, new global::System.EventHandler<int>((_, _) => __report(__c.Count)))", source);
    }

    // WG5/WG10: a two-way default without [WrapControlled] is reported (info), never inferred.
    [Fact]
    public void ATwoWayDefault_IsREACTORGEN030_AndStaysOneWay()
    {
        var (result, source, _) = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))] public partial record GaugeElement;");
        var d = Assert.Single(result.Diagnostics, d => d.Id == "REACTORGEN030");
        Assert.Equal(DiagnosticSeverity.Info, d.Severity);
        Assert.Contains("Gauge.Title", d.GetMessage());
        Assert.Contains(".Property(global::Lib.Gauge.TitleProperty, static e => e.Title)", source);
        var annotated = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapControlled(\"Title\", ChangedEvent = \"Pinged\")] public partial record GaugeElement;");
        Assert.DoesNotContain("REACTORGEN030", Ids(annotated.Result));
    }

    // WG11 with WG10's check.
    [Fact]
    public void AfterParent_EmitsTheDependency_AndADependencyThatIsntDeferred_IsREACTORGEN031()
    {
        var (result, source, problems) = Generate("""
            [GenerateReactorWrapper(typeof(Lib.Gauge))]
            [WrapAfterParent("Value", After = "Vendor")]
            [WrapAfterParent("Vendor")]
            [WrapAfterParent("Count", After = "Title")]
            public partial record GaugeElement;
            """);
        NoProblems(problems);
        Assert.Contains(".AfterParent(\"Value\", after: \"Vendor\")", source);
        Assert.Contains(".AfterParent(\"Vendor\")", source);
        Assert.Contains(".AfterParent(\"Count\")", source);
        var d = Assert.Single(result.Diagnostics, d => d.Id == "REACTORGEN031");
        Assert.Equal(DiagnosticSeverity.Warning, d.Severity);
        Assert.Contains("'Title'", d.GetMessage());
    }

    // WG8: EventHandler and EventHandler<T> only; [WrapEvent] projects the args; reports go through Report.
    [Fact]
    public void Events_BecomeCallbacks_ReportedThroughTheLiveElement()
    {
        var (_, source, problems) = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))][WrapEvent(\"ValueChosen\", Arg = \"NewValue\")] public partial record GaugeElement;");
        NoProblems(problems);
        Assert.Contains("public global::System.Action<int?>? OnValueChosen { get; init; }", source);
        Assert.Contains("context.Report(e => e.OnValueChosen?.Invoke(__a.NewValue));", source);
        Assert.Contains("public global::System.Action? OnPinged { get; init; }", source);
        Assert.Contains("context.Report(e => e.OnPinged?.Invoke());", source);
        Assert.DoesNotContain("OnCustom", source);
    }

    [Fact]
    public void ObsoleteMembers_IncludeExclude_AndAuthorDeclaredMembers_AreRespected()
    {
        var plain = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))] public partial record GaugeElement;").Source;
        Assert.DoesNotContain("Old", plain);
        var excluded = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge), Exclude = new[] { \"Title\", \"Pinged\" })] public partial record GaugeElement;").Source;
        Assert.DoesNotContain("Title", excluded);
        Assert.DoesNotContain("OnPinged", excluded);
        var included = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge), AutoDiscover = false, Include = new[] { \"Value\" })] public partial record GaugeElement;");
        NoProblems(included.Problems);
        Assert.Contains("e.Value", included.Source);
        Assert.DoesNotContain("Vendor", included.Source);
        var declared = Generate("[GenerateReactorWrapper(typeof(Lib.Gauge))] public partial record GaugeElement { public int? Value { get; init; } }");
        NoProblems(declared.Problems);
        Assert.DoesNotContain("e.Value)", declared.Source);
    }

    [Fact]
    public void ANonVisualTarget_IsAnObjectElement_WithAnObjectDescriptor()
    {
        var (result, source, problems) = Generate("[GenerateReactorObject(typeof(Lib.Marker))] public partial record MarkerElement;", "MarkerElement.Maui.g.cs");
        Assert.Empty(result.Diagnostics);
        NoProblems(problems);
        Assert.Contains("partial record MarkerElement : global::Microsoft.UI.Reactor.Maui.ObjectElement", source);
        Assert.Contains("ObjectDescriptor<MarkerElement, global::Lib.Marker> Descriptor", source);
        Assert.Contains(".Property(global::Lib.Marker.LabelProperty, static e => e.Label)", source);
        Assert.Contains("RegisterShared(Descriptor)", source);
    }

    [Fact]
    public void TheDescriptorOnlyMode_IsWinUIs_AndReportsOnAMauiTarget()
    {
        var (result, source, _) = Generate("[GenerateReactorDescriptor(typeof(Lib.Gauge))] public partial record GaugeElement : Microsoft.UI.Reactor.Maui.ViewElement;", "GaugeElement.Descriptor.g.cs");
        Assert.Equal("REACTORGEN032", Assert.Single(result.Diagnostics).Id);
        Assert.Equal("", source);
    }
}
