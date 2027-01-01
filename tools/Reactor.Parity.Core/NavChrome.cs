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
            PlatformKind.Ios => Apple(doc, "type", "XCUIElementType"),
            PlatformKind.MacCatalyst => Apple(doc, "elementType", null),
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

    static Fields Android(XDocument doc) => None;

    static Fields Apple(XDocument doc, string typeAttribute, string? prefix) => None;
}
