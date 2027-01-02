using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>A navigating step arrived on a validated page other than the one the flow names (PF2, rev 3.1, H2): the only
/// failure after which the flow's next checkpoint is captured, as diagnostic evidence.</summary>
public sealed class NavigationDivergenceException(string message, string currentPage) : Exception(message)
{
    public string CurrentPage { get; } = currentPage;
}

/// <summary>Runs a built flow against one app on one device (spec 909 PF2–PF7) and records every checkpoint's capture.
/// A step the platform can't perform is a skipped step (PF3), an unsettled capture is recorded as such (PF5).</summary>
public sealed class FlowRunner(AppiumDriver d, PlatformKind p, ManifestFile manifest, ObservabilityMatrix matrix, string appPackage, string dir)
{
    /// <param name="Diverged">the checkpoint captured after a validated navigation failure (diagnostic, H2), if any</param>
    /// <param name="AppAlive">when the flow failed: whether the app under test was still running (H3: a retry needs it)</param>
    public sealed record Result(string Flow, IReadOnlyList<Observer.Capture> Captures, IReadOnlyList<string> Notes, IReadOnlyList<string> FailedExpectations, string? Error)
    {
        public IReadOnlyList<string> Unsettled { get; init; } = [];
        public IReadOnlyList<string> Skipped { get; init; } = [];
        public string? Diverged { get; init; }
        public bool? AppAlive { get; init; }

        /// <summary>H3: an assertion was observed in this attempt (a failed expectation or an unsettled capture); it
        /// persists across retries — a flow with one is never retried.</summary>
        public bool AssertionObserved => FailedExpectations.Count > 0 || Unsettled.Count > 0;

        public string? FailedStep { get; init; }
        public string? SetupFailure { get; init; }

        /// <summary>Rev 3.7: the theme sentinels' readings, and every checkpoint taken after a SetTheme.</summary>
        public IReadOnlyList<ThemeReading> ThemeReadings { get; init; } = [];
        public IReadOnlyList<SentinelMiss> SentinelMisses { get; init; } = [];

        /// <summary>Rev 3.10: each counted sentinel reading's region, for the evidence.</summary>
        public IReadOnlyList<string> SentinelRegions { get; init; } = [];
        public IReadOnlyList<string> PostSwitch { get; init; } = [];

        public SideOutcome Outcome => new(Error, FailedExpectations, Unsettled, Skipped, Diverged) { FailedStep = FailedStep, SetupFailure = SetupFailure };
    }

    public TimeSpan SettleBound { get; init; } = TimeSpan.FromSeconds(10);

