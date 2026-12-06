using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiGrid = Microsoft.Maui.Controls.Grid;
using MauiStack = Microsoft.Maui.Controls.VerticalStackLayout;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 905 §2.4 and §2.12: the layout spacings' presence bits.</summary>
[Collection(nameof(GlobalLookState))]
public sealed class SpacingTests
{
    public static TheoryData<bool, string> Cases => new()
    {
        { false, "VStack" }, { true, "VStack" }, { false, "HStack" }, { true, "HStack" },
        { false, "Row" }, { true, "Row" }, { false, "Column" }, { true, "Column" },
    };

    // One spacing kind: its element (unset or present) and its style entry; its native read.
    private sealed record Kind(Func<double?, ViewElement> Element, Func<double, ElementStyles> Style, Func<object, double> Read);

    private static Kind KindOf(string name) => name switch
    {
        "VStack" => new(s => s is { } v ? VStack(v, Label("a")) : VStack(Label("a")),
            s => ElementStyles.Empty.Add(VStack() with { Spacing = s }),
            v => v is MauiStack m ? m.Spacing : ((DirectStackLayout)v).Spacing),
        "HStack" => new(s => s is { } v ? HStack(v, Label("a")) : HStack(Label("a")),
            s => ElementStyles.Empty.Add(HStack() with { Spacing = s }),
            v => v is HorizontalStackLayout m ? m.Spacing : ((DirectStackLayout)v).Spacing),
        "Row" => new(s => s is { } v ? Grid("*", "*", Label("a")) with { RowSpacing = v } : Grid("*", "*", Label("a")),
            s => ElementStyles.Empty.Add(Grid("", "") with { RowSpacing = s }),
            v => v is MauiGrid m ? m.RowSpacing : ((DirectGrid)v).RowSpacing),
        _ => new(s => s is { } v ? Grid("*", "*", Label("a")) with { ColumnSpacing = v } : Grid("*", "*", Label("a")),
            s => ElementStyles.Empty.Add(Grid("", "") with { ColumnSpacing = s }),
            v => v is MauiGrid m ? m.ColumnSpacing : ((DirectGrid)v).ColumnSpacing),
    };

    private static (TestHost Host, Func<double> Read) Mount(bool direct, Kind kind, ElementStyles styles, double? spacing)
    {
        var host = new TestHost(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry());
        host.Render(WithStyles(styles, VStack(kind.Element(spacing))));
        return (host, () => kind.Read(((IList<IView>)host.RootView!)[0]));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void AStyleFillsOnlyAnUnsetSpacing(bool direct, string name)
    {
        var kind = KindOf(name);
        var eight = kind.Style(8);
        var (host, read) = Mount(direct, kind, eight, null);
        Assert.Equal(8, read());

        // Under the unchanged style: explicit 0 → unset → explicit 0 writes 0, 8, 0.
        void Render(double? spacing, ElementStyles styles) => host.Render(WithStyles(styles, VStack(kind.Element(spacing))));
        Render(0, eight);
        Assert.Equal(0, read());
        Render(null, eight);
        Assert.Equal(8, read());
        Render(0, eight);
        Assert.Equal(0, read());

        // Removing the style entry returns an unset spacing to MAUI's default.
        Render(null, eight);
        Render(null, ElementStyles.Empty);
        Assert.Equal(0, read());

        // Explicit 8 → unset under no style: back to 0.
        Render(8, ElementStyles.Empty);
        Assert.Equal(8, read());
        Render(null, ElementStyles.Empty);
        Assert.Equal(0, read());
    }

    [Fact]
    public void Presence_IsSetByInit_CopiedByWith_ComparedByEquality_AndResetOnlyByTheDescriptorsClear()
    {
        var unset = VStack(Label("a"));
        var zero = unset with { Spacing = 0 };
        Assert.False(unset.HasSpacing);
        Assert.True(zero.HasSpacing);
        Assert.NotEqual<Element>(unset, zero);
        Assert.True((zero with { Padding = new Thickness(1) }).HasSpacing);
        Assert.True(VStack(0, Label("a")).HasSpacing);

        var cleared = (VStackElement)LookProperties.VStack.Spacing.Set(zero, null);
        Assert.False(cleared.HasSpacing);
        Assert.False(LookProperties.VStack.Spacing.IsSet(cleared));
        Assert.True(LookProperties.VStack.Spacing.IsSet(zero));
        Assert.False(((GridElement)LookProperties.Grid.RowSpacing.Set(Grid("", "") with { RowSpacing = 0 }, null)).HasRowSpacing);
        Assert.True((Grid("", "") with { ColumnSpacing = 0 }).HasColumnSpacing);
    }

    [Fact]
    public void AnUnsetSpacing_ShowsTheAppsXamlStyle_OnTheControlsRegistry()
    {
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(VStack(VStack(Label("a"))));
        var inner = (MauiStack)((MauiStack)host.RootView!)[0];
        inner.Style = new Style(typeof(MauiStack)) { Setters = { new Setter { Property = StackBase.SpacingProperty, Value = 12.0 } } };
        host.Render(VStack(VStack(Label("b"))));
        Assert.Equal(12, inner.Spacing);
        // Positive control: a declared spacing wins.
        host.Render(VStack(VStack(3, Label("b"))));
        Assert.Equal(3, inner.Spacing);
    }
}
