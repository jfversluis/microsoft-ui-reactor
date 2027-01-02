using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using static Microsoft.UI.Reactor.CoreFactories;

namespace Microsoft.UI.Reactor.Core.Tests;

public sealed class Probe
{
    public Dictionary<string, Action<int>> Setters { get; } = [];
    public Dictionary<string, int> Renders { get; } = [];
    public List<string> Log { get; } = [];

    public void CountRender(string name) => Renders[name] = Renders.GetValueOrDefault(name) + 1;
}

public sealed record CounterProps(string Label, Probe Probe);

public sealed class Counter : Component<CounterProps>
{
    public override Element Render()
    {
        var (count, setCount) = UseState(0);
        Props.Probe.Setters[Props.Label] = setCount;
        Props.Probe.CountRender(Props.Label);
        UseEffect(() => () => Props.Probe.Log.Add($"cleanup {Props.Label}"));
        return new TextElement($"{Props.Label}:{count}");
    }
}

public sealed record ListProps(string[] Labels, Probe Probe);

public sealed class KeyedList : Component<ListProps>
{
    public override Element Render() =>
        new BoxElement([.. Props.Labels.Select(label => Component<Counter, CounterProps>(new(label, Props.Probe)).WithKey(label))]);
}

public class ReconcilerTests
{
    [Fact]
    public void Mount_BuildsTheNativeTree_ThroughComponentsAndGroups()
    {
        var host = new TestHost().Render(
            new BoxElement(
                new TextElement("a"),
                Group(new TextElement("b"), null, new TextElement("c")),
                RenderEachTime(_ => new TextElement("d"))));

        Assert.Equal("box", host.RootView!.Kind);
        Assert.Equal(["a", "b", "c", "d"], host.RootView.Children.Select(v => v.Text));
    }

    [Fact]
    public void KeyedReorder_KeepsComponentStateAndNativeControls()
    {
        var probe = new Probe();
        var host = new TestHost().Render(Component<KeyedList, ListProps>(new(["a", "b", "c"], probe)));
        probe.Setters["b"](5);
        host.Scheduler.Drain();
        var before = host.RootView!.Children.ToList();
        var mountedBefore = host.Renderer.Mounted.Count;

        host.Render(Component<KeyedList, ListProps>(new(["c", "b", "a"], probe)));

        Assert.Equal(["c:0", "b:5", "a:0"], host.RootView.Children.Select(v => v.Text));
        Assert.Same(before[2], host.RootView.Children[0]);
        Assert.Same(before[1], host.RootView.Children[1]);
        Assert.Same(before[0], host.RootView.Children[2]);
        Assert.Equal(mountedBefore, host.Renderer.Mounted.Count);
    }

    [Fact]
    public void RemovingAKeyedChild_UnmountsItAndRunsItsEffectCleanup()
    {
        var probe = new Probe();
        var host = new TestHost().Render(Component<KeyedList, ListProps>(new(["a", "b"], probe)));
        var b = host.RootView!.Children[1];

        host.Render(Component<KeyedList, ListProps>(new(["a"], probe)));

        Assert.Equal(["a:0"], host.RootView.Children.Select(v => v.Text));
        Assert.True(b.Unmounted);
        Assert.Equal(["cleanup b"], probe.Log);
    }

    [Fact]
    public void ChangingAnUnkeyedChildsType_ReplacesTheControl()
    {
        var host = new TestHost().Render(new BoxElement(new TextElement("x")));
        var text = host.RootView!.Children[0];

        host.Render(new BoxElement(new InputElement("x")));

        Assert.True(text.Unmounted);
        Assert.Equal("input", Assert.Single(host.RootView.Children).Kind);
    }

    [Fact]
    public void DuplicateSiblingKeys_Throw()
    {
        var host = new TestHost();

        var error = Assert.Throws<InvalidOperationException>(() =>
            host.Render(new BoxElement(new TextElement("1").WithKey("k"), new TextElement("2").WithKey("k"))));
        Assert.Contains("'k'", error.Message);
    }
}

public sealed class TwoStates : Component<Probe>
{
    public override Element Render()
    {
        var (a, setA) = UseState(0);
        var (b, setB) = UseState(0);
        Props.Setters["a"] = setA;
        Props.Setters["b"] = setB;
        Props.CountRender("two");
        return new TextElement($"{a},{b}");
    }
}

public sealed class Parent : Component<Probe>
{
    public override Element Render()
    {
        var (tick, setTick) = UseState(0);
        Props.Setters["tick"] = setTick;
        return new BoxElement(
            new TextElement($"tick {tick}"),
            Component<Counter, CounterProps>(new("child", Props)),
            Component<Propless>());
    }
}

