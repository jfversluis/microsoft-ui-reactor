using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CAbsolute = Microsoft.Maui.Controls.AbsoluteLayout;
using CBox = Microsoft.Maui.Controls.BoxView;
using CEntry = Microsoft.Maui.Controls.Entry;
using CFlex = Microsoft.Maui.Controls.FlexLayout;
using CGrid = Microsoft.Maui.Controls.Grid;
using CLabel = Microsoft.Maui.Controls.Label;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 905 §4.1 (4d-3): characterizations of flow direction, accessibility, geometry and gestures, on plain MAUI and on
// Reactor's two registries, before 4d-3 is designed. They log what they measure (A-rows) and assert only that each
// instrument works. On demand: REACTOR_DEVICE_TEST_FILTER=Characterize_A11y.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> A11yCharacterizationFixtures() =>
    [
        new("Characterize_A11y_A1_FlowNative", A11yFlowNative, 120, OnDemand: true),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_A11y_A2_FlowReactor [{v}]", c => A11yFlowReactor(c, v), 120, OnDemand: true)),
        new("Characterize_A11y_A2b_AnchoredRepairMapping", A11yAnchoredRepair, 120, OnDemand: true),
        new("Characterize_A11y_A3_FlowNavigation", A11yFlowNavigation, 150, OnDemand: true),
        .. new[] { "native", "controls", "direct" }.Select(v => new Fixture($"Characterize_A11y_A4_Semantics [{v}]", c => A11ySemantics(c, v), 120, OnDemand: true)),
        .. new[] { "native", "direct" }.Select(v => new Fixture($"Characterize_A11y_A5_AutomationProperties [{v}]", c => A11yAutomation(c, v), 120, OnDemand: true)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_A11y_A6_Geometry [{v}]", c => A11yGeometry(c, v), 180, OnDemand: true)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_A11y_A7_Gestures [{v}]", c => A11yGestures(c, v), 240, OnDemand: true)),
    ];

    /// <summary>Logs a characterization's lines as TAP comments, one per line (entries may hold several).</summary>
    private static void A11yDump(string title, List<string> log)
    {
        Note($"{title}:");
        foreach (var entry in log)
            foreach (var line in entry.Split('\n')) Note("    " + line.TrimEnd());
        log.Clear();
    }

    private static ElementHandlerRegistry A11yRegistry(string variant) =>
        variant == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();

    /// <summary>The horizontal extent of dark ink (text) in a view's snapshot, as fractions of its width.</summary>
    private static int s_inkSaved;

    private static string A11yInk(IView view)
    {
        try
        {
            var s = Snapshot.Capture(view, slot: true);
            int first = -1, last = -1;
            for (var x = 0; x < s.Width; x++)
                for (var y = 0; y < s.Height; y += 2)
                {
                    var p = s.At((double)x / Math.Max(1, s.Width - 1), (double)y / Math.Max(1, s.Height - 1));
                    if (p.A > 0.5 && p.R < 0.35 && p.G < 0.35 && p.B < 0.35)
                    {
                        if (first < 0) first = x;
                        last = x;
                        break;
                    }
                }
            // Invariant: A11ySide parses it back, and the locale pass runs the app in Arabic (its decimal separator is '٫').
            var reading = first < 0 ? "no ink" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"ink {(double)first / s.Width:0.00}–{(double)last / s.Width:0.00}");
            // Windows: the first few readings that can't name a side are saved for inspection (the ink spanned the whole
            // label on CI, as if the capture held something else).
            if (OperatingSystem.IsWindows() && (first < 0 || ((double)first / s.Width <= 0.5 && (double)last / s.Width >= 0.5)) && s_inkSaved < 12)
                s.SaveForInspection($"ink-{++s_inkSaved}-{(view.AutomationId is { Length: > 0 } id ? id : (view as ILabel)?.Text?.Replace(' ', '_'))}");
            return reading;
        }
        catch (Exception e)
        {
            return "ink: " + e.GetType().Name + ": " + e.Message;
        }
    }

    /// <summary>Which side a view's ink sits on: right (it starts past the middle), left (it ends before the middle), or mixed.</summary>
    private static string A11ySide(IView view)
    {
        var ink = A11yInk(view);
        // The reading is kept with an unknown or mixed side, so a failure shows what the instrument saw.
        if (!ink.StartsWith("ink ", StringComparison.Ordinal) || ink.Split('–') is not [var a, var b]) return $"?({ink})";
        var first = double.Parse(a[4..], System.Globalization.CultureInfo.InvariantCulture);
        var last = double.Parse(b, System.Globalization.CultureInfo.InvariantCulture);
        return first > 0.5 ? "right" : last < 0.5 ? "left" : $"mixed({ink})";
    }

    /// <summary>Each child's left edge relative to its container's, in window units.</summary>
    private static string A11yRow(Func<string, IView?> find, string container, params string[] children)
    {
        if (find(container) is not { } box) return $"{container}: missing";
        var cf = Platform.WindowFrame(box);
        var items = children.Select(id => find(id) is { } v ? $"{id}@{Platform.WindowFrame(v).X - cf.X:0}" : $"{id}:missing");
        return $"{container} [{A11yPlatform.Direction(box)} eff {A11yPlatform.Effective(box)}] w{cf.Width:0}: {string.Join(" ", items)}";
    }

    private static string A11yDirections(Func<string, IView?> find, params string[] ids) =>
        string.Join("; ", ids.Select(id => find(id) is { } v ? $"{id} {A11yPlatform.Direction(v)} eff {A11yPlatform.Effective(v)}" : $"{id} missing"));

    // ── A1: plain MAUI ─────────────────────────────────────────────────────

    private sealed class FlowTree
    {
        public readonly Dictionary<string, View> Named = [];
        public VerticalStackLayout Root = null!;
        public HorizontalStackLayout Hs = null!;

        public T N<T>(string id, T v) where T : View
        {
            v.AutomationId = id;
            Named[id] = v;
            return v;
        }

        public IView? Find(string id) => Named.TryGetValue(id, out var v) ? v : null;
    }

    private static CBox A11yBox(Color color) => new() { Color = color, WidthRequest = 40, HeightRequest = 30 };

    private static FlowTree A11yNativeFlowTree()
    {
        var t = new FlowTree();
        var start = LayoutOptions.Start;
        t.Hs = t.N("hs", new HorizontalStackLayout { WidthRequest = 300, HorizontalOptions = start, BackgroundColor = MColors.LightGray });
        t.Hs.Add(t.N("h0", A11yBox(MColors.Red)));
        t.Hs.Add(t.N("h1", A11yBox(MColors.Green)));
        t.Hs.Add(t.N("h2", A11yBox(MColors.Blue)));
        var g = t.N("g", new CGrid { WidthRequest = 300, HorizontalOptions = start, ColumnDefinitions = { new(60), new(60), new(60) }, RowDefinitions = { new(30) } });
        g.Add(t.N("g0", A11yBox(MColors.Red)), 0, 0);
        g.Add(t.N("g1", A11yBox(MColors.Green)), 1, 0);
        g.Add(t.N("g2", A11yBox(MColors.Blue)), 2, 0);
        var fl = t.N("fl", new CFlex { Direction = Microsoft.Maui.Layouts.FlexDirection.Row, WidthRequest = 300, HeightRequest = 30, HorizontalOptions = start });
        fl.Add(t.N("f0", A11yBox(MColors.Red)));
        fl.Add(t.N("f1", A11yBox(MColors.Green)));
        fl.Add(t.N("f2", A11yBox(MColors.Blue)));
        var al = t.N("al", new CAbsolute { WidthRequest = 300, HeightRequest = 30, HorizontalOptions = start });
        var a0 = t.N("a0", A11yBox(MColors.Red));
        CAbsolute.SetLayoutBounds(a0, new Rect(10, 0, 40, 30));
        al.Add(a0);
        var lbl = t.N("lbl", new CLabel { Text = "abc", FontSize = 20, TextColor = MColors.Black, BackgroundColor = MColors.White, WidthRequest = 300, HorizontalOptions = start });
        var ent = t.N("ent", new CEntry { Text = "abc", WidthRequest = 300, HorizontalOptions = start, TextColor = MColors.Black });
        t.Root = t.N("root", new VerticalStackLayout { Spacing = 8, Padding = new Thickness(10), BackgroundColor = MColors.White, Children = { t.Hs, g, fl, al, lbl, ent } });
        return t;
    }

    private static string A11yFlowSnapshot(FlowTree t, Page page) =>
        $"page eff {A11yPlatform.Effective(page)}; {A11yDirections(t.Find, "root", "h0", "lbl", "ent")}\n" +
        $"      {A11yRow(t.Find, "hs", "h0", "h1", "h2", "h3")}\n" +
        $"      {A11yRow(t.Find, "g", "g0", "g1", "g2")}\n" +
        $"      {A11yRow(t.Find, "fl", "f0", "f1", "f2")}\n" +
        $"      {A11yRow(t.Find, "al", "a0")}\n" +
        $"      lbl {A11yPlatform.TextAlignment(t.Named["lbl"])}, {A11yInk(t.Named["lbl"])}; ent {A11yPlatform.TextAlignment(t.Named["ent"])}, {A11yInk(t.Named["ent"])}";

    /// <summary>
    /// A1: plain MAUI. Which layouts mirror, how far a direction inherits (window, page, layout), an explicit override,
    /// a runtime flip (before and after a new layout pass), and a child added under RTL.
    /// </summary>
    private static async Task A11yFlowNative(FixtureContext c)
    {
        var log = new List<string>();
        var window = c.Window;
        ContentPage? page = null;
        try
        {
            async Task<FlowTree> Mount(Action<ContentPage, FlowTree> before)
            {
                c.ShowNative(new CLabel { Text = "placeholder" });
                page = (ContentPage)window.Page!;
                page.FlowDirection = FlowDirection.MatchParent;
                window.FlowDirection = FlowDirection.MatchParent;
                var t = A11yNativeFlowTree();
                before(page, t);
                c.ShowNative(t.Root);
                await NativeLoaded(c, t.Named["ent"]);
                await c.Settle(300);
                return t;
            }

            var ltr = await Mount((_, _) => { });
            log.Add("LTR (all MatchParent): " + A11yFlowSnapshot(ltr, page!));
            var ltrH0 = Platform.WindowFrame(ltr.Named["h0"]).X - Platform.WindowFrame(ltr.Named["hs"]).X;
            var ltrInk = A11yInk(ltr.Named["lbl"]);

            var pageRtl = await Mount((p, _) => p.FlowDirection = FlowDirection.RightToLeft);
            log.Add("page RTL at mount: " + A11yFlowSnapshot(pageRtl, page!));
            var rtlH0 = Platform.WindowFrame(pageRtl.Named["h0"]).X - Platform.WindowFrame(pageRtl.Named["hs"]).X;

            var windowRtl = await Mount((_, _) => window.FlowDirection = FlowDirection.RightToLeft);
            log.Add("window RTL at mount (page MatchParent): " + A11yFlowSnapshot(windowRtl, page!));
            window.FlowDirection = FlowDirection.MatchParent;

            var rootRtl = await Mount((_, t) => t.Root.FlowDirection = FlowDirection.RightToLeft);
            log.Add("root layout RTL at mount: " + A11yFlowSnapshot(rootRtl, page!));

            var overrideLtr = await Mount((p, t) => { p.FlowDirection = FlowDirection.RightToLeft; t.Hs.FlowDirection = FlowDirection.LeftToRight; });
            log.Add("page RTL, hs explicit LTR: " + A11yFlowSnapshot(overrideLtr, page!));

            var flip = await Mount((_, _) => { });
            page!.FlowDirection = FlowDirection.RightToLeft;
            await c.Settle(300);
            log.Add("flip page LTR→RTL after mount, settled: " + A11yFlowSnapshot(flip, page));
            flip.Root.InvalidateMeasure();
            await c.Settle(300);
            log.Add("  … after the root's InvalidateMeasure: " + A11yFlowSnapshot(flip, page));
            flip.Hs.Add(flip.N("h3", A11yBox(MColors.Orange)));
            await c.Settle(300);
            log.Add("  … h3 added under RTL: " + A11yFlowSnapshot(flip, page));
            page.FlowDirection = FlowDirection.MatchParent;
            await c.Settle(300);
            log.Add("  … flipped back to MatchParent: " + A11yFlowSnapshot(flip, page));
            page.FlowDirection = FlowDirection.LeftToRight;
            await c.Settle(300);
            log.Add("  … then explicit LTR on the page: " + A11yFlowSnapshot(flip, page));

            // A view's own direction cleared: hs explicit RTL under an LTR page, then back to MatchParent.
            var cleared = await Mount((_, t) => t.Hs.FlowDirection = FlowDirection.RightToLeft);
            log.Add("hs explicit RTL, page MatchParent: " + A11yFlowSnapshot(cleared, page!));
            cleared.Hs.FlowDirection = FlowDirection.MatchParent;
            await c.Settle(300);
            log.Add("  … hs cleared to MatchParent: " + A11yFlowSnapshot(cleared, page!));

            Check(!ltrInk.StartsWith("no ink") && !ltrInk.StartsWith("ink:"), $"the label's text is found by the ink reader (positive control): {ltrInk}");
            Check(Math.Abs(ltrH0 - rtlH0) > 1, $"the stack's first child moves under a page RTL on at least this platform's stack (instrument: {ltrH0:0} vs {rtlH0:0})");
        }
        finally
        {
            window.FlowDirection = FlowDirection.MatchParent;
            if (page is not null) page.FlowDirection = FlowDirection.MatchParent;
            A11yDump("A1 flow, plain MAUI", log);
        }
    }

    // ── A2: through Reactor ───────────────────────────────────────────────

    private static Element A11yFlowElement(bool extra, string text = "abc")
    {
        LabelElement Bx(string id, Color color) => Label(id).FontSize(9).BackgroundColor(color).Size(40, 30).AutomationId(id);
        var start = LayoutOptions.Start;
        return VStack(8,
            HStack(0, Bx("h0", MColors.Red), Bx("h1", MColors.Green), Bx("h2", MColors.Blue), extra ? Bx("h3", MColors.Orange) : null)
                .Width(300).HorizontalOptions(start).BackgroundColor(MColors.LightGray).AutomationId("hs"),
            Grid("30", "60,60,60", Bx("g0", MColors.Red).Grid(0, 0), Bx("g1", MColors.Green).Grid(0, 1), Bx("g2", MColors.Blue).Grid(0, 2))
                .Width(300).HorizontalOptions(start).AutomationId("g"),
            FlexLayout(Bx("f0", MColors.Red), Bx("f1", MColors.Green), Bx("f2", MColors.Blue)).Width(300).Height(30).HorizontalOptions(start).AutomationId("fl"),
            AbsoluteLayout(Bx("a0", MColors.Red).Absolute(new Rect(10, 0, 40, 30))).Width(300).Height(30).HorizontalOptions(start).AutomationId("al"),
            Label(text).FontSize(20).TextColor(MColors.Black).BackgroundColor(MColors.White).Width(300).HorizontalOptions(start).AutomationId("lbl"),
            Entry("abc").TextColor(MColors.Black).Width(300).HorizontalOptions(start).AutomationId("ent"),
            HStack(0, BoxView(MColors.Purple).Size(40, 30).AutomationId("x0"), Bx("x1", MColors.Orange)).Width(300).HorizontalOptions(start).AutomationId("xs"),
            // A Controls label anchored in the stack (a tap recognizer makes it a Controls view on the direct registry).
            Label("xyz").FontSize(20).TextColor(MColors.Black).BackgroundColor(MColors.White).Width(300).HorizontalOptions(start).OnTap(() => { }).AutomationId("xl"))
            .Padding(10).BackgroundColor(MColors.White).AutomationId("root");
    }

    private static string A11yReactorFlowSnapshot(FixtureContext c, Page page)
    {
        IView? Find(string id) => c.TryFind<IView>(v => v.AutomationId == id);
        return $"page eff {A11yPlatform.Effective(page)}; {A11yDirections(Find, "root", "hs", "h0", "x0", "x1", "lbl", "ent")}\n" +
            $"      types: {string.Join(", ", new[] { "root", "hs", "h0", "fl", "f0", "a0", "x0" }.Select(id => Find(id) is { } v ? $"{id}={v.GetType().Name}" : $"{id}=missing"))}\n" +
            $"      {A11yRow(Find, "hs", "h0", "h1", "h2", "h3")}\n" +
            $"      {A11yRow(Find, "g", "g0", "g1", "g2")}\n" +
            $"      {A11yRow(Find, "fl", "f0", "f1", "f2")}\n" +
            $"      {A11yRow(Find, "al", "a0")}\n" +
            $"      {A11yRow(Find, "xs", "x0", "x1")}\n" +
            $"      lbl {(Find("lbl") is { } l ? $"{A11yPlatform.TextAlignment(l)}, {A11yInk(l)}" : "missing")}; ent {(Find("ent") is { } e ? $"{A11yPlatform.TextAlignment(e)}, {A11yInk(e)}" : "missing")}; " +
            $"xl (anchored Controls label) {(Find("xl") is { } x ? $"{A11yPlatform.Direction(x)} eff {A11yPlatform.Effective(x)}, {A11yPlatform.TextAlignment(x)}, {A11yInk(x)}" : "missing")}";
    }

    /// <summary>
    /// A2: Reactor's trees under a page direction (mounted under it, and flipped after mount), a child added by a re-render,
    /// an explicit direction on a stack (Controls: the real property; direct: MAUI's mapping emulated on the native view),
    /// and a re-render after the flip.
    /// </summary>
    private static async Task A11yFlowReactor(FixtureContext c, string variant)
    {
        var log = new List<string>();
        ContentPage? page = null;
        try
        {
            c.Show(A11yFlowElement(false), A11yRegistry(variant));
            await Loaded<IView>(c, "ent");
            await c.Settle(300);
            page = (ContentPage)c.Window.Page!;
            log.Add("LTR mount: " + A11yReactorFlowSnapshot(c, page));
            var ltrInk = A11yInk(c.ById<IView>("lbl"));

            page.FlowDirection = FlowDirection.RightToLeft;
            await c.Settle(400);
            log.Add("page flipped to RTL after mount: " + A11yReactorFlowSnapshot(c, page));

            c.Render(A11yFlowElement(false, "abd"));
            await c.Drain();
            await c.Settle(300);
            log.Add("  … then a re-render (label text changed): " + A11yReactorFlowSnapshot(c, page));

            c.Unmount(keepWindowPage: true);
            c.Show(A11yFlowElement(false), A11yRegistry(variant));
            await Loaded<IView>(c, "ent");
            await c.Settle(400);
            log.Add("mounted under page RTL: " + A11yReactorFlowSnapshot(c, page));

            c.Render(A11yFlowElement(true));
            await Loaded<IView>(c, "h3");
            await c.Settle(300);
            log.Add("  … h3 added by a re-render: " + A11yReactorFlowSnapshot(c, page));

            // An explicit direction on the stack, page MatchParent.
            page.FlowDirection = FlowDirection.MatchParent;
            c.Unmount(keepWindowPage: true);
            c.Show(A11yFlowElement(false), A11yRegistry(variant));
            await Loaded<IView>(c, "ent");
            await c.Settle(300);
            void Explicit(string id, FlowDirection direction)
            {
                var v = c.ById<IView>(id);
                if (v is View controls) controls.FlowDirection = direction;
                else A11yPlatform.PrototypeDirection(v, direction);
            }
            Explicit("hs", FlowDirection.RightToLeft);
            Explicit("xs", FlowDirection.RightToLeft);
            await c.Settle(400);
            log.Add($"hs and xs explicit RTL ({(c.ById<IView>("hs") is View ? "Controls property" : "prototype native mapping")}), page MatchParent: " + A11yReactorFlowSnapshot(c, page));

            c.Render(A11yFlowElement(true));
            await Loaded<IView>(c, "h3");
            await c.Settle(300);
            log.Add("  … h3 added by a re-render: " + A11yReactorFlowSnapshot(c, page));

            page.FlowDirection = FlowDirection.RightToLeft;
            Explicit("hs", FlowDirection.LeftToRight);
            await c.Settle(400);
            log.Add("page RTL, hs explicit LTR: " + A11yReactorFlowSnapshot(c, page));

            // hs's direction cleared (MatchParent) under the RTL page, and the proposed clear: the parent's resolved direction.
            Explicit("hs", FlowDirection.MatchParent);
            await c.Settle(400);
            log.Add("  … hs cleared to MatchParent: " + A11yReactorFlowSnapshot(c, page));
            if (c.ById<IView>("hs") is not View)
            {
                A11yPlatform.PrototypeDirection(c.ById<IView>("hs"), A11yPlatform.IsRtl(c.ById<IView>("root")) == true ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
                await c.Settle(400);
                log.Add("  … prototype clear (the parent's resolved direction written explicitly): " + A11yReactorFlowSnapshot(c, page));
            }

            // The proposed repair for Controls views anchored in direct layouts (their Parent is a bridge, which has no
            // native view to match): their native direction from Controls' effective direction, then MAUI's propagation.
            if (variant == "direct")
            {
                var anchored = c.FindAll<View>(v => (object?)v.Parent is Microsoft.UI.Reactor.Maui.Direct.DirectView || v.Parent?.GetType().Name == "ReactorBridge").ToList();
                foreach (var v in anchored)
                    A11yPlatform.PrototypeDirection(v, (((IVisualElementController)v).EffectiveFlowDirection & EffectiveFlowDirection.RightToLeft) != 0 ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
                await c.Settle(400);
                log.Add($"  … prototype anchored repair on {anchored.Count} Controls views ({string.Join(",", anchored.Select(v => v.AutomationId ?? v.GetType().Name))}): " + A11yReactorFlowSnapshot(c, page));
            }

            Check(!ltrInk.StartsWith("no ink") && !ltrInk.StartsWith("ink:"), $"the label's text is found by the ink reader (positive control): {ltrInk}");
        }
        finally
        {
            if (page is not null) page.FlowDirection = FlowDirection.MatchParent;
            A11yDump($"A2 flow through Reactor [{variant}]", log);
        }
    }

    // ── A2b: the anchored repair as a mapping ─────────────────────────────

    private static bool s_anchoredRepair;
    private static bool s_anchoredRepairInstalled;
    private static readonly Dictionary<string, int> s_anchoredRepairCalls = [];

    /// <summary>
    /// The repair of A2's last step, installed the way 4d-3 would: a mapping appended to MAUI's FlowDirection key that,
    /// for a Controls view whose parent is a Reactor bridge, writes the native direction from Controls' effective
    /// direction and propagates it. Counts which views it runs for.
    /// </summary>
    private static void A11yInstallAnchoredRepair()
    {
        if (s_anchoredRepairInstalled) return;
        s_anchoredRepairInstalled = true;
        Microsoft.Maui.Handlers.ViewHandler.ViewMapper.AppendToMapping(nameof(IView.FlowDirection), (handler, view) =>
        {
            if (!s_anchoredRepair || view is not View controls || controls.Parent?.GetType().Name != "ReactorBridge") return;
            var key = controls.AutomationId ?? controls.GetType().Name;
            s_anchoredRepairCalls[key] = s_anchoredRepairCalls.GetValueOrDefault(key) + 1;
            var direction = controls.FlowDirection != FlowDirection.MatchParent ? controls.FlowDirection
                : (((IVisualElementController)controls).EffectiveFlowDirection & EffectiveFlowDirection.RightToLeft) != 0 ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            A11yPlatform.PrototypeDirection(controls, direction);
        });
    }

    /// <summary>A2b: A2's direct tree with the repair mapping installed: mounted under LTR, the page flipped to RTL and to explicit LTR, remounted under RTL.</summary>
    private static async Task A11yAnchoredRepair(FixtureContext c)
    {
        var log = new List<string>();
        ContentPage? page = null;
        A11yInstallAnchoredRepair();
        s_anchoredRepair = true;
        s_anchoredRepairCalls.Clear();
        string Calls() => string.Join(", ", s_anchoredRepairCalls.Select(kv => $"{kv.Key}×{kv.Value}"));
        try
        {
            c.Show(A11yFlowElement(false), A11yRegistry("direct"));
            await Loaded<IView>(c, "ent");
            await c.Settle(300);
            page = (ContentPage)c.Window.Page!;
            log.Add($"LTR mount (repair calls: {Calls()}): " + A11yReactorFlowSnapshot(c, page));
            s_anchoredRepairCalls.Clear();
            page.FlowDirection = FlowDirection.RightToLeft;
            await c.Settle(400);
            log.Add($"page flipped to RTL (repair calls: {Calls()}): " + A11yReactorFlowSnapshot(c, page));
            s_anchoredRepairCalls.Clear();
            page.FlowDirection = FlowDirection.LeftToRight;
            await c.Settle(400);
            log.Add($"page flipped to explicit LTR (repair calls: {Calls()}): " + A11yReactorFlowSnapshot(c, page));
            s_anchoredRepairCalls.Clear();
            page.FlowDirection = FlowDirection.RightToLeft;
            c.Unmount(keepWindowPage: true);
            c.Show(A11yFlowElement(false), A11yRegistry("direct"));
            await Loaded<IView>(c, "ent");
            await c.Settle(400);
            log.Add($"mounted under page RTL (repair calls: {Calls()}): " + A11yReactorFlowSnapshot(c, page));
        }
        finally
        {
            s_anchoredRepair = false;
            if (page is not null) page.FlowDirection = FlowDirection.MatchParent;
            A11yDump("A2b the anchored repair as a mapping [direct]", log);
        }
    }

    // ── A3: navigation chrome ─────────────────────────────────────────────

    /// <summary>The window-relative centre X of each named chrome item (a nav bar's back button, tab items, flyout header), and the bar's direction.</summary>
    private static string A11yChrome(Window window, params string[] names)
    {
        var found = new List<string>();
#if IOS || MACCATALYST
        var root = window.Handler?.PlatformView as UIKit.UIWindow;
        if (root is null) return "no UIWindow";
        var width = root.Bounds.Width;
        var pending = new Stack<UIKit.UIView>();
        pending.Push(root);
        var bars = new List<string>();
        while (pending.Count > 0)
        {
            var v = pending.Pop();
            if (v is UIKit.UINavigationBar or UIKit.UITabBar)
                bars.Add($"{v.GetType().Name} {(v.EffectiveUserInterfaceLayoutDirection == UIKit.UIUserInterfaceLayoutDirection.RightToLeft ? "RTL" : "LTR")}/{v.SemanticContentAttribute}");
            var label = v.AccessibilityLabel ?? (v as UIKit.UILabel)?.Text;
            if (label is not null && names.Any(n => label.Equals(n, StringComparison.Ordinal)) && !v.Hidden && v.Window is not null)
            {
                var f = v.ConvertRectToView(v.Bounds, null);
                found.Add($"'{label}' ({v.GetType().Name}) x̄ {f.X + f.Width / 2:0}/{width:0}");
            }
            foreach (var s in v.Subviews) pending.Push(s);
        }
        return $"bars [{string.Join(", ", bars.Distinct())}]; items [{string.Join(", ", found.Distinct())}]";
#elif ANDROID
        var activity = (Android.App.Activity?)window.Handler?.PlatformView;
        if (activity?.Window?.DecorView is not { } decor) return "no decor";
        var d = decor.Context?.Resources?.DisplayMetrics?.Density ?? 1;
        var width = decor.Width / d;
        var pending = new Stack<Android.Views.View>();
        pending.Push(decor);
        var bars = new List<string>();
        while (pending.Count > 0)
        {
            var v = pending.Pop();
            if (v.GetType().Name.Contains("Toolbar", StringComparison.Ordinal) || v.GetType().Name.Contains("BottomNavigation", StringComparison.Ordinal))
                bars.Add($"{v.GetType().Name} {(v.LayoutDirection == Android.Views.LayoutDirection.Rtl ? "RTL" : "LTR")}");
            var label = (v as Android.Widget.TextView)?.Text ?? v.ContentDescription;
            if (label is not null && names.Any(n => label.Equals(n, StringComparison.Ordinal)) && v.IsShown)
            {
                var at = new int[2];
                v.GetLocationInWindow(at);
                found.Add($"'{label}' ({v.GetType().Name}) x̄ {(at[0] + v.Width / 2f) / d:0}/{width:0}");
            }
            if (v is Android.Views.ViewGroup g)
                for (var i = 0; i < g.ChildCount; i++) pending.Push(g.GetChildAt(i)!);
        }
        return $"bars [{string.Join(", ", bars.Distinct())}]; items [{string.Join(", ", found.Distinct())}]";
#else
        return "n/a";
#endif
    }

    /// <summary>A3: plain MAUI's navigation chrome under RTL: a NavigationPage's back button, a Shell's tab bar and flyout.</summary>
    private static async Task A11yFlowNavigation(FixtureContext c)
    {
        var log = new List<string>();
        var window = c.Window;
        try
        {
            foreach (var scope in new[] { "LTR", "window RTL", "NavigationPage RTL" })
            {
                try
                {
                    window.FlowDirection = scope == "window RTL" ? FlowDirection.RightToLeft : FlowDirection.MatchParent;
                    var first = new ContentPage { Title = "One", Content = new CLabel { Text = "first page" } };
                    var nav = new NavigationPage(first);
                    if (scope == "NavigationPage RTL") nav.FlowDirection = FlowDirection.RightToLeft;
                    c.Pages.Set(nav);
                    await c.WaitFor(() => first.IsLoaded, "the first page");
                    await nav.PushAsync(new ContentPage { Title = "Two", Content = new CLabel { Text = "second page" } }, false);
                    await c.Settle(600);
                    log.Add($"NavigationPage, {scope}: page eff {A11yPlatform.Effective(nav.CurrentPage)}; {A11yChrome(window, "One", "Back", "Two")}");
                }
                catch (Exception e)
                {
                    log.Add($"NavigationPage, {scope}: {e.GetType().Name}: {e.Message}");
                }
            }
            foreach (var scope in new[] { "LTR", "window RTL", "Shell RTL" })
            {
                try
                {
                    window.FlowDirection = scope == "window RTL" ? FlowDirection.RightToLeft : FlowDirection.MatchParent;
                    var shell = new Shell { FlyoutBehavior = FlyoutBehavior.Flyout, FlyoutHeader = new CLabel { Text = "Menu", HeightRequest = 60 } };
                    if (scope == "Shell RTL") shell.FlowDirection = FlowDirection.RightToLeft;
                    var item = new FlyoutItem { Title = "Section" };
                    item.Items.Add(new ShellContent { Title = "Alpha", Content = new ContentPage { Content = new CLabel { Text = "alpha page" } } });
                    item.Items.Add(new ShellContent { Title = "Beta", Content = new ContentPage { Content = new CLabel { Text = "beta page" } } });
                    shell.Items.Add(item);
                    c.Pages.Set(shell);
                    await c.WaitFor(() => shell.CurrentPage is { IsLoaded: true }, "the shell's page");
                    await c.Settle(600);
                    log.Add($"Shell tabs, {scope}: shell eff {A11yPlatform.Effective(shell)}; {A11yChrome(window, "Alpha", "Beta")}");
                    shell.FlyoutIsPresented = true;
                    await c.Settle(900);
                    log.Add($"Shell flyout open, {scope}: {A11yChrome(window, "Menu", "Section")}");
                    shell.FlyoutIsPresented = false;
                    await c.Settle(600);
                }
                catch (Exception e)
                {
                    log.Add($"Shell, {scope}: {e.GetType().Name}: {e.Message}");
                }
            }
            Check(log.Any(l => l.Contains("'Two'", StringComparison.Ordinal) || l.Contains("'Alpha'", StringComparison.Ordinal)), "the chrome reader finds a title or a tab (positive control)");
        }
        finally
        {
            window.FlowDirection = FlowDirection.MatchParent;
            A11yDump("A3 navigation chrome under RTL, plain MAUI", log);
        }
    }
}
