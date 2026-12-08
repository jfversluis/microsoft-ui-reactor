using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>A view element whose handler mounts the one view it is given, as a descriptor with a cached view does (spec 907 N7).</summary>
public sealed record CachedViewElement(View View) : ViewElement;

internal sealed class CachedViewHandler : Microsoft.UI.Reactor.Hosting.IElementHandler<CachedViewElement, View>
{
    /// <summary>The handler's own unmounts, by view (a descriptor's WithUnmount stands here).</summary>
    public static readonly System.Runtime.CompilerServices.ConditionalWeakTable<View, StrongBox<int>> Unmounts = new();

    public void Unmount(View control) => Unmounts.GetOrCreateValue(control).Value++;

    public View Mount(HandlerContext<CachedViewElement> context, CachedViewElement element) => element.View;
    public void Update(HandlerContext<CachedViewElement> context, CachedViewElement oldElement, CachedViewElement newElement, View control) { }
    public bool CanUpdate(CachedViewElement oldElement, CachedViewElement newElement) => ReferenceEquals(oldElement.View, newElement.View);
}

/// <summary>A handler that counts its disconnects.</summary>
internal sealed class CountingViewHandler : IViewHandler
{
    public int Disconnects { get; private set; }
    public object? PlatformView => null;
    public IView? VirtualView { get; private set; }
    IElement? IElementHandler.VirtualView => VirtualView;
    public IMauiContext? MauiContext { get; private set; }
    public bool HasContainer { get; set; }
    public object? ContainerView => null;
    public void SetMauiContext(IMauiContext mauiContext) => MauiContext = mauiContext;
    public void SetVirtualView(IElement view) => VirtualView = (IView)view;
    public void UpdateValue(string property) { }
    public void Invoke(string command, object? args = null) { }
    // As MAUI's ElementHandler: the view loses its handler (once; a re-entrant call from the view's setter is ignored).
    public void DisconnectHandler()
    {
        if (VirtualView is not { } view) return;
        Disconnects++;
        VirtualView = null;
        if (ReferenceEquals(view.Handler, this)) view.Handler = null;
    }
    public Size GetDesiredSize(double widthConstraint, double heightConstraint) => Size.Zero;
    public void PlatformArrange(Rect frame) { }
}

/// <summary>Spec 907 OW2's deferred path: a release that waits for the view's <c>Unloaded</c> is dropped if the view was mounted again.</summary>
[Collection(nameof(RemovedViewsSeams))]
public class OwnershipReleaseTests
{
    [Fact]
    public void OW2_Deferred_AViewMountedAgainBeforeItUnloads_IsNotDisconnected_AndARealRemovalIs()
    {
        var label = new Label();
        var handler = new CountingViewHandler();
        label.Handler = handler;
        var unloaded = new List<Action>();
        var (isLoaded, atNext) = (RemovedViews.IsLoaded, RemovedViews.AtNextUnloaded);
        RemovedViews.IsLoaded = view => ReferenceEquals(view, label) || isLoaded(view);
        RemovedViews.AtNextUnloaded = (view, action) =>
        {
            if (ReferenceEquals(view, label)) unloaded.Add(action);
            else atNext(view, action);
        };
        try
        {
            var registry = MauiHandlers.CreateRegistry().Register(new CachedViewHandler());
            var host = new TestHost(registry);
            Element Tree(bool shown) => VStack(shown ? new CachedViewElement(label) : null);

            host.Render(Tree(true));
            host.Render(Tree(false));
            // Still loaded at its release: the disconnect waits for its Unloaded.
            Assert.Single(unloaded);
            Assert.Equal(0, handler.Disconnects);

            // Mounted again (a later pass) before it unloads, then it unloads: the pending disconnect is dropped.
            host.Render(Tree(true));
            Take(unloaded)();
            Assert.Equal(0, handler.Disconnects);
            Assert.Contains(label, (IList<IView>)host.RootView!);

            // The positive control: removed for good, then unloaded: disconnected once.
            host.Render(Tree(false));
            Take(unloaded)();
            Assert.Equal(1, handler.Disconnects);
            Assert.Empty(unloaded);
        }
        finally
        {
            (RemovedViews.IsLoaded, RemovedViews.AtNextUnloaded) = (isLoaded, atNext);
        }

        static Action Take(List<Action> actions)
        {
            var action = Assert.Single(actions);
            actions.Clear();
            return action;
        }
    }
}

