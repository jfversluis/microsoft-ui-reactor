// WinUI corpus 090: the input of WrapperGeneratorTests.WrapManual_Emits_Customize_Hook_And_Excludes_Manual_Prop-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Reactor.Core { public abstract record Element; }
namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Controls
{
    public class Control : Microsoft.UI.Xaml.FrameworkElement {}
    public class Gizmo : Control
    {
        public string Label { get; set; }
        public string Mode { get; set; }
    }
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptor(typeof(Microsoft.UI.Xaml.Controls.Gizmo))]
[Microsoft.UI.Reactor.Wrappers.WrapManual("Mode")]
public partial record GizmoElement : Microsoft.UI.Reactor.Core.Element
{
    public string? Label { get; init; }
    public string? Mode { get; init; }
    public System.Action<Microsoft.UI.Xaml.Controls.Gizmo>[] Setters { get; init; } = System.Array.Empty<System.Action<Microsoft.UI.Xaml.Controls.Gizmo>>();
}
