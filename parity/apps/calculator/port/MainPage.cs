using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Parity.Port;
using static Microsoft.UI.Reactor.Maui.Factories;
using Microsoft.UI.Reactor.Core;
using Element = Microsoft.UI.Reactor.Core.Element;

namespace Calculator;

// MainPage.xaml(.cs). The code-behind's fields are one state record, and its handlers are the same transitions in the
// same order (spec 910 §7.1's quirks are kept: the expression line is never cleared, C keeps the operator, a second
// operator re-locks the display, = with an untouched second operand uses the first, …).
public sealed class MainPage : Component
{
    internal sealed record State(
        string Result = "0",
        string Expression = "",
        string CurrentEntry = "",
        int CurrentState = 1,
        string MathOperator = null,
        double FirstNumber = 0,
        double SecondNumber = 0,
        string DecimalFormat = "N0")
    {
        public State SelectNumber(string pressed)
        {
            var s = this with { CurrentEntry = CurrentEntry + pressed };
            if ((s.Result == "0" && pressed == "0")
                || (s.CurrentEntry.Length <= 1 && pressed != "0")
                || s.CurrentState < 0)
            {
                s = s with { Result = "" };
                if (s.CurrentState < 0)
                    s = s with { CurrentState = s.CurrentState * -1 };
            }

            if (pressed == "." && s.DecimalFormat != "N2")
                s = s with { DecimalFormat = "N2" };

            return s with { Result = s.Result + pressed };
        }

        public State SelectOperator(string pressed) =>
            LockNumberValue(Result) with { CurrentState = -2, MathOperator = pressed };

        State LockNumberValue(string text)
        {
            if (!double.TryParse(text, out var number))
                return this;
            return (CurrentState == 1 ? this with { FirstNumber = number } : this with { SecondNumber = number })
                with { CurrentEntry = string.Empty };
        }

        public State Clear() => this with
        {
            FirstNumber = 0,
            SecondNumber = 0,
            CurrentState = 1,
            DecimalFormat = "N0",
            Result = "0",
            CurrentEntry = string.Empty,
        };

        public State Calculate()
        {
            if (CurrentState != 2)
                return this;
            var s = SecondNumber == 0 ? LockNumberValue(Result) : this;
            var result = Calculator.Calculate(s.FirstNumber, s.SecondNumber, s.MathOperator);
            return s with
            {
                Expression = $"{s.FirstNumber} {s.MathOperator} {s.SecondNumber}",
                Result = result.ToTrimmedString(s.DecimalFormat),
                FirstNumber = result,
                SecondNumber = 0,
                CurrentState = -1,
                CurrentEntry = string.Empty,
            };
        }

        public State Negative() => CurrentState == 1
            ? (this with { SecondNumber = -1, MathOperator = "×", CurrentState = 2 }).Calculate()
            : this;

        public State Percentage() => CurrentState == 1
            ? (LockNumberValue(Result) with { DecimalFormat = "N2", SecondNumber = 0.01, MathOperator = "×", CurrentState = 2 }).Calculate()
            : this;
    }

    public override Element Render()
    {
        var (state, update) = UseReducer(new State());

        ButtonElement Key(string text, string id, int row, int column, Func<State, State> action) =>
            Button(text, () => update(action)).AutomationId(id).Grid(row, column);

        ButtonElement Digit(string text, string id, int row, int column) => Key(text, id, row, column, s => s.SelectNumber(text));
        ButtonElement Operator(string text, string id, int row, int column) => Key(text, id, row, column, s => s.SelectOperator(text));

        var grid = Grid("2*,*,*,*,*,*", "*,*,*,*",
            (Label(state.Expression) with { LineBreakMode = LineBreakMode.NoWrap })
                .FontSize(22)
                .Grid(0, 0, columnSpan: 4)
                .TextColor(Tokens.Light)
                .TextAlignment(TextAlignment.End, TextAlignment.Start)
                .AutomationId("calc_expression"),
            (Label(state.Result) with { LineBreakMode = LineBreakMode.NoWrap })
                .FontSize(64)
                .Bold()
                .TextAlignment(TextAlignment.End, TextAlignment.End)
                .TextColor(Tokens.Light)
                .Grid(0, 0, columnSpan: 4)
                .AutomationId("calc_result"),
            BoxView()
                .BackgroundColor(Tokens.LightGray)
                .Height(1)
                .Grid(0, 0, columnSpan: 4)
                .VerticalOptions(LayoutOptions.End),

            Key("C", "calc_clear", 1, 0, s => s.Clear()),
            Key("+/-", "calc_negate", 1, 1, s => s.Negative()),
            Key("%", "calc_percent", 1, 2, s => s.Percentage()),

            Digit("7", "calc_7", 2, 0),
            Digit("8", "calc_8", 2, 1),
            Digit("9", "calc_9", 2, 2),

            Digit("4", "calc_4", 3, 0),
            Digit("5", "calc_5", 3, 1),
            Digit("6", "calc_6", 3, 2),

            Digit("1", "calc_1", 4, 0),
            Digit("2", "calc_2", 4, 1),
            Digit("3", "calc_3", 4, 2),

            Digit("00", "calc_00", 5, 0),
            Digit("0", "calc_0", 5, 1),
            Digit(".", "calc_dot", 5, 2),

            Operator("÷", "calc_divide", 1, 3),
            Operator("×", "calc_multiply", 2, 3),
            Operator("-", "calc_minus", 3, 3),
            Operator("+", "calc_plus", 4, 3),

            Key("=", "calc_equals", 5, 3, s => s.Calculate()),

            // the harness's launch element (spec 910 PC8): empty, transparent, in row 0
            ParityPort.Launch().Grid(0, 0).VerticalOptions(LayoutOptions.Start)) with { RowSpacing = 2, ColumnSpacing = 2 };

        return Page(null, WithStyles(Tokens.Styles, grid.Padding(16))) with
        {
            AutomationId = "calc_page",
            Padding = new Thickness(0),
            BackgroundColor = Tokens.Dark,
        };
    }
}
