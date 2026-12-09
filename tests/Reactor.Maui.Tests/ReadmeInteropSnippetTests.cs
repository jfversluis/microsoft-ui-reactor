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
}
