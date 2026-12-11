# Phase 4g-3 gate: the carousel's Windows port (spec 908 §5.7)

4g-3 is the last third of phase 4g. 4g-1 made the MAUI renderer build and pass on Windows, and 4g-2 gave it the desktop
window features. 4g-3 gives Reactor's carousel the port it has on Apple and Android (spec 904 §5.4). Until now, Windows
ran without a port, and the fallback (spec 904 §5.13) wrote `Position` and reported MAUI's own events.

Spec 908 §5.7 was characterized on `windows-latest` (W52–W72) and revised to revision 9 before any code. Claude and
gpt-6.1-sol both approved revision 9 (`e94aabdf`). This phase implements it:

- **The handler subclass** (`ReactorCarouselViewHandler`, registered by `UseReactor` on Windows). It brackets MAUI's own
  entry points: `ConnectHandler`, the scroll viewer's discovery, and the items source's `CollectionChanged`. MAUI's
  `Position` and `CurrentItem` mappings go through Reactor's ownership rules.
- **The ownership rules** (`MauiWriteOwners`, WCP2):
  - MAUI's first change of a property inside a bracket is MAUI's.
  - Reactor's one change per setter call, matched by value, is Reactor's (WCP2.3).
  - Inside a MAUI or Reactor change's mapping, its first change has the same owner.
  - Everything else is the app's, and always maps.
  - MAUI's `Scrolled` answer is neutralized while Reactor's projection, the placement or an app's scroll is under way.
- **The port** (`WinUICarouselPort`):
  - reads the shown item from the containers in view (WCP1);
  - projects through the scroll viewer (WCP3);
  - places the list at any declaration, isolated from input, keyboard and UI Automation, under a watchdog (WCP6);
  - runs the items barrier (WCP7c);
  - refreshes `Loop` and spacing (WCP8);
  - names the items for UI Automation (WCP12).
- **The shared controller** (`CarouselPositionController`):
  - **WCP7b:** no same-turn jump on a port that says so.
  - **WCP7e:** a verified, input-free barrier completion from `Watching` projects at once, unreported.
  - **WCP13:** single-change ownership of Reactor's own call; an app command inside it supersedes the call, and the call
    issues nothing.
- **The fallback retires** (WCP10): the code from `Portless` to `ApplyFallback` is removed.

§5.7.1 of the spec ("As built") records each deviation with its evidence (AB1–AB18).

The branch is `maui/phase-04g3-carousel`, on `maui/phase-04g2-desktop` at `fa02bb0f`.

- **No WinUI or core change:** `git diff fa02bb0f -- src/Reactor src/Reactor.Core` is empty.
- **Shared MAUI renderer code changed:** the controller, the Apple and Android ports (their `TryIssue` and
  `ExpectRequest`), and `ItemsHandlers`. So the local iPhone, iPad and Android suites and the shipping gate ran, under
  the lock.

## W67's teardown crash, first

The orchestrator asked for this first. W67's characterization run ended in `0xC000027B` after its last row. The cause
was the fixture's own `list.LayoutUpdated` handler. It outlived the case, and after the unmount its `trace.Shown()`
threw `CheckFailedException` inside a WinUI event, which became a stowed exception.

- **Fix:** guarded with `done ||` in `Step()` (`WindowsCharacterization6.cs`).
- **Result:** rerun `48778870113` (job `149961746527`) ok, no crash.

**Not the carousel's, and not Reactor's** (AB13).

## Findings, fixes and tests

Rules WCP1–WCP13 are implemented as designed. Where Windows forced a change, it is recorded in §5.7.1. Each item below
has a test that fails without it.

