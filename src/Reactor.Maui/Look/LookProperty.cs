using Microsoft.Maui.Controls.Shapes;
using Microsoft.UI.Reactor.Maui.Handlers;
using MauiActivityIndicator = Microsoft.Maui.Controls.ActivityIndicator;
using MauiBoxView = Microsoft.Maui.Controls.BoxView;
using MauiButton = Microsoft.Maui.Controls.Button;
using MauiCheckBox = Microsoft.Maui.Controls.CheckBox;
using MauiEditor = Microsoft.Maui.Controls.Editor;
using MauiEntry = Microsoft.Maui.Controls.Entry;
using MauiImage = Microsoft.Maui.Controls.Image;
using MauiImageButton = Microsoft.Maui.Controls.ImageButton;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MauiProgressBar = Microsoft.Maui.Controls.ProgressBar;
using MauiRefreshView = Microsoft.Maui.Controls.RefreshView;
using MauiScrollView = Microsoft.Maui.Controls.ScrollView;
using MauiSlider = Microsoft.Maui.Controls.Slider;
using MauiSwitch = Microsoft.Maui.Controls.Switch;
using MauiIndicatorView = Microsoft.Maui.Controls.IndicatorView;
using MauiContentView = Microsoft.Maui.Controls.ContentView;
using MauiFlexLayout = Microsoft.Maui.Controls.FlexLayout;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// A property a theme value or a style can set (spec 071 §2.3, §2.12's inventory). Instances are static and compared by
/// reference: one binding is one property. A descriptor knows how to read, set and clear its value on an element
/// record (<see langword="null"/> is unset), and how to write it to a Controls view.
/// </summary>
public abstract class LookProperty
{
    private protected LookProperty(string name, Type ownerType, Type valueType, BindableProperty? controlsProperty, bool affectsSize, bool isBrush)
    {
        Name = name;
        OwnerType = ownerType;
        ValueType = valueType;
        ControlsProperty = controlsProperty;
        AffectsSize = affectsSize;
        IsBrush = isBrush;
    }

    public string Name { get; }
    public Type OwnerType { get; }
    public Type ValueType { get; }

    /// <summary>The Controls view's property this descriptor writes, or <see langword="null"/> for a custom writer.</summary>
    internal BindableProperty? ControlsProperty { get; }

    /// <summary>Whether a write may change the view's size (a font, a spacing, a padding).</summary>
    internal bool AffectsSize { get; }

    private bool IsBrush { get; }

    /// <summary>The element's declared value, or <see langword="null"/> when unset.</summary>
    internal abstract object? Get(Element element);

    /// <summary>A copy of <paramref name="element"/> with the value set, or cleared for <see langword="null"/>.</summary>
    internal abstract Element Set(Element element, object? value);

    /// <summary>Whether the value lives in the element's <see cref="ViewModifiers"/> (a common view setting).</summary>
    internal virtual bool IsModifier => false;

    /// <summary>
    /// Whether the direct registry's backend checks read the property, so a value of it can make an element need its
    /// Controls view (<see cref="LookProperties.DecidesBackend"/>).
    /// </summary>
    internal bool DecidesBackend => LookProperties.DecidesBackend(this);

    /// <summary>Writes the value into a projection's private copy of an element, in place (spec 071, one copy per host).</summary>
    internal abstract void Assign(Element copy, object? value);

    /// <summary>Writes the value into a projection's private copy of the modifiers, in place.</summary>
    internal virtual void AssignModifier(ViewModifiers copy, object? value) => throw new InvalidOperationException($"{this} isn't a modifier.");

    /// <summary>Whether <paramref name="element"/> declares a value of this property (its presence, §2.3).</summary>
    internal virtual bool IsSet(Element element) => Get(element) is not null;

    internal bool Applies(Element element) => OwnerType.IsInstanceOfType(element);

    internal bool ValueEquals(object? a, object? b) =>
        IsBrush ? BrushComparer.Instance.Equals(a as Brush, b as Brush) : Equals(a, b);

    /// <summary>Writes <paramref name="value"/> to a Controls view, or clears the property for <see langword="null"/>.</summary>
    internal virtual void WriteControls(BindableObject target, object? value)
    {
        if (ControlsProperty is not { } property) return;
        if (IsBrush) Props.WriteBrush(target, property, value as Brush);
        else if (value is null) target.ClearValue(property);
        else target.SetValue(property, value);
    }

    public override string ToString() => $"{OwnerType.Name}.{Name}";
}

/// <summary>A <see cref="LookProperty"/> of <typeparamref name="TOwner"/> whose value is a <typeparamref name="TValue"/>.</summary>
public sealed class LookProperty<TOwner, TValue> : LookProperty where TOwner : Element
{
    private readonly Func<TOwner, object?> _get;
    private readonly Func<TOwner, object?, TOwner> _set;
    private readonly Func<TOwner, bool>? _isSet;
    private readonly Action<BindableObject, object?>? _write;
    private readonly Action<TOwner, object?>? _assign;
    private readonly Action<ViewModifiers, object?>? _assignModifier;

    internal LookProperty(string name, Func<TOwner, object?> get, Func<TOwner, object?, TOwner> set, BindableProperty? controlsProperty,
        bool affectsSize = false, bool isBrush = false, Func<TOwner, bool>? isSet = null, Action<BindableObject, object?>? write = null,
        Action<TOwner, object?>? assign = null, Action<ViewModifiers, object?>? assignModifier = null)
        : base(name, typeof(TOwner), typeof(TValue), controlsProperty, affectsSize, isBrush)
    {
        _get = get;
        _set = set;
        _isSet = isSet;
        _write = write;
        _assign = assign;
        _assignModifier = assignModifier;
        LookProperties.Register(this);
    }

    internal override bool IsModifier => _assignModifier is not null;

    internal override void Assign(Element copy, object? value) =>
        (_assign ?? throw new InvalidOperationException($"{this} has no in-place writer."))((TOwner)copy, value);

    internal override void AssignModifier(ViewModifiers copy, object? value) =>
        (_assignModifier ?? throw new InvalidOperationException($"{this} isn't a modifier."))(copy, value);

    // A property the handler writes other than as one BindableProperty (a border's corner radius, a shape's aspect).
    internal override void WriteControls(BindableObject target, object? value)
    {
        if (_write is { } write) write(target, value);
        else base.WriteControls(target, value);
    }

    internal override object? Get(Element element) => _get((TOwner)element);

    internal override bool IsSet(Element element) => _isSet is { } isSet ? isSet((TOwner)element) : base.IsSet(element);

    internal override Element Set(Element element, object? value) => _set((TOwner)element, value);
}

/// <summary>The look-property descriptors, grouped by owner (spec 071 §2.12).</summary>
public static class LookProperties
{
    private static readonly List<LookProperty> Registered = [];
    private static readonly Dictionary<Type, LookProperty[]> ByType = [];
    private static readonly Lock Gate = new();

    internal static void Register(LookProperty property)
    {
        lock (Gate) Registered.Add(property);
    }

