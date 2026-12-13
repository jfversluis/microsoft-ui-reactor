using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// Spec 908 WE4, WSel1 and WSel2 (phase 4g-1), on every platform: input that reaches the native view while a declared
/// write is pending is reported once and answered, never overwritten; a declared selection reports nothing, however late
/// MAUI forwards its echo. On Apple and Android the native change is reported synchronously, so these hold without the
/// Windows check; on Windows MAUI forwards it a turn later (W22.4, W23).
/// </summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> InputInFlightFixtures() =>
    [
        .. Renderers.SelectMany(r => new Fixture[]
        {
            new($"Entry_InputBeforeRender [{r.Name}]", c => EntryInputBeforeRender(c, r.Create())),
            new($"CollectionView_DeclaredSelection_LateEcho [{r.Name}]", c => DeclaredSelectionLateEcho(c, r.Create())),
        }),
    ];

    private sealed record InFlightEntryProps(List<string> Reports, Action<Action<string>> Expose);

    // The app answers each input with its upper case, so the field's end state tells which value won.
    private sealed class InFlightEntryApp : Component<InFlightEntryProps>
    {
        public override Element Render()
        {
            var (text, setText) = UseState("start");
            Props.Expose(v => setText(v));
            return VStack(Entry(text, v =>
            {
                Props.Reports.Add(v);
                setText(v.ToUpperInvariant());
            }).AutomationId("inflight"));
        }
    }

    private static async Task EntryInputBeforeRender(FixtureContext c, ElementHandlerRegistry registry)
    {
        var reports = new List<string>();
        Action<string>? set = null;
        c.Show(Component<InFlightEntryApp, InFlightEntryProps>(new(reports, s => set = s)), registry);
        var entry = await Loaded<IEntry>(c, "inflight");
        await c.Settle(300);

        // Positive control: input with no declared write pending is reported once and answered.
        Platform.Type(entry, "first");
        await c.WaitFor(() => Platform.Text(entry) == "FIRST", "the app's answer to the input (positive control)");
        await c.Settle(400);
        Equal("first", string.Join(";", reports), "input alone is reported once");

        // The case: the app declared 'QQ' (its render queued) when the input arrives, in the same turn.
        reports.Clear();
        set!("QQ");
        Platform.Type(entry, "typed");
        await c.Settle(800);
        Console.WriteLine($"#   input before the render: reports [{string.Join(";", reports)}], field '{Platform.Text(entry)}', IEntry '{entry.Text}'");
        Equal("typed", string.Join(";", reports), "the input before the declared write's render is reported once");
        Equal("TYPED", Platform.Text(entry), "the field ends with the app's answer to the input");

        // A declared write alone still reports nothing (its late echo carries the declared value).
        reports.Clear();
        set!("later");
        await c.WaitFor(() => Platform.Text(entry) == "later", "the declared write to render");
        await c.Settle(800);
        Equal("", string.Join(";", reports), "a declared write reports nothing, now or later");
#if WINDOWS
        // The second driver (spec 908 WE4, PR #29 M8): real keys through SendInput. Each keystroke is reported once and
        // answered, and the field ends with the last answer. (The case above needs the input in the native before the
        // queued render runs, an order only the programmatic driver makes deterministic: a real key waits in the input
        // queue, which the dispatcher's render may run before.)
        var box = (Microsoft.UI.Xaml.Controls.TextBox)entry.Handler!.PlatformView!;
        await WinInput.Click(box);
        await c.Settle(200);
        Check(box.FocusState != Microsoft.UI.Xaml.FocusState.Unfocused, $"the click focused the field (the real keys' premise): {box.FocusState}");
        box.SelectionStart = box.Text.Length;
        reports.Clear();
        // One key, its report and answer, then the next: the text box raises one asynchronous TextChanged for all the edits
        // made before it runs, so two keys the UI thread takes in one go are one change (Windows CI: a single report
        // "laterab"; the flake ledger, round 2). Each key is still reported once and answered; the second just waits for the first.
        await WinInput.TypeText("a");
        await c.WaitFor(() => reports.Count > 0 && Platform.Text(entry) is { Length: 6 } t && t == t.ToUpperInvariant(), "the app's answer to the first real key");
        await WinInput.TypeText("b");
        await c.WaitFor(() => Platform.Text(entry) is { Length: 7 } t && t == t.ToUpperInvariant() && t.Contains('B'), "the app's answer to the real keys");
        await c.Settle(400);
        // Where the second key lands depends on MAUI's caret after the app's answer; each key's report is once either way.
        Check(reports.Count == 2 && reports[0] == "latera" && reports[1].Contains('b') && Platform.Text(entry) == reports[1].ToUpperInvariant(),
            $"each real keystroke reported once and answered: [{string.Join(";", reports)}], field '{Platform.Text(entry)}'");
#endif
    }

    private sealed record InFlightSelectionProps(List<string> Reports, Action<Action<string?>, Action<string[]>> Expose);

    private sealed class InFlightSelectionApp : Component<InFlightSelectionProps>
    {
        public override Element Render()
        {
            var (key, setKey) = UseState<string?>(null);
            var (items, setItems) = UseState(Letters);
            Props.Expose(k => setKey(k), i => setItems(i));
            return (CollectionView(items, k => k, k => Label(k).AutomationId($"sel-{k}").Height(44)) with
            {
                SelectionMode = SelectionMode.Single,
                SelectedKey = key,
                OnSelectionChanged = keys =>
                {
                    Props.Reports.Add(keys.Count == 0 ? "-" : string.Join("+", keys));
                    setKey(keys.Count > 0 ? keys[0] : null);
                },
            }).AutomationId("sel").Height(300);
        }
    }

    private static async Task DeclaredSelectionLateEcho(FixtureContext c, ElementHandlerRegistry registry)
    {
        var reports = new List<string>();
        Action<string?>? set = null;
        Action<string[]>? setItems = null;
        c.Show(Component<InFlightSelectionApp, InFlightSelectionProps>(new(reports, (s, i) => { set = s; setItems = i; })), registry);
        await Loaded<IView>(c, "sel-f");
        await c.Settle(300);
        var list = c.Find<Microsoft.Maui.Controls.CollectionView>();

        async Task Declared(string what, Func<Task> act, string native)
        {
            reports.Clear();
            await act();
            await c.Settle(800);
            Console.WriteLine($"#   {what}: reports [{string.Join(";", reports)}], native [{ItemsPlatform.NativeSelection(list)}]");
            Equal("", string.Join(";", reports), $"{what}: a declared selection reports nothing, now or later");
            Equal(native, ItemsPlatform.NativeSelection(list), $"{what}: the native selection");
        }

        // W23.1–W23.6 as assertions.
        await Declared("declared b", () => { set!("b"); return Task.CompletedTask; }, "0:1");
        await Declared("declared c, then d a frame later", async () => { set!("c"); await c.Drain(1); set!("d"); }, "0:3");
        await Declared("declared e and f in one turn", () => { set!("e"); set!("f"); return Task.CompletedTask; }, "0:5");
        await Declared("declared none", () => { set!(null); return Task.CompletedTask; }, "");
        await Declared("declared b", () => { set!("b"); return Task.CompletedTask; }, "0:1");
        await Declared("b removed and the selection cleared in one render (B109's case)", () =>
        {
            setItems!(["a", "c", "d", "e", "f"]);
            set!(null);
            return Task.CompletedTask;
        }, "");
        await Declared("items restored, declared c", () => { setItems!(Letters); set!("c"); return Task.CompletedTask; }, "0:2");

        // W23.7, the positive control: a native selection outside Reactor's write is reported once.
        reports.Clear();
        Check(ItemsPlatform.TapItem(list, 4), "the native list selects e");
        await c.WaitFor(() => reports.Count > 0, "the native selection to be reported");
        await c.Settle(800);
        Equal("e", string.Join(";", reports), "a native selection is reported once (positive control)");

        // W23.8 (WSel2): the app declared a (its render queued) when the native selection of b arrives, in one turn.
        reports.Clear();
        set!("a");
        Check(ItemsPlatform.TapItem(list, 1), "the native list selects b");
        await c.Settle(800);
        Console.WriteLine($"#   native b before declared a's render: reports [{string.Join(";", reports)}], native [{ItemsPlatform.NativeSelection(list)}]");
        Equal("b", string.Join(";", reports), "the native selection before the declared write's render is reported once");
        Equal("0:1", ItemsPlatform.NativeSelection(list), "the list ends with the app's answer to it");
    }
}