| # | Finding (evidence) | As built | Test |
|---|---|---|---|
| 1 | The cell's item lags a publication by up to 8 frames, and recycled containers keep stale positions (−15000 DIPs at loop offsets). Run `48788311009`. | AB1: the container **in view** nearest the centre, by `IndexFromContainer` | `Gate_CarouselView_ShownGeometry` against the platform's centred text; device mutant m01 |
| 2 | WinUI's offsets are single precision. MAUI's loop starts near 9.8e7 DIPs, where offsets are 8 DIPs apart. Run `48784764981`. | AB2: aligned within `max(1, step + 0.5)` | `AlignTolerance_…`, `Placement_AtLoopOffsets_…`; headless mutant |
| 3 | `ItemsStackPanel` estimates its extent: a jump stops at 388 for 600. It also anchors, moving the offset 212 DIPs under unchanged content. | AB3, AB4: targets aren't clamped; a jump past the estimated end realizes its item first; the barrier asks again | `Target_IsMeasuredFromTheShownItem_NotClampedToTheEstimatedExtent`; device mutant m22 (survived, see below) |
| 4 | MAUI's own animated `ScrollTo` lands short or elsewhere (1030 for 1200; 812 then 600; 0 for 900). Plain MAUI loses a nested `CurrentItem` write (W72). | AB5: Reactor's handler serves `ScrollTo` through the scroll viewer once the port is ready | `CarouselView_OwnCallCommands_Windows`, `CarouselView_MauiQuiet_Windows`; device mutant m21 |
| 5 | A layout change rebuilds MAUI's item source, and the completion saw nothing laid out (left at item 0). | AB6: such a completion watches; the first verified rest projects, unreported | `WCP7e_ACompletionWithNothingLaidOut_…`; headless mutant |
| 6 | A programmatic `Focus` brings its item into view asynchronously. The keyboard fixture pressed Right before those requests ran. | AB11, test only: the fixture lets them run first | `CarouselView_Keyboard_Windows` |
| 7 | "Shrink below" stops at 388 for 600 through every ask, about one run in three. Hidden but asked only by the controller's next projection, it was still at 388 at the bound and showed the previous item for a second (run `48830952266`). | AB14: hidden (owned `Opacity`) and asked again every frame, with the panel's measure invalidated, until it lands, a manipulation starts, or 500 ms pass | `CarouselView_ItemsChange_FirstFrame_Windows` (lands within two frames, run `48834866420`) |
| 8 | An app's animated scroll stops at the estimated end (776 for 1200). | AB15: asked again from there, twice at most | `CarouselView_MauiQuiet_Windows`, `CarouselView_OwnCallCommands_Windows` |
| 9 | A ref's `ScrollTo(1)` after a publication's turn but before its barrier was measured on a list that hadn't laid the change out, and landed on item 0 (runs `48821190708`, `48821210667`). | AB16: it waits for the barrier, as a request inside the publication does | `CarouselView_ItemsChange_FirstFrame_Windows` ("a ref ScrollTo(1) in the window": reported once, rests on p0; runs `48824893647` on) |
| 10 | A gate run rendered a frame from MAUI's clamp before a barrier that ran 700 ms late on a busy UI thread: "replace all" showed y2 for two frames (gate run `48846178239`). | AB18: the scroll viewer is hidden from the publication until its barrier completes. The completion normally runs before any frame, so nothing is ever hidden on screen; when it runs late, the frames in between are hidden, not wrong. | `CarouselView_ItemsChange_FirstFrame_Windows`, its new case "replace all, stalled before the barrier" (300 ms queued at the barrier's issue). Healthy: two hidden frames, then y1 (`48874779179`). Without the hide: y2, y2, the gate's failure (`48874807807`) |
| 12 | A 730 ms UI-thread stall at a placement's start fired the watchdog's 500 ms timer in the same burst as the delayed layout pass. The placement expired and revealed p1 for two frames (gate run `48858780973`, `CarouselView_Load_Windows [direct]`). | AB17: the bound counts while frames flow. At 500 ms it expires only after 3 frames have rendered since the placement started; otherwise it checks again 50 ms later. Nothing renders during a stall, so nothing waits to be shown. | `CarouselView_Placement_Watchdog_Windows`, its new case "a stall": a 700 ms stall queued at the placement's start. Healthy: no expiry, every visible frame p3 (`48869717101`). With the old bound: expiry, p1 visible (`48869742378`) |
| 11 | The superseded-call mutant survived the device suite: the controller's re-issue (WCP13's Android shape) repaired it. | The own-call fixture now checks that the superseded projection was withheld, with no re-issue (WCP13.4) | `CarouselView_OwnCallCommands_Windows`; device mutant m06 killed on rerun |

