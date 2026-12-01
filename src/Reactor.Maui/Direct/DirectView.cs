using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Primitives;
using LayoutAlignment = Microsoft.Maui.Primitives.LayoutAlignment;

namespace Microsoft.UI.Reactor.Maui.Direct;

/// <summary>
/// Base class for views that implement MAUI's Core view interfaces directly, the way Comet did.
/// MAUI's stock handlers render them; no <c>Microsoft.Maui.Controls</c> object or bindable
/// property is involved. Properties are plain fields: a write stores the value and asks the
/// handler to re-map that one property.
/// </summary>
public abstract class DirectView : IView, IVisualTreeElement
{
    private IViewHandler? _handler;

    public IElement? Parent { get; internal set; }

    /// <summary>The bridge that carries this view's Controls memberships and represents it in a stock layout (spec 071 §2.11.1).</summary>
    internal ReactorBridge? Bridge { get; set; }

    // The view's own enabling and transparency, which its bridge carries as local values (spec 071 §2.8 rule 3,
    // §2.11.2 rule 2); the view itself is written its effective values.
    internal bool OwnEnabled { get; set; } = true;
    internal bool OwnTransparent { get; set; }

    /// <summary>
    /// The host node told when the bridge's MAUI-coerced enabling or transparency changes outside Reactor's own writes;
    /// a reference rather than a delegate, so a mount allocates nothing for it.
    /// </summary>
    internal global::Microsoft.UI.Reactor.Hosting.Node? InputOwner { get; set; }

    // Visual-tree tools (hot reload, inspectors, UI test drivers) walk this tree. The parent is the slot owner's
    // managed node: its bridge when it is represented by one (spec 071 §2.11.1 rule 3).
    IVisualTreeElement? IVisualTreeElement.GetVisualParent() =>
        Parent is DirectView { Bridge: { } bridge } ? bridge : Parent as IVisualTreeElement;

    IReadOnlyList<IVisualTreeElement> IVisualTreeElement.GetVisualChildren() => VisualChildren;

    private protected virtual IReadOnlyList<IVisualTreeElement> VisualChildren => [];

    public IViewHandler? Handler
    {
        get => _handler;
        set
        {
            var previous = _handler;
            _handler = value;
            HandlerChanged?.Invoke();
            HandlerChangedHook?.Invoke(this, previous);
        }
    }

    IElementHandler? IElement.Handler
    {
        get => _handler;
        set => Handler = (IViewHandler?)value;
    }

    /// <summary>Raised after a handler connects or disconnects.</summary>
    internal event Action? HandlerChanged;

    // Android's default resolver's registration of this view (spec 071 §2.9): null, the resolver (registered, no handler
    // adopted yet), or the adoption record it shares with every view adopted in the same generation. One field, so
    // other platforms pay one reference per view.
    internal object? Defaults { get; set; }

    /// <summary>
    /// One process-wide observer of every direct view's handler changes, given the previous handler (Android's default
    /// resolver).
    /// </summary>
    internal static Action<DirectView, object?>? HandlerChangedHook { get; set; }

    public string AutomationId { get; internal set; } = "";
    public LayoutAlignment HorizontalLayoutAlignment { get; private set; } = LayoutAlignment.Fill;
    public LayoutAlignment VerticalLayoutAlignment { get; private set; } = LayoutAlignment.Fill;
    public Thickness Margin { get; private set; }
    public double Width { get; private set; } = Dimension.Unset;
    public double Height { get; private set; } = Dimension.Unset;
    public double MinimumWidth { get; private set; } = Dimension.Minimum;
    public double MaximumWidth { get; private set; } = Dimension.Maximum;
    public double MinimumHeight { get; private set; } = Dimension.Minimum;
    public double MaximumHeight { get; private set; } = Dimension.Maximum;

    public Rect Frame { get; set; }
    public Size DesiredSize { get; private set; }
    public bool IsFocused { get; set; }

    public FlowDirection FlowDirection => FlowDirection.MatchParent;
    public Semantics? Semantics { get; private set; }
    public IShape? Clip => null;
    public IShadow? Shadow => null;
    public bool IsEnabled { get; private set; } = true;
    public Visibility Visibility { get; private set; } = Visibility.Visible;
    public double Opacity => _presented is { } p && p.HasOpacity ? p.Opacity : _opacity;
    public Paint? Background { get; private set; }
    public int ZIndex { get; private set; }
    public bool InputTransparent { get; private set; }

