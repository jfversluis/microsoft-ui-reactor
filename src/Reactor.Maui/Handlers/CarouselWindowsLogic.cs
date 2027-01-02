namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>Spec 908 WCP2: who made a change of MAUI's carousel <c>Position</c> or <c>CurrentItem</c>.</summary>
internal enum MauiWriteOwner
{
    App,
    Maui,
    Reactor,
}

/// <summary>
/// Spec 908 WCP2: MAUI's own writes of the carousel's <c>Position</c> and <c>CurrentItem</c> told apart from Reactor's and
/// the app's by structure. Reactor's carousel handler brackets MAUI's three entry points (its <c>Scrolled</c> handler, the
/// list's and the scroll viewer's <c>SizeChanged</c>, the items source's collection changes) in MAUI's own statements, so
/// nothing can run between an opener and MAUI's code. Each change is a frame from its notification (the first
/// <c>PropertyChanged</c> subscriber) until its mapping closes it (MAUI raises the notification, then the events, then the
/// mapping); nested changes close first.
/// <list type="bullet">
/// <item>MAUI's: inside a bracket, at its top level, the first change of each property.</item>
/// <item>Reactor's: exactly one change per Reactor setter call, the first top-level change of that property whose value is
/// the value set (revision 9, B4); a write MAUI queued behind it and drained before the setter returned is the app's.</item>
/// <item>The first change inside the mapping of a MAUI or Reactor change: the same owner (MAUI's <c>UpdatePosition</c>).</item>
/// <item>The app's: everything else.</item>
/// </list>
/// A <c>CurrentItem</c> mapping (the one that scrolls) is skipped if and only if its change is MAUI's or Reactor's and the
/// property still holds that change's value; the app's always map.
/// </summary>
internal sealed class MauiWriteOwners
{
    internal const string Position = "Position";
    internal const string CurrentItem = "CurrentItem";

    private sealed class Frame(string property, object? value, MauiWriteOwner owner)
    {
        public readonly string Property = property;
        public readonly object? Value = value;
        public readonly MauiWriteOwner Owner = owner;
        public bool Mapping;
        public bool MadeChange;
    }

    private readonly List<Frame> _frames = [];
    private readonly HashSet<string> _bracketSeen = [];
    private int _bracket;
    private string? _ownProperty;
    private object? _ownValue;
    private bool _ownOpen;

    /// <summary>Changes are tracked only while Reactor's handler is connected (each change then has a mapping).</summary>
    public bool Active { get; set; }

    /// <summary>Nothing is neutralized: the default, and what a retired port leaves.</summary>
    internal static readonly Func<bool> Never = static () => false;

    /// <summary>A Reactor projection is under way: MAUI's <c>Scrolled</c> answer is neutralized (WCP2.5).</summary>
    public Func<bool> Neutralizing { get; set; } = Never;

    // Seams for the suite's ownership premise (spec 908 §5.7 gate premise 4).
    internal int MauiSkipped { get; private set; }
    internal int ReactorSkipped { get; private set; }
    internal int MauiMappedChanged { get; private set; }
    internal int AppMapped { get; private set; }
    internal int Neutralized { get; set; }

    // Spec 908 §5.7 gate premise 4: the same counts over every carousel of the process (the Windows suite's last fixture reads
    // them): MAUI-owned CurrentItem mappings that ran, against those skipped (the positive control).
    internal static int SuiteMauiSkipped { get; private set; }
    internal static int SuiteMauiMappedChanged { get; private set; }

    /// <summary>The owner each change was given, in order (tests).</summary>
    internal List<(string Property, object? Value, MauiWriteOwner Owner)>? Trace { get; set; }

    internal bool InBracket => _bracket > 0;

    public void OpenBracket()
    {
        _bracket++;
        _bracketSeen.Clear();
    }

    public void CloseBracket()
    {
        if (_bracket > 0) _bracket--;
    }

    /// <summary>Reactor's own setter call: its first top-level change of <paramref name="property"/> to <paramref name="value"/> is Reactor's.</summary>
    public void OwnSet(string property, object? value, Action set)
    {
        _ownProperty = property;
        _ownValue = value;
        _ownOpen = true;
        try
        {
            set();
        }
        finally
        {
            // Consumed or not (an equal set makes no change), the token closes with the setter.
            _ownOpen = false;
            _ownProperty = null;
            _ownValue = null;
        }
    }

