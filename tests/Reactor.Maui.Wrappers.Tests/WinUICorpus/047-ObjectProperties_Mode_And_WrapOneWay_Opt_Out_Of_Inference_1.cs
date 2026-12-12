// WinUI corpus 047: the input of WrapperGeneratorTests.ObjectProperties_Mode_And_WrapOneWay_Opt_Out_Of_Inference-1 (tests/Reactor.Tests), recorded at 777cea4e.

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

namespace Microsoft.UI.Xaml { public class DataTemplate {} }
namespace App
{
    public class Shelf : Microsoft.UI.Xaml.Controls.Control
    {
        public object Header { get; set; }
        public object PopupFooter { get; set; }
        public object Badge { get; set; }
        public Microsoft.UI.Xaml.DataTemplate BadgeTemplate { get; set; }
        public object Banner { get; set; }
        public object Title { get; set; }
        public string TitleContent { get; set; }
        public object PaneContent { get; set; }
        public object Tag2 { get; set; }
        public object ItemsSource { get; set; }
        public object SelectedItem { get; set; }
        public object ItemTemplate { get; set; }
        public object Value { get; set; }
        public Microsoft.UI.Xaml.DataTemplate ValueTemplate { get; set; }
        public Microsoft.UI.Xaml.UIElement Pane { get; set; }
        public Microsoft.UI.Xaml.UIElement TargetControl { get; set; }
        public Microsoft.UI.Xaml.FrameworkElement SemanticZoomOwner { get; set; }
    }
}

[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Shelf), ObjectProperties = Microsoft.UI.Reactor.Wrappers.ObjectPropertyMode.Value)]
public partial record ValueShelfElement;
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Shelf))]
[Microsoft.UI.Reactor.Wrappers.WrapOneWay("Header")]
public partial record OneWayShelfElement;
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Shelf), ObjectProperties = Microsoft.UI.Reactor.Wrappers.ObjectPropertyMode.TextOrElement)]
public partial record AllShelfElement;
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Shelf), AutoDiscover = false, Include = new[] { "Header" })]
public partial record IncludedShelfElement;
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Shelf), Exclude = new[] { "Pane" })]
public partial record ExcludedShelfElement;
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Shelf))]
public partial record DeclaredShelfElement { public object? Pane { get; init; } }
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Shelf))]
public partial record AutoShelfElement;
[Microsoft.UI.Reactor.Wrappers.GenerateReactorWrapper(typeof(App.Shelf))]
[Microsoft.UI.Reactor.Wrappers.WrapAlias("Header", "Header")]
public partial record AliasedShelfElement;
