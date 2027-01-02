using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Input;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Who owns a view's input at a moment (spec 906 §3.3.5): the node, the rebinds of its roots, and the view's handler,
/// container and platform view. A sequence or a drag captures it when it starts; any change (a rebind, a new native,
/// handler or container, an unmount or an exit start) makes the captured owner stale. <see langword="null"/> when
/// the node takes no input (unmounted, exiting, or no longer rendering this view).
/// </summary>
internal readonly record struct InteractionOwner(Node Node, long Rebinds, object? Handler, object? Container, object? Platform)
{
    public static InteractionOwner? Of(Node node, IView view)
    {
        if (node.Unmounted || node.Exiting || !ReferenceEquals(node.Native, view)) return null;
        long rebinds = 0;
        for (var root = node.Root; root is not null; root = root.ContextParent?.Root) rebinds += root.RebindGeneration;
        var handler = view.Handler;
        return new InteractionOwner(node, rebinds, handler, handler?.ContainerView, handler?.PlatformView);
    }
}

/// <summary>
/// Who owns a drag session or a drop visit (spec 906 §3.3.5, review of #25): the node and the rebinds of its roots. A
/// drag outlives a container or handler change of its view (a shadow added mid-drag), so a session's <c>onEnd</c> and a
/// visit's callbacks follow the element, not the native; continuous pointer, pan and pinch sequences keep the full
/// <see cref="InteractionOwner"/>. <see langword="null"/> once the node is unmounted or exiting.
/// </summary>
internal readonly record struct SessionOwner(Node Node, long Rebinds)
{
    public static SessionOwner? Of(Node node)
    {
        if (node.Unmounted || node.Exiting) return null;
        long rebinds = 0;
        for (var root = node.Root; root is not null; root = root.ContextParent?.Root) rebinds += root.RebindGeneration;
        return new SessionOwner(node, rebinds);
    }
}

/// <summary>
/// Pointer, pinch, WinUI's pan, and drag and drop on a Controls view (spec 906 §3.3). Recognizers are added once and
/// removed when their modifiers clear; their events read the live element and the current owner.
/// </summary>
internal static class Interaction
{
    internal sealed class State
    {
        public Node Node = null!;
        public PointerGestureRecognizer? Pointer;
        public PanGestureRecognizer? Pan;
        public PointerGestureRecognizer? PanPointer;
        public PinchGestureRecognizer? Pinch;
        public DragGestureRecognizer? Drag;
        public bool DragRemovalDeferred;
        /// <summary>CX6: a secondary press delivered and not yet released (Mac Catalyst's right click).</summary>
        public bool SecondaryPressOpen;

        /// <summary>
        /// DL's state (spec 906 §7.4.8), only on a drag source that has a touch watch or a context menu: kept beside the
        /// state, not in it, so a row without one carries no field for it (4e-1's per-row allocation gate).
        /// </summary>
        public LiftState? Lift
        {
            get => Lifts.TryGetValue(this, out var lift) ? lift : null;
            set
            {
                if (value is null) Lifts.Remove(this);
                else Lifts.AddOrUpdate(this, value);
            }
        }

        private static readonly ConditionalWeakTable<State, LiftState> Lifts = new();
        /// <summary>The source's open drags (more than one where the platform allows simultaneous drags).</summary>
        public List<DragSession>? DragSessions;
        public DropGestureRecognizer? Drop;
        public DropVisit? Visit;
        /// <summary>Native-only holds of this target for drags it refused while busy (R1), one per refused drag.</summary>
        public List<DropHold>? Holds;

        // Sequences (§3.3.1 PT5, §3.3.2, §3.3.3): each holds the owner it started under.
        public InteractionOwner? Press;
        public InteractionOwner? Hover;
        public PinchSession? PinchSession;
        public PanSession? PanSession;
        public PendingPan? PendingPan;
        public Point LastPointerPosition;
        public Point? PressPosition;
        /// <summary>
        /// When the pan's pointer went down (<see cref="InteractionPort.Now"/>): WI3's first-update velocity, only where no pointer
        /// move came to time an update that waited for it (its backstop: <see cref="Deliver"/>).
        /// </summary>
        public TimeSpan PressTime;
        /// <summary>
        /// WI3: the pan's pointer's latest tracked move since its press (position, velocity). After a UI-thread stall XAML
        /// raises that move before the manipulation it caused (W48b), so before the pan's session exists. Boxed (the row
        /// budget), allocated by a view's first pan pointer move and reused by its later presses.
        /// </summary>
        public PressMove? MoveSincePress;

        // MAUI's shape of the pan (§3.3.3 PN6): its open sequence's owner, captured at Started (boxed: a view without a
        // pan carries one reference for it).
        public global::System.Runtime.CompilerServices.StrongBox<InteractionOwner>? LegacyPan;

        // The tap and the swipes ViewApplier adds (one state per view for every recognizer).
        public TapGestureRecognizer? Tap;
        public SwipeGestureRecognizer[]? Swipes;

        // Android focusability (§3.3.6): MAUI makes a view with a tap focusable and never restores it; the native's value
        // before the tap, read when the tap is added or, before the native exists, at its birth.
        public bool FocusableRecorded;
        public bool Focusable;
        /// <summary>The tap the record belongs to: a tap replaced in one render hands it on, and only its own removal restores.</summary>
        public TapGestureRecognizer? FocusableFor;
        public IDisposable? FocusableWatch;

        /// <summary>A copy of every field (PR #28 N7's snapshot); <c>InteractionStateCopyTests</c> keeps the list complete.</summary>
        internal State Copy()
        {
            var copy = new State();
            copy.CopyFrom(this);
            return copy;
        }

