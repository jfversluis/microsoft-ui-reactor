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

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// Spec 909 V-15 (phase 5's parity harness): on Android, a system night-mode switch changed only text colours, and
/// ParityFixture's plain-MAUI and Reactor variants changed different ones. This characterizes a page with a label, a
/// button and an entry (no colour set anywhere) as plain MAUI built in C#, Reactor direct and Reactor Controls, in the
/// system's light, dark and light again: what the window shows behind the page, the page's and window's backgrounds,
/// each view's text colour and the button's background. It asserts nothing but that the switch happened.
/// </summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> NightModeFixtures() =>
    [
        new("Characterize_NightMode_Defaults [plain]", c => NightModeDefaults(c, null, "plain"), 120, OnDemand: true),
        .. Renderers.Select(r => new Fixture($"Characterize_NightMode_Defaults [{r.Name}]", c => NightModeDefaults(c, r.Create(), r.Name), 120, OnDemand: true)),
        // As launched (the host sets the system appearance before the app starts): no switch, one reading.
        new("Characterize_NightMode_AsLaunched [plain]", c => NightModeAsLaunched(c, null, "plain"), 60, OnDemand: true),
        .. Renderers.Select(r => new Fixture($"Characterize_NightMode_AsLaunched [{r.Name}]", c => NightModeAsLaunched(c, r.Create(), r.Name), 60, OnDemand: true)),
        .. Renderers.Select(r => new Fixture($"Theme_SystemNightMode_EntryFollowsAsMauis [{r.Name}]", c => NightModeEntryFollows(c, r.Create(), r.Name), 180)),
    ];

    /// <summary>
    /// Spec 909 V-15: after a system appearance change, an entry with no text or placeholder color shows what MAUI's own
    /// entry shows (Android: MAUI maps both again and reads the theme's default; the direct entry didn't, and kept its
    /// light-theme black text in dark). The oracle is a plain MAUI entry on the same page, in the same run. Skips without a
    /// host that switches the system appearance.
    /// </summary>
    private static async Task NightModeEntryFollows(FixtureContext c, ElementHandlerRegistry registry, string variant)
    {
#if WINDOWS || MACCATALYST
        await Task.CompletedTask;
        throw new SkipException("Android and iOS: the system appearance is switched by the host");
#else
        var app = Application.Current!;
        await NightStartLight(c);
        var plain = new MauiEntry { Text = "plain", Placeholder = "plain hint", AutomationId = "nf-plain" };
        var plainEmpty = new MauiEntry { Placeholder = "plain hint", AutomationId = "nf-plain-empty" };
        c.Show(VStack(8,
            Entry("reactor").AutomationId("nf-entry"),
            Entry("", placeholder: "reactor hint").AutomationId("nf-empty"),
            XamlHost(new VerticalStackLayout { plain, plainEmpty })).Padding(12), registry);
        var entry = await Loaded<IView>(c, "nf-entry");
        var empty = c.ById<IView>("nf-empty");
        await c.WaitFor(() => plainEmpty.Handler?.PlatformView is not null, "the plain entries to connect");
        await c.Settle(400);
        var rows = new List<string>();
        try
        {
            foreach (var to in new[] { AppTheme.Dark, AppTheme.Light })
            {
                var name = to == AppTheme.Dark ? "dark" : "light";
                if (to == AppTheme.Dark) await FirstSwitch(to);
                else Check(await SystemAppearance(name, () => app.RequestedTheme == to), $"the system appearance became {name}");
                await c.Settle(1200);
                string Text(IView v) => LookPlatform.Describe(LookPlatform.TextColor(v));
                string Hint(IView v) => NightPlatform.HintColor(v);
                rows.Add($"{name}: text MAUI {Text(plain)} / {variant} {Text(entry)}; placeholder MAUI {Hint(plainEmpty)} / {variant} {Hint(empty)}");
                Console.WriteLine($"#   {rows[^1]}");
                Check(Text(plain) == Text(entry), $"{name}: the entry's text color is MAUI's entry's ({Text(plain)}), got {Text(entry)}");
                Check(Hint(plainEmpty) == Hint(empty), $"{name}: the entry's placeholder color is MAUI's entry's ({Hint(plainEmpty)}), got {Hint(empty)}");
            }
        }
        finally
        {
            await SystemAppearance("light", () => app.RequestedTheme == AppTheme.Light);
        }
#endif
    }

    internal sealed record NightState(string Theme, string Behind, string PageBackground, string WindowBackground,
        string Label, string Button, string ButtonBackground, string Entry, string Layers, string ThemeNow);

    private static async Task NightModeAsLaunched(FixtureContext c, ElementHandlerRegistry? registry, string variant)
    {
#if WINDOWS || MACCATALYST
        await Task.CompletedTask;
        throw new SkipException("Android and iOS");
#else
        await NightModeRun(c, registry, variant, asLaunched: true);
#endif
    }

    private static async Task<List<NightState>> NightModeRun(FixtureContext c, ElementHandlerRegistry? registry, string variant, bool asLaunched = false)
    {
        var app = Application.Current!;
        app.UserAppTheme = AppTheme.Unspecified;
        if (!asLaunched && app.RequestedTheme != AppTheme.Light) await FirstSwitch(AppTheme.Light);
        await c.Settle(800);

        if (registry is null)
        {
            var page = new ContentPage
            {
                AutomationId = "nm-page",
                Content = new VerticalStackLayout
                {
                    Padding = 12,
                    Spacing = 8,
                    Children =
                    {
                        new MauiLabel { Text = "label", AutomationId = "nm-label" },
                        new MauiButton { Text = "button", AutomationId = "nm-button" },
                        new MauiEntry { Text = "entry", AutomationId = "nm-entry" },
                    },
                },
            };
            c.Pages.Set(page);
        }
        else
        {
            c.Show(Page("night", VStack(8,
                Label("label").AutomationId("nm-label"),
                Button("button", () => { }).AutomationId("nm-button"),
                Entry("entry").AutomationId("nm-entry")).Padding(12)) with { AutomationId = "nm-page" }, registry);
        }
        var label = await Loaded<IView>(c, "nm-label");
        var button = c.ById<IView>("nm-button");
        var entry = c.ById<IView>("nm-entry");
        var pageView = c.ById<IView>("nm-page");
        Console.WriteLine($"#   {variant}: label {label.GetType().Name}, button {button.GetType().Name}, entry {entry.GetType().Name}, page {pageView.GetType().Name}");
        await c.Settle(600);

        var states = new List<NightState>();
        NightState Read(string theme) => new(theme,
            NightPlatform.Behind(pageView), NightPlatform.Background(pageView), NightPlatform.WindowBackground(pageView),
            LookPlatform.Describe(LookPlatform.TextColor(label)), LookPlatform.Describe(LookPlatform.TextColor(button)),
            NightPlatform.ButtonBackground(button), LookPlatform.Describe(LookPlatform.TextColor(entry)),
            NightPlatform.Layers(pageView), NightPlatform.ThemeNow(pageView));
        states.Add(Read(asLaunched ? $"launched {app.RequestedTheme}" : "light"));
        foreach (var to in asLaunched ? [] : new[] { AppTheme.Dark, AppTheme.Light })
        {
            var name = to == AppTheme.Dark ? "dark" : "light";
            if (to == AppTheme.Dark) await FirstSwitch(to);
            else Check(await SystemAppearance(name, () => app.RequestedTheme == to), $"the system appearance became {name} (MAUI's RequestedTheme)");
            await c.Settle(1500);
            states.Add(Read(name));
        }
        foreach (var s in states)
            Console.WriteLine($"#   {variant} {s.Theme,-5}: behind the page {s.Behind}; page bg {s.PageBackground}; window bg {s.WindowBackground}; " +
                              $"label {s.Label}; button text {s.Button}, bg {s.ButtonBackground}; entry {s.Entry}\n#     layers {s.Layers}\n#     theme now {s.ThemeNow}");
        c.Unmount();
        return states;
    }

    private static async Task NightModeDefaults(FixtureContext c, ElementHandlerRegistry? registry, string variant)
    {
#if WINDOWS || MACCATALYST
        await Task.CompletedTask;
        throw new SkipException("Android and iOS: the system appearance is switched by the host");
#else
        await NightModeRun(c, registry, variant);
#endif
    }
}