public sealed class Propless : Component
{
    public static int Renders;

    public override Element Render()
    {
        Renders++;
        return new TextElement("propless");
    }
}

public class StateTests
{
    [Fact]
    public void SetState_RendersOnlyWhenTheFlushRuns_AndBatchesSetters()
    {
        var probe = new Probe();
        var host = new TestHost().Render(Component<TwoStates, Probe>(probe));

        probe.Setters["a"](1);
        probe.Setters["b"](2);

        Assert.Equal("0,0", host.RootView!.Text);
        Assert.Equal(1, host.Scheduler.PendingCount);
        host.Scheduler.Drain();
        Assert.Equal("1,2", host.RootView.Text);
        Assert.Equal(2, probe.Renders["two"]);
    }

    [Fact]
    public void SetState_WithAnEqualValue_DoesNotRender()
    {
        var probe = new Probe();
        var host = new TestHost().Render(Component<TwoStates, Probe>(probe));

        probe.Setters["a"](0);
        host.Scheduler.Drain();

        Assert.Equal(1, probe.Renders["two"]);
    }

    [Fact]
    public void SetState_FromAnotherThread_IsPostedToTheRenderThread()
    {
        var probe = new Probe();
        var host = new TestHost().Render(Component<TwoStates, Probe>(probe));

        var worker = new Thread(() => probe.Setters["a"](7));
        worker.Start();
        worker.Join();

        Assert.Equal("0,0", host.RootView!.Text);
        host.Scheduler.Drain();
        Assert.Equal("7,0", host.RootView.Text);
    }

    [Fact]
    public void ParentRerender_SkipsChildrenWhosePropsAreEqual_AndProplessChildren()
    {
        var probe = new Probe();
        Propless.Renders = 0;
        var host = new TestHost().Render(Component<Parent, Probe>(probe));

        probe.Setters["tick"](1);
        host.Scheduler.Drain();

        Assert.Equal("tick 1", host.RootView!.Children[0].Text);
        Assert.Equal(1, probe.Renders["child"]);
        Assert.Equal(1, Propless.Renders);
    }

    [Fact]
    public void SetState_OnTwoComponents_PostsOneFlush()
    {
        var probe = new Probe();
        var host = new TestHost().Render(Component<Parent, Probe>(probe));

        probe.Setters["tick"](1);
        probe.Setters["child"](2);

        Assert.Equal(1, host.Scheduler.PendingCount);
        host.Scheduler.Drain();
        Assert.Equal(["tick 1", "child:2", "propless"], host.RootView!.Children.Select(v => v.Text));
    }

    [Fact]
    public void ChildSetState_RerendersOnlyTheChild_AndPatchesTheNativeTree()
    {
        var probe = new Probe();
        var host = new TestHost().Render(Component<Parent, Probe>(probe));

        probe.Setters["child"](3);
        host.Scheduler.Drain();

        Assert.Equal(["tick 0", "child:3", "propless"], host.RootView!.Children.Select(v => v.Text));
    }
}

public sealed record EffectProps(int Dependency, Probe Probe, Func<bool> RootIsAttached);

public sealed class EffectChild : Component<EffectProps>
{
    public override Element Render()
    {
        var dependency = Props.Dependency;
        UseEffect(() =>
        {
            Props.Probe.Log.Add($"run {dependency} attached={Props.RootIsAttached()}");
            return () => Props.Probe.Log.Add($"cleanup {dependency}");
        }, dependency);
        return new TextElement("child");
    }
}

public sealed class EffectParent : Component<EffectProps>
{
    public override Element Render()
    {
        UseEffect(() => Props.Probe.Log.Add("parent"));
        return new BoxElement(Component<EffectChild, EffectProps>(Props));
    }
}

/// <summary>A component in a tree whose effects log their name, the version they ran for, and whether
/// the component's own native text view is attached under the root view when they run.</summary>
public sealed record OrderProps(string Name, int Version, Probe Probe, Func<string, bool> Attached, Element?[] Children);

public sealed class OrderNode : Component<OrderProps>
{
    public override Element Render()
    {
        var (name, version) = (Props.Name, Props.Version);
        UseEffect(() => Props.Probe.Log.Add($"{name} {version} attached={Props.Attached(name)}"), version);
        return new BoxElement([new TextElement(name), .. Props.Children]);
    }
}