    /// <summary>Every descriptor; touching it initializes every group.</summary>
    internal static IReadOnlyList<LookProperty> All
    {
        get
        {
            EnsureInitialized();
            lock (Gate) return [.. Registered];
        }
    }

    /// <summary>The descriptors that apply to <paramref name="elementType"/>, in registration order.</summary>
    internal static LookProperty[] For(Type elementType)
    {
        EnsureInitialized();
        lock (Gate)
        {
            if (ByType.TryGetValue(elementType, out var cached)) return cached;
            var found = Registered.Where(p => p.OwnerType.IsAssignableFrom(elementType)).ToArray();
            ByType[elementType] = found;
            return found;
        }
    }

    /// <summary>
    /// The look properties the direct registry's backend checks read (<c>ViewModifiers.NeedsControls</c> and the hybrid
    /// handlers' own checks in <c>DirectHandlers</c>): the eligibility envelope works through a host's styled and
    /// themed states only when one of them is assigned (spec 071 §2.11). A census test keeps the list equal to what the
    /// checks read.
    /// </summary>
    internal static bool DecidesBackend(LookProperty property) =>
        ReferenceEquals(property, View.Background) || ReferenceEquals(property, View.Shadow) || ReferenceEquals(property, View.Clip)
        || ReferenceEquals(property, Label.LineBreakMode) || ReferenceEquals(property, Label.MaxLines)
        || ReferenceEquals(property, Label.TextTransform) || ReferenceEquals(property, Label.TextType);

    private static bool s_initialized;

    private static void EnsureInitialized()
    {
        if (s_initialized) return;
        // Touch each group so its static fields register.
        _ = View.BackgroundColor;
        _ = Text.TextColor;
        _ = Label.TextDecorations;
        _ = Button.CornerRadius;
        _ = ImageButton.Aspect;
        _ = Entry.PlaceholderColor;
        _ = Editor.PlaceholderColor;
        _ = Image.Aspect;
        _ = BoxView.Color;
        _ = ActivityIndicator.Color;
        _ = ProgressBar.ProgressColor;
        _ = Border.Stroke;
        _ = CheckBox.Color;
        _ = Switch.OnColor;
        _ = Slider.ThumbColor;
        _ = Layout.Padding;
        _ = VStack.Spacing;
        _ = HStack.Spacing;
        _ = Grid.RowSpacing;
        _ = ScrollView.VerticalScrollBarVisibility;
        _ = RefreshView.RefreshColor;
        _ = FlexLayout.Direction;
        _ = ContentView.Padding;
        _ = IndicatorView.IndicatorColor;
        _ = Shape.Fill;
        _ = Rectangle.RadiusX;
        _ = Polygon.FillRule;
        _ = Polyline.FillRule;
        _ = Page.BackgroundColor;
        _ = NavigationStack.BarBackgroundColor;
        _ = Tabs.BarBackgroundColor;
        _ = Shell.BackgroundColor;
        s_initialized = true;
    }

    // Common view settings live in the element's modifiers; they merge field by field.
    private static LookProperty<ViewElement, TValue> M<TValue>(string name, Func<ViewModifiers, object?> get, Func<ViewModifiers, object?, ViewModifiers> set,
        BindableProperty property, bool affectsSize = false, bool isBrush = false, Action<ViewModifiers, object?>? assign = null) =>
        new(name,
            e => e.Modifiers is { } m ? get(m) : null,
            (e, v) => e with { Modifiers = set(e.Modifiers ?? ViewModifiers.Empty, v) },
            property, affectsSize, isBrush, assignModifier: assign);

