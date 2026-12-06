using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiButton = Microsoft.Maui.Controls.Button;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MauiStack = Microsoft.Maui.Controls.VerticalStackLayout;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 905 §2.8 and §2.11.2: own and effective enabling, Disabled variants, and input transparency.</summary>
[Collection(nameof(GlobalLookState))]
public sealed class EnablingTests : IDisposable
{
    private static readonly Color Teal = Colors.Teal;
    private static readonly Color Gray = Colors.Gray;
    private readonly ThemeSource _source = ThemeSource.ForTests(AppTheme.Light);
    private readonly Application? _previous = Application.Current;

    public EnablingTests() => LookReports.ResetForTests();

    public void Dispose()
    {
        Application.Current = _previous;
        StyleShields.CurrentApplication = static () => Application.Current;
        ThemeSource.ForTests(AppTheme.Light);
    }

    private static TestHost Direct() => new(DirectHandlers.CreateRegistry());
    private static TestHost Controls() => new(MauiHandlers.CreateRegistry());

    // A Controls-only setting, so the direct registry renders a Controls view.
    private static T Controlsy<T>(T element) where T : ViewElement => element.OnTap(static () => { });

    private static DirectView D(object layout, int index) => (DirectView)((IList<IView>)layout)[index];

    public sealed record ParentProps(bool Enabled, bool ChildEnabled = true, string Text = "a");

    public sealed class Owner : Component<ParentProps>
    {
        public override Element Render() =>
            VStack(Label(Props.Text).IsEnabled(Props.ChildEnabled), Button("b"), Component<Inner>()).IsEnabled(Props.Enabled);
    }

    public sealed class Inner : Component
    {
        public static int Renders;

        public override Element Render()
        {
            Renders++;
            return VStack(Label("deep"));
        }
    }

    [Fact]
    public void DirectToDirect_ChildrenAreWrittenTheEffectiveState_BeneathSkippedComponentsToo()
    {
        var host = Direct().Render(Component<Owner, ParentProps>(new(Enabled: true)));
        var stack = (DirectLayout)host.RootView!;
        var deep = D(D(stack, 2), 0);
        Assert.True(D(stack, 0).IsEnabled && deep.IsEnabled);
        Inner.Renders = 0;

        host.Render(Component<Owner, ParentProps>(new(Enabled: false)));
        Assert.False(stack.IsEnabled);
        Assert.False(D(stack, 0).IsEnabled);
        Assert.False(D(stack, 1).IsEnabled);
        Assert.False(deep.IsEnabled);
        Assert.Equal(0, Inner.Renders);

        // A child's own update under the disabled parent stays disabled; an explicit true can't escape it.
        host.Render(Component<Owner, ParentProps>(new(Enabled: false, ChildEnabled: true, Text: "changed")));
        Assert.False(D(stack, 0).IsEnabled);
        // An own-disabled value cleared under the disabled parent, then the parent re-enabled: enabled.
        host.Render(Component<Owner, ParentProps>(new(Enabled: false, ChildEnabled: false)));
        host.Render(Component<Owner, ParentProps>(new(Enabled: false, ChildEnabled: true)));
        host.Render(Component<Owner, ParentProps>(new(Enabled: true, ChildEnabled: true)));
        Assert.True(D(stack, 0).IsEnabled);
        Assert.True(deep.IsEnabled);
        Assert.Equal(0, Inner.Renders);
    }

    [Fact]
    public void ARestoreUnderADisabledParent_IsWrittenDisabled()
    {
        var host = Direct().Render(VStack(Entry("x", _ => { })).IsEnabled(false));
        var entry = (DirectEntry)D(host.RootView!, 0);
        entry.Text = "typed";
        host.Scheduler.Drain();
        Assert.Equal("x", entry.Text);
        Assert.False(entry.IsEnabled);
    }

