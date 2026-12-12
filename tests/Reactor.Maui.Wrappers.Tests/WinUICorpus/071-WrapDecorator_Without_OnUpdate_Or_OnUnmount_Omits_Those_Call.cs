// WinUI corpus 071: the input of WrapperGeneratorTests.WrapDecorator_Without_OnUpdate_Or_OnUnmount_Omits_Those_Calls-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Reactor.Core { public abstract record Element; }
namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptor(typeof(Microsoft.UI.Xaml.FrameworkElement))]
[Microsoft.UI.Reactor.Wrappers.WrapDecorator("Make")]
public partial record HostElement : Microsoft.UI.Reactor.Core.Element
{
    private static Microsoft.UI.Xaml.FrameworkElement Make(HostElement e) => null!;
}
