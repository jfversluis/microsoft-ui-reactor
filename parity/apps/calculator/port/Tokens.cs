using Microsoft.UI.Reactor.Maui;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Calculator;

// Spec 910 PC6: Resources/Styles.xaml's keys the port names, by the original's names, and the implicit styles of the
// types MainPage instantiates (Button, Label, BoxView; Page's is on the page itself). The token parity test checks them.
static class Tokens
{
    public static readonly Color Primary = Color.FromArgb("#512BD4");
    public static readonly Color Light = Color.FromArgb("#b9aaee");
    public static readonly Color Dark = Color.FromArgb("#2B0B98");
    public static readonly Color White = Colors.White;
    public static readonly Color Black = Colors.Black;
    public static readonly Color LightGray = Color.FromArgb("#E5E5E1");
    public static readonly Color DarkGray = Color.FromArgb("#505050");

    public static readonly ElementStyles Styles = ElementStyles.Empty
        .Add(Button("")
                .TextColor(Light)
                .BackgroundColor(Colors.Transparent)
                .FontFamily("OpenSansRegular")
                .FontSize(32) with { CornerRadius = 0, Padding = new Thickness(0) },
            disabled: Button("")
                .TextColor(AppThemeValue.Of(DarkGray, LightGray))
                .BackgroundColor(AppThemeValue.Of(LightGray, DarkGray)))
        .Add(Label("")
            .TextColor(AppThemeValue.Of(Black, White))
            .FontFamily("OpenSansRegular")
            .FontSize(14))
        .Add(BoxView().Themed(LookProperties.BoxView.Color, DarkGray, LightGray));
}
