// WinUI corpus 032: the input of WrapperGeneratorTests.FullWrapper_Skips_Element_Base_Modifier_Props-1 (tests/Reactor.Tests), recorded at 777cea4e.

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
    public class Gadget : Microsoft.UI.Xaml.Controls.Control
    {
        public double Padding { get; set; }   // collides with Element.Padding modifier
        public string Label { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Gadget))]
public partial record GadgetElement;
