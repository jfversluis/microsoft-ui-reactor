namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 PA2/PA3: patch-check's own fixture patches. Each smuggling patch must fail; each allowed form must pass and
// land in the manifest as `added`, next to the grandfathered `existing` ids (PI1).
public class PatchCheckTests
{
    static readonly PatchRules Rules = new("calc", new HashSet<string> { "Name" });

    const string Xaml = """
        <ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui" AutomationId="calc_page">
            <VerticalStackLayout>
                <Label Text="0" FontSize="32" />
                <Button Text="C"
                        Clicked="OnClear" />
                <Entry AutomationId="LegacyEntry" />
                <CollectionView>
                    <CollectionView.ItemTemplate>
                        <DataTemplate>
                            <Label Text="{Binding Name}" />
                        </DataTemplate>
                    </CollectionView.ItemTemplate>
                </CollectionView>
            </VerticalStackLayout>
        </ContentPage>
        """;

    static PatchFileResult X(string patched) => PatchCheck.Check("MainPage.xaml", Xaml, patched, Rules);

    [Fact]
    public void AllowedXamlInsertionsPassAndJoinTheExistingIds()
    {
        var r = X(Xaml
            .Replace("<Label Text=\"0\" FontSize=\"32\" />", "<Label Text=\"0\" AutomationId=\"calc_display\" FontSize=\"32\" />")
            .Replace("<Button Text=\"C\"\n", "<Button Text=\"C\"\n                        AutomationId=\"calc_clear\"\n")
            .Replace("<Label Text=\"{Binding Name}\" />", "<Label Text=\"{Binding Name}\" AutomationId=\"{Binding Name, StringFormat='calc_item_{0}'}\" />"));
        Assert.Empty(r.Violations);
        Assert.Equal(["calc_page:existing", "calc_display:added", "calc_clear:added", "LegacyEntry:existing", "calc_item_{0}:added"],
            r.Ids.Select(m => $"{m.Id}:{m.Origin.ToString().ToLowerInvariant()}"));
        Assert.All(r.Ids, m => Assert.Equal("calc_page", m.Page));
        Assert.Equal(ItemRule.BoundKey, r.Ids.Single(m => m.Id == "calc_item_{0}").Rule);
    }

    [Theory] // each mutant patch must fail
    [InlineData("smuggled Margin", "<Label Text=\"0\" FontSize=\"32\" />", "<Label Text=\"0\" AutomationId=\"calc_display\" FontSize=\"32\" Margin=\"4\" />")]
    [InlineData("whitespace change", "<Label Text=\"0\" FontSize=\"32\" />", "<Label Text=\"0\"  AutomationId=\"calc_display\" FontSize=\"32\"/>")]
    [InlineData("reflowed start tag", "<Button Text=\"C\"\n                Clicked=\"OnClear\" />", "<Button Text=\"C\" AutomationId=\"calc_clear\" Clicked=\"OnClear\" />")]
    [InlineData("computed id", "<Label Text=\"0\" FontSize=\"32\" />", "<Label Text=\"0\" AutomationId=\"{x:Static local:Ids.Display}\" FontSize=\"32\" />")]
    [InlineData("non-allowlisted key", "<Label Text=\"{Binding Name}\" />", "<Label Text=\"{Binding Name}\" AutomationId=\"{Binding Index, StringFormat='calc_item_{0}'}\" />")]
    [InlineData("bad prefix", "<Label Text=\"0\" FontSize=\"32\" />", "<Label Text=\"0\" AutomationId=\"display\" FontSize=\"32\" />")]
    [InlineData("existing id renamed", "<Entry AutomationId=\"LegacyEntry\" />", "<Entry AutomationId=\"calc_entry\" />")]
    [InlineData("line removed", "        <Label Text=\"0\" FontSize=\"32\" />\n", "")]
    public void SmugglingXamlPatchesFail(string what, string from, string to)
    {
        Assert.Contains(from, Xaml);
        Assert.NotEmpty(X(Xaml.Replace(from, to)).Violations);
        _ = what;
    }

