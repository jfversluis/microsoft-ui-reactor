using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MauiButton = Microsoft.Maui.Controls.Button;
using MauiEntry = Microsoft.Maui.Controls.Entry;
using MauiLabel = Microsoft.Maui.Controls.Label;
using MauiStack = Microsoft.Maui.Controls.VerticalStackLayout;

namespace Reactor.Maui.DeviceTests;

// Spec 905 §2.13 (4d-1): the look fixtures through Reactor's real registries.
public static partial class Fixtures
{
    private static IEnumerable<Fixture> LookFixtures() =>
    [
        .. Renderers.Select(r => new Fixture($"Theme_SameFrame [{r.Name}]", c => ThemeSameFrame(c, r.Create()), 60)),
        .. Renderers.Select(r => new Fixture($"Theme_LookPatchOnly [{r.Name}]", c => ThemeLookPatchOnly(c, r.Create()), 60)),
        .. Renderers.Select(r => new Fixture($"Theme_LiteralWins [{r.Name}]", c => ThemeLiteralWins(c, r.Create()), 60)),
        new("Theme_Divergence", ThemeDivergenceFixture, 60),
        new("Theme_Eligibility [direct]", ThemeEligibility, 60),
        .. Renderers.Select(r => new Fixture($"Theme_SwitchBeforeAttach [{r.Name}]", c => ThemeSwitchBeforeAttach(c, r.Create()), 60)),
        new("Styles_Parity", StylesParity, 60),
        new("Styles_Scopes", StylesScopes, 60),
        .. Renderers.Select(r => new Fixture($"Spacing_Presence [{r.Name}]", c => SpacingPresence(c, r.Create()), 60)),
        .. Renderers.Select(r => new Fixture($"Disabled_Inherited [{r.Name}]", c => DisabledInherited(c, r.Create()), 60)),
        .. Renderers.Select(r => new Fixture($"Disabled_MauiSource [{r.Name}]", c => DisabledMauiSource(c, r.Create()), 60)),
        .. Renderers.Select(r => new Fixture($"Enabling_CoincidentWrite [{r.Name}]", c => EnablingCoincidentWrite(c, r.Create()), 60)),
        new("Replacement_Lifetime [direct]", ReplacementLifetime, 60),
        new("Bridges_Lifecycle [direct]", BridgesLifecycle, 60),
        .. Renderers.Select(r => new Fixture($"Input_Transparency [{r.Name}]", c => InputTransparency(c, r.Create()), 120)),
        .. Renderers.Select(r => new Fixture($"Android_Defaults [{r.Name}]", c => AndroidDefaultsFixture(c, r.Create()), 90)),
        .. Renderers.Select(r => new Fixture($"Android_RepairHook [{r.Name}]", c => AndroidRepairHook(c, r.Create(), r.Name == "direct"), 120)),
        .. Renderers.Select(r => new Fixture($"Fonts_Evidence [{r.Name}]", c => FontsEvidence(c, r.Create()), 60)),
        .. LookReviewFixtures(),
    ];

    private static readonly AppThemeValue<Color> ThemedRedBlue = AppThemeValue.Of(LightRed, DarkBlue);

    private static async Task<AppTheme> StartLight(FixtureContext c)
    {
        var app = Application.Current!;
        var original = app.UserAppTheme;
        app.UserAppTheme = AppTheme.Light;
        await c.Settle(300);
        return original;
    }

    private static async Task Restore(FixtureContext c, AppTheme original)
    {
        Application.Current!.UserAppTheme = original;
        c.Unmount();
        await c.Settle(300);
    }

    /// <summary>
    /// Premise 1: a Reactor-themed label shows its new color at the same frame index as a label with MAUI's own
    /// AppThemeBinding (index 0: the synchronous read after the set). A UseAppTheme probe, re-rendered later, observed
    /// by a frame callback, is the sampler's positive control.
    /// </summary>
    private static async Task ThemeSameFrame(FixtureContext c, ElementHandlerRegistry registry)
    {
        var original = await StartLight(c);
        try
        {
            c.Show(VStack(4,
                Label("reactor").TextColor(ThemedRedBlue).AutomationId("same-reactor"),
                Label("bound").Set<LabelElement, MauiLabel>(l => l.SetAppThemeColor(MauiLabel.TextColorProperty, LightRed, DarkBlue)).AutomationId("same-bound"),
                Component<ThemeProbe>()), registry);
            var reactor = await Loaded<ILabel>(c, "same-reactor");
            var bound = c.ById<ILabel>("same-bound");
            var probe = c.ById<ILabel>("look-probe");
            await c.WaitFor(() => probe.Handler is not null && bound.Handler is not null, "handlers");
            var app = Application.Current!;
            for (var round = 0; round < 2; round++)
            {
                var target = Other(app.RequestedTheme);
                var expected = Rgba.Of(target == AppTheme.Dark ? DarkBlue : LightRed);
                var first = new Dictionary<string, int>();
                var acting = false;
                var actionFrame = 0;
                FrameWatch? watch = null;
                void Sample(int frame)
                {
                    foreach (var (name, view) in new[] { ("reactor", (IView)reactor), ("bound", bound), ("probe", probe) })
                        if (!first.ContainsKey(name) && LookPlatform.TextColor(view) is { } color && color.Distance(expected) < 0.05) first[name] = frame;
                }
                watch = new FrameWatch(() => { if (acting) Sample(watch!.Frames - actionFrame); });
                using (watch)
                {
                    actionFrame = watch.Frames;
                    app.UserAppTheme = target;
                    acting = true;
                    Sample(0);
                    await c.Settle(700);
                }
                Note($"round {round} → {target}: first frame reactor {first.GetValueOrDefault("reactor", -1)}, bound {first.GetValueOrDefault("bound", -1)}, probe {first.GetValueOrDefault("probe", -1)}");
                Equal(first.GetValueOrDefault("bound", -1), first.GetValueOrDefault("reactor", -2), "Reactor's frame equals MAUI's");
                Check(first.ContainsKey("probe"), "the probe's color was observed (the sampler's positive control)");
            }
        }
        finally
        {
            await Restore(c, original);
        }
    }

