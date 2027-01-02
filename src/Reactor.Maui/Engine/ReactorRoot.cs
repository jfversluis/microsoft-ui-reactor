using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;

namespace Microsoft.UI.Reactor.Hosting;

/// <summary>
/// Mounts an element tree through a renderer's handlers and keeps it up to date.
/// State changes are batched: every component marked dirty before the posted flush
/// runs re-renders once, parents before children, and effects run after the commit.
/// </summary>
/// <remarks>
/// Errors thrown while rendering, mounting or running effects go to the nearest
/// <see cref="ErrorBoundaryElement"/>, which unmounts the failed subtree and shows its fallback.
/// An error with no boundary above it unmounts the whole tree and is then reported through
/// <see cref="UnhandledException"/>, or rethrown when nothing handles that event.
/// </remarks>
public sealed partial class ReactorRoot
{
    private const int MaxFlushPasses = 100;

    private static readonly List<WeakReference<ReactorRoot>> LiveRoots = [];
    private static readonly Lock LiveRootsGate = new();

    private readonly ElementHandlerRegistry _registry;
    private readonly IRenderScheduler _scheduler;
    private readonly Action<object?> _setRootNative;
    private readonly EchoGuard _echo = new();
    private readonly RootRenderOwner _owner;
    // The context values in effect for the node being rendered or gated (spec 901 §13): filled
    // from its ancestor providers just for that call, so the core's UseContext and skip gate read them.
    private readonly ContextScope _contextScope = new();
    private readonly List<Node> _dirty = [];
    // Components whose effects run after the commit, in the order they rendered: the core's queue, WinUI's too
    // (spec 901 §13.8).
    private readonly EffectQueue<QueuedEffect> _effectQueue = new();
    private readonly List<Node> _restoreQueue = [];

    // The top-most natives of the subtrees unmounted in this pass, released once their hosts have
    // been synchronized (see ReleaseRemoved).
    private List<Node>? _removed;
    // The direct views below a removed top-most native that MAUI's walk from it can't reach (their bridges retired at
    // unmount, spec 905 §2.11.1 rule 7), each with the page MAUI disconnects them with, if any (spec 907 OW7).
    private List<(Node Node, Page? Page)>? _bridged;
    // Spec 907 XH2 step 7: app-owned hosts mounted in this pass, claimed once their natives are in the native tree.
    private List<Node>? _pendingClaims;
    private Node? _root;

    // The error that escaped FailRoot (rethrown with no UnhandledException handler, or thrown by the handler) until the
    // next Render: a routing catch further out
    // lets it pass instead of routing it again from a node the failure unmounted, whose liveness guard would drop it.
    private Exception? _rethrown;
    private object? _rootNative;
    private bool _flushScheduled;

    // The theme transaction (spec 905 §2.6), held by the top root for its whole tree, child roots included.
    private int _transactionDepth;
    // PR #28 V1: held by the top root while any root of its tree reconciles. A pass's end (ReleaseRemoved: the mounts it
    // retired, its releases, its unmount hooks) asked for inside a reconciliation (a replacement in place by a restyle, a
    // nested root's unmount or failure) waits for the outer pass's end, where every waiting root's is run. Every
    // reconciliation is followed by its root's pass end (CommitCore's, or FailRoot's), so nothing waits longer.
    private int _reconciling;
    private List<ReactorRoot>? _pendingPassEnds;
    private long _appliedGeneration;
    private long _pendingGeneration;
    private ThemeSource? _themeSource;
    private readonly HashSet<Node> _themed = [];
    private readonly HashSet<Node> _pendingInputs = [];
    // Hosts registered with Android's default resolver (§2.9), in mount order, repaired by each theme pass (a list and a
    // node flag rather than a set: a registration costs a list slot, premise 6 (i)). An unmounted one is dropped by the
    // next theme pass, or in place once released hosts outnumber live ones, so a root that mounts and unmounts with no
    // theme change neither grows the list nor keeps unmounted views alive.
    private List<Node> _defaultHosts = [];
    private int _releasedDefaultHosts;

    /// <summary>For a child root, the node that created it: context lookups and errors continue there.</summary>
    internal Node? ContextParent { get; private init; }

    /// <param name="registry">The renderer's element handlers.</param>
    /// <param name="scheduler">The renderer's UI thread.</param>
    /// <param name="setRootNative">Receives the root native control (or <c>null</c>) whenever it changes.</param>
    public ReactorRoot(ElementHandlerRegistry registry, IRenderScheduler scheduler, Action<object?> setRootNative)
    {
        _registry = registry;
        _scheduler = scheduler;
        _setRootNative = setRootNative;
        _owner = new RootRenderOwner(scheduler);
        lock (LiveRootsGate)
        {
            LiveRoots.RemoveAll(static r => !r.TryGetTarget(out _));
            LiveRoots.Add(new WeakReference<ReactorRoot>(this));
        }
    }

    /// <summary>
    /// Raised on the render thread for an error no <see cref="ErrorBoundaryElement"/> caught, after
    /// the tree has been unmounted. Without a handler the error is rethrown.
    /// </summary>
    public event Action<Exception>? UnhandledException;

    /// <summary>Mounts <paramref name="element"/>, or reconciles it against what is already mounted.</summary>
    public void Render(Element? element)
    {
        EnsureAccess();
        // A child root (a cell, a slot) inside an exiting view is part of the ghost (§3.4.5 E2, V5): a rebind or a render
        // its handler asks for reconciles nothing and runs no effects; the ghost's finalization unmounts it as it is.
        if (ContextParent is { Exiting: true }) return;
        _rethrown = null;
        SubscribeToTheme();
        // A render inside AnimationScope.WithAnimation animates with the scope's curve (spec 905 §3.4.8).
        CaptureAnimationScope();
        EnterTransaction();
        BeginAnimationCommit();
        try
        {
            RenderCore(element);
        }
        finally
        {
            try
            {
                EndAnimationCommit();
            }
            finally
            {
                ExitTransaction();
            }
        }
    }

    private void RenderCore(Element? element)
    {
        var next = element ?? EmptyElement.Instance;
        try
        {
            // §3.4.6: a rebind resets ownership before any equality check of its commit.
            if (_anim is { Rebind: true } rebind) BeginRebind(rebind);
            var reconciling = TopRoot;
            reconciling._reconciling++;
            try
            {
                if (_root is not null && CanUpdateInPlace(_root.Element, next))
                {
                    if (Update(_root, next) is { } replacement) _root = replacement;
                }
                else
                {
                    var previous = _root;
                    _root = null;
                    if (previous is not null)
                    {
                        NoteRemoved(previous);
                        UnmountAndReport(previous);
                    }
                    _root = Mount(next, null);
                }
            }
            finally
            {
                reconciling._reconciling--;
            }
        }
        catch (Exception ex)
        {
            FailRoot(ex);
            return;
        }
        Commit(new HashSet<Node>(), syncRoot: true);
    }

    /// <summary>Unmounts the whole tree, running every effect cleanup.</summary>
    public void Unmount()
    {
        EnsureAccess();
        if (ContextParent is null && _themeSource is { } source)
        {
            source.Unsubscribe(this);
            _themeSource = null;
            _themed.Clear();
        }
        // Waiters this root captured settle: it unmounts before committing (spec 905 §3.4.8 B4).
        SettleCaptured();
        if (_root is null) return;
        var root = _root;
        _root = null;
        var errors = new List<Exception>();
        EnterTransaction();
        try
        {
            NoteRemoved(root);
            Unmount(root, errors);
            FinalizeAllGhosts();
            SyncRoot();
            ReleaseRemoved();
        }
        finally
        {
            ExitTransaction();
        }
        Report(errors);
    }

    internal ReactorRoot CreateChildRoot(Node owner, Action<object?> setRootNative)
    {
        var child = new ReactorRoot(_registry, _scheduler, setRootNative) { ContextParent = owner };
        // Posted, so the parent tree is not changed while the child root is still unwinding.
        child.UnhandledException += error => _scheduler.Post(() => HandleChildError(owner, error));
        return child;
    }

    /// <summary>Queues <paramref name="work"/> on this root's render thread.</summary>
    internal void Post(Action work) => _scheduler.Post(work);

    /// <summary>
    /// Reports a failure of app code a renderer called for <paramref name="owner"/> outside a render,
    /// such as a navigation lifecycle callback. Like <see cref="ReportHandlerError"/>, but when the owner
    /// has been unmounted by then (a page that was just left) the error goes to its nearest mounted
    /// ancestor; a tree that is gone entirely reports it through <see cref="UnhandledException"/>.
    /// </summary>
    internal void ReportCallbackError(Node owner, Exception error) => _scheduler.Post(() =>
    {
        var mounted = owner;
        while (mounted.Unmounted && mounted.Parent is { } parent) mounted = parent;
        // The boundary search starts above the owner itself and skips unmounted ancestors, so the
        // nearest mounted ancestor is a candidate when it is a boundary.
        if (!mounted.Unmounted) HandleChildError(owner, error, mounted);
        else if (UnhandledException is { } handler) handler(error);
        else global::System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    });

    // Posted, like child-root errors, so it never runs inside the handler code that reported it.
    /// <summary>Whether the caller is on this root's render thread.</summary>
    internal bool CheckAccess() => _scheduler.CheckAccess();

    internal void ReportHandlerError(Node node, Exception error) => _scheduler.Post(() => HandleChildError(node, error));

    internal bool Rethrown(Exception error) => _rethrown is { } rethrown && ReferenceEquals(rethrown, error);

    /// <summary>
    /// Reports a failure of cosmetic host work (spec 905 §2.9 rule 8): logged as a warning, and raised through
    /// <see cref="UnhandledException"/> when it has a handler. Never rethrown, and the tree stays mounted.
    /// </summary>
    internal void ReportCosmetic(string operation, Exception error)
    {
        Core.Diagnostics.DiagnosticLog.Warning(Core.Diagnostics.LogCategory.Reactor, operation, error.ToString());
        try
        {
            UnhandledException?.Invoke(error);
        }
        catch (Exception subscriber)
        {
            // A throwing subscriber doesn't stop the work that reported (the rest of a sweep): logged as well.
            Core.Diagnostics.DiagnosticLog.Warning(Core.Diagnostics.LogCategory.Reactor, operation, $"An UnhandledException subscriber threw: {subscriber}");
        }
    }

    /// <summary>
    /// Routes an error from <paramref name="origin"/> to the nearest boundary above it. Ignored once
    /// <paramref name="live"/> (by default the origin itself) has been unmounted.
    /// </summary>
    private void HandleChildError(Node origin, Exception error, Node? live = null)
    {
        if ((live ?? origin).Unmounted) return;
        var hosts = new HashSet<Node>();
        var syncRoot = false;
        try
        {
            var boundary = RouteToBoundary(origin, error);
            if (NearestHost(boundary) is { } host) hosts.Add(host);
            else syncRoot = true;
        }
        catch (Exception unhandled)
        {
            FailRoot(unhandled);
            return;
        }
        Commit(hosts, syncRoot);
    }

    /// <summary>Re-renders every component of every live root. Used by hot reload.</summary>
    public static void RerenderAll() => RerenderAll(null);

    /// <summary>
    /// Re-renders every component of every live root after a hot-reload edit. With <paramref name="updatedTypes"/> and the
    /// runtime's metadata updates, each root's pass first migrates the live hook state whose value is of an edited type to
    /// the type's new shape (spec 049 §6, through the core's <c>MigrateHooksForHotReload</c>; spec 907 §6).
    /// </summary>
    internal static void RerenderAll(IReadOnlySet<Type>? updatedTypes)
    {
        var roots = LiveRootsNow();
        var migrated = new HashSet<RenderContext>(ReferenceEqualityComparer.Instance);
        foreach (var root in roots) root._scheduler.Post(() => root.HotReloadPass(updatedTypes, roots, migrated));
    }

    /// <summary>
    /// Tests only (the runtime gate is closed in a test host): the passes <see cref="RerenderAll(IReadOnlySet{Type})"/>
    /// posts, with the migration the gate allows only under metadata updates. Unreachable from an app, so trimmed with it.
    /// </summary>
    internal static void RerenderAllMigratingForTests(IReadOnlySet<Type> updatedTypes)
    {
        var roots = LiveRootsNow();
        var migrated = new HashSet<RenderContext>(ReferenceEqualityComparer.Instance);
        foreach (var root in roots) root._scheduler.Post(() => root.RunHotReloadPass(() => root.MigrateBeforeRender(updatedTypes, roots, migrated)));
    }

    private static ReactorRoot[] LiveRootsNow()
    {
        lock (LiveRootsGate)
            return [.. LiveRoots.Select(static r => r.TryGetTarget(out var root) ? root : null).OfType<ReactorRoot>()];
    }

    // PR #31 M4: WinUI's gate at the call (ReactorHost.MigrateHotReloadState): MetadataUpdater.IsSupported is a feature
    // switch the trimmer folds to false under NativeAOT, so the reflection-bearing migration below is removed there.
    private void HotReloadPass(IReadOnlySet<Type>? updatedTypes, ReactorRoot[] roots, HashSet<RenderContext> migrated) =>
        RunHotReloadPass(global::System.Reflection.Metadata.MetadataUpdater.IsSupported && updatedTypes is { Count: > 0 }
            ? () => MigrateBeforeRender(updatedTypes, roots, migrated)
            : null);

    // Inside the pass, a component whose edited Render() changed its hooks starts over with fresh
    // hook state instead of failing (the core's render kernel retries it).
    private void RunHotReloadPass(Action? migrate)
    {
        MarkAllDirty();
        var was = HotReloadState.WithinUpdatePass;
        HotReloadState.WithinUpdatePass = true;
        try
        {
            // Spec 049 §6: inside the pass flag the core's migration requires, before anything renders.
            migrate?.Invoke();
            Flush();
        }
        finally
        {
            HotReloadState.WithinUpdatePass = was;
        }
    }

    /// <summary>
    /// Migrates this root's live contexts and those of every root below it (a realized cell, a XamlHost's nested tree),
    /// which this root's flush can render synchronously before their own pass runs (PR #31 M3). A context is migrated once
    /// per reload, whichever pass reaches it first.
    /// </summary>
    private void MigrateBeforeRender(IReadOnlySet<Type> updatedTypes, ReactorRoot[] roots, HashSet<RenderContext> migrated)
    {
        foreach (var root in roots)
        {
            if (root._root is not { } top || !root.IsWithin(this)) continue;
            MigrateHotReloadState(top, updatedTypes, migrated);
        }
    }

    private bool IsWithin(ReactorRoot ancestor)
    {
        for (var root = this; root is not null; root = root.ContextParent?.Root)
            if (ReferenceEquals(root, ancestor)) return true;
        return false;
    }

