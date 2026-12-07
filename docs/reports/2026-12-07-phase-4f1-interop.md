# Phase 4f-1 gate: XamlHost, ReactorView, UseService and the release of natives (spec 907 §3)

4f-1 is the first of phase 4f's three parts (interop and extensibility). It adds:

- **`XamlHost`**: any MAUI view inside a Reactor tree, under WinUI's name and shape, on both registries. It has a factory
  form (mount-once), an instance form (the app's own view), a typed form (typed props, and a live context whose
  `Capture()`/`TryGetProps` keep a recycled cell's old events away from the new item), and `.Retain()`.
- **`ReactorView`**: Reactor inside XAML (WinUI's `ReactorHostControl` under MAUI's `*View` naming). `ReactorPage` and
  `ReactorWindow` share its lifecycle: MAUI's disconnect unmounts, a reconnect remounts fresh, an explicit `Unmount()`
  lasts until the next render.
- **`UseService<T>()` / `UseOptionalService<T>()`** in the shared core: a host provides a `ServiceScope` (the window's
  services on MAUI), `ReactorServices.Default` is an explicit fallback, and nothing falls back to the root provider
  silently.
- **`.OnMount` / `.OnUnmount`**: once per native view (the place to add a behavior once).
- **Ownership of natives (OW1–OW7)**: a native is released only by the node that owns it, by object, never while another
  node mounts it; app-owned views are never released; `HandlerDisconnectPolicy` claims are counted and shared with
  4e-1's drag lease.

Stacked on 4e-2: built on `997d8369`, then merged with 4e-2's final head (`861ebb59`) as `486d72db` (a clean merge;
4e-2's `DragSessions` change, one menu-presentation reset, composes with the shared claims). WinUI's `src/Reactor` is unchanged; `src/Reactor.Core` gains `ServiceScope`,
`ReactorServices` and `ServiceHooks` (additive).

## What changed

- **Step 0** (spec 907 §3.8.1):
  - **N8's root cause is Reactor's.** MAUI's disconnect walk meets a bridged direct view's `ReactorBridge`, whose visual
    children are the direct view's children, so the bridged direct view itself kept a stale handler, which MAUI reused
    without `SetVirtualView` when the page came back. The bridge now disconnects its presented view's tree when its
    parent is disconnected. Nothing to file upstream.
  - **Mac Catalyst**: every characterization row, 55/55. S2: a `ReactorView` moved to another window gets a new handler
    without a disconnect, so SV5's remount comes from the window change.
- **Commit 1, failing-first: OW1/OW2 (N7)**: a cached descriptor's native re-mounted elsewhere was released by its old
  node. Engine `OwnershipTests` 5/5 red, device `Release_CachedDescriptor` 4/4 red on the iPhone and Android, then green.
- **Commit 2: the N8 fix**, red-first headless (`BridgedDisconnectTests`) and on the iPhone (`N8_Recovery [direct]`).
- **The 4f-1 features**: `XamlHost` (`Elements/XamlHost.cs`, `Interop.cs`, `Handlers/XamlHostHandler.cs`), the
  engine's retained hooks (OW3, OW5), `DisconnectClaims` (OW6) with `DragSessions`' lease moved onto it (4e-1's 74
  interaction tests unchanged and green), `.OnMount`/`.OnUnmount`, `HostedTree`/`ReactorView`/`ReactorPage`/
  `ReactorWindow`, the core's `ServiceScope`, `ReactorServices` and `ServiceHooks`, SV5 (a new scope object replaces
  the subtree), and a `WindowTracking` fix for a stale re-attach.
- **OW7, found by a device fixture's positive control**: `XamlHost_Retained [direct]`'s Reactor-owned sibling on a
  popped page was never disconnected (iPhone and Android). The cause was already in 4e-2: a direct view's bridge retires
  at its unmount, so MAUI's walk from a removed Controls ancestor or a popped page no longer reached the direct views or
  the Controls views they host. Such direct views are now released with their top-most native, at once or when MAUI
  disconnects their page. Red-first headless on the 4e-2 engine.
