namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 §5.4 "Manifest and identity" (PI1–PI3, PI7), on the probe's recorded sources (§2: CI-3, CI-5).
public class IdentityTests
{
    const string ProbePackage = "com.microsoft.reactor.parityprobe";

    static string Data(string name) => File.ReadAllText(global::System.IO.Path.Combine(AppContext.BaseDirectory, "TestData", name));

    static readonly string[] ProbeIds =
        [.. new[] { "x", "rd", "rc" }.SelectMany(p => new[] { "label", "button", "count", "entry", "switch", "check", "slider", "disabled" }.Select(c => $"{p}_{c}"))];

    static ObservabilityMatrix All(PlatformKind p, IEnumerable<SourceNode> nodes)
    {
        var m = new ObservabilityMatrix();
        foreach (var n in nodes) foreach (var f in Enum.GetValues<Field>()) m.Observe(p, n.NativeRole, f);
        return m;
    }

    [Theory] // mutants: a filter that admits chrome ids; Android's prefix kept
    [InlineData(PlatformKind.Ios, "ios-probe.xml")]
    [InlineData(PlatformKind.Android, "android-probe.xml")]
    [InlineData(PlatformKind.MacCatalyst, "mac-probe.xml")]
    [InlineData(PlatformKind.Windows, "windows-probe.xml")]
    public void TheManifestFiltersARecordedSourceToExactlyItsIds(PlatformKind platform, string file)
    {
        var nodes = SourceParser.Parse(platform, Data(file), ProbePackage);
        Assert.Contains(nodes, n => n.Id is not null && !ProbeIds.Contains(n.Id) || n.Id is null); // the source has more than the manifest
        var (elements, ambiguous, impostors) = SourceParser.Records(platform, nodes, ProbeIds, All(platform, nodes),
            platform == PlatformKind.Ios ? ProbeIds.ToHashSet() : null);
        Assert.Equal(ProbeIds.Order(), elements.Keys.Order());
        Assert.Empty(ambiguous);
        Assert.Empty(impostors);
    }

    [Fact]
    public void ChromeIdsInARecordedSourceAreReportedNotCompared()
    {
        var nodes = SourceParser.Parse(PlatformKind.Windows, Data("windows-probe-second.xml"));
        Assert.Contains(nodes, n => n.Id == "NavigationViewBackButton");
        var (elements, _, _) = SourceParser.Records(PlatformKind.Windows, nodes, ["x_second", "x_page2"], All(PlatformKind.Windows, nodes));
        Assert.DoesNotContain("NavigationViewBackButton", elements.Keys);
        Assert.Contains("x_second", elements.Keys);
    }

    [Fact] // mutant: Android ids kept with their package prefix, or another package's ids admitted
    public void AndroidIdsAreNormalized()
    {
        Assert.Equal("x_label", Ids.NormalizeAndroid("com.app:id/x_label", "com.app"));
        Assert.Null(Ids.NormalizeAndroid("android:id/content", "com.app"));
        Assert.Null(Ids.NormalizeAndroid("x_label", "com.app"));
        Assert.Null(Ids.NormalizeAndroid("com.app:id/", "com.app"));
    }

    [Fact] // D9 on recorded data: the direct entry's hint="" against the XAML entry's absent hint is a difference (Y6)
    public void RecordedAndroidHintDifferenceIsCaught()
    {
        var nodes = SourceParser.Parse(PlatformKind.Android, Data("android-probe.xml"), ProbePackage);
        var m = All(PlatformKind.Android, nodes);
        var (els, _, _) = SourceParser.Records(PlatformKind.Android, nodes, ["x_entry", "rd_entry"], m);
        Assert.False(els["x_entry"][Field.A11yHint].Value is not null);
        Assert.Equal("", els["rd_entry"][Field.A11yHint].Value);
    }

