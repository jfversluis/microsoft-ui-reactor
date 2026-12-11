using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Hosting;

namespace Microsoft.UI.Reactor.Maui.Handlers;

/// <summary>UIKit's focus headings, platform-neutral (KA3).</summary>
[Flags]
internal enum FocusHeading
{
    None = 0,
    Up = 1 << 0,
    Down = 1 << 1,
    Left = 1 << 2,
    Right = 1 << 3,
    Next = 1 << 4,
    Previous = 1 << 5,
    First = 1 << 8,
    Last = 1 << 9,
}

/// <summary>
/// The keyboard order (spec 906 §7.4.5 KA, §7.4.6 KO): a page whose views declare <c>TabIndex</c> or <c>IsTabStop</c>
/// owns an order (KA1/KN2), recomputed after each render that may change it. Android writes the cycle into the natives'
/// forward links (KO3, KO4, KO6) and a page-level key dispatcher departs excluded views (KO2); Apple's page focus
/// environment redirects Tab (KA3) where the window has a focus system (KA2).
/// </summary>
internal static class TabOrder
{
    /// <summary>A view with a focus endpoint on the page, in tree order.</summary>
    internal sealed record Entry(IView View, object Endpoint, int TreeIndex, bool Included, int? Index);

    /// <summary>KO3: a native's original forward link, recorded at Reactor's first write to that native.</summary>
    internal sealed class LinkRecord(int original, IView view)
    {
        public int Original { get; } = original;
        /// <summary>The view the native belonged to when recorded (its departure or detachment restores it).</summary>
        public IView View { get; } = view;
        /// <summary>V1: the native's own id, when Reactor gave it a unique one (restored with the link).</summary>
        public int? OriginalId;
    }

    internal sealed class PageOrder(Page page)
    {
        public Page Page { get; } = page;
        public bool Owned;
        public bool Dirty = true;
        /// <summary>KA2: the host's verdict at the last recompute (outside any focus update).</summary>
        public bool Hosted;
        public long Version;
        /// <summary>The order: included views by <c>TabIndex</c>, then tree order.</summary>
        public List<Entry> Candidates = [];
        /// <summary>The candidates in tree order, and each one's place in <see cref="Candidates"/> (per recompute).</summary>
        public List<Entry> CandidatesByTree = [];
        public Dictionary<Entry, int> Rank = [];
        /// <summary>Every view with an endpoint, in tree order (candidates and excluded views).</summary>
        public List<Entry> All = [];
        public Dictionary<object, Entry> ByEndpoint = new(ReferenceEqualityComparer.Instance);
        /// <summary>KO3: Reactor's records of the natives whose link it owns, by native (never re-read).</summary>
        public Dictionary<object, LinkRecord> Links = new(ReferenceEqualityComparer.Instance);
        /// <summary>The root that schedules this page's recomputes.</summary>
        public ReactorRoot? Root;
        /// <summary>
        /// KO3: a view's endpoint appears or changes with its handler, which a render needn't accompany (Android creates
        /// handlers after the commit): each possible endpoint's handler is watched while the page owns its order.
        /// </summary>
        public Dictionary<IView, IDisposable> Watches = new(ReferenceEqualityComparer.Instance);
        /// <summary>V2: the page's own handler, watched while it owns an order (a host lost without a render restores).</summary>
        public IDisposable? PageWatch;
        /// <summary>V2: the page has had a handler at a recompute (a null one after that is a lost host, not a late one).</summary>
        public bool Materialized;
        // KA3's transaction (Apple).
        public bool Echo;
        public long MoveGeneration;
        public bool Pending;
    }

    /// <summary>Android's "no link" (<c>View.NoId</c>).</summary>
    internal const int NoId = -1;