        internal void CopyFrom(State s)
        {
            Node = s.Node;
            Pointer = s.Pointer;
            Pan = s.Pan;
            PanPointer = s.PanPointer;
            Pinch = s.Pinch;
            Drag = s.Drag;
            DragRemovalDeferred = s.DragRemovalDeferred;
            SecondaryPressOpen = s.SecondaryPressOpen;
            DragSessions = s.DragSessions;
            Drop = s.Drop;
            Visit = s.Visit;
            Holds = s.Holds;
            Press = s.Press;
            Hover = s.Hover;
            PinchSession = s.PinchSession;
            PanSession = s.PanSession;
            PendingPan = s.PendingPan;
            LastPointerPosition = s.LastPointerPosition;
            PressPosition = s.PressPosition;
            PressTime = s.PressTime;
            MoveSincePress = s.MoveSincePress;
            LegacyPan = s.LegacyPan;
            Tap = s.Tap;
            Swipes = s.Swipes;
            FocusableRecorded = s.FocusableRecorded;
            Focusable = s.Focusable;
            FocusableFor = s.FocusableFor;
            FocusableWatch = s.FocusableWatch;
        }
    }

    /// <summary>
    /// DL1: the drag source's own touches, watched passively on Apple (a session whose starting touch ended, not cancelled,
    /// before any end never began); the watch is the drag source's, retired with its recognizer. DL3: the source's Reactor
    /// context menu while presenting (from its configuration to its end's animation).
    /// </summary>
    internal sealed class LiftState
    {
        public IDisposable? TouchWatch;
        public bool TouchDown;
        public long TouchGeneration;
        public bool MenuPresenting;
        public long MenuPresentation;
    }

    internal sealed class PinchSession
    {
        public InteractionOwner? Owner;
        public bool Retired;
        public bool Began;
        public double K = 1;
        public double Scale = 1;
        public double LastNative = 1;
        public double LastViewScale = 1;
        public Point Center;
    }

    internal sealed class PanSession
    {
        public InteractionOwner? Owner;
        public bool Retired;
        public bool Began;
        public Point Last;
        public Point Start;
        public Point Position;
        public Point Velocity;
        /// <summary>A pointer move reached this session (WI3): until one does, the velocity is estimated from the press.</summary>
        public bool PointerMoved;
        /// <summary>Windows' follow of the pan's pointer outside the view (WI3), ended with the session.</summary>
        public IDisposable? Follow;
    }

    /// <summary>WI3: the pan's pointer's latest tracked move since its press (<see cref="State.MoveSincePress"/>).</summary>
    internal sealed class PressMove
    {
        public bool Moved;
        public Point Position;
        public Point Velocity;
    }

    internal sealed class PendingPan(PanSession session, GesturePhase kind, Point translation, Point delta, TimeSpan? awaitsMoveSince = null, TimeSpan pressedAt = default)
    {
        public PanSession Session { get; } = session;
        /// <summary>WI3: its press's time, for its estimate, whenever it is delivered (a new press flushes it first anyway).</summary>
        public TimeSpan PressedAt { get; } = pressedAt;
        /// <summary>
        /// WI3: waits for the pointer move that caused it, since it was handled then; delivered without one, it's timed from
        /// the press to that handling, not to its (later) delivery.
        /// </summary>
        public TimeSpan? AwaitsMoveSince { get; } = awaitsMoveSince;
        public GesturePhase Kind { get; } = kind;
        public Point Translation { get; } = translation;
        public Point Delta { get; } = delta;
    }

    /// <summary>
    /// A busy target's hold for a drag it refused (spec 906 §3.8.12, R1): no callbacks and no visit, only the native
    /// lifetime. UIKit still asks MAUI's delegate about the refused drag, which reads the target's handler on its exit,
    /// so the target stays leased until that drag's own exit, drop or end, whatever happens to the visit it refused it for.
    /// </summary>
    internal sealed class DropHold
    {
        public required object Key;
        public required DragSession? Session;
        public required View Target;
        public object? NativeKey;
        public IDisposable? EndObserver;
        /// <summary>This hold's lease was let go (once, whichever end came first).</summary>
        public bool Released;
    }

    internal sealed class DropVisit
    {
        public required object Key;
        public required DragSession? Session;
        public required SessionOwner? Owner;
        public View? Target;
        /// <summary>A drag from outside the process (or from no MAUI source): refused natively, never called back.</summary>
        public bool Foreign;
        /// <summary>The platform's drop session (Apple), held until the visit ends (S2): a drop is matched with it (S1).</summary>
        public object? NativeKey;
        /// <summary>The platform's own end of the drag (the window's observer), disposed at the visit's end (S5).</summary>
        public IDisposable? EndObserver;
        public DragData? Data;
        public bool Stale;
        public DragOperations Proposal;
    }

    private static readonly ConditionalWeakTable<View, State> States = new();

    [ThreadStatic] private static int t_dispatching;

    /// <summary>
    /// Whether a gesture or drag callback is running. MAUI raises them while it enumerates the view's
    /// <c>GestureRecognizers</c> (Android's drag, pan and tap handlers, Apple's drop completion), so a render the callback
    /// runs synchronously must not change that collection: its recognizer changes wait until the dispatch has unwound.
    /// </summary>
    internal static bool Dispatching => t_dispatching > 0;

    /// <summary>Runs a recognizer change now, or after the running gesture dispatch (see <see cref="Dispatching"/>).</summary>
    internal static void Mutate(Node node, Action change) => Mutate(node, null, change);

    /// <summary>
    /// <see cref="Mutate(Node, Action)"/> for a change to <paramref name="view"/>: deferred while a takeover of the view
    /// records, it runs only if that takeover stands (PR #28 J1: a rolled-back takeover's queued change never runs).
    /// </summary>
    internal static void Mutate(Node node, View? view, Action change)
    {
        if (t_dispatching == 0)
        {
            change();
            return;
        }
        if (view is not null && TakeOverJournal.TicketFor(view) is { } ticket) node.Root.Post(() => { if (!ticket.Cancelled) change(); });
        else node.Root.Post(change);
    }

