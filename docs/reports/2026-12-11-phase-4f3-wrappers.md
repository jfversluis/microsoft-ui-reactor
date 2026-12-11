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
  WG7b view and WG7c collection slots) with the engine's slot rules (a Controls-view slot mounts a direct-capable child as
  Controls; a non-visual element outside a collection slot is an error naming it); `ElementHandlerRegistry.RegisterShared`
  (WG4); `ControlDescriptor.ControlledArmed` (WG6) and `AfterParent` (WG11); `HandlerContext.Report` (WG8);
  `ReactorTemplates` (WG7d). The descriptors share their entries (`DescriptorEntries.cs`).
- **Packaging:** `Microsoft.UI.Reactor.Maui` ships the generator in `analyzers/dotnet/cs` and the attributes in `lib/`.
- **Docs:** the README's "Third-party controls: generated wrappers"; spec 907 §5.5; spec 902 rows 66 and 137; the CHANGELOG.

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

## Tests and mutants

⟨tests⟩

## Gate evidence

⟨gate⟩

## Performance

⟨perf⟩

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
