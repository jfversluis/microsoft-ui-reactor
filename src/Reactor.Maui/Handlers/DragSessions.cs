using System.Diagnostics;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Input;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// One drag from a Reactor source (spec 906 §3.3.4 DD2): the payload pinned when it started, the source's allowed
/// operations, its owner, the operation a target committed, and the native lease on the source (DD5).
/// </summary>
internal sealed class DragSession
{
    private static long s_next;

    public long Id { get; } = Interlocked.Increment(ref s_next);
    public View? Source;
    public Node? OwnerNode;
    public SessionOwner? Owner;
    public DragData? Data;
    public DragOperations Allowed;
    public DragOperations Committed;

    /// <summary>Latched by the platform's termination; the rest of the terminal is posted (DD6).</summary>
    public bool Terminated;
    public bool TerminalRan;

    /// <summary>A release reached the source (itself, an ancestor or its page) while it was leased.</summary>
    public bool ReleasedWhileLeased => Source is { } source && DragSessions.LeaseOf(source) is { Released: true };
    public readonly List<Interaction.State> Visited = [];

    /// <summary>The busy targets that hold their native for this drag, which they refused (R1), released at its terminal.</summary>
    public readonly List<Interaction.State> HeldAt = [];

    /// <summary>The platform's own end-of-drag observer (Android), disposed by the terminal.</summary>
    public IDisposable? EndObserver;
    public TimeSpan LastActivity;
    public bool InactivityReported;

    /// <summary>
    /// The platform's identity of this drag (Apple: a <see cref="NativeIdentity"/> holding the native drag session until
    /// the terminal, S2), which its completion carries, so a late completion of an ended drag latches nothing.
    /// <see langword="null"/> where the platform names none (Android, one drag at a time).
    /// </summary>
    public object? NativeKey;

    /// <summary>
    /// DL2 (spec 906 §7.4.8): positive evidence that the platform began this drag — the window observer or a Reactor
    /// target was asked about it, accepted or declined. Latched for good: a session seen is never treated as not-begun.
    /// </summary>
    public bool SeenBegun;

    /// <summary>DL1: the source's touch this session started under (its generation), or -1 when none was down.</summary>
    public long StartTouch = -1;

    /// <summary>DL3: the source's context-menu presentation this session started during, if any.</summary>
    public long? MenuPresentation;
}

/// <summary>Spec 906 §7.4.8 (DL0, DL4): the menu path's switch and its disagreement counter.</summary>
internal static class DragLiftRules
{
    /// <summary>
    /// DL0: whether the window observer's and Reactor targets' asks are reliable evidence of a begun drag. Measured on the
    /// iPhone and iPad (I22: every genuine drag asked, a menu-preview drag before its menu's end); off, the menu path
    /// releases nothing.
    /// </summary>
    internal static bool MenuPathReliable { get => !t_unreliable; set => t_unreliable = !value; }

    [ThreadStatic] private static bool t_unreliable;

    [ThreadStatic] private static int t_undecided;

    /// <summary>DL4: menu ends whose evidence disagreed (kept, a diagnostic logged); read by the device fixtures.</summary>
    internal static int UndecidedMenuLifts { get => t_undecided; set => t_undecided = value; }
}

/// <summary>Drag sources and drop targets (spec 906 §3.3.4): sessions, negotiation, visits, the lease and the terminal.</summary>
internal static class DragSessions
{
    /// <summary>The <c>DataPackage.Properties</c> key a Reactor drag carries its session under.</summary>
    internal const string PackageKey = "Microsoft.UI.Reactor.DragSession";

    /// <summary>A session that sees no drag activity this long logs once and asks the platform to cancel; it is never released (DD6).</summary>
    internal static readonly TimeSpan InactivityLimit = TimeSpan.FromSeconds(60);

    /// <summary>
    /// A native held through every disconnect while a platform drag can still call MAUI's delegate on it (DD5): a drag's
    /// source for its session, and a drop target for its visit (MAUI's iOS drop delegate dereferences the target's handler
    /// when the session exits it). Counted, so a view that is both is held until both end.
    /// </summary>
    internal sealed class Lease
    {
        public int Count;
        public bool PolicyWasSet;
        public HandlerDisconnectPolicy PriorPolicy;
        public bool Released;
        public Node? Node;
    }

