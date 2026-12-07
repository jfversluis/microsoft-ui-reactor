# Phase 4e-2 gate: context menus, the menu bar, accelerators, tooltips, keyboard order (spec 906 §7)

4e-2 is the second half of phase 4e (desktop interaction). It adds, with WinUI's names and records:

- **Context menus:** `.WithContextFlyout(MenuItems(...))`, with items, separators, sub-items and disabled items, on both
  registries. Mac Catalyst, iOS and iPadOS use a `UIContextMenuInteraction` of Reactor's own. Android uses a popup on
  MAUI's long press and the native context click.
- **The menu bar:** `Page(...).MenuBar(Menu(...))` on Mac Catalyst and iPadOS. Items are Reactor's own native commands,
  dispatched through a selector Reactor adds to the app delegate's class, and verified at dispatch.
- **Accelerators:** `KeyboardAccelerators = [Accelerator(key, modifiers)]` on menu-bar items.
- **Tooltips:** `.ToolTip(text)` on both registries; a direct view stays direct.
- **Keyboard order:** `.TabIndex(n)` and `.IsTabStop(false)`.
  - **Mac Catalyst:** a page focus environment redirects UIKit's Tab.
  - **Android:** next-focus links plus a page-level key dispatcher.
  - **iPadOS:** keeps UIKit's order (🟡, one diagnostic).
- **E-1, a 4e-1 defect fixed here (its own commit, `0ee22676`):** on iOS and iPadOS, a lift that never became a drag
  disabled the source's dragging for good. See [E-1](#e-1-a-lift-that-never-becomes-a-drag-4e-1s-defect) and the
  addendum to the [4e-1 report](2026-12-06-phase-4e1-interaction.md).

PR #27, on the upstream sync's gated head (`77c4575c`). **No WinUI or core change:**
`git diff 77c4575c -- src/Reactor src/Reactor.Core` is empty, so the API index wasn't regenerated (spec 906 §7.7 premise
8).

## What changed

