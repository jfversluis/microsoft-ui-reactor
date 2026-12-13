using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;

namespace ParityFixture;

// ParityFixture (spec 909 §5.1): the harness's own control app. The same pages, AutomationIds and behaviour in three
// variants; never a parity target, it carries the field-level mutants and the 5-1 premises (§9.6).
public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseReactorDirectViews()
            .ConfigureFonts(fonts => fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"));
        return builder.Build();
    }
}

public sealed class App : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var variant = Variant.Current;
        var title = "Parity Fixture"; // the same in every variant: the window title is in the Windows capture (PA4)
        return variant switch
        {
            FixtureVariant.Xaml => new Window(XamlRoot.Create()) { Title = title },
            FixtureVariant.D8 => new Window(D8Page.Create()) { Title = title },
            FixtureVariant.Direct => new ReactorWindow(Microsoft.UI.Reactor.Maui.Factories.Component<FixtureRoot>(), activationState, DirectHandlers.CreateRegistry()) { Title = title },
            _ => new ReactorWindow(Microsoft.UI.Reactor.Maui.Factories.Component<FixtureRoot>(), activationState, MauiHandlers.CreateRegistry()) { Title = title },
        };
    }
}
