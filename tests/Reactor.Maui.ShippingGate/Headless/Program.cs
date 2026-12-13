using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace ShipApp;

public static class Program
{
    private sealed class Immediate : IRenderScheduler
    {
        public bool CheckAccess() => true;
        public void Post(Action work) => work();
    }

    public static int Main()
    {
        try
        {
            var styles = ElementStyles.Empty.Add(Label("").FontSize(19).TextColor(AppThemeValue.Of(Colors.Black, Colors.White)));
            object? native = null;
            var root = new ReactorRoot(DirectHandlers.CreateRegistry(), new Immediate(), n => native = n);
            root.Render(WithStyles(styles, VStack(Label("a"), Label("b").Set<LabelElement, MauiLabel>(static _ => { }))
                .Set<VStackElement, VerticalStackLayout>(static _ => { })));
            var stack = native as VerticalStackLayout;
            Ship.Check(stack is { Count: 2 } && stack[0] is DirectView && stack[1] is MauiLabel,
                "headless: the direct registry mounts a stock stack with a direct and a Controls label", $"{stack?.Count}");
            Ship.Check(stack![0] is ILabel { Font.Size: 19 } direct && Colors.Black.Equals(direct.TextColor)
                    && stack[1] is MauiLabel { FontSize: 19 } controls && Colors.Black.Equals(controls.TextColor),
                "headless: ElementStyles and a theme value reach both labels");
            Identity.CheckNoCollidingTypes();
            root.Unmount();

            // Spec 905 §3 without a platform: no animation manager, so a change lands at once and an exit finishes at once.
            object? animatedRoot = null;
            var animations = new ReactorRoot(DirectHandlers.CreateRegistry(), new Immediate(), n => animatedRoot = n);
            Element Animated(double opacity, bool leaving) => VStack(Label("animated").Opacity(opacity).Animate(Curve.Linear(300)),
                leaving ? Label("leaving").Transition(Transition.Fade, Curve.Linear(300)) : null);
            animations.Render(Animated(1, leaving: true));
            animations.Render(Animated(0.2, leaving: false));
            var animatedStack = (IList<IView>)animatedRoot!;
            Ship.Check(animatedStack.Count == 1 && Math.Abs(animatedStack[0].Opacity - 0.2) < 1e-9,
                "headless: .Animate and an exit .Transition without a platform write at once", $"{animatedStack.Count} views, opacity {animatedStack[0].Opacity}");
            animations.Unmount();

            // Spec 905 §4 without a platform: a declared direction on a page and a direct stack, and the inclusion modifiers.
            object? flowRoot = null;
            var flow = new ReactorRoot(DirectHandlers.CreateRegistry(), new Immediate(), n => flowRoot = n);
            flow.Render(VStack(Label("right to left"), Label("hidden").AccessibilityHidden(), VStack(Label("excluded")).ExcludedWithChildren())
                .FlowDirection(FlowDirection.RightToLeft));
            var flowStack = (IView)flowRoot!;
            Ship.Check(flowStack.FlowDirection == FlowDirection.RightToLeft && flowStack is IList<IView> { Count: 3 },
                "headless: .FlowDirection declares a direct stack's direction, beside .AccessibilityHidden() and .ExcludedWithChildren()", $"{flowStack.FlowDirection}");
            flow.Unmount();
            object? pageRoot = null;
            var pages = new ReactorRoot(MauiHandlers.CreateRegistry(), new Immediate(), n => pageRoot = n);
            pages.Render(Page("rtl", Label("page")).FlowDirection(FlowDirection.RightToLeft));
            Ship.Check(pageRoot is Page { FlowDirection: FlowDirection.RightToLeft }, "headless: a page declares right to left", $"{(pageRoot as Page)?.FlowDirection}");
            pages.Unmount();

            // Spec 906 §3: WinUI's interaction names through the package's global usings, on the direct registry.
            object? ixRoot = null;
            var interaction = new ReactorRoot(DirectHandlers.CreateRegistry(), new Immediate(), native => ixRoot = native);
            var pans = new List<PanGesture>();
            interaction.Render(VStack(Label("interactive")
                .OnPointerEntered(static (_, _) => { })
                .OnPan(pans.Add, minimumDistance: 4, axis: PanAxis.Horizontal)
                .OnDragStart(() => DragData.Typed(1), DragOperations.Copy)
                .OnDrop<LabelElement, int>(static _ => { })));
            var ix = (ixRoot as IList<IView>)?[0] as Microsoft.Maui.Controls.View;
            var kinds = ix?.GestureRecognizers.Select(r => r.GetType().Name).ToList() ?? [];
            ((Microsoft.Maui.Controls.IPanGestureController?)ix?.GestureRecognizers.OfType<Microsoft.Maui.Controls.PanGestureRecognizer>().FirstOrDefault())?.SendPanStarted(ix!, 1);
            ((Microsoft.Maui.Controls.IPanGestureController?)ix?.GestureRecognizers.OfType<Microsoft.Maui.Controls.PanGestureRecognizer>().FirstOrDefault())?.SendPan(ix!, 10, 3, 1);
            Ship.Check(ix is Microsoft.Maui.Controls.Label && kinds.Count == 4 && pans is [{ Translation.Y: 0, Delta.X: 10 }, ..],
                "headless: pointer, pan, drag and drop render a Controls view with MAUI's recognizers, and WinUI's pan restricts its axis",
                $"{string.Join(",", kinds)}; {pans.Count} pans");
            interaction.Unmount();

            // The README's forms compile under the package's global usings (review of #25): a view-local position from
            // the sender, WinUI's pan by a typed parameter or by name, and a provider of text.
            _ = Label("forms")
                .OnPointerPressed(static (sender, e) => _ = e.GetPosition(sender as View))
                .OnPan(static (PanGesture g) => _ = g.Delta)
                .OnPan(onChanged: static g => _ = g.Velocity)
                .OnDragStart(static () => new DragData().WithText(static () => "provided"));
            Ship.Check(true, "headless: the README's pointer, pan and drag forms compile against the package");

            // Spec 906 §7 (4e-2): WinUI's names for menus, tooltips, accelerators and the keyboard order.
            object? deskRoot = null;
            var desktop = new ReactorRoot(DirectHandlers.CreateRegistry(), new Immediate(), native => deskRoot = native);
            desktop.Render(Page("desktop", VStack(
                    Label("tip").ToolTip("a tip").WithContextFlyout(MenuItems(MenuItem("Copy", static () => { }), MenuSeparator(),
                        MenuSubItem("More", MenuItem("Paste", static () => { })))),
                    Entry("first").TabIndex(1),
                    Entry("skipped").IsTabStop(false)))
                .MenuBar(Menu("File", MenuItem("Open", static () => { }) with { KeyboardAccelerators = [Accelerator("O", KeyboardAcceleratorModifiers.Cmd)] })));
            var tipView = (deskRoot as IVisualTreeElement)?.GetVisualTreeDescendants().OfType<IView>().FirstOrDefault(v => v is ILabel);
            var tip = (tipView as Microsoft.Maui.IToolTipElement)?.ToolTip?.Content as string
                ?? (tipView is Microsoft.Maui.Controls.BindableObject b ? Microsoft.Maui.Controls.ToolTipProperties.GetText(b) as string : null);
            Ship.Check(deskRoot is Page && tip == "a tip", "headless: a page with a menu bar, a context flyout, a tooltip and a keyboard order renders; the tooltip reads back", $"{deskRoot?.GetType().Name}; {tipView?.GetType().Name}; '{tip}'");
            desktop.Unmount();

            // Spec 907 (4f-1) without a platform: XamlHost's typed form and mount hooks, UseService through an explicit
            // scope, and a tree without a scope failing loudly rather than falling back.
            object? ioRoot = null;
            var interop = new ReactorRoot(DirectHandlers.CreateRegistry(), new Immediate(), native => ioRoot = native);
            var scope = new ServiceScope(new GreetingProvider(), "headless");
            int mounts = 0, unmounts = 0;
            Element Hosted(string text) => ReactorServices.Scope.Provide(scope, VStack(
                XamlHost(text, static _ => new MauiLabel(), static (l, t) => l.Text = t).OnMount(_ => mounts++).OnUnmount(_ => unmounts++),
                Component<Greeter>()));
            interop.Render(Hosted("a"));
            interop.Render(Hosted("b"));
            var io = ioRoot as IList<IView>;
            Ship.Check(io is [MauiLabel { Text: "b" }, ILabel { Text: "hello" }] && mounts == 1,
                "headless: XamlHost's typed form updates in place (OnMount once) and UseService reads the provided scope",
                $"{string.Join(",", io?.Select(v => (v as ILabel)?.Text) ?? [])}; mounts {mounts}");
            interop.Unmount();
            Ship.Check(unmounts == 1, "headless: unmount runs OnUnmount once", $"{unmounts}");
            var unscoped = new ReactorRoot(DirectHandlers.CreateRegistry(), new Immediate(), static _ => { });
            var unscopedErrors = new List<Exception>();
            unscoped.UnhandledException += unscopedErrors.Add;
            unscoped.Render(Component<Greeter>());
            Ship.Check(unscopedErrors is [InvalidOperationException { Message: var message }] && message.Contains("ReactorServices.Default", StringComparison.Ordinal),
                "headless: UseService without a scope raises the named error (no silent root fallback)", unscopedErrors.FirstOrDefault()?.Message ?? "no error");

            // Spec 907 §4 (4f-2) without a platform: a behavior created once and updated in place, then detached at unmount;
            // a HybridWebView's raw message reaching its callback through the root's scheduler.
            object? bhRoot = null;
            var behaviors = new ReactorRoot(DirectHandlers.CreateRegistry(), new Immediate(), n => bhRoot = n);
            var probe = new ProbeBehavior();
            var raw = new List<string>();
            Element Behaved(string text) => VStack(
                Label("behaved").Behavior(() => probe, b => b.Text = text),
                HybridWebView("wwwroot", onRawMessageReceived: raw.Add));
            behaviors.Render(Behaved("a"));
            behaviors.Render(Behaved("b"));
            var bh = bhRoot as IList<IView>;
            ((IHybridWebView)bh![1]).RawMessageReceived("hello");
            Ship.Check(probe is { Attached: 1, Text: "b" } && bh[0] is MauiLabel { Behaviors.Count: 1 } && bh[1] is HybridWebView && raw is ["hello"],
                "headless: .Behavior attaches once and updates in place; HybridWebView reports a raw message",
                $"attached {probe.Attached}, text '{probe.Text}', raw [{string.Join(",", raw)}]");
            behaviors.Unmount();
            Ship.Check(probe.Detached == 1, "headless: unmount detaches the behavior", $"{probe.Detached}");
        }
        catch (Exception error)
        {
            Ship.Error(error);
        }
        try
        {
            ShipWrappers.Run("headless:");
        }
        catch (Exception error)
        {
            Ship.Error(error);
        }
        Ship.Done();
        return 0;
    }

    private sealed class ProbeBehavior : Behavior<View>
    {
        public int Attached;
        public int Detached;
        public string Text = "";

        protected override void OnAttachedTo(View bindable)
        {
            base.OnAttachedTo(bindable);
            Attached++;
        }

        protected override void OnDetachingFrom(View bindable)
        {
            Detached++;
            base.OnDetachingFrom(bindable);
        }
    }

    private sealed class GreetingProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(string) ? "hello" : null;
    }

    private sealed class Greeter : Component
    {
        public override Element Render() => Label(UseService<string>());
    }
}