    /// <summary>Marks a gesture or drag callback's dispatch; dispose when it returns.</summary>
    internal static DispatchScope Dispatch() => new();

    internal readonly struct DispatchScope : IDisposable
    {
        public DispatchScope() => t_dispatching++;
        public void Dispose() => t_dispatching--;
    }

    internal static State? StateOf(View view) => States.TryGetValue(view, out var state) ? state : null;

    /// <summary>Test seam: pan updates delivered from the end-of-dispatch flush rather than a paired pointer event (§3.3.3 PN3).</summary>
    [ThreadStatic] internal static int t_flushedPans;

    /// <summary>
    /// Test seam (W48b): Windows pan updates delivered with the handling clock's estimate, no pointer move having timed them
    /// (the backstop, a flush by the next update, the end or a new press, or a first move the timestamps can't time).
    /// </summary>
    [ThreadStatic] internal static int t_estimatedPans;

    internal static bool Has(ViewModifiers? m) => m?.HasInteraction == true || m?.OnPan is not null;

    public static void Apply(Node node, View view, ViewModifiers p, ViewModifiers n)
    {
        if (!Has(p) && !Has(n) && StateOf(view) is null) return;
        var state = States.GetValue(view, static _ => new State());
        state.Node = node;
        var port = InteractionPort.Current;

        // Every callback below is static and finds its view from MAUI's sender (the view for pointer, pan, pinch and a
        // drag's start; the recognizer's parent for the rest, which MAUI raises only for recognizers the view holds), so
        // a view's recognizers allocate no closures; neither does this method unless a change waits for a dispatch.

        // Pointer (PT1, PT2): one recognizer, primary and secondary, for any of the five.
        var wantsPointer = n.OnPointerPressed is not null || n.OnPointerMoved is not null || n.OnPointerReleased is not null
            || n.OnPointerEntered is not null || n.OnPointerExited is not null;
        if (wantsPointer && state.Pointer is null)
        {
            var pointer = new PointerGestureRecognizer { Buttons = ButtonsMask.Primary | ButtonsMask.Secondary };
            pointer.PointerPressed += static (s, e) => OnPointer(ViewOf(s), PointerKind.Pressed, e);
            pointer.PointerMoved += static (s, e) => OnPointer(ViewOf(s), PointerKind.Moved, e);
            pointer.PointerReleased += static (s, e) => OnPointer(ViewOf(s), PointerKind.Released, e);
            pointer.PointerEntered += static (s, e) => OnPointer(ViewOf(s), PointerKind.Entered, e);
            pointer.PointerExited += static (s, e) => OnPointer(ViewOf(s), PointerKind.Exited, e);
            state.Pointer = pointer;
            AddRecognizer(node, view, pointer);
        }
        else if (!wantsPointer && state.Pointer is not null)
        {
            RemovePointer(node, view, state.Pointer, port);
            state.Pointer = null;
            state.Press = state.Hover = null;
        }

        // Pan (PN1): one MAUI recognizer for MAUI's shape and WinUI's.
        var wantsPan = n.OnPan is not null || n.Pan is not null;
        if (wantsPan && state.Pan is null)
        {
            var pan = new PanGestureRecognizer();
            pan.PanUpdated += static (s, e) => OnPanUpdated(ViewOf(s), e);
            state.Pan = pan;
            AddRecognizer(node, view, pan);
        }
        else if (!wantsPan && state.Pan is not null)
        {
            RemoveRecognizer(node, view, state.Pan);
            state.Pan = null;
            EndFollow(state.PanSession);
            state.PanSession = null;
            state.PendingPan = null;
            port.PanEnded(view); // verification round 3: the recognizer's removal ends the pan, so the ownership too
        }

        // Android pairs WinUI's pan with the pointer event of the same touch (PN3); Windows tracks the pointer for the pan's
        // position and velocity (spec 908 WI3: MAUI's Windows pan carries neither).
        var wantsPanPointer = n.Pan is not null && (port.PairsPanWithPointer || port.TracksPanPointer);
        if (wantsPanPointer && state.PanPointer is null)
        {
            var helper = new PointerGestureRecognizer { Buttons = ButtonsMask.Primary };
            helper.PointerPressed += static (s, e) => OnPanPointer(ViewOf(s), e, down: true);
            helper.PointerMoved += static (s, e) => OnPanPointer(ViewOf(s), e, down: false);
            helper.PointerReleased += static (s, e) => OnPanPointer(ViewOf(s), e, down: false, released: true);
            state.PanPointer = helper;
            AddRecognizer(node, view, helper);
        }
        else if (!wantsPanPointer && state.PanPointer is not null)
        {
            RemoveRecognizer(node, view, state.PanPointer);
            state.PanPointer = null;
        }

        // Pinch (PI1).
        if (n.Pinch is not null && state.Pinch is null)
        {
            var pinch = new PinchGestureRecognizer();
            pinch.PinchUpdated += static (s, e) => OnPinchUpdated(ViewOf(s), e);
            state.Pinch = pinch;
            AddRecognizer(node, view, pinch);
        }
        else if (n.Pinch is null && state.Pinch is not null)
        {
            RemoveRecognizer(node, view, state.Pinch);
            state.Pinch = null;
            state.PinchSession = null;
        }

        // Drag source (DD1, DD5): while a session runs, the recognizer stays (its completion is the session's end).
        if (n.DragSource is not null)
        {
            state.DragRemovalDeferred = false;
            if (state.Drag is null)
            {
                var drag = new DragGestureRecognizer();
                drag.DragStarting += static (s, e) => DragSessions.OnDragStarting(ViewOf(s), e);
                drag.DropCompleted += static (s, e) => DragSessions.OnDropCompleted(ViewOf(s), e);
                state.Drag = drag;
                AddRecognizer(node, view, drag);
                if (port.WatchesSourceTouches && state.Lift?.TouchWatch is null) WatchTouches(port, view, state);
            }
        }
        else if (state.Drag is not null)
        {
            if (state.DragSessions is { Count: > 0 }) state.DragRemovalDeferred = true;
            else
            {
                RemoveRecognizer(node, view, state.Drag);
                state.Drag = null;
                RetireTouchWatch(state);
            }
        }

        // Drop target (DD1).
        if (n.DropTarget is not null && state.Drop is null)
        {
            var drop = new DropGestureRecognizer { AllowDrop = true };
            drop.DragOver += static (s, e) => DragSessions.OnDragOver(ViewOf(s), e);
            drop.DragLeave += static (s, e) => DragSessions.OnDragLeave(ViewOf(s), e);
            drop.Drop += static (s, e) => DragSessions.OnDrop(ViewOf(s), e);
            state.Drop = drop;
            AddRecognizer(node, view, drop);
        }
        else if (n.DropTarget is null && state.Drop is not null)
        {
            RemoveRecognizer(node, view, state.Drop);
            state.Drop = null;
            DragSessions.EndVisit(state);
        }
        // S6, ensure on use: every apply of a drag source or drop target installs the end-of-drag observer on the window
        // the view is in now (the attach hooks are installed once, here too).
        if (n.DragSource is not null || n.DropTarget is not null) port.PrepareDragAndDrop(view);
    }

