using Microsoft.UI.Reactor.Maui.Animation;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests.Animation;

/// <summary>A component that exits: counts its effect's cleanups and renders, keeps a ref, and renders what the test asks.</summary>
public sealed class Leaver : Component<Func<Element>>
{
    public static int Cleanups;
    public static int Renders;
    public static Action? Bump;
    public static Microsoft.UI.Reactor.Input.ElementRef<IView>? LastRef;
    public static bool ThrowOnCleanup;

    public override Element Render()
    {
        Renders++;
        var (n, setN) = UseState(0);
        Bump = () => setN(n + 1);
        var reference = UseElementRef<IView>();
        LastRef = reference;
        UseEffect(() => () =>
        {
            Cleanups++;
            if (ThrowOnCleanup) throw new InvalidOperationException("cleanup failed");
        }, Array.Empty<object>());
        var element = Props();
        return element is LabelElement label ? label.Ref(reference) : element;
    }

    public static void Reset()
    {
        Cleanups = 0;
        Renders = 0;
        Bump = null;
        LastRef = null;
        ThrowOnCleanup = false;
    }
}

/// <summary>Spec 071 §3.7, headless: exits, the Exiting state and finalization (§3.4.5).</summary>
[Collection(nameof(AnimationState))]
public sealed class AnimationExitTests
{
    private static LabelElement Fading(string id, int ms = 160) =>
        Label(id).AutomationId(id).Transition(Transition.Fade, Curve.Linear(ms));

    private static Element Parent(bool show, Func<Element>? child = null, string? key = null) =>
        VStack(Label("a").AutomationId("a"), show ? Component<Leaver, Func<Element>>(child ?? (() => Fading("x"))).WithKey(key ?? "x") : null, Label("b").AutomationId("b"));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnExit_DefersCleanup_UntilFinalization(bool direct)
    {
        Leaver.Reset();
        using var h = new AnimationHarness(direct);
        h.Render(Parent(true));
        var x = h.Find<IView>("x");
        var node = h.NodeOf(x);
        h.Render(Parent(false));
        // Exit start: still mounted, its cleanup not run, its ref still names the view, still in the native list.
        Assert.True(node.Exiting);
        Assert.False(node.Unmounted);
        Assert.Equal(0, Leaver.Cleanups);
        Assert.Same(x, Leaver.LastRef!.Current);
        Assert.Contains(x, h.FindAll());
        h.Run(176);
        Assert.True(node.Unmounted);
        Assert.Equal(1, Leaver.Cleanups);
        Assert.Null(Leaver.LastRef!.Current);
        Assert.DoesNotContain(x, h.FindAll());
        Assert.Equal(0, h.Host.Root.GhostCount);
    }

    [Fact]
    public void AGhost_TakesNoReconciliation_NoState_NoProvider_NoThemePass()
    {
        Leaver.Reset();
        var source = ThemeSource.ForTests(AppTheme.Light);
        var context = new Context<int>(0);
        try
        {
            using var h = new AnimationHarness();
            Element Tree(bool show, int value) => context.Provide(value, VStack(Label("a").AutomationId("a").Opacity(value == 0 ? 1 : 0.9),
                show ? Component<Leaver, Func<Element>>(() => Label("x").AutomationId("x").Themed(LookProperties.Text.TextColor, Colors.Red, Colors.Blue)
                    .Transition(Transition.Fade, Curve.Linear(160))).WithKey("x") : null));
            h.Render(Tree(true, 0));
            var x = (VisualElement)h.Find<IView>("x");
            h.Render(Tree(false, 0));
            var renders = Leaver.Renders;
            h.Writes.Clear();
            var patched = 0;
            Look.PatchWritten = (target, _) => { if (ReferenceEquals(target, x)) patched++; };
            h.Render(Tree(false, 1));
            Leaver.Bump!();
            h.Drain();
            source.Announce(AppTheme.Dark);
            h.Drain();
            Assert.Equal(renders, Leaver.Renders);
            Assert.Equal(0, patched);
            Assert.Equal(0, h.Writes.Count(w => ReferenceEquals(w.View, x) && w.Source == "handler"));
            // Positive control: a live sibling did take the provider's change.
            Assert.Equal(0.9, h.Find<IView>("a").Opacity, 9);
        }
        finally
        {
            Look.PatchWritten = null;
            ThemeSource.ForTests(AppTheme.Light);
        }
    }

