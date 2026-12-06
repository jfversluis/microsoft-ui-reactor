using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiEntry = Microsoft.Maui.Controls.Entry;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MauiStack = Microsoft.Maui.Controls.VerticalStackLayout;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>A scheduler whose thread check a test can turn off, as for a root on another window's dispatcher.</summary>
public sealed class SwitchableScheduler : IRenderScheduler
{
    private readonly Queue<Action> _queue = new();
    public bool OnThread { get; set; } = true;
    public bool CheckAccess() => OnThread;
    public void Post(Action work) => _queue.Enqueue(work);

    public void Drain()
    {
        OnThread = true;
        while (_queue.TryDequeue(out var work)) work();
    }
}

/// <summary>Spec 905 §2.5 and §2.6: theme values, the look patch, the theme authority and its transactions.</summary>
[Collection(nameof(GlobalLookState))]
public sealed class ThemeTests : IDisposable
{
    private static readonly Color LightRed = Colors.Red;
    private static readonly Color DarkBlue = Colors.Blue;
    private static readonly AppThemeValue<Color> Themed = AppThemeValue.Of(LightRed, DarkBlue);
    private readonly ThemeSource _source = ThemeSource.ForTests(AppTheme.Light);

    public void Dispose() => ThemeSource.ForTests(AppTheme.Light);

    private static TestHost Controls() => new(MauiHandlers.CreateRegistry());
    private static TestHost Direct() => new(DirectHandlers.CreateRegistry());

    /// <summary>Counts writes of <paramref name="property"/> to <paramref name="target"/>.</summary>
    private static Func<int> Writes(BindableObject target, BindableProperty property)
    {
        var count = 0;
        target.PropertyChanged += (_, e) => { if (e.PropertyName == property.PropertyName) count++; };
        return () => count;
    }

    [Theory]
    [InlineData(AppTheme.Light)]
    [InlineData(AppTheme.Dark)]
    public void Projection_AtMount_OnBothRegistries(AppTheme theme)
    {
        ThemeSource.ForTests(theme);
        var expected = theme == AppTheme.Dark ? DarkBlue : LightRed;
        Assert.Equal(expected, Controls().Render(Label("x").TextColor(Themed)).View<MauiLabel>().TextColor);
        Assert.Equal(expected, Direct().Render(Label("x").TextColor(Themed)).View<DirectLabel>().TextColor);
    }

    // A host leaves the theme set when its last binding goes, so later switches don't visit it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHostWhoseBindingGoes_LeavesTheThemeSet(bool direct)
    {
        var host = direct ? Direct() : Controls();
        host.Render(VStack(Label("x").TextColor(Themed), Label("y")));
        Assert.Equal(1, host.Root.ThemedHostCount);

        host.Render(VStack(Label("x").TextColor(Colors.Green), Label("y")));
        Assert.Equal(0, host.Root.ThemedHostCount);

        // Positive control: binding it again enrols it again.
        host.Render(VStack(Label("x").TextColor(Themed), Label("y")));
        Assert.Equal(1, host.Root.ThemedHostCount);
    }

    [Fact]
    public void ASwitch_RewritesThemedViews_WithoutRendering_OnBothRegistries()
    {
        var controls = Controls().Render(Component<Counting>());
        var direct = Direct().Render(Label("x").BackgroundColor(Themed).TextColor(Themed));
        var label = controls.View<MauiLabel>();
        Counting.Renders = 0;

        _source.Announce(AppTheme.Dark);

        Assert.Equal(DarkBlue, label.TextColor);
        Assert.Equal(DarkBlue, direct.View<DirectLabel>().TextColor);
        Assert.Equal(DarkBlue, ((SolidPaint)direct.View<DirectLabel>().Background!).Color);
        Assert.Equal(0, Counting.Renders);
        _source.Announce(AppTheme.Light);
        Assert.Equal(LightRed, label.TextColor);
        // Positive control: the counter counts an ordinary render.
        controls.Render(VStack(Component<Counting>()));
        Assert.Equal(1, Counting.Renders);
    }

    public sealed class Counting : Component
    {
        public static int Renders;

        public override Element Render()
        {
            Renders++;
            return Label("x").TextColor(Themed);
        }
    }

