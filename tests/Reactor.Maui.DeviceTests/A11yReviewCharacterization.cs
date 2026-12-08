using Microsoft.Maui.Controls.Shapes;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CButton = Microsoft.Maui.Controls.Button;
using CLabel = Microsoft.Maui.Controls.Label;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 905 §4.1 (4d-3), the review of 33cbffce: rows A8–A16. On demand: REACTOR_DEVICE_TEST_FILTER=Characterize_A11y.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> A11yReviewCharacterizationFixtures() =>
    [
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_A11y_A8_InclusionLayers [{v}]", c => A11yInclusionLayers(c, v), 600, OnDemand: true)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_A11y_A8b_InclusionCells [{v}]", c => A11yInclusionCells(c, v), 180, OnDemand: true)),
        new("Characterize_A11y_A9_MappingSeam", A11yMappingSeam, 120, OnDemand: true),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_A11y_A10_Ghosts [{v}]", Motion(c => A11yGhosts(c, v)), 60, OnDemand: true)),
        .. new[] { "native-shell", "controls", "direct" }.Select(v => new Fixture($"Characterize_A11y_A11_Traversal [{v}]", c => A11yTraversal(c, v), 120, OnDemand: true)),
        new("Characterize_A11y_A12_ZIndexBridged", A11yZIndexBridged, 180, OnDemand: true),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_A11y_A13_Rotation [{v}]", c => A11yRotation(c, v), 90, OnDemand: true)),
        new("Characterize_A11y_A14_Lifecycle", A11yLifecycle, 180, OnDemand: true),
        new("Characterize_A11y_A15_SystemLocale", A11ySystemLocale, 180, OnDemand: true),
        new("Characterize_A11y_A16_HostTree", A11yHostTree, 180, OnDemand: true),
    ];

    private static string A11ySubjectName(IView view) => view.GetType().Name;

    // ── A8: the three inclusion layers (R1) ───────────────────────────────

    private static ViewElement A11yInclusionSubject(string kind, string? description, bool clip = false)
    {
        ViewElement e = kind switch
        {
            "label" => Label("label text"),
            "image" => Image(A11yImageSource()).Size(24, 24),
            "button" => Button("button text"),
            "entry" => Entry("entry text"),
            _ => VStack(Label("child one"), Label("child two")),
        };
        e = e.Semantics(description);
        // Spec 906 §3.7 premise 6 and §7.7 premise 6: the same readback with every 4e-1 recognizer on the subject, and
        // 4e-2's tooltip, context flyout and keyboard order.
        if (A11yWithInteraction)
            e = e.OnPointerEntered((_, _) => { }).OnPan(_ => { }, minimumDistance: 4).OnPinch(_ => { })
                .OnDragStart(() => 1).OnDrop(_ => { })
                .ToolTip("tip").WithContextFlyout(MenuItems(MenuItem("Copy"))).TabIndex(1);
        return clip ? e.Clip(new RectangleGeometry(new Rect(0, 0, 400, 400))) : e;
    }

    /// <summary>Whether <see cref="A11yInclusionSubject"/> adds the 4e-1 recognizers (Inclusion_Readback_Interaction).</summary>
    private static bool A11yWithInteraction;

    private static Element A11yInclusionTree(string kind, string? description, bool clip = false) =>
        VStack(8, Label("anchor"), A11yInclusionSubject(kind, description, clip)).Padding(20).AutomationId("root");

    /// <summary>The direct registry's proposed clear (AX1): an empty Semantics instead of null, remapped.</summary>
    private static void A11yEmptySemantics(IView view)
    {
        if (view is not DirectView direct || direct.Semantics is not null) return;
        typeof(DirectView).GetProperty(nameof(IView.Semantics))!.SetValue(direct, new Semantics());
        direct.Handler?.UpdateValue(nameof(IView.Semantics));
    }

    private static string A11yState(IView root, IView subject) =>
        $"{A11yPlatform.ReadFlags(subject)} | exposed [{string.Join(" | ", A11yPlatform.Exposed(root))}]";

    /// <summary>
    /// A8 (R1): per kind (label, image, button, layout): the intrinsic flags at connect and after layout; the promotion
    /// by a description, a hint and a heading; the image sequence (description → exclusion → both cleared) with the
    /// naive algorithm (capture at first write) and the three-layer one; every final state (description × both nullable
    /// flags) reached fresh, by the three-layer transition and by the naive one; and a replacement native (a clip).
    /// </summary>
    private static async Task A11yInclusionLayers(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var registry = A11yRegistry(variant);
        var totalThree = 0;
        var totalNaive = 0;
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            async Task<(IView Root, IView Subject)> Mount(Element tree)
            {
                c.Unmount(keepWindowPage: true);
                c.Show(tree, A11yRegistry(variant));
                var root = await Loaded<IView>(c, "root");
                await c.WaitFor(() => ((IList<IView>)root)[1].Handler?.PlatformView is not null, "the subject's platform view");
                return (root, ((IList<IView>)root)[1]);
            }
            foreach (var kind in new[] { "label", "image", "button", "layout" })
            {
                // Intrinsic: a fresh native with no semantics, at connect and after layout.
                var (root, subject) = await Mount(A11yInclusionTree(kind, null));
                var atConnect = A11yPlatform.ReadFlags(subject);
                await c.Settle(300);
                var intrinsic = A11yPlatform.ReadFlags(subject);
                log.Add($"{kind} ({A11yPlatform.Types(subject)}): intrinsic at connect {atConnect}, after layout {intrinsic}");
                var freshPlain = A11yState(root, subject);

                // Promotion by each semantic value, at mount.
                foreach (var (name, el) in new (string, ViewElement)[]
                {
                    ("description", A11yInclusionSubject(kind, "D")),
                    ("hint", A11yInclusionSubject(kind, null) with { Modifiers = (A11yInclusionSubject(kind, null).Modifiers ?? ViewModifiers.Empty) with { SemanticHint = "H" } }),
                    ("heading", A11yInclusionSubject(kind, null) with { Modifiers = (A11yInclusionSubject(kind, null).Modifiers ?? ViewModifiers.Empty) with { SemanticHeadingLevel = SemanticHeadingLevel.Level1 } }),
                })
                {
                    var (r, s) = await Mount(VStack(8, Label("anchor"), el).Padding(20).AutomationId("root"));
                    await c.Settle(150);
                    log.Add($"    promotion by a {name}: {A11yPlatform.ReadFlags(s)}");
                }

                // The image sequence: description → exclusion → both cleared, naive and three-layer.
                foreach (var algorithm in new[] { "naive", "three-layer" })
                {
                    var (r, s) = await Mount(A11yInclusionTree(kind, "D"));
                    await c.Settle(150);
                    var captured = A11yPlatform.ReadFlags(s);
                    A11yPlatform.ApplyDeclared(s, false, null);
                    await c.Settle(100);
                    var excluded = A11yPlatform.ReadFlags(s);
                    c.Render(A11yInclusionTree(kind, null));
                    await c.Drain();
                    A11yEmptySemantics(s);
                    if (algorithm == "naive") A11yPlatform.WriteFlags(s, captured);
                    else A11yPlatform.ThreeLayer(s, intrinsic, null, null);
                    await c.Settle(150);
                    var end = A11yState(r, s);
                    log.Add($"    sequence [{algorithm}]: described {captured}; excluded {excluded}; cleared {end}; fresh {freshPlain}; {(end == freshPlain ? "matches" : "DIFFERS")}");
                }

                // Every final state: fresh, three-layer from a dirty native, naive from a dirty native.
                var mismatchThree = new List<string>();
                var mismatchNaive = new List<string>();
                foreach (var description in new string?[] { null, "D" })
                    foreach (var inTree in new bool?[] { null, true, false })
                        foreach (var excludedFlag in new bool?[] { null, true, false })
                        {
                            var label = $"desc={description ?? "-"} inTree={inTree?.ToString() ?? "-"} excluded={excludedFlag?.ToString() ?? "-"}";
                            var (fr, fs) = await Mount(A11yInclusionTree(kind, description));
                            A11yPlatform.ApplyDeclared(fs, inTree, excludedFlag);
                            await c.Settle(80);
                            var fresh = A11yState(fr, fs);
                            foreach (var algorithm in new[] { "three-layer", "naive" })
                            {
                                var (tr, ts) = await Mount(A11yInclusionTree(kind, "X"));
                                await c.Settle(50);
                                var captured = A11yPlatform.ReadFlags(ts);
                                A11yPlatform.ApplyDeclared(ts, true, true);
                                c.Render(A11yInclusionTree(kind, description));
                                await c.Drain();
                                if (description is null) A11yEmptySemantics(ts);
                                if (algorithm == "three-layer") A11yPlatform.ThreeLayer(ts, intrinsic, inTree, excludedFlag);
                                else if (inTree is null && excludedFlag is null) A11yPlatform.WriteFlags(ts, captured);
                                else
                                {
                                    A11yPlatform.WriteFlags(ts, captured);
                                    A11yPlatform.ApplyDeclared(ts, inTree, excludedFlag);
                                }
                                await c.Settle(80);
                                var reached = A11yState(tr, ts);
                                if (reached != fresh) (algorithm == "three-layer" ? mismatchThree : mismatchNaive).Add($"{label}: fresh {fresh}; reached {reached}");
                            }
                        }
                totalThree += mismatchThree.Count;
                totalNaive += mismatchNaive.Count;
                log.Add($"    18 final states: three-layer mismatches {mismatchThree.Count}, naive mismatches {mismatchNaive.Count}");
                foreach (var m in mismatchThree) log.Add("      three-layer: " + m);
                foreach (var m in mismatchNaive.Take(6)) log.Add("      naive: " + m);

                // A replacement native: hidden, then a clip (the direct registry replaces the view), then the enforcement.
                {
                    var (r, s) = await Mount(A11yInclusionTree(kind, "D"));
                    A11yPlatform.ApplyDeclared(s, false, null);
                    await c.Settle(100);
                    var before = $"{A11yPlatform.Types(s)} {A11yPlatform.ReadFlags(s)}";
                    c.Render(A11yInclusionTree(kind, "D", clip: true));
                    await c.Drain();
                    await c.WaitFor(() => ((IList<IView>)r)[1].Handler?.PlatformView is not null, "the replaced subject");
                    var s2 = ((IList<IView>)r)[1];
                    await c.Settle(150);
                    var replaced = ReferenceEquals(A11yPlatform.Native(s2), A11yPlatform.Native(s)) ? "same native" : "new native";
                    var lost = A11yState(r, s2);
                    var (fr, fs) = await Mount(A11yInclusionTree(kind, null, clip: true));
                    await c.Settle(150);
                    var intrinsicClip = A11yPlatform.ReadFlags(fs);
                    var (fr2, fs2) = await Mount(A11yInclusionTree(kind, "D", clip: true));
                    A11yPlatform.ApplyDeclared(fs2, false, null);
                    await c.Settle(100);
                    var fresh = A11yState(fr2, fs2);
                    var (r3, s3) = await Mount(A11yInclusionTree(kind, "D"));
                    A11yPlatform.ApplyDeclared(s3, false, null);
                    c.Render(A11yInclusionTree(kind, "D", clip: true));
                    await c.Drain();
                    await c.WaitFor(() => ((IList<IView>)r3)[1].Handler?.PlatformView is not null, "the replaced subject");
                    s3 = ((IList<IView>)r3)[1];
                    await c.Settle(100);
                    A11yPlatform.ThreeLayer(s3, intrinsicClip, false, null);
                    await c.Settle(100);
                    var enforced = A11yState(r3, s3);
                    log.Add($"    replacement by a clip: before {before}; after ({replaced}, {A11yPlatform.Types(s2)}) {lost}; enforced on the new native {enforced}; fresh {fresh}; {(enforced == fresh ? "matches" : "DIFFERS")}");
                }
            }
            Check(A11yPlatform.Exposed(c.ById<IView>("root")).Count > 0, "the exposure walk lists elements (positive control)");
        }
        finally
        {
            A11yDump($"A8 inclusion layers [{variant}] (three-layer mismatches {totalThree}, naive {totalNaive})", log);
        }
    }

    // ── A8b: retained cells (R1) ─────────────────────────────────────────

    private static IView? A11yCellImage(IView label) => label switch
    {
        DirectView { Parent: DirectLayout layout } when layout.Count > 0 => layout[0],
        Microsoft.Maui.Controls.Element { Parent: Microsoft.Maui.Controls.Layout l } when l.Count > 0 => l[0],
        _ => null,
    };

    /// <summary>
    /// A8b (R1): a list whose cells alternate described (A), decorative (B, hidden) and plain (C) images, with
    /// ReuseItemTrees; the algorithm runs on every realized cell at mount and after each scroll (where a rebind seam would
    /// run). Each rebound image's flags are compared with a fresh cell of its item's kind.
    /// </summary>
    private static async Task A11yInclusionCells(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            static string KindOf(int i) => (i % 3) switch { 0 => "A", 1 => "B", _ => "C" };
            Element Cell(int i) => HStack(8,
                Image(A11yImageSource()).Size(24, 24).Semantics(KindOf(i) == "A" ? $"desc {i}" : null),
                Label($"item {i}").Height(40));
            // Fresh flags per kind: a cell of each kind mounted alone (fresh natives), with the declared inclusion.
            var freshFlags = new Dictionary<string, A11yPlatform.Flags>();
            A11yPlatform.Flags intrinsic = default;
            foreach (var (kind, index) in new[] { ("C", 2), ("A", 0), ("B", 1) })
            {
                c.Unmount(keepWindowPage: true);
                c.Show(VStack(Cell(index)).Padding(20), A11yRegistry(variant));
                await c.WaitFor(() => c.TryFind<IView>(v => v is ILabel l && l.Text == $"item {index}" && v.Handler is not null) is not null, $"item {index}");
                await c.Settle(250);
                var image = A11yCellImage(c.Find<IView>(v => v is ILabel l && l.Text == $"item {index}"))!;
                if (kind == "C") intrinsic = A11yPlatform.ReadFlags(image);
                if (kind == "B") A11yPlatform.ApplyDeclared(image, false, null);
                await c.Settle(100);
                freshFlags[kind] = A11yPlatform.ReadFlags(image);
            }
            log.Add($"fresh cells: A {freshFlags["A"]}; B {freshFlags["B"]}; C {freshFlags["C"]}");

            foreach (var algorithm in new[] { "naive", "three-layer" })
            {
                var captured = new System.Runtime.CompilerServices.ConditionalWeakTable<object, object>();
                var items = Enumerable.Range(0, 200).ToList();
                c.Unmount(keepWindowPage: true);
                c.Show(CollectionView(items, i => $"k{i}", Cell) with { ReuseItemTrees = true }, A11yRegistry(variant));
                await c.WaitFor(() => c.TryFind<IView>(v => v is ILabel l && l.Text == "item 0" && v.Handler is not null) is not null, "item 0");
                await c.Settle(400);
                var bound = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
                void Enforce()
                {
                    foreach (var l in c.FindAll<ILabel>(l => l.Text?.StartsWith("item ", StringComparison.Ordinal) == true && ((IView)l).Handler is not null))
                    {
                        if (A11yCellImage((IView)l) is not { } image || A11yPlatform.Native(image) is not { } native) continue;
                        var kind = KindOf(int.Parse(l.Text!["item ".Length..], System.Globalization.CultureInfo.InvariantCulture));
                        bool? inTree = kind == "B" ? false : null;
                        if (kind == "C") A11yEmptySemantics(image);
                        if (algorithm == "three-layer") A11yPlatform.ThreeLayer(image, intrinsic, inTree, null);
                        else
                        {
                            if (inTree is not null && !captured.TryGetValue(native, out _)) captured.Add(native, A11yPlatform.ReadFlags(image));
                            if (inTree is not null) A11yPlatform.ApplyDeclared(image, inTree, null);
                            else if (captured.TryGetValue(native, out var flags)) A11yPlatform.WriteFlags(image, (A11yPlatform.Flags)flags);
                        }
                    }
                }
                List<(object Native, string Kind, string Text, A11yPlatform.Flags Flags)> Snapshot() =>
                    [.. c.FindAll<ILabel>(l => l.Text?.StartsWith("item ", StringComparison.Ordinal) == true && ((IView)l).Handler is not null)
                        .Select(l => (A11yCellImage((IView)l), l))
                        .Where(p => p.Item1 is not null && A11yPlatform.Native(p.Item1) is not null)
                        .Select(p => (A11yPlatform.Native(p.Item1!)!, KindOf(int.Parse(p.l.Text!["item ".Length..], System.Globalization.CultureInfo.InvariantCulture)), p.l.Text!, A11yPlatform.ReadFlags(p.Item1!)))];
                Enforce();
                await c.Settle(150);
                foreach (var s in Snapshot()) bound[s.Native] = s.Kind;
                var cv = c.Find<Microsoft.Maui.Controls.CollectionView>();
                cv.ScrollTo(199, position: ScrollToPosition.End, animate: true);
                await c.Settle(1200);
                Enforce();
                cv.ScrollTo(60, position: ScrollToPosition.Start, animate: true);
                await c.Settle(1200);
                Enforce();
                await c.Settle(200);
                var transitions = new Dictionary<string, (int Count, int Wrong)>();
                var examples = new List<string>();
                foreach (var s in Snapshot())
                {
                    if (!bound.TryGetValue(s.Native, out var was) || was == s.Kind) continue;
                    var key = $"{was}→{s.Kind}";
                    var wrong = !s.Flags.Equals(freshFlags[s.Kind]);
                    var t = transitions.GetValueOrDefault(key);
                    transitions[key] = (t.Count + 1, t.Wrong + (wrong ? 1 : 0));
                    if (wrong && examples.Count < 4) examples.Add($"{s.Text} ({key}): {s.Flags}, fresh {freshFlags[s.Kind]}");
                }
                log.Add($"[{algorithm}] rebound images by transition (rebound / wrong): {string.Join(", ", transitions.Select(kv => $"{kv.Key} {kv.Value.Count}/{kv.Value.Wrong}"))}; {string.Join("; ", examples)}");
                if (transitions.Count == 0) log.Add($"[{algorithm}] no rebound image with a changed kind (the scrolls recycled none here)");
            }
        }
        finally
        {
            A11yDump($"A8b inclusion on retained cells [{variant}]", log);
        }
    }

    // ── A9: the post-mapping seam (R2) ────────────────────────────────────

    private static bool s_seamOn;
    private static bool s_seamInstalled;
    private static readonly List<string> s_seam = [];
    private static int s_seamFrame;

    private static void A11ySeamLog(string what) { if (s_seamOn) s_seam.Add($"{what}@f{s_seamFrame}"); }

    private static void A11yInstallSeamProbes()
    {
        if (s_seamInstalled) return;
        s_seamInstalled = true;
        void Probe<TV, TH>(IPropertyMapper<TV, TH> mapper, string name) where TV : IElement where TH : IElementHandler =>
            mapper.AppendToMapping(nameof(IView.Semantics), (handler, view) => A11ySeamLog($"{name}.Semantics({(view as IView)?.AutomationId})"));
        Probe(Microsoft.Maui.Handlers.ViewHandler.ViewMapper, "ViewMapper");
        Probe(Microsoft.Maui.Handlers.LabelHandler.Mapper, "LabelHandler");
        Probe(Microsoft.Maui.Handlers.ImageHandler.Mapper, "ImageHandler");
        Probe(Microsoft.Maui.Handlers.ButtonHandler.Mapper, "ButtonHandler");
        Probe(Microsoft.Maui.Handlers.LayoutHandler.Mapper, "LayoutHandler");
        Probe(DirectLabelHandler.DirectMapper, "DirectLabelHandler");
    }

    /// <summary>
    /// A9 (R2): for Controls and direct labels and images: the order of HandlerChanged, the Semantics mappings (which
    /// appended probes run: the view mapper's and each concrete mapper's), Configure, a dispatched callback, and the
    /// frame; then late semantic writes with unchanged declarations (a property set, an app style, a binding), and a
    /// reconnect with a stale callback pending.
    /// </summary>
    private static async Task A11yMappingSeam(FixtureContext c)
    {
        var log = new List<string>();
        A11yInstallSeamProbes();
        var previousHook = DirectView.HandlerChangedHook;
        using var frames = new FrameWatch(() => s_seamFrame++);
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            foreach (var variant in new[] { "controls", "direct" })
            {
                s_seam.Clear();
                s_seamOn = true;
                void OnHandler(IView view, object? handler)
                {
                    A11ySeamLog($"HandlerChanged({view.AutomationId}, {(handler is null ? "null" : "handler")}{(view is DirectView ? "" : ", a Controls view")})");
                    if (handler is null) return;
                    var native = A11yPlatform.Native(view);
                    var connectedHandler = view.Handler;
                    c.Window.Dispatcher.Dispatch(() => A11ySeamLog($"posted({view.AutomationId}, {(ReferenceEquals(native, A11yPlatform.Native(view)) ? "same native" : $"STALE native: {native?.GetType().Name ?? "null"} → {A11yPlatform.Native(view)?.GetType().Name ?? "null"}, {(ReferenceEquals(connectedHandler, view.Handler) ? "same handler" : "another handler")}")})"));
                }
                DirectView.HandlerChangedHook = (view, previous) => { previousHook?.Invoke(view, previous); OnHandler(view, view.Handler); };
                var subscribed = new HashSet<object>(ReferenceEqualityComparer.Instance);
                T Hooked<T>(T e) where T : ViewElement => variant == "controls"
                    ? e.Set<T, Microsoft.Maui.Controls.View>(v =>
                    {
                        A11ySeamLog($"Configure({v.AutomationId}, handler {(v.Handler is null ? "none" : "present")})");
                        if (subscribed.Add(v)) v.HandlerChanged += (_, _) => OnHandler(v, v.Handler);
                    })
                    : e;
                c.Unmount(keepWindowPage: true);
                c.Show(VStack(8,
                    Hooked(Label("seam label").Semantics("described").AutomationId("seam-L")),
                    Hooked(Image(A11yImageSource()).Size(24, 24).Semantics("image").AutomationId("seam-I"))).Padding(20).AutomationId("seam-root"),
                    A11yRegistry(variant));
                s_seam.Add($"mount returned@f{s_seamFrame}");
                var label = await Loaded<IView>(c, "seam-L");
                await c.Settle(300);
                log.Add($"[{variant}] mount: {string.Join(" → ", s_seam)}");

                if (label is Microsoft.Maui.Controls.View cv)
                {
                    s_seam.Clear();
                    SemanticProperties.SetDescription(cv, "late write");
                    log.Add($"[{variant}] a late SemanticProperties write, declarations unchanged: {string.Join(" → ", s_seam)}");
                    s_seam.Clear();
                    cv.Style = new Style(typeof(CLabel)) { Setters = { new Setter { Property = SemanticProperties.HintProperty, Value = "styled hint" } } };
                    log.Add($"[{variant}] an app style with a semantic setter: {string.Join(" → ", s_seam)}");
                    s_seam.Clear();
                    var source = new A11yBindingSource { Text = "bound" };
                    cv.SetBinding(SemanticProperties.DescriptionProperty, new Binding(nameof(A11yBindingSource.Text), source: source));
                    source.Text = "bound again";
                    log.Add($"[{variant}] a binding to the description, its source changed: {string.Join(" → ", s_seam)}");
                    cv.RemoveBinding(SemanticProperties.DescriptionProperty);
                    s_seam.Clear();
                    c.Render(VStack(8,
                        Hooked(Label("seam label").Semantics("described").AutomationId("seam-L")),
                        Hooked(Image(A11yImageSource()).Size(24, 24).Semantics("image").AutomationId("seam-I"))).Padding(20).AutomationId("seam-root"));
                    await c.Drain();
                    log.Add($"[{variant}] an equal Reactor render after them: {string.Join(" → ", s_seam)}; the label reads {A11yPlatform.Describe(label)}");
                }

                // A reconnect: the label leaves its layout, its handler disconnects, it is inserted again.
                s_seam.Clear();
                var parent = variant == "controls" ? (IList<IView>)(Microsoft.Maui.Controls.Layout)((Microsoft.Maui.Controls.Element)label).Parent!
                    : (IList<IView>)((DirectView)label).Parent!;
                var index = parent.IndexOf(label);
                var oldNative = A11yPlatform.Native(label);
                c.Window.Dispatcher.Dispatch(() => A11ySeamLog($"pending-before-reconnect({(ReferenceEquals(oldNative, A11yPlatform.Native(label)) ? "same native" : "STALE native")})"));
                parent.RemoveAt(index);
                label.Handler?.DisconnectHandler();
                if (label.Handler is not null) label.Handler = null;
                parent.Insert(index, label);
                await c.Settle(300);
                log.Add($"[{variant}] reconnect ({(ReferenceEquals(oldNative, A11yPlatform.Native(label)) ? "same native" : "new native")}): {string.Join(" → ", s_seam)}");
                s_seamOn = false;
                DirectView.HandlerChangedHook = previousHook;
            }
        }
        finally
        {
            s_seamOn = false;
            DirectView.HandlerChangedHook = previousHook;
            A11yDump("A9 the post-mapping seam", log);
        }
    }

    private sealed class A11yBindingSource : System.ComponentModel.INotifyPropertyChanged
    {
        private string _text = "";
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        public string Text
        {
            get => _text;
            set { _text = value; PropertyChanged?.Invoke(this, new(nameof(Text))); }
        }
    }

    // ── A10: ghosts under a direction change (R3) ─────────────────────────

    /// <summary>A10 (R3): a ghost (a 3 s fade exit) while its page flips to RTL, back to MatchParent, and its parent gets an explicit direction.</summary>
    private static async Task A11yGhosts(FixtureContext c, string variant)
    {
        var log = new List<string>();
        ContentPage? page = null;
        try
        {
            var present = true;
            Element Tree() => VStack(8,
                Label("keep").FontSize(20).TextColor(MColors.Black).Width(300).HorizontalOptions(LayoutOptions.Start).AutomationId("keep"),
                present ? Label("ghost").FontSize(20).TextColor(MColors.Black).Width(300).HorizontalOptions(LayoutOptions.Start).Transition(Transition.Fade, Curve.Linear(4000)).AutomationId("ghost") : null,
                Label("after").AutomationId("after")).Padding(20).AutomationId("root");
            c.Show(Tree(), A11yRegistry(variant));
            var ghost = await Loaded<IView>(c, "ghost");
            await c.Settle(300);
            page = (ContentPage)c.Window.Page!;
            string Read(string what) => $"{what}: ghost {A11yPlatform.Direction(ghost)} x {Platform.WindowFrame(ghost).X:0} {A11yInk(ghost)} alpha {AnimPlatform.Read(ghost, AnimChannel.Opacity):0.##}; keep {A11yPlatform.Direction(c.ById<IView>("keep"))} {A11yInk(c.ById<IView>("keep"))}";
            log.Add(Read("before the exit"));
            present = false;
            c.Render(Tree());
            await c.Settle(300);
            log.Add(Read("exit started"));
            page.FlowDirection = FlowDirection.RightToLeft;
            await c.Settle(300);
            log.Add(Read("page flipped to RTL during the exit"));
            page.FlowDirection = FlowDirection.MatchParent;
            await c.Settle(300);
            log.Add(Read("page back to MatchParent during the exit"));
            var root = c.ById<IView>("root");
            if (root is Microsoft.Maui.Controls.View controls) controls.FlowDirection = FlowDirection.RightToLeft;
            else A11yPlatform.PrototypeDirection(root, FlowDirection.RightToLeft);
            await c.Settle(300);
            log.Add(Read("the parent explicit RTL during the exit"));
            await c.Settle(3500);
            log.Add($"after the exit: ghost still attached {ghost.Handler is not null && A11yPlatform.Native(ghost) is not null}");
        }
        finally
        {
            if (page is not null) page.FlowDirection = FlowDirection.MatchParent;
            A11yDump($"A10 ghosts under a direction change [{variant}]", log);
        }
    }

    // ── A11: FD4's traversal (R4) ────────────────────────────────────────

    private static readonly List<string> s_walkTrace = [];

    /// <summary>
    /// The prototype walk: every node under <paramref name="start"/> in the visual tree (handlerless nodes included),
    /// never pruned; each native view with MatchParent gets its nearest native ancestor's attribute.
    /// </summary>
    private static int A11yWalk(IVisualTreeElement start)
    {
        var writes = 0;
        s_walkTrace.Clear();
#if IOS || MACCATALYST
        void Visit(IVisualTreeElement node, UIKit.UISemanticContentAttribute inherited)
        {
            // A bridge stands for its direct view (spec 905 §2.11.1 rule 12): the walk writes the direct view.
            node = ReactorVisualTree.Resolve(node) as IVisualTreeElement ?? node;
            var next = inherited;
            if (s_walkTrace.Count < 40) s_walkTrace.Add($"{node.GetType().Name}{(node is IView iv && iv.AutomationId is { Length: > 0 } aid ? "#" + aid : "")}{(node is IView hv && A11yPlatform.Native(hv) is UIKit.UIView nv ? ":" + nv.SemanticContentAttribute : ":-")}");
            if (node is IView view && A11yPlatform.Native(view) is UIKit.UIView native)
            {
                var own = view.FlowDirection;
                var attr = own switch
                {
                    FlowDirection.RightToLeft => UIKit.UISemanticContentAttribute.ForceRightToLeft,
                    FlowDirection.LeftToRight => UIKit.UISemanticContentAttribute.ForceLeftToRight,
                    _ => inherited,
                };
                if (native.SemanticContentAttribute != attr)
                {
                    native.SemanticContentAttribute = attr;
                    writes++;
                    if (view is ITextAlignment) view.Handler?.UpdateValue(nameof(ITextAlignment.HorizontalTextAlignment));
                    view.InvalidateMeasure();
                }
                next = attr;
            }
            // Never pruned: a handlerless node (a Shell item, section or content, a bridge) passes its inherited
            // attribute on; a node whose attribute already matches is still descended. Children come from the visual
            // tree, the logical tree (Shell's pages) and Shell content's page.
            var children = new List<IVisualTreeElement>(node.GetVisualChildren());
            if (node is Microsoft.Maui.Controls.Element element)
                foreach (var logical in ((IElementController)element).LogicalChildren)
                    if (logical is IVisualTreeElement v && !children.Contains(v)) children.Add(v);
            if (node is ShellContent content && ((IShellContentController)content).Page is IVisualTreeElement page && !children.Contains(page)) children.Add(page);
            foreach (var child in children) Visit(child, next);
        }
        var startAttr = start is IView sv && sv.Parent?.Handler?.PlatformView is UIKit.UIView pv ? pv.SemanticContentAttribute : UIKit.UISemanticContentAttribute.Unspecified;
        Visit(start, startAttr);
#endif
        return writes;
    }

    /// <summary>
    /// A11 (R4): a Shell (plain MAUI) and a Reactor CollectionView under RTL, returned to MatchParent: what stays
    /// stale, what a cell realized later reads, and what the prototype walk (handlerless nodes and cells included) fixes.
    /// </summary>
    private static async Task A11yTraversal(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var window = c.Window;
        try
        {
            if (variant == "native-shell")
            {
                CLabel Text(string t) => new() { Text = t, FontSize = 20, TextColor = MColors.Black, BackgroundColor = MColors.White, WidthRequest = 300, HorizontalOptions = LayoutOptions.Start, AutomationId = t };
                var shell = new Shell { FlyoutBehavior = FlyoutBehavior.Disabled };
                var item = new FlyoutItem { Title = "Section" };
                item.Items.Add(new ShellContent { Title = "Alpha", Content = new ContentPage { Content = new VerticalStackLayout { Padding = 20, Children = { Text("alpha text") } } } });
                item.Items.Add(new ShellContent { Title = "Beta", Content = new ContentPage { Content = new VerticalStackLayout { Padding = 20, Children = { Text("beta text") } } } });
                shell.Items.Add(item);
                c.Pages.Set(shell);
                await c.WaitFor(() => shell.CurrentPage is { IsLoaded: true }, "the shell's page");
                await c.Settle(500);
                string Read() => $"alpha {(c.TryFind<IView>(v => v.AutomationId == "alpha text") is { } a ? $"{A11yPlatform.Direction(a)} {A11yInk(a)}" : "missing")}; {A11yChrome(window, "Alpha", "Beta")}";
                log.Add("LTR: " + Read());
                shell.FlowDirection = FlowDirection.RightToLeft;
                await c.Settle(600);
                log.Add("Shell RTL: " + Read());
                shell.FlowDirection = FlowDirection.MatchParent;
                await c.Settle(600);
                log.Add("Shell back to MatchParent: " + Read());
                shell.CurrentItem = item.Items[1];
                await c.Settle(800);
                log.Add($"then the Beta tab (realized after the clear): beta {(c.TryFind<IView>(v => v.AutomationId == "beta text") is { } b ? $"{A11yPlatform.Direction(b)} {A11yInk(b)}" : "missing")}");
                shell.CurrentItem = item.Items[0];
                await c.Settle(800);
                var pages = item.Items.SelectMany(section => section.Items).Select(content => ((IShellContentController)content).Page).Where(p => p is not null).ToList();
                log.Add($"pages' own FlowDirection after the clear: {string.Join(", ", pages.Select(p => p!.FlowDirection))} (iOS's Shell writes its direction onto a MatchParent page)");
                var shellWrites = A11yWalk(shell);
                await c.Settle(600);
                log.Add($"the prototype walk alone ({shellWrites} writes): " + Read());
                foreach (var p in pages) p!.ClearValue(VisualElement.FlowDirectionProperty);
                shellWrites = A11yWalk(shell);
                await c.Settle(600);
                log.Add($"the pages' declared direction restored (ClearValue), then the walk ({shellWrites} writes): " + Read());
                log.Add("    walk trace: " + string.Join(" > ", s_walkTrace));
                shell.FlowDirection = FlowDirection.LeftToRight;
                await c.Settle(600);
                log.Add("explicit LTR (positive control): " + Read());
                return;
            }

            var items = Enumerable.Range(0, 200).Select(i => $"cell {i}").ToList();
            c.Show(CollectionView(items, s => s, s => Label(s).FontSize(20).TextColor(MColors.Black).BackgroundColor(MColors.White).Width(300).Height(44).AutomationId(s)), A11yRegistry(variant));
            await Loaded<IView>(c, "cell 0");
            await c.Settle(400);
            var page = (ContentPage)c.Window.Page!;
            string Cells()
            {
                var realized = c.FindAll<IView>(v => v.AutomationId?.StartsWith("cell ", StringComparison.Ordinal) == true && v.Handler is not null).ToList();
                var groups = realized.GroupBy(v => $"{A11yPlatform.Direction(v)} {A11ySide(v)}");
                return $"{realized.Count} realized: {string.Join(", ", groups.Select(g => $"{g.Key} ×{g.Count()}"))}";
            }
            log.Add("LTR: " + Cells());
            page.FlowDirection = FlowDirection.RightToLeft;
            await c.Settle(500);
            log.Add("page RTL: " + Cells());
            var flipWrites = A11yWalk((IVisualTreeElement)page);
            await c.Settle(500);
            log.Add($"  … the prototype walk after the flip ({flipWrites} writes): " + Cells());
            page.FlowDirection = FlowDirection.MatchParent;
            await c.Settle(500);
            log.Add("page back to MatchParent: " + Cells());
            var cv = c.Find<Microsoft.Maui.Controls.CollectionView>();
            cv.ScrollTo(150, position: ScrollToPosition.Start, animate: false);
            await c.Settle(800);
            log.Add("scrolled to 150 (cells realized after the clear): " + Cells());
            var writes = A11yWalk((IVisualTreeElement)page);
            await c.Settle(500);
            log.Add($"the prototype walk from the page ({writes} writes): " + Cells());
            page.FlowDirection = FlowDirection.LeftToRight;
            await c.Settle(500);
            log.Add("explicit LTR on the page (positive control): " + Cells());
            page.FlowDirection = FlowDirection.MatchParent;
        }
        finally
        {
            window.FlowDirection = FlowDirection.MatchParent;
            A11yDump($"A11 FD4's traversal [{variant}]", log);
        }
    }

    // ── A12: z-index for Controls children of direct layouts (R5) ────────

    /// <summary>
    /// A12 (R5, direct registry): two overlapping buttons in a direct grid, the first raised by ZIndex: as a Controls
    /// child (anchored), clip-wrapped, shadow-wrapped, themed (a direct child), and replaced by a clip after mount; set,
    /// raised by an update, then MAUI's command routed through the owner layout (the prototype). Pixel and tap oracles.
    /// </summary>
    private static async Task A11yZIndexBridged(FixtureContext c)
    {
        var log = new List<string>();
        var app = Application.Current!;
        var originalTheme = app.UserAppTheme;
        var clicks = new Dictionary<string, int> { ["a"] = 0, ["b"] = 0 };
        try
        {
            app.UserAppTheme = AppTheme.Light;
            foreach (var shape in new[] { "controls child", "clip-wrapped", "shadow-wrapped", "themed direct", "clip after mount" })
            {
                var z = 0;
                var clipped = shape != "clip after mount";
                ButtonElement A()
                {
                    var a = Button("a", () => clicks["a"]++).BackgroundColor(MColors.Red).Grid(0, 0).AutomationId("a");
                    a = shape switch
                    {
                        "controls child" => a.Set<ButtonElement, CButton>(_ => { }),
                        "clip-wrapped" => a.Clip(new RectangleGeometry(new Rect(0, 0, 400, 400))),
                        "shadow-wrapped" => a.Shadow(new Microsoft.Maui.Controls.Shadow { Brush = new SolidColorBrush(MColors.Gray), Offset = new Point(1, 1), Radius = 1, Opacity = 0.2f }),
                        "clip after mount" when !clipped => a,
                        "clip after mount" => a.Clip(new RectangleGeometry(new Rect(0, 0, 400, 400))),
                        _ => a,
                    };
                    return shape == "themed direct" ? a.Themed(LookProperties.View.ZIndex, AppThemeValue.Of(0, 2)) : z == 0 ? a : a.ZIndex(z);
                }
                Element Tree() => VStack(Grid("60", "160", A(), Button("b", () => clicks["b"]++).BackgroundColor(MColors.Blue).Grid(0, 0).AutomationId("b"))
                    .Size(160, 60).HorizontalOptions(LayoutOptions.Start).AutomationId("zg")).Padding(30);
                c.Unmount(keepWindowPage: true);
                c.Show(Tree(), A11yRegistry("direct"));
                await Loaded<IView>(c, "b");
                await c.Settle(300);
                async Task<string> Read()
                {
                    var zg = c.ById<IView>("zg");
                    var px = (await Snapshot.CaptureAsync(zg)).At(0.06, 0.12);
                    var center = A11yPlatform.Presented(zg).Center;
                    var tap = await AnimTap(c, zg, new Dictionary<string, IView> { ["a"] = c.ById<IView>("a"), ["b"] = c.ById<IView>("b") }, clicks, (center.X, center.Y));
                    var a = c.ById<IView>("a");
                    return $"{(px.R > 0.8 && px.B < 0.3 ? "red(a)" : px.B > 0.8 && px.R < 0.3 ? "blue(b)" : A11yPx(px))} tap→{tap}; a {A11yPlatform.Types(a)} parent {((a as Microsoft.Maui.Controls.Element)?.Parent ?? (a as DirectView)?.Parent)?.GetType().Name} {A11yPlatform.ZOrder(a)} IView.ZIndex {a.ZIndex}";
                }
                log.Add($"{shape}: mounted, a below: {await Read()}");
                if (shape == "controls child" && c.ById<IView>("a") is Microsoft.Maui.Controls.View direct)
                {
                    // The same change made on the Controls view itself, outside a render (MAUI's own path only).
                    direct.ZIndex = 1;
                    await c.Settle(300);
                    log.Add($"    a.ZIndex = 1 set on the Controls view directly (no render): {await Read()}");
                    direct.ZIndex = 0;
                    await c.Settle(300);
                    log.Add($"    back to 0 directly: {await Read()}");
                }
                if (shape == "themed direct")
                {
                    app.UserAppTheme = AppTheme.Dark;
                    await c.Settle(300);
                    log.Add($"    dark theme (a's ZIndex 2): {await Read()}");
                }
                else
                {
                    if (shape == "clip after mount")
                    {
                        clipped = true;
                        c.Render(Tree());
                        await c.Drain();
                        await c.Settle(300);
                        log.Add($"    clip added (replacement), z 0: {await Read()}");
                    }
                    z = 1;
                    c.Render(Tree());
                    await c.Drain();
                    await c.Settle(300);
                    log.Add($"    a raised (ZIndex 1) by an update: {await Read()}");
                }
                var av = c.ById<IView>("a");
                var owner = av is DirectView d ? d.Parent as IView : DirectLayout.VisualParentOf(av);
                owner?.Handler?.Invoke("UpdateZIndex", av);
                await c.Settle(300);
                log.Add($"    MAUI's UpdateZIndex routed through the owner layout ({owner?.GetType().Name ?? "none"}): {await Read()}");
                app.UserAppTheme = AppTheme.Light;
            }
        }
        finally
        {
            app.UserAppTheme = originalTheme;
            A11yDump("A12 z-index for Controls children of direct layouts [direct]", log);
        }
    }

    // ── A13: an asymmetric rotation oracle (R8) ──────────────────────────

    /// <summary>The centroid of the red pixels in a view's snapshot, in its own coordinates, or null.</summary>
    private static async Task<Point?> A11yRedCentroid(IView container)
    {
        var s = (await Snapshot.CaptureAsync(container));
        var f = Platform.WindowFrame(container);
        double sx = 0, sy = 0;
        var n = 0;
        for (var y = 0; y < s.Height; y += 1)
            for (var x = 0; x < s.Width; x += 1)
            {
                var p = s.At((double)x / Math.Max(1, s.Width - 1), (double)y / Math.Max(1, s.Height - 1));
                if (p.A > 0.5 && p.R > 0.7 && p.G < 0.35 && p.B < 0.35) { sx += x; sy += y; n++; }
            }
        return n == 0 ? null : new Point(sx / n * f.Width / s.Width, sy / n * f.Height / s.Height);
    }

    /// <summary>Negates the rotation the platform shows (the mutant the oracle must catch).</summary>
    private static void A11yNegateNativeRotation(IView view, double degrees)
    {
#if IOS || MACCATALYST
        if (A11yPlatform.Outer(view) is UIKit.UIView v)
            v.Layer.Transform = CoreAnimation.CATransform3D.MakeRotation((nfloat)(-degrees * Math.PI / 180), 0, 0, 1);
#elif ANDROID
        if (A11yPlatform.Outer(view) is Android.Views.View v) v.Rotation = (float)-degrees;
#endif
    }

    /// <summary>
    /// A13 (R8): a 80×40 box with a 12×12 red marker at its start-top corner, rotated about its centre; the marker's
    /// centroid at 30° and 90° is predicted from its centroid at 0° (a differential oracle, valid under RTL too), then the
    /// native angle is negated and the oracle must miss.
    /// </summary>
    private static async Task A11yRotation(FixtureContext c, string variant)
    {
        var log = new List<string>();
        ContentPage? page = null;
        try
        {
            foreach (var rtl in new[] { false, true })
            {
                foreach (var degrees in new[] { 30.0, 90.0 })
                {
                    var angle = 0.0;
                    Element Tree() => VStack(Grid("200", "200",
                        Grid("40", "80", Label("").BackgroundColor(MColors.Red).Size(12, 12).HorizontalOptions(LayoutOptions.Start).VerticalOptions(LayoutOptions.Start))
                            .Size(80, 40).BackgroundColor(MColors.White).Rotation(angle).HorizontalOptions(LayoutOptions.Center).VerticalOptions(LayoutOptions.Center).AutomationId("rot"))
                        .Size(200, 200).BackgroundColor(MColors.White).HorizontalOptions(LayoutOptions.Start).AutomationId("rot-host")).Padding(20);
                    c.Unmount(keepWindowPage: true);
                    c.Show(Tree(), A11yRegistry(variant));
                    await Loaded<IView>(c, "rot");
                    await Loaded<IView>(c, "rot-host");
                    page = (ContentPage)c.Window.Page!;
                    page.FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.MatchParent;
                    await c.Settle(400);
                    var host = c.ById<IView>("rot-host");
                    var center = new Point(100, 100);
                    if (await A11yRedCentroid(host) is not { } p0) { log.Add($"{(rtl ? "RTL" : "LTR")} {degrees}°: no marker found at 0°"); continue; }
                    angle = degrees;
                    c.Render(Tree());
                    await c.Drain();
                    await c.Settle(300);
                    var rad = degrees * Math.PI / 180;
                    var (dx, dy) = (p0.X - center.X, p0.Y - center.Y);
                    var expected = new Point(center.X + dx * Math.Cos(rad) - dy * Math.Sin(rad), center.Y + dx * Math.Sin(rad) + dy * Math.Cos(rad));
                    var got = await A11yRedCentroid(host);
                    var err = got is { } g ? Math.Sqrt(Math.Pow(g.X - expected.X, 2) + Math.Pow(g.Y - expected.Y, 2)) : double.NaN;
                    // The mutant: the native angle negated. Written natively, MAUI re-applies the declared transform before
                    // the snapshot (its arrange), so the negated angle is declared instead; the platform then shows -θ.
                    angle = -degrees;
                    c.Render(Tree());
                    await c.Drain();
                    await c.Settle(300);
                    var mutant = await A11yRedCentroid(host);
                    var mutErr = mutant is { } m ? Math.Sqrt(Math.Pow(m.X - expected.X, 2) + Math.Pow(m.Y - expected.Y, 2)) : double.NaN;
                    log.Add($"{(rtl ? "RTL" : "LTR")} {degrees}°: marker at 0° {p0.X:0.#},{p0.Y:0.#} (direction {A11yPlatform.Direction(c.ById<IView>("rot"))}); expected {expected.X:0.#},{expected.Y:0.#}; got {got?.X:0.#},{got?.Y:0.#} (error {err:0.#}); with the native angle negated {mutant?.X:0.#},{mutant?.Y:0.#} (error {mutErr:0.#}) → oracle {(err < 3 && mutErr > 6 ? "discriminates" : "DOESN'T discriminate")}");
                }
            }
        }
        catch (Exception e)
        {
            log.Add("threw: " + e.ToString().Replace('\n', ' '));
            throw;
        }
        finally
        {
            if (page is not null) page.FlowDirection = FlowDirection.MatchParent;
            A11yDump($"A13 rotation, asymmetric marker [{variant}]", log);
        }
    }

    // ── A14: lifecycle combinations under RTL (R9) ────────────────────────

    /// <summary>
    /// A14 (R9, direct registry, page RTL): a label whose host is replaced (a clip, a swipe, a style that needs Controls,
    /// each added and removed), a leaf bridge (a direct label in a Controls FlexLayout), and recycled cells: direction,
    /// text and the prototype inclusion across each replacement.
    /// </summary>
    private static async Task A11yLifecycle(FixtureContext c)
    {
        var log = new List<string>();
        ContentPage? page = null;
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            var mode = "plain";
            var shadowStyle = ElementStyles.Empty.Add(Label("").Shadow(new Microsoft.Maui.Controls.Shadow { Brush = new SolidColorBrush(MColors.Gray), Offset = new Point(1, 1), Radius = 1, Opacity = 0.2f }));
            Element Subject()
            {
                var l = Label("subject text").FontSize(20).TextColor(MColors.Black).BackgroundColor(MColors.White).Width(300).HorizontalOptions(LayoutOptions.Start).AutomationId("s");
                return mode switch
                {
                    "clip" => l.Clip(new RectangleGeometry(new Rect(0, 0, 400, 400))),
                    "swipe" => l.OnSwipe(_ => { }),
                    "style" => WithStyles(shadowStyle, l),
                    _ => l,
                };
            }
            Element Tree() => VStack(8, Subject(),
                FlexLayout(Label("leaf text").FontSize(20).TextColor(MColors.Black).BackgroundColor(MColors.White).Width(300).AutomationId("leaf")).Width(320).Height(40).AutomationId("flex"))
                .Padding(20).AutomationId("root");
            c.Show(Tree(), A11yRegistry("direct"));
            await Loaded<IView>(c, "s");
            page = (ContentPage)c.Window.Page!;
            page.FlowDirection = FlowDirection.RightToLeft;
            await c.Settle(400);
            string Read()
            {
                var s = c.ById<IView>("s");
                var leaf = c.ById<IView>("leaf");
                return $"s {A11yPlatform.Types(s)} {A11yPlatform.Direction(s)} {A11yInk(s)} {A11yPlatform.ReadFlags(s)}; leaf {A11yPlatform.Types(leaf)} {A11yPlatform.Direction(leaf)} {A11yInk(leaf)}";
            }
            log.Add("RTL, plain: " + Read());
            A11yPlatform.ApplyDeclared(c.ById<IView>("s"), false, null);
            log.Add("  prototype hidden on the direct label: " + Read());
            foreach (var m in new[] { "clip", "swipe", "style" })
            {
                mode = m;
                c.Render(Tree());
                await c.Drain();
                await c.Settle(400);
                log.Add($"{m} added (replacement): " + Read());
                mode = "plain";
                c.Render(Tree());
                await c.Drain();
                await c.Settle(400);
                log.Add($"{m} removed (back to direct): " + Read());
            }

            // Recycled cells under RTL.
            var items = Enumerable.Range(0, 200).Select(i => $"row {i}").ToList();
            c.Unmount(keepWindowPage: true);
            c.Show(CollectionView(items, s => s, s => Label(s).FontSize(20).TextColor(MColors.Black).BackgroundColor(MColors.White).Width(300).Height(44)) with { ReuseItemTrees = true }, A11yRegistry("direct"));
            await c.WaitFor(() => c.TryFind<IView>(v => v is ILabel l && l.Text == "row 0" && v.Handler is not null) is not null, "row 0");
            await c.Settle(500);
            var before = c.FindAll<ILabel>(l => l.Text?.StartsWith("row ", StringComparison.Ordinal) == true).ToDictionary(l => (object)l, l => l.Text, ReferenceEqualityComparer.Instance);
            var fresh = before.Keys.Cast<IView>().Where(v => v.Handler is not null).GroupBy(v => $"{A11yPlatform.Direction(v)} {A11ySide(v)}");
            log.Add($"fresh cells under RTL (positive control): {string.Join(", ", fresh.Select(g => $"{g.Key} ×{g.Count()}"))}");
            var cv = c.Find<Microsoft.Maui.Controls.CollectionView>();
            cv.ScrollTo(199, position: ScrollToPosition.End, animate: true);
            await c.Settle(1200);
            cv.ScrollTo(80, position: ScrollToPosition.Start, animate: true);
            await c.Settle(1200);
            var rebound = c.FindAll<ILabel>(l => l.Text?.StartsWith("row ", StringComparison.Ordinal) == true && before.TryGetValue(l, out var t) && t != l.Text).Cast<IView>().ToList();
            var groups = rebound.GroupBy(v => $"{A11yPlatform.Direction(v)} {A11ySide(v)}");
            log.Add($"recycled cells under RTL: {rebound.Count} rebound: {string.Join(", ", groups.Select(g => $"{g.Key} ×{g.Count()}"))}");
        }
        finally
        {
            if (page is not null) page.FlowDirection = FlowDirection.MatchParent;
            A11yDump("A14 lifecycle combinations under RTL [direct]", log);
        }
    }

    // ── A15: the system locale's direction (R10) ──────────────────────────

    private static string A11yLocale()
    {
        var culture = System.Globalization.CultureInfo.CurrentUICulture.Name;
#if IOS || MACCATALYST
        var app = UIKit.UIApplication.SharedApplication.UserInterfaceLayoutDirection;
        return $"culture {culture}; preferred {Foundation.NSLocale.PreferredLanguages.FirstOrDefault()}; app layout {app}; MAUI RequestedLayoutDirection {AppInfo.Current.RequestedLayoutDirection}";
#elif ANDROID
        var config = Android.App.Application.Context.Resources!.Configuration!;
        return $"culture {culture}; locale {config.Locales.Get(0)}; configuration layout {(Convert.ToInt32(config.LayoutDirection) == 1 ? "RTL" : "LTR")}; MAUI RequestedLayoutDirection {AppInfo.Current.RequestedLayoutDirection}";
#elif WINDOWS
        return $"culture {culture}; WinUI language {Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride}; MAUI RequestedLayoutDirection {AppInfo.Current.RequestedLayoutDirection}";
#else
        return culture;
#endif
    }

    /// <summary>
    /// A15 (R10): with the app's locale set to Arabic by the host (run.sh: REACTOR_APP_LOCALE=ar), and no direction
    /// declared anywhere: what the window, the page and the native views report, placement and text in plain MAUI and both
    /// registries (anchored views included); then an explicit LTR page, and a page flipped RTL and back to MatchParent.
    /// </summary>
    private static async Task A11ySystemLocale(FixtureContext c)
    {
        var log = new List<string>();
        log.Add(A11yLocale());
        try
        {
            if (AppInfo.Current.RequestedLayoutDirection != Microsoft.Maui.ApplicationModel.LayoutDirection.RightToLeft)
                throw new SkipException($"the app's locale isn't right to left ({A11yLocale()}); run with REACTOR_APP_LOCALE=ar");
            c.ShowNative(new CLabel { Text = "placeholder" });
            var page = (ContentPage)c.Window.Page!;
            log.Add($"window eff {A11yPlatform.Effective(c.Window)}; page eff {A11yPlatform.Effective(page)}");
            var t = A11yNativeFlowTree();
            c.ShowNative(t.Root);
            await NativeLoaded(c, t.Named["ent"]);
            await c.Settle(400);
            log.Add("plain MAUI, nothing declared: " + A11yFlowSnapshot(t, page));
            foreach (var variant in new[] { "controls", "direct" })
            {
                c.Unmount(keepWindowPage: true);
                c.Show(A11yFlowElement(false), A11yRegistry(variant));
                await Loaded<IView>(c, "ent");
                await c.Settle(400);
                page = (ContentPage)c.Window.Page!;
                log.Add($"[{variant}] nothing declared: " + A11yReactorFlowSnapshot(c, page));
                page.FlowDirection = FlowDirection.LeftToRight;
                await c.Settle(400);
                log.Add($"[{variant}] page explicit LTR: " + A11yReactorFlowSnapshot(c, page));
                page.FlowDirection = FlowDirection.MatchParent;
                await c.Settle(400);
                log.Add($"[{variant}] page back to MatchParent: " + A11yReactorFlowSnapshot(c, page));
            }
        }
        finally
        {
            A11yDump("A15 the system locale's direction", log);
        }
    }

    // ── A16: the host's accessibility tree (R10) ─────────────────────────

    private static int s_dumps;

    /// <summary>Asks the host for its accessibility tree (XCUITest's source on iOS, uiautomator on Android) and waits for it.</summary>
    private static async Task<string> A11yHostDump(FixtureContext c, string name)
    {
        var id = ++s_dumps;
        await c.Settle(300);
        Console.WriteLine($"REACTOR-A11Y-DUMP {id}");
        await Task.Delay(8000);
        return $"dump {id} ({name})";
    }

    /// <summary>
    /// A16 (R10): the same states as the in-process walk, read by the host's accessibility tooling: plain MAUI with a
    /// described label, a hidden label, an excluded layout and an unnamed image with an AutomationId; then the direct
    /// registry's semantics set and cleared (today's stale clear).
    /// </summary>
    private static async Task A11yHostTree(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            var described = new CLabel { Text = "visible text", AutomationId = "host-described" };
            SemanticProperties.SetDescription(described, "Described name");
            SemanticProperties.SetHint(described, "Described hint");
            var hidden = new CLabel { Text = "hidden label", AutomationId = "host-hidden" };
            AutomationProperties.SetIsInAccessibleTree(hidden, false);
            var excluded = new VerticalStackLayout { AutomationId = "host-excluded", Children = { new CLabel { Text = "excluded child" } } };
            AutomationProperties.SetExcludedWithChildren(excluded, true);
            var image = new Microsoft.Maui.Controls.Image { Source = A11yImageSource(), WidthRequest = 24, HeightRequest = 24, AutomationId = "host-image" };
            var root = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(20), Children = { new CLabel { Text = "plain label", AutomationId = "host-plain" }, described, hidden, excluded, image } };
            c.ShowNative(root);
            await NativeLoaded(c, image);
            await c.Settle(400);
            log.Add($"{await A11yHostDump(c, "plain MAUI")}: in-process exposed [{string.Join(" | ", A11yPlatform.Exposed(root))}]");

            Element Tree(string? description) => VStack(8, Label("direct text").Semantics(description, description is null ? null : "direct hint").AutomationId("host-direct"), Label("other")).Padding(20).AutomationId("host-root");
            c.Show(Tree("Direct name"), A11yRegistry("direct"));
            await Loaded<IView>(c, "host-direct");
            await c.Settle(300);
            log.Add($"{await A11yHostDump(c, "direct, semantics set")}: in-process exposed [{string.Join(" | ", A11yPlatform.Exposed(c.ById<IView>("host-root")))}]");
            c.Render(Tree(null));
            await c.Drain();
            await c.Settle(300);
            log.Add($"{await A11yHostDump(c, "direct, semantics cleared")}: in-process exposed [{string.Join(" | ", A11yPlatform.Exposed(c.ById<IView>("host-root")))}]");
        }
        finally
        {
            A11yDump("A16 the host's accessibility tree", log);
        }
    }
}
