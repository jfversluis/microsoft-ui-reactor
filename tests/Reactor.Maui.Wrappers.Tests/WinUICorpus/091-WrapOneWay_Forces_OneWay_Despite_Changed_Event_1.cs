// WinUI corpus 091: the input of WrapperGeneratorTests.WrapOneWay_Forces_OneWay_Despite_Changed_Event-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
    public delegate void RoutedEventHandler(object sender, object e);
}
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
}
namespace App
{
    public class Gauge : Microsoft.UI.Xaml.Controls.Control
    {
        public double Value { get; set; }
#pragma warning disable CS0067
        public event Microsoft.UI.Xaml.RoutedEventHandler ValueChanged;
#pragma warning restore CS0067
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Gauge), Exclude = new[] { "ValueChanged" })]
[Microsoft.UI.Reactor.Wrappers.WrapOneWay("Value")]
public partial record GaugeElement;