    // The channels (spec 071 §3.4.4): MAUI reads the presented value while a tween owns one, the declared value otherwise.
    public double TranslationX => _presented is { } p && p.HasTranslation ? p.TranslationX : _translationX;
    public double TranslationY => _presented is { } p && p.HasTranslation ? p.TranslationY : _translationY;
    public double Scale => _presented is { } p && p.HasScale ? p.Scale : _scale;
    public double ScaleX => 1;
    public double ScaleY => 1;
    public double Rotation => _presented is { } p && p.HasRotation ? p.Rotation : _rotation;

    // The declared values, which ApplyModifiers compares and writes (never the presentation, §3.4.4).
    private double _opacity = 1;
    private double _translationX;
    private double _translationY;
    private double _scale = 1;
    private double _rotation;

    // The presentation overrides, one per channel, each owned by the generation that set it; allocated at the first tween.
    private Presented? _presented;

    private sealed class Presented
    {
        public bool HasOpacity, HasTranslation, HasScale, HasRotation;
        public double Opacity, TranslationX, TranslationY, Scale, Rotation;
        public long OpacityGen, TranslationGen, ScaleGen, RotationGen;
    }

    /// <summary>The declared value of a channel (X, Y); translation's Y is the second.</summary>
    internal (double X, double Y) Declared(Animation.AnimChannel channel) => channel switch
    {
        Animation.AnimChannel.Opacity => (_opacity, 0),
        Animation.AnimChannel.Translation => (_translationX, _translationY),
        Animation.AnimChannel.Scale => (_scale, 0),
        _ => (_rotation, 0),
    };

    /// <summary>The generation owning the channel's override, or null when there is none.</summary>
    internal long? PresentedGeneration(Animation.AnimChannel channel) => _presented is not { } p ? null : channel switch
    {
        Animation.AnimChannel.Opacity => p.HasOpacity ? p.OpacityGen : null,
        Animation.AnimChannel.Translation => p.HasTranslation ? p.TranslationGen : null,
        Animation.AnimChannel.Scale => p.HasScale ? p.ScaleGen : null,
        _ => p.HasRotation ? p.RotationGen : null,
    };

    /// <summary>Sets the channel's override for <paramref name="generation"/>, and re-maps when the shown value changes.</summary>
    internal void SetPresented(Animation.AnimChannel channel, double x, double y, long generation, bool remap = true)
    {
        var p = _presented ??= new Presented();
        bool changed;
        switch (channel)
        {
            case Animation.AnimChannel.Opacity:
                changed = !p.HasOpacity ? x != _opacity : x != p.Opacity;
                (p.HasOpacity, p.Opacity, p.OpacityGen) = (true, x, generation);
                if (changed && remap) Remap(nameof(IView.Opacity));
                break;
            case Animation.AnimChannel.Translation:
                var changedX = !p.HasTranslation ? x != _translationX : x != p.TranslationX;
                var changedY = !p.HasTranslation ? y != _translationY : y != p.TranslationY;
                (p.HasTranslation, p.TranslationX, p.TranslationY, p.TranslationGen) = (true, x, y, generation);
                if (remap && changedX) Remap(nameof(IView.TranslationX));
                if (remap && changedY) Remap(nameof(IView.TranslationY));
                break;
            case Animation.AnimChannel.Scale:
                changed = !p.HasScale ? x != _scale : x != p.Scale;
                (p.HasScale, p.Scale, p.ScaleGen) = (true, x, generation);
                if (changed && remap) Remap(nameof(IView.Scale));
                break;
            default:
                changed = !p.HasRotation ? x != _rotation : x != p.Rotation;
                (p.HasRotation, p.Rotation, p.RotationGen) = (true, x, generation);
                if (changed && remap) Remap(nameof(IView.Rotation));
                break;
        }
    }

    /// <summary>
    /// Removes the channel's override (P2, P3), when <paramref name="generation"/> is null or still owns it; re-maps only
    /// when the shown value changes. Returns whether it removed one.
    /// </summary>
    internal bool ClearPresented(Animation.AnimChannel channel, long? generation = null, bool remap = true)
    {
        if (_presented is not { } p) return false;
        if (PresentedGeneration(channel) is not { } owner || (generation is { } g && g != owner)) return false;
        switch (channel)
        {
            case Animation.AnimChannel.Opacity:
                p.HasOpacity = false;
                if (remap && p.Opacity != _opacity) Remap(nameof(IView.Opacity));
                break;
            case Animation.AnimChannel.Translation:
                p.HasTranslation = false;
                if (remap && p.TranslationX != _translationX) Remap(nameof(IView.TranslationX));
                if (remap && p.TranslationY != _translationY) Remap(nameof(IView.TranslationY));
                break;
            case Animation.AnimChannel.Scale:
                p.HasScale = false;
                if (remap && p.Scale != _scale) Remap(nameof(IView.Scale));
                break;
            default:
                p.HasRotation = false;
                if (remap && p.Rotation != _rotation) Remap(nameof(IView.Rotation));
                break;
        }
        if (!p.HasOpacity && !p.HasTranslation && !p.HasScale && !p.HasRotation) _presented = null;
        return true;
    }

