using Microsoft.UI.Reactor.Animation;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Animation;
using Microsoft.UI.Reactor.Maui.Direct;
using RTransition = Microsoft.UI.Reactor.Animation.Transition;

namespace Microsoft.UI.Reactor.Hosting;

// Spec 905 §3 (4d-2): implicit animation, enter and exit transitions, explicit scopes. One ownership machine per view and
// channel (§3.4.2): generations, a start barrier, operations sealed before they complete, settlement processed after
// MAUI's callbacks unwind (R-1), and a watchdog for generations MAUI lost (R-3).
public sealed partial class ReactorRoot
{
    // ── Scope capture (§3.4.8 B2) ────────────────────────────────────────────

    private readonly Lock _captureGate = new();
    private List<AnimationContribution>? _captured;
    private List<ScopeCapture>? _outstanding;

    // Accepted MarkDirty calls on the render thread, an already-dirty node's included: a marshaled setter's work asked
    // for a render when this moved while it ran (V7).
    private int _renderRequests;

    /// <summary>
    /// Captures the open scopes on the calling thread for this root's next commit (B2): the innermost curve (last writer
    /// wins) and every waiter on the stack, each registering the root under its own lock before this returns. Returns
    /// this call's own share (G4): a caller whose work then commits nothing releases exactly that, never another's. A
    /// capture made off the render thread isn't <paramref name="ready"/> until its marshaled work runs there (V3): a
    /// commit before that doesn't take it.
    /// </summary>
    internal ScopeCapture? CaptureAnimationScope(bool ready = true)
    {
        if (AnimationScope.Top is not { } frame) return null;
        lock (_captureGate)
        {
            var capture = new ScopeCapture(frame.Curve) { Ready = ready };
            for (var f = frame; f is not null; f = ScopeFrame.Open(f.Outer))
            {
                if (f.Waiter is not { } waiter) continue;
                AnimationContribution? contribution = null;
                if (_captured is { } list)
                    foreach (var c in list)
                        if (ReferenceEquals(c.Waiter, waiter)) { contribution = c; break; }
                if (contribution is null) (_captured ??= []).Add(contribution = waiter.Capture(this));
                contribution.CaptureRefs++;
                (capture.Contributions ??= []).Add(contribution);
            }
            (_outstanding ??= []).Add(capture);
            return capture;
        }
    }

    /// <summary>
    /// Releases a capture whose work committed nothing (G4, G6): its contributions are registered once no other
    /// outstanding capture holds them, so they settle at once unless an earlier commit already gave them operations.
    /// </summary>
    private void ReleaseCapture(ScopeCapture? capture)
    {
        if (capture is null) return;
        List<AnimationContribution>? register = null;
        lock (_captureGate)
        {
            if (capture.Done) return;
            capture.Done = true;
            _outstanding?.Remove(capture);
            if (_outstanding is { Count: 0 }) _outstanding = null;
            Unhold(capture, ref register);
        }
        if (register is not null)
            foreach (var contribution in register) contribution.Register();
    }

    /// <summary>A capture's marshaled work reached the render thread: the next commit takes it (V3).</summary>
    private void MakeReady(ScopeCapture? capture)
    {
        if (capture is null) return;
        lock (_captureGate) capture.Ready = true;
    }

    // Under the capture lock: a capture let go of its contributions; those no other capture holds are free to register.
    private void Unhold(ScopeCapture capture, ref List<AnimationContribution>? free)
    {
        if (capture.Contributions is not { } contributions) return;
        foreach (var contribution in contributions)
            if (--contribution.CaptureRefs == 0)
            {
                _captured?.Remove(contribution);
                (free ??= []).Add(contribution);
            }
        if (_captured is { Count: 0 }) _captured = null;
    }

    /// <summary>
    /// A commit takes the ready captures (V3): the curve of the latest (last writer wins) and their contributions, each
    /// once. A contribution a not-yet-ready capture still holds gets this commit's operations but registers later, with
    /// that capture's commit or release.
    /// </summary>
    private (Curve? Curve, bool HasCurve, List<AnimationContribution>? Contributions) TakeReadyCaptures()
    {
        Curve? curve = null;
        var hasCurve = false;
        List<AnimationContribution>? contributions = null;
        if (_outstanding is not { } outstanding) return (curve, hasCurve, contributions);
        List<AnimationContribution>? ignored = null;
        for (var i = 0; i < outstanding.Count; i++)
        {
            var capture = outstanding[i];
            if (!capture.Ready) continue;
            capture.Done = true;
            (curve, hasCurve) = (capture.Curve, true);
            if (capture.Contributions is { } held)
                foreach (var contribution in held)
                    if (!(contributions ??= []).Contains(contribution)) contributions.Add(contribution);
            Unhold(capture, ref ignored);
        }
        outstanding.RemoveAll(static c => c.Done);
        if (outstanding.Count == 0) _outstanding = null;
        return (curve, hasCurve, contributions);
    }

    /// <summary>
    /// The render-thread marshal the core uses for an off-thread hook call (a state setter run from a
    /// <see cref="Task.Run(Action)"/> inside a scope). The core marshals before the setter reaches
    /// <see cref="MarkDirty(Node)"/>, so the scope is captured here, on the calling thread, before posting (B2); if the
    /// marshaled work then asks for no render itself, its capture is released rather than left for a commit other work
    /// asked for (V7: the root's own pending work doesn't count).
    /// </summary>
    private bool EnqueueHookWork(Action work)
    {
        if (AnimationScope.Top is null) return _owner.Enqueue(work);
        var capture = CaptureAnimationScope(ready: false);
        var posted = _owner.Enqueue(() =>
        {
            MakeReady(capture);
            var requests = _renderRequests;
            try
            {
                work();
            }
            finally
            {
                if (_renderRequests == requests) ReleaseCapture(capture);
            }
        });
        if (!posted) ReleaseCapture(capture);
        return posted;
    }

    // ── The commit's animation context ──────────────────────────────────────

    private sealed class CommitAnimations
    {
        public Curve? Ambient;
        public bool Rebind;
        public List<AnimationContribution>? Contributions;
        public AnimationOperation? Implicit;
        public List<AnimationOperation>? Operations;
        public List<PendingEnter>? Enters;
        public List<(Node Host, int Live)>? Retained;

        /// <summary>
        /// The owner root's commit's contributions (G3, V4): this commit's operations count toward them too, and the owner's
        /// commit registers them, not this one.
        /// </summary>
        public List<AnimationContribution>? Inherited;
    }

    private CommitAnimations? _anim;
    private int _animDepth;
    private bool _rebindPending;
    private long _animationEpoch;
    private readonly List<ExitGhost> _ghosts = [];

    /// <summary>The binding epoch (§3.4.6): a rebind moves it on, and every callback from before is stale.</summary>
    internal long AnimationEpoch => _animationEpoch;

    /// <summary>Ghosts still playing their exit in this root; for tests.</summary>
    internal int GhostCount => _ghosts.Count;

    private void BeginAnimationCommit()
    {
        if (_animDepth++ > 0) return;
        Curve? ambient;
        bool hasAmbient;
        List<AnimationContribution>? contributions;
        lock (_captureGate) (ambient, hasAmbient, contributions) = TakeReadyCaptures();
        // G3: a child root (a realized cell) rendering inside its owner's commit is part of that commit, unless it rebinds:
        // it takes the owner's curve unless it captured its own, and the owner's waiters whatever it captured (V4), each
        // waiter once (its own contribution, if it has one for that waiter, already counts the operations).
        List<AnimationContribution>? inherited = null;
        if (!_rebindPending && ContextParent?.Root is { _animDepth: > 0, _anim: { Rebind: false } owner })
        {
            if (!hasAmbient && owner.Ambient is not null) (ambient, hasAmbient) = (owner.Ambient, true);
            inherited = Inherit(owner.Contributions, contributions, Inherit(owner.Inherited, contributions, null));
        }
        // A commit with nothing ambient, nothing waiting and no rebind allocates its context only if it animates.
        if (!hasAmbient && contributions is null && inherited is null && !_rebindPending) return;
        _anim = new CommitAnimations { Ambient = ambient, Contributions = contributions, Rebind = _rebindPending, Inherited = inherited };

        static List<AnimationContribution>? Inherit(List<AnimationContribution>? from, List<AnimationContribution>? own, List<AnimationContribution>? into)
        {
            if (from is null) return into;
            foreach (var contribution in from)
            {
                var waiting = false;
                if (own is not null)
                    foreach (var mine in own) waiting |= ReferenceEquals(mine.Waiter, contribution.Waiter);
                if (into is not null)
                    foreach (var taken in into) waiting |= ReferenceEquals(taken.Waiter, contribution.Waiter);
                if (!waiting) (into ??= []).Add(contribution);
            }
            return into;
        }
    }

