using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiGrid = Microsoft.Maui.Controls.Grid;

namespace ShipApp;

/// <summary>
/// The style matrix's representative cases against plain MAUI (spec 905 §2.14 premises 9 and 10): the same app-level
/// implicit and class styles reach Reactor's stock layouts on both registries exactly as they reach the plain XAML
/// views declared beside them, and never reach a bridge.
/// </summary>
public partial class MainPage : ContentPage
{
    private bool _started;

    public MainPage()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (_started) return;
            _started = true;
            try
            {
                await RunAsync();
            }
            catch (Exception error)
            {
                Ship.Error(error);
            }
            Ship.Done();
        };
    }

    // On the direct registry, the layouts are declared as Controls views (`.Set`), the way an app opts a layout into
    // XAML styles; the labels stay direct, so their slots are bridges.
    private static Element Tree(bool direct)
    {
        T Stock<T, TView>(T element) where T : ViewElement where TView : class =>
            direct ? element.Set<T, TView>(static _ => { }) : element;
        return Stock<VStackElement, VerticalStackLayout>(VStack(
                Stock<GridElement, MauiGrid>(Grid("auto", "*", Label("g"))).AutomationId("grid"),
                Stock<GridElement, MauiGrid>(Grid("auto", "*").Padding(2)).AutomationId("padded"),
                Stock<VStackElement, VerticalStackLayout>(VStack(Label("s"))).AutomationId("stack"),
                Grid("auto", "*").StyleClass("accent").AutomationId("accent"),
                Stock<VStackElement, VerticalStackLayout>(VStack(Label("leaf").AutomationId("leaf"))).AutomationId("bridged")))
            .AutomationId("root");
    }

    private async Task RunAsync()
    {
        await Ship.Settle();
        foreach (var (name, direct, host) in new[] { ("controls registry", false, ControlsHost), ("direct registry", true, DirectHost) })
        {
            var root = new ReactorRoot(direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry(), new Ship.DispatcherScheduler(Dispatcher),
                native => host.Content = native as View);
            root.Render(Tree(direct));
            await Ship.Settle();
            var nodes = Ship.Walk((IVisualTreeElement)host.Content!).Select(w => w.Node).ToList();
            var grid = (MauiGrid)Ship.Find(nodes, "grid")!;
            var padded = (MauiGrid)Ship.Find(nodes, "padded")!;
            var stack = (VerticalStackLayout)Ship.Find(nodes, "stack")!;
            var accent = (MauiGrid)Ship.Find(nodes, "accent")!;
            var outer = (VerticalStackLayout)Ship.Find(nodes, "root")!;

            Ship.Check(grid.Padding == PlainGrid.Padding && grid.BackgroundColor.Equals(PlainGrid.BackgroundColor) && PlainGrid.Padding == new Thickness(7),
                $"{name}: an implicit Grid style reaches Reactor's grid as it reaches a XAML grid", $"{grid.Padding} {grid.BackgroundColor?.ToHex()}");
            Ship.Check(stack.Spacing == PlainStack.Spacing && PlainStack.Spacing == 11 && outer.Spacing == 11,
                $"{name}: an implicit VerticalStackLayout style reaches Reactor's stacks", $"{stack.Spacing}, {outer.Spacing}");
            Ship.Check(grid.Margin == PlainGrid.Margin && stack.Margin == PlainStack.Margin && PlainGrid.Margin == Thickness.Zero,
                $"{name}: a Layout style without ApplyToDerivedTypes reaches neither", $"{grid.Margin}, {stack.Margin}");
            Ship.Check(accent.Opacity == PlainAccent.Opacity && PlainAccent.Opacity == 0.5,
                $"{name}: a StyleClass style reaches Reactor's .StyleClass grid", $"{accent.Opacity}");
            Ship.Check(padded.Padding == PlainPadded.Padding && PlainPadded.Padding == new Thickness(2) && padded.BackgroundColor.Equals(PlainPadded.BackgroundColor),
                $"{name}: a declared value beats the implicit style, which still fills the rest", $"{padded.Padding} {padded.BackgroundColor?.ToHex()}");
            var bridges = Ship.Walk((IVisualTreeElement)host.Content!).Where(w => ReactorVisualTree.IsBridge(w.Node)).Select(w => (Layout)w.Node).ToList();
            if (direct)
                // One per direct label in a Controls layout's slot (the grid's, the stack's and the leaf's).
                Ship.Check(bridges.Count == 3 && bridges.All(b => b.Margin == Thickness.Zero && b.Opacity == 1 && b.Padding == Thickness.Zero && b.Handler is null),
                    $"{name}: the leaves' bridges take no app style and have no handler", $"{bridges.Count} bridge(s)");
            else
                Ship.Check(bridges.Count == 0, $"{name}: no bridge", $"{bridges.Count}");
            root.Unmount();
        }

        // Spec 907 RV1/SV: XAML assigned ComponentType, then Props; the view activated at its connection, so the
        // component's first render (its state initializer) already saw the props, and its service came from the window.
        var greeter = Ship.Find(Ship.Walk(Hosted).Select(w => w.Node), "greeter") as ILabel;
        Ship.Check(greeter?.Text == "hello from xaml (first props: from xaml)",
            "xaml: a ReactorView declared in XAML renders its component with the XAML props and a window service", greeter?.Text ?? "no label");
        Hosted.Props = "again";
        await Ship.Settle();
        greeter = Ship.Find(Ship.Walk(Hosted).Select(w => w.Node), "greeter") as ILabel;
        Ship.Check(greeter?.Text == "hello again (first props: from xaml)",
            "xaml: a new Props value re-renders the component with its state kept", greeter?.Text ?? "no label");
    }
}
