using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// Spec 071 §2.14 premise 6 (ii): a projection makes at most one element copy per styled or themed host per render,
/// none for a host nothing applies to, and none when nothing that decides it changed.
/// </summary>
[Collection(nameof(GlobalLookState))]
public sealed class ProjectionCopyTests : IDisposable
{
    private const int Rows = 40;
    private static readonly AppThemeValue<Color> Themed = AppThemeValue.Of(Colors.Black, Colors.White);
    private readonly ThemeSource _source = ThemeSource.ForTests(AppTheme.Light);

    public void Dispose() => ThemeSource.ForTests(AppTheme.Light);

    public static TheoryData<bool> Registries => new() { false, true };

    private static TestHost Host(bool direct) => new(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry());

    // Every style value a host can take: element fields, a modifier, a themed value and a Disabled variant.
    private static readonly ElementStyles Styles = ElementStyles.Empty.Add(
        Label("").FontSize(14).TextColor(Themed).BackgroundColor(Themed).Opacity(0.9),
        disabled: Label("").TextColor(Colors.Gray).Opacity(0.5));

    private static Element Tree(int version, bool styled) =>
        WithStyles(styled ? Styles : ElementStyles.Empty, VStack([.. Enumerable.Range(0, Rows).Select(i => Label($"{i} v{version}").WithKey(i.ToString()))]));

    private static int Copies(Action action)
    {
        var before = Look.ElementCopies;
        action();
        return Look.ElementCopies - before;
    }

    [Theory]
    [MemberData(nameof(Registries))]
    public void AStyledThemedHost_IsCopiedAtMostOncePerRender_AnUnstyledOneNever(bool direct)
    {
        var host = Host(direct);
        // Mount: on the direct registry the eligibility check examines four states (both themes, normal and Disabled) on
        // the same copy the projection then finishes.
        Assert.Equal(Rows, Copies(() => host.Render(Tree(0, styled: true))));
        Assert.Equal(Rows, Copies(() => host.Render(Tree(1, styled: true))));
        Assert.Equal(Rows, Copies(() => _source.Announce(AppTheme.Dark)));

        var plain = Host(direct);
        Assert.Equal(0, Copies(() => plain.Render(Tree(0, styled: false))));
        Assert.Equal(0, Copies(() => plain.Render(Tree(1, styled: false))));
    }

    [Theory]
    [MemberData(nameof(Registries))]
    public void AnUnchangedProjection_IsReused_WithNoCopy(bool direct)
    {
        var host = Host(direct);
        host.Render(Tree(0, styled: true));
        // An announcement of the theme already applied: the pass runs, and every projection is reused.
        var passes = host.Root.ThemePassCount;
        Assert.Equal(0, Copies(() => _source.Announce(AppTheme.Light)));
        Assert.Equal(passes + 1, host.Root.ThemePassCount);
        // Positive control: a theme that changes values copies each host once.
        Assert.Equal(Rows, Copies(() => _source.Announce(AppTheme.Dark)));
    }

    [Fact]
    public void ModifierCopies_AreAtMostOnePerHost_Too()
    {
        var before = Look.ModifierCopies;
        Host(true).Render(Tree(0, styled: true));
        Assert.Equal(Rows, Look.ModifierCopies - before);
    }

    // Beyond the copy, a projection allocates nothing: style literals and theme values of value types (a font size, an
    // opacity) are boxed once, when the entry or the element is made, not per render.
    [Fact]
    public void CollectingAStyledThemedHostsValues_AllocatesNothing()
    {
        var opacity = AppThemeValue.Of(1.0, 0.5);
        var entry = new StyleEntry(typeof(LabelElement),
            Label("").FontSize(14).Themed(LookProperties.View.Opacity, opacity),
            Label("").CharacterSpacing(2).Themed(LookProperties.Text.FontSize, AppThemeValue.Of(10.0, 12.0)));
        var declared = Label("x").Themed(LookProperties.Text.CharacterSpacing, AppThemeValue.Of(1.0, 3.0));
        var into = new List<(LookProperty Property, object? Value)>();
        Look.Collect(declared, entry, true, AppTheme.Dark, into);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            Look.Collect(declared, entry, true, AppTheme.Dark, into);
            Look.Collect(declared, entry, false, AppTheme.Light, into);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Positive control: the values arrive (five in the disabled pass: the binding, two style values, two variant values).
        Look.Collect(declared, entry, true, AppTheme.Dark, into);
        Assert.Equal(5, into.Count);
        Assert.Contains(into, a => ReferenceEquals(a.Property, LookProperties.View.Opacity) && Equals(a.Value, 0.5));
        Assert.Equal(0, allocated);
    }
}
