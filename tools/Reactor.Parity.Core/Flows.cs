using System.Reflection;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>Marks a flow method (spec 909 PF1): <c>public static void Name(FlowBuilder f)</c>.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FlowAttribute(string name) : Attribute
{
    public string Name { get; } = name;

    /// <summary>A control's diagnostic flow (§4.1: the looping animation, the sole-fallback page, injected windows): never
    /// in the calibration corpus, and run only when named.</summary>
    public bool Diagnostic { get; init; }

    /// <summary>The platforms the flow runs on, comma-separated (rev 3.4: a theme flow runs only where the harness controls
    /// the theme); null is every platform. Elsewhere it is reported as a coverage record, never silently dropped.</summary>
    public string? Platforms { get; init; }
}

public enum Idiom { Phone, Tablet, Desktop }

public enum Theme { Light, Dark }

public enum Orientation { Portrait, Landscape }

public enum SwipeDirection { Up, Down, Left, Right }

/// <summary>An expectation on one element (PF7), checked on the original first.</summary>
public sealed record Expectation(Field Field, string Value);

public static class Expectations
{
    public static Expectation Text(string value) => new(Field.Text, value);
    public static Expectation Value(string value) => new(Field.Value, value);
    public static Expectation Enabled(bool on) => new(Field.Enabled, on ? "true" : "false");
    public static Expectation Checked(bool on) => new(Field.Checked, on ? "true" : "false");
    public static Expectation Selected(bool on) => new(Field.Selected, on ? "true" : "false");
}

/// <summary>A step of a flow (PF3). Every target is an AutomationId (PF2); an item is its PI4 identity.</summary>
public abstract record Step;
public sealed record LaunchStep : Step;
public sealed record TapStep(string Id) : Step;
public sealed record LongPressStep(string Id) : Step;
public sealed record TypeStep(string Id, string Text) : Step;
public sealed record ClearStep(string Id) : Step;
public sealed record SwipeStep(string Id, SwipeDirection Direction) : Step;
public sealed record ScrollToStep(string ContainerId, string ItemId) : Step;
public sealed record BackStep : Step;
/// <summary>PF2 (rev 3.0, S2): a tap on the platform's own tab or Shell-tab item by its title — chrome, like Back, where MAUI
/// doesn't carry the Tab's AutomationId onto the native item (Android's bottom navigation, run 53176329519). Exactly one
/// item must carry the title: none or several fails the step.</summary>
public sealed record TabStep(string Title) : Step;
/// <summary>PF2 (rev 3.0, S2): a Shell flyout item, by its template's <paramref name="ItemId"/> where the platform exposes it
/// (it must then be unique), else the platform's own <paramref name="Index"/>-th item (Windows' NavigationViewItems expose
/// neither their template nor their title, run 53185450139); either way the step **fails unless <paramref name="PageId"/>
/// becomes the validated current page** (as <see cref="WaitForPageStep"/>), so a wrong index can't pass silently.</summary>
public sealed record FlyoutStep(int Index, string ItemId, string PageId) : Step;
public sealed record EndFocusStep(string NeutralId) : Step;
public sealed record SetThemeStep(Theme Theme) : Step;
public sealed record RotateStep(Orientation Orientation) : Step;
public sealed record ResizeStep(int Width, int Height) : Step;
public sealed record AnswerSystemPromptStep(string Kind, string Choice) : Step;
public sealed record WaitForStep(string Id) : Step;
/// <summary>PF2 (rev 3.0, S2): waits until the **validated current page** (the navigation oracle's <c>pages</c>: content
/// page ids outside the tab bar, label fallbacks rejected) is <paramref name="PageId"/>, or — without one — until it is
/// non-empty and differs from the one before the last navigating step. A timeout **fails the step** (PF3); the flow's next
/// checkpoint is then captured as it stands, so a navigation mutant still meets the navigation oracle.</summary>
public sealed record WaitForPageStep(string? PageId = null) : Step;
public sealed record ExpectStep(string Id, Expectation Expectation) : Step;
public sealed record CheckpointStep(string Name, IReadOnlyList<string> Masks) : Step;