/// <summary>Renders <see cref="RerenderingChild"/>, which sets this component's state while it renders.</summary>
public sealed class RerenderedParent : Component<Probe>
{
    public override Element Render()
    {
        var (value, set) = UseState(0);
        Props.Setters["parent"] = set;
        UseEffect(() => Props.Log.Add($"parent {value}"), value);
        return new BoxElement(new TextElement($"parent {value}"), Component<RerenderingChild, Probe>(Props));
    }
}

public sealed class RerenderingChild : Component<Probe>
{
    public override Element Render()
    {
        var (value, set) = UseState(0);
        Props.Setters["child"] = set;
        UseEffect(() => Props.Log.Add($"child {value}"), value);
        var asked = UseRef(false);
        if (value == 1 && !asked.Current)
        {
            asked.Current = true;
            Props.Setters["parent"](2);
        }
        return new TextElement($"child {value}");
    }
}

public sealed record HookOrderProps(bool ExtraHook);

public sealed class ConditionalHook : Component<HookOrderProps>
{
    public override Element Render()
    {
        UseState(0);
        if (Props.ExtraHook) UseState(1);
        return new TextElement("x");
    }
}

public sealed class ObservedValue : global::System.ComponentModel.INotifyPropertyChanged
{
    private int _value;

    public int Value
    {
        get => _value;
        set
        {
            _value = value;
            PropertyChanged?.Invoke(this, new(nameof(Value)));
        }
    }

    public event global::System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}

public sealed record ObservedProps(ObservedValue Source, Probe Probe);

public sealed class ObservingParent : Component<ObservedProps>
{
    public override Element Render()
    {
        var source = UseObservable(Props.Source);
        Props.Probe.CountRender("parent");
        return new BoxElement(new TextElement($"value {source.Value}"), Component<ChangingChild, ObservedProps>(Props));
    }
}

public sealed class ChangingChild : Component<ObservedProps>
{
    public override Element Render()
    {
        // Changes the source while it renders, before anything commits or any component effect runs: only a
        // subscription made right after the parent's render (UseRenderEffect) can see it.
        var changed = UseRef(false);
        if (!changed.Current)
        {
            changed.Current = true;
            Props.Source.Value = 1;
        }
        return new TextElement("child");
    }
}

public class EffectTests
{
    [Fact]
    public void ABuiltInSubscription_IsInPlaceBeforeTheChildrenMount_AndSeesTheirChanges()
    {
        // Upstream sync 2 (issue #1918, WinUI's rule): UseObservable subscribes right after the render
        // (UseRenderEffect), not after the commit, so a change its child makes while rendering reaches it.
        // Subscribing with the component effects, after the commit, the parent misses it and shows "value 0".
        var probe = new Probe();
        var source = new ObservedValue();
        var host = new TestHost().Render(Component<ObservingParent, ObservedProps>(new(source, probe)));
        host.Scheduler.Drain();

        Assert.Equal(1, source.Value);
        Assert.Equal("value 1", host.RootView!.Children[0].Text);
        Assert.Equal(2, probe.Renders["parent"]);
    }

    [Fact]
    public void ARender_LeavesTheRenderScopeItFound()
    {
        // Upstream sync 2 (#1871): BeginRender records the scope a component renders under in the core's
        // thread-static ContextScope.Current, which WinUI's built-in strings read. A MAUI render entered
        // from inside another render must hand the outer one its scope back.
        var outer = new ContextScope();
        ContextScope.Current = outer;
        try
        {
            new TestHost().Render(Component<EffectParent, EffectProps>(new(1, new Probe(), () => true)));
            Assert.Same(outer, ContextScope.Current);
        }
        finally
        {
            ContextScope.Current = null;
        }
    }

    [Fact]
    public void Effects_RunAfterTheNativeCommit_InRenderOrder_AParentBeforeItsChildren()
    {
        // Upstream sync 2 (#1918/#1959, spec 901 §13.8): the core's effect order, WinUI's too. Each effect
        // also checks that its component's own text view is already under the root view.
        var probe = new Probe();
        var host = new TestHost();
        bool Attached(string name) => host.RootView is { } root && Contains(root, name);
        static bool Contains(FakeView view, string text) =>
            view.Text == text || view.Children.Any(child => Contains(child, text));
        Element Node(string name, int version, params Element?[] children) =>
            Component<OrderNode, OrderProps>(new(name, version, probe, Attached, children));
        Element Tree(int a1) => Node("root", 1,
            Node("a", 1, Node("a1", a1), Node("a2", 1)),
            Node("b", 1, Node("b1", 1)));

        host.Render(Tree(1));
        Assert.Equal(
            ["root 1 attached=True", "a 1 attached=True", "a1 1 attached=True", "a2 1 attached=True",
             "b 1 attached=True", "b1 1 attached=True"],
            probe.Log);

        // Only what changed runs again, in the same order.
        probe.Log.Clear();
        host.Render(Tree(2));
        Assert.Equal(["a1 2 attached=True"], probe.Log);
    }

