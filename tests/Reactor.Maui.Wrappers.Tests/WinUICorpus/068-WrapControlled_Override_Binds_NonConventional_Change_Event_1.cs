// WinUI corpus 068: the input of WrapperGeneratorTests.WrapControlled_Override_Binds_NonConventional_Change_Event-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
    public class RoutedEventArgs {}
    public delegate void RoutedEventHandler(object sender, RoutedEventArgs e);
}
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
}
namespace App
{
    public class Toggle : Microsoft.UI.Xaml.Controls.Control
    {
        public bool IsOn { get; set; }
#pragma warning disable CS0067
        public event Microsoft.UI.Xaml.RoutedEventHandler Toggled;
#pragma warning restore CS0067
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Toggle))]
[Microsoft.UI.Reactor.Wrappers.WrapControlled("IsOn", ChangedEvent = "Toggled")]
public partial record ToggleElement;