    private CommitAnimations? CommitContext => _animDepth > 0 ? _anim ??= new CommitAnimations() : null;

    private void EndAnimationCommit()
    {
        if (--_animDepth > 0) return;
        var ctx = _anim;
        _anim = null;
        if (ctx is not null)
        {
            try
            {
                StartPendingEnters(ctx);
                if (ctx.Rebind && ctx.Retained is { } retained)
                    foreach (var (host, live) in retained)
                        if (!host.Unmounted && !host.Exiting) ForceEstablish(host, live);
            }
            finally
            {
                if (ctx.Operations is { } operations)
                    foreach (var operation in operations) Seal(operation);
                if (ctx.Contributions is { } contributions)
                    foreach (var contribution in contributions)
                    {
                        bool held;
                        lock (_captureGate) held = contribution.CaptureRefs > 0;
                        if (!held) contribution.Register();
                    }
            }
        }
        DrainAnimations();
    }

    /// <summary>How many times this root was rebound to another item: part of an interaction's owner (spec 906 §3.3.5 OW1).</summary>
    internal long RebindGeneration { get; private set; }

    /// <summary>A cell's root renders another item on the same tree (§3.4.6): an ownership reset, then B applied at once.</summary>
    internal void RenderRebind(Element? element)
    {
        RebindGeneration++;
        _rebindPending = _root is not null;
        try
        {
            Render(element);
        }
        finally
        {
            _rebindPending = false;
        }
    }

    private AnimationOperation NewOperation(OperationKind kind, CommitAnimations? ctx)
    {
        var operation = new AnimationOperation(kind, this);
        if (ctx is not null)
        {
            (ctx.Operations ??= []).Add(operation);
            if (ctx.Contributions is { } contributions)
                foreach (var contribution in contributions) contribution.Add(operation);
            if (ctx.Inherited is { } inherited)
                foreach (var contribution in inherited) contribution.Add(operation);
        }
        return operation;
    }

    private void Seal(AnimationOperation operation)
    {
        if (operation.Sealed) return;
        operation.Sealed = true;
        TryComplete(operation);
    }

    /// <summary>Test seam: an operation completed, with its manifest (F3's compound oracle).</summary>
    [ThreadStatic] internal static Action<AnimationOperation>? OperationCompleted;

    private void TryComplete(AnimationOperation operation)
    {
        if (operation.Completed || !operation.Sealed || operation.Unsettled > 0) return;
        operation.Completed = true;
        OperationCompleted?.Invoke(operation);
        Enqueue(() =>
        {
            foreach (var contribution in operation.Contributions) contribution.OperationCompleted();
            if (operation.Ghost is { } ghost) FinalizeGhost(ghost, fromAncestor: false);
            // G1: a completed operation lets go of what it held. A surviving channel's settled tween still points at it, so
            // it keeps no entries (a count only) and drops its waiters and ghost here; nothing reaches removed siblings.
            operation.Contributions.Clear();
            operation.Ghost = null;
        });
    }

    private static void Register(AnimationOperation? operation, Tween tween)
    {
        if (operation is null) return;
        tween.Operation = operation;
        operation.Registered++;
        operation.Unsettled++;
    }

    // ── Channel values on ViewModifiers ─────────────────────────────────────

    private static readonly AnimChannel[] Channels = [AnimChannel.Opacity, AnimChannel.Translation, AnimChannel.Scale, AnimChannel.Rotation];

    private static (double? X, double? Y) Declared(ViewModifiers? m, AnimChannel channel) => channel switch
    {
        AnimChannel.Opacity => (m?.Opacity, null),
        AnimChannel.Translation => (m?.TranslationX, m?.TranslationY),
        AnimChannel.Scale => (m?.Scale, null),
        _ => (m?.Rotation, null),
    };

    private static ChannelValue Effective(ViewModifiers? m, AnimChannel channel) => channel switch
    {
        AnimChannel.Opacity => new(m?.Opacity ?? 1),
        AnimChannel.Translation => new(m?.TranslationX ?? 0, m?.TranslationY ?? 0),
        AnimChannel.Scale => new(m?.Scale ?? 1),
        _ => new(m?.Rotation ?? 0),
    };

    private static bool ChannelsDiffer(ViewModifiers? p, ViewModifiers? n) =>
        p?.Opacity != n?.Opacity || p?.TranslationX != n?.TranslationX || p?.TranslationY != n?.TranslationY
        || p?.Scale != n?.Scale || p?.Rotation != n?.Rotation;

    private static bool Names(AnimateProperty properties, AnimChannel channel) => channel switch
    {
        AnimChannel.Opacity => (properties & AnimateProperty.Opacity) != 0,
        AnimChannel.Translation => (properties & AnimateProperty.Offset) != 0,
        AnimChannel.Scale => (properties & AnimateProperty.Scale) != 0,
        _ => (properties & AnimateProperty.Rotation) != 0,
    };

    private static ViewModifiers? ModifiersOf(Element? element) => (element as ViewElement)?.Modifiers;

    // ── Plan, then start (§3.4.2 S2, S3, S5, S6, S9; §3.4.4 P1, P2; D4) ────────

    internal enum ChangeKind { Update, Pass }

    /// <summary>What a host update will do to its channels, decided before the handler writes and carried out after.</summary>
    internal sealed class ChannelPlan(Node node)
    {
        public Node Node { get; } = node;
        public List<Tween> Starts { get; } = [];
    }

