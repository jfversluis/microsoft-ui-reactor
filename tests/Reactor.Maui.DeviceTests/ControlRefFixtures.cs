using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MauiEntry = Microsoft.Maui.Controls.Entry;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MauiScrollView = Microsoft.Maui.Controls.ScrollView;
using MauiWebView = Microsoft.Maui.Controls.WebView;

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// Spec 904 §2 (phase 4c-1): element refs and what they enable on the platform: focus, scrolling,
/// WebView commands and cancellation, and an entry's selection.
/// </summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> ControlRefFixtures() =>
    [
        .. Renderers.SelectMany(r => new Fixture[]
        {
            new($"Ref_FocusFromAnEvent_FocusesThePlatformView [{r.Name}]", c => FocusFromEvent(c, r.Create(), r.Name)),
            new($"Ref_FocusOnMount_PerPlatform [{r.Name}]", c => FocusOnMount(c, r.Create(), r.Name)),
            new($"ScrollView_ScrollToFromARef_ReachesThePlatform [{r.Name}]", c => ScrollToPoint(c, r.Create())),
            new($"ScrollView_ScrollBars_ReachThePlatform [{r.Name}]", c => ScrollBars(c, r.Create())),
            new($"RefreshView_UserRefresh_IsReported_AndRefusalStopsTheSpinner [{r.Name}]", c => UserRefresh(c, r.Create())),
            // Split by focus: together they ran 17-29 s, close to the runner's 30 s limit per fixture.
            new($"Entry_Selection_Characterization_Unfocused [{r.Name}]", c => SelectionCharacterization(c, r.Create(), r.Name, focused: false)),
            new($"Entry_Selection_Characterization_Focused [{r.Name}]", c => SelectionCharacterization(c, r.Create(), r.Name, focused: true)),
            new($"Entry_Selection_Sequences [{r.Name}]", c => SelectionSequences(c, r.Create(), r.Name)),
            new($"Entry_TypingToMaxLength_KeepsTheCaret [{r.Name}]", c => TypingToMaxLength(c, r.Create(), r.Name)),
            new($"Entry_ReturnType_ReachesThePlatform [{r.Name}]", c => ReturnTypeReachesThePlatform(c, r.Create())),
            new($"ScrollView_ScrollToAnElement_Superseded [{r.Name}]", c => ScrollToSuperseded(c, r.Create(), r.Name)),
            new($"ScrollView_ScrollToAnElement_Interrupted [{r.Name}]", c => ScrollToInterrupted(c, r.Create(), r.Name)),
        }),
        new("ScrollView_ScrollToAnElement_ThroughNestedDirectLayouts [direct]", ScrollToNestedDirect),
        new("ScrollView_ScrollToAnElement_EquivalentTrees_WithInsets", ScrollToEquivalentTrees),
        new("ScrollView_ScrollToAnElement_NotReady", ScrollToNotReady),

        new("WebView_Navigations_AreAttemptedAndCompleted", WebViewNavigations, WebViewLimit),
        new("WebView_CommandsThroughARef", WebViewCommands, WebViewLimit),
        new("WebView_DeclaredUrlCancelled_LoadsNothing", WebViewDeclaredUrlCancelled, WebViewLimit),
        new("WebView_RedeclaredUrl_DoesNothing", WebViewRedeclaredUrl, WebViewLimit),
        new("CollectionView_RefsInItemComponents_FollowTheirCells [controls]", CollectionViewItemRefs),
    ];

    private static void Note(string line) => Console.WriteLine("#   " + line);

    // ── Focus ───────────────────────────────────────────────────────────────

    private sealed record FocusProps(ElementRef<MauiEntry> Controls, ElementRef<IView> Any, List<bool> Results);

    private sealed class FocusApp : Component<FocusProps>
    {
        public override Element Render() => VStack(8,
            Entry("controls").Ref(Props.Controls).AutomationId("controls-entry"),
            Entry("any").Ref(Props.Any).AutomationId("any-entry"),
            Button("focus controls", () => Props.Results.Add(Props.Controls.Current?.Focus() ?? false)).AutomationId("focus-controls"),
            Button("focus any", () => Props.Results.Add(Props.Any.Current?.Focus() ?? false)).AutomationId("focus-any"));
    }

    private static async Task FocusFromEvent(FixtureContext c, ElementHandlerRegistry registry, string renderer)
    {
        var props = new FocusProps(TypedElementRef.Create<MauiEntry>(), TypedElementRef.Create<IView>(), []);
        c.Show(Component<FocusApp, FocusProps>(props), registry);
        var controls = await Loaded<IEntry>(c, "controls-entry");
        var any = await Loaded<IEntry>(c, "any-entry");
        Check(props.Controls.Current is MauiEntry, "an ElementRef<Entry> names a Controls Entry on every registry");
        Check(renderer == "direct" ? props.Any.Current is DirectEntry : props.Any.Current is MauiEntry,
            $"an ElementRef<IView> keeps the registry's own view ({props.Any.Current?.GetType().Name})");
        // A user's tap comes once the screen has settled: on Windows a text box loaded in this turn refuses programmatic
        // focus (MAUI's Focus() read false; the same native's Focus succeeded later, with nothing else changed).
        await c.Settle(300);

        Platform.Tap(c.ById<IButton>("focus-controls"));
        try
        {
            await c.WaitFor(() => RefPlatform.IsFocused(controls), "the Controls entry to have platform focus");
        }
        catch (CheckFailedException)
        {
            Note($"Focus() results [{string.Join(",", props.Results)}]; focused: {RefPlatform.FocusedDescription(controls)}; {RefPlatform.FocusDiagnosis(controls)}");
            throw;
        }
        Platform.Tap(c.ById<IButton>("focus-any"));
        await c.WaitFor(() => RefPlatform.IsFocused(any), "the IView entry to have platform focus");
        Equal("True,True", string.Join(",", props.Results), "Focus() results");
        Check(!RefPlatform.IsFocused(controls), "focus moved off the first entry");
    }

    private sealed record MountFocusProps(ElementRef<IView> Ref, bool FromLoaded, List<string> Log);

    private sealed class MountFocusApp : Component<MountFocusProps>
    {
        public override Element Render()
        {
            UseEffect(() =>
            {
                if (!Props.FromLoaded)
                {
                    Props.Log.Add($"effect focus returned {Props.Ref.Current?.Focus()}");
                    return;
                }
                // The positive control: focus once the view is loaded.
                if (Props.Ref.Current is VisualElement visual)
                {
                    void OnLoaded(object? sender, EventArgs e)
                    {
                        visual.Loaded -= OnLoaded;
                        Props.Log.Add($"loaded focus returned {visual.Focus()}");
                    }
                    if (visual.IsLoaded) OnLoaded(null, EventArgs.Empty);
                    else visual.Loaded += OnLoaded;
                }
            }, Array.Empty<object>());
            return VStack(Label("focus target below"), Entry("x").Ref(Props.Ref).AutomationId("mount-entry"));
        }
    }

    private sealed class RequestFocusApp : Component<List<string>>
    {
        public override Element Render()
        {
            var (entry, requestFocus) = UseElementFocus();
            UseEffect(() =>
            {
                if (entry.Current is VisualElement visual) visual.Focused += (_, _) => Props.Add("focused");
                requestFocus();
            }, Array.Empty<object>());
            return VStack(Label("focus target below"), Entry("x").Ref(entry).AutomationId("request-entry"));
        }
    }

    // What focusing from the first effect of a newly shown tree does on each platform (spec 904 §2.6.2).
    // Recorded after measurement; null means "not measured on this platform yet": record only.
    private static bool? EffectFocusWorks(string renderer) => DeviceInfo.Platform == DevicePlatform.Android ? false
        : DeviceInfo.Platform == DevicePlatform.iOS ? true
        : DeviceInfo.Platform == DevicePlatform.MacCatalyst ? true
        : null;

    private static async Task FocusOnMount(FixtureContext c, ElementHandlerRegistry registry, string renderer)
    {
        // Two independent mounts, each with one focusable view, so one measurement can't help the other.
        var effectLog = new List<string>();
        var effectRef = TypedElementRef.Create<IView>();
        c.Show(Component<MountFocusApp, MountFocusProps>(new(effectRef, false, effectLog)), registry);
        var effectEntry = await Loaded<IEntry>(c, "mount-entry");
        await c.Settle(600);
        var effectFocused = RefPlatform.IsFocused(effectEntry);
        Note($"effect focus on {DeviceInfo.Platform} [{renderer}]: platform focused={effectFocused}; {string.Join("; ", effectLog)}");
        c.Unmount();
        await c.Settle(200);

        if (renderer == "controls")
        {
            var loadedLog = new List<string>();
            var loadedRef = TypedElementRef.Create<IView>();
            c.Show(Component<MountFocusApp, MountFocusProps>(new(loadedRef, true, loadedLog)), registry);
            var loadedEntry = await Loaded<IEntry>(c, "mount-entry");
            await c.WaitFor(() => RefPlatform.IsFocused(loadedEntry), "focus from Loaded (the positive control)");
            Note($"loaded focus: {string.Join("; ", loadedLog)}");
        }

        if (EffectFocusWorks(renderer) is { } expected)
            Equal(expected, effectFocused, $"focus from the first effect on {DeviceInfo.Platform} (spec 904 §2.15)");

        // Where the effect can't, UseElementFocus' RequestFocus waits until the view is ready.
        c.Unmount();
        await c.Settle(200);
        var focusEvents = new List<string>();
        c.Show(Component<RequestFocusApp, List<string>>(focusEvents), registry);
        var requested = await Loaded<IEntry>(c, "request-entry");
        await c.WaitFor(() => RefPlatform.IsFocused(requested), "UseElementFocus' RequestFocus from the first effect");
        await c.Settle();
        // A Controls entry is focused once, through Loaded where the effect came too early.
        if (renderer == "controls") Equal("focused", string.Join(",", focusEvents), "focus events");
    }

    // ── ScrollView ──────────────────────────────────────────────────────────

    private static VStackElement TallContent(int count = 60) =>
        VStack(0, [.. Enumerable.Range(0, count).Select(i => Label($"Row {i}").Height(40))]);

    private sealed record ScrollProps(ElementRef<MauiScrollView> Ref, List<(double X, double Y)> Scrolled, ScrollOrientation Orientation);

    private sealed class ScrollApp : Component<ScrollProps>
    {
        public override Element Render() =>
            (ScrollView(Props.Orientation == ScrollOrientation.Horizontal
                ? HStack(0, [.. Enumerable.Range(0, 60).Select(i => Label($"Col {i}").Width(80))])
                : TallContent()) with
            {
                Orientation = Props.Orientation,
                OnScrolled = (x, y) => Props.Scrolled.Add((x, y)),
            }).Ref(Props.Ref).AutomationId("scroll").Height(300);
    }

    private static async Task ScrollToPoint(FixtureContext c, ElementHandlerRegistry registry)
    {
        foreach (var orientation in new[] { ScrollOrientation.Vertical, ScrollOrientation.Horizontal })
        {
            var props = new ScrollProps(TypedElementRef.Create<MauiScrollView>(), [], orientation);
            c.Show(Component<ScrollApp, ScrollProps>(props), registry);
            var scroll = await Loaded<IScrollView>(c, "scroll");
            await c.WaitFor(() => ((MauiScrollView)scroll).Height > 0, "the scroll view to be laid out");
            var (x, y) = orientation == ScrollOrientation.Vertical ? (0, 300) : (300, 0);

            await props.Ref.Current!.ScrollToAsync(x, y, false);
            await c.Settle(200);

            var offset = RefPlatform.ScrollOffset(scroll);
            Close(orientation == ScrollOrientation.Vertical ? y : x, orientation == ScrollOrientation.Vertical ? offset.Y : offset.X,
                $"{orientation} platform offset");
            Check(props.Scrolled.Count > 0, $"{orientation}: OnScrolled reported the scroll");
            var last = props.Scrolled[^1];
            Close(orientation == ScrollOrientation.Vertical ? y : x, orientation == ScrollOrientation.Vertical ? last.Y : last.X,
                $"{orientation} reported offset");
            c.Unmount();
        }
    }

    private static async Task ScrollBars(FixtureContext c, ElementHandlerRegistry registry)
    {
        Element Tree(ScrollBarVisibility visibility) =>
            (ScrollView(TallContent()) with { VerticalScrollBarVisibility = visibility }).AutomationId("scroll").Height(300);
        c.Show(Tree(ScrollBarVisibility.Never), registry);
        var scroll = await Loaded<IScrollView>(c, "scroll");
        await c.Settle(100);
        Equal(false, RefPlatform.ShowsVerticalIndicator(scroll), "Never hides the indicator");

        c.Render(Tree(ScrollBarVisibility.Always));
        await c.Settle(100);
        Equal(true, RefPlatform.ShowsVerticalIndicator(scroll), "Always shows the indicator");
    }

    // A target in a direct Grid (second row, with a margin) in a direct VStack (with padding and a
    // margin, so the content's origin isn't zero), far from both ends of a tall scroll view.
    private static ScrollViewElement NestedTree(ElementRef<IView> target, string id) =>
        (ScrollView(VStack(0,
            TallContent(20),
            Grid("120,*", "*", Label("grid header").Height(120), Entry("target").Ref(target).Height(44).Margin(12, 7).Grid(1, 0)).Margin(6),
            TallContent(40)).Padding(10).Margin(24, 16)) with { }).AutomationId(id).Height(320);

    private static async Task ScrollToNestedDirect(FixtureContext c)
    {
        var target = TypedElementRef.Create<IView>();
        c.Show(NestedTree(target, "scroll"), DirectHandlers.CreateRegistry());
        var scroll = (MauiScrollView)await Loaded<IScrollView>(c, "scroll");
        await c.WaitFor(() => target.Current is DirectView { IsArranged: true } && scroll.Height > 0, "the target to be laid out");
        Check(target.Current is DirectEntry, "the target stays a direct view");

        var top = RefPlatform.ContentY(scroll, target.Current!);
        var height = RefPlatform.ViewHeight(target.Current!);
        var viewport = RefPlatform.ViewportHeight(scroll);
        Check(top > viewport, $"the target ({top:0.#}) starts below the first screen");
        foreach (var (position, start) in new (ScrollToPosition, double)[]
        {
            (ScrollToPosition.Start, 0), (ScrollToPosition.Center, 0), (ScrollToPosition.End, 0),
            (ScrollToPosition.MakeVisible, 0), (ScrollToPosition.MakeVisible, top + 400), (ScrollToPosition.MakeVisible, top - 100),
        })
        {
            await scroll.ScrollToAsync(0, start, false);
            await c.Settle(100);
            var from = RefPlatform.ScrollOffset(scroll).Y;
            var confirmed = await scroll.ScrollToAsync(target, position, false);
            await c.Settle(150);
            Check(confirmed, $"{position} from {start:0}: the bridge confirmed the scroll");
            // Against the target's place in the content, measured on the platform.
            var expected = position switch
            {
                ScrollToPosition.Start => top,
                ScrollToPosition.Center => top - viewport / 2 + height / 2,
                ScrollToPosition.End => top - viewport + height,
                // MakeVisible: unchanged when the target is already in view, else the nearer edge.
                _ when top >= from && top + height <= from + viewport => from,
                _ when top > from => top - viewport + height,
                _ => top,
            };
            Close(expected, RefPlatform.ScrollOffset(scroll).Y, $"{position} from {start:0}: platform offset against the measured target");
        }

        // Why the bridge exists: MAUI's own element overload walks the Controls parents, which skip the
        // direct layouts. A Controls stand-in isn't available here (the target is direct), so the
        // equivalent-trees fixture compares with MAUI; this records the bridge's own geometry.
        Note($"target content top {RefPlatform.ContentY(scroll, target.Current!):0.#}");
    }

    private sealed record TreesProps(ElementRef<MauiEntry> ControlsTarget, ElementRef<IView> DirectTarget);

    private static async Task ScrollToEquivalentTrees(FixtureContext c)
    {
        // The same geometry twice, side by side: once from Controls layouts (a ref to a Controls entry in
        // a Controls-only tree), once from direct layouts. MAUI's own overload scrolls the first, the bridge
        // the second; the platform offsets must agree.
        var controlsTarget = TypedElementRef.Create<MauiEntry>();
        var directTarget = TypedElementRef.Create<IView>();
        c.Show(Grid("*", "*,*",
            NestedTreeControls(controlsTarget).Grid(0, 0),
            NestedTree(directTarget, "direct-scroll").Grid(0, 1)), DirectHandlers.CreateRegistry());
        var controlsScroll = (MauiScrollView)await Loaded<IScrollView>(c, "controls-scroll");
        var directScroll = (MauiScrollView)await Loaded<IScrollView>(c, "direct-scroll");
        await c.WaitFor(() => controlsTarget.Current is { Width: > 0 } && directTarget.Current is DirectView { IsArranged: true },
            "both targets to be laid out");
        Close(RefPlatform.ContentY(controlsScroll, controlsTarget.Current!), RefPlatform.ContentY(directScroll, directTarget.Current!),
            "the two trees place their targets alike");

        var insets = RefPlatform.SetContentInsets(controlsScroll, 50, 30) && RefPlatform.SetContentInsets(directScroll, 50, 30);
        var uikit = DeviceInfo.Platform == DevicePlatform.iOS || DeviceInfo.Platform == DevicePlatform.MacCatalyst;
        if (uikit) Check(insets, "UIKit content insets applied");
        else Note($"{DeviceInfo.Platform} has no content inset to add; adjusted top inset {RefPlatform.AdjustedTopInset(directScroll):0.#}");
        await c.Settle(150);

        foreach (var (position, start) in new (ScrollToPosition, double)[]
        {
            (ScrollToPosition.Start, 0), (ScrollToPosition.Center, 0), (ScrollToPosition.End, 0),
            (ScrollToPosition.MakeVisible, 0), (ScrollToPosition.MakeVisible, 1400), (ScrollToPosition.MakeVisible, 700),
        })
        {
            await controlsScroll.ScrollToAsync(0, start, false);
            await directScroll.ScrollToAsync(0, start, false);
            await c.Settle(100);
            if (uikit)
            {
                Check(RefPlatform.AdjustedTopInset(controlsScroll) >= 50 && RefPlatform.AdjustedTopInset(directScroll) >= 50,
                    $"{position} from {start}: the adjusted top insets are at least 50 ({RefPlatform.AdjustedTopInset(directScroll):0.#})");
            }
            await controlsScroll.ScrollToAsync(controlsTarget.Current!, position, false);
            Check(await directScroll.ScrollToAsync(directTarget, position, false), $"{position} from {start}: the bridge confirmed the scroll");
            await c.Settle(150);
            Close(RefPlatform.NativeOffsetY(controlsScroll), RefPlatform.NativeOffsetY(directScroll),
                $"{position} from {start}: the bridge's native offset against MAUI's own");
        }
    }

    // NestedTree's geometry from Controls layouts: OnTap forces each layout to its Controls view.
    private static ScrollViewElement NestedTreeControls(ElementRef<MauiEntry> target) =>
        (ScrollView(VStack(0,
            TallContent(20).OnTap(() => { }),
            Grid("120,*", "*", Label("grid header").Height(120).OnTap(() => { }), Entry("target").Ref(target).Height(44).Margin(12, 7).Grid(1, 0)).Margin(6).OnTap(() => { }),
            TallContent(40).OnTap(() => { })).Padding(10).Margin(24, 16).OnTap(() => { })) with { }).AutomationId("controls-scroll").Height(320);

    private sealed record InsertProps(ElementRef<MauiScrollView> Scroll, ElementRef<IView> Target, bool Inserted);

    private static Element InsertTree(InsertProps props) =>
        ScrollView(VStack(0,
            TallContent(20),
            props.Inserted ? Entry("inserted").Ref(props.Target).AutomationId("inserted") : null,
            TallContent(20))).Ref(props.Scroll).AutomationId("scroll").Height(300);

    private static async Task ScrollToNotReady(FixtureContext c)
    {
        // A tree with no window has no handlers: nothing can scroll yet.
        var detached = new InsertProps(TypedElementRef.Create<MauiScrollView>(), TypedElementRef.Create<IView>(), true);
        var offscreen = new ReactorRoot(DirectHandlers.CreateRegistry(), new Microsoft.UI.Reactor.Maui.Hosting.MauiRenderScheduler(c.Window.Dispatcher), _ => { });
        offscreen.Render(InsertTree(detached));
        Equal(false, await detached.Scroll.Current!.ScrollToAsync(detached.Target, ScrollToPosition.Start, false), "a target without handlers");
        offscreen.Unmount();

        var props = new InsertProps(TypedElementRef.Create<MauiScrollView>(), TypedElementRef.Create<IView>(), false);
        c.Show(InsertTree(props), DirectHandlers.CreateRegistry());
        var scroll = (MauiScrollView)await Loaded<IScrollView>(c, "scroll");
        await c.Settle(200);

        // A target inserted by a render: the bridge answers false until the whole chain is laid out,
        // then scrolls to it. Whether a layout pass already ran in the render's own turn is the platform's.
        c.Render(InsertTree(props with { Inserted = true }));
        var sameTurn = await scroll.ScrollToAsync(props.Target, ScrollToPosition.Start, false);
        // Measured on all three platforms (§2.15): not laid out in the render's own turn.
        Equal(false, sameTurn, "a target inserted in this turn");
        Close(0, RefPlatform.ScrollOffset(scroll).Y, "nothing scrolled while not laid out");
        await c.WaitFor(() => props.Target.Current is DirectView { IsArranged: true }, "the inserted target to be laid out");
        await c.Settle(100);
        Equal(true, await scroll.ScrollToAsync(props.Target, ScrollToPosition.Start, false), "after the layout pass");
        await c.Settle(100);
        Close(RefPlatform.ContentY(scroll, props.Target.Current!), RefPlatform.ScrollOffset(scroll).Y, "the offset");

        var elsewhere = TypedElementRef.Create<IView>();
        c.Render(VStack(InsertTree(props with { Inserted = true }), Label("outside").Ref(elsewhere)));
        await c.Settle(100);
        var threw = false;
        try
        {
            _ = scroll.ScrollToAsync(elsewhere, ScrollToPosition.Start, false);
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }
        Check(threw, "a target outside the scroll view throws");
    }

    private static async Task ScrollToSuperseded(FixtureContext c, ElementHandlerRegistry registry, string renderer)
    {
        var first = TypedElementRef.Create<IView>();
        var second = TypedElementRef.Create<IView>();
        c.Show(ScrollView(VStack(0, TallContent(30), Label("first").Ref(first).Height(40), TallContent(30), Label("second").Ref(second).Height(40), TallContent(30)))
            .AutomationId("scroll").Height(300), registry);
        var scroll = (ReactorScrollView)await Loaded<IScrollView>(c, "scroll");
        await c.WaitFor(() => second.Current is { Frame.Height: > 0 } && second.Current.Handler is not null, "the targets to be laid out");
        await c.Settle(100);
        Check(renderer == "direct" ? second.Current is DirectLabel : second.Current is MauiLabel, $"the target is the {renderer} view");

        // How many finishes two overlapping animated MAUI requests produce, against what the bridge expects.
        var before = scroll.FinishCount;
        _ = scroll.ScrollToAsync(0, 600, true);
        await Task.Delay(50);
        _ = scroll.ScrollToAsync(0, 1500, true);
        await c.Settle(2000);
        Equal(ScrollBridge.FinishesAccumulate ? 2 : 1, scroll.FinishCount - before, $"finishes from two overlapping requests on {DeviceInfo.Platform}");
        await scroll.ScrollToAsync(0, 0, false);
        await c.Settle(200);

        var issued = System.Diagnostics.Stopwatch.StartNew();
        var a = scroll.ScrollToAsync(first, ScrollToPosition.Start, true);
        await Task.Delay(50);
        // Whether a was still in flight when b superseded it (the premise), for a failure's message: a pre-existing
        // 2-in-59 iOS CI failure (4g-1 c6d1bdba, this line f9b537c8) reads true here (merge report 2026-12-09).
        var aInFlight = !a.IsCompleted;
        var gap = issued.ElapsedMilliseconds;
        var b = scroll.ScrollToAsync(second, ScrollToPosition.Start, true);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await c.WaitFor(() => a.IsCompleted, "the superseded scroll to complete", 1000);
        Equal(false, await a, $"the superseded scroll's result (a {(aInFlight ? "in flight" : "already finished")} when b was issued {gap} ms after it)");
        var finishesBefore = scroll.FinishCount;
        await c.WaitFor(() => b.IsCompleted, "the second scroll to complete", 3000);
        Note($"[{renderer}] at b's completion: finishes {scroll.FinishCount - finishesBefore} after a's, expected left {scroll.Bridge.ExpectedFinishes}, scrollY {scroll.ScrollY:0.##}, target {RefPlatform.ContentY(scroll, second.Current!):0.##}, {clock.ElapsedMilliseconds} ms");
        Equal(true, await b, "the second scroll's result");
        await c.Settle(100);
        Close(RefPlatform.ContentY(scroll, second.Current!), RefPlatform.ScrollOffset(scroll).Y, "the final offset is the second's");
        Note($"[{renderer}] superseded after {clock.ElapsedMilliseconds} ms");
    }

    private static async Task ScrollToInterrupted(FixtureContext c, ElementHandlerRegistry registry, string renderer)
    {
        var far = TypedElementRef.Create<IView>();
        c.Show(ScrollView(VStack(0, TallContent(40), Label("far").Ref(far).Height(40), TallContent(40)))
            .AutomationId("scroll").Height(300), registry);
        var scroll = (ReactorScrollView)await Loaded<IScrollView>(c, "scroll");
        await c.WaitFor(() => far.Current is { Frame.Height: > 0 } && far.Current.Handler is not null, "the target to be laid out");
        await c.Settle(100);
        var bound = ScrollBridge.SettleBound;

        // How long the platform animates a long scroll: the bound must lie above it.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var whole = scroll.ScrollToAsync(far, ScrollToPosition.Start, true);
        await c.WaitFor(() => whole.IsCompleted, "the animated scroll to complete", (int)bound.TotalMilliseconds + 2000);
        var duration = clock.ElapsedMilliseconds;
        Note($"[{renderer}] an animated scroll of {RefPlatform.ContentY(scroll, far.Current!):0} DIPs took {duration} ms; the bound is {bound.TotalMilliseconds:0} ms");
        Equal(true, await whole, "the uninterrupted scroll is confirmed at its own finish");
        Check(duration < bound.TotalMilliseconds, $"the animation ({duration} ms) ends within the bound ({bound.TotalMilliseconds:0} ms)");
        await scroll.ScrollToAsync(0, 0, false);
        await c.Settle(200);

        // Interrupted the way a user's touch does: the task completes, by the scroll's own finish or
        // by the bound, and it is true only if the scroll view is at the target then.
        var finishes = scroll.FinishCount;
        clock.Restart();
        var interrupted = scroll.ScrollToAsync(far, ScrollToPosition.Start, true);
        await Task.Delay(100);
        var how = await RefPlatform.InterruptScroll(scroll);
        // The offset is read on the UI thread in the first check that sees the task complete, before
        // anything else can move the scroll view.
        var at = double.NaN;
        await c.WaitFor(() =>
        {
            if (!interrupted.IsCompleted) return false;
            at = RefPlatform.ScrollOffset(scroll).Y;
            return true;
        }, "the interrupted scroll to complete", (int)bound.TotalMilliseconds + 2000);
        var elapsed = clock.ElapsedMilliseconds;
        var result = await interrupted;
        var target = RefPlatform.ContentY(scroll, far.Current!);
        await c.Settle(300);
        var settled = RefPlatform.ScrollOffset(scroll).Y;
        Note($"[{renderer}] interrupted through {how}: {scroll.FinishCount - finishes} finish(es), {(result ? "true" : "false")} after {elapsed} ms at {at:0} (target {target:0}), {settled:0} after settling");
        Equal(Math.Abs(at - target) <= 1, result, "the result says whether the scroll view is at the target");
        Close(at, settled, "nothing moved the scroll view after it completed (no fling)");
    }

    // ── RefreshView ─────────────────────────────────────────────────────────

    private sealed record RefreshProps(bool Accept, List<string> Log);

    private sealed class RefreshApp : Component<RefreshProps>
    {
        public override Element Render()
        {
            var (refreshing, setRefreshing) = UseState(false);
            return RefreshView(ScrollView(TallContent(10)), refreshing, () =>
            {
                Props.Log.Add("refresh");
                if (!Props.Accept) return;
                setRefreshing(true);
                _ = Task.Delay(800).ContinueWith(_ => MainThread.BeginInvokeOnMainThread(() => setRefreshing(false)));
            }).AutomationId("refresh");
        }
    }

    private static async Task UserRefresh(FixtureContext c, ElementHandlerRegistry registry)
    {
        foreach (var accept in new[] { false, true })
        {
            var log = new List<string>();
            c.Show(Component<RefreshApp, RefreshProps>(new(accept, log)), registry);
            var refresh = await Loaded<IRefreshView>(c, "refresh");
            await c.Settle(200);
            var how = await RefPlatform.PullToRefresh(refresh, c);
            if (how is null) throw new SkipException($"this platform's refresh view offers no pull-to-refresh to trigger ({DeviceInfo.Platform})");
            Note($"refresh triggered through {how}");
            await c.WaitFor(() => log.Count == 1, "the refresh to be reported");
            if (accept)
            {
                await c.WaitFor(() => RefPlatform.IsSpinning(refresh) == true, "the spinner to show while the app refreshes");
                await c.Settle(200);
                Equal(true, RefPlatform.IsSpinning(refresh), "still spinning while the app refreshes");
            }
            await c.WaitFor(() => RefPlatform.IsSpinning(refresh) == false, accept ? "the spinner to stop when the app is done" : "a refused refresh to stop the spinner");
            await c.Settle();
            Equal("refresh", string.Join(",", log), $"accept={accept}: exactly one report");
            c.Unmount();
        }
    }

    // ── WebView ─────────────────────────────────────────────────────────────

    private sealed class WebLog
    {
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        public List<string> Attempts { get; } = [];
        public List<string> Completions { get; } = [];
        /// <summary>Every event with its time and raw URL, for the failure message and the notes.</summary>
        public List<string> Timeline { get; } = [];
        public Func<string, bool> Refuse { get; set; } = _ => false;
        public long Now => _clock.ElapsedMilliseconds;
        public void Mark(string what) => Timeline.Add($"+{Now} ms {what}");
    }

    // The process-wide count of web view pages shown, so the notes tell the first load from later ones.
    private static int s_pagesShown;

    // A new web view's first page can wait for WebKit to launch a WebContent process: each WKWebView
    // gets its own, from a prewarmed spare when one is ready, else from a launch (the first in a
    // process also launches the GPU process). Until it is up, nothing is asked or reported. Measured
    // (spec 904 §2.15): a launch took 6.4 s on a freshly erased iOS simulator, and a later web view
    // whose spare wasn't ready waited 8.2 s and more than 10 s on a loaded Mac; CI's hosted simulator timed out
    // at 10 s on its third. So every new web view's first page gets this wait; navigations inside a
    // live web view keep the ordinary one.
    private const int NewWebViewLoadMs = 60000;
    // The runner's limit for a web view fixture: room for the launches of the web views it shows.
    private const int WebViewLimit = 150;

    private static string PageOf(string url) => url.Contains("page2", StringComparison.Ordinal) ? "page2" : url.Contains("page1", StringComparison.Ordinal) ? "page1" : url;

    private static WebViewElement Web(string url, WebLog log, ElementRef<MauiWebView> web) =>
        (WebView(url) with
        {
            OnNavigating = e =>
            {
                log.Attempts.Add($"{e.NavigationEvent} {PageOf(e.Url)}");
                if (log.Refuse(e.Url)) e.Cancel = true;
                log.Mark($"asked {e.NavigationEvent} {e.Url}{(e.Cancel ? " (refused)" : "")}");
            },
            OnNavigated = e =>
            {
                log.Completions.Add($"{PageOf(e.Url)} {e.Result}");
                log.Mark($"completed {e.Result} {e.Url}");
            },
        }).Ref(web).AutomationId("web").Height(300);

    // Polls a script's value without blocking the UI thread, which the web view needs to answer. A
    // poll that races a navigation may never be answered on Android (see TryJs): it counts as "not yet".
    private static async Task WaitForJs(FixtureContext c, ElementRef<MauiWebView> web, string script, string expected, string what, int timeoutMs)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string? last;
        while ((last = await TryJs(web, script, 1000)) != expected)
        {
            if (clock.ElapsedMilliseconds > timeoutMs) throw new CheckFailedException($"timed out after {timeoutMs} ms waiting for {what} (last: {last ?? "no answer"})");
            await Task.Delay(50);
        }
    }

    // MAUI's Android EvaluateJavaScriptAsync never completes when a navigation replaces the document
    // before the script answers (measured: 5 of 17 polls during navigations; spec 904 §2.15), so no
    // call here awaits it unbounded. Null means it wasn't answered in time.
    private static async Task<string?> TryJs(ElementRef<MauiWebView> web, string script, int timeoutMs)
    {
        var answer = web.Current!.EvaluateJavaScriptAsync(script);
        if (await Task.WhenAny(answer, Task.Delay(timeoutMs)) != answer) return null;
        return (await answer ?? "").Trim('"');
    }

    // A script that reads the page, with no navigation running: it must answer.
    private static async Task<string> Js(ElementRef<MauiWebView> web, string script) =>
        await TryJs(web, script, 5000)
        ?? throw new CheckFailedException($"EvaluateJavaScriptAsync({script}) wasn't answered within 5 s");

    // A script that starts a navigation: its own answer can be lost to that navigation, so it isn't
    // waited for beyond a moment; the caller waits for the navigation's effect instead.
    private static Task Navigate(ElementRef<MauiWebView> web, string script) => TryJs(web, script, 1000);

    private static async Task<MauiWebView> ShowPage1(FixtureContext c, WebLog log, ElementRef<MauiWebView> web)
    {
        // Only a completion after this show counts: the log may already hold an earlier page 1's.
        var before = log.Completions.Count;
        var shown = ++s_pagesShown;
        log.Mark($"show page 1 (web view page {shown} in this process)");
        var start = log.Now;
        c.Show(Web("page1.html", log, web));
        await Loaded<IWebView>(c, "web");
        log.Mark("web view loaded");
        web.Current!.ProcessTerminated += (_, _) => log.Mark("the web content process terminated");
        try
        {
            await c.WaitFor(() => log.Completions.Skip(before).Contains("page1 Success"),
                "page 1 to load in a new web view (WebKit may launch a WebContent process for it)", NewWebViewLoadMs);
        }
        catch (CheckFailedException ex)
        {
            // Tells a slow load (asked late, or not yet) from a missed or failed completion.
            throw new CheckFailedException($"{ex.Message}; events: [{string.Join("; ", log.Timeline)}]");
        }
        Note($"web view page {shown}: page 1 loaded in {log.Now - start} ms [{string.Join("; ", log.Timeline.TakeLast(4).Select(e => System.Text.RegularExpressions.Regex.Replace(e, "file:///\\S*/", "")))}]");
        await WaitForJs(c, web, "document.title", "page1", "page 1's title", 5000);
        return web.Current!;
    }

    private static async Task WebViewNavigations(FixtureContext c)
    {
        var log = new WebLog();
        var web = TypedElementRef.Create<MauiWebView>();
        await ShowPage1(c, log, web);

        // Positive control: an allowed link from page 1 to page 2.
        await Navigate(web, "document.getElementById('next').click(); 'ok'");
        await c.WaitFor(() => log.Completions.Contains("page2 Success"), "page 2 to load", 10000);
        await WaitForJs(c, web, "document.title", "page2", "page 2's title", 5000);
        Note($"after the link: {RefPlatform.History(web.Current!)}");

        // History read in OnNavigated is current. A link clicked by script has no user gesture, which
        // Android's WebView treats as a skippable history entry (CanGoBack stays false), so the history
        // comes from a declared source, which the platform loads as the app's own navigation.
        c.Unmount();
        await c.Settle(200);
        await ShowPage1(c, log, web);
        var canGoBack = new List<bool>();
        c.Render((Web("page2.html", log, web) with { OnNavigated = e =>
        {
            log.Completions.Add($"{PageOf(e.Url)} {e.Result}");
            canGoBack.Add(web.Current?.CanGoBack ?? false);
        } }).Ref(web));
        await WaitForJs(c, web, "document.title", "page2", "page 2 declared", 10000);
        await c.WaitFor(() => canGoBack.Count >= 1, "the declared load to complete", 5000);
        Note($"after the declared load: CanGoBack in OnNavigated [{string.Join(", ", canGoBack)}], {RefPlatform.History(web.Current!)}");
        Check(canGoBack[^1], "CanGoBack read in OnNavigated after a declared navigation");

        // Refused, each started another way. What the platform asks, when, and what it reports (§2.15):
        // links and script navigations are asked before they load everywhere; Android asks a reload or
        // back only in OnPageStarted, stops the started load and completes it with Cancel.
        var android = DeviceInfo.Platform == DevicePlatform.Android;
        log.Refuse = url => true;
        foreach (var (name, start, attempt, lateCompletion) in new (string, Func<Task>, string, string?)[]
        {
            ("link", () => Navigate(web, "document.getElementById('back').click(); 'ok'"), "NewPage page1", null),
            ("script", () => Navigate(web, "location.href = 'page1.html'; 'ok'"), "NewPage page1", null),
            ("reload", () => { web.Current!.Reload(); return Task.CompletedTask; }, "Refresh page2", android ? "page2 Cancel" : null),
            ("back", () => { web.Current!.GoBack(); return Task.CompletedTask; }, "Back page1", android ? "page1 Cancel" : null),
        })
        {
            if (name == "back") Check(web.Current!.CanGoBack, "CanGoBack before the refused back");
            var (attempts, completions) = (log.Attempts.Count, log.Completions.Count);
            await Js(web, "window.reactorMarker = 'kept'; 'ok'");
            await start();
            // Waits for what the platform does rather than for a fixed time; then settles, so anything
            // more it reports is seen too.
            try
            {
                await c.WaitFor(() => log.Attempts.Skip(attempts).Contains(attempt), $"{name}: OnNavigating to be asked about {attempt}", 10000);
            }
            catch (CheckFailedException ex)
            {
                throw new CheckFailedException($"{ex.Message} (asked [{string.Join(", ", log.Attempts.Skip(attempts))}], {RefPlatform.History(web.Current!)})");
            }
            if (lateCompletion is not null)
                await c.WaitFor(() => log.Completions.Skip(completions).Contains(lateCompletion), $"{name}: the late cancel's completion", 10000);
            await c.Settle(1200);
            var asked = log.Attempts.Skip(attempts).ToList();
            var done = log.Completions.Skip(completions).ToList();
            var marker = await Js(web, "window.reactorMarker || 'gone'");
            var title = await Js(web, "document.title");
            Note($"{name}: asked [{string.Join(", ", asked)}], completed [{string.Join(", ", done)}], page {title}, marker {marker}");
            Check(asked.Contains(attempt), $"{name}: OnNavigating was asked about {attempt}");
            Check(!done.Any(d => d.EndsWith("Success", StringComparison.Ordinal)), $"{name}: a refused navigation never completes with Success");
            Equal(lateCompletion ?? "", string.Join(", ", done), $"{name}: the completions reported");
            if (lateCompletion is null) Equal("page2 kept", $"{title} {marker}", $"{name}: refused before loading, the previous page stays");
            else Equal("gone", marker, $"{name}: refused after the load started, the previous document is gone");
            if (lateCompletion is not null || title != "page2")
            {
                // Android's late cancel leaves the web view as §2.7 says: unspecified (a blank page, the
                // reloaded page, or the back entry, depending on when the stop lands). The next case
                // starts from a new web view with the same history as the first: page 1, then page 2
                // declared. (Reusing this one with a script navigation back to page 2 made page 1 an
                // entry Android's back skips, so a refused back then asked about page 2.)
                log.Refuse = _ => false;
                c.Unmount();
                await c.Settle(200);
                await ShowPage1(c, log, web);
                var loaded = log.Completions.Count;
                c.Render(Web("page2.html", log, web));
                await c.WaitFor(() => log.Completions.Skip(loaded).Contains("page2 Success"), "page 2 declared again", 10000);
                await WaitForJs(c, web, "document.title", "page2", "page 2 declared again", 10000);
                log.Refuse = _ => true;
            }
        }

        // Positive control for the refused script navigation: the same navigation, allowed.
        log.Refuse = _ => false;
        var from = await Js(web, "document.title");
        var to = from == "page1" ? "page2" : "page1";
        var before = (log.Attempts.Count, log.Completions.Count);
        await Navigate(web, $"location.href = '{to}.html'; 'ok'");
        await WaitForJs(c, web, "document.title", to, $"the allowed script navigation to {to}", 10000);
        await c.WaitFor(() => log.Completions.Skip(before.Item2).Contains($"{to} Success"), "the allowed navigation to complete", 5000);
        // Asked about the page; the event kind is MAUI's: Android keeps the kind of the last command
        // (here the refused GoBack's Back) for a script navigation that follows it.
        Check(log.Attempts.Skip(before.Item1).Any(x => x.EndsWith($" {to}", StringComparison.Ordinal)),
            $"the allowed script navigation was asked (asked [{string.Join(", ", log.Attempts.Skip(before.Item1))}], completed [{string.Join(", ", log.Completions.Skip(before.Item2))}])");
    }

    private static async Task WebViewCommands(FixtureContext c)
    {
        var log = new WebLog();
        var web = TypedElementRef.Create<MauiWebView>();
        await ShowPage1(c, log, web);
        // Declared, so Android keeps page 1 as a back entry (a script click has no user gesture).
        c.Render(Web("page2.html", log, web));
        await WaitForJs(c, web, "document.title", "page2", "page 2", 10000);
        await c.WaitFor(() => web.Current!.CanGoBack, "CanGoBack", 5000);

        web.Current!.GoBack();
        await WaitForJs(c, web, "document.title", "page1", "GoBack to page 1", 8000);
        await c.WaitFor(() => web.Current.CanGoForward, "CanGoForward after GoBack", 5000);
        web.Current.GoForward();
        await WaitForJs(c, web, "document.title", "page2", "GoForward to page 2", 8000);

        // A reload makes a new document: script state set before it is gone afterwards.
        await Js(web, "window.reactorMarker = 'before reload'; 'ok'");
        web.Current.Reload();
        await WaitForJs(c, web, "window.reactorMarker || 'reloaded'", "reloaded", "Reload to load page 2 again", 8000);
        Equal("page2", await Js(web, "document.title"), "the reloaded page");
        Equal("42", await Js(web, "String(6 * 7)"), "EvaluateJavaScriptAsync's value");
    }

    private static async Task WebViewDeclaredUrlCancelled(FixtureContext c)
    {
        var log = new WebLog();
        var web = TypedElementRef.Create<MauiWebView>();
        await ShowPage1(c, log, web);
        await Js(web, "window.reactorMarker = 'kept'; 'ok'");

        log.Refuse = url => url.Contains("page2", StringComparison.Ordinal);
        var completions = log.Completions.Count;
        c.Render(Web("page2.html", log, web));
        await c.Settle(1500);
        Check(log.Attempts.Any(a => a.EndsWith("page2", StringComparison.Ordinal)), "the declared page was asked about");
        Equal("page1 kept", $"{await Js(web, "document.title")} {await Js(web, "window.reactorMarker || 'gone'")}",
            "no load began: page 1 and its script state stay");
        Check(!log.Completions.Skip(completions).Any(d => d == "page2 Success"), "page 2 never completed");

        // Positive control: the same change, allowed.
        log.Refuse = _ => false;
        c.Render(Web("page1.html", log, web));
        await c.Settle(300);
        c.Render(Web("page2.html", log, web));
        await c.WaitFor(() => log.Completions.Count(d => d == "page2 Success") == 1, "the allowed page 2 to load once", 10000);
    }

    private static async Task WebViewRedeclaredUrl(FixtureContext c)
    {
        var log = new WebLog();
        var web = TypedElementRef.Create<MauiWebView>();
        await ShowPage1(c, log, web);
        await Js(web, "window.reactorMarker = 'kept'; 'ok'");
        var completions = log.Completions.Count;

        c.Render(Web("page1.html", log, web));
        await c.Settle(800);
        Equal("kept", await Js(web, "window.reactorMarker || 'gone'"), "re-declaring the same Url loads nothing");
        Equal(completions, log.Completions.Count, "no completion");

        c.Render(Web("page2.html", log, web));
        await c.WaitFor(() => log.Completions.Count(d => d == "page2 Success") == 1, "a changed Url to load once", 10000);
    }

    // ── Entry selection ─────────────────────────────────────────────────────

    private sealed class SelectionLog
    {
        public List<string> Calls { get; } = [];
        public Action<(string Text, int? Cursor, int? Length)>? Set { get; set; }
        public (int, int)? AtCommit { get; set; }
        public Action<(Keyboard? Keyboard, bool? Password, int? MaxLength, bool? ReadOnly)>? SetExtras { get; set; }
    }

    private sealed record SelectionProps(SelectionLog Log, bool Refuse);

    private sealed class SelectionApp : Component<SelectionProps>
    {
        public override Element Render()
        {
            var (state, setState) = UseState<(string Text, int? Cursor, int? Length)>(("0123456789", null, null));
            Props.Log.Set = setState;
            var (extras, setExtras) = UseState<(Keyboard? Keyboard, bool? Password, int? MaxLength, bool? ReadOnly)>((null, null, null, null));
            Props.Log.SetExtras = setExtras;
            var entry = UseElementRef<IView>();
            // What the platform shows right after the render committed, before anything deferred runs.
            UseEffect(() => Props.Log.AtCommit = entry.Current is { } view && PlatformSelection.Read(view) is { } s ? (s.Cursor, s.Length) : null, state);
            return VStack(
                (Entry(state.Text, text =>
                {
                    Props.Log.Calls.Add($"text {text}");
                    if (!Props.Refuse) setState(state with { Text = text });
                }) with
                {
                    CursorPosition = state.Cursor,
                    SelectionLength = state.Length,
                    OnSelectionChanged = (_, cursor, length) => Props.Log.Calls.Add($"selection {cursor},{length}"),
                    Keyboard = extras.Keyboard,
                    IsPassword = extras.Password,
                    MaxLength = extras.MaxLength,
                    IsReadOnly = extras.ReadOnly,
                }).Ref(entry),
                Label("other"));
        }
    }

    private static async Task<IEntry> ShowSelection(FixtureContext c, ElementHandlerRegistry registry, SelectionProps props)
    {
        c.Show(Component<SelectionApp, SelectionProps>(props), registry);
        await c.WaitFor(() => c.TryFind<IEntry>() is { Handler.PlatformView: not null }, "the entry to load");
        await c.Settle(300);
        props.Log.Calls.Clear();
        return c.Find<IEntry>();
    }

    // Settled: the render a change scheduled has run, the platform's own deferred work after it has had
    // time (400 ms), and every report Reactor posted meanwhile has run. On a CPU-loaded simulator the
    // render once ran only after a plain delay had begun, and its selection report after the check.
    private static async Task Settled(FixtureContext c)
    {
        await c.Drain();
        await c.Settle(400);
        await c.Drain();
    }

    private static async Task SelectionCharacterization(FixtureContext c, ElementHandlerRegistry registry, string renderer, bool focused)
    {
        {
            var props = new SelectionProps(new(), false);
            var entry = await ShowSelection(c, registry, props);
            if (focused)
            {
                entry.Focus();
                await c.WaitFor(() => RefPlatform.IsFocused(entry), "the entry to be focused");
                await Settled(c);
                props.Log.Calls.Clear();
            }
            var cases = new (string Name, Action Write, (int, int) Expected)[]
            {
                ("cursor only", () => props.Log.Set!(("0123456789", 3, null)), (3, 0)),
                ("length only", () => props.Log.Set!(("0123456789", 3, 4)), (3, 4)),
                ("both", () => props.Log.Set!(("0123456789", 1, 2)), (1, 2)),
                ("past the end", () => props.Log.Set!(("0123456789", 40, 5)), (10, 0)),
                ("two in one batch", () => { props.Log.Set!(("0123456789", 2, 0)); props.Log.Set!(("0123456789", 5, 1)); }, (5, 1)),
                ("text and selection", () => props.Log.Set!(("abcdefghijklmnop", 12, 2)), (12, 2)),
            };
            foreach (var (name, write, expected) in cases)
            {
                props.Log.Calls.Clear();
                props.Log.AtCommit = null;
                write();
                await Settled(c);
                var immediately = props.Log.AtCommit;
                var settled = RefPlatform.Selection(entry);
                Note($"{renderer} focused={focused} {name}: at commit {immediately}, settled {settled}, late={immediately != settled}, calls [{string.Join("; ", props.Log.Calls.Where(x => x.StartsWith("selection", StringComparison.Ordinal)))}]");
                Equal(expected, settled, $"focused={focused} {name}: platform selection");
                Equal("", string.Join("; ", props.Log.Calls.Where(x => x.StartsWith("selection", StringComparison.Ordinal))), $"focused={focused} {name}: a programmatic write reports nothing");
            }

            // Consecutive renders.
            props.Log.Set!(("abcdefghijklmnop", 4, 0));
            await Task.Yield();
            props.Log.Set!(("abcdefghijklmnop", 6, 0));
            await Settled(c);
            Equal((6, 0), RefPlatform.Selection(entry), $"focused={focused} consecutive renders: platform selection");
            Equal("", string.Join("; ", props.Log.Calls.Where(x => x.StartsWith("selection", StringComparison.Ordinal))), $"focused={focused} consecutive renders report nothing");

            // Input-type and MaxLength changes while the selection is (12, 2) in a 16-character text. A
            // keyboard or password change keeps the selection; a MaxLength that truncates the text moves it,
            // which is reported as the resulting selection.
            props.Log.Set!(("abcdefghijklmnop", 12, 2));
            await Settled(c);
            foreach (var (name, extras) in new (string, (Keyboard?, bool?, int?, bool?))[]
            {
                ("keyboard", (Keyboard.Numeric, null, null, null)),
                ("password", (Keyboard.Numeric, true, null, null)),
                ("max length", (Keyboard.Numeric, true, 5, null)),
            })
            {
                props.Log.Calls.Clear();
#if ANDROID
                // A keyboard change leaves the field's text as it is: rewriting the same text moves the caret and replaces
                // what the input method is composing, which erased the user's text (direct entries on MAUI's core text
                // mapping, before DirectEntryHandler). A password change sets the text once itself (Android's
                // transformation method, in both registries), and no more.
                using var writes = name is "keyboard" or "password" ? new AndroidTextWrites(entry) : null;
#endif
                props.Log.SetExtras!(extras);
                await Settled(c);
#if ANDROID
                if (writes is not null)
                {
                    Equal(0, writes.Count, $"focused={focused} {name}: the platform's text was written again ({writes})");
                    Check(writes.Own <= (name == "password" ? 1 : 0), $"focused={focused} {name}: Android's own text writes ({writes})");
                }
#endif
                var after = RefPlatform.Selection(entry);
                var reported = props.Log.Calls.Where(x => x.StartsWith("selection", StringComparison.Ordinal)).ToList();
                Note($"{renderer} focused={focused} {name}: selection {after}, calls [{string.Join("; ", props.Log.Calls)}]");
                // What each platform does is recorded (§2.15); the reports must follow what it shows.
                if (after == (12, 2)) Equal("", string.Join("; ", reported), $"focused={focused} {name}: an unchanged selection reports nothing");
                else if (DeviceInfo.Platform == DevicePlatform.WinUI)
                {
                    // Windows moves the caret in steps (MaxLength: to 0, then to the end of the new text, each a native
                    // SelectionChanged; spec 908): each step is reported as shown, the last being what it shows now.
                    Check(reported.Count > 0 && reported[^1] == $"selection {after.Item1},{after.Item2}",
                        $"focused={focused} {name}: the moved selection is reported, the last report as it is: [{string.Join("; ", reported)}] vs {after}");
                }
                else Equal($"selection {after.Item1},{after.Item2}", string.Join("; ", reported), $"focused={focused} {name}: the moved selection is reported once, as it is");
                // A text the platform changed (MaxLength truncating it) reaches OnTextChanged, selection tracking or not.
                var shown = Platform.Text(entry);
                if (shown != "abcdefghijklmnop") Check(props.Log.Calls.Contains($"text {shown}"), $"focused={focused} {name}: the platform's text {shown} is reported");
                props.Log.Set!(("abcdefghijklmnop", 12, 3));
                await Settled(c);
                props.Log.Set!(("abcdefghijklmnop", 12, 2));
                await Settled(c);
            }
            props.Log.SetExtras!((null, null, null, null));
            await Settled(c);

            // Text changing between a write and its execution: the user's text replaces the declared one
            // right after the render (Android runs a focused SetSelection later, clamped to the text then).
            props.Log.Calls.Clear();
            props.Log.Set!(("abcdefghijklmnop", 14, 0));
            RefPlatform.SetText(entry, "abc");
            await Settled(c);
            var final = RefPlatform.Selection(entry);
            var selections = props.Log.Calls.Where(x => x.StartsWith("selection", StringComparison.Ordinal)).ToList();
            Note($"{renderer} focused={focused} text shrinks before the write runs: final {final}, calls [{string.Join("; ", props.Log.Calls)}]");
            // Recorded (§2.15): UIKit puts the caret at the new end, Android at the start; reported once.
            var expectedFinal = DeviceInfo.Platform == DevicePlatform.Android ? (0, 0) : (3, 0);
            Equal(expectedFinal, final, $"focused={focused} text shrinks: the platform selection");
            // Windows: the text is reported before the declared write (WE4, its TextChanged comes a turn later), so the
            // caret at 3 is the declared (14, 0) clamped by the platform, a programmatic write's effective value, not
            // reported (as "past the end" above); elsewhere the platform's own move after the user's text is.
            Equal(DeviceInfo.Platform == DevicePlatform.WinUI ? "text abc" : $"text abc; selection {expectedFinal.Item1},{expectedFinal.Item2}",
                string.Join("; ", props.Log.Calls), $"focused={focused} text shrinks: the sequence");

            // A read-only change and back: the text stays as it is (on Android MAUI's core mapping set the text again with
            // each, the caret at the end).
            foreach (var (name, readOnly) in new[] { ("read-only", (bool?)true), ("editable again", null) })
            {
                props.Log.Calls.Clear();
                var before = RefPlatform.Selection(entry);
#if ANDROID
                using var writes = new AndroidTextWrites(entry);
#endif
                props.Log.SetExtras!((null, null, null, readOnly));
                await Settled(c);
                var after = RefPlatform.Selection(entry);
                Note($"{renderer} focused={focused} {name}: selection {before} → {after}, text '{Platform.Text(entry)}', calls [{string.Join("; ", props.Log.Calls)}]");
                Equal("abc", Platform.Text(entry), $"focused={focused} {name}: the platform's text");
#if ANDROID
                // MAUI's core read-only mapping maps the text again on Android (the other platforms' doesn't).
                Equal(0, writes.Count, $"focused={focused} {name}: the platform's text was written again ({writes})");
                Equal(before, after, $"focused={focused} {name}: the platform selection");
#endif
            }
            c.Unmount();
            await c.Settle(100);
        }
    }

    /// <summary>
    /// A keystroke that brings the text to its MaxLength leaves the caret after the typed character. A direct entry maps a
    /// text at the limit back to the platform (MAUI's truncation, spec 908 WE2), and MAUI's core Android text mapping set it
    /// again even when unchanged, the caret jumping to the end (PR #37 review M6; UIKit keeps the caret for an equal text).
    /// The keystroke below the limit is the positive control: the same driver, no remap.
    /// </summary>
    private static async Task TypingToMaxLength(FixtureContext c, ElementHandlerRegistry registry, string renderer)
    {
        var props = new SelectionProps(new(), false);
        var entry = await ShowSelection(c, registry, props);
        props.Log.SetExtras!((null, null, 10, null));
        props.Log.Set!(("01234567", 4, 0));
        await Settled(c);
        entry.Focus();
        await c.WaitFor(() => RefPlatform.IsFocused(entry), "the entry to be focused");
        await Settled(c);
        RefPlatform.Select(entry, 4, 0);
        await Settled(c);
        foreach (var (typed, text, caret, what) in new[] { ("Y", "0123Y4567", 5, "below the limit (positive control)"), ("X", "0123YX4567", 6, "reaching the limit") })
        {
            props.Log.Calls.Clear();
            RefPlatform.TypeAtCaret(entry, typed);
            await Settled(c);
            var selection = RefPlatform.Selection(entry);
            Note($"{renderer} typing {typed} {what}: text '{Platform.Text(entry)}', selection {selection}, calls [{string.Join("; ", props.Log.Calls)}]");
            Equal(text, Platform.Text(entry), $"typing {what}: the platform's text");
            Equal((caret, 0), selection, $"typing {what}: the caret after the typed character");
            Check(props.Log.Calls.Count(x => x == $"text {text}") == 1, $"typing {what}: the text is reported once: [{string.Join("; ", props.Log.Calls)}]");
        }
        c.Unmount();
        await c.Settle(100);
    }

    private static async Task SelectionSequences(FixtureContext c, ElementHandlerRegistry registry, string renderer)
    {
        var props = new SelectionProps(new(), false);
        var entry = await ShowSelection(c, registry, props);
        entry.Focus();
        await c.WaitFor(() => RefPlatform.IsFocused(entry), "the entry to be focused");
        await Settled(c);
        props.Log.Calls.Clear();

        // A user's selection, set on the platform view as a tap or a drag does.
        RefPlatform.Select(entry, 2, 3);
        await Settled(c);
        Equal("selection 2,3", string.Join("; ", props.Log.Calls),
            $"a user selection: exactly one report, with both values (virtual {((ITextInput)entry).CursorPosition},{((ITextInput)entry).SelectionLength}, platform {RefPlatform.Selection(entry)})");

        // Typing a character: the text, then what this platform reports for the caret.
        props.Log.Calls.Clear();
        RefPlatform.Select(entry, 10, 0);
        await Settled(c);
        props.Log.Calls.Clear();
        RefPlatform.TypeAtCaret(entry, "X");
        await Settled(c);
        Note($"{renderer} typing: [{string.Join("; ", props.Log.Calls)}]");
        // Recorded (§2.15): the text, then the caret, except on Windows, whose text box raises SelectionChanged at once and
        // TextChanged a turn later (spec 908 WE1: the platform's order).
        Equal(DeviceInfo.Platform == DevicePlatform.WinUI ? "selection 11,0; text 0123456789X" : "text 0123456789X; selection 11,0",
            string.Join("; ", props.Log.Calls), "typing: the text and the caret, in the platform's order");
        Equal((11, 0), RefPlatform.Selection(entry), "typing: the platform selection");
        props.Log.Calls.Clear();
        await Settled(c);
        Equal("", string.Join("; ", props.Log.Calls), "nothing more after settling");
        c.Unmount();

        // Refused typing: the restore puts the text back; the caret it moved is reported, if at all, as it is.
        var refusing = new SelectionProps(new(), true);
        entry = await ShowSelection(c, registry, refusing);
        entry.Focus();
        await c.WaitFor(() => RefPlatform.IsFocused(entry), "the entry to be focused");
        RefPlatform.Select(entry, 10, 0);
        await Settled(c);
        refusing.Log.Calls.Clear();
        RefPlatform.TypeAtCaret(entry, "X");
        await Settled(c);
        Note($"{renderer} refused typing: [{string.Join("; ", refusing.Log.Calls)}], final {RefPlatform.Selection(entry)}, text {Platform.Text(entry)}");
        Equal("0123456789", Platform.Text(entry), "the refused text is restored");
        // Recorded (§2.15): UIKit reports the typed caret, then the restored one; Android restores the
        // caret without a report. Either way the last report, if any, is the final selection.
        Equal((10, 0), RefPlatform.Selection(entry), "refused typing: the platform selection");
        if (DeviceInfo.Platform == DevicePlatform.WinUI)
        {
            // Windows (spec 908 WE1): the typed text once; the selection reports, in the platform's order, end with the
            // restored caret if there are any.
            var calls = refusing.Log.Calls;
            Equal(1, calls.Count(x => x == "text 0123456789X"), $"refused typing: the text reported once: [{string.Join("; ", calls)}]");
            var selections = calls.Where(x => x.StartsWith("selection", StringComparison.Ordinal)).ToList();
            Check(selections.Count == 0 || selections[^1] == "selection 10,0", $"refused typing: the last selection report is the restored caret: [{string.Join("; ", calls)}]");
        }
        else Equal(DeviceInfo.Platform == DevicePlatform.Android ? "text 0123456789X" : "text 0123456789X; selection 11,0; selection 10,0",
            string.Join("; ", refusing.Log.Calls), "refused typing: the sequence");
        refusing.Log.Calls.Clear();
        await Settled(c);
        Equal("", string.Join("; ", refusing.Log.Calls), "refused typing: nothing more after settling");
    }

    private static async Task ReturnTypeReachesThePlatform(FixtureContext c, ElementHandlerRegistry registry)
    {
        Element Tree(ReturnType? type) => Entry("x") with { ReturnType = type };
        c.Show(Tree(ReturnType.Search), registry);
        await c.WaitFor(() => c.TryFind<IEntry>() is { Handler.PlatformView: not null }, "the entry to load");
        var entry = c.Find<IEntry>();
        Equal("Search", RefPlatform.ReturnKey(entry), "Search");
        c.Render(Tree(ReturnType.Next));
        await c.Settle(100);
        // MAUI's Windows entry maps only Search (an input scope); Next has no WinUI counterpart (spec 908 B79-B103).
        Equal(DeviceInfo.Platform == DevicePlatform.WinUI ? "Default" : "Next", RefPlatform.ReturnKey(entry), "Next");
        c.Render(Tree(null));
        await c.Settle(100);
        // MAUI maps Default to Android's Done action (ImeActionExtensions).
        Equal(DeviceInfo.Platform == DevicePlatform.Android ? "Done" : "Default", RefPlatform.ReturnKey(entry), "cleared to Default");
    }

    // ── CollectionView ──────────────────────────────────────────────────────

    private sealed class ItemTree
    {
        public required string Id { get; init; }
        public required ElementRef<IView> Ref { get; init; }
        public object? Cell { get; set; }
        public bool Unmounted { get; set; }
    }

    private sealed record ItemRefProps(string Id, List<ItemTree> Trees);

    private sealed class ItemRefRow : Component<ItemRefProps>
    {
        public override Element Render()
        {
            var r = UseElementRef<IView>();
            var tree = UseMemo(() =>
            {
                var t = new ItemTree { Id = Props.Id, Ref = r };
                Props.Trees.Add(t);
                return t;
            }, Array.Empty<object>());
            UseEffect(() =>
            {
                for (var e = (r.Current as Microsoft.Maui.Controls.Element)?.Parent; e is not null; e = e.Parent)
                    if (e is ContentView { BindingContext: ItemBox })
                    {
                        tree.Cell = e;
                        break;
                    }
                return () => tree.Unmounted = true;
            }, Array.Empty<object>());
            return Label(Props.Id).Ref(r).Height(44);
        }
    }

    private static async Task CollectionViewItemRefs(FixtureContext c)
    {
        var trees = new List<ItemTree>();
        var list = TypedElementRef.Create<CollectionView>();
        var items = Enumerable.Range(0, 300).Select(i => $"item {i}").ToArray();
        c.Show(CollectionView(items, i => i, i => Component<ItemRefRow, ItemRefProps>(new(i, trees))).Ref(list).AutomationId("list"));
        await c.WaitFor(() => trees.Count > 0, "the first cells");

        int Reused() => trees.Where(t => t.Cell is not null).GroupBy(t => t.Cell!, ReferenceEqualityComparer.Instance)
            .Count(g => g.Select(t => t.Id).Distinct().Count() >= 2);
        foreach (var index in new[] { 60, 140, 220, 299 })
        {
            list.Current!.ScrollTo(index, position: ScrollToPosition.Start, animate: false);
            await c.Settle(400);
        }
        // Until the list recycled: back toward the start eight items (under a screen) at a time. Jumps of a few screens
        // don't make the platform recycle every time: on the iOS simulator UIKit kept every cell of those four jumps
        // realized on 14 of 78 CI runs (87 trees, none recycled), and plain MAUI's list recycled none under them on any
        // run (maui/diag-flakes); a cell that leaves the screen as another enters is the one the platform reuses.
        var afterJumps = (Reused(), trees.Count(t => t.Unmounted));
        var steps = 0;
        for (var index = 291; index >= 0 && (Reused() == 0 || !trees.Any(t => t.Unmounted)); index -= 8, steps++)
        {
            list.Current!.ScrollTo(index, position: ScrollToPosition.Start, animate: false);
            await c.Settle(100);
        }
        // Recycling happened: one cell instance rendered at least two items, and item trees unmounted.
        var reused = Reused();
        var unmounted = trees.Count(t => t.Unmounted);
        Note($"item trees {trees.Count}, recycled cells {reused}, unmounted trees {unmounted} (after the jumps {afterJumps.Item1} and {afterJumps.Item2}; {steps} steps back)");
        Check(reused >= 1, "at least one cell was recycled for another item");
        Check(unmounted >= 1, "at least one item tree unmounted");

        foreach (var tree in trees)
        {
            if (tree.Unmounted) Check(tree.Ref.Current is null, $"{tree.Id}: an unmounted tree's ref is released");
            else Equal(tree.Id, (tree.Ref.Current as MauiLabel)?.Text, $"{tree.Id}: a live tree's ref names the label showing its item");
        }
    }
}

