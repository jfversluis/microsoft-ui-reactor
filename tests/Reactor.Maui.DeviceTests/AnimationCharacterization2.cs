using System.Diagnostics;
using System.Reflection;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MauiButton = Microsoft.Maui.Controls.Button;
using MauiEntry = Microsoft.Maui.Controls.Entry;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 905 §3.1 (4d-2), continued: ghosts (C8), removals (C9), cells (C10), a theme switch mid-tween (C13) and geometry (C16).
public static partial class Fixtures
{
    private static IEnumerable<Fixture> AnimationCharacterizationFixtures2() =>
    [
        .. new[] { "native", "controls", "direct" }.Select(v => new Fixture($"Characterize_Anim_C8_Ghosts [{v}]", c => AnimGhosts(c, v), 180, OnDemand: true)),
        new("Characterize_Anim_C8_Ghosts [direct, cascaded]", c => { s_cascadeDirect = true; return AnimGhosts(c, "direct").ContinueWith(t => { s_cascadeDirect = false; return t; }).Unwrap(); }, 180, OnDemand: true),
        new("Characterize_Anim_C9_Removal", AnimRemoval, 120, OnDemand: true),
        new("Characterize_Anim_C10_Cells", AnimCells, 180, OnDemand: true),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Anim_C13_ThemeMidTween [{v}]", c => AnimThemeMidTween(c, v), 120, OnDemand: true)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Anim_C16_Geometry [{v}]", c => AnimGeometry(c, v), 120, OnDemand: true)),
        .. new[] { "native", "controls" }.Select(v => new Fixture($"Characterize_Anim_C18_StartTurn [{v}]", c => AnimStartTurn(c, v), 180, OnDemand: true)),
    ];

    /// <summary>
    /// C18: does a tick land inside the start's own turn? A linear 1 → 0.2 opacity tween over 500 ms at rate 16 — plain
    /// MAUI's <c>FadeToAsync</c> (native) or Reactor's <c>.Animate(Curve.Linear(500))</c> (controls) — started with the
    /// manager's ticker idle and with it already running (a keep-alive tween on a sibling). Per start: the ticker fires
    /// inside the start's turn, <c>Environment.TickCount64</c>'s advance across the start, the start's own duration, and
    /// the model at the end of the turn. Positive control: the keep-alive really keeps the ticker running.
    /// </summary>
    private static async Task AnimStartTurn(FixtureContext c, string variant)
    {
        const int Trials = 20;
        var opacity = 1.0;
        var animate = true;
        Element Tree() => VStack(
            (animate ? AnimSubject().Opacity(opacity).Animate(Curve.Linear(500)) : AnimSubject().Opacity(opacity)),
            Label("keep").AutomationId("anim-keep")).Padding(40);
        VisualElement subject, keep;
        if (variant == "native")
        {
            var label = AnimNativeLabel("subject", "anim-subject");
            var keepLabel = new MauiLabel { Text = "keep" };
            c.ShowNative(new VerticalStackLayout { Spacing = 8, Padding = new Thickness(40), Children = { label, keepLabel } });
            await NativeLoaded(c, label);
            subject = label;
            keep = keepLabel;
        }
        else
        {
            c.Show(Tree(), AnimRegistry(variant));
            subject = (VisualElement)await Loaded<IView>(c, "anim-subject");
            keep = (VisualElement)await Loaded<IView>(c, "anim-keep");
        }
        await c.Settle(300);
        using var probe = AnimProbe(c, subject);
        var ticker = probe.Ticker;
        foreach (var running in new[] { false, true })
        {
            var rows = new List<(long Fires, long Ticks, double StartUs, double Model)>();
            for (var trial = 0; trial < Trials; trial++)
            {
                if (running)
                {
                    keep.AbortAnimation("FadeToAsync");
                    keep.Opacity = 1;
                    _ = keep.FadeToAsync(0.5, 5000);
                    await Task.Delay(50);
                    Check(ticker.IsRunning, "positive control: the keep-alive tween keeps the ticker running");
                }
                else
                {
                    var clock = Stopwatch.StartNew();
                    while (ticker.IsRunning && clock.ElapsedMilliseconds < 2000) await Task.Delay(16);
                    if (ticker.IsRunning) throw new CheckFailedException("the ticker didn't go idle");
                }
                var fires = probe.Fires;
                var ticks = Environment.TickCount64;
                var start = Stopwatch.GetTimestamp();
                if (variant == "native")
                    _ = subject.FadeToAsync(0.2, 500, Easing.Linear);
                else
                {
                    opacity = 0.2;
                    c.Render(Tree());
                }
                var startUs = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                rows.Add((probe.Fires - fires, Environment.TickCount64 - ticks, startUs, subject.Opacity));
                await Task.Delay(650);
                // Back to 1 at once, for the next start.
                if (variant == "native")
                {
                    subject.AbortAnimation("FadeToAsync");
                    subject.Opacity = 1;
                }
                else
                {
                    animate = false;
                    opacity = 1;
                    c.Render(Tree());
                    animate = true;
                    c.Render(Tree());
                }
                keep.AbortAnimation("FadeToAsync");
                await Task.Delay(100);
            }
            var advanced = rows.Where(r => Math.Abs(r.Model - 1) > 1e-9).ToList();
            Note($"{variant}, ticker {(running ? "running" : "idle")} at the start: {Trials} starts; fires inside the start's turn " +
                $"[{string.Join(",", rows.Select(r => r.Fires))}]; TickCount64 advance across the start (ms) [{string.Join(",", rows.Select(r => r.Ticks))}]; " +
                $"start µs {Stats(rows.Select(r => r.StartUs))}; model past from at the end of the turn: {advanced.Count} " +
                $"[{string.Join(", ", advanced.Select(r => $"{r.Model:0.####} (fires {r.Fires}, +{r.Ticks} ms)"))}]");
        }
        if (variant != "native") c.Unmount();
    }

    /// <summary>Whether assistive technology can reach a view, from the in-process proxies (spec 905 §3.1).</summary>
    private static string AnimExposed(IView view)
    {
#if IOS || MACCATALYST
        if (AnimPlatform.Native(view) is not UIKit.UIView native) return "no native";
        for (var v = native; v is not null; v = v.Superview)
            if (v.AccessibilityElementsHidden || v.Hidden) return $"hidden (by {(ReferenceEquals(v, native) ? "itself" : v.GetType().Name)})";
        return native.IsAccessibilityElement ? "exposed" : "exposed (container)";
#elif ANDROID
        if (AnimPlatform.Native(view) is not Android.Views.View native) return "no native";
        return native.IsImportantForAccessibility ? "exposed" : "hidden";
#elif WINDOWS
        // UI Automation's control view: an element is in it unless its own AccessibilityView is Raw (WinUI lifts children
        // of a Raw element, so ancestors don't hide it), and it has a peer.
        if (AnimPlatform.Native(view) is not Microsoft.UI.Xaml.UIElement native) return "no native";
        if (Microsoft.UI.Xaml.Automation.AutomationProperties.GetAccessibilityView(native) == Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw) return "hidden (Raw)";
        return Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(native) is null ? "hidden (no peer)" : "exposed";
#else
        return "n/a";
#endif
    }

    private static void AnimIsolateNative(IView view)
    {
#if IOS || MACCATALYST
        if (AnimPlatform.Native(view) is UIKit.UIView native)
        {
            native.AccessibilityElementsHidden = true;
            UIKit.UIAccessibility.PostNotification(UIKit.UIAccessibilityPostNotification.LayoutChanged, null);
        }
#elif ANDROID
        if (AnimPlatform.Native(view) is Android.Views.View native)
        {
            native.ImportantForAccessibility = Android.Views.ImportantForAccessibility.NoHideDescendants;
            (native.Parent as Android.Views.View)?.SendAccessibilityEvent(Android.Views.Accessibility.EventTypes.WindowContentChanged);
        }
#endif
    }

    private static bool s_cascadeDirect;

    private static readonly PropertyInfo DirectInputTransparent = typeof(DirectView).GetProperty(nameof(DirectView.InputTransparent))!;

    /// <summary>Makes a ghost input-transparent the way spec 905 §3.4.5 E9 proposes, for each kind of view.</summary>
    private static string AnimIsolateInput(IView ghost)
    {
        switch (ghost)
        {
            case VisualElement element:
                element.InputTransparent = true;
                AutomationProperties.SetExcludedWithChildren(element, true);
                return $"Controls InputTransparent (cascade {(element as Layout)?.CascadeInputTransparent}), ExcludedWithChildren";
            case DirectView direct:
                direct.OwnTransparent = true;
                DirectInputTransparent.SetValue(direct, true);
                direct.Handler?.UpdateValue(nameof(IView.InputTransparent));
                if (direct.Bridge is { } bridge) bridge.WriteOwn(true, true);
                if (!s_cascadeDirect) return $"direct field and remap{(direct.Bridge is null ? "" : ", bridge.WriteOwn")}, no cascade";
                // 4d-1's effective transparency carried to every direct descendant (a direct layout doesn't cascade itself).
                var written = 0;
                var pending = new Stack<IVisualTreeElement>(((IVisualTreeElement)direct).GetVisualChildren());
                while (pending.TryPop(out var node))
                {
                    if (ReactorVisualTree.Resolve(node) is DirectView d)
                    {
                        DirectInputTransparent.SetValue(d, true);
                        d.Handler?.UpdateValue(nameof(IView.InputTransparent));
                        written++;
                    }
                    else if (node is VisualElement ve) { ve.InputTransparent = true; written++; }
                    foreach (var child in node.GetVisualChildren()) pending.Push(child);
                }
                return $"direct field and remap{(direct.Bridge is null ? "" : ", bridge.WriteOwn")}, cascaded to {written} descendants";
            default:
                return "-";
        }
    }

    /// <summary>The name of the view a tap at <paramref name="target"/>'s centre (presented position) reaches.</summary>
    private static async Task<string> AnimTap(FixtureContext c, IView target, Dictionary<string, IView> named, Dictionary<string, int> clicks, (double X, double Y)? windowPoint = null)
    {
#if IOS || MACCATALYST
        await Task.CompletedTask;
        if (AnimPlatform.Native(target) is not UIKit.UIView native || native.Window is null) return "no native";
        var point = windowPoint is { } p ? new CoreGraphics.CGPoint(p.X, p.Y) : native.ConvertPointToView(new CoreGraphics.CGPoint(native.Bounds.Width / 2, native.Bounds.Height / 2), null);
        var hit = native.Window.HitTest(point, null);
        var names = new Dictionary<UIKit.UIView, string>(ReferenceEqualityComparer.Instance);
        foreach (var (name, view) in named)
        {
            if (view.Handler?.PlatformView is UIKit.UIView pv) names[pv] = name;
            if (view.Handler is IViewHandler { ContainerView: UIKit.UIView cv }) names[cv] = name;
        }
        for (var v = hit; v is not null; v = v.Superview)
            if (names.TryGetValue(v, out var n)) return n;
        return hit is null ? "nothing" : $"other ({hit.GetType().Name})";
#elif ANDROID
        if (AnimPlatform.Native(target) is not Android.Views.View native) return "no native";
        var activity = (Android.App.Activity)c.Window.Handler!.PlatformView!;
        var decor = activity.Window!.DecorView;
        float x, y;
        var density = native.Context?.Resources?.DisplayMetrics?.Density ?? 1;
        var origin = new int[2];
        decor.GetLocationInWindow(origin);
        if (windowPoint is { } wp) { x = (float)(wp.X * density) - origin[0]; y = (float)(wp.Y * density) - origin[1]; }
        else
        {
            var pts = new float[] { native.Width / 2f, native.Height / 2f };
            native.Matrix!.MapPoints(pts);
            var at = new int[2];
            ((Android.Views.View)native.Parent!).GetLocationInWindow(at);
            x = at[0] + native.Left + pts[0] - origin[0];
            y = at[1] + native.Top + pts[1] - origin[1];
        }
        var before = new Dictionary<string, int>(clicks);
        var now = Android.OS.SystemClock.UptimeMillis();
        using (var down = Android.Views.MotionEvent.Obtain(now, now, Android.Views.MotionEventActions.Down, x, y, 0)!) decor.DispatchTouchEvent(down);
        using (var up = Android.Views.MotionEvent.Obtain(now, now + 60, Android.Views.MotionEventActions.Up, x, y, 0)!) decor.DispatchTouchEvent(up);
        await c.Settle(300);
        var got = clicks.Where(kv => kv.Value > before.GetValueOrDefault(kv.Key)).Select(kv => kv.Key).ToList();
        return got.Count == 0 ? "nothing clickable" : string.Join("+", got);
#elif WINDOWS
        // A real click (SendInput, spec 908 WI1) at the presented centre: the target's centre through its render
        // transform, in the window content's coordinates.
        if (AnimPlatform.Native(target) is not Microsoft.UI.Xaml.FrameworkElement native || native.XamlRoot?.Content is not Microsoft.UI.Xaml.FrameworkElement root)
            return "no native";
        var centre = native.TransformToVisual(null).TransformPoint(new global::Windows.Foundation.Point(native.ActualWidth / 2, native.ActualHeight / 2));
        var at = windowPoint is { } wp ? new Point(wp.X, wp.Y) : new Point(centre.X, centre.Y);
        var before = new Dictionary<string, int>(clicks);
        await Reactor.Maui.DeviceTests.WinInput.Click(root, at);
        await c.Settle(300);
        var got = clicks.Where(kv => kv.Value > before.GetValueOrDefault(kv.Key)).Select(kv => kv.Key).ToList();
        return got.Count == 0 ? "nothing clickable" : string.Join("+", got);
#else
        await Task.CompletedTask;
        return "n/a";
#endif
    }

    private static string AnimFocus(IView view)
    {
#if IOS || MACCATALYST
        return AnimPlatform.Native(view) is UIKit.UIView native ? $"focused {view.IsFocused}, first responder {native.IsFirstResponder || (native.Subviews.Any(s => s.IsFirstResponder))}" : "no native";
#elif ANDROID
        if (AnimPlatform.Native(view) is not Android.Views.View native) return "no native";
        var imm = (Android.Views.InputMethods.InputMethodManager?)native.Context?.GetSystemService(Android.Content.Context.InputMethodService);
        return $"focused {view.IsFocused}, has focus {native.HasFocus}, IME active for it {imm?.IsActive}, accepting text {imm?.IsAcceptingText}";
#elif WINDOWS
        if (AnimPlatform.Native(view) is not Microsoft.UI.Xaml.UIElement { XamlRoot: { } root } native) return "no native";
        var within = false;
        for (var node = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) as Microsoft.UI.Xaml.DependencyObject; node is not null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
            within |= ReferenceEquals(node, native);
        return $"focused {view.IsFocused}, platform focus within {within}";
#else
        return $"focused {view.IsFocused}";
#endif
    }

    /// <summary>
    /// C8: a ghost (kept in its layout while it fades out over 300 ms) in each list layout: siblings' frames, taps on the
    /// ghost and its descendants, the accessibility proxies, a focused Entry inside it, and a replacement beside it.
    /// </summary>
    private static async Task AnimGhosts(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var controlChecked = false;
        try
        {
            foreach (var layout in new[] { "VStack", "HStack", "Grid", "FlexLayout", "AbsoluteLayout" })
            {
                var clicks = new Dictionary<string, int> { ["g-button"] = 0, ["r-button"] = 0, ["a"] = 0 };
                var ghostPresent = true;
                var replacement = false;
                IView a, b, ghost, gButton, gEntry, gLabel;
                IView? r = null;
                IView? rEntry = null;
                Layout? nativeLayout = null;
                if (variant == "native")
                {
                    var na = new MauiButton { Text = "a", AutomationId = "a" };
                    na.Clicked += (_, _) => clicks["a"]++;
                    var nb = new MauiLabel { Text = "b", AutomationId = "b" };
                    var gb = new MauiButton { Text = "g-button", AutomationId = "g-button" };
                    gb.Clicked += (_, _) => clicks["g-button"]++;
                    var ge = new MauiEntry { Text = "ghost entry", AutomationId = "g-entry" };
                    var gl = new MauiLabel { Text = "ghost label", AutomationId = "g-label" };
                    var g = new VerticalStackLayout { BackgroundColor = MColors.LightPink, AutomationId = "ghost", Children = { gl, gb, ge } };
                    nativeLayout = layout switch
                    {
                        "VStack" => new VerticalStackLayout { Spacing = 6 },
                        "HStack" => new HorizontalStackLayout { Spacing = 6 },
                        "Grid" => new Microsoft.Maui.Controls.Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)] },
                        "FlexLayout" => new Microsoft.Maui.Controls.FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap },
                        _ => new Microsoft.Maui.Controls.AbsoluteLayout(),
                    };
                    View[] kids = [na, g, nb];
                    for (var i = 0; i < kids.Length; i++)
                    {
                        if (nativeLayout is Microsoft.Maui.Controls.Grid) Microsoft.Maui.Controls.Grid.SetColumn(kids[i], i);
                        if (nativeLayout is Microsoft.Maui.Controls.AbsoluteLayout) Microsoft.Maui.Controls.AbsoluteLayout.SetLayoutBounds(kids[i], new Rect(i * 130, 0, 120, 160));
                        nativeLayout.Add(kids[i]);
                    }
                    c.ShowNative(new VerticalStackLayout { Padding = new Thickness(30), Children = { nativeLayout } });
                    await NativeLoaded(c, ge);
                    (a, b, ghost, gButton, gEntry, gLabel) = (na, nb, g, gb, ge, gl);
                }
                else
                {
                    Element Ghost() => VStack(Label("ghost label").AutomationId("g-label"), Button("g-button", () => clicks["g-button"]++).AutomationId("g-button"),
                        Entry("ghost entry").AutomationId("g-entry")).BackgroundColor(MColors.LightPink).AutomationId("ghost");
                    Element Tree()
                    {
                        Element?[] kids =
                        [
                            Button("a", () => clicks["a"]++).AutomationId("a"),
                            ghostPresent ? Ghost() : null,
                            replacement ? Button("r-button", () => clicks["r-button"]++).AutomationId("r-button") : null,
                            replacement ? Entry("r-entry").AutomationId("r-entry") : null,
                            Label("b").AutomationId("b"),
                        ];
                        kids = [.. kids.Select((k, i) => k is ViewElement ve
                            ? layout == "Grid" ? (Element)(ve with { Modifiers = (ve.Modifiers ?? new()) with { GridColumn = i } })
                            : layout == "AbsoluteLayout" ? ve with { Modifiers = (ve.Modifiers ?? new()) with { AbsoluteBounds = new Rect(i * 130, 0, 120, 160) } }
                            : ve
                            : k)];
                        var host = layout switch
                        {
                            "VStack" => (Element)VStack(6, kids),
                            "HStack" => HStack(6, kids),
                            "Grid" => Grid("Auto", "Auto,Auto,Auto,Auto,Auto", kids),
                            "FlexLayout" => FlexLayout(kids),
                            _ => AbsoluteLayout(kids),
                        };
                        return VStack(host).Padding(30);
                    }
                    c.Show(Tree(), AnimRegistry(variant));
                    gEntry = await Loaded<IView>(c, "g-entry");
                    (a, b, ghost, gButton, gLabel) = (c.ById<IView>("a"), c.ById<IView>("b"), c.ById<IView>("ghost"), c.ById<IView>("g-button"), c.ById<IView>("g-label"));
                    await c.Settle(300);
                    // The replacement, rendered while the ghost is still declared (a stand-in for a returning key).
                    void AddReplacement() { replacement = true; c.Render(Tree()); }
                    void Finalize() { ghostPresent = false; c.Render(Tree()); }
                    ghostActions = (AddReplacement, Finalize);
                }
                await c.Settle(300);
                var named = new Dictionary<string, IView> { ["a"] = a, ["b"] = b, ["ghost"] = ghost, ["g-button"] = gButton, ["g-label"] = gLabel, ["g-entry"] = gEntry };
                var frameA = Platform.WindowFrame(a);
                var frameB = Platform.WindowFrame(b);
                var tapBefore = await AnimTap(c, gButton, named, clicks);
                var exposedBefore = AnimExposed(gLabel);
                gEntry.Focus();
                await c.Settle(400);
                var focusBefore = AnimFocus(gEntry);

                // Exit start: isolation, then a 300 ms fade.
                var isolation = AnimIsolateInput(ghost);
                AnimIsolateNative(ghost);
                gEntry.Unfocus();
                var driver = new ProtoDriver();
                driver.Start(ghost, AnimChannel.Opacity, 1, 0, 600);
                await c.Settle(250);
                var focusAfter = AnimFocus(gEntry);
                var tapGhost = await AnimTap(c, gButton, named, clicks);
                var tapLabel = await AnimTap(c, gLabel, named, clicks);
                var exposedDuring = $"label {AnimExposed(gLabel)}, button {AnimExposed(gButton)}, ghost {AnimExposed(ghost)}";
                var siblingsKept = Platform.WindowFrame(a) == frameA && Platform.WindowFrame(b) == frameB;
                string replacementResult = "-";
                if (variant == "native")
                {
                    var rb = new MauiButton { Text = "r-button", AutomationId = "r-button" };
                    rb.Clicked += (_, _) => clicks["r-button"]++;
                    var index = nativeLayout!.IndexOf((IView)ghost);
                    if (nativeLayout is Microsoft.Maui.Controls.Grid) Microsoft.Maui.Controls.Grid.SetColumn(rb, 3);
                    if (nativeLayout is Microsoft.Maui.Controls.AbsoluteLayout) Microsoft.Maui.Controls.AbsoluteLayout.SetLayoutBounds(rb, new Rect(3 * 130, 0, 120, 160));
                    nativeLayout.Insert(index + 1, rb);
                    var re = new MauiEntry { Text = "r-entry", AutomationId = "r-entry" };
                    if (nativeLayout is Microsoft.Maui.Controls.Grid) Microsoft.Maui.Controls.Grid.SetColumn(re, 4);
                    if (nativeLayout is Microsoft.Maui.Controls.AbsoluteLayout) Microsoft.Maui.Controls.AbsoluteLayout.SetLayoutBounds(re, new Rect(4 * 130, 0, 120, 160));
                    nativeLayout.Insert(index + 2, re);
                    await NativeLoaded(c, re);
                    r = rb;
                    rEntry = re;
                }
                else
                {
                    ghostActions.AddReplacement();
                    r = await Loaded<IView>(c, "r-button");
                    rEntry = await Loaded<IView>(c, "r-entry");
                }
                await c.Settle(250);
                named["r-button"] = r;
                var rFocus = rEntry!.Focus();
                await c.Settle(300);
                replacementResult = $"tap {await AnimTap(c, r, named, clicks)}, accessibility {AnimExposed(r)}; its entry: Focus() {rFocus}, {AnimFocus(rEntry)}, accessibility {AnimExposed(rEntry)}";
                rEntry.Unfocus();
                await c.Settle(300);
                // Finalization: the ghost leaves; siblings move.
                if (variant == "native") nativeLayout!.Remove(ghost);
                else ghostActions.Finalize();
                await c.Settle(300);
                var bMoved = Platform.WindowFrame(b) != frameB;
                var positive = AnimExposed(a);
                controlChecked |= positive.StartsWith("exposed", StringComparison.Ordinal) && exposedBefore.StartsWith("exposed", StringComparison.Ordinal) && tapBefore == "g-button";
                log.Add($"{layout}: before: tap on g-button → {tapBefore}, g-label {exposedBefore}, entry {focusBefore}; isolation [{isolation}]; during the fade: siblings kept their frames {siblingsKept}; " +
                    $"tap at g-button → {tapGhost}, at g-label → {tapLabel}; proxies {exposedDuring}; entry after unfocus: {focusAfter}; replacement: {replacementResult}; after removal b moved {bMoved}; control a {positive}");
                c.Unmount();
                await c.Settle(200);
            }
            Check(controlChecked, "positive control: before isolation the ghost's button takes the tap and its label is exposed, in at least one layout");
        }
        finally
        {
            AnimDump($"C8 ghosts [{variant}]", log);
        }
    }

    private static (Action AddReplacement, Action Finalize) ghostActions;

    /// <summary>C9: MAUI or Reactor removing a view mid-tween: a navigation pop, a root unmount, a window close (Mac Catalyst).</summary>
    private static async Task AnimRemoval(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            // A NavigationPage pop mid-tween.
            var label = AnimNativeLabel("popped", "pop");
            var root = new NavigationPage(new ContentPage { Content = new MauiLabel { Text = "root" } });
            c.Pages.Set(root);
            await c.WaitFor(() => root.IsLoaded, "the navigation page");
            await root.PushAsync(new ContentPage { Content = new VerticalStackLayout { Children = { label } } }, false);
            await NativeLoaded(c, label);
            var weak = new WeakReference(label);
            using (var probe = AnimProbe(c, label))
            {
                var driver = new ProtoDriver { Seq = () => probe.Seq };
                driver.Start(label, AnimChannel.Opacity, 1, 0, 800);
                await Task.Delay(250);
                var before = driver.Attempted;
                await root.PopAsync(true);
                await Task.Delay(50);
                var handler = label.Handler is not null;
                label = null!;
                await Task.Delay(900);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                log.Add($"NavigationPage pop (animated) at 250 ms: handler 50 ms later {handler}; writes after the pop {driver.Attempted - before}; events [{string.Join("; ", driver.Events)}]; escaped {probe.Escaped.Count}; ticker running {probe.Ticker.IsRunning}; collected {!weak.IsAlive}");
            }
            c.Pages.Set(new ContentPage());
            await c.Settle(300);

            // Reactor unmounts mid-tween, both registries.
            foreach (var variant in new[] { "controls", "direct" })
            {
                c.Show(VStack(Label("unmounted").BackgroundColor(MColors.Orange).AutomationId("anim-x")), AnimRegistry(variant));
                var x = await Loaded<IView>(c, "anim-x");
                var weakX = new WeakReference(x);
                using var probe = AnimProbe(c, x);
                var driver = new ProtoDriver { Seq = () => probe.Seq };
                driver.Start(x, AnimChannel.Opacity, 1, 0, 800);
                await Task.Delay(250);
                var before = driver.Attempted;
                c.Unmount();
                var handler = x.Handler is not null;
                x = null!;
                await Task.Delay(900);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                log.Add($"[{variant}] root unmount at 250 ms: handler right after {handler}; writes after {driver.Attempted - before}; events [{string.Join("; ", driver.Events)}]; escaped {probe.Escaped.Count}; ticker running {probe.Ticker.IsRunning}; collected {!weakX.IsAlive}");
            }

            log.Add("window close: not characterized (the device-test app opens no second window: OpenWindow timed out on Mac Catalyst)");
        }
        finally
        {
            AnimDump("C9 removal mid-tween", log);
        }
    }

    /// <summary>C10: tweens on recycled cells, and enter fades on every realized cell while scrolling 200 items.</summary>
    private static async Task AnimCells(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            var items = Enumerable.Range(0, 200).Select(i => $"item {i}").ToList();
            foreach (var fades in new[] { false, true })
            {
                var created = 0;
                var started = 0;
                var cv = new CollectionView
                {
                    ItemsSource = items,
                    ItemTemplate = new DataTemplate(() =>
                    {
                        created++;
                        var l = new MauiLabel { HeightRequest = 44, Padding = new Thickness(12, 0) };
                        l.SetBinding(MauiLabel.TextProperty, ".");
                        if (fades)
                            l.BindingContextChanged += (_, _) =>
                            {
                                started++;
                                l.Opacity = 0;
                                _ = l.FadeToAsync(1, 400);
                            };
                        return l;
                    }),
                };
                c.ShowNative(new Microsoft.Maui.Controls.Grid { Children = { cv } });
                await c.WaitFor(() => cv.Handler is not null, "the collection view");
                await c.Settle(800);
                using var probe = AnimProbe(c, cv);
                using var s = new AnimSampler(() => [], () => probe.Seq);
                await Task.Delay(200);
                var f0 = s.FrameTimes.Count;
                cv.ScrollTo(199, position: ScrollToPosition.End, animate: true);
                await Task.Delay(1500);
                cv.ScrollTo(0, position: ScrollToPosition.Start, animate: true);
                await Task.Delay(1500);
                var nominal = s.MedianInterval();
                var (longFrames, max) = s.LongFrames(nominal);
                log.Add($"{(fades ? "with" : "without")} enter fades: cells created {created}, fades started {started}; scrolling 3 s: frames {s.FrameTimes.Count - f0} (median {nominal:0.0} ms), longer than 1.5× {longFrames}, max {max:0.0} ms; fires {probe.Fires}, {probe.FireMicros / Math.Max(1, probe.Fires):0.0} µs/fire");
                c.ShowNative(new ContentView());
                await c.Settle(300);
            }

            // A cell recycled mid-tween: a 3 s translation on the first cell, then scroll it away and back.
            MauiLabel? first = null;
            var cells = new List<MauiLabel>();
            var cv2 = new CollectionView
            {
                ItemsSource = items,
                ItemTemplate = new DataTemplate(() =>
                {
                    var l = new MauiLabel { HeightRequest = 44 };
                    l.SetBinding(MauiLabel.TextProperty, ".");
                    cells.Add(l);
                    return l;
                }),
            };
            c.ShowNative(new Microsoft.Maui.Controls.Grid { Children = { cv2 } });
            await c.WaitFor(() => cells.Any(l => (l.BindingContext as string) == "item 0" && l.Handler is not null), "the first cell");
            await c.Settle(500);
            first = cells.First(l => (l.BindingContext as string) == "item 0");
            var task = first.TranslateToAsync(60, 0, 3000);
            await Task.Delay(300);
            cv2.ScrollTo(150, position: ScrollToPosition.Start, animate: false);
            await Task.Delay(700);
            var showing = first.BindingContext as string;
            var tx = first.TranslationX;
            await Task.Delay(500);
            var tx2 = first.TranslationX;
            log.Add($"a cell recycled mid-tween: the tweened view now shows '{showing}' (handler {first.Handler is not null}), still being written: translation {tx:0.#} → {tx2:0.#}; AnimationIsRunning {first.AnimationIsRunning("TranslateToAsync")}; task {(task.IsCompleted ? task.Result.ToString() : "pending")}; cells created {cells.Count}");
            first.AbortAnimation("TranslateToAsync");
            Check(cells.Count > 0, "the template ran (positive control)");
        }
        finally
        {
            AnimDump("C10 scrolling and cells", log);
        }
    }

    /// <summary>C13: a theme switch over 300 themed labels during a 600 ms tween.</summary>
    private static async Task AnimThemeMidTween(FixtureContext c, string variant)
    {
        var app = Application.Current!;
        var original = app.UserAppTheme;
        var log = new List<string>();
        try
        {
            AnimMappers.Hook();
            var red = Color.FromArgb("#FF0000");
            var blue = Color.FromArgb("#0000FF");
            c.Show(VStack(
                Label("subject").BackgroundColor(MColors.CornflowerBlue).Size(120, 40).AutomationId("anim-subject"),
                Grid(string.Join(",", Enumerable.Repeat("*", 20)), string.Join(",", Enumerable.Repeat("*", 15)),
                    [.. Enumerable.Range(0, 300).Select(i => Label($"{i}").FontSize(8).TextColor(AppThemeValue.Of(red, blue)).Grid(i / 15, i % 15).AutomationId(i == 0 ? "themed-0" : $"t{i}"))])), AnimRegistry(variant));
            var subject = await Loaded<IView>(c, "anim-subject");
            var themed = await Loaded<IView>(c, "themed-0");
            await c.Settle(500);
            var any = false;
            for (var round = 0; round < 2; round++)
            {
                var target = app.RequestedTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
                var expected = Rgba.Of(target == AppTheme.Dark ? blue : red);
                ProtoDriver.WriteRaw(subject, AnimChannel.Opacity, 1);
                await c.Settle(150);
                using var probe = AnimProbe(c, subject);
                var driver = new ProtoDriver { Seq = () => probe.Seq };
                var foreign = 0;
                AnimMappers.Mapped = (v, k) => { if (ReferenceEquals(v, subject) && k == "Opacity") foreign++; };
                double switchAt = 0;
                var colorFrame = -1;
                using var s = new AnimSampler(() => [AnimPlatform.Read(subject, AnimChannel.Opacity), LookPlatform.TextColor(themed) is { } col && col.Distance(expected) < 0.05 ? 1 : 0], () => probe.Seq);
                await Task.Delay(150);
                var start = AnimClock.Ms;
                driver.Start(subject, AnimChannel.Opacity, 1, 0, 600);
                await Task.Delay(300);
                foreign = 0;
                var writesBefore = driver.Attempted;
                switchAt = AnimClock.Ms;
                var clock = Stopwatch.StartNew();
                app.UserAppTheme = target;
                var switchMs = clock.Elapsed.TotalMilliseconds;
                var mappedDuringSwitch = foreign;
                var driverWritesDuringSwitch = driver.Attempted - writesBefore;
                await Task.Delay(600);
                var frames = s.Frames.Where(f => f.WallMs >= switchAt).ToList();
                colorFrame = frames.FindIndex(f => f.Values[1] == 1);
                var before = s.Frames.LastOrDefault(f => f.WallMs < switchAt);
                var after = frames.FirstOrDefault();
                var jumpMs = before == default || after == default ? double.NaN : (before.Values[0] - after.Values[0]) * 600 - (after.WallMs - before.WallMs);
                any |= frames.Count > 0;
                log.Add($"→ {target}: the switch took {switchMs:0.0} ms; opacity mappings of the subject during the switch {mappedDuringSwitch} (the driver's own writes in it {driverWritesDuringSwitch}); " +
                    $"frame gap over the switch {(after == default || before == default ? double.NaN : after.WallMs - before.WallMs):0.0} ms, progress jump beyond the gap {jumpMs:0.0} ms; first frame with the new color: {colorFrame} (0 = the first frame after the switch); end {AnimPlatform.Read(subject, AnimChannel.Opacity):0.00}");
                AnimMappers.Mapped = null;
            }
            Check(any, "the sampler ran across the switch (positive control)");
        }
        finally
        {
            AnimMappers.Mapped = null;
            app.UserAppTheme = original;
            AnimDump($"C13 theme switch mid-tween [{variant}]", log);
        }
    }

    /// <summary>The layout position of a view (its arranged frame, untransformed) in window coordinates.</summary>
    private static (double X, double Y)? AnimLayoutCenter(IView view)
    {
        var frame = view.Frame;
        if (view.Parent is not IView parent) return null;
        var p = Platform.WindowFrame(parent);
#if IOS || MACCATALYST
        // The parent's own transform aside, its window frame is where its bounds start.
        return (p.X + frame.X + frame.Width / 2, p.Y + frame.Y + frame.Height / 2);
#else
        return (p.X + frame.X + frame.Width / 2, p.Y + frame.Y + frame.Height / 2);
#endif
    }

    private static string AnimAccessibilityFrame(IView view)
    {
#if IOS || MACCATALYST
        if (AnimPlatform.Native(view) is not UIKit.UIView native) return "-";
        var f = native.AccessibilityFrame;
        var w = native.ConvertRectToView(native.Bounds, null);
        return $"accessibility {f.X:0},{f.Y:0} {f.Width:0}x{f.Height:0} vs presented (window) {w.X:0},{w.Y:0} {w.Width:0}x{w.Height:0}";
#elif ANDROID
        if (AnimPlatform.Native(view) is not Android.Views.View native) return "-";
        var info = native.CreateAccessibilityNodeInfo();
        var r = new Android.Graphics.Rect();
        info?.GetBoundsInScreen(r);
        var vis = new Android.Graphics.Rect();
        native.GetGlobalVisibleRect(vis);
        var d = native.Context?.Resources?.DisplayMetrics?.Density ?? 1;
        return $"accessibility {r.Left / d:0},{r.Top / d:0} {r.Width() / d:0}x{r.Height() / d:0} vs visible {vis.Left / d:0},{vis.Top / d:0} {vis.Width() / d:0}x{vis.Height() / d:0}";
#else
        return "-";
#endif
    }

    /// <summary>C16: translated, scaled and rotated interactive children: taps at the presented and layout positions, accessibility frames, transformed and clipped parents, a bridged direct child, and an arrange mid-tween.</summary>
    private static async Task AnimGeometry(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var clicks = new Dictionary<string, int>();
        var sibling = 20.0;
        Element B(string id, Func<ButtonElement, ButtonElement> f)
        {
            clicks.TryAdd(id, 0);
            return f(Button(id, () => clicks[id]++).AutomationId(id).Size(80, 40));
        }
        Element Tree() => VStack(10,
            HStack(10, B("T", b => b.Translation(60, 0)), B("S", b => b.Scale(0.5)), B("R", b => b.Rotation(45))),
            VStack(B("P", b => b)).Translation(0, 30),
            Grid("60", "200", B("C", b => b.Translation(150, 0))).Size(200, 60).Clip(new RectangleGeometry(new Rect(0, 0, 200, 60))).BackgroundColor(MColors.LightGray),
            FlexLayout(B("F", b => b.Translation(40, 0))).Height(50),
            VStack(Label("sibling").Height(sibling).BackgroundColor(MColors.LightYellow), B("M", b => b))).Padding(20);
        try
        {
            c.Show(Tree(), AnimRegistry(variant));
            await Loaded<IView>(c, "M");
            await c.Settle(500);
            var named = clicks.Keys.ToDictionary(k => k, k => c.ById<IView>(k));
            var ok = false;
            foreach (var id in new[] { "T", "S", "R", "P", "C", "F" })
            {
                var v = named[id];
                var presented = await AnimTap(c, v, named, clicks);
                var layoutCenter = AnimLayoutCenter(v);
                var atLayout = layoutCenter is { } lc ? await AnimTap(c, v, named, clicks, lc) : "-";
                ok |= presented == id;
                log.Add($"{id} ({v.GetType().Name}, parent {v.Parent?.GetType().Name}): tap at the presented centre → {presented}; at the layout centre {layoutCenter} → {atLayout}; {AnimAccessibilityFrame(v)}");
            }
            // An arrange mid-tween: the sibling grows at 50% of a translation tween of M.
            var m = named["M"];
            using var probe = AnimProbe(c, m);
            var driver = new ProtoDriver { Seq = () => probe.Seq };
            using var s = new AnimSampler(() => [AnimPlatform.Read(m, AnimChannel.TranslationX), Platform.WindowFrame(m).Y], () => probe.Seq);
            driver.Start(m, AnimChannel.TranslationX, 0, 100, 1000);
            await Task.Delay(500);
            var at = AnimClock.Ms;
            sibling = 60;
            c.Render(Tree());
            await Task.Delay(700);
            var around = s.Frames.Where(f => f.WallMs > at - 50 && f.WallMs < at + 150).Select(f => $"{f.Values[0]:0.#}/y{f.Values[1]:0}");
            log.Add($"arrange mid-tween (sibling 20→60 at 500 ms): presented translation/y per frame around it: {string.Join(" ", around)}; end {AnimPlatform.Read(m, AnimChannel.TranslationX):0.#}");
            Check(ok, "a tap at a transformed button's presented centre reached it at least once (positive control)");
        }
        finally
        {
            AnimDump($"C16 geometry [{variant}]", log);
        }
    }
}
