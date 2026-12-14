using System.Text.Json;
using System.Text.Json.Serialization;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>A manifest id the port can't declare yet because of a tracked renderer gap (spec 909 PI3a, rev 2.5).</summary>
public sealed record KnownMissingId(string Id, IReadOnlyList<string> Platforms, string Reason, string Pending);

/// <summary>Known missing ids: their *missing id* differences are reported, not counted as failures; an entry whose id the
/// port now declares is *stale* and fails, so the set can't outlive its gap.</summary>
public static class KnownMissing
{
    public sealed record Result(IReadOnlyList<Difference> Remaining, IReadOnlyList<KnownMissingId> Used, IReadOnlyList<KnownMissingId> Stale);

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static IReadOnlyList<KnownMissingId> Load(string json) => JsonSerializer.Deserialize<List<KnownMissingId>>(json, Json) ?? [];

    static bool Applies(KnownMissingId k, string platform) => k.Platforms.Any(p => string.Equals(p, platform, StringComparison.OrdinalIgnoreCase));

    /// <param name="portDeclares">the ids present in the port's observation at this checkpoint.</param>
    public static Result Apply(IReadOnlyList<Difference> diffs, string platform, IReadOnlyList<KnownMissingId> known, IReadOnlyCollection<string> portDeclares)
    {
        var applicable = known.Where(k => Applies(k, platform)).ToList();
        var used = new List<KnownMissingId>();
        var remaining = new List<Difference>();
        foreach (var d in diffs)
        {
            var k = d.Kind == "missing-id" ? applicable.FirstOrDefault(k => k.Id == d.Subject) : null;
            if (k is null) { remaining.Add(d); continue; }
            if (!used.Contains(k)) used.Add(k);
        }
        var stale = applicable.Where(k => portDeclares.Contains(k.Id)).ToList();
        return new(remaining, used, stale);
    }
}
