namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 §5.4 "Observation compare" and "Normalizer and observability".
public class ObservationComparerTests
{
    static ElementRecord El(string id, params (Field F, string? V)[] values) =>
        new(id, values.ToDictionary(v => v.F, v => FieldValue.Of(v.V)));

    static Observation Obs(params ElementRecord[] els) =>
        new("cp", NavSignature.Unobserved, FieldValue.NotObserved, els.ToDictionary(e => e.Id), new HashSet<string>());

    static readonly string[] Manifest = ["fx_a", "fx_b"];

    static Observation Base() => Obs(
        El("fx_a", (Field.Text, "Hello"), (Field.Enabled, "true"), (Field.Role, "button"), (Field.Range, "30%"), (Field.A11yLabel, "Hi")),
        El("fx_b", (Field.Text, "x")));

    public static TheoryData<string, Oracle> SingleChanges => new()
    {
        { "text", Oracle.Text }, { "enabled", Oracle.State }, { "role", Oracle.Role }, { "range", Oracle.Range },
        { "a11y", Oracle.Accessibility }, { "missing", Oracle.Text },
    };

    [Theory] // mutant: a change attributed to another oracle, or ignored
    [MemberData(nameof(SingleChanges))]
    public void EachChangeFailsExactlyItsOracle(string change, Oracle oracle)
    {
        var a = Base();
        var els = a.Elements.Values.ToDictionary(e => e.Id);
        var fxA = (Dictionary<Field, FieldValue>)els["fx_a"].Values.ToDictionary(kv => kv.Key, kv => kv.Value);
        switch (change)
        {
            case "text": fxA[Field.Text] = FieldValue.Of("Hullo"); break;
            case "enabled": fxA[Field.Enabled] = FieldValue.Of("false"); break;
            case "role": fxA[Field.Role] = FieldValue.Of("label"); break;
            case "range": fxA[Field.Range] = FieldValue.Of("31%"); break;
            case "a11y": fxA[Field.A11yLabel] = FieldValue.Of("Ho"); break;
        }
        els["fx_a"] = new ElementRecord("fx_a", fxA);
        if (change == "missing") els.Remove("fx_b");
        var b = a with { Elements = els };
        var r = ObservationComparer.Compare(a, b, Manifest);
        Assert.Single(r.Differences);
        Assert.Equal(oracle, r.Differences[0].Oracle);
        Assert.True(Enum.GetValues<Oracle>().Where(o => o != oracle).All(r.Passed));
    }

    [Fact] // mutant: an extra id ignored
    public void ExtraManifestIdFailsText()
    {
        var a = Obs(El("fx_a", (Field.Text, "Hello")));
        var b = Obs(El("fx_a", (Field.Text, "Hello")), El("fx_b", (Field.Text, "x")));
        var d = Assert.Single(ObservationComparer.Compare(a, b, Manifest).Differences);
        Assert.Equal(("extra-id", Oracle.Text), (d.Kind, d.Oracle));
    }

    [Fact] // mutant: a non-manifest id compared (chrome ids are reported, never compared; PI1)
    public void IdsOutsideTheManifestAreNotCompared()
    {
        var a = Obs(El("fx_a", (Field.Text, "Hello")), El("chrome_back", (Field.Text, "Back")));
        var b = Obs(El("fx_a", (Field.Text, "Hello")), El("chrome_back", (Field.Text, "Zurück")));
        Assert.Empty(ObservationComparer.Compare(a, b, ["fx_a"]).Differences);
    }

    [Fact] // mutant: null-equals-null (principle 6)
    public void TwoUnobservedFieldsAreACoverageGapNotAPass()
    {
        var r = ObservationComparer.Compare(Base(), Base(), Manifest);
        Assert.Empty(r.Differences);
        Assert.Contains(new CoverageGap("fx_a", "Checked"), r.Coverage);
        Assert.Contains(new CoverageGap("<focus>", "focused"), r.Coverage);
    }

    [Fact]
    public void ObservedInOneAppOnlyIsAHarnessError()
    {
        var b = Obs(El("fx_a", (Field.Text, "Hello"), (Field.Enabled, "true"), (Field.Role, "button"), (Field.Range, "30%"), (Field.A11yLabel, "Hi"), (Field.Checked, "0")), El("fx_b", (Field.Text, "x")));
        var d = Assert.Single(ObservationComparer.Compare(Base(), b, Manifest).Differences);
        Assert.Equal("harness-error", d.Kind);
    }

    [Fact] // Y6 and D9: an absent attribute against an empty one is a value difference
    public void PresentVersusAbsentIsAValueDifference()
    {
        var a = Obs(El("fx_a", (Field.A11yHint, null)));
        var b = Obs(El("fx_a", (Field.A11yHint, "")));
        var d = Assert.Single(ObservationComparer.Compare(a, b, ["fx_a"]).Differences);
        Assert.Equal(("value", Oracle.Accessibility), (d.Kind, d.Oracle));
    }

    [Fact] // mutants: trimming; no normalization
    public void StringsCompareAfterNfcOnly()
    {
        var composed = Obs(El("fx_a", (Field.Text, "caf\u00e9")));
        var decomposed = Obs(El("fx_a", (Field.Text, "cafe\u0301")));
        Assert.Empty(ObservationComparer.Compare(composed, decomposed, ["fx_a"]).Differences);
        var spaced = Obs(El("fx_a", (Field.Text, " caf\u00e9")));
        Assert.Single(ObservationComparer.Compare(composed, spaced, ["fx_a"]).Differences);
    }

    [Fact] // the oracle ablation (§5.3): disabled oracles report nothing
    public void AblatedOraclesReportNothing()
    {
        var a = Obs(El("fx_a", (Field.Text, "A"), (Field.Enabled, "true")));
        var b = Obs(El("fx_a", (Field.Text, "B"), (Field.Enabled, "false")));
        var r = ObservationComparer.Compare(a, b, ["fx_a"], new HashSet<Oracle> { Oracle.State });
        Assert.Equal(Oracle.State, Assert.Single(r.Differences).Oracle);
    }

    [Fact]
    public void NavigationAndFocusAreCompared()
    {
        var nav = NavSignature.Unobserved with { Tab = FieldValue.Of("Fields") };
        var a = Obs() with { Nav = nav, FocusedId = FieldValue.Of("fx_a") };
        var b = Obs() with { Nav = nav with { Tab = FieldValue.Of("List") }, FocusedId = FieldValue.Of("fx_b") };
        var r = ObservationComparer.Compare(a, b, []);
        Assert.Equal([Oracle.Navigation, Oracle.Focus], r.Differences.Select(d => d.Oracle).ToArray());
    }

    [Fact]
    public void AmbiguousIdsFail()
    {
        var a = Base() with { Ambiguous = new HashSet<string> { "fx_a" } };
        var d = ObservationComparer.Compare(a, Base(), Manifest).Differences.Single(x => x.Subject == "fx_a");
        Assert.Equal("ambiguous-id", d.Kind);
    }
}