    public Result Run(string flow, IReadOnlyList<Step> steps)
    {
        var captures = new List<Observer.Capture>();
        var notes = new List<string>();
        var failed = new List<string>();
        var unsettled = new List<string>();
        var skipped = new List<string>();
        var readings = new List<ThemeReading>();
        var misses = new List<SentinelMiss>();
        var postSwitch = new List<string>();
        var at = 0;
        string? preStep = null; // what failed before the first step (the launch check), as a step label (rev 3.11)
        try
        {
            preStep = $"0:VerifyLaunch({LaunchConfig.Id})";
            VerifyLaunch("launch");
            CheckClock?.Invoke();
            preStep = null;
            for (; at < steps.Count; at++)
            {
                var step = steps[at];
                switch (step)
                {
                    case LaunchStep: break; // the session launched the app (PF6); its configuration was verified at Run's start
                    case TapStep t: _pagesBefore = Pages(); Find(t.Id).Click(); if (p == PlatformKind.Windows) WindowsInput.Park(); break;
                    case WaitForPageStep w: WaitForPage(w.PageId); break;
                    case TypeStep t: Find(t.Id).SendKeys(t.Text); break;
                    case ClearStep c: Find(c.Id).Clear(); break;
                    case WaitForStep w: Find(w.Id, 30); break;
                    case EndFocusStep when p == PlatformKind.MacCatalyst: Sessions.MacKey(d, Sessions.MacEscape); Thread.Sleep(300); break;
                    case EndFocusStep e when p == PlatformKind.Android:
                        // V-7's Android sub-premise selects the route (rev 3.1): a neutral tap, then the keyboard hidden
                        Find(e.NeutralId).Click(); try { d.ExecuteScript("mobile: hideKeyboard"); } catch (WebDriverException) { } Thread.Sleep(300); break;
                    case EndFocusStep e: Find(e.NeutralId).Click(); if (p == PlatformKind.Windows) WindowsInput.Park(); break;
                    case BackStep when p is PlatformKind.Android or PlatformKind.Ios: d.Navigate().Back(); break;
                    case TabStep t: _pagesBefore = Pages(); TabItem(t.Title).Click(); if (p == PlatformKind.Windows) WindowsInput.Park(); break;
                    case FlyoutStep fl: _pagesBefore = Pages(); FlyoutItem(fl).Click(); if (p == PlatformKind.Windows) WindowsInput.Park(); WaitForPage(fl.PageId); break;
                    case BackStep when p is PlatformKind.Windows: Find("NavigationViewBackButton").Click(); WindowsInput.Park(); break;
                    // UIKit's navigation-bar back button has the identifier BackButton; Mac2 has no W3C back.
                    case BackStep when p is PlatformKind.MacCatalyst: Find("BackButton").Click(); break;
                    // PF3 (spec 910 §7): phones rotate, Windows resizes; the change is read back, else the step fails
                    case RotateStep r when p is PlatformKind.Android or PlatformKind.Ios:
                    {
                        var want = r.Orientation == Orientation.Landscape ? OpenQA.Selenium.ScreenOrientation.Landscape : OpenQA.Selenium.ScreenOrientation.Portrait;
                        d.Orientation = want;
                        Thread.Sleep(1000);
                        if (d.Orientation != want) throw new InvalidOperationException($"Rotate({r.Orientation}): the device reads {d.Orientation}");
                        break;
                    }
                    case ResizeStep z when p is PlatformKind.Windows:
                    {
                        d.Manage().Window.Size = new System.Drawing.Size(z.Width, z.Height);
                        WindowsInput.Park();
                        Thread.Sleep(1000);
                        var got = d.Manage().Window.Size;
                        if (got.Width != z.Width || got.Height != z.Height) throw new InvalidOperationException($"Resize({z.Width}, {z.Height}): the window reads {got.Width}×{got.Height}");
                        break;
                    }
                    case SetThemeStep th when ThemeControl.Controlled(p):
                    {
                        // PF3 (rev 3.2, J4): the switch must succeed and read back, else the step fails
                        var (before, beforeMissed) = ReadSentinels(); // rev 3.7: the pre-switch capture the sentinels are judged against
                        _beforeMissed = beforeMissed.ToDictionary(m => m.Id, m => m.Reason, StringComparer.Ordinal);
                        ThemeControl.Apply(p, th.Theme, DeviceTheme.Ops(p, Foreign.DeviceUdid)!);
                        _theme = th.Theme;
                        _before = before;
                        // relaunched on both platforms (rev 3.5), so the app starts in that theme: the harness never
                        // exercises a runtime switch (named coverage loss loss:runtime-theme-switch)
                        if (p == PlatformKind.Windows)
                        {
                            // WinCore's session is attached to the old process's window: a new session, same configuration
                            d = (NewSession ?? throw new InvalidOperationException("no session factory for a Windows relaunch"))(d);
                            d.Manage().Timeouts().ImplicitWait = TimeSpan.Zero;
                        }
                        // rev 3.7: the clock fixture recomputed for the relaunch too (PrepareLaunch)
                        else Sessions.Relaunch(d, p, appPackage, PrepareLaunch?.Invoke() ?? LaunchEnv);
                        Thread.Sleep(1500);
                        VerifyLaunch("relaunch");
                        CheckClock?.Invoke();
                        break;
                    }
                    case ExpectStep x:
                    {
                        var actual = ReadField(x.Id, x.Expectation.Field);
                        if (actual != x.Expectation.Value) failed.Add($"{x.Id}.{x.Expectation.Field}: expected '{x.Expectation.Value}', got '{actual ?? "∅"}'");
                        break;
                    }
                    case CheckpointStep c:
                    {
                        // rev 3.8, 3.9: the clock checked before the settle and again after the source and screenshot; the
                        // capture is kept only if both land in the run's date and hour bucket
                        var capture = ClockBracket.Capture(CheckClock, () =>
                        {
                            var masks = Array.Empty<PixelRect>(); // declared masks come with differences.md (PX5)
                            var settle = Settle.Wait(new Settle.Probe(ManifestDigest, Screenshot, t => Thread.Sleep(t), Elapsed), masks, SettleBound,
                                p == PlatformKind.Windows ? Settle.WindowsQuiet : null);
                            if (!settle.Settled)
                            {
                                // PF5 (rev 3.1, H5): an unsettled capture fails its checkpoint, with what kept changing
                                unsettled.Add(c.Name);
                                notes.Add($"{c.Name}: unsettled ({settle.Phase}, {settle.Took.TotalSeconds:0.0} s, {settle.SourceReads} source reads)");
                                if (settle.Changed is { } ch && Directory.CreateDirectory(dir) is not null) File.WriteAllText(Path.Combine(dir, $"{c.Name}.unsettled.txt"), $"{settle.Phase}: " + ch.Replace(" ‖ ", "\n") + "\n");
                                if (settle.Frames is { } fr) { fr.A.SavePng(Path.Combine(dir, $"{c.Name}.unsettled-a.png")); fr.B.SavePng(Path.Combine(dir, $"{c.Name}.unsettled-b.png")); }
                            }
                            return Observer.Observe(d, p, c.Name, manifest, matrix, appPackage, dir);
                        });
                        captures.Add(capture);
                        // rev 3.7: after a SetTheme, the sentinels on this page, against their pre-switch readings
                        if (_theme is { } want)
                        {
                            var where = $"{flow}/{c.Name}";
                            postSwitch.Add(where);
                            // rev 3.8: every sentinel either read (against its pre-switch reading) or recorded as missed
                            var (after, missed) = ReadSentinels();
                            foreach (var (id, reason) in missed) misses.Add(new(where, id, reason));
                            foreach (var (id, sample) in after)
                                if (_before.TryGetValue(id, out var b)) readings.Add(new(where, id, want, b, sample));
                                else misses.Add(new(where, id, $"no pre-switch reading ({_beforeMissed.GetValueOrDefault(id) ?? "not read"})"));
                        }
                        break;
                    }
                    default:
                        // PF3 (rev 3.1, H5): a skipped step is a coverage gap the gate rejects unless inventoried
                        skipped.Add($"{at}:{step.GetType().Name[..^4]}");
                        notes.Add($"{step.GetType().Name[..^4]} is not supported on {p} (PF3)");
                        break;
                }
            }
            return new(flow, captures, notes, failed, null) { Unsettled = unsettled, Skipped = skipped, ThemeReadings = readings, SentinelMisses = misses, PostSwitch = postSwitch, SentinelRegions = _region };
        }
        catch (Exception ex)
        {
            var error = $"{ex.GetType().Name}: {ex.Message.Split('\n')[0]}";
            string? diverged = null;
            // PF3 (rev 3.1, H2): only a validated navigation divergence captures the flow's next checkpoint, as diagnostic
            // evidence for the navigation oracle; any other failure (an action, a session, a checkpoint itself) captures
            // nothing and leaves the flow inconclusive.
            if (ex is NavigationDivergenceException && steps[at] is not CheckpointStep
                && steps.Skip(at + 1).OfType<CheckpointStep>().FirstOrDefault() is { } next)
            {
                try
                {
                    captures.Add(Observer.Observe(d, p, next.Name, manifest, matrix, appPackage, dir));
                    diverged = next.Name;
                    notes.Add($"{next.Name}: diagnostic capture after the navigation diverged ({error})");
                }
                catch (Exception obs) { notes.Add($"{next.Name}: no diagnostic capture ({obs.GetType().Name})"); }
            }
            return new(flow, captures, notes, failed, error)
            {
                Unsettled = unsettled, Skipped = skipped, Diverged = diverged, AppAlive = Sessions.AppAlive(d, p, appPackage),
                FailedStep = preStep ?? (at < steps.Count ? Steps.Label(at, steps[at]) : null),
                // rev 3.7: a fixture that failed (theme, clock, launch configuration) is its own kind, never a port error
                SetupFailure = ex switch { ThemeException => "theme", ClockException => "clock", LaunchConfigException => "launch", _ => null },
                ThemeReadings = readings, SentinelMisses = misses, PostSwitch = postSwitch, SentinelRegions = _region,
            };
        }
    }

