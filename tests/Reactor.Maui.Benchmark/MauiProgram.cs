using Microsoft.UI.Reactor.Maui.Direct;

namespace Reactor.Maui.Benchmark;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp() =>
        MauiApp.CreateBuilder()
            .UseMauiApp<App>()
            .UseReactorDirectViews()
            .ConfigureFonts(fonts => fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"))
            .Build();
}

public sealed class App : Application
{
    protected override Window CreateWindow(IActivationState? activationState) =>
        new(new BenchmarkPage()) { Title = "Reactor renderer benchmark" };
}
