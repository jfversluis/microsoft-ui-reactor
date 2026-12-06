# Phase 4e-1 gate: pointer, pinch, WinUI's pan, drag and drop (spec 906 §3)

4e-1 is the first half of phase 4e (desktop interaction). It adds:

- **Pointer:** WinUI's `.OnPointerPressed/Moved/Released/Entered/Exited` on every view, on both registries.
- **Pinch:** WinUI's `PinchGesture` with a cumulative scale that is the fingers' own on every platform.
- **Pan:** WinUI's `PanGesture` shape beside MAUI's legacy `OnPan`, with WinUI's values (delta, position, velocity in DIP
  per millisecond).
- **Drag and drop:** WinUI's `.OnDragStart`, `.DraggableWhen`, `.OnDragEnter/Over/Leave`, `.OnDrop` and typed drops,
  with WinUI's negotiation, in process only.
- **Ownership epochs and the drag lease:** gestures that began on a recycled cell never reach the item bound after it,
  and a source or target is held natively for as long as the platform can still call MAUI about it.

PR #25, stacked on #24. WinUI changes are limited to moving five neutral types into the shared core, with type forwards:
`git diff cb43959d -- src/Reactor src/Reactor.Core` shows only the move, the forwards and one snippet path.

## What changed

- **Characterization first** (`DesktopCharacterization.cs`, rows I1–I12, Mac Catalyst, iPhone, iPad, Android 5560). They
  found:
  - **Recognizers on direct views:** MAUI's gesture manager attaches through the handler, so direct views need
    Reactor's own path.
  - **Pinch:** MAUI's iOS values are per-step factors, not a cumulative scale; Android's detector is view-local, so a
    `Scale` the app writes mid-pinch distorts the spans.
  - **Pan:** MAUI reports no position or velocity; UIKit and Android differ in their first step.
  - **Drag and drop:** MAUI raises its events while enumerating the view's recognizers. Its iOS delegate dereferences the
    handler of a disconnected source or target, which crashes. On Apple it passes no package for a drag it didn't start.
  - **Session ends (I11, I12):** MAUI's Apple delegate receives UIKit's session ends and forwards nothing, and the
    interactions' delegates are readonly, so a forwarding proxy isn't feasible. A second drop interaction on a view
    steals MAUI's drops. A second drag interaction breaks the drag. An observing drop interaction on an ancestor is
    harmless, but if it accepts every ask it takes the drops UIKit re-routes over a default-height Entry.
- **Design.** Two-family review (Claude, gpt-6.1-sol), a revision, then a confirmation round. Decisions:
  - `[OverloadResolutionPriority]` on MAUI's `OnPan` overload, after a compile corpus over 14 call shapes;
  - WinUI's pan values as built;
  - an ancestor-safe drag lease;
  - ownership epochs for recycled cells;
  - WinUI's negotiation, where only a committed drop completes a session;
  - termination latched synchronously, with the cleanup deferred past MAUI's dispatch.
- **Core move:** `GesturePhase`, `PanAxis`, `DragOperations`, `DragEndContext`, `DragOperationNegotiation` move to
  `Microsoft.UI.Reactor.Core`, with five `TypeForwardedTo`. The API index changes are additive, and both copies are
  byte-identical.
- **Renderer:**
  - `Input/Gestures.cs` and `Input/DragData.cs`;
  - `Handlers/Interaction.cs` (pointer, pinch, pan, tap and swipe state, owners);
  - `Handlers/DragSessions.cs` (sessions, visits, holds, the lease, the terminal);
  - `Handlers/InteractionPort.cs` (native values, Android's root drag tracker, Apple's window observer,
    `NativeIdentity`, `NativeDragEnds`);
  - nine `ViewModifiers` keys, held in one nested internal record;
  - `ReactorRoot.RebindGeneration`.
- **Docs:**
  - spec 906 §3.8, "as built";
  - spec 902 rows 115–122 (the 4e-1 parts);
  - the MAUI README's interaction section: the contract, the residuals, "in process only", and "same window on
    Android";
  - CHANGELOG `[Unreleased]`.
- **CI:** the device-test timeout raised from 1800 s to 2700 s, and the device job's limit from 60 to 75 minutes.
  `Inclusion_Readback_Interaction` no longer repeats the base variant's plain-label sections (§3.8.8).

