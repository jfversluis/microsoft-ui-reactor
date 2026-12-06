using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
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

// Spec 906 §2 (4e): characterizations of MAUI 11's desktop interaction (gesture recognizers on Controls and direct views,
// pointer, pinch, drag and drop, context menus, the menu bar, keyboard accelerators, tooltips, keyboard navigation, and
// the data a pan carries), before 4e is designed. They log what they measure (I-rows) and assert only that each
// instrument works. On demand: REACTOR_DEVICE_TEST_FILTER=Characterize_Desk. DesktopPlatform.cs holds the drivers.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> DesktopCharacterizationFixtures() =>
    [
        new("Characterize_Desk_I1_Attachment [native]", DeskAttachNative, 180, OnDemand: true),
        new("Characterize_Desk_I1_Attachment [direct]", DeskAttachDirect, 120, OnDemand: true),
        new("Characterize_Desk_I2_Pointer", DeskPointer, 240, OnDemand: true),
        new("Characterize_Desk_I3_Pinch", DeskPinch, 150, OnDemand: true),
        new("Characterize_Desk_I4_DragDrop", DeskDragDrop, 240, OnDemand: true),
        new("Characterize_Desk_I4b_DragDropMacInjected", DeskDragDropMac, 60, OnDemand: true),
        new("Characterize_Desk_I5_ContextMenu", DeskContextMenu, 180, OnDemand: true),
        new("Characterize_Desk_I6_MenuBar", DeskMenuBar, 180, OnDemand: true),
        new("Characterize_Desk_I8_ToolTip", DeskToolTip, 150, OnDemand: true),
        .. new[] { "native", "direct" }.Select(v => new Fixture($"Characterize_Desk_I9_KeyboardNavigation [{v}]", c => DeskKeyboard(c, v), 240, OnDemand: true)),
        new("Characterize_Desk_I10_PanData", DeskPanData, 150, OnDemand: true),
        .. MenusCharacterizationFixtures(),
        .. Rev2CharacterizationFixtures(),
    ];

    private static Point DeskCenter(IView view) => DesktopPlatform.Frame(view).Center;

    private static string DeskPoint(Point? p) => p is { } q ? $"{q.X:0},{q.Y:0}" : "null";

    /// <summary>Waits until <paramref name="events"/> has had no new entry for <paramref name="quietMs"/>, or <paramref name="maxMs"/> passed.</summary>
    private static async Task DeskQuiet(List<string> events, int quietMs = 600, int maxMs = 8000)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var count = -1;
        var since = 0L;
        while (clock.ElapsedMilliseconds < maxMs)
        {
            if (events.Count != count) { count = events.Count; since = clock.ElapsedMilliseconds; }
            else if (clock.ElapsedMilliseconds - since >= quietMs) return;
            await Task.Delay(50);
        }
    }

    private static string DeskTake(List<string> events)
    {
        var s = events.Count == 0 ? "[]" : "[" + string.Join(", ", events) + "]";
        events.Clear();
        return s;
    }

    // ── I1: what attaches where ────────────────────────────────────────────

    private static IEnumerable<(string Kind, Func<View, Action> Attach)> DeskKinds() =>
    [
        ("tap", v => { var r = new TapGestureRecognizer(); v.GestureRecognizers.Add(r); return () => v.GestureRecognizers.Remove(r); }),
        ("pan", v => { var r = new PanGestureRecognizer(); v.GestureRecognizers.Add(r); return () => v.GestureRecognizers.Remove(r); }),
        ("pinch", v => { var r = new PinchGestureRecognizer(); v.GestureRecognizers.Add(r); return () => v.GestureRecognizers.Remove(r); }),
        ("swipe", v => { var r = new SwipeGestureRecognizer { Direction = SwipeDirection.Right }; v.GestureRecognizers.Add(r); return () => v.GestureRecognizers.Remove(r); }),
        ("pointer", v => { var r = new PointerGestureRecognizer(); v.GestureRecognizers.Add(r); return () => v.GestureRecognizers.Remove(r); }),
        ("pointer primary|secondary", v => { var r = new PointerGestureRecognizer { Buttons = ButtonsMask.Primary | ButtonsMask.Secondary }; v.GestureRecognizers.Add(r); return () => v.GestureRecognizers.Remove(r); }),
        ("long press", v => { var r = new LongPressGestureRecognizer(); v.GestureRecognizers.Add(r); return () => v.GestureRecognizers.Remove(r); }),
        ("drag", v => { var r = new DragGestureRecognizer(); v.GestureRecognizers.Add(r); return () => v.GestureRecognizers.Remove(r); }),
        ("drop", v => { var r = new DropGestureRecognizer(); v.GestureRecognizers.Add(r); return () => v.GestureRecognizers.Remove(r); }),
        ("context flyout", v => { FlyoutBase.SetContextFlyout(v, new MenuFlyout { new MenuFlyoutItem { Text = "Copy" } }); return () => FlyoutBase.SetContextFlyout(v, null); }),
        ("tooltip", v => { ToolTipProperties.SetText(v, "tip"); return () => v.ClearValue(ToolTipProperties.TextProperty); }),
    ];

    /// <summary>
    /// I1 [native]: each MAUI 11 recognizer, the context flyout and the tooltip on a plain Controls label, button and layout:
    /// what MAUI attaches to the native view, and what removing it leaves. Also MAUI 11's keyboard-navigation surface.
    /// </summary>
    private static async Task DeskAttachNative(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            var label = new CLabel { Text = "label", AutomationId = "lbl", WidthRequest = 200, HeightRequest = 40, BackgroundColor = MColors.LightBlue };
            var button = new CButton { Text = "button", AutomationId = "btn" };
            var layout = new VerticalStackLayout { AutomationId = "lay", HeightRequest = 60, BackgroundColor = MColors.Pink, Children = { new CLabel { Text = "in layout" } } };
            c.ShowNative(new VerticalStackLayout { Padding = 20, Spacing = 12, Children = { label, button, layout } });
            await Loaded<IView>(c, "lay");
            await c.Settle(300);
            var ve = typeof(VisualElement);
            log.Add($"MAUI 11 keyboard navigation: VisualElement.TabIndex {(ve.GetProperty("TabIndex") is null ? "absent" : "present")}, IsTabStop {(ve.GetProperty("IsTabStop") is null ? "absent" : "present")}; " +
                $"any Controls type with TabIndex: {typeof(View).Assembly.GetTypes().Any(t => t.GetProperty("TabIndex") is not null)}");
            foreach (var (name, view) in new (string, View)[] { ("label", label), ("button", button), ("layout", layout) })
            {
                log.Add($"{name} bare: {DesktopPlatform.Attached(view)}");
                foreach (var (kind, attach) in DeskKinds())
                {
                    var undo = attach(view);
                    await c.Settle(150);
                    var after = DesktopPlatform.Attached(view);
                    var tip = kind == "tooltip" ? $" tooltip '{DesktopPlatform.NativeToolTip(view)}'" : "";
                    undo();
                    await c.Settle(150);
                    log.Add($"{name} +{kind}: {after}{tip}\n      removed: {DesktopPlatform.Attached(view)}{(kind == "tooltip" ? $" tooltip '{DesktopPlatform.NativeToolTip(view)}'" : "")}");
                }
            }
            Check(log.Count > 3, "the attachment reader logged the views");
        }
        finally
        {
            A11yDump("I1 attachment [native]", log);
        }
    }

    /// <summary>A Comet-style view with MAUI's core context-flyout and tooltip interfaces, rendered by MAUI's stock LabelHandler.</summary>
    private sealed class DeskProtoLabel : DirectControl, ILabel, IContextFlyoutElement, IToolTipElement
    {
        public string Text { get; set; } = "proto";
        public Microsoft.Maui.Font Font => Microsoft.Maui.Font.Default;
        public Color TextColor => MColors.Black;
        public double CharacterSpacing => 0;
        public TextAlignment HorizontalTextAlignment => TextAlignment.Start;
        public TextAlignment VerticalTextAlignment => TextAlignment.Center;
        public Thickness Padding => default;
        public double LineHeight => -1;
        public TextDecorations TextDecorations => TextDecorations.None;
        public IFlyout? ContextFlyout { get; set; }
        public ToolTip? ToolTip { get; set; }
    }

    /// <summary>
    /// I1 [direct]: Reactor's direct views have no gesture-recognizer collection (they aren't Controls views). Measures what
    /// a direct label's native view accepts: a native tap and hover recognizer added by hand (with its user interaction as
    /// MAUI leaves it, then enabled), MAUI's own tooltip call on it, and a Comet-style view implementing MAUI's core
    /// <c>IContextFlyoutElement</c> and <c>IToolTipElement</c> under the stock handler.
    /// </summary>
    private static async Task DeskAttachDirect(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            c.Show(VStack(12, Label("direct label").AutomationId("dl").BackgroundColor(MColors.LightBlue).Size(220, 50), Button("direct button").AutomationId("db")).Padding(20),
                DirectHandlers.CreateRegistry());
            var dl = await Loaded<IView>(c, "dl");
            var db = await Loaded<IView>(c, "db");
            await c.Settle(300);
            log.Add($"dl: {dl.GetType().Name}, Controls view {dl is View}, IGestureRecognizers {dl is IGestureRecognizers}; {DesktopPlatform.Attached(dl)}");
            log.Add($"db: {db.GetType().Name}; {DesktopPlatform.Attached(db)}");

            // A native tap recognizer and a hover recognizer on the direct label, added by hand.
            var taps = 0;
            var hovers = new List<string>();
            Action undo = () => { };
#if IOS || MACCATALYST
            var ui = (UIKit.UIView)A11yPlatform.Native(dl)!;
            var tap = new UIKit.UITapGestureRecognizer(() => taps++);
            var hover = new UIKit.UIHoverGestureRecognizer(r => hovers.Add(r.State.ToString()));
            var interactionBefore = ui.UserInteractionEnabled;
            ui.AddGestureRecognizer(tap);
            ui.AddGestureRecognizer(hover);
            undo = () => { ui.RemoveGestureRecognizer(tap); ui.RemoveGestureRecognizer(hover); };
            log.Add($"native recognizers added by hand: user interaction as MAUI left it {interactionBefore}; {DesktopPlatform.Attached(dl)}");
#elif ANDROID
            var av = (Android.Views.View)A11yPlatform.Native(dl)!;
            log.Add($"android direct label before listeners: {DesktopPlatform.Attached(dl)}");
            av.Click += (_, _) => taps++;
            av.Hover += (_, e) => { hovers.Add(e.Event?.Action.ToString() ?? "?"); e.Handled = false; };
            log.Add($"click and hover listeners added by hand: {DesktopPlatform.Attached(dl)}");
#endif
            async Task Probe(string when)
            {
                taps = 0;
                hovers.Clear();
                var center = DeskCenter(dl);
                string how;
                if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
                {
                    DesktopPlatform.MacMouse(c.Window, DesktopPlatform.MouseMoved, new Point(center.X - 150, center.Y));
                    await DesktopPlatform.MacPath(c.Window, [center, new Point(center.X + 5, center.Y), new Point(center.X + 300, center.Y)]);
                    DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftDown, center);
                    await Task.Delay(60);
                    DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftUp, center);
                    how = "mac injected hover path and click";
                }
                else if (DeviceInfo.Platform == DevicePlatform.Android)
                {
                    how = await DesktopPlatform.AndroidHoverPath(c.Window, [new Point(center.X - 150, center.Y), center, new Point(center.X + 300, center.Y)]);
                    how += "; " + await DesktopPlatform.AndroidMouseClick(c.Window, center, secondary: false);
                }
                else how = DesktopPlatform.HostTap(dl, center) ? "ios host tap" : "no driver (no host)";
                await c.Settle(1500);
                log.Add($"{when}: {how} → taps {taps}, hover [{string.Join(",", hovers)}]");
            }
            await Probe("as MAUI left it");
