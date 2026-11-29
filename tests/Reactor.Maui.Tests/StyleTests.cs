using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiButton = Microsoft.Maui.Controls.Button;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MauiStack = Microsoft.Maui.Controls.VerticalStackLayout;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 071 §2.7: element styles, scopes, membership and restyling without rendering.</summary>
[Collection(nameof(GlobalLookState))]
public sealed class StyleTests : IDisposable
{
    private static readonly AppThemeValue<Color> Themed = AppThemeValue.Of(Colors.Red, Colors.Blue);
    private readonly ThemeSource _source = ThemeSource.ForTests(AppTheme.Light);

    public StyleTests() => LookReports.ResetForTests();

    public void Dispose()
    {
        ThemeSource.ForTests(AppTheme.Light);
        StyleShields.CurrentApplication = static () => Application.Current;
        LookReports.Observer = null;
    }

    public static TheoryData<bool> Registries => new() { false, true };

    private static TestHost Host(bool direct) => new(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry());

    private static (Color? Color, double Size, double Opacity, Thickness Margin) Read(object view) => view switch
    {
        MauiLabel l => (l.TextColor, l.FontSize, l.Opacity, l.Margin),
        DirectLabel d => (d.TextColor, d.Font.Size, d.Opacity, d.Margin),
        _ => throw new InvalidOperationException(view.GetType().Name),
    };

    private static object Child(TestHost host, int index) => host.RootView switch
    {
        MauiStack s => s[index],
        DirectLayout d => d[index],
        var other => throw new InvalidOperationException(other?.GetType().Name),
    };

    [Theory]
    [MemberData(nameof(Registries))]
    public void AStyle_FillsUnsetProperties_FieldByField_AndTheDeclarationWins(bool direct)
    {
        var styles = ElementStyles.Empty.Add(Label("").TextColor(Colors.Red).FontSize(20).Opacity(0.5));
        var host = Host(direct).Render(WithStyles(styles, VStack(
            Label("plain"),
            Label("own").TextColor(Colors.Green).Margin(4))));

        Assert.Equal((Colors.Red, 20.0, 0.5, default(Thickness)), Read(Child(host, 0)));
        // The declaration's color wins; its Margin and the style's Opacity, both modifiers, merge field by field.
        Assert.Equal((Colors.Green, 20.0, 0.5, new Thickness(4)), Read(Child(host, 1)));
    }

    [Theory]
    [MemberData(nameof(Registries))]
    public void Scopes_FallThroughPerType(bool direct)
    {
        var outer = ElementStyles.Empty.Add(Label("").TextColor(Colors.Red)).Add(Button("").FontSize(30));
        var inner = ElementStyles.Empty.Add(Label("").TextColor(Colors.Green));
        Element Tree(ElementStyles innerStyles, ElementStyles? outerStyles = null) =>
            WithStyles(outerStyles ?? outer, VStack(Label("outer"), WithStyles(innerStyles, VStack(Label("inner"), Button("b")))));
        var host = Host(direct).Render(Tree(inner));
        var innerStack = Child(host, 1);
        object InnerChild(int i) => innerStack is MauiStack s ? s[i] : ((DirectLayout)innerStack)[i];
        double ButtonSize(object b) => b is MauiButton mb ? mb.FontSize : ((DirectButton)b).Font.Size;

        Assert.Equal(Colors.Red, Read(Child(host, 0)).Color);
        Assert.Equal(Colors.Green, Read(InnerChild(0)).Color);
        // The inner scope has no Button entry: the outer one applies.
        Assert.Equal(30.0, ButtonSize(InnerChild(1)));

        host.Render(Tree(inner.Remove<LabelElement>()));
        Assert.Equal(Colors.Red, Read(InnerChild(0)).Color);

        // An outer restyle reaches the inner scope's members of types it doesn't style (the inner instance unchanged).
        host.Render(Tree(inner));
        host.Render(Tree(inner, outer.Add(Button("").FontSize(40))));
        Assert.Equal(40.0, ButtonSize(InnerChild(1)));
        Assert.Equal(Colors.Green, Read(InnerChild(0)).Color);
    }