    private static readonly ConditionalWeakTable<Page, PageOrder> Pages = new();
    private static readonly ConditionalWeakTable<IView, object> Ghosts = new();
    [ThreadStatic] private static List<PageOrder>? t_owned;
    [ThreadStatic] private static List<(IView View, ReactorRoot Root)>? t_pending;
    [ThreadStatic] private static bool t_scheduled;
    [ThreadStatic] private static int t_writes;
    [ThreadStatic] private static Action<string>? t_diagnostic;
    [ThreadStatic] private static bool t_reported;

    [ThreadStatic] private static int t_moves;

    [ThreadStatic] private static List<string>? t_hostChecks;

    /// <summary>Test seam: each Tab ask's hosting verdict on this thread ("hosted", or the reason it isn't).</summary>
    internal static List<string>? HostChecks { get => t_hostChecks; set => t_hostChecks = value; }

    /// <summary>Test seam: KA3's moves posted on this thread (the iPad's 🟡 posts none).</summary>
    internal static int MovesPosted { get => t_moves; set => t_moves = value; }

    /// <summary>Test seam: forward-link writes on this thread (KO6's minimal writes).</summary>
    internal static int Writes { get => t_writes; set => t_writes = value; }

    [ThreadStatic] private static int t_renames;
    /// <summary>V1's seam: the ids made unique.</summary>
    internal static int Renames { get => t_renames; set => t_renames = value; }

    internal static Action<string>? Diagnostic { get => t_diagnostic; set => t_diagnostic = value; }

    internal static PageOrder? OrderOf(Page page) => Pages.TryGetValue(page, out var order) ? order : null;

    internal static bool AnyOwned => t_owned is { Count: > 0 };

    internal static void ResetForTests()
    {
        t_owned?.Clear();
        t_pending?.Clear();
        t_scheduled = false;
        t_writes = 0;
        t_renames = 0;
        t_diagnostic = null;
        t_reported = false;
    }

    // ── Triggers ────────────────────────────────────────────────────────────

    /// <summary>A view's declaration changed, or it became a ghost: its page is recomputed after the render.</summary>
    internal static void DeclarationChanged(Node node, IView view)
    {
        if (InteractionPort.Current.WritesNativeTabOrder)
        {
            // Spec 908 WK1: WinUI orders Tab itself; the declarations go on the view's endpoint.
            var state = Desktop.StateOf(view);
            NativeTabOrder.Declare(view, state?.TabIndex, state?.IsTabStop);
            return;
        }
        (t_pending ??= []).Add((view, node.Root));
        Schedule(node.Root);
    }

    /// <summary>An exit's start (spec 905 §3.4.5): the ghost leaves the order and is neutralized while attached (C3).</summary>
    internal static void MarkGhost(IView view) => Ghosts.AddOrUpdate(view, Ghosts);

    /// <summary>Any render may insert, remove or move a view of a page that owns an order.</summary>
    internal static void AfterCommit(ReactorRoot root)
    {
        if (t_owned is not { Count: > 0 } owned) return;
        foreach (var order in owned)
        {
            order.Dirty = true;
            order.Root ??= root;
        }
        Schedule(root);
    }

    private static void Schedule(ReactorRoot root)
    {
        if (t_scheduled) return;
        t_scheduled = true;
        root.Post(Flush);
    }

    internal static void Flush()
    {
        t_scheduled = false;
        if (t_pending is { Count: > 0 } pending)
        {
            var views = pending.ToArray();
            pending.Clear();
            foreach (var (view, root) in views)
                if (PageOf(view) is { } page)
                {
                    var order = Pages.GetValue(page, static p => new PageOrder(p));
                    order.Dirty = true;
                    order.Root ??= root;
                }
            // Pages that just gained a declaration aren't in the owned list yet.
            foreach (var (view, _) in views)
                if (PageOf(view) is { } page && OrderOf(page) is { Dirty: true } order) Recompute(order);
        }
        if (t_owned is { Count: > 0 } owned)
            foreach (var order in owned.ToArray())
                if (order.Dirty) Recompute(order);
    }

    internal static Page? PageOf(IView view)
    {
        for (IElement? element = view; element is not null; element = element.Parent)
            if (element is Page page) return page;
        return null;
    }

