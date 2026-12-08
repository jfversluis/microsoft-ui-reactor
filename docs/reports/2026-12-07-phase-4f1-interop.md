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

| Tier | Before (4e-2 final, `861ebb59`) | 4f-1 after PR #28's review | Notes |
|---|--:|--:|---|
| MAUI engine (headless) | 80 | 92 at `8c666489` (88 at `90f58966`) | ownership by object on the fake renderer (OW1, OW2, a retained view between roots), H5's same-pass retired mounts, SV7's shared reader |
| MAUI renderer (headless) | 2,298 | 2,372 at `8a7be293` (2,368 at `8c666489`, 2,349 at `486d72db`) | XamlHost (XH*), hosts (RV*, RP*, H2, H7, H9), services (SV*, H8), mount hooks (OM*), claims (OW6), OW7, H1, H3, H6 |
| Device, Mac Catalyst (interop build) | | 352 + 50 skipped, 1 failed at `8a7be293` (a late tween under load; 3/3 in isolation); 351/50/2 at `8c666489`, the 2 pass at `145f0294` | the two: `XamlHost_Lifecycle`'s own expectation of XH4's old rule |
| Device, iPhone FBB64EA5 (iOS 27.0, interop build) | | **365 + 38 skipped, 0 failed at `8a7be293`** (and at `145f0294`) | the `8c666489` run's drag cascade under load: see below |
| Device, iPad 222A93E8 (iPadOS 27.2) | | **373 + 26 skipped, 0 failed at `8a7be293`**, acceptance 4 + 1 skipped; 371/26/2 at `8c666489`, the 2 pass at `145f0294` | WDA port 8112; the acceptance in its own interop build (rotation) |
| Device, Android 5560 (API 37, interop build) | | **368 + 35 skipped, 0 failed at `8a7be293`**; 366/35/2 at `8c666489`, the 2 pass at `145f0294` | |
| Release build (`Reactor.Maui.slnx`, split restore and build) | 0 warnings | 0 warnings, 0 errors at `8a7be293` (and `8c666489`) | |
| Shipping gate | pass | 14 of 14 legs, 0 IL warnings on `8a7be293`'s packages (and `145f0294`'s; the iPhone's C# legs with keyboard events) | see below |

On the UpdateOne fix (`8a7be293`): the Mac's one failure, `Animation_ThemeMidTween [direct]` (4d's fixture), read the
themed opacity at 0.5 with 55 mid-way frames, 100 ms after the tween's nominal end, while four suites ran at once; three
isolated runs passed (59–60 frames, end 0.4). The iPhone's first run hung when the app was backgrounded as its
WebDriverAgent started (the simulator on its home screen); the rerun alone was clean.

On the merged tree before the review (`486d72db`): Mac 353/50/0, iPhone 365/38/0, iPad 373/26/0 (acceptance 4/1/0),
Android 368/35/0, and all 14 shipping legs passed. The iPhone's `8c666489` run failed five drag fixtures: its first drag
delivered nothing while this machine ran four device suites, a mutation batch and builds at once, and the session it
left failed every later "no session left" check. In isolation they passed 8/8 at `145f0294`, and the full rerun was clean.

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
- **4f-1's UpdateOne cost, found and fixed (spec 907 §3.8.2 item 18).** After PR #28's review, Android's paired run
  passed under rule 1, but UpdateOne render read positive in both runs (direct +12.1% / +23.8%, controls +40.8% /
  +67.9%). Not waived:
  - **Bisected headless** (the device benchmark's 1,000-row tree, rotated, under `BENCH_EXCLUSIVE`): +7% per update
    entered with OW1 (`de00beaa`), which kept each host's fresh natives list in `Node.Synced` until the next sync, so
    every host's list was promoted at every collection; +32 B per render entered with OW7 (`90f58966`), a closure over
    a pattern variable of `ReleaseRemoved`'s outer scope, allocated on every pass.
  - **Fixed in `8a7be293`:** the kept list is handed out again while the natives are unchanged (a scratch list gathers
    them), and the closure moved to its own method. Headless: the update loop is back at `861ebb59`'s time (controls
    0.587 against 0.580 ms, direct 0.609 against 0.617), with **19.5% fewer bytes per UpdateOne render than 4e-2**.
  - **Confirmed on Android** with a focused UpdateOne leg (new: `paired.py --scenarios`, 15 quadruplets, an injection
    sized for UpdateOne) under `BENCH_EXCLUSIVE`: **the gate passes outright**, render −10.6% (controls) and +3.2%
    (direct, T 67%), allocations −17.9%, the baseline control clean, the injection adequate on every render and
    allocation metric.
  - **The full paired run on the fix**, same conditions: **the gate passes outright** on every metric. Allocations fall
    wherever hosts update (UpdateAll −9.0% / −10.8%, UpdateOne −17.9%, Reverse direct −8.7%); Mount +0.3% / +0.7% is
    OW1's mount records, within the 3% tolerance.
