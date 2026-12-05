using System.Diagnostics;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Input;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// One drag from a Reactor source (spec 072 §3.3.4 DD2): the payload pinned when it started, the source's allowed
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

    /// <summary>The platform's own end-of-drag observer (Android), disposed by the terminal.</summary>
    public IDisposable? EndObserver;
    public TimeSpan LastActivity;
    public bool InactivityReported;

    /// <summary>
    /// The platform's identity of this drag (Apple: the native drag session), which its completion carries: a source can
    /// have more than one drag at once (UIKit allows simultaneous drags), and a late completion ends its own.
    /// <see langword="null"/> where the platform has one drag at a time (Android) or none (headless).
    /// </summary>
    public object? NativeKey;
}

/// <summary>Drag sources and drop targets (spec 072 §3.3.4): sessions, negotiation, visits, the lease and the terminal.</summary>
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
        if (owner is null || !IsCurrent(node, view, state, drag, owner.Value, out var config))
        {
            e.Cancel = true;
            return;
        }
        DragData data;
        string? text;
        try
        {
            // Everything user-supplied runs here, before anything is published: the gate, the payload and its providers.
            if (config.CanDrag is { } canDrag && (!canDrag() || !IsCurrent(node, view, state, drag, owner.Value, out config)))
            {
                e.Cancel = true;
                return;
            }
            data = config.GetData().Resolved();
            text = data.TryGetText(out var resolved) ? resolved : null;
            if (!IsCurrent(node, view, state, drag, owner.Value, out config))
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
        var session = new DragSession
        {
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
        // Android reports the end to the views attached when it ends: a source whose page went is told by nobody; MAUI's
        // Apple delegate reports one end per recognizer (an overlapping drag's is swallowed) and none for a drop it didn't
        // see. So the window's own end of the drag is observed too (a confirmed termination, not a timeout).
        session.EndObserver = port.ObserveDragEnd(view, session.NativeKey, () => Latch(session));
        port.Delay(InactivityLimit, () => CheckInactivity(session));
    }

    /// <summary>The source is still this element's, with its recognizer, its drag source set and no removal pending.</summary>
    private static bool IsCurrent(Node node, View view, Interaction.State state, DragGestureRecognizer? drag, SessionOwner owner, out DragSourceConfig config)
    {
        config = null!;
        if (drag is null || !ReferenceEquals(state.Drag, drag) || state.DragRemovalDeferred || InteractionOwner.Of(node, view) is null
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
        // The completion's own session: by the platform's identity where drags can overlap (Apple), else the oldest open
        // one (Android has one drag at a time). A completion for a session already ended latches nothing.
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
            }
        });
        Try(errors, () => ReleaseLease(view));
        foreach (var target in session.Visited)
            if (target.Visit?.Session == session) Try(errors, () => EndVisit(target));
        Active.Remove(session);

        // Session-level: the element, not its native's container (a shadow added mid-drag keeps the end).
        var current = SessionOwner.Of(node);
        var onEnd = current is not null && current == session.Owner ? (node.Element as ViewElement)?.Modifiers?.DragSource?.OnEnd : null;
        var committed = session.Committed;
        session.Source = null;
        session.Data = null;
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
        if (session is not null) session.LastActivity = port.Now;
        var owner = SessionOwner.Of(state.Node);
        var key = KeyOf(session, e);
        var entering = false;
        if (state.Visit is not { } visit || !Equals(visit.Key, key))
        {
            EndVisit(state);
            // The target is held for its visit, whoever's the drag: MAUI's iOS delegate reads its handler when any session
            // exits it. Released only at the visit's confirmed native end (a leave, a drop, the session's terminal, or,
            // for a visit no Reactor session ends, the platform's own end of the drag).
            Acquire(view, state.Node);
            visit = state.Visit = new Interaction.DropVisit
            {
                Key = key, Session = session, Owner = owner, Target = view,
                Foreign = session is null && port.IsForeignDrag(e),
            };
            if (session is not null) session.Visited.Add(state);
            else
            {
                var started = visit;
                visit.EndObserver = port.ObserveVisitEnd(view, e, () => EndVisitIfCurrent(state, started));
            }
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

    /// <summary>The platform's own end of the drag reached a visit no Reactor session ends (the window's observer).</summary>
    private static void EndVisitIfCurrent(Interaction.State state, Interaction.DropVisit visit) =>
        // Deferred: the platform is still dispatching its end of the drag.
        state.Node.Root.Post(() =>
        {
            if (state.Visit == visit) EndVisit(state);
        });

    public static void OnDragLeave(View? view, DragEventArgs e)
    {
        using var dispatch = Interaction.Dispatch();
        if (view is null || Interaction.StateOf(view) is not { Visit: { } visit } state) return;
        var session = e.Data is { } package ? SessionOf(package.Properties) : null;
        if (!Equals(visit.Key, KeyOf(session, e))) return;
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
        var visit = state.Visit;
        EndVisit(state);
        if (visit is null || visit.Foreign || visit.Session != session) return;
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
