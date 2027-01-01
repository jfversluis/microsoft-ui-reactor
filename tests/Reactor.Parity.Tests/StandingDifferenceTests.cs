namespace Microsoft.UI.Reactor.Parity.Tests;

// Spec 909 PO10a (rev 3.4): the standing text-colour-only record for Android's dark theme (spec 905 §2.9). Each case is a
// mutant of the record's scope: it must excuse a label's or button's text colour and nothing else.
public class StandingDifferenceTests
{
    const int W = 120, H = 100;
    static readonly PixelRect LabelRect = new(10, 10, 60, 20);
    static readonly PixelRect ButtonRect = new(10, 50, 60, 30);
    static readonly PixelRect EntryRect = new(80, 10, 30, 20);
    static readonly string[] Roles = ["android.widget.TextView", "android.widget.Button"];

    static string B(PixelRect r) => $"[{r.X},{r.Y}][{r.X + r.W},{r.Y + r.H}]";

    static string Source(PixelRect? label = null, string labelClass = "android.widget.TextView") => $"""
        <hierarchy>
          <android.widget.FrameLayout class="android.widget.FrameLayout" bounds="[0,0][{W},{H}]">
            <android.widget.TextView class="{labelClass}" resource-id="app:id/fx_label" bounds="{B(label ?? LabelRect)}" />
            <android.widget.Button class="android.widget.Button" resource-id="app:id/fx_flip" bounds="{B(ButtonRect)}" />
            <android.widget.EditText class="android.widget.EditText" resource-id="app:id/fx_entry" bounds="{B(EntryRect)}" />
          </android.widget.FrameLayout>
        </hierarchy>
        """;

    static IReadOnlyList<SourceNode> Nodes(string xml) => SourceParser.Parse(PlatformKind.Android, xml, "app");

    // A white page; a purple button; three "glyph" bars in each element, with a half-covered (antialiased) column.
    static RgbaImage Screen((byte R, byte G, byte B) label, (byte R, byte G, byte B) button, (byte R, byte G, byte B) entry, int shift = 0)
    {
        var img = RgbaImage.Solid(W, H, 255, 255, 255);
        Fill(img, ButtonRect, (0x51, 0x2B, 0xD4));
        Glyphs(img, LabelRect, (255, 255, 255), label, shift);
        Glyphs(img, ButtonRect, (0x51, 0x2B, 0xD4), button, 0);
        Glyphs(img, EntryRect, (255, 255, 255), entry, 0);
        return img;
    }

    static void Fill(RgbaImage img, PixelRect r, (byte R, byte G, byte B) c)
    {
        for (int y = r.Y; y < r.Y + r.H; y++) for (int x = r.X; x < r.X + r.W; x++) img.Set(x, y, c.R, c.G, c.B);
    }

    static void Glyphs(RgbaImage img, PixelRect r, (byte R, byte G, byte B) bg, (byte R, byte G, byte B) fg, int shift)
    {
        for (int bar = 0; bar < 3; bar++)
        {
            int x0 = r.X + 3 + shift + bar * 8;
            for (int y = r.Y + 4; y < r.Y + r.H - 4; y++)
            {
                for (int x = x0; x < x0 + 3; x++) img.Set(x, y, fg.R, fg.G, fg.B);
                img.Set(x0 + 3, y, (byte)((bg.R + fg.R) / 2), (byte)((bg.G + fg.G) / 2), (byte)((bg.B + fg.B) / 2));
            }
        }
    }

    static readonly (byte, byte, byte) Black = (0, 0, 0), White = (255, 255, 255), Blue = (0x20, 0x40, 0xC0), Red = (255, 0, 0);

    static DiffResult Compare(RgbaImage original, RgbaImage port, string? portSource = null, string[]? roles = null)
    {
        var regions = ColourOnly.Regions(PlatformKind.Android, Nodes(Source()), Nodes(portSource ?? Source()), roles ?? Roles);
        var (excused, _) = ColourOnly.Excuse(original, port, regions, tol: 2);
        return PixelDiff.Diff(original, port, 2, null, excused, out _);
    }

    [Fact] // MAUI keeps black label text and white button text; Reactor's label turns white (on white) and its button text black
    public void LabelAndButtonTextColourIsExcused()
    {
        var original = Screen(Black, White, Black);
        var port = Screen(White, Black, Black);
        Assert.True(PixelDiff.Diff(original, port, 2).DiffPixels > 0); // the control: without the record they differ
        Assert.Equal(0, Compare(original, port).DiffPixels);
        Assert.Equal(0, Compare(original, Screen(Blue, Black, Black)).DiffPixels);
    }

