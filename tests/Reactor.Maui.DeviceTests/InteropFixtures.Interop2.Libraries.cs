#if REACTOR_INTEROP
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.Core;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CButton = Microsoft.Maui.Controls.Button;
using CEntry = Microsoft.Maui.Controls.Entry;
using CImage = Microsoft.Maui.Controls.Image;
using MColors = Microsoft.Maui.Graphics.Colors;

namespace Reactor.Maui.DeviceTests;

// Spec 907 §4.5 (4f-2): the gate fixtures over CommunityToolkit.Maui. ReactorInterop=true builds only (the interop legs of
// Apple CI's Mac job and the Windows gate, and the local runs).
public static partial class Fixtures
{
    private static IEnumerable<Fixture> Interop2LibraryFixtures() =>
    [
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Behaviors_Toolkit [{v}]", c => BtToolkit(c, v), 150)),
        new("Behaviors_Toolkit_StatusBar", BtStatusBar, 90),
        new("Alerts_Toolkit_Toast", AtToast, 90),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Alerts_Toolkit_Snackbar [{v}]", c => AtSnackbar(c, v), 120)),
    ];

    private sealed class ToolkitScreen : Component
    {
        public static Action<Color>? SetTint;
        public static Action<int>? SetSource;
        public static Action? Bump;
        public static int Clicks;
        public static int Commands;
        public static string Variant = "plain";
        public static readonly Style Invalid = new(typeof(CEntry)) { Setters = { new Setter { Property = CEntry.TextColorProperty, Value = MColors.Red } } };
        private static readonly Command Counted = new(() => Commands++);

        public override Element Render()
        {
            var (tint, setTint) = UseState(MColors.Red);
            var (source, setSource) = UseState(0);
            var (text, setText) = UseState("");
            var (n, setN) = UseState(0);
            SetTint = setTint;
            SetSource = setSource;
            Bump = () => setN(n + 1);
            var entry = Entry(text, setText).AutomationId("bt-entry")
                .Behavior(() => new TextValidationBehavior
                {
                    RegexPattern = "^#(?:[0-9a-fA-F]{3}){1,2}$",
                    Flags = ValidationFlags.ValidateOnValueChanged,
                    InvalidStyle = Invalid,
                }, key: "valid");
            if (Variant == "declared-color") entry = entry.TextColor(MColors.Green);
            return VStack(8,
                Label($"bt {n}").AutomationId("bt-top"),
                Image(IopPng(source == 0 ? "a" : "b")).AutomationId("bt-image").Width(64).Height(64)
                    .Behavior(() => new IconTintColorBehavior(), b => b.TintColor = tint),
                entry,
                Button("tap", () => Clicks++).AutomationId("bt-button")
                    .Behavior(() => new EventToCommandBehavior { EventName = nameof(CButton.Clicked), Command = Counted }));
        }
    }

    // ── Behaviors_Toolkit (B2–B4 through .Behavior; BH1, BH5, BH8) ───────────