### Tests

- **Headless:** `CarouselWindowsTests.cs` (new, 41 facts):
  - `MauiWriteOwnersTests`, on a real MAUI `CarouselView` with a mapping-playing stub handler;
  - `CarouselWindowsLogicTests`: paging, placement, motion;
  - `CarouselControllerWindowsTests`: WCP7b, WCP7e (AB6 included) and WCP13.

  `CarouselTests.cs`: the stub port takes the new seams. The fallback's three tests retire, as spec 908 WCP10 says:
  - `M1_WithoutAPort_PositionIsWritten_AndPositionChangedReported`;
  - `WCar2_AResetBeforeTheListSettles_…`;
  - `WCar2_AfterAnUnload_…`.

  `WCP10_WithoutAPort_PositionIsWrittenAtMount_AndNothingIsReported` replaces them.
- **Device:** `CarouselWindowsFixtures.cs` (new), 17 fixtures:
  - `CarouselView_Placement_Watchdog_Windows`;
  - on both registries: `Load`, `ItemsChange_FirstFrame`, `OwnCallCommands`, `MauiQuiet`, `LayoutChange`, `Keyboard`,
    `Wheel` and `ItemNames` (each `_Windows`).
  
  `WindowsPlatform.cs` gains a real `InputInjector` touch drag (W54) and UIA `ScrollItem`.
- **Skips:** the 21 `deferred-4g-3` rows in `windows-skips.tsv` are removed. **0 remain.** All 21 fixtures pass on Windows.
- **Retired:** `CarouselView_Fallback_NoPort` retires with the fallback (WCP10), as spec 908 §8's split row says.

## Mutation checks

**Headless** (`mutate-final.py`; each mutant rebuilds the test project and runs its oracle classes): **18 of 18
killed.**