    /// <summary>The property's notification (its first subscriber).</summary>
    public void Changed(string property, object? value)
    {
        if (!Active) return;
        MauiWriteOwner owner;
        if (_frames.Count > 0)
        {
            var top = _frames[^1];
            // Inside the mapping of MAUI's or Reactor's change its own first change (MAUI's UpdatePosition) is theirs; a
            // later one is a write queued behind it. Inside a change's events: the app's.
            owner = top.Mapping && top.Owner != MauiWriteOwner.App && !top.MadeChange ? top.Owner : MauiWriteOwner.App;
            if (top.Mapping) top.MadeChange = true;
        }
        else if (_ownOpen && _ownProperty == property && Equals(_ownValue, value))
        {
            owner = MauiWriteOwner.Reactor;
            _ownOpen = false;
        }
        else if (_bracket > 0 && _bracketSeen.Add(property)) owner = MauiWriteOwner.Maui;
        else owner = MauiWriteOwner.App;
        _frames.Add(new Frame(property, value, owner));
        Trace?.Add((property, value, owner));
    }

    /// <summary>A mapping starts; returns whether it is skipped (only a <c>CurrentItem</c> mapping can be).</summary>
    public bool Begin(string property, object? current)
    {
        if (!Active) return false;
        Frame? frame = null;
        for (var i = _frames.Count - 1; i >= 0; i--)
        {
            if (!_frames[i].Mapping && _frames[i].Property == property)
            {
                frame = _frames[i];
                _frames.RemoveRange(i, _frames.Count - i);
                break;
            }
        }
        // A mapping with no change (MAUI's UpdateValue of the whole view): the app's, never skipped.
        frame ??= new Frame(property, current, MauiWriteOwner.App);
        frame.Mapping = true;
        _frames.Add(frame);
        if (property != CurrentItem) return false;
        if (frame.Owner == MauiWriteOwner.App)
        {
            AppMapped++;
            return false;
        }
        if (!Equals(current, frame.Value))
        {
            MauiMappedChanged++;
            if (frame.Owner == MauiWriteOwner.Maui) SuiteMauiMappedChanged++;
            return false;
        }
        if (frame.Owner == MauiWriteOwner.Maui)
        {
            MauiSkipped++;
            SuiteMauiSkipped++;
        }
        else ReactorSkipped++;
        return true;
    }

    public void End()
    {
        for (var i = _frames.Count - 1; i >= 0; i--)
        {
            if (_frames[i].Mapping)
            {
                _frames.RemoveRange(i, _frames.Count - i);
                return;
            }
        }
    }

    /// <summary>A new connection: nothing of the previous one is open.</summary>
    public void Reset()
    {
        _frames.Clear();
        _bracket = 0;
        _bracketSeen.Clear();
        _ownOpen = false;
    }
}

/// <summary>Spec 908 WCP1, WCP3: the carousel's geometry on Windows (MAUI's list centres item <c>i</c> at <c>i × pitch</c>).</summary>
internal static class CarouselPaging
{
    /// <summary>The candidate nearest the viewport's centre (by the distance of its centre; ties: the first).</summary>
    public static int Nearest(IReadOnlyList<double> distances)
    {
        var best = -1;
        var bestDistance = double.MaxValue;
        for (var i = 0; i < distances.Count; i++)
        {
            if (Math.Abs(distances[i]) < Math.Abs(bestDistance) - 1e-9)
            {
                best = i;
                bestDistance = distances[i];
            }
        }
        return best;
    }

    /// <summary>The item difference from <paramref name="from"/> to <paramref name="to"/>, the shorter way round when looping.</summary>
    public static int Steps(int from, int to, int count, bool loop)
    {
        var delta = to - from;
        if (!loop || count <= 0) return delta;
        delta = ((delta % count) + count) % count;
        if (delta > count / 2) delta -= count;
        return delta;
    }

    /// <summary>
    /// The offset that centres <paramref name="index"/>, measured from the shown item: the current offset, plus the steps ×
    /// pitch, plus the shown item's distance from the centre (never below 0). Not clamped to the scroll viewer's scrollable
    /// width: a virtualizing panel estimates its extent until it realizes the items there (run 48788311009, "shrink below":
    /// 388 against a real 600), and the scroll viewer clamps a target it can't reach itself.
    /// </summary>
    public static double Target(double offset, int shown, double shownDistance, int index, int count, bool loop, double pitch)
    {
        var target = offset + Steps(shown, index, count, loop) * pitch + shownDistance;
        // Looping, the shorter way round can run off the start (a list rebuilt at virtual item 0): the other way, then.
        if (loop && target < -0.5) target += count * pitch;
        return Math.Max(0, target);
    }

