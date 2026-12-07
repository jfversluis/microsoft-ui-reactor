using System.Diagnostics;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CButton = Microsoft.Maui.Controls.Button;
using CEditor = Microsoft.Maui.Controls.Editor;
using CEntry = Microsoft.Maui.Controls.Entry;
using CGrid = Microsoft.Maui.Controls.Grid;
using CLabel = Microsoft.Maui.Controls.Label;
using CSwitch = Microsoft.Maui.Controls.Switch;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 906 §7 (4e-2): characterizations before the 4e-2 design, rows I13–I17. On demand, with
// REACTOR_DEVICE_TEST_FILTER=Characterize_Desk_I13 (and so on). They log what they measure and assert only that each
// instrument works (a positive control). Prototypes are labelled; none is Reactor's product code.
//   I13 Apple's focus system and Tab (iPad with a hardware keyboard, Mac Catalyst): R7 / §7.1, §7.6 questions 4 and 5.
//   I14 Android's focus order: RTL, backward order, departure from an excluded view (R8 / §7.2, question 4).
//   I14b Android: a second predecessor while every view has a next (the hang's other shape; run alone).
//   I15 The menu bar's lifecycles, effective enabling, retired commands and rebuild cost (R9 / §7.3, questions 1 and 2).
//   I16 Apple context menus: Reactor's own interaction, MAUI's reserved titles, arbitration, exits (R10 / §7.4).
//   I17 Android context menus: a PopupMenu on long click (§7.6 question 3).
public static partial class Fixtures
{
    private static IEnumerable<Fixture> MenusCharacterizationFixtures() =>
    [
        new("Characterize_Desk_I13_AppleFocus", DeskAppleFocus, 600, OnDemand: true),
        new("Characterize_Desk_I14_AndroidFocus", DeskAndroidFocus, 420, OnDemand: true),
        new("Characterize_Desk_I14b_AndroidSecondPredecessor", DeskAndroidSecondPredecessor, 180, OnDemand: true),
        new("Characterize_Desk_I15_MenuBarLifecycle", DeskMenuBarLifecycle, 600, OnDemand: true),
        new("Characterize_Desk_I16_AppleContextMenu", DeskAppleContextMenu, 600, OnDemand: true),
        new("Characterize_Desk_I17_AndroidContextMenu", DeskAndroidContextMenu, 300, OnDemand: true),
    ];

    // ── I13: Apple's focus system ──────────────────────────────────────────

#if IOS || MACCATALYST
    /// <summary>
    /// A prototype focus environment of Reactor's own (labelled): a plain UIView holding text fields, a button and a text
    /// view, which logs UIKit's focus updates and, when <see cref="Order"/> is set, redirects a Tab or ⇧Tab to the next
    /// or previous view of that order (excluded views are those not in it) by refusing UIKit's update and requesting its
    /// own. It answers: does UIKit ask an ancestor environment about a Tab, with a heading, and can it be redirected?
    /// </summary>
    private sealed class FocusProbeView(List<string> log) : UIKit.UIView
    {
        public List<UIKit.UIView>? Order;
        public string Mode = "log";
        public Func<UIKit.UIView, string> Name = _ => "?";
        private UIKit.UIView? _pending;

        public override UIKit.IUIFocusEnvironment[] PreferredFocusEnvironments =>
            _pending is { } p ? [p] : base.PreferredFocusEnvironments;

        private string Of(UIKit.IUIFocusItem? item) => item switch
        {
            null => "null",
            UIKit.UIView v => Name(v),
            _ => item.GetType().Name,
        };

        public override bool ShouldUpdateFocus(UIKit.UIFocusUpdateContext context)
        {
            var heading = OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15) ? context.FocusHeading.ToString() : "?";
            log.Add($"    should {Of(context.PreviouslyFocusedItem)} → {Of(context.NextFocusedItem)} heading {heading}");
            if (Order is not { Count: > 0 } order || Mode == "log") return true;
            var next = (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15)) && context.FocusHeading.HasFlag(UIKit.UIFocusHeading.Previous) ? -1
                : (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15)) && context.FocusHeading.HasFlag(UIKit.UIFocusHeading.Next) ? 1 : 0;
            if (next == 0) return true;
            var from = order.FindIndex(v => ReferenceEquals(v, context.PreviouslyFocusedItem as UIKit.UIView));
            var target = order[((from < 0 ? (next > 0 ? -1 : 0) : from) + next + order.Count) % order.Count];
            if (ReferenceEquals(target, context.NextFocusedItem as UIKit.UIView)) return true;
            log.Add($"    redirect to {Name(target)} ({Mode})");
            UIKit.UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
            {
                if (Mode == "redirect:request" && UIKit.UIFocusSystem.Create(this) is { } system) system.RequestFocusUpdate(target);
                else if (Mode == "redirect:preferred")
                {
                    _pending = target;
                    SetNeedsFocusUpdate();
                    UpdateFocusIfNeeded();
                    _pending = null;
                    if (!target.IsFirstResponder && target.CanBecomeFirstResponder) target.BecomeFirstResponder();
                }
                else target.BecomeFirstResponder();
            });
            return false;
        }

        public override void DidUpdateFocus(UIKit.UIFocusUpdateContext context, UIKit.UIFocusAnimationCoordinator coordinator) =>
            log.Add($"    did {Of(context.PreviouslyFocusedItem)} → {Of(context.NextFocusedItem)}");
    }

    private static string AppleFocused(Window window, IEnumerable<(string Name, UIKit.UIView View)> views)
    {
        string responder = "none", focus = "none";
        foreach (var (name, view) in views)
            if (view.IsFirstResponder || view.Subviews.Any(s => s.IsFirstResponder)) responder = name;
        if (window.Handler?.PlatformView is UIKit.UIWindow w && UIKit.UIFocusSystem.Create(w) is { } fs)
        {
            focus = fs.FocusedItem is null ? "nothing" : fs.FocusedItem.GetType().Name;
            foreach (var (name, view) in views)
                if (fs.FocusedItem is UIKit.UIView f && (ReferenceEquals(f, view) || f.IsDescendantOfView(view))) focus = name;
        }
        else focus = "no focus system";
        return responder == focus ? responder : $"{responder} (focus: {focus})";
    }
