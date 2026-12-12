// WinUI corpus 024: the input of WrapperGeneratorTests.Exclude_Items_Suppresses_ItemsHost_Strategy-1 (tests/Reactor.Tests), recorded at 777cea4e.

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
    public class ItemsControl : Control { public ItemCollection Items { get; } = new ItemCollection(); }
    public class Tokenizer : ItemsControl { public string Text { get; set; } }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(Microsoft.UI.Xaml.Controls.Tokenizer), Exclude = new[] { "Items" })]
public partial record TokenizerElement;