| Rule | Mutant → killed by |
|---|---|
| WCP7e | `BarrierDone` only from Resting → 2 tests; `_rest` kept → 1; the input guard dropped → 2 |
| WCP7b | the flag ignored → 7 |
| WCP13 | `_inOwnScroll` discard kept → 4; superseded scroll issued → 2; no re-issue → 1; every request in the call taken as own → 4; no request taken as own → 3 |
| WCP2 | first-change-per-bracket dropped → 2; mapping ownership not inherited → 8; owners off → 9; ownership spanning the whole setter (W70's prototype flag) → 1 |
| WCP6 | placement steered by nothing → 1 |
| WCP3 | absolute target → 1 |
| AB2 | alignment at 1 DIP only → 2 |
| WCP1 | user = manipulating → 1 |
| AB6 | a completion with nothing laid out decides on nothing → 1 |

**Device** (22 product mutants on throwaway branches `mut/4g3-m01` … `m22` at `4770cf3bd`, each run filtered to its
target fixtures on `windows-latest`): **21 of 22 killed** (m06 on its rerun), and 1 survived. AB17's and AB18's mutants (`wd`, `bh`, below) are killed too.

| Mutant | Fixture that failed (run) |
|---|---|
| m01 WCP1 shown = the leftmost container in view | `Gate_CarouselView_ShownGeometry` ("the shown item is the declared one": p1 for p2) (`48848153112`) |
| m02 WCP2 owners off | `CarouselView_Swipe`, `CarouselView_MauiQuiet_Windows` (a 297-DIP jump under the finger) (`48848171975`) |
| m03 WCP2 no neutralization during projections | `CarouselView_MauiQuiet_Windows` (the neutralization witness) (`48848189782`) |
| m04 WCP2 Reactor's ownership spanning the whole setter | `CarouselView_OwnCallCommands_Windows` ((a) not reported) (`48848828265`) |
| m05 WCP13 the `_inOwnScroll` discard kept | `CarouselView_OwnCallCommands_Windows` ((a) not reported) (`48848213370`) |
| m06 WCP13 the superseded scroll issued | **survived** at `4770cf3bd` (`48848229254`): the controller's re-issue repaired it (replays 1). With the new oracle (finding 11), **killed** at `85bfb528f` (`48853114443`: "the superseded projection was withheld: expected 0, got 1"); the healthy fixture passes (`48853119611`) |
| m07 WCP6 no placement (revealed at once) | `CarouselView_Load_Windows` (visible frames show p1) (`48848246059`) |
| m08 WCP6 no isolation | `CarouselView_Load_Windows` (`48848262724`) |
| m09 WCP6 containers only (no subtree) | `CarouselView_Load_Windows` (23 control elements under the hidden list) (`48848278432`) |
| m10 WCP6 no rehide while isolated | `CarouselView_Load_Windows` (18 control elements) (`48848294669`) |
| m11 WCP6 the watchdog on `LayoutUpdated` | `CarouselView_Placement_Watchdog_Windows` (never expires) (`48848311070`) |
| m12 WCP6 no release at expiry | the same fixture (opacity 0 after expiry) (`48848329450`) |
| m13 WCP6 readiness kept false at expiry | the same fixture ("the port is ready after the expiry") (`48848346147`) |
| m14 WCP6 no release at retirement | the same fixture ("the old native's opacity restored") (`48848362749`) |
| m15 WCP7a MAUI's default items mode | `CarouselView_ItemsChange_FirstFrame_Windows` (insert before: p0 for p2) (`48848847991`) |
| m16 WCP7b a same-turn jump on Windows | `CarouselView_ItemsChange`, `CarouselView_ItemsChange_FirstFrame_Windows` (`48848387549`) |
| m17 WCP7e `BarrierDone` only from Resting | `CarouselView_ItemsChange_FirstFrame_Windows` (p1 for p3) (`48848403492`) |
| m18 WCP8 no layout refresh | `CarouselView_LayoutChange_Windows` (`48848421206`) |
| m19 WCP12 no item names | `CarouselView_ItemNames_Windows` (`48848438902`) |
| m20 WCP4 alignment skipped | `CarouselView_Wheel_Windows` ("one notch: aligned") (`48848455000`) |
| m21 AB5 MAUI's own `ScrollTo` for app requests | `CarouselView_OwnCallCommands_Windows`, `CarouselView_MauiQuiet_Windows` (`48848870122`) |
| m22 AB4 jumps not realized past the estimated end | **survived** (`48848480505`) |
| bh AB18 no hide in the barrier window | `CarouselView_ItemsChange_FirstFrame_Windows` ×2 ("replace all, stalled before the barrier": y2 for y1) (`48874807807`, at `3532c2016`) |
| wd AB17 the bound fires regardless of frames | `CarouselView_Placement_Watchdog_Windows` ("a stall: the placement completed without the bound": 1 expiry) (`48869742378`, at `0e91d9c87`) |

**m22's survival is a finding, not a gap in the oracle.** AB4's realization only shortens the hidden placement and makes
the panel's stall rarer. For example, in that run position 4 was hidden for 3 frames, against 1 in 11 of 13 healthy
runs. Correctness rests on the placement's corrective jumps (m07, m08) and AB14's per-frame chase. Both are covered,
and with them no visible frame is wrong. The hidden-frame count is no discriminating oracle: healthy runs also show 3
hidden frames, in 2 of 13.

N/A: "restore by `ClearValue`". The scroll viewer's root is never written, so there is nothing to clear.

## Windows gate

**The final code is `3532c2016`.** The docs heads `36a5c7f87` and `1050e448f` have the same `src` and `tests`. Three gate
runs at that code have **405 passed, 37 skipped, 0 failed**, in gate mode: `48876617935`, `48876653621` and
`48885650473`. Each had no crash or hang, `REACTOR-DEVICE-TESTS-DONE exit=0`, and the Release build and headless job
green.

Three more runs at the same code each failed outside the gate's clean bar:

- `48876636598`: 404 / 37 / 1, `Interaction_Recycle`. This is 4g-2's OLE drag from a rebound cell, and the drop received
  nothing.
- `48885633096`: 404 / 37 / 1, `Interaction_Pinch_Dynamic`. The gesture split.
- The pull request's default-suite run `48885789587`: 403 / 37 / 2.
  - `Entry_InputBeforeRender [controls]`: a keystroke.
  - `CarouselView_LayoutChange_Windows [controls]`: residual R4, below.

- **The skip count dropped from 4g-2's 58 to 37:** the 21 `deferred-4g-3` rows now pass. Every remaining skip is
  inventoried, and the gate fails closed otherwise.
- **The total is 442 against 4g-2's 427**, with 17 new Windows fixtures and the fallback fixture retired.
- **All 40 carousel fixtures passed in every gate-mode run since `0e91d9c87`, eight of eight.** The pull request's
  default-suite run had one carousel failure, R4.

The other failures were all in fixtures that 4g-3 doesn't touch, and they are runner flakes:

| Head | Runs | Result |
|---|---|---|
| `36a5c7f87` (docs; the final code) | `48885650473`, `48885633096`, PR `48885789587` | 405/37/0, 404/37/1 (`Interaction_Pinch_Dynamic`), 403/37/2 (`Entry_InputBeforeRender [controls]`, **`CarouselView_LayoutChange_Windows [controls]`**: R4) |
| `3532c2016` (final) | `48876617935`, `48876653621`, `48876636598` | 405/37/0, 405/37/0, 404/37/1 (`Interaction_Recycle`) |
| `0e91d9c87` (AB17) | `48873580033`, `48873618851`, `48873600343` | 405/37/0, 405/37/0, 402/37/3 (`Transition_EnterExit [direct]`, `Interaction_Pinch_Values [direct]`, `Entry_InputBeforeRender [controls]`) |
| `f65d81b43` (AB16, AB14's chase, AB18) | `48858760912`, `48858780973`, `48858798828` | 404/37/1 (`Interaction_Pinch_Values [direct]`), 403/37/2 (the same, plus **`CarouselView_Load_Windows [direct]`**: finding 12), 404/37/1 (`Transition_EnterExit [controls]`) |
| `4770cf3bd` | `48846200042`, `48846178239`, `48846220967` | 405/37/0, 402/37/3 (`Interaction_Pinch_Dynamic`, plus **`CarouselView_ItemsChange_FirstFrame_Windows [controls]`** and **`CarouselView_MauiQuiet_Windows [direct]`**: findings 10 and 13), 404/37/1 (`Interaction_Pinch_Values [direct]`) |

**Each fixture failure outside the carousel is a runner flake:**

- **The pinch:** the gesture splits mid-pinch (`…CEBC…`).
- **`Transition_EnterExit`:** a UI-thread stall during the tween. 4g-1 recorded the same on Windows CI.
- **`Entry_InputBeforeRender`:** a keystroke.
- **`Interaction_Recycle`:** an OLE drop.

None runs code that 4g-3 changed: the only Windows product change outside the carousel is the handler registration for
`ReactorCarouselView`.

**The pinch was measured against the base.** It failed in 6 of 14 gate runs on this branch against none of 4g-2's base
gates `48855305159` and `48855325395` (369 / 58 / 0 both), so it was run alone (`filter=Interaction_Pinch`):

- **the base `fa02bb0f`:** failed 1 in 3, with the same split (`48871088414`; `48871120665` and `48871153898` passed);
- **this branch:** failed 1 in 4 (`48868089213`; `48871104978`, `48871137227` and `48871170219` passed).

The flake reproduces at the base, with no carousel fixture before it.

**Finding 13** (`CarouselView_MauiQuiet_Windows [direct]`, gate `48846178239`): "CurrentItem = p4 nested in MAUI's
mapping" rested on MAUI's item 2, reported once, instead of the app's 4. It didn't recur in the 3 full carousel runs
and 9 gate runs since. Those runs carry the owners' and the port's trace for the case: the healthy order is
`Position=1:Maui CurrentItem=p1:Maui CurrentItem=p4:App Position=4:Maui`, and the app's scroll is issued from MAUI's
mapping. **Open:** the trace will show the cause if it recurs. The oracle is unchanged.

## Device suites and the shipping gate (local, under `BENCH_EXCLUSIVE`)

The shared code (the controller, the Apple and Android ports, `ItemsHandlers`) is unchanged since the snapshot
`d5169ff37`. `git diff d5169ff37 HEAD -- src` touches only `CarouselPort.Windows.cs`, which is `#if WINDOWS`.

| Suite | Result at `d5169ff37` |
|---|---|
| iPhone (`FBB64EA5…`) | **369 passed, 73 skipped, 0 failed** |
| iPad (`222A93E8…`) | **381 passed, 61 skipped, 0 failed** |
| Android (`emulator-5560`) | **373 passed, 69 skipped, 0 failed** |

The new Windows fixtures skip on these platforms (`WinOnly`).

**The shipping gate**, at `d5169ff37` (packed fresh), with `REACTOR_SHIP_PUBLISH=1` for the NativeAOT and trimmed legs: **all 9
legs `failures=0`, 0 IL warnings.**

| Leg | Checks |
|---|--:|
| pack | ✅ |
| headless | 12 / 12 |
| C# Mac Catalyst | 24 / 24 |
| XAML Mac Catalyst | 14 / 14 |
| C# iPhone | 24 / 24 |
| NativeAOT Mac Catalyst | 22 / 22 |
| NativeAOT iPhone | 22 / 22 (rerun alone under the lock, 20:50: in the chain, its build's `tee` was SIGTERMed at 18:33 after the build finished, exit 143, with no result) |
| C# Android | 24 / 24 |
| trimmed Android | 22 / 22 |

**The local Mac Catalyst suite** wasn't run. It can hang on the pre-existing TemplatedCell2 defect, which PR #33 fixes and
this base doesn't have. Apple CI's Mac job is the Mac evidence.

## Performance

**The Windows paired benchmark passes the gate** (spec 908 §7.3). Run `48818283211`: `paired.py`, 9 rotated quadruplets on
one `windows-latest` runner; baseline the 4g-2 product `fa02bb0f`, candidate `7b1ca3afc`, one harness.

- The candidate is within T on all 24 metrics.
- Baseline against baseline is within tolerance everywhere.
- The injected candidate failed adequately on every metric the injection reaches.
- Mount, Reverse, UpdateAll and UpdateOne moved between −2.8% and +1.8% on both registries.
- Unproven power, listed and not counted: every layout metric, and UpdateOne's render and allocations.

The product changed after `7b1ca3afc` only in the Windows carousel port (`CarouselPort.Windows.cs`). No benchmark leg
mounts a carousel (`git grep Carousel -- tests/Reactor.Maui.Benchmark` is empty).

**The animation budgets pass** under rule 1, two runs: the per-tick, fling, rebind and retirement rows, and the unanimated
cell's rebind (+5.6% / +4.7% within 8.6% / 6.7%; +2.8% / −6.4%).

**The look leg misses the one row that 4g-1 and 4g-2 recorded as pre-existing on the hosted VM:** controls/UpdateAll render,
+17.8% and +17.9% against 10%. 4g-2's baseline measured +18.5% and +21.1% with the same harness. That was decided: no
Windows allowances, phase 9's perf audit. 4g-3 changes no path the look leg runs: it mounts no carousel. Everything
else in the look leg passes: Mount, Reverse, direct UpdateAll, and the theme switch at 1.01× and 1.13× / 1.11× of MAUI.

## Apple CI

`maui.yml`, dispatched on the branch:

| Head | Run | Build | Mac Catalyst | iOS |
|---|---|---|---|---|
| `428de5888` | `48821295883` | cancelled at its 90-minute timeout: the runner spent 74 minutes linking one `maccatalyst-x64` device-test build | **357 / 85 / 0**, interop 5 / 5 | **347 / 95 / 0** |
| `4770cf3bd` | `48850109634` | ✅ | 356 / 85 / 1: `Animation_CellsReuse [controls]` (item 99 at 0.3, 4g-2's known CI Mac row). Its rerun: **357 / 85 / 0**, interop 5 / 5 | **347 / 95 / 0** |
| **`3532c2016`** (the final code) | `48876674086` | ✅ | **357 / 85 / 0**, interop 5 / 5 | 346 / 95 / 1: `CollectionView_RefsInItemComponents_FollowTheirCells [controls]` (the CI simulator recycled no cell, 4g-1's known row). Its rerun: **347 / 95 / 0** |

## Release build and headless

- **Mac:** `dotnet restore Reactor.Maui.slnx -p:Configuration=Release`, then `dotnet build Reactor.Maui.slnx --no-restore -c Release`, at
  `4770cf3bd`: **0 warnings, 0 errors**. After it, only Windows-only code (`#if WINDOWS`) and device tests changed;
  Apple CI's Release build of all platforms is green at `3532c2016`.
- **Windows:** the Release build and headless job is green in each gate run (above).
- **Headless (Release) on the Mac:**
  - `Reactor.Maui.Tests`: **2,559 / 2,559**. `WM_OpenWindow_AppliesTheSpec…`, which failed on this Mac in an earlier
    Debug run and also fails at the base `fa02bb0f` there, passes in this run.
  - `Reactor.Maui.Engine.Tests`: **92 / 92**.

## Upstream (MAUI) issues: pending approval, none filed

Spec 908 §5.7's "Upstream (MAUI) issues found":

- MAUI's Windows `CarouselView` animated `ScrollTo` jumps, measures, jumps back and animates by the measured distance,
  and lands short or elsewhere when anything moves the list in between.
- Plain MAUI loses a `CurrentItem` written in a nested `CurrentItemChanged` handler (W72).
- Its Windows handler, disconnected while its list stays in the tree, throws from `ItemsViewHandler.HandleScroll`
  ("PlatformView cannot be null").
- It ignores a new `Loop` and a new spacing after creation (WCP8's premise).

## Open for the orchestrator

- **Residual R4: a swipe forward right after `Loop` is turned on at runtime can bounce once.**
  - **What happens:** MAUI rebuilds its item source for WCP8's refresh and leaves the list at the start of its loop range.
    There, the panel's estimated extent can stop a swipe 132 DIPs past the item, so it snaps back. In the PR's run
    `48885789587`, two swipes both bounced, at 1306 and 1324. In every other run the swipe passed, at 1416–1633, so the
    rate is 1 failure in about 65 runs of the fixture.
  - **What was tried:** recentring the list in its loop range at the barrier, the way MAUI's own creation places it (W63).
    It was tried in `b97ad369b` and reverted.
    - Realizing the middle item made the panel re-estimate its extent and anchor repeatedly. The controller took the shift
      for input and reported 3 (runs `48893918436`, `48893932312`).
    - Its fixture assertion ("the list sits away from its loop range's ends") did discriminate: the run without the
      recentre failed it, at index 9 of 655,360 (`48893958299`).
  - **Status:** the fixture is unchanged. A runtime `Loop` toggle is rare, plain MAUI ignores it entirely (WCP8's premise),
    and the declared item and the reports stay correct. Only the first swipe's travel is short. Phase 9 or MAUI's own fix
    of the panel's estimate.
- **m22** survives as explained above. AB4 is kept as a latency measure. Removing it would be the alternative.
- **Finding 13** (above): one lost nested `CurrentItem` command in gate `48846178239`. It is traced now and hasn't
  recurred.
- **`Gate_CarouselView_ShownGeometry`** failed in two full carousel runs: once at `428de5888`
  (`48821190708`) and once at `c7d712a4a` (`48824913222`).
  - **What failed:** the case was the loop, item 1, after the panel re-anchored the loop by −2.58 M DIPs. The platform's
    centred text read p2 while the port read p1.
  - **What the second run's diagnostic showed:** the containers in view were index 327686 at −8 DIPs, reading "p1", and
    327687 at 288, reading "p2". So the p2 text nearest the centre came from outside them.
  - **Since then:** the failure didn't recur in the 12 full carousel runs, 3 filtered runs and 12 gate runs that followed.
    Those runs carried the extended diagnostic (every text near the centre, its container and its hidden ancestors).
  - **Hypothesis:** a recycled container's stale text, which the oracle's text walk reads. It is unconfirmed.

  The oracle is unchanged.
