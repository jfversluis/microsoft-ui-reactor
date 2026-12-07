using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CButton = Microsoft.Maui.Controls.Button;
using CEditor = Microsoft.Maui.Controls.Editor;
using CEntry = Microsoft.Maui.Controls.Entry;
using CLabel = Microsoft.Maui.Controls.Label;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 906 §7 revision 2: the characterizations the review's blockers asked for, rows I18–I21. On demand
// (REACTOR_DEVICE_TEST_FILTER=Characterize_Desk_I18 and so on). Prototypes are labelled and live in
// CharacterizationProbes.cs.
//   I18 B1   the menu bar: a command identity of the prototype's own, verified at native dispatch; retained native
//            commands (MAUI's and the prototype's) executed after rebuilds; where the selector can be hosted
//   I19 B3/5 Apple: the focus-environment transaction on a real MAUI page host (the prototype's PageViewController):
//            provenance of every update, programmatic focus, navigation, a removed target, a superseded move, RTL,
//            wrapped entries and a wrapper added live
//   I20 B2/4/5 Android: acknowledged input; tap and long press (MAUI's long-press recognizer, a native long click)
//            correlated by down-time; listener composition with MAUI's KeyPress; a page-level key dispatcher
//            (prototype); non-default original links; wrapped entries
//   I21 B6+  Apple: a context menu beside Reactor's own drag source: the drag's terminal and lease after the menu's
//            dismissal and after a drop; a retained native action invoked after its view's removal
public static partial class Fixtures
{
    private static IEnumerable<Fixture> Rev2CharacterizationFixtures() =>
    [
        new("Characterize_Desk_I18_MenuIdentity", DeskMenuIdentity, 420, OnDemand: true),
        new("Characterize_Desk_I19_AppleFocusHost", DeskAppleFocusHost, 600, OnDemand: true),
        new("Characterize_Desk_I20_AndroidKeysAndPress", DeskAndroidKeysAndPress, 600, OnDemand: true),
        new("Characterize_Desk_I21_MenuAndDrag", DeskMenuAndDrag, 420, OnDemand: true),
        new("Characterize_Desk_I22_DragAsks", DeskDragAsks, 900, OnDemand: true),
    ];

    // ── I18: the menu bar's command identity ───────────────────────────────

#if IOS || MACCATALYST
    [DllImport("/usr/lib/libobjc.dylib")] private static extern IntPtr object_getClass(IntPtr obj);
    [DllImport("/usr/lib/libobjc.dylib")] private static extern byte class_addMethod(IntPtr cls, IntPtr name, IntPtr imp, string types);
    [DllImport("/usr/lib/libobjc.dylib")] private static extern IntPtr sel_registerName(string name);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")] private static extern void SendPerform(IntPtr receiver, IntPtr selector, IntPtr sender, IntPtr target);

    [UnmanagedCallersOnly]
    private static void AddedProbeMenu(IntPtr self, IntPtr sel, IntPtr sender) =>
        DesktopPlatform.ProbeCommandFired?.Invoke("a method added at run time to the app delegate's class", ObjCRuntime.Runtime.GetNSObject(sender)!);

    private static bool s_added;

    /// <summary>A view that implements the probe selector, so whether it's asked depends on the first responder (prototype).</summary>
    private sealed class ProbeResponderView : UIKit.UIView
    {
        [Foundation.Export("reactorProbeView:")]
        public void ReactorProbeView(UIKit.UICommand command) => DesktopPlatform.ProbeCommandFired?.Invoke("a view in the page", command);
    }
#endif