    /// <summary>Settings every view takes.</summary>
    public static class View
    {
        public static readonly LookProperty<ViewElement, Color> BackgroundColor = M<Color>(nameof(BackgroundColor), static m => m.BackgroundColor, static (m, v) => m with { BackgroundColor = (Color?)v }, VisualElement.BackgroundColorProperty, assign: static (m, v) => LookAccessors.ViewModifiers_BackgroundColor(m, (Color?)v));
        public static readonly LookProperty<ViewElement, Brush> Background = M<Brush>(nameof(Background), static m => m.Background, static (m, v) => m with { Background = (Brush?)v }, VisualElement.BackgroundProperty, isBrush: true, assign: static (m, v) => LookAccessors.ViewModifiers_Background(m, (Brush?)v));
        public static readonly LookProperty<ViewElement, double> Opacity = M<double>(nameof(Opacity), static m => m.Opacity, static (m, v) => m with { Opacity = (double?)v }, VisualElement.OpacityProperty, assign: static (m, v) => LookAccessors.ViewModifiers_Opacity(m, (double?)v));
        public static readonly LookProperty<ViewElement, bool> IsVisible = M<bool>(nameof(IsVisible), static m => m.IsVisible, static (m, v) => m with { IsVisible = (bool?)v }, VisualElement.IsVisibleProperty, affectsSize: true, assign: static (m, v) => LookAccessors.ViewModifiers_IsVisible(m, (bool?)v));
        public static readonly LookProperty<ViewElement, bool> IsEnabled = M<bool>(nameof(IsEnabled), static m => m.IsEnabled, static (m, v) => m with { IsEnabled = (bool?)v }, VisualElement.IsEnabledProperty, assign: static (m, v) => LookAccessors.ViewModifiers_IsEnabled(m, (bool?)v));
        public static readonly LookProperty<ViewElement, double> Rotation = M<double>(nameof(Rotation), static m => m.Rotation, static (m, v) => m with { Rotation = (double?)v }, VisualElement.RotationProperty, assign: static (m, v) => LookAccessors.ViewModifiers_Rotation(m, (double?)v));
        public static readonly LookProperty<ViewElement, double> Scale = M<double>(nameof(Scale), static m => m.Scale, static (m, v) => m with { Scale = (double?)v }, VisualElement.ScaleProperty, assign: static (m, v) => LookAccessors.ViewModifiers_Scale(m, (double?)v));
        public static readonly LookProperty<ViewElement, double> TranslationX = M<double>(nameof(TranslationX), static m => m.TranslationX, static (m, v) => m with { TranslationX = (double?)v }, VisualElement.TranslationXProperty, assign: static (m, v) => LookAccessors.ViewModifiers_TranslationX(m, (double?)v));
        public static readonly LookProperty<ViewElement, double> TranslationY = M<double>(nameof(TranslationY), static m => m.TranslationY, static (m, v) => m with { TranslationY = (double?)v }, VisualElement.TranslationYProperty, assign: static (m, v) => LookAccessors.ViewModifiers_TranslationY(m, (double?)v));
        public static readonly LookProperty<ViewElement, int> ZIndex = M<int>(nameof(ZIndex), static m => m.ZIndex, static (m, v) => m with { ZIndex = (int?)v }, VisualElement.ZIndexProperty, assign: static (m, v) => LookAccessors.ViewModifiers_ZIndex(m, (int?)v));
        public static readonly LookProperty<ViewElement, Shadow> Shadow = M<Shadow>(nameof(Shadow), static m => m.Shadow, static (m, v) => m with { Shadow = (Shadow?)v }, VisualElement.ShadowProperty, assign: static (m, v) => LookAccessors.ViewModifiers_Shadow(m, (Shadow?)v));
        public static readonly LookProperty<ViewElement, Geometry> Clip = M<Geometry>(nameof(Clip), static m => m.Clip, static (m, v) => m with { Clip = (Geometry?)v }, VisualElement.ClipProperty, assign: static (m, v) => LookAccessors.ViewModifiers_Clip(m, (Geometry?)v));
        public static readonly LookProperty<ViewElement, bool> InputTransparent = M<bool>(nameof(InputTransparent), static m => m.InputTransparent, static (m, v) => m with { InputTransparent = (bool?)v }, VisualElement.InputTransparentProperty, assign: static (m, v) => LookAccessors.ViewModifiers_InputTransparent(m, (bool?)v));
        public static readonly LookProperty<ViewElement, Thickness> Margin = M<Thickness>(nameof(Margin), static m => m.Margin, static (m, v) => m with { Margin = (Thickness?)v }, Microsoft.Maui.Controls.View.MarginProperty, affectsSize: true, assign: static (m, v) => LookAccessors.ViewModifiers_Margin(m, (Thickness?)v));
        public static readonly LookProperty<ViewElement, double> Width = M<double>(nameof(Width), static m => m.Width, static (m, v) => m with { Width = (double?)v }, VisualElement.WidthRequestProperty, affectsSize: true, assign: static (m, v) => LookAccessors.ViewModifiers_Width(m, (double?)v));
        public static readonly LookProperty<ViewElement, double> Height = M<double>(nameof(Height), static m => m.Height, static (m, v) => m with { Height = (double?)v }, VisualElement.HeightRequestProperty, affectsSize: true, assign: static (m, v) => LookAccessors.ViewModifiers_Height(m, (double?)v));
        public static readonly LookProperty<ViewElement, double> MinWidth = M<double>(nameof(MinWidth), static m => m.MinWidth, static (m, v) => m with { MinWidth = (double?)v }, VisualElement.MinimumWidthRequestProperty, affectsSize: true, assign: static (m, v) => LookAccessors.ViewModifiers_MinWidth(m, (double?)v));
        public static readonly LookProperty<ViewElement, double> MinHeight = M<double>(nameof(MinHeight), static m => m.MinHeight, static (m, v) => m with { MinHeight = (double?)v }, VisualElement.MinimumHeightRequestProperty, affectsSize: true, assign: static (m, v) => LookAccessors.ViewModifiers_MinHeight(m, (double?)v));
        public static readonly LookProperty<ViewElement, double> MaxWidth = M<double>(nameof(MaxWidth), static m => m.MaxWidth, static (m, v) => m with { MaxWidth = (double?)v }, VisualElement.MaximumWidthRequestProperty, affectsSize: true, assign: static (m, v) => LookAccessors.ViewModifiers_MaxWidth(m, (double?)v));
        public static readonly LookProperty<ViewElement, double> MaxHeight = M<double>(nameof(MaxHeight), static m => m.MaxHeight, static (m, v) => m with { MaxHeight = (double?)v }, VisualElement.MaximumHeightRequestProperty, affectsSize: true, assign: static (m, v) => LookAccessors.ViewModifiers_MaxHeight(m, (double?)v));
        public static readonly LookProperty<ViewElement, LayoutOptions> HorizontalOptions = M<LayoutOptions>(nameof(HorizontalOptions), static m => m.HorizontalOptions, static (m, v) => m with { HorizontalOptions = (LayoutOptions?)v }, Microsoft.Maui.Controls.View.HorizontalOptionsProperty, affectsSize: true, assign: static (m, v) => LookAccessors.ViewModifiers_HorizontalOptions(m, (LayoutOptions?)v));
        public static readonly LookProperty<ViewElement, LayoutOptions> VerticalOptions = M<LayoutOptions>(nameof(VerticalOptions), static m => m.VerticalOptions, static (m, v) => m with { VerticalOptions = (LayoutOptions?)v }, Microsoft.Maui.Controls.View.VerticalOptionsProperty, affectsSize: true, assign: static (m, v) => LookAccessors.ViewModifiers_VerticalOptions(m, (LayoutOptions?)v));
    }

    /// <summary>The text settings of every text element.</summary>
    public static class Text
    {
        public static readonly LookProperty<TextViewElement, double> FontSize = new(nameof(FontSize), static e => e.FontSize, static (e, v) => e with { FontSize = (double?)v }, MauiLabel.FontSizeProperty, affectsSize: true, assign: static (e, v) => LookAccessors.TextViewElement_FontSize(e, (double?)v));
        public static readonly LookProperty<TextViewElement, FontAttributes> FontAttributes = new(nameof(FontAttributes), static e => e.FontAttributes, static (e, v) => e with { FontAttributes = (FontAttributes?)v }, MauiLabel.FontAttributesProperty, affectsSize: true, assign: static (e, v) => LookAccessors.TextViewElement_FontAttributes(e, (FontAttributes?)v));
        public static readonly LookProperty<TextViewElement, string> FontFamily = new(nameof(FontFamily), static e => e.FontFamily, static (e, v) => e with { FontFamily = (string?)v }, MauiLabel.FontFamilyProperty, affectsSize: true, assign: static (e, v) => LookAccessors.TextViewElement_FontFamily(e, (string?)v));
        public static readonly LookProperty<TextViewElement, Color> TextColor = new(nameof(TextColor), static e => e.TextColor, static (e, v) => e with { TextColor = (Color?)v }, MauiLabel.TextColorProperty, assign: static (e, v) => LookAccessors.TextViewElement_TextColor(e, (Color?)v));
        public static readonly LookProperty<TextViewElement, double> CharacterSpacing = new(nameof(CharacterSpacing), static e => e.CharacterSpacing, static (e, v) => e with { CharacterSpacing = (double?)v }, MauiLabel.CharacterSpacingProperty, affectsSize: true, assign: static (e, v) => LookAccessors.TextViewElement_CharacterSpacing(e, (double?)v));
    }

