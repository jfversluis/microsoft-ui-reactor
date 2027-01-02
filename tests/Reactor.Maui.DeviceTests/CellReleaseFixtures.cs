using System.Runtime.CompilerServices;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MauiCollectionView = Microsoft.Maui.Controls.CollectionView;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 905 §4.12, the Mac Catalyst hang: a released list's cell whose managed peer is collected while the native cell
// still lives can't be marshaled again (MAUI's cells have no handle constructor), so a layout pass over content still
// under it throws from MAUI's safe-area walk (`UIView.Superview`), inside AppKit's commit observer, which spins. These
// fixtures hold a released list's item content, collect until every cell's peer is gone, and walk up from the content in
// the same turn as each collection, before the peers' native release runs: the walk MAUI's `ValidateSafeArea` makes.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> CellReleaseFixtures() =>
    [
        .. Renderers.Select(r => new Fixture($"CollectionView_Released_ContentLeavesItsCells [{r.Name}]", c => ReleasedContent(c, r.Create()), 60)),
        .. Renderers.Select(r => new Fixture($"CollectionView_Nested_InnerListsLeaveTheOuterRows [{r.Name}]", c => NestedLists(c, r.Create()), 60)),
        new("Characterize_CV2_ReleasedCell_ContentWalk", ReleasedContentNative, 60, OnDemand: true),
        new("Characterize_CV2_NestedInnerListsRemoved_PlainMaui", NestedListsNative, 60, OnDemand: true),
        new("Characterize_CV2_HeaderOnly_CellMeasureChange_PlainMaui", HeaderOnlyMeasureChange, 60, OnDemand: true),
        new("Characterize_CV2_LayoutAfterDisconnect_PlainMaui", LayoutAfterDisconnect, 60, OnDemand: true),
    ];

    /// <summary>
    /// A list in a list's rows: an inner list's unmount takes out only its own cells' content. Its empty view sits in its
    /// own collection view, not in a cell, so a walk from it that didn't stop at that list would take the outer row's
    /// content out of the outer cell and leave the row blank (MAUI re-adds a cell's view only when it has none).
    /// </summary>
    private static async Task NestedLists(FixtureContext c, ElementHandlerRegistry registry)
    {
#if IOS || MACCATALYST
        var rows = Enumerable.Range(0, 40).ToList();
        Element Row(int i, bool inner)
        {
            var label = Label($"outer {i}").TextColor(MColors.Black).Height(30);
            if (!inner) return VStack(label).Height(120);
            // Even rows' inner lists have items (and a header in a supplementary cell); odd rows' are empty.
            string[] innerItems = i % 2 == 0 ? [$"inner {i}a", $"inner {i}b"] : [];
            return VStack(label, CollectionView(innerItems, s => s, s => Label(s).TextColor(MColors.Black).Height(24)).Height(80)
                with { EmptyView = Label($"empty {i}").TextColor(MColors.Black), Header = Label($"head {i}").TextColor(MColors.Black).Height(24) }).Height(120);
        }
        Element Tree(bool inner, bool evenOnly = false) => VStack(CollectionView(rows, i => i.ToString(System.Globalization.CultureInfo.InvariantCulture),
            i => Row(i, inner && (!evenOnly || i % 2 == 0))).Height(480)).Padding(10);
        c.Show(Tree(true), registry);
        await c.WaitFor(() => c.TryFind<IView>(v => v is ILabel { Text: "outer 0" } && v.Handler is not null) is not null, "outer 0");
        await c.Settle(500);
        var outer = OuterList(c);
        var empties = c.FindAll<IView>(v => v is ILabel { Text: { } t } && t.StartsWith("empty ", StringComparison.Ordinal) && v.Handler?.PlatformView is UIKit.UIView { Window: not null }).Count();
        Check(empties > 0, $"inner lists show their empty views (positive control): {empties}");
        Check(BlankRows(outer) == 0, $"every outer row has content before (positive control): {BlankRows(outer)} blank");

        // The inner lists unmount while the outer rows stay. What a Core Animation commit does to a removed list's detached
        // native is done here deterministically, in the hold's window: once Reactor has disconnected an inner list (its
        // HandlerChanged, raised after ReleasedPeers.Hold), one main-queue dispatch later (the batch's first dispatch has
        // run, its second hasn't), a collection, then each detached native put in the state a cell's growth leaves it in
        // (MAUI's own IPlatformMeasureInvalidationController.InvalidateMeasure(true)) and laid out: the controller's
        // item-measure check reads its view, which only the hold keeps reachable. The hold's mutants
        // (REACTOR_RELEASED_HOLD=natives or none) throw there on every run (flake ledger, round 3; PR #43 review, M1).
        var firstNatives = InnerListNatives(outer);
        Check(firstNatives.Count > 0, $"the rows hold inner lists (positive control): {firstNatives.Count}");
        var firstLaidOut = AfterDisconnect(c, () => LayOutDetached(firstNatives, () =>
        {
            // A second removal between the first batch's two dispatches: the even rows' inner lists, shown until now, laid out
            // after one more dispatch, past the first batch's release. A hold that joined the expiring first batch would be
            // gone by then (PR #43 review, H1).
            var secondNatives = InnerListNatives(outer);
            var secondViews = InnerListViews(c).Select(v => new WeakReference(v)).ToList();
            c.Render(Tree(false));
            CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                try
                {
                    // The premise: every one of them released by Reactor by now (disconnected, or already collected).
                    var connected = secondViews.Count(w => w.Target is IView { Handler: not null });
                    if (connected > 0) throw new CheckFailedException($"{connected} of {secondViews.Count} second-removal inner lists still connected a dispatch after their removal");
                    s_secondLaidOut = LayOutDetached(secondNatives, null);
                }
                catch (Exception error)
                {
                    s_secondError = error.ToString().ReplaceLineEndings(" | ");
                    s_secondLaidOut = 0;
                }
            });
        }));
        // The odd rows' inner lists first.
        c.Render(Tree(true, evenOnly: true));
        CollectNow();
        await c.WaitFor(() => firstLaidOut.IsCompleted, "an inner list's disconnect and the layout a dispatch later", 5000);
        var laidOut = await firstLaidOut;
        await c.WaitFor(() => s_secondLaidOut >= 0, "the second removal's layout", 5000);
        Note($"detached inner lists laid out in the hold's window: {laidOut} of {firstNatives.Count} after the first removal, {s_secondLaidOut} after the second");
        Check(laidOut > 0, $"the first removal's detached inner lists were laid out in the hold's window (positive control): {laidOut}");
        var secondError = s_secondError;
        s_secondError = null;
        Check(secondError is null, $"laying out the second removal's detached inner lists past the first batch's release: {secondError}");
        Check(s_secondLaidOut > 0, $"the second removal's detached inner lists were laid out past the first batch's release (positive control): {s_secondLaidOut}");
        s_secondLaidOut = -1;
        await c.Drain();
        await c.Settle(400);
        var blankAfterRemoval = BlankRows(outer);
        Note($"inner lists removed: {blankAfterRemoval} blank outer rows of {outer.VisibleCells.Length}");

        // Outer cells recycled: an item's tree, with its inner list, unmounts before the cell's next item mounts.
        c.Render(Tree(true));
        CollectNow();
        await c.Drain();
        await c.Settle(400);
        var view = c.Find<MauiCollectionView>();
        view.ScrollTo(39, position: ScrollToPosition.End, animate: true);
        await c.Settle(1200);
        view.ScrollTo(0, position: ScrollToPosition.Start, animate: true);
        await c.Settle(1200);
        var blankAfterRecycling = BlankRows(outer);
        Note($"outer cells recycled: {blankAfterRecycling} blank outer rows of {outer.VisibleCells.Length}");
        Check(blankAfterRemoval == 0, $"removing the inner lists left every outer row its content: {blankAfterRemoval} blank");
        Check(blankAfterRecycling == 0, $"recycling the outer cells left every outer row its content: {blankAfterRecycling} blank");
        c.Unmount();
