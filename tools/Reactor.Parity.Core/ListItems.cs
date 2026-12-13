using System.Text.RegularExpressions;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>ParityFixture's keyed list in a page source (spec 909 V-3): the realized items whose bound-key id
/// (<c>fx_item_NN</c>) is visible, each with whether its text is the one its key's data says (<c>Item NN</c>).</summary>
public static partial class ListItems
{
    public sealed record Item(string Id, string? Text, bool TextMatches);

    [GeneratedRegex(@"^fx_item_(\d+)$")]
    private static partial Regex ItemId();

    public static (IReadOnlyList<Item> Visible, int Hidden) Visible(PlatformKind platform, string xml, string appPackage)
    {
        var visible = new List<Item>();
        var hidden = 0;
        foreach (var n in SourceParser.Parse(platform, xml, appPackage))
        {
            if (n.Id is null || ItemId().Match(n.Id) is not { Success: true } m) continue;
            if (!IsVisible(platform, n.Attributes)) { hidden++; continue; }
            var expected = $"Item {m.Groups[1].Value}";
            var text = TextOf(platform, n.Attributes);
            visible.Add(new(n.Id, text, text == expected));
        }
        return (visible, hidden);
    }

    static bool IsVisible(PlatformKind p, IReadOnlyDictionary<string, string> a) => p switch
    {
        PlatformKind.Ios => a.GetValueOrDefault("visible") != "false",
        PlatformKind.Android => a.GetValueOrDefault("displayed") != "false",
        PlatformKind.Windows => !string.Equals(a.GetValueOrDefault("IsOffscreen"), "true", StringComparison.OrdinalIgnoreCase),
        _ => !(a.GetValueOrDefault("width") == "0" || a.GetValueOrDefault("height") == "0"),
    };

    static string? TextOf(PlatformKind p, IReadOnlyDictionary<string, string> a) => p switch
    {
        PlatformKind.Ios => a.GetValueOrDefault("label"),
        PlatformKind.Android => a.GetValueOrDefault("text"),
        PlatformKind.Windows => a.GetValueOrDefault("Name"),
        _ => a.GetValueOrDefault("value") is { Length: > 0 } v ? v : a.GetValueOrDefault("label") ?? a.GetValueOrDefault("title"),
    };
}
