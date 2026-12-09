using Microsoft.Maui.Graphics;
using Microsoft.UI.Reactor.Core;

namespace Microsoft.UI.Reactor.Maui;

// ── Text and display ────────────────────────────────────────────────────────

public sealed record LabelElement(string Text) : TextViewElement
{
    public TextDecorations? TextDecorations { get; init; }
    public TextAlignment? HorizontalTextAlignment { get; init; }
    public TextAlignment? VerticalTextAlignment { get; init; }
    public LineBreakMode? LineBreakMode { get; init; }
    public int? MaxLines { get; init; }
    public double? LineHeight { get; init; }
    public Thickness? Padding { get; init; }
    public TextTransform? TextTransform { get; init; }
    public TextType? TextType { get; init; }

    /// <summary>
    /// Formatted text: runs and hyperlinks, each with its own style (MAUI's <c>FormattedText</c>
    /// spans). When set it wins over <see cref="TextViewElement"/>'s <c>Text</c>. Create it with
    /// <c>Label(Run(…), Hyperlink(…))</c>. Unset run properties take the label's.
    /// </summary>
    public RichTextInline[]? Inlines { get; init; }
}

/// <summary>
/// A run of formatted text in a <c>Label</c> (WinUI's name; a MAUI <c>Span</c>). Properties left
/// <see langword="null"/> take the label's.
/// </summary>
public abstract record RichTextInline
{
    private protected RichTextInline() { }

    public double? FontSize { get; init; }
    public FontAttributes? FontAttributes { get; init; }
    public string? FontFamily { get; init; }
    public Color? TextColor { get; init; }
    public Color? BackgroundColor { get; init; }
    public double? CharacterSpacing { get; init; }
    public TextDecorations? TextDecorations { get; init; }
    public double? LineHeight { get; init; }
    public TextTransform? TextTransform { get; init; }

    internal abstract string InlineText { get; }
}

/// <summary>Plain formatted text. Create it with <c>Run(text)</c>.</summary>
public sealed record RichTextRun(string Text) : RichTextInline
{
    internal override string InlineText => Text;
}

/// <summary>
/// Text that runs <see cref="OnClick"/> when tapped. Underlined unless it declares
/// <c>TextDecorations</c>. Create it with <c>Hyperlink(text, onClick)</c>.
/// </summary>
public sealed record RichTextHyperlink(string Text, Action OnClick) : RichTextInline
{
    internal override string InlineText => Text;
}

public sealed record ImageElement(ImageSource? Source) : ViewElement
{
    public Aspect? Aspect { get; init; }
    public bool? IsAnimationPlaying { get; init; }
}

public sealed record BoxViewElement(Color? Color) : ViewElement
{
    public CornerRadius? CornerRadius { get; init; }
}

public sealed record ActivityIndicatorElement(bool IsRunning) : ViewElement
{
    public Color? Color { get; init; }
}

public sealed record ProgressBarElement(double Progress) : ViewElement
{
    public Color? ProgressColor { get; init; }
}

/// <summary>A container that draws a border, background and rounded corners around one child.</summary>
public sealed record BorderElement(Element? Content) : ViewElement
{
    /// <summary>The border's brush, compared by value; a <see cref="Color"/> converts to one.</summary>
    public Brush? Stroke { get; init; }
    public double? StrokeThickness { get; init; }
    public CornerRadius? CornerRadius { get; init; }
    public Thickness? Padding { get; init; }
}

public sealed record GraphicsViewElement(IDrawable Drawable) : ViewElement;

/// <summary>
/// MAUI's <c>HybridWebView</c> (spec 907 §4.2): web content from the app package's <see cref="HybridRoot"/>, starting at
/// <see cref="DefaultFile"/>. MAUI loads the root once, so a changed <see cref="HybridRoot"/> or <see cref="DefaultFile"/>
/// mounts a new view (HW1). <see cref="OnRawMessageReceived"/> receives the page's <c>window.HybridWebView.SendRawMessage</c>
/// messages, after the platform's callback and only for the item that owns the view when it runs (spec 907 XH6). For
/// <c>SendRawMessage</c>, <c>EvaluateJavaScriptAsync</c> and <c>InvokeJavaScriptAsync</c> attach
/// <c>.Ref(ElementRef&lt;HybridWebView&gt;)</c>; for <c>SetInvokeJavaScriptTarget</c> use <c>.OnMount</c> (HW2). Removed and
/// shown again, the page loads again; host the app's own instance with <c>XamlHost(webView)</c> to keep one page across removals (HW4).
/// </summary>
public sealed record HybridWebViewElement(string HybridRoot = "wwwroot", string DefaultFile = "index.html", Action<string>? OnRawMessageReceived = null) : ViewElement;