#else
        await Task.CompletedTask;
        throw new SkipException("only iOS and Mac Catalyst's cells are native objects with managed peers");
#endif
    }

#if IOS || MACCATALYST
    private static int s_secondLaidOut = -1;
    private static string? s_secondError;

    // The inner lists' natives under the outer list's cells (both registries; Reactor's cells aren't in MAUI's visual tree).
    private static List<UIKit.UICollectionView> InnerListNatives(UIKit.UICollectionView outer)
    {
        var found = new List<UIKit.UICollectionView>();
        void Walk(UIKit.UIView view)
        {
            foreach (var child in view.Subviews)
            {
                if (child is UIKit.UICollectionView list && child is Microsoft.Maui.Platform.IPlatformMeasureInvalidationController) found.Add(list);
                Walk(child);
            }
        }
        Walk(outer);
        return found;
    }

    // The inner lists' views, through the outer list's cells (Reactor's cells aren't in MAUI's visual tree).
    private static List<MauiCollectionView> InnerListViews(FixtureContext c)
    {
        var lists = new List<MauiCollectionView>();
        foreach (var cell in c.Find<Microsoft.UI.Reactor.Maui.Handlers.ReactorCollectionView>().Host.Cells)
        {
            var pending = new Stack<IVisualTreeElement>();
            pending.Push(cell);
            while (pending.Count > 0)
            {
                var node = Microsoft.UI.Reactor.Maui.ReactorVisualTree.Resolve(pending.Pop());
                if (node is null) continue;
                if (node is MauiCollectionView list && list.Handler is not null) lists.Add(list);
                foreach (var child in node.GetVisualChildren()) pending.Push(child);
            }
        }
        return lists;
    }

    // Runs then (one main-queue dispatch after the first inner list's disconnect) and returns its result. The inner lists are
    // found through the outer list's cells; the handler reads the view from its sender only, so nothing here keeps one alive.
    private static Task<int> AfterDisconnect(FixtureContext c, Func<int> then)
    {
        var done = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var queued = 0;
        var lists = InnerListViews(c);
        void OnHandlerChanged(object? sender, EventArgs e)
        {
            if (sender is not MauiCollectionView { Handler: null } || Interlocked.Exchange(ref queued, 1) != 0) return;
            CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
            {
                try
                {
                    done.TrySetResult(then());
                }
                catch (Exception error)
                {
                    done.TrySetException(error);
                }
            });
        }
        foreach (var list in lists) list.HandlerChanged += OnHandlerChanged;
        Check(lists.Count > 0, $"the inner lists' views found through the outer list's cells (positive control): {lists.Count}");
        lists.Clear();
        return done.Task;
    }

    // A collection, then each detached native (out of the window) laid out in the state a cell's growth leaves it in.
    private static int LayOutDetached(List<UIKit.UICollectionView> natives, Action? next)
    {
        CollectNow();
        var count = 0;
        foreach (var native in natives)
        {
            if (native.Window is not null) continue;
            ((Microsoft.Maui.Platform.IPlatformMeasureInvalidationController)native).InvalidateMeasure(isPropagating: true);
            native.LayoutIfNeeded();
            count++;
        }
        next?.Invoke();
        return count;
    }

    private static void CollectNow()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