    [ThreadStatic] private static Dictionary<View, Lease>? t_leases;

    private static Dictionary<View, Lease> Leases => t_leases ??= new(ReferenceEqualityComparer.Instance);

    internal static Lease? LeaseOf(View view) => t_leases is { } leases && leases.TryGetValue(view, out var lease) ? lease : null;

    /// <summary>Holds <paramref name="view"/>'s handler: MAUI's <c>DisconnectHandlers</c> skips a Manual view and its subtree.</summary>
    internal static void Acquire(View view, Node node)
    {
        if (!Leases.TryGetValue(view, out var lease))
        {
            lease = new Lease { PolicyWasSet = view.IsSet(HandlerProperties.DisconnectPolicyProperty), PriorPolicy = HandlerProperties.GetDisconnectPolicy(view), Node = node };
            Leases[view] = lease;
            HandlerProperties.SetDisconnectPolicy(view, HandlerDisconnectPolicy.Manual);
        }
        lease.Count++;
    }

    /// <summary>Lets go of one hold; the last restores the prior policy and releases the view if a release reached it meanwhile.</summary>
    internal static void ReleaseLease(View view)
    {
        if (LeaseOf(view) is not { } lease || --lease.Count > 0) return;
        Leases.Remove(view);
        if (lease.PolicyWasSet) HandlerProperties.SetDisconnectPolicy(view, lease.PriorPolicy);
        else view.ClearValue(HandlerProperties.DisconnectPolicyProperty);
        // A release the lease held back now reaches the view (RemovedViews defers it to Unloaded if still loaded). The
        // node says so too when the release came through an ancestor Reactor's walk can't see through (a direct layout).
        if (lease.Released || lease.Node is { Unmounted: true }) RemovedViews.Release(view);
    }

    /// <summary>Ends a target's visit: its state cleared now, its lease after the running dispatch.</summary>
    internal static void EndVisit(Interaction.State target)
    {
        if (target.Visit is not { } visit) return;
        target.Visit = null;
        visit.Session?.Visited.Remove(target); // S5: an ended visit leaves its session's list
        visit.EndObserver?.Dispose();
        visit.EndObserver = null;
        if (visit.Target is { } view)
        {
            visit.Target = null;
            Interaction.Mutate(target.Node, () => ReleaseLease(view));
        }
    }

    [ThreadStatic] private static List<DragSession>? t_active;
    [ThreadStatic] private static Action<string>? t_diagnostic;
    [ThreadStatic] private static int t_terminals;

    /// <summary>Test seam: how many terminals ran on this thread (DD6's exactly-once, counted on device).</summary>
    internal static int Terminals => t_terminals;

    /// <summary>Test seam: forgets this thread's sessions and leases.</summary>
    internal static void ResetForTests()
    {
        t_active?.Clear();
        t_leases?.Clear();
        NativeDragEnds.ResetForTests();
        t_diagnostic = null;
    }

    /// <summary>The sessions whose terminal hasn't run (UI thread).</summary>
    internal static List<DragSession> Active => t_active ??= [];

    [ThreadStatic] private static Action<DragSession, string>? t_askSeam;

    /// <summary>Test seam (DL0): each session's first evidence that its drag began, and who gave it.</summary>
    internal static Action<DragSession, string>? AskSeam { get => t_askSeam; set => t_askSeam = value; }

    /// <summary>DL2: latches that the platform began <paramref name="session"/>'s drag (an ask about it reached Reactor).</summary>
    internal static void NoteBegun(DragSession session, string by)
    {
        if (session.Terminated || session.SeenBegun) return;
        session.SeenBegun = true;
        t_askSeam?.Invoke(session, by);
    }

    /// <summary>DL2: an ask about the native drag <paramref name="dragKey"/> (Apple's window observer, accepted or declined).</summary>
    internal static void NoteAsked(object? dragKey, string by)
    {
        if (dragKey is null || t_active is not { Count: > 0 } active) return;
        foreach (var session in active)
            if (session.NativeKey is not null && Equals(session.NativeKey, dragKey))
            {
                NoteBegun(session, by);
                return;
            }
    }

