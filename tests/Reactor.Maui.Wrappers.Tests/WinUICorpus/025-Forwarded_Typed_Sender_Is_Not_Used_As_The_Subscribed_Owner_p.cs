// WinUI corpus 025: the input of WrapperGeneratorTests.Forwarded_Typed_Sender_Is_Not_Used_As_The_Subscribed_Owner_path___Combined__-1 (tests/Reactor.Tests), recorded at 777cea4e.
namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Controls { public class Control : Microsoft.UI.Xaml.FrameworkElement {} }
namespace Windows.Foundation { public delegate void TypedEventHandler<S, A>(S sender, A args); }
namespace App
{
    public sealed class Inner : Microsoft.UI.Xaml.Controls.Control {}
    public sealed class Outer : Microsoft.UI.Xaml.Controls.Control
    {
        public int Count { get; set; }
        public double Ratio { get; set; }
        public event Windows.Foundation.TypedEventHandler<Inner, System.EventArgs> Changed;
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Outer))][Microsoft.UI.Reactor.Wrappers.WrapControlled("Count", ChangedEvent = "Changed")]
[Microsoft.UI.Reactor.Wrappers.WrapControlled("Ratio", ChangedEvent = "Changed")]
public partial record OuterElement;