/// <summary>Reads for <see cref="Fixtures"/>' night-mode characterization.</summary>
internal static class NightPlatform
{
    /// <summary>What the window shows over the page's bottom area (no view there): the window's composed pixels.</summary>
    public static string Behind(IView page)
    {
#if ANDROID
        var native = (Android.Views.View)page.Handler!.PlatformView!;
        var decor = native.RootView!;
        using var bitmap = Android.Graphics.Bitmap.CreateBitmap(decor.Width, decor.Height, Android.Graphics.Bitmap.Config.Argb8888!)!;
        using (var canvas = new Android.Graphics.Canvas(bitmap)) decor.Draw(canvas);
        var at = new int[2];
        native.GetLocationInWindow(at);
        var x = at[0] + native.Width / 2;
        var y = at[1] + (int)(native.Height * 0.85);
        var pixel = bitmap.GetPixel(x, y);
        return $"#{pixel & 0xFFFFFF:X6}";
#elif IOS
        var native = (UIKit.UIView)page.Handler!.PlatformView!;
        var window = native.Window ?? throw new CheckFailedException("the page isn't in a window");
        var point = native.ConvertPointToView(new CoreGraphics.CGPoint(native.Bounds.Width / 2, native.Bounds.Height * 0.85), window);
        var format = new UIKit.UIGraphicsImageRendererFormat { Scale = 1 };
        var renderer = new UIKit.UIGraphicsImageRenderer(window.Bounds.Size, format);
        var image = renderer.CreateImage(_ => window.DrawViewHierarchy(window.Bounds, afterScreenUpdates: true));
        using var cg = image.CGImage!;
        var bytes = new byte[4];
        using var space = CoreGraphics.CGColorSpace.CreateSrgb();
        using (var context = new CoreGraphics.CGBitmapContext(bytes, 1, 1, 8, 4, space, CoreGraphics.CGImageAlphaInfo.PremultipliedLast))
            context.DrawImage(new CoreGraphics.CGRect(-point.X, point.Y - window.Bounds.Height + 1, window.Bounds.Width, window.Bounds.Height), cg);
        return $"#{bytes[0]:X2}{bytes[1]:X2}{bytes[2]:X2}";
#else
        return "-";
#endif
    }

