using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// Desktop interaction on both registries (spec 906 §7): tooltips (TT), context menus (CX) and the keyboard order's
/// declarations (KA, KO). Per-view state lives here, keyed by the view (a Controls view or a direct one).
/// </summary>
internal static class Desktop
{
    internal sealed class State
    {
        public Node Node = null!;
        public IView View = null!;
        public ContextMenuHost? Menu;
        /// <summary>Android's long press for the context menu (MAUI's recognizer, K-8).</summary>
        public LongPressGestureRecognizer? LongPress;
        public int? TabIndex;
        public bool? IsTabStop;
    }

    private static readonly ConditionalWeakTable<IView, State> States = new();
    [ThreadStatic] private static int t_live;

    internal static State? StateOf(IView view) => States.TryGetValue(view, out var state) ? state : null;

    private sealed record Captured(State? State, Node? Node, IView? View, ContextMenuHost? Menu, LongPressGestureRecognizer? LongPress, int? TabIndex, bool? IsTabStop);

    /// <summary>The view's desktop state before a takeover (PR #28 N7).</summary>
    internal static object Snapshot(IView view) => StateOf(view) is { } s
        ? new Captured(s, s.Node, s.View, s.Menu, s.LongPress, s.TabIndex, s.IsTabStop)
        : new Captured(null, null, null, null, null, null, null);

    /// <summary>
    /// A takeover by <paramref name="failed"/> failed (PR #28 N7): the menu it installed is retired, the state is the
    /// owner's again (its menu installed anew when the takeover retired it), and the keyboard order hears the owner.
    /// </summary>
    internal static void Restore(IView view, object? snapshot, Node failed)
    {
        var captured = (Captured)snapshot!;
        if (StateOf(view) is { Menu: { } installed } now && !ReferenceEquals(installed, captured.Menu)) RetireMenu(failed, view, now);
        var current = StateOf(view);
        if (captured.State is not { } state)
        {
            if (current is not null)
            {
                States.Remove(view);
                t_live--;
            }
            TabOrder.Released(view);
            return;
        }
        if (current is null)
        {
            States.Add(view, state);
            t_live++;
        }
        else if (!ReferenceEquals(current, state)) States.AddOrUpdate(view, state);
        (state.Node, state.View, state.TabIndex, state.IsTabStop) = (captured.Node!, captured.View!, captured.TabIndex, captured.IsTabStop);
        (state.Menu, state.LongPress) = (captured.Menu, captured.LongPress);
        if (state.Menu is { Retired: true })
        {
            state.Menu = null;
            state.LongPress = null;
            InstallMenu(state.Node, view, state);
        }
        TabOrder.Released(view);
        if (state.TabIndex is not null || state.IsTabStop is not null) TabOrder.DeclarationChanged(state.Node, view);
    }

    /// <summary>Whether any view on this thread has a context menu or a keyboard-order declaration (the release walk's fast path).</summary>
    internal static bool AnyLive => t_live > 0;

    public static void Apply(Node node, IView view, ViewModifiers p, ViewModifiers n)
    {
        if (!p.HasDesktop && !n.HasDesktop) return;
        Update(node, view, p, n);
    }

    private static void Update(Node node, IView view, ViewModifiers p, ViewModifiers n)
    {
        if (p.ToolTip != n.ToolTip
            && (n.ToolTip is not null || !Props.TakingBack || view is not BindableObject bindable || ToolTipProperties.GetText(bindable) as string == p.ToolTip))
            WriteToolTip(view, n.ToolTip);

        var state = StateOf(view);
        var wantsState = n.ContextFlyout is not null || n.DeclaresTabOrder;
        if (state is null && !wantsState) return;
        if (state is null)
        {
            state = States.GetValue(view, static _ => new State());
            t_live++;
        }
        // A view another node mounts now (a re-hosted retained view, PR #28 H6): the old node's menu goes, this one's
        // is built, and the keyboard order hears this node's declarations.
        if (state.Node is { } previous && !ReferenceEquals(previous, node))
        {
            if (state.Menu is not null) RetireMenu(previous, view, state);
            TabOrder.Released(view);
            state.TabIndex = null;
            state.IsTabStop = null;
            p = ViewModifiers.Empty;
        }
        state.Node = node;
        state.View = view;

        // Context flyout (CX1, CX3): installed once while declared; the records are read at each presentation.
        if (n.ContextFlyout is not null && state.Menu is null) InstallMenu(node, view, state);
        else if (n.ContextFlyout is null && state.Menu is not null) RetireMenu(node, view, state);

        if (p.TabIndex != n.TabIndex || p.IsTabStop != n.IsTabStop)
        {
            state.TabIndex = n.TabIndex;
            state.IsTabStop = n.IsTabStop;
            TabOrder.DeclarationChanged(node, view);
        }

        if (!wantsState && state.Menu is null)
        {
            States.Remove(view);
            t_live--;
        }
    }

