using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MauiButton = Microsoft.Maui.Controls.Button;

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// Spec 905 §2.9 rule 8 (spec 909 V-15): after a runtime system appearance change, a Reactor page with no background shows
/// the theme's background, so the text colors Reactor repairs (rule 2) stay readable. On Android the window's background
/// is inflated once with the activity, and MAUI handles the change without recreating it: behind a page with no
/// background, white stayed after a switch to dark, under the labels Reactor had repaired to white. The oracle is WCAG's
/// contrast (at least 4.5) of each text color, composited, over the pixel behind the page; the button, whose text is on
/// its own fill, is compared with a plain MAUI button created in the same theme (as a launch in it would show). A page
/// whose app sets a background keeps it. Skips without a host that switches the system appearance.
/// </summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> NightModePageFixtures() =>
    [
        .. Renderers.Select(r => new Fixture($"Theme_SystemNightMode_PageFollows [{r.Name}]", c => NightModePageFollows(c, r.Create()), 180)),
        .. Renderers.Select(r => new Fixture($"Theme_SystemNightMode_AppPageBackgroundKept [{r.Name}]", c => NightModeAppPageBackgroundKept(c, r.Create()), 120)),
        new("Theme_SystemNightMode_AppNativePageBackgroundKept [color]", c => NightModeAppNativePageKept(c, "#E0F0FF"), 120),
        new("Theme_SystemNightMode_AppNativePageBackgroundKept [native white]", c => NightModeAppNativePageKept(c, "#FFFFFF"), 120),
        new("Theme_SystemNightMode_AppColorAfterRepair [color]", c => NightModeAppColorAfterRepair(c, "color"), 120),
        new("Theme_SystemNightMode_AppColorAfterRepair [brush]", c => NightModeAppColorAfterRepair(c, "brush"), 120),
        new("Theme_SystemNightMode_AppColorAfterRepair [same color]", c => NightModeAppColorAfterRepair(c, "same color"), 120),
        new("Theme_SystemNightMode_AppColorAfterRepair [native]", c => NightModeAppColorAfterRepair(c, "native"), 120),
        .. Renderers.Select(r => new Fixture($"Theme_SystemNightMode_ModalPageFollows [{r.Name}]", c => NightModeModal(c, r.Create()), 120)),
        new("Theme_SystemNightMode_ModalPageFollows [native white]", c => NightModeModal(c, MauiHandlers.CreateRegistry(), appWhite: true), 120),
        new("Theme_SystemNightMode_AppWindowBackgroundKept [color]", c => NightModeAppWindowKept(c, gradient: false), 120),
        new("Theme_SystemNightMode_AppWindowBackgroundKept [gradient]", c => NightModeAppWindowKept(c, gradient: true), 120),
        .. Renderers.Select(r => new Fixture($"Theme_SystemNightMode_DeferredReactorPageFirstHost [{r.Name}]", c => NightModeDeferredFirstHost(c, r.Create()), 120)),
        .. Renderers.SelectMany(r => new[] { true, false }.Select(app => new Fixture(
            $"Theme_SystemNightMode_NavigationPage{(app ? "BackgroundKept" : "Follows")} [{r.Name}]", c => NightModeNavigation(c, r.Create(), app), 120))),
    ];

    /// <summary>
    /// The first system appearance change a night-mode fixture makes: without a host that makes it (the CI device jobs
    /// don't), the fixture skips (ThemeSystemAppearance's pattern).
    /// </summary>
    internal static async Task FirstSwitch(AppTheme to)
    {
        var app = Application.Current!;
        if (!await SystemAppearance(to == AppTheme.Dark ? "dark" : "light", () => app.RequestedTheme == to))
            throw new SkipException("no host flipped the system appearance (REACTOR-LOOK-TOGGLE-SYSTEM, REACTOR_HOST_APPEARANCE=1)");
    }

    /// <summary>Starts in light: skips when the system is dark and no host switches it.</summary>
    internal static async Task NightStartLight(FixtureContext c)
    {
        var app = Application.Current!;
        app.UserAppTheme = AppTheme.Unspecified;
        if (app.RequestedTheme != AppTheme.Light) await FirstSwitch(AppTheme.Light);
        await c.Settle(500);
    }

    private static (Element Page, VerticalStackLayout PlainHost) NightModePage(string prefix)
    {
        var plainHost = new VerticalStackLayout();
        var page = Page(prefix, VStack(8,
            Label("label").AutomationId($"{prefix}-label"),
            Button("button", () => { }).AutomationId($"{prefix}-button"),
            Entry("entry").AutomationId($"{prefix}-entry"),
            XamlHost(plainHost)).Padding(12)) with { AutomationId = $"{prefix}-page" };
        return (page.WithKey(prefix), plainHost);
    }

    private static async Task NightModePageFollows(FixtureContext c, ElementHandlerRegistry registry)
    {
#if WINDOWS || MACCATALYST
        await Task.CompletedTask;
        throw new SkipException("Android and iOS: the system appearance is switched by the host");
#else
        var app = Application.Current!;
        await NightStartLight(c);
        var (before, beforeHost) = NightModePage("pf");
        c.Show(before, registry);
        await Loaded<IView>(c, "pf-entry");
        await c.Settle(400);
#if ANDROID
        // While the window shows the theme's background (no change since the activity inflated it), the page has none of
        // its own, as plain MAUI's.
        var page = c.ById<IView>("pf-page");
        var window = NightPlatform.WindowBackground(page);
        var theme = NightPlatform.ThemeWindowBackground(page);
        Console.WriteLine($"#   light, before any change here: window {window}, theme {theme}, page {NightPlatform.Background(page)}");
        if (window == theme) Check(NightPlatform.Background(page) == "none", $"with the window current, the page has no background of its own (got {NightPlatform.Background(page)})");
        else Check(NightPlatform.Background(page) == theme, $"behind a stale window ({window}), the page has the theme's background {theme} (got {NightPlatform.Background(page)})");
#endif
        try
        {
            await FirstSwitch(AppTheme.Dark);
            await c.Settle(1500);
            await PageReadable(c, "pf", beforeHost, dark: true, "dark, a page mounted before the change");

            // A page mounted after the change: MAUI maps its background at connect, behind the window still inflated light.
            var (after, afterHost) = NightModePage("pa");
            c.Render(after);
            await Loaded<IView>(c, "pa-entry");
            await c.Settle(800);
            await PageReadable(c, "pa", afterHost, dark: true, "dark, a page mounted after the change");

            Check(await SystemAppearance("light", () => app.RequestedTheme == AppTheme.Light), "the system appearance became light");
            await c.Settle(1500);
            await PageReadable(c, "pa", afterHost, dark: false, "light again");
        }
        finally
        {
            await SystemAppearance("light", () => app.RequestedTheme == AppTheme.Light);
        }
#endif
    }

    private static async Task PageReadable(FixtureContext c, string prefix, VerticalStackLayout plainHost, bool dark, string when)
    {
        var page = c.ById<IView>($"{prefix}-page");
        var label = c.ById<IView>($"{prefix}-label");
        var button = c.ById<IView>($"{prefix}-button");
        var entry = c.ById<IView>($"{prefix}-entry");
        var behind = Wcag.Parse(NightPlatform.Behind(page));
        var luminance = Wcag.Luminance(behind);
        Console.WriteLine($"#   {when}: behind the page {NightPlatform.Behind(page)} (luminance {luminance:0.000}), page bg {NightPlatform.Background(page)}, window bg {NightPlatform.WindowBackground(page)}");
        Check(dark ? luminance < 0.1 : luminance > 0.6, $"{when}: the page shows a {(dark ? "dark" : "light")} background (behind it {NightPlatform.Behind(page)}, luminance {luminance:0.000})");
        foreach (var (name, view) in new[] { ("label", label), ("entry", entry) })
        {
            var text = LookPlatform.TextColor(view) ?? throw new CheckFailedException($"{when}: no text color for the {name}");
            var contrast = Wcag.Contrast(Wcag.Over(text, behind), behind);
            Console.WriteLine($"#     {name} {LookPlatform.Describe(text)}: contrast {contrast:0.00}");
            Check(contrast >= 4.5, $"{when}: the {name}'s text ({LookPlatform.Describe(text)}) over the page ({NightPlatform.Behind(page)}) has contrast {contrast:0.00}, below 4.5");
        }

        // The button's text is on its own fill: as a plain MAUI button created in this theme (a launch in it) shows.
        var plain = new MauiButton { Text = "plain" };
        plainHost.Children.Clear();
        plainHost.Children.Add(plain);
        await c.WaitFor(() => plain.Handler?.PlatformView is not null, "the plain button to connect");
        await c.Settle(300);
        string Pair(IView v)
        {
            var fill = NightPlatform.ButtonFill(v) ?? behind;
            var text = LookPlatform.TextColor(v) ?? throw new CheckFailedException($"{when}: no text color for a button");
            return $"text {LookPlatform.Describe(text)} on {LookPlatform.Describe(fill)} (contrast {Wcag.Contrast(Wcag.Over(text, fill), fill):0.00})";
        }
        Console.WriteLine($"#     button {Pair(button)}; plain MAUI's {Pair(plain)}");
        Check(Pair(button) == Pair(plain), $"{when}: the button shows {Pair(button)}, a plain MAUI button created in this theme {Pair(plain)}");
    }

    private static async Task NightModeAppPageBackgroundKept(FixtureContext c, ElementHandlerRegistry registry)
    {
#if WINDOWS || MACCATALYST
        await Task.CompletedTask;
        throw new SkipException("Android and iOS: the system appearance is switched by the host");
#else
        var app = Application.Current!;
        await NightStartLight(c);
        c.Show(Page("kept", VStack(8, Label("label").AutomationId("pk-label")).Padding(12)) with
        {
            AutomationId = "pk-page",
            BackgroundColor = Color.FromArgb("#FFE0F0FF"),
        }, registry);
        var page = await Loaded<IView>(c, "pk-page");
        await c.Settle(400);
        var set = NightPlatform.Background(page);
        Console.WriteLine($"#   light: page bg {set}, behind {NightPlatform.Behind(page)}");
        try
        {
            await FirstSwitch(AppTheme.Dark);
            await c.Settle(1500);
            Console.WriteLine($"#   dark: page bg {NightPlatform.Background(page)}, behind {NightPlatform.Behind(page)}");
            Check(NightPlatform.Background(page) == set, $"the app's page background stays as set ({set}), got {NightPlatform.Background(page)}");
            Check(NightPlatform.Behind(page) == "#E0F0FF", $"the page shows the app's background #E0F0FF, got {NightPlatform.Behind(page)}");
        }
        finally
        {
            await SystemAppearance("light", () => app.RequestedTheme == AppTheme.Light);
        }
#endif
    }
}

