using static Microsoft.UI.Reactor.Parity.Expectations;

namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 PF1–PF5.
public class FlowTests
{
    [Fact] // the spec's own example builds; an idiom branch resolves per device, the same for both apps
    public void FlowsAreDataAndIdiomBranchesResolvePerDevice()
    {
        static IReadOnlyList<Step> Build(Idiom idiom) => new FlowBuilder(idiom)
            .Launch()
            .Checkpoint("start")
            .Tap("calc_7").Tap("calc_plus").Tap("calc_8").Tap("calc_equals")
            .Expect("calc_result", Text("15"))
            .On(Idiom.Tablet, f => f.Tap("calc_history"))
            .Checkpoint("seven-plus-eight")
            .Build();
        Assert.Equal(8, Build(Idiom.Phone).Count);
        Assert.Contains(new TapStep("calc_history"), Build(Idiom.Tablet));
        Assert.DoesNotContain(new TapStep("calc_history"), Build(Idiom.Phone));
    }

    [Fact]
    public void MalformedFlowsAreRejected()
    {
        Assert.Throws<InvalidOperationException>(() => new FlowBuilder(Idiom.Phone).Tap("a").Checkpoint("x").Build());
        Assert.Throws<InvalidOperationException>(() => new FlowBuilder(Idiom.Phone).Launch().Tap("a").Build());
        Assert.Throws<InvalidOperationException>(() => new FlowBuilder(Idiom.Phone).Launch().Checkpoint("x").Checkpoint("x"));
        Assert.Throws<ArgumentException>(() => new FlowBuilder(Idiom.Phone).Launch().Tap(" "));
    }

    sealed class Fake
    {
        public TimeSpan Now;
        public Func<int, string> Source = _ => "s";
        public Func<int, RgbaImage> Shot = _ => RgbaImage.Solid(8, 8, 1, 2, 3);
        int _reads, _shots;
        public Settle.Probe Probe => new(() => Source(_reads++), () => Shot(_shots++), d => Now += d, () => Now);
    }

    [Fact] // §5.2's animated-element control: a region that keeps changing never settles (the check can fail)
    public void AnAnimatedElementNeverSettles()
    {
        var f = new Fake { Shot = n => { var i = RgbaImage.Solid(8, 8, 1, 2, 3); i.Set(n % 8, 2, 255, 255, 255); return i; } };
        var r = Settle.Wait(f.Probe, [], TimeSpan.FromSeconds(10));
        Assert.False(r.Settled);
        Assert.Equal("pixels", r.Phase);
        Assert.Matches(@"^2 px differ within \d x 1 at \d,2$", r.Changed); // where it kept changing: row 2
        Assert.NotNull(r.Frames);
        // the same when the bound runs out at the loop's top, after a stable source (run 53244691588 reported nothing)
        var late = new Fake { Shot = f.Shot };
        late.Source = _ => { late.Now += TimeSpan.FromSeconds(1); return "s"; }; // a slow source read, as on iOS
        var r2 = Settle.Wait(late.Probe, [], TimeSpan.FromSeconds(3));
        Assert.Equal("pixels", r2.Phase);
        Assert.NotNull(r2.Frames);
        // the same animation under a mask settles
        var masked = new Fake { Shot = f.Shot };
        Assert.True(Settle.Wait(masked.Probe, [new PixelRect(0, 2, 8, 1)], TimeSpan.FromSeconds(10)).Settled);
    }

    [Fact] // mutants: one read treated as stable; a source that never stops changing passing
    public void TheSourceMustRepeatBeforePixelsAreCompared()
    {
        var f = new Fake { Source = n => n < 5 ? $"s{n}" : "stable" };
        var r = Settle.Wait(f.Probe, [], TimeSpan.FromSeconds(10));
        Assert.True(r.Settled);
        Assert.Equal(7, r.SourceReads); // s0..s4, stable, stable
        var never = new Fake { Source = n => $"s{n}" };
        var nr = Settle.Wait(never.Probe, [], TimeSpan.FromSeconds(10));
        Assert.False(nr.Settled);
        Assert.Equal("source", nr.Phase);
    }

    [Fact] // an unsettled source names what kept changing (the lines that differed in the last two reads)
    public void AnUnsettledSourceNamesWhatChanged()
    {
        var f = new Fake { Source = n => $"w21_a|x=1\nw21_clock|label={n}" };
        var r = Settle.Wait(f.Probe, [], TimeSpan.FromSeconds(10));
        Assert.False(r.Settled);
        Assert.Contains("w21_clock|label=", r.Changed);
        Assert.DoesNotContain("w21_a", r.Changed);
    }

    [Fact] // PF1: [Flow] methods taking a FlowBuilder are found and built; others are not
    public void FlowsAreDiscoveredByAttribute()
    {
        var flows = FlowDiscovery.Discover(typeof(SampleFlows).Assembly).Where(f => f.Name.StartsWith("sample-") && !f.Diagnostic).ToList();
        Assert.Equal(["sample-a"], flows.Select(f => f.Name));
        Assert.Equal(2, flows[0].Build(new FlowBuilder(Idiom.Phone)).Count);
        var all = FlowDiscovery.Discover(typeof(SampleFlows).Assembly).Where(f => f.Name.StartsWith("sample-")).ToList();
        Assert.Equal(["sample-a"], FlowDiscovery.Select(all, null).Select(f => f.Name)); // the diagnostic one only when named
        Assert.Equal(["sample-diag"], FlowDiscovery.Select(all, "sample-diag").Select(f => f.Name));
    }
}

public static class SampleFlows
{
    [Flow("sample-a")]
    public static void A(FlowBuilder f) => f.Launch().Checkpoint("x");

    public static void NotAFlow(FlowBuilder f) => f.Launch();

    [Flow("sample-diag", Diagnostic = true)]
    public static void Diag(FlowBuilder f) => f.Launch().Checkpoint("y");

    [Flow("sample-wrong-signature")]
    public static void Wrong(string s) { }
}
