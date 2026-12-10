using System.Diagnostics;
using System.Reflection;
using Microsoft.Maui.Animations;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Direct;

namespace Reactor.Maui.DeviceTests;

/// <summary>The four animation channels of spec 905 §3.4.1 rule D1 (translation is read on its X axis).</summary>
public enum AnimChannel { Opacity, TranslationX, Scale, Rotation }

/// <summary>One display frame as the sampler saw it (spec 905 §3.1's frame sampler).</summary>
public readonly record struct AnimFrame(int Index, double TimestampMs, double WallMs, long Seq, double[] Values);

/// <summary>One write by a driver: the ticker sequence it ran in, its linear time and the value written.</summary>
public readonly record struct AnimTick(long Seq, double WallMs, double T, double Value);

/// <summary>Shared clock for every animation instrument, so their timelines line up.</summary>
public static class AnimClock
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    public static double Ms => Clock.Elapsed.TotalMilliseconds;
}

/// <summary>Platform readback of the channels: the presented (presentation layer) and the model value.</summary>
public static class AnimPlatform
{
    public static object? Native(IView view) => view.Handler is IViewHandler h ? h.ContainerView ?? h.PlatformView : null;

    /// <summary>
    /// The channel's value as the platform holds it: on Apple platforms the presentation layer when
    /// <paramref name="presented"/>, else the model layer; on Android the view property (one value). Translation in
    /// device-independent units.
    /// </summary>
    public static double Read(IView view, AnimChannel channel, bool presented = true)
    {
#if IOS || MACCATALYST
        if (Native(view) is not UIKit.UIView native) return double.NaN;
        var layer = native.Layer;
        var l = presented ? layer.PresentationLayer ?? layer : layer;
        if (channel == AnimChannel.Opacity) return l.Opacity;
        var t = l.Transform;
        return channel switch
        {
            AnimChannel.TranslationX => (double)t.M41,
            AnimChannel.Scale => Math.Sqrt((double)t.M11 * (double)t.M11 + (double)t.M12 * (double)t.M12),
            _ => Math.Atan2((double)t.M12, (double)t.M11) * 180 / Math.PI,
        };
#elif ANDROID
        if (Native(view) is not Android.Views.View native) return double.NaN;
        var density = native.Context?.Resources?.DisplayMetrics?.Density ?? 1;
        return channel switch
        {
            AnimChannel.Opacity => native.Alpha,
            AnimChannel.TranslationX => native.TranslationX / density,
            AnimChannel.Scale => native.ScaleX,
            _ => native.Rotation,
        };
#elif WINDOWS
        // MAUI's Windows transforms are a RenderTransform about the anchor (RenderTransformOrigin) and the opacity
        // property (TransformationExtensions): the transform maps the origin to the translation and the x unit to the
        // scaled, rotated axis. One value: Tweener writes the property each tick (no presentation layer).
        if (Native(view) is not Microsoft.UI.Xaml.UIElement native) return double.NaN;
        if (channel == AnimChannel.Opacity) return native.Opacity;
        if (native.RenderTransform is not { } transform)
            return channel switch { AnimChannel.Scale => 1, _ => 0 };
        var p0 = transform.TransformPoint(new global::Windows.Foundation.Point(0, 0));
        var p1 = transform.TransformPoint(new global::Windows.Foundation.Point(1, 0));
        return channel switch
        {
            AnimChannel.TranslationX => p0.X,
            AnimChannel.Scale => Math.Sqrt((p1.X - p0.X) * (p1.X - p0.X) + (p1.Y - p0.Y) * (p1.Y - p0.Y)),
            _ => Math.Atan2(p1.Y - p0.Y, p1.X - p0.X) * 180 / Math.PI,
        };
#else
        return double.NaN;
#endif
    }

    /// <summary>The tolerance C3's oracles use: 1/255 alpha, one device pixel, a pixel of a 120-unit view, half a degree.</summary>
    public static double Tolerance(IView view, AnimChannel channel) => channel switch
    {
        AnimChannel.Opacity => 1.0 / 255 + 1e-4,
        AnimChannel.TranslationX => 1.0 / Density(view) + 1e-3,
        AnimChannel.Scale => 1.0 / 120 + 1e-4,
        _ => 0.5,
    };

