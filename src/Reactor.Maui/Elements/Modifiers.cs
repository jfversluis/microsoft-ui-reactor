using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;
using Microsoft.UI.Reactor.Input;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// Fluent modifiers. Each returns a copy of the element with one setting changed; the generic
/// ones keep the concrete element type, so they chain: <c>Label("hi").Bold().Margin(8)</c>.
/// </summary>
public static partial class ViewElementExtensions
{
    private static T Modify<T>(T element, Func<ViewModifiers, ViewModifiers> change) where T : ViewElement =>
        (T)(((ViewElement)element) with { Modifiers = change(element.Modifiers ?? ViewModifiers.Empty) });

    // ── Layout ──────────────────────────────────────────────────────────────

    public static T Margin<T>(this T element, double uniform) where T : ViewElement =>
        Modify(element, m => m with { Margin = new Thickness(uniform) });

    public static T Margin<T>(this T element, double horizontal, double vertical) where T : ViewElement =>
        Modify(element, m => m with { Margin = new Thickness(horizontal, vertical) });

    public static T Margin<T>(this T element, double left, double top, double right, double bottom) where T : ViewElement =>
        Modify(element, m => m with { Margin = new Thickness(left, top, right, bottom) });

    public static T Width<T>(this T element, double width) where T : ViewElement =>
        Modify(element, m => m with { Width = width });

    public static T Height<T>(this T element, double height) where T : ViewElement =>
        Modify(element, m => m with { Height = height });

    public static T Size<T>(this T element, double width, double height) where T : ViewElement =>
        Modify(element, m => m with { Width = width, Height = height });

    public static T MinSize<T>(this T element, double? width = null, double? height = null) where T : ViewElement =>
        Modify(element, m => m with { MinWidth = width ?? m.MinWidth, MinHeight = height ?? m.MinHeight });

    public static T MaxSize<T>(this T element, double? width = null, double? height = null) where T : ViewElement =>
        Modify(element, m => m with { MaxWidth = width ?? m.MaxWidth, MaxHeight = height ?? m.MaxHeight });

    public static T HorizontalOptions<T>(this T element, LayoutOptions options) where T : ViewElement =>
        Modify(element, m => m with { HorizontalOptions = options });

    public static T VerticalOptions<T>(this T element, LayoutOptions options) where T : ViewElement =>
        Modify(element, m => m with { VerticalOptions = options });

    public static T Center<T>(this T element) where T : ViewElement =>
        Modify(element, m => m with { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center });

    /// <summary>Places the element in a parent <c>Grid</c>.</summary>
    public static T Grid<T>(this T element, int row, int column, int rowSpan = 1, int columnSpan = 1) where T : ViewElement =>
        Modify(element, m => m with { GridRow = row, GridColumn = column, GridRowSpan = rowSpan, GridColumnSpan = columnSpan });

    /// <summary>Sets how the element grows, shrinks and sizes in a parent <c>FlexLayout</c>.</summary>
    public static T Flex<T>(this T element, float grow = 0, float shrink = 1, FlexBasis? basis = null, FlexAlignSelf? alignSelf = null) where T : ViewElement =>
        Modify(element, m => m with { FlexGrow = grow, FlexShrink = shrink, FlexBasis = basis, FlexAlignSelf = alignSelf });

    /// <summary>Positions the element in a parent <c>AbsoluteLayout</c>.</summary>
    public static T Absolute<T>(this T element, Rect bounds, AbsoluteLayoutFlags flags = AbsoluteLayoutFlags.None) where T : ViewElement =>
        Modify(element, m => m with { AbsoluteBounds = bounds, AbsoluteFlags = flags });

    // ── Appearance ──────────────────────────────────────────────────────────

    public static T BackgroundColor<T>(this T element, Color? color) where T : ViewElement =>
        Modify(element, m => m with { BackgroundColor = color });

    public static T Background<T>(this T element, Brush? brush) where T : ViewElement =>
        Modify(element, m => m with { Background = brush });

    public static T Opacity<T>(this T element, double opacity) where T : ViewElement =>
        Modify(element, m => m with { Opacity = opacity });

    public static T IsVisible<T>(this T element, bool visible) where T : ViewElement =>
        Modify(element, m => m with { IsVisible = visible });

