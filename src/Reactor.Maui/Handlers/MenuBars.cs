using System.Diagnostics;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>
/// A menu-bar item Reactor builds (spec 906 MB2): its native command is Reactor's own (Apple: Reactor's selector and a
/// never-reused token), so MAUI's index never names it. On Windows (4g) MAUI's handler raises <c>Clicked</c>.
/// </summary>
internal sealed class ReactorMenuBarItem : MenuFlyoutItem
{
    public required string Token { get; init; }

    /// <summary>MB5: a disabled item's command has no target (Apple: a selector nobody implements).</summary>
    public required bool Disabled { get; init; }

    /// <summary>The image file name for the native command (Apple), from <c>IconSource</c> or <c>Icon</c>.</summary>
    public string? IconFile { get; init; }

    public ReactorMenuBarItem() => Clicked += static (s, _) => MenuBars.Dispatch(((ReactorMenuBarItem)s!).Token);
}

/// <summary>
/// The menu bar (spec 906 §7.4.2): a page's records become new MAUI objects at every change (MB6), each item a
/// <see cref="ReactorMenuBarItem"/> whose token is verified at dispatch against the live builds (MB4), upstream of MAUI.
/// </summary>
internal static class MenuBars
{
    internal sealed class Build(long generation, Node node, Page page)
    {
        public long Generation { get; } = generation;
        public Node Node { get; } = node;
        public Page Page { get; } = page;
        public bool Retired;
        public readonly List<string> Tokens = [];
    }

    private sealed record Entry(MenuFlyoutItemData Record, Build Build);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Page, Build> Builds = new();
    [ThreadStatic] private static Dictionary<string, Entry>? t_live;
    [ThreadStatic] private static long t_generation;
    [ThreadStatic] private static long t_token;
    [ThreadStatic] private static int t_installFailures;
    [ThreadStatic] private static bool t_failureReported;
    [ThreadStatic] private static int t_replacements;
    [ThreadStatic] private static Dictionary<Page, (Node Node, MenuBarItemData[]? Menus)>? t_held;
    [ThreadStatic] private static Action<string>? t_diagnostic;

    private static Dictionary<string, Entry> Live => t_live ??= new(StringComparer.Ordinal);

    /// <summary>C1: how many times the menu-bar host couldn't be installed (Reactor's items left out).</summary>
    internal static int InstallFailures => t_installFailures;

    /// <summary>Test seam: how many replacements were written.</summary>
    internal static int Replacements => t_replacements;

    /// <summary>Test seam: the live tokens.</summary>
    internal static IReadOnlyCollection<string> LiveTokens => Live.Keys;

    internal static Action<string>? Diagnostic { get => t_diagnostic; set => t_diagnostic = value; }

    /// <summary>MB7 (Mac): whether AppKit's main menu is tracking; a replacement then waits for the end.</summary>
    internal static bool Tracking { get => t_tracking; set => t_tracking = value; }

    [ThreadStatic] private static bool t_tracking;

    internal static void ResetForTests()
    {
        t_live?.Clear();
        t_held?.Clear();
        t_installFailures = 0;
        t_failureReported = false;
        t_replacements = 0;
        t_diagnostic = null;
        t_droppedReported?.Clear();
        t_droppedAccelerators = 0;
        Tracking = false;
    }

    /// <summary>MB6: the page's declared menus changed (structurally); an equal render never comes here.</summary>
    public static void Apply(Node node, Page page, MenuBarItemData[]? menus)
    {
        if (Tracking && Builds.TryGetValue(page, out _))
        {
            // MB7: the newest replacement waits for the menu's end; an equal one is dropped by the caller's comparison.
            (t_held ??= new(ReferenceEqualityComparer.Instance))[page] = (node, menus);
            return;
        }
        Replace(node, page, menus);
    }