#if MACCATALYST
            DesktopPlatform.MacUseCGEvents = true;
            await Probe("as MAUI left it, Quartz-built events");
            DesktopPlatform.MacUseCGEvents = false;
#endif
            undo();

            // MAUI's own tooltip call (ViewHandler.MapToolTip's body) on the direct label's native view.
            if (A11yPlatform.Native(dl) is { } native)
            {
#if IOS || MACCATALYST || ANDROID
                Microsoft.Maui.Platform.ViewExtensions.UpdateToolTip(
#if ANDROID
                    (Android.Views.View)native,
#else
                    (UIKit.UIView)native,
#endif
                    new ToolTip { Content = "direct tip" });
                log.Add($"UpdateToolTip on the direct label's native: '{DesktopPlatform.NativeToolTip(dl)}'; {DesktopPlatform.Attached(dl)}");
                Microsoft.Maui.Platform.ViewExtensions.UpdateToolTip(
#if ANDROID
                    (Android.Views.View)native,
#else
                    (UIKit.UIView)native,
#endif
                    null);
                log.Add($"UpdateToolTip(null): '{DesktopPlatform.NativeToolTip(dl)}'; {DesktopPlatform.Attached(dl)}");
#endif
            }

            // A Comet-style view with MAUI's core interfaces, under the stock LabelHandler.
            var proto = new DeskProtoLabel { ToolTip = new ToolTip { Content = "proto tip" }, ContextFlyout = new MenuFlyout { new MenuFlyoutItem { Text = "Proto Copy" }, new MenuFlyoutItem { Text = "Proto Paste" } } };
            var handler = new Microsoft.Maui.Handlers.LabelHandler();
            handler.SetMauiContext(c.Window.Handler!.MauiContext!);
            handler.SetVirtualView(proto);
            log.Add($"proto (core IView, stock LabelHandler) connected: {DesktopPlatform.Attached(proto)}; tooltip '{DesktopPlatform.NativeToolTip(proto)}'");
#if MACCATALYST
            var host = ((UIKit.UIWindow)c.Window.Handler!.PlatformView!).RootViewController!.View!;
            var protoView = handler.PlatformView;
            protoView.Frame = new CoreGraphics.CGRect(40, 400, 200, 40);
            host.AddSubview(protoView);
            await c.Settle(300);
            var menus = new List<string>();
            using (DesktopPlatform.MacWatchMenus(menus))
            {
                var at = protoView.ConvertPointToView(new CoreGraphics.CGPoint(50, 20), null);
                DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightDown, new Point(at.X, at.Y));
                await Task.Delay(80);
                DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightUp, new Point(at.X, at.Y));
                await c.Settle(800);
            }
            log.Add($"proto right-click (mac injected): [{string.Join(" | ", menus)}]");
            protoView.RemoveFromSuperview();
