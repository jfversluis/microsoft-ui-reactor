namespace Microsoft.UI.Reactor.Parity;

/// <summary>Declares an app's theme sentinels (rev 3.7): AutomationIds whose rendered region must follow the theme —
/// ParityFixture's page surface behind <c>fx_status</c>. Put on the flows assembly, the app's flow configuration.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ThemeSentinelsAttribute(params string[] ids) : Attribute
{
    public IReadOnlyList<string> Ids { get; } = ids;
}

/// <summary>A sentinel's region as read (rev 3.8, 3.9): its median luminance, the fraction of its pixels within
/// <see cref="ThemeSentinels.UniformDelta"/> of that median (an ink-free surface is ~1), and — recorded with every
/// reading — the element's on-screen bounds and the sample's size in pixels.</summary>
public sealed record SentinelSample(double Median, double Uniform)
{
    public Rect? Bounds { get; init; }
    public int SampleWidth { get; init; }
    public int SampleHeight { get; init; }
    public double? Scale { get; init; }
}

/// <summary>A rectangle in the driver's coordinates (points on Apple, pixels elsewhere).</summary>
public readonly record struct Rect(double X, double Y, double W, double H)
{
    public bool Inside(Rect outer) => X >= outer.X - 0.5 && Y >= outer.Y - 0.5 && X + W <= outer.X + outer.W + 0.5 && Y + H <= outer.Y + outer.H + 0.5;
    public bool Overlaps(Rect o) => Math.Min(X + W, o.X + o.W) - Math.Max(X, o.X) > 0.5 && Math.Min(Y + H, o.Y + o.H) - Math.Max(Y, o.Y) > 0.5;
}

/// <summary>Rev 3.9: whether a sentinel's sample is the page surface it claims to be. A clipped or tiny sample is uniform by
/// construction, and a band under the chrome follows the chrome's theme, so a reading counts only when the screenshot is
/// the element's whole on-screen bounds at the device's scale, those bounds lie inside the visible content area (the
/// window or viewport) and overlap none of its chrome (status, navigation and tab bars), and the sample is at least
/// <see cref="MinHeight"/> px high, half the content area's width and <see cref="MinPixels"/> px. Anything else is a miss.</summary>
public static class SentinelRegion
{
    public const int MinHeight = 24, MinPixels = 2000;

    /// <param name="scale">the platform's device scale, established independently of the sample (rev 3.10): iOS
    /// <c>deviceScreenInfo</c>'s scale, Mac's backing scale factor, Windows' DPI; Android's bounds are physical pixels
    /// (1). Null (unknown) is a miss.</param>
    /// <returns>null when the sample counts; else why it doesn't</returns>
    public static string? Check(Rect bounds, int sampleWidth, int sampleHeight, double? scale, Rect contentArea, IReadOnlyList<Rect> chrome)
    {
        if (bounds.W <= 0 || bounds.H <= 0) return $"empty bounds {bounds.W:0}×{bounds.H:0}";
        if (scale is not { } s || s <= 0) return "the device scale is unknown";
        if (Math.Abs(sampleWidth - bounds.W * s) > 1 || Math.Abs(sampleHeight - bounds.H * s) > 1)
            return $"the screenshot ({sampleWidth}×{sampleHeight}) isn't the element's bounds ({bounds.W:0.#}×{bounds.H:0.#}) at the device scale {s:0.##} (±1 px) — clipped or mis-scaled";
        if (!bounds.Inside(contentArea)) return $"bounds {bounds.X:0},{bounds.Y:0} {bounds.W:0}×{bounds.H:0} aren't inside the visible content area {contentArea.X:0},{contentArea.Y:0} {contentArea.W:0}×{contentArea.H:0}";
        if (chrome.FirstOrDefault(c => bounds.Overlaps(c)) is { W: > 0 } bar) return $"bounds overlap the chrome at {bar.X:0},{bar.Y:0} {bar.W:0}×{bar.H:0}";
        if (sampleHeight < MinHeight) return $"the sample is {sampleHeight} px high, under {MinHeight}";
        if (bounds.W < contentArea.W / 2) return $"the sample is {bounds.W:0} wide, under half the content area's {contentArea.W:0}";
        if ((long)sampleWidth * sampleHeight < MinPixels) return $"the sample is {sampleWidth * sampleHeight} px, under {MinPixels}";
        return null;
    }
}

