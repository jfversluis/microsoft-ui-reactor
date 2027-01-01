using System.Text.Json;
using System.Text.Json.Serialization;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>A standing intentional difference (spec 909 PO10a, rev 3.4): a renderer-wide difference the owner approved
/// once, with a reference to the spec that makes it intentional, scoped to platforms, a theme and native roles. The only
/// kind is <see cref="StandingDifferences.TextColourOnly"/>: inside an in-scope element, the text colour may differ and
/// nothing else.</summary>
public sealed record StandingDifference(
    string Name,
    string Kind,
    IReadOnlyList<string> Platforms,
    string Theme,
    IReadOnlyList<string> NativeRoles,
    string Reference,
    string? ApprovedBy,
    DateOnly? ApprovedOn,
    string? Review,
    string Reason);

public static class StandingDifferences
{
    public const string TextColourOnly = "text-colour-only";

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Every entry must be approved (name and date), name a reference and an in-scope role, and be of a known kind;
    /// anything else makes the file invalid, so a run can't silently lose or widen the record.</summary>
    public static IReadOnlyList<StandingDifference> Parse(string json)
    {
        var list = JsonSerializer.Deserialize<List<StandingDifference>>(json, Json) ?? [];
        foreach (var e in list)
        {
            if (string.IsNullOrWhiteSpace(e.ApprovedBy) || e.ApprovedOn is null)
                throw new InvalidDataException($"standing difference '{e.Name}' has no approval (PO10)");
            if (e.Kind != TextColourOnly) throw new InvalidDataException($"standing difference '{e.Name}': unknown kind '{e.Kind}'");
            if (string.IsNullOrWhiteSpace(e.Reference)) throw new InvalidDataException($"standing difference '{e.Name}' has no reference");
            if (e.NativeRoles is not { Count: > 0 } || e.Platforms is not { Count: > 0 } || string.IsNullOrWhiteSpace(e.Theme))
                throw new InvalidDataException($"standing difference '{e.Name}' must name its platforms, theme and native roles");
        }
        return list;
    }

    /// <summary>The entries that apply to one checkpoint: the platform in scope and both captures taken in the entry's theme.</summary>
    public static IReadOnlyList<StandingDifference> Applicable(IReadOnlyList<StandingDifference> entries, string platform, string originalTheme, string portTheme) =>
        entries.Where(e => e.Platforms.Contains(platform, StringComparer.OrdinalIgnoreCase)
                           && string.Equals(e.Theme, originalTheme, StringComparison.OrdinalIgnoreCase)
                           && string.Equals(e.Theme, portTheme, StringComparison.OrdinalIgnoreCase)).ToList();
}

/// <summary>PO10a's text-colour-only comparison. An element is in scope when its id appears exactly once in both page
/// sources, with an in-scope native role on both sides and identical bounds (geometry is never excused). Inside it a
/// differing pixel is excused only when each side's pixel is explained as the element's shared background blended towards
/// that side's text colour, with the same coverage on both sides: a glyph drawn in another colour passes, a different
/// glyph, an added shape or a changed background does not.</summary>
public static class ColourOnly
{
    public sealed record Region(string Id, PixelRect Rect);

    /// <summary>How far apart the two sides' glyph coverage may be at one pixel (antialiasing, 0–1).</summary>
    public const double CoverageTolerance = 0.25;

