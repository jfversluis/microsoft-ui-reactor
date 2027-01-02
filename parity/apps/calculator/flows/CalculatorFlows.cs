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

    // Spec 910 §7.1: every digit key, and 00's quirk (a leading 0 stays: 0 then 00 shows 000).
    [Flow("digits")]
    public static void Digits(FlowBuilder f) => f
        .Launch()
        .WaitFor("calc_equals")
        .Tap("calc_1").Tap("calc_2").Tap("calc_3").Tap("calc_4").Tap("calc_5").Tap("calc_6").Tap("calc_7").Tap("calc_8").Tap("calc_9").Tap("calc_0")
        .Expect("calc_result", Text("1234567890"))
        .Checkpoint("all-digits")
        .Tap("calc_clear").Tap("calc_00")
        .Expect("calc_result", Text("000"))
        .Checkpoint("double-zero");

    // §7.1: +/- and % act only in state 1; before any operator +/- multiplies the unlocked first operand (0) by -1.
    [Flow("negate-percent")]
    public static void NegatePercent(FlowBuilder f) => f
        .Launch()
        .WaitFor("calc_equals")
        .Tap("calc_5").Tap("calc_negate")
        .Expect("calc_result", Text("-0"))
        .Expect("calc_expression", Text("0 × -1"))
        .Checkpoint("negate-unlocked")
        .Tap("calc_negate")
        .Expect("calc_result", Text("-0"))
        .Checkpoint("negate-after-equals")
        .Tap("calc_clear").Tap("calc_5").Tap("calc_0").Tap("calc_percent")
        .Expect("calc_result", Text("0.5"))
        .Expect("calc_expression", Text("50 × 0.01"))
        .Checkpoint("percent")
        .Tap("calc_percent")
        .Expect("calc_result", Text("0.5"))
        .Checkpoint("percent-after-equals");

    // §7.1: ÷ 0, consecutive operators (the second re-locks the display as the second operand), a leading '.'.
    [Flow("edge-cases")]
    public static void EdgeCases(FlowBuilder f) => f
        .Launch()
        .WaitFor("calc_equals")
        .Tap("calc_8").Tap("calc_divide").Tap("calc_0").Tap("calc_equals")
        .Expect("calc_result", Text("∞"))
        .Checkpoint("divide-by-zero")
        .Tap("calc_clear").Tap("calc_3").Tap("calc_plus").Tap("calc_multiply").Tap("calc_4").Tap("calc_equals")
        .Expect("calc_result", Text("9"))
        .Expect("calc_expression", Text("3 × 3"))
        .Checkpoint("consecutive-operators")
        .Tap("calc_clear").Tap("calc_dot").Tap("calc_5")
        .Expect("calc_result", Text(".5"))
        .Checkpoint("leading-dot")
        .Tap("calc_plus").Tap("calc_1").Tap("calc_equals")
        .Expect("calc_result", Text("1.5"))
        .Expect("calc_expression", Text("0.5 + 1"))
        .Checkpoint("decimal-sum");

    // 909 V-15: launched in each theme (the page's colours are fixed; the separator's colour and the chrome follow it).
    [Flow("theme")]
    public static void Theme(FlowBuilder f) => f
        .Launch()
        .WaitFor("calc_equals")
        .SetTheme(Microsoft.UI.Reactor.Parity.Theme.Dark)
        .WaitFor("calc_equals")
        .Checkpoint("dark")
        .SetTheme(Microsoft.UI.Reactor.Parity.Theme.Light)
        .WaitFor("calc_equals")
        .Checkpoint("light-again");

    // §7.1: a rotation keeps the entry (MainActivity handles the configuration change; iOS keeps the page).
    [Flow("rotate", Platforms = "android,ios")]
    public static void Rotate(FlowBuilder f) => f
        .Launch()
        .WaitFor("calc_equals")
        .Tap("calc_1").Tap("calc_2").Tap("calc_plus").Tap("calc_3")
        .Rotate(Orientation.Landscape)
        .WaitFor("calc_equals")
        .Expect("calc_result", Text("3"))
        .Checkpoint("landscape")
        .Rotate(Orientation.Portrait)
        .WaitFor("calc_equals")
        .Tap("calc_equals")
        .Expect("calc_result", Text("15"))
        .Checkpoint("portrait-again");

    // §7.1: the window resized (the grid's star rows and columns).
    [Flow("resize", Platforms = "windows")]
    public static void Resize(FlowBuilder f) => f
        .Launch()
        .WaitFor("calc_equals")
        .Tap("calc_4").Tap("calc_2")
        .Resize(640, 720)
        .WaitFor("calc_equals")
        .Checkpoint("small")
        .Resize(1200, 800)
        .WaitFor("calc_equals")
        .Checkpoint("wide");

    // §7.1: the app has one page, so Android's Back leaves it.
    [Flow("back", Platforms = "android")]
    public static void BackLeaves(FlowBuilder f) => f
        .Launch()
        .WaitFor("calc_equals")
        .Tap("calc_7")
        .Back()
        .Checkpoint("left");
}
