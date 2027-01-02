namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 rev 3.12: A909-1 (PA2b, the seed seam), A909-2 (PI4c, constructor ids), A909-4 (PA2c, baseline changes).
public class SeedSeamTests
{
    const string Board = """
        class Board
        {
            void Shuffle()
            {
                var rng = new Random();
                var other = new Random();
                var s = "new Random()";
            }
        }
        """;

    static readonly PatchRules Rules = new("wp", new HashSet<string>()) { SeedSites = [new("Board.cs", 5)] };
    static PatchFileResult Check(string patched, PatchRules? rules = null) => PatchCheck.Check("Board.cs", Board, patched, rules ?? Rules);

    [Fact] // at the listed site, `new Random()` gains one integer literal: accepted, recorded
    public void ALiteralSeedAtAListedSitePasses()
    {
        var r = Check(Board.Replace("var rng = new Random();", "var rng = new Random(909);"));
        Assert.Empty(r.Violations);
        Assert.Equal([(5, 909)], r.Seeds);
    }

    [Theory] // every other change fails
    [InlineData("an unlisted site", "var other = new Random();", "var other = new Random(909);")]
    [InlineData("a computed seed", "var rng = new Random();", "var rng = new Random(Environment.TickCount);")]
    [InlineData("a second change on the line", "var rng = new Random();", "var rng  = new Random(909);")]
    [InlineData("two arguments", "var rng = new Random();", "var rng = new Random(909, 1);")]
    [InlineData("a string that reads like the site", "var s = \"new Random()\";", "var s = \"new Random(909)\";")]
    public void AnythingElseFails(string what, string from, string to)
    {
        Assert.Contains(from, Board);
        var rules = what.Contains("string") ? Rules with { SeedSites = [new("Board.cs", 7)] } : Rules;
        Assert.NotEmpty(Check(Board.Replace(from, to), rules).Violations);
    }
}

public class ConstructorIdTests
{
    const string Square = """
        class GameSquare : Grid
        {
            public int Index { get; private set; }
            public int Other { get; }
            Label letter;
            Label number;
            public GameSquare(int index, char c, int other)
            {
                Index = index;
                Other = other;
                letter = new Label { Text = c.ToString() };
                Children.Add(letter);
            }
        }
        """;

    static readonly PatchRules Rules = new("wp", new HashSet<string> { "GameSquare.Index" });
    static PatchFileResult Check(string patched, string? original = null) => PatchCheck.Check("GameSquare.cs", original ?? Square, patched, Rules);
    static string After(string anchor, string statement, string? source = null) => (source ?? Square).Replace(anchor + "\n", anchor + "\n        " + statement + "\n");

    [Fact] // the view itself and a member the constructor creates, keyed on the allowlisted Index
    public void ConstructorIdsOnAStableKeyPass()
    {
        var patched = After("Children.Add(letter);", "AutomationId = string.Format(\"wp_tile_{0}\", Index);");
        patched = After("letter = new Label { Text = c.ToString() };", "letter.AutomationId = string.Format(\"wp_tile_{0}_letter\", Index);", patched);
        var r = Check(patched);
        Assert.Empty(r.Violations);
        Assert.Equal([("wp_tile_{0}_letter", "Label"), ("wp_tile_{0}", "GameSquare")], r.Ids.Select(m => (m.Id, m.ElementType)));
        Assert.All(r.Ids, m => Assert.Equal((ItemRule.BoundKey, "GameSquare.Index", IdOrigin.Added), (m.Rule, m.KeyPath, m.Origin)));
        Assert.Empty(Check(After("Index = index;", "this.AutomationId = string.Format(\"wp_tile_{0}\", this.Index);")).Violations);
    }

    [Theory]
    [InlineData("not an allowlisted item key", "Children.Add(letter);", "AutomationId = string.Format(\"wp_tile_{0}\", Other);")]
    [InlineData("before the id", "public GameSquare(int index, char c, int other)\n    {", "AutomationId = string.Format(\"wp_tile_{0}\", Index);")]
    [InlineData("isn't a member the constructor creates", "Children.Add(letter);", "number.AutomationId = string.Format(\"wp_tile_{0}_number\", Index);")]
    [InlineData("lacks the prefix", "Children.Add(letter);", "AutomationId = string.Format(\"tile_{0}\", Index);")]
    [InlineData("lacks the prefix 'wp_'", "Children.Add(letter);", "AutomationId = string.Format(\"wp_tile_{0}_{1}\", Index);")]
    public void AnythingElseFails(string reason, string anchor, string statement)
    {
        Assert.Contains(anchor, Square);
        var v = Check(After(anchor, statement)).Violations;
        Assert.Contains(v, x => x.Contains(reason, StringComparison.Ordinal));
    }

    [Fact] // a key the type assigns again isn't stable; an id outside a constructor isn't PI4c's
    public void AReassignedKeyOrAMethodFails()
    {
        var moving = Square.Replace("    }\n}", "    }\n    public void Move(int to) { Index = to; }\n}");
        Assert.Contains(Check(After("Children.Add(letter);", "AutomationId = string.Format(\"wp_tile_{0}\", Index);", moving), moving).Violations, x => x.Contains("is assigned again"));
        var method = Square.Replace("    }\n}", "    }\n    void Tag()\n    {\n        Children.Clear();\n    }\n}");
        Assert.Contains(Check(After("Children.Clear();", "AutomationId = string.Format(\"wp_tile_{0}\", Index);", method), method).Violations, x => x.Contains("outside a constructor"));
    }
}