public static partial class Fixtures
{
    /// <summary>The page is dark or light as asked, and the label's and entry's text reach contrast 4.5 over it.</summary>
    private static void TextReadable(IView page, IView label, IView entry, bool dark, string when)
    {
        var behind = Wcag.Parse(NightPlatform.Behind(page));
        var luminance = Wcag.Luminance(behind);
        Console.WriteLine($"#   {when}: behind the page {NightPlatform.Behind(page)} (luminance {luminance:0.000}), page bg {NightPlatform.Background(page)}, window bg {NightPlatform.WindowBackground(page)}");
        Check(dark ? luminance < 0.1 : luminance > 0.6, $"{when}: the page shows a {(dark ? "dark" : "light")} background (behind it {NightPlatform.Behind(page)}, luminance {luminance:0.000})");
        foreach (var (name, view) in new[] { ("label", label), ("entry", entry) })
        {
            var text = LookPlatform.TextColor(view) ?? throw new CheckFailedException($"{when}: no text color for the {name}");
            var contrast = Wcag.Contrast(Wcag.Over(text, behind), behind);
            Console.WriteLine($"#     {name} {LookPlatform.Describe(text)}: contrast {contrast:0.00}");
            Check(contrast >= 4.5, $"{when}: the {name}'s text ({LookPlatform.Describe(text)}) over the page ({NightPlatform.Behind(page)}) has contrast {contrast:0.00}, below 4.5");
        }
    }

