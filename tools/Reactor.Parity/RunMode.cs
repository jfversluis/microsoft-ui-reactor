using System.Reflection;
using System.Text.Json;

namespace Microsoft.UI.Reactor.Parity;

/// <summary>`run` (spec 909 PH1, PF4–PF7, §11): every flow against the original, then against the port, each from a fresh
/// session; each checkpoint compared by the exact oracles over the manifest ids and by pixels; the report written.
/// ParityFixture runs as two variants of one app (<c>--original-variant</c>, <c>--port-variant</c>).</summary>
public static class RunMode
{
    public static int Run(Args a)
    {
        List<string> notesPrefix = [];
        var platform = Sessions.ParsePlatform(a.Get("platform"));
        Sessions.HarnessLaunch = a.Optional("harness-launch") is not null;
        var outRoot = Directory.CreateDirectory(a.Get("out")).FullName;
        var server = new Uri(a.Get("server", "http://127.0.0.1:4723"));
        var flowsAssembly = Assembly.LoadFrom(Path.GetFullPath(a.Get("flows")));
        var fixtureFlows = FlowDiscovery.IsParityFixture(flowsAssembly);
        var bundle = LaunchConfig.Bundle(a.Optional("bundle"), fixtureFlows, platform);
        Sessions.Target T(string app) => new(server, app, bundle, a.Optional("udid"), a.Optional("wdaurl"),
            a.Optional("wdaport") is { } p ? int.Parse(p) : null, int.Parse(a.Get("systemport", "8221")));
        var originalApp = a.Get("original");
        Foreign.DeviceUdid = a.Optional("udid");
        // ParityFixture against another of its variants is a renderer comparison, not PC5: named apart in the report
        var appName = a.Optional("app-name") ?? (a.Optional("original-variant") is { } ov0 && a.Optional("port-variant") is { } pv0 && ov0 != pv0 ? $"fixture-{pv0}" : "fixture");
        var portApp = a.Get("port", originalApp);
        IReadOnlyDictionary<string, string> originalEnv = a.Optional("original-variant") is { } ov ? new Dictionary<string, string> { ["PARITY_VARIANT"] = ov } : new Dictionary<string, string>();
        IReadOnlyDictionary<string, string> portEnv = a.Optional("port-variant") is { } pv ? new Dictionary<string, string> { ["PARITY_VARIANT"] = pv } : new Dictionary<string, string>();
        // V-12 (1): the clock fixture, identical for both apps (PF8), recomputed per launch (rev 3.6): iOS and Mac Catalyst
        // take the zone through the launch environment, Android and Windows on the device, restored after the run.
        var clock = new DeviceClock.PerLaunch(platform, a.Optional("clock-hour"), a.Optional("udid"));
        // ParityFixture's negative controls are selected at launch (rev 2.7): the port is the original with one mutant.
        if (a.Optional("port-mutant") is { } pm) portEnv = new Dictionary<string, string>(portEnv) { ["PARITY_MUTANT"] = pm };
        var manifest = LoadManifest(a.Get("manifest"));
        var matrix = a.Optional("observability") is { } o ? ObservabilityMatrix.Load(File.ReadAllText(o)) : ObservabilityMatrix.Empty;
        // K1 (rev 3.3): thresholds come only from calibration (§4), looked up by this run's own capture profile in a
        // thresholds book (`--thresholds-book`); `--pixels measure` records the tol-0 numbers without judging them; a bare
        // `--thresholds` file is unversioned. The mode and the source go into the header; only `judged` is gate evidence.
        Thresholds? thresholds = null;
        var pixelMode = PixelMode.Off;
        IReadOnlyDictionary<string, ThresholdsEntry>? book = null;
        if (a.Optional("pixels") == "measure") { thresholds = new Thresholds(0, double.MaxValue, int.MaxValue, double.MaxValue); pixelMode = PixelMode.Measure; }
        else if (a.Optional("thresholds-book") is { } bookPath) { book = ThresholdsBook.Load(File.ReadAllText(bookPath)); pixelMode = PixelMode.Uncalibrated; }
        else if (a.Optional("thresholds") is { } th) { thresholds = JsonSerializer.Deserialize<Thresholds>(File.ReadAllText(th), ReportWriter.Json)!; pixelMode = PixelMode.Unversioned; }
        var (fpHard, fpSoft) = DeviceFingerprint.Collect(platform, a.Optional("udid"), a.Get("maui-version", "unknown"));
        var idiom = Enum.Parse<Idiom>(a.Get("idiom", platform is PlatformKind.Windows or PlatformKind.MacCatalyst ? "Desktop" : "Phone"), ignoreCase: true);
        // §5.3: a negative control runs with the other oracles ablated (--oracles text,state,…); pixels only when named.
        var enabled = a.Optional("oracles") is { } os
            ? os.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(o => Enum.Parse<Oracle>(o, ignoreCase: true)).ToHashSet()
            : Enum.GetValues<Oracle>().ToHashSet();
        if (!enabled.Contains(Oracle.Pixels)) { thresholds = null; book = null; pixelMode = PixelMode.Off; }
        // the run's profile from its first capture (PX7); with a book, the thresholds calibrated for exactly it (G4: resolved
        // from the original's first capture, before the port's first retry decision)
        var pixels = new RunPixels(pixelMode, thresholds, book, (w, h) => ProfileBuilder.Build(fpHard, fpSoft, w, h,
            ThemeControl.Controlled(platform) ? "light" : "system", GateChecks.ConfigurationOf(originalApp)));
        var known = a.Optional("known-missing") is { } kmPath ? KnownMissing.Load(File.ReadAllText(kmPath)) : [];
        var skipsPath = a.Get("skips", "parity/skip-inventory.json");
        var skipInventory = File.Exists(skipsPath) ? GateChecks.LoadSkips(File.ReadAllText(skipsPath)) : [];
        var flows = FlowDiscovery.Discover(flowsAssembly);
        var sentinels = FlowDiscovery.ThemeSentinels(flowsAssembly);
        var only = a.Optional("flow");

        // PX2, unless --no-status-bar (PC-sb's control: the clock must then make pixels fail across a minute boundary).
        var statusBar = a.Optional("no-status-bar") is null;
        if (statusBar) notesPrefix = StatusBar.Normalize(platform, a.Optional("udid")).ToList();
        var checkpoints = new List<CheckpointReport>();
        var coverage = new List<CoverageEntry>();
        var notes = new List<string>();
        // what the run measured (sentinel readings, their regions, the launch checks): evidence, never a sign of trouble —
        // a control's verdict reads "notes" as an unclean run (rev 3.10)
        var evidence = new List<string>();
        var failures = new List<FlowFailure>();
        var retries = new List<RetryRecord>();
        void Fail(string flow, string side, string kind, string detail) => failures.Add(new(appName, platform.ToString(), flow, side, kind, detail));
        // rev 3.5: a flow restricted to other platforms is a skipped flow — a failure unless the skip inventory names it
        // (step "Flow") with an approver, like a skipped step; then it's listed under coverage
        foreach (var f in FlowDiscovery.NotRunOn(flows, only, platform.ToString()))
            failures.Add(FlowDiscovery.SkippedFlow(appName, platform.ToString(), f));
        // rev 3.7, 3.8: the theme oracle — the sentinels the profile's calibration validated at a checkpoint are obligated
        // there (a missing reading fails, on either side); without a calibrated profile every declared sentinel is, at the
        // floor (noted). A post-switch checkpoint with nothing obligated is named theme-invariant coverage, for each side.
        var sentinelApp = appName.StartsWith("fixture", StringComparison.Ordinal) ? "fixture" : appName;
        IReadOnlyDictionary<string, double> Obligations(string checkpoint) => pixels.Entry is { } e
            ? e.Obligations(sentinelApp, checkpoint)
            : sentinels.ToDictionary(id => id, _ => ThemeSentinels.Floor, StringComparer.Ordinal);
        IReadOnlyList<string> ThemeFailures(FlowRunner.Result r) =>
            ThemeSentinels.Judge(r.ThemeReadings, r.SentinelMisses, r.PostSwitch, Obligations).Failures;
        IEnumerable<FlowFailure> ThemeVerdict(string flow, string side, FlowRunner.Result r)
        {
            var v = ThemeSentinels.Judge(r.ThemeReadings, r.SentinelMisses, r.PostSwitch, Obligations);
            // the readings themselves, for the report (the sentinels' evidence)
            foreach (var x in r.ThemeReadings) evidence.Add($"{x.Checkpoint} ({side}): sentinel {x.Sentinel} {x.Before.Median:0}→{x.After.Median:0} (uniform {x.Before.Uniform:P0}/{x.After.Uniform:P0})");
            foreach (var m in r.SentinelMisses) notes.Add($"{m.Checkpoint} ({side}): sentinel {m.Sentinel} not read: {m.Reason}");
            foreach (var g in r.SentinelRegions.Distinct()) evidence.Add($"{flow} ({side}) {(g.StartsWith(LaunchConfig.Id, StringComparison.Ordinal) ? "launch check" : "sentinel region")}: {g}");
            foreach (var cp in v.Invariant)
                coverage.Add(new(platform.ToString(), $"{cp} ({side})", CoverageKind.Uncovered, "theme-invariant: no theme sentinel validated at this checkpoint (rev 3.7, 3.8)"));
            if (side == "original" && r.PostSwitch.Count > 0 && pixels.Entry is null) notes.Add($"{flow}: theme sentinels judged at the floor ({ThemeSentinels.Floor}) at every post-switch checkpoint: no calibrated profile");
            return v.Failures.Select(f => new FlowFailure(appName, platform.ToString(), flow, side, side == "original" ? "flow-defect" : "expectation", $"theme: {f}"));
        }
        foreach (var (name, build) in FlowDiscovery.Select(flows, only, platform.ToString()))
        {
            var steps = build(new FlowBuilder(idiom));
            FlowRunner.Result Side(string side, string app, IReadOnlyDictionary<string, string> launchEnv)
            {
                IReadOnlyDictionary<string, string> env;
                // rev 3.7: the clock fixture before every launch (and relaunch, below); a bucket it can't keep fails the side
                try { env = clock.Before(launchEnv); }
                catch (ClockException ex) { return new(name, [], [], [], $"ClockException: {ex.Message}") { SetupFailure = "clock" }; }
                var dir = Path.Combine(outRoot, name, side);
                // PR1 (rev 3.2, J4): light before every launch, applied and read back, so no theme carries over
                try { DeviceTheme.EnsureLaunchTheme(platform, a.Optional("udid")); }
                catch (ThemeException ex) { return new(name, [], [], [], $"ThemeException: {ex.Message}") { SetupFailure = "theme" }; }
                OpenQA.Selenium.Appium.AppiumDriver d;
                try { d = Sessions.Create(platform, T(app), env, maximize: true); }
                catch (Exception ex) { return new(name, [], [], [], $"{ex.GetType().Name}: session: {ex.Message.Split('\n')[0]}") { SetupFailure = "session" }; }
                var runner = new FlowRunner(d, platform, manifest, matrix, bundle, dir)
                {
                    LaunchEnv = env, ThemeSentinelIds = sentinels, CheckClock = clock.Check, FixtureFlows = fixtureFlows,
                    PrepareLaunch = () => clock.Before(launchEnv),
                    NewSession = old => Sessions.Recreate(old, platform, T(app), clock.Before(launchEnv)),
                };
                try
                {
                    d.Manage().Timeouts().ImplicitWait = TimeSpan.Zero;
                    return runner.Run(name, steps);
                }
                finally { Sessions.Close(runner.Driver); }
            }
            // PK4 (rev 3.1 H3, rev 3.2 J2): only an allowlisted foreign window at an observation is retried, at most twice,
            // with the app still alive, and only when no assertion was observed in the attempt: no failed expectation, no
            // unsettled capture and — on the port — every enabled oracle, pixels included, passing on the captures it
            // completed. Each retry is a ledger record in the report (PK5).
            FlowRunner.Result Retried(string side, string app, IReadOnlyDictionary<string, string> env, Func<FlowRunner.Result, bool> oraclesFail)
            {
                for (var attempt = 0; ; attempt++)
                {
                    var r = Side(side, app, env);
                    // rev 3.8 (P3): the sentinel verdict is part of the assertion state before any retry decision
                    var sentinelFailures = ThemeFailures(r);
                    // rev 3.8 (P5): a clock failure is retried like infrastructure, never over an observed assertion
                    if (r.SetupFailure == "clock")
                    {
                        if (!FlowEvaluation.MayRetryClock(attempt, r.Outcome, oraclesFail(r), sentinelFailures)) return r;
                        retries.Add(new($"{name}/{side}", "clock-bucket", attempt + 1, r.Error ?? ""));
                        notes.Add($"{name}/{side}: retried after the clock left its bucket: {r.Error}");
                        continue;
                    }
                    if (r.Error is not { } e || !e.StartsWith(nameof(ForeignWindowException), StringComparison.Ordinal)) return r;
                    var c = Taxonomy.Classify(new ErrorEvent(e, Phase.Observe, e.Contains("dialog in UserNotificationCenter", StringComparison.Ordinal) ? "UserNotificationCenter" : null),
                        new AppState(r.AppAlive == true, false));
                    if (!FlowEvaluation.MayRetry(c, attempt, r.Outcome, oraclesFail(r), sentinelFailures)) return r;
                    retries.Add(new($"{name}/{side}", c.Signature?.Name ?? c.Reason, attempt + 1, e));
                    notes.Add($"{name}/{side}: retried after infrastructure ({c.Reason}): {e}");
                }
            }
            var original = Retried("original", originalApp, originalEnv, _ => false);
            if (original.Captures.FirstOrDefault() is { } first) { var img = RgbaImage.Load(first.Screenshot); pixels.Resolve(img.Width, img.Height); }
            // PF7: the original must run clean — a failure there is a flow defect, before any comparison (J1: structured);
            // rev 3.7: so must its theme switches, judged on the sentinels
            var originalFailures = FlowEvaluation.SideFailures(appName, platform.ToString(), name, "original", original.Outcome)
                .Concat(ThemeVerdict(name, "original", original)).ToList();
            failures.AddRange(originalFailures);
            if (originalFailures.Any(f => f.Kind != "skipped-step"))
            {
                notes.Add($"{name}: flow defect on the original: {string.Join("; ", originalFailures.Select(f => f.Detail))}");
                // what the runner saw (e.g. why a checkpoint didn't settle) is the defect's evidence
                notes.AddRange(original.Notes.Select(n => $"{name}/original: {n}"));
                continue;
            }
            ObservationComparer.Result Cmp(Observer.Capture oc, Observer.Capture pc) =>
                ObservationComparer.Compare(oc.Observation, pc.Observation, manifest.Comparable(oc.Observation, pc.Observation), enabled);
            bool OraclesFail(FlowRunner.Result r) => FlowEvaluation.AnyOracleFails(
                r.Captures.Select(pc => (pc, oc: original.Captures.FirstOrDefault(oc => oc.Observation.Checkpoint == pc.Observation.Checkpoint)))
                    .Where(x => x.oc is not null)
                    .Select(x => new CapturePair(x.oc!.Observation, x.pc.Observation, () => RgbaImage.Load(x.oc.Screenshot), () => RgbaImage.Load(x.pc.Screenshot))),
                manifest, enabled, cp => pixels.For(sentinelApp, $"{name}/{cp}").At, platform.ToString(), known);
            var port = Retried("port", portApp, portEnv, OraclesFail);
            if (port.Error is not null) notes.Add($"{name}: port: {port.Error}");
            // J1: every port failure is structured — an intermediate failed expectation fails the flow even when every
            // checkpoint afterwards matches
            failures.AddRange(FlowEvaluation.SideFailures(appName, platform.ToString(), name, "port", port.Outcome));
            failures.AddRange(ThemeVerdict(name, "port", port));
            notes.AddRange(original.Notes.Select(n => $"{name}/original: {n}"));
            notes.AddRange(port.Notes.Select(n => $"{name}/port: {n}"));
            foreach (var oc in original.Captures)
            {
                var pc = port.Captures.FirstOrDefault(c => c.Observation.Checkpoint == oc.Observation.Checkpoint);
                if (pc is null) { notes.Add($"{name}/{oc.Observation.Checkpoint}: not reached on the port"); Fail(name, "port", "not-reached", oc.Observation.Checkpoint); continue; }
                var cmp = Cmp(oc, pc);
                // PI3a: known missing ids are reported, not failed; an entry the port now satisfies is stale and fails.
                var km = KnownMissing.Apply(cmp.Differences, platform.ToString(), known,
                    pc.Observation.Elements.Keys.Concat((pc.Observation.Nav.Pages.Value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
                        .Concat((pc.Observation.Nav.Tabs.Value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)).ToList());
                foreach (var k in km.Used) coverage.Add(new(platform.ToString(), k.Id, CoverageKind.ApprovedRecord, $"known missing id: {k.Reason}; pending {k.Pending}"));
                foreach (var k in km.Stale) { notes.Add($"{name}/{oc.Observation.Checkpoint}: known-missing entry '{k.Id}' is stale (the port declares it)"); Fail(name, "port", "stale-known-missing", k.Id); }
                var oracles = Enum.GetValues<Oracle>().Where(x => x != Oracle.Pixels && enabled.Contains(x))
                    .Select(x => new OracleRow(x, !km.Remaining.Any(d => d.Oracle == x), km.Remaining.Where(d => d.Oracle == x).ToList())).ToList();
                coverage.AddRange(cmp.Coverage.Select(g => new CoverageEntry(platform.ToString(), $"{g.Subject}.{g.Field}", CoverageKind.NotObserved, $"{name}/{oc.Observation.Checkpoint}")));
                // rev 3.11: the checkpoint's own tolerance; an unstable checkpoint's pixels are its named loss, not compared
                var (judge, pixelLoss) = pixels.For(sentinelApp, $"{name}/{oc.Observation.Checkpoint}");
                if (pixelLoss is not null)
                    coverage.Add(new(platform.ToString(), pixelLoss, CoverageKind.Uncovered, "pixels: an unstable checkpoint on this profile (§4.2); its other oracles compared"));
                PixelEvidence? px = null;
                if (judge is not null)
                {
                    var oi = RgbaImage.Load(oc.Screenshot);
                    var pi = RgbaImage.Load(pc.Screenshot);
                    var diff = PixelDiff.Diff(oi, pi, judge.Tol);
                    var diffPath = Path.Combine(outRoot, name, $"{oc.Observation.Checkpoint}.diff.png");
                    DiffImage.Render(oi, pi, judge.Tol).SavePng(diffPath);
                    static string Rel(string root, string f) => Path.GetRelativePath(root, f).Replace('\\', '/'); // portable (rev 3.11)
                    px = new(Rel(outRoot, oc.Screenshot), Rel(outRoot, pc.Screenshot), Rel(outRoot, diffPath), diff, judge, PixelDiff.Judge(diff, judge));
                }
                var unsettled = port.Unsettled.Contains(oc.Observation.Checkpoint);
                checkpoints.Add(new CheckpointReport(appName, platform.ToString(), name, oc.Observation.Checkpoint, oracles, px)
                {
                    Reached = port.Diverged != oc.Observation.Checkpoint,
                    Unsettled = unsettled,
                });
            }
        }
        // rev 3.11 (R310-1): every teardown step first — PR1's launch theme (J4), the status bar, the clock zone — then
        // the verdict, so a teardown that fails fails the cell and the exit code
        var (cellStatus, exit) = RunVerdict.Finish(failures, appName, platform.ToString(), checkpoints.Select(c => c.Passed), skipInventory,
        [
            new("theme", () => DeviceTheme.EnsureLaunchTheme(platform, a.Optional("udid"))),
            new("status-bar", () => { if (statusBar) StatusBar.Release(platform, a.Optional("udid")); }),
            new("clock", clock.Restore),
        ]);
        var failed = cellStatus == CellStatus.Failed;
        // an inventoried, approved skip is coverage, not a failure (rev 3.2): it doesn't fail the cell
        foreach (var f in failures)
            if (GateChecks.Inventoried(f, skipInventory) is { } inv)
                coverage.Add(new(platform.ToString(), $"{f.Flow}: {inv.Step}", CoverageKind.SkippedStep, $"{inv.Reason} (approved by {inv.ApprovedBy})"));
        notesPrefix.AddRange(clock.Notes);
        var report = new Report(
            new(Environment.GetEnvironmentVariable("GITHUB_SHA") ?? "local", Environment.GetEnvironmentVariable("GITHUB_RUN_ID"), DateTimeOffset.UtcNow,
                pixels.Profile?.HardHash ?? "unknown", pixels.Entry?.CalibrationRun, new Dictionary<string, string> { ["original"] = $"{originalApp} {string.Join(",", originalEnv.Values)}", ["port"] = $"{portApp} {string.Join(",", portEnv.Values)}" },
                new Dictionary<string, string> { ["platform"] = platform.ToString(), ["configuration"] = GateChecks.ConfigurationOf(originalApp), ["portConfiguration"] = GateChecks.ConfigurationOf(portApp), ["theme"] = DeviceTheme.Fingerprint(platform), ["pixels"] = pixels.Mode, ["thresholdsProfile"] = pixels.Entry?.Profile ?? "",
                    // rev 3.6: what the calibrated tolerance absorbs, and the pixel controls' margins at it
                    ["tolAbsorbs"] = pixels.Entry is { } te ? (te.Absorbed.Count == 0 ? "nothing" : string.Join("; ", te.Absorbed.Select(x => $"{x.Checkpoint} {x.Pixels} px at Δ{x.MaxDelta} (tol {x.Tol})"))) : "",
                    // rev 3.11: the profile's unstable checkpoints, each a named pixel loss (the gate needs each approved)
                    ["pixelLosses"] = pixels.Entry is { } tu ? string.Join("; ", tu.Unstable.Select(u => $"{ThresholdsEntry.LossId(tu.Profile, u.Checkpoint)} ({u.Pixels} px, Δ{u.MaxDelta})")) : "",
                    ["controlMargins"] = pixels.Entry is { } tm ? string.Join("; ", tm.Controls.Select(c => $"{c.App}/{c.Name} {(c.Caught ? "" : "NOT ")}caught {c.Detail}")) : "",
                    ["thresholdsSource"] = a.Optional("thresholds-book") ?? a.Optional("thresholds") ?? (pixels.Mode == PixelMode.Measure ? "measure" : ""),
                    // rev 3.12 (PA2c): both patches' hashes and the named baseline changes, in every report
                    ["originalPatch"] = PatchHash(Path.Combine("parity", "apps", appName, "original.patch")),
                    ["baselinePatch"] = PatchHash(Path.Combine("parity", "apps", appName, "baseline.patch")),
                    ["baselineChanges"] = File.Exists(Path.Combine("parity", "apps", appName, "app.json"))
                        ? string.Join("; ", AppJson.Load(File.ReadAllText(Path.Combine("parity", "apps", appName, "app.json"))).Baseline.Select(b => $"{b.Id} ({b.Kind}: {b.Reason}; {b.Issue})")) : "",
                    ["profileFields"] = pixels.Profile is null ? "" : string.Join("; ", pixels.Profile.Hard.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key}={k.Value}")), ["portMutant"] = a.Optional("port-mutant") ?? "", ["portApp"] = portApp, ["winInput"] = platform == PlatformKind.Windows ? Environment.GetEnvironmentVariable("PARITY_WIN_INPUT") ?? "mouse" : "n/a", ["notes"] = string.Join(" | ", notes), ["evidence"] = string.Join(" | ", evidence), ["statusBar"] = statusBar ? string.Join(" | ", notesPrefix) : "not normalized (--no-status-bar)" }),
            [new(appName, platform.ToString(), cellStatus)],
            coverage.GroupBy(c => (c.Platform, c.Subject, c.Kind))
                .Select(g => new CoverageEntry(g.Key.Platform, g.Key.Subject, g.Key.Kind, $"{g.Count()} checkpoint(s), e.g. {g.First().Detail}"))
                .OrderBy(c => c.Subject, StringComparer.Ordinal).ToList(), checkpoints, [], retries) { FlowFailures = failures };
        ReportWriter.Write(report, outRoot);
        foreach (var n in notes) Console.Error.WriteLine(n);
        foreach (var n in evidence) Console.Error.WriteLine(n);
        // every structured failure in the log too (run 53224664399: Calculator iOS exited 1 with 8/8 checkpoints passed and
        // its artifact lost, so nothing said why)
        foreach (var f in failures) Console.Error.WriteLine($"flow failure: {f.Flow}/{f.Side}: {f.Kind}: {f.Detail}");
        Console.WriteLine($"{(failed ? "FAILED" : "passed")}: {checkpoints.Count(c => c.Passed)}/{checkpoints.Count} checkpoints; report in {outRoot}");
        return exit;
    }

    /// <summary>A patch file's SHA-256 (hex), or "none" when the app has no such patch.</summary>
    static string PatchHash(string path) => File.Exists(path)
        ? Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))) : "none";

    public static ManifestFile LoadManifest(string path) => ManifestFile.Parse(File.ReadAllText(path));
}