/// <summary>Builds a flow's steps (PF1–PF4). A flow is data: the same steps run against both apps on every platform; an
/// idiom branch is resolved when the flow is built for a device, identically for both apps (PF4).</summary>
public sealed class FlowBuilder
{
    readonly List<Step> _steps = [];
    readonly HashSet<string> _checkpoints = new(StringComparer.Ordinal);

    public FlowBuilder(Idiom idiom) => Idiom = idiom;

    public Idiom Idiom { get; }

    public IReadOnlyList<Step> Steps => _steps;

    FlowBuilder Add(Step s) { _steps.Add(s); return this; }

    static string Id(string id) => string.IsNullOrWhiteSpace(id) ? throw new ArgumentException("A step addresses an element by its AutomationId (PF2).") : id;

    public FlowBuilder Launch() => _steps.Count == 0 ? Add(new LaunchStep()) : throw new InvalidOperationException("Launch is a flow's first step (PF6).");
    public FlowBuilder Tap(string id) => Add(new TapStep(Id(id)));
    public FlowBuilder LongPress(string id) => Add(new LongPressStep(Id(id)));
    public FlowBuilder Type(string id, string text) => Add(new TypeStep(Id(id), text));
    public FlowBuilder Clear(string id) => Add(new ClearStep(Id(id)));
    public FlowBuilder Swipe(string id, SwipeDirection direction) => Add(new SwipeStep(Id(id), direction));
    public FlowBuilder ScrollTo(string containerId, string itemId) => Add(new ScrollToStep(Id(containerId), Id(itemId)));
    public FlowBuilder Back() => Add(new BackStep());
    public FlowBuilder Flyout(int index, string itemId, string pageId) => Add(new FlyoutStep(index, Id(itemId), Id(pageId)));
    public FlowBuilder Tab(string title) => title.Contains('\'') ? throw new ArgumentException("a tab title with a quote", nameof(title)) : Add(new TabStep(title));
    public FlowBuilder EndFocus(string neutralId) => Add(new EndFocusStep(Id(neutralId)));
    public FlowBuilder SetTheme(Theme theme) => Add(new SetThemeStep(theme));
    public FlowBuilder Rotate(Orientation orientation) => Add(new RotateStep(orientation));
    public FlowBuilder Resize(int width, int height) => Add(new ResizeStep(width, height));
    public FlowBuilder AnswerSystemPrompt(string kind, string choice) => Add(new AnswerSystemPromptStep(kind, choice));
    public FlowBuilder WaitFor(string id) => Add(new WaitForStep(Id(id)));
    public FlowBuilder WaitForPage(string? pageId = null) => Add(new WaitForPageStep(pageId is null ? null : Id(pageId)));
    public FlowBuilder Expect(string id, Expectation expectation) => Add(new ExpectStep(Id(id), expectation));

    public FlowBuilder Checkpoint(string name, params string[] masks)
    {
        if (!_checkpoints.Add(name)) throw new InvalidOperationException($"Checkpoint '{name}' is declared twice; a checkpoint is observed exactly once (§9.3).");
        return Add(new CheckpointStep(name, masks));
    }

    public FlowBuilder On(Idiom idiom, Func<FlowBuilder, FlowBuilder> steps) => Idiom == idiom ? steps(this) : this;

    /// <summary>Validates the built flow: it starts with Launch and observes at least one checkpoint.</summary>
    public IReadOnlyList<Step> Build()
    {
        if (_steps.Count == 0 || _steps[0] is not LaunchStep) throw new InvalidOperationException("A flow starts with Launch (PF6).");
        if (!_steps.OfType<CheckpointStep>().Any()) throw new InvalidOperationException("A flow observes at least one checkpoint.");
        return _steps;
    }
}

