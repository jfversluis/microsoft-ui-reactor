using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Animation;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests.Animation;

/// <summary>Spec 905 §3.7, headless: direct presentation (§3.4.4), rebinds (§3.4.6) and batches (§3.4.8).</summary>
[Collection(nameof(AnimationState))]
public sealed class AnimationPresentationTests
{
    private static Element Opacity(double? opacity, Curve? curve = null)
    {
        var label = Label("x").AutomationId("x");
        if (opacity is { } o) label = label.Opacity(o);
        return VStack(curve is null ? label : label.Animate(curve));
    }

    [Fact]
    public void P1_ARetarget_KeepsThePresentedValue()
    {
        using var h = new AnimationHarness(direct: true);
        h.Render(Opacity(0, Curve.Linear(160)));
        var x = h.Find<DirectView>("x");
        h.Render(Opacity(1, Curve.Linear(160)));
        h.Run(64);
        var shown = x.Opacity;
        h.Render(Opacity(0.2, Curve.Linear(160)));
        // No jump: the override's value is unchanged at the retarget; the new generation owns it.
        Assert.Equal(shown, x.Opacity, 9);
        Assert.Equal(h.Current(x, AnimChannel.Opacity)!.Id, x.PresentedGeneration(AnimChannel.Opacity));
    }

    [Fact]
    public void P3_AStaleCompletion_LeavesTheNewerGenerationsOverride()
    {
        using var h = new AnimationHarness(direct: true);
        h.Render(Opacity(0, Curve.Linear(160)));
        var x = h.Find<DirectView>("x");
        h.Render(Opacity(1, Curve.Linear(160)));
        var first = h.Current(x, AnimChannel.Opacity)!;
        // The first generation completes inside MAUI's tick; its settlement waits for the drain.
        h.Manager.Advance(176);
        Assert.True(first.Settled);
        // Before the drain, a render starts a second generation; then the drain processes the first's completion.
        h.Render(Opacity(0.4, Curve.Linear(160)));
        var second = h.Current(x, AnimChannel.Opacity)!;
        h.Drain();
        Assert.Equal(second.Id, x.PresentedGeneration(AnimChannel.Opacity));
        Assert.Equal(1, x.Opacity, 9);
    }

    [Fact]
    public void P4_ATeardownKeepsTheValueItHad()
    {
        using var h = new AnimationHarness(direct: true);
        h.Render(Opacity(0, Curve.Linear(160)));
        var x = h.Find<DirectView>("x");
        h.Render(Opacity(1, Curve.Linear(160)));
        h.Run(64);
        var shown = x.Opacity;
        h.Host.Root.Unmount();
        h.Drain();
        Assert.Equal(shown, x.Opacity, 9);
    }

    [Fact]
    public void G1_ChannelWrites_NeverInvalidateMeasure()
    {
        using var h = new AnimationHarness(direct: true);
        var invalidations = 0;
        DirectView.MeasureInvalidated = _ => invalidations++;
        try
        {
            Element Tree(double o, double s, double w) => VStack(Label("x").AutomationId("x").Opacity(o).Scale(s).Rotation(s * 10).Translation(s, s).Width(w).Animate(Curve.Linear(160)));
            h.Render(Tree(1, 1, 50));
            invalidations = 0;
            h.Render(Tree(0, 2, 50));
            h.Run(176);
            Assert.Equal(0, invalidations);
            // Positive control: a size change invalidates.
            h.Render(Tree(0, 2, 60));
            Assert.True(invalidations > 0);
        }
        finally
        {
            DirectView.MeasureInvalidated = null;
        }
    }

    // ── Rebinds (§3.4.6) ─────────────────────────────────────────────────────

