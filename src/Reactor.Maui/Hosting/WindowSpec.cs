using System.Diagnostics;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Maui.Hosting;

/// <summary>
/// A window's declared properties (spec 908 WW1), with WinUI's <c>WindowSpec</c> names and meanings over the subset MAUI's
/// <see cref="Window"/> carries. Every value is optional: <see langword="null"/> is "not declared", and an undeclared value
/// is MAUI's (a declaration that goes away is cleared, so MAUI's default returns; WW2). Sizes and positions are
/// device-independent units; <see cref="Width"/> and <see cref="Height"/> are the window's <b>outer</b> size, as MAUI's
/// (on Windows the client area is the frame's borders smaller).
/// </summary>
/// <remarks>
/// <para>Applied by <see cref="ReactorWindow.Update"/> and <see cref="ReactorApp.OpenWindow(WindowSpec, Func{Component}, ElementHandlerRegistry?)"/>,
/// which diff it against the window's previous spec and write only what changed (WW7), bounds that relax before the size
/// and bounds that tighten after it. A user's resize is reported by <c>UseWindowSize</c> (a size; a move isn't reported),
/// and neither a resize nor a move is written back unless the declaration changes (WW3). MAUI enforces the minimum and
/// maximum itself (WW4).</para>
/// <para>Platforms (WW6): verified on Windows, which honours every property. Mac Catalyst's MAUI window takes the size,
/// minimum and maximum (not the position), unverified by Reactor's device suites; iOS and Android ignore them.</para>
/// </remarks>
public sealed record WindowSpec
{
    /// <summary>An empty spec: nothing declared.</summary>
    public static WindowSpec Empty { get; } = new();

    /// <summary>The window's title (MAUI's <see cref="Window.Title"/>).</summary>
    public string? Title { get; init; }

    /// <summary>The outer width. Must be positive when set.</summary>
    public double? Width { get; init; }

    /// <summary>The outer height. Must be positive when set.</summary>
    public double? Height { get; init; }

    /// <summary>The minimum width (MAUI's <see cref="Window.MinimumWidth"/>).</summary>
    public double? MinWidth { get; init; }

    /// <summary>The minimum height (MAUI's <see cref="Window.MinimumHeight"/>).</summary>
    public double? MinHeight { get; init; }

    /// <summary>The maximum width (MAUI's <see cref="Window.MaximumWidth"/>).</summary>
    public double? MaxWidth { get; init; }

    /// <summary>The maximum height (MAUI's <see cref="Window.MaximumHeight"/>).</summary>
    public double? MaxHeight { get; init; }

    /// <summary>
    /// Where the window opens (WinUI's <c>StartPosition</c>, review M9): <see cref="WindowStartPosition.Default"/> lets the
    /// platform place it; <see cref="WindowStartPosition.Manual"/> places it at <see cref="ManualPosition"/>, which must be
    /// set exactly when this is <c>Manual</c> (WinUI's invariant, so one spelling works on both renderers).
    /// </summary>
    public WindowStartPosition StartPosition { get; init; } = WindowStartPosition.Default;

    /// <summary>
    /// The top-left position (MAUI's <see cref="Window.X"/> and <see cref="Window.Y"/>) when <see cref="StartPosition"/> is
    /// <see cref="WindowStartPosition.Manual"/>, in device-independent units; Windows only.
    /// </summary>
    public (double X, double Y)? ManualPosition { get; init; }

