# Phase 4g-2 gate: the desktop window features and desktop input on Windows (spec 908 §5)

4g-2 is the second third of phase 4g. 4g-1 made the MAUI renderer build and pass on Windows; 4g-2 gives it the desktop
window features and ports 4e-1's and 4e-2's desktop interaction to Windows:

- **Window properties** (WW): `WindowSpec` through `ReactorWindow.Update`, WinUI's names, in DIPs (Q-2 decided by
  W49).
- **The title bar** (WT): `TitleBar(...)` as a window portal to `Window.TitleBar`, with WT2's region contract by
  subtraction, `Restorable` and the durable repair.
- **Multi-window** (WM): `ReactorApp.OpenWindow`, `ReactorApp.Windows`, `Close()`, `Activate()`.
- **The menu bar on Windows** (WMB1b's host rule from W47; WMB1–WMB7 otherwise as 4g-1 left them).
- **Context menus and Tab order on Windows** (WCX1–WCX3 on WinUI's `ContextFlyout`, WK1–WK3 on `TabIndex`/`IsTabStop`,
  each with WCX2's restore rule); tooltips (WTT1) needed nothing.
- **Windows' back**: the title bar's back button asks `UseSystemBackButton`'s handlers once per back.
- **4e-1's interaction on Windows with real input** (WI3): `SendInput` for the mouse, `InputInjector` for touch.

The branch is `maui/phase-04g2-desktop` on #30's head (`4d628be7`; #30's later heads `adcb534d`, `2b0d6ab6` and
`f9b537c8` merged in as it moved). **No WinUI or core
change**: `git diff 4d628be7 -- src/Reactor src/Reactor.Core` is empty. Shared MAUI renderer code changed (the
interaction dispatch, drag sessions, `HandlerEvents`), so the four local device suites ran at the final head.

## Premises first

Before coding, the §3 premises 4g-2's rules cite were re-run on `windows-latest` (run `48239116795`: W3–W9, W17, W18,
W24, W26, W29, W32, 15 of 15 ok). All held. W32 added that `SendInput`'s right click raises nothing on a plain MAUI
recognizer (its buttons are primary-only) and that a slow `SendInput` drag drives WinUI's drag loop.

The implementation needed W47–W51 (`WindowsCharacterization4.cs`, on demand; spec 908 §5.6 has the table):

- **W47** decided WMB1b's host set: a `NavigationPage` or a Shell, not a Flyout's or a Tabs' `ContentPage`.
- **W48** decided WI3's pan and pinch: MAUI's Windows pan reports only a translation; WinUI's `Delta.Scale` is the
  fingers' ratio at any view `Scale`.
- **W49** decided Q-2: MAUI's window position and size are DIPs at 125 %.
- **W50, W51** settled `Interaction_DragDrop_Negotiation`'s last case: plain MAUI and Reactor both take the drop after a
  target is removed mid-drag, so the failure was the fixture's (below).

## Findings, fixes and tests

Every product fix has a headless test that fails without it (the mutant named), and where only a live WinUI control
shows it, a device fixture whose own mutant fails it on `windows-latest` (§ Mutation checks).

