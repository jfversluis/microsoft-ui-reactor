using Microsoft.Maui.Controls.Shapes;
using Microsoft.UI.Reactor.Animation;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 905 §4.7 (4d-3): the gate's device fixtures, through Reactor's real registries and the product's own code.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> A11yFixtures() =>
    [
        .. Renderers.Select(r => new Fixture($"Flow_Layouts [{r.Name}]", c => FlowLayouts(c, r.Create()), 120)),
        .. Renderers.Select(r => new Fixture($"Flow_Walk [{r.Name}]", c => FlowWalk(c, r.Create()), 120)),
        new("Flow_Shell", FlowShell, 90),
        // A ghost needs the platform's animations: with them off its exit finishes at once and there is nothing to read.
        .. Renderers.Select(r => new Fixture($"Flow_Ghosts [{r.Name}]", Motion(c => FlowGhosts(c, r.Create(), r.Name)), 90)),
        .. Renderers.Select(r => new Fixture($"Flow_Locale [{r.Name}]", c => FlowLocale(c, r.Create()), 90)),
        .. Renderers.Select(r => new Fixture($"Semantics_Readback [{r.Name}]", c => SemanticsReadback(c, r.Create()), 120)),
        .. Renderers.Select(r => new Fixture($"Inclusion_Readback [{r.Name}]", c => InclusionReadback(c, r.Name), 600)),
        .. Renderers.Select(r => new Fixture($"Inclusion_Readback_Interaction [{r.Name}]", async c =>
        {
            A11yWithInteraction = true;
            try { await InclusionReadback(c, r.Name); }
            finally { A11yWithInteraction = false; }
        }, 600)),
        .. Renderers.Select(r => new Fixture($"Inclusion_DelegateChain [{r.Name}]", c => InclusionDelegateChain(c, r.Create()), 120)),
        .. Renderers.Select(r => new Fixture($"Inclusion_MovedOut [{r.Name}]", c => InclusionMovedOut(c, r.Name), 180)),
        .. Renderers.Select(r => new Fixture($"Geometry_Modifiers [{r.Name}]", c => GeometryModifiers(c, r.Create()), 120)),
        new("ZIndex_Bridged", ZIndexBridgedGate, 120),
        new("Lifecycle_RTL", LifecycleRtl, 120),
        .. Renderers.Select(r => new Fixture($"Gestures_Real [{r.Name}]", c => GesturesReal(c, r.Create()), 120)),
        .. Renderers.Select(r => new Fixture($"Host_Tree [{r.Name}]", c => HostTree(c, r.Create(), r.Name), 120)),
    ];

    /// <summary>
    /// Gate premise 8 (A16 through Reactor): the host's own accessibility tree (uiautomator on Android, XCUITest on the
    /// iOS simulators) for a plain label, an <c>.AccessibilityHidden()</c> label, an <c>.ExcludedWithChildren()</c>
    /// layout and a label whose <c>.AutomationName</c> is set and then cleared. The dumps are saved by the host; each is
    /// logged as <c>HOST-TREE &lt;registry&gt; &lt;state&gt; &lt;id&gt;</c> for the host-side check
    /// (<c>host-tree-check.py</c>), which asserts the plain text present (the positive control), the hidden text and the
    /// excluded child absent, the name present before the clear and gone after it, and an image with only an AutomationId
    /// never announced by it (AX3).
    /// </summary>
    private static async Task HostTree(FixtureContext c, ElementHandlerRegistry registry, string name)
    {
#if WINDOWS
        // Windows (spec 908): the tree UI Automation clients read is the window's automation peers, walked in process in
        // UIA's control view; the same assertions host-tree-check.py makes on the other platforms.
        Element WinTree(string? automationName) => VStack(8,
            Label("ht plain text").AutomationId("ht-plain"),
            Label("ht hidden text").AccessibilityHidden().AutomationId("ht-hidden"),
            VStack(Label("ht excluded child")).ExcludedWithChildren().AutomationId("ht-excluded"),
            Label("ht cleared text").AutomationName(automationName).AutomationId("ht-cleared"),
            Image(A11yImageSource()).Size(24, 24).AutomationId("ht-image")).Padding(20).AutomationId("ht-root");
        try
        {
            c.Show(WinTree("ht described name"), registry);
            await Loaded<IView>(c, "ht-cleared");
            await c.Settle(300);
            var set = WinControlView(c.Window);
            Console.WriteLine($"#   {name} set: [{string.Join(" | ", set)}]");
            c.Render(WinTree(null));
            await c.Drain();
            await c.Settle(300);
            var cleared = WinControlView(c.Window);
            Console.WriteLine($"#   {name} cleared: [{string.Join(" | ", cleared)}]");
            bool Has(List<string> tree, string text) => tree.Any(e => e.StartsWith(text + " ⟨", StringComparison.Ordinal));
            Check(Has(set, "ht plain text"), "the plain text is in the tree (positive control)");
            Check(!set.Any(e => e.Contains("ht hidden text", StringComparison.Ordinal)), "the hidden text is not");
            Check(!set.Any(e => e.Contains("ht excluded child", StringComparison.Ordinal)), "the excluded child is not");
            Check(Has(set, "ht described name"), "the automation name is announced while set");
            Check(!cleared.Any(e => e.Contains("ht described name", StringComparison.Ordinal)) && Has(cleared, "ht cleared text"), "after the clear the label's own text is announced");
            Check(!set.Concat(cleared).Any(e => e.StartsWith("ht-image ⟨", StringComparison.Ordinal)), "the image's AutomationId is never its announced name (AX3)");
        }
        finally
        {
            c.Unmount();
        }
        return;
#endif
#pragma warning disable CS0162 // the Windows branch above returns
        var hosted = OperatingSystem.IsAndroid() ? Environment.GetEnvironmentVariable("REACTOR_HOST_A11Y_DUMP") == "1" : A11yPlatform.HostGestures;
        if (!hosted)
            throw new SkipException("needs the host's tree: REACTOR_HOST_A11Y_DUMP=1 on Android, or host-gestures.py with REACTOR_HOST_GESTURES=1 on an iOS simulator");
        Element Tree(string? automationName) => VStack(8,
            Label("ht plain text").AutomationId("ht-plain"),
            Label("ht hidden text").AccessibilityHidden().AutomationId("ht-hidden"),
            VStack(Label("ht excluded child")).ExcludedWithChildren().AutomationId("ht-excluded"),
            Label("ht cleared text").AutomationName(automationName).AutomationId("ht-cleared"),
            // AX3: an image with only an AutomationId: the id identifies it, it is never its announced name.
            Image(A11yImageSource()).Size(24, 24).AutomationId("ht-image")).Padding(20).AutomationId("ht-root");
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            c.Show(Tree("ht described name"), registry);
            await Loaded<IView>(c, "ht-cleared");
            await c.Settle(300);
            await A11yHostDump(c, $"{name} set");
            Console.WriteLine($"HOST-TREE {name} set {s_dumps}");
            c.Render(Tree(null));
            await c.Drain();
            await c.Settle(300);
            await A11yHostDump(c, $"{name} cleared");
            Console.WriteLine($"HOST-TREE {name} cleared {s_dumps}");
        }
        finally
        {
            c.Unmount();
        }
#pragma warning restore CS0162
    }

#if WINDOWS
    /// <summary>The window's automation peers in UIA's control view: "name ⟨automation id, control type⟩", depth first.</summary>
    private static List<string> WinControlView(Window window)
    {
        var entries = new List<string>();
        var content = (window.Handler?.PlatformView as Microsoft.UI.Xaml.Window)?.Content ?? throw new CheckFailedException("no window content");
        void Walk(Microsoft.UI.Xaml.Automation.Peers.AutomationPeer peer)
        {
            if (peer.IsControlElement()) entries.Add($"{peer.GetName()} ⟨{peer.GetAutomationId()}, {peer.GetAutomationControlType()}⟩");
            foreach (var child in peer.GetChildren() ?? []) Walk(child);
        }
        // Panels have no peer of their own (CreatePeerForElement returns null): their peerless parts are descended by the
        // visual tree, and each element with a peer contributes its peer subtree, as UIA's tree is built.
        void Visual(Microsoft.UI.Xaml.DependencyObject node)
        {
            if (node is Microsoft.UI.Xaml.UIElement element
                && Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(element) is { } peer)
            {
                Walk(peer);
                return;
            }
            for (var i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node); i++)
                Visual(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
        }
        Visual(content);
        return entries;
    }
