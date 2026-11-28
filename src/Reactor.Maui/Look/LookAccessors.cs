// Generated from LookProperty.cs's descriptors (spec 071, the single-copy projection): each accessor calls a property's
// init setter on a projection's private copy, so a projection fills every value into one copy instead of copying per value.
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Shapes;

namespace Microsoft.UI.Reactor.Maui;

internal static class LookAccessors
{
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_BackgroundColor")]
    internal static extern void ViewModifiers_BackgroundColor(ViewModifiers target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Background")]
    internal static extern void ViewModifiers_Background(ViewModifiers target, Brush? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Opacity")]
    internal static extern void ViewModifiers_Opacity(ViewModifiers target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_IsVisible")]
    internal static extern void ViewModifiers_IsVisible(ViewModifiers target, bool? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_IsEnabled")]
    internal static extern void ViewModifiers_IsEnabled(ViewModifiers target, bool? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Rotation")]
    internal static extern void ViewModifiers_Rotation(ViewModifiers target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Scale")]
    internal static extern void ViewModifiers_Scale(ViewModifiers target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_TranslationX")]
    internal static extern void ViewModifiers_TranslationX(ViewModifiers target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_TranslationY")]
    internal static extern void ViewModifiers_TranslationY(ViewModifiers target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_ZIndex")]
    internal static extern void ViewModifiers_ZIndex(ViewModifiers target, int? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Shadow")]
    internal static extern void ViewModifiers_Shadow(ViewModifiers target, Shadow? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Clip")]
    internal static extern void ViewModifiers_Clip(ViewModifiers target, Geometry? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_InputTransparent")]
    internal static extern void ViewModifiers_InputTransparent(ViewModifiers target, bool? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Margin")]
    internal static extern void ViewModifiers_Margin(ViewModifiers target, Thickness? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Width")]
    internal static extern void ViewModifiers_Width(ViewModifiers target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Height")]
    internal static extern void ViewModifiers_Height(ViewModifiers target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_MinWidth")]
    internal static extern void ViewModifiers_MinWidth(ViewModifiers target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_MinHeight")]
    internal static extern void ViewModifiers_MinHeight(ViewModifiers target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_MaxWidth")]
    internal static extern void ViewModifiers_MaxWidth(ViewModifiers target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_MaxHeight")]
    internal static extern void ViewModifiers_MaxHeight(ViewModifiers target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_HorizontalOptions")]
    internal static extern void ViewModifiers_HorizontalOptions(ViewModifiers target, LayoutOptions? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_VerticalOptions")]
    internal static extern void ViewModifiers_VerticalOptions(ViewModifiers target, LayoutOptions? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_FontSize")]
    internal static extern void TextViewElement_FontSize(TextViewElement target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_FontAttributes")]
    internal static extern void TextViewElement_FontAttributes(TextViewElement target, FontAttributes? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_FontFamily")]
    internal static extern void TextViewElement_FontFamily(TextViewElement target, string? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_TextColor")]
    internal static extern void TextViewElement_TextColor(TextViewElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_CharacterSpacing")]
    internal static extern void TextViewElement_CharacterSpacing(TextViewElement target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_TextDecorations")]
    internal static extern void LabelElement_TextDecorations(LabelElement target, TextDecorations? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_HorizontalTextAlignment")]
    internal static extern void LabelElement_HorizontalTextAlignment(LabelElement target, TextAlignment? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_VerticalTextAlignment")]
    internal static extern void LabelElement_VerticalTextAlignment(LabelElement target, TextAlignment? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_LineBreakMode")]
    internal static extern void LabelElement_LineBreakMode(LabelElement target, LineBreakMode? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_MaxLines")]
    internal static extern void LabelElement_MaxLines(LabelElement target, int? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_LineHeight")]
    internal static extern void LabelElement_LineHeight(LabelElement target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Padding")]
    internal static extern void LabelElement_Padding(LabelElement target, Thickness? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_TextTransform")]
    internal static extern void LabelElement_TextTransform(LabelElement target, TextTransform? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_TextType")]
    internal static extern void LabelElement_TextType(LabelElement target, TextType? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_CornerRadius")]
    internal static extern void ButtonElement_CornerRadius(ButtonElement target, int? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_BorderColor")]
    internal static extern void ButtonElement_BorderColor(ButtonElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_BorderWidth")]
    internal static extern void ButtonElement_BorderWidth(ButtonElement target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Padding")]
    internal static extern void ButtonElement_Padding(ButtonElement target, Thickness? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Aspect")]
    internal static extern void ImageButtonElement_Aspect(ImageButtonElement target, Aspect? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_CornerRadius")]
    internal static extern void ImageButtonElement_CornerRadius(ImageButtonElement target, int? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Padding")]
    internal static extern void ImageButtonElement_Padding(ImageButtonElement target, Thickness? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_PlaceholderColor")]
    internal static extern void EntryElement_PlaceholderColor(EntryElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_HorizontalTextAlignment")]
    internal static extern void EntryElement_HorizontalTextAlignment(EntryElement target, TextAlignment? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_ClearButtonVisibility")]
    internal static extern void EntryElement_ClearButtonVisibility(EntryElement target, ClearButtonVisibility? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_PlaceholderColor")]
    internal static extern void EditorElement_PlaceholderColor(EditorElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Aspect")]
    internal static extern void ImageElement_Aspect(ImageElement target, Aspect? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Color")]
    internal static extern void BoxViewElement_Color(BoxViewElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_CornerRadius")]
    internal static extern void BoxViewElement_CornerRadius(BoxViewElement target, CornerRadius? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Color")]
    internal static extern void ActivityIndicatorElement_Color(ActivityIndicatorElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_ProgressColor")]
    internal static extern void ProgressBarElement_ProgressColor(ProgressBarElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Stroke")]
    internal static extern void BorderElement_Stroke(BorderElement target, Brush? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_StrokeThickness")]
    internal static extern void BorderElement_StrokeThickness(BorderElement target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Padding")]
    internal static extern void BorderElement_Padding(BorderElement target, Thickness? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_CornerRadius")]
    internal static extern void BorderElement_CornerRadius(BorderElement target, CornerRadius? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Color")]
    internal static extern void CheckBoxElement_Color(CheckBoxElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_OnColor")]
    internal static extern void SwitchElement_OnColor(SwitchElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_ThumbColor")]
    internal static extern void SwitchElement_ThumbColor(SwitchElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_MinimumTrackColor")]
    internal static extern void SliderElement_MinimumTrackColor(SliderElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_MaximumTrackColor")]
    internal static extern void SliderElement_MaximumTrackColor(SliderElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_ThumbColor")]
    internal static extern void SliderElement_ThumbColor(SliderElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Padding")]
    internal static extern void LayoutElement_Padding(LayoutElement target, Thickness? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Direction")]
    internal static extern void FlexLayoutElement_Direction(FlexLayoutElement target, Microsoft.Maui.Layouts.FlexDirection? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Wrap")]
    internal static extern void FlexLayoutElement_Wrap(FlexLayoutElement target, Microsoft.Maui.Layouts.FlexWrap? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_JustifyContent")]
    internal static extern void FlexLayoutElement_JustifyContent(FlexLayoutElement target, Microsoft.Maui.Layouts.FlexJustify? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_AlignItems")]
    internal static extern void FlexLayoutElement_AlignItems(FlexLayoutElement target, Microsoft.Maui.Layouts.FlexAlignItems? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_AlignContent")]
    internal static extern void FlexLayoutElement_AlignContent(FlexLayoutElement target, Microsoft.Maui.Layouts.FlexAlignContent? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Padding")]
    internal static extern void ContentViewElement_Padding(ContentViewElement target, Thickness? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_IndicatorColor")]
    internal static extern void IndicatorViewElement_IndicatorColor(IndicatorViewElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_SelectedIndicatorColor")]
    internal static extern void IndicatorViewElement_SelectedIndicatorColor(IndicatorViewElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_IndicatorSize")]
    internal static extern void IndicatorViewElement_IndicatorSize(IndicatorViewElement target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_IndicatorsShape")]
    internal static extern void IndicatorViewElement_IndicatorsShape(IndicatorViewElement target, IndicatorShape? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Fill")]
    internal static extern void ShapeElement_Fill(ShapeElement target, Brush? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Stroke")]
    internal static extern void ShapeElement_Stroke(ShapeElement target, Brush? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_StrokeThickness")]
    internal static extern void ShapeElement_StrokeThickness(ShapeElement target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_StrokeDashArray")]
    internal static extern void ShapeElement_StrokeDashArray(ShapeElement target, IReadOnlyList<double>? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_StrokeDashOffset")]
    internal static extern void ShapeElement_StrokeDashOffset(ShapeElement target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_StrokeLineCap")]
    internal static extern void ShapeElement_StrokeLineCap(ShapeElement target, PenLineCap? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_StrokeLineJoin")]
    internal static extern void ShapeElement_StrokeLineJoin(ShapeElement target, PenLineJoin? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_StrokeMiterLimit")]
    internal static extern void ShapeElement_StrokeMiterLimit(ShapeElement target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Aspect")]
    internal static extern void ShapeElement_Aspect(ShapeElement target, Stretch? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_RadiusX")]
    internal static extern void RectangleElement_RadiusX(RectangleElement target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_RadiusY")]
    internal static extern void RectangleElement_RadiusY(RectangleElement target, double? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_FillRule")]
    internal static extern void PolygonElement_FillRule(PolygonElement target, FillRule? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_FillRule")]
    internal static extern void PolylineElement_FillRule(PolylineElement target, FillRule? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_BackgroundColor")]
    internal static extern void PageElement_BackgroundColor(PageElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Padding")]
    internal static extern void PageElement_Padding(PageElement target, Thickness? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_BarBackgroundColor")]
    internal static extern void NavigationStackElement_BarBackgroundColor(NavigationStackElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_BarTextColor")]
    internal static extern void NavigationStackElement_BarTextColor(NavigationStackElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_BarBackgroundColor")]
    internal static extern void TabsElement_BarBackgroundColor(TabsElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_SelectedTabColor")]
    internal static extern void TabsElement_SelectedTabColor(TabsElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_UnselectedTabColor")]
    internal static extern void TabsElement_UnselectedTabColor(TabsElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_BackgroundColor")]
    internal static extern void ShellElement_BackgroundColor(ShellElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_ForegroundColor")]
    internal static extern void ShellElement_ForegroundColor(ShellElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_TitleColor")]
    internal static extern void ShellElement_TitleColor(ShellElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_DisabledColor")]
    internal static extern void ShellElement_DisabledColor(ShellElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_UnselectedColor")]
    internal static extern void ShellElement_UnselectedColor(ShellElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_FlyoutBackgroundColor")]
    internal static extern void ShellElement_FlyoutBackgroundColor(ShellElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_TabBarBackgroundColor")]
    internal static extern void ShellElement_TabBarBackgroundColor(ShellElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_TabBarForegroundColor")]
    internal static extern void ShellElement_TabBarForegroundColor(ShellElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_TabBarTitleColor")]
    internal static extern void ShellElement_TabBarTitleColor(ShellElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_TabBarUnselectedColor")]
    internal static extern void ShellElement_TabBarUnselectedColor(ShellElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_TabBarDisabledColor")]
    internal static extern void ShellElement_TabBarDisabledColor(ShellElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_VerticalScrollBarVisibility")]
    internal static extern void ScrollViewElement_VerticalScrollBarVisibility(ScrollViewElement target, ScrollBarVisibility? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_HorizontalScrollBarVisibility")]
    internal static extern void ScrollViewElement_HorizontalScrollBarVisibility(ScrollViewElement target, ScrollBarVisibility? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_RefreshColor")]
    internal static extern void RefreshViewElement_RefreshColor(RefreshViewElement target, Color? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Modifiers")]
    internal static extern void ViewElement_Modifiers(ViewElement target, ViewModifiers? value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Spacing")]
    internal static extern void VStackElement_Spacing(VStackElement target, double value);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_spacing")]
    internal static extern ref double VStackElement_SpacingField(VStackElement target);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_hasSpacing")]
    internal static extern ref bool VStackElement_HasSpacing(VStackElement target);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Spacing")]
    internal static extern void HStackElement_Spacing(HStackElement target, double value);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_spacing")]
    internal static extern ref double HStackElement_SpacingField(HStackElement target);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_hasSpacing")]
    internal static extern ref bool HStackElement_HasSpacing(HStackElement target);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_RowSpacing")]
    internal static extern void GridElement_RowSpacing(GridElement target, double value);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_rowSpacing")]
    internal static extern ref double GridElement_RowSpacingField(GridElement target);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_hasRowSpacing")]
    internal static extern ref bool GridElement_HasRowSpacing(GridElement target);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_ColumnSpacing")]
    internal static extern void GridElement_ColumnSpacing(GridElement target, double value);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_columnSpacing")]
    internal static extern ref double GridElement_ColumnSpacingField(GridElement target);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_hasColumnSpacing")]
    internal static extern ref bool GridElement_HasColumnSpacing(GridElement target);
}