    /// <summary>
    /// The toolkit's behaviors through <c>.Behavior</c>. B2: <c>IconTintColorBehavior</c> tints the image, keeps it when Reactor
    /// changes the source, and a declared color change updates the same instance (BH5); B3: <c>TextValidationBehavior</c>'s
    /// invalid style shows on an Entry that declares no text color, and a declared color wins over it (BH8, both runs);
    /// B4: <c>EventToCommandBehavior</c>'s command runs once per tap beside Reactor's onClick. Every behavior is created
    /// once across the renders (BH1). Positive controls: the platform tint read before the change, the style read invalid.
    /// </summary>
    private static async Task BtToolkit(FixtureContext c, string variant)
    {
        ToolkitScreen.Clicks = ToolkitScreen.Commands = 0;
        foreach (var color in new[] { "plain", "declared-color" })
        {
            ToolkitScreen.Variant = color;
            c.Show(Component<ToolkitScreen>(), HostRegistry(variant));
            var image = await Loaded<CImage>(c, "bt-image");
            var entry = await Loaded<CEntry>(c, "bt-entry");
            await c.Settle(800);
            var tint = image.Behaviors.OfType<IconTintColorBehavior>().Single();
            Equal(MColors.Red, tint.TintColor, $"the declared tint at mount ({color})");
            BtPlatformTint(image, "R=255, G=0, B=0", $"the platform tint at mount ({color})");

            ToolkitScreen.SetSource!(1);
            await c.Settle(800);
            Check(ReferenceEquals(tint, image.Behaviors.OfType<IconTintColorBehavior>().Single()), $"the same tint behavior after a source change ({color})");
            BtPlatformTint(image, "R=255, G=0, B=0", $"the platform tint after Reactor changed the source ({color})");

            ToolkitScreen.SetTint!(MColors.Blue);
            await c.Settle(800);
            Check(ReferenceEquals(tint, image.Behaviors.OfType<IconTintColorBehavior>().Single()), $"the same tint behavior after a color change ({color})");
            Equal(MColors.Blue, tint.TintColor, $"the updated tint (BH5, {color})");
            BtPlatformTint(image, "R=0, G=0, B=255", $"the platform tint after the declared color changed ({color})");

            var validation = entry.Behaviors.OfType<TextValidationBehavior>().Single();
            Platform.Type(entry, "zz");
            await c.Settle(800);
            Check(!validation.IsValid, $"'zz' is invalid ({color})");
            Check(entry.Style == ToolkitScreen.Invalid, $"the behavior applied its invalid style ({color})");
            ToolkitScreen.Bump!();
            await c.Settle(500);
            Check(entry.Style == ToolkitScreen.Invalid, $"an unrelated render left the behavior's style ({color})");
            if (color == "plain") Equal(MColors.Red, entry.TextColor, "the invalid style's color shows (the Entry declares none)");
            else Equal(MColors.Green, entry.TextColor, "the declared color wins over the style (BH8)");
            Check(ReferenceEquals(validation, entry.Behaviors.OfType<TextValidationBehavior>().Single()), $"one validation behavior across the renders ({color})");

            var button = await Loaded<IButton>(c, "bt-button");
            var (clicks, commands) = (ToolkitScreen.Clicks, ToolkitScreen.Commands);
            Platform.Tap(button);
            await c.Settle(400);
            Equal(clicks + 1, ToolkitScreen.Clicks, $"Reactor's onClick ran once ({color})");
            Equal(commands + 1, ToolkitScreen.Commands, $"the behavior's command ran once ({color})");
            Equal(1, ((CButton)button).Behaviors.Count, $"one behavior on the button ({color})");

            c.Unmount();
            await c.Settle(300);
            Equal(0, image.Behaviors.Count + entry.Behaviors.Count + ((CButton)button).Behaviors.Count, $"every Reactor behavior detached at unmount ({color})");
        }
    }

    private static void BtPlatformTint(CImage image, string rgb, string what)
    {
#if IOS || MACCATALYST
        var read = IopTint(image);
        Check(read.Contains(rgb, StringComparison.Ordinal) && read.Contains("AlwaysTemplate", StringComparison.Ordinal), $"{what}: {read}");
#elif ANDROID
        var read = IopTint(image);
        Check(read.Contains("PorterDuffColorFilter", StringComparison.Ordinal), $"{what}: {read}");
#else
        // No platform reader here (spec 907 §4.7's Windows column): the behavior's own color is the oracle.
        IopDump(what, ["no platform reader on this platform; the behavior's TintColor is the oracle"]);
#endif
    }

    // ── Behaviors_Toolkit_StatusBar (B5 through a page's .Behavior) ─────────

    /// <summary>
    /// <c>StatusBarBehavior</c> through <c>Page(...).Behavior</c> (iOS and Android only, CA1416): attached once across renders,
    /// detached when the declaration goes (the status bar itself isn't restored: B5, documented). On iOS its status bar view
    /// shows (the platform's positive control); on Android 15+ edge-to-edge it shows nothing (B5, §2.2.9).
    /// </summary>
    private static async Task BtStatusBar(FixtureContext c)
    {
#if (IOS && !MACCATALYST) || ANDROID
        var attached = 0;
        Element Tree(int n, bool declared)
        {
            var page = Page("status", VStack(Label($"status {n}").AutomationId("sb-top")));
            return declared ? page.Behavior(() => { attached++; return new StatusBarBehavior(); }, b => b.StatusBarColor = MColors.Purple) : page;
        }
        c.Show(Tree(0, true));
        await Loaded<IView>(c, "sb-top");
        await c.Settle(600);
        var page = (Page)c.Window.Page!;
        var behavior = page.Behaviors.OfType<StatusBarBehavior>().Single();
        c.Render(Tree(1, true));
        c.Render(Tree(2, true));
        await c.Settle(400);
        Equal(1, attached, "one StatusBarBehavior across three renders");
        Check(ReferenceEquals(behavior, page.Behaviors.OfType<StatusBarBehavior>().Single()), "the same instance");
        Equal(MColors.Purple, behavior.StatusBarColor, "the declared color");
#if IOS && !MACCATALYST
        var shown = IopStatusBarRead(c.Window);
        Check(shown.Contains("StatusBarView", StringComparison.Ordinal), $"the status bar view shows: {shown}");
#endif
        c.Render(Tree(3, false));
        await c.Settle(400);
        Equal(0, page.Behaviors.Count, "the behavior was removed with its declaration");
#else
        await Task.CompletedTask;
        throw new SkipException("StatusBarBehavior is iOS and Android only (CA1416)");
#endif
    }

    // ── Alerts_Toolkit (T1, T2b; TS1–TS3) ───────────────────────────────────

