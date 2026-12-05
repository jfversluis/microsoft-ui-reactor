using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Animation;

namespace Microsoft.UI.Reactor.Animation;

/// <summary>
/// The ambient animation scope of the MAUI renderer (spec 905 §3.4.8), with WinUI's full name and members. Inside
/// <see cref="WithAnimation"/>, the state changes the action makes animate every channel change of the renders they
/// cause, with the scope's curve (which wins over <c>.Animate</c>'s). <see langword="null"/> means no ambient curve:
/// <c>.Animate</c> still applies.
/// </summary>
public static class AnimationScope
{
    // The scopes flow with the execution context, so a state change made on another thread while the action runs (a
    // Task.Run it waits for) is captured too (§3.4.8 B2's cross-thread registration). A frame is closed when its action
    // returns, and a closed frame is skipped: work the action left running (code after an await, a later timer) sees no
    // scope, as on WinUI, where the scope is [ThreadStatic].
    private static readonly AsyncLocal<ScopeFrame?> s_top = new();

    /// <summary>The innermost scope's curve, or <see langword="null"/>.</summary>
    public static Curve? Current => Top?.Curve;

    /// <summary>Whether a <see cref="WithAnimation"/> or <see cref="WithAnimationAsync"/> scope is open here.</summary>
    public static bool HasScope => Top is not null;

    /// <summary>The innermost open scope; the renderer captures it when a state change marks a node dirty.</summary>
    internal static ScopeFrame? Top => ScopeFrame.Open(s_top.Value);

    /// <summary>Runs <paramref name="action"/> with <paramref name="curve"/> as the ambient curve. Scopes nest; an inner one replaces the curve.</summary>
    public static void WithAnimation(Curve? curve, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var frame = new ScopeFrame(curve, null, s_top.Value);
        s_top.Value = frame;
        try
        {
            action();
        }
        finally
        {
            frame.Closed = true;
            s_top.Value = frame.Outer;
        }
    }

    /// <summary>
    /// Like <see cref="WithAnimation"/>, and returns a task that completes once every tween of the renders this scope
    /// caused has settled, on every root it touched (§3.4.8). It never faults or cancels, and never waits on MAUI's own
    /// animation tasks; continuations run asynchronously. A scope that changes nothing completes when it closes.
    /// </summary>
    public static Task WithAnimationAsync(Curve? curve, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var waiter = new AnimationWaiter();
        var frame = new ScopeFrame(curve, waiter, s_top.Value);
        s_top.Value = frame;
        try
        {
            action();
        }
        finally
        {
            frame.Closed = true;
            s_top.Value = frame.Outer;
            waiter.Close();
        }
        return waiter.Task;
    }
}

/// <summary>One open scope: its curve, its waiter (async scopes), and the scope around it.</summary>
internal sealed class ScopeFrame(Curve? curve, AnimationWaiter? waiter, ScopeFrame? outer)
{
    public Curve? Curve { get; } = curve;
    public AnimationWaiter? Waiter { get; } = waiter;
    public ScopeFrame? Outer { get; } = outer;

    /// <summary>The action returned: a context that flowed out of it no longer sees this scope.</summary>
    public volatile bool Closed;

    /// <summary>The innermost frame of <paramref name="frame"/>'s chain that is still open.</summary>
    public static ScopeFrame? Open(ScopeFrame? frame)
    {
        while (frame is { Closed: true }) frame = frame.Outer;
        return frame;
    }
}

/// <summary>
/// The completion of one <see cref="AnimationScope.WithAnimationAsync"/> (B1–B4): open while its action runs, then
/// closed; one contribution per root it touched, each Captured, then Registered by that root's commit, then Settled once
/// every operation the commit registered has completed. Completes once closed and every contribution has settled.
/// </summary>
internal sealed class AnimationWaiter
{
    private readonly Lock _gate = new();
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _closed;
    private int _unsettled;
    private bool _completed;

    public Task Task => _completion.Task;

    /// <summary>Associates a root, on the capturing thread, before the dirty-state checks (B2).</summary>
    public AnimationContribution Capture(ReactorRoot root)
    {
        lock (_gate)
        {
            var contribution = new AnimationContribution(this, root);
            // A capture after completion (a task the action started, running late) can't hold the waiter back.
            if (_completed) contribution.State = ContributionState.Settled;
            else _unsettled++;
            return contribution;
        }
    }

    public void Close()
    {
        lock (_gate)
        {
            _closed = true;
            TryComplete();
        }
    }

    internal void Settled(AnimationContribution contribution)
    {
        lock (_gate)
        {
            if (contribution.State == ContributionState.Settled) return;
            contribution.State = ContributionState.Settled;
            _unsettled--;
            TryComplete();
        }
    }

    private void TryComplete()
    {
        if (_completed || !_closed || _unsettled > 0) return;
        _completed = true;
        _completion.TrySetResult();
    }

    internal Lock Gate => _gate;
}

internal enum ContributionState { Captured, Registered, Settled }

/// <summary>One root's share of a waiter: the operations its commit registered.</summary>
internal sealed class AnimationContribution(AnimationWaiter waiter, ReactorRoot root)
{
    public AnimationWaiter Waiter { get; } = waiter;
    public ReactorRoot Root { get; } = root;
    public ContributionState State { get; set; }

    /// <summary>The outstanding captures holding it, under the root's capture lock (G4).</summary>
    public int CaptureRefs { get; set; }
    private int _open;

    /// <summary>The commit registered an operation with this contribution.</summary>
    public void Add(AnimationOperation operation)
    {
        lock (Waiter.Gate) _open++;
        operation.Contributions.Add(this);
    }

    /// <summary>The commit ended: every operation it created is registered (and sealed).</summary>
    public void Register()
    {
        bool settle;
        lock (Waiter.Gate)
        {
            if (State != ContributionState.Captured) return;
            State = ContributionState.Registered;
            settle = _open == 0;
        }
        if (settle) Waiter.Settled(this);
    }

    /// <summary>An operation this contribution registered completed, for any reason.</summary>
    public void OperationCompleted()
    {
        bool settle;
        lock (Waiter.Gate)
        {
            _open--;
            settle = _open == 0 && State == ContributionState.Registered;
        }
        if (settle) Waiter.Settled(this);
    }

    /// <summary>Settles at once: the root unmounted, or its commit failed before starting anything.</summary>
    public void SettleNow() => Waiter.Settled(this);
}

/// <summary>One call's capture of the open scopes for a root's next commit (G4): its curve and the contributions it holds.</summary>
internal sealed class ScopeCapture(Curve? curve)
{
    public Curve? Curve { get; } = curve;
    public List<AnimationContribution>? Contributions { get; set; }

    /// <summary>Released, or taken by a commit or an unmount; guarded by the root's capture lock.</summary>
    public bool Done { get; set; }

    /// <summary>Its work runs on the render thread now (V3): the next commit takes it. Guarded by the root's capture lock.</summary>
    public bool Ready { get; set; }
}
