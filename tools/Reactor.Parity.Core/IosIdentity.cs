using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>iOS identifier authenticity, route (2) (spec 909 PI2, T3, V-4): WDA's JSON source (<c>mobile: source</c>,
/// <c>format: json</c>) carries each node's raw accessibility identifier separately from its <c>name</c>, which falls back
/// to the label. Route (1), an <c>identifier IN {…}</c> predicate, returned no elements at all on hosted iOS (5-1, run
/// 49168283934), so route (2) is the one the harness uses.</summary>
public static class IosIdentity
{
    /// <summary>The raw identifiers present in the JSON source, each with how many nodes carry it.</summary>
    public static IReadOnlyDictionary<string, int> AuthenticIds(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement.ValueKind == JsonValueKind.String ? JsonDocument.Parse(doc.RootElement.GetString()!).RootElement : doc.RootElement;
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var stack = new Stack<JsonElement>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            if (n.TryGetProperty("rawIdentifier", out var raw) && raw.ValueKind == JsonValueKind.String && raw.GetString() is { Length: > 0 } id)
                ids[id] = ids.GetValueOrDefault(id) + 1;
            if (n.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
                foreach (var c in children.EnumerateArray()) stack.Push(c);
        }
        return ids;
    }
}
