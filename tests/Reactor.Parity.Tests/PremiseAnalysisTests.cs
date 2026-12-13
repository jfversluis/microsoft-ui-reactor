namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 V-2: the flip classifier decides which cells are observed, so it must not call a one-way move or an
// errored read a flip.
public class PremiseAnalysisTests
{
    static PremiseSnapshot S(params (string Id, string Attr, string Value)[] values)
    {
        var reads = values.GroupBy(v => v.Id).ToDictionary(g => g.Key, g => g.ToDictionary(v => v.Attr, v => (string?)v.Value));
        return PremiseSnapshot.From(PlatformKind.Windows, null, reads, _ => true);
    }

    [Fact] // mutants: s2 not checked (one-way move counted as a flip); errored reads compared as values
    public void FlipClassifiesEachAttribute()
    {
        var rows = PremiseAnalysis.Flip(
            S(("a", "v", "0"), ("b", "v", "x"), ("c", "v", "1"), ("d", "v", "!WebDriverArgumentException")),
            S(("a", "v", "1"), ("b", "v", "x"), ("c", "v", "2"), ("d", "v", "!WebDriverArgumentException2")),
            S(("a", "v", "0"), ("b", "v", "x"), ("c", "v", "3"), ("d", "v", "!WebDriverArgumentException")));
        Assert.Equal(FlipOutcome.Flips, rows.Single(r => r.Id == "a").Outcome);
        Assert.Equal(FlipOutcome.Static, rows.Single(r => r.Id == "b").Outcome);
        Assert.Equal(FlipOutcome.MovesOneWay, rows.Single(r => r.Id == "c").Outcome);
        Assert.Equal(FlipOutcome.Unreadable, rows.Single(r => r.Id == "d").Outcome);
    }

    [Fact] // mutant: geometry not excluded; presence and node count not compared
    public void VariantDiffIgnoresGeometryButNotPresence()
    {
        const string x = "<Window><Button AutomationId=\"fx_a\" Name=\"A\" x=\"1\" RuntimeId=\"1\"/><Text AutomationId=\"fx_b\" Name=\"B\"/></Window>";
        const string y = "<Window><Button AutomationId=\"fx_a\" Name=\"A\" x=\"9\" RuntimeId=\"7\"/><Text AutomationId=\"fx_c\" Name=\"B\"/>"
            + "<Text AutomationId=\"fx_a\" Name=\"dup\"/></Window>";
        var a = PremiseSnapshot.From(PlatformKind.Windows, x, null, id => id.StartsWith("fx_"));
        var b = PremiseSnapshot.From(PlatformKind.Windows, y, null, id => id.StartsWith("fx_"));
        var d = PremiseAnalysis.Diff("s0", "direct", a, b);
        Assert.DoesNotContain(d, v => v.Attribute is "src:x" or "src:RuntimeId");
        Assert.Contains(d, v => v.Id == "fx_a" && v.Attribute == "@count");
        Assert.Contains(d, v => v.Id == "fx_b" && v.Attribute == "@present" && v.Other == "absent");
        Assert.Contains(d, v => v.Id == "fx_c" && v.Attribute == "@present" && v.Baseline == "absent");
        Assert.Empty(PremiseAnalysis.Diff("s0", "direct", a, a));
    }
}