    /// <summary>A removed native (or a ghost's finalization): its records go back to their natives (KO4), the page relinks.</summary>
    internal static void Released(IView view)
    {
        NativeTabOrder.Released(view);
        if (t_owned is not { Count: > 0 } owned) return;
        foreach (var order in owned)
        {
            // By the records (not the order's entries): a ghost that stopped being an endpoint is still recorded.
            foreach (var (endpoint, record) in order.Links.ToArray())
            {
                if (!ReferenceEquals(record.View, view)) continue;
                Restore(order, endpoint);
                order.Dirty = true;
            }
        }
    }

    // ── The order ───────────────────────────────────────────────────────────

    internal static void Recompute(PageOrder order)
    {
        order.Dirty = false;
        var port = InteractionPort.Current;
        var all = new List<Entry>();
        var watched = new List<IView>();
        var owned = false;
        var tree = 0;
        Collect(order.Page, all, new HashSet<object>(ReferenceEqualityComparer.Instance), watched, ref owned, ref tree, port, ghost: false);
        if (!owned)
        {
            if (order.Owned) FinalRelease(order);
            return;
        }
        Watch(order, watched, port);
        order.PageWatch ??= port.WatchEndpoint(order.Page, () => EndpointChanged(order));
        order.Hosted = port.TabOrderHosted(order.Page, out var reason);
        // A page without a handler yet counts as hosted (it gets one later); one whose handler went (detached) lost its host.
        if (order.Page.Handler is not null) order.Materialized = true;
        else if (order.Materialized) order.Hosted = false;
        if (!order.Owned)
        {
            order.Owned = true;
            (t_owned ??= []).Add(order);
            if (!order.Hosted && reason.Length > 0 && !t_reported)
            {
                // KA2, K-10: a page the host can't serve keeps the platform's order (🟡), said once per app run.
                t_reported = true;
                var message = $"Reactor: a keyboard order is declared but {reason}; the platform's own order stands (spec 906 KA2).";
                Trace.TraceWarning(message);
                t_diagnostic?.Invoke(message);
            }
        }
        order.All = all;
        order.ByEndpoint = new(ReferenceEqualityComparer.Instance);
        foreach (var entry in all) order.ByEndpoint[entry.Endpoint] = entry;
        // KA1: TabIndex ascending, unset after every set one, ties in tree order (a stable sort).
        order.Candidates = [.. all.Where(e => e.Included).OrderBy(e => e.Index ?? int.MaxValue).ThenBy(e => e.TreeIndex)];
        order.CandidatesByTree = [.. order.Candidates.OrderBy(e => e.TreeIndex)];
        order.Rank = [];
        for (var i = 0; i < order.Candidates.Count; i++) order.Rank[order.Candidates[i]] = i;
        order.Version++;
        // H4: links are written only on a page the host serves (Reactor's page handler, or one not yet materialized); one
        // that isn't keeps its own links, and a page that stopped being served gets its originals back.
        if (port.WritesForwardLinks)
        {
            if (order.Hosted) WriteLinks(order, port);
            else foreach (var endpoint in order.Links.Keys.ToArray()) Restore(order, endpoint);
        }
    }

    private static void Collect(IVisualTreeElement element, List<Entry> all, HashSet<object> seen, List<IView> watched, ref bool owned, ref int tree, InteractionPort port, bool ghost, bool hidden = false)
    {
        if (element is IView view && element is not Page)
        {
            ghost |= Ghosts.TryGetValue(view, out _);
            // A view under a collapsed or hidden ancestor can't take focus: it is no candidate.
            hidden |= view.Visibility != Visibility.Visible;
            var state = ghost ? null : Desktop.StateOf(view);
            // A set TabIndex or IsTabStop(false) opts the page in; IsTabStop(true) alone is the default and doesn't.
            if (state is { TabIndex: not null } or { IsTabStop: false }) owned = true;
            var endpoint = port.FocusEndpoint(view);
            // A view without a handler yet may become an endpoint when it gets one.
            if (endpoint is not null || view.Handler is null) watched.Add(view);
            if (endpoint is not null && seen.Add(endpoint))
            {
                var included = !ghost && !hidden && state?.IsTabStop != false && view.IsEnabled;
                all.Add(new Entry(view, endpoint, tree++, included, state?.TabIndex));
            }
        }
        foreach (var child in element.GetVisualChildren()) Collect(child, all, seen, watched, ref owned, ref tree, port, ghost, hidden);
    }

