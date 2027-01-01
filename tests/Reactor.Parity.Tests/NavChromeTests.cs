namespace Microsoft.UI.Reactor.Parity.Tests;

/// <summary>PO4's chrome fields (V-10) on recorded Windows sources from the fixture's nav flow (run 53173525539): the
/// original at level 1 against NC-nav-back's and NC-nav-modal's ports at the same checkpoint.</summary>
public class NavChromeTests
{
    static string Data(string name) => global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(AppContext.BaseDirectory, "TestData", name));

    [Fact]
    public void Windows_PushedPage_HasTitleBackAndTab()
    {
        var f = NavChrome.Read(PlatformKind.Windows, Data("windows-nav-level1.xml"), selectedTab: "Nav");
        Assert.Equal("Level 1", f.Title.Value);
        Assert.Equal("true", f.Back.Value);
        Assert.Equal("Nav", f.Tab.Value);
        Assert.False(f.Modal.IsObserved);
    }

    [Fact]
    public void Windows_StackRoot_HasNoBack()
    {
        var f = NavChrome.Read(PlatformKind.Windows, Data("windows-nav-root.xml"), selectedTab: "Nav");
        Assert.Equal("Nav", f.Title.Value);
        Assert.Equal("false", f.Back.Value);
    }

    [Fact]
    public void Windows_NoBackMutant_DiffersOnBackOnly()
    {
        var original = NavChrome.Read(PlatformKind.Windows, Data("windows-nav-level1.xml"), "Nav");
        var port = NavChrome.Read(PlatformKind.Windows, Data("windows-nav-level1-noback.xml"), "Nav");
        Assert.Equal(original.Title, port.Title);
        Assert.Equal(original.Tab, port.Tab);
        Assert.Equal("false", port.Back.Value);
    }

    [Fact]
    public void Windows_ModalPush_LosesTitleBackAndTabs()
    {
        var xml = Data("windows-nav-level1-modal.xml");
        Assert.False(NavChrome.WindowsHasTabs(xml));
        var f = NavChrome.Read(PlatformKind.Windows, xml, selectedTab: null);
        Assert.Equal("", f.Title.Value);
        Assert.Equal("false", f.Back.Value);
        Assert.Equal("", f.Tab.Value);
    }

    [Fact]
    public void Windows_TabsWithoutTheSelectionRead_AreNotObserved() =>
        Assert.False(NavChrome.Read(PlatformKind.Windows, Data("windows-nav-level1.xml"), selectedTab: null).Tab.IsObserved);

    [Fact]
    public void Android_PushedPage_HasTitleBackAndTab()
    {
        var f = NavChrome.Read(PlatformKind.Android, Data("android-nav-level1.xml"));
        Assert.Equal(("Level 1", "true", "Nav"), (f.Title.Value, f.Back.Value, f.Tab.Value));
        Assert.False(f.Modal.IsObserved);
    }

    [Fact] // NC-nav-back (run 53173525539, where it survived with pages alone): only back differs
    public void Android_NoBackMutant_DiffersOnBackOnly()
    {
        var original = NavChrome.Read(PlatformKind.Android, Data("android-nav-level1.xml"));
        var port = NavChrome.Read(PlatformKind.Android, Data("android-nav-level1-noback.xml"));
        Assert.Equal((original.Title, original.Tab), (port.Title, port.Tab));
        Assert.Equal("false", port.Back.Value);
    }

    [Fact]
    public void Android_ModalPush_LosesTheAppBarAndTabs()
    {
        var f = NavChrome.Read(PlatformKind.Android, Data("android-nav-level1-modal.xml"));
        Assert.Equal(("", "false", ""), (f.Title.Value, f.Back.Value, f.Tab.Value));
    }

    [Fact] // Shell's bottom navigation (WeatherTwentyOne, run 53176329519)
    public void Android_ShellBottomTabs_NameTheSelectedTab()
    {
        var f = NavChrome.Read(PlatformKind.Android, Data("android-w21-home.xml"));
        Assert.Equal(("St. Louis, Missouri USA", "false", "Home"), (f.Title.Value, f.Back.Value, f.Tab.Value));
    }

    [Fact] // iOS (run 53176349380): the navigation bar's title and BackButton, the tab bar's selected button
    public void Ios_PushedPage_HasTitleBackAndTab()
    {
        var f = NavChrome.Read(PlatformKind.Ios, Data("ios-nav-level1.xml"));
        Assert.Equal(("Level 1", "true", "Nav"), (f.Title.Value, f.Back.Value, f.Tab.Value));
        Assert.False(f.Modal.IsObserved);
    }

    [Fact]
    public void Ios_NoBackMutant_DiffersOnBackOnly()
    {
        var original = NavChrome.Read(PlatformKind.Ios, Data("ios-nav-level1.xml"));
        var port = NavChrome.Read(PlatformKind.Ios, Data("ios-nav-level1-noback.xml"));
        Assert.Equal((original.Title, original.Tab), (port.Title, port.Tab));
        Assert.Equal("false", port.Back.Value);
    }

    [Fact]
    public void Ios_ModalPush_LosesTheBars()
    {
        var f = NavChrome.Read(PlatformKind.Ios, Data("ios-nav-level1-modal.xml"));
        Assert.Equal(("", "false", ""), (f.Title.Value, f.Back.Value, f.Tab.Value));
    }

    [Fact] // PO7 on Windows (rev 3.0): the focused manifest element, "" when focus sits outside the manifest; a port whose
           // launch focus lands on a manifest control differs. Mutant: HasKeyboardfocus ignored.
    public void Windows_FocusedIdIsTheManifestElementWithKeyboardFocus()
    {
        var m = ManifestFile.Parse("""{"pages":{"p":[{"id":"fx_push2","type":"Button"},{"id":"fx_page_nav1","type":"ContentPage"}]}}""");
        var xml = Data("windows-nav-level1.xml");
        Assert.Equal("", m.FocusedId(PlatformKind.Windows, SourceParser.Parse(PlatformKind.Windows, xml)).Value);
        var focusedPush = xml.Replace("HasKeyboardfocus=\"True\"", "HasKeyboardfocus=\"False\"")
            .Replace("AutomationId=\"fx_push2\" ClassName=\"Button\" FrameworkId=\"XAML\" HasKeyboardfocus=\"False\"", "AutomationId=\"fx_push2\" ClassName=\"Button\" FrameworkId=\"XAML\" HasKeyboardfocus=\"True\"");
        Assert.Equal("fx_push2", m.FocusedId(PlatformKind.Windows, SourceParser.Parse(PlatformKind.Windows, focusedPush)).Value);
        Assert.False(m.FocusedId(PlatformKind.Ios, SourceParser.Parse(PlatformKind.Windows, xml)).IsObserved);
    }
}
