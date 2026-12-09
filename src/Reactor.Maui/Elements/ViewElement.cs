using Microsoft.Maui.Controls.Shapes;
using Microsoft.UI.Reactor.Core;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>Base of every MAUI view element. Shared properties live in <see cref="Modifiers"/>.</summary>
public abstract record ViewElement : Element, Microsoft.UI.Reactor.Hosting.IRefTarget
{
    /// <summary>Layout, appearance, accessibility and gesture settings set through the fluent modifiers.</summary>
    public ViewModifiers? Modifiers { get; init; }

    Microsoft.UI.Reactor.Hosting.ElementRefCell? Microsoft.UI.Reactor.Hosting.IRefTarget.RefCell => Modifiers?.Ref;
}

/// <summary>Base of elements that show text with a font.</summary>
public abstract record TextViewElement : ViewElement
{
    public double? FontSize { get; init; }
    public FontAttributes? FontAttributes { get; init; }
    public string? FontFamily { get; init; }
    public Color? TextColor { get; init; }
    public double? CharacterSpacing { get; init; }
}

/// <summary>Base of layout elements that host a list of children.</summary>
public abstract record LayoutElement(Element?[] Children) : ViewElement
{
    public Thickness? Padding { get; init; }
}

/// <summary>
/// The view settings every element accepts. Unset (<c>null</c>) values leave MAUI's defaults in
/// place; a value that is removed on a later render is reset to the default.
/// </summary>
public sealed record ViewModifiers
{
    internal static readonly ViewModifiers Empty = new();

    // Layout
    public Thickness? Margin { get; init; }
    public double? Width { get; init; }
    public double? Height { get; init; }
    public double? MinWidth { get; init; }
    public double? MinHeight { get; init; }
    public double? MaxWidth { get; init; }
    public double? MaxHeight { get; init; }
    public LayoutOptions? HorizontalOptions { get; init; }
    public LayoutOptions? VerticalOptions { get; init; }

    // Placement in a parent Grid, FlexLayout or AbsoluteLayout
    public int? GridRow { get; init; }
    public int? GridColumn { get; init; }
    public int? GridRowSpan { get; init; }
    public int? GridColumnSpan { get; init; }
    public float? FlexGrow { get; init; }
    public float? FlexShrink { get; init; }
    public Microsoft.Maui.Layouts.FlexBasis? FlexBasis { get; init; }
    public Microsoft.Maui.Layouts.FlexAlignSelf? FlexAlignSelf { get; init; }
    public Rect? AbsoluteBounds { get; init; }
    public Microsoft.Maui.Layouts.AbsoluteLayoutFlags? AbsoluteFlags { get; init; }

    // Appearance
    public Color? BackgroundColor { get; init; }
    public Brush? Background { get; init; }
    public double? Opacity { get; init; }
    public bool? IsVisible { get; init; }
    public bool? IsEnabled { get; init; }
    public double? Rotation { get; init; }
    public double? Scale { get; init; }
    public double? TranslationX { get; init; }
    public double? TranslationY { get; init; }
    public int? ZIndex { get; init; }
    public Shadow? Shadow { get; init; }
    public Geometry? Clip { get; init; }
    public bool? InputTransparent { get; init; }
    public Style? Style { get; init; }
    public string[]? StyleClass { get; init; }

    // Accessibility. AutomationId is applied once, at mount: MAUI does not allow changing it.
    public string? AutomationId { get; init; }
    public string? SemanticDescription { get; init; }
    public string? SemanticHint { get; init; }
    public SemanticHeadingLevel? SemanticHeadingLevel { get; init; }

    /// <summary>MAUI's <c>AutomationProperties.IsInAccessibleTree</c>; null leaves the platform's default (spec 905 §4.4.2).</summary>
    public bool? IsInAccessibleTree { get; init; }

    /// <summary>MAUI's <c>AutomationProperties.ExcludedWithChildren</c>; null leaves the platform's default.</summary>
    public bool? ExcludedWithChildren { get; init; }

    /// <summary>The view's own layout direction; null inherits (MAUI's <c>MatchParent</c>, spec 905 §4.4.1 FD1).</summary>
    public FlowDirection? FlowDirection { get; init; }