    private static void MigrateHotReloadState(Node node, IReadOnlySet<Type> updatedTypes, HashSet<RenderContext> migrated)
    {
        if (node.Unmounted) return;
        if (node.IsRenderable && node.HookContext is { } context && migrated.Add(context))
        {
            try
            {
                context.MigrateHooksForHotReload(updatedTypes);
            }
            catch (Exception ex)
            {
                // A migration failure must not abort the reload render (spec 049 §6): the cell keeps its old value.
                global::System.Diagnostics.Trace.WriteLine($"Reactor hot reload: state migration failed: {ex}");
            }
        }
        foreach (var child in node.Children) MigrateHotReloadState(child, updatedTypes, migrated);
    }

    // The scope is captured on the calling thread, before posting (spec 905 §3.4.8 B2).
    internal void MarkDirty(Node node) => MarkDirty(node, CaptureAnimationScope(ready: _scheduler.CheckAccess()));

    private void MarkDirty(Node node, Microsoft.UI.Reactor.Animation.ScopeCapture? capture)
    {
        if (!_scheduler.CheckAccess())
        {
            _scheduler.Post(() => MarkDirty(node, capture));
            return;
        }
        MakeReady(capture);
        // An unmounted or exiting node takes no reconciliation (§3.4.5 E2): this call's capture is released, so its waiter
        // doesn't hang and its curve doesn't reach an unrelated later commit (G6). A dirty node's commit is coming.
        if (node.Unmounted || node.Exiting)
        {
            ReleaseCapture(capture);
            return;
        }
        _renderRequests++;
        if (node.Dirty) return;

        node.Dirty = true;
        _dirty.Add(node);
        ScheduleFlush();
    }

    /// <summary>
    /// Re-applies <paramref name="node"/>'s current element to its control after the next flush, so
    /// a controlled control whose change callback did not update state returns to its declared value.
    /// </summary>
    internal void RequestRestore(Node node)
    {
        _restoreQueue.Add(node);
        ScheduleFlush();
    }

    internal void Flush()
    {
        _flushScheduled = false;
        Commit(new HashSet<Node>(), syncRoot: false);
    }

    /// <summary>
    /// Finishes a render: re-renders every dirty component (parents first, in passes until nothing is
    /// dirty), then synchronizes the native children of every host that changed, restores controlled
    /// values and runs effects. Hosts are synchronized only once the whole batch has rendered, because
    /// an intermediate state (one component shown before its sibling is hidden) may not be valid for its host.
    /// </summary>
    private void Commit(HashSet<Node> hostsToSync, bool syncRoot)
    {
        EnterTransaction();
        BeginAnimationCommit();
        try
        {
            CommitCore(hostsToSync, syncRoot);
        }
        finally
        {
            try
            {
                EndAnimationCommit();
            }
            finally
            {
                ExitTransaction();
            }
        }
    }

    private void CommitCore(HashSet<Node> hostsToSync, bool syncRoot)
    {
        try
        {
            for (var pass = 0; _dirty.Count > 0; pass++)
            {
                if (pass == MaxFlushPasses)
                {
                    foreach (var node in _dirty) node.Dirty = false;
                    _dirty.Clear();
                    throw new InvalidOperationException(
                        $"Rendering did not settle after {MaxFlushPasses} passes. A component is probably setting state on every render.");
                }

                var batch = _dirty.ToArray();
                _dirty.Clear();
                // Parents first: re-rendering a parent re-renders its dirty descendants and clears their flag.
                Array.Sort(batch, static (a, b) => a.Depth.CompareTo(b.Depth));
                var reconciling = TopRoot;
                reconciling._reconciling++;
                try
                {
                    foreach (var node in batch)
                    {
                        if (node.Unmounted || !node.Dirty || node.Exiting) continue;
                        var changed = node;
                        try
                        {
                            RenderNode(node);
                        }
                        catch (Exception ex)
                        {
                            changed = RouteToBoundary(node, ex);
                        }
                        if (NearestHost(changed) is { } host) hostsToSync.Add(host);
                        else syncRoot = true;
                    }
                }
                finally
                {
                    reconciling._reconciling--;
                }
            }

            SyncHosts(hostsToSync, ref syncRoot);
            if (syncRoot) SyncRoot();
            RestoreControlledValues();
            ClaimRetained();
            ReleaseRemoved();
            // Enters start once the natives are synchronized (spec 905 §3.4.2 S4), before effects run.
            if (_anim is { } animations) StartPendingEnters(animations);
            // A page that owns a keyboard order is recomputed after any render (spec 906 KA1, KO6).
            Maui.Handlers.TabOrder.AfterCommit(this);
        }
        catch (Exception ex)
        {
            FailRoot(ex);
            return;
        }
        RunEffects();
    }

    /// <summary>
    /// Synchronizes each host's native children. A host whose children strategy rejects the result
    /// (for example two controls in a single-child host) is treated like a render error: the nearest
    /// boundary above it shows its fallback, and that boundary's host is synchronized in turn.
    /// </summary>
    private void SyncHosts(HashSet<Node> hosts, ref bool syncRoot)
    {
        var pending = new Queue<Node>(hosts);
        while (pending.TryDequeue(out var host))
        {
            if (host.Unmounted) continue;
            try
            {
                SyncHost(host);
            }
            catch (Exception ex)
            {
                var boundary = RouteToBoundary(host, ex);
                if (NearestHost(boundary) is { } parentHost) pending.Enqueue(parentHost);
                else syncRoot = true;
            }
        }
    }

    private void ScheduleFlush()
    {
        if (_flushScheduled) return;
        _flushScheduled = true;
        _scheduler.Post(Flush);
    }

    private void MarkAllDirty()
    {
        if (_root is null) return;
        var stack = new Stack<Node>();
        stack.Push(_root);
        while (stack.TryPop(out var node))
        {
            if (node.IsRenderable) MarkDirty(node);
            foreach (var child in node.Children) stack.Push(child);
        }
    }

    private Node Mount(Element? element, Node? parent)
    {
        element ??= EmptyElement.Instance;
        var kind = KindOf(element);
        var node = new Node(element, parent, kind, this);
        switch (kind)
        {
            case NodeKind.Provider:
                var provider = (ContextProviderElement)element;
                node.Provided = new() { [provider.Context] = provider.Value };
                break;
            case NodeKind.Func or NodeKind.Memo:
                node.Context = new RenderContext();
                break;
            case NodeKind.Styles:
                node.Scope = new StyleScope(node.NearestScope?.Scope);
                node.Scope.Resolve(((StylesElement)element).Styles);
                node.Scope.Outer?.Inner.Add(node.Scope);
                break;
            case NodeKind.Host:
                node.Handler = _registry.Get(element.GetType());
                if (node.Handler.Slots is not null) Interlocked.Increment(ref s_slottedHosts);
                node.NearestScope?.Scope!.Join(node);
                break;
        }

        try
        {
            switch (node.Kind)
            {
                case NodeKind.Group:
                    ReconcileChildren(node, ((GroupElement)element).Children);
                    break;

                case NodeKind.Provider:
                    ReconcileChildren(node, (Element?[])[((ContextProviderElement)element).Child]);
                    break;

                case NodeKind.Boundary:
                    ReconcileBoundary(node);
                    break;

                case NodeKind.Styles:
                    ReconcileChildren(node, (Element?[])[((StylesElement)element).Child]);
                    break;

                case NodeKind.Component:
                {
                    var componentElement = (ComponentElement)element;
                    var component = componentElement.CreateInstance();
                    node.Component = component;
                    InstallProps(node, componentElement.Props);
                    Wire(node);
                    RenderNode(node, ComponentRenderMode.Mount);
                    break;
                }

                case NodeKind.Func:
                case NodeKind.Memo:
                    Wire(node);
                    RenderNode(node, ComponentRenderMode.Mount);
                    break;

                case NodeKind.Host:
                    // Spec 907 WG7: the slot of the nearest host this node fills. A non-visual element fills only a
                    // collection slot; a Controls-view slot mounts a direct-capable child as its Controls form.
                    var slot = SlotOf(node);
                    if (element is Maui.ObjectElement && slot.Kind != SlotKind.Collection)
                        throw new InvalidOperationException(
                            $"{element.GetType().Name} is a non-visual element ({nameof(Maui.ObjectElement)}): it can only be a child of a collection slot (such as a chart's Series), not "
                            + (slot.Name.Length > 0 ? slot.Name : NearestHost(node) is { } parentHost ? $"a child of {parentHost.Element.GetType().Name}" : "a root") + ".");
                    // The whole subtree of a Controls-view slot is Controls: a control may walk its slot view's children as
                    // Views (SfShimmer's CustomView).
                    var controlsSlot = ControlsSlotAbove(node);
                    bool? backend = node.Handler!.HasBackendChoice
                        ? node.DirectBackend = controlsSlot is null && EnvelopeDirect(node, element)
                        : null;
                    try
                    {
                        node.Native = node.Handler.Mount(node, _echo, Project(node, element), backend);
                    }
                    catch
                    {
                        // N5: a take-over that failed leaves the surviving owner's view as it was. The mount's exception
                        // stays primary; the undo's own failures (J3) are reported with this root's pass end.
                        if (Maui.Handlers.ViewApplier.MountFailed(node) is { } secondary) (_secondaryErrors ??= []).AddRange(secondary);
                        throw;
                    }
                    Maui.Handlers.ViewApplier.MountSucceeded(node);
                    if (controlsSlot is not null && node.Native is not View && element is not Maui.ObjectElement)
                        throw new InvalidOperationException(
                            $"{controlsSlot} takes Controls views, but {element.GetType().Name} has no Controls form (it rendered a {node.Native!.GetType().Name}).");
                    // OW1: an object another live node mounts moves here; it leaves its old parent before this one's sync.
                    if (MountRecords.Claim(node) is { } previous)
                    {
                        MoveFrom(previous);
                        // #30 MF2: once the pass placed it, the moved native's accessibility hides follow its new ancestors.
                        if (node.Native is IView movedView) (_movedViews ??= []).Add(movedView);
                        // V2: a handler that applies modifiers handed over in its mount (ViewApplier.Apply, before the
                        // declaration's configuration and hooks); for one that doesn't, what the previous owner applied
                        // is taken back here.
                        if (previous.ModifiersApplied && !node.ModifiersApplied && node.Native is View moved) Maui.Handlers.ViewApplier.HandOver(previous, node, moved);
                    }
                    if (node.Handler.Retaining is { } retaining && retaining.Retains(element))
                    {
                        node.AppOwned = true;
                        (_pendingClaims ??= []).Add(node);
                    }
                    AfterApplied(node);
                    if (node.Applied is TextViewElement { FontFamily: { } family } text) FontEvidence.Check(family, text.FontAttributes ?? FontAttributes.None, node.Native);
                    if (AndroidDefaults.Current is { } defaults && AndroidDefaults.KeysFor(node.Native).Count > 0)
                    {
                        defaults.Register(node);
                        node.DefaultsRegistered = true;
                        TopRoot._defaultHosts.Add(node);
                    }
                    ReconcileChildren(node, node.Handler.GetChildren(element));
                    SyncHost(node);
                    BindRef(node);
                    if (!_replacing) NoteMounted(node);
                    break;
            }
        }
        catch (Exception primary)
        {
            // Nothing else can reach this half-mounted node; release what it acquired. The
            // original error stays the one that propagates.
            var errors = new List<Exception>();
            NoteRemoved(node);
            Unmount(node, errors);
            ReportSecondary(errors, primary);
            throw;
        }
        return node;
    }

    /// <summary>Updates <paramref name="node"/> to <paramref name="next"/>; returns the node that replaced it, if any (§2.11).</summary>
    private Node? Update(Node node, Element next)
    {
        var previous = node.Element;
        // Verification V3: a child of a slotted host that moved into or out of a Controls-view slot (a keyed element, the
        // same object or not) changes its subtree's backend: mounted again, before the identity shortcut and any
        // component's skip below could keep the old one (the child diff's skip asks the same, ChildHost.CanSkipUpdate).
        if (CrossesControlsSlotEdge(node.Parent, previous, next)) return Replace(node, next);
        if (ReferenceEquals(previous, next) && !node.Dirty) return null;
        // Routing (F4): a declaration whose eligibility envelope no longer fits the mounted backend replaces the host.
        if (node.Kind == NodeKind.Host && node.Handler!.HasBackendChoice && ChooseDirect(node, next) != node.DirectBackend)
            return Replace(node, next);
        // Spec 907 SV5: another ServiceScope object for a subtree mounts it again under it, so nothing keeps an instance
        // resolved from the old scope (in state or an effect). The same object re-provided changes nothing.
        if (node.Kind == NodeKind.Provider && previous is ContextProviderElement { Context: var context } scopeBefore
            && ReferenceEquals(context, ReactorServices.Scope) && next is ContextProviderElement scopeAfter
            && ReferenceEquals(scopeAfter.Context, context) && !ReferenceEquals(scopeBefore.Value, scopeAfter.Value))
            return Replace(node, next);
        node.Element = next;

        switch (node.Kind)
        {
            case NodeKind.Group:
                ReconcileChildren(node, ((GroupElement)next).Children);
                break;

            case NodeKind.Provider:
                UpdateProvider(node, (ContextProviderElement)previous, (ContextProviderElement)next);
                break;

            case NodeKind.Boundary:
                // A parent re-render retries the child.
                node.Error = null;
                ReconcileBoundary(node);
                break;

            case NodeKind.Styles:
                // Restyle first: members the descent below updates then diff from the restyled applied element.
                // Styles equal by value (built again inside a render) restyle nothing (§2.7 rule 3).
                if (!((StylesElement)previous).Styles.Equals(((StylesElement)next).Styles))
                    Restyle(node.Scope!, ((StylesElement)next).Styles);
                ReconcileChildren(node, (Element?[])[((StylesElement)next).Child]);
                break;

            case NodeKind.Component:
            {
                // A component's own state change bypasses the gate (as on WinUI); otherwise the
                // core's gate decides, through ShouldUpdate and the context values it read.
                var rerender = node.Dirty || !Gate(node, next).Skip;
                // Installed even when skipping, so a later state-driven render, and an event
                // handler that reads Props, see the current props (issue #151).
                InstallProps(node, ((ComponentElement)next).Props);
                if (rerender) RenderNode(node, ComponentRenderMode.Update);
                break;
            }

            case NodeKind.Func:
                RenderNode(node, ComponentRenderMode.Update);
                break;

            case NodeKind.Memo:
                if (node.Dirty || !Gate(node, next).Skip)
                    RenderNode(node, ComponentRenderMode.Update);
                break;

            case NodeKind.Host:
                var previousApplied = node.Applied ?? previous;
                var (wasEnabled, wasTransparent) = (node.EffectiveEnabled, node.EffectiveTransparent);
                var nextApplied = Project(node, next);
                // Channels are decided before the handler writes and started after it (spec 905 §3.4.2 S3, S9).
                var plan = PlanChannels(node, previousApplied, nextApplied, ChangeKind.Update);
                node.Handler!.Update(node, _echo, previousApplied, nextApplied, node.Native!);
                StartPlanned(plan);
                AfterApplied(node);
                if (node.Applied is TextViewElement { FontFamily: { } family } text
                    && (previousApplied is not TextViewElement before || before.FontFamily != family || before.FontAttributes != text.FontAttributes))
                    FontEvidence.Check(family, text.FontAttributes ?? FontAttributes.None, node.Native!);
                ReconcileChildren(node, node.Handler.GetChildren(next));
                SyncHost(node);
                BindRef(node);
                // Descendants beneath skipped components weren't reached by the descent (§2.8 rule 8).
                if (node.NativeIsDirect && (wasEnabled != node.EffectiveEnabled || wasTransparent != node.EffectiveTransparent))
                    PropagateEnabling(node);
                break;
        }
        return null;
    }

