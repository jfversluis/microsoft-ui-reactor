// WinUI corpus 043: the input of WrapperGeneratorTests.NonScalar_Struct_And_Reference_Props_Are_Nullable_OneWay-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public struct Thickness { }
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Media { public class Brush { } }
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
}
namespace App
{
    public class Fancy : Microsoft.UI.Xaml.Controls.Control
    {
        public Microsoft.UI.Xaml.Thickness Pad { get; set; }      // struct -> nullable one-way
        public Microsoft.UI.Xaml.Media.Brush Fill { get; set; }   // reference -> nullable one-way
        public Microsoft.UI.Xaml.UIElement Child { get; set; }    // UIElement -> element slot, never a value prop
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Fancy))]
public partial record FancyElement;
