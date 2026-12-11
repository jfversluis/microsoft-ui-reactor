# Phase 4f-2: behaviors, HybridWebView, Toast/Snackbar, BlazorWebView, the hot-reload gap (spec 907 §4, §6)

4f-2 is the second of phase 4f's three parts (interop and extensibility). It adds, on the MAUI renderer only:

- **`.Behavior(create, update, key)`** on every view element and **`Page(...).Behavior(...)`** on pages (BH1–BH8): a MAUI
  behavior created once per native view and never by a render, updated in place, identified by its key (or its type and
  its place among the element's unkeyed ones of that type), detached when the view leaves Reactor (after `.OnUnmount`,
  before the release; MAUI alone never detaches a plain `Behavior`), the app's own behaviors untouched.
- **`HybridWebView(hybridRoot, defaultFile, onRawMessageReceived)`** (HW1–HW5): MAUI's control through a `ControlDescriptor`, its
  root and start file written once (a change remounts), the page's raw messages reported after the platform's callback
  under XH6's epoch rule (a message raised before a recycled cell's rebind reaches neither item), `.Ref` for its methods.
- **Toast, Snackbar and BlazorWebView: no API, documented** (TS1–TS3, §4.3), with the Windows difference measured.
- **The hot-reload gap (§6)**: a hot-reload pass migrates the state of edited types to their new shape (spec 049 §6)
  through the core's `MigrateHooksForHotReload`, as WinUI's host does.

Built on PR #30 (`maui/phase-04fg-merge`) at `4d628be7`, then merged with its later head `2cee7b18d` (clean). **No change
to `src/Reactor.Core` or the WinUI renderer** (`git diff 2cee7b18d -- src/Reactor src/Reactor.Core` is empty).

## Step 0: the premises

Spec 907 §2's rows that 4f-2's rules cite (19 fixtures: B1, B1b, B2–B6, T1, T2, T2b, H1, W1, L1) ran again before any
4f-2 code, on #30's head in a `ReactorInterop=true` build: **Android, iPhone, iPad and Mac Catalyst 19/19 each, every row
as §2 records it** (`~/.cache/devruns/4f2/runs/char-*.tap`). On Windows (`maui-windows.yml`, a new `interop` input):
**14 of 19 as elsewhere; the five T rows differ** (below). The details are spec 907 §4.6.1 and §4.7.

## Finding → fix → test

| # | Finding | Fix | Test |
|---|---|---|---|
| F1 | BH5's "whenever the element differs" read narrowly skips an `update` closure over `this` whose reads changed (the trap PR #28 H4 found in `XamlHost`'s updater): the first BH5 test was written that way and the implementation ran the update anyway | BH5 follows XH4 as amended: `update` runs on every render that reaches the element, in place (spec 907 §4.6.2 item 1) | `BH5_UpdateRunsAtMountAndOnEveryRender_InPlace_EvenWhenTheDeclarationIsEqual`; mutant BM5 |
| F2 | A retained view moved old-host-first had its behaviors removed by the old node's `Leave` and recreated by the new node | A take-back leaves behaviors to the pass end, which detaches them only if no node mounts the view then (§4.6.2 item 2) | `BH3_ARetainedViewMovedBetweenHostsInOnePass_KeepsItsBehavior_…` (both orders); mutant BM10 |
| F3 | A view taken over by a declaration without behaviors kept the previous owner's (a new-first move retires the old node with `MovedAway`, which queues no detach) | The takeover's mount detaches them when its declaration has none | `BH1_AViewMovedToADeclarationWithoutBehaviors_…` (both orders); mutant BM8 |
| F4 | A failed takeover (PR #28's journal) would leave the owner without the behaviors the takeover removed | The journal snapshots the view's Reactor behaviors and restores the same instances | `AFailedTakeOver_GivesTheOwnerItsBehaviorsBack_…`; mutant BM9 |
| F5 | HW4's "`XamlHost(...).Retain()` keeps one across removals" is imprecise: a retained factory still runs at every mount | The docs and the fixture use the instance form `XamlHost(webView)` (§4.6.2 item 7) | device `HybridWebView_Retained` (the page's script state survives a removal) |
| F6 | The hot-reload pass ignored `updatedTypes` (spec 907 §6) | Each root's pass migrates its live contexts inside the pass flag; types only with a live runtime | `HotReloadMigrationTests` (3); mutants HR-M1–HR-M4 |
| F7 | On Windows, CommunityToolkit's Toast and Snackbar throw `InvalidOperationException` without the toolkit's opt-in | The Windows test app opts in (`SetShouldEnableSnackbarOnWindows`); the README says so | Windows run `48242106072` |
| F8 | …and with the opt-in, in an unpackaged app, `Show` throws `ArgumentNullException` inside the toolkit, also after `AppNotificationManager.Register()` | No Reactor fix (no TS code): documented (README, spec 902, spec 907 §4.7), §9 lists it for CommunityToolkit (pending approval); `Alerts_Toolkit_*` skip on Windows, inventoried (decision 1) | Windows runs `48242106072`, `48243805554` |
| F9 | `run.ps1`'s first `-Interop` passed `-p:ReactorInterop=true` through a splat of a one-element if-expression, which PowerShell unrolls to a string and spreads by character (`MSB1001: Unknown switch`) | An explicit `[string[]]` | Windows run `48240598680` built and ran |
| F10 | The README told apps to add a behavior once in `.OnMount` | A "Behaviors" section (`.Behavior`, identity and keys, detach, late insertion, cells, BH8's collision rule, page behaviors) | `ReadmeInteropSnippetTests.TheBehaviorSnippets_…` |

## Tests

- **Headless:** `Reactor.Maui.Tests` 2452 → 2481 → **2489** after PR #31's review (`BehaviorTests` 24,
  `HybridWebViewTests` 7, `HotReloadMigrationTests` 4, README snippets 2), `Reactor.Maui.Engine.Tests` **92**. The element census and look
  inventory claim `HybridWebViewElement`'s three properties.