    public sealed class Skipped : Component
    {
        public static int Renders;

        public override Element Render()
        {
            Renders++;
            return VStack(Label("a"), Label("b").FontSize(12));
        }
    }

    [Theory]
    [MemberData(nameof(Registries))]
    public void Restyling_ReachesEveryMember_BeneathASkippedComponent_WithoutRendering(bool direct)
    {
        var host = Host(direct).Render(WithStyles(ElementStyles.Empty, Component<Skipped>()));
        object Label(int i) => host.RootView is MauiStack s ? s[i] : ((DirectLayout)host.RootView!)[i];
        var a = Label(0);
        var defaults = Read(a);
        Skipped.Renders = 0;
        var resolutions = StyleScope.Resolutions;

        var styled = ElementStyles.Empty.Add(Factories.Label("").TextColor(Colors.Red).FontSize(20));
        host.Render(WithStyles(styled, Component<Skipped>()));
        Assert.Equal((Colors.Red, 20.0), (Read(Label(0)).Color, Read(Label(0)).Size));
        // The declared size wins over the style's.
        Assert.Equal((Colors.Red, 12.0), (Read(Label(1)).Color, Read(Label(1)).Size));

        host.Render(WithStyles(ElementStyles.Empty, Component<Skipped>()));
        Assert.Equal((defaults.Color, defaults.Size), (Read(Label(0)).Color, Read(Label(0)).Size));
        Assert.Same(a, Label(0));
        Assert.Equal(0, Skipped.Renders);
        Assert.Equal(resolutions + 2, StyleScope.Resolutions);

        // The same instance resolves nothing and writes nothing (positive control above: a new instance writes).
        var patched = 0;
        Look.PatchWritten = (_, _) => patched++;
        try
        {
            var same = ElementStyles.Empty.Add(Factories.Label("").TextColor(Colors.Red));
            host.Render(WithStyles(same, Component<Skipped>()));
            patched = 0;
            resolutions = StyleScope.Resolutions;
            host.Render(WithStyles(same, Component<Skipped>()));
            Assert.Equal(0, patched);
            Assert.Equal(resolutions, StyleScope.Resolutions);
        }
        finally
        {
            Look.PatchWritten = null;
        }
    }

    [Fact]
    public void ALiteralOverAThemedStyleSetter_Wins_AndASwitchWritesNothingToIt()
    {
        var styles = ElementStyles.Empty.Add(Label("").TextColor(Themed).BackgroundColor(Themed));
        var host = Host(false).Render(WithStyles(styles, Label("own").TextColor(Colors.Green)));
        var label = (MauiLabel)host.RootView!;
        Assert.Equal(Colors.Green, label.TextColor);
        Assert.Equal(Colors.Red, label.BackgroundColor);
        var patched = new List<LookProperty>();
        Look.PatchWritten = (_, property) => patched.Add(property);
        try
        {
            _source.Announce(AppTheme.Dark);
        }
        finally
        {
            Look.PatchWritten = null;
        }

        Assert.Equal(Colors.Green, label.TextColor);
        Assert.DoesNotContain(LookProperties.Text.TextColor, patched);
        // Positive control: the unoverridden themed setter is written.
        Assert.Equal([LookProperties.View.BackgroundColor], patched);
        Assert.Equal(Colors.Blue, label.BackgroundColor);
    }

    [Theory]
    [MemberData(nameof(Registries))]
    public void AThemedStyleSetter_FollowsTheTheme(bool direct)
    {
        var host = Host(direct).Render(WithStyles(ElementStyles.Empty.Add(Label("").TextColor(Themed)), VStack(Label("a"))));
        _source.Announce(AppTheme.Dark);
        Assert.Equal(Colors.Blue, Read(Child(host, 0)).Color);
    }

