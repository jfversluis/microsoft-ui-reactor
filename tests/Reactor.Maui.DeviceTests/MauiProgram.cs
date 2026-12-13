using Microsoft.Extensions.Logging;
#if REACTOR_INTEROP
using CommunityToolkit.Maui;
#endif
using Microsoft.UI.Reactor.Maui.Direct;

namespace Reactor.Maui.DeviceTests;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder()
            .UseMauiApp<App>()
#if REACTOR_INTEROP
            // Spec 907 §2: CommunityToolkit's analyzer (MCT001) wants this chained to UseMauiApp. On Windows the toolkit's Toast
            // and Snackbar are opt-in (spec 907 §4.7: without it Make/Show throw InvalidOperationException there).
            .UseMauiCommunityToolkit(static options => options.SetShouldEnableSnackbarOnWindows(true))
#endif
            .UseReactorDirectViews()
            // Spec 906 §7 revision 2: the characterizations' registered prototypes (test-only).
            .UseCharacterizationProbes()
            // Spec 905 (4d-1): registered fonts, with the aliases the look fixtures use.
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });
        InteropServices.Register(builder.Services);
#if REACTOR_INTEROP
        // Spec 907 §2 (4f): the interop characterization's libraries, as the ports configure them.
        InteropSetup.Configure(builder);
#endif
        // What MAUI logs (a missing font, a binding failure), for the characterizations.
        builder.Logging.AddProvider(CapturedLogs.Instance);
        builder.Logging.AddFilter<CapturedLogs>(null, LogLevel.Debug);
        return builder.Build();
    }
}

/// <summary>Runs the device fixtures once the window is up, then exits with the result.</summary>
public sealed class App : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new ContentPage()) { Title = "Reactor device tests" };
        var started = false;
        window.Created += (_, _) =>
        {
            if (started) return;
            started = true;
            // Let the first page finish loading before the fixtures start swapping pages.
            window.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(500),
                () => _ = Runner.RunAsync(window, Environment.GetEnvironmentVariable("REACTOR_DEVICE_TEST_FILTER")));
        };
        return window;
    }
}