/// <summary>One sentinel just before a SetTheme and at a checkpoint (<c>flow/checkpoint</c>) after it.</summary>
public sealed record ThemeReading(string Checkpoint, string Sentinel, Theme Expected, SentinelSample Before, SentinelSample After)
{
    public double Move => After.Median - Before.Median;
}

/// <summary>A sentinel that couldn't be read at a post-switch checkpoint (rev 3.8): not found, duplicated, or no
/// screenshot — at a checkpoint where it is obligated, a failure.</summary>
public sealed record SentinelMiss(string Checkpoint, string Sentinel, string Reason);

/// <summary>What calibration validated for a sentinel (rev 3.8): its minimum move and the checkpoints it is obligated at.</summary>
public sealed record SentinelRecord(double Minimum, IReadOnlyList<string> Checkpoints);

/// <summary>The theme oracle (rev 3.7, 3.8). A post-switch checkpoint is judged on the sentinels calibration validated
/// **there**: each must have been read (a miss is a failure), on a uniform region in both readings, and have moved the
/// expected way by at least half its calibrated minimum. A post-switch checkpoint where no sentinel was validated is named
/// theme-invariant coverage, never a pass.</summary>
public static class ThemeSentinels
{
    /// <summary>The smallest move (luminance, 0–255) calibration accepts for a sentinel between light and dark launches.</summary>
    public const double Floor = 24;

    /// <summary>A sentinel region is uniform when at least <see cref="UniformShare"/> of its pixels are within this of its median.</summary>
    public const int UniformDelta = 8;
    public const double UniformShare = 0.95;

    static int Luma(byte[] p, int i) => (p[i] * 299 + p[i + 1] * 587 + p[i + 2] * 114) / 1000;

    public static double MedianLuminance(RgbaImage img) => Sample(img).Median;

    public static SentinelSample Sample(RgbaImage img)
    {
        var hist = new int[256];
        var p = img.Pixels;
        for (var i = 0; i < p.Length; i += 4) hist[Luma(p, i)]++;
        int n = img.Width * img.Height, half = n / 2, acc = 0, median = 0;
        for (; median < 255; median++) { acc += hist[median]; if (acc > half) break; }
        var near = 0;
        for (var l = Math.Max(0, median - UniformDelta); l <= Math.Min(255, median + UniformDelta); l++) near += hist[l];
        return new(median, n == 0 ? 0 : near / (double)n);
    }

    static bool IsUniform(SentinelSample s) => s.Uniform >= UniformShare;

    static bool Expected(ThemeReading r, double minimum) => (r.Expected == Theme.Dark ? -r.Move : r.Move) >= minimum / 2;

    public sealed record Verdict(IReadOnlyList<string> Failures, IReadOnlyList<string> Invariant, IReadOnlyList<string> Passed);

    /// <param name="postSwitch">every checkpoint (<c>flow/checkpoint</c>) taken after a SetTheme</param>
    /// <param name="obligations">the sentinels validated at a checkpoint, with their minimum</param>
    public static Verdict Judge(IReadOnlyList<ThemeReading> readings, IReadOnlyList<SentinelMiss> misses, IReadOnlyList<string> postSwitch,
        Func<string, IReadOnlyDictionary<string, double>> obligations)
    {
        List<string> failures = [], invariant = [], passed = [];
        foreach (var cp in postSwitch)
        {
            var due = obligations(cp);
            if (due.Count == 0) { invariant.Add(cp); continue; }
            var before = failures.Count;
            foreach (var (id, min) in due)
            {
                var r = readings.FirstOrDefault(x => x.Checkpoint == cp && x.Sentinel == id);
                if (r is null)
                {
                    var why = misses.FirstOrDefault(m => m.Checkpoint == cp && m.Sentinel == id)?.Reason ?? "no reading";
                    failures.Add($"{cp}: sentinel {id} validated here but not read ({why})");
                }
                else if (!IsUniform(r.Before) || !IsUniform(r.After))
                    failures.Add($"{cp}: sentinel {id}'s region isn't uniform ({r.Before.Uniform:P0} before, {r.After.Uniform:P0} after; needs {UniformShare:P0} within Δ{UniformDelta})");
                else if (!Expected(r, min))
                    failures.Add($"{cp}: SetTheme({r.Expected}) but sentinel {id} moved {r.Move:+0;-0;0} (from {r.Before.Median:0} to {r.After.Median:0}; needs {(r.Expected == Theme.Dark ? "≤ −" : "≥ +")}{min / 2:0})");
            }
            if (failures.Count == before) passed.Add(cp);
        }
        return new(failures, invariant, passed);
    }