#endif

    /// <summary>
    /// I13: what Tab and ⇧Tab do on the iPad (a hardware keyboard through XCUITest) and Mac Catalyst (injected keys), on a
    /// MAUI page (entries in a 2×2 grid, a button, a switch, an editor, an entry deep in a scroll view), under RTL; whether
    /// UIKit's focus system is present and what it reports; whether focus groups, priorities or a focus guide change the
    /// order; whether an ancestor focus environment is asked about a Tab (with a heading) and can redirect it (prototype);
    /// and a page with no focus destination. Run once with Full Keyboard Access off and once on (the iPad: simctl's
    /// accessibility default; the Mac: the app's AppleKeyboardUIMode), the run's tag naming which.
    /// </summary>
    private static async Task DeskAppleFocus(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
#if IOS || MACCATALYST
            if (DeviceInfo.Platform != DevicePlatform.MacCatalyst && !(DesktopPlatform.IsPad && DesktopPlatform.HostIos))
                throw new SkipException("no hardware keyboard driver (the iPad with the host driver, Mac Catalyst)");
            var mac = DeviceInfo.Platform == DevicePlatform.MacCatalyst;
            log.Add($"platform {DeviceInfo.Platform} {DeviceInfo.VersionString}; AppleKeyboardUIMode {Foundation.NSUserDefaults.StandardUserDefaults.IntForKey("AppleKeyboardUIMode")}; "
                + $"FullKeyboardAccess default {Foundation.NSUserDefaults.StandardUserDefaults.BoolForKey("FullKeyboardAccessEnabled")}");
            async Task<string> Key(bool shift)
            {
                if (mac) return DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('\t'), "\t", shift ? DesktopPlatform.ShiftFlag : 0) ? "mac" : "failed";
                return DesktopPlatform.HostKey("TAB", shift ? 1 << 1 : 0) ? "host" : "none";
            }
            async Task Run(string name, IList<(string Name, UIKit.UIView View)> views, UIKit.UIView first, int tabs, int shiftTabs, Func<string>? extra = null)
            {
                first.BecomeFirstResponder();
                await c.Settle(500);
                var seq = new List<string> { "start " + AppleFocused(c.Window, views) };
                for (var i = 0; i < tabs + shiftTabs; i++)
                {
                    var how = await Key(shift: i >= tabs);
                    if (how is "none" or "failed") { seq.Add("no driver"); break; }
                    await c.Settle(mac ? 300 : 900);
                    seq.Add($"{(i >= tabs ? "⇧Tab" : "Tab")}→{AppleFocused(c.Window, views)}{extra?.Invoke()}");
                }
                log.Add($"{name}: {string.Join(", ", seq)}");
            }

            // 1. A MAUI page: the baseline order and the focus system. Each section below mounts a fresh page (a direction
            // set back to inherit leaves Apple's descendants mirrored, spec 905 A1).
            CEntry E(string id) => new() { Text = id, AutomationId = id, WidthRequest = 140 };
            UIKit.UIView N(IView v) => (UIKit.UIView)A11yPlatform.Native(v)!;
            async Task<(List<(string, UIKit.UIView)> Views, CEntry E1, VerticalStackLayout Stack, ScrollView Scroll)> MauiPage(bool rtl)
            {
                var grid = new CGrid { RowDefinitions = { new(), new() }, ColumnDefinitions = { new(), new() }, ColumnSpacing = 10, RowSpacing = 10 };
                var ce1 = E("e1"); var ce2 = E("e2"); var ce3 = E("e3"); var ce4 = E("e4");
                grid.Add(ce1, 0, 0); grid.Add(ce2, 1, 0); grid.Add(ce3, 0, 1); grid.Add(ce4, 1, 1);
                var cb = new CButton { Text = "button", AutomationId = "b" };
                var cs = new CSwitch { AutomationId = "s" };
                var ced = new CEditor { Text = "editor", AutomationId = "ed", HeightRequest = 50 };
                var deep = E("deep");
                var scroll = new ScrollView { HeightRequest = 80, Content = new VerticalStackLayout { Children = { new BoxView { HeightRequest = 400 }, deep } } };
                var stack = new VerticalStackLayout { Padding = 20, Spacing = 10, FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, Children = { grid, cb, cs, scroll, ced } };
                c.ShowNative(stack);
                await Loaded<IView>(c, "ed");
                await c.Settle(700);
                return ([("e1", N(ce1)), ("e2", N(ce2)), ("e3", N(ce3)), ("e4", N(ce4)), ("b", N(cb)), ("s", N(cs)), ("deep", N(deep)), ("ed", N(ced))], ce1, stack, scroll);
            }
            var (views, e1, _, scroll) = await MauiPage(rtl: false);
            var window = (UIKit.UIWindow)c.Window.Handler!.PlatformView!;
            log.Add($"focus system for the window: {(UIKit.UIFocusSystem.Create(window) is null ? "none" : "present")}; canBecomeFocused: "
                + string.Join(", ", views.Select(v => $"{v.Item1} {v.Item2.CanBecomeFocused}")));
            // A warm-up Tab nobody compares (the iPad's first key can be lost).
            N(e1).BecomeFirstResponder();
            await c.Settle(400);
            await Key(false);
            await c.Settle(900);
            await Run("MAUI page, Tab ×9, ⇧Tab ×3", views, N(e1), 9, 3, () => $" [scroll {scroll.ScrollY:0}]");

            // 2. Focus groups (iOS 15): one group per entry, named in reverse order; then one group with priorities.
            if (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15))
            {
                (views, e1, _, _) = await MauiPage(rtl: false);
                string[] names = ["reactor.g4", "reactor.g3", "reactor.g2", "reactor.g1"];
                for (var i = 0; i < 4; i++) views[i].Item2.FocusGroupIdentifier = names[i];
                await Run("prototype: each entry its own group, named in reverse order, Tab ×5", views, N(e1), 5, 0);
                (views, e1, _, _) = await MauiPage(rtl: false);
                foreach (var (_, v) in views.Take(4)) v.FocusGroupIdentifier = "reactor.one";
                views[3].Item2.FocusGroupPriority = unchecked((nint)UIKit.UIFocusGroupPriority.CurrentlyFocused);
                views[2].Item2.FocusGroupPriority = unchecked((nint)UIKit.UIFocusGroupPriority.Prioritized);
                await Run("prototype: the entries one group, e4 then e3 prioritized, Tab ×5 from e1", views, N(e1), 5, 0);
            }

            // 3. A focus guide over e2 preferring e4.
            (views, e1, var guideStack, _) = await MauiPage(rtl: false);
            var host = (UIKit.UIView)A11yPlatform.Native(guideStack)!;
            var guide = new UIKit.UIFocusGuide();
            host.AddLayoutGuide(guide);
            var e2Frame = views[1].Item2.ConvertRectToView(views[1].Item2.Bounds, host);
            guide.LeftAnchor.ConstraintEqualTo(host.LeftAnchor, e2Frame.X).Active = true;
            guide.TopAnchor.ConstraintEqualTo(host.TopAnchor, e2Frame.Y).Active = true;
            guide.WidthAnchor.ConstraintEqualTo(e2Frame.Width).Active = true;
            guide.HeightAnchor.ConstraintEqualTo(e2Frame.Height).Active = true;
            guide.PreferredFocusEnvironments = [views[3].Item2];
            await c.Settle(300);
            await Run("prototype: a focus guide over e2 preferring e4, Tab ×3", views, N(e1), 3, 0);
            host.RemoveLayoutGuide(guide);

            // 4. The platform's own order under RTL, on a fresh RTL page.
            (views, e1, _, _) = await MauiPage(rtl: true);
            log.Add("RTL page frames: " + string.Join(", ", views.Take(4).Select(v => $"{v.Item1} {v.Item2.ConvertRectToView(v.Item2.Bounds, null).X:0},{v.Item2.ConvertRectToView(v.Item2.Bounds, null).Y:0}")));
            await Run("an RTL page, Tab ×5, ⇧Tab ×2", views, N(e1), 5, 2);

            // 5. A focus environment of our own (prototype) around plain UIKit fields, the fields one level further down (the
            // environment is an ancestor, not the parent): asked? with a heading? redirectable, repeatedly, both ways?
            var probeLog = new List<string>();
            var probe = new FocusProbeView(probeLog) { Frame = new CoreGraphics.CGRect(20, 20, 330, 220), BackgroundColor = UIKit.UIColor.SystemGray6 };
            var inner = new UIKit.UIView { Frame = new CoreGraphics.CGRect(0, 0, 330, 220) };
            probe.AddSubview(inner);
            UIKit.UITextField F(string t, double x, double y) => new() { Text = t, Frame = new CoreGraphics.CGRect(x, y, 140, 34), BorderStyle = UIKit.UITextBorderStyle.RoundedRect };
            var t1 = F("t1", 0, 0); var t2 = F("t2", 160, 0); var t3 = F("t3", 0, 44); var t4 = F("t4", 160, 44);
            var tb = new UIKit.UIButton(UIKit.UIButtonType.System) { Frame = new CoreGraphics.CGRect(0, 88, 140, 34) };
            tb.SetTitle("tb", UIKit.UIControlState.Normal);
            var tv = new UIKit.UITextView { Text = "tv", Frame = new CoreGraphics.CGRect(160, 88, 140, 60) };
            foreach (var v in new UIKit.UIView[] { t1, t2, t3, t4, tb, tv }) inner.AddSubview(v);
            var pv = new List<(string, UIKit.UIView)> { ("t1", t1), ("t2", t2), ("t3", t3), ("t4", t4), ("tb", tb), ("tv", tv) };
            probe.Name = v => pv.FirstOrDefault(p => ReferenceEquals(p.Item2, v)).Item1 ?? v.GetType().Name;
            c.ShowNative(new ContentView { AutomationId = "probehost", HeightRequest = 260 });
            await Loaded<IView>(c, "probehost");
            await c.Settle(400);
            var probeHost = (UIKit.UIView)A11yPlatform.Native(c.ById<IView>("probehost"))!;
            probeHost.AddSubview(probe);
            await c.Settle(400);
            string Drain() { var s = probeLog.Count == 0 ? "" : $" {{{string.Join("; ", probeLog.Select(l => l.Trim()))}}}"; probeLog.Clear(); return s; }
            log.Add($"the own environment's fields: canBecomeFocused t1 {t1.CanBecomeFocused}, tb {tb.CanBecomeFocused}, tv {tv.CanBecomeFocused}");
            await Run("prototype: own environment (an ancestor), logging only, Tab ×6, ⇧Tab ×2", pv, t1, 6, 2, Drain);
            probe.Order = [t4, t3, t1];
            foreach (var mode in new[] { "redirect:responder", "redirect:preferred", "redirect:request" })
            {
                probe.Mode = mode;
                await Run($"prototype: own environment, order t4 t3 t1 (t2, tb, tv excluded), {mode}, Tab ×4, ⇧Tab ×3", pv, t1, 4, 3, Drain);
            }
            probe.Order = [t4, tb, t1];
            probe.Mode = "redirect:preferred";
            await Run("prototype: own environment, order t4 tb t1 (a button in the order), redirect:preferred, Tab ×4", pv, t1, 4, 0, Drain);
            probe.Order = [t4, t3, t1];
            probe.Mode = "redirect:responder";
            await Run("prototype: own environment, from t2 (excluded, focused by code), Tab ×1 and ⇧Tab ×1", pv, t2, 1, 0, Drain);
            await Run("prototype: the same, ⇧Tab from t2", pv, t2, 0, 1, Drain);
            await Run("prototype: own environment, starting in the text view (excluded), Tab ×2", pv, tv, 2, 0, () => $" [tv tabs {tv.Text.Count(ch => ch == '\t')}]{Drain()}");
            probe.RemoveFromSuperview();

            // 5. A page with no focus destination.
            c.ShowNative(new VerticalStackLayout { Padding = 20, Children = { new CLabel { Text = "nothing to focus", AutomationId = "nf" } } });
            await Loaded<IView>(c, "nf");
            await c.Settle(400);
            var none = new List<(string, UIKit.UIView)>();
            var errors = c.UnhandledErrors.Count;
            await Run("a page with no focus destination, Tab ×2", none, window, 2, 0);
            log.Add($"  errors raised meanwhile: {c.UnhandledErrors.Count - errors}");
            Check(log.Any(l => l.Contains("Tab→e2", StringComparison.Ordinal) || l.Contains("Tab→e3", StringComparison.Ordinal)), "a Tab moved focus between the entries (positive control)");