    [Fact] // mutant: a fallback `name` accepted as the id (T3's sole-fallback case)
    public void IosLabelFallbackIsAnImpostorWhenTheAuthenticSetLacksIt()
    {
        const string xml = """<AppiumAUT><XCUIElementTypeApplication><XCUIElementTypeStaticText type="XCUIElementTypeStaticText" name="fx_sole" label="fx_sole" value="fx_sole"/></XCUIElementTypeApplication></AppiumAUT>""";
        var nodes = SourceParser.Parse(PlatformKind.Ios, xml);
        var (els, amb, impostors) = SourceParser.Records(PlatformKind.Ios, nodes, ["fx_sole"], All(PlatformKind.Ios, nodes), authentic: new HashSet<string>());
        Assert.Empty(els);
        Assert.Empty(amb);
        Assert.Equal(["fx_sole"], impostors);
    }

    [Fact] // PI2's conservative rule when no identifier route works
    public void IosNameEqualToItsLabelIsAmbiguousWithoutAnAuthenticSet()
    {
        const string xml = """<AppiumAUT><XCUIElementTypeStaticText type="XCUIElementTypeStaticText" name="fx_sole" label="fx_sole"/><XCUIElementTypeButton type="XCUIElementTypeButton" name="fx_ok" label="OK"/></AppiumAUT>""";
        var nodes = SourceParser.Parse(PlatformKind.Ios, xml);
        var (els, amb, _) = SourceParser.Records(PlatformKind.Ios, nodes, ["fx_sole", "fx_ok"], All(PlatformKind.Ios, nodes));
        Assert.Equal(["fx_sole"], amb);
        Assert.Equal(["fx_ok"], els.Keys);
    }

    [Fact] // PI3: duplicates are ambiguous
    public void DuplicateIdsAreAmbiguous()
    {
        const string xml = """<hierarchy><android.widget.TextView class="android.widget.TextView" resource-id="com.app:id/fx_a" text="1"/><android.widget.TextView class="android.widget.TextView" resource-id="com.app:id/fx_a" text="2"/></hierarchy>""";
        var nodes = SourceParser.Parse(PlatformKind.Android, xml, "com.app");
        var (els, amb, _) = SourceParser.Records(PlatformKind.Android, nodes, ["fx_a"], All(PlatformKind.Android, nodes));
        Assert.Empty(els);
        Assert.Equal(["fx_a"], amb);
    }

    [Fact] // T1: with nothing observed, every field but the role is NotObserved (never compared as null); the role is the
           // source's own element type (PO5)
    public void AnEmptyMatrixObservesOnlyTheRole()
    {
        var nodes = SourceParser.Parse(PlatformKind.MacCatalyst, Data("mac-probe.xml"));
        var (els, _, _) = SourceParser.Records(PlatformKind.MacCatalyst, nodes, ["x_switch"], ObservabilityMatrix.Empty);
        Assert.All(Enum.GetValues<Field>().Where(f => f != Field.Role), f => Assert.False(els["x_switch"][f].IsObserved));
        Assert.Equal(nodes.Single(n => n.Id == "x_switch").NativeRole, els["x_switch"][Field.Role].Value);
    }

    [Fact] // NC-role on the fixture's recorded Windows source (fx_button replaced by a Label with the same id, run
           // 53173525539, where it survived because no role was ever observed): the role oracle fails, and only it —
           // the fields a text role doesn't observe aren't reported as harness errors. Mutant: no role in the record.
    public void AReplacedRoleFailsTheRoleOracleAlone()
    {
        var xml = Data("windows-fixture-initial.xml");
        var button = System.Text.RegularExpressions.Regex.Match(xml, "<Button [^>]*AutomationId=\"fx_button\"[^>]*>").Value;
        Assert.NotEmpty(button);
        var asLabel = xml.Replace(button, button.Replace("<Button ", "<Text ").Replace("LocalizedControlType=\"button\"", "LocalizedControlType=\"text\""));
        var m = All(PlatformKind.Windows, SourceParser.Parse(PlatformKind.Windows, xml));
        Observation Obs(string source)
        {
            var (els, amb, _) = SourceParser.Records(PlatformKind.Windows, SourceParser.Parse(PlatformKind.Windows, source), ["fx_button"], m);
            return new Observation("initial", NavSignature.Unobserved, FieldValue.NotObserved, els, amb);
        }
        var r = ObservationComparer.Compare(Obs(xml), Obs(asLabel), ["fx_button"]);
        var d = Assert.Single(r.Differences);
        Assert.Equal((Oracle.Role, "button", "text"), (d.Oracle, d.Original, d.Port));
    }

