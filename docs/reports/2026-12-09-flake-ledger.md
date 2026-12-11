# MAUI device tests: flake ledger (2026-12-09)

This ledger covers every device-test fixture that failed in one CI attempt and passed in another on the same code. It ranks them by how often that happened and records the root cause of each recurring one. Root causes found and fixed in this round are on `maui/flake-fixes` (PR "MAUI device tests: root-caused flake fixes"). The repeat runs behind them are on `maui/diag-flakes`, a diagnostics branch that isn't for merge.

## Summary

- **41 fixtures** (grouped by name, all three CI platforms) failed in one attempt and passed in another on the same code. Most of the Windows entries came from the two days `maui-windows.yml` was being brought up (4g-1). Those were fixed as they appeared, and none has failed since. The ranked table below shows each fixture's passes since its last failure.
- **Recurring flakes still active before this round:** three fixture flakes and the Mac Catalyst job stall, all on the Apple jobs whose reruns prompted this work. The three fixture flakes are root-caused and fixed on `maui/flake-fixes`. Each fix is mutation-checked on both Apple platforms and repeated at least 40 times on CI on its platform, and on the other Apple platform too except `Animation_CellsReuse`. The stall is root-caused to a MAUI defect that Reactor's lists ran into: a list cell whose managed peer was collected while Reactor's content still sat in it. It is mitigated in Reactor (section 4) and fails fast if it ever recurs.

  | Fixture | Platform | CI failures | Mechanism | Kind |
  |---|---|---|---|---|
  | `CollectionView_RefsInItemComponents_FollowTheirCells` | iOS | 14 of 78 runs | UIKit doesn't promise to recycle cells under large non-animated jumps | fixture premise (plain-MAUI behaviour) |
  | `Animation_CellsReuse` | Mac Catalyst | 2 (6 of 100 on repeat) | presentation layer read in the turn a prefetched cell was rebound | fixture instrument timing |
  | `Transition_EnterExit`, `Animate_RenderMidTween` | iOS | 2 runs (2 of 60 on repeat) | `Task.Delay` continuations run late on the CI simulator while the UI thread animates on time | fixture timing assumption |
  | Mac Catalyst job stall | Mac Catalyst | 8 jobs killed at the suite limit | MAUI's list cells can't be marshaled once their peer is collected; Reactor's content still in such a cell is laid out, and the exception spins in AppKit's commit observer | MAUI defect, mitigated in Reactor (section 4) |

- **No Reactor product bug** was behind the three fixture flakes. The stall's mitigation is the one product change: Apple lists hold their cells' native cells while mounted, and take their content out of the cells at the unmount. On each failing view, the product state was right: the model layer, the virtual view, the refs and the ghost's lifetime. In each case, the instrument or the premise was wrong.
- **Open:** `ScrollView_ScrollToAnElement_Superseded` (iOS, 2 of 59), `MenuBar_RetainedTokens_Windows [direct]`'s residual failure (1 of 67) and `Echo_CoercedWrites_ShowTheCoercedValue_AndReportNothing [controls]` (Windows, 1 in about 80 runs; it needs the full suite, and a failure now prints its trace). See "Not resolved".

## Sources and method

- **Runs.** The ledger covers every run of `maui.yml`, from 2026-11-23 to 2026-12-09 (166 runs, 176 attempts). It also covers every run of `maui-windows.yml`, from 2026-12-07 to 2026-12-09 (271 runs). That window is that workflow's whole history. All branches and all attempts are included. Jobs come from `actions/runs/<id>/attempts/<n>/jobs`.
- **Logs.** 684 device-test job logs were parsed (`Device tests (maccatalyst|ios)` and `Device tests (Windows, …)`); 10 had expired. Each fixture's TAP `ok`/`not ok` result comes from the job log, along with the `#` lines after a `not ok` (the failure message).
- **Excluded.** Deliberate mutant branches (`mut/*`, `maui/phase-04fg-diag`) and this round's `maui/diag-flakes` (repeat runs and mutants) are left out.
- **Flake evidence** for each failure, in this order:
  - **rerun**: a later attempt of the same run passed the fixture.
  - **same-sha**: another run at the same SHA passed it.
  - **same-signature**: the same normalized failure message (digits masked) as a rerun or same-sha flake of the fixture.
  - **same-mechanism**: matches a mechanism reproduced on `maui/diag-flakes`.
  - **between-passes**: the fixture passed on that branch both before and after the failure.

  Failures with none of these, such as a bug that was fixed and never came back, aren't flakes and aren't listed.
- **Count.** One count is one job attempt in which the fixture failed. Its `[controls]`/`[direct]` variants count once together. Fixtures are grouped by name without the registry suffix.
- **Passes since.** For each fixture, the jobs on that platform that ran it after its last flaky failure, counted as passed (failed).

## Root causes and fixes in this round

### 1. `CollectionView_RefsInItemComponents_FollowTheirCells` (iOS, 14 failures, the top Apple flake)

**Symptom.** The check "at least one cell was recycled for another item" failed with 87 trees, 0 recycled and 0 unmounted. Passing runs showed 87 trees with 16 or 25 recycled.

**Mechanism.** The fixture scrolls a 300-item list with four non-animated `ScrollTo` jumps of 60–80 items (several screens each) and expects the platform to have recycled a cell. `maui/diag-flakes` counted the native `UICollectionViewCell`s after each jump on the CI simulator:

