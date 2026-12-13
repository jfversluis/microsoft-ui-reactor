// WinUI corpus 001: the input of WrapperGeneratorTests.Aliasing_The_Content_Prop_Surfaces_It_As_A_Value-1 (tests/Reactor.Tests), recorded at 777cea4e.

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
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
}
namespace App
{
    [global::Microsoft.UI.Xaml.Markup.ContentProperty(Name = "Content")]
    public class Chk : Microsoft.UI.Xaml.Controls.Control
    {
        public object Content { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Chk))]
[Microsoft.UI.Reactor.Wrappers.WrapAlias("Label", "Content")]
public partial record ChkElement;