    public static class Label
    {
        public static readonly LookProperty<LabelElement, TextDecorations> TextDecorations = new(nameof(TextDecorations), static e => e.TextDecorations, static (e, v) => e with { TextDecorations = (TextDecorations?)v }, MauiLabel.TextDecorationsProperty, assign: static (e, v) => LookAccessors.LabelElement_TextDecorations(e, (TextDecorations?)v));
        public static readonly LookProperty<LabelElement, TextAlignment> HorizontalTextAlignment = new(nameof(HorizontalTextAlignment), static e => e.HorizontalTextAlignment, static (e, v) => e with { HorizontalTextAlignment = (TextAlignment?)v }, MauiLabel.HorizontalTextAlignmentProperty, assign: static (e, v) => LookAccessors.LabelElement_HorizontalTextAlignment(e, (TextAlignment?)v));
        public static readonly LookProperty<LabelElement, TextAlignment> VerticalTextAlignment = new(nameof(VerticalTextAlignment), static e => e.VerticalTextAlignment, static (e, v) => e with { VerticalTextAlignment = (TextAlignment?)v }, MauiLabel.VerticalTextAlignmentProperty, assign: static (e, v) => LookAccessors.LabelElement_VerticalTextAlignment(e, (TextAlignment?)v));
        public static readonly LookProperty<LabelElement, LineBreakMode> LineBreakMode = new(nameof(LineBreakMode), static e => e.LineBreakMode, static (e, v) => e with { LineBreakMode = (LineBreakMode?)v }, MauiLabel.LineBreakModeProperty, affectsSize: true, assign: static (e, v) => LookAccessors.LabelElement_LineBreakMode(e, (LineBreakMode?)v));
        public static readonly LookProperty<LabelElement, int> MaxLines = new(nameof(MaxLines), static e => e.MaxLines, static (e, v) => e with { MaxLines = (int?)v }, MauiLabel.MaxLinesProperty, affectsSize: true, assign: static (e, v) => LookAccessors.LabelElement_MaxLines(e, (int?)v));
        public static readonly LookProperty<LabelElement, double> LineHeight = new(nameof(LineHeight), static e => e.LineHeight, static (e, v) => e with { LineHeight = (double?)v }, MauiLabel.LineHeightProperty, affectsSize: true, assign: static (e, v) => LookAccessors.LabelElement_LineHeight(e, (double?)v));
        public static readonly LookProperty<LabelElement, Thickness> Padding = new(nameof(Padding), static e => e.Padding, static (e, v) => e with { Padding = (Thickness?)v }, MauiLabel.PaddingProperty, affectsSize: true, assign: static (e, v) => LookAccessors.LabelElement_Padding(e, (Thickness?)v));
        public static readonly LookProperty<LabelElement, TextTransform> TextTransform = new(nameof(TextTransform), static e => e.TextTransform, static (e, v) => e with { TextTransform = (TextTransform?)v }, MauiLabel.TextTransformProperty, affectsSize: true, assign: static (e, v) => LookAccessors.LabelElement_TextTransform(e, (TextTransform?)v));
        public static readonly LookProperty<LabelElement, TextType> TextType = new(nameof(TextType), static e => e.TextType, static (e, v) => e with { TextType = (TextType?)v }, MauiLabel.TextTypeProperty, affectsSize: true, assign: static (e, v) => LookAccessors.LabelElement_TextType(e, (TextType?)v));
    }

    public static class Button
    {
        public static readonly LookProperty<ButtonElement, int> CornerRadius = new(nameof(CornerRadius), static e => e.CornerRadius, static (e, v) => e with { CornerRadius = (int?)v }, MauiButton.CornerRadiusProperty, assign: static (e, v) => LookAccessors.ButtonElement_CornerRadius(e, (int?)v));
        public static readonly LookProperty<ButtonElement, Color> BorderColor = new(nameof(BorderColor), static e => e.BorderColor, static (e, v) => e with { BorderColor = (Color?)v }, MauiButton.BorderColorProperty, assign: static (e, v) => LookAccessors.ButtonElement_BorderColor(e, (Color?)v));
        public static readonly LookProperty<ButtonElement, double> BorderWidth = new(nameof(BorderWidth), static e => e.BorderWidth, static (e, v) => e with { BorderWidth = (double?)v }, MauiButton.BorderWidthProperty, assign: static (e, v) => LookAccessors.ButtonElement_BorderWidth(e, (double?)v));
        public static readonly LookProperty<ButtonElement, Thickness> Padding = new(nameof(Padding), static e => e.Padding, static (e, v) => e with { Padding = (Thickness?)v }, MauiButton.PaddingProperty, affectsSize: true, assign: static (e, v) => LookAccessors.ButtonElement_Padding(e, (Thickness?)v));
    }

    public static class ImageButton
    {
        public static readonly LookProperty<ImageButtonElement, Aspect> Aspect = new(nameof(Aspect), static e => e.Aspect, static (e, v) => e with { Aspect = (Aspect?)v }, MauiImageButton.AspectProperty, assign: static (e, v) => LookAccessors.ImageButtonElement_Aspect(e, (Aspect?)v));
        public static readonly LookProperty<ImageButtonElement, int> CornerRadius = new(nameof(CornerRadius), static e => e.CornerRadius, static (e, v) => e with { CornerRadius = (int?)v }, MauiImageButton.CornerRadiusProperty, assign: static (e, v) => LookAccessors.ImageButtonElement_CornerRadius(e, (int?)v));
        public static readonly LookProperty<ImageButtonElement, Thickness> Padding = new(nameof(Padding), static e => e.Padding, static (e, v) => e with { Padding = (Thickness?)v }, MauiImageButton.PaddingProperty, affectsSize: true, assign: static (e, v) => LookAccessors.ImageButtonElement_Padding(e, (Thickness?)v));
    }

    public static class Entry
    {
        public static readonly LookProperty<EntryElement, Color> PlaceholderColor = new(nameof(PlaceholderColor), static e => e.PlaceholderColor, static (e, v) => e with { PlaceholderColor = (Color?)v }, MauiEntry.PlaceholderColorProperty, assign: static (e, v) => LookAccessors.EntryElement_PlaceholderColor(e, (Color?)v));
        public static readonly LookProperty<EntryElement, TextAlignment> HorizontalTextAlignment = new(nameof(HorizontalTextAlignment), static e => e.HorizontalTextAlignment, static (e, v) => e with { HorizontalTextAlignment = (TextAlignment?)v }, MauiEntry.HorizontalTextAlignmentProperty, assign: static (e, v) => LookAccessors.EntryElement_HorizontalTextAlignment(e, (TextAlignment?)v));
        public static readonly LookProperty<EntryElement, ClearButtonVisibility> ClearButtonVisibility = new(nameof(ClearButtonVisibility), static e => e.ClearButtonVisibility, static (e, v) => e with { ClearButtonVisibility = (ClearButtonVisibility?)v }, MauiEntry.ClearButtonVisibilityProperty, assign: static (e, v) => LookAccessors.EntryElement_ClearButtonVisibility(e, (ClearButtonVisibility?)v));
    }

    public static class Editor
    {
        public static readonly LookProperty<EditorElement, Color> PlaceholderColor = new(nameof(PlaceholderColor), static e => e.PlaceholderColor, static (e, v) => e with { PlaceholderColor = (Color?)v }, MauiEditor.PlaceholderColorProperty, assign: static (e, v) => LookAccessors.EditorElement_PlaceholderColor(e, (Color?)v));
    }

    public static class Image
    {
        public static readonly LookProperty<ImageElement, Aspect> Aspect = new(nameof(Aspect), static e => e.Aspect, static (e, v) => e with { Aspect = (Aspect?)v }, MauiImage.AspectProperty, assign: static (e, v) => LookAccessors.ImageElement_Aspect(e, (Aspect?)v));
    }

    public static class BoxView
    {
        public static readonly LookProperty<BoxViewElement, Color> Color = new(nameof(Color), static e => e.Color, static (e, v) => e with { Color = (Color?)v }, MauiBoxView.ColorProperty, assign: static (e, v) => LookAccessors.BoxViewElement_Color(e, (Color?)v));
        public static readonly LookProperty<BoxViewElement, CornerRadius> CornerRadius = new(nameof(CornerRadius), static e => e.CornerRadius, static (e, v) => e with { CornerRadius = (CornerRadius?)v }, MauiBoxView.CornerRadiusProperty, assign: static (e, v) => LookAccessors.BoxViewElement_CornerRadius(e, (CornerRadius?)v));
    }