    /// <summary>Android: each view from the page's platform view up to the decor view, with its background.</summary>
    public static string Layers(IView page)
    {
#if ANDROID
        var parts = new List<string>();
        for (var view = (Android.Views.View?)page.Handler!.PlatformView; view is not null; view = view.Parent as Android.Views.View)
            parts.Add($"{view.GetType().Name}={Drawable(view.Background)}");
        return string.Join(" < ", parts);
#else
        return "-";
#endif
    }

    /// <summary>The background of the root view of the window the page is in (Android: its own window's decor).</summary>
    public static string RootBackground(IView page)
    {
#if ANDROID
        return Drawable(((Android.Views.View)page.Handler!.PlatformView!).RootView?.Background);
#else
        return "-";
#endif
    }

    /// <summary>Android: what the activity's theme resolves now for windowBackground and colorBackground.</summary>
    public static string ThemeNow(IView page)
    {
#if ANDROID
        var context = ((Android.Views.View)page.Handler!.PlatformView!).Context!;
        var activity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
        string Resolve(Android.Content.Context ctx, int attr)
        {
            using var a = ctx.Theme!.ObtainStyledAttributes([attr]);
            var d = a.GetDrawable(0);
            return Drawable(d);
        }
        var night = (context.Resources!.Configuration!.UiMode & Android.Content.Res.UiMode.NightMask) == Android.Content.Res.UiMode.NightYes;
        return $"view context night {night}: windowBackground {Resolve(context, Android.Resource.Attribute.WindowBackground)}, colorBackground {Resolve(context, Android.Resource.Attribute.ColorBackground)}" +
               (activity is null ? "" : $"; activity windowBackground {Resolve(activity, Android.Resource.Attribute.WindowBackground)}");
#else
        return "-";
#endif
    }

    /// <summary>The page's own native background.</summary>
    public static string Background(IView page)
    {
#if ANDROID
        return Drawable(((Android.Views.View)page.Handler!.PlatformView!).Background);
#elif IOS
        return Ui(((UIKit.UIView)page.Handler!.PlatformView!).BackgroundColor, ((UIKit.UIView)page.Handler!.PlatformView!).TraitCollection);
#else
        return "-";
#endif
    }