    /// <summary>
    /// Premise 2: a switch maps each themed property once per view and nothing else; a themed Entry's native drift
    /// isn't restored. Positive control: a Text change maps Text once.
    /// </summary>
    private static async Task ThemeLookPatchOnly(FixtureContext c, ElementHandlerRegistry registry)
    {
        var original = await StartLight(c);
        var previous = s_lookMapped;
        HookLookMappers();
        var mapped = new List<string>();
        try
        {
            // The oracle for a Controls view is MAUI's own: a label whose AppThemeBindings MAUI applies maps what it maps.
            Element Tree(string text) => VStack(4,
                Label(text).TextColor(ThemedRedBlue).BackgroundColor(AppThemeValue.Of(Colors.White, Colors.Black)).AutomationId("patch-label"),
                Label("maui").Set<LabelElement, MauiLabel>(l =>
                {
                    l.SetAppThemeColor(MauiLabel.TextColorProperty, LightRed, DarkBlue);
                    l.SetAppThemeColor(VisualElement.BackgroundColorProperty, Colors.White, Colors.Black);
                }).AutomationId("patch-maui"),
                Button("b", () => { }).TextColor(ThemedRedBlue).AutomationId("patch-button"),
                Entry("declared", _ => { }).TextColor(ThemedRedBlue).AutomationId("patch-entry"));
            c.Show(Tree("a"), registry);
            var label = await Loaded<IView>(c, "patch-label");
            var maui = c.ById<IView>("patch-maui");
            var button = c.ById<IView>("patch-button");
            var entry = c.ById<IView>("patch-entry");
            await c.WaitFor(() => entry.Handler is not null, "entry handler");
            await c.Settle(200);
            s_lookMapped = (view, key) =>
            {
                var name = view == label ? "label" : view == button ? "button" : view == maui ? "maui" : null;
                if (name is not null) mapped.Add($"{name}.{key}");
            };
            // Native drift on the entry, its restore still queued (as when the user types just before the switch):
            // the switch's patch, synchronous in MAUI's event, mustn't restore it.
            if (entry is MauiEntry controls) controls.Text = "typed";
            else ((DirectEntry)entry).Text = "typed";
            var defaultsInvocations = AndroidDefaults.Current?.Invocations ?? 0;
            var generation = ThemeSource.Current.Read().Generation;
            var passes = c.RootForTests!.ThemePassCount;
            var announcements = new List<string>();
            void Announced(object? s, AppThemeChangedEventArgs e) => announcements.Add($"{e.RequestedTheme}@{mapped.Count}");
            Application.Current!.RequestedThemeChanged += Announced;
            Application.Current!.UserAppTheme = AppTheme.Dark;
            var textAfterSwitch = entry is MauiEntry e1 ? e1.Text : ((DirectEntry)entry).Text;
            await c.Settle(500);
            Application.Current!.RequestedThemeChanged -= Announced;
            var themeMapped = mapped.ToList();
            Note($"switch mapped: {string.Join(", ", themeMapped)}; announcements {string.Join(", ", announcements)} (generation +{ThemeSource.Current.Read().Generation - generation}, passes +{c.RootForTests!.ThemePassCount - passes}, the repair hook invoked +{(AndroidDefaults.Current?.Invocations ?? 0) - defaultsInvocations})");
            Equal(1, themeMapped.Count(m => m == "label.TextColor"), "label TextColor mapped once");
            Equal(1, themeMapped.Count(m => m == "button.TextColor"), "button TextColor mapped once");
            Equal(0, themeMapped.Count(m => m.StartsWith("button.", StringComparison.Ordinal) && m != "button.TextColor"), "nothing else on the button");
            var labelKeys = string.Join(",", themeMapped.Where(m => m.StartsWith("label.", StringComparison.Ordinal)).Select(m => m[6..]).Order());
            var mauiKeys = themeMapped.Where(m => m.StartsWith("maui.", StringComparison.Ordinal)).Select(m => m[5..]);
            // MAUI's own: what its bindings' writes map, a Background write's follow-ups included; a direct view has no
            // BackgroundColor key (Controls maps it beside Background).
            if (label is not MauiLabel) mauiKeys = mauiKeys.Where(k => k != "BackgroundColor");
            Equal(string.Join(",", mauiKeys.Order()), labelKeys, "the themed label maps what MAUI's own bindings map, and nothing else");
            Equal("typed", textAfterSwitch, "the entry's queued drift isn't restored by the patch");

            mapped.Clear();
            c.Render(Tree("b"));
            await c.Settle(300);
            Note($"text change mapped: {string.Join(", ", mapped)}");
            Equal(1, mapped.Count(m => m == "label.Text"), "positive control: a Text change maps Text once");
        }
        finally
        {
            s_lookMapped = previous;
            await Restore(c, original);
        }
    }

    /// <summary>A literal wins in both orders and through <c>with</c>; a switch while overridden changes nothing natively; removal reveals the binding.</summary>
    private static async Task ThemeLiteralWins(FixtureContext c, ElementHandlerRegistry registry)
    {
        var original = await StartLight(c);
        try
        {
            var green = Rgba.Of(Colors.Green);
            Element Tree(bool literal) => VStack(4,
                literal ? Label("a").TextColor(Colors.Green).TextColor(ThemedRedBlue).AutomationId("lw-a") : Label("a").TextColor(ThemedRedBlue).AutomationId("lw-a"),
                Label("b").TextColor(ThemedRedBlue).TextColor(Colors.Green).AutomationId("lw-b"),
                (Label("c").TextColor(ThemedRedBlue) with { TextColor = Colors.Green }).AutomationId("lw-c"),
                Label("themed").TextColor(ThemedRedBlue).AutomationId("lw-themed"));
            c.Show(Tree(true), registry);
            var a = await Loaded<IView>(c, "lw-a");
            var b = c.ById<IView>("lw-b");
            var cc = c.ById<IView>("lw-c");
            var themed = c.ById<IView>("lw-themed");
            await c.WaitFor(() => themed.Handler is not null, "handlers");
            foreach (var (name, view) in new[] { ("a", a), ("b", b), ("with", cc) })
                Check(LookPlatform.TextColor(view)!.Value.Distance(green) < 0.05, $"{name}: the literal shows");
            Application.Current!.UserAppTheme = AppTheme.Dark;
            await c.Settle(500);
            foreach (var (name, view) in new[] { ("a", a), ("b", b), ("with", cc) })
                Check(LookPlatform.TextColor(view)!.Value.Distance(green) < 0.05, $"{name}: the literal still shows after the switch");
            Check(LookPlatform.TextColor(themed)!.Value.Distance(Rgba.Of(DarkBlue)) < 0.05, "positive control: the themed sibling changed");
            c.Render(Tree(false));
            await c.Settle(300);
            Check(LookPlatform.TextColor(a)!.Value.Distance(Rgba.Of(DarkBlue)) < 0.05, "removing the literal reveals the binding");
        }
        finally
        {
            await Restore(c, original);
        }
    }

    /// <summary>
    /// The divergence diagnostic: a nested UserAppTheme set during the change (MAUI suppresses it): Reactor's views show
    /// the announced theme, and the report arrives once, after the settled observation. A normal change reports nothing.
    /// </summary>
    private static async Task ThemeDivergenceFixture(FixtureContext c)
    {
        var original = await StartLight(c);
        var app = Application.Current!;
        var reports = new List<string>();
        LookReports.Observer = (operation, message) => { if (operation == "ThemeDivergence") reports.Add(message); };
        try
        {
            // The fixture's root gets the probe a ReactorWindow gives its own.
            c.Show(VStack(Label("w").TextColor(ThemedRedBlue).AutomationId("div-label")));
            var label = await Loaded<IView>(c, "div-label");
            c.RootForTests!.ThemeProbe = new WindowThemeProbe(() => c.Window);

            app.UserAppTheme = AppTheme.Dark;
            await c.Settle(600);
            Note($"a normal change: requested {app.RequestedTheme}, appearance {LookPlatform.Appearance(label)}, reports [{string.Join(" | ", reports)}]");
            Equal(0, reports.Count, "a normal change: no report");

            void Nested(object? sender, AppThemeChangedEventArgs e)
            {
                app.RequestedThemeChanged -= Nested;
                app.UserAppTheme = AppTheme.Dark;
            }
            app.RequestedThemeChanged += Nested;
            app.UserAppTheme = AppTheme.Light;
            await c.Settle(800);
            Note($"after a nested set: requested {app.RequestedTheme}, label {LookPlatform.Describe(LookPlatform.TextColor(label))}, reports [{string.Join(" | ", reports)}]");
            Check(LookPlatform.TextColor(label)!.Value.Distance(Rgba.Of(LightRed)) < 0.05, "Reactor's view shows the announced theme");
            Equal(1, reports.Count, "one report");
        }
        finally
        {
            LookReports.Observer = null;
            await Restore(c, original);
        }
    }

