using Microsoft.UI.Reactor.Maui.Animation;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests.Animation;

/// <summary>A component whose opacity, translation and configuration the test sets from outside, through its state.</summary>
public sealed class Animated : Component
{
    public static Action<double>? SetOpacity;
    public static Action<bool>? SetConfigured;

    public override Element Render()
    {
        var (opacity, setOpacity) = UseState(1.0);
        var (configured, setConfigured) = UseState(true);
        SetOpacity = setOpacity;
        SetConfigured = setConfigured;
        var label = Label("x").AutomationId("x").Opacity(opacity);
        return VStack(configured ? label.Animate(Curve.Linear(320)) : label);
    }
}

/// <summary>Spec 071 §3.7, headless: the ownership machine (§3.4.2–§3.4.3) on MAUI's real Tweener.</summary>
[Collection(nameof(AnimationState))]
public sealed class AnimationOwnershipTests
{
    private static Element Opacity(double? opacity, Curve? curve = null, AnimateProperty properties = AnimateProperty.All, double? scale = null)
    {
        var label = Label("x").AutomationId("x");
        if (opacity is { } o) label = label.Opacity(o);
        if (scale is { } s) label = label.Scale(s);
        return VStack(curve is null ? label : label.Animate(curve, properties));
    }

    // A view Reactor animates (configured, here for scale only), where S9 applies to every channel's change.
    private static readonly Curve Configured = Curve.Linear(160);