    [Fact] // a read-route cell takes the supplementary read (PO1); a missing read is a harness error, never a gap (PO3).
           // Mutants: reads ignored; a missing read left NotObserved.
    public void ReadRoutesTakeTheSupplementaryRead()
    {
        var nodes = SourceParser.Parse(PlatformKind.Windows, Data("windows-probe.xml"));
        var m = new ObservabilityMatrix().Observe(PlatformKind.Windows, "toggle switch", Field.Checked, Route.W3cSelected);
        var supp = new Dictionary<string, IReadOnlyDictionary<Field, string?>> { ["x_switch"] = new Dictionary<Field, string?> { [Field.Checked] = "True" } };
        var (els, _, _) = SourceParser.Records(PlatformKind.Windows, nodes, ["x_switch"], m, supplementary: supp);
        Assert.Equal("True", els["x_switch"][Field.Checked].Value);
        var (missing, _, _) = SourceParser.Records(PlatformKind.Windows, nodes, ["x_switch"], m);
        Assert.True(missing["x_switch"][Field.Checked].IsObserved);
        Assert.Equal("!read-missing", missing["x_switch"][Field.Checked].Value);
    }

    [Fact] // the matrix round-trips through observability.json; a read route without its attribute is rejected
    public void TheMatrixIsData()
    {
        var m = new ObservabilityMatrix().Observe(PlatformKind.Windows, "slider", Field.Range, Route.Read, "LegacyValue").Observe(PlatformKind.Ios, "XCUIElementTypeSwitch", Field.Checked);
        var back = ObservabilityMatrix.Load(m.Save());
        Assert.Equal(Route.Read, back.Cell(PlatformKind.Windows, "slider", Field.Range)!.Route);
        Assert.Equal("LegacyValue", back.Reads(PlatformKind.Windows, "slider").Single().Attribute);
        Assert.True(back.IsObserved(PlatformKind.Ios, "XCUIElementTypeSwitch", Field.Checked));
        Assert.Throws<InvalidDataException>(() => ObservabilityMatrix.Load("[{\"platform\":\"windows\",\"role\":\"slider\",\"field\":\"range\",\"route\":\"read\"}]"));
    }

    [Theory]
    [InlineData("calc_7", true)]
    [InlineData("w21_fav_seattle", true)]
    [InlineData("Calc_7", false)]
    [InlineData("calc", false)]
    [InlineData("7_calc", false)]
    public void TheAddedIdAlphabet(string id, bool valid) => Assert.Equal(valid, Ids.IsValidAddedId(id));

    [Fact]
    public void KeysAreSanitizedTheSameWayForBothApps() => Assert.Equal("new_york__ny_", Ids.SanitizeKey("New York (NY)"));