- **The interop bench** (spec 907 premise 7; 3 runs of 25 iterations per platform; both sides perform the same
  verified, changing writes):
  - 200 `XamlHost` rows against Reactor's `Label` rows: mount 0.88–1.12 and update-all 0.82–1.19 against a 1.25 bound,
    with fewer bytes than the `Label` rows on every platform;
  - a `ReactorView` mount against a `ReactorPage` mount: 0.90–1.03 against 1.10, except one run each on the iPhone
    (1.116) and the Mac (1.165), which didn't repeat; the bytes are equal;
  - `UseService` in 200 components: 0 bytes in the hook per render after the first, on every platform. A known 24-byte
    allocation read the same way is the positive control.
  - **v2 on `8a7be293`** (10 mounts per host sample, only verified samples count, an error line on any failed premise;
    each run under `BENCH_EXCLUSIVE`): **all 9 runs pass every bound** (rows 0.81–1.21 against 1.25, hosts 0.81–1.07
    against 1.10, hook 0 B with the 24 B control), 0 verification failures, 0 error lines. Android's rows update-all
    reads 1.13–1.21 in all three runs: inside the bound, with fewer bytes on the `XamlHost` side; a margin to watch.

## Shipping gate

`tests/Reactor.Maui.ShippingGate/run.sh`, packed packages in fresh consumers. The consumers gained 4f-1's checks:

- **C#**: `XamlHost`'s typed factory form (props applied, updated in place with `OnMount` once, released at unmount with
  `OnUnmount` once), the instance form (detached at removal, never released), and `UseService` through the page's window
  services.
- **XAML**: a `ReactorView` declared in XAML (`ComponentType="{x:Type local:Greeter}" Props="from xaml"`): the component's
  first render sees the props and a window service; a new `Props` re-renders it with its state kept.
- **Headless**: the typed form and mount hooks, `UseService` through an explicit `ServiceScope`, and the named error
  for a tree without a scope.