    /// <summary>
    /// Decides each changed channel before the handler writes (S3): animated ones take their start value from the
    /// presentation and, on a direct view, keep it on screen through the remap (P1); immediate ones cancel their tween
    /// and drop the override first (P2). On a Controls view every changed channel's handle is aborted once (S9).
    /// Returns null (nothing to do) when no channel changed: an unchanged render writes nothing (S6).
    /// </summary>
    private ChannelPlan? PlanChannels(Node node, Element? previous, Element next, ChangeKind kind)
    {
        var p = ModifiersOf(previous);
        var n = ModifiersOf(next);
        if (ReferenceEquals(p, n) || !ChannelsDiffer(p, n) || node.Native is not { } native) return null;
        if (native is not (VisualElement or DirectView)) return null;
        var ctx = _animDepth > 0 ? _anim : null;
        ChannelPlan? plan = null;
        foreach (var channel in Channels)
        {
            var before = Declared(p, channel);
            var after = Declared(n, channel);
            if (before == after) continue;
            var host = node.Anim;
            var state = host?.Get(channel);
            var running = state?.Current is { Settled: false } current && current.IsCurrent ? current : null;
            var curve = ResolveCurve(node, n, channel, kind, ctx, native);
            var presented = AnimationDriver.Presented(native, channel);
            var target = Effective(n, channel);
            bool moveX = true, moveY = channel == AnimChannel.Translation;
            if (channel == AnimChannel.Translation)
            {
                // D4: clearing both axes is immediate; clearing one fixes it at its cleared value and tweens the other.
                if (after.X is null && after.Y is null) curve = null;
                else
                {
                    if (before.X is not null && after.X is null) moveX = false;
                    if (before.Y is not null && after.Y is null) moveY = false;
                    if (!moveX && Math.Abs(presented.Y - target.Y) < 1e-9) curve = null;
                    if (!moveY && Math.Abs(presented.X - target.X) < 1e-9) curve = null;
                }
            }
            else if (after.X is null) curve = null; // S2: a clear is immediate.
            // An enter being retargeted keeps its owner, and its own curve when nothing else resolves (S3).
            var owner = TweenOwner.Implicit;
            if (running is { Owner: TweenOwner.Enter } enter && (after.X is not null || after.Y is not null))
            {
                owner = TweenOwner.Enter;
                curve ??= enter.Curve.Immediate ? null : EnterCurveOf(enter);
            }
            var compiled = curve is null ? null : CurveFunctions.Compile(curve);
            if (compiled is { Immediate: true }) compiled = null;

            if (running is not null) running.Aborting = compiled is null ? SettleReason.Cancelled : SettleReason.Superseded;
            // S9: before the write, whatever runs under the channel's handle is aborted (an app animation too) — on a host
            // Reactor animates: one with animation state, an animation configuration or a transition, or a change that
            // animates now. A plain view's declared change leaves an app animation alone, as before animations (4d-1): its
            // render is posted, so an app fade started in the same turn as the state change would otherwise be lost.
            if (native is VisualElement element && (compiled is not null || host is not null || p?.AnimationConfig is not null
                    || n?.AnimationConfig is not null || p?.ElementTransition is not null || n?.ElementTransition is not null))
                AbortHandle(element, channel, compiled is null ? node : null, node);
            else if (running?.Animatable is { } animatable) AbortHandle(animatable, channel, owner: node);

            if (compiled is null)
            {
                if (native is DirectView direct)
                {
                    direct.ClearPresented(channel, remap: false);
                    // D4: one axis cleared while the other keeps its value: nothing more animates.
                }
                continue;
            }

            host ??= node.Anim = new HostAnimation(node);
            state = host.GetOrCreate(channel);
            var start = presented;
            if (channel == AnimChannel.Translation)
            {
                // The cleared axis is written as cleared before mapping; the tween never computes it.
                if (!moveX) start = start with { X = target.X };
                if (!moveY) start = start with { Y = target.Y };
            }
            var tween = new Tween(host, state, channel, state.Generation + 1, _animationEpoch, owner, compiled, start, target, moveX, moveY);
            state.Generation = tween.Id;
            // P1: a direct view keeps showing the presentation through the handler's remap; the first tick moves it.
            if (native is DirectView view) view.SetPresented(channel, start.X, start.Y, tween.Id, remap: false);
            (plan ??= new ChannelPlan(node)).Starts.Add(tween);
        }
        return plan;
    }

    private static Curve? EnterCurveOf(Tween enter) => enter.Host.Node.Element is ViewElement { Modifiers.ElementTransition: { } transition } ? transition.Curve ?? DefaultTransitionCurve : DefaultTransitionCurve;

    private static readonly Curve DefaultTransitionCurve = Curve.Ease(300, Microsoft.UI.Reactor.Animation.Easing.Decelerate);

    /// <summary>
    /// S3's curve: none at a rebind or on a view without a handler; in a pass, only the host's own <c>.Animate</c> (never the
    /// ambient); otherwise the commit's ambient curve, else the configuration's when it names the channel.
    /// </summary>
    private static Curve? ResolveCurve(Node node, ViewModifiers? next, AnimChannel channel, ChangeKind kind, CommitAnimations? ctx, object native)
    {
        if (ctx is { Rebind: true } || !AnimationDriver.HasHandler(native)) return null;
        var config = next?.AnimationConfig is { } c && Names(c.Properties, channel) ? c.Curve : null;
        if (kind == ChangeKind.Pass) return config;
        return ctx?.Ambient ?? config;
    }

    /// <summary>Starts the planned generations after the handler wrote (S3): a Controls view's start writes <c>from</c> in the same turn.</summary>
    private void StartPlanned(ChannelPlan? plan)
    {
        if (plan is null) return;
        var ctx = _animDepth > 0 ? CommitContext : null;
        AnimationOperation? operation = null;
        foreach (var tween in plan.Starts)
        {
            if (ctx is not null) Register(operation = ctx.Implicit ??= NewOperation(OperationKind.Implicit, ctx), tween);
            StartTween(tween);
        }
    }

    // ── The start barrier and the driver (§3.4.2, §3.4.1 D2) ────────────────

    /// <summary>
    /// Starts generation <paramref name="tween"/> through the start-registration barrier: anything that settles inside
    /// MAUI's <c>Animate</c> (reduced motion, a stale <c>finished</c> of the aborted entry) is recorded there and acted on
    /// only after it returns.
    /// </summary>
    private void StartTween(Tween tween)
    {
        var state = tween.State;
        state.Current = tween;
        state.Generation = tween.Id;
        if (AnimationDriver.InCallback)
        {
            // R-1: no start from inside a MAUI callback (C17 (a)). The start value shows now, in this turn (a Controls
            // view's is written after the handler's target; a direct view's override is set already); MAUI's Animate
            // runs once the callback has unwound, unless the generation was superseded or torn down meanwhile.
            if (tween.Host.Node.Native is VisualElement)
            {
                try
                {
                    Write(tween, tween.From);
                    tween.LastWritten = tween.From;
                }
                catch (Exception ex)
                {
                    Fail(tween, ex, inWrite: true);
                    return;
                }
            }
            Enqueue(() =>
            {
                if (tween.Settled) return;
                if (!tween.IsCurrent || tween.Aborting != SettleReason.None)
                {
                    Settle(tween, tween.Aborting != SettleReason.None ? tween.Aborting : SettleReason.Superseded);
                    return;
                }
                StartTweenNow(tween);
            });
            return;
        }
        StartTweenNow(tween);
    }

    private void StartTweenNow(Tween tween)
    {
        var host = tween.Host;
        var node = host.Node;
        var state = tween.State;
        var native = node.Native!;
        var manager = AnimationDriver.ManagerFor(native);
        var animatable = native as Microsoft.Maui.Controls.IAnimatable ?? host.Token;
        tween.Animatable = animatable;
        tween.State.StartedGeneration = tween.Id;
        tween.Manager = manager;
        if (manager is null)
        {
            // S11: no handler any more; the target is written and the generation settles.
            WriteGuarded(tween, tween.To);
            Settle(tween, SettleReason.Completed);
            return;
        }
        tween.InStart = true;
        try
        {
            animatable.Animate<double>(AnimationDriver.Handle(tween.Channel), static t => t, t => Step(tween, t), AnimationDriver.Rate,
                tween.Curve.LengthMs, Microsoft.Maui.Easing.Linear, (_, _) => Finished(tween), null, manager);
        }
        catch (Exception ex)
        {
            Fail(tween, ex, inWrite: false);
        }
        finally
        {
            tween.InStart = false;
        }
        if (!tween.Settled)
        {
            // The timer holds the generation only through a ticket its settlement clears, so a torn-down view isn't kept
            // alive until the deadline.
            var ticket = tween.Watchdog = new WatchdogTicket(this, tween);
            AnimationDriver.Schedule(AnimationDriver.WatchdogMs(tween.Curve.LengthMs), () =>
            {
                if (ticket.Root is { } root && ticket.Tween is { } pending) root._scheduler.Post(() => root.Watchdog(pending));
            });
        }
    }

    // MAUI's step callback, guarded (§3.4.7): a stale generation writes nothing; an unchanged value isn't written again.
    private void Step(Tween tween, double t)
    {
        // Android runs MAUI's force-finish on the thread that delivered the duration-scale change (§3.12.6): Reactor's
        // state is the UI thread's, so the callback runs there, carrying whether the platform's animations were off when
        // MAUI called it (they may be back on by the time the post runs).
        var disabled = t >= 1 && tween.Manager?.Ticker.SystemEnabled == false;
        if (!_scheduler.CheckAccess())
        {
            PostStep(tween, t, disabled);
            return;
        }
        RunStep(tween, t, disabled);
    }

    private void RunStep(Tween tween, double t, bool disabled)
    {
        if (tween.Settled || !tween.IsCurrent) return;
        if (t >= 1 && tween.LastWritten is { } last && last.Near(tween.To))
        {
            tween.FinalRan = true;
            SettleIfForceFinished(tween, disabled);
            return;
        }
        AnimationDriver.EnterCallback();
        try
        {
            ChannelValue value;
            try
            {
                value = tween.At(t);
            }
            catch (Exception ex)
            {
                Fail(tween, ex, inWrite: false);
                return;
            }
            if (tween.LastWritten is not { } previous || !previous.Near(value))
            {
                try
                {
                    Write(tween, value);
                    tween.LastWritten = value;
                }
                catch (Exception ex)
                {
                    Fail(tween, ex, inWrite: true);
                    return;
                }
            }
            if (t >= 1)
            {
                tween.FinalRan = true;
                SettleIfForceFinished(tween, disabled);
            }
        }
        finally
        {
            AnimationDriver.ExitCallback();
        }
    }

