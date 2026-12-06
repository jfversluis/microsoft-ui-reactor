#if REACTOR_INTEROP
using CommunityToolkit.Maui.Alerts;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using Syncfusion.Maui.Toolkit.SegmentedControl;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;

namespace Reactor.Maui.DeviceTests;

// Spec 907 revision 1: X2b (a fresh SfSegmentedControl written only once it has a parent or a handler, with a non-zero
// selection) and T2b (a Snackbar whose anchor is unmounted well before it would expire, with an intact-anchor control).
public static partial class Fixtures
{
    private static IEnumerable<Fixture> InteropRev1LibraryFixtures() =>
    [
        .. new[] { "parent", "handler", "parent-selection-first" }.Select(v => new Fixture($"Characterize_Iop_X2b_CleanWrite [{v}]", c => IopCleanWrite(c, v), 60, OnDemand: true)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_T2b_SnackbarAnchor [{v}]", c => IopSnackbarAnchor(c, v), 90, OnDemand: true)),
    ];

    /// <summary>
    /// X2b: a fresh SfSegmentedControl with nothing set at creation; ItemsSource and SelectedIndex = 2 written in one turn at
    /// its first non-null Parent (or its first handler), in that order or the selection first: exceptions, the events raised
    /// (inside the write or later), and the resulting selection.
    /// </summary>
    private static async Task IopCleanWrite(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
            static List<SfSegmentItem> Items() => [new() { Text = "Light" }, new() { Text = "Dark" }, new() { Text = "System" }];
            SfSegmentedControl? seg = null;
            var result = "not written";
            var phase = "creating";
            c.Show(VStack(Label("x2b").AutomationId("x2b-top"), new ProtoNative(() =>
            {
                var s = seg = new SfSegmentedControl();
                var written = false;
                s.SelectionChanged += (_, e) => events.Add($"SelectionChanged({e.NewIndex}) inWrite {IopInWrite} phase {phase}");
                void Write(string when)
                {
                    if (written) return;
                    written = true;
                    try
                    {
                        IopInWrite = true;
                        if (variant == "parent-selection-first") { s.SelectedIndex = 2; s.ItemsSource = Items(); }
                        else { s.ItemsSource = Items(); s.SelectedIndex = 2; }
                        result = $"clean at {when} (parent {(s.Parent is null ? "null" : "set")}, handler {(s.Handler is null ? "null" : "set")})";
                    }
                    catch (Exception ex)
                    {
                        result = $"{ex.GetType().Name} at {when} in {ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}";
                    }
                    finally { IopInWrite = false; }
                }
                if (variant == "handler") s.HandlerChanged += (_, _) => { if (s.Handler is not null) Write("the first handler"); };
                else s.ParentChanged += (_, _) => { if (s.Parent is not null) Write("the first parent"); };
                phase = "created";
                return s;
            }) { Key = "seg" }), IopRegistry("controls"));
            phase = "Show returned";
            await Loaded<IView>(c, "x2b-top");
            phase = "loaded";
            await c.Settle(1200);
            phase = "settled";
            log.Add($"write: {result}; events [{string.Join(", ", events)}]; SelectedIndex {seg?.SelectedIndex}; segments {(seg?.ItemsSource as System.Collections.IList)?.Count}; size {IopSize(seg)}; unhandled {c.UnhandledErrors.Count}");
            Check(seg is not null, "the control was created");
        }
        finally
        {
            IopDump($"X2b clean write [{variant}]", log);
        }
    }

    /// <summary>
    /// T2b: Snackbars of 10 s anchored to a Reactor label. Control: the anchor intact, still shown at 2.5 s. Case: the anchor
    /// unmounted at 1 s, read at 2.5 s (well before expiry): dismissed, and when.
    /// </summary>
    private static async Task IopSnackbarAnchor(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var events = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        void Shown(object? s, EventArgs e) => events.Add($"Shown@{clock.ElapsedMilliseconds}");
        void Dismissed(object? s, EventArgs e) => events.Add($"Dismissed@{clock.ElapsedMilliseconds}");
        Snackbar.Shown += Shown;
        Snackbar.Dismissed += Dismissed;
        try
        {
            var registry = variant == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();
            Element Tree(bool anchor) => VStack(Label("t2b").AutomationId("t2b-top"), anchor ? Label("anchor").AutomationId("t2b-anchor").Margin(0, 200, 0, 0) : null);
            foreach (var unmount in new[] { false, true })
            {
                c.Show(Tree(true), registry);
                var anchor = await Loaded<IView>(c, "t2b-anchor");
                await c.Settle(300);
                events.Clear();
                clock.Restart();
                var bar = (Snackbar)Snackbar.Make(unmount ? "anchor unmounted at 1 s" : "anchor intact", null, "OK", TimeSpan.FromSeconds(10), anchor: anchor);
                await bar.Show();
                await Task.Delay(Math.Max(0, 1000 - (int)clock.ElapsedMilliseconds));
                var unmountedAt = clock.ElapsedMilliseconds;
                if (unmount) c.Render(Tree(false));
                await Task.Delay(Math.Max(0, 2500 - (int)clock.ElapsedMilliseconds));
                log.Add($"{(unmount ? $"anchor unmounted at {unmountedAt} ms" : "anchor intact (control)")}: at {clock.ElapsedMilliseconds} ms Snackbar.IsShown {Snackbar.IsShown}; events [{string.Join(", ", events)}]; overlays [{IopOverlays(c.Window)}]; unhandled {c.UnhandledErrors.Count}");
                if (Snackbar.IsShown) await bar.Dismiss();
                await c.Settle(800);
                c.Unmount();
                await c.Settle(300);
            }
            Check(log.Count == 2, "both cases ran");
        }
        finally
        {
            Snackbar.Shown -= Shown;
            Snackbar.Dismissed -= Dismissed;
            IopDump($"T2b Snackbar anchor [{variant}]", log);
        }
    }
}
#endif
