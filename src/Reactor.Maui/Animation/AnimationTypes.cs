using Microsoft.Maui.Animations;
using Microsoft.UI.Reactor.Animation;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui.Animation;

/// <summary>The four channels (spec 905 §3.4.1 rule D1); translation is the pair (X, Y).</summary>
internal enum AnimChannel { Opacity, Translation, Scale, Rotation }

/// <summary>Who owns a channel's running generation (§3.4.2).</summary>
internal enum TweenOwner { Implicit, Enter, Exit }

internal enum TweenPhase { Idle, Starting, Running, Held }

/// <summary>Why a generation settled; each generation settles exactly once (§3.4.2's table).</summary>
internal enum SettleReason { None, Completed, ReducedMotion, Superseded, Cancelled, AppTookOver, Teardown, Failed, Watchdog }

/// <summary>A channel's value: X (opacity, scale and rotation use X only) and Y (translation).</summary>
internal readonly record struct ChannelValue(double X, double Y = 0)
{
    public bool Near(ChannelValue other) => Math.Abs(X - other.X) < 1e-9 && Math.Abs(Y - other.Y) < 1e-9;
}

/// <summary>
/// One generation of one channel (§3.4.2): a tween MAUI's Tweener drives, with the reason it settled. Every MAUI
/// callback closure captures it; one whose generation or binding epoch is no longer current is stale and writes nothing.
/// </summary>
internal sealed class Tween
{
    public Tween(HostAnimation host, ChannelState state, AnimChannel channel, long id, long epoch, TweenOwner owner,
        CompiledCurve curve, ChannelValue from, ChannelValue to, bool moveX, bool moveY)
    {
        Host = host;
        State = state;
        Channel = channel;
        Id = id;
        Epoch = epoch;
        Owner = owner;
        Curve = curve;
        From = from;
        To = to;
        MoveX = moveX;
        MoveY = moveY;
    }

    public HostAnimation Host { get; }
    public ChannelState State { get; }
    public AnimChannel Channel { get; }
    public long Id { get; }
    public long Epoch { get; }
    public TweenOwner Owner { get; }
    public CompiledCurve Curve { get; }
    public ChannelValue From { get; }
    public ChannelValue To { get; }

    // Translation's axes (D4): a cleared axis is fixed at its cleared value for the whole generation, never computed.
    public bool MoveX { get; }
    public bool MoveY { get; }

    public AnimationOperation? Operation { get; set; }
    public ExitRoot? ExitRoot { get; set; }
    public bool Settled { get; set; }
    public SettleReason Reason { get; set; }
    public bool FinalRan { get; set; }
    public bool InStart { get; set; }
    public bool SettledDuringStart { get; set; }

    /// <summary>The last value written, so an unchanged tick or the repeated final value isn't written again.</summary>
    public ChannelValue? LastWritten { get; set; }

    /// <summary>Set before Reactor itself aborts this generation, so its <c>finished</c> knows why (§3.4.2).</summary>
    public SettleReason Aborting { get; set; }

    /// <summary>The MAUI animatable it runs under (the Controls view, or the host's token).</summary>
    public IAnimatable? Animatable { get; set; }

    /// <summary>The watchdog's hold on this generation, cleared when it settles (§3.4.3 R-3).</summary>
    public WatchdogTicket? Watchdog { get; set; }

    /// <summary>The manager it runs on; its ticker says whether a finish was reduced motion.</summary>
    public IAnimationManager? Manager { get; set; }

    /// <summary>The value at linear time <paramref name="t"/>; the cleared axis stays where it is.</summary>
    public ChannelValue At(double t)
    {
        var p = Curve.Evaluate(t);
        if (!double.IsFinite(p)) throw new InvalidOperationException($"The curve's progress is {p} at t = {t}.");
        var x = MoveX ? From.X + (To.X - From.X) * p : To.X;
        var y = MoveY ? From.Y + (To.Y - From.Y) * p : To.Y;
        if (Channel == AnimChannel.Opacity) x = Math.Clamp(x, 0, 1);
        return new ChannelValue(x, y);
    }

    public bool IsCurrent => ReferenceEquals(State.Current, this) && Epoch == Host.Node.Root.AnimationEpoch;
}

/// <summary>One view-and-channel's ownership state (§3.4.2), allocated at its first generation.</summary>
internal sealed class ChannelState(AnimChannel channel)
{
    public AnimChannel Channel { get; } = channel;
    public Tween? Current { get; set; }
    public long Generation { get; set; }

    /// <summary>The last generation that called MAUI's Animate: a queued abort requested before it doesn't run (deviation 4).</summary>
    public long StartedGeneration { get; set; }
    /// <summary>The channel's phase, derived from its current generation; for tests.</summary>
    internal TweenPhase Phase => Current switch
    {
        null => TweenPhase.Idle,
        { Settled: false, Animatable: null } => TweenPhase.Starting,
        { Settled: false } => TweenPhase.Running,
        { Reason: SettleReason.AppTookOver } => TweenPhase.Held,
        _ => TweenPhase.Idle,
    };
}

