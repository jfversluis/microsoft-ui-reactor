using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>A manifest as the oracles use it (spec 909 PI1, rev 2.6 PI1a): element ids, compared field by field, and page
/// ids, which are navigation subjects. On iOS and Mac Catalyst MAUI gives a page's AutomationId to its tab-bar item as
/// well, so a page id can't be unique as an element (5-1, run 49194431096); it is compared by presence in the
/// navigation oracle instead, so a missing page id still fails. Template ids (PI4) are expanded per item elsewhere.</summary>
public sealed record ManifestFile(IReadOnlySet<string> Elements, IReadOnlySet<string> Pages)
{
    public static ManifestFile Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var elements = new HashSet<string>(StringComparer.Ordinal);
        var pages = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in doc.RootElement.GetProperty("pages").EnumerateObject())
            foreach (var e in page.Value.EnumerateArray())
            {
                if (e.TryGetProperty("rule", out _)) continue;
                var id = e.GetProperty("id").GetString()!;
                var type = e.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
                if (id == page.Name || type.EndsWith("Page", StringComparison.Ordinal)) pages.Add(id);
                else elements.Add(id);
            }
        elements.ExceptWith(pages);
        return new(elements, pages);
    }

    /// <summary>The navigation oracle's <c>pages</c> field: the manifest page ids present anywhere in the source, sorted.
    /// Presence only (a tab bar shows every page's id); which page is current is V-10's <c>tab</c> and <c>title</c>.</summary>
    public FieldValue PagesPresent(IReadOnlyList<SourceNode> nodes) =>
        FieldValue.Of(string.Join(",", nodes.Where(n => n.Id is not null && Pages.Contains(n.Id)).Select(n => n.Id!).Distinct().Order(StringComparer.Ordinal)));
}
