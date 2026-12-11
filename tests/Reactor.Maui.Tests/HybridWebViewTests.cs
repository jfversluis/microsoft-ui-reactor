using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiHybridWebView = Microsoft.Maui.Controls.HybridWebView;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 907 §4.2, headless: the HybridWebView element (HW1, HW3, HW5).</summary>
public sealed class HybridWebViewTests
{
    private static TestHost Host(string registry = "controls") =>
        new(registry == "direct" ? Direct.DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry());

    private static IList<IView> Stack(TestHost host) => (IList<IView>)host.RootView!;

    private static MauiHybridWebView Web(TestHost host, int index = 0) => Assert.IsType<MauiHybridWebView>(Stack(host)[index]);

    // What the platform does when the page calls window.HybridWebView.SendRawMessage.
    private static void PageSends(MauiHybridWebView view, string message) => ((IHybridWebView)view).RawMessageReceived(message);

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void HW1_TheRootAndStartFile_AreWrittenOnce_AChangeOfEitherRemounts_AndACallbackChangeDoesnt(string registry)
    {
        var host = Host(registry).Render(VStack(HybridWebView("site", "start.html", _ => { })));
        var first = Web(host);
        Assert.Equal("site", first.HybridRoot);
        Assert.Equal("start.html", first.DefaultFile);

        host.Render(VStack(HybridWebView("site", "start.html", _ => { })));
        Assert.Same(first, Web(host));

        host.Render(VStack(HybridWebView("site", "other.html")));
        var second = Web(host);
        Assert.NotSame(first, second);
        Assert.Equal("other.html", second.DefaultFile);

        host.Render(VStack(HybridWebView("web", "other.html")));
        Assert.NotSame(second, Web(host));
        Assert.Equal("web", Web(host).HybridRoot);
    }

    [Fact]
    public void HW1_TheDefaults_AreMauisTemplateLayout()
    {
        var host = Host().Render(VStack(HybridWebView()));
        Assert.Equal("wwwroot", Web(host).HybridRoot);
        Assert.Equal("index.html", Web(host).DefaultFile);
    }

    [Fact]
    public void HW1_ARawMessage_IsReportedAfterThePlatformsCallback_ToTheDeclarationCurrentThen()
    {
        var log = new List<string>();
        var host = Host().Render(VStack(HybridWebView(onRawMessageReceived: m => log.Add("first " + m))));
        var view = Web(host);

        PageSends(view, "hello");
        Assert.Empty(log); // posted, not inside the platform's callback
        // A render between the raise and the delivery: the same owner (the same item), so its current declaration gets it.
        host.Render(VStack(HybridWebView(onRawMessageReceived: m => log.Add("second " + m))));
        host.Scheduler.Drain();
        Assert.Equal(["second hello"], log);
    }

    [Fact]
    public void HW1_AMessageRaisedBeforeARebind_ReachesNeitherItem_AndOneRaisedAfter_ReachesTheNewItem()
    {
        var log = new List<string>();
        Element Tree(string item) => VStack(HybridWebView(onRawMessageReceived: m => log.Add($"{item}: {m}")));
        var host = Host().Render(Tree("item 1"));
        var view = Web(host);

        PageSends(view, "stale");
        // A recycled cell's root shows another item on the same tree: the view stays, the epoch moves on (XH6).
        host.Root.RenderRebind(Tree("item 2"));
        host.Scheduler.Drain();
        Assert.Same(view, Web(host));
        Assert.Empty(log);

        PageSends(view, "fresh"); // the positive control
        host.Scheduler.Drain();
        Assert.Equal(["item 2: fresh"], log);
    }

    [Fact]
    public void HW1_AThrowingCallback_GoesToTheErrorBoundary_NotTheDispatcher()
    {
        var host = Host().Render(VStack(ErrorBoundary(HybridWebView(onRawMessageReceived: m => throw new InvalidOperationException("bad " + m)),
            e => Label("fallback: " + e.Message))));
        PageSends(Web(host), "message");
        host.Scheduler.Drain();
        Assert.Equal("fallback: bad message", Assert.IsType<MauiLabel>(Stack(host)[0]).Text);
    }

    [Fact]
    public void HW3_AMessageAfterUnmount_IsDroppedWithoutError_AndTheRefIsReleased()
    {
        var log = new List<string>();
        var errors = new List<Exception>();
        var web = TypedElementRef.Create<MauiHybridWebView>();
        var host = Host().Render(VStack(HybridWebView(onRawMessageReceived: log.Add).Ref(web)));
        host.Root.UnhandledException += errors.Add;
        var view = Web(host);
        Assert.Same(view, web.Current);

        PageSends(view, "before"); // raised while mounted, delivered after the unmount: dropped too
        host.Render(VStack());
        PageSends(view, "after");
        host.Scheduler.Drain();
        Assert.Empty(log);
        Assert.Empty(errors);
        Assert.Null(web.Current);

        // The positive control: the same instrument delivers to a mounted view.
        host.Render(VStack(HybridWebView(onRawMessageReceived: log.Add)));
        PageSends(Web(host), "mounted");
        host.Scheduler.Drain();
        Assert.Equal(["mounted"], log);
    }
}
