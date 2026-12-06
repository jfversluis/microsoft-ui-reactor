using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 906 §7.4.8 DL0 (step 0): is the window observer or a Reactor target asked about every genuine in-window drag, a
// menu-preview drag included, and when, relative to the menu's end? On demand: REACTOR_DEVICE_TEST_FILTER=Characterize_Desk_I22.
public static partial class Fixtures
{
    /// <summary>
    /// I22 (DL0): Reactor drag sources — a plain one, one with a prototype context menu, one nested in a plain-MAUI drop
    /// target — dragged by real long-press drags to a Reactor target, a plain-MAUI target, an Entry and a plain area (a
    /// cancel), each case five times. Logged per drag: genuine (the platform began it: the drag-side trace's
    /// <c>sessionWillBegin</c>, or a drop), asked (DL2's latch, by the observer or a Reactor target) and when, and for menu
    /// drags the menu's <c>willEnd</c> and its animation's end. The positive control: a plain drag over the plain area.
    /// </summary>
    private static async Task DeskDragAsks(FixtureContext c)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
#if IOS || MACCATALYST
            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst || !DesktopPlatform.HostIos) throw new SkipException("the iPhone and iPad with the host driver");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string T() => $"@{clock.ElapsedMilliseconds}";
            var token = new IxToken("t");
            Element Source(string id) => Label(id).AutomationId(id).Width(96).Height(64).BackgroundColor(MColors.LightBlue)
                .OnDragStart(() => { events.Add($"{id} DragStarting {T()}"); return token; }, onEnd: e => events.Add($"{id} onEnd {e.CompletedOperation} {T()}"));
            var mauiDrops = 0;
            void PlainDrop(View view)
            {
                if (view.GestureRecognizers.OfType<DropGestureRecognizer>().Any()) return;
                var drop = new DropGestureRecognizer { AllowDrop = true };
                drop.Drop += (_, _) => { mauiDrops++; events.Add($"plain-MAUI drop {T()}"); };
                view.GestureRecognizers.Add(drop);
            }
            // The test-only drag-side trace (I21's) goes on MAUI's delegate class before the measured views' interactions.
            c.Show(VStack(Label("warm").AutomationId("dw").OnDragStart(() => token)), MauiHandlers.CreateRegistry());
            var warm = (View)await Loaded<IView>(c, "dw");
            var mauiDelegate = ((UIKit.UIView)A11yPlatform.Outer(warm)!).Interactions.OfType<UIKit.UIDragInteraction>().First().Delegate;
            log.Add($"trace: {InstallDragTrace(object_getClass(((Foundation.NSObject)mauiDelegate!).Handle))}");
            c.Show(VStack(10,
                HStack(10, Source("dp"), Source("dm"),
                    VStack(Source("dn")).AutomationId("dnc").Padding(12).BackgroundColor(MColors.LightGray).Set<VStackElement, View>(PlainDrop)),
                Label("reactor target").AutomationId("dt").Width(320).Height(70).BackgroundColor(MColors.LightGreen)
                    .OnDrop(_ => events.Add($"reactor drop {T()}")),
                Label("plain-MAUI target").AutomationId("dq").Width(320).Height(70).BackgroundColor(MColors.Khaki).Set<LabelElement, View>(PlainDrop),
                Entry("entry").AutomationId("de").Width(320),
                Label("plain area").AutomationId("da").Width(320).Height(120)).Padding(20), MauiHandlers.CreateRegistry());
            var ids = new[] { "dp", "dm", "dn", "dnc", "dt", "dq", "de", "da" };
            var v = new Dictionary<string, IView>();
            foreach (var id in ids) v[id] = await Loaded<IView>(c, id);
            await c.Settle(600);
            s_dragTrace = events;
            var proto = new ProtoContextMenu(events) { Records = [("Menu Copy", null)], Name = "dm", Stamp = () => $" {T()}" };
            var menuInteraction = new UIKit.UIContextMenuInteraction(proto);
            ((UIKit.UIView)A11yPlatform.Outer((View)v["dm"])!).AddInteraction(menuInteraction);
            DragSessions.AskSeam = (session, by) => events.Add($"{(session.Source as View)?.AutomationId} asked by {by} {T()}");

            var tally = new Dictionary<string, (int Genuine, int Asked, int AskedBeforeMenuEnd)>();
            async Task Case(string name, string from, string to, bool menu, int round)
            {
                events.Clear();
                var start = clock.ElapsedMilliseconds;
                var toPoint = to == "dnc"
                    ? new Point(DesktopPlatform.Frame(v[to]).X + 6, DesktopPlatform.Frame(v[to]).Bottom - 6) // inside the container, off the source
                    : DeskCenter(v[to]);
                DesktopPlatform.HostLongDrag(v[from], DeskCenter(v[from]), toPoint, menu ? 1200 : 700, 900);
                await c.Settle(4500);
                // The iPhone's menu keeps the touch and stays shown: dismissed so the next case isn't blocked.
                if (menu) { menuInteraction.DismissMenu(); await c.Settle(1200); }
                var genuine = events.Any(e => e.Contains("sessionWillBegin") || e.Contains("lift completed at End") || e.Contains(" drop ") || e.StartsWith("reactor drop") || e.StartsWith("plain-MAUI drop"));
                var asked = events.FirstOrDefault(e => e.Contains(" asked by "));
                static long At(string e) => long.Parse(e[(e.LastIndexOf('@') + 1)..].Split(' ')[0]);
                var menuEnd = events.FirstOrDefault(e => e.Contains("menu ended (animation done)"));
                var before = asked is not null && menuEnd is not null && At(asked) <= At(menuEnd);
                var t = tally.GetValueOrDefault(name);
                tally[name] = (t.Genuine + (genuine ? 1 : 0), t.Asked + (genuine && asked is not null ? 1 : 0), t.AskedBeforeMenuEnd + (genuine && before ? 1 : 0));
                string Rel(string e) => $"{e[..e.LastIndexOf('@')]}+{At(e) - start}";
                log.Add($"{name} #{round}: genuine {genuine}; [{string.Join(", ", events.Where(e => e.Contains('@')).Select(Rel))}]");
                // A leaked session (no menu: a cancelled lift) would refuse the next lift (S1): not expected in these
                // cases; logged if it happens.
                if (DragSessions.Active.Any(x => x.Source == (View)v[from])) log.Add($"  {from}: a session still live after the case");
            }
            for (var round = 1; round <= 5; round++)
            {
                await Case("positive control: plain → plain area (cancel)", "dp", "da", false, round);
                await Case("plain → Reactor target", "dp", "dt", false, round);
                await Case("plain → plain-MAUI target", "dp", "dq", false, round);
                await Case("plain → Entry", "dp", "de", false, round);
                await Case("menu preview → Reactor target", "dm", "dt", true, round);
                await Case("menu preview → plain area (cancel)", "dm", "da", true, round);
                await Case("nested in a plain-MAUI target → plain area", "dn", "da", false, round);
                await Case("nested in a plain-MAUI target → inside its container (cancel)", "dn", "dnc", false, round);
            }
            log.Add("tally (genuine / asked / asked before the menu's end):");
            foreach (var (name, t) in tally) log.Add($"  {name}: {t.Genuine} / {t.Asked} / {t.AskedBeforeMenuEnd}");
            Check(tally["positive control: plain → plain area (cancel)"].Asked > 0, "the observer was asked about a plain drag over a plain area (positive control)");
#else
            throw new SkipException("UIKit only");
#endif
        }
        finally
        {
#if IOS || MACCATALYST
            s_dragTrace = null;
            DragSessions.AskSeam = null;
#endif
            A11yDump("I22 drag asks", log);
        }
    }
}
