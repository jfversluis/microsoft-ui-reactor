using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Direct;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MauiEntry = Microsoft.Maui.Controls.Entry;

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// Phase 5's parity probe (D8): on Mac Catalyst, after "xyz" was typed into each column, Reactor's two entries later
/// showed "Xyz" while plain XAML's stayed "xyz". This characterizes it on one page per variant (Reactor Controls, Reactor
/// direct, a plain MAUI <c>Entry</c> built in C#): the native text-input traits, then "xyz" typed through the real
/// keyboard path (Mac: Quartz key events through -[NSApplication sendEvent:]; iOS: UITextInput insertText), then focus
/// moved to another field, then "xyz" set programmatically; the field's text is read at each step and for a while after.
/// Findings (2026-12-13, local Mac and iPhone): every variant's native traits are the same (autocapitalization Sentences,
/// autocorrection Yes, spell checking Yes, default keyboard), the typed and the programmatic "xyz" stay "xyz" on all three,
/// in either typing order, and AppKit's spell checker has capitalization and correction on. Keys injected in process raise
/// no correction bubble (the probe's CI screenshot shows macOS's "Xyz ×" bubble, which a real keyboard path raises), so
/// D8 isn't reproduced here; nothing in Reactor sets a text-input trait MAUI leaves at its default.
/// </summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> EntryAutocapFixtures() =>
    [
        .. Renderers.Select(r => new Fixture($"Characterize_Entry_Autocap [{r.Name}]", c => EntryAutocap(c, r.Create(), r.Name), 90, OnDemand: true)),
        new("Characterize_Entry_Autocap [plain]", c => EntryAutocap(c, null, "plain"), 90, OnDemand: true),
        // Focused in code: an injected click followed by an injected ⌘A doesn't select (on MAUI's own entry too), so the
        // clear would leave "ab". clickFocus: true reproduces that.
        new("Characterize_Entry_Autocap_Order_XamlFirst", c => EntryAutocapProbePage(c, clickFocus: false, priorClicks: true, order: ["x", "rd", "rc"], pause: 3000), 240, OnDemand: true),
        new("Characterize_Entry_Autocap_Order_XamlLast", c => EntryAutocapProbePage(c, clickFocus: false, priorClicks: true, order: ["rc", "rd", "x"], pause: 3000), 240, OnDemand: true),
    ];

    private sealed record ProbeColumnProps(string Prefix);

    // The parity probe's Reactor column (scratch/parity-probe MainPage.xaml.cs), as it was.
    private sealed class ProbeColumnApp : Component<ProbeColumnProps>
    {
        public override Element Render()
        {
            var p = Props.Prefix;
            var (count, setCount) = UseState(0);
            var (text, setText) = UseState("abc");
            var (on, setOn) = UseState(true);
            var (check, setCheck) = UseState(true);
            return VStack(6,
                Button("Tap", () => setCount(count + 1)).AutomationId($"{p}_button"),
                Label($"{count}").AutomationId($"{p}_count"),
                Entry(text, setText).AutomationId($"{p}_entry"),
                Switch(on, setOn).AutomationId($"{p}_switch"),
                CheckBox(check, setCheck).AutomationId($"{p}_check"));
        }
    }

    // The probe's page and its driver's order on the Mac, with real mouse clicks and keys: per column (plain, Reactor
    // direct, Reactor Controls) the button twice, the switch, the check box, then the entry clicked, ⌘A, delete, "xyz";
    // the next column's clicks end the editing. Every entry's text is read after each column and at the end.
