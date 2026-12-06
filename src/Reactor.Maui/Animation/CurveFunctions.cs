using System.Collections.Concurrent;
using Microsoft.UI.Reactor.Animation;
using Microsoft.UI.Reactor.Core.Diagnostics;

namespace Microsoft.UI.Reactor.Maui.Animation;

/// <summary>
/// A curve turned into a time function for MAUI's Tweener (spec 905 §3.4.9): its length in whole milliseconds, and its
/// progress at a linear time t ∈ [0, 1]. <see cref="Immediate"/> means the curve failed validation: no tween, the target
/// is written at once.
/// </summary>
internal sealed class CompiledCurve
{
    private readonly Func<double, double>? _value;

    private CompiledCurve(uint lengthMs, Func<double, double>? value, double residual, bool immediate)
    {
        LengthMs = lengthMs;
        _value = value;
        Residual = residual;
        Immediate = immediate;
    }

    public static readonly CompiledCurve ImmediateCurve = new(1, null, 0, immediate: true);

    public static CompiledCurve Of(uint lengthMs, Func<double, double> value, double residual = 0) => new(lengthMs, value, residual, immediate: false);

    /// <summary>The length MAUI's Tweener is given, in [1, cap].</summary>
    public uint LengthMs { get; }

    public bool Immediate { get; }

    /// <summary>|1 − r| at the length, for a spring (§3.4.9's residual); 0 otherwise.</summary>
    public double Residual { get; }

    /// <summary>The curve's progress at linear time <paramref name="t"/>: 0 at the start, exactly 1 at the end (springs overshoot between).</summary>
    public double Evaluate(double t) => t >= 1 || _value is null ? 1 : _value(t);
}

/// <summary>Validates curves and turns them into time functions; pure, so headless tests check them against references.</summary>
internal static class CurveFunctions
{
    /// <summary>The cap on an ease or linear curve's duration (§3.4.9).</summary>
    public const uint EaseCapMs = 10_000;

    /// <summary>The cap on every spring's duration (F6).</summary>
    public const uint SpringCapMs = 3_000;

    /// <summary>A spring has settled when its envelope stays under this share of the distance.</summary>
    public const double SettleFraction = 0.001;

    /// <summary>A spring's residual above this share of the distance is reported.</summary>
    public const double ReportedResidual = 0.005;

    /// <summary>The critical band: |ζ − 1| within it uses the critically damped form (no cancellation near 1).</summary>
    public const double CriticalBand = 1e-6;

    private static readonly ConcurrentDictionary<Curve, CompiledCurve> Cache = new();

    /// <summary>The curve's time function, or <see cref="CompiledCurve.ImmediateCurve"/> when it fails validation (one report per curve value).</summary>
    public static CompiledCurve Compile(Curve curve)
    {
        if (Cache.TryGetValue(curve, out var cached)) return cached;
        var compiled = CompileCore(curve);
        // Bounded: curves are usually a handful of literals; a program that builds a new one per render stays small.
        if (Cache.Count < 1024) Cache.TryAdd(curve, compiled);
        return compiled;
    }

    private static CompiledCurve CompileCore(Curve curve)
    {
        switch (curve)
        {
            case LinearCurve linear:
                return Timed(curve, linear.Duration.TotalSeconds, static t => t);
            case EaseCurve ease:
            {
                double x1 = ease.Easing.X1, y1 = ease.Easing.Y1, x2 = ease.Easing.X2, y2 = ease.Easing.Y2;
                if (!double.IsFinite(x1) || !double.IsFinite(y1) || !double.IsFinite(x2) || !double.IsFinite(y2))
                    return Invalid(curve, "an Easing with a non-finite control point");
                if (x1 is < 0 or > 1 || x2 is < 0 or > 1)
                {
                    Report(curve, "Clamp", $"{curve}: Easing control points X1 = {x1} and X2 = {x2} are clamped to [0, 1], so the curve's time is monotonic.");
                    x1 = Math.Clamp(x1, 0, 1);
                    x2 = Math.Clamp(x2, 0, 1);
                }
                var bezier = new Bezier(x1, y1, x2, y2);
                return Timed(curve, ease.Duration.TotalSeconds, bezier.Value);
            }
            case MauiEaseCurve maui:
            {
                var easing = maui.Easing ?? Microsoft.Maui.Easing.Linear;
                return Timed(curve, maui.Duration.TotalSeconds, t =>
                {
                    var value = easing.Ease(t);
                    // A non-finite output fails the generation (§3.4.7).
                    return double.IsFinite(value) ? value : throw new InvalidOperationException($"The easing of {curve} returned {value} at t = {t}.");
                });
            }
            case SpringCurve spring:
                return CompileSpring(spring);
            default:
                return Invalid(curve, $"an unknown curve type ({curve.GetType().Name})");
        }
    }