#else
            throw new SkipException("Apple's focus system only (I14 is Android's)");
#endif
        }
        finally
        {
            A11yDump("I13 Apple focus", log);
        }
    }

    // ── I14: Android's focus order ─────────────────────────────────────────

    /// <summary>
    /// I14: Android's own order under RTL; whether ⇧Tab follows forward next-focus ids backwards when they aren't the reading
    /// order; what a Tab and a ⇧Tab do from a view left out of the chain and focused by a touch, and whether a key listener on
    /// that view (prototype) can send it to its neighbours in the order; Tab in a multi-line editor.
    /// </summary>
    private static async Task DeskAndroidFocus(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
#if ANDROID
            var (e1, e2, e3, e4, ed, all, natives) = await AndroidFocusPage(c, rtl: false);
            async Task Run(string name, IView from, int tabs, int shiftTabs, bool touch = false)
            {
                if (touch) { DesktopPlatform.HostTap(from, DesktopPlatform.Frame(from).Center); await c.Settle(1200); }
                else { from.Focus(); await c.Settle(500); }
                var seq = new List<string> { "start " + DesktopPlatform.Focused(c.Window, all) };
                for (var i = 0; i < tabs + shiftTabs; i++)
                {
                    var shift = i >= tabs;
                    if (!DesktopPlatform.HostKey("TAB", 0, shift ? [59, 61] : [61])) { seq.Add("no driver"); break; }
                    await c.Settle(900);
                    seq.Add($"{(shift ? "⇧Tab" : "Tab")}→{DesktopPlatform.Focused(c.Window, all)}");
                }
                log.Add($"{name}: {string.Join(", ", seq)}");
            }
            await Run("baseline, Tab ×6, ⇧Tab ×2", e1, 6, 2);
            await Run("Tab ×3 in the editor", ed, 3, 0);
            var ids = natives.Select(n => n.Id).ToArray();
            void Chain(params int[] order)
            {
                foreach (var n in natives) n.NextFocusForwardId = Android.Views.View.NoId;
                for (var i = 0; i < order.Length; i++) natives[order[i]].NextFocusForwardId = ids[order[(i + 1) % order.Length]];
            }
            Chain(0, 2, 1, 3); // e1 → e3 → e2 → e4 → e1: not the reading order
            await Run("prototype: next ids e1→e3→e2→e4→e1, Tab ×4", e1, 4, 0);
            await Run("prototype: the same, ⇧Tab ×4 from e4", e4, 0, 4);
            Chain(0, 1, 3); // e3 left out (no next, nobody's next)
            await Run("prototype: e1→e2→e4→e1, e3 out, Tab and ⇧Tab from e3 focused by a touch", e3, 1, 0, touch: true);
            await Run("prototype: the same, ⇧Tab from e3 focused by a touch", e3, 0, 1, touch: true);
            // Prototype: a key listener on the excluded view sends Tab and ⇧Tab to its neighbours in the order.
            var keyLog = new List<string>();
            void OnKey(object? sender, Android.Views.View.KeyEventArgs e)
            {
                if (e.KeyCode != Android.Views.Keycode.Tab || e.Event?.Action != Android.Views.KeyEventActions.Down) { e.Handled = false; return; }
                var back = e.Event.IsShiftPressed;
                keyLog.Add(back ? "⇧Tab" : "Tab");
                (back ? natives[1] : natives[3]).RequestFocus();
                e.Handled = true;
            }
            natives[2].KeyPress += OnKey;
            await Run("prototype: e3 with a key listener (Tab → e4, ⇧Tab → e2), Tab from e3 by a touch", e3, 1, 0, touch: true);
            await Run("prototype: the same, ⇧Tab", e3, 0, 1, touch: true);
            await Run("prototype: the listener on e3, Tab ×3 from e1 (e3 never focused)", e1, 3, 0);
            log.Add($"  the listener saw [{string.Join(", ", keyLog)}]");
            natives[2].KeyPress -= OnKey;
            Chain();
            foreach (var n in natives) n.NextFocusForwardId = Android.Views.View.NoId;

            // RTL: the platform's own order under a right-to-left page.
            (e1, _, _, _, _, all, _) = await AndroidFocusPage(c, rtl: true);
            await Run("RTL page, Tab ×6", e1, 6, 0);
            Check(log.Any(l => l.Contains("Tab→e2", StringComparison.Ordinal)), "a Tab moved focus between the entries (positive control)");
#else
            throw new SkipException("Android's focus order only (I13 is Apple's)");
#endif
        }
        finally
        {
            A11yDump("I14 Android focus", log);
        }
    }