    public static T IsEnabled<T>(this T element, bool enabled) where T : ViewElement =>
        Modify(element, m => m with { IsEnabled = enabled });

    public static T Rotation<T>(this T element, double degrees) where T : ViewElement =>
        Modify(element, m => m with { Rotation = degrees });

    public static T Scale<T>(this T element, double scale) where T : ViewElement =>
        Modify(element, m => m with { Scale = scale });

    public static T Translation<T>(this T element, double x, double y) where T : ViewElement =>
        Modify(element, m => m with { TranslationX = x, TranslationY = y });

    /// <summary>
    /// Animates later changes of opacity, translation, scale and rotation (spec 905 §3.4.2): a mount writes at once, a
    /// change tweens from what is shown. <see cref="Microsoft.UI.Reactor.Animation.AnimateProperty.Offset"/> is
    /// translation; <see cref="Microsoft.UI.Reactor.Animation.AnimateProperty.CenterPoint"/> has no MAUI channel.
    /// </summary>
    public static T Animate<T>(this T element, Microsoft.UI.Reactor.Animation.Curve curve,
        Microsoft.UI.Reactor.Animation.AnimateProperty properties = Microsoft.UI.Reactor.Animation.AnimateProperty.All) where T : ViewElement
    {
        ArgumentNullException.ThrowIfNull(curve);
        return Modify(element, m => m with { AnimationConfig = new Microsoft.UI.Reactor.Animation.AnimationConfig(curve, properties) });
    }

    /// <summary>
    /// Plays the transition's enter side when the view mounts, and its exit side when it leaves a layout that keeps a list
    /// of children (spec 905 §3.4.5). The curve defaults to <c>Curve.Ease(300, Microsoft.UI.Reactor.Animation.Easing.Decelerate)</c>; an ambient
    /// <c>AnimationScope.WithAnimation</c> curve wins over it, as in WinUI.
    /// </summary>
    public static T Transition<T>(this T element, Microsoft.UI.Reactor.Animation.Transition transition, Microsoft.UI.Reactor.Animation.Curve? curve = null) where T : ViewElement
    {
        ArgumentNullException.ThrowIfNull(transition);
        return Modify(element, m => m with { ElementTransition = new Microsoft.UI.Reactor.Animation.ElementTransition(transition, curve) });
    }

    public static T ZIndex<T>(this T element, int zIndex) where T : ViewElement =>
        Modify(element, m => m with { ZIndex = zIndex });

    public static T Shadow<T>(this T element, Shadow? shadow) where T : ViewElement =>
        Modify(element, m => m with { Shadow = shadow });

    public static T Clip<T>(this T element, Geometry? clip) where T : ViewElement =>
        Modify(element, m => m with { Clip = clip });

    public static T InputTransparent<T>(this T element, bool transparent = true) where T : ViewElement =>
        Modify(element, m => m with { InputTransparent = transparent });

    /// <summary>
    /// Lays the view and its subtree out left to right or right to left; <c>MatchParent</c> clears it, so the view
    /// inherits again. Transforms, clips, shadows and gestures stay physical (spec 905 §4.4.1 FD9).
    /// </summary>
    public static T FlowDirection<T>(this T element, FlowDirection direction) where T : ViewElement =>
        Modify(element, m => m with { FlowDirection = direction == Microsoft.Maui.FlowDirection.MatchParent ? null : direction });

    /// <summary>Applies a MAUI <see cref="Microsoft.Maui.Controls.Style"/>.</summary>
    public static T Style<T>(this T element, Style? style) where T : ViewElement =>
        Modify(element, m => m with { Style = style });

    /// <summary>Applies MAUI style classes from the app's resources.</summary>
    public static T StyleClass<T>(this T element, params string[] classes) where T : ViewElement =>
        Modify(element, m => m with { StyleClass = classes });

    // ── Accessibility ───────────────────────────────────────────────────────

    /// <summary>Sets the automation id UI tests find the element by. Applied once, at mount.</summary>
    public static T AutomationId<T>(this T element, string automationId) where T : ViewElement =>
        Modify(element, m => m with { AutomationId = automationId });

