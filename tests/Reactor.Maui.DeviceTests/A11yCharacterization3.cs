using Microsoft.Maui.Controls.Shapes;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 905 §4.1 (4d-3), A6 and A7: geometry of the 🧪 look modifiers (opacity, transforms, z-index, clip, shadow) on both
// registries and under RTL; how swipe and pan are recognized. On demand.
public static partial class Fixtures
{
    private static string A11yPx(Rgba p) => $"({p.R:0.00},{p.G:0.00},{p.B:0.00},{p.A:0.00})";

    /// <summary>A window point as a fraction of <paramref name="container"/>'s snapshot.</summary>
    private static (double X, double Y) A11yFraction(IView container, double x, double y)
    {
        var f = Platform.WindowFrame(container);
        return ((x - f.X) / f.Width, (y - f.Y) / f.Height);
    }

    /// <summary>
    /// A6: step 0 is the reference (nothing set); step 1 sets translation, scale, rotation, z-index, opacity, clip and shadow;
    /// step 2 updates each; step 3 clears each. Under LTR, then remounted under a page RTL. Measures layout and presented
    /// frames, model values, pixels (z order, opacity, clip, shadow) and hit tests (z order, clip).
    /// </summary>
    private static async Task A11yGeometry(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var clicks = new Dictionary<string, int> { ["z0"] = 0, ["z1"] = 0, ["c"] = 0 };
        var step = 0;
        ContentPage? page = null;
        Element Tree()
        {
            var set = step is 1 or 2;
            var two = step == 2;
            Element Box(string id, Color color, Func<LabelElement, LabelElement> f) => f(Label(id).FontSize(9).BackgroundColor(color).Size(80, 40).AutomationId(id));
            var z0 = Button("z0", () => clicks["z0"]++).BackgroundColor(MColors.Red).Grid(0, 0).AutomationId("z0");
            var z1 = Button("z1", () => clicks["z1"]++).BackgroundColor(MColors.Blue).Grid(0, 0).AutomationId("z1");
            if (set) z0 = z0.ZIndex(1);
            if (two) z1 = z1.ZIndex(2);
            var o = Label("o").BackgroundColor(MColors.Red).Size(60, 60).HorizontalOptions(LayoutOptions.Start).AutomationId("o");
            if (set) o = o.Opacity(two ? 0.25 : 0.5);
            var clip = Button("c", () => clicks["c"]++).BackgroundColor(MColors.Red).Size(100, 60).HorizontalOptions(LayoutOptions.Start).AutomationId("c");
            if (set) clip = clip.Clip(new RectangleGeometry(two ? new Rect(50, 0, 50, 60) : new Rect(0, 0, 50, 60)));
            var sh = Label("sh").FontSize(9).BackgroundColor(MColors.Red).Size(60, 40).Margin(20).HorizontalOptions(LayoutOptions.Start).VerticalOptions(LayoutOptions.Start).AutomationId("sh");
            if (set) sh = sh.Shadow(new Microsoft.Maui.Controls.Shadow { Brush = new SolidColorBrush(MColors.Black), Offset = two ? new Point(-10, 10) : new Point(10, 10), Radius = 2, Opacity = 1 });
            return VStack(16,
                HStack(30,
                    Box("t", MColors.Red, l => set ? l.Translation(two ? 50 : 30, two ? 10 : 0) : l),
                    Box("s", MColors.Green, l => set ? l.Scale(two ? 1.5 : 0.5) : l),
                    Box("r", MColors.Blue, l => set ? l.Rotation(two ? 60 : 30) : l)).Height(70).AutomationId("row"),
                Grid("60", "120", z0, z1).Size(120, 60).HorizontalOptions(LayoutOptions.Start).AutomationId("zg"),
                Grid("60", "200", o).Size(200, 60).BackgroundColor(MColors.White).HorizontalOptions(LayoutOptions.Start).AutomationId("og"),
                Grid("80", "200", clip).Size(200, 80).BackgroundColor(MColors.White).HorizontalOptions(LayoutOptions.Start).AutomationId("cg"),
                Grid("80", "200", sh).Size(200, 80).BackgroundColor(MColors.White).HorizontalOptions(LayoutOptions.Start).AutomationId("sg"))
                .Padding(20).BackgroundColor(MColors.White).AutomationId("root");
        }

        async Task Measure(string label)
        {
            await c.Drain();
            await c.Settle(350);
            var v = new Dictionary<string, IView>();
            foreach (var id in new[] { "t", "s", "r", "z0", "z1", "zg", "o", "og", "c", "cg", "sh", "sg", "row" }) v[id] = c.ById<IView>(id);
            log.Add($"{label}:");
            foreach (var id in new[] { "t", "s", "r" })
            {
                var p = A11yPlatform.Presented(v[id]);
                log.Add($"    {id}: frame {v[id].Frame.X:0},{v[id].Frame.Y:0} {v[id].Frame.Width:0}x{v[id].Frame.Height:0}; presented (window) {p.X:0},{p.Y:0} {p.Width:0}x{p.Height:0} centre {p.Center.X:0},{p.Center.Y:0}; " +
                    $"model tx {AnimPlatform.Read(v[id], AnimChannel.TranslationX, presented: false):0.#} scale {AnimPlatform.Read(v[id], AnimChannel.Scale, presented: false):0.##} rot {AnimPlatform.Read(v[id], AnimChannel.Rotation, presented: false):0.#}; {A11yPlatform.Direction(v[id])}");
            }
            var zshot = (await Snapshot.CaptureAsync(v["zg"]));
            var zc = A11yPlatform.Presented(v["zg"]).Center;
            var tap = await AnimTap(c, v["zg"], new Dictionary<string, IView> { ["z0"] = v["z0"], ["z1"] = v["z1"] }, clicks, (zc.X, zc.Y));
            log.Add($"    z: pixel near the corner {A11yPx(zshot.At(0.06, 0.12))}; z0 {A11yPlatform.ZOrder(v["z0"])} IView.ZIndex {v["z0"].ZIndex}; z1 {A11yPlatform.ZOrder(v["z1"])} IView.ZIndex {v["z1"].ZIndex}; tap at the centre → {tap}; types {A11yPlatform.Types(v["z0"])} in {A11yPlatform.Types(v["zg"])} (z0.Parent {(v["z0"] as Microsoft.UI.Reactor.Maui.Direct.DirectView)?.Parent?.GetType().Name ?? (v["z0"] as Microsoft.Maui.Controls.Element)?.Parent?.GetType().Name ?? "-"}, zg handler {v["zg"].Handler?.GetType().Name})");
            var op = A11yPlatform.Presented(v["o"]);
            var of = A11yFraction(v["og"], op.Center.X, op.Center.Y);
            var oshot = (await Snapshot.CaptureAsync(v["og"]));
            log.Add($"    opacity: model {AnimPlatform.Read(v["o"], AnimChannel.Opacity, presented: false):0.##}; pixel at o's centre {A11yPx(oshot.At(of.X, of.Y))}; types {A11yPlatform.Types(v["o"])}");
            var cp = A11yPlatform.Presented(v["c"]);
            var cshot = (await Snapshot.CaptureAsync(v["cg"]));
            var leftQ = (cp.X + 25, cp.Center.Y);
            var rightQ = (cp.X + 75, cp.Center.Y);
            var lf = A11yFraction(v["cg"], leftQ.Item1, leftQ.Item2);
            var rf = A11yFraction(v["cg"], rightQ.Item1, rightQ.Item2);
            var cl = await AnimTap(c, v["c"], new Dictionary<string, IView> { ["c"] = v["c"], ["cg"] = v["cg"] }, clicks, leftQ);
            var cr = await AnimTap(c, v["c"], new Dictionary<string, IView> { ["c"] = v["c"], ["cg"] = v["cg"] }, clicks, rightQ);
            log.Add($"    clip: c presented {cp.X:0},{cp.Y:0} {cp.Width:0}x{cp.Height:0} in cg {Platform.WindowFrame(v["cg"]).X:0}; pixel at c's left quarter {A11yPx(cshot.At(lf.X, lf.Y))}, right quarter {A11yPx(cshot.At(rf.X, rf.Y))}; taps: left → {cl}, right → {cr}; types {A11yPlatform.Types(v["c"])}");
            var sp = A11yPlatform.Presented(v["sh"]);
            var sshot = (await Snapshot.CaptureAsync(v["sg"]));
            string S(double x, double y) { var f = A11yFraction(v["sg"], x, y); return A11yPx(sshot.At(f.X, f.Y)); }
            log.Add($"    shadow: sh presented {sp.X:0},{sp.Y:0} {sp.Width:0}x{sp.Height:0}; below-right {S(sp.Right + 6, sp.Bottom + 6)}, below-left {S(sp.X - 6, sp.Bottom + 6)}, right-middle {S(sp.Right + 6, sp.Center.Y)}, left-middle {S(sp.X - 6, sp.Center.Y)}; types {A11yPlatform.Types(v["sh"])}");
        }

        try
        {
            c.Show(Tree(), A11yRegistry(variant));
            await Loaded<IView>(c, "sh");
            page = (ContentPage)c.Window.Page!;
            await Measure("LTR step 0 (reference)");
            var refT = A11yPlatform.Presented(c.ById<IView>("t")).Center.X;
            for (step = 1; step <= 3; step++)
            {
                c.Render(Tree());
                await Measure($"LTR step {step} ({(step == 1 ? "set" : step == 2 ? "update" : "clear")})");
                if (step == 1) Check(Math.Abs(A11yPlatform.Presented(c.ById<IView>("t")).Center.X - refT - 30) < 2, "the presented-frame reader sees a 30-unit translation (positive control)");
                if (step == 1 && variant == "direct")
                {
                    // The proposed fix: MAUI maps ZIndex as a command (ViewHandler.cs 95, 715), which UpdateValue never reaches.
                    c.ById<IView>("z0").Handler?.Invoke(nameof(IView.ZIndex));
                    c.ById<IView>("z1").Handler?.Invoke(nameof(IView.ZIndex));
                    await Measure("LTR step 1, then MAUI's ZIndex command invoked on z0 and z1 (prototype)");
                }
            }
            page.FlowDirection = FlowDirection.RightToLeft;
            step = 0;
            c.Unmount(keepWindowPage: true);
            c.Show(Tree(), A11yRegistry(variant));
            await Loaded<IView>(c, "sh");
            await Measure("RTL step 0 (reference)");
            for (step = 1; step <= 2; step++)
            {
                c.Render(Tree());
                await Measure($"RTL step {step} ({(step == 1 ? "set" : "update")})");
            }
            // Mounted with every value already set (z-index at insertion rather than by an update).
            page.FlowDirection = FlowDirection.MatchParent;
            step = 1;
            c.Unmount(keepWindowPage: true);
            c.Show(Tree(), A11yRegistry(variant));
            await Loaded<IView>(c, "sh");
            await Measure("LTR mounted at step 1");
        }
        finally
        {
            if (page is not null) page.FlowDirection = FlowDirection.MatchParent;
            A11yDump($"A6 geometry [{variant}]", log);
        }
    }

