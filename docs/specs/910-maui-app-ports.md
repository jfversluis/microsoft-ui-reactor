# Spec 910: App ports, wave 1 (phase 6)

Phase 6 ports real .NET MAUI apps to Reactor and proves, with the phase-5 parity harness (spec 909), that each port
behaves and looks like its original on iOS, Android, Mac Catalyst and Windows, performs no worse, and is smaller and
easier to read. Wave 1 is spec 909 §10.4's four apps: **Calculator, WordPuzzle, DeveloperBalance and
WeatherTwentyOne**. This spec decides where ports live and how they reuse the originals, how a port is written, how
startup, memory and scrolling are compared (spec 909 §10.3 left that to phase 6), how code size and readability are
measured, what happens when a port exposes a renderer gap, each app's determinism inventory, and the order and PR
structure of the wave. It stacks on `maui/phase-05-parity` (spec 909 rev 3.11, `055bf0efc`) and rebases as it moves.

**Status: revision 0, the design (step 1). No port exists; nothing here is built until the design is approved.**
§2 is the characterization: each original built (Release, the fork's MAUI) and run on this Mac's Mac Catalyst and on
`emulator-5560` under the device lock, Calculator, WeatherTwentyOne and DeveloperBalance on the iPhone simulator too,
and Calculator, WeatherTwentyOne and DeveloperBalance on a hosted Windows runner, so the inventories (§7) and the
performance instruments (§5) are measured, not guessed. It found one blocker the owner must decide: DeveloperBalance's
original doesn't start on Android (D-8).

**How claims are marked.** **⟨Cn⟩** is a characterization row (§2); **⟨909 Xn⟩** cites spec 909; **⟨P6-n⟩** is a
premise the pilot must pass before what depends on it is built (§9).

| Decision | Topic | Where |
|---|---|---|
| D-1 | A port lives at spec 909's reserved `parity/apps/<app>/port/`, one MAUI project per app, built in this repository against `src/Reactor.Maui`; it **links** the original's non-UI sources, platform folder and identity assets from the pinned submodule — never copies them | §3 PL1–PL8 |
| D-2 | Porting conventions: one component per original page or view, state in hooks, the original's navigation shape kept (Shell stays Shell), services through `UseService`, resources as checked C# tokens, the direct registry | §4 PC1–PC13 |
| D-3 | Performance is compared like pixels: **paired, interleaved, calibrated against the original's own A/A noise**, per platform, on three measures — cold start, memory, scrolling — each from the platform's own instrument where one exists | §5 PP1–PP9 |
| D-4 | Code size and readability: a token-based SLOC count of UI code only, per a reviewed classification, plus structural measures (files per screen, bindings and converters, indirections) and a rubric the cross-model review scores | §6 LC1–LC5 |
| D-5 | A gap a port exposes is fixed in the renderer, on its own branch and PR, with a fixture that fails without the fix; the port records it as a *pending gap* (it fails until the fix lands) and never works around it | §8 PG1–PG6 |
| D-6 | Order: **Calculator (the pilot) → WeatherTwentyOne → DeveloperBalance → WordPuzzle**; one PR for the shared machinery, one per app stacked on it, gap PRs to the integration branch | §10 |
| D-7 | WordPuzzle needs three spec 909 amendments the owner decides now: a literal **seed seam** patch kind, **code-created repeated ids**, and an **elapsed-timer oracle** | §7.3, §11 |
| D-8 | **DeveloperBalance's original crashes at launch on Android** (Syncfusion's segmented control, with either MAUI version; measured, ⟨C2, C2a⟩): gated on iOS, Mac Catalyst and Windows, Android an approved skip until a pinned original runs there (recommended; the owner decides) | §7.4, §11 Q7 |

## 0. What changed and why

Revision 0. The orchestrator's assignment (phase 6, wave 1): design first (this spec), a two-family design review,
then the Calculator pilot through spec 909 §10.2's full path on four platforms.

## 1. The phase

### 1.1 Scope

- **In:** the port's project layout and build closure; porting conventions; the performance comparison (the
  harness's §10.3 hooks made real, a `perf` mode, its calibration and thresholds); the LOC and readability
  measure; the gap process; the determinism inventory and fixtures of each wave-1 app; the four ports, their flows
  (every screen, the main interactions, theme, rotation or resize, back navigation), their reports; the manual
  VoiceOver and TalkBack check per app (spec 909 PO9).
- **Out:** wave 2 (PointOfSale, BaristaNotes) and the eShop capstone; any change to an original beyond spec 909's
  patch rules (PA2) and the amendments §11 asks for; maui-devflow as evidence (spec 909 PH4).

### 1.2 Principles

1. **The original is the oracle** (909 §1.2), for behaviour, pixels and performance alike.
2. **Port the UI, keep the rest.** XAML, code-behind and view-model glue are replaced by Reactor components; models,
   data, services, platform integration code and assets are the original's own files, linked from the pinned
   submodule, so a difference can only come from the UI code and the renderer.
3. **A gap is the renderer's to fix** — with a fixture that fails without the fix — **never the app's to hide.**
4. **Measure, then judge against the original's own noise.** Every performance verdict is a paired comparison whose
   tolerance comes from running the original against itself, as pixels' thresholds do (909 §4).
5. **Readable is reviewed, not asserted.** Size is counted mechanically; readability is structural counts plus a
   rubric two model families score in the port's review.

## 2. Characterization

Each original built from a sparse checkout of the pinned submodule (`a04fa61c`) outside this repository (909 PA5),
Release, `-p:MauiVersion=11.0.0`, for Mac Catalyst (`maccatalyst-arm64`) and Android (`android-arm64`,
`EmbedAssembliesIntoApk`), Calculator and WeatherTwentyOne with their AutomationId patches, WordPuzzle and
DeveloperBalance unpatched. Each was launched on this Mac's Mac Catalyst and on `emulator-5560` (API 35
`Reactor_API_35_sync2`, animations off), and Calculator and WeatherTwentyOne on the iPhone simulator (`6B8971B9`,
iOS 27.2), under `BENCH_EXCLUSIVE`; Windows is a hosted probe (`windows-latest`, run `53325626686`). The scripts are on
the scratch branch `scratch/phase6-perf-probe` (`parity/characterization/phase6/`, never merged), the raw evidence in
`~/.cache/devruns/6/char/`, the journal in `~/.cache/devruns/6-progress.md`.

