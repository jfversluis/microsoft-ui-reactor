using Microsoft.Maui.Controls.Shapes;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiButton = Microsoft.Maui.Controls.Button;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MauiStack = Microsoft.Maui.Controls.VerticalStackLayout;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 905 §2.11: the eligibility envelope, routing and replacement with a fresh mount lifetime.</summary>
[Collection(nameof(GlobalLookState))]
public sealed class EligibilityTests : IDisposable
{
    private static readonly Brush Gradient = new LinearGradientBrush([new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1)]);
    private readonly ThemeSource _source = ThemeSource.ForTests(AppTheme.Light);

    public void Dispose() => ThemeSource.ForTests(AppTheme.Light);

    private static TestHost Direct() => new(DirectHandlers.CreateRegistry());

    public sealed class Counter : Component
    {
        public static int Mounts, Cleanups, Renders;
        public static Action<int>? Set;

        public override Element Render()
        {
            Renders++;
            var (count, set) = UseState(0);
            Set = set;
            UseEffect(() =>
            {
                Mounts++;
                return () => Cleanups++;
            }, Array.Empty<object>());
            return Label($"count {count}");
        }

        public static void Reset() => Mounts = Cleanups = Renders = 0;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABindingNeedingControlsInOneTheme_MountsControls_AndSwitchesKeepIdentity(bool darkNeedsIt)
    {
        var background = darkNeedsIt ? AppThemeValue.Of<Brush>(null!, Gradient) : AppThemeValue.Of<Brush>(Gradient, null!);
        var host = Direct().Render(VStack(Label("x").Background(background)));
        var label = ((IList<IView>)host.RootView!)[0];
        Assert.IsType<MauiLabel>(label);

        _source.Announce(AppTheme.Dark);
        _source.Announce(AppTheme.Light);
        Assert.Same(label, ((IList<IView>)host.RootView!)[0]);
        Assert.Equal(0, host.Root.Replacements);
    }

    [Fact]
    public void ADisabledVariantNeedingControls_MountsControls_AndDisablingKeepsIdentityStateEffectsAndRef()
    {
        var styles = ElementStyles.Empty.Add(HStack(), disabled: HStack().Background(Gradient));
        // A ref any view satisfies, so it doesn't force the Controls view itself.
        var target = TypedElementRef.Create<IView>();
        Element Tree(bool enabled) => WithStyles(styles, VStack(HStack(Component<Counter>()).Ref(target)).IsEnabled(enabled));
        Counter.Reset();
        var host = Direct().Render(Tree(true));
        var inner = ((IList<IView>)host.RootView!)[0];
        Assert.IsType<HorizontalStackLayout>(inner);
        Counter.Set!(3);
        host.Scheduler.Drain();

        host.Render(Tree(false));
        host.Render(Tree(true));

        Assert.Same(inner, ((IList<IView>)host.RootView!)[0]);
        Assert.Same(inner, target.Current);
        Assert.Equal("count 3", ((DirectLabel)ReactorVisualTree.Resolve((IVisualTreeElement)((HorizontalStackLayout)inner).Children[0])!).Text);
        Assert.Equal((1, 0), (Counter.Mounts, Counter.Cleanups));
        Assert.Equal(0, host.Root.Replacements);
    }

    [Fact]
    public void TheEnvelope_WorksThroughStatesOnlyWhenAStyleOrBindingSetsAPropertyTheBackendChecksRead()
    {
        // Colors and sizes, styled and bound, themed: every state decides as the declaration does, so none is checked.
        var colors = ElementStyles.Empty.Add(Label("").FontSize(14).TextColor(AppThemeValue.Of(Colors.Black, Colors.White)));
        Element Plain(string text) => WithStyles(colors, VStack(Label(text), Label(text).TextColor(AppThemeValue.Of(Colors.Red, Colors.Blue))));
        var host = Direct().Render(Plain("a"));
        host.Render(Plain("b"));
        Assert.Equal(0, host.Root.EnvelopeStates);
        Assert.All((IList<IView>)host.RootView!, view => Assert.IsType<DirectLabel>(view));

        // A themed background a direct label can't draw in one theme: both themes are checked, at the mount and the update.
        var brushes = ElementStyles.Empty.Add(Label("").Background(AppThemeValue.Of<Brush>(null!, Gradient)));
        Element Styled(string text) => WithStyles(brushes, VStack(Label(text)));
        var styled = Direct().Render(Styled("a"));
        Assert.Equal(2, styled.Root.EnvelopeStates);
        Assert.IsType<MauiLabel>(((IList<IView>)styled.RootView!)[0]);
        styled.Render(Styled("b"));
        Assert.Equal(4, styled.Root.EnvelopeStates);
        Assert.Equal(0, styled.Root.Replacements);

        // The same through a Disabled variant: the normal state and the variant's (unthemed: one theme each).
        var variant = ElementStyles.Empty.Add(Label("").FontSize(14), disabled: Label("").Background(Gradient));
        var disabled = Direct().Render(WithStyles(variant, VStack(Label("a"))));
        Assert.Equal(2, disabled.Root.EnvelopeStates);
        Assert.IsType<MauiLabel>(((IList<IView>)disabled.RootView!)[0]);
    }

    public sealed class Skipping : Component
    {
        public static int Renders;

        public override Element Render()
        {
            Renders++;
            return VStack(Label("sibling"), HStack(Component<Counter>()), Label("after"));
        }
    }

    [Fact]
    public void ALateCapability_ReplacesTheHost_BeneathASkippedComponent_KeepingOwnersAndSlot()
    {
        Counter.Reset();
        var host = Direct().Render(WithStyles(ElementStyles.Empty, Component<Skipping>()));
        var outer = (DirectLayout)host.RootView!;
        var sibling = ((IList<IView>)outer)[0];
        var before = ((IList<IView>)outer)[1];
        Assert.IsType<DirectStackLayout>(before);
        Counter.Set!(5);
        host.Scheduler.Drain();
        Skipping.Renders = 0;

        var gradient = ElementStyles.Empty.Add(HStack().Background(Gradient));
        host.Render(WithStyles(gradient, Component<Skipping>()));

        var after = ((IList<IView>)outer)[1];
        Assert.IsType<HorizontalStackLayout>(after);
        Assert.NotSame(before, after);
        Assert.Same(sibling, ((IList<IView>)outer)[0]);
        Assert.Equal(3, ((IList<IView>)outer).Count);
        // The host's subtree remounted: its component state reset and its effect cleaned up and run again.
        Assert.Equal((2, 1), (Counter.Mounts, Counter.Cleanups));
        Assert.Equal("count 0", ((DirectLabel)ReactorVisualTree.Resolve((IVisualTreeElement)((HorizontalStackLayout)after).Children[0])!).Text);
        Assert.Equal(0, Skipping.Renders);
        Assert.Equal(1, host.Root.Replacements);

        // Positive control: a patchable restyle keeps identity.
        host.Render(WithStyles(gradient.Add(Label("").TextColor(Colors.Green)), Component<Skipping>()));
        Assert.Same(after, ((IList<IView>)outer)[1]);
        Assert.Equal(1, host.Root.Replacements);
    }

    public sealed record DeclaredProps(ElementStyles Styles, int Tick, bool Enabled = true);

    public sealed class SameDeclaration : Component<DeclaredProps>
    {
        public static readonly ButtonElement Declared = Button("b", static () => Clicks++);
        public static int Clicks;

        public override Element Render() => WithStyles(Props.Styles, VStack(Label($"tick {Props.Tick}"), Declared, Label("end")).IsEnabled(Props.Enabled));
    }

    [Fact]
    public void Routing_UsesTheSameDeclaredInstance_InBothDirections_ThenKeepsIdentity()
    {
        var plain = ElementStyles.Empty;
        var controls = ElementStyles.Empty.Add(Button("").Background(Gradient), disabled: Button("").BackgroundColor(Colors.Gray));
        var host = Direct().Render(Component<SameDeclaration, DeclaredProps>(new(plain, 0)));
        var stack = (DirectLayout)host.RootView!;
        var direct = ((IList<IView>)stack)[1];
        Assert.IsType<DirectButton>(direct);

        host.Render(Component<SameDeclaration, DeclaredProps>(new(controls, 1)));
        var replaced = ((IList<IView>)stack)[1];
        Assert.IsType<MauiButton>(replaced);
        Assert.Equal(3, ((IList<IView>)stack).Count);
        // The new node's live element is the same declared instance, not its projection.
        Assert.Same(SameDeclaration.Declared, NodeOf(host, replaced).Element);

        host.Render(Component<SameDeclaration, DeclaredProps>(new(plain, 2)));
        var back = ((IList<IView>)stack)[1];
        Assert.IsType<DirectButton>(back);
        Assert.NotSame(direct, back);
        Assert.Equal(2, host.Root.Replacements);

        // Then ordinary renders, theme toggles and Disabled toggles keep identity.
        host.Render(Component<SameDeclaration, DeclaredProps>(new(controls, 3)));
        var final = ((IList<IView>)stack)[1];
        var replacements = host.Root.Replacements;
        host.Render(Component<SameDeclaration, DeclaredProps>(new(controls, 4)));
        _source.Announce(AppTheme.Dark);
        host.Render(Component<SameDeclaration, DeclaredProps>(new(controls, 4, Enabled: false)));
        Assert.Equal(Colors.Gray, ((MauiButton)final).BackgroundColor);
        host.Render(Component<SameDeclaration, DeclaredProps>(new(controls, 4)));
        Assert.Same(final, ((IList<IView>)stack)[1]);
        Assert.Equal(replacements, host.Root.Replacements);

        // The live element stays the declared instance: a click reaches its callback.
        SameDeclaration.Clicks = 0;
        ((MauiButton)final).SendClicked();
        Assert.Equal(1, SameDeclaration.Clicks);
    }

    [Fact]
    public void AReplacedHost_IsAFreshMountLifetime_TheOldControlIsInert()
    {
        var plain = ElementStyles.Empty;
        var controls = ElementStyles.Empty.Add(Button("").Background(Gradient));
        SameDeclaration.Clicks = 0;
        var host = Direct().Render(Component<SameDeclaration, DeclaredProps>(new(plain, 0)));
        var stack = (DirectLayout)host.RootView!;
        var old = (DirectButton)((IList<IView>)stack)[1];

        host.Render(Component<SameDeclaration, DeclaredProps>(new(controls, 1)));
        var middle = (MauiButton)((IList<IView>)stack)[1];
        host.Render(Component<SameDeclaration, DeclaredProps>(new(plain, 2)));
        var current = (DirectButton)((IList<IView>)stack)[1];

        // Old controls of both backends reach no callback; the current one reaches it once.
        old.OnClicked!();
        middle.SendClicked();
        Assert.Equal(0, SameDeclaration.Clicks);
        current.OnClicked!();
        Assert.Equal(1, SameDeclaration.Clicks);
    }

    public sealed record EntryProps(ElementStyles Styles);

    public sealed class Entering : Component<EntryProps>
    {
        public static int Changes;
        public static readonly EntryElement Declared = Entry("declared", static _ => Changes++);

        public override Element Render() => WithStyles(Props.Styles, VStack(Declared));
    }

    [Fact]
    public void AReportQueuedByTheOldContext_IsDroppedWhenDrained()
    {
        var host = Direct().Render(Component<Entering, EntryProps>(new(ElementStyles.Empty)));
        var stack = (DirectLayout)host.RootView!;
        var old = (DirectEntry)((IList<IView>)stack)[0];
        Entering.Changes = 0;
        // The old view's text change queues a restore through its context; the host is replaced before it drains.
        old.Text = "typed";
        Assert.Equal(1, Entering.Changes);
        host.Render(Component<Entering, EntryProps>(new(ElementStyles.Empty.Add(Entry("").Background(Gradient)))));
        var replacement = (Microsoft.Maui.Controls.Entry)((IList<IView>)stack)[0];

        host.Scheduler.Drain();

        Assert.Equal("typed", old.Text);
        Assert.Equal("declared", replacement.Text);
        // Positive control: the replacement's own change is reported and restored.
        replacement.Text = "new";
        host.Scheduler.Drain();
        Assert.Equal(2, Entering.Changes);
        Assert.Equal("declared", replacement.Text);
    }

    private static Node NodeOf(TestHost host, object native)
    {
        var stack = new Stack<Node>([host.Root.RootNodeForTests!]);
        while (stack.TryPop(out var node))
        {
            if (ReferenceEquals(node.Native, native)) return node;
            foreach (var child in node.Children) stack.Push(child);
        }
        throw new InvalidOperationException("No node for the native view.");
    }

    [Fact]
    public void ADeclarationGainingABindingThatNeedsControls_IsReplacedByTheOrdinaryUpdate()
    {
        var host = Direct().Render(VStack(Label("x")));
        Assert.IsType<DirectLabel>(((IList<IView>)host.RootView!)[0]);
        host.Render(VStack(Label("x").Background(AppThemeValue.Of<Brush>(null!, Gradient))));
        Assert.IsType<MauiLabel>(((IList<IView>)host.RootView!)[0]);
        host.Render(VStack(Label("x")));
        Assert.IsType<DirectLabel>(((IList<IView>)host.RootView!)[0]);
    }
}
