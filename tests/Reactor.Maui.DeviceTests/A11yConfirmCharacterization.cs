using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 071 §4 (4d-3), the confirmation round on 71ed0969: B1 (Android's delegate chain) and the Mac Catalyst image premise.
// On demand: REACTOR_DEVICE_TEST_FILTER=Characterize_A11y_B.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> A11yConfirmCharacterizationFixtures() =>
    [
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_A11y_B1_DelegateChain [{v}]", c => A11yDelegateChain(c, v), 180, OnDemand: true)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_A11y_B4_ImageHiding [{v}]", c => A11yImageHiding(c, v), 120, OnDemand: true)),
        .. new[] { "controls", "direct", "direct-rtl", "late" }.Select(v => new Fixture($"Characterize_A11y_B5_SeamTrace [{v}]", c => A11ySeamTrace(c, v), 60, OnDemand: true)),
        new("Characterize_A11y_I3_InWindowButton", A11yInWindowButton, 60, OnDemand: true),
        new("Characterize_A11y_R12_LayoutLabel", A11yLayoutLabel, 60, OnDemand: true),
    ];

    /// <summary>
    /// The review's layout kind in Semantics_Readback (Controls registry, Mac Catalyst): a cleared layout read a label made
    /// of its children's where a fresh one reads none. A MAUI layout's native label: fresh, set, set to null; and through
    /// SemanticProperties set and cleared; with the accessibility runtime loaded.
    /// </summary>
    private static async Task A11yLayoutLabel(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
#if IOS || MACCATALYST
            Microsoft.Maui.Controls.VerticalStackLayout Make() => new() { Children = { new Microsoft.Maui.Controls.Label { Text = "child one" }, new Microsoft.Maui.Controls.Label { Text = "child two" } } };
            var a = Make();
            var b = Make();
            var d = Make();
            c.ShowNative(new Microsoft.Maui.Controls.VerticalStackLayout { Padding = new Thickness(20), Children = { a, b, d } });
            await NativeLoaded(c, d);
            await c.Settle(300);
            static string L(IView v) => v.Handler?.PlatformView is UIKit.UIView u ? $"label={u.AccessibilityLabel ?? "null"} element={u.IsAccessibilityElement} class={u.GetType().Name}" : "-";
            log.Add($"fresh: {L(a)}");
            var na = (UIKit.UIView)a.Handler!.PlatformView!;
            na.AccessibilityLabel = "D";
            log.Add($"native label D: {L(a)}");
            na.AccessibilityLabel = null;
            log.Add($"native label null: {L(a)}");
            na.IsAccessibilityElement = true;
            na.AccessibilityLabel = "D";
            na.IsAccessibilityElement = false;
            na.AccessibilityLabel = null;
            log.Add($"native element true + D, then false + null: {L(a)}");
            SemanticProperties.SetDescription(b, "D");
            await c.Settle(200);
            log.Add($"SemanticProperties D: {L(b)}");
            b.ClearValue(SemanticProperties.DescriptionProperty);
            await c.Settle(200);
            log.Add($"SemanticProperties cleared: {L(b)}");
            SemanticProperties.SetDescription(d, "D");
            await c.Settle(200);
            SemanticProperties.SetDescription(d, null);
            await c.Settle(200);
            log.Add($"SemanticProperties set to null: {L(d)}");
#endif
        }
        finally
        {
            A11yDump("R12 a MAUI layout's native label, fresh, set and cleared", log);
            c.Unmount();
        }
    }

    /// <summary>
    /// I3 (pr-review): what a button's element flag reads once it is in a window but before its first layout — the moment
    /// AX5's clean read could take it — against after layout. A MAUI Button added to a laid-out layout (its native joins the
    /// window synchronously) and a bare UIButton added to a view in the window, each read at once, then after a layout pass.
    /// </summary>
    private static async Task A11yInWindowButton(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            var host = new Microsoft.Maui.Controls.VerticalStackLayout { Padding = new Thickness(20), Children = { new Microsoft.Maui.Controls.Label { Text = "anchor" } } };
            c.ShowNative(host);
            await NativeLoaded(c, host);
            await c.Settle(300);
            for (var round = 0; round < 3; round++)
            {
                var button = new Microsoft.Maui.Controls.Button { Text = $"button {round}" };
                host.Children.Add(button);
                var atAdd = Read(button);
                await c.Settle(300);
                log.Add($"MAUI Button {round}: at add {atAdd}; after layout {Read(button)}");
            }
#if IOS || MACCATALYST
            if (host.Handler?.PlatformView is UIKit.UIView container)
            {
                var bare = new UIKit.UIButton(UIKit.UIButtonType.System);
                bare.SetTitle("bare", UIKit.UIControlState.Normal);
                container.AddSubview(bare);
                var atAdd = $"window {(bare.Window is null ? "no" : "yes")}, bounds {bare.Bounds.Width:0}x{bare.Bounds.Height:0}, element {bare.IsAccessibilityElement}";
                bare.Frame = new CoreGraphics.CGRect(20, 200, 120, 44);
                bare.LayoutIfNeeded();
                log.Add($"bare UIButton: at add {atAdd}; after layout element {bare.IsAccessibilityElement}");
                bare.RemoveFromSuperview();
            }
#endif
        }
        finally
        {
            A11yDump("I3 an in-window button's element flag before and after layout", log);
            c.Unmount();
        }

        static string Read(IView view)
        {
#if IOS || MACCATALYST
            return view.Handler?.PlatformView is UIKit.UIView v
                ? $"window {(v.Window is null ? "no" : "yes")}, bounds {v.Bounds.Width:0}x{v.Bounds.Height:0}, element {v.IsAccessibilityElement}"
                : "no native";
#else
            return A11yPlatform.ReadFlags(view).ToString();
#endif
        }
    }

    /// <summary>
    /// B1: a CollectionView (its RecyclerView's delegate gives collection info and scroll actions) and a tapped label
    /// (the Controls delegate gives the click action), each described, hidden, then cleared. The clear runs MAUI alone, the
    /// revision-1 three layers (a raw null delegate), and the chain-keeping three layers (MAUI's wrapper unwound before
    /// the clear is mapped). Every reading is compared with a fresh mount of the same final declaration.
    /// </summary>
    private static async Task A11yDelegateChain(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            var items = Enumerable.Range(0, 60).Select(i => $"row {i}").ToList();
            ViewElement Subject(string kind, string? description) => (kind == "list"
                ? (ViewElement)CollectionView(items, s => s, s => Label(s).Height(44)).Height(300)
                : Label("tap me").OnTap(() => { }).Height(44)).Semantics(description);
            Element Tree(string kind, string? description) => VStack(8, Label("anchor"), Subject(kind, description)).Padding(20).AutomationId("root");
            async Task<IView> Mount(string kind, string? description)
            {
                c.Unmount(keepWindowPage: true);
                c.Show(Tree(kind, description), A11yRegistry(variant));
                var root = await Loaded<IView>(c, "root");
                await c.WaitFor(() => ((IList<IView>)root)[1].Handler?.PlatformView is not null, "the subject's platform view");
                await c.Settle(400);
                return ((IList<IView>)root)[1];
            }
            string Read(IView v) => $"{A11yPlatform.NodeExtras(v)}; delegates {A11yPlatform.DelegateChain(v)}";

            foreach (var kind in new[] { "list", "tap" })
            {
                var fresh = await Mount(kind, null);
                var intrinsic = A11yPlatform.ReadFlags(fresh);
                var freshRead = Read(fresh);
                log.Add($"{kind} ({A11yPlatform.Types(fresh)}) fresh: {freshRead}; {intrinsic}");
                var freshDescribed = await Mount(kind, "D");
                log.Add($"    fresh described: {Read(freshDescribed)}");

                foreach (var algorithm in new[] { "MAUI alone", "raw null (rev 1)", "chain kept (B1)" })
                {
                    var s = await Mount(kind, "D");
                    A11yPlatform.ApplyDeclared(s, false, null);
                    await c.Settle(100);
                    var hidden = Read(s);
                    if (algorithm == "chain kept (B1)") A11yPlatform.UnwindMauiDelegate(s);
                    c.Render(Tree(kind, null));
                    await c.Drain();
                    A11yEmptySemantics(s);
                    if (algorithm == "raw null (rev 1)") A11yPlatform.ThreeLayer(s, intrinsic, null, null);
                    else if (algorithm == "chain kept (B1)") A11yPlatform.ThreeLayerChain(s, intrinsic, null, null);
                    else A11yPlatform.WriteFlags(s, intrinsic);
                    await c.Settle(200);
                    var cleared = Read(s);
                    log.Add($"    [{algorithm}] hidden: {hidden}");
                    log.Add($"    [{algorithm}] cleared: {cleared} → {(Same(cleared, freshRead) ? "matches fresh" : "DIFFERS from fresh")}");

                    // An inclusion toggle alone, after the clear.
                    A11yPlatform.ApplyDeclared(s, false, null);
                    await c.Settle(100);
                    if (algorithm == "raw null (rev 1)") A11yPlatform.ThreeLayer(s, intrinsic, null, null);
                    else if (algorithm == "chain kept (B1)") A11yPlatform.ThreeLayerChain(s, intrinsic, null, null);
                    else A11yPlatform.WriteFlags(s, intrinsic);
                    await c.Settle(200);
                    var toggled = Read(s);
                    log.Add($"    [{algorithm}] hidden then restored: {toggled} → {(Same(toggled, freshRead) ? "matches fresh" : "DIFFERS from fresh")}");
                }
            }
        }
        finally
        {
            A11yDump($"B1 the delegate chain [{variant}]", log);
        }

        // The delegate chain's class names differ between a fresh native and a restored one only by MAUI's wrapper, which a
        // fresh described view carries too; compare what services read: collection info, actions and importance.
        static bool Same(string a, string b) => a.Split("; delegates")[0] == b.Split("; delegates")[0];
    }

    /// <summary>
    /// B4 (gate premise 3): whether an image can be hidden. A plain image, `IsAccessibilityElement = false` written at
    /// connect, after layout and after the image loads; each read back immediately and over the next frames, with the
    /// handler's mappings logged so a later writer shows.
    /// </summary>
    private static async Task A11yImageHiding(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var mapped = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
#if IOS || MACCATALYST
            Microsoft.Maui.Handlers.ImageHandler.Mapper.AppendToMapping("A11yB4Probe", (_, _) => { });
            foreach (var key in Microsoft.Maui.Handlers.ImageHandler.Mapper.GetKeys().ToList())
            {
                if (key == "A11yB4Probe") continue;
                Microsoft.Maui.Handlers.ImageHandler.Mapper.AppendToMapping(key, (h, v) =>
                {
                    if (s_b4On && v is IView iv && iv.AutomationId == "b4") mapped.Add($"{key}→{A11yPlatform.ReadFlags(iv)}");
                });
            }
            s_b4On = true;
#endif
            c.Unmount(keepWindowPage: true);
            c.Show(VStack(8, Label("anchor"), Image(A11yImageSource()).Size(24, 24).AutomationId("b4")).Padding(20).AutomationId("root"), A11yRegistry(variant));
            var image = await Loaded<IView>(c, "b4");
            log.Add($"at connect: {A11yPlatform.ReadFlags(image)} {A11yImageState(image)} ({A11yPlatform.Types(image)}); mapped [{string.Join(", ", mapped)}]");
            mapped.Clear();
            A11yPlatform.ApplyDeclared(image, false, null);
            log.Add($"false written at connect, read at once: {A11yPlatform.ReadFlags(image)}");
            for (var i = 0; i < 6; i++)
            {
                await c.Settle(100);
                log.Add($"    +{(i + 1) * 100} ms: {A11yPlatform.ReadFlags(image)} {A11yImageState(image)}; mapped [{string.Join(", ", mapped)}]");
                mapped.Clear();
            }
            A11yPlatform.ApplyDeclared(image, false, null);
            log.Add($"false written after layout and load, read at once: {A11yPlatform.ReadFlags(image)}");
            await c.Settle(500);
            log.Add($"    +500 ms: {A11yPlatform.ReadFlags(image)} {A11yImageState(image)}; mapped [{string.Join(", ", mapped)}]; exposed [{string.Join(" | ", A11yPlatform.Exposed(c.ById<IView>("root")))}]");
            A11yPlatform.ApplyDeclared(image, true, null);
            await c.Settle(200);
            log.Add($"true written: {A11yPlatform.ReadFlags(image)}; exposed [{string.Join(" | ", A11yPlatform.Exposed(c.ById<IView>("root")))}]");
            A11yPlatform.ApplyDeclared(image, false, true);
            await c.Settle(200);
            log.Add($"false and AccessibilityElementsHidden written: {A11yPlatform.ReadFlags(image)}; exposed [{string.Join(" | ", A11yPlatform.Exposed(c.ById<IView>("root")))}]");
            A11yPlatform.ApplyDeclared(image, null, false);
            await c.Settle(200);
            log.Add($"hidden cleared: {A11yPlatform.ReadFlags(image)}; exposed [{string.Join(" | ", A11yPlatform.Exposed(c.ById<IView>("root")))}]");
            c.Render(VStack(8, Label("anchor"), Image(A11yImageSource()).Size(24, 24).Semantics("described image").AutomationId("b4")).Padding(20).AutomationId("root"));
            await c.Drain();
            await c.Settle(200);
            A11yPlatform.ApplyDeclared(image, false, null);
            log.Add($"described, false written, read at once: {A11yPlatform.ReadFlags(image)}");
            await c.Settle(300);
            log.Add($"    +300 ms: {A11yPlatform.ReadFlags(image)}; exposed [{string.Join(" | ", A11yPlatform.Exposed(c.ById<IView>("root")))}]");
        }
        finally
        {
#if IOS || MACCATALYST
            s_b4On = false;
#endif
            A11yDump($"B4 image hiding [{variant}]", log);
        }
    }

