using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Reactor.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiGrid = Microsoft.Maui.Controls.Grid;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace ShipApp;

public static class MauiProgram
{
    /// <summary>The views the app's own mapper append saw (the custom stock-type handler case).</summary>
    public static readonly List<IView> MapperAppends = [];

    public static MauiApp CreateMauiApp()
    {
        LayoutHandler.Mapper.AppendToMapping("ShipProbe", static (_, view) => MapperAppends.Add(view));
        var builder = MauiApp.CreateBuilder();
        builder.Services.AddSingleton<ShipGreeting>();
        return builder
            .UseMauiApp<App>()
            .UseReactorDirectViews()
            .ConfigureMauiHandlers(static handlers => handlers.AddHandler<MauiGrid, CountingGridHandler>())
            .Build();
    }
}

/// <summary>A singleton the Reactor tree reads with <c>UseService</c>.</summary>
public sealed class ShipGreeting
{
    public string Text => "hello";
}

/// <summary>An app's own handler for a stock type.</summary>
public sealed class CountingGridHandler : LayoutHandler
{
    public static int Created;

    public CountingGridHandler() => Created++;
}

public sealed class App : Application
{
    protected override Window CreateWindow(IActivationState? activationState) => new(new ShipPage()) { Title = "Reactor shipping gate (C#)" };
}

public sealed class ShipPage : ContentPage
{
    private readonly MauiGrid _host = [];
    private bool _started;

    public ShipPage()
    {
        Content = _host;
        Loaded += async (_, _) =>
        {
            if (_started) return;
            _started = true;
            try
            {
                await Checks.RunAsync(this, _host);
                ShipWrappers.Run("app:");
            }
            catch (Exception error)
            {
                Ship.Error(error);
            }
            Ship.Done();
        };
    }
}

internal static class Checks
{
    private static readonly AppThemeValue<Color> Themed = AppThemeValue.Of(Colors.Black, Colors.White);
    private static readonly ElementStyles Styles = ElementStyles.Empty.Add(Label("").FontSize(19).TextColor(Themed));

    // A Controls stack holding a direct label (a bridge), a Controls label, a Controls grid with a direct label in it
    // (another bridge) and a direct stack (a bridge too), all on the direct registry, under app-wide styles.
    private static Element Tree(string text) => WithStyles(Styles, VStack(8,
            Label(text).AutomationId("direct"),
            Label("controls").Set<LabelElement, MauiLabel>(static _ => { }).AutomationId("controls"),
            Grid("auto", "*", Label("in grid").AutomationId("ingrid")).Set<GridElement, MauiGrid>(static _ => { }).AutomationId("grid"),
            VStack(Label("nested").AutomationId("nested")).AutomationId("nestedStack"))
        .Set<VStackElement, VerticalStackLayout>(static _ => { }).AutomationId("outer"));

