using Microsoft.UI.Reactor.Parity;
using static Microsoft.UI.Reactor.Parity.Expectations;

namespace WeatherTwentyOne.Flows;

// WeatherTwentyOne's flows (spec 909 §5.1, PC2): Home, Favorites and Settings; the Map tab's WebView is excluded (network).
// Phone idioms navigate by the Shell tab bar, by title (Android's bottom navigation doesn't carry the Tab's
// AutomationId), desktop by the locked flyout (its Settings entry is the footer).
public static class WeatherFlows
{
    // Each navigation names its destination page: the step fails unless that page becomes the current one (PF2, S2).
    static FlowBuilder Go(FlowBuilder f, string tab) => f
        .On(Idiom.Phone, p => p.Tab(char.ToUpperInvariant(tab[0]) + tab[1..]).WaitForPage($"w21_page_{tab}"))
        .On(Idiom.Desktop, d => tab == "settings"
            ? d.Tap("w21_settings_footer").WaitForPage("w21_page_settings")
            : d.Flyout(Array.IndexOf(FlyoutOrder, tab), $"w21_fly_{tab}", $"w21_page_{tab}"));

    static readonly string[] FlyoutOrder = ["home", "favorites", "map"];

    // A checkpoint follows each navigation before any page-specific wait; a navigation mutant (NC-nav-tab) fails the
    // navigating step, whose next checkpoint is then captured as it stands (PF3), so the navigation oracle still sees it.
    [Flow("home")]
    public static void Home(FlowBuilder f) => f
        .Launch()
        .WaitForPage()
        .Checkpoint("launched")
        .WaitFor("w21_current_temp")
        .Expect("w21_current_temp", Text("52℉"))
        .Checkpoint("home");

    [Flow("favorites")]
    public static void Favorites(FlowBuilder f) => Go(f.Launch().WaitFor("w21_current_temp"), "favorites")
        .Checkpoint("favorites")
        .WaitFor("w21_search")
        .Checkpoint("search");

    [Flow("settings")]
    public static void Settings(FlowBuilder f) => Go(f.Launch().WaitFor("w21_current_temp"), "settings")
        .WaitFor("w21_units_metric")
        .Checkpoint("settings")
        .Tap("w21_units_metric")
        .Checkpoint("metric")
        .Tap("w21_theme_dark")
        .Checkpoint("dark")
        .Tap("w21_theme_default")
        .Checkpoint("default-theme");
}