- **`ReactorView.ComponentType` is a plain property, found by the shipping gate**: as a bindable property, XamlC
  assigned it with an unannotated `SetValue`, and NativeAOT dropped the XAML-named component's constructor
  (`MissingMethodException`, iPhone). As a plain property (WinUI's shape) XamlC calls the annotated setter.
- **Docs**: spec 907 §3.8 as built, spec 902 rows, the MAUI README's hosting, services and "MAUI views inside a tree"
  sections, CHANGELOG `[Unreleased]`, the API index (regenerated with `tools/Reactor.SignaturesGen` on macOS, as
  sync-01 did; both copies byte-identical).

## Tests

| Tier | Before (4e-2 final, `861ebb59`) | 4f-1 merged (`486d72db`) | Notes |
|---|--:|--:|---|
| MAUI engine (headless) | 80 | 88 | OW1–OW3, OW5–OW7 |
| MAUI renderer (headless) | 2,298 | 2,349 | XamlHost (XH*), hosts (RV*, RP*), services (SV*), mount hooks (OM*), claims (OW6), bridged disconnect and release |
| Device, Mac Catalyst (interop build) | | 353 + 50 skipped, 0 failed | full suite with the library acceptance |
| Device, iPhone FBB64EA5 (iOS 27.0, interop build) | | 365 + 38 skipped, 0 failed | full suite, XCUITest gestures, WDA port 8113 |
| Device, iPad 222A93E8 (iPadOS 27.2) | | 373 + 26 skipped, 0 failed; acceptance 4 + 1 skipped | WDA port 8112; the acceptance in its own interop build (rotation) |
| Device, Android 5560 (API 37, interop build) | | 368 + 35 skipped, 0 failed | |
| Release build (`Reactor.Maui.slnx`, split restore and build) | 0 warnings | 0 warnings, 0 errors | |
| Shipping gate | pass | pass, 14 legs, 0 IL warnings | see below |

Before the merge, the same suites passed at `90f58966` (Mac 348/51/0, iPhone 361/38/0, iPad 373/26/0, Android 365/34/0),
with the acceptance run separately on all four.

The **library acceptance** (`ReactorInterop=true`, `XamlHost_Libraries|Services_TwoWindows`): PointOfSale's
BlazorWebView signature page (a singleton both sides get, Draw/Clear/Done reaching the component and the bytes coming
back), `SfSegmentedControl` through the typed form on both registries (a clean first-parent write with a non-zero
selection, `SelectionChanged` reaching the live props), and a `Map` (MapKit on Apple; Android PENDING-MANUAL).
`Services_TwoWindows` ran on the Mac; the iPad is PENDING-MANUAL.

**Mutants**: every listed mutant in spec 907 §3.8.3 was run in a copy of the tree; all killed except the recorded
equivalents (the claims record's AppOwned guard, removed as redundant; OW1's cross-root no-detach for a leaf, killed by
OW3's ancestor test; XH10's `Equals`, since MAUI's `View` uses reference equality). On devices: `Release_CachedDescriptor`
was red on the 4e-2 engine on the iPhone and Android (4/4), `N8_Recovery [direct]` red on the iPhone, and
`XamlHost_Retained [direct]` red on the iPhone and Android before OW7. OW2's deferred re-check isn't distinguishable on a
device (the release-time check sees a same-pass re-mount first) and is killed headless.

## Performance

- **The unanimated tree** (`paired.py`, 9 quadruplets after 2 warm-ups, rule 1):
  - **Against 4e-2's final head (`861ebb59`), on the merged tree:** Mac Catalyst **passes outright** (candidate, the
    baseline-against-baseline control and the injection's power). Android
    **passes under rule 1**: in run 1 the candidate passed every metric and the control missed Reverse/direct (noise up
    to 47%); the one rerun passed outright.
  - **Against 4f-1's base (`997d8369`), before the merge:** both platforms pass under rule 1. The candidate passed every
    metric in all four runs; each run's control missed somewhere, and no miss repeated.
  - UpdateOne and UpdateAll render, Mac: UpdateAll +2.6% controls (T 3%) and +0.5% direct; UpdateOne −4.9% and −1.4%
    (against `861ebb59`). UpdateAll/controls/render reads +0.8% to +2.6% in all three Mac runs: small, consistent, within
    tolerance. Every allocation metric is +0.0% on both platforms in every run.
  - Android's first run against `997d8369` lost one launch to another agent's `am force-stop`. It was the X arm of
    warm-up quadruplet 0, which `paired.py` relaunched and never counts.
- **The interop bench** (spec 907 premise 7; 3 runs of 25 iterations per platform; both sides perform the same
  verified, changing writes):
  - 200 `XamlHost` rows against Reactor's `Label` rows: mount 0.88–1.12 and update-all 0.82–1.19 against a 1.25 bound,
    with fewer bytes than the `Label` rows on every platform;
  - a `ReactorView` mount against a `ReactorPage` mount: 0.90–1.03 against 1.10, except one run each on the iPhone
    (1.116) and the Mac (1.165), which didn't repeat; the bytes are equal;
  - `UseService` in 200 components: 0 bytes in the hook per render after the first, on every platform. A known 24-byte
    allocation read the same way is the positive control.

## Shipping gate

`tests/Reactor.Maui.ShippingGate/run.sh`, packed packages in fresh consumers. The consumers gained 4f-1's checks:

- **C#**: `XamlHost`'s typed factory form (props applied, updated in place with `OnMount` once, released at unmount with
  `OnUnmount` once), the instance form (detached at removal, never released), and `UseService` through the page's window
  services.
- **XAML**: a `ReactorView` declared in XAML (`ComponentType="{x:Type local:Greeter}" Props="from xaml"`): the component's
  first render sees the props and a window service; a new `Props` re-renders it with its state kept.
- **Headless**: the typed form and mount hooks, `UseService` through an explicit `ServiceScope`, and the named error
  for a tree without a scope.

**Full gate, all 14 legs, on the merged tree (`486d72db`)**: pack; headless 12/12; C# (25 on the iPhone, 24 on the Mac
and Android) and XAML 14/14; with `REACTOR_SHIP_PUBLISH=1`, NativeAOT on Mac Catalyst and iPhone and trimmed Android
(C# 22–23, XAML 14/14). It also passed before the merge (C# 23, published 21). Every leg exited 0 with `failures=0` and **0 IL warnings**. The IL detector's positive control is this
phase's own history: the first runs of the new XAML check counted `IL2104` on all three publish legs (`IL2111`/`IL2072`,
then `IL2114`, then `IL2078`, each shown with `TrimmerSingleWarn=false`) and failed the legs, and the NativeAOT XAML app
failed its check with `MissingMethodException` before `ComponentType` became a plain property.

