// WinUI corpus 094: the input of WrapperGeneratorTests.WrapPolymorphic_Emits_Decorator_Handler_With_Resolver_Reconcile_And_Registration-1 (tests/Reactor.Tests), recorded at 777cea4e.

namespace Microsoft.UI.Reactor.Core { public abstract record Element; }
namespace Microsoft.UI.Xaml
{
    public class DependencyObject {}
    public class UIElement : DependencyObject {}
    public class FrameworkElement : UIElement {}
}
namespace Microsoft.UI.Xaml.Controls
{
    // Abstract base — not instantiable, so the descriptor path's `new TControl()`
    // could never work; the polymorphic path resolves a concrete subtype instead.
    public abstract class IconBase : Microsoft.UI.Xaml.FrameworkElement {}
}
[Microsoft.UI.Reactor.Wrappers.GenerateReactorDescriptor(typeof(Microsoft.UI.Xaml.Controls.IconBase))]
[Microsoft.UI.Reactor.Wrappers.WrapPolymorphic("Resolve", Reconcile = "Patch")]
public partial record GlyphElement : Microsoft.UI.Reactor.Core.Element
{
    public System.Action<Microsoft.UI.Xaml.Controls.IconBase>[] Setters { get; init; } = System.Array.Empty<System.Action<Microsoft.UI.Xaml.Controls.IconBase>>();
    private static Microsoft.UI.Xaml.Controls.IconBase? Resolve(GlyphElement e) => null;
    private static bool Patch(GlyphElement o, GlyphElement n, Microsoft.UI.Xaml.Controls.IconBase c) => true;
}