    private void UpdateProvider(Node node, ContextProviderElement previous, ContextProviderElement next)
    {
        // Readers are marked dirty first, so the descent below re-renders them in place even when
        // their props did not change.
        // Always the current value: an equal but distinct one is what a reader that re-renders for
        // another reason must see. Equality only decides which readers re-render now.
        node.Provided![next.Context] = next.Value;
        var changed = !Equals(previous.Value, next.Value);
        var readers = changed && node.Subscribers is { Count: > 0 } ? node.Subscribers.ToArray() : [];
        foreach (var reader in readers)
            if (reader.Root == this && !reader.Unmounted && !reader.Exiting) reader.Dirty = true;

        ReconcileChildren(node, (Element?[])[next.Child]);

        // Readers below a component that skipped re-rendering were not reached by the descent. They
        // render in the commit that is already running, with the rest of the batch, so host
        // synchronization and error boundaries apply to them as to any other state change.
        foreach (var reader in readers)
        {
            if (reader.Unmounted || reader.Exiting) continue;
            if (reader.Root != this)
            {
                // A reader in a child root re-renders in that root's own flush.
                reader.Root.MarkDirty(reader);
                continue;
            }
            if (reader.Dirty && !_dirty.Contains(reader)) _dirty.Add(reader);
        }
    }

    private void ReconcileBoundary(Node boundary)
    {
        var element = (ErrorBoundaryElement)boundary.Element;
        if (boundary.Error is { } error)
        {
            ReconcileChildren(boundary, (Element?[])[element.Fallback(error)]);
            return;
        }

        try
        {
            ReconcileChildren(boundary, (Element?[])[element.Child]);
        }
        catch (Exception ex)
        {
            ShowFallback(boundary, ex);
        }
    }

    /// <summary>Unmounts the boundary's subtree and renders its fallback for <paramref name="error"/>.</summary>
    private void ShowFallback(Node boundary, Exception error)
    {
        boundary.Error = error;
        var failed = boundary.Children;
        boundary.Children = [];
        boundary.ChildElements = [];
        var errors = new List<Exception>();
        foreach (var child in failed)
        {
            NoteRemoved(child);
            Unmount(child, errors);
        }
        ReportSecondary(errors, error);
        // A throwing fallback propagates to the next boundary up.
        ReconcileChildren(boundary, (Element?[])[((ErrorBoundaryElement)boundary.Element).Fallback(error)]);
    }

    /// <summary>
    /// Sends an error raised under <paramref name="origin"/> to the nearest boundary above it.
    /// Returns the boundary, whose host now needs re-syncing. Rethrows when no boundary catches it.
    /// </summary>
    private Node RouteToBoundary(Node origin, Exception error)
    {
        for (var ancestor = origin.Parent; ancestor is not null; ancestor = ancestor.Parent)
        {
            // A boundary already showing its fallback cannot catch an error from that fallback.
            if (ancestor.Kind != NodeKind.Boundary || ancestor.Unmounted || ancestor.Error is not null) continue;
            try
            {
                ShowFallback(ancestor, error);
                return ancestor;
            }
            catch (Exception fallbackError)
            {
                // The fallback failed too: keep climbing with that error.
                error = fallbackError;
                origin = ancestor;
            }
        }
        global::System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        return null!;
    }

    /// <summary>
    /// Renders a component, function or memo node through the core's render kernel (spec 901 §13)
    /// and reconciles what it rendered. Its effects run after the commit, in render order (spec 901 §13.8).
    /// </summary>
    private void RenderNode(Node node, ComponentRenderMode mode = ComponentRenderMode.Update)
    {
        node.Dirty = false;
        var context = node.HookContext!;
        // Subscriptions are rebuilt from this render's UseContext calls; providers no longer read are dropped.
        var previousSubscriptions = node.Subscriptions;
        node.Subscriptions = null;
        ReactorElement? rendered;
        var pushed = PushProviders(node);
        var outer = _owner.Rendering;
        _owner.Rendering = node;
        // The core's thread-static render scope, which BeginRender sets: restored, so a render entered from
        // another one (another root, or another renderer) doesn't leave this root's scope behind.
        var outerScope = ContextScope.Current;
        try
        {
            var host = new KernelHost { Node = node, Effects = _effectQueue };
            ComponentRenderKernel.TryRender(ref host, node, node.Element, mode, node.Rerender!, _contextScope, _owner, out rendered);
        }
        catch
        {
            // Keep every subscription reachable so unmounting the failed node removes them all.
            if (previousSubscriptions is not null) (node.Subscriptions ??= []).UnionWith(previousSubscriptions);
            throw;
        }
        finally
        {
            _owner.Rendering = outer;
            ContextScope.Current = outerScope;
            if (pushed > 0) _contextScope.Pop(pushed);
        }

        Subscribe(node, context);
        if (previousSubscriptions is not null)
        {
            foreach (var provider in previousSubscriptions)
                if (node.Subscriptions is null || !node.Subscriptions.Contains(provider))
                    provider.Subscribers?.Remove(node);
        }

        if (node.Element is MemoElement memo) node.MemoDependencies = memo.Dependencies;
        node.RenderedElement = rendered;
        ReconcileChildren(node, (Element?[])[(Element?)rendered]);
    }

    /// <summary>A component whose effects wait for the commit, and the render that queued them.</summary>
    private readonly record struct QueuedEffect(Node Node, int Render) : IQueuedEffect
    {
        ComponentNode IQueuedEffect.Node => Node;
    }

    /// <summary>The core's skip gate for a component or memo node, with its context values in scope.</summary>
    private ComponentGateResult Gate(Node node, Element next)
    {
        var pushed = PushProviders(node);
        try
        {
            return ComponentGate.Evaluate(node, next, _contextScope);
        }
        finally
        {
            if (pushed > 0) _contextScope.Pop(pushed);
        }
    }

    private static void InstallProps(Node node, object? props)
    {
        if (node.Component is not IPropsReceiver receiver) return;
        // A nullable TProps can be null; the receiver casts it back.
        receiver.SetProps(props!);
        node.PreviousProps = props;
    }

    /// <summary>
    /// Pushes the values of the providers above <paramref name="node"/> onto the context scope,
    /// outermost first so the nearest wins. Returns how many entries to pop.
    /// </summary>
    private int PushProviders(Node node) => node.NearestProvider is { } provider ? PushFrom(provider) : 0;

    private int PushFrom(Node provider)
    {
        var pushed = provider.NearestProvider is { } outer ? PushFrom(outer) : 0;
        var values = provider.Provided!;
        _contextScope.Push(values);
        return pushed + values.Count;
    }

    /// <summary>Subscribes the node to the nearest provider of each context its last render read.</summary>
    private static void Subscribe(Node node, RenderContext context)
    {
        foreach (var hook in context.ContextHooks)
        {
            for (var provider = node.NearestProvider; provider is not null; provider = provider.NearestProvider)
            {
                if (!ReferenceEquals(((ContextProviderElement)provider.Element).Context, hook.Context)) continue;
                (provider.Subscribers ??= []).Add(node);
                (node.Subscriptions ??= []).Add(provider);
                break;
            }
        }
    }

    /// <summary>
    /// The MAUI policy for the core's render kernel: every failure propagates, because the engine
    /// routes it to the nearest boundary or fails the root itself; effects are queued for after the
    /// commit rather than flushed inline; and the hook count must not change between renders.
    /// </summary>
    private struct KernelHost : IComponentRenderHost
    {
        internal Node Node;
        internal EffectQueue<QueuedEffect> Effects;
        /// <summary>What <see cref="EffectQueue{TEntry}.BeginRender"/> returned for the attempt under way.</summary>
        private int _render;

        public readonly ReactorElement? Render(ReactorComponent? component, IRenderFunctionElement? function, RenderContext context)
        {
            var rendered = component is not null ? component.Render() : function!.Render(context);
            context.ValidateHookCount();
            return rendered;
        }

        // Each attempt (the hot-reload retry is a second one) is a render of its own: the effects an earlier
        // one queued don't run any more.
        public void BeginAttempt() => _render = EffectQueue<QueuedEffect>.BeginRender(Node);

        // Upstream sync 2 (issue #1918, WinUI's rule): the built-in hooks' UseRenderEffect subscriptions run
        // right after the render, so a change raised while the children render and mount isn't missed, and
        // what a render acquired is released even when the render is discarded. The component's own effects
        // are queued here, before its output is reconciled, and run after the commit in that order: a parent
        // before its children (RunEffects).
        public readonly void FlushEffects(RenderContext context)
        {
            context.FlushRenderEffects();
            Effects.TryAdd(new(Node, _render));
        }
        public readonly bool UnderBoundary => true;
        public readonly bool IsPropagating(Exception error) => false;
        public readonly void OnRethrow(Exception error) { }
        public readonly ReactorElement OnFallback(Exception error, bool inEffects) =>
            throw new InvalidOperationException("Unreachable: every MAUI component render is treated as under a boundary.");
        public readonly bool ObservesUnhandled => false;
        public readonly void OnUnhandled(Exception error) { }
        public readonly void OnHookOrderRetry(HookOrderException error) { }
        public readonly void OnHookOrderReset() { }
    }

    /// <summary>
    /// Matches new child elements to the parent's child nodes through the core's child diff
    /// (spec 901 §13.6), the one WinUI uses: keyed children by key, with the minimal moves for a
    /// reorder; unkeyed children by position. A match the identity rules accept is updated in place,
    /// keeping its state and native control; everything else is mounted or unmounted.
    /// </summary>
    private void ReconcileChildren(Node parent, IReadOnlyList<Element?> elements)
    {
        // An Element?[] is an Element[] at run time; the diff skips the nulls itself.
        var next = elements as Element[] ?? [.. elements!];
        var teardown = new TeardownErrors();
        // Spec 907 WG7: while a slotted host's children are reconciled, its new declarations decide their slots.
        var slotted = parent.Kind == NodeKind.Host && parent.Handler!.Slots is not null;
        if (slotted) (_slotFrames ??= []).Add((parent, next));
        try
        {
            ChildReconciler<Element, Node, ChildHost>.Reconcile(
                parent.ChildElements, next, parent.ChildList, new ChildHost(this, parent, teardown), NoRerender, parent);
        }
        catch (Exception primary)
        {
            // A child the diff already unmounted is unreachable now; report its teardown failures
            // here, alongside the error that is propagating.
            if (teardown.Errors is { } failures) ReportSecondary(failures, primary);
            throw;
        }
        finally
        {
            if (slotted) _slotFrames!.RemoveAt(_slotFrames.Count - 1);
        }
        parent.ChildElements = next;
        if (teardown.Errors is { } errors) Report(errors);
    }

    // Each node wires its own re-render callback; the diff's is never called.
    private static readonly Action NoRerender = static () => { };

    /// <summary>Teardown errors collected while reconciling, reported once the children are in place.</summary>
    private sealed class TeardownErrors
    {
        public List<Exception>? Errors;
        public void Add(List<Exception> errors)
        {
            if (errors.Count > 0) (Errors ??= []).AddRange(errors);
        }
    }

    /// <summary>
    /// The engine's answers to the core's child diff, with child nodes as its "native" children.
    /// The engine has no exit transitions, ambient animation, skip hints or pooled natives, so those
    /// answers are constant.
    /// </summary>
    private readonly struct ChildHost(ReactorRoot root, Node parent, TeardownErrors teardown) : IChildReconcileHost<Element, Node>
    {
        public Node? Mount(Element element, Action requestRerender) => root.Mount(element, parent);

        public Node? UpdateChildTracked(Element oldElement, Element newElement, Node control, Action requestRerender, out bool unmountedByUpdate, int childIndex)
        {
            var replacement = root.Update(control, newElement);
            unmountedByUpdate = replacement is not null;
            return replacement;
        }

        public void UnmountChild(Node control)
        {
            root.NoteRemoved(control);
            var errors = new List<Exception>();
            Unmount(control, errors);
            teardown.Add(errors);
        }

        public bool CanUpdate(Element oldElement, Element newElement) => root.CanUpdateInPlace(oldElement, newElement);

        // A child whose element is unchanged is skipped, unless it is dirty itself (ResolveDirtyChildIndices).
        // Verification V3: not when a slotted host's child moved across a Controls-view slot's edge.
        public bool CanSkipUpdate(Element oldElement, Element newElement) =>
            ReferenceEquals(oldElement, newElement) && !root.CrossesControlsSlotEdge(parent, oldElement, newElement);
        public bool ForceFullRenderActive => false;
        public bool ForceRenderThroughWrapper(Element newElement) => false;
        public bool MayHaveChangedContext => false;
        public bool ShouldDeclineSkip(Node control) => false;
        public bool ShouldDeclineSkip(Node control, Element skipped) => false;
        public bool NeedsFullWalkWhenSkipped(Element child) => false;
        public bool NeedsRefreshOnSkip(Element oldElement, Element newElement) => false;
        public void RefreshSkippedChildState(Node control, Element oldElement, Element newElement) { }
        public void CountSkipped(int count) { }
        public void CountDirtyOnlyPass() { }

        public bool TryGetChangedIndices(Element[] oldChildren, Element[] newChildren, out int[] changedIndices)
        {
            changedIndices = null!;
            return false;
        }

        // A dirty component re-renders in this pass even when its element is unchanged; its dirty
        // descendants are rendered by the batch itself.
        public DirtyChildIndices ResolveDirtyChildIndices(Node? parentControl, IChildList<Node> children)
        {
            foreach (var child in parent.Children)
                if (child.Dirty) return DirtyChildIndices.ProbeEachChild;
            return default;
        }

        public bool IsOnDirtyAncestorPath(Node control) => control.Dirty;

        // Exits (spec 905 §3.4.5): a removed node with an exit side stays in its parent's children as a ghost, which the
        // diff steps past; it is never revived, matched by key or moved.
        public bool HasExitingControls => root._ghosts.Count > 0;

        public bool HoldsExitingControlIn(IChildList<Node> children)
        {
            if (root._ghosts.Count == 0) return false;
            foreach (var child in parent.Children)
                if (child.Exiting) return true;
            return false;
        }

        public bool IsExiting(Node control) => control.Exiting;

        public void RemoveChildWithExitTransition(IChildList<Node> children, int index)
        {
            var node = children.Get(index);
            if (root.ExitCandidate(parent, node) is { } candidate)
            {
                root.BeginExit(node, candidate);
                return;
            }
            children.RemoveAt(index);
            UnmountChild(node);
        }

        public bool ReplaceChildWithExitTransition(IChildList<Node> children, int index, Node newControl)
        {
            var old = children.Get(index);
            if (root.ExitCandidate(parent, old) is { } candidate)
            {
                // E8: the replacement takes the slot, and the ghost sits right after it (WinUI's shape).
                children.Replace(index, newControl);
                children.Insert(index + 1, old);
                root.BeginExit(old, candidate);
                return true;
            }
            children.Replace(index, newControl);
            UnmountChild(old);
            return false;
        }

        public bool TryGetMountedKey(Node control, out string? key)
        {
            key = control.Element.Key;
            return true;
        }

        public void ReportDuplicateSiblingKeys(Element[] children, Node? parentControl)
        {
            var seen = new HashSet<string>();
            foreach (var child in children)
                if (child?.Key is { } key && !seen.Add(key))
                    throw new InvalidOperationException(
                        $"Two children of {parent.Element.GetType().Name} have the key '{key}'. Keys must be unique among siblings.");
        }

        public bool IsEmpty(Element element) => element is EmptyElement;
        public bool HasAmbientAnimation => false;
        public void OnInsertedUnderAmbient(Node control, Element element) { }
        public void OnMovedUnderAmbient(Node control) { }
    }