#endif
            proto.ContextFlyout = null;
            proto.ToolTip = null;
            handler.UpdateValue(nameof(IContextFlyoutElement.ContextFlyout));
            handler.UpdateValue(nameof(IToolTipElement.ToolTip));
            log.Add($"proto cleared (both remapped): {DesktopPlatform.Attached(proto)}; tooltip '{DesktopPlatform.NativeToolTip(proto)}'");
            ((IElementHandler)handler).DisconnectHandler();
        }
        finally
        {
            A11yDump("I1 attachment [direct]", log);
        }
    }

    // ── I2: pointer ────────────────────────────────────────────────────────

    /// <summary>
    /// I2: PointerGestureRecognizer's events, buttons and positions on a label, a layout with a child, and a label that also
    /// has a tap recognizer: hover in, across and out; a primary click; a secondary click; a press dragged out of bounds.
    /// Drivers per platform (DesktopPlatform); a Controls button clicked by the same driver is the positive control.
    /// </summary>
    private static async Task DeskPointer(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        var clicks = 0;
        try
        {
            var box = new CLabel { Text = "pointer", AutomationId = "pt", WidthRequest = 240, HeightRequest = 120, BackgroundColor = MColors.LightBlue };
            var child = new CLabel { Text = "child", AutomationId = "pc", WidthRequest = 120, HeightRequest = 30, BackgroundColor = MColors.Yellow, HorizontalOptions = LayoutOptions.Start };
            var layout = new VerticalStackLayout { AutomationId = "pl", WidthRequest = 240, HeightRequest = 80, BackgroundColor = MColors.Pink, Padding = 20, Children = { child } };
            var tapped = new CLabel { Text = "tap+pointer", AutomationId = "tp", WidthRequest = 240, HeightRequest = 50, BackgroundColor = MColors.LightGreen };
            var control = new CButton { Text = "control", AutomationId = "ctl" };
            control.Clicked += (_, _) => clicks++;
            var root = new VerticalStackLayout { Padding = 20, Spacing = 16, Children = { box, layout, tapped, control } };

            void Watch(View view, string tag, ButtonsMask buttons)
            {
                var r = new PointerGestureRecognizer { Buttons = buttons };
                string P(PointerEventArgs e, string what) =>
                    $"{tag}:{what}{(e.Button == ButtonsMask.Primary ? "" : ":" + e.Button)}@{DeskPoint(e.GetPosition(view))} w{DeskPoint(e.GetPosition(null))} r{DeskPoint(e.GetPosition(root))}";
                r.PointerEntered += (_, e) => events.Add(P(e, "Entered"));
                r.PointerExited += (_, e) => events.Add(P(e, "Exited"));
                r.PointerMoved += (_, e) => events.Add(P(e, "Moved"));
                r.PointerPressed += (_, e) => events.Add(P(e, "Pressed"));
                r.PointerReleased += (_, e) => events.Add(P(e, "Released"));
                view.GestureRecognizers.Add(r);
            }
            Watch(box, "box", ButtonsMask.Primary | ButtonsMask.Secondary);
            Watch(layout, "lay", ButtonsMask.Primary);
            Watch(child, "child", ButtonsMask.Primary);
            Watch(tapped, "tp", ButtonsMask.Primary);
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => events.Add("tp:Tapped");
            tapped.GestureRecognizers.Add(tap);

            c.ShowNative(root);
            await Loaded<IView>(c, "ctl");
            await c.Settle(400);
            var bf = DesktopPlatform.Frame(box);
            log.Add($"frames: box {bf}, layout {DesktopPlatform.Frame(layout)}, child {DesktopPlatform.Frame(child)}, tp {DesktopPlatform.Frame(tapped)}; box attached {DesktopPlatform.Attached(box)}");
            var bc = bf.Center;
            var lc = DeskCenter(layout);
            var cc = DeskCenter(child);
            var tc = DeskCenter(tapped);
            var outside = new Point(bf.Right + 60, bc.Y);
            async Task Step(string name, Func<Task<string>> drive)
            {
                events.Clear();
                var how = await drive();
                await DeskQuiet(events, 700, 6000);
                log.Add($"{name}: {how}\n      → {DeskTake(events)}");
            }

            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
            foreach (var cgEvents in new[] { false, true })
            {
                DesktopPlatform.MacUseCGEvents = cgEvents;
                log.Add($"── mac events built with {(cgEvents ? "CGEventCreateMouseEvent + eventWithCGEvent:" : "+[NSEvent mouseEventWithType:…]")} ──");
                log.Add($"mac window: {DesktopPlatform.MacDescribe(c.Window)}; post-event access {DesktopPlatform.MacPostAccess()}");
                clicks = 0;
                DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftDown, DeskCenter(control));
                await Task.Delay(60);
                DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftUp, DeskCenter(control));
                await c.Settle(400);
                log.Add($"positive control: injected click on a Controls button → Clicked {clicks}");
                await Step("hover: outside → box centre → +40,+20 → out", async () =>
                {
                    await DesktopPlatform.MacPath(c.Window, [outside, new Point(bf.Right - 5, bc.Y), bc, new Point(bc.X + 40, bc.Y + 20), outside]);
                    return "mac injected mouseMoved";
                });
                await Step("hover: layout → its child → layout → out", async () =>
                {
                    await DesktopPlatform.MacPath(c.Window, [new Point(lc.X + 100, lc.Y + 30), lc, cc, new Point(lc.X + 100, lc.Y + 30), new Point(lc.X + 300, lc.Y)]);
                    return "mac injected mouseMoved";
                });
                await Step("primary click at box centre", async () =>
                {
                    DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftDown, bc);
                    await Task.Delay(80);
                    DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftUp, bc);
                    return "mac injected left down/up";
                });
                await Step("secondary click at box centre", async () =>
                {
                    var menus = new List<string>();
                    using (DesktopPlatform.MacWatchMenus(menus))
                    {
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightDown, bc);
                        await Task.Delay(80);
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightUp, bc);
                        await Task.Delay(300);
                    }
                    return "mac injected right down/up" + (menus.Count > 0 ? $" (menus: {string.Join(" | ", menus)})" : "");
                });
                await Step("press at box centre, drag out, release outside", async () =>
                {
                    DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftDown, bc);
                    await DesktopPlatform.MacPath(c.Window, [new Point(bc.X + 30, bc.Y), new Point(bf.Right - 2, bc.Y), outside], DesktopPlatform.LeftDragged);
                    DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftUp, outside);
                    return "mac injected down, dragged, up";
                });
                await Step("click on tap+pointer label", async () =>
                {
                    DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftDown, tc);
                    await Task.Delay(80);
                    DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftUp, tc);
                    return "mac injected left down/up";
                });
                if (cgEvents) await Step("dispatch-only hover driver on box", () => DesktopPlatform.AppleDriveRecognizers(box, "hover"));
                DesktopPlatform.MacUseCGEvents = false;
            }
            else if (DeviceInfo.Platform == DevicePlatform.Android)
            {
                await Step("hover: outside → box centre → +40,+20 → out", () =>
                    DesktopPlatform.AndroidHoverPath(c.Window, [outside, new Point(bf.Right - 5, bc.Y), bc, new Point(bc.X + 40, bc.Y + 20), outside]));
                await Step("hover: layout → its child → layout → out", () =>
                    DesktopPlatform.AndroidHoverPath(c.Window, [new Point(lc.X + 100, lc.Y + 30), lc, cc, new Point(lc.X + 100, lc.Y + 30), new Point(lc.X + 300, lc.Y)]));
                await Step("host mouse moves: outside → box centre → out", async () =>
                {
                    var ok = DesktopPlatform.HostMouse(box, "MOVE", outside);
                    await Task.Delay(300);
                    DesktopPlatform.HostMouse(box, "MOVE", bc);
                    await Task.Delay(300);
                    DesktopPlatform.HostMouse(box, "MOVE", new Point(bc.X + 40, bc.Y + 20));
                    await Task.Delay(300);
                    DesktopPlatform.HostMouse(box, "MOVE", outside);
                    return ok ? "adb input mouse motionevent MOVE" : "no host";
                });
                await Step("host mouse press/release at box centre", async () =>
                {
                    DesktopPlatform.HostMouse(box, "DOWN", bc);
                    await Task.Delay(300);
                    DesktopPlatform.HostMouse(box, "UP", bc);
                    return "adb input mouse motionevent DOWN/UP";
                });
                await Step("host touch tap at box centre", async () => { DesktopPlatform.HostTap(box, bc); await Task.Delay(200); return "adb input tap"; });
                await Step("in-process mouse primary click at box centre", () => DesktopPlatform.AndroidMouseClick(c.Window, bc, false));
                await Step("in-process mouse secondary click at box centre", () => DesktopPlatform.AndroidMouseClick(c.Window, bc, true));
                await Step("host touch drag from box centre out of bounds", async () => { A11yPlatform.HostDrag(box, 220, 400); await Task.Delay(200); return "adb input motionevent drag"; });
                await Step("host touch tap on tap+pointer label", async () => { DesktopPlatform.HostTap(tapped, tc); await Task.Delay(200); return "adb input tap"; });
            }
            else
            {
                await Step("host hover (W3C mouse) outside → box centre → out", async () =>
                {
                    if (!DesktopPlatform.HostMouse(box, "MOVE", outside)) return "no host driver";
                    await Task.Delay(800);
                    DesktopPlatform.HostMouse(box, "MOVE", bc);
                    await Task.Delay(800);
                    DesktopPlatform.HostMouse(box, "MOVE", outside);
                    return "host W3C pointer move (mouse)";
                });
                await Step("host tap at box centre", async () => DesktopPlatform.HostTap(box, bc) ? "xcuitest tap" : "no host driver");
                await Step("host press-drag from box centre out of bounds", async () =>
                    DesktopPlatform.HostLongDrag(box, bc, outside, 300, 500) ? "xcuitest press 300 ms, drag" : "no host driver");
                await Step("host tap on tap+pointer label", async () => DesktopPlatform.HostTap(tapped, tc) ? "xcuitest tap" : "no host driver");
                await Step("dispatch-only hover driver on box", () => DesktopPlatform.AppleDriveRecognizers(box, "hover"));
            }
            Check(log.Count > 2, "the pointer steps ran");
        }
        finally
        {
            A11yDump("I2 pointer", log);
        }
    }

    // ── I3: pinch ──────────────────────────────────────────────────────────

    /// <summary>
    /// I3: PinchGestureRecognizer's updates (status, per-update scale, origin) for a spread and a close, and again with the
    /// view's own Scale at 2: iOS real XCUITest pinches, Android two fingers in process, Mac Catalyst the dispatch-only
    /// driver (no trackpad magnify can be injected).
    /// </summary>
    private static async Task DeskPinch(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
            // Tall enough for Android's minimum scaling span (27 mm, ScaleGestureDetector) with both fingers on the view.
            var target = new CLabel { Text = "pinch", AutomationId = "reactor-pinch-target", WidthRequest = 240, HeightRequest = DeviceInfo.Platform == DevicePlatform.Android ? 560 : 240, BackgroundColor = MColors.LightBlue, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
            var product = 1.0;
            var pinch = new PinchGestureRecognizer();
            pinch.PinchUpdated += (_, e) =>
            {
                if (e.Status == GestureStatus.Started) product = 1;
                if (e.Status == GestureStatus.Running) product *= e.Scale;
                events.Add($"{e.Status}:{e.Scale:0.###}@{e.ScaleOrigin.X:0.##},{e.ScaleOrigin.Y:0.##}{(e.Status == GestureStatus.Running ? $" Π{product:0.###}" : "")}");
            };
            target.GestureRecognizers.Add(pinch);
            c.ShowNative(new CGrid { Children = { target } });
            await Loaded<IView>(c, "reactor-pinch-target");
            await c.Settle(400);
            log.Add($"target {DesktopPlatform.Frame(target)}; {DesktopPlatform.Attached(target)}");
            var center = DeskCenter(target);
            async Task Pinch(string name, double from, double to)
            {
                events.Clear();
                string how;
                if (DeviceInfo.Platform == DevicePlatform.Android) how = await DesktopPlatform.AndroidPinch(c.Window, center, from, to, 30, 16, vertical: true);
                else if (DeviceInfo.Platform == DevicePlatform.iOS)
                    how = DesktopPlatform.HostPinch(to / from, to > from ? 1.5 : -1.5) ? $"xcuitest pinch scale {to / from:0.##}" : "no host driver";
                else how = await DesktopPlatform.AppleDriveRecognizers(target, "pinch");
                await DeskQuiet(events, 800, 10000);
                log.Add($"{name} (view Scale {target.Scale}): {how}\n      → {DeskTake(events)}");
            }
            await Pinch("spread ×2", 240, 480);
            await Pinch("close ×0.5", 480, 240);
            await Pinch("spread ×2 again", 240, 480);
            target.Scale = 2;
            await c.Settle(300);
            await Pinch("spread ×2 with the view's Scale 2", 240, 480);
            target.Scale = 1;
        }
        finally
        {
            A11yDump("I3 pinch", log);
        }
    }

    // ── I4: drag and drop ───────────────────────────────────────────────────

    private sealed class DeskToken { public override string ToString() => "token"; }

    private static (VerticalStackLayout Root, CLabel Source, View[] Targets) DeskDragTree(List<string> events, DeskToken token)
    {
        var source = new CLabel { Text = "drag me", AutomationId = "ds", WidthRequest = 200, HeightRequest = 60, BackgroundColor = MColors.LightBlue };
        var drag = new DragGestureRecognizer();
        drag.DragStarting += (_, e) =>
        {
            e.Data.Text = "payload";
            e.Data.Properties["obj"] = token;
            events.Add($"DragStarting@{DeskPoint(e.GetPosition(source))} platform {e.PlatformArgs?.GetType().Name ?? "-"}");
        };
        drag.DropCompleted += (_, e) => events.Add($"DropCompleted result {e.PlatformArgs?.GetType().Name ?? "-"}");
        source.GestureRecognizers.Add(drag);

        View Target(string id, string text, Color color, DataPackageOperation accept)
        {
            var t = new CLabel { Text = text, AutomationId = id, WidthRequest = 200, HeightRequest = 90, BackgroundColor = color };
            var drop = new DropGestureRecognizer { AllowDrop = true };
            var overs = 0;
            drop.DragOver += (_, e) =>
            {
                if (overs++ < 2) events.Add($"{id}:DragOver@{DeskPoint(e.GetPosition(t))} text? {e.Data.Properties.Count} props");
                e.AcceptedOperation = accept;
            };
            drop.DragLeave += (_, e) => { events.Add($"{id}:DragLeave (after {overs} overs)"); overs = 0; };
            drop.Drop += async (_, e) =>
            {
                var text = await e.Data.GetTextAsync();
                e.Data.Properties.TryGetValue("obj", out var obj);
                events.Add($"{id}:Drop@{DeskPoint(e.GetPosition(t))} text '{text}' obj {(ReferenceEquals(obj, token) ? "same instance" : obj?.ToString() ?? "absent")} (after {overs} overs) handled {e.Handled}");
                overs = 0;
            };
            t.GestureRecognizers.Add(drop);
            return t;
        }
        var accept = Target("dt", "accepts copy", MColors.LightGreen, DataPackageOperation.Copy);
        var reject = Target("dr", "rejects", MColors.Pink, DataPackageOperation.None);
        var far = Target("dt2", "in another layout", MColors.Yellow, DataPackageOperation.Copy);
        var root = new VerticalStackLayout
        {
            Padding = 20, Spacing = 14,
            Children = { new HorizontalStackLayout { Spacing = 10, Children = { source, accept } }, reject, new VerticalStackLayout { Padding = 10, BackgroundColor = MColors.LightGray, Children = { far } } },
        };
        return (root, source, [accept, reject, far]);
    }

    /// <summary>
    /// I4: DragGestureRecognizer and DropGestureRecognizer: event order, positions, the text and an in-process object through
    /// the package, an accepting target, a rejecting one, one in another layout, and the source itself. Real drags on the
    /// iOS simulators (XCUITest long-press drags) and Android (`input draganddrop`). Mac Catalyst is I4b.
    /// </summary>
    private static async Task DeskDragDrop(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
            var token = new DeskToken();
            var (root, source, targets) = DeskDragTree(events, token);
            c.ShowNative(root);
            await Loaded<IView>(c, "dt2");
            await c.Settle(400);
            log.Add($"source {DesktopPlatform.Attached(source)}; target {DesktopPlatform.Attached(targets[0])}");
            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst) throw new SkipException("Mac Catalyst runs I4b (injected events)");
            var sc = DeskCenter(source);
            foreach (var (name, target) in new (string, IView)[] { ("to the accepting target", targets[0]), ("to the rejecting target", targets[1]), ("to the target in another layout", targets[2]), ("onto the source itself", source) })
            {
                events.Clear();
                var to = name == "onto the source itself" ? new Point(sc.X + 30, sc.Y + 10) : DeskCenter(target);
                var how = DeviceInfo.Platform == DevicePlatform.Android
                    ? DesktopPlatform.HostDragAndDrop(source, sc, to, 2500) ? "adb input draganddrop 2500 ms" : "no host"
                    : DesktopPlatform.HostLongDrag(source, sc, to, 1200, 900) ? "xcuitest press 1200 ms, drag 900 ms" : "no host driver";
                await DeskQuiet(events, 1500, 15000);
                // A session still running when the tree unmounts crashes MAUI's iOS delegate (I4 finding): wait for its end.
                var ending = System.Diagnostics.Stopwatch.StartNew();
                while (events.Count > 0 && !events.Any(e => e.StartsWith("DropCompleted", StringComparison.Ordinal)) && ending.ElapsedMilliseconds < 15000) await Task.Delay(100);
                log.Add($"drag {name}: {how}\n      → {DeskTake(events)}");
            }
        }
        finally
        {
            A11yDump("I4 drag and drop", log);
        }
    }

    /// <summary>
    /// I4b (Mac Catalyst): the same tree, dragged with AppKit events injected in process (down, dragged moves, up). A drag
    /// session reads the window server's cursor, which these events never move, so this measures whether a session starts.
    /// </summary>
    private static async Task DeskDragDropMac(FixtureContext c)
    {
        if (DeviceInfo.Platform != DevicePlatform.MacCatalyst) throw new SkipException("Mac Catalyst only");
        var log = new List<string>();
        var events = new List<string>();
        try
        {
            var (root, source, targets) = DeskDragTree(events, new DeskToken());
            c.ShowNative(root);
            await Loaded<IView>(c, "dt2");
            await c.Settle(400);
            var sc = DeskCenter(source);
            var tc = DeskCenter(targets[0]);
            var path = Enumerable.Range(1, 12).Select(i => new Point(sc.X + (tc.X - sc.X) * i / 12, sc.Y + (tc.Y - sc.Y) * i / 12)).ToList();
            foreach (var cgEvents in new[] { false, true })
            {
                DesktopPlatform.MacUseCGEvents = cgEvents;
                DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftDown, sc);
                await Task.Delay(120);
                await DesktopPlatform.MacPath(c.Window, path, DesktopPlatform.LeftDragged, 40);
                DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftUp, tc);
                await DeskQuiet(events, 1500, 8000);
                log.Add($"mac injected drag to the accepting target ({(cgEvents ? "Quartz-built" : "NSEvent-built")}) → {DeskTake(events)}");
            }
            DesktopPlatform.MacUseCGEvents = false;
        }
        finally
        {
            A11yDump("I4b drag and drop (mac injected)", log);
        }
    }

    // ── I5: context menus ──────────────────────────────────────────────────

    /// <summary>
    /// I5: a MenuFlyout context flyout (an item with an accelerator, a separator, a sub-item, a disabled item) on a label and a
    /// button: what is attached, what a secondary click shows on Mac Catalyst and whether an item runs, an item's text changed
    /// after mount, the flyout replaced, then cleared; a real long press on the iOS simulators and Android.
    /// </summary>
    private static async Task DeskContextMenu(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
            MenuFlyout Flyout(string first)
            {
                var copy = new MenuFlyoutItem { Text = first };
                copy.KeyboardAccelerators.Add(new KeyboardAccelerator { Modifiers = KeyboardAcceleratorModifiers.Cmd, Key = "C" });
                copy.Clicked += (_, _) => events.Add($"Clicked {copy.Text}");
                var deep = new MenuFlyoutItem { Text = "Deep" };
                deep.Clicked += (_, _) => events.Add("Clicked Deep");
                var off = new MenuFlyoutItem { Text = "Disabled", IsEnabled = false };
                off.Clicked += (_, _) => events.Add("Clicked Disabled");
                var more = new MenuFlyoutSubItem { Text = "More" };
                more.Add(deep);
                return new MenuFlyout { copy, new MenuFlyoutSeparator(), more, off };
            }
            var label = new CLabel { Text = "context label", AutomationId = "cm", WidthRequest = 220, HeightRequest = 60, BackgroundColor = MColors.LightBlue };
            var button = new CButton { Text = "context button", AutomationId = "cmb" };
            button.Clicked += (_, _) => events.Add("button Clicked");
            var flyout = Flyout("Copy");
            FlyoutBase.SetContextFlyout(label, flyout);
            FlyoutBase.SetContextFlyout(button, Flyout("Button Copy"));
            c.ShowNative(new VerticalStackLayout { Padding = 20, Spacing = 14, Children = { label, button } });
            await Loaded<IView>(c, "cmb");
            await c.Settle(400);
            log.Add($"label {DesktopPlatform.Attached(label)}; button {DesktopPlatform.Attached(button)}");

            async Task Open(string name, View view, string? perform)
            {
                events.Clear();
                var at = DeskCenter(view);
                string how;
                var menus = new List<string>();
                if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
                {
                    using (DesktopPlatform.MacWatchMenus(menus, perform))
                    {
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightDown, at);
                        await Task.Delay(80);
                        DesktopPlatform.MacMouse(c.Window, DesktopPlatform.RightUp, at);
                        await c.Settle(800);
                        var waited = System.Diagnostics.Stopwatch.StartNew();
                        while (menus.Any(m => m.StartsWith("menu opened", StringComparison.Ordinal)) && !menus.Contains("menu closed") && waited.ElapsedMilliseconds < 4000) await Task.Delay(50);
                        await c.Settle(500);
                    }
                    how = $"mac injected right click ({(DesktopPlatform.MacUseCGEvents ? "Quartz-built" : "NSEvent-built")})";
                }
                else
                {
                    how = DesktopPlatform.HostHold(view, at, 1500) ? "host long press 1.5 s" : "no host driver";
                    await c.Settle(2500);
                    how += "; presented: " + DeskPresentedMenus(c.Window);
                }
                await DeskQuiet(events, 500, 3000);
                log.Add($"{name}: {how}\n      menus [{string.Join(" | ", menus)}] → {DeskTake(events)}");
            }
            await Open("label, perform Copy", label, "Copy");
            await Open("label again, perform Copy", label, "Copy");
            DesktopPlatform.MacUseCGEvents = true;
            await Open("label, Quartz-built events, perform Copy", label, "Copy");
            DesktopPlatform.MacUseCGEvents = false;
            await Open("button, perform Button Copy", button, "Button Copy");
            ((MenuFlyoutItem)flyout[0]).Text = "Copy changed";
            await c.Settle(300);
            await Open("label after the item's text changed", label, null);
            FlyoutBase.SetContextFlyout(label, Flyout("Replaced"));
            await c.Settle(300);
            log.Add($"label after replacing the flyout: {DesktopPlatform.Attached(label)}");
            await Open("label with the replaced flyout, perform Replaced", label, "Replaced");
            FlyoutBase.SetContextFlyout(label, null);
            await c.Settle(300);
            log.Add($"label after clearing: {DesktopPlatform.Attached(label)}");
            await Open("label cleared", label, null);
            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst) Check(log.Any(l => l.Contains("menu opened")), "a secondary click on the label opened a menu (positive control)");
        }
        finally
        {
            A11yDump("I5 context menus", log);
        }
    }

    /// <summary>On iOS, the context-menu or popover views in the window after a long press (none when nothing was presented).</summary>
    private static string DeskPresentedMenus(Window window)
    {
#if IOS || MACCATALYST
        var names = new List<string>();
        foreach (var w in UIKit.UIApplication.SharedApplication.ConnectedScenes.OfType<UIKit.UIWindowScene>().SelectMany(s => s.Windows))
        {
            var pending = new Stack<UIKit.UIView>();
            pending.Push(w);
            while (pending.Count > 0)
            {
                var v = pending.Pop();
                var n = v.GetType().Name;
                if (n.Contains("ContextMenu", StringComparison.OrdinalIgnoreCase) || n.Contains("Popover", StringComparison.OrdinalIgnoreCase) || n.Contains("ToolTip", StringComparison.OrdinalIgnoreCase))
                    names.Add(n);
                foreach (var s in v.Subviews) pending.Push(s);
            }
        }
        return names.Count == 0 ? "none" : string.Join(",", names.Distinct());
#elif ANDROID
        var activity = (Android.App.Activity)window.Handler!.PlatformView!;
        return activity.HasWindowFocus ? "activity has focus (no popup took it)" : "activity lost focus (a popup or menu has it)";
#else
        return "n/a";
#endif
    }

    // ── I6 and I7: the menu bar and keyboard accelerators ──────────────────

    /// <summary>
    /// I6/I7: ContentPage.MenuBarItems with accelerators (Cmd, Ctrl+Shift, an upper-case key with Shift, a key without a
    /// modifier), a separator, a sub-menu and a disabled item: the main menu AppKit builds; an item performed as a click; the
    /// accelerators typed; items added, renamed and disabled at runtime; a page without items; on the iPad, keys from a
    /// hardware keyboard; on Android, the same key combinations.
    /// </summary>
    private static async Task DeskMenuBar(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        Action restore = () => { };
        try
        {
            MenuFlyoutItem Item(string text, KeyboardAcceleratorModifiers mods = KeyboardAcceleratorModifiers.None, string? key = null, bool enabled = true)
            {
                var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
                if (key is not null) item.KeyboardAccelerators.Add(new KeyboardAccelerator { Modifiers = mods, Key = key });
                item.Clicked += (_, _) => events.Add($"Clicked {item.Text}");
                return item;
            }
            MenuBarItem[] Fresh(string suffix)
            {
                var top = new MenuBarItem { Text = "Reactor" };
                top.Add(Item("Reactor Gamma" + suffix));
                top.Add(Item("Reactor Alpha" + suffix, KeyboardAcceleratorModifiers.Cmd, "K"));
                var f = new MenuBarItem { Text = "File" };
                f.Add(Item("Reactor File Item" + suffix, KeyboardAcceleratorModifiers.Cmd, "Y"));
                return [f, top];
            }
            var gamma = Item("Reactor Gamma");
            var custom = new MenuBarItem { Text = "Reactor" };
            custom.Add(gamma);
            custom.Add(Item("Reactor Alpha", KeyboardAcceleratorModifiers.Cmd, "K"));
            custom.Add(Item("Reactor Beta", KeyboardAcceleratorModifiers.Ctrl | KeyboardAcceleratorModifiers.Shift, "J"));
            custom.Add(Item("Reactor Upper", KeyboardAcceleratorModifiers.Cmd | KeyboardAcceleratorModifiers.Shift, "U"));
            custom.Add(Item("Reactor Bare", KeyboardAcceleratorModifiers.None, "G"));
            custom.Add(new MenuFlyoutSeparator());
            var sub = new MenuFlyoutSubItem { Text = "Reactor Sub" };
            sub.Add(Item("Reactor Deep", KeyboardAcceleratorModifiers.Cmd | KeyboardAcceleratorModifiers.Alt, "D"));
            custom.Add(sub);
            custom.Add(Item("Reactor Off", KeyboardAcceleratorModifiers.Cmd, "L", enabled: false));
            var file = new MenuBarItem { Text = "File" };
            file.Add(Item("Reactor File Item", KeyboardAcceleratorModifiers.Cmd, "Y"));
            var typed = new CEntry { AutomationId = "mbe", WidthRequest = 200 };
            var page = new ContentPage { Content = new VerticalStackLayout { Padding = 20, Children = { new CLabel { Text = "menu bar page", AutomationId = "mbp" }, typed } } };
            page.MenuBarItems.Add(file);
            page.MenuBarItems.Add(custom);
            log.Add($"before: BuildMenu ran {DesktopPlatform.BuildMenuCount} times; {DesktopPlatform.MacDescribe(c.Window)}");
            DesktopPlatform.ForceMenuBarWindow = c.Window;
            c.Pages.Set(page);
            await Loaded<IView>(c, "mbp");
            await c.Settle(1500);

            void ReadMenus(string when)
            {
                if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
                    log.Add($"{when}, AppKit main menu:\n      " + string.Join("\n      ", DesktopPlatform.MacMainMenu().Where(l => l.Contains("Reactor") || l.StartsWith("[1]") || l.Contains("File"))));
                log.Add($"{when}, BuildMenu ran {DesktopPlatform.BuildMenuCount} times ({DesktopPlatform.LastBuildPath}); last built: {DesktopPlatform.LastBuiltMenu}");
            }
            ReadMenus("mounted");

            async Task Do(string name, Func<Task<string>> act)
            {
                events.Clear();
                var how = await act();
                await DeskQuiet(events, 600, 4000);
                log.Add($"{name}: {how} → {DeskTake(events)}");
            }
            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
            {
                await Do("perform Reactor > Reactor Gamma", () => Task.FromResult(DesktopPlatform.MacPerformMenuItem("Reactor", "Reactor Gamma")));
                await Do("perform File > Reactor File Item", () => Task.FromResult(DesktopPlatform.MacPerformMenuItem("File", "Reactor File Item")));
                await Do("perform Reactor > Reactor Off (disabled)", () => Task.FromResult(DesktopPlatform.MacPerformMenuItem("Reactor", "Reactor Off")));
                await Do("key ⌘K", () => Task.FromResult(DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('k'), "k", DesktopPlatform.CommandFlag) ? "mac injected key" : "failed"));
                await Do("key ⌃⇧J", () => Task.FromResult(DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('j'), "J", DesktopPlatform.ControlFlag | DesktopPlatform.ShiftFlag) ? "mac injected key" : "failed"));
                await Do("key ⌘⇧U", () => Task.FromResult(DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('u'), "U", DesktopPlatform.CommandFlag | DesktopPlatform.ShiftFlag) ? "mac injected key" : "failed"));
                await Do("key G (no modifier)", () => Task.FromResult(DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('g'), "g") ? "mac injected key" : "failed"));
                await Do("key ⌘⌥D (sub-item)", () => Task.FromResult(DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('d'), "d", DesktopPlatform.CommandFlag | DesktopPlatform.OptionFlag) ? "mac injected key" : "failed"));
                await Do("key ⌘L (disabled item)", () => Task.FromResult(DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('l'), "l", DesktopPlatform.CommandFlag) ? "mac injected key" : "failed"));
                typed.Focus();
                await c.Settle(400);
                await Do("typing g, then h, into a focused entry", async () =>
                {
                    DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('g'), "g");
                    DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('h'), "h");
                    await c.Settle(300);
                    return $"entry focused {typed.IsFocused}, its text '{typed.Text}'";
                });
                typed.Unfocus();
            }
            else if (DesktopPlatform.IsPad || DeviceInfo.Platform == DevicePlatform.Android)
            {
                typed.Focus();
                await c.Settle(600);
                await Do("typing g into a focused entry", async () =>
                {
                    var ok = DesktopPlatform.HostKey("g", 0, 35);
                    await c.Settle(1500);
                    return ok ? $"entry focused {typed.IsFocused}, its text '{typed.Text}'" : "no host";
                });
                typed.Unfocus();
            }
            if (DesktopPlatform.IsPad || DeviceInfo.Platform == DevicePlatform.Android)
            {
                // XCUIKeyModifierFlags: shift 1<<1, control 1<<2, option 1<<3, command 1<<4. Android: CTRL_LEFT 113, SHIFT_LEFT 59, META_LEFT 117, ALT_LEFT 57, K 39, J 38, G 35.
                await Do("key ⌘K", async () => DesktopPlatform.HostKey("k", 1 << 4, 117, 39) ? "host key" : "no host");
                await Do("key ⌃⇧J", async () => DesktopPlatform.HostKey("j", (1 << 2) | (1 << 1), 113, 59, 38) ? "host key" : "no host");
                await Do("key G (no modifier)", async () => DesktopPlatform.HostKey("g", 0, 35) ? "host key" : "no host");
                await Do("key Ctrl+K (Android's Ctrl for Cmd)", async () => DeviceInfo.Platform == DevicePlatform.Android && DesktopPlatform.HostKey("k", 0, 113, 39) ? "host key" : "n/a");
            }

            // Runtime changes: a renamed item, a disabled one, an added one.
            gamma.Text = "Reactor Gamma Renamed";
            ((MenuFlyoutItem)custom[1]).IsEnabled = false;
            custom.Add(Item("Reactor Added", KeyboardAcceleratorModifiers.Cmd, "B"));
            await c.Settle(1500);
            if (DesktopPlatform.IsPad)
            {
                // UIKit rebuilds the iPad's menu lazily, when it is next needed: a key command asks for it.
                await Do("key ⌘B (the added item's accelerator)", async () => DesktopPlatform.HostKey("b", 1 << 4) ? "host key" : "no host");
                await Do("key ⌃⇧J", async () => DesktopPlatform.HostKey("j", (1 << 2) | (1 << 1)) ? "host key" : "no host");
            }
            ReadMenus("after rename, disable and add");