    /// <summary>Calibration (rev 3.7, 3.8): per declared sentinel, the post-switch checkpoints where it validated — read in
    /// every session, uniform in both readings, moving the expected way, by at least <see cref="Floor"/> — and its
    /// minimum move. A declared sentinel validated nowhere, or read but failing at a checkpoint, is a problem.</summary>
    public static (IReadOnlyDictionary<string, SentinelRecord> Records, IReadOnlyList<string> Problems) Calibrate(
        IReadOnlyList<string> declared, IReadOnlyList<ThemeReading> readings, IReadOnlyList<SentinelMiss> misses, int sessions)
    {
        var records = new Dictionary<string, SentinelRecord>(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var s in declared)
        {
            var dup = misses.Where(m => m.Sentinel == s && m.Reason.StartsWith("duplicated", StringComparison.Ordinal)).ToList();
            if (dup.Count > 0) { problems.Add($"sentinel {s}: {dup[0].Reason}"); continue; }
            var validated = new List<string>();
            double least = double.MaxValue;
            foreach (var g in readings.Where(r => r.Sentinel == s).GroupBy(r => r.Checkpoint))
            {
                var rs = g.ToList();
                var why = rs.Count < sessions ? $"read in {rs.Count} of {sessions} sessions"
                    : rs.FirstOrDefault(r => !IsUniform(r.Before) || !IsUniform(r.After)) is { } nu ? $"not uniform ({nu.Before.Uniform:P0}/{nu.After.Uniform:P0})"
                    : rs.FirstOrDefault(r => r.Expected == Theme.Dark ? r.Move >= 0 : r.Move <= 0) is { } w ? $"moved the wrong way ({w.Move:+0;-0;0})"
                    : rs.Min(r => Math.Abs(r.Move)) < Floor ? $"moved {rs.Min(r => Math.Abs(r.Move)):0}, under the floor {Floor:0}"
                    : null;
                if (why is not null) { problems.Add($"sentinel {s} at {g.Key}: {why}"); continue; }
                validated.Add(g.Key);
                least = Math.Min(least, rs.Min(r => Math.Abs(r.Move)));
            }
            if (validated.Count == 0) { if (!problems.Any(p => p.StartsWith($"sentinel {s} ", StringComparison.Ordinal))) problems.Add($"sentinel {s}: validated at no checkpoint (never read)"); continue; }
            records[s] = new(least, validated.Order(StringComparer.Ordinal).ToList());
        }
        return (records, problems);
    }
}

/// <summary>Rev 3.9: marks ParityFixture's flows assembly, so the harness knows it drives ParityFixture whatever the bundle.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ParityFixtureFlowsAttribute : Attribute;

public sealed class LaunchConfigException(string message) : Exception(message);

/// <summary>Rev 3.7: how ParityFixture reports the configuration it launched with — a hidden element (<see cref="Id"/>)
/// whose accessibility description is <see cref="Describe"/>'s text (kept out of the manifest, so never compared).</summary>
public static class LaunchConfig
{
    /// <remarks>Not <c>fx_…</c>: ParityFixture's bound-key format <c>fx_{0}</c> would make it a compared list item, and the
    /// variants differ here by design (run 53271997980: XAML vs direct failed on it).</remarks>
    public const string Id = "parity_launch";

    /// <summary>ParityFixture's bundle id: its launch configuration is verified whatever the run's flags (rev 3.8).</summary>
    public const string FixtureBundle = "com.microsoft.reactor.parityfixture";

    public static bool IsFixture(string bundleId) => string.Equals(bundleId, FixtureBundle, StringComparison.OrdinalIgnoreCase);

    /// <summary>Rev 3.9: verified when the flows are ParityFixture's (<see cref="ParityFixtureFlowsAttribute"/>) or the bundle
    /// is, so a <c>--bundle</c> override can't skip it.</summary>
    public static bool MustVerify(bool fixtureFlows, string bundleId) => fixtureFlows || IsFixture(bundleId);