## Tests

| Tier | Before (4d-3, `cb43959d`) | 4e-1 (`d9f7ef0d`) | Notes |
|---|--:|--:|---|
| MAUI renderer (headless) | 2,147 | 2,222 | the `OnPan` corpus, pointer, pinch, pan, drag and drop, owners and epochs, the lease, holds, native identity, allocation bounds |
| MAUI engine (headless) | 80 | 80 | |
| Device, Mac Catalyst | 312 passed | 319 + 44 skipped, 0 failed | no drag, pinch or pan driver: those fixtures skip and print PENDING-MANUAL |
| Device, iPhone FBB64EA5 (iOS 27.0) | 311 passed | 331 + 32 skipped, 0 failed | XCUITest pinch, pan and drags through `host-gestures.py` |
| Device, iPad 222A93E8 (iPadOS 27.2) | 316 passed | 341 + 22 skipped, 0 failed | |
| Device, Android 5560 (API 37) | 320 passed | 336 + 27 skipped, 0 failed | in-process two-finger pinch, `adb` drags |
| Release build (`Reactor.Maui.slnx`, split restore and build) | 0 warnings | 0 warnings, 0 errors | |
| Shipping gate | pass | pass | pointer, pan, drag source and drop target in the consumers; see below |

The full device suites ran at `b92a6ca1`; later commits change only headless tests, a device fixture's oracle, the
drop-target hold code and docs. Those were then covered by:
- `Interaction_` (17 fixtures) on all four devices at `7984fb68`:

  | Device | Passed | Skipped | Failed |
  |---|--:|--:|--:|
  | iPhone | 16 | 1 | 0 |
  | iPad | 16 | 1 | 0 |
  | Mac Catalyst | 5 | 12 | 0 |
  | Android | 16 | 1 | 0 |

- a full Android suite at `7984fb68`: 336 passed, 27 skipped, 0 failed;
- `Interaction_Matrix` 10/10 on Android and 3/3 on the iPhone, with no retries.

**Mutants** (spec 906 §3.8.5; each run in a separate worktree: apply the edit, build, run the named tests, restore):

| Set | Count | Result |
|---|--:|---|
| Headless, final (`8771b057` plus RE-a and RE-b at `dca0e787`) | 89 | 85 killed; R1c killed by the corpus failing to compile; R1a, V1 and V2a survive as equivalents |
| Device | 5 | all killed: V4-dev-a (no observer), V4-dev-b (the observer always accepts), V4-dev-c (a source latched at the window end: the crash), V5-dev (Android attach hook a no-op), the `Interaction_Matrix` sender mutant |

The three equivalent survivors:
- **R1a:** the attribute is a stated preference; the corpus binds the same without it.
- **V1:** its comparison is contained in S3's full-owner comparison.
- **V2a:** `DragData.Resolved()` already runs the provider inside the guard.

## Performance

