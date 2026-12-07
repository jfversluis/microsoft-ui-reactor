using Microsoft.Extensions.DependencyInjection;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace ShipApp;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.Services.AddSingleton<ShipGreeting>();
        return builder
            .UseMauiApp<App>()
            .UseReactorDirectViews()
            .Build();
    }
}

/// <summary>A singleton the XAML-hosted component reads with <c>UseService</c>.</summary>
public sealed class ShipGreeting
{
    public string Text => "hello";
}

/// <summary>The component <c>MainPage.xaml</c>'s <c>ReactorView</c> names; its props come from XAML.</summary>
public sealed class Greeter : Component<string>
{
    public override Element Render()
    {
        var (firstProps, _) = UseState(Props);
        return Label($"{UseService<ShipGreeting>().Text} {Props} (first props: {firstProps})").AutomationId("greeter");
    }
}
