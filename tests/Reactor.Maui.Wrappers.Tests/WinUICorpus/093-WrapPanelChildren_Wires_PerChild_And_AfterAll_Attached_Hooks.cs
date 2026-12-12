// WinUI corpus 093: the input of WrapperGeneratorTests.WrapPanelChildren_Wires_PerChild_And_AfterAll_Attached_Hooks-1 (tests/Reactor.Tests), recorded at 777cea4e.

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
    public class MyGrid : Panel {}
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptor(typeof(Microsoft.UI.Xaml.Controls.MyGrid))]
[Microsoft.UI.Reactor.Wrappers.WrapPanelChildren(PerChild = "ApplyAttached")]
public partial record MyGridElement : Microsoft.UI.Reactor.Core.Element
{
    public System.Collections.Generic.IReadOnlyList<Microsoft.UI.Reactor.Core.Element> Children { get; init; }
    public System.Action<Microsoft.UI.Xaml.Controls.MyGrid>[] Setters { get; init; } = System.Array.Empty<System.Action<Microsoft.UI.Xaml.Controls.MyGrid>>();
    private static void ApplyAttached(Microsoft.UI.Xaml.Controls.MyGrid p, Microsoft.UI.Xaml.UIElement ui, Microsoft.UI.Reactor.Core.Element el) {}
}