/// <summary>
/// A web view. <see cref="Url"/> is the source the app requests, not the page the view shows: it is
/// loaded when it changes. Keep the current page in separate state; rendering
/// <see cref="OnNavigated"/>'s URL back into <see cref="Url"/> loads it again. <see cref="Html"/>, when
/// set, wins over <see cref="Url"/>.
/// </summary>
public sealed record WebViewElement(string? Url, string? Html = null) : ViewElement
{
    /// <summary>
    /// Asked for each top-level navigation; set <c>Cancel</c> to refuse it. Synchronous: the platform
    /// waits for the answer, so <c>Cancel</c> set after an <c>await</c> does nothing. iOS, Mac Catalyst,
    /// and Android for a link or a changed <see cref="Url"/>, ask before loading; Android asks
    /// <see cref="Html"/>, a reload, back and forward only once loading has started, so refusing those
    /// leaves whatever the platform shows. Not exactly once (Android can ask twice), so give the same
    /// answer for the same URL. Subresources and frames aren't asked: this is a navigation policy, not a
    /// security boundary. A throwing callback cancels the navigation.
    /// </summary>
    public Action<WebNavigatingEventArgs>? OnNavigating { get; init; }

    /// <summary>
    /// A navigation completed, with its <c>Result</c>: <c>Success</c>, <c>Cancel</c>, <c>Failure</c> or
    /// <c>Timeout</c>. Called after the platform callback, so <c>CanGoBack</c> and <c>CanGoForward</c> are
    /// up to date. A navigation refused before it loaded reports no completion; one Android refused late
    /// completes with <c>Cancel</c>.
    /// </summary>
    public Action<WebNavigatedEventArgs>? OnNavigated { get; init; }
}

// ── Input ───────────────────────────────────────────────────────────────────

public sealed record ButtonElement(string Text, Action? OnClick = null) : TextViewElement
{
    public ImageSource? ImageSource { get; init; }
    public int? CornerRadius { get; init; }
    public Color? BorderColor { get; init; }
    public double? BorderWidth { get; init; }
    public Thickness? Padding { get; init; }
}

public sealed record ImageButtonElement(ImageSource? Source, Action? OnClick = null) : ViewElement
{
    public Aspect? Aspect { get; init; }
    public int? CornerRadius { get; init; }
    public Thickness? Padding { get; init; }
}

/// <summary>A controlled single-line text input: it always shows <see cref="Text"/>.</summary>
public sealed record EntryElement(string Text, Action<string>? OnTextChanged = null) : TextViewElement
{
    public string? Placeholder { get; init; }
    public Color? PlaceholderColor { get; init; }
    public bool? IsPassword { get; init; }
    public bool? IsReadOnly { get; init; }
    public int? MaxLength { get; init; }
    public Keyboard? Keyboard { get; init; }
    public ReturnType? ReturnType { get; init; }
    public ClearButtonVisibility? ClearButtonVisibility { get; init; }
    public TextAlignment? HorizontalTextAlignment { get; init; }
    public bool? IsSpellCheckEnabled { get; init; }
    public Action? OnCompleted { get; init; }

    /// <summary>
    /// Where the caret goes, written when this value changes (and at mount), as WinUI's
    /// <c>TextBox.SelectionStart</c>. Not controlled: the user moves the caret freely, and a move isn't
    /// undone. <see langword="null"/> never writes. Clamped to the text by the platform.
    /// </summary>
    public int? CursorPosition { get; init; }

    /// <summary>How many characters after <see cref="CursorPosition"/> are selected; written like it.</summary>
    public int? SelectionLength { get; init; }

    /// <summary>
    /// The selection changed: the selected text, the cursor position and the selection length, as the
    /// platform shows them. Reported once per burst of changes, after the platform callback. A selection
    /// Reactor wrote isn't reported; a caret a text change moved is.
    /// </summary>
    public Action<string, int, int>? OnSelectionChanged { get; init; }
}