    private static void Replace(Node node, Page page, MenuBarItemData[]? menus)
    {
        Retire(page);
        if (menus is not { Length: > 0 })
        {
            if (page.MenuBarItems.Count > 0) page.MenuBarItems.Clear();
            return;
        }
        // C1: the host verifies every Reactor command; without it nothing of Reactor's is installed (never MAUI's index).
        if (!InteractionPort.Current.EnsureMenuBarHost(page, out var reason))
        {
            t_installFailures++;
            if (page.MenuBarItems.Count > 0) page.MenuBarItems.Clear();
            if (!t_failureReported)
            {
                t_failureReported = true;
                var message = $"Reactor: the menu bar isn't installed: {reason}. Reactor's menu-bar items and their accelerators are left out (spec 906 MB3).";
                Trace.TraceWarning(message);
                t_diagnostic?.Invoke(message);
            }
            return;
        }
        var build = new Build(++t_generation, node, page);
        Builds.AddOrUpdate(page, build);
        var items = new List<MenuBarItem>(menus.Length);
        foreach (var menu in menus)
        {
            var top = new MenuBarItem { Text = menu.Title };
            foreach (var child in Children(menu.Items, build)) top.Add(child);
            items.Add(top);
        }
        t_replacements++;
        page.MenuBarItems.Clear();
        foreach (var item in items) page.MenuBarItems.Add(item);
    }

