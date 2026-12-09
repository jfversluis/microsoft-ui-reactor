# Phase 4g-1 gate: the MAUI renderer on Windows (spec 908 §4, §0.5)

4g-1 is the first third of phase 4g. Until it, Reactor's MAUI renderer had never been compiled for Windows, let alone
run there. 4g-1 makes it build, runs the whole MAUI device suite on WinUI-backed MAUI in CI, and fixes what Windows
showed:

- **The build:** G-1 (`49cd9c11`), the Windows compile break and the 33 `CsWinRT1032` warnings; CI builds the Windows
  TFM in Release, warning-clean.
- **The gate:** `.github/workflows/maui-windows.yml` on `windows-latest` (the Dev Box is parked until a user signs in
  once). The default suite runs **gated**: exit code, the app's done marker and TAP cardinality must agree, motion and an
  input desktop must be effective in the app's session, and every skip must be in the inventory with a class.
- **Renderer fixes** found by the Windows suite (each Reactor's by Q-3), with headless tests and checked mutants, or a
  device fixture with a named positive control: dialogs (WD1–WD6), scroll finishes (WSB1), the content-only radio
  button (WRB1), the path transform (WP1), the progress color (WPB1), the menu bar's guards (WMB6–WMB7), input in
  flight (WE4, WSel2, WSel3), the carousel fallback (WCar2), Shell (WS1, WSF1), navigation (B365, WN2), the entry
  (WE2), the direct minimum (WDM1), list item names (WIB1), accessibility inclusion and exclusion (the inclusion port,
  WX1), ghosts, theme divergence and the theme pass before a page is shown (WTh1). Spec 908 §0.5 has each with its
  evidence.
- **Follow-ups closed:** the analyzers load in MAUI projects with `REACTOR_HOOKS_001` asserted in the shipping gate
  (WAN1); WinUI's `PanGesture` documentation, regenerated on Windows (§6.1); Reduce Motion on the macOS runner (§6.2:
  the Mac Catalyst job's animation fixtures now run).

The branch is `maui/phase-04g-windows` on the 4e-2 gated head (`861ebb59`). **No WinUI or core product change**:
`git diff 861ebb59 -- src/Reactor src/Reactor.Core` is one documentation comment (`Gestures.cs`, §6.1).

## What changed

- **Characterization first, then as needed.** W1–W26 shaped spec 908 revisions 0–4. The implementation needed W27–W45
  (`WindowsCharacterization3.cs`, on demand). The rows that changed the design:
  - **W29:** a user's modal dismissal reloads MAUI's navigation page on Windows, whose `Loaded` re-ran Reactor's
    navigator, which pushed the modal back (B365).
  - **W31:** after a refused Shell tab tap, only a restore after the arriving section's page loaded, plus a turn, is
    safe; an earlier one leaves MAUI's navigation task pending forever and the next tap throws "Pending Navigations"
    (WS1).
  - **W23.8, W34, W38:** MAUI forwards a native list selection a turn late, and a selection made before load is lost
    (WSel2, WSel3).
  - **W36:** no `UISettings` change reaches the unpackaged app on the runner: runtime motion and theme changes are
    not-applicable there.
  - **W37:** composition clips and drop shadows don't show in screen capture on the runner, plain MAUI included; the
    fixtures check them on the visual.
  - **W40, W43:** XAML keeps the tree under a resting pointer alive, plain MAUI's too; `Transition_TornDown`'s
    collection oracle moves the pointer away first.
  - **W42:** MAUI mirrors an RTL window's `HWND` layout, so user32's `ClientToScreen` mirrors; and plain MAUI applies
    translation and rotation in the mirrored space under RTL on Windows (Q-5).
  - **W46:** an app launched in Arabic isn't mirrored by MAUI on Windows (managed direction RTL, content LTR):
    `Flow_Locale` is not applicable there (Q-6).
  - **W45:** XAML reports no parent for a native in a panel outside the live tree, and MAUI's wrapper setup relies on
    that parent: a themed background switched in the turn a tree mounts for a page not shown yet threw (WTh1).
- **The Windows test platform:** readers for pixels (GDI over the layout slot, `RenderTargetBitmap`), UI Automation
  (peerless panels, the control view), focus, selection, dialogs, flyouts, toolbars, frames (`CompositionTarget`),
  images; real input by `SendInput` and `InputInjector`; mirror-safe bounds; an on-screen check against the screen and
  the window actually shown.
- **Premises, not expectations,** where Windows differs by MAUI's own behaviour: each is a differential against plain
  MAUI in the same run (fonts, font images, geometry under RTL, the style matrix's AbsoluteLayout kind) or an
  inventoried not-applicable skip.

## Tests

| Tier | 4e-2 (`861ebb59`) | 4g-1 | Notes |
|---|--:|--:|---|
| MAUI renderer (headless, Mac) | 2,298 | 2,343 | dialogs, scroll, radio, progress, menu-bar guards, input in flight, Shell, navigation, echoes; 19 from PR #29's review |
| MAUI engine (headless, Mac) | 80 | 80 | |
| Headless on Windows | — | 2,343 + 80 pass | `maui-windows.yml`'s build job, Release (run `48086570999`) |
| Device fixtures | 373 | 389 | `Theme_SwitchBeforeAttach` (both registries), the Windows gate fixtures (with `Items_ContainerNames_Windows`, M9); W27–W46 on demand |
| Release build, Windows TFM | — | 0 warnings, 0 errors | |
| Windows pack | — | `lib/net11.0-windows10.0.19041` and `lib/net11.0` | M11's step |

**The Windows gate at the review fixes' head `172065493`** passes in gate mode on both automatic runs: the push run
`48086570999` and the pull-request run `48086582060`, each **311 passed, 78 skipped (all inventoried), 0 failed, no
crash or hang**, `1..389` complete, marker and process exit 0, no gate problem, the prerequisites effective (animations
on, an input desktop, the window in front); the same runs' build job packs and asserts the Windows assets and passes the
headless suites on Windows. The 78th skip is H1's B112 (inventoried). The review fixes' intermediate runs, each read:
`48063719277` at `86dbb9823` (309/78/2: M9's new fixture queried the wrong container type, fixed in `5562432e7`);
`48070990267` at `5562432e7` (311/78/0); the dispatched gate `48078381884` at `50660a3ee` (310/78/1:
`Transition_EnterExit [controls]` under a UI-thread stall, 18 frames in 800 ms, 0 then 1; the fixture's mid-way count
got the positive control it lacked in `172065493`, no retry).

**The Windows gate** (`windows-latest`, gate mode) **passed three times before the review**: at `8ea3e8e12` the push
run `48003631098` and the dispatched gate run `48003665348`, and at `1923d7cb0` the push run `48019914790`, each **310 passed, 77 skipped, 0 failed, no crash or hang**,
exit 0 from both the app's marker and the process, the TAP complete, the prerequisites effective in the app's session
(animations on, an input desktop, the window in front). The Release build and the headless tests pass on Windows in the
same runs.

| Run (commit) | Passed | Skipped | Failed | |
|---|--:|--:|--:|---|
| `a009d01f8` | 217 | 78 | 90 (2 crashes) | the first gated baseline after the product fixes of §4 |
| `f6113bf5c` | 322 | | 63 | |
| `bd6d46f22` | 368 | | 17 | |
| `942fc8fa9` | 303 | 77 | 5 | |
| `2e7775ad9` | 310 | 77 | **0** | main pass; the locale pass then failed (W46) |
| **`8ea3e8e12`** | **310** | **77** | **0** | **twice** (push `48003631098`, dispatch `48003665348`), gate mode |
| **`1923d7cb0`** | **310** | **77** | **0** | push `48019914790`, gate mode |

The 77 skips are all inventoried (`windows-skips.tsv`): 37 not applicable on Windows (Apple- or Android-only fixtures,
W33's swipe view, W29's modal, W36's runtime toggles, W15.3, W46's RTL language), 21 deferred to 4g-3 (the carousel's
port), 19 deferred to 4g-2 (the system back, `Interaction_*`'s input, the 4e-2 desktop ports). **No `pending-4g-1`
skip remains.**

**Device results (the four local devices, for the shared code).** r1 at `52dce6a67`; r2 at `a38e9887f` (after WDM1,
WN2 and WIB1, which change shared code); **r3 at the review fixes' head `172065493`** (L15), run quietly under
`BENCH_EXCLUSIVE` (17:17–19:05):

| Device | r1 | r2 | r3 (`172065493`) |
|---|---|---|---|
| Android emulator-5560 | 344 passed, 41 skipped, 0 failed | 346, 41, 0 | **346, 43, 0** |
| iPhone FBB64EA5 | 340, 45, 0 | 342, 45, 0 | **342, 47, 0** |
| iPad 222A93E8 | 352, 33, 0 | 354, 33, 0 | **354, 35, 0** |
| Mac Catalyst | 328, 57, 0 | 330, 57, 0 | **330, 59, 0** |

r3's two extra skips per device are `Items_ContainerNames_Windows [controls/direct]` (Windows only). A first r3 attempt
ran while the other agent's device suites ran on the same Mac (load up to 900): Android 339/43/7 and iPhone 336/47/6,
all in input-timing and drag fixtures (`Interaction_*`, `CarouselView_Fling`, the real-key back, the Tab order). It was
stopped and is **not** evidence; the orchestrator's rule since then holds the lock for every full suite. The product
code is unchanged after `172065493`; the later commits are docs.

**Apple CI at `172065493`** (`maui.yml`, pull-request run `48086581914`): Mac Catalyst 331 passed, 58 skipped, 0 failed;
iOS 321 passed, 68 skipped, 0 failed; the macOS build and headless job green. Earlier, **Apple CI** (`maui.yml` at `506bbdcba`): Mac Catalyst 331 passed, 56 skipped, 0 failed; iOS 320 passed, 66 skipped,
1 failed (`CollectionView_RefsInItemComponents_FollowTheirCells [controls]`: the CI simulator recycled no cell in that
run; it passes on the local iPhone at r1 and r2, and `81751186f`'s iOS CI failure was a different fixture,
`Transition_EnterExit`, which passes locally too).

**Failures seen and how each was settled.** There are no assertion retries anywhere.

- **Instruments, not the renderer:** an ink capture taken under the runner's console (rows below the screen's edge),
  user32's mirrored client coordinates in an RTL window, a text block's bounds instead of its wrapper's, a scroll bar's
  glyph read as the centered item, a UI Automation walk read before the tree caught up (the inclusion readback now waits
  for its always-exposed anchor), an Arabic decimal separator in the locale pass's own readings.
- **Premises:** `Transition_TornDown` (the pointer over the removed tree, W43); a stalled ticker left a real tween four
  presentation changes (the oracle tells a tween from a jump with three).
- **MAUI's, recorded:** WCar3 and WCar4 (the carousel's native without the port), W37, W36.

## Performance

**Windows paired benchmark** (spec 908 §7.3; `paired.py`, 9 rotated quadruplets after 2 warm-ups on one
`windows-latest` runner; the baseline is G-1's product tree `49cd9c11`, the candidate `506bbdcba`, whose product code is the final one, one harness; run `47972328912`): **the gate passes.**
All 24 metrics within tolerance, baseline against baseline within tolerance everywhere, and the injected candidate
failed adequately on every metric the injection reaches.

| scenario | controls render / alloc | direct render / alloc | T (render) |
|---|---|---|---|
| Mount (1,000 rows) | −3.1% / −0.0% | −0.1% / +0.3% | 9.0%, 4.4% |
| UpdateAll | −1.8% / +0.0% | −3.3% / +0.0% | 3.0%, 3.6% |
| UpdateOne | −0.8% / +0.0% | −5.2% / +0.0% | 5.5%, 11.2% |
| Reverse | −1.0% / +0.0% | −1.2% / +0.0% | 3.0% |

Layout moved by −2.0% to +1.2% (within 3.0–11.6%). Unproven power, listed and not counted: every layout metric and
UpdateOne's render and allocations (one projection per scenario, which a per-projection injection can't lift).

The first run (candidate `08a45feef`, run `47938664057`) passed: every metric within tolerance, baseline against
baseline within tolerance, and the injected candidate failed adequately on every metric the injection reaches; the
UpdateOne and layout metrics are unproven power (the injection can't reach them), listed, not counted. Its summary
crashed on Windows' default code page; `paired.py` now writes UTF-8 (`9e1c7c211`).

**Animation and look budgets on Windows** (spec 905 §3.8 premise 8, §2.14 premise 6): measured on Windows for the
first time. **They fail on the runner for the 4e-2 baseline as much as for 4g-1**, so they're a property of Windows (or
of the hosted VM), not a 4g regression. **Decided:** recorded as pre-existing, following 4d-1's precedent (Android's
slow mode), with no Windows-specific allowances; the cell-rebind cost goes to phase 9's perf audit. Evidence: runs
[`47999440677`](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47999440677) (candidate),
[`48019928937`](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48019928937) (baseline) and
[`48043717846`](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48043717846) (both arms interleaved), each
with its `maui-bench-windows` artifact.

| Row (rule 1: two runs, a repeated miss fails) | candidate (`939668bee`, run `47999440677`) | baseline `49cd9c11` (run `48019928937`) | interleaved on one runner (`48043717846`): baseline 1, 2 / candidate 1, 2 |
|---|---|---|---|
| anim: the unanimated cell's rebind against its render, controls (≤ max(3%, 2s)) | +3.4%, +4.8% over the bound | +1.6%, +3.2% over | +6.9%, +5.0% / +6.1%, +3.9% (rebind/render − 1) |
| the same, direct | +0.9%, +0.9% over | +0.4% over, then within | +6.8%, +3.2% / +7.3%, +4.3% |
| look: controls/UpdateAll render (≤ max(10%, 1.5 ms)) | +17.2%, +19.2% | +20.4%, +19.1% | — |
| look: direct/UpdateAll render | within, within | +15.8% within, +18.7% over | — |
| anim: per tick, fling allocation | single misses only | single misses only | the fling's longest-frame row misses on both arms |

- Everything else passes on both arms: per-tick costs (Reactor 0.79–1.06× MAUI's `FadeToAsync`), the theme switch
  (1.01× MAUI's `AppThemeBinding`), the styled Mount and Reverse rows, retirement.
- The cross-runner comparison put the candidate's rebind ratio 1–2 points above the baseline's. The interleaved run on
  one machine doesn't: the candidate is lower on controls (6.1/3.9 against 6.9/5.0) and level on direct. 4g-1's
  changes to the update path are all entry-only (WE4) or Windows theme-pass-only (WTh1).
- The look UpdateAll miss is the row 4d-1 recorded on Android's slow mode, where the same per-host copy exceeds the fixed
  1.5 ms allowance (4d-1 report, accepted there). The hosted VM is slower than the Mac and the phones.
- `perf_arm` (`candidate`, `baseline`, `both`) and `perf_paired` make each of these one dispatch.
- **PF6, the menu-bar replacement on Windows, passes** (run
  [`48059566628`](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48059566628) at `ec7da46d0`, two runs
  under rule 1): Reactor 1.07 / 1.04 ms and 816,072 B against the hand-built MAUI comparator's 0.94 / 0.91 ms and
  737,192 B, within the bounds (1.67 / 1.64 ms, 921,490 B); an equal render allocates 40 B, the counter's floor. The
  keyboard-order row is reported only (0 writes: Windows' Tab order is 4g-2's WK). The first dispatch (`48056807373`)
  measured the same (0.85 / 0.84 ms against 0.73 ms), but its order leg wrote an empty median as infinity; the bench
  writes null now. The title bar's and the second window's benches are 4g-2's.

## Shipping gate

**At the review fixes' head `172065493`** (under `BENCH_EXCLUSIVE`, 19:05–19:58): **all 9 legs exit 0 with
`failures=0` and 0 IL warnings**: pack; headless 9/9; C# Mac Catalyst 20/20; XAML Mac Catalyst 12/12; C# iPhone 20/20;
NativeAOT Mac Catalyst 18/18; NativeAOT iPhone 18/18; C# Android 20/20; trimmed Android 18/18. The menu-bar dispatch
check skips on the Mac and iPhone legs under its explicit premise (the console is locked, so UIKit built no main menu;
the iPad's `Desktop_MenuBar_Lifecycles` covers it), as below. Legs 5–9 were restarted under the lock after the first
attempt's iOS leg waited on another agent's orphaned gesture host.

Before the review, at `a38e9887f` (the iPhone legs again at `6d0eba3c0`), every leg exited 0 with `failures=0` and
**0 IL warnings**:

| Leg | Checks |
|---|--:|
| pack | — |
| headless | 9/9 |
| C# Mac Catalyst | 20/20 (the menu-bar dispatch skipped: the console was locked, so UIKit built no main menu) |
| XAML Mac Catalyst | 12/12 |
| C# iPhone | 21/21 (at `6d0eba3c0`) |
| C# Android | 20/20 |
| NativeAOT Mac Catalyst | 18/18 (the same skip) |
| NativeAOT iPhone | 19/19 (at `6d0eba3c0`) |
| Trimmed Android | 18/18 |

- **WAN1:** the consumer's analyzers check passes: the packed `REACTOR_HOOKS_001` fires on a MAUI component's
  conditional hook and not on its clean twin, and nothing else fires.
- **The iPhone's menu-bar check** failed at `a38e9887f` with "builds +0, command none". UIKit builds the main menu only
  at hardware-keyboard events. That's environmental, and impl-4f characterized it on 4f. The consumer's premise fix
  (`d107d247d`, test-only) is cherry-picked here as `6d0eba3c0`: with no build, the check skips and names the reason; a
  build without Reactor's command fails. With it, both iPhone legs pass, and the dispatch check passed, not skipped.
- Coordination: since 17:12 every full device suite, evidence rerun, shipping gate and benchmark **holds**
  `~/.cache/devruns/BENCH_EXCLUSIVE` (the orchestrator's refined rule; r3 and this gate ran under it). From 07:2x on, every local build, device run, shipping-gate leg and benchmark waited for
  `~/.cache/devruns/BENCH_EXCLUSIVE` (the orchestrator's rule). Before the rule, this gate's Mac and iPhone legs
  (07:02–07:06) overlapped impl-4f's focused benchmark.

## Final evidence (PR #29, after both families approved)

| What | Where | Result |
|---|---|---|
| Windows gate, gate mode, at `c6d1bdba3` (the last test or product change) | dispatch `48204145393`, pull request `48204115661`, push `48204109358` | each 311 passed, 78 skipped (all inventoried), 0 failed, no crash or hang, `1..389`, no gate problem; build, Windows pack and headless suites green |
| Windows gate at the final head | dispatch (see the PR comment) | docs and the benchmark option only after `c6d1bdba3` |
| Apple CI at `c6d1bdba3` | `48204115722` | build and headless green, Mac Catalyst green; **iOS red on both attempts with different CI-simulator timing fixtures**: attempt 1 `CollectionView_RefsInItemComponents_FollowTheirCells [controls]` (its premise: the simulator recycled no cell, the intermittent recorded at `506bbdcba`), attempt 2 `ScrollView_ScrollToAnElement_Superseded [direct]` (the first scroll finished before the second was issued) and `CarouselView_RefScrollTo [controls]`. None of them involves code changed after r4 on iOS (the scroll bridge's fallback runs only for a view without a window). Not rerun a third time; the local iPhone and iPad suites below pass them |
| Headless (Mac, Release) | — | 2,346 renderer + 80 engine |
| Release build (Mac TFMs) | background QoS | 0 warnings, 0 errors (local SDK pack; CI's newer pack is covered by `b5f60e740`/`56aff2ad4`) |
| Four local devices, full suites, product code of `f90afc717`/`7dd7c0828` (r4, under `BENCH_EXCLUSIVE`) | iPhone, iPad, Mac Catalyst at `7dd7c0828`; Android at `56aff2ad4` (r4c) | iPhone 342/47/0, iPad 354/35/0, Mac 330/59/0, Android 346/43/0 |
| r4's Android attempts that are not evidence | r4 (23:22) and r4b (23:57) | r4: `run.sh` ended right after the install and the wrapper copied the previous run's TAP (the wrapper now removes it first and records `run.sh`'s exit); r4b: 345/43/1, `CarouselView_Fling [direct]` beside the iPhone suite; r4c ran alone |
| `Dialogs_` on iPhone, iPad, Mac at `56aff2ad4` (DialogFixtures.cs changed after r4) | under the lock | 14 passed, 2 skipped (Windows only), 0 failed on each; the sampler saw the dialog on Apple (no NOT-CHECKED); Android's ran in r4c's full suite |
| R5's theme switch, LookBench's switch leg alone (`REACTOR_BENCH_LOOK_LEGS=switch`, `40beefcad`), one harness on both arms, B C B C | baseline `c2adcaf28` (WTh1 compiled out off Windows) against the candidate `7dd7c0828` | see below: unchanged |

R5, median theme-switch time per arm in ms (Reactor's styled tree, 3,000 hosts, and MAUI's `AppThemeBinding` over the same views; the Mac console is locked, so the Mac Catalyst bench renders no frames and the iPhone simulator stands in for Apple):

| Platform | Arm | MAUI | controls | direct |
|---|---|--:|--:|--:|
| iPhone simulator | B1, B2 | 205.5, 204.1 | 210.6, 210.0 | 195.8, 195.3 |
| | C1, C2 | 203.5, 200.0 | 209.8, 208.6 | 195.6, 193.9 |
| Android emulator | B1, B2 | 51.9, 53.4 | 56.5, 59.9 | 52.4, 50.6 |
| | C1, C2 | 55.4, 51.4 | 57.3, 57.3 | 45.8, 46.0 |

The candidate's Reactor switch is at or below the baseline's on both platforms and registries; its ratios to MAUI's own switch move within the baseline's own spread (iPhone controls 1.025–1.029 against 1.031–1.043, the MAUI arm itself 1–2% faster in the candidate's runs). The port's check costs one call per themed node and no binding lookup off Windows.

The shipping gate last ran at `172065493` (9/9 legs, 0 IL warnings); the later product changes are R2–R6 and the iOS fallback above, each covered by its test and the device suites.

## Review

The design went through five two-family rounds on spec 908 (revisions 0–4). 4g-1 was approved for implementation at
revision 4; WT2 (4g-2) is revision 4's own confirmation.

**PR #29's review** (pr-review at `c2adcaf28`: 2 high, 17 medium, 22 low) is fixed as below (spec 908 §7.4.1 has the
same table and the deferral reasons). A product fix has a test that fails without it; each mutant named was run and
failed its test.

| Finding | Fix | Commit | Test (fails without the fix) | Mutant killed |
|---|---|---|---|---|
| H1 B112 silent pass | `Gate_RadioButton_NestedWrite_IsDelayed` skips with B112's reason on Windows; inventoried not-applicable | `6d7e0a3e7` | the gate refuses an uninventoried skip (WR2) | — (test-only) |
| H2 SYSTEM-mode runner | the user writes only to its drop folder; SYSTEM copies it into its own output; only the launched app is stopped (path, session, start time) | `6d7e0a3e7` | `run.ps1` parse; CI runs the non-SYSTEM path | — (Dev Box path) |
| M1 lift over a later hide | `SubtreeHide<TNode>` (Claim; Lift to a still-excluded ancestor), used by the Windows inclusion port | `0c6a857f8` | `SubtreeHideTests` (6) | Claim no-op; no transfer |
| M2 `_themeAtLoad` leak | one cancellable wait per node, replaced or cancelled, cancelled at unmount | `0c6a857f8` | `ThemeAtLoadTests` | no cancel at unmount |
| M3 TornDown control | the positive control fails off Windows, skips (inventoried) on Windows | `6d7e0a3e7` | device suites | — |
| M4 AbsoluteLayout n/a | only B300's crashing C5 and R1 cases excluded on Windows, counted in a note | `6d7e0a3e7` | Windows gate | — |
| M5 font image | the fallback is Windows-only (NOT-CHECKED note); a missing image fails elsewhere | `6d7e0a3e7` | device suites | — |
| M6 WTh1 vacuous | `detached` checked first on Windows | `6d7e0a3e7` | Windows gate | — |
| M7 clip differential | none before, a `CompositionGeometricClip` when set, none after clear | `6d7e0a3e7` | Windows gate | — |
| M8 one entry driver | a real-key (SendInput) variant of the in-flight entry on Windows; the programmatic driver kept for the same-turn case, with the reason | `6d7e0a3e7` | Windows gate | — |
| M9 WIB1 untested | `ItemBoxTests`; `Items_ContainerNames_Windows [controls/direct]` against plain MAUI's names | `6d7e0a3e7`, `5562432e7` (MAUI 11's `ItemContainer`) | headless + Windows gate | no `ItemBox.ToString` |
| M10 echo records | **deferred to phase 9's echo audit** (reason in spec 908 §7.4) | — | — | — |
| M11 Windows TFM not packed | a Windows pack step asserting the `net11.0-windows10.0.19041.0` assets (NuGet's folder `lib/net11.0-windows10.0.19041`) and `lib/net11.0`; merging the macOS and Windows packs and a Windows consumer leg are phase 9 | `86dbb9823`, `dd176b7be`, `50660a3ee`, `5e3a85b81` | the pack step | — |
| M12 CHANGELOG | Added (MAUI on Windows), Changed (WDM1, WIB1), Fixed | `1c268d95d` | — | — |
| M13 spec 902 rows | rows 18, 101, 121, 138–140 and plan item 7 updated | `1c268d95d` | — | — |
| M14 README | reduced motion includes Windows' animation effects (W36); Windows removed from the unsupported animation list; accessibility covers Windows; the RTL locale's Windows exception (W46) | `1c268d95d` | — | — |
| M15 swipe content items | a content item is a text `SwipeItem` where the platform shows none, reported once; README: Open via a ref, pointer/pan/pinch/drag unverified, `PanGesture.Velocity` 0 until 4g-2 | `97f58eb70`, `3c4473492` (the WinUI target, not the host OS) | `SwipeViewTests` | always `SwipeItemView` |
| M16 `locale-pass` | removed from the accepted classes, the TSV header, `run.ps1` and the fixture message | `6d7e0a3e7` | `RunGate.Tests.ps1` | locale-pass accepted |
| M17 manual transaction | `EnterTransaction`/`ExitTransaction` around the load's patch | `0c6a857f8` | `ThemeAtLoadTests` | manual depth without the drain |
| L1 `FallbackSettled` | reset on unload and handler change | `97f58eb70` | `CarouselFallbackLoadTests` | no unsettle |
| L2 requeue on terminal | cancelled outside the lock | `97f58eb70` | `DialogTests.WD3_ABusyPresentation_OnAQueueThatTurnedTerminal_…` | requeue drops |
| L3 WN2 timeout | the timed-out wait ends | `97f58eb70` | `NavigationHostTests.AnUnloadWaitThatTimedOut_…` | the wait kept |
| L4 radio minimum | Reactor's 0 tracked as its own, withdrawn when the indicator returns, never an app's value | `97f58eb70`, `3c4473492` | `AuditCoverageTests.RadioContentOnly_ZeroMinimum_…` | in-place update without the clear (today `CanUpdate` remounts) |
| L5 install gate | the lock gate; ownership shared across Android and Windows | `97f58eb70`, `e17899aef` | `ProgressColorClearTests` | flag before install |
| L6 two walkers | one `SubtreeHide` (M1) | `0c6a857f8` | `SubtreeHideTests` | — |
| L7 SPI block twice | `tests/Reactor.Maui.DeviceTests/AnimationEffects.ps1` used by both jobs | `86dbb9823` | CI | — |
| L8 hot reload on PRs | dispatch-only | `86dbb9823` | — | — |
| L9 `NuGetAudit=false` | `WarningsNotAsErrors=NU1900`, as `ci.yml` | `86dbb9823` | CI | — |
| L10 branch trigger | kept; recorded: **remove before merging into main** | `1c268d95d` | — | — |
| L11 SendInput foreground | keys and buttons only with the app's window in front, pointer input only with the test window confirmed in front; else a skip the gate refuses | `6d7e0a3e7` | Windows gate | — |
| L12 SPI not restored | the setting the run found is restored at its end (and by W36's fixture) | `6d7e0a3e7` | — | — |
| L13 loosened thresholds | `changes ≥ 3` and the 2 s end read on Windows only; 5 and none elsewhere. Also: `Transition_EnterExit`'s mid-way count got its positive control (a UI-thread stall as long as the tween; then the start frame is the evidence), after one Windows stall | `6d7e0a3e7`, `172065493` | device suites | — |
| L14 font warnings | the count off Windows; a multiset on Windows | `6d7e0a3e7` | device suites | — |
| L15 device reruns | the four local devices at the final head | r3 at the final head | — | — |
| L16 foreground | the gate refuses a background window | `6d7e0a3e7` | `RunGate.Tests.ps1` | foreground not enforced |
| L17 WSB1 test | headless, with the per-request model as control | `97f58eb70` | `ScrollBridgeProtocolTests.OverlappingRequests_…` | `Expect` ignores the platform |
| L18 TwoStacks | deferred to 4g-2, not inapplicable | `6d7e0a3e7` | — | — |
| L19 WS1 epoch | tested | `97f58eb70` | `ShellTests.RefusedSwitch_OnWindows_ALaterTapsArrival_…` | no epoch check |
| L20 `PanGesture.Delta` | precise on WinUI and MAUI; the gestures topic updated, checked by the Windows docs compile | `a43917b10` | docs compile | — |
| L21 suppressions | the comment names all five; `REACTOR_DIALOG_001` added to phase 9's MAUI analyzer audit | `6d7e0a3e7` | — | — |
| L22 wording | README TitleBar one line; "to be filed (pending approval)"; §9.3 heading; premise 6 waived by Q-4; the gate runs cited by ID | `1c268d95d` | — | — |

**Verification round 1** (at `122b2694a`: Claude approved; gpt-6.1-sol's remaining items), each fixed:

| Item | Fix | Commit | Test (fails without the fix) | Mutant killed |
|---|---|---|---|---|
| R1 SYSTEM-mode outputs (H2's rest; restructured in verification round 2) | **SYSTEM touches no user-writable path**: it only registers and starts a scheduled task under the logged-on user (Limited) that runs the whole runner and writes the report to `$out`; SYSTEM waits on the Task Scheduler, takes the verdict from `LastTaskResult`, on a timeout stops the task and ends the process tree whose root the Task Scheduler names (`IRunningTask.EnginePID`; each process in the user's session and started after the launch), never a PID from a file, and only reads the report. The ProgramData private folder and the drop folders are gone | `d2b7458e3`, `17bb56d30` (round 1, superseded), `bfd343a99` | `RunGate.Tests.ps1`: a static check over `Invoke-SystemMode`'s AST (only the Task Scheduler, process lookups, the timeout's stop and reads; no redirection, no file-writing call, `New-Object` only for the Task Scheduler) with a planted-write positive control (5 of 5 caught); SYSTEM's dispatch before the runner's first write; `-SystemDryRun`'s step list | a `Set-Content` planted in `Invoke-SystemMode` |
| R2 the load wait (M2's rest) | cancelled at every unmount and at un-enrolment | `e8aa23614` | `ThemeAtLoadTests.ANodeNoLongerThemed_CancelsItsWait_AndAnUnmountAfterLeavesNothing` | cancel only at an enrolled unmount |
| R3 claim then re-hide (M1's rest) | one acquisition per hide, held by object; only the node's current one is restored | `e8aa23614` | `SubtreeHideTests.ADescendantClaimedThenHiddenAgain_…` | the old record (stale entry kept) |
| R4 the swipe fallback's color and icon | the structure comparison counts them where content items show as text | `e8aa23614` | `SwipeViewTests.AContentItemShownAsText_FollowsItsColorAndIcon_ChangedAndCleared` | content items' color and icon ignored |
| R5 the theme pass off Windows | the port's `Holds` first (a constant false off Windows), the binding lookup after | `e8aa23614` | LookBench's theme switch, baseline `c2adcaf28` against the candidate, Mac Catalyst and Android (below) | — (cost) |
| R6 the radio's 0 for text content (L4's rest) | the withdrawal runs before the text-content return | `e8aa23614` | `AuditCoverageTests.RadioContentOnly_ZeroMinimum_…` (R6 step) | in-place update with the early return (control: in-place update alone passes) |
| R7 WE4's device credit | the mutant is credited to the programmatic driver only (§7.2) | `f90afc717` | — | — |
| S1–S3 (round 3) | SYSTEM mode moved to `SystemMode.ps1`: `Invoke-SystemMode`'s success stream is exactly the exit code (diagnostics to the host), so `exit (Invoke-SystemMode …)` carries the task's verdict (S1); SYSTEM prints the report's path and the task's result, and reads no file the user controls (S2); `LastTaskResult` is read as the unsigned 32-bit value it is and printed in hex (S3) | `0e6447903` | `RunGate.Tests.ps1`: Invoke-SystemMode against stubbed Task Scheduler and process cmdlets (a passing task exits 0 with nothing else on the success stream; a failing one, an 0x80070005 given as Int32 and as UInt32, and a timed-out one exit 1, the timeout ending only the tree in the user's session started after the launch); the static check now also refuses reads | a status line on the success stream (5 cases fail); `[int]` on the result (3 fail) |
| S4 (round 3) | the background-thread dialog's "never more than one" has its positive control: a sampler that saw no dialog gives a countable `NOT-CHECKED` note, not a pass | `0e6447903` | the Windows gate | — (instrument) |
| Also (round 1's gate) | `Dialogs_RequestedFromABackgroundThread_IsShownOnce` counted 0 dialogs at once while the dialog was found ready and answered: the fire-and-forget sampler ends at a readback that throws; it now records the error and keeps sampling, and the count names its samples. That wasn't it: the push gate at `ccb70123a` saw it again (20 samples, none threw), so the fixture counts the dialogs where it finds the dialog ready (the deterministic positive read: exactly 1) and keeps the sampler only for "never more than one", reporting its samples and threads | `7dd7c0828`, `5417c4603` | the Windows gate | — (instrument) |
| Late (Apple CI) | the runner's iOS SDK pack floated from 27.2.11039 to 27.2.11078, which obsoletes `UIScreen.MainScreen` on iOS and Mac Catalyst 26+ (CA1422, an error in Release): the scroll bridge's pixel size comes from the view's own scale, the device tests' from the window scene | `b5f60e740` (product, the iOS fallback only), `56aff2ad4` (tests) | Apple CI's Release build | — |
| Late (Windows gate) | `MenuBar_RetainedTokens_Windows [direct]` read no click after Ctrl+K on two runs at `56aff2ad4`. Root cause (the merge agent's, PR #30): the fixture invoked items through a `MenuFlyoutItemAutomationPeer` it constructed, while WinUI's accelerator invokes through the element's cached peer; a GC between the two left the accelerator running nothing (forced-GC runs `48192853793` red, `48192869594` green). Cherry-picked: the item's own peer. The interim 2 s wait (`66cd0ace4`) is reverted to the 400 ms oracle; the focus note stays | `13b4020eb` (= `70528e86`), `c6d1bdba3` | the Windows gate at `c6d1bdba3` (three runs) | the constructed peer (the forced-GC run) |

Deferred, with reasons in spec 908 §7.4.1: **M10** (the echo records' consolidation) to phase 9's echo audit; **M11**'s
merged package and Windows consumer leg to phase 9; **L10**'s branch trigger stays until the workflow lands on `main`
(remove before merging into main); **L21**'s `REACTOR_DIALOG_001` to phase 9's MAUI analyzer audit.

## Design deviations

1. **WG1, geometry under RTL on Windows:** Reactor reads as plain MAUI there, not FD9's physical geometry (Q-5, decided).
2. **WTh1 waits** only for a themed background, shadow or clip of a native outside the live tree; such a view shows
   its theme at its first frame, which nobody sees before.
3. **WIB1** changes `ItemBox.ToString()` on every platform (an item box reads as its item, as plain MAUI's list does).
4. **The carousel fallback** asserts Reactor's part and records MAUI's native (WCar3, WCar4); the native is the
   port's (4g-3).
5. **FD10 on Windows:** an app launched in an RTL language isn't mirrored, as plain MAUI's isn't (W46, Q-6, decided).

## PENDING-MANUAL (never counted as a pass)

- **WH1, hot reload with real edits on Windows:** `dotnet watch` on the runner answers every edit with "No managed code
  changes to apply" (a method-body edit to the launched project's file; the RID on the app project alone changes
  nothing). The CI job is diagnostic. Owed: Visual Studio Hot Reload on the Dev Box once unparked, and `dotnet watch` on
  a Windows desktop, each with an edit the app shows and a rude edit. The automated evidence is the headless hot-reload
  suite.
- **Q-2:** MAUI's window position units above 100% scaling (the runner is 96 DPI): 4g-2's `ManualPosition` waits for it.
- **Runtime motion and theme changes on a Windows desktop** (W36 is the runner's).

## MAUI issues to file (pending approval)

Spec 908 §9.4 has the list with evidence. New in 4g-1: the Windows container setup's parent lookup (W45), the swipe
view's mapping (W33), the AbsoluteLayout arrange (B300), font images, the popped page's late disconnect (WN2), the
`UISettings` events (W36), the list's late and lost selections (W23.8, W38), RTL geometry (W42.2, Q-5), an RTL language
not mirrored (W46, Q-6), focus in the loading turn.

## Open risks and follow-ups

- **Perf budgets on Windows (decided):** recorded as pre-existing; the rebind cost is in phase 9's audit.
- **Q-5 and Q-6 (decided):** Reactor keeps plain MAUI's Windows behaviour for RTL geometry and an RTL language; both
  upstream issues are pending approval.
- **4g-2** (desktop window features, the context menu and Tab order ports, the system back, WI3's input) and **4g-3**
  (the carousel's Windows port) follow on this branch's head.
- iOS CI showed one intermittent failure per run in fixtures that pass locally (`Transition_EnterExit [controls]` at
  `81751186f`, `CollectionView_RefsInItemComponents_FollowTheirCells [controls]` at `506bbdcba`); both pass on the
  local iPhone (r1, r2). Not investigated further in 4g-1.