#endif

    // ── Flow direction ─────────────────────────────────────────────────────

    private static Element GateFlowTree(FlowDirection? root, bool extra = false)
    {
        var tree = (ViewElement)A11yFlowElement(extra);
        return root is { } d ? tree.FlowDirection(d) : tree;
    }

    /// <summary>What a view tree shows: each layout's children's places, the native attributes, the text's side.</summary>
    private static string FlowState(FixtureContext c, bool attributes = true)
    {
        IView? Find(string id) => c.TryFind<IView>(v => v.AutomationId == id);
        var rows = string.Join(" | ", new[]
        {
            A11yRow(Find, "hs", "h0", "h1", "h2"), A11yRow(Find, "g", "g0", "g1", "g2"), A11yRow(Find, "fl", "f0", "f1", "f2"),
            A11yRow(Find, "al", "a0"), A11yRow(Find, "xs", "x0", "x1"),
        }.Select(r => attributes ? r : System.Text.RegularExpressions.Regex.Replace(r, @"\[[^\]]*\] ", "")));
        var sides = $"lbl {(Find("lbl") is { } l ? A11ySide(l) : "-")}, xl {(Find("xl") is { } x ? A11ySide(x) : "-")}";
        var dirs = attributes ? "; " + string.Join(", ", new[] { "root", "hs", "h0", "x0", "xl", "lbl" }.Select(id => Find(id) is { } v ? $"{id} {A11yPlatform.Direction(v)}" : $"{id} -")) : "";
        return rows + "; " + sides + dirs;
    }

    /// <summary>
    /// <see cref="FlowState"/> once the labels' text is on screen: their ink is the side reader's input, and a capture
    /// taken before the window repainted reads no ink at all (once on Windows CI, after a flip). Waits up to 2 s, then
    /// reads whatever shows.
    /// </summary>
    private static async Task<string> FlowStateRead(FixtureContext c)
    {
        bool Inked(string id) => c.TryFind<IView>(v => v.AutomationId == id) is not { } v || A11yInk(v).StartsWith("ink ", StringComparison.Ordinal);
        try
        {
            await c.WaitFor(() => Inked("lbl") && Inked("xl"), "the labels' text on screen", 2000);
        }
        catch (CheckFailedException)
        {
        }
        return FlowState(c);
    }

    private static async Task<string> FreshFlow(FixtureContext c, ElementHandlerRegistry registry, FlowDirection? root)
    {
        c.Unmount(keepWindowPage: true);
        c.Show(GateFlowTree(root), registry);
        await Loaded<IView>(c, "ent");
        // Laid out, not just loaded: a run's first mount can be sampled before its first arrange (the iPad, once).
        await c.WaitFor(() => c.TryFind<IView>(v => v.AutomationId == "hs") is { } hs && Platform.WindowFrame(hs).Width > 0, "the stack laid out");
        await c.Settle(400);
        return await FlowStateRead(c);
    }

    /// <summary>
    /// FD2–FD4, FD7 (gate premises 1, 2): a declared direction set, updated and cleared after mount reads exactly what a
    /// fresh mount of the same declaration reads — every layout's places, the text's side, every native attribute — anchored
    /// Controls views included; and in the arrange that mirrors the layouts, the anchored label is already right to left.
    /// </summary>
    private static async Task FlowLayouts(FixtureContext c, ElementHandlerRegistry registry)
    {
        var log = new List<string>();
        try
        {
            var ltr = await FreshFlow(c, registry, null);
            var rtl = await FreshFlow(c, registry, FlowDirection.RightToLeft);
            var explicitLtr = await FreshFlow(c, registry, FlowDirection.LeftToRight);
            log.Add("fresh LTR: " + ltr);
            log.Add("fresh RTL: " + rtl);
            Check(rtl.Contains("h0@260", StringComparison.Ordinal) && rtl.Contains("lbl right, xl right", StringComparison.Ordinal),
                $"a fresh RTL mount mirrors and right-aligns, the anchored label included (positive control): {rtl}");

            await FreshFlow(c, registry, null);
            IView? Find(string id) => c.TryFind<IView>(v => v.AutomationId == id);
            var h0 = Find("h0")!;
            var xl = Find("xl")!;
            var hsX = Platform.WindowFrame(Find("hs")!).X;
            var mirroredFrames = 0;
            var wrongFrames = new List<string>();
            using (new FrameWatch(() =>
            {
                // Once the stack has mirrored (an arrange ran), the anchored label must already be right to left.
                if (Platform.WindowFrame(h0).X - hsX < 200) return;
                mirroredFrames++;
                if (A11yPlatform.IsRtl(xl) != true) wrongFrames.Add(A11yPlatform.Direction(xl));
            }))
            {
                c.Render(GateFlowTree(FlowDirection.RightToLeft));
                await c.Drain();
                await c.Settle(500);
            }
            var flipped = await FlowStateRead(c);
            log.Add($"flipped to RTL: {flipped} (frames after the mirror {mirroredFrames}, wrong {wrongFrames.Count})");
            Check(flipped == rtl, $"a flip to RTL equals a fresh RTL mount:\n  flipped {flipped}\n  fresh   {rtl}");
            Check(mirroredFrames > 0, "the frame sampler saw the mirrored layout (positive control)");
            Check(wrongFrames.Count == 0, $"no frame after the mirror shows the anchored label left to right: [{string.Join(", ", wrongFrames)}]");

            c.Render(GateFlowTree(null));
            await c.Drain();
            await c.Settle(500);
            var cleared = await FlowStateRead(c);
            log.Add("cleared: " + cleared);
            Check(cleared == ltr, $"a clear equals a fresh mount (FD4):\n  cleared {cleared}\n  fresh   {ltr}");

            c.Render(GateFlowTree(FlowDirection.RightToLeft, extra: true));
            await Loaded<IView>(c, "h3");
            await c.Settle(400);
            log.Add("RTL with h3 added by a render: " + await FlowStateRead(c));
            Check(A11yRow(Find, "hs", "h0", "h1", "h2", "h3").Contains("h3@140", StringComparison.Ordinal), "a child added under RTL lands mirrored");

            c.Render(GateFlowTree(FlowDirection.LeftToRight));
            await c.Drain();
            await c.Settle(500);
            var toLtr = await FlowStateRead(c);
            log.Add("explicit LTR: " + toLtr);
            Check(toLtr == explicitLtr, $"an explicit LTR equals a fresh explicit-LTR mount:\n  updated {toLtr}\n  fresh   {explicitLtr}");

            if (FlowRepair.Port.Repairs) await FlowCounts(c, registry, log);
        }
        finally
        {
            DirectView.MeasureInvalidated = null;
            A11yDump("Flow_Layouts", log);
            c.Unmount();
        }
    }

    /// <summary>
    /// Gate premise 2's counts (Apple platforms, where Reactor repairs): a fresh RTL mount repairs the anchored label at its
    /// connect and nothing at arrange; a flip writes and invalidates (the positive control); a forced re-arrange with nothing
    /// changed runs the arrange check, writes nothing and invalidates nothing; and a change only the arrange repair can fix
    /// (the layout's native attribute written outside Reactor and MAUI, as a ref could, the anchored view in the window).
    /// </summary>
    private static async Task FlowCounts(FixtureContext c, ElementHandlerRegistry registry, List<string> log)
    {
        var (connect0, arrange0) = (FlowRepair.ConnectRepairs, FlowRepair.ArrangeRepairs);
        await FreshFlow(c, registry, FlowDirection.RightToLeft);
        var direct = c.TryFind<IView>(v => v.AutomationId == "root") is DirectView;
        var (mountConnect, mountArrange) = (FlowRepair.ConnectRepairs - connect0, FlowRepair.ArrangeRepairs - arrange0);
        log.Add($"counts: RTL mount: connect repairs {mountConnect}, arrange repairs {mountArrange}");
        if (direct)
        {
            Check(mountConnect > 0, $"the anchored label is repaired at its connect (positive control): {mountConnect}");
            Check(mountArrange == 0, $"a fresh mount leaves the arrange nothing to repair: {mountArrange}");
        }

        var invalidations = 0;
        DirectView.MeasureInvalidated = _ => invalidations++;
        var writes0 = FlowRepair.Writes;
        // RTL → inherit: MAUI leaves the views stale on both registries, so the walk writes (the positive control).
        c.Render(GateFlowTree(null));
        await c.Drain();
        await c.Settle(400);
        var (flipWrites, flipInvalidations) = (FlowRepair.Writes - writes0, invalidations);
        var (writes1, checks1, repairs1) = (FlowRepair.Writes, FlowRepair.ArrangeChecks, FlowRepair.ArrangeRepairs);
        var root = c.ById<IView>("root");
        InvalidateLayouts(root);
        invalidations = 0;
        await c.Settle(400);
        var (rearrangeWrites, rearrangeChecks, rearrangeInvalidations) = (FlowRepair.Writes - writes1, FlowRepair.ArrangeChecks - checks1, invalidations);
        log.Add($"counts: flip writes {flipWrites}, invalidations {flipInvalidations}; forced re-arrange writes {rearrangeWrites}, checks {rearrangeChecks}, repairs {FlowRepair.ArrangeRepairs - repairs1}, invalidations {rearrangeInvalidations}");
        Check(flipWrites > 0 && (!direct || flipInvalidations > 0), $"a flip writes and invalidates (positive control): {flipWrites}, {flipInvalidations}");
        Check(rearrangeWrites == 0 && rearrangeInvalidations == 0, $"an unchanged re-arrange writes nothing and invalidates nothing: {rearrangeWrites}, {rearrangeInvalidations}");
        if (direct) Check(rearrangeChecks > 0, $"the re-arrange ran the arrange check (positive control): {rearrangeChecks}");
        DirectView.MeasureInvalidated = null;

        if (!direct) return;
        // Only the arrange repair can fix this: no declared change (no walk), and the anchored label is already in the window.
        // The root is written the other way from what the inherited tree resolved to (right to left under an RTL locale).
        var xl = c.ById<IView>("xl");
        var wasRtl = A11yPlatform.IsRtl(xl) == true;
        A11yPlatform.WriteNativeDirection(root, wasRtl ? FlowDirection.LeftToRight : FlowDirection.RightToLeft);
        var before = A11yPlatform.Direction(xl);
        Check(A11yPlatform.IsRtl(xl) == wasRtl, $"the anchored label keeps its direction after the outside write (positive control): {before}");
        var arrange2 = FlowRepair.ArrangeRepairs;
        root.InvalidateMeasure();
        await c.Settle(400);
        log.Add($"counts: the root's attribute written outside Reactor: xl {before} → {A11yPlatform.Direction(xl)}, arrange repairs {FlowRepair.ArrangeRepairs - arrange2}");
        Check(A11yPlatform.IsRtl(xl) == !wasRtl && FlowRepair.ArrangeRepairs - arrange2 > 0, $"the next arrange repairs it: {A11yPlatform.Direction(xl)}, {FlowRepair.ArrangeRepairs - arrange2}");
    }

    private static void InvalidateLayouts(IView view)
    {
        if (view is Microsoft.Maui.ILayout) view.InvalidateMeasure();
        if (view is IVisualTreeElement visual)
            foreach (var child in visual.GetVisualChildren())
                if (child is IView v) InvalidateLayouts(v);
    }

    /// <summary>Every on-screen row read, and all on <paramref name="side"/>: a read with no rows proves nothing.</summary>
    private static void CheckSides(string sides, string side, string what) =>
        Check(sides.StartsWith(side + " ×", StringComparison.Ordinal) && !sides.Contains(',', StringComparison.Ordinal), $"{what}: every on-screen row reads {side}, and there is one: {sides}");

    /// <summary>
    /// The numbers of the rows inside the list's viewport ("row 17" → 17): a list keeps prefetched and spare cells in the
    /// window beyond its bounds, so being in the window isn't being shown.
    /// </summary>
    private static HashSet<int> CellRows(FixtureContext c)
    {
        var viewport = Platform.WindowFrame(c.Find<Microsoft.Maui.Controls.CollectionView>());
        return [.. c.FindAll<IView>(v => v is ILabel l && l.Text?.StartsWith("row ", StringComparison.Ordinal) == true && v.Handler is not null && OnScreen(v)
                && Platform.WindowFrame(v) is var f && f.Bottom > viewport.Top + 1 && f.Top < viewport.Bottom - 1)
            .Select(v => int.Parse(((ILabel)v).Text![4..], System.Globalization.CultureInfo.InvariantCulture))];
    }

    /// <summary>
    /// <see cref="CellSides"/> once every on-screen row's text is on screen: a row the list has just realized can be read
    /// before the window repainted it, and reads no ink at all (Windows CI, 3 times in about 650 runs, each a newly realized
    /// row after a scroll or a flip: "?(no ink) ×1"), as <see cref="FlowStateRead"/> found for the labels; and one read found no
    /// on-screen row at all. Waits up to 2 s, then reads whatever shows; a side
    /// is never waited for.
    /// </summary>
    private static async Task<string> CellSidesRead(FixtureContext c)
    {
        try
        {
            await c.WaitFor(() => CellSides(c) is { Length: > 0 } sides && !sides.Contains("no ink", StringComparison.Ordinal), "an on-screen row, each with its text on screen", 2000);
        }
        catch (CheckFailedException)
        {
        }
        return CellSides(c);
    }

    private static string CellSides(FixtureContext c)
    {
        // Only cells on screen: a recycler's detached spares keep their last layout until they are attached again.
        var cells = c.FindAll<IView>(v => v is ILabel l && l.Text?.StartsWith("row ", StringComparison.Ordinal) == true && v.Handler is not null && OnScreen(v)).ToList();
        return string.Join(", ", cells.GroupBy(A11ySide).OrderBy(g => g.Key).Select(g => $"{g.Key} ×{g.Count()}"));
    }

    /// <summary>
    /// Mac Catalyst: a list's cells are released after its unmount, by the GC; until then a cell's content can still be
    /// laid out, and when its cell's managed peer is already queued for finalization MAUI's safe-area walk can't marshal
    /// the cell (spec 905 §4.12, a pre-existing race the gate's timing exposed). Collect them here, not in the next fixture.
    /// </summary>
    private static async Task LetCellsGo(FixtureContext c)
    {
        await c.Settle(300);
        for (var i = 0; i < 2; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        await c.Settle(300);
    }

    private static bool OnScreen(IView view)
    {
#if IOS || MACCATALYST
        return view.Handler?.PlatformView is UIKit.UIView { Window: not null, Hidden: false };
#elif ANDROID
        return view.Handler?.PlatformView is Android.Views.View { IsAttachedToWindow: true, IsShown: true } v && v.GetGlobalVisibleRect(new Android.Graphics.Rect());
#elif WINDOWS
        // In the window and wholly inside it: a list taller than the window lays out rows below its bottom edge, and the
        // screen there isn't theirs.
        if (view.Handler?.PlatformView is not Microsoft.UI.Xaml.FrameworkElement { IsLoaded: true, XamlRoot: { } root } native
            || native.Visibility != Microsoft.UI.Xaml.Visibility.Visible) return false;
        // The slot MAUI arranged the view in (what the ink reader captures): a text block is only as tall as its text.
        var outer = (view.Handler as IViewHandler)?.ContainerView as Microsoft.UI.Xaml.FrameworkElement ?? native;
        var b = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(outer) is Microsoft.UI.Xaml.UIElement parent
            ? WinUITree.Bounds(parent, Microsoft.UI.Xaml.Controls.Primitives.LayoutInformation.GetLayoutSlot(outer))
            : WinUITree.Bounds(native);
        return b.Width > 0 && b.Left >= 0 && b.Top >= 0 && b.Right <= root.Size.Width && b.Bottom <= root.Size.Height && WinNative.ShowsWhole(native, b);
#else
        return true;
#endif
    }

    /// <summary>
    /// FD4 (gate premise 1): a CollectionView's realized cells take a flip and a clear, and cells realized afterwards (a
    /// scroll) are right too, on both registries.
    /// </summary>
    private static async Task FlowWalk(FixtureContext c, ElementHandlerRegistry registry)
    {
        var log = new List<string>();
        var items = Enumerable.Range(0, 200).Select(i => $"row {i}").ToList();
        Element Tree(FlowDirection? d)
        {
            var list = CollectionView(items, s => s, s => Label(s).FontSize(20).TextColor(MColors.Black).BackgroundColor(MColors.White).Width(300).Height(44)).Height(500).AutomationId("list");
            var root = VStack(list).Padding(10).AutomationId("root");
            return d is { } x ? root.FlowDirection(x) : root;
        }
        try
        {
            c.Show(Tree(FlowDirection.RightToLeft), registry);
            await c.WaitFor(() => c.TryFind<IView>(v => v is ILabel { Text: "row 0" } && v.Handler is not null) is not null, "row 0");
            await c.Settle(500);
            var freshRtl = await CellSidesRead(c);
            log.Add("fresh RTL: " + freshRtl);
            CheckSides(freshRtl, "right", "a fresh RTL list (positive control)");

            c.Unmount(keepWindowPage: true);
            c.Show(Tree(null), registry);
            await c.WaitFor(() => c.TryFind<IView>(v => v is ILabel { Text: "row 0" } && v.Handler is not null) is not null, "row 0");
            await c.Settle(500);
            c.Render(Tree(FlowDirection.RightToLeft));
            await c.Drain();
            await c.Settle(500);
            var flipped = await CellSidesRead(c);
            log.Add("flipped to RTL: " + flipped);
            CheckSides(flipped, "right", "every realized cell takes the flip");
            var beforeScroll = CellRows(c);

            var list = c.Find<Microsoft.Maui.Controls.CollectionView>();
            list.ScrollTo(150, position: ScrollToPosition.Start, animate: false);
            await c.Settle(800);
            var late = await CellSidesRead(c);
            log.Add("scrolled to 150 under RTL (late cells): " + late);
            CheckSides(late, "right", "cells realized after the flip");
            var lateRows = CellRows(c);
            Check(lateRows.Any(r => r >= 150 && !beforeScroll.Contains(r)), $"the late read includes a newly realized row: [{string.Join(",", lateRows.Order())}]");

            c.Render(Tree(null));
            await c.Drain();
            await c.Settle(500);
            var cleared = await CellSidesRead(c);
            log.Add("cleared: " + cleared);
            CheckSides(cleared, "left", "every realized cell takes the clear");
            var beforeBack = CellRows(c);
            list.ScrollTo(20, position: ScrollToPosition.Start, animate: false);
            await c.Settle(800);
            var lateCleared = await CellSidesRead(c);
            log.Add("scrolled back to 20 (late cells after the clear): " + lateCleared);
            CheckSides(lateCleared, "left", "cells realized after the clear");
            var backRows = CellRows(c);
            Check(backRows.Any(r => r < 60 && !beforeBack.Contains(r)), $"the late read includes a newly realized row: [{string.Join(",", backRows.Order())}]");
        }
        finally
        {
            A11yDump("Flow_Walk", log);
            c.Unmount();
            await LetCellsGo(c);
        }
    }

    /// <summary>FD4, FD5 (gate premise 1): a Shell flipped and cleared; its page's content reads as a fresh mount's.</summary>
    private static async Task FlowShell(FixtureContext c)
    {
        var log = new List<string>();
        Element Tree(FlowDirection? d)
        {
            var shell = Shell(null, null, TabBar(
                ShellTab("a", "Alpha", Page("Alpha", VStack(Label("alpha text").FontSize(20).TextColor(MColors.Black).BackgroundColor(MColors.White).Width(300).HorizontalOptions(LayoutOptions.Start).AutomationId("alpha")).Padding(20))),
                ShellTab("b", "Beta", Page("Beta", Label("beta").AutomationId("beta")))));
            return d is { } x ? shell.FlowDirection(x) : shell;
        }
        try
        {
            c.Show(Tree(null));
            var shell = await LoadedPage<ReactorShell>(c);
            await Loaded<IView>(c, "alpha");
            await c.Settle(500);
            var fresh = $"{A11ySide(c.ById<IView>("alpha"))} {A11yPlatform.Direction(c.ById<IView>("alpha"))}";
            c.Render(Tree(FlowDirection.RightToLeft));
            await c.Drain();
            await c.Settle(600);
            var rtl = $"{A11ySide(c.ById<IView>("alpha"))} {A11yPlatform.Direction(c.ById<IView>("alpha"))}";
            c.Render(Tree(null));
            await c.Drain();
            await c.Settle(800);
            var cleared = $"{A11ySide(c.ById<IView>("alpha"))} {A11yPlatform.Direction(c.ById<IView>("alpha"))}";
            var page = (Page)shell.CurrentPage;
            log.Add($"fresh {fresh}; Shell RTL {rtl}; cleared {cleared}; the page's own direction {(page.IsSet(VisualElement.FlowDirectionProperty) ? page.FlowDirection : "unset")}");
            Check(rtl.StartsWith("right", StringComparison.Ordinal), $"the Shell's RTL reaches its page (positive control): {rtl}");
            Check(cleared == fresh, $"after the Shell's clear the page reads as a fresh mount: {cleared} vs {fresh}");
            Check(!page.IsSet(VisualElement.FlowDirectionProperty), "the page's declared direction (none) was restored");
        }
        finally
        {
            A11yDump("Flow_Shell", log);
            c.Unmount();
        }
    }

    /// <summary>
    /// FD11, B2 (gate premise 6): a direct-layout ghost with anchored Controls children, exiting under RTL while its parent
    /// flips to LTR and then clears: the ghost's content, anchored children included, stays right to left.
    /// </summary>
    private static async Task FlowGhosts(FixtureContext c, ElementHandlerRegistry registry, string name)
    {
        var log = new List<string>();
        var present = true;
        FlowDirection? rootDirection = FlowDirection.RightToLeft;
        LabelElement Text(string text, string id) => Label(text).FontSize(20).TextColor(MColors.Black).BackgroundColor(MColors.White).Width(300).HorizontalOptions(LayoutOptions.Start).AutomationId(id);
        Element Tree()
        {
            var ghost = present
                ? VStack(Text("ghost text", "g-direct"),
                    FlexLayout(Text("flex text", "g-flex-child")).Width(320).Height(40).AutomationId("g-flex"),
                    Text("tapped text", "g-tapped").OnTap(static () => { }))
                    .AutomationId("ghost").Transition(Transition.Fade, Curve.Linear(4000))
                : null;
            var root = VStack(8, Text("keep text", "keep"), ghost).Padding(20).AutomationId("root");
            return rootDirection is { } d ? root.FlowDirection(d) : root;
        }
        try
        {
            c.Show(Tree(), registry);
            await Loaded<IView>(c, "g-tapped");
            await c.Settle(4400);
            string Sides(params string[] ids) => string.Join(", ", ids.Select(id => $"{id} {A11ySide(c.ById<IView>(id))} {A11yPlatform.Direction(c.ById<IView>(id))}"));
            var ids = new[] { "g-direct", "g-flex-child", "g-tapped" };
            // B2: what MAUI resolves for the Controls views (their EffectiveFlowDirection, through the ghost's bridge on
            // the direct registry): what MAUI's own remaps and app code read.
            var controlsIds = ids.Where(id => c.ById<IView>(id) is VisualElement).ToArray();
            bool ManagedRtl(string id) => (((IVisualElementController)c.ById<VisualElement>(id)).EffectiveFlowDirection & EffectiveFlowDirection.RightToLeft) != 0;
            string Managed() => string.Join(", ", controlsIds.Select(id => $"{id} {(ManagedRtl(id) ? "RTL" : "LTR")}"));
            log.Add("before the exit (RTL): " + Sides(ids.Prepend("keep").ToArray()) + "; resolved " + Managed());
            Check(ids.All(id => A11yPlatform.IsRtl(c.ById<IView>(id)) == true), $"the ghost-to-be is right to left before the exit (positive control): {Sides(ids)}");
            Check(controlsIds.Length > 0 && controlsIds.All(ManagedRtl), $"MAUI resolves the Controls views right to left before the exit (positive control): {Managed()}");
            present = false;
            c.Render(Tree());
            await c.Drain();
            await c.Settle(200);
            rootDirection = FlowDirection.LeftToRight;
            c.Render(Tree());
            await c.Drain();
            await c.Settle(400);
            log.Add("parent flipped to LTR during the exit: " + Sides(ids.Prepend("keep").ToArray()) + "; resolved " + Managed());
            Check(A11yPlatform.IsRtl(c.ById<IView>("keep")) == false, "the live sibling took the flip (positive control)");
            Check(ids.All(id => A11yPlatform.IsRtl(c.ById<IView>(id)) == true), $"the ghost's content, anchored children included, stays right to left: {Sides(ids)}");
            Check(controlsIds.All(ManagedRtl), $"MAUI still resolves the ghost's Controls views right to left (B2: the bridge carries the freeze): {Managed()}");
            rootDirection = null;
            c.Render(Tree());
            await c.Drain();
            await c.Settle(400);
            log.Add("parent cleared during the exit: " + Sides(ids.Prepend("keep").ToArray()) + "; resolved " + Managed());
            Check(ids.All(id => A11yPlatform.IsRtl(c.ById<IView>(id)) == true), $"after the clear too: {Sides(ids)}");
            Check(controlsIds.All(ManagedRtl), $"and MAUI's resolution too: {Managed()}");

            // A reconnect during the exit (AX7, FD11): the anchored Controls label leaves its layout, its handler
            // disconnects, and it goes back: the new native keeps the frozen direction and the isolation.
            var tapped = c.ById<IView>("g-tapped");
            var parent = DirectLayout.VisualParentOf(tapped) is { } owner ? (IList<IView>)owner
                : (IList<IView>)((Microsoft.Maui.Controls.Element)tapped).Parent!;
            var index = parent.IndexOf(tapped);
            var oldNative = A11yPlatform.Native(tapped);
            parent.RemoveAt(index);
            tapped.Handler?.DisconnectHandler();
            if (tapped.Handler is not null) tapped.Handler = null;
            parent.Insert(index, tapped);
            await c.Settle(400);
            var reconnected = !ReferenceEquals(oldNative, A11yPlatform.Native(tapped));
            log.Add($"g-tapped reconnected ({(reconnected ? "new native" : "same native")}): {Sides("g-tapped")}; exposed [{string.Join(" | ", A11yPlatform.Exposed(c.ById<IView>("root")))}]");
            Check(reconnected, "the reconnect made a new native (positive control)");
            Check(A11yPlatform.IsRtl(tapped) == true, $"the reconnected native keeps the frozen direction: {Sides("g-tapped")}");
            Check(!A11yPlatform.Exposed(c.ById<IView>("root")).Any(n => n.Contains("tapped", StringComparison.Ordinal)), "the reconnected native stays isolated");
            Check(!A11yPlatform.Exposed(c.ById<IView>("root")).Any(n => n.Contains("ghost", StringComparison.Ordinal) || n.Contains("flex text", StringComparison.Ordinal) || n.Contains("tapped", StringComparison.Ordinal)),
                $"the ghost stays isolated: [{string.Join(" | ", A11yPlatform.Exposed(c.ById<IView>("root")))}]");
        }
        finally
        {
            A11yDump($"Flow_Ghosts [{name}]", log);
            c.Unmount();
        }
    }

    /// <summary>FD10 (gate premise 7): under an RTL system locale, nothing declared, an explicit LTR, then a clear.</summary>
    private static async Task FlowLocale(FixtureContext c, ElementHandlerRegistry registry)
    {
        var page = c.Window.Page;
        if (OperatingSystem.IsWindows())
            throw new SkipException("MAUI on Windows doesn't mirror an app launched in a right-to-left language: its managed direction resolves right to left, " +
                "but the window's XAML content and every layout stay left to right, plain MAUI's as Reactor's (W46)");
        if (A11yLocaleIsRtl() is not true)
            throw new SkipException($"the app's locale isn't right to left ({A11yLocale()}); run with REACTOR_APP_LOCALE=ar");
        var log = new List<string>();
        try
        {
            var none = await FreshFlow(c, registry, null);
            log.Add("nothing declared: " + none);
            Check(none.Contains("h0@260", StringComparison.Ordinal) && none.Contains("lbl right, xl right", StringComparison.Ordinal), $"the locale mirrors everything, anchored views included: {none}");
            var freshLtr = await FreshFlow(c, registry, FlowDirection.LeftToRight);
            await FreshFlow(c, registry, null);
            c.Render(GateFlowTree(FlowDirection.LeftToRight));
            await c.Drain();
            await c.Settle(500);
            var ltr = await FlowStateRead(c);
            log.Add("explicit LTR: " + ltr);
            Check(ltr == freshLtr, $"an explicit LTR reaches every view, anchored ones included (FD7):\n  updated {ltr}\n  fresh   {freshLtr}");
            c.Render(GateFlowTree(null));
            await c.Drain();
            await c.Settle(500);
            var cleared = await FlowStateRead(c);
            log.Add("cleared: " + cleared);
            Check(cleared == none, $"a clear returns to the locale's direction (FD4):\n  cleared {cleared}\n  fresh   {none}");
        }
        finally
        {
            A11yDump("Flow_Locale", log);
            c.Unmount();
        }
    }

    private static bool? A11yLocaleIsRtl()
    {
#if IOS || MACCATALYST
        return UIKit.UIApplication.SharedApplication.UserInterfaceLayoutDirection == UIKit.UIUserInterfaceLayoutDirection.RightToLeft;
#elif ANDROID
        return Android.App.Application.Context.Resources?.Configuration?.LayoutDirection == Android.Views.LayoutDirection.Rtl;
#elif WINDOWS
        return AppInfo.Current.RequestedLayoutDirection == Microsoft.Maui.ApplicationModel.LayoutDirection.RightToLeft;
#else
        return null;
#endif
    }

    // ── Accessibility ──────────────────────────────────────────────────────

    private static readonly string[] SemanticKinds = ["label", "button", "image", "layout", "entry"];

    /// <summary>AX1, AX2 (gate premise 3): a view whose semantics are cleared reads back as a fresh one.</summary>
    private static async Task SemanticsReadback(FixtureContext c, ElementHandlerRegistry registry)
    {
        var log = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            foreach (var kind in SemanticKinds)
            {
                foreach (var (name, set, update) in new (string, Func<ViewElement, ViewElement>, Func<ViewElement, ViewElement>?)[]
                {
                    ("all three", e => e.Semantics("D", "H", SemanticHeadingLevel.Level1), null),
                    ("a heading alone", e => e.HeadingLevel(SemanticHeadingLevel.Level2), null),
                    ("a hint alone", e => e.HelpText("T"), null),
                    ("WinUI's names", e => e.AutomationName("N").HelpText("T"), null),
                    ("set, updated, cleared", e => e.Semantics("D", "H", SemanticHeadingLevel.Level1), e => e.Semantics("D2", "H2", SemanticHeadingLevel.Level2)),
                })
                {
                    var plain = A11yInclusionSubject(kind, null);
                    c.Unmount(keepWindowPage: true);
                    c.Show(VStack(8, Label("anchor"), plain).Padding(20).AutomationId("root"), registry);
                    var root = await Loaded<IView>(c, "root");
                    await c.WaitFor(() => ((IList<IView>)root)[1].Handler?.PlatformView is not null, "the subject");
                    await c.Settle(300);
                    var subject = ((IList<IView>)root)[1];
                    var fresh = A11yPlatform.Describe(subject) + " | " + string.Join(" | ", A11yPlatform.Exposed(root));
                    c.Render(VStack(8, Label("anchor"), set(plain)).Padding(20).AutomationId("root"));
                    await c.Drain();
                    await c.Settle(250);
                    var described = A11yPlatform.Describe(subject);
                    if (update is not null)
                    {
                        c.Render(VStack(8, Label("anchor"), update(plain)).Padding(20).AutomationId("root"));
                        await c.Drain();
                        await c.Settle(250);
                        var updated = A11yPlatform.Describe(subject);
                        log.Add($"{kind}, {name}: updated {updated}");
                        Check(updated != described, $"{kind}, {name}: the update reached the platform: {updated}");
                    }
                    c.Render(VStack(8, Label("anchor"), plain).Padding(20).AutomationId("root"));
                    await c.Drain();
                    await c.Settle(250);
                    var cleared = A11yPlatform.Describe(subject) + " | " + string.Join(" | ", A11yPlatform.Exposed(root));
                    log.Add($"{kind}, {name}: set {described}; cleared {cleared}; fresh {fresh}");
                    Check(described != fresh.Split(" | ")[0], $"{kind}, {name}: the set reached the platform (positive control): {described}");
                    Check(cleared == fresh, $"{kind}, {name}: the clear reads as a fresh view:\n  cleared {cleared}\n  fresh   {fresh}");
                }
            }
        }
        finally
        {
            A11yDump("Semantics_Readback", log);
            c.Unmount();
        }
    }

    private static ViewElement Declared(ViewElement e, bool? inTree, bool? excluded)
    {
        if (inTree is { } t) e = e.IsInAccessibleTree(t);
        if (excluded is { } x) e = e.ExcludedWithChildren(x);
        return e;
    }

    /// <summary>
    /// AX4–AX6 (gate premises 3, 4): every final state (description × IsInAccessibleTree × ExcludedWithChildren), reached
    /// from a dirty native (described and hidden) and from a plain one, reads as a fresh mount of the same declarations, for
    /// a label, an image, a button and a layout; and a late SemanticProperties write after AccessibilityHidden stays hidden.
    /// </summary>
    private static async Task InclusionReadback(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var mismatches = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            async Task<(IView Root, IView Subject)> Mount(Element tree, bool subject = false)
            {
                c.Unmount(keepWindowPage: true);
                c.Show(tree, A11yRegistry(variant));
                var root = await Loaded<IView>(c, "root");
                await c.WaitFor(() => ((IList<IView>)root)[1].Handler?.PlatformView is not null, "the subject's platform view");
                await c.Settle(250);
                // The walk's positive control: the plain anchor is exposed in every state, so a reading taken before the
                // platform's accessibility tree caught up (once on Windows: a fresh mount read "exposed []") isn't used.
                await c.WaitFor(() => A11yPlatform.Exposed(root).Any(n => n.Contains("anchor", StringComparison.Ordinal)), "the anchor exposed (the walk's positive control)", 3000);
                // Inclusion_Readback_Interaction: the readback runs with every 4e-1 recognizer really on the subject.
                var recognizers = (((IList<IView>)root)[1] as View)?.GestureRecognizers.Count ?? 0;
                if (subject && A11yWithInteraction && recognizers < 5) mismatches.Add($"the subject carries {recognizers} recognizers, not the five 4e-1 ones");
                return (root, ((IList<IView>)root)[1]);
            }
            Element Tree(string kind, string? d, bool? t, bool? x) =>
                VStack(8, Label("anchor"), Declared(A11yInclusionSubject(kind, d), t, x)).Padding(20).AutomationId("root");
            var states = (from d in new string?[] { null, "D" } from t in new bool?[] { null, true, false } from x in new bool?[] { null, true, false } select (d, t, x)).ToList();
            foreach (var kind in new[] { "label", "image", "button", "layout" })
            {
                var checkedStates = 0;
                foreach (var (d, t, x) in states)
                {
                    var (fr, fs) = await Mount(Tree(kind, d, t, x), subject: true);
                    var fresh = A11yState(fr, fs);
                    foreach (var start in new[] { ("D", (bool?)false, (bool?)true), ((string?)null, (bool?)null, (bool?)null) })
                    {
                        var (r, s) = await Mount(Tree(kind, start.Item1, start.Item2, start.Item3), subject: true);
                        c.Render(Tree(kind, d, t, x));
                        await c.Drain();
                        await c.Settle(200);
                        var reached = A11yState(r, s);
                        checkedStates++;
                        if (reached != fresh) mismatches.Add($"{kind} from {start} to ({d ?? "-"}, {t?.ToString() ?? "-"}, {x?.ToString() ?? "-"}): reached {reached}; fresh {fresh}");
                    }
                }
                log.Add($"{kind}: {checkedStates} transitions checked");
            }

            // The rest mounts plain labels, never the subject: the interaction variant (the same subject with the 4e-1
            // recognizers on it) would only repeat it, so it runs in the base variant alone.
            if (A11yWithInteraction)
            {
                log.Add("the plain-label sections run in Inclusion_Readback alone (no subject with recognizers in them)");
                Check(mismatches.Count == 0, $"{mismatches.Count} final states differ from a fresh mount:\n{string.Join("\n", mismatches.Take(8))}");
                return;
            }

            // A late semantic producer with Reactor's declaration unchanged (a Controls view: a description written natively).
            var (lr, ls) = await Mount(VStack(8, Label("anchor"), Label("late text").Set<LabelElement, CLabel>(_ => { }).AccessibilityHidden()).Padding(20).AutomationId("root"));
            SemanticProperties.SetDescription((BindableObject)ls, "late description");
            await c.Settle(250);
            var late = string.Join(" | ", A11yPlatform.Exposed(lr));
            log.Add($"a late SemanticProperties write after AccessibilityHidden: exposed [{late}]");
            Check(!late.Contains("late", StringComparison.Ordinal), $"the declared hiding wins over a late description: [{late}]");
            // Positive control: the same write on a view that declares nothing is exposed.
            var (pr, ps) = await Mount(VStack(8, Label("anchor"), Label("late text").Set<LabelElement, CLabel>(_ => { })).Padding(20).AutomationId("root"));
            SemanticProperties.SetDescription((BindableObject)ps, "late description");
            await c.Settle(250);
            Check(A11yPlatform.Exposed(pr).Any(n => n.Contains("late description", StringComparison.Ordinal)), "a late description on a plain view is exposed (positive control)");

            // I1 on the device: a description dropped while a heading stays, and a blank description, read as fresh.
            foreach (var kind in new[] { "label", "image", "button", "layout" })
                foreach (var (name, from, to) in new (string, Func<ViewElement, ViewElement>, Func<ViewElement, ViewElement>)[]
                {
                    ("the description dropped, the heading kept", e => e.Semantics("D", headingLevel: SemanticHeadingLevel.Level1), e => e.HeadingLevel(SemanticHeadingLevel.Level1)),
                    ("a blank description", e => e.Semantics("D"), e => e.Semantics("")),
                })
                {
                    Element T(Func<ViewElement, ViewElement> f) => VStack(8, Label("anchor"), f(A11yInclusionSubject(kind, null))).Padding(20).AutomationId("root");
                    var (fr2, fs2) = await Mount(T(to));
                    var fresh2 = A11yState(fr2, fs2);
                    var (r2, s2) = await Mount(T(from));
                    var described2 = A11yState(r2, s2);
                    c.Render(T(to));
                    await c.Drain();
                    await c.Settle(200);
                    var reached2 = A11yState(r2, s2);
                    if (reached2 != fresh2) mismatches.Add($"{kind}, {name}: reached {reached2}; fresh {fresh2} (described {described2})");
                }

            // A reconnect: the hidden subject's native is replaced; the new one is hidden too.
            var (cr, cs) = await Mount(VStack(8, Label("anchor"), Label("reconnected text").Set<LabelElement, CLabel>(_ => { }).AccessibilityHidden()).Padding(20).AutomationId("root"));
            var parent = DirectLayout.VisualParentOf(cs) is { } owner ? (IList<IView>)owner : (IList<IView>)((Microsoft.Maui.Controls.Element)cs).Parent!;
            var index = parent.IndexOf(cs);
            var oldNative = A11yPlatform.Native(cs);
            parent.RemoveAt(index);
            cs.Handler?.DisconnectHandler();
            if (cs.Handler is not null) cs.Handler = null;
            parent.Insert(index, cs);
            await c.Settle(300);
            var afterReconnect = string.Join(" | ", A11yPlatform.Exposed(cr));
            log.Add($"a reconnect ({(ReferenceEquals(oldNative, A11yPlatform.Native(cs)) ? "same native" : "new native")}): exposed [{afterReconnect}]");
            Check(!ReferenceEquals(oldNative, A11yPlatform.Native(cs)), "the reconnect made a new native (positive control)");
            Check(afterReconnect.Contains("anchor", StringComparison.Ordinal) && !afterReconnect.Contains("reconnected", StringComparison.Ordinal), $"the reconnected native stays hidden: [{afterReconnect}]");

            // A child added under ExcludedWithChildren is hidden with its siblings; without the exclusion it is exposed.
            foreach (var excluded in new[] { false, true })
            {
                Element X(bool added) => VStack(8, Label("anchor"), Declared(added ? VStack(Label("first child"), Label("added child")) : VStack(Label("first child")), null, excluded ? true : null)).Padding(20).AutomationId("root");
                var (xr, _) = await Mount(X(false));
                c.Render(X(true));
                await c.Drain();
                await c.Settle(250);
                var exposed = string.Join(" | ", A11yPlatform.Exposed(xr));
                log.Add($"a child added {(excluded ? "under ExcludedWithChildren" : "without exclusion (positive control)")}: exposed [{exposed}]");
                Check(exposed.Contains("added child", StringComparison.Ordinal) != excluded, $"a child added {(excluded ? "under ExcludedWithChildren is hidden" : "to a plain layout is exposed")}: [{exposed}]");
            }

            // A style setter's description after AccessibilityHidden: still hidden; the same style on a plain label is exposed.
            var style = new Style(typeof(CLabel)) { Setters = { new Setter { Property = SemanticProperties.DescriptionProperty, Value = "styled description" } } };
            foreach (var hidden in new[] { false, true })
            {
                var styled = Label("styled text").Set<LabelElement, CLabel>(_ => { }).Style(style);
                var (sr, _) = await Mount(VStack(8, Label("anchor"), hidden ? styled.AccessibilityHidden() : styled).Padding(20).AutomationId("root"));
                var exposed = string.Join(" | ", A11yPlatform.Exposed(sr));
                log.Add($"a style's description {(hidden ? "after AccessibilityHidden" : "on a plain label (positive control)")}: exposed [{exposed}]");
                Check(exposed.Contains("styled description", StringComparison.Ordinal) != hidden, $"a style's description {(hidden ? "loses to AccessibilityHidden" : "is exposed")}: [{exposed}]");
            }

            // ReuseItemTrees cells rebound across kinds: a hidden item and a described one take turns on the same trees.
            var items = Enumerable.Range(0, 200).Select(i => $"cell {i}").ToList();
            c.Unmount(keepWindowPage: true);
            c.Show(VStack(8, Label("anchor"), (CollectionView(items, s => s, s => int.Parse(s[5..], System.Globalization.CultureInfo.InvariantCulture) % 2 == 0
                    ? Label(s).Height(44).AccessibilityHidden()
                    : Label(s).Height(44).Semantics($"described {s}")) with { ReuseItemTrees = true }).Height(500)).Padding(20).AutomationId("root"), A11yRegistry(variant));
            var listRoot = await Loaded<IView>(c, "root");
            await c.WaitFor(() => c.TryFind<IView>(v => v is ILabel { Text: "cell 0" } && v.Handler is not null) is not null, "cell 0");
            var cv = c.Find<Microsoft.Maui.Controls.CollectionView>();
            cv.ScrollTo(121, position: ScrollToPosition.Start, animate: false);
            await c.Settle(800);
            var cellsExposed = A11yPlatform.Exposed(listRoot).ToList();
            var shown = c.FindAll<IView>(v => v is ILabel l && l.Text?.StartsWith("cell ", StringComparison.Ordinal) == true && v.Handler is not null && OnScreen(v))
                .Select(v => ((ILabel)v).Text!).ToList();
#if WINDOWS
            // Windows: MAUI's list names each item container after its item's text (plain MAUI's too, WIB1), so a walk can't
            // tell a hidden cell's text from its container's name. The cells are read themselves: a hidden cell's label is
            // out of UI Automation's tree (Raw), a described one's peer reads its description.
            var labels = c.FindAll<IView>(v => v is ILabel l && l.Text?.StartsWith("cell ", StringComparison.Ordinal) == true && v.Handler is not null && OnScreen(v)).ToList();
            string? PeerName(IView v) => A11yPlatform.Native(v) is Microsoft.UI.Xaml.UIElement e
                && Microsoft.UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(e) != Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw
                ? Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(e)?.GetName() : null;
            var evenExposed = labels.Where(v => int.Parse(((ILabel)v).Text![5..], System.Globalization.CultureInfo.InvariantCulture) % 2 == 0 && PeerName(v) is not null).Select(v => ((ILabel)v).Text!).ToList();
            var oddExposed = labels.Where(v => int.Parse(((ILabel)v).Text![5..], System.Globalization.CultureInfo.InvariantCulture) % 2 == 1 && PeerName(v) == "described " + ((ILabel)v).Text).Select(v => ((ILabel)v).Text!).ToList();
#else
            var evenExposed = shown.Where(t => int.Parse(t[5..], System.Globalization.CultureInfo.InvariantCulture) % 2 == 0 && cellsExposed.Any(n => n == t)).ToList();
            var oddExposed = shown.Where(t => int.Parse(t[5..], System.Globalization.CultureInfo.InvariantCulture) % 2 == 1 && cellsExposed.Any(n => n == "described " + t)).ToList();
#endif
            log.Add($"ReuseItemTrees, rebound across kinds: {shown.Count} shown; hidden ones exposed [{string.Join(", ", evenExposed)}]; described ones exposed {oddExposed.Count}; the walk read [{string.Join(" | ", cellsExposed.Take(12))}]");
            Check(shown.Any(t => int.Parse(t[5..], System.Globalization.CultureInfo.InvariantCulture) >= 100), $"the read is of rebound cells (positive control): [{string.Join(", ", shown)}]");
            Check(oddExposed.Count > 0, "the described cells are exposed by their description (positive control)");
            Check(evenExposed.Count == 0, $"no hidden cell is exposed after a rebind: [{string.Join(", ", evenExposed)}]");
            await LetCellsGo(c);
        }
        finally
        {
            foreach (var m in mismatches) log.Add("MISMATCH " + m);
            A11yDump($"Inclusion_Readback [{variant}]", log);
            c.Unmount();
        }
        Check(mismatches.Count == 0, $"{mismatches.Count} final states differ from a fresh mount:\n{string.Join("\n", mismatches.Take(8))}");
    }

    /// <summary>
    /// #30 MF2: a retained view moved out of an ExcludedWithChildren subtree is exposed where it lands unless an exclusion
    /// covers it there too. WinUI's subtree hide (WX1) wrote Raw into it, and only the old root's lift gave that back, so
    /// it stayed hidden in its new place. Both orders: the destination first (another node takes the view while the old
    /// one is live: the takeover) and the old place first (the retained view leaves, then mounts again).
    /// </summary>
    private static async Task InclusionMovedOut(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            foreach (var destinationFirst in new[] { true, false })
            foreach (var destinationExcluded in new[] { false, true })
            {
                var moved = new CLabel { Text = "moved text" };
                Element Place(string sibling, bool here, bool excluded) =>
                    Declared(VStack(4, Label(sibling), here ? XamlHost(() => moved).Retain().WithKey("m") : null), null, excluded ? true : null);
                Element Tree(bool atDestination)
                {
                    var old = Place("old sibling", !atDestination, true).WithKey("old");
                    var destination = Place("destination sibling", atDestination, destinationExcluded).WithKey("destination");
                    return VStack(8, Label("anchor"), destinationFirst ? destination : old, destinationFirst ? old : destination).Padding(20).AutomationId("root");
                }
                var name = $"{(destinationFirst ? "takeover" : "leave, then mount")} into {(destinationExcluded ? "an excluded" : "an included")} parent";
                c.Unmount(keepWindowPage: true);
                c.Show(Tree(false), A11yRegistry(variant));
                var root = await Loaded<IView>(c, "root");
                await c.WaitFor(() => moved.Handler?.PlatformView is not null, "the moved view's platform view");
                await c.Settle(250);
                await c.WaitFor(() => A11yPlatform.Exposed(root).Any(n => n.Contains("anchor", StringComparison.Ordinal)), "the anchor exposed (the walk's positive control)", 3000);
                var before = string.Join(" | ", A11yPlatform.Exposed(root));
                log.Add($"{name}, before: exposed [{before}]");
                Check(!before.Contains("moved text", StringComparison.Ordinal), $"{name}: the view is hidden in the excluded subtree (the premise): [{before}]");

                c.Render(Tree(true));
                await c.Drain();
                await c.Settle(300);
                Check(ReferenceEquals(((IList<IView>)root)[destinationFirst ? 1 : 2] is IList<IView> d ? d[1] : null, moved), $"{name}: the view is under the destination");
                var after = string.Join(" | ", A11yPlatform.Exposed(root));
                log.Add($"{name}, after: exposed [{after}]");
                // The destination's own sibling: exposed exactly when the destination isn't excluded (the read's positive control).
                Check(after.Contains("destination sibling", StringComparison.Ordinal) != destinationExcluded, $"{name}: the destination's sibling reads as its exclusion says: [{after}]");
                Check(after.Contains("moved text", StringComparison.Ordinal) != destinationExcluded,
                    $"{name}: the moved view is {(destinationExcluded ? "still hidden" : "exposed")}: [{after}]");
            }
        }
        finally
        {
            A11yDump("Inclusion_MovedOut [" + variant + "]", log);
            c.Unmount();
        }
    }

    /// <summary>
    /// B1 (Android): a CollectionView's collection info and scroll actions and a tapped view's click action survive a
    /// semantic set and clear and an inclusion toggle; elsewhere, the same sequence reads as a fresh view.
    /// </summary>
    private static async Task InclusionDelegateChain(FixtureContext c, ElementHandlerRegistry registry)
    {
        var log = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            var items = Enumerable.Range(0, 60).Select(i => $"row {i}").ToList();
            foreach (var kind in new[] { "list", "tap" })
            {
                ViewElement Subject(string? d, bool hidden)
                {
                    var e = (kind == "list"
                        ? (ViewElement)CollectionView(items, s => s, s => Label(s).Height(44)).Height(300)
                        : Label("tap me").OnTap(static () => { }).Height(44)).Semantics(d);
                    return hidden ? e.AccessibilityHidden() : e;
                }
                Element Tree(string? d, bool hidden) => VStack(8, Label("anchor"), Subject(d, hidden)).Padding(20).AutomationId("root");
                c.Unmount(keepWindowPage: true);
                c.Show(Tree(null, false), registry);
                var root = await Loaded<IView>(c, "root");
                await c.WaitFor(() => ((IList<IView>)root)[1].Handler?.PlatformView is not null, "the subject");
                await c.Settle(400);
                var s = ((IList<IView>)root)[1];
                string Read() => A11yPlatform.NodeExtras(s) + "; " + A11yPlatform.ReadFlags(s);
                var fresh = Read();
                // The chain the sequence must keep is there to begin with (B1): a list's collection info, a tapped view's click.
                if (OperatingSystem.IsAndroid())
                    Check(kind == "list"
                            ? fresh.Contains("collection ", StringComparison.Ordinal) && !fresh.Contains("no collection", StringComparison.Ordinal)
                            : fresh.Contains("click", StringComparison.Ordinal),
                        $"{kind}: the fresh read carries what the chain provides (positive control): {fresh}");
                foreach (var (d, hidden) in new[] { ("D", false), ("D", true), ((string?)null, false), (null, true), (null, false) })
                {
                    c.Render(Tree(d, hidden));
                    await c.Drain();
                    await c.Settle(250);
                    log.Add($"{kind} described {d ?? "-"} hidden {hidden}: {Read()} | {A11yPlatform.DelegateChain(s)}");
                }
                var end = Read();
                log.Add($"{kind}: fresh {fresh}; after the sequence {end}");
                Check(end == fresh, $"{kind}: after a semantic set and clear and an inclusion toggle the view reads as fresh:\n  end   {end}\n  fresh {fresh}");
            }
        }
        finally
        {
            A11yDump("Inclusion_DelegateChain", log);
            c.Unmount();
        }
    }

    // ── The 🧪 look modifiers ──────────────────────────────────────────────

    /// <summary>
    /// LM3, FD9 (gate premise 9): rotation by the asymmetric marker oracle (with the −θ mutant), translation, scale,
    /// opacity, clip and shadow, LTR and under an explicit RTL, all physical.
    /// </summary>
    private static async Task GeometryModifiers(FixtureContext c, ElementHandlerRegistry registry)
    {
        var log = new List<string>();
        try
        {
            // Under a right-to-left flow, plain MAUI on Windows applies TranslationX and Rotation in the element's mirrored
            // space (XAML's render transform, W42.2): +30 moves left, a rotation turns counter-clockwise. Reactor's views
            // there read as plain MAUI's, measured here; elsewhere both are physical (FD9).
            var (rtlTranslation, rtlTurn) = (30.0, 1);
#if WINDOWS
            (rtlTranslation, rtlTurn) = await WinPlainRtlGeometry(c);
            log.Add($"plain MAUI under RTL (W42.2): TranslationX 30 moves {rtlTranslation:0.#}; a rotation turns {(rtlTurn > 0 ? "clockwise" : "counter-clockwise")}");
            Check(Math.Abs(Math.Abs(rtlTranslation) - 30) < 2, $"plain MAUI's RTL translation moves by 30 (positive control): {rtlTranslation:0.#}");
#endif
            foreach (var rtl in new[] { false, true })
            {
                // 0 fresh, 1 every modifier set, 2 the z-index lowered back to 0, 3 everything cleared.
                var step = 0;
                var clicks = new Dictionary<string, int> { ["c"] = 0 };
                Element Tree()
                {
                    var set = step is 1 or 2;
                    LabelElement Box(string id, Color color) => Label(id).FontSize(9).BackgroundColor(color).Size(80, 40).AutomationId(id);
                    var t = Box("t", MColors.Red);
                    var s = Box("s", MColors.Green);
                    var o = Label("o").BackgroundColor(MColors.Red).Size(60, 60).HorizontalOptions(LayoutOptions.Start).AutomationId("o");
                    var cl = Label("c").BackgroundColor(MColors.Red).Size(100, 60).HorizontalOptions(LayoutOptions.Start).OnTap(() => clicks["c"]++).AutomationId("c");
                    var za = Box("za", MColors.Red);
                    if (step == 1) za = za.ZIndex(1);
                    else if (step == 2) za = za.ZIndex(0);
                    var sh = Label("sh").FontSize(9).BackgroundColor(MColors.Red).Size(60, 40).Margin(20).HorizontalOptions(LayoutOptions.Start).VerticalOptions(LayoutOptions.Start).AutomationId("sh");
                    if (set)
                    {
                        t = t.Translation(30, 0);
                        s = s.Scale(0.5);
                        o = o.Opacity(0.5);
                        cl = cl.Clip(new RectangleGeometry(new Rect(0, 0, 50, 60)));
                        sh = sh.Shadow(new Microsoft.Maui.Controls.Shadow { Brush = new SolidColorBrush(MColors.Black), Offset = new Point(10, 10), Radius = 2, Opacity = 1 });
                    }
                    var root = VStack(16,
                        HStack(30, t, s).Height(70).AutomationId("row"),
                        Grid("60", "200", o).Size(200, 60).BackgroundColor(MColors.White).HorizontalOptions(LayoutOptions.Start).AutomationId("og"),
                        Grid("80", "200", cl).Size(200, 80).BackgroundColor(MColors.White).HorizontalOptions(LayoutOptions.Start).AutomationId("cg"),
                        Grid("80", "200", sh).Size(200, 80).BackgroundColor(MColors.White).HorizontalOptions(LayoutOptions.Start).AutomationId("sg"),
                        // z-index: za first, zb over it unless za is raised.
                        Grid("40", "80", za, Box("zb", MColors.Blue)).Size(80, 40).HorizontalOptions(LayoutOptions.Start).AutomationId("zg"))
                        .Padding(20).BackgroundColor(MColors.White).AutomationId("root");
                    return rtl ? root.FlowDirection(FlowDirection.RightToLeft) : root;
                }
                async Task Step(int next)
                {
                    step = next;
                    c.Render(Tree());
                    await c.Drain();
                    await c.Settle(400);
                }
                async Task<Rgba> Centre(string host, string id)
                {
                    var p = A11yPlatform.Presented(c.ById<IView>(id));
                    var f = A11yFraction(c.ById<IView>(host), p.Center.X, p.Center.Y);
                    return (await Snapshot.CaptureScreenAsync(c.ById<IView>(host))).At(f.X, f.Y);
                }
                static bool IsRed(Rgba px) => px.R > 0.8 && px.G < 0.3 && px.B < 0.3;
                static bool IsBlue(Rgba px) => px.B > 0.8 && px.R < 0.3 && px.G < 0.3;
                c.Unmount(keepWindowPage: true);
                c.Show(Tree(), registry);
                await Loaded<IView>(c, "sh");
                await c.Settle(400);
                var dir = rtl ? "RTL" : "LTR";
                if (rtl) Check(A11yPlatform.IsRtl(c.ById<IView>("t")) == true, $"the RTL targets are right to left ({A11yPlatform.Direction(c.ById<IView>("t"))})");
#if WINDOWS
                // The clip's readback is structural on Windows (W37); its differential: none before the declaration and none
                // again after the clear (PR #29 M7).
                string? ClipOnVisual() => (c.ById<IView>("c").Handler?.PlatformView as Microsoft.UI.Xaml.UIElement) is { } clipNative
                    ? Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(clipNative).Clip?.GetType().Name : null;
                var clipBefore = ClipOnVisual();
                Check(clipBefore is null, $"{dir}: no clip on the view's visual before the declaration: {clipBefore}");
#endif
                var t0 = A11yPlatform.Presented(c.ById<IView>("t"));
                var s0 = A11yPlatform.Presented(c.ById<IView>("s"));
                var (o0, z0) = (await Centre("og", "o"), await Centre("zg", "zb"));
                Check(IsRed(o0) && IsBlue(z0), $"{dir}: fresh reads (positive controls): opacity {A11yPx(o0)}, z-order {A11yPx(z0)}");
                await Step(1);
                var t1 = A11yPlatform.Presented(c.ById<IView>("t"));
                var s1 = A11yPlatform.Presented(c.ById<IView>("s"));
                log.Add($"{dir}: translation centre {t0.Center.X:0} → {t1.Center.X:0}; scale {s0.Width:0}x{s0.Height:0} → {s1.Width:0}x{s1.Height:0} centre {s0.Center.X:0} → {s1.Center.X:0}");
                var movesBy = rtl ? rtlTranslation : 30;
                Check(Math.Abs(t1.Center.X - t0.Center.X - movesBy) < 2, $"{dir}: a translation of +30 moves by {movesBy:0.#} (FD9; Windows RTL: as plain MAUI): {t1.Center.X - t0.Center.X:0.#}");
                Check(Math.Abs(s1.Width - s0.Width / 2) < 2 && Math.Abs(s1.Center.X - s0.Center.X) < 2, $"{dir}: a scale of 0.5 halves about the centre");

                var o = c.ById<IView>("o");
                var op = A11yPlatform.Presented(o);
                var of = A11yFraction(c.ById<IView>("og"), op.Center.X, op.Center.Y);
                var opx = (await Snapshot.CaptureScreenAsync(c.ById<IView>("og"))).At(of.X, of.Y);
                log.Add($"{dir}: opacity pixel {A11yPx(opx)}");
                Check(opx.R > 0.9 && Math.Abs(opx.G - 0.5) < 0.12 && Math.Abs(opx.B - 0.5) < 0.12, $"{dir}: opacity 0.5 over white reads (1, .5, .5): {A11yPx(opx)}");

                var cp = A11yPlatform.Presented(c.ById<IView>("c"));
                var cshot = (await Snapshot.CaptureScreenAsync(c.ById<IView>("cg")));
                var lf = A11yFraction(c.ById<IView>("cg"), cp.X + 25, cp.Center.Y);
                var rf = A11yFraction(c.ById<IView>("cg"), cp.X + 75, cp.Center.Y);
                var (left, right) = (cshot.At(lf.X, lf.Y), cshot.At(rf.X, rf.Y));
                log.Add($"{dir}: clip left {A11yPx(left)}, right {A11yPx(right)}");
#if WINDOWS
                // Windows: MAUI clips through a composition geometric clip on the view's visual (WrapperView.UpdateClip),
                // which the runner's screen doesn't show for plain MAUI either (W37.1: the clip is set, both halves read
                // red, Win2D's device works, W37.2). What Reactor owns is that MAUI received the clip: the visual has it.
                var clipped = ClipOnVisual();
                log.Add($"{dir}: the clipped view's visual clip {clipped ?? "none"}");
                Check(clipped == "CompositionGeometricClip", $"{dir}: MAUI applied the declared clip to the view's visual: {clipped ?? "none"}");
#else
                Check(left.R > 0.8 && left.G < 0.3 && right.G > 0.8, $"{dir}: the clip keeps the left half (physical): left {A11yPx(left)}, right {A11yPx(right)}");
#endif

                var sp = A11yPlatform.Presented(c.ById<IView>("sh"));
                var sshot = (await Snapshot.CaptureScreenAsync(c.ById<IView>("sg")));
                Rgba S(double x, double y) { var f = A11yFraction(c.ById<IView>("sg"), x, y); return sshot.At(f.X, f.Y); }
                var (br, bl) = (S(sp.Right + 6, sp.Bottom + 6), S(sp.X - 6, sp.Bottom + 6));
                log.Add($"{dir}: shadow below-right {A11yPx(br)}, below-left {A11yPx(bl)}");
#if WINDOWS
                // Windows: MAUI draws a shadow as a composition DropShadow on a sprite under the view (WrapperView), which the
                // runner's screen doesn't show, as its clip (W37). What Reactor owns is that MAUI received the declared
                // shadow, unmirrored: the sprite's drop shadow has the (10, 10) offset in both directions.
                var shadow = WinDropShadow(c.ById<IView>("sh"));
                log.Add($"{dir}: the shadowed view's drop shadow {(shadow is null ? "none" : $"offset {shadow.Offset}")}");
                Check(shadow is { Offset: { X: 10, Y: 10 } }, $"{dir}: MAUI received the declared shadow, (10, 10): {(shadow is null ? "none" : shadow.Offset.ToString())}");
#else
                Check(br.R < 0.5 && bl.R > 0.8, $"{dir}: a (10, 10) shadow falls below-right (physical): below-right {A11yPx(br)}, below-left {A11yPx(bl)}");
#endif

                var z1 = await Centre("zg", "zb");
                Check(IsRed(z1), $"{dir}: a raised z-index puts za on top: {A11yPx(z1)}");

                // A clip doesn't clip hit testing (MAUI's): the clipped-away half still takes the tap; the kept half is
                // the positive control.
                var cview = c.ById<IView>("c");
                var named = new Dictionary<string, IView> { ["c"] = cview };
                var keptTap = await AnimTap(c, cview, named, clicks, (cp.X + 25, cp.Center.Y));
                var clippedTap = await AnimTap(c, cview, named, clicks, (cp.X + 75, cp.Center.Y));
                log.Add($"{dir}: tap on the kept half → {keptTap}, on the clipped-away half → {clippedTap}");
                Check(keptTap == "c" && clippedTap == "c", $"{dir}: both halves of the clipped view take the tap: kept {keptTap}, clipped away {clippedTap}");

                await Step(2);
                var z2 = await Centre("zg", "zb");
                log.Add($"{dir}: z-index lowered back to 0: {A11yPx(z2)}");
                Check(IsBlue(z2), $"{dir}: a z-index lowered back to 0 puts zb on top again: {A11yPx(z2)}");

                await Step(3);
                var t3 = A11yPlatform.Presented(c.ById<IView>("t"));
                var s3 = A11yPlatform.Presented(c.ById<IView>("s"));
                var (o3, z3) = (await Centre("og", "o"), await Centre("zg", "zb"));
                log.Add($"{dir}: cleared: translation centre {t3.Center.X:0}, scale {s3.Width:0}x{s3.Height:0}, opacity {A11yPx(o3)}, z-order {A11yPx(z3)}");
#if WINDOWS
                var clipAfter = ClipOnVisual();
                Check(clipAfter is null, $"{dir}: the cleared clip left the view's visual: {clipAfter}");
#endif
                Check(Math.Abs(t3.Center.X - t0.Center.X) < 2 && Math.Abs(s3.Width - s0.Width) < 2 && Math.Abs(s3.Center.X - s0.Center.X) < 2,
                    $"{dir}: a cleared translation and scale read as fresh: {t3.Center.X:0} vs {t0.Center.X:0}, {s3.Width:0} vs {s0.Width:0}");
                Check(IsRed(o3) && IsBlue(z3), $"{dir}: a cleared opacity and z-index read as fresh: {A11yPx(o3)}, {A11yPx(z3)}");
            }

            // Rotation: the asymmetric marker (A13), with the −θ mutant as the oracle's own control.
            foreach (var rtl in new[] { false, true })
            {
                foreach (var degrees in new[] { 30.0, 90.0 })
                {
                    var angle = 0.0;
                    Element Tree()
                    {
                        var root = VStack(Grid("200", "200",
                            Grid("40", "80", Label("").BackgroundColor(MColors.Red).Size(12, 12).HorizontalOptions(LayoutOptions.Start).VerticalOptions(LayoutOptions.Start))
                                .Size(80, 40).BackgroundColor(MColors.White).Rotation(angle).HorizontalOptions(LayoutOptions.Center).VerticalOptions(LayoutOptions.Center).AutomationId("rot"))
                            .Size(200, 200).BackgroundColor(MColors.White).HorizontalOptions(LayoutOptions.Start).AutomationId("rot-host")).Padding(20);
                        return rtl ? root.FlowDirection(FlowDirection.RightToLeft) : root;
                    }
                    c.Unmount(keepWindowPage: true);
                    c.Show(Tree(), registry);
                    await Loaded<IView>(c, "rot-host");
                    await c.Settle(400);
                    var host = c.ById<IView>("rot-host");
                    Check(await A11yRedCentroid(host) is not null, "the marker is found unrotated");
                    var p0 = (await A11yRedCentroid(host))!.Value;
                    angle = degrees;
                    c.Render(Tree());
                    await c.Drain();
                    await c.Settle(300);
                    var rad = (rtl ? rtlTurn : 1) * degrees * Math.PI / 180;
                    var (dx, dy) = (p0.X - 100, p0.Y - 100);
                    var expected = new Point(100 + dx * Math.Cos(rad) - dy * Math.Sin(rad), 100 + dx * Math.Sin(rad) + dy * Math.Cos(rad));
                    var got = (await A11yRedCentroid(host))!.Value;
                    angle = -degrees;
                    c.Render(Tree());
                    await c.Drain();
                    await c.Settle(300);
                    var mutant = (await A11yRedCentroid(host))!.Value;
                    var err = got.Distance(expected);
                    var mutErr = mutant.Distance(expected);
                    log.Add($"{(rtl ? "RTL" : "LTR")} {degrees}°: marker {p0.X:0.#},{p0.Y:0.#}; expected {expected.X:0.#},{expected.Y:0.#}; got {got.X:0.#},{got.Y:0.#} (error {err:0.#}); −θ {mutErr:0.#}");
                    Check(err < 3, $"rotation {degrees}° turns the marker {(rtl && rtlTurn < 0 ? "counter-clockwise, as plain MAUI's on Windows under RTL," : "clockwise")} about the centre (error {err:0.#})");
                    Check(mutErr > 6, $"the −θ mutant is told apart (error {mutErr:0.#})");
                }
            }
        }
        finally
        {
            A11yDump("Geometry_Modifiers", log);
            c.Unmount();
        }
    }

#if WINDOWS
    /// <summary>
    /// Plain MAUI under an explicit RTL layout on Windows: how far TranslationX 30 moves a box's presented centre, and
    /// which way Rotation 90 turns its local top-right corner about the centre (1 clockwise, -1 counter-clockwise).
    /// </summary>
    private static async Task<(double Translation, int Turn)> WinPlainRtlGeometry(FixtureContext c)
    {
        var box = new BoxView { Color = MColors.Red, WidthRequest = 80, HeightRequest = 40, HorizontalOptions = LayoutOptions.Start };
        c.ShowNative(new VerticalStackLayout { Padding = new Thickness(20), Children = { box }, FlowDirection = FlowDirection.RightToLeft });
        await c.WaitFor(() => box.Handler?.PlatformView is Microsoft.UI.Xaml.FrameworkElement { ActualWidth: > 0 }, "the plain box");
        await c.Settle(300);
        var native = (Microsoft.UI.Xaml.FrameworkElement)box.Handler!.PlatformView!;
        var b0 = WinUITree.Bounds(native);
        var corner = new global::Windows.Foundation.Point(native.ActualWidth, 0);
        var p0 = native.TransformToVisual(null).TransformPoint(corner);
        box.TranslationX = 30;
        await c.Settle(300);
        var b1 = WinUITree.Bounds(native);
        box.TranslationX = 0;
        box.Rotation = 90;
        await c.Settle(300);
        var p1 = native.TransformToVisual(null).TransformPoint(corner);
        var (cx, cy) = (b0.X + b0.Width / 2, b0.Y + b0.Height / 2);
        var (rx, ry) = (p0.X - cx, p0.Y - cy);
        var (ax, ay) = (p1.X - cx, p1.Y - cy);
        // Screen coordinates (y down): clockwise takes (x, y) to (-y, x).
        var clockwise = Math.Abs(ax + ry) + Math.Abs(ay - rx);
        var counter = Math.Abs(ax - ry) + Math.Abs(ay + rx);
        return (b1.X + b1.Width / 2 - cx, clockwise <= counter ? 1 : -1);
    }
#endif

    /// <summary>LM1 (gate premise 5): a z-index update raises the view (pixel, tap) for every shape of A12.</summary>
    private static async Task ZIndexBridgedGate(FixtureContext c)
    {
        var log = new List<string>();
        var app = Application.Current!;
        var originalTheme = app.UserAppTheme;
        var clicks = new Dictionary<string, int> { ["a"] = 0, ["b"] = 0 };
        try
        {
            app.UserAppTheme = AppTheme.Light;
            foreach (var registryName in new[] { "direct", "controls" })
            {
                foreach (var shape in new[] { "plain", "controls child", "clip-wrapped", "shadow-wrapped", "themed", "clip after mount" })
                {
                    var z = 0;
                    var clipped = shape != "clip after mount";
                    ButtonElement A()
                    {
                        var a = Button("a", () => clicks["a"]++).BackgroundColor(MColors.Red).Grid(0, 0).AutomationId("a");
                        a = shape switch
                        {
                            "controls child" => a.Set<ButtonElement, Microsoft.Maui.Controls.Button>(_ => { }),
                            "clip-wrapped" => a.Clip(new RectangleGeometry(new Rect(0, 0, 400, 400))),
                            "shadow-wrapped" => a.Shadow(new Microsoft.Maui.Controls.Shadow { Brush = new SolidColorBrush(MColors.Gray), Offset = new Point(1, 1), Radius = 1, Opacity = 0.2f }),
                            "clip after mount" when clipped => a.Clip(new RectangleGeometry(new Rect(0, 0, 400, 400))),
                            _ => a,
                        };
                        return shape == "themed" ? a.Themed(LookProperties.View.ZIndex, AppThemeValue.Of(0, 2)) : z == 0 ? a : a.ZIndex(z);
                    }
                    Element Tree() => VStack(Grid("60", "160", A(), Button("b", () => clicks["b"]++).BackgroundColor(MColors.Blue).Grid(0, 0).AutomationId("b"))
                        .Size(160, 60).HorizontalOptions(LayoutOptions.Start).AutomationId("zg")).Padding(30);
                    c.Unmount(keepWindowPage: true);
                    c.Show(Tree(), A11yRegistry(registryName));
                    await Loaded<IView>(c, "b");
                    await c.Settle(300);
                    async Task<(bool Red, string Tap, string Text)> Read()
                    {
                        var zg = c.ById<IView>("zg");
                        var px = (await Snapshot.CaptureAsync(zg)).At(0.06, 0.12);
                        var center = A11yPlatform.Presented(zg).Center;
                        var tap = await AnimTap(c, zg, new Dictionary<string, IView> { ["a"] = c.ById<IView>("a"), ["b"] = c.ById<IView>("b") }, clicks, (center.X, center.Y));
                        var red = px.R > 0.8 && px.B < 0.3;
                        return (red, tap, $"{(red ? "red(a)" : A11yPx(px))} tap→{tap} ({A11yPlatform.Types(c.ById<IView>("a"))})");
                    }
                    var before = await Read();
                    Check(!before.Red, $"{registryName} {shape}: a starts below b (positive control): {before.Text}");
                    if (shape == "themed")
                    {
                        app.UserAppTheme = AppTheme.Dark;
                    }
                    else
                    {
                        if (shape == "clip after mount")
                        {
                            clipped = true;
                            c.Render(Tree());
                            await c.Drain();
                        }
                        z = 1;
                        c.Render(Tree());
                        await c.Drain();
                    }
                    await c.Settle(400);
                    var after = await Read();
                    log.Add($"{registryName} {shape}: before {before.Text}; raised {after.Text}");
                    Check(after.Red && after.Tap.Contains('a'), $"{registryName} {shape}: the raised view is on top (pixel and tap): {after.Text}");
                    app.UserAppTheme = AppTheme.Light;
                    await c.Settle(200);
                }
            }
        }
        finally
        {
            app.UserAppTheme = originalTheme;
            A11yDump("ZIndex_Bridged", log);
            c.Unmount();
        }
    }

    /// <summary>FD12 (gate premise 1): RTL and the declared inclusion across eligibility replacements, a leaf bridge, recycled cells.</summary>
    private static async Task LifecycleRtl(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            var mode = "plain";
            var shadowStyle = ElementStyles.Empty.Add(Label("").Shadow(new Microsoft.Maui.Controls.Shadow { Brush = new SolidColorBrush(MColors.Gray), Offset = new Point(1, 1), Radius = 1, Opacity = 0.2f }));
            Element Subject()
            {
                var l = Label("subject text").FontSize(20).TextColor(MColors.Black).BackgroundColor(MColors.White).Width(300).HorizontalOptions(LayoutOptions.Start).AccessibilityHidden().AutomationId("s");
                return mode switch
                {
                    "clip" => l.Clip(new RectangleGeometry(new Rect(0, 0, 400, 400))),
                    "swipe" => l.OnSwipe(_ => { }),
                    "style" => WithStyles(shadowStyle, l),
                    _ => l,
                };
            }
            Element Tree() => VStack(8, Label("anchor").AutomationId("anchor"), Subject(),
                FlexLayout(Label("leaf text").FontSize(20).TextColor(MColors.Black).BackgroundColor(MColors.White).Width(300).AutomationId("leaf")).Width(320).Height(40).AutomationId("flex"))
                .Padding(20).FlowDirection(FlowDirection.RightToLeft).AutomationId("root");
            c.Show(Tree(), A11yRegistry("direct"));
            await Loaded<IView>(c, "s");
            await c.Settle(400);
            void Expect(string when)
            {
                var s = c.ById<IView>("s");
                var leaf = c.ById<IView>("leaf");
                var exposed = A11yPlatform.Exposed(c.ById<IView>("root"));
                var text = $"s {A11yPlatform.Types(s)} {A11yPlatform.Direction(s)} {A11ySide(s)} {A11yPlatform.ReadFlags(s)}; leaf {A11yPlatform.Direction(leaf)} {A11ySide(leaf)}; exposed [{string.Join(" | ", exposed)}]";
                log.Add($"{when}: {text}");
                Check(A11yPlatform.IsRtl(s) == true && A11ySide(s) == "right", $"{when}: the subject is right to left: {text}");
                Check(A11yPlatform.IsRtl(leaf) == true && A11ySide(leaf) == "right", $"{when}: the leaf bridge is right to left: {text}");
                Check(!exposed.Any(n => n.Contains("subject", StringComparison.Ordinal)), $"{when}: the subject stays hidden: {text}");
                Check(exposed.Any(n => n.Contains("anchor", StringComparison.Ordinal)), $"{when}: the anchor is exposed (positive control): {text}");
            }
            Expect("plain");
            foreach (var m in new[] { "clip", "swipe", "style" })
            {
                mode = m;
                c.Render(Tree());
                await c.Drain();
                await c.Settle(400);
                Expect($"{m} added (a Controls replacement)");
                mode = "plain";
                c.Render(Tree());
                await c.Drain();
                await c.Settle(400);
                Expect($"{m} removed (back to direct)");
            }

            var items = Enumerable.Range(0, 200).Select(i => $"row {i}").ToList();
            c.Unmount(keepWindowPage: true);
            c.Show(VStack((CollectionView(items, s => s, s => Label(s).FontSize(20).TextColor(MColors.Black).BackgroundColor(MColors.White).Width(300).Height(44)) with { ReuseItemTrees = true }).Height(600))
                .FlowDirection(FlowDirection.RightToLeft), A11yRegistry("direct"));
            await c.WaitFor(() => c.TryFind<IView>(v => v is ILabel { Text: "row 0" } && v.Handler is not null) is not null, "row 0");
            await c.Settle(500);
            var fresh = CellSides(c);
            CheckSides(fresh, "right", "fresh RTL cells (positive control)");
            var freshRows = CellRows(c);
            var cv = c.Find<Microsoft.Maui.Controls.CollectionView>();
            cv.ScrollTo(199, position: ScrollToPosition.End, animate: true);
            await c.Settle(1200);
            cv.ScrollTo(80, position: ScrollToPosition.Start, animate: true);
            await c.Settle(1200);
            var recycled = CellSides(c);
            log.Add($"recycled cells: {recycled}");
            CheckSides(recycled, "right", "recycled cells");
            var recycledRows = CellRows(c);
            Check(recycledRows.Any(r => r >= 80 && !freshRows.Contains(r)), $"the recycled read includes rows the fresh one didn't show: [{string.Join(",", recycledRows.Order())}]");
        }
        finally
        {
            A11yDump("Lifecycle_RTL", log);
            c.Unmount();
        }
    }

