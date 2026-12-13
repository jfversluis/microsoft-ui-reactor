namespace Microsoft.UI.Reactor.Parity;

/// <summary>Which fields are observed, per platform and role (spec 909 §2.7, T1, Y2). Nothing is observed until V-2 has
/// shown the field flip on ParityFixture's XAML variant for that role; the matrix is data, loaded from V-2's verdicts.</summary>
public sealed class ObservabilityMatrix
{
    readonly HashSet<(PlatformKind, string, Field)> _observed = [];

    public static readonly ObservabilityMatrix Empty = new();

    public ObservabilityMatrix Observe(PlatformKind platform, string role, Field field)
    {
        _observed.Add((platform, role, field));
        return this;
    }

    public bool IsObserved(PlatformKind platform, string role, Field field) => _observed.Contains((platform, role, field));
}