    /// <summary>
    /// H1: a page's native background Reactor didn't write (an app's own page mapping, here set on the platform view) is
    /// never replaced, after a runtime switch either. "native white" is exactly the light theme's window color: on a page
    /// that isn't a modal, a theme color is still the app's (verification round 2). Android: the only platform rule 8
    /// writes on.
    /// </summary>
    private static async Task NightModeAppNativePageKept(FixtureContext c, string color)
    {
#if !ANDROID
        await Task.CompletedTask;
        throw new SkipException("Android: rule 8 writes only there");
#else
        var app = Application.Current!;
        await NightStartLight(c);
        c.Show(Page("an", VStack(8, Label("label").AutomationId("an-label")).Padding(12)) with { AutomationId = "an-page" }, MauiHandlers.CreateRegistry());
        var page = await Loaded<IView>(c, "an-page");
        // A drawable of the app's own (as its page mapping would set), not a write into one Reactor may have shown.
        ((Android.Views.View)page.Handler!.PlatformView!).Background = new Android.Graphics.Drawables.ColorDrawable(Android.Graphics.Color.ParseColor(color));
        await c.Settle(600);
        try
        {
            await FirstSwitch(AppTheme.Dark);
            await c.Settle(1500);
            Console.WriteLine($"#   dark: page bg {NightPlatform.Background(page)}, behind {NightPlatform.Behind(page)}");
            Check(NightPlatform.Background(page) == color, $"the app's native page background stays ({color}), got {NightPlatform.Background(page)}");
            Check(NightPlatform.Behind(page) == color, $"the page shows it, got {NightPlatform.Behind(page)}");
        }
        finally
        {
            await SystemAppearance("light", () => app.RequestedTheme == AppTheme.Light);
        }
#endif
    }