| Row | What | Finding |
|---|---|---|
| C1 | Builds | All four originals build Release for Mac Catalyst, Android and (Calculator, WeatherTwentyOne) the iOS simulator with the fork's MAUI 11.0.0, 0 errors, 132–485 s each at background priority (journal 16:47–17:32) |
| C2 | **DeveloperBalance crashes at launch on Android** | Release, MAUI 11.0.0, API 35: `NullReferenceException` in Syncfusion.Maui.Toolkit 1.0.12's `SfSegmentedControl` (`SegmentViewHelper.GetEffectiveFlowDirection`, from `InitializeSegment`/`OnItemsSourceChanged`) while `AppShell.InitializeComponent` runs inside `App.CreateWindow`; the process dies before its first frame (`am start` reports no `TotalTime`; logcat `char/android-developerbalance/logcat-1.txt`). On Mac Catalyst the same original runs. ⟨C2a⟩ attributes it |
| C2a | DeveloperBalance's Android crash, attributed | **The same crash, at the same frame, with the original's own pinned MAUI 11.0.20** and with MAUI 11.0.0 untrimmed (`PublishTrimmed=false`, `AndroidLinkMode=None`) (journal 20:13–20:14): neither the fork's MAUI pin nor trimming causes it; it is Syncfusion.Maui.Toolkit 1.0.12's segmented control on Android under MAUI 11. **The same original runs on the iOS simulator** (alive after 12 s, the dashboard with `Saturday, Jan 2` and the seeded chart and projects, 265 MB) **and on Windows** (hosted, run `53344935661`: three launches, a window titled `DeveloperBalance`, 93–97 MB private) |
| C3 | What changes by itself (Mac Catalyst) | Each original launched fresh and captured 4 s, 9 s and 14 s after launch (`screencapture -l`, the window's own layer): Calculator 0 px between captures; WeatherTwentyOne, WordPuzzle and DeveloperBalance 24–355 px, **all with a channel delta of 1** and 39–62 % of them in the window's outer 24 px (the translucent window backdrop), none in content. No app content changes at rest on Mac Catalyst |
| C4 | What changes by itself (Android) | UI dumps and screenshots 5 s apart after launch: Calculator, WeatherTwentyOne and WordPuzzle identical (texts and pixels) |
| C5 | WeatherTwentyOne's clock on Android | The next-24-hours labels read `8 PM`, `9 PM`, … (`{0:h tt}`) and the daily labels `Sun`, `Mon`, … (`{0:ddd}`); no minutes anywhere — the hour and date class 909 V-12 (1) covers |
| C6 | WordPuzzle's timer on Android | `00:00:00` at launch; after *Randomize* (animations off, so the shuffle is instant) the label reads `00:00:05`, `00:00:11`, `00:00:17`, `00:00:23`, `00:00:31`, `00:00:38` at reads about 6–7 s apart: it ticks by the second and renders seconds. Each tile shows its letter and its index number (`1`…`15`), so both are per-tile text |
| C7 | Cold start, Android (`am start -W -S`, four launches, the first after install) | Calculator `TotalTime` 1,072 ms, then 301–366 ms; WeatherTwentyOne 520, then 413–433; WordPuzzle 458, then 357–397. **The first launch after install is 1.2–3.3× the rest** (PP4 discards it) |
| C8 | Cold start, Mac Catalyst (process to the first on-screen window, CGWindowList at 20 ms) | Calculator 741, then 649–676 ms; WeatherTwentyOne 1,051–1,084; WordPuzzle 1,638, then 724–766; DeveloperBalance 2,247, then 1,167–1,207 (the process appears 99–143 ms after `open`) |
| C9 | Cold start, Windows (hosted `windows-latest`, run `53325626686`, the harness-built original, six launches) | window handle, visible and uncloaked within 1–20 ms of each other; the first id through UI Automation: Calculator 1,684 ms, then 746–840 (median 800, spread 94 ms); WeatherTwentyOne 2,844, then 1,647–1,713 (spread 66 ms) |
| C10 | Cold start, iOS simulator | `simctl launch` returns in 257–340 ms (the spawn, not a frame) |
| C11 | `xctrace` *App Launch* | **Mac Catalyst: works** — the `life-cycle-period` table exports 19 launch phases of the app's process (system interface and static runtime initialization, UIKit and AppKit launching, …); **iOS simulator: records, but `life-cycle-period` is empty** (0 rows), so the launch's phases aren't available there |
| C12 | `xctrace` *Animation Hitches* | **Mac Catalyst: records** the `hitches`, `displayed-surfaces-per-second` and display tables (0 hitches at rest, 12 surface swaps in the first second); **iOS simulator: "Hitches is not supported on this platform"** |
| C13 | Windows frame statistics | PresentMon 2.3.0 on the app's process id records **no frames** for either app, idle or during a wheel scroll (no output file; run `53325626686`): WinUI 3's compositor presents aren't attributed to the app's process this way |
| C14 | Memory | Android TOTAL PSS: Calculator 88.3 MB, WeatherTwentyOne 111.7 MB, WordPuzzle 88.0 MB; Mac Catalyst `phys_footprint`: 42, 70, 78 and 243 MB (DeveloperBalance); iOS simulator: Calculator 82 MB, WeatherTwentyOne 231 MB; Windows private bytes over six launches: Calculator 46.9–48.9 MB, WeatherTwentyOne 86.6–90.3 MB (±2 %) |
| C15 | Scrolling | Android `gfxinfo` across two swipes: WeatherTwentyOne 55 frames, 18 % janky, p50 26 ms, p90 36 ms, p99 48 ms (the emulator renders with SwiftShader, so absolute frame times are the host's, not a phone's); Calculator and WordPuzzle render 0 frames (nothing scrolls). Windows, the process's CPU over 40 wheel steps: Calculator 109 ms (no scroll surface), WeatherTwentyOne 531 ms |
| C16 | Accessibility from a script on this Mac | `osascript` has no assistive access here (error −1719), so a local accessibility dump of a Mac Catalyst app needs the harness's Mac2 route; window geometry and captures come from CoreGraphics (`tools/wininfo`) |

## 3. Where ports live (PL)

- **PL1. Layout.** A port is `parity/apps/<app>/port/<Original>.Port.csproj` with its sources beside it (909 §10.1
  reserves `port/`). `parity/apps/<app>/` already holds the app's `app.json`, patch, manifest, flows, mutants and
  `differences.md`; phase 6 adds `port/`, `loc.json` (§6) and `gaps.md` (§8). Ports are not samples: they exist to be
  compared, they reference the pinned original, and they are built only by the parity workflow, the port's own PR
  checks and the local tooling — never by `Reactor.Maui.slnx` (whose builds don't initialize submodules, 909 PA1).
- **PL2. The original's root.** The port project resolves the original through one property,
  `ParityOriginalRoot`, defaulting to the submodule (`parity/originals/maui-samples` under the repository's root) and set by CI to the
  sparse copy `parity/ci/fetch-original.sh` makes outside the repository (909 PA5). `ParityOriginalProject` (the
  original's project directory, from `app.json`'s `projectDir`) is derived from it. A missing original fails the
  build with one error naming both properties, never a silent empty glob.
- **PL3. Linked, never copied.** Every original file the port reuses is an MSBuild item pointing into
  `$(ParityOriginalProject)` with a `Link` path (`<Compile Include="$(ParityOriginalProject)Calculator.cs"
  Link="Original/Calculator.cs" />`), so the port compiles the pinned bytes and a submodule move (909 PA8) moves the
  port with it. What a port links is listed in `port/port.json` (`linked`: globs over the original's project) and is
  **exactly the non-UI set** of §3 PL4; a reviewer sees the list, and `port-check` (PL8) verifies it.
- **PL4. What is non-UI (linked) and what is UI (ported).** Linked: models, data access and repositories, services
  and their interfaces, seed data and raw assets, pure helpers, platform integration code (`Platforms/**`, PL5), and
  the identity and look assets (PL6). Ported: XAML pages, views and resource dictionaries, their code-behind, view
  models and page models (the MVVM glue: observable properties, commands, Shell navigation, toasts and alerts),
  converters, template selectors, behaviours, and `App`/`AppShell`/`MauiProgram`. **A file that mixes the two**
  (DeveloperBalance's `Category` holds a `Brush`, §7.4) is linked as is when it compiles in the port unchanged; the
  port never edits or forks an original file. A linked file must be **untouched by the AutomationId patch**
  (`port-check` fails otherwise): the port compiles the pristine original, the patch only ever touches UI files.
- **PL5. The original's platform folder.** The port sets `PlatformsProjectFolder` to
  `$(ParityOriginalProject)Platforms/` (MAUI's single-project property; each platform's `…ProjectFolder` derives from
  it), so it builds with the original's `AndroidManifest.xml`, `Info.plist`, `Entitlements.plist`,
  `Package.appxmanifest`, `app.manifest`, `MainActivity` (its `ConfigurationChanges` and theme attributes decide what a
  rotation does), `AppDelegate`, `Program` and the Windows `App.xaml` host — platform boilerplate, not UI. The port's
  `MauiProgram` is declared in the original's root namespace, so those entry points compile unchanged. Whether MAUI's
  globs and each platform SDK accept a folder outside the project directory is premise ⟨P6-1⟩; its fail branch is
  explicit links of the same files with the platform SDKs' own properties (`AndroidManifest`, `PartialAppManifest`,
  `CodesignEntitlements`, `AppxManifest`), still never copies.
- **PL6. One identity (909 PA4).** The port's `ApplicationId`, `ApplicationTitle`, `ApplicationDisplayVersion` and
  `ApplicationVersion` come from `app.json` and must equal the original csproj's (`port-check`); its `MauiIcon`,
  `MauiSplashScreen`, `MauiFont`, `MauiImage` and `MauiAsset` items are the original's items with the same metadata
  (`ForegroundFile`, `Color`, `BaseSize`, `Resize`, `LogicalName`), pointing at the original's files, so Resizetizer
  produces the same outputs; the window title (`Window.Title`) is the original's. The installed identities are
  recorded by the harness (909 PA4) and must be equal.
- **PL7. The same build.** The port builds with 909 PH6's SDK and workload, the original's `TargetFrameworks`,
  `SupportedOSPlatformVersion`s, RIDs and 909 PA5's build properties (`Release`, `EmbedAssembliesIntoApk`,
  `WindowsAppSDKSelfContained`, unpackaged). The original's other build properties (e.g. WeatherTwentyOne's
  `WindowsPackageType`, DeveloperBalance's trimmer roots) are mirrored from its csproj and checked by `port-check`.
  The original's `PackageReference`s are the port's too, at the same versions, plus `Microsoft.UI.Reactor.Maui` as a
  project reference; 909 PA5's check — the shared MAUI and Windows App SDK packages resolve to the same versions in
  both `project.assets.json` — applies to the port as it does to the original.
- **PL8. `port-check`** (a new harness mode, headless, run in the `headless` job): it reads `app.json`, the
  original's csproj and the port's, and fails on: an identity property or asset item that differs (PL6); a build
  property of PL7's list that differs; a package whose version differs, or a UI-toolkit package the original has and
  the port lacks (a toolkit it needs only for ported UI may be dropped, listed with a reason); a linked file outside
  `port.json`'s globs, a linked file the patch touches, or a copied original file (a file under `port/` whose bytes
  equal an original file's); a manifest id the port never declares (a static scan of `.AutomationId("…")`, page
  `AutomationId =` and bound-key formats, reported, the runtime check being 909 PI1's). Its tests are fixture
  projects that break each rule once.

## 4. Porting conventions (PC)

- **PC1. One component per page and per custom view.** The original's `MainPage.xaml` + `MainPage.xaml.cs` (+ its
  page model) become `MainPage.cs`, a `Component`; `Views/CurrentWidget.xaml` becomes `CurrentWidget.cs`. Names
  follow the original's so the comparison (§6) maps file to file. A repeated piece of markup the original wrote twice
  may become one function; a page never becomes several files unless the original's was.
- **PC2. State.** A code-behind field or an observable property that drives rendering is `UseState` (or `UseReducer`
  when several change together, as Calculator's entry state machine does); a field that doesn't render is `UseRef`.
  Derived values are computed in `Render` (or `UseMemo` when costly), never stored. Side effects on mount or on a key
  (a page model's `OnAppearing` load, a timer) are `UseEffect` with their cleanup. Thread-affine updates from a
  background task use `threadSafe: true`. Hooks follow Reactor's rules (no conditional hooks).
- **PC3. Page models become hooks over the linked data layer.** A page model's data calls (repositories, services)
  are called unchanged from the port's components or from a small app-level store the components reach through
  `UseService`; its MVVM mechanics (`ObservableObject`, `RelayCommand`, `INotifyPropertyChanged`, `IQueryAttributable`)
  are not ported — they are what Reactor replaces. Logic a page model computes for display (DeveloperBalance's chart
  data, §7.4) is re-expressed in the port next to the component that shows it; the harness is its oracle.
  **Data exception:** a view model that carries literal data (WeatherTwentyOne's `HomeViewModel`, 230 lines of
  forecast literals) is linked and read as data — its commands unused — rather than copied, so the two can't drift;
  it counts as linked (§6).
- **PC4. Navigation keeps the original's shape**, because the platform chrome is pixel-compared: an `AppShell` becomes
  Reactor's `Shell` with the same items, tab and flyout structure, behaviours, titles, icons and routes' pages; a
  `NavigationPage` stack becomes `NavigationStack`; modals stay modals. Shell routes with query parameters become
  typed route records; a back with a result (`..?refresh=true`) becomes app state the destination reads, then
  `GoBack()` (Reactor's documented pattern). Idiom-dependent shells (WeatherTwentyOne: tabs on phone, a flyout on
  desktop) branch on the same `DeviceInfo.Idiom` test in the port.
- **PC5. Services.** The port's `MauiProgram` registers the same linked services, with the same lifetimes and the same
  platform implementations, that the original registers (DI is setup, not UI); components get them with
  `UseService<T>()`. Pages and page models are not registered (they are ported). Everything else the original's
  `MauiProgram` does — fonts, handler mappings (DeveloperBalance's per-platform `CollectionView` handler choice), a
  toolkit's `Use…()`/`Configure…()` — is mirrored line for line, and the review checks it against the original.
- **PC6. Resources and styles as checked C# tokens.** A `Colors.xaml`/`Styles.xaml` resource dictionary becomes a
  static `Tokens` class (colours, brushes, sizes, thicknesses, font sizes and families by the original's key names)
  and `ElementStyles` for its implicit and keyed styles; `AppThemeBinding` becomes `AppThemeValue.Of(light, dark)`;
  `OnPlatform`/`OnIdiom` become the same branch in C#. A **token parity test** per app (headless, in
  `tests/Reactor.Parity.Tests`) parses the original's resource dictionaries and asserts that every key the port
  names resolves to the same value (a colour to the same RGBA, a thickness to the same four numbers), so a mistyped
  token fails before any device run. Keys the port doesn't use are listed, not failed.
- **PC7. Fonts, images and icons** are the original's files through PL6's items, referenced by the same aliases
  (`"OpenSansRegular"`) and file names (`"dotnet_bot.png"`); icon-font glyph classes (WeatherTwentyOne's
  `IconFont.cs`, DeveloperBalance's `FluentUI.cs`) are linked source.
- **PC8. The registry.** Ports run on the **direct registry** (`UseReactorDirectViews()` and
  `DirectHandlers.CreateRegistry()`), Reactor's recommended and fastest path: the gate compares it. The Controls
  registry is a launch switch of the same port (`PARITY_REGISTRY=controls`, as ParityFixture's variant) run by the
  nightly workflow as characterization; its differences are renderer findings (909 §11), not verdicts.
- **PC9. AutomationIds.** The port declares every manifest id (909 PI1) on the same page: `.AutomationId("…")` on
  views, `with { AutomationId = "…" }` on pages and roots, and template items through the same bound-key rule
  (909 PI4) with the same key and format. It declares no other id in the manifest's prefix.
- **PC10. Third-party controls** (DeveloperBalance's Syncfusion chart, shimmer, pull-to-refresh and segmented
  control; CommunityToolkit toasts) are hosted with `XamlHost` (typed props, `ErrorBoundary` around third-party
  content), configured as the original configures them, so the same native control draws the same thing. A toolkit
  the original uses only for MVVM or XAML conveniences (CommunityToolkit.Mvvm, event-to-command behaviours,
  `InvertedBoolConverter`) is dropped: Reactor replaces it.
- **PC11. Platform-specific UI code** the original keeps in `Platforms/` or behind `#if` (WeatherTwentyOne's tray and
  notifications, WordPuzzle's per-platform font multipliers) keeps its condition in the port; linked platform code
  (PL5) is reused as is.
- **PC12. No workarounds.** A port never compensates for the renderer: no extra margin where Reactor lays out
  differently, no `.Set(v => …)` reaching into a native view to fix what the renderer should, no element swapped for
  another that happens to look right. Where the port can't say what the original says, the renderer has a gap (§8).
  `.Set`, `XamlHost` and `.OnMount` stay legitimate for what the original itself does imperatively (PC10) or where
  Reactor's documented API is that route.

- **PC13. Bugs are behaviour.** The port reproduces what the original does, including its quirks (Calculator's
  `secondNumber == 0` test that re-reads the display, WeatherTwentyOne's wind widget that never starts on Android):
  the original is the oracle, and a port that "fixes" it fails parity. A quirk worth fixing is an upstream matter,
  listed as *pending approval*, never filed by the implementer.

## 5. Performance (PP)

Spec 909 §10.3's hooks become real: the harness records, per flow, **launch-to-first-id**, each step's latency, and
the platform's memory figure. Phase 6 adds a `perf` mode and three compared measures. The rules mirror pixels': the
instrument is the same for both apps, its noise is measured on the original against itself, and the verdict is
judged against that noise.

- **PP1. Cold start**, two readings per launch:
  1. *Launch-to-first-id* (all platforms): from the harness's launch command (after 909 PR1's reset, so a cold, fresh
     launch) to the first manifest id of the start page found, polled at a fixed interval (50 ms; Mac Catalyst's
     lookups cost 0.5–1.4 s ⟨909 K7⟩, so there the poll is the driver's own implicit wait and its resolution is
     recorded). It includes the driver's overhead, identically for both apps.
  2. *The platform's own start metric* where one exists, with no driver in the loop: **Android** `am start -W -S`
     `TotalTime` (to the first drawn frame of the launch activity) ⟨C7⟩; **Mac Catalyst** `xctrace` *App Launch*'s
     `life-cycle-period` phases (process start to the first frame) ⟨C11, P6-3⟩; **iOS simulator** none — its App Launch
     trace has no phases ⟨C11⟩ — so launch-to-first-id only; **Windows** the process's creation to its main window's
     handle, visibility and uncloaking (the launch-and-attach poll of 909 PR4, at 10 ms instead of 250 ms) and its first
     id through UI Automation ⟨C9, P6-4⟩.
- **PP2. Memory:** the app's resident footprint, read at two points of the main flow — **settled after launch** (the
  first checkpoint) and **at the flow's end** — by the platform's own figure: Android `dumpsys meminfo <pkg>` TOTAL PSS
  (and Java and native heaps, reported); iOS simulator and Mac Catalyst `footprint` `phys_footprint` of the app's
  process (the simulator app is a host process); Windows the private working set of the process
  (`PrivateMemorySize64`, and the working set, reported).
- **PP3. Scrolling.** Each app names its longest scrolling surface in `app.json` (`perf.scroll`: the container id, a
  gesture script — e.g. 10 flings down and 10 up at a fixed speed through the driver's `mobile:`/`windows:` gesture
  commands, the same for both apps) and the harness reads, per platform, the measures it can trust:
  - **Android:** `dumpsys gfxinfo <pkg> reset` before, `framestats` after — janky-frame percentage and the 50th, 90th
    and 99th percentile frame times;
  - **Mac Catalyst:** `xctrace` *Animation Hitches* (hitch time ratio, displayed surfaces per second) ⟨C12, P6-5⟩;
  - **iOS simulator:** none — `xctrace` reports hitches unsupported there ⟨C12⟩ and the simulator renders on the
    host's GPU through a shim — so the universal measure only;
  - **Windows:** PresentMon sees no frames of a WinUI 3 app's process ⟨C13⟩; the compositor's own ETW events are the
    remaining candidate ⟨P6-6⟩, else the universal measure only;
  - **Everywhere (the universal measure):** the **CPU time the app process spent during the gesture script**
    (Android `/proc/<pid>/stat` utime+stime, Apple `proc_pid_rusage` through `ps -o time`, Windows
    `TotalProcessorTime`), divided by the number of gestures. A port that does more work per frame costs more CPU
    even on a host fast enough to hold 60 fps, so this is the regression detector where frame timing isn't.
- **PP4. The protocol: paired and interleaved.** One session per platform builds both apps (Release, 909 PA5), installs
  each once, discards each app's first launch (first-launch compilation and caches: Android's dex and JIT profile,
  Apple's dyld closure), then runs **N = 10 pairs** in alternating order (O P, P O, O P, …) so drift and thermal state
  affect both; every launch is cold (909 PR1's reset, the process killed). Animations stay as 909 sets them (off on
  Android). The readings, their order and the device fingerprint (909 PR3) go into `report.json`'s `perf` section.
- **PP5. Noise is measured, not assumed (A/A calibration).** `calibrate` gains a perf leg: the original against itself
  under PP4's protocol, N = 10 pairs, per platform and capture profile (909 PX7's hard fields). For each measure it
  records the distribution of the A/A paired difference and its **noise bound**: the 95th percentile of
  |median(A₁) − median(A₂)| over bootstrap resamples, floored at the instrument's resolution (the poll interval for
  launch-to-first-id; 1 ms for frame times; 1 MB for memory).
- **PP6. The verdict per measure.** With `Δ` the port's median minus the original's (memory and time: lower is better)
  and its bootstrap 95% interval `[Δlo, Δhi]`:
  - **pass** when `Δhi ≤ max(noise bound, relative allowance × original median)`;
  - **better** (reported, explained) when `Δhi < −max(noise bound, allowance × median)`;
  - **worse** otherwise — a gate failure, fixed in the renderer (§8) or an owner-approved difference with its
    explanation (909 PO10's format).

  Relative allowances (the "no worse" band, owner-approved here): **start 5 %, memory 5 %, scroll CPU 10 %,
  janky-frame share +1 point, p90 and p99 frame time +1 ms and +2 ms, hitch ratio +1 ms/s.** A measure whose A/A noise
  bound exceeds **3×** its allowance on a platform is too noisy to judge there: it is reported as *unjudged* with its
  numbers, never as a pass, and ⟨P6-7⟩ decides the fallback.
- **PP7. Where perf runs.** On the same hosted runners as parity (909 §6), in the same jobs after the flows (the
  builds are shared). Hosted runners are shared virtual machines; if ⟨P6-7⟩ finds a platform's noise unusable there,
  that platform's perf evidence comes from this Mac under the lock with 909 PR6's provenance contract (head SHA,
  fingerprint, calibration keyed to the device, both apps in one session, the lock's journal line) — the owner
  decides per platform, as for Android's parity fallback.
- **PP8. Every difference is explained.** The report's perf table lists each measure's original and port medians,
  `Δ` and its interval, the noise bound and the verdict; every *better* and *worse* carries a one-line cause in the
  app's `differences.md` (e.g. "Reactor's assembly load, +18 ms, measured with `DOTNET_` startup tracing"), and a
  *worse* carries its fix PR or its approval.
- **PP9. Tests.** Headless: the statistics (the bootstrap interval, the noise bound, the verdict's three branches at,
  under and over each limit, *unjudged*) with the mutants "verdict on means", "noise bound not floored", "allowance
  ignored"; the parsers of each platform's output (recorded `am start -W`, `meminfo`, `gfxinfo`, `footprint`, xctrace
  exports) on recorded samples. On devices: a **perf positive control** per platform — the original against a build of
  itself with a deliberate cost (a 150 ms busy wait before its first page, a 50 MB retained array, a 4 ms busy wait
  per frame during the scroll, behind a launch switch of a control build) must be *worse* on the matching measure.

## 6. Code size and readability (LC)

- **LC1. What is counted.** UI code only: in the original, the files PL4 calls UI (XAML, code-behind, view and page
  models, converters, selectors, behaviours, resource dictionaries, `App`/`AppShell`/`MauiProgram`); in the port,
  everything under `port/` that isn't generated. Linked files are identical on both sides and excluded. Generated
  glyph classes (`FluentUI.cs`, 7,919 lines; `IconFont.cs`, 921) are linked and excluded. `Platforms/**` is linked and
  excluded. The classification is `parity/apps/<app>/loc.json` (globs → `ui`, `linked`, `generated`, `excluded`),
  reviewed in the app's PR; `port-check` fails when a file of either project is unclassified.
- **LC2. How it is counted** (a `loc` harness mode): **SLOC** — non-blank lines that aren't only comments (C# by
  Roslyn trivia, XAML by the XML reader, comments and blank lines dropped) — and **tokens** — C# syntax tokens, XAML
  element, attribute and markup-extension tokens — which layout and line breaks don't move. Reported per file and per
  screen, with the ratio port/original.
- **LC3. Structural measures**, per screen: the files a reader opens to understand it (XAML, code-behind, view
  model, converters, styles it uses); bindings and converters (original) against their port equivalents (none: values
  are plain C#); string-typed indirections (binding paths, `StaticResource` and route strings, `nameof` excluded);
  the maximum nesting depth. These are facts, not a score.
- **LC4. Readability rubric**, scored by the gate's cross-model review of the port's code (909 §9 item 7's families)
  on a fixed five-point scale per criterion: *locality* (a screen reads top to bottom in one place), *state flow*
  (where state lives and who changes it is visible), *naming and structure* (the original's names kept, components
  sized sensibly), *idiomatic Reactor* (hooks, factories, modifiers, no workarounds per PC12), *faithfulness* (the same
  behaviour with no hidden extras). The scores and the reviewers' one-line reasons go into the app's report; a
  criterion scored below 3 by either family is a review finding to fix.
- **LC5. The report.** `parity/apps/<app>/port/REPORT.md` (written at the app's gate): the parity verdict, the perf
  table (PP8), LC2's counts, LC3's facts, LC4's scores, the gaps found (§8) and the spoken-output check (909 PO9).

## 7. Determinism inventories

Each source is listed with how it reaches the screen, the fixture or rule that covers it, and the evidence. 909
§10.2's rules apply: a fixture the harness applies identically to both apps, or a settle rule, or an owner-approved
coverage record; masking a core feature is not parity.

### 7.1 Calculator

| Source | Reaches the screen | Covered by | Evidence |
|---|---|---|---|
| Culture | `double.TryParse` and `ToString("N0"/"N2")` format the result (group separators, the decimal point) | the harness's pinned locale (909 PR3's fingerprint) | `MainPage.xaml.cs`, `Calculator.cs`; ⟨C3, C4⟩ (nothing changes at rest) |
| Button press visuals | the pressed state's colour while a tap lands | checkpoints settle after the tap (909 PF5) | — |
| Clock, random, network, stored data, timers | none | — | the sources (no use) |

No fixture is needed. The model is `Calculator.cs` (38 SLOC, linked); the state machine (entry, operator, state,
format) is the page's code-behind and is ported (PC2).

### 7.2 WeatherTwentyOne

| Source | Reaches the screen | Covered by | Evidence |
|---|---|---|---|
| Clock: `DateTime.Now.AddHours(1…23)`, `DateTime.Today.AddDays(1…7)` in `HomeViewModel` | the next-24-hours labels (`{0:h tt}`), the daily labels (`{0:ddd}`); never minutes | 909 V-12 (1), the per-launch time-zone offset (`clockHour: 10`), already proven in phase 5 (PC-fx) | `HomeViewModel.cs:51–280`, `Next24HrWidget.xaml:21–23`, `Next7DWidget.xaml:24–27` |
| `Random` in `WeatherModel` (`ChanceOfPercipitation`) | **nothing**: no binding reads it | inert; the port must not render it either | `WeatherModel.cs:15,57`; no XAML reference |
| `Random` + `System.Timers.Timer(300)` in `WindLiveWidget` (desktop idiom only) | the wind needle's rotation, **only after a tap on the widget** (never on Android) | flows never tap it; a checkpoint after a tap would be a declared mask (909 PX5) — none is proposed | `WindLiveWidget.xaml.cs:13–47`, `HomePage.xaml:45–57`; ⟨C3, C4⟩ (no change at rest without a tap) |
| Favorites' entrance animation (300 ms delay, then 800 ms fades 50 ms apart) | the cards' opacity after the page appears | settle (909 PF5) | `FavoritesPage.xaml.cs:14–29` |
| `WidgetsPanel` fades (desktop) | a panel item's opacity, **only after a tap** on it | flows don't tap it | `WidgetsPanel.xaml.cs:10–20` |
| The Map tab's `WebView` (`embed.windy.com`) | the Map page | phase 5's approved exclusion (`app.json` `excluded`) | `MapPage.xaml:16–22` |
| `WeatherService.GetWeather` (`HttpClient`) | nothing: never called by the UI (locations are a literal list) | inert | `WeatherService.cs:26–38`, `FavoritesViewModel.cs:20–26` |
| Tray icon and notifications (Windows, Mac Catalyst) | a tray or menu-bar icon; a notification only on its click | linked platform code, not exercised by flows; a coverage record | `Platforms/*/TrayService.cs`, `NotificationService.cs` |
| Culture | `h tt`, `ddd` | the pinned locale | — |
| Idiom | tabs on phone, a locked flyout elsewhere; many `OnIdiom` layouts | per-idiom flows (909 PF4) | `AppShell.xaml.cs:9–12` |

The forecast literals live in `HomeViewModel.InitData`: the port **links `HomeViewModel.cs` as a data source** (its
commands unused; PC3's data exception) rather than copying 230 lines of literals that could drift.

### 7.3 WordPuzzle

| Source | Reaches the screen | Covered by | Evidence |
|---|---|---|---|
| `new Random()` (unseeded) in `OnRandomizeButtonClicked`: 100 × two random shifts | the whole board after *Randomize*; whether a win is reachable | **none exists today**: no seam (the `Random` is a local), and 909 PA2 allows only AutomationIds. Amendment **A1** (§11): a literal seed seam | `MainPage.xaml.cs` `OnRandomizeButtonClicked` |
| `Dispatcher.StartTimer(1 s)` + `DateTime.Now` elapsed time | the time pill's `00:00:00` → `h:mm:ss`, **ticking every second** from *Randomize* until the win | 909 U3: an elapsed timer needs a proven mechanism or an *uncovered timer* record. Amendment **A3** (§11): a timer oracle | ⟨C6⟩ |
| Tile animations: `TranslateToAsync` 100 ms per tap, 25 ms per shuffle step; the win's scale and rotation (150 ms steps, 1.5 s pause) | tiles mid-move | settle (909 PF5); checkpoints after animations | `MainPage.xaml.cs`, `GameSquare.cs` |
| `SizeChanged` layout | the stack's orientation (portrait: vertical) and the tile size | rotation/resize flows | `OnStackSizeChanged` |
| Per-platform font multipliers and number sizes (`#if`) | tile letters | kept in the port (PC11) | `MainPage.xaml.cs`, `GameSquare.cs` |
| Tiles created in a loop (15 `GameSquare`s) | each tile's letter and position | ids need amendment **A2** (§11): 909 PA2 allows a literal id statement after a creation, and there is one creation site | `MainPage()` |

Without A1 the board after *Randomize* differs between any two launches of the original itself, so the game's core
(shuffle, solve, win) can't be compared at all — and 909 §10.2 forbids masking a core feature. The flows without A1
would cover only the solved start board, tile taps (which are deterministic from there), rotation and theme.

### 7.4 DeveloperBalance

| Source | Reaches the screen | Covered by | Evidence |
|---|---|---|---|
| Clock: `DateTime.Now.ToString("dddd, MMM d")` in `MainPageModel` | the dashboard's date (weekday, month, day; no time) | 909 V-12 (1), the time-zone offset fixing the date (the date class) | `MainPageModel.cs:36`; ⟨C2a⟩ (`Saturday, Jan 2` in the title, iOS) |
| SQLite (`AppSQLite.db3` in `FileSystem.AppDataDirectory`) seeded from the packaged `SeedData.json` when the `is_seeded` preference is absent | every project, task, category and tag | **909 PR1's reset** (the app's data and preferences removed) makes every flow start from the same seed through the app's own path; the port links the same repositories, `SeedDataService` and `SeedData.json` | `MainPageModel.cs:86–98`, `SeedDataService.cs`, `Constants.cs`; ⟨C2a⟩ (the seeded chart and projects after a fresh install) |
| Writes during a flow (add, complete, delete, reset) | later screens | deterministic given the same steps (autoincrement keys, no clock in rows) | the repositories |
| Syncfusion `SfShimmer` while `IsBusy`, the chart's drawing, `SfPullToRefresh`'s spinner | the chart card while loading; the refresh indicator | settle (909 PF5) after the load; a pull-to-refresh checkpoint after the spinner stops | `CategoryChart.xaml`, `MainPage.xaml`; ⟨C3⟩ (at rest 4 s after launch, nothing changes on Mac) |
| CommunityToolkit toasts (5 s, not on Windows) after a save, delete or reset | a transient overlay | checkpoints after the toast has gone (a settle minimum of the toast's duration where one was raised); its text is not an id and isn't compared; a coverage record | `AppShell.xaml.cs:36–46` |
| Theme: the flyout footer's segmented control sets `UserAppTheme` at runtime | the whole app | 909 `SetTheme` relaunches in a theme; the in-app switch is exercised by a flow too (a runtime switch in both apps) | `AppShell.xaml.cs` |
| Culture | the date's day and month names | the pinned locale | — |
| Idiom and platform | `OnIdiom`/`OnPlatform` in `ProjectDetailPage.xaml`; per-platform `CollectionView` handler choice in `MauiProgram` | per-idiom flows; the handler choice mirrored (PC5) | `ProjectDetailPage.xaml:121,142,153`, `MauiProgram.cs:18–32` |
| Errors | `ModalErrorHandler` → an alert | not exercised | — |
| **Android: the original doesn't start** | the process dies in `AppShell`'s constructor (Syncfusion's `SfSegmentedControl`, ⟨C2, C2a⟩) | **nothing can cover it:** an original that can't launch is no oracle there. Q7 (§11) | ⟨C2, C2a⟩ |

## 8. The gap process (PG)

- **PG1. What a gap is.** A difference the harness shows (or a declaration the port can't make) whose cause is
  Reactor: the renderer renders, lays out, themes, exposes or behaves differently from MAUI for the declaration that
  expresses the original's intent, or the DSL can't express it. A difference whose cause is the port's own mistake is
  fixed in the port. A missing convenience that the port can express another way isn't a gap; it is an ergonomics
  note in LC5's report, and may become a DSL addition with its own tests.
- **PG2. Recorded first.** `parity/apps/<app>/gaps.md`: an id (`G-<app>-n`), the failing flow, checkpoint, oracle
  and platforms, the minimal Reactor declaration against the minimal MAUI one, the suspected cause, and the fix PR
  once it exists.
- **PG3. Fixed in the renderer, with a fixture that fails without the fix**, on its own branch from the integration
  branch the ports stack on (`maui/gap-<topic>`): a headless test where the cause is pure logic, else a device fixture
  in `tests/Reactor.Maui.DeviceTests` whose oracle is **plain MAUI with the same declaration** (the pattern of #40's
  `RootAutomationId_*_AsPlainMaui`), with a positive control; the fixture is run on the unfixed renderer and shown to
  fail (the run cited in the PR), then on the fix; CHANGELOG and spec 902/904 rows as for any renderer change; the
  usual review. A gap PR never touches a port.
- **PG4. The port waits, visibly.** Until the fix lands, the port keeps the faithful declaration and its checkpoint
  keeps failing; the app's `differences.md` carries a **pending-gap** record naming `G-<app>-n` and the PR, which the
  report shows as *pending gap*, not as a pass, and which fails as *stale* once the checkpoint passes (909 PI3a's
  known-missing pattern, extended to any oracle). A port with a pending gap can't pass its gate.
- **PG5. Stacking.** The shared machinery (`port-check`, `loc`, `perf`, the project template) is one PR from
  `maui/phase-06-ports` onto `maui/phase-05-parity` (retargeted to the integration branch when phase 5 lands).
  Each app is `maui/port-<app>`, stacked on it. Gap PRs target the integration branch; an app PR rebases onto the
  integration branch after its gaps land and lists them. Nothing is merged by the implementer; the orchestrator gates
  and merges.
- **PG6. The backlog.** `gaps.md` files feed one table in the wave's final report: gap, app, fix PR, fixture, state.

## 9. Premises (the pilot proves them before what depends on them is built)

| # | Premise | Pass | Fail → |
|---|---|---|---|
| P6-1 | PL5: MAUI builds the port with `PlatformsProjectFolder` pointing at the original's platform folder outside the project directory, on all four platforms | the Calculator port builds and launches on each platform with the original's manifests and entry points, and its `Info.plist`, `AndroidManifest.xml` and `Package.appxmanifest` in the build output equal the original's | explicit links through each SDK's own properties (PL5); still no copies |
| P6-2 | PL6/PL7: the port's installed identity and Resizetizer outputs equal the original's | the harness's recorded identities equal; the icon, splash and font outputs in both builds' intermediate folders are byte-equal | the item metadata is fixed until they are; an unavoidable difference goes to the owner |
| P6-3 | PP1.2 on Mac Catalyst: `xctrace` *App Launch* exports the launch's phases on the hosted runner | the `life-cycle-period` table exports the process start and the first frame 10/10 (one local run passed, ⟨C11⟩; **the iOS simulator failed**, ⟨C11⟩, so iOS is launch-to-first-id only) | launch-to-first-id only on Mac Catalyst |
| P6-4 | PP1.2 on Windows: the window's handle, uncloaking and first id are observable from outside at 10 ms | recorded 10/10 on the hosted runner (six launches recorded, ⟨C9⟩) | launch-to-first-id only |
| P6-5 | PP3 on Mac Catalyst: *Animation Hitches* records a scripted scroll on the hosted runner | the hitch ratio exports 10/10 (one local idle run recorded the tables, ⟨C12⟩; **the iOS simulator is unsupported**, ⟨C12⟩) | the universal CPU measure only |
| P6-6 | PP3 on Windows: frame statistics of a WinUI 3 window are observable through the compositor's ETW events (PresentMon failed, ⟨C13⟩) | p90 frame time recorded 10/10 on the hosted runner | the universal CPU measure only |
| P6-7 | PP6/PP7: hosted noise is usable | on each platform, each measure's A/A noise bound is within 3× its allowance on the hosted runner, N = 10 | that measure on that platform is *unjudged* there and its evidence comes from this Mac under the lock with PR6-style provenance, the owner deciding per platform |
| P6-8 | PP9's perf positive controls are caught | each deliberate cost is *worse* on its measure, on every platform where the measure is judged | the measure is redesigned |
| P6-9 | LC2's counter is stable | the counts of the four originals are reproduced from the pinned SHA by the headless test | — |

## 10. Order and PR structure

1. **`maui/phase-06-ports` → `maui/phase-05-parity`**: this spec; then the shared machinery — `port-check` (PL8),
   `loc` (LC2), `perf` (§5) with its calibration leg and headless tests, the token parity test harness (PC6), the
   `ParityOriginalRoot` build props (PL2) — built with and proven by the pilot.
2. **Calculator, the pilot** (`maui/port-calculator`, stacked on 1): the smallest app with no determinism sources;
   it proves P6-1–P6-9 and the §10.2 path end to end (the original against itself is phase 5's PC1 already; the port;
   original vs port on four platforms; perf; LOC; report).
3. **WeatherTwentyOne** (`maui/port-weathertwentyone`): a phase-5 control already (patch, flows, clock fixture,
   masks); adds Shell tabs and flyout per idiom, templated lists and scrolling, the clock. Its flows grow to §1.1's
   coverage (theme, rotation or resize, back).
4. **DeveloperBalance** (`maui/port-developerbalance`): the largest; Shell flyout, a seeded SQLite store, detail pages
   with back results, Syncfusion and CommunityToolkit controls hosted (PC10). Needs its patch, manifest and flows
   first (909 §10.2 steps 1–5). Android per Q7: its original doesn't launch there ⟨C2⟩.
5. **WordPuzzle** (`maui/port-wordpuzzle`): last, because it depends on §11's spec 909 amendments; small once they
   exist.

Gap PRs appear wherever a port finds one (PG3) and are merged before the app's gate. Each app's gate: 909 §9's
conditions for its flows (100 % on four platforms or owner-approved differences), §5's perf verdicts, the LOC report,
the cross-model review of the port's code (LC4), and the manual spoken-output check (909 PO9).

## 11. Questions for the design review

- **Q1 (owner). WordPuzzle's amendments to spec 909** (D-7). Without them WordPuzzle's core can't be compared (§7.3).
  - **A1, a seed seam** — a new patch kind, PA2b: the only token change beyond AutomationIds is a literal seed added to
    an argument-less `new Random()` (`new Random()` → `new Random(909)`), mechanically checked by `patch-check` (a
    `Random` constructor with no arguments gains exactly one integer literal; nothing else changes), reviewed like the
    AutomationId patch. The port uses the same seed and consumes the generator in the same order, so the shuffled
    boards are identical; a flow then solves the board with a tap sequence computed offline from the seed (a headless
    test replays the original's shuffle algorithm with that seed and proves the sequence solves it), which reaches the
    win. .NET's seeded `Random` is the documented, stable legacy generator on every platform and runtime version.
  - **A2, code-created repeated ids** — PI4c: a view created in a loop may get `view.AutomationId =
    string.Format("wp_tile_{0}", <key>)` right after its creation, where `<key>` is a loop-stable property on the
    app's `itemKeys` allowlist (WordPuzzle's `GameSquare.Index`), checked like PI4's bound keys (the format a literal
    with one placeholder and the prefix, the key allowlisted, nothing else changed).
  - **A3, an elapsed-timer oracle** — `ExpectTicking(id, over)` and `ExpectStill(id, over)`: two reads of the id's text
    `over` apart, both parsing as an elapsed time, the second later (ticking) or equal (still), on each app; the
    checkpoint masks the label's pixels and text (`textToo`, an approved record) while the timer runs, and compares
    it exactly before the first tick (`00:00:00`) and after the win (frozen). Its mutants: a port whose timer never
    ticks, and one that keeps ticking after the win. This is U3's "separately proven mechanism".
  - The alternative is an owner-approved *uncovered* record for the shuffle, the timer and the win, which §10.2 calls
    masking a core feature; this spec recommends A1–A3.
- **Q2. The gate's registry** (PC8): the direct registry, with the Controls registry nightly as characterization —
  or both gated?
- **Q3 (owner). The "no worse" allowances** (PP6): start 5 %, memory 5 %, scroll CPU 10 %, janky share +1 point,
  frame-time p90 +1 ms and p99 +2 ms, hitches +1 ms/s — each applied above the measured A/A noise.
- **Q4 (owner). Perf evidence off hosted runners** (PP7, P6-7): per platform, when hosted noise is unusable, this Mac
  under the lock with PR6-style provenance.
- **Q5. DeveloperBalance's toasts** (§7.4): not compared (checkpoints wait them out, a coverage record), or observed
  through the drivers (a toast is another window on Android and an in-app view on Apple, so its observation differs
  by platform)?
- **Q6. LOC of unused original styles** (§6): Calculator's and DeveloperBalance's `Styles.xaml` are the template's,
  mostly unused. The count takes the original as shipped (LC1) and reports the used subset beside it; the ratio is
  stated both ways.
- **Q7 (owner). DeveloperBalance on Android** (⟨C2, C2a⟩): the original crashes at launch there with either MAUI
  version, in Syncfusion.Maui.Toolkit 1.0.12's segmented control, so Android has no oracle for it. Options: (a) gate
  DeveloperBalance on iOS, Mac Catalyst and Windows, with Android an owner-approved platform skip (909's skip
  inventory) naming the crash, and list the defect upstream as *pending approval* (the sample's toolkit pin, or the
  toolkit); when a new pinned original runs on Android (909 PA8), the skip goes stale and Android joins; (b) a build
  property that changes the toolkit's version — not allowed (909 PA5: build properties only, no dependency change);
  (c) swap DeveloperBalance for PointOfSale in wave 1. This spec recommends (a): the port is still built and run on
  Android (it must not crash where its own code is concerned), and its Android leg is reported, not gated.