    /// <summary>Test seam: each diagnostic the sessions log.</summary>
    internal static Action<string>? Diagnostic { get => t_diagnostic; set => t_diagnostic = value; }

    // ── Source ──────────────────────────────────────────────────────────────

    public static void OnDragStarting(View? view, DragStartingEventArgs e)
    {
        using var dispatch = Interaction.Dispatch();
        if (view is null || Interaction.StateOf(view) is not { } state)
        {
            e.Cancel = true;
            return;
        }
        var node = state.Node;
        // The recognizer starting the drag (its DropCompleted is the session's end) and the element's session-level owner
        // (the node and its rebinds): a synchronous render inside a callback that clears, unmounts or rebinds the source
        // (a recycled cell bound to another item) cancels the start.
        var drag = state.Drag;
        var owner = SessionOwner.Of(node);
        // S3: until the session is published the start is the native's too: a callback that replaces the handler (or
        // its native) cancels it. After the start, a session is the element's (SessionOwner).
        var starting = InteractionOwner.Of(node, view);
        // S1: one live drag per source. A second lift while the first runs (UIKit's multi-touch) is refused, and the
        // first is left alone: its end is the platform's to report (and MAUI's, which a plain cancel would lose).
        if (HasLiveSession(state))
        {
            InteractionPort.Current.RefuseDrag(e);
            return;
        }
        if (owner is null || starting is null || !IsCurrent(node, view, state, drag, owner.Value, starting.Value, out var config))
        {
            e.Cancel = true;
            return;
        }
        DragData data;
        string? text;
        try
        {
            // Everything user-supplied runs here, before anything is published: the gate, the payload and its providers.
            if (config.CanDrag is { } canDrag && (!canDrag() || !IsCurrent(node, view, state, drag, owner.Value, starting.Value, out config)))
            {
                e.Cancel = true;
                return;
            }
            data = config.GetData().Resolved();
            text = data.TryGetText(out var resolved) ? resolved : null;
            if (!IsCurrent(node, view, state, drag, owner.Value, starting.Value, out config))
            {
                e.Cancel = true;
                return;
            }
        }
        catch (Exception error)
        {
            e.Cancel = true;
            node.Root.ReportCallbackError(node, error);
            return;
        }

        var port = InteractionPort.Current;
        // S6: the window the source is in now has the end-of-drag observer (a view moved between windows).
        port.EnsureDragObserver(view);
        var session = new DragSession
        {
            StartTouch = state.Lift is { TouchDown: true } touching ? touching.TouchGeneration : -1,
            MenuPresentation = state.Lift is { MenuPresenting: true } presenting ? presenting.MenuPresentation : null,
            Source = view,
            OwnerNode = node,
            Owner = owner,
            Data = data,
            Allowed = config.AllowedOperations ?? DragOperations.All,
            LastActivity = port.Now,
            NativeKey = port.DragStartKey(e),
        };
        // DD5: MAUI's DisconnectHandlers skips a Manual view and its subtree, whichever release reaches it.
        Acquire(view, node);
        (state.DragSessions ??= []).Add(session);
        Active.Add(session);

        e.Data.Properties[PackageKey] = session;
        if (text is not null) e.Data.Text = text;
        // In process only: nothing of the drag leaves the app (no text or snapshot for other apps; Android's local flags).
        port.RestrictDragToProcess(e);
        // Android reports the end to the views attached when it ends: a source whose page went is told by nobody, so the
        // window's own end of the drag is observed too (a confirmed termination, not a timeout). Apple has none that is
        // safe for a source (InteractionPort.ObserveDragEnd).
        session.EndObserver = port.ObserveDragEnd(view, session.NativeKey, () => Latch(session));
        port.Delay(InactivityLimit, () => CheckInactivity(session));
    }

    /// <summary>A drag of this source whose platform end hasn't come (S1).</summary>
    private static bool HasLiveSession(Interaction.State state)
    {
        if (state.DragSessions is not { } sessions) return false;
        foreach (var session in sessions)
            if (!session.Terminated) return true;
        return false;
    }

