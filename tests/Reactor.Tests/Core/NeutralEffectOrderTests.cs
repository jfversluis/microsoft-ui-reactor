using Microsoft.UI.Reactor.Core;
using Xunit;

namespace Microsoft.UI.Reactor.Tests.Core;

/// <summary>
/// Spec 901 §13.8 (upstream #1918/#1959): the core's part of the effect order both renderers share. The
/// kernel begins a component's attempt before it renders and hands it to the host's <c>FlushEffects</c>
/// before <c>TryRender</c> returns, so the component is queued before the renderer reconciles its output
/// and its children render; <see cref="EffectQueue{TEntry}"/> supersedes an entry when its node renders
/// again and refuses one from a superseded render. The renderer-level order (the same tree on MAUI's engine)
/// is pinned by the MAUI engine tests; WinUI's by the lifecycle selftests.
/// </summary>
public class NeutralEffectOrderTests
{
    private readonly record struct Entry(ComponentNode Node, int Render) : IQueuedEffect;

    private sealed record FuncEl(Func<RenderContext, ReactorElement?> Body) : ReactorElement, IRenderFunctionElement
    {
        public ReactorElement? Render(RenderContext context) => Body(context);
    }

    private sealed record Leaf : ReactorElement;

    private struct QueueingHost(EffectQueue<Entry> queue, ComponentNode node) : IComponentRenderHost
    {
        private int _render;
        public void BeginAttempt() => _render = EffectQueue<Entry>.BeginRender(node);
        public readonly ReactorElement? Render(ReactorComponent? component, IRenderFunctionElement? function, RenderContext context)
            => function!.Render(context);
        public readonly void FlushEffects(RenderContext context)
        {
            context.FlushRenderEffects();
            queue.TryAdd(new(node, _render));
        }
        public readonly bool UnderBoundary => true;
        public readonly bool IsPropagating(Exception error) => false;
        public readonly void OnRethrow(Exception error) { }
        public readonly ReactorElement OnFallback(Exception error, bool inEffects) => throw error;
        public readonly bool ObservesUnhandled => false;
        public readonly void OnUnhandled(Exception error) { }
        public readonly void OnHookOrderRetry(HookOrderException error) { }
        public readonly void OnHookOrderReset() { }
    }

    private readonly EffectQueue<Entry> _queue = new();
    private readonly List<string> _log = [];
    private readonly Dictionary<string, ComponentNode> _nodes = [];

    /// <summary>Renders <paramref name="name"/> (its effect depends on <paramref name="version"/>), then its children.</summary>
    private void Render(string name, int version, params Action[] children)
    {
        if (!_nodes.TryGetValue(name, out var node))
            _nodes[name] = node = new ComponentNode { Context = new RenderContext() };
        var element = new FuncEl(context =>
        {
            context.UseEffect(() => _log.Add(name), version);
            return new Leaf();
        });
        var host = new QueueingHost(_queue, node);
        Assert.True(ComponentRenderKernel.TryRender(ref host, node, element, ComponentRenderMode.Update, static () => { },
            new ContextScope(), owner: null, out _));
        // The output is reconciled after the component is queued: its children render now.
        foreach (var child in children) child();
    }

    /// <summary>The commit: runs the queue in order, skipping the entries a later render superseded.</summary>
    private string Commit()
    {
        for (var i = 0; i < _queue.Count; i++)
            if (_queue.IsCurrent(i)) _queue[i].Node.RenderContext!.FlushEffects();
        _queue.Clear();
        var order = string.Join(",", _log);
        _log.Clear();
        return order;
    }

    [Fact]
    public void TheKernelQueuesAComponentBeforeTryRenderReturns()
    {
        // Before the renderer gets the output back, and so before any child can render and queue.
        Render("root", 1);

        Assert.Equal(1, _queue.Count);
        Assert.Same(_nodes["root"], _queue[0].Node);
        Assert.True(_queue.IsCurrent(0));
    }

    [Fact]
    public void Effects_RunInRenderOrder_AParentBeforeItsChildren_SiblingsInOrder()
    {
        Render("root", 1,
            () => Render("a", 1, () => Render("a1", 1), () => Render("a2", 1)),
            () => Render("b", 1, () => Render("b1", 1)));

        Assert.Equal("root,a,a1,a2,b,b1", Commit());
    }

    [Fact]
    public void AComponentThatRendersAgain_RunsOnce_AtItsLatestRendersPlace()
    {
        Render("root", 1, () => Render("a", 1), () => Render("b", 1));
        Commit();

        // "a" renders, its sibling "b" renders, then "a" renders again before the commit (a state change
        // made during the pass): its first entry is skipped and it runs after "b".
        Render("a", 2);
        Render("b", 2);
        Render("a", 3);

        Assert.Equal(3, _queue.Count);
        Assert.False(_queue.IsCurrent(0));
        Assert.Equal("b,a", Commit());
    }

    [Fact]
    public void AnEntryFromASupersededRender_IsRefused()
    {
        // A render effect can render the component again before its first render's entry is queued: the
        // effects then belong to the later render, so the earlier one's entry is refused.
        var node = new ComponentNode { Context = new RenderContext() };
        int first = EffectQueue<Entry>.BeginRender(node);
        node.Context.BeginRender(static () => { });
        node.Context.UseEffect(static () => { }, 1);
        int second = EffectQueue<Entry>.BeginRender(node);

        Assert.False(_queue.TryAdd(new(node, first)));
        Assert.Equal(0, _queue.Count);
        Assert.True(_queue.TryAdd(new(node, second)));
        Assert.Equal(0, node.QueuedEffect);
    }

    [Fact]
    public void ARenderThatSchedulesNoEffect_IsNotQueued()
    {
        Render("root", 1, () => Render("a", 1));
        Commit();

        Render("root", 1, () => Render("a", 2));

        Assert.Equal(1, _queue.Count);
        Assert.Equal("a", Commit());
    }
}
