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
}