    public static double Density(IView view)
    {
#if ANDROID
        return (Native(view) as Android.Views.View)?.Context?.Resources?.DisplayMetrics?.Density ?? 1;
#elif IOS || MACCATALYST
        return (double)((Native(view) as UIKit.UIView)?.Window?.Screen?.Scale ?? SceneScreen()?.Scale ?? 1);
#elif WINDOWS
        return (Native(view) as Microsoft.UI.Xaml.UIElement)?.XamlRoot?.RasterizationScale ?? 1;
#else
        return 1;
#endif
    }

    /// <summary>The animation manager a view's handler context provides (MAUI's window scope).</summary>
    public static IAnimationManager? Manager(IView view) =>
        view.Handler?.MauiContext?.Services.GetService(typeof(IAnimationManager)) as IAnimationManager;

    public static IAnimationManager? Manager(Window window) =>
        window.Handler?.MauiContext?.Services.GetService(typeof(IAnimationManager)) as IAnimationManager;

    /// <summary>MAUI's own resolution for an animatable (<c>ViewExtensions.GetAnimationManager</c>, internal).</summary>
    public static IAnimationManager? MauiResolution(IAnimatable animatable, out string? error)
    {
        error = null;
        try
        {
            var method = typeof(Microsoft.Maui.Controls.ViewExtensions).GetMethod("GetAnimationManager", BindingFlags.NonPublic | BindingFlags.Static);
            return method?.Invoke(null, [animatable]) as IAnimationManager;
        }
        catch (TargetInvocationException ex)
        {
            error = $"{ex.InnerException?.GetType().Name}: {ex.InnerException?.Message}";
            return null;
        }
    }

    public static string Id(object? o) => o is null ? "null" : $"{o.GetType().Name}#{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o) % 10000:0000}";

#if IOS || MACCATALYST
    /// <summary>The first window scene's screen: UIScreen.MainScreen is obsolete from iOS 26 (CA1422).</summary>
    public static UIKit.UIScreen? SceneScreen() =>
        UIKit.UIApplication.SharedApplication.ConnectedScenes.ToArray().OfType<UIKit.UIWindowScene>().FirstOrDefault()?.Screen;

#endif
    public static string Display()
    {
#if IOS || MACCATALYST
        if (SceneScreen() is not { } screen) return "no window scene";
        return $"UIScreen.MaximumFramesPerSecond {screen.MaximumFramesPerSecond}, scale {screen.Scale}, native bounds {screen.NativeBounds.Width}x{screen.NativeBounds.Height}";
#elif ANDROID
        var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
        var display = (OperatingSystem.IsAndroidVersionAtLeast(30) ? activity?.Display : null) ?? activity?.WindowManager?.DefaultDisplay;
        var modes = display?.GetSupportedModes()?.Select(m => $"{m.PhysicalWidth}x{m.PhysicalHeight}@{m.RefreshRate:0.#}") ?? [];
        var enabled = OperatingSystem.IsAndroidVersionAtLeast(26) ? Android.Animation.ValueAnimator.AreAnimatorsEnabled().ToString() : "n/a (API < 26)";
        return $"Display refresh {display?.RefreshRate:0.##} Hz, supported modes [{string.Join(", ", modes)}], animator_duration_scale {Android.Provider.Settings.Global.GetFloat(activity?.ContentResolver, Android.Provider.Settings.Global.AnimatorDurationScale, 1f)}, ValueAnimator.AreAnimatorsEnabled {enabled}";
#else
        return "n/a";
#endif
    }
}

/// <summary>
/// Wraps MAUI's ticker callback (spec 905 §3.1's ticker probe and tick timer): counts fires, gives each a sequence
/// number, times it, measures its allocations, and catches what escapes it (so C14 can record it without crashing).
/// </summary>
public sealed class TickerProbe : IDisposable
{
    private readonly ITicker _ticker;
    private readonly Action? _original;
    public long Seq;
    public long Fires;
    public double FireMicros;
    public long FireBytes;
    public readonly List<Exception> Escaped = [];
    public readonly List<double> FireWall = [];
    public Action? Before;
    public Action? After;
    public bool KeepWall = true;

    public TickerProbe(IAnimationManager manager)
    {
        Manager = manager;
        _ticker = manager.Ticker;
        _original = _ticker.Fire;
        _ticker.Fire = OnFire;
    }