- **Headless mutants: 21/21 killed**, and the review fixes' **8/8** (spec 907 §4.6.3; `~/.cache/devruns/4f2/mut/mutants.log`,
  `mutants-review.log`).
- **Device fixtures** (spec 907 §4.6.2 item 9): `Behavior_Late`, `HybridWebView_Messages` (both registries) and
  `HybridWebView_Retained` in the default suite on every platform; `Behaviors_Toolkit` (both registries),
  `Behaviors_Toolkit_StatusBar`, `Alerts_Toolkit_Toast`, `Alerts_Toolkit_Snackbar` (both registries) in interop builds.
- **Device mutants: 3/3 killed** on the iPhone (no detach at unmount, recreate per render, no raw-message report).

## Performance

No WinUI or core path changed, so there is nothing to attribute there.

- **The behaviors leg** (spec 907 §4.5's budget; interop mode with `ReactorBenchToolkit=true`; 200 rows each with one
  `IconTintColorBehavior` whose color changes every render, `.Behavior` against `.OnMount` + `.Set`; every sample
  verified on both sides): 3 runs each on Android and the iPhone, mount 0.885–1.012×, update-all 0.728–1.088×, bound
  1.25×: **6/6 pass**; `.Behavior` allocates less (Android mount 3.14 against 3.18 MB). Positive control (the candidate's
  update writing nothing): every sample failed the read-back and the run failed; it first threw serializing NaN medians,
  fixed in the harness (`df8fc0c7`); the rerun at `39bd07c6` reports `samples 0`, `pass: false`, 44 verify failures.