    public static class ActivityIndicator
    {
        public static readonly LookProperty<ActivityIndicatorElement, Color> Color = new(nameof(Color), static e => e.Color, static (e, v) => e with { Color = (Color?)v }, MauiActivityIndicator.ColorProperty, assign: static (e, v) => LookAccessors.ActivityIndicatorElement_Color(e, (Color?)v));
    }

    public static class ProgressBar
    {
        public static readonly LookProperty<ProgressBarElement, Color> ProgressColor = new(nameof(ProgressColor), static e => e.ProgressColor, static (e, v) => e with { ProgressColor = (Color?)v }, MauiProgressBar.ProgressColorProperty, assign: static (e, v) => LookAccessors.ProgressBarElement_ProgressColor(e, (Color?)v));
    }

    public static class Border
    {
        public static readonly LookProperty<BorderElement, Brush> Stroke = new(nameof(Stroke), static e => e.Stroke, static (e, v) => e with { Stroke = (Brush?)v }, Microsoft.Maui.Controls.Border.StrokeProperty, isBrush: true, assign: static (e, v) => LookAccessors.BorderElement_Stroke(e, (Brush?)v));
        public static readonly LookProperty<BorderElement, double> StrokeThickness = new(nameof(StrokeThickness), static e => e.StrokeThickness, static (e, v) => e with { StrokeThickness = (double?)v }, Microsoft.Maui.Controls.Border.StrokeThicknessProperty, affectsSize: true, assign: static (e, v) => LookAccessors.BorderElement_StrokeThickness(e, (double?)v));
        public static readonly LookProperty<BorderElement, Thickness> Padding = new(nameof(Padding), static e => e.Padding, static (e, v) => e with { Padding = (Thickness?)v }, Microsoft.Maui.Controls.Border.PaddingProperty, affectsSize: true, assign: static (e, v) => LookAccessors.BorderElement_Padding(e, (Thickness?)v));

        // The handler writes a RoundRectangle stroke shape (ControlHandlers' BorderHandler).
        public static readonly LookProperty<BorderElement, CornerRadius> CornerRadius = new(nameof(CornerRadius), static e => e.CornerRadius, static (e, v) => e with { CornerRadius = (CornerRadius?)v },
            Microsoft.Maui.Controls.Border.StrokeShapeProperty, affectsSize: true,
            write: static (target, v) =>
            {
                if (v is CornerRadius radius) target.SetValue(Microsoft.Maui.Controls.Border.StrokeShapeProperty, new RoundRectangle { CornerRadius = radius });
                else target.ClearValue(Microsoft.Maui.Controls.Border.StrokeShapeProperty);
            }, assign: static (e, v) => LookAccessors.BorderElement_CornerRadius(e, (CornerRadius?)v));
    }

    public static class CheckBox
    {
        public static readonly LookProperty<CheckBoxElement, Color> Color = new(nameof(Color), static e => e.Color, static (e, v) => e with { Color = (Color?)v }, MauiCheckBox.ColorProperty, assign: static (e, v) => LookAccessors.CheckBoxElement_Color(e, (Color?)v));
    }

    public static class Switch
    {
        public static readonly LookProperty<SwitchElement, Color> OnColor = new(nameof(OnColor), static e => e.OnColor, static (e, v) => e with { OnColor = (Color?)v }, MauiSwitch.OnColorProperty, assign: static (e, v) => LookAccessors.SwitchElement_OnColor(e, (Color?)v));
        public static readonly LookProperty<SwitchElement, Color> ThumbColor = new(nameof(ThumbColor), static e => e.ThumbColor, static (e, v) => e with { ThumbColor = (Color?)v }, MauiSwitch.ThumbColorProperty, assign: static (e, v) => LookAccessors.SwitchElement_ThumbColor(e, (Color?)v));
    }

    public static class Slider
    {
        public static readonly LookProperty<SliderElement, Color> MinimumTrackColor = new(nameof(MinimumTrackColor), static e => e.MinimumTrackColor, static (e, v) => e with { MinimumTrackColor = (Color?)v }, MauiSlider.MinimumTrackColorProperty, assign: static (e, v) => LookAccessors.SliderElement_MinimumTrackColor(e, (Color?)v));
        public static readonly LookProperty<SliderElement, Color> MaximumTrackColor = new(nameof(MaximumTrackColor), static e => e.MaximumTrackColor, static (e, v) => e with { MaximumTrackColor = (Color?)v }, MauiSlider.MaximumTrackColorProperty, assign: static (e, v) => LookAccessors.SliderElement_MaximumTrackColor(e, (Color?)v));
        public static readonly LookProperty<SliderElement, Color> ThumbColor = new(nameof(ThumbColor), static e => e.ThumbColor, static (e, v) => e with { ThumbColor = (Color?)v }, MauiSlider.ThumbColorProperty, assign: static (e, v) => LookAccessors.SliderElement_ThumbColor(e, (Color?)v));
    }

    public static class Layout
    {
        public static readonly LookProperty<LayoutElement, Thickness> Padding = new(nameof(Padding), static e => e.Padding, static (e, v) => e with { Padding = (Thickness?)v }, Microsoft.Maui.Controls.Layout.PaddingProperty, affectsSize: true, assign: static (e, v) => LookAccessors.LayoutElement_Padding(e, (Thickness?)v));
    }

    // The spacings' presence is a bit beside the public double (§2.4): unset reads null, and clearing resets the bit.
    public static class VStack
    {
        public static readonly LookProperty<VStackElement, double> Spacing = new(nameof(Spacing),
            static e => e.HasSpacing ? e.Spacing : null,
            static (e, v) => v is null ? e.ClearSpacing() : e with { Spacing = (double)v },
            StackBase.SpacingProperty, affectsSize: true, isSet: static e => e.HasSpacing,
            assign: static (e, v) =>
            {
                if (v is double value) LookAccessors.VStackElement_Spacing(e, value);
                else { LookAccessors.VStackElement_SpacingField(e) = 0; LookAccessors.VStackElement_HasSpacing(e) = false; }
            });
    }

    public static class HStack
    {
        public static readonly LookProperty<HStackElement, double> Spacing = new(nameof(Spacing),
            static e => e.HasSpacing ? e.Spacing : null,
            static (e, v) => v is null ? e.ClearSpacing() : e with { Spacing = (double)v },
            StackBase.SpacingProperty, affectsSize: true, isSet: static e => e.HasSpacing,
            assign: static (e, v) =>
            {
                if (v is double value) LookAccessors.HStackElement_Spacing(e, value);
                else { LookAccessors.HStackElement_SpacingField(e) = 0; LookAccessors.HStackElement_HasSpacing(e) = false; }
            });
    }