    /// <summary>Re-maps a channel whose shown value may have drifted (a rebind's force-establish, F2).</summary>
    internal void RemapChannel(Animation.AnimChannel channel)
    {
        switch (channel)
        {
            case Animation.AnimChannel.Opacity: Remap(nameof(IView.Opacity)); break;
            case Animation.AnimChannel.Translation: Remap(nameof(IView.TranslationX)); Remap(nameof(IView.TranslationY)); break;
            case Animation.AnimChannel.Scale: Remap(nameof(IView.Scale)); break;
            default: Remap(nameof(IView.Rotation)); break;
        }
    }

    /// <summary>Makes a ghost's view input-transparent for the rest of its exit (spec 071 §3.4.5 E9).</summary>
    internal void ForceInputTransparent()
    {
        if (InputTransparent) return;
        InputTransparent = true;
        Remap(nameof(IView.InputTransparent));
    }
    public double RotationX => 0;
    public double RotationY => 0;
    public double AnchorX => 0.5;
    public double AnchorY => 0.5;

    // Placement in a parent grid.
    internal int GridRow { get; private set; }
    internal int GridColumn { get; private set; }
    internal int GridRowSpan { get; private set; } = 1;
    internal int GridColumnSpan { get; private set; } = 1;

    public Size Measure(double widthConstraint, double heightConstraint) =>
        DesiredSize = this.ComputeDesiredSize(widthConstraint, heightConstraint);

    /// <summary>Whether a layout pass has arranged this view: its default <see cref="Frame"/> of zero can't tell (spec 070 §2.6.1).</summary>
    internal bool IsArranged { get; private set; }

    public Size Arrange(Rect bounds)
    {
        IsArranged = true;
        Frame = this.ComputeFrame(bounds);
        _handler?.PlatformArrange(Frame);
        return Frame.Size;
    }

    // The platform propagates the invalidation to ancestors (requestLayout on Android, the
    // superview walk on iOS), so there is no managed-side parent walk as in Controls.
    public void InvalidateMeasure()
    {
        MeasureInvalidated?.Invoke(this);
        _handler?.Invoke(nameof(IView.InvalidateMeasure));
    }

    /// <summary>Called for every measure invalidation of a direct view; for tests (a field per view would cost every view).</summary>
    internal static Action<DirectView>? MeasureInvalidated { get; set; }

    public void InvalidateArrange() { }

    /// <summary>Focuses the platform view through the handler's <c>Focus</c> command, as a Controls view does.</summary>
    public bool Focus()
    {
        if (_handler is null) return false;
        var request = new FocusRequest();
        _handler.Invoke(nameof(IView.Focus), request);
        // A handler that doesn't map the command leaves no result.
        request.TrySetResult(false);
        return request.Result;
    }

    public void Unfocus() => _handler?.Invoke(nameof(IView.Unfocus));