    // Separate methods: a lambda in Step would allocate its closure on every tick, on the UI thread too.
    private void PostStep(Tween tween, double t, bool disabled) => _scheduler.Post(() => RunStep(tween, t, disabled));

    private void PostFinished(Tween tween, bool disabled) => _scheduler.Post(() => RunFinished(tween, disabled));

    // With the platform's animations off, the last step is MAUI's force-finish; on Android its finished never comes, so
    // the generation settles here (ReducedMotion) rather than at its watchdog. A finished that does come is ignored (R-2).
    private void SettleIfForceFinished(Tween tween, bool disabled)
    {
        if (!tween.Settled && disabled) Settle(tween, SettleReason.ReducedMotion);
    }

    // MAUI's finished, wrapped: the reason comes from Reactor's own abort, else from whether the final callback ran (§3.4.2).
    private void Finished(Tween tween)
    {
        var disabled = tween.Manager?.Ticker.SystemEnabled == false;
        if (!_scheduler.CheckAccess())
        {
            PostFinished(tween, disabled);
            return;
        }
        RunFinished(tween, disabled);
    }

    private void RunFinished(Tween tween, bool disabled)
    {
        AnimationDriver.EnterCallback();
        try
        {
            if (tween.Settled) return; // R-2: a second finished for one generation is ignored.
            var reason = tween.Aborting != SettleReason.None ? tween.Aborting
                : tween.FinalRan ? (disabled ? SettleReason.ReducedMotion : SettleReason.Completed)
                : SettleReason.AppTookOver;
            Settle(tween, reason);
        }
        catch (Exception ex)
        {
            ReportAnimationError(tween.Host.Node, ex);
        }
        finally
        {
            AnimationDriver.ExitCallback();
        }
    }

    private void Write(Tween tween, ChannelValue value)
    {
        var native = tween.Host.Node.Native;
        if (native is null) return;
        _echo.WriteSuppressed(native, (tween, value), static (target, s) => AnimationDriver.Write(target, s.tween.Channel, s.value, s.tween.Id));
    }

    /// <summary>
    /// Aborts whatever runs under a channel's handle (S9 and the rest). Inside a MAUI callback it is queued until the
    /// callback unwinds (R-1); <paramref name="reassert"/>, a Controls host whose declared value was just written at once,
    /// gets that value written again after the queued abort, in case the aborted animation ticked over it meanwhile.
    /// </summary>
    private bool AbortHandle(Microsoft.Maui.Controls.IAnimatable animatable, AnimChannel channel, Node? reassert = null, Node? owner = null)
    {
        if (!AnimationDriver.InCallback) return AnimationDriver.Abort(animatable, channel);
        var running = animatable.AnimationIsRunning(AnimationDriver.Handle(channel));
        // A render's queued abort belongs to that render: if a newer generation has started on MAUI since (outside a
        // callback, before this drain), its start already replaced whatever ran under the handle, and aborting now would
        // stop the newer generation (deviation 4's queued branch).
        var started = owner?.Anim?.Get(channel)?.StartedGeneration ?? 0;
        Enqueue(() =>
        {
            if (owner is not null && (owner.Anim?.Get(channel)?.StartedGeneration ?? 0) != started) return;
            AnimationDriver.Abort(animatable, channel);
            if (reassert is { Unmounted: false, Exiting: false, Native: VisualElement native }
                && reassert.Anim?.Get(channel)?.Current is not { Settled: false })
                _echo.WriteSuppressed(native, (channel, Effective(ModifiersOf(reassert.Applied ?? reassert.Element), channel)),
                    static (target, s) => AnimationDriver.Write(target, s.channel, s.Item2, 0));
        });
        return running;
    }

    private void WriteGuarded(Tween tween, ChannelValue value)
    {
        try
        {
            Write(tween, value);
        }
        catch (Exception ex)
        {
            ReportAnimationError(tween.Host.Node, ex);
        }
    }

    /// <summary>A guarded callback threw (§3.4.7): Failed, the target once unless the write itself failed, the abort and the report queued.</summary>
    private void Fail(Tween tween, Exception error, bool inWrite)
    {
        if (tween.Settled) return;
        Settle(tween, SettleReason.Failed);
        if (!inWrite && !tween.Host.Node.Unmounted && tween.IsCurrent) WriteGuarded(tween, tween.To);
        Enqueue(() =>
        {
            // The MAUI entry may still tick; it is stale now, so it writes nothing, and it is aborted once MAUI has unwound.
            if (tween.Animatable is { } animatable && tween.Host.Node.Native is not null)
            {
                try
                {
                    if (ReferenceEquals(tween.State.Current, tween)) AnimationDriver.Abort(animatable, tween.Channel);
                }
                catch (Exception ex)
                {
                    global::System.Diagnostics.Trace.TraceError($"Reactor: aborting a failed animation failed: {ex}");
                }
            }
        });
        ReportAnimationError(tween.Host.Node, error);
    }

    /// <summary>Settles a generation exactly once; what follows is processed after MAUI's stack unwinds (R-1).</summary>
    private void Settle(Tween tween, SettleReason reason)
    {
        if (tween.Settled) return;
        tween.Settled = true;
        tween.Reason = reason;
        if (tween.Watchdog is { } ticket)
        {
            ticket.Root = null;
            ticket.Tween = null;
        }
        if (tween.InStart) tween.SettledDuringStart = true;
        Enqueue(() => ProcessSettlement(tween));
    }

    private void ProcessSettlement(Tween tween)
    {
        var state = tween.State;
        var native = tween.Host.Node.Native;
        if (ReferenceEquals(state.Current, tween))
        {
            switch (tween.Reason)
            {
                case SettleReason.Completed or SettleReason.ReducedMotion or SettleReason.Failed or SettleReason.Teardown:
                    // P3: completion removes this generation's override; an exit keeps its presentation until detachment (F4).
                    if (native is DirectView direct && tween.Owner != TweenOwner.Exit && tween.Reason != SettleReason.Teardown)
                        direct.ClearPresented(tween.Channel, tween.Id);
                    break;
                case SettleReason.AppTookOver:
                    break;
            }
        }
        // E4's order: an exit root leaves the native list before its ghost is finalized.
        if (tween.ExitRoot is { } root && --root.Pending == 0) DetachExitRoot(root, tween.Operation?.Ghost);
        if (tween.Operation is { } operation)
        {
            operation.Unsettled--;
            TryComplete(operation);
        }
    }

    /// <summary>
    /// R-3: a generation MAUI never settled. Settles as Watchdog and reports once per view; writes the target only where
    /// ownership is proven (F5): a direct view whose override is still this generation's, or a Controls view whose property
    /// still holds exactly the value this generation last wrote — nobody else has written it since (§3.12.3, deviation 16).
    /// </summary>
    private void Watchdog(Tween tween)
    {
        if (tween.Settled) return;
        var host = tween.Host;
        if (!host.WatchdogReported)
        {
            host.WatchdogReported = true;
            AnimationReports.Once($"Watchdog:{host.Node.Element.GetType().Name}", "Watchdog",
                $"A {tween.Channel} animation of a {host.Node.Element.GetType().Name} wasn't settled by MAUI within its deadline; Reactor stopped waiting for it.");
        }
        var owned = tween.IsCurrent && host.Node.Native switch
        {
            DirectView direct => direct.PresentedGeneration(tween.Channel) == tween.Id,
            VisualElement element => tween.LastWritten is { } last && AnimationDriver.Presented(element, tween.Channel) == last,
            _ => false,
        };
        if (owned) WriteGuarded(tween, tween.To);
        Settle(tween, SettleReason.Watchdog);
    }

    // ── The drain (R-1) ─────────────────────────────────────────────────────

    private readonly Queue<Action> _animQueue = new();
    private bool _drainPosted;
    private int _drainRounds;

