using System.Collections.ObjectModel;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
using MauiCarouselView = Microsoft.Maui.Controls.CarouselView;
#if WINDOWS
using W = Microsoft.UI.Xaml;
using WC = Microsoft.UI.Xaml.Controls;
#endif

namespace Reactor.Maui.DeviceTests;

// Spec 908 revision 6 (the review of revision 5's §5.7): W64, the first frames of a looping carousel at any declared
// position with an explicit placement (B2), and W65, a provenance guard prototype that skips only MAUI's own answering
// scroll, against app writes nested in MAUI's dispatch, an app handler before it and a caught exception (B1). On demand.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> WindowsCharacterization6Fixtures() =>
    [
        new("Characterize_Win_W64_LoopPlacement", WinLoopPlacement, 300, OnDemand: true),
        new("Characterize_Win_W65_AnswerGuard", WinAnswerGuardProbe, 300, OnDemand: true),
        new("Characterize_Win_W66_HiddenPlacement", WinHiddenPlacement, 300, OnDemand: true),
    ];

#if !WINDOWS
    private static Task WinLoopPlacement(FixtureContext c) => WinOnly();
    private static Task WinAnswerGuardProbe(FixtureContext c) => WinOnly();
    private static Task WinHiddenPlacement(FixtureContext c) => WinOnly();
