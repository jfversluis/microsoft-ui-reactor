using Microsoft.Maui.Animations;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Animation;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;

namespace Microsoft.UI.Reactor.Maui.Tests.Animation;

[CollectionDefinition(nameof(AnimationState), DisableParallelization = true)]
public sealed class AnimationState;

/// <summary>A ticker the test drives: <see cref="SystemEnabled"/> is settable, and it never fires on its own.</summary>
internal sealed class ManualTicker : ITicker
{
    public bool IsRunning { get; private set; }
    public bool SystemEnabled { get; set; } = true;
    public int MaxFps { get; set; } = 60;
    public Action? Fire { get; set; }
    public void Start() => IsRunning = true;
    public void Stop() => IsRunning = false;
}

/// <summary>
/// Spec 071 §3.7's manual manager: Add and Remove keep a list, and <see cref="Advance"/> ticks each animation as MAUI's
/// <c>AnimationManager.OnFire</c> does, so the production path (AnimationExtensions.Animate → Tweener → TweenerAnimation)
/// runs deterministically.
/// </summary>
internal sealed class ManualAnimationManager : IAnimationManager
{
    private readonly List<Microsoft.Maui.Animations.Animation> _animations = [];
    public ManualTicker Ticker { get; } = new();
    ITicker IAnimationManager.Ticker => Ticker;
    public double SpeedModifier { get; set; } = 1;
    public bool AutoStartTicker { get; set; } = true;
    public int Count => _animations.Count;

    public void Add(Microsoft.Maui.Animations.Animation animation)
    {
        if (!Ticker.SystemEnabled) return;
        if (!_animations.Contains(animation)) _animations.Add(animation);
        if (!Ticker.IsRunning && AutoStartTicker) Ticker.Start();
    }

    public void Remove(Microsoft.Maui.Animations.Animation animation)
    {
        _animations.Remove(animation);
        if (_animations.Count == 0) Ticker.Stop();
    }

    public void Advance(double milliseconds)
    {
        foreach (var animation in _animations.ToArray())
        {
            if (animation.HasFinished)
            {
                _animations.Remove(animation);
                continue;
            }
            animation.Tick(milliseconds);
            if (animation.HasFinished) _animations.Remove(animation);
        }
        if (_animations.Count == 0) Ticker.Stop();
    }
}

/// <summary>The headless animation harness: a host, the manual manager, a manual watchdog clock, and write counters.</summary>
internal sealed class AnimationHarness : IDisposable
{
    public ManualAnimationManager Manager { get; } = new();
    public List<(int DelayMs, Action Work)> Timers { get; } = [];
    public List<string> Reports { get; } = [];
    public TestHost Host { get; }

    /// <summary>Every attempted write, in order: (view, property or channel, value, source), with turn markers.</summary>
    public List<(object View, string Channel, string Source, double Value)> Writes { get; } = [];

    public int Turn { get; private set; }

    public Microsoft.UI.Reactor.Hosting.ElementHandlerRegistry Registry { get; }

    /// <summary>Every native the registry released, in order (§3.4.5 E12's exactly-once count).</summary>
    public List<object> Releases { get; } = [];

    public AnimationHarness(bool direct = false)
    {
        Registry = direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();
        var release = Registry.ReleaseNative;
        Registry.ReleaseNative = native =>
        {
            Releases.Add(native);
            release?.Invoke(native);
        };
        Host = new TestHost(Registry);
        AnimationDriver.ManagerOverride = Manager;
        AnimationDriver.ScheduleOverride = (ms, work) => Timers.Add((ms, work));
        AnimationReports.ResetForTests();
        CurveFunctions.ResetForTests();
        AnimationReports.Observer = (operation, message) => Reports.Add($"{operation}: {message}");
        AnimationDriver.Written = (view, channel, value) => Writes.Add((view, channel.ToString(), "driver", value.X));
        Props.Written = (view, property) => Writes.Add((view, ChannelOf(property.PropertyName), "handler", double.NaN));
        DirectView.Written = (view, property) => Writes.Add((view, ChannelOf(property), "handler", double.NaN));
    }