- **Characterization first** (`DesktopCharacterization.Menus.cs`, `DesktopCharacterization.Rev2.cs`, rows I13–I22, on
  Mac Catalyst, iPhone FBB64EA5, iPad 222A93E8 and Android 5560; spec 906 §7.1). The rows that shaped the design:
  - **I13 (Apple Tab):** UIKit asks an ancestor focus environment about every Tab, and refusing plus a first-responder
    move redirects it. Groups and guides have no effect. UIKit's order is physical under RTL. An iPad without Full
    Keyboard Access has no focus system.
  - **I14 (Android Tab):** next-focus ids are followed both ways. A view left out departs geometrically. The measured
    ANR needs a focused view without a next.
  - **I15 (menu bar):** MAUI's command index restarts at 0 on each build, so a retained command runs **the new build's
    item at its index** (I15c). A build with no active scene drops the page's menus (I15f).
  - **I16 (context menus):** MAUI's own context flyout throws for any sub-menu title that `UIMenuIdentifier` parses
    (`File`, `42`), and has no handler on iOS or Android. A Reactor-owned interaction builds once per presentation.
  - **I18 (B1):** proved the aliasing above after a replacement and after navigation. Reactor-owned tokens identify
    retired builds.
  - **I19 (B3):** proved the focus transaction on a real MAUI page host.
  - **I20 (B2, B4):** Android's long press runs through MAUI's detector; link transitions.
  - **I21 (E-1):** a cancelled lift reports no end.
  - **I22 (DL0, E-1's stop gate):** the window observer is asked about every genuine drag.
- **Design:** spec 906 §7, revisions 1 → 3, with three two-family review rounds (see [Review](#review)). Twelve
  decisions, K-1 … K-12:
  - **Reactor's own menus:** Apple context menus are Reactor's own on all three platforms. The menu bar uses Reactor's
    own commands, hosted on the app delegate, and **fails closed** if its host can't be installed.
  - **Tab order:** native integration on the Mac, and a 🟡 no-op on the iPad on positive evidence. Android departs
    through the page dispatcher and owns the links while the page declares an order.
  - **Records:** a menu runs the record it captured at presentation (K-4, a documented divergence from WinUI's live
    dispatch). No enabling on menus or sub-menus (WinUI's records have none).
- **Renderer:**
  - `Elements/Menus.cs`: WinUI's records `MenuFlyoutItemData`, `MenuFlyoutSeparatorData`, `MenuFlyoutSubItemData`,
    `MenuBarItemData`, `KeyboardAcceleratorData`, `MenuFlyoutContentElement`, and the factories.
  - `Handlers/Desktop.cs`: CX, TT, and the exit and removal hooks.
  - `Handlers/MenuBars.cs` and `MenuBars.Apple.cs`: MB, AC, the host.
  - `Handlers/TabOrder.cs`: KA, KO.
  - `ReactorPageHandler.cs`: Apple's focus environment and Android's key dispatcher.
  - The port's seams in `InteractionPort.cs`.
  - Four modifier keys in a nested `DesktopModifiers`.
  - `UseReactor()`, which registers the page host and the menu items' handler; `UseReactorDirectViews()` calls it.
- **Docs:**
  - spec 906 §7, with §7.11 "as built" and §7.11.9, the review;
  - spec 902 rows for context menus, the menu bar, tooltips, accelerators and keyboard navigation (no ⬜ or 🧪 left);
  - the MAUI README's desktop section;
  - CHANGELOG `[Unreleased]`;
  - the 4e-1 report's addendum (E-1).
- **Test tooling:** the host driver gets its own WebDriverAgent port per device (`REACTOR_WDA_PORT`), after another
  device's WDA on 8100 answered the iPad's session and voided two of its runs.

### E-1: a lift that never becomes a drag (4e-1's defect)

- **The defect.** MAUI raises `DragStarting` at the lift. When the lift is cancelled — released without movement, or a
  context menu takes the touch — UIKit reports no end, so MAUI never raises `DropCompleted`. 4e-1's session and lease
  stayed, and its one-live-drag rule then refused every later drag of that source.
- **The fix** (decision E-1, option (b) hardened, spec 906 §7.4.8):
  - **DL1:** a passive touch recognizer latches a session whose starting touch ended before any end, through the normal
    posted terminal.
  - **DL2:** positive evidence wins. Any ask by the window observer or a Reactor target latches "began" for good.
  - **DL3:** a menu-path release only when the menu ended, the session was never asked about, **and** the undocumented
    (0, 0) location agrees.
  - **DL4:** disagreement keeps the lease and logs.
- **DL0 was measured before any code:**
  - iPad: 40 of 40 genuine drags were asked about, and 10 of 10 menu-preview drags, 10–17 ms after the menu's `willEnd`.
  - iPhone: 30 of 30.
- **No runtime technique on MAUI's delegate.**

## Tests

| Tier | Before (sync head, `77c4575c`) | 4e-2 (`9dccbc4e`) | Notes |
|---|--:|--:|---|
| MAUI renderer (headless) | 2,222 | 2,298 | DL, context menus, menu bar (holds, rebinds, tokens, key windows), tooltips, the order (links, ids, hosting, ghosts), the README snippet |
| MAUI engine (headless) | 80 | 80 | |
| Device fixtures | 363 | 373 | ten new: `Desktop_ContextMenu_Apple` and `Desktop_ToolTip_Readback` (both registries), `Desktop_DragLift_Apple`, `Desktop_ContextMenu_Android`, `Desktop_MenuBar_Lifecycles`, `Desktop_TabOrder_Apple`, `_iPad`, `_Android` |
| Release build (`Reactor.Maui.slnx`, split restore and build) | 0 warnings | 0 warnings, 0 errors (at `30cccf13`) | |
| Shipping gate | pass | pass, 9 legs | see below |

Headless over the review: 2,278 at `4de07b17`, 2,294 after `pr-review`, 2,297 after verification round 1, and 2,298
after round 2. All passing at each step.

**Device results.** The last full suite on each platform, then the targeted runs that cover later commits:

| Device | Full suite (commit) | Passed | Skipped | Failed | Later |
|---|---|--:|--:|--:|---|
| Mac Catalyst | `e2ef98ab` | 324 | 49 | 0 | `Desktop_` and `Interaction_` at `5a3a860b`: 11 passed, 16 skipped, 0 failed; `Desktop_TabOrder_Apple`, `_MenuBar_`, `_ContextMenu_Apple` at `9a5d3037`: pass |
| iPad 222A93E8 (iPadOS 27.2) | `6674cac7` | 348 | 25 | 0 | `Desktop_` and `Interaction_` at `5a3a860b`: 23 passed, 4 skipped, 0 failed |
| iPhone FBB64EA5 (iOS 27.0) | `6674cac7` | 336 | 37 | 0 | `Desktop_` and `Interaction_` at `5a3a860b`: 21 passed, 6 skipped, 0 failed |
| Android emulator-5560 (API 37) | `5a3a860b` | 339 | 33 | 1 | the failure was V1's first characterization (see round 1); corrected at `0d62fd5c`, it passes. `Desktop_TabOrder` and `Interaction_` at `30cccf13`: 17 passed, 3 skipped (Apple's), 0 failed |

Failures seen in full runs and how each was settled. There are no assertion retries anywhere; the only retries are the
drivers' "reached nothing", and they are logged.

- **Mac, `0946a09a`, the first run of the `pr-review` fixes:**
  - The new CX3 case was wrong: a shadow turns a direct label into a Controls view. It moved to the Controls registry.
  - `CarouselView_RefScrollTo [direct]` failed under load (4c-4, untouched code) and passed on rerun.
  - `Desktop_TabOrder_Apple`'s wrapped case failed once. It passed 5 of 5 targeted reruns and every run since, but the
    cause wasn't found. The fixture now logs e3's entry and superviews before the Tabs.
- **Android, `e2ef98ab`:** `Interaction_Pan_Values [direct]` failed. The loaded emulator merged the injected moves into
  three deliveries (4e-1's fixture, untouched code), and it passed on both registries on rerun.
- **iPad, two runs at `e2ef98ab`:** all 31 host-driven fixtures were lost to another device's WDA on port 8100. That is a
  void instrument, not a result. Fixed by `REACTOR_WDA_PORT`.

**What the fixtures showed** is in spec 906 §7.11.6:
- context menus presented, performed and retired (a retained `UIAction` of a removed view runs nothing);
- DL on the iPhone and iPad, with `UndecidedMenuLifts` 0 in every run;
- the iPad's menu bar: real ⌘ keys, a disabled key inert, a retained command of a replaced build inert, MB8 and MB12;
- tooltips on all four platforms;
- the Mac's and Android's orders both ways, RTL logical, the ANR shape in about 4 s;
- the iPad keeps UIKit's order, with one diagnostic.

**Mutants** (each run in a separate worktree: apply, build, run the named tests, restore; spec 906 §7.11.5, §7.11.9):

| Set | Count | Result |
|---|--:|---|
| Headless, implementation (`mut-4e2*.md`) | 73 | 72 killed; KO4-d equivalent (the release's recompute sweeps the recorded native anyway) |
| Device, implementation (`dmut-*.md`) | 22 | 17 killed. 5 survived, each with a positive-evidence explanation and a headless kill: KA3-dev-a (the Mac never re-asks a refused Tab; KA3-c), DL-ab-dev (the iPad's preview drag never reads (0, 0) at the menu's end; DL-a, DL-b), MB5-dev and MB5-dev-sel (the disabled command's key isn't delivered in Reactor's build; MB5), MB8-dev (the iPad builds lazily at the next key, so it needs no request; MB8-a) |
| Headless, `pr-review` (`mut-pr27*.md`) | 21 | 17 killed. H1-b and H2-a are equivalent guards. GC-a was invalid and was replaced by GC-b (killed). BT-a survived because its branch was dead; the branch was removed |
| Device, `pr-review` (`dmut-pr-*.md`) | 3 | all killed: H3-dev, H4-dev (Android), CX3-dev (iPhone) |
| Headless, round 1 (`mut-v1*.md`) | 8 | 7 killed (V3-a and V3-c first survived; the test gained the cases that kill them); V1-d equivalent (a renamed id is unique, so it is never renamed again) |
| Device, round 1 (`dmut-v1.md`) | 1 | V1-dev killed. Under it, two search bars cycle `t1 tm t1 tm` on Tab and stay on `t2` on ⇧Tab |
| Headless, round 2 (`mut-v2.md`) | 3 | all killed: V2-a (no page watch), V2-b (the no-op subscription), V2-c (a detached null handler treated as a late one) |

## Performance

- **The desktop leg** (`REACTOR_BENCH_MODE=desktop`, §7.7 premise 7; each arm's median of 9 after 2 warm-ups, rotated;
  at `a303b4e5`, rerun after `pr-review` at `e2ef98ab`, and the Mac's order row at `6674cac7`):

  | Leg | Mac Catalyst | Android | Gate | Verdict |
  |---|---|---|---|---|
  | Menu-bar replacement (8 × (15 + a 10-item sub-menu), every text changed) | 3.88 ms, 824,008 B against the hand-built MAUI comparator's 2.97 ms, 750,696 B | 2.13 ms, 814,408 B against 1.65 ms, 735,528 B | ≤ ×1.25 + 0.5 ms; ≤ ×1.25 bytes | **pass** |
  | An equal render (`Same` plus `Rebind`, the real path since `pr-review`) | 40 B, the counter's floor 40 B | 40 B, floor 40 B | 0 above the floor | **pass** |
  | Context-menu presentation (50 items, 2 sub-menus) | 3.17 ms against the direct `UIMenu`'s 3.04 ms | — | ≤ comparator + 1 ms | **pass** |
  | Keyboard order, 200 entries reversed | 0 writes; recompute 0.73 ms; a Tab's decision 68 µs (reported) | 200 writes (bound 200); recompute 1.43 ms | writes ≤ the views whose neighbours changed | **pass** |

  The bench caught one regression during `pr-review`. Apple's hidden-superview walk ran up to the window: a Tab's
  decision went from 54 µs to 106–165 µs. The walk now stops at the page's own view: 68 µs (`6674cac7`).
- **The unanimated tree, paired against the sync head** (`paired.py` against `77c4575c`, rule 1, two runs each; the
  candidate's product code as at `a303b4e5`):
  - **Android: passes.** All 24 metrics in both runs. UpdateOne and UpdateAll allocations +0.0% on both registries. The
    baseline-against-baseline control missed a different metric in each run, never the same one twice. The injected
    positive control failed adequately on every reachable metric.
  - **Mac Catalyst: passes (rule 1).**
    - Run 2 passes all 24 metrics.
    - Run 1 passes 23 of 24. UpdateOne/direct/layout was +4.3% against T 3.0%, from three slow launches of the
      candidate while the Android legs ran on the same machine. Over the same launches, the injected build (which can't
      reach layout) read −1.9% against the baseline.
    - The miss didn't repeat.
  - **Not rerun after the review.** The review's product changes are confined to paths the unanimated tree doesn't
    execute: the menu bar, the order, focus endpoints, context menus, and the page handler's watch.
- **`/perf` (WinUI, CI, two runs vs fork `main`):**
  - Renders/s and Avg Memory: within noise in both runs.
  - Avg Reconcile: +4.6% (95% CI +1.5…+7.7) in run 1, within noise in run 2 (+2.5%, CI 0.0…+5.1). Under rule 1 that's not a regression.
  - Avg Diff: +4.7% (CI +1.9…+7.6) in run 1 and +2.7% (CI +0.6…+4.9) in run 2.
  - **Attribution:** this PR changes no WinUI or core code (`git diff 77c4575c..9dccbc4e -- src/Reactor src/Reactor.Core tests/stress_perf` is empty). The WinUI binary measured is therefore the same as #26's, and #26's run measured Diff +0.5%, within noise. So the Diff signal can't come from 4e-2. It's either variance between runners or a stack-level effect against fork `main`, which is still pre-sync upstream.
  - **Follow-up:** `/perf` has been rerun on #26 to attribute it. Recorded with the stack-level working-set item for phase 9.
  - Merged coverage: line 88.70% → 89.31%, branch 45.68% → 45.67%.

## Shipping gate

`tests/Reactor.Maui.ShippingGate/run.sh`, packed packages in fresh consumers.

**Full gate at `5a3a860b`** (later commits change device tests, the headless tests, the round-2 fix and docs). Every leg
exited 0 with `failures=0` and **0 IL warnings**:

| Leg | Checks |
|---|--:|
| pack | — |
| headless | 9/9 |
| C# Mac Catalyst | 21/21 |
| XAML Mac Catalyst | 12/12 |
| C# iPhone | 21/21 |
| C# Android | 20/20 |
| NativeAOT Mac Catalyst (`REACTOR_SHIP_PUBLISH=1`) | 19/19 |
| NativeAOT iPhone (`REACTOR_SHIP_PUBLISH=1`) | 19/19 |
| Trimmed Android (`REACTOR_SHIP_PUBLISH=1`) | 18/18 |

The consumers exercise 4e-2 through the packed package:

- **Headless:** a page with a menu bar and an accelerator, a context flyout with a separator and a sub-item, a tooltip
  read back, and `TabIndex` and `IsTabStop`.
- **The C# app:**
  - a direct view's tooltip read back and its context menu;
  - since round 1, the menu page shown as the window's page. On the Mac and the iPhone, NativeAOT legs included, UIKit's
    builder holds Reactor's command (`reactorMenuCommand:`, token `rx:1:1`, ⇧⌘K). Dispatching it runs its callback (the
    positive control); an unknown token runs nothing. On Android the declaration is inert and reports no failure.
  - an iPad run of the gate would skip that check: iPadOS builds its main menu only at the first hardware-keyboard event,
    which the gate can't send. The iPad's device fixture drives one.
- **Deviation 16 (CX1 on a direct view) was found here.**

## Review

### Design review: three two-family rounds on spec 906 §7 (Claude, gpt-6.1-sol)

**Round 1, on revision 1.** Both families accepted K-2, K-4, K-5 and Q-A–Q-D. Blockers → revision 2 (`2b57e82d`, spec 906
§7.0):

| ID | Blocker | Revision 2 | Evidence |
|---|---|---|---|
| B1 | MenuBar command-index aliasing was unguarded | Reactor's own native commands: Reactor's selector, a never-reused token, verified against the live build upstream of MAUI's index | I18 |
| B2 | Android tap and long-press arbitration not established | Driver input serialized and acknowledged; CX9 on MAUI's `LongPressGestureRecognizer`, which suppresses the same touch's tap natively | I20 a, b, d |
| B3 | Focus-heading provenance unproven | The full transaction: echo flag, pending refusals, First/Last only as a Tab wrap, generation-bound posted moves; proven on a real MAUI page host | I19 |
| B4 | KO3 and KO4 conflicted | One page-level key dispatcher, no per-view listeners; link ownership separated; originals restored only at final release | I20 e–h |
| B5 | Focus endpoint vs. wrapper | Anchors (outer) and endpoints (the focusable descendant) are distinct, re-resolved at every decision | I19, I20 h |
| B6 | Unfalsifiable device mutants | A retained native `UIAction` performed with no menu shown; "act on every heading" replayed headless | I21, I19 |
| B7 | Sub-menu enabling had no API | Withdrawn: WinUI's records have no `IsEnabled` on menus or sub-items | WinUI parity |

Then decision E-1 (option (b) hardened; `300be83a`).

**Round 2, the confirmation on `2b57e82d`** → revision 3 (`7cec0dde`):

| ID | Item | Revision 3 |
|---|---|---|
| C1 | MenuBar fallback | Fail closed: no Reactor menu-bar items, one diagnostic, counted; never MAUI's index |
| C2 | E-1's menu path | Absence never authorizes release; DL0 measured first as a stop gate |
| C3 | Android exit ghosts | Neutralized until native detachment, then the recorded original restored |
| C4 | "Act on every heading" | Moved to a headless replay; no device mutant |

**Round 3:** both families approved revision 3 for implementation.

### `pr-review` of PR #27 (`4de07b17`): seven Claude dimensions plus gpt-6.1-sol

The four highs were each raised by both families. Fixed in `0946a09a` … `6674cac7` (spec 906 §7.11.9).

| ID | Finding | Fix | Test (mutant) |
|---|---|---|---|
| H1 | MB7 hold aliasing: while a replacement was held, a callback-only render rebound the new records onto the shown build by index, so a click ran another item | Per-page state; each build keeps its own records; while held, an equal render updates the held records; a build rebinds only from its own structure | `H1_ACallbackOnlyChangeOfAHeldReplacement_…` (H1-a; H1-b equivalent) |
| H2 | TrackingEnded's posted replacement wasn't revalidated | Bound to the page's declaration count, mount and release; `Retire` and a direct replace drop the held entry | `H2_…NewerRenderReplacesFirst_…`, `H2_…PageIsReleasedFirst_…` (H2-b, H2-c; H2-a equivalent) |
| H3 | Android: a SearchBar's query editor never resolved as its endpoint | First visible focusable descendant, depth first, never into another view's content; a search view descends too (the first device run kept the `SearchView` itself) | device `Desktop_TabOrder_Android` (H3-dev) |
| H4 | Android wrote links on pages Reactor's handler doesn't host | Links only while hosted; losing the host restores; a page not yet materialized counts as hosted | `H4_APageTheHostDoesntServe_…` (H4-a, H4-b); device: 0 writes, original kept (H4-dev) |

| Medium or low | Fix | Test (mutant) |
|---|---|---|
| Nested pages not retired on release | Every page under the released native | MR-a |
| Hidden ancestors | `Collect` carries "under a hidden ancestor"; Apple's candidate walks superviews to the page's view | HA-a; the bench (above) |
| `IconSource` by reference | `Props.SameImage` | IC-a |
| MB4 across windows (security) | `Dispatch` requires the page's window to own the keyboard | MB4-w |
| The NativeAOT consumer never built a menu bar (packaging) | A menu bar with an accelerator in the C# consumer | shipping gate |
| API: non-file `IconSource`, a sub-item's `Icon`, a context menu's accelerators | Once-per-run diagnostics; sub-item icon passed through; XML docs and README | IC-b, SI-a, CA-a |
| API: `IsTabStop(true)` alone opted a page in | Only a set `TabIndex` or `IsTabStop(false)` declares an order | TS-a, TS-b |
| API: `UseReactorDirectViews()` needed on both registries | `UseReactor()`; README's table | — |
| Docs: Android icons, status line, "at start-up", 902 row, README snippet | Corrected; the snippet test asserts the presented menu and an exclusion by name | `ReadmeDesktopSnippetTests` |
| Tests: `TabOrder_iPad`, WindowObserver retry, KO4 ghost, DragLift asks, `DragLiftTests`, File/42 sub-menus, CX3, MenuBarHost failure, the bench's "equal", callback-only rebinds | Positive controls and single-moment reads; `AskSeam` hooked; real path measured (`Same` plus `Rebind`, 0 allocations) | DL3-o, GC-b, RB-a; device |
| Tests: `TabOrder_Apple` removed target and pushed page | Headless only (deviation 18) | `AMoveWhoseTargetStoppedBeingACandidate_…`, `ASupersededMove_…` |
| Low: Tab-order per-key cost, `State.Ghost`, `IsCurrentPage`, `AnchorOf`, Android `FocusSearch` | Ranks precomputed, set dedupe, binary search (dead branch removed, BT-a); removed; `SystemBack.AddVisible`; `Outer(IView)`; K-6 records why links were kept | the order tests |

### Verification round 1 (`73613b3e`)

Both families confirmed H1, H2, H4 and the mediums, and raised:

| ID | Finding | Fix | Test (mutant) |
|---|---|---|---|
| V1 (high, both) | AppCompat gives every search editor one id (`search_src_text`); Android resolves links by id outwards from the view, so two search bars' links were ambiguous both ways | While the page owns its order, a candidate whose id another endpoint shares gets a unique id; the original is restored with its link record (KO4). Characterized first: the renamed search view types, submits and clears exactly like the one keeping AppCompat's id, so no dispatcher fallback was needed | `V1_TwoSearchEditorsSharingAnId_…` (V1-a, V1-b, V1-c; V1-d equivalent); device two search bars, real Tab ×3 and ⇧Tab ×3, the differential, the ids back (V1-dev) |
| V2 (Claude) | H4 restoration without a render | The page's own handler watched while it owns an order | superseded in round 2 |
| V3 (Claude) | MB4 with several foreground-active scenes | `KeyWindow.Owner`: foreground-active, the app's key window, not drawn inactive; the one drawn active where that tells them apart; none or several: nothing runs, one diagnostic | `V3_WithSeveralActiveScenes_…` through the port seam (V3-a, V3-b, V3-c) |
| V4 (Claude) | The shipping gate's menu page was detached | Shown as the window's page (MAUI's menu bar follows it, not a modal); the built command read and dispatched (positive control) beside an unknown token | shipping gate, Mac and iPhone, NativeAOT included |

The full Android suite at `5a3a860b` failed `Desktop_TabOrder_Android`, on V1's first characterization. It had used a
controlled search bar without declaring its changes back, and exercised the editor that kept its id. It was corrected at
`0d62fd5c` to a differential (renamed against original) and passes.

### Verification round 2 (`108baccc`)

Both families confirmed V1, V3 and V4, and found:

| ID | Finding | Fix | Test (mutant) |
|---|---|---|---|
| V2 | The page watch was a no-op: `HandlerEvents.Subscribe` handled only a Controls `View` and a direct view, and a page is neither; the test's fake watcher hid it | Any `VisualElement`'s own `HandlerChanged` (only pages are new to it) | `V2_APageHandlerSwappedWithoutARender_…`: a real `Page.Handler` swapped, no render (V2-a, V2-b) |
| V2' (Claude) | A detached null handler read as "not yet materialized" | `PageOrder.Materialized`: a null handler with no prior one stays pending; a hosted page whose handler goes is a lost host | `V2_AHostedPageWhoseHandlerGoes_…` (V2-c) |

At `30cccf13`: headless 2,298, Release 0 warnings, and Android `Desktop_TabOrder` plus `Interaction_` 17 passed,
3 skipped, 0 failed. No full suite was needed: only pages are new to the subscription.

### Verification round 3 (`9dccbc4e`)

Both families approve ("fixed, approve").

**CI run (head `9dccbc4e`):** all 47 checks pass and 4 are skipped. That covers WinUI unit tests, selftests, packaged selftests, E2E, AOT selftests and the trim proof, the Release solution build, docs, the MAUI macOS build, and Mac Catalyst and iOS device tests. No reruns were needed.

## Design deviations (1–16: spec 906 §7.11.4; 17–20: the review, §7.11.9)

1. **CX6 on the Mac:** a right click is offered to one of the view's context-menu interactions. Reactor's interaction asks
   MAUI's pointer interaction for the press first. Result: 30 of 30 clicks got exactly one press, against 2 of 8 before.
2. **KO3's endpoints arrive after the commit on Android:** a page that owns an order watches its possible endpoints'
   handlers.
3. **`ContextMenu_Apple` finds the menu rows by label:** iOS 27's menu views have no telling class name.
4. **`TabOrder_iPad`'s oracle is Reactor's decisions,** not a sequence: the iPad's own order varies between runs.
5. **The drag-source menu cases live in `DragLift_Apple`.**
6. **`Interaction_DragDrop_WindowObserver` retries the driver's landing,** logged. Since `pr-review` it asserts that
   observer-on runs retry no more than observer-off runs.
7. **C3:** a ghost is neutralized by its link record until its native detaches.
8. **K-10 on the iPad:** the recompute's host verdict decides, because each Tab creates a transient focus system.
9. **DL's state is a conditional-weak-table entry,** so rows without a lift pay nothing. 4e-1's per-row gate takes each
   arm's least of five.
10. **A callback-only menu-bar change rebinds** in place; any structural change replaces.
11. **`IconSource` on the menu bar:** `FileImageSource` only; other kinds are left out with one diagnostic.
12. **`Reactor.Maui` sets `AllowUnsafeBlocks`** for the host's `UnmanagedCallersOnly` method.
13. **`ReactorContentPage`:** pages Reactor creates are a subclass mapped to Reactor's page handler.
14. **MB12 reads the system's key equivalents** from MAUI's builder (an internal property, read by reflection with a
    constant name, trim-safe). A colliding accelerator is left out with one diagnostic.
15. **A MAUI crash once on the Mac** (`ValidateSafeArea` on a collected cell's peer). Not reproduced; filed below.
16. **CX1 on a direct view waits for the native** (a posted second look), found by the shipping gate.
17. **Android search editors get unique ids while their page owns an order** (V1), instead of dispatcher routing. The
    characterization showed the rename is safe.
18. **`TabOrder_Apple`'s removed-target and pushed-page cases are headless only.** A fixture can't act between UIKit's
    ask and the posted move.
19. **Apple's hidden-superview walk stops at the page's own view,** for the Tab decision's cost.
20. **Correction:** the iPhone builds menu-bar commands (it shows no menu bar). The README and 902 said "inert on the
    iPhone".

## PENDING-MANUAL (never counted as a pass)

- **Mac Catalyst's menu bar on the device fixtures:**
  - MB2–MB8 and accelerators with real keys (the shared Mac's device-test app never becomes active; the iPad's evidence,
    the same UIKit menu system, stands in);
  - MB7's hold while a menu tracks, and its action/end order (a real menu-bar click);
  - MB8 on the Mac.

  The shipping gate now verifies the Mac's build and dispatch: the gate's app became active.
- **A tooltip shown by a hover:** Mac, an iPad pointer, an Android mouse.
- **Android's context menu from a real mouse's secondary click:** `adb` has no secondary button.
  `performContextClick` passes.
- **Full Keyboard Access on, VoiceOver (Mac, iPad) and TalkBack (Android)** with a declared order.
- **The iPad with Full Keyboard Access on:** no driver toggles it.
- **Carried from 4e-1:** a Mac's real pointer (hover, click, trackpad pinch, drags) and the iPad pointer's hover.

The fixtures print each as `PENDING-MANUAL`. The 902 rows stay 🟡 "✅ once recorded".

## MAUI issues to file (pending approval)

From 4e-2 (spec 906 §5's list and §7.1's rows):

- iOS: `DragStarting` is raised at the lift, but a lift cancelled before the drag begins reports no end, so
  `DropCompleted` never follows (I21; E-1).
- Mac Catalyst and iPadOS: the menu-bar command index resolves a retained command of an older build to whatever item
  holds that position now (I15c, I18).
- Mac Catalyst: MAUI's context flyout throws `NullReferenceException` for a sub-menu title that `UIMenuIdentifier`
  parses (`File`, `Edit`, `None`, `42`) (I16a). `MenuFlyout` has no handler on iOS, and Android's `MenuFlyoutHandler`
  throws `NotImplementedException`.
- Mac Catalyst: a right click is offered to one context-menu interaction, so a secondary-button pointer recognizer beside
  another context menu misses most presses (deviation 1).
- Mac Catalyst: `MauiView.ValidateSafeArea` walks the superviews of a CollectionView `TemplatedCell2` whose managed peer
  was collected (deviation 15).
- Menu bar:
  - runtime changes to menu-bar items are ignored, and a rebuild with the same objects drops a custom top-level menu;
  - the menu bar is built only for an active scene (I15f);
  - only an item's first accelerator is used on Apple.
- Context-menu items drop their accelerators, and one separator is drawn twice.
- Removing a secondary-button pointer recognizer leaves `FakeRightClickPointerInteraction` on Mac Catalyst. Removing a
  tap or long-press recognizer leaves an Android view focusable.
- `TabIndex` and `IsTabStop` are absent from MAUI 11; ask whether that's intended.

Not MAUI's, recorded for reference:
- Android's own focus search hangs on two views naming the same next-focus id, from a view without one.
- AppCompat's search editors share one id (`search_src_text`), which makes id-based focus links ambiguous (V1).

## Open risks and follow-ups

- **4g (Windows):**
  - the menu bar, context menus, tooltips and the order on WinUI-backed MAUI;
  - the Windows-side runs.
- **iPadOS multi-scene:** where the active appearance doesn't tell two foreground scenes' key windows apart, a menu-bar
  command runs nothing (fail closed, one diagnostic). Not characterized: the test apps declare one scene.
- **`Desktop_TabOrder_Apple`'s one unexplained wrapped-case failure** (`0946a09a`, under full-suite load). It has its
  state log in place in case it recurs.
- **Scope limitations recorded as decisions:**
  - `IconSource` only on the menu bar (K-5);
  - no icons in Android's popup;
  - no accelerators in context menus;
  - element-level accelerators and WinUI's `Command` scoping (spec 906 §8).
- **Phase 9 (carried from 4e-1):** the modifier record copy cost, and device-suite sharding (the iOS CI suite is near its
  limit).
- **Next:** 4f.
