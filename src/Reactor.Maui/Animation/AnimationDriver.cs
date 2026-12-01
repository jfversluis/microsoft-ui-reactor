using Microsoft.Maui.Animations;
using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui.Animation;

/// <summary>
/// The seams between the animation engine and MAUI (spec 071 §3.4.1): which animation manager a view gets, the clock the
/// watchdog uses, whether a MAUI callback is on the stack (R-1), and reading and writing a channel on either registry.
/// </summary>
internal static class AnimationDriver
{
    /// <summary>MAUI's handle names, so declared changes and the app's own calls share one handle per channel (D2).</summary>
    public static string Handle(AnimChannel channel) => channel switch
    {
        AnimChannel.Opacity => "FadeToAsync",
        AnimChannel.Translation => "TranslateToAsync",
        AnimChannel.Scale => "ScaleToAsync",
        _ => "RotateToAsync",
    };

    /// <summary>MAUI's animation rate: C1 measured that 1 ms costs 1.5× FadeToAsync per tick on a 120 Hz panel (§3.8 premise 1).</summary>
    public const uint Rate = 16;

    /// <summary>The watchdog's grace past a generation's length (R-3): max(length, 500 ms).</summary>
    public static int WatchdogMs(uint lengthMs) => (int)Math.Min(int.MaxValue, lengthMs + Math.Max(lengthMs, 500u));

    [ThreadStatic] private static int t_callbackDepth;

    /// <summary>Whether a Reactor callback MAUI invoked is on this thread's stack (R-1): starts, aborts and drains wait.</summary>
    public static bool InCallback => t_callbackDepth > 0;

    public static void EnterCallback() => t_callbackDepth++;

    public static void ExitCallback() => t_callbackDepth--;

    // Per thread, so headless tests running in parallel don't share them.
    [ThreadStatic] private static IAnimationManager? t_managerOverride;
    [ThreadStatic] private static Action<int, Action>? t_scheduleOverride;

    /// <summary>Tests replace the manager every view gets (the headless harness's manual manager).</summary>
    internal static IAnimationManager? ManagerOverride { get => t_managerOverride; set => t_managerOverride = value; }

    /// <summary>Tests replace the watchdog's timer: <c>(delayMs, work)</c>; the default runs it after a <see cref="Task.Delay(int)"/>.</summary>
    internal static Action<int, Action>? ScheduleOverride { get => t_scheduleOverride; set => t_scheduleOverride = value; }

    /// <summary>The manager of the view's window (MAUI's window scope, C6), or null while it has no handler.</summary>
    public static IAnimationManager? ManagerFor(object native)
    {
        if (ManagerOverride is { } manager) return manager;
        return (native as IView)?.Handler?.MauiContext?.Services.GetService(typeof(IAnimationManager)) as IAnimationManager;
    }

    /// <summary>Whether the view has a handler: a change of a view without one is written at once (S3).</summary>
    public static bool HasHandler(object native) => ManagerOverride is not null || (native as IView)?.Handler is not null;

    public static void Schedule(int delayMs, Action work)
    {
        if (ScheduleOverride is { } schedule)
        {
            schedule(delayMs, work);
            return;
        }
        _ = Task.Delay(delayMs).ContinueWith(_ => work(), TaskScheduler.Default);
    }

    /// <summary>The value MAUI shows for the channel now: a Controls view's property, a direct view's presentation.</summary>
    public static ChannelValue Presented(object native, AnimChannel channel) => native switch
    {
        IView view => channel switch
        {
            AnimChannel.Opacity => new(view.Opacity),
            AnimChannel.Translation => new(view.TranslationX, view.TranslationY),
            AnimChannel.Scale => new(view.Scale),
            _ => new(view.Rotation),
        },
        _ => default,
    };

    [ThreadStatic] private static Action<object, AnimChannel, ChannelValue>? t_written;

    /// <summary>Called for each write the driver issues (attempted writes, §3.1); for tests.</summary>
    internal static Action<object, AnimChannel, ChannelValue>? Written { get => t_written; set => t_written = value; }

    /// <summary>Writes a tween's value: a Controls view's property, a direct view's override for the generation.</summary>
    public static void Write(object native, AnimChannel channel, ChannelValue value, long generation)
    {
        t_written?.Invoke(native, channel, value);
        switch (native)
        {
            case VisualElement element:
                switch (channel)
                {
                    case AnimChannel.Opacity: element.Opacity = value.X; break;
                    case AnimChannel.Translation:
                        element.TranslationX = value.X;
                        element.TranslationY = value.Y;
                        break;
                    case AnimChannel.Scale: element.Scale = value.X; break;
                    default: element.Rotation = value.X; break;
                }
                break;
            case DirectView direct:
                direct.SetPresented(channel, value.X, value.Y, generation);
                break;
        }
    }

    [ThreadStatic] private static Action<object, AnimChannel>? t_aborted;

    /// <summary>Called for each abort Reactor issues (S9's count); for tests.</summary>
    internal static Action<object, AnimChannel>? Aborted { get => t_aborted; set => t_aborted = value; }

    /// <summary>Aborts whatever runs under the channel's handle on the animatable; MAUI writes nothing (C5).</summary>
    /// <summary>Aborts whatever runs under the channel's handle; whether something was running.</summary>
    public static bool Abort(Microsoft.Maui.Controls.IAnimatable animatable, AnimChannel channel)
    {
        t_aborted?.Invoke(animatable, channel);
        return animatable.AbortAnimation(Handle(channel));
    }
}