    /// <summary>Rev 3.5: closes a session and starts the app again in a new one with the same target and configuration,
    /// without PR1's reset (a relaunch is mid-flow); Windows' SetTheme relaunch uses it.</summary>
    public Func<AppiumDriver, AppiumDriver>? NewSession { get; init; }

    /// <summary>The session in use now (a Windows relaunch replaces it); the caller closes this one.</summary>
    public AppiumDriver Driver => d;

    /// <summary>Rev 3.7: the launch environment for a relaunch, recomputed (the clock fixture's zone); null keeps LaunchEnv.</summary>
    public Func<IReadOnlyDictionary<string, string>>? PrepareLaunch { get; init; }

    /// <summary>Rev 3.8: checks the wall clock against the clock fixture's bucket (throws <see cref="ClockException"/>),
    /// at the start of the run and at every capture.</summary>
    public Action? CheckClock { get; init; }

    /// <summary>Rev 3.9: the flows are ParityFixture's (its flows assembly's marker), so the launch is verified.</summary>
    public bool FixtureFlows { get; init; }

    /// <summary>Rev 3.7: the app's theme sentinels (its flows assembly's <see cref="ThemeSentinelsAttribute"/>).</summary>
    public IReadOnlyList<string> ThemeSentinelIds { get; init; } = [];