| Run | After jump 1 | After jump 2 | After jump 3 | After jump 4 |
|---|---|---|---|---|
| Typical passing run (56 of 60) | 32 cells | 32 cells (first screen's 16 reused) | 48 | 71 |
| Failing run (2 of 60) | 32 cells | 48 cells | 64 | 87 (every cell new) |

UIKit keeps the cells of earlier positions realized and reuses them only now and then. A plain-MAUI `CollectionView` with a templated `Label`, under the same four jumps, rebinds no cell in any iOS run and in only 1 of 10 Mac Catalyst runs:

| Plain-MAUI drive | iOS | Mac Catalyst |
|---|---|---|
| 4 jumps (as the fixture) | 0 of 68 runs rebind | 1 of 10 runs rebinds |
| 8-item steps (under a screen) | 10 of 10 rebind 24+ cells by item 40 | 10 of 10 |
| 1 animated scroll to the end | 10 of 10 rebind | 10 of 10 |

This is the platform's behaviour, not Reactor's. Recycling on large programmatic jumps isn't something UIKit promises, so the fixture's premise was wrong. The characterization is `Diag_PlainMaui_CollectionView{Jumps,Steps,Animated}_Reuse` on `maui/diag-flakes` (jobs 148314557500 and 148314557341 for iOS jumps, 148331623997 for iOS, 148331624016 for Mac Catalyst). It is recorded as **pending upstream approval**: nothing has been filed.

**Fix** (eb9d19343). After the jumps, the fixture steps back eight items (less than a screen) at a time until a cell was recycled and a tree unmounted. The positive control and the oracles (an unmounted tree's ref is released; a live tree's ref names the label showing its item) are unchanged. The fixture notes how many steps it needed.

**Mutation.** With refs not released at unmount (`DiagMutant`, `ReactorRoot.Unmount` skips `ReleaseRef`), the fixture fails "item 0: an unmounted tree's ref is released". That happened 3 of 3 on iOS and 3 of 3 on Mac Catalyst (run 48317614777).

### 2. `Animation_CellsReuse` (Mac Catalyst, "a tween survived a retirement or rebind: item 98 0.3")

**Mechanism.** Reproduced 6 times in 100 on `maui/diag-flakes` (jobs 148314630460 and 148314630251). On the failing view, the presentation layer was 0.3 while the model layer and the virtual view were 1, item 98's own value. The list had rebound that view from a dimmed item (130, 140, 150 or 170) to item 98 or 99 within 2 ms of the read, in the read's own turn. The cell was a prefetched one, at its estimated height (30, not 44), just outside the list's bounds but listed in `visibleCells` (job 148327890877). Scrolled into view, it presents 1.

A layer's presentation follows a model change only after Core Animation commits the turn. A read in the same turn still sees the previous item's value. Nothing survived the rebind: Reactor's driver wrote nothing to that view after it.

**Fix** (a60761828). The fixture reads the cells only after a turn in which no cell changed item (`AnimCellsBound`), so every bind they show is committed. It still reads the presentation layer, and the oracle is unchanged.

**Mutation.** With a rebind that stops no tween (`BeginRebind` and the rebind's `PlanChannels` abort skipped), both variants fail "a tween survived a retirement or rebind: item 103 0.48, …". That happened 3 of 3 on iOS and 3 of 3 on Mac Catalyst.

### 3. Late `Task.Delay` continuations on the iOS simulator CI

This cluster covers `Transition_EnterExit` and `Animate_RenderMidTween`.

**Mechanism.** Reproduced 2 times in 60 (job 148314665936). The exit's ghost finalized on time at 513 ms, which shows the UI thread and MAUI's ticker kept time. The read meant for "250 ms", after `await Task.Delay(250)`, found the ghost already gone (opacity NaN). In 106 of 145 exit reads, the opacity at the "250 ms" read was 0.29–0.31, which a linear 500 ms fade reaches at about 350 ms. So the continuation is typically about 100 ms late, and late enough to miss a 500 ms exit in about 2% of fixtures.

The CI failures fit the same pattern:

- `Transition_EnterExit`: opacity 0 at "250 ms" with cleanup at 541 ms, and NaN with cleanup at 516 ms.
- `Animate_RenderMidTween`: no presentation change in the 300 ms after the renders. The late delay before the renders had let its 1200 ms tween end.

**Fixes** (32ac9d59f, e5dc24267). Each fixture now waits on the platform's own progress:

- **The exit:** starts from rest, once the subject's enter (the same fade) has ended. It is read once its presented opacity leaves the rest value, and its end once the ghost finalized. The exit is 1500 ms long, so the polls' own lateness stays inside it.
- **The renders:** made once the tween is a tenth of the way down a 3000 ms tween. Presentation changes are counted over 18 presented frames.

The oracles are unchanged.

**Mutations.** Each was red 3 of 3 on iOS and on Mac Catalyst (run 48317614777). The "No exits" mutant was rerun on the final exit fixture (run 48329363429): both variants failed 3 of 3 on iOS and 3 of 3 on Mac Catalyst.

| Mutant | Fixture fails with |
|---|---|
| No exits | "the exit is playing at 3 ms (opacity NaN)" |
| Every commit stops running tweens | "the tween kept moving after the renders" |

### Repeat-run evidence

All repeat runs are dispatches of `maui.yml` on `maui/diag-flakes`, with the diagnostics on top of the fixes:

- **181b71d9d:** all fixtures except the final `Transition_EnterExit` change.
- **d3418d068:** `Transition_EnterExit`.
- **470af00e2:** the extra `CollectionView_RefsInItemComponents` run.

An earlier version of this round also changed `ScrollView_ScrollToAnElement_Superseded`, on the assumption that the first scroll had finished before the late second request. The merge agent's be6df88d2 recorded the opposite on CI: in the failing runs the first scroll was still in flight. That change was withdrawn; the fixture is open (see "Not resolved").

The fixed fixtures' code is the same as on `maui/flake-fixes`; the diagnostics add a separate characterization fixture, run inputs and mutants. `maui/flake-fixes` was then rebased onto be6df88d2, the base's latest head, which touches none of these fixtures. The mutants are compiled in only from 470af00e2 on, and are off unless `mutants=1`.


| Fixture | iOS | Mac Catalyst |
|---|---|---|
| `CollectionView_RefsInItemComponents_FollowTheirCells [controls]` | **220/220** (40 in run 48316517811, plus 180 in run 48325397462). In 14 of them the jumps recycled nothing (the old failure) and the steps did, after 3–5 steps. | **40/40** (run 48316530195). The jumps recycled every time. |
| `Animation_CellsReuse [controls]` | — | **40/40** (run 48316530195) |
| `Animation_CellsReuse [direct]` | — | **40/40** |
| `Transition_EnterExit [controls]` | **40/40** (run 48329346387) | **40/40** (run 48329346387) |
| `Transition_EnterExit [direct]` | **40/40** | **40/40** |
| `Animate_RenderMidTween [controls]` | **40/40** (run 48316517811) | **40/40** (run 48316530195) |
| `Animate_RenderMidTween [direct]` | **40/40** | **40/40** |

The polls' own lateness shows in the new exit reads. On iOS, the first read of a moving exit came 78–621 ms after the render, with a mean of 105 ms; 2 of 400 reads came after 500 ms, the old exit's length. On Mac Catalyst, reads came at 79–177 ms. In `Animate_RenderMidTween`, 15–17 of the 18 frames after the renders changed.

### 4. The Mac Catalyst job stall

**Symptom.** The Mac Catalyst device job stops making progress and is killed at the suite limit (1800, 2700, now 4200 s). In a normal job, wall time exceeds the fixtures' own durations by about 15 s; in the stalled jobs the gap was 990–1,594 s. The runner's per-fixture limit runs on the app's UI thread, so it never fired: the UI thread itself had stopped.

| Job | Run#attempt | SHA | Frozen in | Fixtures done |
|---|---|---|---|---|
| 144158340845 | 47079201538#1 | 59440fe8e | `Flow_Walk [controls]` | 308 |
| 145847601457 | 47575450867#1 | 6b067c182 | `Flow_Walk [controls]` | 325 |
| 147432358348 | 48053328906#1 | 4a184e014 | `Flow_Walk [controls]` | 361 |
| 147955375700 | 48201596558#1 | 922985c16 | `Inclusion_DelegateChain [direct]` | 391 |
| 148145310010 | 48248912659#2 | d8d2c4c35 | `Flow_Walk [controls]` | 382 |
| 148160974859 | 48262896967#1 | adcb534d1 | `Inclusion_DelegateChain [direct]` | 391 |
| 148452718811 | 48345650114#1 | f9b537c81 | `Inclusion_DelegateChain [direct]` | 391 |
| 148548977432 (diagnostics) | 48372683875 | c54333683 | `Flow_Walk [controls]` | 377 |

**Not the runner's power settings.** A monitor on `maui/diag-flakes` logged the display, idle time, screensaver and power assertions every 20 s. The runner image has `sleep 0`, and display sleep is already held off by an assertion (`addonsd`). At every stall the display was awake and online, and no screensaver ran. A run with display sleep forced to 1 minute passed, as did one with `caffeinate -dimsu`. `caffeinate`, `pmset` and `NSAppSleepDisabled` would change nothing, so none was added.

**The mechanism.** A focused sequence (`Flow_Layouts|Flow_Walk|Inclusion_Readback|Inclusion_DelegateChain`) froze in 2 of 2 copies, in the first `Inclusion_DelegateChain [direct]`; `Flow_Layouts|Flow_Walk` alone froze in 1 of 3. A `sample` of the frozen app (job 148609738015, `Flow_Walk [controls]`) shows the main thread in every one of 871 samples in:

`CFRunLoop observer → +[CATransaction NS_setFlushesWithDisplayLink] block → +[NSApplication _crashOnException:] → PAL_DispatchExceptionWrapper → PAL_DispatchException → HandleHardwareException → …`

So an exception was raised during Core Animation's commit (a layout callback), reached AppKit's commit observer, and AppKit's `_crashOnException:` trapped to crash the app. CoreCLR's Mach exception handler intercepts the trap as a hardware exception and resumes it, so the trap repeats forever and the app neither crashes nor progresses. The exception from layout is a managed one marshaled to Objective-C: spec 905 §4.12 (deviation 9, open item 1) saw the same hang at the same fixture and attributed it to a `TemplatedCell2` managed peer queued for finalization while its native cell's content was still being laid out (`MauiView.LayoutSubviews` → the safe-area walk → `Superview`), which fails to marshal because `TemplatedCell2` has no native-handle constructor. The test app now logs every managed exception marshaled to Objective-C (`REACTOR-MARSHALED-EXCEPTION`), and the next stall, on PR #33's own run (job 148680439642, `Inclusion_DelegateChain [direct]`), confirmed it exactly:

```
ObjCRuntime.RuntimeException: Failed to marshal the Objective-C object 0x766efd9800 (type: Microsoft_Maui_Controls_Handlers_Items2_TemplatedCell2).
Could not find an existing managed instance for this object, nor was it possible to create a new managed instance
(because the type 'Microsoft.Maui.Controls.Handlers.Items2.TemplatedCell2' does not have a constructor that takes one NativeHandle argument).
  at ObjCRuntime.Runtime.GetNSObject[T](IntPtr ptr, Boolean owns)
  at UIKit.UIView.get_Superview()
  at Microsoft.Maui.Platform.ViewExtensions.GetParent(UIView view)
  at Microsoft.Maui.Platform.ViewExtensions.FindParent(UIView view, Func`2 searchExpression)
  at Microsoft.Maui.Platform.SafeAreaInsetsExtensions.ResolveParentBlockedEdges(...)
  at Microsoft.Maui.Platform.MauiView.GetAdjustedSafeAreaInsets()
  at Microsoft.Maui.Platform.MauiView.ValidateSafeArea()
  at Microsoft.Maui.Platform.MauiView.LayoutSubviews()
  at Microsoft.Maui.Platform.ContentView.LayoutSubviews()
```

The chain is entirely MAUI's and the runtime's: a list's cell (`TemplatedCell2`) whose managed peer was collected is still the native superview of its content, Core Animation lays that content out, MAUI's safe-area walk asks for the superview, the runtime can't re-wrap the cell, the exception reaches AppKit's commit observer, and the app spins instead of crashing. The hang sample from the same job shows the same `_crashOnException:` frames.

**Fail fast** (ba7a4b2ab). `run.sh` now supervises the Mac Catalyst app. A fixture still running 90 s after its own limit is a hang: the main thread is sampled into `maccatalyst-hang-<n>.txt`, the app is ended, the fixture is reported `not ok` with the sample's innermost frames and the last marshaled exception, and the app starts again at the next fixture. Any hang fails the run, in minutes instead of 70. The suite limit now ends the app itself (it used to end only `open`, leaving the frozen app running into the interop step). Checked locally with stub processes (hang, no hang, the suite limit) and on CI (on PR #33's own Mac Catalyst job (148680439642, run 48409383271) `Inclusion_DelegateChain [direct]` hung; the supervisor reported it 222 s after the fixture started (its limit 120 s) with the `_crashOnException:` frames and the marshaled exception, restarted at fixture 393, and the suite finished (356 passed, 1 failed, 1 hang) 38 minutes after launch instead of running into the 70-minute limit. A focused copy without a hang (148680995606) produced an unchanged report).

**Plain MAUI does the same** (pending upstream approval; nothing filed). `Characterize_CV2_ReleasedCell_ContentWalk` shows a plain MAUI `CollectionView` (CV2) whose app still holds its item content, removed and disconnected, then collected once per turn with a walk up from each content in the same turn (the walk `MauiView.ValidateSafeArea` makes): locally, 5 of 33 cells' peers were collected while their native cells lived, and all 5 walks failed with `Failed to marshal … TemplatedCell2 … does not have a constructor that takes one NativeHandle argument`. The defect is MAUI's: its cell types (`TemplatedCell2`, its supplementary views) can't be re-wrapped from a handle. The upstream fix is a `NativeHandle` constructor on `ItemsViewCell2` and its subclasses.

**Where Reactor's content meets a dead cell.** Two paths, both seen on CI:

1. **After the list unmounts.** The collection view lets go of its cells, each native cell is then owned only by its managed peer, and the GC can collect that peer before the native release it queues has run. Content still in the cell can be laid out in that window.
2. **While the list is mounted.** The platform also lets go of cells whose content Reactor still holds (cells it discards while scrolling or after a layout change). Reactor keeps their content registered: it re-renders it (`ItemsHost.RenderKept`) and re-flows it (`FlowRepair` visits every registered cell). The first version of the fix walked up from each registered cell at the unmount and, on PR #33's own runs, found such cells already without a peer while the list was still mounted: `Flow_Walk [controls]` and `[direct]` on Mac Catalyst (job 149507914119) and `Lifecycle_RTL` on iOS (job 149507913439). `Flow_Walk` flips a live list's direction, so `FlowRepair` writes to every registered cell, orphaned or not, which fits the stall landing in `Flow_Walk` most often.

**The fix** (0c3760140, 31064c066, in `ItemsHandlers.cs`):

- `ItemsHost.Hold`: while the list is mounted, it holds each realized cell's native cell (its managed peer), captured when the cell renders. No cell Reactor's content sits in can lose its peer while the list is mounted.
- `CellContent.Release`: at the unmount (`ItemsHost.UnmountAll`, and a header's or footer's slot), the view in each cell's content view is taken out of the cell, while every peer is still held, and the hold is dropped. The walk to the cell is by handle (`superview`, `isKindOfClass:`, `removeFromSuperview` through `objc_msgSend`), so it never marshals a cell.

A strong table from content to cell would not do this: it would close a cycle through the native retains and leak every cell. The hold is the list's own, and ends at its unmount.

**Tests.**

- Headless: `ReleasedCellContentTests` (both registries): the unmount releases every realized cell and the header and footer, each before its tree unmounts. Without the release call: red.
- Device: `CollectionView_Released_ContentLeavesItsCells` (both registries). While mounted, it collects for 10 turns and walks up from every registered cell. After the unmount, it holds the cells' content, collects until every cell's peer is gone (the premise, checked), and walks up in each collection's turn.
- Mutation checks on `maui/diag-flakes`:
  - `CellContent.Release` taking nothing out (a496a2a5d): every Reactor execution of the fixture red, 8 of 8 (Mac Catalyst 6, iOS 2), on its own oracle ("no walk up from a released list's content reaches a cell that can't be marshaled": a header's `VerticalSupplementaryView2`).
  - `ItemsHost.Hold` removed (254e554e8): red in 17 of 20 executions on Mac Catalyst and 2 of 2 on iOS ("no walk up from a mounted list's cell …": `TemplatedCell2`, 3–19 failed walks per red execution). The 3 green ones are runs where the platform kept every cell it let go of alive through the walk.
  - Headless, without the release call: `ReleasedCellContentTests` 2 of 2 red.

**Verification.** Baseline: the 8 CI stalls in the table above, and the merge agent's full local runs at `a9fa7e77`/`be6df88d`, which hung in 2–3 of 3. With the fix:

| Run | Code | Result | Marshal errors | Hangs |
|---|---|---|--:|--:|
| Full Mac Catalyst suite, PR #33 (run 48664268179) | 2fe1962df | 359 passed, 60 skipped, 0 failed | 0 | 0 |
| Full Mac Catalyst suite, PR #33 (run 48673992892) | 724f5c504 | 359 / 60 / 0 | 0 | 0 |
| Full Mac Catalyst suite ×3 copies (run 48664161768) | a0db0db25 | 359 / 60 / 0 in each | 0 | 0 |
| Full iOS suite, PR #33 (run 48673992892) | 724f5c504 | 349 / 70 / 0 | 0 | 0 |
| Full Mac Catalyst suite, 3 local runs (`BENCH_EXCLUSIVE`, 02:30–04:31, about 30 min each) | 724f5c504 | 358 / 61 / 0 in each, one app segment (no restart) | 0 | 0 |
| The stall sequence `Flow_Layouts\|Flow_Walk\|Inclusion_Readback\|Inclusion_DelegateChain` ×3, 3 copies (run 48664157238) | a0db0db25 | 90 / 90 (it stalled in 2 of 2 copies before the fix) | 0 | 0 |
| `CollectionView_Released_*`, `Characterize_CV2_*`, `Lifecycle_RTL` ×20 (run 48664151846) | a0db0db25 | Mac Catalyst 80 / 80, iOS 4 / 4 | 0 | 0 |
| `CollectionView_Released_*` with the live list's flips ×10 (run 48672316828) | 9aa5e4b66 | Mac Catalyst 20 / 20 (14–31 registered cells outside the window per run), iOS 2 / 2 | 0 | 0 |

The marshal-error count is the number of `REACTOR-MARSHALED-EXCEPTION` lines in the job's log or the app's log, which logs every managed exception marshaled to Objective-C. `Flow_Walk` and `Inclusion_DelegateChain`, where every stall landed, passed in all of them.

The plain-MAUI characterization: locally, 5 of 33 cells' peers were collected while their native cells lived, and all 5 walks failed to marshal `TemplatedCell2`. On CI (20 runs, run 48664151846), with the removed list disconnected, 6–19 of about 26 cells' peers were collected per run, but none inside the window (their native release had already run), so 0 walks failed. MAUI's behaviour is therefore shown locally and by the mutants, not by the CI characterization.

The test app still sets nothing on `ObjCRuntime.Runtime.MarshalManagedException` beyond logging, so if this mechanism appears elsewhere, the supervisor reports it in minutes with the exception.

## Ranked ledger

| # | Fixture | Platform | Count | Confirmed (rerun/same SHA) | First → last | Passes since (fails) | Failure message (most common) | Status | Root cause |
|---|---|---|---|---|---|---|---|---|---|
| 1 | `Transition_TornDown` | windows | 18 | 3 | 12-07 → 12-08 | 107 (0) | tween: the native wasn't collected after the unmount | resolved (not applicable) | GC-based oracle: Reactor's views weren't collected on Windows after earlier fixtures with real input (W40/W43). Marked not-applicable on Windows in the skip inventory (6d7e0a3e7). |
| 2 | `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | 14 | 1 | 11-26 → 12-09 | 0 (0) | at least one cell was recycled for another item | **fixed here** (eb9d19343) | Fixture premise. Four non-animated jumps don't always make UIKit recycle: a failing run keeps every cell realized (87 trees in 87 cells). Plain MAUI's list recycles nothing under the same jumps (iOS: 0 of 68 runs). The fixture now steps back less than a screen at a time until a cell is recycled. |
| 3 | `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | windows | 11 | 0 | 12-07 → 12-07 | 115 (0) | timed out after 10000 ms waiting for the page pushed back (home,detail) | resolved during 4g-1 bring-up | Windows: a refused pop pushed the page back before the page had unloaded. Fixed in ac0a55dc4 (WN2). |
| 4 | `MenuBar_RetainedTokens_Windows` | windows | 8 | 5 | 12-07 → 12-08 | 59 (0) | a's accelerator by SendInput fires once: SendInput Ctrl+K: inserted 4 of 4 (error 0); clicks [] | resolved, then 1 residual (open) | Fixed in 70528e86e (the accelerator invoked through a constructed peer after a GC). One residual failure since, at another step (gate run 48336812069): see "Not resolved". |
| 5 | `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | windows | 6 | 3 | 12-07 → 12-08 | 76 (0) | native dialogs on screen at once: expected <1>, got <0> | resolved | The dialog sampler's count. Fixed in 7dd7c0828, 5417c4603 and 0e6447903: the dialog is counted where it's found ready, and the sampler survives a readback that throws. |
| 6 | `Interaction_Pan_Values` | windows | 5 | 2 | 12-09 → 12-09 | 6 (0) | every Changed velocity is in DIP per millisecond: X within [0.05, 1.0], \|Y\| below 0.05 (points per second would be 1000× out) | in active 4g-2 development | Fixed in 378db072b (a pointer sample repeated at one time counts once) and 4a8a9e69c (the pan follows the pointer outside the view). These are a phase under construction on maui/phase-04g2-desktop, not merged into 04fg-merge. |
| 7 | `Interaction_Pinch_Dynamic` | windows | 5 | 1 | 12-09 → 12-09 | 21 (0) | the pinch across the scroll axis reaches the target inside a scroll view, and the scroll offset is unchanged | in active 4g-2 development | Crashes (0xC000027B) and scroll-axis readings while 4g-2 was being built. Fixed in a84279de5 (Pinch_Dynamic's Windows spans throughout). The fixture is on maui/phase-04g2-desktop. |
| 8 | `Transition_EnterExit` | windows | 4 | 1 | 12-07 → 12-08 | 87 (0) | enter at the first mount: only 0 frames between start and rest | resolved | The enter fixture saw 0 mid-way frames after a UI-thread stall on the Windows runner. The stall-aware oracle came in with PR #29 L13. |
| 9 | `CollectionView_EnterNone` | windows | 4 | 0 | 12-07 → 12-07 | 119 (0) | entering None reports nothing: expected <0>, got <1> | resolved during 4g-1 bring-up | Fixed in be99fb3f3 and f8c883cce (WSel2, WSel3): MAUI's late report of a write's native selection is its echo. |
| 10 | `CollectionView_OverlappingSelection_Programmatic` | windows | 4 | 0 | 12-07 → 12-07 | 119 (0) | programmatic writes report nothing: expected <0>, got <1> | resolved during 4g-1 bring-up | Same as CollectionView_EnterNone (be99fb3f3, f8c883cce). |
| 11 | `CarouselView_RefScrollTo` | ios | 3 | 2 | 12-09 → 12-09 | 12 (0) | the ref command is reported once: expected <3>, got <> | resolved | Fixed in 2744545d6: a command now waits for MAUI's initial-position scrolls. |
| 12 | `CarouselView_Fallback_NoPort` | windows | 3 | 1 | 12-07 → 12-08 | 106 (0) | timed out after 5000 ms waiting for the accepted change shown and declared | no failures since 12-08 03:46 | Timeouts while Windows support was being brought up, the last on 2e7c4ec8e, a SHA that also passed. Hypothesis: the same MAUI initial-position scroll race that 2744545d6 fixed for RefScrollTo; it hasn't recurred. |
| 13 | `Animate_Channels` | windows | 3 | 0 | 12-07 → 12-08 | 105 (0) | Rotation: the end value: expected 90 ± 0.5, got 78.12 | resolved during 4g-1 bring-up | End values read before the tween ended on Windows. Fixed by 820f28f84 and 3b1391a1e (W36 premises) and ac0a55dc4 (tween ends read past stalls). |
| 14 | `NavigationStack_UnmountedStacksBuriedModal_IsDismissedWhenUncovered` | windows | 3 | 0 | 12-07 → 12-07 | 119 (0) | timed out after 5000 ms waiting for the TabbedPage to load | resolved during 4g-1 bring-up | Timed out waiting for the TabbedPage on Windows on 12-07. |
| 15 | `Animation_CellsReuse` | maccatalyst | 2 | 1 | 12-09 → 12-09 | 0 (0) | [ReuseItemTrees] a tween survived a retirement or rebind: item 98 0.3 | **fixed here** (a60761828) | Instrument timing. The list rebinds a cell, prefetched in an idle turn, in the read's own turn. The presentation layer only follows the model after Core Animation commits that turn, so it still shows the previous item's 0.3 while the model is 1. Once in view, the cell presents 1. The fixture now reads after a turn with no rebinds. |
| 16 | `CarouselView_RefScrollTo` | maccatalyst | 2 | 1 | 11-28 → 12-09 | 12 (0) | the ref command is reported once: expected <3>, got <> | resolved | Fixed in 2744545d6. |
| 17 | `Dialogs_OnAModalOpenedAfterAnEarlierDialog_IsShownOnItPromptly` | ios | 2 | 0 | 11-26 → 11-26 | 82 (0) | timed out after 5000 ms waiting for the native dialog to be shown | resolved (product fix during 4b-3) | Fixed in c1c2c9210, 16ee594aa and d5b53b715: the queue now holds its own alert strongly and settles which alert it is right after presentation. |
| 18 | `Dialogs_RequestedDuringANavigation_WaitForIt` | ios | 2 | 0 | 11-26 → 11-26 | 82 (0) | timed out after 5000 ms waiting for the native dialog to be shown | resolved (product fix during 4b-3) | Same as the row above. |
| 19 | `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | ios | 2 | 0 | 11-26 → 11-26 | 82 (0) | timed out after 5000 ms waiting for the native dialog to be shown | resolved (product fix during 4b-3) | Same as the row above. |
| 20 | `Dialogs_TwoQueued_AreNeverShownAtOnce` | ios | 2 | 0 | 11-26 → 11-26 | 82 (0) | timed out after 5000 ms waiting for the second dialog to be shown | resolved (product fix during 4b-3) | Same as the row above. |
| 21 | `Transition_EnterExit` | ios | 2 | 0 | 12-07 → 12-08 | 22 (0) | VStack: the exit is playing at 250 ms (opacity 0) | **fixed here** (32ac9d59f) | Wall-clock read. On the iOS simulator CI a `Task.Delay` continuation usually runs about 100 ms late and sometimes more than 260 ms late, while the UI thread animates on time. The ghost finalized at 513 ms and the read meant for 250 ms found it gone. The exit is now read on the platform's own progress. |
| 22 | `Characterize_Win_W9_TabOrder` | windows | 2 | 0 | 12-08 → 12-08 | 23 (0) | programmatic keyboard focus took (positive control for the traversal) | on-demand characterization | Programmatic focus positive control on 12-08 during PR #29's SYSTEM-mode restructure (a452194fd..ccb70123a). This is not part of the default suite. |
| 23 | `CollectionView_OverlappingSelection_User` | windows | 2 | 0 | 12-07 → 12-07 | 119 (0) | exactly the user's selection, and no report from the repair: expected <b>, got <> | resolved during 4g-1 bring-up | Same as CollectionView_EnterNone. |
| 24 | `SwipeView_OpenCloseThroughARef` | windows | 2 | 0 | 12-08 → 12-08 | 100 (0) | timed out after 5000 ms waiting for it to close again | resolved | Fixed in a1ea1f83f: the close now waits for the left reveal to rest first, because WinUI ignores a close while it settles. |
| 25 | `Gate_CarouselView_RestDetection` | ios | 1 | 1 | 12-06 → 12-06 | 37 (0) | the animation passed through several distinct offsets before landing (1; positive witness: it moved frame by frame) | single | Saw 1 distinct offset during the animation (CarouselView animation sampling). It has 1 failure in 63 runs. |
| 26 | `NavigationStack_TwoStacks_ShareTheWindowsModalStack` | ios | 1 | 1 | 11-25 → 11-25 | 111 (0) | timed out after 5000 ms waiting for the second stack to load | single | Seen once, on 11-25. |
| 27 | `ScrollView_ScrollToAnElement_Superseded` | ios | 1 | 1 | 12-09 → 12-09 | 14 (0) | the superseded scroll's result: expected <False>, got <True> | open | Not the late delay: be6df88d2 recorded the first scroll still in flight in the failing runs. See "Not resolved". |
| 28 | `Animation_ThemeMidTween` | windows | 1 | 1 | 12-08 → 12-08 | 67 (0) | the themed opacity didn't animate under its host's configuration (2 mid-way frames) | resolved | Fixed in adcb534d1. |
| 29 | `Entry_InputBeforeRender` | windows | 1 | 1 | 12-08 → 12-08 | 63 (0) | each real keystroke reported once and answered: [laterab], field 'LATERAB' | single | Keystrokes were reported in the wrong order ([laterab]). Hypothesis: a SendInput batch interleaved with a render. Seen once. |
| 30 | `Flow_Layouts` | windows | 1 | 1 | 12-08 → 12-08 | 98 (0) | a flip to RTL equals a fresh RTL mount: | single since bring-up | One same-SHA failure on 12-08 (6cbed8a5c). |
| 31 | `Flow_Walk` | windows | 1 | 1 | 12-08 → 12-08 | 80 (0) | every realized cell takes the clear: every on-screen row reads left, and there is one: right ×10 | single since bring-up | One same-SHA failure on 12-08 (f90afc717). |
| 32 | `Shell_FlyoutBehaviors_DeclaredOpen` | windows | 1 | 1 | 12-09 → 12-09 | 16 (0) | Locked to Flyout: settled as expected (no (x -320, hit nothing), presented True, reports []) | single (known) | Locked to Flyout: presented True with an offset of -320, so the pane was still animating out. Hypothesis: the check doesn't wait for WinUI's pane transition to settle. Seen once, on 4g-2. |
| 33 | `Animate_RenderMidTween` | ios | 1 | 0 | 12-08 → 12-08 | 22 (0) | the tween kept moving after the renders | **fixed here** (32ac9d59f) | Same mechanism as Transition_EnterExit on iOS. In the same run, a late delay before the renders let the 1200 ms tween end, so no frame changed afterwards. |
| 34 | `Border_Geometry` | ios | 1 | 0 | 12-03 → 12-03 | 45 (0) | timed out after 30 s | single | Hit the 30 s fixture limit once, on 12-03 (911b424fe), in the same run as CollectionView_SelectionInItems_Recycling. Not seen since. |
| 35 | `CollectionView_SelectionInItems_Recycling` | ios | 1 | 0 | 12-03 → 12-03 | 45 (0) | a cell instance showed two different items (identity witness) | single | Identity witness: one cell showed two items, once on 12-03 (911b424fe), in a slow run. Not seen since. |
| 36 | `WebView_CommandsThroughARef` | ios | 1 | 0 | 11-27 → 11-27 | 64 (0) | timed out after 10000 ms waiting for page 1 to load; events: [+0 ms show page 1 (web view page 3 in this process); +46 ms web view loaded] | resolved | Fixed in 4465b9cbf: every new web view's first page now waits for a WebContent process launch, not only the first. |
| 37 | `WebView_Navigations_AreAttemptedAndCompleted` | ios | 1 | 0 | 11-26 → 11-26 | 75 (0) | timed out after 10000 ms waiting for page 1 to load | resolved | Same as WebView_CommandsThroughARef (4465b9cbf). |
| 38 | `Echo_InputAfterUnmount_IsNotReported` | windows | 1 | 0 | 12-07 → 12-07 | 122 (0) | input while mounted: expected <entry before>, got <entry before, entry a> | single, during 4g-1 bring-up | Not seen since. |
| 39 | `Geometry_Presented` | windows | 1 | 0 | 12-07 → 12-07 | 117 (0) | the tween ends at its target: expected 100 ± 1, got 69.67 | single, during 4g-1 bring-up | Not seen since. |
| 40 | `Inclusion_Readback_Interaction` | windows | 1 | 0 | 12-08 → 12-08 | 104 (0) | 2 final states differ from a fresh mount: | single, during 4g-1 bring-up | Not seen since. |
| 41 | `Theme_SameFrame` | windows | 1 | 0 | 12-08 → 12-08 | 105 (0) | Reactor's frame equals MAUI's: expected <0>, got <1> | single, during 4g-1 bring-up | Not seen since. |

## Recurring flakes fixed before this round

These were root-caused and fixed by the phase agents, and the ranked table above cites each fix:

- `MenuBar_RetainedTokens_Windows` (70528e86e: the accelerator invoked through a constructed peer after a GC)
- `Dialogs_RequestedFromABackgroundThread_IsShownOnce` on Windows (7dd7c0828, 5417c4603, 0e6447903)
- The iOS dialog queue on 11-26 (c1c2c9210, 16ee594aa, d5b53b715: product fixes in 4b-3)
- `CarouselView_RefScrollTo` (2744545d6)
- `Animation_ThemeMidTween` (adcb534d1)
- `SwipeView_OpenCloseThroughARef` on Windows (a1ea1f83f)
- The Windows bring-up fixtures (WN2, WSel2, WSel3, W36)
- `Transition_TornDown` on Windows, now not applicable because the GC oracle's positive control fails there (6d7e0a3e7)

## Failures that aren't fixture flakes

- **The suite's time limit.** In 9 jobs, the run was stopped at REACTOR_DEVICE_TEST_TIMEOUT before it finished, and all passed what they ran. iOS job 145660252777 was slow: its fixtures' own durations add up to within a minute of its 1800 s limit. iOS job 145737304728 left 205 s unaccounted, after `Inclusion_DelegateChain [direct]`, and the Windows one wasn't analysed; both may be slow or frozen. a9fa7e775 raised the limit to 4200 s, and sharding is phase 9's. The six Mac Catalyst jobs were not slow: each froze (section 4).

  | Started | Job | Run#attempt | Job ID | SHA | Branch | Limit (s) |
  |---|---|---|---|---|---|---|
  | 12-03 09:45 | maccatalyst | 47079201538#1 | 144158340845 | 59440fe8e | maui/phase-04d3-a11y | 1800 |
  | 12-05 11:39 | ios | 47515575709#1 | 145660252777 | ef3440377 | maui/phase-04e-desktop | 1800 |
  | 12-05 16:13 | ios | 47540449747#1 | 145737304728 | 2255ce33b | maui/phase-04e-desktop | 1800 |
  | 12-05 22:11 | maccatalyst | 47575450867#1 | 145847601457 | 6b067c182 | maui/phase-04e-desktop | 2700 |
  | 12-07 15:20 | Windows, default | 47852908082#1 | 146746041396 | c6394cbbe | maui/phase-04g-windows | 2583 |
  | 12-08 11:48 | maccatalyst | 48053328906#1 | 147432358348 | 4a184e014 | maui/phase-04f-interop | 2700 |
  | 12-09 01:05 | maccatalyst | 48201596558#1 | 147955375700 | 922985c16 | maui/phase-04fg-merge | 2700 |
  | 12-09 08:09 | maccatalyst | 48248912659#2 | 148145310010 | d8d2c4c35 | maui/phase-04f2-interop2 | 2700 |
  | 12-09 08:39 | maccatalyst | 48262896967#1 | 148160974859 | adcb534d1 | maui/phase-04fg-merge | 2700 |

- **Mac Catalyst with Reduce Motion on (12-02).** In 3 runs on `maui/phase-04d2-animations` (7aca00e57, 65d94a164, da2128e65), every animation fixture failed together: `Animate_*`, `Transition_EnterExit`, `Ghost_Isolation`, `Animation_Cells(Reuse)`, `Animation_ThemeMidTween` and `Animation_Ports`. The runner image turns Reduce Motion on. 06ea1cd09 added the "Turn Reduce Motion off" step and the fixtures' skip when animations are off. These were environment failures, not flakes.

## Not resolved

### `MenuBar_RetainedTokens_Windows [direct]`'s residual failure (Windows, 1 of 67 since 70528e86e)

Gate run 48336812069 at b26c0e6ff: "b pushed over a: SendInput Ctrl+J … clicks []", on the full default suite. About 740 runs on `maui/diag-flakes` (`maui-windows.yml` with `repeat`/`diag` inputs) didn't reproduce it, and ruled out:

- a stale accelerator from an earlier fixture taking the key (all earlier fixtures' menu items held alive: 60 of 60 pass);
- the item's automation peer being collected (forced GCs at three points in the fixture: 120 of 120);
- `ProgressColor_Clears_Windows`' theme flip just before it, and the gate's neighbour sequence from `ReactorPage_Lifecycle` to `Items_ContainerNames_Windows` (320 of 320).

Every failure before 70528e86e was at the reactivation step (Ctrl+K); the residual one is the first at the "b pushed over a" step (Ctrl+J), and only in a full gate run. WinUI processes global accelerators only when the key's route left it unhandled, and with the thread's own modifier state at that moment (`KeyboardInputProcessor`, `GetKeyStateForCurrentThread`). The foreground window and the focused element that f9b537c81 now logs with the failure should tell those cases apart on the next occurrence.

### `Echo_CoercedWrites_ShowTheCoercedValue_AndReportNothing [controls]` (Windows, 1 in about 80 runs since 157dd6ddf)

PR run 48460526623, job 148859442667, at d286bbbc1, on the full gate suite: phase 1 expected the entry at `'abc'` (MAUI's `MaxLength` truncation of the declared `'abcdef'`) and read `'abcdef' / 'abcdef'` (MAUI's text and the text box's), with nothing reported. Plain MAUI's entry, read first in the same fixture, truncated to `'abc'`. The `[direct]` copy passed in the same run.

The truncation is MAUI's (`ITextInputExtensions.UpdateText`, from the text box's asynchronous `TextChanged`); 4g-1's `CoercedEcho` recognizes it as the echo of Reactor's write. The failure means the truncation never happened after Reactor's write: either the text box raised no `TextChanged` for it, or a later write of `'abcdef'` was not followed by one. Ruled out on `maui/diag-flakes`, with every text change traced (MAUI's and the text box's, with the frames that made them):

- **The text box not loaded yet** (the fixture's `Loaded<IEntry>` waits only for a platform view, and the trace showed the text box not loaded when it returned in 380 of 380 runs): a write made before the load still raised `TextChanged` and MAUI truncated it (`REACTOR_DIAG=echo-early`, 40 of 40). So W13.1's "kept before load" is about text set before the handler maps it, not this.
- **Repetition in one process:** 720 of 720 passed (`repeat` 150 twice, the whole `Echo_` group 40 times, and the 40 early writes).
- **A cold process with the suite's first fixtures** (`Counter_` … `Echo_` in 240 fresh app processes, half of them in gate mode): 480 of 480.

So it needs the full suite's conditions: 1,200 focused executions didn't reproduce it. A failure now prints the trace (641004d3c), which will tell the two cases apart on the next occurrence. Hypothesis (not verified): the text box raised no `TextChanged` for Reactor's write, so MAUI never read the text back. Both sides then keep the declared text. Both texts read `'abcdef'`, and the fixture reads `TextBox.Text`, which rules out a write that MAUI skipped (`MauiPasswordTextBox.Password` is still the old text) with a later truncation lost.

### `ScrollView_ScrollToAnElement_Superseded` (iOS, 2 of 59)

be6df88d2's diagnostic shows the first scroll still in flight when the second was issued in the failing runs, yet the first's result was True. `ScrollBridge.Start` supersedes the current request (result False) before dispatching, so a True result means the first request wasn't the bridge's current one when the second started. Hypothesis: an element-mode request parked for geometry or replayed (`OnRequested`) takes a path where the first request's task isn't the one `Supersede` resolves. Needs a trace of `_request` and the parking paths on the failing run.

### Single occurrences and fixtures outside these CI jobs

| Fixture | Where | Seen | Hypothesis (not verified) |
|---|---|---|---|
| `Shell_FlyoutBehaviors_DeclaredOpen [direct]` | Windows, 4g-2 (dc0549d99) | 1 confirmed | After Locked → Flyout with the flyout declared open, the pane was shown, then 500 ms later back at x −320 with `FlyoutIsPresented` still True. Changing the display mode makes WinUI's NavigationView close its pane in its own visual-state transition, after MAUI's Windows Shell has applied `IsPaneOpen`, so the order of the two decides the result. A plain-MAUI Shell behaviour to characterize. |
| `CarouselView_Fling [direct]` | Android, under load (local runs only; no Android CI) | known | The fling's velocity comes from the timing of the injected touch samples. Under load, samples arrive coalesced or late and the platform computes a shorter fling. To check: log the input's sample times against `VelocityTracker`'s velocity on a loaded emulator. |
| `Interaction_DragDrop_Reactor [controls]` | Windows, 4g-2 and mutant branches | 5 (still in development) | The drag is synthesized with SendInput. Under load, WinUI's drag start (a pointer move past the threshold, then `DragStarting`) races the injected moves. The fixture belongs to an unmerged phase that is still changing (4a8a9e69c and its siblings). |
| `Interaction_Pinch_Dynamic`, `Interaction_Pan_Values` | Windows, 4g-2 | 5 each, fixed in-phase | a84279de5, 378db072b and 4a8a9e69c fixed them. Look again once 4g-2 lands. |
| `Gate_CarouselView_RestDetection` | iOS | 1 confirmed | Only 1 distinct offset was sampled during the carousel's animation. Likely the same late-continuation sampling as root cause 3. |
| `NavigationStack_TwoStacks_ShareTheWindowsModalStack` | iOS | 1 confirmed (11-25) | Not seen since. |
| `Entry_InputBeforeRender [direct]` | Windows | 1 confirmed | Keystrokes were reported out of order (`[laterab]`), so a render seems to have interleaved with a SendInput batch. Not seen since. |
| `Flow_Walk`, `Flow_Layouts` | Windows | 1 confirmed each | One failure each after bring-up. Not seen since. |
| `Transition_EnterExit [controls]` | Windows, PR #33 run 48664268155 (2fe1962df) | 1 | "enter at the first mount: only 2 frames between start and rest": 17 frames in 800 ms, the first two 0 and 0.95. The UI thread stalled for just under the fixture's 300 ms "observable" bound, which is where the bound and the tween's length meet. First seen here. |
| `CarouselView_Fallback_NoPort` | Windows | 3 (last on 12-08) | Timeouts while the platform was being brought up. Possibly MAUI's initial-position scrolls, as in `CarouselView_RefScrollTo`. Not seen since. |

## Tooling

`maui/diag-flakes` isn't for merge. It adds the following to `maui.yml`'s `workflow_dispatch`:

| Input | Effect |
|---|---|
| `filter` | Sets `REACTOR_DEVICE_TEST_FILTER`. |
| `repeat` | Sets `REACTOR_DEVICE_TEST_REPEAT`: the Runner repeats the selected fixtures in one process. |
| `platforms` | Picks the device-test platforms. |
| `copies` | Runs that many identical jobs, on separate runners. |
| `mutants` | Turns on the fixture-scoped `DiagMutant`s, each active only while its own fixture runs. |

`maui-windows.yml` on the same branch adds `repeat` and `diag` (`REACTOR_DIAG`). `diag=fresh:<n>` runs the selection in n fresh app processes (with the gate's mode when `gate=true`).

`run.sh` passes the repeat and mutant variables through. Jobs from a filtered dispatch skip the macOS build job and the interop acceptance step.

## Appendix A: every flaky failure (run, attempt, job, SHA)

| Fixture | Platform | Evidence | Date (UTC) | Run#attempt | Job | SHA | Branch | Variant | Message |
|---|---|---|---|---|---|---|---|---|---|
| `Transition_TornDown` | windows | between-passes | 2026-12-07 19:38 | [47901715070#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47901715070/attempts/1) | 146916138623 | `a009d01f8` | `maui/phase-04g-windows` | [controls] | exit: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 19:38 | [47901715070#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47901715070/attempts/1) | 146916138623 | `a009d01f8` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | between-passes | 2026-12-07 20:29 | [47911975410#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47911975410/attempts/1) | 146951611409 | `f6113bf5c` | `maui/phase-04g-windows` | [controls] | exit: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 20:29 | [47911975410#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47911975410/attempts/1) | 146951611409 | `f6113bf5c` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | between-passes | 2026-12-07 20:59 | [47917697653#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47917697653/attempts/1) | 146972021492 | `dacab8f1b` | `maui/phase-04g-windows` | [controls] | exit: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 20:59 | [47917697653#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47917697653/attempts/1) | 146972021492 | `dacab8f1b` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 21:21 | [47921902972#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47921902972/attempts/1) | 146986861094 | `036622d40` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 21:21 | [47921902972#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47921902972/attempts/1) | 146986861094 | `036622d40` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 21:39 | [47925426992#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47925426992/attempts/1) | 146999379906 | `f8c883cce` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 21:39 | [47925426992#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47925426992/attempts/1) | 146999379906 | `f8c883cce` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 22:04 | [47929952373#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47929952373/attempts/1) | 147015405034 | `3b1391a1e` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 22:04 | [47929952373#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47929952373/attempts/1) | 147015405034 | `3b1391a1e` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 22:06 | [47930464916#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47930464916/attempts/1) | 147017197285 | `f30197f99` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 22:06 | [47930464916#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47930464916/attempts/1) | 147017197285 | `f30197f99` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 22:30 | [47934743400#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47934743400/attempts/1) | 147032299199 | `9be81f431` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 22:30 | [47934743400#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47934743400/attempts/1) | 147032299199 | `9be81f431` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 22:48 | [47937951994#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47937951994/attempts/1) | 147043523596 | `ac0a55dc4` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 22:48 | [47937951994#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47937951994/attempts/1) | 147043523596 | `ac0a55dc4` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 22:51 | [47938420367#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47938420367/attempts/1) | 147045158618 | `466abb635` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 22:51 | [47938420367#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47938420367/attempts/1) | 147045158618 | `466abb635` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 23:08 | [47941272171#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47941272171/attempts/1) | 147055105294 | `2d99b1608` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 23:08 | [47941272171#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47941272171/attempts/1) | 147055105294 | `2d99b1608` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 23:31 | [47945176000#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47945176000/attempts/1) | 147068673423 | `bd6d46f22` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 23:31 | [47945176000#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47945176000/attempts/1) | 147068673423 | `bd6d46f22` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 23:44 | [47947189430#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47947189430/attempts/1) | 147075621947 | `3e46c2589` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-07 23:44 | [47947189430#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47947189430/attempts/1) | 147075621947 | `3e46c2589` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-08 00:08 | [47951003909#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47951003909/attempts/1) | 147088759498 | `a4609a71e` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-08 00:08 | [47951003909#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47951003909/attempts/1) | 147088759498 | `a4609a71e` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-sha | 2026-12-08 00:52 | [47957697826#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47957697826/attempts/1) | 147111766139 | `a6091ea0d` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-sha | 2026-12-08 00:52 | [47957697826#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47957697826/attempts/1) | 147111766139 | `a6091ea0d` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-sha | 2026-12-08 00:52 | [47957709555#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47957709555/attempts/1) | 147111803311 | `a6091ea0d` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-sha | 2026-12-08 00:52 | [47957709555#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47957709555/attempts/1) | 147111803311 | `a6091ea0d` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-sha | 2026-12-08 00:53 | [47957734064#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47957734064/attempts/1) | 147111885637 | `a6091ea0d` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-sha | 2026-12-08 00:53 | [47957734064#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47957734064/attempts/1) | 147111885637 | `a6091ea0d` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-08 01:08 | [47960046367#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47960046367/attempts/1) | 147119774422 | `81e3e0ecf` | `maui/phase-04g-windows` | [controls] | tween: the native wasn't collected after the unmount |
| `Transition_TornDown` | windows | same-signature | 2026-12-08 01:08 | [47960046367#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47960046367/attempts/1) | 147119774422 | `81e3e0ecf` | `maui/phase-04g-windows` | [direct] | tween: the native wasn't collected after the unmount |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | same-mechanism | 2026-11-26 15:40 | [45851499145#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45851499145/attempts/1) | 140018739936 | `a7db2b0cc` | `maui/phase-04c2-items` | [controls] | at least one cell was recycled for another item |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | same-signature | 2026-11-27 18:18 | [46048482447#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/46048482447/attempts/1) | 140673588850 | `b6bd5bdd2` | `maui/phase-04c3c-audit` | [controls] | at least one cell was recycled for another item |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | same-mechanism | 2026-11-28 04:58 | [46109960641#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/46109960641/attempts/1) | 140871079295 | `1a8d88c6b` | `maui/phase-04c4-carousel` | [controls] | at least one cell was recycled for another item |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | same-signature | 2026-12-02 09:39 | [46852659630#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/46852659630/attempts/1) | 143363158919 | `da2128e65` | `maui/phase-04d2-animations` | [controls] | at least one cell was recycled for another item |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | same-signature | 2026-12-03 14:50 | [47131154899#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47131154899/attempts/1) | 144340896125 | `8b073ac91` | `maui/phase-04d3-a11y` | [controls] | at least one cell was recycled for another item |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | same-mechanism | 2026-12-05 11:39 | [47515575709#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47515575709/attempts/1) | 145660252777 | `ef3440377` | `maui/phase-04e-desktop` | [controls] | at least one cell was recycled for another item |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | same-mechanism | 2026-12-06 04:15 | [47607313463#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47607313463/attempts/1) | 145948768846 | `370a66f42` | `maui/sync-upstream-01` | [controls] | at least one cell was recycled for another item |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | same-signature | 2026-12-07 08:50 | [47784033351#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47784033351/attempts/1) | 146509680047 | `73613b3e8` | `maui/phase-04e2-menus` | [controls] | at least one cell was recycled for another item |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | same-signature | 2026-12-08 02:38 | [47972436833#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47972436833/attempts/1) | 147161592887 | `506bbdcba` | `maui/phase-04g-windows` | [controls] | at least one cell was recycled for another item |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | same-mechanism | 2026-12-08 23:25 | [48186520027#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48186520027/attempts/1) | 147902889489 | `c1b43764f` | `maui/phase-04fg-merge` | [controls] | at least one cell was recycled for another item |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | rerun | 2026-12-09 01:46 | [48204115722#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48204115722/attempts/1) | 147963754876 | `c6d1bdba3` | `maui/phase-04g-windows` | [controls] | at least one cell was recycled for another item |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | same-mechanism | 2026-12-09 09:52 | [48275070180#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48275070180/attempts/1) | 148202876723 | `a9fa7e775` | `maui/phase-04fg-merge` | [controls] | at least one cell was recycled for another item |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | same-mechanism | 2026-12-09 09:56 | [48275558778#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48275558778/attempts/1) | 148204278106 | `ebeb41a8a` | `maui/phase-04g2-desktop` | [controls] | at least one cell was recycled for another item |
| `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | same-mechanism | 2026-12-09 11:41 | [48293481340#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48293481340/attempts/1) | 148266993956 | `4a8a9e69c` | `maui/phase-04g2-desktop` | [controls] | at least one cell was recycled for another item |
| `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | windows | between-passes | 2026-12-07 16:12 | [47863525810#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47863525810/attempts/1) | 146783647041 | `3e273a910` | `maui/phase-04g-windows` | — | timed out after 10000 ms waiting for the page pushed back (home,detail) |
| `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | windows | between-passes | 2026-12-07 17:17 | [47876854042#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47876854042/attempts/1) | 146830733395 | `12142147c` | `maui/phase-04g-windows` | — | timed out after 10000 ms waiting for the page pushed back (home,detail) |
| `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | windows | between-passes | 2026-12-07 18:00 | [47885557525#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47885557525/attempts/1) | 146861569116 | `d91c025a1` | `maui/phase-04g-windows` | — | timed out after 10000 ms waiting for the page pushed back (home,detail) |
| `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | windows | between-passes | 2026-12-07 19:38 | [47901715070#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47901715070/attempts/1) | 146916138623 | `a009d01f8` | `maui/phase-04g-windows` | — | timed out after 10000 ms waiting for the page pushed back (home,detail) |
| `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | windows | between-passes | 2026-12-07 20:29 | [47911975410#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47911975410/attempts/1) | 146951611409 | `f6113bf5c` | `maui/phase-04g-windows` | — | timed out after 10000 ms waiting for the page pushed back (home,detail) |
| `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | windows | between-passes | 2026-12-07 20:59 | [47917697653#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47917697653/attempts/1) | 146972021492 | `dacab8f1b` | `maui/phase-04g-windows` | — | timed out after 10000 ms waiting for the page pushed back (home,detail) |
| `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | windows | between-passes | 2026-12-07 21:21 | [47921902972#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47921902972/attempts/1) | 146986861094 | `036622d40` | `maui/phase-04g-windows` | — | timed out after 10000 ms waiting for the page pushed back (home,detail) |
| `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | windows | between-passes | 2026-12-07 21:39 | [47925426992#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47925426992/attempts/1) | 146999379906 | `f8c883cce` | `maui/phase-04g-windows` | — | timed out after 10000 ms waiting for the page pushed back (home,detail) |
| `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | windows | between-passes | 2026-12-07 22:04 | [47929952373#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47929952373/attempts/1) | 147015405034 | `3b1391a1e` | `maui/phase-04g-windows` | — | timed out after 10000 ms waiting for the page pushed back (home,detail) |
| `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | windows | between-passes | 2026-12-07 22:06 | [47930464916#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47930464916/attempts/1) | 147017197285 | `f30197f99` | `maui/phase-04g-windows` | — | timed out after 10000 ms waiting for the page pushed back (home,detail) |
| `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | windows | between-passes | 2026-12-07 22:30 | [47934743400#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47934743400/attempts/1) | 147032299199 | `9be81f431` | `maui/phase-04g-windows` | — | timed out after 10000 ms waiting for the page pushed back (home,detail) |
| `MenuBar_RetainedTokens_Windows` | windows | same-signature | 2026-12-07 22:04 | [47929952373#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47929952373/attempts/1) | 147015405034 | `3b1391a1e` | `maui/phase-04g-windows` | [controls] | a's accelerator by SendInput fires once: SendInput Ctrl+K: inserted 4 of 4 (error 0); clicks [] |
| `MenuBar_RetainedTokens_Windows` | windows | same-signature | 2026-12-07 22:06 | [47930464916#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47930464916/attempts/1) | 147017197285 | `f30197f99` | `maui/phase-04g-windows` | [controls] | a's accelerator by SendInput fires once: SendInput Ctrl+K: inserted 4 of 4 (error 0); clicks [] |
| `MenuBar_RetainedTokens_Windows` | windows | same-signature | 2026-12-07 22:30 | [47934743400#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47934743400/attempts/1) | 147032299199 | `9be81f431` | `maui/phase-04g-windows` | [controls] | a's accelerator by SendInput fires once: SendInput Ctrl+K: inserted 4 of 4 (error 0); clicks [] |
| `MenuBar_RetainedTokens_Windows` | windows | same-sha | 2026-12-08 22:32 | [48177465271#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48177465271/attempts/1) | 147871197949 | `6780cc5f1` | `maui/phase-04fg-merge` | [controls] | a's accelerator by SendInput fires once: SendInput Ctrl+K: inserted 4 of 4 (error 0); clicks [] |
| `MenuBar_RetainedTokens_Windows` | windows | same-sha | 2026-12-08 23:13 | [48184581832#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48184581832/attempts/1) | 147896127965 | `6780cc5f1` | `maui/phase-04fg-merge` | [direct] | a's accelerator by SendInput fires once: SendInput Ctrl+K: inserted 4 of 4 (error 0); clicks [] |
| `MenuBar_RetainedTokens_Windows` | windows | same-sha | 2026-12-08 23:13 | [48184621596#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48184621596/attempts/1) | 147896272098 | `6780cc5f1` | `maui/phase-04fg-merge` | [direct] | a's accelerator by SendInput fires once: SendInput Ctrl+K: inserted 4 of 4 (error 0); clicks [] |
| `MenuBar_RetainedTokens_Windows` | windows | same-sha | 2026-12-08 23:34 | [48187736829#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48187736829/attempts/1) | 147907143976 | `56aff2ad4` | `maui/phase-04g-windows` | [direct] | a's accelerator by SendInput fires once: SendInput Ctrl+K: inserted 4 of 4 (error 0); clicks [] |
| `MenuBar_RetainedTokens_Windows` | windows | same-sha | 2026-12-08 23:35 | [48187727716#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48187727716/attempts/1) | 147907112118 | `56aff2ad4` | `maui/phase-04g-windows` | [direct] | a's accelerator by SendInput fires once: SendInput Ctrl+K: inserted 4 of 4 (error 0); clicks [] |
| `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | windows | same-signature | 2026-12-07 16:12 | [47863525810#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47863525810/attempts/1) | 146783647041 | `3e273a910` | `maui/phase-04g-windows` | — | native dialogs on screen at once: expected <1>, got <0> |
| `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | windows | same-signature | 2026-12-07 18:00 | [47885557525#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47885557525/attempts/1) | 146861569116 | `d91c025a1` | `maui/phase-04g-windows` | — | native dialogs on screen at once: expected <1>, got <0> |
| `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | windows | same-signature | 2026-12-07 22:04 | [47929952373#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47929952373/attempts/1) | 147015405034 | `3b1391a1e` | `maui/phase-04g-windows` | — | native dialogs on screen at once: expected <1>, got <0> |
| `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | windows | same-sha | 2026-12-08 19:04 | [48137768516#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48137768516/attempts/1) | 147730799197 | `122b2694a` | `maui/phase-04g-windows` | — | native dialogs on screen at once: expected <1>, got <0> |
| `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | windows | same-sha | 2026-12-08 20:06 | [48149939255#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48149939255/attempts/1) | 147774041247 | `f90afc717` | `maui/phase-04g-windows` | — | native dialogs on screen at once: expected <1>, got <0> |
| `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | windows | same-sha | 2026-12-08 21:03 | [48160727029#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48160727029/attempts/1) | 147812191573 | `ccb70123a` | `maui/phase-04g-windows` | — | native dialogs on screen at once (20 samples, 0 readbacks threw): expected <1>, got <0> |
| `Interaction_Pan_Values` | windows | same-signature | 2026-12-09 06:38 | [48245275397#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48245275397/attempts/1) | 148102088168 | `9d87f401a` | `maui/phase-04g2-desktop` | [controls] | every Changed velocity is in DIP per millisecond: X within [0.05, 1.0], \|Y\| below 0.05 (points per second would be 1000× out) |
| `Interaction_Pan_Values` | windows | same-signature | 2026-12-09 06:38 | [48245275397#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48245275397/attempts/1) | 148102088168 | `9d87f401a` | `maui/phase-04g2-desktop` | [direct] | every Changed velocity is in DIP per millisecond: X within [0.05, 1.0], \|Y\| below 0.05 (points per second would be 1000× out) |
| `Interaction_Pan_Values` | windows | same-signature | 2026-12-09 06:38 | [48245308703#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48245308703/attempts/1) | 148102206333 | `9d87f401a` | `maui/phase-04g2-desktop` | [controls] | every Changed velocity is in DIP per millisecond: X within [0.05, 1.0], \|Y\| below 0.05 (points per second would be 1000× out) |
| `Interaction_Pan_Values` | windows | same-signature | 2026-12-09 06:38 | [48245308703#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48245308703/attempts/1) | 148102206333 | `9d87f401a` | `maui/phase-04g2-desktop` | [direct] | every Changed velocity is in DIP per millisecond: X within [0.05, 1.0], \|Y\| below 0.05 (points per second would be 1000× out) |
| `Interaction_Pan_Values` | windows | same-signature | 2026-12-09 08:20 | [48259972517#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48259972517/attempts/1) | 148151080024 | `44d74a815` | `maui/phase-04g2-desktop` | [direct] | every Changed velocity is in DIP per millisecond: X within [0.05, 1.0], \|Y\| below 0.05 (points per second would be 1000× out) |
| `Interaction_Pan_Values` | windows | same-sha | 2026-12-09 09:50 | [48274854504#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48274854504/attempts/1) | 148201848544 | `dc0549d99` | `maui/phase-04g2-desktop` | [direct] | every Changed velocity is in DIP per millisecond: X within [0.05, 1.0], \|Y\| below 0.05 (points per second would be 1000× out) |
| `Interaction_Pan_Values` | windows | same-sha | 2026-12-09 10:52 | [48285476767#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48285476767/attempts/1) | 148238871154 | `378db072b` | `maui/phase-04g2-desktop` | [direct] | every Changed velocity is in DIP per millisecond: X within [0.05, 1.0], \|Y\| below 0.05 (points per second would be 1000× out) |
| `Interaction_Pinch_Dynamic` | windows | same-sha | 2026-12-09 07:34 | [48253085461#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48253085461/attempts/1) | 148128038851 | `b4353c4c9` | `maui/phase-04g2-desktop` | — | the pinch across the scroll axis reaches the target inside a scroll view, and the scroll offset is unchanged |
| `Interaction_Pinch_Dynamic` | windows | same-signature | 2026-12-09 07:48 | [48255134285#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48255134285/attempts/1) | 148134865582 | `098b0eede` | `maui/phase-04g2-desktop` | — | the pinch across the scroll axis reaches the target inside a scroll view, and the scroll offset is unchanged |
| `Interaction_Pinch_Dynamic` | windows | same-signature | 2026-12-09 08:20 | [48259972517#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48259972517/attempts/1) | 148151080024 | `44d74a815` | `maui/phase-04g2-desktop` | — | the pinch across the scroll axis reaches the target inside a scroll view, and the scroll offset is unchanged |
| `Interaction_Pinch_Dynamic` | windows | same-signature | 2026-12-09 08:36 | [48262512066#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48262512066/attempts/1) | 148159675056 | `9ccba9851` | `maui/phase-04g2-desktop` | — | the pinch across the scroll axis reaches the target inside a scroll view, and the scroll offset is unchanged |
| `Interaction_Pinch_Dynamic` | windows | same-signature | 2026-12-09 08:36 | [48262512699#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48262512699/attempts/1) | 148159687519 | `9ccba9851` | `maui/phase-04g2-desktop` | — | the pinch across the scroll axis reaches the target inside a scroll view, and the scroll offset is unchanged |
| `Transition_EnterExit` | windows | same-signature | 2026-12-07 16:12 | [47863525810#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47863525810/attempts/1) | 146783647041 | `3e273a910` | `maui/phase-04g-windows` | [controls] | enter at the first mount: only 0 frames between start and rest |
| `Transition_EnterExit` | windows | same-signature | 2026-12-07 16:12 | [47863525810#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47863525810/attempts/1) | 146783647041 | `3e273a910` | `maui/phase-04g-windows` | [direct] | enter at the first mount: only 0 frames between start and rest |
| `Transition_EnterExit` | windows | same-signature | 2026-12-07 17:17 | [47876854042#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47876854042/attempts/1) | 146830733395 | `12142147c` | `maui/phase-04g-windows` | [controls] | enter at the first mount: only 0 frames between start and rest |
| `Transition_EnterExit` | windows | same-signature | 2026-12-07 17:17 | [47876854042#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47876854042/attempts/1) | 146830733395 | `12142147c` | `maui/phase-04g-windows` | [direct] | enter at the first mount: only 0 frames between start and rest |
| `Transition_EnterExit` | windows | same-signature | 2026-12-07 18:00 | [47885557525#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47885557525/attempts/1) | 146861569116 | `d91c025a1` | `maui/phase-04g-windows` | [controls] | enter at the first mount: only 0 frames between start and rest |
| `Transition_EnterExit` | windows | same-signature | 2026-12-07 18:00 | [47885557525#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47885557525/attempts/1) | 146861569116 | `d91c025a1` | `maui/phase-04g-windows` | [direct] | enter at the first mount: only 0 frames between start and rest |
| `Transition_EnterExit` | windows | same-sha | 2026-12-08 14:10 | [48078381884#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48078381884/attempts/1) | 147519402977 | `50660a3ee` | `maui/phase-04g-windows` | [controls] | enter at the first mount: only 0 frames between start and rest |
| `CollectionView_EnterNone` | windows | between-passes | 2026-12-07 19:38 | [47901715070#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47901715070/attempts/1) | 146916138623 | `a009d01f8` | `maui/phase-04g-windows` | [controls] | entering None reports nothing: expected <0>, got <1> |
| `CollectionView_EnterNone` | windows | between-passes | 2026-12-07 19:38 | [47901715070#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47901715070/attempts/1) | 146916138623 | `a009d01f8` | `maui/phase-04g-windows` | [direct] | entering None reports nothing: expected <0>, got <1> |
| `CollectionView_EnterNone` | windows | between-passes | 2026-12-07 20:29 | [47911975410#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47911975410/attempts/1) | 146951611409 | `f6113bf5c` | `maui/phase-04g-windows` | [controls] | entering None reports nothing: expected <0>, got <1> |
| `CollectionView_EnterNone` | windows | between-passes | 2026-12-07 20:29 | [47911975410#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47911975410/attempts/1) | 146951611409 | `f6113bf5c` | `maui/phase-04g-windows` | [direct] | entering None reports nothing: expected <0>, got <1> |
| `CollectionView_EnterNone` | windows | between-passes | 2026-12-07 20:59 | [47917697653#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47917697653/attempts/1) | 146972021492 | `dacab8f1b` | `maui/phase-04g-windows` | [controls] | entering None reports nothing: expected <0>, got <1> |
| `CollectionView_EnterNone` | windows | between-passes | 2026-12-07 20:59 | [47917697653#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47917697653/attempts/1) | 146972021492 | `dacab8f1b` | `maui/phase-04g-windows` | [direct] | entering None reports nothing: expected <0>, got <1> |
| `CollectionView_EnterNone` | windows | between-passes | 2026-12-07 21:21 | [47921902972#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47921902972/attempts/1) | 146986861094 | `036622d40` | `maui/phase-04g-windows` | [controls] | entering None reports nothing: expected <0>, got <1> |
| `CollectionView_EnterNone` | windows | between-passes | 2026-12-07 21:21 | [47921902972#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47921902972/attempts/1) | 146986861094 | `036622d40` | `maui/phase-04g-windows` | [direct] | entering None reports nothing: expected <0>, got <1> |
| `CollectionView_OverlappingSelection_Programmatic` | windows | between-passes | 2026-12-07 19:38 | [47901715070#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47901715070/attempts/1) | 146916138623 | `a009d01f8` | `maui/phase-04g-windows` | [controls] | programmatic writes report nothing: expected <0>, got <1> |
| `CollectionView_OverlappingSelection_Programmatic` | windows | between-passes | 2026-12-07 19:38 | [47901715070#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47901715070/attempts/1) | 146916138623 | `a009d01f8` | `maui/phase-04g-windows` | [direct] | programmatic writes report nothing: expected <0>, got <1> |
| `CollectionView_OverlappingSelection_Programmatic` | windows | between-passes | 2026-12-07 20:29 | [47911975410#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47911975410/attempts/1) | 146951611409 | `f6113bf5c` | `maui/phase-04g-windows` | [controls] | programmatic writes report nothing: expected <0>, got <1> |
| `CollectionView_OverlappingSelection_Programmatic` | windows | between-passes | 2026-12-07 20:29 | [47911975410#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47911975410/attempts/1) | 146951611409 | `f6113bf5c` | `maui/phase-04g-windows` | [direct] | programmatic writes report nothing: expected <0>, got <1> |
| `CollectionView_OverlappingSelection_Programmatic` | windows | between-passes | 2026-12-07 20:59 | [47917697653#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47917697653/attempts/1) | 146972021492 | `dacab8f1b` | `maui/phase-04g-windows` | [controls] | programmatic writes report nothing: expected <0>, got <1> |
| `CollectionView_OverlappingSelection_Programmatic` | windows | between-passes | 2026-12-07 20:59 | [47917697653#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47917697653/attempts/1) | 146972021492 | `dacab8f1b` | `maui/phase-04g-windows` | [direct] | programmatic writes report nothing: expected <0>, got <1> |
| `CollectionView_OverlappingSelection_Programmatic` | windows | between-passes | 2026-12-07 21:21 | [47921902972#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47921902972/attempts/1) | 146986861094 | `036622d40` | `maui/phase-04g-windows` | [controls] | programmatic writes report nothing: expected <0>, got <1> |
| `CollectionView_OverlappingSelection_Programmatic` | windows | between-passes | 2026-12-07 21:21 | [47921902972#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47921902972/attempts/1) | 146986861094 | `036622d40` | `maui/phase-04g-windows` | [direct] | programmatic writes report nothing: expected <0>, got <1> |
| `CarouselView_RefScrollTo` | ios | rerun | 2026-12-09 01:05 | [48201596558#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48201596558/attempts/1) | 147955375319 | `922985c16` | `maui/phase-04fg-merge` | [controls] | the ref command is reported once: expected <3>, got <> |
| `CarouselView_RefScrollTo` | ios | same-sha | 2026-12-09 02:43 | [48204115722#2](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48204115722/attempts/2) | 147997106207 | `c6d1bdba3` | `maui/phase-04g-windows` | [controls] | the ref command is reported once: expected <3>, got <> |
| `CarouselView_RefScrollTo` | ios | same-signature | 2026-12-09 04:02 | [48225440081#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48225440081/attempts/1) | 148035869181 | `dc2b53680` | `maui/phase-04fg-merge` | [controls] | the ref command is reported once: expected <3>, got <> |
| `CarouselView_Fallback_NoPort` | windows | between-passes | 2026-12-07 23:44 | [47947189430#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47947189430/attempts/1) | 147075621947 | `3e46c2589` | `maui/phase-04g-windows` | [controls] | timed out after 10000 ms waiting for the declared position shown natively |
| `CarouselView_Fallback_NoPort` | windows | same-signature | 2026-12-08 03:15 | [47977301207#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47977301207/attempts/1) | 147177752381 | `153ea02bd` | `maui/phase-04g-windows` | [controls] | timed out after 5000 ms waiting for the accepted change shown and declared |
| `CarouselView_Fallback_NoPort` | windows | same-sha | 2026-12-08 03:46 | [47981482987#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47981482987/attempts/1) | 147191574263 | `2e7c4ec8e` | `maui/phase-04g-windows` | [controls] | timed out after 5000 ms waiting for the accepted change shown and declared |
| `Animate_Channels` | windows | between-passes | 2026-12-07 21:21 | [47921902972#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47921902972/attempts/1) | 146986861094 | `036622d40` | `maui/phase-04g-windows` | [direct] | Rotation: the end value: expected 90 ± 0.5, got 78.12 |
| `Animate_Channels` | windows | between-passes | 2026-12-07 21:39 | [47925426992#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47925426992/attempts/1) | 146999379906 | `f8c883cce` | `maui/phase-04g-windows` | [direct] | TranslationX: the end value: expected 80 ± 1.001, got 64.48 |
| `Animate_Channels` | windows | between-passes | 2026-12-08 01:58 | [47967025264#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47967025264/attempts/1) | 147143315276 | `c7353260a` | `maui/phase-04g-windows` | [controls] | TranslationX: only 4 presentation changes: it didn't animate |
| `NavigationStack_UnmountedStacksBuriedModal_IsDismissedWhenUncovered` | windows | between-passes | 2026-12-07 20:29 | [47911975410#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47911975410/attempts/1) | 146951611409 | `f6113bf5c` | `maui/phase-04g-windows` | — | timed out after 5000 ms waiting for the TabbedPage to load |
| `NavigationStack_UnmountedStacksBuriedModal_IsDismissedWhenUncovered` | windows | between-passes | 2026-12-07 20:59 | [47917697653#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47917697653/attempts/1) | 146972021492 | `dacab8f1b` | `maui/phase-04g-windows` | — | timed out after 5000 ms waiting for the TabbedPage to load |
| `NavigationStack_UnmountedStacksBuriedModal_IsDismissedWhenUncovered` | windows | between-passes | 2026-12-07 21:21 | [47921902972#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47921902972/attempts/1) | 146986861094 | `036622d40` | `maui/phase-04g-windows` | — | timed out after 5000 ms waiting for the TabbedPage to load |
| `Animation_CellsReuse` | maccatalyst | rerun | 2026-12-09 07:06 | [48248912659#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48248912659/attempts/1) | 148114921908 | `d8d2c4c35` | `maui/phase-04f2-interop2` | [controls] | [ReuseItemTrees] a tween survived a retirement or rebind: item 98 0.3 |
| `Animation_CellsReuse` | maccatalyst | same-mechanism | 2026-12-09 11:43 | [48293481340#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48293481340/attempts/1) | 148266994006 | `4a8a9e69c` | `maui/phase-04g2-desktop` | [direct] | [ReuseItemTrees] a tween survived a retirement or rebind: item 98 0.3 |
| `CarouselView_RefScrollTo` | maccatalyst | same-signature | 2026-11-28 04:58 | [46109960641#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/46109960641/attempts/1) | 140871079400 | `1a8d88c6b` | `maui/phase-04c4-carousel` | [controls] | the ref command is reported once: expected <3>, got <> |
| `CarouselView_RefScrollTo` | maccatalyst | same-sha | 2026-12-09 02:06 | [48201596558#2](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48201596558/attempts/2) | 147984868692 | `922985c16` | `maui/phase-04fg-merge` | [controls] | the ref command is reported once: expected <3>, got <> |
| `Dialogs_OnAModalOpenedAfterAnEarlierDialog_IsShownOnItPromptly` | ios | between-passes | 2026-11-26 03:39 | [45750281834#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45750281834/attempts/1) | 139676130297 | `49875454b` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the native dialog to be shown |
| `Dialogs_OnAModalOpenedAfterAnEarlierDialog_IsShownOnItPromptly` | ios | between-passes | 2026-11-26 03:56 | [45752002280#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45752002280/attempts/1) | 139681915567 | `2876f6b31` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the native dialog to be shown |
| `Dialogs_RequestedDuringANavigation_WaitForIt` | ios | between-passes | 2026-11-26 03:39 | [45750281834#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45750281834/attempts/1) | 139676130297 | `49875454b` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the native dialog to be shown |
| `Dialogs_RequestedDuringANavigation_WaitForIt` | ios | between-passes | 2026-11-26 03:56 | [45752002280#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45752002280/attempts/1) | 139681915567 | `2876f6b31` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the native dialog to be shown |
| `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | ios | between-passes | 2026-11-26 03:39 | [45750281834#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45750281834/attempts/1) | 139676130297 | `49875454b` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the native dialog to be shown |
| `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | ios | between-passes | 2026-11-26 03:56 | [45752002280#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45752002280/attempts/1) | 139681915567 | `2876f6b31` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the native dialog to be shown |
| `Dialogs_TwoQueued_AreNeverShownAtOnce` | ios | between-passes | 2026-11-26 03:39 | [45750281834#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45750281834/attempts/1) | 139676130297 | `49875454b` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the second dialog to be shown |
| `Dialogs_TwoQueued_AreNeverShownAtOnce` | ios | between-passes | 2026-11-26 03:56 | [45752002280#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45752002280/attempts/1) | 139681915567 | `2876f6b31` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the second dialog to be shown |
| `Transition_EnterExit` | ios | same-mechanism | 2026-12-07 19:33 | [47900702881#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47900702881/attempts/1) | 146913721968 | `81751186f` | `maui/phase-04g-windows` | [controls] | VStack: the exit is playing at 250 ms (opacity 0) |
| `Transition_EnterExit` | ios | between-passes | 2026-12-08 19:09 | [48137767956#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48137767956/attempts/1) | 147730797208 | `122b2694a` | `maui/phase-04g-windows` | [controls] | Grid: the exit is playing at 250 ms (opacity NaN) |
| `Transition_EnterExit` | ios | between-passes | 2026-12-08 19:09 | [48137767956#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48137767956/attempts/1) | 147730797208 | `122b2694a` | `maui/phase-04g-windows` | [direct] | VStack: the exit is playing at 250 ms (opacity NaN) |
| `Characterize_Win_W9_TabOrder` | windows | between-passes | 2026-12-08 13:11 | [48067425522#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48067425522/attempts/1) | 147480994818 | `dd176b7be` | `maui/phase-04g-windows` | — | programmatic keyboard focus took (positive control for the traversal) |
| `Characterize_Win_W9_TabOrder` | windows | between-passes | 2026-12-08 20:49 | [48158181197#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48158181197/attempts/1) | 147803190645 | `7dd7c0828` | `maui/phase-04g-windows` | — | programmatic keyboard focus took (positive control for the traversal) |
| `CollectionView_OverlappingSelection_User` | windows | between-passes | 2026-12-07 20:59 | [47917697653#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47917697653/attempts/1) | 146972021492 | `dacab8f1b` | `maui/phase-04g-windows` | [direct] | exactly the user's selection, and no report from the repair: expected <b>, got <> |
| `CollectionView_OverlappingSelection_User` | windows | between-passes | 2026-12-07 21:21 | [47921902972#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47921902972/attempts/1) | 146986861094 | `036622d40` | `maui/phase-04g-windows` | [direct] | exactly the user's selection, and no report from the repair: expected <b>, got <> |
| `SwipeView_OpenCloseThroughARef` | windows | between-passes | 2026-12-08 01:08 | [47960046367#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47960046367/attempts/1) | 147119774422 | `81e3e0ecf` | `maui/phase-04g-windows` | [controls] | timed out after 5000 ms waiting for it to close again |
| `SwipeView_OpenCloseThroughARef` | windows | between-passes | 2026-12-08 04:57 | [47990427960#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47990427960/attempts/1) | 147221086242 | `163ad5b2b` | `maui/phase-04g-windows` | [controls] | timed out after 5000 ms waiting for it to close again |
| `Gate_CarouselView_RestDetection` | ios | rerun | 2026-12-06 03:11 | [47601976206#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47601976206/attempts/1) | 145932017987 | `d9f7ef0d3` | `maui/phase-04e-desktop` | — | the animation passed through several distinct offsets before landing (1; positive witness: it moved frame by frame) |
| `NavigationStack_TwoStacks_ShareTheWindowsModalStack` | ios | rerun | 2026-11-25 00:01 | [45514660132#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45514660132/attempts/1) | 138871186266 | `d3514dce0` | `maui/phase-03a-rehost` | — | timed out after 5000 ms waiting for the second stack to load |
| `ScrollView_ScrollToAnElement_Superseded` | ios | same-sha | 2026-12-09 02:43 | [48204115722#2](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48204115722/attempts/2) | 147997106207 | `c6d1bdba3` | `maui/phase-04g-windows` | [direct] | the superseded scroll's result: expected <False>, got <True> |
| `Animation_ThemeMidTween` | windows | same-sha | 2026-12-08 22:46 | [48179867631#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48179867631/attempts/1) | 147879626056 | `6780cc5f1` | `maui/phase-04fg-merge` | [direct] | the themed opacity didn't animate under its host's configuration (2 mid-way frames) |
| `Entry_InputBeforeRender` | windows | same-sha | 2026-12-08 23:24 | [48186361657#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48186361657/attempts/1) | 147902333266 | `aa2f14053` | `maui/phase-04fg-merge` | [direct] | each real keystroke reported once and answered: [laterab], field 'LATERAB' |
| `Flow_Layouts` | windows | same-sha | 2026-12-08 05:39 | [47995951862#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47995951862/attempts/1) | 147239222448 | `6cbed8a5c` | `maui/phase-04g-windows` | [controls] | a flip to RTL equals a fresh RTL mount: |
| `Flow_Walk` | windows | same-sha | 2026-12-08 20:06 | [48149914995#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48149914995/attempts/1) | 147773940550 | `f90afc717` | `maui/phase-04g-windows` | [controls] | every realized cell takes the clear: every on-screen row reads left, and there is one: right ×10 |
| `Shell_FlyoutBehaviors_DeclaredOpen` | windows | same-sha | 2026-12-09 09:50 | [48274854504#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48274854504/attempts/1) | 148201848544 | `dc0549d99` | `maui/phase-04g2-desktop` | [direct] | Locked to Flyout: settled as expected (no (x -320, hit nothing), presented True, reports []) |
| `Animate_RenderMidTween` | ios | between-passes | 2026-12-08 19:09 | [48137767956#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48137767956/attempts/1) | 147730797208 | `122b2694a` | `maui/phase-04g-windows` | [controls] | the tween kept moving after the renders |
| `Border_Geometry` | ios | between-passes | 2026-12-03 18:37 | [47175880918#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47175880918/attempts/1) | 144501463409 | `911b424fe` | `maui/phase-04d3-a11y` | [controls] | timed out after 30 s |
| `CollectionView_SelectionInItems_Recycling` | ios | between-passes | 2026-12-03 18:37 | [47175880918#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47175880918/attempts/1) | 144501463409 | `911b424fe` | `maui/phase-04d3-a11y` | [direct] | a cell instance showed two different items (identity witness) |
| `WebView_CommandsThroughARef` | ios | between-passes | 2026-11-27 19:31 | [46057280688#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/46057280688/attempts/1) | 140702720925 | `1d40396a1` | `maui/phase-04c3c-audit` | — | timed out after 10000 ms waiting for page 1 to load; events: [+0 ms show page 1 (web view page 3 in this process); +46 ms web view loaded] |
| `WebView_Navigations_AreAttemptedAndCompleted` | ios | between-passes | 2026-11-26 11:29 | [45810998151#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45810998151/attempts/1) | 139878924566 | `726568590` | `maui/phase-04c-controls` | — | timed out after 10000 ms waiting for page 1 to load |
| `Echo_InputAfterUnmount_IsNotReported` | windows | between-passes | 2026-12-07 19:38 | [47901715070#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47901715070/attempts/1) | 146916138623 | `a009d01f8` | `maui/phase-04g-windows` | [direct] | input while mounted: expected <entry before>, got <entry before, entry a> |
| `Geometry_Presented` | windows | between-passes | 2026-12-07 22:04 | [47929952373#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47929952373/attempts/1) | 147015405034 | `3b1391a1e` | `maui/phase-04g-windows` | [controls] | the tween ends at its target: expected 100 ± 1, got 69.67 |
| `Inclusion_Readback_Interaction` | windows | between-passes | 2026-12-08 02:35 | [47972041203#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47972041203/attempts/1) | 147160243545 | `a38e9887f` | `maui/phase-04g-windows` | [controls] | 2 final states differ from a fresh mount: |
| `Theme_SameFrame` | windows | between-passes | 2026-12-08 01:58 | [47967025264#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47967025264/attempts/1) | 147143315276 | `c7353260a` | `maui/phase-04g-windows` | [controls] | Reactor's frame equals MAUI's: expected <0>, got <1> |
