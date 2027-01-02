# Upstream sync 2 — microsoft/microsoft-ui-reactor `main` into the MAUI stack

Date: 2027-01-01. Branch `maui/sync-upstream-02`, cut from `maui/integration-3` (`3f75fa29c`, PR #41), with upstream
`main` merged in. The policy and the method are sync 1's (`docs/reports/2026-12-05-upstream-sync-01.md`, PR #26).

## 1. Range and result

| | |
| --- | --- |
| Upstream range | `7d7284f94..3cc7e955f` (2026-12-04 → 2026-12-31), 139 commits, 1,087 files changed |
| Fork side | `3f75fa29c`, integration-3 (integration-2 `d3893c7af` + #39) |
| Commits on this branch | `b900f6bae` merge · `284a439d0` MAUI adopts render effects · `84ef307bb` WinUI corpus goldens · `56ea358f0` WM test order fix · `09b179d6f` neutral dirty-only tests · `7c3e8b239` multicast re-render guard, spec 901 §13.8 · `380b8190a` compiled guide pages · `a5342eba3` analyzer and unit-gate fixes · `ceb3755e3` lifecycle goldens · `4586a7167`, `34a922785` review fixes (§2.3) · `2792b01bb` MAUI device tests' analyzer set · `91f3d68ba`, `e8a0b9a33` spec 901 and CHANGELOG · this report |
| Textual conflicts | 19 files (§2) |
| Semantic conflicts found after the merge | 10 (§2.2), each fixed in this branch; 2 more from the review (§2.3) |
| Upstream changes lost | none (§3) |
| Behaviour decisions | 8 (§4); one needs the lead (D2, effect order across components) |

Upstream's commits that touch code the fork moved or split were characterized before the merge: 46 commits, each
with the fork's counterpart (`src/Reactor.Core/**` for the component gate, the render kernel, the child diff,
`RenderContext`, `ContextScope`, the persisted scope and `ComponentNode`; `src/Reactor/Core/RenderContext.WinUI.cs` for
WinUI's hooks; `src/Reactor/Core/Reconciler.ComponentRender.cs` for WinUI's kernel host).

## 2. Conflicts

### 2.1 Textual

| File | Upstream intent | Resolution |
| --- | --- | --- |
| `src/Reactor/Core/Reconciler.cs` (6 hunks) | #1929 same-element skip arm and the walk down a skipped component's output (`descend`); #1959 `BeginNodeRender`/`FlushRenderEffects`/`QueueEffects`; #2020 `EmitRenderError(component, element)` with a lazy name; #1929 `ComponentRerender` moved to `Reconciler.ScopedRender.cs`; new `ComponentNode` fields | The same-instance arm stays in WinUI code ahead of the core gate: MAUI's engine sets `node.Element` before gating and returns early for an unchanged, clean element, so a core arm would misfire there. `RefreshSkippedProps` (core) plus upstream's `descend`. The render region stays the core kernel: upstream's changes go into `WinUIComponentRenderHost` (`BeginNodeRender` once per attempt, before an update installs the props, §2.3; `FlushRenderEffects` + `QueueEffects` in `FlushEffects`; `EmitRenderError(component, element)`). The fork's ancestor-climbing `ComponentRerender` (spec 901 §12.4) is retired for upstream's `ScopedRender`, which requests the host directly; its bound stays the core's `RerenderReentrancy` (`MaxRerenderReentrancy` aliases `RerenderReentrancy.Max` for `Reconciler.Effects.cs`). WinUI's derived `ComponentNode` gains upstream's fields (`Escalated`, `QueuedEffect`, `Renders`, `InSelfTriggeredList`, `Wrapper`, `Rerender`, `ReconciledPass`, `MissEscalated`, `Search`, `OverlayAnchor`, `GaveUpAt`, `OutputVersion`, `VisitOutput`); the core `ComponentNode` gains `RenderContext`. |
| `src/Reactor/Core/Reconciler.Mount.cs` (5) | #1959 per-mount `BeginNodeRender`/`FlushRenderEffects`/`QueueEffects`; #2020 | All three mount paths render through the core kernel with `WinUIComponentRenderHost`, which carries the change. Ours kept. |
| `src/Reactor/Core/ChildReconciler.cs` (3) | #1929/#1962 dirty-only walk over the same children array (`Reconcile` returns the visited indices); #1925 `MayHaveChangedContext` and `ShouldDeclineSkip(control, skipped)`; #2021 comments; `DirtyChildIndices.ToIndices` | The façade returns the core's result. The diff is ported into the core's `ChildReconciler` (`ReconcileDirtyOnly`, generic over the host) and `ChildReconcileHost` (`MayHaveChangedContext`, `ShouldDeclineSkip(control, skipped)`, `NeedsFullWalkWhenSkipped`, `CountDirtyOnlyPass`, `ToIndices`). `WinUIChildHost` maps them to the reconciler; MAUI's `ChildHost` and the neutral test host answer `false`/no-op. |
| `src/Reactor.Core/RenderContext.cs` (7; moved from `src/Reactor/Core`) | #1959 effect scheduling (`_effectsPending`, the staged-cleanup rule, `ScheduledDuring`, `IsRenderEffect`), `UseRenderEffect`, `FlushRenderEffects`/`FlushEffectHooks`; `UseRenderEffect` in WinUI's window, intl and command hooks; #1871 `DefaultIntlAccessor` | Hunks 1, 6, 7 theirs: upstream's scheduling is a superset of the fork's two fixes (a staged cleanup kept when scheduled again; a throwing cleanup cleared first), and its `HasPendingEffects => _effectsPending` replaces the fork's scan. Hunks 2–5 ours, since the fork moved that region (WinUI's hooks) to `RenderContext.WinUI.cs`: the ten `UseEffect` → `UseRenderEffect` edits were ported there by matching each site's following lines; `DefaultIntlAccessor` is a static extension member of `WinUIHooks` (`RenderContext.DefaultIntlAccessor` still resolves); the debounce comment is ported. |
| `src/Reactor.Core/ContextScope.cs` (moved) | #1925/#1960 `ContextCapture.Of`/`Prefix`/`PendingRowRefreshOwner` | `ContextCapture` is WinUI's (`src/Reactor/Core/ContextCapture.cs` in the fork): upstream's class replaced it there; the fork's copy was identical to the base. `ContextScope`'s own upstream changes auto-merged into the core. |
| `src/Reactor/Core/Component.cs` | #1929 `ShouldUpdate()` doc | Ported to `src/Reactor.Core/ReactorComponent.cs` (the cref became a code span); ours kept. |
| `src/Reactor/Core/V1Protocol/ControlRegistry.cs` (3) | #1923 no lock-all on a miss; the flag set on a duplicate too | The fork's core `HandlerTable` already keeps the flag (`_hasBases`); the duplicate-path set is ported into `HandlerTable.TryAdd`. Ours kept. |
| `src/Reactor/Core/PersistedStateCache.cs` (rename/rename) | #1823 removed the `PersistedStateCache` shim and renamed the file `ApplicationPersistedScope.cs` | Renamed in the core, `src/Reactor.Core/ApplicationPersistedScope.cs`, with the shim and its remark removed; upstream's WinUI copy dropped (it would duplicate the type). |
| `src/Reactor/Hosting/Shell/ReactorTrayIcon.cs` | #1985 rewrote `ShowFlyout`'s doc | Theirs, with the cref to the extension member (`WinUIHooks.extension(RenderContext).UseWindow`). |
| `tests/Reactor.IntegrationTests/Packaging/LocalPackageFeedFixture.cs` | #1632 DevTools retired: the pack comment | The fork's pack of `Reactor.Core` kept, with upstream's comment. |
| `tests/Reactor.Tests/Architecture/AdvancedInternalSurfaceTests.cs` | #1869, #1832, #1959 new approved members | Upstream's entries added; `RenderContext::UseRenderEffect` goes to `ApprovedNeutralCoreSurface`, since `RenderContext` is the core's. |
| `.github/workflows/release.yml` | #1878 dropped the "Create GitHub Release" step | Theirs. |
| `tools/reviewer/manifest.json` | #1823 the persisted scope's new path | Points at `src/Reactor.Core/ApplicationPersistedScope.cs`. |
| `CHANGELOG.md` | upstream [Unreleased] entries | Both, fork's first within each heading. |
| `docs/_pipeline/reference-map.yaml` | new reference pages | Both sides' entries. |
| `docs/_website/nav.json` | #1632 removed the tools section; hooks pages renumbered | Upstream's numbering (09-animation … 14-types), the fork's entries kept. |
| `docs/specs/044/swallowed-error-audit.md` | new rows | Merged both. |
| `docs/guide/reconciliation.md`, `docs/guide/reference/components/Component.md` | generated pages | Resolved, then regenerated on Windows (`380b8190a`, §6). |

### 2.2 Semantic conflicts (compiled, or merged cleanly, but wrong)

1. **The render scope** (#1871). `BeginRender` called `ReactorStrings.SetRenderScope`, which the core can't call. The
   core now has a thread-static `ContextScope.Current`, set in `BeginRender`; `ReactorStrings` reads and swaps it.
2. **`partial RenderContext`** (#1890). Upstream's `RenderContext.AnimatedValue.cs` is a partial of a class that now
   lives in another assembly. `UseAnimatedValue` became a `WinUIHooks` extension member, and its two test seams
   (`AnimationFrames`, `ReducedMotionForTest`) a `ConditionalWeakTable` side table. The unit test's object initializer
   became assignments; crefs use `WinUIHooks.extension(RenderContext).UseAnimatedValue(...)`.
3. **`DictionaryIteration`** moved to `src/Reactor.Core/Internal` (the core's `RenderContext` uses it now).
4. **Exit transitions** (#2021 vs the fork). `OnExitCompleted` takes the core's `IChildList<UIElement>`.
5. **The xUnit collection** of the fork's `PersistedMemoryPressureSourceTests` was `"PersistedStateCache"`, which #1823
   renamed: renamed to `"ApplicationPersistedScope"`, or it would run in parallel with the singleton's other tests.
6. **A handler's multicast re-render callback** (`7c3e8b239`). Upstream's `ScopedRender` recognizes a component's
   callback by delegate identity to walk past it. The fork's `Lifecycle_DepthCap_MulticastParentIsInvoked` pins that a
   handler's `before + ctx.RequestRerender` is invoked, not walked past; the root guard compares
   `ReferenceEquals(parent, above.Callback)`.
7. **REACTOR_STATE_006/008 never fired** (#1926, found by Windows CI). `RenderPurityAnalyzer` looked for
   `ShouldUpdate()` on `Component`; the fork declares it on the core's `ReactorComponent`. It walks the base types now
   (`a5342eba3`). The five `mur check` rule tests that failed pass on that fix's CI run (§7.4).
8. **`CiTestProjectCoverageTests`** (upstream's new gate). It requires a direct `dotnet test` step in a workflow with an
   unrestricted `pull_request` trigger. The three MAUI suites run in `maui.yml` and `maui-windows.yml`, whose triggers
   are path-filtered by design, so they are listed in `PrTestExemptions` with that reason, and in the minimum inventory.
9. **The WinUI corpus goldens** of the wrapper generator (`tests/Reactor.Maui.Wrappers.Tests/WinUICorpus`) were
   recorded from the old upstream generator. Re-recorded from upstream main's generator (`84ef307bb`): 41 of 96 changed,
   so the merged generator is byte-identical to upstream's on the whole corpus. The old goldens are the positive
   control: they fail 41 cases against the merged generator.
10. **Upstream's render-purity analyzers reach MAUI** (#1926). `Reactor.Maui` ships `Reactor.Analyzers`, and the rules
    bind to `Microsoft.UI.Reactor.Core.Component`, which is MAUI's component type too. The MAUI device tests reference the
    analyzers as a consumer does, and their Release build (warnings as errors, `maui.yml` and `maui-windows.yml`) failed
    on 47 REACTOR_STATE_002 sites (in 12 files). Every one is a fixture handing handles or logs back to its test through an object
    in `Props` (`Log`, `Reports`, a `lab`), on purpose, so STATE_002 joins that project's documented `NoWarn` list
    (`2792b01bb`), as upstream does for its docs app. The other render-purity rules stay on there.

### 2.3 Review of the resolutions

Both families reviewed the resolutions against upstream (GPT-6.2 Sol and Claude Opus 5.6, read-only, over the
remerge diff, the ports and this report). Claude found no issue. GPT found three:

| Finding | Verdict | Change |
| --- | --- | --- |
| Upstream calls `BeginNodeRender` before an update installs the props; the port began the attempt in `WinUIComponentRenderHost.Render`, after the kernel installed them. A props failure then left an earlier render's queued effects valid. | Right | `4586a7167`: the kernel host gains `BeginAttempt`, called at the top of each attempt; WinUI begins its node render there, MAUI does nothing. Neutral test (a props failure begins an attempt; the hot-reload retry makes two); both fail with the call removed. |
| MAUI's render sets the core's thread-static `ContextScope.Current` and never restores it, so a render entered from inside another leaves a popped scope behind. | Right (only WinUI's strings read it, so no visible effect today) | `34a922785`: `RenderNode` restores the outer value. Engine test; it fails without the restore. |
| MAUI's dirty-only walk skips clean keyed children without asking their handler's `CanUpdate`, which the full keyed walk does. | Not reachable | The dirty-only walk only runs for the very children array the container mounted, so old and new are the same element, and every MAUI `CanUpdate` is a pure function of the two elements that is true for the same one (`ViewHandler`, `RadioButtons`, `CollectionView`, `CarouselView`, `XamlHost`). Claude's review reached the same conclusion from the other side: MAUI resolves a dirty child as "probe each", so it only takes this walk when nothing is dirty. |

## 3. Port ledger

Method as in sync 1: every added, non-trivial line of each upstream commit in the range that touches `src/**` or
`tests/**` is looked up in the merged tree (`tools`: `ledger.py`, kept with the journal). 79 commits.

| Class | Lines | Meaning |
| --- | --: | --- |
| same | 23,974 | in the merged tree at upstream's path |
| moved | 234 | in the merged tree only in a file upstream doesn't have (the core) |
| superseded | 601 | absent from upstream main too (a later upstream commit changed it) |
| fork rewrote | 8 | existed at the base; the fork removed it everywhere |
| not found | 115 | in 12 commits; every one is a hand port below |

**Negative control:** the same run against the pre-sync tree (integration-3) finds 20,175 lines missing in 76 commits.

The 115 lines, by commit:

| Commit | Lines | Where the change is in the fork |
| --- | --: | --- |
| #1871 translatable strings | 7 | `ContextScope.Current` (the core) replaces `ReactorStrings.t_renderScope`/`SetRenderScope`; `DefaultIntlAccessor` is a `WinUIHooks` extension member |
| #1886 FitParent reuse | 1 | `t_rerenderDepth--`: the depth counter is the core's `RerenderReentrancy.Exit` |
| #1890 `UseAnimatedValue` | 18 | `WinUIHooks` extension members; the seams in a side table; crefs in extension syntax; the test initializer as assignments (§2.2 item 2) |
| #1923 ControlRegistry | 21 | the core's `HandlerTable` (`_hasBases`, set on a duplicate `TryAdd` too); `s_hasBaseEntries` doesn't exist in the fork |
| #1929 render only the setter | 23 | `ReconcileDirtyOnly` in the core's `ChildReconciler` with host members for the WinUI-only conditions (`NeedsFullWalkWhenSkipped`, `CountDirtyOnlyPass`); `RerenderReentrancy.Exit`; the same-element arm's `else if` is the core gate's arm; the `ShouldUpdate()` doc on `ReactorComponent` |
| #1926 render-purity analyzers | 1 | the `ShouldUpdate()` doc sentence, on `ReactorComponent` |
| #1925 context skip checks | 10 | `MayHaveChangedContext` and `ShouldDeclineSkip` as host members, called from all three skip arms of the core's diff |
| #1961 `escalated` reason | 2 | the same comment in WinUI's same-element arm; the `SelfTriggered` cref fully qualified |
| #1959 effects after the commit | 16 | `WinUIComponentRenderHost` (`BeginNodeRender` in `BeginAttempt`, §2.3; `FlushRenderEffects` + `QueueEffects` in `FlushEffects`) for every mount and update path; `UseRenderEffect` in `RenderContext.WinUI.cs`; `UseRenderEffect` in `ApprovedNeutralCoreSurface` |
| #1962 own state cost | 4 | the core's dirty-only walk (`sameChildren ? oldFiltered : Filter(...)`, the visited result) |
| #2020 diagnostic work | 10 | `EmitRenderError(component, element, ex)` and the lazy logger names in `WinUIComponentRenderHost` |
| #2021 move in place | 2 | two comments in the core's `ChildReconciler` |

## 4. Behaviour decisions

The default was to adopt upstream's behaviour on MAUI, for parity.

| | Upstream change | MAUI | Test |
| --- | --- | --- | --- |
| D1 | #1918/#1959 built-in subscriptions (`UseRenderEffect`) run right after the render | **Adopted** (`284a439d0`): MAUI's kernel host flushes render effects after the render | Engine test `ABuiltInSubscription_IsInPlaceBeforeTheChildrenMount_AndSeesTheirChanges`: the child changes the observed source while it renders, before any commit or component effect; without the host's early flush (`ReactorRoot` `KernelHost.FlushEffects`) the parent shows "value 0" and the test fails (re-checked after D2; review round 1) |
| D2 | #1918/#1959 a nested component's effects after the commit, in render order (parent first) | **Adopted, in the shared core** (lead's decision, §4.1): MAUI runs them in WinUI's order, from the core's `EffectQueue` both renderers use | `NeutralEffectOrderTests` (core); MAUI engine `Effects_RunAfterTheNativeCommit_InRenderOrder_AParentBeforeItsChildren` and two updated tests |
| D3 | #1929 only the component that set state renders | Already MAUI's behaviour (spec 901 §13.7) | existing conformance + engine tests |
| D4 | #1929 an unchanged element instance skips its render unless a context it reads changed | Already MAUI's: its engine returns before the gate for an unchanged element that isn't dirty; the arm stays WinUI-side | existing |
| D5 | #1929/#1962 dirty-only walk over the same children array | In the core's diff; MAUI's host answers "no context, no full walk", so its output is unchanged | `09b179d6f`: 2 neutral tests (the dirty-only pass visits only the dirty children and returns them; a new array walks all), mutation-checked |
| D6 | #2021 keyed reorders move panel children in place (no Unloaded/Loaded, focus kept) | The core's diff already issues a move; MAUI's `ChildHost` implements it as remove + insert, because MAUI's `Layout` has no move. **Not adopted** on MAUI, functionally correct: a keyed reorder still detaches and reattaches the moved platform views. Phase-9 follow-up (lead's decision) | none new |
| D7 | #2020 skip diagnostic work when nothing listens | Adopted through the shared kernel host on WinUI; MAUI's engine has no such diagnostics | — |
| D8 | #1926 render-purity analyzers REACTOR_STATE_002–008 | **Adopted**: they ship in the MAUI package too and apply to MAUI components (§2.2 item 10). STATE_006/008 needed the base-type lookup (§2.2 item 7) to fire at all | the `mur check` rule tests, green on Windows CI |

### 4.1 D2: one effect order, in the core

Lead's decision: effect order is core semantics, so the renderers must not diverge; MAUI adopts WinUI's (upstream's)
order. The order used to live in each renderer: WinUI queued a component in its kernel host right after its render
and ran the queue in that order; MAUI queued it after its children had reconciled and sorted the queue by depth,
deepest first. It now lives in `Reactor.Core`:

- `EffectQueue<TEntry>` (`src/Reactor.Core/Engine/EffectQueue.cs`): `BeginRender(node)` starts a render attempt and
  retires the node's earlier entry; `ShouldQueue`/`TryAdd` queue a render that is the node's latest and left effects
  pending; `IsCurrent(index)` says whether an entry is its node's latest. `ComponentNode` gains `Renders` and
  `QueuedEffect` (moved from WinUI's derived node).
- WinUI's `Reconciler.Effects.cs` keeps upstream's loop, failure delivery and recorded boundary, theme and contexts;
  its list, its attempt numbering and its "latest entry" test are now the core's (12 lines; the selftest
  lifecycle goldens pin the order).
- MAUI's kernel host begins the attempt in `BeginAttempt` and queues the component in `FlushEffects`, right after the
  render and before `ReconcileChildren`, as WinUI's does; `RunEffects` runs the current entries in queue order after
  the native commit. MAUI's root has no render function of its own, so WinUI's "host root last" has no MAUI
  counterpart.

Tests: `NeutralEffectOrderTests` drives the shared kernel with a host that queues the way both renderers do (render
order with a parent first and siblings in order; a component that renders again runs once, at its latest place; a
render that schedules nothing isn't queued), and the "latest place" case fails with `IsCurrent` always true.
The MAUI engine test renders a three-level tree and checks the order and that each effect sees its own native view
under the root; it, the updated `Effects_RunAfterCommit_ParentFirst_…` and
`Effects_RunInRenderOrder_WhenAMemoizedComponentSeparatesThem` (which pinned deepest first before) fail with the
order reversed.

**Effect failures** (review round 1). MAUI delivered an effect's failure to its boundary inside the loop, so the
fallback unmounted the subtree and the batch's later effects below it were skipped; with parents first, a parent
effect that threw skipped its descendants' effects, on MAUI only. MAUI now runs the whole batch and then delivers
the failures, as WinUI does (spec 901 §13.7). WinUI's loop (upstream's, with the boundary, theme and context values
it records per entry) can't move into the core without changing WinUI's bytes, so MAUI mirrors the policy in
`RunEffects`. Engine test
`AParentEffectThrowsUnderABoundary_TheChildsEffectStillRuns_ThenTheFallbackCleansItUp`: parent effect, child effect,
child cleanup, then the fallback; it fails with the delivery inside the loop. Verification round 2: each entry keeps its
render number through the batch and the failure list, and a failure whose component has rendered again since (a later
sibling's effect rendered the root synchronously) isn't delivered, as WinUI's `node.Renders != queued.Render` check
declines it. Engine test `AFailureWhoseComponentRenderedAgainSince_IsNotDelivered` (the good output stays, no
fallback); it fails on `c4c6d6d06` and with only the delivery check removed. Also from the review:
`AComponentThatRendersTwiceBeforeTheFlush_RunsItsEffectOnce_AtItsLatestPlace` (a parent queued, its child renders
and sets the parent's state, the parent renders again after it: effects "child 1, parent 2"; fails with
`IsCurrent` always true), and `NeutralEffectOrderTests` now pins the core's own part: the kernel queues a component
before `TryRender` returns, and the queue refuses an entry from a superseded render (fails without the
`Renders` check).

Nothing in the MAUI renderer relied on deepest first. The MAUI components that use effects (`UseSystemBackButton`,
`UseWindowLifecycle`, `UseResource`, dialogs, title bars, navigation hosts) attach to a window or start work, in
any order; the system-back order is computed explicitly (depth, then mount sequence) at the time of the back, not
by effect order; refs are set at mount, and the carousel controller and the wrapper slots use no component effects.
The one test that pinned deepest first was the engine test above. Headless suites after the change: MAUI 2721/2721,
engine 95/95, wrappers 149/149; device suites in §7.2.

The fork's own WinUI behaviours that upstream now changes:

- **Lifecycle characterization goldens** (spec 901 §11.4 step 0, `ComponentLifecycleCharacterizationFixtures.cs`). The
  WinUI selftests recorded the old order. 23 steps of 42 changed (Kinds 8, Errors 8, HotReload 4, Rerender 3), exactly
  where upstream's changes predict: no ancestor renders for a self-triggered child (#1929); effects and their trace
  events after the commit; an effect failure logged as "Component effect threw" rather than as a render failure, and
  logged even when a boundary catches it (#1959: `Reconciler.Effects.cs` is byte-identical to upstream's). They were
  harvested on the sync head on Windows (run 53181606592) and re-recorded (`ceb3755e3`); the 19 unchanged steps still
  match their old goldens, which shows the harvest and parse read the logs correctly. Cross-check (review round 1): the same
  fixture file, golden lookups nulled and the depth-cap fixture left out (it reads the fork's `RerenderReentrancy`), run
  on **upstream main `3cc7e955f` itself** (branch `probe/sync2-goldens-upstream`, run 53255756363) logs exactly the new
  goldens: all 42 steps of Kinds, Errors, HotReload and Rerender match, so the fork's WinUI reconciler reproduces
  upstream's lifecycle, traced and untraced.
- **Deep chains** (`Lifecycle_RerenderDepthCap`). On a Debug UI thread, an update from the leaf of a deep component
  chain overflows the stack (9 frames per level; the ninth is upstream's `ReconcileComponentChild`, from #1886). Probe on Windows (branch
  `probe/sync2-deepchain`, run 53182574299), deepest update that completes:

  | Tree | Updates | Overflows |
  | --- | --: | --: |
  | upstream main `3cc7e955f` | 160 | 170 |
  | integration-3 `3f75fa29c` (pre-sync) | 225 | 250 (while mounting) |
  | sync head `7c3e8b239` | 190 | 200 |

  The limit is upstream's (lower there than here). The fixture's host chain goes from 200 to 120 levels; the cap it
  proves deep chains clear is 50, and the loop and multicast parts keep 200 levels. NativeAOT (Release) passed 200.
  Worth an upstream issue: a state change 170 components deep crashes a Debug app.

## 5. API index

Regenerated on macOS (SignaturesGen over the ARM64 type-check build): equal to the committed merged index except the 3
members the Mac's missing XAML compiler drops, which were kept. Against upstream main: additive only (0 removed
lines). The two copies are byte-identical.

## 6. Docs and generators

- `docs/guide`: the 6 stale compiled pages were regenerated on Windows (`maui-windows.yml` with `docs=true`, run
  53178578492) and committed as produced (`380b8190a`): the core diff's `Reconcile` snippet (dirty-only walk) and
  pages quoting moved source regions.
- Spec 901: §12.4 notes the retired ancestor climb; the §13.7 table gives WinUI's new effect timing; a new §13.8
  summarizes what this sync changed in the shared core.
- `tools/Reactor.ModifierGen --check`: clean (positive control: one appended line is reported stale).

## 7. Build and tests

### 7.1 macOS

| Check | Result |
| --- | --- |
| `Reactor.Maui.slnx` Release, clean bin/obj, at `91f3d68ba` and at `71338b4be` (D2) | 0 warnings, 0 errors (warnings as errors) each time |
| `tests/Reactor.Maui.Tests` | 2721/2721 (integration-3: 2721/2721) |
| `tests/Reactor.Maui.Engine.Tests` | 95/95 at the D2 head (integration-3: 92; +3 from this sync) |
| `tests/Reactor.Maui.Wrappers.Tests` (incl. the WinUI corpus, byte-identical to upstream's generator) | 149/149 |
| Neutral core tests (scratch host on macOS) | 50/50, including `RenderEffectPhaseTests`, the 2 dirty-only tests, the attempt test and the 3 effect-order tests (each mutation-checked) |
| WinUI type-check, `src/Reactor` and `tests/Reactor.Tests` Release | 0 diagnostics (positive control: without the `NotNull` that `a5342eba3` added, CS8604 is reported, as it was on Windows) |
| WinUI type-check, `tests/Reactor.AppTests.Host` Release | only the 2 `.xaml.cs` errors the Mac always gives |

`WindowFeatureTests` had an order dependence on `Application.Current` that the merge exposed
(`WM_OpenWindow_WithARenderFunction` fails alone at integration-3 too). Fixed in the test (`56ea358f0`): the class
joins the `GlobalLookState` collection, and the three WM tests ensure an `Application` and restore it.

### 7.2 Device suites (`tests/Reactor.Maui.DeviceTests/run.sh`, `REACTOR_DEVICE_TEST_TIMEOUT=5000`, under `BENCH_EXCLUSIVE`)

Two rounds: r1 at `7c3e8b239`, before the review fixes and D2; r2 at `71338b4be`, the head's MAUI code, after D2
(MAUI's effect order), on clean bin/obj. Passed / skipped / failed:

| Device | r1 default | r2 default | r1 interop | r2 interop (`ReactorInterop=true`) |
| --- | --- | --- | --- | --- |
| Android, emulator-5560 (API 36 Play Store image) | 383 / 83 / 1 (`Desktop_TabOrder_Android`) | 383 / 83 / 1 (the same) | on an API 35 image **21 / 2 / 0** | on an API 35 image **21 / 2 / 0** |
| iPhone 18 Pro, iOS 27.2 (host gesture driver) | **384 / 83 / 0** | **384 / 83 / 0** | **23 / 0 / 0** | **23 / 0 / 0** |
| iPad, iOS 27.2 (host gesture driver) | 395 / 71 / 1 (`Interaction_DragDrop_WindowObserver`) | **396 / 71 / 0** | **23 / 0 / 0** | **23 / 0 / 0** |
| Mac Catalyst | 370 / 96 / 1 (`Desktop_TabOrder_Apple`) | 370 / 96 / 1 (the same) | **23 / 1 / 0** | **23 / 1 / 0** |

The interop leg's 2 Android skips are the Google Maps fixtures, which skip on Android without a key. D2 changed no
count: every suite passed the same fixtures before and after it.

Each failure was rerun alone, at this head and at integration-3, on the same device:

- **`Interaction_DragDrop_WindowObserver`** (iPad): it asserts that the host gesture driver retried no more landings
  with the window observer on than off, and the full run had one retry with it on. Alone: 2/2 passed at the head and
  2/2 at integration-3, with 0 retries each. A driver flake.
- **`Desktop_TabOrder_Apple`** (Mac, r1 and r2): "Tab ×4 from e4: e4 e4 e4 e4 e4", so no Tab reached the app. The Mac's screen
  was locked during the run (`CGSSessionScreenIsLocked`), so the app couldn't become active; the menu-bar fixture
  skips for the same reason, but this one has no such guard. Alone, with the screen still locked, it fails identically
  at integration-3. Environment.
- **Android interop crash**: `java.lang.IllegalStateException: API key not found` on the Maps SDK's own thread, right
  after the first fixture. `UseMauiMaps` runs in interop builds, and this Play Store image initializes the SDK, which
  needs a Google Maps key (the reason the Map fixtures skip on Android, X4). Integration-3's interop build stops at the
  same point on the same image. On an API 35 image the leg passes.
- **`Desktop_TabOrder_Android`**: the search-bar leg (keys typed into a `SearchView` through adb, then Enter) saw one
  submission instead of two, or an IME reset after "ab". Alone, over the evening: 5 failures in 31 runs of this head's
  tree, all while other device suites or builds were running on the Mac, and 0 in 39 runs of the same code built
  elsewhere: 24 of the bare merge `b900f6bae`, 8 of the merge plus this head's MAUI change, and 7 of integration-3. In
  the last, quiet round all three trees passed 8/8, the head's tree included. The full-suite failure (r1 and r2, both
  "t1 typed [a, ab, , b, ]; submitted [b]") then reproduced exactly in **integration-3's full Android suite on the same
  AVD** (383 / 83 / 1). So this is this AVD's input timing in a long run and under load, not this sync's code; the
  fixture's key-injection leg is a candidate for the known-flake list.

The iPhone simulator `FBB64EA5` no longer exists (its iOS 27.0 runtime is gone). These runs use a new iPhone 18 Pro
simulator on iOS 27.2, "Reactor iPhone (sync2)" `6B8971B9`, with WDA on 8113. The Android emulator is a new API 36 AVD
on port 5560: a new API 37.2 AVD, the image earlier phases used, stayed offline. iOS runs used the host gesture driver,
with `ios.log` deleted before it started.

### 7.3 Shipping gate (`tests/Reactor.Maui.ShippingGate/run.sh`, private `REACTOR_SHIP_WORK`)

At `91f3d68ba` (packages `0.0.0-ship.20270101221738`) and again at D2's `71338b4be` (`0.0.0-ship.20270102030030`), private `REACTOR_SHIP_WORK`, the same results both times:

| Leg | Checks | Failures | IL warnings |
| --- | --: | --: | --: |
| pack | ok | — | — |
| headless | 22 | 0 | — |
| csharp ios (iPhone) / ios NativeAOT | 36 / 34 | 0 / 0 | 0 / 0 |
| xaml ios / ios NativeAOT | 14 / 14 | 0 / 0 | 0 / 0 |
| csharp android / android trimmed | 35 / 33 | 0 / 0 | 0 / 0 |
| xaml android / android trimmed | 14 / 14 | 0 / 0 | 0 / 0 |
| csharp maccatalyst / NativeAOT | 35 / 33 | 0 / 0 | 0 / 0 |
| xaml maccatalyst / NativeAOT | 14 / 14 | 0 / 0 | 0 / 0 |

A first attempt was void: the harness restored the packed packages with the device runs' `RestoreSources` override
still set, which hid the packed feed (NU1100 on every leg after pack). The rerun cleared it.

### 7.4 Windows and Apple CI

**`ci.yml`, all tiers** (dispatched on the branch): green at `ceb3755e3` (run 53183359349), at `91f3d68ba` (run
53188532635, the review fixes) and at `71338b4be` (run 53215712919, D2: WinUI on the core's effect queue, with the
lifecycle goldens unchanged, so WinUI's order is too).

| Job at `91f3d68ba` | Result |
| --- | --- |
| Build solution (`Reactor.slnx` Release) | passed |
| Unit Tests | 18,201: 18,182 passed, 19 skipped, 0 failed (+ 36 in the second suite) |
| Selftests 1–3 | 971 each: 970 passed, 1 skipped (the positive control), 0 failed |
| Packaged selftests (MSIX) 1–3 | 963 / 962 / 962: 4 skipped each, 0 failed |
| AOT selftests 1–4 | 0 failures each (10–13 skipped fixtures, AOT-only skips) |
| E2E (winapp ui) 1–2 | 43/43; 236 passed, 2 skipped (the deliberately failing strict-gate proof is a separate step) |
| Integration, AOT trim proof, docs build, doc gates, vulnerable packages, fuzz | passed |

The first run, at `7c3e8b239` (run 53178574963), found what §2.2 items 7–8, §4's lifecycle goldens and deep chains,
and §6's pages fixed: a Release-only CS8604 in a new neutral test, 6 unit failures, 6 stale pages, the 23 golden
steps, and the depth-cap overflow.

**MAUI on Windows, the gate ×3** (`maui-windows.yml`, `gate=true`; integration-3's push run had 426 / 41 / 0 and
interop 14 / 5 / 0). At `71338b4be` (D2): runs 53215718477, 53215724923, 53215731380 passed their build and headless
tests, with device suites **426 / 41 / 0**, 425 / 41 / 1 and **426 / 41 / 0**, and interop **14 / 5 / 0** ×3. The one
failure, `CarouselView_OwnCallCommands_Windows [controls]`, saw one sampled frame go back after the app's target. It
passed alone 3/3 at this head and 3/3 at `91f3d68ba`, before D2 (branch `probe/sync2-pre-d2`, filter runs 53223141358
to 53223179189), and the carousel fixtures use no component effects: a runner frame-timing flake. At `91f3d68ba`:

| Run | Build + headless (Release) | Device suite | Interop leg |
| --- | --- | --- | --- |
| 53188538829 | passed (2721 / 94 / 149) | **426 / 41 / 0** | **14 / 5 / 0** |
| 53188545894 | passed | 425 / 41 / 1 | **14 / 5 / 0** |
| 53188552896 | passed | **426 / 41 / 0** | **14 / 5 / 0** |

The one failure, `CarouselView_Swipe [direct]`, is the touch driver's own premise check ("its move frames were 610 ms
apart (at most 300)"): the runner was slow to inject, so the fixture refused to judge. It passed in the other two
runs. (The gate's first three runs, at `ceb3755e3`, failed their Release build on REACTOR_STATE_002, §2.2 item 10.)

**Apple CI** (`maui.yml`) at `71338b4be` (D2), run 53215715655: build and headless tests passed (2721 / 95 / 149); iOS
**362 / 105 / 0**; Mac Catalyst **372 / 95 / 0**, interop **23 / 1 / 0**. At `91f3d68ba`, run 53188535842: build,
headless and iOS **362 / 105 / 0** passed; Mac Catalyst: see below.

Mac Catalyst device tests, first attempt: 343 passed, 93 skipped, 1 failed, 1 hang: `Inclusion_Readback [controls]`
hung (it passed in this branch's local Mac run, in 98 s). The job then spent its last 55 minutes in the interop leg's
build, which printed nothing more and was cancelled at the job's 150-minute limit. The same interop build at the head
takes 12.5 minutes on this shared Mac, with the compiler at 12.9 s and Reactor's analyzers at 3.3 s of it
(`ReportAnalyzer`), so the analyzers upstream added are not what stalled. Its rerun was superseded by D2's push (and
cancelled); at D2's head the Mac job passed, above.

## 8. Performance

Paired against the new upstream main, as sync 1 did: a temporary workflow on `perf/attrib-sync2` (upstream main plus
one file) runs upstream's `Run-PerfBenchmark.ps1` per shard of `perf-shards.json`, base and head interleaved on one
runner, 12 paired runs. Rounds 1 and 2 measured `7c3e8b239`; the review fixes and D2 change WinUI's render path only by
a per-attempt callback and by the core queue that wraps the same list, and round 3 (run 53238740700: JIT stocks ×2,
AOT stocks, JIT micro) re-measures the head: within noise, with the same +0.4% AOT memory.

Runs 53179398226 (round 1) and 53183481763 (round 2, replicates). Δ is the sync head against upstream main, mean with
95% CI; "noise" means the CI includes 0.

| Shard | Renders/s | Reconcile | Diff | Memory | Skip floor (reconcile) | Alloc B/render |
| --- | --- | --- | --- | --- | --- | --- |
| JIT stocks a | −1.0% noise | +2.2% noise | +2.3% noise | −0.1% noise | **+5.8% [+1.5, +10.0]** | +0.2% noise |
| JIT stocks b | −2.7% noise | **+10.0% [+0.4, +19.5]** | +9.0% noise | −0.2% noise | +21.0% noise | +0.1% noise |
| JIT stocks c | −2.4% noise | +4.3% noise | +3.3% noise | −0.3% noise | +2.8% noise | 0.0% noise |
| JIT stocks d | +2.2% noise | −1.0% noise | −1.3% noise | **+0.5% [+0.1, +0.9]** | +0.4% noise | −0.1% noise |
| AOT stocks a | −0.6% noise | −0.1% noise | −1.1% noise | **+0.3% [0.0, +0.6]** | +1.6% noise | 0.0% noise |
| AOT stocks b | +0.1% noise | +0.2% noise | +1.7% noise | **+0.4% [+0.1, +0.7]** | −1.0% noise | 0.0% noise |
| JIT keyed list | +1.0% noise | −1.8% better | −1.7% better | −0.5% noise | — | +0.3% noise |
| JIT flex | +2.3% noise | +1.0% noise | −0.9% noise | +0.6% noise | — | **+1.7% [+0.5, +3.0]** |
| JIT data grid | −2.5% noise | +1.6% noise | +1.6% noise | −0.2% noise | — | −0.1% noise |
| AOT keyed list | −0.3% noise | −0.6% noise | −0.6% noise | +0.6% noise | — | 0.0% noise |
| AOT flex | +0.8% noise | −6.1% better | −6.1% better | −3.5% better | — | −1.8% better |
| AOT data grid | +1.7% noise | −2.4% noise | −2.4% noise | +0.2% noise | — | 0.0% noise |
| JIT micro (37 reconciler benches) | every bench within noise by the harness's rule | | | | | |
| *Round 3, at `71338b4be` (D2):* | | | | | | |
| JIT stocks e | −1.4% noise | +0.9% noise | +1.1% noise | −0.6% better | +3.5% noise | −0.1% noise |
| JIT stocks f | −2.0% noise | +0.8% noise | +0.7% noise | −0.2% noise | −9.1% better | 0.0% noise |
| AOT stocks c | +0.2% noise | +0.5% noise | 0.0% noise | **+0.4% [+0.1, +0.7]** | −0.5% noise | 0.0% noise |
| JIT micro (37 benches) | every bench within noise | | | | | |

Reading: the two JIT flags in round 1 don't replicate. Stocks a flags the skip floor and not the headline reconcile,
stocks b the reverse, and the round-2 replicates c and d show neither. JIT flex's allocation is +1.7% while AOT flex's
is −1.8%. The one consistent signal is working-set memory, +0.3–0.5%, in four of six stocks runs. This is the
stack-level item sync 1 recorded (+0.4–1.5% on every PR in the stack, tracked for phase 9), not something this sync
adds.

For scale, upstream's own drift since sync 1 (7d7284f9 → 3cc7e955, JIT stocks, same runner type): reconcile −37%,
skip-floor reconcile −96%, allocation per render −60%, Gen0 −19%. The stack keeps all of it.

## 9. Open items and the lead's decisions

1. **D2, effect order across components: decided, MAUI adopts WinUI's order** (§4.1).
2. **D6, MAUI keyed reorder: a phase-9 follow-up** (lead's decision). MAUI still detaches and reattaches moved
   children (no `Layout.Move`), which is functionally correct; a focus-keeping in-place move is platform work.
3. **Release tooling: a phase-9 release-readiness item** (lead's decision). #1878's `Publish-GitHubRelease.ps1`,
   `ReleaseChecks.ps1` and `release-notes.template.md` list upstream's three packages, not the fork's
   `Microsoft.UI.Reactor.Core`; they must before the fork publishes a release.
4. **Deep chains** (§4): upstream's Debug stack limit; the fixture's host chain is 120 levels now. An upstream issue is
   worth filing.
5. **The iPhone simulator** was replaced, and Android ran on a new API 36 AVD (§7.2).
6. **PR-base ledger gate.** As in sync 1 (§7.2 there), a PR whose base is pre-sync sees upstream's transforms-ledger
   changes as its own. `maui/integration-3` is pre-sync, so the PR's Unit Tests may report it; the proof method is
   sync 1's.
7. **Fixture hardening, proposed for the flake owner:** `Desktop_TabOrder_Apple` should skip, as the menu-bar fixture
   does, when the Mac app can't become active (a locked screen); `Desktop_TabOrder_Android`'s search-bar leg is
   timing-sensitive under load (§7.2).

## 10. Notes for future syncs

- Characterize first: list the upstream commits that touch files the fork moved, with their fork counterparts, before
  merging.
- The port ledger's negative control (the pre-sync tree) is cheap and shows the ledger can find missing lines.
- WinUI's selftest goldens for the component lifecycle are the fork's; an upstream behaviour change makes them fail by
  design. Harvest them on Windows with the golden lookups nulled and compare step by step before re-recording.
- Release-only analyzers: run the Mac WinUI type-check after every test added, not only after the merge.
- Upstream's new analyzers reach the MAUI projects that reference `Reactor.Analyzers`; build `Reactor.Maui.slnx` in
  Release before pushing.
- A harness that runs `run.sh` with `RestoreSources` set must unset it for the shipping gate, whose packed feed it
  would otherwise hide.
- Temporary branches of this sync on the fork: `perf/attrib-sync2`, `probe/sync2-deepchain`, `probe/sync2-goldens`
  (evidence only; delete after the review).
