using System.Diagnostics;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using Microsoft.UI.Reactor.Maui.Testing;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MauiStack = Microsoft.Maui.Controls.VerticalStackLayout;

namespace Reactor.Maui.DeviceTests;

// Spec 905 §2.13's device rows the PR review found without a fixture (T1, T9): the style matrix through Reactor, the
// host-driven theme changes, shield ownership through Reactor, and registered fonts' spellings.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> LookReviewFixtures() =>
    [
        .. Renderers.Select(r => new Fixture($"Layouts_StyleMatrix [{r.Name}]", c => LayoutsStyleMatrix(c, r.Create(), r.Name == "direct"), 300)),
        new("Theme_SystemAppearance", ThemeSystemAppearance, 90),
        new("Theme_ForcedTheme", ThemeForcedTheme, 90),
        new("Bridges_ShieldOwnership [direct]", BridgesShieldOwnership, 120),
        .. Renderers.Select(r => new Fixture($"Fonts_Registered [{r.Name}]", c => FontsRegistered(c, r.Create()), 60)),
    ];

    private sealed class DeviceMatrixStage(FixtureContext c) : IStyleMatrixStage
    {
        public Application App => Application.Current!;

        public async Task Show(View root, View loaded)
        {
            c.ShowNative(root);
            await NativeLoaded(c, loaded);
        }

        public Task Settle(int milliseconds) => c.Settle(milliseconds);
    }

    /// <summary>
    /// §2.1.12's matrix through the registry's real factory against stock MAUI layouts, all five kinds: every case reads
    /// the same, and each mounts the exact stock type. The negative control: a plain subclass differs (once, on the
    /// vertical stack: the matrix is the same code on every kind).
    /// </summary>
    private static async Task LayoutsStyleMatrix(FixtureContext c, ElementHandlerRegistry registry, bool direct)
    {
        // Only on Windows, where the matrix crashed the process (spec 908 B300): the case reached, written before it runs.
        static void Starting(string what)
        {
            if (DeviceInfo.Platform == DevicePlatform.WinUI) Console.WriteLine($"#   matrix: {what}");
        }
        var stage = new DeviceMatrixStage(c);
        // B300: on Windows plain MAUI ends the process on two of the AbsoluteLayout kind's styled cases (C5's nested layout,
        // R1's sibling): MAUI's AbsoluteLayoutManager arranges a child with a size that a padding style made stale and
        // negative, and LayoutPanel.ArrangeOverride throws (an unhandled layout exception, 0xC000027B; the stock
        // candidate, no Reactor). Only those cases aren't run there, for any candidate, and they are counted below.
        static string? WindowsCrash(string kind, string name) =>
            OperatingSystem.IsWindows() && kind == "AbsoluteLayout" && (name.StartsWith("C5 ", StringComparison.Ordinal) || name.StartsWith("R1 ", StringComparison.Ordinal))
                ? "plain MAUI's Windows AbsoluteLayout throws on this case (B300)" : null;
        var roots = new List<ReactorRoot>();
        Layout ThroughRegistry(string kind)
        {
            object? native = null;
            var root = new ReactorRoot(registry, new MauiRenderScheduler(c.Window.Dispatcher), n => native = n);
            roots.Add(root);
            root.Render(LayoutStyleMatrix.Element(kind, forceControls: direct));
            Equal(LayoutStyleMatrix.Stock(kind).GetType(), native!.GetType(), $"{kind}: the exact stock type");
            return (Layout)native;
        }
        try
        {
            foreach (var kind in LayoutStyleMatrix.Kinds)
            {
                var stock = await LayoutStyleMatrix.Read(stage, kind, () => LayoutStyleMatrix.Stock(kind), name => Starting($"{kind} stock {name}"), WindowsCrash);
                var reactor = await LayoutStyleMatrix.Read(stage, kind, () => ThroughRegistry(kind), name => Starting($"{kind} reactor {name}"), WindowsCrash);
                var differs = LayoutStyleMatrix.Mismatches(stock, reactor);
                var notRun = stock.Where(r => r.Reading.StartsWith("n/a: ", StringComparison.Ordinal)).Select(r => r.Case.Split(' ')[0]).ToList();
                Note($"{kind}: {stock.Count} cases, {differs.Count} differ from stock{(differs.Count == 0 ? "" : ": " + string.Join("; ", differs))}" +
                    (notRun.Count == 0 ? "" : $"; not run (B300): {notRun.Count} [{string.Join(", ", notRun)}]"));
                Equal(0, differs.Count, $"{kind}: cases differing from stock");
                if (kind != LayoutStyleMatrix.Kinds[0]) continue;
                var subclass = LayoutStyleMatrix.Mismatches(stock, await LayoutStyleMatrix.Read(stage, kind, () => LayoutStyleMatrix.PlainSubclass(kind)));
                Note($"negative control, a plain subclass: {subclass.Count} differ ({string.Join(", ", subclass.Select(m => m.Split(' ')[0]))})");
                Check(subclass.Count > 0, "the plain subclass differs from stock (the matrix can fail)");
            }
        }
        finally
        {
            foreach (var root in roots) root.Unmount();
            c.Unmount();
            await c.Settle(200);
        }
    }

    // ── Host-driven theme changes (iPhone, iPad, Android) ──────────────────────────────────────────────────────────

    /// <summary>
    /// Asks the host to set the system appearance (<c>REACTOR-LOOK-TOGGLE-SYSTEM</c>, answered by run.sh with
    /// REACTOR_HOST_APPEARANCE=1) and waits until <paramref name="observed"/> holds. False when no host answered.
    /// </summary>
    private static async Task<bool> SystemAppearance(string target, Func<bool> observed, int timeoutMs = 12000)
    {
#if WINDOWS
        // Windows: the app sets the user's app theme itself (spec 908), as Settings does: the Personalize key, then the
        // broadcast MAUI's window listens to. RestoreSystemAppearance puts the run's original back.
        WinNative.SetAppsUseLightTheme(target == "light");
#else
        Console.WriteLine($"REACTOR-LOOK-TOGGLE-SYSTEM {target}");
#endif
        var clock = Stopwatch.StartNew();
        while (!observed() && clock.ElapsedMilliseconds < timeoutMs) await Task.Delay(16);
        return observed();
    }

    /// <summary>Windows: the user's app theme as the run found it (SystemAppearance changes it); elsewhere nothing.</summary>
    private static void RestoreSystemAppearance()
    {
#if WINDOWS
        WinNative.RestoreAppsUseLightTheme();
#endif
    }

    /// <summary>
    /// A theme change the platform starts (the system appearance, with <c>UserAppTheme</c> unspecified), both ways: a
    /// Reactor-themed label shows its new color in the same frame as a label with MAUI's own AppThemeBinding (§2.5 rule
    /// 6), and nothing is reported. Without a host it skips.
    /// </summary>
    private static async Task ThemeSystemAppearance(FixtureContext c)
    {
#if MACCATALYST
        await Task.CompletedTask;
        throw new SkipException("no host flips Mac Catalyst's appearance");
#else
        var app = Application.Current!;
        var original = app.UserAppTheme;
        var reports = new List<string>();
        LookReports.Observer = (operation, message) => { if (operation == "ThemeDivergence") reports.Add(message); };
        try
        {
            app.UserAppTheme = AppTheme.Unspecified;
            await c.Settle(300);
            c.Show(VStack(4,
                Label("reactor").TextColor(ThemedRedBlue).AutomationId("sys-reactor"),
                Label("bound").Set<LabelElement, MauiLabel>(l => l.SetAppThemeColor(MauiLabel.TextColorProperty, LightRed, DarkBlue)).AutomationId("sys-bound")),
                DirectHandlers.CreateRegistry());
            var reactor = await Loaded<IView>(c, "sys-reactor");
            var bound = c.ById<IView>("sys-bound");
            await c.WaitFor(() => bound.Handler is not null, "handlers");
            c.RootForTests!.ThemeProbe = new WindowThemeProbe(() => c.Window);
            for (var round = 0; round < 2; round++)
            {
                var from = app.RequestedTheme;
                var to = from == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
                var expected = Rgba.Of(to == AppTheme.Dark ? DarkBlue : LightRed);
                int reactorFrame = -1, boundFrame = -1;
                FrameWatch? watch = null;
                void Sample()
                {
                    var frame = watch?.Frames ?? 0;
                    if (reactorFrame < 0 && LookPlatform.TextColor(reactor) is { } r && r.Distance(expected) < 0.05) reactorFrame = frame;
                    if (boundFrame < 0 && LookPlatform.TextColor(bound) is { } b && b.Distance(expected) < 0.05) boundFrame = frame;
                }
                void OnChanged(object? sender, AppThemeChangedEventArgs e) => Sample();
                app.RequestedThemeChanged += OnChanged;
                watch = new FrameWatch(Sample);
                try
                {
                    if (!await SystemAppearance(to == AppTheme.Dark ? "dark" : "light", () => app.RequestedTheme == to))
                    {
                        // Windows: the apps theme changes (WinUI's theme follows), but MAUI neither announces it nor reads it
                        // back in step (no UISettings change event reaches the app, W36.3).
                        if (round == 0 && OperatingSystem.IsWindows())
                            throw new SkipException("MAUI's Windows app announces no system theme change made while it runs (W36.3)");
                        if (round == 0) throw new SkipException("no host flipped the system appearance (REACTOR-LOOK-TOGGLE-SYSTEM)");
                        throw new CheckFailedException("the host didn't flip the appearance back");
                    }
                    await c.Settle(800);
                }
                finally
                {
                    app.RequestedThemeChanged -= OnChanged;
                    watch.Dispose();
                }
                Note($"{from} → {to}: Reactor's label at frame {reactorFrame}, MAUI's bound label at frame {boundFrame}");
                Check(boundFrame >= 0, $"{to}: MAUI's bound label changed (the sampler's positive control)");
                Equal(boundFrame, reactorFrame, $"{to}: Reactor's label changes in MAUI's frame");
            }
            Equal(0, reports.Count, "a platform-started change: no divergence report");
        }
        finally
        {
            LookReports.Observer = null;
            app.UserAppTheme = original;
            RestoreSystemAppearance();
            c.Unmount();
            await c.Settle(300);
        }
#endif
    }

    /// <summary>
    /// §2.1.2's sequence: the system goes dark (Unspecified), the app forces Light, the system goes light while forced,
    /// and the app returns to Unspecified. iOS announces its stale Dark there while the platform shows Light: Reactor's
    /// views follow the announcement and the divergence is reported once; Android announces nothing and is correct.
    /// The two normal changes before it report nothing (the negative control). Without a host it skips.
    /// </summary>
    private static async Task ThemeForcedTheme(FixtureContext c)
    {
#if MACCATALYST
        await Task.CompletedTask;
        throw new SkipException("no host flips Mac Catalyst's appearance");
#else
        var app = Application.Current!;
        var original = app.UserAppTheme;
        var reports = new List<string>();
        LookReports.Observer = (operation, message) => { if (operation == "ThemeDivergence") reports.Add(message); };
        try
        {
            app.UserAppTheme = AppTheme.Unspecified;
            c.Show(VStack(Label("forced").TextColor(ThemedRedBlue).AutomationId("forced-label")), DirectHandlers.CreateRegistry());
            var label = await Loaded<IView>(c, "forced-label");
            c.RootForTests!.ThemeProbe = new WindowThemeProbe(() => c.Window);
            // Windows: MAUI announces no system theme change made while the app runs (W36.3), so the sequence can't run.
            if (OperatingSystem.IsWindows())
                throw new SkipException("MAUI's Windows app announces no system theme change made while it runs (W36.3)");
            if (app.RequestedTheme != AppTheme.Dark && !await SystemAppearance("dark", () => app.RequestedTheme == AppTheme.Dark))
                throw new SkipException("no host flipped the system appearance (REACTOR-LOOK-TOGGLE-SYSTEM)");
            await c.Settle(600);
            app.UserAppTheme = AppTheme.Light;
            await c.Settle(600);
            Equal(0, reports.Count, "the normal changes: no report");

            // The system goes light while the app forces Light: MAUI announces nothing, so wait for the host's flip.
            Console.WriteLine("REACTOR-LOOK-TOGGLE-SYSTEM light");
            await c.Settle(5000);
            var events = new List<AppTheme>();
            void OnChanged(object? sender, AppThemeChangedEventArgs e) => events.Add(e.RequestedTheme);
            app.RequestedThemeChanged += OnChanged;
            try
            {
                app.UserAppTheme = AppTheme.Unspecified;
                await c.Settle(1200);
            }
            finally
            {
                app.RequestedThemeChanged -= OnChanged;
            }
            var shown = LookPlatform.TextColor(label);
            Note($"back to Unspecified: events [{string.Join(", ", events)}], requested {app.RequestedTheme}, appearance {LookPlatform.Appearance(label)}, label {LookPlatform.Describe(shown)}, reports [{string.Join(" | ", reports)}]");
#if IOS
            Check(events.SequenceEqual([AppTheme.Dark]), "iOS announces its stale Dark");
            Check(shown!.Value.Distance(Rgba.Of(DarkBlue)) < 0.05, "Reactor's view follows the announcement");
            Equal(1, reports.Count, "the stale platform theme is reported once");
            Check(reports[0].Contains("platform appearance is Light", StringComparison.Ordinal), "as the platform's appearance");
#else
            // The flip's positive control: unforced, MAUI reads the system's Light.
            Equal(AppTheme.Light, app.RequestedTheme, "the system went light (the flip's positive control)");
            Equal(0, events.Count, "Android announces nothing (RequestedTheme was already Light)");
            Check(shown!.Value.Distance(Rgba.Of(LightRed)) < 0.05, "Reactor's view shows Light");
            Equal(0, reports.Count, "nothing to report");
#endif
        }
        finally
        {
            LookReports.Observer = null;
            app.UserAppTheme = original;
            RestoreSystemAppearance();
            c.Unmount();
            await c.Settle(300);
        }
#endif
    }

    // ── Shield ownership through Reactor (§2.1.13) ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// §2.1.13's five mutations with Reactor's live bridges and DirectViewHosts in the page and one bridge constructed
    /// next through a render: none takes a behavior attach, a probe-setter change or padding; the reports are the
    /// headless test's. The positive control: a bridge whose node shield was removed (application shield only) takes S1,
    /// S2, S4 and S5.
    /// </summary>
    private static async Task BridgesShieldOwnership(FixtureContext c)
    {
        var app = Application.Current!;
        var originalResources = app.Resources;
        var key = typeof(ReactorBridge).FullName!;
        // Both reserved keys: a scenario starts with neither, so the previous scenario's shields read as foreign to no one.
        string[] reserved = [key, typeof(DirectViewHost).FullName!];
        string Count(Layout l) => $"{CountingBehavior.Of(l)}/{StyleProbe.Of(l)}/{l.Padding.Left}";
        var reports = new List<string>();
        LookReports.Observer = (operation, message) => { if (operation.StartsWith("StyleShield", StringComparison.Ordinal)) reports.Add(message); };
        var scenarios = new (string Name, Action Mutate, string PositiveControl, string? Report)[]
        {
            ("S1", () => ((Style)app.Resources[key]).BasedOn = CountingLayoutStyle(typeof(Layout), true), "1/1/21", "modified"),
            ("S2", () =>
            {
                var shield = (Style)app.Resources[key];
                shield.Setters.Add(new Setter { Property = StyleProbe.MarkProperty, Value = 1 });
                shield.Behaviors.Add(new CountingBehavior());
            }, "1/0/0", "modified"),
            ("S3", () => app.Resources = new ResourceDictionary { CountingLayoutStyle(typeof(Layout), true) }, "0/0/0", null),
            ("S4", () =>
            {
                var replacement = new ResourceDictionary();
                replacement.MergedDictionaries.Add(new ResourceDictionary { CountingLayoutStyle(typeof(ReactorBridge), false) });
                app.Resources = replacement;
            }, "1/1/21", "has an entry under the reserved"),
            ("S5", () => app.Resources[key] = CountingLayoutStyle(typeof(ReactorBridge), false), "1/1/21", "has an entry under the reserved"),
        };
        Element Tree(bool next) => VStack(
            Label("a").AutomationId("own-a"),
            ScrollView(VStack(Label("in a scroll view"), Stepper(1))).Height(80),
            next ? Label("next").AutomationId("own-next") : null).OnTap(() => { });
        // Reactor's own nodes in the page; the positive control's bridge (a logical child of the page) apart.
        ReactorBridge? appOnly = null;
        List<Layout> Nodes() => [.. Walk((IVisualTreeElement)c.Window.Page!).Order.OfType<Layout>()
            .Where(n => (n is ReactorBridge || n.GetType().Name == "DirectViewHost") && !ReferenceEquals(n, appOnly))];
        try
        {
            foreach (var (name, mutate, positive, report) in scenarios)
            {
                if (!ReferenceEquals(app.Resources, originalResources)) app.Resources = originalResources;
                foreach (var k in reserved) app.Resources.Remove(k);
                StyleShields.ResetForTests();
                LookReports.ResetForTests();
                reports.Clear();
                c.Show(Tree(next: false), DirectHandlers.CreateRegistry());
                await Loaded<IView>(c, "own-a");
                await c.Settle(200);
                var live = Nodes();
                Check(live.Count >= 2, $"{name}: live bridges and hosts ({live.Count})");
                // The positive control: a bridge with only the application shield (its node shield removed).
                // Parented to the page, so no node shield is in its resource chain.
                appOnly = ReactorBridge.Create(new DirectLabel());
                appOnly.Resources = new ResourceDictionary();
                ((Microsoft.Maui.Controls.Element)c.Window.Page!).AddLogicalChild(appOnly);

                mutate();
                await c.Settle(200);
                foreach (var node in live) Equal("0/0/0", Count(node), $"{name}: live {node.GetType().Name} after the mutation");
                Note($"{name}: application-shield-only {Count(appOnly)} (expected {positive})");
                Equal(positive, Count(appOnly), $"{name}: the application-shield-only bridge (positive control)");

                c.Render(Tree(next: true));
                await Loaded<IView>(c, "own-next");
                await c.Settle(200);
                var after = Nodes();
                Check(after.Count > live.Count, $"{name}: a bridge constructed next ({after.Count} nodes)");
                foreach (var node in after) Equal("0/0/0", Count(node), $"{name}: {node.GetType().Name} after the next construction");
                Note($"{name}: reports [{string.Join(" | ", reports)}]");
                if (report is null) Equal(0, reports.Count, $"{name}: no report");
                else Check(reports.Count == 1 && reports[0].Contains(report, StringComparison.Ordinal), $"{name}: one report ({report})");
                ((Microsoft.Maui.Controls.Element)c.Window.Page!).RemoveLogicalChild(appOnly);
                c.Unmount();
                await c.Settle(100);
            }
        }
        finally
        {
            LookReports.Observer = null;
            if (!ReferenceEquals(app.Resources, originalResources)) app.Resources = originalResources;
            foreach (var k in reserved) app.Resources.Remove(k);
            StyleShields.ResetForTests();
            c.Unmount();
            await c.Settle(200);
        }
    }

    // ── Registered fonts (§2.10) ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Each spelling of a registered font (the alias and the file name) renders the
    /// face through Reactor: the font name and width equal a plain MAUI label's with the same spelling, and differ from
    /// the default font's (the positive control); none is reported.
    /// </summary>
    private static async Task FontsRegistered(FixtureContext c, ElementHandlerRegistry registry)
    {
        const string sample = "WWWW iiii Registered";
        // ("OpenSans-Regular" without its extension isn't a registered spelling: MAUI's Android FontManager can't load it.)
        string[] spellings = ["OpenSansRegular", "OpenSans-Regular.ttf"];
        var reports = new List<string>();
        LookReports.ResetForTests();
        FontEvidence.ResetForTests(null);
        LookReports.Observer = (operation, message) => { if (operation == "FontFamily") reports.Add(message); };
        try
        {
            var plain = new MauiStack { Spacing = 4 };
            plain.Add(new MauiLabel { Text = sample, AutomationId = "plain-default" });
            foreach (var spelling in spellings) plain.Add(new MauiLabel { Text = sample, FontFamily = spelling });
            c.ShowNative(plain);
            await NativeLoaded(c, (View)plain[^1]);
            await c.Settle(300);
            var plainFonts = plain.Cast<IView>().Select(v => (Font: LookPlatform.Font(v), Width: LookPlatform.TextWidth(v, sample))).ToArray();
            c.Unmount();
            await c.Settle(200);

            c.Show(VStack(4, [Label(sample).AutomationId("reg-default"), .. spellings.Select((s, i) => (Element)Label(sample).FontFamily(s).AutomationId($"reg-{i}"))]), registry);
            await Loaded<IView>(c, $"reg-{spellings.Length - 1}");
            await c.Settle(300);
            var defaultWidth = LookPlatform.TextWidth(c.ById<IView>("reg-default"), sample);
            for (var i = 0; i < spellings.Length; i++)
            {
                var view = c.ById<IView>($"reg-{i}");
                var (font, width) = (LookPlatform.Font(view), LookPlatform.TextWidth(view, sample));
                Note($"{spellings[i]}: Reactor {font} {width:0.0}, plain MAUI {plainFonts[i + 1].Font} {plainFonts[i + 1].Width:0.0}, default {defaultWidth:0.0}");
                Equal(plainFonts[i + 1].Font, font, $"{spellings[i]}: the face, as plain MAUI renders it");
                Close(plainFonts[i + 1].Width, width, $"{spellings[i]}: the width, as plain MAUI's", 0.5);
                Check(Math.Abs(width - defaultWidth) > 0.5, $"{spellings[i]}: not the default face");
            }
            Equal(0, reports.Count, "registered spellings aren't reported");
        }
        finally
        {
            LookReports.Observer = null;
            c.Unmount();
            await c.Settle(200);
        }
    }
}