    // Gestures
    public Action? OnTap { get; init; }
    public int? TapCount { get; init; }
    public Action<SwipeDirection>? OnSwipe { get; init; }
    public Action<PanUpdatedEventArgs>? OnPan { get; init; }

    // Interaction under WinUI's names (spec 906 §3). Each forces a Controls view, as the gestures above do. The nine live
    // in one nested record, so every copy of this record (one per modifier call, on every element) carries one reference
    // for them rather than nine; an assignment that leaves all nine unset stores none, which keeps equality as it was.
    private InteractionModifiers? _interaction;

    private static InteractionModifiers? Normalize(InteractionModifiers value) =>
        value == InteractionModifiers.Empty ? null : value;

    /// <summary>A primary or secondary press on the view; MAUI's <c>PointerGestureRecognizer</c>.</summary>
    public Action<object, PointerEventArgs>? OnPointerPressed
    {
        get => _interaction?.OnPointerPressed;
        init => _interaction = Normalize((_interaction ?? InteractionModifiers.Empty) with { OnPointerPressed = value });
    }

    /// <summary>The pointer moves over the view, hovering or pressed.</summary>
    public Action<object, PointerEventArgs>? OnPointerMoved
    {
        get => _interaction?.OnPointerMoved;
        init => _interaction = Normalize((_interaction ?? InteractionModifiers.Empty) with { OnPointerMoved = value });
    }

    /// <summary>A press on the view is released.</summary>
    public Action<object, PointerEventArgs>? OnPointerReleased
    {
        get => _interaction?.OnPointerReleased;
        init => _interaction = Normalize((_interaction ?? InteractionModifiers.Empty) with { OnPointerReleased = value });
    }

    /// <summary>The pointer enters the view (a hovering pointer: mouse, trackpad or pen).</summary>
    public Action<object, PointerEventArgs>? OnPointerEntered
    {
        get => _interaction?.OnPointerEntered;
        init => _interaction = Normalize((_interaction ?? InteractionModifiers.Empty) with { OnPointerEntered = value });
    }

    /// <summary>The pointer leaves the view.</summary>
    public Action<object, PointerEventArgs>? OnPointerExited
    {
        get => _interaction?.OnPointerExited;
        init => _interaction = Normalize((_interaction ?? InteractionModifiers.Empty) with { OnPointerExited = value });
    }

    /// <summary>WinUI's pinch, set by <c>.OnPinch</c>.</summary>
    public Microsoft.UI.Reactor.Input.PinchGestureConfig? Pinch
    {
        get => _interaction?.Pinch;
        init => _interaction = Normalize((_interaction ?? InteractionModifiers.Empty) with { Pinch = value });
    }

    /// <summary>WinUI's pan, set by <c>.OnPan(Action&lt;PanGesture&gt;, …)</c>; beside MAUI's <see cref="OnPan"/>, on one recognizer.</summary>
    public Microsoft.UI.Reactor.Input.PanGestureConfig? Pan
    {
        get => _interaction?.Pan;
        init => _interaction = Normalize((_interaction ?? InteractionModifiers.Empty) with { Pan = value });
    }

    /// <summary>The view as a drag source, set by <c>.OnDragStart</c>.</summary>
    public Microsoft.UI.Reactor.Input.DragSourceConfig? DragSource
    {
        get => _interaction?.DragSource;
        init => _interaction = Normalize((_interaction ?? InteractionModifiers.Empty) with { DragSource = value });
    }

    /// <summary>The view as a drop target, set by <c>.OnDrop</c> and <c>.OnDragEnter/Over/Leave</c>.</summary>
    public Microsoft.UI.Reactor.Input.DropTargetConfig? DropTarget
    {
        get => _interaction?.DropTarget;
        init => _interaction = Normalize((_interaction ?? InteractionModifiers.Empty) with { DropTarget = value });
    }

    // Desktop interaction under WinUI's names (spec 906 §7): four fields in one nested record, as the nine above. None forces a
    // Controls view, except a context flyout on Android, whose long press is MAUI's recognizer (K-8).
    private DesktopModifiers? _desktop;