    public static class Grid
    {
        public static readonly LookProperty<GridElement, double> RowSpacing = new(nameof(RowSpacing),
            static e => e.HasRowSpacing ? e.RowSpacing : null,
            static (e, v) => v is null ? e.ClearRowSpacing() : e with { RowSpacing = (double)v },
            Microsoft.Maui.Controls.Grid.RowSpacingProperty, affectsSize: true, isSet: static e => e.HasRowSpacing,
            assign: static (e, v) =>
            {
                if (v is double value) LookAccessors.GridElement_RowSpacing(e, value);
                else { LookAccessors.GridElement_RowSpacingField(e) = 0; LookAccessors.GridElement_HasRowSpacing(e) = false; }
            });

        public static readonly LookProperty<GridElement, double> ColumnSpacing = new(nameof(ColumnSpacing),
            static e => e.HasColumnSpacing ? e.ColumnSpacing : null,
            static (e, v) => v is null ? e.ClearColumnSpacing() : e with { ColumnSpacing = (double)v },
            Microsoft.Maui.Controls.Grid.ColumnSpacingProperty, affectsSize: true, isSet: static e => e.HasColumnSpacing,
            assign: static (e, v) =>
            {
                if (v is double value) LookAccessors.GridElement_ColumnSpacing(e, value);
                else { LookAccessors.GridElement_ColumnSpacingField(e) = 0; LookAccessors.GridElement_HasColumnSpacing(e) = false; }
            });
    }

    public static class FlexLayout
    {
        public static readonly LookProperty<FlexLayoutElement, Microsoft.Maui.Layouts.FlexDirection> Direction = new(nameof(Direction), static e => e.Direction, static (e, v) => e with { Direction = (Microsoft.Maui.Layouts.FlexDirection?)v }, MauiFlexLayout.DirectionProperty, affectsSize: true, assign: static (e, v) => LookAccessors.FlexLayoutElement_Direction(e, (Microsoft.Maui.Layouts.FlexDirection?)v));
        public static readonly LookProperty<FlexLayoutElement, Microsoft.Maui.Layouts.FlexWrap> Wrap = new(nameof(Wrap), static e => e.Wrap, static (e, v) => e with { Wrap = (Microsoft.Maui.Layouts.FlexWrap?)v }, MauiFlexLayout.WrapProperty, affectsSize: true, assign: static (e, v) => LookAccessors.FlexLayoutElement_Wrap(e, (Microsoft.Maui.Layouts.FlexWrap?)v));
        public static readonly LookProperty<FlexLayoutElement, Microsoft.Maui.Layouts.FlexJustify> JustifyContent = new(nameof(JustifyContent), static e => e.JustifyContent, static (e, v) => e with { JustifyContent = (Microsoft.Maui.Layouts.FlexJustify?)v }, MauiFlexLayout.JustifyContentProperty, affectsSize: true, assign: static (e, v) => LookAccessors.FlexLayoutElement_JustifyContent(e, (Microsoft.Maui.Layouts.FlexJustify?)v));
        public static readonly LookProperty<FlexLayoutElement, Microsoft.Maui.Layouts.FlexAlignItems> AlignItems = new(nameof(AlignItems), static e => e.AlignItems, static (e, v) => e with { AlignItems = (Microsoft.Maui.Layouts.FlexAlignItems?)v }, MauiFlexLayout.AlignItemsProperty, affectsSize: true, assign: static (e, v) => LookAccessors.FlexLayoutElement_AlignItems(e, (Microsoft.Maui.Layouts.FlexAlignItems?)v));
        public static readonly LookProperty<FlexLayoutElement, Microsoft.Maui.Layouts.FlexAlignContent> AlignContent = new(nameof(AlignContent), static e => e.AlignContent, static (e, v) => e with { AlignContent = (Microsoft.Maui.Layouts.FlexAlignContent?)v }, MauiFlexLayout.AlignContentProperty, affectsSize: true, assign: static (e, v) => LookAccessors.FlexLayoutElement_AlignContent(e, (Microsoft.Maui.Layouts.FlexAlignContent?)v));
    }

    public static class ContentView
    {
        public static readonly LookProperty<ContentViewElement, Thickness> Padding = new(nameof(Padding), static e => e.Padding, static (e, v) => e with { Padding = (Thickness?)v }, MauiContentView.PaddingProperty, affectsSize: true, assign: static (e, v) => LookAccessors.ContentViewElement_Padding(e, (Thickness?)v));
    }

    public static class IndicatorView
    {
        public static readonly LookProperty<IndicatorViewElement, Color> IndicatorColor = new(nameof(IndicatorColor), static e => e.IndicatorColor, static (e, v) => e with { IndicatorColor = (Color?)v }, MauiIndicatorView.IndicatorColorProperty, assign: static (e, v) => LookAccessors.IndicatorViewElement_IndicatorColor(e, (Color?)v));
        public static readonly LookProperty<IndicatorViewElement, Color> SelectedIndicatorColor = new(nameof(SelectedIndicatorColor), static e => e.SelectedIndicatorColor, static (e, v) => e with { SelectedIndicatorColor = (Color?)v }, MauiIndicatorView.SelectedIndicatorColorProperty, assign: static (e, v) => LookAccessors.IndicatorViewElement_SelectedIndicatorColor(e, (Color?)v));
        public static readonly LookProperty<IndicatorViewElement, double> IndicatorSize = new(nameof(IndicatorSize), static e => e.IndicatorSize, static (e, v) => e with { IndicatorSize = (double?)v }, MauiIndicatorView.IndicatorSizeProperty, affectsSize: true, assign: static (e, v) => LookAccessors.IndicatorViewElement_IndicatorSize(e, (double?)v));
        public static readonly LookProperty<IndicatorViewElement, IndicatorShape> IndicatorsShape = new(nameof(IndicatorsShape), static e => e.IndicatorsShape, static (e, v) => e with { IndicatorsShape = (IndicatorShape?)v }, MauiIndicatorView.IndicatorsShapeProperty, assign: static (e, v) => LookAccessors.IndicatorViewElement_IndicatorsShape(e, (IndicatorShape?)v));
    }

