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
        Renderers.Select(r => new Fixture($"Entry_NoPlaceholder_IsMauisPlatformPlaceholder [{r.Name}]", c => EntryNoPlaceholder(c, r.Create())));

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
        c.Unmount();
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