    // ── Tooltips (TT1, TT2) ─────────────────────────────────────────────────

    internal static void WriteToolTip(IView view, string? tip)
    {
        switch (view)
        {
            case DirectView direct:
                direct.SetToolTip(tip);
                break;
            case BindableObject bindable:
                Props.Written?.Invoke(bindable, ToolTipProperties.TextProperty);
                if (tip is null) Props.Clear(bindable, ToolTipProperties.TextProperty);
                else Props.Write(bindable, ToolTipProperties.TextProperty, tip);
                break;
        }
    }

    // ── Context menus (CX) ──────────────────────────────────────────────────

    private static void InstallMenu(Node node, IView view, State state)
    {
        var host = new ContextMenuHost(node, view);
        state.Menu = host;
        var port = InteractionPort.Current;
        host.Native = port.InstallContextMenu(view, host);
        // Android: the long press is MAUI's (K-8; its detector suppresses the same touch's tap, I20a).
        if (DesktopRules.ContextFlyoutNeedsControls && view is View controls)
        {
            var longPress = new LongPressGestureRecognizer();
            longPress.LongPressed += static (s, _) =>
            {
                if (s is View v && StateOf(v)?.Menu is { } menu) InteractionPort.Current.ShowContextMenu(v, menu);
            };
            state.LongPress = longPress;
            Interaction.AddRecognizer(node, controls, longPress);
        }
    }

    private static void RetireMenu(Node node, IView view, State state)
    {
        var host = state.Menu!;
        state.Menu = null;
        host.Retire();
        if (state.LongPress is { } longPress && view is View controls)
        {
            state.LongPress = null;
            Interaction.RemoveRecognizer(node, controls, longPress);
        }
    }

    // ── Exits and removals ──────────────────────────────────────────────────

    /// <summary>An exit's start (spec 905 §3.4.5): each ghost view's menu retired, its tooltip cleared, and it leaves the order.</summary>
    internal static void Isolate(IReadOnlyList<IView> views)
    {
        foreach (var view in views)
        {
            if (view is VisualElement element && element.IsSet(ToolTipProperties.TextProperty)) WriteToolTip(view, null);
            else if (view is DirectView { ToolTipText: not null }) WriteToolTip(view, null);
            var state = StateOf(view);
            // KO4 (C3): every ghost view leaves the order and stays neutralized while attached (marked once).
            if (TabOrder.AnyOwned || state is not null) TabOrder.MarkGhost(view);
            if (state is null) continue;
            if (state.Menu is not null) RetireMenu(state.Node, view, state);
            TabOrder.DeclarationChanged(state.Node, view);
        }
    }

    /// <summary>
    /// A retained view leaving Reactor (PR #28 V3): its own menu and keyboard-order links end if <paramref name="node"/> owns
    /// them. Unlike <see cref="Released"/> it doesn't walk the view's subtree: what the app nested there (an independent
    /// <c>ReactorView</c>, still mounted) belongs to that tree's nodes.
    /// </summary>
    internal static void Left(IView view, Node node)
    {
        TabOrder.Released(view);
        if (StateOf(view) is not { } state || (state.Node is { } owner && !ReferenceEquals(owner, node))) return;
        if (state.Menu is not null) RetireMenu(node, view, state);
        States.Remove(view);
        t_live--;
    }

    /// <summary>A removed native and its subtree (a removal, or a ghost's finalization): menus retired, the order told.</summary>
    internal static void Released(object native)
    {
        // Every page under the released native (a navigation or tab page's children too) retires its menu bar.
        if (MenuBars.AnyState && native is IVisualTreeElement released) RetirePages(released);
        if ((!AnyLive && !TabOrder.AnyOwned) || native is not IView root) return;
        Walk(root);

        static void RetirePages(IVisualTreeElement element)
        {
            if (element is Page page) MenuBars.Retire(page);
            foreach (var child in element.GetVisualChildren()) RetirePages(child);
        }

        static void Walk(IView view)
        {
            TabOrder.Released(view);
            if (StateOf(view) is { } state)
            {
                if (state.Menu is not null) RetireMenu(state.Node, view, state);
                States.Remove(view);
                t_live--;
            }
            if (view is IVisualTreeElement tree)
                foreach (var child in tree.GetVisualChildren())
                    if (child is IView childView) Walk(childView);
        }
    }