    /// <summary>
    /// The view a recognizer's event is for: MAUI passes the view itself for pointer, pan, pinch and a drag's start, and
    /// the recognizer's parent for a drag's completion and the drop events (the recognizer itself once detached, when
    /// MAUI no longer raises them: <see langword="null"/>).
    /// </summary>
    internal static View? ViewOf(object? sender) => sender as View;

    // Apart from Apply: its closure over the state is allocated only for a source that gets a watch.
    private static void WatchTouches(InteractionPort port, View view, State state)
    {
        if (port.WatchSourceTouches(view, phase => DragSessions.OnSourceTouch(state, phase)) is { } watch)
            (state.Lift ??= new LiftState()).TouchWatch = watch;
    }

    /// <summary>DL1: the drag source's touch watch goes with its recognizer (the exact instance, once).</summary>
    internal static void RetireTouchWatch(State state)
    {
        if (state.Lift is not { } lift) return;
        var watch = lift.TouchWatch;
        lift.TouchWatch = null;
        lift.TouchDown = false;
        watch?.Dispose();
    }

    /// <summary>Adds a recognizer now, or after the running gesture dispatch (see <see cref="Dispatching"/>).</summary>
    internal static void AddRecognizer(Node node, View view, IGestureRecognizer recognizer)
    {
        if (t_dispatching > 0) PostAdd(node, view, recognizer);
        else view.GestureRecognizers.Add(recognizer);
    }

    /// <summary>Removes a recognizer now, or after the running gesture dispatch.</summary>
    internal static void RemoveRecognizer(Node node, View view, IGestureRecognizer recognizer)
    {
        if (t_dispatching > 0) PostRemove(node, view, recognizer);
        else view.GestureRecognizers.Remove(recognizer);
    }

    // The closures live in their own methods so that only a deferred change allocates one.
    private static void PostAdd(Node node, View view, IGestureRecognizer recognizer) =>
        Mutate(node, view, () => view.GestureRecognizers.Add(recognizer));

    private static void PostRemove(Node node, View view, IGestureRecognizer recognizer) =>
        Mutate(node, view, () => view.GestureRecognizers.Remove(recognizer));

    private static void RemovePointer(Node node, View view, PointerGestureRecognizer pointer, InteractionPort port) =>
        Mutate(node, view, () =>
        {
            view.GestureRecognizers.Remove(pointer);
            port.PointerRecognizerRemoved(view);
        });

    /// <summary>
    /// Adds a tap and records the native's focusability first (§3.3.6): MAUI makes a view with a tap focusable and never
    /// restores it. With no native yet, the tap waits for the native's birth (Android: after MAUI's gesture manager set
    /// the new native up, so its focusability is still the native's own), which is read, and then the tap is added.
    /// </summary>
    internal static void AddTap(Node node, View view, State state, TapGestureRecognizer tap, InteractionPort port)
    {
        state.FocusableWatch?.Dispose();
        state.FocusableWatch = null;
        // S7: the record (and its watcher) is this tap's before anything is installed, so the tap's removal disposes
        // the watcher and a replaced tap's birth records nothing.
        state.FocusableFor = tap;
        if (!state.FocusableRecorded && port.ReadFocusable(view) is { } focusable) Record(state, tap, focusable);
        if (!state.FocusableRecorded && port.WatchNativeBirth(view, born => OnNativeBirth(view, state, tap, born)) is { } watch)
        {
            state.FocusableWatch = watch;
            return;
        }
        AddRecognizer(node, view, tap);
    }

    private static void OnNativeBirth(View view, State state, TapGestureRecognizer tap, bool focusable)
    {
        // S7: only the tap that holds the record records, and only while it is the view's tap.
        if (!ReferenceEquals(state.FocusableFor, tap) || !ReferenceEquals(state.Tap, tap)) return;
        state.FocusableWatch?.Dispose();
        state.FocusableWatch = null;
        Record(state, tap, focusable);
        if (ReferenceEquals(state.Tap, tap) && !view.GestureRecognizers.Contains(tap)) AddRecognizer(state.Node, view, tap);
    }

    private static void Record(State state, TapGestureRecognizer tap, bool focusable)
    {
        state.FocusableFor = tap;
        if (state.FocusableRecorded) return;
        state.Focusable = focusable;
        state.FocusableRecorded = true;
    }

    /// <summary>After the tap's removal: writes the recorded focusability back (§3.3.6; MAUI never restores it).</summary>
    internal static void AfterTapRemoved(View view, State state, TapGestureRecognizer tap, InteractionPort port)
    {
        // A tap that replaced this one in the same render owns the record now: its own removal restores.
        if (!ReferenceEquals(state.FocusableFor, tap)) return;
        state.FocusableWatch?.Dispose();
        state.FocusableWatch = null;
        if (state.FocusableRecorded) port.WriteFocusable(view, state.Focusable);
        state.FocusableRecorded = false;
        state.FocusableFor = null;
    }

