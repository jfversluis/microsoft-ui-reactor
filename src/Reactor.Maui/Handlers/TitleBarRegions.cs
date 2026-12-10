using System.Diagnostics;
using System.Runtime.CompilerServices;
using MauiTitleBar = Microsoft.Maui.Controls.TitleBar;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>A passthrough region in the window's integer pixels, as WinUI's <c>RectInt32</c> (spec 908 WT2).</summary>
internal readonly record struct RegionRect(int X, int Y, int Width, int Height)
{
    public override string ToString() => $"{X},{Y},{Width}x{Height}";
}

/// <summary>A window's passthrough set (Windows: <c>InputNonClientPointerSource</c>'s <c>Passthrough</c> regions).</summary>
internal interface IRegionSource
{
    RegionRect[] Read();

    /// <summary>Replaces the set; <see cref="Changed"/> is raised synchronously inside the write (W26.1).</summary>
    void Write(RegionRect[] rects);

    /// <summary>The set changed (<c>RegionsChanged</c>), whoever wrote it.</summary>
    event Action? Changed;
}

/// <summary>The platform side of the title bar's regions; headless tests replace it through <see cref="TitleBarRegions.Override"/>.</summary>
internal class TitleBarPlatform
{
    /// <summary>The window's passthrough set, or null (no native window yet, or a platform without regions).</summary>
    public virtual IRegionSource? Regions(Window window) => null;

    /// <summary>
    /// The rect MAUI writes for a slot's view (WT2.3): its native bounds in the window's root, scaled by the rasterization
    /// scale and rounded per component, as <c>WindowRootView.UpdateTitleBarContentSize</c> does. Null when it has none.
    /// </summary>
    public virtual RegionRect? Prove(IView view) => null;

    /// <summary>Calls <paramref name="connected"/> once the window has its native (to capture the baseline then).</summary>
    public virtual IDisposable? WhenConnected(Window window, Action connected) => null;
}

/// <summary>
/// Spec 908 WT2 (revision 4): Reactor's title bar removal is an ownership contract by <b>subtraction</b>. One record per
/// window, carried across replacements, holds the baseline (the set when a Reactor bar first came to the window), the owner
/// bar with an epoch, the stale rects of removed slots and the exact set of Reactor's last own write (<c>Written</c>),
/// valid only until an outside write. Every outside write is unknown: Reactor never classifies one by geometry nor adopts a
/// rect from the set. It removes only the rects it proved from its own bar's layout, by exact value, and writes the
/// baseline only over a set that is still <c>Restorable</c> and exactly its own last write.
/// </summary>
internal static class TitleBarRegions
{
    private sealed class Record(Window window)
    {
        public readonly Window Window = window;
        public IRegionSource? Source;
        public RegionRect[] Baseline = [];
        public bool BaselineCaptured;
        public MauiTitleBar? Owner;
        public long Epoch;
        public readonly List<RegionRect> Stale = [];
        /// <summary>Reactor's last own write, valid while no outside write happened since (WT2.2).</summary>
        public RegionRect[]? Written;
        /// <summary>WT2.5: true from the baseline's capture until the first outside write; a Reactor write never sets it.</summary>
        public bool Restorable = true;
        public bool InWrite;
        public Action? Unsubscribe;
        public IDisposable? Connection;
        public EventHandler? Destroyed;
    }

    private static readonly ConditionalWeakTable<Window, Record> Records = new();
    private static readonly ConditionalWeakTable<MauiTitleBar, Record> ByBar = new();
    private static readonly ConditionalWeakTable<MauiTitleBar, StrongBox<IElementHandler?>> Captured = new();
    private static readonly TitleBarPlatform s_platform = Create();
    [ThreadStatic] private static TitleBarPlatform? t_override;
    [ThreadStatic] private static List<string>? t_log;

    internal static TitleBarPlatform? Override { get => t_override; set => t_override = value; }

    private static TitleBarPlatform Platform => t_override ?? s_platform;

    /// <summary>Test seam: Reactor's own region writes on this thread, each as <c>window-write: [rects]</c>.</summary>
    internal static List<string>? Log { get => t_log; set => t_log = value; }

    private static TitleBarPlatform Create()
    {
#if WINDOWS
        return new WindowsTitleBarPlatform();
#else
        return new TitleBarPlatform();
#endif
    }

