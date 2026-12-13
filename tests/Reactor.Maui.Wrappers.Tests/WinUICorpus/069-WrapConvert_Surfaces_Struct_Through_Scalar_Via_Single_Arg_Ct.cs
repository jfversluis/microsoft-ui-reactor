// WinUI corpus 069: the input of WrapperGeneratorTests.WrapConvert_Surfaces_Struct_Through_Scalar_Via_Single_Arg_Ctor-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
    public struct FakeCorner { public FakeCorner(double uniform) {} public FakeCorner(double a, double b, double c, double d) {} }
    public class CornerCtl : Control
    {
        public FakeCorner Corner { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(Microsoft.UI.Xaml.Controls.CornerCtl))]
[Microsoft.UI.Reactor.Wrappers.WrapConvert("Corner")]
public partial record CornerElement;
