using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MauiEntry = Microsoft.Maui.Controls.Entry;
using MauiStack = Microsoft.Maui.Controls.VerticalStackLayout;
using MauiStepper = Microsoft.Maui.Controls.Stepper;

namespace Reactor.Maui.DeviceTests;

// Spec 905 (4d-1): the bridge topology through Reactor's real registries (§2.13 device rows).
public static partial class Fixtures
{
    private static IEnumerable<Fixture> BridgeFixtures() =>
    [
        new("Bridges_Topology [direct]", BridgesTopology),
        new("Bridges_LeafPrimitives [direct]", BridgesLeafPrimitives),
        new("Bridges_StyleShield [direct]", BridgesStyleShield),
        new("Layout_MixedInsert [direct]", LayoutMixedInsert),
        new("Layouts_FirstDirectChild [direct]", LayoutsFirstDirectChild),
    ];

    /// <summary>A raw walk below <paramref name="root"/>: each node once, and whether each node's parent is the node that listed it.</summary>
    private static (List<IVisualTreeElement> Order, List<IVisualTreeElement> Mismatches) Walk(IVisualTreeElement root)
    {
        var order = new List<IVisualTreeElement>();
        var mismatches = new List<IVisualTreeElement>();
        void Visit(IVisualTreeElement node, IVisualTreeElement? by)
        {
            order.Add(node);
            if (by is not null && !ReferenceEquals(node.GetVisualParent(), by)) mismatches.Add(node);
            foreach (var child in node.GetVisualChildren()) Visit(child, node);
        }
        Visit(root, null);
        return (order, mismatches);
    }

    private static int PlatformChildCount(IView layout) => layout.Handler?.PlatformView switch
    {
#if IOS || MACCATALYST
        UIKit.UIView native => native.Subviews.Length,
#elif ANDROID
        Android.Views.ViewGroup native => native.ChildCount,
#elif WINDOWS
        Microsoft.UI.Xaml.Controls.Panel native => native.Children.Count,
#endif
        _ => -1,
    };