    /// <summary>What kind of node an element mounts: one of the engine's own, or a host its handler renders.</summary>
    private static NodeKind KindOf(Element element) => element switch
    {
        EmptyElement => NodeKind.Empty,
        GroupElement => NodeKind.Group,
        ContextProviderElement => NodeKind.Provider,
        ErrorBoundaryElement => NodeKind.Boundary,
        StylesElement => NodeKind.Styles,
        ComponentElement => NodeKind.Component,
        FuncElement => NodeKind.Func,
        MemoElement => NodeKind.Memo,
        _ => NodeKind.Host,
    };

    /// <summary>Whether the node mounted for <paramref name="previous"/> can update to <paramref name="next"/>.</summary>
    private bool CanUpdateInPlace(Element previous, Element next) =>
        SameIdentity(previous, next)
        && (KindOf(next) != NodeKind.Host || _registry.Get(next.GetType()).CanUpdate(previous, next));

    /// <summary>
    /// Unmounts <paramref name="node"/> and its subtree, children first. A throwing cleanup or handler
    /// does not stop the rest of the teardown; its exception is added to <paramref name="errors"/>.
    /// </summary>
    private static void Unmount(Node node, List<Exception> errors)
    {
        if (node.Unmounted) return;
        // E6: an unmount that reaches an exiting node finalizes it; its attached natives go with the ancestor's.
        FinalizeFromAncestor(node);
        node.Unmounted = true;
        node.Dirty = false;
        foreach (var child in node.Children) Unmount(child, errors);
        TeardownTweens(node);

        node.HookContext?.RunCleanupsIsolated(errors.Add);
        // A wait for the native's load goes with the node whether or not it is still enrolled (PR #29 R2).
        node.Root.TopRoot.CancelThemeAtLoad(node);
        if (node.ThemeEnrolled)
        {
            node.Root.TopRoot._themed.Remove(node);
            node.ThemeEnrolled = false;
        }
        if (node.Kind == NodeKind.Host)
        {
            if (node.Handler!.Slots is not null) Interlocked.Decrement(ref s_slottedHosts);
            node.NearestScope?.Scope!.Leave(node);
            ReleaseEnabling(node);
            if (node.DefaultsRegistered)
            {
                node.DefaultsRegistered = false;
                AndroidDefaults.Current?.Unregister(node);
                node.Root.TopRoot.ReleaseDefaultHost();
            }
        }
        else if (node.Kind == NodeKind.Styles) node.Scope!.Outer?.Inner.Remove(node.Scope);
        if (node.Subscriptions is { } subscriptions)
            foreach (var provider in subscriptions) provider.Subscribers?.Remove(node);
        ReleaseRef(node);
        if (node.Kind == NodeKind.Host && node.Native is { } native)
        {
            // Spec 907 OM1: once, when the native leaves Reactor, before its release. Decided when the pass ends, so a native
            // another node mounts in the same pass (a move, in either order) runs nothing (PR #28's review).
            // Spec 907 BH3: its behaviors are detached at the same point, after the action.
            if (!node.MovedAway && node.Applied is Maui.ViewElement { Modifiers: { } m } && (m.OnUnmount is not null || m.Behaviors is not null)
                && native is View view)
                (node.Root._unmountHooks ??= []).Add((node, view, m.OnUnmount));
            // Spec 907 §5.2: a non-visual item's unmount takes it out of its collection. Its host's own unmount (its items'
            // first) empties each collection slot once, rather than once per item, once the release completes
            // (ClearCollectionsWhenReleased): a disconnected control has no platform items to remove (MAUI's Windows map
            // crashes removing a pin from a connected map, §9).
            if (!node.MovedAway && node.Handler!.Slots is not null)
            {
                var root = node.Root;
                (root._collectionClears ??= []).Add(node);
                // Its root's pass end runs at this pass's end, whichever root's pass it is.
                if (!(root.TopRoot._pendingPassEnds ??= []).Contains(root)) root.TopRoot._pendingPassEnds.Add(root);
            }
            // The handler's unmount (a descriptor's WithUnmount) is the native's, so it doesn't run for a node another one took
            // the native from (PR #28 H3).
            if (!node.MovedAway)
            {
                try
                {
                    node.Handler!.Unmount(native);
                }
                catch (Exception ex)
                {
                    errors.Add(ex);
                }
            }
            // What this mount set up (its context's nested trees) ends with this node, whoever holds the native now.
            if (node.MountCleanup is { } cleanup)
            {
                node.MountCleanup = null;
                try
                {
                    cleanup();
                }
                catch (Exception ex)
                {
                    errors.Add(ex);
                }
            }
            if (node.AppOwned) ReleaseRetained(node, native, errors);
            MountRecords.Retire(node);
        }
    }

    /// <summary>
    /// OW3: an app-owned view leaves its native parent now, by object, before any ancestor's release can reach it (MAUI's
    /// walk would otherwise disconnect it through that ancestor); its claim ends after, so the app's policy comes back
    /// once its last claim ends (OW6). It is never released.
    /// </summary>
    private static void ReleaseRetained(Node node, object native, List<Exception> errors)
    {
        try
        {
            if (!node.MovedAway)
            {
                DetachFromNativeParent(node);
                // It leaves Reactor (another node didn't take it): what Reactor wrote and subscribed is taken back, and so are
                // the accessibility hides its former ancestors' exclusions wrote into it (#30 MF2).
                node.Handler!.Retaining!.Leave(native, node);
                if (native is IView left) Maui.Inclusion.Moved(left);
            }
        }
        catch (Exception ex)
        {
            errors.Add(ex);
        }
        if (!node.RetainClaimed) return;
        node.RetainClaimed = false;
        try
        {
            node.Handler!.Retaining!.Unclaim(native, node);
        }
        catch (Exception ex)
        {
            errors.Add(ex);
        }
    }

    /// <summary>
    /// Binds the ref the host node's element declares, after a successful mount or update (spec 904
    /// §2.4). The cell the node bound before is released first, but only if it still names this node,
    /// so a ref moved to another element in the same render keeps its new binding whatever the order.
    /// </summary>
    private static void BindRef(Node node)
    {
        var wanted = (node.Element as IRefTarget)?.RefCell;
        if (ReferenceEquals(wanted, node.BoundRef)) return;
        if (wanted is not null && !wanted.ExpectedType.IsInstanceOfType(node.Native))
            throw new InvalidOperationException(
                $"An ElementRef<{wanted.ExpectedType.Name}> is attached to a {node.Element.GetType().Name}, which renders a "
                + $"{node.Native?.GetType().Name ?? "null"}. Use a ref whose type the view is, such as ElementRef<IView>.");
        ReleaseRef(node);
        if (wanted is null) return;
        wanted.Bind(node, node.Native!);
        node.BoundRef = wanted;
    }

    /// <summary>Releases the cell the node bound. Reads the node, never its element, which an update may already have replaced.</summary>
    private static void ReleaseRef(Node node)
    {
        if (node.BoundRef is not { } cell) return;
        cell.Release(node);
        node.BoundRef = null;
    }

    /// <summary>Records the top-most natives of a subtree about to be unmounted, to release them after the pass.</summary>
    private void NoteRemoved(Node node)
    {
        if (_registry.ReleaseNative is null || node.Unmounted) return;
        var removed = _removed ??= [];
        var first = removed.Count;
        CollectRemovedHosts(node, removed);
        for (var i = first; i < removed.Count; i++)
            foreach (var child in removed[i].Children) CollectBridged(child, removed[i].Native, removed[i].Native as Page, ref _bridged);
    }

    /// <summary>
    /// Spec 907 OW7: a direct view in a Controls view is represented in MAUI's walk by its bridge, which retires when the
    /// view unmounts, so a walk from the removed top-most native (Reactor's release, or MAUI's disconnect of a page it
    /// pops) never reaches it or what it hosts. Such direct views are released with their top-most native: at once, or
    /// when MAUI disconnects the page they were on.
    /// </summary>
    private static void CollectBridged(Node node, object? parentNative, Page? page, ref List<(Node, Page?)>? bridged)
    {
        if (node.Kind == NodeKind.Host)
        {
            if (node.Detached || node.MovedAway || node.Native is not { } native) return;
            // Every crossing, not just the first: a deeper one's bridge has retired too (H1 of PR #28's review).
            if (native is Maui.Direct.DirectView && parentNative is not Maui.Direct.DirectView) (bridged ??= []).Add((node, page));
            if (native is Page nested) page = nested;
            parentNative = native;
        }
        foreach (var child in node.Children) CollectBridged(child, parentNative, page, ref bridged);
    }

    /// <summary>The top-most host nodes of a subtree that place a native (<see cref="CollectNatives"/>'s, as nodes).</summary>
    private static void CollectRemovedHosts(Node node, List<Node> hosts)
    {
        if (node.Kind == NodeKind.Host)
        {
            if (!node.Detached && !node.MovedAway) hosts.Add(node);
            return;
        }
        foreach (var child in node.Children) CollectRemovedHosts(child, hosts);
    }

    /// <summary>
    /// Hands each native removed in this pass to the renderer's release hook, once its host has been synchronized, so the
    /// native is no longer in the native tree. A native another node mounted in the meantime (a move, spec 907 OW1) or
    /// that the app owns is not released (OW2). A failing release is reported like a teardown error and doesn't stop the
    /// others.
    /// </summary>
    /// <summary>The mounts that ended in this root's current pass (<see cref="MountRecords.Retire"/>), forgotten at its end.</summary>
    internal List<Node>? RetiredThisPass;

    private List<(Node Node, View View, Action<View>? Action)>? _unmountHooks;

    /// <summary>
    /// Runs the <c>.OnUnmount</c> actions of the natives that left Reactor in this pass (no live node mounts them now), then
    /// detaches the behaviors Reactor attached to them (spec 907 BH3), before their release.
    /// </summary>
    private void RunUnmountHooks(ref List<Exception>? errors)
    {
        if (_unmountHooks is not { } hooks) return;
        _unmountHooks = null;
        foreach (var (node, view, action) in hooks)
        {
            if (MountRecords.Owner(view) is { } owner && !ReferenceEquals(owner, node)) continue;
            if (action is not null)
            {
                try
                {
                    action(view);
                }
                catch (Exception ex)
                {
                    (errors ??= []).Add(ex);
                }
            }
            try
            {
                Maui.Handlers.ReactorBehaviors.DetachAll(view);
            }
            catch (Exception ex)
            {
                (errors ??= []).Add(ex);
            }
        }
    }

    private void ReleaseRemoved() => ReleaseRemoved(null);

    /// <param name="ownErrors">
    /// FailRoot's teardown list: this root's pass-end failures (a failed takeover's undo, J3; a hook or release of the
    /// teardown) join the error being reported instead of going out before it (PR #28 L-3's fix).
    /// </param>
    private void ReleaseRemoved(List<Exception>? ownErrors)
    {
        var top = TopRoot;
        if (top._reconciling > 0)
        {
            // Mid-reconciliation (V1): this root's pass end waits for the outer one's.
            if (!(top._pendingPassEnds ??= []).Contains(this)) top._pendingPassEnds.Add(this);
            return;
        }
        // PR #28 V5: a failing hook or release (and a handler that rethrows it) stops nothing: every root's pass end
        // finishes, and the failures are reported after, each through the root it happened in (N4: a child root's
        // failure goes to its own handler, which routes it to the error boundary above its owner).
        List<(ReactorRoot Root, List<Exception> Errors)>? failed = null;
        List<Exception>? own = null;
        EndPassNow(ref own);
        if (own is not null)
        {
            if (ownErrors is not null) ownErrors.AddRange(own);
            else (failed ??= []).Add((this, own));
        }
        // The roots whose pass end was asked for during the reconciliation that just ended.
        while (top._pendingPassEnds is { Count: > 0 } pending)
        {
            top._pendingPassEnds = null;
            foreach (var root in pending)
            {
                List<Exception>? theirs = null;
                root.EndPassNow(ref theirs);
                if (theirs is null) continue;
                if (ownErrors is not null && ReferenceEquals(root, this)) ownErrors.AddRange(theirs);
                else (failed ??= []).Add((root, theirs));
            }
        }
        if (failed is not null) ReportPassEndErrors(failed);
    }

