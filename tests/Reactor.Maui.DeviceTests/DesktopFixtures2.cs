using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 906 §7.6 (4e-2), device: context menus, the lift that never becomes a drag (DL), the menu bar and accelerators,
// tooltips and the keyboard order, through Reactor's modifiers. Every zero or no-match check is paired with a positive
// control in the same fixture; no assertion retries. Manual evidence is printed PENDING-MANUAL and never counts as a pass.
// Filter: REACTOR_DEVICE_TEST_FILTER=Desktop_.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> Desktop2Fixtures() =>
    [
        .. new[] { "controls", "direct" }.SelectMany(r => new Fixture[]
        {
            new($"Desktop_ContextMenu_Apple [{r}]", c => DkContextMenuApple(c, r), 300),
            new($"Desktop_ToolTip_Readback [{r}]", c => DkToolTip(c, r), 90),
        }),
        new("Desktop_DragLift_Apple", DkDragLift, 420),
        new("Desktop_ContextMenu_Android", DkContextMenuAndroid, 300),
        new("Desktop_MenuBar_Lifecycles", DkMenuBar, 300),
        new("Desktop_TabOrder_Apple", DkTabOrderApple, 300),
        new("Desktop_TabOrder_iPad", DkTabOrderPad, 200),
        new("Desktop_TabOrder_Android", DkTabOrderAndroid, 400),
        new("Characterize_SearchBar_HardwareKeys_Android", CharacterizeSearchBarHardwareKeys, 120, OnDemand: true),
    ];

    /// <summary>
    /// Plain MAUI (no Reactor): a SearchBar typed into with hardware keys, as Desktop_TabOrder_Android's search views are
    /// (the flake ledger, round 4). AppCompat's SearchView submits on Enter's press and again on its release, so MAUI
    /// raises SearchButtonPressed twice when both reach the editor in order, and once when the keyboard app (IME) took the
    /// press and sent it on after the release. Run it on a freshly booted emulator to see the keyboard app do that.
    /// </summary>
    private static async Task CharacterizeSearchBarHardwareKeys(FixtureContext c)
    {
#if ANDROID
        var acks = System.IO.Path.Combine(Android.App.Application.Context.FilesDir!.AbsolutePath, "reactor-acks");
        if (System.IO.File.Exists(acks)) System.IO.File.Delete(acks);
        var inOrder = 0;
        for (var round = 0; round < 3; round++)
        {
            var typed = new List<string>();
            var submitted = new List<string>();
            var bar = new Microsoft.Maui.Controls.SearchBar { WidthRequest = 220 };
            bar.TextChanged += (_, e) => typed.Add(e.NewTextValue ?? "");
            bar.SearchButtonPressed += (_, _) => submitted.Add(bar.Text ?? "");
            var page = new Microsoft.Maui.Controls.ContentPage { Content = new Microsoft.Maui.Controls.VerticalStackLayout { Padding = 20, Children = { bar } } };
            c.Pages.Set(page);
            await c.WaitFor(() => c.Window.Page == page && page.IsLoaded && bar.Handler?.PlatformView is not null, "the plain page");
            await c.Settle(800);
            static Android.Widget.EditText? Editor(Android.Views.View v)
            {
                if (v is Android.Widget.EditText e) return e;
                if (v is Android.Views.ViewGroup g)
                    for (var i = 0; i < g.ChildCount; i++)
                        if (g.GetChildAt(i) is { } child && Editor(child) is { } found) return found;
                return null;
            }
            var editor = Editor((Android.Views.View)bar.Handler!.PlatformView!)!;
            editor.RequestFocus();
            await c.Settle(400);
            async Task<bool> Type(int code, string expect)
            {
                await DesktopPlatform.AndroidKey("KEY", code);
                for (var waited = 0; editor.Text != expect && waited < 5000; waited += 50) await c.Settle(50);
                return editor.Text == expect;
            }
            if (!await Type(29, "a") || !await Type(30, "ab"))
            {
                Note($"round {round}: the keyboard app hadn't committed the letters 5 s after their keys: query '{editor.Text}', typed [{string.Join(", ", typed)}]");
                continue;
            }
            await c.Settle(500);
            string? atPress = null;
            DesktopPlatform.AndroidKeyObserver = e =>
            {
                if (e.KeyCode == Android.Views.Keycode.Enter && e.Action == Android.Views.KeyEventActions.Down) atPress ??= editor.Text;
            };
            AndroidKeyDelivery enter;
            try
            {
                enter = await DesktopPlatform.AndroidKey("KEY", 66);
            }
            finally
            {
                DesktopPlatform.AndroidKeyObserver = null;
            }
            await c.Settle(600);
            var ordered = enter.Reached && !enter.ReleaseFirst && atPress == "ab";
            if (ordered) inOrder++;
            Note($"round {round}: Enter reached {enter.Reached}, release first {enter.ReleaseFirst}, "
                + $"+{enter.LateMs:0} ms, query at the press '{atPress}'; typed [{string.Join(", ", typed)}]; submitted [{string.Join(", ", submitted)}]");
            if (ordered)
                Check(submitted.Count == 2 && submitted.All(q => q == "ab"), $"round {round}: Enter's press and release in order submit 'ab' twice (AppCompat submits on both)");
            else if (enter.Reached && enter.ReleaseFirst)
                Check(submitted.Count == 1, $"round {round}: a press sent on after its release submits once");
        }
        Note($"rounds with Enter passed straight through: {inOrder} of 3");
#else
        await Task.CompletedTask;
        throw new SkipException("Android's keyboard app");
#endif
    }

    // ── Context menus on Apple (CX1–CX4, CX6) ──────────────────────────────

    private static async Task DkContextMenuApple(FixtureContext c, string r)
    {
        var log = new List<string>();
        try
        {
#if IOS || MACCATALYST
            var mac = DeviceInfo.Platform == DevicePlatform.MacCatalyst;
            if (!mac && !DesktopPlatform.HostIos) throw new SkipException("the iPhone and iPad need the host driver");
            {
                // CX1: a view with only a flyout carries Reactor's interaction; a direct one stays direct (the cases below add
                // a pointer, which needs a Controls view).
                var pureShadow = false;
                var pureFlyout = true;
                Element PureTree()
                {
                    var label = Label("pure").AutomationId("cmpure").Width(220).Height(50)
                        .WithContextFlyout(pureFlyout ? MenuItems(MenuItem("Copy", static () => { })) : null);
                    if (pureShadow) label = label.Shadow(new Microsoft.Maui.Controls.Shadow { Radius = 4, Opacity = 0.5f, Brush = Brush.Black });
                    return VStack(20, label).Padding(30);
                }
                c.Show(PureTree(), IxRegistry(r));
                var pure = await Loaded<IView>(c, "cmpure");
                await c.Settle(500);
                var pureInteractions = (A11yPlatform.Outer(pure) as UIKit.UIView)?.Interactions.Select(i => i.GetType().Name).ToList() ?? [];
                log.Add($"a direct view with only a flyout: {pure.GetType().Name}; interactions [{string.Join(", ", pureInteractions)}]; {DesktopPlatform.Attached(pure)}; handler {pure.Handler?.GetType().Name}, container {pure.Handler?.ContainerView?.GetType().Name}; state {StateLine()}");
                string StateLine()
                {
                    if (Desktop.StateOf(pure) is not { } st) return "none";
                    var on = st.Menu?.Native?.GetType().GetField("_on", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(st.Menu.Native);
                    return $"menu {st.Menu is not null}, native {st.Menu?.Native?.GetType().Name}, on {on?.GetType().Name ?? "null"}, retired {st.Menu?.Retired}";
                }
                Check((pure is DirectView) == (r == "direct") && pureInteractions.Contains(nameof(UIKit.UIContextMenuInteraction)), "the registry's own view carries Reactor's interaction (CX1)");
                var before = ContextMenuHost.Presentations;
                string shownPure;
                if (mac)
                {
                    var menus = new List<string>();
                    using (DesktopPlatform.MacWatchMenus(menus, null))
                    {
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightDown, DeskCenter(pure));
                        await Task.Delay(80);
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightUp, DeskCenter(pure));
                        await c.Settle(1200);
                    }
                    shownPure = string.Join(" | ", menus);
                }
                else
                {
                    DesktopPlatform.HostHold(pure, DeskCenter(pure), 1500);
                    await c.Settle(2500);
                    shownPure = PresentedMenuRow("Copy") is not null ? "Copy" : "none";
                }
                log.Add($"  presented: {shownPure}; presentations +{ContextMenuHost.Presentations - before}");
                Check(shownPure.Contains("Copy", StringComparison.Ordinal), "the direct view's menu presents");
                (A11yPlatform.Outer(pure) as UIKit.UIView)?.Interactions.OfType<UIKit.UIContextMenuInteraction>().FirstOrDefault()?.DismissMenu();
                await c.Settle(900);

                // CX3 (the Controls registry: a shadow there keeps the view and adds a wrapper; a direct view becomes a
                // Controls one): a wrapper added live, then the flyout cleared: the interaction leaves the anchor it was added to.
                if (r == "controls")
                {
                var anchor = A11yPlatform.Outer(pure) as UIKit.UIView;
                pureShadow = true;
                c.Render(PureTree());
                await c.Settle(600);
                var wrapper = A11yPlatform.Outer(pure) as UIKit.UIView;
                var beforeClear = anchor?.Interactions.OfType<UIKit.UIContextMenuInteraction>().Count() ?? -1;
                pureFlyout = false;
                c.Render(PureTree());
                await c.Settle(600);
                var anchorAfter = anchor?.Interactions.OfType<UIKit.UIContextMenuInteraction>().Count() ?? -1;
                var wrapperAfter = wrapper?.Interactions.OfType<UIKit.UIContextMenuInteraction>().Count() ?? -1;
                log.Add($"  wrapped live ({wrapper?.GetType().Name} over {anchor?.GetType().Name}): on the anchor {beforeClear} → {anchorAfter} after the clear; on the wrapper {wrapperAfter}");
                Check(!ReferenceEquals(anchor, wrapper) && beforeClear == 1, "the wrapper came, the interaction still on its anchor (positive control)");
                Check(anchorAfter == 0 && wrapperAfter == 0, "the clear removed the interaction from the anchor it was added to (CX3)");
                }
            }
            var runs = new List<string>();
            var presses = new List<string>();
            var clicks = 0;
            var forwarded = ContextMenuSeams.ForwardedPresses;
            MenuFlyoutContentElement? flyout = MenuItems(MenuItem("Copy", () => runs.Add("Copy")), MenuSeparator(),
                MenuSubItem("File", MenuItem("Open", () => runs.Add("Open"))), MenuSubItem("42", MenuItem("Answer", () => runs.Add("Answer"))));
            var show = true;
            Element Tree() => VStack(20, show
                ? Label("menu").AutomationId("cm").Width(220).Height(70).BackgroundColor(MColors.LightBlue).WithContextFlyout(flyout)
                    .OnPointerPressed((_, e) => presses.Add($"{e.Button}"))
                : null).Padding(30);
            c.Show(Tree(), IxRegistry(r));
            var view = await Loaded<IView>(c, "cm");
            await c.Settle(600);
            log.Add($"registry {r}: {view.GetType().Name}; interactions {DesktopPlatform.Attached(view)}");
            Check(view is not DirectView || r == "direct", "the registry's own view");
            var menuInteraction = () => (A11yPlatform.Outer(view) as UIKit.UIView)?.Interactions.OfType<UIKit.UIContextMenuInteraction>().FirstOrDefault();
            Check(menuInteraction() is not null, "Reactor's interaction is on the anchor (positive control)");

            async Task<string> Present()
            {
                if (mac)
                {
                    var menus = new List<string>();
                    using (DesktopPlatform.MacWatchMenus(menus, null))
                    {
                        clicks++;
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightDown, DeskCenter(view));
                        await Task.Delay(80);
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightUp, DeskCenter(view));
                        await c.Settle(1200);
                    }
                    return string.Join(" | ", menus);
                }
                DesktopPlatform.HostHold(view, DeskCenter(view), 1500);
                await c.Settle(2500);
                // iOS 27's menu views have no telling class name: the rows are found by their labels (I16).
                return string.Join(" | ", new[] { "Copy", "File", "Paste", "42", "Open", "Answer" }.Where(t => PresentedMenuRow(t) is not null));
            }
            async Task<string> Perform(string title)
            {
                if (mac)
                {
                    var menus = new List<string>();
                    using (DesktopPlatform.MacWatchMenus(menus, title))
                    {
                        clicks++;
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightDown, DeskCenter(view));
                        await Task.Delay(80);
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightUp, DeskCenter(view));
                        await c.Settle(1500);
                    }
                    return string.Join(" | ", menus);
                }
                DesktopPlatform.HostHold(view, DeskCenter(view), 1500);
                await c.Settle(2500);
                if (PresentedMenuRow(title) is not { } row) return $"row '{title}' not found";
                DesktopPlatform.HostTap(view, new Point(row.X + row.Width / 2, row.Y + row.Height / 2));
                await c.Settle(1500);
                return $"tapped '{title}'";
            }
            async Task Dismiss()
            {
                menuInteraction()?.DismissMenu();
                await c.Settle(900);
            }

            var builds = ContextMenuHost.Presentations;
            var shown = await Present();
            log.Add($"present: {shown}; presentations +{ContextMenuHost.Presentations - builds}; presses [{string.Join(", ", presses)}]");
            Check(ContextMenuHost.Presentations > builds, "a presentation was built from the records (positive control)");
            Check(shown.Contains("Copy", StringComparison.Ordinal), "the menu shows Copy");
            Check(shown.Contains("File", StringComparison.Ordinal) && shown.Contains("42", StringComparison.Ordinal),
                "sub-menus titled File and 42 present (I16a's crash and identifier parse on MAUI's path)");
            if (mac) Check(presses.Contains("Secondary"), "the secondary press and the menu both happen, the press first (CX6)");
            // An item inside each sub-menu, performed natively from the presented menu (its own action, bound to its record).
            var presented = ContextMenuSeams.LastMenu as UIKit.UIMenu;
            UIKit.UIAction? Inside(string sub) => presented is null ? null : Flatten(presented).OfType<UIKit.UIMenu>()
                .FirstOrDefault(m => m.Title == sub)?.Children.OfType<UIKit.UIAction>().FirstOrDefault();
            static IEnumerable<UIKit.UIMenuElement> Flatten(UIKit.UIMenu menu)
            {
                foreach (var child in menu.Children)
                {
                    yield return child;
                    if (child is UIKit.UIMenu nested) foreach (var inner in Flatten(nested)) yield return inner;
                }
            }
            var performSelector = new ObjCRuntime.Selector("performWithSender:target:");
            runs.Clear();
            foreach (var sub in new[] { "File", "42" })
                if (Inside(sub) is { } action) SendPerform(action.Handle, performSelector.Handle, IntPtr.Zero, IntPtr.Zero);
            await c.Settle(300);
            log.Add($"inside File and 42 → [{string.Join(", ", runs)}]");
            Check(runs.SequenceEqual(["Open", "Answer"]), "an item inside each sub-menu runs its record");
            await Dismiss();

            runs.Clear();
            log.Add($"perform Copy: {await Perform("Copy")} → [{string.Join(", ", runs)}]");
            Check(runs.SequenceEqual(["Copy"]), "the item performed ran its record's callback once");
            await Dismiss();

            // CX2: a rename shows at the next open.
            flyout = MenuItems(MenuItem("Paste", () => runs.Add("Paste")));
            c.Render(Tree());
            await c.Settle(500);
            shown = await Present();
            log.Add($"renamed: {shown}");
            Check(shown.Contains("Paste", StringComparison.Ordinal) && !shown.Contains("Copy", StringComparison.Ordinal), "the next presentation shows the new records");
            await Dismiss();

            // Cleared: nothing to show (after the shown positive control above).
            flyout = MenuItems();
            c.Render(Tree());
            await c.Settle(500);
            builds = ContextMenuHost.Presentations;
            shown = await Present();
            log.Add($"cleared: '{shown}'; presentations +{ContextMenuHost.Presentations - builds}");
            Check(!shown.Contains("Paste", StringComparison.Ordinal), "an empty flyout shows nothing");
            await Dismiss();

            // CX4 (B6): a retained native action, performed after its view's removal with no menu shown, runs nothing.
            flyout = MenuItems(MenuItem("Copy", () => runs.Add("retained Copy")));
            c.Render(Tree());
            await c.Settle(500);
            await Present();
            var retained = (ContextMenuSeams.LastMenu as UIKit.UIMenu)?.Children.OfType<UIKit.UIAction>().FirstOrDefault();
            await Dismiss();
            var sel = new ObjCRuntime.Selector("performWithSender:target:");
            runs.Clear();
            if (retained is not null) SendPerform(retained.Handle, sel.Handle, IntPtr.Zero, IntPtr.Zero);
            await c.Settle(300);
            log.Add($"retained action before the removal → [{string.Join(", ", runs)}] (positive control)");
            Check(runs.SequenceEqual(["retained Copy"]), "a retained action of a current view runs (positive control)");
            if (mac)
            {
                // CX6 over every click: MAUI's interaction or Reactor's may be the one UIKit asks (I16e); exactly one press each.
                log.Add($"right clicks {clicks}; secondary presses {presses.Count(p => p == "Secondary")}; of them asked by Reactor {ContextMenuSeams.ForwardedPresses - forwarded}");
                Check(presses.Count(p => p == "Secondary") == clicks, "every right click delivers exactly one secondary press (CX6)");
            }
            show = false;
            c.Render(Tree());
            await c.Settle(600);
            runs.Clear();
            if (retained is not null) SendPerform(retained.Handle, sel.Handle, IntPtr.Zero, IntPtr.Zero);
            await c.Settle(300);
            log.Add($"retained action after the removal → [{string.Join(", ", runs)}]; interaction left {(menuInteraction() is null ? "none" : "one")}");
            Check(runs.Count == 0, "a retained action of a removed view runs nothing (CX4)");
