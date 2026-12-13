using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;

namespace ParityFixture;

/// <summary>The D8 probe (spec 909 §2.3 D8): the same Entry three times side by side — MAUI's (XAML variant), Reactor on
/// the direct registry, Reactor on the Controls registry — each with an echo of the app's committed text, a neutral
/// button to move focus to, and a log of the native editing events (Mac Catalyst and iOS: UITextField begin / change /
/// end notifications with the field's accessibility identifier and text) so the blur sequences can be compared.</summary>
public static class D8Page
{
    public static readonly List<string> Log = [];
    static Label? _log;

    public static void Append(string line)
    {
        lock (Log) Log.Add($"{Log.Count}:{line}");
        MainThread.BeginInvokeOnMainThread(() => { if (_log is not null) lock (Log) _log.Text = string.Join(" | ", Log); });
    }

    public static ContentPage Create()
    {
        var xEcho = new Label { AutomationId = "d8_x_echo", Text = "abc" };
        var x = new Entry { AutomationId = "d8_x_entry", Text = "abc" };
        x.TextChanged += (_, e) => { xEcho.Text = e.NewTextValue; Append($"x.model={e.NewTextValue}"); };
        x.Focused += (_, _) => Append("x.focused");
        x.Unfocused += (_, _) => Append("x.unfocused");
        var xaml = new VerticalStackLayout { Spacing = 6, Children = { new Label { Text = "XAML" }, x, xEcho } };

        var direct = new ReactorView(Component<D8Column, string>("rd"), DirectHandlers.CreateRegistry());
        var controls = new ReactorView(Component<D8Column, string>("rc"), MauiHandlers.CreateRegistry());
        var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 8 };
        grid.Add(xaml, 0, 0);
        grid.Add(direct, 1, 0);
        grid.Add(controls, 2, 0);
        _log = new Label { AutomationId = "d8_log", FontSize = 10, LineBreakMode = LineBreakMode.WordWrap };
        var neutral = new Button { AutomationId = "d8_neutral", Text = "Neutral" };
        neutral.Clicked += (_, _) => Append("neutral.clicked");
        ObserveNative();
        return new ContentPage
        {
            AutomationId = "d8_page",
            Title = "D8",
            Content = new VerticalStackLayout { Padding = 12, Spacing = 12, Children = { grid, neutral, _log } },
        };
    }

    static void ObserveNative()
    {
#if MACCATALYST || IOS
        static void On(Foundation.NSString name, string what) =>
            Foundation.NSNotificationCenter.DefaultCenter.AddObserver(name, n =>
            {
                if (n.Object is UIKit.UITextField f) Append($"native.{what} id={f.AccessibilityIdentifier} text={f.Text} first={f.IsFirstResponder}");
            });
        On(UIKit.UITextField.TextDidBeginEditingNotification, "begin");
        On(UIKit.UITextField.TextFieldTextDidChangeNotification, "change");
        On(UIKit.UITextField.TextDidEndEditingNotification, "end");
#endif
    }
}

public sealed class D8Column : Component<string>
{
    public override Element Render()
    {
        var p = Props;
        var (text, setText) = UseState("abc");
        return VStack(6,
            Label(p == "rd" ? "Direct" : "Controls"),
            Entry(text, t => { setText(t); D8Page.Append($"{p}.model={t}"); }).AutomationId($"d8_{p}_entry"),
            Label(text).AutomationId($"d8_{p}_echo"));
    }
}
