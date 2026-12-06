using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 905 §2.10: font normalization, evidence and reports, against a stub platform.</summary>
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

    public static TheoryData<bool> Registries => new() { false, true };

    // The registry the tests mount through: Controls labels, or direct ones (each branch of the evidence's handler wait).
    private bool _direct;

    /// <summary>A mounted label's view: a Controls label or a direct one; <see cref="Connect"/> gives it a handler.</summary>
    private IView Mounted(string family, FontAttributes attributes = FontAttributes.None, double? size = null)
    {
        var label = Label("x").FontFamily(family) with { FontAttributes = attributes == FontAttributes.None ? null : attributes };
        if (size is { } value) label = label.FontSize(value);
        var host = new TestHost(_direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry()).Render(label);
        Assert.IsType(_direct ? typeof(DirectLabel) : typeof(MauiLabel), host.RootView);
        return (IView)host.RootView!;
    }

    private static void Connect(IView view) => view.Handler = new Connected();

    [Theory]
    [MemberData(nameof(Registries))]
    public void AliasesAndWeightSuffixes_AreNotReported_MissingFamiliesOnceEach(bool direct)
    {
        _direct = direct;
        // Android 14+ (where an unknown family would be decided from the view's typeface): a weight suffix on a
        // registered alias is found as the alias.
        FontEvidence.ResetForTests(new StubFonts("Android", 34));
        foreach (var family in new[] { "sansserif", "sans-serif", "sans-serif-medium", "serif", "monospace", "OpenSansRegular-medium", "SANS-SERIF" })
            Connect(Mounted(family));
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

    [Theory]
    [MemberData(nameof(Registries))]
    public void ARegisteredAlias_NeedsNoNativeLookup(bool direct)
    {
        _direct = direct;
        FontEvidence.ResetForTests(new StubFonts("Apple"));
        Mounted("OpenSansRegular");
        Assert.Equal(0, FontEvidence.NativeLookups);
        // Positive control: an unregistered family looks up natively.
        Mounted("Helvetica-Bold");
        Assert.Equal(1, FontEvidence.NativeLookups);
        Assert.Empty(_reports);
    }

    [Theory]
    [MemberData(nameof(Registries))]
    public void Missing_IsDefiniteOnApple_SuspectedOnAndroid14_AndSilentBelow(bool direct)
    {
        _direct = direct;
        FontEvidence.ResetForTests(new StubFonts("Apple"));
        Mounted("Missing");
        Assert.Contains("isn't registered", Assert.Single(_reports));

        _reports.Clear();
        FontEvidence.ResetForTests(new StubFonts("Android", 33));
        Connect(Mounted("Missing"));
        Assert.Empty(_reports);

        // Android 14+: decided from the view's resolved typeface once it connects.
        FontEvidence.ResetForTests(new StubFonts("Android", 34));
        var label = Mounted("Missing");
        Assert.Empty(_reports);
        Connect(label);
        Assert.Contains("probably fell back", Assert.Single(_reports));

        // An asset isn't reported, nor a system family the view resolved to.
        _reports.Clear();
        var fonts = new StubFonts("Android", 34) { Resolved = "cursive" };
        FontEvidence.ResetForTests(fonts);
        Mounted("Lobster");
        Connect(Mounted("cursive"));
        Assert.Empty(_reports);
    }

    [Theory]
    [MemberData(nameof(Registries))]
    public void Sizes_DontRepeat_AndTraitsAreReportedOncePerFamilyAndTrait(bool direct)
    {
        _direct = direct;
        FontEvidence.ResetForTests(new StubFonts("Apple") { SingleFace = true });
        foreach (var size in new[] { 12.0, 14, 20 })
            Mounted("Missing", size: size);
        Assert.Single(_reports);

        _reports.Clear();
        Connect(Mounted("OpenSansRegular", FontAttributes.Bold));
        Connect(Mounted("OpenSansRegular", FontAttributes.Bold));
        Connect(Mounted("OpenSansRegular", FontAttributes.Bold | FontAttributes.Italic));
        Assert.Equal(2, _reports.Count);

        // Android fakes traits: nothing.
        _reports.Clear();
        FontEvidence.ResetForTests(new StubFonts("Android", 34) { SingleFace = true });
        Connect(Mounted("OpenSansRegular", FontAttributes.Bold));
        Assert.Empty(_reports);
    }

    [Theory]
    [MemberData(nameof(Registries))]
    public void AFamilyReachingAConnectedView_IsDecidedAtOnce(bool direct)
    {
        FontEvidence.ResetForTests(new StubFonts("Android", 34));
        var host = new TestHost(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry()).Render(Label("x").FontFamily("OpenSansRegular"));
        var view = (IView)host.RootView!;
        Connect(view);
        Assert.Empty(_reports);

        host.Render(Label("x").FontFamily("Missing"));
        Assert.Same(view, host.RootView);
        Assert.Contains("probably fell back", Assert.Single(_reports));
    }

    [Fact]
    public void ACheckForAKnownFamily_AllocatesNothing()
    {
        FontEvidence.ResetForTests(new StubFonts("Apple") { SingleFace = true });
        var view = new MauiLabel { Handler = new Connected() };
        FontEvidence.Check("OpenSansRegular", FontAttributes.Bold | FontAttributes.Italic, view);
        FontEvidence.Check("Helvetica-Bold", FontAttributes.None, view);
        Assert.Equal(2, _reports.Count);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1_000; i++)
        {
            FontEvidence.Check("OpenSansRegular", FontAttributes.Bold, view);
            FontEvidence.Check(" opensansregular ", FontAttributes.Italic, view);
            FontEvidence.Check("Helvetica-Bold", FontAttributes.None, view);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(2, _reports.Count);
        Assert.Equal(1, FontEvidence.NativeLookups);
    }

    // A direct view's handler is set before MAUI maps it (unlike a Controls view's HandlerChanged, raised after the
    // first mappings), so its typeface is read once the mappings ran: found on Android 14+ (review 10, device run).
    private sealed class MappingFonts() : IFontPlatform
    {
        public bool Mapped { get; set; }
        public string Kind => "Android";
        public int ApiLevel => 34;
        public object Manager { get; } = new();
        public bool Registered(string family) => false;
        public bool Available(string family) => false;
        public bool Asset(string family) => false;
        public string? ResolvedSystemFamily(object platformView) => Mapped ? "sans-serif" : null;
        public bool LacksTrait(object platformView, FontAttributes trait) => false;
    }

    // A handler assigned before its platform view exists (MAUI assigns a direct view's handler mid-setup).
    private sealed class LateConnected : IViewHandler
    {
        public object? PlatformView { get; set; }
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

    [Theory]
    [MemberData(nameof(Registries))]
    public void AViewConnectedBeforeItsMappings_IsDecidedAfterThem(bool direct)
    {
        _direct = direct;
        var fonts = new MappingFonts();
        FontEvidence.ResetForTests(fonts);
        var deferred = new Queue<Action>();
        FontEvidence.AfterMappings = deferred.Enqueue;
        try
        {
            var view = Mounted("Missing");
            // MAUI assigns the handler, then creates the platform view and maps the font; the deferred decision runs after.
            var handler = new LateConnected();
            view.Handler = handler;
            handler.PlatformView = new object();
            fonts.Mapped = true;
            while (deferred.TryDequeue(out var work)) work();
            Assert.Contains("probably fell back", Assert.Single(_reports));
        }
        finally
        {
            FontEvidence.AfterMappings = null;
        }
    }
}