#if ANDROID
    private static async Task<(IView, IView, IView, IView, IView, (string, IView)[], Android.Views.View[])> AndroidFocusPage(FixtureContext c, bool rtl)
    {
        CEntry E(string id) => new() { Text = id, AutomationId = id, WidthRequest = 140 };
        var grid = new CGrid { RowDefinitions = { new(), new() }, ColumnDefinitions = { new(), new() }, ColumnSpacing = 10, RowSpacing = 10 };
        var e1 = E("e1"); var e2 = E("e2"); var e3 = E("e3"); var e4 = E("e4");
        grid.Add(e1, 0, 0); grid.Add(e2, 1, 0); grid.Add(e3, 0, 1); grid.Add(e4, 1, 1);
        var b = new CButton { Text = "button", AutomationId = "b" };
        var ed = new CEditor { Text = "editor", AutomationId = "ed", HeightRequest = 60 };
        c.ShowNative(new VerticalStackLayout { Padding = 20, Spacing = 12, FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, Children = { grid, b, ed } });
        await Loaded<IView>(c, "ed");
        await c.Settle(600);
        var natives = new IView[] { e1, e2, e3, e4 }.Select(v => (Android.Views.View)A11yPlatform.Native(v)!).ToArray();
        foreach (var n in natives) if (n.Id == Android.Views.View.NoId) n.Id = Android.Views.View.GenerateViewId();
        return (e1, e2, e3, e4, ed, [("e1", e1), ("e2", e2), ("e3", e3), ("e4", e4), ("b", b), ("ed", ed)], natives);
    }
