using Microsoft.UI.Reactor.Maui;

namespace Microsoft.UI.Reactor.Core
{
    /// <summary>A menu's item: an item, a separator or a sub-menu (WinUI's records, MAUI's types; spec 906 §4.2, §7.3).</summary>
    public abstract record MenuFlyoutItemBase;

    /// <summary>
    /// A menu item: its text, its click and its icon (an image file name; shown by the menu bar and Apple's context menus,
    /// not by Android's popup).
    /// </summary>
    public record MenuFlyoutItemData(string Text, Action? OnClick = null, string? Icon = null) : MenuFlyoutItemBase
    {
        /// <summary>Whether the item can be chosen; a disabled item's accelerator does nothing.</summary>
        public bool IsEnabled { get; init; } = true;

        /// <summary>
        /// MAUI's image, for a menu-bar item only, and only a file (<see cref="FileImageSource"/>): another kind is left out
        /// with one diagnostic per app run. A context menu shows <see cref="MenuFlyoutItemData.Icon"/> (spec 906 K-5).
        /// </summary>
        public ImageSource? IconSource { get; init; }

        /// <summary>
        /// The item's key equivalents, in order, with MAUI's literal modifiers (<c>Ctrl</c> is ⌃ on Apple; spec 906 AC1).
        /// Apple platforms use the first. Menu-bar items only: a context menu leaves them out (with one diagnostic).
        /// </summary>
        public KeyboardAcceleratorData[]? KeyboardAccelerators { get; init; }
    }

    /// <summary>A separator between menu items.</summary>
    public record MenuFlyoutSeparatorData() : MenuFlyoutItemBase;

    /// <summary>
    /// A sub-menu, its icon an image file name (the menu bar and Apple's context menus). WinUI's record has no enabling: a
    /// sub-menu's items are enabled one by one (spec 906 §7.3).
    /// </summary>
    public record MenuFlyoutSubItemData(string Text, MenuFlyoutItemBase[] Items, string? Icon = null) : MenuFlyoutItemBase;

    /// <summary>A key equivalent: a key and MAUI's modifiers.</summary>
    public record KeyboardAcceleratorData(string Key, KeyboardAcceleratorModifiers Modifiers = KeyboardAcceleratorModifiers.None);

    /// <summary>A top-level menu of a page's menu bar. WinUI's record has no enabling (spec 906 §7.3, B7).</summary>
    public record MenuBarItemData(string Title, MenuFlyoutItemBase[] Items);

    /// <summary>A context menu's items: a slot value for <c>WithContextFlyout</c>, never mounted.</summary>
    public sealed record MenuFlyoutContentElement(MenuFlyoutItemBase[] Items) : Element;
}

namespace Microsoft.UI.Reactor.Maui
{
    using Microsoft.UI.Reactor.Core;

    public static partial class Factories
    {
        /// <summary>A context menu's items, for <c>.WithContextFlyout(...)</c>.</summary>
        public static MenuFlyoutContentElement MenuItems(params MenuFlyoutItemBase[] items) => new(items);

        /// <summary>A top-level menu of a page's menu bar, for <c>Page(...).MenuBar(...)</c>.</summary>
        public static MenuBarItemData Menu(string title, params MenuFlyoutItemBase[] items) => new(title, items);

        public static MenuFlyoutItemData MenuItem(string text, Action? onClick = null, string? icon = null) => new(text, onClick, icon);

        public static MenuFlyoutSeparatorData MenuSeparator() => new();

        public static MenuFlyoutSubItemData MenuSubItem(string text, params MenuFlyoutItemBase[] items) => new(text, items);

        /// <summary>A key equivalent with MAUI's literal modifiers (<c>Ctrl</c> is ⌃ on Apple, <c>Cmd</c> ⌘).</summary>
        public static KeyboardAcceleratorData Accelerator(string key, KeyboardAcceleratorModifiers modifiers = KeyboardAcceleratorModifiers.None) =>
            new(key, modifiers);
    }
}
