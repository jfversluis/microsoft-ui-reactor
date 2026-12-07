#if ANDROID
using System.Runtime.CompilerServices;
using Microsoft.Maui.Handlers;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Completes MAUI's clear of a progress bar's color on Android (spec 904 §4.15). MAUI 11 sets a color as
/// the bar's progress tint list but clears it by clearing a color filter, so a cleared color stays drawn.
/// Reactor wraps the mapping once, acting only on its own bars (MAUI's <c>ProgressBar</c>, marked when
/// Reactor creates it, and <c>DirectProgressBar</c>): when a color MAUI applied is cleared, the bar's own
/// tint list (or the theme's activated color) comes back. Other progress bars in the app keep MAUI's
/// behavior.
/// </summary>
internal static class ProgressColorClear
{
    // The tint list each bar had before MAUI first tinted it (the theme's; a box, since it may be null).
    private static readonly ConditionalWeakTable<global::Android.Widget.ProgressBar, StrongBox<global::Android.Content.Res.ColorStateList?>> Original = new();
    private static int _registered;

    // The Controls bars Reactor created: MAUI's own type, so implicit styles still apply to them.
    private static readonly ConditionalWeakTable<Microsoft.Maui.Controls.ProgressBar, object> Owned = new();
    private static readonly object Marker = new();

    /// <summary>Marks a Controls bar as Reactor's, registering the mapping wrapper on first use.</summary>
    public static void Own(Microsoft.Maui.Controls.ProgressBar bar)
    {
        Register();
        Owned.AddOrUpdate(bar, Marker);
    }

    // A bar without a tint list draws its progress layer with the theme's activated color (the
    // drawable's own tint), which a null tint list would override.
    private static global::Android.Content.Res.ColorStateList? ThemeTint(global::Android.Widget.ProgressBar bar)
    {
        var value = new global::Android.Util.TypedValue();
        if (bar.Context?.Theme?.ResolveAttribute(global::Android.Resource.Attribute.ColorControlActivated, value, true) != true) return null;
        return value.ResourceId != 0
            ? AndroidX.Core.Content.ContextCompat.GetColorStateList(bar.Context!, value.ResourceId)
            : global::Android.Content.Res.ColorStateList.ValueOf(new global::Android.Graphics.Color(value.Data));
    }

    public static void Register()
    {
        if (Interlocked.Exchange(ref _registered, 1) == 1) return;
        ProgressBarHandler.Mapper.ModifyMapping<IProgress, IProgressBarHandler>(nameof(IProgress.ProgressColor), static (handler, view, previous) =>
        {
            // Not Reactor's, or an indeterminate bar or Material's indicator (they clear what they set).
            if (!(view is Direct.DirectProgressBar || view is Microsoft.Maui.Controls.ProgressBar controls && Owned.TryGetValue(controls, out _))
                || handler.PlatformView is not { Indeterminate: false } bar || bar is Google.Android.Material.ProgressIndicator.LinearProgressIndicator)
            {
                previous?.Invoke(handler, view);
                return;
            }
            if (view.ProgressColor is not null && !Original.TryGetValue(bar, out _)) Original.Add(bar, new(bar.ProgressTintList));
            previous?.Invoke(handler, view);
            if (view.ProgressColor is null && Original.TryGetValue(bar, out var original))
            {
                Original.Remove(bar);
                bar.ProgressTintList = original.Value ?? ThemeTint(bar);
            }
        });
    }
}
#elif WINDOWS
using System.Runtime.CompilerServices;
using Microsoft.Maui.Handlers;
using WControl = Microsoft.UI.Xaml.Controls.Control;
using WDependencyProperty = Microsoft.UI.Xaml.DependencyProperty;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Completes MAUI's clear of a progress bar's color on Windows (spec 908 WPB1, G-9). MAUI 11's Windows handler writes
/// a color as the native bar's local <c>Foreground</c> and leaves it when the color is cleared (W10.3). Only Reactor's
/// bars (marked at creation, and <c>DirectProgressBar</c>) are completed: before the first color is written, the native
/// bar's prior local value is recorded (none on a default bar, W24.9); at the clear, while the local value is still the
/// brush MAUI wrote for Reactor (no newer owner), it is restored: <c>ClearValue</c> when there was none, so the theme
/// resource comes back and follows theme changes (W24.10), else the recorded value. Other bars keep MAUI's behavior.
/// </summary>
internal static class ProgressColorClear
{
    private sealed class Record(object prior)
    {
        public readonly object Prior = prior;
        public object? Written;
    }

    // Keyed by the exact native: a handler change gets a new native and a new record (the old one is left as it is).
    private static readonly ConditionalWeakTable<Microsoft.UI.Xaml.Controls.ProgressBar, Record> Records = new();
    private static readonly ConditionalWeakTable<Microsoft.Maui.Controls.ProgressBar, object> Owned = new();
    private static readonly object Marker = new();
    private static int _registered;

    public static void Own(Microsoft.Maui.Controls.ProgressBar bar)
    {
        Register();
        Owned.AddOrUpdate(bar, Marker);
    }

    public static void Register()
    {
        if (Interlocked.Exchange(ref _registered, 1) == 1) return;
        ProgressBarHandler.Mapper.ModifyMapping<IProgress, IProgressBarHandler>(nameof(IProgress.ProgressColor), static (handler, view, previous) =>
        {
            if (!(view is Direct.DirectProgressBar || view is Microsoft.Maui.Controls.ProgressBar controls && Owned.TryGetValue(controls, out _))
                || handler.PlatformView is not Microsoft.UI.Xaml.Controls.ProgressBar bar)
            {
                previous?.Invoke(handler, view);
                return;
            }
            if (view.ProgressColor is not null)
            {
                if (!Records.TryGetValue(bar, out var record))
                {
                    record = new Record(bar.ReadLocalValue(WControl.ForegroundProperty));
                    Records.Add(bar, record);
                }
                previous?.Invoke(handler, view);
                record.Written = bar.ReadLocalValue(WControl.ForegroundProperty);
                return;
            }
            previous?.Invoke(handler, view);
            if (!Records.TryGetValue(bar, out var cleared)) return;
            Records.Remove(bar);
            // A newer owner wrote the foreground since (an app style, other code): theirs stays.
            if (!ReferenceEquals(bar.ReadLocalValue(WControl.ForegroundProperty), cleared.Written)) return;
            if (cleared.Prior == WDependencyProperty.UnsetValue) bar.ClearValue(WControl.ForegroundProperty);
            else bar.SetValue(WControl.ForegroundProperty, cleared.Prior);
        });
    }
}
#endif