    /// <summary>
    /// How close to the centre counts as aligned at <paramref name="offset"/>: 1 DIP, or WinUI's scroll offset resolution where
    /// it is coarser. The scroll viewer keeps its offset in single precision, and MAUI's looping list starts at the middle of
    /// 655,360 virtual items (about 9.8e7 DIPs), where consecutive offsets are 8 DIPs apart: an item there can't be centred
    /// closer than that.
    /// </summary>
    public static double AlignTolerance(double offset)
    {
        var magnitude = Math.Abs(offset);
        if (magnitude < 1 << 24) return 1;
        var ulp = Math.Pow(2, Math.Floor(Math.Log2(magnitude)) - 23);
        return Math.Max(1, ulp + 0.5);
    }

    /// <summary>MAUI's Windows pitch: the viewport less both peeks (the spacing is the container's padding inside it).</summary>
    public static double Pitch(double viewport, double peekLeft, double peekRight) => viewport - peekLeft - peekRight;
}

/// <summary>
/// Spec 908 WCP1: motion of the scroll viewer from its four events. <see cref="Moving"/>: a direct manipulation is open, or the
/// last <c>ViewChanged</c> was intermediate (a lone non-intermediate change is a jump, not motion). <see cref="UserDragging"/>:
/// a manipulation is open and its last <c>ViewChanging</c> wasn't inertial (a finger on the glass, moving or held still).
/// </summary>
internal sealed class ScrollViewerMotion
{
    private bool _manipulating;
    private bool _inertial;
    private bool _intermediate;

    public bool Moving => _manipulating || _intermediate;

    public bool UserDragging => _manipulating && !_inertial;

    public bool Manipulating => _manipulating;

    public void ManipulationStarted()
    {
        _manipulating = true;
        _inertial = false;
    }

    public void ManipulationCompleted()
    {
        _manipulating = false;
        _inertial = false;
    }

    public void ViewChanging(bool isInertial) => _inertial = isInertial;

    public void ViewChanged(bool isIntermediate) => _intermediate = isIntermediate;
}

/// <summary>
/// Spec 908 WCP3: the port's own <c>ChangeView</c> is pending from the call until the offset is within the offset's resolution
/// of its target (<see cref="CarouselPaging.AlignTolerance"/>) and a non-intermediate <c>ViewChanged</c> has arrived, or a
/// manipulation starts, or the bound passes.
/// </summary>
internal sealed class OwnScrollPending(Func<long> ticks, TimeSpan bound)
{
    private double? _target;
    private long _since;
    private bool _finalSeen;

    public double? Target => _target;

    public void Start(double target)
    {
        _target = target;
        _since = ticks();
        _finalSeen = false;
    }

    public void Cancel() => _target = null;

    public void ViewChanged(bool isIntermediate)
    {
        if (_target is not null && !isIntermediate) _finalSeen = true;
    }

    public void ManipulationStarted() => _target = null;

    public bool Pending(double offset)
    {
        if (_target is not { } target) return false;
        // Landed within the offset's resolution (a looping list rests up to half its 8-DIP step off, AB2), or bounded.
        if (global::System.Diagnostics.Stopwatch.GetElapsedTime(_since, ticks()) > bound
            || (_finalSeen && Math.Abs(offset - target) <= CarouselPaging.AlignTolerance(target)))
        {
            _target = null;
            return false;
        }
        return true;
    }
}

/// <summary>What an app's scroll does at a non-intermediate <c>ViewChanged</c> (spec 908 §5.7.1 AB5, AB15).</summary>
internal enum AppScrollFinal
{
    /// <summary>No app scroll is on its way.</summary>
    None,

    /// <summary>It stopped short on its own path (the panel's estimated end): asked again from there.</summary>
    AskAgain,

    /// <summary>It is over: landed, asked as often as it may be, moved elsewhere (not its change), or past its bound.</summary>
    Done,
}

