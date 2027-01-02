#if WINDOWS
using Microsoft.Maui.LifecycleEvents;
#endif
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using ControlsHandlers = Microsoft.UI.Reactor.Maui.Handlers;

namespace Microsoft.UI.Reactor.Maui.Direct;

/// <summary>
/// The hybrid renderer. Primitives and layouts render as <see cref="DirectView"/>s that MAUI's stock
/// handlers draw without a Controls object; everything else, and any element that uses a setting
/// only a Controls view supports (styles, gestures, shadows, <c>.Set</c>…), renders as a regular
/// Controls view. Both kinds mix freely in one tree.
/// </summary>
public static class DirectHandlers
{
    public static ElementHandlerRegistry CreateRegistry() => MauiHandlers.CreateRegistry()
        .Register(Hybrid(new LabelHandler(), new ControlsHandlers.LabelHandler(),
            static e => e.LineBreakMode is not null || e.MaxLines is not null || e.TextType is not null || e.TextTransform is not null || e.Inlines is not null))
        .Register(Hybrid(new ButtonHandler(), new ControlsHandlers.ButtonHandler(), static e => e.ImageSource is not null))
        .Register(Hybrid(new EntryHandler(), new ControlsHandlers.EntryHandler(), static _ => false))
        .Register(Hybrid(new CheckBoxHandler(), ControlsHandlers.ControlDescriptors.CheckBox(), static _ => false))
        .Register(Hybrid(new SwitchHandler(), ControlsHandlers.ControlDescriptors.Switch(), static _ => false))
        .Register(Hybrid(new SliderHandler(), new ControlsHandlers.SliderHandler(), static _ => false))
        .Register(Hybrid(new ProgressBarHandler(), ControlsHandlers.ControlDescriptors.ProgressBar(), static _ => false))
        .Register(Hybrid(new ActivityIndicatorHandler(), ControlsHandlers.ControlDescriptors.ActivityIndicator(), static _ => false))
        .Register(Hybrid(new ImageHandler(), new ControlsHandlers.ImageHandler(), static _ => false))
        .Register(Hybrid(new StackHandler<VStackElement>(StackOrientation.Vertical, static e => e.Spacing), new VStackHandler(), static _ => false))
        .Register(Hybrid(new StackHandler<HStackElement>(StackOrientation.Horizontal, static e => e.Spacing), new HStackHandler(), static _ => false))
        .Register(Hybrid(new GridHandler(), new ControlsHandlers.GridHandler(), static _ => false));

    /// <summary>
    /// Registers what Reactor needs on either registry: its pages' host (the keyboard order, spec 906 KA2/KO2), on Apple
    /// platforms its menu-bar items' handler (MB2), and on Windows its carousel's handler (spec 908 WCP2).
    /// <see cref="UseReactorDirectViews"/> calls it.
    /// </summary>
    public static MauiAppBuilder UseReactor(this MauiAppBuilder builder) =>
        builder.ConfigureReactorLifecycle().ConfigureMauiHandlers(static handlers =>
        {
            // Desktop interaction (spec 906 §7): Reactor's menu-bar commands (MB2) and its page host (KA2, KO2).
#if IOS || MACCATALYST
            handlers.AddHandler<Handlers.ReactorMenuBarItem, Handlers.ReactorMenuBarItemHandler>();
#endif
            handlers.AddHandler<Handlers.ReactorContentPage, Handlers.ReactorPageHandler>();
            handlers.AddHandler<Hosting.ReactorPage, Handlers.ReactorPageHandler>();
#if WINDOWS
            // Spec 908 WCP2: the carousel's Windows handler, which tells MAUI's own writes apart (the port needs it).
            handlers.AddHandler<Handlers.ReactorCarouselView, Handlers.ReactorCarouselViewHandler>();
#endif
        });

    // Spec 908 WMB7: every window's activation is followed from its creation (the menu bar's active-window guard).
    private static MauiAppBuilder ConfigureReactorLifecycle(this MauiAppBuilder builder)
    {
#if ANDROID
        // Spec 905 §2.9 rule 8: each activity's window is recorded from its creation (what it was inflated with).
        ActivityWindows.Start();
#endif
#if WINDOWS
        builder.ConfigureLifecycleEvents(static events =>
            events.AddWindows(static windows => windows.OnWindowCreated(static window => Handlers.WindowsActivation.Track(window))));
#endif
        return builder;
    }