/// <summary>A controlled multi-line text input: it always shows <see cref="Text"/>.</summary>
public sealed record EditorElement(string Text, Action<string>? OnTextChanged = null) : TextViewElement
{
    public string? Placeholder { get; init; }
    public Color? PlaceholderColor { get; init; }
    public bool? IsReadOnly { get; init; }
    public int? MaxLength { get; init; }
    public Keyboard? Keyboard { get; init; }
    public EditorAutoSizeOption? AutoSize { get; init; }
    public Action? OnCompleted { get; init; }
}

/// <summary>A controlled search box: it always shows <see cref="Text"/>.</summary>
public sealed record SearchBarElement(string Text, Action<string>? OnTextChanged = null) : TextViewElement
{
    public string? Placeholder { get; init; }
    public Action<string>? OnSearch { get; init; }
}

/// <summary>A controlled check box: it always shows <see cref="IsChecked"/>.</summary>
public sealed record CheckBoxElement(bool IsChecked, Action<bool>? OnCheckedChanged = null) : ViewElement
{
    public Color? Color { get; init; }
}

/// <summary>A controlled switch: it always shows <see cref="IsToggled"/>.</summary>
public sealed record SwitchElement(bool IsToggled, Action<bool>? OnToggled = null) : ViewElement
{
    public Color? OnColor { get; init; }
    public Color? ThumbColor { get; init; }
}

/// <summary>A controlled slider: it always shows <see cref="Value"/>.</summary>
public sealed record SliderElement(double Value, Action<double>? OnValueChanged = null) : ViewElement
{
    public double Minimum { get; init; }
    public double Maximum { get; init; } = 1;
    public Color? MinimumTrackColor { get; init; }
    public Color? MaximumTrackColor { get; init; }
    public Color? ThumbColor { get; init; }
    public Action? OnDragCompleted { get; init; }
}

/// <summary>A controlled stepper: it always shows <see cref="Value"/>.</summary>
public sealed record StepperElement(double Value, Action<double>? OnValueChanged = null) : ViewElement
{
    public double Minimum { get; init; }
    public double Maximum { get; init; } = 100;
    public double Increment { get; init; } = 1;
}

/// <summary>A controlled picker over <see cref="Items"/>: it always shows <see cref="SelectedIndex"/>.</summary>
public sealed record PickerElement(IReadOnlyList<string> Items, int SelectedIndex, Action<int>? OnSelectedIndexChanged = null) : TextViewElement
{
    public string? Title { get; init; }
}

/// <summary>A controlled date picker: it always shows <see cref="Date"/>.</summary>
public sealed record DatePickerElement(DateTime Date, Action<DateTime>? OnDateSelected = null) : TextViewElement
{
    public DateTime? MinimumDate { get; init; }
    public DateTime? MaximumDate { get; init; }
    public string? Format { get; init; }
}

/// <summary>A controlled time picker: it always shows <see cref="Time"/>.</summary>
public sealed record TimePickerElement(TimeSpan Time, Action<TimeSpan>? OnTimeSelected = null) : TextViewElement
{
    public string? Format { get; init; }
}

/// <summary>
/// A controlled radio button. Buttons with the same <see cref="GroupName"/> on one page are mutually
/// exclusive; unnamed buttons are grouped by the layout that holds them. Checking one reports its
/// peers' unchecks too. Reactor groups them, on both renderers.
/// </summary>
public sealed record RadioButtonElement(string Content, bool IsChecked, Action<bool>? OnCheckedChanged = null) : TextViewElement
{
    public string? GroupName { get; init; }

    /// <summary>
    /// Declarative content (WinUI's name), taking precedence over the text <c>Content</c>, which then
    /// becomes the accessible name. Render the checked look from the declared <c>IsChecked</c>. Without
    /// a text, set <c>.Semantics(description: …)</c>.
    /// </summary>
    public Element? ContentElement { get; init; }

    /// <summary>
    /// Whether a radio button with <see cref="ContentElement"/> shows MAUI's indicator next to it
    /// (the default). <c>false</c> makes the content the whole button, as a card. Changing it remounts.
    /// </summary>
    public bool IsIndicatorVisible { get; init; } = true;
}

