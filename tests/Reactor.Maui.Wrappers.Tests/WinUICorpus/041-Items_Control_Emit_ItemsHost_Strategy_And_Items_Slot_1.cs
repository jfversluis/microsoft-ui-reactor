// WinUI corpus 041: the input of WrapperGeneratorTests.Items_Control_Emit_ItemsHost_Strategy_And_Items_Slot-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
    public class ItemCollection : global::System.Collections.Generic.List<object> {}
    public class ItemsControl : Control
    {
        public ItemCollection Items { get; } = new ItemCollection();
    }
    public class MyList : ItemsControl
    {
        public int MaxRows { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(Microsoft.UI.Xaml.Controls.MyList))]
public partial record MyListElement;
