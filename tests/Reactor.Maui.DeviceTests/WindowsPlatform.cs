#if WINDOWS
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using MauiCarouselView = Microsoft.Maui.Controls.CarouselView;
using WDependencyObject = Microsoft.UI.Xaml.DependencyObject;
using WScrollViewer = Microsoft.UI.Xaml.Controls.ScrollViewer;
using WTextBlock = Microsoft.UI.Xaml.Controls.TextBlock;

namespace Reactor.Maui.DeviceTests;

/// <summary>The WinUI visual tree below an element, breadth first (spec 908, 4g).</summary>
internal static class WinUITree
{
    internal static IEnumerable<WDependencyObject> Walk(WDependencyObject root)
    {
        var pending = new Queue<WDependencyObject>();
        pending.Enqueue(root);
        while (pending.Count > 0)
        {
            var next = pending.Dequeue();
            yield return next;
            var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(next);
            for (var i = 0; i < count; i++) pending.Enqueue(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(next, i));
        }
    }
}

/// <summary>
/// Spec 908 (4g): the carousel fixtures' Windows readback, through the WinUI ScrollViewer MAUI's Windows
/// handler pages the items with. In-process pointer input isn't ported yet: the drags skip, saying so.
/// </summary>
public static partial class CarouselPlatform
{
    public const string Input = "none on Windows yet: pointer injection is spec 908's open question";

    public static readonly string[] AccessibilityActions = [];

    private sealed class Motion
    {
        public bool Manipulating;
        public bool Intermediate;
    }

    private static readonly ConditionalWeakTable<WScrollViewer, Motion> s_motion = new();

    /// <summary>The scroll viewer that pages the items, tracked so <see cref="Moving"/> can tell a manipulation.</summary>
    public static WScrollViewer Scroller(IView carousel)
    {
        var root = carousel.Handler?.PlatformView as WDependencyObject ?? throw new CheckFailedException("no platform view");
        var scroller = WinUITree.Walk(root).OfType<WScrollViewer>().FirstOrDefault()
            ?? throw new CheckFailedException($"no ScrollViewer under {root.GetType().FullName}");
        s_motion.GetValue(scroller, Track);
        return scroller;
    }

    private static Motion Track(WScrollViewer scroller)
    {
        var motion = new Motion();
        scroller.DirectManipulationStarted += (_, _) => motion.Manipulating = true;
        scroller.DirectManipulationCompleted += (_, _) => motion.Manipulating = false;
        scroller.ViewChanged += (_, e) => motion.Intermediate = e.IsIntermediate;
        return motion;
    }

    private static bool Moving(MauiCarouselView carousel)
    {
        var motion = s_motion.GetValue(Scroller(carousel), Track);
        return motion.Manipulating || motion.Intermediate;
    }

    private static double OffsetValue(MauiCarouselView carousel) => Scroller(carousel).HorizontalOffset;

    public static string State(MauiCarouselView carousel)
    {
        if (carousel.Handler?.PlatformView is null) return "no view";
        var s = Scroller(carousel);
        var motion = s_motion.GetValue(s, Track);
        return $"native manip {(motion.Manipulating ? 1 : 0)} intermediate {(motion.Intermediate ? 1 : 0)} offset {s.HorizontalOffset:0.#} of {s.ScrollableWidth:0.#}";
    }

    /// <summary>The text of the text block nearest the viewport's center.</summary>
    public static string Centered(MauiCarouselView carousel)
    {
        var s = Scroller(carousel);
        var center = s.ViewportWidth / 2;
        return WinUITree.Walk(s).OfType<WTextBlock>()
            .Where(t => t.ActualWidth > 0)
            .Select(t => (Text: t.Text, Mid: t.TransformToVisual(s).TransformPoint(default).X + t.ActualWidth / 2))
            .OrderBy(x => Math.Abs(x.Mid - center))
            .Select(x => x.Text ?? "")
            .FirstOrDefault() ?? "-";
    }

    public static string Describe(IView carousel)
    {
        var root = carousel.Handler?.PlatformView as WDependencyObject;
        if (root is null) return "no platform view";
        return root.GetType().FullName + ": " + string.Join("; ", WinUITree.Walk(root).OfType<WScrollViewer>().Select(s =>
            $"{s.GetType().Name} viewport {s.ViewportWidth:0}x{s.ViewportHeight:0} extent {s.ExtentWidth:0} snap {s.HorizontalSnapPointsType}"));
    }

    public static Task Drag(MauiCarouselView carousel, Fixtures.Drag drag, Action<string> mark, Func<Task>? duringHold, bool allowSimulated = false) =>
        throw new SkipException("Windows: in-process pointer input isn't ported (spec 908 open question W-Q1)");

    public static Task EnableAccessibilityRuntime() => Task.CompletedTask;

    public static string Accessibility(MauiCarouselView carousel, string action) =>
        throw new SkipException("Windows: the carousel's UI Automation scroll actions aren't characterized yet (spec 908)");

    public static string IndicatorState(IndicatorView indicator) =>
        indicator.Handler?.PlatformView?.GetType().FullName ?? "no platform view";

    public static string TapIndicator(IndicatorView indicator, int page) =>
        throw new SkipException("Windows: the indicator's pointer path isn't ported (spec 908)");
}
#endif
