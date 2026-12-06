using Microsoft.Maui.Controls.Shapes;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>
/// Theme values on the existing modifiers (spec 905 §2.4, WinUI's shape): each binds its property's descriptor. A
/// literal of the same property, set before or after, wins; binding a property again replaces the earlier binding.
/// </summary>
public static class ThemedModifiers
{
    /// <summary>Binds <paramref name="property"/> to <paramref name="value"/> for the app's theme.</summary>
    public static TElement Themed<TElement, TOwner, TValue>(this TElement element, LookProperty<TOwner, TValue> property, AppThemeValue<TValue> value)
        where TElement : TOwner
        where TOwner : Element
    {
        ArgumentNullException.ThrowIfNull(property);
        return (TElement)(((Element)element) with { ThemeBindings = LookBindings.With(element.ThemeBindings, property, value) });
    }

    /// <summary>
    /// Binds <paramref name="property"/> to <paramref name="light"/> and <paramref name="dark"/>; the descriptor fixes the
    /// value type, so <c>.Themed(LookProperties.Text.FontSize, 14, 16)</c> binds doubles.
    /// </summary>
    public static TElement Themed<TElement, TOwner, TValue>(this TElement element, LookProperty<TOwner, TValue> property, TValue light, TValue dark)
        where TElement : TOwner
        where TOwner : Element =>
        element.Themed(property, new AppThemeValue<TValue>(light, dark));

    public static T BackgroundColor<T>(this T element, AppThemeValue<Color> color) where T : ViewElement =>
        element.Themed(LookProperties.View.BackgroundColor, color);

    public static T Background<T>(this T element, AppThemeValue<Brush> brush) where T : ViewElement =>
        element.Themed(LookProperties.View.Background, brush);

    public static T TextColor<T>(this T element, AppThemeValue<Color> color) where T : TextViewElement =>
        element.Themed(LookProperties.Text.TextColor, color);

    public static T Fill<T>(this T shape, AppThemeValue<Color> color) where T : ShapeElement =>
        shape.Themed(LookProperties.Shape.Fill, AppThemeValue.Of<Brush>(color.Light, color.Dark));

    public static T Stroke<T>(this T shape, AppThemeValue<Color> color, double? thickness = null) where T : ShapeElement
    {
        var themed = shape.Themed(LookProperties.Shape.Stroke, AppThemeValue.Of<Brush>(color.Light, color.Dark));
        return thickness is { } value ? (T)(((ShapeElement)themed) with { StrokeThickness = value }) : themed;
    }

    public static BorderElement Stroke(this BorderElement element, AppThemeValue<Color> color, double thickness = 1) =>
        element.Themed(LookProperties.Border.Stroke, AppThemeValue.Of<Brush>(color.Light, color.Dark)) with { StrokeThickness = thickness };
}
