using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using FakeEndpoint = Microsoft.UI.Reactor.Maui.Tests.RecordingInteractionPort.FakeEndpoint;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 906 §7.6, headless: the keyboard order (KA1, KA3–KA6, KO2–KO8).</summary>
public sealed class TabOrderTests : IDisposable
{
    private readonly RecordingInteractionPort _port = new() { Links = true };

    public TabOrderTests()
    {
        InteractionPort.Override = _port;
        Desktop.ResetForTests();
        TabOrder.ResetForTests();
    }

    public void Dispose()
    {
        InteractionPort.Override = null;
        Desktop.ResetForTests();
        TabOrder.ResetForTests();
    }

    private static EntryElement E(string name) => Entry(name).WithKey(name);

    private (TestHost Host, Page Page) Show(params Element?[] children)
    {
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Page("p", VStack(children)));
        host.Scheduler.Drain();
        return (host, (Page)host.RootView!);
    }

    private static void Render(TestHost host, params Element?[] children)
    {
        host.Render(Page("p", VStack(children)));
        host.Scheduler.Drain();
    }

    private static string[] Order(Page page) => [.. TabOrder.OrderOf(page)!.Candidates.Select(e => ((FakeEndpoint)e.Endpoint).Name)];

    private FakeEndpoint Native(Page page, string name)
    {
        Prime(page);
        return _port.Endpoints.Values.Last(e => e.Name == name);
    }

    /// <summary>Creates the endpoints of every entry on the page (a page that owns no order never asks for them).</summary>
    private void Prime(IVisualTreeElement element)
    {
        if (element is IView view) _port.FocusEndpoint(view);
        foreach (var child in element.GetVisualChildren()) Prime(child);
    }

    /// <summary>The cycle as Android follows it: from each endpoint, its forward link's endpoint.</summary>
    private string Cycle(string from, int steps)
    {
        var byId = _port.Endpoints.Values.Where(e => e.Id != TabOrder.NoId).ToDictionary(e => e.Id);
        var at = _port.Endpoints.Values.Last(e => e.Name == from);
        var path = new List<string> { at.Name };
        for (var i = 0; i < steps && byId.TryGetValue(at.Next, out var next); i++) path.Add((at = next).Name);
        return string.Join(" ", path);
    }

    // ── KA1: the order ──────────────────────────────────────────────────────

    [Fact]
    public void TheOrder_IsWinUIs_SetBeforeUnsetAscending_TiesInTreeOrder_ExcludedHiddenAndDisabledLeftOut()
    {
        var (host, page) = Show(E("a"), E("b").TabIndex(2), E("c").TabIndex(1), E("d"), E("e").TabIndex(1), E("x").IsTabStop(false),
            E("h").TabIndex(0).IsVisible(false), E("g").TabIndex(0).IsEnabled(false));
        Assert.Equal(["c", "e", "b", "a", "d"], Order(page));
        Assert.Equal(TabOrder.NoId, Native(page, "x").Next);
    }

    [Fact]
    public void APageWithoutDeclarations_OwnsNoOrder_AndNothingIsWritten()
    {
        var (_, page) = Show(E("a"), E("b"));
        Assert.True(TabOrder.OrderOf(page) is null or { Owned: false });
        Assert.Equal(0, TabOrder.Writes);
        Assert.All(_port.Endpoints.Values, e => Assert.Equal(TabOrder.NoId, e.Next));
    }

    // ── KO3: the cycle over included views, excluded views neutralized ──────

    [Fact]
    public void EachCandidate_HasOneNextAndOnePredecessor_TheLastWraps_AndNoExcludedViewIsNamedOrGivenANext()
    {
        var (_, page) = Show(E("a").TabIndex(3), E("b").TabIndex(1), E("x").IsTabStop(false), E("c").TabIndex(2));
        Assert.Equal("b c a b", Cycle("b", 3));
        var candidates = _port.Endpoints.Values.Where(e => e.Name != "x").ToList();
        foreach (var c in candidates) Assert.Single(candidates, p => p.Next == c.Id);
        var x = Native(page, "x");
        Assert.Equal(TabOrder.NoId, x.Next);
        Assert.DoesNotContain(_port.Endpoints.Values, e => x.Id != TabOrder.NoId && e.Next == x.Id);
    }

    [Fact]
    public void ANonDefaultOriginalLink_IsNeutralizedWhileOwned_AndRestoredToItsNativeOnlyOnFinalRelease()
    {
        // x's own link names a candidate before Reactor owns the page (e3 → e1, I20f).
        var (host, page) = Show(E("a"), E("x"));
        var a = Native(page, "a");
        var x = Native(page, "x");
        a.Id = 7;
        x.Next = 7;
        Render(host, E("a").TabIndex(1), E("b"), E("x").IsTabStop(false));
        Assert.Equal(TabOrder.NoId, x.Next);
        Assert.Single(_port.Endpoints.Values, e => e.Next == a.Id); // one predecessor: b
        // Excluded → included → excluded: still owned, the original never comes back meanwhile.
        Render(host, E("a").TabIndex(1), E("b"), E("x"));
        Assert.Single(_port.Endpoints.Values, e => e.Next == a.Id); // x is a's one predecessor now (the cycle's wrap)
        Render(host, E("a").TabIndex(1), E("b"), E("x").IsTabStop(false));
        Assert.Equal(TabOrder.NoId, x.Next);
        // The page's last declaration goes: every recorded original back, to its own native.
        Render(host, E("a"), E("b"), E("x"));
        Assert.Equal(7, x.Next);
        Assert.Equal(TabOrder.NoId, a.Next);
        Assert.Equal(TabOrder.NoId, Native(page, "b").Next);
    }

    [Fact]
    public void AnUnmountedView_GetsItsOriginalBack_ToTheRecordedNative_AndItsNeighboursRelink()
    {
        var (host, page) = Show(E("a").TabIndex(1), E("b"), E("c"));
        var b = Native(page, "b");
        Assert.Equal("a b c a", Cycle("a", 3));
        Render(host, E("a").TabIndex(1), E("c"));
        Assert.Equal(TabOrder.NoId, b.Next);
        Assert.Equal("a c a", Cycle("a", 2));
    }

    [Fact]
    public void ANativeReplaced_TheOldGetsItsOriginal_TheNewIsRecordedAndLinked()
    {
        var (host, page) = Show(E("a").TabIndex(1), E("b"));
        var view = _port.Endpoints.Single(p => p.Value.Name == "b").Key;
        var old = _port.Endpoints[view];
        var replacement = new FakeEndpoint("b") { Next = 55 };
        _port.Endpoints[view] = replacement;
        Render(host, E("a").TabIndex(1), E("b").TabIndex(5));
        Assert.Equal(TabOrder.NoId, old.Next);
        Assert.NotEqual(55, replacement.Next);
        Render(host, E("a"), E("b"));
        Assert.Equal(55, replacement.Next);
    }

    [Fact]
    public void AnEndpointThatComesAfterTheRender_IsLinkedWhenItsHandlerComes_AndTheWatchesEndWithTheOrder()
    {
        // Android creates a page's handlers after the commit: the first recompute sees no endpoint for "b".
        _port.Unmaterialized.Add("b");
        var (host, page) = Show(E("a").TabIndex(2), E("b").TabIndex(1), E("c").TabIndex(3));
        Assert.Equal(["a", "c"], Order(page));
        Assert.Equal("a c a", Cycle("a", 2));
        var b = page.GetVisualTreeDescendants().OfType<Microsoft.Maui.Controls.Entry>().Single(e => e.Text == "b");
        _port.Unmaterialized.Remove("b");
        _port.EndpointWatches[b]();
        host.Scheduler.Drain();
        Assert.Equal(["b", "a", "c"], Order(page));
        Assert.Equal("b a c b", Cycle("b", 3));
        // The last declaration goes: the order is released and nothing is watched any more.
        Assert.NotEmpty(_port.EndpointWatches);
        Render(host, E("a"), E("b"), E("c"));
        Assert.Empty(_port.EndpointWatches);
    }

    [Fact]
    public void H4_APageTheHostDoesntServe_KeepsItsOwnLinks_NothingWritten_AndLosingTheHostRestoresThem()
    {
        _port.Hosted = false;
        var (host, page) = Show(E("a").TabIndex(2), E("b").TabIndex(1), E("c"));
        var a = Native(page, "a");
        a.Next = 77;
        TabOrder.Writes = 0;
        host.Render(Page("p", VStack(E("a").TabIndex(3), E("b").TabIndex(1), E("c"))));
        host.Scheduler.Drain();
        Assert.Equal(0, TabOrder.Writes);
        Assert.Equal(77, a.Next);
        // Positive control: served, the order is written.
        _port.Hosted = true;
        Render(host, E("a").TabIndex(2), E("b").TabIndex(1), E("c"));
        Assert.NotEqual(77, a.Next);
        Assert.True(TabOrder.Writes > 0);
        // Served no more: the originals come back.
        _port.Hosted = false;
        Render(host, E("a").TabIndex(3), E("b").TabIndex(1), E("c"));
        Assert.Equal(77, a.Next);
    }

    [Fact]
    public void V2_APageHandlerSwappedWithoutARender_RestoresTheOriginals_ThroughMauisOwnEvent()
    {
        _port.Hosted = false;
        var (host, page) = Show(E("a").TabIndex(2), E("b").TabIndex(1), E("c"));
        var a = Native(page, "a");
        a.Next = 77;
        _port.Hosted = true;
        page.Handler = new StubViewHandler();
        host.Scheduler.Drain();
        Assert.NotEqual(77, a.Next); // positive control: hosted, the order is written
        // The page's handler is swapped for one Reactor doesn't serve; MAUI raises HandlerChanged; no render follows.
        _port.Hosted = false;
        page.Handler = new StubViewHandler();
        host.Scheduler.Drain();
        Assert.Equal(77, a.Next);
    }

    [Fact]
    public void V2_AHostedPageWhoseHandlerGoes_LostItsHost_ButOneNotYetMaterializedIsPending()
    {
        // Not yet materialized (no handler from the start, as on Android before its handlers): hosted, written.
        _port.Hosted = false;
        var (host, page) = Show(E("a").TabIndex(2), E("b").TabIndex(1), E("c"));
        var a = Native(page, "a");
        a.Next = 77;
        _port.Hosted = true;
        Render(host, E("a").TabIndex(2), E("b").TabIndex(1), E("c"));
        Assert.Null(page.Handler);
        Assert.NotEqual(77, a.Next);
        // Materialized, then detached (the port still answers "hosted" for a null handler, as Android's does): lost.
        page.Handler = new StubViewHandler();
        host.Scheduler.Drain();
        Assert.NotEqual(77, a.Next);
        page.Handler = null;
        host.Scheduler.Drain();
        Assert.Equal(77, a.Next);
    }

    /// <summary>Android's ⇧Tab: the endpoint whose forward link names this one's id (exactly one, or it is ambiguous).</summary>
    private string Back(string from, int steps)
    {
        var at = _port.Endpoints.Values.Last(e => e.Name == from);
        var path = new List<string> { at.Name };
        for (var i = 0; i < steps; i++)
        {
            var id = at.Id;
            var before = _port.Endpoints.Values.Where(e => e.Next == id && id != TabOrder.NoId).ToList();
            if (before.Count != 1) { path.Add($"({before.Count} predecessors)"); break; }
            path.Add((at = before[0]).Name);
        }
        return string.Join(" ", path);
    }

    [Fact]
    public void V1_TwoSearchEditorsSharingAnId_GetUniqueIdsWhileTheOrderIsOwned_AndTheirOriginalsBack()
    {
        var (host, page) = Show(E("s1").TabIndex(1), E("x").TabIndex(2), E("s2").TabIndex(3), E("y"));
        var s1 = Native(page, "s1");
        var s2 = Native(page, "s2");
        var y = Native(page, "y");
        // AppCompat's search editors: one fixed id each (search_src_text); y has the same one too, excluded below.
        const int searchSrcText = 4242;
        s1.Id = s2.Id = y.Id = searchSrcText;
        TabOrder.Renames = 0;
        Render(host, E("s1").TabIndex(1), E("x").TabIndex(2), E("s2").TabIndex(3), E("y").IsTabStop(false));
        var ids = TabOrder.OrderOf(page)!.Candidates.Select(e => ((FakeEndpoint)e.Endpoint).Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Equal(2, TabOrder.Renames); // s1, s2 (y, excluded, is no link's target and keeps its id)
        Assert.Equal(searchSrcText, y.Id);
        Assert.Equal("s1 x s2 s1 x", Cycle("s1", 4));
        Assert.Equal("s2 x s1 s2", Back("s2", 3));
        // A later recompute renames nothing again.
        Render(host, E("s1").TabIndex(1), E("x").TabIndex(2), E("s2").TabIndex(4), E("y").IsTabStop(false));
        Assert.Equal(2, TabOrder.Renames);
        // The last declaration goes: the originals come back (KO4).
        Render(host, E("s1"), E("x"), E("s2"), E("y"));
        Assert.Equal([searchSrcText, searchSrcText, searchSrcText], new[] { s1.Id, s2.Id, y.Id });
    }

    [Fact]
    public void AViewUnderAHiddenAncestor_IsNoCandidate()
    {
        var (_, page) = Show(E("a").TabIndex(1), VStack(E("b").TabIndex(2)).IsVisible(false), E("c").TabIndex(3));
        Assert.Equal(["a", "c"], Order(page));
    }

    [Fact]
    public void IsTabStopTrueAlone_DoesntOptThePageIntoReactorsOrder_ButFalseDoes()
    {
        var (host, page) = Show(E("a").IsTabStop(true), E("b"));
        Prime(page);
        Assert.False(TabOrder.OrderOf(page) is { Owned: true });
        Assert.All(_port.Endpoints.Values, e => Assert.Equal(TabOrder.NoId, e.Next));
        Render(host, E("a").IsTabStop(false), E("b"));
        Assert.True(TabOrder.OrderOf(page) is { Owned: true });
        // IsTabStop(true) alone keeps no state either (it declares nothing).
        Render(host, E("a").IsTabStop(true), E("b"));
        Assert.Null(Desktop.StateOf(_port.Endpoints.Single(p => p.Value.Name == "a").Key));
    }

    [Fact]
    public void IsTabStopTrue_OnAViewThatHasStateForAnotherReason_StillDoesntOptThePageIn()
    {
        var (_, page) = Show(E("a").IsTabStop(true).WithContextFlyout(MenuItems(MenuItem("Copy"))), E("b"));
        Prime(page);
        Assert.NotNull(Desktop.StateOf(_port.Endpoints.Single(p => p.Value.Name == "a").Key)); // the flyout's state (positive control)
        Assert.False(TabOrder.OrderOf(page) is { Owned: true });
    }

    [Fact]
    public void AChange_RelinksOnlyTheViewsWhoseNextChanged()
    {
        var names = Enumerable.Range(0, 20).Select(i => $"e{i:00}").ToArray();
        var (host, _) = Show([.. names.Select((n, i) => (Element)E(n).TabIndex(i))]);
        TabOrder.Writes = 0;
        // Swap two neighbours: e05 and e06; three links change (e04's, e05's, e06's).
        Render(host, [.. names.Select((n, i) => (Element)E(n).TabIndex(i == 5 ? 6 : i == 6 ? 5 : i))]);
        Assert.InRange(TabOrder.Writes, 1, 3);
        TabOrder.Writes = 0;
        Render(host, [.. names.Select((n, i) => (Element)E(n).TabIndex(i == 5 ? 6 : i == 6 ? 5 : i))]);
        Assert.Equal(0, TabOrder.Writes);
    }

    // ── KO4 (C3): an exiting ghost stays neutralized until its native detaches ──

    [Fact]
    public void AnExitingGhost_WithANonDefaultLink_IsNeutralizedWhileAttached_AndGetsItsOriginalAtDetachment()
    {
        using var h = new Animation.AnimationHarness();
        var port = _port;
        Element Tree(bool show, bool owned = true) => Page("p", VStack(owned ? E("a").TabIndex(1) : E("a"), show
            ? E("g").AutomationId("g").Transition(Microsoft.UI.Reactor.Animation.Transition.Fade, Microsoft.UI.Reactor.Animation.Curve.Linear(160))
            : null, E("c")));
        // Its original link names a candidate (a second predecessor if it came back while the cycle is live), set before
        // Reactor owns the page.
        h.Render(Tree(true, owned: false));
        h.Drain();
        var page = (Page)h.Host.RootView!;
        var g = Native(page, "g");
        var a = Native(page, "a");
        a.Id = 9;
        g.Next = 9;
        h.Render(Tree(true));
        h.Drain();
        Assert.NotEqual(9, g.Next);

        h.Render(Tree(false));
        h.Drain();
        Assert.True(h.NodeOf(_port.Endpoints.Single(p => p.Value == g).Key).Exiting);
        // Attached ghost: neutralized; ⇧Tab and Tab follow the cycle (one predecessor each), the ghost names nobody.
        Assert.Equal(TabOrder.NoId, g.Next);
        Assert.Equal("a c a", Cycle("a", 2));
        Assert.Single(_port.Endpoints.Values, e => e.Next == a.Id);
        // A focused ghost departs by the dispatcher (an excluded view).
        Assert.True(TabOrder.DispatchTab(page, g, shift: false));
        Assert.Equal("c", port.Focused[^1]);
        Assert.True(TabOrder.DispatchTab(page, g, shift: true));
        Assert.Equal("a", port.Focused[^1]);
        // Its isolation makes it no endpoint (Android: not focusable) while it stays attached: still neutralized.
        _port.NotEndpoints.Add("g");
        h.Render(Tree(false));
        h.Drain();
        Assert.Equal(TabOrder.NoId, g.Next);
        Assert.Equal("a c a", Cycle("a", 2));

        // Detached (the exit finished): the original goes back to that native.
        h.Run(200);
        h.Drain();
        Assert.Equal(9, g.Next);
    }

    // ── KO2: the page's dispatcher ──────────────────────────────────────────

    [Fact]
    public void TheDispatcher_DepartsOnlyAnExcludedFocusedView_ByTreePosition_BothDirections()
    {
        var (_, page) = Show(E("a").TabIndex(3), E("x").IsTabStop(false), E("b").TabIndex(1), E("c").TabIndex(2));
        var x = Native(page, "x");
        Assert.True(TabOrder.DispatchTab(page, x, shift: false));
        Assert.Equal("b", _port.Focused[^1]);
        Assert.True(TabOrder.DispatchTab(page, x, shift: true));
        Assert.Equal("a", _port.Focused[^1]);
        // An included view: the platform's search follows the links (positive control above).
        Assert.False(TabOrder.DispatchTab(page, Native(page, "a"), shift: false));
        Assert.False(TabOrder.DispatchTab(page, null, shift: false));
    }

    // ── KA3: the focus transaction (UIKit's recorded sequences, and synthetic non-Tab asks) ──

    private (TestHost Host, Page Page) ApplePage(params Element?[] children)
    {
        _port.Links = false;
        return Show(children);
    }

    [Fact]
    public void ATab_WhoseProposalIsTheOrders_Passes_ADifferentProposal_IsRefusedAndMoved()
    {
        var (_, page) = ApplePage(E("e1").TabIndex(4), E("e2").IsTabStop(false), E("e3").TabIndex(3), E("e4").TabIndex(1), E("ws").TabIndex(2), E("ed"));
        FakeEndpoint N(string n) => Native(page, n);
        Assert.True(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, N("e4"), N("ws")));
        Assert.False(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, N("ws"), N("ed")));
        // UIKit re-asks the refused Next, then retries with First (I19a): refused, nothing new posted.
        Assert.False(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, N("ws"), N("ed")));
        Assert.False(TabOrder.ShouldUpdateFocus(page, FocusHeading.First, N("ws"), N("e1")));
        var move = Assert.Single(_port.FocusMoves);
        // UIKit asks about Reactor's own becomeFirstResponder (the echo): it passes and posts nothing.
        var echo = new List<bool>();
        _port.OnBecome = endpoint => echo.Add(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, N("ws"), N("ed")));
        move();
        Assert.Equal(["e3"], _port.Focused);
        Assert.Equal([true], echo);
        Assert.Single(_port.FocusMoves);
        Assert.False(TabOrder.OrderOf(page)!.Pending);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(0)]
    public void ANonTabAsk_Passes_EvenWhereTheOrderWouldChooseOtherwise(int headingValue)
    {
        var heading = (FocusHeading)headingValue;
        // The order b a c: from a, Next is c; UIKit proposes b.
        var (_, page) = ApplePage(E("a").TabIndex(2), E("b").TabIndex(1), E("c").TabIndex(3));
        Assert.True(TabOrder.ShouldUpdateFocus(page, heading, Native(page, "a"), Native(page, "b")));
        Assert.True(TabOrder.ShouldUpdateFocus(page, heading, null, Native(page, "a")));
        Assert.Empty(_port.FocusMoves);
        // Positive control: the same ask under Next is refused and moved.
        Assert.False(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, Native(page, "a"), Native(page, "b")));
        Assert.Single(_port.FocusMoves);
    }

    [Fact]
    public void AnAskFromOffThePage_OrWithNoPrevious_Passes()
    {
        var (_, page) = ApplePage(E("a").TabIndex(2), E("b").TabIndex(1));
        Assert.True(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, new FakeEndpoint("elsewhere"), Native(page, "a")));
        Assert.True(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, null, Native(page, "a")));
        Assert.Empty(_port.FocusMoves);
    }

    [Fact]
    public void ASupersededMove_DoesNothing_AMoveWhosePageIsntCurrent_IsDropped()
    {
        var (_, page) = ApplePage(E("a").TabIndex(1), E("b").TabIndex(2), E("c").TabIndex(3));
        Assert.False(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, Native(page, "a"), Native(page, "c")));
        var first = _port.FocusMoves[0];
        // A later decision supersedes it (the keystroke's pending flag cleared: the next key's ask).
        TabOrder.OrderOf(page)!.Pending = false;
        Assert.False(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, Native(page, "a"), Native(page, "c")));
        first();
        Assert.Empty(_port.Focused);
        _port.FocusMoves[^1]();
        Assert.Equal(["b"], _port.Focused);
        _port.Focused.Clear();

        Assert.False(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, Native(page, "a"), Native(page, "c")));
        _port.PageCurrent = false;
        _port.FocusMoves[^1]();
        Assert.Empty(_port.Focused);
        _port.PageCurrent = true;
        Assert.False(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, Native(page, "a"), Native(page, "c")));
        _port.FocusMoves[^1]();
        Assert.Equal(["b"], _port.Focused); // positive control after the dropped move
    }

    [Fact]
    public void AMoveWhoseTargetStoppedBeingACandidate_Recomputes_AndANonCandidateIsNeverTargeted()
    {
        var (host, page) = ApplePage(E("a").TabIndex(1), E("b").TabIndex(2), E("c").TabIndex(3));
        Assert.False(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, Native(page, "a"), Native(page, "c")));
        Render(host, E("a").TabIndex(1), E("c").TabIndex(3));
        _port.FocusMoves[^1]();
        Assert.Equal(["c"], _port.Focused);
        // KA5: a candidate that can't take focus now is skipped.
        Native(page, "c").CanFocus = false;
        Render(host, E("a").TabIndex(1), E("b").TabIndex(2), E("c").TabIndex(3));
        Assert.False(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, Native(page, "b"), Native(page, "b")));
        _port.FocusMoves[^1]();
        Assert.Equal("a", _port.Focused[^1]);
    }

    [Fact]
    public void FromAnExcludedView_TabAndShiftTab_GoByTreePosition()
    {
        var (_, page) = ApplePage(E("a").TabIndex(3), E("x").IsTabStop(false), E("b").TabIndex(1));
        Assert.False(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, Native(page, "x"), Native(page, "a")));
        _port.FocusMoves[^1]();
        Assert.Equal("b", _port.Focused[^1]);
        Assert.False(TabOrder.ShouldUpdateFocus(page, FocusHeading.Previous, Native(page, "x"), Native(page, "b")));
        _port.FocusMoves[^1]();
        Assert.Equal("a", _port.Focused[^1]);
    }

    [Fact]
    public void OniOS_AHostThatOnlyAppearsDuringTheAsk_DecidesNothing_WhileOneThatWasThereAtTheRecomputeDoes()
    {
        // The iPad without Full Keyboard Access: no focus system at the recompute, a transient one during the Tab's update.
        _port.AskReliable = false;
        _port.Hosted = false;
        var diagnostics = new List<string>();
        TabOrder.Diagnostic = diagnostics.Add;
        var (host, page) = ApplePage(E("a").TabIndex(2), E("b").TabIndex(1), E("c").TabIndex(3));
        _port.Hosted = true;
        Assert.True(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, Native(page, "b"), Native(page, "c")));
        Assert.Empty(_port.FocusMoves);
        Assert.Single(diagnostics);
        // Positive control: hosted at a recompute too (Full Keyboard Access on), the same ask is decided (refused, moved).
        host.Render(Page("p", VStack(E("a").TabIndex(2), E("b").TabIndex(1), E("c").TabIndex(4))));
        host.Scheduler.Drain();
        Assert.False(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, Native(page, "b"), Native(page, "c")));
        Assert.Single(_port.FocusMoves);
    }

    [Fact]
    public void WithoutAHost_ThePlatformsOrderStands_AndOneDiagnosticSaysSo()
    {
        _port.Hosted = false;
        var diagnostics = new List<string>();
        TabOrder.Diagnostic = diagnostics.Add;
        var (_, page) = ApplePage(E("a").TabIndex(2), E("b").TabIndex(1));
        Assert.True(TabOrder.ShouldUpdateFocus(page, FocusHeading.Next, Native(page, "b"), Native(page, "b")));
        Assert.Empty(_port.FocusMoves);
        Assert.Single(diagnostics);
    }
}
