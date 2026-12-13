// WinUI corpus 050: the input of WrapperGeneratorTests.Panel_Children_Emit_Panel_Strategy_And_Children_Slot-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Controls
{
    public class UIElementCollection {}
    public class Panel : Microsoft.UI.Xaml.FrameworkElement
    {
        public UIElementCollection Children { get; } = new UIElementCollection();
    }
    public class MyStack : Panel
    {
        public double Spacing { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(Microsoft.UI.Xaml.Controls.MyStack))]
public partial record MyStackElement;