    /// <summary>
    /// Verification round 1: a page Reactor painted after a switch whose app then sets a solid color or brush shows the
    /// app's color (MAUI writes it into the page's existing ColorDrawable in place, so the drawable alone doesn't tell
    /// Reactor's color from the app's), and keeps it when the theme switches back.
    /// </summary>
    private static async Task NightModeAppColorAfterRepair(FixtureContext c, string how)
    {
#if !ANDROID
        // iOS: nothing is painted (rule 8 is Android's), so there's nothing to take over.
        if (how == "native") throw new SkipException("Android: the page's native drawable");
#endif
#if WINDOWS || MACCATALYST
        await Task.CompletedTask;
        throw new SkipException("Android and iOS: the system appearance is switched by the host");
#else
        var app = Application.Current!;
        await NightStartLight(c);
        c.Show(Page("ac", VStack(8, Label("label").AutomationId("ac-label")).Padding(12)) with { AutomationId = "ac-page" }, MauiHandlers.CreateRegistry());
        var page = await Loaded<IView>(c, "ac-page");
        await c.Settle(600);
        // The theme Reactor paints the page in: dark after a launch in light; light here already after a launch in dark
        // (the window then shows the dark it was inflated with), so the app's color is set in light and the switch is to dark.
        var launchedDark = false;
#if ANDROID
        launchedDark = NightPlatform.WindowBackground(page) != NightPlatform.ThemeWindowBackground(page);
#endif
        var repaired = launchedDark ? AppTheme.Light : AppTheme.Dark;
        var other = launchedDark ? AppTheme.Dark : AppTheme.Light;
        var painted = launchedDark ? "#FFFFFF" : "#121212";
        try
        {
            if (!launchedDark)
            {
                await FirstSwitch(AppTheme.Dark);
                await c.Settle(1500);
            }
            Console.WriteLine($"#   {repaired} (launched {(launchedDark ? "dark" : "light")}): page bg {NightPlatform.Background(page)}, behind {NightPlatform.Behind(page)}");
#if ANDROID
            Check(NightPlatform.Background(page) == painted, $"Reactor painted the page {painted} in {repaired} (page bg {NightPlatform.Background(page)})");
#endif
            // "same color": the app sets exactly the color Reactor showed (the drawable and its color are unchanged, so
            // only the page's own paint tells it's the app's). "native": app code writes the view's color directly,
            // in place, with no MAUI property (only the changed color tells it's not Reactor's).
            var expected = how == "same color" ? painted : "#E0F0FF";
            var color = Color.FromArgb("#FF" + expected[1..]);
            switch (how)
            {
                case "brush": ((ContentPage)page).Background = new SolidColorBrush(color); break;
#if ANDROID
                case "native": ((Android.Views.View)page.Handler!.PlatformView!).SetBackgroundColor(Android.Graphics.Color.ParseColor(expected)); break;
#endif
                default: ((ContentPage)page).BackgroundColor = color; break;
            }
            await c.Settle(800);
            Console.WriteLine($"#   app {how}: page bg {NightPlatform.Background(page)}, behind {NightPlatform.Behind(page)}");
            Check(NightPlatform.Behind(page) == expected, $"the app's {how} {expected} shows, got {NightPlatform.Behind(page)}");
            var otherName = other == AppTheme.Dark ? "dark" : "light";
            if (launchedDark) await FirstSwitch(other);
            else Check(await SystemAppearance(otherName, () => app.RequestedTheme == other), $"the system appearance became {otherName}");
            await c.Settle(1500);
            Console.WriteLine($"#   {otherName}: page bg {NightPlatform.Background(page)}, behind {NightPlatform.Behind(page)}");
            Check(NightPlatform.Behind(page) == expected, $"in {otherName}, the app's {how} {expected} still shows, got {NightPlatform.Behind(page)}");
        }
        finally
        {
            await SystemAppearance("light", () => app.RequestedTheme == AppTheme.Light);
        }
#endif
    }