/// <summary>
/// Spec 908 §5.7.1 AB5 and AB15, after PR #35's review (H1): the app's scroll the port serves through the scroll viewer, from
/// its <c>ChangeView</c> until it is over. Only a non-intermediate change on the scroll's own path, short of its target, is
/// its own stop (asked again, twice at most); a change anywhere else is someone else's (a key, the wheel, UI Automation, a
/// projection) and ends it, as do a landing on its item, Reactor's own scroll and the bound. A stop at its target offset
/// with another item there (the panel anchored its content under the offset meanwhile: W75) is asked again too, re-planned
/// from the item shown. A scroll that changes nothing never starts.
/// </summary>
internal sealed class AppScrollTarget(Func<long> ticks, TimeSpan bound)
{
    internal const int MaxAsks = 2;

    private double _start;
    private long _since;
    private int _asks;
    private double? _target;

    /// <summary>The target while the scroll is on its way (and within its bound).</summary>
    public double? Target => Expired() ? null : _target;

    public bool Active => Target is not null;

    public int Asks => _asks;

    /// <summary>The item the scroll is for.</summary>
    public int Index { get; private set; } = -1;

    /// <summary>
    /// Starts the scroll from <paramref name="start"/>; <see langword="false"/>: it would change nothing (no start). With
    /// <paramref name="force"/> it starts anyway (verification round 1, V1: motion is in flight, so a scroll to where the list
    /// is now still changes where it ends).
    /// </summary>
    public bool Start(double start, double target, double tolerance, int index = -1, bool force = false)
    {
        _target = null;
        if (!force && Math.Abs(target - start) <= tolerance) return false;
        _start = start;
        _target = target;
        _since = ticks();
        _asks = 0;
        Index = index;
        return true;
    }

    /// <summary>Asked again from <paramref name="start"/> towards a re-planned <paramref name="target"/>.</summary>
    public void Retarget(double start, double target)
    {
        _start = start;
        _target = target;
    }

    public void Clear() => _target = null;

    /// <summary>
    /// A non-intermediate change at <paramref name="offset"/>; <paramref name="onItem"/>: its item is centred there. Someone
    /// else's input in the same direction (a key, the wheel) ends the scroll when it happens (<see cref="AppScrollDriver.UserInput"/>),
    /// not here: the panel re-estimates its extent while the scroll runs, so where an own stop lands isn't a tell
    /// (verification round 2's gate 49045508679: a stop at 935 for 1200, off the edge, was the scroll's own).
    /// </summary>
    public AppScrollFinal Final(double offset, double tolerance, bool onItem)
    {
        if (Target is not { } target)
        {
            _target = null;
            return AppScrollFinal.None;
        }
        if (onItem)
        {
            _target = null;
            return AppScrollFinal.Done;
        }
        var travel = target - _start;
        var moved = offset - _start;
        var atTarget = Math.Abs(offset - target) <= tolerance;
        // On its own path (short of the target, or past it: the panel re-anchored its content under the scroll, verification
        // round 3's gate 49065932445 landed at 1181.7 for 969.7 with item 3 shown), or not moved at all (an ask the scroll
        // viewer clamped where it already was). A stop against its direction is someone else's.
        var onPath = !atTarget && (Math.Abs(moved) < 0.5 || Math.Sign(moved) == Math.Sign(travel));
        if ((atTarget || onPath) && _asks < MaxAsks)
        {
            _asks++;
            return AppScrollFinal.AskAgain;
        }
        _target = null;
        return AppScrollFinal.Done;
    }

    private bool Expired()
    {
        if (_target is null || global::System.Diagnostics.Stopwatch.GetElapsedTime(_since, ticks()) <= bound) return false;
        _target = null;
        return true;
    }
}

/// <summary>
/// Spec 908 WCP6.3 as built (AB18, verification rounds 2 and 3): the placement watchdog's time bound expires only once the
/// panel has had <see cref="MinFrames"/> frames since the last stall (a gap of more than <see cref="Gap"/> between frames),
/// so a UI-thread stall at the placement's start (or a remount's) doesn't reveal the list before its cells are bound. The
/// time bound's check reads the clock itself: a gap since the last frame is a stall whose frames haven't come yet (the
/// timer can run before the first frame after a stall, Y1). Rendering stopped while the UI thread is free (the timer's own
/// checks run, no frame comes between them: a minimized window) expires after <see cref="StoppedChecks"/> checks.
/// </summary>
internal sealed class WatchdogClock
{
    internal const int MinFrames = 10;
    internal const int StoppedChecks = 10;
    internal static readonly TimeSpan Gap = TimeSpan.FromMilliseconds(100);