    [Fact] // V-4 route 2 on the recorded hosted-iOS JSON source: genuine ids only; the label-collision and sole-fallback
           // impostors (rawIdentifier null) are not authentic. Mutant: name used instead of rawIdentifier.
    public void IosJsonSourceSeparatesGenuineIdsFromLabelFallbacks()
    {
        var json = global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(AppContext.BaseDirectory, "TestData", "ios-identity.source.json"));
        var ids = IosIdentity.AuthenticIds(json);
        Assert.Equal(1, ids["fx_genuine"]);
        Assert.False(ids.ContainsKey("fx_sole"));
        Assert.Contains("fx_page_identity", ids.Keys);
    }

    [Fact] // the committed matrix loads, and every read route names its attribute
    public void TheCommittedMatrixLoads()
    {
        var dir = new global::System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !global::System.IO.File.Exists(global::System.IO.Path.Combine(dir.FullName, "parity", "observability.json"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var m = ObservabilityMatrix.Load(global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(dir!.FullName, "parity", "observability.json")));
        Assert.True(m.IsObserved(PlatformKind.Ios, "XCUIElementTypeSwitch", Field.Checked));
        Assert.Equal("LegacyValue", m.Cell(PlatformKind.Windows, "slider", Field.Range)!.Attribute);
        Assert.Equal("checked", m.Cell(PlatformKind.Android, "android.widget.RadioButton", Field.Selected)!.Attribute);
    }

    [Fact] // PI3a on the recorded hosted-Windows source: fx_stepper exists only as fx_stepperMinus / fx_stepperPlus.
           // Mutants: no derivation (missing id); derived from one button; derived on other platforms.
    public void WindowsStepperIdIsDerivedFromItsButtons()
    {
        var xml = Data("windows-fixture-initial.xml");
        var nodes = SourceParser.Parse(PlatformKind.Windows, xml);
        Assert.DoesNotContain(nodes, n => n.Id == "fx_stepper");
        var m = new ObservabilityMatrix().Observe(PlatformKind.Windows, "stepper", Field.Enabled);
        var (els, _, _) = SourceParser.Records(PlatformKind.Windows, nodes, ["fx_stepper"], m);
        Assert.Equal("True", els["fx_stepper"][Field.Enabled].Value);
        var oneButton = nodes.Where(n => n.Id != "fx_stepperPlus").ToList();
        Assert.False(SourceParser.Records(PlatformKind.Windows, oneButton, ["fx_stepper"], m).Elements.ContainsKey("fx_stepper"));
        Assert.Same(nodes, SourceParser.WithDerivedIds(PlatformKind.Android, nodes, new HashSet<string> { "fx_stepper" }));
    }

    [Fact] // recorded hosted-iOS identity page (run 49200932607): fx_genuine has a genuine element and a label-fallback
           // impostor; with route 2's authentic set the genuine one is the element and the impostor is reported; the
           // sole fallback (fx_sole) is missing. Mutants: fallbacks kept (ambiguous); authenticity ignored (fx_sole found).
    public void IosAuthenticSetPicksTheGenuineElementAmongFallbacks()
    {
        var nodes = SourceParser.Parse(PlatformKind.Ios, Data("ios-identity.xml"));
        var authentic = IosIdentity.AuthenticIds(Data("ios-identity.source.json")).Keys.ToHashSet();
        var m = new ObservabilityMatrix().Observe(PlatformKind.Ios, "XCUIElementTypeStaticText", Field.Text);
        var (els, ambiguous, impostors) = SourceParser.Records(PlatformKind.Ios, nodes, ["fx_genuine", "fx_sole"], m, authentic);
        Assert.Equal("Genuine", els["fx_genuine"][Field.Text].Value);
        Assert.Empty(ambiguous);
        Assert.False(els.ContainsKey("fx_sole"));
        Assert.Equal(["fx_genuine", "fx_sole"], impostors.Order());
    }
}

// Spec 909 rev 2.6 PI1a: page-type ids are navigation subjects.
public class PageIdTests
{
    const string Manifest = """
        {"pages":{
          "calc_page":[{"id":"calc_page","type":"ContentPage"},{"id":"calc_7","type":"Button"},{"id":"calc_{0}","type":"Label","rule":"boundKey"}],
          "fx_page_identity":[{"id":"fx_page_identity","type":"new()"},{"id":"fx_genuine","type":"Label"}],
          "XamlRoot":[{"id":"fx_tabs","type":"TabbedPage"}]}}
        """;

    [Fact] // a page's own id (even with an unresolved C# type) and any *Page type are pages; templates are neither
    public void PageIdsAreSeparatedFromElements()
    {
        var m = ManifestFile.Parse(Manifest);
        Assert.Equal(["calc_7", "fx_genuine"], m.Elements.Order());
        Assert.Equal(["calc_page", "fx_page_identity", "fx_tabs"], m.Pages.Order());
    }

    static readonly ManifestFile TwoPages = ManifestFile.Parse("""{"pages":{"fx_page_identity":[{"id":"fx_page_identity","type":"new()"},{"id":"fx_genuine","type":"Label"}],"fx_page_fields":[{"id":"fx_page_fields","type":"ContentPage"}]}}""");