    [Fact]
    public void LiteralWins_InBothOrders_AndASwitchWritesNothingToIt()
    {
        var host = Controls().Render(VStack(
            Label("a").TextColor(Colors.Green).TextColor(Themed).BackgroundColor(Themed),
            Label("b").TextColor(Themed).TextColor(Colors.Green)));
        var stack = host.View<MauiStack>();
        var a = (MauiLabel)stack[0];
        var b = (MauiLabel)stack[1];
        Assert.Equal(Colors.Green, a.TextColor);
        Assert.Equal(Colors.Green, b.TextColor);
        // Primary patch writes, counted at the writer: an equal value written again raises no PropertyChanged.
        var patched = new List<(object, LookProperty)>();
        Look.PatchWritten = (target, property) => patched.Add((target, property));
        var backgroundWrites = Writes(a, VisualElement.BackgroundColorProperty);

        try
        {
            _source.Announce(AppTheme.Dark);
        }
        finally
        {
            Look.PatchWritten = null;
        }

        Assert.DoesNotContain(patched, w => w.Item2 == LookProperties.Text.TextColor);
        Assert.Contains(patched, w => ReferenceEquals(w.Item1, a) && w.Item2 == LookProperties.View.BackgroundColor);
        Assert.Equal(Colors.Green, a.TextColor);
        // Positive control: the unoverridden binding on the same element is written.
        Assert.Equal(1, backgroundWrites());
        Assert.Equal(DarkBlue, a.BackgroundColor);
    }

    [Fact]
    public void AWithAssignment_IsALiteral_AndRemovingTheLiteralRevealsTheBinding()
    {
        var host = Controls().Render(Label("a").TextColor(Themed) with { TextColor = Colors.Green });
        var label = host.View<MauiLabel>();
        Assert.Equal(Colors.Green, label.TextColor);

        host.Render(Label("a").TextColor(Themed));
        Assert.Equal(LightRed, label.TextColor);

        // While overridden, switches write nothing; once the literal is gone, the next switch writes.
        host.Render(Label("a").TextColor(Themed).TextColor(Colors.Green));
        var writes = Writes(label, MauiLabel.TextColorProperty);
        _source.Announce(AppTheme.Dark);
        _source.Announce(AppTheme.Light);
        Assert.Equal(0, writes());
        host.Render(Label("a").TextColor(Themed));
        _source.Announce(AppTheme.Dark);
        Assert.Equal(DarkBlue, label.TextColor);
    }

    [Fact]
    public void OneBindingPerProperty_TheLaterWins()
    {
        var other = AppThemeValue.Of(Colors.Yellow, Colors.Purple);
        var twice = Label("a").TextColor(Themed).Themed(LookProperties.Text.TextColor, other);
        Assert.Single(twice.ThemeBindings!);
        Assert.Equal(Colors.Yellow, Controls().Render(twice).View<MauiLabel>().TextColor);
        Assert.Equal(Label("a").TextColor(other), Label("a").TextColor(Themed).TextColor(other));
    }

    [Fact]
    public void TheLookPatch_RunsNoUpdate_NoConfigure_AndRestoresNoDrift()
    {
        var configured = 0;
        var host = Controls().Render(Entry("declared").TextColor(Themed).Set<EntryElement, MauiEntry>(_ => configured++));
        var entry = host.View<MauiEntry>();
        // Native drift the controlled value restores (a restore configures too); then drift left pending.
        entry.Text = "typed";
        host.Scheduler.Drain();
        configured = 0;
        entry.Text = "typed again";

        _source.Announce(AppTheme.Dark);

        Assert.Equal(DarkBlue, entry.TextColor);
        Assert.Equal("typed again", entry.Text);
        Assert.Equal(0, configured);
        // Positive control: an ordinary render configures and restores.
        host.Render(Entry("declared").TextColor(Themed).Set<EntryElement, MauiEntry>(_ => configured++));
        host.Scheduler.Drain();
        Assert.True(configured >= 1);
        Assert.Equal("declared", entry.Text);
    }

    [Fact]
    public void AfterAPatch_AnOrdinaryUpdateDiffsFromThePatchedValues()
    {
        var host = Controls().Render(Label("a").TextColor(Themed));
        var label = host.View<MauiLabel>();
        _source.Announce(AppTheme.Dark);
        var writes = Writes(label, MauiLabel.TextColorProperty);

        host.Render(Label("b").TextColor(Themed));

        Assert.Equal(0, writes());
        Assert.Equal(DarkBlue, label.TextColor);
    }