    /// <summary>
    /// Reports each root's pass-end failures through that root, once every pass end finished. A handler that throws (one
    /// that rethrows) doesn't keep the other roots' reports from going out; the first such exception is thrown after.
    /// </summary>
    private static void ReportPassEndErrors(List<(ReactorRoot Root, List<Exception> Errors)> failed)
    {
        global::System.Runtime.ExceptionServices.ExceptionDispatchInfo? thrown = null;
        foreach (var (root, errors) in failed)
        {
            try
            {
                root.ReportPassEndErrors(errors);
            }
            catch (Exception ex)
            {
                thrown ??= global::System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex);
            }
        }
        thrown?.Throw();
    }

    // Failures that happened beside a primary error this pass already reported (J3: a failed takeover's undo).
    private List<Exception>? _secondaryErrors;

    // Natives another node took this pass (#30 MF2), reconciled with their new ancestors' exclusions at the pass end.
    private List<IView>? _movedViews;

    private void EndPassNow(ref List<Exception>? errors)
    {
        if (_movedViews is { } moved)
        {
            _movedViews = null;
            foreach (var view in moved)
            {
                try
                {
                    Maui.Inclusion.Moved(view);
                }
                catch (Exception ex)
                {
                    (errors ??= []).Add(ex);
                }
            }
        }
        if (_secondaryErrors is { } secondary)
        {
            _secondaryErrors = null;
            (errors ??= []).AddRange(secondary);
        }
        RunUnmountHooks(ref errors);
        if (RetiredThisPass is { } retired)
        {
            RetiredThisPass = null;
            MountRecords.EndPass(retired);
        }
        if (_bridged is { } bridged && _registry.ReleaseNative is { } releaseBridged)
        {
            _bridged = null;
            ReleaseBridged(bridged, releaseBridged, ref errors);
        }
        if (_removed is { Count: > 0 } removed && _registry.ReleaseNative is { } release)
        {
            _removed = null;
            foreach (var node in removed)
            {
                // A host whose mount threw has no native.
                if (node.Native is not { } native) continue;
                if (!MountRecords.MayRelease(native, node)) continue;
                try
                {
                    release(native);
                }
                catch (Exception ex)
                {
                    (errors ??= []).Add(ex);
                }
            }
        }
        if (_collectionClears is { } clears)
        {
            _collectionClears = null;
            foreach (var host in clears)
            {
                try
                {
                    ClearCollectionsWhenReleased(host);
                }
                catch (Exception ex)
                {
                    (errors ??= []).Add(ex);
                }
            }
        }
    }

    // Unmounted slotted hosts whose collection slots empty once their release completes (spec 907 §5.2).
    private List<Node>? _collectionClears;

    /// <summary>A pass end's failures (hooks, releases), once it finished: to <see cref="UnhandledException"/>, or traced.</summary>
    private void ReportPassEndErrors(List<Exception> errors)
    {
        if (UnhandledException is { } handler)
        {
            handler(errors.Count == 1 ? errors[0] : new AggregateException("Several unmount hooks or releases failed.", errors));
            return;
        }
        foreach (var error in errors) global::System.Diagnostics.Trace.TraceError($"Reactor: an unmount hook or a release failed: {error}");
    }

    // Apart from ReleaseRemoved, which runs every pass: the page callback's closure captures this method's parameters, and
    // a closure over parameters (or over a pattern variable of the method's outer scope) is allocated on entry to the
    // method that declares them, 32 bytes on every render (found by the focused UpdateOne bench after PR #28's review).
    private void ReleaseBridged(List<(Node Node, Page? Page)> bridged, Action<object> release, ref List<Exception>? errors)
    {
        foreach (var (node, page) in bridged)
        {
            if (node.Native is not { } native || !MountRecords.MayRelease(native, node)) continue;
            // A page MAUI already disconnected (no handler) releases now, collected with this pass end's failures (N3):
            // AtPageDisconnect would run the release at once, reporting a failure in the middle of the pass end.
            if (page is null || page.Handler is null)
            {
                try
                {
                    release(native);
                }
                catch (Exception ex)
                {
                    (errors ??= []).Add(ex);
                }
            }
            // Asked again when the page goes: a node may have mounted the view since (PR #28's review).
            else Maui.Handlers.RemovedViews.AtPageDisconnect(page, () =>
            {
                if (MountRecords.MayRelease(native, node)) ReleaseOne(release, native);
            });
        }
    }

    private void ReleaseOne(Action<object> release, object native)
    {
        try
        {
            release(native);
        }
        catch (Exception ex)
        {
            if (UnhandledException is { } handler) handler(ex);
            else global::System.Diagnostics.Trace.TraceError($"Reactor: releasing a removed control failed: {ex}");
        }
    }

    private void UnmountAndReport(Node node)
    {
        var errors = new List<Exception>();
        Unmount(node, errors);
        Report(errors);
    }

    /// <summary>Reports teardown errors. Teardown always completes before this throws.</summary>
    private void Report(List<Exception> errors)
    {
        if (errors.Count == 0) return;
        var error = errors.Count == 1 ? errors[0] : new AggregateException("Several effect cleanups or handlers failed while unmounting.", errors);
        if (UnhandledException is { } handler) handler(error);
        else global::System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    /// <summary>
    /// Reports teardown errors raised while already handling <paramref name="primary"/>. They go to
    /// <see cref="UnhandledException"/> when it has a handler, and are traced otherwise, because
    /// rethrowing them would replace the error that is actually being handled.
    /// </summary>
    private void ReportSecondary(List<Exception> errors, Exception primary)
    {
        foreach (var error in errors)
        {
            if (UnhandledException is { } handler) handler(error);
            else global::System.Diagnostics.Trace.TraceError($"Reactor: cleanup failed while handling '{primary.Message}': {error}");
        }
    }

    /// <summary>
    /// Reports a failure of the host's own work outside a render (such as a deferred window-page swap)
    /// like an error that escaped every boundary: the tree is unmounted, then the error is reported.
    /// </summary>
    internal void ReportHostError(Exception error) => FailRoot(error);

    /// <summary>
    /// Reports an error that is not a render failure and leaves the tree as it is: to
    /// <see cref="UnhandledException"/>, or rethrown without a handler.
    /// </summary>
    internal void ReportUnhandled(Exception error)
    {
        if (UnhandledException is { } handler) handler(error);
        else global::System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    /// <summary>The root native control this tree last handed to its host (a window's page, for example).</summary>
    internal object? RootNative => _rootNative;

    /// <summary>The <c>ReactorPage</c> that hosts this tree, if one does: the page of its top-level components.</summary>
    internal Microsoft.Maui.Controls.Page? HostPage { get; set; }

    /// <summary>The root this tree belongs to: a child root's (a list cell's) is its owner's.</summary>
    internal ReactorRoot TopRoot => ContextParent is { } owner ? owner.Root.TopRoot : this;

    /// <summary>An error escaped every boundary: unmount the whole tree, then report it.</summary>
    private void FailRoot(Exception error)
    {
        // Already escaped this root (rethrown, or thrown by its handler): let it go on, not fail the root again.
        if (Rethrown(error)) global::System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        _dirty.Clear();
        _effectQueue.Clear();
        _restoreQueue.Clear();
        var teardownErrors = new List<Exception>();
        if (_root is { } root)
        {
            _root = null;
            NoteRemoved(root);
            Unmount(root, teardownErrors);
        }
        try
        {
            SyncRoot();
        }
        catch (Exception syncError)
        {
            teardownErrors.Add(syncError);
        }
        // The primary error is reported first: this pass end's own failures join it (behind it) rather than precede it.
        ReleaseRemoved(teardownErrors);

        var reported = teardownErrors.Count == 0 ? error : new AggregateException(error.Message, [error, .. teardownErrors]);
        if (UnhandledException is { } handler)
        {
            try
            {
                handler(reported);
            }
            catch (Exception escaped)
            {
                _rethrown = escaped;
                throw;
            }
        }
        else
        {
            _rethrown = reported;
            global::System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(reported).Throw();
        }
    }

    private void Wire(Node node)
    {
        node.Rerender = () => MarkDirty(node);
        node.HookContext!.RenderThreadEnqueue = EnqueueHookWork;
    }

    /// <summary>How many times a host's natives were synchronized; for tests (spec 905 §3.4.5 E4's one sync per parent).</summary>
    internal int HostSyncs { get; private set; }

    private void SyncHost(Node host)
    {
        HostSyncs++;
        if (host.Handler!.IsSlotted)
        {
            // One group per declared child, nulls and empties included: the diff mounts no node for
            // them, but a slotted strategy finds its slots by position (a stack's pages, then its modals).
            var declared = host.ChildElements;
            var slots = new List<IReadOnlyList<object>>(declared.Length);
            var next = 0;
            foreach (var element in declared)
            {
                var slot = new List<object>();
                if (element is not null and not EmptyElement) CollectNatives(host.Children[next++], slot);
                slots.Add(slot);
            }
            host.Handler.SyncSlots(host.Element, host.Native!, slots);
            host.Synced = new SyncedSlots(host.Element, slots);
            return;
        }

        // OW1 keeps what each host was last given (Synced). A fresh list per sync, kept until the next one, outlived a
        // collection and was promoted on every update of every host (+7% on a 1,000-row UpdateOne, found after PR #28's
        // review). The natives are gathered into a scratch list instead, and the kept list is handed out again while
        // they are the same objects in the same order: a list once handed to a strategy is never changed.
        var scratch = t_syncScratch ??= [];
        scratch.Clear();
        foreach (var child in host.Children) CollectNatives(child, scratch);
        var last = host.Synced as List<object>;
        IReadOnlyList<object> natives = last is not null && SameNatives(last, scratch) ? last
            : scratch.Count == 0 ? (object[])[] : new List<object>(scratch);
        scratch.Clear();
        host.Handler!.SyncChildren(host.Native!, natives);
        host.Synced = natives.Count == 0 ? null : natives;
    }

    [ThreadStatic] private static List<object>? t_syncScratch;

    private static bool SameNatives(List<object> a, List<object> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++) if (!ReferenceEquals(a[i], b[i])) return false;
        return true;
    }

    /// <summary>A slotted host's last synchronization: the element it was given with its slot groups (spec 907 OW1).</summary>
    private sealed record SyncedSlots(Element Element, List<IReadOnlyList<object>> Slots);

    /// <summary>
    /// Empties the collection slots of an unmounted host of the items Reactor put there (spec 907 §5.2), once its release
    /// completes (review H3): now if its native has no handler, else when MAUI disconnects it, which a loaded view's
    /// release defers to its <c>Unloaded</c> and a page's to its pop (<see cref="Maui.Handlers.RemovedViews"/>). A native
    /// another node mounts again by then (a same-native remount, a move) keeps its collections (review H4); single slots
    /// are left as they are. A native never disconnected (<c>HandlerDisconnectPolicy.Manual</c>, an app that keeps it)
    /// keeps its items.
    /// </summary>
    private static void ClearCollectionsWhenReleased(Node host)
    {
        if (host.Native is not { } native || host.Handler!.Slots is not { } layout || !MountRecords.MayRelease(native, host)) return;
        if (native is Microsoft.Maui.Controls.Element { Handler: not null } connected)
        {
            void OnHandlerChanged(object? sender, EventArgs e)
            {
                if (connected.Handler is not null) return;
                PendingCollectionClears.Cancel(native);
                // Not redundant with the claim's cancel (verification X2): a HandlerChanged subscriber ahead of this one can
                // mount the native again inside this dispatch, and the unsubscribe doesn't reach the in-flight multicast.
                if (!MountRecords.MayRelease(native, host)) return;
                try
                {
                    layout.ClearCollections(native);
                }
                catch (Exception ex)
                {
                    global::System.Diagnostics.Trace.TraceError($"Reactor: emptying a removed control's collections failed: {ex}");
                }
            }
            connected.HandlerChanged += OnHandlerChanged;
            // Verification V6: a mount that claims the native again ends the wait (MountRecords.Claim), so the
            // subscription doesn't keep this host and its root alive while the native lives on.
            PendingCollectionClears.Wait(native, () => connected.HandlerChanged -= OnHandlerChanged);
            return;
        }
        layout.ClearCollections(native);
    }

    /// <summary>
    /// OW1: <paramref name="previous"/>'s native is being mounted by another node. The previous node stops placing it, and
    /// the native leaves the native parent it is in now, whichever parent or root the pass synchronizes first: otherwise a
    /// new parent synchronized first adds a child that still has a parent (Android throws) and the old parent's later
    /// synchronization takes it from under the new one (iOS). Its release, if one was requested, no longer reaches it (OW2).
    /// </summary>
    private static void MoveFrom(Node previous)
    {
        previous.MovedAway = true;
        // Its look is no longer its to patch (#30 MF1): no theme pass, and no wait for the native's load (WTh1), writes the
        // previous owner's projection into the view another node mounts now.
        SetThemeEnrolled(previous, false);
        previous.Root.TopRoot.CancelThemeAtLoad(previous);
        DetachFromNativeParent(previous);
        // OW5: a view moved out of an exit stops animating there, and that exit ends at once: its cleanups run, and its
        // ledger no longer releases the view (another node owns it).
        if (previous.Exiting) previous.Root.EndExitOf(previous);
    }

    /// <summary>XH2 step 7: each app-owned host mounted in this pass takes its claim, now that its native has a parent.</summary>
    private void ClaimRetained()
    {
        if (_pendingClaims is not { } pending) return;
        _pendingClaims = null;
        foreach (var node in pending)
        {
            if (node.Unmounted || node.MovedAway || node.RetainClaimed) continue;
            node.Handler!.Retaining!.Claim(node.Native!, node);
            node.RetainClaimed = true;
        }
    }

    /// <summary>
    /// Takes <paramref name="node"/>'s native out of the native parent that holds it, by object: its nearest host's last
    /// synchronization without it (that host may be live, unmounting or already unmounted, and its native still holds
    /// the object until then), or its root's content.
    /// </summary>
    private static void DetachFromNativeParent(Node node)
    {
        var native = node.Native!;
        if (NearestHost(node) is not { } host)
        {
            node.Root.DetachRootNative(native);
            return;
        }
        switch (host.Synced)
        {
            case List<object> natives:
            {
                var index = IndexOf(natives, native);
                if (index < 0) return;
                var without = new List<object>(natives);
                without.RemoveAt(index);
                host.Handler!.SyncChildren(host.Native!, without);
                host.Synced = without.Count == 0 ? null : without;
                break;
            }
            case SyncedSlots synced:
            {
                var found = false;
                var slots = new List<IReadOnlyList<object>>(synced.Slots.Count);
                foreach (var slot in synced.Slots)
                {
                    var index = IndexOf(slot, native);
                    if (index < 0)
                    {
                        slots.Add(slot);
                        continue;
                    }
                    found = true;
                    var without = new List<object>(slot);
                    without.RemoveAt(index);
                    slots.Add(without);
                }
                if (!found) return;
                host.Handler!.SyncSlots(synced.Element, host.Native!, slots);
                host.Synced = synced with { Slots = slots };
                break;
            }
        }

        static int IndexOf(IReadOnlyList<object> list, object item)
        {
            for (var i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], item)) return i;
            return -1;
        }
    }

    private void DetachRootNative(object native)
    {
        if (!ReferenceEquals(_rootNative, native)) return;
        _rootNative = null;
        _setRootNative(null);
    }

    private static Node? NearestHost(Node node)
    {
        var ancestor = node.Parent;
        while (ancestor is not null && ancestor.Kind != NodeKind.Host) ancestor = ancestor.Parent;
        return ancestor;
    }

    private void SyncRoot()
    {
        var natives = new List<object>();
        if (_root is not null) CollectNatives(_root, natives);
        if (natives.Count > 1)
            throw new InvalidOperationException(
                $"The root rendered {natives.Count} controls, but a root hosts one. Wrap them in a stack.");

        var native = natives.Count == 0 ? null : natives[0];
        if (ReferenceEquals(native, _rootNative)) return;
        _rootNative = native;
        _setRootNative(native);
    }

    private static void CollectNatives(Node node, List<object> natives)
    {
        if (node.Kind == NodeKind.Host)
        {
            // A ghost's detached native left the native tree; its ledger releases it (spec 905 §3.4.5 E12). A native
            // another node mounts now is that node's to place (spec 907 OW1).
            if (!node.Detached && !node.MovedAway) natives.Add(node.Native!);
            return;
        }
        foreach (var child in node.Children) CollectNatives(child, natives);
    }

    private void RestoreControlledValues()
    {
        if (_restoreQueue.Count == 0) return;
        var nodes = _restoreQueue.ToArray();
        _restoreQueue.Clear();
        var hosts = new HashSet<Node>();
        var syncRoot = false;
        foreach (var node in nodes)
        {
            if (node.Unmounted) continue;
            try
            {
                // Updating with the same element on both sides re-asserts only values the control drifted from.
                var applied = node.Applied ?? node.Element;
                node.Handler!.Update(node, _echo, applied, applied, node.Native!);
            }
            catch (Exception ex)
            {
                var boundary = RouteToBoundary(node, ex);
                if (NearestHost(boundary) is { } host) hosts.Add(host);
                else syncRoot = true;
            }
        }
        SyncHosts(hosts, ref syncRoot);
        if (syncRoot) SyncRoot();
    }

    private void RunEffects()
    {
        for (var pass = 0; _effectQueue.Count > 0; pass++)
        {
            if (pass == MaxFlushPasses)
            {
                FailRoot(new InvalidOperationException(
                    $"Effects did not settle after {MaxFlushPasses} passes. An effect or error fallback is probably re-triggering itself."));
                return;
            }

            // In the order the components rendered, a parent before its children, as on WinUI (spec 901
            // §13.8). A component that rendered again since it was queued runs at its latest render's place.
            var batch = new QueuedEffect[_effectQueue.Count];
            var count = 0;
            for (var i = 0; i < _effectQueue.Count; i++)
                if (_effectQueue.IsCurrent(i)) batch[count++] = _effectQueue[i];
            _effectQueue.Clear();
            // Every effect of the batch runs before any failure is delivered, as on WinUI (Reconciler.Effects.cs,
            // spec 901 §13.7): a parent's effect that throws doesn't keep its descendants' effects from running.
            // Delivering it then shows the boundary's fallback, which unmounts them and runs their cleanups.
            List<(QueuedEffect Effect, Exception Error)>? failures = null;
            foreach (var effect in batch.AsSpan(0, count))
            {
                var node = effect.Node;
                // Rendered again since it was queued (an earlier effect rendered the root synchronously): its
                // effects belong to that render, which queued it again.
                if (node.Unmounted || node.Renders != effect.Render) continue;
                try
                {
                    node.HookContext!.FlushEffects();
                }
                catch (Exception ex)
                {
                    (failures ??= []).Add((effect, ex));
                }
            }
            if (failures is null) continue;
            foreach (var ((node, render), error) in failures)
            {
                // A failure below a boundary an earlier one already replaced is gone with its subtree; one whose
                // component has rendered again since (a later effect rendered the root) is superseded by that
                // render, as on WinUI: neither is shown.
                if (node.Unmounted || node.Renders != render) continue;
                try
                {
                    var boundary = RouteToBoundary(node, error);
                    var hosts = new HashSet<Node>();
                    var syncRoot = false;
                    if (NearestHost(boundary) is { } host) hosts.Add(host);
                    else syncRoot = true;
                    SyncHosts(hosts, ref syncRoot);
                    if (syncRoot) SyncRoot();
                    ReleaseRemoved();
                }
                catch (Exception unhandled)
                {
                    FailRoot(unhandled);
                    return;
                }
            }
        }
    }

    private static bool SameIdentity(Element a, Element b) =>
        a.GetType() == b.GetType()
        && a.Key == b.Key
        && (a is not ComponentElement ca || ca.ComponentType == ((ComponentElement)b).ComponentType)
        && (a is not ContextProviderElement pa || ReferenceEquals(pa.Context, ((ContextProviderElement)b).Context));

    // ── Theme (spec 905 §2.5, §2.6) ─────────────────────────────────────────

    private void SubscribeToTheme()
    {
        if (ContextParent is not null || _themeSource is not null) return;
        AndroidDefaults.EnsureStarted();
        Inclusion.EnsureInstalled();
        FlowRepair.EnsureInstalled();
        var source = ThemeSource.Current;
        source.EnsureApplication();
        source.Subscribe(this);
        _themeSource = source;
        _appliedGeneration = _pendingGeneration = source.Read().Generation;
    }

    /// <summary>
    /// The window this root's tree is shown in, for the divergence diagnostic (§2.5 rule 5); set by the hosts.
    /// Without one no check is scheduled.
    /// </summary>
    internal IThemeProbe? ThemeProbe { get; set; }

    /// <summary>The root node; for tests.</summary>
    internal Node? RootNodeForTests => _root;

    // The source this tree subscribed to; the app's current one before the first render.
    private ThemeSource Theme => TopRoot._themeSource ?? ThemeSource.Current;

    // The benchmark's test switch (spec 905 §2.14 premise 6): extra work and allocation in every projection, so the
    // performance gate's power can be shown. Set only by the benchmark, through InternalsVisibleTo, before it renders;
    // zero in every app, and nothing an app's configuration or environment reaches.
    private static long s_injectedTicks;
    private static int s_injectedBytes;
    private static bool s_injected;

    private const long MaxInjectedNanoseconds = 1_000_000;
    private const int MaxInjectedBytes = 64 * 1024;

    /// <summary>Sets the benchmark's injected projection cost, clamped to 1 ms and 64 KiB per projection.</summary>
    internal static void InjectProjectionCost(long nanoseconds, int bytes)
    {
        nanoseconds = Math.Clamp(nanoseconds, 0, MaxInjectedNanoseconds);
        s_injectedTicks = checked(nanoseconds * global::System.Diagnostics.Stopwatch.Frequency / 1_000_000_000);
        s_injectedBytes = Math.Clamp(bytes, 0, MaxInjectedBytes);
        s_injected = s_injectedTicks != 0 || s_injectedBytes != 0;
    }

    /// <summary>The injected cost in stopwatch ticks and bytes; for tests.</summary>
    internal static (long Ticks, int Bytes) InjectedProjectionForTests => (s_injectedTicks, s_injectedBytes);

    private static void SpinInjected()
    {
        if (s_injectedBytes > 0) GC.KeepAlive(new byte[s_injectedBytes]);
        var until = global::System.Diagnostics.Stopwatch.GetTimestamp() + s_injectedTicks;
        while (global::System.Diagnostics.Stopwatch.GetTimestamp() < until) { }
    }

    // A projection's values before any copy (spec 905 §2.14 premise 6 (ii)); one list per thread, reused.
    [ThreadStatic] private static List<(LookProperty Property, object? Value)>? t_assignments;

    private static List<(LookProperty Property, object? Value)> Assignments => t_assignments ??= [];

    private static readonly object BoxedTrue = true;
    private static readonly object BoxedFalse = false;

    /// <summary>
    /// The projection of a host nothing styles or themes (premise 6 (i)): the declaration itself, with only the own and,
    /// for a direct view, effective enabling recorded. False when a direct view's effective values differ from its own,
    /// which the full projection writes in.
    /// </summary>
    private static bool ProjectUnstyled(Node node, Element declared, bool direct)
    {
        var modifiers = (declared as ViewElement)?.Modifiers;
        bool? ownEnabled = modifiers?.IsEnabled;
        var own = ownEnabled ?? true;
        var ownTransparent = modifiers?.InputTransparent ?? false;
        bool effectiveEnabled = node.EffectiveEnabled, effectiveTransparent = node.EffectiveTransparent;
        if (direct)
        {
            var (inputEnabled, inputTransparent) = SegmentInput(node);
            effectiveEnabled = own && inputEnabled;
            effectiveTransparent = ownTransparent || inputTransparent;
            if (effectiveEnabled != own || effectiveTransparent != ownTransparent) return false;
        }
        node.OwnEnabledDeclared = ownEnabled;
        node.OwnEnabled = own;
        node.OwnTransparent = ownTransparent;
        node.EffectiveEnabled = effectiveEnabled;
        node.EffectiveTransparent = effectiveTransparent;
        // No variant can apply without an entry; a restyle that adds one projects in full. A host that never projected in
        // full keeps no look state: its projection source stays unset, so a later full projection copies afresh.
        node.ProjectedDisabled = false;
        node.Applied = declared;
        if (node.HasLook) node.ProjectedFrom = declared;
        node.ProjectedEntry = null;
        SetThemeEnrolled(node, false);
        return true;
    }

    /// <summary>Puts <paramref name="node"/> in its top root's theme set, or takes it out (§2.5 rule 7).</summary>
    private static void SetThemeEnrolled(Node node, bool themed)
    {
        if (themed == node.ThemeEnrolled) return;
        if (themed) node.Root.TopRoot._themed.Add(node);
        else
        {
            node.Root.TopRoot._themed.Remove(node);
            // No longer themed: a patch waiting for the native's load has nothing to apply (PR #29 R2).
            node.Root.TopRoot.CancelThemeAtLoad(node);
        }
        node.ThemeEnrolled = themed;
    }

    // A host's own enabling and transparency (§2.8 rules 1, 5, 6; §2.11.2 rule 3): the declaration's, overridden by what
    // the projection assigns, in order (a Disabled variant's transparency last).
    private static void SetOwn(Node node, Element declared, List<(LookProperty Property, object? Value)> assignments)
    {
        var modifiers = (declared as ViewElement)?.Modifiers;
        bool? ownEnabled = modifiers?.IsEnabled;
        bool? ownTransparent = modifiers?.InputTransparent;
        foreach (var (property, value) in assignments)
        {
            if (ReferenceEquals(property, LookProperties.View.IsEnabled)) ownEnabled = (bool?)value;
            else if (ReferenceEquals(property, LookProperties.View.InputTransparent)) ownTransparent = (bool?)value;
        }
        node.OwnEnabledDeclared = ownEnabled;
        node.OwnEnabled = ownEnabled ?? true;
        node.OwnTransparent = ownTransparent ?? false;
    }

    /// <summary>
    /// The applied element for a host's declaration, read with the theme snapshot taken once; enrols the node in the
    /// top root's theme set while a binding applies. The declaration itself when nothing is projected.
    /// <paramref name="knownDisabled"/>: a Controls host's disabled state read from MAUI after its writes (§2.8 rule 6),
    /// instead of the estimate.
    /// </summary>
    private Element Project(Node node, Element declared, bool? knownDisabled = null)
    {
        if (s_injected) SpinInjected();
        var entry = node.NearestScope?.Scope!.For(declared.GetType());
        var direct = declared is ViewElement && (node.NativeIsDirect || (node.Native is null && node.Handler!.HasBackendChoice && node.DirectBackend));
        if (entry is null && declared.ThemeBindings is null && ProjectUnstyled(node, declared, direct)) return declared;
        var builder = LookBuilder.Shared;
        var primed = ReferenceEquals(builder.PrimedFor, node) && ReferenceEquals(builder.Declared, declared);
        builder.PrimedFor = null;
        var themedInputs = declared.ThemeBindings is { Count: > 0 } || entry?.Themed == true;
        var snapshot = themedInputs ? Theme.Read() : null;
        var dark = snapshot?.Theme == AppTheme.Dark;
        if (snapshot is not null) node.ThemeGeneration = snapshot.Generation;

        // Nothing that decides the applied element changed: reuse it, with no copy (the declaration, its style entry and,
        // when anything is themed, the theme; then the enabling inputs, checked below).
        var reusable = !primed && node.Applied is not null && ReferenceEquals(node.ProjectedFrom, declared)
            && ReferenceEquals(node.ProjectedEntry, entry) && (!themedInputs || node.ProjectedDark == dark);

        var assignments = Assignments;
        var themed = false;
        // Own and effective enabling (§2.8 rules 1, 5, 6) and transparency (§2.11.2 rule 3). A Disabled variant can't set
        // IsEnabled, so the own value that decides the state is the normal projection's.
        if (!reusable)
        {
            themed = Look.Collect(declared, entry, false, snapshot?.Theme ?? AppTheme.Light, assignments);
            SetOwn(node, declared, assignments);
        }
        bool disabled;
        bool effectiveEnabled = node.EffectiveEnabled, effectiveTransparent = node.EffectiveTransparent;
        var inputTransparent = false;
        if (direct)
        {
            (var inputEnabled, inputTransparent) = SegmentInput(node);
            effectiveEnabled = node.OwnEnabled && inputEnabled;
            effectiveTransparent = node.OwnTransparent || inputTransparent;
            disabled = !effectiveEnabled;
        }
        else disabled = knownDisabled ?? (node.OwnEnabledDeclared == false || ControlsDisabledEstimate(node, node.OwnEnabledDeclared));

        // The own values a reuse keeps are the ones it was projected with (the same declaration, entry, theme and state).
        if (reusable && disabled == node.ProjectedDisabled
            && (!direct || (effectiveEnabled == node.EffectiveEnabled && effectiveTransparent == node.EffectiveTransparent)))
        {
            if (primed) builder.Release();
            return node.Applied!;
        }
        if (reusable)
        {
            themed = Look.Collect(declared, entry, false, snapshot?.Theme ?? AppTheme.Light, assignments);
            SetOwn(node, declared, assignments);
        }

        // The Disabled variant, above the declaration's literals (rule 7). Its transparency is the host's own while it
        // applies, so a direct host's descendants inherit it; an ancestor's cascade still wins (§2.11.2 rule 3).
        if (disabled && entry?.Disabled is not null)
        {
            themed = Look.Collect(declared, entry, true, snapshot?.Theme ?? Theme.Read().Theme, assignments);
            SetOwn(node, declared, assignments);
        }
        if (direct) effectiveTransparent = node.OwnTransparent || inputTransparent;
        node.EffectiveEnabled = effectiveEnabled;
        node.EffectiveTransparent = effectiveTransparent;
        node.ProjectedDisabled = disabled;

        // A direct view is written its effective values; a Controls view only its own (MAUI inherits the rest).
        if (direct && (effectiveEnabled != node.OwnEnabled || effectiveTransparent != node.OwnTransparent))
        {
            assignments.Add((LookProperties.View.IsEnabled, effectiveEnabled ? BoxedTrue : BoxedFalse));
            assignments.Add((LookProperties.View.InputTransparent, effectiveTransparent ? BoxedTrue : BoxedFalse));
        }

        // One copy at most, filled in place; the declaration itself when nothing differs from it.
        Element applied;
        if (assignments.Count == 0) applied = declared;
        else
        {
            if (!primed) builder.Begin(declared);
            builder.ApplyState(assignments);
            applied = builder.Current;
        }
        assignments.Clear();
        builder.Release();

        node.Applied = applied;
        node.ProjectedFrom = declared;
        node.ProjectedEntry = entry;
        node.ProjectedDark = dark;
        SetThemeEnrolled(node, themed);
        return applied;
    }

    /// <summary>
    /// The eligibility envelope (§2.11, review E5): whether every state the host can reach renders as a direct view —
    /// the declaration with its style entry's normal and Disabled variants, under both themes. The states are checked
    /// on one copy, which the projection that follows continues (one copy per host per render).
    /// </summary>
    private bool EnvelopeDirect(Node node, Element declared)
    {
        var entry = node.NearestScope?.Scope!.For(declared.GetType());
        var handler = node.Handler!;
        // Nothing styles or themes the host: its one state is the declaration (premise 6 (i): no cost when unstyled).
        // Nor when no style, variant or binding assigns a property the backend checks read: every state then decides as
        // the declaration does (premise 6 (ii): a styled update checks one state, not two or four).
        if ((entry is null || !entry.DecidesBackend) && declared.ThemeBindings is null or LookBindings { DecidesBackend: false })
            return handler.UsesDirect(declared);
        var themed = declared.ThemeBindings is { Count: > 0 } || entry?.Themed == true;
        var builder = LookBuilder.Shared;
        builder.Begin(declared);
        var assignments = Assignments;
        bool Check(AppTheme theme, bool disabled)
        {
            TopRoot.EnvelopeStates++;
            Look.Collect(declared, entry, disabled, theme, assignments);
            if (assignments.Count > 0 || builder.HasCopy) builder.ApplyState(assignments);
            assignments.Clear();
            return handler.UsesDirect(builder.Current);
        }
        var result = Check(AppTheme.Light, false)
            && (!themed || Check(AppTheme.Dark, false))
            && (entry?.Disabled is null || (Check(AppTheme.Light, true) && (!themed || Check(AppTheme.Dark, true))));
        builder.PrimedFor = node;
        return result;
    }

    // The slotted hosts whose children are being reconciled, innermost last, with their new declarations (spec 907 WG7).
    private List<(Node Host, Element[] Elements)>? _slotFrames;

    // Live hosts whose children strategy declares slots, in every root: while there are none (no generated wrapper is
    // mounted), no host looks for its slot.
    private static int s_slottedHosts;

    /// <summary>
    /// The slot of its nearest host that <paramref name="node"/> fills (spec 907 WG7): found by the declaration of the
    /// host's child on the path to it (the node itself, or the component or group it renders under), among the host's
    /// declared children. <see cref="SlotKind.Any"/> when the host declares no slots.
    /// </summary>
    /// <param name="node">A host node.</param>
    /// <param name="declared">The node's new declaration during an update, before the node holds it.</param>
    private (SlotKind Kind, string Name) SlotOf(Node node, Element? declared = null)
    {
        if (Volatile.Read(ref s_slottedHosts) == 0) return (SlotKind.Any, "");
        var child = node;
        for (var host = node.Parent; host is not null; child = host, host = host.Parent)
            if (host.Kind == NodeKind.Host) return SlotAt(host, child, node, declared);
        return (SlotKind.Any, "");
    }

    /// <summary>
    /// WG7a: the Controls-view slot whose subtree <paramref name="node"/> is in (the nearest host's or any host's above it),
    /// or <see langword="null"/>. Every host in such a subtree is mounted as a Controls view.
    /// </summary>
    private string? ControlsSlotAbove(Node node, Element? declared = null)
    {
        if (Volatile.Read(ref s_slottedHosts) == 0) return null;
        var child = node;
        for (var host = node.Parent; host is not null; child = host, host = host.Parent)
            if (host.Kind == NodeKind.Host && host.Handler!.Slots is not null && SlotAt(host, child, node, declared) is (SlotKind.ControlsView, var name))
                return name;
        return null;
    }

    // The slot of host's child on the path to node (child is that child node).
    private (SlotKind Kind, string Name) SlotAt(Node host, Node child, Node node, Element? declared)
    {
        if (host.Handler!.Slots is not { } layout) return (SlotKind.Any, "");
        var children = host.ChildElements;
        if (_slotFrames is { } frames)
            for (var i = frames.Count - 1; i >= 0; i--)
                if (ReferenceEquals(frames[i].Host, host))
                {
                    children = frames[i].Elements;
                    break;
                }
        var wanted = ReferenceEquals(child, node) && declared is not null ? declared : child.Element;
        for (var i = 0; i < children.Length; i++)
            if (ReferenceEquals(children[i], wanted)) return layout.SlotAt(i);
        return (SlotKind.Any, "");
    }

    // Whether a child of the slotted host whose children are being reconciled, declared at one slot before and another
    // now, crossed a Controls-view slot's edge.
    private bool CrossesControlsSlotEdge(Node? parent, Element previous, Element next)
    {
        if (_slotFrames is not { Count: > 0 } frames || parent is null || !ReferenceEquals(parent, frames[^1].Host)) return false;
        var (host, declared) = frames[^1];
        if (host.Handler!.Slots is not { } layout) return false;
        int before = IndexOf(host.ChildElements, previous), after = IndexOf(declared, next);
        if (before < 0 || after < 0 || before == after) return false;
        return (layout.SlotAt(before).Kind == SlotKind.ControlsView) != (layout.SlotAt(after).Kind == SlotKind.ControlsView);

        static int IndexOf(IReadOnlyList<Element> elements, Element element)
        {
            for (var i = 0; i < elements.Count; i++) if (ReferenceEquals(elements[i], element)) return i;
            return -1;
        }
    }

    /// <summary>The backend a host with a backend choice takes: the eligibility envelope's, but always Controls in a WG7a slot's subtree.</summary>
    private bool ChooseDirect(Node node, Element declared) =>
        ControlsSlotAbove(node, declared) is null && EnvelopeDirect(node, declared);

    private bool _replacing;

    /// <summary>How many hosts were replaced for a backend change; for tests.</summary>
    internal int Replacements { get; private set; }

    /// <summary>How many styled or themed states the eligibility envelope worked through; for tests.</summary>
    internal int EnvelopeStates { get; private set; }

    /// <summary>
    /// Replaces <paramref name="node"/> with a fresh mount lifetime (review G2): the old node is unmounted for good, and
    /// a new node is mounted from <paramref name="declared"/>, the same declaration instance, under the same parent.
    /// The caller puts it in the old node's place.
    /// </summary>
    private Node Replace(Node node, Element declared)
    {
        TopRoot.Replacements++;
        NoteRemoved(node);
        var errors = new List<Exception>();
        Unmount(node, errors);
        // A backend replacement isn't an enter: the view stands in for the same element.
        var replacing = _replacing;
        _replacing = true;
        Node fresh;
        try
        {
            fresh = Mount(declared, node.Parent);
        }
        finally
        {
            _replacing = replacing;
        }
        Report(errors);
        return fresh;
    }

    /// <summary>
    /// A pass found a host whose envelope no longer fits its backend (a style replacement, beneath skipped components
    /// too): replaced in place, at the same position among its parent's children and the same native slot.
    /// </summary>
    private void ReplaceInPlace(Node node)
    {
        var root = node.Root;
        var fresh = root.Replace(node, node.Element);
        if (node.Parent is { } parent)
        {
            var index = parent.Children.IndexOf(node);
            parent.Children[index] = fresh;
            if (NearestHost(fresh) is { } host) root.SyncHost(host);
            else root.SyncRoot();
        }
        else
        {
            root._root = fresh;
            root.SyncRoot();
        }
        root.ReleaseRemoved();
    }

    /// <summary>The nearest host above <paramref name="node"/>, continuing into a child root's owner.</summary>
    private static Node? NearestHostAbove(Node node)
    {
        for (var n = node.Parent ?? node.Root.ContextParent; n is not null; n = n.Parent ?? n.Root.ContextParent)
            if (n.Kind == NodeKind.Host) return n;
        return null;
    }

    /// <summary>
    /// A direct host's input: its direct parent's effective values; at a segment's top, the MAUI container its bridge
    /// is a logical child of (its <c>IsEnabled</c>, never the bridge's own, so Reactor's write never reads back), and
    /// before the bridge exists, the container it is being mounted into.
    /// </summary>
    private static (bool Enabled, bool Transparent) SegmentInput(Node node)
    {
        var above = NearestHostAbove(node);
        if (above?.Native is DirectView) return (above.EffectiveEnabled, above.EffectiveTransparent);
        if (node.Native is DirectView { Bridge.Parent: VisualElement container }) return Container(container);
        if (above?.Native is VisualElement host) return Container(host);
        return (true, false);

        static (bool, bool) Container(VisualElement container) =>
            (container.IsEnabled, container is Layout layout && layout.InputTransparent && layout.CascadeInputTransparent);
    }

    /// <summary>
    /// A Controls host's disabled state before its handler writes (§2.8 rule 6): MAUI's <c>IsEnabled</c> once it has a
    /// view, corrected for an own value about to be written, else its container's. The value read after the writes
    /// (<see cref="RefreshEnabling"/>) settles it.
    /// </summary>
    private static bool ControlsDisabledEstimate(Node node, bool? ownEnabled)
    {
        if (node.Native is VisualElement view)
            return ownEnabled == true ? view.Parent is VisualElement parent && !parent.IsEnabled : !view.IsEnabled;
        return NearestHostAbove(node) switch
        {
            { Native: DirectView } above => !above.EffectiveEnabled,
            { Native: VisualElement container } => !container.IsEnabled,
            _ => false,
        };
    }

    /// <summary>
    /// After a host's handler or patch wrote its applied element: a direct view's own values go to its bridge; a
    /// Controls host whose style has a Disabled variant watches MAUI's <c>IsEnabled</c> and is checked once the
    /// transaction settles.
    /// </summary>
    // Created apart from AfterApplied: a lambda there capturing the node would allocate its closure on every call.
    private static global::System.ComponentModel.PropertyChangedEventHandler EnabledWatchHandler(Node node) =>
        (_, e) => { if (e.PropertyName == VisualElement.IsEnabledProperty.PropertyName) node.Root.OnInputChanged(node); };

    private void AfterApplied(Node node)
    {
        // A Controls host with no style scope has nothing to watch (the common case, tested first).
        if (!node.NativeIsDirect && node.NearestScope is null && node.EnabledWatch is null) return;
        switch (node.Native)
        {
            case DirectView view:
                if (!ReferenceEquals(view.InputOwner, node)) view.InputOwner = node;
                if (view.OwnEnabled == node.OwnEnabled && view.OwnTransparent == node.OwnTransparent) break;
                view.OwnEnabled = node.OwnEnabled;
                view.OwnTransparent = node.OwnTransparent;
                view.Bridge?.WriteOwn(node.OwnEnabled, node.OwnTransparent);
                break;
            case VisualElement view:
                var watched = node.NearestScope?.Scope!.For(node.Element.GetType())?.Disabled is not null;
                if (watched && node.EnabledWatch is null)
                {
                    node.EnabledWatch = EnabledWatchHandler(node);
                    view.PropertyChanged += node.EnabledWatch;
                }
                else if (!watched && node.EnabledWatch is { } watch)
                {
                    view.PropertyChanged -= watch;
                    node.EnabledWatch = null;
                }
                if (watched) TopRoot._pendingInputs.Add(node);
                break;
        }
    }

    private static void ReleaseEnabling(Node node)
    {
        switch (node.Native)
        {
            case DirectView view:
                view.InputOwner = null;
                break;
            case VisualElement view when node.EnabledWatch is { } watch:
                view.PropertyChanged -= watch;
                node.EnabledWatch = null;
                break;
        }
    }

    /// <summary>
    /// A watched MAUI value changed: a bridge's coerced enabling or transparency, or a variant host's <c>IsEnabled</c>
    /// (§2.8 rule 8, §2.11.2 rule 5). Inside the tree's transaction it waits for the outermost exit; otherwise it runs
    /// now, in a transaction.
    /// </summary>
    internal void OnInputChanged(Node node)
    {
        if (node.Unmounted) return;
        var top = TopRoot;
        top.InputNotifications++;
        top._pendingInputs.Add(node);
        if (top._transactionDepth > 0) return;
        EnterTransaction();
        ExitTransaction();
    }

    /// <summary>How many watched-input notifications arrived; for tests.</summary>
    internal int InputNotifications { get; private set; }

    /// <summary>How many hosts an enabling or input pass re-projected; for tests.</summary>
    internal int InputRefreshes { get; private set; }

    /// <summary>
    /// Re-projects <paramref name="node"/> for its current enabling and transparency and patches what changed; a direct
    /// host whose effective state changed carries it to its direct descendants, beneath skipped components too.
    /// </summary>
    private void RefreshEnabling(Node node)
    {
        if (node.Unmounted || node.Exiting || node.Native is not { } native) return;
        if (native is VisualElement controls)
        {
            // A Controls host's state after its writes is MAUI's (§2.8 rule 6); only its variant depends on it.
            var disabled = !controls.IsEnabled;
            if (disabled == node.ProjectedDisabled) return;
            if (node.NearestScope?.Scope!.For(node.Element.GetType())?.Disabled is null)
            {
                node.ProjectedDisabled = disabled;
                return;
            }
            TopRoot.InputRefreshes++;
            PatchLook(node, native, knownDisabled: disabled);
            return;
        }
        if (PatchLook(node, native, skipUnchanged: true)) TopRoot.InputRefreshes++;
    }

    /// <summary>
    /// The look passes' one patch (enabling, restyle, theme; §2.6 rule 1): re-projects <paramref name="node"/>, writes
    /// what changed inside the echo guard, and, for a direct host whose effective enabling or transparency changed,
    /// carries it to its direct descendants, beneath skipped components too (§2.8 rule 8). Returns whether it patched
    /// (with <paramref name="skipUnchanged"/>, nothing when neither the applied element nor the state changed).
    /// </summary>
    private bool PatchLook(Node node, object native, bool skipUnchanged = false, bool? knownDisabled = null)
    {
        // A node another one took the native from patches nothing into it (#30 MF1): restyle, enabling and theme passes alike.
        if (node.MovedAway) return false;
        var root = node.Root;
        var previous = node.Applied ?? node.Element;
        bool wasEnabled = node.EffectiveEnabled, wasTransparent = node.EffectiveTransparent;
        var next = root.Project(node, node.Element, knownDisabled);
        var moved = wasEnabled != node.EffectiveEnabled || wasTransparent != node.EffectiveTransparent;
        if (skipUnchanged && !moved && ReferenceEquals(previous, next)) return false;
        // A pass animates a channel only under the host's own .Animate, never the ambient curve (spec 905 §3.4.2 S6).
        var plan = root.PlanChannels(node, previous, next, ChangeKind.Pass);
        root._echo.WriteSuppressed(native, (previous, next), static (target, change) => Look.Patch(target, change.previous, change.next));
        root.StartPlanned(plan);
        root.AfterApplied(node);
        if (moved && node.NativeIsDirect) PropagateEnabling(node);
        return true;
    }

    /// <summary>
    /// Carries a direct host's effective state to its direct descendants; Controls ones inherit through MAUI. A
    /// descendant whose write throws goes to its own nearest boundary, so a boundary between it and the host, and its
    /// unaffected siblings, survive (the host's caller would route it from the host).
    /// </summary>
    private void PropagateEnabling(Node node)
    {
        foreach (var child in node.Children.ToArray())
        {
            if (child.Unmounted || child.Exiting) continue;
            if (child.Kind != NodeKind.Host) PropagateEnabling(child);
            else if (child.Native is DirectView)
            {
                try
                {
                    child.Root.RefreshEnabling(child);
                }
                catch (Exception ex) when (!child.Root.Rethrown(ex))
                {
                    child.Root.HandleChildError(child, ex);
                }
            }
        }
    }

    // Runs at the outermost transaction's exit, inside it: watched inputs that changed during the transaction, and
    // variant hosts to check after their writes. Their own patches can queue more; a bounded number of rounds.
    private void SettleInputs()
    {
        for (var round = 0; _pendingInputs.Count > 0; round++)
        {
            if (round == 8)
            {
                LookReports.Once("InputSettle", "Enabling", "Enabling and input transparency kept changing while Reactor applied them; the rest was dropped.");
                _pendingInputs.Clear();
                return;
            }
            var pending = _pendingInputs.ToArray();
            _pendingInputs.Clear();
            foreach (var node in pending)
            {
                try
                {
                    node.Root.RefreshEnabling(node);
                }
                catch (Exception ex) when (!node.Root.Rethrown(ex))
                {
                    node.Root.HandleChildError(node, ex);
                }
            }
        }
    }

    /// <summary>The top root's transaction: every operation that writes to the tree's native views enters it (§2.6 rule 1).</summary>
    private void EnterTransaction() => TopRoot._transactionDepth++;

    /// <summary>Leaves the transaction; at the outermost exit, a theme change that arrived during it is applied (rule 2).</summary>
    private void ExitTransaction()
    {
        var top = TopRoot;
        // Inside a MAUI animation callback nothing is drained (spec 905 §3.4.3 R-1): a pass started there could install an
        // animation MAUI's own bookkeeping then deletes (C17 (a)). The drain is posted, after the callback unwinds.
        if (Microsoft.UI.Reactor.Maui.Animation.AnimationDriver.InCallback)
        {
            top._transactionDepth--;
            if (top._transactionDepth == 0 && (top._pendingInputs.Count > 0 || top._pendingGeneration > top._appliedGeneration))
                _scheduler.Post(() =>
                {
                    top.EnterTransaction();
                    top.ExitTransaction();
                });
            return;
        }
        // Left even when the settle throws (a failure no boundary caught): an open transaction would defer every later
        // theme pass and settle of the tree for good.
        try
        {
            if (top._transactionDepth == 1 && top._pendingInputs.Count > 0) top.SettleInputs();
        }
        finally
        {
            top._transactionDepth--;
        }
        if (top._transactionDepth == 0 && top._pendingGeneration > top._appliedGeneration) top.RunThemePasses();
    }

    /// <summary>
    /// Called by the <see cref="ThemeSource"/> after an announcement, on the announcing thread: synchronously on this
    /// root's thread, posted otherwise (§2.6 rule 6). A wake-up carries no theme; the pass reads the snapshot (rule 7).
    /// </summary>
    internal void WakeForTheme()
    {
        if (!_scheduler.CheckAccess())
        {
            _scheduler.Post(WakeForTheme);
            return;
        }
        var announced = Theme.Read();
        if (announced.Generation > _pendingGeneration) _pendingGeneration = announced.Generation;
        if (ThemeProbe is { } probe) ThemeDivergence.Schedule(probe, Theme, announced);
        if (_transactionDepth > 0) return;
        // Not inside a MAUI animation callback (spec 905 §3.4.3 R-1): the pass waits until it unwinds.
        if (Microsoft.UI.Reactor.Maui.Animation.AnimationDriver.InCallback)
        {
            _scheduler.Post(WakeForTheme);
            return;
        }
        RunThemePasses();
    }

    /// <summary>How many theme passes ran, and nodes they patched; for tests.</summary>
    internal int ThemePassCount { get; private set; }

    /// <summary>How many hosts the theme pass visits (those a theme value applies to); for tests.</summary>
    internal int ThemedHostCount => _themed.Count;

    /// <summary>The length of the resolver's host list, released hosts included; for tests.</summary>
    internal int DefaultHostSlotsForTests => _defaultHosts.Count;

    // In place and amortized: a compaction when released hosts are more than half the list (and past a small floor).
    private void ReleaseDefaultHost()
    {
        if (++_releasedDefaultHosts <= 32 || _releasedDefaultHosts * 2 <= _defaultHosts.Count) return;
        _defaultHosts.RemoveAll(static node => !node.DefaultsRegistered || node.Unmounted);
        _releasedDefaultHosts = 0;
    }

    // Settles (§2.6 rule 3): a pass against the snapshot it read, then again while the generation moved; the root is
    // marked applied only when a pass ends on the newest generation. A fourth run in one turn is posted.
    private void RunThemePasses()
    {
        for (var run = 0; ; run++)
        {
            var target = Theme.Read();
            if (target.Generation > _pendingGeneration) _pendingGeneration = target.Generation;
            if (_pendingGeneration <= _appliedGeneration) return;
            if (run == 3)
            {
                Look.ReportSlowSettle();
                _scheduler.Post(WakeForTheme);
                return;
            }
            // The pass is a transaction (§2.6 rule 1): the inputs its writes changed (a Controls host it disabled, whose
            // variant now applies) settle before it ends, and only then is the generation checked again.
            _transactionDepth++;
            try
            {
                ThemePass(target);
                SettleInputs();
            }
            finally
            {
                _transactionDepth--;
            }
            if (Theme.Read().Generation == target.Generation) _appliedGeneration = target.Generation;
        }
    }

    /// <summary>
    /// A scope rendered with different styles (spec 905 §2.7 rule 5): its table and its inner scopes' are recomputed,
    /// and the members of each type whose entry changed are re-projected and patched, beneath skipped components too.
    /// No component renders.
    /// </summary>
    private void Restyle(StyleScope scope, ElementStyles styles)
    {
        var changed = scope.Resolve(styles);
        RestyleMembers(scope, changed);
        foreach (var inner in scope.Inner.ToArray()) RestyleInner(inner);
    }

    private void RestyleInner(StyleScope scope)
    {
        // An inner scope keeps its own styles; they are resolved again over the outer scope's new table.
        RestyleMembers(scope, scope.Resolve(scope.Styles));
        foreach (var inner in scope.Inner.ToArray()) RestyleInner(inner);
    }

    private void RestyleMembers(StyleScope scope, HashSet<Type> changed)
    {
        if (changed.Count == 0) return;
        foreach (var type in changed)
        {
            if (!scope.Members.TryGetValue(type, out var members)) continue;
            foreach (var node in members.ToArray())
            {
                if (node.Unmounted || node.Exiting || node.Native is not { } native) continue;
                if (node.Handler!.HasBackendChoice && ChooseDirect(node, node.Element) != node.DirectBackend)
                {
                    ReplaceInPlace(node);
                    continue;
                }
                PatchLook(node, native);
            }
        }
    }

    private void ThemePass(ThemeSource.Snapshot target)
    {
        ThemePassCount++;
        if (AndroidDefaults.Current is { } defaults)
        {
            var start = global::System.Diagnostics.Stopwatch.GetTimestamp();
            defaults.RepairPages(target.Generation);
            var hosts = _defaultHosts;
            _defaultHosts = new List<Node>(hosts.Count);
            _releasedDefaultHosts = 0;
            foreach (var node in hosts)
            {
                if (!node.DefaultsRegistered || node.Unmounted || node.MovedAway) continue;
                _defaultHosts.Add(node);
                try
                {
                    defaults.RepairNode(node);
                }
                catch (Exception ex) when (!node.Root.Rethrown(ex))
                {
                    node.Root.HandleChildError(node, ex);
                }
            }
            defaults.AddPassTicks(global::System.Diagnostics.Stopwatch.GetTimestamp() - start);
        }
        foreach (var node in _themed.ToArray())
        {
            // Liveness before each write: a node unmounted by an error boundary earlier in this pass is skipped.
            if (node.Unmounted || node.Exiting || node.MovedAway || node.Native is not { } native || node.ThemeGeneration >= target.Generation) continue;
            // WTh1: a native in a panel outside the live tree, whose themed values can give or take MAUI's wrapper, takes its
            // patch when it loads (MAUI's Windows wrapper setup throws there). Every other patch stays in this pass's frame.
            // The port's check first: off Windows it is a constant false, so the binding lookup isn't paid (PR #29 R5).
            if (DetachedPanel.Port.Holds(native) && ThemesWrapper(node))
            {
                DeferThemeToLoad(node, native);
                continue;
            }
            try
            {
                PatchLook(node, native);
            }
            catch (Exception ex) when (!node.Root.Rethrown(ex))
            {
                // To the nearest boundary, now: a boundary that unmounts later enrolled nodes takes them out of this
                // pass before their writes (§2.6 rule 5). The failed node is re-projected on the next pass.
                node.Root.HandleChildError(node, ex);
            }
        }
    }

    private readonly Dictionary<Node, (object Native, IDisposable Wait)> _themeAtLoad = [];

    /// <summary>
    /// WTh1: <paramref name="node"/>'s theme patch, once its native loads, against the theme then, in a transaction whose
    /// exit applies a theme change that arrived meanwhile (PR #29 M17); skipped if the node left or a later pass already
    /// patched it. One wait per node, cancelled when the node unmounts or its native is replaced (PR #29 M2).
    /// </summary>
    private void DeferThemeToLoad(Node node, object native)
    {
        if (_themeAtLoad.TryGetValue(node, out var waiting))
        {
            if (ReferenceEquals(waiting.Native, native)) return;
            waiting.Wait.Dispose();
        }
        _themeAtLoad[node] = (native, DetachedPanel.Port.WhenLoaded(native, () =>
        {
            if (!_themeAtLoad.TryGetValue(node, out var current) || !ReferenceEquals(current.Native, native)) return;
            _themeAtLoad.Remove(node);
            // MovedAway: another node mounts the native now (#30 MF1; the native is the same object, so identity alone can't tell).
            if (node.Unmounted || node.Exiting || node.MovedAway || !ReferenceEquals(node.Native, native) || node.ThemeGeneration >= Theme.Read().Generation) return;
            EnterTransaction();
            try
            {
                PatchLook(node, native);
            }
            catch (Exception ex) when (!node.Root.Rethrown(ex))
            {
                node.Root.HandleChildError(node, ex);
            }
            finally
            {
                ExitTransaction();
            }
        }));
    }

    /// <summary>Cancels a node's wait for its native's load (WTh1), at its unmount or un-enrolment.</summary>
    private void CancelThemeAtLoad(Node node)
    {
        if (_themeAtLoad.Remove(node, out var waiting)) waiting.Wait.Dispose();
    }

    // Whether a theme change can change a property MAUI's Windows handlers decide their wrapper by (the background, the
    // shadow, the clip): a binding on the declaration, or on its style entry or Disabled variant.
    private static bool ThemesWrapper(Node node)
    {
        static bool Any(Element? source) => source?.ThemeBindings is { Count: > 0 } bindings && bindings.Keys.Any(static p =>
            p.ControlsProperty == VisualElement.BackgroundProperty || p.ControlsProperty == VisualElement.BackgroundColorProperty
            || p.ControlsProperty == VisualElement.ShadowProperty || p.ControlsProperty == VisualElement.ClipProperty);
        var entry = node.NearestScope?.Scope!.For(node.Element.GetType());
        return Any(node.Element) || Any(entry?.Style) || Any(entry?.Disabled);
    }

    /// <summary>Nodes whose theme patch waits for their native to load; for tests.</summary>
    internal int ThemeWaitingForLoad => _themeAtLoad.Count;

    private void EnsureAccess()
    {
        if (!_scheduler.CheckAccess())
            throw new InvalidOperationException("A ReactorRoot can only be rendered or unmounted on its render thread.");
    }
}

/// <summary>
/// Unmounted hosts' collection clears waiting for their native's disconnect (spec 907 §5.5.2 item 20), by native: a
/// mount that claims the native again cancels the wait (verification V6).
/// </summary>
internal static class PendingCollectionClears
{
    private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<object, Action> s_waiting = new();

    // Waits registered and not yet ended: every mount asks (MountRecords.Claim), and pays nothing while there are none.
    private static int s_count;

    public static void Wait(object native, Action unsubscribe)
    {
        Cancel(native);
        s_waiting.AddOrUpdate(native, unsubscribe);
        Interlocked.Increment(ref s_count);
    }

    public static void Cancel(object native)
    {
        if (Volatile.Read(ref s_count) == 0 || !s_waiting.TryGetValue(native, out var unsubscribe)) return;
        s_waiting.Remove(native);
        Interlocked.Decrement(ref s_count);
        unsubscribe();
    }

    /// <summary>For tests: whether a clear waits for <paramref name="native"/>'s disconnect.</summary>
    internal static bool IsWaiting(object native) => s_waiting.TryGetValue(native, out _);
}
