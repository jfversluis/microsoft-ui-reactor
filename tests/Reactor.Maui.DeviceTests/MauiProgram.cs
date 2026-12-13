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
#if IOS || MACCATALYST
        // A managed exception that unwinds into Objective-C (a layout callback during Core Animation's commit, say) becomes
        // an NSException; on Mac Catalyst AppKit's handler for it traps, and the runtime's exception handling resumes the
        // trap, so the app spins instead of crashing (CI: Flow_Walk's hang). It is logged first, for run.sh's hang report.
        ObjCRuntime.Runtime.MarshalManagedException += static (_, args) =>
            Console.WriteLine("REACTOR-MARSHALED-EXCEPTION " + args.Exception.ToString().ReplaceLineEndings(" | "));
#endif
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