    /// <summary>
    /// Throws when the spec is inconsistent: a non-positive or non-finite size, a negative minimum, a maximum below its
    /// minimum, or a <see cref="ManualPosition"/> without <see cref="WindowStartPosition.Manual"/> or the reverse (WinUI's
    /// rules, spec 036 §4.1).
    /// </summary>
    public void Validate()
    {
        static void Positive(double? value, string name)
        {
            if (value is { } v && (!double.IsFinite(v) || v <= 0))
                throw new ArgumentOutOfRangeException(name, v, $"WindowSpec.{name} must be a positive, finite number when set.");
        }
        static void NonNegative(double? value, string name)
        {
            if (value is { } v && (!double.IsFinite(v) || v < 0))
                throw new ArgumentOutOfRangeException(name, v, $"WindowSpec.{name} must be a non-negative, finite number when set.");
        }
        Positive(Width, nameof(Width));
        Positive(Height, nameof(Height));
        NonNegative(MinWidth, nameof(MinWidth));
        NonNegative(MinHeight, nameof(MinHeight));
        Positive(MaxWidth, nameof(MaxWidth));
        Positive(MaxHeight, nameof(MaxHeight));
        if (MinWidth is { } minW && MaxWidth is { } maxW && maxW < minW)
            throw new ArgumentException($"WindowSpec.MaxWidth ({maxW}) is below MinWidth ({minW}).");
        if (MinHeight is { } minH && MaxHeight is { } maxH && maxH < minH)
            throw new ArgumentException($"WindowSpec.MaxHeight ({maxH}) is below MinHeight ({minH}).");
        if (ManualPosition is { } p && (!double.IsFinite(p.X) || !double.IsFinite(p.Y)))
            throw new ArgumentOutOfRangeException(nameof(ManualPosition), p, "WindowSpec.ManualPosition must be finite.");
        if (StartPosition == WindowStartPosition.Manual && ManualPosition is null)
            throw new ArgumentException("WindowSpec.ManualPosition must be set when StartPosition == Manual.", nameof(ManualPosition));
        if (StartPosition != WindowStartPosition.Manual && ManualPosition is not null)
            throw new ArgumentException("WindowSpec.ManualPosition must be null unless StartPosition == Manual.", nameof(ManualPosition));
    }
}

/// <summary>Where a window opens (WinUI's <c>WindowStartPosition</c>, with its values; the subset MAUI's window can honour).</summary>
public enum WindowStartPosition
{
    /// <summary>The platform places the window.</summary>
    Default = 0,

    /// <summary>At <see cref="WindowSpec.ManualPosition"/>; both are set together.</summary>
    Manual = 4,
}

/// <summary>
/// Writes a <see cref="WindowSpec"/>'s differences to a MAUI window (spec 908 WW2, WW3, WW7): a declared value that changed
/// is written; a value no longer declared is cleared (<c>ClearValue</c>, so MAUI's default returns and the platform is
/// freed); everything else is left as it is, including a size or position the user changed.
/// </summary>
internal static class WindowSpecWriter
{
    [ThreadStatic] private static int t_writes;

    /// <summary>Test seam: the window property writes and clears on this thread.</summary>
    internal static int Writes { get => t_writes; set => t_writes = value; }

    public static void Apply(Window window, WindowSpec previous, WindowSpec next)
    {
        if (previous == next) return;
        Text(window, Window.TitleProperty, previous.Title, next.Title);
        // The bounds that relax go first and the ones that tighten last: the platform clamps a size written while an old
        // bound still holds it (a lowered minimum with a smaller size), and doesn't re-apply it once the bound goes.
        for (var pass = 0; pass < 2; pass++)
        {
            var relaxing = pass == 0;
            Bound(window, Window.MinimumWidthProperty, previous.MinWidth, next.MinWidth, minimum: true, relaxing);
            Bound(window, Window.MinimumHeightProperty, previous.MinHeight, next.MinHeight, minimum: true, relaxing);
            Bound(window, Window.MaximumWidthProperty, previous.MaxWidth, next.MaxWidth, minimum: false, relaxing);
            Bound(window, Window.MaximumHeightProperty, previous.MaxHeight, next.MaxHeight, minimum: false, relaxing);
            if (!relaxing) break;
            Number(window, Window.WidthProperty, previous.Width, next.Width);
            Number(window, Window.HeightProperty, previous.Height, next.Height);
            Number(window, Window.XProperty, previous.ManualPosition?.X, next.ManualPosition?.X);
            Number(window, Window.YProperty, previous.ManualPosition?.Y, next.ManualPosition?.Y);
        }
    }

    /// <summary>Writes a minimum or maximum in its pass: one that relaxes (cleared, a lower minimum, a higher maximum) or tightens.</summary>
    private static void Bound(Window window, BindableProperty property, double? previous, double? next, bool minimum, bool relaxing)
    {
        if (previous == next) return;
        var relaxes = next is not { } n || previous is { } p && (minimum ? n < p : n > p);
        if (relaxes == relaxing) Number(window, property, previous, next);
    }

    private static void Text(Window window, BindableProperty property, string? previous, string? next)
    {
        if (previous == next) return;
        t_writes++;
        if (next is null) window.ClearValue(property);
        else window.SetValue(property, next);
    }

    private static void Number(Window window, BindableProperty property, double? previous, double? next)
    {
        if (previous == next) return;
        t_writes++;
        if (next is { } value) window.SetValue(property, value);
        else window.ClearValue(property);
        Debug.Assert(next is not null || !window.IsSet(property));
    }
}