    /// <summary>The window's background (Android: the decor view's; iOS: the UIWindow's).</summary>
    public static string WindowBackground(IView page)
    {
#if ANDROID
        return Drawable(((Android.Views.View)page.Handler!.PlatformView!).RootView?.Background);
#elif IOS
        var w = ((UIKit.UIView)page.Handler!.PlatformView!).Window;
        return w is null ? "-" : Ui(w.BackgroundColor, w.TraitCollection);
#else
        return "-";
#endif
    }

    public static string ButtonBackground(IView button)
    {
#if ANDROID
        return button.Handler?.PlatformView switch
        {
            Google.Android.Material.Button.MaterialButton m => m.BackgroundTintList is { } list ? $"#{list.DefaultColor & 0xFFFFFF:X6}" : "tint null",
            Android.Views.View v => Drawable(v.Background),
            _ => "-",
        };
#elif IOS
        return button.Handler?.PlatformView switch
        {
            UIKit.UIButton b => Ui(b.BackgroundColor, b.TraitCollection),
            _ => "-",
        };
#else
        return "-";
#endif
    }

    /// <summary>Android: the theme's window background now (what a window inflated now shows), as <c>Drawable</c> names it.</summary>
    public static string ThemeWindowBackground(IView page)
    {
#if ANDROID
        var context = ((Android.Views.View)page.Handler!.PlatformView!).Context!;
        using var a = context.Theme!.ObtainStyledAttributes([Android.Resource.Attribute.WindowBackground]);
        using var d = a.GetDrawable(0);
        return Drawable(d);
#else
        return "-";
#endif
    }

    /// <summary>The button's own fill, if it has one (Android: its background tint; iOS: its background color).</summary>
    public static Rgba? ButtonFill(IView button)
    {
#if ANDROID
        if (button.Handler?.PlatformView is not Android.Views.View v || v.BackgroundTintList is not { } list) return null;
        var color = new Android.Graphics.Color(list.GetColorForState(v.GetDrawableState(), new Android.Graphics.Color(list.DefaultColor)));
        return new Rgba(color.R / 255.0, color.G / 255.0, color.B / 255.0, color.A / 255.0);
#elif IOS
        if (button.Handler?.PlatformView is not UIKit.UIButton b || b.BackgroundColor is not { } c) return null;
        c.GetResolvedColor(b.TraitCollection).GetRGBA(out var r, out var g, out var bl, out var a);
        return a < 0.01 ? null : new Rgba(r, g, bl, a);
#else
        return null;
#endif
    }

    /// <summary>The color a text field draws its placeholder (hint) in.</summary>
    public static string HintColor(IView view)
    {
#if ANDROID
        return view.Handler?.PlatformView is Android.Widget.TextView t ? $"#{t.CurrentHintTextColor & 0xFFFFFF:X6}@{((uint)t.CurrentHintTextColor >> 24) / 255.0:0.00}" : "-";
#elif IOS
        if (view.Handler?.PlatformView is not UIKit.UITextField f || f.AttributedPlaceholder is not { Length: > 0 } p) return "-";
        var color = p.GetAttribute(UIKit.UIStringAttributeKey.ForegroundColor, 0, out _) as UIKit.UIColor;
        return color is null ? "default" : Ui(color, f.TraitCollection);
#else
        return "-";
#endif
    }

#if ANDROID
    private static string Drawable(Android.Graphics.Drawables.Drawable? d) => d switch
    {
        null => "none",
        Android.Graphics.Drawables.ColorDrawable cd => $"#{cd.Color.ToArgb() & 0xFFFFFF:X6}",
        _ => d.GetType().Name,
    };
#elif IOS
    private static string Ui(UIKit.UIColor? color, UIKit.UITraitCollection traits)
    {
        if (color is null) return "none";
        color.GetRGBA(out var r, out var g, out var b, out var a);
        var resolved = color.GetResolvedColor(traits);
        resolved.GetRGBA(out r, out g, out b, out a);
        return $"#{(int)Math.Round(r * 255):X2}{(int)Math.Round(g * 255):X2}{(int)Math.Round(b * 255):X2}{(a < 0.999 ? $"@{a:0.00}" : "")}";
    }
#endif
}
