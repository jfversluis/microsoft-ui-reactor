using global::Windows.Foundation;

namespace Microsoft.UI.Reactor.Input;

/// <summary>
/// Immutable snapshot of a pan gesture update. All coordinates are in the
/// element's local space.
/// </summary>
/// <param name="Translation">Total translation since <see cref="GesturePhase.Began"/>.</param>
/// <param name="Delta">Translation since the previous manipulation update. <see cref="GesturePhase.Began"/> and the first <see cref="GesturePhase.Changed"/> carry the same increment (WinUI reports a manipulation's start after its first movement, so it is not zero); zero on <see cref="GesturePhase.Ended"/>.</param>
/// <param name="Velocity">Instantaneous velocity in device-independent pixels per millisecond (WinUI's manipulation velocities).</param>
/// <param name="Position">Current pointer position in element-local space.</param>
/// <param name="StartPosition">Pointer position at <see cref="GesturePhase.Began"/>, in element-local space.</param>
/// <param name="Phase">Current gesture phase.</param>
/// <param name="IsInertial">True once WinUI is extrapolating inertia (after the user lifts their finger).</param>
public readonly record struct PanGesture(
    Point Translation,
    Point Delta,
    Point Velocity,
    Point Position,
    Point StartPosition,
    GesturePhase Phase,
    bool IsInertial);

/// <summary>
/// Immutable snapshot of a pinch (scale) gesture update.
/// </summary>
/// <param name="Scale">Cumulative scale factor relative to 1.0 at <see cref="GesturePhase.Began"/>.</param>
/// <param name="ScaleDelta">Scale change since the last callback (ratio; 1.0 = no change).</param>
/// <param name="Center">Pinch centroid in element-local space.</param>
/// <param name="Phase">Current gesture phase.</param>
/// <param name="IsInertial">True once inertia is being extrapolated.</param>
public readonly record struct PinchGesture(
    double Scale,
    double ScaleDelta,
    Point Center,
    GesturePhase Phase,
    bool IsInertial);

/// <summary>
/// Immutable snapshot of a rotate gesture update.
/// </summary>
/// <param name="Angle">Cumulative rotation in degrees since <see cref="GesturePhase.Began"/>.</param>
/// <param name="AngleDelta">Rotation since the last callback, in degrees.</param>
/// <param name="Center">Rotation pivot in element-local space.</param>
/// <param name="Phase">Current gesture phase.</param>
/// <param name="IsInertial">True once inertia is being extrapolated.</param>
public readonly record struct RotateGesture(
    double Angle,
    double AngleDelta,
    Point Center,
    GesturePhase Phase,
    bool IsInertial);

/// <summary>
/// Immutable snapshot of a long-press gesture. Fires <see cref="GesturePhase.Began"/>
/// the moment the press threshold is crossed, <see cref="GesturePhase.Ended"/> when
/// the pointer is released after that point, or <see cref="GesturePhase.Cancelled"/>
/// if the pointer moves beyond the cancel distance or capture is lost.
/// </summary>
/// <param name="Position">Pointer position in element-local space at the moment of the event.</param>
/// <param name="Duration">Elapsed time since the initial press.</param>
/// <param name="Phase">Current gesture phase.</param>
public readonly record struct LongPressGesture(
    Point Position,
    TimeSpan Duration,
    GesturePhase Phase);