After PR #28's review (the packages at `145f0294`, the consumer at `d107d247`): **all 14 legs pass with 0 IL warnings**
(pack; headless 12/12; XAML 14/14 everywhere; C# 24 and 22 on Mac Catalyst and Android, JIT and published; the iPhone's
C# legs 25/25 and NativeAOT 23/23 run with hardware-keyboard events). The iPhone's menu-bar dispatch check first failed
on every package, the pre-review `486d72db` one too, and still did after the simulator was shut down and booted again
(not erased): `0 builds since launch`. UIKit builds an iPhone's main menu, like an iPad's, only at hardware-keyboard
events. With Left-Shift HID presses sent through Appium during the leg, UIKit built it twice and the dispatch passed
(JIT and NativeAOT). The check's premise is now explicit: when UIKit built no menu it skips with that reason (`premise not
met: UIKit built no main menu in this run`, measured: a leg without keyboard events), and the dispatch's coverage then
rests on the iPad's `Desktop_MenuBar_Lifecycles`; a build without Reactor's command fails. The Mac's branch, which was
the iPad's skip, names itself. The gate's iPhone C# legs now run with the keyboard events, so the positive control runs.

**Full gate, all 14 legs, on the merged tree (`486d72db`)**: pack; headless 12/12; C# (25 on the iPhone, 24 on the Mac
and Android) and XAML 14/14; with `REACTOR_SHIP_PUBLISH=1`, NativeAOT on Mac Catalyst and iPhone and trimmed Android
(C# 22–23, XAML 14/14). It also passed before the merge (C# 23, published 21). Every leg exited 0 with `failures=0` and **0 IL warnings**. The IL detector's positive control is this
phase's own history: the first runs of the new XAML check counted `IL2104` on all three publish legs (`IL2111`/`IL2072`,
then `IL2114`, then `IL2078`, each shown with `TrimmerSingleWarn=false`) and failed the legs, and the NativeAOT XAML app
failed its check with `MissingMethodException` before `ComponentType` became a plain property.

## Review

### `pr-review` of PR #28 (`791d8f24`): seven Claude dimensions plus gpt-6.1-sol with phase B

Fixed in `34407e46` (code), `2a4b0018` (docs, API index, WinUI), `8121d6e6` (CI, bench, README) and `8c666489` (tests).
Every mutant below was run in a copy of the tree and killed (spec 907 §3.8.3).

| Finding | Fix | Test (red-first or mutant) |
|---|---|---|
| H1 OW7 stopped at the first Controls→direct crossing | `CollectBridged` keeps walking; every crossing is released with its page | `OW7_AlternatingBackendsOnAPoppedPage_…` red `[1,1,1,0,0]` → green; mutant "stop at the first crossing" killed |
| H2 `ReactorView.Registry` had no effect | the root is created at the first mount from `Registry`; a later change throws | `H2_*`; mutant "root built in the constructor" killed |
| H3 nested cleanup keyed by the view; handler unmount on a moved-away node | `Node.MountCleanup` per mount; no handler unmount (or `WithUnmount`) for a moved-away node | `H3_ATypedRetainedViewMoved…` (both orders), `H3_AMovedAwayNode_RunsNoHandlerUnmount_…`; two mutants killed |
| H4 the untyped updater was skipped for an equal element | WinUI's semantics: every render; the typed update still only on a props change | `XH4_AComponentsUpdaterReadingPropsThroughThis_…`, `XH4_TheUntypedUpdater_…`; two mutants killed |
| H5 OW1's detach-first skipped for same-pass moves | a retired mount is remembered until its root's pass ends | Engine `H5_*`: root replace, SV5, keyed ancestor red → green (keyed middle was green already); two mutants killed |
| H6 re-hosted views kept the old node's input and menu; retained views never got `Desktop.Released` | static tap/swipe callbacks read the sender's owner; a re-host retires the old menu and order; `IRetainingHandler.Leave` clears modifiers and runs `Desktop.Released` | `H6_ARetainedViewReHosted…`, `H6_ARetainedViewMovedBetweenHostsInOnePass_…`; three mutants killed |
| H7 `new ReactorWindow(root)` mount at connection untested | — | `H7_*` (one render, `Scope.Name == "window"`, no second mount); mutant "no HandlerChanged activation" killed |
| H8 `UseOptionalService` untested | — | `H8_*` (miss → default, memoized; registered once; no scope → named error); two mutants killed |
| H9 `ReactorView` entry points untested | — | `H9_*` (`ComponentFactory` wins and remounts; `Mount(Component)` fresh hooks; `Mount(render)`; after `Unmount`); two mutants killed |
| A `Default`-mounted host remounted when it joined a window | only a window-to-window move switches scopes (SV4 amended) | `SV4_*`; two mutants killed |
| Stale modifiers on a re-hosted retained view | `Leave` clears what the modifiers wrote | `H6_ARetainedViewReHosted…` (Margin, Grid.Row/Column) |
| OW7's deferred page release didn't re-check | `MayRelease` inside the closure | `OW7_TheDeferredPageRelease_…` (remounted, Manual, control); mutant killed |
| `ReactorWindow` duplicated readiness, no SV4 diagnostic | one helper, `WindowScopes.Resolve` | covered by `SV2_*`, `H7_*`, `RV1_*` |
| `ComponentType` accepted any type | WinUI's `ValidateComponentType` | `ComponentType_Rejects…`; mutant killed |
| Core error named MAUI hosts; `Scope` doc claimed SV5 everywhere | renderer-neutral message; the doc qualifies SV5 as MAUI's | `SV3_*` asserts the new text |
| API index missed the core hooks | `EmitHooks` scans the neutral core (an upstream tool change: check in every sync) | index regenerated, +2 lines, copies byte-identical |
| WinUI services guide; its custom hook collided | the guide and app use the built-in hook, document `Default`/root `Provide` until 4g; a `ref:UseService` row in hooks | the doc app type-checks on macOS; topics compiled |
| CHANGELOG didn't say the core gained public API | a WinUI-facing entry (CS0108 for a subclass's own `UseService`) | — |
| No WinUI runtime check of `UseService` | `Conformance_Services` selftest (Provide, `Default`, neither) | runs in Windows CI (type-checked on macOS) |
| Interop acceptance not in CI | a `ReactorInterop=true` Mac step in `maui.yml` | CI |
| InteropBench: a ~3 ms sample, unverified samples, no exit code | 10 mounts per sample, only verified samples count, an error line on any failed premise; the run rule in premise 7 | bench reruns below |
| OnUnmount: moved retained host, exit, retired cell untested | `.OnUnmount` decided at the pass end | `H3_*` (zero calls for a move), `OM1_AnExitTransition_…` (one, at the exit's end), `OM1_ARetiredCell_…`; mutant killed |
| XH5/XH6 during an exit untested | — | `XH5_XH6_DuringAnExit_…` |
| "NoProviderIsAsked" asked nothing | a recording `IPlatformApplication`, with its positive control | `SV3_*` |
| RV3's headless test simulated nothing | removed; the device fixtures cover it | `ReactorView_Lifecycle`, `ReactorPage_Lifecycle` |
| Maps pinned | `$(MauiVersion)` | the interop builds restore it |
| README: OnMount/OnUnmount force Controls; `ReactorPage.Unmount()` advice | both notes added or narrowed | — |
| Windows CI: `NeutralCoreBoundaryTests` | the core-born services types listed explicitly | the test's set logic on the built assemblies: equal; with `RenderContext`'s forward dropped, unequal |
| Windows CI: docs REFGEN_004 and drift | a services category and type group; reference pages and `nav.json` regenerated | `ReferenceNavTests` input matches the generator's nav |
| After the review: Android UpdateOne render positive in both paired runs (direct +12.1/+23.8%), and +32 B per render | bisected headless: OW1's kept per-sync list promoted at every collection (+7%), OW7's closure allocated every pass; the kept list is handed out again while unchanged, the closure in its own method (`8a7be293`) | `SyncedListReuseTests` (both mutants killed); focused UpdateOne paired leg on Android passes outright, allocations −17.9% |

Not done (low, optional): a shared `Node.PlacesNative` helper, `UseService` over `UseMemo`, and a warning for an instance
form given a new instance every render.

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

- **The iPhone shipping consumer's menu-bar dispatch** needs hardware-keyboard events for UIKit to build a main menu;
  without them the check skips with that reason and the iPad's device fixture covers the dispatch (above).
- **`Animation_ThemeMidTween` (4d's fixture)** reads the end value 100 ms after a 600 ms tween's nominal end; under
  four parallel suites the tween ran late once on the Mac. Follow-up: wait for the tween's completion.
- **Android's interop rows update-all** read 1.13–1.21 in all three v2 runs against a 1.25 bound: a margin to watch.
- **Benchmarks need a quiet machine.** Since `8a7be293`'s confirmation, every paired run and microbench here holds
  `~/.cache/devruns/BENCH_EXCLUSIVE` (the orchestrator's coordination rule), and every local build, device run and
  shipping leg waits for another agent's hold.

- **4f-2** (behaviors, web views, alerts) and **4f-3** (the wrapper generator), as spec 907 §4–§5 define them.
- **4g**: the Windows-side runs (`tests/Reactor.Tests`, selftests, `Reactor.slnx` Release, SV7's WinUI compile and the
  API index check).
- **Issues to file (pending approval, spec 907 §9)**, including a new one: on iOS and Mac Catalyst a `BlazorWebView`
  disconnected mid-navigation crashes the app from WebKit's navigation delegate (`BlazorWebViewHandler.UrlLoading`
  dereferences a null `VirtualView`). Not yet reproduced without Reactor.