    /// <summary>
    /// Registers MAUI's stock handlers for the direct view types (<see cref="CreateRegistry"/>), and everything
    /// <see cref="UseReactor"/> registers, which both registries need (the menu bar and the keyboard order).
    /// </summary>
    public static MauiAppBuilder UseReactorDirectViews(this MauiAppBuilder builder) =>
        builder.UseReactor().ConfigureMauiHandlers(static handlers =>
        {
            handlers.AddHandler<DirectLabel, DirectLabelHandler>();
            handlers.AddHandler<DirectButton, Microsoft.Maui.Handlers.ButtonHandler>();
            handlers.AddHandler<DirectEntry, DirectEntryHandler>();
            handlers.AddHandler<DirectCheckBox, Microsoft.Maui.Handlers.CheckBoxHandler>();
            handlers.AddHandler<DirectSwitch, Microsoft.Maui.Handlers.SwitchHandler>();
            handlers.AddHandler<DirectSlider, Microsoft.Maui.Handlers.SliderHandler>();
            handlers.AddHandler<DirectProgressBar, Microsoft.Maui.Handlers.ProgressBarHandler>();
            handlers.AddHandler<DirectActivityIndicator, Microsoft.Maui.Handlers.ActivityIndicatorHandler>();
            handlers.AddHandler<DirectImage, Microsoft.Maui.Handlers.ImageHandler>();
            handlers.AddHandler<DirectStackLayout, LayoutHandler>();
            handlers.AddHandler<DirectGrid, LayoutHandler>();
        });

    private static HybridHandler<TElement, TDirect, TControls> Hybrid<TElement, TDirect, TControls>(
        Reactor.Hosting.IElementHandler<TElement, TDirect> direct,
        Reactor.Hosting.IElementHandler<TElement, TControls> controls,
        Func<TElement, bool> needsControls)
        where TElement : ViewElement
        where TDirect : DirectView
        where TControls : View
        => new(direct, controls, needsControls);

    // ── Direct handlers ─────────────────────────────────────────────────────

    private abstract class DirectHandler<TElement, TView> : Reactor.Hosting.IElementHandler<TElement, TView>
        where TElement : ViewElement
        where TView : DirectView
    {
        public TView Mount(HandlerContext<TElement> context, TElement element)
        {
            var view = Create(element);
            Wire(context, view);
            Apply(context, view, null, element);
            view.ApplyModifiers(null, element.Modifiers, mounting: true);
            Handlers.Desktop.Apply(context.Node, view, ViewModifiers.Empty, element.Modifiers ?? ViewModifiers.Empty);
            return view;
        }

        public void Update(HandlerContext<TElement> context, TElement oldElement, TElement newElement, TView control)
        {
            Apply(context, control, oldElement, newElement);
            control.ApplyModifiers(oldElement.Modifiers, newElement.Modifiers, mounting: false);
            if (!ReferenceEquals(oldElement.Modifiers, newElement.Modifiers))
                Handlers.Desktop.Apply(context.Node, control, oldElement.Modifiers ?? ViewModifiers.Empty, newElement.Modifiers ?? ViewModifiers.Empty);
        }

        public virtual IChildrenStrategy<TElement, TView>? Children => null;

        // An unmounted direct view's bridge leaves every logical list (spec 905 §2.11.1 rule 7).
        public void Unmount(TView control) => BridgeTopology.Retire(control);

        protected abstract TView Create(TElement element);

        protected virtual void Wire(HandlerContext<TElement> context, TView view) { }

        protected abstract void Apply(HandlerContext<TElement> context, TView view, TElement? previous, TElement next);
    }

    private sealed class LabelHandler : DirectHandler<LabelElement, DirectLabel>
    {
        protected override DirectLabel Create(LabelElement element) => new();

        protected override void Apply(HandlerContext<LabelElement> context, DirectLabel view, LabelElement? previous, LabelElement next) => view.Apply(next);
    }

