using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using ControlsLayout = Microsoft.Maui.Controls.Layout;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Counts attachments per target.</summary>
public sealed class CountingBehavior : Behavior<VisualElement>
{
    public static readonly ConditionalWeakTable<BindableObject, StrongBox<int>> Attached = new();
    public static int Of(BindableObject target) => Attached.TryGetValue(target, out var box) ? box.Value : 0;
    protected override void OnAttachedTo(VisualElement bindable) { Attached.GetOrCreateValue(bindable).Value++; base.OnAttachedTo(bindable); }
}

/// <summary>An attached property whose changes are counted per target: an observable style-setter callback.</summary>
public static class StyleProbe
{
    public static readonly ConditionalWeakTable<BindableObject, StrongBox<int>> Changes = new();
    public static readonly BindableProperty MarkProperty = BindableProperty.CreateAttached("Mark", typeof(int), typeof(StyleProbe), 0,
        propertyChanged: (b, _, _) => Changes.GetOrCreateValue(b).Value++);
    public static int Of(BindableObject target) => Changes.TryGetValue(target, out var box) ? box.Value : 0;
}

/// <summary>Spec 905 §2.11.1 rule 11: the style shields of Reactor's own nodes, and who owns them (§2.1.12, §2.1.13).</summary>
[Collection(nameof(GlobalLookState))]
public sealed class ShieldTests : IDisposable
{
    private readonly Application? _previous = Application.Current;
    private readonly Application _app = new();
    private readonly List<string> _reports = [];

    public ShieldTests()
    {
        Application.Current = _app;
        StyleShields.CurrentApplication = () => _app;
        StyleShields.ResetForTests();
        LookReports.ResetForTests();
        LookReports.Observer = (_, message) => _reports.Add(message);
    }

    public void Dispose()
    {
        Application.Current = _previous;
        StyleShields.CurrentApplication = static () => Application.Current;
        StyleShields.ResetForTests();
        LookReports.Observer = null;
        LookReports.ResetForTests();
    }

    private static Style Counting(Type target, bool derived)
    {
        var style = new Style(target) { ApplyToDerivedTypes = derived };
        style.Setters.Add(new Setter { Property = StyleProbe.MarkProperty, Value = 1 });
        style.Setters.Add(new Setter { Property = ControlsLayout.PaddingProperty, Value = new Thickness(21) });
        style.Behaviors.Add(new CountingBehavior());
        return style;
    }

    private static string Count(ControlsLayout l) => $"{CountingBehavior.Of(l)}/{StyleProbe.Of(l)}/{l.Padding.Left}";

    private static ReactorBridge NewBridge() => ReactorBridge.Create(new DirectLabel());

    [Fact]
    public void AnAppLevelLayoutStyle_NeverReachesABridgeOrADirectViewHost_FromConstructionOn()
    {
        _app.Resources.Add(Counting(typeof(ControlsLayout), derived: true));
        var bridge = NewBridge();
        var host = DirectViewHost.Create();
        var grid = new Grid();
        Assert.Equal("0/0/0", Count(bridge));
        Assert.Equal("0/0/0", Count(host));
        // Positive control: a stock Grid takes it during its constructor.
        Assert.Equal("1/1/21", Count(grid));

        // Scoped derived Layout and Grid styles, after parenting.
        var scope = new ContentView();
        scope.Resources.Add(Counting(typeof(Grid), derived: true));
        scope.AddLogicalChild(bridge);
        scope.Content = host;
        Assert.Equal("0/0/0", Count(bridge));
        Assert.Equal("0/0/0", Count(host));
    }

    [Fact]
    public void WithoutTheConstructorShield_TheBaseConstructorAppliesTheAppStyle()
    {
        // Positive control for the application layer (§2.1.12): a node shield alone comes too late.
        _app.Resources.Add(Counting(typeof(ControlsLayout), derived: true));
        StyleShields.CurrentApplication = static () => null;
        var bridge = NewBridge();
        Assert.Equal(1, CountingBehavior.Of(bridge));
        Assert.Equal(0d, bridge.Padding.Left);
    }

