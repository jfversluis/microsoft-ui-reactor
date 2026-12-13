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
public abstract class DirectView : IView, IVisualTreeElement, IToolTipElement
{
    private ToolTip? _toolTip;

    /// <summary>The tooltip MAUI's handler shows (spec 906 TT1); written by Reactor's tooltip modifier.</summary>
    ToolTip? IToolTipElement.ToolTip => _toolTip;

    internal string? ToolTipText => _toolTip?.Content as string;

    /// <summary>TT1, TT2: the tooltip's text, or none; one remap per change.</summary>
    internal void SetToolTip(string? text)
    {
        if (ToolTipText == text) return;
        _toolTip = text is null ? null : new ToolTip { Content = text };
        t_written?.Invoke(this, nameof(IToolTipElement.ToolTip));
        Remap(nameof(IToolTipElement.ToolTip));
    }

    private IViewHandler? _handler;

    /// <summary>The live node that mounts this view (spec 907 OW1); a field, so a direct view's mount costs no table entry.</summary>
    internal Microsoft.UI.Reactor.Hosting.Node? MountOwner;

    public IElement? Parent { get; internal set; }

    /// <summary>The bridge that carries this view's Controls memberships and represents it in a stock layout (spec 905 §2.11.1).</summary>
    internal ReactorBridge? Bridge { get; set; }

    // The view's own enabling and transparency, which its bridge carries as local values (spec 905 §2.8 rule 3,
    // §2.11.2 rule 2); the view itself is written its effective values.
    internal bool OwnEnabled { get; set; } = true;
    internal bool OwnTransparent { get; set; }

    /// <summary>
    /// The host node told when the bridge's MAUI-coerced enabling or transparency changes outside Reactor's own writes;
    /// a reference rather than a delegate, so a mount allocates nothing for it.
    /// </summary>
    internal global::Microsoft.UI.Reactor.Hosting.Node? InputOwner { get; set; }

    // Visual-tree tools (hot reload, inspectors, UI test drivers) walk this tree. The parent is the slot owner's
    // managed node: its bridge when it is represented by one (spec 905 §2.11.1 rule 3).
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

    // Android's default resolver's registration of this view (spec 905 §2.9): null, the resolver (registered, no handler
    // adopted yet), or the adoption record it shares with every view adopted in the same generation. One field, so
    // other platforms pay one reference per view.
    internal object? Defaults { get; set; }

    /// <summary>
    /// One process-wide observer of every direct view's handler changes, given the previous handler (Android's default
    /// resolver).
    /// </summary>
    internal static Action<DirectView, object?>? HandlerChangedHook { get; set; }

    // Null unless declared, as MAUI's views (PR #39 L1: an empty one is an empty accessibilityIdentifier on Apple).
    public string AutomationId { get; internal set; } = null!;
    public LayoutAlignment HorizontalLayoutAlignment { get; private set; } = LayoutAlignment.Fill;
    public LayoutAlignment VerticalLayoutAlignment { get; private set; } = LayoutAlignment.Fill;
    public Thickness Margin { get; private set; }
    public double Width { get; private set; } = Dimension.Unset;
    public double Height { get; private set; } = Dimension.Unset;
    // Spec 908 WDM1: an undeclared minimum is Unset (NaN), as a Controls view reports it: MAUI's Windows mapper writes a
    // set minimum as the native's local MinHeight/MinWidth, and a 0 there overrode the control's theme minimum (a WinUI
    // ProgressBar laid out 0 high, W39). Android resolves Unset to 0, so nothing changes there; iOS reads it in its frame.
    public double MinimumWidth { get; private set; } = Dimension.Unset;
    public double MaximumWidth { get; private set; } = Dimension.Maximum;
    public double MinimumHeight { get; private set; } = Dimension.Unset;
    public double MaximumHeight { get; private set; } = Dimension.Maximum;

    public Rect Frame { get; set; }
    public Size DesiredSize { get; private set; }
    public bool IsFocused { get; set; }

    public FlowDirection FlowDirection => _flowDirection;
    private FlowDirection _flowDirection = FlowDirection.MatchParent;