## Design deviations (spec 907 §3.8.2)

1. The mount record is the host node itself (a `DirectView` field or a `ConditionalWeakTable`), so an abandoned tree
   stays collectable.
2. Detach-first by each host's last synchronization (`Node.Synced`), which also reaches an already-unmounted host.
3. OW2 checks at release time and again at `Unloaded`.
4. OW3 releases nothing app-owned; ancestor removal, a page pop, reparenting and cross-root moves are each tested.
5. OW5: a retained view that moves mid-exit ends that exit early.
6. OW6: one counted claim per view, shared by `.Retain()` and 4e-1's drag lease; the app's policy restored at the last
   end.
7. Hosts (RV): disconnect unmounts, reconnect remounts, explicit `Unmount()` lasts until the next render; the XAML form
   activates at its first connection.
8. Services: the window's scope through `WindowScopes`; SV5 replaces the subtree when the scope object changes.
9. `ReactorPage(root, registry, services)` replaces the two-parameter constructor (source-compatible).
10. The signature acceptance's canvas is a stand-in component (`Ril.BlazorSignatureCanvas` isn't in the offline feed);
    the page's hosting, DI and messaging shape is PointOfSale's.
11. OW7, above.
12. `ReactorView.ComponentType` is a plain property, above, with three trimming suppressions, each with its reason
    (spec 907 §3.8.2 item 16).
13. The API index was regenerated on macOS with the repository's generator; the Windows-only XAML members it can't see
    were kept. Windows CI's generator check is the authority.

The full list, with the reasons, is spec 907 §3.8.2 items 1–16.

## PENDING-MANUAL (never counted as a pass)

- `Services_TwoWindows` on the iPad (the simulator backgrounds the app on `OpenWindow`; decided with revision 2).
- `XamlHost_Libraries_Map` on Android (needs a Google Maps API key; decision Q5).
- `Retained_DragClaims` on Mac Catalyst (no drag driver, spec 906 §2).
- The WinUI side: SV7's linked-source `ServiceReader` compiling against `Reactor`, and the API index's generator check
  (Windows CI).

## Decisions for the gate

1. **`XamlHost` is the one name on both renderers** (WinUI's shape plus a typed overload), not `Native<TView>`.
   Recommendation: accept.
2. **Hosts unmount on MAUI's disconnect and remount fresh** (a CHANGELOG note for `ReactorPage` and `ReactorWindow`'s
   deferred mount). Recommendation: accept.
3. **No silent fallback to the root provider**: a tree without a scope raises a named error. Recommendation: accept.
4. **`ComponentType` is not bindable** (WinUI's shape; `Props` is). Recommendation: accept.

## Open risks and follow-ups

- **4f-2** (behaviors, web views, alerts) and **4f-3** (the wrapper generator), as spec 907 §4–§5 define them.
- **4g**: the Windows-side runs (`tests/Reactor.Tests`, selftests, `Reactor.slnx` Release, SV7's WinUI compile and the
  API index check).
- **Issues to file (pending approval, spec 907 §9)**, including a new one: on iOS and Mac Catalyst a `BlazorWebView`
  disconnected mid-navigation crashes the app from WebKit's navigation delegate (`BlazorWebViewHandler.UrlLoading`
  dereferences a null `VirtualView`). Not yet reproduced without Reactor.
