// WinUI corpus 020: the input of WrapperGeneratorTests.DescriptorOnly_OneWay_Prop_With_Control_ChangedEvent_But_No_Callback_Is_Demoted_Not_Dropped-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Reactor.Core { public abstract record Element; }
namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
    public delegate void RangeChanged(object sender, object e);
}
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
    public class Bar : Control
    {
        public double Value { get; set; }
#pragma warning disable CS0067
        public event Microsoft.UI.Xaml.RangeChanged ValueChanged;
#pragma warning restore CS0067
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptor(typeof(Microsoft.UI.Xaml.Controls.Bar))]
public partial record BarElement : Microsoft.UI.Reactor.Core.Element
{
    public double? Value { get; init; }
    public System.Action<Microsoft.UI.Xaml.Controls.Bar>[] Setters { get; init; } = System.Array.Empty<System.Action<Microsoft.UI.Xaml.Controls.Bar>>();
}