// ── Layout ──────────────────────────────────────────────────────────────────

// The layout spacings carry a presence bit beside their public double (spec 905 §2.4): set by every init, copied by
// `with`, compared by equality, so an explicit 0 is present and a style can fill only an unset spacing.

public sealed record VStackElement(Element?[] Children) : LayoutElement(Children)
{
    private double _spacing;
    private bool _hasSpacing;

    public double Spacing { get => _spacing; init { _spacing = value; _hasSpacing = true; } }

    internal bool HasSpacing => _hasSpacing;

    /// <summary>Unsets the spacing in place: the descriptor's clear, on a projection's private copy only.</summary>
    internal void UnsetSpacing()
    {
        _spacing = 0;
        _hasSpacing = false;
    }
}

public sealed record HStackElement(Element?[] Children) : LayoutElement(Children)
{
    private double _spacing;
    private bool _hasSpacing;

    public double Spacing { get => _spacing; init { _spacing = value; _hasSpacing = true; } }

    internal bool HasSpacing => _hasSpacing;

    /// <summary>Unsets the spacing in place: the descriptor's clear, on a projection's private copy only.</summary>
    internal void UnsetSpacing()
    {
        _spacing = 0;
        _hasSpacing = false;
    }
}

/// <summary>
/// A grid. Place children with the <c>.Grid(row, column)</c> modifier; definitions use the
/// <see cref="GridLengths"/> syntax, for example <c>"Auto,*,2*"</c>.
/// </summary>
public sealed record GridElement(Element?[] Children) : LayoutElement(Children)
{
    private double _rowSpacing, _columnSpacing;
    private bool _hasRowSpacing, _hasColumnSpacing;

    public string Rows { get; init; } = "";
    public string Columns { get; init; } = "";
    public double RowSpacing { get => _rowSpacing; init { _rowSpacing = value; _hasRowSpacing = true; } }
    public double ColumnSpacing { get => _columnSpacing; init { _columnSpacing = value; _hasColumnSpacing = true; } }

    internal bool HasRowSpacing => _hasRowSpacing;
    internal bool HasColumnSpacing => _hasColumnSpacing;

    /// <summary>Unsets the row spacing in place: the descriptor's clear, on a projection's private copy only.</summary>
    internal void UnsetRowSpacing()
    {
        _rowSpacing = 0;
        _hasRowSpacing = false;
    }

    /// <summary>Unsets the column spacing in place: the descriptor's clear, on a projection's private copy only.</summary>
    internal void UnsetColumnSpacing()
    {
        _columnSpacing = 0;
        _hasColumnSpacing = false;
    }
}

public sealed record FlexLayoutElement(Element?[] Children) : LayoutElement(Children)
{
    public Microsoft.Maui.Layouts.FlexDirection? Direction { get; init; }
    public Microsoft.Maui.Layouts.FlexWrap? Wrap { get; init; }
    public Microsoft.Maui.Layouts.FlexJustify? JustifyContent { get; init; }
    public Microsoft.Maui.Layouts.FlexAlignItems? AlignItems { get; init; }
    public Microsoft.Maui.Layouts.FlexAlignContent? AlignContent { get; init; }
}

/// <summary>Positions children with the <c>.Absolute(bounds, flags)</c> modifier.</summary>
public sealed record AbsoluteLayoutElement(Element?[] Children) : LayoutElement(Children);

public sealed record ScrollViewElement(Element? Content) : ViewElement
{
    public ScrollOrientation? Orientation { get; init; }
    public ScrollBarVisibility? VerticalScrollBarVisibility { get; init; }
    public ScrollBarVisibility? HorizontalScrollBarVisibility { get; init; }
    public Action<double, double>? OnScrolled { get; init; }
}

/// <summary>Pull-to-refresh around one child. Controlled: it shows the spinner while <see cref="IsRefreshing"/>.</summary>
public sealed record RefreshViewElement(Element? Content, bool IsRefreshing, Action? OnRefresh = null) : ViewElement
{
    public Color? RefreshColor { get; init; }
}

/// <summary>
/// An item revealed by swiping a <c>SwipeView</c> (WinUI's name). With <see cref="Content"/> it shows
/// that element (MAUI's <c>SwipeItemView</c>) and <see cref="Text"/> becomes its accessible name;
/// otherwise it shows <see cref="Text"/>, <see cref="Icon"/> and <see cref="BackgroundColor"/>.
/// </summary>
public sealed record SwipeItemData(string Text, Action? OnInvoked = null)
{
    public Color? BackgroundColor { get; init; }
    public ImageSource? Icon { get; init; }

