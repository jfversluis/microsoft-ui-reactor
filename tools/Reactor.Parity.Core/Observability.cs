using System.Text.Json;
using System.Text.Json.Serialization;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>How an observed cell is read: from the page source (the platform's attribute, <see cref="SourceParser.SourceAttribute"/>),
/// through an element attribute read, or through W3C <i>Is Element Selected</i>.</summary>
public enum Route { Source, Read, W3cSelected }

/// <summary>One observed cell: the field is observed for the native role on the platform, by the route (and attribute).</summary>
public sealed record ObservedCell(PlatformKind Platform, string Role, Field Field, Route Route = Route.Source, string? Attribute = null, string? Evidence = null);

/// <summary>Which fields are observed, per platform and role (spec 909 §2.7, T1, Y2). Nothing is observed until V-2 has
/// shown the field flip on ParityFixture's XAML variant for that role; the matrix is data (<c>parity/observability.json</c>),
/// each cell citing its V-2 evidence.</summary>
public sealed class ObservabilityMatrix
{
    readonly Dictionary<(PlatformKind, string, Field), ObservedCell> _cells = [];

    public static ObservabilityMatrix Empty => new();

    public ObservabilityMatrix Observe(PlatformKind platform, string role, Field field, Route route = Route.Source, string? attribute = null)
    {
        _cells[(platform, role, field)] = new(platform, role, field, route, attribute);
        return this;
    }

    public ObservabilityMatrix Observe(ObservedCell cell)
    {
        _cells[(cell.Platform, cell.Role, cell.Field)] = cell;
        return this;
    }

    public bool IsObserved(PlatformKind platform, string role, Field field) => _cells.ContainsKey((platform, role, field));

    public ObservedCell? Cell(PlatformKind platform, string role, Field field) => _cells.GetValueOrDefault((platform, role, field));

    /// <summary>The supplementary reads a role needs on a platform (PO1: scoped to what the source lacks).</summary>
    public IEnumerable<ObservedCell> Reads(PlatformKind platform, string role) =>
        _cells.Values.Where(c => c.Platform == platform && c.Role == role && c.Route != Route.Source);

    public IReadOnlyCollection<ObservedCell> Cells => _cells.Values;

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static ObservabilityMatrix Load(string json)
    {
        var m = new ObservabilityMatrix();
        foreach (var c in JsonSerializer.Deserialize<List<ObservedCell>>(json, Json) ?? [])
        {
            if (c.Route == Route.Read && string.IsNullOrEmpty(c.Attribute)) throw new InvalidDataException($"{c.Platform}/{c.Role}/{c.Field}: a read route names its attribute");
            m.Observe(c);
        }
        return m;
    }

    public string Save() => JsonSerializer.Serialize(_cells.Values.OrderBy(c => c.Platform).ThenBy(c => c.Role, StringComparer.Ordinal).ThenBy(c => c.Field), Json);
}