    /// <summary>A binding needing Controls in one theme mounts Controls and keeps identity across switches; a late style forcing Controls replaces.</summary>
    private static async Task ThemeEligibility(FixtureContext c)
    {
        var original = await StartLight(c);
        try
        {
            var gradient = new LinearGradientBrush([new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1)]);
            Element Tree(ElementStyles styles) => WithStyles(styles, VStack(4,
                Label("themed").Background(AppThemeValue.Of<Brush>(null!, gradient)).AutomationId("elig-themed"),
                Button("late", () => { }).AutomationId("elig-late")));
            c.Show(Tree(ElementStyles.Empty), DirectHandlers.CreateRegistry());
            var themed = await Loaded<IView>(c, "elig-themed");
            Check(themed is MauiLabel, "a binding needing Controls in Dark mounts a Controls label");
            var late = c.ById<IView>("elig-late");
            Check(late is DirectButton, "a plain button is direct");
            Application.Current!.UserAppTheme = AppTheme.Dark;
            await c.Settle(400);
            Application.Current!.UserAppTheme = AppTheme.Light;
            await c.Settle(400);
            try
            {
                await c.WaitFor(() => c.TryFind<IView>(v => v.AutomationId == "elig-themed") is not null, "'elig-themed' on screen after the switches", 3000);
            }
            catch (CheckFailedException)
            {
                static string Dump(IVisualTreeElement e, int depth) => depth > 6 ? "…" :
                    $"{e.GetType().Name}{(e is IView { AutomationId: { Length: > 0 } id } ? ":" + id : "")}" +
                    (e.GetVisualChildren().Count == 0 ? "" : "(" + string.Join(", ", e.GetVisualChildren().Select(ch => Dump(ch, depth + 1))) + ")");
                Note($"after the switches: the mounted view {themed.GetType().Name} (handler {themed.Handler is not null}, parent {(themed as Microsoft.Maui.Controls.Element)?.Parent?.GetType().Name ?? "none"}, id '{themed.AutomationId}'); " +
                    $"window page {c.Window.Page?.GetType().Name}: {(c.Window.Page is IVisualTreeElement page ? Dump(page, 0) : "-")}; errors [{string.Join(" | ", c.UnhandledErrors.Select(e => e.ToString().Replace("\r", "").Replace("\n", " ⏎ ")))}]");
                throw;
            }
            Check(ReferenceEquals(themed, c.ById<IView>("elig-themed")), "identity across switches");
            c.Render(Tree(ElementStyles.Empty.Add(Button("").Background(gradient))));
            await c.Settle(300);
            await c.WaitFor(() => c.TryFind<IView>(v => v.AutomationId == "elig-late") is not null, "'elig-late' on screen after the late style", 3000);
            var replaced = c.ById<IView>("elig-late");
            Check(replaced is MauiButton && !ReferenceEquals(replaced, late), "a late style needing Controls replaced the button");
        }
        finally
        {
            await Restore(c, original);
        }
    }

    /// <summary>
    /// Spec 908 WTh1 (W45): the theme switched in the turn a tree mounts for a page the window hasn't shown yet. A themed
    /// background that needs MAUI's wrapper is applied (on Windows once the native loads: MAUI's wrapper setup throws for a
    /// native in a panel outside the live tree), with no error and the view kept.
    /// </summary>
    private static async Task ThemeSwitchBeforeAttach(FixtureContext c, ElementHandlerRegistry registry)
    {
        var original = await StartLight(c);
        try
        {
            // A page other than the fixtures' own, so the tree mounts for a page the window shows only at its next layout.
            c.Pages.Set(new ContentPage { Content = new MauiLabel { Text = "elsewhere" } });
            await c.Settle(300);
            c.UnhandledErrors.Clear();
            var gradient = new LinearGradientBrush([new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1)]);
            c.Show(VStack(4, Label("themed").Background(AppThemeValue.Of<Brush>(null!, gradient)).AutomationId("attach-themed"), Label("plain")), registry);
            var mounted = c.TryFind<IView>(v => v.AutomationId == "attach-themed");
            Check(mounted is not null, "the themed label mounted in the show's turn");
#if WINDOWS
            var outer = mounted!.Handler is IViewHandler h ? (h.ContainerView ?? h.PlatformView) as Microsoft.UI.Xaml.FrameworkElement : null;
            var detached = outer is { IsLoaded: false };
#endif
            Application.Current!.UserAppTheme = AppTheme.Dark;
#if WINDOWS
            // The premise (positive control): the native isn't live yet, so the patch waits for it; without it the fixture
            // would prove nothing (PR #29 M6).
            Check(detached, "the themed label's native is outside the live tree at the switch (the premise)");
            Check(c.RootForTests!.ThemeWaitingForLoad > 0, "the detached native's patch waits for its load");
#endif
            await c.Settle(600);
            Equal(0, c.UnhandledErrors.Count, $"errors: {string.Join(" | ", c.UnhandledErrors.Select(e => e.GetType().Name + " " + e.Message))}");
            var themed = await Loaded<IView>(c, "attach-themed");
            Check(ReferenceEquals(themed, mounted), "the view is the one mounted (kept)");
            Check((themed as VisualElement)?.Background is LinearGradientBrush, $"the Dark background applied: {(themed as VisualElement)?.Background?.GetType().Name ?? "none"}");
#if WINDOWS
            Equal(0, c.RootForTests!.ThemeWaitingForLoad, "no patch still waiting");
#endif
        }
        finally
        {
            await Restore(c, original);
        }
    }

    /// <summary>ElementStyles for Label and Button: the native font, size, color and width equal on both registries and equal a plain MAUI view under the equivalent XAML style.</summary>
    private static async Task StylesParity(FixtureContext c)
    {
        var original = await StartLight(c);
        try
        {
            var styles = ElementStyles.Empty
                .Add(Label("").FontSize(22).TextColor(ThemedRedBlue).Bold())
                .Add(Button("").FontSize(18).TextColor(Colors.White).BackgroundColor(Colors.Purple));
            var results = new List<(string, string, string, double)>();
            foreach (var (name, create) in Renderers)
            {
                c.Show(WithStyles(styles, VStack(4, Label("Styled text").AutomationId("par-label"), Button("Styled", () => { }).AutomationId("par-button"))), create());
                var label = await Loaded<IView>(c, "par-label");
                var button = c.ById<IView>("par-button");
                await c.WaitFor(() => button.Handler is not null, "button");
                results.Add((name, LookPlatform.Font(label), LookPlatform.Describe(LookPlatform.TextColor(label)), LookPlatform.TextWidth(label, "Styled text")));
                c.Unmount();
                await c.Settle(200);
            }
            var plainStyle = new Style(typeof(MauiLabel));
            plainStyle.Setters.Add(new Setter { Property = MauiLabel.FontSizeProperty, Value = 22.0 });
            plainStyle.Setters.Add(new Setter { Property = MauiLabel.FontAttributesProperty, Value = FontAttributes.Bold });
            plainStyle.Setters.Add(new Setter { Property = MauiLabel.TextColorProperty, Value = new AppThemeBinding { Light = LightRed, Dark = DarkBlue } });
            var plain = new MauiLabel { Text = "Styled text", Style = plainStyle };
            c.ShowNative(new MauiStack { plain });
            await NativeLoaded(c, plain);
            results.Add(("plain MAUI", LookPlatform.Font(plain), LookPlatform.Describe(LookPlatform.TextColor(plain)), LookPlatform.TextWidth(plain, "Styled text")));
            foreach (var r in results) Note($"{r.Item1}: font {r.Item2}, color {r.Item3}, width {r.Item4:0.0}");
            Check(results.Select(r => r.Item2).Distinct().Count() == 1, "the same font everywhere");
            Check(results.Select(r => r.Item3).Distinct().Count() == 1, "the same color everywhere");
            Check(results.Max(r => r.Item4) - results.Min(r => r.Item4) < 0.5, "the same width everywhere");
        }
        finally
        {
            await Restore(c, original);
        }
    }

    private sealed class ScopeCounter : Component
    {
        public static int Renders;

        public override Element Render()
        {
            Renders++;
            return VStack(Label("inner").AutomationId("scope-inner"), Button("button", () => { }).AutomationId("scope-button"));
        }
    }

    /// <summary>Nested scopes fall through per type; restyling patches without rendering, reaching unthemed labels.</summary>
    private static async Task StylesScopes(FixtureContext c)
    {
        var original = await StartLight(c);
        try
        {
            var outer = ElementStyles.Empty.Add(Label("").TextColor(Colors.Green)).Add(Button("").TextColor(Colors.Orange));
            var inner = ElementStyles.Empty.Add(Label("").TextColor(Colors.Purple));
            Element Tree(ElementStyles o) => WithStyles(o, VStack(Label("outer").AutomationId("scope-outer"), WithStyles(inner, Component<ScopeCounter>())));
            c.Show(Tree(outer), DirectHandlers.CreateRegistry());
            var outerLabel = await Loaded<IView>(c, "scope-outer");
            var innerLabel = c.ById<IView>("scope-inner");
            var button = c.ById<IView>("scope-button");
            await c.WaitFor(() => button.Handler is not null, "handlers");
            Check(LookPlatform.TextColor(innerLabel)!.Value.Distance(Rgba.Of(Colors.Purple)) < 0.05, "inner label: the inner scope");
            Check(LookPlatform.TextColor(button)!.Value.Distance(Rgba.Of(Colors.Orange)) < 0.05, "inner button: falls through to the outer scope");
            ScopeCounter.Renders = 0;
            c.Render(Tree(outer.Add(Button("").TextColor(Colors.Blue)).Add(Label("").TextColor(Colors.Black))));
            await c.Settle(300);
            Check(LookPlatform.TextColor(button)!.Value.Distance(Rgba.Of(Colors.Blue)) < 0.05, "a restyle reaches the button beneath the skipped component");
            Check(LookPlatform.TextColor(outerLabel)!.Value.Distance(Rgba.Of(Colors.Black)) < 0.05, "and the outer label");
            Equal(0, ScopeCounter.Renders, "no render");
        }
        finally
        {
            await Restore(c, original);
        }
    }

    /// <summary>A style's spacing on an unset stack (geometry), an explicit 0 kept, style removal back to 0.</summary>
    private static async Task SpacingPresence(FixtureContext c, ElementHandlerRegistry registry)
    {
        try
        {
            Element Tree(ElementStyles styles, bool explicitZero) => WithStyles(styles,
                (explicitZero ? VStack(0, Label("one").AutomationId("sp-1"), Label("two").AutomationId("sp-2")) : VStack(Label("one").AutomationId("sp-1"), Label("two").AutomationId("sp-2"))));
            var eight = ElementStyles.Empty.Add(VStack() with { Spacing = 24 });
            async Task<double> Gap()
            {
                await c.Settle(300);
                var one = c.ById<IView>("sp-1");
                var two = c.ById<IView>("sp-2");
                return two.Frame.Top - one.Frame.Bottom;
            }
            c.Show(Tree(eight, false), registry);
            await Loaded<IView>(c, "sp-2");
            Close(24, await Gap(), "a style fills an unset spacing");
            c.Render(Tree(eight, true));
            Close(0, await Gap(), "an explicit 0 is kept");
            c.Render(Tree(eight, false));
            Close(24, await Gap(), "unset again: the style");
            c.Render(Tree(ElementStyles.Empty, false));
            Close(0, await Gap(), "the style removed: MAUI's default");
        }
        finally
        {
            c.Unmount();
            await c.Settle(200);
        }
    }

    private static bool NativeEnabled(IView view) => view.Handler?.PlatformView switch
    {
#if IOS || MACCATALYST
        UIKit.UIControl control => control.Enabled,
        UIKit.UILabel label => label.Enabled,
#elif ANDROID
        Android.Views.View native => native.Enabled,
#endif
        _ => view.IsEnabled,
    };

    /// <summary>A disabled parent: children disabled natively and showing the variant, an explicit-enabled child too; re-enabled: back.</summary>
    private static async Task DisabledInherited(FixtureContext c, ElementHandlerRegistry registry)
    {
        var original = await StartLight(c);
        try
        {
            var styles = ElementStyles.Empty.Add(Button("").BackgroundColor(Colors.Teal), disabled: Button("").BackgroundColor(Colors.Gray));
            Element Tree(bool enabled, string text) => WithStyles(styles, VStack(4,
                Button(text, () => { }).AutomationId("dis-button"),
                Button("explicit", () => { }).IsEnabled(true).AutomationId("dis-explicit"),
                VStack(Stepper(1).AutomationId("dis-anchored"))).IsEnabled(enabled));
            c.Show(Tree(true, "a"), registry);
            var button = await Loaded<IView>(c, "dis-button");
            var explicitButton = c.ById<IView>("dis-explicit");
            var anchored = c.ById<IView>("dis-anchored");
            await c.WaitFor(() => anchored.Handler is not null, "handlers");
            Check(NativeEnabled(button) && NativeEnabled(anchored), "enabled at first");
            c.Render(Tree(false, "a"));
            await c.Settle(300);
            Check(!NativeEnabled(button), "the button is disabled natively");
            Check(!NativeEnabled(explicitButton), "an explicit IsEnabled(true) child is disabled too");
            // A Controls stepper's Android container isn't what MAUI disables (its buttons are): MAUI's state is the oracle.
            Check(!((VisualElement)anchored).IsEnabled, "a Controls child below a direct layout is disabled");
            Check(button.Background is SolidPaint { Color: var bg } && Rgba.Of(bg).Distance(Rgba.Of(Colors.Gray)) < 0.05 || (button as VisualElement)?.BackgroundColor == Colors.Gray, "the Disabled variant shows");
            c.Render(Tree(false, "b"));
            await c.Settle(200);
            Check(!NativeEnabled(button), "a child's update under the disabled parent stays disabled");
            c.Render(Tree(true, "b"));
            await c.Settle(300);
            Check(NativeEnabled(button) && ((VisualElement)anchored).IsEnabled && NativeEnabled(explicitButton), "re-enabled");
        }
        finally
        {
            await Restore(c, original);
        }
    }

    /// <summary>
    /// MAUI's own enabling: a XAML-disabled Controls button shows the variant; a XAML-disabled Controls layout disables
    /// its direct descendants, also after a Reactor parent disable → re-enable and an unrelated render; the source
    /// changed outside Reactor re-propagates both ways.
    /// </summary>
    private static async Task DisabledMauiSource(FixtureContext c, ElementHandlerRegistry registry)
    {
        var app = Application.Current!;
        var disabledButton = new Style(typeof(MauiButton)) { Setters = { new Setter { Property = VisualElement.IsEnabledProperty, Value = false } } };
        var styles = ElementStyles.Empty.Add(Button("").BackgroundColor(Colors.Teal), disabled: Button("").BackgroundColor(Colors.Gray));
        try
        {
            app.Resources.Add(disabledButton);
            c.Show(WithStyles(styles, VStack(Button("x", () => { }).OnTap(() => { }).AutomationId("src-button"))), registry);
            var button = (MauiButton)await Loaded<IView>(c, "src-button");
            await c.Settle(200);
            Check(!button.IsEnabled, "the XAML style disables the button");
            Equal(Colors.Gray, button.BackgroundColor, "the Disabled variant shows");
            button.IsEnabled = true;
            await c.Settle(200);
            Equal(Colors.Teal, button.BackgroundColor, "the source changed outside Reactor: the normal style");
            c.Unmount();
            app.Resources.Remove(typeof(MauiButton).FullName!);

            var layout = TypedElementRef.Create<MauiStack>();
            Element Tree(bool enabled, string text) => VStack(VStack(Label(text).AutomationId("src-label"), Button("b", () => { }).AutomationId("src-direct")).OnTap(() => { }).Ref(layout)).IsEnabled(enabled);
            c.Show(Tree(true, "a"), registry);
            var directButton = await Loaded<IView>(c, "src-direct");
            await c.WaitFor(() => layout.Current is not null, "layout");
            layout.Current!.IsEnabled = false;
            await c.Settle(200);
            Check(!NativeEnabled(directButton), "a disabled Controls layout disables its descendants");
            c.Render(Tree(false, "a"));
            c.Render(Tree(true, "a"));
            c.Render(Tree(true, "b"));
            await c.Settle(200);
            Check(!NativeEnabled(c.ById<IView>("src-direct")), "still disabled after the parent's toggle and an unrelated render");
            layout.Current!.IsEnabled = true;
            await c.Settle(200);
            Check(NativeEnabled(c.ById<IView>("src-direct")), "re-enabled outside Reactor: enabled");
        }
        finally
        {
            app.Resources.Remove(typeof(MauiButton).FullName!);
            c.Unmount();
            await c.Settle(200);
        }
    }

    private sealed class AppWritten : Component
    {
        public override Element Render() => Stepper(1).Set<StepperElement, Microsoft.Maui.Controls.Stepper>(static s => s.IsEnabled = false).AutomationId("cw-child");
    }

    /// <summary>§2.1.9 (A): the app's local false on a Controls child survives the parent's re-enable, as in plain MAUI.</summary>
    private static async Task EnablingCoincidentWrite(FixtureContext c, ElementHandlerRegistry registry)
    {
        try
        {
            Element Tree(bool enabled) => VStack(Component<AppWritten>()).IsEnabled(enabled);
            c.Show(Tree(false), registry);
            var child = (VisualElement)await Loaded<IView>(c, "cw-child");
            c.Render(Tree(true));
            await c.Settle(200);
            Check(!child.IsEnabled, "the app's local false survives the parent's re-enable");
            // Plain MAUI, the oracle.
            var parent = new MauiStack { IsEnabled = false };
            var plain = new Microsoft.Maui.Controls.Stepper();
            parent.Add(plain);
            plain.IsEnabled = false;
            parent.IsEnabled = true;
            Equal(plain.IsEnabled, child.IsEnabled, "Reactor equals plain MAUI");
        }
        finally
        {
            c.Unmount();
            await c.Settle(200);
        }
    }

    private sealed record LifetimeProps(ElementStyles Styles);

    private sealed class Lifetime : Component<LifetimeProps>
    {
        public static int Clicks;
        public static readonly ButtonElement Declared = Button("life", static () => Clicks++).AutomationId("life-button");

        public override Element Render() => WithStyles(Props.Styles, VStack(Declared));
    }

    /// <summary>A late style forcing Controls and its removal: the old native's events reach nothing; the new one's work.</summary>
    private static async Task ReplacementLifetime(FixtureContext c)
    {
        try
        {
            var gradient = new LinearGradientBrush([new GradientStop(Colors.Red, 0), new GradientStop(Colors.Blue, 1)]);
            c.Show(Component<Lifetime, LifetimeProps>(new(ElementStyles.Empty)), DirectHandlers.CreateRegistry());
            var first = (DirectButton)await Loaded<IView>(c, "life-button");
            c.Render(Component<Lifetime, LifetimeProps>(new(ElementStyles.Empty.Add(Button("").Background(gradient)))));
            await c.Settle(200);
            var second = (MauiButton)c.ById<IView>("life-button");
            c.Render(Component<Lifetime, LifetimeProps>(new(ElementStyles.Empty)));
            await c.Settle(200);
            var third = (DirectButton)c.ById<IView>("life-button");
            Lifetime.Clicks = 0;
            first.Clicked();
            second.SendClicked();
            Equal(0, Lifetime.Clicks, "old natives reach nothing");
            third.Clicked();
            Equal(1, Lifetime.Clicks, "the current one works");
        }
        finally
        {
            c.Unmount();
            await c.Settle(200);
        }
    }

    private sealed record BridgeLifecycleProps(bool WithChild, bool Gradient);

    private sealed class BridgeLifecycle : Component<BridgeLifecycleProps>
    {
        public override Element Render() => VStack(
            VStack(Props.WithChild ? Stepper(1).AutomationId("lc-child") : null, Label("keep").AutomationId("lc-keep")).AutomationId("lc-direct"),
            Props.Gradient ? Label("g").Background(new SolidColorBrush(Colors.Red)).OnTap(() => { }).AutomationId("lc-g") : Label("g").AutomationId("lc-g"))
            .OnTap(() => { });
    }

    /// <summary>
    /// The H2 cases on device: a Controls child removed from a direct layout, a direct view's backend replaced. The raw
    /// traversal (no bridge resolved away) holds neither the removed child nor a retired bridge; the old parent's toggles
    /// reach nothing retired while a live sibling sees them (the positive control); after collections the removed child,
    /// the retired bridge and its view are gone.
    /// </summary>
    private static async Task BridgesLifecycle(FixtureContext c)
    {
        try
        {
            c.Show(Component<BridgeLifecycle, BridgeLifecycleProps>(new(true, false)), DirectHandlers.CreateRegistry());
            var child = (VisualElement)await Loaded<IView>(c, "lc-child");
            var g = (DirectView)c.ById<IView>("lc-g");
            Check(g.Bridge is not null, "the direct label in a Controls slot has its bridge");
            var (weakChild, weakBridge, weakView) = WeakRefs(child, g.Bridge!, g);
            g = null!;
            c.Render(Component<BridgeLifecycle, BridgeLifecycleProps>(new(false, true)));
            await c.Settle(300);

            var raw = Walk((IVisualTreeElement)c.Window.Page!).Order;
            Check(!raw.Any(n => ReferenceEquals(n, child)), "the removed child is out of the raw traversal");
            Check(!raw.Any(n => ReferenceEquals(n, weakBridge.Target) || ReferenceEquals(n, weakView.Target)), "the retired bridge and its view are out of the raw traversal");
            Check(!raw.Any(n => ReactorVisualTree.IsBridge(n) && ReactorVisualTree.Resolve(n) is null), "no retired bridge in the raw traversal");
            Check(raw.Any(ReactorVisualTree.IsBridge), "the raw traversal sees bridges (positive control: it doesn't resolve them away)");
            Check(((Microsoft.Maui.Controls.Element)child).Parent is null, "the removed child has no parent");

            // The old parent's toggles: nothing retired sees them; the live Controls sibling does.
            var live = (VisualElement)c.ById<IView>("lc-g");
            var parent = (VisualElement)live.Parent!;
            int changes = 0, liveChanges = 0;
            child.PropertyChanged += (_, _) => changes++;
            live.PropertyChanged += (_, _) => liveChanges++;
            parent.IsEnabled = false;
            parent.BindingContext = "new";
            parent.IsEnabled = true;
            Equal(0, changes, "the old parent's toggles reach nothing retired");
            Check(liveChanges > 0, $"a live sibling sees them (positive control: {liveChanges} changes)");

            child = null!;
            raw = null!;
            for (var i = 0; i < 10 && (weakChild.IsAlive || weakBridge.IsAlive || weakView.IsAlive); i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await c.Settle(100);
            }
            Note($"after collections: removed child alive {weakChild.IsAlive}, retired bridge alive {weakBridge.IsAlive}, its view alive {weakView.IsAlive}");
            Check(!weakChild.IsAlive, "the removed child is collected");
            Check(!weakBridge.IsAlive, "the retired bridge is collected");
#if ANDROID
            // Android's resolver keeps a released host in its list until the next theme pass or an in-place compaction
            // (deviation 23), and the node its view: a theme pass drops it.
            if (weakView.IsAlive)
            {
                var app = Application.Current!;
                var theme = app.UserAppTheme;
                app.UserAppTheme = app.RequestedTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
                await c.Settle(300);
                app.UserAppTheme = theme;
                await c.Settle(300);
                for (var i = 0; i < 10 && weakView.IsAlive; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    await c.Settle(100);
                }
                Note($"after a theme pass: its view alive {weakView.IsAlive}");
            }
#endif
            Check(!weakView.IsAlive, "the replaced direct view is collected");
            Equal(0, ReactorBridge.Materializations + ReactorBridge.LayoutCalls, "bridges stayed inert");
        }
        finally
        {
            c.Unmount();
            await c.Settle(200);
        }
    }

    // Apart from the fixture, so no strong reference stays in its frame.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (WeakReference, WeakReference, WeakReference) WeakRefs(object a, object b, object c) => (new(a), new(b), new(c));

    /// <summary>§2.1.11's c1–c7 through Reactor, hit-tested natively, each equal to plain MAUI's on the same device.</summary>
    private static async Task InputTransparency(FixtureContext c, ElementHandlerRegistry registry)
    {
        var results = new List<string>();
        try
        {
            // The oracle: the same topology in plain MAUI (H → D → B, E), the same cases.
            var plain = await TransparencyCases(c, async () =>
            {
                var back = new MauiButton { Text = "back" };
                var b = new MauiButton { Text = "B" };
                var e = new MauiButton { Text = "E" };
                var d = new MauiStack { b, e };
                var h = new MauiStack { d };
                h.VerticalOptions = LayoutOptions.Start;
                var counts = new int[3];
                back.Clicked += (_, _) => counts[0]++;
                b.Clicked += (_, _) => counts[1]++;
                e.Clicked += (_, _) => counts[2]++;
                c.ShowNative(new Grid { back, h });
                await NativeLoaded(c, e);
                return new TransparencyRig(h, b, e, back, counts, own => d.InputTransparent = own);
            });
            c.Unmount();
            await c.Settle(200);

            var h = TypedElementRef.Create<MauiStack>();
            var bRef = TypedElementRef.Create<MauiButton>();
            var clicks = new int[3];
            var dOwn = false;
            Element Tree() => Grid("*", "*",
                Button("back", () => clicks[0]++).AutomationId("it-back"),
                // A no-op Configure makes B and H Controls views on the direct registry without adding input handling
                // (a tap gesture would consume B's touches on Android).
                VStack(VStack(Button("B", () => clicks[1]++).Set<ButtonElement, MauiButton>(static _ => { }).Ref(bRef).AutomationId("it-b"),
                    Button("E", () => clicks[2]++).AutomationId("it-e")).InputTransparent(dOwn)).Set<VStackElement, MauiStack>(static _ => { }).Ref(h).VerticalOptions(LayoutOptions.Start));
            var reactor = await TransparencyCases(c, async () =>
            {
                c.Show(Tree(), registry);
                var e = await Loaded<IView>(c, "it-e");
                await c.WaitFor(() => bRef.Current?.Handler is not null && h.Current is not null, "handlers");
                return new TransparencyRig(h.Current!, bRef.Current!, e, c.ById<IView>("it-back"), clicks, own => { dOwn = own; c.Render(Tree()); });
            });
            for (var i = 0; i < plain.Count; i++)
            {
                results.Add($"{plain[i].Name}: plain {plain[i].Hits}, Reactor {reactor[i].Hits}");
                Equal(plain[i].Hits, reactor[i].Hits, plain[i].Name);
            }
            Check(reactor[0].Hits == "B, E", "positive control: c1 hits B and E");
        }
        finally
        {
            foreach (var r in results) Note(r);
            c.Unmount();
            await c.Settle(200);
        }
    }

    private sealed record TransparencyRig(Layout H, MauiButton B, IView E, IView Back, int[] Clicks, Action<bool> SetDOwn);

    private static async Task<List<(string Name, string Hits)>> TransparencyCases(FixtureContext c, Func<Task<TransparencyRig>> build)
    {
        var rig = await build();
        await c.Settle(300);
        async Task<string> HitAt(IView target)
        {
#if IOS || MACCATALYST
            var native = (UIKit.UIView)target.Handler!.PlatformView!;
            var point = native.ConvertPointToView(new CoreGraphics.CGPoint(native.Bounds.Width / 2, native.Bounds.Height / 2), null);
            var hit = native.Window!.HitTest(point, null);
            var names = new Dictionary<UIKit.UIView, string>(ReferenceEqualityComparer.Instance);
            void Name(IView v, string n) { if (v.Handler?.PlatformView is UIKit.UIView pv) names[pv] = n; if (v.Handler is IViewHandler { ContainerView: UIKit.UIView cv }) names[cv] = n; }
            Name(rig.B, "B");
            Name(rig.Back, "back");
            Name(rig.E, "E");
            Name(rig.H, "H");
            for (var v = hit; v is not null; v = v.Superview)
                if (names.TryGetValue(v, out var n)) return n;
            await Task.CompletedTask;
            return "none";
#elif ANDROID
            var native = (Android.Views.View)target.Handler!.PlatformView!;
            var activity = (Android.App.Activity)c.Window.Handler!.PlatformView!;
            var decor = activity.Window!.DecorView;
            var at = new int[2];
            native.GetLocationInWindow(at);
            var origin = new int[2];
            decor.GetLocationInWindow(origin);
            float x = at[0] - origin[0] + native.Width / 2f, y = at[1] - origin[1] + native.Height / 2f;
            var before = rig.Clicks.ToArray();
            var now = Android.OS.SystemClock.UptimeMillis();
            using (var down = Android.Views.MotionEvent.Obtain(now, now, Android.Views.MotionEventActions.Down, x, y, 0)!) decor.DispatchTouchEvent(down);
            using (var up = Android.Views.MotionEvent.Obtain(now, now + 60, Android.Views.MotionEventActions.Up, x, y, 0)!) decor.DispatchTouchEvent(up);
            await c.Settle(350);
            var got = new List<string>();
            if (rig.Clicks[1] > before[1]) got.Add("B");
            if (rig.Clicks[0] > before[0]) got.Add("back");
            if (rig.Clicks[2] > before[2]) got.Add("E");
            return got.Count == 0 ? "none" : string.Join("+", got);
#elif WINDOWS
            // A real click (SendInput) at the target's center; which buttons it reached, as on Android.
            var before = rig.Clicks.ToArray();
            await WinInput.Click((Microsoft.UI.Xaml.FrameworkElement)target.Handler!.PlatformView!);
            await c.Settle(350);
            var got = new List<string>();
            if (rig.Clicks[1] > before[1]) got.Add("B");
            if (rig.Clicks[0] > before[0]) got.Add("back");
            if (rig.Clicks[2] > before[2]) got.Add("E");
            return got.Count == 0 ? "none" : string.Join("+", got);
#else
            await Task.CompletedTask;
            return "n/a";
#endif
        }

        var results = new List<(string, string)>();
        async Task Case(string name, bool d, Action<Layout, MauiButton> arrange)
        {
            rig.H.InputTransparent = false;
            rig.H.CascadeInputTransparent = true;
            rig.B.ClearValue(VisualElement.InputTransparentProperty);
            rig.SetDOwn(false);
            await c.Settle(150);
            rig.SetDOwn(d);
            arrange(rig.H, rig.B);
            await c.Settle(250);
            results.Add((name, $"{await HitAt(rig.B)}, {await HitAt(rig.E)}"));
        }
        await Case("c1 nothing transparent", false, (_, _) => { });
        await Case("c2 H transparent, cascade", false, (hh, _) => hh.InputTransparent = true);
        await Case("c3 H transparent, no cascade", false, (hh, _) => { hh.CascadeInputTransparent = false; hh.InputTransparent = true; });
        await Case("c4 B transparent", false, (_, bb) => bb.InputTransparent = true);
        await Case("c5 H cascade, B explicitly false", false, (hh, bb) => { hh.InputTransparent = true; bb.InputTransparent = false; });
        await Case("c6 D transparent", true, (_, _) => { });
        await Case("c7 cascade false → true", false, (hh, _) => { hh.CascadeInputTransparent = false; hh.InputTransparent = true; hh.CascadeInputTransparent = true; });
        return results;
    }

    /// <summary>
    /// Android: after an app-started change, owned text and tint show the in-event references (a fresh MAUI view's, both
    /// the enabled and the disabled state), a cleared Reactor override shows the reference, a Disabled-only setter
    /// released shows it, and a XAML-styled label keeps its style. The positive control: a plain MAUI label keeps the
    /// stale default.
    /// </summary>
    private static async Task AndroidDefaultsFixture(FixtureContext c, ElementHandlerRegistry registry)
    {
#if !ANDROID
        await Task.CompletedTask;
        throw new SkipException("Android's theme-derived defaults");
#else
        var original = await StartLight(c);
        var app = Application.Current!;
        try
        {
            // The positive control: plain MAUI's label keeps its stale default after the change.
            var plain = new MauiLabel { Text = "plain" };
            c.ShowNative(new MauiStack { plain });
            await NativeLoaded(c, plain);
            var plainBefore = LookPlatform.TextColor(plain);
            app.UserAppTheme = AppTheme.Dark;
            await c.Settle(600);
            Rgba darkLabel;
            using (var reference = new Microsoft.Maui.Platform.MauiTextView(plain.Handler!.MauiContext!.Context!))
                darkLabel = Rgba.Of(Color.FromInt(reference.CurrentTextColor));
            Note($"plain MAUI label {LookPlatform.Describe(plainBefore)} → {LookPlatform.Describe(LookPlatform.TextColor(plain))}, Dark reference {LookPlatform.Describe(darkLabel)}");
            Check(LookPlatform.TextColor(plain)!.Value.Distance(plainBefore!.Value) < 0.05 && darkLabel.Distance(plainBefore.Value) > 0.05,
                "positive control: plain MAUI keeps the stale default");
            app.UserAppTheme = AppTheme.Light;
            await c.Settle(600);
            c.Unmount();
            await c.Settle(200);

            var styled = new Style(typeof(MauiLabel)) { Setters = { new Setter { Property = MauiLabel.TextColorProperty, Value = Colors.Green } } };
            var variant = ElementStyles.Empty.Add(Button(""), disabled: Button("").TextColor(Colors.Yellow));
            Element Tree(bool overridden, bool variantEnabled) => VStack(4,
                Label("owned").AutomationId("ad-label"),
                Button("owned", () => { }).AutomationId("ad-button"),
                Label("styled").Style(styled).AutomationId("ad-styled"),
                overridden ? Label("override").TextColor(Colors.Red).AutomationId("ad-override") : Label("override").AutomationId("ad-override"),
                WithStyles(variant, Button("variant", () => { }).IsEnabled(variantEnabled).AutomationId("ad-variant")));
            c.Show(Tree(overridden: true, variantEnabled: false), registry);
            var label = await Loaded<IView>(c, "ad-label");
            var button = c.ById<IView>("ad-button");
            var styledLabel = c.ById<IView>("ad-styled");
            var overrideLabel = c.ById<IView>("ad-override");
            var variantButton = c.ById<IView>("ad-variant");
            await c.WaitFor(() => button.Handler is not null && styledLabel.Handler is not null && variantButton.Handler is not null, "handlers");
            var before = LookPlatform.TextColor(label);
            app.UserAppTheme = AppTheme.Dark;
            await c.Settle(600);
            var context = label.Handler!.MauiContext!.Context!;
            Rgba labelRef;
            using (var reference = new Microsoft.Maui.Platform.MauiTextView(context))
                labelRef = Rgba.Of(Color.FromInt(reference.CurrentTextColor));
            var after = LookPlatform.TextColor(label);
            Note($"label {LookPlatform.Describe(before)} → {LookPlatform.Describe(after)}, reference {LookPlatform.Describe(labelRef)}; styled {LookPlatform.Describe(LookPlatform.TextColor(styledLabel))}");
            Check(after!.Value.Distance(labelRef) < 0.05, "the owned label shows the in-event reference");
            Check(after.Value.Distance(before!.Value) > 0.05, "and it changed (the default was theme-derived)");
            Check(LookPlatform.TextColor(styledLabel)!.Value.Distance(Rgba.Of(Colors.Green)) < 0.05, "a XAML-styled label keeps its style");

            // The owned button: text color and tint, enabled and disabled, as a fresh MAUI button's.
            using (var reference = new Microsoft.Maui.Platform.MauiMaterialButton(context))
            {
                var native = (Google.Android.Material.Button.MaterialButton)button.Handler!.PlatformView!;
                foreach (var (what, actual, expected) in new[] { ("text", native.TextColors, reference.TextColors), ("tint", native.BackgroundTintList, reference.BackgroundTintList) })
                {
                    var (enabled, disabled) = States(actual);
                    var (enabledRef, disabledRef) = States(expected);
                    Note($"button {what}: enabled #{enabled:X8} (reference #{enabledRef:X8}), disabled #{disabled:X8} (reference #{disabledRef:X8})");
                    Equal(enabledRef, enabled, $"the owned button's {what}, enabled");
                    Equal(disabledRef, disabled, $"the owned button's {what}, disabled");
                }
            }

            // A Reactor override cleared, and a Disabled-only setter released, after the change: the references.
            c.Render(Tree(overridden: false, variantEnabled: true));
            await c.Settle(500);
            Note($"cleared override {LookPlatform.Describe(LookPlatform.TextColor(overrideLabel))}; released variant {LookPlatform.Describe(LookPlatform.TextColor(variantButton))}");
            Check(LookPlatform.TextColor(overrideLabel)!.Value.Distance(labelRef) < 0.05, "a cleared override shows the reference");
            using (var reference = new Microsoft.Maui.Platform.MauiMaterialButton(context))
                Check(LookPlatform.TextColor(variantButton)!.Value.Distance(Rgba.Of(Color.FromInt(reference.CurrentTextColor))) < 0.05,
                    "a released Disabled-only setter shows the reference");
        }
        finally
        {
            await Restore(c, original);
        }
#endif
    }

