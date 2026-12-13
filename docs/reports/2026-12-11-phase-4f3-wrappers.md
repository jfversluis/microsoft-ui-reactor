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
| M20 | X4b ran inside a Reactor root | `Characterize_Iop_X4c_PlainMapPins` (a plain page, no Reactor root): on Windows a `RemoveAt` after a middle `Insert` crashes (`48883300136`), a `Move` alone crashes (`48879722682`); on iPhone and Mac a `Move` clears the pin's `Parent` | the X4c runs | — |
| L1 | `After` emitted unescaped | must name a surfaced member (else 033); literals via `SymbolDisplay.FormatLiteral` | `AfterNamingNoMember_…` (an injection attempt) | G12 killed |
| L2 | Packaging silently skipped missing files | MSBuild errors; nupkg content checks in `maui.yml` and `maui-windows.yml` | CI pack steps | — |
| L3 | Stale comments | `Directory.Packages.props`, `maui.yml` | — | — |
| L4 | No `typeof(string)` wrapper case | added to the REACTORGEN001 theory | — | — |
| L5 | No randomized sync test | 400 seeded rounds, both move modes | `CollectionSync_RandomSyncs_…` | M1, M31, M32 killed |
| L6 | `ObjectElement` took no ref | a ref target; `.Ref(ElementRef<TObject>)`; `ElementRef<T>` takes any class | `ObjectRefTests` | M33 killed |
| L7 | The registry section didn't mention the shared layer | README | — | — |

M16 (no ownership check when the parent arrives) still survives: equivalent, as before.

## Verification round 1 (`f0d3b007`): finding → fix → test → mutant

| # | Finding | Fix | Test | Mutant |
|---|---|---|---|---|
| V1 | H1's queue swallowed the user's choice of an earlier written value on a control that never echoes its writes (write 1, write 2, the user picks 1); the queue was unbounded | the latest arm matches its value; an older arm only while the control's read-back shows another value; at most 8 arms (oldest dropped) | `ArmedEchoTests.OnAControlThatNeverEchoes_…` (positive control: the writes unreported), `ACoalescedEcho_OfAWriteBackToAnEarlierValue_…` (1 → 2 → 1, one echo: no report, no arm left), `TheOutstandingArms_AreBounded` (positive control: 4 kept below the bound) | V1a (no read-back rule), V1b (unbounded) killed |
| V2 | Template views were owned from creation (latest only): a view created before another and bound after outlived the element; a replaced template (a render function made anew) left its views' trees mounted | a view is tracked from its first bind until it unmounts; a replaced template retires its views (trees end; rebound, they render nothing) | `TemplateSlotTests.AViewCreatedBeforeAnother_AndBoundAfter_…`, `AReplacedTemplate_EndsItsViewsTrees` (positive control: each renders while current) | V2a (no tracking at bind), V2b (the reviewed ownership), V2c (no retirement) killed |
| V3 | A cached keyed element moved between a Controls-view slot and another kept its backend (the identity skip ran before `ChooseDirect`) and the sync threw | a slotted host's child that crosses a Controls-view slot's edge is replaced: the child diff's skip (`ChildHost.CanSkipUpdate`) and `Update` both ask `CrossesControlsSlotEdge` | `WrapperSlotTests.ControlsViewSlot_ACachedKeyedElement_MovedAcrossTheSlotsEdge_…` (both directions, a cached keyed component too; positive control: kept in its slot, the same view) | V3a (no check), V3b (skip site only), V3c (`Update` site only) killed |
| V4 | An unknown `[WrapOneWay]` on a `[GenerateReactorObject]` wrapper had no diagnostic | `WrapOneWayAnalyzer` reads `[GenerateReactorObject]` too | `MauiAnalyzerTests.WrapOneWay_OnAnObjectWrapper_…` (exactly one error across analyzer and generator; a real name: none) | V4 killed |
| V5 | Which `MayRelease` check the H4 test kills | each mutated separately: the check when the clear is queued (M30) is killed by `ASameNativeRemount_…`; the one at the disconnect was thought equivalent once a claim cancels the wait (corrected in round 2, X2) | `CollectionReleaseTests.ARemountBeforeADeferredReleasesDisconnect_…` | M30 killed; V5b + V6c killed; V5b killed in round 2 |
| V6 | The deferred clear's `HandlerChanged` closure kept the old host node (and root) alive after a remount | `PendingCollectionClears`: the wait is registered by native; `MountRecords.Claim` cancels it and unsubscribes | the same test: waiting and the old node held before the remount (positive controls), neither after (a weak reference collected) | V6 (no cancel), V6c (cancel without unsubscribing) killed |

