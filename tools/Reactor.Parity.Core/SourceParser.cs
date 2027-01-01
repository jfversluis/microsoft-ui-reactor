using System.Xml.Linq;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>A node of a driver's page source with its normalized id (PI2) and raw attributes.</summary>
public sealed record SourceNode(string? Id, string NativeRole, IReadOnlyDictionary<string, string> Attributes);

/// <summary>Turns a driver's page source into the manifest's element records (spec 909 PO1, PI1–PI3, §2.7). Only manifest
/// ids are kept; each field is read from the platform's source attribute for it and kept only where the observability
/// matrix says the platform observes it for the element's role.</summary>
public static class SourceParser
{
    public static IReadOnlyList<SourceNode> Parse(PlatformKind platform, string xml, string appPackage = "")
    {
        var doc = XDocument.Parse(xml);
        var nodes = new List<SourceNode>();
        foreach (var e in doc.Descendants())
        {
            var attrs = e.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.Ordinal);
            string? id = platform switch
            {
                PlatformKind.Ios => attrs.GetValueOrDefault("name"),
                PlatformKind.MacCatalyst => attrs.GetValueOrDefault("identifier"),
                PlatformKind.Android => Ids.NormalizeAndroid(attrs.GetValueOrDefault("resource-id"), appPackage),
                _ => attrs.GetValueOrDefault("AutomationId"),
            };
            var role = platform switch
            {
                PlatformKind.Ios => attrs.GetValueOrDefault("type") ?? e.Name.LocalName,
                PlatformKind.MacCatalyst => attrs.GetValueOrDefault("elementType") ?? e.Name.LocalName,
                PlatformKind.Android => attrs.GetValueOrDefault("class") ?? e.Name.LocalName,
                _ => attrs.GetValueOrDefault("LocalizedControlType") ?? e.Name.LocalName,
            };
            // S1 (rev 3.0): a node inside the platform's tab bar is a tab alias, never the current content page
            if (e.Ancestors().Any(a => IsTabContainer(platform, a))) attrs[InTabBar] = "1";
            if (platform == PlatformKind.Ios && !string.IsNullOrEmpty(id) && attrs.GetValueOrDefault("label") == id) attrs[LabelFallback] = "1";
            nodes.Add(new SourceNode(string.IsNullOrEmpty(id) ? null : id, role, attrs));
        }
        return nodes;
    }

    /// <summary>Set on a node inside the platform's tab bar (a synthetic attribute, never a driver's).</summary>
    public const string InTabBar = "@inTabBar";

    static bool IsTabContainer(PlatformKind platform, XElement e) => platform switch
    {
        PlatformKind.Ios or PlatformKind.MacCatalyst => e.Name.LocalName == "XCUIElementTypeTabBar",
        PlatformKind.Android => (e.Attribute("resource-id")?.Value ?? "") is var r
            && (r.EndsWith(":id/navigationlayout_bottomtabs", StringComparison.Ordinal) || r.EndsWith(":id/navigationlayout_toptabs", StringComparison.Ordinal)),
        _ => e.Attribute("ClassName")?.Value == "Microsoft.UI.Xaml.Controls.NavigationViewItem",
    };

    /// <summary>Set on an iOS node whose accessibility id is only its label (PI2's label fallback), not an identifier.</summary>
    public const string LabelFallback = "@labelFallback";

    /// <summary>The source attribute a field comes from on a platform (§2.7's src cells); null where the field needs a
    /// supplementary read or isn't observable from the source.</summary>
    public static string? SourceAttribute(PlatformKind platform, Field field, string nativeRole) => (platform, field) switch
    {
        (PlatformKind.Ios, Field.Text) => "label",
        (PlatformKind.Ios, Field.Value) => "value",
        (PlatformKind.Ios, Field.Enabled) => "enabled",
        (PlatformKind.Ios, Field.Checked) => "value",
        (PlatformKind.Ios, Field.Visible) => "visible",
        (PlatformKind.Ios, Field.Range) => "value",
        (PlatformKind.Ios, Field.Role) => "type",
        (PlatformKind.Ios, Field.A11yLabel) => "label",
        (PlatformKind.Ios, Field.Heading) => "traits",
        (PlatformKind.Android, Field.Text) => "text",
        (PlatformKind.Android, Field.Value) => "text",
        (PlatformKind.Android, Field.Enabled) => "enabled",
        (PlatformKind.Android, Field.Checked) => "checked",
        (PlatformKind.Android, Field.Selected) => "selected",
        (PlatformKind.Android, Field.Visible) => "displayed",
        (PlatformKind.Android, Field.Range) => "text",
        (PlatformKind.Android, Field.Role) => "class",
        (PlatformKind.Android, Field.A11yLabel) => "content-desc",
        (PlatformKind.Android, Field.A11yHint) => "hint",
        (PlatformKind.Android, Field.Heading) => "heading",
        (PlatformKind.MacCatalyst, Field.Text) => "label",
        (PlatformKind.MacCatalyst, Field.Value) => "value",
        (PlatformKind.MacCatalyst, Field.Enabled) => "enabled",
        (PlatformKind.MacCatalyst, Field.Checked) => "value",
        (PlatformKind.MacCatalyst, Field.Selected) => "selected",
        (PlatformKind.MacCatalyst, Field.Range) => "value",
        (PlatformKind.MacCatalyst, Field.Role) => "elementType",
        (PlatformKind.MacCatalyst, Field.A11yLabel) => "label",
        (PlatformKind.Windows, Field.Text) => "Name",
        (PlatformKind.Windows, Field.Value) => "Value",
        (PlatformKind.Windows, Field.Enabled) => "IsEnabled",
        (PlatformKind.Windows, Field.Visible) => "IsOffscreen",
        (PlatformKind.Windows, Field.Role) => "LocalizedControlType",
        (PlatformKind.Windows, Field.A11yLabel) => "Name",
        (PlatformKind.Windows, Field.A11yHint) => "HelpText",
        _ => null,
    };

    /// <summary>PI3a (rev 2.5): on Windows, MAUI's Stepper has no element with its id, only buttons <c>&lt;id&gt;Minus</c> and
    /// <c>&lt;id&gt;Plus</c>. A manifest id with no node of its own but both derived buttons becomes one logical node of role
    /// <c>stepper</c>: present, and enabled when both buttons are.</summary>
    public static IReadOnlyList<SourceNode> WithDerivedIds(PlatformKind platform, IReadOnlyList<SourceNode> nodes, IReadOnlySet<string> manifest)
    {
        if (platform != PlatformKind.Windows) return nodes;
        var byId = nodes.Where(n => n.Id is not null).ToLookup(n => n.Id!, StringComparer.Ordinal);
        var added = new List<SourceNode>();
        foreach (var id in manifest)
        {
            if (byId.Contains(id) || !byId.Contains(id + "Minus") || !byId.Contains(id + "Plus")) continue;
            var minus = byId[id + "Minus"].First();
            var plus = byId[id + "Plus"].First();
            var enabled = minus.Attributes.GetValueOrDefault("IsEnabled") == "True" && plus.Attributes.GetValueOrDefault("IsEnabled") == "True";
            added.Add(new SourceNode(id, "stepper", new Dictionary<string, string> { ["IsEnabled"] = enabled ? "True" : "False", ["derivedFrom"] = $"{id}Minus,{id}Plus" }));
        }
        return added.Count == 0 ? nodes : [.. nodes, .. added];
    }

    /// <summary>Builds the observation's element records for a page's manifest ids. Duplicated ids are ambiguous (PI3).
    /// <paramref name="authentic"/> is iOS's set of genuine identifiers (PI2, T3): when given, a node whose name is a
    /// manifest id but isn't authentic is a label fallback and doesn't count as the element.</summary>
    public static (Dictionary<string, ElementRecord> Elements, HashSet<string> Ambiguous, List<string> Impostors) Records(
        PlatformKind platform, IReadOnlyList<SourceNode> nodes, IReadOnlyCollection<string> manifestIds, ObservabilityMatrix matrix,
        IReadOnlySet<string>? authentic = null, IReadOnlyDictionary<string, IReadOnlyDictionary<Field, string?>>? supplementary = null)
    {
        var elements = new Dictionary<string, ElementRecord>(StringComparer.Ordinal);
        var ambiguous = new HashSet<string>(StringComparer.Ordinal);
        var impostors = new List<string>();
        var manifest = manifestIds.ToHashSet(StringComparer.Ordinal);
        nodes = WithDerivedIds(platform, nodes, manifest);
        foreach (var group in nodes.Where(n => n.Id is not null && manifest.Contains(n.Id)).GroupBy(n => n.Id!))
        {
            var candidates = group.ToList();
            // a viewport slot (PI4.2) is named id@k after parsing: its authenticity is its base id's
            var at = group.Key.IndexOf('@');
            if (platform == PlatformKind.Ios && authentic is not null && !authentic.Contains(group.Key) && !(at > 0 && authentic.Contains(group.Key[..at])))
            {
                impostors.Add(group.Key);
                continue;
            }
            if (platform == PlatformKind.Ios && authentic is null && candidates.Any(c => c.Attributes.GetValueOrDefault("label") == group.Key))
            {
                ambiguous.Add(group.Key); // the conservative rule (PI2): a name equal to its own label can't be proven genuine
                continue;
            }
            if (platform == PlatformKind.Ios && authentic is not null && candidates.Count > 1)
            {
                // The id is genuine somewhere, and the XML source can't say which node: a label fallback names itself
                // after its own label, the genuine element's label is its text (5-1: fx_genuine next to a label
                // "fx_genuine" was ambiguous on every iOS run). Drop the fallbacks; more than one left stays ambiguous.
                var fallbacks = candidates.Where(c => c.Attributes.GetValueOrDefault("label") == group.Key).ToList();
                if (fallbacks.Count > 0 && candidates.Count - fallbacks.Count >= 1)
                {
                    impostors.Add(group.Key);
                    candidates = candidates.Except(fallbacks).ToList();
                }
            }
            if (candidates.Count > 1) { ambiguous.Add(group.Key); continue; }
            var node = candidates[0];
            // PO5: the role is the node's native role itself (F2) on every platform — the element's type is in every
            // driver's source, so it needs no V-2 flip; aliases (T2) are the platform's own and listed per platform.
            var values = new Dictionary<Field, FieldValue> { [Field.Role] = FieldValue.Of(node.NativeRole) };
            foreach (var field in Enum.GetValues<Field>())
            {
                if (field == Field.Role) continue;
                if (matrix.Cell(platform, node.NativeRole, field) is not { } cell) continue;
                if (cell.Route != Route.Source)
                {
                    // PO3: a read V-2 proved for this role that didn't come back is a harness error, never a quiet gap.
                    values[field] = supplementary?.GetValueOrDefault(group.Key)?.TryGetValue(field, out var read) == true
                        ? FieldValue.Of(read) : FieldValue.Of("!read-missing");
                    continue;
                }
                var attr = cell.Attribute ?? SourceAttribute(platform, field, node.NativeRole);
                if (attr is null) continue;
                values[field] = FieldValue.Of(node.Attributes.TryGetValue(attr, out var v) ? v : null);
            }
            elements[group.Key] = new ElementRecord(group.Key, values);
        }
        return (elements, ambiguous, impostors);
    }
}
