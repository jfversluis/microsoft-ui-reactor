namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 §6 / T10 / D-2: the hash changes when any input changes, and only then; the renderer is in the fixture's hash
// only.
public class ControlCurrencyTests
{
    static string Repo()
    {
        var root = global::System.IO.Path.Combine(AppContext.BaseDirectory, "currency-" + Guid.NewGuid().ToString("N"));
        foreach (var f in new[] { "tools/Reactor.Parity/A.cs", "tools/Reactor.Parity.Core/B.cs", "parity/apps/calc/app.json", "parity/fixture/F.cs", "src/Reactor.Maui/R.cs", "src/Other/X.cs", "parity/apps/calc/bin/junk.dll" })
        {
            var p = global::System.IO.Path.Combine(root, f);
            global::System.IO.Directory.CreateDirectory(global::System.IO.Path.GetDirectoryName(p)!);
            global::System.IO.File.WriteAllText(p, f);
        }
        return root;
    }

    static void Edit(string root, string f) => global::System.IO.File.AppendAllText(global::System.IO.Path.Combine(root, f), "!");

    [Theory] // mutant: a hash missing an input
    [InlineData("calc", "tools/Reactor.Parity/A.cs", true)]
    [InlineData("calc", "parity/apps/calc/app.json", true)]
    [InlineData("calc", "src/Reactor.Maui/R.cs", false)]
    [InlineData("fixture", "src/Reactor.Maui/R.cs", true)]
    [InlineData("fixture", "parity/fixture/F.cs", true)]
    [InlineData("calc", "src/Other/X.cs", false)]
    [InlineData("calc", "parity/apps/calc/bin/junk.dll", false)]
    public void TheHashFollowsExactlyItsInputs(string app, string file, bool changes)
    {
        var root = Repo();
        var values = new Dictionary<string, string> { ["hard"] = "h1" };
        var before = ControlCurrency.Hash(root, app, values);
        Assert.Equal(before, ControlCurrency.Hash(root, app, values));
        Edit(root, file);
        Assert.Equal(changes, before != ControlCurrency.Hash(root, app, values));
    }

    [Fact]
    public void ValuesAndDeletionsChangeTheHash()
    {
        var root = Repo();
        var h = ControlCurrency.Hash(root, "calc", new Dictionary<string, string> { ["hard"] = "h1" });
        Assert.NotEqual(h, ControlCurrency.Hash(root, "calc", new Dictionary<string, string> { ["hard"] = "h2" }));
        global::System.IO.File.Delete(global::System.IO.Path.Combine(root, "parity/apps/calc/app.json"));
        Assert.NotEqual(h, ControlCurrency.Hash(root, "calc", new Dictionary<string, string> { ["hard"] = "h1" }));
    }
}