## Verification round 2 (`bc7b0949`): finding → fix → test → mutant

| # | Finding | Fix | Test | Mutant |
|---|---|---|---|---|
| X1 | V1's rule skipped an older arm equal to the read-back, so per-write late echoes of 1 → 2 → 1 (the control showing 1) let the first echo take the latest arm and the next two were reported (H1's symptom) | an older arm matches while the control shows another value **or the latest write's value**; consumed up to the match | `ArmedEchoTests.PerWriteLateEchoes_OfAWriteBackToAnEarlierValue_AreEachConsumed` (fails at `bc7b0949`; positive control: the user's 2 after them reported); the coalesced test now expects two arms left and the user's 2 reported; the never-echoing test kept | X1a (the disjunct dropped: `bc7b0949`'s rule) killed; V1a, V1b, M7–M11, M25 still killed |
| X2 | V5b isn't equivalent: a `HandlerChanged` subscriber ahead of the clear can remount the native inside the same dispatch, and the claim's unsubscribe doesn't reach the in-flight multicast | the check stays; the report's and spec's equivalence claim corrected, the code comment too | `CollectionReleaseTests.ARemountInsideTheDisconnectDispatch_KeepsTheReplacementsItems` (positive controls: the remount ran in the dispatch, the clear was waiting) | V5b killed (by the new test's items oracle) |

The bound's limit (spec 907 §5.5.2 item 32, verification round 3): with more than eight writes before their per-write
late echoes, the first echo whose arm was dropped matches no arm when the values are distinct, is reported and clears
every arm, so the rest of that burst is reported too; with alternating values it consumes the arms up to a later write's
match, and the burst's last echoes are reported.

L1: the escaping-only mutant is accepted as equivalent (an `After` must name a member, and member names can't hold
quotes).

## Tests and mutants

