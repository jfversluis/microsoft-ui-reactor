// WinUI corpus 070: the input of WrapperGeneratorTests.WrapDecorator_Emits_Monomorphic_Lifecycle_Handler_With_Create_Update_Unmount_And_Registration-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Reactor.Core { public abstract record Element; }
namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Controls
{
    public class Frame : Microsoft.UI.Xaml.FrameworkElement {}
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptor(typeof(Microsoft.UI.Xaml.Controls.Frame))]
[Microsoft.UI.Reactor.Wrappers.WrapDecorator("Make", OnUpdate = "Patch", OnUnmount = "Teardown")]
public partial record PageElement : Microsoft.UI.Reactor.Core.Element
{
    private static Microsoft.UI.Xaml.Controls.Frame Make(PageElement e) => new Microsoft.UI.Xaml.Controls.Frame();
    private static void Patch(PageElement o, PageElement n, Microsoft.UI.Xaml.Controls.Frame c) {}
    private static void Teardown(Microsoft.UI.Xaml.Controls.Frame c) {}
}
