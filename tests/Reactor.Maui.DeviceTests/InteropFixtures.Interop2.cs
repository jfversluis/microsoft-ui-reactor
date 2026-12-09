using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
using MauiHybridWebView = Microsoft.Maui.Controls.HybridWebView;

namespace Reactor.Maui.DeviceTests;

// Spec 907 §4.5 (4f-2): the gate fixtures that need no third-party library (the default suite, every platform). Both
// registries; no assertion retries; every zero check has its positive control in the same fixture.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> Interop2Fixtures() =>
    [
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Behavior_Late [{v}]", c => BhLate(c, v), 120)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"HybridWebView_Messages [{v}]", c => HwMessages(c, v), 180)),
        new("HybridWebView_Retained", HwRetained, 180),
#if REACTOR_INTEROP
        .. Interop2LibraryFixtures(),
#endif
    ];

    // ── Behavior_Late (B6 through .Behavior; BH1, BH3, BH4) ─────────────────

    /// <summary>
    /// A plain and a platform behavior that a later render adds to a hosted label that is already loaded: each attaches once,
    /// synchronously inside the render (BH4: the platform behavior with the platform view); three more renders attach
    /// nothing (BH1); the label's removal detaches each once (BH3; MAUI alone never detaches the plain one, B1). Positive
    /// control: a platform behavior the app attached in <c>.OnMount</c> before is untouched by the add and the renders.
    /// </summary>
    private static async Task BhLate(FixtureContext c, string variant)
    {
        var events = new List<string>();
        IopCountingPlatformBehavior? control = null;
        Element Tree(int n, bool late, bool shown = true)
        {
            var label = Label($"late {n}").AutomationId("bl-label")
                .OnMount(v => v.Behaviors.Add(control = new IopCountingPlatformBehavior(events, "control")));
            if (late)
            {
                label = label
                    .Behavior(() => new IopCountingBehavior(events, "plain"))
                    .Behavior(() => new IopCountingPlatformBehavior(events, "platform"));
            }
            return VStack(8, Label("bl").AutomationId("bl-top"), shown ? label : null);
        }
        c.Show(Tree(0, late: false), HostRegistry(variant));
        var view = await Loaded<CLabel>(c, "bl-label");
        await c.WaitFor(() => { lock (events) return events.Any(e => e.StartsWith("control:pattach", StringComparison.Ordinal)); },
            "the control platform behavior to attach (the instrument)");
        await c.Settle(300);
        var platformId = LifeProbe.IdOf(view.Handler!.PlatformView!);
        string[] Snapshot() { lock (events) return [.. events]; }
        Check(Snapshot().SequenceEqual([$"control:pattach({platformId})"]), $"before the add: [{string.Join(", ", Snapshot())}]");

        c.Render(Tree(1, late: true));
        var atAdd = Snapshot(); // read before any await: the attach happened inside the render
        Check(ReferenceEquals(view, c.TryFind<CLabel>(v => v.AutomationId == "bl-label")), "the same native view after the add (already a Controls view)");
        Check(atAdd.SequenceEqual([$"control:pattach({platformId})", "plain:attach", $"platform:pattach({platformId})"]),
            $"attached once each, inside the render, with the platform view: [{string.Join(", ", atAdd)}]");

        c.Render(Tree(2, late: true));
        c.Render(Tree(3, late: true));
        c.Render(Tree(4, late: true));
        await c.Settle(600);
        Check(Snapshot().SequenceEqual(atAdd), $"three renders attached nothing more: [{string.Join(", ", Snapshot())}]");
        Equal(3, view.Behaviors.Count, "behaviors on the view (the app's and Reactor's two)");

        c.Render(Tree(5, late: true, shown: false));
        await c.WaitFor(() => { lock (events) return events.Contains("plain:detach"); }, "the plain behavior to detach at the removal", 5000);
        await c.Settle(600);
        var after = Snapshot()[atAdd.Length..];
        Equal(1, after.Count(e => e == "plain:detach"), $"plain detaches at the removal: [{string.Join(", ", after)}]");
        Equal(1, after.Count(e => e.StartsWith("platform:pdetach", StringComparison.Ordinal)), $"platform detaches once at the removal: [{string.Join(", ", after)}]");
        Check(!after.Any(e => e.StartsWith("plain:attach", StringComparison.Ordinal) || e.StartsWith("platform:pattach", StringComparison.Ordinal)),
            $"nothing attached again: [{string.Join(", ", after)}]");
        Check(view.Behaviors.Count == 1 && ReferenceEquals(view.Behaviors[0], control),
            $"only the app's behavior is left on the view ({view.Behaviors.Count})");
    }

    // ── HybridWebView_Messages (H1 through the element; HW1, HW3, HW5) ──────

    /// <summary>
    /// The element over the test app's <c>hybrid</c> root: the page's ready message reaches <c>onRawMessageReceived</c>; a .NET →
    /// JS → .NET echo through the ref's <c>SendRawMessage</c>; <c>EvaluateJavaScriptAsync</c> through the ref; a render that
    /// swaps the callback routes the next echo to the new one only; removed, the ref is released and a send to the removed
    /// view raises nothing and reports nothing (positive control: the echoes before); shown again, a new page loads.
    /// </summary>
    private static async Task HwMessages(FixtureContext c, string variant)
    {
        var first = new List<string>();
        var second = new List<string>();
        var web = TypedElementRef.Create<MauiHybridWebView>();
        bool Has(List<string> log, string message) { lock (log) return log.Contains(message); }
        string Dump(List<string> log) { lock (log) return string.Join(", ", log); }
        Element Tree(List<string> log, bool shown) => VStack(8, Label("hw").AutomationId("hw-top"),
            shown ? HybridWebView("hybrid", onRawMessageReceived: m => { lock (log) log.Add(m); }).Height(200).Ref(web).AutomationId("hw-web") : null);
        c.Show(Tree(first, true), HostRegistry(variant));
        await c.WaitFor(() => Has(first, "ready"), "the page's ready message through onRawMessageReceived", 20000);
        var view = web.Current!;
        Check(view is not null, "the ref is bound to the mounted view");

        view!.SendRawMessage("ping");
        await c.WaitFor(() => Has(first, "echo:ping"), "the echo through onRawMessageReceived", 8000);
        var sum = await view.EvaluateJavaScriptAsync("add(2, 3)");
        Equal("5", sum, "EvaluateJavaScriptAsync('add(2, 3)') through the ref");

        c.Render(Tree(second, true));
        await c.Settle(200);
        Check(ReferenceEquals(view, web.Current), "a callback change keeps the view (no remount, HW1)");
        view.SendRawMessage("pong");
        await c.WaitFor(() => Has(second, "echo:pong"), "the echo through the new callback", 8000);
        Check(!Has(first, "echo:pong"), $"the old callback got nothing after the swap: [{Dump(first)}]");

        c.Render(Tree(second, false));
        await c.WaitFor(() => web.Current is null, "the ref to be released at unmount (HW3)");
        await c.Settle(500);
        Exception? afterRemoval = null;
        try { view.SendRawMessage("after"); } catch (Exception ex) { afterRemoval = ex; }
        await c.Settle(1500);
        Check(afterRemoval is null, $"a send to the removed view raised nothing (HW3): {afterRemoval}");
        Check(!Has(second, "echo:after"), $"nothing reported after the unmount: [{Dump(second)}]");

        lock (second) second.Clear();
        c.Render(Tree(second, true));
        await c.WaitFor(() => Has(second, "ready"), "a new page's ready message when shown again (HW4)", 20000);
        Check(!ReferenceEquals(view, web.Current), "shown again: a new view (Reactor released the old one)");
    }

    // ── HybridWebView_Retained (HW4) ────────────────────────────────────────

    /// <summary>
    /// HW4's way to keep a page across removals: the app's own instance through <c>XamlHost(view)</c> (app-owned, OW3). The
    /// page's script state set before the removal is still there when it is shown again, and no new ready message comes.
    /// Positive control: the element form, removed and shown again, loads a new page (HybridWebView_Messages).
    /// </summary>
    private static async Task HwRetained(FixtureContext c)
    {
        var messages = new List<string>();
        bool Has(string message) { lock (messages) return messages.Contains(message); }
        var view = new MauiHybridWebView { HybridRoot = "hybrid", HeightRequest = 200 };
        view.RawMessageReceived += (_, e) => { lock (messages) messages.Add(e.Message ?? "null"); };
        Element Tree(bool shown) => VStack(8, Label("hr").AutomationId("hr-top"), shown ? XamlHost(view) : null);
        c.Show(Tree(true), MauiHandlers.CreateRegistry());
        await c.WaitFor(() => Has("ready"), "the page's ready message", 20000);
        await view.EvaluateJavaScriptAsync("window.kept = 41");
        Equal("42", await view.EvaluateJavaScriptAsync("window.kept + 1"), "the page's state (the instrument)");

        c.Render(Tree(false));
        await c.WaitFor(() => view.Parent is null, "the retained view to leave the tree");
        await c.Settle(500);
        Check(view.Handler is not null, "the retained view kept its handler while out of the tree (OW3)");
        lock (messages) messages.Clear();

        c.Render(Tree(true));
        await c.WaitFor(() => view.Parent is not null && view.IsLoaded, "the retained view to load again");
        await c.Settle(2000);
        Equal("42", await view.EvaluateJavaScriptAsync("window.kept + 1"), "the page's state after the removal and re-show");
        Check(!Has("ready"), $"no new page loaded: [{string.Join(", ", messages)}]");
        view.SendRawMessage("again");
        await c.WaitFor(() => Has("echo:again"), "the kept page still echoes", 8000);
    }
}