#if IOS || MACCATALYST
    private static bool s_b4On;
#endif

    private static string A11yImageState(IView view)
    {
#if IOS || MACCATALYST
        if (A11yPlatform.Native(view) is not UIKit.UIImageView v) return "";
        var t = v.GetType();
        var overrides = t.GetProperty(nameof(UIKit.UIView.IsAccessibilityElement))?.DeclaringType?.Name;
        return $"(image {(v.Image is null ? "none" : "loaded")}, label {v.AccessibilityLabel ?? "null"}, traits {v.AccessibilityTraits}, class {v.Class.Name}, declared by {overrides})";
#else
        return "";
#endif
    }

    /// <summary>B5 (implementation): the product seam's steps for a hidden label, with the flags after each.</summary>
    private static async Task A11ySeamTrace(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            await A11yPlatform.EnableAccessibilityRuntime();
            Microsoft.UI.Reactor.Maui.Inclusion.Observer = (step, view) => log.Add($"{step} on {view.GetType().Name} handler {view.Handler?.GetType().Name ?? "none"}: {A11yPlatform.ReadFlags(view)}");
            c.Unmount(keepWindowPage: true);
            var subject = Label("subject text").FontSize(20).TextColor(MColors.Black).BackgroundColor(MColors.White).Width(300).HorizontalOptions(LayoutOptions.Start).AccessibilityHidden().AutomationId("s");
            if (variant == "late") subject = subject.Set<LabelElement, Microsoft.Maui.Controls.Label>(_ => { });
            var tree = VStack(8, Label("anchor"), subject).Padding(20).AutomationId("root");
            c.Show(variant == "direct-rtl" ? tree.FlowDirection(FlowDirection.RightToLeft) : tree, A11yRegistry(variant == "controls" ? "controls" : "direct"));
            var s = await Loaded<IView>(c, "s");
            log.Add($"after connect: {A11yPlatform.ReadFlags(s)} managed {Microsoft.UI.Reactor.Maui.Inclusion.IsManaged(s)}");
            await c.Settle(400);
            log.Add($"after layout: {A11yPlatform.ReadFlags(s)}; exposed [{string.Join(" | ", A11yPlatform.Exposed(c.ById<IView>("root")))}]");
            if (variant == "late") SemanticProperties.SetDescription((BindableObject)s, "late description");
            else s.Handler?.UpdateValue(nameof(IView.Semantics));
            log.Add($"after a remap: {A11yPlatform.ReadFlags(s)}");
            await c.Settle(200);
            log.Add($"later: {A11yPlatform.ReadFlags(s)}; exposed [{string.Join(" | ", A11yPlatform.Exposed(c.ById<IView>("root")))}]");
        }
        finally
        {
            Microsoft.UI.Reactor.Maui.Inclusion.Observer = null;
            A11yDump($"B5 seam trace [{variant}]", log);
        }
    }
}
