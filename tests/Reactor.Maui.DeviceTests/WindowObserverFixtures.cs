using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 072 §3.8.10 (V4): Apple's window observer, the observing drop interaction on each window that tells Reactor UIKit's
// own end of a drag session. Every case runs without the observer, then with it, and must land the same (drops onto
// Reactor targets, a native Entry and Editor, and empty space); the one outcome that may differ is the lease of a target
// a plain-MAUI drop rejected, which only the observer releases (H3 on Apple). Filter: Interaction_.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> WindowObserverFixtures() =>
    [
        new("Interaction_DragDrop_WindowObserver", IxWindowObserver, 900),
    ];

    private static async Task IxWindowObserver(FixtureContext c)
    {
        var log = new List<string>();
        var port = InteractionPort.Current;
        View? anyView = null;
        try
        {
#if IOS || MACCATALYST
            var events = new List<string>();
            var ended = new List<DragEndContext>();
            var showRejecting = true;
            var token = new IxToken("card");
            Element Tree() => VStack(10,
                HStack(10,
                    // A plain-MAUI source: MAUI's own recognizer, its own text, no Reactor session.
                    Label("plain text").AutomationId("ixwplain").Width(150).Height(60).BackgroundColor(MColors.LightBlue)
                        .Set<LabelElement, CLabel>(l =>
                        {
                            if (l.GestureRecognizers.OfType<DragGestureRecognizer>().Any()) return;
                            var drag = new DragGestureRecognizer();
                            drag.DropCompleted += (_, _) => events.Add("plain:completed");
                            l.GestureRecognizers.Add(drag);
                        }),
                    Label("reactor").AutomationId("ixwsrc").Width(150).Height(60).BackgroundColor(MColors.LightGreen)
                        .OnDragStart(() => token, onEnd: ended.Add)),
                Label("accepts").AutomationId("ixwacc").Width(220).Height(70).BackgroundColor(MColors.LightYellow)
                    .OnDrop(a => events.Add(a.Data.TryGetTypedPayload<IxToken>(out var t) ? $"acc:drop {t}"
                        : a.Data.TryGetText(out var text) ? $"acc:drop '{text}'" : "acc:drop ?")),
                showRejecting
                    ? Label("rejects").AutomationId("ixwrej").Width(220).Height(70).BackgroundColor(MColors.Pink)
                        .OnDragOver(a => { events.Add("rej:over"); a.AcceptedOperation = DragOperations.None; })
                    : Label("(removed)").Width(220).Height(70).WithKey("removed"),
                // Tall: a drop at its centre lies well inside the field (I12 saw UIKit's own routing vary at a short one's edge).
                Entry("", t => events.Add($"entry '{t}'")).AutomationId("ixwentry").Width(220).Height(70),
                Editor("", t => events.Add($"editor '{t}'")).AutomationId("ixweditor").Width(220).Height(70),
                // Default height: the shape an always-accepting observer broke (I12; the observer's first-ask rule).
                Entry("", t => events.Add($"short entry '{t}'")).AutomationId("ixwshort").Width(220),
                Label("blank").AutomationId("ixwblank").Width(220).Height(70)).Padding(16);
            c.Show(Tree(), MauiHandlers.CreateRegistry());
            var plain = await Loaded<IView>(c, "ixwplain");
            var source = c.ById<IView>("ixwsrc");
            var rejecting = (View)c.ById<IView>("ixwrej");
            anyView = (View)source;
            await c.Settle(600);
            log.Add($"observer on the window after mount: {port.HasRootDragTracker((View)source)}");
            Check(port.HasRootDragTracker((View)source) == true, "a window with a Reactor drag source or drop target has the observer");

            if (DeviceInfo.Platform == DevicePlatform.MacCatalyst || !DesktopPlatform.HostInput)
            {
                PendingManual("Apple's window observer with real drags on Mac Catalyst");
                throw new SkipException(DeviceInfo.Platform == DevicePlatform.MacCatalyst ? "no drag driver on Mac Catalyst (I4b)" : "no host input driver (iOS: REACTOR_HOST_GESTURES=1)");
            }
            var rejectingHandler = rejecting.Handler;

            async Task<string> Run(string name, IView from, string to, bool reactor)
            {
                c.Render(Tree()); // the Entry and Editor back to empty
                await c.Settle(300);
                events.Clear();
                ended.Clear();
                await IxDragTo(from, DesktopPlatform.Frame(from).Center, DesktopPlatform.Frame(c.ById<IView>(to)).Center);
                await IxUntil(() => reactor ? ended.Count > 0 : events.Contains("plain:completed"), 9000);
                await c.Settle(1500);
                var outcome = $"[{string.Join(", ", events.Distinct().Order(StringComparer.Ordinal))}]{(reactor ? $"; onEnd [{string.Join(", ", ended)}]" : "")}";
                log.Add($"  {name}: {outcome}");
                return outcome;
            }

            var cases = new (string Name, IView From, string To, bool Reactor)[]
            {
                ("plain -> Reactor target", plain, "ixwacc", false),
                ("Reactor -> Reactor target", source, "ixwacc", true),
                ("plain -> Entry", plain, "ixwentry", false),
                ("plain -> Editor", plain, "ixweditor", false),
                // The shape an always-accepting observer broke (I12): a short Entry, dropped on at its centre.
                ("plain -> short Entry", plain, "ixwshort", false),
                ("Reactor -> Entry", source, "ixwentry", true),
                ("Reactor -> blank", source, "ixwblank", true),
            };
            // The driver's first touch can be late: a warm-up drag nobody compares.
            await Run("warm-up", plain, "ixwblank", false);
            var outcomes = new Dictionary<string, List<(bool On, string Outcome)>>();
            string? leaseOff = null;
            // Off and on twice, alternating: a difference that is the observer's repeats; the driver's noise doesn't.
            foreach (var on in new[] { false, true, false, true })
            {
                port.SetWindowObservers((View)source, on);
                log.Add($"observer {(on ? "on" : "off")}: installed {port.HasRootDragTracker((View)source)}");
                foreach (var (name, from, to, reactor) in cases)
                {
                    var outcome = await Run(name, from, to, reactor);
                    (outcomes.TryGetValue(name, out var list) ? list : outcomes[name] = []).Add((on, outcome));
                }

                // H3: a plain-MAUI drop the target rejects; MAUI forwards no leave or drop for it.
                await Run("plain -> rejecting target", plain, "ixwrej", false);
                var lease = DragSessions.LeaseOf(rejecting) is { } held ? $"held ({held.Count})" : "released";
                log.Add($"  the rejecting target's lease after the native end: {lease}");
                if (!on) leaseOff ??= lease;
                else
                {
                    Check(events.Contains("rej:over"), "the plain drag reached the rejecting target (positive control)");
                    Check(DragSessions.LeaseOf(rejecting) is null, "with the observer, the rejected visit's lease is released at the native end");
                }
            }
            foreach (var (name, list) in outcomes)
            {
                var distinct = list.Select(o => o.Outcome).Distinct().ToList();
                Check(distinct.Count == 1, $"{name}: the same in every run, with and without the observer ({string.Join(" / ", list.Select(o => $"{(o.On ? "on" : "off")} {o.Outcome}"))})");
            }
            string On(string name) => outcomes[name].Last(o => o.On).Outcome;
            Check(On("plain -> Reactor target").Contains("acc:drop 'plain text'", StringComparison.Ordinal), "a plain-MAUI drop lands on a Reactor target");
            Check(On("Reactor -> Reactor target").Contains("acc:drop card", StringComparison.Ordinal), "a Reactor drop lands on a Reactor target");
            Check(On("plain -> Entry").Contains("entry 'plain text'", StringComparison.Ordinal), "a plain-MAUI drop lands in a native Entry");
            Check(On("plain -> Editor").Contains("editor 'plain text'", StringComparison.Ordinal), "a plain-MAUI drop lands in a native Editor");
            Check(On("plain -> short Entry").Contains("short entry 'plain text'", StringComparison.Ordinal), "a plain-MAUI drop lands in a short native Entry");
            Check(On("Reactor -> blank").Contains("WasCancelled = True", StringComparison.Ordinal), "a drop on empty space cancels");
            log.Add($"without the observer the rejected visit's lease was {leaseOff} (the bug the observer closes, when held)");

            // The target removed after the native end: its handler disconnects, no crash.
            showRejecting = false;
            c.Render(Tree());
            await c.Settle(800);
            log.Add($"rejecting target removed: handler {(rejecting.Handler is null ? "disconnected" : "connected")}, lease {(DragSessions.LeaseOf(rejecting) is null ? "none" : "held")}");
            Check(rejectingHandler is not null && rejecting.Handler is null, "the removed target's handler disconnects");
            Check(DragSessions.Active.Count == 0, "no Reactor session left");
#else
            throw new SkipException("Apple's window observer only (Android: Interaction_DropTarget_Roots)");
#endif
        }
        finally
        {
            if (anyView is not null) port.SetWindowObservers(anyView, true);
            A11yDump("Interaction_DragDrop_WindowObserver", log);
        }
    }
}
