using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Hosting;
using MauiTitleBar = Microsoft.Maui.Controls.TitleBar;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// What a <see cref="TitleBarElement"/> renders: nothing in place (spec 908 WT1). Its MAUI title bar is the root of a child
/// tree (so its slots are Reactor subtrees with this element's context and error boundaries), and a portal assigns it to
/// the window the element is shown in, following a hosted page from window to window (WT3).
/// </summary>
internal sealed class TitleBarComponent : Component<TitleBarProps>
{
    public override Element? Render()
    {
        var window = Context.UseContext(MauiContexts.Window);
        var page = Context.UseContext(MauiContexts.Page);
        var node = HookNodes.Current(Context, "TitleBar");
        var holder = UseRef<TitleBarPortal?>(null);
        var portal = holder.Current ??= new TitleBarPortal(node);
        // Rendered first: the bar exists by the time the window is attached below.
        UseEffect(() => portal.Render(Props), Props);
        UseEffect(() => WindowTracking.Watch(window, page, portal.Attach, portal.Detach), window, page);
        UseEffect(() => portal.Dispose, Array.Empty<object>());
        return null;
    }
}

/// <summary>One title-bar element's native bar and the window it is shown in.</summary>
internal sealed class TitleBarPortal(Node owner)
{
    private ReactorRoot? _child;
    private Window? _window;
    private bool _disposed;

    /// <summary>The MAUI title bar the child tree rendered, or null.</summary>
    public MauiTitleBar? Bar { get; private set; }

    public void Render(TitleBarProps props)
    {
        if (_disposed) return;
        _child ??= owner.Root.CreateChildRoot(owner, SetNative);
        _child.Render(new TitleBarHostElement(props));
    }

    private void SetNative(object? native)
    {
        var bar = native as MauiTitleBar;
        if (ReferenceEquals(bar, Bar)) return;
        if (Bar is not null && _window is { } window) TitleBarSlots.Leave(window, this);
        Bar = bar;
        if (bar is not null && _window is { } now) TitleBarSlots.Join(now, this);
    }

    public void Attach(Window window)
    {
        if (_disposed) return;
        _window = window;
        if (Bar is not null) TitleBarSlots.Join(window, this);
    }

    public void Detach(Window window)
    {
        if (!ReferenceEquals(_window, window)) return;
        _window = null;
        TitleBarSlots.Leave(window, this);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_window is { } window) Detach(window);
        var child = _child;
        _child = null;
        child?.Unmount();
    }
}

/// <summary>
/// WT1: at most one Reactor title bar shows per window, held by object. A bar joining a window whose slot another live bar
/// holds waits (one diagnostic per window) and takes the slot, in joining order, when the holder leaves.
/// </summary>
internal static class TitleBarSlots
{
    private sealed class Slot
    {
        public TitleBarPortal? Holder;
        public readonly List<TitleBarPortal> Waiting = [];
        public bool Reported;
    }

    private static readonly ConditionalWeakTable<Window, Slot> Slots = new();
    [ThreadStatic] private static Action<string>? t_diagnostic;

    internal static Action<string>? Diagnostic { get => t_diagnostic; set => t_diagnostic = value; }

    /// <summary>Test seam: the portal whose bar the window shows.</summary>
    internal static TitleBarPortal? HolderOf(Window window) => Slots.TryGetValue(window, out var slot) ? slot.Holder : null;

    public static void Join(Window window, TitleBarPortal portal)
    {
        var slot = Slots.GetValue(window, static _ => new Slot());
        if (ReferenceEquals(slot.Holder, portal)) return;
        if (slot.Holder is null)
        {
            slot.Holder = portal;
            TitleBarRegions.Install(window, portal.Bar!);
            return;
        }
        if (slot.Waiting.Contains(portal)) return;
        slot.Waiting.Add(portal);
        if (slot.Reported) return;
        slot.Reported = true;
        const string message = "Reactor: a second TitleBar was rendered in a window that already shows one; it waits and shows when the first goes away (spec 908 WT1).";
        Trace.TraceWarning(message);
        t_diagnostic?.Invoke(message);
    }

