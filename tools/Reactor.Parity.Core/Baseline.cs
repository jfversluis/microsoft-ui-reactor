using System.Xml.Linq;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>One exact edit of a baseline source fix (PA2c): in <c>File</c>, <c>Before</c> (occurring exactly once) becomes
/// <c>After</c>.</summary>
public sealed record BaselineEdit(string File, string Before, string After);

/// <summary>A named baseline change (spec 909 rev 3.12, A909-4, PA2c), from <c>app.json</c>'s <c>baseline</c>: a package
/// version (<c>kind: package</c>: <c>package</c>, <c>from</c>, <c>to</c>) or a source fix for a PC13 class-3 defect in
/// linked non-UI code (<c>kind: source</c>: its exact <c>edits</c>, the defect's <c>evidence</c>, a failing
/// <c>fixture</c>, the owner's <c>approvedBy</c>, the <c>upstream</c> fix and its <c>expires</c> condition).</summary>
public sealed record BaselineChange(string Id, string Kind, string Reason, string Issue,
    string? Package = null, string? From = null, string? To = null, IReadOnlyList<BaselineEdit>? Edits = null,
    string? Evidence = null, string? Fixture = null, string? ApprovedBy = null, string? Upstream = null, string? Expires = null);

/// <summary>PA2c's check: every file the baseline patch changes is accounted for by exactly the listed changes, and
/// nothing else changed.</summary>
public static class Baseline
{
    /// <param name="changed">Every file the baseline patch changed (relative path → original and patched text; null when
    /// the patch added or deleted it).</param>
    public static IReadOnlyList<string> Check(IReadOnlyList<BaselineChange> changes, IReadOnlyDictionary<string, (string? Original, string? Patched)> changed)
    {
        var problems = new List<string>();
        var expected = new Dictionary<string, string>(StringComparer.Ordinal); // file → the text the listed changes give
        foreach (var c in changes)
        {
            if (string.IsNullOrWhiteSpace(c.Id) || string.IsNullOrWhiteSpace(c.Reason) || string.IsNullOrWhiteSpace(c.Issue))
                problems.Add($"baseline change '{c.Id}': a change is named — an id, a reason and the upstream issue (PA2c)");
            switch (c.Kind)
            {
                case "package":
                {
                    if (c.Package is null || c.From is null || c.To is null) { problems.Add($"{c.Id}: a package change names the package, from and to (PA2c)"); break; }
                    // the one project file whose PackageReference to the package changes its Version from → to
                    var file = changed.Where(kv => kv.Value.Original is { } o && kv.Key.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
                        && PackageVersion(o, c.Package) == c.From).Select(kv => kv.Key).FirstOrDefault();
                    if (file is null) { problems.Add($"{c.Id}: no changed project file references {c.Package} {c.From} (PA2c)"); break; }
                    var original = expected.GetValueOrDefault(file) ?? changed[file].Original!;
                    var attribute = $"Include=\"{c.Package}\" Version=\"{c.From}\"";
                    if (original.Split(attribute).Length != 2) { problems.Add($"{c.Id}: {file} must reference {c.Package} {c.From} exactly once, as Include=\"…\" Version=\"…\" (PA2c)"); break; }
                    expected[file] = original.Replace(attribute, $"Include=\"{c.Package}\" Version=\"{c.To}\"");
                    break;
                }
                case "source":
                {
                    foreach (var (field, value) in new[] { ("evidence", c.Evidence), ("fixture", c.Fixture), ("approvedBy", c.ApprovedBy), ("upstream", c.Upstream), ("expires", c.Expires) })
                        if (string.IsNullOrWhiteSpace(value)) problems.Add($"{c.Id}: a source fix needs its {field} (PA2c, PC13 class 3)");
                    if (c.Edits is not { Count: > 0 }) { problems.Add($"{c.Id}: a source fix lists its exact edits (PA2c)"); break; }
                    foreach (var e in c.Edits)
                    {
                        if (!e.File.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || e.File.Contains("/Views/", StringComparison.Ordinal) || e.File.Contains("/Pages/", StringComparison.Ordinal))
                        { problems.Add($"{c.Id}: {e.File}: a baseline change never touches UI code (PA2c)"); continue; }
                        if (!changed.TryGetValue(e.File, out var f) || f.Original is null) { problems.Add($"{c.Id}: {e.File} isn't changed by the baseline patch (PA2c)"); continue; }
                        var text = expected.GetValueOrDefault(e.File) ?? f.Original;
                        if (text.Split(e.Before).Length != 2) { problems.Add($"{c.Id}: {e.File}: the edit's 'before' must occur exactly once (PA2c)"); continue; }
                        expected[e.File] = text.Replace(e.Before, e.After);
                    }
                    break;
                }
                default:
                    problems.Add($"{c.Id}: kind '{c.Kind}' — a baseline change is a package version or a source fix (PA2c)");
                    break;
            }
        }
        foreach (var (file, (original, patched)) in changed.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            if (original is null || patched is null) { problems.Add($"{file}: {(original is null ? "added" : "deleted")} by the baseline patch (PA2c allows neither)"); continue; }
            if (!expected.TryGetValue(file, out var want)) { problems.Add($"{file}: changed by the baseline patch but by no listed change (PA2c)"); continue; }
            if (Norm(patched) != Norm(want)) problems.Add($"{file}: the baseline patch changes more than its listed change(s) (PA2c)");
        }
        foreach (var file in expected.Keys.Where(f => !changed.ContainsKey(f))) problems.Add($"{file}: a listed change the baseline patch doesn't make (PA2c)");
        return problems;
    }

    static string Norm(string s) => s.Replace("\r\n", "\n");

    /// <summary>The Version a project's PackageReference to the package names, or null.</summary>
    public static string? PackageVersion(string project, string package)
    {
        try
        {
            return XDocument.Parse(project).Descendants().Where(e => e.Name.LocalName == "PackageReference" && (string?)e.Attribute("Include") == package)
                .Select(e => (string?)e.Attribute("Version")).FirstOrDefault();
        }
        catch (System.Xml.XmlException) { return null; }
    }
}

/// <summary>The rev 3.12 patch fields of an app's <c>app.json</c>: <c>seedSites</c> (PA2b) and <c>baseline</c> (PA2c).</summary>
public sealed record AppJson(IReadOnlyList<SeedSite> SeedSites, IReadOnlyList<BaselineChange> Baseline)
{
    static readonly System.Text.Json.JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    sealed record Raw(List<SeedSite>? SeedSites, List<BaselineChange>? Baseline);

    public static AppJson Load(string json)
    {
        var r = System.Text.Json.JsonSerializer.Deserialize<Raw>(json, Json);
        return new(r?.SeedSites ?? [], r?.Baseline ?? []);
    }
}