    public IAnimationManager Manager { get; }
    public ITicker Ticker => _ticker;

    private void OnFire()
    {
        Seq++;
        Fires++;
        if (KeepWall) FireWall.Add(AnimClock.Ms);
        Before?.Invoke();
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        try
        {
            _original?.Invoke();
        }
        catch (Exception ex)
        {
            Escaped.Add(ex);
        }
        FireMicros += Stopwatch.GetElapsedTime(start).TotalMicroseconds;
        FireBytes += GC.GetAllocatedBytesForCurrentThread() - bytes;
        After?.Invoke();
    }

    public void Reset()
    {
        Fires = 0;
        FireMicros = 0;
        FireBytes = 0;
        FireWall.Clear();
    }

    public void Dispose() => _ticker.Fire = _original;
}

/// <summary>
/// Samples every display frame (CADisplayLink on Apple platforms; Choreographer for frames and the pre-draw pass for
/// values on Android, since Android draws the model value of the frame's traversal).
/// </summary>
public sealed class AnimSampler : IDisposable
{
    private readonly Func<double[]> _read;
    private readonly Func<long> _seq;
    public readonly List<AnimFrame> Frames = [];
    public readonly List<double> FrameTimes = [];
    private bool _stopped;
    public bool Recording = true;

#if IOS || MACCATALYST
    private readonly CoreAnimation.CADisplayLink _link;

    public AnimSampler(Func<double[]> read, Func<long> seq, float? preferredFps = null)
    {
        _read = read;
        _seq = seq;
        _link = CoreAnimation.CADisplayLink.Create(Tick);
        if (preferredFps is { } fps && (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15)))
            _link.PreferredFrameRateRange = CoreAnimation.CAFrameRateRange.Create(Math.Min(fps, 60), fps, fps);
        _link.AddToRunLoop(Foundation.NSRunLoop.Main, Foundation.NSRunLoopMode.Common);
    }

    private void Tick()
    {
        if (_stopped) return;
        var ts = _link.Timestamp * 1000;
        FrameTimes.Add(ts);
        if (Recording) Frames.Add(new AnimFrame(FrameTimes.Count, ts, AnimClock.Ms, _seq(), _read()));
    }

    public void Dispose()
    {
        _stopped = true;
        _link.Invalidate();
    }
#elif ANDROID
    private readonly FrameCallback _callback;
    private readonly PreDraw? _preDraw;
    private readonly Android.Views.ViewTreeObserver? _observer;

    public AnimSampler(Func<double[]> read, Func<long> seq, float? preferredFps = null)
    {
        _read = read;
        _seq = seq;
        _callback = new FrameCallback(this);
        Android.Views.Choreographer.Instance!.PostFrameCallback(_callback);
        var decor = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window?.DecorView;
        _observer = decor?.ViewTreeObserver;
        if (_observer is not null)
        {
            _preDraw = new PreDraw(this);
            _observer.AddOnPreDrawListener(_preDraw);
        }
    }

    private sealed class FrameCallback(AnimSampler owner) : Java.Lang.Object, Android.Views.Choreographer.IFrameCallback
    {
        public void DoFrame(long frameTimeNanos)
        {
            if (owner._stopped) return;
            owner.FrameTimes.Add(frameTimeNanos / 1e6);
            Android.Views.Choreographer.Instance!.PostFrameCallback(this);
        }
    }

    private sealed class PreDraw(AnimSampler owner) : Java.Lang.Object, Android.Views.ViewTreeObserver.IOnPreDrawListener
    {
        public bool OnPreDraw()
        {
            if (!owner._stopped && owner.Recording)
                owner.Frames.Add(new AnimFrame(owner.FrameTimes.Count, owner.FrameTimes.Count > 0 ? owner.FrameTimes[^1] : 0, AnimClock.Ms, owner._seq(), owner._read()));
            return true;
        }
    }

    public void Dispose()
    {
        _stopped = true;
        try
        {
            if (_preDraw is not null && _observer is { IsAlive: true }) _observer.RemoveOnPreDrawListener(_preDraw);
        }
        catch (Exception)
        {
        }
    }