    /// <summary>
    /// The source is still this element's and this native's (the full owner the start began with, S3), with its
    /// recognizer, its drag source set and no removal pending.
    /// </summary>
    private static bool IsCurrent(Node node, View view, Interaction.State state, DragGestureRecognizer? drag, SessionOwner owner, InteractionOwner starting, out DragSourceConfig config)
    {
        config = null!;
        if (drag is null || !ReferenceEquals(state.Drag, drag) || state.DragRemovalDeferred || InteractionOwner.Of(node, view) != starting
            || SessionOwner.Of(node) != owner) return false;
        if ((node.Element as ViewElement)?.Modifiers?.DragSource is not { } current) return false;
        config = current;
        return true;
    }

    /// <summary>
    /// DD6: MAUI raises <c>DropCompleted</c> while it enumerates the view's recognizers, so this only latches the
    /// termination; the recognizer's removal, the lease's release and <c>onEnd</c> run once that dispatch has unwound.
    /// </summary>
    public static void OnDropCompleted(View? view, DropCompletedEventArgs e)
    {
        if (view is null || Interaction.StateOf(view)?.DragSessions is not { Count: > 0 } sessions) return;
        // The completion's own session (one is live at a time, S1): by the platform's identity where the platform names
        // it (Apple), so a late completion of an ended drag latches nothing.
        var key = InteractionPort.Current.DragEndKey(e);
        foreach (var session in sessions)
        {
            if (session.Terminated) continue;
            if (key is null || session.NativeKey is null || Equals(session.NativeKey, key))
            {
                Latch(session);
                return;
            }
        }
    }

    // ── DL: a lift that never becomes a drag (Apple; spec 906 §7.4.8) ───────

    /// <summary>
    /// DL1: the source's own touch. A live session whose starting touch <b>ended</b> (not cancelled) before any end was
    /// reported never began (a drag that begins cancels the touch, I21): latched as cancelled, through the normal terminal
    /// (posted). DL2 first: a session seen begun is never treated as not-begun.
    /// </summary>
    internal static void OnSourceTouch(Interaction.State state, TouchPhase phase)
    {
        var lift = state.Lift ??= new Interaction.LiftState();
        switch (phase)
        {
            case TouchPhase.Began:
                lift.TouchGeneration++;
                lift.TouchDown = true;
                return;
            case TouchPhase.Cancelled:
                lift.TouchDown = false;
                return;
        }
        var touch = lift.TouchGeneration;
        lift.TouchDown = false;
        if (state.DragSessions is not { Count: > 0 } sessions) return;
        foreach (var session in sessions.ToArray())
            if (!session.Terminated && !session.SeenBegun && session.StartTouch == touch) Latch(session);
    }

    /// <summary>DL3: the source's Reactor context menu asked for its configuration (a presentation starts).</summary>
    internal static void MenuPresentationBegan(View source)
    {
        if (Interaction.StateOf(source) is not { } state) return;
        var lift = state.Lift ??= new Interaction.LiftState();
        lift.MenuPresentation++;
        lift.MenuPresenting = true;
    }

    /// <summary>
    /// DL3, posted from the menu's end animation (a begun drag has been routed by then, I22): a live session that started
    /// during this presentation is released only if the asks are reliable (DL0), neither the observer nor a Reactor target
    /// was asked about it (DL2) and the native session's location reads (0, 0) (DL5, corroboration only). Disagreement
    /// keeps the lease, logs and counts (DL4).
    /// </summary>
    internal static void OnMenuEnded(View source, long presentation)
    {
        if (Interaction.StateOf(source) is not { Lift: { } lift } state) return;
        if (lift.MenuPresentation == presentation) lift.MenuPresenting = false;
        if (!DragLiftRules.MenuPathReliable || state.DragSessions is not { Count: > 0 } sessions) return;
        var port = InteractionPort.Current;
        foreach (var session in sessions.ToArray())
        {
            if (session.Terminated || session.MenuPresentation != presentation) continue;
            // Decided once per presentation: a repeated end neither releases nor counts again.
            session.MenuPresentation = null;
            var zero = port.DragLocationIsZero(source, session.NativeKey);
            if (!session.SeenBegun && zero == true)
            {
                Latch(session);
                continue;
            }
            if (session.SeenBegun && zero == false) continue; // both say it began
            DragLiftRules.UndecidedMenuLifts++;
            var message = $"Reactor: drag session {session.Id} ended its menu without evidence either way (asked {session.SeenBegun}, " +
                $"location (0, 0) {zero?.ToString() ?? "unread"}); kept.";
            Trace.TraceWarning(message);
            t_diagnostic?.Invoke(message);
        }
    }

