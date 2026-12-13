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
        new("Characterize_Win_W67_IndependentPrediction", WinIndependentPrediction, 420, OnDemand: true),
        new("Characterize_Win_W68_Isolation", WinIsolation, 300, OnDemand: true),
        new("Characterize_Win_W69_PublicationAndUia", WinPublicationAndUia, 420, OnDemand: true),
    ];

#if !WINDOWS
    private static Task WinLoopPlacement(FixtureContext c) => WinOnly();
    private static Task WinAnswerGuardProbe(FixtureContext c) => WinOnly();
    private static Task WinHiddenPlacement(FixtureContext c) => WinOnly();
    private static Task WinIndependentPrediction(FixtureContext c) => WinOnly();
    private static Task WinIsolation(FixtureContext c) => WinOnly();
    private static Task WinPublicationAndUia(FixtureContext c) => WinOnly();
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
    // ── W67: MAUI's Scrolled answer predicted independently; its collection and load answers left alone ─────────

    /// <summary>
    /// Revision 7's guard, prototyped: the first Scrolled subscriber (made at construction, before anyone else can see the
    /// view) reads the centre MAUI computed from the panel's visible range before raising the event; while that dispatch
    /// runs, a CurrentItem mapping whose value is the item at that centre is skipped, whoever wrote it. Nothing else is
    /// skipped: not MAUI's collection-change or load answers, not any other value.
    /// </summary>
    private sealed class WinPredictedCarousel : MauiCarouselView
    {
        public int? Predicted;
        public bool Scope;
        public int Skipped;
        public int Passed;
        public int PositionWritesInScope;
        public int PositionWritesInScopeNotPredicted;
        public readonly List<string> Log = [];

        public WinPredictedCarousel()
        {
            Scrolled += (_, e) =>
            {
                Scope = true;
                Predicted = e.CenterItemIndex;
                Dispatcher.Dispatch(() => { Scope = false; Predicted = null; });
            };
            HandlerChanged += (_, _) =>
            {
                Scrolled -= Close;
                Scrolled += Close;
            };
            PropertyChanged += (_, e) =>
            {
                if (!Scope || e.PropertyName != PositionProperty.PropertyName) return;
                PositionWritesInScope++;
                if (Position != Predicted) { PositionWritesInScopeNotPredicted++; Log.Add($"Position {Position} in scope, predicted {Predicted}"); }
            };
        }

        private void Close(object? sender, ItemsViewScrolledEventArgs e) => Scope = false;

        public bool Skip(object? current)
        {
            var skip = Scope && Predicted is int c && c >= 0 && ItemsSource is System.Collections.IList l && c < l.Count && Equals(l[c], current);
            if (skip) Skipped++;
            else Passed++;
            Log.Add($"map CurrentItem={current}: {(skip ? "skipped" : "passed")} (scope {Scope}, predicted {Predicted})");
            return skip;
        }
    }

    private static bool s_winPredictedInstalled;

    private static void WinInstallPredicted()
    {
        if (s_winPredictedInstalled) return;
        s_winPredictedInstalled = true;
        Microsoft.Maui.Controls.Handlers.Items.CarouselViewHandler.Mapper.ModifyMapping(MauiCarouselView.CurrentItemProperty.PropertyName, (handler, view, previous) =>
        {
            if (view is WinPredictedCarousel p && p.Skip(p.CurrentItem)) return;
            previous?.Invoke(handler, view);
        });
    }

    private static async Task<(WinPredictedCarousel View, WinCarTrace Trace)> WinShowPredicted(FixtureContext c, ObservableCollection<string> items, int position,
        Action<WinPredictedCarousel>? beforeShow = null, bool settleTo = true)
    {
        WinInstallPredicted();
        c.Unmount();
        var view = new WinPredictedCarousel { ItemsSource = items };
        WinShape(view, false, 0, 0);
        view.Position = position;
        beforeShow?.Invoke(view);
        var trace = new WinCarTrace(view);
        c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = "W67" }, view } });
        await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true } && WinUITree.Walk((W.DependencyObject)view.Handler.PlatformView).OfType<WC.ScrollViewer>().Any(), "the carousel to load", 10000);
        trace.Attach();
        await trace.Frames(900, untilRest: true);
        if (settleTo)
        {
            trace.Scroller!.ChangeView(trace.OffsetOf(position), null, null, true);
            await trace.Frames(700, untilRest: true);
        }
        view.Log.Clear();
        view.Skipped = view.Passed = view.PositionWritesInScope = view.PositionWritesInScopeNotPredicted = 0;
        trace.Restart();
        return (view, trace);
    }

    private static async Task WinIndependentPrediction(FixtureContext c)
    {
        async Task Report(string row, string what, WinPredictedCarousel view, WinCarTrace t, string expected, int ms = 1800)
        {
            var frames = await t.Frames(ms);
            var end = t.Shown();
            var ok = end is { } e && e.Text == expected && Math.Abs(e.Delta) < 1;
            WNote(row, $"{what}: {(ok ? "right" : "WRONG")} (expected {expected}, rests {end?.Text}@{end?.Delta:0.#}); skipped {view.Skipped}, passed {view.Passed}; Position writes in scope {view.PositionWritesInScope}, not the prediction {view.PositionWritesInScopeNotPredicted}; log [{string.Join("; ", view.Log.Take(40))}]; frames [{frames}]; events [{t.Drain()}]; {t.Signals()}; {t.State()}");
        }

        // 67.1 Refused: MAUI's answers during a programmatic scroll; every MAUI Position write in scope equals the prediction.
        {
            var (view, t) = await WinShowPredicted(c, new(WPages), 0);
            t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(3), null, null, false));
            await Report("W67.1", "ChangeView 0 → 3 (MAUI's answers skipped by the independent prediction)", view, t, "p3");
            t.Restart();
            view.Log.Clear();
            t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(0), null, null, false));
            await Report("W67.1b", "ChangeView 3 → 0", view, t, "p0");
        }
        // 67.2 An app Scrolled handler installed from HandlerChanging (after Reactor's first subscriber, before MAUI's): a different
        // value (kept) and the predicted value (R3).
        foreach (var (sub, equal) in new[] { ("2a", false), ("2b", true) })
        {
            var fired = false;
            var (view, t) = await WinShowPredicted(c, new(WPages), 0, v =>
            {
                v.HandlerChanging += (_, _) =>
                {
                    v.Scrolled += (_, e) =>
                    {
                        if (fired || e.CenterItemIndex < 1 || v.Handler is null) return;
                        fired = true;
                        v.Position = equal ? e.CenterItemIndex : 4;
                        v.Log.Add($"app wrote Position {v.Position} from its Scrolled (centre {e.CenterItemIndex})");
                    };
                };
            });
            t.Write(() => t.Scroller!.ChangeView(t.OffsetOf(2), null, null, false));
            await Report($"W67.{sub}", equal ? "an app Scrolled handler from HandlerChanging writes the predicted centre during a scroll 0 → 2 (R3)" : "an app Scrolled handler from HandlerChanging writes Position = 4 during a scroll 0 → 2", view, t, equal ? "p2" : "p4");
        }
        // 67.3 An app CollectionChanged subscriber on ItemsSource registered before MAUI's: it writes a different item, or the item
        // MAUI's handler then writes. Publication answers aren't skipped at all in this prototype.
        foreach (var (sub, same) in new[] { ("3a", false), ("3b", true) })
        {
            var items = new ObservableCollection<string>(WPages);
            WinPredictedCarousel? holder = null;
            var fired = false;
            items.CollectionChanged += (_, _) =>
            {
                if (fired || holder is null) return;
                fired = true;
                holder.CurrentItem = same ? "p3" : "p4";
                holder.Log.Add($"app wrote CurrentItem {holder.CurrentItem} from CollectionChanged");
            };
            var (view, t) = await WinShowPredicted(c, items, 2);
            view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
            holder = view;
            // Remove the current item (p2): MAUI's answer under KeepScrollOffset writes the item now at 2 (p3).
            t.Write(() => items.RemoveAt(2));
            await Report($"W67.{sub}", same ? "an app CollectionChanged subscriber (before MAUI's) writes CurrentItem p3, the item MAUI then writes" : "an app CollectionChanged subscriber (before MAUI's) writes CurrentItem p4", view, t, same ? "p3" : "p4");
        }
        // 67.4 The seven items cases with KeepScrollOffset, MAUI's collection answer left alone, a jump at the barrier only.
        var cases = new (string Name, int At, string[] Items, int Declared)[]
        {
            ("remove the current", 2, ["p0", "p1", "p3", "p4"], 2),
            ("remove an earlier", 3, ["p1", "p2", "p3", "p4"], 2),
            ("insert before", 2, ["new", "p0", "p1", "p2", "p3", "p4"], 3),
            ("shrink below", 4, ["p0", "p1", "p2"], 2),
            ("move the current", 2, ["p2", "p0", "p1", "p3", "p4"], 0),
            ("append", 2, ["p0", "p1", "p2", "p3", "p4", "new"], 2),
            ("replace all", 3, ["y0", "y1", "y2"], 1),
        };
        var summary = new List<string>();
        foreach (var (name, at, next, declared) in cases)
        {
            var items = new ObservableCollection<string>(WPages);
            var (view, t) = await WinShowPredicted(c, items, at);
            view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
            var expected = next[declared];
            var writes = new List<string>();
            view.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == "CurrentItem") writes.Add($"CurrentItem={view.CurrentItem}");
                if (e.PropertyName == "Position") writes.Add($"Position={view.Position}");
            };
            t.Write(() => WinSyncLikeReactor(items, next));
            var queued = new TaskCompletionSource();
            t.List.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => queued.TrySetResult());
            await queued.Task;
            var sv = t.Scroller!;
            var quiet = 0;
            var last = "";
            var events = t.Events.Count;
            var during = new List<string>();
            for (var i = 0; i < 120 && quiet < 2; i++)
            {
                t.ViewChangingInFrame = 0;
                await CarouselPlatform.NextFrame();
                t.Frame++;
                var sample = t.Sample();
                during.Add(sample);
                quiet = sample == last && t.Events.Count == events && !t.Intermediate && t.ViewChangingInFrame == 0 ? quiet + 1 : 0;
                last = sample;
                events = t.Events.Count;
            }
            if (t.Shown() is not { } b || b.Text != expected || Math.Abs(b.Delta) >= 1) t.Write(() => sv.ChangeView(t.OffsetOf(declared), null, null, true));
            var frames = await t.Frames(700);
            var end = t.Shown();
            var ok = end is { } e && e.Text == expected && Math.Abs(e.Delta) < 1;
            var seen = during.Concat(frames.Split(' ')).Select(f => f.Split(':')[0]).Distinct().ToList();
            var flashedFirst = expected != next[0] && seen.Contains(next[0]);
            summary.Add($"{name}: {(ok ? "right" : $"WRONG ({end?.Text}@{end?.Delta:0.#})")}{(flashedFirst ? ", showed the first item" : "")}");
            WNote("W67.4", $"{name} (declared {expected}): {(ok ? "right" : "WRONG")}; MAUI's writes [{string.Join(", ", writes)}]; until the barrier [{string.Join(" ", during)}]; after [{frames}]; skipped {view.Skipped}, passed {view.Passed}; events [{t.Drain()}]; {t.State()}");
        }
        WNote("W67.4.summary", string.Join(" | ", summary));
        // 67.5 Placement (W66's) with MAUI's load answer left alone: does MAUI's own asynchronous initial scroll disturb it?
        var placements = new List<string>();
        foreach (var (loop, position, peek) in new[] { (false, 3, 0d), (false, 4, 40d), (true, 3, 0d), (true, 4, 40d), (false, 1, 0d) })
        {
            WinInstallPredicted();
            c.Unmount();
            var view = new WinPredictedCarousel { ItemsSource = new ObservableCollection<string>(WPages) };
            WinShape(view, loop, peek, 0);
            view.Position = position;
            var trace = new WinCarTrace(view);
            var expected = WPages[position];
            var frames = new List<string>();
            var log = new List<string>();
            var jumps = 0;
            var revealed = false;
            var done = false;
            WC.ScrollViewer? sv = null;
            void Step()
            {
                // The LayoutUpdated handler outlives the case: after the unmount trace.Shown() threw inside a WinUI event,
                // a stowed exception that ended the process (0xC000027B, R6). The fixture's fault, not the carousel's.
                if (done || revealed || sv is not { } s || trace.Shown() is not { } shown) return;
                if (shown.Item == position && Math.Abs(shown.Delta) < 1)
                {
                    if (shown.Text != expected) return;
                    s.Opacity = 1;
                    revealed = true;
                    log.Add($"revealed at {trace.Ms}ms after {jumps} jumps");
                    return;
                }
                if (jumps >= 3) return;
                var n = WPages.Length;
                var delta = position - shown.Item;
                if (loop) { delta = ((delta % n) + n) % n; if (delta > n / 2) delta -= n; }
                var target = s.HorizontalOffset + delta * shown.Pitch + shown.Delta;
                trace.Write(() => s.ChangeView(target, null, null, true));
                jumps++;
                log.Add($"index {shown.Item}@{shown.Delta:0.#} → {target:0.#}");
            }
            EventHandler<object> rendering = (_, _) =>
            {
                if (done) return;
                trace.Frame++;
                if (view.Handler?.PlatformView is WC.ListViewBase l && WinUITree.Walk(l).OfType<WC.ScrollViewer>().FirstOrDefault() is { } s)
                {
                    trace.Attach();
                    var now = (s.Opacity > 0 ? "" : "(hidden) ") + trace.Sample();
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
                    if (found is null) return;
                    sv = found;
                    void Placed()
                    {
                        found.Opacity = 0;
                        if (!loop)
                        {
                            var pitch = found.ViewportWidth - view.PeekAreaInsets.Left - view.PeekAreaInsets.Right;
                            trace.Write(() => found.ChangeView(position * pitch, null, null, true));
                        }
                    }
                    if (found.IsLoaded) Placed();
                    else found.Loaded += (_, _) => Placed();
                    list.LayoutUpdated += (_, _) => Step();
                };
            };
            c.ShowNative(new VerticalStackLayout { Children = { new CLabel { Text = "W67" }, view } });
            await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the carousel to load", 10000);
            for (var i = 0; i < 60 && !revealed; i++) await CarouselPlatform.NextFrame();
            await Task.Delay(1200);
            done = true;
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= rendering;
            if (!revealed && sv is { } still) still.Opacity = 1;
            var wrong = frames.Where(f => !f.Contains("(hidden)", StringComparison.Ordinal) && !f.Contains($" {expected}:", StringComparison.Ordinal)).ToList();
            var end = trace.Shown();
            var ok = revealed && end is { } e && e.Text == expected && Math.Abs(e.Delta) < 1;
            placements.Add($"{(loop ? "loop" : "no loop")} {position} peek {peek}: {(ok ? "right" : $"WRONG ({end?.Text}@{end?.Delta:0.#}, revealed {revealed})")}, visible wrong {wrong.Count}");
            WNote("W67.5", $"{(loop ? "loop" : "no loop")} | Position {position} | peek {peek}, MAUI's load answer allowed: {(ok ? "right" : "WRONG")}; visible frames with another item {wrong.Count} [{string.Join(" ", wrong)}]; log [{string.Join("; ", log)}]; frames [{string.Join(" ", frames)}]; events [{trace.Drain()}]; {(trace.Scroller is null ? "" : trace.State())}");
        }
        WNote("W67.5.summary", string.Join(" | ", placements));
        Check(s_winPredictedInstalled, "the prediction's mapping is installed (positive control)");
    }

    // ── W68: isolating the hidden list: hit testing, keyboard focus, UI Automation ─────────────────────────

    private static async Task WinIsolation(FixtureContext c)
    {
        var before = new Button { Text = "before", AutomationId = "w68-before" };
        var after = new Button { Text = "after", AutomationId = "w68-after" };
        var view = WinCarouselOf(new(WPages), 1, false, 40, 0);
        var trace = new WinCarTrace(view);
        c.ShowNative(new VerticalStackLayout { Children = { before, view, after } });
        await c.WaitFor(() => view.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true } && after.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the page to load", 10000);
        trace.Attach();
        await trace.Frames(800, untilRest: true);
        var list = trace.List;
        var sv = trace.Scroller!;
        var root = WinIx.Root(view);

        string Describe(object? o) => o switch
        {
            null => "nothing",
            WC.Button b => $"Button '{b.Content}'",
            W.FrameworkElement fe when WinHit.IsWithin(fe, list) => $"{fe.GetType().Name} inside the carousel",
            W.FrameworkElement fe => fe.GetType().Name,
            _ => o.GetType().Name,
        };

        async Task<string> Tabs()
        {
            var native = (WC.Button)before.Handler!.PlatformView!;
            native.Focus(W.FocusState.Keyboard);
            await Task.Delay(150);
            var path = new List<string> { Describe(W.Input.FocusManager.GetFocusedElement(root.XamlRoot)) };
            for (var i = 0; i < 3; i++)
            {
                await WinInput.Key(0x09);
                await Task.Delay(150);
                path.Add(Describe(W.Input.FocusManager.GetFocusedElement(root.XamlRoot)));
            }
            return string.Join(" → ", path);
        }

        string Uia()
        {
            var rootPeer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(root);
            var listPeer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(list);
            var pending = new Queue<Microsoft.UI.Xaml.Automation.Peers.AutomationPeer>();
            if (rootPeer is not null) pending.Enqueue(rootPeer);
            int items = 0, controlItems = 0, seen = 0;
            var listReached = false;
            while (pending.Count > 0 && seen < 2000)
            {
                var p = pending.Dequeue();
                seen++;
                if (ReferenceEquals(p, listPeer)) listReached = true;
                if (p is Microsoft.UI.Xaml.Automation.Peers.ListViewItemDataAutomationPeer or Microsoft.UI.Xaml.Automation.Peers.ListViewItemAutomationPeer)
                {
                    items++;
                    if (p.IsControlElement()) controlItems++;
                }
                foreach (var child in p.GetChildren() ?? []) pending.Enqueue(child);
            }
            return $"list peer reached {listReached} (control {listPeer?.IsControlElement()}, content {listPeer?.IsContentElement()}, offscreen {listPeer?.IsOffscreen()}); item peers {items} (control elements {controlItems}); list's own children {listPeer?.GetChildren()?.Count}";
        }

        string Hit()
        {
            var top = WinHit.Top(list, new Point(list.ActualWidth / 2, list.ActualHeight / 2));
            return top is null ? "nothing" : $"{top.GetType().Name}{(WinHit.IsWithin(top, list) ? " inside the carousel" : "")}";
        }

        async Task Measure(string row, string what)
        {
            WNote(row, $"{what}: Tab {await Tabs()}; UIA {Uia()}; hit at the centre {Hit()}; sv opacity {sv.Opacity}, hit-test {sv.IsHitTestVisible}, enabled {sv.IsEnabled}, list view {W.Automation.AutomationProperties.GetAccessibilityView(list)}, sv view {W.Automation.AutomationProperties.GetAccessibilityView(sv)}");
        }

        void Restore()
        {
            sv.ClearValue(W.UIElement.OpacityProperty);
            sv.ClearValue(W.UIElement.IsHitTestVisibleProperty);
            sv.ClearValue(WC.Control.IsEnabledProperty);
            sv.ClearValue(W.Automation.AutomationProperties.AccessibilityViewProperty);
            list.ClearValue(W.Automation.AutomationProperties.AccessibilityViewProperty);
            sv.ClearValue(WC.Control.TabNavigationProperty);
        }

        await Measure("W68.0", "visible, nothing set (positive control: items reachable)");
        var sets = new (string Sub, string What, Action Apply)[]
        {
            ("1", "sv Opacity 0 only", () => sv.Opacity = 0),
            ("2", "sv Opacity 0, IsHitTestVisible false", () => { sv.Opacity = 0; sv.IsHitTestVisible = false; }),
            ("3", "2 + the list's AccessibilityView Raw", () => { sv.Opacity = 0; sv.IsHitTestVisible = false; W.Automation.AutomationProperties.SetAccessibilityView(list, W.Automation.Peers.AccessibilityView.Raw); }),
            ("4", "2 + the scroll viewer's AccessibilityView Raw", () => { sv.Opacity = 0; sv.IsHitTestVisible = false; W.Automation.AutomationProperties.SetAccessibilityView(sv, W.Automation.Peers.AccessibilityView.Raw); }),
            ("5", "2 + the scroll viewer disabled (IsEnabled false)", () => { sv.Opacity = 0; sv.IsHitTestVisible = false; sv.IsEnabled = false; }),
            ("6", "5 + both AccessibilityView Raw", () => { sv.Opacity = 0; sv.IsHitTestVisible = false; sv.IsEnabled = false; W.Automation.AutomationProperties.SetAccessibilityView(sv, W.Automation.Peers.AccessibilityView.Raw); W.Automation.AutomationProperties.SetAccessibilityView(list, W.Automation.Peers.AccessibilityView.Raw); }),
        };
        foreach (var (sub, what, apply) in sets)
        {
            apply();
            await Task.Delay(100);
            await Measure($"W68.{sub}", what);
            Restore();
            await Task.Delay(100);
            await Measure($"W68.{sub}r", "restored (ClearValue)");
        }
        Check(Uia().Contains("item peers", StringComparison.Ordinal), "the UIA walk ran (positive control)");
    }
    // ── W69: the publication's barrier before the next frame, MAUI's collection answers left alone; UIA isolation ────

    private static async Task WinPublicationAndUia(FixtureContext c)
    {
        var cases = new (string Name, int At, string[] Items, int Declared)[]
        {
            ("remove the current", 2, ["p0", "p1", "p3", "p4"], 2),
            ("remove an earlier", 3, ["p1", "p2", "p3", "p4"], 2),
            ("insert before", 2, ["new", "p0", "p1", "p2", "p3", "p4"], 3),
            ("shrink below", 4, ["p0", "p1", "p2"], 2),
            ("move the current", 2, ["p2", "p0", "p1", "p3", "p4"], 0),
            ("append", 2, ["p0", "p1", "p2", "p3", "p4", "new"], 2),
            ("replace all", 3, ["y0", "y1", "y2"], 1),
        };
        var summary = new List<string>();
        foreach (var round in new[] { 1, 2 })
        {
            foreach (var (name, at, next, declared) in cases)
            {
                var items = new ObservableCollection<string>(WPages);
                var (view, t) = await WinShowPredicted(c, items, at);
                view.ItemsUpdatingScrollMode = ItemsUpdatingScrollMode.KeepScrollOffset;
                var expected = next[declared];
                var sv = t.Scroller!;
                var log = new List<string>();
                var renderedBefore = new List<string>();
                var frameSeen = false;
                EventHandler<object> rendering = (_, _) => { if (!frameSeen) { frameSeen = true; renderedBefore.Add($"first frame after the change: {t.Sample()}"); } };
                t.Write(() => WinSyncLikeReactor(items, next));
                Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += rendering;
                // The barrier: MAUI's deferred work drained (Low priority), the layout forced, then the declared item projected and
                // the layout forced again, up to three times, all before the next frame if the dispatcher allows.
                var queued = new TaskCompletionSource();
                t.List.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                {
                    log.Add($"drained at {t.Ms}ms, a frame rendered since the change: {frameSeen}");
                    for (var i = 0; i < 3; i++)
                    {
                        t.List.UpdateLayout();
                        if (t.Shown() is { } shown && shown.Item == declared && Math.Abs(shown.Delta) < 1) { log.Add($"at {i}: index right ({shown.Text})"); break; }
                        var target = t.Shown() is { } s2 ? sv.HorizontalOffset + (declared - s2.Item) * s2.Pitch + s2.Delta : declared * sv.ViewportWidth;
                        t.Write(() => sv.ChangeView(target, null, null, true));
                        log.Add($"at {i}: jump to {target:0.#}");
                    }
                    t.List.UpdateLayout();
                    log.Add($"after: {t.Sample()}, a frame rendered by now: {frameSeen}");
                    queued.TrySetResult();
                });
                await queued.Task;
                var frames = await t.Frames(900);
                Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= rendering;
                var end = t.Shown();
                var ok = end is { } e && e.Text == expected && Math.Abs(e.Delta) < 1;
                var seen = frames.Split(' ').Select(f => f.Split(':')[0]).Distinct().ToList();
                var flashedFirst = expected != next[0] && seen.Contains(next[0]);
                var other = seen.Where(x => x != expected && x != "-" && x != "?").ToList();
                summary.Add($"r{round} {name}: {(ok ? "right" : $"WRONG ({end?.Text}@{end?.Delta:0.#})")}{(flashedFirst ? ", showed the first item" : "")}{(other.Count > 0 ? $", other items sampled [{string.Join(",", other)}]" : "")}");
                WNote("W69.1", $"r{round} {name} (declared {expected}): {(ok ? "right" : "WRONG")}; {string.Join("; ", renderedBefore)}; barrier [{string.Join("; ", log)}]; frames [{frames}]; events [{t.Drain()}]; {t.State()}");
            }
        }
        WNote("W69.1.summary", string.Join(" | ", summary));

        // UIA: which isolation removes the carousel's items from the control view while it is hidden, and what restores it.
        c.Unmount();
        var carousel = WinCarouselOf(new(WPages), 1, false, 40, 0);
        var tr = new WinCarTrace(carousel);
        c.ShowNative(new VerticalStackLayout { Children = { new Button { Text = "before" }, carousel } });
        await c.WaitFor(() => carousel.Handler?.PlatformView is W.FrameworkElement { IsLoaded: true }, "the carousel to load", 10000);
        tr.Attach();
        await tr.Frames(800, untilRest: true);
        var list = tr.List;
        var scroller = tr.Scroller!;
        string Items()
        {
            var peer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(list);
            var children = peer?.GetChildren() ?? [];
            var containers = WinUITree.Walk(list).OfType<WC.ListViewItem>().ToList();
            var containerPeers = containers.Select(x => Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(x)).ToList();
            return $"list control {peer?.IsControlElement()}; item peers {children.Count}: control [{string.Join(",", children.Select(p => p.IsControlElement() ? "y" : "n"))}] enabled [{string.Join(",", children.Select(p => p.IsEnabled() ? "y" : "n"))}] keyboard-focusable [{string.Join(",", children.Select(p => p.IsKeyboardFocusable() ? "y" : "n"))}]; container peers control [{string.Join(",", containerPeers.Select(p => p?.IsControlElement() == true ? "y" : "n"))}]";
        }
        var priorList = list.ReadLocalValue(W.Automation.AutomationProperties.AccessibilityViewProperty);
        var priorScroller = scroller.ReadLocalValue(W.Automation.AutomationProperties.AccessibilityViewProperty);
        WNote("W69.2", $"visible: {Items()}; prior local values: list {Describe(priorList)}, scroll viewer {Describe(priorScroller)} (effective {W.Automation.AutomationProperties.GetAccessibilityView(scroller)})");
        W.Automation.AutomationProperties.SetAccessibilityView(list, W.Automation.Peers.AccessibilityView.Raw);
        WNote("W69.2", $"list Raw: {Items()}");
        var containersRaw = WinUITree.Walk(list).OfType<WC.ListViewItem>().ToList();
        foreach (var x in containersRaw) W.Automation.AutomationProperties.SetAccessibilityView(x, W.Automation.Peers.AccessibilityView.Raw);
        WNote("W69.2", $"list and each realized container Raw: {Items()}");
        scroller.IsEnabled = false;
        WNote("W69.2", $"plus the scroll viewer disabled: {Items()}");
        scroller.ClearValue(WC.Control.IsEnabledProperty);
        foreach (var x in containersRaw) x.ClearValue(W.Automation.AutomationProperties.AccessibilityViewProperty);
        Restore(list, priorList);
        WNote("W69.2", $"restored from the recorded priors: {Items()}; scroll viewer view {W.Automation.AutomationProperties.GetAccessibilityView(scroller)}");
        Check(true, "ran");

        static string Describe(object v) => v == W.DependencyProperty.UnsetValue ? "unset" : v?.ToString() ?? "null";
        static void Restore(W.DependencyObject o, object prior)
        {
            if (prior == W.DependencyProperty.UnsetValue) o.ClearValue(W.Automation.AutomationProperties.AccessibilityViewProperty);
            else o.SetValue(W.Automation.AutomationProperties.AccessibilityViewProperty, prior);
        }
    }
#endif
}
