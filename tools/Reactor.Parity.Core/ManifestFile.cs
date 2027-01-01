using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>A manifest as the oracles use it (spec 909 PI1, PI1a, PI4). Element ids are compared field by field. Page ids
/// are navigation subjects (rev 2.6): on iOS and Mac Catalyst MAUI gives a page's AutomationId to its tab-bar item as
/// well, so a page id can't be unique as an element (5-1, run 49194431096); its presence is the navigation oracle's
/// <c>pages</c> field, so a missing page id still fails. Template ids: bound keys (PI4.1) match their format, e.g.
/// <c>fx_{0}</c>, and viewport slots (PI4.2) are named <c>id@0</c>, <c>id@1</c>, … by position among the visible ones.</summary>
public sealed record ManifestFile(IReadOnlySet<string> Elements, IReadOnlySet<string> Pages, IReadOnlyList<string> BoundFormats, IReadOnlySet<string> Slots)
{
    public static ManifestFile Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var elements = new HashSet<string>(StringComparer.Ordinal);
        var pages = new HashSet<string>(StringComparer.Ordinal);
        var formats = new List<string>();
        var slots = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in doc.RootElement.GetProperty("pages").EnumerateObject())
            foreach (var e in page.Value.EnumerateArray())
            {
                var id = e.GetProperty("id").GetString()!;
                var type = e.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
                var rule = e.TryGetProperty("rule", out var r) ? r.GetString() : null;
                if (rule == "boundKey") { if (!formats.Contains(id)) formats.Add(id); continue; }
                if (rule == "viewportSlot") { slots.Add(id); continue; }
                if (id == page.Name || type.EndsWith("Page", StringComparison.Ordinal)) pages.Add(id);
                else elements.Add(id);
            }
        elements.ExceptWith(pages);
        elements.ExceptWith(slots);
        return new(elements, pages, formats, slots);
    }

    /// <summary>The navigation oracle's <c>pages</c> field (rev 3.0, S1): the **current content page(s)** — manifest page
    /// ids on nodes outside the tab bar, authentic only: on iOS a label fallback never counts, and with the JSON source's
    /// identifier set (<paramref name="authentic"/>, V-4 route 2) an id that isn't a real identifier doesn't either. A page
    /// id that survives only as its tab-bar alias is therefore *absent* here (NC-missing-page-id can't hide behind it).</summary>
    public FieldValue PagesPresent(IReadOnlyList<SourceNode> nodes, IReadOnlySet<string>? authentic = null) =>
        Join(nodes.Where(n => n.Id is not null && Pages.Contains(n.Id) && !n.Attributes.ContainsKey(SourceParser.InTabBar) && Authentic(n, authentic)));

    /// <summary>The navigation oracle's <c>tabs</c> field (rev 3.0, S1): the manifest ids of the tab bar's items (on Apple a
    /// page's id rides on its tab item too), authentic only, sorted.</summary>
    public FieldValue TabIdsPresent(IReadOnlyList<SourceNode> nodes, IReadOnlySet<string>? authentic = null) =>
        Join(nodes.Where(n => n.Id is not null && (Pages.Contains(n.Id) || Elements.Contains(n.Id)) && n.Attributes.ContainsKey(SourceParser.InTabBar) && Authentic(n, authentic)));

    /// <summary>PO7/F10 on Windows (rev 3.0): the manifest element UIA reports keyboard focus on, or "" when focus is on
    /// something outside the manifest (the tab strip, the window). Other platforms' sources don't say: not observed.</summary>
    public FieldValue FocusedId(PlatformKind platform, IReadOnlyList<SourceNode> nodes) => platform != PlatformKind.Windows
        ? FieldValue.NotObserved
        : FieldValue.Of(nodes.FirstOrDefault(n => n.Id is not null && n.Attributes.GetValueOrDefault("HasKeyboardfocus") == "True"
            && (Elements.Contains(n.Id) || IsBoundItem(n.Id) || IsSlot(n.Id)))?.Id ?? "");

    static bool Authentic(SourceNode n, IReadOnlySet<string>? authentic) =>
        !n.Attributes.ContainsKey(SourceParser.LabelFallback) && (authentic is null || authentic.Contains(n.Id!));

    static FieldValue Join(IEnumerable<SourceNode> nodes) => FieldValue.Of(string.Join(",", nodes.Select(n => n.Id!).Distinct().Order(StringComparer.Ordinal)));

    /// <summary>Whether a source id is a bound-key item id (PI4.1): it matches a format and isn't another manifest id.</summary>
    public bool IsBoundItem(string id) =>
        !Elements.Contains(id) && !Pages.Contains(id) && BoundFormats.Any(f => FormatRegex(f).IsMatch(id));

    static Regex FormatRegex(string format)
    {
        var parts = format.Split("{0}");
        return new Regex("^" + Regex.Escape(parts[0]) + "[a-z0-9_]+" + Regex.Escape(parts.Length > 1 ? parts[1] : "") + "$", RegexOptions.CultureInvariant);
    }

    /// <summary>PI4.1: a bound key's value sanitized to the id alphabet, the same for both apps ("St. Louis" →
    /// <c>w21_fav_st__louis</c>). Ids that already match, or match no format, are returned as they are.</summary>
    public string NormalizeBound(string id)
    {
        foreach (var f in BoundFormats)
        {
            var parts = f.Split("{0}");
            var (prefix, suffix) = (parts[0], parts.Length > 1 ? parts[1] : "");
            if (id.Length > prefix.Length + suffix.Length && id.StartsWith(prefix, StringComparison.Ordinal) && id.EndsWith(suffix, StringComparison.Ordinal))
                return prefix + Ids.SanitizeKey(id[prefix.Length..^suffix.Length]) + suffix;
        }
        return id;
    }

    /// <summary>PI4: bound items normalized (PI4.1), then each visible node of a slot template id renamed <c>id@k</c> in
    /// order of its top edge, hidden ones dropped (PI4.2).</summary>
    public IReadOnlyList<SourceNode> NameSlots(PlatformKind platform, IReadOnlyList<SourceNode> nodes)
    {
        if (BoundFormats.Count > 0)
            nodes = nodes.Select(n => n.Id is { } id && NormalizeBound(id) is var norm && norm != id ? n with { Id = norm } : n).ToList();
        if (Slots.Count == 0 || !nodes.Any(n => n.Id is not null && Slots.Contains(n.Id))) return nodes;
        var result = nodes.Where(n => n.Id is null || !Slots.Contains(n.Id)).ToList();
        foreach (var group in nodes.Where(n => n.Id is not null && Slots.Contains(n.Id)).GroupBy(n => n.Id!))
        {
            var k = 0;
            foreach (var n in group.Where(n => Geometry.Visible(platform, n.Attributes)).OrderBy(n => Geometry.Top(platform, n.Attributes)))
                result.Add(n with { Id = $"{group.Key}@{k++}" });
        }
        return result;
    }

    /// <summary>The ids the element oracles compare at a checkpoint: the manifest's elements plus every bound item and named
    /// slot present in either app (so a missing or extra item is reported).</summary>
    public IReadOnlyCollection<string> Comparable(Observation original, Observation port)
    {
        var ids = new HashSet<string>(Elements, StringComparer.Ordinal);
        foreach (var id in original.Elements.Keys.Concat(port.Elements.Keys).Concat(original.Ambiguous).Concat(port.Ambiguous))
            if (IsBoundItem(id) || IsSlot(id)) ids.Add(id);
        return ids;
    }

    public bool IsSlot(string id) => id.IndexOf('@') is > 0 and var at && Slots.Contains(id[..at]);

    /// <summary>The ids a platform source's records are built for: elements, bound items and named slots present.</summary>
    public IReadOnlyCollection<string> RecordIds(IReadOnlyList<SourceNode> namedNodes)
    {
        var ids = new HashSet<string>(Elements, StringComparer.Ordinal);
        foreach (var n in namedNodes)
            if (n.Id is { } id && (IsBoundItem(id) || IsSlot(id))) ids.Add(id);
        return ids;
    }
}

/// <summary>Element geometry from a page source, per platform (F8's visible, and the position along a list).</summary>
public static partial class Geometry
{
    [GeneratedRegex(@"^\[(-?\d+),(-?\d+)\]\[(-?\d+),(-?\d+)\]$")]
    private static partial Regex AndroidBounds();

    public static double Top(PlatformKind p, IReadOnlyDictionary<string, string> a)
    {
        if (p == PlatformKind.Android && AndroidBounds().Match(a.GetValueOrDefault("bounds") ?? "") is { Success: true } m)
            return double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        return double.TryParse(a.GetValueOrDefault("y"), CultureInfo.InvariantCulture, out var y) ? y : double.MaxValue;
    }

    public static bool Visible(PlatformKind p, IReadOnlyDictionary<string, string> a) => p switch
    {
        PlatformKind.Ios => a.GetValueOrDefault("visible") != "false",
        PlatformKind.Android => a.GetValueOrDefault("displayed") != "false",
        PlatformKind.Windows => !string.Equals(a.GetValueOrDefault("IsOffscreen"), "true", StringComparison.OrdinalIgnoreCase),
        _ => !(a.GetValueOrDefault("width") == "0" || a.GetValueOrDefault("height") == "0"),
    };
}
