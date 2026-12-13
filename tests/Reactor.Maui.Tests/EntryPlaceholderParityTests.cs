using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Reactor.Maui.Direct;
using Microsoft.UI.Reactor.Maui.Handlers;
using static Microsoft.UI.Reactor.Maui.Factories;
using MauiEntry = Microsoft.Maui.Controls.Entry;

namespace Microsoft.UI.Reactor.Maui.Tests;

/// <summary>
/// Phase 5's parity probe (Android page source): an entry with no placeholder declared has no placeholder at all, as MAUI's
/// own entry, on both registries; the direct entry's empty one became an Android hint ("") and an empty Apple placeholder.
/// </summary>
public sealed class EntryPlaceholderParityTests
{
    public static TheoryData<bool> Registries => new() { false, true };

    private static ElementHandlerRegistry Registry(bool direct) => direct ? DirectHandlers.CreateRegistry() : MauiHandlers.CreateRegistry();

    // The oracle is MAUI's entry itself (null until set, null again once cleared), not a constant. Mutant: the direct
    // entry's placeholder defaulting to "" (the bug) fails the first and the last comparison on the direct registry.
    [Theory]
    [MemberData(nameof(Registries))]
    public void AnUndeclaredPlaceholder_IsMauisDefault_AndADeclaredOneIsShownThenClearedToIt(bool direct)
    {
        var plain = new MauiEntry();
        var host = new TestHost(Registry(direct)).Render(Entry("x"));
        var entry = host.View<IEntry>();
        Assert.Equal(direct, entry is DirectEntry);
        Assert.Equal(plain.Placeholder, entry.Placeholder);

        // Positive control: a declared placeholder reaches the view.
        host.Render(Entry("x") with { Placeholder = "p" });
        Assert.Equal("p", host.View<IEntry>().Placeholder);

        host.Render(Entry("x"));
        plain.Placeholder = "p";
        plain.ClearValue(MauiEntry.PlaceholderProperty);
        Assert.Equal(plain.Placeholder, host.View<IEntry>().Placeholder);
    }
}
