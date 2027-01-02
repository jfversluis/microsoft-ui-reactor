namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 §5.4 "Profile", "Gate verdict" and "differences.md".
public class GateAndProfileTests
{
    static CaptureProfile P(Action<Dictionary<string, string>>? hard = null, Action<Dictionary<string, string>>? soft = null)
    {
        var h = CaptureProfile.HardFields.ToDictionary(f => f, f => "v");
        var s = CaptureProfile.SoftFields.ToDictionary(f => f, f => "v");
        hard?.Invoke(h); soft?.Invoke(s);
        return new(h, s);
    }

    [Fact] // mutants: soft treated as hard, hard as soft, a partial fingerprint
    public void ProfileChangesAreHardOrSoft()
    {
        Assert.Equal(ProfileChange.Same, Profiles.Compare(P(), P()));
        Assert.Equal(ProfileChange.Hard, Profiles.Compare(P(), P(hard: h => h["theme"] = "dark")));
        Assert.Equal(ProfileChange.Soft, Profiles.Compare(P(), P(soft: s => s["drivers"] = "xcuitest 13.9")));
        Assert.Equal(ProfileChange.Hard, Profiles.Compare(P(), P(hard: h => h.Remove("locale"))));
    }

    [Fact]
    public void DriftWithinTwiceProceeds()
    {
        var t = new Thresholds(2, 0.02, 8, 0.1);
        Assert.True(Profiles.WithinDrift(t, t with { MaxBlob = 16 }));
        Assert.False(Profiles.WithinDrift(t, t with { MaxBlob = 17 }));
    }

    [Fact] // T10/U1: the currency hash changes with any input, and only then; order-independent
    public void TheContentHashTracksItsInputs()
    {
        var inputs = new Dictionary<string, string> { ["flows/a.cs"] = "1", ["app.json"] = "2", ["src/Reactor.Maui/x.cs"] = "3" };
        var h = Hashing.OfInputs(inputs);
        Assert.Equal(h, Hashing.OfInputs(inputs.Reverse()));
        Assert.NotEqual(h, Hashing.OfInputs(new Dictionary<string, string>(inputs) { ["app.json"] = "2b" }));
        Assert.NotEqual(h, Hashing.OfInputs(inputs.Where(kv => kv.Key != "app.json")));
    }

    static CheckpointKey K(string platform, string cp = "start") => new("calc", platform, "arithmetic", cp);

    [Fact] // mutant: a missing platform passes
    public void TheGateFailsClosed()
    {
        var expected = new[] { K("ios"), K("android") };
        var none = new HashSet<CheckpointKey>();
        Assert.True(GateVerdict.Check(expected, [(K("ios"), true, false), (K("android"), true, false)], none, 0).Passed);
        // each failure case asserts its own problem, so the exit-code disagreement rule cannot mask a dropped rule
        Assert.Contains(GateVerdict.Check(expected, [(K("ios"), true, false)], none, 1).Problems, p => p.StartsWith("missing:"));
        Assert.Contains(GateVerdict.Check(expected, [(K("ios"), true, false), (K("android"), true, false), (K("android"), true, false)], none, 1).Problems, p => p.StartsWith("duplicate:"));
        Assert.Contains(GateVerdict.Check(expected, [(K("ios"), true, false), (K("android"), true, false), (K("mac"), true, false)], none, 1).Problems, p => p.StartsWith("unexpected:"));
        Assert.Contains(GateVerdict.Check(expected, [(K("ios"), true, false), (K("android"), false, true)], none, 1).Problems, p => p.StartsWith("skip not inventoried:"));
        Assert.Contains(GateVerdict.Check(expected, [(K("ios"), true, false), (K("android"), false, false)], none, 1).Problems, p => p.StartsWith("failed:"));
        Assert.True(GateVerdict.Check(expected, [(K("ios"), true, false), (K("android"), false, true)], new HashSet<CheckpointKey> { K("android") }, 0).Passed);
        var disagree = GateVerdict.Check(expected, [(K("ios"), true, false), (K("android"), true, false)], none, 1);
        Assert.False(disagree.Passed);
        Assert.Contains(disagree.Problems, p => p.Contains("disagrees"));
    }

    static DifferenceEntry E(string name, string id, bool approved = true, string platform = "ios") =>
        new(name, Oracle.Text, new HashSet<string> { id }, new HashSet<string> { platform }, approved ? "owner" : null, approved ? new DateOnly(2026, 12, 13) : null, "reason");