    private sealed class ButtonHandler : DirectHandler<ButtonElement, DirectButton>
    {
        protected override DirectButton Create(ButtonElement element) => new();

        protected override void Wire(HandlerContext<ButtonElement> context, DirectButton view) =>
            view.OnClicked = () => context.Live?.OnClick?.Invoke();

        protected override void Apply(HandlerContext<ButtonElement> context, DirectButton view, ButtonElement? previous, ButtonElement next) => view.Apply(next);
    }

    private sealed class EntryHandler : DirectHandler<EntryElement, DirectEntry>
    {
        protected override DirectEntry Create(EntryElement element) => new();

        protected override void Wire(HandlerContext<EntryElement> context, DirectEntry view)
        {
            view.OnTextChanged = text =>
            {
                if (context.IsEchoing(view) || Handlers.CoercedEcho.IsEcho(view, text, view.MaxLength)) return;
                context.Live?.OnTextChanged?.Invoke(text);
                context.RestoreAfterEvent();
            };
            view.OnCompleted = () => context.Live?.OnCompleted?.Invoke();
            view.OnSelectionChanged = () => SelectionTracker.Find(view)?.Notified(context);
            view.HandlerChanged += () => SelectionTracker.Find(view)?.ObservePlatform(context);
        }

        protected override void Apply(HandlerContext<EntryElement> context, DirectEntry view, EntryElement? previous, EntryElement next) =>
            SelectionTracker.Apply(context, view, previous, next,
                applyRest: () =>
                {
                    view.Apply(next);
                    // WE4: text the platform holds but hasn't reported (Windows) is reported first.
                    if (Handlers.InputInFlight.EntryText(view, view.Text) is { } typed)
                    {
                        Handlers.InputInFlight.Report(context, view, () => view.SetText(typed), current => current.OnTextChanged?.Invoke(typed));
                        return true;
                    }
                    if (view.Text == next.Text) return false;
                    context.WriteSuppressed(view, () => view.SetText(next.Text));
                    Handlers.CoercedEcho.Wrote(view, next.Text, view.MaxLength);
                    return true;
                },
                writeSelection: view.SetSelection,
                readSelection: () => (view.CursorPosition, view.SelectionLength, view.Text));
    }

    private sealed class CheckBoxHandler : DirectHandler<CheckBoxElement, DirectCheckBox>
    {
        protected override DirectCheckBox Create(CheckBoxElement element) => new();

        protected override void Wire(HandlerContext<CheckBoxElement> context, DirectCheckBox view) =>
            view.OnCheckedChanged = value =>
            {
                if (context.IsEchoing(view)) return;
                context.Live?.OnCheckedChanged?.Invoke(value);
                context.RestoreAfterEvent();
            };

        protected override void Apply(HandlerContext<CheckBoxElement> context, DirectCheckBox view, CheckBoxElement? previous, CheckBoxElement next)
        {
            view.Apply(next);
            if (view.IsChecked != next.IsChecked) context.WriteSuppressed(view, () => view.SetChecked(next.IsChecked));
        }
    }

    private sealed class SwitchHandler : DirectHandler<SwitchElement, DirectSwitch>
    {
        protected override DirectSwitch Create(SwitchElement element) => new();

        protected override void Wire(HandlerContext<SwitchElement> context, DirectSwitch view) =>
            view.OnToggled = value =>
            {
                if (context.IsEchoing(view)) return;
                context.Live?.OnToggled?.Invoke(value);
                context.RestoreAfterEvent();
            };

        protected override void Apply(HandlerContext<SwitchElement> context, DirectSwitch view, SwitchElement? previous, SwitchElement next)
        {
            view.Apply(next);
            if (view.IsOn != next.IsToggled) context.WriteSuppressed(view, () => view.SetOn(next.IsToggled));
        }
    }

    private sealed class SliderHandler : DirectHandler<SliderElement, DirectSlider>
    {
        protected override DirectSlider Create(SliderElement element) => new();

