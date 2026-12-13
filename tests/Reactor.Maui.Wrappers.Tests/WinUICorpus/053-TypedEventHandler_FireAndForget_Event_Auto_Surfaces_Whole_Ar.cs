// WinUI corpus 053: the input of WrapperGeneratorTests.TypedEventHandler_FireAndForget_Event_Auto_Surfaces_Whole_Args-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Windows.Foundation { public delegate void TypedEventHandler<TSender, TResult>(TSender sender, TResult args); }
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
    public sealed class TabsArgs { }
    public class Tabs : Microsoft.UI.Xaml.Controls.Control
    {
#pragma warning disable CS0067
        public event Windows.Foundation.TypedEventHandler<Tabs, App.TabsArgs> TabClosed;
#pragma warning restore CS0067
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Tabs))]
public partial record TabsElement;
