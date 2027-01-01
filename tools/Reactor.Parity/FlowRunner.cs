using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>Runs a built flow against one app on one device (spec 909 PF2–PF7) and records every checkpoint's capture.
/// A step the platform can't perform is a note in the result, never silent (PF3).</summary>
public sealed class FlowRunner(AppiumDriver d, PlatformKind p, ManifestFile manifest, ObservabilityMatrix matrix, string appPackage, string dir)
{
    public sealed record Result(string Flow, IReadOnlyList<Observer.Capture> Captures, IReadOnlyList<string> Notes, IReadOnlyList<string> FailedExpectations, string? Error);

    public TimeSpan SettleBound { get; init; } = TimeSpan.FromSeconds(10);

    public Result Run(string flow, IReadOnlyList<Step> steps)
    {
        var captures = new List<Observer.Capture>();
        var notes = new List<string>();
        var failed = new List<string>();
        try
        {
            foreach (var step in steps)
            {
                switch (step)
                {
                    case LaunchStep: break; // the session launched the app (PF6)
                    case TapStep t: _pagesBefore = Pages(); Find(t.Id).Click(); break;
                    case WaitForPageStep: notes.AddRange(WaitForPage()); break;
                    case TypeStep t: Find(t.Id).SendKeys(t.Text); break;
                    case ClearStep c: Find(c.Id).Clear(); break;
                    case WaitForStep w: Find(w.Id, 30); break;
                    case EndFocusStep when p == PlatformKind.MacCatalyst: Sessions.MacKey(d, Sessions.MacEscape); Thread.Sleep(300); break;
                    case EndFocusStep e: Find(e.NeutralId).Click(); break;
                    case BackStep when p is PlatformKind.Android or PlatformKind.Ios: d.Navigate().Back(); break;
                    case TabStep t: _pagesBefore = Pages(); TabItem(t.Title).Click(); break;
                    case FlyoutStep fl: _pagesBefore = Pages(); FlyoutItem(fl).Click(); break;
                    case BackStep when p is PlatformKind.Windows: Find("NavigationViewBackButton").Click(); break;
                    // UIKit's navigation-bar back button has the identifier BackButton; Mac2 has no W3C back.
                    case BackStep when p is PlatformKind.MacCatalyst: Find("BackButton").Click(); break;
                    case ExpectStep x:
                    {
                        var actual = ReadField(x.Id, x.Expectation.Field);
                        if (actual != x.Expectation.Value) failed.Add($"{x.Id}.{x.Expectation.Field}: expected '{x.Expectation.Value}', got '{actual ?? "∅"}'");
                        break;
                    }
                    case CheckpointStep c:
                    {
                        var masks = Array.Empty<PixelRect>(); // declared masks come with differences.md (PX5)
                        var settle = Settle.Wait(new Settle.Probe(ManifestDigest, Screenshot, t => Thread.Sleep(t), Elapsed), masks, SettleBound);
                        if (!settle.Settled) notes.Add($"{c.Name}: unsettled ({settle.Phase}, {settle.Took.TotalSeconds:0.0} s)");
                        captures.Add(Observer.Observe(d, p, c.Name, manifest, matrix, appPackage, dir));
                        break;
                    }
                    default: notes.Add($"{step.GetType().Name[..^4]} is not supported on {p} yet (PF3)"); break;
                }
            }
            return new(flow, captures, notes, failed, null);
        }
        catch (Exception ex)
        {
            return new(flow, captures, notes, failed, $"{ex.GetType().Name}: {ex.Message.Split('\n')[0]}");
        }
    }

    readonly Stopwatch _clock = Stopwatch.StartNew();
    TimeSpan Elapsed() => _clock.Elapsed;

    string? _pagesBefore;

    string Pages() => manifest.PagesPresent(SourceParser.Parse(p, d.PageSource, appPackage)).Value ?? "";

    IEnumerable<string> WaitForPage(int seconds = 30)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        string now;
        while ((now = Pages()).Length == 0 || now == _pagesBefore)
        {
            if (DateTime.UtcNow > until)
            {
                yield return now.Length == 0 ? $"no manifest page shown within {seconds} s" : $"pages unchanged ({now}) after {seconds} s";
                break;
            }
            Thread.Sleep(250);
        }
        _pagesBefore = null;
    }

    IWebElement FlyoutItem(FlyoutStep fl)
    {
        if (fl.Id is not null && d.FindElements(Sessions.ById(p, fl.Id)) is { Count: 1 } byId) return byId[0];
        if (p == PlatformKind.Windows && d.FindElements(Sessions.ById(p, "navItem")) is var items && items.Count > fl.Index) return items[fl.Index];
        throw new NoSuchElementException($"no flyout item {fl.Index}{(fl.Id is null ? "" : $" ('{fl.Id}')")} on {p}");
    }

    IWebElement TabItem(string title)
    {
        if (p == PlatformKind.Windows)
            return d.FindElements(Sessions.ById(p, NavChrome.WindowsTabItemId)).FirstOrDefault(e => e.GetAttribute("Name") == title)
                ?? throw new NoSuchElementException($"no tab item '{title}'");
        var xpath = p == PlatformKind.Android
            ? $"//*[contains(@resource-id,'navigationlayout_bottomtabs') or contains(@resource-id,'navigationlayout_toptabs')]//*[@content-desc='{title}']"
            : $"//XCUIElementTypeTabBar//XCUIElementTypeButton[@label='{title}']";
        var found = d.FindElements(By.XPath(xpath));
        return found.Count > 0 ? found[0] : throw new NoSuchElementException($"no tab item '{title}'");
    }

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