    private static string ChannelOf(string property) => property switch
    {
        "TranslationX" or "TranslationY" => "Translation",
        _ => property,
    };

    public void Render(Element element) => Host.Render(element);

    /// <summary>Runs posted work (a turn ends when the scheduler drains).</summary>
    public void Drain()
    {
        Host.Scheduler.Drain();
        Turn++;
    }

    /// <summary>One MAUI tick of <paramref name="ms"/>, then the posted work.</summary>
    public void Tick(double ms = 16)
    {
        Manager.Advance(ms);
        Drain();
    }

    public void Run(double ms, double step = 16)
    {
        for (var t = 0.0; t < ms - 1e-9; t += step) Tick(Math.Min(step, ms - t));
    }

    /// <summary>Fires every watchdog timer scheduled so far.</summary>
    public void FireTimers()
    {
        var timers = Timers.ToArray();
        Timers.Clear();
        foreach (var (_, work) in timers) work();
        Drain();
    }

    public int WritesTo(object view, string channel, string? source = null) =>
        Writes.Count(w => ReferenceEquals(w.View, view) && w.Channel == channel && (source is null || w.Source == source));

    public T Find<T>(string automationId) where T : class, IView =>
        FindAll().OfType<T>().FirstOrDefault(v => v.AutomationId == automationId)
        ?? throw new Xunit.Sdk.XunitException($"no {typeof(T).Name} '{automationId}'");

    /// <summary>The host node that mounted <paramref name="native"/>.</summary>
    public Microsoft.UI.Reactor.Hosting.Node NodeOf(object native)
    {
        var pending = new Stack<Microsoft.UI.Reactor.Hosting.Node>();
        if (Host.Root.RootNodeForTests is { } root) pending.Push(root);
        while (pending.TryPop(out var node))
        {
            if (ReferenceEquals(node.Native, native)) return node;
            foreach (var child in node.Children) pending.Push(child);
        }
        throw new Xunit.Sdk.XunitException("no node mounted that view");
    }

    /// <summary>The channel's current generation on the view, if any.</summary>
    public Tween? Current(object native, AnimChannel channel) => NodeOf(native).Anim?.Get(channel)?.Current;

    public List<(object Target, AnimChannel Channel)> Aborts { get; } = [];

    public void CountAborts() => AnimationDriver.Aborted = (target, channel) => Aborts.Add((target, channel));

    /// <summary>
    /// An app's <c>FadeToAsync</c> on the harness's manager (headless views have no handler for MAUI to find one through):
    /// the same machinery, under the same handle, with the same task semantics.
    /// </summary>
    public Task<bool> AppFade(IAnimatable view, double to, uint length, string handle = "FadeToAsync")
    {
        var element = (VisualElement)view;
        var from = element.Opacity;
        var completion = new TaskCompletionSource<bool>();
        view.Animate<double>(handle, t => t, v => element.Opacity = from + (to - from) * v, 16, length, Easing.Linear,
            (_, cancelled) => completion.TrySetResult(cancelled), null, Manager);
        return completion.Task;
    }

    /// <summary>An app animation under <paramref name="handle"/> with an arbitrary callback, on the harness's manager.</summary>
    public void AppAnimate(IAnimatable animatable, string handle, Action<double> callback, uint length, Action<double, bool>? finished = null) =>
        animatable.Animate<double>(handle, t => t, callback, 16, length, Easing.Linear, finished, null, Manager);

    public IEnumerable<IView> FindAll()
    {
        var pending = new Stack<IVisualTreeElement>();
        if (Host.RootView is IVisualTreeElement root) pending.Push(root);
        while (pending.TryPop(out var node))
        {
            if (ReactorVisualTree.Resolve(node) is IView view) yield return view;
            foreach (var child in node.GetVisualChildren()) pending.Push(child);
        }
    }

    public void Dispose()
    {
        AnimationDriver.ManagerOverride = null;
        AnimationDriver.ScheduleOverride = null;
        AnimationDriver.Written = null;
        AnimationDriver.Aborted = null;
        AnimationReports.Observer = null;
        Props.Written = null;
        DirectView.Written = null;
        GhostPlatform.Observer = null;
        GhostPlatform.FocusOverride = null;
    }
}
