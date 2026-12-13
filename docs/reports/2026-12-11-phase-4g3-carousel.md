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
  - `CarouselView_LayoutChange_Windows [controls]`: residual WCP-R1 (was R4), below.

- **The skip count dropped from 4g-2's 58 to 37:** the 21 `deferred-4g-3` rows now pass. Every remaining skip is
  inventoried, and the gate fails closed otherwise.
- **The total is 442 against 4g-2's 427**, with 17 new Windows fixtures and the fallback fixture retired.
- **All 40 carousel fixtures passed in every gate-mode run since `0e91d9c87`, eight of eight.** The pull request's
  default-suite run had one carousel failure, WCP-R1 (was R4).

The other failures were all in fixtures that 4g-3 doesn't touch, and they are runner flakes:

| Head | Runs | Result |
|---|---|---|
| `a44fedd73` (review round, final code) | `48931639709`, `48931660494`, `48931650584` | 409/37/0, 409/37/0, 408/37/1 (`Interaction_Pinch_Values [direct]`) |
| `82d414e9c` (review round) | `48926137511`, `48926147557`, `48926157534` | 409/37/0, 407/37/2 (**`Gate_CarouselView_RestDetection`**: AB30's premise change; `Flow_Walk [controls]`), 408/37/1 (`Transition_EnterExit [direct]`) |
| `ddc4eba50` (review round) | `48920802333`, `48920813704`, `48920824376` | 406/37/3, 407/37/2, 407/37/2: **`CarouselView_MauiQuiet_Windows`** ×2 each (the M1 case's premise, fixed in `accab94bb`), plus `Interaction_Pinch_Values [direct]` once |
| `ed2ffe311` (review round) | `48913869664`, `48913881849`, `48913893062` | 407/37/2 (**`Gate_CarouselView_RestDetection`**: the null-sample crash, AB30; `Interaction_Pinch_Values [direct]`), 408/37/1 (the same pinch), 408/37/1 (`Inclusion_Readback [direct]`) |
| `36a5c7f87` (docs; the final code) | `48885650473`, `48885633096`, PR `48885789587` | 405/37/0, 404/37/1 (`Interaction_Pinch_Dynamic`), 403/37/2 (`Entry_InputBeforeRender [controls]`, **`CarouselView_LayoutChange_Windows [controls]`**: WCP-R1) |
| `3532c2016` (final) | `48876617935`, `48876653621`, `48876636598` | 405/37/0, 405/37/0, 404/37/1 (`Interaction_Recycle`) |
| `0e91d9c87` (AB17) | `48873580033`, `48873618851`, `48873600343` | 405/37/0, 405/37/0, 402/37/3 (`Transition_EnterExit [direct]`, `Interaction_Pinch_Values [direct]`, `Entry_InputBeforeRender [controls]`) |
| `f65d81b43` (AB16, AB14's chase, AB18) | `48858760912`, `48858780973`, `48858798828` | 404/37/1 (`Interaction_Pinch_Values [direct]`), 403/37/2 (the same, plus **`CarouselView_Load_Windows [direct]`**: finding 12), 404/37/1 (`Transition_EnterExit [controls]`) |
| `4770cf3bd` | `48846200042`, `48846178239`, `48846220967` | 405/37/0, 402/37/3 (`Interaction_Pinch_Dynamic`, plus **`CarouselView_ItemsChange_FirstFrame_Windows [controls]`** and **`CarouselView_MauiQuiet_Windows [direct]`**: findings 10 and 13), 404/37/1 (`Interaction_Pinch_Values [direct]`) |

**Each fixture failure outside the carousel is a runner flake:**

- **The pinch:** the gesture splits mid-pinch (`…CEBC…`).
- **`Transition_EnterExit`:** a UI-thread stall during the tween. 4g-1 recorded the same on Windows CI.
- **`Entry_InputBeforeRender`:** a keystroke.
- **`Interaction_Recycle`:** an OLE drop.
- **`Inclusion_Readback [direct]`:** once (`48913893062`), not since.
- **`Flow_Walk [controls]`:** **1 failure in 29** saved full-suite Windows runs of this branch and the base (`48926147557`:
  after the clear, one realized cell still read right-to-left, 9 left and 1 right). It walks a `CollectionView`'s cells
  for `FlowDirection` and mounts no carousel; the base's two gates passed it. 4g-1 saw a different `Flow_Walk` assertion
  fail on Windows (its fresh-RTL positive control).

**Test premise change in the review round (AB30, accepted provisionally pending the verifiers):**
`Gate_CarouselView_RestDetection` used to dereference the port's sample with `!` on every frame of the projection, an
implicit "never null". On Windows the sample is null for one frame where a far animated `ChangeView` starts, because
WinUI re-realizes the panel (it crashed the fixture in `48913869664`, then failed the explicit count in `48926147557`).
A null sample is the port's "nothing laid out", and the controller keeps looking past it (`IdleFrameLimit`), so it can't
make a rest. The fixture now allows at most 2 null frames before the first sample and still requires every frame
sampled after it; Apple and Android, where it also runs, never had one.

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

## PR #35 review round (3 high, 13 medium, 10 low)

The review of `3cc476bcb` (7 Claude dimensions, a gpt-6.1-sol cross-check) is fixed on the branch. Each finding has a fix,
a test that fails without it, and a mutant, except where the table says otherwise. Device mutants ran on throwaway
branches, filtered to their target fixtures on `windows-latest`. Headless mutants ran with `mutate-review.py`: 11 of 11
killed. The original 18 headless mutants were rerun at the new code: 18 of 18 killed.

| Finding | Fix | Test | Mutant → result |
|---|---|---|---|
| H1 an app's scroll target sticks | `AppScrollTarget`. A scroll that changes nothing never starts. A change off its path is someone else's and ends it. Reactor's own scroll and the bound end it. An ask is re-planned from the item shown, and one the scroll viewer clamps is looked at again. Until it is over, the scroll is motion in the sample (spec AB20) | device `CarouselView_Keyboard_Windows`: `ScrollTo(shown)` at rest, then Right, then a declared change; the scroll's witness and motion. Headless `H1_*` (6) | headless 3 of 3 killed. Device r01c (a no-op starts) **killed** (`48917611593`), r09b (not motion) **killed** (`48913960616`). r02 (own `ScrollTo` leaves it): **equivalent** (below). r10 (asked again with the old target): **survived** (below) |
| H2 obsolete barrier completions | `PortBarriers` generations: only the newest completion closes the window, runs the deferred request and releases the hide (AB21) | device `ItemsChange_FirstFrame`: overlapping publications, the older barrier first, a stall between. Headless `H2_*` (2) | headless 2 of 2 killed. Device r03 **killed** (`48911377097`: y2 visible before y1) |
| H3 a command inside a replay lost | replays looped, bounded by `MaxReplays` = 3; WCP13.4's text corrected (AB22) | headless `WCP13_ACommandMadeInsideTheReplay_…` (3 → 1 → 4: the last native scroll is 4, reported once) and `…RedirectingForever_…` | headless 2 of 2 killed (one replay only; the bound + 1) |
| M1 projections rest within 0.5 DIP | the offset's resolution (`AlignTolerance`), in the port and `OwnScrollPending`; neutralization bounded by the pending signal (AB23) | device `MauiQuiet` Loop case (project, Right, then the ref's `Position` = the old value); headless `M1_…` | headless killed. Device r04 (the port's line alone): equivalent (below). r04f (both, at `82d414e9c`) **killed** (`48926135313`: the foreign scroll's rest never reported) |
| M2 deferred requests by index | by item, resolved at the completion (AB24) | device `ItemsChange_FirstFrame`: an item request in the window, then an insert before it | r05 **killed** (`48911402138`: p2 for p3) |
| M3 no `UseReactor()` is silent | MAUI 11.0.0 resolves a base type's registered handler before a subclass's `[ElementHandler]` (`MauiHandlersFactory.GetHandler`), so the view can't pick its handler. The failure is loud instead: an error on the trace listeners naming `UseReactor()`, plus the event-source warning, once per process; README; AB19 | device `CarouselView_MissingHandler_Windows` (MAUI's handler: no port, one error; Reactor's: a port, none) | r08 **killed** (`48911440828`) |
| M4 docs | README (the Carousels and Windows sections, `UseReactor`'s reasons, Windows-only behaviours, WCP-R1), CHANGELOG (a 4g-3 entry and the stale lines), spec 902 rows 57 and 141, spec 904's superseded notes | — | — |
| M5 gate premise 4 | `CarouselView_OwnershipPremise_Windows`, the last Windows carousel fixture: the process's MAUI-owned `CurrentItem` mappings skipped and run, over every carousel (AB27) | the fixture: skipped 316–322, run 0, in every run since | — |
| M6 `Measure` doesn't use `Nearest` | it does (AB25) | `Nearest_*` (headless); device `ShownGeometry` | the first round's m01 (leftmost) is the same oracle |
| M7 the obsolete-completion test | publishes twice and asserts it; a stale completion scrolls nothing; the window stays open | `WCP7e_AnObsoleteCompletion_ProjectsNothing_AndLeavesTheNewerWindowOpen` | the epoch guard off: killed (3 tests) |
| M8 item requests had only a negative test | positive by item; WCP13 equal-to-target by item | `ARefScrollToByItem_IsAnAppCommand_ReportedOnce`, `WCP13_AnAppRequestByItem_…` | item requests unresolved: killed (2) |
| M9 the guard's test asserted its opposite | renamed; the guard driven both ways | `ACurrentItemChangedSinceMausChange_IsMapped_NotSkipped`, `MausAnswerWhoseValueStillHolds_IsSkipped_PositiveControl` | the value guard off: killed |
| M10 W70.2/W70.3a's write not proven mid-projection | `Equal(OwnProjecting, motionAtWrite)` | device `MauiQuiet` | — |
| M11 AB4 unkillable | removed (AB4's row) | the placement, barrier and chase oracles cover jumps past the estimate | — |
| M12 reload and handler replacement untested | a list loaded again is placed again (WinUI reloads it at offset 0, and its rest there read as input: AB26) | device `CarouselView_Reload_Windows`: the same native out of its panel and back, and a real handler replacement on `[controls]` | r06 **killed** (`48911415032`: p0, reported 0) |
| M13 R4 → WCP-R1 | a list MAUI rebuilt is placed again, isolated (WCP-R1); a looping placement doesn't run off its range's start | device `LayoutChange` (a swipe at the first touchable frame, then back); W73 stress: **0 of 10 bounced** (`48911293888`; before, 2 of 4 on an immediate swipe) | r07 **killed** (`48911428137`) |
| L1 the touch hold unbounded | a 10 s deadline, the foreground checked every iteration, the contact lifted on failure | — | — |
| L2 dead `Shown`/`PlacementTarget` | deleted with their tests | — | — |
| L3 duplicate `RequestedIndex` | the handler reuses `CarouselViewHandler.RequestedIndex` | M8's tests | — |
| L4 triple target math, double walk | `PlanTarget`: one walk | — | — |
| L5 one-shot timers | the barrier's bound and `NextFrame`'s fallback through `Dispatcher.DispatchDelayed` | — | — |
| L6 the MAUI-bump pin | recorded: W70 rerun by hand at a bump | — | — |
| L7 `Sample()` cost | measured in `CarouselView_Load_Windows`: median **0.04–0.08 ms**, p95 0.06–0.15 ms (the max, 150–254 ms, is a GC or a frame inside one sample) | — | — |
| L8 R4 collides | renamed WCP-R1 (spec, report, README) | — | — |
| L9 the watchdog fixture's registry, the `ClearValue` N/A | recorded (AB29) | — | — |
| L10 status | spec 908's status line, the W range (W52–W75) and §8's row | — | — |

**The three folded findings:**
- **WCP-R1:** above.
- **The two `ShownGeometry` misses (W74):** the oracle read the text block nearest the centre. At a looping list's 8-DIP
  offsets, a left-aligned label sits 145 DIPs left of its container's centre, so the next item's label was nearer in 10
  of 50 steps while the screen showed the declared item. The oracle now reads the container nearest the centre (AB28).
  The port was right in every case.
- **The lost nested `CurrentItem` (W75):** 0 of 20 on both registries. It stays traced (AB29).

**Mutants that don't fail:**
- **r02 is equivalent.** Reactor's own scroll can't start while an app's scroll is active. The scroll is motion (H1), so
  no rest is verified, and Windows never replays. The `Clear()` is kept as defence.
- **r04 is equivalent alone.** The pending signal's tolerance ends the neutralization by itself.
- **r10 survived.** Re-planning matters only when the panel moves the content under the offset during the scroll. That
  is timing-dependent: it happened in `48902395071`, before the fix. The decision it feeds, "the target offset with
  another item there is asked again", is killed headless (`H1_TheTargetOffsetReachedWithAnotherItemThere_IsAskedAgain`).

**Device mutants, all runs:** r01 and r01b (a no-op starts) survived the earlier Keyboard case, which never asked for the
shown item animated; r01c, after the case gained the animated ask and its witness, killed it. r09 survived the earlier
`MauiQuiet` case; r09b killed it. r04b survived because the case's projection landed exactly on a start on the 8-DIP
step; r04c was killed only by the drag oracle (inconclusive) and r04d only by the case's premise (the healthy run
failed it too, `48919949961`). The case now picks the pages whose target is off the step, and r04e was killed by the
positive control that the foreign scroll comes inside the bound (the 0.5 DIP landing keeps the controller projecting).
With the case waiting for the scroll viewer's landing, r04f is killed by the oracle itself.

**Late fixes (after the review's fixes, from the gate runs):**
- **An app's re-ask spent both asks at one stop** (`48920792455`, `OwnCallCommands [direct]`: `Position` = 4 inside
  Reactor's 2 reported 3). A final raised inside the ask's own layout pass now counts as the stop being asked about, and
  the clamp recheck waits 150 ms for a `ViewChanging` instead of one frame (the re-ask's animation hadn't started by the
  next frame). Timing-dependent (1 of 8 runs), so no device mutant tells it apart; recorded in AB20.
- **`RestDetection`'s first frame** (`48926147557`): one null sample where a far animation starts (WinUI re-realizes
  the panel). The fixture used to dereference it with `!` (the earlier nullable crash). It now allows at most 2 leading
  null frames, which the controller keeps looking past, and still requires every frame sampled once the port has shown
  one (AB30). This relaxes the old implicit "never null"; the controller's contract is that null is "nothing laid out".
- **A list loaded again** is hidden at the reload, samples nothing until its first frame, and is placed again only if
  its offset moved (AB26).

### The review round's evidence

The earlier sections hold the pre-review evidence (`3532c2016`). This round's, at the final head `a44fedd73`:

- **Windows gate** (`gate=true`): `48931639709` **409 / 37 / 0**, `48931660494` **409 / 37 / 0**, `48931650584` 408 / 37 / 1
  (`Interaction_Pinch_Values [direct]`, the pinch flake that reproduces at the base). All 42 carousel fixtures pass in
  each; premise 4's fixture reads 322–326 MAUI-owned mappings skipped and 0 run. The Windows Release build and headless
  job is green in each. 0 `deferred-4g-3` rows remain in `windows-skips.tsv`.
  - At `82d414e9c`, one run before the `RestDetection` fix: 409 / 37 / 0 (`48926137511`); the other two failed
    `RestDetection`'s leading null frame (AB30), `Flow_Walk [controls]` once (one cell kept RTL after the clear; not a
    carousel path, first seen here) and the known `Transition_EnterExit`.
  - At `ddc4eba50`, before the M1 case's premise fix: only that premise failed (plus one pinch flake).
- **Apple CI** (`maui.yml`) at `a44fedd73`, run `48931508303`: build ✅, **Mac Catalyst 357 / 89 / 0**, interop 5 / 5,
  **iOS 347 / 99 / 0**. At `54720c32b` (`48911306325`): the Mac job ran out of its 4,200 s budget twice (425 ok,
  0 not ok when stopped; the build took most of the budget), and iOS failed only the known
  `CollectionView_RefsInItemComponents_FollowTheirCells [controls]` CI row (fixed in #33).
- **Local devices under `BENCH_EXCLUSIVE`** at `54720c32b` (the shared controller's H3 change; only Windows-only code and
  tests changed after it):
  - iPhone: **369 / 77 / 0**;
  - iPad: **381 / 65 / 0**;
  - Android `emulator-5560`: 371 / 73 / 2: `Entry_Selection_Characterization_Focused [direct]` (a selection reported
    as 16,0 then 0,0) and `Interaction_DragDrop_Lease` (no terminal after an ancestor's removal). Neither is a carousel
    path. Their filtered reruns (×3) are queued under the lock, which another agent holds.
  - shipping gate: **9 / 9 legs `failures=0`**, 0 IL warnings.
- **Windows paired benchmark** at `54720c32b` (`48911281499`): **the candidate passes all 24 metrics**, but the run's
  B-vs-B control failed on `Mount/*/render`, so the run doesn't count. The animation leg missed `cell/direct/rebind`
  per animated host (p95 57 µs against 50) in both runs, and the look leg missed the known controls/UpdateAll render
  (+19.4% / +16.4%). The benchmark mounts no carousel and none of its source changed. The rerun at `a44fedd73` is
  `48940021373`.
- **Headless (Release, Mac):** `Reactor.Maui.Tests` **2,571 / 2,571** (one earlier run had one flaky failure that passed
  on rerun); `Reactor.Maui.Engine.Tests` **92 / 92**. Mac Release build of `Reactor.Maui.slnx` at `54720c32b`:
  **0 warnings, 0 errors**.

## Verification round 1 (V1–V7, spikes S1 and S2)

Both families requested changes at `7eb5d1968`. Each finding has a fix, a test that fails without it, and a mutant.

| Finding | Fix | Test | Mutant → result |
|---|---|---|---|
| V1 a no-op or refused `ChangeView` while motion is in flight | `AppScrollDriver.Start` (AB20): a request that changes nothing ends at once only with nothing in flight (no projection, motion, app scroll, or change issued and not final); in flight it is issued and retargets; a `ChangeView` WinUI refuses there is the imminent view's target (its current-or-imminent rule, `ScrollViewer_Partial.cpp`), so the scroll stays on its way | headless `V1_AScrollToWhereTheListIs_WhileAProjectionIsInFlight_…`, `V1_ATwinRequestBeforeTheFirstMoves_…` (each with its positive control); device `CarouselView_AppScrollInFlight_Windows` (a0) the command in the projection's own turn, (a) at its first frame, (b) twin requests before the first moves with a transaction waiting | headless 3/3 killed (the short-circuit, the refusal, the in-flight test without the app's own change). Device: v1a (the short-circuit) **killed** by (a0) (`48953328460`: nothing reported, the projection landed on 3); v1b **survives on device** (the refusal was not observed on device): in (b) WinUI never refused the twin (the second plan, measured as the content moved, was 880 not 900, so its `ChangeView` retargeted), so the refusal path was exercised only headless, where it is killed |
| V1(a), found by the device case | **Shared controller (AB33):** an app's command is input wherever it rests. The controller judged the command's rest against its last verified rest (0), so a command back to the item still shown during a projection was projected over on every platform | headless `V1_ARefCommandBackToTheLastRest_DuringAProjection_IsReported` (fails without it: nothing reported, the projection re-issued); device (a) | device ab33 **killed** (`48950081833`: reported nothing) |
| V2 a re-placement drops accepted commands | an app's request made while the list is out of the tree, deciding its reload, or being placed again is held, as a barrier holds one, and runs once the list is shown (and no barrier is pending); one on its way when the list is placed again is kept the same way; a barrier's completion doesn't run it while the list is unready | device `CarouselView_Reload_Windows`: a ref `ScrollTo(1)` as the list loads again lands, reported once | device v2 (the re-placement drops it) **killed** (`48950049514`); v2b (requests while unloaded not held) **killed** (`48951318657`: nothing reported) |
| V3 the re-ask orchestration untested | `AppScrollDriver` behind `IAppScrollSurface` (the port's adapter; a fake headless). **The 150 ms recheck is gone:** WinUI's `ChangeView` return tells a refused ask (nothing in flight: nothing will be raised), and a clamp is predicted from the panel's edge (the list at its estimated end, the ask past it); either is looked at again at the next frame, and any other ask waits for its change's final | headless `V3_*`: a final inside the ask's layout pass, the re-plan from the item shown, an ask whose animation hasn't started by the next frame, a clamped ask looked at again until over, an obsolete recheck | headless 6/6 killed, **including r10** ("the ask keeps the old target") and the `_inAsk` removal |
| V3, found by the gate (`48956348346`, `MauiQuiet [controls]`, "Position = 4 nested in MAUI's answer") | an app's request made inside a final's dispatch (MAUI's `Scrolled` answer runs in the scroll viewer's `ViewChanged`, which reaches MAUI's handler before the port) no longer takes that final, at the panel's edge, for its own stop: it spent both asks and the scroll ended at 2. The handler brackets MAUI's `ViewChanged` subscription as it does `SizeChanged` (`InFinalDispatch`) | headless `V3_TheFinalBeingDispatchedWhenTheRequestWasMade_IsNotItsStop` (with its positive control) | headless killed |
| V4 deferred items by reference | resolved by key | M2's device case; AB24 | the M2 device mutant r05 covers the resolution |
| V5 a same-direction key or wheel re-asked | a stop short is the scroll's own only at the panel's estimated end (or start); short elsewhere on its path it is someone else's input and ends the scroll | headless `V5_AStopShortOnItsPathAwayFromThePanelsEdge_…` (with its positive control); `H1_*` updated | headless killed |
| V6 0.5-DIP comparisons | the barrier's re-asks, its hide and the chase use `AlignTolerance` | M1's cases | — |
| V7 docs and tests | AB3 no longer cites AB4; the positive-control port is disposed; AB30's allowance is Windows-only (0 elsewhere) with the count in the note; WCP-R1's wording (moot after S1) | — | — |
| **S1** (spike) WCP-R1 | **adopted:** a `Loop` or spacing change remounts the carousel on Windows (`CarouselViewHandler.CanUpdate`; AB31). MAUI's creation centres the new list; WCP8's rebuild (`RefreshLayout`, `AfterPublish`, its re-placement) is removed. **WCP-R1 is closed**, and the documented limitation is withdrawn. A deviation from spec 904 rule 3 is recorded: the remount is at the render, so a gesture in progress on the carousel ends | device `CarouselView_LayoutChange_Windows`: a new view at index 327,679 of 655,360 (the middle), every visible frame the declared item, nothing reported, swipes forward and back at once; spacing remounts too | device s1 (no remount) **killed** (`48950070259`) |
| **S2** (spike) M3 | **adopted:** `CarouselHandlerBinding` gives the carousel `ReactorCarouselViewHandler` with its parent's `MauiContext` as the parent's handler arrives (MAUI 11.0.0's `ToHandler` keeps it), only where MAUI's registrations resolve another handler (AB32). The loud error stays as the fallback | device `CarouselView_WithoutUseReactor_Windows` on both registries: a `ReactorView` whose context resolves handlers as an app without `UseReactor()`, in a WinUI popup; with the binding, Reactor's handler, placed at the declared item, a declared change projected (`48948987650`) | the binding off is the in-fixture positive control: MAUI's handler, no port |

**Headless mutants of this round:** 10 of 10 killed (`mutants-headless-v1c.txt`: V1 ×3, V3 ×6 with r10 and the
`_inAsk` removal, V5), each build clean; the controller's AB33 test fails without its fix (positive: it was written
first and failed). `Reactor.Maui.Tests` (Release) **2,581 / 2,581**, `Reactor.Maui.Engine.Tests` **92 / 92**; the Mac
Release build of `Reactor.Maui.slnx` **0 warnings, 0 errors** (at `6fc3c6cdd`; only Windows-only code changed after).

**Also found and fixed by the device cases:** Reactor's own change now counts as in flight until its final, superseded or
not (an app's command marks the controller's call superseded before its request reaches the port, while the animation
still runs: (a0) failed on the healthy code before, `48951299253`).

**Evidence at the final code `258ca791b`** (the heads after it change only docs):
- **Windows gate ×3:** `48961401172` **413 / 37 / 0**, `48961409636` **413 / 37 / 0**, `48961393116` 412 / 37 / 1
  (`Transition_EnterExit [direct]`, the known UI-thread-stall flake). All 46 carousel fixtures pass in each; premise 4's
  fixture reads 342–343 MAUI-owned mappings skipped, 0 run; `RestDetection`'s leading unsampled frames 0.
  - Earlier heads of this round: `9823250e4` 413/37/0, 411/37/2 (`Animate_RenderMidTween [direct]`, the pinch),
    412/37/1 (`ItemsChange_FirstFrame [direct]` "shrink below": the stalled jump's chase stopped once, with no trace of
    why; the chase now logs why it ends, and `FirstFrame` passed 4 of 4 targeted runs and every gate since);
    `6fc3c6cdd` 412/37/1 ×3: `MauiQuiet [controls]` (the in-dispatch final, fixed above), `Shell_FlyoutBehaviors_DeclaredOpen
    [direct]` (4g-2's known flake), `Flow_Walk [controls]` (now **2 in 38** saved full Windows runs; not a carousel path).
- **Device mutants** (`devmut3.py`, filtered to their fixtures): v1a, v2, v2b, s1, ab33 killed; v1b survives on device
  (headless-killed), as recorded above.
- **Apple CI** at `9823250e4` (the last shared-code change; only Windows-only code and tests after), `48950113095`:
  build ✅; Mac Catalyst **357 / 93 / 0**, interop 5 / 5; iOS **347 / 103 / 0**, on the rerun of the known CI rows
  (`CollectionView_RefsInItemComponents_FollowTheirCells [controls]`, `Animation_CellsReuse [controls]`).
- **Perf: the paired gate passes at the final code** (`48961435355`, `258ca791b`): the candidate within T on 24 / 24
  metrics, B vs B passes, the positive control fails adequately on every reachable metric. Before it, the rerun at
  `a44fedd73` (`48940021373`) passed the candidate on 24 / 24 but its B-vs-B check failed again (`UpdateAll/direct/render`).
  - **Look leg:** controls/UpdateAll render missed (+15.8% / +18.8%), the known row, which **the base misses too** in the
    look-only attribution run on the baseline arm (`48988127256`: +17.0% / +15.8%, repeated miss). direct/UpdateAll
    render missed the absolute 1.5 ms bound (+1.66 / +1.84 ms, +18.1% / +20.4%); in the look-only candidate run
    (`48988138017`) it was +1.55 / +1.48 ms (a single miss: passes rule 1) and the baseline +1.13 / +1.28 ms. Its relative
    overhead is the same band as the earlier passing candidate runs (`48940021373`: +18.7% / +18.3% at +1.37 / +1.39 ms;
    `48911281499`: +16.2% / +16.5%), so the absolute ms moved with the runner, not the code: the look benchmark mounts no
    carousel, and nothing on its path changed in this round.
  - **Animation leg:** cell/controls/unanimated-rebind repeated miss (the rebind over its render +4.7% and +4.2% against a 3% tolerance), a
    row the baseline arm also misses in the interleaved anim run (`48940633122`: +5.0% / +4.7%). The animation
  leg's direct cell rebind miss (p95 57 µs) didn't recur in either later run; the interleaved both-arms anim run
  (`48940633122`) passed it on both arms (candidate p95 10.5 and 9.2 µs, baseline 24.3 and 15.2) and failed premise 8 on
  both arms on other rows (the unanimated rebind's +5% on the baseline), so those misses are the runner's, not 4g-3's.
- **Local devices and the ship gate under `BENCH_EXCLUSIVE`** (the shared controller changed, AB33), at `6fc3c6cdd`
  (shared code as final; bin/obj deleted first):
  - iPhone **369 / 81 / 0**, iPad **381 / 69 / 0**, Android `emulator-5560` **373 / 77 / 0**;
  - shipping gate: **9 / 9 legs `failures=0`**, 0 IL warnings;
  - the review round's two Android failures, filtered ×3 at the head: `Interaction_DragDrop_Lease` 3 / 3 pass;
    `Entry_Selection_Characterization_Focused [direct]` 2 / 3 (the same "selection reported as 16,0 then 0,0"). **At the
    base `fa02bb0f` it fails 2 of 6** (`base-entry2`, `base-entry6`): a pre-existing Android flake, not 4g-3's.

**Instrument corrections in this round (not weakened oracles):**
- `MauiQuiet`'s drag oracle ("no frame jumps the content under the finger") sampled past the lift, where the snap
  point's animation moves the content 64 DIPs in a frame (`48945193548`; also r04c's "kill"). It now samples only while
  the finger is down.

## Verification round 2 (W1–W7)

Both families requested changes at `8cffddefa`. Each fix has a mutant and a positive control.

| Finding | Fix | Test (positive control) | Mutant → result |
|---|---|---|---|
| W1 a peek change on a looping carousel rebuilds without centring | `CanUpdate` also remounts on a peek change when `Loop` is on (AB31) | `LayoutChange` "peek 30": a new carousel at index 327,680 of 655,360, every visible frame the declared item, nothing reported, a swipe back from item 0 wraps to 4 (a visible frame of the new carousel captured) | w1 **killed** (`49003145285`: no remount) |
| W2 an index request deferred as an item | the deferral keeps its kind: an item only for an item request or the `CurrentItem` mapping (AB24) | `ItemsChange_FirstFrame`: an index request in the window, then an insert before it, lands on the index (asked in the window); an item request whose content then changes under its key lands on the item (re-boxed: the old box is gone) | w2 **killed** (`49003157018`: p3 for p2); w2b, resolved by reference (V4's discriminating test), **killed** (`49003168843`: p1 for p3) |
| W3 a binding-owned handler lost at a context change | the binding tracks the handler it gave and gives a new one for a new context; app- or registration-given handlers stay (AB32) | `WithoutUseReactor`: the same carousel moved to a second MAUI context without `UseReactor()` (each window has its own context; a real second window resolves the app's registrations, so it can't be without `UseReactor()` in-process): Reactor's handler for the second context, placed, a declared change projected (the same view, its handler's context is the second: positive control) | w3 **killed** (`49003180573`: MAUI's handler) |
| W4 a late `Unloaded` holds commands forever | ignored while the list is loaded (AB26) | `Reload`: the list's `Unloaded` raised while loaded (a test seam: the reversed order of a re-parent wasn't driven on demand), then a ref `ScrollTo(1)` lands, reported once (the list loaded: positive control) | w4 **killed** (`49003192865`: held) |
| W5 a spurious report with a transaction waiting | the controller tells the declared item by key while a transaction waits (shared; `declaredItem`) | headless `W5_ARefCommandWithATransactionWaiting_IsReportedOnlyOffTheDeclaredItem` (2: nothing; 3: reported, the positive control) | headless 2 of 2 killed (any move reported; the index compared across item lists, killed by an existing test) |
| W6 docs and the remount oracle | README: the remount's costs and "hidden, then the declared item"; `LayoutChange` proves a visible frame of the new carousel; V1b worded "not observed on device" | — | — |
| W7 Reactor's jump before layout not in flight | its jump held short of its target is in flight (AB20) | `AppScrollInFlight` (c): a declared jump to 4 held short, the app's `ScrollTo` of the item shown there lands, reported once (held short observed at the command: positive control) | w7 **killed** (`49003205410`: reported 3, not the command) |

**Found by this round's gates and fixed:**
- **The placement's time bound after a stall** (`49004864365`): a 670 ms UI-thread stall at a remount's start, and the
  bound fired 3 frames after it while the panel still bound its cells: one frame showed p2 for p4. The bound now waits
  for 10 frames since the last stall (`WatchdogClock`; the 30-frame cap still bounds it). Headless
  `WatchdogClock_AfterAStall_…` (with its steady-frames positive control) kills both mutants (the old 3-frames rule, and a
  stall that doesn't reset the count).
- **An app's re-ask that hadn't started by the next frame** (`49017616294`, `49017636069`, `OwnCallCommands [direct]`:
  `CurrentItem` = p4 inside Reactor's 2 ended at 776, reported 3). V3's clamp prediction (the list at the panel's edge,
  the ask past it) was wrong there: the ask did animate, and the next-frame recheck, refused as the imminent view's, took
  it for "changes nothing". The prediction is gone. Each ask (and a request in flight) is **probed** each frame while
  nothing moves and no final came: laid out again, re-planned from the item shown and issued again; a refusal off the
  current view is the imminent view's (WinUI's current-or-imminent rule: the change is on its way); after
  `MaxProbes` (10) motionless frames the scroll is over where it stands. Headless: `V3_AnAskWhoseAnimationHasntStartedAtItsProbe_StaysOnItsWay`,
  `V3_AnAskThatRaisesNothing_IsProbedEachFrame_ThenOver`, `V1_AScrollToWhereTheListIs_WhileTheAppsOwnScrollIsOnItsWay_IsIssued`;
  the driver's mutants 10 of 10 killed (`mutants-headless-w2.txt` and its rerun of the two that survived before their
  tests: the app's own change not in flight, the in-dispatch final, whose test the rewrite had dropped and is restored).
- **`LayoutChange`'s first swipe** now comes after the remounted carousel settled. A swipe "at once" probed WCP-R1's
  rebuild window, which the remount removed; within ~200 ms of a new native's reveal, DirectManipulation started late and
  the swipe lost its first 100+ DIPs, then aligned back (`49004873610`, `49011858618`: 2 of 6 runs). This is an
  instrument change, recorded here with the swipe's marks in its note. The remounted carousel is also checked to settle
  on the declared item with nothing reported before any swipe (its offset re-anchors about 150 ms after the reveal,
  under the same item). A loop swipe whose content moved under half a page (DirectManipulation engaging late at the
  9.8e7 DIP offsets: 88–112 DIPs for 240, `49011858618`, `49017626253`) is made again, twice at most, and noted.

- **`ItemsChange_FirstFrame [controls]` "shrink below"** failed once more (`49038760140`; before, `48950103722`): the
  stalled jump's chase asked once and then nothing until the hide's bound showed p1. No trace says why; the chase now runs
  in a guard that logs a failure, and logs why it ends or waits each frame. Not seen in the 3 carousel runs and the gate
  runs since (below).
- **A stale in-dispatch flag:** if MAUI's handler throws out of a `ViewChanged` dispatch (its `HandleScroll` after a
  disconnect), the closer never ran and the next app request would take its first final as "being dispatched". The
  port now clears the flag when its own `ViewChanged` runs, and a skipped final is logged. (Round 3, Y3: that reset was in
  a later subscriber, which an aborted dispatch never reaches, and is replaced by the opener's posted clear; the
  diagnosis of `49038777570` this line once suggested is withdrawn: nothing showed it.)
- **Known non-carousel flakes this round:** `Interaction_Pinch_Values [direct]`, `Animate_RenderMidTween [direct]`,
  `Shell_FlyoutBehaviors_DeclaredOpen [direct]`, `Echo_CoercedWrites [controls]`, `SwipeView_OpenCloseThroughARef
  [controls]`, `Flow_Walk`, and the shared `CarouselView_Fling [direct]` and `CarouselView_LongHold [direct]` (a 0.1 DIP
  difference) rows, all seen before this round.

**Headless:** `Reactor.Maui.Tests` (Release) **2,585 / 2,585** (one run had the known `TheReadmeSnippets_AskAndAct`
load flake, which passed alone and in the rerun); headless mutants this round: W5 and the watchdog 4 of 4, the driver
10 of 10 (`mutants-headless-w.txt`, `mutants-headless-w2.txt`).

**Apple CI** at `f387dc50b` (the last shared-code change), `49003225006`: build ✅, Mac Catalyst **357 / 93 / 0**,
interop 5 / 5, iOS **347 / 103 / 0**, first run.

### Verification round 2's evidence

At the final code `4212608a6`:
- **Windows gate ×3:** `49050612240` **413 / 37 / 0**; `49050629019` devices **413 / 37 / 0**, its build-and-headless job
  failed the known `DialogTests.TheReadmeSnippets_AskAndAct` load flake (4g-2's; it passes alone); `49050620845`
  411 / 37 / 2 (`Interaction_Pinch_Values [direct]`, and `Animation_ThemeMidTween [direct]` once, not a carousel path).
  All 46 carousel fixtures pass in each; premise 4 reads 366–368 skipped, 0 run.
- **Device mutants** (at `f387dc50b`, filtered): w1, w2, w2b, w3, w4, w7 killed. **Headless mutants:** 11 of 11 driver
  mutants at the final code (`mutants-headless-w3.txt`, V5's two new ones included), W5 and the watchdog 4 of 4.
- **Headless:** `Reactor.Maui.Tests` (Release) **2,585 / 2,585**; Mac Release build of `Reactor.Maui.slnx` at
  `4212608a6`: **0 warnings, 0 errors**.
- **Apple CI** at `f8e07d308` (the shared code as final; after it only Windows-only code and a log line), `49028502215`:
  iOS **347 / 103 / 0**; Mac Catalyst **357 / 93 / 0**, interop 5 / 5, on the rerun of its job that ran out of the
  4,200 s budget (258 ok, 0 not ok when stopped). At `f387dc50b` (`49003225006`): Mac **357 / 93 / 0**, iOS **347 / 103 / 0**.
- **V5 is redone** after the gate showed round 1's rule losing a command: the user's navigation key or wheel ends the
  app's scroll when it happens; where a stop lands is no tell (the panel re-estimates its extent under the scroll:
  `49045508679`, a `CurrentItem` command stopped at 935 for 1200, off the edge, ended and lost). UI Automation's scroll has
  no event: a same-direction UIA scroll during an app's scroll is asked again (a residual).
- **Local devices under `BENCH_EXCLUSIVE`** at `f8e07d308` (the shared code as final; bin/obj deleted first; pid lock):
  iPhone **369 / 81 / 0**, iPad **381 / 69 / 0**, Android `emulator-5560` **373 / 77 / 0**. Filtered Android reruns ×3:
  `Interaction_DragDrop_Lease` 3 of 3; `Entry_Selection_Characterization_Focused [direct]` 2 of 3 (it fails 2 of 6 at the
  base `fa02bb0f`: pre-existing). **Shipping gate:** 9 / 9 legs exit 0, every `SHIP-DONE` `failures=0`, 0 IL warnings.
- **Perf:** not rerun; no benchmark path changed (the carousel's controller, port and handler only).

## Verification round 3 (Y1–Y7)

Claude approved at `52fa4434c`; gpt requested changes, and the orchestrator found all five blockers credible. Each fix
has a mutant and a positive control.

| Finding | Fix | Test (positive control) | Mutant → result |
|---|---|---|---|
| Y1 the watchdog's timer before the first frame after a stall expired on the frames before it | the time bound's check reads the clock: a gap since the last frame is a stall whose frames haven't come; 10 of the timer's checks with no frame between them (rendering stopped while the UI thread is free) expire (`WatchdogClock.MayExpireOnTime(now)`, AB17) | headless `Y1_TheTimersCheckBeforeTheFirstFrameAfterAStall_…` (no stall: may expire), `Y1_RenderingStoppedWhileTheUIThreadIsFree_…` (a frame between checks restarts the count) | Y1a (the clock ignored), Y1b (rendering stopped never expires): **killed** |
| Y2 a probe's re-entrant layout pass could be undone; 10 probes ended ownership | after each re-entrant call (the layout pass, the plan, a `ChangeView`) the driver checks the scroll is still its own (not cleared, replaced or retired); the port's retirement retires the driver; a probe issues again only when the re-plan moved past the tolerance or the extent changed; after 10 probes the scroll is only watched, still the app's until its final, a cancellation or `SettleBound` (reported over then) (AB20) | headless `Y2_*`: cleared, replaced and retired inside a probe's layout pass, cleared inside an ask's layout pass and inside its own `ChangeView`; a valid animation starting after 10 probes ends at its final, reported over once; the plan or extent moved (issued: positive control) or not (not issued); `V3_AnAskThatRaisesNothing_IsProbedEachFrame_ThenWatchedUntilItsBound` (renamed from `…ThenOver`: the semantics the decision changed) | Y2a–Y2i, 9 of 9 **killed** |
| Y3 the in-dispatch flag's recovery sat in a later subscriber | `FinalDispatchFlag`: the opener posts a clear at high priority (after the dispatch, ahead of normal work) that resets the flag unless a newer dispatch opened; round 2's reset in the port's handler removed; the gate diagnosis withdrawn | headless `Y3_*` (an aborted dispatch cleared by its post; an older post leaves a newer dispatch set, its own clears it); device `AppScrollInFlight` (d): a final whose closer is skipped (a seam, as a throw leaves it), then `ScrollTo(3)` before any other event: not taken as made inside it, lands, reported once (the flag set at the skip: positive control) | Y3a (no post), Y3b (no generation): **killed** headless; y3 device (no post) **killed** (`49065884733`: skips its first final) |
| Y4 `LoopSwipe` retried on the product's verdict | the retry needs a witness of the input's delivery: the scroll viewer carried the content under half a page; a swipe carried half a page or more that aligned back fails (AB34); the run's swipes and retries are reported by `OwnershipPremise`. **W76** compares plain MAUI at its own and at Reactor's looping offsets | `LayoutChange` (6 loop swipes, 0 made again, `49063771503`) | y4 device (a looping carousel's first swipe taken back after its manipulation) **killed** (`49065894359`: carried 200 of 150, "not made again", reports `[]`); the old rule's condition (the item shown unchanged) held there, so it would have made the swipe again |
| Y5 "shrink below" unexplained | `CarouselView_ShrinkBelow_Stress_Windows` (on demand): the case 50 times per registry with the trace on | `49063777745`: **100 of 100 pass, 0 occurrences** | — (a residual: the decision's waiver below) |
| Y6 README: `.Set(...)` settings said lost at a remount | they're applied to the new view (the declaration is); one-off ref changes and handlers attached outside the declaration are lost (README, AB31) | — | — |
| Y7 no device mutant for the key/wheel subscriptions | device cases: the app's `ScrollTo(4)`, then the user's Left key (`Keyboard`) or wheel (`Wheel`) during it; the port counts the scrolls the user's input ended | the app's scroll was on its way at the input (positive control); ended by it once | y7k (the key subscription removed), y7w (the wheel's): **killed** (`49065904890`, `49065914829`: ended 0) |

**W76 (Y4's comparison):** plain MAUI, as created (offsets from 1,624 up, no snap): the content carried under half a page
in 3 and 2 of 20 swipes (62–86 DIPs for a 240-DIP drag; `49063784636`, `49065871000`), and moved without
`DirectManipulationStarted` in 4–5 of 20. At Reactor's looping offsets: plain MAUI 0 of 20, Reactor 0 of 40. A short carry
is the input's delivery (plain MAUI shows it), not Reactor's or the looping offsets'; the witness is the carried distance
alone, since plain MAUI's content also moved without the manipulation event.

**Y5's waiver (the orchestrator's decision: 0 in at least 50):** "shrink below the position" is a tracked residual, not
resolved. If it recurs, what a user sees: the hide's bound releases the list at 500 ms showing the neighbouring item, and
the controller projects the declared item at its next rest (a transient neighbouring item). The chase's guard and
per-frame logs stay, to catch it in the gates.

**The UI Automation residual:** a UIA scroll in the same direction during an app's scroll is asked again (no event tells
it apart). Public caveat in the README's carousel section and the CHANGELOG; tracked as spec 908 §9.3 Q-7.

**Found by this round's gates (at `bf7b43d6c`) and fixed:**
- **A stop past the re-planned target** (`49065932445`, `OwnCallCommands [controls]` (d): `CurrentItem` = p4 inside
  Reactor's 2, reported 3): the app's scroll stopped at the panel's end (935), was asked again, the probe's re-plan moved
  to 969.7, and the panel re-anchored its content under the animation: it stopped at 1181.7 with item 3 shown, past the
  target, which round 1's rule took for someone else's input ("past the target: not a stop short") and ended. Since V5's
  redo the user's key and wheel end the scroll by their events, so a stop in the scroll's own direction, short or past,
  is asked again while asks remain; a stop against its direction stays someone else's (AB20). **Test changed:**
  `H1_AChangeOffItsPath_IsSomeoneElses_AndEndsIt_WithoutAnAsk` expected `Done` past the target; it now expects `AskAgain`
  there (the opposite-direction case keeps `Done`), with the new `Y_AStopPastItsReplannedTargetOnTheWrongItem_IsAskedAgain`
  (its positive control: a stop against the direction ends it). Mutants Yf (round 2's rule) and Yg (any stop asked again):
  **killed**.
- **A re-placement the watchdog expired on another item** (`49065940297`, `Reload [controls]`: declared 3, the reloaded
  list's three jumps didn't converge, the 30-frame cap revealed item 2, and it was reported). The controller, at rest on 3
  before the reload, took 2 for a move. **Shared controller change (AB35):** `CarouselPositionController.PlacedAgain()`
  (`rest = Unknown`, no input: the next rest is the placement's, projected, not reported, as a new port's first rest is),
  called only by the Windows port's re-placement. Headless `AB35_*` (without it, reported: positive control), mutant
  **killed**; device: `Reload`'s new forced case (each re-placement jump a page off, so it expires) lands the declared item
  with nothing reported, and device mutant ab35 (the call removed). Not reproduced in 6 filtered `Reload` runs
  (`49070357838`, `49070365796`, `49070373359`); the forced case makes the expiry deterministic.
- **`Load [direct]`'s hidden Tab check** read the focus before the injected key arrived (`49070373359`: still on the
  button before); it now waits for the focus to leave that button, then judges where it went (an instrument fix: the
  carousel's isolation is unchanged).
- **A reload's placement didn't converge** (`49072566927`, `Reload [direct]`, and the stress below): after a reload the
  panel's estimated end stops every placement jump short (50 of 50), so its three corrective jumps were spent on the
  estimate (48 of 50 reloads used 2, 2 used 3, 1 failed: `CarouselView_Reload_Stress_Windows` `49074192266`), and the
  expiry revealed the neighbour until AB35's projection landed. **AB36:** a jump the estimated end stopped short is
  refunded (at most 6; the watchdog still bounds it) and the panel measured again: 50 of 50 pass, 6 needing 5 jumps
  (`49074474925`). Headless `AB36_*`; mutants (no refund, unbounded refunds) **killed**. A device mutant isn't
  deterministic here (the failure is about 1 in 50); the stress before and after is the device evidence.
- **The loop swipe's witness at half a page** (`49072598957`, `LayoutChange [direct]`): a swipe carried 160 DIPs for the
  150 of half a page, Reactor's nearest item was still 4 at 152 off, and it aligned back. At the looping offsets, offsets
  are 8 DIPs apart (AB2): within that resolution either item is the nearest. The witness now needs half a page plus twice
  the offset's resolution (167 DIPs there) before it calls the swipe delivered; the y4 mutant's bounce (carried 200) still
  fails it. **An instrument change**, stated here for review: the alternative is to treat a carry within the resolution
  of half a page as the product's to decide either way.
- **Non-carousel failures this round:** `Interaction_Pinch_Values [direct]`, `Transition_EnterExit [controls]` and
  `Animation_ThemeMidTween [direct]` (known), `Animate_Channels [controls]` once (`49077477286`: two presentation changes,
  a runner-timing miss),
  `Inclusion_Readback [direct]` once (`49065932445`: its positive control read no rebound cells, a UIA-timing class the
  ledger has for its sibling `Inclusion_Readback_Interaction`).

### Verification round 3's evidence

At the final code `affcc1cd6` (product code final at `24414d1a5`; `affcc1cd6` changes the loop swipe's witness and docs):
- **Windows gate ×3:** `49077461645` **413 / 37 / 0**; `49077469380` 411 / 37 / 2 (`Transition_EnterExit [controls]`,
  `Interaction_Pinch_Values [direct]`); `49077477286` 412 / 37 / 1 (`Animate_Channels [controls]`). **All 46 carousel
  fixtures pass in each**; loop swipes 6, made again 0, in each. The Windows Release build and headless job is green in
  all three.
- **Filtered:** the new cases (`49063771503` and its fixed rerun `49065864732`), `LayoutChange` ×2 (`49067086687`,
  `49067094529`), Y5's stress 100 / 100 (`49063777745`), W76 (`49063784636`, `49065871000`), the reload stress before and
  after AB36 (`49074192266`: 49 / 50; `49074474925`: 50 / 50).
- **Mutants:** headless 18 of 18 killed (Y1a, Y1b, Y2a–Y2i, Y3a, Y3b, Yf, Yg, AB35, AB36 ×2;
  `mutants-headless-y-all.txt`; AB36's unbounded-refund mutant first hung its test, read as "survived", so the test's loop
  is bounded and it fails by assertion); device y3, y4, y7k, y7w (`49065884733`, `49065894359`, `49065904890`, `49065914829`) and
  ab35 (`49072580560`: reports `[0]`, shown p0) killed.
- **Headless:** `Reactor.Maui.Tests` (Release) **2,600 / 2,600**, `Reactor.Maui.Engine.Tests` **92 / 92**; Mac Release
  build of `Reactor.Maui.slnx` at `affcc1cd6`: **0 warnings, 0 errors** (restored with `-p:NuGetAudit=false`: api.nuget.org
  was unreachable from the Mac, so the audit's NU1900 was an error; no code warning).
- **Shared controller (AB35) under `BENCH_EXCLUSIVE`** at `6357f6339` (the controller as final; bin/obj deleted first; pid
  lock, taken at 06:38:30 after impl-4f3 released at 06:37:45): iPhone **369 / 81 / 0**, iPad **381 / 69 / 0**,
  Android `emulator-5560` 372 / 77 / 1 (`Entry_Selection_Characterization_Focused [direct]`, which fails 2 of 6 at the base
  `fa02bb0f`: pre-existing). **Shipping gate:** 9 / 9 legs exit 0, every `SHIP-DONE` `failures=0`, 0 IL warnings. (The
  chain's shipping gate waited at its iOS leg on a guard, `pgrep -f "DeviceTests/run.sh ios"`, that matched impl-4f3's
  queued command line, itself waiting for this lock; the remaining legs ran from `ship-rest.sh` under the same lock, and
  the guard is anchored to the runner's own command line now.)
- **Apple CI** at `affcc1cd6`, `49077485234`: build ✅; iOS **347 / 103 / 0**; Mac Catalyst **357 / 93 / 0**, interop 5 / 5, on
  the rerun of its job that ran out of the 4,200 s budget (429 ok, 0 not ok when stopped).
- **Perf:** not rerun; no benchmark path changed (the carousel's port and the controller's re-placement call only).

## Verification round 4 (Z1, Z2)

Claude approved at `08adb37a8`; gpt requested two small changes.

| Finding | Fix | Test (positive control) | Mutant → result |
|---|---|---|---|
| Z1 a held app command run after `PlacedAgain`, as a jump, was projected over | the port states the command's provenance when it runs a held one: `CarouselPositionController.HeldCommandRuns()` (shared, AB37): input where it is issued, the rest unknown | headless `Z1_AHeldCommandRunAfterAPlacementAgain_IsReported_EvenAsAJump` (not stated: projected over, nothing reported); device `Reload`: the held command also as a jump, reported once, lands (placed again first: positive control); the AB35 no-command expiry test kept | headless: the call does nothing, states no input: **killed**; device z1 (the port's call removed) **killed** (`49090744032`: reports `[]`, shown p3) |
| Z2 the loop swipe's witness used half the viewport, not the pitch | the pitch (the viewport less both peeks) and the offset's resolution; a peek-boundary swipe (150 DIPs on peeks of 30: past half the 240 pitch) moves on | `LayoutChange` "peek 30, a short swipe forward" (`49091791985`: carried 224 and 184, delivered, moved on) | z2 (a peek swipe taken back once as it carries into [half the pitch, half the viewport] plus the resolution) **killed** (`49094567009`: carried 144 of 137, not made again, reports `4`); z2old, the same take-back against the old witness, **survived** (`49094576928`: 144 of 167, made again: the masking Z2 names) |

**W77** (on demand, `49093168818`): on a looping carousel with peeks of 30, the lift travel is quantized to the offset's
8-DIP resolution and varies run to run for the same drag (110: 136 or 144; 120: 168 or 136; 140 and 150: 184), so a
take-back at the manipulation's end couldn't land deterministically in the witness's window; the z2 mutant takes the swipe
back during the manipulation (`CancelDirectManipulations`) the first time it carries into the window.

**Y3's ordering comment** is in `CarouselPort.Windows.cs`: the high-priority clear isn't ordered against input events; a
request from an input handler before it takes its first final as the dispatched one, and the probe carries the scroll on.

### Verification round 4's evidence

Product code final at `8621a9e45` (Z1); the heads after it change only fixtures (Z2's swipe, W77) and docs.
- **Windows gate ×3** at `1d06d5b5b`: `49094589065` **413 / 37 / 0**; `49094597034` 412 / 37 / 1
  (`Interaction_Pinch_Values [direct]`, known); `49094605108` **413 / 37 / 0**. **All 46 carousel fixtures pass in each**;
  loop swipes 8–9, made again 0, 1 (a carry of 136 of 167, no peeks), 0.
- **Apple CI** at `8621a9e45` (the shared controller as final), `49090790351`: iOS **347 / 103 / 0**, Mac Catalyst
  **357 / 93 / 0**, interop 5 / 5, first run.
- **Local devices under `BENCH_EXCLUSIVE`** at `8621a9e45` (bin/obj deleted first; pid lock taken at 10:09:13 after
  impl-4f3 released at 10:08:55; `HeldCommandRuns` adds controller surface, so all of them): iPhone **369 / 81 / 0**, iPad
  **381 / 69 / 0**, Android 372 / 77 / 1 (`Entry_Selection_Characterization_Focused [direct]`, pre-existing: 2 of 6 at the
  base `fa02bb0f`). **Shipping gate:** 9 / 9 legs exit 0, every `SHIP-DONE` `failures=0`, 0 IL warnings (the anchored
  guard ran clean).
- **Headless:** `Reactor.Maui.Tests` (Release) **2,602 / 2,602**, `Reactor.Maui.Engine.Tests` **92 / 92**; Mac Release build
  of `Reactor.Maui.slnx`: **0 warnings, 0 errors**.
- **Mutants:** headless Z1 ×2 killed (the round's total 20 of 20, `mutants-headless-y-all.txt`); device z1, z2 killed, z2old
  (the old witness) survives as Z2 predicted.
- **Perf:** not rerun; no benchmark path changed.

## Open for the orchestrator

- **Round 3, test changes to review:** `H1_AChangeOffItsPath_…` now expects a stop past the target on the scroll's own
  path to be asked again (it expected the scroll over); `V3_AnAskThatRaisesNothing_…` is renamed `…ThenWatchedUntilItsBound`
  (Y2's decision changes what it asserts); `LayoutChange`'s loop-swipe witness needs half a page plus twice the offset's
  resolution (an instrument change: gate `49072598957`'s 160-DIP carry at half a page).
- **Round 3, shared controller:** AB35's `PlacedAgain` (called only by the Windows port); the local iPhone, iPad, Android
  suites and the shipping gate ran at `6357f6339`.
- **Y5 is a waived residual**, not resolved (0 of 100); the UIA same-direction scroll is a documented caveat (§9.3 Q-7).

- **WCP-R1 is closed** by S1's remount (AB31): the documented limitation is withdrawn from the README, the CHANGELOG and
  spec 908. Its history (two recentring attempts, the declined reflection into MAUI's `CenterMode`) is in WCP-R1's row.
  §9.4 keeps the upstream issue (MAUI ignores a runtime `Loop` or spacing; plain-MAUI repro `48897838224`).
- **AB31 deviates from spec 904 rule 3:** a `Loop` or spacing change remounts at the render, so a gesture in progress on
  the carousel ends (published at rest otherwise). Your call whether that needs a rule-3 note beyond AB31.
- **r10 and the re-ask guard are killed headless** now (V3). On device they stay timing-dependent.
- **v1b survives on device:** WinUI's refusal of the twin request was not observed on device (the second plan differed as
  the content moved); the refusal branch is killed headless.
- **`Flow_Walk [controls]`** failed twice in 38 saved full Windows runs (not a carousel path); in the ledger.
- **Upstream:** MAUI's main branch checks a direct `[ElementHandler]` before a base type's registration; AB32 makes
  `UseReactor()` unnecessary for the carousel already, and the loud error remains its fallback.