    private void Enqueue(Action work)
    {
        _animQueue.Enqueue(work);
        // Inside a commit, the commit drains at its end; elsewhere (a MAUI callback, a pass) after the stack unwinds.
        if (_animDepth > 0 && !AnimationDriver.InCallback) return;
        PostDrain();
    }

    private bool _postingDrain;

    private void PostDrain()
    {
        // A scheduler that runs posted work inline (against IRenderScheduler's contract) would re-enter here from inside
        // a MAUI callback without end; the queue then waits for the next drain instead.
        if (_drainPosted || _postingDrain) return;
        _drainPosted = true;
        _postingDrain = true;
        try
        {
            _scheduler.Post(() =>
            {
                _drainPosted = false;
                DrainAnimations();
            });
        }
        finally
        {
            _postingDrain = false;
        }
    }

    private void DrainAnimations()
    {
        if (_animQueue.Count == 0)
        {
            _drainRounds = 0;
            return;
        }
        if (AnimationDriver.InCallback)
        {
            PostDrain();
            return;
        }
        EnterTransaction();
        try
        {
            var count = _animQueue.Count;
            for (var i = 0; i < count && _animQueue.TryDequeue(out var work); i++)
            {
                try
                {
                    work();
                }
                catch (Exception ex)
                {
                    global::System.Diagnostics.Trace.TraceError($"Reactor: an animation's settlement failed: {ex}");
                    if (UnhandledException is { } handler)
                    {
                        try { handler(ex); }
                        catch (Exception escaped) { global::System.Diagnostics.Trace.TraceError($"Reactor: reporting it failed: {escaped}"); }
                    }
                }
                // Detachments queued so far sync once per parent host before a finalization in the same drain runs.
                if (_animQueue.Count == 0 || i + 1 == count) SyncDetached();
            }
            SyncDetached();
        }
        finally
        {
            ExitTransaction();
        }
        if (_animQueue.Count == 0)
        {
            _drainRounds = 0;
            return;
        }
        // R-1: still busy after eight drains is reported once, and what is left runs at once.
        if (++_drainRounds >= 8)
        {
            AnimationReports.Once("DrainRounds", "Drain", "Animation work kept queueing more work for eight drains; what was queued then ran at once, and anything it queued is posted.");
            _drainRounds = 0;
            // Bounded to what is queued now: work that keeps queueing more can't hold the UI thread here.
            for (var left = _animQueue.Count; left > 0 && _animQueue.TryDequeue(out var work); left--)
            {
                try { work(); }
                catch (Exception ex) { global::System.Diagnostics.Trace.TraceError($"Reactor: an animation's settlement failed: {ex}"); }
            }
            if (_animQueue.Count > 0) PostDrain();
            return;
        }
        PostDrain();
    }

    /// <summary>Routes an animation failure to the boundaries after MAUI's stack unwinds (§3.4.7, through 4d-1's V1–V3 paths).</summary>
    private void ReportAnimationError(Node origin, Exception error) => _scheduler.Post(() =>
    {
        try
        {
            var live = origin;
            // A ghost reports to its parent host; a finalized node to its former parent, else the root.
            for (var n = origin; n is not null; n = n.Parent)
                if (n.Anim?.Ghost is { ParentHost: { } parentHost }) { live = parentHost; break; }
            while (live.Unmounted && live.Parent is { } parent) live = parent;
            if (!live.Unmounted) HandleChildError(live == origin ? origin : live, error, live);
            else if (UnhandledException is { } handler) handler(error);
            else global::System.Diagnostics.Trace.TraceError($"Reactor: an animation failed after its tree was unmounted: {error}");
        }
        catch (Exception escaped)
        {
            // Reporting that itself throws is traced: nothing propagates into the platform's frame callback.
            global::System.Diagnostics.Trace.TraceError($"Reactor: reporting an animation failure failed: {escaped}");
        }
    });

    // ── Teardown ─────────────────────────────────────────────────────────────

    /// <summary>Aborts a host's generations with no write (Teardown); its view, root or window went away.</summary>
    private static void TeardownTweens(Node node)
    {
        if (node.Anim is not { } host) return;
        if (host.WaitingEnter is { } waiting) node.Root.ReleaseEnterPlaceholder(waiting);
        host.WaitingEnter = null;
        foreach (var tween in host.Running().ToArray())
        {
            tween.Aborting = SettleReason.Teardown;
            try
            {
                if (tween.Animatable is { } animatable) node.Root.AbortHandle(animatable, tween.Channel);
            }
            catch (Exception ex)
            {
                global::System.Diagnostics.Trace.TraceError($"Reactor: aborting an animation at teardown failed: {ex}");
            }
            node.Root.Settle(tween, SettleReason.Teardown);
        }
    }

    // ── Enters (S4) ──────────────────────────────────────────────────────────

    /// <summary>A host mounted in a commit with an enter side is entered once the natives are synchronized.</summary>
    private void NoteMounted(Node node)
    {
        if (node.Applied is not ViewElement { Modifiers.ElementTransition: { } transition }) return;
        if (transition.GetEnterTransition() is not { } enter) return;
        var ctx = CommitContext;
        if (ctx is null || ctx.Rebind) return;
        var curve = ctx.Ambient ?? transition.Curve ?? DefaultTransitionCurve;
        (ctx.Enters ??= []).Add(new PendingEnter(node, enter, curve));
    }

    private void StartPendingEnters(CommitAnimations ctx)
    {
        if (ctx.Enters is not { Count: > 0 } enters) return;
        ctx.Enters = null;
        foreach (var enter in enters)
        {
            if (enter.Host.Unmounted || enter.Host.Exiting || enter.Host.Native is null) continue;
            enter.Operation = NewOperation(OperationKind.Enter, ctx);
            BeginEnter(enter);
        }
    }

    // The start state is written now, relative to rest; the generations start now, or when the handler connects (P5).
    private void BeginEnter(PendingEnter enter)
    {
        var node = enter.Host;
        var native = node.Native!;
        var rest = ModifiersOf(node.Applied);
        var host = node.Anim ??= new HostAnimation(node);
        var starts = new List<(AnimChannel Channel, ChannelValue From, ChannelValue To)>();
        CollectTransition(enter.Enter, isEnter: true, rest, starts);
        if (starts.Count == 0) { enter.Operation!.Sealed = true; TryComplete(enter.Operation); return; }
        var compiled = CurveFunctions.Compile(enter.Curve);
        // The start state, on either registry: a direct view's override (shown when the handler connects), a Controls property.
        foreach (var (channel, startValue, _) in starts)
        {
            var state = host.GetOrCreate(channel);
            state.Generation++;
            if (native is DirectView direct) direct.SetPresented(channel, startValue.X, startValue.Y, state.Generation);
            else _echo.WriteSuppressed(native, (channel, startValue), static (target, s) => AnimationDriver.Write(target, s.channel, s.startValue, 0));
        }
        if (compiled.Immediate)
        {
            foreach (var (channel, _, to) in starts) WriteRest(node, channel, to);
            Seal(enter.Operation!);
            return;
        }
        if (!AnimationDriver.HasHandler(native))
        {
            // G5: the enter is still to come, so its operation (and any waiter on it) stays open until it starts or is
            // abandoned (teardown, exit, rebind).
            // L1: a handler that never comes (a page never attached) holds the waiter only until the watchdog's deadline;
            // the enter still plays if the handler arrives later.
            enter.Operation!.Unsettled++;
            enter.Placeholder = true;
            host.WaitingEnter = enter;
            var ticket = enter.Deadline = new EnterTicket(this, enter);
            AnimationDriver.Schedule(AnimationDriver.WatchdogMs(compiled.LengthMs), () =>
            {
                if (ticket.Root is { } root && ticket.Enter is { } pending) root._scheduler.Post(() => root.EnterDeadline(pending));
            });
            HookHandler(host);
            return;
        }
        StartEnterGenerations(enter, starts, compiled);
    }

