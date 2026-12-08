using Microsoft.Maui.Graphics;

namespace Microsoft.UI.Reactor.Input;

// WinUI's gesture records under their full names (spec 906 §3.1), with MAUI's Point. Source compatible with WinUI's,
// not binary interchangeable: an app references one renderer.

/// <summary>
/// Immutable snapshot of a pan gesture update. Coordinates are in the view's own (unscaled, physical) space.
/// </summary>
/// <param name="Translation">Total translation since the platform's pan began, restricted to the configured axis.</param>
/// <param name="Delta">Translation since the previous update the platform reported. <see cref="GesturePhase.Began"/> and the first <see cref="GesturePhase.Changed"/> carry the same increment; zero on <see cref="GesturePhase.Ended"/> and <see cref="GesturePhase.Cancelled"/>.</param>
/// <param name="Velocity">The pointer's velocity in device-independent units per millisecond, as WinUI reports it.</param>
/// <param name="Position">The pointer's position in the view, from the platform's event.</param>
/// <param name="StartPosition">The pointer's position when the platform's pan began.</param>
/// <param name="Phase">The gesture's phase.</param>
/// <param name="IsInertial">Always <see langword="false"/>: MAUI's pans have no inertia.</param>
public readonly record struct PanGesture(
    Point Translation,
    Point Delta,
    Point Velocity,
    Point Position,
    Point StartPosition,
    GesturePhase Phase,
    bool IsInertial);

/// <summary>Immutable snapshot of a pinch (scale) gesture update.</summary>
/// <param name="Scale">Cumulative scale factor, 1 when the pinch began.</param>
/// <param name="ScaleDelta">Scale change since the previous update, as a ratio (1 = no change).</param>
/// <param name="Center">The pinch's centre in the view's own (unscaled, physical) space.</param>
/// <param name="Phase">The gesture's phase.</param>
/// <param name="IsInertial">Always <see langword="false"/>: MAUI's pinches have no inertia.</param>
public readonly record struct PinchGesture(
    double Scale,
    double ScaleDelta,
    Point Center,
    GesturePhase Phase,
    bool IsInertial);

/// <summary>Immutable configuration of a pan set by <c>.OnPan(Action&lt;PanGesture&gt;, …)</c>.</summary>
public sealed record PanGestureConfig(
    Action<PanGesture> OnChanged)
{
    /// <summary>Raised once, when the translation first reaches <see cref="MinimumDistance"/>, before the first <see cref="OnChanged"/>.</summary>
    public Action<PanGesture>? OnBegan { get; init; }

    /// <summary>Raised when the pan completes, after <see cref="OnBegan"/>.</summary>
    public Action<PanGesture>? OnEnded { get; init; }

    /// <summary>Raised when the platform cancels the pan, after <see cref="OnBegan"/>.</summary>
    public Action<PanGesture>? OnCancelled { get; init; }

    /// <summary>Translation, in device-independent units, before any callback is raised.</summary>
    public double MinimumDistance { get; init; }

    /// <summary>Which translation axes are tracked; the other component reads 0.</summary>
    public PanAxis Axis { get; init; } = PanAxis.Both;

    /// <summary>Accepted for WinUI compatibility; MAUI has no inertia, so <see cref="PanGesture.IsInertial"/> is always false.</summary>
    public bool WithInertia { get; init; }
}

/// <summary>Immutable configuration of a pinch set by <c>.OnPinch</c>.</summary>
public sealed record PinchGestureConfig(
    Action<PinchGesture> OnChanged)
{
    /// <summary>Raised with the first update, before <see cref="OnChanged"/>.</summary>
    public Action<PinchGesture>? OnBegan { get; init; }

    /// <summary>Raised when the pinch completes, after <see cref="OnBegan"/>.</summary>
    public Action<PinchGesture>? OnEnded { get; init; }

    /// <summary>Raised when the platform cancels the pinch, after <see cref="OnBegan"/>.</summary>
    public Action<PinchGesture>? OnCancelled { get; init; }

    /// <summary>Accepted for WinUI compatibility; MAUI has no inertia, so <see cref="PinchGesture.IsInertial"/> is always false.</summary>
    public bool WithInertia { get; init; }
}
