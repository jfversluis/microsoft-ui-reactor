# Upstream sync 1 — microsoft/microsoft-ui-reactor `main` into the MAUI stack

Date: 2026-12-05 (final merge 2026-12-06). Branch `maui/sync-upstream-01`: upstream merged onto the 4e-1 head `ef3440377`, then the final 4e-1 head `d9f7ef0d3` merged in (§7.1).

## 1. Range and result

| | |
| --- | --- |
| Upstream range | `14172dce0..7d7284f94` (2026-11-22 → 2026-12-04), 123 commits (118 first-parent) |
| Fork side | `ef3440377` (the pushed `maui/phase-04e-desktop` head at the start); the final 4e-1 head `d9f7ef0d3` merged in `2ed3fc46b` |
| Commits on this branch | `fdb838ae3` merge · `99b64a8ef` reserve the core's assembly name · `8decf516d` core tests for the ported fixes · `48cf26d60` spec renumbering 067–072 · `9735b4360` API reference for the core's bases · `c203ba874` CHANGELOG · `4cf64a5e4` report · `a8e5a783f` spec 065 → 900 · `2158f3868` reference review fix · `87024f45e` gallery-lint references · `8bebf020f` reviewer manifest · `2ed3fc46b` final 4e-1 merge · `370a66f42` report update · `896286f74` the 4e-1 gate report merge · PR #26 CI fixes (reference pages, this section) |
| Textual conflicts | 16 files (as the trial merge predicted) |
| Semantic conflicts | 5: the assembly rename (core InternalsVisibleTo), upstream's reference generator vs. the extracted surface, the shipped-name reservation, upstream's gallery-lint reference set and reviewer-manifest coverage (both found by Windows CI) |
| Upstream changes lost | none found (§3) |
| Design-level conflict | none: upstream's spec 067 (table-driven modifiers) is all WinUI-side code under `src/Reactor`, which the extraction left in place |

Upstream's generated files (`*.Generated.cs`, 7 files) all live in `src/Reactor/Core`, which the fork did not move. They
merged without conflict, and `dotnet run --project tools/Reactor.ModifierGen -- --check` reports nothing stale. Positive
control: one appended line makes it report `stale: src/Reactor/Core/ElementPool.Generated.cs`. No generator output path
or partial split needed changing.

## 2. Conflicts

| File | Upstream intent | Fork intent | Resolution |
| --- | --- | --- | --- |
| `src/Reactor/Core/Reconciler.cs` | #1706 split it into per-concern partials; #1712 moved static partials to classes; later fixes | phase 2 moved the component gate, render kernel, re-render cap and `ComponentNode` into the core (21 hunks) | Took upstream's file and partials. Re-applied all 21 fork hunks where the code now lives (`tools`: a hunk locator that matched each hunk's old text in exactly one partial). Before that, the fork-replaced regions were checked to be byte-identical between the base and upstream, so no upstream edit sat under a fork rewrite. Hunks landed in `Reconciler.cs` (15), `Reconciler.ExitTransitions.cs` (3), `Reconciler.Navigation.cs` (2), `Reconciler.SourcePublishing.cs` (1), `Reconciler.ReactorState.cs` (1). |
| `src/Reactor/Core/ChildReconciler.cs` | #1742 `ReplaceUnmounted`; #1661 update `childIndex`; #1680 `ApplyAmbientEnterAnimation(…, reconciler)`; #1712 `GestureDispatch`; #1710 `KeyframesRebuiltOnSkip`; #1654 `ImplicitAnimationSlots.Claim` | the diff is the core's generic `ChildReconciler<TElement,TNative,THost>`; this file is WinUI's façade and `WinUIChildHost` | Kept the façade. Ported each upstream change to its new home: `WinUIChildHost.NeedsRefreshOnSkip` (#1712, #1710), `OnInsertedUnderAmbient` (#1680), `ApplyAmbientMove` (#1654). The neutral parts go into the core: `IChildReconcileHost.UpdateChildTracked` gains `int childIndex`, passed from all four engine arms (#1661), and `ReplaceUnmounted` becomes the core's `ChildListExtensions.ReplaceUnmounted<TNative>`, used at all four engine replace sites (#1742). MAUI's `ChildHost` and the test host take the new parameter. Two new engine tests fail with either port reverted. |
| `src/Reactor/Core/ChildCollection.cs` (auto-merged) | #1742 added `ChildCollectionExtensions.ReplaceUnmounted(IChildCollection…)` | `ReplaceChildWithExitTransition` now takes the core's `IChildList<UIElement>` | Dropped the WinUI-only extension in favor of the core's generic one, which `Reconciler.ExitTransitions` uses too. |
| `tools/Reactor.DocPipeline/ReferenceGen/ReferenceGenerator.cs` | #1691/#1730 rewrote the generator: metadata + XML per assembly | read `Microsoft.UI.Reactor.Core.xml` beside the framework's | Took upstream's rewrite. `NeutralCoreInputBeside` adds the core's XML and DLL as an input when they sit beside the framework's, in both `Generate` overloads. Follow-up `9735b4360` is in §6. |
| `tests/Reactor.Tests/Architecture/AdvancedInternalSurfaceTests.cs` | #1673 renamed `CoreAssemblyName` and messages | resolves the scanned core's name dynamically (two cores: WinUI's and the neutral one) | Kept the fork's dynamic scan, with upstream's renamed message text. |
| `tests/Reactor.Tests/CheckCommandTests/TestCompilation.cs` | added the `Microsoft.UI.Reactor` prefix | the same line, with a comment about the core | One line, with the fork's comment reworded to cover both. |
| `tests/build_metrics/ci/BuildMetricsLib.Tests.ps1` | renamed DLL and new sort order | Core package rows | Upstream's rows and asserts, plus the fork's Core rows and asserts. |
| `tests/coverage/ci/Measure-Coverage.ps1`, `tools/coverage/run-coverage.ps1` | renamed DLLs | `Microsoft.UI.Reactor.Core.dll` instrumented too | Upstream's names plus the Core DLL. |
| `coverage.settings.xml` | renamed module filter | Core module filter | Both. |
| `build/pipelines/templates/reactor-build-steps.yml` | renamed signing globs | Core signing glob | Upstream's globs plus the Core glob. |
| `.gitignore` | dropped `/site/` (MkDocs → Blume) | MAUI artifacts | Upstream's removal, plus the fork's lines. |
| `CHANGELOG.md` (3 hunks) | upstream [Unreleased] entries | fork [Unreleased] entries | Both sets, fork's first within each heading. |
| `docs/_pipeline/templates/getting-started.md.dt` + compiled copy | #1692 rewrote the page | listed the Core nupkg under `mur pack-local` | Upstream's page. The listing now lives in `CONTRIBUTING.md`, which gains the Core line. |
| `docs/_pipeline/templates/reactor-vs-xaml.md.dt` + compiled copy (modify/delete) | #1692 replaced the page with `xaml-developers` | snippet paths into `src/Reactor.Core` | Deleted, as upstream did. `xaml-developers` has no stale snippet path. All 113 `snippet="source:…"` references resolve. |

