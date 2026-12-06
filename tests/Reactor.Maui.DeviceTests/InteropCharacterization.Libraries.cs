#if REACTOR_INTEROP
using System.Collections;
using System.Reflection;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.Core;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Maps;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;
using Syncfusion.Maui.Toolkit.Charts;
using Syncfusion.Maui.Toolkit.SegmentedControl;
using Syncfusion.Maui.Toolkit.Shimmer;
using Syncfusion.Maui.Toolkit.TextInputLayout;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using CEntry = Microsoft.Maui.Controls.Entry;
using CImage = Microsoft.Maui.Controls.Image;
using CLabel = Microsoft.Maui.Controls.Label;
using CContentView = Microsoft.Maui.Controls.ContentView;
using MColors = Microsoft.Maui.Graphics.Colors;
using Map = Microsoft.Maui.Controls.Maps.Map;

namespace Reactor.Maui.DeviceTests;

// Spec 907 §2 (4f): the rows that host third-party libraries (CommunityToolkit.Maui, BlazorWebView, HybridWebView, Syncfusion,
// SkiaSharp, Maps). ReactorInterop=true builds only. On demand: REACTOR_DEVICE_TEST_FILTER=Characterize_Iop.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> InteropLibraryFixtures() =>
    [
        new("Characterize_Iop_B2_IconTint", IopIconTint, 90, OnDemand: true),
        new("Characterize_Iop_B3_TextValidation [native]", IopTextValidationNative, 90, OnDemand: true),
        .. new[] { "plain", "declared-color" }.Select(v => new Fixture($"Characterize_Iop_B3_TextValidation [{v}]", c => IopTextValidation(c, v), 90, OnDemand: true)),
        new("Characterize_Iop_B4_EventToCommand", IopEventToCommand, 60, OnDemand: true),
        new("Characterize_Iop_B5_StatusBar", IopStatusBar, 60, OnDemand: true),
        new("Characterize_Iop_T1_Toast", IopToast, 90, OnDemand: true),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_T2_Snackbar [{v}]", c => IopSnackbar(c, v), 120, OnDemand: true)),
        new("Characterize_Iop_H1_HybridWebView", IopHybrid, 120, OnDemand: true),
        new("Characterize_Iop_W1_BlazorWebView", IopBlazor, 150, OnDemand: true),
        new("Characterize_Iop_X1_Census", IopCensus, 60, OnDemand: true),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_X2_Syncfusion [{v}]", c => IopSyncfusion(c, v), 150, OnDemand: true)),
        .. new[] { "controls", "direct" }.Select(v => new Fixture($"Characterize_Iop_X3_SkiaSharp [{v}]", c => IopSkia(c, v), 90, OnDemand: true)),
        new("Characterize_Iop_X4_Maps", IopMaps, 120, OnDemand: true),
    ];

    // ── B2–B5: CommunityToolkit behaviors on Reactor views ─────────────────

    /// <summary>
    /// B2: IconTintColorBehavior on a Reactor Image, added once (a mount-only emulation: .Set guarded by a type check).
    /// The platform tint; after Reactor changes the source; after the behavior's color changes.
    /// </summary>
    private static async Task IopIconTint(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            IconTintColorBehavior? behavior = null;
            CImage? image = null;
            Element Tree(string source) => VStack(Label("b2").AutomationId("b2-top"),
                Image(IopPng(source)).AutomationId("b2-image").Width(64).Height(64)
                    .Set<ImageElement, CImage>(v =>
                    {
                        image = v;
                        if (v.Behaviors.OfType<IconTintColorBehavior>().Any()) return;
                        v.Behaviors.Add(behavior = new IconTintColorBehavior { TintColor = MColors.Red });
                    }));
            c.Show(Tree("a"));
            await Loaded<IView>(c, "b2-image");
            await c.Settle(800);
            log.Add($"attached: {IopTint(image!)}; behaviors {image!.Behaviors.Count}");
            c.Render(Tree("b"));
            await c.Settle(800);
            log.Add($"Reactor changed the source: {IopTint(image)}");
            behavior!.TintColor = MColors.Blue;
            await c.Settle(500);
            log.Add($"the behavior's color changed to blue: {IopTint(image)}");
            Check(image.Handler is not null, "the image was connected");
        }
        finally
        {
            IopDump("B2 IconTintColorBehavior", log);
        }
    }

    private static ImageSource IopPng(string which)
    {
        var bytes = which == "a" ? TestPng.Solid(32, 32, 0, 0, 0) : TestPng.Solid(32, 32, 40, 40, 40);
        return ImageSource.FromStream(() => new MemoryStream(bytes));
    }

    private static string IopTint(CImage image)
    {
#if IOS || MACCATALYST
        var iv = image.Handler?.PlatformView as UIKit.UIImageView;
        return $"UIImageView tint {iv?.TintColor}, rendering mode {iv?.Image?.RenderingMode}";
#elif ANDROID
        var iv = image.Handler?.PlatformView as Android.Widget.ImageView;
        return $"ImageView color filter {(iv?.ColorFilter is null ? "null" : iv.ColorFilter.GetType().Name)}";
#else
        return "?";
#endif
    }

    private sealed class ValidatedEntry : Component
    {
        public static string Variant = "plain";
        public static Action? Bump;
        public override Element Render()
        {
            var (text, setText) = UseState("");
            var (n, setN) = UseState(0);
            Bump = () => setN(n + 1);
            var entry = Entry(text, setText).AutomationId("b3-entry");
            if (Variant == "declared-color") entry = entry.TextColor(MColors.Green);
            return VStack(Label($"render {n}").AutomationId("b3-render"), entry.Set<EntryElement, Microsoft.Maui.Controls.Entry>(v =>
            {
                if (v.Behaviors.OfType<TextValidationBehavior>().Any()) return;
                v.Behaviors.Add(new TextValidationBehavior
                {
                    RegexPattern = "^#(?:[0-9a-fA-F]{3}){1,2}$",
                    Flags = ValidationFlags.ValidateOnValueChanged,
                    InvalidStyle = new Style(typeof(Microsoft.Maui.Controls.Entry)) { Setters = { new Setter { Property = Microsoft.Maui.Controls.Entry.TextColorProperty, Value = MColors.Red } } },
                });
            }));
        }
    }

    /// <summary>
    /// B3: TextValidationBehavior (DeveloperBalance's InvalidStyle) on a controlled Reactor Entry: typing invalid text, the
    /// behavior's IsValid and the Style it sets; then an unrelated Reactor render; with and without a declared TextColor.
    /// </summary>
    private static async Task IopTextValidation(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            ValidatedEntry.Variant = variant;
            c.Show(Component<ValidatedEntry>());
            var entry = await Loaded<IEntry>(c, "b3-entry");
            var view = (Microsoft.Maui.Controls.Entry)entry;
            var behavior = view.Behaviors.OfType<TextValidationBehavior>().Single();
            await c.Settle(300);
            Platform.Type(entry, "zz");
            await c.Settle(800);
            log.Add($"typed 'zz': IsValid {behavior.IsValid}; Style is the invalid style {view.Style == behavior.InvalidStyle}; TextColor {view.TextColor}; platform {IopTextColor(entry)}");
            ValidatedEntry.Bump!();
            await c.Settle(500);
            log.Add($"after an unrelated render: Style is the invalid style {view.Style == behavior.InvalidStyle}; TextColor {view.TextColor}; platform {IopTextColor(entry)}");
            Platform.Type(entry, "#fff");
            await c.Settle(800);
            log.Add($"typed '#fff': IsValid {behavior.IsValid}; Style {(view.Style is null ? "null" : view.Style == behavior.InvalidStyle ? "invalid" : "other")}; TextColor {view.TextColor}; platform {IopTextColor(entry)}");
            Check(view.Behaviors.Count == 1, "one behavior across renders");
        }
        finally
        {
            IopDump($"B3 TextValidationBehavior [{variant}]", log);
        }
    }

    /// <summary>B3 [native]: the same behavior on a plain MAUI Entry, typed into the same way: MAUI's own outcome, the baseline.</summary>
    private static async Task IopTextValidationNative(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            var entry = new CEntry { AutomationId = "b3n-entry" };
            var behavior = new TextValidationBehavior
            {
                RegexPattern = "^#(?:[0-9a-fA-F]{3}){1,2}$",
                Flags = ValidationFlags.ValidateOnValueChanged,
                InvalidStyle = new Style(typeof(CEntry)) { Setters = { new Setter { Property = CEntry.TextColorProperty, Value = MColors.Red } } },
            };
            entry.Behaviors.Add(behavior);
            c.ShowNative(new VerticalStackLayout { Children = { entry } });
            await Loaded<IEntry>(c, "b3n-entry");
            await c.Settle(300);
            Platform.Type(entry, "zz");
            await c.Settle(800);
            log.Add($"typed 'zz': IsValid {behavior.IsValid}; Style is the invalid style {entry.Style == behavior.InvalidStyle}; TextColor {entry.TextColor}; platform {IopTextColor(entry)}");
            Platform.Type(entry, "#fff");
            await c.Settle(800);
            log.Add($"typed '#fff': IsValid {behavior.IsValid}; Style {(entry.Style is null ? "null" : entry.Style == behavior.InvalidStyle ? "invalid" : "other")}; TextColor {entry.TextColor}; platform {IopTextColor(entry)}");
            Check(true, "logged");
        }
        finally
        {
            IopDump("B3 TextValidationBehavior [native]", log);
        }
    }

    private static string IopTextColor(IView view)
    {
#if IOS || MACCATALYST
        return $"{(view.Handler?.PlatformView as UIKit.UITextField)?.TextColor}";
#elif ANDROID
        return $"{(view.Handler?.PlatformView as Android.Widget.EditText)?.CurrentTextColor:X}";
#else
        return "?";
#endif
    }

    /// <summary>B4: EventToCommandBehavior (EventName Clicked) on a Reactor button: the command runs on a tap.</summary>
    private static async Task IopEventToCommand(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            var commands = 0;
            var clicks = 0;
            c.Show(VStack(Button("tap", () => clicks++).AutomationId("b4-button").Set<ButtonElement, Microsoft.Maui.Controls.Button>(v =>
            {
                if (v.Behaviors.OfType<EventToCommandBehavior>().Any()) return;
                v.Behaviors.Add(new EventToCommandBehavior { EventName = nameof(Microsoft.Maui.Controls.Button.Clicked), Command = new Command(() => commands++) });
            })));
            var button = await Loaded<IButton>(c, "b4-button");
            Platform.Tap(button);
            await c.Settle(300);
            log.Add($"one tap: Reactor's onClick {clicks}, the behavior's command {commands}");
            Check(clicks == 1, "the tap instrument clicked the button");
        }
        finally
        {
            IopDump("B4 EventToCommandBehavior", log);
        }
    }

    /// <summary>B5: StatusBarBehavior on the fixture's page: what it changes on the platform, or the error it raises.</summary>
    private static async Task IopStatusBar(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            c.Show(VStack(Label("b5").AutomationId("b5-top")));
            await Loaded<IView>(c, "b5-top");
            var page = c.Window.Page!;
            var before = IopStatusBarRead(c.Window);
            Exception? error = null;
            var behavior = new StatusBarBehavior { StatusBarColor = MColors.Purple, StatusBarStyle = StatusBarStyle.LightContent };
            try
            {
                page.Behaviors.Add(behavior);
                await c.Settle(600);
            }
            catch (Exception ex) { error = ex; }
            log.Add($"before {before}; after {IopStatusBarRead(c.Window)}; error {error?.GetType().Name}: {error?.Message}");
            page.Behaviors.Remove(behavior);
            await c.Settle(300);
            log.Add($"removed: {IopStatusBarRead(c.Window)}");
            Check(true, "logged");
        }
        finally
        {
            IopDump("B5 StatusBarBehavior", log);
        }
    }

    private static string IopStatusBarRead(Window window)
    {
#if IOS || MACCATALYST
        var w = window.Handler?.PlatformView as UIKit.UIWindow;
        var top = w?.Subviews.Concat(w.RootViewController?.View?.Subviews ?? []).Where(v => (double)v.Frame.Y <= 1 && (double)v.Frame.Height is > 0 and < 80 && v.BackgroundColor is not null)
            .Select(v => $"{v.GetType().Name}({v.BackgroundColor})");
        return $"statusbar views [{string.Join(", ", top ?? [])}]";
#elif ANDROID
        var activity = window.Handler?.PlatformView as Android.App.Activity;
#pragma warning disable CA1422
        return $"StatusBarColor {activity?.Window?.StatusBarColor:X}";
#pragma warning restore CA1422
#else
        return "?";
#endif
    }

    // ── T1, T2: Toast and Snackbar ─────────────────────────────────────────

    private static async Task IopToast(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            c.Show(VStack(Label("t1").AutomationId("t1-top")));
            await Loaded<IView>(c, "t1-top");
            var before = IopOverlays(c.Window);
            var toast = Toast.Make("hello from the toast", ToastDuration.Short);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await toast.Show();
            var shown = IopOverlays(c.Window);
            log.Add($"Show returned after {clock.ElapsedMilliseconds} ms; overlays before [{before}] after [{shown}]");
            await c.Settle(4000);
            log.Add($"after 4 s: overlays [{IopOverlays(c.Window)}]");
            // A toast whose page is replaced while it shows.
            await Toast.Make("toast across a render", ToastDuration.Long).Show();
            c.Render(VStack(Label("t1 replaced").AutomationId("t1-replaced")));
            await c.Settle(500);
            log.Add($"a render while a long toast shows: overlays [{IopOverlays(c.Window)}]; unhandled {c.UnhandledErrors.Count}");
            Check(true, "logged");
        }
        finally
        {
            IopDump("T1 Toast", log);
        }
    }

    /// <summary>T2: a Snackbar anchored to a Reactor label; its events, where it shows, and its anchor unmounted while it shows.</summary>
    private static async Task IopSnackbar(FixtureContext c, string variant)
    {
        var log = new List<string>();
        var events = new List<string>();
        void Shown(object? s, EventArgs e) => events.Add("Shown");
        void Dismissed(object? s, EventArgs e) => events.Add("Dismissed");
        Snackbar.Shown += Shown;
        Snackbar.Dismissed += Dismissed;
        try
        {
            var registry = variant == "direct" ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();
            Element Tree(bool anchor) => VStack(Label("t2").AutomationId("t2-top"), anchor ? Label("anchor").AutomationId("t2-anchor").Margin(0, 200, 0, 0) : null);
            c.Show(Tree(true), registry);
            var anchor = await Loaded<IView>(c, "t2-anchor");
            var actions = 0;
            var snackbar = Snackbar.Make("snack", () => actions++, "Undo", TimeSpan.FromSeconds(3), anchor: anchor);
            Exception? error = null;
            try { await snackbar.Show(); } catch (Exception ex) { error = ex; }
            await c.Settle(500);
            log.Add($"anchored to a {anchor.GetType().Name}: error {error?.GetType().Name} {error?.Message}; events {IopTake(events)}; overlays [{IopOverlays(c.Window)}]; anchor frame {Platform.WindowFrame(anchor)}");
            await c.Settle(3500);
            log.Add($"after its 3 s: events {IopTake(events)}");
            var second = Snackbar.Make("snack 2", null, "OK", TimeSpan.FromSeconds(4), anchor: anchor);
            await second.Show();
            await c.Settle(300);
            c.Render(Tree(false));
            await c.Settle(4500);
            log.Add($"anchor unmounted while shown: events {IopTake(events)}; unhandled {c.UnhandledErrors.Count}; app alive");
            Check(true, "logged");
        }
        finally
        {
            Snackbar.Shown -= Shown;
            Snackbar.Dismissed -= Dismissed;
            IopDump($"T2 Snackbar [{variant}]", log);
        }
    }

    private static string IopOverlays(Window window)
    {
#if IOS || MACCATALYST
        var names = new List<string>();
        foreach (var scene in UIKit.UIApplication.SharedApplication.ConnectedScenes)
            if (scene is UIKit.UIWindowScene ws)
                foreach (var w in ws.Windows)
                    IopWalk(w, 0, names);
        return string.Join(", ", names.Distinct());
#elif ANDROID
        var names = new List<string>();
        if ((window.Handler?.PlatformView as Android.App.Activity)?.Window?.DecorView is { } decor) IopWalk(decor, 0, names);
        return string.Join(", ", names.Distinct());
#else
        return "?";
#endif
    }