    /// <summary>
    /// Verification round 1: a modal Reactor page open across a runtime switch follows it (MAUI gives a modal page with
    /// no background the window's background drawable, its theme's default, which Reactor may replace).
    /// </summary>
    private static async Task NightModeModal(FixtureContext c, ElementHandlerRegistry registry, bool appWhite = false)
    {
#if !ANDROID
        // "native white": the app's own drawable on the modal page's platform view (only Android's is ever replaced).
        if (appWhite) throw new SkipException("Android: the modal page's native drawable");
#endif
#if WINDOWS || MACCATALYST
        await Task.CompletedTask;
        throw new SkipException("Android and iOS: the system appearance is switched by the host");
#else
        var app = Application.Current!;
        await NightStartLight(c);
        c.Show(Page("mb", VStack(8, Label("base").AutomationId("mb-label")).Padding(12)) with { AutomationId = "mb-page" }, registry);
        var basePage = await Loaded<IView>(c, "mb-page");
        var modal = new ReactorPage(VStack(8,
            Label("label").AutomationId("md-label"),
            Entry("entry").AutomationId("md-entry")).Padding(12), registry) { AutomationId = "md-page" };
        await ((ContentPage)basePage).Navigation.PushModalAsync(modal, false);
        var label = await Loaded<IView>(c, "md-label");
        await c.Settle(800);
#if ANDROID
        // Verification round 3: the app gives the open modal a drawable of its own, of exactly the light theme's color. It
        // isn't the drawable MAUI gave the page, so it is the app's and stays.
        if (appWhite) ((Android.Views.View)modal.Handler!.PlatformView!).Background = new Android.Graphics.Drawables.ColorDrawable(Android.Graphics.Color.White);
#endif
        Console.WriteLine($"#   light: modal bg {NightPlatform.Background(modal)}, behind {NightPlatform.Behind(modal)}, root {NightPlatform.RootBackground(modal)}, layers {NightPlatform.Layers(modal)}");
        try
        {
            await FirstSwitch(AppTheme.Dark);
            await c.Settle(1500);
            Console.WriteLine($"#   dark: modal bg {NightPlatform.Background(modal)}, behind {NightPlatform.Behind(modal)}, root {NightPlatform.RootBackground(modal)}, layers {NightPlatform.Layers(modal)}");
            if (appWhite)
            {
                Check(NightPlatform.Background(modal) == "#FFFFFF", $"the app's own white drawable on the modal page stays, got {NightPlatform.Background(modal)}");
                Check(NightPlatform.Behind(modal) == "#FFFFFF", $"the modal page shows the app's white, got {NightPlatform.Behind(modal)}");
            }
            else TextReadable(modal, label, c.ById<IView>("md-entry"), dark: true, "dark, a modal page open across the switch");
        }
        finally
        {
            await SystemAppearance("light", () => app.RequestedTheme == AppTheme.Light);
            if (((ContentPage)basePage).Navigation.ModalStack.Count > 0) await ((ContentPage)basePage).Navigation.PopModalAsync(false);
        }
#endif
    }

