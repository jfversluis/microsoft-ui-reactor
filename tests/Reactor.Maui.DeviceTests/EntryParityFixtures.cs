using Microsoft.UI.Reactor.Maui;
using Microsoft.UI.Reactor.Hosting;
using static Microsoft.UI.Reactor.Maui.Factories;
using static Reactor.Maui.DeviceTests.FixtureContext;
using MauiEntry = Microsoft.Maui.Controls.Entry;

namespace Reactor.Maui.DeviceTests;

/// <summary>
/// Phase 5's parity probe (the Android page source): an entry with no placeholder declared shows the platform's placeholder
/// as MAUI's own entry does (no Android hint, no Apple placeholder), on both registries; the direct entry's empty
/// placeholder was an Android hint "" (in the accessibility tree) and an empty Apple attributed placeholder.
/// </summary>
public static partial class Fixtures
{
    private static IEnumerable<Fixture> EntryParityFixtures() =>
        Renderers.SelectMany(r => new Fixture[]
        {
            new($"Entry_NoPlaceholder_IsMauisPlatformPlaceholder [{r.Name}]", c => EntryNoPlaceholder(c, r.Create())),
            new($"View_NoAutomationId_IsMauisPlatformIdentifier [{r.Name}]", c => ViewNoAutomationId(c, r.Create())),
        });

    // What the platform's automation identifier reads, null when it has none.
    private static string? NativeAutomationId(IView view) => view.Handler?.PlatformView switch
    {
#if ANDROID
        Android.Views.View v => v.ContentDescription,
#elif IOS || MACCATALYST
        UIKit.UIView v => v.AccessibilityIdentifier,
#elif WINDOWS
        Microsoft.UI.Xaml.FrameworkElement v => Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(v),
#endif
        var other => throw new CheckFailedException($"cannot read an automation id from {other?.GetType().Name ?? "null"}"),
    };

    // PR #39 review L1: a view mounted without an AutomationId has MAUI's platform identifier (a direct view's was "").
    private static async Task ViewNoAutomationId(FixtureContext c, ElementHandlerRegistry registry)
    {
        static string Q(string? s) => s is null ? "(null)" : $"'{s}'";
        var plain = new View[] { new Microsoft.Maui.Controls.Label { Text = "lab" }, new MauiEntry { Text = "ent" }, new Microsoft.Maui.Controls.Button { Text = "but" } };
        c.ShowNative(new VerticalStackLayout { plain[0], plain[1], plain[2], new Microsoft.Maui.Controls.Label { Text = "anchor", AutomationId = "aid-anchor" } });
        await c.WaitFor(() => plain.All(v => v.Handler?.PlatformView is not null), "the plain views to connect");
        await c.Settle(200);
        var maui = plain.Select(v => NativeAutomationId(v)).ToArray();
        // The reading's positive control: a declared id reaches the platform.
        var anchor = NativeAutomationId(c.ById<IView>("aid-anchor"));
        c.Unmount();
        Console.WriteLine($"#   MAUI: label {Q(maui[0])}, entry {Q(maui[1])}, button {Q(maui[2])}; declared {Q(anchor)}");

        c.Show(VStack(Label("lab"), Entry("ent"), Button("but"), Label("anchor").AutomationId("aid-anchor")), registry);
        await Loaded<IView>(c, "aid-anchor");
        await c.Settle(300);
        var reactor = new IView[] { c.Find<ILabel>(l => l.Text == "lab"), c.Find<IEntry>(), c.Find<ITextButton>(b => b.Text == "but") };
        var ids = reactor.Select(NativeAutomationId).ToArray();
        Console.WriteLine($"#   Reactor ({string.Join(", ", reactor.Select(v => v.GetType().Name))}): label {Q(ids[0])}, entry {Q(ids[1])}, button {Q(ids[2])}");
        Equal("aid-anchor", NativeAutomationId(c.ById<IView>("aid-anchor")), "a declared AutomationId reaches the platform");
        for (var i = 0; i < 3; i++)
            Check(maui[i] == ids[i], $"{reactor[i].GetType().Name} without an AutomationId: the platform's identifier is MAUI's: MAUI {Q(maui[i])}, Reactor {Q(ids[i])}");
    }