    /// <summary>
    /// §2.1.10's tree through the direct registry: H, a Controls stack (OnTap needs Controls), → [A, D, C]; D (direct)
    /// → [B (Controls), E, F]; F (direct) → [G (Controls), I]. Raw traversal: every slot once, each node's parent its
    /// enumerator; normalized: every real view once. Then a BindingContext, an implicit style with a themed setter, a
    /// theme switch and H disabled all reach B and G; H's platform children are exactly its views.
    /// </summary>
    private static async Task BridgesTopology(FixtureContext c)
    {
        var app = Application.Current!;
        var original = app.UserAppTheme;
        var h = TypedElementRef.Create<MauiStack>();
        try
        {
            app.UserAppTheme = AppTheme.Light;
            c.Show(VStack(Label("A").AutomationId("A"),
                VStack(Stepper(1).AutomationId("B"), Label("E").AutomationId("E"), VStack(Stepper(2).AutomationId("G"), Label("I").AutomationId("I")).AutomationId("F")).AutomationId("D"),
                Label("C").AutomationId("C")).OnTap(() => { }).Ref(h), DirectHandlers.CreateRegistry());
            var b = await Loaded<MauiStepper>(c, "B");
            var g = await Loaded<MauiStepper>(c, "G");
            var stack = h.Current!;

            var (order, mismatches) = Walk(stack);
            Equal(order.Count, order.Distinct(ReferenceEqualityComparer.Instance).Count(), "each node listed once");
            Equal(0, mismatches.Count, "nodes whose visual parent isn't the node that listed them");
            Equal("H A D B E F G I C", string.Join(" ", order.Select(ReactorVisualTree.Resolve).Select(n => n is IView { AutomationId: { Length: > 0 } id } ? id : "H")), "normalized traversal");
            Equal(4, order.Count(ReactorVisualTree.IsBridge), "bridges: A, D, F, C");
            foreach (var id in new[] { "A", "D", "E", "F", "I", "C" }) c.ById<IView>(id);
            Equal(3, PlatformChildCount(stack), "H's platform children");

            stack.BindingContext = "ctx";
            Equal("ctx", b.BindingContext as string, "B's BindingContext");
            Equal("ctx", g.BindingContext as string, "G's BindingContext");
            var style = new Style(typeof(MauiStepper));
            style.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = new AppThemeBinding { Light = Colors.Red, Dark = Colors.Blue } });
            stack.Resources.Add(style);
            Equal(Colors.Red, g.BackgroundColor, "G's styled background");
            app.UserAppTheme = AppTheme.Dark;
            await c.Settle(200);
            Equal(Colors.Blue, g.BackgroundColor, "G's background after the switch");
            stack.IsEnabled = false;
            Check(!b.IsEnabled && !g.IsEnabled, "H disabled reaches B and G");
            Check(b.Window is not null && g.IsLoaded, "B has a window and G is loaded");
            stack.IsEnabled = true;
            Check(g.IsEnabled, "H re-enabled reaches G");
            Equal(0, ReactorBridge.Materializations, "bridge materializations");
        }
        finally
        {
            app.UserAppTheme = original;
        }
    }

    private static async Task TapNative(FixtureContext c, IView target)
    {
#if IOS || MACCATALYST
        if (target.Handler?.PlatformView is UIKit.UIControl control) control.SendActionForControlEvents(UIKit.UIControlEvent.TouchUpInside);
        await c.Settle(200);
#elif ANDROID
        var native = (Android.Views.View)target.Handler!.PlatformView!;
        var activity = (Android.App.Activity)c.Window.Handler!.PlatformView!;
        var decor = activity.Window!.DecorView;
        var at = new int[2];
        native.GetLocationInWindow(at);
        var origin = new int[2];
        decor.GetLocationInWindow(origin);
        float x = at[0] - origin[0] + native.Width / 2f, y = at[1] - origin[1] + native.Height / 2f;
        var now = Android.OS.SystemClock.UptimeMillis();
        using (var down = Android.Views.MotionEvent.Obtain(now, now, Android.Views.MotionEventActions.Down, x, y, 0)!) decor.DispatchTouchEvent(down);
        using (var up = Android.Views.MotionEvent.Obtain(now, now + 60, Android.Views.MotionEventActions.Up, x, y, 0)!) decor.DispatchTouchEvent(up);
        await c.Settle(350);
#elif WINDOWS
        // A real click at the native's centre (SendInput, spec 908 WI1).
        await WinInput.Click((Microsoft.UI.Xaml.FrameworkElement)target.Handler!.PlatformView!);
        await c.Settle(350);
#else
        await Task.CompletedTask;
#endif
    }

    private sealed class LeafStack : Component<(bool Moved, Action OnDirect, Action OnControls)>
    {
        public override Element Render()
        {
            var (moved, onDirect, onControls) = Props;
            Element entry = Entry("entry").AutomationId("leaf-entry").WithKey("entry");
            Element image = Image((ImageSource?)null).Height(20).AutomationId("leaf-image").WithKey("image");
            return VStack([
                Label("A").WithKey("A"),
                .. moved ? new[] { Label("new").AutomationId("leaf-new").WithKey("new") } : [],
                Label("label").AutomationId("leaf-label").WithKey("label"),
                Button("button", onDirect).Height(50).AutomationId("leaf-button").WithKey("button"),
                .. moved ? new[] { image, entry } : [entry, image],
                CheckBox(true).AutomationId("leaf-check").WithKey("check"),
                Switch(true).AutomationId("leaf-switch").WithKey("switch"),
                Slider(0.5).AutomationId("leaf-slider").WithKey("slider"),
                ProgressBar(0.5).AutomationId("leaf-progress").WithKey("progress"),
                ActivityIndicator(true).AutomationId("leaf-spinner").WithKey("spinner"),
                VStack((Button("B", onControls) with { ImageSource = ImageSource.FromFile("dotnet_bot.png") }).Height(50).AutomationId("leaf-B"), Label("inner")).AutomationId("leaf-stack").WithKey("stack"),
                Grid("*", "*", Stepper(1).AutomationId("leaf-G")).AutomationId("leaf-grid").WithKey("grid"),
                Label("C").WithKey("C"),
            ]).OnTap(() => { });
        }
    }

    /// <summary>
    /// §2.1.12's stack with every direct primitive through Reactor: traversal unique, raw and normalized; native taps
    /// reach the direct button and a Controls button inside a direct stack; a removal, re-insertion and insertion keep
    /// it so; MAUI's tree and hit-test helpers run without materializing a bridge.
    /// </summary>
    private static async Task BridgesLeafPrimitives(FixtureContext c)
    {
        var direct = 0;
        var controls = 0;
        var materializations = ReactorBridge.Materializations;
        var layoutCalls = ReactorBridge.LayoutCalls;
        c.Show(Component<LeafStack, (bool, Action, Action)>((false, () => direct++, () => controls++)), DirectHandlers.CreateRegistry());
        var b = await Loaded<IView>(c, "leaf-B");
        await c.Settle(300);

        void CheckTree(string when)
        {
            var root = (IVisualTreeElement)c.Window.Page!;
            var (order, mismatches) = Walk(root);
            Equal(order.Count, order.Distinct(ReferenceEqualityComparer.Instance).Count(), $"{when}: each node listed once");
            Equal(0, mismatches.Count, $"{when}: nodes whose parent isn't their enumerator");
            Check(order.Select(ReactorVisualTree.Resolve).All(n => n is not null), $"{when}: every node resolves");
            Check(root.GetVisualTreeDescendants().Count > 0, $"{when}: MAUI's tree helper runs");
        }
        CheckTree("mounted");
        Check(c.ById<IView>("leaf-button") is DirectButton, "the direct button is found by its automation id");
        var frame = Platform.WindowFrame(b);
        var hits = c.Window.GetVisualTreeElements(frame.Center.X, frame.Center.Y);
        Check(hits.Any(h => ReferenceEquals(h, b)), "MAUI's hit-test helper finds B");

        await TapNative(c, c.ById<IView>("leaf-button"));
        await TapNative(c, b);
        Equal(1, direct, "direct button taps");
        Equal(1, controls, "B taps");

        c.Render(Component<LeafStack, (bool, Action, Action)>((true, () => direct++, () => controls++)));
        await Loaded<IView>(c, "leaf-new");
        await c.Settle(200);
        CheckTree("after a move and an insertion");
        Equal(materializations, ReactorBridge.Materializations, "bridge materializations");
        Equal(layoutCalls, ReactorBridge.LayoutCalls, "bridge layout calls");
    }

    /// <summary>
    /// App-level derived Layout and Grid styles, with a counting behavior and a counted setter, present before the tree
    /// mounts: no bridge or DirectViewHost takes them (0 attaches); a stock Grid in the same tree does (positive control).
    /// </summary>
    private static async Task BridgesStyleShield(FixtureContext c)
    {
        var app = Application.Current!;
        var layoutKey = typeof(Layout).FullName!;
        var gridKey = typeof(Grid).FullName!;
        var layoutStyle = new Style(typeof(Layout)) { ApplyToDerivedTypes = true };
        layoutStyle.Behaviors.Add(new CountingBehavior());
        layoutStyle.Setters.Add(new Setter { Property = StyleProbe.MarkProperty, Value = 1 });
        var gridStyle = new Style(typeof(Grid)) { ApplyToDerivedTypes = true };
        gridStyle.Setters.Add(new Setter { Property = Layout.PaddingProperty, Value = new Thickness(25) });
        app.Resources[layoutKey] = layoutStyle;
        app.Resources[gridKey] = gridStyle;
        try
        {
            var probe = TypedElementRef.Create<Grid>();
            var stack = TypedElementRef.Create<MauiStack>();
            c.Show(VStack(
                    Label("direct in a Controls stack").AutomationId("shield-label"),
                    ScrollView(VStack(Label("direct in a scroll view"), Stepper(1))).Height(80),
                    Grid("*", "*", Stepper(1)).OnTap(() => { }).Ref(probe)).OnTap(() => { }).Ref(stack),
                DirectHandlers.CreateRegistry());
            await Loaded<IView>(c, "shield-label");
            await c.Settle(200);
            var nodes = Walk((IVisualTreeElement)c.Window.Page!).Order.OfType<Layout>()
                .Where(n => n is ReactorBridge || n.GetType().Name == "DirectViewHost").ToList();
            Check(nodes.Count >= 3, $"bridges and hosts found ({nodes.Count})");
            foreach (var node in nodes)
            {
                Equal(0, CountingBehavior.Of(node), $"{node.GetType().Name}: behavior attaches");
                Equal(0, StyleProbe.Of(node), $"{node.GetType().Name}: setter changes");
                Equal(0d, node.Padding.Left, $"{node.GetType().Name}: padding");
            }
            Equal(1, CountingBehavior.Of(stack.Current!), "the stock stack's behavior attaches (positive control)");
            Equal(25d, probe.Current!.Padding.Left, "the stock Grid's padding (positive control)");
        }
        finally
        {
            app.Resources.Remove(layoutKey);
            app.Resources.Remove(gridKey);
        }
    }

    private sealed class MixedInsert : Component<bool>
    {
        public override Element Render() => VStack([
            Label("d0").WithKey("d0"),
            .. Props ? new[] { Stepper(1).AutomationId("mixed-inserted").WithKey("inserted") } : [],
            Entry("hello world").OnTap(() => { }).AutomationId("mixed-entry").WithKey("entry"),
            Label("d2").WithKey("d2"),
            Stepper(3).WithKey("c3"),
        ]).OnTap(() => { });
    }

    private sealed class FirstDirect : Component<bool>
    {
        public override Element Render() => VStack([
            Stepper(1).WithKey("e1"),
            .. Props ? new[] { Label("first direct").AutomationId("first-direct").WithKey("d") } : [],
            Stepper(2).WithKey("l2"),
            Entry("hello world").OnTap(() => { }).AutomationId("first-entry").WithKey("e3"),
        ]).OnTap(() => { });
    }

    /// <summary>
    /// A Controls stack holding [direct d0, a focused Entry with a selection, direct d2, Controls c3] gains a Controls
    /// view at index 1: nothing throws, and the entry keeps focus, selection and first-responder status, with no
    /// Unfocused, Unloaded or ParentChanged, and (Android) is never detached; native and handler identity unchanged.
    /// </summary>
    private static Task LayoutMixedInsert(FixtureContext c) =>
        FocusSurvivesAnInsertion(c, insert => Component<MixedInsert, bool>(insert), "mixed-entry", "mixed-inserted");

    /// <summary>A stock Controls stack with only Controls children gains its first direct child before a focused entry.</summary>
    private static Task LayoutsFirstDirectChild(FixtureContext c) =>
        FocusSurvivesAnInsertion(c, insert => Component<FirstDirect, bool>(insert), "first-entry", "first-direct");

    private static async Task FocusSurvivesAnInsertion(FixtureContext c, Func<bool, Element> tree, string entryId, string insertedId)
    {
        var registry = DirectHandlers.CreateRegistry();
        c.Show(tree(false), registry);
        var entry = await Loaded<MauiEntry>(c, entryId);
        var layout = (Layout)entry.Parent;
        // Settled first: on Windows a text box loaded in this turn refuses programmatic focus (Ref_FocusFromAnEvent).
        await c.Settle(300);
        entry.Focus();
        await c.WaitFor(() => entry.IsFocused, "the entry to focus", 3000);
        entry.CursorPosition = 2;
        entry.SelectionLength = 3;
        await c.Settle(500);
        var events = new List<string>();
        entry.Unfocused += (_, _) => events.Add("Unfocused");
        entry.Unloaded += (_, _) => events.Add("Unloaded");
        entry.ParentChanged += (_, _) => events.Add("ParentChanged");
        entry.HandlerChanging += (_, _) => events.Add("HandlerChanging");
        var native = entry.Handler!.PlatformView;
        var layoutNative = layout.Handler!.PlatformView;
#if ANDROID
        var attach = new AttachCounter();
        ((Android.Views.View)native!).AddOnAttachStateChangeListener(attach);
#endif
        var before = NativeFocus(entry);

        c.Render(tree(true));
        await Loaded<IView>(c, insertedId);
        await c.Settle(500);

        Check(ReferenceEquals(layout.Handler?.PlatformView, layoutNative), "the layout keeps its platform view");
        Check(ReferenceEquals(native, entry.Handler?.PlatformView), "the entry keeps its platform view");
        Equal(before, NativeFocus(entry), "the entry's focus and selection");
        Check(entry.IsFocused, "the entry is still focused");
        Equal("", string.Join(",", events), "the entry's events");
#if ANDROID
        Equal(0, attach.Detached, "the entry's platform detaches");
#endif
    }
}