    private static void Rebind(AnimationHarness h, Element element) => h.Host.Root.RenderRebind(element);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARebindToAnEqualTarget_CancelsTheTween_AndForceWritesTheTarget(bool direct)
    {
        using var h = new AnimationHarness(direct);
        h.Render(Opacity(0, Curve.Linear(160)));
        var x = h.Find<IView>("x");
        h.Render(Opacity(1, Curve.Linear(160)));
        var tween = h.Current(x, AnimChannel.Opacity)!;
        h.Run(64);
        Rebind(h, Opacity(1, Curve.Linear(160)));
        h.Drain();
        Assert.Equal(SettleReason.Cancelled, tween.Reason);
        Assert.Equal(1, x.Opacity, 9);
        var writes = h.WritesTo(x, "Opacity", "driver");
        h.Run(160);
        Assert.Equal(writes, h.WritesTo(x, "Opacity", "driver"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnUnanimatedEqualTargetRebind_WritesNoChannel_ButADriftedOneIsWritten(bool direct)
    {
        using var h = new AnimationHarness(direct);
        var writes = new List<(object View, string Property)>();
        ReactorRoot.Established = (view, property) => writes.Add((view, property));
        try
        {
            Element Cell(string item) => VStack(Label(item).AutomationId("x").Opacity(0.5).Scale(0.8).Translation(4, 0), Label(item + " b"));
            h.Render(Cell("a"));
            var x = h.Find<IView>("x");
            Rebind(h, Cell("b"));
            // Every channel already shows B's value, and nothing animated it: nothing is written.
            Assert.Empty(writes);
            // Positive control: channels drifted outside Reactor (an app write, or a leftover presentation) are written, a
            // declared one (opacity) and an undeclared one (rotation).
            if (x is DirectView view)
            {
                view.SetPresented(AnimChannel.Opacity, 0.3, 0, 98, remap: false);
                view.SetPresented(AnimChannel.Rotation, 30, 0, 99, remap: false);
            }
            else
            {
                ((VisualElement)x).Opacity = 0.3;
                ((VisualElement)x).Rotation = 30;
            }
            Rebind(h, Cell("c"));
            Assert.Equal([(x, "Opacity"), (x, "Rotation")], writes);
            Assert.Equal(0.5, x.Opacity, 9);
            Assert.Equal(0, x.Rotation, 9);
        }
        finally
        {
            ReactorRoot.Established = null;
        }
    }

    // F2's cost: a channel's handle is probed for an app animation only where one can run — the channel is declared, or
    // its property holds a local value (MAUI's tweens write their start synchronously, so a running app animation has one).
    [Fact]
    public void ARebind_ProbesOnlyChannelsThatAreDeclaredOrSet()
    {
        using var h = new AnimationHarness();
        Element Cell(string item) => VStack(Label(item).AutomationId("x").Opacity(0.5), Label(item + " b").AutomationId("y"));
        h.Render(Cell("a"));
        var (x, y) = ((VisualElement)h.Find<IView>("x"), (VisualElement)h.Find<IView>("y"));
        var probed = new List<(object View, AnimChannel Channel)>();
        AnimationDriver.Aborted = (view, channel) => probed.Add((view, channel));
        try
        {
            Rebind(h, Cell("b"));
            Assert.Equal([(x, AnimChannel.Opacity)], probed);
            // Positive control: an app animation on an undeclared channel sets it, and then it is probed (and stopped).
            probed.Clear();
            _ = h.AppFade(y, 0.2, 1000);
            h.Run(100);
            Rebind(h, Cell("c"));
            Assert.Equal([(x, AnimChannel.Opacity), (y, AnimChannel.Opacity)], probed);
            Assert.Equal(1, y.Opacity);
        }
        finally
        {
            AnimationDriver.Aborted = null;
        }
    }

    // C4: on Android MAUI's ticker can stop with animations still in its manager's list (motion switched off and on);
    // MAUI's next start restarts it, and an app animation left there would resume over the rebound item.
    [Fact]
    public void AnAppAnimationOnAStoppedTicker_IsStillStoppedByARebind()
    {
        using var h = new AnimationHarness();
        Element Cell(string item) => VStack(Label(item).AutomationId("x"));
        h.Render(Cell("a"));
        var x = (VisualElement)h.Find<IView>("x");
        _ = h.AppFade(x, 0, 1000);
        h.Run(200);
        var stopped = x.Opacity;
        Assert.InRange(stopped, 0.1, 0.9);
        h.Manager.Ticker.Stop();
        Rebind(h, Cell("b"));
        Assert.False(x.AnimationIsRunning("FadeToAsync"));
        Assert.Equal(1, x.Opacity);
        h.Manager.Ticker.Start();
        h.Run(300);
        Assert.Equal(1, x.Opacity);
    }

    [Fact]
    public void AnAppOnlyRebind_MidAnimation_WritesTheChannelsTheAppWasAnimating()
    {
        using var h = new AnimationHarness();
        h.Render(VStack(Label("x").AutomationId("x")));
        var x = (VisualElement)h.Find<IView>("x");
        var fade = h.AppFade(x, 0.2, 1000);
        h.AppAnimate(x, "TranslateToAsync", v => x.TranslationX = 40 * v, 1000);
        h.Run(496);
        Assert.True(x.Opacity < 0.7 && x.TranslationX > 10);
        var writes = new List<string>();
        ReactorRoot.Established = (view, property) => { if (ReferenceEquals(view, x)) writes.Add(property); };
        try
        {
            Rebind(h, VStack(Label("x").AutomationId("x")));
        }
        finally
        {
            ReactorRoot.Established = null;
        }
        // The two animated channels (both translation axes), aborted then established; scale and rotation showed B's already.
        Assert.Equal(["Opacity", "TranslationX", "TranslationY"], writes);
        Assert.True(fade.IsCompleted);
        Assert.False(x.AnimationIsRunning("TranslateToAsync"));
        Assert.Equal(1, x.Opacity);
        Assert.Equal(0, x.TranslationX);
        h.Run(600);
        Assert.Equal(1, x.Opacity);
        Assert.Equal(0, x.TranslationX);
    }

    [Fact]
    public void AnAppOnlyRebind_AfterTheAppsAnimationsCompleted_ShowsBsValues()
    {
        using var h = new AnimationHarness();
        h.Render(VStack(Label("x").AutomationId("x")));
        var x = (VisualElement)h.Find<IView>("x");
        _ = h.AppFade(x, 0.2, 200);
        h.AppAnimate(x, "TranslateToAsync", v => x.TranslationX = 40 * v, 200);
        h.Run(320);
        Assert.Equal(0.2, x.Opacity, 9);
        Assert.Equal(40, x.TranslationX, 9);
        Rebind(h, VStack(Label("x").AutomationId("x")));
        Assert.Equal(1, x.Opacity);
        Assert.Equal(0, x.TranslationX);
        // Positive control: a plain render with the same declaration leaves the app's values alone.
        _ = h.AppFade(x, 0.2, 200);
        h.Run(320);
        h.Render(VStack(Label("x").AutomationId("x")));
        Assert.Equal(0.2, x.Opacity, 9);
    }

    [Fact]
    public void ARebind_PlaysNoEntersOrExits_AndALateOldCompletionWritesNothing()
    {
        using var h = new AnimationHarness();
        Element Tree(bool a, bool b) => VStack(
            a ? Label("old").AutomationId("old").WithKey("old").Transition(Transition.Fade, Curve.Linear(160)) : null,
            b ? Label("new").AutomationId("new").WithKey("new").Transition(Transition.Fade, Curve.Linear(160)) : null);
        h.Render(Tree(true, false));
        var old = h.Find<IView>("old");
        Rebind(h, Tree(false, true));
        Assert.DoesNotContain(old, h.FindAll());
        var fresh = h.Find<IView>("new");
        Assert.Equal(1, fresh.Opacity);
        Assert.Null(h.Current(fresh, AnimChannel.Opacity));
        Assert.Equal(0, h.Host.Root.GhostCount);
    }

    [Fact]
    public void ALateCallbackFromTheOldEpoch_IsStale()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(0, Curve.Linear(160)));
        var x = h.Find<IView>("x");
        h.Render(Opacity(1, Curve.Linear(160)));
        var tween = h.Current(x, AnimChannel.Opacity)!;
        h.Run(32);
        Rebind(h, Opacity(0.5));
        Assert.False(tween.IsCurrent);
        var writes = h.WritesTo(x, "Opacity", "driver");
        // The old generation's step, delivered late: writes nothing.
        var step = typeof(ReactorRoot).GetMethod("Step", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        step.Invoke(h.Host.Root, [tween, 0.9]);
        Assert.Equal(writes, h.WritesTo(x, "Opacity", "driver"));
        Assert.Equal(0.5, x.Opacity, 9);
    }

    // ── Batches (§3.4.8) ─────────────────────────────────────────────────────

    private sealed class Two : Component
    {
        public static Action<double>? SetA;
        public static Action<double>? SetB;

        public override Element Render()
        {
            var (a, setA) = UseState(1.0);
            var (b, setB) = UseState(1.0);
            SetA = setA;
            SetB = setB;
            return VStack(Label("a").AutomationId("a").Opacity(a).Animate(Curve.Linear(160)), Label("b").AutomationId("b").Opacity(b).Animate(Curve.Linear(320)));
        }
    }

    [Fact]
    public void ABatch_CompletesAfterItsCommitsTweens_EvenWhenTheNodeWasAlreadyDirty()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Two>());
        Two.SetA!(0.5);
        var task = AnimationScope.WithAnimationAsync(Curve.Linear(160), () => Two.SetA!(0));
        Assert.False(task.IsCompleted);
        h.Drain();
        h.Run(144);
        Assert.False(task.IsCompleted);
        h.Run(32);
        Assert.True(task.IsCompletedSuccessfully);
    }

