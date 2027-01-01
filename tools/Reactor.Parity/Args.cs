namespace Microsoft.UI.Reactor.Parity;

/// <summary>`--name value` pairs after the mode.</summary>
public sealed class Args
{
    readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    public Args(IEnumerable<string> args)
    {
        var list = args.ToList();
        for (int i = 0; i < list.Count; i++)
        {
            if (!list[i].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"Unexpected argument '{list[i]}'.");
            var name = list[i][2..];
            _values[name] = i + 1 < list.Count && !list[i + 1].StartsWith("--", StringComparison.Ordinal) ? list[++i] : "true";
        }
    }

    public string Get(string name, string? fallback = null) =>
        _values.TryGetValue(name, out var v) ? v : fallback ?? throw new ArgumentException($"Missing --{name}.");

    public string? Optional(string name) => _values.TryGetValue(name, out var v) ? v : null;

    public IReadOnlyDictionary<string, string> All => _values;
}