#elif WINDOWS
    // Spec 908 (4g): XAML's per-frame event, with the frame's own rendering time.
    private readonly EventHandler<object> _rendering;

    public AnimSampler(Func<double[]> read, Func<long> seq, float? preferredFps = null)
    {
        _read = read;
        _seq = seq;
        _rendering = (_, e) =>
        {
            if (_stopped) return;
            var ts = e is Microsoft.UI.Xaml.Media.RenderingEventArgs r ? r.RenderingTime.TotalMilliseconds : AnimClock.Ms;
            FrameTimes.Add(ts);
            if (Recording) Frames.Add(new AnimFrame(FrameTimes.Count, ts, AnimClock.Ms, _seq(), _read()));
        };
        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += _rendering;
    }

    public void Dispose()
    {
        _stopped = true;
        Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= _rendering;
    }
#else
    public AnimSampler(Func<double[]> read, Func<long> seq, float? preferredFps = null)
    {
        _read = read;
        _seq = seq;
        _ = _stopped;
    }

    public void Dispose() => _stopped = true;
#endif

    /// <summary>The median interval between display frames, in ms.</summary>
    public double MedianInterval(int skip = 0)
    {
        var intervals = new List<double>();
        for (var i = skip + 1; i < FrameTimes.Count; i++) intervals.Add(FrameTimes[i] - FrameTimes[i - 1]);
        if (intervals.Count == 0) return double.NaN;
        intervals.Sort();
        return intervals[intervals.Count / 2];
    }

    public (int Count, double Max) LongFrames(double nominal)
    {
        var count = 0;
        var max = 0.0;
        for (var i = 1; i < FrameTimes.Count; i++)
        {
            var d = FrameTimes[i] - FrameTimes[i - 1];
            if (d > 1.5 * nominal) count++;
            max = Math.Max(max, d);
        }
        return (count, max);
    }
}

/// <summary>An animatable that isn't a view: the token a driver animates a direct view under (spec 905 §3.4.1 D2).</summary>
public sealed class AnimToken : IAnimatable
{
    public void BatchBegin() { }
    public void BatchCommit() { }
}

/// <summary>
/// The prototype driver of spec 905 §3.1: MAUI's Tweener with a linear easing, a guarded callback that evaluates its
/// own curve and writes the channel, counting its attempted writes.
/// </summary>
public sealed class ProtoDriver
{
    public int Attempted;
    public readonly List<AnimTick> Ticks = [];
    public readonly List<string> Events = [];
    public Func<long> Seq = () => 0;
    public Exception? CaughtInCallback;
    public bool Guarded = true;
    public bool KeepTicks = true;

    public static string Handle(AnimChannel channel) => channel switch
    {
        AnimChannel.Opacity => "FadeToAsync",
        AnimChannel.TranslationX => "TranslateToAsync",
        AnimChannel.Scale => "ScaleToAsync",
        _ => "RotateToAsync",
    };

    private static readonly Dictionary<AnimChannel, PropertyInfo> DirectProperties = new()
    {
        [AnimChannel.Opacity] = typeof(DirectView).GetProperty(nameof(DirectView.Opacity))!,
        [AnimChannel.TranslationX] = typeof(DirectView).GetProperty(nameof(DirectView.TranslationX))!,
        [AnimChannel.Scale] = typeof(DirectView).GetProperty(nameof(DirectView.Scale))!,
        [AnimChannel.Rotation] = typeof(DirectView).GetProperty(nameof(DirectView.Rotation))!,
    };

    public static BindableProperty Property(AnimChannel channel) => channel switch
    {
        AnimChannel.Opacity => VisualElement.OpacityProperty,
        AnimChannel.TranslationX => VisualElement.TranslationXProperty,
        AnimChannel.Scale => VisualElement.ScaleProperty,
        _ => VisualElement.RotationProperty,
    };

    public static double Declared(IView view, AnimChannel channel) => channel switch
    {
        AnimChannel.Opacity => view.Opacity,
        AnimChannel.TranslationX => view.TranslationX,
        AnimChannel.Scale => view.Scale,
        _ => view.Rotation,
    };

    /// <summary>Writes a channel the way 4d-2's driver would: a bindable property on Controls, the field and a remap on direct views.</summary>
    public void Write(IView view, AnimChannel channel, double value)
    {
        Attempted++;
        WriteRaw(view, channel, value);
    }