    private void StartEnterGenerations(PendingEnter enter, List<(AnimChannel Channel, ChannelValue From, ChannelValue To)> starts, CompiledCurve compiled)
    {
        var host = enter.Host.Anim!;
        var tweens = new List<Tween>(starts.Count);
        // Manifest first (F3): every entry is registered before any channel starts.
        foreach (var (channel, startValue, to) in starts)
        {
            var state = host.GetOrCreate(channel);
            // Diagnostics (not for merge): REACTOR_DIAG enter-scale-2000, a scale-only long enter (PR #37 verification P1's mutant).
            var curve = channel == AnimChannel.Scale && (Environment.GetEnvironmentVariable("REACTOR_DIAG") ?? "").Contains("enter-scale-2000", StringComparison.Ordinal)
                ? CurveFunctions.Compile(Microsoft.UI.Reactor.Animation.Curve.Linear(2000)) : compiled;
            var tween = new Tween(host, state, channel, state.Generation, _animationEpoch, TweenOwner.Enter, curve, startValue, to, true, channel == AnimChannel.Translation);
            Register(enter.Operation, tween);
            tweens.Add(tween);
        }
        ReleaseEnterPlaceholder(enter);
        foreach (var tween in tweens) StartTween(tween);
        if (enter.Operation is { } operation) Seal(operation);
    }

    /// <summary>L1: the handler hasn't come by the deadline; the waiters stop waiting, and a late enter plays on its own.</summary>
    private void EnterDeadline(PendingEnter enter)
    {
        if (!enter.Placeholder) return;
        ReleaseEnterPlaceholder(enter);
        enter.Operation = null;
    }

    /// <summary>A waiting enter started or was abandoned: its operation no longer waits for it (G5).</summary>
    private void ReleaseEnterPlaceholder(PendingEnter enter)
    {
        if (enter.Deadline is { } ticket)
        {
            (ticket.Root, ticket.Enter) = (null, null);
            enter.Deadline = null;
        }
        if (!enter.Placeholder || enter.Operation is not { } operation) return;
        enter.Placeholder = false;
        operation.Unsettled--;
        TryComplete(operation);
    }

    private void WriteRest(Node node, AnimChannel channel, ChannelValue rest)
    {
        if (node.Native is DirectView direct) direct.ClearPresented(channel);
        else if (node.Native is { } native) _echo.WriteSuppressed(native, (channel, rest), static (target, s) => AnimationDriver.Write(target, s.channel, s.rest, 0));
    }

    private void HookHandler(HostAnimation host)
    {
        if (host.HandlerHooked || host.Node.Native is not { } native) return;
        host.HandlerHooked = true;
        void OnHandler()
        {
            // A MAUI callback (R-1): the start is queued, and runs once the stack has unwound.
            if (host.WaitingEnter is not { } enter || host.Node.Unmounted || !AnimationDriver.HasHandler(native)) return;
            host.WaitingEnter = null;
            // A rebind before the queued start runs gives the host another item: the enter belonged to the previous one.
            var epoch = _animationEpoch;
            Enqueue(() =>
            {
                if (host.Node.Unmounted || host.Node.Exiting || _animationEpoch != epoch)
                {
                    ReleaseEnterPlaceholder(enter);
                    return;
                }
                var starts = new List<(AnimChannel, ChannelValue, ChannelValue)>();
                CollectTransition(enter.Enter, isEnter: true, ModifiersOf(host.Node.Applied), starts);
                StartEnterGenerations(enter, starts, CurveFunctions.Compile(enter.Curve));
            });
            PostDrain();
        }
        switch (native)
        {
            case VisualElement element: element.HandlerChanged += (_, _) => OnHandler(); break;
            case DirectView direct: direct.HandlerChanged += OnHandler; break;
        }
    }

    /// <summary>The channels a transition side moves (WinUI's semantics on MAUI's single values): from and to.</summary>
    private static void CollectTransition(RTransition transition, bool isEnter, ViewModifiers? rest, List<(AnimChannel, ChannelValue, ChannelValue)> into)
    {
        switch (transition)
        {
            case FadeTransition:
            {
                var opacity = Effective(rest, AnimChannel.Opacity);
                Add(AnimChannel.Opacity, isEnter ? new ChannelValue(0) : opacity, isEnter ? opacity : new ChannelValue(0));
                break;
            }
            case SlideTransition slide:
            {
                var at = Effective(rest, AnimChannel.Translation);
                var (dx, dy) = slide.Edge switch
                {
                    Edge.Left => (-40.0, 0.0),
                    Edge.Top => (0.0, -40.0),
                    Edge.Right => (40.0, 0.0),
                    _ => (0.0, 40.0),
                };
                var off = new ChannelValue(at.X + dx, at.Y + dy);
                Add(AnimChannel.Translation, isEnter ? off : at, isEnter ? at : off);
                break;
            }
            case ScaleTransition scale:
            {
                var at = Effective(rest, AnimChannel.Scale);
                var scaled = new ChannelValue(at.X * scale.From);
                Add(AnimChannel.Scale, isEnter ? scaled : at, isEnter ? at : scaled);
                break;
            }
            case CombinedTransition combined:
                CollectTransition(combined.First, isEnter, rest, into);
                CollectTransition(combined.Second, isEnter, rest, into);
                break;
            case AsymmetricTransition asymmetric:
                if ((isEnter ? asymmetric.EnterTransition : asymmetric.ExitTransition) is { } inner) CollectTransition(inner, isEnter, rest, into);
                break;
            case DirectionalTransition directional:
                if ((isEnter ? directional.EnterTransition : directional.ExitTransition) is { } side) CollectTransition(side, isEnter, rest, into);
                break;
        }

        void Add(AnimChannel channel, ChannelValue start, ChannelValue to)
        {
            // Combined sides on one channel: the later wins, as on WinUI's visual.
            into.RemoveAll(e => e.Item1 == channel);
            into.Add((channel, start, to));
        }
    }

    // ── Exits (§3.4.5) ───────────────────────────────────────────────────────

    /// <summary>
    /// E1: whether <paramref name="node"/>, removed from <paramref name="parent"/>, exits: inside a commit that isn't a
    /// rebind, under a host that keeps a list, with at least one top-most host whose element has an exit side.
    /// </summary>
    private (Node ParentHost, List<Node> Hosts, List<Node> ExitRoots)? ExitCandidate(Node parent, Node node)
    {
        if (_animDepth == 0 || _anim is { Rebind: true } || node.Exiting || node.Unmounted) return null;
        var parentHost = parent.Kind == NodeKind.Host ? parent : NearestHost(node);
        if (parentHost is null || parentHost.Unmounted || parentHost.Handler is not { KeepsList: true }) return null;
        // Most removals have no exit side anywhere: they allocate nothing.
        if (!AnyExitSide(node)) return null;
        var hosts = new List<Node>();
        CollectHosts(node, hosts);
        List<Node>? exitRoots = null;
        foreach (var host in hosts)
            if (host.Native is not null && ExitSide(host) is not null) (exitRoots ??= []).Add(host);
        return exitRoots is null ? null : (parentHost, hosts, exitRoots);
    }

    private static RTransition? ExitSide(Node host) =>
        (host.Applied ?? host.Element) is ViewElement { Modifiers.ElementTransition: { } transition } ? transition.GetExitTransition() : null;

    private static bool AnyExitSide(Node node)
    {
        if (node.Exiting) return false;
        if (node.Kind == NodeKind.Host) return !node.Detached && !node.MovedAway && node.Native is not null && ExitSide(node) is not null;
        foreach (var child in node.Children)
            if (AnyExitSide(child)) return true;
        return false;
    }

    private static void CollectHosts(Node node, List<Node> hosts)
    {
        // C3: a host already exiting belongs to its own ghost (E10): it finishes there, or with its ancestor (E6).
        if (node.Exiting) return;
        if (node.Kind == NodeKind.Host)
        {
            // Spec 907 OW5: a native another node mounts now isn't this exit's to animate.
            if (!node.Detached && !node.MovedAway) hosts.Add(node);
            return;
        }
        foreach (var child in node.Children) CollectHosts(child, hosts);
    }

