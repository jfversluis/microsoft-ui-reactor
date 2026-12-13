#if REACTOR_INTEROP
using SkiaSharp.Views.Maui.Controls.Hosting;
using Syncfusion.Maui.Toolkit.Hosting;
#endif

namespace Reactor.Maui.DeviceTests;

#if REACTOR_INTEROP
// Spec 907 §2 (4f): the libraries the interop characterization hosts, configured as the ports configure them
// (PointOfSale: UseMauiCommunityToolkit (chained in MauiProgram), UseSkiaSharp, AddMauiBlazorWebView; DeveloperBalance: ConfigureSyncfusionToolkit;
// eShop: UseMauiMaps). Only in a ReactorInterop=true build.
internal static class InteropSetup
{
    public static void Configure(MauiAppBuilder builder)
    {
        builder
            .UseSkiaSharp()
            .ConfigureSyncfusionToolkit()
            .UseMauiMaps();
        builder.Services.AddMauiBlazorWebView();
        // Spec 907 §3.5 (1): what the signature page and its Blazor component share.
        builder.Services.AddSingleton<Fixtures.SignatureService>();
#if WINDOWS
        // Spec 907 §4.7: the toolkit's Toast and Snackbar are Windows App SDK app notifications. This app is unpackaged, and
        // an unpackaged app registers for them itself (Windows App SDK's AppNotificationManager.Register).
        Microsoft.Windows.AppNotifications.AppNotificationManager.Default.Register();
#endif
    }
}
#endif

// S-rows (spec 907 §2): one service per lifetime, registered in every build, to compare what each provider resolves.
internal static class InteropServices
{
    public static void Register(IServiceCollection services)
    {
        services.AddSingleton<InteropSingleton>();
        services.AddScoped<InteropScoped>();
        services.AddTransient<InteropTransient>();
        services.AddScoped<InteropScopedDisposable>();
    }
}

internal sealed class InteropSingleton { public readonly int Id = System.Threading.Interlocked.Increment(ref InteropIds.Next); }
internal sealed class InteropScoped { public readonly int Id = System.Threading.Interlocked.Increment(ref InteropIds.Next); }
internal sealed class InteropTransient { public readonly int Id = System.Threading.Interlocked.Increment(ref InteropIds.Next); }
internal static class InteropIds { public static int Next; }

// S2: a scoped service that records its disposal, so a window scope's end can be ordered against Reactor's teardown.
internal sealed class InteropScopedDisposable : IDisposable
{
    public static readonly List<string> Events = [];
    public readonly int Id = System.Threading.Interlocked.Increment(ref InteropIds.Next);
    public void Dispose() { lock (Events) Events.Add($"scope disposed (#{Id})"); }
}
