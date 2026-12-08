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
| MAUI renderer (headless, Mac) | 2,298 | 2,324 | dialogs, scroll, radio, progress, menu-bar guards, input in flight, Shell, navigation, echoes |
| MAUI engine (headless, Mac) | 80 | 80 | |
| Headless on Windows | — | pass | `maui-windows.yml`'s build job, Release |
| Device fixtures | 373 | 387 | `Theme_SwitchBeforeAttach` (both registries), the Windows gate fixtures; W27–W46 on demand |
| Release build, Windows TFM | — | 0 warnings, 0 errors | |

**The Windows gate** (`windows-latest`, gate mode) **passes at `8ea3e8e12`**, twice, independently: the push run
`48003631098` and a dispatched gate run `48003665348`, each **310 passed, 77 skipped, 0 failed, no crash or hang**,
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
| **`8ea3e8e12`** | **310** | **77** | **0** | **twice** (push and dispatch), gate mode |

The 77 skips are all inventoried (`windows-skips.tsv`): 37 not applicable on Windows (Apple- or Android-only fixtures,
W33's swipe view, W29's modal, W36's runtime toggles, W15.3, W46's RTL language), 21 deferred to 4g-3 (the carousel's
port), 19 deferred to 4g-2 (the system back, `Interaction_*`'s input, the 4e-2 desktop ports). **No `pending-4g-1`
skip remains.**

**Device results (the four local devices, for the shared code).** r1 at `52dce6a67`; r2 at `a38e9887f` (after WDM1,
WN2 and WIB1, which change shared code):

| Device | r1 | r2 |
|---|---|---|
| Android emulator-5560 | 344 passed, 41 skipped, 0 failed | 346, 41, 0 |
| iPhone FBB64EA5 | 340, 45, 0 | 342, 45, 0 |
| iPad 222A93E8 | 352, 33, 0 | 354, 33, 0 |
| Mac Catalyst | 328, 57, 0 | 330, 57, 0 |

The product code is unchanged after `a38e9887f`; the later commits are tests, docs and CI.

**Apple CI** (`maui.yml` at `506bbdcba`): Mac Catalyst 331 passed, 56 skipped, 0 failed; iOS 320 passed, 66 skipped,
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
of the hosted VM), not a 4g regression. They're recorded here, not waived; the decision is the orchestrator's (open
question 3).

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
- **Not run in 4g-1:** PF6's menu-bar replacement bench on Windows (owed); the title bar's and second window's benches
  are 4g-2's.

## Shipping gate

`tests/Reactor.Maui.ShippingGate/run.sh`, packed packages in fresh consumers, at `a38e9887f` (the final product code);
the iPhone legs again at `6d0eba3c0`. Every leg exited 0 with `failures=0` and **0 IL warnings**:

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
- Coordination: from 07:2x on, every local build, device run, shipping-gate leg and benchmark waits for
  `~/.cache/devruns/BENCH_EXCLUSIVE` (the orchestrator's rule). Before the rule, this gate's Mac and iPhone legs
  (07:02–07:06) overlapped impl-4f's focused benchmark.

## Review

The design went through five two-family rounds on spec 908 (revisions 0–4). 4g-1 was approved for implementation at
revision 4; WT2 (4g-2) is revision 4's own confirmation.

## Design deviations

1. **WG1, geometry under RTL on Windows:** Reactor reads as plain MAUI there, not FD9's physical geometry (Q-5).
2. **WTh1 waits** only for a themed background, shadow or clip of a native outside the live tree; such a view shows
   its theme at its first frame, which nobody sees before.
3. **WIB1** changes `ItemBox.ToString()` on every platform (an item box reads as its item, as plain MAUI's list does).
4. **The carousel fallback** asserts Reactor's part and records MAUI's native (WCar3, WCar4); the native is the
   port's (4g-3).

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
`UISettings` events (W36), the list's late and lost selections (W23.8, W38), RTL geometry (W42.2), focus in the loading
turn.

## Open risks and follow-ups

- **Open question 3 (perf budgets on Windows):** spec 905's premise 8 rows (the unanimated cell's rebind, the fling's
  longest frame, a rebind's p95) and premise 6's controls/UpdateAll render miss on the hosted Windows VM on both arms.
  Options: accept and record them as 4d-1 did for Android's slow mode, give Windows its own measured allowances, or
  investigate the rebind cost on WinUI in phase 9's perf audit. Proposed: record them (no 4g regression, interleaved
  evidence) and take the rebind cost into phase 9.

- **Q-5 (open):** compensate RTL geometry on Windows, or keep plain MAUI's (proposed: keep, file upstream).
- **4g-2** (desktop window features, the context menu and Tab order ports, the system back, WI3's input) and **4g-3**
  (the carousel's Windows port) follow on this branch's head.
- iOS CI showed one intermittent failure per run in fixtures that pass locally (`Transition_EnterExit [controls]` at
  `81751186f`, `CollectionView_RefsInItemComponents_FollowTheirCells [controls]` at `506bbdcba`); both pass on the
  local iPhone (r1, r2). Not investigated further in 4g-1.
- **Q-6 (open):** an RTL language on Windows isn't mirrored by MAUI (W46); Reactor matches MAUI.
