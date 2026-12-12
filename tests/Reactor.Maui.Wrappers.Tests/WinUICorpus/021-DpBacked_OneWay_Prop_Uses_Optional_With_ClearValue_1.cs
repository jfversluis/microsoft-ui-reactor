// WinUI corpus 021: the input of WrapperGeneratorTests.DpBacked_OneWay_Prop_Uses_Optional_With_ClearValue-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyProperty { }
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
    public class Styled : Microsoft.UI.Xaml.Controls.Control
    {
        public static readonly Microsoft.UI.Xaml.DependencyProperty CaptionProperty = null!;
        public string Caption { get; set; }   // DP-backed → Optional + ClearValue
        public string Note { get; set; }       // no DP → nullable skip-write
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Styled))]
public partial record StyledElement;
