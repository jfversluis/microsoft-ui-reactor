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

⟨premises⟩

## Finding → fix → test

⟨findings⟩

## Tests and mutants

⟨tests⟩

## Gate evidence

⟨gate⟩

## Performance

⟨perf⟩

## Pending approval

⟨pending⟩

## PENDING-MANUAL

- Maps on Android (decision Q5): `Wrappers_Map` skips there; the app crashes in the Maps SDK without a Google Maps key (X4).
