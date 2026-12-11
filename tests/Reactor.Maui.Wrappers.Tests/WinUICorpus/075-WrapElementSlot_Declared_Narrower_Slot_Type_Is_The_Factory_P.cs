// WinUI corpus 075: the input of WrapperGeneratorTests.WrapElementSlot_Declared_Narrower_Slot_Type_Is_The_Factory_Parameter_Type-1 (tests/Reactor.Tests), recorded at 777cea4e.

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

namespace Microsoft.UI.Reactor.Core { public abstract record IconData; public record FontIconData(string Glyph) : IconData; }
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.SlotControl))]
[Microsoft.UI.Reactor.Wrappers.WrapElementSlot("HeaderIcon")]
public partial record SlotControlElement
{
    public Microsoft.UI.Reactor.Core.FontIconData? HeaderIcon { get; init; }
}