public class MovedAwayUnmountTests
{
    [Fact]
    public void H3_AMovedAwayNode_RunsNoHandlerUnmount_ARemovalForGoodRunsOne()
    {
        var label = new Label();
        var registry = MauiHandlers.CreateRegistry().Register(new CachedViewHandler());
        var host = new TestHost(registry);
        // The new parent is reconciled first: the old node is live when the view moves, and becomes moved-away.
        Element Tree(int at) => VStack(VStack(at == 1 ? new CachedViewElement(label) : null), VStack(at == 0 ? new CachedViewElement(label) : null));
        host.Render(Tree(0));
        host.Render(Tree(1));
        Assert.Equal(0, CachedViewHandler.Unmounts.GetOrCreateValue(label).Value);
        host.Render(Tree(-1)); // the positive control
        Assert.Equal(1, CachedViewHandler.Unmounts.GetOrCreateValue(label).Value);
    }
}

public class SyncedListReuseTests
{
    private static Element Rows(int count, int changed) =>
        VStack([.. Enumerable.Range(0, count).Select(i => HStack(Label($"r{i}"), Label(i == changed ? "changed" : "v")).WithKey($"{i}"))]);

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void OW1_AnUpdateKeepingEveryNative_HandsTheKeptListAgain_AStructuralChangeANewOne(string registry)
    {
        // OW1's record of what each host was given used to be a fresh list per sync, kept until the next one: on every
        // update of every host it outlived a collection (+7% on a 1,000-row UpdateOne, found after PR #28's review).
        var host = new TestHost(registry == "direct" ? Direct.DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry());
        host.Render(Rows(50, -1));
        var stack = host.Root.RootNodeForTests!;
        var kept = Assert.IsType<List<object>>(stack.Synced);
        var row = Assert.IsType<List<object>>(stack.Children[3].Synced);
        host.Render(Rows(50, 3));
        Assert.Same(kept, stack.Synced);
        Assert.Same(row, stack.Children[3].Synced);

        // The positive control: a row removed hands the stack a new list, and the one handed out before is unchanged.
        host.Render(Rows(49, 3));
        var next = Assert.IsType<List<object>>(stack.Synced);
        Assert.NotSame(kept, next);
        Assert.Equal(50, kept.Count);
        Assert.Equal(49, next.Count);
        Assert.Equal(kept.Take(49), next);
    }

    [Theory]
    [InlineData("controls")]
    [InlineData("direct")]
    public void AnUpdatePass_AllocatesNoClosureForTheReleasesItHasNone(string registry)
    {
        // ReleaseRemoved runs at the end of every pass. Its page callback's closure, declared in its outer scope, was
        // allocated on entry, 32 bytes on every render (found after PR #28's review); it now lives in ReleaseBridged. A
        // pass over an unchanged tree allocates 240 bytes (4e-2's 861ebb59 too); a change here changes this number:
        // update it deliberately.
        var host = new TestHost(registry == "direct" ? Direct.DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry());
        var tree = Rows(3, -1);
        host.Render(tree);
        host.Render(tree);
        var before = GC.GetAllocatedBytesForCurrentThread();
        host.Render(tree);
        Assert.Equal(240, GC.GetAllocatedBytesForCurrentThread() - before);

        // The positive control: the same read around one small object measures it.
        before = GC.GetAllocatedBytesForCurrentThread();
        GC.KeepAlive(new object());
        Assert.Equal(24, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}

[CollectionDefinition(nameof(RemovedViewsSeams), DisableParallelization = true)]
public sealed class RemovedViewsSeams;