    /// <summary>
    /// What a screen reader announces: the description (the accessible name), the hint and the heading level. Writes only
    /// the fields it is given, so it composes with <c>.AutomationName</c>, <c>.HelpText</c> and <c>.HeadingLevel</c> in
    /// either order; a heading level of <c>None</c> clears the heading, and a blank description or hint is none (UIKit would
    /// otherwise take an empty name as a reason to hide a label).
    /// </summary>
    public static T Semantics<T>(this T element, string? description = null, string? hint = null, SemanticHeadingLevel? headingLevel = null) where T : ViewElement =>
        Modify(element, m => m with
        {
            SemanticDescription = description is null ? m.SemanticDescription : NonBlank(description),
            SemanticHint = hint is null ? m.SemanticHint : NonBlank(hint),
            SemanticHeadingLevel = headingLevel is { } level ? level == Microsoft.Maui.SemanticHeadingLevel.None ? null : level : m.SemanticHeadingLevel,
        });

    /// <summary>WinUI's name for the accessible name: sets <c>.Semantics</c>' description alone.</summary>
    public static T AutomationName<T>(this T element, string? name) where T : ViewElement =>
        Modify(element, m => m with { SemanticDescription = NonBlank(name) });

    /// <summary>WinUI's name for the accessible help text: sets <c>.Semantics</c>' hint alone.</summary>
    public static T HelpText<T>(this T element, string? text) where T : ViewElement =>
        Modify(element, m => m with { SemanticHint = NonBlank(text) });

    private static string? NonBlank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <summary>WinUI's name for the heading level: sets <c>.Semantics</c>' heading alone; <c>None</c> clears it.</summary>
    public static T HeadingLevel<T>(this T element, SemanticHeadingLevel level) where T : ViewElement =>
        Modify(element, m => m with { SemanticHeadingLevel = level == Microsoft.Maui.SemanticHeadingLevel.None ? null : level });

    /// <summary>
    /// WinUI's name: the view itself isn't exposed to assistive technology; its children still are
    /// (MAUI's <c>IsInAccessibleTree = false</c>).
    /// </summary>
    public static T AccessibilityHidden<T>(this T element) where T : ViewElement =>
        Modify(element, m => m with { IsInAccessibleTree = false });

    /// <summary>
    /// MAUI's <c>AutomationProperties.IsInAccessibleTree</c>: true makes the view one accessibility element (on iOS its
    /// children are then no longer reached); false hides the view itself, its children stay.
    /// </summary>
    public static T IsInAccessibleTree<T>(this T element, bool inTree) where T : ViewElement =>
        Modify(element, m => m with { IsInAccessibleTree = inTree });

    /// <summary>MAUI's <c>AutomationProperties.ExcludedWithChildren</c>: hides the view and its whole subtree from assistive technology.</summary>
    public static T ExcludedWithChildren<T>(this T element, bool excluded = true) where T : ViewElement =>
        Modify(element, m => m with { ExcludedWithChildren = excluded });

    // ── Gestures ────────────────────────────────────────────────────────────

    public static T OnTap<T>(this T element, Action onTap, int taps = 1) where T : ViewElement =>
        Modify(element, m => m with { OnTap = onTap, TapCount = taps });

    public static T OnSwipe<T>(this T element, Action<SwipeDirection> onSwipe) where T : ViewElement =>
        Modify(element, m => m with { OnSwipe = onSwipe });