#if IOS || MACCATALYST
    private static void IopWalk(UIKit.UIView v, int depth, List<string> names)
    {
        var n = v.GetType().FullName ?? "";
        if (n.Contains("Toast", StringComparison.OrdinalIgnoreCase) || n.Contains("Snackbar", StringComparison.OrdinalIgnoreCase) || n.Contains("Alert", StringComparison.OrdinalIgnoreCase) || n.Contains("Popup", StringComparison.OrdinalIgnoreCase))
            names.Add($"{v.GetType().Name}@{v.Frame.Y:0}");
        if (depth < 30) foreach (var s in v.Subviews) IopWalk(s, depth + 1, names);
    }
#elif ANDROID
    private static void IopWalk(Android.Views.View v, int depth, List<string> names)
    {
        var n = v.GetType().FullName ?? "";
        if (n.Contains("Snackbar", StringComparison.OrdinalIgnoreCase) || n.Contains("Toast", StringComparison.OrdinalIgnoreCase))
            names.Add($"{v.GetType().Name}");
        if (depth < 30 && v is Android.Views.ViewGroup g)
            for (var i = 0; i < g.ChildCount; i++) if (g.GetChildAt(i) is { } ch) IopWalk(ch, depth + 1, names);
    }
#endif

    // ── H1: HybridWebView ──────────────────────────────────────────────────

    /// <summary>
    /// H1: HybridWebView hosted by ProtoNative: the page's ready message, a .NET → JS → .NET echo, EvaluateJavaScriptAsync;
    /// then removed (disconnected), a send after removal, and shown again (the same instance).
    /// </summary>
    private static async Task IopHybrid(FixtureContext c)
    {
        var log = new List<string>();
        var messages = new List<string>();
        try
        {
            var web = new HybridWebView { HybridRoot = "hybrid", HeightRequest = 200 };
            web.RawMessageReceived += (_, e) => { lock (messages) messages.Add(e.Message ?? "null"); };
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Element Tree(bool show) => VStack(Label("h1").AutomationId("h1-top"), show ? new ProtoNative(() => web) { Key = "web" } : null);
            c.Show(Tree(true), IopRegistry("controls"));
            await c.WaitFor(() => { lock (messages) return messages.Contains("ready"); }, "the page's ready message", 15000);
            log.Add($"ready after {clock.ElapsedMilliseconds} ms; handler {web.Handler?.GetType().Name} pv {web.Handler?.PlatformView?.GetType().Name}");
            web.SendRawMessage("ping");
            await c.WaitFor(() => { lock (messages) return messages.Contains("echo:ping"); }, "the echo", 5000);
            var sum = await web.EvaluateJavaScriptAsync("add(2, 3)");
            log.Add($"echo received; EvaluateJavaScriptAsync('add(2, 3)') = '{sum}'; messages [{string.Join(", ", messages)}]");
            lock (messages) messages.Clear();
            c.Render(Tree(false));
            await c.Settle(1000);
            Exception? afterRemoval = null;
            try { web.SendRawMessage("after removal"); } catch (Exception ex) { afterRemoval = ex; }
            log.Add($"removed: handler {(web.Handler is null ? "null" : "set")}; SendRawMessage after removal: {afterRemoval?.GetType().Name ?? "no error"} {afterRemoval?.Message}");
            c.Render(Tree(true));
            var reattached = await IopWaitQuietly(c, () => { lock (messages) return messages.Contains("ready"); }, 15000);
            log.Add($"shown again: the page loaded again (ready) {reattached}; messages [{string.Join(", ", messages)}]");
            Check(sum == "5", "EvaluateJavaScriptAsync returned the sum");
        }
        finally
        {
            IopDump("H1 HybridWebView", log);
        }
    }

    private static async Task<bool> IopWaitQuietly(FixtureContext c, Func<bool> condition, int timeoutMs)
    {
        try { await c.WaitFor(condition, "condition", timeoutMs); return true; }
        catch (CheckFailedException) { return false; }
    }

    // ── W1: BlazorWebView (PointOfSale's signature page) ───────────────────

    internal sealed class IopBlazorRoot : ComponentBase, IDisposable
    {
        public static readonly List<string> Log = [];
        [Inject] public InteropScoped Scoped { get; set; } = default!;
        [Inject] public InteropSingleton Singleton { get; set; } = default!;
        [Parameter] public string? Caption { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "h1");
            builder.AddContent(1, $"blazor {Caption}");
            builder.CloseElement();
        }

        protected override void OnAfterRender(bool firstRender)
        {
            lock (Log) Log.Add($"rendered(first {firstRender}) caption '{Caption}' scoped {Scoped.Id} singleton {Singleton.Id}");
        }

        public void Dispose() { lock (Log) Log.Add("disposed"); }
    }

    /// <summary>
    /// W1: a BlazorWebView with a root component that injects a scoped and a singleton service (PointOfSale's signature page
    /// shape), hosted by ProtoNative: renders, which scope its services come from, a Parameters change after it started,
    /// removal (disposal) and reattach.
    /// </summary>
    private static async Task IopBlazor(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            lock (IopBlazorRoot.Log) IopBlazorRoot.Log.Clear();
            var initialized = 0;
            var blazor = new BlazorWebView { HostPage = "wwwroot/index.html", HeightRequest = 200 };
            var root = new RootComponent { Selector = "#app", ComponentType = typeof(IopBlazorRoot), Parameters = new Dictionary<string, object?> { ["Caption"] = "one" } };
            blazor.RootComponents.Add(root);
            blazor.BlazorWebViewInitialized += (_, _) => initialized++;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Element Tree(bool show) => VStack(Label("w1").AutomationId("w1-top"), show ? new ProtoNative(() => blazor) { Key = "blazor" } : null);
            c.Show(Tree(true), IopRegistry("controls"));
            var rendered = await IopWaitQuietly(c, () => { lock (IopBlazorRoot.Log) return IopBlazorRoot.Log.Count > 0; }, 20000);
            var windowScoped = c.Window.Handler?.MauiContext?.Services.GetService<InteropScoped>()?.Id;
            var appSingleton = IPlatformApplication.Current?.Services.GetService<InteropSingleton>()?.Id;
            log.Add($"rendered {rendered} after {clock.ElapsedMilliseconds} ms; initialized {initialized}; component log [{string.Join("; ", IopBlazorRoot.Log)}]; window scope's scoped {windowScoped}, app singleton {appSingleton}");
            Exception? paramError = null;
            try { root.Parameters = new Dictionary<string, object?> { ["Caption"] = "two" }; } catch (Exception ex) { paramError = ex; }
            await c.Settle(1000);
            log.Add($"Parameters replaced after start: error {paramError?.GetType().Name} {paramError?.Message}; component log [{string.Join("; ", IopBlazorRoot.Log)}]");
            lock (IopBlazorRoot.Log) IopBlazorRoot.Log.Clear();
            c.Render(Tree(false));
            await c.Settle(1500);
            log.Add($"removed: handler {(blazor.Handler is null ? "null" : "set")}; component log [{string.Join("; ", IopBlazorRoot.Log)}]");
            lock (IopBlazorRoot.Log) IopBlazorRoot.Log.Clear();
            c.Render(Tree(true));
            var again = await IopWaitQuietly(c, () => { lock (IopBlazorRoot.Log) return IopBlazorRoot.Log.Any(l => l.StartsWith("rendered")); }, 20000);
            log.Add($"shown again (same instance): rendered {again}; initialized {initialized}; component log [{string.Join("; ", IopBlazorRoot.Log)}]");
            Check(rendered, "the Blazor component rendered");
        }
        finally
        {
            IopDump("W1 BlazorWebView", log);
        }
    }

    // ── X1–X4: third-party controls ────────────────────────────────────────

    /// <summary>
    /// X1: the shapes of the controls the ports use, by reflection: base chain, content property, bindable properties by
    /// kind (declared below MAUI's View/Layout/ContentView/TemplatedView), two-way defaults, events, a parameterless constructor.
    /// </summary>
    private static Task IopCensus(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            Type[] targets =
            [
                typeof(SfSegmentedControl), typeof(SfTextInputLayout), typeof(SfShimmer), typeof(SfCircularChart), typeof(SfCartesianChart),
                typeof(DoughnutSeries), typeof(SKCanvasView), typeof(Map), typeof(HybridWebView), typeof(BlazorWebView),
                typeof(CommunityToolkit.Maui.Views.AvatarView), typeof(CommunityToolkit.Maui.Views.DrawingView), typeof(CommunityToolkit.Maui.Views.Expander),
            ];
            var stops = new HashSet<Type> { typeof(View), typeof(Layout), typeof(CContentView), typeof(TemplatedView), typeof(Microsoft.Maui.Controls.Element), typeof(BindableObject), typeof(object) };
            foreach (var t in targets)
            {
                var chain = new List<string>();
                for (var b = t.BaseType; b is not null && chain.Count < 8; b = b.BaseType) chain.Add(b.Name);
                var props = new List<(string Name, Type Type, BindingMode Mode)>();
                for (var b = t; b is not null && !stops.Contains(b); b = b.BaseType)
                    foreach (var f in b.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                        if (f.FieldType == typeof(BindableProperty) && f.GetValue(null) is BindableProperty bp && !bp.IsReadOnly)
                            props.Add((bp.PropertyName, bp.ReturnType, bp.DefaultBindingMode));
                string Kind(Type type) =>
                    type == typeof(string) || type.IsPrimitive || type.IsEnum || type == typeof(decimal) || Nullable.GetUnderlyingType(type) is { } u && (u.IsPrimitive || u.IsEnum) ? "value"
                    : typeof(Color).IsAssignableFrom(type) || typeof(Brush).IsAssignableFrom(type) || type.Name.Contains("Paint") ? "color/brush"
                    : typeof(ImageSource).IsAssignableFrom(type) ? "image"
                    : typeof(IView).IsAssignableFrom(type) ? "view slot"
                    : typeof(DataTemplate).IsAssignableFrom(type) ? "template"
                    : typeof(System.Windows.Input.ICommand).IsAssignableFrom(type) ? "command"
                    : type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type) ? "collection"
                    : type == typeof(object) ? "object"
                    : type.IsValueType ? "struct" : "other";
                var byKind = props.GroupBy(p => Kind(p.Type)).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}");
                var twoWay = props.Where(p => p.Mode == BindingMode.TwoWay).Select(p => p.Name);
                var slots = props.Where(p => Kind(p.Type) is "view slot" or "template" or "collection").Select(p => $"{p.Name}:{p.Type.Name}");
                var events = t.GetEvents(BindingFlags.Public | BindingFlags.Instance).Where(e => e.DeclaringType is { } d && !stops.Contains(d) && d.Assembly == t.Assembly)
                    .Select(e => $"{e.Name}<{(e.EventHandlerType?.IsGenericType == true ? e.EventHandlerType.GetGenericArguments()[0].Name : e.EventHandlerType?.Name)}>");
                var content = t.GetCustomAttribute<ContentPropertyAttribute>(true)?.Name;
                var settable = t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.DeclaringType is { } d && !stops.Contains(d) && p.CanWrite && p.SetMethod!.IsPublic)
                    .Select(p => p.Name).Except(props.Select(p => p.Name)).ToList();
                var allEvents = t.GetEvents(BindingFlags.Public | BindingFlags.Instance).Select(e => e.Name).ToHashSet();
                var pairs = props.Select(p => p.Name).Where(n => allEvents.Contains(n + "Changed")).Select(n => $"{n}+{n}Changed");
                log.Add($"{t.FullName}: base {string.Join(" < ", chain)}; content property {content ?? "none"}; ctor() {t.GetConstructor(Type.EmptyTypes) is not null}; {{P}}+{{P}}Changed pairs [{string.Join(", ", pairs)}]\n" +
                    $"  bindable {props.Count} ({string.Join(", ", byKind)}); two-way [{string.Join(", ", twoWay)}]\n" +
                    $"  slots/collections [{string.Join(", ", slots)}]; CLR-only settable [{string.Join(", ", settable.Take(12))}{(settable.Count > 12 ? $", … {settable.Count}" : "")}]\n" +
                    $"  events [{string.Join(", ", events)}]");
            }
            Check(log.Count == targets.Length, "every target was read");
        }
        finally
        {
            IopDump("X1 census", log);
        }
        return Task.CompletedTask;
    }

    /// <summary>
    /// X2: Syncfusion's controls hosted by ProtoNative. SfSegmentedControl: SelectedIndex written from code (is
    /// SelectionChanged raised inside the write?). SfTextInputLayout: an Entry as its content directly, and wrapped in a
    /// ContentView (what a bridged direct child would be): does the layout see the text? SfShimmer and SfCircularChart:
    /// mount, update, size.
    /// </summary>
    private static async Task IopSyncfusion(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            SfSegmentedControl? seg = null;
            var segSetup = "";
            var selectionEvents = new List<string>();
            SfTextInputLayout? direct = null, wrapped = null;
            CEntry? directEntry = null, wrappedEntry = null;
            SfShimmer? shimmer = null;
            SfCircularChart? chart = null;
            DoughnutSeries? series = null;
            var data = new List<IopSlice> { new("a", 3), new("b", 5) };
            c.Show(VStack(8,
                Label("x2").AutomationId("x2-top"),
                new ProtoNative(() =>
                {
                    static List<SfSegmentItem> Items() => [new() { Text = "Light" }, new() { Text = "Dark" }, new() { Text = "System" }];
                    var s = seg = new SfSegmentedControl();
                    try
                    {
                        // As the ports' XAML does: the items and the selection set before the control has a parent.
                        s.ItemsSource = Items();
                        s.SelectedIndex = 0;
                        segSetup = "set before parenting";
                    }
                    catch (Exception ex)
                    {
                        segSetup = $"setting ItemsSource before parenting threw {ex.GetType().Name} at {ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}; ItemsSource now {(s.ItemsSource is null ? "null" : "set")}";
                        try { s.ItemsSource = null; } catch (Exception clear) { segSetup += $"; clearing threw {clear.GetType().Name}"; }
                        // Retried at the first of: a parent, a handler, Loaded; each logged.
                        void Retry(string when)
                        {
                            if (s.ItemsSource is not null) return;
                            try { s.ItemsSource = Items(); s.SelectedIndex = 0; segSetup += $"; at {when} (parent {(s.Parent is null ? "null" : "set")}, handler {(s.Handler is null ? "null" : "set")}): worked"; }
                            catch (Exception again) { segSetup += $"; at {when} (parent {(s.Parent is null ? "null" : "set")}, handler {(s.Handler is null ? "null" : "set")}): threw {again.GetType().Name}"; try { s.ItemsSource = null; } catch { } }
                        }
                        s.ParentChanged += (_, _) => Retry("ParentChanged");
                        s.HandlerChanged += (_, _) => Retry("HandlerChanged");
                        s.Loaded += (_, _) => Retry("Loaded");
                    }
                    s.SelectionChanged += (_, e) => selectionEvents.Add($"SelectionChanged({e.NewIndex}) inWrite {IopInWrite} phase {IopPhase} handler {(s.Handler is null ? "null" : "set")} loaded {s.IsLoaded}");
                    IopPhase = "created";
                    return s;
                }),
                new ProtoNative(() => direct = new SfTextInputLayout { Hint = "direct", Content = directEntry = new CEntry() }),
                new ProtoNative(() => wrapped = new SfTextInputLayout { Hint = "wrapped", Content = new CContentView { Content = wrappedEntry = new CEntry() } }),
                new ProtoNative(() => shimmer = new SfShimmer { IsActive = true, Content = new CLabel { Text = "shimmer content" }, HeightRequest = 40 }),
                new ProtoNative(() =>
                {
                    chart = new SfCircularChart { HeightRequest = 160 };
                    chart.Series.Add(series = new DoughnutSeries { ItemsSource = data, XBindingPath = nameof(IopSlice.Name), YBindingPath = nameof(IopSlice.Value) });
                    return chart;
                })), IopRegistry(variant));
            IopPhase = "Show returned";
            try
            {
                await c.WaitFor(() => c.TryFind<IView>(v => v.AutomationId == "x2-top") is { Handler.PlatformView: not null }, "'x2-top' to get a platform view", 15000);
            }
            catch (CheckFailedException)
            {
                var content = (c.Window.Page as ContentPage)?.Content;
                log.Add($"not mounted after 15 s: page {c.Window.Page?.GetType().Name}, content {content?.GetType().Name} handler {(content?.Handler is null ? "null" : "set")}; " +
                    $"tree [{IopTree(content as IVisualTreeElement, 0)}]; unhandled [{string.Join("; ", c.UnhandledErrors.Select(e => string.Join(" | ", e.ToString().Split('\n').Take(8).Select(l => l.Trim()))))}]; " +
                    $"created: segmented {seg is not null}, layouts {direct is not null}/{wrapped is not null}, shimmer {shimmer is not null}, chart {chart is not null}; events [{string.Join(", ", selectionEvents)}]");
                throw;
            }
            IopPhase = "loaded";
            await c.Settle(1200);
            IopPhase = "settled";
            log.Add($"segmented setup: {segSetup}");
            log.Add($"mounted: segmented {IopSize(seg)} handler {seg?.Handler?.GetType().Name}; layouts {IopSize(direct)} / {IopSize(wrapped)}; shimmer {IopSize(shimmer)}; chart {IopSize(chart)}; unhandled {c.UnhandledErrors.Count}");
            IopInWrite = true;
            seg!.SelectedIndex = 2;
            IopInWrite = false;
            await c.Settle(300);
            log.Add($"SelectedIndex written from code: [{string.Join(", ", selectionEvents)}]");
            directEntry!.Text = "typed";
            wrappedEntry!.Text = "typed";
            await c.Settle(500);
            log.Add($"SfTextInputLayout.Text with the Entry as content '{direct!.Text}', with the Entry wrapped in a ContentView '{wrapped!.Text}'");
            shimmer!.IsActive = false;
            series!.ItemsSource = new List<IopSlice> { new("a", 1), new("b", 1), new("c", 8) };
            await c.Settle(800);
            log.Add($"shimmer off, chart data replaced: unhandled {c.UnhandledErrors.Count}; chart {IopSize(chart)}");
            Check(seg.Handler is not null, "the segmented control was connected");
        }
        finally
        {
            IopDump($"X2 Syncfusion [{variant}]", log);
        }
    }

    private static string IopTree(IVisualTreeElement? e, int depth)
    {
        if (e is null || depth > 4) return "";
        var children = e.GetVisualChildren();
        var self = $"{e.GetType().Name}{((e as IView)?.Handler is null ? "(no handler)" : "")}";
        return children.Count == 0 ? self : $"{self}{{{string.Join(", ", children.Select(ch => IopTree(ch, depth + 1)))}}}";
    }

    private static bool IopInWrite;
    private static string IopPhase = "";

    internal sealed record IopSlice(string Name, double Value);

    /// <summary>X3: SKCanvasView hosted by ProtoNative: PaintSurface on mount, on InvalidateSurface, on a size change Reactor makes, without a size.</summary>
    private static async Task IopSkia(FixtureContext c, string variant)
    {
        var log = new List<string>();
        try
        {
            var paints = new List<string>();
            SKCanvasView? sized = null, unsized = null;
            Element Tree(double h) => VStack(Label("x3").AutomationId("x3-top"),
                new ProtoNative(() =>
                {
                    sized = new SKCanvasView();
                    sized.PaintSurface += (_, e) => paints.Add($"sized {e.Info.Width}x{e.Info.Height}");
                    return sized;
                }).Height(h),
                new ProtoNative(() =>
                {
                    unsized = new SKCanvasView();
                    unsized.PaintSurface += (_, e) => paints.Add($"unsized {e.Info.Width}x{e.Info.Height}");
                    return unsized;
                }));
            c.Show(Tree(100), IopRegistry(variant));
            await Loaded<IView>(c, "x3-top");
            await c.Settle(800);
            log.Add($"mount: [{string.Join(", ", paints)}]; sized {IopSize(sized)}, unsized {IopSize(unsized)}");
            paints.Clear();
            sized!.InvalidateSurface();
            await c.Settle(400);
            log.Add($"InvalidateSurface: [{string.Join(", ", paints)}]");
            paints.Clear();
            c.Render(Tree(150));
            await c.Settle(600);
            log.Add($"Reactor changed the height to 150: [{string.Join(", ", paints)}]");
            Check(true, "logged");
        }
        finally
        {
            IopDump($"X3 SkiaSharp [{variant}]", log);
        }
    }

    /// <summary>X4: a Maps Map hosted by ProtoNative: handler and platform view, a pin, MoveToRegion, removal.</summary>
    private static async Task IopMaps(FixtureContext c)
    {
        var log = new List<string>();
        try
        {
            Map? map = null;
            Exception? error = null;
            Element Tree(bool show) => VStack(Label("x4").AutomationId("x4-top"), show ? new ProtoNative(() =>
            {
                try
                {
                    map = new Map { HeightRequest = 240 };
                    map.Pins.Add(new Pin { Label = "Amsterdam", Location = new Location(52.37, 4.89) });
                }
                catch (Exception ex) { error = ex; map = null; }
                return (View?)map ?? new CLabel { Text = "map failed" };
            }) : null);
            try
            {
                c.Show(Tree(true), IopRegistry("controls"));
                await Loaded<IView>(c, "x4-top");
                await c.Settle(2000);
            }
            catch (Exception ex) { error ??= ex; }
            log.Add($"mounted: error {error?.GetType().Name} {error?.Message}; handler {map?.Handler?.GetType().Name} pv {map?.Handler?.PlatformView?.GetType().Name}; size {IopSize(map)}; unhandled [{string.Join("; ", c.UnhandledErrors.Select(e => e.Message))}]");
            if (map?.Handler is not null)
            {
                map.MoveToRegion(MapSpan.FromCenterAndRadius(new Location(52.37, 4.89), Distance.FromKilometers(2)));
                await c.Settle(1000);
                log.Add($"MoveToRegion: visible region {map.VisibleRegion?.Center.Latitude:0.00},{map.VisibleRegion?.Center.Longitude:0.00}");
                c.Render(Tree(false));
                await c.Settle(1000);
                log.Add($"removed: handler {(map.Handler is null ? "null" : "set")}");
            }
            Check(true, "logged");
        }
        finally
        {
            IopDump("X4 Maps", log);
        }
    }
}
#endif