#else
            throw new SkipException("Apple's context menus");
#endif
        }
        finally
        {
            A11yDump($"ContextMenu_Apple [{r}]", log);
        }
    }

    // ── DL: a lift that never becomes a drag (iPhone, iPad) ────────────────

    private static async Task DkDragLift(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
#if IOS
            if (!DesktopPlatform.HostIos) throw new SkipException("the host driver");
            var token = new IxToken("t");
            var withMenu = new Dictionary<string, bool> { ["dl0"] = false, ["dl1"] = true, ["dl2"] = true, ["dl3"] = true };
            Element Source(string id) => Label(id).AutomationId(id).Width(110).Height(70).BackgroundColor(MColors.LightBlue)
                .OnDragStart(() => { events.Add($"{id} start"); return token; }, onEnd: e => events.Add($"{id} onEnd {(e.WasCancelled ? "cancelled" : e.CompletedOperation.ToString())}"))
                .WithContextFlyout(withMenu[id] ? MenuItems(MenuItem("Menu Copy", () => events.Add($"{id} menu Copy"))) : null);
            Element Tree() => VStack(14,
                HStack(10, Source("dl0"), Source("dl1")),
                HStack(10, Source("dl2"), Source("dl3")),
                Label("target").AutomationId("dlt").Width(340).Height(90).BackgroundColor(MColors.LightGreen).OnDrop(_ => events.Add("dropped")),
                Label("plain").AutomationId("dlp").Width(340).Height(100)).Padding(20);
            c.Show(Tree(), MauiHandlers.CreateRegistry());
            var v = new Dictionary<string, IView>();
            foreach (var id in new[] { "dl0", "dl1", "dl2", "dl3", "dlt", "dlp" }) v[id] = await Loaded<IView>(c, id);
            await c.Settle(600);
            DragLiftRules.UndecidedMenuLifts = 0;
            // DL2's evidence on every genuine drag (I22's premise, in the gate): each ask that reaches Reactor is logged.
            DragSessions.AskSeam = (session, by) => events.Add($"{(session.Source as View)?.AutomationId} asked by {by}");
            bool Asked(string id) => events.Any(e => e.StartsWith($"{id} asked", StringComparison.Ordinal));
            string State(string id) => $"sessions {DragSessions.Active.Count(s => s.Source == (View)v[id])}, lease {(DragSessions.LeaseOf((View)v[id]) is null ? "none" : "held")}";
            async Task Case(string name, Func<Task> act)
            {
                events.Clear();
                await act();
                await c.Settle(3000);
                log.Add($"{name} → [{string.Join(", ", events)}]; undecided {DragLiftRules.UndecidedMenuLifts}");
            }
            UIKit.UIContextMenuInteraction? Menu(string id) => ((UIKit.UIView)A11yPlatform.Outer(v[id])!).Interactions.OfType<UIKit.UIContextMenuInteraction>().FirstOrDefault();

            // 1. A hold released without movement (no menu): ends once, cancelled; the source drags again afterwards.
            await Case("dl0: a hold released without movement", async () => { DesktopPlatform.HostHold(v["dl0"], DeskCenter(v["dl0"]), 1500); await c.Settle(2500); });
            log.Add($"  dl0 after: {State("dl0")}");
            Check(events.Count(e => e == "dl0 onEnd cancelled") == 1, "DL1: the lift ended once, cancelled");
            Check(!Asked("dl0"), "a hold without movement was never asked about (no drag began)");
            Check(DragSessions.LeaseOf((View)v["dl0"]) is null, "DL1: the lease is released");
            await Case("dl0: a later drag to the target", async () => { DesktopPlatform.HostLongDrag(v["dl0"], DeskCenter(v["dl0"]), DeskCenter(v["dlt"]), 700, 900); await c.Settle(2500); });
            Check(events.Contains("dropped") && events.Contains("dl0 onEnd Move"), "the source drags again (S1's slot was freed)");
            Check(Asked("dl0"), "the genuine drag was asked about (DL2's evidence)");
            // Beside it, over no drop target (the row's other source has no drop interaction): only the observer is asked.
            await Case("dl0: a drag to a plain area (the observer's ask, positive control)", async () => { DesktopPlatform.HostLongDrag(v["dl0"], DeskCenter(v["dl0"]), DeskCenter(v["dl1"]), 700, 900); await c.Settle(2500); });
            Check(events.Contains("dl0 asked by observer"), "a drag over a plain area is asked about by the window observer");

            // 2. A menu takes the touch, dismissed: ends once (DL3), the lease released.
            await Case("dl1: a hold, the menu shown, then dismissed", async () =>
            {
                DesktopPlatform.HostHold(v["dl1"], DeskCenter(v["dl1"]), 1500);
                await c.Settle(2500);
                Menu("dl1")?.DismissMenu();
                await c.Settle(2000);
            });
            log.Add($"  dl1 after: {State("dl1")}");
            Check(events.Count(e => e == "dl1 onEnd cancelled") == 1, "DL3: the lift the menu took ended once, cancelled");
            Check(DragSessions.LeaseOf((View)v["dl1"]) is null, "DL3: the lease is released");

            // 3. A menu takes the touch, its item chosen: ends once; the source drags again afterwards (menu removed: the
            // iPhone's menu would take a later long press again).
            await Case("dl2: a hold, the item chosen", async () =>
            {
                DesktopPlatform.HostHold(v["dl2"], DeskCenter(v["dl2"]), 1500);
                await c.Settle(2500);
                if (PresentedMenuRow("Menu Copy") is { } row) DesktopPlatform.HostTap(v["dl2"], new Point(row.X + row.Width / 2, row.Y + row.Height / 2));
                await c.Settle(2000);
            });
            Check(events.Contains("dl2 menu Copy"), "the item ran (positive control)");
            Check(events.Count(e => e == "dl2 onEnd cancelled") == 1, "DL3: ended once, cancelled");
            withMenu["dl2"] = false;
            c.Render(Tree());
            await c.Settle(800);
            await Case("dl2: a later drag to the target (its menu removed)", async () => { DesktopPlatform.HostLongDrag(v["dl2"], DeskCenter(v["dl2"]), DeskCenter(v["dlt"]), 700, 900); await c.Settle(2500); });
            Check(events.Contains("dl2 onEnd Move"), "the source drags again");
            Check(Asked("dl2"), "the genuine drag was asked about");

            // 4. A drag from the menu's preview that really drops (iPad: UIKit lets the preview drag; the iPhone's menu
            // keeps the touch, I21e): completes normally, never released while active.
            await Case("dl3: a long-press drag from the menu's preview to the target", async () =>
            {
                DesktopPlatform.HostLongDrag(v["dl3"], DeskCenter(v["dl3"]), DeskCenter(v["dlt"]), 1200, 900);
                await c.Settle(3000);
                Menu("dl3")?.DismissMenu();
            });
            var dropped = events.IndexOf("dropped");
            var ended = events.FindIndex(e => e.StartsWith("dl3 onEnd", StringComparison.Ordinal));
            if (DesktopPlatform.IsPad)
            {
                Check(dropped >= 0 && events.Contains("dl3 onEnd Move"), "the preview drag dropped and ended normally (iPad)");
                Check(ended > dropped, "it was never ended before its drop (DL-a: released at the menu's end)");
                Check(Asked("dl3"), "the preview drag was asked about");
            }
            else
            {
                log.Add($"  iPhone: the menu keeps the touch (I21e): {(dropped >= 0 ? "a drag dropped" : "no drag")}, logged not asserted");
                Check(events.Count(e => e.StartsWith("dl3 onEnd", StringComparison.Ordinal)) <= 1, "at most one end");
            }
            log.Add($"undecided menu lifts (DL4): {DragLiftRules.UndecidedMenuLifts}");
            Check(DragLiftRules.UndecidedMenuLifts == 0, "DL4: no disagreement between the asks and the (0, 0) reading (DL5's premise)");
            log.Add("DL3's begun drag reading (0, 0): void on device (a drag can't be held at the window's exact origin while the menu ends); headless only");
#else
            throw new SkipException("the iPhone and iPad (Mac Catalyst has no drag driver; Android's drag ends at the release)");
#endif
        }
        finally
        {
#if IOS
            DragSessions.AskSeam = null;
#endif
            A11yDump("DragLift_Apple", log);
        }
    }

    // ── Context menus on Android (CX9) ─────────────────────────────────────

    private static async Task DkContextMenuAndroid(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
#if ANDROID
            var acks = System.IO.Path.Combine(Android.App.Application.Context.FilesDir!.AbsolutePath, "reactor-acks");
            if (System.IO.File.Exists(acks)) System.IO.File.Delete(acks);
            var events = new List<string>();
            var downs = new List<long>();
            string T() => downs.Count == 0 ? "-" : $"d{downs.Count}";
            async Task<bool> Ack(string op, params int[] args) => await DesktopPlatform.AndroidAcked(op, 20000, args);
            async Task<bool> HoldAt(IView v, int ms) { var (x, y) = DesktopPlatform.ScreenPoint(v, DesktopPlatform.Frame(v).Center); return await Ack("HOLD", x, y, ms); }
            async Task<bool> TapAt(IView v) { var (x, y) = DesktopPlatform.ScreenPoint(v, DesktopPlatform.Frame(v).Center); return await Ack("TAP", x, y); }
            var token = new IxToken("t");
            c.Show(VStack(24,
                Label("tap + menu").AutomationId("ca").Width(260).Height(70).BackgroundColor(MColors.LightBlue)
                    .OnTap(() => events.Add($"a Tapped ({T()})"))
                    .WithContextFlyout(MenuItems(MenuItem("A Copy", () => events.Add($"a item Copy ({T()})")), MenuItem("A Paste"))),
                Label("drag + menu").AutomationId("cd").Width(260).Height(70).BackgroundColor(MColors.LightYellow)
                    .OnDragStart(() => { events.Add($"d DragStarting ({T()})"); return token; }, onEnd: e => events.Add($"d onEnd ({T()})"))
                    .WithContextFlyout(MenuItems(MenuItem("D Copy", () => events.Add($"d item Copy ({T()})"))))).Padding(20), DirectHandlers.CreateRegistry());
            var a = (View)await Loaded<IView>(c, "ca");
            var d = (View)await Loaded<IView>(c, "cd");
            await c.Settle(800);
            foreach (var v in new[] { a, d })
                ((Android.Views.View)A11yPlatform.Outer(v)!).Touch += (_, e) => { if (e.Event?.Action == Android.Views.MotionEventActions.Down) downs.Add(e.Event.DownTime); e.Handled = false; };
            log.Add($"a: {a.GetType().Name} (a direct registry: a Controls view, K-8) {DesktopPlatform.Attached(a)}");
            async Task Case(string name, Func<Task<string>> act)
            {
                events.Clear();
                var presentations = ContextMenuHost.Presentations;
                var how = await act();
                await c.Settle(900);
                var shown = ContextMenuHost.Presentations - presentations;
                (ContextMenuSeams.LastMenu as AndroidX.AppCompat.Widget.PopupMenu)?.Dismiss();
                await c.Settle(400);
                log.Add($"{name}: {how} → presentations +{shown}; [{string.Join(", ", events)}]");
            }
            await Case("a: a 1.5 s hold", async () => $"acked {await HoldAt(a, 1500)}");
            Check(log[^1].Contains("presentations +1") && !log[^1].Contains("Tapped"), "a hold shows the popup and delivers no Tapped for that touch");
            await Case("a: a later tap", async () => $"acked {await TapAt(a)}");
            Check(log[^1].Contains("a Tapped") && log[^1].Contains("presentations +0"), "a later tap is delivered (positive control)");
            await Case("a: a hold, then DPAD_DOWN DPAD_UP ENTER", async () =>
            {
                var h = await HoldAt(a, 1500);
                await c.Settle(700);
                return $"acked {h},{await Ack("KEY", 20)},{await Ack("KEY", 19)},{await Ack("KEY", 66)}";
            });
            Check(log[^1].Contains("a item Copy"), "an item chosen by keys runs its record");
            await Case("a: performContextClick", async () =>
            {
                ((Android.Views.View)A11yPlatform.Outer(a)!).PerformContextClick();
                await Task.CompletedTask;
                return "performed";
            });
            Check(log[^1].Contains("presentations +1"), "the native context click shows the popup");
            PendingManual("Android: a real mouse's secondary click opens the context menu (adb input has no secondary button)");
            await Case("d: a 1.5 s hold (a drag source too)", async () => $"acked {await HoldAt(d, 1500)}");
            Check(log[^1].Contains("d DragStarting") && log[^1].Contains("presentations +1"), "both fire: the drag and the popup (I20c)");
            await c.Settle(1500);
            log.Add($"d after: sessions {DragSessions.Active.Count}, lease {(DragSessions.LeaseOf(d) is null ? "none" : "held")}");
            Check(DragSessions.LeaseOf(d) is null && DragSessions.Active.Count == 0, "the drag's terminal ran and its lease is released");
#else
            throw new SkipException("Android's context menus");
#endif
        }
        finally
        {
            A11yDump("ContextMenu_Android", log);
        }
    }

    // ── The menu bar and accelerators (MB2–MB8, AC) ────────────────────────

    private static async Task DkMenuBar(FixtureContext c)
    {
        var log = new List<string>();
        Action restoreActive = () => { };
        try
        {
#if IOS || MACCATALYST
            var mac = DeviceInfo.Platform == DevicePlatform.MacCatalyst;
            if (!mac && !(DesktopPlatform.IsPad && DesktopPlatform.HostIos)) throw new SkipException("a menu bar exists on Mac Catalyst and the iPad only");
            restoreActive = mac ? DesktopPlatform.MacActivate() : () => { };
            await c.Settle(800);
            bool Active() => UIKit.UIApplication.SharedApplication.ConnectedScenes.OfType<UIKit.UIWindowScene>().Any(s => s.TraitCollection.ActiveAppearance == UIKit.UIUserInterfaceActiveAppearance.Active);
            if (mac && !Active())
            {
                PendingManual("Mac Catalyst: the menu bar's rows (MB2–MB8, accelerators) — the shared Mac's app never became active; the iPad's evidence stands in");
                throw new SkipException("the app couldn't become active (the shared Mac's screen): PENDING-MANUAL");
            }
            var runs = new List<string>();
            var generation = 1;
            var alphaKey = "K";
            MenuBarItemData Menus(int g, bool disabled = false) => Menu($"Reactor {g}",
                MenuItem($"Alpha {g}", () => runs.Add($"Alpha {g}")) with { KeyboardAccelerators = [Accelerator(alphaKey, KeyboardAcceleratorModifiers.Cmd)] },
                MenuItem($"Beta {g}", () => runs.Add($"Beta {g}")) with { KeyboardAccelerators = [Accelerator("L", KeyboardAcceleratorModifiers.Cmd)], IsEnabled = !disabled },
                MenuSubItem("More", MenuItem($"Gamma {g}", () => runs.Add($"Gamma {g}"))));
            var disabled = false;
            Element Tree() => Page("menu bar", VStack(Label("menu bar").AutomationId("mb"), Entry("field").AutomationId("mbf"))).MenuBar(Menus(generation, disabled));
            c.Show(Tree());
            await Loaded<IView>(c, "mb");
            await c.Settle(1000);
            async Task Rebuild(string why)
            {
                var before = DesktopPlatform.BuildMenuCount;
                UIKit.UIMenuSystem.MainSystem.SetNeedsRebuild();
                await c.Settle(800);
                if (!mac) { DesktopPlatform.HostKey("j", 1 << 4); await c.Settle(1200); }
                log.Add($"{why}: BuildMenu +{DesktopPlatform.BuildMenuCount - before}; {DesktopPlatform.LastBuiltMenu}");
            }
            async Task Key(char key)
            {
                if (mac) DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode(key), key.ToString(), DesktopPlatform.CommandFlag);
                else DesktopPlatform.HostKey(key.ToString(), 1 << 4);
                await c.Settle(1200);
            }
            async Task<bool> Send(UIKit.UICommand command)
            {
                var sent = UIKit.UIApplication.SharedApplication.SendAction(command.Action, null, command, null);
                await c.Settle(500);
                return sent;
            }
            await Rebuild("build 1");
            var buildOne = DesktopPlatform.LastBuiltCommands.OfType<UIKit.UICommand>().Where(x => x.Title.StartsWith("Alpha", StringComparison.Ordinal) || x.Title.StartsWith("Beta", StringComparison.Ordinal)).ToList();
            log.Add($"build 1's commands: {string.Join(", ", buildOne.Select(x => $"{x.Title} [{x.PropertyList}] {x.Action.Name}"))}");
            Check(buildOne.Count == 2 && buildOne.All(x => x.Action.Name == ReactorMenuBarItemHandler.CommandSelector), "Reactor's own commands, with Reactor's selector (MB2)");

            // Keys reach the current build, once each (AC; positive control).
            runs.Clear();
            await Key('k');
            await Key('l');
            log.Add($"⌘K, ⌘L → [{string.Join(", ", runs)}]");
            Check(runs.SequenceEqual(["Alpha 1", "Beta 1"]), "every accelerator fires its live callback once");

            // MB5: a disabled item's key does nothing, then enabled it fires (with a firing positive control after it).
            disabled = true;
            c.Render(Tree());
            await c.Settle(600);
            await Rebuild("build 2 (Beta disabled)");
            var disabledBeta = DesktopPlatform.LastBuiltCommands.OfType<UIKit.UICommand>().FirstOrDefault(x => x.Title.StartsWith("Beta", StringComparison.Ordinal));
            log.Add($"the disabled command: {disabledBeta?.Action.Name}, attributes {disabledBeta?.Attributes}");
            runs.Clear();
            await Key('l');
            await Key('k');
            log.Add($"⌘L (disabled), ⌘K → [{string.Join(", ", runs)}]");
            Check(runs.SequenceEqual(["Alpha 1"]), "a disabled item's key is inert, the next key still fires (MB5)");
            disabled = false;
            c.Render(Tree());
            await c.Settle(600);
            await Rebuild("build 3 (Beta enabled)");
            runs.Clear();
            await Key('l');
            Check(runs.SequenceEqual(["Beta 1"]), "re-enabled, its key fires");

            // MB4 (B1's oracle): build 1's retained commands, executed natively after a replacement, run nothing.
            generation = 2;
            c.Render(Tree());
            await c.Settle(600);
            await Rebuild("build 4 (a replacement)");
            var current = DesktopPlatform.LastBuiltCommands.OfType<UIKit.UICommand>().First(x => x.Title.StartsWith("Alpha", StringComparison.Ordinal));
            var field = c.ById<IView>("mbf");
            ((UIKit.UIView)A11yPlatform.Native(field)!).BecomeFirstResponder();
            await c.Settle(500);
            runs.Clear();
            var sentRetained = await Send(buildOne[0]);
            log.Add($"retained Alpha 1 sent ({sentRetained}) → [{string.Join(", ", runs)}]");
            var retainedRan = runs.Count;
            runs.Clear();
            var sentCurrent = await Send(current);
            log.Add($"current {current.Title} sent ({sentCurrent}) → [{string.Join(", ", runs)}]");
            Check(sentCurrent && runs.SequenceEqual(["Alpha 2"]), "the current build's command runs (positive control)");
            Check(sentRetained && retainedRan == 0, "a retained command of a replaced build runs nothing (MAUI's path ran the new item, I18a)");

            // Navigation: a pushed page with menus of its own; the first page's commands run nothing meanwhile.
            var pushed = new ContentPage { Content = new Microsoft.Maui.Controls.Label { Text = "pushed", AutomationId = "mbp" } };
            await ((Page)c.Window.Page!).Navigation.PushModalAsync(pushed, false);
            await c.Settle(1200);
            runs.Clear();
            await Send(current);
            log.Add($"while a modal page covers it: {current.Title} → [{string.Join(", ", runs)}]");
            Check(runs.Count == 0, "a covered page's command runs nothing");
            await ((Page)c.Window.Page!).Navigation.PopModalAsync(false);
            await c.Settle(1000);
            ((UIKit.UIView)A11yPlatform.Native(field)!).BecomeFirstResponder();
            await c.Settle(400);
            runs.Clear();
            await Send(current);
            Check(runs.SequenceEqual(["Alpha 2"]), "back on the page, its command runs again");
            log.Add($"install failures (C1): {MenuBars.InstallFailures}; the selector added {MenuBarHost.AddAttempts} time(s)");
            Check(MenuBars.InstallFailures == 0, "the host installed");
            Check(MenuBarHost.AddAttempts == 1, "the selector was added once for every build (MB3)");

            // C1 on the device: a host that can't install leaves Reactor's menus out, with nothing of MAUI's index in their place.
            var failures = MenuBars.InstallFailures;
            MenuBarHost.ForcedFailure = "forced by the fixture";
            generation = 3;
            c.Render(Tree());
            await c.Settle(600);
            var failedItems = ((Page)c.Window.Page!).MenuBarItems.Count;
            MenuBarHost.ForcedFailure = null;
            log.Add($"forced failure: install failures +{MenuBars.InstallFailures - failures}; the page's menu-bar items {failedItems}");
            Check(MenuBars.InstallFailures == failures + 1 && failedItems == 0, "a host that can't install leaves Reactor's menu bar out (C1)");
            generation = 4;
            c.Render(Tree());
            await c.Settle(600);
            Check(((Page)c.Window.Page!).MenuBarItems.Count == 1, "the host back, the menu bar installs (positive control)");
            generation = 2;
            c.Render(Tree());
            await c.Settle(600);
            if (mac)
            {
                PendingManual("Mac Catalyst: MB7's hold while a menu tracks, and the action/end order (a real menu-bar click)");
                PendingManual("MB8 on the Mac: a real deactivation and reactivation");
            }
            else
            {
                // MB8 (iPad): a real deactivation; a replacement rendered while inactive; after reactivation its accelerator fires.
                static bool AppActive() => UIKit.UIApplication.SharedApplication.ApplicationState == UIKit.UIApplicationState.Active;
                generation = 5;
                var buildsBefore = DesktopPlatform.BuildMenuCount;
                DesktopPlatform.HostBackground(6);
                var waited = 0;
                while (AppActive() && waited < 10000) { await Task.Delay(100); waited += 100; }
                var wentInactive = !AppActive();
                c.Render(Tree());
                await Task.Delay(500);
                var buildsWhileInactive = DesktopPlatform.BuildMenuCount - buildsBefore;
                waited = 0;
                while (!AppActive() && waited < 30000) { await Task.Delay(250); waited += 250; }
                await c.Settle(2000);
                var buildsAfter = DesktopPlatform.BuildMenuCount - buildsBefore;
                ((UIKit.UIView)A11yPlatform.Native(field)!).BecomeFirstResponder();
                await c.Settle(400);
                runs.Clear();
                await Key('k');
                log.Add($"MB8: inactive {wentInactive}; BuildMenu while inactive +{buildsWhileInactive}, after reactivation +{buildsAfter}; {DesktopPlatform.LastBuiltMenu}; ⌘K → [{string.Join(", ", runs)}]");
                Check(wentInactive && AppActive(), "the app went inactive and came back (positive control)");
                Check(runs.SequenceEqual(["Alpha 5"]), "after a real reactivation the build made while inactive is the menu (MB8)");

                // MB12: an accelerator the system's menus already use (⌘U, Underline) dropped the whole Reactor menu from
                // UIKit's build (step 1's measurement); Reactor leaves that accelerator out, keeps the item, and says so.
                var mbDiagnostics = new List<string>();
                MenuBars.Diagnostic = mbDiagnostics.Add;
                var dropped = MenuBars.DroppedAccelerators;
                generation = 6;
                alphaKey = "U";
                c.Render(Tree());
                await c.Settle(600);
                await Rebuild("build 6 (Alpha on ⌘U)");
                var withCollision = DesktopPlatform.LastBuiltMenu;
                MenuBars.Diagnostic = null;
                log.Add($"MB12: the Reactor menu {(withCollision.Contains("Reactor 6", StringComparison.Ordinal) ? "present" : "ABSENT")} with ⌘U; dropped +{MenuBars.DroppedAccelerators - dropped}; diagnostics [{string.Join(" | ", mbDiagnostics)}]");
                Check(withCollision.Contains("Alpha 6", StringComparison.Ordinal) && !withCollision.Contains("Alpha 6 [Command 'u']", StringComparison.Ordinal),
                    "a colliding accelerator is left out and its menu stays (MB12)");
                Check(mbDiagnostics.Count == 1 && mbDiagnostics[0].Contains("Underline", StringComparison.Ordinal), "one diagnostic names the system's command");
                alphaKey = "K";
                generation = 7;
                c.Render(Tree());
                await c.Settle(600);
                await Rebuild("build 7 (back on ⌘K)");
                Check(DesktopPlatform.LastBuiltMenu.Contains("Reactor 7", StringComparison.Ordinal), "the menu back after the collision measurement (positive control)");
            }
#else
            throw new SkipException("Apple's menu bar");
#endif
        }
        finally
        {
            restoreActive();
            A11yDump("MenuBar_Lifecycles", log);
        }
    }

    // ── Tooltips (TT1, TT2) ────────────────────────────────────────────────

    private static async Task DkToolTip(FixtureContext c, string r)
    {
        var log = new List<string>();
        try
        {
            string? tip = "first";
            Element Tree() => VStack(Label("tip").AutomationId("tt").Width(200).Height(50).ToolTip(tip)).Padding(20);
            c.Show(Tree(), IxRegistry(r));
            var view = await Loaded<IView>(c, "tt");
            await c.Settle(500);
            string? Read() => DesktopPlatform.NativeToolTip(view);
            var set = Read();
            log.Add($"set: {set} ({view.GetType().Name})");
            Check(set?.Contains("first", StringComparison.Ordinal) == true, "the tooltip is on the native (positive control)");
            tip = "second";
            c.Render(Tree());
            await c.Settle(500);
            var updated = Read();
            log.Add($"updated: {updated}");
            Check(updated?.Contains("second", StringComparison.Ordinal) == true && !updated.Contains("first", StringComparison.Ordinal), "an update reaches the native (stale-tip mutant)");
            tip = null;
            c.Render(Tree());
            await c.Settle(500);
            var cleared = Read();
            log.Add($"cleared: '{cleared}'");
            Check(cleared is null or "" or "''" || !cleared.Contains("second", StringComparison.Ordinal), "a clear leaves nothing on the native (no-clear mutant)");
            Check(view is not DirectView || r == "direct", "a tooltip keeps a direct view direct");
            PendingManual($"a tooltip shown by a hover (Mac, iPad pointer, Android mouse) [{r}]");
        }
        finally
        {
            A11yDump($"ToolTip_Readback [{r}]", log);
        }
    }

    // ── The keyboard order on the Mac (KA) ─────────────────────────────────

    private static async Task DkTabOrderApple(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
#if MACCATALYST
            var restore = DesktopPlatform.MacActivate();
            try
            {
                await DesktopPlatform.RequireMacActive(c, "the Tab keys");
                var rtl = false;
                var showE2 = true;
                var shadow = false;
                Element E(string id, int? index = null, bool stop = true)
                {
                    var e = Entry(id).AutomationId(id).Width(150).WithKey(id);
                    if (index is { } i) e = e.TabIndex(i);
                    if (!stop) e = e.IsTabStop(false);
                    if (shadow && id == "e3") e = e.Shadow(new Microsoft.Maui.Controls.Shadow { Radius = 4, Opacity = 0.5f, Brush = Brush.Black });
                    return e;
                }
                // TabIndex reverses the reading order: e4 e3 e1 (e2 and the editor excluded, so the wrap is seen); the editor keeps Tab.
                Element Tree(bool declared = true) => Page("order", VStack(10,
                    HStack(10, E("e1", declared ? 3 : null), showE2 ? E("e2", stop: !declared) : null),
                    HStack(10, E("e3", declared ? 2 : null), E("e4", declared ? 1 : null)),
                    Editor("editor").AutomationId("ed").Height(50).IsTabStop(false)).Padding(20).FlowDirection(rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight));
                var named = new[] { "e1", "e2", "e3", "e4", "ed" };
                c.Show(Tree());
                await Loaded<IView>(c, "ed");
                await c.Settle(800);
                var page = (Page)c.Window.Page!;
                log.Add($"page handler {page.Handler?.GetType().Name}; hosted {page.Handler is ReactorPageHandler}");
                Check(page.Handler is ReactorPageHandler, "Reactor's page handler hosts the page (KA2)");
                string Focused() => DesktopPlatform.Focused(c.Window, named.Where(n => c.TryFind<IView>(v => v.AutomationId == n) is not null).Select(n => (n, c.ById<IView>(n))));
                async Task<string> Seq(string start, int tabs, int back)
                {
                    ((UIKit.UIView)A11yPlatform.Native(c.ById<IView>(start))!).BecomeFirstResponder();
                    await c.Settle(500);
                    var seq = new List<string> { Focused() };
                    for (var i = 0; i < tabs + back; i++)
                    {
                        DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('\t'), "\t", i >= tabs ? DesktopPlatform.ShiftFlag : 0);
                        await c.Settle(400);
                        seq.Add(Focused());
                    }
                    return string.Join(" ", seq);
                }
                var forward = await Seq("e4", 4, 0);
                log.Add($"Tab ×4 from e4: {forward}");
                Check(forward == "e4 e3 e1 e4 e3", "the declared order, the wrap included");
                var backward = await Seq("e4", 0, 3);
                log.Add($"⇧Tab ×3 from e4: {backward}");
                Check(backward == "e4 e1 e3 e4", "the declared order backwards");
                var fromExcluded = await Seq("e2", 1, 0);
                log.Add($"Tab from e2 (excluded): {fromExcluded}");
                Check(fromExcluded == "e2 e3" || fromExcluded == "e2 e4", "from an excluded view, the next candidate by tree position (KA6)");
                var editor = await Seq("ed", 1, 0);
                log.Add($"Tab in the editor: {editor}");
                Check(editor == "ed ed", "the editor keeps Tab (KA7)");

                // Programmatic focus and navigation pass through (B6: behaviour, not a decision mutant; C4).
                ((UIKit.UIView)A11yPlatform.Native(c.ById<IView>("e1"))!).BecomeFirstResponder();
                await c.Settle(400);
                var programmatic = Focused();
                c.ById<View>("e3").Focus();
                await c.Settle(400);
                var mauiFocus = Focused();
                log.Add($"becomeFirstResponder e1 → {programmatic}; MAUI Focus e3 → {mauiFocus}");
                Check(programmatic == "e1" && mauiFocus == "e3", "programmatic focus lands where it was asked");

                // A wrapper added live (B5): the order follows the inner field.
                shadow = true;
                c.Render(Tree());
                await c.Settle(800);
                string E3State()
                {
                    var order = TabOrder.OrderOf((Page)c.Window.Page!);
                    var entry = order?.Candidates.FirstOrDefault(e => e.View.AutomationId == "e3");
                    var chain = new List<string>();
                    for (var sv = entry?.Endpoint as UIKit.UIView; sv is not null; sv = sv.Superview)
                        chain.Add($"{sv.GetType().Name}{(sv.Hidden ? "(hidden)" : "")}");
                    return $"entry {(entry is null ? "none" : $"included {entry.Included}, candidate {InteractionPort.Current.Candidate(order!, entry)}, dirty {order!.Dirty}")}; {string.Join(" > ", chain)}";
                }
                log.Add($"  e3 before the Tabs: {E3State()}");
                var wrapped = await Seq("e4", 2, 0);
                log.Add($"e3 wrapped live, Tab ×2 from e4: {wrapped}; e3 {DesktopPlatform.Attached(c.ById<IView>("e3"))}");
                log.Add($"  e3 after: {E3State()}");
                Check(wrapped == "e4 e3 e1", "the order follows the endpoint inside the wrapper");

                // RTL: the order stays logical (UIKit's own is physical, I13c).
                shadow = false;
                rtl = true;
                c.Render(Tree());
                await c.Settle(800);
                var mirrored = await Seq("e4", 3, 0);
                log.Add($"RTL, Tab ×3 from e4: {mirrored}");
                Check(mirrored == "e4 e3 e1 e4", "logical under RTL");

                // A page without declarations: exactly UIKit's order (positive control for "nothing installed").
                rtl = false;
                c.Render(Tree(declared: false));
                await c.Settle(800);
                var plain = await Seq("e1", 3, 0);
                log.Add($"no declarations, Tab ×3 from e1: {plain}");
                Check(plain.StartsWith("e1 e2", StringComparison.Ordinal), "without declarations, UIKit's own order");
                PendingManual("Mac: Full Keyboard Access on (buttons in the order) and VoiceOver");
            }
            finally
            {
                restore();
            }
