using StbImageSharp;
using StbImageWriteSharp;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>An RGBA8 image (spec 909 PX6: compared in RGBA).</summary>
public sealed class RgbaImage
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }

    public RgbaImage(int width, int height, byte[]? pixels = null)
    {
        Width = width; Height = height;
        Pixels = pixels ?? new byte[width * height * 4];
        if (Pixels.Length != width * height * 4) throw new ArgumentException("Pixel buffer size mismatch.");
    }

    public static RgbaImage Load(string path)
    {
        using var s = File.OpenRead(path);
        var img = ImageResult.FromStream(s, StbImageSharp.ColorComponents.RedGreenBlueAlpha);
        return new RgbaImage(img.Width, img.Height, img.Data);
    }

    public static RgbaImage FromPng(byte[] png)
    {
        var img = ImageResult.FromMemory(png, StbImageSharp.ColorComponents.RedGreenBlueAlpha);
        return new RgbaImage(img.Width, img.Height, img.Data);
    }

    public void SavePng(string path)
    {
        using var s = File.Create(path);
        new ImageWriter().WritePng(Pixels, Width, Height, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, s);
    }

    public void Set(int x, int y, byte r, byte g, byte b, byte a = 255)
    {
        var i = (y * Width + x) * 4;
        Pixels[i] = r; Pixels[i + 1] = g; Pixels[i + 2] = b; Pixels[i + 3] = a;
    }

    public RgbaImage Crop(PixelRect r)
    {
        var o = new RgbaImage(r.W, r.H);
        for (int y = 0; y < r.H; y++)
            Buffer.BlockCopy(Pixels, ((r.Y + y) * Width + r.X) * 4, o.Pixels, y * r.W * 4, r.W * 4);
        return o;
    }

    public static RgbaImage Solid(int w, int h, byte r, byte g, byte b, byte a = 255)
    {
        var img = new RgbaImage(w, h);
        for (int i = 0; i < img.Pixels.Length; i += 4) { img.Pixels[i] = r; img.Pixels[i + 1] = g; img.Pixels[i + 2] = b; img.Pixels[i + 3] = a; }
        return img;
    }

    public RgbaImage Clone() => new(Width, Height, (byte[])Pixels.Clone());
}

public readonly record struct PixelRect(int X, int Y, int W, int H)
{
    public bool Contains(int x, int y) => x >= X && y >= Y && x < X + W && y < Y + H;
}

/// <summary>PX6's three numbers, plus the per-pixel delta.</summary>
public sealed record DiffResult(bool SizeMismatch, int DiffPixels, int ComparedPixels, int MaxCluster, double MeanDelta, int MaxDelta)
{
    public double Pct => ComparedPixels == 0 ? 0 : 100.0 * DiffPixels / ComparedPixels;
}

/// <summary>Per capture profile (PX7). MaxPct in percent of the unmasked area; MaxMean in channel units (0–255).</summary>
public sealed record Thresholds(int Tol, double MaxPct, int MaxBlob, double MaxMean)
{
    public const int TolCap = 16;
}

public sealed record PixelVerdict(bool Passed, bool PctExceeded, bool BlobExceeded, bool MeanExceeded, bool SizeMismatch);

public static class PixelDiff
{
    /// <summary>PX6's fixed opaque background for alpha (m4).</summary>
    public const byte BgR = 0xFF, BgG = 0x00, BgB = 0xFF;

    public static DiffResult Diff(RgbaImage a, RgbaImage b, int tol, IReadOnlyList<PixelRect>? masks = null) =>
        Diff(a, b, tol, masks, out _);

    public static DiffResult Diff(RgbaImage a, RgbaImage b, int tol, IReadOnlyList<PixelRect>? masks, out bool[] differing) =>
        Diff(a, b, tol, masks, null, out differing);

    /// <summary>With <paramref name="excused"/> (PO10a, rev 3.4): pixels a standing difference explains are compared but
    /// never counted as differing.</summary>
    public static DiffResult Diff(RgbaImage a, RgbaImage b, int tol, IReadOnlyList<PixelRect>? masks, bool[]? excused, out bool[] differing)
    {
        if (a.Width != b.Width || a.Height != b.Height)
        {
            differing = [];
            return new DiffResult(true, 0, 0, 0, 0, 0);
        }
        int w = a.Width, h = a.Height, n = 0, compared = 0, maxDelta = 0;
        double sum = 0;
        differing = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (masks is not null && masks.Any(m => m.Contains(x, y))) continue;
                compared++;
                var i = (y * w + x) * 4;
                var (ar, ag, ab) = Composite(a.Pixels, i);
                var (br, bg, bb) = Composite(b.Pixels, i);
                int dr = Math.Abs(ar - br), dg = Math.Abs(ag - bg), db = Math.Abs(ab - bb);
                var d = Math.Max(dr, Math.Max(dg, db));
                sum += (dr + dg + db) / 3.0;
                if (d > maxDelta) maxDelta = d;
                if (d > tol && (excused is null || !excused[y * w + x])) { differing[y * w + x] = true; n++; }
            }
        return new DiffResult(false, n, compared, LargestCluster(differing, w, h), compared == 0 ? 0 : sum / compared, maxDelta);
    }

    /// <summary>Composites a pixel over the fixed background, so an alpha-only difference shows (m4).</summary>
    static (int R, int G, int B) Composite(byte[] p, int i)
    {
        int alpha = p[i + 3];
        if (alpha == 255) return (p[i], p[i + 1], p[i + 2]);
        return ((p[i] * alpha + BgR * (255 - alpha)) / 255, (p[i + 1] * alpha + BgG * (255 - alpha)) / 255, (p[i + 2] * alpha + BgB * (255 - alpha)) / 255);
    }

    /// <summary>The largest 8-connected cluster of differing pixels (PX6 (b)).</summary>
    public static int LargestCluster(bool[] on, int w, int h)
    {
        var seen = new bool[on.Length];
        var stack = new Stack<int>();
        int best = 0;
        for (int start = 0; start < on.Length; start++)
        {
            if (!on[start] || seen[start]) continue;
            int size = 0;
            seen[start] = true; stack.Push(start);
            while (stack.Count > 0)
            {
                var c = stack.Pop(); size++;
                int cx = c % w, cy = c / w;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = cx + dx, ny = cy + dy;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        var ni = ny * w + nx;
                        if (on[ni] && !seen[ni]) { seen[ni] = true; stack.Push(ni); }
                    }
            }
            if (size > best) best = size;
        }
        return best;
    }

    /// <summary>PX6: all three of (a) percentage, (b) cluster and (c) mean delta must hold; a size mismatch fails.</summary>
    public static PixelVerdict Judge(DiffResult r, Thresholds t)
    {
        if (r.SizeMismatch) return new(false, false, false, false, true);
        bool pct = r.Pct > t.MaxPct, blob = r.MaxCluster > t.MaxBlob, mean = r.MeanDelta > t.MaxMean;
        return new(!(pct || blob || mean), pct, blob, mean, false);
    }
}