#if ANDROID
    private static (int Enabled, int Disabled) States(Android.Content.Res.ColorStateList? list) => list is null
        ? (0, 0)
        : (list.GetColorForState([Android.Resource.Attribute.StateEnabled], new Android.Graphics.Color(list.DefaultColor)),
           list.GetColorForState([-Android.Resource.Attribute.StateEnabled], new Android.Graphics.Color(list.DefaultColor)));
#endif

    /// <summary>
    /// F1's (a), (b), (c) with the real hook (Android), on each registry: (a) a Disabled setter owning the text color
    /// (a XAML Disabled-only state on Controls, an ElementStyles variant on a direct button) takes no write across a theme
    /// change, and released shows the current reference; (b) a repair in Dark, then a setter, a switch to Light and the
    /// setter released shows the Light reference, never the retained Dark one; (c) a real UpdateValue after unmount
    /// writes nothing, while the same mapping on a mounted view writes (the positive control).
    /// </summary>
    private static async Task AndroidRepairHook(FixtureContext c, ElementHandlerRegistry registry, bool direct)
    {
#if !ANDROID
        await Task.CompletedTask;
        throw new SkipException("Android's repair hook");
#else
        var original = await StartLight(c);
        var app = Application.Current!;
        try
        {
            Rgba ButtonReference(IView view)
            {
                using var reference = new Microsoft.Maui.Platform.MauiMaterialButton(view.Handler!.MauiContext!.Context!);
                return Rgba.Of(Color.FromInt(reference.CurrentTextColor));
            }

            // (a) Only the owned button is registered, disabled, its text color owned by the Disabled setter.
            var xamlDisabled = DisabledOnlyTextStyle();
            var variant = ElementStyles.Empty.Add(Button(""), disabled: Button("").TextColor(Colors.Yellow));
            // The tint is the app's (a background), so the only default the hook could write is the setter-owned text.
            Element A(bool on) => direct
                ? WithStyles(variant, VStack(Button("a", () => { }).IsEnabled(on).BackgroundColor(Colors.Teal).AutomationId("hook-a")))
                : VStack(Button("a", () => { }).IsEnabled(on).BackgroundColor(Colors.Teal).Style(xamlDisabled).AutomationId("hook-a"));
            c.Show(A(false), registry);
            var a = await Loaded<IView>(c, "hook-a");
            Check(direct ? a is DirectView : a is MauiButton, "the registry's button");
            // Started by the first root (this fixture's, when it runs alone).
            var defaults = AndroidDefaults.Current!;
            var writes = defaults.Writes;
            app.UserAppTheme = AppTheme.Dark;
            await c.Settle(500);
            Note($"(a) while disabled: {defaults.Writes - writes} writes");
            Equal(0, defaults.Writes - writes, "(a) nothing written while the Disabled setter owns the color");
            c.Render(A(true));
            await c.Settle(400);
            Note($"(a) enabled: {LookPlatform.Describe(LookPlatform.TextColor(a))}, reference {LookPlatform.Describe(ButtonReference(a))}; {defaults.Writes - writes} writes");
            Check(defaults.Writes > writes, "(a) written once released (positive control)");
            Check(LookPlatform.TextColor(a)!.Value.Distance(ButtonReference(a)) < 0.05, "(a) the current generation's default after release");
            c.Unmount();
            await c.Settle(200);

            // (b) Repaired in Dark; a setter; Light; the setter released: the Light reference, not the retained Dark one.
            app.UserAppTheme = AppTheme.Light;
            await c.Settle(500);
            Element B(bool setter) => VStack(setter ? Button("b", () => { }).TextColor(Colors.Yellow).AutomationId("hook-b") : Button("b", () => { }).AutomationId("hook-b"));
            c.Show(B(false), registry);
            var b = await Loaded<IView>(c, "hook-b");
            app.UserAppTheme = AppTheme.Dark;
            await c.Settle(500);
            var dark = ButtonReference(b);
            Check(LookPlatform.TextColor(b)!.Value.Distance(dark) < 0.05, "(b) repaired in Dark");
            c.Render(B(true));
            await c.Settle(300);
            app.UserAppTheme = AppTheme.Light;
            await c.Settle(500);
            c.Render(B(false));
            await c.Settle(400);
            var light = ButtonReference(b);
            Note($"(b) released in Light: {LookPlatform.Describe(LookPlatform.TextColor(b))}, Light reference {LookPlatform.Describe(light)}, Dark {LookPlatform.Describe(dark)}");
            Check(light.Distance(dark) > 0.05, "(b) the two references differ (the case can fail)");
            Check(LookPlatform.TextColor(b)!.Value.Distance(light) < 0.05, "(b) the Light reference, never the retained Dark one");
            c.Unmount();
            await c.Settle(200);

            // (c) A real UpdateValue after unmount writes nothing; on a mounted view it repairs.
            Element C(bool withGone) => VStack(4, Button("p", () => { }).AutomationId("hook-p"), withGone ? Button("gone", () => { }).AutomationId("hook-gone") : null);
            c.Show(C(true), registry);
            var p = await Loaded<IView>(c, "hook-p");
            var gone = await Loaded<IView>(c, "hook-gone");
            app.UserAppTheme = AppTheme.Dark;
            await c.Settle(500);
            var goneHandler = gone.Handler!;
            c.Render(C(false));
            Check(!defaults.IsRegistered(gone), "(c) unregistered at unmount");
            // Reactor disconnects a removed view's handlers when it unloads; on Android that is at once, so MAUI can't map
            // the view again and the real path is unavailable: the hook's own guard is driven with the captured handler.
            var connected = goneHandler.VirtualView is not null;
            Note($"(c) the unmounted view's handler still maps it: {connected}");
            var before = defaults.Writes;
            if (connected) goneHandler.UpdateValue(nameof(ITextStyle.TextColor));
            else defaults.OnMapped(goneHandler, gone, DefaultKey.ButtonText);
            Equal(before, defaults.Writes, "(c) nothing written to an unmounted view");
            p.Handler!.UpdateValue(nameof(ITextStyle.TextColor));
            Check(defaults.Writes > before, "(c) the same mapping on a mounted view repairs (positive control)");
        }
        finally
        {
            await Restore(c, original);
        }
#endif
    }

    /// <summary>
    /// The alias and the file name render the face; a missing family is reported (definite on iOS and Mac Catalyst,
    /// suspected on Android 14+); the system aliases, a weight-suffixed one included, aren't; and Reactor adds no MAUI
    /// font warning: the captured count equals plain MAUI's for the same families (whose capture is checked by a line
    /// logged through the app's logger factory).
    /// </summary>
    // The larger width difference between a view and a default-face one over two samples.
    private static double FaceDifference(IView view, IView reference) =>
        new[] { "WWWW iiii", "Registered alias" }.Max(sample => Math.Abs(LookPlatform.TextWidth(view, sample) - LookPlatform.TextWidth(reference, sample)));

    private static async Task FontsEvidence(FixtureContext c, ElementHandlerRegistry registry)
    {
        string[] families = ["OpenSansRegular", "OpenSans-Regular.ttf", "sans-serif", "sans-serif-medium", "NoSuchFont4d"];
        var reports = new List<string>();
        LookReports.ResetForTests();
        FontEvidence.ResetForTests(null);
        LookReports.Observer = (operation, message) => { if (operation == "FontFamily") reports.Add(message); };
        var decisions = new List<string>();
        FontEvidence.DecidedForTests = (family, resolved) => decisions.Add($"{family}→{resolved ?? "null"}");
        var deferredBefore = FontEvidence.DeferredForTests;
        static List<string> FontWarningLines() => [.. CapturedLogs.Lines.Where(l => l.Contains("font", StringComparison.OrdinalIgnoreCase) && !l.Contains("ReactorLook", StringComparison.Ordinal))];
        try
        {
            CapturedLogs.Clear();
            IPlatformApplication.Current?.Services.GetService<ILoggerFactory>()?.CreateLogger("ReactorLook").LogWarning("positive control: font capture");
            Check(CapturedLogs.Lines.Any(l => l.Contains("positive control: font capture", StringComparison.Ordinal)), "the log capture sees the app's logger");

            // Plain MAUI with the same families: MAUI's own warnings. MAUI warns once per name and caches it, so plain MAUI's
            // missing family is spelled apart from Reactor's.
            var plain = new MauiStack { Spacing = 4 };
            foreach (var family in families) plain.Add(new MauiLabel { Text = family, FontFamily = family == "NoSuchFont4d" ? "NoSuchFont4dPlain" : family });
            // The face's positive control: plain MAUI's alias and default labels, measured as they render.
            var plainAlias = new MauiLabel { Text = "Registered alias", FontFamily = "OpenSansRegular" };
            var plainDefaultFace = new MauiLabel { Text = "Registered alias" };
            plain.Add(plainAlias);
            plain.Add(plainDefaultFace);
            CapturedLogs.Clear();
            c.ShowNative(plain);
            await NativeLoaded(c, (View)plain[^1]);
            await c.Settle(300);
            var plainLines = FontWarningLines();
            var plainWarnings = plainLines.Count;
            Note($"plain MAUI: the alias {LookPlatform.Font(plainAlias)} measures {FaceDifference(plainAlias, plainDefaultFace)} from the default face");
            c.Unmount();
            await c.Settle(200);

            CapturedLogs.Clear();
            c.Show(VStack(4, [
                Label("Registered alias").AutomationId("font-default"),
                .. families.Select((f, i) => (Element)Label(i < 2 ? "Registered alias" : f).FontFamily(f).AutomationId($"font-{i}"))]), registry);
            await Loaded<IView>(c, $"font-{families.Length - 1}");
            await c.Settle(300);
            if (c.UnhandledErrors.Count > 0) Note($"errors: {string.Join(" | ", c.UnhandledErrors.Select(e => e.ToString()))}");
            var alias = c.ById<IView>("font-0");
            var fileName = c.ById<IView>("font-1");
            var plainDefault = c.ById<IView>("font-default");
            var reactorLines = FontWarningLines();
            var reactorWarnings = reactorLines.Count;
            var missing = c.ById<IView>($"font-{families.Length - 1}");
            Note($"decisions [{string.Join(", ", decisions)}], deferred {FontEvidence.DeferredForTests - deferredBefore}");
            Note($"the missing family's view: {missing.GetType().Name}, platform {missing.Handler?.PlatformView?.GetType().Name}, font {LookPlatform.Font(missing)}");
            Note($"alias {LookPlatform.Font(alias)} ({LookPlatform.TextWidth(alias, "Registered alias"):0.0}), file name {LookPlatform.Font(fileName)}, default {LookPlatform.Font(plainDefault)} ({LookPlatform.TextWidth(plainDefault, "Registered alias"):0.0}); reports [{string.Join(" | ", reports)}]; MAUI font warnings: plain {plainWarnings}, Reactor {reactorWarnings}");
            // The face, by name (Open Sans and the system face measure almost alike on some strings: 102.3 vs 102.2 on iOS).
            Check(LookPlatform.Font(alias) != LookPlatform.Font(plainDefault), "the registered alias renders its face");
            var difference = FaceDifference(alias, plainDefault);
            Note($"the alias measures {difference} from the default face");
            // Two samples: a face can measure almost like the system's on one string (Open Sans and Apple's system face on
            // "Registered alias", 102.3 vs 102.2 on iOS; Open Sans and Segoe UI Variable on "WWWW iiii" on Windows).
            Check(difference > 0.5, "and measures as its face");
            Equal(LookPlatform.Font(alias), LookPlatform.Font(fileName), "the file name renders the alias's face");
            Check(!reports.Any(r => r.Contains("sans-serif", StringComparison.Ordinal)), "the system aliases, weight-suffixed included, aren't reported");
            Check(!reports.Any(r => r.Contains("OpenSans", StringComparison.Ordinal)), "registered spellings aren't reported");
            if (OperatingSystem.IsWindows())
            {
                // Windows' MAUI warns for names the plain run already warned for (sans-serif and the rest), so the counts
                // differ by MAUI's cache, not Reactor: each of Reactor's warnings must be one plain MAUI gave for the same
                // name, as a multiset (a warning given twice needs two), with the missing family spelled apart for plain
                // MAUI (PR #29 L14).
                var plainLeft = plainLines.Select(l => l.Replace("NoSuchFont4dPlain", "NoSuchFont4d", StringComparison.Ordinal))
                    .GroupBy(l => l).ToDictionary(g => g.Key, g => g.Count());
                var added = new List<string>();
                foreach (var line in reactorLines)
                {
                    if (plainLeft.TryGetValue(line, out var left) && left > 0) plainLeft[line] = left - 1;
                    else added.Add(line);
                }
                Check(added.Count == 0, $"Reactor adds no MAUI font warning: [{string.Join(" | ", added)}] (plain {plainWarnings}, Reactor {reactorWarnings})");
            }
            else
            {
                Equal(plainWarnings, reactorWarnings, "Reactor adds no MAUI font warning");
            }
#if IOS || MACCATALYST
            Equal(1, reports.Count(r => r.Contains("NoSuchFont4d")), "a missing family: a definite report");
#elif ANDROID
            if (OperatingSystem.IsAndroidVersionAtLeast(34)) Equal(1, reports.Count(r => r.Contains("NoSuchFont4d")), "a missing family: a suspected fallback");
            else Equal(0, reports.Count, "below Android 14: nothing");
#endif
        }
        finally
        {
            LookReports.Observer = null;
            c.Unmount();
            await c.Settle(200);
        }
    }
}