    /// <summary>
    /// E2: the removed node enters Exiting. It stays in its parent's node children; its exit roots stay in the native list
    /// and its plain roots are detached now (into the ledger, E12); it takes no reconciliation and no input (E9); its
    /// exit generations start from the presentation (S1, E3); its cleanups wait for finalization (E5).
    /// </summary>
    private void BeginExit(Node node, (Node ParentHost, List<Node> Hosts, List<Node> ExitRoots) candidate)
    {
        var ctx = CommitContext!;
        var ghost = new ExitGhost(node, candidate.ParentHost);
        (node.Anim ??= new HostAnimation(node)).Ghost = ghost;
        _ghosts.Add(ghost);
        MarkExiting(node);
        foreach (var host in candidate.Hosts)
        {
            if (candidate.ExitRoots.Contains(host)) continue;
            host.Detached = true;
            ghost.Ledger.Add(new DetachedNative(host));
        }
        var operation = NewOperation(OperationKind.Exit, ctx);
        operation.Ghost = ghost;
        ghost.Operation = operation;
        var tweens = new List<Tween>();
        foreach (var root in candidate.ExitRoots)
        {
            var exitRoot = new ExitRoot(root);
            ghost.Roots.Add(exitRoot);
            Isolate(root);
            var transition = ((ViewElement)(root.Applied ?? root.Element)).Modifiers!.ElementTransition!;
            var curve = CurveFunctions.Compile(ctx.Ambient ?? transition.Curve ?? DefaultTransitionCurve);
            var moves = new List<(AnimChannel Channel, ChannelValue From, ChannelValue To)>();
            CollectTransition(transition.GetExitTransition()!, isEnter: false, ModifiersOf(root.Applied ?? root.Element), moves);
            var host = root.Anim ??= new HostAnimation(root);
            // Manifest first (F3).
            foreach (var (channel, _, to) in moves)
            {
                var state = host.GetOrCreate(channel);
                if (state.Current is { Settled: false } running && running.IsCurrent)
                {
                    // S1: an enter (or any generation) is superseded; the exit runs from where it is.
                    running.Aborting = SettleReason.Superseded;
                }
                var shown = AnimationDriver.Presented(root.Native!, channel);
                var tween = new Tween(host, state, channel, state.Generation + 1, _animationEpoch, TweenOwner.Exit,
                    curve.Immediate ? CompiledCurve.ImmediateCurve : curve, shown, to, true, channel == AnimChannel.Translation);
                state.Generation = tween.Id;
                Register(operation, tween);
                tween.ExitRoot = exitRoot;
                exitRoot.Pending++;
                tweens.Add(tween);
            }
        }
        foreach (var tween in tweens)
        {
            var native = tween.Host.Node.Native!;
            if (native is VisualElement element) AbortHandle(element, tween.Channel);
            else if (tween.Host.Get(tween.Channel)?.Current?.Animatable is { } previous) AbortHandle(previous, tween.Channel);
            if (tween.Curve.Immediate)
            {
                tween.State.Current = tween;
                WriteGuarded(tween, tween.To);
                Settle(tween, SettleReason.Completed);
                continue;
            }
            if (native is DirectView direct) direct.SetPresented(tween.Channel, tween.From.X, tween.From.Y, tween.Id, remap: false);
            StartTween(tween);
        }
        // A root whose exit moves nothing (every channel already at its target) is detached at once.
        foreach (var root in ghost.Roots)
            if (root.Pending == 0) DetachExitRoot(root, ghost);
        Seal(operation);
    }

    private static void MarkExiting(Node node)
    {
        node.Exiting = true;
        node.Dirty = false;
        foreach (var child in node.Children) MarkExiting(child);
    }

    /// <summary>
    /// E9: no input, no assistive technology and no focus for the ghost: transparency with the cascade (a direct root writes
    /// it to its direct descendants and its bridge, C8), MAUI's ExcludedWithChildren, the platform's hiding, focus cleared.
    /// </summary>
    private void Isolate(Node root)
    {
        var native = root.Native!;
        var views = new List<IView>();
        CollectViews(root, views);
        if (GhostPlatform.FocusInside(native)) GhostPlatform.ClearFocus(native, views);
        // Context menus retired, tooltips cleared, the order left (spec 906 §7.4.7; KO4's ghost stays neutralized).
        Maui.Handlers.Desktop.Isolate(views);
        foreach (var view in views)
        {
            switch (view)
            {
                case DirectView direct:
                    direct.ForceInputTransparent();
                    // Every bridge in the ghost: a Controls layout under a nested direct view coerces through its own.
                    direct.Bridge?.WriteOwn(direct.OwnEnabled, true);
                    break;
                case VisualElement element when ReferenceEquals(view, native) || element is not Layout:
                    element.InputTransparent = true;
                    break;
            }
        }
        if (native is VisualElement controls) AutomationProperties.SetExcludedWithChildren(controls, true);
        // Exiting owns the ghost's direction and inclusion (spec 905 §4.4.1 FD11, §4.4.2 AX7).
        FlowRepair.Freeze(native);
        if (native is IView exiting) Inclusion.MarkExiting(exiting);
        GhostPlatform.HideFromAccessibility(native);
        GhostPlatform.Observer?.Invoke("isolate", native);
    }

    private static void CollectViews(Node node, List<IView> views)
    {
        if (node.Kind == NodeKind.Host && node.Native is IView view) views.Add(view);
        foreach (var child in node.Children) CollectViews(child, views);
    }

    /// <summary>E4: an exit root whose generations settled leaves the native list (its presentation kept until now, F4).</summary>
    private void DetachExitRoot(ExitRoot root, ExitGhost? ghost)
    {
        if (root.DetachQueued || ghost is null) return;
        root.DetachQueued = true;
        Enqueue(() =>
        {
            if (ghost.Phase != ExitPhase.Exiting || root.Host.Unmounted) return;
            root.Host.Detached = true;
            ghost.Ledger.Add(new DetachedNative(root.Host));
            // One native sync per parent host per drain (E4).
            if (ghost.ParentHost is { } parentHost) _detachSyncs.Add(parentHost);
        });
    }

    private readonly HashSet<Node> _detachSyncs = [];

    private void SyncDetached()
    {
        if (_detachSyncs.Count == 0) return;
        var hosts = _detachSyncs.ToArray();
        _detachSyncs.Clear();
        foreach (var parentHost in hosts)
        {
            if (parentHost.Unmounted) continue;
            try
            {
                SyncHost(parentHost);
            }
            catch (Exception ex)
            {
                ReportAnimationError(parentHost, ex);
            }
        }
    }

    /// <summary>
    /// E5: finalization, exactly once: abort every generation, leave the parent's node children, note the natives still
    /// attached, unmount (cleanups, refs, handlers), synchronize the parent's natives, release, then release the ledger.
    /// <paramref name="fromAncestor"/>: the parent's own unmount reached the ghost (E6), so only steps 1, 4 and the ledger run.
    /// </summary>
    private void FinalizeGhost(ExitGhost ghost, bool fromAncestor)
    {
        if (ghost.Phase != ExitPhase.Exiting) return;
        ghost.Phase = ExitPhase.Finalizing;
        var errors = new List<Exception>();
        try
        {
            TeardownSubtree(ghost.Node);
            if (!fromAncestor)
            {
                EnterTransaction();
                try
                {
                    ghost.Node.Parent?.Children.Remove(ghost.Node);
                    if (!ghost.Node.Unmounted) NoteRemoved(ghost.Node);
                    Unmount(ghost.Node, errors);
                    if (ghost.ParentHost is { Unmounted: false } parentHost)
                    {
                        try { SyncHost(parentHost); }
                        catch (Exception ex) { errors.Add(ex); }
                    }
                    ReleaseRemoved();
                }
                finally
                {
                    ExitTransaction();
                }
            }
        }
        finally
        {
            ReleaseLedger(ghost, errors);
            ghost.Phase = ExitPhase.Done;
            _ghosts.Remove(ghost);
        }
        if (errors.Count > 0)
        {
            var error = errors.Count == 1 ? errors[0] : new AggregateException("Finalizing an exit transition failed.", errors);
            if (ghost.ParentHost is { Unmounted: false } parent) ReportAnimationError(parent, error);
            else if (UnhandledException is { } handler)
            {
                try { handler(error); }
                catch (Exception escaped) { global::System.Diagnostics.Trace.TraceError($"Reactor: reporting it failed: {escaped}"); }
            }
            else global::System.Diagnostics.Trace.TraceError($"Reactor: finalizing an exit transition failed: {error}");
        }
    }