- **The unanimated tree** (`paired.py` against `cb43959d`, rule 1, two runs combined): passes on both platforms.
  - **Mac Catalyst:** the candidate passes every metric in both runs. It is instrument-limited on one metric: the
    baseline-against-baseline control missed UpdateOne/direct/layout twice (candidate +3.1% and +3.9% against T 26% and
    21%, a metric the injection can't reach). This is the same class as 4d-1's caveat.
  - **Android:** passes (rule 1).
  - **Android after the nested record (`4798844a`):** instrument-limited the same way. The control missed
    Mount/direct/layout in both runs (candidate +1.6% and +0.4% against T 8.3% and 4.7%).
  - **Allocation fix:** a deterministic regression the paired run found (UpdateOne/controls/alloc +3.8%, a closure over
    `ApplyGestures`' parameters) was fixed in `a68cccb4`. That metric is now **−3.6% (Mac) and −7.6% (Android)** below
    4d-3.
- **The interaction rows** (200 rows with a pointer and a drag source, gated against the like-for-like hand-built MAUI
  arm, not `.OnTap`, by decision):
  - render and layout are within T on both platforms and both registries;
  - Reactor's per-row state is within T: about 308 B (1.4% Mac, 2.0% Android) at `4798844a`, and 340 B (2.2%) after the
    PR #25 fixes;
  - the remaining bytes are the element records, attributed below.

| Per row (Controls registry, `4798844a`) | Mac Catalyst | Android | What it is |
|---|--:|--:|---|
| Hand-built `maui` arm (MAUI's two recognizers) | 21,615 | 15,130 | baseline |
| MAUI's second recognizer (`maui` − `tap`) | ≈3,695 | ≈1,015 | MAUI's cost: why the tap gate missed |
| Reactor's element records | 2,096 | 1,928 | three modifier calls, each a `ViewModifiers` copy (552 B): the modifier design's copy cost, phase 9 |
| Reactor's per-row state | ≈308 (1.4%) ✅ | ≈308 (2.0%) ✅ | `Interaction.State` and its table entry (1,072 B before the per-row savings) |

  - **Per-row savings (`83a126a6`):** static callbacks that read MAUI's sender, and no closures outside a running
    dispatch.
  - **Nested record (`4798844a`):** the nine interaction fields are one internal reference, which makes every other
    element's copies 64 B cheaper.
  - **Pins:** headless tests hold both: an update of views with recognizers allocates exactly what the same update
    without them does, and mounting costs at most 340 B a row over the hand-built arm (296 measured, the least of three
    pairs).
- **`/perf` (WinUI, CI, d9f7ef0d vs fork `main`, 12 interleaved paired runs):** all four headline metrics within noise. Renders/s 0.0% (95% CI −4.9…+4.9), Avg Reconcile +0.4% (−2.2…+3.0), Avg Diff +0.4% (−2.7…+3.6), Avg Memory −0.2% (−0.8…+0.4). The low-mutation skip-floor leg is also within noise. Merged coverage: line 88.70% → 88.76%, branch 45.68% → 46.20%. Build metrics: no assembly size change in the WinUI packages (the five type moves are size-neutral).

## Shipping gate

`tests/Reactor.Maui.ShippingGate/run.sh`, packed packages in fresh consumers. The consumers render a pointer, a pan, a
drag source and a drop target, and the headless leg compiles the README's forms.

- **Full gate at `90e5ae27`, all 14 legs** (product code as at `552ea17a`; after it, tests only):
  - pack;
  - headless 8/8;
  - C# 18/18 and XAML 12/12 on Mac Catalyst, iPhone and Android;
  - with `REACTOR_SHIP_PUBLISH=1`: NativeAOT on Mac Catalyst and iPhone, and trimmed Android (C# 16/16, XAML 12/12).

  Every leg exited 0 with `failures=0` and **0 IL warnings** (the Apple window observer is AOT- and trim-safe).
- **At `8771b057`:** pack, headless 8/8, and C# iPhone NativeAOT 16/16, 0 IL warnings.

## Review

### `pr-review` of PR #25 (`ef344037`): seven Claude dimensions plus gpt-6.1-sol

All five highs were confirmed by both families. Fixed in `57322885` … `2255ce33` (spec §3.8.9).

| ID | Finding | Fix | Test (mutant) |
|---|---|---|---|
| H1 | On Apple MAUI passes no package for a drag it didn't start; `SessionOf(e.Data.Properties)` threw inside UIKit's delegate | The target handlers guard it; such a drag is foreign: refused natively, no callback, still leased | `ADragMauiHasNoPackageFor…` (RV-H1a, RV-H1b) |
| H2 | `CanDrag` and `GetData` ran before the session; a render inside them could clear or unmount the source | Owner, live drag source and recognizer revalidated after each callback; any change cancels the start | `ASourceItsOwnCallbackRendersAway…` ×3 (RV-H2a, RV-H2b) |
| H3 | A visit with no Reactor session (a plain-MAUI source) kept its target lease forever | Released only at the platform's confirmed end, deferred: Apple via MAUI's leave or drop; Android via one window-root `ACTION_DRAG_ENDED` tracker, or the target's detachment | `ARejectedVisitByAPlainMauiDrag…` (RV-H3a/b/c) |
| H4 | MAUI's `OnPan` shape ran before the owner check | The sequence's owner is captured at `Started` | `MauisPanShape_IsOwnedLikeWinUIs…` (RV-H4) |
| H5 | The lease fixture's "drop unmounts the source" could pass without a drop | Requires the drop, the render and the removal, then the released path's checks | device `Interaction_DragDrop_Lease` |

| Medium or low | Fix | Test (mutant) |
|---|---|---|
| Cross-app data | In process only: an empty item provider on Apple and no global flags on Android; targets refuse foreign drags; a plain-MAUI drag in process arrives as text | `AnotherAppsDrag…` (RV-SEC); device reads the start's platform arguments |
| `onEnd` lost on a container change | Session-level owner = node plus rebinds (`SessionOwner`); pointer, pan and pinch keep the full owner | `ASourcesHandlerOrContainerChanging…` (RV-SO) |
| A drag MAUI never ends blocked the source | A rule that a new lift cancels the previous drag; **withdrawn in verification round 1 (V3)** | — |
| A direct layout's removal never marked the lease released | The last release reads `node.Unmounted` | `ASourceInADirectLayoutRemovedMidSession…` (RV-DL) |
| `AfterRemove` ran twice | Focusability is the tap's alone, restored once | FO-a |
| Alternatives | One `Interaction.State` per view (tap and swipes folded in); Android focusability recorded at the native's birth, for the tap only; no reflection | `ATapOnAViewWithNoNative…` (RV-TAP) |
| API and docs | `sender as View` in the README; WinUI's pan by `(PanGesture g) =>`; `DragData` providers and async getters; enter only notifies; when `onEnd` isn't called; `DraggableWhen` after `OnDragStart`; renderer-neutral core docs; the headless gate compiles the README | `DragData_ResolvesProviders…` (RV-DD) |
| Tests | Recycle target rebind; Pan_Values two-step oracle; Android flushed-update bound; Pinch_Dynamic stale-update check; Matrix positive controls; census positive control; hover across a rebind; a mount bound; the readback checks its recognizers | RV-PT5, RV-MT |

### Verification round 1 (`2255ce33`, §3.8.10)

| ID | Finding | Fix | Test (mutant) |
|---|---|---|---|
| V1 | `IsCurrent` checked that an owner existed, not the captured one | The owner captured before every callback is compared after each one | `ACellReboundByItsOwnDragCallback…` ×2 (V1) |
| V2 | A text provider ran after publishing, outside the catch | Everything user-supplied is resolved in the guarded preparation (`DragData.Resolved()`) before publishing | `AThrowingTextProvider…` ×2 (V2b; V2a equivalent) |
| V3 | "A new lift cancels the previous" was unsafe under UIKit's simultaneous drags | Withdrawn; sessions keyed by native identity (superseded by round 2's S1) | V3 |
| V4 | Apple: a rejected session-less visit never released | The forwarding proxy is infeasible (readonly delegates, MAUI's identity match; I11). **Decided:** one observing `UIDropInteraction` per window (option d), plus documented residue (option e). It never takes a drop. It accepts only a session's first ask (I12: an always-accepting observer lost an Entry's drop). It releases **targets only**: the first full iPhone run crashed in MAUI's `SessionWillEnd` when the window's end released a source, because the drop side ends before the drag side's `willEndWithOperation` | headless `ApplesWindowEnd_…` (V4-b, V4-c); device `Interaction_DragDrop_WindowObserver` (V4-dev-a no observer, V4-dev-b always accept, V4-dev-c source latched at the window end: the crash) |
| V5 | Android's tracker preparation was one-shot | Reinstalled on every `HandlerChanged` and `ViewAttachedToWindow` | device `Interaction_DropTarget_Roots` (V5-dev) |
| V6 | Android `LocalState` is per window | Documented: same window on Android | — |
| V7 | A tap replaced in one callback lost the focusability restore | The record names the tap that holds it | `ATapReplacedInOneCallback…` (V7) |
| CI | "Device tests (ios)" hit 1800 s | Timeout raised to 2700 s and the job limit to 75 min; readback trimmed | — |

### Verification round 2 (`6b067c18`, §3.8.11): a contract simplified at the root

| ID | Finding | Fix | Test (mutant) |
|---|---|---|---|
| S1 | Overlapping drags: `Over(A)`, `Over(B)`, `Drop(A)` let B end A's visit | **One live drag per source and per target, on every platform** (README contract). A second lift is refused through `RefuseDrag`. On Apple that means no drag items rather than a cancel, because MAUI's `SendDragStarting` clears its active flag on a cancelled start and would then swallow the **first** drag's completion. A busy target refuses other drags with no callback. A drop is validated against its own visit before `EndVisit` | `ASecondLiftWhileTheFirstDragIsLive…` (S1-a, S1-b, V3); `ATargetWithALiveVisit…` (S1-c, S1-d) |
| S2 | Native identity keyed by handle | `NativeIdentity` holds the native object (Apple: its managed peer) and compares by reference; dropped at the terminal | `ANativeIdentity_MatchesOnlyItsOwnObject…` (S2-a, S2-b) |
| S3 | A handler replaced inside `GetData` | The preparation compares the full `InteractionOwner` (handler and native) | `AHandlerReplacedByTheSourcesOwnGetData…` (S3) |
| S4 | Accept-once routing | The observer declines over a drop interaction or native text input and accepts over a plain area | device: a source with its own drop interaction, into an Entry and Editor, and to a rejecting target |
| S5 | Reactor-backed visits | Every visit registers for the platform's end; ended visits leave their session's list | `AReactorSessionsVisit…` (S5-a, S5-b) |
| S6 | Apple window transfer | Ensure on use: at start, at a visit's start, and at every apply | `TheEndOfDragObserver_IsEnsured…` (S6-a/b/c) |
| S7 | The tap's birth watcher | The tap owns the record before its watcher; stale births record nothing; removal disposes the watcher | `ATapRemovedBeforeItsNativesBirth…` (S7-a, S7-b) |
| Test | The mount bound flaked (one run's 429 B against 400) | Least of three pairs; bound 340 (296 measured; RV-MT gives 376) | RV-MT |

### Verification round 3 (`e93ea3d7`, §3.8.12)

| ID | Finding | Fix | Test (mutant) |
|---|---|---|---|
| R1 | A busy target refused a concurrent drag without a lease; UIKit still asks MAUI's delegate about the refused drag, which reads the handler on exit | A native-only `DropHold` per refused drag, released after the dispatch on that drag's own exit, drop, window end or terminal; idempotent | `ABusyTargetHoldsItsNative…` ×3 (R1-a/b/c/d). Headless only: two concurrent sessions can't be driven |
| R2 | A plain-MAUI source moved to another window in one turn starts no Reactor hook | Documented; there is no cheap window signal (`UIView.window` isn't KVO-observable; MAUI's lifecycle events are internal) | — |

### Verification round 4, the final confirmation (`bfc2fd60`, §3.8.13)

gpt-6.1-sol approved. Claude found one high:

| ID | Finding | Fix | Test (mutant) |
|---|---|---|---|
| RE | Deferred hold release lost protection on re-entry (`Over(A)`, `Over(B)`, `Leave(B)`, `Over(B)` before the cleanup) | An end retires the hold instance synchronously and the deferred cleanup releases exactly that instance; checked for visits, the window end and the terminal | `ARefusedDragReEnteringBeforeItsHoldsCleanup…` (RE-a), `AVisitReEnteringBeforeItsReleaseRuns…` (RE-b) |
| Flake | `Interaction_Matrix`'s mid-tween tap flaked twice on Android | No assertion retries. The expected point is the tap's window point mapped through the tween view's own frame, sampled when the press arrives. A transform must be present when the press arrives. A tap that reaches nothing is retried, with the reason logged | device mutant (the sender is the parent): expected 99.4,49.7, got 234.7,153.1 |

Final verdict: both families approve `d9f7ef0d`.

**CI run (head d9f7ef0d):** 42 checks pass, 3 skipped. This includes the WinUI unit tests, selftests, packaged selftests, E2E, AOT selftests and the trim proof, the Release solution build, docs, and the MAUI macOS build plus Mac Catalyst and iOS device tests. The iOS device job failed once on `Gate_CarouselView_RestDetection` (phase 4c-4; it saw one distinct offset during an animated scroll on a loaded runner; untouched by this PR; passed on the previous two runs of this branch) and passed on rerun. Recorded in the flake ledger. The raised device-test limit (2700 s) let all 363 iOS fixtures finish; the previous runs had stopped at the 1800 s limit after 338.

## Design deviations (spec 906 §3.8.4 and the review rounds)

1. Recognizer changes wait for the running gesture dispatch: MAUI raises its events while enumerating
   `GestureRecognizers`.
2. Android's pinch is measured in the view's coordinates (PI2 amended).
3. Android's own end of a drag comes from the window root's `ACTION_DRAG_ENDED` tracker (DD6 amended).
4. An enter that renders its target away rejects.
5. A drop target is leased for its visit (counted leases); refused concurrent drags get native-only holds (R1).
6. A container change mid-pinch on Android ends the pinch (MAUI's reparenting cancels the touch).
7. MAUI's pinch cancel on Android is `Completed`.
8. UIKit's leftover `_UIClickPresentationFeedbackGenerator` is ignored by the census.
9. Device tolerances: Apple pinch 8% (XCUITest lands within 5.4%); the diagonal pan allows UIKit's hysteresis.
10. WinUI's `DragOver` default: without a callback, the negotiated default on every over.
11. **Apple session ends:** a window observer, not a forwarding proxy (infeasible). It accepts once, over a plain area.
    It releases targets only; sources wait for MAUI's completion.
12. **One live drag per source and per target** (S1). On Apple a second lift is refused with no drag items rather than a
    cancel, so MAUI keeps the first drag's completion.
13. `DragData` holds eager values and providers resolved once at the start. WinUI's URIs, HTML, RTF, files and bitmaps
    have no MAUI counterpart. Drags are in process only, and within one window on Android.

## Residuals (spec 906 §3.8.10–§3.8.13, README)

- **On Apple, a source waits for MAUI's own completion.** If the platform never reports a drag's end, the source stays
  connected and refuses further drags. A Reactor source can't reach this in process: its empty item provider makes a
  native text field refuse, so MAUI reports the cancel. The inactivity diagnostic names any such drag.
- **A target whose visit's end is never reported stays held and refuses other drags.** That takes a plain-MAUI drop,
  rejected over the target, by a drag that never crossed a plain area.
- **A drag that never crosses a plain area isn't heard by the window observer.** It is lifted from a drop target
  straight onto others. Its Reactor targets rely on MAUI's leave and drop and on the session's completion.
- **A plain-MAUI source moved to another window in one turn** (keeping its loaded state and handler) installs the
  observer only when it reaches a Reactor target. Its end is heard only if the drag then crosses a plain area (R2).
- **A busy target stays held for each drag it refused** until that drag's own end. This is by design (R1).
- **Not mitigated (MAUI's to fix):** a container change of a hovered drop target on iOS, and a container added mid-pinch
  on Android.
- **Unmeasured (no driver):** a drop on another app, the app backgrounded mid-drag, and a drag that leaves the window on
  the Mac.

## PENDING-MANUAL (never counted as a pass)

- **Mac Catalyst, with a real pointer:**
  - hover (`Entered`, `Moved`, `Exited`);
  - a primary click on a recognizer;
  - a pan with the pointer;
  - a trackpad pinch;
  - drag and drop, including the window observer with real drags.

  `Interaction_Pointer_Events`, `_Pan_Values`, `_Pinch_Values`, `_DragDrop_*`, `_Matrix` and
  `_DragDrop_WindowObserver` print `PENDING-MANUAL`.
- **The iPad's pointer hover.**

## Decisions for the gate

1. **WinUI's pan shape ships under `.OnPan`,** beside MAUI's `Action<PanUpdatedEventArgs>` overload. That overload has
   `[OverloadResolutionPriority(1)]`, so every call that compiled before still binds to it. Recommendation: accept.
2. **The interaction rows are gated against the hand-built MAUI arm.** The remaining element-record bytes are the
   modifier design's copy cost (phase 9). Recommendation: accept.
3. **Drags are in process only and within one window on Android.** Cross-window and cross-app drag are a future opt-in.
   Recommendation: accept.
4. **One live drag per source and per target** is a documented contract. Recommendation: accept.
5. **Apple's window observer** releases targets only, with the residuals above documented. Recommendation: accept.

## Open risks and follow-ups

- **4g:**
  - WinUI's `PanGesture` XML doc says "per second" for velocity, which is DIP per millisecond as built, and doesn't
    describe `onBegan`'s delta. Fixing it needs the Windows doc pipeline's regeneration.
  - The Windows-side runs: `tests/Reactor.Tests` (its typecheck against the moved types is clean on the Mac), WinUI
    selftests, `Reactor.slnx` Release, and the linked-source consumer's WinUI run.
- **Phase 9:**
  - **Modifier record copy cost:** each chained modifier copies `ViewModifiers` (552 B); a row with three interaction
    modifiers pays about 2 KB over a hand-built row.
  - **Device-suite sharding:** the iOS CI suite is approaching its time limit even at 2700 s.
- **4e-2** (spec 906 §4, §7: context menus, MenuBar, tooltips, accelerators, keyboard navigation): designed, reviewed
  before any code. Two items moved there: the pointer-with-context-flyout combination and the drag-versus-context-menu
  arbitration test.
- **MAUI issues to file (pending approval):**
  - the Apple drag delegate forwards no session ends;
  - `SendDragStarting` clears its active flag on a cancelled start;
  - the null-handler dereferences in `DragAndDropDelegate` (`SessionWillEnd`, `SessionDidExit`);
  - the container-change crash of a hovered drop target;
  - Android's `ACTION_DRAG_ENDED` reaching only attached views;
  - a public pinch scale that is the fingers' own.
- **Next:** 4e-2.

## Addendum (4e-2): a lift that never becomes a drag (spec 906 §7.4.8, DL)

**Found after the gate**, by 4e-2's characterization (spec 906 §7.1, I21) and fixed in 4e-2's PR.

- **The defect (iOS and iPadOS).** MAUI raises `DragStarting` at the lift (`itemsForBeginningSession`). When the lift is
  cancelled — the finger released without movement, or a context menu takes the touch — UIKit calls neither
  `willEndWithOperation` nor `didEndWithOperation`, so MAUI never raises `DropCompleted`. 4e-1's session and the source's
  lease stayed (the inactivity diagnostic reported it and released nothing), and S1 then refused every later drag of that
  source: a long press on any Reactor drag source disabled its dragging. Android was unaffected (its drag ends at the
  release). The window observer (V4) never saw such a session.
- **The decision (E-1, option (b) hardened; not a runtime technique on MAUI's delegate).**
  - **DL1:** a passive recognizer of Reactor's on each Apple drag source (cancels and delays nothing) reports its touches;
    a live session whose starting touch **ended** (not cancelled) before any end never began, and is latched as
    cancelled through the normal, posted terminal.
  - **DL2:** positive evidence wins: the window observer's every `canHandleSession:` ask (accepted or declined) and every
    Reactor target's callback latch "began" for that native session, for good; a session seen begun is never released
    by DL1 or DL3.
  - **DL0 (step 0), measured first:** I22 on the iPad and iPhone dragged plain, menu-preview and nested sources to a
    Reactor target, a plain-MAUI target, an Entry and a plain area, five times each: every genuine drag was asked about
    (iPad 40 of 40; iPhone every drag that began), and every menu-preview drag 10–17 ms after the menu's `willEnd` and
    ≈940 ms before its end animation finished (iPad 10 of 10; the iPhone's menu keeps the touch, so no preview drag
    begins there). The asks are reliable, so DL3 is built.
  - **DL3:** with a Reactor context menu on the source, at the menu's end animation a session that started during that
    presentation is released only if it was never asked about **and** its native session's location reads (0, 0)
    (DL5: undocumented, corroboration only); **DL4:** disagreement keeps the lease, logs and counts.
- **Tests:** `DragLiftTests` (9, headless); mutants DL1-a…e, DL-a, DL-a2, DL-b, DL2-t, DL2-k, DL0, DL3-p and DL4, all
  killed (spec 906 §7.11.5); the device fixture `Desktop_DragLift_Apple` (iPhone, iPad) with 4e-2's context menus passed
  in every run, in the full suites and the final runs, `UndecidedMenuLifts` 0 throughout; its device mutant "no DL" is
  killed. DL-a and DL-b can't be told apart from DL3 on a device (the iPad's preview drag never reads (0, 0) at the
  menu's end), so they are killed headless only.
- **Allocation:** DL's per-source state lives beside the row's interaction state (a conditional weak table), so a row
  without a lift pays nothing for it: 4e-1's per-row gate is unchanged (spec 906 §7.11.4, deviation 9).
- **Spec references** in this report already use the renumbered specs (902, 905, 906) after the upstream sync.
