using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui;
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
    ];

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
        app.UserAppTheme = AppTheme.Unspecified;
        if (app.RequestedTheme != AppTheme.Light && !await SystemAppearance("light", () => app.RequestedTheme == AppTheme.Light))
            throw new SkipException("no host sets the system appearance (REACTOR_HOST_APPEARANCE=1)");
        await c.Settle(500);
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
            Check(await SystemAppearance("dark", () => app.RequestedTheme == AppTheme.Dark), "the system appearance became dark");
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
        app.UserAppTheme = AppTheme.Unspecified;
        if (app.RequestedTheme != AppTheme.Light && !await SystemAppearance("light", () => app.RequestedTheme == AppTheme.Light))
            throw new SkipException("no host sets the system appearance (REACTOR_HOST_APPEARANCE=1)");
        await c.Settle(500);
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
            Check(await SystemAppearance("dark", () => app.RequestedTheme == AppTheme.Dark), "the system appearance became dark");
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
