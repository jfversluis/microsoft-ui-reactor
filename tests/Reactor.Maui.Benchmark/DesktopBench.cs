using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Reactor.Maui.Benchmark;

/// <summary>
/// Spec 906 §7.7 premise 7, REACTOR_BENCH_MODE=desktop: each gated number with a pinned boundary and an independent
/// comparator measured in the same process, interleaved (rotated arms, median of the measured iterations), allocations by
/// <c>GC.GetAllocatedBytesForCurrentThread()</c> around the boundary on the main thread.
/// <list type="bullet">
/// <item>menu bar: 8 menus × (15 items + a 10-item submenu), every text changed by a render. Boundary: Reactor's diff
/// (<c>MenuBars.Same</c>) and its replacement (<c>MenuBars.Apply</c>), MAUI's <c>BuildMenu</c> excluded. Comparator: the
/// same replacement written with plain MAUI objects. Gate: time ≤ comparator × 1.25 + 0.5 ms, bytes ≤ comparator × 1.25;</item>
/// <item>an equal render: the diff and the callback-only rebind allocate 0 bytes (the comparator: an empty measurement, the
/// counter's floor);</item>
/// <item>a context-menu presentation (Apple): 50 items and 2 submenus, the delegate's configuration call (the UIMenu
/// built) against the same UIActions and menus created directly. Gate: ≤ comparator + 1 ms;</item>
/// <item>the keyboard order: 200 entries declaring TabIndex, reversed by a render: Android's link writes (≤ the views whose
/// neighbours changed) and the recompute's time; a Tab decision's time against a pass-through (reported).</item>
/// </list>
/// </summary>
internal static class DesktopBench
{
    public static async Task RunAsync(Grid host, Label status, Action<string> emit)
    {
        await Task.Delay(500);
        var warmup = BenchTiming.Iterations("REACTOR_BENCH_WARMUP", 2);
        var measured = BenchTiming.Iterations("REACTOR_BENCH_MEASURED", 9);
        emit($"REACTOR_BENCH_ENV {JsonSerializer.Serialize(new Dictionary<string, object> { ["mode"] = "desktop", ["platform"] = DeviceInfo.Platform.ToString(), ["model"] = DeviceInfo.Model, ["version"] = DeviceInfo.VersionString })}");

        // ── The menu bar ────────────────────────────────────────────────────
        static MenuBarItemData[] Menus(int generation) => [.. Enumerable.Range(0, 8).Select(m => Menu($"Menu {m} {generation}",
            [.. Enumerable.Range(0, 15).Select(i => (MenuFlyoutItemBase)MenuItem($"Item {m}.{i} {generation}", static () => { })),
             MenuSubItem($"Sub {m} {generation}", [.. Enumerable.Range(0, 10).Select(i => (MenuFlyoutItemBase)MenuItem($"Sub item {m}.{i} {generation}", static () => { }))])]))];
        static void ByHand(ContentPage page, int generation)
        {
            page.MenuBarItems.Clear();
            for (var m = 0; m < 8; m++)
            {
                var top = new MenuBarItem { Text = $"Menu {m} {generation}" };
                for (var i = 0; i < 15; i++) top.Add(new MenuFlyoutItem { Text = $"Item {m}.{i} {generation}" });
                var sub = new MenuFlyoutSubItem { Text = $"Sub {m} {generation}" };
                for (var i = 0; i < 10; i++) sub.Add(new MenuFlyoutItem { Text = $"Sub item {m}.{i} {generation}" });
                top.Add(sub);
                page.MenuBarItems.Add(top);
            }
        }
        var reactorPage = new ContentPage();
        var mauiPage = new ContentPage();
        var node = new ReactorRoot(MauiHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), _ => { });
        node.Render(Label("menu bench"));
        var nodeOf = node.RootNodeForTests!;
        var menus = new[] { Menus(0), Menus(1) };
        var samples = new Dictionary<string, List<(double Ms, long Bytes)>> { ["reactor"] = [], ["maui"] = [], ["equal"] = [], ["empty"] = [] };
        MenuBars.Apply(nodeOf, reactorPage, menus[1]);
        var liveG = 1;
        for (var iteration = 0; iteration < warmup + measured; iteration++)
        {
            status.Text = $"desktop menu bar {iteration + 1}/{warmup + measured}";
            var g = iteration % 2;
            // The live build's structure with new callbacks (built outside the measurement).
            var equalCopies = new[] { Menus(0), Menus(1) };
            foreach (var arm in Rotate(["reactor", "maui", "equal", "empty"], iteration))
            {
                await BenchTiming.Quiesce();
                var before = GC.GetAllocatedBytesForCurrentThread();
                var clock = Stopwatch.StartNew();
                switch (arm)
                {
                    case "reactor":
                        if (!MenuBars.Same(menus[1 - g], menus[g])) MenuBars.Apply(nodeOf, reactorPage, menus[g]);
                        liveG = g;
                        break;
                    case "maui":
                        ByHand(mauiPage, g);
                        break;
                    case "equal":
                        // The real path of an equal render (PageHandlers): the diff, then the callback-only rebind.
                        if (MenuBars.Same(menus[liveG], equalCopies[liveG])) MenuBars.Rebind(reactorPage, equalCopies[liveG]);
                        break;
                }
                clock.Stop();
                var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (iteration >= warmup) samples[arm].Add((clock.Elapsed.TotalMilliseconds, bytes));
            }
        }
        {
            var r = samples["reactor"];
            var m = samples["maui"];
            var rMs = Median(r.Select(s => s.Ms));
            var mMs = Median(m.Select(s => s.Ms));
            var rBytes = Median(r.Select(s => (double)s.Bytes));
            var mBytes = Median(m.Select(s => (double)s.Bytes));
            emit(Line("menubar", "replacement", new
            {
                reactorMs = rMs, mauiMs = mMs, reactorBytes = rBytes, mauiBytes = mBytes,
                timeBound = mMs * 1.25 + 0.5, bytesBound = mBytes * 1.25,
                passTime = rMs <= mMs * 1.25 + 0.5, passBytes = rBytes <= mBytes * 1.25,
                installFailures = MenuBars.InstallFailures, replacements = MenuBars.Replacements,
            }));
            var equalBytes = Median(samples["equal"].Select(s => (double)s.Bytes));
            var floor = Median(samples["empty"].Select(s => (double)s.Bytes));
            emit(Line("menubar", "equal", new { equalBytes, floor, pass = equalBytes - floor <= 0 }));
        }