    /// <summary>
    /// Sets the view's own direction (spec 905 §4.4.1 FD3): the field MAUI's mapping reads, its bridge's local value (FD6),
    /// and a measure invalidation, since MAUI mirrors in the arrange. A ghost's freeze goes through here too (FD11, B2).
    /// </summary>
    internal void SetOwnFlowDirection(FlowDirection direction)
    {
        if (_flowDirection == direction) return;
        _flowDirection = direction;
        t_written?.Invoke(this, nameof(IView.FlowDirection));
        Remap(nameof(IView.FlowDirection));
        Bridge?.WriteDirection(direction);
        InvalidateMeasure();
    }
    public Semantics? Semantics { get; private set; }
    public IShape? Clip => null;
    public IShadow? Shadow => null;
    public bool IsEnabled { get; private set; } = true;
    public Visibility Visibility { get; private set; } = Visibility.Visible;
    public double Opacity => Shown(Animation.AnimChannel.Opacity, _opacity);
    public Paint? Background { get; private set; }
    public int ZIndex { get; private set; }
    public bool InputTransparent { get; private set; }

    // The channels (spec 905 §3.4.4): MAUI reads the presented value while a tween owns one, the declared value otherwise.
    public double TranslationX => Shown(Animation.AnimChannel.Translation, _translationX);
    public double TranslationY => _presented is { } p && p.Has[(int)Animation.AnimChannel.Translation] ? p.Y : _translationY;
    public double Scale => Shown(Animation.AnimChannel.Scale, _scale);
    public double ScaleX => 1;
    public double ScaleY => 1;
    public double Rotation => Shown(Animation.AnimChannel.Rotation, _rotation);

    // The declared values, which ApplyModifiers compares and writes (never the presentation, §3.4.4).
    private double _opacity = 1;
    private double _translationX;
    private double _translationY;
    private double _scale = 1;
    private double _rotation;

    // The presentation overrides, one per channel (indexed by AnimChannel), each owned by the generation that set it;
    // allocated at the first tween. Translation keeps its Y beside its X.
    private Presented? _presented;

    private sealed class Presented
    {
        public readonly bool[] Has = new bool[4];
        public readonly double[] X = new double[4];
        public readonly long[] Generation = new long[4];
        public double Y;
    }

    private double Shown(Animation.AnimChannel channel, double declared) =>
        _presented is { } p && p.Has[(int)channel] ? p.X[(int)channel] : declared;

    /// <summary>The declared value of a channel (X, Y); translation's Y is the second.</summary>
    internal (double X, double Y) Declared(Animation.AnimChannel channel) => channel switch
    {
        Animation.AnimChannel.Opacity => (_opacity, 0),
        Animation.AnimChannel.Translation => (_translationX, _translationY),
        Animation.AnimChannel.Scale => (_scale, 0),
        _ => (_rotation, 0),
    };

    /// <summary>The generation owning the channel's override, or null when there is none.</summary>
    internal long? PresentedGeneration(Animation.AnimChannel channel) =>
        _presented is { } p && p.Has[(int)channel] ? p.Generation[(int)channel] : null;

    /// <summary>Sets the channel's override for <paramref name="generation"/>, and re-maps when the shown value changes.</summary>
    internal void SetPresented(Animation.AnimChannel channel, double x, double y, long generation, bool remap = true)
    {
        var p = _presented ??= new Presented();
        var i = (int)channel;
        var (declaredX, declaredY) = Declared(channel);
        var changedX = x != (p.Has[i] ? p.X[i] : declaredX);
        var changedY = channel == Animation.AnimChannel.Translation && y != (p.Has[i] ? p.Y : declaredY);
        (p.Has[i], p.X[i], p.Generation[i]) = (true, x, generation);
        if (channel == Animation.AnimChannel.Translation) p.Y = y;
        if (!remap) return;
        if (changedX) Remap(PropertyOf(channel));
        if (changedY) Remap(nameof(IView.TranslationY));
    }

