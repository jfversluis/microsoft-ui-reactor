// WinUI corpus 046: the input of WrapperGeneratorTests.Object_Value_Prop_Surfaces_As_Object_In_Full_Wrapper-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml { public class DependencyObject {} public class UIElement : DependencyObject {} public class FrameworkElement : UIElement {} }
namespace Microsoft.UI.Xaml.Controls { public class Control : Microsoft.UI.Xaml.FrameworkElement {} }
namespace App { public class Picker : Microsoft.UI.Xaml.Controls.Control { public object Suggestions { get; set; } } }
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Picker))]
public partial record PickerElement;