#endif

    private static async Task ReleasedContent(FixtureContext c, ElementHandlerRegistry registry)
    {
#if IOS || MACCATALYST
        var items = Enumerable.Range(0, 60).Select(i => $"cell {i}").ToList();
        Element List() => CollectionView(items, s => s, s => Label(s).TextColor(MColors.Black).Height(40)).Height(400) with { Header = Label("cell header").Height(40) };
        Element Tree(FlowDirection? direction) => direction is { } d ? VStack(List()).Padding(10).FlowDirection(d) : VStack(List()).Padding(10);
        c.Show(Tree(null), registry);
        await c.WaitFor(() => c.TryFind<IView>(v => v is ILabel { Text: "cell 0" } && v.Handler is not null) is not null, "cell 0");
        await c.Settle(300);
        c.Find<MauiCollectionView>().ScrollTo(30, position: ScrollToPosition.Start, animate: false);
        await c.Settle(300);
        var (contents, cells) = CellContents(c);
        Note($"held {contents.Count} item contents in {cells.Count} cells");
        Check(cells.Count >= 5, $"the list realized its cells (positive control): {cells.Count}");

        // While mounted: every cell the list ever realized is still Reactor's (it re-renders and re-flows them), so none
        // may lose its peer, including cells the platform let go of. A live list's direction flip and scrolls (as in
        // Flow_Walk, where the stall was) make the platform let go of cells while the list keeps their content.
        var view = c.Find<MauiCollectionView>();
        foreach (var (direction, row) in new (FlowDirection?, int)[] { (FlowDirection.RightToLeft, 59), (null, 0), (FlowDirection.RightToLeft, 45), (null, 10) })
        {
            c.Render(Tree(direction));
            await c.Drain();
            await c.Settle(300);
            view.ScrollTo(row, position: ScrollToPosition.Start, animate: true);
            await c.Settle(700);
        }
        // The positive control: cells the platform let go of whose content is still the list's, so only the list's hold
        // keeps their peers (a native cell nothing else retains).
        var host = c.Find<Microsoft.UI.Reactor.Maui.Handlers.ReactorCollectionView>().Host;
        var heldAlone = host.Cells.Count(cell => cell.Shell is { } shell && Microsoft.UI.Reactor.Maui.Handlers.NativeCell.RetainCount(shell.Handle) <= 1);
        Note($"{heldAlone} registered cells the platform let go of, held by the list alone");
        Check(heldAlone > 0, "the platform let go of cells whose content is still the list's (positive control: the churn put peers at risk)");
        var registered = RegisteredContents(c);
        var mountedFailures = new List<string>();
        for (var turn = 0; turn < 10; turn++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            foreach (var content in registered)
                if (WalkUp(content) is { } failure) mountedFailures.Add($"turn {turn}: {failure}");
            await c.Settle(50);
        }
        Note($"while mounted: {registered.Count} registered cells, {registered.Count(v => v.Window is null)} outside the window, {mountedFailures.Count} walks failed");
        Check(mountedFailures.Count == 0, $"no walk up from a mounted list's cell reaches a cell that can't be marshaled: {mountedFailures.FirstOrDefault()}");

        c.Unmount();
        var stillIn = contents.Count(v => v.Superview is not null);
        Check(stillIn == 0, $"the unmount took every held content out of its cell: {stillIn} of {contents.Count} still in one");
        var (dead, failures, turns) = await ReleaseAndWalk(c, contents, cells);
        Note($"after {turns} collections: {dead}/{cells.Count} cell peers collected, {failures.Count} walks failed");
        foreach (var f in failures.Distinct().Take(4)) Note("  " + f);
        Check(dead == cells.Count, $"every released cell's managed peer was collected while its content lived (the premise): {dead}/{cells.Count}");
        Check(failures.Count == 0, $"no walk up from a released list's content reaches a cell that can't be marshaled: {failures.FirstOrDefault()}");
        GC.KeepAlive(contents);
#else
        await Task.CompletedTask;
        throw new SkipException("only iOS and Mac Catalyst's cells are native objects with managed peers");
#endif
    }

    /// <summary>Plain MAUI: the same release and walk over a CollectionView whose app still holds its item content.</summary>
    private static async Task ReleasedContentNative(FixtureContext c)
    {
#if IOS || MACCATALYST
        var list = new MauiCollectionView
        {
            ItemsSource = Enumerable.Range(0, 60).Select(i => $"cell {i}").ToList(),
            ItemTemplate = new DataTemplate(() =>
            {
                var label = new MauiLabel { TextColor = MColors.Black, HeightRequest = 40 };
                label.SetBinding(MauiLabel.TextProperty, ".");
                return new ContentView { Content = label };
            }),
            Header = new MauiLabel { Text = "cell header", HeightRequest = 40 },
            HeightRequest = 400,
        };
        c.ShowNative(list);
        await c.WaitFor(() => c.TryFind<IView>(v => v is ILabel { Text: "cell 0" } && v.Handler is not null) is not null, "cell 0");
        await c.Settle(300);
        list.ScrollTo(30, position: ScrollToPosition.Start, animate: false);
        await c.Settle(300);
        var (contents, cells) = CellContents(c);
        Check(cells.Count >= 5, $"the list realized its cells (positive control): {cells.Count}");

        // Removed and disconnected, as MAUI does for a popped page's content (and Reactor for an unmounted list).
        c.ShowNative(new MauiLabel { Text = "released" });
        list.DisconnectHandlers();
        list = null!;
        var (dead, failures, turns) = await ReleaseAndWalk(c, contents, cells);
        Note($"plain MAUI: held {contents.Count} contents in {cells.Count} cells; after {turns} collections {dead} cell peers collected, " +
            $"{failures.Count} walks failed to marshal the cell");
        foreach (var f in failures.Distinct().Take(4)) Note("  " + f);
        Check(dead > 0, $"cell peers were collected while their content lived (instrument): {dead}");
        GC.KeepAlive(contents);
#else
        await Task.CompletedTask;
        throw new SkipException("only iOS and Mac Catalyst's cells are native objects with managed peers");
#endif
    }

    /// <summary>
    /// Plain MAUI, the nested fixture's removal step: an outer CollectionView whose rows hold an inner CollectionView with a
    /// header (and an empty view on odd rows); each inner list is then removed from its row and, once unloaded,
    /// disconnected, as Reactor does with a removed view. Run first in a fresh app (run.sh, filter on this name): the
    /// nested fixture's NullReferenceException in StructuredItemsViewController2.InvalidateLayoutIfItemsMeasureChanged
    /// (a layout pass over an inner list being removed) either happens here too, MAUI's alone, or it doesn't.
    /// </summary>
    private static async Task NestedListsNative(FixtureContext c)
    {
#if IOS || MACCATALYST
        var inners = new List<(VerticalStackLayout Row, MauiCollectionView Inner)>();
        var outer = new MauiCollectionView
        {
            ItemsSource = Enumerable.Range(0, 40).ToList(),
            ItemTemplate = new DataTemplate(() =>
            {
                var label = new MauiLabel { TextColor = MColors.Black, HeightRequest = 30 };
                label.SetBinding(MauiLabel.TextProperty, new Binding(".", stringFormat: "outer {0}"));
                var inner = new MauiCollectionView
                {
                    HeightRequest = 80,
                    Header = new MauiLabel { Text = "head", TextColor = MColors.Black, HeightRequest = 24 },
                    EmptyView = new MauiLabel { Text = "empty", TextColor = MColors.Black },
                    ItemTemplate = new DataTemplate(() =>
                    {
                        var innerLabel = new MauiLabel { TextColor = MColors.Black, HeightRequest = 24 };
                        innerLabel.SetBinding(MauiLabel.TextProperty, ".");
                        return innerLabel;
                    }),
                };
                var row = new VerticalStackLayout { HeightRequest = 120, Children = { label, inner } };
                row.BindingContextChanged += (_, _) =>
                {
                    if (row.BindingContext is int i) inner.ItemsSource = i % 2 == 0 ? new[] { $"inner {i}a", $"inner {i}b" } : Array.Empty<string>();
                };
                inners.Add((row, inner));
                return row;
            }),
            HeightRequest = 480,
        };
        c.ShowNative(new VerticalStackLayout { Padding = 10, Children = { outer } });
        await c.WaitFor(() => c.TryFind<IView>(v => v is ILabel { Text: "outer 0" } && v.Handler is not null) is not null, "outer 0");
        await c.Settle(500);
        Check(inners.Count > 0, $"the rows realized their inner lists (positive control): {inners.Count}");
        foreach (var (row, inner) in inners.ToList())
        {
            if (inner.IsLoaded)
            {
                void OnUnloaded(object? sender, EventArgs e)
                {
                    inner.Unloaded -= OnUnloaded;
                    inner.DisconnectHandlers();
                }
                inner.Unloaded += OnUnloaded;
            }
            row.Remove(inner);
            if (!inner.IsLoaded && inner.Handler is not null) inner.DisconnectHandlers();
        }
        await c.Settle(1500);
        // What this shows is bounded: `inners` keeps every removed list reachable, so MAUI's controller never loses its view
        // here. It characterizes removal and disconnect in plain MAUI, not a collection before the commit: that case is
        // Reactor's (nothing keeps a released view), and the nested fixture's forced collections cover it (PR #43 review, L5).
        Note($"plain MAUI: {inners.Count} inner lists removed and disconnected, each still referenced; no managed exception reached Objective-C (it would have ended the app)");
        GC.KeepAlive(inners);
#else
        await Task.CompletedTask;
        throw new SkipException("the items handlers' second generation is iOS and Mac Catalyst's");
#endif
    }

    /// <summary>
    /// Plain MAUI: a CollectionView with a header and no footer whose cells change size after they were laid out (what
    /// an item's asynchronous render does). MAUI's StructuredItemsViewController2.ViewWillLayoutSubviews then runs
    /// InvalidateLayoutIfItemsMeasureChanged, which iterates UIKit's visible supplementary views of both kinds; the probe
    /// records whether UIKit answers null for the kind the list has none of (the nested fixture's NullReferenceException).
    /// </summary>
    private static async Task HeaderOnlyMeasureChange(FixtureContext c)
    {
#if IOS || MACCATALYST
        var items = new System.Collections.ObjectModel.ObservableCollection<string>(Enumerable.Range(0, 12).Select(i => $"item {i}"));
        var labels = new List<MauiLabel>();
        var list = new MauiCollectionView
        {
            ItemsSource = items,
            Header = new MauiLabel { Text = "head", TextColor = MColors.Black, HeightRequest = 24 },
            ItemTemplate = new DataTemplate(() =>
            {
                var label = new MauiLabel { TextColor = MColors.Black };
                label.SetBinding(MauiLabel.TextProperty, ".");
                labels.Add(label);
                return label;
            }),
            HeightRequest = 400,
        };
        c.ShowNative(new VerticalStackLayout { Padding = 10, Children = { list } });
        await c.WaitFor(() => c.TryFind<IView>(v => v is ILabel { Text: "item 0" } && v.Handler is not null) is not null, "item 0");
        await c.Settle(300);
        var native = (list.Handler as IPlatformViewHandler)?.PlatformView as UIKit.UIView;
        UIKit.UICollectionView? collection = native as UIKit.UICollectionView;
        for (var look = native; collection is null && look is not null; look = look.Subviews.FirstOrDefault()) collection = look as UIKit.UICollectionView;
        Check(collection is not null, "the list's native collection view (instrument)");
        var footers = collection!.GetVisibleSupplementaryViews(UIKit.UICollectionElementKindSectionKey.Footer);
        var headers = collection.GetVisibleSupplementaryViews(UIKit.UICollectionElementKindSectionKey.Header);
        Note($"plain MAUI: visible supplementary views: headers {(headers is null ? "null" : headers.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))}, footers {(footers is null ? "null" : footers.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))}");
        // Every realized cell grows after it was laid out.
        foreach (var label in labels.ToList()) label.Text += "\nand a second line\nand a third";
        await c.Settle(1500);
        Note("plain MAUI: the cells grew after their layout; no managed exception reached Objective-C (it would have ended the app)");
#else
        await Task.CompletedTask;
        throw new SkipException("the items handlers' second generation is iOS and Mac Catalyst's");
#endif
    }

    /// <summary>
    /// Plain MAUI: a CollectionView with a header whose handler is disconnected while its native is still in a layout that
    /// is then laid out (the disconnect doesn't take the native out; the nested fixture's removed rows are laid out after
    /// their disconnect). StructuredItemsViewController2.ViewWillLayoutSubviews reads its ItemsView, which the disconnect
    /// cleared. With the test host's marshal handler, a NullReferenceException there ends the app (run.sh: a crash).
    /// </summary>
    private static async Task LayoutAfterDisconnect(FixtureContext c)
    {
#if IOS || MACCATALYST
        var list = new MauiCollectionView
        {
            ItemsSource = Enumerable.Range(0, 12).Select(i => $"item {i}").ToList(),
            Header = new MauiLabel { Text = "head", TextColor = MColors.Black, HeightRequest = 24 },
            ItemTemplate = new DataTemplate(() =>
            {
                var label = new MauiLabel { TextColor = MColors.Black };
                label.SetBinding(MauiLabel.TextProperty, ".");
                return label;
            }),
            HeightRequest = 300,
        };
        var row = new VerticalStackLayout { Children = { new MauiLabel { Text = "row" }, list } };
        c.ShowNative(new VerticalStackLayout { Padding = 10, Children = { row } });
        await c.WaitFor(() => c.TryFind<IView>(v => v is ILabel { Text: "item 0" } && v.Handler is not null) is not null, "item 0");
        await c.Settle(300);
        var rowNative = (UIKit.UIView)((IPlatformViewHandler)row.Handler!).PlatformView!;
        var listNative = (UIKit.UIView)((IPlatformViewHandler)list.Handler!).PlatformView!;
        // A cell's measure invalidated (MAUI's NeedsCellLayout), then the list disconnected with its native still in the row.
        foreach (var label in c.FindAll<IView>(v => v is ILabel { Text: { } t } && t.StartsWith("item ", StringComparison.Ordinal)).OfType<MauiLabel>()) label.Text += "\nsecond line";
        list.DisconnectHandlers();
        Note($"plain MAUI: the list disconnected; its native still in the row: {listNative.Superview is not null}");
        listNative.SetNeedsLayout();
        rowNative.SetNeedsLayout();
        rowNative.LayoutIfNeeded();
        await c.Settle(500);
        Note("plain MAUI: the row laid out after the list's disconnect; no managed exception reached Objective-C (it would have ended the app)");
#else
        await Task.CompletedTask;
        throw new SkipException("the items handlers' second generation is iOS and Mac Catalyst's");
#endif
    }