    private static IEnumerable<IMenuElement> Children(MenuFlyoutItemBase[] items, Build build)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case MenuFlyoutItemData data:
                    var token = $"rx:{build.Generation}:{++t_token}";
                    var native = new ReactorMenuBarItem
                    {
                        Token = token,
                        Disabled = !data.IsEnabled,
                        IsEnabled = data.IsEnabled,
                        Text = data.Text,
                        IconFile = data.IconSource is FileImageSource file ? file.File : data.Icon,
                    };
                    if (data.KeyboardAccelerators is { } accelerators)
                        foreach (var accelerator in accelerators)
                            native.KeyboardAccelerators.Add(new KeyboardAccelerator { Key = accelerator.Key, Modifiers = accelerator.Modifiers });
                    Live[token] = new Entry(data, build);
                    build.Tokens.Add(token);
                    yield return native;
                    break;
                case MenuFlyoutSeparatorData:
                    yield return new MenuFlyoutSeparator();
                    break;
                case MenuFlyoutSubItemData sub:
                    var subItem = new MenuFlyoutSubItem { Text = sub.Text };
                    foreach (var child in Children(sub.Items, build)) subItem.Add(child);
                    yield return subItem;
                    break;
            }
        }
    }

    /// <summary>
    /// A render whose menus are structurally equal (callbacks aside): the live build's entries take the new records, in the
    /// build's order, and nothing native is written (an equal render writes nothing).
    /// </summary>
    public static void Rebind(Page page, MenuBarItemData[] menus)
    {
        if (!Builds.TryGetValue(page, out var build) || t_live is not { } live) return;
        var index = 0;
        foreach (var menu in menus) Walk(menu.Items);

        void Walk(MenuFlyoutItemBase[] items)
        {
            foreach (var item in items)
            {
                if (item is MenuFlyoutItemData data && index < build.Tokens.Count && live.ContainsKey(build.Tokens[index]))
                    live[build.Tokens[index++]] = new Entry(data, build);
                else if (item is MenuFlyoutSubItemData sub) Walk(sub.Items);
            }
        }
    }

    /// <summary>MB4: a build's tokens leave the live table synchronously when it is replaced or its page released.</summary>
    internal static void Retire(Page page)
    {
        if (!Builds.TryGetValue(page, out var build)) return;
        Builds.Remove(page);
        build.Retired = true;
        if (t_live is { } live)
            foreach (var token in build.Tokens) live.Remove(token);
    }

    /// <summary>
    /// MB4: a native command's dispatch (Apple's host, Windows' <c>Clicked</c>): a token of a live build runs its captured
    /// record's callback; any other token (a retired build's, an unknown one) does nothing.
    /// </summary>
    internal static void Dispatch(string? token)
    {
        if (token is null || t_live is not { } live || !live.TryGetValue(token, out var entry)) return;
        if (entry.Build.Retired || !entry.Record.IsEnabled || entry.Record.OnClick is not { } click) return;
        // A navigated-away (or covered) page's build is retained but not current: nothing runs (MB4, I18a).
        if (entry.Build.Node.Unmounted || !InteractionPort.Current.IsCurrentPage(entry.Build.Page)) return;
        try
        {
            click();
        }
        catch (Exception error)
        {
            entry.Build.Node.Root.ReportCallbackError(entry.Build.Node, error);
        }
    }

    /// <summary>
    /// MB7: AppKit's menu ended tracking: each held replacement is applied posted (the clicked item's action, delivered
    /// before or right after the end, still finds the shown build live).
    /// </summary>
    internal static void TrackingEnded()
    {
        Tracking = false;
        if (t_held is not { Count: > 0 } held) return;
        var pending = held.ToArray();
        held.Clear();
        foreach (var (page, (node, menus)) in pending)
            node.Root.Post(() =>
            {
                if (Tracking) Apply(node, page, menus);
                else Replace(node, page, menus);
            });
    }

    /// <summary>MB8: whether any page has a live Reactor menu bar (an activation then requests one rebuild).</summary>
    internal static bool AnyLive => t_live is { Count: > 0 };

    [ThreadStatic] private static HashSet<string>? t_droppedReported;
    [ThreadStatic] private static int t_droppedAccelerators;

    /// <summary>MB12: accelerators left out because the system's menus use their key (counted per build's item).</summary>
    internal static int DroppedAccelerators => t_droppedAccelerators;

    /// <summary>
    /// MB12: an item's accelerator collides with a system command's key equivalent (which would drop Reactor's whole menu
    /// from UIKit's build): the item is kept without it, said once per key per app run.
    /// </summary>
    internal static void AcceleratorDropped(string item, KeyboardAcceleratorModifiers modifiers, string key, string owner)
    {
        t_droppedAccelerators++;
        var shortcut = $"{(modifiers == KeyboardAcceleratorModifiers.None ? "" : modifiers + "+")}{key}";
        if (!(t_droppedReported ??= []).Add(shortcut)) return;
        var message = $"Reactor: the menu-bar item '{item}' leaves out its accelerator {shortcut}: the system's '{owner}' uses that key (spec 906 MB12).";
        Trace.TraceWarning(message);
        t_diagnostic?.Invoke(message);
    }

    /// <summary>MB8: a scene became active; with a live Reactor menu bar, exactly one rebuild is requested (I15f).</summary>
    internal static void SceneActivated(Action requestRebuild)
    {
        if (AnyLive) requestRebuild();
    }

    /// <summary>Structural equality of two declarations (records hold arrays, which compare by reference).</summary>
    internal static bool Same(MenuBarItemData[]? a, MenuBarItemData[]? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null || a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++)
            if (a[i].Title != b[i].Title || !SameItems(a[i].Items, b[i].Items)) return false;
        return true;
    }

    private static bool SameItems(MenuFlyoutItemBase[] a, MenuFlyoutItemBase[] b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++)
        {
            switch (a[i], b[i])
            {
                case (MenuFlyoutItemData x, MenuFlyoutItemData y):
                    // Callbacks aren't structure: a callback-only change rebinds the build's entries (Rebind), no replacement.
                    if (x.Text != y.Text || x.Icon != y.Icon || x.IsEnabled != y.IsEnabled || !Equals(x.IconSource, y.IconSource)
                        || !SameAccelerators(x.KeyboardAccelerators, y.KeyboardAccelerators)) return false;
                    break;
                case (MenuFlyoutSeparatorData, MenuFlyoutSeparatorData):
                    break;
                case (MenuFlyoutSubItemData x, MenuFlyoutSubItemData y):
                    if (x.Text != y.Text || x.Icon != y.Icon || !SameItems(x.Items, y.Items)) return false;
                    break;
                default:
                    return false;
            }
        }
        return true;
    }

    private static bool SameAccelerators(KeyboardAcceleratorData[]? a, KeyboardAcceleratorData[]? b) =>
        ReferenceEquals(a, b) || (a ?? []).AsSpan().SequenceEqual(b ?? []);
}
