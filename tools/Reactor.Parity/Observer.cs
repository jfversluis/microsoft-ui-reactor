using System.Diagnostics;
using System.Text.Json;
using OpenQA.Selenium;
using OpenQA.Selenium.Appium;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>Observes a checkpoint on a device (spec 909 PO1, PI1–PI3): one page source; on iOS, WDA's JSON source for
/// identifier authenticity (V-4 route 2); the supplementary reads the observability matrix asks for, scoped to the
/// manifest ids present; and the screenshot. Writes the raw evidence beside the observation.</summary>
/// <summary>A foreign window at an observation (PK3): an infrastructure error when PK1's allowlist names it, else an assertion.</summary>
public sealed class ForeignWindowException(string message) : Exception(message);

public static class Observer
{
    public sealed record Capture(Observation Observation, IReadOnlyList<string> Impostors, long SourceMs, long ReadMs, string Screenshot)
    {
        /// <summary>The theme the flow had set when this was captured (<c>light</c>/<c>dark</c> where controlled, else
        /// <c>system</c>); PO10a's records are scoped by it.</summary>
        public string Theme { get; init; } = "system";

        /// <summary>The page source saved beside the screenshot.</summary>
        public string Source => Path.ChangeExtension(Screenshot, ".xml");
    }

    public static Capture Observe(AppiumDriver d, PlatformKind p, string checkpoint, ManifestFile manifestFile,
        ObservabilityMatrix matrix, string appPackage, string dir)
    {
        Directory.CreateDirectory(dir);
        // PR3/PK3 (V-5): a foreign window is checked before the source and again after the screenshot, so nothing that
        // appeared in between slips into the evidence; either sighting makes the checkpoint an error, never a comparison.
        var foreignBefore = Foreign.Detect(d, p, appPackage, Foreign.DeviceUdid, Sessions.AppPid(d));
        var sw = Stopwatch.StartNew();
        var xml = d.PageSource;
        File.WriteAllText(Path.Combine(dir, $"{checkpoint}.xml"), xml);
        IReadOnlySet<string>? authentic = null;
        if (p == PlatformKind.Ios)
        {
            var json = d.ExecuteScript("mobile: source", new Dictionary<string, object> { ["format"] = "json" });
            var text = json as string ?? JsonSerializer.Serialize(json);
            File.WriteAllText(Path.Combine(dir, $"{checkpoint}.source.json"), text);
            // bound keys are compared sanitized (PI4.1): a raw identifier is authentic under its sanitized name too
            authentic = IosIdentity.AuthenticIds(text).Keys.SelectMany(id => new[] { id, manifestFile.NormalizeBound(id) }).ToHashSet(StringComparer.Ordinal);
        }
        var sourceMs = sw.ElapsedMilliseconds;

        var nodes = manifestFile.NameSlots(p, SourceParser.Parse(p, xml, appPackage));
        var manifestIds = manifestFile.RecordIds(nodes);
        var manifest = manifestIds.ToHashSet(StringComparer.Ordinal);
        var supplementary = new Dictionary<string, IReadOnlyDictionary<Field, string?>>(StringComparer.Ordinal);
        sw.Restart();
        foreach (var n in nodes.Where(n => n.Id is not null && manifest.Contains(n.Id)))
        {
            if (manifestFile.IsSlot(n.Id!)) continue; // a slot has no id of its own to read by
            var reads = matrix.Reads(p, n.NativeRole).ToList();
            if (reads.Count == 0 || supplementary.ContainsKey(n.Id!)) continue;
            var values = new Dictionary<Field, string?>();
            try
            {
                var es = d.FindElements(Sessions.ById(p, n.Id!));
                if (es.Count == 1)
                    foreach (var c in reads)
                        values[c.Field] = c.Route == Route.W3cSelected ? es[0].Selected.ToString() : es[0].GetAttribute(c.Attribute!);
            }
            catch (WebDriverException) { }
            supplementary[n.Id!] = values;
        }
        // PO4's tab on Windows: SelectionItem.IsSelected isn't in the source, so one find over the tab items (V-10).
        string? selectedTab = null;
        if (p == PlatformKind.Windows && NavChrome.WindowsHasTabs(xml))
        {
            try
            {
                var items = d.FindElements(Sessions.ById(p, NavChrome.WindowsTabItemId))
                    .Select(e => (Name: e.GetAttribute("Name"), Selected: e.GetAttribute("SelectionItem.IsSelected"))).ToList();
                // PO3: tabs with none selected is a read that didn't work, never an empty tab (5-1: "" on every Nav checkpoint)
                selectedTab = items.FirstOrDefault(i => string.Equals(i.Selected, "true", StringComparison.OrdinalIgnoreCase)).Name
                    ?? "!read-missing: " + string.Join(",", items.Select(i => $"{i.Name}={i.Selected ?? "null"}"));
            }
            catch (WebDriverException) { selectedTab = null; }
        }
        var readMs = sw.ElapsedMilliseconds;

        var (elements, ambiguous, impostors) = SourceParser.Records(p, nodes, manifestIds, matrix, authentic, supplementary);
        var shot = Path.Combine(dir, $"{checkpoint}.png");
        WindowsCapture.Crop? crop = null;
        if (p == PlatformKind.Windows && (crop = WindowsCapture.ClientCrop(xml)) is not null)
        {
            // PX1: the client area below the caption row; the raw window capture is kept beside it.
            var raw = d.GetScreenshot();
            raw.SaveAsFile(Path.Combine(dir, $"{checkpoint}.raw.png"));
            var image = RgbaImage.FromPng(raw.AsByteArray);
            var r = crop.Client;
            var within = new PixelRect(r.X, r.Y, Math.Min(r.W, image.Width - r.X), Math.Min(r.H, image.Height - r.Y));
            image.Crop(within).SavePng(shot);
        }
        else if (p == PlatformKind.MacCatalyst && MacWindow(d) is { } window)
        {
            // PX1: the app window's element screenshot (S6), so the menu bar and its clock stay out.
            ((ITakesScreenshot)window).GetScreenshot().SaveAsFile(shot);
        }
        else d.GetScreenshot().SaveAsFile(shot);
        var foreignAfter = Foreign.Detect(d, p, appPackage, Foreign.DeviceUdid, Sessions.AppPid(d));
        var chrome = NavChrome.Read(p, xml, selectedTab);
        var nav = new NavSignature(manifestFile.PagesPresent(nodes, authentic), chrome.Title, chrome.Back, chrome.Tab, chrome.Modal)
        {
            Tabs = manifestFile.TabIdsPresent(nodes, authentic),
        };
        var obs = new Observation(checkpoint, nav, manifestFile.FocusedId(p, nodes), elements, ambiguous);
        File.WriteAllText(Path.Combine(dir, $"{checkpoint}.observation.json"), JsonSerializer.Serialize(new
        {
            checkpoint,
            navigation = nav.Parts().ToDictionary(n => n.Name, n => n.Value.ToString()),
            focused = obs.FocusedId.ToString(),
            elements = elements.ToDictionary(e => e.Key, e => e.Value.Values.ToDictionary(v => v.Key.ToString(), v => v.Value.IsObserved ? v.Value.Value : "<not observed>")),
            ambiguous,
            impostors,
            sourceMs,
            readMs,
            windowsClientCrop = crop?.Client,
            foreignBefore,
            foreignAfter,
        }, new JsonSerializerOptions { WriteIndented = true }));
        if ((foreignBefore ?? foreignAfter) is { } foreign)
            throw new ForeignWindowException($"{checkpoint}: foreign window {(foreignBefore is null ? "after" : "before")} the observation: {foreign}");
        return new(obs, impostors, sourceMs, readMs, shot);
    }

    internal static IWebElement? MacWindow(AppiumDriver d)
    {
        // Selenium turns By.ClassName into a CSS selector, which Mac2 rejects (5-1, run 49200932607): use a predicate.
        try { return d.FindElements(MobileBy.IosNSPredicate("elementType == 4")).FirstOrDefault(); }
        catch (WebDriverException) { return null; }
    }
}