    internal static void AfterTapRemovedDeferred(Node node, View view, State state, TapGestureRecognizer tap, InteractionPort port) =>
        Mutate(node, view, () => AfterTapRemoved(view, state, tap, port));

    /// <summary>The view's interaction state, created for any recognizer (ViewApplier's tap and swipes included).</summary>
    private sealed record Captured(State? State, State? Fields, IGestureRecognizer[] Recognizers);

    /// <summary>The view's interaction state and recognizers before a takeover (PR #28 N7).</summary>
    internal static object Snapshot(View view)
    {
        var state = StateOf(view);
        return new Captured(state, state?.Copy(), [.. view.GestureRecognizers]);
    }

    /// <summary>
    /// A takeover failed (PR #28 N7): the recognizers it added go and those it removed come back (a tap through
    /// <see cref="AddTap"/>, which records the native's focusability again), and the owner's state is as it was. A context
    /// menu's long press is the desktop state's.
    /// </summary>
    internal static void Restore(Node owner, View view, object? snapshot)
    {
        var captured = (Captured)snapshot!;
        var before = new HashSet<IGestureRecognizer>(captured.Recognizers, ReferenceEqualityComparer.Instance);
        foreach (var recognizer in view.GestureRecognizers.ToArray())
            if (recognizer is not LongPressGestureRecognizer && !before.Contains(recognizer)) RemoveRecognizer(owner, view, recognizer);
        if (captured.State is not { } state)
        {
            States.Remove(view);
            return;
        }
        var fields = captured.Fields!;
        var tapRemoved = fields.Tap is { } tap && !view.GestureRecognizers.Contains(tap);
        var focusable = (fields.FocusableRecorded, fields.Focusable);
        state.CopyFrom(fields);
        States.AddOrUpdate(view, state);
        var present = new HashSet<IGestureRecognizer>(view.GestureRecognizers, ReferenceEqualityComparer.Instance);
        foreach (var recognizer in captured.Recognizers)
        {
            if (recognizer is LongPressGestureRecognizer || present.Contains(recognizer)) continue;
            if (tapRemoved && ReferenceEquals(recognizer, fields.Tap)) continue;
            AddRecognizer(owner, view, recognizer);
        }
        if (tapRemoved)
        {
            // The removal wrote the recorded focusability back and disposed the watch: the tap records it again.
            (state.FocusableRecorded, state.Focusable, state.FocusableFor, state.FocusableWatch) = (false, false, null, null);
            AddTap(owner, view, state, fields.Tap!, InteractionPort.Current);
            if (!state.FocusableRecorded && focusable.FocusableRecorded) (state.FocusableRecorded, state.Focusable) = focusable;
        }
    }

    internal static State Track(Node node, View view)
    {
        var state = States.GetValue(view, static _ => new State());
        state.Node = node;
        return state;
    }

    /// <summary>CX6: whether this view's secondary press for the current click was already delivered.</summary>
    internal static bool SecondaryPressOpen(View view) => StateOf(view) is { SecondaryPressOpen: true };

    /// <summary>The modifiers of the live element that mounts <paramref name="view"/> now, or null (unmounted, exiting, moved).</summary>
    internal static ViewModifiers? LiveModifiersOf(View? view) =>
        view is not null && StateOf(view) is { } state ? LiveModifiers(state, view, out _) : null;

    private static ViewModifiers? LiveModifiers(State state, View view, out InteractionOwner? owner)
    {
        owner = InteractionOwner.Of(state.Node, view);
        return owner is null ? null : (state.Node.Element as ViewElement)?.Modifiers;
    }

    /// <summary>
    /// Spec 908 WI3: a view MAUI reads disabled (its own or an ancestor's <c>IsEnabled</c>, through a bridge too) takes no
    /// pointer, pan, pinch or drag input where the platform's native doesn't refuse it (Windows: a <c>TextBlock</c> or a
    /// panel has no enabled state, and MAUI's Windows gestures check it only for a tap).
    /// </summary>
    internal static bool InputDisabled(View view) => InteractionPort.Current.GatesDisabledInput && !view.IsEnabled;

    // ── Pointer (§3.3.1) ────────────────────────────────────────────────────

    private enum PointerKind { Pressed, Moved, Released, Entered, Exited }

    private static void OnPointer(View? view, PointerKind kind, PointerEventArgs e)
    {
        if (view is null || StateOf(view) is not { } state) return;
        using var dispatch = Dispatch();
        var modifiers = LiveModifiers(state, view, out var owner);
        // WI3 (Windows): a press that outlived its exit ended outside the view once no button is down.
        var buttons = kind is PointerKind.Entered or PointerKind.Moved && state.Press is not null ? InteractionPort.Current.ButtonsDown(e) : null;
        if (buttons == false) state.Press = null;
        // PT5: a sequence belongs to the owner it started under; after a change its events are dropped until the next start.
        switch (kind)
        {
            case PointerKind.Pressed:
                state.Press = owner;
                state.SecondaryPressOpen = e.Button == ButtonsMask.Secondary;
                break;
            case PointerKind.Entered:
                state.Hover = owner;
                break;
            case PointerKind.Moved:
                if ((state.Press ?? state.Hover) is { } active && active != owner) return;
                break;
            case PointerKind.Released:
                var press = state.Press;
                state.Press = null;
                state.SecondaryPressOpen = false;
                if (press is { } started && started != owner) return;
                break;
            case PointerKind.Exited:
                var sequence = state.Hover ?? state.Press;
                state.Hover = null;
                // WI3: a mouse still pressed keeps its press across the exit (WinUI raises no capture-lost for it).
                if (state.Press is null || InteractionPort.Current.ButtonsDown(e) != true) state.Press = null;
                if (sequence is { } begun && begun != owner) return;
                break;
        }
        if (modifiers is null || InputDisabled(view)) return;
        var handler = kind switch
        {
            PointerKind.Pressed => modifiers.OnPointerPressed,
            PointerKind.Moved => modifiers.OnPointerMoved,
            PointerKind.Released => modifiers.OnPointerReleased,
            PointerKind.Entered => modifiers.OnPointerEntered,
            _ => modifiers.OnPointerExited,
        };
        handler?.Invoke(view, e);
    }