| # | Finding | Fix | Test |
|---|---|---|---|
| 1 | WW, WM, WT, WCX, WK, WMB1b and Windows' back didn't exist | built as spec 908 §5, deviations in §5.6 | `WindowFeatureTests` (22), `WindowsDesktopTests`, `WindowsBackTests`; device `Window_Spec_Windows`, `Windows_Second_ReactorWindow`, `TitleBar_Portal_Windows`, `TitleBar_Regions_Windows`, `MenuBar_Windows`, `TabOrder_Windows`, `ContextMenu_Windows`, `SystemBack_*` (6) |
| 2 | MAUI's Windows pan has no position or velocity (W48) | a pointer recognizer beside the pan feeds `PointerVelocity` (100 ms, DIP/ms) | `WindowsPan_TakesItsPositionAndVelocityFromThePointerThatCameFirst…`, `PointerVelocity_…`; device `Interaction_Pan_Values` |
| 3 | A pan's first `Changed` read velocity 0: WinUI raises the manipulation before the pointer move (device) | until a move arrives, the translation over the time since the press | `WindowsPan_BeforeAnyPointerMove_EstimatesTheVelocityFromThePress`; device `Interaction_Pan_Values` |
| 4 | A pinch at view `Scale` 2 reported 1.419 for ×2: Android's inversion applied (W48) | `PinchScaleIsRatio`: MAUI's value is the ratio | `WindowsPinch_TakesMauisValueAsTheRatio_AtAnyScale_AndWithAScaleWrittenMidPinch`; device `Interaction_Pinch_Values` |
| 5 | With the view's `Scale` written mid-pinch, the first build compounded to 10,476 and crashed the app (`0xC000027B`, `Interaction_Pinch_Dynamic`; found by the new crash breadcrumbs) | the compositor `Scale` doesn't affect `Delta.Scale`: taken as is | the same test (its "written mid-pinch" half); device `Interaction_Pinch_Dynamic` |
| 6 | A held mouse press that left a list cell and came back after a rebind reached the cell's next item (`Interaction_Recycle`) | a held press keeps its owner across `Exited` (`ButtonsDown`); a press released outside ends at the next event with no button down | `AWindowsMousePressThatLeavesAndReentersAcrossARebind_StaysAsPressOwners_UntilItsButtonIsUp`; device `Interaction_Recycle` |
| 7 | A disabled ancestor (a direct layout through its bridge too) didn't stop pointer, pan, pinch or drag input: a `TextBlock` has no enabled state, and MAUI's Windows gestures check `IsEnabled` only for a tap (`Interaction_Matrix`) | `GatesDisabledInput`: Reactor refuses input to a view MAUI reads disabled; a disabled drop target refuses natively | `WindowsDisabledAncestor_GatesPointerPanPinchAndDrag_InReactor_AndReEnabledItAllFlows`; device `Interaction_Matrix` |
| 8 | A drag source whose ancestor was removed, or whose drop unmounted it, never ended its drag: MAUI disposes the gesture manager when the view's window goes (`Interaction_DragDrop_Lease`: no terminal, sessions left) | `ObserveDragEnd`: WinUI's own `DropCompleted` on the element the drag started on | device `Interaction_DragDrop_Lease` (8 cases), `Retained_DragClaims` |
| 9 | On the direct registry (every platform), a replaced handler's new native got no context flyout or tab order: MAUI sets a direct view's `Handler` before creating its native (`ContextMenu_Windows [direct]`) | `HandlerEvents` reports the change once the native exists | `ADirectViewsHandlerChange_BeforeItsNativeExists_IsReportedOnceItDoes`; device `ContextMenu_Windows [direct]` |
| 10 | The title-bar fixtures timed out: `GetRegionRects` returned null for an empty set | `Read` treats null as empty | device `TitleBar_Portal_Windows`, `TitleBar_Regions_Windows` |
| 11 | WT2.6 (disconnect the owner's captured handler) had no failing test: Reactor's unmount disconnects a bar it renders | a direct test through `TitleBarRegions` | `WT2_6_WholeRemoval_DisconnectsTheOwnersCapturedHandler_AndOnlyIfItIsStillTheBars` (both mutants) |
| 12 | `SystemBackTests` failed on Windows CI: the back route defaults to the OS's | the tests pin Apple's and Android's route; `ResetRouting` | Windows CI's headless job |
| 13 | `XamlHostTests.N7`'s state-copy oracle had no sample for `TimeSpan` (the new `PressTime`) | a sample | the test itself |
| 14 | `ContextMenu_Windows` expected an earlier presentation's item to run nothing | CX4 binds an item to the owner and the record it showed: it runs that record; a retired declaration's runs nothing (both asserted) | device `ContextMenu_Windows` |
| 15 | `Interaction_DragDrop_Negotiation`'s final drop missed on Windows | the column was taller than the test window: the drop point was below its edge (WinUI's leave, then `None`); shorter on Windows, and the fixture checks the drop point is inside the window | device `Interaction_DragDrop_Negotiation`; W50, W51 |
| 16 | `Interaction_Pinch_Values` and `_Dynamic` reached no view: the contacts were outside the 240-wide view | 80 ↔ 160 on Windows | device |
| 17 | `Interaction_Recycle`'s drag case: WinUI's list doesn't scroll a cell away under an OLE drag | the drag's rebind replaces the item in place on Windows | device |
| 18 | `Windows_Second_ReactorWindow` didn't catch "unmount on `Deactivated`" | the first window to the front, the second must keep its tree (positive control: it was deactivated) | device, and its mutant (batch c) |
| 19 | `Interaction_DragDrop_Reactor` had no Windows readback of what leaves the process | WinUI's package formats read during the drag (`formats []`; positive control: a package with text reads `[Text]`) | device, and its mutant (batch b) |
| 20 | Two gate runs' `Interaction_Pan_Values [direct]` read velocity 0 for an update or two: WinUI raised one move to two listeners (one timestamp, leaving two samples at one time after a stall), and the mouse left the view during the pan, where it raised no more pointer events (no capture) while the manipulation went on, so the last updates kept a stale position | a sample repeated at one time is one sample, a sample that didn't move is none, both pointer paths read WinUI's one point (MAUI's `GetPosition(null)` needn't share its origin), and the two newest samples always count; while a pan runs, Windows follows its pointer on the window's content (`FollowPanPointer`, handled moves too), let go at the pan's end, its removal or the next move after its owner changed | `PointerVelocity_ASampleRepeatedAtOneTime_IsOneSample_AndAfterAPauseTheMoveCountsOverThePause`, `WindowsPan_FollowsItsPointerOutsideTheView_WhileItRuns_AndLetsGoAtItsEnd` (four mutants); device `Interaction_Pan_Values` |
| 21 | Android's `SystemBack_PageAndTabsRoots_TheCallbackIsEnabledOnlyWithAHandler` failed on the emulator: MAUI enables its back callback for any page type that overrides `OnBackButtonPressed` (`Page.HasBackButtonPressedOverride`), and 4g-2's new overrides on Reactor's content, tabbed and flyout pages and `ReactorPage` took Android's predictive back-to-home preview from a root with no handler | those overrides are compiled everywhere but Android (Windows needs them; Android routes the back through its own callback) | device `SystemBack_PageAndTabsRoots` on Android (the failing run is its mutant) |

**Open for the orchestrator** (spec 908 §5.6):

- **`InputTransparent` with MAUI 11.0.0** doesn't reach the `WrapperView` a background puts around a view (fixed
  upstream in MAUI 11.0.10). `Interaction_Matrix` asserts parity with plain MAUI's same tree there (both
  `[top pressed]`, for the view and its parent). Options: keep parity until the MAUI bump; a Windows port writing the
  container's `IsHitTestVisible` under G-14's rule; bump MAUI.
- **WT1's waiting bar** is an extension: a second bar waits and takes the slot when the first leaves.
- **WT2's retirement mutant** survives (the guards are redundant: the stale rects are cleared at retirement and the
  subtraction is idempotent); with every retirement guard off it is killed.
- **Drag and drop on Windows stays in process without Reactor code**, only because MAUI 11.0.0's `HandleDragStarting`
  never writes into WinUI's package (`sender is IViewHandler` can't hold). If MAUI fixes that, Reactor needs a Windows
  restriction; `Interaction_DragDrop_Reactor` would catch it.
- **MAUI defects, pending approval to file** (§9.4): the drag-package check; the pan's missing position and velocity;
  `IsEnabled` checked only for taps; `DropCompleted` lost with the view's window; the `InputTransparent` container (fixed
  upstream).

## Mutation checks