    /// <summary>Latches a confirmed termination, once, and posts the terminal.</summary>
    internal static void Latch(DragSession session)
    {
        if (session.Terminated || session.OwnerNode is not { } owner) return;
        session.Terminated = true;
        owner.Root.Post(() => RunTerminal(session));
    }

    /// <summary>The posted terminal (DD6): exactly once; native cleanup first, then <c>onEnd</c> for a current owner.</summary>
    internal static void RunTerminal(DragSession session)
    {
        if (session.TerminalRan) return;
        session.TerminalRan = true;
        t_terminals++;
        var view = session.Source!;
        var node = session.OwnerNode!;
        var state = Interaction.StateOf(view);
        var errors = new List<Exception>();

        Try(errors, () => session.EndObserver?.Dispose());
        Try(errors, () =>
        {
            state?.DragSessions?.Remove(session);
            if (state is { DragRemovalDeferred: true, Drag: { } drag, DragSessions: null or { Count: 0 } })
            {
                view.GestureRecognizers.Remove(drag);
                state.Drag = null;
                state.DragRemovalDeferred = false;
                Interaction.RetireTouchWatch(state);
            }
        });
        Try(errors, () => ReleaseLease(view));
        foreach (var target in session.Visited.ToArray())
            if (target.Visit?.Session == session) Try(errors, () => EndVisit(target));
        foreach (var target in session.HeldAt.ToArray())
            Try(errors, () => ReleaseHoldNow(target, h => h.Session == session));
        session.HeldAt.Clear();
        Active.Remove(session);

        // Session-level: the element, not its native's container (a shadow added mid-drag keeps the end).
        var current = SessionOwner.Of(node);
        var onEnd = current is not null && current == session.Owner ? (node.Element as ViewElement)?.Modifiers?.DragSource?.OnEnd : null;
        var committed = session.Committed;
        session.Source = null;
        session.Data = null;
        session.NativeKey = null; // S2: the identity holds the native session; its lifetime ends here
        session.Owner = null;
        session.OwnerNode = null;
        session.Visited.Clear();

        foreach (var error in errors) Trace.TraceError($"Reactor: ending a drag session failed: {error}");
        if (onEnd is null) return;
        try
        {
            onEnd(new DragEndContext(committed, committed == DragOperations.None));
        }
        catch (Exception error)
        {
            node.Root.ReportCallbackError(node, error);
        }
    }

    private static void Try(List<Exception> errors, Action step)
    {
        try
        {
            step();
        }
        catch (Exception error)
        {
            errors.Add(error);
        }
    }

    /// <summary>DD6's inactivity diagnostic: logs once and requests a cancel where the platform allows; never releases.</summary>
    internal static void CheckInactivity(DragSession session)
    {
        if (session.Terminated || session.TerminalRan || session.InactivityReported) return;
        var port = InteractionPort.Current;
        var idle = port.Now - session.LastActivity;
        if (idle < InactivityLimit)
        {
            port.Delay(InactivityLimit - idle, () => CheckInactivity(session));
            return;
        }
        session.InactivityReported = true;
        var cancelled = session.Source is { } source && port.RequestDragCancel(source);
        var message = $"Reactor: drag session {session.Id} saw no activity for {InactivityLimit.TotalSeconds:0} s; "
            + (cancelled ? "cancellation requested" : "the platform has no cancellation")
            + ". Its source stays leased until the platform ends the drag.";
        Trace.TraceWarning(message);
        Diagnostic?.Invoke(message);
    }

