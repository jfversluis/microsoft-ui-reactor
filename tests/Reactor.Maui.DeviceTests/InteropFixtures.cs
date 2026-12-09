using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CContentView = Microsoft.Maui.Controls.ContentView;
using CLabel = Microsoft.Maui.Controls.Label;

namespace Reactor.Maui.DeviceTests;

// Spec 907 §3.6 (4f-1): interop gate fixtures. Both registries; no assertion retries; every zero check has its positive
// control in the same fixture.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> InteropFixtures() =>
    [
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Release_CachedDescriptor_Covered [{v}]", c => ReleaseCachedCovered(c, v), 120)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Release_CachedDescriptor_OffWindowRoot [{v}]", c => ReleaseCachedOffWindow(c, v), 120)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"N8_Recovery [{v}]", c => N8Recovery(c, v), 120)),
    ];

    /// <summary>A public descriptor whose <c>create</c> returns the view it is given: the releasing shape that exists today (N7).</summary>
    internal sealed record CachedDescriptorElement(View View) : ViewElement
    {
        public static ControlDescriptor<CachedDescriptorElement, View> Descriptor() => new(static e => e.View);
    }

    private static ElementHandlerRegistry CachedRegistry(string variant)
    {
        var registry = variant == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();
        registry.Register(CachedDescriptorElement.Descriptor());
        return registry;
    }

    /// <summary>A view that counts the times MAUI disconnects its handler (a change to no handler).</summary>
    internal sealed class DisconnectProbe : CContentView
    {
        public DisconnectProbe(string name)
        {
            Content = new CLabel { Text = name };
            HandlerChanging += (_, e) =>
            {
                if (e.OldHandler is not null && e.NewHandler is null) Disconnects++;
            };
        }

        public int Disconnects { get; private set; }
    }

    /// <summary>
    /// Spec 907 OW1/OW2, decision Q8 (N7): a cached instance moved between two parents in one render, inside a
    /// <c>ReactorPage</c> on a <c>NavigationPage</c>; then a page pushed over it and popped; then removed for good. The moved
    /// handler is the same object after the move, the cover and the pop (Android's Unloaded/Loaded flicker at the move
    /// included); the removal raises nothing and disconnects it exactly once. Positive control: an unmoved sibling.
    /// </summary>
    private static async Task ReleaseCachedCovered(FixtureContext c, string variant)
    {
        var probe = new DisconnectProbe("moved");
        var sibling = new DisconnectProbe("sibling");
        var errors = new List<Exception>();
        Element Tree(int at) => VStack(8,
            Label("cached").AutomationId("cached-top"),
            VStack(at == 0 ? new CachedDescriptorElement(probe) { Key = "m" } : null, new CachedDescriptorElement(sibling) { Key = "s" }),
            VStack(at == 1 ? new CachedDescriptorElement(probe) { Key = "m" } : null));
        var page = new ReactorPage(Tree(0), CachedRegistry(variant));
        page.UnhandledException += errors.Add;
        try
        {
            var nav = new NavigationPage(page);
            c.Pages.Set(nav);
            await c.WaitFor(() => probe.Handler is not null && sibling.Handler is not null && probe.IsLoaded, "both views to connect");
            var handler = probe.Handler;

            page.Render(Tree(1));
            await c.WaitFor(() => probe.IsLoaded && probe.Parent is not null, "the moved view to load in its new parent");
            await c.Settle(600);
            Check(ReferenceEquals(probe.Handler, handler), $"the moved view kept its handler through the move (disconnects {probe.Disconnects})");

            await nav.PushAsync(new ContentPage { Content = new CLabel { Text = "cover" } }, false);
            await c.WaitFor(() => !probe.IsLoaded, "the covered view to unload");
            await c.Settle(600);
            Check(ReferenceEquals(probe.Handler, handler), $"the moved view kept its handler while covered (disconnects {probe.Disconnects})");

            await nav.PopAsync(false);
            await c.WaitFor(() => probe.IsLoaded, "the uncovered view to load");
            await c.Settle(600);
            Check(ReferenceEquals(probe.Handler, handler), $"the moved view kept its handler after the pop (disconnects {probe.Disconnects})");
            Equal(0, probe.Disconnects, "disconnects of the moved view before its removal");
            Check(sibling.Handler is not null, "the unmoved sibling stayed connected (the cover alone disconnects nothing)");

            Exception? thrown = null;
            try { page.Render(Tree(-1)); }
            catch (Exception ex) { thrown = ex; }
            await c.WaitFor(() => probe.Handler is null, "the removed view to be disconnected");
            await c.Settle(600);
            Check(thrown is null, $"the removal raised nothing: {thrown}");
            Check(errors.Count == 0, $"no unhandled errors: {string.Join(" | ", errors.Select(e => e.Message))}");
            Equal(1, probe.Disconnects, "disconnects of the removed view");
            Check(sibling.Handler is not null, "the sibling is still connected after the removal");
        }
        finally
        {
            page.Unmount();
        }
    }

    /// <summary>
    /// Spec 907 OW2's immediate path: the cached instance moved into a nested root whose host isn't in a window (so the
    /// removal finds it unloaded and would disconnect it at once), then back. It keeps its handler both ways; positive
    /// control: removed for good from the window, it is disconnected once.
    /// </summary>
    private static async Task ReleaseCachedOffWindow(FixtureContext c, string variant)
    {
        var probe = new DisconnectProbe("moved");
        var errors = new List<Exception>();
        var registry = CachedRegistry(variant);
        Element Outer(bool shown) => VStack(8, Label("outer").AutomationId("cached-outer"), shown ? new CachedDescriptorElement(probe) : null);
        Element Inner(bool shown) => VStack(shown ? new CachedDescriptorElement(probe) : null);
        c.Show(Outer(true), registry);
        c.RootForTests!.UnhandledException += errors.Add;
        var holder = new CContentView();
        var nested = new ReactorRoot(registry, new MauiRenderScheduler(c.Window.Dispatcher), native => holder.Content = native is null ? null : Props.AsView(native));
        nested.UnhandledException += errors.Add;
        try
        {
            await c.WaitFor(() => probe.Handler is not null && probe.IsLoaded, "the view to connect");
            var handler = probe.Handler;

            // Into the off-window root first (its node takes the view from the outer parent), then out of the outer tree.
            nested.Render(Inner(true));
            c.Render(Outer(false));
            await c.Settle(600);
            Check(!probe.IsLoaded, "the view is out of the window, in the nested root");
            Check(probe.Parent is not null && probe.Parent is not Microsoft.Maui.Controls.Page, $"the view has the nested root's parent ({probe.Parent?.GetType().Name ?? "null"})");
            Check(ReferenceEquals(probe.Handler, handler), $"the view kept its handler in the off-window root (disconnects {probe.Disconnects})");

            // And back: the outer tree takes it from the nested root, then the nested root lets go.
            c.Render(Outer(true));
            nested.Render(Inner(false));
            await c.WaitFor(() => probe.IsLoaded, "the view to load in the window again");
            await c.Settle(600);
            Check(ReferenceEquals(probe.Handler, handler), $"the view kept its handler back in the window (disconnects {probe.Disconnects})");
            Equal(0, probe.Disconnects, "disconnects before the removal");

            c.Render(Outer(false));
            await c.WaitFor(() => probe.Handler is null, "the removed view to be disconnected");
            Equal(1, probe.Disconnects, "disconnects of the removed view");
            Check(errors.Count == 0, $"no unhandled errors: {string.Join(" | ", errors.Select(e => e.Message))}");
        }
        finally
        {
            nested.Unmount();
        }
    }

    /// <summary>
    /// Spec 907 RP2, N8: a <c>ReactorPage</c> replaced as the window's page (MAUI disconnects its tree) and shown again. The
    /// tree's direct label is back on screen (a platform view in the window with a non-empty frame), and a later removal
    /// of a child raises nothing and disconnects it once. Positive control: the plain-MAUI replacement page showed.
    /// </summary>
    private static async Task N8Recovery(FixtureContext c, string variant)
    {
        var probe = new DisconnectProbe("removed");
        var errors = new List<Exception>();
        Element Tree(bool withProbe) => VStack(8,
            Label("n8").AutomationId("n8r-top"),
            withProbe ? new CachedDescriptorElement(probe) { Key = "p" } : null,
            Label("sibling").AutomationId("n8r-sibling"));
        var page = new ReactorPage(Tree(true), CachedRegistry(variant));
        page.UnhandledException += errors.Add;
        try
        {
            c.Pages.Set(page);
            await Loaded<IView>(c, "n8r-sibling");
            await c.WaitFor(() => probe.Handler is not null, "the probe to connect");

            var elsewhere = new ContentPage { Content = new CLabel { Text = "elsewhere", AutomationId = "n8r-elsewhere" } };
            c.Pages.Set(elsewhere);
            await c.WaitFor(() => elsewhere.IsLoaded && page.Handler is null, "the replacement page to show and the ReactorPage to be disconnected");

            c.Pages.Set(page);
            var sibling = await Loaded<IView>(c, "n8r-sibling");
            await c.WaitFor(() => Platform.WindowFrame(sibling) is { Width: > 0, Height: > 0 }, "the sibling to be laid out again");
            var frame = Platform.WindowFrame(sibling);
            Check(frame.Y >= 0 && frame.X >= 0, $"the sibling is in the window ({frame})");
            await c.WaitFor(() => probe.Handler is not null, "the probe to reconnect");

            var before = probe.Disconnects;
            Exception? thrown = null;
            try { page.Render(Tree(false)); }
            catch (Exception ex) { thrown = ex; }
            await c.WaitFor(() => probe.Handler is null, "the removed probe to be disconnected");
            await c.Settle(400);
            Check(thrown is null, $"the removal raised nothing: {thrown}");
            Check(errors.Count == 0 && c.UnhandledErrors.Count == 0,
                $"no unhandled errors: {string.Join(" | ", errors.Concat(c.UnhandledErrors).Select(e => e.Message))}");
            Equal(before + 1, probe.Disconnects, "disconnects of the removed probe by its removal");
        }
        finally
        {
            page.Unmount();
        }
    }
}