    /// <summary>Test seam: whether the window has a record, its <c>Restorable</c> and its stale rects.</summary>
    internal static (bool Exists, bool Restorable, RegionRect[] Stale, RegionRect[] Baseline) Inspect(Window window) =>
        Records.TryGetValue(window, out var r) ? (true, r.Restorable, [.. r.Stale], r.Baseline) : (false, false, [], []);

    /// <summary>The rect MAUI writes for <paramref name="view"/>, taken just before Reactor removes it.</summary>
    public static RegionRect? Prove(View view) => Platform.Prove(view);

    // ── Installation and replacement (WT2.1) ────────────────────────────────

    /// <summary>Assigns <paramref name="bar"/> to the window's slot, as the record's owner.</summary>
    public static void Install(Window window, MauiTitleBar bar)
    {
        if (!Records.TryGetValue(window, out var record))
        {
            record = new Record(window);
            Records.Add(window, record);
            record.Destroyed = (_, _) => Drop(record);
            window.Destroying += record.Destroyed;
            Connect(record);
        }
        else if (record.Owner is { } previous && !ReferenceEquals(previous, bar))
        {
            // A replaced before its cleanup ran: B inherits the original baseline; A is retired (its stale rects and
            // Written go, and its repair handler with them). A's later cleanup finds it isn't the owner and writes nothing.
            Retire(record);
            ByBar.Remove(previous);
        }
        record.Owner = bar;
        record.Epoch++;
        ByBar.AddOrUpdate(bar, record);
        Subscribe(record);
        Capture(bar);
        window.TitleBar = bar;
    }

    private static void Connect(Record record)
    {
        record.Source = Platform.Regions(record.Window);
        if (record.Source is not null)
        {
            CaptureBaseline(record);
            return;
        }
        // No native window yet: nothing can have written a region; the baseline is captured when it connects.
        record.Connection = Platform.WhenConnected(record.Window, () =>
        {
            if (!ReferenceEquals(Records.TryGetValue(record.Window, out var live) ? live : null, record) || record.Source is not null) return;
            record.Source = Platform.Regions(record.Window);
            if (record.Source is null) return;
            CaptureBaseline(record);
            if (record.Owner is not null) Subscribe(record);
        });
    }

    private static void CaptureBaseline(Record record)
    {
        if (record.BaselineCaptured) return;
        record.BaselineCaptured = true;
        record.Baseline = record.Source!.Read();
        record.Restorable = true;
    }

    // The owner's handler, captured when MAUI connects it, so removal disconnects exactly that one (WT2.6, W18.5).
    private static void Capture(MauiTitleBar bar)
    {
        if (Captured.TryGetValue(bar, out _)) return;
        var box = new StrongBox<IElementHandler?>(bar.Handler);
        Captured.Add(bar, box);
        bar.HandlerChanged += (_, _) =>
        {
            if (bar.Handler is { } handler) box.Value = handler;
        };
    }

    private static void DisconnectCaptured(MauiTitleBar bar)
    {
        if (!Captured.TryGetValue(bar, out var box) || box.Value is not { } handler) return;
        box.Value = null;
        if (ReferenceEquals(handler.VirtualView, bar)) handler.DisconnectHandler();
    }

    // ── Slots (WT2.3, WT2.4, WT2.4b) ────────────────────────────────────────

    /// <summary>A slot's view was removed; <paramref name="proven"/> is the rect MAUI wrote for it (taken just before).</summary>
    public static void SlotRemoved(MauiTitleBar bar, RegionRect? proven)
    {
        if (proven is not { } rect || !OwnerRecord(bar, out var record) || record.Source is not { } source) return;
        record.Stale.Add(rect);
        // WT2's residual: a computed rect that isn't MAUI's exactly (rounding at a non-integer scale) subtracts nothing.
        if (!Subtract(record, source, new[] { rect }))
            Trace.TraceWarning($"Reactor: the removed title-bar slot's rect {rect} isn't in the window's passthrough set; nothing subtracted (spec 908 WT2).");
    }

    /// <summary>Reactor filled a slot: MAUI recomputes its rects (W26.10), so the stale rects and their repair end.</summary>
    public static void SlotFilled(MauiTitleBar bar)
    {
        if (OwnerRecord(bar, out var record)) record.Stale.Clear();
    }