    // ── Pinch (§3.3.2) ──────────────────────────────────────────────────────

    private static void OnPinchUpdated(View? view, PinchGestureUpdatedEventArgs e)
    {
        if (view is null || StateOf(view) is not { } state) return;
        using var dispatch = Dispatch();
        var port = InteractionPort.Current;
        var modifiers = LiveModifiers(state, view, out var owner);
        if (InputDisabled(view))
        {
            // WI3: a disabled view's pinch reaches nothing, and one open when it was disabled is retired.
            if (state.PinchSession is { } disabled) disabled.Retired = true;
            return;
        }
        switch (e.Status)
        {
            case GestureStatus.Started:
                // PI5: a Started with a session open closes it first.
                if (state.PinchSession is { Retired: false, Began: true } open && open.Owner == owner)
                    modifiers?.Pinch?.OnCancelled?.Invoke(new PinchGesture(open.Scale, 1, open.Center, GesturePhase.Cancelled, false));
                state.PinchSession = new PinchSession { Owner = owner, K = view.Scale, LastNative = 1, LastViewScale = ViewScale(view) };
                return;
            case GestureStatus.Running:
            {
                if (state.PinchSession is not { } session)
                    session = state.PinchSession = new PinchSession { Owner = owner, K = view.Scale, LastNative = 1, LastViewScale = ViewScale(view) };
                if (session.Retired) return;
                if (session.Owner is null || session.Owner != owner)
                {
                    session.Retired = true; // OW2
                    return;
                }
                double ratio;
                if (port.NativePinchScale(view) is { } native)
                {
                    // Apple: UIKit's cumulative scale; the ratio of consecutive ones (PI2).
                    ratio = session.LastNative == 0 ? 1 : native / session.LastNative;
                    session.LastNative = native;
                    session.Scale = native;
                }
                else if (port.PinchScaleIsRatio)
                {
                    // Windows (spec 908 WI3): MAUI passes WinUI's ManipulationDelta.Delta.Scale, the fingers' own ratio since
                    // the last delta. MAUI's Scale is the element's compositor scale, which the manipulation doesn't see: the
                    // ratio is the same at any view Scale, and with one written mid-pinch (Pinch_Values at 2, Pinch_Dynamic).
                    ratio = e.Scale;
                    session.Scale *= ratio;
                }
                else
                {
                    // Android: MAUI's d = 1 + (r − 1)·k, k captured at Started (PI2). The detector measures the fingers in
                    // the view's own coordinates, so a Scale the app writes mid-pinch shrinks or stretches its spans: the
                    // ratio of the view's scales at the two events puts the fingers' own ratio back.
                    var viewScale = ViewScale(view);
                    ratio = (1 + (e.Scale - 1) / (session.K == 0 ? 1 : session.K)) * (session.LastViewScale == 0 ? 1 : viewScale / session.LastViewScale);
                    session.LastViewScale = viewScale;
                    session.Scale *= ratio;
                }
                session.Center = new Point(e.ScaleOrigin.X * view.Width, e.ScaleOrigin.Y * view.Height);
                if (modifiers?.Pinch is not { } config) return;
                if (!session.Began)
                {
                    session.Began = true;
                    config.OnBegan?.Invoke(new PinchGesture(session.Scale, ratio, session.Center, GesturePhase.Began, false));
                }
                config.OnChanged(new PinchGesture(session.Scale, ratio, session.Center, GesturePhase.Changed, false));
                return;
            }
            case GestureStatus.Completed:
            case GestureStatus.Canceled:
            {
                var session = state.PinchSession;
                state.PinchSession = null;
                if (session is not { Retired: false, Began: true } || session.Owner != owner || modifiers?.Pinch is not { } config) return;
                if (e.Status == GestureStatus.Completed)
                    config.OnEnded?.Invoke(new PinchGesture(1, 1, session.Center, GesturePhase.Ended, false));
                else
                    config.OnCancelled?.Invoke(new PinchGesture(session.Scale, 1, session.Center, GesturePhase.Cancelled, false));
                return;
            }
        }
    }

    /// <summary>The scale the platform applies to the view's own coordinates (MAUI's <c>Scale</c> times <c>ScaleX</c> and <c>ScaleY</c>).</summary>
    private static double ViewScale(View view) => view.Scale * Math.Sqrt(Math.Abs(view.ScaleX * view.ScaleY));

    // ── Pan (§3.3.3) ────────────────────────────────────────────────────────

    private static void OnPanUpdated(View? view, PanUpdatedEventArgs e)
    {
        if (view is null || StateOf(view) is not { } state) return;
        using var dispatch = Dispatch();
        if (InputDisabled(view))
        {
            // WI3: a disabled view's pan reaches nothing, and one open when it was disabled is retired.
            if (state.PanSession is { } disabled) Retire(state, disabled);
            state.LegacyPan = null;
            // Verification round 3: a pan that ends while its view is disabled still ends the pointer's ownership.
            if (e.StatusType is GestureStatus.Completed or GestureStatus.Canceled) InteractionPort.Current.PanEnded(view);
            return;
        }
        var modifiers = LiveModifiers(state, view, out var owner);
        // PN6: MAUI's shape keeps MAUI's phases, within the owner its sequence started under (as WinUI's shape does).
        if (e.StatusType == GestureStatus.Started)
            state.LegacyPan = owner is { } started ? new global::System.Runtime.CompilerServices.StrongBox<InteractionOwner>(started) : null;
        if (state.LegacyPan is { } open && owner == open.Value) modifiers?.OnPan?.Invoke(e);
        else state.LegacyPan = null;
        if (e.StatusType is GestureStatus.Completed or GestureStatus.Canceled) state.LegacyPan = null;
        PanWinUI(view, state, e, owner);
    }