    /// <summary>
    /// A custom view for the item. It re-renders in place while its side keeps the same structure (the
    /// count, each item's kind and text, a text item's color and icon, and the mode); a change there
    /// rebuilds the side and remounts it.
    /// </summary>
    public Element? Content { get; init; }
}

/// <summary>
/// Swipe actions around one child. Open and close it from code through a ref to MAUI's
/// <c>SwipeView</c>: <c>swipe.Current?.Open(OpenSwipeItem.RightItems)</c>, <c>swipe.Current?.Close()</c>.
/// Items are rebuilt only when their text, color, icon, kind, count or mode changes.
/// </summary>
public sealed record SwipeViewElement(Element? Content) : ViewElement
{
    public SwipeItemData[] LeftItems { get; init; } = [];
    public SwipeItemData[] RightItems { get; init; } = [];
    public SwipeItemData[] TopItems { get; init; } = [];
    public SwipeItemData[] BottomItems { get; init; } = [];
    public SwipeMode LeftItemsMode { get; init; } = SwipeMode.Reveal;
    public SwipeMode RightItemsMode { get; init; } = SwipeMode.Reveal;
    public SwipeMode TopItemsMode { get; init; } = SwipeMode.Reveal;
    public SwipeMode BottomItemsMode { get; init; } = SwipeMode.Reveal;

    /// <summary>How far the content must be swiped to reveal or execute the items; <c>null</c> keeps MAUI's default.</summary>
    public double? Threshold { get; init; }

    public Action<SwipeDirection>? OnSwipeStarted { get; init; }

    /// <summary>The swipe moved: its direction and offset.</summary>
    public Action<SwipeDirection, double>? OnSwipeChanging { get; init; }

    /// <summary>The swipe ended: its direction and whether the items were left open.</summary>
    public Action<SwipeDirection, bool>? OnSwipeEnded { get; init; }
}

// ── Virtualized collections ─────────────────────────────────────────────────

/// <summary>How a <c>CollectionView</c> arranges its items.</summary>
public enum ItemsArrangement
{
    VerticalList,
    HorizontalList,
    VerticalGrid,
    HorizontalGrid,
}

/// <summary>
/// The state an item template can render (spec 904 §3.3, §5.4). <see cref="IsSelected"/> is a
/// <c>CollectionView</c>'s declared selection: <c>SelectionMode.None</c> selects nothing; <c>Single</c>
/// compares the item's key with <c>SelectedKey</c>; <c>Multiple</c> looks it up in <c>SelectedKeys</c>.
/// </summary>
public readonly record struct ItemState(bool IsSelected)
{
    /// <summary>
    /// The item is a <c>CarouselView</c>'s declared <c>Position</c>: the app's state, never the item under
    /// a moving finger. Always <see langword="false"/> in a <c>CollectionView</c>.
    /// </summary>
    public bool IsCurrent { get; init; }
}

/// <summary>A group of a grouped <c>CollectionView</c>: its key, the app's group object and its items.</summary>
public sealed record ItemGroup(string Key, object? Group, IReadOnlyList<object?> Items);