    static IReadOnlyList<SourceNode> IosIdentity() => SourceParser.Parse(PlatformKind.Ios,
        global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(AppContext.BaseDirectory, "TestData", "ios-identity.xml")));

    static Observation Obs(NavSignature nav) => new("identity", nav, FieldValue.NotObserved, new Dictionary<string, ElementRecord>(), []);

    static NavSignature Nav(ManifestFile m, IReadOnlyList<SourceNode> nodes) =>
        NavSignature.Unobserved with { Pages = m.PagesPresent(nodes), Tabs = m.TabIdsPresent(nodes) };

    [Fact] // S1 (rev 3.0), the recorded iOS identity page: a page id appears as the content page and as its tab-bar item;
           // pages is the content page only, tabs the tab bar's ids. Mutant: tab aliases counted as pages.
    public void PagesAreTheContentPageAndTabsTheTabBar()
    {
        var nodes = IosIdentity();
        Assert.Equal(2, nodes.Count(n => n.Id == "fx_page_identity"));
        Assert.Equal("fx_page_identity", TwoPages.PagesPresent(nodes).Value);
        Assert.Equal("fx_page_fields,fx_page_identity", TwoPages.TabIdsPresent(nodes).Value);
    }

    [Fact] // S1's control: the content page's id removed while its tab-bar alias stays must fail navigation (pages), and
           // a page id gone from both fails too. Mutant: PagesPresent counting the alias (the content removal passes).
    public void RemovingOnlyTheContentPageIdFailsNavigation()
    {
        var nodes = IosIdentity();
        var contentOnlyRemoved = nodes.Select(n => n.Id == "fx_page_identity" && !n.Attributes.ContainsKey(SourceParser.InTabBar) ? n with { Id = null } : n).ToList();
        Assert.Contains(contentOnlyRemoved, n => n.Id == "fx_page_identity"); // the alias is still there
        Assert.True(ObservationComparer.Compare(Obs(Nav(TwoPages, nodes)), Obs(Nav(TwoPages, nodes)), TwoPages.Elements).Passed(Oracle.Navigation));
        var r = ObservationComparer.Compare(Obs(Nav(TwoPages, nodes)), Obs(Nav(TwoPages, contentOnlyRemoved)), TwoPages.Elements);
        var d = Assert.Single(r.Differences);
        Assert.Equal(("pages", "fx_page_identity", ""), (d.Field, d.Original, d.Port));
        var bothRemoved = nodes.Where(n => n.Id != "fx_page_identity").ToList();
        Assert.Equal(["pages", "tabs"], ObservationComparer.Compare(Obs(Nav(TwoPages, nodes)), Obs(Nav(TwoPages, bothRemoved)), TwoPages.Elements).Differences.Select(x => x.Field).Order());
    }

    [Fact] // S1's second control: a page id present only as an iOS label fallback (a text equal to the id) is rejected,
           // with or without the JSON source's identifier set. Mutant: label fallbacks counted.
    public void ASoleLabelFallbackIsNotAPage()
    {
        var nodes = IosIdentity().Where(n => n.Id != "fx_page_identity").ToList();
        var fallback = new SourceNode("fx_page_identity", "XCUIElementTypeStaticText",
            new Dictionary<string, string> { ["label"] = "fx_page_identity", [SourceParser.LabelFallback] = "1" });
        Assert.Equal("", TwoPages.PagesPresent([.. nodes, fallback]).Value);
        var xml = "<AppiumAUT><XCUIElementTypeStaticText type=\"XCUIElementTypeStaticText\" name=\"fx_page_identity\" label=\"fx_page_identity\"/></AppiumAUT>";
        Assert.Equal("", TwoPages.PagesPresent(SourceParser.Parse(PlatformKind.Ios, xml)).Value);
        // the identifier set also rejects an id no element genuinely carries
        var genuine = IosIdentity();
        Assert.Equal("", TwoPages.PagesPresent(genuine, authentic: new HashSet<string> { "fx_page_fields" }).Value);
    }
}

