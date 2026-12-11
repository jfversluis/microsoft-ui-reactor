// WinUI corpus 092: the input of WrapperGeneratorTests.WrapPanelChildren_AfterAll_Wires_TwoPass_Hook-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Reactor.Core { public abstract record Element; }
namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Controls
{
    public class UIElementCollection {}
    public class Panel : Microsoft.UI.Xaml.FrameworkElement
    {
        public UIElementCollection Children { get; } = new UIElementCollection();
    }
    public class MyRel : Panel {}
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptor(typeof(Microsoft.UI.Xaml.Controls.MyRel))]
[Microsoft.UI.Reactor.Wrappers.WrapPanelChildren(AfterAll = "ApplyAfterAll")]
public partial record MyRelElement : Microsoft.UI.Reactor.Core.Element
{
    public System.Collections.Generic.IReadOnlyList<Microsoft.UI.Reactor.Core.Element> Children { get; init; }
    public System.Action<Microsoft.UI.Xaml.Controls.MyRel>[] Setters { get; init; } = System.Array.Empty<System.Action<Microsoft.UI.Xaml.Controls.MyRel>>();
    private static void ApplyAfterAll(Microsoft.UI.Xaml.Controls.MyRel p, System.Collections.Generic.IReadOnlyList<(Microsoft.UI.Xaml.UIElement, Microsoft.UI.Reactor.Core.Element)> pairs) {}
}