    [Fact]
    public void OutOfScopeRoleIsNotExcused()
    {
        // the direct Entry's stale text colour (maui/fix-android-theme): an EditText, never in scope
        var d = Compare(Screen(Black, White, Black), Screen(Black, White, White));
        Assert.True(d.DiffPixels > 0);
        // and a label whose role isn't in the record's list on one side
        var relabelled = Compare(Screen(Black, White, Black), Screen(White, White, Black), Source(labelClass: "android.widget.EditText"));
        Assert.True(relabelled.DiffPixels > 0);
    }

    [Fact]
    public void DifferentGlyphsAreNotExcused()
    {
        Assert.True(Compare(Screen(Black, White, Black), Screen(Blue, White, Black, shift: 2)).DiffPixels > 0);
        Assert.True(Compare(Screen(Black, White, Black), Screen(Black, White, Black, shift: 2)).DiffPixels > 0);
    }

    [Fact]
    public void AddedShapeInAnInvisibleLabelIsNotExcused()
    {
        var port = Screen(White, White, Black);
        port.Set(LabelRect.X + 50, LabelRect.Y + 10, 255, 0, 0);
        var d = Compare(Screen(Black, White, Black), port);
        Assert.True(d.DiffPixels > 0);
        Assert.True(Compare(Screen(Black, White, Black), Screen(Red, White, Black, shift: 2)).DiffPixels > 0);
    }

    [Fact]
    public void ChangedBackgroundOrGeometryIsNotExcused()
    {
        var port = Screen(Black, White, Black);
        Fill(port, LabelRect, (0xC0, 0xC0, 0xC0));
        Glyphs(port, LabelRect, (0xC0, 0xC0, 0xC0), White, 0);
        Assert.True(Compare(Screen(Black, White, Black), port).DiffPixels > 0);

        var moved = Compare(Screen(Black, White, Black), Screen(White, White, Black), Source(label: LabelRect with { W = LabelRect.W + 1 }));
        Assert.True(moved.DiffPixels > 0);
    }

    [Fact]
    public void ScopedToPlatformAndThemeOnBothSides()
    {
        var e = new StandingDifference("r", StandingDifferences.TextColourOnly, ["Android"], "dark", Roles, "spec 905 §2.9", "owner", new DateOnly(2027, 1, 2), null, "");
        Assert.Single(StandingDifferences.Applicable([e], "Android", "dark", "dark"));
        Assert.Empty(StandingDifferences.Applicable([e], "Android", "light", "light"));
        Assert.Empty(StandingDifferences.Applicable([e], "Android", "dark", "light"));
        Assert.Empty(StandingDifferences.Applicable([e], "Ios", "dark", "dark"));
    }

    [Fact]
    public void UnapprovedOrUnknownEntriesAreRejected()
    {
        const string ok = """[{"name":"r","kind":"text-colour-only","platforms":["Android"],"theme":"dark","nativeRoles":["android.widget.TextView"],"reference":"spec 905 §2.9","approvedBy":"owner","approvedOn":"2027-01-02","reason":""}]""";
        Assert.Single(StandingDifferences.Parse(ok));
        Assert.Throws<InvalidDataException>(() => StandingDifferences.Parse(ok.Replace("\"approvedBy\":\"owner\",", "")));
        Assert.Throws<InvalidDataException>(() => StandingDifferences.Parse(ok.Replace("text-colour-only", "anything")));
        Assert.Throws<InvalidDataException>(() => StandingDifferences.Parse(ok.Replace("\"android.widget.TextView\"", "")));
    }

    [Fact] // the shipped record, through the real loader: exactly Android, dark, labels and buttons
    public void ShippedRecordIsNarrow()
    {
        var dir = new global::System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !global::System.IO.File.Exists(global::System.IO.Path.Combine(dir.FullName, "parity", "differences.json"))) dir = dir.Parent;
        var all = StandingDifferences.Parse(global::System.IO.File.ReadAllText(global::System.IO.Path.Combine(dir!.FullName, "parity", "differences.json")));
        var e = Assert.Single(all);
        Assert.Equal(["Android"], e.Platforms);
        Assert.Equal("dark", e.Theme);
        Assert.Equal(Roles, e.NativeRoles);
        Assert.Contains("905 §2.9", e.Reference);
    }
}