    /// <summary>
    /// I18 (B1): whether a menu-bar item can carry an identity of Reactor's own that is verified when the native command is
    /// dispatched, upstream of MAUI's index. MAUI items and prototype items (a token in the command's property list, a
    /// selector of the prototype's) side by side; retained native commands of a retired build executed through the
    /// responder chain after a rebuild; the selector hosted on the app delegate (a stand-in), on a method added at run time
    /// to the app delegate's class, and on a view in the page (asked only when its descendant is first responder); MAUI's
    /// own selector with a token (does MAUI ignore it?).
    /// </summary>
    private static async Task DeskMenuIdentity(FixtureContext c)
    {
        var log = new List<string>();
        var fired = new List<string>();
        Action restoreActive = () => { };
        try
        {
#if IOS || MACCATALYST
            var mac = DeviceInfo.Platform == DevicePlatform.MacCatalyst;
            if (!mac && !(DesktopPlatform.IsPad && DesktopPlatform.HostIos)) throw new SkipException("a menu bar exists on Mac Catalyst and the iPad only");
            restoreActive = mac ? DesktopPlatform.MacActivate() : () => { };
            await c.Settle(800);
            bool Active() => UIKit.UIApplication.SharedApplication.ConnectedScenes.OfType<UIKit.UIWindowScene>().Any(s => s.TraitCollection.ActiveAppearance == UIKit.UIUserInterfaceActiveAppearance.Active);
            log.Add($"a scene active: {Active()}");
            if (mac && !Active()) throw new SkipException("the app couldn't become active (the shared Mac's screen); the menu bar's own path needs it");
            if (!s_added)
            {
                unsafe
                {
                    var delegateHandle = UIKit.UIApplication.SharedApplication.Delegate.Handle;
                    s_added = class_addMethod(object_getClass(delegateHandle), sel_registerName("reactorProbeAdded:"), (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)&AddedProbeMenu, "v@:@") != 0;
                }
            }
            log.Add($"class_addMethod reactorProbeAdded: on the app delegate's class: {s_added}");
            DesktopPlatform.ProbeCommandFired = (host, sender) => fired.Add(sender is UIKit.UIAction a
                ? $"{host} ← {a.Title} [{a.DiscoverabilityTitle}]"
                : $"{host} ← {(sender as UIKit.UICommand)?.Title} [{(sender as UIKit.UICommand)?.PropertyList}]");
            var clicked = new List<string>();

            var build = 0;
            var live = new HashSet<string>();
            MenuBarItem Menu(int b)
            {
                var top = new MenuBarItem { Text = "Reactor" };
                MenuFlyoutItem Maui(string text, string? key = null)
                {
                    var i = new MenuFlyoutItem { Text = text };
                    if (key is not null) i.KeyboardAccelerators.Add(new KeyboardAccelerator { Modifiers = KeyboardAcceleratorModifiers.Cmd, Key = key });
                    i.Clicked += (_, _) => clicked.Add($"MAUI Clicked {text}");
                    return i;
                }
                ProbeMenuItem Probe(string text, string selector, string? key = null)
                {
                    var token = $"rx:{b}:{text}";
                    live.Add(token);
                    var i = new ProbeMenuItem { Text = text, Token = token, Selector = selector };
                    if (key is not null) i.KeyboardAccelerators.Add(new KeyboardAccelerator { Modifiers = KeyboardAcceleratorModifiers.Cmd, Key = key });
                    i.Clicked += (_, _) => clicked.Add($"probe Clicked {text} (MAUI dispatched it)");
                    return i;
                }
                top.Add(Maui($"Maui A{b}", "K"));
                top.Add(Maui($"Maui B{b}"));
                top.Add(Probe($"Probe Delegate{b}", "reactorProbeMenu:", "J"));
                top.Add(Probe($"Probe Added{b}", "reactorProbeAdded:", "L"));
                top.Add(Probe($"Probe Action{b}", "action"));
                var disabled = Probe($"Probe Disabled{b}", "reactorProbeAdded:", "Y");
                disabled.Disabled = true;
                top.Add(disabled);
                top.Add(Probe($"Probe View{b}", "reactorProbeView:"));
                top.Add(Probe($"Probe MauiSel{b}", "MenuItemSelected:"));
                return top;
            }
            var entry = new UITextFieldHost();
            var page = new ContentPage { Content = new VerticalStackLayout { Padding = 20, Children = { new CLabel { Text = "menu identity", AutomationId = "mi" }, entry } } };
            page.MenuBarItems.Add(Menu(++build));
            c.Pages.Set(page);
            await Loaded<IView>(c, "mi");
            await c.Settle(1200);
            async Task Rebuild(string why)
            {
                var before = DesktopPlatform.BuildMenuCount;
                UIKit.UIMenuSystem.MainSystem.SetNeedsRebuild();
                await c.Settle(800);
                if (!mac) { DesktopPlatform.HostKey("k", 1 << 4); await c.Settle(1200); }
                log.Add($"{why}: BuildMenu +{DesktopPlatform.BuildMenuCount - before}; {DesktopPlatform.LastBuiltMenu}");
            }
            await Rebuild("build 1");
            var buildOneMaui = DesktopPlatform.LastBuiltCommands.ToList();
            var buildOneProbe = ProbeMenuItemHandler.Created.Where(p => p.Token.StartsWith("rx:1:", StringComparison.Ordinal)).Select(p => p.Command).ToList();
            log.Add($"build 1's retained commands: MAUI {buildOneMaui.Count} [{string.Join(", ", buildOneMaui.OfType<UIKit.UICommand>().Select(x => $"{x.Title}={x.PropertyList}"))}], probe {buildOneProbe.Count}");

            async Task Send(string name, UIKit.UICommand command)
            {
                clicked.Clear();
                fired.Clear();
                var sent = UIKit.UIApplication.SharedApplication.SendAction(command.Action, null, command, null);
                await c.Settle(500);
                var verdict = string.Join("; ", fired.Select(f =>
                {
                    var token = f[(f.LastIndexOf('[') + 1)..^1];
                    return $"{f} → {(live.Contains(token) && token.StartsWith($"rx:{build}:", StringComparison.Ordinal) ? "token current: would run" : "token retired: rejected")}";
                }));
                log.Add($"  {name}: sent {sent}; MAUI [{string.Join(", ", clicked)}]; hosts [{verdict}]");
            }
            // The commands of the current build, sent natively. sendAction with no target starts at the first responder
            // (with none it reaches nobody: logged once as a control), so a field inside the probe view holds focus.
            await Send("nothing focused: MAUI's first command (a control)", buildOneMaui.OfType<UIKit.UICommand>().First(x => x.Title.StartsWith("Maui", StringComparison.Ordinal)));
            entry.Focus();
            await c.Settle(500);
            log.Add("build 1, its own commands sent through the responder chain from a field in the page:");
            foreach (var cmd in buildOneMaui.OfType<UIKit.UICommand>().Where(x => x.Title.StartsWith("Maui", StringComparison.Ordinal))) await Send($"MAUI {cmd.Title}", cmd);
            foreach (var cmd in buildOneProbe) await Send($"probe {cmd.Title}", cmd);

            // A replacement: build 2's items, a rebuild; then build 1's retained commands sent.
            live.Clear();
            page.MenuBarItems.Clear();
            page.MenuBarItems.Add(Menu(++build));
            await c.Settle(800);
            await Rebuild("build 2 (a replacement)");
            entry.Focus();
            await c.Settle(500);
            log.Add("build 1's retained commands, after build 2, from the field:");
            foreach (var cmd in buildOneMaui.OfType<UIKit.UICommand>().Where(x => x.Title.StartsWith("Maui", StringComparison.Ordinal))) await Send($"retained MAUI {cmd.Title}", cmd);
            foreach (var cmd in buildOneProbe) await Send($"retained probe {cmd.Title}", cmd);
            entry.Unfocus();
            // Navigation: a pushed page with a menu of its own, then the old commands again.
            var nav = new NavigationPage(new ContentPage { Content = new CLabel { Text = "nav root", AutomationId = "mi2" } });
            nav.RootPage.MenuBarItems.Add(Menu(++build));
            c.Pages.Set(nav);
            await Loaded<IView>(c, "mi2");
            await c.Settle(1200);
            await Rebuild("build 3 (another page)");
            log.Add("build 1's retained commands, after navigation (a field on the new page focused):");
            var navField = new CEntry { Text = "nav field" };
            ((ContentPage)nav.RootPage).Content = new VerticalStackLayout { Children = { new CLabel { Text = "nav root", AutomationId = "mi3" }, navField } };
            await Loaded<IView>(c, "mi3");
            navField.Focus();
            await c.Settle(600);
            foreach (var cmd in buildOneMaui.OfType<UIKit.UICommand>().Where(x => x.Title.StartsWith("Maui", StringComparison.Ordinal))) await Send($"retained MAUI {cmd.Title}", cmd);
            foreach (var cmd in buildOneProbe.Where(x => !x.Title.StartsWith("Probe View", StringComparison.Ordinal))) await Send($"retained probe {cmd.Title}", cmd);
            navField.Unfocus();
            // A handler-based action of a retired build, performed natively (no responder chain), and the current one's.
            var actions = ProbeMenuItemHandler.CreatedActions;
            foreach (var (tok, act) in new[] { actions.First(x => x.Token.StartsWith("rx:1:", StringComparison.Ordinal)), actions.Last() })
            {
                fired.Clear();
                var sel = new ObjCRuntime.Selector("performWithSender:target:");
                var responds = act.RespondsToSelector(sel);
                if (responds) SendPerform(act.Handle, sel.Handle, IntPtr.Zero, IntPtr.Zero);
                await c.Settle(400);
                log.Add($"UIAction {tok} performed natively (responds {responds}): [{string.Join("; ", fired.Select(f => { var t = f[(f.LastIndexOf('[') + 1)..^1]; return $"{f} → {(live.Contains(t) && t.StartsWith($"rx:{build}:", StringComparison.Ordinal) ? "token current: would run" : "token retired: rejected")}"; }))}]");
            }
            // Keys reach the current build with nothing focused (a positive control for the accelerators): ⌘J the
            // exported stand-in, ⌘L the method added at run time, ⌘Y a command created disabled (⌘U collides with the system Underline: the whole menu was dropped) on that host (nothing
            // validates it: does the attribute alone keep its key inert?), then ⌘L again (the positive control after it).
            foreach (var key in new[] { 'j', 'l', 'y', 'l' })
            {
                clicked.Clear();
                fired.Clear();
                if (mac) DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode(key), key.ToString(), DesktopPlatform.CommandFlag);
                else DesktopPlatform.HostKey(key.ToString(), 1 << 4);
                await c.Settle(1200);
                log.Add($"⌘{char.ToUpperInvariant(key)} with nothing focused: MAUI [{string.Join(", ", clicked)}]; hosts [{string.Join("; ", fired)}]");
            }
            // Keys reach the current build (a positive control for the accelerators).
            clicked.Clear();
            fired.Clear();
            if (mac) DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('j'), "j", DesktopPlatform.CommandFlag);
            else DesktopPlatform.HostKey("j", 1 << 4);
            await c.Settle(1200);
            log.Add($"⌘J (the current probe item's accelerator): MAUI [{string.Join(", ", clicked)}]; hosts [{string.Join("; ", fired)}]");
            Check(fired.Any(f => f.Contains($"rx:{build}:", StringComparison.Ordinal)) || log.Any(l => l.Contains("token current", StringComparison.Ordinal)), "a prototype host received a current token (positive control)");
#else
            throw new SkipException("Apple's menu bar only");
#endif
        }
        finally
        {
            restoreActive();
            DesktopPlatform.ProbeCommandFired = null;
            A11yDump("I18 menu identity", log);
        }
    }

