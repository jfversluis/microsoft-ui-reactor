using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CLabel = Microsoft.Maui.Controls.Label;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 907 revision 1 (4f): the rows the design review asked for. N9: an app-owned view under a host that never releases
// it (a prototype of OW3), through leaf removal, ancestor removal, page disconnection, re-hosting and cross-root moves.
// S2: two windows (scopes, a host moved between them, a window's scope disposal). B6: a behavior inserted into a view that
// is already loaded. The library rows (X2b, T2b) are in InteropCharacterization.Rev1.Libraries.cs.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> InteropRev1Fixtures() =>
    [
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_N9_AppOwned [{v}]", c => IopAppOwned(c, v), 240, OnDemand: true)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_N10_CrossRoot [{v}]", c => IopCrossRoot(c, v), 120, OnDemand: true)),
        new("Characterize_Iop_S2_TwoWindows", IopTwoWindows, 120, OnDemand: true),
        .. new[] { "unsubscribed", "subscribed" }.Select(v => new Fixture($"Characterize_Iop_B6_LateBehavior [{v}]", c => IopLateBehavior(c, v), 90, OnDemand: true)),
        .. InteropRev1LibraryFixtures(),
    ];

    /// <summary>
    /// PROTOTYPE of OW3: the registry's release skips the objects in <paramref name="appOwned"/> (a leaf release only; what
    /// MAUI's own recursive walks do to them is what N9 measures).
    /// </summary>
    private static ElementHandlerRegistry IopOwningRegistry(string variant, HashSet<object> appOwned)
    {
        var registry = IopRegistry(variant);
        var release = registry.ReleaseNative;
        registry.ReleaseNative = native =>
        {
            if (appOwned.Contains(native)) return;
            release?.Invoke(native);
        };
        return registry;
    }

    /// <summary>Whether the view's outermost platform view is in a window, and under which platform parent.</summary>
    private static string IopAttached(IView view)
    {
#if IOS || MACCATALYST
        var outer = ((view.Handler as IViewHandler)?.ContainerView ?? view.Handler?.PlatformView) as UIKit.UIView;
        return outer is null ? "no platform view" : $"{(outer.Window is null ? "detached" : "in a window")} under {outer.Superview?.GetType().Name ?? "nothing"}";
#elif ANDROID
        var outer = ((view.Handler as IViewHandler)?.ContainerView ?? view.Handler?.PlatformView) as Android.Views.View;
        return outer is null ? "no platform view" : $"{(outer.IsAttachedToWindow ? "in a window" : "detached")} under {outer.Parent?.GetType().Name ?? "nothing"}";
#else
        return "?";
#endif
    }

    // ── N9: app-owned views under a non-releasing host ─────────────────────

    /// <summary>
    /// N9: with a host that never releases app-owned views: (a) the view's own removal; (b) its ancestor's removal, without
    /// and with HandlerDisconnectPolicy.Manual, then the view re-hosted in a new parent; (c) its page popped, without and with
    /// Manual, then re-hosted. Positive control for (a): a Reactor-owned sibling is released.
    /// </summary>
    private static async Task IopAppOwned(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var events = new List<string>();
        var owned = new HashSet<object>(ReferenceEqualityComparer.Instance);
        ReactorPage? page = null;
        try
        {
            // (a) Leaf removal.
            var app = new LifeProbe(events, "A");
            owned.Add(app);
            LifeProbe? mine = null;
            Element Leaf(bool show) => VStack(8, Label("n9").AutomationId("n9-top"),
                show ? new ProtoNative(() => app) { Key = "a" } : null,
                show ? new ProtoNative(() => mine = new LifeProbe(events, "R")) { Key = "r" } : null);
            c.Show(Leaf(true), IopOwningRegistry(variant, owned));
            await c.WaitFor(() => app.Handler is not null && mine?.Handler is not null, "both probes to connect");
            await c.Settle(300);
            IopTake(events);
            c.Render(Leaf(false));
            await c.Settle(800);
            log.Add($"(a) leaf removal: app-owned handler {(app.Handler is null ? "null" : "kept")}, Reactor-owned (positive control) {(mine!.Handler is null ? "null" : "kept")}; events {IopTake(events)}");
            c.Unmount();
            await c.Settle(300);

            // (b) Ancestor removal, then a re-host in a new parent of the same root.
            foreach (var manual in new[] { false, true })
            {
                var name = manual ? "M" : "B";
                var p = new LifeProbe(events, name);
                owned.Add(p);
                if (manual) HandlerProperties.SetDisconnectPolicy(p, HandlerDisconnectPolicy.Manual);
                Element Ancestor(int phase) => VStack(8, Label("n9b").AutomationId("n9b-top"),
                    phase == 0 ? VStack(Label("ancestor"), new ProtoNative(() => p) { Key = "p" }) with { Key = "anc" } : null,
                    phase == 2 ? VStack(Label("new parent"), new ProtoNative(() => p) { Key = "p" }) with { Key = "new" } : null);
                c.Show(Ancestor(0), IopOwningRegistry(variant, owned));
                await c.WaitFor(() => p.Handler is not null, "the probe to connect");
                await c.Settle(300);
                var h0 = p.Handler;
                IopTake(events);
                c.Render(Ancestor(1));
                await c.Settle(900);
                log.Add($"(b) ancestor removed, Manual {manual}: handler {(p.Handler is null ? "null" : ReferenceEquals(p.Handler, h0) ? "kept" : "another")}; {IopAttached(p)}; events {IopTake(events)}");
                Exception? rehost = null;
                try
                {
                    c.Render(Ancestor(2));
                    await c.Settle(900);
                }
                catch (Exception ex) { rehost = ex; }
                log.Add($"    re-hosted in a new parent: error {rehost?.GetType().Name} {rehost?.Message}; handler {(p.Handler is null ? "null" : ReferenceEquals(p.Handler, h0) ? "the same" : "another")}; {IopAttached(p)}; " +
                    $"events {IopTake(events)}; unhandled [{string.Join("; ", c.UnhandledErrors.Select(e => e.GetType().Name + ": " + e.Message))}]");
                c.UnhandledErrors.Clear();
                c.Unmount();
                await c.Settle(300);
            }

            // (c) The page popped, then a re-host in the fixture's root.
            foreach (var manual in new[] { false, true })
            {
                var name = manual ? "PM" : "P";
                var p = new LifeProbe(events, name);
                owned.Add(p);
                if (manual) HandlerProperties.SetDisconnectPolicy(p, HandlerDisconnectPolicy.Manual);
                var root = new ContentPage { Content = new CLabel { Text = "root" } };
                var nav = new NavigationPage(root);
                c.Pages.Set(nav);
                await c.WaitFor(() => root.IsLoaded, "the root page");
                page = new ReactorPage(VStack(Label("pushed"), new ProtoNative(() => p) { Key = "p" }), IopOwningRegistry(variant, owned));
                await nav.PushAsync(page, false);
                await c.WaitFor(() => p.Handler is not null, "the probe to connect");
                await c.Settle(300);
                var h0 = p.Handler;
                IopTake(events);
                await nav.PopAsync(false);
                await c.Settle(1500);
                log.Add($"(c) page popped, Manual {manual}: handler {(p.Handler is null ? "null" : ReferenceEquals(p.Handler, h0) ? "kept" : "another")}; page handler {(page.Handler is null ? "null" : "set")}; {IopAttached(p)}; events {IopTake(events)}");
                page.Unmount();
                page = null;
                Exception? rehost = null;
                try
                {
                    c.Show(VStack(Label("rehost").AutomationId("n9c-top"), new ProtoNative(() => p) { Key = "p" }), IopOwningRegistry(variant, owned));
                    await Loaded<IView>(c, "n9c-top");
                    await c.Settle(900);
                }
                catch (Exception ex) { rehost = ex; }
                log.Add($"    re-hosted in another root: error {rehost?.GetType().Name} {rehost?.Message}; handler {(p.Handler is null ? "null" : ReferenceEquals(p.Handler, h0) ? "the same" : "another")}; {IopAttached(p)}; " +
                    $"events {IopTake(events)}; unhandled [{string.Join("; ", c.UnhandledErrors.Select(e => e.GetType().Name + ": " + e.Message))}]");
                c.UnhandledErrors.Clear();
                c.Unmount();
                await c.Settle(300);
                if (manual) p.DisconnectHandlers();
            }
            Check(log.Count >= 5, "every case ran");
        }
        finally
        {
            page?.Unmount();
            IopDump($"N9 app-owned [{variant}]", log);
        }
    }

    // ── N10: an app-owned view moved between two roots ─────────────────────

    /// <summary>
    /// N10: an app-owned view (non-releasing host) moved from the fixture's root to a nested root (a prototype ReactorView), in
    /// both orders of the two roots' renders: the new root first, then the old; and the old first, then the new.
    /// </summary>
    private static async Task IopCrossRoot(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var events = new List<string>();
        var owned = new HashSet<object>(ReferenceEqualityComparer.Instance);
        try
        {
            foreach (var newFirst in new[] { true, false })
            {
                var p = new LifeProbe(events, newFirst ? "N" : "O");
                owned.Add(p);
                ProtoReactorView? inner = null;
                var registry = IopOwningRegistry(variant, owned);
                Element Inner(bool withProbe) => VStack(Label("inner root").AutomationId("n10-inner"), withProbe ? new ProtoNative(() => p) { Key = "p" } : null);
                Element Outer(bool withProbe) => VStack(8, Label("outer root").AutomationId("n10-outer"),
                    withProbe ? new ProtoNative(() => p) { Key = "p" } : null,
                    new ProtoNative(() => inner = new ProtoReactorView(Inner(false), IopOwningRegistry(variant, owned))) { Key = "inner" });
                c.Show(Outer(true), registry);
                await c.WaitFor(() => p.Handler is not null && inner is { Handler: not null }, "the probe and the inner root");
                await c.Settle(300);
                var h0 = p.Handler;
                IopTake(events);
                Exception? error = null;
                try
                {
                    if (newFirst) { inner!.Render(Inner(true)); c.Render(Outer(false)); }
                    else { c.Render(Outer(false)); inner!.Render(Inner(true)); }
                    await c.Settle(900);
                }
                catch (Exception ex) { error = ex; }
                log.Add($"{(newFirst ? "new root first" : "old root first")}: error {error?.GetType().Name} {error?.Message}; parent {p.Parent?.GetType().Name ?? "null"}; " +
                    $"handler {(p.Handler is null ? "null" : ReferenceEquals(p.Handler, h0) ? "the same" : "another")}; {IopAttached(p)}; events {IopTake(events)}; unhandled [{string.Join("; ", c.UnhandledErrors.Select(e => e.GetType().Name + ": " + e.Message))}]; inner log {string.Join(",", inner!.Log)}");
                c.UnhandledErrors.Clear();
                inner.Unmount();
                c.Unmount();
                await c.Settle(300);
                p.DisconnectHandlers();
            }
            Check(log.Count == 2, "both orders ran");
        }
        finally
        {
            IopDump($"N10 cross-root move [{variant}]", log);
        }
    }

    // ── S2: two windows ────────────────────────────────────────────────────

    private sealed class ScopeEffect : Component
    {
        public override Element Render()
        {
            UseEffect(() =>
            {
                lock (InteropScopedDisposable.Events) InteropScopedDisposable.Events.Add("tree effect");
                return () => { lock (InteropScopedDisposable.Events) InteropScopedDisposable.Events.Add("tree cleanup"); };
            });
            return Label("scope effect").AutomationId("s2-tree");
        }
    }

    /// <summary>
    /// S2: a second window (iPad, Mac): each window's scope; whether a window's provider object is stable; a prototype
    /// ReactorView moved from one window to the other (what MAUI does to its handler and scope); the second window closed (the
    /// order of Destroying, the Reactor view's handler, and the scope's disposal).
    /// </summary>
    private static async Task IopTwoWindows(FixtureContext c)
    {
        var log = new List<string>();
        Window? second = null;
        ProtoReactorView? view = null;
        void Note(string s) { lock (InteropScopedDisposable.Events) InteropScopedDisposable.Events.Add(s); }
        try
        {
#if IOS || MACCATALYST
            if (!UIKit.UIApplication.SharedApplication.SupportsMultipleScenes) throw new SkipException("no multiple scenes (a ReactorInterop=true build on an iPad or a Mac)");
            if (DeviceInfo.Idiom == DeviceIdiom.Phone) throw new SkipException("an iPhone shows one window");
            // On the iPad simulator OpenWindow sent the app to the background (the springboard showed and the run stalled,
            // runs/ipad-r1-stuck.log); measured on the Mac. REACTOR_IOP_IPAD_WINDOWS=1 retries it.
            if (DeviceInfo.Idiom == DeviceIdiom.Tablet && Environment.GetEnvironmentVariable("REACTOR_IOP_IPAD_WINDOWS") != "1")
                throw new SkipException("the iPad simulator backgrounds the app on OpenWindow (revision 1's run); measured on the Mac");
#else
            if (OperatingSystem.IsAndroid()) throw new SkipException("Android opens no second window here");
#endif
            lock (InteropScopedDisposable.Events) InteropScopedDisposable.Events.Clear();
            var host1 = new VerticalStackLayout { Children = { new CLabel { Text = "window one", AutomationId = "s2-one" } } };
            c.ShowNative(host1);
            await Loaded<IView>(c, "s2-one");
            var host2 = new VerticalStackLayout { Children = { new CLabel { Text = "window two" } } };
            second = new Window(new ContentPage { Content = host2 }) { Title = "S2" };
            second.Destroying += (_, _) => Note("window two Destroying");
            Application.Current!.OpenWindow(second);
            var opened = await IopWaitQuietly(c, () => second.Handler?.MauiContext is not null && host2.IsLoaded, 10000);
            if (!opened) { log.Add("the second window didn't open within 10 s"); return; }
            var sp1 = c.Window.Handler!.MauiContext!.Services;
            var sp2 = second.Handler!.MauiContext!.Services;
            var disposable2 = sp2.GetService<InteropScopedDisposable>();
            log.Add($"scopes: window one scoped {sp1.GetService<InteropScoped>()?.Id}, window two {sp2.GetService<InteropScoped>()?.Id}; providers the same object {ReferenceEquals(sp1, sp2)}; " +
                $"window one's provider read again is the same object {ReferenceEquals(sp1, c.Window.Handler.MauiContext.Services)}; window two's disposable #{disposable2?.Id}");

            view = new ProtoReactorView(Component<ScopeEffect>());
            host1.Add(view);
            await c.WaitFor(() => view.IsLoaded, "the Reactor view in window one");
            await c.Settle(300);
            var viewSp1 = view.Handler?.MauiContext?.Services;
            view.Log.Clear();
            host1.Remove(view);
            host2.Add(view);
            await c.Settle(1200);
            var viewSp2 = view.Handler?.MauiContext?.Services;
            log.Add($"the Reactor view moved to window two: its log [{string.Join(", ", view.Log)}]; its provider before is window one's {ReferenceEquals(viewSp1, sp1)} (scoped {viewSp1?.GetService<InteropScoped>()?.Id}), " +
                $"after is window two's {ReferenceEquals(viewSp2, sp2)} (scoped {viewSp2?.GetService<InteropScoped>()?.Id}); {IopAttached(view)}");
            view.Log.Clear();
            view.HandlerChanged += (_, _) => Note($"Reactor view handler {(view.Handler is null ? "null" : "set")}");
            view.Unloaded += (_, _) => Note("Reactor view Unloaded");
            Application.Current.CloseWindow(second);
            await c.Settle(2500);
            lock (InteropScopedDisposable.Events) log.Add($"window two closed, in order: [{string.Join(", ", InteropScopedDisposable.Events)}]");
            second = null;
            Check(true, "logged");
        }
        finally
        {
            view?.Unmount();
            if (second is not null) Application.Current!.CloseWindow(second);
            IopDump("S2 two windows", log);
        }
    }

    // ── B6: a behavior inserted into a loaded view ─────────────────────────

    /// <summary>
    /// B6: a plain and a platform behavior added to a hosted label that is already loaded, with and without another Loaded
    /// subscriber on it: does the platform behavior attach (MAUI attaches it at Loaded)? Then the view removed.
    /// </summary>
    private static async Task IopLateBehavior(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var events = new List<string>();
        try
        {
            var label = new CLabel { Text = "late", AutomationId = "b6-label", BackgroundColor = MColors.LightYellow };
            if (variant == "subscribed") label.Loaded += (_, _) => events.Add("app Loaded");
            Element Tree(bool show) => VStack(Label("b6").AutomationId("b6-top"), show ? new ProtoNative(() => label) { Key = "l" } : null);
            c.Show(Tree(true), IopRegistry("controls"));
            await c.WaitFor(() => label.IsLoaded && label.Handler is not null, "the label to load");
            await c.Settle(400);
            log.Add($"loaded: {IopTake(events)}");
            label.Behaviors.Add(new IopCountingBehavior(events, "plain"));
            label.Behaviors.Add(new IopCountingPlatformBehavior(events, "platform"));
            log.Add($"added to the loaded view, synchronously: {IopTake(events)}");
            await c.Settle(600);
            log.Add($"after 600 ms: {IopTake(events)}");
            c.Render(Tree(false));
            await c.Settle(800);
            log.Add($"removed by Reactor: {IopTake(events)}");
            Check(true, "logged");
        }
        finally
        {
            IopDump($"B6 late behavior [{variant}]", log);
        }
    }

#if !REACTOR_INTEROP
    private static IEnumerable<Fixture> InteropRev1LibraryFixtures() => [];
#endif
}
