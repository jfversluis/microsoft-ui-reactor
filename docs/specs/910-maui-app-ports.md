# Spec 910: App ports, wave 1 (phase 6)

Phase 6 ports real .NET MAUI apps to Reactor and proves, with the phase-5 parity harness (spec 909), that each port
behaves and looks like its original on iOS, Android, Mac Catalyst and Windows, performs no worse, and how its code
compares in size and readability. Wave 1 is spec 909 §10.4's four apps: **Calculator, WordPuzzle, DeveloperBalance
and WeatherTwentyOne**. This spec decides where ports live and in what build closure, how they reuse the originals
without crossing the UI boundary, how a port is written, how startup, memory and scrolling are compared (spec 909
§10.3 left that to phase 6), how code size and readability are reported, what happens when a port exposes a renderer
gap, each app's determinism and interaction inventories, the spec 909 amendments the wave needs, and the order and
branches of the wave. It stacks on `maui/phase-05-parity` (`0e6492f17`) and rebases as it moves.

**Status: revision 1.2 — approved for the Calculator pilot.** The design review of revision 0 (`761e96773`) was
answered in revision 1 (`03b61126d`, §0.2), its diff check in revision 1.1 (`241c8d239`, §0.3), and the approval's
conditions here (§0.4). A909-6 (§12) is re-checked before the WeatherTwentyOne port is built. No port exists; nothing here is built until the design is approved.
§2 is the characterization: each original built (Release, the fork's MAUI) and run on this Mac's Mac Catalyst and on
`emulator-5560` under the device lock, three on the iPhone simulator, three on a hosted Windows runner, and
DeveloperBalance again on its Syncfusion 1.0.13 baseline with its seeding race measured, so the inventories (§7) and
the performance instruments (§5) are measured, not guessed.

**How claims are marked.** **⟨Cn⟩** is a characterization row (§2); **⟨909 Xn⟩** cites spec 909; **⟨P6-n⟩** is a
premise proven before what depends on it is built (§9); **⟨A909-n⟩** is a spec 909 amendment (§12).

| Decision | Topic | Where |
|---|---|---|
| D-1 | A port lives at spec 909's reserved `parity/apps/<app>/port/`, in **its own build closure**: `parity/apps/`'s `Directory.*` files stop this repository's import chain for ports and import the original's own props instead; Reactor.Maui is referenced explicitly. It **links** the original's non-UI sources, platform folder and identity assets from the pinned submodule — never copies them | §3 PL1–PL14 |
| D-2 | `port-check` proves the boundary on **evaluated** MSBuild state per TFM and the resolved package graph, links every item from the **baseline root** (the submodule plus `baseline.patch`) and compares the compiled bytes with it, and enforces the UI-boundary rules: exact allowlists, `sameNameTypes`, no original XAML, code-behind, bindable types or XAML loading, **no MAUI Controls view constructed outside `XamlHost`**, and a usage check against reimplementation; near-copies are a calibrated review signal | §3 PL2a, PL5, PL11–PL14 |
| D-3 | Porting conventions: components and hooks, the original's navigation shape (Shell stays Shell), services through `UseService`, resources as checked C# tokens, the **direct registry for every port's gate**, third-party controls only through `XamlHost`, an **escape-hatch inventory** in which every imperative or platform-specific line cites the original line it mirrors, and bugs handled in three classes | §4 PC1–PC13 |
| D-4 | Performance can't pass vacuously: **O–P–O′ triplets in one session**, the A/A noise measured inside them and used only to decide *judged* or *unjudged*, **fixed margins** (start and memory 5 %, floors 20 ms and 2 MB; scroll CPU 10 %), paired Hodges–Lehmann with a signed-rank interval, startup judged at a per-app **ready id** and a driver-free **visually ready** time, scrolling judged only on equivalent work, smoothness only with presentation evidence, controls at 2× each margin, and *unjudged* never a pass | §5 PP1–PP12 |
| D-5 | Code size and readability are **reported, not required**: every non-generated compile input counted, per language, shipped and reachable; both original and port scored on an anchored rubric; a worse score needs an explanation and the owner's approval | §6 LC1–LC6 |
| D-6 | A gap is fixed in the renderer on `maui/gap-<topic>` (to `maui/integration-4` or its successor) with a fixture that fails without the fix; the port fails visibly (*pending gap*) until the fix is in its base, which fails its gate; every checkpoint that turns green is classified in a **flip ledger** the cross-model review audits | §8 PG1–PG7 |
| D-7 | Order and branches: **Calculator (the pilot) → WeatherTwentyOne → DeveloperBalance → WordPuzzle**; `maui/phase-06-ports` on `maui/phase-05-parity`, `maui/port-<app>` on it; gate evidence only from a head rebased onto a base containing its gap fixes, with the dependency DAG and SHAs recorded | §10 |
| D-8 | WordPuzzle's spec 909 amendments A1–A3 (a literal seed seam, ids assigned in `GameSquare`'s constructor, an anchored elapsed-timer oracle) are **approved**, with narrow rules; they and PA4's "linked" wording are spec 909 **rev 3.12**, text in §12 | §7.3, §12 |
| D-9 | DeveloperBalance takes a **named baseline change**: Syncfusion.Maui.Toolkit 1.0.12 → 1.0.13 (syncfusion/maui-toolkit#436, its Android launch crash), applied identically to the original and the port's closure; with it the original runs on Android ⟨C17⟩, so Android is in scope. Its suspected seeding race (O3) is **withdrawn**: the calls complete synchronously and the seed is complete 20/20 on Windows (C20's partial seed was a read taken mid-seed, ⟨C21⟩) | §7.4, §12 A909-4 |

## 0. What changed and why

### 0.1 Revision 0 (`761e96773`)

The design, characterized on four platforms, with seven questions (Q1–Q7).

### 0.2 Revision 1: the design review of revision 0

Both families requested changes (the review log: gpt B1–B3, M4–M10, m11–m12; Claude B1–B2, M1–M8). The
orchestrator's decisions, and where each is answered:

| # | Decision | Answered in |
|---|---|---|
| 1 | **Build closure and UI boundary** (Claude B1, M1; gpt B1): `parity/apps/`'s own `Directory.Build.props`, `.targets` and `Directory.Packages.props` stop the repository's import chain for ports (no central package management, no Reactor implicit usings or `Element` alias, no AOT/trim/analyzer/warnings-as-errors settings, no SDK pin) and import the original's parent props; Reactor.Maui referenced explicitly; `port-check` on evaluated properties and items per TFM and on the resolved package graph minus a declared drop list; the UI-boundary rules; linked files with UI reach listed; the view-model exception enumerated with its members and its UI commands prohibited; mappings on ported types re-targeted with a justification; P6-1 requires the original's own global usings | §3 PL3, PL5–PL8, PL11; §9 P6-1 |
| 2 | **Perf can't pass vacuously** (Claude B2 a–g; gpt B2, B3, M4, M5): install and reset per switch, fresh-install versus process-cold separated, the binary hash recorded; ready id and visually ready judged, the platform metric reported only; fixed margins and floors, noise decides judgeability only; paired Hodges–Lehmann with a signed-rank interval, A/A inside the session as O–P–O′; unjudged needs a record and every app needs judged start, memory and scroll somewhere; scroll work equivalence, ≥ 300 frames, presentation evidence for smoothness, emulator and simulator labels; controls at 2×; the scroll premises on WeatherTwentyOne; the job budget; hosted runners when precise, this Mac per measure for Apple, the Dev Box or unjudged for Windows | §5 |
| 3 | **Anti-workaround mechanics** (Claude M2; gpt m11): the flip ledger; the escape-hatch inventory with `// original: file:line` tags; `XamlHost` for third-party types only; `PARITY_REGISTRY` forbidden in gate mode; a pending gap fails the gate | §4 PC8, PC10, PC12; §8 PG2, PG4 |
| 4 | **Stacking** (Claude M3; gpt m11): the branches named; gap PRs to `maui/integration-4`; temporary gap merges for CI feedback only; gate evidence from a rebased head; the DAG and SHAs recorded; rebased onto `maui/phase-05-parity` (`0e6492f17`) | §8 PG5, §10 |
| 5 | **PC13 bounded** (Claude M8; gpt m12): app-logic quirks reproduced; MAUI framework defects Reactor doesn't have are approved differences citing the MAUI issue; crashes and data loss are skips with an expiry, never reproduced; the known quirks listed per app | §4 PC13, §7 |
| 6 | **Interaction inventory** (gpt M8; Claude M5; Q5): a reviewed interaction → flow inventory per app, the wind widget's tap included; toasts and snackbars **observed** (Android's toast capture, Apple's in-app view, Windows asserting none), waited out only for pixels, a coverage record only where observation is impossible, with omission mutants | §7 |
| 7 | **WordPuzzle** (Q1): A1–A3 approved with narrow rules; they are spec 909 rev 3.12 with PA4's "linked" wording | §7.3, §12 |
| 8 | **DeveloperBalance**: the seeding race characterized (Android fresh and reset-after-write 10/10, Mac and iOS fresh 10/10, Windows 20/20 at 30 s; rev 1.1 withdrew O3, ⟨C21⟩), not fixed in the port; Q7 answered by the Syncfusion 1.0.13 baseline amendment, verified on `emulator-5560`; the upstream bump on the owner's pending-approval list | §7.4, §2 C17–C21 |
| 9 | **LOC and readability** (both): every non-generated compile input; shipped and reachable counts, bytes and per-language tokens apart; both apps scored on an anchored rubric; Q6's headline is the original's used subset; improvement is not required, a worse score needs an explanation and approval; several components per file allowed | §6, §4 PC1 |
| Q2 | The direct registry gates, one registry for all ports; Controls nightly as characterization, its findings labelled separately | §4 PC8 |
| m1, m4, m5 | implicit styles' setters in the token check; the memory figures named correctly; iOS labelled as simulator JIT | §4 PC6, §5 PP2, PP5 |

### 0.3 Revision 1.1: the diff check of revision 1

Both families asked for a narrow revision 1.1 (their text: the review log's rev 1 section). The orchestrator's list:

| # | Change | Where |
|---|---|---|
| 1 | PL5's required inputs allowlisted exactly (raw non-XAML assets, the Windows host and its `InitializeComponent`, the original-namespace `MauiProgram`); `sameNameTypes` computed from the linked files' references, each ported; `HomeViewModel.Week`; the hard rule: no MAUI Controls view constructed outside `XamlHost` | §3 PL5, PL6 |
| 2 | The **baseline root** (the submodule plus `baseline.patch`, no AutomationId patch) for every linked item, locally and in CI; linked files' compiled bytes compared with it; the two patches separate with their hashes; PA6 against the baseline root; A909-4 and PC13 class 3 allow a **source** baseline change only for class-3 defects in linked non-UI code, with evidence, approval, upstream pending, expiry, and exact edits | §3 PL2a, PL11, PL12; §4 PC13; §12 A909-4 |
| 2′ | **O3 withdrawn** after the mechanism check the ordering fixture called for: the unawaited calls complete synchronously, and 20/20 Windows fresh starts hold the full seed at 30 s (C20's 12 s read was mid-seed) — so no source change; a guard test instead | §2 C21, §7.4, §9 P6-17, §11 |
| 3 | Scroll validity: the identity after the downward flings differs from the start and matches per leg; frame rules only where frames are observable (never zero against zero); CPU only with proven work; WeatherTwentyOne's last visible slot's hour text | §5 PP1, PP6, PP11; §9 P6-12 |
| 4 | The wind widget as the original has it (`OnTapped` only starts it, never stops, never on Android; the toggle unwired); A909-6 with ≥ 5 samples, one calibrated comparison, port frames matching original frames, flicker and noise mutants, the original proven first; stop mechanics on a separate fixture | §7.2; §12 A909-6; §9 P6-16 |
| 5 | A909-3: bracketed reads, `min(read, stop) − start` within `[t_before − 1.5 s, t_after + 0.5 s]`, a proven freeze, the wrong-frozen-value mutant, each mutant's platforms | §12 A909-3 |
| 6 | A909-5's observation contract, buttons only in the app's foreground dialog and their order, each platform's element, its controls | §12 A909-5 |
| 7 | The usage check against reimplementation; near-copies checked against non-UI files too | §3 PL13, PL14 |
| 8 | Similarity a review signal: normalized identifiers, ≥ 80 tokens per member, fail ≥ 85 %, justify 40–85 %, calibrated on `10.0/` vs `11.0/` and the pilot | §3 PL13 |
| 9 | The whole evaluated property set diffed (paths ignored); only packages absent from the original's graph excused; P6-8's pass control at 0.25 × M; `// original:` tags must point at the mirrored construct; Windows toasts by an escape-hatch tag and a coverage record; the id form covers `this` | §3 PL11; §9 P6-8; §4 PC9, PC12; §7 |

### 0.4 Revision 1.2: the approval's conditions

Claude approved revision 1.1 with conditions C1–C3; gpt accepted it except A909-6; both verified ⟨C21⟩. The design
is approved for the Calculator pilot, with these folded in:

| # | Change | Where |
|---|---|---|
| C3 | P6-17's guard pins the Sqlite package version to the baseline root's graph, checks `ClearTables`' whole call tree with Roslyn against the members the probe proved synchronous, and its positive control is a blocked `TaskCompletionSource` released only after the assertion; DeveloperBalance's Windows launch and settle timeout ≥ 30 s (before the pilot's shared machinery) | §9 P6-17, §7.4 |
| C1 + gpt | A909-6: a verified **state catalogue** of the original's needle frames (≥ 50 samples, all four `GetDirection` angles or it fails), port frames matched against the catalogue, **sustained motion** (a change in every window of N consecutive samples, N from the 300 ms cadence), a post-tap single-burst / slow-motion mutant (before WeatherTwentyOne) | §12 A909-6, §9 P6-16 |
| C2 | A909-3's start anchor bracketed between the last disabled and the first enabled read, the early end in the upper bound and the late end in the lower; mutants counted only where the bracket is under 1.5 s; the regex from the observed output, `^\d{2}:\d{2}:\d{2}$` (before WordPuzzle) | §12 A909-3 |
| gpt | Similarity never fails automatically: every flagged band needs a reviewed justification the cross-model port review accepts; automatic rejection stays only for semantic UI-boundary violations | §3 PL13 |
| minor | "Last visible" is at least 50 % visible; PL11.1 hashes the content of the files behind path-valued properties | §5 PP6, §3 PL11 |

## 1. The phase

### 1.1 Scope

- **In:** the port's project layout and build closure; `port-check`; porting conventions; the performance comparison
  (the harness's §10.3 hooks made real, a `perf` mode, its statistics and controls); the size and readability
  report; the gap process and its ledgers; each wave-1 app's determinism and interaction inventories; the spec 909
  amendments of §12; the four ports, their flows (every screen, the main interactions, theme, rotation or resize,
  back navigation), their reports; the manual VoiceOver and TalkBack check per app (spec 909 PO9).
- **Out:** wave 2 (PointOfSale, BaristaNotes) and the eShop capstone; any change to an original beyond spec 909's
  patch rules and §12's amendments; maui-devflow as evidence (spec 909 PH4).

### 1.2 Principles

1. **The original is the oracle** (909 §1.2), for behaviour, pixels and performance alike.
2. **Port the UI, keep the rest, in the original's build.** XAML, code-behind and view-model glue are replaced by
   Reactor components; models, data, services, platform integration code and assets are the original's own files,
   linked from the pinned submodule, compiled with the original's own build settings, so a difference can only come
   from the UI code and the renderer.
3. **A gap is the renderer's to fix** — with a fixture that fails without the fix — **never the app's to hide**, and
   every checkpoint that turns green says why.
4. **Fixed margins, measured precision.** A performance verdict holds the port to a fixed "no worse" margin; the
   original's own noise decides only whether the verdict can be made.
5. **Size and readability are reported, not required.** Size is counted mechanically; readability is structural facts
   plus a rubric both families score for the original and the port.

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
| C2a | DeveloperBalance's Android crash, attributed | **The same crash, at the same frame, with the original's own pinned MAUI 11.0.20** and with MAUI 11.0.0 untrimmed (`PublishTrimmed=false`, `AndroidLinkMode=None`) (journal 20:13–20:14): neither the fork's MAUI pin nor trimming causes it; it is Syncfusion.Maui.Toolkit 1.0.12's segmented control on Android under MAUI 11 — syncfusion/maui-toolkit#436, fixed in 1.0.13 (A909-4, ⟨C17⟩). **The same original runs on the iOS simulator** (alive after 12 s, the dashboard with `Saturday, Jan 2` and the seeded chart and projects, 265 MB) **and on Windows** (hosted, run `53344935661`: three launches, a window titled `DeveloperBalance`, 93–97 MB private) |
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
| C17 | DeveloperBalance on the **Syncfusion.Maui.Toolkit 1.0.13 baseline** (A909-4) on Android | **Launches**: `TotalTime` 1,627 ms, the process alive, no fatal exception (`emulator-5560`, API 35, journal 20:58); the package graph resolves `Syncfusion.Maui.Toolkit/1.0.13`. It also builds for Mac Catalyst and the iOS simulator and runs there (C19) and on Windows (C20) |
| C18 | The seeding race, Android (`emulator-5560`, 1.0.13, the database pulled with its WAL as root — the emulator's `google_apis` image allows `adb root`) — 10 fresh starts (`pm clear`) and 10 reset-after-write (a tag added in Manage Meta through the UI, then *Reset App*) | **Fresh 10/10 full seed** (Category 4, Project 4, Task 12, Tag 5, ProjectsTags 5). **Reset-after-write 10/10**: the write took (Manage Meta showed 20 entries against 18), and after *Reset App* the database held the exact seed again and the page 4 categories and 5 tags (journal 21:11; `char/db-race/android.json`) |
| C19 | The seeding race, Mac Catalyst and iOS simulator — 10 fresh starts each (909 PR1's resets), the database read 10 s after launch | **Mac 10/10 and iOS 10/10 full seed** (journal 21:13, 21:16). Reset-after-write wasn't driven on Apple (no accessibility route from a script here, C16); it runs through the harness (P6-14) |
| C20 | The seeding race, Windows (hosted, run `53347310936`) — 11 fresh starts (the first, then 10 with the app's `%LOCALAPPDATA%\User Name` folder removed), the database read 12 s after launch | 10 of 11 full seed; run 8 read Category 1, Project 1, Task 1 and no tag tables **at 12 s**. **Corrected by C21: a read taken mid-seed, not data loss** |
| C21 | O3's mechanism (rev 1.1): Microsoft.Data.Sqlite 8.0.8's async calls, and Windows again with reads at 12 s **and** 30 s and the app's stdout (hosted, run `53353253390`) | **Every call on the drop path completes synchronously** (`OpenAsync`, `ExecuteNonQueryAsync`, `ExecuteScalarAsync`, `DisposeAsync` return completed tasks, measured), so the unawaited `ClearTables` finishes its `DROP`s before `LoadSeedDataAsync` continues: it can't interleave with the inserts. On Windows, **20 of 20 fresh starts hold the full seed at 30 s**; 2 of 20 were still seeding at 12 s (run 2: Task 9, Tag 3; run 18: Category 1, Project 1). **No race, no data loss: O3 is withdrawn**; seeding can take more than 12 s on the hosted runner |

## 3. Where ports live and how they build (PL)

- **PL1. Layout.** A port is `parity/apps/<app>/port/<Original>.Port.csproj` with its sources beside it (909 §10.1
  reserves `port/`). `parity/apps/<app>/` already holds `app.json`, the patch, manifest, flows, mutants and
  `differences.md`; phase 6 adds `port/`, `port/port.json` (PL4, PL6, PL7, PC12), `loc.json` (§6), `gaps.md` (§8) and,
  where an app needs one, `baseline.patch` (§12 A909-4). Ports are built only by the parity workflow, the port's PR
  checks and the local tooling — never by `Reactor.Maui.slnx` (whose builds don't initialize submodules, 909 PA1).
- **PL2. The original's root.** One property, `ParityOriginalRoot`, defaulting to the submodule
  (`parity/originals/maui-samples` under the repository's root) and set by CI to the sparse copy
  `parity/ci/fetch-original.sh` makes outside the repository (909 PA5). A missing original fails the build with one
  error naming the properties, never a silent empty glob.
- **PL2a. Two trees: the baseline root and the original's closure.** The **baseline root** is the pinned submodule
  with the app's `baseline.patch` (§12 A909-4) applied and **without** the AutomationId patch; the **original's
  closure** is the baseline root plus the AutomationId patch (909 PA2), which is what the harness runs as the oracle.
  `fetch-original.sh` makes both, locally and in CI, from the same pinned SHA; the two patches stay separate files and
  their SHA-256 hashes are recorded in every report. **Every item the port links comes from the baseline root**
  (`ParityBaselineProject`, the baseline root's project directory); a baseline patch may touch a linked file, an
  AutomationId patch may not (PL11). 909 PA6's patch pixel check compares the **baseline root's** build with the
  original's closure's build (it isolates the AutomationId patch).
- **PL3. The port's own build closure.** `parity/apps/` gets its own `Directory.Build.props`,
  `Directory.Build.targets` and `Directory.Packages.props`. For a **port project** (a project whose directory is a
  `port/` directory) they **stop this repository's import chain** and import instead the original's own
  `Directory.Build.props` chain — the files the original's build imports walking up from its project directory inside
  the submodule (today `11.0/Directory.Build.props`, which sets `MauiVersion` 11.0.20 and `DotNetVersion` 11.0.1 and
  imports nothing further; 909 PA5's `-p:MauiVersion` overrides the first as it does for the original). So a port gets
  **no central package management** (`ManagePackageVersionsCentrally` false; the repo's pins — CommunityToolkit.Maui
  17.0.0 against the original's 12.3.0 — never reach it), **no Reactor implicit usings and no `Element` alias**
  (`ReactorImplicitUsings` false; the factories and namespaces are per-file `using`s), **no `IsAotCompatible`,
  `IsTrimmable` or trimming settings**, **no `TreatWarningsAsErrors`**, **no analyzers** (Reactor.Analyzers isn't
  referenced) and **no SDK pin** beyond 909 PH6's parity `global.json`. Every other project under `parity/apps/` (the
  flow projects) imports the repository's chain exactly as today, so they don't change. The port references
  `src/Reactor.Maui/Reactor.Maui.csproj` with one explicit `ProjectReference`, and nothing else of this repository.
- **PL4. Linked, never copied.** Every original file the port reuses is an MSBuild item pointing into
  `$(ParityBaselineProject)` with a `Link` path, so the port compiles the pinned bytes and a submodule move (909 PA8)
  moves the port with it. `port.json`'s `linked` lists the globs; they are exactly PL5's non-UI set.
- **PL5. The UI boundary.** Linked: models, data access and repositories, services and their interfaces, seed data
  and raw assets, pure helpers, the original's `GlobalUsings.cs`, platform integration code (`Platforms/**`, PL8),
  identity and look assets (PL9). Ported: XAML pages, views and resource dictionaries, their code-behind, view and page
  models (observable properties, commands, Shell navigation, toasts and alerts), converters, template selectors,
  behaviours, and `App`/`AppShell`/`MauiProgram`.

  **Required inputs, allowlisted exactly** (`port-check` accepts these and nothing else of the original's UI kinds):
  - the original's **raw, non-XAML assets** (`MauiAsset` items whose files aren't `.xaml`: DeveloperBalance's
    `SeedData.json`) and PL9's identity and look assets;
  - the **Windows app host**: `Platforms/Windows/App.xaml`, its `App.xaml.cs` and the `InitializeComponent` XAML
    generates for them (WinUI's entry point, not MAUI UI);
  - the port's **`MauiProgram` in the original's root namespace** (PL8), and the other **`sameNameTypes`** below.

  **`sameNameTypes`.** The linked files name some types of the original that the port must therefore provide under
  the same fully qualified name: `port.json`'s `sameNameTypes` lists them, **computed** by `port-check` from the
  linked files' semantic references to types the original declares outside the linked set (WeatherTwentyOne:
  `WeatherTwentyOne.MauiProgram`, referenced by the linked platform entry points, and `WeatherTwentyOne.App`, because
  the linked `HomeViewModel` uses `App.Current`). Each listed type is **ported, never linked**; a computed type missing
  from the list, a listed type nothing references, or a port type outside the list whose full name equals an
  original type's fails.

  **`port-check` fails on any of:**
  - an original `MauiXaml`, `EmbeddedResource` or `MauiAsset` item outside the allowlist;
  - any `*.xaml.cs` compile item outside the allowlist;
  - any linked type deriving from `BindableObject` (a page, view, cell or behaviour crossing over as "model");
  - a `sameNameTypes` violation (above);
  - any call to `LoadFromXaml`;
  - an original `InitializeComponent` or an original XAML resource id (`*.xaml` manifest resource, XamlC's generated
    type) in the **built** port assembly, other than the Windows host's (checked on the output, not the sources);
  - **any MAUI Controls view (`Microsoft.Maui.Controls.View` or a subtype, the original's or MAUI's) constructed in
    port code outside a `XamlHost` factory** — the port's UI is Reactor elements; a hand-made MAUI view is either a
    third-party host (PC10) or a workaround.
  Near-copies are a **review signal**, not a hard rule: PL13.
- **PL6. The view-model data exception is enumerated.** A view model carrying literal data the port needs (WeatherTwentyOne's
  `HomeViewModel`, 230 lines of forecast literals) is linked and read as data. `port.json`'s `dataExceptions` names
  the file, the type and the **allowed members** (`HomeViewModel.Week`, `HomeViewModel.Hours`, the constructor);
  `port-check` walks the port's semantic model and fails on any other member access of that type — in particular its
  commands (`QuitCommand`, `RefreshCommand`, …) and anything that navigates, alerts or toasts. The exception counts as
  linked (§6).
- **PL7. Linked files with UI reach** are listed in `port.json`'s `uiReach` for review: a linked file that touches
  `Shell.Current`, `Application.Current` (its `Resources`, `MainPage`, `UserAppTheme`), `DisplayAlert`/`DisplayAlertAsync`,
  toasts or snackbars (DeveloperBalance's `ModalErrorHandler`), found by a semantic scan; an unlisted one fails.
  Each entry says what the port's UI provides for it (the Reactor `Shell` builds a MAUI `Shell`, so `Shell.Current`
  is defined).
- **PL8. The original's platform folder.** The port sets `PlatformsProjectFolder` to
  `$(ParityBaselineProject)Platforms/`, so it builds with the original's manifests, entitlements, `MainActivity` (its
  `ConfigurationChanges` and theme decide what a rotation does), `AppDelegate`, `Program` and the Windows app host;
  the port's `MauiProgram` is in the original's root namespace so those entry points compile unchanged ⟨P6-1⟩. **A
  handler mapping or registration in the original that targets a ported type** (a custom view the port replaces) is
  re-targeted to the port's host of it, listed in `port.json`'s `retargeted` with its justification; mappings on MAUI
  or third-party types (DeveloperBalance's per-platform `CollectionView` handler and chart mappings) are mirrored
  unchanged.
- **PL9. One identity (909 PA4).** The port's `ApplicationId`, `ApplicationTitle`, `ApplicationDisplayVersion`,
  `ApplicationVersion` and window title equal the original's; its `MauiIcon`, `MauiSplashScreen`, `MauiFont`,
  `MauiImage` and `MauiAsset` items are the original's items with the same metadata pointing at the baseline root's
  files (PL2a).
  The installed identities and Resizetizer outputs are compared ⟨P6-2⟩.
- **PL10. The same build.** The original's `TargetFrameworks`, platform versions, RIDs and every build property that
  changes the code (PL11's list) are the port's; 909 PA5's build properties apply to both. The original's package
  references are the port's at the same versions, minus the declared **drop list** (`port.json` `dropped`: a package
  only the ported UI used — CommunityToolkit.Mvvm — each with a reason), plus Reactor.Maui's project reference.
- **PL11. `port-check`** (a new harness mode, headless, in the `headless` job, on both apps' restored projects):
  1. **Evaluated properties per TFM**, read with `dotnet msbuild -getProperty:… -getItem:… -p:TargetFramework=<tfm>` on
     the original (in its 909 PA5 closure) and the port: **the whole evaluated property set is diffed**, ignoring only
     path-valued properties (names ending in `Path`, `Dir`, `Directory`, `File` or `Root`, or values that are absolute
     paths, each listed in the report) **as paths**: where such a property names a file that exists, the two files'
     **contents are hashed and compared** instead (a manifest, a `.snk`, a linker descriptor); every difference fails
     unless `expectedDifferences` lists it.
     These must exist and be equal (a missing one fails): `TargetFramework(s)`,
     `SupportedOSPlatformVersion`, `TargetPlatformMinVersion`, `RuntimeIdentifier(s)`, `Optimize`, `Nullable`,
     `LangVersion`, `ImplicitUsings`, `InvariantGlobalization`, `PublishTrimmed`, `TrimMode`, `IsTrimmable`,
     `IsAotCompatible`, `EnableTrimAnalyzer`, `PublishAot`, `AndroidLinkMode`, `RunAOTCompilation`,
     `AndroidEnableProfiledAot`, `AndroidPackageFormat`, `EmbedAssembliesIntoApk`, `UseInterpreter`,
     `MtouchInterpreter`, `MtouchLink`, `WindowsPackageType`, `WindowsAppSDKSelfContained`, `SelfContained`,
     `ApplicationId`, `ApplicationTitle`, `ApplicationDisplayVersion`, `ApplicationVersion`, `MauiVersion`; and the items
     `Using`, `TrimmerRootAssembly`, `TrimmerRootDescriptor`, `RuntimeHostConfigurationOption`, `MauiIcon`,
     `MauiSplashScreen`, `MauiFont`, `MauiImage`, `MauiAsset` with their metadata. A difference fails, except an
     entry in `port.json`'s `expectedDifferences` with a reason the review accepts.
  2. **The resolved package graph**: every `name/version` of every target in both `project.assets.json`, equal,
     except (a) the drop list's closure, missing from the port, and (b) packages the port adds **that aren't in the
     original's graph at any version** (Reactor.Maui's own dependencies); a package in both at different versions
     always fails.
  3. **The UI boundary** (PL5), **the data exception** (PL6), **UI reach** (PL7), **re-targeted mappings** (PL8),
     **identity** (PL9), **linked ⊆ `port.json`**, **linked ∩ AutomationId patch = ∅**, **each linked file's compiled
     bytes equal the baseline root's copy** (the resolved `Compile` and asset inputs hashed against PL2a's tree), **no
     copies** (a file under `port/` byte-equal to an original file), the **usage check** (PL14) and the **escape-hatch
     inventory** (PC12).
  4. **Manifest ids** the port never declares (a static scan; the runtime check is 909 PI1's).
  Each rule has a fixture project in `tests/Reactor.Parity.Tests` that breaks it once and must fail.
- **PL12. The original's baseline.** A named baseline change (§12 A909-4) is part of the baseline root (PL2a), so it
  reaches the original's closure and every linked item alike (a package version through PL10, a source fix through
  the linked file); it is listed with its hash in every report's header.
- **PL13. Near-copies: a review signal, never an automatic failure.** `port-check` reports port members similar to
  original members (UI **and** non-UI files, so a reimplemented repository shows too): identifiers and literals are
  first normalized (renamed consistently), members shorter than about **80 tokens** are skipped, and each port member is
  compared with each original member (the longest common token subsequence over the shorter). Members at **≥ 85 %**
  (likely a transcription) and at **40–85 %** are **flagged**, each needing a **reviewed justification** in `port.json`'s
  `similar` that the cross-model port review must accept; an unjustified flag blocks the gate through the review, not
  through `port-check`. Below 40 % is silent. **Automatic rejection stays only for the semantic UI-boundary violations**
  of PL5. The bands are calibrated on maui-samples' `10.0/` against `11.0/` copies of the same apps (transcriptions by
  construction) and on the pilot's own port (independent), and tested on fixture pairs.
- **PL14. The usage check (no reimplementation).** The linked types and members the original's UI uses (from its UI
  files' semantic model: `ProjectRepository.ListAsync`, `SeedDataService.LoadSeedDataAsync`, `Calculator.Calculate`, …)
  must be used by the port too, minus `port.json`'s `unusedLinked` entries, each with a reason (a member only the
  dropped MVVM code reached); a missing use fails — the port called its own copy, or skipped the original's logic.

## 4. Porting conventions (PC)

- **PC1. Components.** The original's pages and custom views become `Component`s (or functions returning elements),
  named after the original (`MainPage`, `CurrentWidget`) so the comparison maps screen to screen; several components
  may share a file.
- **PC2. State.** A code-behind field or observable property that drives rendering is `UseState` (or `UseReducer`
  when several change together, as Calculator's entry state machine does); one that doesn't render is `UseRef`;
  derived values are computed in `Render` (`UseMemo` when costly); effects on mount or on a key (a page model's
  appearing load, a timer) are `UseEffect` with their cleanup; background updates use `threadSafe: true`.
- **PC3. Page models become hooks over the linked data layer.** A page model's data calls are made unchanged from the
  port's components (or from a small app store they reach through `UseService`); its MVVM mechanics are not ported;
  display logic it computes (DeveloperBalance's chart data) is re-expressed beside the component that shows it. The
  one exception is PL6's enumerated data exception.
- **PC4. Navigation keeps the original's shape**, because the chrome is pixel-compared: `AppShell` becomes Reactor's
  `Shell` with the same items, structure, behaviours, titles, icons and route pages; a `NavigationPage` stack becomes
  `NavigationStack`; modals stay modals. Query-parameter routes become typed route records; a back with a result
  (`..?refresh=true`) becomes app state the destination reads, then `GoBack()`. Idiom-dependent shells branch on the
  same `DeviceInfo.Idiom` test.
- **PC5. Services.** The port's `MauiProgram` registers the same linked services with the same lifetimes and platform
  implementations, and mirrors line for line everything else the original's does (fonts, toolkit `Use…()`/`Configure…()`,
  handler mappings, PL8); components use `UseService<T>()`.
- **PC6. Resources as checked C# tokens.** A resource dictionary becomes a static `Tokens` class by the original's key
  names and `ElementStyles` for its implicit and keyed styles; `AppThemeBinding` becomes `AppThemeValue.Of`;
  `OnPlatform`/`OnIdiom` become the same C# branch. The **token parity test** per app (headless) parses the original's
  dictionaries and checks that every key the port names resolves to the same value **and that every implicit or keyed
  style the port ports has the same setters** (property and value, per theme branch and visual state) as the original's
  style for that type (m1); keys and styles the port doesn't use are listed, not failed.
- **PC7. Fonts, images and icons** are the original's files through PL9's items, by the same aliases and names; glyph
  classes (`IconFont.cs`, `FluentUI.cs`) are linked.
- **PC8. One registry: direct.** Every port runs on the direct registry (`UseReactorDirectViews()`,
  `DirectHandlers.CreateRegistry()`) and **only the direct registry gates** (Q2). The Controls registry is a launch
  switch of the same port (`PARITY_REGISTRY=controls`) run nightly as characterization; its findings are filed as
  *renderer findings (Controls)*, labelled apart from the gate's. **`PARITY_REGISTRY` is forbidden in gate mode**: the
  port reports its registry on a hidden launch element as ParityFixture does (909 rev 3.11's launch check), and a gate
  run whose port isn't `direct` fails as a `launch` failure.
- **PC9. AutomationIds**: every manifest id on the same page, through `.AutomationId(…)`, page `AutomationId` and the
  same bound-key rules (909 PI4; §12 A909-2 for ids assigned in a repeated view's constructor, on the view itself —
  `this.AutomationId = …` or a bare `AutomationId = …` — or on its members); no other id in the manifest's prefix.
- **PC10. `XamlHost` for third-party types only.** Syncfusion's chart, shimmer, pull-to-refresh and segmented control
  and CommunityToolkit's views are hosted with `XamlHost` (typed props, under an `ErrorBoundary`), configured as the
  original configures them; `port-check` fails a `XamlHost` whose created type is a MAUI or an original type. A toolkit
  the original uses only for MVVM or XAML conveniences is dropped (PL10).
- **PC11. Platform-specific UI code** keeps the original's condition (`#if`, `DeviceInfo`, `OperatingSystem`); linked
  platform code is reused as is.
- **PC12. No workarounds, and an inventory of every escape hatch.** A port never compensates for the renderer. The
  escape hatches — `.Set(…)`, `.OnMount(…)`/`.OnUnmount(…)`, `XamlHost`, `#if`, `OperatingSystem.Is…`/`DeviceInfo`
  branches, any access to `Handler`/`PlatformView`, and **numeric literals that appear nowhere in the original's UI
  sources** (XAML attribute values, code-behind, styles, resource dictionaries) — are inventoried by `port-check` from
  the port's syntax trees; **each needs a `// original: <file>:<line>` tag** naming the original line it mirrors, and
  the tag is checked against the baseline root at the pinned SHA: the line must exist **and contain the construct or
  literal it mirrors** (the same numeric literal's value; the same `#if` symbol; the same platform or idiom name in an
  `OperatingSystem`/`DeviceInfo` test; for `.Set`, `.OnMount`, `XamlHost` and `Handler` access, the property, event,
  type or member the port touches). An **untagged or mis-tagged entry fails**. The inventory is in the report and the
  cross-model review reads every entry.
- **PC13. Bugs, in three classes** (the known ones per app are in §7):
  1. **App-logic quirks are reproduced**: the original is the oracle, and a port that "fixes" one fails parity.
  2. **A MAUI framework defect the renderer doesn't have** (MAUI draws or behaves wrongly, Reactor doesn't) is an
     approved difference (909 PO10) citing the MAUI issue; the renderer isn't made worse to match it.
  3. **Crashes and data loss are never reproduced**: the affected flows are skips with an **expiry** (a date or a
     pinned-original move) and an owner's approval, or a **named baseline change** (§12 A909-4): a package version
     where an upstream release fixes it, or — **only for a class-3 defect in linked non-UI code** — a **source** change,
     which needs characterization evidence of the defect, a fixture that fails without the change, the owner's
     approval, an upstream fix on the owner's pending-approval list, and an **expiry when the pinned original moves**;
     `patch-check` verifies exactly its listed edits. A baseline change is never used for UI code (that is ported).
  A quirk worth fixing upstream is listed as *pending approval*, never filed by the implementer.

## 5. Performance (PP)

Spec 909 §10.3's hooks become real (launch-to-first-id, step latency, memory) and a `perf` mode compares startup,
memory and scrolling. **A fixed "no worse" margin judges the port; the original's own noise, measured in the same
session, decides only whether that judgement can be made.**

- **PP1. What is judged.**
  - **Start:** (a) *ready*: from the launch command to the first observation of the app's `perf.readyId` (an id
    `app.json` names that appears only once the start page's content is loaded — Calculator's display, WeatherTwentyOne's
    current temperature, DeveloperBalance's first seeded project card), polled at a fixed interval recorded in the
    report; and (b) *visually ready*: driver-free, the time of the first frame of a **screen recording** started with
    the launch that matches the run's settled launch capture (the flow's first checkpoint, same session) under that
    capture profile's PX thresholds (909 PX6–PX7), cropped to 909 PX1's capture region ⟨P6-11⟩. Both are judged.
    The **platform's own metric** — Android `am start -W` `TotalTime`, Mac Catalyst `xctrace` *App Launch* phases
    ⟨C11⟩, the Windows window's handle, visibility and uncloaking ⟨C9⟩ — is **reported, never judged**: it stops at a
    frame the app may not have drawn yet.
  - **Memory:** the platform's figure, named as the platform names it (m4): Android **TOTAL PSS** (proportional set
    size, `dumpsys meminfo`); iOS simulator and Mac Catalyst **`phys_footprint`** (`footprint`); Windows **private
    bytes** (`PrivateMemorySize64`, the process's private commit; the working set reported beside it). Read at the
    settled first checkpoint and at the main flow's end; both judged.
  - **Scroll cost:** the app process's CPU time during a scripted scroll, per gesture (Android `/proc/<pid>/stat`
    utime + stime, Apple `proc_pid_rusage` user + system, Windows `TotalProcessorTime`). Judged **only on a
    measurement PP6 makes valid** (its scrolling work proven independently).
  - **Smoothness:** judged **only with presentation evidence** — Android `gfxinfo framestats` (janky share, p90, p99
    frame time), Mac Catalyst *Animation Hitches* (hitch-time ratio) ⟨C12, P6-5⟩, Windows the compositor's frame
    events if ⟨P6-6⟩ passes. Where there is none (the iOS simulator ⟨C12⟩; Windows without P6-6), smoothness is
    **unjudged** (PP6). **CPU time is never a smoothness pass.**
- **PP2. Install, reset and the binary.** Fresh-install and process-cold starts are different states, separated:
  - **Switch:** where the two apps share an identity (iOS, Android: 909 PA4, one installed at a time) switching from
    one app to the other is an uninstall and an install; on Mac Catalyst and Windows it is launching the other build's
    path. Every switch is followed by **W = 2 warm-up launches**, discarded (first-launch compilation and caches: the
    first Android launch after an install is 1.2–3.3× the rest ⟨C7⟩; Mac and Windows 1.6–2.3× ⟨C8, C9⟩).
  - **Perf reset** before every launch, without reinstalling: Android `am force-stop` + `pm clear`; iOS simulator
    terminate + the data container emptied (`simctl get_app_container … data`: its `Documents`, `Library` and `tmp`
    contents); Mac Catalyst terminate + 909 PR1's container, defaults and saved state; Windows terminate + 909 PR1's
    data directories. The same reset for the original and the port, for A/A and O/P alike. ⟨P6-10⟩ proves a perf-reset
    launch after the warm-ups is **not** a first-launch state (its start distribution equals a plain restart's within
    the precision, and differs from the first launch after install).
  - **The binary's hash** (the APK, the app bundle's executable and managed assemblies, the Windows app directory) is
    recorded at every measured launch and must equal the build's recorded hash; a mismatch fails the run.
- **PP3. Triplets in one session.** One session on one host runs **N = 10 triplets O–P–O′** (O and O′ the original,
  P the port; each element a switch, the warm-ups, a perf reset and one measured launch, scroll script included where
  measured), the order of the two O positions alternating between triplets. Per triplet, `dᵢ = Pᵢ − (Oᵢ + O′ᵢ)/2` (the
  port against the bracketing originals) and `aᵢ = O′ᵢ − Oᵢ` (A/A). The A/A is never taken from another session or VM.
- **PP4. Statistics.** For `d` and `a`: the **Hodges–Lehmann** estimate (the median of the Walsh averages) and its
  **95 % interval from the Wilcoxon signed-rank** distribution (exact for N ≤ 20). The margin `M` is fixed per measure:
  **start 5 %** of the originals' median **with a 20 ms floor**; **memory 5 % with a 2 MB floor**; **scroll cost 10 %**
  (floor: the instrument's resolution); smoothness **janky share +1 point, p90 +1 ms, p99 +2 ms, hitch ratio +1 ms/s**.
  Noise never widens `M`.
- **PP5. Judged or unjudged; the verdict.**
  - A measure is **judged** on a platform when its A/A interval's half-width is at most `M/2` (the session can resolve
    a difference of `M`); else it is **unjudged**. N may be raised once to 20 to reach the precision (recorded).
  - Judged: **pass** when the upper end of `d`'s interval is ≤ `M`; **worse** otherwise (the port must show it is not
    worse); **better** is reported when the upper end is < −`M`.
  - **Unjudged is not a pass.** It needs an owner record per measure and platform (909 PO10's format, the precision
    reached and why); **each app needs at least one judged start, one judged memory and, if it scrolls, one judged scroll
    cost** on some platform, or its gate fails.
  - **Labels:** Android on the emulator is *emulator (SwiftShader, software rendering)* for smoothness; iOS is
    *simulator (JIT, host GPU)* for every measure (m5); neither is a device claim.
- **PP6. Scrolling does the same, proven work.** `app.json`'s `perf.scroll` names the container, the gesture script
  (N flings down, then N up, at a fixed speed, driven identically) and the **identity read** at each point: a bound key
  (909 PI4.1) where the list has one, else **the last visible viewport slot's text** (PI4.2; WeatherTwentyOne's
  next-24-hours list: the last visible `w21_hour` slot's hour text). **"Visible" means at least 50 % of the element's
  rectangle inside the container's viewport**, for both apps alike. A scroll measurement is valid only when, in both
  apps and every measured run:
  1. the identity read **after the downward flings differs from the one before them** (the list moved), and the
     identity after **each leg** (the downward flings, the upward flings) equals between the apps;
  2. the same number of gestures was delivered;
  3. **where frames are observable** (PP1's presentation evidence), the frame counts are within **10 %** and, for
     percentile verdicts, **≥ 300 frames** per run (else only the janky share or the hitch ratio is judged). Where frames
     aren't observable, frame counts are **not observed** — never compared as two zeros.

  **Scroll cost (CPU) is judged only on a valid measurement** — scrolling work independently proven by 1 and 2 — and
  never stands in for smoothness. An invalid measurement is a harness failure, never a pass.
- **PP7. Positive controls at 2×.** A control build of the original per app, selected at launch (as ParityFixture's
  mutants are), adds a cost sized from the calibration at **2 × M** for each judged measure (a busy wait before the
  first page; a retained allocation; a busy wait per scroll frame). Each must be **worse** on its measure on every
  platform where it is judged ⟨P6-8⟩; the same build with the cost at **0.25 × M** must **pass** (the margin isn't
  hair-triggered).
- **PP8. Hosts.** Hosted runners are used where PP5's precision is reached. **Apple's fallback is this Mac under the
  lock, per measure** — a perf-only exception to 909 PR6 with its provenance (head SHA, fingerprint, binary hashes,
  both apps in one session, the lock's journal line); **Windows' fallback is the Dev Box** (spec 908 §2) when available,
  otherwise unjudged with a record; Android's is 909 PR6's. **Hosts are never mixed within a triplet.**
- **PP9. Budget.** Start and memory: 10 triplets × 3 switches × (install ≤ 40 s + 3 launches ≈ 25 s) ≈ 33 min; a scroll
  script adds ≈ 30 s per element (≈ 15 min). Perf is its own job per app and platform (≤ 60 min, split start/memory from
  scroll if needed), run for an app's gate and nightly, never on every push; the pilot measures it (as 909 V-13).
- **PP10. The report.** Per measure and platform: the originals' and the port's medians, `d`'s estimate and interval,
  the A/A half-width, `M`, judged or unjudged, the verdict and its label; every *better* and *worse* carries a one-line
  cause in `differences.md`, a *worse* its fix PR or approval, an *unjudged* its record.
- **PP11. Tests.** Headless: Hodges–Lehmann and the signed-rank interval against published tables; the verdict's
  branches at, under and over `M`; judged/unjudged at the precision edge; the floors; PP6's validity rules; the parsers
  on recorded samples (`am start -W`, `meminfo`, `gfxinfo`, `footprint`, `xctrace` exports, screen-recording
  timestamps). Mutants, each caught by a test: an unpaired comparison; noise widening `M`; unjudged counted as a pass;
  the validity check skipped; an unchanged identity after the downward flings accepted; unobservable frame counts
  compared as equal zeros; scroll cost judged without proven work; the verdict on means; a first-launch run counted.
- **PP12. What the pilot proves.** Calculator has nothing to scroll, so the pilot proves start and memory (P6-7, P6-8,
  P6-10, P6-11 for those measures); **the scroll premises (P6-5, P6-6, P6-12) are proven on WeatherTwentyOne**, or on a
  dedicated scroll page of ParityFixture if WeatherTwentyOne's lists can't meet PP6.

## 6. Code size and readability (LC)

Reported, not required: the gate needs the report, not an improvement. **A worse rubric score needs an explanation and
the owner's approval.**

- **LC1. What is counted.** For the port, **every non-generated compile input of its compilation, wherever it lives**
  (port sources, any helper outside `port/`), excluding linked original files (identical on both sides, listed) and
  generated files (`obj/`, `*.g.cs`, the linked glyph classes). For the original, its UI files by PL5. **DSL additions
  made during the wave** (factories, modifiers, helpers added to Reactor for a port) are listed separately with their
  size: they are library code, not app code.
- **LC2. Units, apart.** SLOC (non-blank, non-comment lines), bytes, and tokens **per language** (C# syntax tokens;
  XAML elements, attributes and markup extensions), each reported separately with its caveat (a XAML attribute and a C#
  token aren't the same unit); **tokens are not the headline**.
- **LC3. Shipped and reachable.** The **headline is the original's used subset** (Q6): the resources its pages reference
  (`StaticResource`, `DynamicResource`, code lookups by key), the implicit styles whose target types (or subtypes) the
  app instantiates, their visual states and both theme branches, and the pages, views and converters reachable from
  its shell. The as-shipped counts (the template's unused styles included) are reported beside it. The reachability
  analysis uses patch-check's XAML parser and is tested on fixture dictionaries.
- **LC4. Structural facts per screen:** the files a reader opens to understand it; bindings and converters against
  their port equivalents; string-typed indirections (binding paths, resource keys, route strings); maximum nesting
  depth; the escape-hatch count (PC12).
- **LC5. The rubric, both apps.** Both families score **the original and the port** on five criteria, 1–5, with
  anchors:

  | Criterion | 1 | 3 | 5 |
  |---|---|---|---|
  | Locality | a screen's behaviour is spread over four or more files with string links between them | two or three files, some indirection | one place reads top to bottom |
  | State flow | state is mutated from several places with no visible owner | owners are findable but changes are indirect (events, messaging) | each value's owner and every change are visible where used |
  | Naming and structure | names don't say what things are; units are far too big or too small | mostly clear | names match the domain and the original; units sized to one idea |
  | Idiom | the framework is fought (imperative pokes, duplicated logic) | mostly idiomatic, some workarounds | idiomatic throughout (MVVM done well; Reactor's hooks and modifiers), no workarounds |
  | Faithfulness | behaviour added or lost | small unexplained differences | the same behaviour, nothing hidden |

  Each score carries a one-line reason; a criterion where the port scores below the original needs an explanation and
  the owner's approval.
- **LC6. The report** — `parity/apps/<app>/port/REPORT.md` at the app's gate: the parity verdict, PP10's table, LC2–LC4,
  LC5's scores, the escape-hatch inventory, the gaps and the flip ledger (§8), the spoken-output check (909 PO9).

## 7. Determinism and interaction inventories

Per app: each source of nondeterminism with how it reaches the screen, its fixture or rule and the evidence (909
§10.2's rules: a fixture applied identically to both apps, a settle rule, or an owner-approved coverage record;
masking a core feature is not parity); then the **interaction → flow inventory** (reviewed in the app's PR: every
interaction maps to a flow and an observation, or to a coverage record saying why it can't be observed); then the
**known quirks** by PC13's class.

**Across apps.** App-raised dialogs (alerts, action sheets) are observed and answered (§12 A909-5). **Toasts and
snackbars are observed** (decision 6): on Android through UiAutomator2's toast capture (CommunityToolkit's Android
toast is a system `Toast`) and on Apple through the in-app view CommunityToolkit adds (in the page source); their
text is compared as text, and checkpoints wait them out only for pixels ⟨P6-13⟩. Each app with toasts gets an
**omission mutant** (a port that shows no toast) which the observation must catch on Android and Apple. **On Windows**
the original's `DisplayToastAsync` returns early, and a Windows toast (a WinUI overlay or a notification) may not be
observable through WinCore, so the "no toast" assertion would be vacuous: instead the port's matching early return is
an escape-hatch entry tagged to the original's line (PC12), and Windows toasts are a **coverage record** (not
compared, with that reason).

### 7.1 Calculator

| Source | Reaches the screen | Covered by | Evidence |
|---|---|---|---|
| Culture | `double.TryParse` and `ToString("N0"/"N2")` format the display (group separators, the decimal point) | the harness's pinned locale (909 PR3) | `MainPage.xaml.cs`, `Calculator.cs`; ⟨C3, C4⟩ (nothing changes at rest) |
| Button press visuals | the pressed state while a tap lands | checkpoints settle after the tap (909 PF5) | — |
| Clock, random, network, stored data, timers | none | — | the sources |

No fixture is needed. The model is `Calculator.cs` (38 SLOC, linked); the state machine is ported (PC2).

**Interactions → flows.**

| Interaction | Flow | Observed |
|---|---|---|
| digits 0–9, `.` | `digits` (new), `arithmetic` | the display's text; the history label |
| `+ − × ÷`, `=` | `arithmetic`, `operators` | display and history texts |
| `C` | `arithmetic` | display `0` |
| `+/-`, `%` before an operator (state 1) and after `=` (state −1) | `operators`, `negate-percent` (new) | display text (both the working and the no-op case, PC13) |
| `÷ 0` | `edge-cases` (new) | the display (`∞` under N0) |
| consecutive operators, a leading `0`, a leading `.` | `edge-cases` | display and history |
| theme | `theme` (909 `SetTheme`, Android and iOS launch-in-theme; Mac and Windows on CI runners) | pixels, theme sentinels |
| rotation (phones), resize (Windows) | `rotate` / `resize` (new) | pixels, layout |
| back | Android's Back leaves the app (single page): observed as the app no longer foreground, both apps | navigation (`pages` empty) |

**Known quirks (class 1, reproduced):** a leading `0` stays (`0` then `5` shows `05`); a first `.` shows `.` with no
leading zero; `N2` formatting sticks after a `.` until `C`; `+/-` and `%` do nothing after `=` (they act only in state
1); `=` re-reads the display when the second operand is 0; the history label shows raw `double` text. None of class 2
or 3 is known.

### 7.2 WeatherTwentyOne

| Source | Reaches the screen | Covered by | Evidence |
|---|---|---|---|
| Clock: `DateTime.Now.AddHours(1…23)`, `DateTime.Today.AddDays(1…7)` in `HomeViewModel` | the next-24-hours labels (`{0:h tt}`) and daily labels (`{0:ddd}`); never minutes | 909 V-12 (1), the per-launch time-zone offset (`clockHour: 10`), proven in phase 5 (PC-fx) | `HomeViewModel.cs:51–280`; ⟨C5⟩ |
| `Random` in `WeatherModel` (`ChanceOfPercipitation`) | **nothing**: no binding reads it | inert; the port must not render it either | `WeatherModel.cs:15,57`; no XAML reference |
| `Random` + `System.Timers.Timer(300)` in `WindLiveWidget` (non-phone idioms only — tablet and desktop; `HomePage` hides it on phones) | the wind needle's rotation (one of four angles, every 300 ms, a 50 ms spring) **after the first tap**: the XAML wires only `OnTapped`, which **starts** the timer (never on Android) and **never stops it**; the toggle handler `TapGestureRecognizer_Tapped` is wired to nothing | the `wind` flow (below): before the tap §12 A909-6's oracle says **still**, after it **moving** (and, at later checkpoints, still moving); the needle is a **narrow approved mask** for pixels, allowed only once P6-16 proves the original satisfies the oracle | `WindLiveWidget.xaml:7`, `WindLiveWidget.xaml.cs:13–59`, `HomePage.xaml:45–57`; ⟨C3, C4⟩ |
| Favorites' entrance animation (300 ms, then 800 ms fades 50 ms apart) | the cards' opacity after the page appears | settle (909 PF5) | `FavoritesPage.xaml.cs:14–29` |
| `WidgetsPanel` fades (desktop) | a panel item's opacity after a tap (≈ 2.1 s sequence) | the `widgets` flow settles after it | `WidgetsPanel.xaml.cs:10–20` |
| The Map tab's `WebView` (`embed.windy.com`) | the Map page | phase 5's approved exclusion | `MapPage.xaml:16–22` |
| `WeatherService.GetWeather` (`HttpClient`) | nothing: never called by the UI | inert | `WeatherService.cs:26–38` |
| Tray icon and notifications (Windows, Mac Catalyst) | a tray or menu-bar icon; a notification only on its click | linked platform code; the tray's click isn't reachable through the drivers: a coverage record | `Platforms/*/TrayService.cs` |
| Culture; idiom | `h tt`, `ddd`; tabs on phone, a locked flyout elsewhere | the pinned locale; per-idiom flows (909 PF4) | `AppShell.xaml.cs:9–12` |

The forecast literals are PL6's data exception (`HomeViewModel`: `Days`, `Hours`, the constructor).

**Interactions → flows.**

| Interaction | Flow | Observed |
|---|---|---|
| tabs (phone) / flyout items (desktop): Home, Favorites, Settings | `navigation` (phase 5's, extended) | navigation (pages, tab, title) |
| Map tab | — | excluded (network), the approved record |
| Favorites: search text, a card's tap | `favorites` | the cards' bound-key ids and texts (909 PI4) |
| Settings: units Imperial / Metric / Hybrid | `settings-units` | the check marks' state, the temperature text |
| Settings: theme Default / Dark / Light (a runtime switch in the app) | `settings-theme` | radio states; pixels; theme sentinels |
| Settings: Support → action sheet → a choice → alert | `support` | the sheet's and alert's texts and buttons (A909-5) |
| Settings: Sign Out → alert | `sign-out` | the alert's texts and buttons |
| Home: wind widget tap (desktop; a second tap changes nothing in the original) | `wind` | A909-6 on the needle: still before, moving after, still moving after a second tap; the approved mask |
| Home: widgets panel tap (desktop) | `widgets` | settled pixels after the fade |
| Home: the next-24-hours list scrolled (phone) | `scroll` | items by viewport slot (909 PI4.2), the last visible slot's hour text per leg; perf's scroll measure (PP6, P6-12) |
| theme (`SetTheme`), rotation (phone), resize (Windows) | `theme`, `rotate`, `resize` | pixels, sentinels, layout |
| back | Shell tabs have no back; Android's Back from a tab leaves the app | navigation |

**Known quirks (class 1):** the wind widget's timer, once started, never stops (the toggle handler is unwired) and
never starts on Android; `GetDirection` never picks the last of the five angles; the daily list repeats the same
seven days twice; Favorites lists the locations reversed; Home's refresh, location and quit commands do nothing.

### 7.3 WordPuzzle

| Source | Reaches the screen | Covered by | Evidence |
|---|---|---|---|
| `new Random()` in `OnRandomizeButtonClicked` (100 × two random shifts) | the whole board after *Randomize*; whether a win is reachable | **A909-1, the seed seam** (approved): the one listed site gains `909`; the port uses the same literal and consumes the generator in the same order, so the boards are identical; P6-15's A/A control | `MainPage.xaml.cs` |
| `Dispatcher.StartTimer(1 s)` + `DateTime.Now` | the time pill: `00:00:00`, then the elapsed `h:mm:ss`, **ticking by the second** from the shuffle's end until the win | **A909-3, the anchored elapsed-timer oracle** (approved) | ⟨C6⟩ |
| Tile animations (100 ms per tap, 25 ms per shuffle step; the win's scale and rotation, 150 ms steps, 1.5 s pause) | tiles mid-move | settle (909 PF5); checkpoints after animations | `MainPage.xaml.cs`, `GameSquare.cs` |
| `SizeChanged` layout | portrait: the stack vertical; tile size | `rotate` / `resize` | `OnStackSizeChanged` |
| Per-platform font multipliers and number sizes (`#if`) | tile letters and numbers | kept, tagged (PC11, PC12) | `MainPage.xaml.cs`, `GameSquare.cs` |
| 15 tiles created in a loop | each tile's letter, number and position | **A909-2** (approved): ids assigned in `GameSquare`'s constructor from `Index` | `MainPage()`; ⟨C6⟩ (letter and number per tile) |

**Interactions → flows.**

| Interaction | Flow | Observed |
|---|---|---|
| a tile tap that slides one tile, a row or a column; a tap that slides nothing | `slides` (from the solved start board) | each tile's position (its rectangle by id) and texts; pixels |
| *Randomize* (the button disabled while shuffling) | `shuffle` | the seeded board (tile positions), the button's enabled state, the timer from `00:00:00` (A909-3) |
| solving the seeded board (a tap sequence computed offline and replayed at runtime) → the win animation (letters become `CONGRATULATIONS`, then back) | `win` | tile texts at each stage, the timer frozen after the win (A909-3) |
| theme, rotation, resize | `theme`, `rotate`, `resize` | pixels, layout |

**Known quirks (class 1):** a second *Randomize* while playing starts a second timer and both write the label each
second (it alternates between two elapsed times) — flows don't press it twice, and it is listed as an uncovered
interaction with the owner's record; taps during an animation are ignored (`isBusy`); the win is checked only while
playing.

### 7.4 DeveloperBalance

| Source | Reaches the screen | Covered by | Evidence |
|---|---|---|---|
| Clock: `DateTime.Now.ToString("dddd, MMM d")` in `MainPageModel` | the dashboard's title (weekday, month, day; no time) | 909 V-12 (1), the time-zone offset fixing the date | `MainPageModel.cs:36`; ⟨C2a⟩ (`Saturday, Jan 2`, iOS) |
| SQLite (`AppSQLite.db3`) seeded from the packaged `SeedData.json` (4 projects, 12 tasks, 4 categories, 5 tags) when the `is_seeded` preference is absent | every project, task, category and tag | **909 PR1's reset** makes every flow start from the same seed through the app's own path; the port links the same repositories, `SeedDataService` and `SeedData.json` | `MainPageModel.cs:86–98`, `SeedDataService.cs`; ⟨C2a, C18–C20⟩ |
| `SeedDataService.ClearTables` is `async void` and not awaited | **nothing**: every call on its path completes synchronously with the pinned Microsoft.Data.Sqlite, so the `DROP`s finish before the inserts ⟨C21⟩; full seed 10/10 fresh on Android, Mac, iOS, 20/20 on Windows (at 30 s), 10/10 reset-after-write on Android ⟨C18, C19, C21⟩ | **a guard test** (headless, the original's pinned package versions): each call on the drop path completes synchronously — it fails if a package upgrade (909 PA8) makes the unawaited call able to interleave | `SeedDataService.cs`; ⟨C21⟩ |
| Seeding time | the dashboard fills once seeding ends — **over 12 s** on the hosted Windows runner in 2 of 20 starts ⟨C21⟩ | checkpoints settle (909 PF5) on the seeded rows' ids (the first project card's bound key) before observing; on Windows the launch and settle timeout is **at least 30 s** | ⟨C21⟩ |
| Writes during a flow (add, complete, delete, reset) | later screens | deterministic given the same steps | the repositories |
| Syncfusion `SfShimmer` while loading, the chart, `SfPullToRefresh`'s spinner | the chart card while loading; the refresh indicator | settle (909 PF5) | `CategoryChart.xaml`, `MainPage.xaml` |
| Toasts (CommunityToolkit, 5 s; none on Windows by the original's own early return) after saves, deletes, adds and resets | a toast | **observed** (above); omission mutants | `AppShell.xaml.cs:36–46` |
| Theme: the flyout footer's segmented control sets `UserAppTheme` | the whole app | 909 `SetTheme` at launch, and the in-app switch in a flow | `AppShell.xaml.cs` |
| Culture; idiom and platform | the date's names; `OnIdiom`/`OnPlatform` layouts and `MauiProgram`'s handler choices | the pinned locale; per-idiom flows; PL8 | `ProjectDetailPage.xaml:121,142,153`, `MauiProgram.cs:18–32` |
| **The baseline**: Syncfusion.Maui.Toolkit 1.0.12 crashes at launch on Android (syncfusion/maui-toolkit#436) | — | **A909-4, the named baseline change to 1.0.13**; Android in scope ⟨C17⟩ | ⟨C2, C2a, C17⟩ |

**Interactions → flows.**

| Interaction | Flow | Observed |
|---|---|---|
| flyout: Dashboard, Projects, Manage Meta; the theme segmented control | `navigation`, `theme-switch` | navigation; pixels; sentinels |
| dashboard: pull to refresh | `refresh` | the spinner settled, the seeded rows |
| dashboard: a project card → project detail; back | `project-detail` | navigation (pages, back), texts |
| dashboard: a task's check box (complete); *clean tasks* (shown once one is complete) | `complete-clean` | check states, the clean button's visibility, the chart's counts |
| dashboard: a task → task detail; the add button → a new task | `task-detail` | texts, navigation |
| project detail: name, description, icon, category, tag chips (toggling persists at once), save, delete, add / complete / clean a task | `project-edit` | texts, chip states, toasts |
| task detail: title, completed, project picker, save, delete (enabled only for an existing task) | `task-edit` | texts, states, toasts |
| Manage Meta: edit, add, delete and save categories and tags (title and colour); *Reset App* | `meta-edit`, `reset` | entries' texts, toasts, the reseeded rows |
| an error alert (`ModalErrorHandler`) | — | not reachable by a flow without a fault: a coverage record |
| theme (`SetTheme`), rotation, resize | `theme`, `rotate`, `resize` | pixels, layout |

**Known quirks:** class 1 — toasts never show on Windows (`DisplayToastAsync` returns early); the tag chips persist on
toggle, before *Save*; `ClearTables` is `async void` but harmless with the pinned packages (⟨C21⟩, guarded). Class 3 —
Syncfusion 1.0.12's Android crash, resolved by A909-4's package change (not reproduced).

## 8. The gap process (PG)

- **PG1. What a gap is.** A difference the harness shows (or a declaration the port can't make) whose cause is Reactor:
  the renderer renders, lays out, themes, exposes or behaves differently from MAUI for the declaration that expresses
  the original's intent, or the DSL can't express it. The port's own mistakes are fixed in the port. A missing
  convenience the port can express another way is an ergonomics note (LC6), and any DSL addition is listed (LC1).
- **PG2. Recorded, with the flip ledger.** `parity/apps/<app>/gaps.md` holds two tables.
  1. **Gaps:** `G-<app>-n`, the failing flow, checkpoint, oracle and platforms, the minimal Reactor declaration against
     the minimal MAUI one, the cause, the fix branch and PR, its state.
  2. **The checkpoint-flip ledger:** every commit on the app branch that turns a failing checkpoint × oracle × platform
     green, found mechanically by comparing the reports before and after it (a `flips` harness mode over two
     `report.json`s), with the implementer's classification — *port fix* (the port was wrong), *renderer fix* (a gap PR,
     named), *harness fix*, *flow change* (reviewed) or *approved difference* — and the commit's diff summary. The
     cross-model review of the port's code **audits the ledger against the diffs**; an unclassified flip fails the gate.
- **PG3. Fixed in the renderer, with a fixture that fails without the fix**, on `maui/gap-<topic>` from the integration
  branch (`maui/integration-4`, or its successor): a headless test where the cause is pure logic, else a device
  fixture whose oracle is **plain MAUI with the same declaration** (the pattern of #40's
  `RootAutomationId_*_AsPlainMaui`) with a positive control; the failing run on the unfixed renderer cited in the PR;
  CHANGELOG and spec 902/904 rows; the usual review. A gap PR never touches a port.
- **PG4. A pending gap fails the gate.** Until the fix is in the app branch's base, the port keeps the faithful
  declaration; the failing checkpoint shows as *pending gap* `G-<app>-n` (a record in `differences.md` naming the PR,
  stale once the checkpoint passes), **and the app's gate fails** while any is pending.
- **PG5. Branches and stacking.**
  - `maui/phase-06-ports` stacks on `maui/phase-05-parity` (this spec, then the shared machinery);
  - `maui/port-calculator`, `maui/port-weathertwentyone`, `maui/port-developerbalance`, `maui/port-wordpuzzle` each
    stack on `maui/phase-06-ports` (retargeted as their bases land);
  - gap PRs (`maui/gap-<topic>`) target `maui/integration-4` or its successor;
  - an app branch may merge a gap branch **temporarily, for CI feedback only**, in a commit titled `[gap-preview]`;
    **gate evidence comes only from a head rebased onto a base that contains the gap fixes**, with no `[gap-preview]`
    commit in its history (the gate checks);
  - the **dependency DAG with SHAs** (each app branch's base, the gap PRs it needs, their merge commits) is recorded in
    the app's `gaps.md` and its PR body, and updated at every rebase.
- **PG6. Rebasing.** `maui/phase-06-ports` rebases onto `maui/phase-05-parity` as it moves (today `0e6492f17`); app
  branches follow it.
- **PG7. The backlog.** The wave's final report has one table of every gap: app, fix PR, fixture, state.

## 9. Premises (proven before what depends on them is built)

| # | Premise | Pass | Fail → | Proven in |
|---|---|---|---|---|
| P6-1 | PL3/PL8: the port builds in its own closure, with the original's platform folder outside the project directory, on all four platforms, and **the linked files compile with the original's own global usings** (its `GlobalUsings.cs` and its `ImplicitUsings` — the same evaluated `Using` items) | the Calculator port builds and launches on each platform; its output's `Info.plist`, `AndroidManifest.xml` and `Package.appxmanifest` equal the original's; `port-check`'s evaluated comparison is clean | explicit links through each platform SDK's own properties (still no copies); an evaluated difference is fixed or listed in `expectedDifferences` with a reason | the pilot |
| P6-2 | PL9: installed identity and Resizetizer outputs equal | the recorded identities equal; icon, splash and font outputs byte-equal | the item metadata fixed until they are | the pilot |
| P6-3 | Mac Catalyst's *App Launch* phases are recorded (a **reported** metric) | exported 10/10 on the hosted runner (one local run passed ⟨C11⟩; the iOS simulator has none ⟨C11⟩) | not reported there | the pilot |
| P6-4 | Windows' window handle, uncloaking and first id are recorded at 10 ms (reported) | 10/10 hosted ⟨C9⟩ | not reported | the pilot |
| P6-5 | Mac Catalyst's *Animation Hitches* judge smoothness of a scripted scroll | the hitch ratio exported 10/10 with PP6's validity ⟨C12⟩ | smoothness unjudged on Mac (record) | WeatherTwentyOne |
| P6-6 | Windows' compositor frame events give frame times of a WinUI 3 window (PresentMon doesn't ⟨C13⟩) | p90 recorded 10/10 hosted | smoothness unjudged on Windows (record) | WeatherTwentyOne |
| P6-7 | PP5's precision on hosted runners | each measure's A/A half-width ≤ M/2 with N ≤ 20, per platform | PP8's fallback host per measure, else unjudged with a record | the pilot (start, memory); WeatherTwentyOne (scroll) |
| P6-8 | PP7's controls | each 2 × M control *worse*, each 0.25 × M control *pass*, on every judged platform | the measure is redesigned | as P6-7 |
| P6-9 | LC2–LC3's counts are reproducible | the four originals' counts reproduced from the pinned SHA by the headless test | — | the shared machinery |
| P6-10 | PP2's perf reset is a process-cold, not a first-launch, state | after the warm-ups, perf-reset launches' start distribution equals plain restarts' within the precision and differs from the first launch after install (⟨C7–C9⟩ show the first launch 1.2–3.3× the rest) | the reset is redesigned per platform | the pilot |
| P6-11 | PP1's visually-ready time from a screen recording | per platform, the recording's frame timestamps are within one frame of the launch clock, and the matched frame equals the settled capture under PX, 10/10 in both apps | visually ready unjudged there (record); ready id still judged | the pilot |
| P6-12 | PP6's proven work on WeatherTwentyOne's list | the last visible slot's hour text changes across the downward flings and equals between the apps after each leg; the same gestures; where frames are observable, frames within 10 % and ≥ 300 where percentiles are judged; 10/10 | a dedicated scroll page in ParityFixture with bound keys | WeatherTwentyOne |
| P6-13 | Toasts are observed: Android's toast capture, Apple's in-app view (Windows: the tagged early return and a coverage record, §7) | each DeveloperBalance toast read with its text 10/10 on Android and Apple; the omission mutant caught there | a coverage record per platform where it fails | DeveloperBalance |
| P6-14 | DeveloperBalance's seeding is deterministic on each platform | fresh starts and reset-after-write each give the full seed 10/10 on all four platforms once settled (today: Android fresh and reset-after-write, Mac and iOS fresh, Windows fresh 20/20 ⟨C18, C19, C21⟩; Apple's and Windows' reset-after-write through the harness) | the owner's decision (PC13 class 3) | DeveloperBalance (harness legs) |
| P6-15 | A909-1's seed seam | patched launches give identical boards 10/10; unpatched launches differ; the offline tap sequence, **replayed at runtime**, solves the board in both apps | WordPuzzle waits for the owner | WordPuzzle |
| P6-16 | A909-6 holds on the original: WeatherTwentyOne's wind needle is *still* before the tap and *moving, sustained* after it; its state catalogue (≥ 50 samples) is complete with all four angles; the stop mechanics hold on ParityFixture's page | 10/10 per platform where the widget shows (tablet and desktop idioms); every mutant of A909-6 caught | no mask is approved; the needle's checkpoints wait for the owner | WeatherTwentyOne |
| P6-17 | The `ClearTables` guard (⟨C21⟩) holds and can fail | the headless guard (1) fails if the `Microsoft.Data.Sqlite`/`.Core` version it loads differs from the baseline root's `project.assets.json`; (2) proves with Roslyn over the linked files that every awaited call in `ClearTables`' call tree targets a member the probe proved synchronous (`OpenAsync`, `ExecuteNonQueryAsync`, `ExecuteScalarAsync`, `ExecuteReaderAsync`, `DisposeAsync`, the repositories' own `Init`/`DropTableAsync`); (3) passes on the pinned packages; its **positive control** runs the same completion check on a task from a deliberately blocked `TaskCompletionSource`, released only after the assertion, which must fail | — | the shared machinery, before the pilot |

## 10. Order, branches and PRs

1. **`maui/phase-06-ports` → `maui/phase-05-parity`**: this spec; then the shared machinery — `parity/apps/`'s
   `Directory.*` files (PL3), `port-check` (PL11), `loc` and `flips` modes (§6, §8), `perf` with its statistics and
   controls (§5), the token parity test (PC6), the `ParityOriginalRoot` props (PL2) — built with and proven by the pilot.
2. **Calculator, the pilot** (`maui/port-calculator` on 1): proves P6-1–P6-4, P6-7–P6-11 for start and memory, and 909
   §10.2's path end to end on four platforms.
3. **WeatherTwentyOne** (`maui/port-weathertwentyone`): Shell tabs and flyout, lists, the clock, the wind oracle
   (A909-6), the scroll premises (P6-5, P6-6, P6-12).
4. **DeveloperBalance** (`maui/port-developerbalance`): its patch, manifest and flows first (909 §10.2 steps 1–5) on the
   1.0.13 baseline (A909-4), P6-13 and P6-14.
5. **WordPuzzle** (`maui/port-wordpuzzle`): last, after spec 909 rev 3.12 is folded in (A909-1–A909-3) and P6-15.

Each app's gate: 909 §9's conditions for its flows on four platforms (100 %, or owner-approved differences and skips
with expiry), no pending gap, every flip classified, §5's verdicts (judged measures pass; unjudged ones recorded; the
minimum judged set met), the LC6 report, the cross-model review of the port's code (PC12's inventory, the flip ledger,
LC5's scores), and the manual spoken-output check (909 PO9).

## 11. Decisions and open questions

**Decided in the review of revision 0** (§0.2): Q1 — A1–A3 approved with §12's narrow rules; Q2 — the direct registry
gates, one registry for all ports, Controls nightly; Q3 — fixed margins 5 / 5 / 10 % with floors 20 ms and 2 MB and
PP4's smoothness margins; Q4 — hosted where precise, this Mac per measure for Apple (perf-only PR6 exception), the Dev
Box or unjudged for Windows; Q5 — toasts observed; Q6 — the used subset is the headline; Q7 — the Syncfusion 1.0.13
baseline change (A909-4), verified ⟨C17⟩, Android in scope, the upstream bump on the owner's pending-approval list.

**Open questions:** none blocking.

- **O1 (decided).** A909-5 (app dialogs) and A909-6 (the region activity oracle) are implemented on
  `maui/phase-06-ports` with the shared machinery and reviewed with the pilot; A909-0 to A909-4 fold into spec 909 as
  rev 3.12 (impl-5, the orchestrator coordinating).
- **O2 (resolved in rev 1.1).** Similarity is a review signal with calibrated thresholds (PL13).
- **O3 (withdrawn in rev 1.1).** Revision 1 reported DeveloperBalance's seeding race as real on Windows (C20). The
  mechanism check (⟨C21⟩) shows it isn't: the unawaited calls complete synchronously, and 20 of 20 Windows fresh starts
  hold the full seed once seeding ends (C20's read, at 12 s, was taken mid-seed). No source baseline change is proposed;
  a guard test (P6-17) watches the premise. The rule for source baseline changes stays in PC13 and A909-4 for a real
  class-3 defect.

## 12. Spec 909 revision 3.12: the amendments (text for impl-5)

The wave needs these changes to spec 909, each naming the 909 rule it amends. **A909-0 to A909-4** fold into spec 909
as rev 3.12 (impl-5; the orchestrator coordinates). **A909-5 and A909-6** are implemented on `maui/phase-06-ports` with
the shared machinery and reviewed with the pilot; their text joins spec 909 when that branch lands.

- **A909-0, PA4's wording (the port links).** PA4's "copied from the pinned original by the port's project, not
  redrawn" becomes: "**linked** from the pinned original by the port's project (MSBuild items pointing at the
  original's files, spec 910 PL4 and PL9), never copied or redrawn".
- **A909-1, PA2b: the seed seam.** A new patch kind besides AutomationIds: at a site listed in `app.json`'s
  `seedSites` (file and line), an **argument-less** `new Random()` gains exactly one integer literal argument
  (`new Random(909)`); nothing else changes. `patch-check` verifies it on the Roslyn tree (the listed site, the empty
  argument list before, one literal after, no other token changed) and fails on an unlisted site or any other change.
  The port uses the same literal at the matching site and consumes the generator in the same order. Its controls: the
  patched original launched twice gives identical boards; the unpatched original launched twice gives different
  boards (P6-15); a flow's tap sequence derived offline is **replayed at runtime** and must reach the win in both apps.
- **A909-2, PI4c: ids assigned in a repeated view's constructor.** A view type the app instantiates repeatedly in
  code (WordPuzzle's `GameSquare`) may get statements **in its constructor** of the form
  `<target>.AutomationId = string.Format("wp_tile_{0}_letter", <key>);`, where `<target>` is the view itself
  (`this`, or a bare `AutomationId = …`) or a member the constructor creates (its letter label, its number label), one
  statement per element the flows need, and `<key>` is a member on `app.json`'s `itemKeys` allowlist that the
  constructor assigns from its arguments and nothing reassigns (`GameSquare.Index`); `patch-check` verifies the
  placement, the format (a literal with one placeholder and the app's prefix) and the key. At runtime the ids must stay
  **unique after moves** (909 PI3, checked at every checkpoint).
- **A909-3, the anchored elapsed-timer oracle.** For an element that shows an elapsed time (`app.json`'s `timers`: the
  id, the original's format string, its start step and its stop step), the flow records wall-clock instants on the
  harness's monotonic clock: the **start anchor**, a bracket `[start_early, start_late]` between the **last read that
  saw *Randomize* disabled** and the **first read that saw it enabled again** (the shuffle's end lies between), and the
  **stop anchor** `stop` (the win's last tap). **Every read is bracketed**: `t_before` just before the
  driver read and `t_after` just after it. The text must match **`^\d{2}:\d{2}:\d{2}$`** (taken from the original's
  observed output, ⟨C6⟩; `00:00:00` before the start), and parse to an elapsed time `e` with
  `min(t_before, stop) − start_late − 1.5 s ≤ e ≤ min(t_after, stop) − start_early + 0.5 s` (the late end of the start
  bracket in the lower bound, the early end in the upper) — the window covers the one-second
  tick, the original's +0.5 s rounding (`(DateTime.Now − startTime) + 0.5 s`, truncated) and a slow read (Mac2's 0.5–1.4 s
  lookups, 909 K7). **After the stop anchor** the value must be **frozen**: three reads at least 3 s apart, equal to each
  other **and** within the window of `stop − start` (with the start bracket as above). Each app is checked against **its own** elapsed oracle, never the two
  runs' texts against each other; while the timer runs, the element's pixels and text are masked at checkpoints by an
  approved record (`textToo`). **Mutants** count only in runs where the start bracket is **under 1.5 s** wide (a wider
  one is recorded and the run repeated), each caught where stated: the wrong rate (2 s per second) — all platforms;
  a wrong offset (+5 s) — all; the wrong format (no leading zeros) — all; the timer started early (at the *Randomize*
  press, before the shuffle: on Android the shuffle is instant with animations off, so this mutant is caught on iOS, Mac
  Catalyst and Windows only, stated in the coverage section); ticking after the win — all; **a wrong frozen value**
  (the label frozen at the win but 3 s early) — all.
- **A909-4, PA2c: a named baseline change.** An original may carry one `baseline.patch`, separate from its
  AutomationId patch, that together with the pinned submodule forms its **baseline root** (spec 910 PL2a): the tree every
  port links from and the original's closure builds on (the AutomationId patch applied on top). Both patches' hashes
  are recorded in every report; 909 PA6 compares the baseline root's build with the original's closure's build. A
  baseline change is one of two kinds, each **named** (id, reason, the upstream issue) and listed in every report's
  header:
  1. **a package version**: only a `PackageReference`'s `Version` attribute changes, to a release that fixes a defect the
     original hits on the fork's toolchain (DeveloperBalance: Syncfusion.Maui.Toolkit 1.0.12 → 1.0.13,
     syncfusion/maui-toolkit#436, the Android launch crash); `patch-check` verifies one attribute and nothing else;
  2. **a source fix**, only for a **PC13 class-3 defect (a crash or data loss) in linked non-UI code**: it needs the
     defect's characterization evidence, a fixture that fails without the change, the owner's approval, an upstream fix
     on the owner's pending-approval list, and an **expiry when the pinned original moves**; its listed edits are exact
     (file, token range, before, after) and `patch-check` verifies exactly those and nothing else. (None exists today:
     rev 1's candidate, O3, was withdrawn, spec 910 ⟨C21⟩.)

  A baseline change never touches UI code, and an upstream fix to the pinned original (909 PA8) retires it.
- **A909-5, app dialogs.** An alert or action sheet the app raises (`DisplayAlertAsync`, `DisplayActionSheetAsync`) is
  observed and answered under a contract:
  - **Where it is read, per platform:** iOS `XCUIElementTypeAlert` (an action sheet: `XCUIElementTypeSheet`) in the
    app's own element tree; Android the app's `AlertDialog` window — `android:id/alertTitle`, `android:id/message`,
    `android:id/button1…3`, an action sheet's list items — in the app's package; Mac Catalyst the window's sheet
    (`XCUIElementTypeSheet`) with its static texts and buttons; Windows the `ContentDialog` in the app's window (its
    title, content and `PrimaryButton`/`SecondaryButton`/`CloseButton`). A dialog of another process or package is never
    the app's (909 PK3 handles it).
  - **The observation:** when a step is expected to raise a dialog, the dialog must be present and its **title,
    message, button texts and button order** observed and compared as text (the navigation signature gains `dialog`);
    a field a platform can't read is an **approved coverage loss** for that platform, never a silent pass.
  - **The step** `AnswerDialog(buttonText)` taps a button **only inside the app's own foreground dialog**, by its text;
    it fails unless exactly one button there has that text (PF2's chrome exception extended to dialogs).
  - An **unexpected** app dialog is an assertion (909 PK4).
  - **Controls** (ParityFixture's dialog page): no dialog raised; a wrong message; a wrong button set; the buttons in
    another order; the wrong button pressed (the fixture shows which was pressed); an unexpected dialog — each must fail.
- **A909-6, the region activity oracle.** `ExpectMoving(id, over)` and `ExpectStill(id, over)` sample the element's
  rectangle at a fixed interval (recorded; WeatherTwentyOne's needle: every 100 ms, a third of its 300 ms cadence) over
  `over` (≥ 3 s), k ≥ 30 samples, on each app separately, adjacent samples compared with **one calibrated comparison**
  (the capture profile's PX thresholds, 909 PX6–PX7).
  - **Still:** all samples equal.
  - **Moving, sustained:** **every window of N consecutive samples contains at least one change**, with N derived from
    the element's cadence (the needle: N = 6, two 300 ms periods at 100 ms sampling), across the whole observation —
    one transition is not enough.
  - **A state catalogue of the original.** During P6-16 the original's element is sampled at least 50 times across its
    runs and the distinct frames form a catalogue (frames equal under PX merged); the catalogue is **verified
    complete**: WeatherTwentyOne's needle must show all **four** angles `GetDirection` can pick (98°, 84°, 140°, 92°;
    its `Next(0, Length − 1)` never picks the fifth) as settled frames, or the catalogue fails. **Every port sample must
    match some catalogue frame** under PX (settled or mid-spring frames alike), never merely the paired run's samples.
  - **Masking:** the checkpoint's pixel comparison masks the element with an approved record (909 PX5), allowed only
    after P6-16 proves the original satisfies the oracle (still before the tap, moving and sustained after, 10/10 per
    platform where the widget shows) and its catalogue is complete.
  - **Stop mechanics** (a moving element that stops) are exercised on a separate ParityFixture page, not on
    WeatherTwentyOne, whose widget never stops.
  - **Mutants:** an element that never moves; one that moves before the tap; a **post-tap single burst** (a few moves,
    then still — caught by sustained motion); a **slow motion** (a move every 1.2 s — caught by sustained motion); a
    **flicker** (one frame different, then back — caught as moving where the original is still); **noise** (sub-threshold
    jitter, which must stay still); and a port whose frames aren't in the catalogue (another angle).