    public static async Task RunAsync(ContentPage page, MauiGrid host)
    {
        Application.Current!.UserAppTheme = AppTheme.Light;
        await Ship.Settle();
        var root = new ReactorRoot(DirectHandlers.CreateRegistry(), new Ship.DispatcherScheduler(page.Dispatcher), native =>
        {
            host.Clear();
            if (native is IView view) host.Add(view);
        });
        root.Render(Tree("v1"));
        await Ship.Settle();

        var outer = (IVisualTreeElement)host[0];
        var walk = Ship.Walk(outer);
        var nodes = walk.Select(w => w.Node).ToList();
        var bridges = walk.Where(w => ReactorVisualTree.IsBridge(w.Node)).ToList();
        var direct = Ship.Find(nodes, "direct");
        var controls = Ship.Find(nodes, "controls");
        var grid = Ship.Find(nodes, "grid");
        var nestedStack = Ship.Find(nodes, "nestedStack");

        Ship.Check(direct is DirectView && controls is MauiLabel && grid is MauiGrid && nestedStack is DirectView,
            "factories: the direct registry mounts direct views and the declared Controls views",
            $"{direct?.GetType().Name}, {controls?.GetType().Name}, {grid?.GetType().Name}, {nestedStack?.GetType().Name}");
        Ship.Check(bridges.Count == 3 && nodes.Distinct().Count() == nodes.Count
                && bridges.Select(b => ReactorVisualTree.Resolve(b.Node)).Distinct().Count() == 3,
            "bridges: one per direct view in a Controls slot, every node enumerated once", $"{bridges.Count} bridges, {nodes.Count} nodes");
        Ship.Check(bridges.All(b => ((VisualElement)b.Node).Handler is null && ((Microsoft.Maui.Controls.Element)b.Node).Parent == b.Enumerator),
            "bridges: no handler, each one's parent is the layout that enumerates it");
        Ship.Check(grid is MauiGrid { Handler: CountingGridHandler } && CountingGridHandler.Created >= 1,
            "custom handlers: the app's AddHandler<Grid> handles the direct registry's Controls grid", $"{(grid as MauiGrid)?.Handler?.GetType().Name}");
        var appends = MauiProgram.MapperAppends;
        Ship.Check(appends.Contains(nestedStack!) && appends.Contains((IView)outer) && !appends.Any(v => ReactorVisualTree.IsBridge(v as IVisualTreeElement)),
            "custom handlers: the app's LayoutHandler mapper append reaches direct and Controls layouts, never a bridge",
            $"{appends.Count} views, bridges among them: {appends.Count(v => ReactorVisualTree.IsBridge(v as IVisualTreeElement))}");
        Ship.Check(direct is ILabel { Font.Size: 19 } d && Colors.Black.Equals(d.TextColor) && controls is MauiLabel { FontSize: 19 } c && Colors.Black.Equals(c.TextColor),
            "styles: ElementStyles and a theme value reach a direct and a Controls label",
            $"direct {(direct as ILabel)?.Font.Size}/{(direct as ILabel)?.TextColor?.ToHex()}, controls {(controls as MauiLabel)?.FontSize}/{(controls as MauiLabel)?.TextColor?.ToHex()}");

        Application.Current.UserAppTheme = AppTheme.Dark;
        await Ship.Settle();
        Ship.Check(direct is ILabel { TextColor: var dark } && Colors.White.Equals(dark) && controls is MauiLabel { TextColor: var darkControls } && Colors.White.Equals(darkControls),
            "theme: a switch to Dark rewrites both labels' themed color",
            $"direct {(direct as ILabel)?.TextColor?.ToHex()}, controls {(controls as MauiLabel)?.TextColor?.ToHex()}");
        Application.Current.UserAppTheme = AppTheme.Light;
        await Ship.Settle();

        await AnimationsAsync(page, host);
        await FlowAndAccessibilityAsync(page, host);
        await InteractionAsync(page, host);
        await InteropAsync(page, host);

#if SHIP_PUBLISH
        Ship.Skip("hot reload", "a trimmed or AOT publish has no Hot Reload");
#else
        Identity.CheckNoCollidingTypes();
        var handlers = Identity.ApplyMetadataUpdate();
        await Ship.Settle();
        root.Render(Tree("v2"));
        await Ship.Settle();
        var after = Ship.Walk(outer);
        var afterBridges = after.Where(w => ReactorVisualTree.IsBridge(w.Node)).ToList();
        Ship.Check(handlers == 1 && afterBridges.Count == 3 && afterBridges.Select(b => b.Node).SequenceEqual(bridges.Select(b => b.Node))
                && after.Select(w => w.Node).Distinct().Count() == after.Count
                && afterBridges.All(b => ((Microsoft.Maui.Controls.Element)b.Node).Parent == b.Enumerator)
                && Ship.Find(after.Select(w => w.Node), "direct") is ILabel { Text: "v2" },
            "hot reload: the edit pass keeps the bridges unique, the same instances, and their memberships",
            $"{handlers} handler(s), {afterBridges.Count} bridges, text {(Ship.Find(after.Select(w => w.Node), "direct") as ILabel)?.Text}");
#endif
        // Last: it shows its page in the gate's window for a moment.
        await MenuBarAsync(page);
        root.Unmount();
    }