/// <summary>
/// A host's animation state: its channels, its binding epoch, the token a direct view animates under, and its pending
/// enter. Allocated lazily: a host that never animates pays a null read.
/// </summary>
internal sealed class HostAnimation(Node node)
{
    private readonly ChannelState?[] _channels = new ChannelState?[4];

    public Node Node { get; } = node;

    /// <summary>The ghost this node is, while it plays its exit (§3.4.5).</summary>
    public ExitGhost? Ghost { get; set; }

    /// <summary>The animatable a direct view's tweens run under (only Reactor's token can animate a direct view).</summary>
    public AnimToken Token => _token ??= new AnimToken();
    private AnimToken? _token;

    /// <summary>An enter waiting for the view's handler (S4).</summary>
    public PendingEnter? WaitingEnter { get; set; }
    public bool HandlerHooked { get; set; }

    /// <summary>Views a watchdog already reported for (one report per view).</summary>
    public bool WatchdogReported { get; set; }

    public ChannelState? Get(AnimChannel channel) => _channels[(int)channel];

    public ChannelState GetOrCreate(AnimChannel channel) => _channels[(int)channel] ??= new ChannelState(channel);

    public IEnumerable<Tween> Running()
    {
        foreach (var state in _channels)
            if (state?.Current is { Settled: false } tween) yield return tween;
    }
}

/// <summary>The animatable token of a direct view (§3.4.1 D2).</summary>
internal sealed class AnimToken : Microsoft.Maui.Controls.IAnimatable
{
    public void BatchBegin() { }
    public void BatchCommit() { }
}

internal enum OperationKind { Implicit, Enter, Exit }

/// <summary>
/// An enter, an exit or a commit's implicit tweens (§3.4.2, F3): its entries are registered before it is sealed; it
/// completes once sealed and every entry has settled, for whatever reason, exactly once.
/// </summary>
internal sealed class AnimationOperation(OperationKind kind, ReactorRoot root)
{
    public OperationKind Kind { get; } = kind;
    public ReactorRoot Root { get; } = root;
    public List<AnimationContribution> Contributions { get; } = [];

    /// <summary>How many generations its manifest registered (F3's oracle): a count, so it holds no tween (G1).</summary>
    public int Registered { get; set; }
    public int Unsettled { get; set; }
    public bool Sealed { get; set; }
    public bool Completed { get; set; }
    public ExitGhost? Ghost { get; set; }
}

internal enum ExitPhase { Exiting, Finalizing, Done }

/// <summary>
/// A removed node playing its exit (§3.4.5): it stays in its parent's node children, its exit roots in the native list,
/// with no reconciliation and no input, until every exit root's generations have settled; then it is finalized once.
/// </summary>
internal sealed class ExitGhost(Node node, Node? parentHost)
{
    public Node Node { get; } = node;
    public Node? ParentHost { get; } = parentHost;
    public ExitPhase Phase { get; set; }
    public List<ExitRoot> Roots { get; } = [];
    public List<DetachedNative> Ledger { get; } = [];
    public AnimationOperation? Operation { get; set; }
}

/// <summary>A native root of a ghost that plays an exit side; detached once its generations have settled (E4).</summary>
internal sealed class ExitRoot(Node host)
{
    public Node Host { get; } = host;
    public int Pending { get; set; }
    public bool DetachQueued { get; set; }
}

/// <summary>A native a ghost took out of the native tree but hasn't released (E12, F1); released exactly once.</summary>
internal sealed class DetachedNative(Node host)
{
    public Node Host { get; } = host;
    public object Native { get; } = host.Native!;
    public bool Released { get; set; }
}

/// <summary>An enter planned at mount (S4), started once the natives are synchronized (or the handler connects).</summary>
internal sealed class PendingEnter(Node host, Microsoft.UI.Reactor.Animation.Transition enter, Curve curve)
{
    public Node Host { get; } = host;
    public Microsoft.UI.Reactor.Animation.Transition Enter { get; } = enter;
    public Curve Curve { get; } = curve;
    public AnimationOperation? Operation { get; set; }
    public List<AnimationContribution>? Contributions { get; set; }

    /// <summary>Waiting for the handler, it holds its operation open (G5), until the watchdog's deadline at most (L1).</summary>
    public bool Placeholder { get; set; }

    /// <summary>The placeholder's deadline timer's reach, cleared when the placeholder goes, so the timer holds no view.</summary>
    public EnterTicket? Deadline { get; set; }
}

/// <summary>What a waiting enter's deadline timer reaches (L1): nothing once its placeholder is gone.</summary>
internal sealed class EnterTicket(Microsoft.UI.Reactor.Hosting.ReactorRoot root, PendingEnter enter)
{
    public Microsoft.UI.Reactor.Hosting.ReactorRoot? Root = root;
    public PendingEnter? Enter = enter;
}

/// <summary>What a pending watchdog timer reaches: nothing once its generation settled, so it keeps no view alive.</summary>
internal sealed class WatchdogTicket(Microsoft.UI.Reactor.Hosting.ReactorRoot root, Tween tween)
{
    public Microsoft.UI.Reactor.Hosting.ReactorRoot? Root = root;
    public Tween? Tween = tween;
}
