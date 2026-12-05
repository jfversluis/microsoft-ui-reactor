using Microsoft.UI.Reactor.Animation;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// An ease over a fixed duration with one of MAUI's <see cref="Microsoft.Maui.Easing"/> functions (spec 905 §3.3), so a
/// port keeps its easing: <c>Curve.Ease(800, Easing.CubicOut)</c>. Validated like WinUI's curves when it runs: a
/// duration that isn't finite and positive writes at once, and an easing that returns a non-finite value fails its tween.
/// </summary>
public sealed record MauiEaseCurve(TimeSpan Duration, Microsoft.Maui.Easing Easing) : Curve;

/// <summary>MAUI-flavoured curve factories.</summary>
public static class MauiCurves
{
    extension(Curve)
    {
        /// <summary>
        /// An ease over <paramref name="durationMs"/> with MAUI's <paramref name="easing"/>:
        /// <c>Curve.Ease(800, Easing.CubicOut)</c> where <c>Easing</c> is <see cref="Microsoft.Maui.Easing"/>. Also callable
        /// as <c>MauiCurves.Ease(800, Easing.CubicOut)</c>.
        /// </summary>
        public static Curve Ease(int durationMs, Microsoft.Maui.Easing easing)
        {
            ArgumentNullException.ThrowIfNull(easing);
            return new MauiEaseCurve(TimeSpan.FromMilliseconds(durationMs), easing);
        }
    }
}
