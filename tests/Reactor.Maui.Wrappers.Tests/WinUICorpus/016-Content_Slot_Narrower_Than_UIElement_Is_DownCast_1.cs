// WinUI corpus 016: the input of WrapperGeneratorTests.Content_Slot_Narrower_Than_UIElement_Is_DownCast-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Markup
{
    [global::System.AttributeUsage(global::System.AttributeTargets.Class)]
    public sealed class ContentPropertyAttribute : global::System.Attribute { public string Name { get; set; } = ""; }
}
namespace App
{
    [global::Microsoft.UI.Xaml.Markup.ContentProperty(Name = "Child")]
    public class Transformer : Microsoft.UI.Xaml.FrameworkElement
    {
        public Microsoft.UI.Xaml.FrameworkElement Child { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Transformer))]
public partial record TransformerElement;