    private static DesktopModifiers? Normalize(DesktopModifiers value) =>
        value == DesktopModifiers.Empty ? null : value;

    /// <summary>The view's context menu, set by <c>.WithContextFlyout</c>: a right-click (pointer) or a long press shows it.</summary>
    public Microsoft.UI.Reactor.Core.MenuFlyoutContentElement? ContextFlyout
    {
        get => _desktop?.ContextFlyout;
        init => _desktop = Normalize((_desktop ?? DesktopModifiers.Empty) with { ContextFlyout = value });
    }

    /// <summary>The view's tooltip text, set by <c>.ToolTip</c>; null and "" clear it.</summary>
    public string? ToolTip
    {
        get => _desktop?.ToolTip;
        init => _desktop = Normalize((_desktop ?? DesktopModifiers.Empty) with { ToolTip = string.IsNullOrEmpty(value) ? null : value });
    }

    /// <summary>The view's place in its page's keyboard order (WinUI's: ascending; unset after every set one).</summary>
    public int? TabIndex
    {
        get => _desktop?.TabIndex;
        init => _desktop = Normalize((_desktop ?? DesktopModifiers.Empty) with { TabIndex = value });
    }

    /// <summary>False leaves the view out of its page's keyboard order; it stays focusable by touch and from code.</summary>
    public bool? IsTabStop
    {
        get => _desktop?.IsTabStop;
        init => _desktop = Normalize((_desktop ?? DesktopModifiers.Empty) with { IsTabStop = value });
    }

    // Mount-only hooks under WinUI's names (spec 907 OM1–OM3), in one nested record like the interaction fields.
    private MountHookModifiers? _mountHooks;

    /// <summary>Runs once per native view, at its mount, after the modifiers (spec 907 OM1); forces a Controls view (OM2).</summary>
    public Action<View>? OnMount
    {
        get => _mountHooks?.OnMount;
        init => _mountHooks = MountHookModifiers.Normalize((_mountHooks ?? MountHookModifiers.Empty) with { OnMount = value });
    }

    /// <summary>Runs once when the native view leaves Reactor, before its release (spec 907 OM1); forces a Controls view (OM2).</summary>
    public Action<View>? OnUnmount
    {
        get => _mountHooks?.OnUnmount;
        init => _mountHooks = MountHookModifiers.Normalize((_mountHooks ?? MountHookModifiers.Empty) with { OnUnmount = value });
    }

    /// <summary>The element's <c>.Behavior(...)</c> declarations, in order (spec 907 §4.1); force a Controls view (BH6).</summary>
    internal DeclaredBehaviors? Behaviors
    {
        get => _mountHooks?.Behaviors;
        init => _mountHooks = MountHookModifiers.Normalize((_mountHooks ?? MountHookModifiers.Empty) with { Behaviors = value });
    }

    /// <summary>Whether a desktop-interaction modifier is set (the nested record exists only then).</summary>
    internal bool HasDesktop => _desktop is not null;

    /// <summary>Whether a keyboard-order setting is declared (spec 906 KA1/KN2: a page owns an order only then).</summary>
    internal bool DeclaresTabOrder => _desktop is { } d && (d.TabIndex is not null || d.IsTabStop == false);

    /// <summary>Runs against the native MAUI view after every mount and update; the escape hatch for anything not modelled.</summary>
    public Action<object>? Configure { get; init; }

    // Animation configuration (spec 905 §3.3), under WinUI's names. Neither forces a Controls view.

    /// <summary>Animates later changes of opacity, translation, scale and rotation; set by <c>.Animate</c>.</summary>
    public Microsoft.UI.Reactor.Animation.AnimationConfig? AnimationConfig { get; init; }

    /// <summary>The enter and exit transition; set by <c>.Transition</c>.</summary>
    public Microsoft.UI.Reactor.Animation.ElementTransition? ElementTransition { get; init; }

    /// <summary>The ref <c>.Ref(...)</c> attached; the engine binds it to the mounted view.</summary>
    internal Microsoft.UI.Reactor.Hosting.ElementRefCell? Ref { get; init; }

    /// <summary>Whether a 4e-1 interaction modifier is set (spec 906 §3.3.6): the nested record exists only then.</summary>
    internal bool HasInteraction => _interaction is not null;

