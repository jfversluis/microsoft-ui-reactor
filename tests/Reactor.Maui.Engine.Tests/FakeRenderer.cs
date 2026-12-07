using Microsoft.UI.Reactor.Core;
using System.Collections.Concurrent;
using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Core.Tests;

// A minimal in-memory renderer. If the core can drive this, it does not depend on any UI framework.

public sealed class FakeView(string kind)
{
    public string Kind { get; } = kind;
    public string? Text { get; private set; }
    public List<FakeView> Children { get; } = [];
    public bool Unmounted { get; set; }

    public event Action<string>? TextChanged;

    // Like a real text box, a programmatic write raises the change event too.
    public void SetText(string? text)
    {
        if (Text == text) return;
        Text = text;
        TextChanged?.Invoke(text ?? "");
    }

    public void SimulateTyping(string text) => SetText(text);

    /// <summary>Which slot group a slotted host put this view in.</summary>
    public string? Slot { get; private set; }

    public FakeView WithLabel(string slot)
    {
        Slot = slot;
        return this;
    }

    /// <summary>The strict box this view is a child of, if any (spec 907 OW1).</summary>
    public FakeView? Parent { get; internal set; }

    /// <summary>A child list that, like Android's <c>ViewGroup</c>, rejects a child that already has another parent.</summary>
    public ParentedChildren StrictChildren => _strict ??= new ParentedChildren(this);
    private ParentedChildren? _strict;
}

public sealed class ParentedChildren(FakeView owner) : System.Collections.ObjectModel.Collection<FakeView>
{
    protected override void InsertItem(int index, FakeView item)
    {
        if (item.Parent is { } parent && !ReferenceEquals(parent, owner))
            throw new InvalidOperationException("The specified child already has a parent.");
        item.Parent = owner;
        base.InsertItem(index, item);
    }

    protected override void RemoveItem(int index)
    {
        if (ReferenceEquals(this[index].Parent, owner)) this[index].Parent = null;
        base.RemoveItem(index);
    }

    protected override void SetItem(int index, FakeView item)
    {
        RemoveItem(index);
        InsertItem(index, item);
    }

    protected override void ClearItems()
    {
        foreach (var item in this) if (ReferenceEquals(item.Parent, owner)) item.Parent = null;
        base.ClearItems();
    }
}

public sealed record BoxElement(params Element?[] Children) : Element;
/// <summary>Hosts at most one child, like a scroll view.</summary>
public sealed record FrameElement(Element? Child) : Element;
public sealed record TextElement(string Text) : Element;
public sealed record InputElement(string Value, Action<string>? OnChanged = null) : Element;
/// <summary>Its handler throws on mount, after the elements before it in a list mounted.</summary>
public sealed record ExplodingElement(string Message) : Element;
/// <summary>Two groups of children, synchronized as slots (first, then second).</summary>
public sealed record SlotsElement(Element?[] First, Element?[] Second) : Element;

/// <summary>A box whose child list rejects a child that has another parent, as Android does (spec 907 OW1).</summary>
public sealed record StrictBoxElement(params Element?[] Children) : Element;
/// <summary>Mounts the one view it is given, as a descriptor whose <c>create</c> returns a cached view does (spec 907 N7).</summary>
public sealed record CachedElement(FakeView View) : Element;

/// <summary>Mounts the view it is given and lets the app own it (a retained host, spec 907 OW3); records its claims.</summary>
public sealed record RetainedElement(FakeView View) : Element;

/// <summary>Hands out its handler's <c>ReportError</c>, as a control with its own async work would use it.</summary>
public sealed record ReporterElement(Action<Action<Exception>> Expose) : Element;

public sealed class FakeRenderer
{
    public List<FakeView> Mounted { get; } = [];

    public ElementHandlerRegistry CreateRegistry() => new ElementHandlerRegistry()
        .Register(new BoxHandler(this))
        .Register(new TextHandler(this))
        .Register(new InputHandler(this))
        .Register(new ExplodingHandler())
        .Register(new ReporterHandler(this))
        .Register(new FrameHandler(this))
        .Register(new SlotsHandler(this))
        .Register(new StrictBoxHandler(this))
        .Register(new CachedHandler())
        .Register(new RetainedHandler(this));

