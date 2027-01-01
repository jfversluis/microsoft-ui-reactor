using System.Diagnostics;
using System.Text.Json;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>`premises` mode (spec 909 §9.6): records the raw evidence V-2 (observability per role, on ParityFixture's XAML
/// variant, with the Reactor variants diffed against it) and V-4 (iOS identifier authenticity) are decided from. It
/// records; `premises-analyze` decides. For each variant: the Fields page in state 0, after Flip (1) and after a second
/// Flip (2); the tab after "Next tab"; the Identity page with both identifier routes.</summary>
public static class Premises
{
    public static readonly string[] FieldsIds =
    [
        "fx_page_fields", "fx_heading", "fx_status", "fx_switch", "fx_check", "fx_radio_a", "fx_radio_b", "fx_slider",
        "fx_stepper", "fx_entry", "fx_entry_empty", "fx_button", "fx_target", "fx_flip", "fx_flip_tab", "fx_go_identity",
    ];

    public static readonly string[] IdentityIds = ["fx_page_identity", "fx_genuine", "fx_sole"];

    public static int Run(Args a)
    {
        var platform = Sessions.ParsePlatform(a.Get("platform"));
        var outRoot = Directory.CreateDirectory(a.Get("out")).FullName;
        var target = new Sessions.Target(new Uri(a.Get("server", "http://127.0.0.1:4723")), a.Get("app"),
            a.Get("bundle", "com.microsoft.reactor.parityfixture"), a.Optional("udid"), a.Optional("wdaurl"),
            a.Optional("wdaport") is { } p ? int.Parse(p) : null, int.Parse(a.Get("systemport", "8221")));
        if (a.Optional("d8") is not null) return D8(platform, target, outRoot, int.Parse(a.Get("repeat", "1")));
        if (a.Optional("foreign") is not null) return ForeignProbe(platform, target, outRoot, int.Parse(a.Get("repeat", "1")));
        if (a.Optional("caret") is not null) return CaretProbe(platform, target, outRoot, int.Parse(a.Get("repeat", "1")), a.Get("variants", "xaml,direct").Split(','));
        if (a.Optional("theme") is not null) return Theme(platform, target, outRoot, int.Parse(a.Get("repeat", "1")), a.Get("variants", "xaml,direct").Split(','));
        var variants = a.Get("variants", "xaml,direct,controls").Split(',');
        var repeat = int.Parse(a.Get("repeat", "1"));
        var minimal = a.Get("reads", "all") == "minimal";
        var failures = 0;
        // V-2 is 10/10 fresh launches: each repetition launches every variant once, interleaved, into r01, r02, ...
        foreach (var (rep, variant) in Enumerable.Range(1, repeat).SelectMany(r => variants.Select(v => (r, v))))
        {
            var dir = Directory.CreateDirectory(repeat == 1 ? Path.Combine(outRoot, variant) : Path.Combine(outRoot, $"r{rep:00}", variant)).FullName;
            using var log = new StreamWriter(Path.Combine(dir, "premises.jsonl")) { AutoFlush = true };
            void Rec(string kind, object data) => log.WriteLine(JsonSerializer.Serialize(new { t = DateTime.UtcNow.ToString("O"), kind, data }));
            var sw = Stopwatch.StartNew();
            AppiumDriver? d = null;
            try
            {
                d = Sessions.Create(platform, target, new Dictionary<string, string> { ["PARITY_VARIANT"] = variant });
                Rec("session", new { ms = sw.ElapsedMilliseconds, variant, rep });
                d.Manage().Timeouts().ImplicitWait = TimeSpan.Zero;
                if (WaitFor(d, platform, "fx_flip", 90) is null) { Rec("error", new { what = "fx_flip never appeared" }); failures++; continue; }
                Thread.Sleep(1500);
                Snapshot(d, platform, minimal, dir, "s0", FieldsIds, Rec);
                Tap(d, platform, "fx_flip"); Thread.Sleep(1200);
                Snapshot(d, platform, minimal, dir, "s1", FieldsIds, Rec);
                Tap(d, platform, "fx_flip"); Thread.Sleep(1200);
                Snapshot(d, platform, minimal, dir, "s2", FieldsIds, Rec);
                Tap(d, platform, "fx_flip_tab"); Thread.Sleep(1500);
                Snapshot(d, platform, minimal, dir, "tab1", ["fx_page_list", "fx_back_tab", "fx_list"], Rec);
                ListRecycling(d, platform, dir, Rec);
                Tap(d, platform, "fx_back_tab"); Thread.Sleep(1500);
                Tap(d, platform, "fx_go_identity"); Thread.Sleep(1500);
                Snapshot(d, platform, minimal, dir, "identity", IdentityIds, Rec);
                IdentityRoutes(d, platform, dir, Rec);
            }
            catch (Exception ex) { Rec("error", new { what = ex.GetType().Name, message = ex.Message.Split('\n')[0] }); failures++; }
            finally { Sessions.Close(d); Rec("done", new { ms = sw.ElapsedMilliseconds }); }
        }
        return failures == 0 ? 0 : 1;
    }

    static IWebElement? WaitFor(AppiumDriver d, PlatformKind p, string id, int seconds)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            try { var e = d.FindElements(Sessions.ById(p, id)); if (e.Count > 0) return e[0]; } catch (WebDriverException) { }
            Thread.Sleep(500);
        }
        return null;
    }

    static void Tap(AppiumDriver d, PlatformKind p, string id) =>
        (WaitFor(d, p, id, 10) ?? throw new InvalidOperationException($"{id} not found")).Click();

    /// <summary>One page source, then the candidate per-element reads for every id, each timed (V-1's raw data), then a
    /// screenshot.</summary>
    static void Snapshot(AppiumDriver d, PlatformKind p, bool minimal, string dir, string name, string[] ids, Action<string, object> rec)
    {
        var (attributes, w3c) = minimal ? Sessions.MinimalReads(p) : (Sessions.CandidateAttributes(p), true);
        var sw = Stopwatch.StartNew();
        File.WriteAllText(Path.Combine(dir, $"{name}.xml"), d.PageSource);
        var sourceMs = sw.ElapsedMilliseconds;
        var reads = new Dictionary<string, Dictionary<string, string?>>();
        var readMs = Stopwatch.StartNew();
        foreach (var id in attributes.Length == 0 && !w3c ? [] : ids)
        {
            var r = new Dictionary<string, string?>();
            IWebElement? e = null;
            try { var es = d.FindElements(Sessions.ById(p, id)); r["@count"] = es.Count.ToString(); e = es.Count > 0 ? es[0] : null; }
            catch (Exception ex) { r["@count"] = "!" + ex.GetType().Name; }
            if (e is not null)
            {
                foreach (var attr in attributes)
                {
                    try { r[attr] = e.GetAttribute(attr); } catch (Exception ex) { r[attr] = "!" + ex.GetType().Name; }
                }
                if (w3c)
                {
                    try { r["@selected"] = e.Selected.ToString(); } catch (Exception ex) { r["@selected"] = "!" + ex.GetType().Name; }
                }
                if (!minimal)
                {
                    try { r["@text"] = e.Text; } catch (Exception ex) { r["@text"] = "!" + ex.GetType().Name; }
                    try { r["@enabled"] = e.Enabled.ToString(); } catch (Exception ex) { r["@enabled"] = "!" + ex.GetType().Name; }
                    try { r["@displayed"] = e.Displayed.ToString(); } catch (Exception ex) { r["@displayed"] = "!" + ex.GetType().Name; }
                }
            }
            reads[id] = r;
        }
        File.WriteAllText(Path.Combine(dir, $"{name}.reads.json"), JsonSerializer.Serialize(reads, new JsonSerializerOptions { WriteIndented = true }));
        try { d.GetScreenshot().SaveAsFile(Path.Combine(dir, $"{name}.png")); } catch (Exception ex) { rec("screenshot-error", new { name, ex.Message }); }
        rec("snapshot", new { name, sourceMs, readMs = readMs.ElapsedMilliseconds, ids = ids.Length });
    }

    /// <summary>The D8 probe (spec 909 D8; impl-4f3's request): in the fixture's d8 variant, Clear + SendKeys "xyz" into the
    /// XAML, Reactor direct and Reactor Controls entries, in two orders (XAML first, XAML last), reading each entry right
    /// after typing; then focus moves to a neutral button and, after a pause, every entry's native value, the app's
    /// committed echo and the native editing-event log are read, with screenshots. Records only.</summary>
    static int D8(PlatformKind platform, Sessions.Target target, string outRoot, int repeat)
    {
        var orders = new Dictionary<string, string[]>
        {
            ["xaml-first"] = ["x", "rd", "rc"],
            ["xaml-last"] = ["rd", "rc", "x"],
        };
        var failures = 0;
        foreach (var rep in Enumerable.Range(1, repeat))
            foreach (var (order, cols) in orders)
            {
                var dir = Directory.CreateDirectory(Path.Combine(outRoot, "d8", $"r{rep:00}-{order}")).FullName;
                using var log = new StreamWriter(Path.Combine(dir, "d8.jsonl")) { AutoFlush = true };
                void Rec(string kind, object data) => log.WriteLine(JsonSerializer.Serialize(new { t = DateTime.UtcNow.ToString("O"), kind, data }));
                AppiumDriver? d = null;
                try
                {
                    d = Sessions.Create(platform, target, new Dictionary<string, string> { ["PARITY_VARIANT"] = "d8" });
                    d.Manage().Timeouts().ImplicitWait = TimeSpan.Zero;
                    if (WaitFor(d, platform, "d8_neutral", 90) is null) { Rec("error", new { what = "d8_neutral never appeared" }); failures++; continue; }
                    Thread.Sleep(1500);
                    string? Read(string id) { try { return WaitFor(d, platform, id, 5)?.Text; } catch (Exception ex) { return "!" + ex.GetType().Name; } }
                    foreach (var c in cols)
                    {
                        var e = WaitFor(d, platform, $"d8_{c}_entry", 10) ?? throw new InvalidOperationException($"d8_{c}_entry not found");
                        e.Click(); Thread.Sleep(300);
                        e.Clear(); Thread.Sleep(300);
                        e.SendKeys("xyz"); Thread.Sleep(500);
                        Rec("typed", new { column = c, entry = Read($"d8_{c}_entry"), echo = Read($"d8_{c}_echo") });
                        d.GetScreenshot().SaveAsFile(Path.Combine(dir, $"typed-{c}.png"));
                    }
                    Tap(d, platform, "d8_neutral");
                    Thread.Sleep(2000);
                    foreach (var c in new[] { "x", "rd", "rc" })
                        Rec("after-blur", new { column = c, entry = Read($"d8_{c}_entry"), echo = Read($"d8_{c}_echo") });
                    Rec("log", new { log = Read("d8_log") });
                    d.GetScreenshot().SaveAsFile(Path.Combine(dir, "after-blur.png"));
                    File.WriteAllText(Path.Combine(dir, "after-blur.xml"), d.PageSource);
                }
                catch (Exception ex) { Rec("error", new { what = ex.GetType().Name, message = ex.Message.Split('\n')[0] }); failures++; }
                finally { try { d?.Quit(); } catch { } }
            }
        return failures == 0 ? 0 : 1;
    }

    /// <summary>V-5's raw data: per launch and injection kind (a foreground change, a system alert from another process), the
    /// detector on the clean app (must report nothing) and after the injection (must report it).</summary>
    static int ForeignProbe(PlatformKind platform, Sessions.Target target, string outRoot, int repeat)
    {
        Sessions.HarnessLaunch = platform == PlatformKind.Windows; // the app's pid is the Windows detector's reference
        var dir = Directory.CreateDirectory(Path.Combine(outRoot, "foreign")).FullName;
        using var log = new StreamWriter(Path.Combine(dir, "foreign.jsonl")) { AutoFlush = true };
        void Rec(string kind, object data) => log.WriteLine(JsonSerializer.Serialize(new { t = DateTime.UtcNow.ToString("O"), kind, data }));
        var failures = 0;
        foreach (var (rep, injection) in Enumerable.Range(1, repeat).SelectMany(r => new[] { "foreground", "alert" }.Select(k => (r, k))))
        {
            AppiumDriver? d = null;
            try
            {
                d = Sessions.Create(platform, target, new Dictionary<string, string> { ["PARITY_VARIANT"] = "xaml" }, maximize: true);
                d.Manage().Timeouts().ImplicitWait = TimeSpan.Zero;
                if (WaitFor(d, platform, "fx_flip", 90) is null) { Rec("error", new { rep, what = "fx_flip never appeared" }); failures++; continue; }
                Thread.Sleep(1500);
                var pid = Sessions.LaunchedPid(d);
                var clean = Foreign.Detect(d, platform, target.BundleId, target.Udid, pid);
                var injected = Foreign.Inject(platform, injection, target.Udid);
                Thread.Sleep(4000);
                var detected = Foreign.Detect(d, platform, target.BundleId, target.Udid, pid);
                try { d.GetScreenshot().SaveAsFile(Path.Combine(dir, $"r{rep:00}-{injection}.png")); } catch { }
                Rec("probe", new { rep, injection, clean, detected, injectedOutput = injected.Length > 200 ? injected[..200] : injected });
            }
            catch (Exception ex) { Rec("error", new { rep, injection, what = ex.GetType().Name, message = ex.Message.Split('\n')[0] }); failures++; }
            finally { Foreign.Clear(platform, target.Udid); Sessions.Close(d); }
        }
        return failures == 0 ? 0 : 1;
    }

    /// <summary>V-7/V-8's raw data: the entry focused, ten captures 150 ms apart (the caret blinks at ~530 ms); on Windows a
    /// second series with the blink stopped at the source. premises-analyze measures the varying region.</summary>
    static int CaretProbe(PlatformKind platform, Sessions.Target target, string outRoot, int repeat, string[] variants)
    {
        var failures = 0;
        foreach (var (rep, variant) in Enumerable.Range(1, repeat).SelectMany(r => variants.Select(v => (r, v))))
        {
            var dir = Directory.CreateDirectory(Path.Combine(outRoot, "caret", $"r{rep:00}", variant)).FullName;
            using var log = new StreamWriter(Path.Combine(dir, "caret.jsonl")) { AutoFlush = true };
            void Rec(string kind, object data) => log.WriteLine(JsonSerializer.Serialize(new { t = DateTime.UtcNow.ToString("O"), kind, data }));
            AppiumDriver? d = null;
            uint? previous = null;
            try
            {
                d = Sessions.Create(platform, target, new Dictionary<string, string> { ["PARITY_VARIANT"] = variant }, maximize: true);
                d.Manage().Timeouts().ImplicitWait = TimeSpan.Zero;
                var entry = WaitFor(d, platform, "fx_entry", 90) ?? throw new InvalidOperationException("fx_entry not found");
                Thread.Sleep(1500);
                d.GetScreenshot().SaveAsFile(Path.Combine(dir, "unfocused.png"));
                entry.Click();
                Thread.Sleep(1500);
                Rec("rect", new { entry.Location.X, entry.Location.Y, entry.Size.Width, entry.Size.Height });
                void Series(string name)
                {
                    for (int i = 0; i < 10; i++) { d.GetScreenshot().SaveAsFile(Path.Combine(dir, $"{name}-{i:00}.png")); Thread.Sleep(150); }
                }
                Series("blink");
                if (platform == PlatformKind.MacCatalyst)
                {
                    // V-7's Mac sub-premise (rev 2.5): EndFocus by Escape, else Tab, must end editing with the caret gone.
                    try { Sessions.MacKey(d, Sessions.MacEscape); Rec("key", new { key = "escape" }); }
                    catch (Exception ex) { Rec("key-error", new { key = "escape", ex.Message }); }
                    Thread.Sleep(1000);
                    Series("ended-escape");
                    entry.Click(); Thread.Sleep(1500);
                    try { Sessions.MacKey(d, Sessions.MacTab); Rec("key", new { key = "tab" }); }
                    catch (Exception ex) { Rec("key-error", new { key = "tab", ex.Message }); }
                    Thread.Sleep(1000);
                    Series("ended-tab");
                }
                if (platform == PlatformKind.Android)
                {
                    // V-7's Android sub-premise (rev 3.0, S3): which EndFocus route ends editing with the caret gone. Each
                    // route starts from the entry focused again; premises-analyze compares each series to the unfocused one.
                    void Route(string name, Action act)
                    {
                        entry.Click(); Thread.Sleep(1500);
                        try { act(); Rec("route", new { name }); }
                        catch (Exception ex) { Rec("route-error", new { name, ex.Message }); }
                        Thread.Sleep(1000);
                        Series($"ended-{name}");
                    }
                    Route("tap", () => (WaitFor(d, platform, "fx_status", 10) ?? throw new InvalidOperationException("fx_status not found")).Click());
                    Route("hide", () => d.ExecuteScript("mobile: hideKeyboard"));
                    Route("tap-hide", () => { (WaitFor(d, platform, "fx_status", 10) ?? throw new InvalidOperationException("fx_status not found")).Click(); d.ExecuteScript("mobile: hideKeyboard"); });
                }
                if (platform == PlatformKind.Windows)
                {
                    previous = Caret.StopBlinking();
                    Rec("blink-stopped", new { previous, now = Caret.Current() });
                    // The first measurement (run 49185120734) stopped it mid-session and the caret kept blinking: relaunch
                    // with it stopped, in case WinUI reads the blink time at startup.
                    try { d.Quit(); } catch { }
                    d = Sessions.Create(platform, target, new Dictionary<string, string> { ["PARITY_VARIANT"] = variant }, maximize: true);
                    d.Manage().Timeouts().ImplicitWait = TimeSpan.Zero;
                    entry = WaitFor(d, platform, "fx_entry", 90) ?? throw new InvalidOperationException("fx_entry not found");
                    Thread.Sleep(1500);
                    entry.Click();
                    Thread.Sleep(1500);
                    Series("steady");
                }
            }
            catch (Exception ex) { Rec("error", new { what = ex.GetType().Name, message = ex.Message.Split('\n')[0] }); failures++; }
            finally { Caret.Restore(previous); try { d?.Quit(); } catch { } }
        }
        return failures == 0 ? 0 : 1;
    }

    /// <summary>V-15's raw data: per launch and variant, the Fields page in light, after switching the host to dark, and
    /// after switching back; premises-analyze diffs them (dark must differ, light twice must not). The host is left
    /// light.</summary>
    static int Theme(PlatformKind platform, Sessions.Target target, string outRoot, int repeat, string[] variants)
    {
        var failures = 0;
        foreach (var (rep, variant) in Enumerable.Range(1, repeat).SelectMany(r => variants.Select(v => (r, v))))
        {
            var dir = Directory.CreateDirectory(Path.Combine(outRoot, "theme", $"r{rep:00}", variant)).FullName;
            using var log = new StreamWriter(Path.Combine(dir, "theme.jsonl")) { AutoFlush = true };
            void Rec(string kind, object data) => log.WriteLine(JsonSerializer.Serialize(new { t = DateTime.UtcNow.ToString("O"), kind, data }));
            AppiumDriver? d = null;
            try
            {
                Rec("set", new { theme = "light", result = Themes.Set(platform, Parity.Theme.Light, target.Udid).ToString() });
                d = Sessions.Create(platform, target, new Dictionary<string, string> { ["PARITY_VARIANT"] = variant }, maximize: true);
                d.Manage().Timeouts().ImplicitWait = TimeSpan.Zero;
                if (WaitFor(d, platform, "fx_flip", 90) is null) { Rec("error", new { what = "fx_flip never appeared" }); failures++; continue; }
                Thread.Sleep(2000);
                d.GetScreenshot().SaveAsFile(Path.Combine(dir, "light.png"));
                foreach (var (name, theme) in new[] { ("dark", Parity.Theme.Dark), ("light2", Parity.Theme.Light) })
                {
                    Rec("set", new { theme = name, result = Themes.Set(platform, theme, target.Udid).ToString() });
                    Thread.Sleep(3000);
                    d.GetScreenshot().SaveAsFile(Path.Combine(dir, $"{name}.png"));
                }
            }
            catch (Exception ex) { Rec("error", new { what = ex.GetType().Name, message = ex.Message.Split('\n')[0] }); failures++; }
            finally { try { d?.Quit(); } catch { } Themes.Set(platform, Parity.Theme.Light, target.Udid); }
        }
        return failures == 0 ? 0 : 1;
    }

    /// <summary>V-3's raw data (spec 909 PI4–PI5): the list's source after scrolling well past the recycle window (40 items,
    /// about a dozen visible) and after scrolling back to the top. premises-analyze checks every visible item's id against
    /// its text, uniqueness, and that the top set returns.</summary>
    static void ListRecycling(AppiumDriver d, PlatformKind p, string dir, Action<string, object> rec)
    {
        void Scroll(bool down, int times)
        {
            var list = WaitFor(d, p, "fx_list", 10) ?? throw new InvalidOperationException("fx_list not found");
            for (int i = 0; i < times; i++)
            {
                try
                {
                    switch (p)
                    {
                        case PlatformKind.Ios:
                            d.ExecuteScript("mobile: swipe", new Dictionary<string, object> { ["elementId"] = ElementId(list), ["direction"] = down ? "up" : "down" });
                            break;
                        case PlatformKind.Android:
                            d.ExecuteScript("mobile: scrollGesture", new Dictionary<string, object> { ["elementId"] = ElementId(list), ["direction"] = down ? "down" : "up", ["percent"] = 1.0 });
                            break;
                        case PlatformKind.MacCatalyst:
                            d.ExecuteScript("macos: scroll", new Dictionary<string, object> { ["elementId"] = ElementId(list), ["deltaX"] = 0, ["deltaY"] = down ? -120 : 120 });
                            break;
                        default:
                            new OpenQA.Selenium.Interactions.Actions(d).ScrollFromOrigin(new OpenQA.Selenium.Interactions.WheelInputDevice.ScrollOrigin { Element = list }, 0, down ? 600 : -600).Perform();
                            break;
                    }
                }
                catch (Exception ex) { rec("scroll-error", new { down, i, what = ex.GetType().Name, message = ex.Message.Split('\n')[0] }); return; }
                Thread.Sleep(400);
            }
        }
        var sw = Stopwatch.StartNew();
        Scroll(down: true, times: 8);
        Thread.Sleep(800);
        File.WriteAllText(Path.Combine(dir, "list_end.xml"), d.PageSource);
        try { d.GetScreenshot().SaveAsFile(Path.Combine(dir, "list_end.png")); } catch { }
        Scroll(down: false, times: 10);
        Thread.Sleep(800);
        File.WriteAllText(Path.Combine(dir, "list_top.xml"), d.PageSource);
        try { d.GetScreenshot().SaveAsFile(Path.Combine(dir, "list_top.png")); } catch { }
        // Mac Catalyst once left a visible recycled item out of the tree right after scrolling back: read again later.
        Thread.Sleep(3000);
        File.WriteAllText(Path.Combine(dir, "list_top_late.xml"), d.PageSource);
        rec("list", new { ms = sw.ElapsedMilliseconds });
    }

    /// <summary>V-4's two routes (spec 909 PI2): one predicate lookup for the page's ids, and WDA's JSON source. Run on iOS
    /// and, for comparison, on Mac Catalyst (Mac2 is also XCTest-based).</summary>
    static void IdentityRoutes(AppiumDriver d, PlatformKind p, string dir, Action<string, object> rec)
    {
        if (p is not (PlatformKind.Ios or PlatformKind.MacCatalyst)) return;
        var predicate = "identifier IN {'fx_genuine', 'fx_sole', 'fx_page_identity'}";
        try
        {
            var es = d.FindElements(MobileBy.IosNSPredicate(predicate));
            var found = es.Select(e => new { name = Safe(() => e.GetAttribute("name")), label = Safe(() => e.GetAttribute("label")), identifier = Safe(() => e.GetAttribute("identifier")), type = Safe(() => e.GetAttribute(p == PlatformKind.Ios ? "type" : "elementType")) }).ToList();
            rec("route1", new { predicate, count = es.Count, found });
        }
        catch (Exception ex) { rec("route1", new { predicate, error = ex.Message.Split('\n')[0] }); }
        try
        {
            var byName = d.FindElements(MobileBy.AccessibilityId("fx_sole"));
            rec("accessibility-id-fx_sole", new { count = byName.Count, labels = byName.Select(e => Safe(() => e.GetAttribute("label"))).ToList() });
        }
        catch (Exception ex) { rec("accessibility-id-fx_sole", new { error = ex.Message.Split('\n')[0] }); }
        if (p == PlatformKind.Ios)
        {
            try
            {
                var json = d.ExecuteScript("mobile: source", new Dictionary<string, object> { ["format"] = "json" });
                File.WriteAllText(Path.Combine(dir, "identity.source.json"), json is string s ? s : JsonSerializer.Serialize(json));
                rec("route2", new { saved = true });
            }
            catch (Exception ex) { rec("route2", new { error = ex.Message.Split('\n')[0] }); }
        }
    }

    // Selenium 4.50 keeps an element's W3C id internal; the drivers' extension commands take it as `elementId`.
    static string ElementId(IWebElement e) =>
        (string)(typeof(WebElement).GetProperty("Id", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.GetValue(e)
            ?? throw new InvalidOperationException("WebElement.Id not found"));

    static string? Safe(Func<string?> f) { try { return f(); } catch (Exception ex) { return "!" + ex.GetType().Name; } }
}
