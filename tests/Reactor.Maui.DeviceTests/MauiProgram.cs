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
        // trap, so the app spins instead of crashing (CI: Flow_Walk's hang, CollectionView_Nested_InnerListsLeaveTheOuterRows's).
        // It is logged first, for run.sh's report. The test host only: on Mac Catalyst it aborts the process at once
        // instead, so the supervisor reports a crash with this exception within seconds, not a hang 150 s later, and the
        // suite goes on at the next fixture. What an app does with such an exception is its own choice.
        MarshalDiagnostics.RecordLayouts();
        // The nested-list fixture's mutants (flake ledger, round 3): REACTOR_RELEASED_HOLD=natives or none.
        Microsoft.UI.Reactor.Maui.Handlers.ReleasedPeersSeams.Mode = Environment.GetEnvironmentVariable("REACTOR_RELEASED_HOLD") switch
        {
            "none" => Microsoft.UI.Reactor.Maui.Handlers.ReleasedHold.None,
            "natives" => Microsoft.UI.Reactor.Maui.Handlers.ReleasedHold.Natives,
            _ => Microsoft.UI.Reactor.Maui.Handlers.ReleasedHold.Full,
        };
        ObjCRuntime.Runtime.MarshalManagedException += static (_, args) =>
        {
            Console.WriteLine("REACTOR-MARSHALED-EXCEPTION " + args.Exception.ToString().ReplaceLineEndings(" | "));
            try
            {
                if (MarshalDiagnostics.Explain(args.Exception) is { } explained) Console.WriteLine("REACTOR-MARSHALED-OBJECT " + explained);
            }
            catch (Exception error)
            {
                Console.WriteLine("REACTOR-MARSHALED-OBJECT unreadable: " + error.Message);
            }
#if MACCATALYST
            if (Environment.GetEnvironmentVariable("REACTOR_MARSHALED_EXCEPTION_TRAP") != "1")
            {
                Console.WriteLine("REACTOR-MARSHALED-EXCEPTION-ABORT");
                args.ExceptionMode = ObjCRuntime.MarshalManagedExceptionMode.Abort;
            }
#endif
        };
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
    // The runner starts once per process (the flake ledger, round 4): an Android CI leg created a second window 164 ms
    // after the first, in the same process, and each window started its own runner (two REACTOR-RUN lines, the TAP
    // interleaved, one runner's fixtures timing out on the window that went away). The window whose 500 ms settle ends
    // first while it is still alive runs them; a window destroyed before then, or created while a runner runs, doesn't.
    // REACTOR_RUNNER_PER_WINDOW=1 restores a runner per window (the mutant).
    private static int s_windows;
    private static int s_runnerWindow;

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var number = Interlocked.Increment(ref s_windows);
        var window = new Window(new ContentPage()) { Title = "Reactor device tests" };
        var created = false;
        var destroyed = false;
        window.Destroying += (_, _) =>
        {
            destroyed = true;
            Console.WriteLine($"REACTOR-WINDOW {number} destroying{(s_runnerWindow == number ? " (the runner's)" : "")}");
        };
        window.Created += (_, _) =>
        {
            if (created) return;
            created = true;
            Console.WriteLine($"REACTOR-WINDOW {number} created");
            // Let the first page finish loading before the fixtures start swapping pages.
            window.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(500), () =>
            {
                if (Environment.GetEnvironmentVariable("REACTOR_RUNNER_PER_WINDOW") != "1")
                {
                    if (destroyed)
                    {
                        Console.WriteLine($"REACTOR-WINDOW {number} went away before the runner started: not started on it");
                        return;
                    }
                    if (Interlocked.CompareExchange(ref s_runnerWindow, number, 0) is var running and not 0)
                    {
                        Console.WriteLine($"REACTOR-WINDOW {number} created while the runner runs on window {running}: not started again");
                        return;
                    }
                }
                _ = Runner.RunAsync(window, Environment.GetEnvironmentVariable("REACTOR_DEVICE_TEST_FILTER"));
            });
        };
        return window;
    }
}