    public static void Leave(Window window, TitleBarPortal portal)
    {
        if (!Slots.TryGetValue(window, out var slot)) return;
        if (!ReferenceEquals(slot.Holder, portal))
        {
            slot.Waiting.Remove(portal);
            return;
        }
        slot.Holder = null;
        TitleBarRegions.Remove(window, portal.Bar!);
        while (slot.Waiting.Count > 0)
        {
            var next = slot.Waiting[0];
            slot.Waiting.RemoveAt(0);
            if (next.Bar is null) continue;
            slot.Holder = next;
            TitleBarRegions.Install(window, next.Bar);
            break;
        }
    }
}

/// <summary>The child tree's root: the MAUI title bar itself (internal; <see cref="TitleBarComponent"/> renders it).</summary>
internal sealed record TitleBarHostElement(TitleBarProps Bar) : Element;

/// <summary>
/// Mounts MAUI's <see cref="MauiTitleBar"/> and writes its texts, icon and slots on change (WT4). A slot's content leaving
/// tells <see cref="TitleBarRegions"/> first, with the rect MAUI computed for it (WT2.3).
/// </summary>
internal sealed class TitleBarHostHandler : Reactor.Hosting.IElementHandler<TitleBarHostElement, MauiTitleBar>
{
    public MauiTitleBar Mount(HandlerContext<TitleBarHostElement> context, TitleBarHostElement element)
    {
        var bar = new MauiTitleBar();
        Apply(bar, null, element.Bar);
        return bar;
    }

    public void Update(HandlerContext<TitleBarHostElement> context, TitleBarHostElement oldElement, TitleBarHostElement newElement, MauiTitleBar control) =>
        Apply(control, oldElement.Bar, newElement.Bar);

    private static void Apply(MauiTitleBar bar, TitleBarProps? previous, TitleBarProps next)
    {
        Props.SetRef(bar, MauiTitleBar.TitleProperty, previous?.Title, next.Title);
        Props.SetRef(bar, MauiTitleBar.SubtitleProperty, previous?.Subtitle, next.Subtitle);
        Props.SetImage(bar, MauiTitleBar.IconProperty, previous?.Icon, next.Icon, previous is null);
    }

    public IChildrenStrategy<TitleBarHostElement, MauiTitleBar> Children { get; } = new Slots();

    private sealed class Slots : ISlottedChildrenStrategy<TitleBarHostElement, MauiTitleBar>
    {
        public IReadOnlyList<Element?> GetChildren(TitleBarHostElement element) =>
            (Element?[])[element.Bar.LeftHeader, element.Bar.Content, element.Bar.RightHeader];

        public void SyncSlots(TitleBarHostElement element, MauiTitleBar bar, IReadOnlyList<IReadOnlyList<object>> slots)
        {
            Sync(bar, MauiTitleBar.LeadingContentProperty, View(slots[0], "LeftHeader"));
            Sync(bar, MauiTitleBar.ContentProperty, View(slots[1], "Content"));
            Sync(bar, MauiTitleBar.TrailingContentProperty, View(slots[2], "RightHeader"));
        }

        private static void Sync(MauiTitleBar bar, BindableProperty property, View? next)
        {
            var current = bar.GetValue(property) as View;
            if (ReferenceEquals(current, next)) return;
            if (next is null)
            {
                var proven = TitleBarRegions.Prove(current!);
                bar.ClearValue(property);
                TitleBarRegions.SlotRemoved(bar, proven);
                return;
            }
            bar.SetValue(property, next);
            TitleBarRegions.SlotFilled(bar);
        }

        private static View? View(IReadOnlyList<object> natives, string slot) => natives.Count switch
        {
            0 => null,
            1 => Props.AsView(natives[0]),
            _ => throw new InvalidOperationException($"TitleBar's {slot} hosts a single view but it rendered {natives.Count} controls. Wrap them in a stack."),
        };
    }
}