Headless at the final head: `Reactor.Maui.Tests` 2546/0, `Reactor.Maui.Engine.Tests` 92/0, `Reactor.Maui.Wrappers.Tests`
147/0 (the 96-input WinUI corpus byte-identical at the final head, 10 snapshots, generator and analyzer rules, the
README's block compiled); the WinUI generator and analyzer tests in `ci.yml`'s Unit Tests (run `48894663592`, green). A
first-round differential run of the 209 WinUI generator and analyzer tests on #31's generator and this one: identical
results, 129 files and 8 diagnostics byte-identical (positive control: a one-character emitter mutant changes 206 lines).

Mutants, all re-run against the review round's code (`~/.cache/devruns/4f3/mut/results.md`); the review's are in the
table above:

| Mutant | Oracle | Result |
|---|---|---|
| M1 collection contents replaced (Clear + re-add) | `WrapperSlotTests` | killed |
| M2 no `Move` on an `ObservableCollection` | `WrapperSlotTests` | killed |
| M3 the `ObjectElement` placement check dropped | `WrapperSlotTests` | killed |
| M4 WG7a: the child chooses its backend | `WrapperSlotTests` | killed |
| M5 WG4: a lookup cached forever | `SharedRegistrationTests` | killed |
| M6 WG4: the shared table before the root's own | `SharedRegistrationTests` | killed |
| M7 WG6: arms never consumed (a blacklist) | `ArmedEchoTests` | killed |
| M8 WG6: a write-scope-only rule | `ArmedEchoTests` | killed |
| M9 WG6: a mismatch keeps the arms | `ArmedEchoTests` | killed |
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
| G1 the WinUI emitter changed by one character | `WinUICorpusTests` | killed (80 of 97) |
| G2 a `View` property surfaced as a value | `MauiSnapshotTests` | killed |
| G3 slot types read with their nullable annotation | `MauiGeneratorTests` | killed |
| G4 WG5's two-way default not reported | `MauiGeneratorTests` | killed |
| G5 WG10: a non-deferred `After` kept | `MauiGeneratorTests` | killed |
| G6 `[WrapCollection]` ignored | `MauiSnapshotTests` | killed (compile: REACTORGEN033) |
| G7 the generator subscribes without `Hold` | `MauiSnapshotTests` | killed (compile) |
| DM1–DM6 (devices, first round) | the `Wrappers_` fixtures | all killed (spec 907 §5.5.4) |

## Gate evidence

Verification round 2. Head `b6bd9d7e` (the change: the echo entry's older-arm rule, a comment, and two tests).

| Gate | Result |
|---|---|
| Headless | Maui 2555/0, Engine 92/0, Wrappers 149/0 (corpus byte-identical) |
| `ci.yml` `49051612721` | green |
| Windows gate `49051655861`; PR run `49051612682` | 343/79/0 + interop 14/5/0 each |
| Apple CI `49051612673` | green on attempt 1 (iOS 352/70/0; Mac 362/60/0 + 23/1/0) |
| Android (emulator-5560) | 378/44/0; interop 21/2/0 |
| iPhone (the fresh simulator) | interop 23/0/0. Default suite: run 1 371/48/3 (`Echo_ProgrammaticWrites_ReportNothing_NowOrLater [controls]`, `Gate_CollectionView_SelectionChanged_InsideTheWrite`, `Interaction_DragDrop_WindowObserver`; isolated 3/3 clean); run 2 366/48/8, all host-gesture fixtures (`Interaction_Pan_Values`, `_DragDrop_*`, `_Recycle`, `_Matrix`). `Interaction_` isolated: one run lost its WebDriverAgent session (`NoSuchElementError` on every gesture, 9 failed), the next 16/16. None of these mounts a wrapper or uses an armed entry; since `57db475c` (two clean full runs on this simulator) only the armed entry changed, and #31's head failed the same gesture family there (13) |

**The clean iPhone run, and the earlier iPhone failures explained** (verification round 3, `b6bd9d7e`, FBB64EA5 shut
down and booted again, WebDriverAgent on 8113 restarted, under the device lock):

| Run | The tree's previous `ios.log` | Result | Pinch "no such element" |
|---|---|---|---|
| A | left in place, as in every earlier local run | the app died after fixture 18; `Echo_ProgrammaticWrites_ReportNothing_NowOrLater` failed on both registries | 8 |
| B | removed before the gesture follower started | **374/48/0** | 0 |

- **Cause (the test harness, not the build).** The host-gesture follower (`tests/Reactor.Maui.DeviceTests/host-gestures.py`)
  reads `artifacts/device-tests/ios.log` from its start, and `run.sh` deletes that file only after its build and install,
  so the tree's previous run's requests are replayed as real taps, holds, drags and pinches while the new app builds,
  launches and runs its first fixtures. In run A the follower started at 13:35:59 on a 347,443-byte log; the new log
  appeared at 13:36:39; the first "no such element" came at 13:36:43, a replayed pinch asking for `reactor-pinch-target`
  while WebDriverAgent's tree was the benchmark app (2 elements) and the screen the device-test app's launch screen (page
  source and screenshot captured). Replayed taps then reached fixtures 1–18 (the Echo fixtures saw "check False" and
  "stepper 31", taps no fixture made), and the app died of a stack overflow in the iOS runtime's class lookup, as #31's
  head's first launch on that boot had during a replay. If the new log outgrows the old one while the follower is still
  replaying, the follower misses the new run altogether and never serves its requests whose ids it already handled (the
  first head run on that boot: 7001, 7002, 7004, 7005, 7007, 7008), which is what failed the gesture fixtures later in
  a run. The head's tree always held a previous full-suite log; #31's held a crashed 32-fixture log with no gesture
  requests, hence "head only". CI starts without a log; the harness fix lands separately (`maui/flake-fixes-2`).
- **The two builds compared** (clean bin/obj, source paths mapped, both commits; every assembly read through
  `System.Reflection.Metadata`: the assembly attributes, a hash of every method's IL, every user string). The device-test
  app, `Reactor.Core`, `Reactor.Wrappers.Abstractions`, the shadow assembly, the generator and the analyzers differ only
  in `AssemblyInformationalVersion` (the commit SHA); `Microsoft.UI.Reactor.Maui.dll` in that and the body of
  `ArmedControlledEntry.IsEcho` (the comparison's positive control: it sees a one-line change). Every user string is
  identical, `reactor-pinch-target` included; the generated sources (3 files), the package and project references and the
  output file lists are identical. `git diff 57db475c b6bd9d7e` changes no device test, generator or project file, and
  the default device build creates no armed entry (its only callers are the interop build's generated wrappers).

Verification round 1. Head `57db475c` (`d5416695` plus one `global::` qualifier the Windows build needed; the Apple IL is
the same, and the Android legs and the iPhone default leg ran at `d5416695`).

| Gate | Result |
|---|---|
| Release `Reactor.Maui.slnx` (split restore and build) | 0 warnings, 0 errors (local); Windows Release build green |
| `ci.yml` (`Reactor.slnx` Release, Unit Tests incl. the WinUI generator and analyzer tests, Selftests, Packaged, AOT, E2E) | green: `48932938012` |
| Headless | Maui 2553/0, Engine 92/0, Wrappers 149/0 (corpus byte-identical) |
| Android (emulator-5560) | 378/44/0; interop 21/2/0 |
| iPhone (a fresh simulator, same device type and runtime as `FBB64EA5`) | 374/48/0 twice (`d5416695`, `57db475c`); interop 23/0/0. #31's head on the same simulator, between them: 361/48/13 (`Interaction_*` drag, pan and pointer fixtures, `Interaction_Matrix`, `Interaction_Recycle`, `Desktop_DragLift_Apple`, `Retained_DragClaims`); the host-gesture driver, `run.sh` and the interaction code are identical at both heads, so the drag failures are the simulator's gesture timing, not 4f-3 |
| iPad | 386/36/0; interop 23/0/0 |
| Mac Catalyst | 361/61/0 (no hang); interop 23/1/0 |
| Windows gate ×4 (`48932982029`, `48933003984`, `48933025743`, `48940636417`) | 343/79/0 + interop 14/5/0 three times; once 342/79/1 (`Entry_InputBeforeRender [controls]`, which also failed on 4g-3's branch, `48885789587`) |
| MAUI (Windows) PR run `48932937974` | build and headless green; the default suite 342/79/1 twice, a different fixture each time (`CarouselView_Fallback_NoPort [controls]`, then `Transition_EnterExit [controls]`, which failed on 4g-3's branch too, `48926157534`); `CarouselView_Fallback` filtered runs 2/2 green (`48936761844`, `48936781983`). The default suite mounts no slotted host, so V3's and V6's checks take their first exit there |
| Apple CI `48932938019` | green on attempt 2 (Mac 362/60/0 + 23/1/0, iOS green); attempt 1: Mac `Animation_CellsReuse [direct]` (the known CI Mac row) |
| Shipping gate at `57db475c`, 14 legs incl. `REACTOR_SHIP_PUBLISH=1` | 0 failures, 0 IL warnings |

Review round. Product code head `ab186631`; the later commits change an on-demand fixture's steps (X4c) and the README
test's file access (a CI build maps source paths to `/_/`, and a Windows checkout has CRLF), found by the Windows gate.

| Gate | Result |
|---|---|
| Release `Reactor.Maui.slnx` (`restore -p:Configuration=Release`, `build --no-restore -c Release`; restored through nuget.org's v2 feed while `api.nuget.org` was unreachable from this Mac) | 0 warnings, 0 errors at `192436c6` (local); Apple CI's macOS build and the Windows Release build green |
| `Reactor.slnx` Release, Unit Tests (WinUI generator tests), Selftests, Packaged, AOT, E2E (`ci.yml`) | green: `48894663592` (at `192436c6`) |
| Headless | Maui 2546/0, Engine 92/0, Wrappers 147/0 |
| Wrappers_ iteration (with X4c) | 14/14 on Android, iPhone, Mac, iPad |
| Android | 377/44/1 (`CarouselView_Fling [direct]`; isolated reruns 3/3 on both registries); interop 21/2/0 |
| iPhone | 369/48/5 (`Interaction_DragDrop_*`, `Interaction_Matrix`, host gestures; isolated reruns 1/3, and interleaved runs at #31's head fail the same way: 1 of 3 clean there, 1 of 4 at the head); interop 23/0/0 |
| iPad | 386/36/0; interop 23/0/0 |
| Mac Catalyst | 361/61/0 (one more skip: `Desktop_MenuBar_Lifecycles`, the shared Mac's app couldn't become active); interop 23/1/0 |
| Windows gate ×3 at `192436c6` (`48894710349`, `48894734365`, `48894757199`) | 343/79/0 and interop 14/5/0 each, no crash or hang; Release build and headless green |
| MAUI (Windows) PR run | green: `48894662801` |
| Shipping gate at `ab186631`, 14 legs incl. `REACTOR_SHIP_PUBLISH=1` | 0 failures, 0 IL warnings; the package carries the generator and the attributes |
| Apple CI `48894662899` (at `192436c6`) | green on attempt 3: build and test (macOS); Mac 362/60/0 + interop 23/1/0; iOS 352/70/0. Attempts 1–2: Mac `Animation_CellsReuse [controls]` (the known CI Mac row from 4g-2) and `Inclusion_Readback_Interaction [controls]` (a 600 s timeout), iOS `CollectionView_RefsInItemComponents_FollowTheirCells [controls]` (its recycled-cell premise), default-suite fixtures with no slotted host |

First round (at `4254935f`): Android 378/44/0, iPhone 374/48/0, iPad 386/36/0, Mac 362/60/0, interop legs clean,
Windows gate ×3 green, shipping gate 0/0, Apple CI green (`48818759542`). Flakes then, none in wrapper code: iPhone
`Interaction_DragDrop_Reactor [controls]` and iPad `Desktop_ToolTip_Readback [controls]` under parallel load (isolated
reruns 3/3 and, for the tooltip, interleaved fresh launches 5/5 at the head and 5/5 at #31's head); Apple CI's
`Dialogs_Prompt_ReportsTheTextTyped`, `CollectionView_RefsInItemComponents_FollowTheirCells [controls]`,
`Characterize_StreamImage_LoadCount`, `Gate_CarouselView_RestDetection`, each passing on re-run; a local Mac run at
`e05cbba2` hung on MAUI's `TemplatedCell2` (PR #33).

## Performance

**Verification round 1** (the engine's skip, `Update` and `MountRecords.Claim` paths changed): the paired renderers gate
at `57db475c` against #31's head (`777cea4e`), rule 1.

| Run | Platform | Candidate (C vs B) | Injection (X) | B vs B control |
|---|---|---|---|---|
| 1 | Android | 23/24: `UpdateOne/direct/layout` +26.4% (T 18.2%; a layout metric the injection can't reach) | fails adequately on every reachable metric | one miss: `Reverse/direct/render` |
| 2 (the one rerun, clean) | Android | passes 24/24 (`UpdateOne/direct/layout` +9.7%, T 18.0%) | fails adequately on every reachable metric | `UpdateOne/controls/layout`, `UpdateOne/controls/render` (neither repeats run 1's) |
| 1 | Mac Catalyst | 23/24: `Reverse/direct/render` +4.0% (T 3.9%) | fails adequately on every reachable metric | one miss: `UpdateOne/controls/layout` |
| 2 (the one rerun) | Mac Catalyst | passes 24/24 (`Reverse/direct/render` +0.6%) | fails adequately on every reachable metric | passes 24/24 |

No metric missed twice, the control repeated no miss, and the injection was detected: **pass**. Discarded as
contaminated (another agent's device session ran 11:17–13:25 after its queue removed this run's lock as stale): a first
Android rerun (10:59–12:42; candidate 24/24, its noise several times run 1's) and a first Mac run (12:42–16:07; gate
passes, its first quadruplets overlapped). Both were run again alone, above.

**WG7a's walk** (review M12, `REACTOR_BENCH_MODE=wrappers`, 1000 direct labels updated, 9 measured samples per rotated
arm, every sample read back): Android 6.15 ms with no slotted host, 6.01 ms with a wrapper mounted elsewhere (0.98×),
6.32 ms inside a wrapper's slot (1.03×); Mac Catalyst 104.6, 104.0 (0.99×) and 102.7 ms (0.98×). The walk costs nothing
measurable; it stays.

First round. Paired Android renderers gate against #31's head (`777cea4e`), `tests/Reactor.Maui.Benchmark/paired.py` (11 rotated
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

## Decisions and upstream items

Decided in the PR #34 review: WG7a's subtree rule and WG7b's host-view bridge approved; `Map.Pins`' move resolved by
`[WrapCollection(Move = false)]`; the Windows `Wrappers_Map` skip stands, the crash reproduced without a Reactor root
(X4c: a plain page; after a middle `Insert`, a `RemoveAt` crashes, run `48883300136`).

Upstream (spec 907 §9, pending approval, never filed): MAUI `Map.PinsOnCollectionChanged` on a `Move` (reproduced
without Reactor on iPhone and Mac, X4c); MAUI's Windows map crashing when its pins change while connected (reproduced
without Reactor, X4c; and `MoveToRegion` on the runner); Syncfusion `SfShimmer`'s `View` cast; CommunityToolkit
`Expander`'s `IView` slots and weak `ExpandedChanged`.

## PENDING-MANUAL

- Maps on Android (decision Q5): `Wrappers_Map` skips there; the app crashes in the Maps SDK without a Google Maps key (X4).