    private sealed class ToastFromEffect : Component
    {
        public static Exception? Failure;
        public static bool Shown;

        public override Element Render()
        {
            UseEffect(() =>
            {
                _ = ShowAsync();
                return () => { };
            }, []);
            return Label("toast").AutomationId("at-top");
        }

        private static async Task ShowAsync()
        {
            try
            {
                await Toast.Make("from a Reactor effect", ToastDuration.Short).Show();
                Shown = true;
            }
            catch (Exception ex)
            {
                Failure = ex;
            }
        }
    }

    /// <summary>
    /// TS1: <c>Toast.Make(…).Show()</c> from a Reactor effect needs no API: it completes without error, and on Apple its
    /// overlay shows (the platform's reader; Android's is a system toast outside the app's views, T1).
    /// </summary>
    // Spec 907 §4.7: measured, CommunityToolkit's Toast and Snackbar throw inside the toolkit in an unpackaged Windows app
    // (this one), so on Windows these fixtures skip, inventoried in windows-skips.tsv (the orchestrator's decision).
    private const string ToolkitAlertsWindows = "CommunityToolkit defect on unpackaged Windows, pending upstream (spec 907 §9)";

    private static async Task AtToast(FixtureContext c)
    {
#if WINDOWS
        await Task.CompletedTask;
        throw new SkipException(ToolkitAlertsWindows);
#else
        ToastFromEffect.Failure = null;
        ToastFromEffect.Shown = false;
        c.Show(Component<ToastFromEffect>());
        await Loaded<IView>(c, "at-top");
        await c.WaitFor(() => ToastFromEffect.Shown || ToastFromEffect.Failure is not null, "the toast's Show to complete", 8000);
        Check(ToastFromEffect.Failure is null, $"Show raised nothing: {ToastFromEffect.Failure}");
#if IOS || MACCATALYST
        var overlays = IopOverlays(c.Window);
        Check(overlays.Contains("AlertView", StringComparison.Ordinal), $"the toast's overlay shows: [{overlays}]");
#endif
        await c.Settle(2500);
#endif
    }

    /// <summary>
    /// TS2, TS3 (T2b): a 10 s Snackbar anchored to a Reactor label through a ref (TS2). Control: the anchor intact, still
    /// shown at 2.5 s. Case: the anchor unmounted at 1 s, still shown at 2.5 s, no <c>Dismissed</c>, no error (TS3's promise).
    /// Then <c>Dismiss()</c> raises <c>Dismissed</c> (the instrument's positive control).
    /// </summary>
    private static async Task AtSnackbar(FixtureContext c, string variant)
    {
#if WINDOWS
        await Task.CompletedTask;
        throw new SkipException(ToolkitAlertsWindows);
#else
        var events = new List<string>();
        void Shown(object? s, EventArgs e) { lock (events) events.Add("Shown"); }
        void Dismissed(object? s, EventArgs e) { lock (events) events.Add("Dismissed"); }
        string Events() { lock (events) return string.Join(", ", events); }
        Snackbar.Shown += Shown;
        Snackbar.Dismissed += Dismissed;
        try
        {
            var anchorRef = TypedElementRef.Create<IView>();
            Element Tree(bool anchor) => VStack(Label("t2b").AutomationId("as-top"),
                anchor ? Label("anchor").AutomationId("as-anchor").Margin(0, 200, 0, 0).Ref(anchorRef) : null);
            foreach (var unmount in new[] { false, true })
            {
                c.Show(Tree(true), HostRegistry(variant));
                await Loaded<IView>(c, "as-anchor");
                await c.Settle(300);
                lock (events) events.Clear();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var bar = Snackbar.Make(unmount ? "anchor unmounted at 1 s" : "anchor intact", null, "OK", TimeSpan.FromSeconds(10), anchor: anchorRef.Current);
                await bar.Show();
                await Task.Delay(Math.Max(0, 1000 - (int)clock.ElapsedMilliseconds));
                if (unmount) c.Render(Tree(false));
                await Task.Delay(Math.Max(0, 2500 - (int)clock.ElapsedMilliseconds));
                var what = unmount ? "the anchor unmounted at 1 s" : "the anchor intact (control)";
                Check(Snackbar.IsShown, $"{what}: still shown at {clock.ElapsedMilliseconds} ms; events [{Events()}]");
                Check(Events() == "Shown", $"{what}: shown once, not dismissed: [{Events()}]");
                if (unmount) Check(anchorRef.Current is null, "the anchor's ref was released at its unmount");
                await bar.Dismiss();
                await c.WaitFor(() => { lock (events) return events.Contains("Dismissed"); }, $"{what}: Dismiss() to raise Dismissed (the instrument)", 5000);
                c.Unmount();
                await c.Settle(300);
            }
        }
        finally
        {
            Snackbar.Shown -= Shown;
            Snackbar.Dismissed -= Dismissed;
        }
#endif
    }
}
#endif