#if ANDROID
/// <summary>
/// The writes to an entry's Android field while it lives: each text change the field raised, apart from the input method's
/// and Android's own (counted in <see cref="Own"/>).
/// </summary>
internal sealed class AndroidTextWrites : Java.Lang.Object, Android.Text.ITextWatcher
{
    private readonly Android.Widget.EditText _field;
    private readonly List<string> _texts = [];
    private readonly List<string> _inputMethod = [];
    private readonly List<string> _own = [];

    public AndroidTextWrites(IView entry)
    {
        _field = entry.Handler?.PlatformView as Android.Widget.EditText ?? throw new CheckFailedException("the entry has no Android field");
        _field.AddTextChangedListener(this);
    }

    public int Count => _texts.Count;

    public void AfterTextChanged(Android.Text.IEditable? s) { }

    public void BeforeTextChanged(Java.Lang.ICharSequence? s, int start, int count, int after) { }

    /// <summary>Android's own writes: a <c>TextView</c> setting its text when its input type or transformation changes.</summary>
    public int Own => _own.Count;

    public void OnTextChanged(Java.Lang.ICharSequence? s, int start, int before, int count)
    {
        var frames = new Java.Lang.Throwable().GetStackTrace();
        bool Through(string method) => frames.Any(f => f.MethodName == method && f.ClassName == "android.widget.TextView");
        // The input method's own edits (through its InputConnection) are the user's, not a write.
        var list = frames.Any(f => f.ClassName?.Contains("InputConnection", StringComparison.Ordinal) == true) ? _inputMethod
            : Through("setTransformationMethod") || Through("setInputType") ? _own
            : _texts;
        list.Add($"'{s}' at {start}, {before} → {count}");
    }

    public override string ToString() => string.Join("; ", _texts)
        + (_own.Count > 0 ? $"; Android's own: {string.Join("; ", _own)}" : "")
        + (_inputMethod.Count > 0 ? $"; the input method's: {string.Join("; ", _inputMethod)}" : "");

    protected override void Dispose(bool disposing)
    {
        if (disposing) _field.RemoveTextChangedListener(this);
        base.Dispose(disposing);
    }
}
#endif