- **Paired renderers gate** (Android, against #30's `2cee7b18d`): the full run (9 quadruplets) passes every candidate
  metric with the injection adequate; the baseline control missed UpdateOne/controls layout and render once; the rule-1
  rerun (focused UpdateOne, 15 quadruplets) passed those, every candidate metric again, and missed only
  UpdateOne/direct/layout (which passed in the first run). No metric missed twice: **pass**.

## Gate evidence (final, code at `39bd07c6`)

| Check | Result |
|---|---|
| Release build `Reactor.Maui.slnx` | 0 warnings, 0 errors |
| Headless (Release) | `Reactor.Maui.Tests` 2499/2499, `Reactor.Maui.Engine.Tests` 92/92 |
| Android emulator-5560 | **378 / 44 / 0**; interop leg 9 / 1 / 0 (Maps: no key, Q5) |
| iPhone FBB64EA5 | **374 / 48 / 0**; interop leg 10 / 0 / 0 |
| iPad 222A93E8 | **386 / 36 / 0**; interop leg 10 / 0 / 0 |
| Mac Catalyst (local) | interop leg 10 / 1 / 0. The full suite is not run locally (the orchestrator's decision): it hangs on MAUI's TemplatedCell2 defect, which predates 4f-2 (#33). Apple CI's Mac job is the evidence |
| Windows gate (`48643884628`, gate mode) | **343 / 79 / 0** (`1..422`); interop leg 2 passed, 4 skipped (inventoried), 0 failed |
| Apple CI (`48643884851`) | Mac Catalyst **362 / 60 / 0** + interop 10 / 1 / 0 (no time-out): the Mac evidence. iOS 351 / 70 / 1 in both attempts: `CollectionView_RefsInItemComponents_FollowTheirCells [controls]`, the known CI-simulator premise flake ("recycled cells 0"), not counted (the iPhone and iPad local suites are the iOS evidence). `Build and test (macOS)` hit its 60-minute limit in both attempts during the Release build, after the headless steps passed (2499, 92): environmental, not counted (the local Release build is). Earlier run `48413913538` at `ef5750e3`: all green |
| Shipping gate (14 legs, `REACTOR_SHIP_PUBLISH=1`) | **14/14 pass, 0 IL warnings** in every leg (NativeAOT iPhone and Mac, trimmed Android); the 4f-2 checks pass in every leg (T3) |
| `Animation_CellsReuse` ×5 (Mac) | 10/10 on this branch, 10/10 on #30's `d286bbbc` |
| Behaviors benchmark | 6/6 pass; positive control: every sample rejected, `pass: false`, run failed (the oracle works) |
| Paired renderers gate (Android) | passes under rule 1 (no metric missed twice) |

**4f-1's `hosts/mount` (`ReactorView` ÷ `ReactorPage`, bound 1.10): environmental, not a regression.** It missed at
1.40× and on its rule-1 rerun at 1.19×, and #30's head missed too (1.24×). Interleaved A/B on one emulator session
(clean builds side by side): at 25 iterations (4f-1's gated shape) 4f-1's head `57c1119e` reads 0.994 / 1.001 / 0.981
and #30's `04da98a1` 0.982 / 0.997 / 1.030, all passing; at 9 iterations (where every miss ran) `57c1119e` itself misses
(1.106) and #30's passes (1.033 / 1.043 / 1.014). The sample time is bimodal (≈3.3–4.2 or 4.8–5.1 ms) and a 9-sample
median can split the arms across modes. Re-baselined as a measurement note in spec 907 §4.6.4: the leg is measured at 25
iterations, the 1.10 bound stands. **The behaviors leg at the final code** (clean build, `ce9cc16a`, Android): mount
0.979×, update-all 0.877×, 0 verification failures; the earlier rerun's behaviors legs were void (a stale mutant binary).

**CI at `ce9cc16a`** (#30's `04da98a1` merged, the build job's limit raised to 90 minutes):
- Apple CI `48671988065`: Build and test green (35 minutes; 0 warnings; 2499 and 92); Mac Catalyst 362 / 60 / 0 + interop
  10 / 1 / 0; iOS 351 / 70 / 1, the accepted `RefsInItemComponents` premise flake (#33 fixes it).
- Windows gate `48671987687`: 343 / 79 / 0; interop leg 2 passed, 4 skipped (inventoried).

## PR #31's review: finding → fix → test

0 critical, 0 high, 14 medium, 9 low (seven Claude dimensions, a gpt-6.1-sol cross-check; both families confirmed M1–M3).

| # | Finding | Fix | Test (mutant) |
|---|---|---|---|
| M1 | Behaviors weren't updated when the modifiers object is shared (`template with { … }`): the reconcile sat inside the applier's equal-modifiers shortcut | Reconciled outside it, still not on a take-back | `M1_SharedModifiers_StillRunTheUpdate_…` (RM1) |
| M2 | A failed first mount of an app-owned view left its behaviors attached (no journal; the native never assigned) | `ReactorBehaviors.BeginMount`/`EndMount`: a failed first mount restores the view's Reactor behaviors as they were | `M2_AFailedFirstMountOfAnAppOwnedView_…`: a throwing hook, a factory that throws, one returning null, an update that throws (RM2, RM2b) |
| M3 | A hot-reload flush could render a realized cell's root before that root's own pass migrated it | Each pass migrates its root and every root below it first; a shared set migrates each context once | `ARealizedCellTheParentsFlushRenders_SeesMigratedState_…` with a positive control that the cell rendered in the list's pass (RM3) |
| M4 | The migration wasn't behind WinUI's runtime gate at the call, so "trimmed under NativeAOT" was false | `MetadataUpdater.IsSupported && …` at the call in the pass; `TypesToMigrate` removed; tests use an internal entry no app reaches | `WithoutTheRuntimesMetadataUpdates_APassMigratesNothing_…` (RM4); trimming itself: the shipping gate's AOT legs (T3, owed) |
| M5 | A failed takeover restored the instances but not the takeover's `update` writes to an identity both share | The undo re-runs the owner's declaration | `M5_AFailedTakeOver_GivesASharedIdentityTheOwnersValuesBack` (RM5) |
| M6 | `OnRawMessage` should be named after the event before it ships | `OnRawMessageReceived` / `onRawMessageReceived` (README, CHANGELOG, spec 902, snippets, shipping gate, fixtures) | compile; the HW tests |
| M7 | Windows Toast/Snackbar weren't visible in the gate | Decision (a) + inventory: in the interop leg, skipping on Windows, three `not-applicable` rows | the next Windows gate run |
| D1 | XML docs said "whenever the element differs" | "on every render that reaches the element, in place" | — |
| D2 | `HybridWebViewElement`'s doc recommended `.Retain()` | the instance form `XamlHost(webView)` | — |
| D3 | "replaced" for an unkeyed insertion was imprecise | spec 907 §4.6.2 item 3 and the README say what happens to each instance | `BH1_AnUnkeyedInsertion…` |
| D4 | Spec 902 claimed ✅ before §4.6.4 was filled | 🟡 4f-2, the Windows limitation named | — |
| M2-page (verification) | Page mounts bypassed `ViewApplier`, so a page whose later behavior factory or update threw kept the earlier ones attached | The page handler takes the same failed-mount record | `M2_AFailedPageMount_…` (RM2p) |
| M5-create-only (verification) | A create-only owner keeps the takeover's update writes after a failed takeover's rollback; replaying `create` would break identity | Documented: known limitation L-4 (spec 907 §3.8.6, §4.6.5) | `L4_AFailedTakeOver_RestoresASharedBehaviorsValuesOnlyThroughTheOwnersUpdate` pins both cases |
| T1 | No test for a page behavior dropped by a render | added | `T1_…` (RT1) |
| T2 | No test for a factory that throws or returns null, or an update that throws | covered by M2's theory | M2's four cases |
| T3 | The shipping gate's new checks not run at the head | run at the final head | 14/14 legs, 0 IL warnings, the 4f-2 checks green in each |
| L1–L3 | Raw messages as untrusted input; a recycled cell's page keeps script state; Android raises raw messages off the UI thread | README; `EpochReports`' doc | — |
| L4–L7 | BlazorWebView's instance form; Windows wording; §9 "not reproduced without Reactor"; §6 marked as built | spec 907 | — |
| L8 | The census row attributed HW-M4 to the wrong test | corrected | — |
| L9 | A comment cited "N1" for delegate equality | cites §2.2.1's equal re-render | — |

## Decisions

1. **Toast and Snackbar on Windows (F8), decided by the orchestrator: option (a) with inventory rows.** A documented
   Windows limitation: `Alerts_Toolkit_*` run in the Windows gate's interop leg and skip on Windows with the reason
   "CommunityToolkit defect on unpackaged Windows, pending upstream (spec 907 §9)", inventoried `not-applicable` in
   `windows-skips.tsv` (the inventory holds the reason's ASCII prefix: the runner's console mangles `§`, as for
   `Gate_RadioButton_NestedWrite_IsDelayed`). Measuring a packaged (MSIX) app is on phase 9's list. The fixtures run and
   pass on the four other platforms.

## PENDING-MANUAL (never counted as a pass)

- An IDE's hot-reload edit seen on a device (spec 902 row 138, 4g; Windows WH1).
- Toast and Snackbar in a packaged Windows app (phase 9).
