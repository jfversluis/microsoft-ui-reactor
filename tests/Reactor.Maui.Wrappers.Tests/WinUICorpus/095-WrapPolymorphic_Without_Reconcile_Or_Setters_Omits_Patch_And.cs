// WinUI corpus 095: the input of WrapperGeneratorTests.WrapPolymorphic_Without_Reconcile_Or_Setters_Omits_Patch_And_ApplySetters-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Reactor.Core { public abstract record Element; }
namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Controls
{
    public abstract class HostBase : Microsoft.UI.Xaml.FrameworkElement {}
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptor(typeof(Microsoft.UI.Xaml.Controls.HostBase))]
[Microsoft.UI.Reactor.Wrappers.WrapPolymorphic("Make", EmptySentinel = "Empty")]
public partial record HostElement : Microsoft.UI.Reactor.Core.Element
{
    private static Microsoft.UI.Xaml.Controls.HostBase? Make(HostElement e) => null;
    private static Microsoft.UI.Xaml.UIElement Empty() => null!;
}
