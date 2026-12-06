using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CButton = Microsoft.Maui.Controls.Button;
using CEntry = Microsoft.Maui.Controls.Entry;
using CImage = Microsoft.Maui.Controls.Image;
using CLabel = Microsoft.Maui.Controls.Label;

namespace Reactor.Maui.DeviceTests;

// Spec 905 §4.1 (4d-3), A4 and A5: what each platform exposes for SemanticProperties and AutomationProperties, read back
// from the native accessibility tree (UIAccessibility; AccessibilityNodeInfo and addChildrenForAccessibility). On demand.
public static partial class Fixtures
{
    private static readonly (string Name, string? Description, string? Hint, SemanticHeadingLevel? Heading)[] A11ySemanticSteps =
    [
        ("s0 none", null, null, null),
        ("s1 set D1/H1/Level1", "D1", "H1", SemanticHeadingLevel.Level1),
        ("s2 update D2/H2/Level2", "D2", "H2", SemanticHeadingLevel.Level2),
        ("s3 clear the description only", null, "H2", SemanticHeadingLevel.Level2),
        ("s4 clear all", null, null, null),
        ("s5 heading only (Level1)", null, null, SemanticHeadingLevel.Level1),
        ("s6 clear the heading (all unset)", null, null, null),
        ("s7 hint only (H3)", null, "H3", null),
        ("s8 clear the hint (all unset)", null, null, null),
    ];

    private static readonly string[] A11ySemanticIds = ["sem-L", "sem-B", "sem-E", "sem-I", "sem-V"];

    private static ImageSource? s_a11yImage;

    private static ImageSource A11yImageSource()
    {
        if (s_a11yImage is not null) return s_a11yImage;
        var png = TestPng.Solid(24, 24, 30, 120, 200);
        return s_a11yImage = ImageSource.FromStream(() => new MemoryStream(png));
    }

    private static Element A11ySemanticElement((string Name, string? Description, string? Hint, SemanticHeadingLevel? Heading) s, string idSuffix = "")
    {
        T Sem<T>(T e, string id) where T : ViewElement => e.Semantics(s.Description, s.Hint, s.Heading).AutomationId(id + idSuffix);
        return VStack(8,
            Sem(Label("label text"), "sem-L"),
            Sem(Button("button text"), "sem-B"),
            Sem(Entry("entry text"), "sem-E"),
            Sem(Image(A11yImageSource()).Size(24, 24), "sem-I"),
            Sem(VStack(Label("v-child one"), Label("v-child two")), "sem-V")).Padding(20).AutomationId("sem-root");
    }

    private static void A11yApplyNativeSemantics(BindableObject view, string? description, string? hint, SemanticHeadingLevel? heading)
    {
        if (description is null) view.ClearValue(SemanticProperties.DescriptionProperty); else SemanticProperties.SetDescription(view, description);
        if (hint is null) view.ClearValue(SemanticProperties.HintProperty); else SemanticProperties.SetHint(view, hint);
        if (heading is null) view.ClearValue(SemanticProperties.HeadingLevelProperty); else SemanticProperties.SetHeadingLevel(view, heading.Value);
    }

    /// <summary>
    /// A4: semantic description, hint and heading level, and AutomationId, on a label, a button, an entry, an image and a
    /// layout: set, updated, cleared one at a time and together. Native: XAML's way (<c>ClearValue</c> to unset). Controls
    /// and direct: Reactor's <c>.Semantics(...)</c> renders.
    /// </summary>
    private static async Task A11ySemantics(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            var views = new Dictionary<string, IView>();
            IView root;
            if (variant == "native")
            {
                var stack = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(20), AutomationId = "sem-root" };
                stack.Add(new CLabel { Text = "label text", AutomationId = "sem-L" });
                stack.Add(new CButton { Text = "button text", AutomationId = "sem-B" });
                stack.Add(new CEntry { Text = "entry text", AutomationId = "sem-E" });
                stack.Add(new CImage { Source = A11yImageSource(), WidthRequest = 24, HeightRequest = 24, AutomationId = "sem-I" });
                stack.Add(new VerticalStackLayout { AutomationId = "sem-V", Children = { new CLabel { Text = "v-child one" }, new CLabel { Text = "v-child two" } } });
                c.ShowNative(stack);
                root = stack;
                await NativeLoaded(c, stack);
            }
            else
            {
                c.Show(A11ySemanticElement(A11ySemanticSteps[0]), A11yRegistry(variant));
                await Loaded<IView>(c, "sem-V");
                root = c.ById<IView>("sem-root");
            }
            await c.Settle(300);
            foreach (var id in A11ySemanticIds) views[id] = c.ById<IView>(id);
            log.Add("types: " + string.Join(", ", views.Select(kv => $"{kv.Key}={A11yPlatform.Types(kv.Value)}")));