    /// <summary>
    /// Removes the channel's override (P2, P3), when <paramref name="generation"/> is null or still owns it; re-maps only
    /// when the shown value changes. Returns whether it removed one.
    /// </summary>
    internal bool ClearPresented(Animation.AnimChannel channel, long? generation = null, bool remap = true)
    {
        if (_presented is not { } p) return false;
        if (PresentedGeneration(channel) is not { } owner || (generation is { } g && g != owner)) return false;
        var i = (int)channel;
        p.Has[i] = false;
        var (declaredX, declaredY) = Declared(channel);
        if (remap && p.X[i] != declaredX) Remap(PropertyOf(channel));
        if (remap && channel == Animation.AnimChannel.Translation && p.Y != declaredY) Remap(nameof(IView.TranslationY));
        if (!p.Has[0] && !p.Has[1] && !p.Has[2] && !p.Has[3]) _presented = null;
        return true;
    }

    private static string PropertyOf(Animation.AnimChannel channel) => channel switch
    {
        Animation.AnimChannel.Opacity => nameof(IView.Opacity),
        Animation.AnimChannel.Translation => nameof(IView.TranslationX),
        Animation.AnimChannel.Scale => nameof(IView.Scale),
        _ => nameof(IView.Rotation),
    };

    /// <summary>Makes a ghost's view input-transparent for the rest of its exit (spec 905 §3.4.5 E9).</summary>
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

    /// <summary>Whether a layout pass has arranged this view: its default <see cref="Frame"/> of zero can't tell (spec 904 §2.6.1).</summary>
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
        measure |= Set(MinimumWidth, n.MinWidth ?? Dimension.Unset, v => MinimumWidth = v, nameof(IView.MinimumWidth));
        measure |= Set(MinimumHeight, n.MinHeight ?? Dimension.Unset, v => MinimumHeight = v, nameof(IView.MinimumHeight));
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
        // ZIndex is a command in MAUI's mapper, never a property (spec 905 §4.4.3 LM1).
        if (Set(ZIndex, n.ZIndex ?? 0, v => ZIndex = v, null)) Invoke(nameof(IView.ZIndex));
        Set(InputTransparent, n.InputTransparent ?? false, v => InputTransparent = v, nameof(IView.InputTransparent));
        if (!Equals(p.BackgroundColor, n.BackgroundColor))
        {
            Background = n.BackgroundColor is { } color ? new SolidPaint(color) : null;
            Remap(nameof(IView.Background));
        }
        var semanticsChanged = p.SemanticDescription != n.SemanticDescription || p.SemanticHint != n.SemanticHint || p.SemanticHeadingLevel != n.SemanticHeadingLevel;
        var inclusionChanged = p.IsInAccessibleTree != n.IsInAccessibleTree || p.ExcludedWithChildren != n.ExcludedWithChildren;
        if (semanticsChanged || inclusionChanged) Inclusion.Prepare(this, p, n, mounting);
        if (semanticsChanged)
        {
            // Once a view has had semantics, a clear writes an empty Semantics, never null: MAUI keeps a nulled description,
            // hint and heading on the platform (spec 905 §4.4.2 AX1).
            Semantics = n.SemanticDescription is null && n.SemanticHint is null && n.SemanticHeadingLevel is null
                ? Semantics is null ? null : new Semantics()
                : new Semantics
                {
                    Description = n.SemanticDescription,
                    Hint = n.SemanticHint,
                    HeadingLevel = n.SemanticHeadingLevel ?? SemanticHeadingLevel.None,
                };
            t_written?.Invoke(this, nameof(IView.Semantics));
            Remap(nameof(IView.Semantics));
        }
        else if (inclusionChanged)
        {
            Inclusion.Enforce(this);
        }

        var direction = n.FlowDirection ?? FlowDirection.MatchParent;
        var flowChanged = direction != _flowDirection;
        if (flowChanged) SetOwnFlowDirection(direction);

        if (measure) InvalidateMeasure();
        if (flowChanged && !mounting) FlowRepair.AfterDeclaredChange(this);
    }

    [ThreadStatic] private static Action<DirectView, string>? t_written;

    /// <summary>Called for each property write ApplyModifiers issues on a direct view (attempted writes, spec 905 §3.1); for tests.</summary>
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

    private void Invoke(string command)
    {
        t_written?.Invoke(this, command);
        _handler?.Invoke(command);
    }
}
