// WinUI corpus 004: the input of WrapperGeneratorTests.Bare_SettingsCard_Wrapper_Infers_Text_Or_Element_And_Icon_Slots-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class DependencyProperty {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
    public class DataTemplate {}
    public delegate void RoutedEventHandler(object sender, object e);
}
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
    public class IconElement : Microsoft.UI.Xaml.FrameworkElement {}
    public class ContentControl : Control
    {
        public object Content { get; set; }
        public Microsoft.UI.Xaml.DataTemplate ContentTemplate { get; set; }
    }
}
namespace Microsoft.UI.Xaml.Controls.Primitives
{
    public class ButtonBase : Microsoft.UI.Xaml.Controls.ContentControl
    {
        public object CommandParameter { get; set; }
#pragma warning disable CS0067
        public event Microsoft.UI.Xaml.RoutedEventHandler Click;
#pragma warning restore CS0067
    }
}
namespace CommunityToolkit.WinUI.Controls
{
    public class SettingsCard : Microsoft.UI.Xaml.Controls.Primitives.ButtonBase
    {
        public static readonly Microsoft.UI.Xaml.DependencyProperty HeaderProperty = null!;
        public static readonly Microsoft.UI.Xaml.DependencyProperty DescriptionProperty = null!;
        public static readonly Microsoft.UI.Xaml.DependencyProperty HeaderIconProperty = null!;
        public static readonly Microsoft.UI.Xaml.DependencyProperty ActionIconProperty = null!;
        public object Header { get; set; }
        public object Description { get; set; }
        public Microsoft.UI.Xaml.Controls.IconElement HeaderIcon { get; set; }
        public Microsoft.UI.Xaml.Controls.IconElement ActionIcon { get; set; }
        public string ActionIconToolTip { get; set; }
        public bool IsClickEnabled { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(CommunityToolkit.WinUI.Controls.SettingsCard),
    Exclude = new[] { "CommandParameter" })]
public partial record SettingsCardElement;
