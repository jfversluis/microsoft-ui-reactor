using Microsoft.UI.Reactor.Parity;
using static Microsoft.UI.Reactor.Parity.Expectations;

namespace Calculator.Flows;

// Calculator's flows (spec 909 §5.1, PC1): text, state and pixels on one page.
public static class CalculatorFlows
{
    [Flow("arithmetic")]
    public static void Arithmetic(FlowBuilder f) => f
        .Launch()
        .WaitFor("calc_equals")
        .Checkpoint("start")
        .Tap("calc_7").Tap("calc_plus").Tap("calc_8")
        .Checkpoint("seven-plus-eight")
        .Tap("calc_equals")
        .Expect("calc_result", Text("15"))
        .Checkpoint("fifteen")
        .Tap("calc_clear")
        .Expect("calc_result", Text("0"))
        .Checkpoint("cleared");

    [Flow("operators")]
    public static void Operators(FlowBuilder f) => f
        .Launch()
        .WaitFor("calc_equals")
        .Tap("calc_9").Tap("calc_multiply").Tap("calc_4").Tap("calc_equals")
        .Expect("calc_result", Text("36"))
        .Checkpoint("nine-times-four")
        .Tap("calc_negate")
        .Checkpoint("negated")
        .Tap("calc_percent")
        .Checkpoint("percent")
        .Tap("calc_clear").Tap("calc_1").Tap("calc_dot").Tap("calc_5").Tap("calc_divide").Tap("calc_3").Tap("calc_equals")
        .Checkpoint("division");
}
