#if REACTOR_INTEROP
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Controls.Maps;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using Reactor.Maui.DeviceTests.Wrappers;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;
using Syncfusion.Maui.Toolkit.Charts;
using Syncfusion.Maui.Toolkit.SegmentedControl;
using Syncfusion.Maui.Toolkit.Shimmer;
using Syncfusion.Maui.Toolkit.TextInputLayout;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CEntry = Microsoft.Maui.Controls.Entry;
using CLabel = Microsoft.Maui.Controls.Label;
using Map = Microsoft.Maui.Controls.Maps.Map;

namespace Reactor.Maui.DeviceTests;

// Spec 907 §5.4 (4f-3): the validation set's generated wrappers (InteropWrappers.cs) on the real platforms, in a
// ReactorInterop=true build. Both registries where the wrapper hosts Reactor content or sits in a direct layout. No
// assertion retries; every zero check has its positive control.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> WrapperLibraryFixtures() =>
    [
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Wrappers_Segmented [{v}]", c => WgSegmented(c, v), 120)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Wrappers_TextInputLayout [{v}]", c => WgTextInputLayout(c, v), 90)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Wrappers_Shimmer [{v}]", c => WgShimmer(c, v), 90)),
        new("Wrappers_Chart", WgChart, 120),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Wrappers_Canvas [{v}]", c => WgCanvas(c, v), 90)),
        new("Wrappers_Map", WgMap, 120),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Wrappers_Expander [{v}]", c => WgExpander(c, v), 90)),
        new("Wrappers_Avatar", WgAvatar, 60),
        new("Characterize_Iop_X4b_MapPinMove", IopMapPinMove, 90, OnDemand: true),
        new("Characterize_Iop_X4c_PlainMapPins", IopPlainMapPins, 90, OnDemand: true),
    ];

    /// <summary>A line streamed at once (to the console and the run's TAP file), so a crash shows the last step reached.</summary>
    private static void WgTrace(string line)
    {
        Console.WriteLine($"#   {line}");
        if (Environment.GetEnvironmentVariable("REACTOR_DEVICE_TEST_TAP_FILE") is { Length: > 0 } stream)
            File.AppendAllText(stream, $"#   {line}{Environment.NewLine}");
    }

    private static ElementHandlerRegistry WrapperRegistry(string variant) =>
        variant == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();

    // ── SfSegmentedControl: WG5, WG6, WG11 ─────────────────────────────────────────────────────────────────
    private static readonly List<SfSegmentItem> WgSegments = [new() { Text = "Light" }, new() { Text = "Dark" }, new() { Text = "System" }];

    private sealed class WgSegmentedScreen : Component
    {
        public static readonly List<int?> Changes = [];
        public static Action<int>? Set;
        public static bool Accept = true;

        public override Element Render()
        {
            var (index, setIndex) = UseState(2);
            Set = setIndex;
            return VStack(8, Label($"segmented {index}").AutomationId("wg-seg-top"),
                SegmentedElement.SfSegmentedControl(itemsSource: WgSegments, selectedIndex: index, onSelectedIndexChanged: v =>
                {
                    Changes.Add(v);
                    if (Accept && v is { } i) setIndex(i);
                }).Height(46).AutomationId("wg-seg"));
        }
    }

    /// <summary>
    /// X2's control through its generated wrapper: the items and the selection wait for the first parent (Android throws
    /// otherwise, X2), Reactor's own writes are never reported (iOS raises the event after load, Android inside the write,
    /// X2b), and the user's changes 0 → 1 → 0 are both reported.
    /// </summary>
    private static async Task WgSegmented(FixtureContext c, string variant)
    {
        WgSegmentedScreen.Changes.Clear();
        WgSegmentedScreen.Accept = true;
        c.Show(Component<WgSegmentedScreen>(), WrapperRegistry(variant));
        await Loaded<IView>(c, "wg-seg-top");
        var seg = c.TryFind<SfSegmentedControl>();
        Check(seg is not null, "the generated wrapper mounted an SfSegmentedControl");
        await c.WaitFor(() => seg!.Handler is not null && seg.IsLoaded, "the segmented control to load");
        await c.Settle(1200);
        Equal(3, (seg!.ItemsSource as System.Collections.IList)?.Count ?? 0, "the items, written at the first parent");
        Equal(2, seg.SelectedIndex, "the declared selection, written after the items");
        Check(WgSegmentedScreen.Changes.Count == 0, $"the late echo of Reactor's mount write isn't reported: [{string.Join(", ", WgSegmentedScreen.Changes)}]");

        WgSegmentedScreen.Set!(1);
        await c.WaitFor(() => seg.SelectedIndex == 1, "the app's change to reach the control");
        await c.Settle(800);
        Check(WgSegmentedScreen.Changes.Count == 0, $"Reactor's own write isn't reported, inside the write or after it: [{string.Join(", ", WgSegmentedScreen.Changes)}]");

        // The user (the control's own change, not Reactor's): 1 → 0 → 1 → 0, each reported, including a value Reactor
        // wrote before (no blacklist).
        foreach (var value in new[] { 0, 1, 0 })
        {
            var before = WgSegmentedScreen.Changes.Count;
            seg.SelectedIndex = value;
            await c.WaitFor(() => WgSegmentedScreen.Changes.Count > before, $"the user's change to {value} to be reported");
            await c.Settle(500);
        }
        Check(WgSegmentedScreen.Changes.SequenceEqual([0, 1, 0]), $"the user's changes are each reported once: [{string.Join(", ", WgSegmentedScreen.Changes)}]");
        Equal(0, seg.SelectedIndex, "the accepted selection");

        // A refused change is restored, and the restore's echo isn't reported.
        WgSegmentedScreen.Accept = false;
        WgSegmentedScreen.Changes.Clear();
        seg.SelectedIndex = 2;
        await c.WaitFor(() => WgSegmentedScreen.Changes.Count > 0, "the refused change to be reported");
        await c.WaitFor(() => seg.SelectedIndex == 0, "the refused change to be restored");
        await c.Settle(800);
        Check(WgSegmentedScreen.Changes.SequenceEqual([2]), $"only the user's change is reported: [{string.Join(", ", WgSegmentedScreen.Changes)}]");
    }

    // ── SfTextInputLayout: WG7a ─────────────────────────────────────────────────────────────────────────────
    private sealed class WgTextScreen : Component
    {
        public override Element Render()
        {
            var (text, setText) = UseState("");
            return VStack(8, Label($"typed '{text}'").AutomationId("wg-text-top"),
                TextInputLayoutElement.SfTextInputLayout(hint: "Name", content: Entry(text, setText).AutomationId("wg-text-entry"),
                    leadingView: Label("@").AutomationId("wg-text-leading"), showLeadingView: true).AutomationId("wg-text"));
        }
    }

    /// <summary>X2's oracle: the layout's Text follows an Entry that is its content, which WG7a mounts as a Controls Entry even on the direct registry.</summary>
    private static async Task WgTextInputLayout(FixtureContext c, string variant)
    {
        c.Show(Component<WgTextScreen>(), WrapperRegistry(variant));
        await Loaded<IView>(c, "wg-text-top");
        var layout = c.TryFind<SfTextInputLayout>();
        Check(layout is not null, "the generated wrapper mounted an SfTextInputLayout");
        await c.WaitFor(() => layout!.Handler is not null && layout.Content?.Handler is not null, "the layout and its entry to connect");
        Check(layout!.Content is CEntry, $"the content is the Controls Entry itself, not a host around a direct view: {layout.Content?.GetType().Name}");
        Check(layout.LeadingView is CLabel, $"the leading view is a Controls label: {layout.LeadingView?.GetType().Name}");
        Equal("Name", layout.Hint, "the hint");
        await c.Settle(500);
        Equal("", layout.Text ?? "", "the layout's text before typing (the positive control below changes it)");
        Platform.Type(layout.Content!, "typed");
        await c.WaitFor(() => layout.Text == "typed", "the layout's Text to follow its entry");
        await c.WaitFor(() => c.TryFind<ILabel>(v => v.AutomationId == "wg-text-top")?.Text == "typed 'typed'", "the controlled entry to report the text");
    }

    // ── SfShimmer: two WG7a slots ───────────────────────────────────────────────────────────────────────────
    private static async Task WgShimmer(FixtureContext c, string variant)
    {
        Element Tree(bool active) => VStack(8, Label("shimmer").AutomationId("wg-shimmer-top"),
            ShimmerElement.SfShimmer(isActive: active, content: Label("loaded").AutomationId("wg-shimmer-content"),
                customView: VStack(Label("placeholder"))).Height(60).AutomationId("wg-shimmer"));
        c.Show(Tree(true), WrapperRegistry(variant));
        await Loaded<IView>(c, "wg-shimmer-top");
        var shimmer = c.TryFind<SfShimmer>();
        await c.WaitFor(() => shimmer?.Handler is not null, "the shimmer to connect");
        Check(shimmer!.Content is CLabel { Text: "loaded" }, $"Content is a Controls label: {shimmer.Content?.GetType().Name}");
        Check(shimmer.CustomView is VerticalStackLayout, $"CustomView is a Controls stack (a direct stack's Controls form): {shimmer.CustomView?.GetType().Name}");
        Check(shimmer.IsActive, "IsActive is written");
        c.Render(Tree(false));
        await c.WaitFor(() => !shimmer.IsActive, "IsActive to follow the element");
        await c.Settle(400);
        Check(Platform.Size(shimmer) is { Width: > 0, Height: > 0 }, $"the shimmer is laid out ({Platform.Size(shimmer)})");
    }

    // ── SfCircularChart with DoughnutSeries: WG7c ───────────────────────────────────────────────────────────
    internal sealed record WgSlice(string Name, double Value);

    private static async Task WgChart(FixtureContext c)
    {
        Element Series(string key, double scale = 1) => DoughnutSeriesElement.DoughnutSeries(
            itemsSource: new List<WgSlice> { new($"{key}1", 3 * scale), new($"{key}2", 5 * scale) },
            xBindingPath: nameof(WgSlice.Name), yBindingPath: nameof(WgSlice.Value)) with { Key = key };
        Element Tree(params Element[] series) => VStack(8, Label("chart").AutomationId("wg-chart-top"),
            CircularChartElement.SfCircularChart(series: series).Height(200).AutomationId("wg-chart"));
        c.Show(Tree(Series("a")), MauiHandlers.CreateRegistry());
        await Loaded<IView>(c, "wg-chart-top");
        var chart = c.TryFind<SfCircularChart>();
        await c.WaitFor(() => chart?.Handler is not null, "the chart to connect");
        var collection = chart!.Series;
        Equal(1, collection.Count, "one series");
        var a = collection[0];

        c.Render(Tree(Series("a"), Series("b")));
        await c.Settle(300);
        Equal(2, collection.Count, "a series added");
        var b = collection[1];
        Check(ReferenceEquals(a, collection[0]), "the first series kept");

        c.Render(Tree(Series("b"), Series("a")));
        await c.Settle(300);
        Check(ReferenceEquals(b, collection[0]) && ReferenceEquals(a, collection[1]), "the series moved, the same objects");

        c.Render(Tree(Series("b", scale: 2), Series("a")));
        await c.Settle(300);
        Check(ReferenceEquals(b, collection[0]) && b.ItemsSource is List<WgSlice> { Count: 2 } data && data[0].Value == 6, "the data replaced on the same series");

        c.Render(Tree(Series("a")));
        await c.Settle(300);
        Check(collection.Count == 1 && ReferenceEquals(a, collection[0]), "a series removed");
        Check(ReferenceEquals(collection, chart.Series), "the chart's own collection throughout (never replaced)");
        await c.Settle(500);
        Check(Platform.Size(chart) is { Width: > 0, Height: > 150 }, $"the chart is laid out ({Platform.Size(chart)})");
    }

    // ── SKCanvasView: WG8 inside the draw, XH9 ──────────────────────────────────────────────────────────────
    private static async Task WgCanvas(FixtureContext c, string variant)
    {
        var paints = new List<string>();
        var unsizedPaints = 0;
        Element Tree(double height) => VStack(8, Label("canvas").AutomationId("wg-canvas-top"),
            CanvasElement.SKCanvasView(onPaintSurface: e =>
            {
                e.Surface.Canvas.Clear(SkiaSharp.SKColors.CornflowerBlue);
                paints.Add($"{e.Info.Width}x{e.Info.Height}");
            }).Height(height).AutomationId("wg-canvas"),
            // XH9: without a size request it collapses in a stack and never paints (the documented rule).
            CanvasElement.SKCanvasView(onPaintSurface: _ => unsizedPaints++).AutomationId("wg-canvas-unsized"));
        c.Show(Tree(100), WrapperRegistry(variant));
        await Loaded<IView>(c, "wg-canvas-top");
        await c.WaitFor(() => paints.Count > 0, "PaintSurface to reach the element's callback");
        var first = paints[^1];
        c.Render(Tree(150));
        await c.WaitFor(() => paints.Count > 0 && paints[^1] != first, "a repaint at the new height");
        var sized = paints[^1].Split('x').Select(int.Parse).ToArray();
        var before = first.Split('x').Select(int.Parse).ToArray();
        Check(sized[1] > before[1], $"the surface grew with Reactor's height: {first} → {paints[^1]}");
        await c.Settle(400);
        Equal(0, unsizedPaints, "the unsized canvas collapsed and didn't paint (XH9; the sized one above is the positive control)");
    }

    // ── Map with Pin children: WG7c over a getter-only collection ───────────────────────────────────────────
    private static async Task WgMap(FixtureContext c)
    {
        if (DeviceInfo.Platform == DevicePlatform.Android)
        {
            PendingManual("Wrappers_Map on Android (needs a Google Maps API key; without one the app crashes, X4, decision Q5)");
            throw new SkipException("Android's map needs a Google Maps key; PENDING-MANUAL");
        }
        Element Pin(string label, double lat) => PinElement.Pin(label: label, location: new Location(lat, 4.89)) with { Key = label };
        Element Tree(params Element[] pins) => VStack(Label("map").AutomationId("wg-map-top"),
            MapViewElement.Map(pins: pins).Height(240).AutomationId("wg-map"));
        WgTrace("wg-map: mounting with two pins");
        c.Show(Tree(Pin("Amsterdam", 52.37), Pin("Utrecht", 52.09)), MauiHandlers.CreateRegistry());
        await Loaded<IView>(c, "wg-map-top");
        var map = c.TryFind<Map>();
        await c.WaitFor(() => map?.Handler?.PlatformView is not null, "the map to connect");
        await c.Settle(500);
        WgTrace($"wg-map: connected ({map!.Handler?.PlatformView?.GetType().Name}); pins [{string.Join(", ", map.Pins.Select(p => p.Label))}]");
        var pins = map.Pins;
        Check(pins.Select(p => p.Label).SequenceEqual(["Amsterdam", "Utrecht"]), $"two pins: [{string.Join(", ", pins.Select(p => p.Label))}]");
        var amsterdam = pins[0];
        WgTrace("wg-map: inserting a pin");
        c.Render(Tree(Pin("Amsterdam", 52.37), Pin("Haarlem", 52.38), Pin("Utrecht", 52.09)));
        await c.Settle(500);
        Check(pins.Select(p => p.Label).SequenceEqual(["Amsterdam", "Haarlem", "Utrecht"]) && ReferenceEquals(amsterdam, pins[0]) && ReferenceEquals(pins, map.Pins),
            $"a pin inserted into the map's own collection: [{string.Join(", ", pins.Select(p => p.Label))}]");
        if (DeviceInfo.Platform != DevicePlatform.WinUI)
        {
            WgTrace("wg-map: moving a pin");
            c.Render(Tree(Pin("Utrecht", 52.09), Pin("Haarlem", 52.38), Pin("Amsterdam", 52.37)));
            await c.Settle(500);
            Check(pins.Select(p => p.Label).SequenceEqual(["Utrecht", "Haarlem", "Amsterdam"]) && ReferenceEquals(amsterdam, pins[2]),
                $"a pin added and one moved, the same pin object: [{string.Join(", ", pins.Select(p => p.Label))}]");
            // Review M6: the slot reorders the pins by RemoveAt + Insert (Move = false), so MAUI keeps each pin's Parent
            // (a Move leaves the moved pin's Parent null, X4b).
            Check(pins.All(p => ReferenceEquals(p.Parent, map)), $"every pin's Parent is the map after the reorder: [{string.Join(", ", pins.Select(p => $"{p.Label}:{(p.Parent is null ? "null" : "map")}"))}]");
            WgTrace("wg-map: removing two pins");
            c.Render(Tree(Pin("Haarlem", 52.38)));
            await c.Settle(500);
            WgTrace("wg-map: removed");
            Check(pins.Count == 1 && pins[0].Label == "Haarlem" && ReferenceEquals(pins, map.Pins), "two pins removed from the map's own collection");
            Check(Platform.Size(map) is { Width: > 0, Height: > 200 }, $"the map is laid out ({Platform.Size(map)})");
        }

        // Review H3: the map leaves with its pins, which leave its collection only once MAUI disconnected it (removing a
        // pin from a connected map crashes a Windows app, §9). Each removal records whether the map was still connected.
        var connectedAtRemoval = new List<bool>();
        ((System.Collections.Specialized.INotifyCollectionChanged)pins).CollectionChanged += (_, e) =>
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Remove) connectedAtRemoval.Add(map.Handler is not null);
        };
        var before = pins.Count;
        WgTrace($"wg-map: removing the map ({before} pins)");
        c.Render(VStack(Label("map").AutomationId("wg-map-top")));
        await c.WaitFor(() => pins.Count == 0, "the removed map's pins to leave its collection");
        WgTrace($"wg-map: pins removed, connected at each removal: [{string.Join(", ", connectedAtRemoval)}]");
        Check(connectedAtRemoval.Count == before && connectedAtRemoval.All(connected => !connected),
            $"every pin left after MAUI disconnected the map: [{string.Join(", ", connectedAtRemoval)}]");
        if (DeviceInfo.Platform == DevicePlatform.WinUI)
        {
            // X4b/X4c: plain MAUI's Windows map crashes the app (0xC000027B) when a pin leaves a connected map's Pins, so the
            // reorder and removal steps can't run there (spec 907 §5.5.4, §9; inventoried). Mount, insert and the removal
            // after the disconnect are checked.
            throw new SkipException("MAUI's Windows map crashes the app when a pin is removed from a connected map (plain MAUI, X4c); mount, insert and the removal after disconnect checked");
        }
    }

    /// <summary>
    /// X4c (review M20): plain MAUI, no Reactor root in the window: a connected Map in a plain page; X4b's steps (a pin
    /// inserted in the middle, one removed), then a pin moved by ObservableCollection.Move, each pin's Parent after.
    /// Settles whether X4b's Windows crash and Apple's Parent loss reproduce without Reactor.
    /// </summary>
    private static async Task IopPlainMapPins(FixtureContext c)
    {
        if (DeviceInfo.Platform == DevicePlatform.Android) throw new SkipException("Android's map needs a Google Maps key (X4)");
        var map = new Map { HeightRequest = 240 };
        foreach (var (label, lat) in new[] { ("A", 52.37), ("B", 52.09), ("C", 52.38) })
            map.Pins.Add(new Pin { Label = label, Location = new Location(lat, 4.89) });
        c.ShowNative(new VerticalStackLayout { new Label { Text = "x4c", AutomationId = "x4c-top" }, map });
        await c.WaitFor(() => map.Handler?.PlatformView is not null, "the map to connect");
        await c.Settle(500);
        string State() => string.Join(", ", map.Pins.Select(p => $"{p.Label}(parent {(p.Parent is null ? "null" : "map")})"));
        WgTrace($"x4c: plain page, no Reactor root; connected ({map.Handler?.PlatformView?.GetType().Name}): {State()}");
        // X4b's order: an insert in the middle first.
        WgTrace("x4c: Insert(1, D) next");
        map.Pins.Insert(1, new Pin { Label = "D", Location = new Location(52.16, 4.49) });
        await c.Settle(500);
        WgTrace($"x4c: after Insert(1, D): {State()}");
        WgTrace("x4c: RemoveAt(0) next");
        map.Pins.RemoveAt(0);
        await c.Settle(500);
        WgTrace($"x4c: after RemoveAt(0): {State()}");
        WgTrace("x4c: ObservableCollection.Move(1, 0) next");
        ((System.Collections.ObjectModel.ObservableCollection<Pin>)map.Pins).Move(1, 0);
        await c.Settle(500);
        WgTrace($"x4c: after Move: {State()}");
        Check(map.Handler is not null, "the map is still connected");
    }

    /// <summary>
    /// X4b (4f-3): plain MAUI, no wrapper. A connected Map's pins changed through its own collection, each step streamed (a
    /// crash ends the app): an insert, a move as RemoveAt + Insert, then ObservableCollection.Move; each pin's Parent after.
    /// </summary>
    private static async Task IopMapPinMove(FixtureContext c)
    {
        if (DeviceInfo.Platform == DevicePlatform.Android) throw new SkipException("Android's map needs a Google Maps key (X4)");
        Map? map = null;
        c.Show(VStack(Label("x4b").AutomationId("x4b-top"), XamlHost(() =>
        {
            map = new Map { HeightRequest = 240 };
            map.Pins.Add(new Pin { Label = "A", Location = new Location(52.37, 4.89) });
            map.Pins.Add(new Pin { Label = "B", Location = new Location(52.09, 5.12) });
            return map;
        })), MauiHandlers.CreateRegistry());
        await Loaded<IView>(c, "x4b-top");
        await c.WaitFor(() => map?.Handler?.PlatformView is not null, "the map to connect");
        await c.Settle(500);
        string State() => string.Join(", ", map!.Pins.Select(p => $"{p.Label}(parent {(p.Parent is null ? "null" : "map")})"));
        WgTrace($"x4b: connected ({map!.Handler?.PlatformView?.GetType().Name}): {State()}; Pins is {map.Pins.GetType().Name}");
        map.Pins.Insert(1, new Pin { Label = "C", Location = new Location(52.38, 4.64) });
        await c.Settle(500);
        WgTrace($"x4b: after an insert: {State()}");
        var a = map.Pins[0];
        WgTrace("x4b: RemoveAt(0) next");
        map.Pins.RemoveAt(0);
        await c.Settle(500);
        WgTrace($"x4b: after RemoveAt(0): {State()}; the removed pin's parent {(a.Parent is null ? "null" : "map")}");
        WgTrace("x4b: Insert(2, the removed pin) next");
        map.Pins.Insert(2, a);
        await c.Settle(500);
        WgTrace($"x4b: after a move as RemoveAt + Insert: {State()}");
        WgTrace("x4b: ObservableCollection.Move(2, 0) next");
        ((System.Collections.ObjectModel.ObservableCollection<Pin>)map.Pins).Move(2, 0);
        await c.Settle(800);
        WgTrace($"x4b: after Move: {State()}");
        Check(map.Handler is not null, "the map is still connected");
    }

    // ── Expander: WG7b and a controlled IsExpanded ──────────────────────────────────────────────────────────
    private sealed class WgExpanderScreen : Component
    {
        public static readonly List<bool> Changes = [];
        public static Action<bool>? Set;

        public override Element Render()
        {
            var (expanded, setExpanded) = UseState(false);
            Set = setExpanded;
            return VStack(8, Label($"expanded {expanded}").AutomationId("wg-exp-top"),
                ExpanderElement.Expander(isExpanded: expanded, onIsExpandedChanged: v => { Changes.Add(v); setExpanded(v); },
                    header: Label("header").AutomationId("wg-exp-header"), content: Label("content").AutomationId("wg-exp-content")));
        }
    }

    private static async Task WgExpander(FixtureContext c, string variant)
    {
        WgExpanderScreen.Changes.Clear();
        c.Show(Component<WgExpanderScreen>(), WrapperRegistry(variant));
        await Loaded<IView>(c, "wg-exp-top");
        var expander = c.TryFind<Expander>();
        await c.WaitFor(() => expander?.Handler is not null, "the expander to connect");
        // WG7b: an IView slot takes the view on its own backend; on the direct registry the label stays direct, in a host
        // view (the Expander shows only a View). Displayed: it gets a platform view and a size.
        IView? header = null;
        await c.WaitFor(() => (header = c.TryFind<IView>(v => v.AutomationId == "wg-exp-header" && (variant == "direct" ? v is DirectView : v is CLabel)))
            is { Handler.PlatformView: not null, Frame: { Width: > 0, Height: > 0 } }, "the header to be displayed (a platform view, laid out)");
        Check(variant == "direct" ? expander!.Header is View and not CLabel : ReferenceEquals(expander!.Header, header),
            $"the header on the {variant} registry: {header!.GetType().Name} in {expander.Header?.GetType().Name}");
        Check(!expander.IsExpanded, "collapsed, as declared");
        WgExpanderScreen.Set!(true);
        await c.WaitFor(() => expander.IsExpanded, "the app's expansion to reach the control");
        await c.Settle(500);
        Check(WgExpanderScreen.Changes.Count == 0, $"Reactor's write isn't reported: [{string.Join(", ", WgExpanderScreen.Changes)}]");
        // The Expander raises ExpandedChanged through a WeakEventManager: a handler nothing else holds is gone after a
        // collection (WG8).
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        expander.IsExpanded = false; // the user's change
        await c.WaitFor(() => WgExpanderScreen.Changes.Count > 0, "the user's change to be reported");
        await c.WaitFor(() => c.TryFind<ILabel>(v => v.AutomationId == "wg-exp-top")?.Text == "expanded False", "the app to accept it");
        Check(WgExpanderScreen.Changes.SequenceEqual([false]), $"reported once: [{string.Join(", ", WgExpanderScreen.Changes)}]");
    }

    // ── AvatarView: the control's own content kept ─────────────────────────────────────────────────────────
    private static async Task WgAvatar(FixtureContext c)
    {
        c.Show(VStack(Label("avatar").AutomationId("wg-avatar-top"), AvatarElement.AvatarView(text: "AB").Width(48).Height(48)), MauiHandlers.CreateRegistry());
        await Loaded<IView>(c, "wg-avatar-top");
        var avatar = c.TryFind<AvatarView>();
        await c.WaitFor(() => avatar?.Handler is not null, "the avatar to connect");
        Equal("AB", avatar!.Text, "the text");
        Check(avatar.Content is not null, "the avatar keeps its own content (an empty Content slot Reactor never filled isn't cleared)");
    }
}
#endif