#if MACCATALYST
    [System.Runtime.InteropServices.DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")] private static extern IntPtr AcMsg(IntPtr r, IntPtr s);
    [System.Runtime.InteropServices.DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")] private static extern IntPtr AcMsgN(IntPtr r, IntPtr s, nuint a);
    [System.Runtime.InteropServices.DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")] private static extern nuint AcMsgU(IntPtr r, IntPtr s);
    [System.Runtime.InteropServices.DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")] private static extern byte AcMsgB(IntPtr r, IntPtr s);
    [System.Runtime.InteropServices.DllImport("/usr/lib/libobjc.dylib")] private static extern IntPtr object_getClassName(IntPtr o);
    private static IntPtr AcSel(string n) => ObjCRuntime.Selector.GetHandle(n);

    // AppKit's side: its windows (an autocorrection bubble is an AppKit panel) and the spell checker's automatic settings.
    private static string AppKitTextState()
    {
        var app = AcMsg(ObjCRuntime.Class.GetHandle("NSApplication"), AcSel("sharedApplication"));
        var windows = AcMsg(app, AcSel("windows"));
        var names = new List<string>();
        for (nuint i = 0, n = AcMsgU(windows, AcSel("count")); i < n; i++)
        {
            var w = AcMsgN(windows, AcSel("objectAtIndex:"), i);
            names.Add(System.Runtime.InteropServices.Marshal.PtrToStringAnsi(object_getClassName(w)) + (AcMsgB(w, AcSel("isVisible")) != 0 ? "(visible)" : ""));
        }
        var checker = ObjCRuntime.Class.GetHandle("NSSpellChecker");
        string Flag(string sel) => AcMsgB(checker, AcSel(sel)) != 0 ? "on" : "off";
        return $"windows [{string.Join(", ", names)}]; spell checker: capitalization {Flag("isAutomaticCapitalizationEnabled")}, " +
               $"correction {Flag("isAutomaticSpellingCorrectionEnabled")}, completion {Flag("isAutomaticTextCompletionEnabled")}, " +
               $"replacement {Flag("isAutomaticTextReplacementEnabled")}";
    }

    // The views UIKit shows for a pending autocorrection (the "Xyz ×" bubble), by class name.
    private static string CorrectionViews(UIKit.UIView? root)
    {
        var found = new List<string>();
        void Walk(UIKit.UIView v)
        {
            var name = v.Class.Name ?? v.GetType().Name;
            if (name.Contains("orrect", StringComparison.OrdinalIgnoreCase) || name.Contains("Replacement", StringComparison.OrdinalIgnoreCase)
                || name.Contains("Prompt", StringComparison.OrdinalIgnoreCase) || name.Contains("Candidate", StringComparison.OrdinalIgnoreCase))
                found.Add(name);
            foreach (var sub in v.Subviews) Walk(sub);
        }
        if (root?.Window?.WindowScene is { } scene) foreach (var w in scene.Windows) Walk(w);
        return string.Join(", ", found.Distinct());
    }
#endif

    private static async Task EntryAutocapProbePage(FixtureContext c, bool clickFocus, bool priorClicks, string[]? order = null, int pause = 500)
    {
        if (DeviceInfo.Platform != DevicePlatform.MacCatalyst) throw new SkipException("real mouse and keys: Mac Catalyst");
#if MACCATALYST
        var count = 0;
        var xCount = new Microsoft.Maui.Controls.Label { Text = "0", AutomationId = "x_count" };
        var xButton = new Microsoft.Maui.Controls.Button { Text = "Tap", AutomationId = "x_button" };
        xButton.Clicked += (_, _) => xCount.Text = (++count).ToString();
        var xColumn = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                xButton, xCount, new MauiEntry { AutomationId = "x_entry", Text = "abc" },
                new Microsoft.Maui.Controls.Switch { AutomationId = "x_switch", IsToggled = true },
                new Microsoft.Maui.Controls.CheckBox { AutomationId = "x_check", IsChecked = true },
            },
        };
        var direct = new Microsoft.UI.Reactor.Maui.Hosting.ReactorView(Component<ProbeColumnApp, ProbeColumnProps>(new("rd")), DirectHandlers.CreateRegistry());
        var controls = new Microsoft.UI.Reactor.Maui.Hosting.ReactorView(Component<ProbeColumnApp, ProbeColumnProps>(new("rc")), MauiHandlers.CreateRegistry());
        var grid = new Microsoft.Maui.Controls.Grid { Padding = 8, ColumnSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        grid.Add(xColumn, 0);
        grid.Add(direct, 1);
        grid.Add(controls, 2);
        c.ShowNative(grid);
        var entries = new Dictionary<string, IEntry>();
        foreach (var p in new[] { "x", "rd", "rc" }) entries[p] = await Loaded<IEntry>(c, $"{p}_entry");
        await c.Settle(800);
        string All() => string.Join(", ", entries.Select(e => $"{e.Key} '{((UIKit.UITextField)e.Value.Handler!.PlatformView!).Text}'"));
        var restore = DesktopPlatform.MacActivate();
        try
        {
            await c.Settle(400);
            async Task Click(IView view)
            {
                var at = DeskCenter(view);
                Check(DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftDown, at), $"mouse down on {view.AutomationId}");
                await c.Settle(60);
                Check(DesktopPlatform.MacMouse(c.Window, DesktopPlatform.LeftUp, at), $"mouse up on {view.AutomationId}");
                await c.Settle(600);
            }
            foreach (var p in order ?? ["x", "rd", "rc"])
            {
                if (priorClicks)
                {
                    await Click(c.ById<IView>($"{p}_button"));
                    await Click(c.ById<IView>($"{p}_button"));
                    await Click(c.ById<IView>($"{p}_switch"));
                    await Click(c.ById<IView>($"{p}_check"));
                }
                var field = (UIKit.UITextField)entries[p].Handler!.PlatformView!;
                string Sel() => field.SelectedTextRange is { } r
                    ? $"{field.GetOffsetFromPosition(field.BeginningOfDocument, r.Start)}+{field.GetOffsetFromPosition(r.Start, r.End)}"
                    : "none";
                if (clickFocus) await Click(entries[p]);
                else { field.BecomeFirstResponder(); await c.Settle(600); }
                var focused = $"first responder {field.IsFirstResponder}, selection {Sel()}";
                Check(DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('a'), "a", DesktopPlatform.CommandFlag), "⌘A sent");
                var at0 = Sel();
                await c.Settle(30);
                var at30 = Sel();
                await c.Settle(120);
                var at150 = Sel();
                Check(DesktopPlatform.MacKey(c.Window, 51, "\u007f"), "delete sent");
                await c.Settle(150);
                Console.WriteLine($"#   {p}: {focused}; after ⌘A {at0} / +30 ms {at30} / +150 ms {at150}; after delete '{field.Text}'");
                foreach (var ch in "xyz") { DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode(ch), ch.ToString()); await c.Settle(120); }
                await c.Settle(pause);
                Console.WriteLine($"#   after typing into {p}: {All()}; correction views in the window: [{CorrectionViews(field.Window)}]; AppKit: {AppKitTextState()}");
            }
            for (var i = 0; i < 4; i++) { await c.Settle(1000); Console.WriteLine($"#   +{i + 1} s: {All()}"); }
            await Click(c.ById<IView>("x_button"));
            await c.Settle(1500);
            Console.WriteLine($"#   after the editing ended (x_button clicked): {All()}");
        }
        finally
        {
            restore();
        }
        foreach (var (p, e) in entries) Equal("xyz", ((UIKit.UITextField)e.Handler!.PlatformView!).Text, $"{p}: the typed text at the end");
#else
        await Task.CompletedTask;
#endif
    }

    private sealed record AutocapProps(List<string> Reports, Action<Action<string>> Expose);

    // The probe's shape: a controlled entry that starts at "abc", and another field to move the focus to.
    private sealed class AutocapApp : Component<AutocapProps>
    {
        public override Element Render()
        {
            var (text, setText) = UseState("abc");
            Props.Expose(v => setText(v));
            return VStack(
                Entry(text, v => { Props.Reports.Add(v); setText(v); }).AutomationId("ac-entry"),
                Entry("", _ => { }).AutomationId("ac-next"));
        }
    }

    private static async Task EntryAutocap(FixtureContext c, ElementHandlerRegistry? registry, string variant)
    {
        if (DeviceInfo.Platform != DevicePlatform.MacCatalyst && DeviceInfo.Platform != DevicePlatform.iOS)
            throw new SkipException("an Apple text-input characterization");
#if IOS || MACCATALYST
        static string NativeTraits(UIKit.UITextField f) =>
            $"autocap {f.AutocapitalizationType}, autocorrect {f.AutocorrectionType}, spellcheck {f.SpellCheckingType}, " +
            $"keyboard {f.KeyboardType}, smart quotes {f.SmartQuotesType}, smart dashes {f.SmartDashesType}, smart insert {f.SmartInsertDeleteType}, " +
            $"return {f.ReturnKeyType}, secure {f.SecureTextEntry}";
        var reference = new MauiEntry { Text = "abc" };
        c.ShowNative(new VerticalStackLayout { reference });
        await c.WaitFor(() => reference.Handler?.PlatformView is not null, "the reference entry to connect");
        await c.Settle(200);
        var referenceTraits = NativeTraits((UIKit.UITextField)reference.Handler!.PlatformView!);
        c.Unmount();
        Console.WriteLine($"#   reference MAUI Entry traits: {referenceTraits}");
#endif
        var reports = new List<string>();
        Action<string>? set = null;
        if (registry is null)
        {
            var plainEntry = new MauiEntry { Text = "abc", AutomationId = "ac-entry" };
            plainEntry.TextChanged += (_, e) => reports.Add(e.NewTextValue ?? "");
            c.ShowNative(new VerticalStackLayout { plainEntry, new MauiEntry { AutomationId = "ac-next" } });
            set = v => plainEntry.Text = v;
        }
        else
        {
            c.Show(Component<AutocapApp, AutocapProps>(new(reports, s => set = s)), registry);
        }
        var entry = await Loaded<IEntry>(c, "ac-entry");
        var next = await Loaded<IEntry>(c, "ac-next");
        await c.Settle(500);
#if IOS || MACCATALYST
        var field = (UIKit.UITextField)entry.Handler!.PlatformView!;
        var other = (UIKit.UITextField)next.Handler!.PlatformView!;
        string Traits(UIKit.UITextField f) =>
            $"autocap {f.AutocapitalizationType}, autocorrect {f.AutocorrectionType}, spellcheck {f.SpellCheckingType}, " +
            $"keyboard {f.KeyboardType}, smart quotes {f.SmartQuotesType}, smart dashes {f.SmartDashesType}, smart insert {f.SmartInsertDeleteType}, " +
            $"return {f.ReturnKeyType}, secure {f.SecureTextEntry}; IEntry keyboard {entry.Keyboard}, spellcheck {entry.IsSpellCheckEnabled}, prediction {entry.IsTextPredictionEnabled}";
        Console.WriteLine($"#   {variant} {field.GetType().Name} traits: {Traits(field)}");
        // PR #39 L3: the native text-input traits are a plain MAUI Entry's (read on its own page first).
        Equal(referenceTraits, NativeTraits(field), $"{variant}: the native text-input traits are MAUI's Entry's");
        string Now() => $"native '{field.Text}', IEntry '{entry.Text}'";

        // 1. Real keys: focus, select all, delete, x y z; then the focus moves on.
        Check(field.BecomeFirstResponder(), "the field took the focus");
        await c.Settle(300);
        var mac = DeviceInfo.Platform == DevicePlatform.MacCatalyst;
        Action restore = () => { };
        if (mac)
        {
            restore = DesktopPlatform.MacActivate();
            await c.Settle(300);
            Check(DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode('a'), "a", DesktopPlatform.CommandFlag), "⌘A sent");
            await c.Settle(150);
            Check(DesktopPlatform.MacKey(c.Window, 51, "\u007f"), "delete sent");
            await c.Settle(150);
            foreach (var ch in "xyz")
            {
                Check(DesktopPlatform.MacKey(c.Window, DesktopPlatform.MacKeyCode(ch), ch.ToString()), $"key {ch} sent");
                await c.Settle(120);
            }
        }
        else
        {
            field.SelectAll(null);
            field.DeleteBackward();
            foreach (var ch in "xyz") field.InsertText(ch.ToString());
        }
        await c.Settle(500);
        var typed = Now();
        Console.WriteLine($"#   {variant} typed (focused): {typed}; reports [{string.Join(";", reports)}]");
        Check(other.BecomeFirstResponder(), "the focus moved to the next field");
        var samples = new List<string>();
        for (var i = 0; i < 6; i++) { await c.Settle(500); samples.Add(field.Text ?? ""); }
        Console.WriteLine($"#   {variant} after the focus moved: {Now()} (samples {string.Join(",", samples)}); reports [{string.Join(";", reports)}]");
        restore();
        var afterTyping = field.Text;

        // 2. Programmatic: "xyz" set, the field focused and left again.
        reports.Clear();
        set!("abc");
        await c.Settle(300);
        set!("xyz");
        await c.Settle(300);
        Check(field.BecomeFirstResponder(), "the field took the focus again");
        await c.Settle(500);
        Check(other.BecomeFirstResponder(), "the focus moved on again");
        await c.Settle(1500);
        Console.WriteLine($"#   {variant} programmatic: {Now()}; reports [{string.Join(";", reports)}]");
        other.ResignFirstResponder();
        Equal("xyz", afterTyping, $"{variant}: the typed text after the focus moved");
        Equal("xyz", field.Text, $"{variant}: the programmatic text after a focus round trip");
#endif
    }
}