    private static void PanWinUI(View view, State state, PanUpdatedEventArgs e, InteractionOwner? owner)
    {
        var port = InteractionPort.Current;
        switch (e.StatusType)
        {
            case GestureStatus.Started:
            {
                if (state.PendingPan is { } pending) Deliver(view, state, pending, flushed: true);
                if (state.PanSession is { Retired: false, Began: true } open && open.Owner == owner)
                    Emit(view, state, open, GesturePhase.Cancelled, open.Last, default, port);
                EndFollow(state.PanSession);
                var session = state.PanSession = new PanSession { Owner = owner };
                Follow(view, state, session, port);
                if (port.NativePan(view) is { } sample)
                {
                    session.Start = session.Position = sample.Position;
                    session.Velocity = sample.Velocity;
                }
                else
                {
                    session.Start = session.Position = state.PressPosition ?? state.LastPointerPosition;
                }
                return;
            }
            case GestureStatus.Running:
            {
                if (state.PanSession is null)
                {
                    state.PanSession = new PanSession { Owner = owner, Start = state.PressPosition ?? state.LastPointerPosition };
                    Follow(view, state, state.PanSession, port);
                }
                var session = state.PanSession;
                if (session.Retired) return;
                if (session.Owner is null || session.Owner != owner)
                {
                    Retire(state, session);
                    return;
                }
                var axis = (state.Node.Element as ViewElement)?.Modifiers?.Pan?.Axis ?? PanAxis.Both;
                var t = Restrict(new Point(e.TotalX, e.TotalY), axis);
                // PN2: the last translation is updated before the threshold test (WinUI's Reconciler.Gestures.cs 459–468).
                var delta = new Point(t.X - session.Last.X, t.Y - session.Last.Y);
                session.Last = t;
                if (!session.Began)
                {
                    var minimum = (state.Node.Element as ViewElement)?.Modifiers?.Pan?.MinimumDistance ?? 0;
                    if (Math.Sqrt(t.X * t.X + t.Y * t.Y) < minimum) return;
                    session.Began = true;
                    Emit(view, state, session, GesturePhase.Began, t, delta, port);
                }
                else Emit(view, state, session, GesturePhase.Changed, t, delta, port);
                return;
            }
            case GestureStatus.Completed:
            case GestureStatus.Canceled:
            {
                var session = state.PanSession;
                state.PanSession = null;
                EndFollow(session);
                // Verification round 2: a canceled pan (WinUI's PointerCanceled) raises no release, so the tracker's
                // ownership ends with the pan itself; else the next touch (a new pointer id) would be refused for good.
                port.PanEnded(view);
                if (session is not { Retired: false, Began: true }) return;
                if (session.Owner != owner)
                {
                    Retire(state, session);
                    return;
                }
                Emit(view, state, session, e.StatusType == GestureStatus.Completed ? GesturePhase.Ended : GesturePhase.Cancelled,
                    session.Last, default, port);
                return;
            }
        }
    }

    /// <summary>WI3: the pan's pointer, followed outside the view while the session runs (Windows).</summary>
    private static void Follow(View view, State state, PanSession session, InteractionPort port)
    {
        if (!port.TracksPanPointer) return;
        session.Follow = port.FollowPanPointer(view, (position, velocity) =>
        {
            // A session that ended without MAUI's end (its view removed mid-pan) lets go at the next move.
            if (state.PanSession != session || session.Retired || InteractionOwner.Of(state.Node, view) != session.Owner)
            {
                EndFollow(session);
                return;
            }
            session.Position = position;
            session.Velocity = velocity;
            if (Timed(velocity)) session.PointerMoved = true;
            // An update waiting for this move (WI3) completes with its timestamped velocity, or the estimate when the
            // timestamps can't time it (W48c).
            if (state.PendingPan is { } pending && pending.Session == session) Deliver(view, state, pending, flushed: !session.PointerMoved);
        });
    }

    private static void EndFollow(PanSession? session)
    {
        if (session?.Follow is not { } follow) return;
        session.Follow = null;
        follow.Dispose();
    }

    private static void Retire(State state, PanSession session)
    {
        session.Retired = true;
        EndFollow(session);
        if (state.PendingPan?.Session == session) state.PendingPan = null;
    }

    private static Point Restrict(Point t, PanAxis axis) => axis switch
    {
        PanAxis.Horizontal => new Point(t.X, 0),
        PanAxis.Vertical => new Point(0, t.Y),
        _ => t,
    };

    /// <summary>WI3: how long an update made before the pan's pointer moved waits for that move.</summary>
    internal static readonly TimeSpan PanMoveWait = TimeSpan.FromMilliseconds(100);