    /// <summary>The settings every shape takes.</summary>
    public static class Shape
    {
        public static readonly LookProperty<ShapeElement, Brush> Fill = new(nameof(Fill), static e => e.Fill, static (e, v) => e with { Fill = (Brush?)v }, Microsoft.Maui.Controls.Shapes.Shape.FillProperty, isBrush: true, assign: static (e, v) => LookAccessors.ShapeElement_Fill(e, (Brush?)v));
        public static readonly LookProperty<ShapeElement, Brush> Stroke = new(nameof(Stroke), static e => e.Stroke, static (e, v) => e with { Stroke = (Brush?)v }, Microsoft.Maui.Controls.Shapes.Shape.StrokeProperty, isBrush: true, assign: static (e, v) => LookAccessors.ShapeElement_Stroke(e, (Brush?)v));
        public static readonly LookProperty<ShapeElement, double> StrokeThickness = new(nameof(StrokeThickness), static e => e.StrokeThickness, static (e, v) => e with { StrokeThickness = (double?)v }, Microsoft.Maui.Controls.Shapes.Shape.StrokeThicknessProperty, assign: static (e, v) => LookAccessors.ShapeElement_StrokeThickness(e, (double?)v));
        public static readonly LookProperty<ShapeElement, IReadOnlyList<double>> StrokeDashArray = new(nameof(StrokeDashArray), static e => e.StrokeDashArray, static (e, v) => e with { StrokeDashArray = (IReadOnlyList<double>?)v },
            Microsoft.Maui.Controls.Shapes.Shape.StrokeDashArrayProperty,
            write: static (target, v) =>
            {
                if (v is IReadOnlyList<double> list) target.SetValue(Microsoft.Maui.Controls.Shapes.Shape.StrokeDashArrayProperty, new DoubleCollection([.. list]));
                else target.ClearValue(Microsoft.Maui.Controls.Shapes.Shape.StrokeDashArrayProperty);
            }, assign: static (e, v) => LookAccessors.ShapeElement_StrokeDashArray(e, (IReadOnlyList<double>?)v));
        public static readonly LookProperty<ShapeElement, double> StrokeDashOffset = new(nameof(StrokeDashOffset), static e => e.StrokeDashOffset, static (e, v) => e with { StrokeDashOffset = (double?)v }, Microsoft.Maui.Controls.Shapes.Shape.StrokeDashOffsetProperty, assign: static (e, v) => LookAccessors.ShapeElement_StrokeDashOffset(e, (double?)v));
        public static readonly LookProperty<ShapeElement, PenLineCap> StrokeLineCap = new(nameof(StrokeLineCap), static e => e.StrokeLineCap, static (e, v) => e with { StrokeLineCap = (PenLineCap?)v }, Microsoft.Maui.Controls.Shapes.Shape.StrokeLineCapProperty, assign: static (e, v) => LookAccessors.ShapeElement_StrokeLineCap(e, (PenLineCap?)v));
        public static readonly LookProperty<ShapeElement, PenLineJoin> StrokeLineJoin = new(nameof(StrokeLineJoin), static e => e.StrokeLineJoin, static (e, v) => e with { StrokeLineJoin = (PenLineJoin?)v }, Microsoft.Maui.Controls.Shapes.Shape.StrokeLineJoinProperty, assign: static (e, v) => LookAccessors.ShapeElement_StrokeLineJoin(e, (PenLineJoin?)v));
        public static readonly LookProperty<ShapeElement, double> StrokeMiterLimit = new(nameof(StrokeMiterLimit), static e => e.StrokeMiterLimit, static (e, v) => e with { StrokeMiterLimit = (double?)v }, Microsoft.Maui.Controls.Shapes.Shape.StrokeMiterLimitProperty, assign: static (e, v) => LookAccessors.ShapeElement_StrokeMiterLimit(e, (double?)v));

        // Rectangles, ellipses and rounded rectangles are constructed with Stretch.Fill; the handler writes it back for unset.
        public static readonly LookProperty<ShapeElement, Stretch> Aspect = new(nameof(Aspect), static e => e.Aspect, static (e, v) => e with { Aspect = (Stretch?)v },
            Microsoft.Maui.Controls.Shapes.Shape.AspectProperty, affectsSize: true,
            write: static (target, v) =>
            {
                if (v is Stretch stretch) target.SetValue(Microsoft.Maui.Controls.Shapes.Shape.AspectProperty, stretch);
                else if (target is Microsoft.Maui.Controls.Shapes.Rectangle or Ellipse or RoundRectangle) target.SetValue(Microsoft.Maui.Controls.Shapes.Shape.AspectProperty, Stretch.Fill);
                else target.ClearValue(Microsoft.Maui.Controls.Shapes.Shape.AspectProperty);
            }, assign: static (e, v) => LookAccessors.ShapeElement_Aspect(e, (Stretch?)v));
    }

    public static class Rectangle
    {
        public static readonly LookProperty<RectangleElement, double> RadiusX = new(nameof(RadiusX), static e => e.RadiusX, static (e, v) => e with { RadiusX = (double?)v }, Microsoft.Maui.Controls.Shapes.Rectangle.RadiusXProperty, assign: static (e, v) => LookAccessors.RectangleElement_RadiusX(e, (double?)v));
        public static readonly LookProperty<RectangleElement, double> RadiusY = new(nameof(RadiusY), static e => e.RadiusY, static (e, v) => e with { RadiusY = (double?)v }, Microsoft.Maui.Controls.Shapes.Rectangle.RadiusYProperty, assign: static (e, v) => LookAccessors.RectangleElement_RadiusY(e, (double?)v));
    }

    public static class Polygon
    {
        public static readonly LookProperty<PolygonElement, FillRule> FillRule = new(nameof(FillRule), static e => e.FillRule, static (e, v) => e with { FillRule = (FillRule?)v }, Microsoft.Maui.Controls.Shapes.Polygon.FillRuleProperty, assign: static (e, v) => LookAccessors.PolygonElement_FillRule(e, (FillRule?)v));
    }

    public static class Polyline
    {
        public static readonly LookProperty<PolylineElement, FillRule> FillRule = new(nameof(FillRule), static e => e.FillRule, static (e, v) => e with { FillRule = (FillRule?)v }, Microsoft.Maui.Controls.Shapes.Polyline.FillRuleProperty, assign: static (e, v) => LookAccessors.PolylineElement_FillRule(e, (FillRule?)v));
    }

    // Pages and Shell aren't ViewElements, so they can't be styled; their look properties take theme values.
    public static class Page
    {
        public static readonly LookProperty<PageElement, Color> BackgroundColor = new(nameof(BackgroundColor), static e => e.BackgroundColor, static (e, v) => e with { BackgroundColor = (Color?)v }, VisualElement.BackgroundColorProperty, assign: static (e, v) => LookAccessors.PageElement_BackgroundColor(e, (Color?)v));
        public static readonly LookProperty<PageElement, Thickness> Padding = new(nameof(Padding), static e => e.Padding, static (e, v) => e with { Padding = (Thickness?)v }, Microsoft.Maui.Controls.Page.PaddingProperty, affectsSize: true, assign: static (e, v) => LookAccessors.PageElement_Padding(e, (Thickness?)v));
    }

    public static class NavigationStack
    {
        public static readonly LookProperty<NavigationStackElement, Color> BarBackgroundColor = new(nameof(BarBackgroundColor), static e => e.BarBackgroundColor, static (e, v) => e with { BarBackgroundColor = (Color?)v }, NavigationPage.BarBackgroundColorProperty, assign: static (e, v) => LookAccessors.NavigationStackElement_BarBackgroundColor(e, (Color?)v));
        public static readonly LookProperty<NavigationStackElement, Color> BarTextColor = new(nameof(BarTextColor), static e => e.BarTextColor, static (e, v) => e with { BarTextColor = (Color?)v }, NavigationPage.BarTextColorProperty, assign: static (e, v) => LookAccessors.NavigationStackElement_BarTextColor(e, (Color?)v));
    }

