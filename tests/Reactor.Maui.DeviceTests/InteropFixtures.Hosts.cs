using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CContentView = Microsoft.Maui.Controls.ContentView;
using CLabel = Microsoft.Maui.Controls.Label;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 907 §3.6 (4f-1): XamlHost, the hosts and the services on the real platforms. Both registries where the fixture
// hosts Reactor content; no assertion retries; every zero check has its positive control.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> InteropHostFixtures() =>
    [
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"XamlHost_Lifecycle [{v}]", c => XhLifecycle(c, v), 120)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"XamlHost_Retained [{v}]", c => XhRetained(c, v), 180)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"XamlHost_CrossRoot [{v}]", c => XhCrossRoot(c, v), 120)),
        new("XamlHost_Cells", XhCells, 180),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"OnMount_Behaviors [{v}]", c => XhBehaviors(c, v), 120)),
        new("Retained_DragClaims", XhDragClaims, 600),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"ReactorView_Lifecycle [{v}]", c => RvLifecycle(c, v, page: false), 180)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"ReactorPage_Lifecycle [{v}]", c => RvLifecycle(c, v, page: true), 180)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"ReactorView_Sizing [{v}]", c => RvSizing(c, v), 120)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"ReactorView_Nested [{v}]", c => RvNested(c, v), 120)),
        new("Services_Scope", SvScope, 120),
        new("Services_TwoWindows", SvTwoWindows, 120),
#if REACTOR_INTEROP
        .. InteropLibraryHostFixtures(),
        .. WrapperLibraryFixtures(),
