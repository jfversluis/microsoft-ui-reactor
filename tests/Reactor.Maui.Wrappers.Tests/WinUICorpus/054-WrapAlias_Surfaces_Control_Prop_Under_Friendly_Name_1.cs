// WinUI corpus 054: the input of WrapperGeneratorTests.WrapAlias_Surfaces_Control_Prop_Under_Friendly_Name-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
}
namespace App
{
    public class Range : Microsoft.UI.Xaml.Controls.Control
    {
        public double Minimum { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Range))]
[Microsoft.UI.Reactor.Wrappers.WrapAlias("Min", "Minimum")]
public partial record RangeElement;