    /// <summary>
    /// MAUI's pan: every <c>PanGestureRecognizer</c> update, as MAUI reports it. It takes precedence over WinUI's
    /// <c>.OnPan(Action&lt;PanGesture&gt;, …)</c> for every call that binds to both (spec 906 §3.2, R1).
    /// </summary>
    [global::System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public static T OnPan<T>(this T element, Action<PanUpdatedEventArgs> onPan) where T : ViewElement =>
        Modify(element, m => m with { OnPan = onPan });

    // ── Interaction under WinUI's names (spec 906 §3) ───────────────────────

    /// <summary>
    /// WinUI's pan (spec 906 §3.3.3): no callback until the translation reaches <paramref name="minimumDistance"/>,
    /// then <paramref name="onBegan"/> once and <paramref name="onChanged"/>; <paramref name="onEnded"/> or
    /// <paramref name="onCancelled"/> once. Translation counts from where the platform's pan began, the position is
    /// the platform event's, the velocity is in device-independent units per millisecond. Shares MAUI's recognizer
    /// with <c>.OnPan(Action&lt;PanUpdatedEventArgs&gt;)</c>.
    /// </summary>
    public static T OnPan<T>(this T element,
        Action<PanGesture> onChanged,
        Action<PanGesture>? onEnded = null,
        Action<PanGesture>? onBegan = null,
        Action<PanGesture>? onCancelled = null,
        double minimumDistance = 0.0,
        PanAxis axis = PanAxis.Both,
        bool withInertia = false) where T : ViewElement =>
        Modify(element, m => m with
        {
            Pan = new PanGestureConfig(onChanged)
            {
                OnBegan = onBegan,
                OnEnded = onEnded,
                OnCancelled = onCancelled,
                MinimumDistance = minimumDistance,
                Axis = axis,
                WithInertia = withInertia,
            },
        });

    /// <summary>
    /// WinUI's pinch (spec 906 §3.3.2): the cumulative scale since the pinch began, the change since the previous
    /// update and the centre in the view. <paramref name="onBegan"/> and <paramref name="onChanged"/> with the first
    /// update; <paramref name="onEnded"/> (scale 1) or <paramref name="onCancelled"/> once.
    /// </summary>
    public static T OnPinch<T>(this T element,
        Action<PinchGesture> onChanged,
        Action<PinchGesture>? onEnded = null,
        Action<PinchGesture>? onBegan = null,
        Action<PinchGesture>? onCancelled = null,
        bool withInertia = false) where T : ViewElement =>
        Modify(element, m => m with
        {
            Pinch = new PinchGestureConfig(onChanged)
            {
                OnBegan = onBegan,
                OnEnded = onEnded,
                OnCancelled = onCancelled,
                WithInertia = withInertia,
            },
        });

    /// <summary>A primary or secondary press on the view (<see cref="PointerEventArgs.Button"/> says which); the sender is the view.</summary>
    public static T OnPointerPressed<T>(this T element, Action<object, PointerEventArgs> handler) where T : ViewElement =>
        Modify(element, m => m with { OnPointerPressed = handler });

    /// <summary>The pointer moves over the view, hovering or pressed.</summary>
    public static T OnPointerMoved<T>(this T element, Action<object, PointerEventArgs> handler) where T : ViewElement =>
        Modify(element, m => m with { OnPointerMoved = handler });

    /// <summary>A press on the view is released.</summary>
    public static T OnPointerReleased<T>(this T element, Action<object, PointerEventArgs> handler) where T : ViewElement =>
        Modify(element, m => m with { OnPointerReleased = handler });

    /// <summary>A hovering pointer (mouse, trackpad, pen) enters the view; a touch doesn't.</summary>
    public static T OnPointerEntered<T>(this T element, Action<object, PointerEventArgs> handler) where T : ViewElement =>
        Modify(element, m => m with { OnPointerEntered = handler });

    /// <summary>The pointer leaves the view.</summary>
    public static T OnPointerExited<T>(this T element, Action<object, PointerEventArgs> handler) where T : ViewElement =>
        Modify(element, m => m with { OnPointerExited = handler });

    // ── Desktop interaction (spec 906 §7) ──────────────────────────────────

    /// <summary>
    /// The view's context menu: a secondary click (Mac, an iPad pointer), a long press (iPhone, iPad, Android) or a mouse's
    /// context click (Android) shows it. Its items run the callbacks they were built with when shown (spec 906 CX4).
    /// </summary>
    public static T WithContextFlyout<T>(this T element, Microsoft.UI.Reactor.Core.MenuFlyoutContentElement? menu) where T : ViewElement =>
        Modify(element, m => m with { ContextFlyout = menu });

    /// <summary>The view's tooltip, shown by a hovering pointer (and Android's long press); null or "" clears it.</summary>
    public static T ToolTip<T>(this T element, string? tip) where T : ViewElement =>
        Modify(element, m => m with { ToolTip = tip });

    /// <summary>The view's place in its page's keyboard order: ascending, unset after every set one, ties in tree order.</summary>
    public static T TabIndex<T>(this T element, int index) where T : ViewElement =>
        Modify(element, m => m with { TabIndex = index });

    /// <summary>False leaves the view out of its page's keyboard order (it stays focusable by touch and from code).</summary>
    public static T IsTabStop<T>(this T element, bool isTabStop = true) where T : ViewElement =>
        Modify(element, m => m with { IsTabStop = isTabStop });

    /// <summary>
    /// Makes the view a drag source of <paramref name="getPayload"/>'s value, called once when a drag starts. Every
    /// target of that drag reads the same value. <paramref name="onEnd"/> is called once when the drag ends, with
    /// the operation a target committed, or <see cref="DragOperations.None"/> and cancelled; it is not called when the
    /// element is unmounted (or its cell rebound to another item) before the end, so clean up a move in the target's
    /// <c>OnDrop</c>. In process only: nothing of the drag reaches another app.
    /// </summary>
    public static T OnDragStart<T, TPayload>(this T element,
        Func<TPayload> getPayload,
        DragOperations? allowedOperations = null,
        Action<DragEndContext>? onEnd = null) where T : ViewElement =>
        Modify(element, m => m with
        {
            DragSource = new DragSourceConfig(() => DragData.Typed(getPayload()))
            {
                AllowedOperations = allowedOperations,
                OnEnd = onEnd,
            },
        });

    /// <summary>
    /// Makes the view a drag source of the <see cref="DragData"/> <paramref name="getData"/> builds when a drag starts.
    /// <paramref name="onEnd"/> as for the typed overload: not called once the element is unmounted or its cell rebound.
    /// </summary>
    public static T OnDragStart<T>(this T element,
        Func<DragData> getData,
        DragOperations? allowedOperations = null,
        Action<DragEndContext>? onEnd = null) where T : ViewElement =>
        Modify(element, m => m with
        {
            DragSource = new DragSourceConfig(getData)
            {
                AllowedOperations = allowedOperations,
                OnEnd = onEnd,
            },
        });

    /// <summary>
    /// Gates the view's drag source: when <paramref name="canDrag"/> returns false, a drag is cancelled as it starts. Call
    /// it after <c>.OnDragStart</c> (which replaces the whole source, as on WinUI); alone, it makes a source of an empty payload.
    /// </summary>
    public static T DraggableWhen<T>(this T element, Func<bool> canDrag) where T : ViewElement =>
        Modify(element, m => m with
        {
            DragSource = m.DragSource is { } existing
                ? existing with { CanDrag = canDrag }
                : new DragSourceConfig(static () => new DragData()) { CanDrag = canDrag },
        });

    /// <summary>
    /// Makes the view a drop target of <typeparamref name="TPayload"/>: <paramref name="onDrop"/> runs with the
    /// payload of a drag that holds one. The accepted operation is negotiated from <paramref name="acceptedOps"/> and
    /// the source's allowed operations (Move, then Copy, then Link).
    /// </summary>
    public static T OnDrop<T, TPayload>(this T element,
        Action<TPayload> onDrop,
        DragOperations acceptedOps = DragOperations.All) where T : ViewElement
    {
        var typed = new Action<DragTargetArgs>(args =>
        {
            if (!args.Data.TryGetTypedPayload<TPayload>(out var payload)) return;
            onDrop(payload);
            if (args.AcceptedOperation == DragOperations.None)
                args.AcceptedOperation = DragOperationNegotiation.Negotiate(args.AllowedOperations, acceptedOps);
        });
        return Modify(element, m => m with
        {
            DropTarget = (m.DropTarget ?? new DropTargetConfig()) with { TypedDrop = typed, AcceptedOperations = acceptedOps },
        });
    }

    /// <summary>Makes the view a drop target with the full <see cref="DragTargetArgs"/>.</summary>
    public static T OnDrop<T>(this T element,
        Action<DragTargetArgs> onDrop,
        DragOperations acceptedOps = DragOperations.All) where T : ViewElement =>
        Modify(element, m => m with
        {
            DropTarget = (m.DropTarget ?? new DropTargetConfig()) with { OnDrop = onDrop, AcceptedOperations = acceptedOps },
        });

    /// <summary>
    /// A drag enters the view. It only notifies, as on WinUI: accept or reject in <c>.OnDragOver</c> or <c>.OnDrop</c>
    /// (without an <c>.OnDragOver</c>, the negotiated default holds whatever the enter set).
    /// </summary>
    public static T OnDragEnter<T>(this T element, Action<DragTargetArgs> handler) where T : ViewElement =>
        Modify(element, m => m with { DropTarget = (m.DropTarget ?? new DropTargetConfig()) with { OnDragEnter = handler } });

    /// <summary>A drag moves over the view; set <see cref="DragTargetArgs.AcceptedOperation"/> to accept or reject it.</summary>
    public static T OnDragOver<T>(this T element, Action<DragTargetArgs> handler) where T : ViewElement =>
        Modify(element, m => m with { DropTarget = (m.DropTarget ?? new DropTargetConfig()) with { OnDragOver = handler } });

    /// <summary>A drag leaves the view without dropping.</summary>
    public static T OnDragLeave<T>(this T element, Action<DragTargetArgs> handler) where T : ViewElement =>
        Modify(element, m => m with { DropTarget = (m.DropTarget ?? new DropTargetConfig()) with { OnDragLeave = handler } });

    /// <summary>
    /// Attaches <paramref name="target"/>, so its <c>Current</c> is this element's view while the element
    /// is mounted; <see langword="null"/> detaches. With the direct renderer, a ref whose type the direct
    /// view isn't (<c>ElementRef&lt;Entry&gt;</c>) renders this element as a Controls view.
    /// </summary>
    public static TElement Ref<TElement, TView>(this TElement element, Microsoft.UI.Reactor.Input.ElementRef<TView>? target)
        where TElement : ViewElement where TView : class, IView =>
        Modify(element, m => m with { Ref = target?.Cell });

    /// <summary>
    /// Runs <paramref name="configure"/> against the native MAUI view after every mount and update.
    /// The escape hatch for settings no modifier models; keep it idempotent.
    /// </summary>
    public static T Set<T, TView>(this T element, Action<TView> configure) where T : ViewElement where TView : class =>
        Modify(element, m => m with { Configure = view => { if (view is TView typed) configure(typed); } });

    // ── Text ────────────────────────────────────────────────────────────────

    public static T FontSize<T>(this T element, double size) where T : TextViewElement =>
        (T)(((TextViewElement)element) with { FontSize = size });

    public static T Bold<T>(this T element) where T : TextViewElement =>
        (T)(((TextViewElement)element) with { FontAttributes = (element.FontAttributes ?? Microsoft.Maui.Controls.FontAttributes.None) | Microsoft.Maui.Controls.FontAttributes.Bold });

    public static T Italic<T>(this T element) where T : TextViewElement =>
        (T)(((TextViewElement)element) with { FontAttributes = (element.FontAttributes ?? Microsoft.Maui.Controls.FontAttributes.None) | Microsoft.Maui.Controls.FontAttributes.Italic });

    public static T FontFamily<T>(this T element, string family) where T : TextViewElement =>
        (T)(((TextViewElement)element) with { FontFamily = family });

    public static T TextColor<T>(this T element, Color? color) where T : TextViewElement =>
        (T)(((TextViewElement)element) with { TextColor = color });

    public static T CharacterSpacing<T>(this T element, double spacing) where T : TextViewElement =>
        (T)(((TextViewElement)element) with { CharacterSpacing = spacing });

    public static LabelElement Strikethrough(this LabelElement element, bool enabled = true) =>
        element with { TextDecorations = enabled ? Microsoft.Maui.TextDecorations.Strikethrough : null };

    public static LabelElement Underline(this LabelElement element, bool enabled = true) =>
        element with { TextDecorations = enabled ? Microsoft.Maui.TextDecorations.Underline : null };

    public static LabelElement Padding(this LabelElement element, double uniform) => element with { Padding = new Thickness(uniform) };

    public static LabelElement Padding(this LabelElement element, double horizontal, double vertical) =>
        element with { Padding = new Thickness(horizontal, vertical) };

    /// <summary>The line height, as a multiple of the font's (MAUI's <c>LineHeight</c>).</summary>
    public static LabelElement LineHeight(this LabelElement element, double multiple) => element with { LineHeight = multiple };

    public static LabelElement TextTransform(this LabelElement element, TextTransform transform) => element with { TextTransform = transform };

    public static LabelElement MaxLines(this LabelElement element, int lines) =>
        element with { MaxLines = lines, LineBreakMode = Microsoft.Maui.LineBreakMode.TailTruncation };

    public static LabelElement TextAlignment(this LabelElement element, TextAlignment horizontal, TextAlignment? vertical = null) =>
        element with { HorizontalTextAlignment = horizontal, VerticalTextAlignment = vertical ?? element.VerticalTextAlignment };

    // ── Border ──────────────────────────────────────────────────────────────

    public static BorderElement Padding(this BorderElement element, double uniform) => element with { Padding = new Thickness(uniform) };

    public static BorderElement Padding(this BorderElement element, double horizontal, double vertical) =>
        element with { Padding = new Thickness(horizontal, vertical) };

    /// <summary>A solid border, 1 unit thick unless given; <c>null</c> removes the stroke.</summary>
    public static BorderElement Stroke(this BorderElement element, Color? color, double thickness = 1) =>
        element with { Stroke = color is null ? null : (Brush)color, StrokeThickness = thickness };

    /// <summary>
    /// A border painted with <paramref name="brush"/>, compared by value; <c>null</c> removes the stroke.
    /// A <c>null</c> thickness keeps the current one, as for shapes.
    /// </summary>
    public static BorderElement Stroke(this BorderElement element, Brush? brush, double? thickness = null) =>
        element with { Stroke = brush, StrokeThickness = thickness ?? element.StrokeThickness };

    public static BorderElement CornerRadius(this BorderElement element, double radius) => element with { CornerRadius = new CornerRadius(radius) };

    // ── Content view ────────────────────────────────────────────────────────

    public static ContentViewElement Padding(this ContentViewElement element, double uniform) => element with { Padding = new Thickness(uniform) };

    public static ContentViewElement Padding(this ContentViewElement element, double horizontal, double vertical) =>
        element with { Padding = new Thickness(horizontal, vertical) };

    // ── Shapes (spec 904 §4.3) ──────────────────────────────────────────────

    /// <summary>Fills the shape with <paramref name="brush"/>, compared by value; <c>null</c> removes the fill.</summary>
    public static T Fill<T>(this T shape, Brush? brush) where T : ShapeElement =>
        (T)(((ShapeElement)shape) with { Fill = brush });

    /// <summary>Fills the shape with <paramref name="color"/>; <c>null</c> removes the fill.</summary>
    public static T Fill<T>(this T shape, Color? color) where T : ShapeElement =>
        (T)(((ShapeElement)shape) with { Fill = color is null ? null : (Brush)color });

    /// <summary>Strokes the shape with <paramref name="brush"/>, compared by value; <c>null</c> removes the stroke. A <c>null</c> thickness keeps the current one.</summary>
    public static T Stroke<T>(this T shape, Brush? brush, double? thickness = null) where T : ShapeElement =>
        (T)(((ShapeElement)shape) with { Stroke = brush, StrokeThickness = thickness ?? shape.StrokeThickness });

    /// <summary>Strokes the shape with <paramref name="color"/>; <c>null</c> removes the stroke. A <c>null</c> thickness keeps the current one.</summary>
    public static T Stroke<T>(this T shape, Color? color, double? thickness = null) where T : ShapeElement =>
        (T)(((ShapeElement)shape) with { Stroke = color is null ? null : (Brush)color, StrokeThickness = thickness ?? shape.StrokeThickness });

    public static T StrokeThickness<T>(this T shape, double thickness) where T : ShapeElement =>
        (T)(((ShapeElement)shape) with { StrokeThickness = thickness });

    /// <summary>Dash and gap lengths, in multiples of the stroke thickness (copied).</summary>
    public static T StrokeDashArray<T>(this T shape, params double[] dashes) where T : ShapeElement =>
        (T)(((ShapeElement)shape) with { StrokeDashArray = dashes });

    /// <summary>Where the dash pattern starts, in multiples of the stroke thickness.</summary>
    public static T StrokeDashOffset<T>(this T shape, double offset) where T : ShapeElement =>
        (T)(((ShapeElement)shape) with { StrokeDashOffset = offset });

    /// <summary>How far a miter join may extend, relative to half the stroke thickness.</summary>
    public static T StrokeMiterLimit<T>(this T shape, double limit) where T : ShapeElement =>
        (T)(((ShapeElement)shape) with { StrokeMiterLimit = limit });

    /// <summary>How the polygon's interior is determined for its fill.</summary>
    public static PolygonElement FillRule(this PolygonElement polygon, FillRule rule) => polygon with { FillRule = rule };

    /// <summary>How the polyline's interior is determined for its fill.</summary>
    public static PolylineElement FillRule(this PolylineElement polyline, FillRule rule) => polyline with { FillRule = rule };

    public static T StrokeLineCap<T>(this T shape, PenLineCap cap) where T : ShapeElement =>
        (T)(((ShapeElement)shape) with { StrokeLineCap = cap });

    public static T StrokeLineJoin<T>(this T shape, PenLineJoin join) where T : ShapeElement =>
        (T)(((ShapeElement)shape) with { StrokeLineJoin = join });

    /// <summary>How the geometry stretches into the shape's box.</summary>
    public static T Aspect<T>(this T shape, Stretch aspect) where T : ShapeElement =>
        (T)(((ShapeElement)shape) with { Aspect = aspect });

    /// <summary>Rounds the rectangle's corners; <paramref name="y"/> defaults to <paramref name="x"/>.</summary>
    public static RectangleElement Radius(this RectangleElement rectangle, double x, double? y = null) =>
        rectangle with { RadiusX = x, RadiusY = y ?? x };

    // ── Layout containers ───────────────────────────────────────────────────

    public static T Padding<T>(this T element, double uniform) where T : LayoutElement =>
        (T)(((LayoutElement)element) with { Padding = new Thickness(uniform) });

    public static T Padding<T>(this T element, double horizontal, double vertical) where T : LayoutElement =>
        (T)(((LayoutElement)element) with { Padding = new Thickness(horizontal, vertical) });
}

/// <summary>Fluent modifiers for the runs of a formatted label; they keep the run's type.</summary>
public static class RichTextInlineExtensions
{
    public static T FontSize<T>(this T inline, double size) where T : RichTextInline =>
        (T)(((RichTextInline)inline) with { FontSize = size });

