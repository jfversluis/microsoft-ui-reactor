#if REACTOR_BENCH_TOOLKIT
using CommunityToolkit.Maui;
#endif
using Microsoft.UI.Reactor.Maui.Direct;

namespace Reactor.Maui.Benchmark;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp() =>
        MauiApp.CreateBuilder()
            .UseMauiApp<App>()
#if REACTOR_BENCH_TOOLKIT
            // Spec 907 §4.5: the interop mode's behaviors leg (ReactorBenchToolkit=true builds only).
            .UseMauiCommunityToolkit()
#endif
            .UseReactorDirectViews()
            .ConfigureFonts(fonts => fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"))
            .Build();
}

public sealed class App : Application
{
    protected override Window CreateWindow(IActivationState? activationState) =>
        new(new BenchmarkPage()) { Title = "Reactor renderer benchmark" };
}