#endif

    /// <summary>
    /// I14b: whether a second predecessor alone hangs Android's focus search when every view in the chain has a next (the
    /// measured ANR combined a second predecessor with a focused view that had none). Run alone: a hang stalls the run, which
    /// is the measurement (each step is printed before its key).
    /// </summary>
    private static async Task DeskAndroidSecondPredecessor(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
#if ANDROID
            var (e1, _, e3, e4, _, all, natives) = await AndroidFocusPage(c, rtl: false);
            var ids = natives.Select(n => n.Id).ToArray();
            // e1 → e2, e3 → e2 (e2's second predecessor), e2 → e4, e4 → e1; every view has a next.
            natives[0].NextFocusForwardId = ids[1];
            natives[2].NextFocusForwardId = ids[1];
            natives[1].NextFocusForwardId = ids[3];
            natives[3].NextFocusForwardId = ids[0];
            foreach (var (name, from, shift) in new (string, IView, bool)[] { ("Tab from e3", e3, false), ("Tab from e1", e1, false), ("⇧Tab from e4", e4, true), ("⇧Tab from e1", e1, true) })
            {
                from.Focus();
                await c.Settle(500);
                Note($"I14b: about to press {name}");
                DesktopPlatform.HostKey("TAB", 0, shift ? [59, 61] : [61]);
                await c.Settle(1500);
                log.Add($"{name} → {DesktopPlatform.Focused(c.Window, all)}");
            }
            Check(log.Count == 4, "every key returned (no hang)");
#else
            throw new SkipException("Android only");
#endif
        }
        finally
        {
            A11yDump("I14b Android second predecessor", log);
        }
    }

    // ── I15: the menu bar's lifecycles ─────────────────────────────────────

    /// <summary>
    /// I15: the menu bar across MAUI's and UIKit's rebuilds: repeated rebuilds with an unchanged menu, the same with fresh
    /// objects; a NavigationPage push and pop and a Shell tab switch with different menus; a second window (Mac); a rebuild
    /// requested while the app is inactive, then its activation (Mac); effective enabling through a disabled submenu and a
    /// disabled top-level menu (accelerators typed); a retired command executed after a rebuild (MAUI's static index); and
    /// the rebuild's cost and coalescing for a large nested menu.
    /// </summary>
    private static async Task DeskMenuBarLifecycle(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
#if IOS || MACCATALYST
            var mac = DeviceInfo.Platform == DevicePlatform.MacCatalyst;
            if (!mac && !(DesktopPlatform.IsPad && DesktopPlatform.HostIos)) throw new SkipException("a menu bar exists on Mac Catalyst and the iPad only");
            MenuFlyoutItem Item(string text, KeyboardAcceleratorModifiers mods = KeyboardAcceleratorModifiers.None, string? key = null, bool enabled = true)
            {
                var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
                if (key is not null) item.KeyboardAccelerators.Add(new KeyboardAccelerator { Modifiers = mods, Key = key });
                item.Clicked += (_, _) => events.Add($"Clicked {item.Text}");
                return item;
            }
            MenuBarItem Top(string title, params IMenuElement[] items)
            {
                var top = new MenuBarItem { Text = title };
                foreach (var i in items) top.Add(i);
                return top;
            }
            ContentPage PageWith(string id, params MenuBarItem[] menus)
            {
                var p = new ContentPage { Title = id, Content = new VerticalStackLayout { Padding = 20, Children = { new CLabel { Text = id, AutomationId = id } } } };
                foreach (var m in menus) p.MenuBarItems.Add(m);
                return p;
            }
            string Menus()
            {
                var built = DesktopPlatform.LastBuiltMenu;
                if (mac)
                {
                    var main = DesktopPlatform.MacMainMenu();
                    return $"built #{DesktopPlatform.BuildMenuCount} [{DesktopPlatform.LastBuildPath}]; AppKit: {string.Join(" | ", main.Where(l => l.Contains("Reactor") || l.Contains("Second") || l.Contains("Shell")).Select(l => l.Length > 140 ? l[..140] : l))}";
                }
                return $"built #{DesktopPlatform.BuildMenuCount}: {(built.Length > 300 ? built[..300] : built)}";
            }
            async Task Key(string name, char key, nuint macFlags, int iosFlags)
            {
                events.Clear();
                var ok = mac ? DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode(key), key.ToString(), macFlags) : DesktopPlatform.HostKey(key.ToString(), iosFlags);
                await DeskQuiet(events, 600, 3000);
                log.Add($"  {name}: {(ok ? "" : "no driver; ")}→ [{string.Join(", ", events)}]; {Menus()}");
            }
            async Task Perform(string menu, string item)
            {
                if (!mac) return;
                events.Clear();
                var how = DesktopPlatform.MacPerformMenuItem(menu, item);
                await DeskQuiet(events, 500, 2500);
                log.Add($"  perform {menu} > {item}: {how} → [{string.Join(", ", events)}]");
            }
            async Task Rebuild(string why)
            {
                var before = DesktopPlatform.BuildMenuCount;
                UIKit.UIMenuSystem.MainSystem.SetNeedsRebuild();
                await c.Settle(mac ? 1200 : 300);
                if (!mac) await Key("⌘K (asks the iPad for its menu)", 'k', 0, 1 << 4);
                log.Add($"{why}: BuildMenu +{DesktopPlatform.BuildMenuCount - before}; {Menus()}");
            }
            var restoreActive = mac ? DesktopPlatform.MacActivate() : () => { };
            await c.Settle(800);
            var scenes = UIKit.UIApplication.SharedApplication.ConnectedScenes.OfType<UIKit.UIWindowScene>().Select(s => s.TraitCollection.ActiveAppearance.ToString());
            log.Add($"scenes' appearance: {string.Join(",", scenes)}; {(mac ? DesktopPlatform.MacDescribe(c.Window) : "")}");
            DesktopPlatform.ForceMenuBarWindow = c.Window;

            // a/b. Repeated rebuilds: an unchanged menu, then fresh objects each time.
            var page = PageWith("mb1", Top("Reactor", Item("Reactor Alpha", KeyboardAcceleratorModifiers.Cmd, "K"), Item("Reactor Beta")));
            c.Pages.Set(page);
            await Loaded<IView>(c, "mb1");
            await c.Settle(1500);
            log.Add($"mounted: {Menus()}");
            await Key("⌘K", 'k', DesktopPlatform.CommandFlag, 1 << 4);
            for (var i = 1; i <= 3; i++) await Rebuild($"rebuild {i}, the same objects");
            await Key("⌘K after the unchanged rebuilds", 'k', DesktopPlatform.CommandFlag, 1 << 4);
            await Perform("Reactor", "Reactor Alpha");
            for (var i = 1; i <= 2; i++)
            {
                page.MenuBarItems.Clear();
                page.MenuBarItems.Add(Top("Reactor", Item($"Reactor Alpha {i}", KeyboardAcceleratorModifiers.Cmd, "K"), Item("Reactor Beta")));
                await c.Settle(1200);
                await Rebuild($"fresh objects {i}, then a rebuild");
            }
            await Key("⌘K after fresh objects", 'k', DesktopPlatform.CommandFlag, 1 << 4);
            await Perform("Reactor", "Reactor Alpha 2");

            // g. A retired command: MAUI's static index after a rebuild.
            var menusField = typeof(Microsoft.Maui.Handlers.MenuFlyoutItemHandler).GetField("menus", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            string Index() => menusField?.GetValue(null) is System.Collections.IDictionary d
                ? string.Join(", ", d.Keys.Cast<object>().OrderBy(k => k).Select(k => $"{k}:{(d[k] as MenuFlyoutItem)?.Text}")) : "unreadable";
            log.Add($"MAUI's command index now: {Index()}");
            var oldIndex = menusField?.GetValue(null) is System.Collections.IDictionary d0 ? d0.Keys.Cast<int>().DefaultIfEmpty(-1).Max() : -1;
            page.MenuBarItems.Clear();
            page.MenuBarItems.Add(Top("Reactor", Item("Replaced One"), Item("Replaced Two"), Item("Replaced Three")));
            await c.Settle(1200);
            await Rebuild("replaced by three new items");
            log.Add($"MAUI's command index after: {Index()}");
            if (oldIndex >= 0)
            {
                events.Clear();
                var stale = UIKit.UICommand.Create("stale", null, new ObjCRuntime.Selector("MenuItemSelected:"), new Foundation.NSString(oldIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                try { Microsoft.Maui.Platform.MenuExtensions.SendClicked(stale); }
                catch (Exception e) { events.Add($"threw {e.GetType().Name}"); }
                log.Add($"a retired command (index {oldIndex}) executed after the rebuild → [{string.Join(", ", events)}]");
            }

            // f. Effective enabling: a disabled submenu and a disabled top-level menu with enabled accelerated children.
            var sub = new MenuFlyoutSubItem { Text = "Reactor Sub", IsEnabled = false };
            sub.Add(Item("Reactor Deep", KeyboardAcceleratorModifiers.Cmd | KeyboardAcceleratorModifiers.Alt, "D"));
            page.MenuBarItems.Clear();
            page.MenuBarItems.Add(Top("Reactor", Item("Reactor Alpha", KeyboardAcceleratorModifiers.Cmd, "K"), sub));
            var innerSub = new MenuFlyoutSubItem { Text = "Reactor Inner" };
            innerSub.Add(Item("Reactor Deepest", KeyboardAcceleratorModifiers.Cmd, "I"));
            var offTop = Top("Reactor Off Top", Item("Reactor Under Off", KeyboardAcceleratorModifiers.Cmd, "J"), innerSub);
            offTop.IsEnabled = false;
            page.MenuBarItems.Add(offTop);
            await c.Settle(1200);
            await Rebuild("a disabled submenu and a disabled top-level menu");
            log.Add($"  the item under the disabled submenu: IsEnabled {((MenuFlyoutItem)sub[0]).IsEnabled}; under the disabled menu: {((MenuFlyoutItem)offTop[0]).IsEnabled}");
            await Key("⌘K (enabled, positive control)", 'k', DesktopPlatform.CommandFlag, 1 << 4);
            await Key("⌘J (enabled item in a disabled top-level menu)", 'j', DesktopPlatform.CommandFlag, 1 << 4);
            await Perform("Reactor Off Top", "Reactor Under Off");
            log.Add($"  two levels under the disabled menu (an enabled submenu's item): IsEnabled {((MenuFlyoutItem)innerSub[0]).IsEnabled}");
            await Key("⌘I (an enabled item in an enabled submenu of a disabled top-level menu)", 'i', DesktopPlatform.CommandFlag, 1 << 4);
            await Key("⌘K (positive control again)", 'k', DesktopPlatform.CommandFlag, 1 << 4);

            // The ⌥ combination last: on the iPad, XCUITest's mobile: keys left later keys without effect after it (I15's
            // first run).
            if (mac) await Key("⌘⌥D (enabled item in a disabled submenu)", 'd', DesktopPlatform.CommandFlag | DesktopPlatform.OptionFlag, (1 << 4) | (1 << 3));

            // d. A NavigationPage push and pop with different menus.
            var navRoot = PageWith("navroot", Top("Reactor", Item("Reactor Root Item", KeyboardAcceleratorModifiers.Cmd, "K")));
            var nav = new NavigationPage(navRoot);
            c.Pages.Set(nav);
            await Loaded<IView>(c, "navroot");
            await c.Settle(1500);
            await Rebuild("navigation root");
            var pushed = PageWith("pushed", Top("Second", Item("Second Item", KeyboardAcceleratorModifiers.Cmd, "K")));
            await nav.PushAsync(pushed, false);
            await Loaded<IView>(c, "pushed");
            await c.Settle(1500);
            log.Add($"pushed (no rebuild requested): {Menus()}");
            await Key("⌘K on the pushed page", 'k', DesktopPlatform.CommandFlag, 1 << 4);
            await nav.PopAsync(false);
            await c.Settle(1500);
            log.Add($"popped (no rebuild requested): {Menus()}");
            await Key("⌘K after the pop", 'k', DesktopPlatform.CommandFlag, 1 << 4);

            // e. Shell: two tabs with different menus.
            var shell = new Shell();
            var tabs = new TabBar();
            tabs.Items.Add(new ShellContent { Title = "A", Content = PageWith("shellA", Top("Shell A", Item("Shell A Item", KeyboardAcceleratorModifiers.Cmd, "K"))) });
            tabs.Items.Add(new ShellContent { Title = "B", Content = PageWith("shellB", Top("Shell B", Item("Shell B Item", KeyboardAcceleratorModifiers.Cmd, "K"))) });
            shell.Items.Add(tabs);
            c.Pages.Set(shell);
            await Loaded<IView>(c, "shellA");
            await c.Settle(1500);
            log.Add($"Shell, tab A: {Menus()}");
            await Key("⌘K on tab A", 'k', DesktopPlatform.CommandFlag, 1 << 4);
            shell.CurrentItem = tabs.Items[1];
            await c.Settle(1500);
            log.Add($"Shell, tab B (no rebuild requested): {Menus()}");
            await Key("⌘K on tab B", 'k', DesktopPlatform.CommandFlag, 1 << 4);

            // h. Cost and coalescing: a large nested menu replaced in one turn.
            var large = PageWith("large");
            c.Pages.Set(large);
            await Loaded<IView>(c, "large");
            await c.Settle(1200);
            var beforeCount = DesktopPlatform.BuildMenuCount;
            var clock = Stopwatch.StartNew();
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            for (var t = 0; t < 8; t++)
            {
                var items = new List<IMenuElement>();
                for (var i = 0; i < 15; i++) items.Add(Item($"Reactor L{t} I{i}"));
                var nested = new MenuFlyoutSubItem { Text = $"Reactor L{t} Sub" };
                for (var i = 0; i < 10; i++) nested.Add(Item($"Reactor L{t} S{i}"));
                items.Add(nested);
                large.MenuBarItems.Add(Top($"Reactor L{t}", [.. items]));
            }
            var added = clock.Elapsed.TotalMilliseconds;
            var waited = Stopwatch.StartNew();
            if (!mac) DesktopPlatform.HostKey("k", 1 << 4);
            while (DesktopPlatform.BuildMenuCount == beforeCount && waited.ElapsedMilliseconds < 8000) await Task.Delay(10);
            log.Add($"a large menu (8 × 26 items) added in one turn: {added:0} ms to add, BuildMenu +{DesktopPlatform.BuildMenuCount - beforeCount} "
                + $"after {waited.ElapsedMilliseconds} ms, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024} KB on the main thread; {DesktopPlatform.LastBuildMenuMs:0.0} ms in the last BuildMenu");
            await c.Settle(1500);
            log.Add($"  settled: BuildMenu +{DesktopPlatform.BuildMenuCount - beforeCount}");

            if (mac)
            {
                // j. A second window with another page's menus.
                c.Pages.Set(page);
                await Loaded<IView>(c, "mb1");
                await c.Settle(1200);
                await Rebuild("back to the first page");
                var second = new Window(PageWith("win2", Top("Second", Item("Second Window Item", KeyboardAcceleratorModifiers.Cmd, "K"))));
                Application.Current!.OpenWindow(second);
                await Task.Delay(2500);
                log.Add($"a second window opened (no rebuild requested): {Menus()}");
                await Rebuild("a rebuild with the second window open");
                Application.Current.CloseWindow(second);
                await Task.Delay(1500);
                log.Add($"the second window closed: {Menus()}");

                // i. A rebuild while inactive, then activation.
                var deactivate = DesktopPlatform.MacDeactivate();
                await Task.Delay(1000);
                log.Add($"deactivated: {deactivate}; scenes {string.Join(",", UIKit.UIApplication.SharedApplication.ConnectedScenes.OfType<UIKit.UIWindowScene>().Select(s => s.ActivationState.ToString()))}");
                page.MenuBarItems.Clear();
                page.MenuBarItems.Add(Top("Reactor", Item("Reactor While Inactive", KeyboardAcceleratorModifiers.Cmd, "K")));
                DesktopPlatform.ForceMenuBarWindow = null;
                var b0 = DesktopPlatform.BuildMenuCount;
                await Task.Delay(1500);
                log.Add($"changed while inactive: BuildMenu +{DesktopPlatform.BuildMenuCount - b0}; {Menus()}");
                DesktopPlatform.MacActivate();
                var activeClock = Stopwatch.StartNew();
                bool Active() => UIKit.UIApplication.SharedApplication.ConnectedScenes.OfType<UIKit.UIWindowScene>().Any(sc => sc.TraitCollection.ActiveAppearance == UIKit.UIUserInterfaceActiveAppearance.Active);
                while (!Active() && activeClock.ElapsedMilliseconds < 10000) await Task.Delay(100);
                log.Add($"activated: a scene active {Active()} after {activeClock.ElapsedMilliseconds} ms");
                await Task.Delay(2000);
                log.Add($"activated: BuildMenu +{DesktopPlatform.BuildMenuCount - b0}; {Menus()}");
                UIKit.UIMenuSystem.MainSystem.SetNeedsRebuild();
                await Task.Delay(1500);
                log.Add($"a rebuild requested after the activation: BuildMenu +{DesktopPlatform.BuildMenuCount - b0}; {Menus()}");
            }
            else await Key("⌘⌥D last (enabled item in a disabled submenu)", 'd', 0, (1 << 4) | (1 << 3));
            restoreActive();
            Check(DesktopPlatform.BuildMenuCount > 0, "BuildMenu ran (positive control)");
#else
            throw new SkipException("the menu bar exists on Mac Catalyst and the iPad only");
#endif
        }
        finally
        {
            DesktopPlatform.ForceMenuBarWindow = null;
            A11yDump("I15 menu bar lifecycles", log);
        }
    }

    // ── I16: Apple context menus ───────────────────────────────────────────

#if IOS || MACCATALYST
    /// <summary>
    /// A prototype context-menu delegate of Reactor's own (labelled): builds a fresh UIMenu from the current records at every
    /// presentation (counted), its actions bound to the epoch they were built under, held strongly by the fixture.
    /// </summary>
    private sealed class ProtoContextMenu(List<string> events) : Foundation.NSObject, UIKit.IUIContextMenuInteractionDelegate
    {
        public List<string> Shown = [];
        public string? Name;
        public Func<string>? OnWillEnd;
        public Func<string>? Stamp;

        [Foundation.Export("contextMenuInteraction:willDisplayMenuForConfiguration:animator:")]
        public void WillDisplay(UIKit.UIContextMenuInteraction interaction, UIKit.UIContextMenuConfiguration configuration, UIKit.IUIContextMenuInteractionAnimating? animator)
            { Shown.Add("shown"); if (Name is not null) events.Add($"{Name} menu willDisplay{Stamp?.Invoke()}"); }

        [Foundation.Export("contextMenuInteraction:willEndForConfiguration:animator:")]
        public void WillEnd(UIKit.UIContextMenuInteraction interaction, UIKit.UIContextMenuConfiguration configuration, UIKit.IUIContextMenuInteractionAnimating? animator)
            { Shown.Add("ended"); if (Name is not null) events.Add($"{Name} menu willEnd{OnWillEnd?.Invoke()}{Stamp?.Invoke()}"); animator?.AddCompletion(() => { if (Name is not null) events.Add($"{Name} menu ended (animation done){Stamp?.Invoke()}"); }); }

        public List<(string Title, string[]? Sub)> Records = [];
        public UIKit.UIMenu? LastMenu;
        public int Epoch;
        public int Builds;

        public UIKit.UIContextMenuConfiguration? GetConfigurationForMenu(UIKit.UIContextMenuInteraction interaction, CoreGraphics.CGPoint location)
        {
            Builds++;
            if (Name is not null) events.Add($"{Name} menu configuration asked{Stamp?.Invoke()}");
            var built = Epoch;
            UIKit.UIMenuElement Action(string title) => UIKit.UIAction.Create(title, null, null, _ => events.Add(built == Epoch ? $"action {title}" : $"stale action {title} (epoch {built}, now {Epoch})"));
            var children = Records.Select(r => r.Sub is { } sub
                ? (UIKit.UIMenuElement)UIKit.UIMenu.Create(r.Title, null, UIKit.UIMenuIdentifier.None, 0, sub.Select(Action).ToArray())
                : Action(r.Title)).ToArray();
            var menu = UIKit.UIMenu.Create(string.Empty, null, UIKit.UIMenuIdentifier.None, 0, children);
            LastMenu = menu;
            return UIKit.UIContextMenuConfiguration.Create(null, null, _ => menu);
        }
    }

    /// <summary>The window frame of the presented context menu's row titled <paramref name="title"/> (a label in it), if shown.</summary>
    private static CoreGraphics.CGRect? PresentedMenuRow(string title)
    {
        foreach (var w in UIKit.UIApplication.SharedApplication.ConnectedScenes.OfType<UIKit.UIWindowScene>().SelectMany(s => s.Windows))
        {
            var pending = new Stack<UIKit.UIView>();
            pending.Push(w);
            while (pending.Count > 0)
            {
                var v = pending.Pop();
                if (v is UIKit.UILabel { Text: var t } && t == title && !v.Hidden && v.Window is not null)
                {
                    var f = v.ConvertRectToView(v.Bounds, null);
                    if (f.Width > 0) return f;
                }
                foreach (var s in v.Subviews) pending.Push(s);
            }
        }
        return null;
    }
#endif

    /// <summary>
    /// I16: a context-menu interaction of Reactor's own (prototype) on a Controls label and a direct label: presented by a
    /// real long press (iPhone, iPad) or an injected secondary click (Mac), an item performed, the records changed between
    /// presentations (rename, insert, replace, clear), a submenu titled like a built-in menu ("File") built directly; MAUI's
    /// own path for such titles (its MenuFlyout handler, no presentation); a long press and a long-press drag on a view with
    /// a drag source too; the view removed while its menu is shown; on the Mac a secondary-button pointer recognizer beside
    /// the interaction.
    /// </summary>
    private static async Task DeskAppleContextMenu(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
#if IOS || MACCATALYST
            var mac = DeviceInfo.Platform == DevicePlatform.MacCatalyst;
            if (!mac && !DesktopPlatform.HostIos) throw new SkipException("no host input driver (iOS: REACTOR_HOST_GESTURES=1)");

            // MAUI's own path for reserved titles, without a presentation: the MenuFlyout's handler builds its UIMenu.
            var mauiContext = c.Window.Handler!.MauiContext!;
            foreach (var title in new[] { "File", "Edit", "Reactor Sub", "42", "None", "file" })
            {
                var flyout = new MenuFlyout();
                var subItem = new MenuFlyoutSubItem { Text = title };
                subItem.Add(new MenuFlyoutItem { Text = "inside" });
                flyout.Add(subItem);
                try
                {
                    var handler = Microsoft.Maui.Platform.ElementExtensions.ToHandler(flyout, mauiContext);
                    log.Add($"MAUI's MenuFlyout with a submenu titled '{title}': {handler.PlatformView?.GetType().Name} built");
                }
                catch (Exception e)
                {
                    log.Add($"MAUI's MenuFlyout with a submenu titled '{title}': {e.GetType().Name} ({e.Message.Split('\n')[0]}) at {e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("Maui", StringComparison.Ordinal))?.Trim()}");
                }
            }

            var proto = new ProtoContextMenu(events) { Records = [("Proto Copy", null), ("File", ["Proto Deep"])] };
            var dragEvents = new List<string>();
            var label = new CLabel { Text = "context label", AutomationId = "cm16", WidthRequest = 220, HeightRequest = 70, BackgroundColor = MColors.LightBlue };
            var both = new CLabel { Text = "menu and drag", AutomationId = "cm16d", WidthRequest = 220, HeightRequest = 70, BackgroundColor = MColors.LightGreen };
            var drag = new DragGestureRecognizer();
            drag.DragStarting += (_, _) => dragEvents.Add("DragStarting");
            drag.DropCompleted += (_, _) => dragEvents.Add("DropCompleted");
            both.GestureRecognizers.Add(drag);
            var pointerSecondary = new PointerGestureRecognizer { Buttons = ButtonsMask.Secondary };
            pointerSecondary.PointerPressed += (_, e) => events.Add($"pointer pressed {e.Button}");
            var withPointer = new CLabel { Text = "menu and pointer", AutomationId = "cm16p", WidthRequest = 220, HeightRequest = 70, BackgroundColor = MColors.LightYellow };
            withPointer.GestureRecognizers.Add(pointerSecondary);
            var stack = new VerticalStackLayout { Padding = 20, Spacing = 20, Children = { label, both, withPointer } };
            c.ShowNative(stack);
            await Loaded<IView>(c, "cm16p");
            await c.Settle(500);
            var interactions = new List<UIKit.UIContextMenuInteraction>();
            void Attach(IView v)
            {
                var interaction = new UIKit.UIContextMenuInteraction(proto);
                ((UIKit.UIView)A11yPlatform.Outer(v)!).AddInteraction(interaction);
                interactions.Add(interaction);
            }
            Attach(label);
            Attach(both);
            Attach(withPointer);
            log.Add($"attached: label {DesktopPlatform.Attached(label)}; with pointer {DesktopPlatform.Attached(withPointer)}");

            async Task<string> Present(View view)
            {
                var at = DeskCenter(view);
                if (mac)
                {
                    var menus = new List<string>();
                    using (DesktopPlatform.MacWatchMenus(menus, null))
                    {
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightDown, at);
                        await Task.Delay(80);
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightUp, at);
                        await c.Settle(1200);
                    }
                    return $"menus [{string.Join(" | ", menus)}]";
                }
                DesktopPlatform.HostHold(view, at, 1500);
                await c.Settle(2500);
                return "presented " + DeskPresentedMenus(c.Window);
            }
            async Task<string> Perform(View view, string title, bool keepOpen = false)
            {
                if (mac)
                {
                    var menus = new List<string>();
                    using (DesktopPlatform.MacWatchMenus(menus, title))
                    {
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightDown, DeskCenter(view));
                        await Task.Delay(80);
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightUp, DeskCenter(view));
                        await c.Settle(1500);
                    }
                    return $"menus [{string.Join(" | ", menus)}]";
                }
                DesktopPlatform.HostHold(view, DeskCenter(view), 1500);
                await c.Settle(2500);
                if (PresentedMenuRow(title) is not { } row) return $"row '{title}' not found; presented {DeskPresentedMenus(c.Window)}";
                if (keepOpen) return $"row '{title}' at {row.X:0},{row.Y:0}";
                DesktopPlatform.HostTap(view, new Point((row.X + row.Width / 2), (row.Y + row.Height / 2)));
                await c.Settle(1500);
                return $"tapped row '{title}'";
            }
            async Task Case(string name, Func<Task<string>> act)
            {
                events.Clear();
                dragEvents.Clear();
                var builds = proto.Builds;
                proto.Shown.Clear();
                var how = await act();
                await DeskQuiet(events, 500, 3000);
                log.Add($"{name}: {how}; builds +{proto.Builds - builds}, delegate [{string.Join(", ", proto.Shown)}] → [{string.Join(", ", events)}]{(dragEvents.Count > 0 ? $" drag [{string.Join(", ", dragEvents)}]" : "")}");
                foreach (var i in interactions) i.DismissMenu();
                await c.Settle(800);
            }

            await Case("warm-up (not compared): present", () => Present(label));
            await Case("label: present", () => Present(label));
            await Case("label: perform Proto Copy", () => Perform(label, "Proto Copy"));
            proto.Records = [("Proto Renamed", null), ("Proto Inserted", null), ("File", ["Proto Deep"])];
            proto.Epoch++;
            await Case("label after a rename and an insert: perform Proto Inserted", () => Perform(label, "Proto Inserted"));
            proto.Records = [("Proto Replaced", null)];
            proto.Epoch++;
            await Case("label after a replace: perform Proto Replaced", () => Perform(label, "Proto Replaced"));
            proto.Records = [];
            proto.Epoch++;
            await Case("label after a clear: present", () => Present(label));
            proto.Records = [("Proto Copy", null), ("File", ["Proto Deep"])];
            proto.Epoch++;
            if (!mac)
            {
                // The File submenu, opened and its item performed.
                await Case("label: open File, perform Proto Deep", async () =>
                {
                    DesktopPlatform.HostHold(label, DeskCenter(label), 1500);
                    await c.Settle(2500);
                    if (PresentedMenuRow("File") is not { } file) return "row 'File' not found";
                    DesktopPlatform.HostTap(label, new Point((file.X + file.Width / 2), (file.Y + file.Height / 2)));
                    await c.Settle(1500);
                    if (PresentedMenuRow("Proto Deep") is not { } deepRow) return "submenu shown, row 'Proto Deep' not found";
                    DesktopPlatform.HostTap(label, new Point((deepRow.X + deepRow.Width / 2), (deepRow.Y + deepRow.Height / 2)));
                    await c.Settle(1500);
                    return "tapped File > Proto Deep";
                });
                // A drag source and a context menu on one view: a long press without movement, then with.
                await Case("menu and drag: a long press without movement", () => Present(both));
                await Case("menu and drag: a long-press drag", async () =>
                {
                    var from = DeskCenter(both);
                    DesktopPlatform.HostLongDrag(both, from, new Point(from.X, from.Y + 160), 1200, 900);
                    await c.Settle(3000);
                    return $"long drag; presented {DeskPresentedMenus(c.Window)}";
                });
                // The view removed while its menu is shown, then the item's row tapped.
                await Case("label removed while its menu is shown", async () =>
                {
                    var how = await Perform(label, "Proto Copy", keepOpen: true);
                    var row = PresentedMenuRow("Proto Copy");
                    stack.Remove(label);
                    proto.Epoch++;
                    await c.Settle(1200);
                    var after = $"after the removal: presented {DeskPresentedMenus(c.Window)}, row {(PresentedMenuRow("Proto Copy") is null ? "gone" : "still shown")}";
                    if (PresentedMenuRow("Proto Copy") is { } still) { DesktopPlatform.HostTap(both, new Point((still.X + still.Width / 2), (still.Y + still.Height / 2))); await c.Settle(1500); after += "; tapped it"; }
                    else if (row is { } r) { DesktopPlatform.HostTap(both, new Point((r.X + r.Width / 2), (r.Y + r.Height / 2))); await c.Settle(1500); after += "; tapped where it was"; }
                    return $"{how}; {after}";
                });
            }
            else
            {
                await Case("Mac: perform File > Proto Deep", () => Perform(label, "Proto Deep"));
                await Case("Mac: a secondary click on a view with a secondary-button pointer recognizer and the interaction", () => Present(withPointer));
                await Case("Mac: the same, perform Proto Copy", () => Perform(withPointer, "Proto Copy"));
                // MAUI's own interaction (FlyoutBase.ContextFlyout) beside the secondary-button pointer recognizer.
                foreach (var i in interactions) ((UIKit.UIView)A11yPlatform.Outer(withPointer)!).RemoveInteraction(i);
                var mauiFlyout = new MenuFlyout();
                var mauiItem = new MenuFlyoutItem { Text = "Maui Copy" };
                mauiItem.Clicked += (_, _) => events.Add("maui Clicked");
                mauiFlyout.Add(mauiItem);
                FlyoutBase.SetContextFlyout(withPointer, mauiFlyout);
                await c.Settle(500);
                log.Add($"MAUI's flyout beside the pointer recognizer: {DesktopPlatform.Attached(withPointer)}");
                await Case("Mac: MAUI's flyout beside a secondary-button pointer recognizer, perform Maui Copy", () => Perform(withPointer, "Maui Copy"));
                // The view removed while its menu is shown (AppKit's menu tracking blocks; performed from the watcher).
                await Case("Mac: label removed, then a secondary click where it was", async () =>
                {
                    var at = DeskCenter(label);
                    stack.Remove(label);
                    proto.Epoch++;
                    await c.Settle(800);
                    var menus = new List<string>();
                    using (DesktopPlatform.MacWatchMenus(menus, "Proto Copy"))
                    {
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightDown, at);
                        await Task.Delay(80);
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightUp, at);
                        await c.Settle(1500);
                    }
                    return $"menus [{string.Join(" | ", menus)}]";
                });
            }
            GC.KeepAlive(proto);
            GC.KeepAlive(interactions);
            Check(log.Any(l => l.Contains("action Proto", StringComparison.Ordinal)), "an item of Reactor's own interaction was performed (positive control)");