    private static void TeardownSubtree(Node node)
    {
        TeardownTweens(node);
        foreach (var child in node.Children) TeardownSubtree(child);
    }

    /// <summary>E12: each detached native is released exactly once, its override removed and its handler disconnected.</summary>
    private void ReleaseLedger(ExitGhost ghost, List<Exception> errors)
    {
        foreach (var entry in ghost.Ledger)
        {
            if (entry.Released) continue;
            entry.Released = true;
            try
            {
                if (entry.Native is DirectView direct)
                    foreach (var channel in Channels) direct.ClearPresented(channel, remap: false);
                // Spec 907 OW2: a native mounted again since (a move) or owned by the app is not released.
                if (_registry.ReleaseNative is { } release && MountRecords.MayRelease(entry.Native, entry.Host)) release(entry.Native);
            }
            catch (Exception ex)
            {
                errors.Add(ex);
            }
        }
    }

    /// <summary>
    /// Spec 907 OW5: <paramref name="moved"/>'s native moved to another node while <paramref name="moved"/> plays an exit.
    /// The moved view stops animating at once; the exit it belongs to ends once the running pass or drain is over, so its
    /// cleanups run then, and its ledger skips the view (another node owns it, OW2).
    /// </summary>
    private void EndExitOf(Node moved)
    {
        TeardownSubtree(moved);
        ExitGhost? ghost = null;
        for (var node = moved; node is not null && ghost is null; node = node.Parent)
            if (node.Anim?.Ghost is { Phase: ExitPhase.Exiting } found) ghost = found;
        if (ghost is null) return;
        Enqueue(() =>
        {
            if (ghost.Phase == ExitPhase.Exiting) FinalizeGhost(ghost, fromAncestor: false);
        });
    }

    /// <summary>E6: an unmount that reaches an exiting node finalizes it (its natives go with the ancestor's).</summary>
    private static void FinalizeFromAncestor(Node node)
    {
        if (node.Anim?.Ghost is { Phase: ExitPhase.Exiting } ghost) node.Root.FinalizeGhost(ghost, fromAncestor: true);
    }

    // ── Rebind (§3.4.6) ──────────────────────────────────────────────────────

    /// <summary>
    /// Before the rebind commit: the epoch moves on; every generation in the tree is cancelled, the app's on Controls views
    /// too; pending enters are dropped; ghosts are finalized; the retained hosts are noted for force-establishing (F2).
    /// </summary>
    private void BeginRebind(CommitAnimations ctx)
    {
        _animationEpoch++;
        foreach (var ghost in _ghosts.ToArray()) FinalizeGhost(ghost, fromAncestor: false);
        var retained = ctx.Retained = [];
        if (_root is not null) Walk(_root);

        void Walk(Node node)
        {
            if (node.Unmounted) return;
            if (node.Kind == NodeKind.Host)
            {
                // The channels something was animating (Reactor or the app): written at once whatever they show (F2).
                var live = 0;
                if (node.Anim is { } host)
                {
                    if (host.WaitingEnter is { } waiting) ReleaseEnterPlaceholder(waiting);
                    host.WaitingEnter = null;
                    foreach (var tween in host.Running().ToArray())
                    {
                        live |= 1 << (int)tween.Channel;
                        tween.Aborting = SettleReason.Cancelled;
                        Settle(tween, SettleReason.Cancelled);
                        if (tween.Animatable is { } animatable && node.Native is DirectView) AbortHandle(animatable, tween.Channel, owner: node);
                    }
                }
                // Animations the app started through a ref leave no Reactor trace, so a channel's handle is aborted wherever
                // one can run: the channel is declared, or its property holds a local value (MAUI's tweens write their start
                // synchronously). The manager's ticker can't tell: on Android it can stop with animations still listed (C4).
                if (node.Native is VisualElement element)
                {
                    var declared = ModifiersOf(node.Applied ?? node.Element);
                    foreach (var channel in Channels)
                        if (MayRunAppAnimation(element, declared, channel) && AbortHandle(element, channel, owner: node)) live |= 1 << (int)channel;
                }
                retained.Add((node, live));
            }
            foreach (var child in node.Children) Walk(child);
        }
    }

    private static bool MayRunAppAnimation(VisualElement element, ViewModifiers? declared, AnimChannel channel) => channel switch
    {
        AnimChannel.Opacity => declared?.Opacity is not null || element.IsSet(VisualElement.OpacityProperty),
        AnimChannel.Translation => declared?.TranslationX is not null || declared?.TranslationY is not null
            || element.IsSet(VisualElement.TranslationXProperty) || element.IsSet(VisualElement.TranslationYProperty),
        AnimChannel.Scale => declared?.Scale is not null || element.IsSet(VisualElement.ScaleProperty),
        _ => declared?.Rotation is not null || element.IsSet(VisualElement.RotationProperty),
    };

    /// <summary>
    /// F2: every retained host shows B's four channels after a rebind. A channel something was animating (<paramref name="live"/>:
    /// a Reactor generation or an app animation under its handle, aborted just before) is written whatever it shows; any
    /// other is written only if its value drifted from B's — an app write through a ref, an animation that completed
    /// before the rebind, a direct view's leftover presentation. A channel already at B's value isn't written again.
    /// </summary>
    private static void ForceEstablish(Node host, int live)
    {
        var applied = ModifiersOf(host.Applied ?? host.Element);
        switch (host.Native)
        {
            case VisualElement element:
                Establish(element, VisualElement.OpacityProperty, applied?.Opacity, live, AnimChannel.Opacity);
                Establish(element, VisualElement.TranslationXProperty, applied?.TranslationX, live, AnimChannel.Translation);
                Establish(element, VisualElement.TranslationYProperty, applied?.TranslationY, live, AnimChannel.Translation);
                Establish(element, VisualElement.ScaleProperty, applied?.Scale, live, AnimChannel.Scale);
                Establish(element, VisualElement.RotationProperty, applied?.Rotation, live, AnimChannel.Rotation);
                break;
            case DirectView direct:
                // A direct view's channels drift only through Reactor's own presentation: a leftover override is removed.
                foreach (var channel in Channels)
                    if (direct.ClearPresented(channel)) Established?.Invoke(direct, channel.ToString());
                break;
        }

        static void Establish(VisualElement element, BindableProperty property, double? value, int live, AnimChannel channel)
        {
            var animated = (live & (1 << (int)channel)) != 0;
            if (value is { } v)
            {
                // Declared: written when animated or when the property holds another value.
                if (!animated && element.GetValue(property) is double current && current == v) return;
                Established?.Invoke(element, property.PropertyName);
                element.SetValue(property, v);
            }
            else
            {
                // Undeclared: a local value (the app's, or an animation's) is cleared back to the default or style value.
                if (!animated && !element.IsSet(property)) return;
                Established?.Invoke(element, property.PropertyName);
                element.ClearValue(property);
            }
        }
    }

    /// <summary>Test seam: each channel write a rebind's force-establishing issues (F2), with the view and property.</summary>
    [ThreadStatic] internal static Action<object, string>? Established;

    // ── Hooks the rest of the engine calls ──────────────────────────────────

    /// <summary>The ghosts of this root, finalized at its teardown (E12's backstop).</summary>
    private void FinalizeAllGhosts()
    {
        foreach (var ghost in _ghosts.ToArray()) FinalizeGhost(ghost, fromAncestor: true);
        _ghosts.Clear();
    }

    /// <summary>A commit (or an unmount) took every outstanding capture: a later release of one of them does nothing.</summary>
    private void ConsumeOutstanding()
    {
        if (_outstanding is null) return;
        foreach (var capture in _outstanding) capture.Done = true;
        _outstanding = null;
    }

    /// <summary>Settles captured contributions at once: the root unmounted before committing (B4).</summary>
    private void SettleCaptured()
    {
        List<AnimationContribution>? captured;
        lock (_captureGate)
        {
            captured = _captured;
            _captured = null;
            ConsumeOutstanding();
        }
        if (captured is null) return;
        foreach (var contribution in captured) contribution.SettleNow();
    }
}
