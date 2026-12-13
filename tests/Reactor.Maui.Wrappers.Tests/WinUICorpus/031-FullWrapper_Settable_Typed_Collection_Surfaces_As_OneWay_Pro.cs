// WinUI corpus 031: the input of WrapperGeneratorTests.FullWrapper_Settable_Typed_Collection_Surfaces_As_OneWay_Prop-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml { public class DependencyObject {} public class UIElement : DependencyObject {} public class FrameworkElement : UIElement {} }
namespace Microsoft.UI.Xaml.Controls { public class Control : Microsoft.UI.Xaml.FrameworkElement {} }
namespace App
{
    public class Tag {}
    public class Tagged : Microsoft.UI.Xaml.Controls.Control
    {
        public System.Collections.Generic.IEnumerable<Tag> Tags { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Tagged))]
public partial record TaggedElement;