#if WINDOWS
    /// <summary>The composition drop shadow MAUI's wrapper put under a view (a sprite on a canvas in the wrapper), or null.</summary>
    private static Microsoft.UI.Composition.DropShadow? WinDropShadow(IView view)
    {
        if (view.Handler is not IViewHandler { ContainerView: Microsoft.UI.Xaml.DependencyObject wrapper }) return null;
        foreach (var element in WinUITree.Walk(wrapper).OfType<Microsoft.UI.Xaml.UIElement>())
            if (Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementChildVisual(element) is Microsoft.UI.Composition.SpriteVisual { Shadow: Microsoft.UI.Composition.DropShadow shadow })
                return shadow;
        return null;
    }
#endif

    // ── Gestures ───────────────────────────────────────────────────────────

    /// <summary>
    /// GS1–GS4 (gate premise 9): swipe and pan through Reactor's modifiers, LTR and under an explicit RTL (targets asserted RTL
    /// first). Android: real touch events (directions, the threshold, a rotated view, pan totals after Running updates).
    /// Apple: the recognizer driver, dispatch only; real touches where the host drives them.
    /// </summary>
    private static bool s_hostDragged;

    private static async Task GesturesReal(FixtureContext c, ElementHandlerRegistry registry)
    {
        var log = new List<string>();
        var events = new List<string>();
        var apple = !OperatingSystem.IsAndroid();
        try
        {
            foreach (var rtl in new[] { false, true })
            {
                Element Tree()
                {
                    var root = VStack(12,
                        Label("swipe").BackgroundColor(MColors.LightBlue).Size(260, 100).OnSwipe(d => events.Add($"sw:{d}")).AutomationId("sw"),
                        Label("pan").BackgroundColor(MColors.LightGreen).Size(260, 100).OnPan(e => events.Add($"pn:{e.StatusType}:{e.TotalX:0}:{e.TotalY:0}")).AutomationId("pn"),
                        Label("rot").BackgroundColor(MColors.Yellow).Size(100, 100).Rotation(90).OnSwipe(d => events.Add($"rt:{d}")).AutomationId("rt"))
                        .Padding(20).AutomationId("root");
                    return rtl ? root.FlowDirection(FlowDirection.RightToLeft) : root;
                }
                c.Unmount(keepWindowPage: true);
                c.Show(Tree(), registry);
                await Loaded<IView>(c, "rt");
                await c.Settle(400);
                var dir = rtl ? "RTL" : "LTR";
                if (rtl)
                    foreach (var id in new[] { "sw", "pn" })
                        Check(A11yPlatform.IsRtl(c.ById<IView>(id)) == true, $"the RTL target {id} is right to left before measuring ({A11yPlatform.Direction(c.ById<IView>(id))})");
                async Task<List<string>> Drag(string id, double dx, double dy)
                {
                    events.Clear();
                    await A11yPlatform.SyntheticDrag(c.Window, c.ById<IView>(id), dx, dy);
                    await c.Settle(250);
                    return [.. events];
                }
                var right = await Drag("sw", 200, 0);
                var left = await Drag("sw", -200, 0);
                log.Add($"{dir}: right 200 → [{string.Join(", ", right)}]; left 200 → [{string.Join(", ", left)}]");
                Check(right.Contains("sw:Right") && left.Contains("sw:Left"), $"{dir}: swipes report their physical directions{(apple ? " (dispatch only)" : "")}");
                var rotated = await Drag("rt", 200, 0);
                log.Add($"{dir}: rotated 90°, right 200 → [{string.Join(", ", rotated)}]");
                if (OperatingSystem.IsWindows())
                    // Windows' direction for a rotated view is recorded (spec 908); the swipe must reach the rotated view.
                    Check(rotated.Any(e => e.StartsWith("rt:", StringComparison.Ordinal)), $"{dir}: a rotated view's swipe reaches it: [{string.Join(", ", rotated)}]");
                else
                    Check(rotated.Contains(apple ? "rt:Down" : "rt:Right"), $"{dir}: a rotated view's swipe ({(apple ? "Apple rotates it" : "Android doesn't")}): [{string.Join(", ", rotated)}]");
                if (A11yPlatform.HostGestures)
                {
                    // Real touches from the host (XCUITest): recognition, direction and translation, not just dispatch.
                    async Task<List<string>> Real(string id, double dx)
                    {
                        events.Clear();
                        A11yPlatform.HostDrag(c.ById<IView>(id), dx, 300);
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        // The host's first drag also starts its XCUITest session (WebDriverAgent), which takes up to a minute.
                        var limit = s_hostDragged ? 8000 : 90000;
                        while (clock.ElapsedMilliseconds < limit && (events.Count == 0 || clock.ElapsedMilliseconds < 1800)) await Task.Delay(50);
                        s_hostDragged |= events.Count > 0;
                        return [.. events];
                    }
                    var realRight = await Real("sw", 200);
                    var realLeft = await Real("sw", -200);
                    var realPan = await Real("pn", 150);
                    log.Add($"{dir}: real drags: right 200 → [{string.Join(", ", realRight)}]; left 200 → [{string.Join(", ", realLeft)}]; pan 150 → [{string.Join(", ", realPan)}]");
                    Check(realRight.Contains("sw:Right") && realLeft.Contains("sw:Left"), $"{dir}: real swipes report their physical directions");
                    var running = realPan.Where(e => e.StartsWith("pn:Running:", StringComparison.Ordinal) && e != "pn:Running:0:0").ToList();
                    Check(running.Count > 0, $"{dir}: the real pan reports a non-zero Running update (positive control): [{string.Join(", ", realPan)}]");
                    Check(running.Select(e => double.Parse(e.Split(':')[2], System.Globalization.CultureInfo.InvariantCulture)).Max() > 50, $"{dir}: the real pan's translation is physical (positive x)");
                }
                if (!apple)
                {
                    var down = await Drag("sw", 0, 150);
                    var shortDrag = await Drag("sw", 40, 0);
                    var pan = await Drag("pn", 120, 0);
                    log.Add($"{dir}: down 150 → [{string.Join(", ", down)}]; short 40 → [{string.Join(", ", shortDrag)}]; pan 120 → [{string.Join(", ", pan)}]");
                    Check(down.Contains("sw:Down"), $"{dir}: a vertical swipe");
                    Check(shortDrag.Count == 0, $"{dir}: under MAUI's threshold of 100 nothing is reported: [{string.Join(", ", shortDrag)}]");
                    var running = pan.Where(e => e.StartsWith("pn:Running:", StringComparison.Ordinal)).ToList();
                    Check(running.Count > 0 && running.Any(e => e != "pn:Running:0:0"), $"{dir}: the pan reports Running updates (positive control): [{string.Join(", ", pan)}]");
                    Check(running.Select(e => double.Parse(e.Split(':')[2], System.Globalization.CultureInfo.InvariantCulture)).Max() > 50, $"{dir}: the pan's translation is physical (positive x)");
                    Check(pan.LastOrDefault() == "pn:Completed:0:0", $"{dir}: Completed carries zero totals (MAUI's): [{string.Join(", ", pan)}]");
                }
            }
        }
        finally
        {
            A11yDump("Gestures_Real", log);
            c.Unmount();
        }
    }
}
