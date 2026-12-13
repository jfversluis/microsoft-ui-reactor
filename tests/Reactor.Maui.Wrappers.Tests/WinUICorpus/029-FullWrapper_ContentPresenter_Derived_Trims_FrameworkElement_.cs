// WinUI corpus 029: the input of WrapperGeneratorTests.FullWrapper_ContentPresenter_Derived_Trims_FrameworkElement_Plumbing-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement
    {
        public double Width { get; set; }
        public bool AllowDrop { get; set; }
    }
}
namespace Microsoft.UI.Xaml.Controls
{
    public class ContentPresenter : Microsoft.UI.Xaml.FrameworkElement
    {
        public object Content { get; set; }
        public object Background { get; set; }
    }
}
namespace App
{
    public class Constrained : Microsoft.UI.Xaml.Controls.ContentPresenter
    {
        public double ConstraintFactor { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Constrained))]
public partial record ConstrainedElement;
