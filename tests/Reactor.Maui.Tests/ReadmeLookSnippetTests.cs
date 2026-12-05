using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiBorder = Microsoft.Maui.Controls.Border;
using MauiButton = Microsoft.Maui.Controls.Button;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

// The README's look snippets (spec 905 §2), compiled and rendered.
[Collection(nameof(GlobalLookState))]
public sealed class ReadmeLookSnippetTests : IDisposable
{
    private static readonly AppThemeValue<Color> Ink = AppThemeValue.Of(Colors.Black, Colors.White);
    private readonly ThemeSource _source = ThemeSource.ForTests(AppTheme.Light);

    public void Dispose() => ThemeSource.ForTests(AppTheme.Light);

    [Fact]
    public void TheThemeValueSnippets_FollowTheTheme()
    {
        var label = new TestHost(MauiHandlers.CreateRegistry()).Render(Label("Hello").TextColor(Ink)).View<MauiLabel>();
        var border = new TestHost(MauiHandlers.CreateRegistry())
            .Render(Border(Label("x")).Themed(LookProperties.View.Opacity, AppThemeValue.Of(1.0, 0.8))).View<MauiBorder>();
        var title = new TestHost(MauiHandlers.CreateRegistry()).Render(Label("Title").Themed(LookProperties.Text.FontSize, 14, 16)).View<MauiLabel>();
        Assert.Equal(Colors.Black, label.TextColor);
        Assert.Equal(1.0, border.Opacity);
        Assert.Equal(14, title.FontSize);

        _source.Announce(AppTheme.Dark);
        Assert.Equal(Colors.White, label.TextColor);
        Assert.Equal(0.8, border.Opacity);
        Assert.Equal(16, title.FontSize);

        // A literal hides the binding, whichever came first.
        var literal = new TestHost(MauiHandlers.CreateRegistry()).Render(Label("Hello").TextColor(Ink).TextColor(Colors.Red)).View<MauiLabel>();
        Assert.Equal(Colors.Red, literal.TextColor);
    }

    static readonly ElementStyles Styles = ElementStyles.Empty
        .Add(Label("").FontSize(15).TextColor(Ink))
        .Add(Button("").BackgroundColor(Colors.SteelBlue), disabled: Button("").BackgroundColor(Colors.Gray));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheStylesSnippet_StylesBothRenderers_AndItsDisabledVariant(bool direct)
    {
        Element Tree(bool canSave) => WithStyles(Styles, VStack(Label("Settings"), Button("Save", () => { }).IsEnabled(canSave)));

        var host = new TestHost(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry()).Render(Tree(true));
        var children = ((Microsoft.Maui.ILayout)host.RootView!).ToList();
        Assert.Equal(15, ((ITextStyle)children[0]).Font.Size);
        Assert.Equal(Colors.Black, ((ITextStyle)children[0]).TextColor);
        Assert.Equal(Colors.SteelBlue, Background(children[1]));

        host.Render(Tree(false));
        Assert.Equal(Colors.Gray, Background(((Microsoft.Maui.ILayout)host.RootView!)[1]));
    }

    private static Color? Background(IView view) => view switch
    {
        MauiButton button => button.BackgroundColor,
        _ => (view.Background as SolidPaint)?.Color,
    };
}