    /// <summary>The page's possible endpoints are watched for a handler change (a new or replaced endpoint); others aren't.</summary>
    private static void Watch(PageOrder order, List<IView> watched, InteractionPort port)
    {
        var keep = new HashSet<IView>(watched, ReferenceEqualityComparer.Instance);
        foreach (var view in order.Watches.Keys.ToArray())
            if (!keep.Contains(view) && order.Watches.Remove(view, out var stale)) stale.Dispose();
        foreach (var view in watched)
            if (!order.Watches.ContainsKey(view)) order.Watches[view] = port.WatchEndpoint(view, () => EndpointChanged(order));
    }

    private static void EndpointChanged(PageOrder order)
    {
        if (!order.Owned || order.Root is not { } root) return;
        order.Dirty = true;
        Schedule(root);
    }

    // ── Android: the cycle's links (KO3–KO6) ────────────────────────────────

    private static void WriteLinks(PageOrder order, InteractionPort port)
    {
        UniqueIds(order, port);
        var desired = new Dictionary<object, (int Next, IView View)>(ReferenceEqualityComparer.Instance);
        var candidates = order.Candidates;
        for (var i = 0; i < candidates.Count; i++)
            desired[candidates[i].Endpoint] = (port.EnsureFocusId(candidates[(i + 1) % candidates.Count].Endpoint), candidates[i].View);
        // KO3: every excluded view is neutralized, so it is nobody's predecessor (its original stays recorded).
        foreach (var entry in order.All)
            if (!entry.Included) desired[entry.Endpoint] = (NoId, entry.View);
        foreach (var (endpoint, (next, view)) in desired)
        {
            if (!order.Links.ContainsKey(endpoint)) order.Links[endpoint] = new LinkRecord(port.ReadNextFocus(endpoint), view);
            Write(endpoint, next, port);
        }
        foreach (var (endpoint, record) in order.Links.ToArray())
        {
            if (desired.ContainsKey(endpoint)) continue;
            // C3: an exiting ghost stays neutralized until its native's detachment (Released), even once its isolation has
            // made it no endpoint (Android: not focusable); restored then, never while it is attached.
            if (Ghosts.TryGetValue(record.View, out _)) Write(endpoint, NoId, port);
            // A recorded native that left the page (detached, a native replaced): its original goes back.
            else Restore(order, endpoint);
        }
    }

    /// <summary>
    /// V1: Android resolves a link by id, searching outwards from the view, so a candidate whose id another endpoint of the
    /// page shares (AppCompat's search editors all carry <c>search_src_text</c>) makes both directions ambiguous: while the
    /// page owns its order, that candidate gets a unique id, its original recorded with its link and restored with it (KO4).
    /// </summary>
    private static void UniqueIds(PageOrder order, InteractionPort port)
    {
        var counts = new Dictionary<int, int>();
        var shared = false;
        foreach (var entry in order.All)
        {
            var id = port.ReadFocusId(entry.Endpoint);
            if (id == NoId) continue;
            var n = counts[id] = counts.GetValueOrDefault(id) + 1;
            shared |= n > 1;
        }
        if (!shared) return;
        foreach (var entry in order.Candidates)
        {
            var id = port.ReadFocusId(entry.Endpoint);
            if (id == NoId || counts[id] < 2) continue;
            if (!order.Links.TryGetValue(entry.Endpoint, out var record))
                order.Links[entry.Endpoint] = record = new LinkRecord(port.ReadNextFocus(entry.Endpoint), entry.View);
            record.OriginalId ??= id;
            port.WriteFocusId(entry.Endpoint, port.NewFocusId());
            counts[id]--;
            t_renames++;
        }
    }