    private static CompiledCurve Timed(Curve curve, double seconds, Func<double, double> value)
    {
        if (!double.IsFinite(seconds) || seconds <= 0) return Invalid(curve, $"a duration of {seconds * 1000} ms (it must be finite and greater than 0)");
        if (seconds * 1000 > EaseCapMs) Report(curve, "Cap", $"{curve}: a duration of {seconds * 1000:0} ms is capped at {EaseCapMs} ms.");
        return CompiledCurve.Of(LengthMs(seconds, EaseCapMs), value);
    }

    /// <summary>MAUI's length for a duration (§3.4.9): ceiling to whole milliseconds, in [1, cap], computed in double.</summary>
    public static uint LengthMs(double seconds, uint capMs)
    {
        if (double.IsNaN(seconds)) return capMs;
        var ms = Math.Ceiling(seconds * 1000);
        if (double.IsNaN(ms)) return capMs;
        return (uint)Math.Clamp(ms, 1, capMs);
    }

    private static CompiledCurve CompileSpring(SpringCurve spring)
    {
        double zeta = spring.DampingRatio, period = spring.Period;
        if (!double.IsFinite(zeta) || zeta < 0) return Invalid(spring, $"a damping ratio of {zeta} (it must be finite and at least 0)");
        if (!double.IsFinite(period) || period <= 0) return Invalid(spring, $"a period of {period} s (it must be finite and greater than 0)");
        var lengthMs = LengthMs(SpringSettleSeconds(zeta, period), SpringCapMs);
        var end = lengthMs / 1000.0;
        var residual = Math.Abs(1 - SpringResponse(zeta, period, end));
        if (!double.IsFinite(residual)) residual = 1;
        if (residual > ReportedResidual)
            Report(spring, "SpringTail", residual > 0.9
                ? $"{spring} barely moves within its {lengthMs} ms cap: it is effectively a jump to the target at the end (residual {residual:0.###})."
                : $"{spring} is cut off at {lengthMs} ms with {residual:P1} of its distance left; Reactor then writes the exact target.");
        return CompiledCurve.Of(lengthMs, t => SpringResponse(zeta, period, t * end), residual);
    }

    /// <summary>
    /// The step response r(t) of x'' + 2ζω₀x' + ω₀²x = ω₀², ω₀ = 2π / period (§3.4.9): underdamped, critical within
    /// <see cref="CriticalBand"/>, overdamped in the form that keeps the slow pole's term exact. Not normalized.
    /// </summary>
    public static double SpringResponse(double zeta, double period, double t)
    {
        if (t <= 0) return 0;
        var w0 = 2 * Math.PI / period;
        if (Math.Abs(zeta - 1) <= CriticalBand)
            return 1 - (1 + w0 * t) * Math.Exp(-w0 * t);
        if (zeta < 1)
        {
            var wd = w0 * Math.Sqrt((1 - zeta) * (1 + zeta));
            return 1 - Math.Exp(-zeta * w0 * t) * (Math.Cos(wd * t) + zeta * w0 / wd * Math.Sin(wd * t));
        }
        var (slow, fast) = Poles(zeta, w0);
        // r = 1 − (fast·e^(−slow·t) − slow·e^(−fast·t)) / (fast − slow)
        return 1 - (fast * Math.Exp(-slow * t) - slow * Math.Exp(-fast * t)) / (fast - slow);
    }

    // Overdamped poles −slow and −fast: ζ ± s with s = √(ζ² − 1) written as ζ√(1 − 1/ζ²) (no overflow for a huge ζ), and
    // the slow one as ω₀ / (ζ + s), which is exact where ζ − s would cancel.
    private static (double Slow, double Fast) Poles(double zeta, double w0)
    {
        var inverse = 1 / zeta;
        var s = zeta * Math.Sqrt((1 - inverse) * (1 + inverse));
        return (w0 / (zeta + s), w0 * (zeta + s));
    }