    [Fact]
    public void AComponentThatRendersTwiceBeforeTheFlush_RunsItsEffectOnce_AtItsLatestPlace()
    {
        // Spec 901 §13.8: the parent renders (queued), its child renders under it and sets the parent's state,
        // so the parent renders again in the same commit, after the child. Its effect runs once, for its latest
        // render, after the child's: the earlier entry is skipped, not run early.
        var probe = new Probe();
        var host = new TestHost().Render(Component<RerenderedParent, Probe>(probe));
        probe.Log.Clear();

        probe.Setters["parent"](1);
        probe.Setters["child"](1);
        host.Scheduler.Drain();

        Assert.Equal(["child 1", "parent 2"], probe.Log);
        Assert.Equal("parent 2", host.RootView!.Children[0].Text);
    }

    [Fact]
    public void Effects_RunAfterCommit_ParentFirst_AndReRunOnlyWhenDependenciesChange()
    {
        var probe = new Probe();
        var host = new TestHost();
        bool Attached() => host.RootView is not null;

        host.Render(Component<EffectParent, EffectProps>(new(1, probe, Attached)));
        Assert.Equal(["parent", "run 1 attached=True"], probe.Log);

        probe.Log.Clear();
        host.Render(Component<EffectParent, EffectProps>(new(1, probe, Attached)));
        Assert.Empty(probe.Log);

        host.Render(Component<EffectParent, EffectProps>(new(2, probe, Attached)));
        Assert.Equal(["cleanup 1", "run 2 attached=True"], probe.Log);

        probe.Log.Clear();
        host.Root.Unmount();
        Assert.Equal(["cleanup 2"], probe.Log);
        Assert.Null(host.RootView);
    }

    [Fact]
    public void CallingADifferentNumberOfHooks_Throws()
    {
        var host = new TestHost().Render(Component<ConditionalHook, HookOrderProps>(new(false)));

        Assert.Throws<HookOrderException>(() => host.Render(Component<ConditionalHook, HookOrderProps>(new(true))));
    }
}

public sealed class UppercaseForm : Component<List<string>>
{
    public override Element Render()
    {
        var (text, setText) = UseState("");
        return new BoxElement(
            new InputElement(text, value =>
            {
                Props.Add(value);
                setText(value.ToUpperInvariant());
            }),
            new TextElement(text));
    }
}

public class EchoTests
{
    [Fact]
    public void ControlledInput_ReportsUserInputOnce_AndReconcilerWritesDoNotEcho()
    {
        var changes = new List<string>();
        var host = new TestHost().Render(Component<UppercaseForm, List<string>>(changes));
        var input = host.RootView!.Children[0];

        input.SimulateTyping("abc");
        host.Scheduler.Drain();

        Assert.Equal("ABC", input.Text);
        Assert.Equal("ABC", host.RootView.Children[1].Text);
        Assert.Equal(["abc"], changes);
    }
}

public class CoreBoundaryTests
{
    // Spec 901 §13: MAUI components, elements and hooks are the shared core's, and that core stays
    // free of UI frameworks. (Reactor.Tests checks the same core on Windows; this runs on macOS.)
    [Fact]
    public void MauiComponentsAndElements_RunOnTheSharedCore_WhichReferencesNoUiFramework()
    {
        var core = typeof(ReactorComponent).Assembly;
        Assert.Equal("Microsoft.UI.Reactor.Core", core.GetName().Name);
        Assert.Same(typeof(ReactorComponent), typeof(Component).BaseType);
        Assert.Same(typeof(ReactorElement), typeof(Element).BaseType);
        Assert.Same(core, typeof(RenderContext).Assembly);
        Assert.Same(core, typeof(Context<int>).Assembly);

        var references = core.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        Assert.NotEmpty(references);
        Assert.All(references, name => Assert.StartsWith("System.", name));
    }
}

public sealed class SettlesDuringRender : Component<Probe>
{
    public override Element Render()
    {
        var (value, setValue) = UseState(0);
        Props.Setters["value"] = setValue;
        if (value == 1) setValue(2);
        UseEffect(() =>
        {
            Props.Log.Add($"run {value}");
            return () => Props.Log.Add($"cleanup {value}");
        }, value);
        return new TextElement($"value {value}");
    }
}