    private static bool OwnerRecord(MauiTitleBar bar, out Record record)
    {
        if (ByBar.TryGetValue(bar, out record!) && ReferenceEquals(record.Owner, bar)
            && Records.TryGetValue(record.Window, out var live) && ReferenceEquals(live, record))
            return true;
        record = null!;
        return false;
    }

    // ── Removal (WT2.4–WT2.6) ───────────────────────────────────────────────

    /// <summary>Whole-bar removal of <paramref name="bar"/> from <paramref name="window"/> (WT2.6).</summary>
    public static void Remove(Window window, MauiTitleBar bar)
    {
        if (!Records.TryGetValue(window, out var record) || !ReferenceEquals(record.Owner, bar))
        {
            // A retired owner's delayed cleanup: only its own captured handler goes; no region is written.
            if (ReferenceEquals(window.TitleBar, bar)) window.TitleBar = null;
            DisconnectCaptured(bar);
            return;
        }
        var proven = new List<RegionRect>(record.Stale);
        foreach (var slot in new[] { bar.LeadingContent, bar.Content, bar.TrailingContent })
            if (slot is not null && Platform.Prove(slot) is { } rect) proven.Add(rect);
        if (ReferenceEquals(window.TitleBar, bar)) window.TitleBar = null;
        DisconnectCaptured(bar);
        if (record.Source is { } source)
        {
            var current = source.Read();
            if (record.Restorable && SameSet(current, record.Written ?? record.Baseline)) Write(record, source, record.Baseline);
            else Subtract(record, source, proven);
        }
        Drop(record);
        ByBar.Remove(bar);
    }

    private static void Retire(Record record)
    {
        record.Unsubscribe?.Invoke();
        record.Unsubscribe = null;
        record.Stale.Clear();
        record.Written = null;
        record.Owner = null;
        record.Epoch++;
    }

    private static void Drop(Record record)
    {
        Retire(record);
        record.Connection?.Dispose();
        record.Connection = null;
        // Review M4: the record's handlers go with it, so install/remove cycles don't accumulate subscriptions.
        if (record.Destroyed is { } destroyed) record.Window.Destroying -= destroyed;
        record.Destroyed = null;
        if (Records.TryGetValue(record.Window, out var live) && ReferenceEquals(live, record)) Records.Remove(record.Window);
    }

    // ── Writes and attribution (WT2.2, WT2.4b) ──────────────────────────────

    private static void Subscribe(Record record)
    {
        record.Unsubscribe?.Invoke();
        record.Unsubscribe = null;
        if (record.Source is not { } source) return;
        var epoch = record.Epoch;
        void Changed()
        {
            if (record.InWrite) return; // Reactor's own write (raised inside it, W26.1)
            if (record.Epoch != epoch || record.Owner is null) return;
            record.Written = null;
            record.Restorable = false;
            if (record.Owner is { } liveBar)
            {
                var mine = new List<RegionRect>();
                foreach (var slot in new[] { liveBar.LeadingContent, liveBar.Content, liveBar.TrailingContent })
                    if (slot is not null && Platform.Prove(slot) is { } r) mine.Add(r);
                Subtract(record, source, mine);
            }
            // WT2.4b: an outside write that brings a stale rect back gets one exact subtraction.
            if (record.Stale.Count > 0) Subtract(record, source, record.Stale);
        }
        source.Changed += Changed;
        record.Unsubscribe = () => source.Changed -= Changed;
    }

    /// <summary>Writes the current set minus <paramref name="rects"/> (each removed once per match, by exact value), if any is present.</summary>
    private static bool Subtract(Record record, IRegionSource source, IReadOnlyList<RegionRect> rects)
    {
        var current = source.Read();
        var next = new List<RegionRect>(current);
        var removed = false;
        foreach (var rect in rects)
        {
            var at = next.IndexOf(rect);
            if (at < 0) continue;
            next.RemoveAt(at);
            removed = true;
        }
        if (!removed) return false;
        Write(record, source, [.. next]);
        return true;
    }

    private static void Write(Record record, IRegionSource source, RegionRect[] rects)
    {
        record.InWrite = true;
        try
        {
            source.Write(rects);
        }
        finally
        {
            record.InWrite = false;
        }
        record.Written = rects;
        t_log?.Add($"write: [{string.Join(" ", rects)}]");
    }

