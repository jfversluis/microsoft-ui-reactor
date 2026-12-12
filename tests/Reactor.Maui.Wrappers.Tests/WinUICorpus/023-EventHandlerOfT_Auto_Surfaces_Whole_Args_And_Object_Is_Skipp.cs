// WinUI corpus 023: the input of WrapperGeneratorTests.EventHandlerOfT_Auto_Surfaces_Whole_Args_And_Object_Is_Skipped-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
}
namespace App
{
    public sealed class OpenedArgs { }
    public class Combo : Microsoft.UI.Xaml.Controls.Control
    {
#pragma warning disable CS0067
        public event System.EventHandler<App.OpenedArgs> Opened;
        public event System.EventHandler<object> Pinged;
#pragma warning restore CS0067
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Combo))]
public partial record ComboElement;
