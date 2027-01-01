using System.Reflection;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>Spec 905 §2.12: the styleable inventory, the fill-unset census and the descriptors' writers.</summary>
[Collection(nameof(GlobalLookState))]
public sealed class LookInventoryTests
{
    /// <summary>Every element property (and every <see cref="ViewModifiers"/> field, as <c>Modifiers.X</c>).</summary>
    private static IReadOnlyList<(Type Owner, string Key, string Name)> Properties()
    {
        var result = ElementCensusTests.Enumerate()
            .Where(p => typeof(Element).IsAssignableFrom(p.Type))
            .Select(p => (p.Type, $"{p.Type.Name}.{p.Property.Name}", p.Property.Name))
            .ToList();
        foreach (var field in typeof(ViewModifiers).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            if (field.SetMethod is { IsPublic: true }) result.Add((typeof(ViewElement), $"Modifiers.{field.Name}", field.Name));
        return result;
    }

    private static Dictionary<string, string> Group(params (string Reason, string[] Keys)[] groups) =>
        groups.SelectMany(g => g.Keys.Select(k => (k, g.Reason))).ToDictionary(x => x.k, x => x.Reason, StringComparer.Ordinal);

    // Classified as not look (spec 905 §2.12): content, controlled values, events, behavior, identity and placement.
    private static readonly Dictionary<string, string> NotLook = Group(
        ("content", [
            "AbsoluteLayoutElement.Children", "FlexLayoutElement.Children", "GridElement.Children", "HStackElement.Children", "VStackElement.Children",
            "GridElement.Columns", "GridElement.Rows",
            "ActionSheetElement.Buttons", "ActionSheetElement.Cancel", "ActionSheetElement.Destruction", "ActionSheetElement.Title",
            "AlertElement.Accept", "AlertElement.Cancel", "AlertElement.Message", "AlertElement.Title",
            "PromptElement.Accept", "PromptElement.Cancel", "PromptElement.InitialValue", "PromptElement.Message", "PromptElement.Placeholder", "PromptElement.Title",
            "BorderElement.Content", "ContentViewElement.Content", "RefreshViewElement.Content", "ScrollViewElement.Content", "SwipeViewElement.Content",
            "ButtonElement.ImageSource", "ButtonElement.Text", "ImageButtonElement.Source", "ImageElement.Source", "LabelElement.Inlines", "LabelElement.Text",
            "CarouselViewElement.ItemKey", "CarouselViewElement.Items", "CarouselViewElement.ItemTemplate",
            "CollectionViewElement.EmptyView", "CollectionViewElement.Footer", "CollectionViewElement.GroupFooterTemplate", "CollectionViewElement.GroupHeaderTemplate",
            "CollectionViewElement.Groups", "CollectionViewElement.Header", "CollectionViewElement.ItemKey", "CollectionViewElement.Items", "CollectionViewElement.ItemTemplate",
            "EditorElement.Placeholder", "EntryElement.Placeholder", "SearchBarElement.Placeholder", "PickerElement.Items", "PickerElement.Title",
            "DatePickerElement.Format", "TimePickerElement.Format",
            "FlyoutElement.Detail", "FlyoutElement.Flyout", "FlyoutItemElement.Icon", "FlyoutItemElement.Tabs", "FlyoutItemElement.Title",
            "GraphicsViewElement.Drawable", "LineElement.X1", "LineElement.X2", "LineElement.Y1", "LineElement.Y2",
            "PathElement.Data", "PathElement.PathDataString", "PathElement.RenderTransform", "PolygonElement.Points", "PolylineElement.Points",
            "NavigationStackElement.Icon", "NavigationStackElement.Modals", "NavigationStackElement.Pages", "NavigationStackElement.Title",
            "PageElement.BackButtonTitle", "PageElement.Content", "PageElement.Icon", "PageElement.SearchHandler", "PageElement.Title", "PageElement.TitleView", "PageElement.ToolbarItems",
            "RadioButtonElement.Content", "RadioButtonElement.ContentElement",
            "ShellContentElement.Icon", "ShellContentElement.Page", "ShellContentElement.Title",
            "ShellElement.FlyoutContent", "ShellElement.FlyoutFooter", "ShellElement.FlyoutHeader", "ShellElement.Items", "ShellElement.Title",
            "ShellMenuItemElement.Icon", "ShellMenuItemElement.Text", "ShellTabElement.Content", "ShellTabElement.Contents", "ShellTabElement.Icon", "ShellTabElement.Title",
            "SwipeViewElement.BottomItems", "SwipeViewElement.LeftItems", "SwipeViewElement.RightItems", "SwipeViewElement.TopItems",
            "TabBarElement.Tabs", "TabsElement.Pages", "WebViewElement.Html", "WebViewElement.Url",
            "HybridWebViewElement.HybridRoot", "HybridWebViewElement.DefaultFile",
            "StylesElement.Child", "StylesElement.Styles",
        ]),
        ("a controlled value", [
            "ActionSheetElement.IsOpen", "AlertElement.IsOpen", "PromptElement.IsOpen", "ActivityIndicatorElement.IsRunning",
            "CarouselViewElement.Position", "CheckBoxElement.IsChecked", "CollectionViewElement.SelectedKey", "CollectionViewElement.SelectedKeys",
            "DatePickerElement.Date", "EditorElement.Text", "EntryElement.CursorPosition", "EntryElement.SelectionLength", "EntryElement.Text",
            "FlyoutElement.IsPresented", "ImageElement.IsAnimationPlaying", "IndicatorViewElement.Position", "PickerElement.SelectedIndex",
            "ProgressBarElement.Progress", "RadioButtonElement.IsChecked", "RefreshViewElement.IsRefreshing", "SearchBarElement.Text",
            "ShellElement.FlyoutIsPresented", "ShellElement.Selected", "SliderElement.Value", "StepperElement.Value", "SwitchElement.IsToggled",
            "TabsElement.SelectedIndex", "TimePickerElement.Time",
        ]),
        ("an event", [
            "ActionSheetElement.OnClosed", "AlertElement.OnClosed", "PromptElement.OnClosed", "ButtonElement.OnClick", "ImageButtonElement.OnClick",
            "CarouselViewElement.OnPositionChanged", "CheckBoxElement.OnCheckedChanged", "CollectionViewElement.OnRemainingItemsThresholdReached",
            "CollectionViewElement.OnSelectionChanged", "DatePickerElement.OnDateSelected", "EditorElement.OnCompleted", "EditorElement.OnTextChanged",
            "EntryElement.OnCompleted", "EntryElement.OnSelectionChanged", "EntryElement.OnTextChanged", "FlyoutElement.OnIsPresentedChanged",
            "IndicatorViewElement.OnPositionChanged", "NavigationStackElement.OnModalDismissed", "NavigationStackElement.OnPopped",
            "PageElement.OnAppearing", "PageElement.OnDisappearing", "PickerElement.OnSelectedIndexChanged", "RadioButtonElement.OnCheckedChanged",
            "RefreshViewElement.OnRefresh", "ScrollViewElement.OnScrolled", "SearchBarElement.OnSearch", "SearchBarElement.OnTextChanged",
            "ShellElement.OnFlyoutIsPresentedChanged", "ShellElement.OnSelectedChanged", "ShellMenuItemElement.OnClick",
            "SliderElement.OnDragCompleted", "SliderElement.OnValueChanged", "StepperElement.OnValueChanged",
            "SwipeViewElement.OnSwipeChanging", "SwipeViewElement.OnSwipeEnded", "SwipeViewElement.OnSwipeStarted", "SwitchElement.OnToggled",
            "TabsElement.OnSelectedIndexChanged", "TimePickerElement.OnTimeSelected", "WebViewElement.OnNavigated", "WebViewElement.OnNavigating", "HybridWebViewElement.OnRawMessageReceived",
            "Modifiers.OnPan", "Modifiers.OnSwipe", "Modifiers.OnTap", "Modifiers.TapCount",
            "Modifiers.OnPointerPressed", "Modifiers.OnPointerMoved", "Modifiers.OnPointerReleased", "Modifiers.OnPointerEntered",
            "Modifiers.OnPointerExited", "Modifiers.Pinch", "Modifiers.Pan", "Modifiers.DragSource", "Modifiers.DropTarget",
            // Spec 906 §7 (4e-2): desktop interaction.
            "Modifiers.ContextFlyout", "Modifiers.ToolTip", "Modifiers.TabIndex", "Modifiers.IsTabStop", "PageElement.MenuBar",
        ]),
        ("behavior", [
            "CarouselViewElement.IsScrollAnimated", "CarouselViewElement.Loop", "CarouselViewElement.PeekAreaInsets",
            "CollectionViewElement.Arrangement", "CollectionViewElement.ItemSizingStrategy", "CollectionViewElement.RemainingItemsThreshold",
            "CollectionViewElement.ReuseItemTrees", "CollectionViewElement.SelectionMode", "CollectionViewElement.ShowsSelectionHighlight", "CollectionViewElement.Span",
            "DatePickerElement.MaximumDate", "DatePickerElement.MinimumDate", "EditorElement.AutoSize", "EditorElement.IsReadOnly", "EditorElement.Keyboard", "EditorElement.MaxLength",
            "EntryElement.IsPassword", "EntryElement.IsReadOnly", "EntryElement.IsSpellCheckEnabled", "EntryElement.Keyboard", "EntryElement.MaxLength", "EntryElement.ReturnType",
            "FlyoutElement.LayoutBehavior", "FlyoutItemElement.DisplayOptions", "IndicatorViewElement.Count", "IndicatorViewElement.MaximumVisible",
            "NavigationStackElement.Animated", "PageElement.BackButtonBehavior", "PageElement.HasBackButton", "PageElement.HasNavigationBar",
            "PageElement.ModalPresentationStyle", "PageElement.NavBarIsVisible", "PageElement.PresentationMode", "PageElement.TabBarIsVisible",
            "PromptElement.Keyboard", "PromptElement.MaxLength", "RadioButtonElement.GroupName", "ScrollViewElement.Orientation", "ShellElement.FlyoutBehavior",
            "SliderElement.Maximum", "SliderElement.Minimum", "StepperElement.Increment", "StepperElement.Maximum", "StepperElement.Minimum", "SwipeViewElement.Threshold",
        ]),
        ("identity, placement, semantics or a Controls escape hatch", [
            "PageElement.AutomationId", "TabsElement.AutomationId", "NavigationStackElement.AutomationId", "FlyoutElement.AutomationId", "ShellElement.AutomationId", "Modifiers.AutomationId", "Modifiers.AbsoluteBounds", "Modifiers.AbsoluteFlags", "Modifiers.FlexAlignSelf", "Modifiers.FlexBasis",
            "Modifiers.FlexGrow", "Modifiers.FlexShrink", "Modifiers.GridColumn", "Modifiers.GridColumnSpan", "Modifiers.GridRow", "Modifiers.GridRowSpan",
            "Modifiers.SemanticDescription", "Modifiers.SemanticHeadingLevel", "Modifiers.SemanticHint", "Modifiers.Style", "Modifiers.StyleClass", "Modifiers.Configure",
        ]),
        // Spec 905 §3.6: how later changes animate, not a value a style or theme sets.
        ("animation configuration", [
            "Modifiers.AnimationConfig", "Modifiers.ElementTransition",
        ]),
        // Spec 905 §4.6 (4d-3): the layout direction, never themed or styled (FD1).
        ("layout direction", [
            "Modifiers.FlowDirection", "PageElement.FlowDirection", "ShellElement.FlowDirection",
        ]),
        // Spec 905 §4.6: inclusion in the accessibility tree, beside the semantic modifiers (AX9).
        ("accessibility inclusion", [
            "Modifiers.IsInAccessibleTree", "Modifiers.ExcludedWithChildren",
        ]),
        // Spec 908 §5.2 (4g-2): the window's title bar shows in the caption area; its texts, icon and slots are content.
        ("window title bar", [
            "TitleBarElement.Title", "TitleBarElement.Subtitle", "TitleBarElement.Icon", "TitleBarElement.Content",
            "TitleBarElement.LeftHeader", "TitleBarElement.RightHeader",
        ]),
        // Spec 907 (4f-1): code run against the native view, and the hosted view's identity and ownership.
        ("interop", [
            "Modifiers.OnMount", "Modifiers.OnUnmount",
            "XamlHostElement.Factory", "XamlHostElement.Instance", "XamlHostElement.Updater", "XamlHostElement.TypeKey", "XamlHostElement.Retain",
        ]));

    // Excluded: presence can't be told (non-nullable, or positional and non-nullable); the presence pattern can extend later.
    private static readonly Dictionary<string, string> Excluded = Group(
        ("non-nullable, not look-critical", [
            "RadioButtonElement.IsIndicatorVisible", "IndicatorViewElement.HideSingle", "CollectionViewElement.ItemSpacing", "CarouselViewElement.ItemSpacing",
            "SwipeViewElement.BottomItemsMode", "SwipeViewElement.LeftItemsMode", "SwipeViewElement.RightItemsMode", "SwipeViewElement.TopItemsMode",
        ]),
        ("positional and non-nullable", ["RoundRectangleElement.CornerRadius"]));

    private static LookProperty? DescriptorFor(Type owner, string name) =>
        LookProperties.All.SingleOrDefault(p => p.Name == name && p.OwnerType.IsAssignableFrom(owner) && (owner != typeof(ViewElement) || p.OwnerType == typeof(ViewElement)));

    [Fact]
    public void EveryProperty_IsClassified_Once()
    {
        var unclassified = new List<string>();
        var doubled = new List<string>();
        foreach (var (owner, key, name) in Properties())
        {
            var claims = (DescriptorFor(owner, name) is not null ? 1 : 0) + (NotLook.ContainsKey(key) ? 1 : 0) + (Excluded.ContainsKey(key) ? 1 : 0);
            if (claims == 0) unclassified.Add(key);
            else if (claims > 1) doubled.Add(key);
        }
        var keys = Properties().Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var stale = NotLook.Keys.Concat(Excluded.Keys).Where(k => !keys.Contains(k)).ToList();
        Assert.True(unclassified.Count == 0, "Unclassified:\n" + string.Join("\n", unclassified.Order()));
        Assert.True(doubled.Count == 0, "Classified twice:\n" + string.Join("\n", doubled.Order()));
        Assert.True(stale.Count == 0, "Classifications naming no property:\n" + string.Join("\n", stale.Order()));
    }

    // ── Samples ────────────────────────────────────────────────────────────

    private static readonly Type[] ElementTypes = [.. ElementCensusTests.Enumerate().Select(p => p.Type).Distinct()
        .Where(t => typeof(Element).IsAssignableFrom(t) && !t.IsAbstract)];

    /// <summary>An element of <paramref name="type"/> with every look property unset: its widest constructor, given empty arguments.</summary>
    internal static Element Sample(Type type)
    {
        // Collections need a template the handler can call.
        if (type == typeof(CollectionViewElement)) return CollectionView(Array.Empty<string>(), static s => s, static (string s) => Label(s));
        if (type == typeof(CarouselViewElement)) return CarouselView(Array.Empty<string>(), static s => s, static (string s) => Label(s), 0);
        // Its constructor is the factories' (spec 907 §3.1).
        if (type == typeof(XamlHostElement)) return XamlHost(static () => new Microsoft.Maui.Controls.Label());
        var constructor = type.GetConstructors().Where(c => !(c.GetParameters() is [var only] && only.ParameterType == type))
            .OrderByDescending(c => c.GetParameters().Length).First();
        var args = constructor.GetParameters().Select(p => p.ParameterType switch
        {
            { IsArray: true } array => Array.CreateInstance(array.GetElementType()!, 0),
            var t when t == typeof(string) => "s",
            var t when t == typeof(IReadOnlyList<string>) => Array.Empty<string>(),
            var t when t == typeof(CornerRadius) => new CornerRadius(1),
            { IsValueType: true } value => Activator.CreateInstance(value),
            _ => null,
        }).ToArray();
        return (Element)constructor.Invoke(args);
    }

    /// <summary>Two distinct values of a descriptor's type.</summary>
    internal static (object A, object B) Values(Type type)
    {
        if (type == typeof(Color)) return (Colors.Red, Colors.Blue);
        if (type == typeof(double)) return (0.25, 0.5);
        if (type == typeof(int)) return (2, 3);
        if (type == typeof(bool)) return (false, true);
        if (type == typeof(string)) return ("A", "B");
        // Non-uniform, so a writer that drops a side shows.
        if (type == typeof(Thickness)) return (new Thickness(1, 2, 3, 4), new Thickness(5, 6, 7, 8));
        if (type == typeof(CornerRadius)) return (new CornerRadius(1, 2, 3, 4), new CornerRadius(5, 6, 7, 8));
        if (type == typeof(LayoutOptions)) return (LayoutOptions.End, LayoutOptions.Center);
        if (type == typeof(Brush)) return (new SolidColorBrush(Colors.Red), new SolidColorBrush(Colors.Blue));
        if (type == typeof(Shadow)) return (new Shadow { Radius = 1 }, new Shadow { Radius = 2 });
        if (type == typeof(Geometry)) return (new RectangleGeometry(new Rect(0, 0, 1, 1)), new RectangleGeometry(new Rect(0, 0, 2, 2)));
        if (type == typeof(IReadOnlyList<double>)) return (ValueList.Copy(new[] { 1.0, 2.0 })!, ValueList.Copy(new[] { 3.0 })!);
        if (type.IsEnum)
        {
            var values = Enum.GetValues(type);
            return (values.GetValue(1)!, values.GetValue(values.Length > 2 ? 2 : 0)!);
        }
        throw new InvalidOperationException($"No sample values for {type}");
    }

    private static IEnumerable<(LookProperty Property, Type Type)> Applicable() =>
        from property in LookProperties.All
        from type in ElementTypes
        where property.OwnerType.IsAssignableFrom(type)
        select (property, type);

    // ── The properties that decide a backend ───────────────────────────────

    [Fact]
    public void ThePropertiesThatDecideABackend_AreExactlyThoseTheDirectRegistrysChecksRead()
    {
        // The envelope skips a host's styled and themed states when none of their properties is flagged (spec 905
        // §2.11), so a check that reads an unflagged property would route the host to the wrong backend.
        var registry = DirectHandlers.CreateRegistry();
        var read = new HashSet<LookProperty>();
        var checkedTypes = 0;
        foreach (var type in ElementTypes)
        {
            IHandlerAdapter handler;
            try { handler = registry.Get(type); }
            catch (InvalidOperationException) { continue; }
            if (!handler.HasBackendChoice) continue;
            checkedTypes++;
            var declared = Sample(type);
            var direct = handler.UsesDirect(declared);
            Assert.True(direct, $"{type.Name}: the sample needs Controls by itself");
            foreach (var property in LookProperties.All.Where(p => p.OwnerType.IsAssignableFrom(type)))
            {
                var (a, b) = Values(property.ValueType);
                if (handler.UsesDirect(property.Set(declared, a)) != direct || handler.UsesDirect(property.Set(declared, b)) != direct) read.Add(property);
            }
        }
        var flagged = LookProperties.All.Where(p => p.DecidesBackend).ToHashSet();
        Assert.True(checkedTypes >= 12, $"{checkedTypes} types with a backend choice");
        Assert.Equal(flagged.Select(p => $"{p.OwnerType.Name}.{p.Name}").Order(), read.Select(p => $"{p.OwnerType.Name}.{p.Name}").Order());
    }

    // ── The fill-unset census ──────────────────────────────────────────────

    [Fact]
    public void EveryDescriptor_OnEveryType_IsFilledByAStyleWhenUnset_KeptWhenDeclared_AndThemed()
    {
        var failures = new List<string>();
        var checkedStyles = 0;
        foreach (var (property, type) in Applicable())
        {
            var key = $"{type.Name}.{property.Name}";
            var declared = Sample(type);
            if (property.IsSet(declared)) { failures.Add($"{key}: the sample declares it"); continue; }
            var (a, b) = Values(property.ValueType);

            // Themed: pages and Shell too.
            var themed = declared with { ThemeBindings = LookBindings.With(null, property, ThemedValue(property.ValueType, a, b)) };
            if (!property.ValueEquals(property.Get(Look.Project(themed, null, false, AppTheme.Dark, out _)), b)) failures.Add($"{key}: themed");

            if (declared is not ViewElement) continue;
            var style = (ViewElement)property.Set(Sample(type), a);
            var entry = new StyleEntry(type, style, null);
            if (!property.ValueEquals(property.Get(Look.Project(declared, entry, false, AppTheme.Light, out _)), a)) failures.Add($"{key}: style doesn't fill it");
            var own = property.Set(declared, b);
            if (!property.ValueEquals(property.Get(Look.Project(own, entry, false, AppTheme.Light, out _)), b)) failures.Add($"{key}: the declaration doesn't win");
            checkedStyles++;
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        // The census found what it must: every common modifier on every view type, among others.
        Assert.True(checkedStyles > 22 * 40, $"{checkedStyles} style cases");
    }

    private static object ThemedValue(Type type, object light, object dark) =>
        Activator.CreateInstance(typeof(AppThemeValue<>).MakeGenericType(type), light, dark)!;

    // ── The descriptors' writers against the handlers' ordinary writes ─────

    private static bool SameNative(object? x, object? y) => (x, y) switch
    {
        (Brush bx, Brush by) => BrushComparer.Instance.Equals(bx, by),
        (RoundRectangle rx, RoundRectangle ry) => rx.CornerRadius == ry.CornerRadius,
        (DoubleCollection dx, DoubleCollection dy) => dx.SequenceEqual(dy),
        _ => Equals(x, y),
    };

    [Fact]
    public void EveryDescriptorsControlsWriter_EqualsTheHandlersOrdinaryWrite()
    {
        var failures = new List<string>();
        var compared = 0;
        foreach (var (property, type) in Applicable())
        {
            if (property.ControlsProperty is not { } bindable) continue;
            var key = $"{type.Name}.{property.Name}";
            var (a, _) = Values(property.ValueType);
            BindableObject ordinary, patched;
            TestHost ordinaryHost;
            try
            {
                ordinaryHost = new TestHost(MauiHandlers.CreateRegistry()).Render(property.Set(Sample(type), a));
                ordinary = (BindableObject)ordinaryHost.RootView!;
                patched = (BindableObject)new TestHost(MauiHandlers.CreateRegistry()).Render(Sample(type)).RootView!;
            }
            catch (Exception ex)
            {
                failures.Add($"{key}: the sample doesn't mount ({ex.GetType().Name}: {ex.Message})");
                continue;
            }
            property.WriteControls(patched, a);
            if (!SameNative(ordinary.GetValue(bindable), patched.GetValue(bindable)))
                failures.Add($"{key}: handler {ordinary.GetValue(bindable)}, descriptor {patched.GetValue(bindable)}");
            // And the clear: the descriptor's leaves what the ordinary path's leaves.
            property.WriteControls(patched, null);
            ordinaryHost.Render(Sample(type));
            if (!SameNative(ordinary.GetValue(bindable), patched.GetValue(bindable)))
                failures.Add($"{key}: the descriptor's clear leaves {patched.GetValue(bindable)}, the handler's {ordinary.GetValue(bindable)}");
            compared++;
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.True(compared > 22 * 40, $"{compared} comparisons");
    }

    // ── The common-look census: the modifiers that are look properties (spec 905 §2.12) ─────

    public static TheoryData<string, string> CommonCases()
    {
        var data = new TheoryData<string, string>();
        foreach (var property in LookProperties.All.Where(p => p.OwnerType == typeof(ViewElement)))
            foreach (var registry in new[] { "controls", "direct" })
                data.Add(property.Name, registry);
        return data;
    }

    // What a view shows for a common property: a Controls view's property; a direct view's IView member.
    private static object? ReadCommon(object view, LookProperty property)
    {
        if (view is BindableObject bindable) return bindable.GetValue(property.ControlsProperty!);
        var direct = (DirectView)view;
        return property.Name switch
        {
            "BackgroundColor" => (direct.Background as SolidPaint)?.Color,
            "Opacity" => direct.Opacity,
            "IsVisible" => direct.Visibility != Visibility.Collapsed,
            "IsEnabled" => direct.IsEnabled,
            "Rotation" => direct.Rotation,
            "Scale" => direct.Scale,
            "TranslationX" => direct.TranslationX,
            "TranslationY" => direct.TranslationY,
            "ZIndex" => direct.ZIndex,
            "InputTransparent" => direct.InputTransparent,
            "Margin" => direct.Margin,
            "Width" => direct.Width,
            "Height" => direct.Height,
            "MinWidth" => direct.MinimumWidth,
            "MinHeight" => direct.MinimumHeight,
            "MaxWidth" => direct.MaximumWidth,
            "MaxHeight" => direct.MaximumHeight,
            "HorizontalOptions" => direct.HorizontalLayoutAlignment,
            "VerticalOptions" => direct.VerticalLayoutAlignment,
            _ => throw new InvalidOperationException($"{property.Name} renders a Controls view on the direct registry"),
        };
    }

    // A direct view shows LayoutOptions as an alignment.
    private static object? Expected(object view, object value) => view is DirectView && value is LayoutOptions options
        ? options.Alignment switch { LayoutAlignment.End => Microsoft.Maui.Primitives.LayoutAlignment.End, LayoutAlignment.Center => Microsoft.Maui.Primitives.LayoutAlignment.Center, LayoutAlignment.Start => Microsoft.Maui.Primitives.LayoutAlignment.Start, _ => Microsoft.Maui.Primitives.LayoutAlignment.Fill }
        : value;

    private static bool SameValue(object? x, object? y) => SameNative(x, y) || (x is Shadow sx && y is Shadow sy && sx.Radius == sy.Radius)
        || (x is RectangleGeometry gx && y is RectangleGeometry gy && gx.Rect == gy.Rect);

    [Theory]
    [MemberData(nameof(CommonCases))]
    public void ACommonLookProperty_IsSetUpdatedClearedThemedAndStyled(string name, string registry)
    {
        var property = LookProperties.All.Single(p => p.OwnerType == typeof(ViewElement) && p.Name == name);
        var (a, b) = Values(property.ValueType);
        if (property == LookProperties.View.IsVisible || property == LookProperties.View.IsEnabled) (a, b) = (false, true);
        ElementHandlerRegistry Registry() => registry == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();
        LabelElement With(object? value) => (LabelElement)property.Set(Label("x"), value);
        var source = ThemeSource.ForTests(AppTheme.Light);
        try
        {
            var host = new TestHost(Registry()).Render(With(a));
            var native = host.RootView!;
            // A Controls-only property (Background, Shadow, Clip) renders a Controls view on the direct registry too.
            var controlsOnly = registry == "direct" && native is BindableObject;
            var fresh = new TestHost(controlsOnly ? MauiHandlers.CreateRegistry() : Registry()).Render(Label("x")).RootView!;
            Assert.Equal(native.GetType(), fresh.GetType());
            var defaultValue = ReadCommon(fresh, property);
            Assert.True(SameValue(Expected(native, a), ReadCommon(native, property)), $"set: {ReadCommon(native, property)}");

            var writes = 0;
            if (native is BindableObject bindable)
                bindable.PropertyChanged += (_, e) => { if (e.PropertyName == property.ControlsProperty!.PropertyName) writes++; };
            else
                // ZIndex is a command in MAUI's mapper: a property remap of it reaches nothing (spec 905 §4.6, LM1).
                ((DirectView)native).Handler = property.Name == nameof(ViewModifiers.ZIndex)
                    ? new StubViewHandler { OnCommand = c => { if (c == nameof(IView.ZIndex)) writes++; } }
                    : new StubViewHandler { OnUpdateValue = _ => writes++, OnCommand = _ => writes++ };

            host.Render(With(b));
            Assert.Same(native, host.RootView);
            Assert.True(SameValue(Expected(native, b), ReadCommon(native, property)), "update");
            Assert.True(writes >= 1, "update writes");
            writes = 0;
            host.Render(With(b));
            Assert.Equal(0, writes);

            host.Render(Label("x"));
            if (controlsOnly) Assert.IsType<DirectLabel>(host.RootView);
            else Assert.True(SameValue(defaultValue, ReadCommon(native, property)), $"clear: {ReadCommon(native, property)} vs {defaultValue}");

            // Themed: the binding resolves per theme and a switch rewrites it (in place).
            host.Render(Label("x") with { ThemeBindings = LookBindings.With(null, property, ThemedValue(property.ValueType, a, b)) });
            var themed = host.RootView!;
            Assert.True(SameValue(Expected(themed, a), ReadCommon(themed, property)), "themed light");
            source.Announce(AppTheme.Dark);
            Assert.Same(themed, host.RootView);
            Assert.True(SameValue(Expected(themed, b), ReadCommon(themed, property)), "themed dark");
            source.Announce(AppTheme.Light);

            // Styled: a style fills it.
            var styled = new TestHost(Registry()).Render(WithStyles(ElementStyles.Empty.Add(With(a)), Label("x"))).RootView!;
            Assert.True(SameValue(Expected(styled, a), ReadCommon(styled, property)), "styled");
        }
        finally
        {
            ThemeSource.ForTests(AppTheme.Light);
        }
    }
}