/// <summary>The settle rule (PF5): the page source restricted to manifest ids and their observed fields stops changing for
/// two consecutive reads 250 ms apart, then two screenshots 250 ms apart are identical outside the masks, within a bound.</summary>
public static class Settle
{
    public sealed record Probe(Func<string> Source, Func<RgbaImage> Screenshot, Action<TimeSpan> Sleep, Func<TimeSpan> Elapsed);

    /// <param name="Changed">For an unsettled source: the digest lines that differed between the last two reads (before →
    /// after), so the report names what kept changing instead of only that something did.</param>
    public sealed record Result(bool Settled, string Phase, int SourceReads, int Screenshots, TimeSpan Took, string? Changed = null)
    {
        /// <summary>For unsettled pixels: the last two frames compared, for the report's evidence.</summary>
        public (RgbaImage A, RgbaImage B)? Frames { get; init; }
    }

    /// <summary>Where two frames differ: the count and the bounding box of the differing pixels.</summary>
    public static string Region(bool[] differing, int width, int count)
    {
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        for (var i = 0; i < differing.Length; i++)
        {
            if (!differing[i]) continue;
            int x = i % width, y = i / width;
            if (x < x0) x0 = x; if (y < y0) y0 = y; if (x > x1) x1 = x; if (y > y1) y1 = y;
        }
        return x1 < 0 ? "no differing pixels" : $"{count} px differ within {x1 - x0 + 1} x {y1 - y0 + 1} at {x0},{y0}";
    }

    static string Changes(string before, string after)
    {
        var a = before.Split('\n').ToHashSet(StringComparer.Ordinal);
        var b = after.Split('\n').ToHashSet(StringComparer.Ordinal);
        return string.Join(" ‖ ", a.Except(b).Take(3).Select(l => "- " + l).Concat(b.Except(a).Take(3).Select(l => "+ " + l)));
    }

    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

    /// <summary>Rev 3.11: Windows' screenshots are this far apart. WinUI's scroll indicator holds, then fades out seconds
    /// after a page appears, so two frames 250 ms apart matched mid-transient (run 53327281615: ParityFixture's list
    /// captured with the indicator shown, half-faded and gone across ten sessions).</summary>
    public static readonly TimeSpan WindowsQuiet = TimeSpan.FromSeconds(3);

    /// <param name="quiet">The gap between the two screenshots that must match (default <see cref="Interval"/>).</param>
    public static Result Wait(Probe p, IReadOnlyList<PixelRect> masks, TimeSpan bound, TimeSpan? quiet = null)
    {
        int reads = 0, shots = 0;
        var start = p.Elapsed();
        var last = p.Source(); reads++;
        string? changed = null;
        Result? pixels = null; // the last pixel comparison that differed, for the report when the bound runs out
        while (true)
        {
            // whichever kept changing last is reported: the source (its differing lines) or the pixels (where, and the frames)
            if (p.Elapsed() - start > bound) return changed is null && pixels is not null ? pixels with { Took = p.Elapsed() - start, SourceReads = reads, Screenshots = shots }
                : new(false, "source", reads, shots, p.Elapsed() - start, changed);
            p.Sleep(Interval);
            var next = p.Source(); reads++;
            if (next != last) { changed = Changes(last, next); last = next; pixels = null; continue; }
            var a = p.Screenshot(); shots++;
            p.Sleep(quiet ?? Interval);
            var b = p.Screenshot(); shots++;
            var d = PixelDiff.Diff(a, b, tol: 0, masks, out var differing);
            if (!d.SizeMismatch && d.DiffPixels == 0) return new(true, "settled", reads, shots, p.Elapsed() - start);
            changed = null;
            pixels = new(false, "pixels", reads, shots, p.Elapsed() - start, d.SizeMismatch ? "frame size changed" : Region(differing, a.Width, d.DiffPixels)) { Frames = (a, b) };
            if (p.Elapsed() - start > bound) return pixels;
            last = p.Source(); reads++;
        }
    }
}

