using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Core.Tests;

/// <summary>
/// Spec 907 §3.2.2 OW1/OW2: the engine decides a native's ownership by object. A handler that returns an object it
/// returned before (a descriptor with a cached view) moves it: the move detaches it from its old parent before its new
/// parent inserts it, and the old mount's release never reaches it.
/// </summary>
public class OwnershipTests
{
    private static (TestHost Host, List<object> Released, List<Exception> Errors) Start()
    {
        var host = new TestHost();
        var released = new List<object>();
        var errors = new List<Exception>();
        host.Registry.ReleaseNative = released.Add;
        host.Root.UnhandledException += errors.Add;
        return (host, released, errors);
    }

    private static FakeView Strict(TestHost host, int index) => host.RootView!.Children[index];

    [Theory]
    [InlineData(true)]  // the old parent comes first: it is synchronized before the new one
    [InlineData(false)] // the new parent comes first: without the detach-first step it rejects the view (Android)
    public void OW1_AMoveBetweenParents_InOnePass_DetachesFirst_AndReleasesNothing(bool oldParentFirst)
    {
        var (host, released, errors) = Start();
        var view = new FakeView("cached");
        var (from, to) = oldParentFirst ? (0, 1) : (1, 0);
        Element Tree(int at) => new BoxElement(
            new StrictBoxElement(at == 0 ? new CachedElement(view) : null),
            new StrictBoxElement(at == 1 ? new CachedElement(view) : null));

        host.Render(Tree(from));
        Assert.Same(Strict(host, from), view.Parent);

        host.Render(Tree(to));
        Assert.Empty(errors);
        Assert.DoesNotContain(view, released);
        Assert.Same(Strict(host, to), view.Parent);
        Assert.Equal([view], Strict(host, to).StrictChildren);
        Assert.Empty(Strict(host, from).StrictChildren);

        // The positive control: a removal for good releases it, once.
        host.Render(Tree(-1));
        Assert.Empty(errors);
        Assert.Equal([view], released);
        Assert.Null(view.Parent);
    }

    [Fact]
    public void OW1_AMoveOutOfARemovedAncestor_DetachesItFromTheAncestor_BeforeTheAncestorIsReleased()
    {
        var (host, released, errors) = Start();
        var view = new FakeView("cached");
        var sibling = new FakeView("sibling");
        host.Render(new BoxElement(new StrictBoxElement(new CachedElement(view), new CachedElement(sibling)).WithKey("old"), new StrictBoxElement()));
        var oldParent = Strict(host, 0);

        // The old parent leaves with its other child; the view moves to the new parent in the same pass.
        host.Render(new BoxElement(new StrictBoxElement(new CachedElement(view))));
        Assert.Empty(errors);
        Assert.Same(Strict(host, 0), view.Parent);
        Assert.DoesNotContain(view, oldParent.StrictChildren);
        Assert.DoesNotContain(view, released);
        // The ancestor itself is released (its subtree, the sibling, goes with it): the positive control.
        Assert.Contains(oldParent, released);
    }

    [Fact]
    public void OW1_AMoveWithinOneParent_UnderANewKey_KeepsTheViewThere_AndReleasesNothing()
    {
        var (host, released, errors) = Start();
        var view = new FakeView("cached");
        host.Render(new StrictBoxElement(new CachedElement(view).WithKey("a")));
        host.Render(new StrictBoxElement(new CachedElement(view).WithKey("b")));
        Assert.Empty(errors);
        Assert.Equal([view], host.RootView!.StrictChildren);
        Assert.DoesNotContain(view, released);
    }

    [Fact]
    public void OW2_AMovedNative_RemovedForGoodInALaterPass_IsReleasedOnce()
    {
        var (host, released, errors) = Start();
        var view = new FakeView("cached");
        host.Render(new BoxElement(new StrictBoxElement(new CachedElement(view)), new StrictBoxElement()));
        host.Render(new BoxElement(new StrictBoxElement(), new StrictBoxElement(new CachedElement(view))));
        host.Render(new BoxElement(new StrictBoxElement(), new StrictBoxElement()));
        Assert.Empty(errors);
        Assert.Equal([view], released);
    }
}