    [Fact]
    public void DirectToControls_TheBridgeCarriesIt_AndTheChildIsNeverWritten()
    {
        var host = Direct().Render(VStack(Controlsy(Label("c"))).IsEnabled(false));
        var stack = (DirectLayout)host.RootView!;
        var child = (MauiLabel)((IList<IView>)stack)[0];
        Assert.False(child.IsEnabled);

        // Re-enabled: enabled again, so nothing wrote a local false to the child. (IsSet can't tell: MAUI's coercion
        // marks the value set in plain MAUI too.)
        host.Render(VStack(Controlsy(Label("c"))).IsEnabled(true));
        Assert.True(child.IsEnabled);
    }

    public sealed record AppWriteProps(bool ParentEnabled);

    public sealed class AppWrite : Component<AppWriteProps>
    {
        public override Element Render() => VStack(Component<AppWritten>()).IsEnabled(Props.ParentEnabled);
    }

    public sealed class AppWritten : Component
    {
        public override Element Render() => Label("c").Set<LabelElement, MauiLabel>(static l => l.IsEnabled = false);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheAppsCoincidentWrite_SurvivesTheParentsReEnable_AsInPlainMaui(bool direct)
    {
        var host = (direct ? Direct() : Controls()).Render(Component<AppWrite, AppWriteProps>(new(ParentEnabled: false)));
        var child = (MauiLabel)((IList<IView>)host.RootView!)[0];
        Assert.False(child.IsEnabled);

        host.Render(Component<AppWrite, AppWriteProps>(new(ParentEnabled: true)));

        // Plain MAUI keeps the app's local false; Reactor never wrote or cleared the child's value.
        Assert.False(child.IsEnabled);
        Assert.True(child.IsSet(VisualElement.IsEnabledProperty));
    }

    [Fact]
    public void ADeclaredIsEnabled_IsWritten_PositiveControl()
    {
        // Reactor's own value is written, and cleared when the declaration drops it.
        var host = Controls().Render(VStack(Label("c").IsEnabled(false)));
        var child = (MauiLabel)((MauiStack)host.RootView!)[0];
        Assert.False(child.IsEnabled);
        host.Render(VStack(Label("c")));
        Assert.True(child.IsEnabled);
    }

    [Fact]
    public void AControlsLayout_IsTheDirectChildrensInput_ChangedOutsideReactorBothWays()
    {
        var host = Direct().Render(Controlsy(VStack(Label("a"), VStack(Label("deep")))));
        var layout = (MauiStack)host.RootView!;
        var a = (DirectView)ReactorVisualTree.Resolve((IVisualTreeElement)layout.Children[0])!;
        var nested = (DirectLayout)ReactorVisualTree.Resolve((IVisualTreeElement)layout.Children[1])!;
        var deep = D(nested, 0);
        Assert.True(a.IsEnabled && deep.IsEnabled);
        var refreshes = host.Root.InputRefreshes;

        layout.IsEnabled = false;
        Assert.False(a.IsEnabled);
        Assert.False(nested.IsEnabled);
        Assert.False(deep.IsEnabled);
        Assert.True(host.Root.InputRefreshes > refreshes);

        layout.IsEnabled = true;
        Assert.True(a.IsEnabled && nested.IsEnabled && deep.IsEnabled);

        // Reactor's own write to a bridge never reads back as an input change (positive: the layout's change above).
        var notifications = host.Root.InputNotifications;
        a.Bridge!.WriteOwn(false, false);
        a.Bridge!.WriteOwn(true, false);
        Assert.Equal(notifications, host.Root.InputNotifications);
        layout.IsEnabled = false;
        Assert.True(host.Root.InputNotifications > notifications);
    }