    // Spec 905 §4: a right-to-left page with an anchored Controls label, a hidden label and an excluded layout.
    private static async Task FlowAndAccessibilityAsync(ContentPage page, MauiGrid host)
    {
        var holder = new MauiGrid();
        host.Add(holder);
        var root = new ReactorRoot(DirectHandlers.CreateRegistry(), new Ship.DispatcherScheduler(page.Dispatcher), native =>
        {
            holder.Clear();
            if (native is IView view) holder.Add(view);
        });
        page.FlowDirection = FlowDirection.RightToLeft;
        root.Render(VStack(8,
                Label("anchored").OnTap(static () => { }).AutomationId("anchored"),
                // Named, so MAUI promotes both labels into the tree: the hidden one is out only by Reactor's write, and
                // the named one is the hidden check's positive control (without an assistive client, UIKit's own default
                // for a label is already out).
                Label("named").AutomationName("named label").AutomationId("named"),
                Label("hidden").AutomationName("hidden label").AccessibilityHidden().AutomationId("hidden"),
                VStack(Label("excluded child")).ExcludedWithChildren().AutomationId("excluded"))
            .FlowDirection(FlowDirection.RightToLeft).AutomationId("rtl"));
        await Ship.Settle();
        var nodes = Ship.Walk((IVisualTreeElement)holder[0]).Select(w => w.Node).ToList();
        var anchored = Ship.Find(nodes, "anchored")!;
        var named = Ship.Find(nodes, "named")!;
        var hidden = Ship.Find(nodes, "hidden")!;
        var excluded = Ship.Find(nodes, "excluded")!;
        Ship.Check(Platform.IsRightToLeft(anchored), "flow: a right-to-left page's anchored Controls label is laid out right to left", Platform.Describe(anchored));
        Ship.Check(!Platform.IsHidden(named), "a named label is in the platform's accessibility tree (the hidden check's positive control)", Platform.Describe(named));
        Ship.Check(Platform.IsHidden(hidden), ".AccessibilityHidden() hides the view from the platform's accessibility tree", Platform.Describe(hidden));
        Ship.Check(Platform.IsExcluded(excluded), ".ExcludedWithChildren() hides the layout and its subtree", Platform.Describe(excluded));
        page.FlowDirection = FlowDirection.MatchParent;
        root.Unmount();
        host.Remove(holder);
    }

