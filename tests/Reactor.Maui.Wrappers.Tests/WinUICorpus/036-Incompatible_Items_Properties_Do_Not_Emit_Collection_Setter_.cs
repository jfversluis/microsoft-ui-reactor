// WinUI corpus 036: the input of WrapperGeneratorTests.Incompatible_Items_Properties_Do_Not_Emit_Collection_Setter_property___public_global__System.Collections.Generic._ECEB6D5CC08E-2 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
    public delegate void RoutedEventHandler(object sender, object e);
}
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
}
namespace App
{
    public enum FakeMode { A, B }
    public class FakeControl : Microsoft.UI.Xaml.Controls.Control
    {
        public string Header { get; set; }
        public bool IsActive { get; set; }
        public int Count { get; set; }
        public double Ratio { get; set; }
        public FakeMode Mode { get; set; }
        public object Content { get; set; }
        public object CommandParameter { get; set; }
        public bool IsPressed { get; }   // read-only -> skipped
#pragma warning disable CS0067
        public event Microsoft.UI.Xaml.RoutedEventHandler Clicked;
#pragma warning restore CS0067
    }
}

namespace Microsoft.UI.Xaml.Controls
{
    public class ItemCollection : global::System.Collections.Generic.List<object> {}
}
namespace App
{
    public class RestrictedItems : Microsoft.UI.Xaml.Controls.Control
    {
        public global::System.Collections.Generic.IList<object> Items { get; private set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.RestrictedItems))]
public partial record RestrictedItemsElement;