    [Fact]
    public void AnXamlDisabledControlsLayout_DisablesItsDirectDescendants_ThroughParentToggles()
    {
        var app = new Application();
        app.Resources.Add(new Style(typeof(MauiStack)) { Setters = { new Setter { Property = VisualElement.IsEnabledProperty, Value = false } } });
        Application.Current = app;
        StyleShields.CurrentApplication = () => app;
        var host = Direct().Render(VStack(Controlsy(VStack(Label("a")))));
        var outer = (DirectLayout)host.RootView!;
        var layout = (MauiStack)((IList<IView>)outer)[0];
        var a = (DirectView)ReactorVisualTree.Resolve((IVisualTreeElement)layout.Children[0])!;
        Assert.False(layout.IsEnabled);
        Assert.False(a.IsEnabled);

        host.Render(VStack(Controlsy(VStack(Label("a")))).IsEnabled(false));
        host.Render(VStack(Controlsy(VStack(Label("a")))).IsEnabled(true));
        host.Render(VStack(Controlsy(VStack(Label("b")))).IsEnabled(true));
        Assert.False(a.IsEnabled);

        // Positive control: without the style the child is enabled.
        Application.Current = new Application();
        StyleShields.CurrentApplication = () => Application.Current;
        var plain = Direct().Render(VStack(Controlsy(VStack(Label("a")))));
        var plainLayout = (MauiStack)((IList<IView>)plain.RootView!)[0];
        Assert.True(((DirectView)ReactorVisualTree.Resolve((IVisualTreeElement)plainLayout.Children[0])!).IsEnabled);
    }

    private static ElementStyles ButtonStyles(Color? normal = null) => ElementStyles.Empty.Add(
        Button("").BackgroundColor(normal ?? Teal),
        disabled: Button("").BackgroundColor(Gray));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheVariant_FollowsTheEffectiveState_AboveTheLiteral(bool direct)
    {
        Color Background(object b) => b is MauiButton mb ? mb.BackgroundColor : ((SolidPaint)((DirectView)b).Background!).Color;
        var host = (direct ? Direct() : Controls()).Render(WithStyles(ButtonStyles(), VStack(Button("x").BackgroundColor(Colors.Red)).IsEnabled(false)));
        object Child() => ((IList<IView>)host.RootView!)[0];
        Assert.Equal(Gray, Background(Child()));

        host.Render(WithStyles(ButtonStyles(), VStack(Button("x").BackgroundColor(Colors.Red)).IsEnabled(true)));
        Assert.Equal(Colors.Red, Background(Child()));

        // A style-supplied IsEnabled(false) disables, so the variant applies.
        var disabling = ElementStyles.Empty.Add(Button("").IsEnabled(false).BackgroundColor(Teal), disabled: Button("").BackgroundColor(Gray));
        host.Render(WithStyles(disabling, VStack(Button("x"))));
        Assert.Equal(Gray, Background(Child()));
    }

    [Fact]
    public void ThemesWhileDisabled_ResolveTheVariantsBindings()
    {
        var styles = ElementStyles.Empty.Add(Button("").BackgroundColor(Teal), disabled: Button("").BackgroundColor(AppThemeValue.Of(Colors.Gray, Colors.Black)));
        var host = Direct().Render(WithStyles(styles, VStack(Button("x")).IsEnabled(false)));
        var button = D(host.RootView!, 0);
        _source.Announce(AppTheme.Dark);
        Assert.Equal(Colors.Black, ((SolidPaint)button.Background!).Color);
    }