        protected override void Wire(HandlerContext<SliderElement> context, DirectSlider view)
        {
            view.OnValueChanged = value =>
            {
                if (context.IsEchoing(view)) return;
                context.Live?.OnValueChanged?.Invoke(value);
                context.RestoreAfterEvent();
            };
            view.OnDragCompleted = () => context.Live?.OnDragCompleted?.Invoke();
        }

        protected override void Apply(HandlerContext<SliderElement> context, DirectSlider view, SliderElement? previous, SliderElement next)
        {
            view.Apply(next);
            if (view.Minimum != next.Minimum || view.Maximum != next.Maximum || view.Value != next.Value)
                context.WriteSuppressed(view, () => view.SetRange(next.Minimum, next.Maximum, next.Value));
        }
    }

    private sealed class ProgressBarHandler : DirectHandler<ProgressBarElement, DirectProgressBar>
    {
        protected override DirectProgressBar Create(ProgressBarElement element) => new();

        protected override void Apply(HandlerContext<ProgressBarElement> context, DirectProgressBar view, ProgressBarElement? previous, ProgressBarElement next) => view.Apply(next);
    }

    private sealed class ActivityIndicatorHandler : DirectHandler<ActivityIndicatorElement, DirectActivityIndicator>
    {
        protected override DirectActivityIndicator Create(ActivityIndicatorElement element) => new();

        protected override void Apply(HandlerContext<ActivityIndicatorElement> context, DirectActivityIndicator view, ActivityIndicatorElement? previous, ActivityIndicatorElement next) => view.Apply(next);
    }

    private sealed class ImageHandler : DirectHandler<ImageElement, DirectImage>
    {
        protected override DirectImage Create(ImageElement element) => new();

        protected override void Apply(HandlerContext<ImageElement> context, DirectImage view, ImageElement? previous, ImageElement next) => view.Apply(previous, next);
    }

    private sealed class StackHandler<TElement>(StackOrientation orientation, Func<TElement, double> getSpacing) : DirectHandler<TElement, DirectStackLayout>
        where TElement : LayoutElement
    {
        protected override DirectStackLayout Create(TElement element) => new(orientation);

        protected override void Apply(HandlerContext<TElement> context, DirectStackLayout view, TElement? previous, TElement next)
        {
            view.SetSpacing(getSpacing(next));
            view.SetPadding(next.Padding);
        }

        public override IChildrenStrategy<TElement, DirectStackLayout> Children { get; } =
            ChildrenStrategy.List<TElement, DirectStackLayout, IView>(static e => e.Children, static stack => stack);
    }

    private sealed class GridHandler : DirectHandler<GridElement, DirectGrid>
    {
        protected override DirectGrid Create(GridElement element) => new();

        protected override void Apply(HandlerContext<GridElement> context, DirectGrid view, GridElement? previous, GridElement next)
        {
            view.Apply(next);
            view.SetPadding(next.Padding);
        }

        public override IChildrenStrategy<GridElement, DirectGrid> Children { get; } =
            ChildrenStrategy.List<GridElement, DirectGrid, IView>(static e => e.Children, static grid => grid);
    }
}