    // Spec 906 §7.4.2: a page's menu bar through the packed package (NativeAOT included): Reactor's host is installed on
    // the app delegate's class, nothing reports a failure, and a command with an unknown token is harmless.
    private static async Task MenuBarAsync(ContentPage page)
    {
        var failures = new MenuBarListener();
        System.Diagnostics.Trace.Listeners.Add(failures);
        try
        {
            var ran = 0;
            Page? menuPage = null;
            var root = new ReactorRoot(DirectHandlers.CreateRegistry(), new Ship.DispatcherScheduler(page.Dispatcher), native => menuPage = native as Page);
            root.Render(Page("menus", Label("menu bar")).MenuBar(Menu("Ship", MenuItem("Run", () => ran++) with
            {
                KeyboardAccelerators = [Accelerator("K", KeyboardAcceleratorModifiers.Cmd | KeyboardAcceleratorModifiers.Shift)],
            })));
            await Ship.Settle();
            var items = menuPage?.MenuBarItems.Count ?? -1;
#if IOS || MACCATALYST
            var selector = new ObjCRuntime.Selector("reactorMenuCommand:");
            var appDelegate = UIKit.UIApplication.SharedApplication.Delegate as Foundation.NSObject;
            var responds = appDelegate?.RespondsToSelector(selector) == true;
            // Attached: the window shows the page (MAUI's menu bar follows the window's page, not a modal), so MAUI builds
            // its menu bar through Reactor's host where the platform has one (the iPad, the Mac).
            var builds = AppDelegate.BuildMenuCount;
            var window = page.Window!;
            window.Page = menuPage;
            UIKit.UICommand? command = null;
            for (var i = 0; i < 50 && command is null; i++)
            {
                await Task.Delay(100);
                command = AppDelegate.LastCommands.FirstOrDefault(c => c.Title == "Run");
            }
            var token = (command?.PropertyList as Foundation.NSString)?.ToString();
            if (command is not null && responds)
                appDelegate!.PerformSelector(selector, command, 0);
            await Ship.Settle();
            var ranValid = ran;
            if (responds)
                appDelegate!.PerformSelector(selector, UIKit.UICommand.Create("unknown", null, selector, new Foundation.NSString("rx:unknown")), 0);
            await Ship.Settle();
            var detail = $"{items} menus; builds +{AppDelegate.BuildMenuCount - builds} ({AppDelegate.BuildMenuCount} since launch); command {(command is null ? "none" : $"{command.Action?.Name} [{token}] {(command as UIKit.UIKeyCommand)?.ModifierFlags} '{(command as UIKit.UIKeyCommand)?.Input}'")}; responds {responds}; the valid command ran {ranValid}, after the unknown {ran}; [{string.Join(" | ", failures.Messages)}]";
            Ship.Check(items == 1 && responds && failures.Messages.Count == 0 && ran == ranValid,
                "menu bar: installed with Reactor's host on the app delegate, no failure reported, an unknown token runs nothing", detail);
            var pad = UIKit.UIDevice.CurrentDevice.UserInterfaceIdiom == UIKit.UIUserInterfaceIdiom.Pad;
            var active = UIKit.UIApplication.SharedApplication.ConnectedScenes.OfType<UIKit.UIWindowScene>()
                .Any(s => s.ActivationState == UIKit.UISceneActivationState.ForegroundActive);
            if (command is not null)
                Ship.Check(command.Action?.Name == "reactorMenuCommand:" && token?.StartsWith("rx:", StringComparison.Ordinal) == true
                        && (command as UIKit.UIKeyCommand)?.Input?.ToString() is "k" or "K" && ranValid == 1,
                    "menu bar: Reactor's item is a native command on Reactor's selector with its token and accelerator, and dispatching it runs its callback (the positive control)", detail);
            else if (!active)
                Ship.Skip("menu bar: Reactor's native command and its dispatch", $"PENDING-MANUAL: the app couldn't become active (no foreground-active scene, so no menu build); {detail}");
            // The premise, explicit: an iPhone or iPad builds its main menu only at hardware-keyboard events (measured: none
            // in a run without them, two once Left-Shift HID events arrive, then the dispatch passes). Without a build
            // there is nothing to dispatch: skipped with the reason, and that coverage rests on the iPad's device fixture
            // Desktop_MenuBar_Lifecycles (and on a leg run with keyboard events). A build without Reactor's command fails.
            else if (OperatingSystem.IsMacCatalyst())
                Ship.Skip("menu bar: Reactor's native command and its dispatch",
                    $"Mac Catalyst: the root menu this leg reads after the build holds no Reactor command (as before PR #28's review, when this branch was the iPad's); the Mac's Desktop_MenuBar_Lifecycles dispatches it; {detail}");
            else if (AppDelegate.BuildMenuCount == 0)
                Ship.Skip("menu bar: Reactor's native command and its dispatch",
                    $"premise not met: UIKit built no main menu in this run ({(pad ? "iPadOS" : "iOS")} builds it at hardware-keyboard events, which this leg didn't get); covered by the iPad's Desktop_MenuBar_Lifecycles; {detail}");
            else
                Ship.Check(false, "menu bar: Reactor's item is a native command on Reactor's selector with its token and accelerator, and dispatching it runs its callback (the positive control)", detail);
            window.Page = page;
            await Ship.Settle();
#else
            Ship.Check(items == 1 && failures.Messages.Count == 0, "menu bar: a page declares one (inert on this platform), no failure reported",
                $"{items} menus; [{string.Join(" | ", failures.Messages)}]");
#endif
            root.Unmount();
        }
        finally
        {
            System.Diagnostics.Trace.Listeners.Remove(failures);
        }
    }

    private sealed class MenuBarListener : System.Diagnostics.TraceListener
    {
        public List<string> Messages { get; } = [];
        public override void Write(string? message) { }
        public override void WriteLine(string? message)
        {
            if (message?.Contains("menu bar isn't installed", StringComparison.Ordinal) == true) Messages.Add(message);
        }
    }