#endif
    ];

    private static ElementHandlerRegistry HostRegistry(string variant) =>
        variant == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();

    // ── XamlHost_Lifecycle (N1) ─────────────────────────────────────────────

    private static async Task XhLifecycle(FixtureContext c, string variant)
    {
        var (creates, updates) = (0, 0);
        DisconnectProbe? made = null;
        Func<View> factory = () => { creates++; return made = new DisconnectProbe("hosted"); };
        Action<View> first = _ => updates++;
        Action<View> second = _ => updates += 10;
        Element Tree(Action<View> updater, bool swapped, bool shown) => VStack(8,
            Label("xl").AutomationId("xl-top"),
            VStack(swapped ? Label("other").WithKey("o") : null,
                shown ? XamlHost(factory, updater).WithKey("h") : null,
                swapped ? null : Label("other").WithKey("o")));
        c.Show(Tree(first, false, true), HostRegistry(variant));
        await c.WaitFor(() => made is { Handler: not null, IsLoaded: true }, "the hosted view to load");
        var handler = made!.Handler;
        Equal(1, creates, "factory calls at mount");
        Equal(1, updates, "updater runs at mount");

        // XH4 (WinUI's semantics, PR #28's review): the updater runs on every render, an equal element's too.
        c.Render(Tree(first, false, true)); // the same closures: an equal element
        await c.Settle(300);
        Equal(2, updates, "updater runs after an equal render");
        c.Render(Tree(second, false, true));
        await c.Settle(300);
        Equal(12, updates, "updater runs after a differing render");
        c.Render(Tree(second, true, true)); // a keyed move within the stack: a render too
        await c.WaitFor(() => made.IsLoaded, "the moved view to load");
        await c.Settle(400);
        Equal(22, updates, "updater runs after a keyed move");
        Equal(1, creates, "factory calls after the renders");
        Check(ReferenceEquals(made.Handler, handler), "the same handler through the renders and the move");
        Equal(0, made.Disconnects, "disconnects before the removal");

        c.Render(Tree(second, true, false));
        await c.WaitFor(() => made.Handler is null, "the removed view to be disconnected");
        await c.Settle(300);
        Equal(1, made.Disconnects, "disconnects of the removed view");
    }

    // ── XamlHost_Retained (N9) ──────────────────────────────────────────────

    private static async Task XhRetained(FixtureContext c, string variant)
    {
        var kept = new DisconnectProbe("kept") { AutomationId = "xr-kept" };
        var log = new List<string>();
        try
        {
            async Task<IViewHandler> Hosted(string where)
            {
                await c.WaitFor(() => kept is { Handler: not null, IsLoaded: true }, $"the retained view to load ({where})");
                await c.Settle(300);
                var frame = Platform.WindowFrame(kept);
                Check(frame.Width > 0 && frame.Height > 0, $"the retained view is laid out in the window ({where}): {frame}");
                return kept.Handler!;
            }

            // A leaf removal.
            var owned = new DisconnectProbe("owned");
            Element Leaf(bool shown) => VStack(8, Label("xr").AutomationId("xr-top"),
                shown ? XamlHost(() => kept).Retain().WithKey("k") : null,
                shown ? XamlHost(() => owned).WithKey("o") : null);
            c.Show(Leaf(true), HostRegistry(variant));
            var handler = await Hosted("mounted");
            c.Render(Leaf(false));
            await c.WaitFor(() => owned.Handler is null, "the Reactor-owned sibling to be disconnected (the positive control)");
            await c.Settle(400);
            log.Add($"leaf removal: kept handler same {ReferenceEquals(kept.Handler, handler)}, parent {kept.Parent?.GetType().Name ?? "null"}, policy set {kept.IsSet(HandlerProperties.DisconnectPolicyProperty)}");
            Check(ReferenceEquals(kept.Handler, handler), "a leaf removal keeps the retained view's handler");
            Check(!kept.IsSet(HandlerProperties.DisconnectPolicyProperty), "the app's policy is back (unset) after the leaf removal");
            c.Render(Leaf(true));
            Check(ReferenceEquals(await Hosted("re-hosted after the leaf removal"), handler), "re-hosted in the same root, the same handler");

            // An ancestor removal.
            var owned2 = new DisconnectProbe("owned 2");
            Element Ancestor(bool shown) => VStack(8, Label("xr").AutomationId("xr-top"),
                shown ? VStack(XamlHost(() => kept).Retain(), XamlHost(() => owned2)).WithKey("a") : null);
            c.Render(Ancestor(true));
            await c.WaitFor(() => owned2.Handler is not null, "the second Reactor-owned view to connect");
            handler = await Hosted("under an ancestor");
            c.Render(Ancestor(false));
            await c.WaitFor(() => owned2.Handler is null, "the ancestor's Reactor-owned child to be disconnected (the positive control)");
            await c.Settle(400);
            log.Add($"ancestor removal: kept handler same {ReferenceEquals(kept.Handler, handler)}, disconnects {kept.Disconnects}");
            Check(ReferenceEquals(kept.Handler, handler), "an ancestor removal keeps the retained view's handler");
            c.Render(Ancestor(true));
            Check(ReferenceEquals(await Hosted("re-hosted after the ancestor removal"), handler), "re-hosted, the same handler");

            // A page pop.
            var owned3 = new DisconnectProbe("owned 3");
            Element Stack(bool pushed) => NavigationStack(pushed
                ? [Page("root", Label("root").AutomationId("xr-root")), Page("pushed", VStack(XamlHost(() => kept).Retain(), XamlHost(() => owned3)))]
                : [Page("root", VStack(Label("root").AutomationId("xr-root"), XamlHost(() => kept).Retain()))]);
            c.Unmount();
            await c.Settle(300);
            c.Show(Stack(true), HostRegistry(variant));
            await c.WaitFor(() => owned3.Handler is not null, "the pushed page's Reactor-owned view to connect");
            handler = await Hosted("on a pushed page");
            var pushedPage = owned3.Parent;
            while (pushedPage is not null and not Microsoft.Maui.Controls.Page) pushedPage = pushedPage.Parent;
            c.Render(Stack(false));
            var popped = await IopWaitQuietly(c, () => owned3.Handler is null, 5000);
            string Chain(Microsoft.Maui.Controls.Element? e) { var l = new List<string>(); for (; e is not null && l.Count < 8; e = e.Parent) l.Add(e.GetType().Name); return string.Join(" < ", l); }
            log.Add($"page pop diagnostics: owned3 disconnected {popped}; parents {Chain(owned3.Parent)}; pushed page handler {(((Microsoft.Maui.Controls.Page?)pushedPage)?.Handler is null ? "null" : "set")}, content {((pushedPage as ContentPage)?.Content?.GetType().Name ?? "null")}; bridge disconnect error {Microsoft.UI.Reactor.Maui.Direct.ReactorBridge.LastDisconnectError?.ToString().Split('\n').Take(6).Aggregate((a, b) => a + " | " + b) ?? "none"}");
            Check(popped, "the popped page's Reactor-owned view to be disconnected (the positive control)");
            await c.Settle(600);
            log.Add($"page pop: kept handler same {ReferenceEquals(kept.Handler, handler)} (now {(kept.Handler is null ? "null" : "set")}), disconnects {kept.Disconnects}");
            Check(kept.Handler is not null, "a page pop doesn't disconnect the retained view");
            var rehosted = await Hosted("re-hosted on the root page");
            // N9c: MAUI gives a view re-hosted under another page's context a new handler on Android (documented).
            if (DeviceInfo.Platform == DevicePlatform.Android) log.Add($"re-hosted on Android: handler same {ReferenceEquals(rehosted, handler)} (N9c: another context's handler is MAUI's)");
            else Check(ReferenceEquals(rehosted, handler), "re-hosted after the pop, the same handler");
            Equal(0, kept.Disconnects, "disconnects of the retained view");
        }
        finally
        {
            A11yDump("XamlHost_Retained", log);
        }
    }

    // ── XamlHost_CrossRoot (N10) ────────────────────────────────────────────

    private static async Task XhCrossRoot(FixtureContext c, string variant)
    {
        var kept = new DisconnectProbe("kept");
        var errors = new List<Exception>();
        Element Inner(bool shown) => VStack(4, Label("inner").AutomationId("xc-inner"), shown ? XamlHost(() => kept).Retain() : null);
        var inner = new ReactorView(Inner(false), HostRegistry(variant));
        inner.UnhandledException += errors.Add;
        Element Outer(bool shown) => VStack(8, Label("outer").AutomationId("xc-top"),
            VStack(shown ? XamlHost(() => kept).Retain() : null), XamlHost(inner));
        c.Show(Outer(true), HostRegistry(variant));
        c.RootForTests!.UnhandledException += errors.Add;
        await Loaded<IView>(c, "xc-inner");
        await c.WaitFor(() => kept is { Handler: not null, IsLoaded: true }, "the retained view to load");
        var handler = kept.Handler;

        async Task Step(string what, Action first, Action then, bool inInner)
        {
            Exception? thrown = null;
            try
            {
                first();
                then();
            }
            catch (Exception ex) { thrown = ex; }
            await c.WaitFor(() => kept.IsLoaded, $"the retained view to load ({what})");
            await c.Settle(400);
            Check(thrown is null && errors.Count == 0, $"{what}: no exception ({thrown?.Message}; {string.Join(" | ", errors.Select(e => e.Message))})");
            Check(ReferenceEquals(kept.Handler, handler), $"{what}: the same handler");
            var underInner = false;
            for (Microsoft.Maui.Controls.Element? e = kept.Parent; e is not null; e = e.Parent) underInner |= ReferenceEquals(e, inner);
            Check(underInner == inInner, $"{what}: under the {(inInner ? "inner" : "outer")} root");
            var frame = Platform.WindowFrame(kept);
            Check(frame.Width > 0 && frame.Height > 0, $"{what}: laid out in the window ({frame})");
        }

        await Step("into the inner root, the new root rendered first", () => inner.Render(Inner(true)), () => c.Render(Outer(false)), inInner: true);
        await Step("back out, the new root rendered first", () => c.Render(Outer(true)), () => inner.Render(Inner(false)), inInner: false);
        await Step("into the inner root, the old root rendered first", () => c.Render(Outer(false)), () => inner.Render(Inner(true)), inInner: true);
        await Step("back out, the old root rendered first", () => inner.Render(Inner(false)), () => c.Render(Outer(true)), inInner: false);
        Equal(0, kept.Disconnects, "disconnects of the retained view");
    }

    // ── XamlHost_Cells (N4, XH6) ────────────────────────────────────────────

    private sealed record CellProps(string Item);

    private static async Task XhCells(FixtureContext c)
    {
        var creates = 0;
        var contexts = new Dictionary<CLabel, XamlHostContext<CellProps>>(ReferenceEqualityComparer.Instance);
        var items = Enumerable.Range(0, 80).Select(i => $"item {i}").ToList();
        Element Cell(string item) => XamlHost(new CellProps(item), ctx =>
        {
            creates++;
            var label = new CLabel { BackgroundColor = MColors.LightBlue, HeightRequest = 44 };
            contexts[label] = ctx;
            return label;
        }, (label, p) => label.Text = p.Item);
        var list = CollectionView(items, i => i, Cell) with { ReuseItemTrees = true };
        c.Show(Grid("Auto,400", "*", Label("cells").AutomationId("xcl-top"), list.Grid(1, 0)), MauiHandlers.CreateRegistry());
        await Loaded<IView>(c, "xcl-top");
        await c.WaitFor(() => contexts.Count > 0, "a cell to realize");
        await c.Settle(600);
        var tickets = contexts.Select(p => (Label: p.Key, Shown: p.Key.Text, Ticket: p.Value.Capture())).ToList();
        Check(tickets.All(t => t.Ticket.TryGetProps(out var props) && props.Item == t.Shown), "every ticket taken now delivers its own item (the positive control)");

        var cv = c.Find<CollectionView>();
        for (var i = 10; i < 80; i += 10)
        {
            cv.ScrollTo(i, position: ScrollToPosition.End, animate: false);
            await c.Settle(250);
        }
        await c.Settle(600);
        var rebound = tickets.Where(t => t.Label.Text != t.Shown && contexts[t.Label].IsMounted).ToList();
        Check(rebound.Count > 0, $"a recycled cell shows another item now (creates {creates} for {items.Count} items)");
        Check(creates < items.Count, $"reused trees create fewer views than items ({creates})");
        foreach (var (label, shown, ticket) in rebound)
        {
            Check(!ticket.TryGetProps(out _), $"a ticket taken for '{shown}' delivers nothing once the cell shows '{label.Text}'");
            Check(contexts[label].Capture().TryGetProps(out var now) && now.Item == label.Text, $"a ticket taken after the rebind reaches the new item '{label.Text}'");
            Check(contexts[label].Props?.Item == label.Text, "a synchronous event reads the current owner's props");
        }
    }

    // ── OnMount_Behaviors (B1) ──────────────────────────────────────────────

    private static async Task XhBehaviors(FixtureContext c, string variant)
    {
        var events = new List<string>();
        Element Tree(int n, bool shown) => VStack(8, Label("ob").AutomationId("ob-top"),
            shown ? Entry($"text {n}").AutomationId("ob-entry")
                .OnMount(v => v.Behaviors.Add(new IopCountingBehavior(events, "plain")))
                .OnUnmount(v => v.Behaviors.Clear()) : null);
        c.Show(Tree(0, true), HostRegistry(variant));
        var entry = await Loaded<Entry>(c, "ob-entry");
        c.Render(Tree(1, true));
        c.Render(Tree(2, true));
        await c.Settle(400);
        Equal(1, entry.Behaviors.Count, "behaviors after three renders");
        Check(events.SequenceEqual(["plain:attach"]), $"attached once: [{string.Join(", ", events)}]");
        c.Render(Tree(3, false));
        await c.Settle(400);
        Check(events.SequenceEqual(["plain:attach", "plain:detach"]), $"OnUnmount detached it: [{string.Join(", ", events)}]");
        Equal(0, entry.Behaviors.Count, "behaviors after the unmount");
    }

    // ── Retained_DragClaims (OW6, R1) ───────────────────────────────────────

    private static async Task XhDragClaims(FixtureContext c)
    {
        IxRequireDragDriver();
        var failures = new List<string>();
        var log = new List<string>();
        try
        {
            foreach (var order in new[] { "host unmounted mid-drag", "drag dropped first" })
            {
                var kept = new DisconnectProbe("kept") { WidthRequest = 200, HeightRequest = 60, BackgroundColor = MColors.LightBlue, AutomationId = "xd-src" };
                var hosted = true;
                var changed = false;
                void Change()
                {
                    if (changed || order != "host unmounted mid-drag") return;
                    changed = true;
                    MainThread.BeginInvokeOnMainThread(() => { hosted = false; c.Render(Tree()); });
                }
                Element Tree() => VStack(12,
                    hosted ? XamlHost(kept).OnDragStart(() => new IxToken("x")).WithKey("k") : null,
                    Label("trigger").AutomationId("xd-trigger").Width(200).Height(90).BackgroundColor(MColors.Yellow).OnDragEnter(_ => Change()),
                    Label("drop here").AutomationId("xd-drop").Width(200).Height(90).BackgroundColor(MColors.LightGreen).OnDrop<LabelElement, IxToken>(_ => { })).Padding(20);
                c.Unmount(keepWindowPage: true);
                c.Show(Tree(), MauiHandlers.CreateRegistry());
                await c.WaitFor(() => kept is { IsLoaded: true, Handler: not null }, "the retained source to load");
                await c.Settle(600);
                var handler = kept.Handler;
                var terminals = DragSessions.Terminals;
                await IxDragTo(kept, DesktopPlatform.Frame(kept).Center, DesktopPlatform.Frame(c.ById<IView>("xd-drop")).Center);
                await IxUntil(() => DragSessions.Terminals > terminals, 25000);
                await c.Settle(600);
                if (order == "drag dropped first")
                {
                    if (!HandlerProperties.GetDisconnectPolicy(kept).Equals(HandlerDisconnectPolicy.Manual)) failures.Add($"{order}: Manual while the host's claim lives");
                    hosted = false;
                    c.Render(Tree());
                    await c.Settle(600);
                }
                log.Add($"{order}: terminals {DragSessions.Terminals - terminals}, changed {changed}, policy set {kept.IsSet(HandlerProperties.DisconnectPolicyProperty)}, handler same {ReferenceEquals(kept.Handler, handler)}, disconnects {kept.Disconnects}");
                void Expect(bool ok, string what) { if (!ok) failures.Add($"{order}: {what}"); }
                Expect(DragSessions.Terminals - terminals == 1, "exactly one terminal");
                if (order == "host unmounted mid-drag") Expect(changed, "the host unmounted mid-drag (the positive control)");
                Expect(!kept.IsSet(HandlerProperties.DisconnectPolicyProperty), "the app's policy is back (unset)");
                Expect(ReferenceEquals(kept.Handler, handler), "the same handler");
                Expect(kept.Disconnects == 0, "never disconnected");
                hosted = true;
                c.Render(Tree());
                await c.WaitFor(() => kept.IsLoaded, "the retained source re-hosted");
                Expect(ReferenceEquals(kept.Handler, handler), "re-hosted with the same handler");
            }
            Check(failures.Count == 0, string.Join("\n", failures));
        }
        finally
        {
            A11yDump("Retained_DragClaims", log);
        }
    }

    // ── ReactorView_Lifecycle, ReactorPage_Lifecycle (V2, RV3–RV4, RP1) ─────

    public sealed record LifeProps(List<string> Log, string Name);

    public sealed class LifeComponent : Component<LifeProps>
    {
        public override Element Render()
        {
            var id = UseRef(0);
            if (id.Current == 0) id.Current = Interlocked.Increment(ref s_mounts);
            var mounts = id.Current;
            Props.Log.Add($"render #{mounts}");
            UseEffect(() => () => Props.Log.Add($"cleanup #{mounts}"), Array.Empty<object>());
            return Label($"{Props.Name} #{mounts}").AutomationId($"{Props.Name}-label");
        }
    }

    private static int s_mounts;

    private static async Task RvLifecycle(FixtureContext c, string variant, bool page)
    {
        var log = new List<string>();
        var name = page ? "rp" : "rv";
        ReactorView? view = null;
        ReactorPage? reactorPage = null;
        var other = new VerticalStackLayout();
        ContentPage hostPage;
        if (page) hostPage = reactorPage = new ReactorPage(Component<LifeComponent, LifeProps>(new(log, name)), HostRegistry(variant)) { Title = "host" };
        else
        {
            view = new ReactorView(Component<LifeComponent, LifeProps>(new(log, name)), HostRegistry(variant));
            hostPage = new ContentPage { Title = "host", Content = new VerticalStackLayout { Children = { view, other } } };
        }
        Check(!(view?.IsMounted ?? reactorPage!.IsMounted), "nothing mounts before the host has services (its window's)");
        var nav = new NavigationPage(new ContentPage { Title = "root", Content = new CLabel { Text = "root" } });
        c.Pages.Set(nav);
        await c.WaitFor(() => nav.IsLoaded, "the navigation page");
        await nav.PushAsync(hostPage, false);
        await Loaded<IView>(c, $"{name}-label");
        await c.Settle(300);
        string Take() { var s = string.Join(", ", log); log.Clear(); return s; }
        var mounted = Take();
        Check(mounted.StartsWith("render #", StringComparison.Ordinal), $"mounted at the connection: [{mounted}]");

        await nav.PushAsync(new ContentPage { Content = new CLabel { Text = "cover" } }, false);
        await c.Settle(800);
        await nav.PopAsync(false);
        await c.Settle(600);
        Check(Take() == "", "a cover and an uncover keep the tree (no cleanup, no render)");

        if (view is not null)
        {
            var stack = (VerticalStackLayout)hostPage.Content;
            stack.Remove(view);
            other.Add(view);
            await c.Settle(600);
            Check(Take() == "", "a view moved between layouts keeps its tree (Unloaded never unmounts)");
        }

        await nav.PopAsync(false);
        await c.WaitFor(() => log.Any(l => l.StartsWith("cleanup", StringComparison.Ordinal)), "the popped host's tree to unmount");
        var popped = Take();
        await nav.PushAsync(hostPage, false);
        await c.WaitFor(() => log.Any(l => l.StartsWith("render", StringComparison.Ordinal)), "the re-pushed host's tree to remount");
        var repushed = Take();
        Check(popped.StartsWith("cleanup #", StringComparison.Ordinal) && repushed.StartsWith("render #", StringComparison.Ordinal) && repushed != mounted,
            $"a pop unmounts [{popped}] and a re-push remounts fresh [{repushed}] (first [{mounted}])");

        VisualElement host = (VisualElement?)view ?? reactorPage!;
        HandlerProperties.SetDisconnectPolicy(host, HandlerDisconnectPolicy.Manual);
        await nav.PopAsync(false);
        await c.Settle(800);
        Check(!log.Any(l => l.StartsWith("cleanup", StringComparison.Ordinal)), $"a Manual host keeps its tree across a pop: [{string.Join(", ", log)}]");
        host.ClearValue(HandlerProperties.DisconnectPolicyProperty);
        await nav.PushAsync(hostPage, false);
        await c.Settle(600);
        Take();

        if (view is not null) view.Unmount(); else reactorPage!.Unmount();
        Check(Take().StartsWith("cleanup #", StringComparison.Ordinal), "an explicit Unmount runs the cleanups");
        await nav.PopAsync(false);
        await c.Settle(600);
        await nav.PushAsync(hostPage, false);
        await c.Settle(800);
        Check(Take() == "", "an explicit Unmount survives a pop and a re-push");
        await nav.PopAsync(false);
        await c.Settle(300);
    }

    // ── ReactorView_Sizing (V1) ─────────────────────────────────────────────

    private static async Task RvSizing(FixtureContext c, string variant)
    {
        var view = new ReactorView(VStack(Label("short").AutomationId("rs-label")), HostRegistry(variant));
        var below = new CLabel { Text = "below", AutomationId = "rs-below" };
        c.ShowNative(new VerticalStackLayout { Children = { view, below } });
        await Loaded<IView>(c, "rs-label");
        await c.Settle(400);
        var height = Platform.Size(view).Height;
        var y0 = Platform.WindowFrame(below).Y;
        Check(height > 0, $"the view measures to its content ({height})");
        view.Render(VStack(Label("short").AutomationId("rs-label"), Label("a second line"), Label("a third line")));
        await c.WaitFor(() => Platform.WindowFrame(below).Y > y0 + 10, "the view to grow with its content and push the label below");
        Check(Platform.Size(view).Height > height + 10, "the view grew");
    }

    // ── ReactorView_Nested (V3, RV8) ────────────────────────────────────────

    private static readonly Context<string> NestedTheme = new("unset");

    private static async Task RvNested(FixtureContext c, string variant)
    {
        var seen = new List<string>();
        Element Reader() => RenderEachTime(ctx =>
        {
            var theme = ctx.UseContext(NestedTheme);
            var window = ctx.UseContext(MauiContexts.Window);
            var scoped = ctx.UseService<InteropScoped>();
            seen.Add($"{theme}|{(ReferenceEquals(window, c.Window) ? "window" : "other")}|{scoped.Id}");
            return Label("nested").AutomationId("rn-label");
        });
        ReactorView? nested = null;
        var page = new ReactorPage(NestedTheme.Provide("blue", VStack(Label("outer").AutomationId("rn-top"),
            XamlHost(0, ctx => { nested = ctx.CreateReactorView(Reader()); return new CContentView { Content = nested }; }))), HostRegistry(variant));
        c.Pages.Set(page);
        await Loaded<IView>(c, "rn-label");
        var windowScoped = c.Window.Handler!.MauiContext!.Services.GetService<InteropScoped>()!;
        Check(seen.Count > 0 && seen[^1] == $"blue|window|{windowScoped.Id}", $"the nested tree reads the outer context, the window and the window's scope: [{string.Join(", ", seen)}] (window's scoped #{windowScoped.Id})");
        page.Render(NestedTheme.Provide("blue", VStack(Label("outer").AutomationId("rn-top"))));
        await c.Settle(400);
        Check(nested is { IsMounted: false }, "the nested tree unmounts with its owner");
        page.Unmount();
    }

    // ── Services_Scope (S1, SV1–SV3) ────────────────────────────────────────

    private static async Task SvScope(FixtureContext c)
    {
        var resolved = new List<string>();
        Element Reader(string host) => RenderEachTime(ctx =>
        {
            resolved.Add($"{host}:{ctx.UseService<InteropScoped>().Id}");
            return Label(host).AutomationId($"sv-{host}");
        });
        var page = new ReactorPage(VStack(Reader("page"), XamlHost(new ReactorView(Reader("view")))));
        Check(!page.IsMounted && resolved.Count == 0, "no host mounts before it has a scope");
        c.Pages.Set(page);
        await Loaded<IView>(c, "sv-view");
        var windowScoped = c.Window.Handler!.MauiContext!.Services.GetService<InteropScoped>()!;
        Check(resolved.Contains($"page:{windowScoped.Id}") && resolved.Contains($"view:{windowScoped.Id}"),
            $"each host resolves the window's scoped instance from its first render: [{string.Join(", ", resolved)}] (window's #{windowScoped.Id})");
        Check(resolved.All(r => r.EndsWith($":{windowScoped.Id}", StringComparison.Ordinal)), "no render resolved from another provider");
        page.Unmount();
    }

    // ── Services_TwoWindows (S2, SV5, SV6) ──────────────────────────────────

    private static async Task SvTwoWindows(FixtureContext c)
    {
#if IOS || MACCATALYST
        if (!UIKit.UIApplication.SharedApplication.SupportsMultipleScenes) throw new SkipException("no multiple scenes (a ReactorInterop=true build on an iPad or a Mac)");
        if (DeviceInfo.Idiom == DeviceIdiom.Phone) throw new SkipException("an iPhone shows one window");
        if (DeviceInfo.Idiom == DeviceIdiom.Tablet && Environment.GetEnvironmentVariable("REACTOR_IOP_IPAD_WINDOWS") != "1")
        {
            PendingManual("Services_TwoWindows on the iPad (the simulator backgrounds the app on OpenWindow; spec 907 §8)");
            throw new SkipException("the iPad simulator backgrounds the app on OpenWindow; PENDING-MANUAL");
        }
#else
        if (OperatingSystem.IsAndroid()) throw new SkipException("Android opens no second window here");
#endif
        var events = new List<string>();
        void Note(string s) { lock (InteropScopedDisposable.Events) InteropScopedDisposable.Events.Add(s); }
        lock (InteropScopedDisposable.Events) InteropScopedDisposable.Events.Clear();
        Element Reader(string host) => RenderEachTime(ctx =>
        {
            var scoped = ctx.UseService<InteropScopedDisposable>();
            ctx.UseEffect(() => () => Note($"{host} cleanup (#{scoped.Id})"), Array.Empty<object>());
            events.Add($"{host}:{scoped.Id}");
            return Label(host).AutomationId($"tw-{host}");
        });
        var moving = new ReactorView(Reader("moving"));
        var host1 = new VerticalStackLayout { Children = { moving } };
        c.ShowNative(host1);
        await Loaded<IView>(c, "tw-moving");
        var host2 = new VerticalStackLayout();
        var second = new Window(new ContentPage { Content = new VerticalStackLayout { Children = { host2, new ContentView { Content = new CLabel { Text = "two" } } } } }) { Title = "S2" };
        try
        {
            Application.Current!.OpenWindow(second);
            await c.WaitFor(() => second.Handler?.MauiContext is not null && host2.IsLoaded, "the second window to open", 10000);
            var sp1 = c.Window.Handler!.MauiContext!.Services;
            var sp2 = second.Handler!.MauiContext!.Services;
            var id1 = sp1.GetService<InteropScopedDisposable>()!.Id;
            var id2 = sp2.GetService<InteropScopedDisposable>()!.Id;
            Check(id1 != id2, $"the windows' scopes differ (#{id1}, #{id2})");
            Check(events.Contains($"moving:{id1}"), $"the view in window one resolved window one's scope: [{string.Join(", ", events)}]");

            events.Clear();
            host1.Remove(moving);
            host2.Add(moving);
            await c.WaitFor(() => events.Contains($"moving:{id2}"), "the moved view to remount under window two's scope");
            lock (InteropScopedDisposable.Events) Check(InteropScopedDisposable.Events.Contains($"moving cleanup (#{id1})"), "the moved view's tree under window one's scope was unmounted");

            lock (InteropScopedDisposable.Events) InteropScopedDisposable.Events.Clear();
            Application.Current.CloseWindow(second);
            await c.WaitFor(() => { lock (InteropScopedDisposable.Events) return InteropScopedDisposable.Events.Any(e => e.StartsWith("scope disposed", StringComparison.Ordinal)); }, "window two's scope to be disposed", 10000);
            List<string> order;
            lock (InteropScopedDisposable.Events) order = [.. InteropScopedDisposable.Events];
            var cleanup = order.IndexOf($"moving cleanup (#{id2})");
            var disposed = order.IndexOf($"scope disposed (#{id2})");
            Check(cleanup >= 0 && disposed > cleanup, $"the tree's cleanup ran before its scope's disposal: [{string.Join(", ", order)}]");
        }
        finally
        {
            moving.Unmount();
        }
    }
}