    private long _last;
    private int _sinceGap;
    private int _checksSinceFrame;

    public int Frames { get; private set; }

    public void Start(long ticks)
    {
        _last = ticks;
        _sinceGap = 0;
        _checksSinceFrame = 0;
        Frames = 0;
    }

    public void Frame(long ticks)
    {
        _sinceGap = global::System.Diagnostics.Stopwatch.GetElapsedTime(_last, ticks) > Gap ? 0 : _sinceGap + 1;
        _last = ticks;
        _checksSinceFrame = 0;
        Frames++;
    }

    /// <summary>The time bound's check at <paramref name="ticks"/>: it may expire now (else it looks again shortly).</summary>
    public bool MayExpireOnTime(long ticks)
    {
        if (++_checksSinceFrame >= StoppedChecks) return true;
        if (global::System.Diagnostics.Stopwatch.GetElapsedTime(_last, ticks) > Gap) return false;
        return _sinceGap >= MinFrames;
    }
}

/// <summary>
/// Verification round 3, Y3: a non-intermediate <c>ViewChanged</c> being dispatched to MAUI's handler, between an opener
/// subscribed before it and a closer after it. A dispatch a handler threw out of never reaches the closer, so the opener also
/// posts a clear (ahead of normal work) that resets the flag after the dispatch, unless a newer dispatch opened since.
/// </summary>
internal sealed class FinalDispatchFlag(Action<Action> post)
{
    private int _generation;

    public bool Active { get; private set; }

    public void Open(bool isIntermediate)
    {
        Active = !isIntermediate;
        if (!Active) return;
        var generation = ++_generation;
        post(() =>
        {
            if (generation == _generation) Active = false;
        });
    }

    public void Close() => Active = false;
}

/// <summary>The scroll viewer and list as <see cref="AppScrollDriver"/> sees them (the port; a fake in headless tests).</summary>
internal interface IAppScrollSurface
{
    double Offset { get; }

    /// <summary>The panel's estimated scrollable width (its end).</summary>
    double ScrollableWidth { get; }

    /// <summary>The scroll viewer is moving (a manipulation, inertia or an animation it reported).</summary>
    bool Moving { get; }

    /// <summary>Reactor's own projection is on its way (issued, not landed).</summary>
    bool OwnInFlight { get; }

    /// <summary>A non-intermediate change is being dispatched (MAUI's <c>Scrolled</c> answer, and app code inside it, runs there).</summary>
    bool InFinalDispatch { get; }

    /// <summary>The item shown and its centre's distance from the viewport's, if laid out.</summary>
    (int Index, double Distance)? Shown();

    /// <summary>The offset that centres <paramref name="index"/>, measured from the item shown.</summary>
    double? Plan(int index, out string from);

    /// <summary>Reactor's own projection is superseded by the app's command.</summary>
    void CancelOwn();

    /// <summary>WinUI's <c>ChangeView</c>: <see langword="false"/> when the target is the current or imminent view.</summary>
    bool ChangeView(double offset, bool animate);

    /// <summary>The panel measured again and laid out now (it may raise a non-intermediate change inside).</summary>
    void Relayout();

    void NextFrame(Action callback);

    /// <summary>The app's scroll is over: MAUI's <c>Position</c> follows the item shown.</summary>
    void Over();

    double Tolerance(double offset);

    void Log(string what);
}

/// <summary>
/// Spec 908 §5.7.1 AB20 after verification round 1 (V1, V3, V5): an app's scroll request served through the scroll viewer,
/// from its <c>ChangeView</c> until it is over, with every signal deterministic:
/// <list type="bullet">
/// <item>A request that changes nothing ends at once only when nothing is in flight (no projection, no motion, no app scroll,
/// no change issued and not yet final); in flight it is issued (it retargets), and a <c>ChangeView</c> refused there is the
/// imminent view's own target (WinUI's current-or-imminent rule), so the scroll stays on its way to it (V1).</item>
/// <item>A stop short at the panel's edge is asked again, re-planned from the item shown; a final the ask's own layout pass
/// raises is the stop being asked about. An ask that will raise nothing (refused with nothing in flight, or clamped at the
/// panel's edge where the list already is) is looked at again at the next frame; any other ask waits for its change's final
/// (no timer: V3).</item>
/// </list>
/// </summary>
internal sealed class AppScrollDriver(IAppScrollSurface surface, AppScrollTarget target)
{
    /// <summary>
    /// How many frames an ask that raised nothing may be issued again (laid out again and re-planned) before only watched:
    /// it stays the app's until its final, a cancellation or its bound (verification round 3, Y2).
    /// </summary>
    internal const int MaxProbes = 10;