public sealed record ToggleProps(string Label, bool InitiallyVisible, Probe Probe);

public sealed class Toggle : Component<ToggleProps>
{
    public override Element? Render()
    {
        var (visible, setVisible) = UseState(Props.InitiallyVisible);
        Props.Probe.Setters[Props.Label] = v => setVisible(v == 1);
        return visible ? new TextElement(Props.Label) : null;
    }
}

public sealed record PartialProps(int Compared, int Ignored, Probe Probe);

public sealed class IgnoresAField : Component<PartialProps>
{
    public override Element Render()
    {
        var (tick, setTick) = UseState(0);
        Props.Probe.Setters["tick"] = setTick;
        return new TextElement($"{Props.Compared},{Props.Ignored},{tick}");
    }

    protected override bool ShouldUpdate(PartialProps? oldProps, PartialProps? newProps) =>
        oldProps?.Compared != newProps?.Compared;
}

public sealed class EffectAncestor : Component<Probe>
{
    public override Element Render()
    {
        var (value, setValue) = UseState(0);
        Props.Setters["ancestor"] = setValue;
        UseEffect(() => Props.Log.Add("ancestor"), value);
        return new BoxElement(Component<MemoizedMiddle, Probe>(Props));
    }
}

public sealed class MemoizedMiddle : Component<Probe>
{
    public override Element Render() => Component<EffectDescendant, Probe>(Props);
}

public sealed class EffectDescendant : Component<Probe>
{
    public override Element Render()
    {
        var (value, setValue) = UseState(0);
        Props.Setters["descendant"] = setValue;
        UseEffect(() => Props.Log.Add("descendant"), value);
        return new TextElement("descendant");
    }
}

public class ReviewRegressionTests
{
    [Fact]
    public void SetStateDuringRender_KeepsTheLatestEffectSubscribed()
    {
        var probe = new Probe();
        var host = new TestHost().Render(Component<SettlesDuringRender, Probe>(probe));

        probe.Setters["value"](1);
        host.Scheduler.Drain();

        Assert.Equal("value 2", host.RootView!.Text);
        Assert.Equal(["run 0", "cleanup 0", "run 2"], probe.Log);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BatchedSwapOfTheOnlyRootControl_IsValidatedAfterTheBatchSettles(bool showFirst)
    {
        var probe = new Probe();
        var host = new TestHost().Render(Group(
            Component<Toggle, ToggleProps>(new("A", true, probe)),
            Component<Toggle, ToggleProps>(new("B", false, probe))));

        if (showFirst) { probe.Setters["B"](1); probe.Setters["A"](0); }
        else { probe.Setters["A"](0); probe.Setters["B"](1); }
        host.Scheduler.Drain();

        Assert.Equal("B", host.RootView!.Text);
    }

    [Fact]
    public void SkippedRender_StillInstallsTheLatestProps()
    {
        var probe = new Probe();
        var host = new TestHost().Render(Component<IgnoresAField, PartialProps>(new(1, 1, probe)));

        host.Render(Component<IgnoresAField, PartialProps>(new(1, 2, probe)));
        Assert.Equal("1,1,0", host.RootView!.Text);

        probe.Setters["tick"](1);
        host.Scheduler.Drain();
        Assert.Equal("1,2,1", host.RootView.Text);
    }

    [Fact]
    public void Effects_RunInRenderOrder_WhenAMemoizedComponentSeparatesThem()
    {
        // Upstream sync 2 (spec 901 §13.8): the ancestor renders first (parents first), the memoized
        // component between them is skipped, and the descendant renders on its own; their effects run in
        // that order, as on WinUI. (MAUI ran them deepest first before the sync.)
        var probe = new Probe();
        var host = new TestHost().Render(Component<EffectAncestor, Probe>(probe));
        probe.Log.Clear();

        probe.Setters["ancestor"](1);
        probe.Setters["descendant"](1);
        host.Scheduler.Drain();

        Assert.Equal(["ancestor", "descendant"], probe.Log);
    }

    [Fact]
    public void ChangingTheRootKey_RemountsTheRoot()
    {
        var probe = new Probe();
        var host = new TestHost().Render(Component<Counter, CounterProps>(new("a", probe)).WithKey("1"));
        probe.Setters["a"](5);
        host.Scheduler.Drain();

        host.Render(Component<Counter, CounterProps>(new("a", probe)).WithKey("2"));

        Assert.Equal("a:0", host.RootView!.Text);
        Assert.Equal(["cleanup a"], probe.Log);
    }
}