    private static List<double> DriverValues(AnimationHarness h, object view, string channel = "Opacity") =>
        [.. h.Writes.Where(w => ReferenceEquals(w.View, view) && w.Channel == channel && w.Source == "driver").Select(w => w.Value)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AChange_Animates_FromThePresentation_AndAMount_DoesNot(bool direct)
    {
        using var h = new AnimationHarness(direct);
        h.Render(Opacity(0.4, Curve.Linear(160)));
        var x = h.Find<IView>("x");
        // The mount: one write, by the handler, and no generation.
        Assert.Equal(1, h.WritesTo(x, "Opacity"));
        Assert.Equal(0, h.WritesTo(x, "Opacity", "driver"));
        Assert.Null(h.Current(x, AnimChannel.Opacity));

        h.Render(Opacity(0.8, Curve.Linear(160)));
        Assert.Equal(0.4, h.Current(x, AnimChannel.Opacity)!.From.X, 9);
        Assert.Equal(0.4, DriverValues(h, x)[0], 9);
        h.Run(160);
        var values = DriverValues(h, x);
        Assert.True(values.Count >= 10, $"{values.Count} writes");
        for (var i = 1; i < values.Count; i++) Assert.True(values[i] > values[i - 1], $"monotonic at {i}: {string.Join(", ", values)}");
        Assert.Equal(0.8, values[^1], 9);
        Assert.Equal(0.8, x.Opacity, 9);
        Assert.Equal(SettleReason.Completed, h.Current(x, AnimChannel.Opacity)!.Reason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheFilter_LetsOtherChannelsWrite_AtOnce(bool direct)
    {
        using var h = new AnimationHarness(direct);
        h.Render(Opacity(1, Curve.Linear(160), AnimateProperty.Opacity, scale: 1));
        var x = h.Find<IView>("x");
        h.Render(Opacity(1, Curve.Linear(160), AnimateProperty.Opacity, scale: 0.5));
        Assert.Equal(0.5, x.Scale);
        Assert.Equal(0, h.WritesTo(x, "Scale", "driver"));
        Assert.Null(h.Current(x, AnimChannel.Scale));
        // Positive control: the channel the filter names tweens.
        h.Render(Opacity(0.2, Curve.Linear(160), AnimateProperty.Opacity, scale: 0.5));
        Assert.NotNull(h.Current(x, AnimChannel.Opacity));
        Assert.True(h.WritesTo(x, "Opacity", "driver") > 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEqualRender_MidTween_WritesNothing(bool direct)
    {
        using var h = new AnimationHarness(direct);
        h.Render(Opacity(1, Curve.Linear(320)));
        var x = h.Find<IView>("x");
        h.Render(Opacity(0, Curve.Linear(320)));
        h.Run(96);
        var before = h.WritesTo(x, "Opacity");
        var shown = x.Opacity;
        for (var i = 0; i < 10; i++) h.Render(Opacity(0, Curve.Linear(320)));
        Assert.Equal(before, h.WritesTo(x, "Opacity"));
        Assert.Equal(shown, x.Opacity, 9);
        // Positive control: a changed target retargets, which writes.
        h.Render(Opacity(0.5, Curve.Linear(320)));
        Assert.True(h.WritesTo(x, "Opacity") > before);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATween_WritesEachChangedValueOnce_AndNothingAtCompletion(bool direct)
    {
        using var h = new AnimationHarness(direct);
        h.Render(Opacity(1, Curve.Linear(300)));
        var x = h.Find<IView>("x");
        h.Render(Opacity(0, Curve.Linear(300)));
        h.Run(320);
        var values = DriverValues(h, x);
        // Every write changes the value (no repeat of the previous one), and the target is written exactly once.
        for (var i = 1; i < values.Count; i++) Assert.NotEqual(values[i - 1], values[i]);
        Assert.Single(values, v => v == 0);
        Assert.Equal(0, values[^1]);
        var after = h.WritesTo(x, "Opacity");
        h.Run(64);
        Assert.Equal(after, h.WritesTo(x, "Opacity"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStepCurve_WritesOnlyTheTicksWhoseValueChanged(bool direct)
    {
        using var h = new AnimationHarness(direct);
        var step = new MauiEaseCurve(TimeSpan.FromMilliseconds(320), new Easing(t => t < 0.5 ? 0 : 1));
        h.Render(Opacity(1, step));
        var x = h.Find<IView>("x");
        h.Render(Opacity(0, step));
        h.Run(352);
        // About twenty ticks but two values (1 until half-way, then 0): each written at most once.
        var values = DriverValues(h, x);
        Assert.InRange(values.Count, 1, 2);
        Assert.Equal(0, values[^1]);
        // Positive control: a linear curve over the same length writes on (nearly) every tick.
        h.Render(Opacity(1, Curve.Linear(320)));
        h.Run(352);
        Assert.True(DriverValues(h, x).Count - values.Count >= 15);
    }

    [Fact]
    public void AControlsStart_WritesFrom_RightAfterTheHandlersTarget_InTheSameTurn()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Curve.Linear(160)));
        var x = h.Find<IView>("x");
        h.Writes.Clear();
        h.Render(Opacity(0.2, Curve.Linear(160)));
        var order = h.Writes.Where(w => ReferenceEquals(w.View, x) && w.Channel == "Opacity").Select(w => w.Source).ToList();
        Assert.Equal(["handler", "driver"], order.Take(2));
        Assert.Equal(1, DriverValues(h, x)[0]);
        // No turn boundary between them: both ran inside the render, and nothing was posted to start it later.
        Assert.Equal(0, h.Host.Scheduler.Pending);
    }

    [Fact]
    public void ADirectStart_SetsTheOverride_BeforeTheHandlersRemap()
    {
        using var h = new AnimationHarness(direct: true);
        h.Render(Opacity(1, Curve.Linear(160)));
        var x = h.Find<DirectView>("x");
        double? shownAtRemap = null;
        DirectView.Written = (view, property) => { if (ReferenceEquals(view, x) && property == "Opacity") shownAtRemap = view.Opacity; };
        h.Render(Opacity(0.2, Curve.Linear(160)));
        // The handler's write of the declared 0.2 maps a view that still shows 1 (the override), so nothing flashes.
        Assert.Equal(1, shownAtRemap);
        Assert.Equal(1, x.Opacity, 9);
        Assert.Equal(0.2, x.Declared(AnimChannel.Opacity).X);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARetarget_SupersedesWithoutAFinalWrite_AndStartsFromThePresentation(bool direct)
    {
        using var h = new AnimationHarness(direct);
        h.Render(Opacity(0, Curve.Linear(160)));
        var x = h.Find<IView>("x");
        h.Render(Opacity(1, Curve.Linear(160)));
        var first = h.Current(x, AnimChannel.Opacity)!;
        h.Run(80);
        var shown = x.Opacity;
        h.Render(Opacity(0.2, Curve.Linear(160)));
        var second = h.Current(x, AnimChannel.Opacity)!;
        h.Drain();
        Assert.Equal(SettleReason.Superseded, first.Reason);
        Assert.Equal(shown, second.From.X, 9);
        Assert.Equal(shown, DriverValues(h, x).Last(), 9);
        h.Run(200);
        Assert.DoesNotContain(1.0, DriverValues(h, x));
        Assert.Equal(0.2, x.Opacity, 9);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClear_IsImmediate_TheOverrideGoesFirst_AndStaleTicksWriteNothing(bool direct)
    {
        using var h = new AnimationHarness(direct);
        h.Render(Opacity(0.2, Curve.Linear(160)));
        var x = h.Find<IView>("x");
        h.Render(Opacity(0.8, Curve.Linear(160)));
        var tween = h.Current(x, AnimChannel.Opacity)!;
        h.Run(64);
        double? shownAtWrite = null;
        if (x is DirectView dv) DirectView.Written = (view, property) => { if (ReferenceEquals(view, x) && property == "Opacity") shownAtWrite = view.Opacity; };
        h.Render(Opacity(null, Curve.Linear(160)));
        h.Drain();
        Assert.Equal(SettleReason.Cancelled, tween.Reason);
        Assert.Equal(1, x.Opacity, 9);
        if (direct) Assert.Equal(1, shownAtWrite);
        var writes = h.WritesTo(x, "Opacity", "driver");
        h.Run(160);
        Assert.Equal(writes, h.WritesTo(x, "Opacity", "driver"));
        Assert.Equal(1, x.Opacity, 9);
    }

    [Fact]
    public void RemovingTheConfiguration_LetsTheRunningTweenFinish_AndTheNextChangeIsImmediate()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Animated>());
        var x = h.Find<IView>("x");
        Animated.SetOpacity!(0);
        h.Drain();
        var tween = h.Current(x, AnimChannel.Opacity)!;
        h.Run(96);
        Animated.SetConfigured!(false);
        h.Drain();
        h.Run(320);
        Assert.Equal(SettleReason.Completed, tween.Reason);
        Assert.Equal(0, x.Opacity, 9);
        var writes = h.WritesTo(x, "Opacity", "driver");
        Animated.SetOpacity!(0.6);
        h.Drain();
        Assert.Equal(0.6, x.Opacity, 9);
        Assert.Equal(writes, h.WritesTo(x, "Opacity", "driver"));
    }

    private static Element Translated(double? x, double? y) =>
        VStack(Label("x") with { Modifiers = new ViewModifiers { AutomationId = "x", TranslationX = x, TranslationY = y, AnimationConfig = new(Curve.Linear(160)) } });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Translation_AnAxisChange_Retargets_AndTheOtherAxisKeepsItsTarget(bool direct)
    {
        using var h = new AnimationHarness(direct);
        h.Render(Translated(0, 0));
        var x = h.Find<IView>("x");
        h.Render(Translated(100, 50));
        h.Run(80);
        var (shownX, shownY) = (x.TranslationX, x.TranslationY);
        h.Render(Translated(20, 50));
        var tween = h.Current(x, AnimChannel.Translation)!;
        Assert.Equal(shownX, tween.From.X, 9);
        Assert.Equal(shownY, tween.From.Y, 9);
        Assert.Equal(50, tween.To.Y);
        h.Run(200);
        Assert.Equal(20, x.TranslationX, 9);
        Assert.Equal(50, x.TranslationY, 9);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Translation_AnAxisCleared_IsWrittenAtOnce_AndTheOtherTweensAlone(bool direct)
    {
        using var h = new AnimationHarness(direct);
        h.Render(Translated(0, 0));
        var x = h.Find<IView>("x");
        h.Render(Translated(100, 50));
        h.Run(80);
        var shownY = x.TranslationY;
        h.Render(Translated(null, 80));
        // X is at its cleared value now, and stays there; Y tweens on from where it was.
        Assert.Equal(0, x.TranslationX, 9);
        var tween = h.Current(x, AnimChannel.Translation)!;
        Assert.False(tween.MoveX);
        Assert.Equal(shownY, tween.From.Y, 9);
        h.Run(80);
        Assert.Equal(0, x.TranslationX, 9);
        Assert.True(x.TranslationY > shownY && x.TranslationY < 80);
        h.Run(200);
        Assert.Equal(80, x.TranslationY, 9);
        // Both axes cleared: immediate.
        h.Render(Translated(30, 30));
        h.Run(40);
        h.Render(Translated(null, null));
        Assert.Equal(0, x.TranslationX, 9);
        Assert.Equal(0, x.TranslationY, 9);
    }

    [Fact]
    public void TheAmbientCurve_BeatsTheConfiguration_NullKeepsIt_AndPassesNeverTakeIt()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Animated>());
        var x = h.Find<IView>("x");
        AnimationScope.WithAnimation(Curve.Linear(80), () => Animated.SetOpacity!(0));
        h.Drain();
        Assert.Equal(80u, h.Current(x, AnimChannel.Opacity)!.Curve.LengthMs);
        AnimationScope.WithAnimation(null, () => Animated.SetOpacity!(0.5));
        h.Drain();
        Assert.Equal(320u, h.Current(x, AnimChannel.Opacity)!.Curve.LengthMs);
    }

    [Fact]
    public void APass_AnimatesOnlyUnderTheHostsOwnConfiguration_NeverTheAmbient()
    {
        var source = ThemeSource.ForTests(AppTheme.Light);
        try
        {
            using var h = new AnimationHarness();
            h.Render(VStack(
                Label("own").AutomationId("own").Themed(LookProperties.View.Opacity, 1.0, 0.5).Animate(Curve.Linear(160)),
                Label("none").AutomationId("none").Themed(LookProperties.View.Opacity, 1.0, 0.5)));
            var own = h.Find<IView>("own");
            var none = h.Find<IView>("none");
            AnimationScope.WithAnimation(Curve.Linear(1000), () => source.Announce(AppTheme.Dark));
            h.Drain();
            Assert.Equal(160u, h.Current(own, AnimChannel.Opacity)!.Curve.LengthMs);
            Assert.Null(h.Current(none, AnimChannel.Opacity));
            Assert.Equal(0.5, none.Opacity, 9);
        }
        finally
        {
            ThemeSource.ForTests(AppTheme.Light);
        }
    }

    private sealed class StyledHolder : Component
    {
        public static Action<double>? Set;

        public override Element Render()
        {
            var (opacity, set) = UseState(1.0);
            Set = set;
            return WithStyles(ElementStyles.Empty.Add(Label("").Opacity(opacity)), Component<SkippedLabels>());
        }
    }

    private sealed class SkippedLabels : Component
    {
        public static int Renders;

        public override Element Render()
        {
            Renders++;
            return VStack(Label("s").AutomationId("s"));
        }
    }

    [Fact]
    public void APassInsideAScopedCommit_NeverTakesTheAmbient()
    {
        using var h = new AnimationHarness();
        h.Render(Component<StyledHolder>());
        var s = h.Find<IView>("s");
        Assert.Equal(1, s.Opacity, 9);
        SkippedLabels.Renders = 0;
        // The style change reaches the label beneath a skipped component through a pass, inside the scope's commit.
        AnimationScope.WithAnimation(Curve.Linear(1000), () => StyledHolder.Set!(0.4));
        h.Drain();
        Assert.Equal(0, SkippedLabels.Renders);
        Assert.Null(h.Current(s, AnimChannel.Opacity));
        Assert.Equal(0.4, s.Opacity, 9);
    }

    // ── Reasons (§3.4.2's table) on the real Tweener ─────────────────────────

    [Fact]
    public void Reasons_CompletedAndReducedMotion_LeaveTheTarget()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Curve.Linear(160)));
        var x = h.Find<IView>("x");
        h.Render(Opacity(0, Curve.Linear(160)));
        var completed = h.Current(x, AnimChannel.Opacity)!;
        h.Run(176);
        Assert.Equal(SettleReason.Completed, completed.Reason);
        Assert.Equal(0, x.Opacity);
        h.Manager.Ticker.SystemEnabled = false;
        h.Render(Opacity(0.7, Curve.Linear(160)));
        var reduced = h.Current(x, AnimChannel.Opacity)!;
        h.Drain();
        Assert.Equal(SettleReason.ReducedMotion, reduced.Reason);
        Assert.Equal(0.7, x.Opacity);
    }

    [Fact]
    public void Reasons_AnAppAbort_IsAppTookOver_AndWritesNothing()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Curve.Linear(160)));
        var x = (VisualElement)h.Find<IView>("x");
        h.Render(Opacity(0, Curve.Linear(160)));
        var tween = h.Current(x, AnimChannel.Opacity)!;
        h.Run(64);
        var shown = x.Opacity;
        var writes = h.WritesTo(x, "Opacity");
        x.AbortAnimation("FadeToAsync");
        h.Drain();
        Assert.Equal(SettleReason.AppTookOver, tween.Reason);
        Assert.Equal(TweenPhase.Held, tween.State.Phase);
        Assert.Equal(shown, x.Opacity, 9);
        Assert.Equal(writes, h.WritesTo(x, "Opacity"));
        // A declared change then runs from the held presentation (S7).
        h.Render(Opacity(0.9, Curve.Linear(160)));
        Assert.Equal(shown, h.Current(x, AnimChannel.Opacity)!.From.X, 9);
    }

    [Fact]
    public async Task Reasons_AnAppSameHandleStart_IsAppTookOver_AndReactorsStartCompletesTheAppsTask()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Curve.Linear(160)));
        var x = (VisualElement)h.Find<IView>("x");
        h.Render(Opacity(0, Curve.Linear(160)));
        var tween = h.Current(x, AnimChannel.Opacity)!;
        h.Run(32);
        var app = h.AppFade(x, 0.5, 200);
        h.Drain();
        Assert.Equal(SettleReason.AppTookOver, tween.Reason);
        h.Run(64);
        // S8: Reactor's next start aborts the app's animation, whose task completes with true, as a second FadeToAsync would.
        h.Render(Opacity(0.9, Curve.Linear(160)));
        Assert.True(app.IsCompleted);
        Assert.True(await app);
        h.Run(200);
        Assert.Equal(0.9, x.Opacity, 9);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reasons_TeardownWritesNothingMore(bool direct)
    {
        using var h = new AnimationHarness(direct);
        h.Render(Opacity(1, Curve.Linear(160)));
        var x = h.Find<IView>("x");
        h.Render(Opacity(0, Curve.Linear(160)));
        var tween = h.Current(x, AnimChannel.Opacity)!;
        h.Run(48);
        var writes = h.WritesTo(x, "Opacity", "driver");
        h.Host.Root.Unmount();
        h.Drain();
        Assert.Equal(SettleReason.Teardown, tween.Reason);
        h.Run(160);
        Assert.Equal(writes, h.WritesTo(x, "Opacity", "driver"));
    }

    [Fact]
    public void TheStartBarrier_ProcessesASettlementInsideAnimate_AfterItReturns()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Curve.Linear(160)));
        var x = h.Find<IView>("x");
        h.Manager.Ticker.SystemEnabled = false;
        h.Render(Opacity(0, Curve.Linear(160)));
        var tween = h.Current(x, AnimChannel.Opacity)!;
        // Settled inside Animate, flagged there; processed once the render returned, not inside MAUI's stack.
        Assert.True(tween.SettledDuringStart);
        Assert.Equal(SettleReason.ReducedMotion, tween.Reason);
        Assert.Equal(TweenPhase.Idle, tween.State.Phase);
        Assert.Equal(0, x.Opacity);
    }

    [Fact]
    public void TheStartBarrier_AStaleFinishedInsideAnimate_SettlesOnlyItsOwnGeneration()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Curve.Linear(160)));
        var x = h.Find<IView>("x");
        h.Render(Opacity(0, Curve.Linear(160)));
        var first = h.Current(x, AnimChannel.Opacity)!;
        h.Run(48);
        h.Render(Opacity(0.5, Curve.Linear(160)));
        var second = h.Current(x, AnimChannel.Opacity)!;
        h.Drain();
        Assert.Equal(SettleReason.Superseded, first.Reason);
        Assert.False(second.Settled);
        h.Run(176);
        Assert.Equal(SettleReason.Completed, second.Reason);
    }

    [Fact]
    public void S9_AChangedValueAbortsTheHandleOnce_AnUnchangedRenderAbortsNothing()
    {
        using var h = new AnimationHarness();
        h.CountAborts();
        h.Render(Opacity(1, Configured, AnimateProperty.Scale));
        var x = h.Find<IView>("x");
        for (var i = 0; i < 5; i++) h.Render(Opacity(1, Configured, AnimateProperty.Scale));
        Assert.Empty(h.Aborts);
        h.Render(Opacity(0.5, Configured, AnimateProperty.Scale));
        Assert.Single(h.Aborts, a => ReferenceEquals(a.Target, x) && a.Channel == AnimChannel.Opacity);
    }

    [Fact]
    public void S9_ADeclaredChange_StopsAnAppAnimation_AndItsValueStays()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Configured, AnimateProperty.Scale));
        var x = (VisualElement)h.Find<IView>("x");
        var app = h.AppFade(x, 0, 1000);
        h.Run(300);
        h.Render(Opacity(0.5, Configured, AnimateProperty.Scale));
        Assert.True(app.IsCompleted);
        h.Run(1000);
        Assert.Equal(0.5, x.Opacity, 9);
    }

    // S9's scope (pr-review): a view Reactor doesn't animate keeps 4d-1's behaviour. Its render is posted, so a state
    // change followed in the same turn by the app's own fade must leave the fade running.
    [Fact]
    public async Task S9_APlainViewsDeclaredChange_LeavesAnAppFadeStartedInTheSameTurn()
    {
        using var h = new AnimationHarness();
        h.Render(Component<Animated>());
        Animated.SetConfigured!(false);
        h.Drain();
        var x = (VisualElement)h.Find<IView>("x");
        Animated.SetOpacity!(0);
        var fade = h.AppFade(x, 0, 500);
        h.Drain();
        Assert.False(fade.IsCompleted);
        Assert.True(x.AnimationIsRunning("FadeToAsync"));
        h.Run(520);
        Assert.True(fade.IsCompletedSuccessfully);
        Assert.False(await fade);
        Assert.Equal(0, x.Opacity, 9);
    }

    [Fact]
    public void R4_AnAppThatRestartsOnceWhenCancelled_EndsAfterMauisSecondPass()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Configured, AnimateProperty.Scale));
        var x = (VisualElement)h.Find<IView>("x");
        var restarted = 0;
        void Start() => h.AppAnimate(x, "FadeToAsync", v => x.Opacity = 1 - v, 1000, (_, cancelled) =>
        {
            if (cancelled && restarted++ == 0) Start();
        });
        Start();
        h.Run(100);
        h.Render(Opacity(0.5, Configured, AnimateProperty.Scale));
        // Two cancellations: the original's (which restarted once) and the restart's, in MAUI's second pass.
        Assert.Equal(2, restarted);
        h.Run(1100);
        Assert.Equal(0.5, x.Opacity, 9);
    }

    [Fact]
    public void ExactlyOnce_ASecondFinishedForOneGeneration_IsIgnored()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Curve.Linear(160)));
        var x = (VisualElement)h.Find<IView>("x");
        h.Render(Opacity(0, Curve.Linear(160)));
        var tween = h.Current(x, AnimChannel.Opacity)!;
        var operation = tween.Operation!;
        h.Run(176);
        Assert.Equal(SettleReason.Completed, tween.Reason);
        Assert.Equal(0, operation.Unsettled);
        Assert.True(operation.Completed);
        // MAUI invokes finished again for the same generation (C17 (a)'s double invocation), simulated.
        var finished = typeof(Microsoft.UI.Reactor.Hosting.ReactorRoot).GetMethod("Finished", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        tween.Aborting = SettleReason.Cancelled;
        finished.Invoke(h.Host.Root, [tween]);
        h.Drain();
        Assert.Equal(SettleReason.Completed, tween.Reason);
        Assert.Equal(0, operation.Unsettled);
    }

    /// <summary>
    /// Makes a real C17 (a) orphan of Reactor's next generation: an app animation on the same animatable and handle starts
    /// Reactor's generation from inside its final callback; MAUI then deletes Reactor's entry, which never writes or
    /// finishes.
    /// </summary>
    private static Tween OrphanNextGeneration(AnimationHarness h, IView x, IAnimatable animatable, double target)
    {
        var ones = 0;
        Tween? tween = null;
        h.AppAnimate(animatable, "FadeToAsync", v =>
        {
            if (v >= 1 && ++ones == 2)
            {
                h.Render(Opacity(target, Curve.Linear(160)));
                tween = h.Current(x, AnimChannel.Opacity);
            }
        }, 48);
        h.Run(64);
        Assert.NotNull(tween);
        Assert.False(tween!.Settled);
        Assert.False(animatable.AnimationIsRunning("FadeToAsync"));
        return tween;
    }

    [Fact]
    public void C17a_AThemePassFromInsideTheFinalWrite_StartsAfterUnwinding_AndCompletes()
    {
        var source = ThemeSource.ForTests(AppTheme.Light);
        try
        {
            using var h = new AnimationHarness();
            Element Tree(double o) => VStack(Label("x").AutomationId("x").Opacity(o).Themed(LookProperties.View.Scale, 1.0, 0.5).Animate(Curve.Linear(160)));
            h.Render(Tree(1));
            var x = (VisualElement)h.Find<IView>("x");
            h.Render(Tree(0));
            var announced = false;
            // App code on the final write announces a theme change (the pass retargets the scale channel, under the same
            // view): inside MAUI's final callback, so the pass must wait until the stack unwinds.
            x.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(VisualElement.Opacity) && x.Opacity == 0 && !announced)
                {
                    announced = true;
                    source.Announce(AppTheme.Dark);
                    Assert.Null(h.Current(x, AnimChannel.Scale));
                }
            };
            h.Run(176);
            Assert.True(announced);
            var scale = h.Current(x, AnimChannel.Scale)!;
            Assert.NotNull(scale);
            Assert.True(x.AnimationIsRunning("ScaleToAsync"));
            h.Run(200);
            Assert.Equal(SettleReason.Completed, scale.Reason);
            Assert.Equal(0.5, x.Scale, 9);
        }
        finally
        {
            ThemeSource.ForTests(AppTheme.Light);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void C17a_AThemePassRetargetingTheSameChannelFromItsFinalWrite_StartsAfterUnwinding_AndCompletes(bool appRenders)
    {
        var source = ThemeSource.ForTests(AppTheme.Light);
        try
        {
            using var h = new AnimationHarness();
            h.Render(VStack(Label("x").AutomationId("x").Themed(LookProperties.View.Opacity, 1.0, 0.5).Animate(Curve.Linear(160))));
            var x = (VisualElement)h.Find<IView>("x");
            source.Announce(AppTheme.Dark);
            h.Drain();
            var first = h.Current(x, AnimChannel.Opacity)!;
            var announced = false;
            Tween? insideCallback = null;
            var startedInside = false;
            // App code on the pass's final write announces the theme back: the retarget of the same channel and handle
            // must wait for MAUI's final callback to unwind, or MAUI deletes its entry (C17 (a)).
            x.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(VisualElement.Opacity) && Math.Abs(x.Opacity - 0.5) < 1e-9 && !announced)
                {
                    announced = true;
                    source.Announce(AppTheme.Light);
                    // The app also renders from there: the commit's transaction exit must not run the pass inside the callback.
                    if (appRenders) h.Render(VStack(Label("x").AutomationId("x").Themed(LookProperties.View.Opacity, 1.0, 0.5).Animate(Curve.Linear(160))));
                    insideCallback = h.Current(x, AnimChannel.Opacity);
                    startedInside = !ReferenceEquals(first, insideCallback) && insideCallback?.Animatable is not null;
                }
            };
            h.Run(176);
            Assert.True(announced);
            // Inside the callback no MAUI animation was started: either nothing was planned yet (the pass waits), or the
            // app's commit planned the generation and its start is queued (R-1).
            Assert.False(startedInside, "a start ran inside MAUI's callback");
            var second = h.Current(x, AnimChannel.Opacity)!;
            Assert.NotSame(first, second);
            Assert.True(x.AnimationIsRunning("FadeToAsync"));
            h.Run(200);
            Assert.Equal(SettleReason.Completed, second.Reason);
            Assert.Equal(1, x.Opacity, 9);
        }
        finally
        {
            ThemeSource.ForTests(AppTheme.Light);
        }
    }

    [Fact]
    public void AnAbortRequestedInsideACallback_IsQueued_AndTheDeclaredValueIsWrittenAgainAfterIt()
    {
        using var h = new AnimationHarness();
        Element Tree(double opacity, double scale) => VStack(Label("x").AutomationId("x").Opacity(opacity).Scale(scale).Animate(Curve.Linear(160), AnimateProperty.Opacity));
        h.Render(Tree(1, 1));
        var x = (VisualElement)h.Find<IView>("x");
        h.Render(Tree(0, 1));
        // The app's scale animation ticks after Reactor's opacity tween in each frame (added later).
        h.AppAnimate(x, "ScaleToAsync", v => x.Scale = 1 + v, 1000);
        var abortsInside = 0;
        var aborts = 0;
        Microsoft.UI.Reactor.Maui.Animation.AnimationDriver.Aborted = (_, channel) =>
        {
            if (channel != AnimChannel.Scale) return;
            aborts++;
            if (Microsoft.UI.Reactor.Maui.Animation.AnimationDriver.InCallback) abortsInside++;
        };
        var rendered = false;
        // On the opacity tween's final write, the app declares scale 0.5 (immediate): S9's abort of the app's animation
        // is queued until MAUI's callback unwinds (R-1), and the app's tick in the same frame lands over the handler's write.
        x.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(VisualElement.Opacity) && x.Opacity == 0 && !rendered)
            {
                rendered = true;
                h.Render(Tree(0, 0.5));
            }
        };
        h.Run(176);
        Assert.True(rendered);
        Assert.Equal(0, abortsInside);
        Assert.Equal(1, aborts);
        Assert.False(x.AnimationIsRunning("ScaleToAsync"));
        Assert.Equal(0.5, x.Scale, 9);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATick_AllocatesNoMoreThanMauisOwnAnimation(bool direct)
    {
        using var h = new AnimationHarness(direct);
        h.Render(VStack(Label("x").AutomationId("x").Opacity(1).Animate(Curve.Linear(4000))));
        var x = h.Find<IView>("x");
        var y = new Microsoft.Maui.Controls.Label();
        // The harness's recorders allocate; switch them off while measuring.
        AnimationDriver.Written = null;
        Microsoft.UI.Reactor.Maui.Handlers.Props.Written = null;
        DirectView.Written = null;
        long Ticks()
        {
            h.Manager.Advance(16);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 50; i++) h.Manager.Advance(16);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        // Reactor's tween alone, then MAUI's own animation alone on the same manager: Reactor's step adds nothing.
        h.Render(VStack(Label("x").AutomationId("x").Opacity(0).Animate(Curve.Linear(4000))));
        h.Manager.Advance(160);
        var reactor = Ticks();
        Assert.True(h.Current(x, AnimChannel.Opacity) is { Settled: false }, "positive control: Reactor's tween ran throughout");
        // An immediate change cancels Reactor's tween (with the configuration removed, an equal value would let it run on).
        h.Render(VStack(Label("x").AutomationId("x").Opacity(0.5)));
        h.Drain();
        Assert.Null(h.Current(x, AnimChannel.Opacity) is { Settled: false } running ? running : null);
        // MAUI's own: the same Tweener, rate and length, its callback writing a Controls view's opacity (FadeToAsync's work)
        // or, against a direct view (whose presentation has no MAUI equivalent), doing nothing.
        h.AppAnimate(y, "FadeToAsync", direct ? static _ => { } : v => y.Opacity = 1 - v, 4000);
        h.Manager.Advance(160);
        var maui = Ticks();
        Assert.True(reactor <= maui, $"Reactor's tween allocated {reactor} B over 50 ticks, MAUI's own {maui} B");
    }

    // R-1's cap: settlement work that keeps queueing more is reported once; after eight drains what is queued runs at
    // once and anything it queues is posted, so the UI thread is never held in the fallback.
    [Fact]
    public void ADrainThatKeepsQueueing_ReportsOnce_RunsBoundedPerPost_AndEmpties()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1));
        h.Drain();
        var root = h.Host.Root;
        var enqueue = typeof(Microsoft.UI.Reactor.Hosting.ReactorRoot).GetMethod("Enqueue", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var runs = 0;
        void Work()
        {
            if (++runs < 1000) enqueue.Invoke(root, [(Action)Work]);
        }
        enqueue.Invoke(root, [(Action)Work]);
        for (var i = 0; i < 9; i++) h.Host.Scheduler.RunOne();
        Assert.InRange(runs, 9, 20);
        h.Drain();
        Assert.Equal(1000, runs);
        Assert.Single(h.Reports, r => r.StartsWith("Drain", StringComparison.Ordinal));
        Assert.Equal(0, h.Host.Scheduler.Pending);
    }

    // Deviation 4's queued start: requested inside a MAUI callback, then superseded (a newer change) or cancelled (an
    // immediate one) before the drain, it settles without ever calling MAUI's Animate, and the successor keeps running.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AQueuedStart_SupersededOrCancelledBeforeTheDrain_NeverAnimates(bool supersede)
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Curve.Linear(320)));
        var x = (VisualElement)h.Find<IView>("x");
        AnimationDriver.EnterCallback();
        try
        {
            h.Host.Root.Render(Opacity(0, Curve.Linear(320)));
        }
        finally
        {
            AnimationDriver.ExitCallback();
        }
        var queued = h.Current(x, AnimChannel.Opacity)!;
        Assert.Null(queued.Animatable);
        h.Host.Root.Render(supersede ? Opacity(0.5, Curve.Linear(320)) : Opacity(0.5));
        var successor = h.Current(x, AnimChannel.Opacity);
        h.Drain();
        Assert.True(queued.Settled);
        Assert.Equal(supersede ? SettleReason.Superseded : SettleReason.Cancelled, queued.Reason);
        Assert.Null(queued.Animatable);
        if (supersede)
        {
            Assert.NotSame(queued, successor);
            Assert.False(successor!.Settled, $"the successor settled: {successor.Reason}, same as queued {ReferenceEquals(successor, queued)}");
            Assert.True(x.AnimationIsRunning("FadeToAsync"));
            h.Run(336);
        }
        Assert.Equal(0.5, x.Opacity, 9);
    }

    private sealed class InlineScheduler : Microsoft.UI.Reactor.Hosting.IRenderScheduler
    {
        public bool CheckAccess() => true;
        public void Post(Action work) => work();
    }

    [Fact]
    public void ASchedulerThatRunsPostsInline_DoesntRecurseOutOfACallback()
    {
        using var h = new AnimationHarness();
        object? native = null;
        var root = new Microsoft.UI.Reactor.Hosting.ReactorRoot(h.Registry, new InlineScheduler(), n => native = n);
        root.Render(Opacity(1, Curve.Linear(160)));
        root.Render(Opacity(0, Curve.Linear(160)));
        // The final callback settles the generation and asks for a drain from inside MAUI's stack: a post that runs inline.
        h.Manager.Advance(176);
        var x = (IView)((IVisualTreeElement)native!).GetVisualChildren().Single();
        Assert.Equal(0, x.Opacity, 9);
        // The next render drains what waited.
        root.Render(Opacity(0, Curve.Linear(160)));
        root.Unmount();
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference TweenThenUnmount(AnimationHarness h)
    {
        h.Render(Opacity(1, Curve.Linear(1000)));
        var x = h.Find<IView>("x");
        h.Render(Opacity(0, Curve.Linear(1000)));
        h.Run(64);
        h.Host.Root.Unmount();
        h.Drain();
        return new WeakReference(x);
    }

    [Fact]
    public void APendingWatchdog_KeepsATornDownViewNoLongerAlive()
    {
        using var h = new AnimationHarness();
        var weak = TweenThenUnmount(h);
        // The harness's own records hold views; only the watchdog's timer may remain.
        h.Writes.Clear();
        h.Releases.Clear();
        h.Aborts.Clear();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.NotEmpty(h.Timers);
        Assert.False(weak.IsAlive, "the pending watchdog timer kept the torn-down view alive");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWatchdog_SettlesAnOrphan_WritingOnlyWhereOwnershipIsProven(bool direct)
    {
        using var h = new AnimationHarness(direct);
        h.Render(Opacity(1, Curve.Linear(160)));
        var x = h.Find<IView>("x");
        // One earlier animation, so the direct view's token exists.
        h.Render(Opacity(0.9, Curve.Linear(160)));
        h.Run(176);
        var animatable = x as IAnimatable ?? h.NodeOf(x).Anim!.Token;
        var tween = OrphanNextGeneration(h, x, animatable, 0);
        var writes = h.WritesTo(x, "Opacity", "driver");
        var shown = x.Opacity;
        h.Run(320);
        Assert.Equal(writes, h.WritesTo(x, "Opacity", "driver"));
        h.FireTimers();
        Assert.Equal(SettleReason.Watchdog, tween.Reason);
        Assert.Single(h.Reports, r => r.StartsWith("Watchdog", StringComparison.Ordinal));
        if (direct)
        {
            // Its override was still this generation's: the target is written, once.
            Assert.Equal(writes + 1, h.WritesTo(x, "Opacity", "driver"));
            Assert.Equal(0, x.Opacity, 9);
        }
        else
        {
            // Its property still holds the value this generation last wrote: nobody else wrote it, so the target is too.
            Assert.Equal(shown, h.Current(x, AnimChannel.Opacity)!.LastWritten!.Value.X, 9);
            Assert.Equal(writes + 1, h.WritesTo(x, "Opacity", "driver"));
            Assert.Equal(0, x.Opacity, 9);
        }
    }

    // Android: the platform cancels the ticker for a zero duration scale before MAUI sees SystemEnabled turn false, so
    // MAUI never force-finishes the tween; it just stops ticking. The watchdog proves ownership by value and lands it.
    [Fact]
    public void TheWatchdog_LandsAControlsTweenMauiStoppedTicking_WhenTheValueIsStillItsLastWrite()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Curve.Linear(1500)));
        var x = (VisualElement)h.Find<IView>("x");
        h.Render(Opacity(0, Curve.Linear(1500)));
        h.Run(160);
        var tween = h.Current(x, AnimChannel.Opacity)!;
        var stopped = x.Opacity;
        Assert.InRange(stopped, 0.05, 0.95);
        h.Manager.Ticker.SystemEnabled = false;
        h.Manager.Ticker.Stop();
        h.Drain();
        Assert.Equal(stopped, x.Opacity, 9);
        Assert.False(tween.Settled);
        h.FireTimers();
        Assert.Equal(SettleReason.Watchdog, tween.Reason);
        Assert.Equal(0, x.Opacity, 9);
        Assert.Single(h.Reports, r => r.StartsWith("Watchdog", StringComparison.Ordinal));
    }

    // Positive control for ownership by value: any other write since the tween's last one keeps F5's no-write settle.
    [Fact]
    public void TheWatchdog_WritesNothing_WhenTheValueChangedSinceItsLastWrite()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Curve.Linear(1500)));
        var x = (VisualElement)h.Find<IView>("x");
        h.Render(Opacity(0, Curve.Linear(1500)));
        h.Run(160);
        var tween = h.Current(x, AnimChannel.Opacity)!;
        h.Manager.Ticker.SystemEnabled = false;
        h.Manager.Ticker.Stop();
        x.Opacity = 0.42;
        h.FireTimers();
        Assert.Equal(SettleReason.Watchdog, tween.Reason);
        Assert.Equal(0.42, x.Opacity, 9);
    }

    // R-3's deadline: the tween's length plus max(length, 500 ms) — the floor for short tweens, double for long ones.
    [Theory]
    [InlineData(160, 660)]
    [InlineData(499, 999)]
    [InlineData(501, 1002)]
    [InlineData(1000, 2000)]
    public void TheWatchdogsDeadline_IsTheLengthPlusTheLargerOfTheLengthAnd500ms(int length, int deadline)
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Curve.Linear(length)));
        h.Timers.Clear();
        h.Render(Opacity(0, Curve.Linear(length)));
        Assert.Equal([deadline], h.Timers.Select(t => t.DelayMs));
    }

    [Fact]
    public async Task TheWatchdog_LeavesALaterAppAnimationAlone()
    {
        using var h = new AnimationHarness();
        h.Render(Opacity(1, Curve.Linear(160)));
        var x = (VisualElement)h.Find<IView>("x");
        var tween = OrphanNextGeneration(h, x, x, 0);
        // The orphan's tweener runs out first: while it runs, MAUI hands its end to whatever entry holds the handle (an
        // app animation started meanwhile would be finished by it, MAUI's own hazard).
        h.Run(200);
        h.Writes.Clear();
        h.CountAborts();
        var app = h.AppFade(x, 0.2, 2000);
        h.Run(400);
        h.FireTimers();
        Assert.Equal(SettleReason.Watchdog, tween.Reason);
        Assert.Equal(0, h.WritesTo(x, "Opacity", "driver"));
        Assert.Empty(h.Aborts);
        Assert.False(app.IsCompleted);
        h.Run(1700);
        Assert.True(app.IsCompleted);
        Assert.False(await app);
        Assert.Equal(0.2, x.Opacity, 9);
    }
}