#else
            throw new SkipException("Mac Catalyst (the iPad's is Desktop_TabOrder_iPad)");
#endif
        }
        finally
        {
            A11yDump("TabOrder_Apple", log);
        }
    }

    private static async Task DkTabOrderPad(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
#if IOS
            if (!(DesktopPlatform.IsPad && DesktopPlatform.HostIos)) throw new SkipException("the iPad with the host driver");
            var diagnostics = new List<string>();
            TabOrder.Diagnostic = diagnostics.Add;
            var declaredAsks = 0;
            Element E(string id, int? index) => index is { } i ? Entry(id).AutomationId(id).Width(150).WithKey(id).TabIndex(i) : Entry(id).AutomationId(id).Width(150).WithKey(id);
            Element Tree(bool declared) => Page("order", VStack(10, HStack(10, E("e1", declared ? 3 : null), E("e2", null)), HStack(10, E("e3", declared ? 2 : null), E("e4", declared ? 1 : null))).Padding(20));
            var named = new[] { "e1", "e2", "e3", "e4" };
            async Task<string> Seq(bool declared)
            {
                c.Show(Tree(declared));
                await Loaded<IView>(c, "e4");
                await c.Settle(800);
                ((UIKit.UIView)A11yPlatform.Native(c.ById<IView>("e1"))!).BecomeFirstResponder();
                await c.Settle(500);
                DesktopPlatform.HostKey("TAB"); // warm-up (the iPad's first key can reach nothing)
                await c.Settle(800);
                ((UIKit.UIView)A11yPlatform.Native(c.ById<IView>("e1"))!).BecomeFirstResponder();
                await c.Settle(500);
                var seq = new List<string> { DesktopPlatform.Focused(c.Window, named.Select(n => (n, c.ById<IView>(n)))) };
                var checks = TabOrder.HostChecks = [];
                var systems = new List<bool>();
                for (var i = 0; i < 4; i++)
                {
                    DesktopPlatform.HostKey("TAB");
                    await c.Settle(1000);
                    seq.Add(DesktopPlatform.Focused(c.Window, named.Select(n => (n, c.ById<IView>(n)))));
                    systems.Add(UIKit.UIFocusSystem.Create((UIKit.UIWindow)c.Window.Handler!.PlatformView!) is not null);
                }
                TabOrder.HostChecks = null;
                if (declared) declaredAsks = checks.Count;
                log.Add($"  {(declared ? "declared" : "plain")}: asks [{string.Join(", ", checks)}]; focus system after each key [{string.Join(" ", systems)}]");
                return string.Join(" ", seq);
            }
            var window = (UIKit.UIWindow)c.Window.Handler!.PlatformView!;
            var focusSystem = UIKit.UIFocusSystem.Create(window) is not null;
            log.Add($"focus system: {focusSystem}");
            if (focusSystem)
            {
                PendingManual("iPad: a focus system is present (Full Keyboard Access on): KA engages; not the 🟡 case this fixture checks");
                throw new SkipException("a focus system is present (Full Keyboard Access on)");
            }
            var plain = await Seq(declared: false);
            TabOrder.MovesPosted = 0;
            var declaredSeq = await Seq(declared: true);
            log.Add($"no declarations: {plain}; declared (TabIndex reversing): {declaredSeq}; moves posted {TabOrder.MovesPosted}; diagnostics [{string.Join(" | ", diagnostics)}]");
            Check(diagnostics.Count == 1 && diagnostics[0].Contains("no focus system", StringComparison.Ordinal), "one diagnostic names the 🟡 (K-10)");
            // The iPad's own Tab is inconsistent between runs (I19a): the oracle is Reactor's decisions, not the sequence.
            Check(declaredAsks > 0, "UIKit asked Reactor's host about the Tabs (positive control: the decision was reached)");
            Check(TabOrder.MovesPosted == 0, "Reactor made no redirect: UIKit's order stands");
            Check(declaredSeq.Split(' ').Distinct().Count() > 1, "Tab moved at all (positive control)");
            PendingManual("iPad: Full Keyboard Access on (a focus system: KA engages) and VoiceOver");
#else
            throw new SkipException("the iPad");
#endif
        }
        finally
        {
            TabOrder.Diagnostic = null;
            A11yDump("TabOrder_iPad", log);
        }
    }

    // ── The keyboard order on Android (KO) ─────────────────────────────────

    private static async Task DkTabOrderAndroid(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
#if ANDROID
            var acks = System.IO.Path.Combine(Android.App.Application.Context.FilesDir!.AbsolutePath, "reactor-acks");
            if (System.IO.File.Exists(acks)) System.IO.File.Delete(acks);
            async Task<bool> Ack(string op, params int[] args) => await DesktopPlatform.AndroidAcked(op, 20000, args);
            // A key waits until it reached the window, not only for the run script's acknowledgement: the keyboard app (IME)
            // can take a hardware key and send it on seconds later, or not within 5 s (Gboard, in the first minutes after the
            // emulator boots; the flake ledger, round 4). A key that never reached the window is the premise unmet: nothing
            // in the app (Reactor's views included) sees a key before the window dispatches it.
            var heldByIme = new List<string>();
            async Task<string> Key(string op, params int[] args)
            {
                var delivery = await DesktopPlatform.AndroidKey(op, args);
                if (delivery.HeldByTheIme) heldByIme.Add($"{op} {string.Join(' ', args)} +{delivery.LateMs:0} ms");
                if (delivery.Acked && !delivery.Reached)
                {
                    log.Add($"keys the keyboard app took and sent on later: [{string.Join(", ", heldByIme)}]");
                    throw new SkipException($"inconclusive: the keyboard app took {op} {string.Join(' ', args)} and hadn't sent it on to the window 5 s later (the flake ledger, round 4)");
                }
                return delivery.Suffix;
            }
            var tapOnExcluded = true;
            var showGhost = true;
            var declared = false;
            var rtl = false;
            var shadow = false;
            Element E(string id, int? index = null, bool stop = true)
            {
                var e = Entry(id).AutomationId(id).Width(150).WithKey(id);
                if (declared && index is { } i) e = e.TabIndex(i);
                if (declared && !stop) e = e.IsTabStop(false);
                if (id == "x" && tapOnExcluded) e = e.OnTap(() => { });
                if (shadow && id == "e3") e = e.Shadow(new Microsoft.Maui.Controls.Shadow { Radius = 4, Opacity = 0.5f, Brush = Brush.Black });
                return e;
            }
            Element Tree() => Page("order", VStack(10,
                HStack(10, E("e1", 3), E("x", stop: false)),
                HStack(10, E("e3", 2), E("e4", 1)),
                showGhost ? ((EntryElement)E("g", 4)).Transition(Microsoft.UI.Reactor.Animation.Transition.Fade, Microsoft.UI.Reactor.Animation.Curve.Linear(1500)) : null).Padding(20)
                .FlowDirection(rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight));
            var named = new[] { "e1", "x", "e3", "e4", "g" };
            c.Show(Tree());
            await Loaded<IView>(c, "e4");
            await c.Settle(1000);
            var page = (Page)c.Window.Page!;
            Check(page.Handler is ReactorPageHandler, "Reactor's page handler hosts the page (KO2)");
            Android.Views.View N(string id) => (Android.Views.View)A11yPlatform.Native(c.ById<IView>(id))!;
            int IdOf(string id)
            {
                var v = N(id);
                if (v.Id == Android.Views.View.NoId) v.Id = Android.Views.View.GenerateViewId();
                return v.Id;
            }
            // Non-default original links, set natively before any declaration: x (to be excluded) → e4, g (the ghost) → e1.
            var xOriginal = IdOf("e4");
            var gOriginal = IdOf("e1");
            N("x").NextFocusForwardId = xOriginal;
            N("g").NextFocusForwardId = gOriginal;
            declared = true;
            c.Render(Tree());
            await c.Settle(1000);
            string Focused() => DesktopPlatform.Focused(c.Window, named.Where(n => c.TryFind<IView>(v => v.AutomationId == n) is not null).Select(n => (n, c.ById<IView>(n))));
            var focusChanges = 0;
            ((Android.App.Activity)c.Window.Handler!.PlatformView!).Window!.DecorView.ViewTreeObserver!.GlobalFocusChange += (_, _) => focusChanges++;
            async Task<string> Seq(string start, int tabs, int back)
            {
                N(start).RequestFocus();
                await c.Settle(500);
                var seq = new List<string> { Focused() };
                for (var i = 0; i < tabs + back; i++)
                {
                    focusChanges = 0;
                    var delivered = i >= tabs ? await Key("COMBO", 59, 61) : await Key("KEY", 61);
                    await c.Settle(500);
                    seq.Add($"{Focused()}{(focusChanges > 1 ? $"({focusChanges} changes)" : "")}{delivered}");
                }
                return string.Join(" ", seq);
            }
            string Links() => string.Join(", ", named.Select(n => $"{n}#{N(n).Id}→{N(n).NextFocusForwardId}"));
            var order = TabOrder.OrderOf(page);
            log.Add($"order owned {order?.Owned}; candidates [{string.Join(" ", order?.Candidates.Select(e => e.View.AutomationId) ?? [])}]; links {Links()}; originals x→{xOriginal}, g→{gOriginal}");
            Check(N("x").NextFocusForwardId == Android.Views.View.NoId, "an excluded view with a non-default original is neutralized while owned (KO3)");
            var forward = await Seq("e4", 4, 0);
            log.Add($"Tab ×4 from e4: {forward}");
            Check(forward == "e4 e3 e1 g e4", "the declared order, wrapping (KO3)");
            var backward = await Seq("e4", 0, 4);
            log.Add($"⇧Tab ×4 from e4: {backward}");
            Check(backward == "e4 g e1 e3 e4", "⇧Tab follows the cycle backwards");
            // KO2: departure from the excluded view (MAUI's tap on it: its KeyPress), then MAUI re-subscribes it (a
            // recognizer change): one focus change each (a view listener double-moves, I20e).
            var tab = await Seq("x", 1, 0);
            var shiftTab = await Seq("x", 0, 1);
            tapOnExcluded = false;
            c.Render(Tree());
            await c.Settle(400);
            tapOnExcluded = true;
            c.Render(Tree());
            await c.Settle(600);
            var again = await Seq("x", 1, 0);
            log.Add($"from x: Tab {tab}; ⇧Tab {shiftTab}; after MAUI re-subscribed: Tab {again}");
            Check(tab == "x e3" && shiftTab == "x e1" && again == "x e3", "from an excluded view by tree position, one change each, before and after MAUI re-subscribes");

            // KO4 (C3): an exiting ghost with a non-default link stays neutralized while attached.
            var ghost = N("g");
            var e1 = N("e1");
            showGhost = false;
            c.Render(Tree());
            await c.Settle(300);
            var ghostAttached = ghost.IsAttachedToWindow;
            var ghostNext = ghost.NextFocusForwardId;
            var whileAttached = $"g next {ghostNext} (NoId {Android.Views.View.NoId}); attached {ghostAttached}";
            var duringExit = await Seq("e1", 0, 1);
            log.Add($"g exiting: {whileAttached}; ⇧Tab from e1 while it is attached: {duringExit}");
            Check(ghostAttached, "the ghost is still attached during its exit (positive control)");
            Check(ghostNext == Android.Views.View.NoId, "a ghost is neutralized while attached");
            Check(duringExit == "e1 e3", "⇧Tab from e1 follows the cycle (the ghost is no predecessor)");
            await c.Settle(2000);
            log.Add($"g detached {!ghost.IsAttachedToWindow}: next {ghost.NextFocusForwardId} (original {gOriginal})");
            Check(!ghost.IsAttachedToWindow && ghost.NextFocusForwardId == gOriginal, "the ghost's original link back on its native after its detachment");

            // A wrapper added live (B5): the chain on the inner native.
            shadow = true;
            c.Render(Tree());
            await c.Settle(800);
            var wrapped = await Seq("e4", 3, 0);
            log.Add($"e3 wrapped live: {wrapped}; e3 {DesktopPlatform.Attached(c.ById<IView>("e3"))}");
            Check(wrapped == "e4 e3 e1 e4", "the chain follows the inner endpoint");

            // RTL: logical.
            shadow = false;
            rtl = true;
            c.Render(Tree());
            await c.Settle(800);
            var mirrored = await Seq("e4", 3, 0);
            log.Add($"RTL: {mirrored}");
            Check(mirrored == "e4 e3 e1 e4", "logical under RTL (Android's own is mirrored, I14d)");

            // A non-default original link, restored only on final release.
            rtl = false;
            declared = false;
            c.Render(Tree());
            await c.Settle(800);
            var x = N("x");
            log.Add($"declarations removed: x next {x.NextFocusForwardId}, e4 next {N("e4").NextFocusForwardId}");
            Check(N("e4").NextFocusForwardId == Android.Views.View.NoId && x.NextFocusForwardId == xOriginal, "the final release restored the originals (x's non-default one included)");

            // The ANR repro must not hang: a focused view with no next and a second predecessor (I9), keys watched.
            declared = true;
            c.Render(Tree());
            await c.Settle(800);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var hang = await Seq("x", 3, 3);
            log.Add($"the ANR shape, 6 keys from x: {hang} in {sw.ElapsedMilliseconds} ms");
            Check(sw.ElapsedMilliseconds < 6 * 5000, "no key hung (5 s each)");

            // H3: a search bar's endpoint is its query editor (the search view is focusable but hands focus to it).
            var searchExcluded = false;
            Element SearchTree() => Page("search", VStack(10,
                Entry("a").AutomationId("sa").Width(150).WithKey("sa").TabIndex(2),
                searchExcluded
                    ? SearchBar("").AutomationId("ss").Width(220).WithKey("ss").IsTabStop(false)
                    : SearchBar("").AutomationId("ss").Width(220).WithKey("ss").TabIndex(1),
                Entry("b").AutomationId("sb").Width(150).WithKey("sb").TabIndex(3)).Padding(20));
            c.Show(SearchTree());
            await Loaded<IView>(c, "sb");
            await c.Settle(1000);
            var searchNamed = new[] { "sa", "ss", "sb" };
            Android.Views.View? QueryEditor(Android.Views.View v)
            {
                if (v is Android.Widget.EditText) return v;
                if (v is Android.Views.ViewGroup g)
                    for (var i = 0; i < g.ChildCount; i++)
                        if (g.GetChildAt(i) is { } child && QueryEditor(child) is { } found) return found;
                return null;
            }
            async Task<string> SearchSeq(string start, int tabs, int back)
            {
                var native = N(start);
                (QueryEditor(native) ?? native).RequestFocus();
                await c.Settle(500);
                var seq = new List<string> { DesktopPlatform.Focused(c.Window, searchNamed.Select(n => (n, c.ById<IView>(n)))) };
                for (var i = 0; i < tabs + back; i++)
                {
                    focusChanges = 0;
                    var delivered = i >= tabs ? await Key("COMBO", 59, 61) : await Key("KEY", 61);
                    await c.Settle(500);
                    seq.Add($"{DesktopPlatform.Focused(c.Window, searchNamed.Select(n => (n, c.ById<IView>(n))))}{(focusChanges > 1 ? $"({focusChanges} changes)" : "")}{delivered}");
                }
                return string.Join(" ", seq);
            }
            var searchOrder = TabOrder.OrderOf((Page)c.Window.Page!);
            var searchCycle = await SearchSeq("ss", 3, 0);
            log.Add($"search bar: candidates [{string.Join(" ", searchOrder?.Candidates.Select(e => $"{e.View.AutomationId}:{e.Endpoint.GetType().Name}") ?? [])}]; Tab ×3 from its query: {searchCycle}");
            Check(searchOrder?.Candidates.Any(e => e.View.AutomationId == "ss" && e.Endpoint is Android.Widget.EditText) == true, "a search bar's endpoint is its query editor (H3)");
            Check(searchCycle == "ss sa sb ss", "the declared order through the search bar");
            searchExcluded = true;
            c.Render(SearchTree());
            await c.Settle(800);
            var fromSearch = await SearchSeq("ss", 1, 0);
            var backFromSearch = await SearchSeq("ss", 0, 1);
            log.Add($"search bar excluded: Tab from its query {fromSearch}; ⇧Tab {backFromSearch}");
            Check(fromSearch == "ss sb" && backFromSearch == "ss sa", "an excluded search bar's focused query departs by tree position");

            // V1: two search bars. AppCompat gives every query editor one id (search_src_text), which makes Android's links
            // ambiguous; while the page owns its order each editor gets a unique id, the cycle runs both ways, and the
            // search views still work with the new ids (typing, the query's submission, the clear button).
            var twoOwned = true;
            var texts = new Dictionary<string, string> { ["t1"] = "", ["t2"] = "" };
            var typed = new Dictionary<string, List<string>> { ["t1"] = [], ["t2"] = [] };
            var submitted = new Dictionary<string, List<string>> { ["t1"] = [], ["t2"] = [] };
            // Controlled, as a component would be: each change is declared back by a render.
            Element TwoBar(string id, int index) => twoOwned
                ? SearchBar(texts[id], t => { typed[id].Add(t); texts[id] = t; c.Window.Dispatcher.Dispatch(() => c.Render(TwoTree())); })
                    .AutomationId(id).Width(220).WithKey(id).TabIndex(index) with { OnSearch = q => submitted[id].Add(q) }
                : SearchBar("").AutomationId(id).Width(220).WithKey(id);
            Element TwoTree() => Page("two", VStack(10,
                TwoBar("t1", 1),
                twoOwned ? Entry("m").AutomationId("tm").Width(150).WithKey("tm").TabIndex(2) : Entry("m").AutomationId("tm").Width(150).WithKey("tm"),
                TwoBar("t2", 3)).Padding(20));
            c.Show(TwoTree());
            await Loaded<IView>(c, "t2");
            await c.Settle(1000);
            var twoNamed = new[] { "t1", "tm", "t2" };
            var searchSrcText = N("t1").Context!.Resources!.GetIdentifier("search_src_text", "id", N("t1").Context!.PackageName);
            string Ids() => $"t1 {QueryEditor(N("t1"))?.Id}, t2 {QueryEditor(N("t2"))?.Id} (search_src_text {searchSrcText})";
            async Task<string> TwoSeq(string start, int tabs, int back)
            {
                QueryEditor(N(start))!.RequestFocus();
                await c.Settle(500);
                var seq = new List<string> { DesktopPlatform.Focused(c.Window, twoNamed.Select(n => (n, c.ById<IView>(n)))) };
                for (var i = 0; i < tabs + back; i++)
                {
                    var delivered = i >= tabs ? await Key("COMBO", 59, 61) : await Key("KEY", 61);
                    await c.Settle(500);
                    seq.Add($"{DesktopPlatform.Focused(c.Window, twoNamed.Select(n => (n, c.ById<IView>(n))))}{delivered}");
                }
                return string.Join(" ", seq);
            }
            var ownedIds = Ids();
            var twoForward = await TwoSeq("t1", 3, 0);
            var twoBack = await TwoSeq("t2", 0, 3);
            log.Add($"two search bars: ids {ownedIds}; Tab ×3 from t1: {twoForward}; ⇧Tab ×3 from t2: {twoBack}");
            Check(searchSrcText > 0 && QueryEditor(N("t1"))?.Id != QueryEditor(N("t2"))?.Id && QueryEditor(N("t1"))?.Id is not null,
                "two search bars' query editors have distinct ids while the page owns its order (V1)");
            Check(twoForward == "t1 tm t2 t1" && twoBack == "t2 tm t1 t2", "the cycle runs through both search bars, both ways (V1)");
            // The renamed search view still works as the other one does (the differential: one editor renamed, the other
            // keeping search_src_text): real keys typed into its editor, Enter submits, its clear button clears.
            async Task<string> Exercise(string id)
            {
                var editor = (Android.Widget.EditText)QueryEditor(N(id))!;
                editor.RequestFocus();
                await c.Settle(400);
                // A letter reaches the editor as the keyboard app's commit, not as a key event: up to 5 s for it. No change at
                // all by then is the keyboard app holding it (the premise); any other text is the search view's.
                async Task Type(int code, string expect)
                {
                    var before = typed[id].Count;
                    await Key("KEY", code);
                    for (var waited = 0; editor.Text != expect && waited < 5000; waited += 50) await c.Settle(50);
                    if (editor.Text != expect && typed[id].Count == before && editor.Text == expect[..^1])
                    {
                        log.Add($"keys the keyboard app took and sent on later: [{string.Join(", ", heldByIme)}]");
                        throw new SkipException($"inconclusive: the keyboard app hadn't committed '{expect[^1]}' into {id}'s query 5 s after its key (the flake ledger, round 4)");
                    }
                    Check(editor.Text == expect, $"{id}'s query reads '{expect}' after its key (it reads '{editor.Text}'; typed [{string.Join(", ", typed[id])}])");
                }
                await Type(29, "a");
                await c.Settle(300);
                await Type(30, "ab");
                await c.Settle(500);
                // The premise of the submission count: Enter's press, then its release, reach the editor with the typed
                // query. The keyboard app can take the press and send it on after the release (AppCompat's SearchView then
                // submits once, not on both), or rewrite the query first ('ab' → '' → 'b'); it does both to a plain MAUI
                // SearchBar too (Characterize_SearchBar_HardwareKeys_Android).
                string? atPress = null;
                DesktopPlatform.AndroidKeyObserver = e =>
                {
                    if (e.KeyCode == Android.Views.Keycode.Enter && e.Action == Android.Views.KeyEventActions.Down) atPress ??= editor.Text;
                };
                AndroidKeyDelivery enter;
                try
                {
                    enter = await DesktopPlatform.AndroidKey("KEY", 66);
                }
                finally
                {
                    DesktopPlatform.AndroidKeyObserver = null;
                }
                if (!enter.Reached || enter.ReleaseFirst || atPress != "ab")
                {
                    log.Add($"keys the keyboard app took and sent on later: [{string.Join(", ", heldByIme)}]");
                    throw new SkipException($"inconclusive: the keyboard app didn't pass {id}'s Enter straight to the app (reached {enter.Reached}, "
                        + $"release first {enter.ReleaseFirst}, {enter.LateMs:0} ms after the acknowledgement, query at the press '{atPress}'), "
                        + "as it doesn't for a plain MAUI SearchBar either (Characterize_SearchBar_HardwareKeys_Android; the flake ledger, round 4)");
                }
                await c.Settle(600);
                var closeId = N(id).Context!.Resources!.GetIdentifier("search_close_btn", "id", N(id).Context!.PackageName);
                var close = N(id).FindViewById(closeId);
                var at = new int[2];
                close?.GetLocationOnScreen(at);
                var tapped = close is { Visibility: Android.Views.ViewStates.Visible } && await Ack("TAP", at[0] + close.Width / 2, at[1] + close.Height / 2);
                await c.Settle(800);
                return $"typed [{string.Join(", ", typed[id])}]; submitted [{string.Join(", ", submitted[id])}]; clear {(tapped ? "tapped" : "not tapped")}; text '{editor.Text}'";
            }
            var renamed = QueryEditor(N("t1"))!.Id != searchSrcText ? "t1" : "t2";
            var original = renamed == "t1" ? "t2" : "t1";
            var renamedRun = await Exercise(renamed);
            var originalRun = await Exercise(original);
            log.Add($"{renamed} (renamed, id {QueryEditor(N(renamed))!.Id}): {renamedRun}");
            log.Add($"{original} (search_src_text): {originalRun}");
            Check(QueryEditor(N(renamed))!.Id != searchSrcText && typed[renamed].Contains("ab") && submitted[renamed].Count > 0
                    && submitted[renamed].All(q => q == "ab") && typed[renamed].LastOrDefault() == "" && renamedRun.EndsWith("text ''", StringComparison.Ordinal),
                "a search view with its editor renamed types, submits and clears (V1's characterization)");
            Check(renamedRun == originalRun, "the renamed search view behaves as the one keeping AppCompat's id (the differential)");
            // The order released: each editor gets search_src_text back (KO4).
            twoOwned = false;
            c.Render(TwoTree());
            await c.Settle(800);
            var releasedIds = Ids();
            log.Add($"declarations removed: ids {releasedIds}");
            Check(QueryEditor(N("t1"))?.Id == searchSrcText && QueryEditor(N("t2"))?.Id == searchSrcText, "the editors' own ids come back with the release (V1)");
            // H4: views declaring an order on a page Reactor's handler doesn't host keep their own links (nothing written).
            var stockDeclared = false;
            Element StockTree() => VStack(10,
                stockDeclared ? Entry("p").AutomationId("hp").Width(150).WithKey("hp").TabIndex(2) : Entry("p").AutomationId("hp").Width(150).WithKey("hp"),
                stockDeclared ? Entry("q").AutomationId("hq").Width(150).WithKey("hq").TabIndex(1) : Entry("q").AutomationId("hq").Width(150).WithKey("hq")).Padding(20);
            c.Show(StockTree());
            await Loaded<IView>(c, "hq");
            await c.Settle(800);
            var stockPage = TabOrder.PageOf(c.ById<IView>("hp"));
            var hp = N("hp");
            var hqId = IdOf("hq");
            hp.NextFocusForwardId = hqId;
            TabOrder.Writes = 0;
            stockDeclared = true;
            c.Render(StockTree());
            await c.Settle(1000);
            log.Add($"a stock page ({stockPage?.Handler?.GetType().Name}): writes {TabOrder.Writes}; hp next {hp.NextFocusForwardId} (its own {hqId}); owned {(stockPage is null ? "-" : TabOrder.OrderOf(stockPage)?.Owned.ToString())}");
            Check(stockPage is { Handler: not ReactorPageHandler and not null }, "the views are on a page Reactor's handler doesn't host (positive control)");
            Check(TabOrder.Writes == 0 && hp.NextFocusForwardId == hqId, "an unhosted page keeps its own links: nothing written (H4)");
            log.Add($"keys the keyboard app took and sent on later: [{string.Join(", ", heldByIme)}]");
            PendingManual("Android: TalkBack with the order");
#else
            throw new SkipException("Android's keyboard order");
#endif
        }
        finally
        {
            A11yDump("TabOrder_Android", log);
        }
    }
}