    [Fact]
    public void TheShieldsChildrenStillTakeTheAppsStyles()
    {
        var bridge = NewBridge();
        var scope = new ContentView();
        scope.Resources.Add(Counting(typeof(Grid), derived: false));
        scope.AddLogicalChild(bridge);
        var inner = new Grid();
        bridge.AddLogicalChild(inner);
        Assert.Equal("1/1/21", Count(inner));
    }

    [Fact]
    public void NodeShields_ArePrivate_AndDistinctFromThePublishedShield()
    {
        var a = NewBridge();
        var b = NewBridge();
        var published = _app.Resources[typeof(ReactorBridge).FullName!];
        Assert.Same(StyleShields.OwnedFor(typeof(ReactorBridge)), published);
        var shieldA = a.Resources[typeof(ReactorBridge).FullName!];
        var shieldB = b.Resources[typeof(ReactorBridge).FullName!];
        Assert.NotSame(a.Resources, b.Resources);
        Assert.NotSame(shieldA, shieldB);
        Assert.NotSame(published, shieldA);
        Assert.NotSame(published, shieldB);
    }

    public static TheoryData<string> Mutations => new() { "S1", "S2", "S3", "S4", "S5" };

    [Theory]
    [MemberData(nameof(Mutations))]
    public void NoMutationOfThePublishedShieldOrTheReservedKey_ReachesALiveOrNextNode(string mutation)
    {
        var key = typeof(ReactorBridge).FullName!;
        var live = NewBridge();
        var scope = new ContentView();
        scope.AddLogicalChild(live);
        var published = (Style)_app.Resources[key];
        Style? appStyle = null;
        switch (mutation)
        {
            case "S1":
                published.BasedOn = Counting(typeof(ControlsLayout), derived: true);
                break;
            case "S2":
                published.Setters.Add(new Setter { Property = StyleProbe.MarkProperty, Value = 1 });
                published.Behaviors.Add(new CountingBehavior());
                break;
            case "S3":
                _app.Resources = new ResourceDictionary { Counting(typeof(ControlsLayout), derived: true) };
                break;
            case "S4":
                var replacement = new ResourceDictionary();
                replacement.MergedDictionaries.Add(new ResourceDictionary { (appStyle = Counting(typeof(ReactorBridge), derived: false)) });
                _app.Resources = replacement;
                break;
            case "S5":
                _app.Resources[key] = appStyle = Counting(typeof(ReactorBridge), derived: false);
                break;
        }
        Assert.Equal("0/0/0", Count(live));

        var next = NewBridge();
        scope.AddLogicalChild(next);
        Assert.Equal("0/0/0", Count(next));
        Assert.Equal("0/0/0", Count(live));

        var expected = mutation switch
        {
            "S1" or "S2" => "modified",
            "S4" or "S5" => "has an entry under the reserved",
            _ => null,
        };
        if (expected is null) Assert.Empty(_reports);
        else Assert.Contains(expected, Assert.Single(_reports));
        // The app's object is left as it is.
        if (appStyle is not null) Assert.Single(appStyle.Behaviors);
        Assert.True(StyleShields.IsPristine((Style)_app.Resources[key], typeof(ReactorBridge)));
    }

    [Fact]
    public void AKeyExistsCheck_WouldLetAForeignEntryReachTheNextNode()
    {
        // Positive control for validation: the same foreign entry reaches a node built without Reactor's check.
        _app.Resources[typeof(ReactorBridge).FullName!] = Counting(typeof(ReactorBridge), derived: false);
        StyleShields.CurrentApplication = static () => null;
        Assert.Equal(1, CountingBehavior.Of(NewBridge()));
    }

    [Fact]
    public void AReportIsMadeOncePerKeyAndCause()
    {
        var key = typeof(ReactorBridge).FullName!;
        _app.Resources[key] = new Style(typeof(ReactorBridge));
        NewBridge();
        _app.Resources[key] = new Style(typeof(ReactorBridge));
        NewBridge();
        Assert.Single(_reports);
    }
}