    /// <summary>
    /// Called by every Reactor release (<see cref="RemovedViews.Release"/>): a leased source inside the released native
    /// is skipped by MAUI's walk now, and released by its terminal (DD5).
    /// </summary>
    internal static void NoteRelease(object native)
    {
        if (t_leases is not { Count: > 0 } leases) return;
        foreach (var (view, lease) in leases)
            if (Contains(native, view))
                lease.Released = true;
    }

    private static bool Contains(object ancestor, object view)
    {
        for (object? current = view; current is not null;)
        {
            if (ReferenceEquals(current, ancestor)) return true;
            current = (current as Microsoft.Maui.Controls.Element)?.Parent as object
                ?? (current as IVisualTreeElement)?.GetVisualParent();
        }
        return false;
    }

    // ── Target ──────────────────────────────────────────────────────────────

    private static DragSession? SessionOf(DataPackagePropertySet properties) =>
        properties.TryGetValue(PackageKey, out var value) ? value as DragSession : null;

    private static DragSession? SessionOf(DataPackagePropertySetView properties) =>
        properties.TryGetValue(PackageKey, out var value) ? value as DragSession : null;

    private static DragOperations Invoke(Action<DragTargetArgs> callback, DragData data, Point position, DragOperations allowed, DropTargetConfig config)
    {
        // DD3: the negotiated default is set before the callback, so an explicit None is a rejection.
        var args = new DragTargetArgs(data, position, allowed)
        {
            AcceptedOperation = DragOperationNegotiation.Negotiate(allowed, config.AcceptedOperations),
        };
        callback(args);
        return args.AcceptedOperation;
    }

    /// <summary>
    /// A visit's identity: the Reactor session, else MAUI's package (a plain-MAUI source in process), else the platform's
    /// drop session (a drag MAUI has no package for: another app's, a file, a text field's on Apple), else one shared key.
    /// </summary>
    private static object KeyOf(DragSession? session, DragEventArgs e) =>
        (object?)session ?? (object?)e.Data ?? InteractionPort.Current.PlatformDragKey(e) ?? ForeignKey;

    private static readonly object ForeignKey = new();

