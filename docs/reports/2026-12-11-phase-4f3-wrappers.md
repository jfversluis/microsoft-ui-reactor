# Phase 4f-3: the MAUI wrapper generator (spec 907 §5)

PR #34 (`maui/phase-04f3-wrappers`), based on PR #31 (`maui/phase-04f2-interop2`, `777cea4e`). Spec: `docs/specs/907-maui-interop.md`
§5, as built §5.5.

## What was built

- **The generator's MAUI mode** (`src/Reactor.Wrappers.Generator/WrapperGenerator.Maui.cs`), chosen per target (§5.1 A):
  `[GenerateReactorWrapper(typeof(T))]` on a MAUI `View` emits a `ViewElement` with a `ControlDescriptor`; the new
  `[GenerateReactorObject(typeof(T))]` on a non-visual `BindableObject` emits an `ObjectElement` with an `ObjectDescriptor`.
  Each registers itself process-wide from its static constructor (WG4), with a factory named after the control. The WinUI
  emitter is untouched; a WinUI compilation never reaches the MAUI mode.
- **Attributes** (`Reactor.Wrappers.Abstractions`): `GenerateReactorObject`, `WrapCollection`, `WrapTemplate`,
  `WrapInitial`, `WrapAfterParent`; `WrapControlled.Event`/`Value`; `InheritanceCutoff`.
- **The engine contracts** (`src/Reactor.Maui`): `ObjectElement` and `ObjectDescriptor`; `Slots` (WG7a Controls-view,
  WG7b view and WG7c collection slots) with the engine's slot rules (a Controls-view slot mounts its whole subtree as
  Controls; a non-visual element outside a collection slot is an error naming it); `ElementHandlerRegistry.RegisterShared`
  (WG4); `ControlDescriptor.ControlledArmed` (WG6) and `AfterParent` (WG11); `HandlerContext.Report` (WG8);
  `ReactorTemplates` (WG7d). The descriptors share their entries (`DescriptorEntries.cs`).
- **Packaging:** `Microsoft.UI.Reactor.Maui` ships the generator in `analyzers/dotnet/cs` and the attributes in `lib/`.
- **Docs:** the README's "Third-party controls: generated wrappers"; spec 907 §5.5; spec 902 rows 66 and 137; the CHANGELOG.
- **After the device findings:** WG7a's subtree rule, WG7b's host-view bridge, `HeldHandlers` (WG8) and the
  host's collection clear after its release (spec 907 §5.5.2 items 16–20).

## Premises (spec 907 §5.5.1)

Re-run on #31's head before any code (X1, X2, X2b, X3, X4, N3): Android 10/10, iPhone 11/11, iPad 11/11, Mac Catalyst
11/11, Windows 11/11 (`maui-windows.yml` run `48719379559`). Every row held. New on Windows: `ItemsSource` before a
parent doesn't throw; `MoveToRegion` leaves no visible region on the runner. One citation corrected (§5.2: `SfCircularChart.Series`
is settable; `Map.Pins` is the getter-only collection); the rule is unaffected.

## Finding → fix → test