    private int _serial;
    private bool _disposed;
    private bool _inAsk;
    private bool _changeIssued;
    private bool _skipFinal;

    public AppScrollTarget Target => target;

    public bool Active => target.Active;

    public int Index => target.Index;

    /// <summary>A change was issued (by the app's scroll) whose final hasn't arrived.</summary>
    public bool ChangeIssued => _changeIssued;

    /// <summary>The next final is taken as the one being dispatched when the request was made, not its stop.</summary>
    public bool SkipsFinal => _skipFinal;

    /// <summary>
    /// The user's input on the carousel (a navigation key, the wheel) while the app's scroll is on its way: the scroll is
    /// theirs now, and over (verification round 1, V5); its stop is the input's to report. False when no scroll was on its way.
    /// </summary>
    public bool UserInput()
    {
        if (!target.Active) return false;
        surface.Log($"the user's input ends the app's scroll to {target.Index}");
        Clear();
        return true;
    }

    /// <summary>The port retired: nothing the driver scheduled runs again.</summary>
    public void Dispose()
    {
        _disposed = true;
        Clear();
    }

    // The scroll `serial` names is still the driver's own and on its way: a re-entrant call into the surface (a layout pass,
    // a ChangeView) can clear it, replace it with a new request or retire the port (verification round 3, Y2).
    private bool Current(int serial) => !_disposed && serial == _serial && target.Active && _changeIssued;

    /// <summary>The scroll is over (Reactor's own scroll, a manipulation, a re-placement).</summary>
    public void Clear()
    {
        target.Clear();
        _changeIssued = false;
        _skipFinal = false;
        _serial++;
    }

    /// <summary>Serves the app's request for <paramref name="index"/>; <see langword="false"/>: nothing to measure from.</summary>
    public bool Start(int index, bool animate)
    {
        if (surface.Plan(index, out var from) is not { } offset) return false;
        var inFlight = surface.OwnInFlight || surface.Moving || target.Active || _changeIssued;
        var at = surface.Offset;
        var tolerance = surface.Tolerance(at);
        surface.CancelOwn();
        _serial++;
        // Made inside a final's dispatch (an app's write in MAUI's Scrolled answer to it): that final, reaching the port after
        // MAUI's handler, is the motion before this scroll, not its stop (gate 48956348346: it spent both asks).
        _skipFinal = surface.InFinalDispatch;
        if (!inFlight && Math.Abs(offset - at) <= tolerance)
        {
            target.Clear();
            surface.Log($"the app's scroll to {index} changes nothing (at {at:0.#})");
            surface.Over();
            return true;
        }
        target.Start(at, offset, tolerance, index, force: true);
        surface.Log($"the app's scroll to {index} ({(animate ? "animated" : "jump")}) from {from}: offset {at:0.#} -> {offset:0.#}{(inFlight ? " (in flight)" : "")}");
        if (!animate)
        {
            surface.ChangeView(offset, false);
            return true;
        }
        if (!Issue(offset, tolerance))
        {
            target.Clear();
            surface.Log("the app's ChangeView was refused at the current view");
            surface.Over();
        }
        return true;
    }

    // An animated change towards `offset`: false when WinUI refused it as the current view (nothing will be raised).
    // Refused off the current view, the target is the imminent view's (WinUI's current-or-imminent rule): a change already
    // on its way there, whose final will come. Accepted or imminent, the change is probed at the next frame: one the scroll
    // viewer clamped where it is raises nothing (run 48907019860), and one that hasn't started yet raises nothing so far.
    private bool Issue(double offset, double tolerance)
    {
        var serial = _serial;
        var issued = surface.ChangeView(offset, true);
        // Replaced, cleared or retired inside the call: the scroll is someone else's now (verification round 3, Y2).
        if (_disposed || serial != _serial || !target.Active) return true;
        if (!issued && Math.Abs(surface.Offset - offset) <= tolerance) return false;
        if (!issued) surface.Log("the app's ChangeView is the imminent view's: on its way");
        _changeIssued = true;
        Probe(serial, 0, offset, surface.ScrollableWidth);
        return true;
    }

