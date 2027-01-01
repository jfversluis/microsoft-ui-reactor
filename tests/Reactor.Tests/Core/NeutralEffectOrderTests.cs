using Microsoft.UI.Reactor.Core;
using Xunit;

namespace Microsoft.UI.Reactor.Tests.Core;

/// <summary>
/// Spec 901 §13.8 (upstream #1918/#1959): the order component effects run in, which both renderers take from
/// the core. Each component renders through the shared kernel with a host that queues it the way WinUI's and
/// MAUI's do (the attempt begins before the render, the component is queued right after it, before its output
/// is reconciled), then the queue runs after the "commit".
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

        Assert.Equal("b,a", Commit());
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