    // What the platform view shows as the placeholder, null when it has none.
    private static string? NativePlaceholder(IEntry entry) => entry.Handler?.PlatformView switch
    {
#if ANDROID
        Android.Widget.EditText edit => edit.Hint,
#elif IOS || MACCATALYST
        UIKit.UITextField field => field.Placeholder is { } p ? p : field.AttributedPlaceholder?.Value,
#elif WINDOWS
        Microsoft.UI.Xaml.Controls.TextBox box => string.IsNullOrEmpty(box.PlaceholderText) ? null : box.PlaceholderText,
#endif
        var other => throw new CheckFailedException($"cannot read a placeholder from {other?.GetType().Name ?? "null"}"),
    };

    private static async Task EntryNoPlaceholder(FixtureContext c, ElementHandlerRegistry registry)
    {
        // The oracle: MAUI's own entry, on this platform, before a placeholder, with one, and with it cleared.
        var plain = new MauiEntry { Text = "abc", AutomationId = "ph-plain" };
        c.ShowNative(new VerticalStackLayout { plain });
        await c.WaitFor(() => plain.Handler?.PlatformView is not null, "the plain entry to connect");
        await c.Settle(200);
        var plainNone = NativePlaceholder(plain);
        plain.Placeholder = "p";
        await c.Settle(100);
        var plainSet = NativePlaceholder(plain);
        plain.ClearValue(MauiEntry.PlaceholderProperty);
        await c.Settle(100);
        var plainCleared = NativePlaceholder(plain);
        // The bug state's control (PR #39 L2): an empty placeholder is a platform placeholder on Android and Apple, so the
        // comparisons below can tell it from none. Windows shows "" and none alike (its PlaceholderText is "" either way).
        // On Apple MAUI leaves a first "" unset; one that replaces a placeholder is an empty attributed placeholder (the
        // direct entry's old state once its placeholder was removed), so the control writes one first.
        plain.Placeholder = "p";
        await c.Settle(100);
        plain.Placeholder = "";
        await c.Settle(100);
        var plainEmpty = NativePlaceholder(plain);
        c.Unmount();
        Console.WriteLine($"#   MAUI's entry with an empty placeholder: {(plainEmpty is null ? "(null)" : $"'{plainEmpty}'")}");
        if (DeviceInfo.Platform != DevicePlatform.WinUI)
            Check(plainEmpty is not null, "an empty placeholder reads as one on this platform (the bug state's control)");
        Console.WriteLine($"#   MAUI's entry: none '{plainNone ?? "(null)"}', set '{plainSet ?? "(null)"}', cleared '{plainCleared ?? "(null)"}'");
        Equal("p", plainSet, "MAUI's entry shows a set placeholder (the reading's positive control)");

        c.Show(VStack(Entry("abc").AutomationId("ph")), registry);
        var entry = await Loaded<IEntry>(c, "ph");
        await c.Settle(200);
        var none = NativePlaceholder(entry);
        c.Render(VStack((Entry("abc") with { Placeholder = "p" }).AutomationId("ph")));
        await c.Settle(200);
        var set = NativePlaceholder(entry);
        c.Render(VStack(Entry("abc").AutomationId("ph")));
        await c.Settle(200);
        var cleared = NativePlaceholder(entry);
        Console.WriteLine($"#   {entry.GetType().Name}: none '{none ?? "(null)"}', set '{set ?? "(null)"}', cleared '{cleared ?? "(null)"}'");
        static string Q(string? s) => s is null ? "(null)" : $"'{s}'";
        Check(plainNone == none, $"no placeholder declared: the platform's placeholder is MAUI's entry's: MAUI {Q(plainNone)}, Reactor {Q(none)}");
        Equal("p", set, "a declared placeholder is shown");
        Check(plainCleared == cleared, $"a placeholder no longer declared: the platform's placeholder is MAUI's entry's once cleared: MAUI {Q(plainCleared)}, Reactor {Q(cleared)}");
    }
}