public static class FlowDiscovery
{
    /// <summary>The flows of a compiled flow assembly (PF1): public static methods taking a FlowBuilder, marked [Flow].</summary>
    public static IReadOnlyList<DiscoveredFlow> Discover(Assembly assembly) =>
        assembly.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Select(m => (Method: m, Attr: m.GetCustomAttribute<FlowAttribute>()))
            .Where(x => x.Attr is not null && x.Method.GetParameters() is [{ ParameterType: var pt }] && pt == typeof(FlowBuilder))
            .Select(x => new DiscoveredFlow(x.Attr!.Name, x.Attr.Diagnostic, f => { x.Method.Invoke(null, [f]); return f.Build(); })
            {
                Platforms = x.Attr.Platforms?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            })
            .OrderBy(x => x.Name, StringComparer.Ordinal).ToList();

    /// <summary>Rev 3.7: the app's declared theme sentinels (<see cref="ThemeSentinelsAttribute"/> on its flows assembly).</summary>
    public static IReadOnlyList<string> ThemeSentinels(Assembly assembly) => assembly.GetCustomAttribute<ThemeSentinelsAttribute>()?.Ids ?? [];

    /// <summary>Rev 3.9: whether these are ParityFixture's flows.</summary>
    public static bool IsParityFixture(Assembly assembly) => assembly.GetCustomAttribute<ParityFixtureFlowsAttribute>() is not null;

    /// <summary>The flows a mode runs: the named one (diagnostic or not), else every non-diagnostic flow.</summary>
    public static IEnumerable<DiscoveredFlow> Select(IEnumerable<DiscoveredFlow> flows, string? only) =>
        only is null ? flows.Where(f => !f.Diagnostic) : flows.Where(f => f.Name == only);

    /// <summary>The selected flows that run on <paramref name="platform"/>.</summary>
    public static IEnumerable<DiscoveredFlow> Select(IEnumerable<DiscoveredFlow> flows, string? only, string platform) =>
        Select(flows, only).Where(f => f.RunsOn(platform));

    /// <summary>The selected flows that don't run on <paramref name="platform"/>: each is a coverage record in the report.</summary>
    public static IEnumerable<DiscoveredFlow> NotRunOn(IEnumerable<DiscoveredFlow> flows, string? only, string platform) =>
        Select(flows, only).Where(f => !f.RunsOn(platform));

    /// <summary>Rev 3.5: a flow not run on a platform is a skipped step named <c>Flow</c>, so it fails unless the skip
    /// inventory names it with an approver (<see cref="GateChecks.Inventoried"/>).</summary>
    public static FlowFailure SkippedFlow(string app, string platform, DiscoveredFlow f) =>
        new(app, platform, f.Name, "flow", "skipped-step", "-:Flow");
}

public sealed record DiscoveredFlow(string Name, bool Diagnostic, Func<FlowBuilder, IReadOnlyList<Step>> Build)
{
    public IReadOnlyList<string>? Platforms { get; init; }

    public bool RunsOn(string platform) => Platforms is null || Platforms.Contains(platform, StringComparer.OrdinalIgnoreCase);

    public void Deconstruct(out string name, out Func<FlowBuilder, IReadOnlyList<Step>> build) { name = Name; build = Build; }
}

public static class Steps
{
    /// <summary>K2: a step as a report names it, e.g. <c>3:WaitFor(fx_push)</c>.</summary>
    public static string Label(int index, Step step) => $"{index}:{step.GetType().Name[..^4]}" + step switch
    {
        TapStep t => $"({t.Id})",
        WaitForStep w => $"({w.Id})",
        TypeStep t => $"({t.Id})",
        ClearStep c => $"({c.Id})",
        ExpectStep x => $"({x.Id})",
        WaitForPageStep w => $"({w.PageId})",
        TabStep t => $"({t.Title})",
        FlyoutStep f => $"({f.ItemId})",
        EndFocusStep e => $"({e.NeutralId})",
        CheckpointStep c => $"({c.Name})",
        _ => "",
    };

}
