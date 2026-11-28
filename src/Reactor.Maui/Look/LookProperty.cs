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

    internal LookProperty(string name, Func<TOwner, object?> get, Func<TOwner, object?, TOwner> set, BindableProperty? controlsProperty,
        bool affectsSize = false, bool isBrush = false, Func<TOwner, bool>? isSet = null)
        : base(name, typeof(TOwner), typeof(TValue), controlsProperty, affectsSize, isBrush)
    {
        _get = get;
        _set = set;
        _isSet = isSet;
        LookProperties.Register(this);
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
        s_initialized = true;
    }

    // Common view settings live in the element's modifiers; they merge field by field.
    private static LookProperty<ViewElement, TValue> M<TValue>(string name, Func<ViewModifiers, object?> get, Func<ViewModifiers, object?, ViewModifiers> set,
        BindableProperty property, bool affectsSize = false, bool isBrush = false) =>
        new(name,
            e => e.Modifiers is { } m ? get(m) : null,
            (e, v) => e with { Modifiers = set(e.Modifiers ?? ViewModifiers.Empty, v) },
            property, affectsSize, isBrush);

    /// <summary>Settings every view takes.</summary>
    public static class View
    {
        public static readonly LookProperty<ViewElement, Color> BackgroundColor = M<Color>(nameof(BackgroundColor), static m => m.BackgroundColor, static (m, v) => m with { BackgroundColor = (Color?)v }, VisualElement.BackgroundColorProperty);
        public static readonly LookProperty<ViewElement, Brush> Background = M<Brush>(nameof(Background), static m => m.Background, static (m, v) => m with { Background = (Brush?)v }, VisualElement.BackgroundProperty, isBrush: true);
        public static readonly LookProperty<ViewElement, double> Opacity = M<double>(nameof(Opacity), static m => m.Opacity, static (m, v) => m with { Opacity = (double?)v }, VisualElement.OpacityProperty);
        public static readonly LookProperty<ViewElement, bool> IsVisible = M<bool>(nameof(IsVisible), static m => m.IsVisible, static (m, v) => m with { IsVisible = (bool?)v }, VisualElement.IsVisibleProperty, affectsSize: true);
        public static readonly LookProperty<ViewElement, bool> IsEnabled = M<bool>(nameof(IsEnabled), static m => m.IsEnabled, static (m, v) => m with { IsEnabled = (bool?)v }, VisualElement.IsEnabledProperty);
        public static readonly LookProperty<ViewElement, double> Rotation = M<double>(nameof(Rotation), static m => m.Rotation, static (m, v) => m with { Rotation = (double?)v }, VisualElement.RotationProperty);
        public static readonly LookProperty<ViewElement, double> Scale = M<double>(nameof(Scale), static m => m.Scale, static (m, v) => m with { Scale = (double?)v }, VisualElement.ScaleProperty);
        public static readonly LookProperty<ViewElement, double> TranslationX = M<double>(nameof(TranslationX), static m => m.TranslationX, static (m, v) => m with { TranslationX = (double?)v }, VisualElement.TranslationXProperty);
        public static readonly LookProperty<ViewElement, double> TranslationY = M<double>(nameof(TranslationY), static m => m.TranslationY, static (m, v) => m with { TranslationY = (double?)v }, VisualElement.TranslationYProperty);
        public static readonly LookProperty<ViewElement, int> ZIndex = M<int>(nameof(ZIndex), static m => m.ZIndex, static (m, v) => m with { ZIndex = (int?)v }, VisualElement.ZIndexProperty);
        public static readonly LookProperty<ViewElement, Shadow> Shadow = M<Shadow>(nameof(Shadow), static m => m.Shadow, static (m, v) => m with { Shadow = (Shadow?)v }, VisualElement.ShadowProperty);
        public static readonly LookProperty<ViewElement, Geometry> Clip = M<Geometry>(nameof(Clip), static m => m.Clip, static (m, v) => m with { Clip = (Geometry?)v }, VisualElement.ClipProperty);
        public static readonly LookProperty<ViewElement, bool> InputTransparent = M<bool>(nameof(InputTransparent), static m => m.InputTransparent, static (m, v) => m with { InputTransparent = (bool?)v }, VisualElement.InputTransparentProperty);
        public static readonly LookProperty<ViewElement, Thickness> Margin = M<Thickness>(nameof(Margin), static m => m.Margin, static (m, v) => m with { Margin = (Thickness?)v }, Microsoft.Maui.Controls.View.MarginProperty, affectsSize: true);
        public static readonly LookProperty<ViewElement, double> Width = M<double>(nameof(Width), static m => m.Width, static (m, v) => m with { Width = (double?)v }, VisualElement.WidthRequestProperty, affectsSize: true);
        public static readonly LookProperty<ViewElement, double> Height = M<double>(nameof(Height), static m => m.Height, static (m, v) => m with { Height = (double?)v }, VisualElement.HeightRequestProperty, affectsSize: true);
        public static readonly LookProperty<ViewElement, double> MinWidth = M<double>(nameof(MinWidth), static m => m.MinWidth, static (m, v) => m with { MinWidth = (double?)v }, VisualElement.MinimumWidthRequestProperty, affectsSize: true);
        public static readonly LookProperty<ViewElement, double> MinHeight = M<double>(nameof(MinHeight), static m => m.MinHeight, static (m, v) => m with { MinHeight = (double?)v }, VisualElement.MinimumHeightRequestProperty, affectsSize: true);
        public static readonly LookProperty<ViewElement, double> MaxWidth = M<double>(nameof(MaxWidth), static m => m.MaxWidth, static (m, v) => m with { MaxWidth = (double?)v }, VisualElement.MaximumWidthRequestProperty, affectsSize: true);
        public static readonly LookProperty<ViewElement, double> MaxHeight = M<double>(nameof(MaxHeight), static m => m.MaxHeight, static (m, v) => m with { MaxHeight = (double?)v }, VisualElement.MaximumHeightRequestProperty, affectsSize: true);
        public static readonly LookProperty<ViewElement, LayoutOptions> HorizontalOptions = M<LayoutOptions>(nameof(HorizontalOptions), static m => m.HorizontalOptions, static (m, v) => m with { HorizontalOptions = (LayoutOptions?)v }, Microsoft.Maui.Controls.View.HorizontalOptionsProperty, affectsSize: true);
        public static readonly LookProperty<ViewElement, LayoutOptions> VerticalOptions = M<LayoutOptions>(nameof(VerticalOptions), static m => m.VerticalOptions, static (m, v) => m with { VerticalOptions = (LayoutOptions?)v }, Microsoft.Maui.Controls.View.VerticalOptionsProperty, affectsSize: true);
    }

    /// <summary>The text settings of every text element.</summary>
    public static class Text
    {
        public static readonly LookProperty<TextViewElement, double> FontSize = new(nameof(FontSize), static e => e.FontSize, static (e, v) => e with { FontSize = (double?)v }, MauiLabel.FontSizeProperty, affectsSize: true);
        public static readonly LookProperty<TextViewElement, FontAttributes> FontAttributes = new(nameof(FontAttributes), static e => e.FontAttributes, static (e, v) => e with { FontAttributes = (FontAttributes?)v }, MauiLabel.FontAttributesProperty, affectsSize: true);
        public static readonly LookProperty<TextViewElement, string> FontFamily = new(nameof(FontFamily), static e => e.FontFamily, static (e, v) => e with { FontFamily = (string?)v }, MauiLabel.FontFamilyProperty, affectsSize: true);
        public static readonly LookProperty<TextViewElement, Color> TextColor = new(nameof(TextColor), static e => e.TextColor, static (e, v) => e with { TextColor = (Color?)v }, MauiLabel.TextColorProperty);
        public static readonly LookProperty<TextViewElement, double> CharacterSpacing = new(nameof(CharacterSpacing), static e => e.CharacterSpacing, static (e, v) => e with { CharacterSpacing = (double?)v }, MauiLabel.CharacterSpacingProperty, affectsSize: true);
    }

    public static class Label
    {
        public static readonly LookProperty<LabelElement, TextDecorations> TextDecorations = new(nameof(TextDecorations), static e => e.TextDecorations, static (e, v) => e with { TextDecorations = (TextDecorations?)v }, MauiLabel.TextDecorationsProperty);
        public static readonly LookProperty<LabelElement, TextAlignment> HorizontalTextAlignment = new(nameof(HorizontalTextAlignment), static e => e.HorizontalTextAlignment, static (e, v) => e with { HorizontalTextAlignment = (TextAlignment?)v }, MauiLabel.HorizontalTextAlignmentProperty);
        public static readonly LookProperty<LabelElement, TextAlignment> VerticalTextAlignment = new(nameof(VerticalTextAlignment), static e => e.VerticalTextAlignment, static (e, v) => e with { VerticalTextAlignment = (TextAlignment?)v }, MauiLabel.VerticalTextAlignmentProperty);
        public static readonly LookProperty<LabelElement, LineBreakMode> LineBreakMode = new(nameof(LineBreakMode), static e => e.LineBreakMode, static (e, v) => e with { LineBreakMode = (LineBreakMode?)v }, MauiLabel.LineBreakModeProperty, affectsSize: true);
        public static readonly LookProperty<LabelElement, int> MaxLines = new(nameof(MaxLines), static e => e.MaxLines, static (e, v) => e with { MaxLines = (int?)v }, MauiLabel.MaxLinesProperty, affectsSize: true);
        public static readonly LookProperty<LabelElement, double> LineHeight = new(nameof(LineHeight), static e => e.LineHeight, static (e, v) => e with { LineHeight = (double?)v }, MauiLabel.LineHeightProperty, affectsSize: true);
        public static readonly LookProperty<LabelElement, Thickness> Padding = new(nameof(Padding), static e => e.Padding, static (e, v) => e with { Padding = (Thickness?)v }, MauiLabel.PaddingProperty, affectsSize: true);
        public static readonly LookProperty<LabelElement, TextTransform> TextTransform = new(nameof(TextTransform), static e => e.TextTransform, static (e, v) => e with { TextTransform = (TextTransform?)v }, MauiLabel.TextTransformProperty, affectsSize: true);
        public static readonly LookProperty<LabelElement, TextType> TextType = new(nameof(TextType), static e => e.TextType, static (e, v) => e with { TextType = (TextType?)v }, MauiLabel.TextTypeProperty, affectsSize: true);
    }

    public static class Button
    {
        public static readonly LookProperty<ButtonElement, int> CornerRadius = new(nameof(CornerRadius), static e => e.CornerRadius, static (e, v) => e with { CornerRadius = (int?)v }, MauiButton.CornerRadiusProperty);
        public static readonly LookProperty<ButtonElement, Color> BorderColor = new(nameof(BorderColor), static e => e.BorderColor, static (e, v) => e with { BorderColor = (Color?)v }, MauiButton.BorderColorProperty);
        public static readonly LookProperty<ButtonElement, double> BorderWidth = new(nameof(BorderWidth), static e => e.BorderWidth, static (e, v) => e with { BorderWidth = (double?)v }, MauiButton.BorderWidthProperty);
        public static readonly LookProperty<ButtonElement, Thickness> Padding = new(nameof(Padding), static e => e.Padding, static (e, v) => e with { Padding = (Thickness?)v }, MauiButton.PaddingProperty, affectsSize: true);
    }

    public static class ImageButton
    {
        public static readonly LookProperty<ImageButtonElement, Aspect> Aspect = new(nameof(Aspect), static e => e.Aspect, static (e, v) => e with { Aspect = (Aspect?)v }, MauiImageButton.AspectProperty);
        public static readonly LookProperty<ImageButtonElement, int> CornerRadius = new(nameof(CornerRadius), static e => e.CornerRadius, static (e, v) => e with { CornerRadius = (int?)v }, MauiImageButton.CornerRadiusProperty);
        public static readonly LookProperty<ImageButtonElement, Thickness> Padding = new(nameof(Padding), static e => e.Padding, static (e, v) => e with { Padding = (Thickness?)v }, MauiImageButton.PaddingProperty, affectsSize: true);
    }

    public static class Entry
    {
        public static readonly LookProperty<EntryElement, Color> PlaceholderColor = new(nameof(PlaceholderColor), static e => e.PlaceholderColor, static (e, v) => e with { PlaceholderColor = (Color?)v }, MauiEntry.PlaceholderColorProperty);
        public static readonly LookProperty<EntryElement, TextAlignment> HorizontalTextAlignment = new(nameof(HorizontalTextAlignment), static e => e.HorizontalTextAlignment, static (e, v) => e with { HorizontalTextAlignment = (TextAlignment?)v }, MauiEntry.HorizontalTextAlignmentProperty);
        public static readonly LookProperty<EntryElement, ClearButtonVisibility> ClearButtonVisibility = new(nameof(ClearButtonVisibility), static e => e.ClearButtonVisibility, static (e, v) => e with { ClearButtonVisibility = (ClearButtonVisibility?)v }, MauiEntry.ClearButtonVisibilityProperty);
    }

    public static class Editor
    {
        public static readonly LookProperty<EditorElement, Color> PlaceholderColor = new(nameof(PlaceholderColor), static e => e.PlaceholderColor, static (e, v) => e with { PlaceholderColor = (Color?)v }, MauiEditor.PlaceholderColorProperty);
    }

    public static class Image
    {
        public static readonly LookProperty<ImageElement, Aspect> Aspect = new(nameof(Aspect), static e => e.Aspect, static (e, v) => e with { Aspect = (Aspect?)v }, MauiImage.AspectProperty);
    }

    public static class BoxView
    {
        public static readonly LookProperty<BoxViewElement, Color> Color = new(nameof(Color), static e => e.Color, static (e, v) => e with { Color = (Color?)v }, MauiBoxView.ColorProperty);
        public static readonly LookProperty<BoxViewElement, CornerRadius> CornerRadius = new(nameof(CornerRadius), static e => e.CornerRadius, static (e, v) => e with { CornerRadius = (CornerRadius?)v }, MauiBoxView.CornerRadiusProperty);
    }

    public static class ActivityIndicator
    {
        public static readonly LookProperty<ActivityIndicatorElement, Color> Color = new(nameof(Color), static e => e.Color, static (e, v) => e with { Color = (Color?)v }, MauiActivityIndicator.ColorProperty);
    }

    public static class ProgressBar
    {
        public static readonly LookProperty<ProgressBarElement, Color> ProgressColor = new(nameof(ProgressColor), static e => e.ProgressColor, static (e, v) => e with { ProgressColor = (Color?)v }, MauiProgressBar.ProgressColorProperty);
    }

    public static class Border
    {
        public static readonly LookProperty<BorderElement, Brush> Stroke = new(nameof(Stroke), static e => e.Stroke, static (e, v) => e with { Stroke = (Brush?)v }, Microsoft.Maui.Controls.Border.StrokeProperty, isBrush: true);
        public static readonly LookProperty<BorderElement, double> StrokeThickness = new(nameof(StrokeThickness), static e => e.StrokeThickness, static (e, v) => e with { StrokeThickness = (double?)v }, Microsoft.Maui.Controls.Border.StrokeThicknessProperty, affectsSize: true);
        public static readonly LookProperty<BorderElement, Thickness> Padding = new(nameof(Padding), static e => e.Padding, static (e, v) => e with { Padding = (Thickness?)v }, Microsoft.Maui.Controls.Border.PaddingProperty, affectsSize: true);
    }

    public static class CheckBox
    {
        public static readonly LookProperty<CheckBoxElement, Color> Color = new(nameof(Color), static e => e.Color, static (e, v) => e with { Color = (Color?)v }, MauiCheckBox.ColorProperty);
    }

    public static class Switch
    {
        public static readonly LookProperty<SwitchElement, Color> OnColor = new(nameof(OnColor), static e => e.OnColor, static (e, v) => e with { OnColor = (Color?)v }, MauiSwitch.OnColorProperty);
        public static readonly LookProperty<SwitchElement, Color> ThumbColor = new(nameof(ThumbColor), static e => e.ThumbColor, static (e, v) => e with { ThumbColor = (Color?)v }, MauiSwitch.ThumbColorProperty);
    }

    public static class Slider
    {
        public static readonly LookProperty<SliderElement, Color> MinimumTrackColor = new(nameof(MinimumTrackColor), static e => e.MinimumTrackColor, static (e, v) => e with { MinimumTrackColor = (Color?)v }, MauiSlider.MinimumTrackColorProperty);
        public static readonly LookProperty<SliderElement, Color> MaximumTrackColor = new(nameof(MaximumTrackColor), static e => e.MaximumTrackColor, static (e, v) => e with { MaximumTrackColor = (Color?)v }, MauiSlider.MaximumTrackColorProperty);
        public static readonly LookProperty<SliderElement, Color> ThumbColor = new(nameof(ThumbColor), static e => e.ThumbColor, static (e, v) => e with { ThumbColor = (Color?)v }, MauiSlider.ThumbColorProperty);
    }

    public static class Layout
    {
        public static readonly LookProperty<LayoutElement, Thickness> Padding = new(nameof(Padding), static e => e.Padding, static (e, v) => e with { Padding = (Thickness?)v }, Microsoft.Maui.Controls.Layout.PaddingProperty, affectsSize: true);
    }

    // The spacings' presence is a bit beside the public double (§2.4): unset reads null, and clearing resets the bit.
    public static class VStack
    {
        public static readonly LookProperty<VStackElement, double> Spacing = new(nameof(Spacing),
            static e => e.HasSpacing ? e.Spacing : null,
            static (e, v) => v is null ? e.ClearSpacing() : e with { Spacing = (double)v },
            StackBase.SpacingProperty, affectsSize: true, isSet: static e => e.HasSpacing);
    }

    public static class HStack
    {
        public static readonly LookProperty<HStackElement, double> Spacing = new(nameof(Spacing),
            static e => e.HasSpacing ? e.Spacing : null,
            static (e, v) => v is null ? e.ClearSpacing() : e with { Spacing = (double)v },
            StackBase.SpacingProperty, affectsSize: true, isSet: static e => e.HasSpacing);
    }

    public static class Grid
    {
        public static readonly LookProperty<GridElement, double> RowSpacing = new(nameof(RowSpacing),
            static e => e.HasRowSpacing ? e.RowSpacing : null,
            static (e, v) => v is null ? e.ClearRowSpacing() : e with { RowSpacing = (double)v },
            Microsoft.Maui.Controls.Grid.RowSpacingProperty, affectsSize: true, isSet: static e => e.HasRowSpacing);

        public static readonly LookProperty<GridElement, double> ColumnSpacing = new(nameof(ColumnSpacing),
            static e => e.HasColumnSpacing ? e.ColumnSpacing : null,
            static (e, v) => v is null ? e.ClearColumnSpacing() : e with { ColumnSpacing = (double)v },
            Microsoft.Maui.Controls.Grid.ColumnSpacingProperty, affectsSize: true, isSet: static e => e.HasColumnSpacing);
    }

    public static class ScrollView
    {
        public static readonly LookProperty<ScrollViewElement, ScrollBarVisibility> VerticalScrollBarVisibility = new(nameof(VerticalScrollBarVisibility), static e => e.VerticalScrollBarVisibility, static (e, v) => e with { VerticalScrollBarVisibility = (ScrollBarVisibility?)v }, MauiScrollView.VerticalScrollBarVisibilityProperty);
        public static readonly LookProperty<ScrollViewElement, ScrollBarVisibility> HorizontalScrollBarVisibility = new(nameof(HorizontalScrollBarVisibility), static e => e.HorizontalScrollBarVisibility, static (e, v) => e with { HorizontalScrollBarVisibility = (ScrollBarVisibility?)v }, MauiScrollView.HorizontalScrollBarVisibilityProperty);
    }

    public static class RefreshView
    {
        public static readonly LookProperty<RefreshViewElement, Color> RefreshColor = new(nameof(RefreshColor), static e => e.RefreshColor, static (e, v) => e with { RefreshColor = (Color?)v }, MauiRefreshView.RefreshColorProperty);
    }
}