    [Fact]
    public void ASwitchInsideThePass_ReRunsIt_EndingOnTheNewestTheme()
    {
        var host = Controls().Render(VStack(Label("a").TextColor(Themed), Label("b").TextColor(Themed)));
        var stack = host.View<MauiStack>();
        var a = (MauiLabel)stack[0];
        var b = (MauiLabel)stack[1];
        var nested = false;
        a.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MauiLabel.TextColor) || nested) return;
            nested = true;
            _source.Announce(AppTheme.Light);
        };
        var bWrites = Writes(b, MauiLabel.TextColorProperty);

        _source.Announce(AppTheme.Dark);

        Assert.Equal(LightRed, a.TextColor);
        Assert.Equal(LightRed, b.TextColor);
        Assert.True(bWrites() <= 2, $"b written {bWrites()} times");
    }

    internal sealed record Announcing(ThemeSource Source, Func<int> Passes, List<int> PassesAtAnnouncement);

    internal sealed class AnnouncesWhileRendering : Component<Announcing>
    {
        public override Element Render()
        {
            Props.Source.Announce(AppTheme.Dark);
            Props.PassesAtAnnouncement.Add(Props.Passes());
            return Label("late").TextColor(Themed);
        }
    }

    [Fact]
    public void AChangeDuringTheFirstMount_IsDeferredToTheEnd_AndEndsWithEveryNodeOnTheNewTheme()
    {
        var host = Controls();
        var during = new List<int>();
        host.Render(VStack(Label("early").TextColor(Themed), Component<AnnouncesWhileRendering, Announcing>(new(_source, () => host.Root.ThemePassCount, during))));
        var stack = host.View<MauiStack>();
        Assert.Equal(DarkBlue, ((MauiLabel)stack[0]).TextColor);
        Assert.Equal(DarkBlue, ((MauiLabel)stack[1]).TextColor);
        // No pass inside the commit; one at its end.
        Assert.Equal([0], during);
        Assert.Equal(1, host.Root.ThemePassCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACellRecycledDuringAFlip_IsNotWrittenOnceRetired_AndItsNewItemIsOnTheNewTheme(bool reuse)
    {
        var items = new[] { new Item("a", "A"), new Item("b", "B") };
        var host = Controls().Render(VStack(
            Label("trigger").TextColor(Themed),
            CollectionView(items, i => i.Id, i => Label(i.Title).TextColor(Themed)) with { ReuseItemTrees = reuse }));
        var stack = host.View<MauiStack>();
        var trigger = (MauiLabel)stack[0];
        var view = (CollectionView)stack[1];
        var source = (System.Collections.IList)view.ItemsSource;
        var cell = (ContentView)view.ItemTemplate.CreateContent();
        cell.BindingContext = source[0];
        var a = (MauiLabel)cell.Content;
        var aWrites = Writes(a, MauiLabel.TextColorProperty);
        var recycled = false;
        trigger.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MauiLabel.TextColor) || recycled) return;
            recycled = true;
            cell.BindingContext = null;
            cell.BindingContext = source[1];
        };

        _source.Announce(AppTheme.Dark);

        var b = (MauiLabel)cell.Content;
        Assert.True(recycled);
        Assert.Equal("B", b.Text);
        Assert.Equal(DarkBlue, b.TextColor);
        if (!reuse)
        {
            Assert.NotSame(a, b);
            Assert.Equal(0, aWrites());
        }
    }

    [Fact]
    public void AThrowingWrite_GoesToTheBoundary_LaterNodesItUnmountedAreNotWritten_AndALaterSwitchRetries()
    {
        var fail = true;
        var errors = 0;
        var host = Controls().Render(ErrorBoundary(
            VStack(Label("a").TextColor(Themed), Label("b").TextColor(Themed)),
            _ => { errors++; return Label("fallback").TextColor(Themed); }));
        var stack = host.View<MauiStack>();
        var a = (MauiLabel)stack[0];
        var b = (MauiLabel)stack[1];
        a.PropertyChanged += (_, e) => { if (fail && e.PropertyName == nameof(MauiLabel.TextColor)) throw new InvalidOperationException("boom"); };
        var bWrites = Writes(b, MauiLabel.TextColorProperty);

        _source.Announce(AppTheme.Dark);
        host.Scheduler.Drain();

        Assert.Equal("fallback", host.View<MauiLabel>().Text);
        Assert.Equal(0, bWrites());
        Assert.Equal(1, errors);
        // A later switch: every error unmounts the failed node in this engine (a boundary's fallback replaces it, or
        // the root fails), so what the next pass must patch is the tree that replaced it.
        fail = false;
        _source.Announce(AppTheme.Light);
        Assert.Equal(LightRed, host.View<MauiLabel>().TextColor);
    }

    [Fact]
    public void ARootOnAnotherDispatcher_IsPatchedByAPostedPass()
    {
        var scheduler = new SwitchableScheduler();
        MauiLabel? label = null;
        var root = new ReactorRoot(MauiHandlers.CreateRegistry(), scheduler, native => label = (MauiLabel?)native);
        root.Render(Label("x").TextColor(Themed));
        scheduler.OnThread = false;

        _source.Announce(AppTheme.Dark);

        Assert.Equal(LightRed, label!.TextColor);
        scheduler.Drain();
        Assert.Equal(DarkBlue, label.TextColor);
    }

    [Fact]
    public void ALateOlderWakeUp_FindsTheRootApplied_AndWritesNothing()
    {
        var scheduler = new SwitchableScheduler();
        MauiLabel? label = null;
        var root = new ReactorRoot(MauiHandlers.CreateRegistry(), scheduler, native => label = (MauiLabel?)native);
        root.Render(Label("x").TextColor(Themed));
        scheduler.OnThread = false;
        _source.Announce(AppTheme.Dark);          // posted: generation 1
        scheduler.OnThread = true;
        _source.Announce(AppTheme.Light);         // synchronous: generation 2 applied
        Assert.Equal(LightRed, label!.TextColor);
        var writes = Writes(label, MauiLabel.TextColorProperty);

        scheduler.Drain();

        Assert.Equal(0, writes());
        Assert.Equal(LightRed, label.TextColor);
    }

    [Fact]
    public void Unmount_Unsubscribes_AndTheRootIsCollectable()
    {
        var (weak, source) = MountAndUnmount(_source);
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.False(weak.TryGetTarget(out _));

        static (WeakReference<ReactorRoot>, ThemeSource) MountAndUnmount(ThemeSource source)
        {
            var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Label("x").TextColor(Themed));
            Assert.Equal(1, source.SubscriberCount(host.Root));
            host.Root.Unmount();
            Assert.Equal(0, source.SubscriberCount(host.Root));
            return (new WeakReference<ReactorRoot>(host.Root), source);
        }
    }

    [Fact]
    public void ARootNotUnmounted_IsStillCollectable()
    {
        var weak = Mount(_source);
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.False(weak.TryGetTarget(out _));

        static WeakReference<ReactorRoot> Mount(ThemeSource source) =>
            new(new TestHost(MauiHandlers.CreateRegistry()).Render(Label("x").TextColor(Themed)).Root);
    }

    [Fact]
    public void ASwitchBeforeAnyBinding_AndUnthemedTrees_PassNothing()
    {
        var host = Controls().Render(Label("x").TextColor(Colors.Green));
        var passes = host.Root.ThemePassCount;
        _source.Announce(AppTheme.Dark);
        Assert.Equal(Colors.Green, host.View<MauiLabel>().TextColor);
        // A pass runs (the root is subscribed) but enrols nothing.
        Assert.Equal(passes + 1, host.Root.ThemePassCount);
    }

    [Fact]
    public void TheAuthority_IsTheLastAnnouncedTheme_NotRequestedTheme()
    {
        _source.Requested = static () => AppTheme.Light;
        var host = Controls().Render(Label("a").TextColor(Themed));
        _source.Announce(AppTheme.Dark);
        Assert.Equal(DarkBlue, host.View<MauiLabel>().TextColor);
        // A later mount also uses the announced theme.
        var later = Controls().Render(Label("b").TextColor(Themed));
        Assert.Equal(DarkBlue, later.View<MauiLabel>().TextColor);
    }

    private sealed class StubProbe : IThemeProbe
    {
        public object Window { get; } = new();
        public List<(int Frames, Action Callback)> Pending { get; } = [];
        public AppTheme? Platform { get; set; }
        public void AfterFrames(int frames, Action callback) => Pending.Add((frames, callback));
        public AppTheme? PlatformTheme() => Platform;

        public void RunFrames()
        {
            var pending = Pending.ToArray();
            Pending.Clear();
            foreach (var (_, callback) in pending) callback();
        }
    }

    private static List<string> ObserveReports()
    {
        var reports = new List<string>();
        LookReports.Observer = (operation, message) => { if (operation == "ThemeDivergence") reports.Add(message); };
        return reports;
    }

    [Fact]
    public void TheDivergenceDiagnostic_ReportsOnlySettledDisagreements()
    {
        var reports = ObserveReports();
        try
        {
            var probe = new StubProbe();
            var host = Controls();
            host.Root.ThemeProbe = probe;
            host.Render(Label("a").TextColor(Themed));

            // A suppressed nested set: RequestedTheme disagrees at frame 2 with the generation unchanged.
            _source.Requested = static () => AppTheme.Light;
            probe.Platform = AppTheme.Dark;
            _source.Announce(AppTheme.Dark);
            Assert.Equal(2, Assert.Single(probe.Pending).Frames);
            Assert.Empty(reports);
            probe.RunFrames();
            Assert.Contains("RequestedTheme", Assert.Single(reports));
            // Once per kind and window.
            _source.Announce(AppTheme.Dark);
            probe.RunFrames();
            Assert.Single(reports);

            // A trait still old at the event but new by frame 2: no report.
            _source.Requested = static () => AppTheme.Dark;
            probe.Platform = AppTheme.Dark;
            _source.Announce(AppTheme.Light);
            _source.Requested = static () => AppTheme.Light;
            probe.Platform = AppTheme.Light;
            probe.RunFrames();
            // A newer announcement before the check: the older check reports nothing.
            probe.Platform = AppTheme.Light;
            _source.Announce(AppTheme.Dark);
            _source.Requested = static () => AppTheme.Dark;
            _source.Announce(AppTheme.Dark);
            var older = probe.Pending[0].Callback;
            probe.Pending.RemoveAt(0);
            older();
            Assert.Single(reports);
            // Positive control: the newest check sees the stale platform appearance.
            probe.RunFrames();
            Assert.Equal(2, reports.Count);
            Assert.Contains("platform appearance", reports[1]);
        }
        finally
        {
            LookReports.Observer = null;
        }
    }

    [Fact]
    public async Task ABackgroundAnnouncement_WritesNothingOffTheRootsThread_AndThePostedPassPatches()
    {
        var host = Controls().Render(Label("a").TextColor(Themed));
        var label = host.View<MauiLabel>();
        var writerThreads = new List<int>();
        label.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MauiLabel.TextColor)) writerThreads.Add(Environment.CurrentManagedThreadId); };

        var thread = new Thread(() => _source.Announce(AppTheme.Dark));
        thread.Start();
        thread.Join();
        await Task.CompletedTask;

        Assert.Empty(writerThreads);
        host.Scheduler.Drain();
        Assert.Equal(DarkBlue, label.TextColor);
        Assert.Equal([Environment.CurrentManagedThreadId], writerThreads);
    }

    [Fact]
    public void AClosedRoot_IsSkipped_WhenTheNotificationArrives()
    {
        var scheduler = new SwitchableScheduler();
        MauiLabel? label = null;
        var root = new ReactorRoot(MauiHandlers.CreateRegistry(), scheduler, native => label = (MauiLabel?)native ?? label);
        root.Render(Label("x").TextColor(Themed));
        var mounted = label!;
        scheduler.OnThread = false;
        _source.Announce(AppTheme.Dark);
        // The window closes before the posted pass arrives.
        scheduler.OnThread = true;
        root.Unmount();
        var writes = Writes(mounted, MauiLabel.TextColorProperty);

        scheduler.Drain();

        Assert.Equal(0, writes());
    }

    [Fact]
    public void ASnapshot_PairsOneAnnouncementsThemeAndGeneration_AndAPassSettlesOnTheNewest()
    {
        var host = Controls().Render(Label("a").TextColor(Themed));
        var label = host.View<MauiLabel>();
        ThemeSource.Snapshot? read = null;
        // A reader's read interleaved with a publication: it reads one reference.
        _source.BeforePublish = () => read ??= _source.Read();
        _source.Announce(AppTheme.Dark);
        Assert.Equal((AppTheme.Light, 0L), (read!.Theme, read.Generation));
        Assert.Equal((AppTheme.Dark, 1L), (_source.Read().Theme, _source.Read().Generation));
        // A publication during a pass: the pass re-runs and settles on the newer generation.
        var nested = false;
        _source.BeforePublish = null;
        label.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MauiLabel.TextColor) || nested) return;
            nested = true;
            _source.Announce(AppTheme.Dark);
        };
        _source.Announce(AppTheme.Light);
        Assert.Equal(DarkBlue, label.TextColor);
        Assert.Equal(3L, _source.Read().Generation);
    }

    [Fact]
    public void AWakeUpForANewerGeneration_RunsAPass()
    {
        var scheduler = new SwitchableScheduler();
        MauiLabel? label = null;
        var root = new ReactorRoot(MauiHandlers.CreateRegistry(), scheduler, native => label = (MauiLabel?)native);
        root.Render(Label("x").TextColor(Themed));
        scheduler.OnThread = false;
        _source.Announce(AppTheme.Dark);
        _source.Announce(AppTheme.Light);
        _source.Announce(AppTheme.Dark);
        var passes = root.ThemePassCount;

        scheduler.Drain();

        // Three wake-ups, one pass: the first applies the newest snapshot, the others find it applied.
        Assert.Equal(passes + 1, root.ThemePassCount);
        Assert.Equal(DarkBlue, label!.TextColor);
    }

    [Fact]
    public void AThemedFontSize_InvalidatesMeasureOnce_AThemedColorNever()
    {
        var host = Direct().Render(VStack(Label("a").Themed(LookProperties.Text.FontSize, AppThemeValue.Of(12.0, 20.0)), Label("b").TextColor(Themed)));
        var layout = host.View<DirectLayout>();
        var a = (DirectLabel)layout[0];
        var b = (DirectLabel)layout[1];
        var invalidations = new List<DirectView>();
        DirectView.MeasureInvalidated = invalidations.Add;
        try
        {
            _source.Announce(AppTheme.Dark);
        }
        finally
        {
            DirectView.MeasureInvalidated = null;
        }

        Assert.Equal(20.0, a.Font.Size);
        Assert.Equal(1, invalidations.Count(view => ReferenceEquals(view, a)));
        Assert.DoesNotContain(b, invalidations);
    }

    [Fact]
    public void Live_IsTheDeclaration_DuringAndAfterASwitch()
    {
        var host = Controls().Render(Label("a").TextColor(Themed));
        var declared = Label("a").TextColor(Themed);
        host.Render(declared);
        var node = host.Root.RootNodeForTests!;
        Assert.Same(declared, node.Element);
        _source.Announce(AppTheme.Dark);
        Assert.Same(declared, node.Element);
        Assert.Equal(DarkBlue, ((LabelElement)node.Applied!).TextColor);
        Assert.Null(declared.TextColor);
    }

    // ── PR review C5: the transaction survives a throwing settle ─────────────────────────────────────────────────

    [Fact]
    public void AThrowingSettle_LeavesNoTransactionOpen_SoALaterSwitchStillRuns()
    {
        var styles = ElementStyles.Empty.Add(Button("").BackgroundColor(Colors.Teal), disabled: Button("").BackgroundColor(Colors.Gray));
        var host = Controls().Render(WithStyles(styles, VStack(Button("x"))));
        var button = (Microsoft.Maui.Controls.Button)host.View<MauiStack>()[0];
        button.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Microsoft.Maui.Controls.Button.BackgroundColor)) throw new InvalidOperationException("boom"); };

        // Disabled outside Reactor: the settle patches the variant, the write throws, no boundary: the root fails.
        Assert.Throws<InvalidOperationException>(() => button.IsEnabled = false);

        host.Render(Label("after").TextColor(Themed));
        _source.Announce(AppTheme.Dark);
        Assert.Equal(DarkBlue, host.View<MauiLabel>().TextColor);
    }

    // ── PR review A3 ─────────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Themed_TakesTheTwoValues_WithTheDescriptorsValueType(bool direct)
    {
        // Ints for a double descriptor: the descriptor fixes the value type.
        var label = Label("a").Themed(LookProperties.Text.FontSize, 14, 16);
        Assert.Equal(Label("a").Themed(LookProperties.Text.FontSize, AppThemeValue.Of(14.0, 16.0)), label);

        var host = (direct ? Direct() : Controls()).Render(label);
        double Size() => host.RootView is MauiLabel l ? l.FontSize : ((DirectLabel)host.RootView!).Font.Size;
        Assert.Equal(14, Size());
        _source.Announce(AppTheme.Dark);
        Assert.Equal(16, Size());
    }
}