    [Fact]
    public void ACell_UsesTheListsScope_AStandaloneRoot_None()
    {
        var items = new[] { new Item("a", "A") };
        var styles = ElementStyles.Empty.Add(Label("").TextColor(Colors.Red));
        var host = Host(false).Render(WithStyles(styles, CollectionView(items, i => i.Id, i => Label(i.Title))));
        var view = (CollectionView)host.RootView!;
        var cell = (ContentView)view.ItemTemplate.CreateContent();
        cell.BindingContext = ((System.Collections.IList)view.ItemsSource)[0];
        Assert.Equal(Colors.Red, ((MauiLabel)cell.Content).TextColor);

        // A standalone root starts with no styles (its own WithStyles would provide them).
        var standalone = Host(false).Render(Label("x"));
        Assert.NotEqual(Colors.Red, ((MauiLabel)standalone.RootView!).TextColor);
    }

    [Fact]
    public void ADisabledVariantSettingIsEnabled_IsIgnored_AndReportedOnce()
    {
        var reports = new List<string>();
        LookReports.Observer = (operation, _) => { if (operation == "ElementStyles") reports.Add(operation); };
        var entry = ElementStyles.Empty.Add(Button(""), disabled: Button("").IsEnabled(true).BackgroundColor(Colors.Gray))
            .Entries[typeof(ButtonElement)];
        Assert.Single(reports);
        Assert.DoesNotContain(LookProperties.View.IsEnabled, entry.DisabledSetters);
        Assert.Contains(LookProperties.View.BackgroundColor, entry.DisabledSetters);
    }

    [Fact]
    public void TheXamlGap_IsReportedOncePerTypeAndApp_ForDirectViewsOnly()
    {
        var reports = new List<string>();
        LookReports.Observer = (operation, message) => { if (operation == "XamlStyleGap") reports.Add(message); };
        var app = new Application();
        StyleShields.CurrentApplication = () => app;

        // No style: nothing.
        Host(true).Render(Label("a"));
        Assert.Empty(reports);

        app.Resources.Add(new Style(typeof(MauiLabel)));
        Host(false).Render(Label("controls"));
        Assert.Empty(reports);
        Host(true).Render(Label("direct"));
        Host(true).Render(Label("again"));
        Assert.Contains("implicit Label style", Assert.Single(reports));
    }

    public sealed class ReadsAccent : Component
    {
        public override Element Render() => Label(UseContext(Accent.Color));
    }

    [Theory]
    [MemberData(nameof(Registries))]
    public void ScopesAndContextProviders_Interleaved_EachHostSeesItsNearestOfBoth(bool direct)
    {
        // A node links to its nearest provider or scope and walks past the other kind (one link for both chains).
        var outer = ElementStyles.Empty.Add(Label("").FontSize(11));
        var inner = ElementStyles.Empty.Add(Label("").FontSize(22));
        var host = Host(direct).Render(
            Accent.Color.Provide("outer",
                WithStyles(outer, VStack(
                    Component<ReadsAccent>(),
                    Accent.Color.Provide("inner", VStack(
                        Component<ReadsAccent>(),
                        WithStyles(inner, Component<ReadsAccent>())))))));
        var root = (IList<IView>)host.RootView!;
        var nested = (IList<IView>)root[1];
        static (string? Text, double Size) Of(IView view) => view switch
        {
            MauiLabel l => (l.Text, l.FontSize),
            DirectLabel d => (d.Text, d.Font.Size),
            _ => throw new InvalidOperationException(view.GetType().Name),
        };
        Assert.Equal(("outer", 11.0), Of(root[0]));
        Assert.Equal(("inner", 11.0), Of(nested[0]));
        Assert.Equal(("inner", 22.0), Of(nested[1]));
    }
}