    Dictionary<string, SentinelSample> _before = [];
    Dictionary<string, string> _beforeMissed = [];

    /// <summary>Each declared sentinel on the current page: its element screenshot as a <see cref="SentinelSample"/>, or why
    /// it couldn't be read — not found, duplicated (an id must be unique), no screenshot (rev 3.8), or a sample that isn't
    /// the visible page surface: clipped, outside the content area, under the chrome, or too small (rev 3.9).</summary>
    (Dictionary<string, SentinelSample> Read, List<(string Id, string Reason)> Missed) ReadSentinels()
    {
        var read = new Dictionary<string, SentinelSample>(StringComparer.Ordinal);
        var missed = new List<(string, string)>();
        if (ThemeSentinelIds.Count == 0) return (read, missed);
        var (visible, areaError) = VisibleArea();
        foreach (var id in ThemeSentinelIds)
        {
            try
            {
                var found = d.FindElements(Sessions.ById(p, id));
                if (found.Count != 1) { missed.Add((id, found.Count == 0 ? "not found" : $"duplicated ({found.Count} elements)")); continue; }
                if (found[0] is not ITakesScreenshot el) { missed.Add((id, "no screenshot (the driver can't take an element's)")); continue; }
                var bounds = new Rect(found[0].Location.X, found[0].Location.Y, found[0].Size.Width, found[0].Size.Height);
                var img = RgbaImage.FromPng(el.GetScreenshot().AsByteArray);
                var sample = ThemeSentinels.Sample(img) with { Bounds = bounds, SampleWidth = img.Width, SampleHeight = img.Height, Scale = visible?.Scale };
                var why = areaError ?? SentinelRegion.Check(bounds, img.Width, img.Height, visible!.Value.Scale, visible.Value.Layout.Content, visible.Value.Layout.Bars);
                var at = $"bounds {bounds.X:0.#},{bounds.Y:0.#} {bounds.W:0.#}×{bounds.H:0.#}, sample {img.Width}×{img.Height}, scale {visible?.Scale?.ToString("0.##") ?? "?"}";
                if (why is not null) { missed.Add((id, $"{why} ({at})")); continue; }
                read[id] = sample;
                _region.Add($"{id}: {at}; content {Fmt(visible!.Value.Layout.Content)}; chrome {string.Join(" ", visible.Value.Layout.Bars.Select(Fmt))}; gap to the chrome above {GapAbove(bounds, visible.Value.Layout.Bars):0.#}");
            }
            catch (WebDriverException ex) { missed.Add((id, $"no screenshot: {ex.Message.Split('\n')[0]}")); }
        }
        return (read, missed);
    }

    static string Fmt(Rect r) => $"{r.X:0.#},{r.Y:0.#} {r.W:0.#}×{r.H:0.#}";

    static double GapAbove(Rect b, IReadOnlyList<Rect> bars) =>
        bars.Where(c => c.Y + c.H <= b.Y + 0.5).Select(c => b.Y - (c.Y + c.H)).DefaultIfEmpty(double.NaN).Min();

    /// <summary>Rev 3.9 evidence: each counted sentinel reading's region (bounds, sample, scale, content area, chrome).</summary>
    readonly List<string> _region = [];

