// WinUI corpus 008: the input of WrapperGeneratorTests.ButtonBase_Wrapper_OptOuts_Emit_No_Reactor_Command_extraAttribute______body____n__n____public_Microsoft.UI.Reacto_2C01548F937C-2 (tests/Reactor.Tests), recorded at 777cea4e.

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
    public class IconElement : Microsoft.UI.Xaml.FrameworkElement {}
    public class FontIcon : IconElement {}
}
namespace App
{
    public class SlotControl : Microsoft.UI.Xaml.Controls.Control
    {
        public object Content { get; set; }
        public Microsoft.UI.Xaml.Controls.IconElement HeaderIcon { get; set; }
        public Microsoft.UI.Xaml.Controls.FontIcon GlyphIcon { get; set; }
        public Microsoft.UI.Xaml.FrameworkElement Badge { get; set; }
        public object Banner { get; set; }
        public string HeaderText { get; set; }
    }
}

namespace Microsoft.UI.Xaml
{
    public class DependencyProperty {}
}
namespace Microsoft.UI.Xaml.Controls
{
    public class TextBlock : Microsoft.UI.Xaml.FrameworkElement {}
}
namespace Microsoft.UI.Xaml.Controls.Primitives
{
    public class ButtonBase : Microsoft.UI.Xaml.Controls.Control
    {
        public object Content { get; set; }
        public global::System.Windows.Input.ICommand Command { get; set; }
        public object CommandParameter { get; set; }
#pragma warning disable CS0067
        public event Microsoft.UI.Xaml.RoutedEventHandler Click;
#pragma warning restore CS0067
    }
}
namespace App
{
    public class Card : Microsoft.UI.Xaml.Controls.Primitives.ButtonBase
    {
        public static readonly Microsoft.UI.Xaml.DependencyProperty HeaderProperty = new();
        public object Header { get; set; }
        public object Description { get; set; }
        public Microsoft.UI.Xaml.Controls.IconElement HeaderIcon { get; set; }
        public bool IsClickEnabled { get; set; }
        public Microsoft.UI.Xaml.Controls.TextBlock Caption { get; set; }
    }
}
#nullable enable
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Card))]
[Microsoft.UI.Reactor.Wrappers.WrapCommand(Label = "Header")]

public partial record CardElement
{
    public Microsoft.UI.Reactor.Core.Command? Command { get; init; }
}
