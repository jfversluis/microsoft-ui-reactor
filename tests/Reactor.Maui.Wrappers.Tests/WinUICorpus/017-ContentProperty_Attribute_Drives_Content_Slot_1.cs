// WinUI corpus 017: the input of WrapperGeneratorTests.ContentProperty_Attribute_Drives_Content_Slot-1 (tests/Reactor.Tests), recorded at 777cea4e.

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
    public class Frame : Microsoft.UI.Xaml.FrameworkElement
    {
        public Microsoft.UI.Xaml.UIElement Child { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Frame))]
public partial record FrameElement;