#if IOS || MACCATALYST
    /// <summary>
    /// Each realized cell's content (the view in the cell's content view: the one whose layout pass the hang's stack
    /// shows, which the native cell keeps alive while it holds it), and weak references to the cells' managed peers.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (List<UIKit.UIView> Contents, List<WeakReference> Cells) CellContents(FixtureContext c)
    {
        var contents = new Dictionary<nint, UIKit.UIView>();
        var cells = new Dictionary<nint, WeakReference>();
        foreach (var label in c.FindAll<IView>(v => v is ILabel { Text: { } t } && t.StartsWith("cell ", StringComparison.Ordinal) && v.Handler?.PlatformView is UIKit.UIView))
        {
            UIKit.UIView? content = null, below = (UIKit.UIView)label.Handler!.PlatformView!, up = below.Superview;
            while (up is not null and not UIKit.UICollectionViewCell)
            {
                content = below;
                below = up;
                up = up.Superview;
            }
            if (up is not UIKit.UICollectionViewCell cell || content is null) continue;
            contents.TryAdd(content.Handle, content);
            cells.TryAdd(cell.Handle, new WeakReference(cell));
        }
        return ([.. contents.Values], [.. cells.Values]);
    }

    /// <summary>The outer list's native collection view: the one whose cells hold the "outer" rows.</summary>
    private static UIKit.UICollectionView OuterList(FixtureContext c)
    {
        var label = (UIKit.UIView)c.Find<IView>(v => v is ILabel { Text: "outer 0" } && v.Handler?.PlatformView is UIKit.UIView).Handler!.PlatformView!;
        for (var up = label.Superview; up is not null; up = up.Superview)
            if (up is UIKit.UICollectionView list) return list;
        throw new CheckFailedException("the outer row isn't in a collection view");
    }

    /// <summary>Visible cells of <paramref name="list"/> whose content view holds nothing: a row whose content was taken out.</summary>
    private static int BlankRows(UIKit.UICollectionView list) => list.VisibleCells.Count(cell => cell.ContentView.Subviews.Length == 0);

    /// <summary>The native views of every cell the list's host registered, on screen or not.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<UIKit.UIView> RegisteredContents(FixtureContext c) =>
        [.. c.Find<Microsoft.UI.Reactor.Maui.Handlers.ReactorCollectionView>().Host.Cells.Select(cell => cell.Handler?.PlatformView).OfType<UIKit.UIView>()];

    /// <summary>
    /// Collects once per turn until every cell's peer is gone, walking up from each content right after each collection:
    /// a peer collected while its native cell lives has its native release queued for a later turn, so this walk is in
    /// the window a layout pass at the turn's end would be.
    /// </summary>
    private static async Task<(int Dead, List<string> Failures, int Turns)> ReleaseAndWalk(FixtureContext c, List<UIKit.UIView> contents, List<WeakReference> cells)
    {
        var failures = new List<string>();
        var turn = 0;
        for (; turn < 200; turn++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            foreach (var content in contents)
                if (WalkUp(content) is { } failure) failures.Add($"turn {turn}: {failure}");
            if (cells.All(w => !w.IsAlive)) break;
            await c.Settle(50);
        }
        return (cells.Count(w => !w.IsAlive), failures, turn + 1);
    }

    private static string? WalkUp(UIKit.UIView view)
    {
        try
        {
            for (var up = view.Superview; up is not null; up = up.Superview) { }
            return null;
        }
        catch (Exception error)
        {
            return $"{error.GetType().Name}: {error.Message.Split('\n')[0][..Math.Min(220, error.Message.Split('\n')[0].Length)]}";
        }
    }
#endif
}
