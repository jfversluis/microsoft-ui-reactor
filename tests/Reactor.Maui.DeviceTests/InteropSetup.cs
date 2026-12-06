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
    }
}

internal sealed class InteropSingleton { public readonly int Id = System.Threading.Interlocked.Increment(ref InteropIds.Next); }
internal sealed class InteropScoped { public readonly int Id = System.Threading.Interlocked.Increment(ref InteropIds.Next); }
internal sealed class InteropTransient { public readonly int Id = System.Threading.Interlocked.Increment(ref InteropIds.Next); }
internal static class InteropIds { public static int Next; }
