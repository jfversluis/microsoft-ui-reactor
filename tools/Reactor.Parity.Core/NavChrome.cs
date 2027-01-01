using System.Xml.Linq;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>PO4's chrome fields (V-10): the navigation bar's title, whether a back affordance is present, the selected
/// tab and the modal depth, read from the platform's own navigation chrome in the page source — the same native chrome
/// for both apps, since both render through MAUI's handlers. A field V-10 hasn't shown observable on a platform stays
/// <see cref="FieldValue.NotObserved"/> and lands in the coverage table (PO3), never compared.</summary>
public static class NavChrome
{
    public sealed record Fields(FieldValue Title, FieldValue Back, FieldValue Tab, FieldValue Modal);

    static readonly Fields None = new(FieldValue.NotObserved, FieldValue.NotObserved, FieldValue.NotObserved, FieldValue.NotObserved);

    /// <param name="selectedTab">The selected tab's title where the platform needs a supplementary read for it
    /// (Windows: <c>SelectionItem.IsSelected</c> isn't in the source); "" when the page has no tabs, null when unread.</param>
    public static Fields Read(PlatformKind platform, string xml, string? selectedTab = null)
    {
        var doc = XDocument.Parse(xml);
        return platform switch
        {
            PlatformKind.Windows => Windows(doc, selectedTab),
            PlatformKind.Android => Android(doc),
            PlatformKind.Ios => Apple(doc, "name"),
            PlatformKind.MacCatalyst => Apple(doc, "identifier"),
            _ => None,
        };
    }

    static string? A(XElement e, string name) => e.Attribute(name)?.Value;

    static bool Shown(XElement e) => A(e, "IsOffscreen") != "True" && A(e, "IsEnabled") != "False";

    /// <summary>MAUI on Windows: a <c>NavigationView</c> whose command bar holds the title text (<c>title</c>) and whose
    /// back button is <c>NavigationViewBackButton</c>; tabs are <c>NavigationViewItem</c>s (<c>navViewItem</c>). Modal
    /// depth has no UIA trace (a modal replaces the window's content), so it is not observed; a modal still shows as the
    /// tab strip, title and back button disappearing.</summary>
    static Fields Windows(XDocument doc, string? selectedTab)
    {
        var all = doc.Descendants().ToList();
        var title = all.FirstOrDefault(e => A(e, "AutomationId") == "title" && e.Ancestors().Any(p => A(p, "AutomationId") == "commandBar"));
        var back = all.Any(e => A(e, "AutomationId") == "NavigationViewBackButton" && Shown(e));
        var hasTabs = all.Any(e => A(e, "AutomationId") == "navViewItem" && A(e, "LocalizedControlType") == "tab item");
        var tab = !hasTabs ? FieldValue.Of("") : selectedTab is null ? FieldValue.NotObserved : FieldValue.Of(selectedTab);
        return new(FieldValue.Of(title is null ? "" : A(title, "Name") ?? ""), FieldValue.Of(back ? "true" : "false"), tab, FieldValue.NotObserved);
    }

    /// <summary>The Windows tab items to read <c>SelectionItem.IsSelected</c> from, when the source shows tabs.</summary>
    public static bool WindowsHasTabs(string xml) =>
        XDocument.Parse(xml).Descendants().Any(e => A(e, "AutomationId") == "navViewItem" && A(e, "LocalizedControlType") == "tab item");

    public const string WindowsTabItemId = "navViewItem";

    /// <summary>MAUI on Android: the navigation layout's app bar (<c>navigationlayout_appbar</c>) holds the toolbar, whose
    /// TextView is the title and whose "Navigate up" ImageButton is the back affordance; tabs are the items of
    /// <c>navigationlayout_toptabs</c> (TabbedPage) or <c>navigationlayout_bottomtabs</c> (Shell), the selected one named by
    /// its <c>content-desc</c>. A modal replaces the window's content with no trace of its depth: not observed.</summary>
    static Fields Android(XDocument doc)
    {
        var all = doc.Descendants().ToList();
        XElement? ById(string name) => all.FirstOrDefault(e => (A(e, "resource-id") ?? "").EndsWith(":id/" + name, StringComparison.Ordinal));
        static bool Is(XElement e, string cls) => (A(e, "class") ?? "").EndsWith(cls, StringComparison.Ordinal);
        var toolbar = ById("navigationlayout_appbar")?.Elements().FirstOrDefault();
        var title = toolbar?.Elements().FirstOrDefault(e => Is(e, "TextView")) is { } t ? A(t, "text") ?? "" : "";
        var back = toolbar?.Elements().Any(e => Is(e, "ImageButton") && A(e, "content-desc") == "Navigate up" && A(e, "displayed") != "false") == true;
        var tab = new[] { "navigationlayout_toptabs", "navigationlayout_bottomtabs" }.Select(ById).OfType<XElement>()
            .SelectMany(t => t.Descendants()).FirstOrDefault(e => A(e, "selected") == "true" && !string.IsNullOrEmpty(A(e, "content-desc")));
        return new(FieldValue.Of(title), FieldValue.Of(back ? "true" : "false"), FieldValue.Of(tab is null ? "" : A(tab, "content-desc")), FieldValue.NotObserved);
    }

    /// <summary>UIKit through XCUITest (and Mac2): the visible navigation bar's title text and its <c>BackButton</c>; the
    /// tab bar's selected button (<c>value="1"</c>, or <c>selected</c>) by its label. A modal has neither bar and no
    /// trace of its depth: not observed.</summary>
    static Fields Apple(XDocument doc, string idAttribute)
    {
        var all = doc.Descendants().ToList();
        static bool Is(XElement e, string type) => e.Name.LocalName == type || A(e, "type") == type;
        static bool Visible(XElement e) => A(e, "visible") != "false";
        var bar = all.FirstOrDefault(e => Is(e, "XCUIElementTypeNavigationBar") && Visible(e));
        var titleText = bar?.Elements().FirstOrDefault(e => Is(e, "XCUIElementTypeStaticText"));
        var title = bar is null ? "" : titleText is not null ? A(titleText, "label") ?? "" : A(bar, idAttribute) ?? A(bar, "label") ?? "";
        var back = bar?.Descendants().Any(e => Is(e, "XCUIElementTypeButton") && A(e, idAttribute) == "BackButton" && Visible(e)) == true;
        var tab = all.Where(e => Is(e, "XCUIElementTypeTabBar") && Visible(e)).SelectMany(t => t.Descendants())
            .FirstOrDefault(e => Is(e, "XCUIElementTypeButton") && (A(e, "value") == "1" || A(e, "selected") == "true"));
        return new(FieldValue.Of(title), FieldValue.Of(back ? "true" : "false"), FieldValue.Of(tab is null ? "" : A(tab, "label") ?? ""), FieldValue.NotObserved);
    }
}
