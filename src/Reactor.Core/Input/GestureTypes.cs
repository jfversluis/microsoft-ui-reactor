namespace Microsoft.UI.Reactor.Input;

/// <summary>
/// Phase of a continuous gesture (pan / pinch / rotate / long-press).
/// The callback contract: <see cref="Began"/> fires exactly once at the start,
/// <see cref="Changed"/> fires zero or more times as the gesture progresses,
/// then either <see cref="Ended"/> (normal completion) or <see cref="Cancelled"/>
/// (system aborted, pointer lost, escape key, …) fires exactly once.
/// </summary>
// <snippet:gesture-phases>
public enum GesturePhase
{
    /// <summary>Gesture has just become recognized and its parameters are stable.</summary>
    Began,
    /// <summary>Gesture is in progress; deltas are being reported.</summary>
    Changed,
    /// <summary>Gesture completed normally.</summary>
    Ended,
    /// <summary>Gesture was cancelled (pointer capture lost, window focus lost, …).</summary>
    Cancelled,
}
// </snippet:gesture-phases>

/// <summary>
/// Axis constraint for <c>.OnPan</c>: which translation axes are tracked. The other axis's
/// translation and delta are reported as zero, and the minimum distance is measured along the
/// tracked axes. (WinUI also derives its <c>ManipulationModes</c> from it.)
/// </summary>
public enum PanAxis
{
    /// <summary>Both horizontal and vertical translation are tracked.</summary>
    Both,
    /// <summary>Only horizontal (X) translation is tracked.</summary>
    Horizontal,
    /// <summary>Only vertical (Y) translation is tracked.</summary>
    Vertical,
}