public class BaselineChangeTests
{
    const string Csproj = """
        <Project Sdk="Microsoft.NET.Sdk">
          <ItemGroup>
            <PackageReference Include="Syncfusion.Maui.Toolkit" Version="1.0.12" />
            <PackageReference Include="CommunityToolkit.Mvvm" Version="8.2.2" />
          </ItemGroup>
        </Project>
        """;

    static readonly BaselineChange Bump = new("syncfusion-1.0.13", "package", "the Android launch crash on the fork's toolchain", "syncfusion/maui-toolkit#436",
        Package: "Syncfusion.Maui.Toolkit", From: "1.0.12", To: "1.0.13");

    static Dictionary<string, (string?, string?)> Changed(params (string File, string? Original, string? Patched)[] files) =>
        files.ToDictionary(f => f.File, f => (f.Original, f.Patched), StringComparer.Ordinal);

    [Fact] // a package bump: only the listed PackageReference's Version changes
    public void APackageBumpChangesOneVersion()
    {
        var bumped = Csproj.Replace("Version=\"1.0.12\"", "Version=\"1.0.13\"");
        Assert.Empty(Baseline.Check([Bump], Changed(("src/App/App.csproj", Csproj, bumped))));
        Assert.NotEmpty(Baseline.Check([Bump], Changed(("src/App/App.csproj", Csproj, bumped.Replace("8.2.2", "8.3.0")))));       // a second bump
        Assert.NotEmpty(Baseline.Check([Bump], Changed(("src/App/App.csproj", Csproj, bumped.Replace("<ItemGroup>", "<ItemGroup Label=\"x\">")))));
        Assert.NotEmpty(Baseline.Check([Bump], Changed(("src/App/App.csproj", Csproj, bumped), ("src/App/Views/Main.xaml", "<a/>", "<b/>")))); // an unlisted file
        Assert.NotEmpty(Baseline.Check([Bump], Changed()));                                                                            // listed, not made
        Assert.NotEmpty(Baseline.Check([Bump with { Issue = "" }], Changed(("src/App/App.csproj", Csproj, bumped))));                  // not named
        Assert.NotEmpty(Baseline.Check([Bump], Changed(("src/App/New.cs", null, "class N {}"), ("src/App/App.csproj", Csproj, bumped)))); // an added file
    }

    const string Store = "class Store\n{\n    void Save() { File.WriteAllText(path, json); }\n}\n";

    static readonly BaselineChange Fix = new("store-atomic-save", "source", "data loss on a crash during Save", "dotnet/maui-samples#1",
        Edits: [new("src/App/Data/Store.cs", "File.WriteAllText(path, json);", "File.WriteAllText(tmp, json); File.Move(tmp, path, true);")],
        Evidence: "run 1", Fixture: "P6-x", ApprovedBy: "owner, 2027-01-02", Upstream: "dotnet/maui-samples#2", Expires: "when the pinned original moves");

    [Fact] // a source fix: exactly its listed edits, with its evidence, fixture, approval, upstream fix and expiry; never UI code
    public void ASourceFixIsExactlyItsListedEdits()
    {
        var fixedText = Store.Replace("File.WriteAllText(path, json);", "File.WriteAllText(tmp, json); File.Move(tmp, path, true);");
        Assert.Empty(Baseline.Check([Fix], Changed(("src/App/Data/Store.cs", Store, fixedText))));
        Assert.NotEmpty(Baseline.Check([Fix], Changed(("src/App/Data/Store.cs", Store, fixedText + "// more\n"))));
        Assert.NotEmpty(Baseline.Check([Fix with { ApprovedBy = null }], Changed(("src/App/Data/Store.cs", Store, fixedText))));
        Assert.NotEmpty(Baseline.Check([Fix with { Expires = "" }], Changed(("src/App/Data/Store.cs", Store, fixedText))));
        var ui = Fix with { Edits = [new("src/App/Views/MainPage.xaml.cs", "a", "b")] };
        Assert.Contains(Baseline.Check([ui], Changed(("src/App/Views/MainPage.xaml.cs", "a", "b"))), p => p.Contains("never touches UI code"));
        Assert.NotEmpty(Baseline.Check([Fix with { Kind = "refactor" }], Changed(("src/App/Data/Store.cs", Store, fixedText))));
    }

    [Fact] // app.json's rev 3.12 fields load
    public void AppJsonCarriesSeedSitesAndBaselineChanges()
    {
        var app = AppJson.Load("""
            { "name": "wordpuzzle", "seedSites": [ { "file": "Game/Board.cs", "line": 42 } ],
              "baseline": [ { "id": "b", "kind": "package", "reason": "r", "issue": "i", "package": "P", "from": "1", "to": "2" } ] }
            """);
        Assert.Equal([new SeedSite("Game/Board.cs", 42)], app.SeedSites);
        Assert.Equal(("package", "P"), (app.Baseline.Single().Kind, app.Baseline.Single().Package));
        Assert.Empty(AppJson.Load("""{ "name": "calculator" }""").SeedSites);
    }
}