            var setSeen = false;
            foreach (var step in A11ySemanticSteps)
            {
                if (variant == "native")
                    foreach (var v in views.Values) A11yApplyNativeSemantics((BindableObject)v, step.Description, step.Hint, step.Heading);
                else
                    c.Render(A11ySemanticElement(step));
                await c.Drain();
                await c.Settle(200);
                log.Add($"{step.Name}: exposed [{string.Join(" | ", A11yPlatform.Exposed(root))}]");
                foreach (var (id, v) in views) log.Add($"    {id}: {A11yPlatform.Describe(v)}");
                if (step.Description == "D1") setSeen |= A11yPlatform.Describe(views["sem-L"]).Contains("D1", StringComparison.Ordinal);
            }

            if (variant != "native")
            {
                c.Render(A11ySemanticElement(A11ySemanticSteps[1], idSuffix: "-changed"));
                await c.Drain();
                await c.Settle(200);
                log.Add("AutomationId changed by a render (Reactor applies it once): " + string.Join("; ", views.Select(kv => $"{kv.Key}: IView '{kv.Value.AutomationId}', {A11yPlatform.Describe(kv.Value)}")));
            }
            if (variant != "native")
            {
                // A heading set at mount on views that never had a description or hint, then cleared.
                c.Unmount(keepWindowPage: true);
                c.Show(A11ySemanticElement(("h0 heading only at mount", null, null, SemanticHeadingLevel.Level1)), A11yRegistry(variant));
                await Loaded<IView>(c, "sem-V");
                await c.Settle(200);
                foreach (var id in A11ySemanticIds) views[id] = c.ById<IView>(id);
                root = c.ById<IView>("sem-root");
                async Task Log(string name)
                {
                    await c.Drain();
                    await c.Settle(200);
                    log.Add($"{name}: exposed [{string.Join(" | ", A11yPlatform.Exposed(root))}]");
                    foreach (var (id, v) in views) log.Add($"    {id}: {A11yPlatform.Describe(v)}");
                }
                await Log("h0 heading only at mount");
                c.Render(A11ySemanticElement(A11ySemanticSteps[0]));
                await Log("h1 heading cleared (no description or hint ever set)");
                if (variant == "direct")
                {
                    c.Render(A11ySemanticElement(A11ySemanticSteps[1]));
                    await Log("h2 set D1/H1/Level1");
                    c.Render(A11ySemanticElement(A11ySemanticSteps[0]));
                    await Log("h3 cleared (DirectView writes null semantics)");
                    var setter = typeof(Microsoft.UI.Reactor.Maui.Direct.DirectView).GetProperty(nameof(IView.Semantics))!;
                    foreach (var v in views.Values.OfType<Microsoft.UI.Reactor.Maui.Direct.DirectView>())
                    {
                        setter.SetValue(v, new Semantics());
                        v.Handler?.UpdateValue(nameof(IView.Semantics));
                    }
                    await Log("h4 prototype clear: an empty Semantics instead of null, remapped");
                }
            }
            Check(setSeen, "the platform reader sees a set description on the label (positive control)");
        }
        finally
        {
            A11yDump($"A4 semantics [{variant}]", log);
        }
    }

    // ── A5: AutomationProperties ──────────────────────────────────────────

    /// <summary>Emulates MAUI's iOS and Android AutomationProperties mappings on a native view (direct views have no mapping).</summary>
    private static void A11yProtoAutomation(IView view, bool? inTree, bool? excluded)
    {
#if IOS || MACCATALYST
        if (A11yPlatform.Native(view) is not UIKit.UIView n) return;
        if (inTree is { } t) n.IsAccessibilityElement = t;
        if (excluded is { } e) n.AccessibilityElementsHidden = e;
#elif ANDROID
        if (A11yPlatform.Native(view) is not Android.Views.View n) return;
        if (excluded == true) n.ImportantForAccessibility = Android.Views.ImportantForAccessibility.NoHideDescendants;
        else if (inTree is { } t) n.ImportantForAccessibility = t ? Android.Views.ImportantForAccessibility.Yes : Android.Views.ImportantForAccessibility.No;
#endif
    }

    /// <summary>
    /// A5: IsInAccessibleTree and ExcludedWithChildren. Native: MAUI's own mapping on Controls views, set, updated and
    /// cleared, and its interplay with a semantic description (both orders, and a later description change). Direct: the
    /// mapping emulated on direct views, then Reactor renders that remap other properties and the semantics, and MAUI's
    /// mapper keys invoked on a direct view.
    /// </summary>
    private static async Task A11yAutomation(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            var named = new Dictionary<string, IView>();
            IView root;
            async Task Step(string name, Action act)
            {
                try
                {
                    act();
                }
                catch (Exception e)
                {
                    log.Add($"{name}: threw {e.GetType().Name}: {e.Message}");
                }
                await c.Drain();
                await c.Settle(200);
                log.Add($"{name}: exposed [{string.Join(" | ", A11yPlatform.Exposed(root))}]");
                foreach (var (id, v) in named) log.Add($"    {id}: {A11yPlatform.Describe(v)}");
            }

            if (variant == "native")
            {
                var L = new CLabel { Text = "label", AutomationId = "L" };
                var B = new CButton { Text = "button", AutomationId = "B" };
                var E = new CEntry { Text = "entry", AutomationId = "E" };
                var v1 = new CLabel { Text = "v1", AutomationId = "v1" };
                var V = new VerticalStackLayout { AutomationId = "V", Children = { v1, new CLabel { Text = "v2" } } };
                var L2 = new CLabel { Text = "label2", AutomationId = "L2" };
                var stack = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(20), Children = { L, B, E, V, L2 } };
                c.ShowNative(stack);
                root = stack;
                await NativeLoaded(c, L2);
                await c.Settle(300);
                foreach (var (id, v) in new (string, IView)[] { ("L", L), ("B", B), ("E", E), ("V", V), ("L2", L2) }) named[id] = v;
                var leaves = new BindableObject[] { L, B, E };
                var inTree = AutomationProperties.IsInAccessibleTreeProperty;
                var excluded = AutomationProperties.ExcludedWithChildrenProperty;

                await Step("a0 baseline", () => { });
                await Step("a1 IsInAccessibleTree false on L/B/E, true on V", () => { foreach (var l in leaves) l.SetValue(inTree, false); V.SetValue(inTree, true); });
                await Step("a2 IsInAccessibleTree cleared (ClearValue) on all", () => { foreach (var l in leaves) l.ClearValue(inTree); V.ClearValue(inTree); });
                await Step("a3 IsInAccessibleTree true on L/B/E, false on V", () => { foreach (var l in leaves) l.SetValue(inTree, true); V.SetValue(inTree, false); });
                await Step("a4 IsInAccessibleTree false on L/B/E (after true)", () => { foreach (var l in leaves) l.SetValue(inTree, false); });
                await Step("a5 all cleared; ExcludedWithChildren true on V", () => { foreach (var l in leaves) l.ClearValue(inTree); V.ClearValue(inTree); V.SetValue(excluded, true); });
                await Step("a6 ExcludedWithChildren false on V", () => V.SetValue(excluded, false));
                await Step("a7a ExcludedWithChildren true on V again", () => V.SetValue(excluded, true));
                await Step("a7b ExcludedWithChildren cleared on V", () => V.ClearValue(excluded));
                await Step("a8 L: IsInAccessibleTree false, then a description", () => { L.SetValue(inTree, false); SemanticProperties.SetDescription(L, "D"); });
                await Step("a9 L: the description changed (Semantics remapped)", () => SemanticProperties.SetDescription(L, "D2"));
                await Step("a10 L2: a description first, then IsInAccessibleTree false", () => { SemanticProperties.SetDescription(L2, "E"); L2.SetValue(inTree, false); });
                await Step("a11 V: ExcludedWithChildren true, then a child's description set", () => { V.SetValue(excluded, true); SemanticProperties.SetDescription(v1, "child desc"); });
                await Step("a12 V: Excluded cleared, IsInAccessibleTree false, a hint on the layout", () => { V.ClearValue(excluded); V.SetValue(inTree, false); SemanticProperties.SetHint(V, "layout hint"); });
                await Step("a13 V: IsInAccessibleTree true and ExcludedWithChildren true together", () => { V.SetValue(inTree, true); V.SetValue(excluded, true); });
                await Step("a14 L: the text changed (Text remapped) while IsInAccessibleTree false", () => L.Text = "label!");
                Check(A11yPlatform.Exposed(root).Count > 0, "the exposure walk lists elements (positive control)");
            }
            else
            {
                Element Tree(string text, string? description, bool extra) => VStack(8,
                    Label(text).Semantics(description).AutomationId("L"),
                    Button("button").AutomationId("B"),
                    Entry("entry").AutomationId("E"),
                    VStack(Label("v1").AutomationId("v1"), Label("v2"), extra ? Label("v3").AutomationId("v3") : null).AutomationId("V"),
                    Label("label2").AutomationId("L2")).Padding(20).AutomationId("root");
                c.Show(Tree("label", null, false), A11yRegistry(variant));
                await Loaded<IView>(c, "L2");
                await c.Settle(300);
                root = c.ById<IView>("root");
                foreach (var id in new[] { "L", "B", "E", "V", "L2" }) named[id] = c.ById<IView>(id);
                log.Add("types: " + string.Join(", ", named.Select(kv => $"{kv.Key}={A11yPlatform.Types(kv.Value)}")));
                log.Add($"ViewHandler.ViewMapper keys include IsInAccessibleTree: {Microsoft.Maui.Handlers.ViewHandler.ViewMapper.GetKeys().Contains("IsInAccessibleTree")}, ExcludedWithChildren: {Microsoft.Maui.Handlers.ViewHandler.ViewMapper.GetKeys().Contains("ExcludedWithChildren")}");

                await Step("d0 baseline", () => { });
                await Step("d1 prototype: L/B/E out of the tree, V in", () =>
                {
                    foreach (var id in new[] { "L", "B", "E" }) A11yProtoAutomation(named[id], false, null);
                    A11yProtoAutomation(named["V"], true, null);
                });
                await Step("d2 a re-render changes L's text (Text remapped)", () => c.Render(Tree("label!", null, false)));
                await Step("d3 a re-render sets L's description (Semantics remapped)", () => c.Render(Tree("label!", "D", false)));
                await Step("d4 a re-render changes L's description", () => c.Render(Tree("label!", "D2", false)));
                await Step("d5 MAUI's mapper keys invoked on direct views (UpdateValue)", () =>
                {
                    foreach (var v in named.Values)
                    {
                        v.Handler?.UpdateValue("IsInAccessibleTree");
                        v.Handler?.UpdateValue("ExcludedWithChildren");
                    }
                });
                await Step("d6 prototype: V excluded with children", () => { A11yProtoAutomation(named["V"], null, true); });
                await Step("d7 a re-render adds a child v3 to V while excluded", () => c.Render(Tree("label!", "D2", true)));
                Check(A11yPlatform.Exposed(root).Count > 0, "the exposure walk lists elements (positive control)");
            }
        }
        finally
        {
            A11yDump($"A5 AutomationProperties [{variant}]", log);
        }
    }
}