    /// <summary>
    /// H1: the app's own window background (a color it set, or a gradient) is never painted over by a Reactor page: not
    /// at its first connect with no theme change, and not after a runtime switch (it isn't the theme's default). Android:
    /// elsewhere the window isn't behind the page this way.
    /// </summary>
    private static async Task NightModeAppWindowKept(FixtureContext c, bool gradient)
    {
#if !ANDROID
        await Task.CompletedTask;
        throw new SkipException("Android: the window's background shows behind a page with none");
#else
        var app = Application.Current!;
        await NightStartLight(c);
        var window = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity!.Window!;
        var original = window.DecorView.Background;
        Android.Graphics.Drawables.Drawable appBackground = gradient
            ? new Android.Graphics.Drawables.GradientDrawable(Android.Graphics.Drawables.GradientDrawable.Orientation.TopBottom!, [unchecked((int)0xFFFFE0C0), unchecked((int)0xFFC0E0FF)])
            : new Android.Graphics.Drawables.ColorDrawable(Android.Graphics.Color.ParseColor("#FFE0C0"));
        window.SetBackgroundDrawable(appBackground);
        try
        {
            c.Show(Page("aw", VStack(8, Label("label").AutomationId("aw-label")).Padding(12)) with { AutomationId = "aw-page" }, MauiHandlers.CreateRegistry());
            var page = await Loaded<IView>(c, "aw-page");
            await c.Settle(600);
            var before = NightPlatform.Behind(page);
            Console.WriteLine($"#   light: page bg {NightPlatform.Background(page)}, behind {before}, window {NightPlatform.WindowBackground(page)}");
            Check(NightPlatform.Background(page) == "none", $"with no theme change, the page isn't painted over the app's window background (page bg {NightPlatform.Background(page)})");
            await FirstSwitch(AppTheme.Dark);
            await c.Settle(1500);
            Console.WriteLine($"#   dark: page bg {NightPlatform.Background(page)}, behind {NightPlatform.Behind(page)}");
            Check(NightPlatform.Background(page) == "none", $"after a switch, the page isn't painted over the app's window background (page bg {NightPlatform.Background(page)})");
            Check(NightPlatform.Behind(page) == before, $"the page still shows the app's window background ({before}), got {NightPlatform.Behind(page)}");
        }
        finally
        {
            await SystemAppearance("light", () => app.RequestedTheme == AppTheme.Light);
            window.SetBackgroundDrawable(original);
        }
#endif
    }