    /// <summary>Rev 3.10: the visible content area and its chrome from the page source (<see cref="Chrome.Extract"/>), the
    /// system bars from the driver (Android's <c>getSystemBars</c>, iOS's <c>deviceScreenInfo</c> status bar — required),
    /// and the device scale established independently of any sample.</summary>
    ((Chrome.Layout Layout, double? Scale)? Visible, string? Error) VisibleArea()
    {
        try
        {
            var (layout, error) = Chrome.Extract(p, d.PageSource);
            if (layout is null) return (null, $"the visible content area is unknown: {error}");
            var bars = layout.Bars.ToList();
            double? scale;
            switch (p)
            {
                case PlatformKind.Android:
                {
                    var (system, e) = ChromeMetadata.AndroidSystemBars(d.ExecuteScript("mobile: getSystemBars"));
                    if (e is not null) return (null, e);
                    bars.AddRange(system);
                    // rev 3.11: the content area is the display, the same at a launch and a relaunch
                    var (display, de) = ChromeMetadata.AndroidDisplay(d.ExecuteScript("mobile: deviceInfo"));
                    if (de is not null) return (null, de);
                    layout = layout with { Content = display };
                    scale = 1; // UiAutomator2's bounds and screenshots are both physical pixels
                    break;
                }
                case PlatformKind.Ios:
                {
                    var (status, s, e) = ChromeMetadata.IosScreen(d.ExecuteScript("mobile: deviceScreenInfo"));
                    if (e is not null) return (null, e);
                    bars.Add(status);
                    scale = s;
                    break;
                }
                case PlatformKind.MacCatalyst:
                    scale = DeviceScale.Mac();
                    break;
                default:
                    scale = DeviceScale.Windows();
                    break;
            }
            return ((layout with { Bars = bars }, scale), null);
        }
        catch (Exception ex) { return (null, $"the visible content area is unknown: {ex.Message.Split('\n')[0]}"); }
    }

    /// <summary>Rev 3.7, 3.8: ParityFixture reports the variant and mutant it launched with on a hidden element
    /// (<c>parity_launch</c>). Whenever the app is ParityFixture (by its bundle id, whatever the run's flags; defaults xaml and
    /// none) it is verified at the start of <see cref="Run"/> and after every relaunch — a relaunch that dropped the
    /// configuration (run 53220181446) fails, never compares. Not applicable to an original app.</summary>
    void VerifyLaunch(string when)
    {
        if (ExpectedLaunch is null && !LaunchConfig.MustVerify(FixtureFlows, appPackage)) return;
        var expected = ExpectedLaunch ?? LaunchConfig.Expected(LaunchEnv);
        var el = Find(LaunchConfig.Id, 30);
        var attribute = p switch { PlatformKind.Android => "content-desc", PlatformKind.Windows => "Name", _ => "label" };
        var actual = el.GetAttribute(attribute);
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
            throw new LaunchConfigException($"the app launched as '{actual ?? "∅"}', the configuration is '{expected}'");
        _region.Add($"{LaunchConfig.Id} after the {when}: '{actual}' as configured");
    }

    /// <summary>Spec 910 PC8: what a port must report on its launch element (<c>registry=direct</c>), verified at the start
    /// and after every relaunch like ParityFixture's configuration; null for an original.</summary>
    public string? ExpectedLaunch { get; init; }

    /// <summary>The launch configuration (variant, mutant) the session started the app with; a relaunch keeps it.</summary>
    public IReadOnlyDictionary<string, string> LaunchEnv { get; init; } = new Dictionary<string, string>();

    readonly Stopwatch _clock = Stopwatch.StartNew();
    TimeSpan Elapsed() => _clock.Elapsed;

    string? _pagesBefore;
    Theme? _theme;

    // the validated current page, as the observer computes it (rev 3.1 minor): on iOS with the JSON source's identifier set
    string Pages()
    {
        IReadOnlySet<string>? authentic = null;
        if (p == PlatformKind.Ios)
        {
            var json = d.ExecuteScript("mobile: source", new Dictionary<string, object> { ["format"] = "json" });
            authentic = IosIdentity.AuthenticIds(json as string ?? JsonSerializer.Serialize(json)).Keys.ToHashSet(StringComparer.Ordinal);
        }
        return manifest.PagesPresent(SourceParser.Parse(p, d.PageSource, appPackage), authentic).Value ?? "";
    }