    [Fact]
    public void MauisOwnEnabling_DrivesAControlsVariant_AndReactorsOwnWritesRunNoPass()
    {
        var app = new Application();
        app.Resources.Add(new Style(typeof(MauiButton)) { Setters = { new Setter { Property = VisualElement.IsEnabledProperty, Value = false } } });
        Application.Current = app;
        StyleShields.CurrentApplication = () => app;
        var host = Controls().Render(WithStyles(ButtonStyles(), VStack(Button("x"))));
        var button = (MauiButton)((MauiStack)host.RootView!)[0];
        Assert.False(button.IsEnabled);
        Assert.Equal(Gray, button.BackgroundColor);

        // The source turning true outside Reactor's writes: one pass, the normal style.
        var refreshes = host.Root.InputRefreshes;
        button.IsEnabled = true;
        Assert.Equal(Teal, button.BackgroundColor);
        Assert.Equal(refreshes + 1, host.Root.InputRefreshes);

        // Reactor's own write of a declared value raises PropertyChanged(IsEnabled): no extra pass.
        refreshes = host.Root.InputRefreshes;
        host.Render(WithStyles(ButtonStyles(), VStack(Button("x").IsEnabled(false))));
        Assert.Equal(Gray, button.BackgroundColor);
        Assert.Equal(refreshes, host.Root.InputRefreshes);
    }

    [Fact]
    public void InputTransparency_CascadesThroughDirectTrees_AndTheBridge()
    {
        var host = Direct().Render(VStack(Label("a"), VStack(Label("deep")), Controlsy(Label("c"))).InputTransparent(true));
        var stack = (DirectLayout)host.RootView!;
        var nested = (DirectLayout)D(stack, 1);
        var controls = (MauiLabel)((IList<IView>)stack)[2];
        Assert.True(D(stack, 0).InputTransparent);
        Assert.True(nested.InputTransparent);
        Assert.True(D(nested, 0).InputTransparent);
        // The Controls child coerces through the bridge (and isn't written: it clears below).
        Assert.True(controls.InputTransparent);

        host.Render(VStack(Label("a"), VStack(Label("deep")), Controlsy(Label("c"))));
        Assert.False(D(stack, 0).InputTransparent);
        Assert.False(D(nested, 0).InputTransparent);
        Assert.False(controls.InputTransparent);
    }

    [Fact]
    public void AControlsLayoutsTransparency_ChangedOutsideReactor_RewritesTheDirectViews()
    {
        var host = Direct().Render(Controlsy(VStack(Label("a"))));
        var layout = (MauiStack)host.RootView!;
        var a = (DirectView)ReactorVisualTree.Resolve((IVisualTreeElement)layout.Children[0])!;
        Assert.False(a.InputTransparent);

        layout.InputTransparent = true;
        Assert.True(a.InputTransparent);
        layout.CascadeInputTransparent = false;
        Assert.False(a.InputTransparent);
        layout.CascadeInputTransparent = true;
        Assert.True(a.InputTransparent);
        layout.InputTransparent = false;
        Assert.False(a.InputTransparent);
    }

    // ── PR review (C1–C4): every look pass carries a direct host's effective state to its direct descendants ──────

    private static DirectView Deep(TestHost host) => D(host.RootView!, 0);

    [Fact]
    public void AThemePass_FlippingADirectHostsEnabling_ReachesItsDirectDescendants()
    {
        var host = Direct().Render(VStack(Label("x"), Component<Inner>()).Themed(LookProperties.View.IsEnabled, AppThemeValue.Of(true, false)));
        var stack = (DirectLayout)host.RootView!;
        var label = D(stack, 0);
        var deep = D(D(stack, 1), 0);
        Assert.True(stack.IsEnabled && label.IsEnabled && deep.IsEnabled);
        Inner.Renders = 0;

        _source.Announce(AppTheme.Dark);
        Assert.False(stack.IsEnabled);
        Assert.False(label.IsEnabled);
        Assert.False(deep.IsEnabled);
        Assert.Equal(0, Inner.Renders);

        _source.Announce(AppTheme.Light);
        Assert.True(stack.IsEnabled && label.IsEnabled && deep.IsEnabled);
    }

