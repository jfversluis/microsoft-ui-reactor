using Microsoft.UI.Reactor.Parity.Port;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Calculator;

// App.xaml(.cs): the window shows MainPage, with no title (the original sets none), on the registry the build chose
// (direct; spec 910 PC8).
public sealed class App : Application
{
    protected override Window CreateWindow(IActivationState activationState) =>
        new ReactorWindow(Component<MainPage>(), activationState, ParityPort.CreateRegistry());
}