    [Fact] // mutant: scope ignored; stale entries ignored
    public void DifferencesAreScopedAndStaleOnesFail()
    {
        var diffs = new[] { new Difference(Oracle.Text, "calc_c", "Text", "C", "AC", "value") };
        var r = DifferenceRegistry.Apply(diffs, "ios", [E("c-label", "calc_c"), E("other", "calc_7"), E("unapproved", "calc_c", approved: false), E("android-only", "calc_c", platform: "android")]);
        Assert.Empty(r.Remaining);
        Assert.Equal(["c-label"], r.Used);
        Assert.Equal(["other"], r.Stale);
        Assert.Equal(["unapproved"], r.Rejected);
        Assert.Equal([("c-label", "calc_c.Text")], r.Applied); // rev 3.5: where it applied, per element
        var wrongOracle = DifferenceRegistry.Apply([diffs[0] with { Oracle = Oracle.State }], "ios", [E("c-label", "calc_c")]);
        Assert.Single(wrongOracle.Remaining);
    }
}

public class KnownMissingTests
{
    static readonly KnownMissingId Tabs = new("fx_tabs", ["android", "windows"], "Tabs has no AutomationId", "impl-4g3 PR");

    [Fact] // mutants: every missing id excused; the platform scope ignored; a stale entry kept quietly
    public void OnlyTheKnownIdOnItsPlatformsIsExcusedAndAStaleEntryIsReported()
    {
        var diffs = new[]
        {
            new Difference(Oracle.Text, "fx_tabs", "id", "present", null, "missing-id"),
            new Difference(Oracle.Text, "fx_status", "id", "present", null, "missing-id"),
            new Difference(Oracle.Text, "fx_tabs", "Text", "a", "b", "value"),
        };
        var r = KnownMissing.Apply(diffs, "Android", [Tabs], ["fx_status"]);
        Assert.Equal(["fx_status", "fx_tabs"], r.Remaining.Select(d => d.Subject).Order());
        Assert.Equal([Tabs], r.Used);
        Assert.Empty(r.Stale);
        Assert.Equal(3, KnownMissing.Apply(diffs, "ios", [Tabs], []).Remaining.Count);
        Assert.Equal([Tabs], KnownMissing.Apply([], "windows", [Tabs], ["fx_tabs"]).Stale);
    }

    [Fact] // a known page id (PI1a) absent from the port's pages is excused only when it is the whole difference
           // (5-1, Android: fx_tabs surfaces as a page id in the XAML variant). Mutants: any pages difference excused;
           // the known id excused while another page also differs.
    public void AKnownPageIdIsExcusedOnlyWhenItIsTheWholePagesDifference()
    {
        Difference Pages(string o, string p) => new(Oracle.Navigation, "<navigation>", "pages", o, p, "value");
        var only = KnownMissing.Apply([Pages("fx_page_nav1,fx_tabs", "fx_page_nav1")], "android", [Tabs], ["fx_page_nav1"]);
        Assert.Empty(only.Remaining);
        Assert.Equal([Tabs], only.Used);
        Assert.Single(KnownMissing.Apply([Pages("fx_page_nav1,fx_tabs", "fx_page_nav")], "android", [Tabs], ["fx_page_nav"]).Remaining);
        Assert.Single(KnownMissing.Apply([Pages("fx_page_nav1", "fx_page_nav")], "android", [Tabs], ["fx_page_nav"]).Remaining);
        Assert.Single(KnownMissing.Apply([Pages("fx_page_nav1,fx_tabs", "fx_page_nav1")], "ios", [Tabs], ["fx_page_nav1"]).Remaining);
        Assert.Equal([Tabs], KnownMissing.Apply([], "android", [Tabs], ["fx_page_nav1", "fx_tabs"]).Stale);
    }

    [Fact]
    public void TheFixturesSetLoads()
    {
        var dir = new global::System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !global::System.IO.File.Exists(global::System.IO.Path.Combine(dir.FullName, "parity", "fixture", "known-missing.json"))) dir = dir.Parent;
        var k = KnownMissing.Load(global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(dir!.FullName, "parity", "fixture", "known-missing.json")));
        Assert.Equal("fx_tabs", k.Single().Id);
    }
}