    // Spec 906 §3.7: a pointer, a pan and a drag source through the packed package, on the direct registry.
    private static async Task InteractionAsync(ContentPage page, MauiGrid host)
    {
        var holder = new MauiGrid();
        host.Add(holder);
        var root = new ReactorRoot(DirectHandlers.CreateRegistry(), new Ship.DispatcherScheduler(page.Dispatcher), native =>
        {
            holder.Clear();
            if (native is IView view) holder.Add(view);
        });
        PanGesture? last = null;
        root.Render(VStack(8,
                Label("interactive").AutomationId("interactive")
                    .OnPointerEntered(static (_, _) => { })
                    .OnPan((PanGesture g) => last = g, minimumDistance: 4, axis: PanAxis.Horizontal)
                    .OnDragStart(() => DragData.Typed(1), DragOperations.Copy)
                    .OnDrop<LabelElement, int>(static _ => { }))
            .AutomationId("interaction"));
        await Ship.Settle();
        var nodes = Ship.Walk((IVisualTreeElement)holder[0]).Select(w => w.Node).ToList();
        var view = Ship.Find(nodes, "interactive") as View;
        var kinds = view?.GestureRecognizers.Select(r => r.GetType().Name).ToList() ?? [];
        Ship.Check(view is MauiLabel && kinds.Contains(nameof(PointerGestureRecognizer)) && kinds.Contains(nameof(PanGestureRecognizer))
                && kinds.Contains(nameof(DragGestureRecognizer)) && kinds.Contains(nameof(DropGestureRecognizer)),
            "interaction: a pointer, a pan, a drag source and a drop target render a Controls view with MAUI's recognizers", string.Join(",", kinds));
        var native = Platform.Recognizers(view);
        // Apple lists the native recognizers and interactions; Android has no public read of a view's touch and drag
        // listeners, so the claim there is only that the native exists (the device fixtures drive real input).
        var attached = OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst()
            ? native.Contains("UIPanGestureRecognizer", StringComparison.Ordinal) && native.Contains("UIDragInteraction", StringComparison.Ordinal)
                && native.Contains("UIDropInteraction", StringComparison.Ordinal)
            : native.Length > 0;
        Ship.Check(attached, OperatingSystem.IsAndroid()
            ? "interaction: the Controls view has a native (Android: its listeners have no public read)"
            : "interaction: the platform attached the pan recognizer and the drag and drop interactions", native);
        _ = last;
        root.Unmount();
        host.Remove(holder);

        // Spec 906 §7 (4e-2): a context flyout and a tooltip; Apple's context menu is Reactor's own interaction.
        var deskHolder = new MauiGrid();
        host.Add(deskHolder);
        var desk = new ReactorRoot(DirectHandlers.CreateRegistry(), new Ship.DispatcherScheduler(page.Dispatcher), native =>
        {
            deskHolder.Clear();
            if (native is IView v) deskHolder.Add(v);
        });
        desk.Render(VStack(Label("menu").AutomationId("menu").ToolTip("a tip")
            .WithContextFlyout(MenuItems(MenuItem("Copy", static () => { }), MenuSubItem("File", MenuItem("42", static () => { }))))));
        await Ship.Settle();
        var deskNodes = Ship.Walk((IVisualTreeElement)deskHolder[0]).Select(w => w.Node).ToList();
        var menuView = Ship.Find(deskNodes, "menu");
        var tipText = menuView is BindableObject tipped ? ToolTipProperties.GetText(tipped) as string : (menuView as IToolTipElement)?.ToolTip?.Content as string;
        var menuNative = Platform.Recognizers(menuView);
        var menuAttached = OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst()
            ? menuNative.Contains("UIContextMenuInteraction", StringComparison.Ordinal)
            : menuView is View { GestureRecognizers: var gestures } && gestures.Any(g => g is LongPressGestureRecognizer);
        Ship.Check(tipText == "a tip" && menuAttached, OperatingSystem.IsAndroid()
            ? "desktop: the tooltip reads back; the context flyout rides MAUI's long press"
            : "desktop: the tooltip reads back; the context menu is a context-menu interaction on the view", $"'{tipText}'; {menuNative}");
        desk.Unmount();
        host.Remove(deskHolder);
    }

    private sealed record HostedProps(string Text);

    private sealed class Greeter : Component
    {
        public override Element Render() => Label($"{UseService<ShipGreeting>().Text} from a service").AutomationId("greeter");
    }

    private sealed class ShipBehavior : Behavior<View>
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

