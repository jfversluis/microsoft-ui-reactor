// WinUI corpus 049: the input of WrapperGeneratorTests.Paired_Value_And_ValueChanged_Emit_Controlled_Optional_Prop-1 (tests/Reactor.Tests), recorded at 777cea4e.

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
namespace Windows.Foundation
{
    public delegate void TypedEventHandler<TSender, TResult>(TSender sender, TResult args);
}
namespace App
{
    public class Rating : Microsoft.UI.Xaml.Controls.Control
    {
        public double Value { get; set; }
#pragma warning disable CS0067
        public event Windows.Foundation.TypedEventHandler<Rating, object> ValueChanged;
#pragma warning restore CS0067
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Rating))]
public partial record RatingElement;