    public static class Tabs
    {
        public static readonly LookProperty<TabsElement, Color> BarBackgroundColor = new(nameof(BarBackgroundColor), static e => e.BarBackgroundColor, static (e, v) => e with { BarBackgroundColor = (Color?)v }, TabbedPage.BarBackgroundColorProperty, assign: static (e, v) => LookAccessors.TabsElement_BarBackgroundColor(e, (Color?)v));
        public static readonly LookProperty<TabsElement, Color> SelectedTabColor = new(nameof(SelectedTabColor), static e => e.SelectedTabColor, static (e, v) => e with { SelectedTabColor = (Color?)v }, TabbedPage.SelectedTabColorProperty, assign: static (e, v) => LookAccessors.TabsElement_SelectedTabColor(e, (Color?)v));
        public static readonly LookProperty<TabsElement, Color> UnselectedTabColor = new(nameof(UnselectedTabColor), static e => e.UnselectedTabColor, static (e, v) => e with { UnselectedTabColor = (Color?)v }, TabbedPage.UnselectedTabColorProperty, assign: static (e, v) => LookAccessors.TabsElement_UnselectedTabColor(e, (Color?)v));
    }

    public static class Shell
    {
        private static LookProperty<ShellElement, Color> C(string name, Func<ShellElement, Color?> get, Func<ShellElement, Color?, ShellElement> set, BindableProperty property,
            Action<ShellElement, object?> assign) =>
            new(name, e => get(e), (e, v) => set(e, (Color?)v), property, assign: assign);

        public static readonly LookProperty<ShellElement, Color> BackgroundColor = C(nameof(BackgroundColor), static e => e.BackgroundColor, static (e, v) => e with { BackgroundColor = v }, Microsoft.Maui.Controls.Shell.BackgroundColorProperty, static (e, v) => LookAccessors.ShellElement_BackgroundColor(e, (Color?)v));
        public static readonly LookProperty<ShellElement, Color> ForegroundColor = C(nameof(ForegroundColor), static e => e.ForegroundColor, static (e, v) => e with { ForegroundColor = v }, Microsoft.Maui.Controls.Shell.ForegroundColorProperty, static (e, v) => LookAccessors.ShellElement_ForegroundColor(e, (Color?)v));
        public static readonly LookProperty<ShellElement, Color> TitleColor = C(nameof(TitleColor), static e => e.TitleColor, static (e, v) => e with { TitleColor = v }, Microsoft.Maui.Controls.Shell.TitleColorProperty, static (e, v) => LookAccessors.ShellElement_TitleColor(e, (Color?)v));
        public static readonly LookProperty<ShellElement, Color> DisabledColor = C(nameof(DisabledColor), static e => e.DisabledColor, static (e, v) => e with { DisabledColor = v }, Microsoft.Maui.Controls.Shell.DisabledColorProperty, static (e, v) => LookAccessors.ShellElement_DisabledColor(e, (Color?)v));
        public static readonly LookProperty<ShellElement, Color> UnselectedColor = C(nameof(UnselectedColor), static e => e.UnselectedColor, static (e, v) => e with { UnselectedColor = v }, Microsoft.Maui.Controls.Shell.UnselectedColorProperty, static (e, v) => LookAccessors.ShellElement_UnselectedColor(e, (Color?)v));
        public static readonly LookProperty<ShellElement, Color> FlyoutBackgroundColor = C(nameof(FlyoutBackgroundColor), static e => e.FlyoutBackgroundColor, static (e, v) => e with { FlyoutBackgroundColor = v }, Microsoft.Maui.Controls.Shell.FlyoutBackgroundColorProperty, static (e, v) => LookAccessors.ShellElement_FlyoutBackgroundColor(e, (Color?)v));
        public static readonly LookProperty<ShellElement, Color> TabBarBackgroundColor = C(nameof(TabBarBackgroundColor), static e => e.TabBarBackgroundColor, static (e, v) => e with { TabBarBackgroundColor = v }, Microsoft.Maui.Controls.Shell.TabBarBackgroundColorProperty, static (e, v) => LookAccessors.ShellElement_TabBarBackgroundColor(e, (Color?)v));
        public static readonly LookProperty<ShellElement, Color> TabBarForegroundColor = C(nameof(TabBarForegroundColor), static e => e.TabBarForegroundColor, static (e, v) => e with { TabBarForegroundColor = v }, Microsoft.Maui.Controls.Shell.TabBarForegroundColorProperty, static (e, v) => LookAccessors.ShellElement_TabBarForegroundColor(e, (Color?)v));
        public static readonly LookProperty<ShellElement, Color> TabBarTitleColor = C(nameof(TabBarTitleColor), static e => e.TabBarTitleColor, static (e, v) => e with { TabBarTitleColor = v }, Microsoft.Maui.Controls.Shell.TabBarTitleColorProperty, static (e, v) => LookAccessors.ShellElement_TabBarTitleColor(e, (Color?)v));
        public static readonly LookProperty<ShellElement, Color> TabBarUnselectedColor = C(nameof(TabBarUnselectedColor), static e => e.TabBarUnselectedColor, static (e, v) => e with { TabBarUnselectedColor = v }, Microsoft.Maui.Controls.Shell.TabBarUnselectedColorProperty, static (e, v) => LookAccessors.ShellElement_TabBarUnselectedColor(e, (Color?)v));
        public static readonly LookProperty<ShellElement, Color> TabBarDisabledColor = C(nameof(TabBarDisabledColor), static e => e.TabBarDisabledColor, static (e, v) => e with { TabBarDisabledColor = v }, Microsoft.Maui.Controls.Shell.TabBarDisabledColorProperty, static (e, v) => LookAccessors.ShellElement_TabBarDisabledColor(e, (Color?)v));
    }

    public static class ScrollView
    {
        public static readonly LookProperty<ScrollViewElement, ScrollBarVisibility> VerticalScrollBarVisibility = new(nameof(VerticalScrollBarVisibility), static e => e.VerticalScrollBarVisibility, static (e, v) => e with { VerticalScrollBarVisibility = (ScrollBarVisibility?)v }, MauiScrollView.VerticalScrollBarVisibilityProperty, assign: static (e, v) => LookAccessors.ScrollViewElement_VerticalScrollBarVisibility(e, (ScrollBarVisibility?)v));
        public static readonly LookProperty<ScrollViewElement, ScrollBarVisibility> HorizontalScrollBarVisibility = new(nameof(HorizontalScrollBarVisibility), static e => e.HorizontalScrollBarVisibility, static (e, v) => e with { HorizontalScrollBarVisibility = (ScrollBarVisibility?)v }, MauiScrollView.HorizontalScrollBarVisibilityProperty, assign: static (e, v) => LookAccessors.ScrollViewElement_HorizontalScrollBarVisibility(e, (ScrollBarVisibility?)v));
    }

    public static class RefreshView
    {
        public static readonly LookProperty<RefreshViewElement, Color> RefreshColor = new(nameof(RefreshColor), static e => e.RefreshColor, static (e, v) => e with { RefreshColor = (Color?)v }, MauiRefreshView.RefreshColorProperty, assign: static (e, v) => LookAccessors.RefreshViewElement_RefreshColor(e, (Color?)v));
    }
}