    /// <summary>
    /// A7: OnSwipe and OnPan on Reactor views (both registries; the direct registry renders them as Controls views): which
    /// view and recognizers result, what synthetic drags report (four directions, a short drag, a rotated view, a layout),
    /// a real drag from the host where one runs, and the same under a page RTL.
    /// </summary>
    private static async Task A11yGestures(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var events = new List<string>();
        ContentPage? page = null;
        Element Tree() => VStack(12,
            Label("swipe").BackgroundColor(MColors.LightBlue).Size(260, 100).OnSwipe(d => events.Add($"sw:{d}")).AutomationId("sw"),
            Label("pan").BackgroundColor(MColors.LightGreen).Size(260, 100).OnPan(e => events.Add($"pn:{e.StatusType}:{e.TotalX:0}:{e.TotalY:0}")).AutomationId("pn"),
            Label("rot").BackgroundColor(MColors.Yellow).Size(100, 100).Rotation(90).OnSwipe(d => events.Add($"rt:{d}")).AutomationId("rt"),
            VStack(Label("in stack")).Size(260, 60).BackgroundColor(MColors.Pink).OnSwipe(d => events.Add($"vs:{d}")).AutomationId("vs"))
            .Padding(20).AutomationId("root");

        async Task Drag(string name, string id, double dx, double dy, int steps = 8)
        {
            events.Clear();
            var how = await A11yPlatform.SyntheticDrag(c.Window, c.ById<IView>(id), dx, dy, steps);
            await c.Settle(250);
            // On Apple platforms the driver picks the recognizer of the drag's direction and fires it: dispatch only,
            // it measures no direction, threshold or translation (spec 905 §4 review R8).
            var kind = how.StartsWith("states", StringComparison.Ordinal) ? "dispatch-only driver" : how;
            var panNote = how.StartsWith("states", StringComparison.Ordinal) && id == "pn" ? " (pan values unproven: the driver can't produce a Running update)" : "";
            log.Add($"{name}: {kind} → [{string.Join(", ", events)}]{panNote}");
        }

        async Task Host(string name, string id, double dx, int moveMs)
        {
            events.Clear();
            if (!A11yPlatform.HostDrag(c.ById<IView>(id), dx, moveMs))
            {
                log.Add($"{name}: no host driver on this platform/run");
                return;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 8000 && (events.Count == 0 || clock.ElapsedMilliseconds < moveMs + 1500)) await Task.Delay(50);
            var running = events.Any(e => e.StartsWith("pn:Running:", StringComparison.Ordinal) && e != "pn:Running:0:0");
            log.Add($"{name}: real drag from the host ({dx:0} units, {moveMs} ms) → [{string.Join(", ", events)}]{(id == "pn" ? running ? " (positive control: a non-zero Running update)" : " (UNPROVEN: no non-zero Running update)" : "")}");
        }

        try
        {
            c.Show(Tree(), A11yRegistry(variant));
            await Loaded<IView>(c, "vs");
            await c.Settle(300);
            page = (ContentPage)c.Window.Page!;
            log.Add("views: " + string.Join("; ", new[] { "sw", "pn", "rt", "vs" }.Select(id => $"{id} {A11yPlatform.Types(c.ById<IView>(id))} recognizers [{A11yPlatform.Recognizers(c.ById<IView>(id))}]")));

            await Drag("LTR sw right 200", "sw", 200, 0);
            var positive = events.Count > 0;
            await Drag("LTR sw left 200", "sw", -200, 0);
            await Drag("LTR sw down 150", "sw", 0, 150);
            await Drag("LTR sw up 150", "sw", 0, -150);
            await Drag("LTR sw short right 40", "sw", 40, 0);
            await Drag("LTR pn right 120", "pn", 120, 0);
            await Drag("LTR pn down 60", "pn", 0, 60);
            await Drag("LTR rt (rotated 90°) right 200", "rt", 200, 0);
            await Drag("LTR vs (layout) right 200", "vs", 200, 0);
            await Host("LTR sw host right 200", "sw", 200, 150);
            await Host("LTR pn host right 150", "pn", 150, 600);

            page.FlowDirection = FlowDirection.RightToLeft;
            c.Unmount(keepWindowPage: true);
            c.Show(Tree(), A11yRegistry(variant));
            await Loaded<IView>(c, "vs");
            await c.Settle(300);
            // R8: the targets must really be RTL before any RTL measurement. On the direct registry they are Controls
            // views anchored in a direct layout, which Apple platforms leave LTR (§4.1.1 A2): the prototype repair first.
            foreach (var id in new[] { "sw", "pn" })
            {
                var v = c.ById<IView>(id);
                if (A11yPlatform.IsRtl(v) != true)
                {
                    log.Add($"RTL: {id} is {A11yPlatform.Direction(v)} (not RTL); the prototype anchored repair applied");
                    A11yPlatform.PrototypeDirection(v, FlowDirection.RightToLeft);
                    await c.Settle(200);
                }
                Check(A11yPlatform.IsRtl(v) == true, $"the RTL target {id} is right to left before measuring ({A11yPlatform.Direction(v)})");
            }
            log.Add($"RTL: sw {A11yPlatform.Direction(c.ById<IView>("sw"))}, pn {A11yPlatform.Direction(c.ById<IView>("pn"))}");
            await Drag("RTL sw right 200", "sw", 200, 0);
            await Drag("RTL sw left 200", "sw", -200, 0);
            await Drag("RTL pn right 120", "pn", 120, 0);
            await Host("RTL sw host right 200", "sw", 200, 150);
            await Host("RTL pn host right 150", "pn", 150, 600);
            Check(positive, "a synthetic right drag on the swipe view reports a swipe (positive control)");
        }
        finally
        {
            if (page is not null) page.FlowDirection = FlowDirection.MatchParent;
            A11yDump($"A7 gestures [{variant}]", log);
        }
    }
}