/// <summary>
/// Renders an element as a direct view, or as a Controls view when it uses a setting only Controls
/// supports. Switching between the two remounts the element (<see cref="CanUpdate"/>).
/// </summary>
internal sealed class HybridHandler<TElement, TDirect, TControls> : Reactor.Hosting.IElementHandler<TElement, object>, Reactor.Hosting.IBackendChoice
    where TElement : ViewElement
    where TDirect : DirectView
    where TControls : View
{
    private readonly Reactor.Hosting.IElementHandler<TElement, TDirect> _direct;
    private readonly Reactor.Hosting.IElementHandler<TElement, TControls> _controls;
    private readonly Func<TElement, bool> _needsControls;
    private readonly IChildrenStrategy<TElement, TDirect>? _directChildren;
    private readonly IChildrenStrategy<TElement, TControls>? _controlsChildren;

    public HybridHandler(
        Reactor.Hosting.IElementHandler<TElement, TDirect> direct,
        Reactor.Hosting.IElementHandler<TElement, TControls> controls,
        Func<TElement, bool> needsControls)
    {
        _direct = direct;
        _controls = controls;
        _needsControls = needsControls;
        _directChildren = direct.Children;
        _controlsChildren = controls.Children;
        Children = _directChildren is null && _controlsChildren is null ? null : new HybridChildren(this);
    }

    // A ref whose type the direct view isn't (ElementRef<Entry>) needs the Controls view (spec 904 §2.5).
    private bool UseDirect(TElement element) =>
        !(element.Modifiers?.NeedsControls ?? false) && !_needsControls(element)
        && (element.Modifiers?.Ref is not { } cell || cell.ExpectedType.IsAssignableFrom(typeof(TDirect)));

    bool Reactor.Hosting.IBackendChoice.UsesDirect(Element element) => UseDirect((TElement)element);

    object Reactor.Hosting.IBackendChoice.MountAs(Reactor.Hosting.ILiveElement live, Reactor.Hosting.EchoGuard echo, Element element, bool direct)
    {
        var typed = new HandlerContext<TElement>(live, echo);
        if (!direct) return _controls.Mount(typed, (TElement)element);
        XamlStyleGap.Check(typeof(TControls));
        return _direct.Mount(typed, (TElement)element);
    }

    public object Mount(HandlerContext<TElement> context, TElement element)
    {
        if (!UseDirect(element)) return _controls.Mount(context, element);
        XamlStyleGap.Check(typeof(TControls));
        return _direct.Mount(context, element);
    }

    public void Update(HandlerContext<TElement> context, TElement oldElement, TElement newElement, object control)
    {
        if (control is TDirect d) _direct.Update(context, oldElement, newElement, d);
        else _controls.Update(context, oldElement, newElement, (TControls)control);
    }

    public void Unmount(object control)
    {
        if (control is TDirect d) _direct.Unmount(d);
        else _controls.Unmount((TControls)control);
    }

    // The engine routes a backend change itself, from the eligibility envelope (declaration, style, variant, both
    // themes) against the backend the host was mounted with, replacing the host with a fresh node (spec 905 §2.11).
    public bool CanUpdate(TElement oldElement, TElement newElement) => true;

    public IChildrenStrategy<TElement, object>? Children { get; }

    private sealed class HybridChildren(HybridHandler<TElement, TDirect, TControls> owner) : IChildrenStrategy<TElement, object>, IKeepsChildList
    {
        public bool KeepsList => owner._directChildren is IKeepsChildList { KeepsList: true } || owner._controlsChildren is IKeepsChildList { KeepsList: true };

        public IReadOnlyList<Element?> GetChildren(TElement element) =>
            (owner._directChildren?.GetChildren(element) ?? owner._controlsChildren?.GetChildren(element))!;

        public void Sync(object control, IReadOnlyList<object> natives)
        {
            if (control is TDirect d) owner._directChildren!.Sync(d, natives);
            else owner._controlsChildren!.Sync((TControls)control, natives);
        }
    }
}

/// <summary>
/// Spec 905 §2.7 rule 8: a direct view ignores the app's implicit XAML styles. When one mounts while the app's resources
/// define an implicit style for the Controls type it stands for, Reactor warns once per type and app.
/// </summary>
internal static class XamlStyleGap
{
    private static readonly global::System.Runtime.CompilerServices.ConditionalWeakTable<Application, HashSet<Type>> Reported = [];

    public static void Check(Type controlsType)
    {
        if (StyleShields.CurrentApplication() is not { } app) return;
        var reported = Reported.GetOrCreateValue(app);
        if (reported.Contains(controlsType)) return;
        if (!app.Resources.TryGetValue(controlsType.FullName!, out var value) || value is not Style) return;
        reported.Add(controlsType);
        var message = $"The app's resources define an implicit {controlsType.Name} style, which Reactor's direct {controlsType.Name} views don't take (direct views skip MAUI's Controls layer). Use ElementStyles and WithStyles, or the Controls registry.";
        LookReports.Observer?.Invoke("XamlStyleGap", message);
        Core.Diagnostics.DiagnosticLog.Warning(Core.Diagnostics.LogCategory.Reactor, "XamlStyleGap", message);
    }
}