    /// <summary>
    /// H3: a ReactorPage whose services come with its window is the first Reactor host after a runtime switch (the resolver
    /// starts with its root, after MAUI mapped the page): the page still shows the theme's background under its text.
    /// </summary>
    private static async Task NightModeDeferredFirstHost(FixtureContext c, ElementHandlerRegistry registry)
    {
#if WINDOWS || MACCATALYST
        await Task.CompletedTask;
        throw new SkipException("Android and iOS: the system appearance is switched by the host");
#else
        var app = Application.Current!;
        await NightStartLight(c);
        var services = ReactorServices.Default;
        try
        {
            await FirstSwitch(AppTheme.Dark);
            await c.Settle(1500);
            // The process as if no Reactor host had started yet (the window's record stays: it is the platform's).
            AndroidDefaults.ResetForTests();
            ReactorTheme.ResetForTests();
            ReactorServices.Default = null;
            var page = new ReactorPage(VStack(8,
                Label("label").AutomationId("df-label"),
                Entry("entry").AutomationId("df-entry")).Padding(12), registry) { AutomationId = "df-page" };
            ReactorServices.Default = services;
            c.Pages.Set(page);
            var label = await Loaded<IView>(c, "df-label");
            await c.Settle(800);
            Check(page.Scope is not null, "the page's tree mounted with its window's services");
            TextReadable(page, label, c.ById<IView>("df-entry"), dark: true, "dark, a deferred ReactorPage as the first host");
        }
        finally
        {
            ReactorServices.Default = services;
            await SystemAppearance("light", () => app.RequestedTheme == AppTheme.Light);
        }
#endif
    }

    /// <summary>
    /// M2: a Reactor page in an app's NavigationPage. With the navigation page's own background, that background stays
    /// behind the page after a runtime switch (the page isn't painted over it); without one, the page follows the theme.
    /// </summary>
    private static async Task NightModeNavigation(FixtureContext c, ElementHandlerRegistry registry, bool appBackground)
    {
#if WINDOWS || MACCATALYST
        await Task.CompletedTask;
        throw new SkipException("Android and iOS: the system appearance is switched by the host");
#else
#if IOS
        // iOS: a content page shows its own system background over its navigation page's (plain MAUI); nothing is
        // painted on iOS either way (rule 8 is Android's).
        if (appBackground) throw new SkipException("iOS: the content page's own system background covers its navigation page's (plain MAUI)");
#endif
        var app = Application.Current!;
        await NightStartLight(c);
        var hosted = new ReactorPage(VStack(8,
            Label("label").AutomationId("nv-label"),
            Entry("entry").AutomationId("nv-entry")).Padding(12), registry) { AutomationId = "nv-page" };
        var navigation = new NavigationPage(hosted);
        if (appBackground) navigation.BackgroundColor = Color.FromArgb("#FFE0F0FF");
        c.Pages.Set(navigation);
        var label = await Loaded<IView>(c, "nv-label");
        await c.Settle(800);
        try
        {
            await FirstSwitch(AppTheme.Dark);
            await c.Settle(1500);
            Console.WriteLine($"#   dark: page bg {NightPlatform.Background(hosted)}, behind {NightPlatform.Behind(hosted)}, layers {NightPlatform.Layers(hosted)}");
            if (appBackground)
            {
                Check(NightPlatform.Background(hosted) is "none" or "-", $"the page isn't painted over its navigation page's background (page bg {NightPlatform.Background(hosted)})");
                Check(NightPlatform.Behind(hosted) == "#E0F0FF", $"the page shows its navigation page's background #E0F0FF, got {NightPlatform.Behind(hosted)}");
            }
            else TextReadable(hosted, label, c.ById<IView>("nv-entry"), dark: true, "dark, in a navigation page");
        }
        finally
        {
            await SystemAppearance("light", () => app.RequestedTheme == AppTheme.Light);
        }
#endif
    }
}

/// <summary>WCAG 2's relative luminance and contrast ratio, over sRGB.</summary>
internal static class Wcag
{
    public static Rgba Parse(string hex) =>
        hex is ['#', _, _, _, _, _, _, ..]
            ? new(Convert.ToInt32(hex[1..3], 16) / 255.0, Convert.ToInt32(hex[3..5], 16) / 255.0, Convert.ToInt32(hex[5..7], 16) / 255.0, 1)
            : throw new CheckFailedException($"not a color: {hex}");

    /// <summary>A translucent color composited over an opaque one.</summary>
    public static Rgba Over(Rgba top, Rgba bottom) =>
        new(top.R * top.A + bottom.R * (1 - top.A), top.G * top.A + bottom.G * (1 - top.A), top.B * top.A + bottom.B * (1 - top.A), 1);

    public static double Luminance(Rgba c)
    {
        static double Linear(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
    }

    public static double Contrast(Rgba a, Rgba b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }
}