#if IOS || MACCATALYST
            UIKit.UIMenuSystem.MainSystem.SetNeedsRebuild();
            await c.Settle(1500);
            ReadMenus("after a rebuild requested by hand (prototype)");
#endif
            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
            {
                await Do("perform Reactor > Reactor Gamma Renamed", () => Task.FromResult(DesktopPlatform.MacPerformMenuItem("Reactor", "Reactor Gamma Renamed")));
                await Do("perform Reactor > Reactor Added", () => Task.FromResult(DesktopPlatform.MacPerformMenuItem("Reactor", "Reactor Added")));
                await Do("key ⌘K (now disabled)", () => Task.FromResult(DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('k'), "k", DesktopPlatform.CommandFlag) ? "mac injected key" : "failed"));
            }

            // A page without menu bar items.
            var plain = new ContentPage { Content = new CLabel { Text = "plain page", AutomationId = "plain" } };
            c.Pages.Set(plain);
            await Loaded<IView>(c, "plain");
            await c.Settle(1500);
            ReadMenus("a page without items");
            c.Pages.Set(page);
            await Loaded<IView>(c, "mbp");
            await c.Settle(1500);
            ReadMenus("back to the page with items");
            foreach (var round in new[] { " (fresh 1)", " (fresh 2)" })
            {
                page.MenuBarItems.Clear();
                foreach (var item in Fresh(round)) page.MenuBarItems.Add(item);
                await c.Settle(1500);
                ReadMenus($"prototype: the page's items replaced by fresh instances{round}");
                if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
                    await Do($"perform Reactor > Reactor Gamma{round}", () => Task.FromResult(DesktopPlatform.MacPerformMenuItem("Reactor", "Reactor Gamma" + round)));
                if (DesktopPlatform.IsPad)
                {
                    await Do($"key ⌘K{round}", async () => DesktopPlatform.HostKey("k", 1 << 4) ? "host key" : "no host");
                    ReadMenus($"after the key{round}");
                }
            }
            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
                Check(log.Any(l => l.Contains("Reactor Alpha")), "the AppKit main menu lists the page's items (positive control)");
        }
        finally
        {
            restore();
            DesktopPlatform.ForceMenuBarWindow = null;
            A11yDump("I6/I7 menu bar and accelerators", log);
        }
    }

    // ── I8: tooltips ───────────────────────────────────────────────────────

    /// <summary>
    /// I8: ToolTipProperties.Text on a label, a button and a layout: the native tooltip after a set, an update and a clear; on
    /// Android what a tooltip does to long-click and to a tap recognizer; on Mac Catalyst whether an injected hover shows one.
    /// </summary>
    private static async Task DeskToolTip(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
            var label = new CLabel { Text = "tip label", AutomationId = "tt", WidthRequest = 220, HeightRequest = 60, BackgroundColor = MColors.LightBlue };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => events.Add("label Tapped");
            label.GestureRecognizers.Add(tap);
            var button = new CButton { Text = "tip button", AutomationId = "tb" };
            button.Clicked += (_, _) => events.Add("button Clicked");
            var layout = new VerticalStackLayout { AutomationId = "tl", HeightRequest = 50, BackgroundColor = MColors.Pink, Children = { new CLabel { Text = "tip layout" } } };
            c.ShowNative(new VerticalStackLayout { Padding = 20, Spacing = 14, Children = { label, button, layout } });
            await Loaded<IView>(c, "tl");
            await c.Settle(300);
            foreach (var (name, view) in new (string, View)[] { ("label", label), ("button", button), ("layout", layout) })
            {
                var bare = DesktopPlatform.Attached(view);
                ToolTipProperties.SetText(view, "Hello tip");
                await c.Settle(100);
                var set = $"'{DesktopPlatform.NativeToolTip(view)}' {DesktopPlatform.Attached(view)}";
                ToolTipProperties.SetText(view, "Changed tip");
                await c.Settle(100);
                var changed = $"'{DesktopPlatform.NativeToolTip(view)}'";
                ToolTipProperties.SetText(view, 42);
                await c.Settle(100);
                var number = $"'{DesktopPlatform.NativeToolTip(view)}'";
                view.ClearValue(ToolTipProperties.TextProperty);
                await c.Settle(100);
                var cleared = $"'{DesktopPlatform.NativeToolTip(view)}' {DesktopPlatform.Attached(view)}";
                ToolTipProperties.SetText(view, "");
                await c.Settle(100);
                log.Add($"{name}: bare {bare}\n      set {set}\n      changed {changed}; a number {number}\n      cleared {cleared}\n      empty string '{DesktopPlatform.NativeToolTip(view)}'");
            }

            ToolTipProperties.SetText(label, "Hello tip");
            ToolTipProperties.SetText(button, "Hello tip");
            await c.Settle(200);
            var lc = DeskCenter(label);
            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
            {
                var before = DesktopPlatform.MacToolTipWindows();
                await DesktopPlatform.MacPath(c.Window, [new Point(lc.X + 300, lc.Y), lc, new Point(lc.X + 3, lc.Y + 1)]);
                await Task.Delay(2500);
                log.Add($"mac injected hover over the label for 2.5 s: visible windows before [{before}] after [{DesktopPlatform.MacToolTipWindows()}]");
            }
            else if (DesktopPlatform.HostInput)
            {
                events.Clear();
                DesktopPlatform.HostTap(label, lc);
                await DeskQuiet(events, 600, 3000);
                log.Add($"host tap on the label with a tooltip → {DeskTake(events)}");
                DesktopPlatform.HostHold(label, lc, 1500);
                await c.Settle(2500);
                log.Add($"host long press 1.5 s on the label → {DeskTake(events)}; presented {DeskPresentedMenus(c.Window)}");
                DesktopPlatform.HostTap(button, DeskCenter(button));
                await DeskQuiet(events, 600, 3000);
                log.Add($"host tap on the button with a tooltip → {DeskTake(events)}");
                if (DesktopPlatform.IsPad)
                {
                    DesktopPlatform.HostMouse(label, "MOVE", lc);
                    await c.Settle(2500);
                    log.Add($"host hover over the label (W3C mouse): presented {DeskPresentedMenus(c.Window)}");
                }
            }
        }
        finally
        {
            A11yDump("I8 tooltips", log);
        }
    }

    // ── I9: keyboard navigation ────────────────────────────────────────────

    /// <summary>
    /// I9: Tab and Shift-Tab from a hardware keyboard through four entries declared in an order that differs from reading
    /// order (a 2×2 grid declared e1, e3, e2, e4), a button, a switch and an editor: which view has focus after each key. Then
    /// the platforms' own knobs as prototypes: Android's next-focus ids and focusability; on Apple platforms a Tab key command
    /// on the page with priority over the focus system. iPad keys from XCUITest, Android from adb, Mac Catalyst injected.
    /// </summary>
    private static async Task DeskKeyboard(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            IView e1, e2, e3, e4, b, s, ed;
            if (variant == "native")
            {
                CEntry E(string id) => new() { Text = id, AutomationId = id, WidthRequest = 140 };
                var grid = new CGrid { RowDefinitions = { new(), new() }, ColumnDefinitions = { new(), new() }, ColumnSpacing = 10, RowSpacing = 10 };
                var ce1 = E("e1"); var ce3 = E("e3"); var ce2 = E("e2"); var ce4 = E("e4");
                grid.Add(ce1, 0, 0); grid.Add(ce3, 0, 1); grid.Add(ce2, 1, 0); grid.Add(ce4, 1, 1);
                var cb = new CButton { Text = "button", AutomationId = "b" };
                var cs = new CSwitch { AutomationId = "s" };
                var ced = new CEditor { Text = "editor", AutomationId = "ed", HeightRequest = 60 };
                c.ShowNative(new VerticalStackLayout { Padding = 20, Spacing = 12, Children = { grid, cb, cs, ced } });
            }
            else
            {
                c.Show(VStack(12,
                    Grid("Auto,Auto", "*,*",
                        Entry("e1").AutomationId("e1").Width(140).Grid(0, 0),
                        Entry("e3").AutomationId("e3").Width(140).Grid(1, 0),
                        Entry("e2").AutomationId("e2").Width(140).Grid(0, 1),
                        Entry("e4").AutomationId("e4").Width(140).Grid(1, 1)),
                    Button("button").AutomationId("b"),
                    Switch(false).AutomationId("s"),
                    Editor("editor").AutomationId("ed").Height(60)).Padding(20), DirectHandlers.CreateRegistry());
            }
            e4 = await Loaded<IView>(c, "e4");
            e1 = c.ById<IView>("e1"); e2 = c.ById<IView>("e2"); e3 = c.ById<IView>("e3");
            b = c.ById<IView>("b"); s = c.ById<IView>("s"); ed = c.ById<IView>("ed");
            await c.Settle(500);
            var all = new (string, IView)[] { ("e1", e1), ("e2", e2), ("e3", e3), ("e4", e4), ("b", b), ("s", s), ("ed", ed) };
            log.Add($"types: e1 {A11yPlatform.Types(e1)}; b {A11yPlatform.Types(b)}; s {A11yPlatform.Types(s)}; ed {A11yPlatform.Types(ed)}");
            log.Add($"visual: e1 {DesktopPlatform.Frame(e1)}, e2 {DesktopPlatform.Frame(e2)}, e3 {DesktopPlatform.Frame(e3)}, e4 {DesktopPlatform.Frame(e4)}");
            var keyed = new List<string>();
            DesktopPlatform.KeyCommandFired = input => keyed.Add(input == "\t" ? "Tab" : input);

            async Task<string> Key(bool shift)
            {
                if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
                    return DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('\t'), "\t", shift ? DesktopPlatform.ShiftFlag : 0) ? "mac" : "failed";
                // Android: TAB 61, SHIFT_LEFT 59. XCUIKeyModifierFlags shift 1<<1.
                return DesktopPlatform.HostKey("TAB", shift ? 1 << 1 : 0, shift ? [59, 61] : [61]) ? "host" : "none";
            }

            async Task Sequence(string name, int tabs, int shiftTabs, IView? from = null)
            {
                (from ?? e1).Focus();
                await c.Settle(500);
                var seq = new List<string> { "start " + DesktopPlatform.Focused(c.Window, all) };
                var tabsBefore = ((ed as IEditor)?.Text ?? "").Count(ch => ch == '\t');
                string how = "";
                for (var i = 0; i < tabs + shiftTabs; i++)
                {
                    keyed.Clear();
                    how = await Key(shift: i >= tabs);
                    if (how is "none" or "failed") break;
                    await c.Settle(DeviceInfo.Platform == DevicePlatform.MacCatalyst ? 250 : 900);
                    var editorTabs = ((ed as IEditor)?.Text ?? "").Count(ch => ch == '\t');
                    Note($"  [{name}] key {i + 1}: {DesktopPlatform.Focused(c.Window, all)}");
                    seq.Add($"{(i >= tabs ? "⇧Tab" : "Tab")}→{DesktopPlatform.Focused(c.Window, all)}{(keyed.Count > 0 ? $" (command {string.Join(",", keyed)})" : "")}{(editorTabs > tabsBefore ? " (the editor inserted a tab)" : "")}");
                    tabsBefore = editorTabs;
                }
                log.Add($"{name} ({how}): {string.Join(", ", seq)}");
            }

            if (DeviceInfo.Platform != DevicePlatform.MacCatalyst && !(DesktopPlatform.IsPad && DesktopPlatform.HostIos) && DeviceInfo.Platform != DevicePlatform.Android)
                throw new SkipException("no hardware keyboard driver on this device (the iPad with the host driver, Android, Mac Catalyst)");
            var restoreFocus = DesktopPlatform.MacActivate();
            try
            {
                await c.Settle(500);
                await Sequence("Tab ×7, ⇧Tab ×2", 7, 2);

#if ANDROID
            // Android's own knobs: a next-focus chain in declared reading order (e1, e2, e3, e4), and e3 not focusable.
            var natives = new[] { e1, e2, e3, e4 }.Select(v => (Android.Views.View)A11yPlatform.Native(v)!).ToArray();
            foreach (var n in natives) if (n.Id == Android.Views.View.NoId) n.Id = Android.Views.View.GenerateViewId();
            for (var i = 0; i < 3; i++) natives[i].NextFocusForwardId = natives[i + 1].Id;
            await Sequence("prototype: NextFocusForwardId e1→e2→e3→e4", 4, 0);
            natives[2].Focusable = false;
            await Sequence("prototype: and e3 not focusable", 3, 0);
            natives[2].Focusable = true;
            // Two views naming the same next view (e2 and e3 both → e4) hung the app on the Tab from e4 (an ANR, android2 run):
            // the chain keeps one predecessor per view.
            natives[2].NextFocusForwardId = Android.Views.View.NoId;
            natives[1].NextFocusForwardId = natives[3].Id;
            await Sequence("prototype: e1→e2→e4, e3 still focusable with no next", 3, 0);
#elif IOS || MACCATALYST
            var page = (Page)c.Window.Page!;
            var undoTab = DesktopPlatform.AppleAddTabCommand(page, shift: false, priority: true);
            await Sequence("prototype: a Tab key command with priority on the page", 3, 0);
            await Sequence("prototype: the same, starting in the editor", 2, 0, ed);
            undoTab();
            undoTab = DesktopPlatform.AppleAddTabCommand(page, shift: false, priority: false);
            await Sequence("prototype: a Tab key command without priority", 3, 0);
            undoTab();
#endif
            }
            finally
            {
                restoreFocus();
            }
            DesktopPlatform.KeyCommandFired = null;
        }
        finally
        {
            DesktopPlatform.KeyCommandFired = null;
            A11yDump($"I9 keyboard navigation [{variant}]", log);
        }
    }

    // ── I10: what a pan carries ────────────────────────────────────────────

    /// <summary>
    /// I10: a real drag on a label with a pan and a pointer recognizer: each pan update's totals beside the pointer's
    /// positions, and on Apple platforms the native pan recognizer's location and velocity read at each update, to see which
    /// of WinUI's PanGesture fields (translation, delta, velocity, position, start position) MAUI's events can supply.
    /// </summary>
    private static async Task DeskPanData(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
            var target = new CLabel { Text = "pan data", AutomationId = "pd", WidthRequest = 300, HeightRequest = 160, BackgroundColor = MColors.LightBlue };
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var pan = new PanGestureRecognizer();
            pan.PanUpdated += (_, e) =>
            {
                var native = "";
#if IOS || MACCATALYST
                if (A11yPlatform.Outer(target) is UIKit.UIView v && (v.GestureRecognizers ?? []).OfType<UIKit.UIPanGestureRecognizer>().FirstOrDefault() is { } r)
                {
                    var at = r.LocationInView(v);
                    var vel = r.VelocityInView(v);
                    native = $" native@{at.X:0},{at.Y:0} v{vel.X:0},{vel.Y:0}";
                }
#endif
                events.Add($"{clock.ElapsedMilliseconds}ms pan:{e.StatusType}:{e.TotalX:0}:{e.TotalY:0}{native}");
            };
            target.GestureRecognizers.Add(pan);
            var pointer = new PointerGestureRecognizer();
            pointer.PointerPressed += (_, e) => events.Add($"{clock.ElapsedMilliseconds}ms ptr:Pressed@{DeskPoint(e.GetPosition(target))}");
            pointer.PointerMoved += (_, e) => events.Add($"{clock.ElapsedMilliseconds}ms ptr:Moved@{DeskPoint(e.GetPosition(target))}");
            pointer.PointerReleased += (_, e) => events.Add($"{clock.ElapsedMilliseconds}ms ptr:Released@{DeskPoint(e.GetPosition(target))}");
            pointer.PointerExited += (_, e) => events.Add($"{clock.ElapsedMilliseconds}ms ptr:Exited@{DeskPoint(e.GetPosition(target))}");
            target.GestureRecognizers.Add(pointer);
            c.ShowNative(new VerticalStackLayout { Padding = 20, Children = { target } });
            await Loaded<IView>(c, "pd");
            await c.Settle(400);
            log.Add($"target {DesktopPlatform.Frame(target)}; {DesktopPlatform.Attached(target)}");
            var start = new Point(DesktopPlatform.Frame(target).X + 60, DeskCenter(target).Y);

            events.Clear();
            string how;
            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst)
            {
                foreach (var cgEvents in new[] { false, true })
                {
                    DesktopPlatform.MacUseCGEvents = cgEvents;
                    DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftDown, start);
                    await DesktopPlatform.MacPath(c.Window, Enumerable.Range(1, 8).Select(i => new Point(start.X + 18 * i, start.Y)).ToList(), DesktopPlatform.LeftDragged, 30);
                    DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftUp, new Point(start.X + 144, start.Y));
                    await DeskQuiet(events, 800, 4000);
                    log.Add($"mac injected down, 8 drags of 18, up ({(cgEvents ? "Quartz-built" : "NSEvent-built")}) → {DeskTake(events)}");
                }
                DesktopPlatform.MacUseCGEvents = false;
                how = "mac (above)";
            }
            else if (DeviceInfo.Platform == DevicePlatform.Android)
            {
                how = await A11yPlatform.SyntheticDrag(c.Window, target, 150, 0, 8, 30);
                await DeskQuiet(events, 800, 5000);
                log.Add($"in-process drag 150 → {DeskTake(events)}");
                clock.Restart();
                how = A11yPlatform.HostDrag(target, 150, 600) ? "adb input motionevent drag 150" : "no host";
            }
            else how = A11yPlatform.HostDrag(target, 150, 600) ? "xcuitest drag 150 over 600 ms" : "no host driver";
            await DeskQuiet(events, 1000, 8000);
            log.Add($"{how} → {DeskTake(events)}");
        }
        finally
        {
            A11yDump("I10 pan data", log);
        }
    }
}