    // The tables are keyed by views, so tests on other threads never meet; only this thread's counters reset.
    internal static void ResetForTests()
    {
        t_live = 0;
        ContextMenuModel.ResetForTests();
    }
}

/// <summary>
/// One context-menu instance of a view (CX3): installed when a flyout is declared, retired exactly once. It reads the live
/// records at each presentation (CX2) and binds each item to the owner of that presentation (CX4).
/// </summary>
internal sealed class ContextMenuHost(Node node, IView view)
{
    public Node Node { get; } = node;
    public IView View { get; } = view;
    public bool Retired { get; private set; }

    /// <summary>The platform's instance (Apple's interaction and its delegate), retired with this host.</summary>
    public IDisposable? Native;

    [ThreadStatic] private static int t_presentations;

    /// <summary>Test seam: the presentations built on this thread.</summary>
    internal static int Presentations => t_presentations;

    /// <summary>
    /// CX2: the menu for a presentation, from the live element's records, or <see langword="null"/> (no records, a
    /// retired instance, a view no longer this element's). Each item runs the record it was built from, and only while
    /// the owner of this presentation is current (CX4).
    /// </summary>
    public ContextMenuModel? Present()
    {
        if (Retired || InteractionOwner.Of(Node, View) is not { } owner) return null;
        if ((Node.Element as ViewElement)?.Modifiers?.ContextFlyout is not { Items: { Length: > 0 } items }) return null;
        t_presentations++;
        return ContextMenuModel.Build(items, record => () => Invoke(record, owner));
    }

    private void Invoke(MenuFlyoutItemData record, InteractionOwner owner)
    {
        if (Retired || !record.IsEnabled || InteractionOwner.Of(Node, View) != owner || record.OnClick is not { } click) return;
        try
        {
            click();
        }
        catch (Exception error)
        {
            Node.Root.ReportCallbackError(Node, error);
        }
    }

    /// <summary>DL3: a presentation starts (the configuration was given); its id, or null for a view without a drag source.</summary>
    public long? PresentationBegan()
    {
        if (View is not View controls || Interaction.StateOf(controls) is not { } state) return null;
        DragSessions.MenuPresentationBegan(controls);
        return state.Lift?.MenuPresentation;
    }

    /// <summary>DL3: the presentation's end animation finished: posted, then the menu path decides.</summary>
    public void PresentationEnded(long? presentation)
    {
        if (presentation is not { } id || View is not View controls) return;
        Node.Root.Post(() => DragSessions.OnMenuEnded(controls, id));
    }

    /// <summary>CX3: retires this instance, once: the platform removes it from the native it was added to and dismisses it.</summary>
    public void Retire()
    {
        if (Retired) return;
        Retired = true;
        var native = Native;
        Native = null;
        native?.Dispose();
    }
}

/// <summary>
/// A presentation's menu, platform-neutral (CX2): groups split by separators, each a list of items and sub-menus. Titles
/// are plain titles (a sub-menu titled <c>File</c> or <c>42</c> is a title, never a system identifier, I16a).
/// </summary>
internal sealed record ContextMenuModel(IReadOnlyList<IReadOnlyList<ContextMenuEntry>> Groups)
{
    public static ContextMenuModel Build(MenuFlyoutItemBase[] items, Func<MenuFlyoutItemData, Action> bind)
    {
        var groups = new List<IReadOnlyList<ContextMenuEntry>>();
        var current = new List<ContextMenuEntry>();
        foreach (var item in items)
        {
            switch (item)
            {
                case MenuFlyoutSeparatorData:
                    if (current.Count > 0) groups.Add(current);
                    current = [];
                    break;
                case MenuFlyoutItemData data:
                    if (data.IconSource is not null) IconSourceIgnored();
                    if (data.KeyboardAccelerators is { Length: > 0 }) AcceleratorsIgnored();
                    current.Add(new ContextMenuEntry(data.Text, data.Icon, data.IsEnabled, bind(data), null));
                    break;
                case MenuFlyoutSubItemData sub:
                    current.Add(new ContextMenuEntry(sub.Text, sub.Icon, true, null, Build(sub.Items, bind)));
                    break;
            }
        }
        if (current.Count > 0) groups.Add(current);
        return new ContextMenuModel(groups);
    }