| # | Finding | Fix | Test (mutant) |
|---|---|---|---|
| 1 | A nullable-annotated `View?` property (`Border.Content`, AvatarView) was surfaced as a value, not a slot | slot types compared without their annotation (`NameOf`) | `MauiSnapshotTests` AvatarView (G3) |
| 2 | An empty slot was written `null` at mount, erasing AvatarView's initials | a slot is cleared only after Reactor filled it (§5.5.2 item 6) | `SlotOwnershipTests`, `Wrappers_Avatar` (M18, DM4) |
| 3 | The armed mount write ran before the events were wired: Android's in-write echo had no subscriber, and the arm swallowed the next real event | the mount's write moved to `Wired` (item 4) | `ArmedEchoTests.AWriteThatChangesNothing_ArmsNothing` (M11) |
| 4 | The `{P}Changed` fallback also emitted an `On{P}Changed` event callback | the fallback's event is consumed by the controlled value | `MauiGeneratorTests.ThePropertyChangedPair_IsControlled_ByTheFallback` |
| 5 | WG11's pending writes were dropped by a rebind (a recycled cell before its first parent) | `MountEpoch.OwnsNative`; the cancel is the mount's own; a reschedule unsubscribes the earlier handler (item 9) | `AfterParentTests` rebind case (M14, M16b) |
| 6 | Windows: `System.Runtime` resolved to `Microsoft.UI.System` in generated code; CsWinRT1032 on collection expressions | `global::` everywhere; explicit arrays | Windows build (`maui-windows.yml`) |
| 7 | `nameof(SfSegmentedControl.X)` in an attribute binds the generated factory, not the control | the README names the control through an alias (item 14) | `ReadmeWrapperSnippetTests` |
| 8 | Android: `SfShimmer` casts its `CustomView`'s children to `View` while drawing; a direct `Label` inside the Controls stack crashed the app | WG7a covers the slot's whole subtree (item 16, **pending approval**) | `WrapperSlotTests.ControlsViewSlot_MountsItsWholeSubtree_AsControls` (M19), `Wrappers_Shimmer [direct]` on Android (DM3) |
| 9 | CommunityToolkit `Expander` declares `IView` slots but displays only a `View`: a direct header was never shown (the fixture's oracle was vacuous) | WG7b sets a direct view through its Controls host view (item 17, **pending approval**); the oracle checks the header is laid out | `WrapperSlotTests` (M20), `Wrappers_Expander [direct]` (DM5) |
| 10 | `Expander.ExpandedChanged` is a weak event: the generated lambda was collected and the user's change was lost (Windows gate `48736575666`) | handlers held for the control's lifetime, `HeldHandlers.Hold` (item 18) | `HeldHandlerTests` with a positive control (M21, G7), `Wrappers_Expander [controls]` with a forced collection (DM6) |
| 11 | A host's unmount left its non-visual items in the control's collection (the shipping gate's headless check, Apple CI `48736585239`) | the host's unmount empties its collection slots in one sync (item 20) | `WrapperSlotTests.CollectionSlot_TheHostsUnmount_EmptiesTheCollection_Once_AfterTheRelease` (M23), shipping gate |
| 12 | Emptied at the unmount, before the release, the collection's removal crashed the Windows gate's `Wrappers_Map` (a connected Windows map, 0xC000027B; runs `48765310707`, `48765335076`, `48765361876`) | emptied at the pass end, after the release (item 20) | the same test (M24), the Windows gate |
| 13 | MAUI `Map`: a `Move` on connected `Pins` clears the moved pin's `Parent` (iPhone, Mac); removing a pin crashes a Windows app | not Reactor's: §9 pending approval; `Wrappers_Map` on Windows checks mount and insert, then skips (item 19, **pending approval**) | `Characterize_Iop_X4b_MapPinMove` (plain MAUI) |

## Review round (pr-review of `19b67a79`): finding → fix → test → mutant

Decisions (the orchestrator's, final): WG7a's subtree rule and WG7b's host-view bridge approved; the `Map.Pins` move
question resolved by a per-slot `Move = false` (M6); the Windows `Wrappers_Map` skip stands with a plain-MAUI repro (M20).

| # | Finding | Fix | Test | Mutant |
|---|---|---|---|---|
| H1 | One arm per native: two writes before their late echoes reported the first echo as the user's | a FIFO of arms per native within the epoch; an echo consumes up to its first match; no match is reported and drops the arms | `ArmedEchoTests.TwoWrites_BeforeTheirLateEchoes_…`, `ACoalescedEcho_…` | M25 killed |
| H2 | `[WrapTemplate]` items were standalone top roots: no contexts or services, errors escaped into the control's binding, never unmounted, no runtime test | `ControlDescriptor.Template`/`TemplateEntry`: child roots of the element (`CreateChildRoot`, the cell pattern), guarded render, rebind keeps state, null unmounts, all unmount with the element; `ReactorTemplates` removed | `TemplateSlotTests` (render, context above, rebind state, null, boundary, unmount, null arguments) | M26, M27, M28 killed |
| H3 | The collection clear ran after `Release` returned, before a loaded view's deferred disconnect | the clear runs when MAUI disconnects the native (`HandlerChanged` to null; at once without a handler), covering `AtNextUnloaded` and page pops | `CollectionReleaseTests.ADeferredRelease_…` (handler connected at no removal); device `Wrappers_Map` records `Handler == null` at each removal | M29 killed |
| H4 | The deferred clear didn't recheck ownership: a same-native remount lost its collection | `MountRecords.MayRelease(native, host)` at execution, and again at the disconnect; only collection slots, only Reactor's items | `CollectionReleaseTests.ASameNativeRemount_…` | M30 killed |
| M0 | The README chart used `nameof(SfCircularChart.Series)` (CS0119); the "README" test compiled another file | aliases (`ChartType`, `MapControl`: `Map` has a `MapType` property); the test compiles the README's fenced block through the generator | `TheReadmesBlock_CompilesAsWritten` (positive control: the old line gives CS0119) | built in |
| M1 | `[WrapOneWay]`/`[WrapInitial]` lost to the `{P}Changed` pairing | checked first | `WrapOneWayAndWrapInitial_WinOverThePropertyChangedPair` | G8 killed |
| M2 | `Event` duplicated `ChangedEvent`; silent cross-mode annotations | `Event` removed, `Value` → `Arg`; MAUI-only annotations on WinUI → REACTORGEN034 (output unchanged); `Events`/`Deferred` on MAUI → 032 | `MauiOnlyAnnotations_OnAWinUITarget_…`, `WinUIOnlyArguments_OnAMauiTarget_…` | G10 killed |
| M3 | Typos were warnings; an unresolvable `[WrapControlled]` dropped silently | REACTORGEN033 (error) naming the failing part; `[WrapOneWay]` unknowns left to REACTORGEN006 | `AnAnnotationNamingSomethingThatDoesntFit_…`, `AnUnknownWrapOneWay_…`, `AControlledValue_WhoseArg…` | G9 killed |
| M4 | WinUI-only named args silently ignored on MAUI | REACTORGEN032 when set; no MAUI fluent modifiers documented, phase-9 item | `WinUIOnlyArguments_OnAMauiTarget_…` | G14 killed |
| M5 | A controlled P with another event named `{P}Changed` gave a duplicate `OnPChanged` | that event isn't surfaced, REACTORGEN032 | `AnotherPropertyChangedEvent_…` | G11 killed |
| M6 | `Map.Pins`' `Move` clears the pin's `Parent` | `[WrapCollection(Move = false)]`, used by the `Map` declarations | `CollectionSlot_WithoutMove_…`, `ACollectionWithoutMove_…`, random syncs both ways; device: every pin's `Parent` is the map after a reorder | M31, G13 killed |
| M7 | The sync removed items Reactor never inserted | per-control set of Reactor's items; others untouched | `CollectionSlot_LeavesTheItemsReactorDidntInsert`, random syncs with foreign items | M32 killed |
| M8 | The WinUI package's Abstractions gained MAUI-only API silently | CHANGELOG entry (and REACTORGEN034) | — | — |
| M9 | Re-parsed vocabulary; the spec overstated sharing | `CommonOptions`, `ParseControlled`, `DerivesFrom` shared; spec §5.5.2 item 27 says what's shared | the WinUI corpus (byte-identical) | G1 killed |
| M10 | `ObjectDescriptor` a near-copy of `ControlDescriptor` | `DescriptorCore` | the descriptor suites | M12, M13 killed |
| M11 | Hand-written LIS | `ChildReconcilerShared.ComputeLISInto` | random syncs (op count ≤ an O(n²) LIS bound) | M1, M2 killed |
| M12 | The slot walk on every update once a wrapper mounted | kept (a keyed child can move between slots, so a link fixed at creation can't hold); measured by `REACTOR_BENCH_MODE=wrappers` | — | — |
| M13 | `MountEpoch` duplicated `XamlHostOwner`; `Report` duplicated `PostReport` | one epoch type; `Report` posts through `PostReport` | `ReportTests.APostedReport_AcrossARebind_RunsNothing` (with a positive control) | M17, M17b killed |
| M14 | `Report`'s doc inside `RestoreAfterEvent`'s | moved | — | — |
| M15–M16 | Maps limitations; decisions still "pending" | README, CHANGELOG, spec 902 row 137, spec 907 items 16, 17, 19 "decided" | — | — |
| M17 | No analyzer-driven test of Include/Exclude on MAUI | `IncludeExclude_OnAMauiTarget_…` | — | — |
| M18 | No analyzer-driven test of the WinUI-only analyzers on MAUI | a theory over seven analyzers: silent on MAUI, the generator reports; each fires on a WinUI stub (positive control) | `AWinUIOnlyAnalyzer_IsSilentOnAMauiTarget_…` | built in |
| M19 | The snapshot compile oracle's positive control didn't exercise its filter | a broken `.g.cs` tree is reported; the same error in an input tree is filtered | `TheValidationSet_…` | built in |
| M20 | X4b ran inside a Reactor root | `Characterize_Iop_X4c_PlainMapPins` (a plain page, no Reactor root) | Windows run ⟨x4c⟩ | — |
| L1 | `After` emitted unescaped | must name a surfaced member (else 033); literals via `SymbolDisplay.FormatLiteral` | `AfterNamingNoMember_…` (an injection attempt) | G12 killed |
| L2 | Packaging silently skipped missing files | MSBuild errors; nupkg content checks in `maui.yml` and `maui-windows.yml` | CI pack steps | — |
| L3 | Stale comments | `Directory.Packages.props`, `maui.yml` | — | — |
| L4 | No `typeof(string)` wrapper case | added to the REACTORGEN001 theory | — | — |
| L5 | No randomized sync test | 400 seeded rounds, both move modes | `CollectionSync_RandomSyncs_…` | M1, M31, M32 killed |
| L6 | `ObjectElement` took no ref | a ref target; `.Ref(ElementRef<TObject>)`; `ElementRef<T>` takes any class | `ObjectRefTests` | M33 killed |
| L7 | The registry section didn't mention the shared layer | README | — | — |

M16 (no ownership check when the parent arrives) still survives: equivalent, as before.

## Tests and mutants

Headless at `4254935f`: `Reactor.Maui.Tests` 2533/0, `Reactor.Maui.Engine.Tests` 92/0, `Reactor.Maui.Wrappers.Tests`
130/0 (the 96-input WinUI corpus byte-identical, 10 snapshots, generator rules, the README's declarations); the WinUI
generator and analyzer tests in `ci.yml`'s Unit Tests (run `48773871539`, green). A differential run of the 209 WinUI
generator and analyzer tests on #31's generator and this one: identical results, 129 files and 8 diagnostics
byte-identical (positive control: a one-character emitter mutant changes 206 lines).

| Mutant | Oracle | Result |
|---|---|---|
| M1 collection contents replaced (Clear + re-add) | `WrapperSlotTests` | killed |
| M2 no `Move` on an `ObservableCollection` | `WrapperSlotTests` | killed |
| M3 the `ObjectElement` placement check dropped | `WrapperSlotTests` | killed |
| M4 WG7a: the child chooses its backend | `WrapperSlotTests` | killed |
| M5 WG4: a lookup cached forever | `SharedRegistrationTests` | killed |
| M6 WG4: the shared table before the root's own | `SharedRegistrationTests` | killed |
| M7 WG6: a blacklist of the last written value | `ArmedEchoTests` | killed |
| M8 WG6: a write-scope-only rule | `ArmedEchoTests` | killed |
| M9 WG6: a match that isn't consumed | `ArmedEchoTests` | killed |
| M10 WG6: an arm that survives a rebind | `ArmedEchoTests` | killed |
| M11 WG6: a write that changes nothing arms | `ArmedEchoTests` | killed |
| M12 WG11: written at mount | `AfterParentTests` | killed |
| M13 WG11: every value replayed | `AfterParentTests` | killed |
| M14 WG11: the handler kept | `AfterParentTests` | killed |
| M15 WG11: a throw into the `ParentChanged` callback | `AfterParentTests` | killed |
| M16 WG11: no ownership check at the parent | `AfterParentTests` | **survives: equivalent** (the unmount's cancel already removes a retired native's writes; the check is defense in depth) |
| M16b WG11: an epoch a rebind ends | `AfterParentTests` | killed |
| M17 WG8: an off-thread report run at once | `ReportTests` | killed |
| M18 an empty slot written every sync | `SlotOwnershipTests` | killed |
| M19 WG7a: only the slot's child is Controls | `WrapperSlotTests` | killed |
| M20 WG7b: a direct view set as itself | `WrapperSlotTests` | killed |
| M21 WG8: handlers not held | `HeldHandlerTests` | killed |
| M22 the slotted-host count never raised | `WrapperSlotTests` | killed |
| M23 the host's unmount leaves its items | `WrapperSlotTests` | killed |
| M24 the collection emptied before the release | `WrapperSlotTests` | killed |
| G1 the WinUI emitter changed by one character | `WinUICorpusTests` | killed (80 of 97) |
| G2 a `View` property surfaced as a value | `MauiSnapshotTests` | killed |
| G3 slot types read with their nullable annotation | `MauiGeneratorTests` | killed |
| G4 WG5's two-way default not reported | `MauiGeneratorTests` | killed |
| G5 WG10: a non-deferred `After` kept | `MauiGeneratorTests` | killed |
| G6 `[WrapCollection]` ignored | `MauiSnapshotTests` | killed (compile) |
| G7 the generator subscribes without `Hold` | `MauiSnapshotTests` | killed (compile) |
| DM1–DM6 (devices) | the `Wrappers_` fixtures | all killed (spec 907 §5.5.4) |

## Gate evidence

Code head `4254935f` (later commits docs only).

| Gate | Result |
|---|---|
| Release `Reactor.Maui.slnx` (`restore -p:Configuration=Release`, `build --no-restore -c Release`; restored through nuget.org's v2 feed while `api.nuget.org` was unreachable from this Mac) | 0 warnings, 0 errors (at `e05cbba2`; Apple CI's macOS build at `4254935f`) |
| `Reactor.slnx` Release, Unit Tests (WinUI generator tests), Selftests, Packaged, AOT, E2E (`ci.yml`) | green: `48773871539` |
| Headless | Maui 2533/0, Engine 92/0, Wrappers 130/0 |
| Android | 378/44/0; interop 21/2/0 |
| iPhone | 374/48/0; interop 23/0/0 |
| iPad | 386/36/0; interop 23/0/0 |
| Mac Catalyst | 362/60/0; interop 23/1/0 |
| Windows gate ×3 (`48773933717`, `48773959453`, `48773984186`) | 343/79/0 and interop 14/5/0 each, no crash or hang |
| MAUI (Windows) PR run | green: `48773871744` |
| Shipping gate, 14 legs incl. `REACTOR_SHIP_PUBLISH=1` | 0 failures, 0 IL warnings |
| Apple CI (`48818759542`, docs head `3c29483d`, attempt 2) | green: build and test (macOS); iOS 352/70/0; Mac 362/60/0 + interop 23/1/0 |

Flakes seen on the way, none in the wrapper code: iPhone `Interaction_DragDrop_Reactor [controls]` and iPad
`Desktop_ToolTip_Readback [controls]` once each at `e05cbba2` under parallel load (clean at `4254935f`; isolated reruns: drag 3/3; tooltip 2/3, then
interleaved fresh launches 5/5 at the head and 5/5 at #31's head; the fixtures mount no slotted host, so 4f-3's engine
paths are inert in them); Apple CI at `4254935f`/`3c29483d`: iOS `Dialogs_Prompt_ReportsTheTextTyped`,
`CollectionView_RefsInItemComponents_FollowTheirCells [controls]` (its "a cell was recycled" premise, ×2),
`Characterize_StreamImage_LoadCount` and Mac `Gate_CarouselView_RestDetection`, all default-suite fixtures with no
slotted host, each passing on re-run (`48773871460` attempts 1–4, `48818759542` attempt 1); a local Mac run at
`e05cbba2` hung on MAUI's `TemplatedCell2` (PR #33's mitigation); the run at `4254935f` completed.

## Performance

Paired Android renderers gate against #31's head (`777cea4e`), `tests/Reactor.Maui.Benchmark/paired.py` (11 rotated
quadruplets B, C, B2, X), under rule 1. The spec sets no generated-wrapper bound; the benchmark's trees use no wrapper,
so it measures that 4f-3's engine paths cost nothing when no slotted host is mounted (they are gated by a static count).

| Run | Head | Candidate (C vs B) | Injection (X) | B vs B control |
|---|---|---|---|---|
| 1 | `4b6389f9` | passes 24/24 | fails adequately on every reachable metric | one miss: Reverse/controls/layout |
| 2 (the one rerun) | `4254935f` | passes 24/24 | fails adequately on every reachable metric | one miss: Mount/controls/render |

No metric missed twice, the control repeated no miss, and the injection was detected: **pass**. Between the two heads
only the deferred collection clear changed (a null check per pass end). The injection can't reach the layout metrics
and `UpdateOne` (listed by `paired.py` as unproven power), as in earlier phases. WinUI and `Reactor.Core` are untouched
(no file changed under `src/Reactor` or `src/Reactor.Core`); the shared generator's WinUI output is byte-identical.

## Pending approval

Decisions for the orchestrator (implemented as proposed; alternatives in spec 907 §5.5.2):

- **WG7a's subtree rule** (item 16). Alternatives: a per-slot opt-in, or the child-only rule plus a documented workaround.
- **WG7b's host-view bridge** (item 17). Alternative: mount an `IView` slot's child as Controls.
- **`Wrappers_Map` skipped on Windows after mount and insert** (item 19), and **`Move` kept on `Map.Pins`** despite MAUI's
  parent bug. Alternative: a per-slot `Move = false`.

Upstream (spec 907 §9, never filed): MAUI `Map.PinsOnCollectionChanged` on a `Move`; MAUI Windows pin removal crash
(and `MoveToRegion` on the runner); Syncfusion `SfShimmer`'s `View` cast; CommunityToolkit `Expander`'s `IView` slots and
weak `ExpandedChanged`.

## PENDING-MANUAL

- Maps on Android (decision Q5): `Wrappers_Map` skips there; the app crashes in the Maps SDK without a Google Maps key (X4).