        // ── A context-menu presentation (Apple) ─────────────────────────────
#if IOS || MACCATALYST
        {
            var items = new List<MenuFlyoutItemBase>();
            for (var i = 0; i < 48; i++) items.Add(MenuItem($"Item {i}", static () => { }));
            items.Add(MenuSubItem("Sub A", MenuItem("A1", static () => { })));
            items.Add(MenuSubItem("Sub B", MenuItem("B1", static () => { })));
            var root = new ReactorRoot(MauiHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), native =>
            {
                host.Clear();
                if (native is not null) host.Add((IView)native);
            });
            root.Render(VStack(Label("menu").WithContextFlyout(MenuItems([.. items]))));
            await Task.Delay(300);
            var label = (IView)((Layout)host.Children[0]).Children[0];
            var anchor = (UIKit.UIView)(label.Handler!.ContainerView ?? label.Handler.PlatformView)!;
            var interaction = anchor.Interactions.OfType<UIKit.UIContextMenuInteraction>().First();
            var menuDelegate = (UIKit.IUIContextMenuInteractionDelegate)interaction.Delegate!;
            var present = new List<(double Ms, long Bytes)>();
            var direct = new List<(double Ms, long Bytes)>();
            for (var iteration = 0; iteration < warmup + measured; iteration++)
            {
                status.Text = $"desktop context menu {iteration + 1}/{warmup + measured}";
                foreach (var arm in Rotate(["reactor", "direct"], iteration))
                {
                    await BenchTiming.Quiesce();
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    var clock = Stopwatch.StartNew();
                    if (arm == "reactor") _ = menuDelegate.GetConfigurationForMenu(interaction, default);
                    else
                    {
                        var actions = new List<UIKit.UIMenuElement>();
                        for (var i = 0; i < 48; i++) actions.Add(UIKit.UIAction.Create($"Item {i}", null, null, static _ => { }));
                        actions.Add(UIKit.UIMenu.Create("Sub A", null, UIKit.UIMenuIdentifier.None, 0, [UIKit.UIAction.Create("A1", null, null, static _ => { })]));
                        actions.Add(UIKit.UIMenu.Create("Sub B", null, UIKit.UIMenuIdentifier.None, 0, [UIKit.UIAction.Create("B1", null, null, static _ => { })]));
                        var menu = UIKit.UIMenu.Create(string.Empty, null, UIKit.UIMenuIdentifier.None, 0, [.. actions]);
                        _ = UIKit.UIContextMenuConfiguration.Create(null, null, _ => menu);
                    }
                    clock.Stop();
                    var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                    if (iteration >= warmup) (arm == "reactor" ? present : direct).Add((clock.Elapsed.TotalMilliseconds, bytes));
                }
            }
            var pMs = Median(present.Select(s => s.Ms));
            var dMs = Median(direct.Select(s => s.Ms));
            emit(Line("contextmenu", "presentation", new
            {
                reactorMs = pMs, directMs = dMs, bound = dMs + 1, pass = pMs <= dMs + 1,
                reactorBytes = Median(present.Select(s => (double)s.Bytes)), directBytes = Median(direct.Select(s => (double)s.Bytes)),
            }));
            root.Unmount();
            host.Clear();
        }
