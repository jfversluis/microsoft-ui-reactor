using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 906 §3.8.10 (verification round 1 of PR #25, V4): can Reactor observe UIKit's own end of a drag session beside
// MAUI's DragAndDropDelegate, which receives dropInteraction:sessionDidEnd: and dragInteraction:session:didEndWithOperation:
// but forwards nothing? UIDragInteraction.delegate and UIDropInteraction.delegate are readonly (set by initWithDelegate:),
// so a proxy can't be installed on MAUI's interactions. This measures the alternative that leaves MAUI's untouched: a second,
// observing interaction of Reactor's own on the same view. On demand: REACTOR_DEVICE_TEST_FILTER=Characterize_Desk_I11.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> SessionEndCharacterizationFixtures() =>
    [
        new("Characterize_Desk_I11_SessionEnd", DeskSessionEnd, 300, OnDemand: true),
        new("Characterize_Desk_I12_TextFieldDrop", DeskTextFieldDrop, 300, OnDemand: true),
    ];

#if IOS || MACCATALYST
    private sealed class ObservingDropDelegate(List<string> log, string name) : UIKit.UIDropInteractionDelegate
    {
        public override bool CanHandleSession(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session) { log.Add($"{name} canHandle"); return true; }
        public override void SessionDidEnter(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session) => log.Add($"{name} enter");
        public override UIKit.UIDropProposal SessionDidUpdate(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session)
        {
            if (!log.Contains($"{name} update")) log.Add($"{name} update");
            return new UIKit.UIDropProposal(UIKit.UIDropOperation.Cancel);
        }
        public override void SessionDidExit(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session) => log.Add($"{name} exit");
        public override void SessionDidEnd(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session) => log.Add($"{name} end");
        public override void PerformDrop(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session) => log.Add($"{name} perform");
    }

    private sealed class ObservingDragDelegate(List<string> log, string name) : UIKit.UIDragInteractionDelegate
    {
        public override UIKit.UIDragItem[] GetItemsForBeginningSession(UIKit.UIDragInteraction interaction, UIKit.IUIDragSession session)
        {
            log.Add($"{name} items");
            return [];
        }
        public override void SessionWillBegin(UIKit.UIDragInteraction interaction, UIKit.IUIDragSession session) => log.Add($"{name} willBegin");
        public override void SessionDidEnd(UIKit.UIDragInteraction interaction, UIKit.IUIDragSession session, UIKit.UIDropOperation operation) => log.Add($"{name} didEnd {operation}");
    }

    private sealed class ProbingDropDelegate(List<string> log, UIKit.UIWindow window, Func<UIKit.IUIDropSession, bool> canHandle) : UIKit.UIDropInteractionDelegate
    {
        private string Hit(UIKit.IUIDropSession session)
        {
            var at = session.LocationInView(window);
            var hit = window.HitTest(at, null);
            return hit is null ? "nothing" : $"{hit.Class.Name}";
        }
        public override bool CanHandleSession(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session)
        {
            var result = canHandle(session);
            log.Add($"canHandle@{Hit(session)}={result}");
            return result;
        }
        public override void SessionDidEnter(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session) => log.Add($"enter@{Hit(session)}");
        public override UIKit.UIDropProposal SessionDidUpdate(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session)
        {
            var entry = $"update@{Hit(session)}";
            if (log.Count == 0 || log[^1] != entry) log.Add(entry);
            return new UIKit.UIDropProposal(UIKit.UIDropOperation.Cancel);
        }
        public override void SessionDidExit(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session) => log.Add($"exit@{Hit(session)}");
        public override void SessionDidEnd(UIKit.UIDropInteraction interaction, UIKit.IUIDropSession session) => log.Add("end");
    }

    private static string DeskClass(UIKit.IUIInteraction i) =>
        ObjCRuntime.Runtime.GetNSObject<Foundation.NSObject>(((ObjCRuntime.INativeObject)i).Handle)?.Class.Name ?? "?";

    private static string DeskInteractions(UIKit.UIView view, int depth = 0)
    {
        var own = string.Join("+", view.Interactions.Select(i => DeskClass(i)));
        var line = $"{new string(' ', depth * 2)}{view.Class.Name}{(own.Length > 0 ? $" [{own}]" : "")}";
        return depth > 4 ? line : string.Join("\n#         ", new[] { line }.Concat(view.Subviews.Select(v => DeskInteractions(v, depth + 1))));
    }

    private static UIKit.UIView? DeskOuter(IView view) =>
        view.Handler is IViewHandler h ? (h.ContainerView ?? h.PlatformView) as UIKit.UIView : null;
#endif

    private static async Task DeskTextFieldDrop(FixtureContext c)
    {
        var log = new List<string>();
        var port = InteractionPort.Current;
        View? any = null;
        try
        {
#if IOS || MACCATALYST
            if (!DesktopPlatform.HostInput) throw new SkipException("no host input driver (iOS: REACTOR_HOST_GESTURES=1)");
            var events = new List<string>();
            c.Show(VStack(14,
                Label("plain text").AutomationId("ixtplain").Width(200).Height(60).BackgroundColor(MColors.LightBlue)
                    .Set<LabelElement, CLabel>(l =>
                    {
                        if (l.GestureRecognizers.Count > 0) return;
                        var drag = new DragGestureRecognizer();
                        drag.DropCompleted += (_, _) => events.Add("completed");
                        l.GestureRecognizers.Add(drag);
                    }),
                Entry("", t => events.Add($"entry '{t}'")).AutomationId("ixtentry").Width(220),
                Editor("", t => events.Add($"editor '{t}'")).AutomationId("ixteditor").Width(220).Height(70)).Padding(20), MauiHandlers.CreateRegistry());
            var plain = await Loaded<IView>(c, "ixtplain");
            var entry = c.ById<IView>("ixtentry");
            var editor = c.ById<IView>("ixteditor");
            any = (View)plain;
            await c.Settle(600);
            port.SetWindowObservers(any, false);
            var window = DeskOuter(entry)!.Window!;
            log.Add($"entry native: {DeskInteractions(DeskOuter(entry)!)}");
            log.Add($"editor native: {DeskInteractions(DeskOuter(editor)!)}");
            var hitEntry = window.HitTest(new CoreGraphics.CGPoint(DesktopPlatform.Frame(entry).Center.X, DesktopPlatform.Frame(entry).Center.Y), null);
            log.Add($"hit at the entry: {hitEntry?.Class.Name}; chain: {string.Join(" > ", Chain(hitEntry))}");
            static IEnumerable<string> Chain(UIKit.UIView? v)
            {
                for (var i = 0; v is not null && i < 6; v = v.Superview, i++)
                    yield return v.Class.Name + (v.Interactions.Length > 0 ? $"[{string.Join("+", v.Interactions.Select(x => DeskClass(x)))}]" : "");
            }
            var asked = new HashSet<nint>();
            foreach (var mode in new[] { "none", "window, canHandle only on a session's first ask", "window, canHandle true", "window, canHandle false" })
            {
                var probe = new List<string>();
                UIKit.UIDropInteraction? interaction = null;
                if (mode != "none")
                {
                    var delegate_ = new ProbingDropDelegate(probe, window, session => mode switch
                    {
                        "window, canHandle false" => false,
                        "window, canHandle only on a session's first ask" => asked.Add(((ObjCRuntime.INativeObject)session).Handle),
                        "window, canHandle false over a text input" => window.HitTest(session.LocationInView(window), null) is not (UIKit.UITextField or UIKit.UITextView)
                            && window.HitTest(session.LocationInView(window), null)?.Superview is not (UIKit.UITextField or UIKit.UITextView),
                        _ => true,
                    });
                    interaction = new UIKit.UIDropInteraction(delegate_);
                    window.AddInteraction(interaction);
                    GC.KeepAlive(delegate_);
                    log.Add($"mode {mode}: window interactions {window.Interactions.Length}");
                    foreach (var to in new[] { entry, editor, entry, editor })
                    {
                        events.Clear();
                        probe.Clear();
                        DesktopPlatform.HostLongDrag(plain, DesktopPlatform.Frame(plain).Center, DesktopPlatform.Frame(to).Center, 1200, 900);
                        await c.Settle(5000);
                        log.Add($"  to the {(to == entry ? "entry" : "editor")}: [{string.Join(", ", events.Distinct())}]; probe [{string.Join(", ", probe)}]");
                    }
                    window.RemoveInteraction(interaction);
                    GC.KeepAlive(delegate_);
                }
                else
                {
                    log.Add("mode none");
                    foreach (var to in new[] { entry, editor })
                    {
                        events.Clear();
                        DesktopPlatform.HostLongDrag(plain, DesktopPlatform.Frame(plain).Center, DesktopPlatform.Frame(to).Center, 1200, 900);
                        await c.Settle(5000);
                        log.Add($"  to the {(to == entry ? "entry" : "editor")}: [{string.Join(", ", events.Distinct())}]");
                    }
                }
            }
            Check(true, "measured");
#else
            throw new SkipException("UIKit's drag and drop interactions only");
#endif
        }
        finally
        {
            if (any is not null) port.SetWindowObservers(any, true);
            A11yDump("Characterize_Desk_I12_TextFieldDrop", log);
        }
    }

    private static async Task DeskSessionEnd(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
#if IOS || MACCATALYST
            if (!DesktopPlatform.HostInput) throw new SkipException("no host input driver (iOS: REACTOR_HOST_GESTURES=1)");
            var events = new List<string>();
            Element Tree() => VStack(14,
                // A plain-MAUI source: MAUI's own drag recognizer, no Reactor session.
                Label("plain source").AutomationId("ixplain").Width(200).Height(70).BackgroundColor(MColors.LightBlue)
                    .Set<LabelElement, CLabel>(l =>
                    {
                        if (l.GestureRecognizers.Count > 0) return;
                        var drag = new DragGestureRecognizer();
                        drag.DropCompleted += (_, _) => events.Add("plain DropCompleted");
                        l.GestureRecognizers.Add(drag);
                    }),
                // A Reactor source, for the drag side.
                Label("reactor source").AutomationId("ixrsrc").Width(200).Height(70).BackgroundColor(MColors.LightGreen)
                    .OnDragStart(() => DragData.Text("hello"), onEnd: e => events.Add($"reactor onEnd {e.CompletedOperation}")),
                // A rejecting Reactor target with MAUI's drop interaction, and Reactor's observing one beside it.
                Label("rejects").AutomationId("ixrej2").Width(220).Height(90).BackgroundColor(MColors.Pink)
                    .OnDragOver(a => { events.Add("reactor over"); a.AcceptedOperation = DragOperations.None; }),
                Label("blank").AutomationId("ixblank2").Width(220).Height(90)).Padding(20);
            c.Show(Tree(), MauiHandlers.CreateRegistry());
            var plain = await Loaded<IView>(c, "ixplain");
            var rsrc = c.ById<IView>("ixrsrc");
            var target = c.ById<IView>("ixrej2");
            var blank = c.ById<IView>("ixblank2");
            await c.Settle(600);

            var targetNative = DeskOuter(target)!;
            var mauiDrop = targetNative.Interactions.OfType<UIKit.UIDropInteraction>().Single();
            var mauiDelegate = (Foundation.NSObject)mauiDrop.Delegate!;
            log.Add($"MAUI's drop interaction delegate: {mauiDelegate.Class.Name}; responds to dropInteraction:sessionDidEnd: "
                + $"{mauiDelegate.RespondsToSelector(new ObjCRuntime.Selector("dropInteraction:sessionDidEnd:"))}, to "
                + $"dragInteraction:session:didEndWithOperation: {mauiDelegate.RespondsToSelector(new ObjCRuntime.Selector("dragInteraction:session:didEndWithOperation:"))}");
            log.Add($"UIDropInteraction.delegate settable: {typeof(UIKit.UIDropInteraction).GetProperty("Delegate")?.CanWrite}; UIDragInteraction.delegate settable: {typeof(UIKit.UIDragInteraction).GetProperty("Delegate")?.CanWrite}");

            // A. Reactor's observing drop interaction: none (control), beside MAUI's on the target, or on an ancestor.
            var observed = new List<string>();
            var observer = new ObservingDropDelegate(observed, "observer");
            var ancestorNative = DeskOuter((IView)((View)target).Parent)!;
            foreach (var where in new[] { "none", "target", "ancestor" })
            {
                var observerInteraction = new UIKit.UIDropInteraction(observer);
                var on = where == "target" ? targetNative : where == "ancestor" ? ancestorNative : null;
                on?.AddInteraction(observerInteraction);
                log.Add($"observer on {where}: target interactions {targetNative.Interactions.Length}, ancestor {ancestorNative.Interactions.Length}");
                foreach (var name in new[] { "dropped on the rejecting target", "over the target, dropped on blank" })
                {
                    events.Clear();
                    observed.Clear();
                    var path = name.Contains("blank", StringComparison.Ordinal) ? DesktopPlatform.Frame(blank).Center : DesktopPlatform.Frame(target).Center;
                    DesktopPlatform.HostLongDrag(plain, DesktopPlatform.Frame(plain).Center, path, 1200, 900);
                    await c.Settle(6000);
                    log.Add($"  plain drag {name}: Reactor/MAUI [{string.Join(", ", events.Distinct())}]; observer [{string.Join(", ", observed)}]");
                }
                on?.RemoveInteraction(observerInteraction);
            }

            // B. Reactor's observing drag interaction beside MAUI's on a Reactor source (it vends no items); a control first.
            var rsrcNative = DeskOuter(rsrc)!;
            events.Clear();
            DesktopPlatform.HostLongDrag(rsrc, DesktopPlatform.Frame(rsrc).Center, DesktopPlatform.Frame(blank).Center, 1200, 900);
            await c.Settle(6000);
            log.Add($"control: a Reactor drag dropped on blank: Reactor [{string.Join(", ", events.Distinct())}]; sessions {DragSessions.Active.Count}");
            var dragObserved = new List<string>();
            var dragObserver = new ObservingDragDelegate(dragObserved, "drag observer");
            var dragObserverInteraction = new UIKit.UIDragInteraction(dragObserver) { Enabled = true };
            rsrcNative.AddInteraction(dragObserverInteraction);
            log.Add($"source interactions: {string.Join(",", rsrcNative.Interactions.Select(i => i.GetType().Name))}");
            events.Clear();
            DesktopPlatform.HostLongDrag(rsrc, DesktopPlatform.Frame(rsrc).Center, DesktopPlatform.Frame(blank).Center, 1200, 900);
            await c.Settle(6000);
            log.Add($"a Reactor drag dropped on blank: Reactor [{string.Join(", ", events.Distinct())}]; drag observer [{string.Join(", ", dragObserved)}]; sessions {DragSessions.Active.Count}");
            rsrcNative.RemoveInteraction(dragObserverInteraction);
            Check(true, "measured");
#else
            throw new SkipException("UIKit's drag and drop interactions only");
#endif
        }
        finally
        {
            A11yDump("Characterize_Desk_I11_SessionEnd", log);
        }
    }
}