    /// <summary>Whether a setting that only a <c>Microsoft.Maui.Controls</c> view supports is used.</summary>
    internal bool NeedsControls =>
        Style is not null || StyleClass is not null || Shadow is not null || Clip is not null || Handlers.BrushComparer.Normalize(Background) is not null
        || OnTap is not null || OnSwipe is not null || OnPan is not null || Configure is not null
        || HasInteraction || _mountHooks is not null
        || (ContextFlyout is not null && Handlers.DesktopRules.ContextFlyoutNeedsControls)
        || FlexGrow is not null || FlexShrink is not null || FlexBasis is not null || FlexAlignSelf is not null
        || AbsoluteBounds is not null || AbsoluteFlags is not null;
}

/// <summary>The nine interaction fields of <see cref="ViewModifiers"/> (spec 906 §3.8.7): stored apart, one reference per copy.</summary>
internal sealed record InteractionModifiers
{
    public static readonly InteractionModifiers Empty = new();

    public Action<object, PointerEventArgs>? OnPointerPressed { get; init; }
    public Action<object, PointerEventArgs>? OnPointerMoved { get; init; }
    public Action<object, PointerEventArgs>? OnPointerReleased { get; init; }
    public Action<object, PointerEventArgs>? OnPointerEntered { get; init; }
    public Action<object, PointerEventArgs>? OnPointerExited { get; init; }
    public Microsoft.UI.Reactor.Input.PinchGestureConfig? Pinch { get; init; }
    public Microsoft.UI.Reactor.Input.PanGestureConfig? Pan { get; init; }
    public Microsoft.UI.Reactor.Input.DragSourceConfig? DragSource { get; init; }
    public Microsoft.UI.Reactor.Input.DropTargetConfig? DropTarget { get; init; }
}

/// <summary>
/// The mount-only hooks and behaviors of <see cref="ViewModifiers"/> (spec 907 OM, BH): stored apart, one reference per copy.
/// </summary>
internal sealed record MountHookModifiers
{
    public static readonly MountHookModifiers Empty = new();

    public static MountHookModifiers? Normalize(MountHookModifiers value) => value == Empty ? null : value;

    public Action<View>? OnMount { get; init; }
    public Action<View>? OnUnmount { get; init; }
    public DeclaredBehaviors? Behaviors { get; init; }
}

/// <summary>The four desktop-interaction fields of <see cref="ViewModifiers"/> (spec 906 §7): stored apart, one reference per copy.</summary>
internal sealed record DesktopModifiers
{
    public static readonly DesktopModifiers Empty = new();

    public Microsoft.UI.Reactor.Core.MenuFlyoutContentElement? ContextFlyout { get; init; }
    public string? ToolTip { get; init; }
    public int? TabIndex { get; init; }
    public bool? IsTabStop { get; init; }
}

/// <summary>A row or column size for <c>Grid</c>: <c>Auto</c>, <c>*</c>, <c>2*</c> or an absolute number.</summary>
public static class GridLengths
{
    /// <summary>Parses a comma-separated list such as <c>"Auto,*,2*,48"</c>.</summary>
    public static GridLength[] Parse(string definitions)
    {
        if (string.IsNullOrWhiteSpace(definitions)) return [];
        var parts = definitions.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var result = new GridLength[parts.Length];
        for (var i = 0; i < parts.Length; i++) result[i] = ParseOne(parts[i]);
        return result;
    }

    private static GridLength ParseOne(string text)
    {
        if (text.Equals("auto", StringComparison.OrdinalIgnoreCase)) return GridLength.Auto;
        if (text.EndsWith('*'))
        {
            var weight = text.Length == 1 ? 1 : ParseNumber(text[..^1], text);
            return new GridLength(weight, GridUnitType.Star);
        }
        return new GridLength(ParseNumber(text, text), GridUnitType.Absolute);
    }

    private static double ParseNumber(string number, string original) =>
        double.TryParse(number, global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out var value) && value >= 0
            ? value
            : throw new FormatException($"'{original}' is not a grid length. Use Auto, *, 2* or a number.");
}