    private static void Write(object endpoint, int next, InteractionPort port)
    {
        if (port.ReadNextFocus(endpoint) == next) return;
        port.WriteNextFocus(endpoint, next);
        t_writes++;
    }

    private static void Restore(PageOrder order, object endpoint)
    {
        if (!order.Links.Remove(endpoint, out var record)) return;
        var port = InteractionPort.Current;
        if (record.OriginalId is { } id && port.ReadFocusId(endpoint) != id) port.WriteFocusId(endpoint, id);
        if (port.ReadNextFocus(endpoint) == record.Original) return;
        port.WriteNextFocus(endpoint, record.Original);
        t_writes++;
    }

    /// <summary>KO4: the page's last declaration went: every recorded original back to its recorded native, once.</summary>
    private static void FinalRelease(PageOrder order)
    {
        order.Owned = false;
        t_owned?.Remove(order);
        foreach (var watch in order.Watches.Values) watch.Dispose();
        order.Watches.Clear();
        order.PageWatch?.Dispose();
        order.PageWatch = null;
        foreach (var endpoint in order.Links.Keys.ToArray()) Restore(order, endpoint);
        order.Candidates = [];
        order.CandidatesByTree = [];
        order.Rank.Clear();
        order.All = [];
        order.ByEndpoint.Clear();
        order.Version++;
    }

    /// <summary>
    /// KO2: the page's key dispatcher. Tab or ⇧Tab (no other modifier) while an <b>excluded</b> view of an owned page has
    /// focus moves to the next or previous candidate by tree position and is consumed; everything else isn't.
    /// </summary>
    internal static bool DispatchTab(Page page, object? focused, bool shift)
    {
        if (OrderOf(page) is not { Owned: true } order || focused is null) return false;
        if (order.Dirty) Recompute(order);
        if (!order.ByEndpoint.TryGetValue(focused, out var from) || from.Included) return false;
        if (ByTree(order, from, shift ? -1 : 1) is not { } target) return false;
        return InteractionPort.Current.RequestFocus(target.Endpoint);
    }

#if ANDROID
    [ThreadStatic] private static bool t_consumingUp;

    /// <summary>KO2 on the page's view group: a Tab's down moves (when DispatchTab acts) and its up is consumed with it.</summary>
    internal static bool HandlesTab(global::Android.Views.View host, global::Android.Views.KeyEvent key)
    {
        if (key.Action == global::Android.Views.KeyEventActions.Up)
        {
            var consume = t_consumingUp;
            t_consumingUp = false;
            return consume;
        }
        if (key.Action != global::Android.Views.KeyEventActions.Down || (host as Microsoft.Maui.Platform.ContentViewGroup)?.CrossPlatformLayout is not Page page) return false;
        var focused = host.FindFocus();
        t_consumingUp = DispatchTab(page, focused, key.IsShiftPressed);
        return t_consumingUp;
    }
#endif