    public static void WriteRaw(IView view, AnimChannel channel, double value)
    {
        switch (view)
        {
            case VisualElement element:
                element.SetValue(Property(channel), value);
                break;
            case DirectView direct:
                DirectProperties[channel].SetValue(direct, value);
                direct.Handler?.UpdateValue(channel.ToString());
                break;
        }
    }

    /// <summary>Starts a tween of <paramref name="channel"/> from <paramref name="from"/> to <paramref name="to"/> under MAUI's handle.</summary>
    public IAnimatable Start(IView view, AnimChannel channel, double from, double to, uint length, uint rate = 16,
        Func<double, double>? curve = null, Action<double, bool>? finished = null, IAnimationManager? manager = null,
        IAnimatable? token = null, string? handle = null)
    {
        var animatable = view as IAnimatable ?? token ?? new AnimToken();
        manager ??= AnimPlatform.Manager(view);
        curve ??= static t => t;
        animatable.Animate<double>(handle ?? Handle(channel), static t => t, t =>
        {
            if (!Guarded)
            {
                Step(t);
                return;
            }
            try
            {
                Step(t);
            }
            catch (Exception ex)
            {
                CaughtInCallback ??= ex;
                Events.Add($"caught in callback: {ex.GetType().Name}");
            }
        }, rate, length, Easing.Linear, (t, cancelled) =>
        {
            Events.Add($"finished({t:0.###}, cancelled {cancelled}) at seq {Seq()}");
            finished?.Invoke(t, cancelled);
        }, null, manager);
        return animatable;

        void Step(double t)
        {
            var value = from + (to - from) * curve(t);
            Write(view, channel, value);
            if (KeepTicks) Ticks.Add(new AnimTick(Seq(), AnimClock.Ms, t, value));
        }
    }
}

/// <summary>A process-wide hook on the channel mappers of every view (spec 905 §3.1's mapper-invocation counter).</summary>
public static class AnimMappers
{
    private static bool s_hooked;
    public static Action<IView, string>? Mapped;
    public static readonly string[] Keys = [nameof(IView.Opacity), nameof(IView.TranslationX), nameof(IView.TranslationY), nameof(IView.Scale), nameof(IView.Rotation)];

    public static void Hook()
    {
        if (s_hooked) return;
        s_hooked = true;
        // Controls replaces ViewHandler.ViewMapper with its own after the stock mappers chained the original, and the
        // direct label's mapper caches what it resolved, so each concrete mapper is hooked, the direct one first (as
        // LookCharacterization's HookLookMappers does).
        foreach (var mapper in new IPropertyMapper[] { DirectLabelHandler.DirectMapper, LabelHandler.Mapper, ButtonHandler.Mapper, LayoutHandler.Mapper })
            foreach (var key in Keys)
                switch (mapper)
                {
                    case IPropertyMapper<ILabel, ILabelHandler> m: m.AppendToMapping(key, (_, view) => Mapped?.Invoke(view, key)); break;
                    case IPropertyMapper<IButton, IButtonHandler> m: m.AppendToMapping(key, (_, view) => Mapped?.Invoke(view, key)); break;
                    case IPropertyMapper<Microsoft.Maui.ILayout, ILayoutHandler> m: m.AppendToMapping(key, (_, view) => Mapped?.Invoke(view, key)); break;
                }
    }
}

/// <summary>A spring's step response r(t) for x'' + 2ζω₀x' + ω₀²x = ω₀² (spec 905 §3.4.9), for the device runs.</summary>
public static class AnimSpring
{
    public static double Response(double zeta, double period, double t)
    {
        var w0 = 2 * Math.PI / period;
        if (Math.Abs(zeta - 1) <= 1e-6) return 1 - (1 + w0 * t) * Math.Exp(-w0 * t);
        if (zeta < 1)
        {
            var wd = w0 * Math.Sqrt(1 - zeta * zeta);
            return 1 - Math.Exp(-zeta * w0 * t) * (Math.Cos(wd * t) + zeta * w0 / wd * Math.Sin(wd * t));
        }
        var s = Math.Sqrt(zeta * zeta - 1);
        var p1 = -w0 * (zeta - s);
        var p2 = -w0 * (zeta + s);
        return 1 + (p2 * Math.Exp(p1 * t) - p1 * Math.Exp(p2 * t)) / (p1 - p2);
    }
}