    private static void Emit(View view, State state, PanSession session, GesturePhase kind, Point t, Point delta, InteractionPort port)
    {
        if (state.PendingPan is { } earlier) Deliver(view, state, earlier, flushed: true);
        var update = new PendingPan(session, kind, t, delta);
        if (port.PairsPanWithPointer)
        {
            // PN3 (Android): MAUI raises the pan before the pointer event of the same touch; that event completes it,
            // and an update no pointer event completes is delivered once the dispatch has unwound.
            state.PendingPan = update;
            state.Node.Root.Post(() =>
            {
                if (state.PendingPan == update) Deliver(view, state, update, flushed: true);
            });
            return;
        }
        if (port.NativePan(view) is { } sample)
        {
            session.Position = sample.Position;
            session.Velocity = sample.Velocity;
        }
        else if (port.TracksPanPointer && !session.PointerMoved && kind is GesturePhase.Began or GesturePhase.Changed)
        {
            if (state.MoveSincePress is { Moved: true } move && Timed(move.Velocity) && state.PressPosition is { } press
                && Reaches(move.Position, press, t))
            {
                // W48b: the move that caused it came first (after a stall, XAML raises it before the manipulation): it has
                // reached the update's translation, so it is that move, and its timestamped velocity is the update's.
                session.Position = move.Position;
                session.Velocity = move.Velocity;
                session.PointerMoved = true;
                Deliver(view, state, update, flushed: false);
                return;
            }
            update = new PendingPan(session, kind, t, delta, awaitsMoveSince: port.Now, pressedAt: state.PressTime);
            // WI3 (W48): WinUI raises the manipulation that starts a pan before the pointer move that caused it, so the
            // first updates have only the press sample. They wait for that move, dispatched right after, which the tracker
            // times by the event's own timestamp (OnPanPointer, the follower): the handling clock isn't the finger's, and a
            // UI-thread stall between the press and the update (a collection) made it far too low (the flake ledger's
            // Interaction_Pan_Values, round 3). The wait is timed, not posted: XAML raises a coalesced mouse move in a later
            // input pass, so after a stall a posted flush runs before the move it waits for (W48b). Only if no move comes
            // within PanMoveWait (or the next update or the end flushes it first) is it timed by the handling clock since the
            // press, as before (Deliver).
            state.PendingPan = update;
            port.Delay(PanMoveWait, () =>
            {
                if (state.PendingPan == update) Deliver(view, state, update, flushed: true);
            });
            return;
        }
        Deliver(view, state, update, flushed: false);
    }

    /// <summary>
    /// W48c: a move's velocity the input's timestamps could give. The press's timestamp runs 17–30 ms late of the moves', so
    /// a first step shorter than that has no positive span and the tracker reads 0; a move without movement reads 0 too.
    /// Such a move doesn't time a waiting update.
    /// </summary>
    private static bool Timed(Point velocity) => velocity != default;

    /// <summary>
    /// A pointer at <paramref name="at"/>, pressed at <paramref name="press"/>, has gone as far as the translation
    /// <paramref name="t"/> (within half a DIP; along the pan's axis, as <paramref name="t"/> is already restricted to it).
    /// </summary>
    private static bool Reaches(Point at, Point press, Point t)
    {
        double dx = at.X - press.X, dy = at.Y - press.Y;
        if (t.X == 0 && t.Y != 0) dx = 0;
        if (t.Y == 0 && t.X != 0) dy = 0;
        return Math.Sqrt(dx * dx + dy * dy) + 0.5 >= Math.Sqrt(t.X * t.X + t.Y * t.Y);
    }

    private static void Deliver(View view, State state, PendingPan update, bool flushed)
    {
        var session = update.Session;
        if (state.PendingPan == update) state.PendingPan = null;
        if (session.Retired) return;
        if (update.AwaitsMoveSince is { } handled && !session.PointerMoved)
        {
            // WI3's backstop: no move of the pan's pointer came to time it (or none the timestamps could time).
            t_estimatedPans++;
            var ms = (handled - update.PressedAt).TotalMilliseconds;
            session.Velocity = ms > 0 ? new Point(update.Translation.X / ms, update.Translation.Y / ms) : default;
        }
        if (flushed && InteractionPort.Current.PairsPanWithPointer) t_flushedPans++;
        if (session.Owner != InteractionOwner.Of(state.Node, view))
        {
            Retire(state, session);
            return;
        }
        if ((state.Node.Element as ViewElement)?.Modifiers?.Pan is not { } config) return;
        PanGesture Make(GesturePhase phase) =>
            new(update.Translation, update.Delta, session.Velocity, session.Position, session.Start, phase, false);
        switch (update.Kind)
        {
            case GesturePhase.Began:
                config.OnBegan?.Invoke(Make(GesturePhase.Began));
                config.OnChanged(Make(GesturePhase.Changed));
                break;
            case GesturePhase.Changed:
                config.OnChanged(Make(GesturePhase.Changed));
                break;
            case GesturePhase.Ended:
                config.OnEnded?.Invoke(Make(GesturePhase.Ended));
                break;
            default:
                config.OnCancelled?.Invoke(Make(GesturePhase.Cancelled));
                break;
        }
    }

    private static void OnPanPointer(View? view, PointerEventArgs e, bool down, bool released = false)
    {
        if (view is null || StateOf(view) is not { } state) return;
        using var dispatch = Dispatch();
        var port = InteractionPort.Current;
        // Review M6: another pointer's event (a second touch, the mouse) is not the pan's.
        if (port.TrackPointer(view, e, down, released) is not { } velocity) return;
        // A new press flushes an update still waiting for its move (WI3) first, with its own press's time, position and
        // velocity (PR #45's review, L1): nothing of the new press is recorded on it.
        if (down && state.PendingPan is { AwaitsMoveSince: not null } waiting) Deliver(view, state, waiting, flushed: true);
        var position = e.GetPosition(view) ?? state.LastPointerPosition;
        state.LastPointerPosition = position;
        if (down)
        {
            state.PressPosition = position;
            state.PressTime = port.Now;
            state.MoveSincePress?.Moved = false;
        }
        else
        {
            var move = state.MoveSincePress ??= new PressMove();
            move.Moved = true;
            move.Position = position;
            move.Velocity = velocity;
        }
        if (state.PanSession is { } session)
        {
            session.Position = position;
            session.Velocity = velocity;
            // W48c: a move the timestamps can't time (velocity 0) isn't the move a waiting update needs.
            if (!down && Timed(velocity)) session.PointerMoved = true;
        }
        if (state.PendingPan is { } pending)
        {
            pending.Session.Position = position;
            pending.Session.Velocity = velocity;
            Deliver(view, state, pending, flushed: pending.AwaitsMoveSince is not null && !pending.Session.PointerMoved);
        }
    }
}