**Headless** (`~/.cache/devruns/4g2/mut/mutate.py`; each mutant rebuilds the test project and runs its oracle class):
every mutant at `691b993a`, then finding 20's six (the velocity tracker's four, the pan's follow's two): **44 mutants,
43 killed, 1 survived** (WT2's retirement guards, above).

| Rule | Mutants (all killed unless noted) |
|---|---|
| WT2 | containment attribution; restore over an unknown write; a subtraction making the set restorable; no repair trigger; recursion not suppressed; a repair after retirement, epoch check and unsubscribe off (**survived**, redundant); every retirement guard off; the baseline per bar; A's delayed cleanup writing while B owns |
| WT2.6, WT1 | the captured handler left connected; one disconnected though it serves another view; clear the slot unconditionally; last mount wins silently |
| WW, WM | write defaults instead of clearing; re-assert on every render; unmount on `Deactivated` |
| WCX2, WK | `ClearValue` always; restore over a newer owner; write the default instead of restoring; clean up the current endpoint after a handler change; the base port's page order on Windows |
| WMB1b, back | no diagnostic; a Flyout counted as a host; asked again by each page MAUI reaches |
| WI3 | no pan tracking; no first-update estimate; the estimate kept after a move; whole velocity history; a repeated timestamp kept as a second sample; a sample without movement kept; 0 after a pause; the pointer not followed outside the view; the follow never let go; Android's inversion on Windows; a written `Scale` taken back out; an exit ends a held press; a press released outside never ends; disabled not gated (pointer, pan, pinch, drag start, drop target); gated on every port |
| Direct views | a handler change reported before its native exists |

**Device** (spec 908 §7.2 premise 7; product mutants on throwaway branches `mut/4g2-a`, `-b`, `-c`, each aimed at a
different fixture, run filtered on `windows-latest`): **every targeted fixture failed, for its mutant's reason.**

| Batch (run) | Mutant → the fixture that failed |
|---|---|
| a (`48265515260`) | WCX2 `ClearValue` always → `ContextMenu_Windows` ×2 (the custom prior lost); WK3 page order → `TabOrder_Windows` ×2; WMB1b no diagnostic → `MenuBar_Windows` ×2; WW3 re-assert → `Window_Spec_Windows`; WT2 no repair → `TitleBar_Regions_Windows`; WI3 no estimate → `Interaction_Pan_Values` ×2; Android's inversion → `Interaction_Pinch_Values` ×2 (1.417 for 2); an exit ends a held press → `Interaction_Recycle`; no disabled gate → `Interaction_Matrix`; no `DropCompleted` observer → `Interaction_DragDrop_Lease`. **Survived:** "the captured handler left connected" → `TitleBar_Portal_Windows` passed (finding 11; replaced in batch c) |
| b (`48265519156`) | a direct handler change before its native → `ContextMenu_Windows [direct]`; a written `Scale` taken back out → `Interaction_Pinch_Dynamic` (crash `0xC000027B`); text written into WinUI's package → `Interaction_DragDrop_Reactor` ×2; back not routed through pages → all six `SystemBack_*`. **Survived:** "unmount on `Deactivated`" → `Windows_Second_ReactorWindow` passed (finding 18) |
| c (`48270937782`) | a proven rect in the view's own coordinates → `TitleBar_Portal_Windows` (0,0 against 570,0); unmount on `Deactivated` → `Windows_Second_ReactorWindow` (cleanup before close) |

**T4: the remaining §7.1 device mutants** (after the PR review, on the final code `0e8cf118`; throwaway branches
`mut/4g2-d` … `mut/4g2-i`, each run filtered to its target fixtures on `windows-latest`):

| Branch (run) | Mutant → the fixture that failed, and why |
|---|---|
| d (`48648542160`) | WW2 write the default instead of clearing → `Window_Spec_Windows` ("the undeclared minimum is cleared, not written as a default"); WM4 key by index (`InKeyWindow` takes `Application.Windows[0]`) → `Windows_Second_ReactorWindow` ("the second window's command, once": got nothing); WMB2 the Apple-only `Disabled` → `MenuBar_Windows` ×2 ("the disabled record's WinUI item is disabled"); WK1 the pre-KA4 endpoint (any `Control`) → `TabOrder_Windows` ×2 (the search bar's inner text box never gets its `TabIndex`); WCX1 items built once → `ContextMenu_Windows` ×2 ("the next opening reads the new records": got `Copy 1`); WT2 restore over an unknown write → `TitleBar_Regions_Windows` (the foreign rect lost at the whole removal) |
| e (`48648562261`) | WMB4 a retired build's token live → `MenuBar_Windows` ×2 ("the retired build's item runs nothing": got `copy 1`); WK2 write `0`/`true` instead of restoring → `TabOrder_Windows` ×2 ("no prior: WinUI's default comes back"); WT5 Reactor subtracting its live bar's rects → `TitleBar_Portal_Windows` ("MAUI's passthrough set holds the trailing button's rect") |
| f (`48648580180`) | WK2 touch `IsEnabled` → `TabOrder_Windows` ×2 ("IsEnabled's local value (MAUI's) untouched"); WT2 containment attribution (a rect inside the bar's band taken for MAUI's) → `TitleBar_Regions_Windows` ("the foreign rect survives Reactor's subtraction") |
| g (`48648598174`) | WT2 the baseline captured per bar → **survived** (`TitleBar_Regions_Windows` passed). Not discriminable on a device: MAUI's own install of each bar writes the window's set (W18.2), so the set is never `Restorable` when a bar is removed and no baseline, per bar or per window, is ever written there. Killed headless (`WT2_AThenBThenNone_…`, `WT2_BInheritsTheOriginalBaseline_…`), where a set can stay Reactor's own |
| h (`48648615832`) | WT2 a retired owner's cleanup writing → `TitleBar_Regions_Windows` ("A's delayed cleanup writes no region": got 1 write) |
| i (`48648634409`) | verification T5's oracle: velocity 0 after a pause past the window (`MoveVelocity`) → `Interaction_Pan_Values` ×2 (the deliberate stall's update "0 at move 6 → no stall") |

Headless, after the review: WM3's "unmount twice" at `Destroying` **survives as an equivalent mutant**
(`ReactorRoot.Unmount` returns at once when it has no tree, so a second call runs no cleanup; "unmount on `Deactivated`"
is the WM3 mutant that discriminates, killed on the device in batch c); WM4's "a destroyed window's title-bar record
kept" is **killed** (`WT2_TheWindowsDestroying_DropsTheRecord_AndItsRepair`); WMB4: dropping either retirement guard
alone survives (a retired build's tokens leave the live table *and* the build is marked retired, each enough),
dropping both is **killed** by six `MenuBarTests` and on the device (branch e).

## Windows gate

**Final code after verification round 1: `0e8cf118`** (docs and #30's CI-only `04da98a1` after it). Gate runs
`48648323740`, `48648349665` and `48648370572`, and at `75142e5d` (the same code, docs) the push run `48653761585` and
the pull request's `48653774400`: **369 passed, 58 skipped, 0 failed, five times**, gate mode. In each,
`Interaction_Pan_Values`' deliberate stall was matched on both registries (`0.034` at move 6, 526–527 ms), no natural
stall occurred, and `TabOrder_Windows` traversed `s3 → search → s1 → s3`. Before it, after the PR review, `206726fd`:
gate runs `48423053333`, `48423073354`, `48423092520`, PR `48423063511` and push `48423054097`, 369 / 58 / 0 five
times. The history follows.

**At `4a8a9e69`** (4g-2's final Windows code: finding 21, after it, compiles away on Windows) the dispatched gate runs `48293495563`, `48293511657` and `48293527014`, and the pull
request's run `48293481231`, each pass in gate mode: **367 passed, 58 skipped (all inventoried), 0 failed, no crash or
hang** (`mode: … gate True, filter ''`), the build job's Release build and headless tests on Windows green in each. The
default suite grew from 4g-1's 389 fixtures to 425; the 58 skips are the not-applicable rows and 4g-3's carousel rows:
**no `deferred-4g-2` row is left** (4g-1 left 21: the six `SystemBack_*`, `NavigationStack_TwoStacks`, 13
`Interaction_*` and `Retained_DragClaims`).

The runs before it, each read:

| Commit | Runs | Result |
|---|---|---|
| `a84279de` | `48265354934` | 367 / 58 / 0 |
| `691b993a` | `48274556792`, `48274572217`, `48274592076` | 367 / 58 / 0, three times |
| `dc0549d9` (#30's head merged) | `48274854504`, `48274872284`, `48274890374` | one run 365 / 58 / 2: `Interaction_Pan_Values [direct]` (finding 20) and `Shell_FlyoutBehaviors_DeclaredOpen [direct]` (the pane at x −320 500 ms after the wait saw it shown, under Locked → Flyout: the Shell flyout's presentation, untouched by 4g-2, not seen in the other 13 gate-mode runs); the other two 367 / 58 / 0 |
| `ebeb41a8` | PR run `48275558765` | 367 / 58 / 0 |
| `378db072` | `48285444366`, `48285461222`, `48285476767` | two 367 / 58 / 0; one 366 / 58 / 1: `Interaction_Pan_Values [direct]`, the pointer outside the view (finding 20's second cause) |

After finding 21 (Android-only code), the pull request's run at `7f9c14f5` (`48354312446`, merged with #30's head then)
passed 369 / 58 / 0 and the push run (`48354295512`) 367 / 58 / 0.

**At the merged head** (#30's `f9b537c8` in, 369 fixtures pass where 367 did: #30's `Inclusion_MovedOut` ×2):

| Commit | Runs | Result |
|---|---|---|
| `7f5b23bd` | gates `48364130199`, `48364151193`, `48364170539`; PR `48364146977`; push `48364130426` | 369 / 58 / 0 four times; `48364130199` 368 / 58 / 1 (`Interaction_Pan_Values [direct]`, one update at 0); `48364170539` 368 / 58 / 1 (`Transition_EnterExit [controls]`, "0 frames between start and rest": 4g-1's known stall row) |
| `730ff9cc` | (superseded: the next commit came first) | — |
| `3791a3a6` (before the review) | gates `48382976642`, `48382995629`, `48383016266`; PR `48382993157` | 369 / 58 / 0, four times, gate mode |
| `3791a3a6` | push `48382974766` | 368 / 58 / 1: `Interaction_Pan_Values [direct]`, one update of eight at 0 |

**After the PR review** (the review table below):

| Commit | Runs | Result |
|---|---|---|
| `a857ceba` (review fixes + #30's `be6df88d`) | gates `48413913152`, `48413934207`, `48413954360` | `48413913152` 369 / 58 / 0; the other two 368 / 58 / 1, `Interaction_Pan_Values [direct]`, each with T5's trace showing an injected-drag stall (the residual's cause); `48413934207`'s build job also failed `PageTests.ABackGesture_IsReportedAndAccepted` once (an unawaited pop) |
| `7b5b7d05` (a CS0219 fix for the other TFMs) | gates `48415615919`, `48415636501`, `48415659114`; PR `48415598852` | 369 / 58 / 0 three times; `48415636501` 368 / 58 / 1, `Interaction_Pan_Values [direct]`, a 525 ms stall in its trace |
| `206726fd` (the first stall oracle, the pop wait) | gates **`48423053333`, `48423073354`, `48423092520`**; PR **`48423063511`**; push **`48423054097`** | **369 / 58 / 0, five times**, gate mode; the build job green in each (headless 2,510 and engine 92 on Windows) |

**A residual, open:** `Interaction_Pan_Values [direct]` reads velocity 0 for one update of its 8 × 75 ms drag in about one
full gate-mode run in five (`378db072`, `7f5b23bd`, `3791a3a6`), never `[controls]`. Finding 20's three mechanisms are
fixed and each mutation-checked; the fourth isn't found. In isolation it doesn't happen: two filtered runs on a
diagnostic branch (`diag/4g2-pan`: `48394814237`, `48394833095`) drove the drag 40 times with every sample traced, 320
updates, none below 0.2 DIP/ms; and no move without movement was counted in any run (`WinIx.CountStillMoves`, 0 each
time). **That zero is not a measurement:** the positive control added for T5 (two `SendInput` moves to the resting
point) also reads 0 in every final gate run, so the instrument never showed it can count; nothing here rests on it. So it is a full-suite state or timing interaction on the hosted VM. The fixture's
check is kept (not weakened); the next step is the trace seam (diagnostic branch) in a full gate run.

**Explained after the review (T5).** With the pointer trace in the failure message, gate runs `48413934207`,
`48413954360` (at `a857ceba`) and `48415636501` (at `7b5b7d05`) each failed it once, and each trace shows one injected
75 ms step arriving 434, 484 and 525 ms late (`1589041.4 → 1589475.5`, `1756095.9 → 1756580.2`, `1670730.4 →
1671255.1`). The velocity over the stall is the pointer's true speed then: 19 DIP in 434 ms is 0.044 DIP/ms, printed as
"0" at one decimal, and below the fixture's band. The product's velocity is right; the oracle assumed the drag's
nominal speed. The fixture now holds an update below the band to the stall's own displacement over its time (a
differential oracle from the window's samples, within 25 %, at most one per stall); without a stall the band stands.

Finding 20's fix was verified by its mechanism, not by green runs: run `48293481903` logs the pan's last positions going
on to 300 (the view's edge is 240; before the fix they stopped at 281) with every velocity non-zero.

## Device suites (the four local devices)

**At the final code `0e8cf118`** (after the PR review and verification round 1, which changed shared code: the pan's
`PointerVelocity`, `DragSessions.OnDrop`, the focus-endpoint rule on Apple and Android, `TitleBar.Icon`, `WindowSpec`,
`OpenWindow`), under `BENCH_EXCLUSIVE` from the snapshot worktree, 23:32–01:24: **iPhone FBB64EA5 369 / 58 / 0, iPad
222A93E8 381 / 46 / 0, Android emulator-5560 373 / 54 / 0.** The local Mac Catalyst suite was not run, by the
orchestrator's decision: it hangs on MAUI's pre-existing `TemplatedCell2` defect, which #33 mitigates; Apple CI's Mac
job is the Mac evidence (below). The results before the review follow.

Under `BENCH_EXCLUSIVE`, from a snapshot worktree. At `4a8a9e69` (4g-2's product code then; after it only docs, #30's
`maui.yml`, and finding 21's Android-only change), and Android again at `7f9c14f5` with finding 21's fix:

| Device | 4g-2 |
|---|---|
| Mac Catalyst | **354 passed, 71 skipped, 0 failed** at `4a8a9e69` (frames rendered: the animation fixtures ran) |
| iPhone FBB64EA5 | **367, 58, 0** at `4a8a9e69` |
| iPad 222A93E8 | **379, 46, 0** at `4a8a9e69` |
| Android emulator-5560 | 370, 54, **1** at `4a8a9e69`: `SystemBack_PageAndTabsRoots_TheCallbackIsEnabledOnlyWithAHandler` (finding 21); **371, 54, 0** at `7f9c14f5` |

The skips include 4g-2's Windows-only fixtures (`Window_Spec_Windows`, `TitleBar_*_Windows`, `MenuBar_Windows`,
`TabOrder_Windows`, `ContextMenu_Windows`, `Windows_Second_ReactorWindow`), which skip off Windows by design. Finding
21's fix compiles away on every platform but Android, so the Apple and Windows binaries at `7f9c14f5` are `4a8a9e69`'s.

**At the merged head `7f5b23bd`** (#30's `f9b537c8` with its MF1/MF2 product fix): Mac Catalyst **356 / 71 / 0**, iPhone
**369 / 58 / 0**, iPad **381 / 46 / 0**, Android **373 / 54 / 0** (19:20–21:47). After it only Windows' velocity
tracker changed (`3791a3a6`), which no other platform runs.

## Performance

**Windows paired benchmark** (spec 908 §7.3, run `48262524941`: `paired.py`, 9 rotated quadruplets after 2 warm-ups on
one `windows-latest` runner; baseline #30's product `4d628be7`, candidate `9ccba985`, one harness): **the gate passes.**
Every metric within tolerance, baseline against baseline within tolerance everywhere, and the injected candidate failed
adequately on every metric the injection reaches. The product changed after `9ccba985` only in Windows' pan (finding
20: the pointer tracker and the pan's follow, both behind `TracksPanPointer`), which no benchmark leg runs.

| scenario | controls render / alloc | direct render / alloc | T (render) |
|---|---|---|---|
| Mount (1,000 rows) | −0.2% / +0.0% | −0.4% / −0.0% | 5.7%, 4.1% |
| UpdateAll | +0.2% / +0.0% | +0.7% / +0.0% | 3.0%, 3.0% |
| UpdateOne | +0.5% / +0.0% | −0.5% / +0.0% | 9.3%, 3.8% |
| Reverse | +0.0% / +0.0% | −1.2% / +0.0% | 3.0%, 3.0% |

Layout moved by −6.8% to +0.7% (UpdateOne direct's −6.8% is faster). Unproven power, listed and not counted: every
layout metric and UpdateOne's render and allocations (the per-projection injection can't lift them).

**PF6, the desktop legs, pass** (the same run, two runs under rule 1):

- **The title-bar portal:** an equal render's native writes **0** (gated exactly), a changed title's 1 (the positive
  control), in both runs.
- **A second window's open-to-first-render** (reported): 46.0 and 45.5 ms over 3 opens each.
- **The menu-bar replacement:** Reactor 0.97 / 0.96 ms and 816,096 B against the hand-built MAUI comparator's 0.83 /
  0.84 ms and 737,192 B, within the bounds (1.54 / 1.55 ms, 921,490 B); an equal render allocates 40 B, the floor.
- **The keyboard order on Windows' endpoints** (reported): 200 native writes per reversal of 200 entries (WK1 writes
  each endpoint; Windows has no page order to own).

**The animation and look budgets** miss the same two rows on Windows that 4g-1 recorded as pre-existing on the hosted
VM (the 4g-1 report, decided: no Windows allowances, phase 9's perf audit): the direct registry's unanimated cell rebind
(+1.3 and +2.7 points over its 3% tolerance) and the look leg's controls/UpdateAll render (+15.2% and +14.8% against
10%; 4g-1's baseline measured +20.4% and +19.1%). Everything else passes, the per-tick, fling, retirement, theme-switch,
styled Mount and Reverse rows included. **Both rows are the baseline's too**, measured at the final code:

| Row (rule 1: two runs) | baseline `4d628be7` | candidate `4a8a9e69` | run |
|---|---|---|---|
| the unanimated cell's rebind, controls (≤ 3%) | +5.1%, +4.6% | +5.6%, +4.6% | `48308123840`, both arms interleaved on one runner |
| the same, direct (≤ max(3%, 2s)) | +3.1%, +3.9% | +4.6%, +2.5% (within 3.5%) | the same |
| look: controls/UpdateAll render (≤ 10%) | +18.5%, +21.1% | +15.2%, +14.8% (run `48262524941`) | `48308138763`, the baseline product with this harness |

4g-2 changes neither path (a cell's rebind and an update of styled hosts run no interaction, window or title-bar code).

## Shipping gate

**At the final code `0e8cf118`**, under `BENCH_EXCLUSIVE`, `REACTOR_SHIP_PUBLISH=1` for the NativeAOT and trimmed legs:
**all 9 legs exit 0, `failures=0` in each, 0 IL warnings** (pack, headless, C# and XAML on Mac Catalyst, C# on the
iPhone, Mac and iPhone AOT, Android and Android trimmed). One process note: the gate's wait for a running Mac suite
matched another agent's queued lock request (its arguments name `run.sh maccatalyst`) and stalled after the headless
leg; the remaining legs ran in the same hold. Before the review:

At `7f9c14f5` (the snapshot, packed fresh: `0.0.0-ship.20261209182318`), under `BENCH_EXCLUSIVE`, with
`REACTOR_SHIP_PUBLISH=1` for the NativeAOT and trimmed legs: **all 9 legs exit 0 with `failures=0` and 0 IL warnings**:

| Leg | Checks |
|---|--:|
| pack | ✅ |
| headless | 12 / 12 |
| C# Mac Catalyst | 24 / 24 |
| XAML Mac Catalyst | 14 / 14 |
| C# iPhone | 24 / 24 |
| NativeAOT Mac Catalyst | 22 / 22 |
| NativeAOT iPhone | 22 / 22 |
| C# Android | 24 / 24 |
| trimmed Android | 22 / 22 |

**Again at the merged head `7f5b23bd`** (packed fresh, `0.0.0-ship.20261209214711`): the same 9 legs, every one exit 0,
`failures=0`, 0 IL warnings (21:47–21:52).

## Apple CI

`maui.yml` on the pull request (the merge of the branch into #30's head):

| Head | Run | Build | Mac Catalyst | iOS |
|---|---|---|---|---|
| `4a8a9e69` | `48293481340` | ✅ | 354 / 70 / 1: `Animation_CellsReuse [direct]` (item 98 at 0.3); its rerun 354 / 70 / 1 (item 99) | 344 / 80 / 1: `CollectionView_RefsInItemComponents_FollowTheirCells [controls]` (the CI simulator recycled no cell, 4g-1's known row); its rerun **345 / 80 / 0** |
| **`bb8b172c`** | `48321420819` | ✅ | **355 / 70 / 0**, interop leg 5 / 5 | 344 / 80 / 1: `Transition_EnterExit [controls]` (opacity NaN at 250 ms, 4g-1's known iOS CI row); its rerun **345 / 80 / 0** |
| `7f5b23bd` (merged head) | `48364146912` | ✅ | **357 / 70 / 0**, interop 5 / 5 | **347 / 80 / 0** |
| `3791a3a6` (before the review) | `48382993236` | ✅ | cancelled by a docs push | ✅ |
| `b761a3ac`, `a857ceba`, `7b5b7d05` | `48403812831`, `48413909099`, `48415598889` | cancelled by the next push each time | | |
| `1b7019c0` (`206726fd`'s code) | `48430983282` | ✅ | 357 / 70 / 0 + interop 5 / 5 on the rerun (the first attempt hit the 4200 s alarm in `Flow_Walk [controls]`, #30's known frame-starved stall) | 347 / 80 / 0 |
| `75142e5d` (`0e8cf118`'s code) | `48653774391` | ✅ | **357 / 70 / 0**, interop 5 / 5 | 346 / 80 / 1: `CollectionView_RefsInItemComponents_FollowTheirCells [controls]` (the CI simulator recycled no cell, the known row); its rerun 344 / 80 / 3: the same row, `CollectionView_SelectionInItems_Recycling [direct]` (recycling again) and `Dialogs_Prompt_ReportsTheTextTyped` (a 30 s timeout). None runs 4g-2's changed code; all three pass on the local iPhone and iPad at `0e8cf118` |
| **`b079d9ce`** (`0e8cf118`'s code, #30's CI-only `04da98a1`) | `48690180662` | ✅ | **357 / 70 / 0** + interop 5 / 5 on the rerun of its failed job; the first attempt hit the 4200 s alarm stalled in `Characterize_ShellFlyout_LeaveDisabledTiming` (#214; 213 had passed) and its interop leg was cancelled at the job limit, recorded as the CI Mac's known stall | **347 / 80 / 0** on the rerun; the first attempt 346 / 80 / 1, the known `CollectionView_RefsInItemComponents_FollowTheirCells [controls]` row |

`Animation_CellsReuse [direct]` on the CI Mac: 2 failures in 3 full runs on this branch against none in #30's 7 (a
tween's dimmed 0.3 on a cell rebound to item 98 or 99). 4g-2 changes no code that runs in it (a direct label in a
reused cell, with `.Animate`: no interaction, window, title-bar or handler-event code). An A/B on the CI Mac with only
the four `Animation_Cells*` fixtures passed on both (`48312444958` this branch, `48312482202` #30), the final head's
full run passes it, and the local Mac passes it. Recorded as a timing-dependent failure of a rebound cell's tween retirement on
the hosted Mac, for phase 9's flake work; not fixed here.

## PR review of #32 (pr-review: 7 Claude dimensions and a gpt-6.1-sol cross-check)

0 critical, 0 high, 21 medium, 14 low. Fixed at `cd8c21b4` (merged with #30's `be6df88d` as `a857ceba`). Every
product fix has a headless test that fails without it; the mutant column is the headless mutation run (one mutant
per fix, applied to the product line, the oracle class rebuilt and run).

| Finding | Fix | Test (mutant → result) |
|---|---|---|
| M1 the size written before old bounds relax (Windows clamps it, never re-applied) | `WindowSpecWriter.Apply` writes in two passes: relaxing bounds (cleared, a lowered minimum, a raised maximum), then the size and position, then tightening bounds | `WW_BoundsThatRelaxAreWrittenBeforeTheSize_AndBoundsThatTightenAfterIt` (all bounds after the size → KILLED); device `Window_Spec_Windows` WW.6/WW.7 (lower the minimum and shrink, raise the maximum and grow) |
| M2 a target disabled after its accepted drag-over still dropped and committed | `OnDrop` refuses when `InputDisabled`; the post-enter re-check counts it too | `WindowsDisabledAfterAnAcceptedDragOver_TheDropRunsNothingAndCommitsNothing` (KILLED); `WindowsATargetItsOwnEnterDisabled_IsStale_AndItsDropRunsNothing` (re-check without `InputDisabled` → KILLED) |
| M3 `OpenWindow` had no registry: a second window always rendered with Controls | optional `ElementHandlerRegistry? registry = null` on both overloads, never inherited | `WM_OpenWindow_RendersWithTheRegistryItIsGiven_AndControlsWithoutOne` (registry dropped → KILLED) |
| M4 install/remove cycles leaked a native `RegionsChanged` handler and a `Destroying` handler | the record keeps its `Destroying` handler and removes it in `Drop`; Windows' `Source` attaches `RegionsChanged` only while `Changed` has a subscriber | `WT_InstallRemoveCycles_LeaveNoRegionOrDestroyingSubscriptionBehind` (handler kept → KILLED); the native half compiles on Windows and runs in `TitleBar_Regions_Windows` |
| M5 a pan held still, then released, ended with its earlier velocity | `PointerVelocity` keeps the latest time even for a sample without movement; resting past its 100 ms window is velocity 0; the follow also sees the release | `PointerVelocity_APointerHeldStillLongerThanTheWindow_IsAtRest_AndItsReleaseEndsAtZero` (KILLED) |
| M6 another touch or the mouse moved the pan | the press's pointer owns the tracker (`Press`, `Add(pointer, …)`); `TrackPointer` returns null for another pointer and `Interaction` ignores it; the follow filters by it | `PointerVelocity_ThePressesPointerOwnsTheTracker_AndAnotherPointersSamplesAreRefused` (KILLED); `WindowsPan_AnotherPointersEvent_DoesNotMoveThePan` (refusal ignored → KILLED) |
| M7 Windows' focus endpoint ignored KA4 | `WindowsFocus.Endpoint`: no layout, content host or scroll view (shared `FocusEndpoints.IsContainer`, also used by Apple and Android); a `SearchBar`'s `AutoSuggestBox` text box, re-resolved at the native's `Loaded` | `KA4_ALayoutAContentHostOrAScrollView_IsNeverAFocusEndpoint_AControlIs` (no container excluded → KILLED; dropping only `IScrollView` is an equivalent mutant: MAUI's `IScrollView` is an `IContentView`); device `TabOrder_Windows` WK.5 (the Windows call site) |
| M8 `.Icon(string)` always `FromFile`; `.Icon(null)` bound to the string overload | `.Icon(string?)` reads as `Image(string)` (`http`/`https` → `FromUri`), null shows none | `WT_IconFromAString_IsReadAsImageReadsIt_AndIconNullClearsIt` (always `FromFile` → KILLED; null as a file → KILLED). A first attempt with `OverloadResolutionPriority` made the string overload unreachable (MAUI's implicit `string → ImageSource`); its mutant survived and showed it |
| M9 `ManualPosition` without WinUI's `StartPosition` | `WindowSpec.StartPosition` (`Default`, `Manual`, WinUI's values) and WinUI's invariant in `Validate` | `WW_AnInconsistentSpec_IsRefused` (invariant off → KILLED), with a positive control |
| M10 read `ManipulationDelta` instead | evaluated, **not adopted** in 4g-2: reasons in spec 908 §5.6.1 and beside W48; the first candidate if T5's trace points at the pointer samples | — |
| T1 InputTransparent parity passed with two lost clicks | positive control: plain MAUI's tap reached its top view | device `Interaction_Matrix` (Windows) |
| T2 the Shell back fell back to a programmatic back | the button is required (34 of 34 gate runs clicked it); the modal and root cases keep the programmatic driver (no button exists there) | device `SystemBack_RealKeyInAShell` |
| T3 TitleBar_Regions case 4 never saw B's rect present | positive control before B's removal | device `TitleBar_Regions_Windows` |
| T4 device mutants listed in §7.1 but not run | the device mutants aren't run yet (owed, resume steps); the report now says what ran where; headless WM3 (equivalent), WM4 (killed) and WMB4 (killed with both guards off) added (Mutation checks) | headless mutants; device owed |
| T5 the Pan_Values residual's cause unknown | the failure message carries the drag's window pointer samples (ms, DIPs, pointer id); a logged positive control for `CountStillMoves`, which reads 0 in every run (so its zeros are not evidence; the report no longer relies on them). The trace found the cause in three gate runs: an injected step 434–525 ms late, the velocity over it the pointer's true speed (0.034–0.044) below the band; an update below the band is now held to the stall's own speed | device `Interaction_Pan_Values` (runs `48413934207`, `48413954360`, `48415636501`) |
| D1 Mac Catalyst and iPad window properties and multi-window claimed with Windows-only evidence | README, CHANGELOG and spec 902 rows 88–89: ✅ on Windows, 🟡 unverified on Mac Catalyst and iPad, `UIApplicationSupportsMultipleScenes` named | — |
| D2 "moves are reported through `UseWindowSize`" | a size only; a move isn't reported (README, `WindowSpec` doc, spec 902) | — |
| D3 `TitleBarElement`'s doc said removal restores the pre-bar regions | reworded to WT2's subtraction | — |
| D4 4g-1's CHANGELOG said context menus, Tab order and the title bar were missing | points at 4g-2 | — |
| D5 "real touch" overstated | injected input named; a touch screen's pinch, the drag region and the frame drag PENDING-MANUAL; the pan residual named (README, CHANGELOG) | — |
| L1 `display_scale` interpolated into pwsh | `type: choice` and passed through `env` | — |
| L2 a redundant `maui/phase-04g2*` trigger | removed (`maui/phase-04g*` matches it) | — |
| L3 NaN in the bench's JSON | null for a missing sample; `paired.py` prints it | — |
| L4 a dead IL2072 suppression | removed | Release build |
| L5 Apple's `_lookedAgainFor` retry duplicates the `HandlerEvents` deferral | **kept**: only the handler-change path is deferred by `HandlerEvents`; the retry also covers the constructor's first `Install`, when a direct view's handler can be set before its native exists. Removing it changes Apple behaviour, which needs the local device suites (none tonight) | — |
| L6 `WindowSpecWriter.Text`/`Number` duplicate `Props.Set` | **deferred** (a refactor; M1 reshaped the writer tonight) | — |
| L7, L8 a second CWT for `ToolbarChecked`; `NativeTabOrder` state beside `Desktop.State` | **deferred** (refactors of gated code, no behaviour change) | — |
| L9 three run-once disposables | one shared `ActionDisposable` (the three 4g-2 classes replaced) | — |
| L10 NoIcon, window-icon inheritance, `IsDragRegion` not listed | listed as gaps in the README | — |
| L11 the back-key wording | "when none handles it, the stack goes back"; no back at a root or modal (README, spec 902 row 85) | — |
| L12 spec 902 row 119 didn't name the pan residual | named | — |
| L13 `UseSystemBackButton`'s doc said Windows was 4g-only | the title bar's back button named | — |
| L14 spec 908's status line and premise 7 | updated; premise 7's manual rows are a checklist | — |
| also: `Window_Spec_Windows` assumed scale 1 | expected pixels are DIPs × the window's scale | device `Window_Spec_Windows` |
| also: `PageTests.ABackGesture_IsReportedAndAccepted` failed once in the Windows CI build job (`48413934207`), first seen | it read MAUI's stack before its unawaited `PopAsync` finished: the wait covers both; the assertions are unchanged (a pop that never happens still fails them) | headless |

## Verification round 1 (both families, on `1b7019c0`)

M1–M5, M7–M9 and T1–T3 confirmed fixed and the M10 rejection accepted. The remaining items, fixed at `4efc9b74` and
`0e8cf118`:

| Finding | Fix | Test (mutant → result) |
|---|---|---|
| M6 partial: every press cleared the tracker and replaced its owner, so a second contact's press took the pan over | `PointerVelocity.Press` refuses another pointer's press while the owner is down; the owner's `Release` (the release path of `TrackPointer`, now told it is a release, and the follow's `PointerReleased`) ends the ownership; the Windows fallback without a position returns 0, as Android's | `PointerVelocity_ThePressesPointerOwnsTheTracker_UntilItsRelease_AndAnotherPointersPressAndMovesAreRefused` (A press → pan → B press → both move: A stays, B refused; after A's release a new press takes it). Mutants: B's press accepted → KILLED; the release keeps the owner → KILLED; B's release accepted → KILLED. A separate `_down` flag turned out redundant with the owner (its mutant survived) and was removed |
| T5 oracle not sound: a non-relative tolerance below 0.04, a stall speed of 0 accepting velocity 0, stalls reusable, no timing, stalls from still samples and other pointers | the fixture traces presses, moves and releases (`PointerTrace`); stalls come only from moving samples of the pan's own pointer between its press and release, with speed > 0; each update below the band is matched one-to-one to a stall, arriving at its late step, within ±25 % of its speed; a deliberate stall (step 6 sent 450 ms late) is the positive control on every run | device: the deliberate stall matched on both registries (run `48645207622`: `0.034 at move 6 → stall 6 (526 ms, 0.034)`); the mutant "velocity 0 after a pause" fails it on both (`mut/4g2-i`, `48648634409`: "0 at move 6 → no stall"); the gate at the final code below |
| T5 also: a move without movement more than 100 ms into a stall reported velocity 0 through the follow (since M5) | the follow reports nothing for a still sample; `TrackPointer` leaves the last move's velocity (`MoveVelocity`) for one | `PointerVelocity_AMoveWithoutMovement_LeavesTheMovesVelocity_EvenPastTheWindow` (a still sample reported as a move → KILLED) |
| M7 low: WK.5 checked where the value lands, not the traversal | `TabOrder_Windows` declares s3 (1), search (2), s1 (3) against reading order and asserts Tab's traversal. Measured (`48645207622`): `s3 → s1 → search`, because the `AutoSuggestBox`'s `TabFocusNavigation` is `Local`. Fix: the port's `TabIndexScope` (the `AutoSuggestBox`) takes the declared `TabIndex` too, restored by WCX2's rule | `WK1_ATabIndexScopeAroundTheEndpoint_TakesTheTabIndexToo_AndIsRestoredByTheSameRule` (no scope write → KILLED; a scope that goes away keeps Reactor's value → KILLED); device `TabOrder_Windows` (the traversal, gate runs below) |

## Verification round 2 (both families, on `0e8cf118`)

T5's oracle and M7 approved (`TabIndexScope`'s ownership and restore, the oracle's soundness). One blocker, in M6:

| Finding | Fix | Test (mutant → result) |
|---|---|---|
| M6's ownership ended only at a release. A touch WinUI cancels (`PointerCanceled`) ends MAUI's pan as `Canceled` with no release, and the follow's release handler is removed with the pan, so the old touch's id stayed the owner: every later touch (a new id) on that view was refused for its life, and the stale press time made the first update's estimate about 0. The mouse (one constant id) was unaffected | the pan's end, completed or canceled, calls the port's new `PanEnded(view)` (Windows: `PointerVelocity.EndOwnership()`; a no-op elsewhere), and the follow also ends the owner's ownership at its `PointerCanceled` | `WindowsPan_CanceledWithoutARelease_EndsTheOwnership_SoTheNextTouchsPressTracks` (a real `PointerVelocity` behind the recording port: A presses, pans, is canceled with no release; B's press is accepted and B's own samples give the position, start and velocity). Mutants: the hook not called → KILLED; `EndOwnership` a no-op → KILLED |

At `9ab163bf` (the fix): headless 2,513 / 2,513 on the Mac, the Release build 0 warnings and 0 errors, and the Windows
gate runs `48717098926`, `48717111855` and `48717124699`: **369 passed, 58 skipped, 0 failed, three times**, gate mode.
The change is Windows-only behind a port hook (a no-op elsewhere), so the local Apple and Android suites at `0e8cf118`
stand.

## Verification round 3 (both families, on `9ab163bf`)

Claude approved round 2's fix with one low edge case; gpt raised one blocker; both had one root: the ownership began at
the press but ended only through the pan's lifecycle.

| Finding | Fix | Test (mutant → result) |
|---|---|---|
| Blocker: a touch canceled before MAUI's first delta raises no pan event (MAUI isn't panning yet), and the root's `PointerCanceled` listener existed only during a follow, so the old touch stayed the owner | the ownership lives as long as the press: `PointerVelocity.Track` asks the port to watch an accepted press's pointer (Windows: `PointerReleased` and `PointerCanceled` at the window root, handled events too) and ends the ownership at either, unhooking the watch; any other end of the ownership (a release, `EndOwnership`, a new press) unhooks it too. The follow's own cancel handler is gone (the press watch covers it) | `WindowsPan_APressCanceledBeforeAnyPan_EndsTheOwnership_SoTheNextTouchsPressTracks` (A pressed, then its press's cancel, no pan event and no `SendPanCanceled`; B's press accepted and tracking). Mutants: the watch not installed → KILLED; its end a no-op → KILLED; never unhooked → KILLED |
| Low: a pan canceled while its view is disabled returned before reaching the port | the disabled branch calls `PanEnded` at `Completed`/`Canceled` | `WindowsPan_CanceledWhileItsViewIsDisabled_StillEndsTheOwnership` (the branch's call removed → KILLED) |
| Low: the recognizer's removal mid-pan skipped `PanEnded` | the removal calls it | `WindowsPan_ItsRecognizerRemovedMidPan_EndsTheOwnership` (the call removed → KILLED) |

`PanEnded` at the pan's end stays as the second guard (round 2's mutant still KILLED). The headless tests drive the real
`PointerVelocity.Track` behind the recording port, which stands in only for the window's events.

At `ec27d949` (the fix): headless 2,516 on the Mac (2,515 pass; the one failure is the known
`DialogTests.TheReadmeSnippets_AskAndAct` load flake, which passes alone), the Release build 0 warnings and 0 errors,
and the Windows gate runs `48723595264`, `48723608828` and `48723622222`: **369 passed, 58 skipped, 0 failed, three
times**, gate mode. Windows-only behind the port, as round 2's.

## PENDING-MANUAL

A real mouse drag of a window's frame (CI drives the user's resize and move through `AppWindow`), the title bar's drag
region by hand, a pinch on a Windows touch screen, and WH1 (hot reload with real edits, spec 908 §4.7).