    [Fact]
    public void ABatchThatDirtiesNothing_CompletesAtOnce_Asynchronously()
    {
        var task = AnimationScope.WithAnimationAsync(Curve.Linear(160), () => { });
        Assert.True(task.IsCompletedSuccessfully);
        Assert.False(task.IsFaulted);
    }

    [Fact]
    public void TwoScopesInOneCommit_CompleteTogether()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Two>());
        var first = AnimationScope.WithAnimationAsync(Curve.Linear(160), () => Two.SetA!(0));
        var second = AnimationScope.WithAnimationAsync(Curve.Linear(160), () => Two.SetB!(0));
        h.Drain();
        h.Run(144);
        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);
        h.Run(32);
        Assert.True(first.IsCompletedSuccessfully && second.IsCompletedSuccessfully);
    }

    [Fact]
    public void AnOuterScope_WaitsForAnInnerScopesTweens()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Two>());
        Task? inner = null;
        // No ambient curve: each label's own .Animate applies (a: 160 ms, b: 320 ms). The outer only set A itself.
        var outer = AnimationScope.WithAnimationAsync(null, () =>
        {
            Two.SetA!(0);
            inner = AnimationScope.WithAnimationAsync(null, () => Two.SetB!(0));
        });
        h.Drain();
        h.Run(176);
        Assert.False(outer.IsCompleted);
        Assert.False(inner!.IsCompleted);
        h.Run(176);
        Assert.True(outer.IsCompletedSuccessfully && inner.IsCompletedSuccessfully);
    }

    [Fact]
    public void AnOuterScopeWithNoChangeOfItsOwn_WaitsForItsInnerScopesTweens()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Two>());
        Task? inner = null;
        var outer = AnimationScope.WithAnimationAsync(null, () => inner = AnimationScope.WithAnimationAsync(null, () => Two.SetB!(0)));
        h.Drain();
        h.Run(176);
        Assert.False(outer.IsCompleted);
        Assert.False(inner!.IsCompleted);
        h.Run(176);
        Assert.True(outer.IsCompletedSuccessfully && inner.IsCompletedSuccessfully);
    }

    [Fact]
    public void ABatch_SpanningTwoRoots_WaitsForBoth_AndARootThatSettlesDuringTheActionDoesntCompleteIt()
    {
        using var a = new AnimationHarness();
        var b = new TestHost(Microsoft.UI.Reactor.Maui.Handlers.MauiHandlers.CreateRegistry());
        a.Render(Opacity(1, Curve.Linear(160)));
        b.Render(Opacity(1, Curve.Linear(160)));
        var task = AnimationScope.WithAnimationAsync(Curve.Linear(160), () =>
        {
            // Root A commits synchronously inside the action, with motion off: it settles at once.
            a.Manager.Ticker.SystemEnabled = false;
            a.Render(Opacity(0, Curve.Linear(160)));
            a.Manager.Ticker.SystemEnabled = true;
            a.Drain();
            b.Render(Opacity(0, Curve.Linear(160)));
        });
        // Had A's settlement inside the action completed the batch, it would be complete here, with B's tween pending.
        Assert.False(task.IsCompleted);
        a.Run(96);
        Assert.False(task.IsCompleted);
        a.Run(96);
        b.Scheduler.Drain();
        Assert.True(task.IsCompletedSuccessfully);
    }

    [Fact]
    public void ABatch_RegisteredFromAnotherThread_BeforeTheScopeCloses_IsWaitedFor()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Two>());
        var task = AnimationScope.WithAnimationAsync(Curve.Linear(160), () =>
            OnAnotherThread(() => Two.SetA!(0)));
        // The post to the UI thread hasn't run; the contribution was registered under the waiter's lock already.
        Assert.False(task.IsCompleted);
        h.Drain();
        h.Run(144);
        Assert.False(task.IsCompleted);
        h.Run(32);
        Assert.True(task.IsCompletedSuccessfully);
    }

    // A dedicated thread: Task.Run(...).Wait() may inline the task on the waiting thread.
    private static void OnAnotherThread(Action action)
    {
        var thread = new Thread(() => action());
        thread.Start();
        thread.Join();
    }

    [Fact]
    public void AMarshaledSetterThatChangesNothing_ReleasesItsCapture()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Two>());
        var task = AnimationScope.WithAnimationAsync(Curve.Linear(160), () =>
            OnAnotherThread(() => Two.SetA!(1.0)));
        Assert.False(task.IsCompleted);
        h.Drain();
        Assert.True(task.IsCompletedSuccessfully);
        // The released capture's curve doesn't leak into a later, unscoped commit: b keeps its own 320 ms.
        Two.SetB!(0);
        h.Drain();
        Assert.Equal(320u, h.Current(h.Find<IView>("b"), AnimChannel.Opacity)!.Curve.LengthMs);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WorkTheActionLeftRunning_SeesNoScopeOnceItCloses(bool async)
    {
        using var h = new AnimationHarness();
        h.Render(Component<Two>());
        using var gate = new ManualResetEventSlim();
        Thread? late = null;
        var seen = new List<bool>();
        // The thread starts inside the scope (the context flows to it) and changes state only after the scope closed.
        void Action()
        {
            late = new Thread(() =>
            {
                lock (seen) seen.Add(AnimationScope.HasScope);
                gate.Wait();
                lock (seen) seen.Add(AnimationScope.HasScope);
                Two.SetA!(0);
            });
            late.Start();
            SpinWait.SpinUntil(() => { lock (seen) return seen.Count == 1; }, 1000);
        }
        if (async) _ = AnimationScope.WithAnimationAsync(Curve.Linear(1000), Action);
        else AnimationScope.WithAnimation(Curve.Linear(1000), Action);
        gate.Set();
        late!.Join();
        h.Drain();
        Assert.Equal([true, false], seen);
        // Its change took a's own .Animate (160 ms), not the closed scope's 1000 ms.
        Assert.Equal(160u, h.Current(h.Find<IView>("a"), AnimChannel.Opacity)!.Curve.LengthMs);
    }

    [Fact]
    public void ABatch_OneRootUnmountsBeforeCommitting_WaitsForTheOther()
    {
        using var a = new AnimationHarness();
        var b = new TestHost(Microsoft.UI.Reactor.Maui.Handlers.MauiHandlers.CreateRegistry());
        a.Render(Component<Two>());
        b.Render(Opacity(1, Curve.Linear(320)));
        var task = AnimationScope.WithAnimationAsync(Curve.Linear(320), () =>
        {
            Two.SetA!(0);
            b.Render(Opacity(0, Curve.Linear(320)));
        });
        a.Host.Root.Unmount();
        a.Drain();
        Assert.False(task.IsCompleted);
        a.Run(336);
        b.Scheduler.Drain();
        Assert.True(task.IsCompletedSuccessfully);
    }

    [Fact]
    public void ABatch_NeverFaults_AndARetargetCompletesIt()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Two>());
        var task = AnimationScope.WithAnimationAsync(Curve.Linear(320), () => Two.SetA!(0));
        h.Drain();
        h.Run(96);
        // A retarget supersedes the batch's generation: the batch completes; it doesn't wait for the successor.
        Two.SetA!(0.5);
        h.Drain();
        h.Drain();
        Assert.True(task.IsCompletedSuccessfully);
        Assert.False(task.IsFaulted);
        // An action that throws propagates (the scope closes on the way out).
        Assert.Throws<InvalidOperationException>(() => { _ = AnimationScope.WithAnimationAsync(Curve.Linear(160), () => throw new InvalidOperationException()); });
        Assert.Null(AnimationScope.Current);
    }

    public sealed class Thrower : Component
    {
        public static Action<bool>? SetBoom;

        public override Element Render()
        {
            var (boom, setBoom) = UseState(false);
            SetBoom = setBoom;
            if (boom) throw new InvalidOperationException("render failed");
            return Label("t").AutomationId("t").Opacity(1).Animate(Curve.Linear(160));
        }
    }

    // B4 with a failing commit: a state change inside the scope whose render throws, caught by a boundary or not, still
    // completes the batch's task, and never faults it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABatchWhoseCommitThrows_StillCompletes(bool boundary)
    {
        using var h = new AnimationHarness();
        h.Render(boundary ? ErrorBoundary(Component<Thrower>(), e => Label("fallback " + e.Message)) : VStack(Component<Thrower>()));
        var task = AnimationScope.WithAnimationAsync(Curve.Linear(160), () => Thrower.SetBoom!(true));
        Assert.False(task.IsCompleted);
        try
        {
            h.Drain();
        }
        catch (InvalidOperationException)
        {
            Assert.False(boundary);
        }
        h.Run(200);
        Assert.True(task.IsCompletedSuccessfully, "the batch hung on a commit that threw");
    }

    [Fact]
    public void ABatchsTask_IsReactorsOwn_NotAMauiTask()
    {
        var task = AnimationScope.WithAnimationAsync(null, () => { });
        Assert.IsNotType<Task<bool>>(task, exactMatch: false);
        Assert.True(task.IsCompletedSuccessfully);
    }
}