    /// <summary>KA6, KO2: from an excluded view, the next (or previous) candidate by tree position, wrapping.</summary>
    internal static Entry? ByTree(PageOrder order, Entry from, int direction)
    {
        var byTree = order.CandidatesByTree;
        if (byTree.Count == 0) return null;
        // The first candidate after `from` in tree order (a binary search over the tree positions).
        int lo = 0, hi = byTree.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (byTree[mid].TreeIndex <= from.TreeIndex) lo = mid + 1;
            else hi = mid;
        }
        if (direction > 0) return lo < byTree.Count ? byTree[lo] : byTree[0];
        // `from` is excluded (the dispatcher's departure), so it is never in the list: the one before is the previous.
        var before = lo - 1;
        return before >= 0 ? byTree[before] : byTree[^1];
    }

    /// <summary>The order's next (or previous) candidate from an included view, wrapping.</summary>
    internal static Entry? InOrder(PageOrder order, Entry from, int direction)
    {
        if (!order.Rank.TryGetValue(from, out var i) || order.Candidates.Count == 0) return null;
        var n = order.Candidates.Count;
        return order.Candidates[((i + direction) % n + n) % n];
    }

    // ── Apple: the focus environment's transaction (KA3) ────────────────────

    /// <summary>
    /// KA3: UIKit asks the page's focus environment about an update. Returns true to let UIKit proceed; false refuses and,
    /// when the order's choice differs from UIKit's, posts the move (bound to a generation) that makes it first responder.
    /// </summary>
    internal static bool ShouldUpdateFocus(Page page, FocusHeading heading, object? previous, object? proposed)
    {
        if (OrderOf(page) is not { Owned: true } order) return true;
        // 1. Echo: Reactor's own move passes.
        if (order.Echo) return true;
        // 2. A pending move answers this keystroke: UIKit's re-asks and its First/Last retry are refused, nothing posted.
        if (order.Pending) return false;
        var port = InteractionPort.Current;
        if (order.Dirty) Recompute(order);
        // K-10: where the ask's own verdict can't be trusted (iOS: the Tab's transient focus system), the recompute's
        // decides too, so an iPad without Full Keyboard Access keeps UIKit's order.
        var hosted = port.TabOrderHosted(page, out var reason) && (port.HostVerdictReliableInAsk || order.Hosted);
        t_hostChecks?.Add(hosted ? "hosted" : reason.Length > 0 ? reason : "not hosted at the last recompute");
        if (!hosted) return true;
        // 3. A Tab from this page only: Next/Previous, or First/Last (UIKit's wrap); anything else passes.
        var direction = (heading & FocusHeading.Next) != 0 || (heading & FocusHeading.First) != 0 ? 1
            : (heading & FocusHeading.Previous) != 0 || (heading & FocusHeading.Last) != 0 ? -1 : 0;
        if ((heading & (FocusHeading.Up | FocusHeading.Down | FocusHeading.Left | FocusHeading.Right)) != 0) direction = 0;
        if (direction == 0 || previous is null || port.EntryOf(order, previous) is not { } from) return true;
        // 4. Decide: the order's choice; UIKit's own when they agree.
        var target = Next(order, from, direction, port);
        if (target is null) return true;
        if (proposed is not null && port.EntryOf(order, proposed) is { } proposal && ReferenceEquals(proposal.Endpoint, target.Endpoint)) return true;
        var generation = ++order.MoveGeneration;
        order.Pending = true;
        t_moves++;
        var origin = from;
        var aim = target;
        port.PostFocusMove(page, () =>
        {
            if (generation != order.MoveGeneration) return;
            order.Pending = false;
            // 5. Dropped when the page isn't current or the host detached; recomputed when the target stopped being one.
            if (!port.IsCurrentPage(page)) return;
            if (order.Dirty) Recompute(order);
            var chosen = order.ByEndpoint.TryGetValue(aim.Endpoint, out var fresh) && fresh.Included && port.Candidate(order, fresh) ? fresh : null;
            if (chosen is null && order.ByEndpoint.TryGetValue(origin.Endpoint, out var o)) chosen = Next(order, o, direction, port);
            if (chosen is null) return;
            order.Echo = true;
            try
            {
                port.BecomeFirstResponder(chosen.Endpoint);
            }
            finally
            {
                order.Echo = false;
            }
        });
        return false;
    }

    /// <summary>KA5: the next candidate in the direction that can take focus now.</summary>
    private static Entry? Next(PageOrder order, Entry from, int direction, InteractionPort port)
    {
        var start = from;
        for (var guard = 0; guard <= order.Candidates.Count; guard++)
        {
            var next = start.Included ? InOrder(order, start, direction) : ByTree(order, start, direction);
            if (next is null || ReferenceEquals(next, from)) return null;
            if (port.Candidate(order, next)) return next;
            start = next;
        }
        return null;
    }
}