    [Fact]
    public void AThemePass_FlippingADirectHostsTransparency_ReachesItsDirectDescendants()
    {
        var host = Direct().Render(VStack(Label("x"), Component<Inner>()).Themed(LookProperties.View.InputTransparent, AppThemeValue.Of(false, true)));
        var stack = (DirectLayout)host.RootView!;
        var label = D(stack, 0);
        var deep = D(D(stack, 1), 0);
        Assert.False(label.InputTransparent || deep.InputTransparent);

        _source.Announce(AppTheme.Dark);
        Assert.True(stack.InputTransparent);
        Assert.True(label.InputTransparent);
        Assert.True(deep.InputTransparent);

        _source.Announce(AppTheme.Light);
        Assert.False(stack.InputTransparent || label.InputTransparent || deep.InputTransparent);
    }

    [Fact]
    public void ARestyle_FlippingADirectHostsEnabling_ReachesItsDescendants_BeneathASkippedComponent()
    {
        var host = Direct().Render(WithStyles(ElementStyles.Empty, Component<Inner>()));
        var deep = Deep(host);
        Assert.True(deep.IsEnabled);
        Inner.Renders = 0;

        host.Render(WithStyles(ElementStyles.Empty.Add(VStack().IsEnabled(false)), Component<Inner>()));
        Assert.False(((DirectView)host.RootView!).IsEnabled);
        Assert.False(deep.IsEnabled);
        Assert.Equal(0, Inner.Renders);

        host.Render(WithStyles(ElementStyles.Empty, Component<Inner>()));
        Assert.True(deep.IsEnabled);
        Assert.Equal(0, Inner.Renders);
    }