    /// <summary>Rev 3.11: the app's bundle id when <c>--bundle</c> isn't given — ParityFixture's only for ParityFixture's
    /// flows. Another app must name its own (Windows, whose sessions launch an executable, may leave it empty), else an
    /// original app would be taken for the fixture and its launch verified (run 53327281615: Windows' Calculator and
    /// WeatherTwentyOne failed on a missing <c>parity_launch</c>).</summary>
    public static string Bundle(string? given, bool fixtureFlows, PlatformKind platform) =>
        given ?? (fixtureFlows ? FixtureBundle
            : platform == PlatformKind.Windows ? ""
            : throw new ArgumentException("--bundle is required for an app other than ParityFixture"));

    /// <summary>What ParityFixture must report for a launch environment: its variant (default xaml) and mutant (default none).</summary>
    public static string Expected(IReadOnlyDictionary<string, string> env) =>
        Describe(env.GetValueOrDefault("PARITY_VARIANT") ?? "xaml", env.GetValueOrDefault("PARITY_MUTANT"));

    public static string Describe(string variant, string? mutant) =>
        $"variant={variant.Trim().ToLowerInvariant()};mutant={(string.IsNullOrWhiteSpace(mutant) ? "none" : mutant.Trim().ToLowerInvariant())}";
}

/// <summary>Rev 3.10: the visible content area and its chrome, extracted from a recorded page source per driver (tested
/// against recorded sources, not synthetic rectangles). Full-window wrapper elements (the Apple "Toolbar" that spans the
/// window) are not chrome; title rows, tab strips, command bars and bars are, widened to the content area's width on
/// Windows and Mac, where they are rows of the window.</summary>
public static class Chrome
{
    public sealed record Layout(Rect Content, IReadOnlyList<Rect> Bars);

    static double D(System.Xml.Linq.XElement e, string a) =>
        double.TryParse(e.Attribute(a)?.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;

    static Rect R(System.Xml.Linq.XElement e) => new(D(e, "x"), D(e, "y"), D(e, "width"), D(e, "height"));

    static Rect? AndroidBounds(System.Xml.Linq.XElement e)
    {
        var n = (e.Attribute("bounds")?.Value ?? "").Split(['[', ']', ','], StringSplitOptions.RemoveEmptyEntries);
        return n.Length == 4 && n.All(x => int.TryParse(x, out _)) ? new(int.Parse(n[0]), int.Parse(n[1]), int.Parse(n[2]) - int.Parse(n[0]), int.Parse(n[3]) - int.Parse(n[1])) : null;
    }

    /// <returns>the layout, or the reason it can't be established (a miss)</returns>
    public static (Layout? Layout, string? Error) Extract(PlatformKind platform, string xml)
    {
        var doc = System.Xml.Linq.XDocument.Parse(xml);
        var all = doc.Descendants().ToList();
        switch (platform)
        {
            case PlatformKind.Android:
            {
                var root = doc.Root!;
                var content = new Rect(0, 0, D(root, "width"), D(root, "height"));
                if (content.W <= 0 || content.H <= 0) return (null, "the source has no screen size");
                var bars = all.Where(e => (e.Attribute("resource-id")?.Value ?? "") is var r
                        && (r.EndsWith(":id/navigationlayout_appbar", StringComparison.Ordinal) || r.EndsWith(":id/navigationlayout_toptabs", StringComparison.Ordinal) || r.EndsWith(":id/navigationlayout_bottomtabs", StringComparison.Ordinal)))
                    .Select(AndroidBounds).OfType<Rect>().Where(r => r.W > 0 && r.H > 0).ToList();
                return (new(content, bars), null);
            }
            case PlatformKind.Ios:
            case PlatformKind.MacCatalyst:
            {
                // the outermost window (Catalyst nests a 1-pt larger inner window inside the scene's)
                var window = all.Where(e => e.Name.LocalName == "XCUIElementTypeWindow").Select(R).FirstOrDefault(r => r.W > 0 && r.H > 0);
                if (window.W <= 0) return (null, "the source has no window");
                var bars = all.Where(e => e.Name.LocalName is "XCUIElementTypeTabBar" or "XCUIElementTypeNavigationBar" or "XCUIElementTypeToolbar")
                    .Select(R).Where(r => r.W > 0 && r.H > 0 && r.H < window.H / 2).ToList();
                if (platform == PlatformKind.MacCatalyst)
                {
                    // the window's title bar: from its top to the first content below it (Catalyst's is 31 pt, run 53224664399)
                    var top = all.Select(R).Where(r => r.Y > window.Y + 1 && r.W >= window.W / 2 && r.H > 0).Select(r => r.Y).DefaultIfEmpty(window.Y).Min();
                    if (top > window.Y) bars.Add(new(window.X, window.Y, window.W, top - window.Y));
                    bars = bars.Select(b => b with { X = window.X, W = window.W }).ToList();
                }
                return (new(window, bars), null);
            }
            default:
            {
                var site = all.FirstOrDefault(e => e.Attribute("ClassName")?.Value == "Microsoft.UI.Content.DesktopChildSiteBridge")
                    ?? all.FirstOrDefault(e => e.Name.LocalName == "Window");
                if (site is null) return (null, "the source has no window");
                var content = R(site);
                if (content.W <= 0 || content.H <= 0) return (null, "the window has no size");
                var bars = all.Where(e =>
                        e.Attribute("AutomationId")?.Value is "AppTitle" or "NavigationViewBackButton" or "TopNavMenuItemsHost" or "commandBar"
                        || e.Attribute("ClassName")?.Value is "ReunionWindowingCaptionControls" or "InputNonClientPointerSource" or "Microsoft.UI.Xaml.Controls.NavigationViewItem" or "ApplicationBar"
                        || e.Name.LocalName is "TitleBar" or "TabItem" or "AppBar")
                    .Select(R).Where(r => r.W > 0 && r.H > 0)
                    .Select(r => r with { X = content.X, W = content.W }) // rows of the window
                    .Distinct().ToList();
                return (new(content, bars), null);
            }
        }
    }
}

/// <summary>Rev 3.10: the device metadata the sentinel's region needs, from the driver. Missing or malformed metadata is an
/// error (a miss), never "no chrome".</summary>
public static class ChromeMetadata
{
    static bool Num(IDictionary<string, object> m, string k, out double v)
    {
        v = 0;
        return m.TryGetValue(k, out var o) && o is not null && double.TryParse(Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);
    }