#if IOS || MACCATALYST
    /// <summary>A MAUI view whose native is the probe responder view holding a text field (I18).</summary>
    private sealed class UITextFieldHost : ContentView
    {
        private UIKit.UITextField? _field;

        protected override void OnHandlerChanged()
        {
            base.OnHandlerChanged();
            if (Handler?.PlatformView is UIKit.UIView host && _field is null)
            {
                var probe = new ProbeResponderView { Frame = new CoreGraphics.CGRect(0, 0, 220, 40) };
                _field = new UIKit.UITextField { Frame = new CoreGraphics.CGRect(0, 0, 220, 34), BorderStyle = UIKit.UITextBorderStyle.RoundedRect, Text = "probe field" };
                probe.AddSubview(_field);
                host.AddSubview(probe);
            }
        }

        public new void Focus() => _field?.BecomeFirstResponder();
        public new void Unfocus() => _field?.ResignFirstResponder();
        public UITextFieldHost() { HeightRequest = 44; WidthRequest = 220; }
    }
#else
    private sealed class UITextFieldHost : ContentView
    {
        public new void Focus() { }
        public new void Unfocus() { }
    }
#endif

    // ── I19: the focus environment on a real MAUI page host ───────────────

    /// <summary>
    /// I19 (B3, B5): the prototype's own PageViewController and content view under a MAUI page, its shouldUpdateFocus
    /// implementing the transaction under review: act on Tab headings (Next/Previous; First/Last only when the previously
    /// focused item is a page endpoint and no move of its own is running); refuse; post the move bound to a generation;
    /// at the move, revalidate the target (in the window, still a candidate) and the page, else recompute or drop; the move
    /// itself runs with an "echo" flag, under which every update passes. Every update is logged with its provenance.
    /// Cases: Tab and ⇧Tab through the order (the wrap included), programmatic focus (MAUI Focus, becomeFirstResponder,
    /// Unfocus), a navigation push and pop, the target removed between the refusal and the move, a page change between them,
    /// an RTL page, a wrapped entry (a shadow) in the order and a shadow added to a candidate live.
    /// </summary>
    private static async Task DeskAppleFocusHost(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
#if IOS || MACCATALYST
            var mac = DeviceInfo.Platform == DevicePlatform.MacCatalyst;
            if (!mac && !(DesktopPlatform.IsPad && DesktopPlatform.HostIos)) throw new SkipException("no hardware keyboard driver (the iPad with the host driver, Mac Catalyst)");
            var restore = mac ? DesktopPlatform.MacActivate() : () => { };
            try
            {
                CEntry E(string id) => new() { Text = id, AutomationId = id, WidthRequest = 160 };
                var e1 = E("e1"); var e2 = E("e2"); var e3 = E("e3"); var e4 = E("e4");
                var ws = E("ws");
                var row1 = new HorizontalStackLayout { Spacing = 10, Children = { e1, e2 } };
                var row2 = new HorizontalStackLayout { Spacing = 10, Children = { e3, e4 } };
                var editor = new CEditor { Text = "editor", AutomationId = "ed", HeightRequest = 50 };
                var stack = new VerticalStackLayout { Padding = 20, Spacing = 10, Children = { row1, row2, ws, editor } };
                var page = new ProbeHostPage { Content = stack };
                var named = new (string Name, View View)[] { ("e1", e1), ("e2", e2), ("e3", e3), ("e4", e4), ("ws", ws), ("ed", editor) };
                List<View> order = [e4, ws, e3, e1]; // e2 excluded (IsTabStop false), the editor not in the order (keeps Tab)
                var echo = false;
                var generation = 0;
                var pendingMove = 0;
                Action? beforeMove = null;
                var pending = new List<string>();
                UIKit.UIView? Endpoint(View v)
                {
                    if (v.Handler?.PlatformView is not UIKit.UIView n) return null;
                    var stackv = new Stack<UIKit.UIView>();
                    stackv.Push(n);
                    while (stackv.Count > 0)
                    {
                        var x = stackv.Pop();
                        if (x is UIKit.UITextField or UIKit.UITextView) return x;
                        foreach (var s in x.Subviews) stackv.Push(s);
                    }
                    return n.CanBecomeFirstResponder ? n : null;
                }
                string Name(UIKit.IUIFocusItem? item)
                {
                    if (item is null) return "null";
                    if (item is not UIKit.UIView v) return item.GetType().Name;
                    foreach (var (name, view) in named)
                        if (Endpoint(view) is { } ep && (ReferenceEquals(ep, v) || v.IsDescendantOfView(ep) || ep.IsDescendantOfView(v))) return name;
                    return v.GetType().Name;
                }
                View? Owner(UIKit.IUIFocusItem? item) => item is UIKit.UIView v
                    ? named.Select(n => n.View).FirstOrDefault(view => Endpoint(view) is { } ep && (ReferenceEquals(ep, v) || v.IsDescendantOfView(ep)))
                    : null;
                bool Candidate(View v) => order.Contains(v) && v.IsVisible && v.IsEnabled && Endpoint(v) is { Window: not null, CanBecomeFirstResponder: true };
                View? NextFrom(View? from, int dir)
                {
                    var treeOrder = named.Select(n => n.View).ToList();
                    if (from is not null && order.Contains(from))
                    {
                        var i = order.IndexOf(from);
                        for (var k = 1; k <= order.Count; k++) { var v = order[((i + dir * k) % order.Count + order.Count) % order.Count]; if (Candidate(v)) return v; }
                        return null;
                    }
                    // From an excluded or unknown view: by tree position.
                    var at = from is null ? -1 : treeOrder.IndexOf(from);
                    var byTree = order.Where(Candidate).OrderBy(v => treeOrder.IndexOf(v)).ToList();
                    if (byTree.Count == 0) return null;
                    return dir > 0 ? byTree.FirstOrDefault(v => treeOrder.IndexOf(v) > at) ?? byTree[0] : byTree.LastOrDefault(v => treeOrder.IndexOf(v) < at) ?? byTree[^1];
                }
                page.ShouldUpdateFocus = o =>
                {
                    var ctx = (UIKit.UIFocusUpdateContext)o;
                    var heading = ctx.FocusHeading;
                    var prev = ctx.PreviouslyFocusedItem;
                    var line = $"should {Name(prev)} → {Name(ctx.NextFocusedItem)} [{heading}]{(pendingMove != 0 ? $" (while move #{pendingMove} is pending)" : "")}";
                    if (echo) { pending.Add(line + " (echo: passes)"); return true; }
                    var dir = heading.HasFlag(UIKit.UIFocusHeading.Next) ? 1 : heading.HasFlag(UIKit.UIFocusHeading.Previous) ? -1 : 0;
                    var wrap = dir == 0 && prev is UIKit.UIView pv && Owner(pv) is not null
                        && (heading.HasFlag(UIKit.UIFocusHeading.Last) || heading.HasFlag(UIKit.UIFocusHeading.First));
                    if (wrap) dir = heading.HasFlag(UIKit.UIFocusHeading.Last) ? -1 : 1;
                    if (dir == 0) { pending.Add(line + " (not a Tab: passes)"); return true; }
                    var from = Owner(prev);
                    var target = NextFrom(from, dir);
                    if (target is null || ReferenceEquals(Endpoint(target), ctx.NextFocusedItem as UIKit.UIView)) { pending.Add(line + $" (UIKit's choice is the order's: passes)"); return true; }
                    var g = ++generation;
                    pendingMove = g;
                    pending.Add(line + $" → refused; move #{g} to {Name(Endpoint(target))}{(wrap ? " (a wrap)" : "")}");
                    UIKit.UIApplication.SharedApplication.BeginInvokeOnMainThread(() =>
                    {
                        beforeMove?.Invoke();
                        if (g != generation) { pending.Add($"move #{g}: superseded (generation {generation})"); return; }
                        pendingMove = 0;
                        if (!ReferenceEquals(c.Window.Page, page) && !(c.Window.Page is NavigationPage np && ReferenceEquals(np.CurrentPage, page)))
                        { pending.Add($"move #{g}: the page isn't current: dropped"); return; }
                        var t = target;
                        if (!Candidate(t)) { t = NextFrom(from, dir); pending.Add($"move #{g}: the target is no longer a candidate; recomputed {(t is null ? "nothing" : Name(Endpoint(t)))}"); }
                        if (t is null || Endpoint(t) is not { } ep) return;
                        echo = true;
                        try { ep.BecomeFirstResponder(); }
                        finally { echo = false; }
                    });
                    return false;
                };
                page.DidUpdateFocus = o => { var ctx = (UIKit.UIFocusUpdateContext)o; pending.Add($"did {Name(ctx.PreviouslyFocusedItem)} → {Name(ctx.NextFocusedItem)}"); };
                c.Pages.Set(page);
                await Loaded<IView>(c, "ed");
                await c.Settle(800);
                log.Add($"the page's host is the prototype's: {page.HostAttached}; its platform view {page.Handler?.PlatformView?.GetType().Name}");
                Check(page.HostAttached, "the page's host is the prototype's (positive control)");
                string Focused()
                {
                    foreach (var (name, view) in named)
                        if (Endpoint(view) is { IsFirstResponder: true }) return name;
                    return "none";
                }
                string Drain() { var s = pending.Count == 0 ? "" : " {" + string.Join("; ", pending) + "}"; pending.Clear(); return s; }
                async Task Key(bool shift)
                {
                    if (mac) DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('\t'), "\t", shift ? DesktopPlatform.ShiftFlag : 0);
                    else DesktopPlatform.HostKey("TAB", shift ? 1 << 1 : 0);
                    await c.Settle(mac ? 350 : 1000);
                }
                async Task Seq(string name, View start, int tabs, int back)
                {
                    Endpoint(start)?.BecomeFirstResponder();
                    await c.Settle(500);
                    pending.Clear();
                    var seq = new List<string> { $"start {Focused()}" };
                    for (var i = 0; i < tabs + back; i++)
                    {
                        // Before the key: the focus system's own focused item, if the platform has a focus system.
                        var fs = Endpoint(start)?.Window is { } w ? UIKit.UIFocusSystem.Create(w) : null;
                        var before = fs is null ? "no focus system" : $"focus system's item {Name(fs.FocusedItem)}";
                        await Key(i >= tabs);
                        seq.Add($"{(i >= tabs ? "⇧Tab" : "Tab")}→{Focused()} [{before}]{Drain()}");
                    }
                    log.Add($"{name}: {string.Join(", ", seq)}");
                }
                // Warm-up keys (the iPad's first can be lost), not compared.
                Endpoint(e1)?.BecomeFirstResponder();
                await c.Settle(400);
                await Key(false); await Key(false);
                await c.Settle(600);
                pending.Clear();
                await Seq("order e4 ws e3 e1 (e2 excluded), Tab ×5, ⇧Tab ×5", e4, 5, 5);
                await Seq("from e2 (excluded), Tab ×1", e2, 1, 0);
                await Seq("from e2 (excluded), ⇧Tab ×1", e2, 0, 1);
                await Seq("from the editor (not in the order), Tab ×1", editor, 1, 0);

                // Programmatic focus: none of it may be acted on.
                pending.Clear();
                e3.Focus(); await c.Settle(500); log.Add($"MAUI e3.Focus(): {Focused()}{Drain()}");
                Endpoint(e2)?.BecomeFirstResponder(); await c.Settle(500); log.Add($"e2 becomeFirstResponder: {Focused()}{Drain()}");
                e2.Unfocus(); await c.Settle(500); log.Add($"MAUI e2.Unfocus(): {Focused()}{Drain()}");
                Endpoint(e1)?.BecomeFirstResponder(); await c.Settle(300);
                Endpoint(e1)?.ResignFirstResponder(); await c.Settle(500); log.Add($"e1 resignFirstResponder: {Focused()}{Drain()}");
                // Navigation: a page pushed over it, then popped (UIKit restores focus?).
                c.Pages.Set(new ContentPage());
                await c.Settle(500);
                var nav = new NavigationPage(page);
                c.Pages.Set(nav);
                await c.Settle(1200);
                Endpoint(e3)?.BecomeFirstResponder(); await c.Settle(400); pending.Clear();
                await nav.PushAsync(new ContentPage { Content = new CEntry { Text = "pushed", AutomationId = "pushed" } }, false);
                await c.Settle(1200);
                log.Add($"a page pushed: focused {Focused()}{Drain()}");
                await nav.PopAsync(false);
                await c.Settle(1500);
                log.Add($"popped: focused {Focused()}{Drain()}");

                // The target removed between the refusal and the move: Tab from ws (UIKit proposes the editor, refused,
                // the move targets e3), e3 removed first: the move recomputes (e1).
                await Seq("before the removal, Tab ×1 from ws (positive control: refused, moved to e3)", ws, 1, 0);
                beforeMove = () => { row2.Remove(e3); beforeMove = null; };
                await Seq("e3 removed between the refusal and the move, Tab ×1 from ws", ws, 1, 0);
                log.Add($"  the hook ran: {beforeMove is null}");
                beforeMove = null;
                row2.Insert(0, e3);
                await c.Settle(600);
                // A page change between them: the move must be dropped.
                var pushedBetween = false;
                beforeMove = () => { beforeMove = null; pushedBetween = true; _ = nav.PushAsync(new ContentPage { Content = new CLabel { Text = "between" } }, false); };
                await Seq("a page pushed between the refusal and the move, Tab ×1 from ws", ws, 1, 0);
                log.Add($"  the hook ran: {pushedBetween}");
                beforeMove = null;
                await c.Settle(800);
                if (pushedBetween) await nav.PopAsync(false);
                await c.Settle(1200);
                // A shadow added live to a candidate (a wrapper inserted around its native).
                ws.Shadow = new Microsoft.Maui.Controls.Shadow { Radius = 4, Opacity = 0.5f, Brush = Brush.Black };
                e3.Shadow = new Microsoft.Maui.Controls.Shadow { Radius = 4, Opacity = 0.5f, Brush = Brush.Black };
                await c.Settle(800);
                log.Add($"ws and e3 wrapped: ws {DesktopPlatform.Attached(ws)}");
                await Seq("with ws and e3 wrapped live, Tab ×5 from e4", e4, 5, 0);
                // RTL, on a fresh page with the same order.
                stack.FlowDirection = FlowDirection.RightToLeft;
                c.Pages.Set(new ContentPage());
                await c.Settle(500);
                nav.PopToRootAsync(false).Wait(0);
                var rtlPage = page;
                page.Content = null;
                var rtl = new ProbeHostPage { Content = stack, ShouldUpdateFocus = page.ShouldUpdateFocus, DidUpdateFocus = page.DidUpdateFocus };
                page = rtl;
                c.Pages.Set(rtl);
                await c.Settle(1200);
                log.Add("RTL frames: " + string.Join(", ", named.Take(4).Select(n => $"{n.Name} {DesktopPlatform.Frame(n.View).X:0}")));
                await Seq("an RTL page, order e4 ws e3 e1, Tab ×4", e4, 4, 0);
                Check(log.Any(l => l.Contains("refused", StringComparison.Ordinal)), "the host refused and moved at least once (positive control)");
            }
            finally
            {
                restore();
            }
#else
            throw new SkipException("Apple's focus system only (I20 is Android's)");
#endif
        }
        finally
        {
            A11yDump("I19 Apple focus host", log);
        }
    }

    // ── I20: Android keys and presses ─────────────────────────────────────

    /// <summary>
    /// I20 (B2, B4, B5), Android, every input acknowledged before the next. (a) Tap and long press: a label with a tap and
    /// MAUI's long-press recognizer (the design's path) opening a popup; one with a tap and a native long click (revision
    /// 1's prototype); one with a drag source and MAUI's long press: a hold with no keys (callbacks by touch down-time, the
    /// popup shown), the popup dismissed, a later tap, an item chosen by keys, a context click. (b) Departure from an
    /// excluded view with MAUI's tap (MAUI's KeyPress): a listener of the prototype's added before and after MAUI
    /// re-subscribes; a page-level key dispatcher of the prototype's instead. (c) A non-default original next id on an
    /// excluded view (a second predecessor) neutralized and restored. (d) Wrapped entries (a shadow): which native takes
    /// focus, and the chain on the inner natives, with a wrapper added live.
    /// </summary>
    private static async Task DeskAndroidKeysAndPress(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
#if ANDROID
            var acks = System.IO.Path.Combine(Android.App.Application.Context.FilesDir!.AbsolutePath, "reactor-acks");
            if (System.IO.File.Exists(acks)) System.IO.File.Delete(acks);
            var activity = (Android.App.Activity)c.Window.Handler!.PlatformView!;
            async Task<bool> Ack(string op, params int[] args) => await DesktopPlatform.AndroidAcked(op, 20000, args);
            async Task<bool> TapAt(IView v) { var (x, y) = DesktopPlatform.ScreenPoint(v, DesktopPlatform.Frame(v).Center); return await Ack("TAP", x, y); }
            async Task<bool> HoldAt(IView v, int ms) { var (x, y) = DesktopPlatform.ScreenPoint(v, DesktopPlatform.Frame(v).Center); return await Ack("HOLD", x, y, ms); }

            // (a) Tap and long press.
            var events = new List<string>();
            var downs = new List<long>();
            string T() => downs.Count == 0 ? "-" : $"d{downs.Count}";
            void Observe(View v)
            {
                var native = (Android.Views.View)A11yPlatform.Outer(v)!;
                native.Touch += (_, e) =>
                {
                    if (e.Event?.Action == Android.Views.MotionEventActions.Down) downs.Add(e.Event.DownTime);
                };
            }
            AndroidX.AppCompat.Widget.PopupMenu? shown = null;
            void ShowPopup(View v, string who)
            {
                var native = (Android.Views.View)A11yPlatform.Outer(v)!;
                var popup = new AndroidX.AppCompat.Widget.PopupMenu(activity, native);
                popup.Menu!.Add(0, 1, 0, new Java.Lang.String($"{who} Copy"));
                popup.Menu.Add(0, 2, 1, new Java.Lang.String($"{who} Paste"));
                popup.MenuItemClick += (_, a) => events.Add($"{who}: item '{a.Item?.TitleFormatted}' ({T()})");
                popup.DismissEvent += (_, _) => events.Add($"{who}: popup dismissed ({T()})");
                popup.Show();
                shown = popup;
                events.Add($"{who}: popup shown ({T()})");
            }
            CLabel L(string text, string id, Microsoft.Maui.Graphics.Color color) => new() { Text = text, AutomationId = id, WidthRequest = 260, HeightRequest = 70, BackgroundColor = color };
            var a = L("tap + MAUI long press", "lpA", MColors.LightBlue);
            var b = L("tap + native long click", "lpB", MColors.LightGreen);
            var d = L("drag + MAUI long press", "lpD", MColors.LightYellow);
            var tapA = new TapGestureRecognizer(); tapA.Tapped += (_, _) => events.Add($"A: Tapped ({T()})"); a.GestureRecognizers.Add(tapA);
            var longA = new LongPressGestureRecognizer(); longA.LongPressed += (_, _) => { events.Add($"A: LongPressed ({T()})"); ShowPopup(a, "A"); }; a.GestureRecognizers.Add(longA);
            var tapB = new TapGestureRecognizer(); tapB.Tapped += (_, _) => events.Add($"B: Tapped ({T()})"); b.GestureRecognizers.Add(tapB);
            var dragD = new DragGestureRecognizer(); dragD.DragStarting += (_, _) => events.Add($"D: DragStarting ({T()})"); dragD.DropCompleted += (_, _) => events.Add($"D: DropCompleted ({T()})"); d.GestureRecognizers.Add(dragD);
            var longD = new LongPressGestureRecognizer(); longD.LongPressed += (_, _) => { events.Add($"D: LongPressed ({T()})"); ShowPopup(d, "D"); }; d.GestureRecognizers.Add(longD);
            c.ShowNative(new VerticalStackLayout { Padding = 20, Spacing = 24, Children = { a, b, d } });
            await Loaded<IView>(c, "lpD");
            await c.Settle(800);
            var nb = (Android.Views.View)A11yPlatform.Outer(b)!;
            nb.LongClick += (_, e) => { events.Add($"B: LongClick ({T()})"); ShowPopup(b, "B"); e.Handled = true; };
            foreach (var v in new View[] { a, b, d })
            {
                Observe(v);
                var native = (Android.Views.View)A11yPlatform.Outer(v)!;
                native.ContextClick += (_, e) => { events.Add($"{v.AutomationId}: ContextClick ({T()})"); e.Handled = true; };
            }
            log.Add($"attached: A {DesktopPlatform.Attached(a)}; B {DesktopPlatform.Attached(b)}; D {DesktopPlatform.Attached(d)}");
            async Task Case(string name, Func<Task<string>> act)
            {
                events.Clear();
                var how = await act();
                await c.Settle(900);
                var dismissed = false;
                if (shown is { } p) { p.Dismiss(); shown = null; dismissed = true; await c.Settle(400); }
                log.Add($"{name}: {how} → [{string.Join(", ", events)}]{(dismissed ? " (the popup dismissed by the fixture)" : "")}");
            }
            foreach (var v in new View[] { a, b, d })
            {
                var id = v.AutomationId;
                await Case($"{id}: a 1.5 s hold, no keys", async () => $"acked {await HoldAt(v, 1500)}");
                await Case($"{id}: a later tap", async () => $"acked {await TapAt(v)}");
                await Case($"{id}: a hold, then DPAD_DOWN and ENTER", async () =>
                {
                    var h = await HoldAt(v, 1500);
                    await c.Settle(500);
                    var k1 = await Ack("KEY", 20);
                    var k2 = await Ack("KEY", 66);
                    await c.Settle(600);
                    return $"acked {h},{k1},{k2}";
                });
                await Case($"{id}: performContextClick (what a mouse's secondary button triggers)", () =>
                {
                    var native = (Android.Views.View)A11yPlatform.Outer(v)!;
                    return Task.FromResult($"handled {native.PerformContextClick()}");
                });
                await Case($"{id}: an in-process secondary mouse click", () => DesktopPlatform.AndroidMouseClick(c.Window, DesktopPlatform.Frame(v).Center, secondary: true));
            }

            // (b)–(d) Keys: a page whose host is the prototype's key dispatcher.
            var focusLog = new List<string>();
            CEntry E(string id) => new() { Text = id, AutomationId = id, WidthRequest = 140 };
            var e1 = E("e1"); var e2 = E("e2"); var e3 = E("e3"); var e4 = E("e4"); var w5 = E("w5");
            var tap3 = new TapGestureRecognizer(); e3.GestureRecognizers.Add(tap3); // MAUI's KeyPress on e3
            var stack = new VerticalStackLayout { Padding = 20, Spacing = 10, Children = { new HorizontalStackLayout { Spacing = 10, Children = { e1, e2 } }, new HorizontalStackLayout { Spacing = 10, Children = { e3, e4 } }, w5 } };
            var page = new ProbeHostPage { Content = stack };
            var named = new (string, IView)[] { ("e1", e1), ("e2", e2), ("e3", e3), ("e4", e4), ("w5", w5) };
            c.Pages.Set(page);
            await Loaded<IView>(c, "w5");
            await c.Settle(800);
            log.Add($"the page's host is the prototype's: {page.HostAttached}");
            Android.Views.View N(View v) => (Android.Views.View)v.Handler!.PlatformView!;
            Android.Views.View Outer(View v) => (Android.Views.View)A11yPlatform.Outer(v)!;
            void Ids() { foreach (var v in new[] { e1, e2, e3, e4, w5 }) if (N(v).Id == Android.Views.View.NoId) N(v).Id = Android.Views.View.GenerateViewId(); }
            Ids();
            activity.Window!.DecorView.ViewTreeObserver!.GlobalFocusChange += (_, f) =>
                focusLog.Add($"{DesktopPlatform.Focused(c.Window, named)}");
            // Tab through an acknowledged key, ⇧Tab through an acknowledged key combination. e3 carries MAUI's tap, which
            // takes its touches (a touch doesn't focus it): the excluded view is focused by code.
            async Task Press(bool shift)
            {
                if (!shift) await Ack("KEY", 61);
                else await Ack("COMBO", 59, 61);
            }
            async Task Seq2(string name, View start, int tabs, int back, bool touch = false)
            {
                if (touch) { await TapAt(start); await c.Settle(700); }
                else { start.Focus(); await c.Settle(500); }
                var seq = new List<string> { "start " + DesktopPlatform.Focused(c.Window, named) };
                for (var i = 0; i < tabs + back; i++)
                {
                    focusLog.Clear();
                    var shift = i >= tabs;
                    await Press(shift);
                    await c.Settle(500);
                    seq.Add($"{(shift ? "⇧Tab" : "Tab")}→{DesktopPlatform.Focused(c.Window, named)} ({focusLog.Count} focus changes)");
                }
                log.Add($"{name}: {string.Join(", ", seq)}");
            }
            // The cycle e4 → e2 → e1 → w5 → e4 (e3 excluded; reading order differs).
            void Cycle() { N(e4).NextFocusForwardId = N(e2).Id; N(e2).NextFocusForwardId = N(e1).Id; N(e1).NextFocusForwardId = N(w5).Id; N(w5).NextFocusForwardId = N(e4).Id; N(e3).NextFocusForwardId = Android.Views.View.NoId; }
            Cycle();
            await Seq2("the cycle e4 e2 e1 w5 (e3 excluded), Tab ×4 and ⇧Tab ×4 from e4", e4, 4, 4);
            await Seq2("from e3 (excluded, MAUI's tap) focused by code, no Reactor handling: Tab", e3, 1, 0);
            // A listener of the prototype's on e3, added after MAUI's KeyPress.
            var listened = new List<string>();
            void OnKey(object? s, Android.Views.View.KeyEventArgs e)
            {
                if (e.KeyCode != Android.Views.Keycode.Tab || e.Event?.Action != Android.Views.KeyEventActions.Down) return;
                listened.Add(e.Event.IsShiftPressed ? "⇧Tab" : "Tab");
                (e.Event.IsShiftPressed ? N(e4) : N(e2)).RequestFocus(); // by tree position: e3 sits between e2 and e4
                e.Handled = true;
            }
            N(e3).KeyPress += OnKey;
            await Seq2("the prototype's listener on e3 added after MAUI's: Tab from e3", e3, 1, 0);
            await Seq2("the same, ⇧Tab", e3, 0, 1);
            // MAUI re-subscribes its KeyPress (a recognizer added): now after the prototype's.
            e3.GestureRecognizers.Add(new TapGestureRecognizer { NumberOfTapsRequired = 2 });
            await c.Settle(500);
            await Seq2("after MAUI re-subscribed (its handler now last): Tab from e3", e3, 1, 0);
            log.Add($"  the listener saw [{string.Join(", ", listened)}]");
            N(e3).KeyPress -= OnKey;
            // The page-level dispatcher of the prototype's instead: Tab and ⇧Tab from an excluded focused view.
            var dispatched = new List<string>();
            page.DispatchKey = o =>
            {
                var k = (Android.Views.KeyEvent)o;
                if (k.KeyCode != Android.Views.Keycode.Tab) return false;
                var focused = activity.CurrentFocus;
                if (!ReferenceEquals(focused, N(e3))) return false;
                if (k.Action == Android.Views.KeyEventActions.Down)
                {
                    dispatched.Add(k.IsShiftPressed ? "⇧Tab" : "Tab");
                    (k.IsShiftPressed ? N(e4) : N(e2)).RequestFocus();
                }
                return true;
            };
            await Seq2("the prototype's page dispatcher: Tab from e3 (MAUI's KeyPress still on e3)", e3, 1, 0);
            await Seq2("the same, ⇧Tab", e3, 0, 1);
            await Seq2("the dispatcher doesn't touch the cycle: Tab ×2 from e4", e4, 2, 0);
            log.Add($"  the dispatcher consumed [{string.Join(", ", dispatched)}]");
            page.DispatchKey = null;

            // (c) A non-default original next id on the excluded view: e3 → e1 (a second predecessor of e1).
            N(e3).NextFocusForwardId = N(e1).Id;
            var original = N(e3).NextFocusForwardId;
            await Seq2("e3's original next is e1 (inside the cycle): ⇧Tab ×2 from w5", w5, 0, 2);
            N(e3).NextFocusForwardId = Android.Views.View.NoId; // neutralized while the page owns navigation
            await Seq2("e3's next neutralized: ⇧Tab ×2 from w5", w5, 0, 2);
            N(e3).NextFocusForwardId = original; // the final release restores it
            log.Add($"  restored: e3's next {(N(e3).NextFocusForwardId == N(e1).Id ? "is e1 again" : "differs")}");

            // (d) Wrapped entries: a shadow on w5 (inner and outer natives), live.
            log.Add($"w5 before: inner {N(w5).GetType().Name} #{N(w5).Id}, outer {Outer(w5).GetType().Name}");
            w5.Shadow = new Microsoft.Maui.Controls.Shadow { Radius = 4, Opacity = 0.5f, Brush = Brush.Black };
            await c.Settle(800);
            log.Add($"w5 wrapped live: inner {N(w5).GetType().Name} #{N(w5).Id} next {N(w5).NextFocusForwardId}, outer {Outer(w5).GetType().Name} #{Outer(w5).Id}; e1's next still {N(e1).NextFocusForwardId} (w5 inner {N(w5).Id})");
            await Seq2("w5 wrapped: Tab ×4 from e4 (the chain on inner natives)", e4, 4, 0);
            await TapAt(w5);
            await c.Settle(600);
            log.Add($"a touch on wrapped w5 focuses: {activity.CurrentFocus?.GetType().Name} (inner {ReferenceEquals(activity.CurrentFocus, N(w5))}, outer {ReferenceEquals(activity.CurrentFocus, Outer(w5))})");
            Check(log.Any(l => l.Contains("Tab→e2", StringComparison.Ordinal)), "a Tab followed the cycle (positive control)");
#else
            throw new SkipException("Android only");
#endif
        }
        finally
        {
            A11yDump("I20 Android keys and presses", log);
        }
    }

    // ── I21: a context menu beside Reactor's drag source ──────────────────

    /// <summary>
    /// I21: Reactor labels with Reactor's own `.OnDragStart` (4e-1's sessions and lease) and a prototype context-menu
    /// interaction, and a Reactor drop target. A fresh source per case (S1 refuses a second lift of a source whose drag is
    /// live, so a leaked session would confound the next case). A test-only trace of UIKit's drag side: optional selectors
    /// MAUI's drag delegate doesn't implement are added to its class (lift animation and its completion position, the
    /// session's beginning, an item's cancel animation), and its `willEnd`/`didEnd` are wrapped to log, then call MAUI's.
    /// Cases: a hold without a menu (the control); a hold with the menu, dismissed programmatically and by a real tap
    /// outside; a long-press drag dropped on the target; a retained native UIAction invoked after its view's removal.
    /// </summary>
    private static async Task DeskMenuAndDrag(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
#if IOS || MACCATALYST
            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst || !DesktopPlatform.HostIos) throw new SkipException("the iPhone and iPad with the host driver");
            var token = new IxToken("t");
            var sources = new[] { "md0", "md1", "md2", "md3", "md4", "md5" };
            Element Tree() => VStack(12,
                HStack(10, sources.Take(3).Select(id => (Element)Label(id).AutomationId(id).Width(100).Height(70).BackgroundColor(MColors.LightBlue)
                    .OnDragStart(() => { events.Add($"{id} DragStarting"); return token; }, onEnd: e => events.Add($"{id} onEnd {e.CompletedOperation} cancelled {e.WasCancelled}"))).ToArray()),
                HStack(10, sources.Skip(3).Select(id => (Element)Label(id).AutomationId(id).Width(100).Height(70).BackgroundColor(MColors.LightBlue)
                    .OnDragStart(() => { events.Add($"{id} DragStarting"); return token; }, onEnd: e => events.Add($"{id} onEnd {e.CompletedOperation} cancelled {e.WasCancelled}"))).ToArray()),
                Label("target").AutomationId("mdt").Width(320).Height(90).BackgroundColor(MColors.LightGreen)
                    .OnDrop(_ => events.Add("dropped")),
                Label("plain").AutomationId("mdp").Width(320).Height(120)).Padding(20);
            // The trace's selectors go on MAUI's delegate class before the measured views' interactions exist.
            c.Show(VStack(Label("warm").AutomationId("mdw").OnDragStart(() => token)), MauiHandlers.CreateRegistry());
            var warm = (View)await Loaded<IView>(c, "mdw");
            var mauiDelegate = ((UIKit.UIView)A11yPlatform.Outer(warm)!).Interactions.OfType<UIKit.UIDragInteraction>().First().Delegate;
            log.Add($"MAUI's drag delegate: {mauiDelegate?.GetType().Name}; trace installed: {InstallDragTrace(object_getClass(((Foundation.NSObject)mauiDelegate!).Handle))}");
            s_dragTrace = events;
            c.Show(Tree(), MauiHandlers.CreateRegistry());
            var views = new Dictionary<string, View>();
            foreach (var id in sources) views[id] = (View)await Loaded<IView>(c, id);
            var target = c.ById<IView>("mdt");
            var plain = c.ById<IView>("mdp");
            await c.Settle(600);
            // A touch watcher of the prototype's on every source (B, a candidate end signal): never recognizes, cancels
            // nothing, recognizes alongside everything; logs its touches' began, ended and cancelled.
            // What Reactor could read at those moments (candidate signals for "the drag never began"): the window observer's
            // accepted drop sessions (4e-1's V4 observer, by reflection) and the live session's native drag session.
            var observerType = typeof(DragSessions).Assembly.GetTypes().First(t => t.Name == "WindowDropObserver");
            var windows = observerType.GetField("Windows", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
            var uiWindow = (UIKit.UIWindow)c.Window.Handler!.PlatformView!;
            string Sample(string id)
            {
                var args = new object?[] { uiWindow, null };
                var found = (bool)windows.GetType().GetMethod("TryGetValue")!.Invoke(windows, args)!;
                var accepted = "no observer";
                if (found && args[1] is { } installed)
                {
                    var observer = installed.GetType().GetProperty("Observer")!.GetValue(installed)!;
                    var set = observer.GetType().GetField("_accepted", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(observer)!;
                    accepted = $"observer accepted {set.GetType().GetProperty("Count")!.GetValue(set)}";
                }
                var session = DragSessions.Active.FirstOrDefault(x => x.Source == views[id]);
                var native = (session?.NativeKey as NativeIdentity)?.Native is Foundation.NSObject peer ? ObjCRuntime.Runtime.GetINativeObject<UIKit.IUIDragSession>(peer.Handle, false) : null;
                var where = native is null ? "no native session" : $"native items {native.Items.Length}, at {native.LocationInView(uiWindow).X:0},{native.LocationInView(uiWindow).Y:0}";
                return $" ({accepted}; {where})";
            }
            foreach (var id in sources)
            {
                var watch = new TouchWatch(id, events) { Sample = () => Sample(id) };
                ((UIKit.UIView)A11yPlatform.Outer(views[id])!).AddGestureRecognizer(watch);
            }
            var protos = new Dictionary<string, (ProtoContextMenu Proto, UIKit.UIContextMenuInteraction Interaction)>();
            foreach (var id in sources.Skip(1).Take(4))
            {
                var proto = new ProtoContextMenu(events) { Records = [("Menu Copy", null)], Name = id, OnWillEnd = () => Sample(id) };
                var interaction = new UIKit.UIContextMenuInteraction(proto);
                ((UIKit.UIView)A11yPlatform.Outer(views[id])!).AddInteraction(interaction);
                protos[id] = (proto, interaction);
            }
            s_liftSample = () => string.Join("", sources.Where(id => DragSessions.Active.Any(x => x.Source == views[id])).Select(id => $" {id}:{Sample(id)}"));
            string State(string id) => $"sessions {DragSessions.Active.Count(x => x.Source == views[id])}, lease {(DragSessions.LeaseOf(views[id]) is { } l ? $"held ({l.Count})" : "none")}";
            async Task Case(string id, string name, Func<Task<string>> act)
            {
                events.Clear();
                var how = await act();
                await c.Settle(3000);
                log.Add($"{id} {name}: {how} → [{string.Join(", ", events)}]; after 3 s: {State(id)}");
            }
            await Case("md0", "a hold without a menu (control), released without movement", async () =>
            {
                DesktopPlatform.HostHold(views["md0"], DeskCenter(views["md0"]), 1500);
                await c.Settle(2500);
                return "held";
            });
            await Case("md1", "a hold with the menu, dismissed programmatically", async () =>
            {
                DesktopPlatform.HostHold(views["md1"], DeskCenter(views["md1"]), 1500);
                await c.Settle(2500);
                var during = State("md1");
                protos["md1"].Interaction.DismissMenu();
                await c.Settle(1500);
                return $"during the menu: {during}";
            });
            await Case("md2", "a hold with the menu, dismissed by a real tap outside", async () =>
            {
                DesktopPlatform.HostHold(views["md2"], DeskCenter(views["md2"]), 1500);
                await c.Settle(2500);
                var during = State("md2");
                DesktopPlatform.HostTap(plain, DeskCenter(plain));
                await c.Settle(1500);
                return $"during the menu: {during}";
            });
            await Case("md3", "a hold with the menu, its item chosen by a real tap", async () =>
            {
                DesktopPlatform.HostHold(views["md3"], DeskCenter(views["md3"]), 1500);
                await c.Settle(2500);
                var row = PresentedMenuRow("Menu Copy");
                if (row is { } r) DesktopPlatform.HostTap(views["md3"], new Point(r.X + r.Width / 2, r.Y + r.Height / 2));
                await c.Settle(1500);
                return $"row {(row is null ? "not found" : "tapped")}";
            });
            await Case("md4", "a long-press drag dropped on the target (the menu shown first)", async () =>
            {
                DesktopPlatform.HostLongDrag(views["md4"], DeskCenter(views["md4"]), DeskCenter(target), 1200, 900);
                await c.Settle(3000);
                return "long drag";
            });
            await Case("md5", "a long-press drag without a menu dropped on the target (positive control)", async () =>
            {
                DesktopPlatform.HostLongDrag(views["md5"], DeskCenter(views["md5"]), DeskCenter(target), 1200, 900);
                await c.Settle(3000);
                return "long drag";
            });
            await c.Settle(8000);
            log.Add("after 8 s more: " + string.Join("; ", sources.Select(id => $"{id} {State(id)}")));
            // A retained native action, invoked after its view's removal (no menu shown).
            
            DesktopPlatform.HostHold(views["md3"], DeskCenter(views["md3"]), 1500);
            await c.Settle(2500);
            var built = protos["md3"].Proto.LastMenu;
            protos["md3"].Interaction.DismissMenu();
            await c.Settle(800);
            sources = ["md0"];
            c.Render(Tree());
            protos["md3"].Proto.Epoch++;
            await c.Settle(800);
            events.Clear();
            var action = built?.Children.OfType<UIKit.UIAction>().FirstOrDefault();
            var sel = new ObjCRuntime.Selector("performWithSender:target:");
            var responds = action?.RespondsToSelector(sel) ?? false;
            if (action is not null && responds) SendPerform(action.Handle, sel.Handle, IntPtr.Zero, IntPtr.Zero);
            await c.Settle(500);
            log.Add($"a retained UIAction ('{action?.Title}') invoked natively after the view's removal (responds to performWithSender:target: {responds}) → [{string.Join(", ", events.Where(e => !e.StartsWith("drag:", StringComparison.Ordinal)))}]");
            Check(log.Any(l => l.StartsWith("md5", StringComparison.Ordinal) && l.Contains("md5 onEnd")), "a drag without a menu ended with onEnd (positive control)");
#else
            throw new SkipException("UIKit only");
#endif
        }
        finally
        {
#if IOS || MACCATALYST
            s_dragTrace = null;
            s_liftSample = null;
#endif
            A11yDump("I21 menu and drag", log);
        }
    }