    private FakeView Create(string kind)
    {
        var view = new FakeView(kind);
        Mounted.Add(view);
        return view;
    }

    private sealed class BoxHandler(FakeRenderer renderer) : IElementHandler<BoxElement, FakeView>
    {
        public FakeView Mount(HandlerContext<BoxElement> context, BoxElement element) => renderer.Create("box");
        public void Update(HandlerContext<BoxElement> context, BoxElement oldElement, BoxElement newElement, FakeView control) { }
        public void Unmount(FakeView control) => control.Unmounted = true;
        public IChildrenStrategy<BoxElement, FakeView> Children { get; } =
            ChildrenStrategy.List<BoxElement, FakeView, FakeView>(e => e.Children, v => v.Children);
    }

    private sealed class StrictBoxHandler(FakeRenderer renderer) : IElementHandler<StrictBoxElement, FakeView>
    {
        public FakeView Mount(HandlerContext<StrictBoxElement> context, StrictBoxElement element) => renderer.Create("strict");
        public void Update(HandlerContext<StrictBoxElement> context, StrictBoxElement oldElement, StrictBoxElement newElement, FakeView control) { }
        public IChildrenStrategy<StrictBoxElement, FakeView> Children { get; } =
            ChildrenStrategy.List<StrictBoxElement, FakeView, FakeView>(e => e.Children, v => v.StrictChildren);
    }

    private sealed class CachedHandler : IElementHandler<CachedElement, FakeView>
    {
        public FakeView Mount(HandlerContext<CachedElement> context, CachedElement element) => element.View;
        public void Update(HandlerContext<CachedElement> context, CachedElement oldElement, CachedElement newElement, FakeView control) { }
        public bool CanUpdate(CachedElement oldElement, CachedElement newElement) => ReferenceEquals(oldElement.View, newElement.View);
    }

    /// <summary>The claims retained hosts hold, by view: what a MAUI view's disconnect policy would follow (OW6).</summary>
    public Dictionary<FakeView, int> Claims { get; } = new(ReferenceEqualityComparer.Instance);

    private sealed class RetainedHandler(FakeRenderer renderer) : IElementHandler<RetainedElement, FakeView>, IRetainingHandler
    {
        public FakeView Mount(HandlerContext<RetainedElement> context, RetainedElement element) => element.View;
        public void Update(HandlerContext<RetainedElement> context, RetainedElement oldElement, RetainedElement newElement, FakeView control) { }
        public bool CanUpdate(RetainedElement oldElement, RetainedElement newElement) => ReferenceEquals(oldElement.View, newElement.View);
        public bool Retains(Element element) => true;
        public void Claim(object native, Node node) => renderer.Claims[(FakeView)native] = renderer.Claims.GetValueOrDefault((FakeView)native) + 1;
        public void Unclaim(object native, Node node)
        {
            var view = (FakeView)native;
            if (--renderer.Claims[view] == 0) renderer.Claims.Remove(view);
        }
        public void Leave(object native, Node node) => renderer.Left.Add((FakeView)native);
    }

    /// <summary>The retained views that left Reactor for good (IRetainingHandler.Leave), in order.</summary>
    public List<FakeView> Left { get; } = [];

    private sealed class TextHandler(FakeRenderer renderer) : IElementHandler<TextElement, FakeView>
    {
        public FakeView Mount(HandlerContext<TextElement> context, TextElement element)
        {
            var view = renderer.Create("text");
            view.SetText(element.Text);
            return view;
        }

        public void Update(HandlerContext<TextElement> context, TextElement oldElement, TextElement newElement, FakeView control)
            => control.SetText(newElement.Text);

        public void Unmount(FakeView control) => control.Unmounted = true;
    }

    /// <summary>Like a navigation stack: its first slots are pages, the rest modals, found by position.</summary>
    private sealed class SlotsHandler(FakeRenderer renderer) : IElementHandler<SlotsElement, FakeView>
    {
        public FakeView Mount(HandlerContext<SlotsElement> context, SlotsElement element) => renderer.Create("slots");
        public void Update(HandlerContext<SlotsElement> context, SlotsElement oldElement, SlotsElement newElement, FakeView control) { }
        public IChildrenStrategy<SlotsElement, FakeView>? Children { get; } = new Strategy();

