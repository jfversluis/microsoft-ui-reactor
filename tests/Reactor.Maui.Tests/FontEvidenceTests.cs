using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 071 §2.10: font normalization, evidence and reports, against a stub platform.</summary>
[Collection(nameof(GlobalLookState))]
public sealed class FontEvidenceTests : IDisposable
{
    private readonly List<string> _reports = [];

    public FontEvidenceTests()
    {
        LookReports.ResetForTests();
        LookReports.Observer = (operation, message) => { if (operation is "FontFamily" or "FontTrait") _reports.Add(message); };
    }

    public void Dispose()
    {
        LookReports.Observer = null;
        FontEvidence.ResetForTests(null);
    }

    private sealed class StubFonts(string kind, int apiLevel = 0) : IFontPlatform
    {
        public HashSet<string> RegisteredNames { get; } = new(StringComparer.Ordinal) { "OpenSansRegular" };
        public HashSet<string> Installed { get; } = new(StringComparer.Ordinal) { "Helvetica-Bold" };
        public HashSet<string> Assets { get; } = new(StringComparer.OrdinalIgnoreCase) { "Lobster" };
        public string? Resolved { get; set; } = "sans-serif";
        public bool SingleFace { get; set; }
        public string Kind { get; } = kind;
        public int ApiLevel { get; } = apiLevel;
        public object Manager { get; } = new();
        public bool Registered(string family) => RegisteredNames.Contains(family);
        public bool Available(string family) => Installed.Contains(family);
        public bool Asset(string family) => Assets.Contains(family);
        public string? ResolvedSystemFamily(object platformView) => Resolved;
        public bool LacksTrait(object platformView, FontAttributes trait) => SingleFace;
    }

    // A connected view: the stub needs any platform view.
    private sealed class Connected : IViewHandler
    {
        public object? PlatformView { get; } = new();
        public bool HasContainer { get; set; }
        public object? ContainerView => null;
        public IView? VirtualView => null;
        public IMauiContext? MauiContext => null;
        IElement? IElementHandler.VirtualView => null;
        public void DisconnectHandler() { }
        public Size GetDesiredSize(double widthConstraint, double heightConstraint) => Size.Zero;
        public void Invoke(string command, object? args = null) { }
        public void PlatformArrange(Rect frame) { }
        public void SetMauiContext(IMauiContext mauiContext) { }
        public void SetVirtualView(IElement view) { }
        public void UpdateValue(string property) { }
    }

    private static MauiLabel Mounted(string family, FontAttributes attributes = FontAttributes.None)
    {
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Label("x").FontFamily(family) with { FontAttributes = attributes == FontAttributes.None ? null : attributes });
        return (MauiLabel)host.RootView!;
    }

    [Fact]
    public void AliasesAndWeightSuffixes_AreNotReported_MissingFamiliesOnceEach()
    {
        // Android 14+ (where an unknown family would be decided from the view's typeface): a weight suffix on a
        // registered alias is found as the alias.
        FontEvidence.ResetForTests(new StubFonts("Android", 34));
        foreach (var family in new[] { "sansserif", "sans-serif", "sans-serif-medium", "serif", "monospace", "OpenSansRegular-medium", "SANS-SERIF" })
            Mounted(family).Handler = new Connected();
        Assert.Empty(_reports);
        // The aliases are system families everywhere (iOS falls back to its system font for them, as intended).
        FontEvidence.ResetForTests(new StubFonts("Apple"));
        foreach (var family in new[] { "sansserif", "sans-serif", "sans-serif-medium", "serif", "monospace", "SANS-SERIF" })
            Mounted(family);
        Assert.Empty(_reports);

        foreach (var family in new[] { "NoSuchFont", "NoSuchFont.ttf", "no such font", "NoSuchFont", "nosuchfont" })
            Mounted(family);
        Assert.Equal(3, _reports.Count);
    }

    [Fact]
    public void ARegisteredAlias_NeedsNoNativeLookup()
    {
        FontEvidence.ResetForTests(new StubFonts("Apple"));
        Mounted("OpenSansRegular");
        Assert.Equal(0, FontEvidence.NativeLookups);
        // Positive control: an unregistered family looks up natively.
        Mounted("Helvetica-Bold");
        Assert.Equal(1, FontEvidence.NativeLookups);
        Assert.Empty(_reports);
    }

    [Fact]
    public void Missing_IsDefiniteOnApple_SuspectedOnAndroid14_AndSilentBelow()
    {
        FontEvidence.ResetForTests(new StubFonts("Apple"));
        Mounted("Missing");
        Assert.Contains("isn't registered", Assert.Single(_reports));

        _reports.Clear();
        FontEvidence.ResetForTests(new StubFonts("Android", 33));
        Mounted("Missing").Handler = new Connected();
        Assert.Empty(_reports);

        // Android 14+: decided from the view's resolved typeface once it connects.
        FontEvidence.ResetForTests(new StubFonts("Android", 34));
        var label = Mounted("Missing");
        Assert.Empty(_reports);
        label.Handler = new Connected();
        Assert.Contains("probably fell back", Assert.Single(_reports));

        // An asset isn't reported, nor a system family the view resolved to.
        _reports.Clear();
        var fonts = new StubFonts("Android", 34) { Resolved = "cursive" };
        FontEvidence.ResetForTests(fonts);
        Mounted("Lobster");
        Mounted("cursive").Handler = new Connected();
        Assert.Empty(_reports);
    }

    [Fact]
    public void Sizes_DontRepeat_AndTraitsAreReportedOncePerFamilyAndTrait()
    {
        FontEvidence.ResetForTests(new StubFonts("Apple") { SingleFace = true });
        foreach (var size in new[] { 12.0, 14, 20 })
            new TestHost(MauiHandlers.CreateRegistry()).Render(Label("x").FontFamily("Missing").FontSize(size));
        Assert.Single(_reports);

        _reports.Clear();
        Mounted("OpenSansRegular", FontAttributes.Bold).Handler = new Connected();
        Mounted("OpenSansRegular", FontAttributes.Bold).Handler = new Connected();
        Mounted("OpenSansRegular", FontAttributes.Bold | FontAttributes.Italic).Handler = new Connected();
        Assert.Equal(2, _reports.Count);

        // Android fakes traits: nothing.
        _reports.Clear();
        FontEvidence.ResetForTests(new StubFonts("Android", 34) { SingleFace = true });
        Mounted("OpenSansRegular", FontAttributes.Bold).Handler = new Connected();
        Assert.Empty(_reports);
    }
}