    [ThreadStatic] private static bool t_iconSourceReported;
    [ThreadStatic] private static bool t_acceleratorsReported;
    [ThreadStatic] private static Action<string>? t_diagnostic;

    internal static Action<string>? Diagnostic { get => t_diagnostic; set => t_diagnostic = value; }

    internal static void ResetForTests()
    {
        t_iconSourceReported = false;
        t_acceleratorsReported = false;
        t_diagnostic = null;
    }

    /// <summary>CX8: a context menu's items carry no accelerators (a <c>UIAction</c> has none); left out, said once per app run.</summary>
    private static void AcceleratorsIgnored()
    {
        if (t_acceleratorsReported) return;
        t_acceleratorsReported = true;
        const string message = "Reactor: a context-menu item's KeyboardAccelerators are left out (context menus show and run none; use the menu bar) (spec 906 CX8).";
        Trace.TraceWarning(message);
        t_diagnostic?.Invoke(message);
    }

    /// <summary>K-5: a context menu shows <c>Icon</c> file names only; an <c>IconSource</c> is ignored, said once per app run.</summary>
    private static void IconSourceIgnored()
    {
        if (t_iconSourceReported) return;
        t_iconSourceReported = true;
        const string message = "Reactor: a context-menu item's IconSource is ignored (menu bar only); use Icon with an image file name (spec 906 K-5).";
        Trace.TraceWarning(message);
        t_diagnostic?.Invoke(message);
    }
}

/// <summary>An item (with its bound action) or a sub-menu (with its own model).</summary>
internal sealed record ContextMenuEntry(string Title, string? Icon, bool IsEnabled, Action? Invoke, ContextMenuModel? Sub);

/// <summary>Test seams for the device fixtures (spec 906 §7.6): the last native menu a presentation built.</summary>
internal static class ContextMenuSeams
{
    [ThreadStatic] private static object? t_last;

    /// <summary>Apple: the last <c>UIMenu</c> built; Android: the last <c>PopupMenu</c> shown.</summary>
    internal static object? LastMenu { get => t_last; set => t_last = value; }

    /// <summary>Mac Catalyst: the secondary presses CX6 delivered by asking MAUI's pointer interaction itself.</summary>
    internal static int ForwardedPresses { get; set; }
}

/// <summary>A view's handler changes, for either registry (a Controls element's event, a page's too; a direct view's).</summary>
internal static class HandlerEvents
{
    public static IDisposable Subscribe(IView view, Action changed)
    {
        switch (view)
        {
            case VisualElement controls:
                void OnChanged(object? sender, EventArgs e) => changed();
                controls.HandlerChanged += OnChanged;
                return new Unsubscriber(() => controls.HandlerChanged -= OnChanged);
            case DirectView direct:
                // MAUI's ToHandler sets a direct view's Handler before the handler's SetVirtualView creates the native (a
                // Controls element's setter connects the handler first): a change whose native doesn't exist yet is
                // reported once it can, after the running dispatch (ContextMenu_Windows [direct]'s handler replacement).
                var live = true;
                void OnDirect()
                {
                    if (direct.Handler is not { PlatformView: null }) changed();
                    else Defer(() => { if (live) changed(); });
                }
                direct.HandlerChanged += OnDirect;
                return new Unsubscriber(() =>
                {
                    live = false;
                    direct.HandlerChanged -= OnDirect;
                });
            default:
                return new Unsubscriber(static () => { });
        }
    }

    [ThreadStatic] private static Action<Action>? t_defer;

    /// <summary>Test seam: how a deferred handler change is posted (default: the thread's MAUI dispatcher, else at once).</summary>
    internal static Action<Action>? DeferForTests { get => t_defer; set => t_defer = value; }

    private static void Defer(Action work)
    {
        if (t_defer is { } defer) defer(work);
        else if (Dispatcher.GetForCurrentThread() is { } dispatcher) dispatcher.Dispatch(work);
        else work();
    }

    private sealed class Unsubscriber(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;

        public void Dispose()
        {
            var dispose = _dispose;
            _dispose = null;
            dispose?.Invoke();
        }
    }
}

/// <summary>KA4's shared half: a layout, a content host or a scroll view is never a focus endpoint (it holds other views).</summary>
internal static class FocusEndpoints
{
    public static bool IsContainer(IView view) => view is Microsoft.Maui.ILayout or IContentView or IScrollView;
}

/// <summary>Runs its action once, at the first <see cref="Dispose"/> (review L9: one class for every unsubscription).</summary>
internal sealed class ActionDisposable(Action dispose) : IDisposable
{
    private Action? _dispose = dispose;

    public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
}