    [Fact]
    public void AWrapperWithSeveralRoots_DetachesItsPlainRootAtOnce_AndFinalizesAfterTheLaterExit()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        Element Group3() => Group(Label("p").AutomationId("p"), Fading("x1", 96), Fading("x2", 192));
        h.Render(Parent(true, Group3));
        var (p, x1, x2) = (h.Find<IView>("p"), h.Find<IView>("x1"), h.Find<IView>("x2"));
        h.Render(Parent(false, Group3));
        var shown = h.FindAll().ToList();
        Assert.DoesNotContain(p, shown);
        Assert.Contains(x1, shown);
        Assert.Contains(x2, shown);
        h.Run(112);
        Assert.DoesNotContain(x1, h.FindAll());
        Assert.Contains(x2, h.FindAll());
        Assert.Equal(0, Leaver.Cleanups);
        h.Run(112);
        Assert.Equal(1, Leaver.Cleanups);
        Assert.Equal(0, h.Host.Root.GhostCount);
    }

    // C3: removing a wrapper while one of its children is already exiting leaves that ghost to its own exit (E10: it is
    // owned already); the wrapper's exit doesn't supersede it or count its settlement.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RemovingAWrapper_LetsAnAlreadyExitingChildFinishItsOwnExit(bool direct)
    {
        Leaver.Reset();
        using var h = new AnimationHarness(direct);
        var showX2 = true;
        Element Group2() => Group(Fading("x1", 320), showX2 ? Fading("x2", 320) : null);
        h.Render(Parent(true, Group2));
        h.Run(336);
        var x2 = h.Find<IView>("x2");
        showX2 = false;
        Leaver.Bump!();
        h.Drain();
        Assert.Contains(x2, h.FindAll());
        h.Run(160);
        var half = x2.Opacity;
        Assert.True(half is > 0.3 and < 0.7, $"x2 at {half} after 160 ms of its own exit; ghosts {h.Host.Root.GhostCount}");
        h.Render(Parent(false, Group2));
        h.Run(32);
        Assert.Contains(x2, h.FindAll());
        Assert.True(x2.Opacity < half && x2.Opacity > 0.2, $"the half-faded ghost jumped to {x2.Opacity}");
        h.Run(160);
        Assert.DoesNotContain(x2, h.FindAll());
        Assert.Contains(h.Find<IView>("x1"), h.FindAll());
        h.Run(160);
        Assert.Equal(0, h.Host.Root.GhostCount);
        Assert.Equal(1, Leaver.Cleanups);
    }

    // S3: a declared change in the middle of an enter retargets it — the enter keeps its ownership and, with nothing else
    // resolving a curve (no .Animate, no scope), its own curve; it moves on from where the enter is.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AChangeMidEnter_RetargetsTheEnter_WithItsOwnCurve_FromWhereItIs(bool direct)
    {
        using var h = new AnimationHarness(direct);
        Element Tree(double opacity) => VStack(Label("x").AutomationId("x").Opacity(opacity).Transition(Transition.Fade, Curve.Linear(320)));
        h.Render(Tree(1));
        var x = h.Find<IView>("x");
        h.Run(160);
        var enter = h.Current(x, AnimChannel.Opacity)!;
        Assert.Equal(TweenOwner.Enter, enter.Owner);
        var shown = x.Opacity;
        Assert.InRange(shown, 0.3, 0.7);
        h.Render(Tree(0.2));
        var retarget = h.Current(x, AnimChannel.Opacity)!;
        Assert.NotSame(enter, retarget);
        Assert.Equal(SettleReason.Superseded, enter.Reason);
        Assert.Equal(TweenOwner.Enter, retarget.Owner);
        Assert.Equal(320u, retarget.Curve.LengthMs);
        Assert.Equal(shown, retarget.From.X, 9);
        h.Run(336);
        Assert.Equal(0.2, x.Opacity, 9);
    }

    [Fact]
    public void ANodeWithoutExitSides_IsRemovedAtOnce()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        h.Render(Parent(true, () => Label("x").AutomationId("x")));
        var x = h.Find<IView>("x");
        h.Render(Parent(false, () => Label("x").AutomationId("x")));
        Assert.DoesNotContain(x, h.FindAll());
        Assert.Equal(1, Leaver.Cleanups);
        Assert.Equal(0, h.Host.Root.GhostCount);
    }

    [Fact]
    public void TwoGhostsCompletingInOneTick_LeaveInStartOrder_ThenFinalize()
    {
        using var h = new AnimationHarness();
        Element Tree(bool one, bool two) => VStack(one ? Fading("x1").WithKey("x1") : null, two ? Fading("x2").WithKey("x2") : null, Label("b").AutomationId("b"));
        h.Render(Tree(true, true));
        var stack = (Layout)h.Host.RootView!;
        var (x1, x2) = (h.Find<IView>("x1"), h.Find<IView>("x2"));
        h.Render(Tree(false, true));
        h.Render(Tree(false, false));
        var removed = new List<object>();
        stack.ChildRemoved += (_, e) => removed.Add(e.Element);
        h.Manager.Advance(176);
        // Both settled inside MAUI's tick; nothing left the native list there (R-1).
        Assert.Empty(removed);
        var syncs = h.Host.Root.HostSyncs;
        h.Drain();
        Assert.Equal([x1, x2], removed);
        Assert.Equal(0, h.Host.Root.GhostCount);
        // One sync of the parent for both detachments, then one per finalization (E4), not one per completion.
        Assert.Equal(3, h.Host.Root.HostSyncs - syncs);
    }

    [Fact]
    public void Finalization_RunsExactlyOnce_AndEachNativeIsReleasedOnce()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        h.Render(Parent(true));
        var x = h.Find<IView>("x");
        h.Render(Parent(false));
        var ghost = GhostOf(h, x);
        h.Run(176);
        Assert.Equal(ExitPhase.Done, ghost.Phase);
        // A late, second completion: finalized already, nothing more.
        var finalize = typeof(Microsoft.UI.Reactor.Hosting.ReactorRoot).GetMethod("FinalizeGhost", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        finalize.Invoke(h.Host.Root, [ghost, false]);
        Assert.Equal(1, Leaver.Cleanups);
        Assert.Equal(1, h.Releases.Count(r => ReferenceEquals(r, x)));
    }

    private static ExitGhost GhostOf(AnimationHarness h, IView view)
    {
        for (var node = h.NodeOf(view); node is not null; node = node.Parent)
            if (node.Anim?.Ghost is { } ghost) return ghost;
        throw new Xunit.Sdk.XunitException("not a ghost");
    }

    [Fact]
    public void TheParentDyingFirst_FinalizesTheGhostOnce_WithItsNatives()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        h.Render(Parent(true));
        var x = h.Find<IView>("x");
        h.Render(Parent(false));
        h.Run(48);
        h.Host.Root.Unmount();
        h.Drain();
        Assert.Equal(1, Leaver.Cleanups);
        h.Run(200);
        Assert.Equal(1, Leaver.Cleanups);
        // Released with the parent's subtree (the root native), never on its own as well.
        Assert.Equal(0, h.Releases.Count(r => ReferenceEquals(r, x)));
        Assert.Contains(h.Releases, r => r is Layout);
    }

    [Fact]
    public void AMixedRootGhostWhoseParentDiesLate_ReleasesEveryNativeExactlyOnce()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        Element Group3() => Group(Label("p").AutomationId("p"), Fading("x1", 64), Fading("x2", 400));
        Element Tree(bool show, bool outer) => VStack(outer ? VStack(Parent(show, Group3)).AutomationId("outer") : null);
        h.Render(Tree(true, true));
        var ids = new[] { "p", "x1", "x2" };
        var counts = ReleaseCounter(h, ids);
        var weak = WeakRefs(h, ids);
        h.Render(Tree(false, true));
        h.Run(96);
        // P detached at the start, X1 detached at its completion; X2 still exits when the parent goes.
        Assert.Equal([false, false, true], Shown(h, weak));
        h.Render(Tree(false, false));
        h.Drain();
        // P and X1 through the ledger; X2 with its ancestor's release (it was still in the native tree), never twice.
        Assert.Equal([1, 1, 0], counts());
        Assert.Equal(1, Leaver.Cleanups);
        h.Run(500);
        Assert.Equal([1, 1, 0], counts());
        h.Writes.Clear();
        h.Releases.Clear();
        h.Timers.Clear();
        Leaver.Reset();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.All(weak, w => Assert.False(w.IsAlive));
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference[] WeakRefs(AnimationHarness h, string[] ids) => [.. ids.Select(id => new WeakReference(h.Find<IView>(id)))];

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool[] Shown(AnimationHarness h, WeakReference[] views) =>
        [.. views.Select(w => h.FindAll().Any(v => ReferenceEquals(v, w.Target)))];

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static Func<int[]> ReleaseCounter(AnimationHarness h, string[] ids)
    {
        var weak = WeakRefs(h, ids);
        return () => [.. weak.Select(w => h.Releases.Count(r => ReferenceEquals(r, w.Target)))];
    }

    [Fact]
    public void AMixedRootGhost_ReleasesEveryNativeOnce_ThroughItsOwnFinalization()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        Element Group3() => Group(Label("p").AutomationId("p"), Fading("x1", 64), Fading("x2", 160));
        h.Render(Parent(true, Group3));
        var (p, x1, x2) = (h.Find<IView>("p"), h.Find<IView>("x1"), h.Find<IView>("x2"));
        h.Render(Parent(false, Group3));
        h.Run(200);
        Assert.Equal(1, h.Releases.Count(r => ReferenceEquals(r, p)));
        Assert.Equal(1, h.Releases.Count(r => ReferenceEquals(r, x1)));
        Assert.Equal(1, h.Releases.Count(r => ReferenceEquals(r, x2)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnExitsPresentation_IsHeld_UntilItsNativeIsDetached(bool direct)
    {
        using var h = new AnimationHarness(direct);
        Element Tree(bool show, double rotation) => VStack(show
            ? Label("x").AutomationId("x").WithKey("x").Rotation(rotation).Transition(Transition.Exit(Transition.Scale(0.5f)), Curve.Linear(96)).Animate(Curve.Linear(400))
            : null, Label("b").AutomationId("b"));
        h.Render(Tree(true, 0));
        var x = h.Find<IView>("x");
        h.Render(Tree(true, 90));
        h.Run(32);
        h.Render(Tree(false, 90));
        h.Manager.Advance(112);
        // The exit completed inside the tick; its detachment is queued; the rotation tween ticked too.
        Assert.Equal(0.5, x.Scale, 9);
        Assert.Contains(x, h.FindAll());
        // Work item by work item: while the view is still attached, it shows the exit's final scale (F4).
        var steps = 0;
        while (h.Host.Scheduler.Pending > 0)
        {
            h.Host.Scheduler.RunOne();
            steps++;
            if (h.FindAll().Contains(x)) Assert.Equal(0.5, x.Scale, 9);
        }
        Assert.True(steps >= 2, "positive control: the settlement and the detachment ran as separate work");
        h.Drain();
        Assert.DoesNotContain(x, h.FindAll());
    }

    [Fact]
    public void AnAncestorReplaced_FinalizesTheGhostAtOnce()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        h.Render(VStack(Parent(true)));
        var x = h.Find<IView>("x");
        h.Render(VStack(Parent(false)));
        var ghost = GhostOf(h, x);
        h.Run(48);
        // The root lives on; the ghost's ancestors are replaced (E6): finalized now, not when its exit would have ended.
        h.Render(Label("gone"));
        Assert.Equal(ExitPhase.Done, ghost.Phase);
        Assert.Equal(0, h.Host.Root.GhostCount);
        Assert.Equal(1, Leaver.Cleanups);
        h.Run(200);
        Assert.Equal(1, Leaver.Cleanups);
        Assert.DoesNotContain(x, h.FindAll());
    }

    [Fact]
    public void AReturningKey_MountsANewNode_AndTheGhostKeepsItsSlot()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        h.Render(Parent(true));
        var x = h.Find<IView>("x");
        h.Render(Parent(false));
        h.Run(48);
        h.Render(Parent(true));
        var views = h.FindAll().Where(v => v.AutomationId == "x").ToList();
        Assert.Equal(2, views.Count);
        Assert.Contains(x, views);
        var fresh = views.Single(v => !ReferenceEquals(v, x));
        Assert.False(h.NodeOf(fresh).Exiting);
        Assert.True(h.NodeOf(x).Exiting);
        h.Run(200);
        Assert.DoesNotContain(x, h.FindAll());
        Assert.Contains(fresh, h.FindAll());
    }

    [Fact]
    public void KeyedMoves_NeverMoveAGhost()
    {
        using var h = new AnimationHarness();
        Element Tree(string[] keys, bool ghost) => VStack([
            .. keys.Take(2).Select(k => Label(k).AutomationId(k).WithKey(k)),
            ghost ? Fading("g").WithKey("g") : null,
            .. keys.Skip(2).Select(k => Label(k).AutomationId(k).WithKey(k)),
        ]);
        h.Render(Tree(["a", "b", "c", "d"], true));
        var stack = (Layout)h.Host.RootView!;
        var g = h.Find<IView>("g");
        h.Render(Tree(["a", "b", "c", "d"], false));
        var moved = 0;
        stack.ChildRemoved += (_, e) => { if (ReferenceEquals(e.Element, g)) moved++; };
        h.Render(Tree(["d", "c", "b", "a"], false));
        Assert.Equal(0, moved);
        Assert.Equal(["d", "c", "b", "a"], stack.Children.Select(c => ((IView)c).AutomationId).Where(id => id != "g"));
        Assert.Contains(g, stack.Children);
        h.Run(200);
        Assert.Equal(1, moved);
    }

    [Fact]
    public void AnExitDuringItsEnter_StartsFromWhereTheEnterIs()
    {
        using var h = new AnimationHarness();
        Element Tree(bool show) => VStack(show ? Label("x").AutomationId("x").WithKey("x").Transition(Transition.Fade, Curve.Linear(160)) : null);
        h.Render(Tree(false));
        h.Render(Tree(true));
        var x = h.Find<IView>("x");
        Assert.Equal(0, x.Opacity, 9);
        h.Run(64);
        var shown = x.Opacity;
        Assert.Equal(0.4, shown, 2);
        h.Render(Tree(false));
        var exit = h.Current(x, AnimChannel.Opacity)!;
        Assert.Equal(TweenOwner.Exit, exit.Owner);
        Assert.Equal(shown, exit.From.X, 9);
    }

    [Fact]
    public void AnExit_LeavesOtherChannelsRunning_AndFinalizationAbortsThem()
    {
        using var h = new AnimationHarness();
        Element Tree(bool show) => VStack(show ? Label("x").AutomationId("x").WithKey("x")
            .Transition(Transition.Enter(Transition.Scale(0.5f)) | Transition.Exit(Transition.Fade), Curve.Linear(96)) : null);
        h.Render(Tree(false));
        // The enter runs under a 1 s ambient curve; the exit under the transition's own 96 ms.
        AnimationScope.WithAnimation(Curve.Linear(1000), () => h.Render(Tree(true)));
        var x = h.Find<IView>("x");
        h.Run(32);
        h.Render(Tree(false));
        var scale = h.Current(x, AnimChannel.Scale)!;
        Assert.Equal(1000u, scale.Curve.LengthMs);
        Assert.False(scale.Settled);
        h.Run(16);
        Assert.False(scale.Settled);
        // The exit ends near 128 ms; its finalization aborts the enter's scale tween, long before its 1000 ms.
        h.Run(128);
        Assert.Equal(0, h.Host.Root.GhostCount);
        Assert.Equal(SettleReason.Teardown, scale.Reason);
        var shown = x.Scale;
        h.Run(64);
        Assert.Equal(shown, x.Scale);
    }

    [Fact]
    public void AnAppTakingOverAnExitChannel_StopsTheExitWaitingForIt()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        h.Render(Parent(true, () => Label("x").AutomationId("x").Transition(Transition.Fade + Transition.Slide(), Curve.Linear(320))));
        var x = (VisualElement)h.Find<IView>("x");
        h.Render(Parent(false, () => Label("x").AutomationId("x").Transition(Transition.Fade + Transition.Slide(), Curve.Linear(320))));
        h.Run(48);
        _ = h.AppFade(x, 1, 2000);
        h.Run(320);
        // The opacity channel is the app's now; the slide completed, so the ghost finalized.
        Assert.Equal(1, Leaver.Cleanups);
        Assert.Equal(0, h.Host.Root.GhostCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Isolation_IsWrittenAtExitStart_OnEveryExitRoot(bool direct)
    {
        using var h = new AnimationHarness(direct);
        var steps = new List<(string Step, object Native)>();
        GhostPlatform.Observer = (step, native) => steps.Add((step, native));
        GhostPlatform.FocusOverride = native => native is IView { AutomationId: "x1" };
        Element Group2() => Group(Fading("x1"), VStack(Button("inner").AutomationId("inner")).AutomationId("x2").Transition(Transition.Fade, Curve.Linear(160)));
        h.Render(Parent(true, Group2));
        var (x1, x2, inner) = (h.Find<IView>("x1"), h.Find<IView>("x2"), h.Find<IView>("inner"));
        h.Render(Parent(false, Group2));
        Assert.True(x1.InputTransparent);
        Assert.True(x2.InputTransparent);
        // A direct layout doesn't cascade: its direct descendants are written too (C8).
        if (direct) Assert.True(inner.InputTransparent);
        Assert.Contains(("hide", (object)x1), steps);
        Assert.Contains(("hide", (object)x2), steps);
        Assert.Contains(("unfocus", (object)x1), steps);
        Assert.DoesNotContain(("unfocus", (object)x2), steps);
        if (!direct) Assert.True(AutomationProperties.GetExcludedWithChildren((BindableObject)x2));
    }

    [Fact]
    public void Isolation_WritesEveryBridgeInADirectGhost()
    {
        using var h = new AnimationHarness(direct: true);
        Element Nested() => VStack(VStack(VStack(Label("c").AutomationId("c")).AutomationId("cl").OnTap(static () => { })))
            .AutomationId("x").Transition(Transition.Fade, Curve.Linear(160));
        h.Render(Parent(true, Nested));
        var controlsLayout = (VisualElement)h.Find<IView>("cl");
        Assert.False(controlsLayout.InputTransparent);
        h.Render(Parent(false, Nested));
        // The Controls layout sits under a nested direct view: only that view's bridge makes it transparent (C8).
        Assert.True(controlsLayout.InputTransparent);
    }

    [Fact]
    public void ThrowingFinalization_StillRemovesAndReleasesTheGhost_AndReportsTheError()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        Exception? caught = null;
        Element Tree(bool show) => ErrorBoundary(Parent(show), e => { caught = e; return Label("fallback").AutomationId("fallback"); });
        h.Render(Tree(true));
        var x = h.Find<IView>("x");
        Leaver.ThrowOnCleanup = true;
        h.Render(Tree(false));
        h.Run(176);
        Assert.Equal(1, Leaver.Cleanups);
        Assert.Equal(0, h.Host.Root.GhostCount);
        Assert.Single(h.Releases, r => ReferenceEquals(r, x));
        Assert.Equal("cleanup failed", caught?.Message);
    }

    [Fact]
    public void AThrowingReporter_IsTraced_AndNothingPropagates()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        var traced = new List<string>();
        using var listener = new CapturingListener(traced);
        System.Diagnostics.Trace.Listeners.Add(listener);
        try
        {
            h.Host.Root.UnhandledException += _ => throw new InvalidOperationException("reporter failed");
            h.Render(Parent(true));
            Leaver.ThrowOnCleanup = true;
            h.Render(Parent(false));
            h.Run(176);
            Assert.Equal(1, Leaver.Cleanups);
            Assert.Contains(traced, m => m.Contains("reporter failed"));
        }
        finally
        {
            System.Diagnostics.Trace.Listeners.Remove(listener);
        }
    }

    private sealed class CapturingListener(List<string> lines) : System.Diagnostics.TraceListener
    {
        public override void Write(string? message) { lock (lines) lines.Add(message ?? ""); }
        public override void WriteLine(string? message) { lock (lines) lines.Add(message ?? ""); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompoundReducedMotion_CompletesOnceAfterTheSeal_WithEveryChannelSettledInsideItsAnimate(bool motion)
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        var completions = new List<(OperationKind Kind, int Entries, int Unsettled)>();
        Microsoft.UI.Reactor.Hosting.ReactorRoot.OperationCompleted = op => completions.Add((op.Kind, op.Registered, op.Unsettled));
        try
        {
            var compound = Transition.Fade + Transition.Slide(Edge.Left) + Transition.Scale(0.5f);
            Element Leaving() => Label("x").AutomationId("x").Transition(compound, Curve.Linear(160));
            h.Manager.Ticker.SystemEnabled = motion;
            h.Render(Parent(false, Leaving));
            h.Render(Parent(true, Leaving));
            var x = h.Find<IView>("x");
            h.Drain();
            if (motion)
            {
                Assert.Empty(completions);
                h.Run(176);
            }
            Assert.Equal([(OperationKind.Enter, 3, 0)], completions);
            Assert.Equal((1.0, 0.0, 1.0), (x.Opacity, x.TranslationX, x.Scale));

            completions.Clear();
            h.Render(Parent(false, Leaving));
            h.Drain();
            if (motion)
            {
                Assert.Empty(completions);
                Assert.Equal(0, Leaver.Cleanups);
                h.Run(176);
            }
            Assert.Equal([(OperationKind.Exit, 3, 0)], completions);
            Assert.Equal(1, Leaver.Cleanups);
            Assert.Equal(0, h.Host.Root.GhostCount);
            // The exit's final values were written before the native left.
            Assert.Equal(0, x.Opacity);
            Assert.Equal(0.5, x.Scale, 3);
        }
        finally
        {
            Microsoft.UI.Reactor.Hosting.ReactorRoot.OperationCompleted = null;
        }
    }

    [Fact]
    public void HostsWithASingleChild_RemoveAtOnce()
    {
        Leaver.Reset();
        using var h = new AnimationHarness();
        Element Tree(bool show) => VStack(Border(show ? Fading("x") : null), ScrollView(show ? Fading("y") : null));
        h.Render(Tree(true));
        var (x, y) = (h.Find<IView>("x"), h.Find<IView>("y"));
        h.Render(Tree(false));
        Assert.DoesNotContain(x, h.FindAll());
        Assert.DoesNotContain(y, h.FindAll());
        Assert.Equal(0, h.Host.Root.GhostCount);
    }

    [Fact]
    public void AThrowingStep_FailsTheGeneration_WritesTheTargetOnce_AndNothingEscapesTheTick()
    {
        using var h = new AnimationHarness();
        var easing = new Easing(t => t > 0.3 ? double.NaN : t);
        Exception? caught = null;
        Element Tree(double o) => ErrorBoundary(VStack(Label("x").AutomationId("x").Opacity(o).Animate(new MauiEaseCurve(TimeSpan.FromMilliseconds(160), easing))),
            e => { caught = e; return Label("fallback"); });
        h.Render(Tree(1));
        var x = h.Find<IView>("x");
        h.Render(Tree(0));
        var tween = h.Current(x, AnimChannel.Opacity)!;
        h.Manager.Advance(64);
        Assert.Equal(SettleReason.Failed, tween.Reason);
        // The failure was in the curve, not the write: the target is written once; nothing propagated out of the tick, and
        // the boundary hasn't run inside it: its handling is posted after the tick unwinds.
        Assert.Equal(0, x.Opacity, 9);
        Assert.Null(caught);
        h.Drain();
        Assert.IsType<InvalidOperationException>(caught);
        h.Run(200);
        Assert.Equal(0, x.Opacity, 9);
    }
}
