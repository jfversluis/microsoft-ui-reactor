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
    internal sealed class Build(long generation, Node node, Page page, MenuBarItemData[] menus)
    {
        public long Generation { get; } = generation;
        public Node Node { get; } = node;
        public Page Page { get; } = page;
        /// <summary>The records this build's items were made from (a callback-only rebind replaces them, same structure).</summary>
        public MenuBarItemData[] Menus = menus;
        public bool Retired;
        public readonly List<string> Tokens = [];
    }

    /// <summary>MB7: a replacement waiting for a menu's tracking to end, bound to the page's declaration it came from.</summary>
    private sealed class Held(Node node, MenuBarItemData[]? menus, long declaration)
    {
        public Node Node { get; } = node;
        public MenuBarItemData[]? Menus = menus;
        public long Declaration { get; } = declaration;
    }

    /// <summary>A page's menu bar: its live build, a held replacement, and its declaration count (H2's revalidation).</summary>
    private sealed class PageState
    {
        public Build? Live;
        public Held? Held;
        public long Declarations;
        public bool Released;
    }

    /// <summary>A live token's item: the record it runs (a callback-only rebind replaces it in place) and its build.</summary>
    private sealed class Entry(MenuFlyoutItemData record, Build build)
    {
        public MenuFlyoutItemData Record = record;
        public Build Build { get; } = build;
    }

    private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<Page, PageState> Pages = new();
    [ThreadStatic] private static Dictionary<string, Entry>? t_live;
    [ThreadStatic] private static long t_generation;
    [ThreadStatic] private static long t_token;
    [ThreadStatic] private static int t_installFailures;
    [ThreadStatic] private static bool t_failureReported;
    [ThreadStatic] private static int t_replacements;
    [ThreadStatic] private static HashSet<Page>? t_heldPages;
    [ThreadStatic] private static bool t_iconSourceReported;
    [ThreadStatic] private static Action<string>? t_diagnostic;

    private static Dictionary<string, Entry> Live => t_live ??= new(StringComparer.Ordinal);

    /// <summary>C1: how many times the menu-bar host couldn't be installed (Reactor's items left out).</summary>
    internal static int InstallFailures => t_installFailures;

    /// <summary>Test seam: how many replacements were written.</summary>
    internal static int Replacements => t_replacements;

    /// <summary>Test seam: the live tokens.</summary>
    internal static IReadOnlyCollection<string> LiveTokens => Live.Keys;

    /// <summary>Test seam: whether the page has a replacement held for a menu's tracking (MB7).</summary>
    internal static bool HasHeld(Page page) => Pages.TryGetValue(page, out var state) && state.Held is not null;

    internal static Action<string>? Diagnostic { get => t_diagnostic; set => t_diagnostic = value; }

    /// <summary>MB7 (Mac): whether AppKit's main menu is tracking; a replacement then waits for the end.</summary>
    internal static bool Tracking { get => t_tracking; set => t_tracking = value; }

    [ThreadStatic] private static bool t_tracking;

    internal static void ResetForTests()
    {
        t_live?.Clear();
        t_heldPages?.Clear();
        t_installFailures = 0;
        t_failureReported = false;
        t_replacements = 0;
        t_diagnostic = null;
        t_droppedReported?.Clear();
        t_droppedAccelerators = 0;
        t_iconSourceReported = false;
        Tracking = false;
    }

    private static PageState StateOf(Page page) => Pages.GetValue(page, static _ => new PageState());

    /// <summary>MB6: the page's declared menus changed (structurally); an equal render never comes here.</summary>
    public static void Apply(Node node, Page page, MenuBarItemData[]? menus)
    {
        var state = StateOf(page);
        state.Released = false;
        var declaration = ++state.Declarations;
        if (Tracking && state.Live is not null)
        {
            // MB7: the newest replacement waits for the menu's end; an equal one is dropped by the caller's comparison.
            state.Held = new Held(node, menus, declaration);
            (t_heldPages ??= new(ReferenceEqualityComparer.Instance)).Add(page);
            return;
        }
        DropHeld(page, state);
        Replace(node, page, state, menus);
    }

    private static void DropHeld(Page page, PageState state)
    {
        state.Held = null;
        t_heldPages?.Remove(page);
    }

    private static void Replace(Node node, Page page, PageState state, MenuBarItemData[]? menus)
    {
        RetireBuild(state);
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
                Report($"Reactor: the menu bar isn't installed: {reason}. Reactor's menu-bar items and their accelerators are left out (spec 906 MB3).");
            }
            return;
        }
        var build = new Build(++t_generation, node, page, menus);
        state.Live = build;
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
        if (InteractionPort.Current.MenuBarNeedsToolbarHost) WatchToolbarHost(page);
    }

    private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<Page, object> ToolbarChecked = new();

    /// <summary>
    /// Spec 908 WMB1b: MAUI shows a page's menu bar on Windows only inside a navigation toolbar's host (W6.1, W6.8): once the
    /// page is loaded (its place in the tree is final), a page with menus and no such host gets one diagnostic.
    /// </summary>
    private static void WatchToolbarHost(Page page)
    {
        if (ToolbarChecked.TryGetValue(page, out _)) return;
        ToolbarChecked.Add(page, page);
        if (page.IsLoaded)
        {
            CheckToolbarHost(page);
            return;
        }
        void Loaded(object? sender, EventArgs e)
        {
            page.Loaded -= Loaded;
            CheckToolbarHost(page);
        }
        page.Loaded += Loaded;
    }

    internal static void CheckToolbarHost(Page page)
    {
        if (page.MenuBarItems.Count == 0 || HasToolbarHost(page)) return;
        Report($"Reactor: the page '{page.Title}' declares a menu bar but isn't inside a NavigationStack or Shell; MAUI shows a page's menu bar on Windows only there (a Flyout's or Tabs' page needs a NavigationStack too), so it is invisible (spec 908 WMB1b).");
    }

    /// <summary>
    /// WMB1b: whether a navigation page or a Shell hosts <paramref name="page"/>. W47: a flyout page's or a tabbed page's
    /// content page shows no menu bar on Windows; inside a navigation page there it does.
    /// </summary>
    internal static bool HasToolbarHost(Page page)
    {
        for (var parent = page.Parent; parent is not null; parent = parent.Parent)
            if (parent is NavigationPage or Shell) return true;
        return false;
    }

    private static void Report(string message)
    {
        Trace.TraceWarning(message);
        t_diagnostic?.Invoke(message);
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
                        IconFile = IconFileOf(data),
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
                    if (sub.Icon is { Length: > 0 } icon) subItem.IconImageSource = icon;
                    foreach (var child in Children(sub.Items, build)) subItem.Add(child);
                    yield return subItem;
                    break;
            }
        }
    }

    /// <summary>
    /// The native command's image file: a <c>FileImageSource</c>'s file or <c>Icon</c>. Another <c>IconSource</c> (a URI, a
    /// stream, a font glyph) can't be a menu-bar image: left out, said once per app run.
    /// </summary>
    private static string? IconFileOf(MenuFlyoutItemData data)
    {
        switch (data.IconSource)
        {
            case null:
                return data.Icon;
            case FileImageSource file:
                return file.File;
            default:
                if (!t_iconSourceReported)
                {
                    t_iconSourceReported = true;
                    Report($"Reactor: the menu-bar item '{data.Text}' has an IconSource that isn't a file ({data.IconSource.GetType().Name}); menu-bar images are files, so it is left out (spec 906 §7.3).");
                }
                return data.Icon;
        }
    }

    /// <summary>
    /// A render whose menus are structurally equal to the page's last declaration (callbacks aside). While a replacement is
    /// held (MB7) the held records take them and the shown build is left alone (H1: its tokens keep their own records);
    /// otherwise the live build's entries take the new records, in the build's order, only if the build was made from the
    /// same structure. Nothing native is written.
    /// </summary>
    public static void Rebind(Page page, MenuBarItemData[] menus)
    {
        if (!Pages.TryGetValue(page, out var state)) return;
        if (state.Held is { } held)
        {
            if (Same(held.Menus, menus)) held.Menus = menus;
            return;
        }
        if (state.Live is not { } build || !Same(build.Menus, menus) || t_live is not { } live) return;
        build.Menus = menus;
        var index = 0;
        foreach (var menu in menus) Rebind(menu.Items, build, live, ref index);
    }

    // The build's tokens are in its records' order (Children), so the n-th item record takes the n-th token's entry.
    private static void Rebind(MenuFlyoutItemBase[] items, Build build, Dictionary<string, Entry> live, ref int index)
    {
        foreach (var item in items)
        {
            if (item is MenuFlyoutItemData data && index < build.Tokens.Count)
            {
                if (live.TryGetValue(build.Tokens[index++], out var entry)) entry.Record = data;
            }
            else if (item is MenuFlyoutSubItemData sub) Rebind(sub.Items, build, live, ref index);
        }
    }

    /// <summary>MB4: a build's tokens leave the live table synchronously when it is replaced.</summary>
    private static void RetireBuild(PageState state)
    {
        if (state.Live is not { } build) return;
        state.Live = null;
        build.Retired = true;
        if (t_live is { } live)
            foreach (var token in build.Tokens) live.Remove(token);
    }

    /// <summary>The page's native was released: its build's tokens leave the live table and a held replacement is dropped.</summary>
    internal static void Retire(Page page)
    {
        if (!Pages.TryGetValue(page, out var state)) return;
        state.Released = true;
        DropHeld(page, state);
        RetireBuild(state);
    }

    /// <summary>
    /// MB4: a native command's dispatch (Apple's host, Windows' <c>Clicked</c>): a token of a live build runs its captured
    /// record's callback; any other token (a retired build's, an unknown one) does nothing. Only a page that is current and
    /// in the window that has the keyboard runs anything (a menu bar belongs to the key window).
    /// </summary>
    internal static void Dispatch(string? token)
    {
        if (token is null || t_live is not { } live || !live.TryGetValue(token, out var entry)) return;
        if (entry.Build.Retired || !entry.Record.IsEnabled || entry.Record.OnClick is not { } click) return;
        // A navigated-away (or covered) page's build is retained but not current: nothing runs (MB4, I18a).
        var port = InteractionPort.Current;
        if (entry.Build.Node.Unmounted || !port.IsCurrentPage(entry.Build.Page) || !port.InKeyWindow(entry.Build.Page)) return;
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
    /// before or right after the end, still finds the shown build live), and only if it is still the page's newest
    /// declaration, its node mounted and its page not released (H2).
    /// </summary>
    internal static void TrackingEnded()
    {
        Tracking = false;
        if (t_heldPages is not { Count: > 0 } pages) return;
        foreach (var page in pages.ToArray())
        {
            if (!Pages.TryGetValue(page, out var state) || state.Held is not { } held) continue;
            var declaration = held.Declaration;
            held.Node.Root.Post(() => ApplyHeld(page, state, declaration));
        }
    }

    private static void ApplyHeld(Page page, PageState state, long declaration)
    {
        if (state.Held is not { } held || held.Declaration != declaration || state.Declarations != declaration) return;
        if (Tracking) return; // tracking again: the next end posts it
        DropHeld(page, state);
        if (held.Node.Unmounted || state.Released) return;
        Replace(held.Node, page, state, held.Menus);
    }

    /// <summary>MB8: whether any page has a live Reactor menu bar (an activation then requests one rebuild).</summary>
    internal static bool AnyLive => t_live is { Count: > 0 };

    /// <summary>Whether any page has a live build or a held replacement (a release then looks for pages).</summary>
    internal static bool AnyState => AnyLive || t_heldPages is { Count: > 0 };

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
                    if (x.Text != y.Text || x.Icon != y.Icon || x.IsEnabled != y.IsEnabled || !Props.SameImage(x.IconSource, y.IconSource)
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