    // Spec 907 §3 (4f-1): XamlHost's factory and instance forms, .OnMount/.OnUnmount, and UseService through the window's
    // services, on the direct registry.
    private static async Task InteropAsync(ContentPage page, MauiGrid host)
    {
        var holder = new MauiGrid();
        host.Add(holder);
        var root = new ReactorRoot(DirectHandlers.CreateRegistry(), new Ship.DispatcherScheduler(page.Dispatcher), native =>
        {
            holder.Clear();
            if (native is IView v) holder.Add(v);
        });
        var scope = new ServiceScope(page.Handler!.MauiContext!.Services, "page");
        int mounts = 0, unmounts = 0;
        var owned = new MauiLabel { Text = "the app's own", AutomationId = "owned" };
        var behavior = new ShipBehavior();
        Element Tree(string text, bool showOwned) => ReactorServices.Scope.Provide(scope, VStack(8,
            XamlHost(new HostedProps(text), static _ => new Microsoft.Maui.Controls.Entry { AutomationId = "hosted" }, static (e, p) => e.Text = p.Text)
                .OnMount(_ => mounts++).OnUnmount(_ => unmounts++)
                // Spec 907 §4.1 (4f-2): a behavior through .Behavior, once per native, updated in place.
                .Behavior(() => behavior, b => b.Text = text),
            showOwned ? XamlHost(owned) : null,
            Component<Greeter>(),
            // Spec 907 §4.2 (4f-2): MAUI's HybridWebView through the element, trimmed and NativeAOT-published.
            HybridWebView("wwwroot").Height(40).AutomationId("hybrid")));
        root.Render(Tree("v1", showOwned: true));
        await Ship.Settle();
        var nodes = Ship.Walk((IVisualTreeElement)holder[0]).Select(w => w.Node).ToList();
        var hosted = Ship.Find(nodes, "hosted") as Microsoft.Maui.Controls.Entry;
        Ship.Check(hosted is { Text: "v1", Handler: not null } && mounts == 1 && owned is { Handler: not null, Parent: not null },
            "interop: XamlHost mounts a factory's view with its props and the app's own instance", $"'{hosted?.Text}', mounts {mounts}, owned parent {owned.Parent?.GetType().Name}");
        Ship.Check(Ship.Find(nodes, "greeter") is ILabel { Text: "hello from a service" },
            "interop: UseService reads the window's services", (Ship.Find(nodes, "greeter") as ILabel)?.Text ?? "no label");
        Ship.Check(Ship.Find(nodes, "hybrid") is HybridWebView { Handler: not null },
            "interop: the HybridWebView element mounts MAUI's HybridWebView with its handler", Ship.Find(nodes, "hybrid")?.GetType().Name ?? "none");
        root.Render(Tree("v2", showOwned: false));
        await Ship.Settle();
        Ship.Check(hosted is { Text: "v2" } && mounts == 1 && owned is { Parent: null, Handler: not null },
            "interop: a props change updates the hosted view in place (OnMount once); a removed app-owned view is detached, never released",
            $"'{hosted?.Text}', mounts {mounts}, owned parent {owned.Parent?.GetType().Name}, handler {owned.Handler is not null}");
        Ship.Check(behavior is { Attached: 1, Text: "v2" } && hosted is { Behaviors.Count: 1 },
            "interop: .Behavior attaches once and updates the behavior in place", $"attached {behavior.Attached}, text '{behavior.Text}'");
        root.Unmount();
        await Ship.Settle();
        Ship.Check(unmounts == 1 && hosted is { Handler: null },
            "interop: unmount runs OnUnmount once and releases the factory's view", $"unmounts {unmounts}, handler {hosted?.Handler is not null}");
        Ship.Check(behavior.Detached == 1 && hosted is { Behaviors.Count: 0 },
            "interop: unmount detaches the view's behavior", $"detached {behavior.Detached}");
        owned.Handler?.DisconnectHandler();
        host.Remove(holder);
    }

    // The platform's own reads of direction and inclusion.
    private static class Platform
    {
        public static bool IsRightToLeft(IView view) =>
#if IOS || MACCATALYST
            view.Handler?.PlatformView is UIKit.UIView v && v.EffectiveUserInterfaceLayoutDirection == UIKit.UIUserInterfaceLayoutDirection.RightToLeft;
#elif ANDROID
            view.Handler?.PlatformView is Android.Views.View v && v.LayoutDirection == Android.Views.LayoutDirection.Rtl;
#else
            false;
#endif

        public static bool IsHidden(IView view) =>
#if IOS || MACCATALYST
            view.Handler?.PlatformView is UIKit.UIView v && (!v.IsAccessibilityElement || v.AccessibilityElementsHidden);
#elif ANDROID
            view.Handler?.PlatformView is Android.Views.View v && !v.IsImportantForAccessibility;
#else
            false;
#endif

