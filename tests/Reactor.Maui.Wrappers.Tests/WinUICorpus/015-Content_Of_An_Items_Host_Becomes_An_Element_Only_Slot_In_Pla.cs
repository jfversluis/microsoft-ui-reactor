// WinUI corpus 015: the input of WrapperGeneratorTests.Content_Of_An_Items_Host_Becomes_An_Element_Only_Slot_In_Place-1 (tests/Reactor.Tests), recorded at 777cea4e.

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

namespace Microsoft.UI.Xaml { public class DependencyProperty {} }
namespace App
{
    public class Expanderish : Microsoft.UI.Xaml.Controls.Control
    {
        public static readonly Microsoft.UI.Xaml.DependencyProperty ContentProperty = null!;
        public object Content { get; set; }
        public bool IsOpen { get; set; }
        public System.Collections.Generic.IList<object> Items { get; } = new System.Collections.Generic.List<object>();
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Expanderish))]
public partial record ExpanderishElement;