    public static void OnDragOver(View? view, DragEventArgs e)
    {
        using var dispatch = Interaction.Dispatch();
        if (view is null || Interaction.StateOf(view) is not { } state)
        {
            if (view is null) e.AcceptedOperation = DataPackageOperation.None;
            return;
        }
        var port = InteractionPort.Current;
        // MAUI passes no package (Apple) for a drag it didn't start: guarded, never dereferenced.
        var session = e.Data is { } package ? SessionOf(package.Properties) : null;
        if (session is { Terminated: true })
        {
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }
        if (session is not null)
        {
            session.LastActivity = port.Now;
            NoteBegun(session, "target"); // DL2: a Reactor target was asked about this drag
        }
        var owner = SessionOwner.Of(state.Node);
        var key = KeyOf(session, e);
        var entering = false;
        if (state.Visit is { } busy && !Equals(busy.Key, key))
        {
            // S1: one live visit per target. Another drag over it meanwhile (UIKit's multi-touch) is refused, with no
            // callback, and the live visit is left alone; R1: but the target stays held for it natively.
            Hold(view, state, key, session, e, port);
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }
        if (state.Visit is not { } visit)
        {
            // The target is held for its visit, whoever's the drag: MAUI's iOS delegate reads its handler when any session
            // exits it. Released only at the visit's confirmed native end (a leave, a drop, the session's terminal, or
            // the platform's own end of the drag).
            port.EnsureDragObserver(view); // S6: on the window the target is in now
            Acquire(view, state.Node);
            visit = state.Visit = new Interaction.DropVisit
            {
                Key = key, Session = session, Owner = owner, Target = view,
                Foreign = session is null && port.IsForeignDrag(e),
                NativeKey = port.PlatformDragKey(e),
            };
            if (session is not null) session.Visited.Add(state);
            // S5: every visit, a Reactor session's too, ends at the platform's own end of its drag, whatever its source.
            var started = visit;
            visit.EndObserver = port.ObserveVisitEnd(view, e, () => EndVisitIfCurrent(state, started));
            entering = true;
        }
        // Cross-app drags are refused natively, with no callback: in process only (§3.3.4, review of #25).
        if (visit.Foreign)
        {
            visit.Proposal = DragOperations.None;
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }
        // OW3: a target whose owner changed during the visit rejects natively for the rest of it.
        if (visit.Owner is null || visit.Owner != owner) visit.Stale = true;
        var config = visit.Stale ? null : (state.Node.Element as ViewElement)?.Modifiers?.DropTarget;
        if (config is null)
        {
            visit.Proposal = DragOperations.None;
            e.AcceptedOperation = DataPackageOperation.None;
            return;
        }
        var data = visit.Data ??= session?.Data ?? DragData.Text(e.Data?.Text ?? string.Empty);
        var allowed = session?.Allowed ?? DragOperations.Copy;
        var position = e.GetPosition(view) ?? Point.Zero;
        if (entering && config.OnDragEnter is { } enter)
        {
            Invoke(enter, data, position, allowed, config);
            // The enter may have rendered the target away (or its drop target off): MAUI's one event is WinUI's two.
            if (SessionOwner.Of(state.Node) != owner || (state.Node.Element as ViewElement)?.Modifiers?.DropTarget is not { } current)
            {
                visit.Stale = true;
                visit.Proposal = DragOperations.None;
                e.AcceptedOperation = DataPackageOperation.None;
                return;
            }
            config = current;
        }
        // WinUI's DragOver: the callback's result, or the negotiated default without one.
        var result = config.OnDragOver is { } over
            ? Invoke(over, data, position, allowed, config)
            : DragOperationNegotiation.Negotiate(allowed, config.AcceptedOperations);
        visit.Proposal = result;
        e.AcceptedOperation = result == DragOperations.None ? DataPackageOperation.None : DataPackageOperation.Copy;
    }

    /// <summary>
    /// R1: holds a busy target natively for a drag it refused, once per drag: leased until that drag's own exit, drop,
    /// platform end or (a Reactor session's) terminal, each releasing it once, after the running dispatch.
    /// </summary>
    private static void Hold(View view, Interaction.State state, object key, DragSession? session, DragEventArgs e, InteractionPort port)
    {
        if (state.Holds is { } holds)
            foreach (var existing in holds)
                if (Equals(existing.Key, key)) return;
        var hold = new Interaction.DropHold { Key = key, Session = session, Target = view, NativeKey = port.PlatformDragKey(e) };
        Acquire(view, state.Node);
        (state.Holds ??= []).Add(hold);
        session?.HeldAt.Add(state);
        hold.EndObserver = port.ObserveVisitEnd(view, e, () => ReleaseHold(state, h => ReferenceEquals(h, hold)));
    }

    /// <summary>
    /// Ends the matching holds: retired now (out of the target's lookup, so the same drag re-entering before the cleanup
    /// runs gets a fresh hold), their leases let go after the running dispatch (the platform is still calling MAUI's
    /// delegate). The cleanup names the retired instances, never whatever the lookup holds by then.
    /// </summary>
    private static void ReleaseHold(Interaction.State state, Func<Interaction.DropHold, bool> match)
    {
        var retired = Retire(state, match);
        if (retired is not null) state.Node.Root.Post(() => Cleanup(retired));
    }

    /// <summary>The terminal's release (already posted past the dispatch): retired and let go now.</summary>
    private static void ReleaseHoldNow(Interaction.State state, Func<Interaction.DropHold, bool> match) => Cleanup(Retire(state, match));

    private static List<Interaction.DropHold>? Retire(Interaction.State state, Func<Interaction.DropHold, bool> match)
    {
        if (state.Holds is not { Count: > 0 } holds) return null;
        List<Interaction.DropHold>? retired = null;
        for (var i = holds.Count - 1; i >= 0; i--)
        {
            var hold = holds[i];
            if (!match(hold)) continue;
            holds.RemoveAt(i);
            hold.EndObserver?.Dispose();
            hold.Session?.HeldAt.Remove(state);
            (retired ??= []).Add(hold);
        }
        return retired;
    }