    private static bool SameSet(RegionRect[] a, RegionRect[] b)
    {
        if (a.Length != b.Length) return false;
        var rest = new List<RegionRect>(b);
        foreach (var rect in a)
            if (!rest.Remove(rect)) return false;
        return true;
    }
}

#if WINDOWS
/// <summary>WT2's Windows side: <c>InputNonClientPointerSource</c>'s passthrough set, and MAUI's rect for a view.</summary>
internal sealed class WindowsTitleBarPlatform : TitleBarPlatform
{
    public override IRegionSource? Regions(Window window) =>
        window.Handler?.PlatformView is Microsoft.UI.Xaml.Window native ? new Source(native.AppWindow.Id) : null;

    public override RegionRect? Prove(IView view)
    {
        if (view.Handler?.PlatformView is not Microsoft.UI.Xaml.FrameworkElement element || element.XamlRoot is not { } root) return null;
        var bounds = element.TransformToVisual(null).TransformBounds(new global::Windows.Foundation.Rect(0, 0, element.ActualWidth, element.ActualHeight));
        var scale = root.RasterizationScale;
        return new RegionRect(
            (int)Math.Round(bounds.X * scale),
            (int)Math.Round(bounds.Y * scale),
            (int)Math.Round(bounds.Width * scale),
            (int)Math.Round(bounds.Height * scale));
    }

    public override IDisposable? WhenConnected(Window window, Action connected)
    {
        void Changed(object? sender, EventArgs e)
        {
            if (window.Handler is not null) connected();
        }
        window.HandlerChanged += Changed;
        return new ActionDisposable(() => window.HandlerChanged -= Changed);
    }

    private sealed class Source : IRegionSource
    {
        private readonly Microsoft.UI.Input.InputNonClientPointerSource _source;
        private Action? _changed;

        public Source(Microsoft.UI.WindowId id) => _source = Microsoft.UI.Input.InputNonClientPointerSource.GetForWindowId(id);

        /// <summary>
        /// The native <c>RegionsChanged</c> handler is attached while <see cref="Changed"/> has a subscriber and detached
        /// with the last one (review M4): the record's unsubscription releases the native source's reference too.
        /// </summary>
        public event Action? Changed
        {
            add
            {
                if (_changed is null && value is not null) _source.RegionsChanged += OnRegionsChanged;
                _changed += value;
            }
            remove
            {
                if (_changed is null) return;
                _changed -= value;
                if (_changed is null) _source.RegionsChanged -= OnRegionsChanged;
            }
        }

        private void OnRegionsChanged(Microsoft.UI.Input.InputNonClientPointerSource sender, Microsoft.UI.Input.NonClientRegionsChangedEventArgs e)
        {
            foreach (var kind in e.ChangedRegions)
            {
                if (kind != Microsoft.UI.Input.NonClientRegionKind.Passthrough) continue;
                _changed?.Invoke();
                return;
            }
        }

        public RegionRect[] Read()
        {
            global::Windows.Graphics.RectInt32[] rects;
            try
            {
                rects = _source.GetRegionRects(Microsoft.UI.Input.NonClientRegionKind.Passthrough);
            }
            catch (NullReferenceException)
            {
                // WinUI's projection throws for an empty set (W18).
                return [];
            }
            if (rects is null) return [];
            var result = new RegionRect[rects.Length];
            for (var i = 0; i < rects.Length; i++) result[i] = new RegionRect(rects[i].X, rects[i].Y, rects[i].Width, rects[i].Height);
            return result;
        }

        public void Write(RegionRect[] rects)
        {
            if (rects.Length == 0)
            {
                _source.ClearRegionRects(Microsoft.UI.Input.NonClientRegionKind.Passthrough);
                return;
            }
            var native = new global::Windows.Graphics.RectInt32[rects.Length];
            for (var i = 0; i < rects.Length; i++) native[i] = new global::Windows.Graphics.RectInt32(rects[i].X, rects[i].Y, rects[i].Width, rects[i].Height);
            _source.SetRegionRects(Microsoft.UI.Input.NonClientRegionKind.Passthrough, native);
        }
    }
}
#endif