    void WaitForPage(string? pageId, int seconds = 30)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        string now;
        bool Arrived(string pages) => pageId is not null
            ? pages.Split(',').Contains(pageId, StringComparer.Ordinal)
            : pages.Length > 0 && pages != _pagesBefore;
        while (!Arrived(now = Pages()))
        {
            if (DateTime.UtcNow > until)
            {
                var what = $"WaitForPage{(pageId is null ? "" : $"({pageId})")}: current page '{now}' after {seconds} s";
                // a validated page other than the destination is a navigation divergence; no page at all is a timeout
                if (now.Length > 0 && (pageId is not null || now != _pagesBefore)) throw new NavigationDivergenceException(what, now);
                throw new WebDriverTimeoutException(what);
            }
            Thread.Sleep(250);
        }
        _pagesBefore = null;
    }

    IWebElement FlyoutItem(FlyoutStep fl)
    {
        // Find: unique or it throws ambiguous; a bound template id is found through its raw form (PI4.1)
        try { return Find(fl.ItemId, 3); } catch (NoSuchElementException) { }
        if (p == PlatformKind.Windows && d.FindElements(Sessions.ById(p, "navItem")) is var items && items.Count > fl.Index) return items[fl.Index];
        throw new NoSuchElementException($"no flyout item '{fl.ItemId}' (index {fl.Index}) on {p}");
    }

    IWebElement TabItem(string title)
    {
        if (p == PlatformKind.Windows)
            return One(d.FindElements(Sessions.ById(p, NavChrome.WindowsTabItemId)).Where(e => e.GetAttribute("Name") == title).ToList(), title);
        var xpath = p == PlatformKind.Android
            ? $"//*[contains(@resource-id,'navigationlayout_bottomtabs') or contains(@resource-id,'navigationlayout_toptabs')]//*[@content-desc='{title}']"
            : $"//XCUIElementTypeTabBar//XCUIElementTypeButton[@label='{title}']";
        return One(d.FindElements(By.XPath(xpath)).ToList(), title);
    }

    // PF2 (rev 3.0, S2): a tab title names exactly one item, or the step fails
    static IWebElement One(IReadOnlyList<IWebElement> found, string title) => found.Count switch
    {
        1 => found[0],
        0 => throw new NoSuchElementException($"no tab item '{title}'"),
        _ => throw new InvalidOperationException($"ambiguous tab title '{title}' ({found.Count} items)"),
    };

    IWebElement Find(string id, int seconds = 10)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (true)
        {
            var es = d.FindElements(Sessions.ById(p, id)).ToList();
            // iOS's accessibility id also matches a label equal to the id (PI2's label fallback); a genuine element's
            // label is its text, so drop the fallbacks when that leaves one.
            if (p == PlatformKind.Ios && es.Count > 1)
            {
                var genuine = es.Where(e => { try { return e.GetAttribute("label") != id; } catch (WebDriverException) { return true; } }).ToList();
                if (genuine.Count == 1) return genuine[0];
            }
            if (es.Count == 1) return es[0];
            if (es.Count > 1) throw new InvalidOperationException($"ambiguous id '{id}' ({es.Count} elements, PI3)");
            // A bound item (PI4.1) is addressed by its sanitized id; its raw AutomationId is found through the source.
            if (manifest.IsBoundItem(id) && RawIdFor(id) is { } raw && raw != id)
            {
                var byRaw = d.FindElements(Sessions.ById(p, raw));
                if (byRaw.Count == 1) return byRaw[0];
            }
            if (DateTime.UtcNow > until) throw new NoSuchElementException($"missing id '{id}'");
            Thread.Sleep(250);
        }
    }

    string? RawIdFor(string id) =>
        SourceParser.Parse(p, d.PageSource, appPackage).Select(n => n.Id).FirstOrDefault(raw => raw is not null && manifest.NormalizeBound(raw) == id);

    string? ReadField(string id, Field field)
    {
        var nodes = SourceParser.Parse(p, d.PageSource, appPackage);
        var (els, _, _) = SourceParser.Records(p, nodes, [id], matrix);
        return els.TryGetValue(id, out var e) && e[field].IsObserved ? e[field].Value : null;
    }

    /// <summary>PF5's source half: the manifest ids' attributes only, so chrome that ticks doesn't keep a page unsettled.</summary>
    string ManifestDigest()
    {
        var ids = manifest.Elements.Concat(manifest.Pages).ToHashSet(StringComparer.Ordinal);
        var sb = new StringBuilder();
        foreach (var n in SourceParser.Parse(p, d.PageSource, appPackage).Where(n => n.Id is not null && ids.Contains(n.Id)))
        {
            sb.Append(n.Id).Append('|').Append(n.NativeRole);
            foreach (var (k, v) in n.Attributes.OrderBy(a => a.Key, StringComparer.Ordinal)) sb.Append('|').Append(k).Append('=').Append(v);
            sb.Append('\n');
        }
        return sb.ToString();
    }

    RgbaImage Screenshot() => RgbaImage.FromPng(
        (p == PlatformKind.MacCatalyst && Observer.MacWindow(d) is ITakesScreenshot w ? w.GetScreenshot() : d.GetScreenshot()).AsByteArray);
}