    /// <summary>Lets go of each retired hold's lease, once per hold.</summary>
    private static void Cleanup(List<Interaction.DropHold>? retired)
    {
        if (retired is null) return;
        foreach (var hold in retired)
        {
            if (hold.Released) continue;
            hold.Released = true;
            ReleaseLease(hold.Target);
        }
    }

    /// <summary>The platform's own end of the drag reached a visit (the window's observer).</summary>
    private static void EndVisitIfCurrent(Interaction.State state, Interaction.DropVisit visit) =>
        // Deferred: the platform is still dispatching its end of the drag.
        state.Node.Root.Post(() =>
        {
            if (state.Visit == visit) EndVisit(state);
        });

    public static void OnDragLeave(View? view, DragEventArgs e)
    {
        using var dispatch = Interaction.Dispatch();
        if (view is null || Interaction.StateOf(view) is not { } state) return;
        var session = e.Data is { } package ? SessionOf(package.Properties) : null;
        var key = KeyOf(session, e);
        if (session is not null) NoteBegun(session, "target");
        ReleaseHold(state, h => Equals(h.Key, key)); // R1: a refused drag's own exit
        if (state.Visit is not { } visit || !Equals(visit.Key, key)) return;
        EndVisit(state);
        if (session is not null) session.LastActivity = InteractionPort.Current.Now;
        if (visit.Foreign) return;
        var owner = SessionOwner.Of(state.Node);
        if (visit.Stale || visit.Owner != owner || (state.Node.Element as ViewElement)?.Modifiers?.DropTarget is not { } config) return;
        if (config.OnDragLeave is { } leave)
            Invoke(leave, visit.Data ?? new DragData(), e.GetPosition(view) ?? Point.Zero, session?.Allowed ?? DragOperations.Copy, config);
    }

    public static void OnDrop(View? view, DropEventArgs e)
    {
        using var dispatch = Interaction.Dispatch();
        // MAUI's own drop (setting text or an image on the target) never runs on a Reactor target.
        e.Handled = true;
        if (view is null || Interaction.StateOf(view) is not { } state) return;
        var session = e.Data is { } package ? SessionOf(package.Properties) : null;
        var dropKey = InteractionPort.Current.PlatformDropKey(e);
        if (session is not null) NoteBegun(session, "target");
        // R1: a refused drag's own drop (UIKit doesn't perform a refused drop; a hold ends here if it does).
        ReleaseHold(state, h => h.Session == session && (h.NativeKey is null || dropKey is null || Equals(h.NativeKey, dropKey)));
        var visit = state.Visit;
        // S1: a drop ends only its own drag's visit (its Reactor session, and on Apple its native drop session): another
        // drag's drop leaves the live visit alone.
        if (visit is null || visit.Session != session
            || (visit.NativeKey is { } visitKey && dropKey is not null && !Equals(visitKey, dropKey))) return;
        EndVisit(state);
        if (visit.Foreign) return;
        if (session is not null) session.LastActivity = InteractionPort.Current.Now;
        // OW3: a stale visit's drop is refused: no callback, no commit.
        var owner = SessionOwner.Of(state.Node);
        if (visit.Stale || visit.Owner is null || visit.Owner != owner) return;
        if ((state.Node.Element as ViewElement)?.Modifiers?.DropTarget is not { } config) return;
        var allowed = session?.Allowed ?? DragOperations.Copy;
        var data = visit.Data ??= session?.Data ?? DragData.Text(TextOf(e.Data!));
        var committed = visit.Proposal;
        if ((config.TypedDrop ?? config.OnDrop) is { } callback)
            committed = Invoke(callback, data, e.GetPosition(view) ?? Point.Zero, allowed, config);
        // DD3: only a drop commits; a proposal alone never completes a session.
        if (session is not null && committed != DragOperations.None) session.Committed = committed;
    }

    private static string TextOf(DataPackageView view)
    {
        var task = view.GetTextAsync();
        return task.IsCompletedSuccessfully ? task.Result ?? string.Empty : string.Empty;
    }
}