// Spec 909 PI4: bound-key items and viewport slots as the oracles see them.
public class TemplateIdTests
{
    static readonly ManifestFile M = ManifestFile.Parse("""
        {"pages":{"p":[{"id":"p","type":"ContentPage"},{"id":"fx_list","type":"CollectionView"},
          {"id":"fx_{0}","type":"view","rule":"boundKey"},{"id":"fx_slot","type":"Label","rule":"viewportSlot"}]}}
        """);

    [Fact] // mutants: slots in document order instead of position; hidden slots named; a manifest id read as an item
    public void SlotsAreNamedByPositionAmongTheVisible()
    {
        const string xml = "<hierarchy>"
            + "<android.widget.TextView resource-id=\"com.x:id/fx_slot\" text=\"B\" bounds=\"[0,300][10,340]\" displayed=\"true\"/>"
            + "<android.widget.TextView resource-id=\"com.x:id/fx_slot\" text=\"A\" bounds=\"[0,100][10,140]\" displayed=\"true\"/>"
            + "<android.widget.TextView resource-id=\"com.x:id/fx_slot\" text=\"Z\" bounds=\"[0,900][10,940]\" displayed=\"false\"/>"
            + "<android.widget.TextView resource-id=\"com.x:id/fx_item_03\" text=\"Item 03\" bounds=\"[0,0][1,1]\"/>"
            + "</hierarchy>";
        var named = M.NameSlots(PlatformKind.Android, SourceParser.Parse(PlatformKind.Android, xml, "com.x"));
        Assert.Equal(["fx_slot@0", "fx_slot@1"], named.Where(n => n.Id?.StartsWith("fx_slot") == true).OrderBy(n => n.Id).Select(n => n.Id));
        Assert.Equal("A", named.Single(n => n.Id == "fx_slot@0").Attributes["text"]);
        Assert.True(M.IsBoundItem("fx_item_03"));
        Assert.False(M.IsBoundItem("fx_list"));
        Assert.Contains("fx_item_03", M.RecordIds(named));
    }

    [Fact] // iOS: a slot's authenticity is its base id's (run 53176349380: every fx_slot@k was dropped as an impostor, so
           // NC-item-reorder survived on iOS). Mutant: the slot's own name looked up in the authentic set.
    public void IosSlotsAreAuthenticByTheirBaseId()
    {
        var xml = global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(AppContext.BaseDirectory, "TestData", "ios-slots.xml"));
        var json = global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(AppContext.BaseDirectory, "TestData", "ios-slots.source.json"));
        var authentic = IosIdentity.AuthenticIds(json).Keys.ToHashSet(StringComparer.Ordinal);
        var nodes = M.NameSlots(PlatformKind.Ios, SourceParser.Parse(PlatformKind.Ios, xml));
        var m = new ObservabilityMatrix().Observe(PlatformKind.Ios, "XCUIElementTypeStaticText", Field.Text);
        var (els, amb, impostors) = SourceParser.Records(PlatformKind.Ios, nodes, M.RecordIds(nodes), m, authentic);
        Assert.Equal(["Slot 1", "Slot 2", "Slot 3"], Enumerable.Range(0, 3).Select(k => els[$"fx_slot@{k}"][Field.Text].Value));
        Assert.DoesNotContain(impostors, i => i.StartsWith("fx_slot", StringComparison.Ordinal));
    }

    [Fact] // PI4.1: raw bound ids with spaces and punctuation are sanitized the same way for both apps
    public void BoundKeysAreSanitized()
    {
        var m = ManifestFile.Parse("""{"pages":{"p":[{"id":"w21_fav_{0}","type":"Border","rule":"boundKey"}]}}""");
        Assert.Equal("w21_fav_st__louis", m.NormalizeBound("w21_fav_St. Louis"));
        Assert.Equal("w21_fav_redmond", m.NormalizeBound("w21_fav_Redmond"));
        Assert.Equal("other", m.NormalizeBound("other"));
        Assert.True(m.IsBoundItem(m.NormalizeBound("w21_fav_Buenos Aires")));
    }
}
