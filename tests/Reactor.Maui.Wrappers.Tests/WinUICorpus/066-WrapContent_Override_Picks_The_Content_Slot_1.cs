// WinUI corpus 066: the input of WrapperGeneratorTests.WrapContent_Override_Picks_The_Content_Slot-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace App
{
    public class Holder : Microsoft.UI.Xaml.FrameworkElement
    {
        public Microsoft.UI.Xaml.UIElement Body { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Holder))]
[Microsoft.UI.Reactor.Wrappers.WrapContent("Body")]
public partial record HolderElement;
