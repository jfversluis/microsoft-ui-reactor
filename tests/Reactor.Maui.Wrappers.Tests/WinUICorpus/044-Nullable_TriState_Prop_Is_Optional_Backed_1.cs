// WinUI corpus 044: the input of WrapperGeneratorTests.Nullable_TriState_Prop_Is_Optional_Backed-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Windows.Foundation { public delegate void TypedEventHandler<TSender, TResult>(TSender sender, TResult args); }
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
}
namespace App
{
    public sealed class PickedArgs { }
    public class TriPicker : Microsoft.UI.Xaml.Controls.Control
    {
        public bool? State { get; set; }                          // one-way nullable
        public int? Choice { get; set; }                          // controlled nullable (Choice + ChoiceChanged)
#pragma warning disable CS0067
        public event Windows.Foundation.TypedEventHandler<TriPicker, App.PickedArgs> ChoiceChanged;
#pragma warning restore CS0067
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.TriPicker))]
public partial record TriPickerElement;
