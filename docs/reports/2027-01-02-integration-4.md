# MAUI integration-4 (2027-01-02)

`maui/integration-4` is `maui/integration-3` (`3f75fa29c`, PR #41) with five gated lines merged in, each `--no-ff`, in
this order:

| # | Line | PR | Head | Its base | Merge commit | Conflicts |
|---|---|---|---|---|---|---|
| 1 | `maui/sync-upstream-02` (upstream sync 2) | #44 | `251fe1eac` | integration-3 | `d59222e43` | none (a descendant of integration-3: same tree) |
| 2 | `maui/tabs-automationid` (the page-like roots' `AutomationId`) | #40 | `8d2a1e7e14` | integration-1 | `1560ff461` | 1 |
| 3 | `maui/flake-fixes-3` (flake round 3: the touch injector, the removed-view hold) | #43 | `558296916` | integration-2 | `7bd2f74ee` | none |
| 4 | `maui/fix-android-theme` (Android night mode, spec 905 §2.9 rule 8) | #42 | `7e67204a7` | integration-3 | `73ff6807b` | none |
| 5 | `maui/windows-carousel-leak` (the Windows carousel leak, the pan's first-update clock) | #45 | `a09382810` | integration-3 | `979606865` | 1 |

Every line touches MAUI paths only (`src/Reactor.Maui`, `tests/Reactor.Maui.*`, docs, `CHANGELOG.md`, the MAUI
workflows), apart from sync 2. So the WinUI and shared-core sources at this head are sync 2's (`251fe1eac`), byte for
byte, and `Reactor.slnx`'s evidence is `ci.yml` on this PR.

After the merges, two docs commits: the flake ledger's round 3 marks the Windows carousel leak and
`Interaction_Pan_Values`' first-update clock fixed by #45 (`fa41f561f`, "Fixed by PR #45"), and spec 908 W48b says so
(`bb67d1368`). Then one test-only fix the Windows gate called for (`bb79e38ce`, "A semantic interaction found by
the Windows gate" below). The head is `bb79e38ce`, plus this report.

## Conflicts

| Merge | File | integration-4's side | The line's side | Resolution |
|---|---|---|---|---|
| #40 | `tests/Reactor.Maui.DeviceTests/Fixtures.cs` | `.. WindowsTouchFixtures(),` (#37, integration-2) | `.. RootAutomationIdFixtures(),` | both, the touch fixtures first. Each is a self-contained list (the roots' fixtures build their list inline: #40's `99029e04f`), so registration order changes nothing but the run order. |
| #45 | `CHANGELOG.md`, Unreleased → Fixed | #42's two Android entries (direct entries after a theme change; pages after a runtime night-mode switch) | #45's two Windows entries (the carousel leak; the pan velocity) | all four, #42's first, each entry as its branch wrote it. |

## Merged without a conflict, checked by hand

**Sync 2 (#44).** `maui/sync-upstream-02` descends from `3f75fa29c`, so the merge commit's tree is `251fe1eac`'s
(`git diff 251fe1eac d59222e43` is empty).

**#40 (page-like roots' `AutomationId`), based on integration-1.** The files both it and integration-1 → sync 2 changed:
- `CHANGELOG.md`: #40's entry lands after sync 2's device-tier paragraph in Unreleased, as on #40's branch.
- Spec 902 (the pages row), spec 904 (group A, §4.16–4.17): #40's rows next to sync 2's unchanged text.
- `Fixtures.cs`: the conflict above.
- `PageHandlers.cs`, `ShellHandlers.cs`, `NavigationHost.cs`, `Pages.cs`, `Shell.cs`: sync 2 didn't touch them. The
  mount-only id is written in the handlers' mount, which sync 2's effect order (D2) doesn't reach: effects run after the
  commit, and the id is a property of the native, set in the commit.
- `LookInventoryTests` gains the four root `AutomationId`s; headless 2732 at `7bd2f74ee` includes #40's tests (`PageAuditTests`,
  `ShellTests`, `MatrixCases.Pages`).

**#43 (flake round 3), based on integration-2.** The files both it and integration-2 → (sync 2 + #40) changed are
`CHANGELOG.md`, spec 901 §16 (the engine's release paragraph gains the iOS/Mac hold's sentence) and `Fixtures.cs`
(`MarshalTrapFixtures()`); all three auto-merged and read correctly. Its product change, `ReleasedPeers.Hold` in
`RemovedViews`' disconnect (`ViewHandler.cs`), against sync 2:
- *Where a removal is released.* `ReactorRoot.ReleaseRemoved` (and `ReleaseBridged`) still run at the pass's end, after
  the unmount hooks and before `RunEffects`, as on integration-3: sync 2 changed the effect batch, not the release
  (`git blame`: the release lines date from 11-25 to 12-11). So the hold's batch opens in the same turn as before, and
  the two main-queue dispatches that release it come after the pass's effects.
- *#33's TemplatedCell2 hold.* Both holds were already together on #43's branch (integration-2 contains #33): the cell
  hold keeps realized native cells while a list is mounted and releases their content by native handle at unmount;
  `ReleasedPeers` holds a removed view's natives, host, view, descendants and handlers for two dispatches. `NativeCell`
  gains `Superview` beside #33's helpers.
- *Effects.* No #43 fixture uses `UseEffect` or the error boundary (checked in the merged diff), so sync 2's
  parent-first order (D2) and its effect-failure delivery can't change them.
- `run.sh` (the crash report for an app that ends without a result), `run.ps1` (the injector's build and
  `REACTOR_TOUCH_INJECTOR`) and `maui-windows.yml` (the injector's path filter and its Release build) were changed by
  #43 only.

**#42 (Android night mode), based on integration-3.** No conflict. Checked by hand:
- `ReactorRoot.cs`: `Rethrown` becomes `internal` and `ReportCosmetic` is added (a cosmetic host failure is logged and
  raised through `UnhandledException`, never rethrown), next to sync 2's effect and boundary code, which it doesn't
  call. The theme sweep (`AndroidDefaults.Current`) gains `RepairPages(target.Generation)` before it re-themes the default
  hosts; sync 2 didn't touch the sweep. Render-only-the-setter (upstream #1929) doesn't reach it: the sweep is host work
  on a theme change, not a component render.
- `PageHandlers.cs`: `AndroidDefaults.TrackPage` at a `ContentPage`'s mount sits beside #40's `AutomationId` write;
  #40's other roots (`TabbedPage`, `NavigationPage`, `FlyoutPage`, `Shell`) aren't content pages and aren't tracked, as on
  #42's branch. `ReactorPage.cs` tracks the window's and the hosted page's content pages.
- `windows-skips.tsv` gains the `Theme_SystemNightMode_*` rows (not applicable on Windows): the gate-mode runs below
  check every skip against it, with #40's and #43's new fixtures in the same suite.
- Fixture registrations: `NightModeFixtures()` and `NightModePageFixtures()` join the list.

**#45 (Windows carousel leak, pan velocity), based on integration-3.** Besides the `CHANGELOG` conflict:
- `CarouselWindowsFixtures.cs`: #43's change to `CarouselView_Reload_Windows` (its expiry timeout prints the shown item
  and the port's trace) and #45's new `CarouselView_Unmounted_IsCollected_Windows` touch different methods. #45's
  fixture forces full collections inside the fixture; #43's stall witness reports them as any fixture's and its
  "GC discipline" (forced collections at teardown) was backed out, so nothing else forces collections between fixtures.
- `Interaction.cs` (the pan's timestamped first update) against #43's injector: the pan fixtures drive the mouse
  through `WinInput.Drag` (and `PanStallFixtures` through its own background `SendInput`), which #43 didn't move to the
  injector process; #43 moved only the touch drivers (`WinTouch.Drag`, `CarouselPlatform.Drag`). #45's gates ran with
  integration-3's in-process touch drivers; here its carousel fixtures run through the injector, which the Windows
  measurement below covers.
- `CarouselPort.Windows.cs`, `CarouselWindowsLogic.cs`: the port no longer leaves a delegate on the view. #43 didn't touch
  the port; its leak census (the stall witness) is what measured the leak, and the measurement below reads it again.
- Spec 908 and the README auto-merged (#45's W48b, W48c, AB38 rows; #43's §2.2 injector text).

**The flake ledger.** Round 3 came with #43 and #45's spec note leaves its two entries to this integration: the ledger
now marks the Windows carousel leak (AB38) and `Interaction_Pan_Values`' first-update clock (W48b) fixed by #45, with
#45's runs (the collection fixture and its mutants, the suite's census, the stall fixture and its mutants, #45's gate),
and records that the mouse driver's own pause (the other half of that entry) remains.

## A semantic interaction found by the Windows gate: #43's collection control under #45's leak fix

`Pinch_CollectionsMidGesture_Windows` (#43) is the touch injector's positive control: a ballast of small objects makes
one full collection of 400 ms or more inside a pinch, and the injector's frames must stay under the driver's 300 ms gap.
It calibrates the ballast first (more objects until one forced collection takes 450 ms), and skips as inconclusive when
the collection inside the gesture paused the app under 400 ms (#43's review, M11).

With #45 the suite's leaked carousels are collected: the heap at the end of the default suite is 21–29 MB, not 52 MB,
and 154–218k GC handles, not 490k. The calibration's collection still reached 450–525 ms, but the one inside the
gesture, which compacts a heap the calibration has just compacted, took 70–87% of it: **349–398 ms in 20 of 22
executions** at `bb67d1368`. Gate mode then failed **all 11 Windows runs** on the unlisted skip.

**Resolution (`bb79e38ce`, test only):** the ballast is calibrated to 600 ms. The control's 400 ms threshold, its
inconclusive skip and its assertions are unchanged; only the ballast grows. At `bb79e38ce` the collection inside the
gesture took **483–562 ms in 22 of 22 executions** (calibration 604–642 ms, 8–20 M objects), the frames stayed at most
32 ms apart, and the pinch began and ended once. Neither branch could have seen it alone: #43 ran on the leaking heap,
and #45's gates ran before the injector and its control existed.

## Evidence

All at `bb79e38ce` unless noted; `bb67d1368` differs from it only in the Windows-only body of
`Pinch_CollectionsMidGesture_Windows` (inside `#if WINDOWS`), so the Apple, Android and headless evidence at
`bb67d1368` stands for both.

**Headless** (clean bin/obj, Release, en-US, at `bb67d1368`): `Reactor.Maui.Tests` 2757/2757, `Reactor.Maui.Engine.Tests`
98/98, `Reactor.Maui.Wrappers.Tests` 149/149, 0 warnings. After #42's merge (`73ff6807b`), one full run had
`DialogTests.TheReadmeSnippets_AskAndAct` fail once under the Mac's load; it passed 3 of 3 alone and in every full run
since.

**WinUI:** `ci.yml` (dispatch 53314543072 at `bb67d1368`) green: Release `Reactor.slnx`, unit, selftests ×3, packaged
×3, AOT ×4 and the trim proof, E2E ×2, integration, vulnerable packages, docs. The WinUI and shared-core sources are
sync 2's, byte for byte.

**Apple CI** (`maui.yml` dispatch 53314546215 at `bb67d1368`): green. Headless 2757 / 98 / 149; iOS 370 passed, 135
skipped, 0 failed; Mac Catalyst 380 / 125 / 0; its interop leg 23 / 1 / 0.

**The Windows measurement: the default suite 10 times in gate mode.**

*At `bb67d1368` (before the calibration fix):* 0 of 10 green, every run failed on the unlisted skip above. The fixture
failures besides it, one per run in 5 of 10 (the push run 53314546972, not in gate mode's count, had none):

| Run | Fixture failures | The fixture's collection (stall witness) |
|---|---|---|
| 53314549125 | `Gate_CarouselView_RestDetection` ("sampled every frame of the projection": 1 missed) | gen2 `InducedNotForced` 365 ms |
| 53314556320 | `CarouselView_Fling [direct]` ("decelerated after the lift") | gen2 369 ms |
| 53314566432 | `CarouselView_OwnCallCommands_Windows [direct]` ("reported once": 3 for 4) | 3 collections, 687 ms in all |
| 53314573801 | `Interaction_PanVelocity_UIStall_Windows [controls]` (a steady update 0.199 for 0.3) | gen2 271 ms, on the `SendInput` thread |
| 53314581122 | `CarouselView_MauiQuiet_Windows [controls]` (2 projections for 1) | gen2 308 ms |
| 53314587801, 53314594438, 53314601071, 53314608032, 53314615064 | none | |

*At `bb79e38ce`:* **8 of 10 green** (with the push run 53321683148, 9 of 11). Default suite 441 passed, 64 skipped, 0
failed on each green run; the interop leg 14 / 5 / 0 on every run.

| Run | Result | Failure | The fixture's collection |
|---|---|---|---|
| 53321682547 | green | | |
| 53321689561 | green | | |
| 53321696882 | green | | |
| 53321704224 | green | | |
| 53321711092 | green | | |
| 53321717766 | red | `Transition_EnterExit [direct]` ("the enter ran long"; a known flake) | gen2 `InducedNotForced` 295 ms |
| 53321724171 | green | | |
| 53321731150 | green | | |
| 53321737690 | green | | |
| 53321744023 | red | `Gate_CarouselView_RestDetection` (as above) | gen2 361 ms |

Reading:
- **The target (≥9 of 10) is met by neither set.** At the final head it is 8 of 10 (9 of 11 with the push run);
  over both sets, 13 of 20 gate runs had no fixture failure.
- **Every failure, in both sets, is a gen2 collection of 270–690 ms inside the fixture's oracle window**, the class the
  ledger's round 3 left open ("app-level collections during an oracle window"). The collections are `InducedNotForced`:
  CsWinRT's `AddMemoryPressure` per `IObjectReference` under JIT. No touch-driver premise failure in 22 runs.
- **#45's leak fix holds with #43's injector:** at the end of the default suite, in all 22 runs, 13 of 485 fixture
  contexts were alive (none a carousel), 154–218k GC handles and a 21–29 MB heap. The collections got cheaper as the
  ledger expected: over the stall witnesses at `bb79e38ce` (printed for a fixture with a wait of 200 ms or more, so
  biased high), a fixture's longest gen2 had a median of 326 ms (90th percentile 468) in the late block (fixture 390
  and after), against 600–850 ms medians at 400–580k handles in round 3. But 300–400 ms is still enough to fail a
  frame-sampling oracle, and that is what every failure here is.
- `Gate_CarouselView_RestDetection` failed twice (1 in 10 per set), both times with a 360 ms collection 0.2 s into it.
  `Interaction_PanVelocity_UIStall_Windows` (#45's new fixture) failed once: its steady stretch is paced by a
  `SendInput` thread in the app, which the collection paused (the driver, not the product; #45's W48b note).

**Device suites** (this Mac, under the lock, at `bb67d1368`, bin/obj cleaned; devices: iPhone 18 Pro simulator
`6B8971B9` with WDA 8113, iPad `222A93E8` with WDA 8112, `emulator-5560` on AVD `Reactor_API_36_sync2`, the Android interop
leg on `Reactor_API_35_sync2`, Mac Catalyst on this Mac):

| Platform | Default suite (passed / skipped / failed) | Interop leg |
|---|---|---|
| Android | 390 / 113 / 2 | 21 / 2 / 0 |
| iPhone | 392 / 113 / 0 | 23 / 0 / 0 |
| iPad | 404 / 101 / 0 | 23 / 0 / 0 |
| Mac Catalyst | 378 / 126 / 1 | 23 / 1 / 0 |

The skip counts rose by about 30 against sync 2's run: #42's `Theme_SystemNightMode_*` fixtures are Android's, and
#43's Windows touch and marshal fixtures and #40's root fixtures add their own platform skips.

The three failures, attributed:
- `Desktop_TabOrder_Android` (the search bar's leg): the same failure as integration-3's and sync 2's full runs on this
  AVD (sync 2's report); environmental.
- `Desktop_TabOrder_Apple`: this Mac's screen is locked, so the keyboard fixture can't activate the app (as in sync 2's
  runs).
- `Interaction_DragDrop_Lease` (Android, new here): its "source exits" case, whose change must run mid-session, ran
  after the drop. It passed in integration-3's and sync 2's full runs on the same AVD. Alone, on `emulator-5560`, 3
  rounds interleaved: integration-4 3 of 3, sync 2's head `251fe1eac` 3 of 3, #42's head `7e67204a7` 3 of 3. None of
  the five lines changes the drag path on Android (#42's page tracking is the only Android product change, and it
  doesn't touch the drag session). A single occurrence in a full run, with the iPhone suite running alongside on
  this Mac; recorded, open if it recurs.

**Shipping gate** (`tests/Reactor.Maui.ShippingGate/run.sh`, packed packages `0.0.0-ship.20270102183943` from
`bb67d1368`): 14 legs (headless, C# and XAML consumers on iOS, iOS AOT, Android, Android trimmed, Mac Catalyst and Mac
Catalyst AOT), 0 failures, 0 IL warnings.

**`Reactor.Maui.slnx`, Release, warnings as errors** (clean bin/obj, at `bb79e38ce`): built, 0 warnings, 0 errors (6 min on an idle Mac).

**Perf against upstream main** (`3cc7e955f`, sync 2's base; the temporary `perf/attrib-int4` workflow branch, as sync 1
and sync 2 did: upstream main plus one workflow file, base and head interleaved on one runner, 12 paired runs). The
WinUI and shared-core sources here are those sync 2's round 3 measured (`71338b4be`). Round 1 (run 53302746535, at
`7bd2f74ee`) and round 2 (run 53314836870, at `bb67d1368`). Δ is integration-4 against upstream main, mean with 95% CI;
"noise" means the CI includes 0.

| Shard | Renders/s | Reconcile | Memory | Alloc B/render |
| --- | --- | --- | --- | --- |
| JIT stocks a | −0.3% noise | +1.7% noise | **−0.9% better** | −0.1% noise |
| JIT stocks b | +1.2% noise | **+6.7% [+2.2, +11.2]** | **−0.5% better** | +0.1% noise |
| JIT stocks c | +1.4% noise | +2.7% noise | +0.1% noise | +0.1% noise |
| JIT stocks d | −0.2% noise | +3.4% noise | −0.3% noise | −0.1% noise |
| JIT stocks e | −1.8% noise | **+3.6% [+1.2, +6.0]** | −0.3% noise | −0.1% noise |
| AOT stocks a | −0.6% noise | 0.0% noise | +0.2% noise | 0.0% noise |
| AOT stocks b | +0.3% noise | −0.9% noise | +0.3% noise | 0.0% noise |
| AOT stocks c | −0.2% noise | **−2.1% better** | +0.1% noise | 0.0% noise |
| JIT keyed list (a, b, c) | **−4.7% [−9.0, −0.3]** / +0.1% / −0.2% | **−4.4% better** / **−1.5% better** / −0.7% noise | **−1.6% better** / −0.5% / −0.4% | **+0.3% / +0.4% / +0.5%** |
| JIT flex (a, b, c) | +0.2% / −1.3% / +0.9% | noise | **+1.1% [0.0, +2.2]** / +0.3% / +0.3% | **+1.3% [0.0, +2.6]** / +0.7% / −0.5% |
| JIT data grid (a, b, c) | noise | noise | noise | noise |
| AOT keyed list, flex (a, b), data grid | noise | noise | noise | noise, except AOT data grid **+0.3% [+0.1, +0.6]** |
| JIT micro (37 reconciler benches) | every bench within noise | | | |

Reading:
- **Nothing here is integration-4's:** the WinUI and core sources are sync 2's. The four MAUI lines can't move these
  numbers.
- **The JIT stocks headline reconcile leans positive.** The five runs here are +1.7 to +6.7% (two resolved), all above
  zero, mean +3.6%; sync 2's six runs of the same code were −1.0 to +10.0% (one resolved), mean +2.9%. Over the 11,
  the point estimates average +3.2% and 9 of 11 are positive. Renders/s is within noise in all 11, and AOT stocks show
  no cost (−2.1 to +0.5%). This is a small JIT-only reconcile cost of the stack against upstream (sync 2), under
  the per-run noise floor, recorded for phase 9's perf work with sync 1's memory item.
- JIT keyed list allocates 0.3–0.5% more per render (3 of 3 resolved) while its reconcile is −0.7 to −4.4%; its
  renders/s flag in round 1 (−4.7%) came with a faster reconcile and didn't replicate (+0.1%, −0.2%). JIT flex's
  round-1 memory and allocation flags (CI lower bound 0.0) didn't replicate either.
- The working-set item sync 1 and sync 2 recorded (+0.3–0.5%) doesn't show in these 8 stocks runs (−0.9 to +0.3%).

## Open items

- **The Windows default suite's ≥9 of 10 target isn't met** (8 of 10 at the final head; 13 of 20 gate runs over both
  sets). Every remaining failure is a gen2 `InducedNotForced` collection of 270–690 ms inside an oracle window. The
  levers left are the ones round 3 named: CsWinRT's `AddMemoryPressure(1000)` per `IObjectReference` under JIT (not
  added under NativeAOT), and oracles that tolerate a collection-length pause (`Gate_CarouselView_RestDetection`'s
  every-frame sampling, twice here). For the flake hunter.
- `Pinch_CollectionsMidGesture_Windows`'s calibration (600 ms, above) changes #43's instrument: for #43's owner to
  confirm.
- `Interaction_PanVelocity_UIStall_Windows` (#45) failed once when a collection paused its in-app `SendInput` thread.
  Moving the mouse driver to the injector process (round 3's remaining step for `Interaction_Pan_Values`) covers it
  too.
- `Interaction_DragDrop_Lease` (Android, once in a full run), `Desktop_TabOrder_Android` and `Desktop_TabOrder_Apple`
  (environmental): above.
- Perf: the JIT stocks reconcile lean (+3.2% mean over 11 runs of sync 2's code), for phase 9 with sync 1's memory item.
- Temporary branches to delete after the review: `perf/attrib-int4`.
