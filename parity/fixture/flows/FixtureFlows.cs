using Microsoft.UI.Reactor.Parity;
using static Microsoft.UI.Reactor.Parity.Expectations;

namespace ParityFixture.Flows;

public static class FixtureFlows
{
    [Flow("fields")]
    public static void Fields(FlowBuilder f) => f
        .Launch()
        .WaitFor("fx_flip")
        .Checkpoint("initial")
        .Tap("fx_flip")
        .Expect("fx_status", Text("Flipped"))
        .Checkpoint("flipped")
        .Tap("fx_flip")
        .Expect("fx_status", Text("Initial"))
        .Checkpoint("flipped-back");

    [Flow("identity")]
    public static void Identity(FlowBuilder f) => f
        .Launch()
        .WaitFor("fx_go_identity")
        .Tap("fx_go_identity")
        .WaitFor("fx_genuine")
        .Checkpoint("identity");
}