#else
    // ── W64: placement for any declared position, looping or not ───────────────────

    private static async Task WinLoopPlacement(FixtureContext c)
    {
        var cases = new List<(bool Loop, int Position, double Peek, bool Place)>();
        foreach (var peek in new[] { 0d, 40d })
        {
            foreach (var position in new[] { 0, 1, 3, 4 }) cases.Add((true, position, peek, false));
            foreach (var position in new[] { 0, 1, 3, 4 }) cases.Add((true, position, peek, true));
            foreach (var position in new[] { 3, 4 }) cases.Add((false, position, peek, true));
        }
        var summary = new List<string>();
        foreach (var (loop, position, peek, place) in cases)
        {
            c.Unmount();
            var view = WinCarouselOf(new(WPages), position, loop, peek, 0, quiet: true);
            var trace = new WinCarTrace(view);
            ((WinQuietCarousel)view).QuietWhen = () => trace.InScrolled || trace.InWrite || !trace.Ready;
            var expected = WPages[position];
            var frames = new List<string>();
            var log = new List<string>();
            var corrections = 0;
            var verified = false;
            var done = false;
            WC.ScrollViewer? sv = null;

            // The placement: a jump to the declared index × pitch at the scroll viewer's Loaded (not looping: W63), then, at
            // each layout until the declared item is shown centred, a jump measured from the shown container (the shorter
            // way round when looping), at most three.
            void Verify(string why)
            {
                if (!place || verified || sv is not { } s || corrections >= 3) return;
                if (trace.Shown() is not { } shown) return;
                if (shown.Text == expected && Math.Abs(shown.Delta) < 1) { verified = true; log.Add($"{why}: verified at {trace.Ms}ms"); return; }
                var delta = position - shown.Item;
                if (loop)
                {
                    var n = WPages.Length;
                    delta = ((delta % n) + n) % n;
                    if (delta > n / 2) delta -= n;
                }
                var target = s.HorizontalOffset + delta * shown.Pitch + shown.Delta;
                trace.Write(() => s.ChangeView(target, null, null, true));
                corrections++;
                log.Add($"{why}: shown {shown.Text}@{shown.Delta:0.#} [{shown.Virtual}] → jump to {target:0.#} at {trace.Ms}ms");
            }

            EventHandler<object> rendering = (_, _) =>
            {
                if (done) return;
                trace.Frame++;
                if (view.Handler?.PlatformView is WC.ListViewBase l && WinUITree.Walk(l).OfType<WC.ScrollViewer>().Any())
                {
                    trace.Attach();
                    var now = trace.Sample();
                    if (frames.Count == 0 || !frames[^1].EndsWith(now, StringComparison.Ordinal)) frames.Add($"f{trace.Frame} {now}");
                }
            };
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += rendering;
            view.HandlerChanged += (_, _) =>
            {
                if (view.Handler?.PlatformView is not WC.ListViewBase list) return;
                list.Loaded += (_, _) =>
                {
                    var found = WinUITree.Walk(list).OfType<WC.ScrollViewer>().FirstOrDefault();
                    if (found is null) { log.Add("no scroll viewer at the list's Loaded"); return; }
                    sv = found;
                    void Placed()
                    {
                        log.Add($"scroll viewer loaded at {trace.Ms}ms: offset {found.HorizontalOffset:0.#}, viewport {found.ViewportWidth:0}");
                        if (!place) return;
                        if (!loop)
                        {
                            var pitch = found.ViewportWidth - view.PeekAreaInsets.Left - view.PeekAreaInsets.Right;
                            trace.Write(() => found.ChangeView(position * pitch, null, null, true));
                            log.Add($"absolute jump to {position * pitch:0.#}");
                        }
                        Verify("at Loaded");
                    }
                    if (found.IsLoaded) Placed();
                    else found.Loaded += (_, _) => Placed();
                    list.LayoutUpdated += (_, _) => Verify("LayoutUpdated");
                };
            };
            c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = "W64" }, view } });
            await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the carousel to load", 10000);
            await Task.Delay(1000);
            done = true;
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= rendering;
            trace.Ready = true;
            var withItems = frames.Where(f => !f.Contains(" -:", StringComparison.Ordinal) && !f.Contains(" ?:", StringComparison.Ordinal)).ToList();
            var wrong = withItems.Where(f => !f.Contains($" {expected}:", StringComparison.Ordinal)).ToList();
            var end = trace.Shown();
            var ok = end is { } e && e.Text == expected && Math.Abs(e.Delta) < 1;
            summary.Add($"{(loop ? "loop" : "no loop")} {position} peek {peek} {(place ? "placed" : "MAUI's own")}: {(ok ? "right" : $"WRONG ({end?.Text}@{end?.Delta:0.#})")}, frames with another item {wrong.Count}, corrections {corrections}");
            WNote("W64", $"{(loop ? "loop" : "no loop")} | Position {position} | peek {peek} | {(place ? "placed" : "MAUI's own placement")}: {(ok ? "right" : "WRONG")}; frames with another item {wrong.Count} [{string.Join(" ", wrong)}]; log [{string.Join("; ", log)}]; frames [{string.Join(" ", frames)}]; events [{trace.Drain()}]; {(trace.Scroller is null ? "" : trace.State())}");
        }
        WNote("W64.summary", string.Join(" | ", summary));
        Check(summary.Count == cases.Count, "every case ran (positive control)");
    }

    // ── W65: a guard that skips only MAUI's own answering scroll ────────────────────

    /// <summary>
    /// The provenance model revision 6 proposes for WCP2, prototyped on MAUI's real Windows handler. A change to
    /// <c>Position</c> or <c>CurrentItem</c> is seen first through INotifyPropertyChanged (subscribed at construction, before
    /// anyone else), then MAUI raises its events (app code), then maps it (BindableObject.SetValueActual, Element
    /// .OnBindablePropertySet): so each change opens a frame at its notification and its mapping closes it, nested changes
    /// inside. A change is MAUI's own when made at the top of MAUI's Scrolled handler with the centre it derived (a bracket
    /// whose opener is moved to just before MAUI's handler at HandlerChanging), or inside the mapping of a change that is
    /// MAUI's own; a change made during another change's events (app handlers) is the app's. Only the CurrentItem mapping
    /// of a change of MAUI's own, still holding its value, is skipped.
    /// </summary>
    private sealed class WinAnswerGuard
    {
        private sealed record Frame(string Prop, object? Value, bool Maui);

        private readonly List<(bool Mapping, Frame Frame)> _ctx = [];
        public bool WindowOpen;
        public int WindowCenter = -1;
        public bool WindowChanged;
        public int Suppressed;
        public int Passed;
        public readonly List<string> Log = [];

        public void Open(int center)
        {
            WindowOpen = true;
            WindowCenter = center;
            WindowChanged = false;
        }

        public void Close() => WindowOpen = false;

        public void Reset()
        {
            _ctx.Clear();
            WindowOpen = false;
        }

        public void Changed(string prop, object? value)
        {
            bool maui;
            string why;
            if (_ctx.Count > 0)
            {
                var top = _ctx[^1];
                maui = top.Mapping && top.Frame.Maui;
                why = top.Mapping ? $"inside the mapping of {top.Frame.Prop} ({(top.Frame.Maui ? "MAUI's" : "the app's")})" : $"during {top.Frame.Prop}'s events (app code)";
            }
            else if (WindowOpen && !WindowChanged)
            {
                WindowChanged = true;
                maui = prop == nameof(MauiCarouselView.Position) && value is int p && p == WindowCenter;
                why = maui ? "MAUI's derived centre in its Scrolled" : "the first change in the window, not the derived centre";
            }
            else
            {
                maui = false;
                why = "top level";
            }
            _ctx.Add((false, new Frame(prop, value, maui)));
            Log.Add($"{prop}={value}: {(maui ? "MAUI" : "app")} ({why})");
        }

        /// <summary>A mapping starts: closes the innermost pending frame of its property (dropping stale ones above it).</summary>
        public bool Begin(string prop, object? current)
        {
            Frame? frame = null;
            for (var i = _ctx.Count - 1; i >= 0; i--)
            {
                if (!_ctx[i].Mapping && _ctx[i].Frame.Prop == prop)
                {
                    frame = _ctx[i].Frame;
                    _ctx.RemoveRange(i, _ctx.Count - i);
                    break;
                }
            }
            frame ??= new Frame(prop, current, false);
            _ctx.Add((true, frame));
            var skip = prop == nameof(MauiCarouselView.CurrentItem) && frame.Maui && Equals(current, frame.Value);
            if (skip) Suppressed++;
            else Passed++;
            Log.Add($"map {prop}={current}: {(skip ? "skipped" : "passed")}");
            return skip;
        }

        public void End()
        {
            for (var i = _ctx.Count - 1; i >= 0; i--)
            {
                if (_ctx[i].Mapping)
                {
                    _ctx.RemoveRange(i, _ctx.Count - i);
                    return;
                }
            }
        }
    }

    private sealed class WinGuardedCarousel : MauiCarouselView
    {
        public readonly WinAnswerGuard Guard = new();
        private EventHandler<ItemsViewScrolledEventArgs>? _opener;

        public WinGuardedCarousel()
        {
            PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == PositionProperty.PropertyName) Guard.Changed(e.PropertyName, Position);
                else if (e.PropertyName == CurrentItemProperty.PropertyName) Guard.Changed(e.PropertyName, CurrentItem);
            };
            _opener = (_, e) => Guard.Open(e.CenterItemIndex);
            // Just before MAUI's own Scrolled handler, which it subscribes in ConnectHandler: re-subscribed at HandlerChanging.
            HandlerChanging += (_, _) =>
            {
                Scrolled -= _opener;
                Scrolled += _opener;
            };
            HandlerChanged += (_, _) =>
            {
                Scrolled -= CloseWindow;
                Scrolled += CloseWindow;
            };
        }

        private void CloseWindow(object? sender, ItemsViewScrolledEventArgs e) => Guard.Close();
    }

    private static bool s_winGuardInstalled;

    private static void WinInstallGuard()
    {
        if (s_winGuardInstalled) return;
        s_winGuardInstalled = true;
        foreach (var key in new[] { MauiCarouselView.PositionProperty.PropertyName, MauiCarouselView.CurrentItemProperty.PropertyName })
        {
            Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler.Mapper.ModifyMapping(key, (handler, view, previous) =>
            {
                if (view is not WinGuardedCarousel g)
                {
                    previous?.Invoke(handler, view);
                    return;
                }
                var skip = g.Guard.Begin(key, key == MauiCarouselView.PositionProperty.PropertyName ? g.Position : g.CurrentItem);
                try
                {
                    if (!skip) previous?.Invoke(handler, view);
                }
                finally
                {
                    g.Guard.End();
                }
            });
        }
    }

    private static async Task WinAnswerGuardProbe(FixtureContext c)
    {
        WinInstallGuard();
        async Task<(WinGuardedCarousel View, WinCarTrace Trace)> Show(int position, Action<WinGuardedCarousel>? beforeConnect = null)
        {
            c.Unmount();
            var view = new WinGuardedCarousel { ItemsSource = new ObservableCollection<string>(WPages) };
            WinShape(view, false, 0, 0);
            view.Position = position;
            beforeConnect?.Invoke(view);
            var trace = new WinCarTrace(view);
            c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = "W65" }, view } });
            await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true } && WinUITree.Walk((W.DependencyObject)view.Handler.PlatformView).OfType<WC.ScrollViewer>().Any(), "the carousel to load", 10000);
            trace.Attach();
            await trace.Frames(800, untilRest: true);
            // Start at the given item (MAUI's load is what it is; W52).
            trace.Scroller!.ChangeView(trace.OffsetOf(position), null, null, true);
            await trace.Frames(600, untilRest: true);
            view.Guard.Log.Clear();
            view.Guard.Suppressed = view.Guard.Passed = 0;
            trace.Restart();
            return (view, trace);
        }

        async Task Report(string row, string what, WinGuardedCarousel view, WinCarTrace t, string expected)
        {
            var frames = await t.Frames(1800, untilRest: false);
            var end = t.Shown();
            var ok = end is { } e && e.Text == expected && Math.Abs(e.Delta) < 1;
            WNote(row, $"{what}: {(ok ? "right" : "WRONG")} (expected {expected}, rests {end?.Text}@{end?.Delta:0.#}); guard skipped {view.Guard.Suppressed}, passed {view.Guard.Passed}; guard log [{string.Join("; ", view.Guard.Log)}]; frames [{frames}]; events [{t.Drain()}]; {t.Signals()}; {t.State()}");
        }

        // 65.1 Refused: MAUI's own answering scroll. A port-like animated ChangeView 0 → 3; without a guard it lands on 1 (W53.1).
        {
            var (view, t) = await Show(0);
            t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(3), null, null, false));
            await Report("W65.1", "a ChangeView 0 → 3 (MAUI's answering scroll must be skipped)", view, t, "p3");
        }
        // 65.2 Accepted: an app Scrolled handler subscribed before the handler connects (before the opener) writes Position = 4.
        {
            var fired = false;
            WinGuardedCarousel? target = null;
            var (view, t) = await Show(0, v =>
            {
                target = v;
                v.Scrolled += (_, e) =>
                {
                    if (fired || e.CenterItemIndex < 1) return;
                    fired = true;
                    v.Position = 4;
                };
            });
            t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(2), null, null, false));
            await Report("W65.2", "an app Scrolled handler (before MAUI's) writes Position = 4 during a scroll toward 2", view, t, "p4");
        }
        // 65.3 Accepted: an app PositionChanged handler, nested in MAUI's derived write, writes Position = 4.
        {
            var (view, t) = await Show(0);
            var fired = false;
            view.PositionChanged += (_, e) =>
            {
                if (fired || e.CurrentPosition == 4) return;
                fired = true;
                view.Position = 4;
            };
            t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(2), null, null, false));
            await Report("W65.3", "an app PositionChanged handler nested in MAUI's write sets Position = 4 (scroll toward 2)", view, t, "p4");
        }
        // 65.4 Accepted: an app CurrentItemChanged handler, nested in MAUI's mapping of its own write, sets CurrentItem = p4.
        {
            var (view, t) = await Show(0);
            var fired = false;
            view.CurrentItemChanged += (_, e) =>
            {
                if (fired || Equals(e.CurrentItem, "p4")) return;
                fired = true;
                view.CurrentItem = "p4";
            };
            t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(2), null, null, false));
            await Report("W65.4", "an app CurrentItemChanged handler nested in MAUI's mapping sets CurrentItem = p4 (scroll toward 2)", view, t, "p4");
        }
        // 65.5 Accepted: an exception from an app handler nested in MAUI's dispatch, caught up the stack, then same-turn commands.
        foreach (var (sub, command, expected) in new (string, Action<WinGuardedCarousel>, string)[]
        {
            ("5a", v => v.Position = 4, "p4"),
            ("5b", v => v.CurrentItem = "p2", "p2"),
            ("5c", v => { v.Position = 3; v.Position = 2; }, "p2"),
        })
        {
            var (view, t) = await Show(0);
            var thrown = false;
            view.PositionChanged += (_, _) =>
            {
                if (thrown) return;
                thrown = true;
                throw new InvalidOperationException("an app handler failing inside MAUI's dispatch");
            };
            string caught;
            try
            {
                // MAUI's own Scrolled path, entered synchronously from app code: it derives centre 2 and writes Position = 2.
                view.SendScrolled(new ItemsViewScrolledEventArgs { CenterItemIndex = 2, FirstVisibleItemIndex = 2, LastVisibleItemIndex = 2 });
                caught = "nothing thrown";
            }
            catch (InvalidOperationException ex)
            {
                caught = $"caught '{ex.Message}'";
            }
            t.Add($"{caught}; MAUI Position {view.Position}, CurrentItem {view.CurrentItem}; window open {view.Guard.WindowOpen}");
            command(view);
            await Report($"W65.{sub}", $"an exception in MAUI's dispatch, caught; then in the same turn the command (expected {expected})", view, t, expected);
        }
        // 65.6 Accepted: an app Scrolled handler subscribed after the handler connected (after the closer) writes Position = 4.
        {
            var (view, t) = await Show(0);
            var fired = false;
            view.Scrolled += (_, e) =>
            {
                if (fired || e.CenterItemIndex < 1) return;
                fired = true;
                view.Position = 4;
            };
            t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(2), null, null, false));
            await Report("W65.6", "an app Scrolled handler subscribed after connecting writes Position = 4 during a scroll toward 2", view, t, "p4");
        }
        // 65.7 Accepted: a plain ref write from app code at rest (no dispatch at all).
        {
            var (view, t) = await Show(0);
            view.Position = 3;
            await Report("W65.7", "a ref Position = 3 at rest", view, t, "p3");
        }
        // 65.8 The order the guard relies on: notification, events, mapping (logged by the guard for one write).
        {
            var (view, t) = await Show(0);
            var order = new List<string>();
            view.PropertyChanged += (_, e) => { if (e.PropertyName == "Position") order.Add("INotifyPropertyChanged"); };
            view.PositionChanged += (_, _) => order.Add($"PositionChanged (guard frames open: {view.Guard.Log.Count})");
            view.Position = 1;
            order.Add($"after the setter: guard log [{string.Join("; ", view.Guard.Log)}]");
            await Report("W65.8", $"the order of one write: {string.Join(" → ", order)}", view, t, "p1");
        }
        Check(s_winGuardInstalled, "the guard's mapping is installed (positive control)");
    }
    // ── W66: placement by container index, the list hidden until the declared item's content is bound ─────────

    private static async Task WinHiddenPlacement(FixtureContext c)
    {
        var cases = new List<(bool Loop, int Position, double Peek)>();
        foreach (var peek in new[] { 0d, 40d })
        {
            foreach (var position in new[] { 0, 1, 3, 4 }) cases.Add((true, position, peek));
            foreach (var position in new[] { 0, 3, 4 }) cases.Add((false, position, peek));
        }
        var summary = new List<string>();
        foreach (var (loop, position, peek) in cases)
        {
            c.Unmount();
            var view = WinCarouselOf(new(WPages), position, loop, peek, 0, quiet: true);
            var trace = new WinCarTrace(view);
            ((WinQuietCarousel)view).QuietWhen = () => trace.InScrolled || trace.InWrite || !trace.Ready;
            var expected = WPages[position];
            var frames = new List<string>();
            var log = new List<string>();
            var jumps = 0;
            var revealed = false;
            var hiddenFrames = 0;
            var done = false;
            WC.ScrollViewer? sv = null;

            // Placement by the container's index (never its content, which a recycled container shows stale for a frame,
            // W64): the declared index × pitch when not looping, else from the centred container's virtual index, the shorter
            // way round; revealed once the centred container is the declared item, centred, with its content bound.
            void Step(string why)
            {
                if (revealed || sv is not { } s) return;
                if (trace.Shown() is not { } shown) return;
                var n = WPages.Length;
                if (shown.Item == position && Math.Abs(shown.Delta) < 1)
                {
                    if (shown.Text != expected) { log.Add($"{why}: index right, content '{shown.Text}' not bound yet"); return; }
                    s.Opacity = 1;
                    revealed = true;
                    log.Add($"{why}: revealed at {trace.Ms}ms after {jumps} jumps");
                    return;
                }
                if (jumps >= 3) return;
                var delta = position - shown.Item;
                if (loop)
                {
                    delta = ((delta % n) + n) % n;
                    if (delta > n / 2) delta -= n;
                }
                var target = s.HorizontalOffset + delta * shown.Pitch + shown.Delta;
                trace.Write(() => s.ChangeView(target, null, null, true));
                jumps++;
                log.Add($"{why}: index {shown.Item} [{shown.Virtual}]@{shown.Delta:0.#} → {target:0.#}");
            }

            EventHandler<object> rendering = (_, _) =>
            {
                if (done) return;
                trace.Frame++;
                if (view.Handler?.PlatformView is WC.ListViewBase l && WinUITree.Walk(l).OfType<WC.ScrollViewer>().FirstOrDefault() is { } s)
                {
                    trace.Attach();
                    var visible = s.Opacity > 0;
                    if (!visible) hiddenFrames++;
                    var now = (visible ? "" : "(hidden) ") + trace.Sample();
                    if (frames.Count == 0 || !frames[^1].EndsWith(now, StringComparison.Ordinal)) frames.Add($"f{trace.Frame} {now}");
                }
            };
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += rendering;
            view.HandlerChanged += (_, _) =>
            {
                if (view.Handler?.PlatformView is not WC.ListViewBase list) return;
                list.Loaded += (_, _) =>
                {
                    var found = WinUITree.Walk(list).OfType<WC.ScrollViewer>().FirstOrDefault();
                    if (found is null) { log.Add("no scroll viewer at the list's Loaded"); return; }
                    sv = found;
                    void Placed()
                    {
                        found.Opacity = 0;
                        if (!loop)
                        {
                            var pitch = found.ViewportWidth - view.PeekAreaInsets.Left - view.PeekAreaInsets.Right;
                            trace.Write(() => found.ChangeView(position * pitch, null, null, true));
                            log.Add($"scroll viewer loaded at {trace.Ms}ms: hidden, absolute jump to {position * pitch:0.#}");
                        }
                        else log.Add($"scroll viewer loaded at {trace.Ms}ms: hidden");
                    }
                    if (found.IsLoaded) Placed();
                    else found.Loaded += (_, _) => Placed();
                    list.LayoutUpdated += (_, _) => Step("LayoutUpdated");
                };
            };
            c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = "W66" }, view } });
            await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the carousel to load", 10000);
            for (var i = 0; i < 60 && !revealed; i++) await CarouselPlatform.NextFrame();
            await Task.Delay(500);
            done = true;
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= rendering;
            if (!revealed && sv is { } still) still.Opacity = 1;
            trace.Ready = true;
            var visibleFrames = frames.Where(f => !f.Contains("(hidden)", StringComparison.Ordinal)).ToList();
            var wrong = visibleFrames.Where(f => !f.Contains($" {expected}:", StringComparison.Ordinal)).ToList();
            var end = trace.Shown();
            var ok = revealed && end is { } e && e.Text == expected && Math.Abs(e.Delta) < 1;
            summary.Add($"{(loop ? "loop" : "no loop")} {position} peek {peek}: {(ok ? "right" : $"WRONG (revealed {revealed}, {end?.Text}@{end?.Delta:0.#})")}, visible frames with another item {wrong.Count}, hidden frames {hiddenFrames}, jumps {jumps}");
            WNote("W66", $"{(loop ? "loop" : "no loop")} | Position {position} | peek {peek}: {(ok ? "right" : "WRONG")}; visible frames with another item {wrong.Count} [{string.Join(" ", wrong)}]; hidden frames {hiddenFrames}; log [{string.Join("; ", log)}]; frames [{string.Join(" ", frames)}]; {(trace.Scroller is null ? "" : trace.State())}");
        }
        WNote("W66.summary", string.Join(" | ", summary));
        Check(summary.Count == cases.Count, "every case ran (positive control)");
    }
#endif
}