    // While nothing moves and no final came, the panel is laid out again and the scroll re-planned from the item shown, a
    // frame at a time. The change is issued again only when the plan moved past the tolerance or the panel's extent changed
    // (the same ChangeView under the same extent does what the first did: an accepted animation may start later). At its
    // target with nothing moving, it is judged as a stop. After MaxProbes frames it is only watched: still the app's until
    // its final, a cancellation or its bound, which ends it where it stands (verification round 3, Y2).
    private void Probe(int serial, int probes, double issued, double extent) => surface.NextFrame(() =>
    {
        if (_disposed || serial != _serial || !_changeIssued) return;
        if (!target.Active)
        {
            _changeIssued = false;
            _serial++;
            surface.Log($"the app's scroll raised nothing within its bound: over at {surface.Offset:0.#}");
            surface.Over();
            return;
        }
        if (surface.Moving) return;
        if (probes >= MaxProbes)
        {
            if (probes == MaxProbes) surface.Log($"the app's scroll raised nothing in {MaxProbes} frames: watched until its bound");
            Probe(serial, probes + 1, issued, extent);
            return;
        }
        _inAsk = true;
        try
        {
            surface.Relayout();
        }
        finally
        {
            _inAsk = false;
        }
        if (!Current(serial)) return;
        var offset = surface.Plan(target.Index, out _) ?? target.Target ?? surface.Offset;
        if (!Current(serial)) return;
        var at = surface.Offset;
        var tolerance = surface.Tolerance(at);
        if (Math.Abs(at - offset) <= tolerance)
        {
            // At its target with nothing moving: judged as a stop.
            _changeIssued = false;
            OnFinal();
            return;
        }
        if (Math.Abs(offset - issued) > tolerance || surface.ScrollableWidth != extent)
        {
            target.Retarget(at, offset);
            surface.Log($"the app's scroll re-planned at its probe: {issued:0.#} -> {offset:0.#} (extent {extent:0.#} -> {surface.ScrollableWidth:0.#})");
            surface.ChangeView(offset, true);
            if (!Current(serial)) return;
            issued = offset;
            extent = surface.ScrollableWidth;
        }
        Probe(serial, probes + 1, issued, extent);
    });

    /// <summary>A non-intermediate change: <see langword="true"/> when the app's scroll was asked again (still on its way).</summary>
    public bool OnFinal()
    {
        if (_skipFinal)
        {
            _skipFinal = false;
            if (target.Active)
            {
                surface.Log($"the final at {surface.Offset:0.#} was being dispatched when the app's scroll was asked: not its stop");
                return true;
            }
        }
        if (!target.Active)
        {
            _changeIssued = false;
            return false;
        }
        // A final raised inside the ask's own layout pass is the stop being asked about (run 48920792455).
        if (_inAsk) return true;
        _changeIssued = false;
        var serial = ++_serial;
        var at = surface.Offset;
        var tolerance = surface.Tolerance(at);
        var onItem = surface.Shown() is { } shown && shown.Index == target.Index && Math.Abs(shown.Distance) <= tolerance;
        switch (target.Final(at, tolerance, onItem))
        {
            case AppScrollFinal.AskAgain:
                double? replanned;
                string from;
                _inAsk = true;
                try
                {
                    surface.Relayout();
                    replanned = surface.Plan(target.Index, out from);
                }
                finally
                {
                    _inAsk = false;
                }
                // Replaced, cleared or retired inside the layout pass (verification round 3, Y2).
                if (_disposed || serial != _serial || !target.Active) return !_disposed && target.Active;
                if (replanned is not { } offset)
                {
                    target.Clear();
                    surface.Over();
                    return false;
                }
                surface.Log($"the app's scroll stopped at {at:0.#} ({from}), not on item {target.Index}: asked again towards {offset:0.#}");
                target.Retarget(at, offset);
                if (Issue(offset, tolerance)) return true;
                target.Clear();
                surface.Log($"the app's scroll is over at {at:0.#} (the ask is the current view)");
                surface.Over();
                return false;
            case AppScrollFinal.Done:
                surface.Log($"the app's scroll is over at {at:0.#}");
                surface.Over();
                return false;
            default:
                return false;
        }
    }
}

/// <summary>
/// Spec 908 §5.7.1 after PR #35's review (H2): the port's items barriers, one generation each. Only the newest barrier's
/// completion closes the window (its deferred app request runs and its hide is released); an older one's, arriving while a
/// newer barrier is pending, is obsolete for the port as its epoch is for the controller.
/// </summary>
internal sealed class PortBarriers
{
    private int _generation;
    private int _pending;