#endif

        // ── The keyboard order: 200 entries reversed ────────────────────────
        {
            // A Reactor page shown as the window's page (Reactor's page handler, real natives): the order is owned, its
            // endpoints exist, and (Apple) the page hosts KA's decisions.
            var forward = true;
            Element Tree() => Page("order", VStack(2, [.. Enumerable.Range(0, 200).Select(i =>
                (Element)Entry($"e{i}").WithKey($"e{i}").Height(30).TabIndex(forward ? i : 199 - i))]));
            Page? page = null;
            var window = Application.Current!.Windows[0];
            var shown = window.Page;
            var root = new ReactorRoot(MauiHandlers.CreateRegistry(), new MauiRenderScheduler(host.Dispatcher), native =>
            {
                if (native is Page p && !ReferenceEquals(page, p))
                {
                    page = p;
                    window.Page = p;
                }
            });
            root.Render(Tree());
            await Task.Delay(1500);
            TabOrder.Flush();
            var writes = new List<int>();
            var recompute = new List<double>();
            var decision = new List<double>();
            var passThrough = new List<double>();
            const int asks = 200;
            for (var iteration = 0; iteration < warmup + measured; iteration++)
            {
                forward = !forward;
                root.Render(Tree());
                TabOrder.Writes = 0;
                var clock = Stopwatch.StartNew();
                TabOrder.Flush();
                clock.Stop();
                if (iteration >= warmup)
                {
                    writes.Add(TabOrder.Writes);
                    recompute.Add(clock.Elapsed.TotalMilliseconds);
                }
                // A Tab's decision (Apple's host): UIKit's proposal is the order's next, so the decision runs in full and
                // passes without a move; the comparator is the same call shape returning true.
                if (page is not null && TabOrder.OrderOf(page) is { Owned: true, Candidates.Count: > 1 } order)
                {
                    var candidates = order.Candidates;
                    Func<FocusHeading, object, object, bool> pass = static (_, _, _) => true;
                    foreach (var arm in Rotate(["decision", "pass"], iteration))
                    {
                        await BenchTiming.Quiesce();
                        clock = Stopwatch.StartNew();
                        for (var k = 0; k < asks; k++)
                        {
                            var from = candidates[k % (candidates.Count - 1)].Endpoint;
                            var to = candidates[k % (candidates.Count - 1) + 1].Endpoint;
                            _ = arm == "decision" ? TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, from, to) : pass(FocusHeading.Next, from, to);
                        }
                        clock.Stop();
                        if (iteration >= warmup) (arm == "decision" ? decision : passThrough).Add(clock.Elapsed.TotalMilliseconds * 1000 / asks);
                    }
                }
                await Task.Delay(50);
            }
            var owned = page is not null && TabOrder.OrderOf(page) is { Owned: true };
            emit(Line("order", "reverse200", new
            {
                owned,
                hosted = page?.Handler is ReactorPageHandler,
                candidates = page is not null ? TabOrder.OrderOf(page)?.Candidates.Count ?? 0 : 0,
                writes = Median(writes.Select(w => (double)w)), bound = 200, passWrites = writes.All(w => w <= 200),
                recomputeMs = Median(recompute),
                // None where no page hosts the order's decisions (Windows until 4g-2's port): no sample, not infinity.
                decisionUs = decision.Count > 0 ? Median(decision) : (double?)null, passThroughUs = passThrough.Count > 0 ? Median(passThrough) : (double?)null,
            }));
            window.Page = shown;
            await Task.Delay(500);
            root.Unmount();
        }
        emit("REACTOR_BENCH_DONE");
    }

    private static string Line(string leg, string key, object summary) =>
        $"REACTOR_BENCH_RESULT {JsonSerializer.Serialize(new Dictionary<string, object> { ["leg"] = leg, ["key"] = key, ["summary"] = summary })}";

    private static string[] Rotate(string[] arms, int by) => [.. arms.Skip(by % arms.Length), .. arms.Take(by % arms.Length)];

    private static double Median(IEnumerable<double> values)
    {
        var list = values.Order().ToList();
        return list.Count == 0 ? double.NaN : list[list.Count / 2];
    }
}
