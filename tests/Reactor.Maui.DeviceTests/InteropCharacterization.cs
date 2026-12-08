using System.Reflection;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CButton = Microsoft.Maui.Controls.Button;
using CContentView = Microsoft.Maui.Controls.ContentView;
using CEntry = Microsoft.Maui.Controls.Entry;
using CGrid = Microsoft.Maui.Controls.Grid;
using CLabel = Microsoft.Maui.Controls.Label;
using CWebView = Microsoft.Maui.Controls.WebView;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 907 §2 (4f): characterizations of hosting MAUI views inside Reactor and Reactor inside MAUI, the app's services,
// and behaviors, before 4f is designed. They log what they measure (N-, V-, S-, B-, L-rows) and assert only that each
// instrument works. On demand: REACTOR_DEVICE_TEST_FILTER=Characterize_Iop. The rows that need third-party libraries
// (InteropCharacterization.Libraries.cs) compile only in a ReactorInterop=true build.
//
// Where Reactor has no API yet, a prototype in this assembly performs the step: ProtoNative is a ControlDescriptor over a
// factory (what Native<TView> would be built on), ProtoReactorView a ContentView that owns a ReactorRoot (what ReactorView
// would be). Both are labelled prototypes in the logs.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> InteropCharacterizationFixtures() =>
    [
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_N1_Lifecycle [{v}]", c => IopLifecycle(c, v), 120, OnDemand: true)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_N2_HeldInstance [{v}]", c => IopHeldInstance(c, v), 150, OnDemand: true)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_N7_MovedInstanceCovered [{v}]", c => IopMovedCovered(c, v), 120, OnDemand: true)),
        .. new[] { "native", "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_N8_WindowPageSwap [{v}]", c => IopPageSwap(c, v), 120, OnDemand: true)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_N3_Measure [{v}]", c => IopMeasure(c, v), 120, OnDemand: true)),
        .. new[] { "fresh", "reuse" }.Select(v => new Fixture($"Characterize_Iop_N4_Cells [{v}]", c => IopCells(c, v), 180, OnDemand: true)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_N5_LogicalTree [{v}]", c => IopLogical(c, v), 120, OnDemand: true)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_N6_Modifiers [{v}]", c => IopModifiers(c, v), 90, OnDemand: true)),
        new("Characterize_Iop_V1_ReactorViewSizing", IopViewSizing, 120, OnDemand: true),
        new("Characterize_Iop_V2_ReactorViewLifecycle", IopViewLifecycle, 150, OnDemand: true),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_V3_Nesting [{v}]", c => IopNesting(c, v), 120, OnDemand: true)),
        new("Characterize_Iop_S1_Services", IopServices, 60, OnDemand: true),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_B1_BehaviorAttach [{v}]", c => IopBehaviorAttach(c, v), 150, OnDemand: true)),
        new("Characterize_Iop_B1b_BehaviorCells", IopBehaviorCells, 180, OnDemand: true),
        new("Characterize_Iop_L1_HotReload", IopHotReload, 60, OnDemand: true),
        .. InteropLibraryFixtures(),
        .. InteropRev1Fixtures(),
    ];

    private static void IopDump(string title, List<string> log) => A11yDump(title, log);

    /// <summary>Waits for <paramref name="condition"/>; false after <paramref name="timeoutMs"/> (for rows that log a timeout as a result).</summary>
    private static async Task<bool> IopWaitQuietly(FixtureContext c, Func<bool> condition, int timeoutMs)
    {
        try { await c.WaitFor(condition, "condition", timeoutMs); return true; }
        catch (CheckFailedException) { return false; }
    }

    private static ElementHandlerRegistry IopRegistry(string variant)
    {
        var registry = variant == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();
        registry.Register(ProtoNative.Descriptor());
        return registry;
    }

    // ── Prototypes ─────────────────────────────────────────────────────────

    /// <summary>
    /// PROTOTYPE of Native&lt;TView&gt;: a view created by <see cref="Create"/> at mount, <see cref="Update"/> run on every update
    /// (WinUI XamlHost's updater semantics). Built on the public ControlDescriptor, so the element's modifiers apply.
    /// </summary>
    internal sealed record ProtoNative(Func<View> Create, Action<View>? Update = null) : ViewElement
    {
        public static ControlDescriptor<ProtoNative, View> Descriptor() =>
            new ControlDescriptor<ProtoNative, View>(static e => e.Create())
                .OneWay(static e => e, static (view, e) => e.Update?.Invoke(view));
    }

    /// <summary>A ContentView that logs MAUI's lifecycle: parent, handler, loaded, unloaded.</summary>
    internal sealed class LifeProbe : CContentView
    {
        private readonly List<string> _log;
        private readonly string _name;
        private static readonly Dictionary<object, int> Ids = new(ReferenceEqualityComparer.Instance);

        public LifeProbe(List<string> log, string name, View? content = null)
        {
            _log = log;
            _name = name;
            Content = content ?? new CLabel { Text = name, BackgroundColor = MColors.LightYellow };
            Loaded += (_, _) => _log.Add($"{_name}:Loaded");
            Unloaded += (_, _) => _log.Add($"{_name}:Unloaded");
            HandlerChanging += (_, e) => _log.Add($"{_name}:HandlerChanging({IdOf(e.OldHandler)}→{IdOf(e.NewHandler)})");
        }

        public int HandlerChanges { get; private set; }

        protected override void OnHandlerChanged()
        {
            base.OnHandlerChanged();
            HandlerChanges++;
            _log.Add($"{_name}:Handler={IdOf(Handler)} pv={IdOf(Handler?.PlatformView)}");
        }

        protected override void OnParentSet()
        {
            base.OnParentSet();
            _log.Add($"{_name}:Parent={Parent?.GetType().Name ?? "null"}");
        }

        public static string IdOf(object? o)
        {
            if (o is null) return "null";
            lock (Ids)
            {
                if (!Ids.TryGetValue(o, out var id)) Ids[o] = id = Ids.Count + 1;
                return $"#{id}";
            }
        }
    }

    private static string IopTake(List<string> log)
    {
        var s = log.Count == 0 ? "[]" : "[" + string.Join(", ", log) + "]";
        log.Clear();
        return s;
    }

    // ── N1: a factory-created view's lifecycle under Reactor's layouts ─────

    /// <summary>
    /// N1: ProtoNative's factory view (a LifeProbe) in a Reactor stack: mount, an equal re-render, a keyed move inside the
    /// stack, a move to another parent, removal. What MAUI reports at each step, and whether Reactor disconnected it.
    /// </summary>
    private static async Task IopLifecycle(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
            var creates = 0;
            var updates = 0;
            LifeProbe? made = null;
            Element Probe(string key) => new ProtoNative(() => { creates++; return made = new LifeProbe(events, "P"); }, _ => updates++) { Key = key };
            Element Tree(int phase) => phase switch
            {
                0 or 1 => VStack(8, Label("above").AutomationId("n1-above"), Probe("p"), Label("below")),
                2 => VStack(8, Label("above").AutomationId("n1-above"), Label("below"), Probe("p")),
                3 => VStack(8, Label("above").AutomationId("n1-above"), Label("below"), VStack(Probe("p"))),
                _ => VStack(8, Label("above").AutomationId("n1-above"), Label("below")),
            };
            c.Show(Tree(0), IopRegistry(variant));
            await Loaded<IView>(c, "n1-above");
            await c.Settle(400);
            var first = made;
            log.Add($"mount: creates {creates} updates {updates} events {IopTake(events)}");
            log.Add($"  parent chain: {IopParents(first)}; IsLoaded {first?.IsLoaded}; Window {(first?.Window is null ? "null" : "set")}; MauiContext same as window's: {ReferenceEquals(first?.Handler?.MauiContext?.Services, c.Window.Handler?.MauiContext?.Services)}");
            c.Render(Tree(1));
            await c.Settle(300);
            log.Add($"equal re-render: creates {creates} updates {updates} events {IopTake(events)}");
            c.Render(Tree(2));
            await c.Settle(400);
            log.Add($"keyed move within the stack: creates {creates} same instance {ReferenceEquals(first, made)} events {IopTake(events)} handler {LifeProbe.IdOf(first?.Handler)}");
            c.Render(Tree(3));
            await c.Settle(600);
            log.Add($"move to another parent (remount): creates {creates} new instance {!ReferenceEquals(first, made)} events {IopTake(events)}; old handler {LifeProbe.IdOf(first?.Handler)}");
            var second = made;
            c.Render(Tree(4));
            await c.Settle(800);
            log.Add($"removed: events {IopTake(events)}; handler now {LifeProbe.IdOf(second?.Handler)}; parent {second?.Parent?.GetType().Name ?? "null"}");
            Check(creates >= 2, "the factory ran for the mount and the remount");
        }
        finally
        {
            IopDump($"N1 lifecycle [{variant}]", log);
        }
    }

    private static string IopParents(Microsoft.Maui.Controls.Element? e)
    {
        var names = new List<string>();
        for (var p = e?.Parent; p is not null && names.Count < 6; p = p.Parent) names.Add(p.GetType().Name);
        return names.Count == 0 ? "(none)" : string.Join(" < ", names);
    }

    // ── N2: an app-held instance shown, removed and shown again ────────────

    /// <summary>
    /// N2: the same app-held view (a WebView, whose page load shows a reconnect; and a LifeProbe) shown by Reactor, removed,
    /// shown again; then moved between two parents in one render; then with HandlerDisconnectPolicy.Manual.
    /// </summary>
    private static async Task IopHeldInstance(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
            var navigated = 0;
            var web = new CWebView { Source = new HtmlWebViewSource { Html = "<html><body><h1>held</h1></body></html>" }, HeightRequest = 120, WidthRequest = 240 };
            web.Navigated += (_, _) => navigated++;
            var probe = new LifeProbe(events, "H");
            Element Tree(bool show, bool second = false) => VStack(8,
                Label("n2").AutomationId("n2-top"),
                VStack(show && !second ? new ProtoNative(() => probe) { Key = "h" } : null,
                       show && !second ? new ProtoNative(() => web) { Key = "w" } : null).AutomationId("n2-a"),
                VStack(show && second ? new ProtoNative(() => probe) { Key = "h" } : null).AutomationId("n2-b"));
            c.Show(Tree(true), IopRegistry(variant));
            await Loaded<IView>(c, "n2-top");
            await c.WaitFor(() => navigated >= 1, "the WebView's first load", 8000);
            await c.Settle(300);
            var webPv1 = web.Handler?.PlatformView;
            log.Add($"shown: navigated {navigated}; probe events {IopTake(events)}; web handler {LifeProbe.IdOf(web.Handler)} pv {LifeProbe.IdOf(webPv1)}");
            c.Render(Tree(false));
            await c.Settle(800);
            log.Add($"removed: probe events {IopTake(events)}; web handler {LifeProbe.IdOf(web.Handler)}");
            c.Render(Tree(true));
            await c.Settle(300);
            await c.WaitFor(() => navigated >= 2, "a second load after the reattach", 6000).ContinueWith(_ => { });
            log.Add($"shown again (same instances): navigated {navigated} (a reload means the platform view was recreated); probe events {IopTake(events)}; web handler {LifeProbe.IdOf(web.Handler)} pv {LifeProbe.IdOf(web.Handler?.PlatformView)} same pv {ReferenceEquals(webPv1, web.Handler?.PlatformView)}");
            // The same instance moves from one parent to another in one render: Reactor mounts the new node and unmounts the old.
            Exception? moveError = null;
            try
            {
                c.Render(Tree(true, second: true));
                await c.Settle(900);
            }
            catch (Exception ex) { moveError = ex; }
            var inB = c.TryFind<VerticalStackLayout>(v => v.AutomationId == "n2-b");
            var bNative = inB?.Handler?.PlatformView;
            log.Add($"moved between parents in one render: error {moveError?.GetType().Name ?? "none"} {moveError?.Message}; probe events {IopTake(events)}; " +
                $"probe parent {probe.Parent?.GetType().Name ?? "null"}; handler {LifeProbe.IdOf(probe.Handler)}; in n2-b's children {inB?.Children.Contains(probe)}; " +
                $"platform parent is n2-b's native {IopPlatformParentIs(probe, bNative)}; unhandled {c.UnhandledErrors.Count}");
            // Manual policy: Reactor's release skips the disconnect, so the platform view survives a removal.
            c.Render(Tree(false));
            await c.Settle(600);
            IopTake(events);
            var manual = new CWebView { Source = new HtmlWebViewSource { Html = "<html><body><h1>manual</h1></body></html>" }, HeightRequest = 120, WidthRequest = 240 };
            HandlerProperties.SetDisconnectPolicy(manual, HandlerDisconnectPolicy.Manual);
            var manualNav = 0;
            manual.Navigated += (_, _) => manualNav++;
            Element Manual(bool show) => VStack(Label("n2m").AutomationId("n2m"), show ? new ProtoNative(() => manual) { Key = "m" } : null);
            c.Render(Manual(true));
            await c.WaitFor(() => manualNav >= 1, "the manual WebView's load", 8000);
            var mpv = manual.Handler?.PlatformView;
            c.Render(Manual(false));
            await c.Settle(800);
            var afterRemove = manual.Handler is null ? "disconnected" : "connected";
            c.Render(Manual(true));
            await c.Settle(1500);
            log.Add($"Manual policy: after removal {afterRemove}; shown again: navigated {manualNav}; same platform view {ReferenceEquals(mpv, manual.Handler?.PlatformView)}");
            Check(navigated >= 1, "the WebView instrument loaded");
        }
        finally
        {
            IopDump($"N2 held instance [{variant}]", log);
        }
    }

    /// <summary>
    /// N7: an app-held instance moved between two Reactor parents in one render (N2), inside a ReactorPage on a
    /// NavigationPage; then a page pushed over it (MAUI unloads the covered page without disconnecting it, V2) and popped.
    /// Does the move leave a disconnect deferred to an Unloaded that now reaches the live instance?
    /// </summary>
    private static async Task IopMovedCovered(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var events = new List<string>();
        ReactorPage? page = null;
        try
        {
            var probe = new LifeProbe(events, "M");
            var control = new LifeProbe(events, "C");
            Element Tree(bool second) => VStack(8,
                Label("n7").AutomationId("n7-top"),
                VStack(!second ? new ProtoNative(() => probe) { Key = "m" } : null, new ProtoNative(() => control) { Key = "c" }),
                VStack(second ? new ProtoNative(() => probe) { Key = "m" } : null));
            page = new ReactorPage(Tree(false), IopRegistry(variant));
            var nav = new NavigationPage(page);
            c.Pages.Set(nav);
            await c.WaitFor(() => probe.Handler is not null && control.Handler is not null, "both probes to connect");
            await c.Settle(300);
            IopTake(events);
            page.Render(Tree(true));
            await c.Settle(600);
            var moved = probe.Handler;
            log.Add($"moved: events {IopTake(events)}; handler {LifeProbe.IdOf(moved)}");
            await nav.PushAsync(new ContentPage { Content = new CLabel { Text = "cover" } }, false);
            await c.Settle(800);
            log.Add($"covered: events {IopTake(events)}; moved probe handler {LifeProbe.IdOf(probe.Handler)}; unmoved control handler {LifeProbe.IdOf(control.Handler)}");
            await nav.PopAsync(false);
            await c.Settle(800);
            log.Add($"uncovered: events {IopTake(events)}; moved probe handler {LifeProbe.IdOf(probe.Handler)} (disconnected while mounted: {probe.Handler is null || !ReferenceEquals(probe.Handler, moved)}); control {LifeProbe.IdOf(control.Handler)}");
            Check(control.Handler is not null, "the unmoved control stayed connected (the cover alone disconnects nothing)");
        }
        finally
        {
            page?.Unmount();
            IopDump($"N7 moved instance covered [{variant}]", log);
        }
    }

    /// <summary>
    /// N8: a page holding a tree (plain MAUI, or a ReactorPage on either registry) replaced as the window's page and then shown
    /// again. MAUI disconnects a replaced page's handlers when it unloads (Window.cs 761–768). Are the views reconnected when
    /// the page returns, and can Reactor then remove a child?
    /// </summary>
    private static async Task IopPageSwap(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var events = new List<string>();
        ReactorPage? reactorPage = null;
        try
        {
            var probe = new LifeProbe(events, "S");
            var sibling = new CLabel { Text = "sibling", AutomationId = "n8-sibling" };
            Page page;
            Element Tree(bool withProbe) => VStack(8, Label("n8").AutomationId("n8-top"), withProbe ? new ProtoNative(() => probe) { Key = "s" } : null, new ProtoNative(() => sibling) { Key = "x" });
            VerticalStackLayout? nativeStack = null;
            if (variant == "native")
            {
                nativeStack = new VerticalStackLayout { Children = { new CLabel { Text = "n8", AutomationId = "n8-top" }, probe, sibling } };
                page = new ContentPage { Content = nativeStack };
            }
            else page = reactorPage = new ReactorPage(Tree(true), IopRegistry(variant));
            c.Pages.Set(page);
            await c.WaitFor(() => probe.Handler is not null && sibling.Handler is not null, "the views to connect");
            await c.Settle(300);
            IopTake(events);
            // The tree's own first label: a direct view on the direct registry. Is it disconnected with the page?
            var top = c.Find<IView>(v => v.AutomationId == "n8-top");
            var topHandler = top.Handler;
            c.Pages.Set(new ContentPage { Content = new CLabel { Text = "elsewhere" } });
            await c.Settle(1000);
            log.Add($"replaced: events {IopTake(events)}; probe handler {LifeProbe.IdOf(probe.Handler)}, sibling handler {LifeProbe.IdOf(sibling.Handler)}, page handler {LifeProbe.IdOf(page.Handler)}; " +
                $"the tree's label ({top.GetType().Name}) handler {(top.Handler is null ? "null" : ReferenceEquals(top.Handler, topHandler) ? "the same, still connected" : "another")}");
            c.Pages.Set(page);
            await c.Settle(1000);
            log.Add($"shown again: events {IopTake(events)}; probe handler {LifeProbe.IdOf(probe.Handler)}, sibling handler {LifeProbe.IdOf(sibling.Handler)}; sibling on screen {(sibling.Handler is null ? "no" : Platform.WindowFrame(sibling).ToString())}");
            Exception? removeError = null;
            try
            {
                if (nativeStack is not null) nativeStack.Remove(probe);
                else reactorPage!.Render(Tree(false));
                await c.Settle(500);
            }
            catch (Exception ex) { removeError = ex; }
            log.Add($"a child removed afterwards: error {removeError?.GetType().Name} {removeError?.Message}; unhandled [{string.Join("; ", c.UnhandledErrors.Select(e => e.GetType().Name + ": " + e.Message))}]");
            c.UnhandledErrors.Clear();
            Check(true, "logged");
        }
        finally
        {
            try { reactorPage?.Unmount(); } catch (Exception ex) { log.Add($"unmount: {ex.GetType().Name} {ex.Message}"); }
            IopDump($"N8 window page swap [{variant}]", log);
        }
    }

    private static bool? IopPlatformParentIs(IView view, object? parentNative)
    {
#if IOS || MACCATALYST
        var pv = view.Handler?.PlatformView as UIKit.UIView;
        var container = (view.Handler as IViewHandler)?.ContainerView as UIKit.UIView;
        var outer = container ?? pv;
        return outer is null || parentNative is null ? null : ReferenceEquals(outer.Superview, parentNative);
#elif ANDROID
        var pv = view.Handler?.PlatformView as Android.Views.View;
        var container = (view.Handler as IViewHandler)?.ContainerView as Android.Views.View;
        var outer = container ?? pv;
        return outer is null || parentNative is null ? null : ReferenceEquals(outer.Parent, parentNative);
#else
        return null;
#endif
    }

    // ── N3: measure and layout ─────────────────────────────────────────────

    /// <summary>
    /// N3: (a) a hosted label whose text the app changes outside Reactor: does the Reactor stack re-measure (the label below
    /// moves)? (b) views without an intrinsic size (GraphicsView, WebView, an empty ContentView) in a stack, a star grid row
    /// and a scroll view: their arranged sizes.
    /// </summary>
    private static async Task IopMeasure(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            var label = new CLabel { Text = "short", AutomationId = "n3-hosted" };
            c.Show(VStack(4,
                new ProtoNative(() => label),
                Label("below").AutomationId("n3-below")), IopRegistry(variant));
            var below = await Loaded<IView>(c, "n3-below");
            await c.Settle(300);
            var y0 = Platform.WindowFrame(below).Y;
            label.Text = string.Join(" ", Enumerable.Repeat("a long line of text that wraps", 8));
            await c.Settle(600);
            var y1 = Platform.WindowFrame(below).Y;
            log.Add($"(a) hosted label's text changed outside Reactor: the label below moved {y0:0} → {y1:0} (moved: {y1 > y0 + 10}); hosted size {Platform.Size(label)}");
            c.Unmount();
            await c.Settle(200);

            View Graphics() => new GraphicsView { Drawable = new IopDrawable(), BackgroundColor = MColors.LightGreen };
            View Web() => new CWebView { Source = new HtmlWebViewSource { Html = "<p>w</p>" } };
            View Empty() => new CContentView { BackgroundColor = MColors.Pink };
            var cases = new (string Name, Func<View> Make)[] { ("GraphicsView", Graphics), ("WebView", Web), ("empty ContentView", Empty) };
            foreach (var (name, make) in cases)
            {
                View? inStack = null, inStar = null, inScroll = null;
                c.Show(Grid("*,*", "*",
                    VStack(new ProtoNative(() => inStack = make()), Label("after").AutomationId("n3-after")),
                    ScrollView(VStack(new ProtoNative(() => inScroll = make()))).Grid(1, 0)), IopRegistry(variant));
                await Loaded<IView>(c, "n3-after");
                await c.Settle(500);
                var stackSize = IopSize(inStack);
                var scrollSize = IopSize(inScroll);
                var desired = inStack?.DesiredSize;
                c.Unmount();
                c.Show(Grid("*,*", "*", new ProtoNative(() => inStar = make()).Grid(1, 0), Label("top").AutomationId("n3-top")), IopRegistry(variant));
                await Loaded<IView>(c, "n3-top");
                await c.Settle(500);
                log.Add($"(b) {name}: in a stack {stackSize}, in a scroll view's stack {scrollSize}, in a star row {IopSize(inStar)} " +
                    $"(desired in stack {desired})");
                c.Unmount();
                await c.Settle(200);
            }
            Check(y0 > 0, "the frame instrument read a position");
        }
        finally
        {
            IopDump($"N3 measure [{variant}]", log);
        }
    }

    private static string IopSize(IView? view) => view?.Handler is null ? "no handler" : $"{Platform.Size(view).Width:0}x{Platform.Size(view).Height:0}";

    private sealed class IopDrawable : IDrawable
    {
        public int Draws;
        public void Draw(ICanvas canvas, RectF dirtyRect) { Draws++; canvas.FillColor = MColors.Green; canvas.FillRectangle(dirtyRect); }
    }

    // ── N4: hosted views in recycled cells ─────────────────────────────────

    /// <summary>
    /// N4: a CollectionView of 80 items, each with a ProtoNative LifeProbe-like view. Scrolled to the end and back: how
    /// many native views the factories create, how many updates they get, how many are disconnected, with and without
    /// ReuseItemTrees.
    /// </summary>
    private static async Task IopCells(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            var creates = 0;
            var updates = 0;
            var disconnects = 0;
            var live = new HashSet<View>(ReferenceEqualityComparer.Instance);
            var items = Enumerable.Range(0, 80).Select(i => $"item {i}").ToList();
            Element Cell(string item) => HStack(8,
                Label(item),
                new ProtoNative(() =>
                {
                    creates++;
                    var v = new CLabel { Text = "native " + item, BackgroundColor = MColors.LightBlue };
                    v.HandlerChanged += (_, _) => { if (v.Handler is null) { disconnects++; live.Remove(v); } else live.Add(v); };
                    return v;
                }, v => { updates++; ((CLabel)v).Text = "native " + item; }));
            var list = CollectionView(items, i => i, Cell) with { ReuseItemTrees = variant == "reuse" };
            // In a fixed grid row: a stack measures a CollectionView unconstrained, and the platform then realizes every item.
            c.Show(Grid("Auto,400", "*", Label("n4").AutomationId("n4-top"), list.Grid(1, 0)), MauiHandlers.CreateRegistry().Register(ProtoNative.Descriptor()));
            await Loaded<IView>(c, "n4-top");
            await c.Settle(800);
            log.Add($"shown: creates {creates} updates {updates} disconnects {disconnects} live {live.Count}");
            var cv = c.Find<CollectionView>();
            for (var i = 10; i < 80; i += 10)
            {
                cv.ScrollTo(i, position: ScrollToPosition.End, animate: false);
                await c.Settle(250);
            }
            await c.Settle(600);
            log.Add($"scrolled to the end: creates {creates} updates {updates} disconnects {disconnects} live {live.Count}");
            for (var i = 70; i >= 0; i -= 10)
            {
                cv.ScrollTo(i, position: ScrollToPosition.Start, animate: false);
                await c.Settle(250);
            }
            await c.Settle(600);
            log.Add($"scrolled back: creates {creates} updates {updates} disconnects {disconnects} live {live.Count}");
            c.Unmount();
            await c.Settle(1000);
            log.Add($"unmounted: disconnects {disconnects} live {live.Count}");
            Check(creates > 0, "the factory instrument counted creations");
        }
        finally
        {
            IopDump($"N4 cells [{variant}]", log);
        }
    }

    // ── N5: the logical tree a hosted view sees ────────────────────────────

    /// <summary>
    /// N5: a hosted view under a Controls stack, a direct stack, a direct grid and a scroll view: its Parent, Window,
    /// IsLoaded, an inherited BindingContext, a DynamicResource from the app's resources and an implicit style.
    /// </summary>
    private static async Task IopLogical(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var app = Application.Current!;
        var implicitStyle = new Style(typeof(IopStyledLabel)) { Setters = { new Setter { Property = CLabel.TextColorProperty, Value = MColors.Red } } };
        try
        {
            app.Resources["IopColor"] = MColors.Orange;
            app.Resources.Add(implicitStyle);
            IopStyledLabel Make(string id)
            {
                var l = new IopStyledLabel { Text = id, AutomationId = id };
                l.SetDynamicResource(VisualElement.BackgroundColorProperty, "IopColor");
                return l;
            }
            var made = new Dictionary<string, IopStyledLabel>();
            Element Host(string id) => new ProtoNative(() => made[id] = Make(id));
            c.Show(VStack(8,
                VStack(Host("n5-stack")),
                Grid("Auto", "*", Host("n5-grid")),
                ScrollView(Host("n5-scroll")).Height(60),
                ContentView(Host("n5-content"))), IopRegistry(variant));
            await Loaded<IView>(c, "n5-content");
            if (c.Window.Page is { } page) page.BindingContext = "page-context";
            await c.Settle(500);
            foreach (var (id, l) in made)
                log.Add($"{id}: parents {IopParents(l)}; Window {(l.Window is null ? "null" : "set")}; IsLoaded {l.IsLoaded}; BindingContext '{l.BindingContext}'; " +
                    $"DynamicResource {(l.BackgroundColor == MColors.Orange ? "resolved" : "unresolved " + l.BackgroundColor)}; implicit style {(l.TextColor == MColors.Red ? "applied" : "not applied")}");
            Check(made.Count == 4, "all four hosted views were created");
        }
        finally
        {
            app.Resources.Remove("IopColor");
            app.Resources.Remove(typeof(IopStyledLabel).FullName!);
            if (c.Window.Page is { } page) page.BindingContext = null;
            IopDump($"N5 logical tree [{variant}]", log);
        }
    }

    internal sealed class IopStyledLabel : CLabel { }

    // ── N6: Reactor's modifiers on a hosted view ───────────────────────────

    private static async Task IopModifiers(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            CLabel? hosted = null;
            c.Show(VStack(
                Label("ref").AutomationId("n6-ref"),
                new ProtoNative(() => hosted = new CLabel { Text = "hosted" })
                    .Margin(30, 10).Semantics(description: "hosted description").AutomationId("n6-hosted").Opacity(0.5)), IopRegistry(variant));
            var reference = await Loaded<IView>(c, "n6-ref");
            await c.Settle(400);
            var f0 = Platform.WindowFrame(reference);
            var f1 = Platform.WindowFrame(hosted!);
            log.Add($"margin: x offset {f1.X - f0.X:0} (30 expected), y gap {f1.Y - f0.Bottom:0} (10 expected); AutomationId '{hosted!.AutomationId}'; " +
                $"semantic description '{SemanticProperties.GetDescription(hosted)}'; platform accessibility label '{IopA11yLabel(hosted)}'; opacity {hosted.Opacity}");
            Check(hosted.Handler is not null, "the hosted view was connected");
        }
        finally
        {
            IopDump($"N6 modifiers [{variant}]", log);
        }
    }

    private static string? IopA11yLabel(IView view)
    {
#if IOS || MACCATALYST
        return (view.Handler?.PlatformView as UIKit.UIView)?.AccessibilityLabel;
#elif ANDROID
        return (view.Handler?.PlatformView as Android.Views.View)?.ContentDescription;
#else
        return null;
#endif
    }

    // ── V: Reactor inside MAUI ─────────────────────────────────────────────

    /// <summary>
    /// PROTOTYPE of ReactorView: a ContentView whose content is a Reactor tree. The root is created in the constructor (on the
    /// UI thread, with the view's dispatcher) and renders at once; it is unmounted only by <see cref="Unmount"/>.
    /// </summary>
    internal sealed class ProtoReactorView : CContentView
    {
        private readonly ReactorRoot _root;
        public readonly List<string> Log = [];

        public ProtoReactorView(Element element, ElementHandlerRegistry? registry = null, Window? window = null)
        {
            Log.Add($"ctor: Dispatcher {(Dispatcher is null ? "null" : Dispatcher.GetType().Name)}, Handler {(Handler is null ? "null" : "set")}");
            _root = new ReactorRoot(registry ?? MauiHandlers.CreateRegistry(), new MauiRenderScheduler(Dispatcher), native => Content = native is null ? null : Props.AsView(native));
            _root.UnhandledException += e => Log.Add($"unhandled: {e.GetType().Name}: {e.Message}");
            Loaded += (_, _) => Log.Add("Loaded");
            Unloaded += (_, _) => Log.Add("Unloaded");
            Render(element, window);
        }

        public void Render(Element element, Window? window = null) => _root.Render(window is null ? element : MauiContexts.Window.Provide(window, element));
        public void Unmount() => _root.Unmount();

        protected override void OnHandlerChanged()
        {
            base.OnHandlerChanged();
            Log.Add($"Handler {(Handler is null ? "null" : "set")}");
        }
    }

    private sealed class GrowingList : Component
    {
        public static Action<int>? SetCount;
        public override Element Render()
        {
            var (count, setCount) = UseState(1);
            SetCount = setCount;
            return VStack(4, [.. Enumerable.Range(0, count).Select(i => Label($"row {i}").AutomationId($"v1-row{i}"))]);
        }
    }

    /// <summary>V1: a prototype ReactorView in an Auto row of a plain MAUI grid: does the row follow the Reactor content's size?</summary>
    private static async Task IopViewSizing(FixtureContext c)
    {
        var log = new List<string>();
        ProtoReactorView? view = null;
        try
        {
            view = new ProtoReactorView(Component<GrowingList>());
            var below = new CLabel { Text = "below (XAML)", AutomationId = "v1-below" };
            var grid = new CGrid { RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)], Padding = 20 };
            grid.Add(view, 0, 0);
            grid.Add(below, 0, 1);
            c.ShowNative(grid);
            await Loaded<IView>(c, "v1-below");
            await c.Settle(400);
            var y0 = Platform.WindowFrame(below).Y;
            GrowingList.SetCount!(5);
            await c.WaitFor(() => c.TryFind<IView>(v => v.AutomationId == "v1-row4") is { Handler: not null }, "the fifth row");
            await c.Settle(500);
            var y1 = Platform.WindowFrame(below).Y;
            GrowingList.SetCount!(2);
            await c.Settle(600);
            var y2 = Platform.WindowFrame(below).Y;
            log.Add($"the label below the Reactor view: 1 row y {y0:0}, 5 rows y {y1:0}, 2 rows y {y2:0} (follows: {y1 > y0 + 40 && y2 < y1 - 40}); view log {string.Join(", ", view.Log)}");
            Check(y0 > 0, "the frame instrument read a position");
        }
        finally
        {
            view?.Unmount();
            IopDump("V1 ReactorView sizing", log);
        }
    }

    private sealed class EffectProbe : Component
    {
        public static readonly List<string> Events = [];
        public override Element Render()
        {
            UseEffect(() =>
            {
                Events.Add("effect");
                return () => Events.Add("cleanup");
            });
            return Label("in the pushed page").AutomationId("v2-label");
        }
    }

    /// <summary>
    /// V2: a prototype ReactorView on a page pushed onto a NavigationPage, then popped: when MAUI unloads it and whether it
    /// disconnects its handler (the candidate signals for unmounting the tree); and a page that is only covered.
    /// </summary>
    private static async Task IopViewLifecycle(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            EffectProbe.Events.Clear();
            var view = new ProtoReactorView(Component<EffectProbe>());
            var pushed = new ContentPage { Title = "pushed", Content = view };
            var root = new ContentPage { Title = "root", Content = new CLabel { Text = "root", AutomationId = "v2-root" } };
            var nav = new NavigationPage(root);
            c.Pages.Set(nav);
            await c.WaitFor(() => root.IsLoaded, "the root page");
            await nav.PushAsync(pushed, false);
            await c.WaitFor(() => view.IsLoaded, "the Reactor view to load");
            await c.Settle(300);
            log.Add($"pushed: {string.Join(", ", view.Log)}; effects {string.Join(",", EffectProbe.Events)}");
            view.Log.Clear();
            var cover = new ContentPage { Title = "cover", Content = new CLabel { Text = "cover" } };
            await nav.PushAsync(cover, false);
            await c.Settle(600);
            log.Add($"covered by another push: {string.Join(", ", view.Log)}; handler {(view.Handler is null ? "null" : "set")}");
            view.Log.Clear();
            await nav.PopAsync(false);
            await c.Settle(600);
            log.Add($"uncovered: {string.Join(", ", view.Log)}");
            view.Log.Clear();
            await nav.PopAsync(false);
            await c.Settle(1500);
            log.Add($"popped: {string.Join(", ", view.Log)}; handler {(view.Handler is null ? "null" : "set")}; page handler {(pushed.Handler is null ? "null" : "set")}; effects {string.Join(",", EffectProbe.Events)}");
            view.Unmount();
            log.Add($"explicit Unmount: effects {string.Join(",", EffectProbe.Events)}");
            // Removed from a plain MAUI layout (not a page pop): does MAUI disconnect it?
            EffectProbe.Events.Clear();
            var second = new ProtoReactorView(Component<EffectProbe>());
            var stack = new VerticalStackLayout { Children = { new CLabel { Text = "host", AutomationId = "v2-host" }, second } };
            c.ShowNative(stack);
            await c.WaitFor(() => second.IsLoaded, "the second Reactor view to load");
            second.Log.Clear();
            stack.Remove(second);
            await c.Settle(1000);
            log.Add($"removed from a plain layout: {string.Join(", ", second.Log)}; handler {(second.Handler is null ? "null" : "set")}; effects {string.Join(",", EffectProbe.Events)}");
            second.Log.Clear();
            stack.Add(second);
            await c.Settle(600);
            log.Add($"added back: {string.Join(", ", second.Log)}; effects {string.Join(",", EffectProbe.Events)}");
            second.Unmount();
            Check(EffectProbe.Events.Contains("effect"), "the effect instrument ran");
        }
        finally
        {
            IopDump("V2 ReactorView lifecycle", log);
        }
    }

    private static readonly Context<string> IopOuterContext = new("default");

    private sealed class InnerReader : Component
    {
        public static readonly List<string> Seen = [];
        public override Element Render()
        {
            var value = UseContext(IopOuterContext);
            var window = UseContext(MauiContexts.Window);
            var (n, setN) = UseState(0);
            Seen.Add($"ctx '{value}' window {(window is null ? "null" : "set")} state {n}");
            return Button($"inner {n}", () => setN(n + 1)).AutomationId("v3-inner");
        }
    }

    /// <summary>
    /// V3: Reactor → hosted MAUI view → Reactor: the inner tree (a prototype ReactorView created by ProtoNative's factory)
    /// reads a context the outer tree provides and the window; the outer re-renders; the inner keeps its state?
    /// </summary>
    private static async Task IopNesting(FixtureContext c, string variant)
    {
        var log = new List<string>();
        ProtoReactorView? inner = null;
        try
        {
            InnerReader.Seen.Clear();
            Element Outer(int n) => IopOuterContext.Provide($"outer {n}", VStack(
                Label($"outer {n}").AutomationId("v3-outer"),
                new ProtoNative(() => inner = new ProtoReactorView(Component<InnerReader>()), v => ((ProtoReactorView)v).Render(Component<InnerReader>()))));
            c.Show(Outer(0), IopRegistry(variant));
            var button = await Loaded<IButton>(c, "v3-inner");
            Platform.Tap(button);
            await c.Settle(300);
            c.Render(Outer(1));
            await c.Settle(300);
            log.Add($"inner renders: {string.Join(" | ", InnerReader.Seen)}");
            log.Add($"inner view log: {string.Join(", ", inner?.Log ?? [])}");
            Check(InnerReader.Seen.Count > 0, "the inner tree rendered");
        }
        finally
        {
            inner?.Unmount();
            IopDump($"V3 nesting [{variant}]", log);
        }
    }

    // ── S1: the app's services ─────────────────────────────────────────────

    private sealed class ServiceReader : Component
    {
        public static string Result = "";
        public override Element Render()
        {
            var label = UseElementRef<CLabel>();
            UseEffect(() =>
            {
                var app = IPlatformApplication.Current?.Services;
                var window = Application.Current?.Windows.FirstOrDefault()?.Handler?.MauiContext?.Services;
                var appHandler = Application.Current?.Handler?.MauiContext?.Services;
                var view = label.Current?.Handler?.MauiContext?.Services;
                string Ids(IServiceProvider? sp) => sp is null ? "null" :
                    $"singleton {sp.GetService<InteropSingleton>()?.Id} scoped {sp.GetService<InteropScoped>()?.Id}/{sp.GetService<InteropScoped>()?.Id} transient {sp.GetService<InteropTransient>()?.Id}";
                Result = $"IPlatformApplication.Current.Services ({app?.GetType().Name}): {Ids(app)}\n" +
                    $"Application.Handler.MauiContext.Services ({appHandler?.GetType().Name}): {Ids(appHandler)}; same as app {ReferenceEquals(app, appHandler)}\n" +
                    $"Window.Handler.MauiContext.Services ({window?.GetType().Name}): {Ids(window)}; same as app {ReferenceEquals(app, window)}\n" +
                    $"a view's Handler.MauiContext.Services ({view?.GetType().Name}): {Ids(view)}; same as window {ReferenceEquals(view, window)}";
                return static () => { };
            });
            return Label("services").AutomationId("s1-label").Ref(label);
        }
    }

    /// <summary>S1: what each MAUI provider resolves for a singleton, a scoped and a transient service.</summary>
    private static async Task IopServices(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            c.Show(Component<ServiceReader>());
            await Loaded<IView>(c, "s1-label");
            await c.Settle(300);
            log.Add(ServiceReader.Result);
            // The view's provider read again here, after the view loaded (an effect may run before MAUI connects it).
            var view = c.Find<IView>(v => v.AutomationId == "s1-label");
            var sp = view.Handler?.MauiContext?.Services;
            var windowSp = c.Window.Handler?.MauiContext?.Services;
            log.Add($"after Loaded, the view's MauiContext {view.Handler?.MauiContext?.GetType().Name} Services ({sp?.GetType().Name}): scoped {sp?.GetService<InteropScoped>()?.Id}, " +
                $"singleton {sp?.GetService<InteropSingleton>()?.Id}; same object as the window's {ReferenceEquals(sp, windowSp)}; the window's scoped {windowSp?.GetService<InteropScoped>()?.Id}");
            var unopened = new Window(new ContentPage());
            log.Add($"a Window before it is opened: Handler {(unopened.Handler is null ? "null" : "set")} (a root rendered in ReactorWindow's constructor has no MauiContext yet)");
            Check(ServiceReader.Result.Contains("singleton"), "the services instrument resolved");
        }
        finally
        {
            IopDump("S1 services", log);
        }
    }

    // ── B1: behaviors ──────────────────────────────────────────────────────

    internal sealed class IopCountingBehavior(List<string> log, string name) : Behavior<View>
    {
        protected override void OnAttachedTo(View bindable) { base.OnAttachedTo(bindable); log.Add($"{name}:attach"); }
        protected override void OnDetachingFrom(View bindable) { log.Add($"{name}:detach"); base.OnDetachingFrom(bindable); }
    }

    internal sealed class IopCountingPlatformBehavior(List<string> log, string name) : PlatformBehavior<View>
    {
#if IOS || MACCATALYST
        protected override void OnAttachedTo(View bindable, UIKit.UIView platformView) => log.Add($"{name}:pattach({LifeProbe.IdOf(platformView)})");
        protected override void OnDetachedFrom(View bindable, UIKit.UIView platformView) => log.Add($"{name}:pdetach({LifeProbe.IdOf(platformView)})");
#elif ANDROID
        protected override void OnAttachedTo(View bindable, Android.Views.View platformView) => log.Add($"{name}:pattach({LifeProbe.IdOf(platformView)})");
        protected override void OnDetachedFrom(View bindable, Android.Views.View platformView) => log.Add($"{name}:pdetach({LifeProbe.IdOf(platformView)})");
#elif WINDOWS
        protected override void OnAttachedTo(View bindable, Microsoft.UI.Xaml.FrameworkElement platformView) => log.Add($"{name}:pattach({LifeProbe.IdOf(platformView)})");
        protected override void OnDetachedFrom(View bindable, Microsoft.UI.Xaml.FrameworkElement platformView) => log.Add($"{name}:pdetach({LifeProbe.IdOf(platformView)})");
#endif
    }

    /// <summary>
    /// B1: a behavior added through .Set (runs after every update) versus once at mount (ProtoNative's factory): how many
    /// are attached after three renders; what a plain and a platform behavior see when Reactor removes the view; and on the
    /// direct registry, whether .Set makes the label a Controls view.
    /// </summary>
    private static async Task IopBehaviorAttach(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
            View? setTarget = null;
            CLabel? mountTarget = null;
            Element Tree(int n, bool show = true) => VStack(8,
                Label($"render {n}").AutomationId("b1-top"),
                show ? Label("set").AutomationId("b1-set").Set<LabelElement, View>(v =>
                {
                    setTarget = v;
                    v.Behaviors.Add(new IopCountingBehavior(events, "set"));
                }) : null,
                show ? new ProtoNative(() =>
                {
                    mountTarget = new CLabel { Text = "mount", AutomationId = "b1-mount" };
                    mountTarget.Behaviors.Add(new IopCountingBehavior(events, "mount"));
                    mountTarget.Behaviors.Add(new IopCountingPlatformBehavior(events, "mountP"));
                    return mountTarget;
                }) : null);
            c.Show(Tree(0), IopRegistry(variant));
            await Loaded<IView>(c, "b1-mount");
            await c.Settle(300);
            log.Add($"mount: {IopTake(events)}; .Set target is {setTarget?.GetType().Name}");
            for (var i = 1; i <= 3; i++) c.Render(Tree(i));
            await c.Settle(300);
            log.Add($"three renders: .Set behaviors {setTarget?.Behaviors.Count}, mount-only behaviors {mountTarget?.Behaviors.Count}; {IopTake(events)}");
            c.Render(Tree(4, show: false));
            await c.Settle(800);
            log.Add($"removed by Reactor: {IopTake(events)} (a plain Behavior detaches only when removed from Behaviors); mount target handler {(mountTarget?.Handler is null ? "null" : "set")}");
            Check(setTarget is not null, "the .Set instrument ran");
        }
        finally
        {
            IopDump($"B1 behavior attach [{variant}]", log);
        }
    }

    /// <summary>B1b: a platform behavior on a hosted view in recycled cells: attach and detach churn while scrolling.</summary>
    private static async Task IopBehaviorCells(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
            var items = Enumerable.Range(0, 60).Select(i => $"item {i}").ToList();
            foreach (var reuse in new[] { false, true })
            {
                Element Cell(string item) => new ProtoNative(() =>
                {
                    var v = new CLabel { Text = item };
                    v.Behaviors.Add(new IopCountingPlatformBehavior(events, "p"));
                    v.Behaviors.Add(new IopCountingBehavior(events, "b"));
                    return v;
                }, v => ((CLabel)v).Text = item);
                c.Show(Grid("Auto,360", "*", Label("b1b").AutomationId("b1b-top"), (CollectionView(items, i => i, Cell) with { ReuseItemTrees = reuse }).Grid(1, 0)),
                    MauiHandlers.CreateRegistry().Register(ProtoNative.Descriptor()));
                await Loaded<IView>(c, "b1b-top");
                await c.Settle(800);
                var cv = c.Find<CollectionView>();
                for (var i = 10; i < 60; i += 10) { cv.ScrollTo(i, position: ScrollToPosition.End, animate: false); await c.Settle(250); }
                await c.Settle(500);
                var all = events.ToList();
                events.Clear();
                log.Add($"ReuseItemTrees {reuse}: attach {all.Count(e => e == "b:attach")}, detach {all.Count(e => e == "b:detach")}, " +
                    $"platform attach {all.Count(e => e.StartsWith("p:pattach"))}, platform detach {all.Count(e => e.StartsWith("p:pdetach"))}");
                c.Unmount();
                await c.Settle(800);
                var after = events.ToList();
                events.Clear();
                log.Add($"  after unmount: detach {after.Count(e => e == "b:detach")}, platform detach {after.Count(e => e.StartsWith("p:pdetach"))}");
            }
            Check(log.Count >= 2, "both variants ran");
        }
        finally
        {
            IopDump("B1b behaviors in cells", log);
        }
    }

    // ── L1: the developer loop ─────────────────────────────────────────────

    private static string IopHotText = "before";

    private sealed class HotProbe : Component
    {
        public override Element Render() => Label(IopHotText).AutomationId("l1-label");
    }

    /// <summary>
    /// L1: whether the runtime supports metadata updates on this device build, Reactor.Maui's MetadataUpdateHandler, and
    /// that its UpdateApplication re-renders a live root (a simulated edit: a static the render reads changes first).
    /// </summary>
    private static async Task IopHotReload(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            var handlers = typeof(ReactorRoot).Assembly.GetCustomAttributes<System.Reflection.Metadata.MetadataUpdateHandlerAttribute>()
                .Select(a => a.HandlerType.FullName).ToList();
            log.Add($"MetadataUpdater.IsSupported {System.Reflection.Metadata.MetadataUpdater.IsSupported}; DOTNET_MODIFIABLE_ASSEMBLIES '{Environment.GetEnvironmentVariable("DOTNET_MODIFIABLE_ASSEMBLIES")}'; " +
                $"Reactor.Maui handlers [{string.Join(", ", handlers)}]; Microsoft.Maui.Controls handlers [{string.Join(", ", typeof(View).Assembly.GetCustomAttributes<System.Reflection.Metadata.MetadataUpdateHandlerAttribute>().Select(a => a.HandlerType.FullName))}]");
            IopHotText = "before";
            c.Show(Component<HotProbe>());
            var label = await Loaded<ILabel>(c, "l1-label");
            IopHotText = "after";
            var handler = Type.GetType("Microsoft.UI.Reactor.Hosting.HotReload, Microsoft.UI.Reactor.Maui")
                ?? typeof(ReactorRoot).Assembly.GetType("Microsoft.UI.Reactor.Hosting.HotReload");
            handler?.GetMethod("UpdateApplication", BindingFlags.Static | BindingFlags.NonPublic)?.Invoke(null, [null]);
            await c.Settle(400);
            log.Add($"simulated edit through UpdateApplication: label '{Platform.Text(label)}' (re-rendered: {Platform.Text(label) == "after"})");
            Check(handler is not null, "the hot reload handler type was found");
        }
        finally
        {
            IopDump("L1 hot reload", log);
        }
    }

#if !REACTOR_INTEROP
    private static IEnumerable<Fixture> InteropLibraryFixtures() => [];
#endif
}
