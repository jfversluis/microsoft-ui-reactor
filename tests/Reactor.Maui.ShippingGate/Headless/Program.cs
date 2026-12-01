using Microsoft.UI.Reactor.Hosting;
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

            // Spec 071 §3 without a platform: no animation manager, so a change lands at once and an exit finishes at once.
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
        }
        catch (Exception error)
        {
            Ship.Error(error);
        }
        Ship.Done();
        return 0;
    }
}
