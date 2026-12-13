// WinUI corpus 018: the input of WrapperGeneratorTests.DescriptorOnly_Mode_Emits_Descriptor_And_Registration_Without_Props_Or_Factory-1 (tests/Reactor.Tests), recorded at 777cea4e.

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

namespace Microsoft.UI.Reactor.Core { public abstract record Element; }
[Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptor(typeof(App.FakeControl))]
public partial record FakeControlElement : Microsoft.UI.Reactor.Core.Element
{
    public string? Header { get; init; }
    public Microsoft.UI.Reactor.Core.Element? Content { get; init; }
    public System.Action? OnClicked { get; init; }
    public System.Action<App.FakeControl>[] Setters { get; init; } = System.Array.Empty<System.Action<App.FakeControl>>();
}
