using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui.Handlers;

namespace Microsoft.UI.Reactor.Maui;

/// <summary>The props of a <see cref="TitleBarElement"/>'s component.</summary>
internal sealed record TitleBarProps(
    string Title,
    string? Subtitle,
    ImageSource? Icon,
    Element? Content,
    Element? LeftHeader,
    Element? RightHeader);

/// <summary>
/// The window's title bar (spec 908 WT; WinUI's <c>TitleBar(title)</c>): an element that may appear anywhere in a window's
/// tree and renders nothing in place. Its MAUI <see cref="Microsoft.Maui.Controls.TitleBar"/> is assigned to the hosting
/// window's <see cref="Window.TitleBar"/> (a window portal, WT1); <see cref="LeftHeader"/>, <see cref="Content"/> and
/// <see cref="RightHeader"/> are Reactor subtrees shown in MAUI's leading, content and trailing slots, and stay
/// interactive (MAUI makes them passthrough regions, WT5).
/// </summary>
/// <remarks>
/// <para>At most one Reactor title bar shows per window: a second one mounted while the first is live waits, with one
/// diagnostic, and takes the window's slot when the first goes away. Removing the bar (or one of its slots) leaves the
/// window's passthrough regions as they were before it, except what an app wrote meanwhile (WT2; see the README's
/// Windows section for the residuals).</para>
/// <para>WinUI's back button, pane toggle, height option, drag-region refresh and caption theme aren't on this record:
/// MAUI's <c>TitleBar</c> has none of them (WT6).</para>
/// </remarks>
public sealed record TitleBarElement : ComponentElement
{
    internal TitleBarElement(string title)
        : base(typeof(TitleBarComponent), new TitleBarProps(title ?? throw new ArgumentNullException(nameof(title)), null, null, null, null, null))
    {
    }

    private TitleBarProps Bar => (TitleBarProps)Props!;

    /// <summary>The title.</summary>
    public string Title { get => Bar.Title; init => Props = Bar with { Title = value ?? throw new ArgumentNullException(nameof(value)) }; }

    /// <summary>The subtitle, shown after the title.</summary>
    public string? Subtitle { get => Bar.Subtitle; init => Props = Bar with { Subtitle = value }; }

    /// <summary>The icon (MAUI's <c>TitleBar.Icon</c>), shown before the title.</summary>
    public ImageSource? Icon { get => Bar.Icon; init => Props = Bar with { Icon = value }; }

    /// <summary>Custom content in the middle slot (MAUI's <c>Content</c>), interactive.</summary>
    public Element? Content { get => Bar.Content; init => Props = Bar with { Content = value }; }

    /// <summary>Custom content in the leading slot (MAUI's <c>LeadingContent</c>), interactive.</summary>
    public Element? LeftHeader { get => Bar.LeftHeader; init => Props = Bar with { LeftHeader = value }; }

    /// <summary>Custom content in the trailing slot (MAUI's <c>TrailingContent</c>), interactive.</summary>
    public Element? RightHeader { get => Bar.RightHeader; init => Props = Bar with { RightHeader = value }; }
}

public static partial class Factories
{
    /// <summary>
    /// The window's title bar (spec 908 WT1, WinUI's name): place it anywhere in the window's tree; it shows in the window's
    /// caption area, not where it is placed.
    /// </summary>
    public static TitleBarElement TitleBar(string title) => new(title);
}

/// <summary>Fluent setters for <see cref="TitleBarElement"/> (WinUI's names).</summary>
public static class TitleBarExtensions
{
    public static TitleBarElement Subtitle(this TitleBarElement element, string? subtitle) => element with { Subtitle = subtitle };

    public static TitleBarElement Content(this TitleBarElement element, Element? content) => element with { Content = content };

    public static TitleBarElement LeftHeader(this TitleBarElement element, Element? leftHeader) => element with { LeftHeader = leftHeader };

    public static TitleBarElement RightHeader(this TitleBarElement element, Element? rightHeader) => element with { RightHeader = rightHeader };

    public static TitleBarElement Icon(this TitleBarElement element, ImageSource? icon) => element with { Icon = icon };

    /// <summary>The icon from an image file (MAUI's <c>ImageSource.FromFile</c>).</summary>
    public static TitleBarElement Icon(this TitleBarElement element, string file) => element with { Icon = ImageSource.FromFile(file) };
}