#if IOS || MACCATALYST
    private sealed class TouchWatch : UIKit.UIGestureRecognizer
    {
        private readonly string _id;
        private readonly List<string> _events;
        public Func<string>? Sample;

        public TouchWatch(string id, List<string> events)
        {
            _id = id;
            _events = events;
            CancelsTouchesInView = false;
            DelaysTouchesBegan = false;
            DelaysTouchesEnded = false;
            ShouldRecognizeSimultaneously = (_, _) => true;
        }

        public override void TouchesBegan(Foundation.NSSet touches, UIKit.UIEvent evt) { base.TouchesBegan(touches, evt); _events.Add($"{_id} touch began @{s_traceClock.ElapsedMilliseconds % 100000}"); }
        public override void TouchesEnded(Foundation.NSSet touches, UIKit.UIEvent evt) { base.TouchesEnded(touches, evt); _events.Add($"{_id} touch ended @{s_traceClock.ElapsedMilliseconds % 100000}{Sample?.Invoke()}"); State = UIKit.UIGestureRecognizerState.Failed; }
        public override void TouchesCancelled(Foundation.NSSet touches, UIKit.UIEvent evt) { base.TouchesCancelled(touches, evt); _events.Add($"{_id} touch cancelled @{s_traceClock.ElapsedMilliseconds % 100000}{Sample?.Invoke()}"); State = UIKit.UIGestureRecognizerState.Failed; }
    }

    private static List<string>? s_dragTrace;
    private static Func<string>? s_liftSample;
    private static IntPtr s_origWillEnd, s_origDidEnd;
    private static bool s_traceInstalled;
    private static readonly System.Diagnostics.Stopwatch s_traceClock = System.Diagnostics.Stopwatch.StartNew();

    [DllImport("/usr/lib/libobjc.dylib")] private static extern IntPtr class_getInstanceMethod(IntPtr cls, IntPtr name);
    [DllImport("/usr/lib/libobjc.dylib")] private static extern IntPtr method_setImplementation(IntPtr method, IntPtr imp);

    private static void DragTraceAdd(string what) => s_dragTrace?.Add($"drag: {what} @{s_traceClock.ElapsedMilliseconds % 100000}");

    private static string TraceInstalled(bool added, string sel) => added ? sel : $"{sel} (not added)";

    private static unsafe string InstallDragTrace(IntPtr cls)
    {
        if (s_traceInstalled) return "already";
        s_traceInstalled = true;
        var parts = new List<string>
        {
            TraceInstalled(class_addMethod(cls, sel_registerName("dragInteraction:willAnimateLiftWithAnimator:session:"), (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)&TraceLift, "v@:@@@") != 0, "willAnimateLift"),
            TraceInstalled(class_addMethod(cls, sel_registerName("dragInteraction:sessionWillBegin:"), (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)&TraceBegin, "v@:@@") != 0, "sessionWillBegin"),
            TraceInstalled(class_addMethod(cls, sel_registerName("dragInteraction:item:willAnimateCancelWithAnimator:"), (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, IntPtr, void>)&TraceCancel, "v@:@@@") != 0, "willAnimateCancel"),
        };
        var willEnd = class_getInstanceMethod(cls, sel_registerName("dragInteraction:session:willEndWithOperation:"));
        var didEnd = class_getInstanceMethod(cls, sel_registerName("dragInteraction:session:didEndWithOperation:"));
        if (willEnd != IntPtr.Zero) { s_origWillEnd = method_setImplementation(willEnd, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, nuint, void>)&TraceWillEnd); parts.Add("willEnd wrapped"); }
        if (didEnd != IntPtr.Zero) { s_origDidEnd = method_setImplementation(didEnd, (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, nuint, void>)&TraceDidEnd); parts.Add("didEnd wrapped"); }
        return string.Join(", ", parts);
    }

    [UnmanagedCallersOnly]
    private static void TraceLift(IntPtr self, IntPtr sel, IntPtr interaction, IntPtr animator, IntPtr session)
    {
        DragTraceAdd("willAnimateLift");
        if (ObjCRuntime.Runtime.GetINativeObject<UIKit.IUIDragAnimating>(animator, false) is { } a)
            a.AddCompletion(position => DragTraceAdd($"lift completed at {position}{s_liftSample?.Invoke()}"));
    }

    [UnmanagedCallersOnly]
    private static void TraceBegin(IntPtr self, IntPtr sel, IntPtr interaction, IntPtr session) => DragTraceAdd("sessionWillBegin");

    [UnmanagedCallersOnly]
    private static void TraceCancel(IntPtr self, IntPtr sel, IntPtr interaction, IntPtr item, IntPtr animator) => DragTraceAdd("item willAnimateCancel");

    [UnmanagedCallersOnly]
    private static unsafe void TraceWillEnd(IntPtr self, IntPtr sel, IntPtr interaction, IntPtr session, nuint operation)
    {
        DragTraceAdd($"willEnd {(UIKit.UIDropOperation)operation}");
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, nuint, void>)s_origWillEnd)(self, sel, interaction, session, operation);
    }

    [UnmanagedCallersOnly]
    private static unsafe void TraceDidEnd(IntPtr self, IntPtr sel, IntPtr interaction, IntPtr session, nuint operation)
    {
        DragTraceAdd($"didEnd {(UIKit.UIDropOperation)operation}");
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, nuint, void>)s_origDidEnd)(self, sel, interaction, session, operation);
    }
#endif
}
