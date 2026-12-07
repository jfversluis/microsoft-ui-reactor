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

    [Theory]
    [InlineData(true)]  // the new root renders first: its node takes the view from the old root's parent
    [InlineData(false)] // the old root renders first: its unmount detaches the view (OW3), then the new root mounts it
    public void OW1_ARetainedViewMovedBetweenTwoRoots_InEitherOrder_EndsUnderItsNewParent_NeverReleased(bool newRootFirst)
    {
        var view = new FakeView("retained");
        var (one, released, errors) = Start();
        var two = new TestHost();
        two.Registry.ReleaseNative = released.Add;
        two.Root.UnhandledException += errors.Add;
        one.Render(new StrictBoxElement(new RetainedElement(view)));
        two.Render(new StrictBoxElement());
        Assert.Same(one.RootView, view.Parent);

        if (newRootFirst)
        {
            two.Render(new StrictBoxElement(new RetainedElement(view)));
            one.Render(new StrictBoxElement());
        }
        else
        {
            one.Render(new StrictBoxElement());
            Assert.Null(view.Parent);
            two.Render(new StrictBoxElement(new RetainedElement(view)));
        }
        Assert.Empty(errors);
        Assert.Empty(released);
        Assert.Same(two.RootView, view.Parent);
        Assert.Equal([view], two.RootView!.StrictChildren);
        Assert.Empty(one.RootView!.StrictChildren);
        // One live claim: the new host's (the old one's ended).
        Assert.Equal(1, one.Renderer.Claims.GetValueOrDefault(view) + two.Renderer.Claims.GetValueOrDefault(view));

        // The positive control: its removal detaches it and ends the claim, and still releases nothing.
        two.Render(new StrictBoxElement());
        Assert.Null(view.Parent);
        Assert.Empty(released);
        Assert.Equal(0, one.Renderer.Claims.GetValueOrDefault(view) + two.Renderer.Claims.GetValueOrDefault(view));
    }

    // ── PR #28 H5: a same-pass move whose old node unmounted before the new one mounted ──────────────────────────────

    private static void AssertMovedOnce(TestHost host, FakeView view, List<object> released, List<Exception> errors, Func<FakeView> parent)
    {
        Assert.Empty(errors);
        var newParent = parent();
        Assert.DoesNotContain(view, released);
        Assert.Same(newParent, view.Parent);
        Assert.Equal(1, newParent.StrictChildren.Count(c => ReferenceEquals(c, view)));
    }

    [Fact]
    public void H5_KeyedMiddle_TheOldKeyRemoved_TheObjectMountedUnderASurvivingSiblingsSubtree()
    {
        var (host, released, errors) = Start();
        var view = new FakeView("cached");
        host.Render(new BoxElement(
            new StrictBoxElement(new CachedElement(view)).WithKey("old"),
            new StrictBoxElement().WithKey("mid")));
        host.Render(new BoxElement(new StrictBoxElement(new StrictBoxElement(new CachedElement(view))).WithKey("mid")));
        AssertMovedOnce(host, view, released, errors, () => host.RootView!.Children[0].StrictChildren[0]);
    }

    [Fact]
    public void H5_ARootReplace_MovesTheObjectIntoTheNewRootTree()
    {
        var (host, released, errors) = Start();
        var view = new FakeView("cached");
        host.Render(new StrictBoxElement(new CachedElement(view)));
        host.Render(new BoxElement(new StrictBoxElement(new CachedElement(view))));
        AssertMovedOnce(host, view, released, errors, () => host.RootView!.Children[0]);
    }

    [Fact]
    public void H5_AnotherScopeObject_ReplacesTheSubtree_AndTheObjectMovesIntoTheNewOne()
    {
        var (host, released, errors) = Start();
        var view = new FakeView("cached");
        Element Tree(ServiceScope scope) => new BoxElement(ReactorServices.Scope.Provide(scope, new StrictBoxElement(new CachedElement(view))));
        host.Render(Tree(new ServiceScope(new EmptyServices(), "one")));
        var first = host.RootView!.Children[0];
        host.Render(Tree(new ServiceScope(new EmptyServices(), "two")));
        AssertMovedOnce(host, view, released, errors, () => host.RootView!.Children[0]);
        Assert.NotSame(first, host.RootView!.Children[0]); // the positive control: the subtree was replaced
    }

    [Fact]
    public void H5_AKeyedAncestorWithACachedDescriptor_ReplacedByAnotherKey_MovesTheObject()
    {
        var (host, released, errors) = Start();
        var view = new FakeView("cached");
        host.Render(new BoxElement(new StrictBoxElement(new CachedElement(view)).WithKey("a")));
        var first = host.RootView!.Children[0];
        host.Render(new BoxElement(new StrictBoxElement(new CachedElement(view)).WithKey("b")));
        AssertMovedOnce(host, view, released, errors, () => host.RootView!.Children[0]);
        Assert.NotSame(first, host.RootView!.Children[0]);
        Assert.DoesNotContain(view, first.StrictChildren);
    }

    private sealed class EmptyServices : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}

/// <summary>Spec 907 SV7: the shared component reads its service through the core's hook on the MAUI engine.</summary>
public class SharedServiceTests
{
    private sealed class Services : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(RendererConformanceKit.Greeting) ? new RendererConformanceKit.Greeting("hello") : null;
    }

    [Fact]
    public void SV7_ASharedComponent_ResolvesItsServiceFromTheProvidedScope()
    {
        var host = new TestHost();
        var scope = new ServiceScope(new Services());
        host.Render(new ContextProviderElement(ReactorServices.Scope, scope, Microsoft.UI.Reactor.Maui.Factories.Component<RendererConformanceKit.ServiceReader, RendererConformanceKit.Probe>(new())));
        Assert.Equal("hello", host.RootView!.Text);
    }
}