    public static IReadOnlyList<Region> Regions(PlatformKind platform, IReadOnlyList<SourceNode> original, IReadOnlyList<SourceNode> port, IReadOnlyList<string> nativeRoles)
    {
        var roles = nativeRoles.ToHashSet(StringComparer.Ordinal);
        static Dictionary<string, SourceNode> Single(IReadOnlyList<SourceNode> nodes) =>
            nodes.Where(n => !string.IsNullOrEmpty(n.Id)).GroupBy(n => n.Id!, StringComparer.Ordinal)
                .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single(), StringComparer.Ordinal);
        var o = Single(original);
        var p = Single(port);
        var regions = new List<Region>();
        foreach (var (id, on) in o)
        {
            if (!p.TryGetValue(id, out var pn)) continue;
            if (!roles.Contains(on.NativeRole) || !roles.Contains(pn.NativeRole)) continue;
            if (Bounds(platform, on) is not { } ob || Bounds(platform, pn) is not { } pb || ob != pb || ob.W <= 0 || ob.H <= 0) continue;
            regions.Add(new(id, ob));
        }
        return regions.OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>A node's screen rectangle, where the source carries one (UiAutomator2's <c>bounds="[x1,y1][x2,y2]"</c>).</summary>
    public static PixelRect? Bounds(PlatformKind platform, SourceNode node)
    {
        if (platform != PlatformKind.Android || node.Attributes.GetValueOrDefault("bounds") is not { } b) return null;
        var n = b.Split(['[', ']', ','], StringSplitOptions.RemoveEmptyEntries);
        if (n.Length != 4 || !int.TryParse(n[0], out var x1) || !int.TryParse(n[1], out var y1) || !int.TryParse(n[2], out var x2) || !int.TryParse(n[3], out var y2)) return null;
        return new PixelRect(x1, y1, x2 - x1, y2 - y1);
    }

    /// <summary>The excused pixels (row-major, the images' size) and how many each region excused.</summary>
    public static (bool[] Excused, IReadOnlyDictionary<string, int> PerRegion) Excuse(RgbaImage a, RgbaImage b, IReadOnlyList<Region> regions, int tol)
    {
        var excused = new bool[a.Width * a.Height];
        var per = new Dictionary<string, int>(StringComparer.Ordinal);
        if (a.Width != b.Width || a.Height != b.Height) return (excused, per);
        foreach (var region in regions)
        {
            var r = Clip(region.Rect, a.Width, a.Height);
            if (r.W <= 0 || r.H <= 0) continue;
            var bgA = Mode(a, r);
            var bgB = Mode(b, r);
            if (Dist(bgA, bgB) > tol) continue; // the background is not in scope
            var differing = new List<int>();
            for (int y = r.Y; y < r.Y + r.H; y++)
                for (int x = r.X; x < r.X + r.W; x++)
                {
                    var i = y * a.Width + x;
                    if (Dist(Px(a, i), Px(b, i)) > tol) differing.Add(i);
                }
            if (differing.Count == 0) continue;
            var tcA = differing.Select(i => Px(a, i)).MaxBy(c => Dist(c, bgA));
            var tcB = differing.Select(i => Px(b, i)).MaxBy(c => Dist(c, bgB));
            int n = 0;
            foreach (var i in differing)
            {
                var (okA, alphaA) = Along(Px(a, i), bgA, tcA, tol);
                var (okB, alphaB) = Along(Px(b, i), bgB, tcB, tol);
                if (!okA || !okB) continue;
                if (alphaA is { } x && alphaB is { } y && Math.Abs(x - y) > CoverageTolerance) continue;
                excused[i] = true; n++;
            }
            per[region.Id] = n;
        }
        return (excused, per);
    }

    static PixelRect Clip(PixelRect r, int w, int h)
    {
        int x1 = Math.Max(0, r.X), y1 = Math.Max(0, r.Y), x2 = Math.Min(w, r.X + r.W), y2 = Math.Min(h, r.Y + r.H);
        return new PixelRect(x1, y1, x2 - x1, y2 - y1);
    }

    /// <summary>Whether a pixel lies on the line from the background to the text colour (within tol), and its coverage
    /// there; a text colour indistinguishable from the background has no coverage (null), and then only the background
    /// itself is explained.</summary>
    static (bool Ok, double? Alpha) Along((int R, int G, int B) p, (int R, int G, int B) bg, (int R, int G, int B) tc, int tol)
    {
        if (Dist(tc, bg) <= tol) return (Dist(p, bg) <= tol, null);
        double dr = tc.R - bg.R, dg = tc.G - bg.G, db = tc.B - bg.B;
        var alpha = Math.Clamp(((p.R - bg.R) * dr + (p.G - bg.G) * dg + (p.B - bg.B) * db) / (dr * dr + dg * dg + db * db), 0, 1);
        var e = (R: (int)Math.Round(bg.R + alpha * dr), G: (int)Math.Round(bg.G + alpha * dg), B: (int)Math.Round(bg.B + alpha * db));
        return (Dist(p, e) <= tol, alpha);
    }

    static (int R, int G, int B) Mode(RgbaImage img, PixelRect r)
    {
        var counts = new Dictionary<int, int>();
        for (int y = r.Y; y < r.Y + r.H; y++)
            for (int x = r.X; x < r.X + r.W; x++)
            {
                var (R, G, B) = Px(img, y * img.Width + x);
                var k = (R << 16) | (G << 8) | B;
                counts[k] = counts.GetValueOrDefault(k) + 1;
            }
        var best = counts.MaxBy(kv => kv.Value).Key;
        return ((best >> 16) & 0xFF, (best >> 8) & 0xFF, best & 0xFF);
    }

    static (int R, int G, int B) Px(RgbaImage img, int pixel)
    {
        var i = pixel * 4;
        var p = img.Pixels;
        int alpha = p[i + 3];
        if (alpha == 255) return (p[i], p[i + 1], p[i + 2]);
        return ((p[i] * alpha + PixelDiff.BgR * (255 - alpha)) / 255, (p[i + 1] * alpha + PixelDiff.BgG * (255 - alpha)) / 255, (p[i + 2] * alpha + PixelDiff.BgB * (255 - alpha)) / 255);
    }

    static int Dist((int R, int G, int B) a, (int R, int G, int B) b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
}