    public static T Bold<T>(this T inline) where T : RichTextInline =>
        (T)(((RichTextInline)inline) with { FontAttributes = (inline.FontAttributes ?? Microsoft.Maui.Controls.FontAttributes.None) | Microsoft.Maui.Controls.FontAttributes.Bold });

    public static T Italic<T>(this T inline) where T : RichTextInline =>
        (T)(((RichTextInline)inline) with { FontAttributes = (inline.FontAttributes ?? Microsoft.Maui.Controls.FontAttributes.None) | Microsoft.Maui.Controls.FontAttributes.Italic });

    public static T FontFamily<T>(this T inline, string family) where T : RichTextInline =>
        (T)(((RichTextInline)inline) with { FontFamily = family });

    public static T TextColor<T>(this T inline, Color? color) where T : RichTextInline =>
        (T)(((RichTextInline)inline) with { TextColor = color });

    public static T BackgroundColor<T>(this T inline, Color? color) where T : RichTextInline =>
        (T)(((RichTextInline)inline) with { BackgroundColor = color });

    public static T CharacterSpacing<T>(this T inline, double spacing) where T : RichTextInline =>
        (T)(((RichTextInline)inline) with { CharacterSpacing = spacing });

    public static T LineHeight<T>(this T inline, double multiple) where T : RichTextInline =>
        (T)(((RichTextInline)inline) with { LineHeight = multiple });

    public static T TextTransform<T>(this T inline, TextTransform transform) where T : RichTextInline =>
        (T)(((RichTextInline)inline) with { TextTransform = transform });

    /// <summary>Turns the underline on or off, keeping any other decoration (a hyperlink starts underlined).</summary>
    public static T Underline<T>(this T inline, bool enabled = true) where T : RichTextInline =>
        Decorate(inline, Microsoft.Maui.TextDecorations.Underline, enabled);

    /// <summary>Turns the strikethrough on or off, keeping any other decoration.</summary>
    public static T Strikethrough<T>(this T inline, bool enabled = true) where T : RichTextInline =>
        Decorate(inline, Microsoft.Maui.TextDecorations.Strikethrough, enabled);

    private static T Decorate<T>(T inline, TextDecorations flag, bool enabled) where T : RichTextInline
    {
        var current = inline.TextDecorations ?? (inline is RichTextHyperlink ? Microsoft.Maui.TextDecorations.Underline : Microsoft.Maui.TextDecorations.None);
        return (T)(((RichTextInline)inline) with { TextDecorations = enabled ? current | flag : current & ~flag });
    }
}