    const string Cs = """
        class MainPage : ContentPage
        {
            public MainPage()
            {
                var label = new Label { Text = "0", FontSize = 32 };
                var button = new Button
                {
                    Text = "C",
                };
                Content = new VerticalStackLayout { Children = { label, button } };
            }
        }
        """;

    static PatchFileResult C(string patched) => PatchCheck.Check("MainPage.cs", Cs, patched, Rules);

    [Fact]
    public void AllowedCsInsertionsPass()
    {
        var r = C(Cs
            .Replace("new Label { Text = \"0\", FontSize = 32 };", "new Label { Text = \"0\", FontSize = 32, AutomationId = \"calc_display\" };")
            .Replace("            Text = \"C\",\n", "            Text = \"C\",\n            AutomationId = \"calc_clear\",\n"));
        Assert.Empty(r.Violations);
        Assert.Equal(["calc_display", "calc_clear"], r.Ids.Select(m => m.Id));
        Assert.Equal(["Label", "Button"], r.Ids.Select(m => m.ElementType));

        var statement = C(Cs.Replace("var label = new Label { Text = \"0\", FontSize = 32 };\n",
            "var label = new Label { Text = \"0\", FontSize = 32 };\n        label.AutomationId = \"calc_display\";\n"));
        Assert.Empty(statement.Violations);
        Assert.Equal("Label", statement.Ids.Single().ElementType);
    }

    [Theory]
    [InlineData("smuggled member", "FontSize = 32 };", "FontSize = 32, AutomationId = \"calc_display\", Margin = 4 };")]
    [InlineData("computed id", "FontSize = 32 };", "FontSize = 32, AutomationId = \"calc_\" + \"display\" };")]
    [InlineData("whitespace change", "FontSize = 32 };", "FontSize = 32,AutomationId = \"calc_display\"  };")]
    [InlineData("statement not after creation", "Content = new VerticalStackLayout", "label.AutomationId = \"calc_display\";\n        Content = new VerticalStackLayout")]
    [InlineData("bad prefix", "FontSize = 32 };", "FontSize = 32, AutomationId = \"display\" };")]
    public void SmugglingCsPatchesFail(string what, string from, string to)
    {
        Assert.Contains(from, Cs);
        Assert.NotEmpty(C(Cs.Replace(from, to)).Violations);
        _ = what;
    }

    [Fact] // PI4.1's C# form: allowlisted key passes; another key, or a computed format, fails
    public void CsBoundKeysFollowTheAllowlist()
    {
        const string original = """
            class P
            {
                View Make()
                {
                    var label = new Label();
                    label.SetBinding(Label.TextProperty, "Name");
                    return label;
                }
            }
            """;
        string With(string statement) => original.Replace("    return label;", $"    {statement}\n        return label;");
        var ok = PatchCheck.Check("P.cs", original, With("label.SetBinding(Element.AutomationIdProperty, new Binding(nameof(Item.Name), stringFormat: \"calc_item_{0}\"));"), Rules);
        Assert.Empty(ok.Violations);
        Assert.Equal((ItemRule.BoundKey, "Name", "calc_item_{0}"), (ok.Ids.Single().Rule, ok.Ids.Single().KeyPath, ok.Ids.Single().Id));
        Assert.NotEmpty(PatchCheck.Check("P.cs", original, With("label.SetBinding(Element.AutomationIdProperty, new Binding(\"Index\", stringFormat: \"calc_item_{0}\"));"), Rules).Violations);
        Assert.NotEmpty(PatchCheck.Check("P.cs", original, With("label.SetBinding(Element.AutomationIdProperty, new Binding(\"Name\", stringFormat: Prefix + \"{0}\"));"), Rules).Violations);
    }
}