    [Fact]
    public void AThemePass_DisablingAControlsLayout_SettlesItsChildsVariantInThePass()
    {
        var host = Controls().Render(WithStyles(ButtonStyles(Colors.Red),
            VStack(Button("x")).Themed(LookProperties.View.IsEnabled, AppThemeValue.Of(true, false))));
        var button = (MauiButton)((MauiStack)host.RootView!)[0];
        Assert.Equal(Colors.Red, button.BackgroundColor);

        _source.Announce(AppTheme.Dark);
        Assert.False(button.IsEnabled);
        Assert.Equal(Gray, button.BackgroundColor);

        _source.Announce(AppTheme.Light);
        Assert.True(button.IsEnabled);
        Assert.Equal(Colors.Red, button.BackgroundColor);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADisabledVariantsInputTransparency_IsInheritedByDirectDescendants_AndGoesWithTheVariant(bool controlsChild)
    {
        var styles = ElementStyles.Empty.Add(VStack(), disabled: VStack().InputTransparent(true));
        Element Tree(bool enabled) => WithStyles(styles, VStack(controlsChild ? Controlsy(Label("a")) : Label("a"), VStack(Label("deep"))).IsEnabled(enabled));
        var host = Direct().Render(Tree(false));
        var stack = (DirectLayout)host.RootView!;
        var child = ((IList<IView>)stack)[0];
        var deep = D(D(stack, 1), 0);
        Assert.True(stack.InputTransparent);
        Assert.True(child.InputTransparent);
        Assert.True(deep.InputTransparent);

        host.Render(Tree(true));
        Assert.False(stack.InputTransparent);
        Assert.False(child.InputTransparent);
        Assert.False(deep.InputTransparent);

        // The ancestor's cascade still wins over a variant that clears transparency.
        var clearing = ElementStyles.Empty.Add(Label(""), disabled: Label("").InputTransparent(false));
        var cascade = Direct().Render(WithStyles(clearing, VStack(Label("a")).InputTransparent(true).IsEnabled(false)));
        Assert.True(D(cascade.RootView!, 0).InputTransparent);
    }

    [Fact]
    public void AControlsVariant_FollowsMauisState_WhereReactorsEstimateDiffers()
    {
        // A declared IsEnabled(true) under an enabled parent: Reactor's estimate says enabled, MAUI's command says not.
        var canExecute = false;
        var command = new Command(static () => { }, () => canExecute);
        var host = Controls().Render(WithStyles(ButtonStyles(),
            VStack(Button("x").IsEnabled(true).Set<ButtonElement, MauiButton>(b => b.Command = command))));
        var button = (MauiButton)((MauiStack)host.RootView!)[0];
        Assert.False(button.IsEnabled);
        Assert.Equal(Gray, button.BackgroundColor);

        canExecute = true;
        command.ChangeCanExecute();
        Assert.True(button.IsEnabled);
        Assert.Equal(Teal, button.BackgroundColor);
    }

    // ── Verification V1: a descendant's failure while enabling propagates goes to its own nearest boundary ─────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APropagatedWriteFailure_GoesToTheDescendantsBoundary_AndItsSiblingsSurvive(bool restyle)
    {
        var caught = 0;
        var unhandled = new List<Exception>();
        var content = VStack(ErrorBoundary(Button("child"), _ => { caught++; return Label("fallback"); }), Label("sibling"));
        var declared = restyle ? content : content.Themed(LookProperties.View.IsEnabled, true, false);
        var host = Direct().Render(WithStyles(ElementStyles.Empty, declared));
        host.Root.UnhandledException += unhandled.Add;
        var parent = (DirectLayout)host.RootView!;
        var sibling = D(parent, 1);
        ((DirectView)D(parent, 0)).Handler = new StubViewHandler
        {
            OnUpdateValue = property => { if (property == nameof(IView.IsEnabled)) throw new InvalidOperationException("descendant mapping failed"); },
        };

        if (restyle) host.Render(WithStyles(ElementStyles.Empty.Add(VStack().IsEnabled(false)), declared));
        else _source.Announce(AppTheme.Dark);

        Assert.Equal(1, caught);
        Assert.Empty(unhandled);
        Assert.Same(parent, host.RootView);
        Assert.Same(sibling, D(parent, 1));
        Assert.False(sibling.IsEnabled);
        Assert.Equal("fallback", ((DirectLabel)D(parent, 0)).Text);
    }

    [Fact]
    public void AThemedWriteFailure_GoesToItsBoundary_PositiveControl()
    {
        var caught = 0;
        var host = Direct().Render(VStack(ErrorBoundary(Button("child").TextColor(AppThemeValue.Of(Colors.Red, Colors.Blue)),
            _ => { caught++; return Label("fallback"); }), Label("sibling")));
        var parent = (DirectLayout)host.RootView!;
        var sibling = D(parent, 1);
        ((DirectView)D(parent, 0)).Handler = new StubViewHandler
        {
            OnUpdateValue = property => { if (property == nameof(ITextStyle.TextColor)) throw new InvalidOperationException("own mapping failed"); },
        };
        _source.Announce(AppTheme.Dark);
        Assert.Equal(1, caught);
        Assert.Same(parent, host.RootView);
        Assert.Same(sibling, D(parent, 1));
        Assert.Equal("fallback", ((DirectLabel)D(parent, 0)).Text);
    }

    // V2: an error a descendant's routing already failed the root with is rethrown once and reported once, not dropped
    // by the pass's or the render's own routing from an ancestor that the failure unmounted.
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void APropagatedWriteFailure_IsNeverDropped_ThemeOrRestyle_WithOrWithoutABoundary(bool restyle, bool boundary, bool handled)
    {
        var caught = 0;
        var failure = new InvalidOperationException("descendant mapping failed");
        Element child = boundary ? ErrorBoundary(Button("child"), _ => { caught++; return Label("fallback"); }) : Button("child");
        var content = VStack(child, Label("sibling"));
        var declared = restyle ? content : content.Themed(LookProperties.View.IsEnabled, true, false);
        var host = Direct().Render(WithStyles(ElementStyles.Empty, declared));
        var reported = new List<Exception>();
        if (handled) host.Root.UnhandledException += reported.Add;
        var parent = (DirectLayout)host.RootView!;
        ((DirectView)D(parent, 0)).Handler = new StubViewHandler
        {
            OnUpdateValue = property => { if (property == nameof(IView.IsEnabled)) throw failure; },
        };

        var thrown = Record.Exception(() =>
        {
            if (restyle) host.Render(WithStyles(ElementStyles.Empty.Add(VStack().IsEnabled(false)), declared));
            else _source.Announce(AppTheme.Dark);
        });

        if (boundary)
        {
            Assert.Null(thrown);
            Assert.Equal(1, caught);
            Assert.Same(parent, host.RootView);
            return;
        }
        Assert.Null(host.RootView);
        if (handled)
        {
            Assert.Null(thrown);
            Assert.Same(failure, Assert.Single(reported));
        }
        else Assert.Same(failure, thrown);
    }

    [Fact]
    public void AnUnhandledThemedWriteFailure_IsThrown_PositiveControl()
    {
        var failure = new InvalidOperationException("own mapping failed");
        var host = Direct().Render(VStack(Button("child").TextColor(AppThemeValue.Of(Colors.Red, Colors.Blue)), Label("sibling")));
        ((DirectView)D((DirectLayout)host.RootView!, 0)).Handler = new StubViewHandler
        {
            OnUpdateValue = property => { if (property == nameof(ITextStyle.TextColor)) throw failure; },
        };
        Assert.Same(failure, Record.Exception(() => _source.Announce(AppTheme.Dark)));
        Assert.Null(host.RootView);
    }

    [Fact]
    public void ARootFailedOnce_RoutesTheSameErrorAgain_AfterARender()
    {
        var failure = new InvalidOperationException("descendant mapping failed");
        var host = Direct().Render(VStack(Button("child")).Themed(LookProperties.View.IsEnabled, true, false));
        ((DirectView)D((DirectLayout)host.RootView!, 0)).Handler = new StubViewHandler
        {
            OnUpdateValue = property => { if (property == nameof(IView.IsEnabled)) throw failure; },
        };
        Assert.Same(failure, Record.Exception(() => _source.Announce(AppTheme.Dark)));

        // Rendered again, the same instance thrown again goes to the boundary now around the view.
        var caught = 0;
        host.Render(VStack(ErrorBoundary(Button("child"), _ => { caught++; return Label("fallback"); })).Themed(LookProperties.View.IsEnabled, true, false));
        ((DirectView)D((DirectLayout)host.RootView!, 0)).Handler = new StubViewHandler
        {
            OnUpdateValue = property => { if (property == nameof(IView.IsEnabled)) throw failure; },
        };
        Assert.Null(Record.Exception(() => _source.Announce(AppTheme.Light)));
        Assert.Equal(1, caught);
    }

    // V3: an UnhandledException handler that throws (the reported error again, or its own) isn't swallowed either.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AHandlerThatThrows_IsNeverDropped_ThemeOrRestyle(bool restyle, bool throwsNew)
    {
        var failure = new InvalidOperationException("descendant mapping failed");
        var own = new ApplicationException("the handler's own");
        var content = VStack(Button("child"), Label("sibling"));
        var declared = restyle ? content : content.Themed(LookProperties.View.IsEnabled, true, false);
        var host = Direct().Render(WithStyles(ElementStyles.Empty, declared));
        var reported = new List<Exception>();
        host.Root.UnhandledException += error =>
        {
            reported.Add(error);
            if (throwsNew) throw own;
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        };
        ((DirectView)D((DirectLayout)host.RootView!, 0)).Handler = new StubViewHandler
        {
            OnUpdateValue = property => { if (property == nameof(IView.IsEnabled)) throw failure; },
        };

        var thrown = Record.Exception(() =>
        {
            if (restyle) host.Render(WithStyles(ElementStyles.Empty.Add(VStack().IsEnabled(false)), declared));
            else _source.Announce(AppTheme.Dark);
        });

        Assert.Same(failure, Assert.Single(reported));
        Assert.Same(throwsNew ? own : failure, thrown);
        Assert.Null(host.RootView);
    }
}
