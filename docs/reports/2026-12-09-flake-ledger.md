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
  | Mac Catalyst job stall | Mac Catalyst | 7 CI jobs killed at the suite limit (and 1 diagnostic job) | MAUI's list cells can't be marshaled once their peer is collected; Reactor's content still in such a cell is laid out, and the exception spins in AppKit's commit observer | MAUI defect, mitigated in Reactor (section 4) |

- **No Reactor product bug** was behind the three fixture flakes. The stall's mitigation is the one product change: Apple lists hold their cells' native cells while mounted, and take their content out of the cells at the unmount. On each failing view, the product state was right: the model layer, the virtual view, the refs and the ghost's lifetime. In each case, the instrument or the premise was wrong.
- **Open:** `ScrollView_ScrollToAnElement_Superseded` (iOS, 2 of 59), `MenuBar_RetainedTokens_Windows [direct]`'s residual failure (1 of 67), `Echo_CoercedWrites_ShowTheCoercedValue_AndReportNothing [controls]` (Windows, 1 in about 80 runs; it needs the full suite, and a failure now prints its trace). See "Not resolved".
- **Fixed after the review round:** `Dialogs_Prompt_ReportsTheTextTyped` (iOS, 2 timeouts), root-caused to the process's first software keyboard and fixed in the test app (section 5).
- **Round 2 (2026-12-13, `maui/flake-fixes-2`):** `Interaction_Pinch_Values [direct]` on Windows (37 of 101 runs on #35) root-caused to injected contacts lifted by a UI-thread or collection stall mid-pinch, fixed in the test driver; an Android product bug (a direct entry's keyboard change could erase the user's text) fixed with a deterministic check; the iOS host gesture driver's replay of a previous run fixed with a positive control; four Windows timings. The iOS stack overflow in `Class.Lookup` is open (not replay-only). See "Round 2".
- **Round 3 (2027-01-01, `maui/flake-fixes-3`):** the Windows default suite's "one different fixture per run" is blocking gen2 collections of 300–900 ms. Touch gestures now come from a separate injector process, so a collection can't lift a contact (control and mutant; no driver premise failure in 24 full runs, 7 in the 27 before; 17 of 24 green, against 14 of 27). The remaining failures are collections in an oracle window, and their length grows with a native-held leak of every Reactor carousel on Windows, identified but not fixed. On Mac Catalyst, the nested-list hang had two causes, both a commit laying out a removed native whose managed objects were collected. Both are fixed in Reactor, each with a mutant: 0 of 90 against 7 of 30 and 30 of 30 for the items view, and 0 of 30 against 15 of 15 for the host. The test host now crashes instead of hanging on such an exception. See "Round 3".
- **Recorded, not fixed here:** `WrapperCommand_CommandRemovedClearsMetadata` (a known upstream WinUI selftest flake, 3 occurrences), `Characterize_StreamImage_LoadCount` (iOS, 2 in about 205 jobs; a slow off-thread decode, recommended for on-demand), and the macOS build job's long silent link and trim steps (7 jobs hit the limit; the limit is now 150 minutes and the step prints a heartbeat and keeps its binary log). See "Failures that aren't fixture flakes" and "PR #33's CI at f6dd2c5b7".

## Sources and method

- **Runs.** The ledger covers every run of `maui.yml`, from 2026-11-23 to 2026-12-09 (166 runs, 176 attempts). It also covers every run of `maui-windows.yml`, from 2026-12-07 to 2026-12-09 (271 runs). That window is that workflow's whole history. All branches and all attempts are included. Jobs come from `actions/runs/<id>/attempts/<n>/jobs`.
- **After the data cut.** Five later failures that bear on open items (`MenuBar_RetainedTokens_Windows`, `ScrollView_ScrollToAnElement_Superseded`, `Echo_CoercedWrites_ShowTheCoercedValue_AndReportNothing`, and twice `Dialogs_Prompt_ReportsTheTextTyped`) were added by hand from their job logs. For their fixtures, "passes since" isn't counted.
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

Since the fix, the old failure appeared 3 more times, all on branches that don't yet include eb9d19343: #32's `maui/phase-04g2-desktop` (jobs 149536337968 and 149600216948) and #31's `maui/phase-04f2-interop2` (job 149728793949).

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

- Headless: `ReleasedCellContentTests` (both registries): the unmount releases every realized cell, the header and the footer, each before its own tree unmounts, and the empty view only from its wrapper. A cell bound after the unmount is released.
- Device: `CollectionView_Released_ContentLeavesItsCells` (both registries). While mounted, it collects for 10 turns and walks up from every registered cell. After the unmount, it holds the cells' content, collects until every cell's peer is gone (the premise, checked), and walks up in each collection's turn.
- Mutation checks on `maui/diag-flakes`:
  - `CellContent.Release` taking nothing out (a496a2a5d): every Reactor execution of the fixture red, 8 of 8 (Mac Catalyst 6, iOS 2), on its own oracle ("no walk up from a released list's content reaches a cell that can't be marshaled": a header's `VerticalSupplementaryView2`).
  - `ItemsHost.Hold` removed (254e554e8): red in 17 of 20 executions on Mac Catalyst and 2 of 2 on iOS ("no walk up from a mounted list's cell …": `TemplatedCell2`, 3–19 failed walks per red execution). The 3 green ones are runs where the platform kept every cell it let go of alive through the walk.
  - Headless: `ReleasedCellContentTests` red without the unmount's release, with a slot released after its tree unmounted, with the empty view released as if it were in a cell, and without the late cell's release (each: 2 of 4 tests red).

**Verification.** Baseline: the 7 CI stalls (and the diagnostic one) in the table above, and the merge agent's full local runs at `a9fa7e77`/`be6df88d`, which hung in 2–3 of 3. With the fix:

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

**The review round** (PR #33 review: H1, M1–M9, L1–L5; commits 91b535fcf, de88a932a, 42ac150e9, adb420c2f):

- **H1, the release never leaves its own list.** The first version walked up from the content without a bound, so it could match an outer list's cell and blank that row. That happens to an inner list's empty view, which sits in its own collection view, not in a cell. `NativeCell.Find` now stops at a collection view and at four levels. The empty view is released as not being in a cell. `CollectionView_Nested_InnerListsLeaveTheOuterRows` (a list of rows that each hold an inner list, even rows with items and a header, odd rows empty) removes the inner lists, then recycles the outer cells, and counts outer rows whose cell holds nothing. With both guards removed (the previous code), it is red in 6 of 6 executions (2–4 of 4 visible rows blank). Either guard alone leaves no blank row: the bound without the empty view's exception, and the exception without the bound (3 executions per registry each). The `[direct]` hangs in those runs were the pre-existing hang below.
- **A second, pre-existing hang in nested lists.** The same fixture's `[direct]` copy hung in 6 of 6 executions on #30's code (before any of this PR's list changes). The marshal failure was on `GeneralWrapperView`: MAUI's `ItemsViewController2.Dispose` disposes the empty view's wrapper while it can still be in the hierarchy, and Reactor's empty-view content inside it is laid out. The empty view's own view now leaves that wrapper at the list's unmount, while the wrapper's peer is alive. Without that step, the fixture hangs in 4 of 4 executions. A header's or footer's root likewise leaves MAUI's wrapper before the wrapper leaves its cell.
- **M1, M3.** A cell is held before its template runs, so a throwing template or a retired item is held too. It is held once (the peer is kept on the `ReactorCell`), and the hold is cleared at the unmount. A cell bound after the unmount is released at once.
- **M2, deferred.** A sweep that let go of cells the platform had let go of while the list stayed mounted was built and mutation-checked: without it, 12–20 cells were held by the list alone after the churn, in 10 of 10 executions. But unmounting an evicted cell's tree in a detached subtree hit MAUI teardown failures in nested lists (a `NullReferenceException` in `StructuredItemsViewController2.InvalidateLayoutIfItemsMeasureChanged` with its items view gone, and a `LayoutView` marshal), in 3 of 6 executions. So eviction is not in this PR. The bound is the one the list already had: it kept every cell it registered, and that cell's tree, until its unmount. The hold adds the cell around each. The README says so. The fixture's positive control counts the cells only the list's hold keeps: 7–22 per execution.
- **M4, L1, L4** (`run.sh`). At the suite limit, the supervisor now also ends `open`, and it finds the app by its executable's path when the log has no pid yet. The fixture-start line is parsed anchored to the runner's format, with numbers only, and the kills can't trip `errexit`. `Diag_Supervisor_Hang` (on demand, the hang path's positive control) is reported `not ok 1`, hangs 1, `exit=1`, 24 s after its start with `REACTOR_HANG_GRACE=10`.
- **M5, L2.** The mounted walk's positive control is above. After the unmount, every held content is checked to have left its cell before the GC walk.
- **M6.** The headless test now records, at each release, whether that view's own tree has unmounted (a cleanup probe per item, header, footer and empty view). Red with `SlotRoot.Unmount`'s release moved after the unmount, with the empty view released as if it were in a cell, with the late cell's release removed, and with `UnmountAll`'s release removed.
- **M9.** A header's or footer's supplementary cell isn't held while the list is mounted. Only cells that hold items are. The claim above is about those.
- **L3.** `Transition_EnterExit` also reads each exit past its middle (opacity at most 0.5): the siblings' frames, the children and the cleanup. An exit that interrupts the enter isn't covered yet.
- **Focused verification** (local, Mac Catalyst, `BENCH_EXCLUSIVE`): `CollectionView_Released_*`, `CollectionView_Nested_*`, `Lifecycle_RTL` and `Flow_Walk` ×5 in one process: 35 of 35, 0 marshal errors, 0 hangs. Full runs at adb420c2f, all with 0 marshal errors and 0 hangs:
  - Mac Catalyst, local (`BENCH_EXCLUSIVE`): 3 runs, 360/61/0 each.
  - Mac Catalyst, CI: PR run 48721231579 and run 48721261141's second copy, 361/60/0 each.
  - iPhone, local: 351/70/0. iOS, CI (PR run 48721231579): 351/70/0.
  - The nested-list fixture, local: 3 runs on the iPhone and 3 on the iPad, 2/2 each.
  - **One different hang, once.** Run 48721261141's first copy (job 149768177257, the same code plus the dispatch inputs) hung in `Inclusion_Readback [direct]` with no marshaled exception. The main thread was in Core Animation's commit, waiting on the window server for a fence (`_NSCGSTransactionGetEntanglingHandle` → `+[CAFenceHandle newFenceFromDefaultServer]` → `mach_msg`, in 1,585 of 1,585 samples). The runner was slow throughout: `Inclusion_Readback [controls]` took 99 s, and the suite reached fixture 392 only at the 70-minute limit. The supervisor caught it, sampled it and restarted at the next fixture, and the suite limit then ended the run. This is the hosted runner's window server, not the list-cell mechanism, and it hasn't been seen in any other run. It is recorded as a single occurrence.

The test app still sets nothing on `ObjCRuntime.Runtime.MarshalManagedException` beyond logging, so if this mechanism appears elsewhere, the supervisor reports it in minutes with the exception.

### 5. `Dialogs_Prompt_ReportsTheTextTyped` (iOS, "timed out after 30 s", 2 jobs)

Two iOS CI timeouts at the fixture's 30 s limit: run 48653774391 attempt 2 (job 149600216948, #32) and run 48703674658 attempt 1 (job 149709331970, #31, a docs-only head whose code passed at ce9cc16a). No step reported anything, because each step's wait is bounded at 10 s with its own message, and the 30 s limit fired first.

**The fixture is slow only on the iOS simulator, and only inside the full suite.** Across 308 CI runs it took 7.5 s at the median on iOS, 13.9 s at p90 and up to 29.6 s; on Mac Catalyst 2.6 s, and on Windows 1.0 s. Isolated on the CI simulator (30 runs, step timings), it took at most 6 s.

**Mechanism** (step timings and keyboard notifications, two full iOS suites on `maui/diag-flakes`, runs 48718106801 and 48724825340). The first prompt is the first time the app shows the software keyboard: the alert's text field becomes first responder. That first bring-up costs seconds, partly on the main thread:
- "keyboard will show" came 2.8–6.8 s after the prompt was requested, and "did show" at about 9.2 s;
- the alert wasn't ready until 3.0–8.0 s;
- setting the text field's text took up to 5.7 s;
- the first prompt took 9.2–10.2 s in all.

The second prompt in the same fixture, with the keyboard warm, was ready in 0.6 s, its text set in 55–66 ms, and it took 1.2 s in all. Under a loaded runner, the first bring-up stretches past the fixture's whole budget. No fixture before it focuses a text input: the entry fixtures set text without focus.

**Fix** (9e934d191, a premise fix in the test app). Before the first fixture, the iOS runner focuses an off-screen text field, waits for the keyboard to show (30 s at most; none shows with a hardware keyboard), writes the field's text, and hides the keyboard. It reports the timings as a TAP comment (`# keyboard warm-up: …`). The fixture, its oracle and its 30 s limit are unchanged.

**Verification.** Full iOS suites on CI, all 351 passed, 70 skipped, 0 failed. "Without" is the mutant: the same diagnostics branch with the warm-up call removed (`maui/diag-flakes`, d6dd69bad).

| | With the warm-up (20 suites: runs 48747158181 and 48747228275, 10 and 9 copies, and PR run 48747140126) | Without it (6 suites, run 48747178611) | Before the fix, CI history (86 suites) |
|---|---|---|---|
| The fixture's duration, min / p50 / max | 2.8 / 3.9 / 7.1 s (p90 6.4 s) | 6.6 / 8.6 / 9.7 s | p50 7.5 s, p90 13.9 s, max 29.6 s, 2 timeouts at 30 s |
| First prompt ready, min / p50 / max | 0.6 / 1.1 / 3.2 s | 2.0 / 3.2 / 4.7 s | — |
| First prompt answered and gone | 1.1 / 2.0 / 4.7 s | 4.7 / 6.6 / 7.0 s | — |
| Setting the first prompt's text | 32 / 94–210 / 754 ms | 1.5 / 2.1 / 2.2 s | up to 5.7 s (the diagnosis runs) |
| The keyboard's "did show" after the request | 1.1 / 2.0 / 4.7 s | 4.7 / 6.0 / 7.1 s | — |

The warm-up itself took 1.3–2.8 s to show the keyboard (p50 2.2 s) and 0.4–2.4 s to write the field's text, once at launch, outside any fixture's limit. The second prompt's timings didn't change. The diagnostics rows come from step timings on `maui/diag-flakes` (`DIAG-DLG`); the PR run has none. Without the warm-up, the first prompt's timing goes back to the pre-fix distribution. Six mutant suites didn't reach the history's tail (13.9–29.6 s).

## Ranked ledger

| # | Fixture | Platform | Count | Confirmed (rerun/same SHA) | First → last | Passes since (fails) | Failure message (most common) | Status | Root cause |
|---|---|---|---|---|---|---|---|---|---|
| 1 | `Transition_TornDown` | windows | 18 | 3 | 12-07 → 12-08 | 107 (0) | tween: the native wasn't collected after the unmount | resolved (not applicable) | GC-based oracle: Reactor's views weren't collected on Windows after earlier fixtures with real input (W40/W43). Marked not-applicable on Windows in the skip inventory (6d7e0a3e7). |
| 2 | `CollectionView_RefsInItemComponents_FollowTheirCells` | ios | 14 | 1 | 11-26 → 12-09 | 0 (0) | at least one cell was recycled for another item | **fixed here** (eb9d19343) | Fixture premise. Four non-animated jumps don't always make UIKit recycle: a failing run keeps every cell realized (87 trees in 87 cells). Plain MAUI's list recycles nothing under the same jumps (iOS: 0 of 68 runs). The fixture now steps back less than a screen at a time until a cell is recycled. |
| 3 | `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | windows | 11 | 0 | 12-07 → 12-07 | 115 (0) | timed out after 10000 ms waiting for the page pushed back (home,detail) | resolved during 4g-1 bring-up | Windows: a refused pop pushed the page back before the page had unloaded. Fixed in ac0a55dc4 (WN2). |
| 4 | `MenuBar_RetainedTokens_Windows` | windows | 9 | 5 | 12-07 → 12-09 | after the data cut | a's accelerator by SendInput fires once: SendInput Ctrl+K: inserted 4 of 4 (error 0); clicks [] | resolved, then 1 residual (open) | Fixed in 70528e86e (the accelerator invoked through a constructed peer after a GC). One residual failure since, at another step (gate run 48336812069): see "Not resolved". |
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
| 15 | `ScrollView_ScrollToAnElement_Superseded` | ios | 2 | 2 | 12-09 → 12-09 | after the data cut | the superseded scroll's result: expected <False>, got <True> | open | Not the late delay: be6df88d2 recorded the first scroll still in flight in the failing runs. See "Not resolved". |
| 16 | `Animation_CellsReuse` | maccatalyst | 2 | 1 | 12-09 → 12-09 | 0 (0) | [ReuseItemTrees] a tween survived a retirement or rebind: item 98 0.3 | **fixed here** (a60761828) | Instrument timing. The list rebinds a cell, prefetched in an idle turn, in the read's own turn. The presentation layer only follows the model after Core Animation commits that turn, so it still shows the previous item's 0.3 while the model is 1. Once in view, the cell presents 1. The fixture now reads after a turn with no rebinds. |
| 17 | `CarouselView_RefScrollTo` | maccatalyst | 2 | 1 | 11-28 → 12-09 | 12 (0) | the ref command is reported once: expected <3>, got <> | resolved | Fixed in 2744545d6. |
| 18 | `Dialogs_Prompt_ReportsTheTextTyped` | ios | 2 | 1 | 12-10 → 12-11 | after the data cut | timed out after 30 s | **fixed here** (9e934d191) | The process's first software keyboard (6–9 s, partly on the main thread) landed in the fixture's first prompt; the test app now brings it up once at launch. Section 5. |
| 19 | `Characterize_Win_W9_TabOrder` | windows | 2 | 0 | 12-08 → 12-08 | 23 (0) | programmatic keyboard focus took (positive control for the traversal) | on-demand characterization | Programmatic focus positive control on 12-08 during PR #29's SYSTEM-mode restructure (a452194fd..ccb70123a). This is not part of the default suite. |
| 20 | `CollectionView_OverlappingSelection_User` | windows | 2 | 0 | 12-07 → 12-07 | 119 (0) | exactly the user's selection, and no report from the repair: expected <b>, got <> | resolved during 4g-1 bring-up | Same as CollectionView_EnterNone. |
| 21 | `Dialogs_OnAModalOpenedAfterAnEarlierDialog_IsShownOnItPromptly` | ios | 2 | 0 | 11-26 → 11-26 | 82 (0) | timed out after 5000 ms waiting for the native dialog to be shown | resolved (product fix during 4b-3) | Fixed in c1c2c9210, 16ee594aa and d5b53b715: the queue now holds its own alert strongly and settles which alert it is right after presentation. |
| 22 | `Dialogs_RequestedDuringANavigation_WaitForIt` | ios | 2 | 0 | 11-26 → 11-26 | 82 (0) | timed out after 5000 ms waiting for the native dialog to be shown | resolved (product fix during 4b-3) | Same as the row above. |
| 23 | `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | ios | 2 | 0 | 11-26 → 11-26 | 82 (0) | timed out after 5000 ms waiting for the native dialog to be shown | resolved (product fix during 4b-3) | Same as the row above. |
| 24 | `Dialogs_TwoQueued_AreNeverShownAtOnce` | ios | 2 | 0 | 11-26 → 11-26 | 82 (0) | timed out after 5000 ms waiting for the second dialog to be shown | resolved (product fix during 4b-3) | Same as the row above. |
| 25 | `SwipeView_OpenCloseThroughARef` | windows | 2 | 0 | 12-08 → 12-08 | 100 (0) | timed out after 5000 ms waiting for it to close again | resolved | Fixed in a1ea1f83f: the close now waits for the left reveal to rest first, because WinUI ignores a close while it settles. |
| 26 | `Transition_EnterExit` | ios | 2 | 0 | 12-07 → 12-08 | 22 (0) | VStack: the exit is playing at 250 ms (opacity 0) | **fixed here** (32ac9d59f) | Wall-clock read. On the iOS simulator CI a `Task.Delay` continuation usually runs about 100 ms late and sometimes more than 260 ms late, while the UI thread animates on time. The ghost finalized at 513 ms and the read meant for 250 ms found it gone. The exit is now read on the platform's own progress. |
| 27 | `Animation_ThemeMidTween` | windows | 1 | 1 | 12-08 → 12-08 | 67 (0) | the themed opacity didn't animate under its host's configuration (2 mid-way frames) | resolved | Fixed in adcb534d1. |
| 28 | `Echo_CoercedWrites_ShowTheCoercedValue_AndReportNothing` | windows | 1 | 1 | 12-10 → 12-10 | after the data cut | phase 1: the coerced values: expected <… entry 'abc' / 'abc' …>, got <… entry 'abcdef' / 'abcdef' …> | open (trace in the fixture) | Not reproduced in 1,200 focused executions (in-process, 240 fresh processes, gate mode); needs the full suite. A failure now prints its trace. See "Not resolved". |
| 29 | `Entry_InputBeforeRender` | windows | 1 | 1 | 12-08 → 12-08 | 63 (0) | each real keystroke reported once and answered: [laterab], field 'LATERAB' | single | Keystrokes were reported in the wrong order ([laterab]). Hypothesis: a SendInput batch interleaved with a render. Seen once. |
| 30 | `Flow_Layouts` | windows | 1 | 1 | 12-08 → 12-08 | 98 (0) | a flip to RTL equals a fresh RTL mount: | single since bring-up | One same-SHA failure on 12-08 (6cbed8a5c). |
| 31 | `Flow_Walk` | windows | 1 | 1 | 12-08 → 12-08 | 80 (0) | every realized cell takes the clear: every on-screen row reads left, and there is one: right ×10 | single since bring-up | One same-SHA failure on 12-08 (f90afc717). |
| 32 | `Gate_CarouselView_RestDetection` | ios | 1 | 1 | 12-06 → 12-06 | 37 (0) | the animation passed through several distinct offsets before landing (1; positive witness: it moved frame by frame) | single | Saw 1 distinct offset during the animation (CarouselView animation sampling). It has 1 failure in 63 runs. |
| 33 | `NavigationStack_TwoStacks_ShareTheWindowsModalStack` | ios | 1 | 1 | 11-25 → 11-25 | 111 (0) | timed out after 5000 ms waiting for the second stack to load | single | Seen once, on 11-25. |
| 34 | `Shell_FlyoutBehaviors_DeclaredOpen` | windows | 1 | 1 | 12-09 → 12-09 | 16 (0) | Locked to Flyout: settled as expected (no (x -320, hit nothing), presented True, reports []) | single (known) | Locked to Flyout: presented True with an offset of -320, so the pane was still animating out. Hypothesis: the check doesn't wait for WinUI's pane transition to settle. Seen once, on 4g-2. |
| 35 | `Animate_RenderMidTween` | ios | 1 | 0 | 12-08 → 12-08 | 22 (0) | the tween kept moving after the renders | **fixed here** (32ac9d59f) | Same mechanism as Transition_EnterExit on iOS. In the same run, a late delay before the renders let the 1200 ms tween end, so no frame changed afterwards. |
| 36 | `Border_Geometry` | ios | 1 | 0 | 12-03 → 12-03 | 45 (0) | timed out after 30 s | single | Hit the 30 s fixture limit once, on 12-03 (911b424fe), in the same run as CollectionView_SelectionInItems_Recycling. Not seen since. |
| 37 | `CollectionView_SelectionInItems_Recycling` | ios | 1 | 0 | 12-03 → 12-03 | 45 (0) | a cell instance showed two different items (identity witness) | single | Identity witness: one cell showed two items, once on 12-03 (911b424fe), in a slow run. Not seen since. |
| 38 | `Echo_InputAfterUnmount_IsNotReported` | windows | 1 | 0 | 12-07 → 12-07 | 122 (0) | input while mounted: expected <entry before>, got <entry before, entry a> | single, during 4g-1 bring-up | Not seen since. |
| 39 | `Geometry_Presented` | windows | 1 | 0 | 12-07 → 12-07 | 117 (0) | the tween ends at its target: expected 100 ± 1, got 69.67 | single, during 4g-1 bring-up | Not seen since. |
| 40 | `Inclusion_Readback_Interaction` | windows | 1 | 0 | 12-08 → 12-08 | 104 (0) | 2 final states differ from a fresh mount: | single, during 4g-1 bring-up | Not seen since. |
| 41 | `Theme_SameFrame` | windows | 1 | 0 | 12-08 → 12-08 | 105 (0) | Reactor's frame equals MAUI's: expected <0>, got <1> | single, during 4g-1 bring-up | Not seen since. |
| 42 | `WebView_CommandsThroughARef` | ios | 1 | 0 | 11-27 → 11-27 | 64 (0) | timed out after 10000 ms waiting for page 1 to load; events: [+0 ms show page 1 (web view page 3 in this process); +46 ms web view loaded] | resolved | Fixed in 4465b9cbf: every new web view's first page now waits for a WebContent process launch, not only the first. |
| 43 | `WebView_Navigations_AreAttemptedAndCompleted` | ios | 1 | 0 | 11-26 → 11-26 | 75 (0) | timed out after 10000 ms waiting for page 1 to load | resolved | Same as WebView_CommandsThroughARef (4465b9cbf). |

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

- **The suite's time limit.** In 9 jobs, the run was stopped at REACTOR_DEVICE_TEST_TIMEOUT before it finished, and all passed what they ran. iOS job 145660252777 was slow: its fixtures' own durations add up to within a minute of its 1800 s limit. iOS job 145737304728 left 205 s unaccounted, after `Inclusion_DelegateChain [direct]`, and the Windows one wasn't analysed; both may be slow or frozen. a9fa7e775 raised the limit to 4200 s, and sharding is phase 9's. The six Mac Catalyst jobs here were not slow: each froze. Section 4's table lists them with a seventh from after the data cut (148452718811) and one diagnostic job.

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

- **Hosted-runner link stalls (the macOS "Build and test" job).** The job sometimes prints nothing for most of an hour inside `dotnet build Reactor.Maui.slnx -c Release`, then hits its time limit. Every silent stretch is in the build step, after "Optimizing assemblies for size" (ILLink) or right after a project's `->` line, which is where trimming, AOT compilation and native linking run without minimal-verbosity output. Measured over every "Build and test (macOS)" job since 11-23, all attempts (296 jobs; 35 skipped, 162 succeeded):

  | Job | Run#attempt | Branch | Date | Silent (min) | Ended (min) | Last line before the silence |
  |---|---|---|---|---|---|---|
  | 142428700872 | 46585026013#1 | maui/phase-04d-look | 12-01 | 43 | 60, limit | `Reactor.Maui.DeviceTests ->` |
  | 148009351353 | 48217608150#1 | maui/phase-04fg-merge | 12-09 | 41 | 61, limit | Optimizing assemblies for size |
  | 149500547989 | 48643884851#1 | maui/phase-04f2-interop2 | 12-10 | 36 | 61, limit | `Reactor.Maui.Benchmark ->` |
  | 149542326604 | 48643884851#2 | maui/phase-04f2-interop2 | 12-10 | 41 | 61, limit | Optimizing assemblies for size |
  | 150095637404 | 48807789372#2 | maui/flake-fixes (#33) | 12-11 | 67 | 90, limit | `Reactor.Maui ->` (android) |
  | 150110559911 | 48821295883#1 | maui/phase-04g3-carousel | 12-11 | 74 | 90, limit | `Reactor.Maui.DeviceTests ->` (maccatalyst-x64) |
  | 150136827537 | 48828682732#1 | maui/diag-flakes | 12-11 | 77 | 91, limit | Optimizing assemblies for size |

  - **Count:** 7 jobs hit the limit inside a silent build, 4 at the old 60-minute limit and 3 at 90. Four more cancelled jobs (41–54 min) have expired logs and aren't counted; the others between 41 and 54 min were cancelled by a newer push, with silences of 14–30 min.
  - **It is a tail, not (as far as the logs show) a hang.** In the 161 successful jobs with logs, the longest silence is 4–26 min until 12-10 (p50 about 12 min). On 12-11, 5 of 21 successful jobs had silences of 53–58 min and still finished, at 76–82 min. All 3 limit hits at 90 were on 12-11 too, when the fork ran the most concurrent Mac jobs. So the same steps run from 10 to 77+ minutes on the hosted runner, and the logs can't tell a very slow step from a hung one.
  - **What changed (this PR's maui.yml):** the limit is 150 minutes, with a comment citing both runs. The build step now prints a heartbeat every 5 minutes, listing the running linker, trimmer and AOT processes (`illink`, `ld64`, `clang`, `mono-aot-cross`, `ilc`, `r8`/`d8`, `aapt2`, …) with their elapsed times, and passes `-clp:ShowTimestamp` and `-bl`; the binary log is uploaded as `maui-build-binlog` even when the job is cancelled. The next long stretch will show which tool runs and whether its time is growing. Splitting the job stays in phase 9.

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

### PR #33's CI at f6dd2c5b7: three failures outside this PR's code

- **`WrapperCommand_CommandRemovedClearsMetadata` (WinUI selftest, `AOT Selftests (4/4)`, job 150063105859).** "accessKey=, accelerators=1". This is upstream Reactor's WinUI code (`src/Reactor/Core/CommandBindings.cs`, the selftest from afc51647a, #1805), which this PR doesn't touch. The rerun passed (run 48807789434 attempt 2).
  - **On the fork:** 1 failure in 98 completed `AOT Selftests (4/4)` jobs since the shard layout arrived (12-05), every attempt counted.
  - **Upstream** (`microsoft/microsoft-ui-reactor` Actions, every failed selftest job since 12-03): the same message twice on 12-04, in two unrelated Dependabot runs. One was `AOT Selftests (4/4)` (job 145280965864, run 47401474036). The other was `Packaged Selftests (MSIX) (1/3)` (job 145280909099, run 47401458383).
  - So it is a known upstream flake, 3 occurrences in all.
  - **Hypothesis, not investigated:** the empty access key shows `ClearButtonCommandMetadata` ran: it clears the access key and removes the accelerator in the same call. The accelerator stayed, so its `RemoveCommandAccelerator` found no entry in `_commandAccelerators`, a `ConditionalWeakTable` keyed on the control's managed projection. That would be a GC-sensitive miss, which fits a ~1% rate. Not fixed here: upstream code, and not a test premise.
- **`Characterize_StreamImage_LoadCount` (iOS, job 150062920851): "timed out after 5000 ms waiting for the decoded image".** The rerun passed.
  - **History:** iOS only, 2 failures in about 205 completed iOS device jobs since 11-23 (job 145660252777 on 12-05, and this one). Its iOS durations are wide (p50 1.7–2.1 s, p90 4.5–4.9 s, max 13 s), where Mac Catalyst and Windows take about 1.2 s every time.
  - **Partial mechanism:** MAUI's stream image source opens and decodes off the UI thread. Isolated on CI, a decode takes 230–380 ms; one isolated run took 2.25 s while the thread pool grew from 2 to 3 threads, and the suite runs with 2–4 pool threads. Hypothesis (not proven): in the full suite the decode waits for a busy, small thread pool, and the tail occasionally passes 5 s. The fixture now logs when it laid out and decoded, and the pool's state at mount and at the decode, so the next occurrence shows whether the pool was saturated.
  - **Default suite:** it is a plain-MAUI characterization that asserts only that its own instrument works (spec 902 cites it next to `Image_EqualSourceDoesNotReload`, the Reactor fixture, which stays). Recommendation: move it to on-demand, like the other characterizations whose subject isn't Reactor. Not changed here; it's the owner's call.
- **`Build and test (macOS)` (job 150062920347): no log (BlobNotFound).** Attempt 1 was cancelled after 47 min, and GitHub has no log for it. Attempt 2 (job 150095637404) printed nothing for 67 min after `Reactor.Maui` (android) in the Release build, then hit the 90-minute limit; that is the "hosted-runner link stalls" entry above. Attempt 3 passed in 45 min (job 150158184403).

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

## Round 2 (2026-12-13): the Windows pinch, the iOS host driver, the Android entry and four Windows timings

Data: every `maui-windows.yml` and `maui.yml` device job since 12-08, all attempts (`mut/*` and `scratch/*` branches left out): about 670 Windows and 330 Apple device jobs. The fixes are on `maui/flake-fixes-2` (from #33's head `ac4f9d35c`); the diagnostics on `maui/diag-flakes-2` (from #35's head `d00b3b5f5`) and `maui/diag-flakes-2v` (from `maui/flake-fixes-2`), neither for merge.

| Fixture | Platform | Failures | Mechanism | Kind | Fix |
|---|---|---|---|---|---|
| `Interaction_Pinch_Values [direct]` | Windows | 37 of 101 runs on #35 (4g-3) from 12-11; 0 of 86 on 4g-2's code; `Interaction_Pinch_Dynamic` 2 of 101 on #35 | the injected touch contacts were lifted mid-pinch: no frame for about half a second (a blocking gen-2 collection, 433 ms seen, suspending the thread that paced the frames), so the next frame pressed new contacts and the pinch began again | fixture driver premise | `WinTouch.Drag` paces from its own thread, in a no-GC region (3078b8850, c1b9d673d) |
| `Entry_Selection_Characterization_Focused [direct]` | Android (local emulator) | 7 in impl-4g3's runs since 12-12 (the base `fa02bb0f` 2 of 6), 4 of 6 here; 0 in about 50 earlier runs | MAUI's core entry mapping rewrites an unchanged text on a keyboard change; the input method composing the word at the caret then set an empty composition: the user's text erased | **product bug** (Reactor's direct entry on MAUI's core mapping) | `DirectEntryHandler` (859ab8b1c; first as a mapper wrap, 4ad6eb6a9) |
| iOS host gestures replaying a previous run | iOS (local, with `host-gestures.py`) | impl-4f3's round 13 and 15 head runs | the follower read `ios.log` from its start, and `run.sh` removed that log only after its build | harness bug | 710d0e835 |
| `Entry_InputBeforeRender` | Windows | 3 + 2 of about 770 | two real keys taken by the UI thread in one go raise one `TextChanged` (`[laterab]`) | fixture premise | f56c14c7d |
| `Transition_EnterExit` | Windows | 8 + 4 of 648 (all on lines without #33's exit fix) | the enter read at a fixed 800 ms on a loaded runner; F1's parent replaced at a fixed 500 ms | fixture timing | 862da5b0e |
| `Animate_Channels [controls]` | Windows | 4 of 324 | a stall of most of the tween: 3 writes and 2 changes | fixture oracle's observability | 862da5b0e |
| `Flow_Walk` | Windows | 3 no-ink reads, 1 read with no row, 1 stale side, of 646 | a row read before the window repainted it | instrument input | 3d9924bee |
| `Interaction_Pan_Values [direct]` | Windows | 1 of 229 since 12-10 (merge-int1); 12 during 4g-2's development | a first velocity of 4.227 after a 571 ms stall; not reproduced by a late send or a blocked UI thread | open (4g-2's code) | – |
| iOS stack overflow (`_effectiveStatusBarHiddenViewController` recursion) | iOS (local) | 3 crash reports; reproduced 3 of 3 in plain MAUI | an interactive back swipe leaves a disposed MAUI navigation wrapper on the native stack, and it names itself as its status-bar child | plain MAUI, pending upstream approval | – |

### `Interaction_Pinch_Values [direct]` (Windows): contacts lifted mid-pinch

**Every recent failure has the same shape.** The pinch reports `B C… E B C… E`: it ended part-way and began again, so the cumulative scale falls short of the factor (for example "the cumulative Scale 1.27 is within 8% of the pinch's factor 2"). All 37 failures on #35 are `[direct]`, at the suite's position 315, in full suites (default and gate) and the large "selected" sets; never in 4g-2's suites (0 of 86, same runner image `20261207.648`). 4g-3 added about 45 carousel fixtures before it.

**The mechanism, traced** (`maui/diag-flakes-2`: the target's WinUI pointer and manipulation events, each injected frame's time, GC counts):
- Isolated (30 of 30), with the other `Interaction_` fixtures (16 of 16) and with the carousel fixtures (6 of 6) it passed. In a full suite it failed with the CI signature: frames 26 and 27 were **559 ms apart**; at the next frame WinUI released both contacts (`Released#33`, `Released#34`), MAUI completed the pinch, and the frame after pressed new contacts (`Pressed#35`, `Pressed#36`) and a second manipulation began.
- `WinTouch.Drag` fed `InputInjector` from `Task.Delay` continuations on the UI thread. A contact left without a frame for about half a second is lifted by the system.
- **Positive controls, 20 executions each:** the old driver with a 600 ms UI-thread block at 250 ms into each pinch split every pinch (20 of 20 red, `BCEBCE`); a 600 ms gap in the injection itself split every pinch too (20 of 20).
- **The stall in the suite is a collection.** With the frames paced from a thread-pool thread, the full suite passed, but one pinch saw a gen-2 collection with a 433 ms pause and a 398 ms gap between frames: a blocking collection suspends the injecting thread as well.

**The fix (in the test driver, not the oracle).** The frames' points are computed when the gesture starts and injected from a thread-pool thread, each `stepMs` after the one before, inside a no-GC region (64 MB; the collection the region needs runs before the first frame). Its mutants: the old driver under the UI-thread block, 20 of 20 red; a gap in the injection, 20 of 20 red (the fixture still sees a broken pinch).

**Verification.** With the fix, under the same UI-thread block: 20 of 20 pass (`BCE` every pinch). Focused repeats: `Interaction_Pinch` ×30 twice (pacing alone, then with the no-GC region): 180 of 180 (`Pinch_Values [direct]` 60, `[controls]` 60, `Pinch_Dynamic` 60), the largest gap between frames 33 ms. Full #35 suites with the fix: 6, 3 with pacing alone (413 passed, 37 skipped, 0 failed, each; one saw a 424 ms collection during a pinch leave a 382 ms gap, survived) and 3 with the no-GC region (the pinch fixtures passed in all 3, the largest gap 33 ms; two runs failed one fixture each outside these fixes, on #35's code: `Transition_EnterExit [direct]`'s enter, "frames 12, first 0 1 1 1", whose fix below isn't on that branch, and 4g-3's `CarouselView_Reload_Windows [controls]`). Before the fix, 37 of 101 such runs failed the pinch.

### `Entry_Selection_Characterization_Focused [direct]` (Android): a keyboard change erased the user's text

- **Count.** 7 failures in impl-4g3's local Android runs since 12-12 04:56 (the base `fa02bb0f` 2 of 6, the head 1 of 3 reruns), 0 in about 50 earlier runs of the same code paths; reproduced here at `ac4f9d35c`'s line, 4 of 6. Always the keyboard step: "calls [selection 16,0; text ; selection 0,0]".
- **The mechanism**, from a `TextWatcher` with Java stacks on the field: in `[direct]` the keyboard change rewrote the unchanged text (`EditText.setText` from MAUI's core `EntryHandler.MapKeyboard` → `MapText`, which sets the text and the caret at the end unconditionally), and then the input method, through its `InputConnection`, called `setComposingText("")` over the word it was composing: the text was gone. `[controls]` never rewrites: Controls' `Entry` replaces the core text mapping with one that writes only a changed text, so it keeps the caret (12, 0). With Gboard disabled, 1 of 6 still failed; the composing input method's timing decides, which is why the rate moved without a code change.
- **The fix (product).** Direct entries get `DirectEntryHandler` (MAUI's entry handler with its own mapper, after the PR review replaced the first fix, a wrap of `EntryHandler.Mapper`): its text mapping writes only when the field holds another text, on Android. On iOS and Mac Catalyst, UIKit keeps the caret for an equal text: their no-comparison mutant stayed green, 6 of 6 twice. Windows' core mapping compares already. It also covers a keystroke that brings the text to `MaxLength`, which the direct entry maps back for MAUI's truncation: the caret no longer jumps to the end on Android (`Entry_TypingToMaxLength_KeepsTheCaret`; caret (6, 0) on every platform with the handler). The characterization now checks, on Android, that the keyboard and read-only steps write nothing to the field and the password step writes once at most, Android's own (each write classified by its Java stack; the input method's own edits aside). Mutant (no wrap, first version): both `[direct]` selection characterizations red 3 of 3, "the platform's text was written again ('abcdefghijklmnop' at 0, 16 → 16)". With it: `Entry_Selection` ×6 launches, 36 of 36, `[direct]` keeping (12, 0) like `[controls]`; a full Android suite with it, 373 passed, 48 skipped, 0 failed.
- Reachable by users: an app that changes a focused direct entry's keyboard (or its password or read-only flag) could lose what was typed. Plain MAUI with a custom `IEntry` on the core handler has the same rewrite; recorded as pending upstream approval (nothing filed).

### The iOS host gesture driver replayed a previous run (impl-4f3, round 15)

`host-gestures.py` read `artifacts/device-tests/ios.log` from offset 0, and `run.sh` removed that log only after its build and install: a previous run's taps, holds, drags and pinches were performed on the new app while it built, launched and ran its first fixtures. impl-4f3's record (`~/.cache/devruns/4f3/runs/round15/RECORD.md`): pinches failing "no such element" against the launch screen, `Echo_ProgrammaticWrites` reporting stray input ("check False", "stepper 31"), and once the new log outgrew the old offset the follower kept the stale run's ids as served and skipped the new run's (round 13: 7001, 7002, 7004, 7005, 7007, 7008 never performed).

- **Fix (710d0e835).** `run.sh` removes the log before the build. The follower starts at the end of an existing log; a new run's file (another inode, a shorter file, or one whose first bytes changed) is read from its start; only whole lines are read; a request is served only after its run's `REACTOR-RUN <id>` line (the runner's first line, a new id each run) and is keyed by that run.
- **Tests** (`test_host_gestures.py`, 9 tests, a step of the macOS build job): a planted log performs nothing, while the same lines appearing after the follower started are performed (the committed positive control); a log the run writes while the Appium session opens is served (the review's H1: the follower now takes the log's state before the session). One-off checks at the time, not committed: the original follower, given a planted log, performed its tap, pinch and drag; five follower mutants (replay from the start, ids not keyed by run, no first-bytes check, partial lines consumed, requests before a run line served) and the H1 order mutant each turned a test red.
- **Android and Mac don't share it.** Android's `run.sh` clears logcat and follows only the new process's pid; Mac Catalyst has no host driver, and its supervisor's segment logs are removed before launch; Windows' app injects its own input.
- **Earlier "iPhone drag flakes".** None of this ledger's CI entries is explained by it: CI never runs `host-gestures.py`. The exposed local runs are those whose wrapper started the follower on a tree holding a previous log: impl-4f3's `round*.sh`, `rerun*.sh`, `final.sh` and `dragab.sh`, impl-4f2's `final.sh` and impl-4e2's `prios.sh`. The other phases' wrappers removed `ios.log` first (14 scripts; a static read of where each wrapper removes the log). Gesture fixtures that failed only on those trees' iPhone runs should be read again with that in mind.

- **Android has no CI job.** `DirectEntryHandler`'s Android behaviour is gated only by local runs; spec 900 §3 now says a change to an Android-only path needs a local `run.sh android` of the fixtures it touches, recorded in its PR.

### Seen during PR #37's CI (not this PR's code)

- **`CarouselView_Fallback_NoPort [controls]`** (Windows): "timed out after 10000 ms waiting for the declared position shown natively", 3 times: twice on `maui/phase-04f3-wrappers` and once in #37's default gate at `6f0b537d0` (run 49140524329, job 151164238282). 4 of 238 `[controls]` runs since 12-08 (the other one an earlier message, on 4g-1's development), `[direct]` 0 of 238. Recurring: queued for the next round.
- **`MountingRowsWithAPointerAndADragSource_CostsAtMost340BytesARowOverTheSameRecognizersByHand`** (headless, macOS build job, Release): 357 bytes a row for a budget of 340, at `1518e73b3` (job 151241513714). Controls labels with pointer and drag recognizers, none of this PR's code; 3 of 3 locally in Release; the only failure in 65 macOS build jobs since 12-10. An allocation measure that shared-table growth can land in (its own comment); single occurrence, watched.
- **`PageTests.ABackGestureTheAppDoesNotAccept_PushesThePageBack`** (headless, Windows build job): a `NullReferenceException` inside MAUI's `NavigationPage.MauiNavigationImpl.OnPopAsync`, once (integration-2 at `6812e49b3`, run 49174559989); the same commit passed in its push and pull-request runs. Single occurrence, watched.
- **The Windows device job's workload install** failed three times in a row on the same run (attempts 2–4, 19:20–20:00) with a 500 from the package feed ("Operation could not be completed within the specified time"): infrastructure.

### `Interaction_Pan_Values [direct]` (Windows, 4g-2's pointer velocity): one failure since its velocity fixes, open

**Count.**
- 12 Windows failures, all on `maui/phase-04g2-desktop` on 12-09, while 4g-2 was still fixing the velocity (10 `[direct]`, 2 `[controls]`, the "points per second" band message).
- Since 12-10: 228 passes, plus merge-int1's one failure. That run is 49126450140 on `maui/integration-1` at `7db0f9d08`, job "Device tests (windows)".

**The failure.** The pan dragged 150 px in 8 moves, 75 ms apart, with the mouse driver (`WinInput.Drag`, `SendInput` paced from the UI thread). Move 1 came **571 ms** after the press, and the fixture allows that stall's own speed (0.033 DIP/ms). The first Changed velocity was **4.227**, about 19 px over 4.5 ms; the others were 0.24–0.25. The fixture's pointer trace has no sample 4.5 ms before move 1: `P2023425.8:376 M2023996.6:395 M2024071.8:414 …`.

**What it isn't.** Both checks used `maui/diag-flakes-2`, `Interaction_Pan_Values` ×5 each, on #35's code:
- a deliberately late move 1 (571 ms): 10 of 10 pass, first velocity 0.023;
- the same 571 ms with the UI thread blocked (run 49159033119): 10 of 10 pass, first velocity 0.17–0.20.

So neither a late send nor a blocked UI thread reproduces the 4.227.

**Hypothesis.** `PointerVelocity` (`InteractionPort.cs`) drops samples older than 100 ms but keeps 2. A velocity of 19 px over 4.5 ms needs one more sample, near the press position and about 4.5 ms before move 1. A candidate is WinUI's move without movement, raised when what is under a resting pointer changes. `Add` refuses it only when its position equals the last sample's exactly, so a sub-pixel difference would keep it. That sample replaces the press as the window's start once the press is over 100 ms old. The fixture's trace records the fixture's own handler, not the tracker's samples, so it can't show this.

**Next.**
- Log the tracker's samples (time, position, accepted or refused) in the failure message, and repeat the full Windows suite until it recurs.
- #37's background-thread pacing is the touch driver's. The mouse driver's UI-thread pacing explains why move 1 was late, not the velocity. The stall is allowed by the oracle, so moving `WinInput.Drag` off the UI thread would hide the case rather than fix it.

Not fixed. The code is 4g-2's (#35's line), not this PR's.

### The iOS stack overflow in `ObjCRuntime.Class.Lookup`: plain MAUI's navigation wrapper names itself as its status-bar child

**Where it was seen.** Three crash reports had one native stack: a Core Animation commit → `-[UIViewController setNeedsStatusBarAppearanceUpdate]` → `_effectiveStatusBarHiddenViewController` → a managed selector's lookup (`xamarin_get_method_and_object_for_selector` → `Class.Lookup` → `Dictionary.FindValue`) → CoreCLR's `HandleFatalStackOverflow`.

| When | Device | Fixture | Stray input |
|---|---|---|---|
| 12-06 12:33 | iPad | `Characterize_Desk_I19_AppleFocusHost` (navigation, real Tab keys) | none |
| 12-13 10:08 | iPhone | 33, `NavigationHost_BackKey_IsConsumed_AndRunsTheGuardOnce` | stale replay |
| 12-13 13:37 | iPhone | 19, `Page_Disappearing_IsReportedWhileDeclared_NotAfterTheAppRemovesIt` | stale replay |

The reports show 72 frames, but their `originalLength` is about 173,800: `_effectiveStatusBarHiddenViewController` calling itself without end, with the reporter eliding the middle. The managed frame at the top is only where the overflow landed. It is a native infinite recursion, not a small CoreCLR stack.

**Reproduced locally** on the iPhone (FBB64EA5, iOS 27), by replaying impl-4f3's round 15 requests (`~/.cache/devruns/flakes/r5/stray.py`) while chosen fixtures ran. The scratch branch is `maui/diag-flakes-iso`, not for merge.

| Run | Stack overflows |
|---|---|
| The whole replay with `Window_ReplacingThePageWhileAStackNavigates` | 3 of 3 |
| The same fixture without stray input | 0 of 3 |
| Two stray taps only (7001, 7002) | 0 of 4 |
| One horizontal drag only (`GESTURE 9001`: from 201,152, +220 px over 600 ms) with a navigation fixture | 2 of 2 |
| The same drag with label-only fixtures | 0 of 2 |
| **Plain MAUI**: a `NavigationPage` set as `Window.Page`, pushing and popping `ContentPage`s, no Reactor element, with the drag | **3 of 3** (and 7 more while tracing it) |
| The same, without the drag | 0 of 1 |
| **Plain MAUI, pushes only** (the drag is the only thing that pops) | **2 of 2** on the iPhone, **2 of 2** on the iPad (222A93E8, iOS 27) |

**The mechanism, traced.** A display link walked `childViewControllerForStatusBarHidden` from the key window's root every frame and logged each view controller's state.
- At rest, the chain is `MauiNavigationController` → `NavigationHandlerParentingViewController` → `PageViewController`.
- The drag starts iOS 26's full-screen interactive pop. MAUI reports the page popped. In the pushes-only runs, every crash followed the next `PushAsync` 6 ms after that `Popped` (iPhone and iPad alike). In the run with a programmatic pop as well, `Popped` fired twice for the same page, 3 ms apart.
- On the next status-bar update, the chain was `MauiNavigationController` → a `NavigationHandlerParentingViewController` that is **disposed** and still the native stack's top, at index 1 of 2. Its `Child` was null (`_childRef` cleared by its `Dispose`), and MAUI's stack was `home` alone.
- MAUI's wrapper answers `ChildViewControllerForStatusBarHidden() => (Child?.Handler as IPlatformViewHandler)?.ViewController ?? this` (`NavigationViewHandlerToolbarHelper.cs`). With no child, it names **itself**, and UIKit follows that child forever. `MauiNavigationController` reaches it through `_currentTopVC`. The same `?? this` is on the home-indicator override.

So it is **plain MAUI**. Two defects combine:
- an interactive pop leaves a disposed wrapper on the native stack (or one is reinstated there);
- the wrapper names itself as its own status-bar child.

Any MAUI app with a `NavigationPage` on iOS 26 or later can crash from a user's back swipe around a navigation. Reactor's navigation hosts reach it through MAUI's `NavigationPage`: the drag crashed `NavigationStack_PushReachesThePlatform` too. Recorded as **pending upstream approval** (nothing filed).

**A possible Reactor mitigation, not done:** keep the wrapper's answer from cycling, for example by returning null from a status-bar query when the wrapper's child is gone. It needs a handler-level override of MAUI's internal sealed type, so it is left for a decision.

The characterizations are `Characterize_PlainMaui_NavigationOnly` and `Characterize_PlainMaui_SwipeOnly`. They need the host's stray drag, so they stay on the diagnostic branch.

### PR #37's review round (1 high, 6 medium, 5 low)

| Finding | Fix | Mutant or positive control | Evidence |
|---|---|---|---|
| H1: `host-gestures.py` took the log's state after the Appium session opened, so the run's first requests could be missed | `main()` constructs the `Follower` before `session()` (7e5fd53d6) | the order mutant turns the new test red | `test_host_gestures.py` 9 of 9 |
| L1/M6: a global wrap of `EntryHandler.Mapper` reached every entry | `DirectEntryHandler : EntryHandler` with its own `DirectMapper`, registered for `DirectEntry` and in `Inclusion.Mappers()`; compares on Android only (859ab8b1c, 778c8bae4) | `Inclusion` without `DirectMapper`: headless red; Android, no comparison: `[direct]` Unfocused, Focused and TypingToMaxLength red ×2 ("written again"; caret (10, 0) for (6, 0)) | headless 2462 of 2462; Android `Entry_` ×3, 14 of 14 each; full Android 375 passed, 50 skipped, 0 failed; iPhone `Entry_` ×2, 14 of 14 (no-comparison mutant green there: the comparison is Android's only) |
| M1: the enter's rest wait was unbounded | at rest within 500 ms + the frames' lateness + 250 ms (3771a850f, 6f0b537d0) | enter of 2000 ms: 6 of 6 red | `Transition_EnterExit` ×10, 20 of 20 |
| M2: read-only and password not covered; the CHANGELOG imprecise | read-only and editable-again steps (zero writes, selection kept); the password step allows Android's own write, classified by its Java stack; CHANGELOG precise | no comparison, keyboard and password checks off: read-only red ×2 ("'abc' at 0, 3 → 3") | Apple CI: the new steps ran on iOS and Mac |
| M3: spec 904 rows | rows and the open issue updated; password "(12, 0) in both registries" | – | – |
| M4/L4: the Python tests and Android's local-only gate undocumented | spec 900 §3: the unittest command and the local Android rule | – | – |
| M5: the UI-block pinch regression wasn't committed | `Pinch_UIThreadBlocked_Windows` (`[controls]`, `[direct]`): blocks the UI thread 600 ms after the driver's 8th frame; positive control: the UI thread unavailable ≥ 500 ms inside the gesture; oracle one Began and one Ended. `WinTouch.Drag` fails as a driver premise at a gap ≥ 300 ms between frames (a377e8b96, 6f0b537d0) | UI-paced driver: 10 of 10 red (split) | ×15: 30 of 30 `BCE`, UI thread unavailable 600–615 ms |
| L2/L3 | comments cite the ledger instead of counts; test wording | – | – |
| L5 | not done: `run.sh` doesn't own the Appium server, the WDA port or the iOS version | – | – |

Full suites at `6f0b537d0`:
- Windows default ×2 (`maui/diag-flakes-2v`, runs 49141707798, 49141715093): 342 passed, 83 skipped, 0 failed each. The same at `7e3760cfd`.
- Apple CI (run 49140524402): iOS 353/72/0; Mac 363/62/0, plus interop 5/0/0.

### PR #37's verification round 1 (P1–P5, at `1518e73b3`)

| Finding | Fix | Mutant / control | Evidence |
|---|---|---|---|
| P1: the enter's bound read opacity only | the first sampled frame at rest on opacity **and** scale; the log names each channel's rest time | a scale-only 2000 ms enter (`REACTOR_DIAG=enter-scale-2000`, a product mutant on `maui/diag-flakes-2v`): 10 of 10 red, "the enter ran long" (run 49164856392) | Windows, the `Transition_` and `Pinch_` filter ×5, twice (49164838484, 49164847345): 30 passed, 15 skipped (4g-2's pinch fixtures), 0 failed each; opacity and scale at rest together, 652–756 ms |
| P2: the pinch fixture's observer outlived a failed or skipped gesture | cancelled and joined in `finally`; a block it already requested is waited out | – (structural) | `Pinch_UIThreadBlocked_Windows` 20 of 20 in the runs above, unavailable 600–602 ms, one pinch each |
| P3: the Android command | spec 900 §3: `REACTOR_DEVICE_TEST_FILTER=Entry_ tests/Reactor.Maui.DeviceTests/run.sh android emulator-5560` | – | – |
| Apple CI at `1518e73b3` (run 49164598920) | – | – | iOS 353 passed, 72 skipped, 0 failed; Mac Catalyst 363/62/0 plus interop 5/0/0 (`Transition_EnterExit` and the `Entry_` fixtures pass in both registries) |
| P4: iOS/Mac input-method composition during the MaxLength remap unmeasured | spec 904: a phase 9 item | – | – |
| P5: the direct entry's own text key bypassed an app's customization of `EntryHandler.Mapper`'s text mapping | `MapTextIfChanged` runs `EntryHandler.Mapper.GetProperty("Text")` at the call | MAUI's static `MapText` instead: the new headless test red | headless 2463 of 2463; Android `Entry_` ×2, 14 of 14 each; the comparison mutant still red (`[direct]` Unfocused, Focused, TypingToMaxLength) |

### Integration-2 (PR #38): held contacts, and the carousel's touch driver

`maui/integration-2` merges #37 into integration-1; the note is `docs/reports/2026-12-13-integration-2.md`.
- **"During the hold" rows (W54.12, W60.22).** #37's touch injector paces itself, so after a UI-thread stall these characterizations could act after the release. `WinTouch.IsDown(gesture)` is true from the first frame to just before the release frame. The rows check it at each record and write, and a row whose contacts were up is recorded as `PREMISE UNMET` (a skip in its result). Positive control (`maui/diag-flakes-int2`, the UI thread held until the release): all 3 rows `PREMISE UNMET` (run 49177598646). Healthy: all rows recorded with the contacts down (49174559989).
- **`CarouselPlatform.Drag` (Windows), the carousel's own driver.** Its move phase is now injected from its own thread, the press included, in a no-GC region started before the press, with #37's gap check: a gap of 300 ms or more fails as the driver's premise. The first version pressed before starting the region, and the region's collection (with a 655,360-item loop's heap) left 330–660 ms between the press and the first move: its own check caught it (`CarouselView_MauiQuiet_Windows [direct]`, 3 of 3 runs). Evidence, the `CarouselView_` filter on Windows:

  | Run | Driver | Result |
  |---|---|---|
  | 49177645859, 49177655882 | the port | 50 of 50 each; frames at most 32 ms apart |
  | 49177665712 | the port, a 600 ms gap in the injector (mutant) | 14 red, every one "the touch driver's premise: its move frames were 600–612 ms apart" |
  | 49177675382 | the port, the UI thread blocked 600 ms during the move | 50 of 50 |
  | 49174781549 | the old UI-paced driver, the UI thread blocked 600 ms mid-move | 50 of 50 |

  The last row matters: a 600 ms UI-thread stall in the middle of the move did **not** fail any carousel fixture with the old driver either (once the direct manipulation has the contact, the pause doesn't lift it). So `CarouselView_Fling [direct]`'s "one page: the resting item, once: expected 1, got 0" isn't explained by a stalled move. The port removes that variable and makes an injector gap a driver failure; the Fling failure stays open, with the hold phase (still UI-paced: its work must run under the finger) and the release as the next suspects.

**#38's verification round** (`a16035949`):
- **The held rows read first and check after.** The contacts only go from down to up, so "down after the read" proves the read was during the hold. The final reads are checked too. Late-stall positive control (the UI thread held after the last write until the release): all 3 rows `PREMISE UNMET` at their final read (run 49184896094).
- **`CarouselView_MauiQuiet_Windows`: the step bounded by the finger.** With #38's port the moves go on through a UI-thread stall, and the direct manipulation follows on the compositor. So the frames after a stall show the stall's movement, in a burst (several frames within 6 ms, the first one still stale). With a 500 ms block mid-drag, the largest per-frame step was 54.9–73.5 DIPs, over the old limit of 60 in 5 of 8 drags (runs 49194056554, 49194064808, 49194073170, 49194081282): the regression was real.
  - The oracle now bounds each step by the finger's own movement, using the injected frames' timestamps, from a frame at least 3 frames and 50 ms back (from the press when the recording opens with the post-stall burst), plus 60. Frames after the lift, as the injecting thread wrote it, aren't counted.
  - A real jump, the item's container translated 200 DIPs mid-drag, stays red in both registries: "a step of 200 while the finger moved 9.7" (runs 49184920958, 49187890418, 49191049609, 49194089663).
  - The 500 ms block passes: 8 of 8 drags, with no step beyond the finger's movement.
- **The injector's release.** A drag without a hold or hold work is released by the injector, one step after its last move and inside its gap check. Otherwise, a first frame after the move 300 ms or more after it fails as the driver's premise, and the hold's largest gap is recorded.
  - The suspected `CarouselView_Fling` mechanism wasn't reproduced. The old driver with a 500 ms UI-thread block between its last move and its UI-thread release passed `CarouselView_Fling` 2 of 2 (run 49181665523), as did the new one (49184929554).
  - "One page" is a 160-DIP drag on a 300-DIP page, past the half, so it snaps to the next item without velocity. **`CarouselView_Fling [direct]`'s "got 0" stays open.** Its reports, not its motion, are the next thing to trace.
- **`CarouselView_` and W54/W60 on Windows with all of it:** 52 of 52 (run 49194048348), plus earlier 52 of 52 three times and 51 of 52 once.
  - The one failure was `CarouselView_ShrinkBelow_Stress_Windows [direct]`, "every run shows the declared item on every visible frame", an on-demand stress fixture with no drag. It failed in 2 of 11 such runs here (also 49174743052): **queued.**

### A Mac Catalyst hang in `CollectionView_Nested_InnerListsLeaveTheOuterRows [direct]` (PR #39, after #33's mitigation): fixed in round 3

**The occurrence.** PR #39's Apple CI run 49181439450, attempt 1, job 151295030357 (`maui/fix-entry-autocap` at `d4b5b8a6`, a line with #33's TemplatedCell2 mitigation). The fixture hung 6.5 s in, about 1.2 s after its "inner lists removed" note, during the re-render with inner lists and the scroll that recycles the outer cells. The supervisor ended the app, and the suite finished 369 passed, 93 skipped, 1 failed, 1 hang. Attempt 2 passed.

**Count.** Every Mac Catalyst device job in `maui.yml` since 12-11, all branches and attempts: 152 jobs. The fixture (added by #33's review) ran in 15 of them, 30 executions. It hung once, this one. `Failed to marshal` appears in 1 of the 152 jobs, this one; no other Mac job since 12-11 had a marshal failure.

**The mechanism: the same AppKit trap, through a peer #33 doesn't hold.** From the supervisor's sample (`maccatalyst-hang-154.txt`) and the app log:
- The main thread is in a Core Animation commit observer (`+[CATransaction(NSCATransaction) NS_setFlushesWithDisplayLink]_block_invoke`) → `+[NSApplication _crashOnException:]`, which loops in CoreCLR's `PAL_DispatchException`. AppKit traps an exception in the commit, and CoreCLR's hardware-exception path keeps returning to the trap. This is spec 905 §4.12's hang.
- The exception that reached Objective-C: `Failed to marshal the Objective-C object … (type: Microsoft_Maui_Platform_LayoutView)`, from `UIView.get_Superview` ← `ViewExtensions.GetParentOfType` ← `MauiView.RespondsToSafeArea` ← `MauiView.ValidateSafeArea` ← `MauiView.LayoutSubviews`.
- So it is not a `TemplatedCell2` this time but a `LayoutView`: a layout's native, alive and still the superview of a `MauiView` in a layout pass, whose managed peer was gone. In the `[direct]` registry the outer row's `VStack` is such a `LayoutView`. #33 holds the list's native cells (`ItemsHost.Hold`) and takes item content out of its cell at the list's unmount, but nothing holds an item content's own natives once its tree unmounts. Here the inner lists were unmounted, then mounted again, and the outer cells were recycled while the inner lists' cells were still being laid out.
- Exactly which `LayoutView` it was isn't shown. Forcing collections between the fixture's steps (`GC.Collect` and the finalizers after each step, locally, 3 launches) didn't reproduce it: `[direct]` passed 3 of 3.

**A second path into the same trap, found while reproducing it: deterministic when the fixture runs first.** Locally on Mac Catalyst (`run.sh maccatalyst` with the filter `CollectionView_Nested_InnerLists`), `[controls]`, the first fixture of a fresh app, hangs **3 of 3**. 1.4 s in, `System.NullReferenceException` at `StructuredItemsViewController2.InvalidateLayoutIfItemsMeasureChanged()` ← `ViewWillLayoutSubviews()` reaches Objective-C and lands in the same `_crashOnException` loop. It also hangs at integration-1's head `f552c22c9`, without the diagnostic collections (1 of 1), so it predates #37 and #38. On CI the fixture never runs first, so the suite doesn't see it. MAUI's method reads its `CollectionView` and the visible header and footer supplementary views. The inner lists have headers.

**Conclusion.** The hang is spec 905 §4.12's trap again. Any managed exception escaping a layout callback into AppKit's commit observer becomes a hang on Mac Catalyst. #33 removed one source of such exceptions, `TemplatedCell2`, but at least two others remain: a `LayoutView` with a dead peer, and MAUI's NRE in its items view controller.

**Proposed fix, not pushed. For review:**
1. **The trap itself (Reactor, Mac Catalyst):** a `Runtime.MarshalManagedException` handler that logs the exception and its stack, then aborts the process (`MarshalManagedExceptionMode.Abort`) when the exception is raised inside a layout or commit callback, instead of letting AppKit's `_crashOnException` trap loop in CoreCLR. An app would then crash with the real exception rather than hang. Test: the first-fixture NRE above, which today hangs 3 of 3, must end the app with the NRE in its crash report and not hang.
2. **The `LayoutView` peer (Reactor):** keep an item content's released natives' managed peers alive until the end of the current main-loop turn, after the commit that could still lay them out. This could be a "graveyard" list, cleared from a `CATransaction` completion block once the release's commit has finished. That is the same idea as #33's hold, extended from the cells to the content roots. A mutant without the graveyard needs a reproducer first: the CI case is 1 in 30 executions, and forced collections didn't reproduce it.
3. **The MAUI NRE:** a plain-MAUI characterization (nested `CollectionView`s with headers, first in a fresh app) to tell MAUI from Reactor, recorded pending upstream approval.

### The four Windows timings

- **`Entry_InputBeforeRender`** (5 of about 770): "each real keystroke reported once and answered: [laterab]". The text box raises one asynchronous `TextChanged` for every edit made before it runs, so two keys taken in one go are one change. Positive control: both keys in one `SendInput`, 20 of 20 with exactly that report. Fix: the second key is sent once the first key's report and answer arrived. Focused: 40 of 40.
- **`Transition_EnterExit`** (12 of 648, all on lines without #33's exit fix): the enter's end read 800 ms after the render found 0.46–0.91 on a loaded runner (the sampler seeing 15–23 frames where it sees 50), and F1 replaced the parent at a fixed 500 ms while X1's 200 ms exit still played (X1 released with its ancestor, 0 through the ledger). Fix: the enter is read once it reached rest (up to 5 s); the mid-way count's stall is measured from the render; F1 replaces the parent once X1's native left the stack, checked as a premise. Three times the enter showed "0 then 0.91/1" with no measured stall (the third in a diagnostic full suite at #35's head, 12 frames in 800 ms): the stall from the render now covers a mount that held the UI thread, and the log names the first frame's offset (open if it recurs).
- **`Animate_Channels [controls]`** (4 of 324): "only 2 presentation changes": 3 writes for a 500 ms tween. A stall of half the tween or more before the target now makes the count unobservable, as in `Transition_EnterExit`; (a), the first moved frame not at the target, is then the evidence (a jump still fails it).
- **`Flow_Walk`** (Windows, 5 recent): three rows read with no ink right after a scroll or a flip, one read with no row. The read waits up to 2 s for an on-screen row with ink in every row, as `FlowStateRead` does for the labels; a side is never waited for. One "left ×9, right ×1" after a clear stays open.
- Focused on Windows CI (`maui/diag-flakes-2v`): `Entry_InputBeforeRender|Flow_Walk` ×20 and `Animate_Channels|Transition_EnterExit` ×20, 160 of 160; a full default suite at `maui/flake-fixes-2`'s code, green.

## Round 3 (2027-01-01): the Windows default suite's collections, and the Mac nested-list hang

Branch `maui/flake-fixes-3`, from integration-2 (`d3893c7af`). Diagnostic branches, not for merge: `maui/diag-flakes-3-off` (GC discipline mutant), `maui/diag-flakes-3-servergc`, `maui/diag-flakes-3-inproc` (injector mutant), `maui/diag-flakes-3-mac` (`maui.yml` dispatch inputs `filter`, `repeat`, `gcms`, `trap` and `viewhold`) and `maui/diag-flakes-3-mac-nohold`.

### The Windows default suite: one different fixture per run

**Count.** 147 Windows default-suite jobs since 12-11, 52 of them completed suites. Of the last 40 suites, 15 failed, nearly every one on a different fixture. integration-2 after #37's merge was 8 of 9 green. The #39 and #40 lines, based on integration-1 without #37's fixes, failed 4 of 7. No suite-wide slowness: each run's median fixture duration matched the others' (ratio 1.00).

**Instrument.** A fixture that fails, or in which the main thread waited or a background thread woke late by 200 ms or more, now prints a stall witness: the main thread's longest wait, a background thread's lateness, and the runtime's GC events (generation, reason, pause) through an `EventListener`. Every 25 fixtures, a leak census lists the fixture contexts still alive 20 or more fixtures later, with the GC handle count.

**The shared cause: blocking gen2 collections of 300–900 ms.**
- Nearly every collection in a run is a blocking gen2: `Induced` (fixtures' own `GC.Collect`, and the touch drivers' `TryStartNoGCRegion`, whose entry is a full collection) and `InducedNotForced`. The latter comes from CsWinRT: under JIT (`RuntimeFeature.IsDynamicCodeCompiled`), each `IObjectReference` adds `GC.AddMemoryPressure(1000)`.
- A run pauses 40–55 s in total. A full collection's pause grows along the suite, from a median of about 280 ms early to about 500 ms in the middle and about 850 ms at the end, while the heap stays flat at about 55 MB. The GC handle count grows from about 22k to 500–580k. About 56 fixture contexts stay alive at the end, the same list every run: `Shell_FlyoutOpenedByTheUser_IsReported`, `SystemBack_RealKeyInAShell_…`, `ModalPresentationStyle_PageSheet_OnIOS`, `Shapes_UpdateInPlace [direct]`, `Gradients_Render [direct]`, the `Shell_FlyoutBehaviors_*` fixtures, and, above all, the carousel fixtures (`CarouselView_* [direct]` 244–249 and the `CarouselView_*_Windows` block).
- 27 runs at integration-2's code with the witness had 13 failures:
  - 7 were a touch driver's own premise check, with frames 395–1020 ms apart because a collection paused the driver's thread mid-gesture (`CarouselView_Swipe` ×5, `CarouselView_Fling`, `Interaction_Pinch_Dynamic`);
  - 2 were app-level stalls: a collection paused the UI thread during the fixture's oracle window (`CarouselView_MauiQuiet_Windows [controls]`, `OwnCallCommands [controls]`);
  - 3 were `CarouselView_Reload_Windows`'s "timed out after 5000 ms waiting for the re-placement's expiry", with no stall and no collection (below);
  - 1 was a Swipe failure in the GC-discipline experiment.

**Two experiments that failed, recorded as negative results.**
- *GC discipline* (`LowLatency` during fixtures, a forced collection at each teardown, drivers' regions without a full collection; `REACTOR_GC_DISCIPLINE=0` as the mutant): the total pause rose to 260–345 s per run (about 2,300 collections, about 990 of them forced at about 340 ms each), the job took 5 minutes longer, and it was still only 6 of 8 green. Backed out (`42a259ef9`).
- *Server GC* (`DOTNET_gcServer=1`): 1 of 3 green, and pauses still 800–1200 ms.

**Fix: an out-of-process touch injector (test driver).** A collection suspends every managed thread in the process, so no thread in the app can pace touch frames through it; a no-GC region doesn't help either, because an induced collection from another thread still runs (the in-process mutant took its region and still had a 479 ms gap). The frames now come from a separate console process, `tests/Reactor.Maui.DeviceTests.Injector`, which `run.ps1` builds:
- the app's `TouchInjector` client sends a gesture's frames over stdin and reads `moved` and `released` replies carrying QPC times (comparable across processes);
- a shared memory-mapped file (`Local\ReactorTouchInjector-<pid>`) holds the current gesture id, its press time and its release time, so `WinTouch.IsDown` and `FramesInjected` read the injector's state at any moment; since PR #43's review (M6), so does `CarouselPlatform.LastLiftAt` for the current gesture. The carousel's `FingerAt` reads the frames' times from the `moved` reply.
- `WinTouch.Drag` and `CarouselPlatform.Drag` use it; `REACTOR_TOUCH_INJECTOR=inprocess` restores the in-process driver (the mutant).

*Positive control,* `Pinch_CollectionsMidGesture_Windows`: a ballast of about 22–24 M small objects makes one full collection of 400 ms or more mid-pinch. With the injector: frames at most 33 ms apart and one pinch, 2 of 2 (run 53208115737). The in-process mutant: driver premise failures with gaps of 479 ms and 455 ms, 2 of 2 red (53208122431). A filtered run through every touch fixture (Swipe, Fling, Pinch, W54, W60, MauiQuiet, UIThreadBlocked) passed through the injector (53206011087).

*A race in the first version, found by the suite.* `Pinch_UIThreadBlocked_Windows` failed once (53208150277) with "the UI thread was unavailable 602 ms, from -0 ms into the gesture": its observer fired at the gesture's start. The injector wrote the new gesture id while the shared state still held the previous gesture's press time, so for a moment `FramesInjected` read a full count. The injector now clears the times before it writes the id, and the app counts no frames before a gesture's state is published (`0cb9fe626`). The fixture's own positive control (`requested > first`) caught it, as it should.

**Full default suites with the injector.** 17 of 24 green, against 14 of 27 with the in-process driver in the same period (the witness runs at integration-2's code).

| Head | Runs | Green | Failures |
|---|---|---|---|
| `b7ed713ed` (injector) | 53208129214 … 53208163591 | 4 of 6 | `Pinch_UIThreadBlocked_Windows` (the race below); `Gate_CarouselView_RestDetection` (376 ms gen2 mid-scroll) |
| `94ae23675` (the injector's write order) | 53213868806 … 53213920684 | 7 of 8 | `Interaction_Pan_Values [direct]` (below) |
| `0cb9fe626` (the app's frame count) | 53220756629 … 53220812829 | 6 of 10 | `Interaction_Pan_Values [direct]`; `CarouselView_OwnCallCommands_Windows [direct]` (585 ms gen2); `CarouselView_MauiQuiet_Windows [direct]` (693 ms gen2); `CollectionView_Threshold [direct]` (no stall) |

No touch driver premise failure in 24 runs (7 in the 27 before).

**What remains: app-level collections during an oracle window.** Of the 7 failures in the 24 runs, 5 follow a gen2 collection of 330–700 ms inside the fixture's oracle window (`Gate_CarouselView_RestDetection`, `CarouselView_OwnCallCommands_Windows [direct]`, `CarouselView_MauiQuiet_Windows [direct]`, and `Interaction_Pan_Values [direct]` twice, below). One was the injector's own race (fixed), and one, `CollectionView_Threshold [direct]` ("reaching the end reports the threshold"), had no stall: 1 in 63 logs, recorded.

**The next shared lever: the suite's pause growth comes from a leak in Reactor's Windows carousel.** Over the fixtures of 11 of those runs (the logs fetched), each fixture's longest gen2 pause tracks the GC handle count at the last census:

| GC handles at the fixture | Fixtures | Median pause | 90th percentile |
|---|---|---|---|
| under 100k | 27 | 240 ms | 445 ms |
| 100–200k | 148 | 348 ms | 500 ms |
| 200–300k | 169 | 417 ms | 594 ms |
| 300–400k | 94 | 551 ms | 884 ms |
| 400–500k | 48 | 804 ms | 1092 ms |
| 500–700k | 104 | 642 ms | 973 ms |

The longest collection's reason, over those fixtures: 416 `InducedNotForced`, 152 `Induced`, 22 `InducedCompacting`. The handle count jumps with each carousel block: at the run's end, every Reactor carousel fixture's context is still alive on Windows (`Gate_CarouselView_*`, `CarouselView_* [controls]/[direct]` 231–249, the `CarouselView_*_Windows` block 393–416), and none on iOS. On Windows, `CarouselView_WithoutUseReactor_Windows` (MAUI's carousel on the same path, without Reactor's handler and port) doesn't leak. A focused diagnostic run (`maui/diag-flakes-3-leak`, 53228959214, 12 fixtures): 66 ports created and 66 disposed, every carousel handler disconnected and every list unloaded, yet 62 ports, 64 views and 62 native lists still alive after three forced collections. A heap dump's `gcroot` finds **no managed root** for any of them (53227747326), so they are held from the native side: something in the XAML tree keeps the lists alive, and the XAML reference tracker keeps their managed handlers and everything those reach, the fixture's context included. The late carousel block (fixtures 393–416), where most of the "different fixture each run" failures land, runs at 400–580k handles and 600–850 ms pauses. **Not fixed in this round; fixed by PR #45** (spec 908 AB38; below, "Fixed by PR #45"): the native root was a delegate the port left on the view. Expected effect: handles stay near 130k through the carousel blocks and late pauses drop to about 350 ms, below most fixtures' stall sensitivity. Also open: CsWinRT's `AddMemoryPressure(1000)` per `IObjectReference` under JIT, which drives the `InducedNotForced` collections (not added under NativeAOT).

### `Interaction_Pan_Values [direct]` (Windows): a collection between the press and the first update, fixed by PR #45 (below)

**Count.** Two failures in the 24 full runs with the injector (53213906072, 53220782308), both in the deliberate-stall leg, both "… at move 1 → no stall", and both with a 329–413 ms gen2 `InducedNotForced` in the fixture. This is a different signature from round 2's (4.227 over the band, after a 571 ms late move 1).

**The failure, from the pointer trace and the velocities.** Take the second run. The press is at 1301.6. Move 1 comes at 1380.7 (79 ms later). Move 2 comes at 1996.2: a **615 ms** gap, not the deliberate one, which is at step 6. The mouse driver (`WinInput.Drag`, `SendInput` paced in the app) was paused by the collection. The first two Changed velocities are 0.022 and 0.031.
- 0.031 is the unintended stall's own speed, 19 DIPs over 615 ms. The matcher accepts it.
- 0.022 is the first update, from move 1. Its tracker samples would give 19 over 79 ms, 0.24. Instead it is 19 DIPs over about 860 ms.

WinUI raises the manipulation that starts a pan before the pointer move that caused it, so Reactor times the first updates as the translation over `port.Now - PressTime` (`Interaction.cs`, the W48 fallback). That is the time the update is *handled*, and the same collection had paused the UI thread. So the first update's velocity is neither the finger's speed (0.24) nor the stall's (0.031), and the matcher (within 25% of a stall's speed) rejects it. The first run is the same: 0.027 against a 493 ms stall at 0.038.

**Two parts, neither fixed here.**
- *The driver's unintended stall* is the touch drivers' round-3 class: a collection pauses a driver that paces input from inside the app. Routing `WinInput.Drag` through the injector process would remove it (the fixture's deliberate stall stays).
- *The product's clock*: even with steady input, a collection between a manipulation's start and its handling makes the fallback velocity too low. A real app's pan would report that too. **Proposed fix** (4g-2's code, `Interaction.cs`): don't time the first updates by the handling clock. Either defer their velocity until the pointer move that caused them has been tracked (it is dispatched right after, and the pending-pan flush already exists), or time them in the pointer's timestamp domain. Positive control: block the UI thread for 400 ms at the manipulation's start with steady input; the first update must be within the band. Round 2's blocked-UI check doesn't contradict this: it blocked before move 1 was *sent*, so the manipulation started after the block.

### `CarouselView_Reload_Windows` (Windows): the re-placement's expiry, open

3 of 27 runs before the injector, "timed out after 5000 ms waiting for the re-placement's expiry", with no stall and no collection. It is the fixture's second case: the list is loaded again with its placement forced off (`CarouselPlacementSeams.JumpOffByPages = 1`, each jump lands a page off), and the watchdog (30 frames, or 500 ms of flowing frames) must end the placement. In those 3 runs it never did, within 5 s. The first case's trace in the same runs shows a re-placement that converged normally. So either the forced placement converged after all (a jump past the estimated end is clamped and "refunded", which may land on the declared item), or the watchdog wasn't started. The timeout now prints the shown item and the port's last 30 trace entries, so the next failure tells which. It didn't fail in the 24 full runs since.

### The Mac Catalyst nested-list hang: two native callbacks into collected managed objects, fixed

This closes the open item from round 2 ("A Mac Catalyst hang in `CollectionView_Nested_InnerListsLeaveTheOuterRows [direct]`").

**Count.** Besides PR #39's hang (49181439450), the fixture hung in integration-3's Apple CI (53172526765, attempt 1): "no result 159 s after the fixture started", the main thread in `+[NSApplication _crashOnException:]`, the last managed exception to reach Objective-C an NRE in `StructuredItemsViewController2.InvalidateLayoutIfItemsMeasureChanged`. It passed in the other 6 Mac jobs checked since.

**1. Crash instead of hang (test host only).** The device-test app handles `Runtime.MarshalManagedException`: it logs the exception (and, for a marshal failure, the dead object: its class, retain count, superview chain and subviews), then, on Mac Catalyst, sets `MarshalManagedExceptionMode.Abort` (`REACTOR_MARSHALED_EXCEPTION_TRAP=1` keeps AppKit's trap). `run.sh` now reports an app that ended without a result as a `crash` with that exception and continues at the next fixture; before, the app spun until the 150 s supervisor limit. Positive control, `Characterize_MarshaledException_InCommit`: a throw from `LayoutSubviews` during a commit is reported as a crash within seconds. The trap mutant (`=1`) also crashed rather than hung, on macOS 27 locally and on CI, even under a display link: the commit-observer trap isn't reproducible with a synthetic throw. So the handler's value is shown by the real cases: the nested fixture's NRE now ends the app in seconds (full Apple CI 53205530102) where integration-3's hung 159 s.

**2. The `LayoutView` path: a host whose peer was collected (product).** With `REACTOR_MARSHAL_DIAG=1`, the failing object is named: a `DirectViewHost` (the Grid that is `ReactorCell.Content` for a `[direct]` row, "outer 7", connected 0.8 s earlier), detached, retain count 1, with no managed peer. Its child is the row's disconnected `DirectStackLayout`, whose peer is alive. Core Animation's commit laid out the detached pair after the host's peer had been collected, and MAUI's safe-area walk (`UIView.Superview`) couldn't marshal the host. **Fix** (`ReleasedPeers.Hold`, in `RemovedViews`' disconnect): a disconnected view's native and its superview are held through two main-queue hops, past the next commit. Nested `[direct]` ×15 with the diagnostics registry: with the hold, 0 of 30 `LayoutView` failures (53200161035, 53200170632); the mutant without it, 15 of 15 (53200180149).

**3. The NRE path: an items view collected before its controller's layout (product).** MAUI 11's `ItemsViewController2.ItemsView` is a `WeakReference<TItemsView>`. `StructuredItemsViewController2.ViewWillLayoutSubviews` reads `ItemsView.Header` when its collection view needs cell layout. The native stack of the abort shows the caller: `CA::Transaction::commit` → `-[CALayer layoutSublayers]` → `viewWillLayoutSubviews`. A removed inner list's detached native was laid out at the commit after Reactor released it, and its `CollectionView`, no longer referenced by anything, had been collected. That explains why plain MAUI didn't reproduce it in three variants: a plain-MAUI page keeps the view referenced. It also explains why a 20 ms GC stress makes it deterministic (40 of 40 locally). **Fix:** `ReleasedPeers.Hold` now also holds the removed view and its visual-tree descendants past the commit, with their natives. The mutant was `REACTOR_RELEASED_VIEW_HOLD=0`, the natives held alone; since PR #43's review, `REACTOR_RELEASED_HOLD=natives` (below).

| Nested (both registries) ×15 on Mac CI | NRE crashes |
|---|---|
| fix (53214694170, 53214700371) | 0 of 60 |
| mutant (53214706974) | 7 of 30 |
| fix, GC stress 20 ms (53214713165) | 0 of 30 |
| mutant, GC stress 20 ms (53214719970) | 30 of 30 |

Full Apple CI at the fix (`0cb9fe626`, run 53220844966): green. Mac Catalyst 368 passed, 97 skipped, 0 failed, and its interop leg 23 passed; iOS 358 passed, 107 skipped. No managed exception reached Objective-C in either job, and the nested fixture passed in both registries on both platforms.

### PR #43's review round (2 high, 11 medium, 11 low)

Seven dimensions plus a cross-family check (`files/pr43-review.md`); every item fixed on `maui/flake-fixes-3`.

**The removed-view hold (H1, M1, L2, L3).**
- Each turn's holds form a batch. Its first dispatch closes it, so a later hold starts its own, and its second
  dispatch releases it. Before this, a removal in a later turn could join a batch that was about to expire.
- A commit boundary was not proven on both platforms, so the code, the CHANGELOG and spec 905 deviation 19 state the
  actual guarantee: at least two main-queue dispatches after each hold.
- The host is read by handle (L2). The seam has three modes, `full`, `natives` and `none` (L3, `REACTOR_RELEASED_HOLD`).

**The nested fixture made deterministic (M1).**
- *Collecting in the render's turn wasn't enough.* The mutants failed only some runs: locally `natives` 5 of 10 and
  `none` 2 of 10; on Mac CI `natives` 3 of 20, `none` 3 of 20, and the shared-batch mutant 0 of 20, with the hold
  20 of 20 green. The removal's commit wasn't what failed: a loaded list is disconnected at its `Unloaded`, not in the
  render.
- *A precondition read through MAUI's visual tree* found no inner list. Its positive control read 0, because Reactor's
  cells aren't in that tree.
- *What the fixture does now:* it hooks the disconnect (`HandlerChanged`), waits one dispatch, collects, then lays out
  the detached natives in the state a cell's growth leaves them in. It then removes the lists shown until then and lays
  them out one dispatch later, past the first batch's release.
- *A third path it found:* the removed list's controller is a generic type whose peer can't be constructed again.
  With the handler collected, the layout callback couldn't be marshaled (`Cannot construct an instance of the type
  ReorderableItemsViewController2`1`). The hold now keeps the handlers too.
- *Results* (×3 in both registries, no GC stress):

  | Seam | Mac Catalyst, locally | iPhone 6B8971B9 |
  |---|---|---|
  | `full` (the hold) | 6 of 6 pass | 6 of 6 pass |
  | `natives` | 6 of 6 crash (NRE) | the first execution failed (NRE), then the app ended |
  | `none` | 6 of 6 crash (NRE) | the first execution failed (NRE), then the app ended |
  | shared batch (`maui/diag-flakes-3-mac-shared`) | 6 of 6 crash (4 NRE, 2 the generic controller) | – |

  On Mac CI, ×10 in both registries: with the hold 20 of 20 passed (53256493318); `natives` crashed 20 of 20 (53256499009,
  all the generic controller); `none` crashed 20 of 20 (53256504449: 19 the generic controller, 1 NRE); the shared
  batch crashed 20 of 20 (53256510318: 17 NRE, 3 the generic controller).
- The iPhone's simulator runtime lost its system frameworks partway through (dyld: `Accelerate` not found under the
  cryptex mount), so it was rebooted under the lock and left booted.

**The injector (H2, M2, M6, M7, M8, M10, L1, L11).**
- *Lifetime (H2):* the injector releases and exits when its input ends or the app's process exits, caps a hold at
  10 s, and sits in the app's kill-on-close job object.
- *Window guard (M2):* each gesture names its window, and every frame checks that the window exists and that the
  foreground window is the app's; otherwise the gesture is cancelled.
- *Failures (M7):* the injector answers `error <id> <reason>`, its end fails every pending reply, and every wait is
  bounded.
- *Lift time (M6):* `LastLiftAt` reads the shared release QPC for the current gesture.
- *Location (M8):* `REACTOR_TOUCH_INJECTOR` (set by `run.ps1`) or the known bin path, otherwise in-process input.
- *CI (M10, L1):* the injector is in the Windows workflow's paths and in its Release build.

**Verification round 1 (at `a6a9e989c`).**
- *The injector's window guard:* on every frame, the window in front must belong to the app and share the target's
  root owner (`GA_ROOTOWNER`). A missing target fails closed. No window in front counts as unknown until 3 checks in
  a row.
- *The guard's fixture:* `Touch_InjectorWindowGuard_Windows`. A second app window in front cancels a held gesture
  ("another window of the app is in front"), and the main window in front lets it be released.
- *`StallMonitor`:* one token per monitor, a slim event per probe (no kernel handle), nothing waited on from the UI
  thread.
- *Replies:* each injector process has its own pending replies.
- *Windows:* the gate 53265492729 is green, with 425 passed and the guard fixture passing. The PR run 53265497494 had
  two failures, both collections in an oracle window: `Animation_Ports [controls]` ("WithAnimationAsync completed after
  25 ms", a 470 ms gen2; 1 in 99 logs) and `CarouselView_OwnCallCommands_Windows [controls]` (1034 ms). Every touch
  fixture passed, with no driver premise failure.

**Instruments.**
- M9: `StallMonitor` no longer joins its UI probe from the UI thread.
- M11, L4: the ballast control skips as inconclusive below 400 ms, and the collection must begin between the press
  and the release.
- M3: the marshal control's comment says it isn't discriminating.
- L5: the plain-MAUI nested characterization says its lists stay referenced.
- L6: the marshal diagnostics check `isKindOfClass:` before sending view selectors.

**Docs (M4, M5, L7):**
- spec 905 §4.12.3 deviation 19 and open item 1;
- spec 908 §2.2: the injector's protocol, lifetime, location and fallback, the runner's variables, and the diagnostic
  lines;
- specs 900 and 901 §16.

**Evidence.**
- *Headless:* `Reactor.Maui.Tests` 2704 of 2704 and `Reactor.Maui.Engine.Tests` 92 of 92 (en-US; under this Mac's
  Dutch locale, two `InteractionTests` format `1,5`, which is pre-existing and unrelated).
- *Windows at `7317596a7`:* the PR run 53235241360, gates 53235307394, 53235313165 and 53235319262, and a further
  dispatch, 53240024070: 5 of 5 green, no touch-driver premise failure, the injector used throughout,
  `Pinch_CollectionsMidGesture_Windows` passed (not skipped), and `CarouselView_MauiQuiet_Windows` passed 8 of 8
  executions. Too few runs to tell M6's effect on MauiQuiet's rate (1 failure in 48 executions in the 24 injector runs before).
- *Apple:* at `7317596a7`, the PR run 53235241310 passed Mac Catalyst and the build. iOS failed one fixture, below.
  At `a6a9e989c`, the PR run 53265497474 is green: Mac Catalyst 368 passed, 98 skipped, with the interop leg 23
  passed; iOS 358 passed, 108 skipped. No managed exception reached Objective-C, and the nested fixture passed in both
  registries on both platforms.
- *A new single occurrence, not this PR's code:* iOS `Characterize_ShellFlyout_PageChange` timed out in the PR's CI at
  `7317596a7` (53235241310). The main thread didn't answer for 30 s, 2.1 s into the Locked case's push, with no
  collection. It had 0 failures in 67 earlier iOS executions and passed at the two heads before. It touches no removed
  Reactor view (its pages are MAUI's to disconnect). Recorded; open if it recurs.
- *Also open:* `CarouselView_Reload_Windows`. The Windows carousel leak and `Interaction_Pan_Values`' first-update
  clock were open here; PR #45 fixed both (next section).

### Fixed by PR #45 (integration-4): the Windows carousel leak and the pan's first-update clock

PR #45 (`maui/windows-carousel-leak`, gated at `a09382810`) was built on integration-3 alongside this round, and its
spec notes (908 W48b) leave these two entries to the integration that takes both. That is integration-4
(`docs/reports/2027-01-02-integration-4.md`).

**The Windows carousel leak: fixed (spec 908 AB38).**
- *The native root.* The port set a `Func<bool>` on the carousel view's owners (`MauiWriteOwners.Neutralizing`) that
  captured the port, and `Dispose` never reset it. The view, held from the native side through the XAML tree, kept its
  port and through it the native list, the handler and the fixture's context, with no managed root (the heap dump's
  `gcroot` above). A seam bisection (53236352699, 53238547559) collected only with the delegate never set or no port.
- *The fix.* The view holds no reference to its port: the handler's `ScrolledOpen` asks the controller's current port
  whether MAUI's answer is neutralized (PR #45's review L7; the first fix reset the delegate at `Dispose`).
- *The fixture,* `CarouselView_Unmounted_IsCollected_Windows` (6 mounts and unmounts, a forced full collection, plain
  MAUI's carousel as the positive control): 6 of 6 alive before (53236253207), 0 of 6 after (53239977921, 53239987466,
  and after L7 53278417696). Mutants: "no reset" 6 of 6 alive (53240514074), "the port keeps a view back-reference" 6
  of 6 (53278409097).
- *The suite's census* (this round's leak census): 58 of 445 fixture contexts alive at the end, 45 of them carousel
  fixtures, 490,625 GC handles and a 52 MB heap (53240024070), against 13, none a carousel, 191,080 handles and 22 MB
  with the fix (53240032918). So the late carousel block no longer runs at 400–580k handles.
- *Gate:* #45's Windows gate ×3, 430/41/0 each (53278427078, 53278437975, 53278448046), the carousel fixtures 48 of 48.

**`Interaction_Pan_Values`' first-update clock: fixed (spec 908 W48b, W48c).**
- *The product part* (the "proposed fix" above): an update made before the pan's pointer moved waits for the move that
  caused it (at most 100 ms, `PanMoveWait`) and takes the tracker's velocity, timed by `PointerPoint.Timestamp`. After a
  stall XAML raises that move before the manipulation's `Started`, so the pointer's latest move since its press, once
  it reaches the update's translation, is that move. Only an update no move completes is timed by the handling clock,
  from its own press to its own handling.
- *Positive control,* `Interaction_PanVelocity_UIStall_Windows` (a background thread's `SendInput` at 0.3 DIP/ms, the
  UI thread blocked 450 ms right after the press): 0.028–0.031 before (53238133468, 53238143940); 0.43–0.60 for the
  input's timestamped 0.41–0.60, the steady stretch 0.3, after (53249697045, 53249706121). Device mutants "no
  pre-session move" (0.038, 53249715583) and "the handling clock" (0.031, 53249725493) fail.
- *Residual, accepted (W48c):* `SendInput` stamps the press 17–30 ms late of the moves, so the first update can read up
  to about 2× the finger's speed for a 60 ms step. `Interaction_Pan_Values` counts the estimated deliveries: none for
  its 60 and 75 ms steps, at most one for its 16 ms steps. A hardware mouse's, touch's and pen's press are phase 9's.
- *The driver part* (the mouse driver paused mid-drag by a collection) is not #45's: `WinInput.Drag` still paces
  `SendInput` in the app, with no gap check of its own. A failure whose pointer trace shows an unintended gap between
  moves (615 ms in the run above) is still the driver's, not the product's; routing `WinInput.Drag` through the injector
  process is the remaining step.

integration-4's Windows measurement (10 default suites with both #43's injector and #45's fix) is in its report.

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

Since round 3, the runner itself (in-tree, on every platform) reads these variables:
- `REACTOR_DEVICE_TEST_REPEAT`: the selected fixtures *n* times in one process.
- `REACTOR_GC_STRESS_MS`: a full collection every *n* ms from a background thread.
- `REACTOR_MARSHAL_DIAG=1`: Apple's registry of connected layout natives, for the marshal diagnostics.
- `REACTOR_RELEASED_HOLD=natives|none`: the removed-view hold's mutants.
- `REACTOR_MARSHALED_EXCEPTION_TRAP=1`: keeps AppKit's trap instead of the test host's abort.
- `REACTOR_TOUCH_INJECTOR`: the injector's path, or `inprocess`, the mutant.

`run.sh` passes them to Mac Catalyst (`open --env`) and to the iOS simulator (`SIMCTL_CHILD_`), and the Windows app inherits them from `run.ps1`. The round-3 diagnostic branches `maui/diag-flakes-3-mac` (`maui.yml` inputs `filter`, `repeat`, `gcms`, `trap`, `viewhold`) and `maui/diag-flakes-3-leak` (a heap dump and `gcroot` after a filtered Windows run) aren't for merge.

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
| `MenuBar_RetainedTokens_Windows` | windows | between-passes | 2026-12-09 15:28 | [48336812069#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48336812069/attempts/1) | 148420042555 | `b26c0e6ff` | `maui/phase-04fg-merge` | [direct] | b pushed over a: SendInput Ctrl+J … clicks [] |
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
| `ScrollView_ScrollToAnElement_Superseded` | ios | same-sha | 2026-12-09 02:43 | [48204115722#2](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48204115722/attempts/2) | 147997106207 | `c6d1bdba3` | `maui/phase-04g-windows` | [direct] | the superseded scroll's result: expected <False>, got <True> |
| `ScrollView_ScrollToAnElement_Superseded` | ios | rerun | 2026-12-09 17:35 | [48345650114#2](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48345650114/attempts/2) | 148516370581 | `f9b537c81` | `maui/phase-04fg-merge` | [direct] | the superseded scroll's result: expected <False>, got <True> |
| `Animation_CellsReuse` | maccatalyst | rerun | 2026-12-09 07:06 | [48248912659#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48248912659/attempts/1) | 148114921908 | `d8d2c4c35` | `maui/phase-04f2-interop2` | [controls] | [ReuseItemTrees] a tween survived a retirement or rebind: item 98 0.3 |
| `Animation_CellsReuse` | maccatalyst | same-mechanism | 2026-12-09 11:43 | [48293481340#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48293481340/attempts/1) | 148266994006 | `4a8a9e69c` | `maui/phase-04g2-desktop` | [direct] | [ReuseItemTrees] a tween survived a retirement or rebind: item 98 0.3 |
| `CarouselView_RefScrollTo` | maccatalyst | same-signature | 2026-11-28 04:58 | [46109960641#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/46109960641/attempts/1) | 140871079400 | `1a8d88c6b` | `maui/phase-04c4-carousel` | [controls] | the ref command is reported once: expected <3>, got <> |
| `CarouselView_RefScrollTo` | maccatalyst | same-sha | 2026-12-09 02:06 | [48201596558#2](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48201596558/attempts/2) | 147984868692 | `922985c16` | `maui/phase-04fg-merge` | [controls] | the ref command is reported once: expected <3>, got <> |
| `Dialogs_Prompt_ReportsTheTextTyped` | ios | same-signature | 2026-12-10 23:36 | [48653774391#2](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48653774391/attempts/2) | 149600216948 | `75142e5d8` | `maui/phase-04g2-desktop` | — | timed out after 30 s |
| `Dialogs_Prompt_ReportsTheTextTyped` | ios | same-sha | 2026-12-11 03:09 | [48703674658#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48703674658/attempts/1) | 149709331970 | `777cea4e5` | `maui/phase-04f2-interop2` | — | timed out after 30 s |
| `Characterize_Win_W9_TabOrder` | windows | between-passes | 2026-12-08 13:11 | [48067425522#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48067425522/attempts/1) | 147480994818 | `dd176b7be` | `maui/phase-04g-windows` | — | programmatic keyboard focus took (positive control for the traversal) |
| `Characterize_Win_W9_TabOrder` | windows | between-passes | 2026-12-08 20:49 | [48158181197#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48158181197/attempts/1) | 147803190645 | `7dd7c0828` | `maui/phase-04g-windows` | — | programmatic keyboard focus took (positive control for the traversal) |
| `CollectionView_OverlappingSelection_User` | windows | between-passes | 2026-12-07 20:59 | [47917697653#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47917697653/attempts/1) | 146972021492 | `dacab8f1b` | `maui/phase-04g-windows` | [direct] | exactly the user's selection, and no report from the repair: expected <b>, got <> |
| `CollectionView_OverlappingSelection_User` | windows | between-passes | 2026-12-07 21:21 | [47921902972#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47921902972/attempts/1) | 146986861094 | `036622d40` | `maui/phase-04g-windows` | [direct] | exactly the user's selection, and no report from the repair: expected <b>, got <> |
| `Dialogs_OnAModalOpenedAfterAnEarlierDialog_IsShownOnItPromptly` | ios | between-passes | 2026-11-26 03:39 | [45750281834#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45750281834/attempts/1) | 139676130297 | `49875454b` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the native dialog to be shown |
| `Dialogs_OnAModalOpenedAfterAnEarlierDialog_IsShownOnItPromptly` | ios | between-passes | 2026-11-26 03:56 | [45752002280#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45752002280/attempts/1) | 139681915567 | `2876f6b31` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the native dialog to be shown |
| `Dialogs_RequestedDuringANavigation_WaitForIt` | ios | between-passes | 2026-11-26 03:39 | [45750281834#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45750281834/attempts/1) | 139676130297 | `49875454b` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the native dialog to be shown |
| `Dialogs_RequestedDuringANavigation_WaitForIt` | ios | between-passes | 2026-11-26 03:56 | [45752002280#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45752002280/attempts/1) | 139681915567 | `2876f6b31` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the native dialog to be shown |
| `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | ios | between-passes | 2026-11-26 03:39 | [45750281834#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45750281834/attempts/1) | 139676130297 | `49875454b` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the native dialog to be shown |
| `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | ios | between-passes | 2026-11-26 03:56 | [45752002280#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45752002280/attempts/1) | 139681915567 | `2876f6b31` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the native dialog to be shown |
| `Dialogs_TwoQueued_AreNeverShownAtOnce` | ios | between-passes | 2026-11-26 03:39 | [45750281834#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45750281834/attempts/1) | 139676130297 | `49875454b` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the second dialog to be shown |
| `Dialogs_TwoQueued_AreNeverShownAtOnce` | ios | between-passes | 2026-11-26 03:56 | [45752002280#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45752002280/attempts/1) | 139681915567 | `2876f6b31` | `maui/phase-04b3-dialogs` | — | timed out after 5000 ms waiting for the second dialog to be shown |
| `SwipeView_OpenCloseThroughARef` | windows | between-passes | 2026-12-08 01:08 | [47960046367#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47960046367/attempts/1) | 147119774422 | `81e3e0ecf` | `maui/phase-04g-windows` | [controls] | timed out after 5000 ms waiting for it to close again |
| `SwipeView_OpenCloseThroughARef` | windows | between-passes | 2026-12-08 04:57 | [47990427960#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47990427960/attempts/1) | 147221086242 | `163ad5b2b` | `maui/phase-04g-windows` | [controls] | timed out after 5000 ms waiting for it to close again |
| `Transition_EnterExit` | ios | same-mechanism | 2026-12-07 19:33 | [47900702881#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47900702881/attempts/1) | 146913721968 | `81751186f` | `maui/phase-04g-windows` | [controls] | VStack: the exit is playing at 250 ms (opacity 0) |
| `Transition_EnterExit` | ios | between-passes | 2026-12-08 19:09 | [48137767956#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48137767956/attempts/1) | 147730797208 | `122b2694a` | `maui/phase-04g-windows` | [controls] | Grid: the exit is playing at 250 ms (opacity NaN) |
| `Transition_EnterExit` | ios | between-passes | 2026-12-08 19:09 | [48137767956#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48137767956/attempts/1) | 147730797208 | `122b2694a` | `maui/phase-04g-windows` | [direct] | VStack: the exit is playing at 250 ms (opacity NaN) |
| `Animation_ThemeMidTween` | windows | same-sha | 2026-12-08 22:46 | [48179867631#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48179867631/attempts/1) | 147879626056 | `6780cc5f1` | `maui/phase-04fg-merge` | [direct] | the themed opacity didn't animate under its host's configuration (2 mid-way frames) |
| `Echo_CoercedWrites_ShowTheCoercedValue_AndReportNothing` | windows | rerun | 2026-12-10 02:56 | [48460526623#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48460526623/attempts/1) | 148859442667 | `d286bbbc1` | `maui/phase-04fg-merge` | [controls] | phase 1: the coerced values: expected <… entry 'abc' / 'abc' …>, got <… entry 'abcdef' / 'abcdef' …> |
| `Entry_InputBeforeRender` | windows | same-sha | 2026-12-08 23:24 | [48186361657#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48186361657/attempts/1) | 147902333266 | `aa2f14053` | `maui/phase-04fg-merge` | [direct] | each real keystroke reported once and answered: [laterab], field 'LATERAB' |
| `Flow_Layouts` | windows | same-sha | 2026-12-08 05:39 | [47995951862#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47995951862/attempts/1) | 147239222448 | `6cbed8a5c` | `maui/phase-04g-windows` | [controls] | a flip to RTL equals a fresh RTL mount: |
| `Flow_Walk` | windows | same-sha | 2026-12-08 20:06 | [48149914995#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48149914995/attempts/1) | 147773940550 | `f90afc717` | `maui/phase-04g-windows` | [controls] | every realized cell takes the clear: every on-screen row reads left, and there is one: right ×10 |
| `Gate_CarouselView_RestDetection` | ios | rerun | 2026-12-06 03:11 | [47601976206#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47601976206/attempts/1) | 145932017987 | `d9f7ef0d3` | `maui/phase-04e-desktop` | — | the animation passed through several distinct offsets before landing (1; positive witness: it moved frame by frame) |
| `NavigationStack_TwoStacks_ShareTheWindowsModalStack` | ios | rerun | 2026-11-25 00:01 | [45514660132#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45514660132/attempts/1) | 138871186266 | `d3514dce0` | `maui/phase-03a-rehost` | — | timed out after 5000 ms waiting for the second stack to load |
| `Shell_FlyoutBehaviors_DeclaredOpen` | windows | same-sha | 2026-12-09 09:50 | [48274854504#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48274854504/attempts/1) | 148201848544 | `dc0549d99` | `maui/phase-04g2-desktop` | [direct] | Locked to Flyout: settled as expected (no (x -320, hit nothing), presented True, reports []) |
| `Animate_RenderMidTween` | ios | between-passes | 2026-12-08 19:09 | [48137767956#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/48137767956/attempts/1) | 147730797208 | `122b2694a` | `maui/phase-04g-windows` | [controls] | the tween kept moving after the renders |
| `Border_Geometry` | ios | between-passes | 2026-12-03 18:37 | [47175880918#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47175880918/attempts/1) | 144501463409 | `911b424fe` | `maui/phase-04d3-a11y` | [controls] | timed out after 30 s |
| `CollectionView_SelectionInItems_Recycling` | ios | between-passes | 2026-12-03 18:37 | [47175880918#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47175880918/attempts/1) | 144501463409 | `911b424fe` | `maui/phase-04d3-a11y` | [direct] | a cell instance showed two different items (identity witness) |
| `Echo_InputAfterUnmount_IsNotReported` | windows | between-passes | 2026-12-07 19:38 | [47901715070#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47901715070/attempts/1) | 146916138623 | `a009d01f8` | `maui/phase-04g-windows` | [direct] | input while mounted: expected <entry before>, got <entry before, entry a> |
| `Geometry_Presented` | windows | between-passes | 2026-12-07 22:04 | [47929952373#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47929952373/attempts/1) | 147015405034 | `3b1391a1e` | `maui/phase-04g-windows` | [controls] | the tween ends at its target: expected 100 ± 1, got 69.67 |
| `Inclusion_Readback_Interaction` | windows | between-passes | 2026-12-08 02:35 | [47972041203#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47972041203/attempts/1) | 147160243545 | `a38e9887f` | `maui/phase-04g-windows` | [controls] | 2 final states differ from a fresh mount: |
| `Theme_SameFrame` | windows | between-passes | 2026-12-08 01:58 | [47967025264#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/47967025264/attempts/1) | 147143315276 | `c7353260a` | `maui/phase-04g-windows` | [controls] | Reactor's frame equals MAUI's: expected <0>, got <1> |
| `WebView_CommandsThroughARef` | ios | between-passes | 2026-11-27 19:31 | [46057280688#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/46057280688/attempts/1) | 140702720925 | `1d40396a1` | `maui/phase-04c3c-audit` | — | timed out after 10000 ms waiting for page 1 to load; events: [+0 ms show page 1 (web view page 3 in this process); +46 ms web view loaded] |
| `WebView_Navigations_AreAttemptedAndCompleted` | ios | between-passes | 2026-11-26 11:29 | [45810998151#1](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/45810998151/attempts/1) | 139878924566 | `726568590` | `maui/phase-04c-controls` | — | timed out after 10000 ms waiting for page 1 to load |