        public static bool IsExcluded(IView view) =>
#if IOS || MACCATALYST
            view.Handler?.PlatformView is UIKit.UIView v && v.AccessibilityElementsHidden;
#elif ANDROID
            view.Handler?.PlatformView is Android.Views.View v && v.ImportantForAccessibility == Android.Views.ImportantForAccessibility.NoHideDescendants;
#else
            false;
#endif

        /// <summary>The native recognizers and interactions (Apple), or the drag-and-touch listeners' traces (Android).</summary>
        public static string Recognizers(IView? view)
        {
#if IOS || MACCATALYST
            if (view?.Handler is not IViewHandler handler || (handler.ContainerView ?? handler.PlatformView) is not UIKit.UIView v) return "";
            return string.Join(",", (v.GestureRecognizers ?? []).Select(r => r.GetType().Name).Concat(v.Interactions.Select(i => i.GetType().Name)));
#elif ANDROID
            return view?.Handler?.PlatformView is Android.Views.View v ? $"android {v.GetType().Name}" : "";
#else
            return view is null ? "" : "headless";
#endif
        }

        public static string Describe(IView view) =>
#if IOS || MACCATALYST
            view.Handler?.PlatformView is UIKit.UIView v ? $"{v.SemanticContentAttribute}/{v.EffectiveUserInterfaceLayoutDirection}, element {v.IsAccessibilityElement}, hidden {v.AccessibilityElementsHidden}" : "no native";
#elif ANDROID
            view.Handler?.PlatformView is Android.Views.View v ? $"{v.LayoutDirection}, importance {v.ImportantForAccessibility}" : "no native";
#else
            "-";
#endif
    }

    // Spec 905 §3: an implicit animation (.Animate) and an exit transition, through the package's global aliases.
    private static Element Animated(double opacity, bool leaving) => VStack(8,
        Label("animated").AutomationId("animated").Opacity(opacity).Animate(Curve.Linear(300)),
        leaving ? Label("leaving").AutomationId("leaving").Transition(Transition.Fade + Transition.Slide(Edge.Left), Curve.Linear(300)) : null,
        Label("after").AutomationId("after"));

    private static async Task AnimationsAsync(ContentPage page, MauiGrid host)
    {
        var holder = new MauiGrid();
        host.Add(holder);
        var root = new ReactorRoot(DirectHandlers.CreateRegistry(), new Ship.DispatcherScheduler(page.Dispatcher), native =>
        {
            holder.Clear();
            if (native is IView view) holder.Add(view);
        });
        root.Render(Animated(1, leaving: true));
        await Ship.Settle();
        var stack = (IVisualTreeElement)holder[0];
        var animated = (IView)Ship.Find(Ship.Walk(stack).Select(w => w.Node), "animated")!;
        // With the platform's animations off (reduced motion), MAUI lands every tween at once: the midway read is skipped.
        var motion = (page.Handler?.MauiContext?.Services.GetService(typeof(Microsoft.Maui.Animations.IAnimationManager)) as Microsoft.Maui.Animations.IAnimationManager)?.Ticker.SystemEnabled ?? true;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        root.Render(Animated(0.2, leaving: false));
        await Task.Delay(120);
        var midway = animated.Opacity;
        var readAt = clock.ElapsedMilliseconds;
        var exiting = Ship.Find(Ship.Walk(stack).Select(w => w.Node), "leaving") is not null;
        await Task.Delay(700);
        var leftAfter = Ship.Find(Ship.Walk(stack).Select(w => w.Node), "leaving") is null;
        // Judged by when the read actually happened: a busy machine can read it after the 300 ms tween has ended.
        if (!motion || readAt >= 280)
            Ship.Skip("animations: .Animate tweens a change", motion ? $"the midway read came at {readAt} ms, after the tween" : "the platform's animations are off");
        else
            Ship.Check(midway is > 0.21 and < 0.99, "animations: .Animate tweens a change", $"{midway:0.##} at {readAt} ms");
        Ship.Check(Math.Abs(animated.Opacity - 0.2) < 1e-6, "animations: .Animate ends at the declared value", $"{animated.Opacity:0.##} at the end");
        Ship.Check((exiting || !motion) && leftAfter,
            "animations: an exit .Transition keeps the view during its exit and removes it after", $"during {exiting}, gone after {leftAfter}");
        root.Unmount();
        host.Remove(holder);
    }
}
