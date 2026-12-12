// WinUI corpus 039: the input of WrapperGeneratorTests.Interface_Typed_Reference_Prop_Is_Surfaced_But_Collection_Interface_Is_Excluded-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Reactor.Core { public abstract record Element; }
namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
    public interface IFormatter {}
    public class Fmt : Control
    {
        public IFormatter Formatter { get; set; }
        public System.Collections.IEnumerable Bag { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptor(typeof(Microsoft.UI.Xaml.Controls.Fmt))]
public partial record FmtElement : Microsoft.UI.Reactor.Core.Element
{
    public Microsoft.UI.Xaml.Controls.IFormatter? Formatter { get; init; }
    public System.Collections.IEnumerable? Bag { get; init; }
    public System.Action<Microsoft.UI.Xaml.Controls.Fmt>[] Setters { get; init; } = System.Array.Empty<System.Action<Microsoft.UI.Xaml.Controls.Fmt>>();
}