    public bool Pending => _pending != 0;

    public int Issue()
    {
        _pending = ++_generation;
        return _generation;
    }

    /// <summary>The completion of <paramref name="generation"/>: <see langword="true"/> if it is the newest (the window closes).</summary>
    public bool Complete(int generation)
    {
        if (generation != _pending) return false;
        _pending = 0;
        return true;
    }

    /// <summary>A barrier that couldn't be issued: nothing is pending for it.</summary>
    public void Withdraw(int generation)
    {
        if (generation == _pending) _pending = 0;
    }
}

/// <summary>What the initial placement does at a layout pass (spec 908 WCP6.2–6.3).</summary>
internal enum PlacementStep
{
    /// <summary>The declared item is centred and its cell bound: release the isolation.</summary>
    Reveal,

    /// <summary>Jump to the target.</summary>
    Jump,

    /// <summary>Nothing to do now (a jump on its way, or the right item waits for its content).</summary>
    Wait,
}

/// <summary>
/// Spec 908 WCP6.2–6.4 as built: the initial placement jumps toward the declared item, measured from the container in view
/// nearest the centre (by the list's index for it, never its content, which a recycled container shows stale for a frame),
/// and reveals once that container is the declared item's, centred, and holds its cell bound to the declared item; at most
/// three corrective jumps. A jump whose layout pass hasn't come yet waits. The case an expiry names follows the last step.
/// </summary>
internal sealed class CarouselPlacement(int maxJumps = 3)
{
    /// <summary>How many jumps the panel's estimated end stopped short may be refunded (verification round 3's gates).</summary>
    internal const int MaxRefunds = 6;

    private int _refunds;

    public int Jumps { get; private set; }

    /// <summary>
    /// The last jump stopped at the panel's estimated end, short of its target: the panel's estimate, not a miss of the
    /// placement's (a list loaded again re-estimates for several passes: gates 49065940297, 49072566927). It doesn't count
    /// as a corrective jump, at most <see cref="MaxRefunds"/> times; the watchdog still bounds the placement.
    /// </summary>
    public bool Refund()
    {
        if (_refunds >= MaxRefunds || Jumps == 0) return false;
        _refunds++;
        Jumps--;
        return true;
    }

    /// <summary>The offset change of the last <see cref="PlacementStep.Jump"/>.</summary>
    public double Jump { get; private set; }

    /// <summary>The last step found the declared item centred but its content not bound.</summary>
    public bool LastUnbound { get; private set; }

    /// <param name="centredIndex">The item of the container in view nearest the centre (looping: the list's index modulo the count); -1 for none.</param>
    /// <param name="distance">That container's centre's distance from the viewport's centre.</param>
    /// <param name="bound">It holds its cell, bound to the declared item.</param>
    /// <param name="declared">The declared item (MAUI's <c>Position</c> as it stands).</param>
    /// <param name="count">The published items.</param>
    /// <param name="loop">Whether the list loops (the shorter way round).</param>
    /// <param name="pitch">The distance between item centres.</param>
    /// <param name="tolerance">How close counts as centred (<see cref="CarouselPaging.AlignTolerance"/>).</param>
    /// <param name="jumpPending">A jump was issued and its layout pass hasn't come.</param>
    public PlacementStep Step(int centredIndex, double distance, bool bound, int declared, int count, bool loop, double pitch, double tolerance = 1, bool jumpPending = false)
    {
        LastUnbound = false;
        if (jumpPending || centredIndex < 0 || count <= 0 || pitch <= 0) return PlacementStep.Wait;
        var steps = CarouselPaging.Steps(centredIndex, declared, count, loop);
        if (steps == 0 && Math.Abs(distance) < tolerance)
        {
            if (bound) return PlacementStep.Reveal;
            LastUnbound = true;
            return PlacementStep.Wait;
        }
        if (Jumps >= maxJumps) return PlacementStep.Wait;
        Jumps++;
        Jump = steps * pitch + distance;
        return PlacementStep.Jump;
    }

    /// <summary>The expiry's case for its diagnostic.</summary>
    public string ExpiryCase(bool layoutSeen) =>
        !layoutSeen ? "layout stopped" : LastUnbound ? "never bound" : Jumps >= maxJumps ? "jumps exhausted" : "layout stopped";
}