    /// <summary>
    /// Applies the shared settings. Returns whether anything that affects size changed. An update can
    /// pass <see langword="null"/> modifiers (an element without any), so mounting is explicit.
    /// </summary>
    internal void ApplyModifiers(ViewModifiers? previous, ViewModifiers? next, bool mounting)
    {
        var p = previous ?? ViewModifiers.Empty;
        var n = next ?? ViewModifiers.Empty;
        if (ReferenceEquals(p, n)) return;
        if (mounting) { if (n.AutomationId is { } automationId) AutomationId = automationId; }
        else Handlers.AutomationIds.WarnIfChanged(this, p.AutomationId, n.AutomationId, "View.AutomationId");

        var measure = false;
        measure |= Set(Margin, n.Margin ?? default, v => Margin = v, nameof(IView.Margin));
        measure |= Set(Width, n.Width ?? Dimension.Unset, v => Width = v, nameof(IView.Width));
        measure |= Set(Height, n.Height ?? Dimension.Unset, v => Height = v, nameof(IView.Height));
        measure |= Set(MinimumWidth, n.MinWidth ?? Dimension.Minimum, v => MinimumWidth = v, nameof(IView.MinimumWidth));
        measure |= Set(MinimumHeight, n.MinHeight ?? Dimension.Minimum, v => MinimumHeight = v, nameof(IView.MinimumHeight));
        measure |= Set(MaximumWidth, n.MaxWidth ?? Dimension.Maximum, v => MaximumWidth = v, nameof(IView.MaximumWidth));
        measure |= Set(MaximumHeight, n.MaxHeight ?? Dimension.Maximum, v => MaximumHeight = v, nameof(IView.MaximumHeight));
        measure |= Set(HorizontalLayoutAlignment, ToAlignment(n.HorizontalOptions), v => HorizontalLayoutAlignment = v, null);
        measure |= Set(VerticalLayoutAlignment, ToAlignment(n.VerticalOptions), v => VerticalLayoutAlignment = v, null);
        measure |= Set(GridRow, n.GridRow ?? 0, v => GridRow = v, null);
        measure |= Set(GridColumn, n.GridColumn ?? 0, v => GridColumn = v, null);
        measure |= Set(GridRowSpan, n.GridRowSpan ?? 1, v => GridRowSpan = v, null);
        measure |= Set(GridColumnSpan, n.GridColumnSpan ?? 1, v => GridColumnSpan = v, null);
        var visibility = n.IsVisible == false ? Visibility.Collapsed : Visibility.Visible;
        if (Set(Visibility, visibility, v => Visibility = v, nameof(IView.Visibility)))
        {
            measure = true;
            (Parent as IView)?.InvalidateMeasure();
        }

        // The channels compare the declared fields, never the presentation, so a render during a tween doesn't snap it (§3.4.4).
        Set(_opacity, n.Opacity ?? 1, v => _opacity = v, nameof(IView.Opacity));
        Set(IsEnabled, n.IsEnabled ?? true, v => IsEnabled = v, nameof(IView.IsEnabled));
        Set(_rotation, n.Rotation ?? 0, v => _rotation = v, nameof(IView.Rotation));
        Set(_scale, n.Scale ?? 1, v => _scale = v, nameof(IView.Scale));
        Set(_translationX, n.TranslationX ?? 0, v => _translationX = v, nameof(IView.TranslationX));
        Set(_translationY, n.TranslationY ?? 0, v => _translationY = v, nameof(IView.TranslationY));
        Set(ZIndex, n.ZIndex ?? 0, v => ZIndex = v, nameof(IView.ZIndex));
        Set(InputTransparent, n.InputTransparent ?? false, v => InputTransparent = v, nameof(IView.InputTransparent));
        if (!Equals(p.BackgroundColor, n.BackgroundColor))
        {
            Background = n.BackgroundColor is { } color ? new SolidPaint(color) : null;
            Remap(nameof(IView.Background));
        }
        if (p.SemanticDescription != n.SemanticDescription || p.SemanticHint != n.SemanticHint || p.SemanticHeadingLevel != n.SemanticHeadingLevel)
        {
            Semantics = n.SemanticDescription is null && n.SemanticHint is null && n.SemanticHeadingLevel is null
                ? null
                : new Semantics
                {
                    Description = n.SemanticDescription,
                    Hint = n.SemanticHint,
                    HeadingLevel = n.SemanticHeadingLevel ?? SemanticHeadingLevel.None,
                };
            Remap(nameof(IView.Semantics));
        }

        if (measure) InvalidateMeasure();
    }

    [ThreadStatic] private static Action<DirectView, string>? t_written;

    /// <summary>Called for each property write ApplyModifiers issues on a direct view (attempted writes, spec 071 §3.1); for tests.</summary>
    internal static Action<DirectView, string>? Written { get => t_written; set => t_written = value; }

    private bool Set<T>(T current, T value, Action<T> assign, string? property)
    {
        if (EqualityComparer<T>.Default.Equals(current, value)) return false;
        assign(value);
        // After the assignment, before the remap: what the mapping reads (the presentation while a tween owns it).
        if (property is not null) t_written?.Invoke(this, property);
        if (property is not null) Remap(property);
        return true;
    }

    private static LayoutAlignment ToAlignment(LayoutOptions? options) => options?.Alignment switch
    {
        null or Microsoft.Maui.Controls.LayoutAlignment.Fill => LayoutAlignment.Fill,
        Microsoft.Maui.Controls.LayoutAlignment.Start => LayoutAlignment.Start,
        Microsoft.Maui.Controls.LayoutAlignment.Center => LayoutAlignment.Center,
        _ => LayoutAlignment.End,
    };

    /// <summary>Asks the handler to push one property to the platform view.</summary>
    protected void Remap(string property) => _handler?.UpdateValue(property);
}
