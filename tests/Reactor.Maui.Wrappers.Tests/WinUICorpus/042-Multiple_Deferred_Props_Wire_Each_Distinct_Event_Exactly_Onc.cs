// WinUI corpus 042: the input of WrapperGeneratorTests.Multiple_Deferred_Props_Wire_Each_Distinct_Event_Exactly_Once-1 (tests/Reactor.Tests), recorded at 777cea4e.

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

namespace App
{
    public class MultiEventControl : FakeControl
    {
        public event System.EventHandler<System.EventArgs> Released;
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.MultiEventControl))]
[Microsoft.UI.Reactor.Wrappers.WrapControlled("Count", Events = new[] { "Clicked", "Released" }, Deferred = true)]
[Microsoft.UI.Reactor.Wrappers.WrapControlled("Ratio", ChangedEvent = "Clicked", Deferred = true)]
public partial record MultiEventElement;
