using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>The README's interop snippets (spec 907 §3), as written there.</summary>
public sealed class ReadmeInteropSnippetTests
{
    public sealed record Order(string Id, string Title);

    public sealed class OrderStore
    {
        public List<Order> Orders { get; } = [new("1", "Tea")];
    }

    public sealed class Orders : Component
    {
        public override Element Render()
        {
            var store = UseService<OrderStore>();
            return CollectionView(store.Orders, o => o.Id, o => Label(o.Title));
        }
    }

    public sealed record QuantityProps(double Value, Action<double> OnChange);

    private sealed class Chart : IDrawable
    {
        public void Draw(ICanvas canvas, RectF dirtyRect) { }
    }

    [Fact]
    public void TheServicesSnippet_ResolvesTheStoreFromTheHostsServices()
    {
        var services = new TestServices();
        var store = new OrderStore();
        services.Factories[typeof(OrderStore)] = () => store;
        var page = new ReactorPage(Component<Orders>(), services: services);
        Assert.IsAssignableFrom<CollectionView>(page.Content);
        Assert.Equal([typeof(OrderStore)], services.Requests);
    }

    [Fact]
    public void TheXamlHostSnippets_HostTheViews_AndANativeEventReachesTheCurrentProps()
    {
        var chart = new Chart();
        var changes = new List<double>();
        double quantity = 1;
        Action<double> setQuantity = changes.Add;
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(VStack(
            XamlHost(() => new GraphicsView { Drawable = chart }, v => ((GraphicsView)v).Invalidate()).Height(200),
            XamlHost(new QuantityProps(quantity, setQuantity),
                ctx => { var s = new Stepper(); s.ValueChanged += (_, e) => ctx.Props?.OnChange(e.NewValue); return s; },
                (s, p) => s.Value = p.Value)));
        var stack = (IList<IView>)host.RootView!;
        Assert.Same(chart, ((GraphicsView)stack[0]).Drawable);
        var stepper = (Stepper)stack[1];
        Assert.Equal(1, stepper.Value);
        changes.Clear(); // the update's own write
        stepper.Value = 3;
        Assert.Equal([3.0], changes);
    }

    // ── 4f-2 (spec 907 §4) ──────────────────────────────────────────────────

    // Stand-ins with the toolkit's names and members (the headless tests don't reference CommunityToolkit.Maui; the real
    // behaviors run in the device fixtures Behaviors_Toolkit*).
    public sealed class IconTintColorBehavior : Behavior<View>
    {
        public Color? TintColor { get; set; }
    }

    public sealed class TextValidationBehavior : Behavior<View>
    {
        public string? RegexPattern { get; set; }
        public Style? InvalidStyle { get; set; }
    }

    [Fact]
    public void TheBehaviorSnippets_AttachOnce_AndTheUpdateFollowsTheDeclaredValue()
    {
        var invalid = new Style(typeof(Entry));
        Element Tree(Color tint, string text, Action<string> setText) => VStack(
            Image("icon.png")
                .Behavior(() => new IconTintColorBehavior(), b => b.TintColor = tint),
            Entry(text, setText)
                .Behavior(() => new TextValidationBehavior { RegexPattern = "^#(?:[0-9a-fA-F]{3}){1,2}$", InvalidStyle = invalid },
                    key: "hex"));
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Tree(Colors.Red, "", _ => { }));
        var stack = (IList<IView>)host.RootView!;
        var tint = Assert.IsType<IconTintColorBehavior>(Assert.Single(((Image)stack[0]).Behaviors));
        var validation = Assert.IsType<TextValidationBehavior>(Assert.Single(((Entry)stack[1]).Behaviors));
        Assert.Equal(Colors.Red, tint.TintColor);
        Assert.Same(invalid, validation.InvalidStyle);

        host.Render(Tree(Colors.Blue, "#fff", _ => { }));
        Assert.Same(tint, Assert.Single(((Image)stack[0]).Behaviors));
        Assert.Same(validation, Assert.Single(((Entry)stack[1]).Behaviors));
        Assert.Equal(Colors.Blue, tint.TintColor);
    }

    public sealed class HybridScreen : Component
    {
        public static string? Last;

        public override Element Render()
        {
            var (last, setLast) = UseState("");
            Last = last;
            var web = UseElementRef<HybridWebView>();
            return VStack(
                Button("Ping", () => web.Current?.SendRawMessage("ping")),
                HybridWebView("wwwroot", onRawMessageReceived: message => setLast(message))
                    .Ref(web)
                    .Height(400));
        }
    }

    [Fact]
    public void TheHybridWebViewSnippet_ReportsThePagesMessageIntoState()
    {
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Component<HybridScreen>());
        var web = Assert.IsType<HybridWebView>(((IList<IView>)host.RootView!)[1]);
        Assert.Equal(400, web.HeightRequest);
        ((IHybridWebView)web).RawMessageReceived("pong");
        host.Scheduler.Drain();
        Assert.Equal("pong", HybridScreen.Last);
    }
}

