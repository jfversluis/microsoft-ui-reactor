using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiLabel = Microsoft.Maui.Controls.Label;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// Spec 908 WTh1 and PR #29 M2, M17: a themed wrapper-affecting value on a native the platform reports outside the live
/// tree waits for its load; the wait is cancelled when the node unmounts; the load's patch applies a theme change that
/// arrived meanwhile.
/// </summary>
[Collection(nameof(GlobalLookState))]
public sealed class ThemeAtLoadTests : IDisposable
{
    private static readonly Brush Gradient = new LinearGradientBrush([new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1)]);
    private readonly ThemeSource _source = ThemeSource.ForTests(AppTheme.Light);
    private readonly FakePort _port = new();

    public ThemeAtLoadTests() => DetachedPanel.Port = _port;

    public void Dispose()
    {
        DetachedPanel.Port = null!;
        ThemeSource.ForTests(AppTheme.Light);
    }

    private sealed class FakePort : IDetachedPanelPort
    {
        public readonly HashSet<object> Detached = new(ReferenceEqualityComparer.Instance);
        public readonly List<(object Native, Action Loaded, bool[] Cancelled)> Waits = [];

        public bool Holds(object native) => Detached.Contains(native);

        public IDisposable WhenLoaded(object native, Action loaded)
        {
            var cancelled = new bool[1];
            Waits.Add((native, loaded, cancelled));
            return new Cancel(() => cancelled[0] = true);
        }

        public void Load(object native)
        {
            Detached.Remove(native);
            foreach (var wait in Waits.Where(w => ReferenceEquals(w.Native, native) && !w.Cancelled[0]).ToArray())
            {
                wait.Cancelled[0] = true;
                wait.Loaded();
            }
        }

        private sealed class Cancel(Action cancel) : IDisposable
        {
            public void Dispose() => cancel();
        }
    }

    private static Element Tree(bool show = true) =>
        VStack(show ? Label("themed").Background(AppThemeValue.Of<Brush>(null!, Gradient)) : null, Label("plain"));

    private (TestHost Host, MauiLabel Label) Mount()
    {
        var host = new TestHost(MauiHandlers.CreateRegistry()).Render(Tree());
        var label = (MauiLabel)((IList<IView>)host.RootView!)[0];
        _port.Detached.Add(label);
        return (host, label);
    }

    [Fact]
    public void AThemedBackgroundOnADetachedNative_WaitsForItsLoad_ThenApplies()
    {
        var (host, label) = Mount();
        _source.Announce(AppTheme.Dark);
        Assert.IsNotType<Microsoft.Maui.Controls.LinearGradientBrush>(label.Background);
        Assert.Equal(1, host.Root.ThemeWaitingForLoad);

        _port.Load(label);
        Assert.Same(Gradient, label.Background);
        Assert.Equal(0, host.Root.ThemeWaitingForLoad);
    }

    [Fact]
    public void ANodeUnmountedBeforeItsLoad_CancelsTheWait_AndReleasesTheNode()
    {
        // M2: the wait held the node (and its subtree) until a load that never comes.
        var (host, _) = Mount();
        _source.Announce(AppTheme.Dark);
        Assert.Equal(1, host.Root.ThemeWaitingForLoad);

        host.Render(Tree(show: false));
        Assert.Equal(0, host.Root.ThemeWaitingForLoad);
        Assert.True(_port.Waits.Single().Cancelled[0], "the platform's wait was cancelled");
    }

    [Fact]
    public void ANodeNoLongerThemed_CancelsItsWait_AndAnUnmountAfterLeavesNothing()
    {
        // R2: the wait was cancelled only at the unmount of an enrolled node; a node re-rendered without its theme
        // binding (un-enrolled) and unmounted before its load kept the wait, and the node with it.
        var (host, label) = Mount();
        _source.Announce(AppTheme.Dark);
        Assert.Equal(1, host.Root.ThemeWaitingForLoad);

        host.Render(VStack(Label("themed").Background(Gradient), Label("plain")));
        Assert.Same(label, ((IList<IView>)host.RootView!)[0]); // the same node and native, no longer themed
        Assert.Equal(0, host.Root.ThemeWaitingForLoad);
        Assert.True(_port.Waits.Single().Cancelled[0], "the platform's wait was cancelled");

        host.Render(Tree(show: false));
        Assert.Equal(0, host.Root.ThemeWaitingForLoad);
    }

    [Fact]
    public void AThemeChangeDuringTheLoadsPatch_IsAppliedWhenItsTransactionEnds()
    {
        // M17: the load's patch is a transaction; a change announced inside it (here by a handler of the patch's own
        // write) waits for its exit, which must apply it, as every other transaction's exit does.
        var (host, label) = Mount();
        _source.Announce(AppTheme.Dark);
        var announced = false;
        label.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MauiLabel.Background) || announced || label.Background is not Microsoft.Maui.Controls.LinearGradientBrush) return;
            announced = true;
            _source.Announce(AppTheme.Light);
        };
        _port.Load(label);
        Assert.True(announced, "the patch wrote the Dark background (the premise)");
        Assert.IsNotType<Microsoft.Maui.Controls.LinearGradientBrush>(label.Background);
        Assert.Equal(0, host.Root.ThemeWaitingForLoad);
    }

    // ── #30 MF1: a takeover ends the previous owner's theme patches into the view ────────────────────────────────────

    private static Element Themed(MauiLabel shared) => VStack(XamlHost(shared).Background(AppThemeValue.Of<Brush>(null!, Gradient)));

    [Fact]
    public void MF1_AWaitForTheLoad_EndsWhenAnotherRootTakesTheView_WhileTheFormerOwnerStaysMounted()
    {
        var shared = new MauiLabel();
        var a = new TestHost(MauiHandlers.CreateRegistry()).Render(Themed(shared));
        _port.Detached.Add(shared);
        _source.Announce(AppTheme.Dark);
        Assert.Equal(1, a.Root.ThemeWaitingForLoad); // the premise: A's patch waits for the load

        var b = new TestHost(MauiHandlers.CreateRegistry()).Render(VStack(XamlHost(shared)));
        Assert.Same(shared, ((IList<IView>)b.RootView!)[0]); // B mounts the view; A stays mounted
        Assert.Equal(0, a.Root.ThemeWaitingForLoad);

        _port.Load(shared);
        Assert.IsNotType<Microsoft.Maui.Controls.LinearGradientBrush>(shared.Background);
    }

    [Fact]
    public void MF1_AThemePassAfterATakeover_PatchesNothingFromTheFormerOwner()
    {
        var shared = new MauiLabel();
        var a = new TestHost(MauiHandlers.CreateRegistry()).Render(Themed(shared));
        _source.Announce(AppTheme.Dark);
        Assert.Same(Gradient, shared.Background); // the premise: A's themed background applies while A owns the view
        _source.Announce(AppTheme.Light);

        var b = new TestHost(MauiHandlers.CreateRegistry()).Render(VStack(XamlHost(shared)));
        Assert.Same(shared, ((IList<IView>)b.RootView!)[0]);
        var before = shared.Background;
        _source.Announce(AppTheme.Dark);
        Assert.Same(before, shared.Background);
        // The former owner renders again, in Light (it is still mounted; another declaration forces its update, which
        // re-projects its themed values): no later theme pass patches that projection into the view either.
        _source.Announce(AppTheme.Light);
        a.Render(VStack(XamlHost(shared).Background(AppThemeValue.Of<Brush>(null!, Gradient)).Opacity(0.5)));
        var rendered = shared.Background;
        _source.Announce(AppTheme.Dark);
        Assert.Same(rendered, shared.Background);
    }
}