#else
            throw new SkipException("Apple's context menus only (I17 is Android's)");
#endif
        }
        finally
        {
            A11yDump("I16 Apple context menus", log);
        }
    }

    // ── I17: Android context menus ─────────────────────────────────────────

    /// <summary>
    /// I17: a PopupMenu (prototype) shown from a long-click listener on a Controls label, on a label with a tap recognizer
    /// and on one with a drag source: a real long press, the first item chosen with the keyboard (DPAD_DOWN, ENTER), a short
    /// tap; MAUI's own MenuFlyout handler on Android.
    /// </summary>
    private static async Task DeskAndroidContextMenu(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
#if ANDROID
            try
            {
                var flyout = new MenuFlyout { new MenuFlyoutItem { Text = "x" } };
                var handler = Microsoft.Maui.Platform.ElementExtensions.ToHandler(flyout, c.Window.Handler!.MauiContext!);
                log.Add($"MAUI's MenuFlyout handler on Android: {handler.PlatformView?.GetType().Name}");
            }
            catch (Exception e)
            {
                log.Add($"MAUI's MenuFlyout handler on Android: {e.GetType().Name}");
            }
            CLabel L(string text, string id) => new() { Text = text, AutomationId = id, WidthRequest = 240, HeightRequest = 70, BackgroundColor = MColors.LightBlue };
            var plain = L("long press me", "cm17");
            var tapped = L("with a tap", "cm17t");
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => events.Add("Tapped");
            tapped.GestureRecognizers.Add(tap);
            var dragged = L("with a drag source", "cm17d");
            var drag = new DragGestureRecognizer();
            drag.DragStarting += (_, _) => events.Add("DragStarting");
            drag.DropCompleted += (_, _) => events.Add("DropCompleted");
            dragged.GestureRecognizers.Add(drag);
            c.ShowNative(new VerticalStackLayout { Padding = 20, Spacing = 20, Children = { plain, tapped, dragged } });
            await Loaded<IView>(c, "cm17d");
            await c.Settle(600);
            var activity = (Android.App.Activity)c.Window.Handler!.PlatformView!;
            void Popup(IView view)
            {
                var native = (Android.Views.View)A11yPlatform.Outer(view)!;
                native.LongClick += (_, e) =>
                {
                    events.Add("LongClick");
                    var popup = new AndroidX.AppCompat.Widget.PopupMenu(activity, native);
                    popup.Menu.Add(0, 1, 0, new Java.Lang.String("Popup Copy"));
                    popup.Menu.Add(0, 2, 1, new Java.Lang.String("Popup Paste"));
                    popup.MenuItemClick += (_, a) => events.Add($"item {a.Item?.TitleFormatted}");
                    popup.DismissEvent += (_, _) => events.Add("dismissed");
                    popup.Show();
                    e.Handled = true;
                };
            }
            Popup(plain);
            Popup(tapped);
            Popup(dragged);
            log.Add($"attached: {DesktopPlatform.Attached(plain)}; tap {DesktopPlatform.Attached(tapped)}; drag {DesktopPlatform.Attached(dragged)}");
            async Task Case(string name, IView view, bool hold, bool choose)
            {
                events.Clear();
                if (hold) DesktopPlatform.HostHold(view, DesktopPlatform.Frame(view).Center, 1500);
                else DesktopPlatform.HostTap(view, DesktopPlatform.Frame(view).Center);
                await c.Settle(1800);
                var shown = DeskPresentedMenus(c.Window);
                if (choose)
                {
                    DesktopPlatform.HostKey("down", 0, 20);
                    await c.Settle(600);
                    DesktopPlatform.HostKey("enter", 0, 66);
                    await c.Settle(1200);
                }
                else if (activity.HasWindowFocus is false)
                {
                    DesktopPlatform.HostKey("back", 0, 4);
                    await c.Settle(800);
                }
                await DeskQuiet(events, 500, 2500);
                log.Add($"{name}: {shown} → [{string.Join(", ", events)}]");
            }
            await Case("plain: a long press, the first item chosen", plain, hold: true, choose: true);
            await Case("plain: a short tap", plain, hold: false, choose: false);
            await Case("with a tap: a long press, the first item chosen", tapped, hold: true, choose: true);
            await Case("with a tap: a short tap", tapped, hold: false, choose: false);
            await Case("with a drag source: a long press", dragged, hold: true, choose: false);
            Check(log.Any(l => l.Contains("item Popup Copy", StringComparison.Ordinal)), "a popup item was chosen (positive control)");
#else
            throw new SkipException("Android only");
#endif
        }
        finally
        {
            A11yDump("I17 Android context menus", log);
        }
    }
}