    /// <summary>
    /// The time after which |1 − r| stays under <see cref="SettleFraction"/>, from its envelope (oscillation bound included);
    /// <see cref="double.PositiveInfinity"/> when it never settles in a finite double.
    /// </summary>
    public static double SpringSettleSeconds(double zeta, double period)
    {
        var w0 = 2 * Math.PI / period;
        if (!double.IsFinite(w0) || w0 <= 0 || zeta == 0) return double.PositiveInfinity;
        double seconds;
        if (Math.Abs(zeta - 1) <= CriticalBand)
        {
            // (1 + u)e^(−u) = ε for u = ω₀t: Newton on ln(1 + u) − u − ln ε from above the root.
            var u = -Math.Log(SettleFraction) * 2;
            for (var i = 0; i < 60; i++)
            {
                var f = Math.Log(1 + u) - u - Math.Log(SettleFraction);
                var next = u - f / (1 / (1 + u) - 1);
                if (Math.Abs(next - u) < 1e-12) { u = next; break; }
                u = next;
            }
            seconds = u / w0;
        }
        else if (zeta < 1)
        {
            // Envelope e^(−ζω₀t)/√(1 − ζ²).
            seconds = Math.Log(1 / (Math.Sqrt((1 - zeta) * (1 + zeta)) * SettleFraction)) / (zeta * w0);
        }
        else
        {
            // fast/(fast − slow)·e^(−slow·t) bounds |1 − r| (the fast term is smaller and of the opposite sign).
            var (slow, fast) = Poles(zeta, w0);
            seconds = Math.Log(fast / (fast - slow) / SettleFraction) / slow;
        }
        if (double.IsNaN(seconds)) return double.PositiveInfinity;
        return Math.Max(0, seconds);
    }

    private static CompiledCurve Invalid(Curve curve, string what)
    {
        Report(curve, "Invalid", $"{curve} has {what}; Reactor writes the target at once instead of animating.");
        return CompiledCurve.ImmediateCurve;
    }

    // Keyed by category and curve type, not by message: the set of keys stays small whatever values apps use.
    private static void Report(Curve curve, string category, string message) =>
        AnimationReports.Once($"Curve:{category}:{curve.GetType().Name}", "Curve", message);

    /// <summary>Clears the compiled-curve cache; for tests.</summary>
    internal static void ResetForTests() => Cache.Clear();

    /// <summary>
    /// A CSS-style cubic Bézier from (0, 0) to (1, 1) with control points (x₁, y₁), (x₂, y₂), x₁ and x₂ in [0, 1]: y as a
    /// function of x, x(s) = t solved by Newton's method with a bisection fallback, to 1e-12 (a steep curve such as
    /// Accelerate amplifies an x error of 1e-7 to 1e-6 in y).
    /// </summary>
    internal readonly struct Bezier(double x1, double y1, double x2, double y2)
    {
        public double Value(double x)
        {
            if (x <= 0) return 0;
            if (x >= 1) return 1;
            return Coordinate(Solve(x), y1, y2);
        }

        private static double Coordinate(double s, double p1, double p2)
        {
            var u = 1 - s;
            return 3 * u * u * s * p1 + 3 * u * s * s * p2 + s * s * s;
        }

        private static double Slope(double s, double p1, double p2)
        {
            var u = 1 - s;
            return 3 * u * u * p1 + 6 * u * s * (p2 - p1) + 3 * s * s * (1 - p2);
        }

        public double Solve(double x)
        {
            var s = x;
            for (var i = 0; i < 8; i++)
            {
                var error = Coordinate(s, x1, x2) - x;
                if (Math.Abs(error) < 1e-12) return s;
                var slope = Slope(s, x1, x2);
                if (Math.Abs(slope) < 1e-9) break;
                s -= error / slope;
                if (s is < 0 or > 1) break;
            }
            double lo = 0, hi = 1;
            s = x;
            for (var i = 0; i < 64; i++)
            {
                var value = Coordinate(s, x1, x2);
                if (Math.Abs(value - x) < 1e-12) return s;
                if (value < x) lo = s;
                else hi = s;
                s = (lo + hi) / 2;
            }
            return s;
        }
    }
}

/// <summary>Animation diagnostics, each reported once (spec 905 §3.4.7, §3.4.9).</summary>
internal static class AnimationReports
{
    private static readonly ConcurrentDictionary<string, byte> Seen = new();

    /// <summary>At most this many distinct reports per process; later ones are dropped.</summary>
    internal const int MaxSeen = 256;

    [ThreadStatic] private static Action<string, string>? t_observer;

    /// <summary>Called with the operation and message of each report on this thread; for tests.</summary>
    internal static Action<string, string>? Observer { get => t_observer; set => t_observer = value; }

    public static void Once(string key, string operation, string message)
    {
        if (Seen.Count >= MaxSeen || !Seen.TryAdd(key, 0)) return;
        Observer?.Invoke(operation, message);
        DiagnosticLog.Warning(LogCategory.Reactor, "Animation." + operation, message);
    }

    internal static void ResetForTests() => Seen.Clear();
}