        private sealed class Strategy : ISlottedChildrenStrategy<SlotsElement, FakeView>
        {
            public IReadOnlyList<Element?> GetChildren(SlotsElement element) => [.. element.First, .. element.Second];

            public void SyncSlots(SlotsElement element, FakeView control, IReadOnlyList<IReadOnlyList<object>> slots)
            {
                control.Children.Clear();
                var first = slots.Take(element.First.Length).SelectMany(static s => s).Cast<FakeView>();
                var second = slots.Skip(element.First.Length).SelectMany(static s => s).Cast<FakeView>();
                control.Children.AddRange(first.Select(v => v.WithLabel("first")).Concat(second.Select(v => v.WithLabel("second"))));
            }
        }
    }

    private sealed class FrameHandler(FakeRenderer renderer) : IElementHandler<FrameElement, FakeView>
    {
        public FakeView Mount(HandlerContext<FrameElement> context, FrameElement element) => renderer.Create("frame");
        public void Update(HandlerContext<FrameElement> context, FrameElement oldElement, FrameElement newElement, FakeView control) { }
        public void Unmount(FakeView control) => control.Unmounted = true;
        public IChildrenStrategy<FrameElement, FakeView> Children { get; } =
            ChildrenStrategy.Single<FrameElement, FakeView, FakeView>(e => e.Child, (frame, child) =>
            {
                frame.Children.Clear();
                if (child is not null) frame.Children.Add(child);
            });
    }

    private sealed class ExplodingHandler : IElementHandler<ExplodingElement, FakeView>
    {
        public FakeView Mount(HandlerContext<ExplodingElement> context, ExplodingElement element) =>
            throw new InvalidOperationException(element.Message);

        public void Update(HandlerContext<ExplodingElement> context, ExplodingElement oldElement, ExplodingElement newElement, FakeView control) { }
    }

    private sealed class ReporterHandler(FakeRenderer renderer) : IElementHandler<ReporterElement, FakeView>
    {
        public FakeView Mount(HandlerContext<ReporterElement> context, ReporterElement element)
        {
            element.Expose(context.ReportError);
            return renderer.Create("reporter");
        }

        public void Update(HandlerContext<ReporterElement> context, ReporterElement oldElement, ReporterElement newElement, FakeView control) { }
    }

    private sealed class InputHandler(FakeRenderer renderer) : IElementHandler<InputElement, FakeView>
    {
        public FakeView Mount(HandlerContext<InputElement> context, InputElement element)
        {
            var view = renderer.Create("input");
            view.SetText(element.Value);
            view.TextChanged += text =>
            {
                if (context.IsEchoing(view)) return;
                context.Current.OnChanged?.Invoke(text);
                context.RestoreAfterEvent();
            };
            return view;
        }

        // Controlled: the control always ends up showing the element's value.
        public void Update(HandlerContext<InputElement> context, InputElement oldElement, InputElement newElement, FakeView control)
        {
            if (control.Text != newElement.Value)
                context.WriteSuppressed(control, () => control.SetText(newElement.Value));
        }

        public void Unmount(FakeView control) => control.Unmounted = true;
    }
}

/// <summary>A render thread with an explicit queue, so tests decide when posted work runs.</summary>
public sealed class ManualScheduler : IRenderScheduler
{
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly ConcurrentQueue<Action> _queue = new();

    public int PendingCount => _queue.Count;

    public bool CheckAccess() => Environment.CurrentManagedThreadId == _threadId;

    public void Post(Action work) => _queue.Enqueue(work);

    public void Drain()
    {
        while (_queue.TryDequeue(out var work)) work();
    }
}

public sealed class TestHost
{
    public FakeRenderer Renderer { get; } = new();
    public ManualScheduler Scheduler { get; } = new();
    public ReactorRoot Root { get; }
    public ElementHandlerRegistry Registry { get; }
    public FakeView? RootView { get; private set; }

    public TestHost()
    {
        Registry = Renderer.CreateRegistry();
        Root = new ReactorRoot(Registry, Scheduler, native => RootView = (FakeView?)native);
    }

    public TestHost Render(Element element)
    {
        Root.Render(element);
        return this;
    }
}