    /// <summary>Android's <c>mobile: getSystemBars</c>: both bars must be described; a visible bar is chrome.</summary>
    public static (IReadOnlyList<Rect> Bars, string? Error) AndroidSystemBars(object? result)
    {
        if (result is not IDictionary<string, object> m) return ([], "getSystemBars returned nothing");
        var bars = new List<Rect>();
        foreach (var k in new[] { "statusBar", "navigationBar" })
        {
            if (!m.TryGetValue(k, out var o) || o is not IDictionary<string, object> b) return ([], $"getSystemBars has no {k}");
            if (!Num(b, "x", out var x) || !Num(b, "y", out var y) || !Num(b, "width", out var w) || !Num(b, "height", out var h)) return ([], $"getSystemBars' {k} is malformed");
            var visible = !b.TryGetValue("visible", out var v) || v is not bool vb || vb;
            if (visible && w > 0 && h > 0) bars.Add(new(x, y, w, h));
        }
        return (bars, null);
    }

    /// <summary>Rev 3.11: Android's content area is the display (<c>mobile: deviceInfo</c>'s <c>realDisplaySize</c>, e.g.
    /// <c>1080x2400</c>), the same at a launch and a relaunch — the source's root is the app's window, whose height varied
    /// (2400 at launch, 2201 after a relaunch, run 53300938602). Missing or malformed is an error (a miss).</summary>
    public static (Rect Display, string? Error) AndroidDisplay(object? deviceInfo)
    {
        if (deviceInfo is not IDictionary<string, object> m || !m.TryGetValue("realDisplaySize", out var o) || o is null)
            return (default, "deviceInfo has no realDisplaySize");
        var parts = Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture)!.Split('x');
        return parts.Length == 2 && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h) && w > 0 && h > 0
            ? (new Rect(0, 0, w, h), null)
            : (default, $"deviceInfo's realDisplaySize '{o}' is malformed");
    }

    /// <summary>iOS's <c>mobile: deviceScreenInfo</c>: the status bar's size and the screen's scale, both required.</summary>
    public static (Rect StatusBar, double Scale, string? Error) IosScreen(object? result)
    {
        if (result is not IDictionary<string, object> m) return (default, 0, "deviceScreenInfo returned nothing");
        if (!Num(m, "scale", out var scale) || scale <= 0) return (default, 0, "deviceScreenInfo has no scale");
        if (!m.TryGetValue("statusBarSize", out var o) || o is not IDictionary<string, object> sb || !Num(sb, "width", out var w) || !Num(sb, "height", out var h))
            return (default, 0, "deviceScreenInfo has no statusBarSize");
        return (new(0, 0, w, h), scale, null);
    }
}