Semantic conflicts that compiled cleanly but were wrong:

- **Assembly rename (#1673).** `Reactor.dll` is now `Microsoft.UI.Reactor.dll`, and `Reactor.Advanced` is `Microsoft.UI.Reactor.Advanced`. The
  core's `InternalsVisibleTo Include="Reactor"`/`"Reactor.Advanced"` would have hidden every engine internal from WinUI.
  Fixed in the merge. `NeutralCoreBoundaryTests` (IVT parity and the forwarded-type resolution, now by
  `Microsoft.UI.Reactor`) would have caught the IVT half on Windows CI.
- **Shipped-name reservation (#1664/#1673).** `mur --create` refuses names that shadow a shipped assembly; the core is one
  (`99b64a8ef`, with its test row).
- **Reference generator (#1691/#1730) vs. the extraction.** See §6.
- **Reviewer manifest (#1706) vs. the fork's partial.** Upstream's split added `EveryReconcilerPartialIsInSomeBatch`,
  which requires every `Reconciler.*.cs` to be listed in `tools/reviewer/manifest.json`. The fork's
  `Reconciler.ComponentRender.cs` (phase 2b) wasn't listed. It isn't a leftover: it holds `WinUIComponentRenderHost`,
  WinUI's side of the core's component render kernel, which replaced the render loop that upstream's split keeps in
  `Reconciler.cs`. It is now listed beside `Reconciler.cs` and its Mount/Update partials in the safety-1, lifecycle-1
  and general-1 batches (CI run at `87024f45e`: the only failure of 17,326).
- **Gallery-lint binding (#1785) vs. the extraction.** These are upstream's new Roslyn tests. Their reference set had
  `Microsoft.UI.Reactor.dll` but not the neutral core, so the gallery's `UseState`/`UseReducer` (declared on the core's
  `ReactorComponent`) and the helpers taking an `Element` (based on `ReactorElement`) didn't bind. That gave 12
  failures in Windows CI's unit tests (run 47549585579).
  - Fix: the core is now in that reference set.
  - Two assertions now name where the hook really lives (`Microsoft.UI.Reactor.Core`, `ReactorComponent`). They are
    as exact as before.
  - A new positive control: without the core the hook is unbound, and a hook stubbed in source binds to the stub, so
    the assembly check still separates them.
  - Reproduced and verified on macOS, with the gallery-lint classes compiled against the ARM64 WinUI build: 11 of
    these failures before, 327/327 after. Dropping the core reference brings back those 11, and the new control fails
    as well. The lint is test-only; `mur check` takes its references from `project.assets.json`, which includes the
    core.

## 3. Port ledger

Method (`devruns/sync1/tools/ledger.py`, not committed): for every upstream commit in the range that touches
`src/Reactor/**` or `tests/Reactor.Tests/**` (78 of 123; the other 45 touch only docs, workflows, samples, tools or other
tests and merged with no overlap beyond §2), each added non-trivial line of its diff is looked up:

- *same*: in the merged tree, in the same file or wherever upstream `main` itself holds it;
- *superseded*: absent from upstream `main` too (a later upstream commit changed it);
- *fork-rewrote*: existed at the base, and the fork removed it everywhere (code the extraction replaced on purpose);
- *moved*: present in the merged tree only in a file upstream doesn't have, such as `src/Reactor.Core/**`;
- *lost*: none of the above.

Lines an upstream commit deleted were checked too. Any still in the same file of the merged tree but not in upstream's
file would be flagged; only 2 were, both the fork's own `ComponentRerender._owner` field.

File-level check: no file exists only in upstream `main` without the fork having deleted it. No file exists only in the
merged tree without the fork having added it.

Controls:

- **Negative control.** Run against the fork parent (no merge): 77 of 78 commits are flagged `LOST?`.
- **Positive control.** The ledger flags exactly the 6 commits whose lines were ported in transformed form. It finds #1742's
  `ReplaceUnmounted` body at its new location (`68fabe318`: 11 lines *moved* into
  `src/Reactor.Core/Engine/ChildReconcileHost.cs`).

Each flagged line was then mapped by hand.

| Verdict | Commits |
| --- | --- |
| landed as-is | 71 |
| landed, with the fork's rewrites re-applied over it (Reconciler split) | 1 |
| ported, transformed into the core and `WinUIChildHost` | 5 |
| landed + adapted (assembly rename) | 1 |
| superseded / not applicable | 0 |
| lost | 0 |

Per commit (line counts from the ledger; *lost* is 0 for every commit after the hand mapping):

| Commit | Upstream change | Verdict | Lines (same / moved / superseded / fork-rewrote) |
| --- | --- | --- | --- |
| `e7b907322` | Fail the build when the app assembly name shadows a reference (#1667) | landed as-is | 104 / 0 / 15 / 0 |
| `244b77b22` | Spec 066 layer 1: share implicit animation keys through ImplicitAnimationSlots (#1654) | landed as-is | 418 / 0 / 51 / 0 |
| `e24d1a498` | Restore XML documentation diagnostics in Reactor.Tests (#1658) | landed as-is | 43 / 0 / 0 / 0 |
| `dbda02aa1` | Fix themed foreground on RichTextBlock (#1655) | landed as-is | 55 / 0 / 9 / 0 |
| `1f0784368` | Spec 066 layer 3: pool lanes and the native VisualTaken marker (#1656) | landed as-is | 492 / 0 / 63 / 0 |
| `defbf2a39` | Spec 066 layer 2: compositor-only implicit transitions (#1661) | ported (transformed): the update-stagger `childIndex` now flows through the core's `IChildReconcileHost.UpdateChildTracked(…, int childIndex)` from every engine arm (`src/Reactor.Core/Engine/ChildReconciler.cs`) into `WinUIChildHost` | 495 / 2 / 21 / 0 |
| `0234f14f3` | Name the shipped assemblies after their package ids (#1673) | landed + adapted: upstream's renamed messages kept; the `CoreAssemblyName` const is gone because the fork resolves the scanned assembly's name dynamically (`coreIndex.AssemblyName`); core IVT and `NeutralCoreBoundaryTests` follow the rename | 125 / 0 / 0 / 0 |
| `561c55739` | Spec 066 layer 4: transforms always on the composition visual (#1668) | landed as-is | 185 / 0 / 23 / 0 |
| `1154b5abf` | Spec 066 layer 5: .TransformOrigin(x, y) (#1671) | landed as-is | 283 / 0 / 14 / 0 |
| `a851745d1` | Clear a pooled control's leaked local values on return (#1695) | landed as-is | 22 / 0 / 16 / 0 |
| `e46a5b854` | Fix stale ItemsRepeater rows after reorders (#1686) | landed as-is | 340 / 0 / 0 / 0 |
| `8ed5346f9` | Restart an opacity keyframe that XAML's opacity push stopped (fixes flaky OpacityLoop selftest) (#1682) | landed as-is | 151 / 0 / 106 / 0 |
| `0951bc4db` | Play an exit .Transition() declared on a keyed Memo (#1696) | landed as-is | 68 / 0 / 0 / 0 |
| `c95366ec0` | Clear a .Ref declared on a keyed Memo or ModifiedElement on unmount (#1697) | landed as-is | 55 / 0 / 1 / 0 |
| `2c8b89a7f` | Restart an enter fade that XAML's first opacity push stopped, and end it at the element's opacity (#1680) (#1701) | ported (transformed): `ApplyAmbientEnterAnimation(control, kind, _reconciler)` in `WinUIChildHost.OnInsertedUnderAmbient` (the engine calls it from every insert arm) | 212 / 0 / 20 / 0 |
| `67a982813` | Gallery: align header weight, card images, and nav glyphs with WinUI Gallery (#1610) | landed as-is | 28 / 0 / 0 / 0 |
| `41d360e5b` | Use linear easing for non-spring layout animations (#1689) | landed as-is | 2 / 0 / 0 / 0 |
| `dbb6cebe9` | Fix flaky exact-byte allocation check in LayoutModifiersTests (#1705) | landed as-is | 10 / 0 / 0 / 0 |
| `4df0f6feb` | Split Reconciler.cs into per-concern partial files (#1706) | landed + fork hunks re-applied: upstream's split taken; the 136 lines the fork had already rewritten (component gate, render kernel, re-render climb) stay rewritten — all 21 fork hunks re-applied to the partials; the 19 "moved" lines are found in `src/Reactor.Core/Engine/{ComponentGate,ComponentRenderKernel,RerenderReentrancy}.cs` | 6710 / 19 / 338 / 136 |
| `d73cdc261` | Break ApplyModifiers into per-family helpers (#1711) | landed as-is | 194 / 0 / 30 / 0 |
| `7e136d5be` | Reapply a refused WindowLevel.AlwaysOnTop when the app is activated (#1714) | landed as-is | 62 / 0 / 0 / 0 |
| `82f92dc04` | Move all-static Reconciler partials into internal static classes (#1712) | ported (transformed): `GestureDispatch.HasGestureOrDragSlots` in `WinUIChildHost.NeedsRefreshOnSkip` (one predicate serves all three engine skip arms) | 2164 / 0 / 9 / 0 |
| `c3bf4299d` | Move composition state off process-wide statics into a per-control CompositionState (#1713) | landed as-is | 259 / 0 / 10 / 0 |
| `2cac4959a` | Skip unchanged renders for rebuilt animation declarations (#1710) | ported (transformed): `Reconciler.KeyframesRebuiltOnSkip` added to `WinUIChildHost.NeedsRefreshOnSkip` | 267 / 0 / 0 / 0 |
| `dc21094d7` | Docs: move the site to Blume, add a home page and Showcase (#1690) | landed as-is | 9 / 0 / 0 / 0 |
| `a77944049` | Compare XYFocusKeyboardNavigation in the modifier skip gate (#1719) | landed as-is | 13 / 0 / 0 / 0 |
| `789c91b50` | Docs: generate the full API reference from the XML docs (#1691) | landed as-is | 12 / 0 / 0 / 0 |
| `3ee1efb6d` | Preserve opacity keyframe playback and restore declared values (#1688) | landed as-is | 104 / 0 / 0 / 0 |
| `d0846dd08` | Move Reconciler.InteractionStates into an internal static InteractionStateApplier (#1725) | landed as-is | 255 / 0 / 18 / 0 |
| `f2a76dcc7` | Docs: new Get started and tools pages, version menu, Changelog (#1692) | landed as-is | 6 / 0 / 0 / 0 |
| `c0e0eb077` | Share the Foreground dependency property lookup across modifier paths (#1687) | landed as-is | 159 / 0 / 49 / 0 |
| `1d0aef979` | Bypass the system proxy for devtools loopback HTTP and instrument the Devtools selftests (#1729) | landed as-is | 137 / 0 / 2 / 0 |
| `bd9eb3f12` | Add spec 067 layer 0 modifier contract tests (#1726) | landed as-is | 458 / 0 / 134 / 0 |
| `d22615dbf` | Clear RequestedTheme when a control returns to the pool (#1732) | landed as-is | 3 / 0 / 3 / 0 |
| `73a694d12` | Add the spec 067 modifier schema and derive the analyzer gates from it (#1734) | landed as-is | 484 / 0 / 78 / 0 |
| `68fabe318` | Refuse docs screenshots that show a render error; fix Win2D replace dropping a sibling (#1742) | ported to the core: `ReplaceUnmounted` is `ChildListExtensions.ReplaceUnmounted<TNative>` in `src/Reactor.Core/Engine/ChildReconcileHost.cs`, used by all four engine replace sites and by `Reconciler.ExitTransitions`; the ledger finds its body there (11 lines "moved") | 143 / 11 / 0 / 0 |
| `00b463a66` | Spec 067 layer 1b: generated modifier probes and the frozen matrix selftest (#1736) | landed as-is | 109 / 0 / 0 / 0 |
| `e75e9774b` | Spec 067 layer 2a: generate the modifier skip equality and Merge bodies (#1737) | landed as-is | 416 / 0 / 0 / 0 |
| `9e985ac04` | Release padding when .Padding and an inline edge drop together (#1751) | landed as-is | 5 / 0 / 3 / 0 |
| `90598cb39` | Spec 067 layer 2b: generate AppliedModifierMap and the ThemeRef rows (#1738) | landed as-is | 278 / 0 / 0 / 0 |
| `cad42c21b` | Preserve Flyout hover foreground across equivalent brush rebuilds (#1740) | landed as-is | 38 / 0 / 12 / 0 |
| `2539c8d26` | Spec 067 layer 3a: generate the sizing and alignment apply arms (#1744) | landed as-is | 30 / 0 / 16 / 0 |
| `40fca4f0f` | Spec 067 layer 3b: generate the automation and focus apply arms (#1745) | landed as-is | 96 / 0 / 2 / 0 |
| `81ec7d6f1` | Spec 067 layer 3c: generate the typography apply arms (#1746) | landed as-is | 32 / 0 / 2 / 0 |
| `583ecb33f` | Spec 067 layer 3d: generate the IsEnabled and CornerRadius apply arms (#1747) | landed as-is | 23 / 0 / 0 / 0 |
| `6af6d00eb` | Spec 067 layer 3e: generate the IsVisible and ToolTipPlacement apply arms (#1748) | landed as-is | 41 / 0 / 2 / 0 |
| `2a7fa33ed` | Spec 067 layer 4a: generate Padding's receiver write and reader (#1750) | landed as-is | 90 / 0 / 12 / 0 |
| `91754c813` | Spec 067 layer 4b: generate BorderThickness's receiver write and reader (#1752) | landed as-is | 43 / 0 / 0 / 0 |
| `93ecabb7c` | Refresh resolved theme brushes when WinUI applies a contrast theme (#1755) | landed as-is | 175 / 0 / 0 / 0 |
| `7a3c7085c` | Fix Flyout target foreground restoration (#1741) | landed as-is | 170 / 0 / 29 / 0 |
| `d88df3fe5` | Spec 067 layer 5a: declare pool resets in the schema and pin them (#1756) | landed as-is | 101 / 0 / 18 / 0 |
| `7b7749472` | Spec 067 layer 5b: generate the pool's modifier reset (#1757) | landed as-is | 237 / 0 / 9 / 0 |
| `94acd6f38` | Spec 067 layer 5c: generate PoolableTypes and finish layer 5 (#1758) | landed as-is | 34 / 0 / 0 / 0 |
| `e5b8c2eef` | Spec 067 layer 6a: pin the VisualOwningModifiers key set (#1765) | landed as-is | 16 / 0 / 0 / 0 |
| `20c04b201` | Release .WithFlyout on pool return and when it's dropped (#1753) (#1754) | landed as-is | 153 / 0 / 5 / 0 |
| `5bf4fb8cb` | Spec 067 layer 6b: generate the composition metadata (#1768) | landed as-is | 60 / 0 / 1 / 0 |
| `ecdb5de25` | Spec 067 layer 7: generate the accessibility arms (#1772) | landed as-is | 116 / 0 / 0 / 0 |
| `128d0a473` | Build mur offline; let loc translate fall back to an installed Copilot CLI (#1773) | landed as-is | 242 / 0 / 0 / 0 |
| `c414a001d` | Warm up the loopback HTTP path once per selftest host (fixes #1718) (#1770) | landed as-is | 151 / 0 / 0 / 0 |
| `e10a174b9` | Observe the ConnectedNav options window at operation start (#1771) (#1775) | landed as-is | 27 / 0 / 0 / 0 |
| `807b345eb` | Guard CI build reproduction docs against drift (#1760) | landed as-is | 132 / 0 / 0 / 0 |
| `1d376952a` | Wire Reactor source mapping for every sample built from source (#1774) | landed as-is | 107 / 0 / 0 / 0 |
| `662fc6aee` | Retire REACTOR_POOL_001; its writes report REACTOR_MOD_002 (spec 067 §13 Q4) (#1776) | landed as-is | 340 / 0 / 0 / 0 |
| `49771ba7b` | Authenticate the DevTools HTTP single-instance probe (#1759) | landed as-is | 35 / 0 / 0 / 0 |
| `2563df5eb` | Fix Markdown drag routing past nested scroll hosts (#1500) | landed as-is | 31 / 0 / 0 / 0 |
| `2e3139817` | Harden RichTextBlock scroll-anchor rearming and lifetime (#1786) | landed as-is | 117 / 0 / 0 / 0 |
| `e89b118ce` | Wrapper generator: text-or-element slots, slot ownership and descriptor-mode metadata registration (#1799) | landed as-is | 265 / 0 / 21 / 0 |
| `8fa86b07b` | Fix gallery-lint shadowing with SemanticModel (#1785) | landed as-is | 489 / 0 / 0 / 0 |
| `1f5ba8237` | Wrapper generator: icon-typed slots accept IconData (#1800) | landed as-is | 128 / 0 / 1 / 0 |
| `94f9f9e9e` | Wrapper generator: element slots restore the control's constructor default on release (#1807) | landed as-is | 98 / 0 / 6 / 0 |
| `919ec86b6` | Fix stuck hover brushes and Border record/modifier precedence with reused brushes (#1780) (#1783) | landed as-is | 65 / 0 / 0 / 0 |
| `bdbeafbef` | Wrapper generator: an event's callback turns on the bool that gates it (#1803) | landed as-is | 222 / 0 / 2 / 0 |
| `d9f6f9238` | Wrapper generator: infer element and text-or-element slots (#1808) | landed as-is | 297 / 0 / 1 / 0 |
| `53b094b80` | Wrapper generator: fluent modifiers for surfaced members (#1806) | landed as-is | 315 / 0 / 0 / 0 |
| `ebadfa060` | Make Border BorderBrush and Canvas Background modifiers win over the record (#1790) | landed as-is | 96 / 0 / 17 / 0 |
| `afc51647a` | Wrapper generator: Reactor Command support for ButtonBase-derived wrapped controls (#1805) | landed as-is | 444 / 0 / 0 / 0 |
| `7020f0c88` | Remove the legacy ModifiedElement record (#1819) (#1820) | landed as-is | 52 / 0 / 4 / 0 |
| `3bc8c7053` | Keep the wrapper's modifier winning on a shared target after an update (#1787) | landed as-is | 807 / 0 / 0 / 0 |

## 4. Spec renumbering

Upstream owns 067 (`067-table-driven-modifiers.md`) and will keep numbering upward, so the fork's specs moved to 9xx
(`48cf26d60`, `git mv`):

| Old | New |
| --- | --- |
| 065-maui-renderer | 900-maui-renderer (follow-up commit, see below) |
| 067-shared-core | 901-shared-core |
| 068-maui-feature-inventory | 902-maui-feature-inventory |
| 069-maui-navigation | 903-maui-navigation |
| 070-maui-controls | 904-maui-controls |
| 071-maui-look | 905-maui-look |
| 072-maui-desktop-interaction | 906-maui-desktop-interaction |

References were rewritten by origin against the merge's parents. A line identical to one in the fork parent (and not in
upstream's), or written in the merge, is the fork's: 975 lines in 329 files were renumbered (code comments, exception
and test messages, docs, templates and their compiled copies, reports, the CHANGELOG, workflows). A line that came from
upstream keeps "spec 067": 128 lines, all meaning the table-driven modifiers. Three hand fixes followed, for references
not written as "spec NNN" ("… and 068 §3", "**A new spec, 072**", a wrapped "070 §5"). The 4c-1 report's note
predicting this collision keeps the old numbers. `901-shared-core.md` opens with the old → new map. Spec 065 (the MAUI renderer) followed in a separate
commit, by the same origin-aware rewrite: 900-maui-renderer, 57 lines in 36 files (upstream has no spec 065, so no
upstream line was kept). The repository has no spec-reference
lint, so none was added. After the rewrite, no "spec 067–072" outside upstream's lines remains, except that note.

## 5. API index

`skills/reactor.api.txt` and the plugin copy are byte-identical. They merged without conflict, and against upstream
`main` the diff is additive only: 11 added lines, 0 removed. Every upstream addition is present.

```
+ Equals(ReactorElement other) → bool                       (Element)
+ ### class ReactorComponent / Render() → ReactorElement
+ ### record ReactorElement / Key, Equals ×2, GetHashCode, ToString
```

The generator was run on the merged tree (macOS: `tools/Reactor.SignaturesGen` built for ARM64). It reproduces the
committed index exactly, apart from the three members the WinUI XAML compiler generates, which only exist on Windows:
`ReactorApplication.Connect/GetBindingConnector/InitializeComponent` and `XamlMetaDataProvider`. Those were restored.
Windows CI's index check is the authority.

## 6. Docs

- Templates: §2. `dotnet run --project tools/Reactor.DocPipeline -- compile --no-screenshots --no-build` ran on macOS
  (`EnableWindowsTargeting`). Every guide page compiled byte-identical to the committed one ("Documentation compiled
  successfully."; 0 phantom-API, 0 cross-link findings). The only changes were to the generated API reference.
- **The API reference needed a generator change** (`9735b4360`). Upstream's new metadata-based generator, run on the
  merged surface, dropped what the extraction moved:
  - WinUI's hooks are C# 14 extension members of the core's `RenderContext`. They rendered as static methods of
    `WinUIHooks` with no docs, and `RenderContext.md` lost `Pick*Async`.
  - Every hook page lost its "Use from a class component" section, because those overloads now live on `ReactorComponent`.
  - `ReactorComponent` and `ReactorElement` had no page (`REFGEN_004`).

  Fix:
  - `ApiModel` reads an extension-block member as its receiver's instance member, under the doc ID the XML reader files
    its docs at, whenever the receiver is in the model (read from one assembly or merged from several). Without the receiver it stays the static extension method the compiler emitted. The review of the merge found the first version moved members only in a multi-assembly `Merge`; fixed in a follow-up commit.
  - The planner treats `ReactorComponent` as a hook owner.
  - `reference-map.yaml` places the two types.

  Fixture tests pin the move in a single-assembly model and the static fallback without the receiver; both fail on the first version. The regenerated reference (75 files: 73 changed, 2 new pages) now
  differs from upstream's only by the extraction itself: a "Package: `Microsoft.UI.Reactor.Core`" line on core types,
  `Element : ReactorElement` with `Key` on `ReactorElement`'s page, and a few crefs the core can't make to WinUI types
  (now plain code spans). `ReactorApplication.md` keeps `IComponentConnector`, which the Mac build lacks.
- CHANGELOG: both [Unreleased] sets kept.

## 7. Build and tests

| Check | Before (fork head `ef3440377`) | After (this branch) |
| --- | --- | --- |
| `dotnet build Reactor.Maui.slnx --no-restore -c Release` | 0 warnings, 0 errors (4e journal, `4798844a0`) | 0 warnings, 0 errors (`c203ba874`) |
| WinUI type-check, `src/Reactor` Release (macOS, XAML pages stubbed) | 0 diagnostics | 0 diagnostics, `Microsoft.UI.Reactor.dll` built |
| WinUI type-check, `tests/Reactor.Tests` Release | 0 diagnostics | 0 diagnostics, built (includes Advanced, Cli, tools) |
| WinUI type-check, `tests/Reactor.DocPipeline.Tests`, `Reactor.SourceMap.Tests`, `Reactor.Advanced.Tests` Release | — | 0 code diagnostics (NU1801 only: nuget.org unreachable) |
| WinUI type-check, `tests/Reactor.AppTests.Host` (selftest fixtures) Release | — | only the 2 `.xaml.cs` errors the Mac always gives (no XAML compiler); 15 Toolkit packages fetched through www.nuget.org into a local feed to restore it |
| `NeutralCoreBoundaryTests` + `ApiIndexGeneratorTests` on macOS (scratch host over the ARM64 WinUI build) | — | 25/27. The 2 index-staleness tests fail only on the Mac-missing XAML members (first diff at `ReactorApplication.Connect`). Positive control: the core's IVT back to `Reactor` fails `NeutralCore_GrantsInternalsToEveryAssemblyReactorDoes`. |
| `tests/Reactor.Maui.Engine.Tests` | 80/80 | 80/80 |
| `tests/Reactor.Maui.Tests` (headless) | 2190/2190 | 2190/2190 |
| Neutral core tests (`NeutralChildReconciler/ComponentGate/RenderKernel/HandlerTable/RendererSeam`, on macOS) | 34 tests | 36/36 (2 new, each mutation-checked) |
| `tests/Reactor.DocPipeline.Tests` (macOS) | — | 497 pass, 98 fail, 2 skipped. The 98 are platform-bound (GDI+, NTFS junctions, `\` paths, `/private` tmp) and are the same set before and after the reference change. The new test passes. |
| `tools/Reactor.ModifierGen --check` | — | clean (positive control: stale file detected) |

### Device suites (full, `tests/Reactor.Maui.DeviceTests/run.sh`, `REACTOR_DEVICE_TEST_TIMEOUT=5000`)

The sync's MAUI code is identical across this branch's commits from `48cf26d60` on; later commits touch only tools,
docs and tests outside MAUI.

| Device | Before: the 4e-1 fork head (impl-4e's latest full run) | After: this branch |
| --- | --- | --- |
| Mac Catalyst | 319 passed / 42 skipped / 0 failed (`590d6781d`) | **319 / 42 / 0** |
| iPhone (iOS 27.0, `FBB64EA5`) | 329 / 31 / 1 (`34630caaa`, with the host gesture driver; the one failure, `Interaction_Recycle`, passed on impl-4e's rerun) | **313 / 48 / 0** (no host gesture driver: the 17 more skips are the fixtures that need it) |
| iPad (iOS 27.2, `222A93E8`) | 338 / 21 / 2 (`34630caaa`, host gestures; both failures passed on impl-4e's rerun) | **323 / 38 / 0** (no host gesture driver) |
| Android (`emulator-5560`) | 334 / 26 / 1 (`590d6781d`; `Interaction_Pinch_Dynamic`, which a fork fixture fix turned to 2/2) | **335 / 26 / 0** |

The machine is shared, and three runs were cut short by other agents' runs on the same device. Those were discarded and
run again:

- An iPad run was killed by `simctl launch --terminate-running-process` from a concurrent run on the same simulator.
- An Android run lost its app to a concurrent reinstall.
- An iPad run's Appium session died when the shared Appium server restarted, so every host-driven touch failed with
  "the host's touch never arrived".

As a result, the host-gesture fixtures (CarouselView swipes, `Interaction_*` on iOS) skip in this branch's iOS runs. They
are covered by the 4e-1 gates, which the sync doesn't touch: the sync's only MAUI change is the `childIndex` parameter on
`ReactorRoot`'s child host.

### Shipping gate (`tests/Reactor.Maui.ShippingGate/run.sh`, private `REACTOR_SHIP_WORK`)

| Leg | Before (4e journal, `04ab71a9c`/`f52af3049`) | After |
| --- | --- | --- |
| pack | ok | ok (`0.0.0-ship.20261205155201`) |
| headless | 7 checks, 0 failures | 7 / 0 |
| csharp maccatalyst | 18 / 0 | 18 / 0 |
| xaml maccatalyst | 12 / 0 | 12 / 0 |
| csharp ios (iPhone) | 18 / 0 | 18 / 0 |
| xaml ios (iPhone) | 12 / 0 | 12 / 0 |
| csharp android | 18 / 0 | 18 / 0 |
| `REACTOR_SHIP_PUBLISH=1` csharp maccatalyst (NativeAOT) | 16 / 0, 0 IL warnings | 16 / 0, 0 IL warnings |
| `REACTOR_SHIP_PUBLISH=1` csharp ios (NativeAOT) | 16 / 0, 0 IL warnings | 16 / 0, 0 IL warnings |
| `REACTOR_SHIP_PUBLISH=1` csharp android (trimmed) | 16 / 0, 0 IL warnings | 16 / 0, 0 IL warnings |


### 7.1 After the final 4e-1 merge (`2ed3fc46b`)

`d9f7ef0d3` (PR #25 approved; DragSessions, Interaction, InteractionPort, the Apple window drop observer, the core's
`DragOperations`/`GestureTypes`, `maui.yml`'s 2700 s device timeout and 75 min job) merged with two conflicts,
`docs/specs/906-maui-desktop-interaction.md` and `src/Reactor.Maui/Handlers/Interaction.cs`. This branch had changed
both only by renumbering, so the 4e side was taken and its incoming references renumbered by origin
("spec 068–072" → 902–906, "spec 065" → 900). No old fork number remains outside this report and 901's note, and no
upstream line was touched. `maui.yml` keeps 4e's timeouts.

| Check | impl-4e at `d9f7ef0d3` | This branch at `2ed3fc46b` |
| --- | --- | --- |
| `dotnet build Reactor.Maui.slnx --no-restore -c Release` | 0 / 0 | 0 warnings, 0 errors |
| Engine / headless / neutral core tests | 80 / 2222 / — | 80/80 / 2222/2222 / 36/36 |
| Shipping gate: pack, headless | ok, 8 checks | ok, 8 checks, 0 failures |
| Shipping gate: `REACTOR_SHIP_PUBLISH=1` csharp maccatalyst (NativeAOT) | — | 16 checks, 0 failures, 0 IL warnings |
| `Interaction_` Mac Catalyst | 5 / 12 / 0 | 5 passed / 12 skipped / 0 failed |
| `Interaction_` Android | 15 / 1 / 1 → Matrix 10/10 after its oracle fix | 16 / 1 / 0 |
| `Interaction_` iPad (host gesture driver) | 16 / 1 / 0 | 16 / 1 / 0 |
| `Interaction_` iPhone (host gesture driver) | 16 / 1 / 0 | 16 / 1 / 0 |
| Full Android suite | 336 / 27 / 0 | 336 / 27 / 0 |

The 4e-1 gate report (`docs/reports/2026-12-06-phase-4e1-interaction.md`, `32f4993b3`, docs only) was merged
afterwards. Its 7 references to the fork's specs were renumbered (072 → 906, 068 → 902); it quotes no historical text
that renumbering would falsify. No tests were rerun for that merge.

Each device run was started only after `pgrep -fl run.sh` showed the device free. The iOS host gesture driver ran
against an Appium server started for these runs and stopped after them.

### 7.2 PR #26's CI at `370a66f42`

**Docs drift** (job "Docs build"): `docs/guide/reference/input/drag-and-drop.md` and `gestures.md` were stale. 4e-1 made
the core's doc comments on `DragOperations`, `DragEndContext.WasCancelled`, `DragOperationNegotiation` and `PanAxis`
renderer-neutral, and the reference wasn't regenerated after the 4e-1 merge. Regenerated with
`Reactor.DocPipeline compile --reference-only --no-screenshots --no-build` over a fresh Release build of
`src/Reactor` and `src/Reactor.Advanced`: 5 lines in those two pages, each matching the comment in
`src/Reactor.Core/Input/{DragOperations,GestureTypes}.cs`. Only those two pages were committed; the Mac-only
`ReactorApplication.md` change was reverted, as before.

**`TransformsMatrixTests.Ledger_ChangesFromTheBase_AreAllDeclared`** (Unit Tests, 12,575 undeclared changes). This
failure is structural, not a change this PR makes. On a pull request, CI diffs the transforms ledger against the PR's
base branch, which is pre-sync (upstream `14172dce0`). The diff therefore shows every transforms change upstream made
since then (spec 066 layers 1–5, #1688, #1689, #1696), as if this PR had made it. Proof that the sync adds no
transforms change of its own:

- `git diff --quiet 7d7284f94 HEAD -- tests/Reactor.AppTests.Host/SelfTest/Baselines` exits 0, so the whole baseline
  directory is byte-identical to upstream `main`. Blob IDs (identical at `HEAD` and `7d7284f94`) and SHA-256 prefixes:

  | File | Blob | SHA-256 (first 16) |
  | --- | --- | --- |
  | `transforms-ledger.json` | `f2ce7c33e0e5` | `f2b98fded8571331` |
  | `transforms-ledger.expected.json` | `d16ff19c1d95` | `34a36b682ca45a9e` |
  | `transforms-ledger.known.json` | `05294af9a5fe` | `004f7e74a49948d3` |

- The test itself, run on macOS against both bases:
  - against upstream `main` (`REACTOR_TRANSFORMS_BASE_REF=7d7284f94`): passes;
  - against the pre-sync base (`14172dce0`): fails, as in CI.
- Positive controls. With one digit changed in one ledger line, the directory diff exits 1 (`1 insertion, 1 deletion`),
  and the test fails against `7d7284f94` too. The ledger was restored afterwards.
- The ledger is generated by the TransformsMatrix selftest. The selftests passed on Windows CI at `87024f45e`, which
  rules out drift between the committed ledger and what the merged code produces.

Recommendation: leave CI alone and accept this one failure on the sync PR, with the proof above.
- A CI-side fix would have to fetch upstream `main` in the fork's CI. Upstream's own CI has no such remote, so the
  fix would add a branch that upstream PRs never take: more than a few lines, and untestable on upstream.
- Later PRs stack on the synced base, so their diffs are correct again.

**iOS device flake.** `CollectionView_RefsInItemComponents` failed in PR #26's iOS device job. It is a known flake:
it failed at 4e-1 too (impl-4e's iPad full run at `34630caaa`). It is unrelated to the sync, since nothing it exercises
changed in the merge beyond renumbered comments, and it passed in this branch's own iPad and iPhone full runs (§7).

**`/perf` on #26.** Everything is within noise except Avg Memory, +0.9% (95% CI +0.5…+1.4). This is the stack-level
working-set item already tracked for phase 9: every PR in the stack shows +0.4–1.5%.

## 8. Deferred to Windows CI (fork CI on push)

- The full `Reactor.slnx` Release build. On the Mac, only type-checks ran (XAML pages stubbed), and these projects could not
  restore: `Reactor.AppTests.Host` needs Toolkit packages that aren't cached; `Reactor.SourceMap.Tests` and
  `Reactor.Advanced.Tests` hit NU1801 because api.nuget.org was unreachable during this session.
- Unit tests (`Reactor.Tests`, 13,000+), selftests, packaged selftests and E2E. These carry the behavioral oracle for the
  Reconciler hunk re-application and the `WinUIChildHost` ports: ambient enter/move, update stagger, `ReplaceUnmounted`
  under Win2D, and keyframe skip-refresh.
- AOT/trim proofs, `NeutralCoreBoundaryTests` and `AdvancedInternalSurfaceTests` (they read the built DLLs), the API index
  regeneration check, "Verify compiled docs are committed", the strict Blume site build, build metrics, and coverage.
- The two lines the Mac can't produce, which were hand-kept: `IComponentConnector` in `ReactorApplication.md`, and the XAML
  members in the API index.

## 9. Open risks and decisions

1. **The final 4e-1 head is merged** (`2ed3fc46b`, §7.1). The 4e-1 device and shipping results above are this branch's
   own runs at that head. Windows CI covers the rest on the next push.
2. **Spec 065** was renumbered to 900 on the orchestrator's decision (§4), so no fork spec number can collide with
   upstream's sequence.
3. **Reference generator change** (`9735b4360`). This is fork code in upstream's tool. It holds as long as upstream's
   `ApiModel` shape does. Future syncs that touch `AssemblyModel.cs` should rerun the reference compile.
4. **WinUI behavior after the Reconciler re-application.** All of it compiles, and the re-applied regions were
   byte-identical before. Runtime proof is Windows CI (selftests).
5. **`IChildReconcileHost.UpdateChildTracked` gained a parameter.** Internal; both renderers and the test host updated.

## 10. Notes for future syncs

- **Generator and model.** The reference generator carries fork code: `9735b4360` handles extension-block members in
  `ApiModel`, `ReactorComponent` in the planner, and two `reference-map.yaml` entries. A sync that touches
  `tools/Reactor.DocPipeline/ReferenceGen/*` should rerun the compile and diff `docs/guide/reference`. The same goes
  for upstream's modifier generator: run `dotnet run --project tools/Reactor.ModifierGen -- --check` after every sync.
  It stays authoritative for the WinUI files it writes under `src/Reactor/Core`.
- **Spec numbers.** The fork's specs are in the 900 range, so upstream's numbering can't collide. A new fork spec takes
  the next free 9xx number.
- **Renumbering a later merge of fork branches.** Fork branches cut before this sync still say "spec 065" and
  "spec 067–072". After merging one, rewrite the lines that came from the fork side, by origin, against upstream
  `main`, and keep the 901 note. The final 4e-1 merge (§7.1) used this procedure.
- **NuGet without api.nuget.org.** During this session api.nuget.org refused connections, while www.nuget.org worked.
  The workaround:
  - Fetch the missing `.nupkg` files from `https://www.nuget.org/api/v2/package/<id>/<version>` into a local folder
    (here `~/.cache/devruns/sync1/localfeed`: `Microsoft.Diagnostics.Tracing.TraceEvent` 4.0.2, which upstream bumped,
    and the 15 `CommunityToolkit.WinUI.Controls.*` 8.3.260402-preview2 packages `Reactor.AppTests.Host` needs, with
    their dependencies).
  - Build with `-p:RestoreAdditionalProjectSources=<folder> -p:RestoreIgnoreFailedSources=true`, plus
    `"-p:WarningsNotAsErrors=NU1801%3BNU1301"` in Release.

  Everything else restored from the global packages cache. The shipping gate's consumers did too, since the MAUI
  packages were cached.
- **Shared devices.** Check `pgrep -fl run.sh` for the same device before starting a suite.
  - `simctl launch --terminate-running-process` and `adb install` from another run silently end yours.
  - The iOS host gesture driver shares one Appium server (`127.0.0.1:4723`), and a restart drops every session on it.