/// <summary>
/// A virtualized list. Each visible item is rendered by <see cref="ItemTemplate"/> into its own
/// tree, which inherits this element's context. Items are matched across renders by
/// <see cref="ItemKey"/>, so changes animate and scroll position is kept. Create it with the generic
/// <c>CollectionView&lt;T&gt;</c> factory.
/// </summary>
public sealed record CollectionViewElement(
    IReadOnlyList<object?> Items,
    Func<object?, string> ItemKey,
    Func<object?, ItemState, Element?> ItemTemplate) : ViewElement
{
    public ItemsArrangement Arrangement { get; init; }
    public int Span { get; init; } = 1;
    public double ItemSpacing { get; init; }
    public SelectionMode SelectionMode { get; init; }

    /// <summary>The key of the selected item (single selection). Controlled.</summary>
    public string? SelectedKey { get; init; }

    /// <summary>The keys of the selected items (multiple selection), compared as a set. Controlled.</summary>
    public IReadOnlyList<string>? SelectedKeys { get; init; }

    public Action<IReadOnlyList<string>>? OnSelectionChanged { get; init; }
    public Element? Header { get; init; }
    public Element? Footer { get; init; }
    public Element? EmptyView { get; init; }
    public int RemainingItemsThreshold { get; init; } = -1;
    public Action? OnRemainingItemsThresholdReached { get; init; }
    public ItemSizingStrategy? ItemSizingStrategy { get; init; }

    /// <summary>
    /// When <c>false</c> (the default) an item's tree is remounted when its cell is recycled for a
    /// different item, so component state never leaks between items. Set <c>true</c> for stateless
    /// item templates to reuse the native views across items, which scrolls faster.
    /// </summary>
    public bool ReuseItemTrees { get; init; }

    /// <summary>
    /// Whether the platform draws its own highlight on a selected item (iOS's gray background,
    /// Android's activated color). The factory overload whose template takes an
    /// <see cref="ItemState"/> sets it to <c>false</c>, since that template draws the selection
    /// itself. Changing it remounts the list.
    /// </summary>
    public bool ShowsSelectionHighlight { get; init; } = true;

    /// <summary>
    /// The groups of a grouped list (<see cref="Items"/> is then unused). Item keys are unique across
    /// the whole list. Switching between grouped and flat remounts the list. Create it with the
    /// grouped <c>CollectionView</c> factory.
    /// </summary>
    public IReadOnlyList<ItemGroup>? Groups { get; init; }

    /// <summary>Renders a group's header from its group object; <c>null</c> shows none.</summary>
    public Func<object?, Element?>? GroupHeaderTemplate { get; init; }

    /// <summary>Renders a group's footer from its group object; <c>null</c> shows none.</summary>
    public Func<object?, Element?>? GroupFooterTemplate { get; init; }
}

/// <summary>
/// A swipeable carousel of items, rendered like <see cref="CollectionViewElement"/> (spec 904 §5).
/// <see cref="Position"/> is controlled: it is written to the platform only while the carousel rests,
/// and <see cref="OnPositionChanged"/> reports the item the platform comes to rest on when it differs,
/// once, never during a drag. Create it with the generic <c>CarouselView&lt;T&gt;</c> factory.
/// </summary>
public sealed record CarouselViewElement(
    IReadOnlyList<object?> Items,
    Func<object?, string> ItemKey,
    Func<object?, ItemState, Element?> ItemTemplate,
    int Position,
    Action<int>? OnPositionChanged = null) : ViewElement
{
    public bool Loop { get; init; }
    public Thickness? PeekAreaInsets { get; init; }
    public double ItemSpacing { get; init; }

    /// <summary>Whether a declared position change scrolls animated (MAUI's name). Items changes always jump.</summary>
    public bool IsScrollAnimated { get; init; } = true;
}

/// <summary>
/// A row of page indicators (spec 904 §5.5). <see cref="Position"/> is controlled: a tap on an indicator
/// is reported through <see cref="OnPositionChanged"/>; link it to a carousel through app state.
/// </summary>
public sealed record IndicatorViewElement(int Count, int Position, Action<int>? OnPositionChanged = null) : ViewElement
{
    public Color? IndicatorColor { get; init; }
    public Color? SelectedIndicatorColor { get; init; }
    public double? IndicatorSize { get; init; }

    /// <summary>The indicators' shape: MAUI's <c>IndicatorShape</c>.</summary>
    public IndicatorShape? IndicatorsShape { get; init; }

    /// <summary>How many indicators show at most; <see langword="null"/> is MAUI's default (all).</summary>
    public int? MaximumVisible { get; init; }

    /// <summary>Hides the row when there is a single page (MAUI's default).</summary>
    public bool HideSingle { get; init; } = true;
}

/// <summary>Adapts a typed list to the <c>object?</c> list the collection elements store, without copying.</summary>
internal sealed class ItemsAdapter<T>(IReadOnlyList<T> items) : IReadOnlyList<object?>
{
    public IReadOnlyList<T> Source => items;
    public object? this[int index] => items[index];
    public int Count => items.Count;
    public IEnumerator<object?> GetEnumerator() { foreach (var item in items) yield return item; }
    global::System.Collections.IEnumerator global::System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
