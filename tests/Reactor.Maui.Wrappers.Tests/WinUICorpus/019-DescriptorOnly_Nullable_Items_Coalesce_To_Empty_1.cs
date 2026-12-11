// WinUI corpus 019: the input of WrapperGeneratorTests.DescriptorOnly_Nullable_Items_Coalesce_To_Empty-1 (tests/Reactor.Tests), recorded at 777cea4e.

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

#nullable enable
namespace Microsoft.UI.Reactor.Core { public abstract record Element; }
namespace App
{
    public class ListControl : Microsoft.UI.Xaml.Controls.Control
    {
        public System.Collections.Generic.IList<object> Items { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptor(typeof(App.ListControl))]
public partial record ListControlElement(Microsoft.UI.Reactor.Core.Element[]? Items) : Microsoft.UI.Reactor.Core.Element;
[Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptor(typeof(App.ListControl))]
public partial record StrictListElement(Microsoft.UI.Reactor.Core.Element[] Items) : Microsoft.UI.Reactor.Core.Element;
