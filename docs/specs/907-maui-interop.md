# Spec 907: MAUI interop and extensibility (phase 4f)

Phase 4f lets a Reactor MAUI app use what the MAUI ecosystem already has: any MAUI view inside a Reactor tree
(`XamlHost`, WinUI's name), Reactor inside an existing MAUI app (`ReactorView`), the app's dependency-injection container
(`UseService<T>()`), behaviors, HybridWebView, CommunityToolkit's Toast and Snackbar, a wrapper generator for third-party
controls, and the developer loop (hot reload, templates). It stacks on the local 4e-2 head (`997d8369`, not yet gated).

**Why a new spec.** Specs 903–906 add Reactor's own features. 4f is the opposite direction: other code's views, services
and lifecycles inside Reactor's tree, and Reactor's tree inside other code. It shares one piece of machinery with the
earlier specs (the engine's release of removed views, spec 900 §5 and spec 901 §16), and §2 shows that piece has to change.

**Status: revision 2, approved by both families for implementation (§8 closed); 4f-1 gated (§3.8 as built); 4f-2 as
built in §4.6, its Windows differences in §4.7.** Revision 1
(`1f1d27c6`) was confirmed by both families except four blockers, decided by the orchestrator (R1–R4 below); revision 2
applies them. Revision 0 (`2ab335a0`) was
reviewed by both families, which converged: the orchestrator decided its eight questions (Q1–Q8 below), approved P3, P4,
P7's direction, P9 and P10, and raised blockers B1–B6 and five further fixes (F1–F5). Revision 1 answers them, with new
characterization (§2.2.10: N9, N10, S2, B6, X2b, T2b). Mac Catalyst is characterized in 4f-1's step 0 (Q7).

| Item | Decision or fix | Where |
|---|---|---|
| Q1 | N8: root-caused in step 0 and fixed in 4f-1; a MAUI cause gets a workaround and a §9 entry | RP2, §3.6 |
| Q2 | `ReactorPage` unmounts at MAUI's disconnect and remounts on re-attach, like `ReactorView`; CHANGELOG | RP1 |
| Q3 | One API: WinUI's `XamlHost` on both renderers, plus a typed overload (typed props, a live context); no `Native<TView>` | §3.1, XH1–XH12 |
| Q4 | Process-wide registration for generated wrappers, as spec 058; root overrides win; a registration after a lookup is seen | WG4 |
| Q5 | Android's Google Maps: PENDING-MANUAL; Apple's MapKit automated | §3.5 |
| Q6 | Additive public core types; the API index regenerated, both copies byte-identical | SV7, §3.7 |
| Q7 | Mac Catalyst characterized as 4f-1's step 0, a prerequisite | §3.6 |
| Q8 | The N7 fix is 4f-1's first commit, failing-first, gated by an assertion-bearing releasing-descriptor device case | OW, `Release_CachedDescriptor` |
| B1 | Recycling: deferred work is bound to the epoch it was raised in and delivered to neither item after a rebind | XH6, §3.6 |
| B2 | An ancestor-safe lifetime for app-owned views, leaf removal separated from ancestor and page disconnection; measured on a non-releasing host | OW3, N9, N10 |
| B3 | Service readiness: a scope with stable identity, hosts that mount only when ready, no silent root fallback, remount on a provider change, cleanups before disposal | SV1–SV8, RV5 |
| B4 | The generator's target model: non-visual element records, getter-only collections, `IView` slots, the Controls-only slot contract | §5.2 |
| B5 | Writes that need a parent: a clean first-parent write measured (X2b); ordering, latest value, epoch cancellation, subscriptions, failures | WG6, WG11 |
| B6 | The N7 gate: a releasing cached descriptor, handler identity through cover, pop and removal, N8's recovery asserted, each release path mutated | §3.6, §3.7 |
| F1 | Behaviors: keyed identity, BH8 narrowed to the evidence, late insertion measured (B6) | BH1, BH4, BH8 |
| F2 | Snackbar: measured before expiry (T2b); the promise narrowed | TS3 |
| F3 | Performance: both sides write and verify the same changing values | §3.7, §4.5 |
| F4 | `XamlHost` parity: initialization order, `ReactorView.Props`, explicit versus disconnect-triggered unmount | XH2, RV1–RV4 |
| F5 | Proposals that conflicted with Q3 (`Native`, `NativeContext`, `NativeElement`) removed | §3.1 |
| R1 | One counted `HandlerDisconnectPolicy` claim per view, shared by `.Retain()` and 4e-1's drag lease, with one snapshot restored when the last claim ends; 4f-1 moves the lease onto it | OW6, §3.6 |
| R2 | An instance overload `XamlHost(View view)` (app-owned): a different instance remounts; the factory form is mount-once, replaced only by `typeKey` or `key` | §3.1, XH3, XH10 |
| R3 | WG6 is a consumable, epoch-bound pending-echo arm (WinUI's value-diff arm, spec 047 §8.3), never a last-written blacklist | WG6, §5.4 |
| R4 | A parameterless (XAML) `ReactorView` activates only at handler connection, never at construction, `ReactorServices.Default` or not | RV1, §3.6 |

**How claims are marked.** A claim about device behaviour cites the §2 row that settles it as **⟨Nn⟩**. Code is cited at
Reactor `997d8369` and MAUI 11.0.0 `4e6582f7397a5736bc85984228c549d09a85a1de` (paths under `dotnet/maui`).

## 0. Changelog

**Revision 2** (this one), against revision 1 (`1f1d27c6`):
- **R1.** OW6 is new: a per-view `DisconnectClaims` record (a count, one snapshot of the original policy, the pending
  release and the view's owner) shared by `.Retain()` and the drag lease; `Manual` holds while any claim lives; the
  snapshot is restored when the last ends; a view an app owns is never released by that last end. 4e-1's
  `DragSessions.Acquire`/`ReleaseLease` become claims; 4e-1's tests stay green. OW3 and OW4 now cite OW6. Tests for both
  release orders.
- **R2.** `XamlHost(View view, string? typeKey = null)`: the app's instance, app-owned (`.Retain()` implied); a different
  instance by reference remounts, releasing the old instance's claim. The factory form is mount-once; XH10's "factory
  result that is a different object" and its oracle are gone.
- **R3.** WG6 rewritten as an armed, consumable, epoch-bound echo; its tests include accepted input 0 → 1 → 0 and the
  last-written mutant.
- **R4.** RV1 split: the element constructor activates when ready (at construction with `services` or `Default`); the
  parameterless XAML form only at its first handler connection. Tests in both assignment orders with `Default` set.

**Revision 1**, against revision 0 (`2ab335a0`):
- **API (Q3, F4, F5).** `Native<TView>`, `NativeElement`, `NativeContext` and `Native(view)` are gone. `XamlHost(factory,
  updater, typeKey)` is WinUI's shape; the typed overload `XamlHost<TView, TProps>(props, factory, update, typeKey)` takes a
  `XamlHostContext<TProps>`; the app-owned case is `.Retain()`. XH2 fixes the initialization order. `ReactorView` gains
  WinUI's `Props` and a `services` parameter; explicit `Unmount()` and disconnect-triggered unmounts differ (RV4).
- **Ownership (B2, B6, Q8).** OW1 detaches a moved view from its old parent first (N10: otherwise Android throws and iOS
  loses the view). OW2 covers both release paths. OW3 is new: the ancestor-safe lifetime of retained views, from N9's
  non-releasing host. The first commit and its device case are specified (§3.6).
- **Recycling (B1).** XH6: tickets bound to the epoch; stale deferred work reaches neither item.
- **Services (B3).** SV rewritten: `ServiceScope` with identity, readiness (hosts mount only with a scope), no silent root
  fallback (`ReactorServices.Default` is explicit), remount on a provider change, cleanups before the scope's disposal
  (`Window.cs` 572–593). `ReactorPage` and `ReactorView` take `services`; `ReactorWindow(root)` defers its first mount to its
  connection.
- **Hosts (Q1, Q2).** RP: `ReactorPage` takes `ReactorView`'s lifecycle; N8's root cause is step 0.
- **Behaviors (F1).** Keys, BH8's narrowed collision rule, BH4's late insertion (B6).
- **Alerts (F2).** TS3 narrowed: a Snackbar outlives its unmounted anchor until it expires (T2b).
- **Generator (B4, B5, Q4).** §5.2's target model (`ObjectElement`, `ObjectDescriptor`, collection, `IView` and
  Controls-only slots); WG4's late registration; WG6 and WG11 from X2b.
- **Performance (F3).** Every comparison writes the same changing values on both sides and verifies them.
- **Characterization.** New rows N9, N10, S2, B6, X2b, T2b on the iPhone, iPad and Android (§2.2.10); revision 0's T2
  claim corrected (its wait covered the Snackbar's duration).

## 1. The phase

### 1.1 Scope

From spec 902's inventory (rows 63, 65, 68, 83, 133–136, 138) and its phase-4 plan item 6:

| Item | Spec 902 row | WinUI counterpart | Sub-phase |
|---|---|---|---|
| `XamlHost`: any MAUI view or XAML content in a Reactor tree | 135 (⬜ 4f) | `XamlHost(factory, updater, typeKey)` and `XamlPage(type, parameter)` (`src/Reactor/Hosting/XamlInterop.cs` 56–87, `Dsl.cs` 1158–1160). Row 135 said WinUI has only `InlineUI`; corrected in revision 0 (D1) | 4f-1 |
| Mount-only hook | 133 ("needs a mount-only hook or a `.Behavior(...)` modifier") | `.OnMount`, `.OnMountAdd`, `.OnUnmount`, `.OnUnmountAdd` (`ElementExtensions.cs` 2949–2986) | 4f-1 |
| `ReactorView`: Reactor inside XAML; `ReactorPage`'s lifecycle aligned (Q2) | 135 | `ReactorHostControl` (`ComponentType`, `ComponentFactory`, `Props`, `Mount`, `Dispose`) | 4f-1 |
| `UseService<T>()` | 134 (⬜ 4f) | none: WinUI Reactor has no DI hook (no `IServiceProvider` in `src/Reactor` or `src/Reactor.Core`) | 4f-1 (core and MAUI); WinUI hosts in 4g |
| Behaviors | 133 (⬜ 4f) | none (WinUI has no behaviors; `.OnMount` is how WinUI attaches imperative helpers) | 4f-2 |
| HybridWebView (MAUI 9+) | 63 (⬜ 4f) | `WebView2` element | 4f-2 |
| Toast and Snackbar (CommunityToolkit) | 83 (⬜ 4f) | none | 4f-2 |
| BlazorWebView | 68 (⛔, through `XamlHost`; PointOfSale's signature page is 4f's acceptance case) | — | 4f-1 (the acceptance case), 4f-2 (docs) |
| Map | 65 (⬜ 4f, through `XamlHost` and the generator) | — | 4f-1 (through `XamlHost`; Android PENDING-MANUAL, Q5), 4f-3 (generated) |
| The MAUI wrapper generator | 136 (⬜ 4f) | spec 058, `src/Reactor.Wrappers.Generator` | 4f-3 |
| Developer loop: hot reload, templates | 138 (🟡) and plan item 6 | `HotReloadService` with spec 049's migration; `dotnet new reactor` (the Windows App SDK template pack) | 4f-2 (hot reload's updated types); IDE edits on devices in 4g; templates in phase 9 (§6) |

**Ports** (`~/Projects/maui-samples/11.0/Apps`; BaristaNotes and eShop aren't in that tree, and their rows come from spec
902's census):

| Port | Uses |
|---|---|
| PointOfSale | a `BlazorWebView` with one `RootComponent` (`Main`, a router over `Ril.BlazorSignatureCanvas`) and `AddMauiBlazorWebView()` (`Pages/Handheld/SignaturePage.xaml` 22–26, `MauiProgram.cs` 45); a `ChartView : SKCanvasView` invalidated from its data (`ChartView.cs` 9–50); `CursorBehavior : PlatformBehavior<View>` attached through an attached property (`Common/CursorBehavior.cs`); a `KeyboardBehavior` added in a code-behind constructor and removed in `Dispose` (`AddProductView.xaml.cs` 9–36); `IconTintColorBehavior` (commented out in `AppShell.xaml` 105–159); `UseMauiCommunityToolkit`, `UseSkiaSharp` |
| DeveloperBalance | `SfCircularChart` with a `DoughnutSeries`, `SfSegmentedControl` with `SfSegmentItem`s, `SfTextInputLayout` around an `Entry` (five pages), `SfShimmer` with `Content` and `CustomView`; `EventToCommandBehavior` on pages for `Appearing`, `NavigatedTo`, `NavigatedFrom` (`ProjectListPage.xaml` 14–20, `MainPage.xaml` 14–23); `TextValidationBehavior` with an `InvalidStyle` on an `Entry` (`ManageMetaPage.xaml` 62–67); `Toast.Make` and `Snackbar.Make` (`AppShell.xaml.cs` 17–42) |
| eShop | Maps (902 row 65) |
| BaristaNotes, eShop | `StatusBarBehavior`, `IconTintColorBehavior` (902 row 133) |

### 1.2 Three sub-phases

The scope is too large for one gated PR. Proposal P10:

1. **4f-1: `XamlHost`, the release of natives (OW), `.OnMount`/`.OnUnmount`, `ReactorView`, `ReactorPage`'s lifecycle,
   `UseService<T>()`** (§3). Step 0: Mac Catalyst's characterization and N8's root cause (Q1, Q7). The first commit: OW,
   failing-first (Q8). The shared core gains the service types (§3.4); WinUI's hosts provide a scope in 4g. Acceptance:
   PointOfSale's signature page, a Syncfusion control and a Map through `XamlHost` (§3.5).
2. **4f-2: behaviors, HybridWebView, Toast and Snackbar, BlazorWebView's docs, the hot-reload gap** (§4, §6). Depends on
   4f-1: `.Behavior` is built on OM's mount and unmount and OW's ownership; HybridWebView's events on XH6's epochs.
3. **4f-3: the MAUI wrapper generator** (§5). Depends on 4f-1 only (OW, XH6's epochs, the engine contracts of §5.2 it
   adds itself); independent of 4f-2 (approved, P10).

### 1.3 WinUI names

Spec 902 §1's rule: where WinUI Reactor has the feature, the MAUI API takes its name and shape; a MAUI-side name or shape
needs a reason here.

| Feature | WinUI Reactor | MAUI renderer (proposed) | Why it differs |
|---|---|---|---|
| A framework view in the tree | `XamlHost(Func<FrameworkElement> factory, Action<FrameworkElement>? updater, string? typeKey)` | the same, with `View` (Q3); **plus** a typed overload `XamlHost<TView, TProps>(props, factory, update, typeKey)` and `.Retain()` (§3.1) | the typed overload gives typed props compared by value and a live context for events; 4g adds the same overload to WinUI (additive). MAUI releases a non-retained view at unmount (XH3) |
| A XAML page in the tree | `XamlPage(Type pageType, object? parameter)`: a `Frame` navigated to the page | none | MAUI pages aren't views; a MAUI app pushes a page through Reactor's navigation (spec 903) or hosts a `ContentView` with `XamlHost` |
| Mount-only setup | `.OnMount(Action<FrameworkElement>)`, `.OnMountAdd`, `.OnUnmount`, `.OnUnmountAdd` | the same four, with `Action<View>` | — |
| Reactor inside XAML | `ReactorHostControl : ContentControl` (`ComponentType`, `ComponentFactory`, `Props`, `Mount(Component)`, `Mount(Func<RenderContext, Element>)`, `Dispose`) | `ReactorView : ContentView` with the same members (`Unmount` for `Dispose`), plus a constructor taking an element | MAUI's `*View` naming (902 row 135); the constructor matches `ReactorPage`. WinUI activates at `Loaded`; MAUI at readiness (RV1) |
| Services | — | `UseService<T>()` in the shared core | WinUI has none; 4g gives WinUI's hosts a provider (§3.4) |

### 1.4 Principles

From spec 906 §1.4, unchanged: characterize on devices first; every zero oracle has a positive control; device waits
accept only events after the action; mutation-check the key tests; WinUI stays unchanged unless a type moves to the shared
core, and then it stays source and binary compatible with a byte-identical API index; every feature works on both
registries; a measurement names its driver.

From 4e's lessons, each a rule below:
- **Ownership epochs for recycled cells** (906 OW1–OW4): a native shown by a recycled cell belongs to the item the cell
  shows now; work captured for the previous item never runs for either (XH6).
- **Deferred cleanup of the exact retired instance** (906 DD6, CX3): a cleanup that waits for a platform signal names
  the instance it retires, and re-checks at that signal that the instance is still retired (OW2).
- **Native identity held by object** (906 KA4): who owns a native is decided by the object, never by position, key or
  handler (OW1).
- **No assertion retries; a positive control on every zero or no-match check.**
- **No ObjC runtime patching of MAUI's private classes.** Nothing in 4f needs it; HybridWebView and BlazorWebView are used
  through their public API.

## 2. Characterization (device, `InteropCharacterization.cs`, `InteropCharacterization.Libraries.cs`)

**Setup.**
- **Devices.** The iPhone 18 Pro simulator (iOS 27.0, `FBB64EA5-6625-489D-84CB-90A492AE66B1`), the iPad simulator (iOS
  27.2, `222A93E8-ACFB-4F63-BB9F-9553F0E6A3EB`), Mac Catalyst (this Mac), the Android 17 emulator (`emulator-5560`).
- **On demand.** `REACTOR_DEVICE_TEST_FILTER=Characterize_Iop`. The library rows build only with `ReactorInterop=true`,
  which references CommunityToolkit.Maui 17.0.0, Microsoft.AspNetCore.Components.WebView.Maui 11.0.0,
  Microsoft.Maui.Controls.Maps 11.0.10, SkiaSharp.Views.Maui.Controls 3.119.4 and Syncfusion.Maui.Toolkit 1.0.12 (pinned
  in `Directory.Packages.props`), and imports the static web assets SDK's targets BlazorWebView needs (W0). The default
  device suite builds exactly as before (verified: the default iOS build compiles without the packages).

  ```bash
  ReactorInterop=true RestoreIgnoreFailedSources=true REACTOR_DEVICE_TEST_FILTER=Characterize_Iop \
    tests/Reactor.Maui.DeviceTests/run.sh ios FBB64EA5-6625-489D-84CB-90A492AE66B1
  ```
- **Prototypes.** Reactor has no `XamlHost` or `ReactorView` on MAUI yet. Two prototypes in the fixture assembly perform the step,
  and the logs name them:
  - `ProtoNative(Func<View> Create, Action<View>? Update)`, a `ViewElement` rendered by a public `ControlDescriptor`
    over the factory, with one `OneWay` entry that runs `Update` (WinUI XamlHost's semantics). The descriptor applies the
    element's modifiers, so it is what `XamlHost` would be built on.
  - `ProtoReactorView : ContentView`, which owns a `ReactorRoot` created in its constructor with the view's dispatcher,
    renders at once, and unmounts only on `Unmount()`.
- **Instruments.** `LifeProbe : ContentView` logs `Parent`, `HandlerChanging`, `HandlerChanged` (with handler and platform
  view identities), `Loaded` and `Unloaded`. Sizes and frames are the platform views' (`Platform.Size`,
  `Platform.WindowFrame`). The libraries' state is read through their public API, except where a row says otherwise.
- **Drivers.** In process only: Reactor renders, MAUI API calls, MAUI's `ScrollTo`, `Platform.Type` (the platform text
  field's text plus its editing event) and `Platform.Tap` (the platform button's action). No row needs real input. The
  B-rows' typing drives the field the way spec 904's echo fixtures do.
- **Logs.** `~/.cache/devruns/4f/runs/`: `iphone2.tap`, `ipad2.tap` and `android1.tap` (every row but Android's X4), with
  `iphone1.tap` and `ipad1.tap` from before N7, N8 and the grid-row N4 (their other rows match); targeted re-runs
  `iphone-n8.tap`, `iphone-x2.tap`, `android-x2d.tap`; `android-x4.tap` is empty because the app crashed (X4). Revision 1's
  rows (`InteropCharacterization.Rev1*.cs`, commit below): `iphone-r1.tap`, `ipad-r1.tap`, `android-r1.tap`;
  `ipad-r1-stuck.log` and `ipad-s2.png` record S2's first iPad attempt.

### 2.1 Rows

| Row | Measure | Predicted (cited) | Feeds |
|---|---|---|---|
| **N1 Lifecycle** | `ProtoNative` creating a `LifeProbe` in a stack, both registries: mount, an equal re-render, a keyed move in the stack, a move to another parent (a remount), removal | MAUI connects a handler when a view joins a connected parent; Reactor disconnects a removed top-most native (`ViewHandler.cs` 318–343) | XH1, XH3, OW |
| **N2 Held instance** | One app-held `LifeProbe` and one `WebView` shown, removed and shown again; the probe moved between two Reactor parents in one render; a `WebView` with `HandlerDisconnectPolicy.Manual` removed and shown again | A disconnected view gets a new handler and a new platform view when it is added again (`ViewExtensions.cs` 31–65 empties the tree) | XH3, OW |
| **N3 Measure** | (a) a hosted label whose text the app changes outside Reactor; (b) a `GraphicsView`, a `WebView` and an empty `ContentView` in a stack, a scroll view's stack and a star row | Reactor's direct layouts measure through MAUI's layout managers | XH9 |
| **N4 Cells** | A `CollectionView` of 80 items in a 400-unit grid row, each item a `ProtoNative` label; scrolled to the end and back; with and without `ReuseItemTrees` | `ReactorCell` remounts per item unless trees are reused (`ItemsHandlers.cs` 253–330) | XH6, XH7 |
| **N5 Logical tree** | A hosted label under a stack, a grid, a scroll view and a `ContentView`, both registries: its parents, `Window`, `IsLoaded`, an inherited `BindingContext`, a `DynamicResource` from the app's resources, an implicit style | Bridges are the logical parents of Controls views in direct layouts (spec 905 §2.11.1) | XH8, XH11 |
| **N6 Modifiers** | `ProtoNative(...).Margin(30, 10).Semantics(description).AutomationId(…).Opacity(0.5)`, both registries | `ControlDescriptor` applies the modifiers (`ControlDescriptor.cs` 141–154) | XH1, XH11 |
| **N7 Moved instance, covered** | N2's move, in a `ReactorPage` on a `NavigationPage`; then a page pushed over it and popped. Positive control: an unmoved probe beside it | — (the question the N2 move raised) | OW1, OW2 |
| **N8 Window page replaced** | A page with a probe and a sibling (plain MAUI; a `ReactorPage` on either registry) replaced as the window's page and shown again; then a child removed | MAUI disconnects a replaced page's handlers once it unloads (`Window.cs` 761–768) | RV4, RP2 |
| **V1 ReactorView sizing** | `ProtoReactorView` in a MAUI grid's `Auto` row, its Reactor content growing from 1 to 5 rows and shrinking to 2 | a `ContentView` measures its content | RV6 |
| **V2 ReactorView lifecycle** | `ProtoReactorView` on a pushed page: covered by a push, uncovered, popped; then removed from a plain layout and added back | MAUI disconnects a popped page (`NavigationPage.cs` 1048 for a removed page; the pop path likewise) | RV3–RV5, RP1 |
| **V3 Nesting** | Reactor → `ProtoNative` → `ProtoReactorView` → Reactor: does the inner tree see the outer tree's context and window? | separate roots share nothing | RV8 |
| **S1 Services** | A singleton, a scoped and a transient service resolved from `IPlatformApplication.Current.Services`, the application handler's, the window handler's and a view handler's `MauiContext.Services` | MAUI makes one scope per window (`MauiContextExtensions.cs` 47–60; `ApplicationExtensions.cs` (iOS) 113–131 passes it to `CreateWindow` in the activation state) | SV1–SV3 |
| **B1 Behavior attach** | A behavior added in `.Set` and one added once (in `ProtoNative`'s factory): counts after three renders; what a plain `Behavior` and a `PlatformBehavior` see when Reactor removes the view; both registries | `.Set` runs after every mount and update (`Modifiers.cs` 404–409); a `Behavior` detaches only when removed from `Behaviors` (`Behavior.cs` 26–35); a `PlatformBehavior` attaches at `Loaded`, detaches at `Unloaded` (`PlatformBehavior.cs` 43–117) | BH1, BH3, BH6, OM |
| **B1b Behaviors in cells** | B1's behaviors on `ProtoNative` labels in N4's list, both modes | — | BH7 |
| **B2 IconTintColorBehavior** | On a Reactor `Image`, added once: the platform tint; after Reactor changes the source; after the behavior's color changes | — | BH5 |
| **B3 TextValidationBehavior** | DeveloperBalance's `InvalidStyle` on a controlled Reactor `Entry`, with and without a declared `TextColor`; baseline: the same on a plain `Entry` | — | BH8 |
| **B4 EventToCommandBehavior** | `EventName = Clicked` on a Reactor button | — | BH, §4.1 |
| **B5 StatusBarBehavior** | On the fixture's page: what it changes, what removing it restores | CA1416: iOS and Android only | §4.1 |
| **T1 Toast**, **T2 Snackbar** | Presentation (the overlay views), duration, a render while it shows; a Snackbar anchored to a Reactor label (direct and Controls), its events, its anchor unmounted while it shows | — | TS1–TS3 |
| **H1 HybridWebView** | Hosted by `ProtoNative`: the page's ready message, a .NET → JS → .NET echo, `EvaluateJavaScriptAsync`; removed, a send after removal, shown again | `HybridWebViewHandler.cs` 68 serves `_framework/hybridwebview.js` | HW1–HW5 |
| **W0 Build**, **W1 BlazorWebView** | What a BlazorWebView app needs to build. PointOfSale's shape through `ProtoNative`: a root component injecting a scoped and a singleton service; which scope they come from; `Parameters` replaced after start; removal; shown again | — | §3.5, §4.3 |
| **X1 Census** | By reflection: the controls the ports use, their base chain, content property, bindable properties by kind (declared below MAUI's base views), two-way defaults, `{P}`/`{P}Changed` pairs, events | — | WG |
| **X2 Syncfusion** | `SfSegmentedControl` (`SelectedIndex` written from code; when `SelectionChanged` is raised), `SfTextInputLayout` with an `Entry` as its content and wrapped in a `ContentView`, `SfShimmer`, `SfCircularChart` (data replaced); both registries | — | WG6, WG7a, WG11 |
| **X3 SkiaSharp** | `SKCanvasView` with and without a height: `PaintSurface` at mount, on `InvalidateSurface`, after Reactor changes its height | — | XH9, WG |
| **X4 Maps** | A `Map` with a pin: handler, platform view, `MoveToRegion`, removal | Android needs a Google Maps key | §3.5 |
| **L1 Hot reload** | `MetadataUpdater.IsSupported`, `DOTNET_MODIFIABLE_ASSEMBLIES`, Reactor.Maui's `MetadataUpdateHandler`, and a simulated edit (a static the render reads, then `HotReload.UpdateApplication`) | `ReactorRoot.RerenderAll` (`ReactorRoot.cs` 238–244) | §6 |
| **N9 App-owned (rev 1)** | A **non-releasing** host (the prototype registry skips the release of app-owned objects, OW3's leaf rule): (a) the view's own removal, positive control a Reactor-owned sibling; (b) its Reactor ancestor removed, without and with `HandlerDisconnectPolicy.Manual`, then re-hosted in a new parent of the same root; (c) its `ReactorPage` popped, without and with `Manual`, then re-hosted in another root; both registries | MAUI's `DisconnectHandlers` recurses through `IVisualTreeElement` children and stops at a `Manual` view (`ViewExtensions.cs` 31–65) | OW3 |
| **N10 Cross-root (rev 1)** | An app-owned view (non-releasing host) moved from the fixture's root to a nested root (a prototype `ReactorView` inside it), the new root rendered first, then the old; and the other order; both registries | — | OW1 |
| **S2 Two windows (rev 1)** | A second window: each window's scope, the provider object's stability, a prototype `ReactorView` moved between windows, the second window closed (the order of `Destroying`, the view's handler and the scope's disposal) | `Window.cs` 572–593: `Destroying`, `OnDestroying`, the handler's disconnect, then `DisposeWindowScope` (not on Android) | SV5, SV6 |
| **B6 Late behavior (rev 1)** | A plain and a platform behavior added to a hosted label that is already loaded, with and without another `Loaded` subscriber; then the label removed | MAUI raises a late `Loaded` subscriber at once (`VisualElement.cs` 2447–2471) | BH4 |
| **X2b Clean write (rev 1)** | A fresh `SfSegmentedControl` with nothing set at creation: `ItemsSource` and `SelectedIndex = 2` in one turn at its first non-null `Parent`, at its first handler, and at the first `Parent` with the selection first | — | WG6, WG11 |
| **T2b Snackbar anchor (rev 1)** | 10 s Snackbars anchored to a Reactor label: the anchor intact (the control), and the anchor unmounted at 1 s; both read at 2.5 s; both registries | — | TS3 |

### 2.2 Results

§2.2.1–2.2.8 give the iPhone and iPad results; §2.2.9 gives Android's where they differ, and Mac Catalyst's status; §2.2.10 revision 1's rows.

#### 2.2.1 MAUI views under Reactor (N1–N6)

**N1.** Identical on the iPhone and iPad, both registries:

| Step | MAUI's events on the hosted view |
|---|---|
| mount | `Parent` (Controls: the `VerticalStackLayout`; direct: a `ReactorBridge`), `HandlerChanging`, `HandlerChanged`, `Loaded`. Parent chain to the `Window` on both registries; the handler's `MauiContext.Services` is the window's (S1) |
| an equal re-render | nothing; **the update ran once (at mount) and not again**: the element held the same closures, so `ProtoNative`'s record compared equal (`Delegate.Equals` compares target and method) and the engine skipped it |
| a keyed move inside the stack | nothing: no `Unloaded`, no `Loaded`, the same handler |
| a move to another parent | a remount: a new instance from the factory; the old one disconnected, then `Unloaded` |
| removal | disconnected, then `Unloaded` (Controls) or `Parent` null, disconnected, `Unloaded` (direct) |

**N2.** iPhone and iPad, both registries:
- **Shown again after removal, the same instances:** new handlers and new platform views; the `WebView` loaded its page
  again (`Navigated` 2). Reactor disconnected them at removal, so everything native was rebuilt.
- **Moved between two Reactor parents in one render:** no error; `Parent` null, `Unloaded`, the new `Parent`, `Loaded`;
  the same handler; the platform view under the new parent's. It looks healthy. N7 shows it isn't.
- **`HandlerDisconnectPolicy.Manual`:** still connected after removal; shown again, the same platform view and no reload.

**N3.**
- (a) A hosted label's text changed by the app outside Reactor: the label below moved (83 → 133 on the iPhone), on both
  registries. MAUI's measure invalidation propagates through Reactor's layouts, direct ones included.
- (b) Views without an intrinsic height **collapse in a stack**: a `GraphicsView` and an empty `ContentView` are 0 high
  in a stack and in a scroll view's stack; a `WebView` is 44 (iPhone, iPad); all three fill a star row (402 × 389 on the
  iPhone). Both registries alike.

**N4** (in a 400-unit grid row; in a stack, MAUI measures the list unconstrained and the platform realizes every item:
the first runs created all 80):

| | iPhone | iPad |
|---|---|---|
| fresh trees: created / disconnected after the scroll down and back | 114 / 65 | 114 / 64 |
| reused trees: created / updates / disconnected | 50 / 121 / 0 | 47 / 121 / 0 |
| at unmount | every created view disconnected | the same |

So with `ReuseItemTrees` a hosted view is created once per platform cell and updated per item; without it, once per
item shown.

**N5.** Every hosted view, both registries: the parent chain reaches the `Window` (direct: `ReactorBridge` …
`DirectViewHost`), `Window` set, loaded, the page's `BindingContext` inherited, the app's `DynamicResource` resolved,
an implicit style applied. Third-party controls that rely on `Window`, resources or implicit styles work under direct
layouts.

**N6.** Both registries: the margin offset 30 and the gap 10, `AutomationId` kept, the semantic description on the
platform's accessibility label, opacity 0.5.

#### 2.2.2 The release of a re-mounted native (N7, N8)

**N7.** iPhone and iPad, both registries, identical:

| Step | Moved probe | Unmoved probe (positive control) |
|---|---|---|
| moved in one render | `Parent` null, `Unloaded`, new `Parent`, `Loaded`; handler kept | — |
| a page pushed over the `ReactorPage` | `Unloaded`, **then disconnected** (`HandlerChanging(#25→null)`) | `Unloaded`; still connected |
| the page popped | still disconnected: a mounted view without a handler | `Loaded`; connected |

**Cause** (by the code; the event order confirms it). The engine releases a removed node's top-most native after the
pass (`ReactorRoot.ReleaseRemoved`, 1071–1092, whose comment states the invariant "the engine never reuses an unmounted
node's native, so the release is final"). In the same pass the new node mounted the same object, so at release time it
is loaded again, and `RemovedViews.Release` defers the disconnect to its next `Unloaded` (`ViewHandler.cs` 325–340). That
`Unloaded` comes whenever the live view is next covered. The invariant is already breakable today: a public
`ControlDescriptor` whose `create` returns a cached view does it. A retained `XamlHost` makes it routine. OW
fixes it.

**N8.** iPhone and iPad:

| Host | Replaced as the window's page | Shown again | A child removed afterwards |
|---|---|---|---|
| plain MAUI page | disconnected | reconnected; the sibling on screen | fine |
| `ReactorPage`, Controls registry | disconnected | reconnected; on screen | fine |
| `ReactorPage`, direct registry | disconnected | **not reconnected**: the probe got `Unloaded`, no handler; the sibling not on screen | **`InvalidOperationException: MauiContext should have been set on parent`** from `LayoutHandler.Remove` (`DirectLayout.Notify`, `DirectLayouts.cs` 142), thrown out of `ReactorPage.Render` |

On the iPhone and iPad, a direct-registry tree whose page MAUI disconnected and reconnects is broken (Android reconnects
it, §2.2.9). This is a **pre-existing renderer bug**,
not 4f's, found here because a `ReactorView` in a XAML app meets page replacement routinely. Its cause isn't
established: MAUI's disconnect walk reaches the direct views (the tree's `DirectLabel` was disconnected too, a re-run
of N8 that read it, `runs/iphone-n8.tap`), and on reconnect nothing below the page's `DirectViewHost` gets a handler
again. Decision Q1: step 0 finds the cause and 4f-1 fixes it (RP2); RV4 and RP1 also keep Reactor's hosts off that path,
since a host whose handler MAUI disconnects unmounts its tree and remounts fresh when reconnected.

#### 2.2.3 Reactor inside MAUI (V1–V3)

**V1.** iPhone and iPad: the label below the Reactor view in the `Auto` row moved with the content (iPhone: 99 → 183 →
120 for 1, 5 and 2 rows). The view had a dispatcher in its constructor and rendered before it had a handler (its log:
`ctor: Dispatcher, Handler null`, then `Handler set`, `Loaded`).

**V2.** iPhone and iPad:

| Step | The Reactor view | Its tree |
|---|---|---|
| pushed | `Handler set`, `Loaded` | effect ran |
| covered by another push | `Unloaded`; **handler kept** | — |
| uncovered | `Loaded` | — |
| popped | **`Handler null`**, `Unloaded`; the page's handler null too | **effect not cleaned up** |
| explicit `Unmount()` | — | cleaned up |
| removed from a plain layout | `Unloaded`; **handler kept** | — |
| added back | `Loaded` | — |

So `Unloaded` alone never means "done" (WinUI's issue #344 for the same reason); MAUI's disconnect does: a popped page
(V2) and a replaced window page (N8). A view removed from a layout is neither: MAUI keeps its handler.

**V3.** Both registries: the inner tree read the context's default (`'default'`, not the outer `'outer 0'`) and no window;
its own state survived the outer re-render (`state 1` after a tap and an outer render). A separate root inherits nothing.

#### 2.2.4 Services (S1)

iPhone and iPad, identical:

| Provider | Singleton | Scoped (two reads) | Transient | Same object as |
|---|---|---|---|---|
| `IPlatformApplication.Current.Services` | 1 | 2 / 2 | 3 | — |
| `Application.Handler.MauiContext.Services` | 1 | 2 / 2 | 4 | the app's |
| `Window.Handler.MauiContext.Services` | 1 | **5 / 5** | 6 | not the app's |
| a view's `Handler.MauiContext.Services` | 1 | 5 / 5 | 7 | the window's |

- The window's scope is the one a view sees; the root provider resolves a scoped service **silently** as a root-wide
  instance (2), with no scope validation.
- A `Window` before it opens has no handler, so a tree rendered in `ReactorWindow`'s constructor can't reach the window's
  scope that way. MAUI hands the scope to `Application.CreateWindow` as `activationState.Context` (cited above).
- BlazorWebView makes its own scope (W1): its component's scoped service is neither 2 nor 5.

#### 2.2.5 Behaviors (B1–B5)

**B1.** Both registries, identical (iPhone, iPad):
- **`.Set` adds a behavior per render:** 4 after a mount and three renders. On the direct registry `.Set` makes the label
  a Controls view (`Configure` is in `NeedsControls`, `ViewElement.cs` 230).
- **Added once:** 1 plain behavior, 1 platform behavior after three renders.
- **Reactor removes the view:** the `PlatformBehavior` detaches (at `Unloaded`); the plain `Behavior` **never** detaches:
  anything it subscribed in `OnAttachedTo` stays subscribed.

**B1b.** Behaviors on hosted labels in N4's list (iPhone, iPad):

| | Attached | Platform-attached | Platform-detached while scrolling | Plain-detached, ever |
|---|---|---|---|---|
| fresh trees | 58 | 58 | 14 (the retired cells' views) | 0 |
| reused trees | 44 | 44 | 0 | 0 |

A reused cell's view keeps its behaviors across items and loads only once.

**B2.** iPhone and iPad: the tint applied (`UIImageView` tint red, template rendering); Reactor changing the image's
source kept it; the behavior's `TintColor` changed to blue applied blue.

**B3.** iPhone and iPad:

| Variant | Typed `zz` | An unrelated render | Typed `#fff` |
|---|---|---|---|
| plain MAUI `Entry` (baseline) | invalid; `Style` = the invalid style; red | — | valid; **`Style` stays the invalid style; red** |
| Reactor `Entry` | the same as the baseline | unchanged | the same as the baseline |
| Reactor `Entry` with `.TextColor(green)` | invalid; `Style` = the invalid style; **green** | green | valid; green |

- Reactor doesn't disturb the behavior: no render clears its `Style`.
- The toolkit doesn't restore the style when the text becomes valid without a `ValidStyle` (the baseline does the same).
- **A declared color beats the behavior's style**: Reactor writes `TextColor` as a local value, which a style can't
  override. A port that keeps `InvalidStyle` must leave those properties undeclared, or show validity from state (§4.1).

**B4.** One tap: Reactor's `onClick` ran once and the behavior's command once.

**B5.** iOS: a `StatusBarView` with the color appeared; removing the behavior **left it**. CA1416 marks the behavior iOS
and Android only.

#### 2.2.6 Alerts (T1, T2)

- **T1.** iPhone and iPad: `Show` returned in about 10 ms; an `AlertView` overlay at the top, gone after 4 s; a Reactor
  render while a long toast showed changed nothing.
- **T2.** iPhone and iPad, both registries: a Snackbar anchored to a Reactor label (a Controls `Label` or a direct
  `DirectLabel`): `Shown`, then `Dismissed` after its 3 s; its overlay near the anchor (anchor at y 279, overlay at 214
  on the iPhone). The anchor unmounted while the Snackbar showed: `Dismissed`, no error, no unhandled exception.
  **Corrected in revision 1:** that `Dismissed` was the expiry: the fixture waited 4.5 s on a 4 s Snackbar. T2b measures
  before expiry: the Snackbar stays (§2.2.10).

#### 2.2.7 Web views (H1, W0, W1)

**H1.** iPhone and iPad: ready after 1.1 s (iPhone) and 2.6 s (iPad); the echo arrived; `EvaluateJavaScriptAsync("add(2,
3)")` returned `5`. Removed: handler null, and `SendRawMessage` afterwards **raised nothing** (the message is dropped
silently). Shown again: the page loaded again from scratch (`ready`).

**W0.** `Microsoft.AspNetCore.Components.WebView.Maui`'s build targets depend on the static web assets SDK
(`StaticWebAssetsPrepareForRun`, MSB4057 without it), which a Razor SDK project has and a plain MAUI project doesn't.
`blazor.webview.js` is a static web asset of `Microsoft.AspNetCore.Components.WebView` and lands under `wwwroot/_framework`,
so `HostPage` must be under `wwwroot`. Reactor needs nothing; the app is a Razor SDK project, as MAUI's Blazor template is.

**W1.** iPhone and iPad (PointOfSale's shape: `HostPage`, one `RootComponent` with a selector, a component type and
parameters):
- rendered after 0.6 s (iPhone); `BlazorWebViewInitialized` once;
- the component's **scoped service came from the web view's own scope** (8; the window's is 5), its singleton the app's
  (1);
- `RootComponent.Parameters` replaced after start: no error, **no effect** until the web view starts again;
- removed: the component disposed;
- shown again (the same instance): initialized again with the new parameters (`'two'`), a new scope (9).

#### 2.2.8 Third-party controls (X1–X4)

**X1** (one run; the API doesn't vary by platform):

| Control | Base | Content property | Bindable (kinds) | Two-way defaults | `{P}`/`{P}Changed` pairs | Events |
|---|---|---|---|---|---|---|
| `SfSegmentedControl` | `SfView` < `View` | — | 20 (9 values, 4 colors/brushes, 3 structs, a template) | **none** | **none** (`SelectedIndex` changes are `SelectionChanged`) | `SelectionChanged`, `Tapped` |
| `SfTextInputLayout` | `SfContentView` < `SfView` < `View` | `Content` | 31 (21 values, **3 view slots**: `Content`, `LeadingView`, `TrailingView`) | `ShowHelperText` | none | `PasswordVisibilityToggled` |
| `SfShimmer` | `SfContentView` | `Content` | 11 (2 view slots: `Content`, `CustomView`) | none | none | — |
| `SfCircularChart` | `ChartBase` < `View` | `Series` | 6 (`Series` a collection of non-view `Element`s) | none | none | — |
| `SfCartesianChart` | `ChartBase` | `Series` | 14 (3 collections) | none | none | 12 (zoom, selection, taps) |
| `DoughnutSeries` | `PieSeries` < … < `Element` (not a view) | — | 34 (2 templates, a view slot) | `ExplodeIndex`, `IsVisible` | none | — |
| `SKCanvasView` | `View` | — | 2 values | none | none | `PaintSurface`, `Touch` |
| `Map` | `View` | — | 12 (`ItemsSource`, `ItemTemplate`, `ItemTemplateSelector`) | none | none | `MapClicked`, … |
| `HybridWebView` | `View` | — | 2 values | none | none | `RawMessageReceived`, `WebViewInitializ…` |
| `BlazorWebView` | `View` | — | 1 (`HostPage` and `RootComponents` are CLR-only) | none | none | `BlazorWebViewInitializ…`, `UrlLoading` |
| `AvatarView` | `Border` | `Content` | 23 | none | none | — |
| `DrawingView` | `View` | — | 10 (4 commands) | `Lines` | none | 4 |
| `Expander` | `ContentView` | `Content` | 6 (`Content`, `Header` as `IView`) | none | none | `ExpandedChanged` (pairs with `IsExpanded`, not by name) |

What it establishes for a generator: **WinUI's `{P}` + `{P}Changed` auto-pairing (spec 058 Q3) finds none of these
controls' controlled values**, and MAUI's two-way default marks only three, none of them the value a port controls.
Controlled values need explicit annotations (WG5). Content is a mix of `View` slots, non-view element collections
(`Series`) and templates. Many settable members are CLR-only (`HostPage`, `RootComponents`), so a generator can't rely on
bindable properties alone (WG3).

**X2.** iPhone and iPad, both registries, identical:
- all four mounted and sized (the segmented control 46 high, the layouts 78 and 90, the shimmer 40, the chart 160);
- `SelectedIndex = 2` from code raised `SelectionChanged(2)` **inside the write** (echo suppression by a write scope
  works); the initial `SelectedIndex = 0`, set before the handler was subscribed, raised `SelectionChanged(0)` **later,
  outside any write**, after the control had loaded (handler connected, `IsLoaded` true; `runs/iphone-x2.tap`): a
  spurious change a controlled entry would report as input (WG6);
- `SfTextInputLayout.Text` followed an `Entry` that is its content (`'typed'`), and **didn't follow one wrapped in a
  `ContentView`** (`''`): a content slot must hold the input view itself, so a direct `Entry`, which a Controls slot wraps
  in a `DirectViewHost`, breaks it (WG7);
- the shimmer turned off and the chart's data replaced without errors.

**X3.** Both registries, iPhone and iPad: with a height, `PaintSurface` at mount (1206 × 300 pixels), on
`InvalidateSurface`, and after Reactor changed the height (1206 × 450). **Without a height it measured 0 and never
painted** (N3's collapse).

**X4.** iOS: `MapHandler` over `MauiMKMapView`, 402 × 240, `MoveToRegion` centred on the pin, disconnected at removal.

**L1.** iPhone and iPad, Debug: `MetadataUpdater.IsSupported` true, `DOTNET_MODIFIABLE_ASSEMBLIES=debug`, Reactor.Maui's
handler is `Microsoft.UI.Reactor.Hosting.HotReload` (Controls has none), and `UpdateApplication` re-rendered a live root
with the edited value. The runtime path works on the simulators; an IDE's edit is 4g's (spec 902 row 138).

#### 2.2.9 Android, and Mac Catalyst

**Android** (`runs/android1.tap`, `android-x2d.tap`; `emulator-5560`, Android 17). Everything in §2.2.1–2.2.8 holds on
Android except:

| Row | Android |
|---|---|
| N1 | the same events. The view's `MauiContext` and its `Services` are **different objects** from the window's (Android's MAUI makes a context per navigation root), yet resolve the window's scope (S1) |
| N2, N7 | **the move alone breaks it.** Android raises `Unloaded`, `Loaded`, `Unloaded`, `Loaded` while the view changes parents, so the disconnect `ReleaseRemoved` deferred to the next `Unloaded` runs **during the move**: the moved view ends the render mounted and disconnected, on both registries, with no cover (N7's cover then changes nothing). In N2 Reactor's next removal of it threw `InvalidOperationException: MauiContext should have been set on parent` (`LayoutHandler.Remove`) as an **unhandled render error**, on both registries |
| N3 | the same collapse: 411 × 0 in stacks, a `WebView` 43 high, 411 × 421 in a star row |
| N4 | fresh trees: 136 created, 55 disconnected while scrolling; reused trees: 81 created (RecyclerView keeps creating holders for its caches), 136 updates, none disconnected until the unmount |
| N6 | the reader returns `ContentDescription`, which MAUI fills from the `AutomationId` on Android: not an instrument for the semantic description there (spec 905's `Semantics_Readback` reads it through the accessibility tree) |
| N8 | **the direct registry reconnects** (the sibling back on screen) and a later removal works: N8's bug is Apple-only |
| S1 | the same scopes (window 5 ≠ root 2). Read from a Reactor **effect**, a view had **no handler yet** (its provider read as null); read after `Loaded`, its provider resolves the window's scope though it is a different object |
| B1b | a `PlatformBehavior` in recycled cells **detaches and attaches again as RecyclerView detaches views**, with reused trees too (51 attaches and 31 detaches for 41 views); iOS never did. Plain behaviors still never detach |
| B2 | a `PorterDuffColorFilter` on the `ImageView` at each step (the color isn't readable through it) |
| B5 | `Window.StatusBarColor` read 0 before and after: Android 15+'s edge-to-edge ignores it, so the behavior shows nothing there |
| T1 | a system toast, outside the app's views (none found in the decor view); `Show` returned in 4 ms |
| T2 | a Material `SnackbarLayout` in the decor view; the same events; the anchor unmounted while shown: no error (and, as on Apple, the `Dismissed` was its expiry, T2b) |
| H1, W1 | ready in 85 ms, rendered in 155 ms; otherwise identical (the web view's own scope 7, then 8) |
| X2 | **`SfSegmentedControl.ItemsSource` set before the control has a parent throws `NullReferenceException`** (`SegmentViewHelper.GetEffectiveFlowDirection`, from `OnItemsSourceChanged`). The value is stored anyway and the control shows its segments once attached, but the exception escaped `ProtoNative`'s factory as a render error and **nothing in the tree mounted** (the first run's timeout). Set inside a `try`, the rest of X2 matched iOS (`SelectionChanged(2)` inside the write; the text layout and the wrapped `Entry` as on iOS) |
| X4 | **the app crashed**: without a Google Maps API key the Maps fragment throws `RuntimeException: API key not found` on the main looper, where nothing can catch it. `UseMauiMaps` also logs it, caught, at startup |
| L1 | the same; `DOTNET_MODIFIABLE_ASSEMBLIES=Debug` |

**Mac Catalyst: not measured in revisions 0 and 1.** impl-4e's paired Mac Catalyst benchmarks held the Mac (one run
measures for about three hours), and a device-test app beside them would have disturbed their timings. Every row, with
S2's two windows, is 4f-1's step 0 (decision Q7).

#### 2.2.10 Revision 1's rows (N9, N10, S2, B6, X2b, T2b)

iPhone, iPad and Android; both registries where the row has both. `runs/{iphone,ipad,android}-r1.tap`.

**N9, a non-releasing host.** Identical on the three devices and both registries unless a cell says otherwise:

| Case | Without `Manual` | With `Manual` |
|---|---|---|
| (a) the view's own removal | **kept** (the positive control, a Reactor-owned sibling, disconnected) | — |
| (b) its Reactor ancestor removed | **disconnected** (`HandlerChanging(→null)`, `Unloaded`): the engine released the ancestor and MAUI's walk recursed into it | **kept**, `Unloaded`, its platform view detached |
| (b) then re-hosted in a new parent, same root | connected again under **a new handler** (rebuilt) | **the same handler**, `Loaded`, in the window |
| (c) its page popped | **disconnected** | **kept**; on the direct registry its platform view still under the detached page's `LayoutView`/`LayoutViewGroup` |
| (c) then re-hosted in another root | a new handler | iOS: **the same handler**; Android: **a new handler** (`HandlerChanging(#15→#17)`: MAUI made one for the other root's context) |

No case raised an error. So a host that skips its own release protects an app-owned view from its own removal only;
MAUI's recursive teardown of an ancestor or a page reaches it unless it is `Manual`, and `Manual` is enough to keep it
across both, re-hostable (OW3).

**N10, a cross-root move.** Both registries:

| Order | iPhone, iPad | Android |
|---|---|---|
| the old root rendered first, then the new | fine: `Parent` null, `Unloaded`, the new `Parent`, `Loaded`; the same handler, in the window | the same |
| **the new root first**, then the old | no error, but **the view ends in no window**: added to the new parent, then removed by the old parent's sync (`Parent` null, `Unloaded`) | the new root's render threw **`IllegalStateException: The specified child already has a parent`** (reported by the nested root); the old root's later removal threw `InvalidOperationException: MauiContext should have been set on parent`; the view ends disconnected |

The move is safe only when the old parent lets go first, which nothing in today's engine guarantees across roots or
parents (OW1).

**S2, two windows.** The iPhone shows one window (skipped). On the iPad simulator, `Application.OpenWindow` with multiple
scenes enabled (the interop build merges `Interop/MultiScene.plist`) **sent the app to the background**: the springboard
showed, and the run stalled at the row (`ipad-s2.png`, `ipad-r1-stuck.log`); the row now skips on the iPad unless
`REACTOR_IOP_IPAD_WINDOWS=1`. Android opens no second window here. Two windows are measured on the Mac in step 0, against
MAUI's order in `Window.cs` 572–593.

**B6, a behavior added to a loaded view.** iPhone, iPad and Android, with and without another `Loaded` subscriber:
the plain behavior's `OnAttachedTo` and **the platform behavior's `OnAttachedTo(view, platformView)` ran synchronously
inside `Behaviors.Add`**; nothing more in the next 600 ms; Reactor's removal detached the platform behavior (`Unloaded`)
and not the plain one.

**X2b, a clean first-parent write.** All three devices, all three variants: **no exception**; `SelectedIndex` 2 with
three segments, 46 high. The write at the first `Parent` ran before the handler connected (`handler null`), and the
write at the first handler after the parent was set. The selection's change event differs: **Android raised
`SelectionChanged(2)` inside the write; iOS raised it later, outside the write, after the control loaded** (`inWrite
False phase loaded`), in every variant. The order (items first or selection first) made no difference.

**T2b, a Snackbar before expiry.** Both registries, all three devices: with the anchor intact, at 2.5 s `IsShown` true,
one `Shown`, no `Dismissed` (the control); with the anchor unmounted at 1 s, **the same**: `IsShown` true, no
`Dismissed`, no error. On Apple the overlay was no longer beside the anchor (iPhone: y 765, against 214 beside an intact
anchor; iPad: 1281 against 184); Android's `SnackbarLayout` stayed in the decor view.

### 2.3 What the measurements establish

1. **Hosting a MAUI view works on both registries without bridging work** (N1, N5, N6, X2–X4): MAUI connects it,
   resources, bindings, styles and the window reach it, Reactor's modifiers apply. `XamlHost` is a small handler, not a
   bridge.
2. **The release of removed natives is unsafe once a native can be mounted again** (N7). On Apple platforms a moved view
   is disconnected at its next cover; on Android during the move itself, and Reactor's next removal of it throws. Every
   retained `XamlHost`, and any descriptor that returns a cached view, needs OW. A move across roots or parents also
   needs the old parent to let go first (N10).
3. **A disconnected view comes back rebuilt** (N2, H1, W1): its platform state (a page load, a web view's scripts, a
   Blazor component) is lost. An app-owned view survives only under `HandlerDisconnectPolicy.Manual`: skipping
   Reactor's own release isn't enough, because MAUI's teardown of an ancestor or a page recurses into it (N9, OW3).
4. **Views without intrinsic size collapse in stacks** (N3, X3): a documented rule with a diagnostic, not a layout change.
5. **Recycled cells call for updates, not remounts** (N4, B1b): reused trees create a hosted view once per platform cell.
6. **`Unloaded` never means done; MAUI's disconnect does** (V2, N8), except for a view removed from a layout, which is
   only unloaded.
7. **The window's scope is the right provider, and it isn't reachable at a host's first render** (S1): hosts must wait
   for it (SV3) and unmount before MAUI disposes it (SV6).
8. **Behaviors need an owner that attaches once and detaches** (B1): `.Set` can't, and MAUI detaches only platform
   behaviors.
9. **Third-party controls' shapes defeat name-based inference** (X1, X2): controlled values, content slots and
   collections need annotations, and a control may raise its change event outside any write (X2b: for Reactor's own
   write, on iOS).
10. **Third-party code fails in ways Reactor must contain** (X2, X4 on Android): a setter that throws before the control
    has a parent takes the whole tree down unless the error stays with its element, and a platform exception thrown on
    the main looper (Maps without a key) can't be caught at all.

## 3. 4f-1: `XamlHost`, the release of natives, `.OnMount`, `ReactorView`, `ReactorPage`, `UseService`

**Order (decisions Q1, Q7, Q8).** Step 0 has two parts, before any product code: every §2 row on Mac Catalyst, and the
root cause of N8. The first commit is OW (§3.2.2), failing-first: its device case (§3.6, `Release_CachedDescriptor`) and
its headless tests are committed red against today's engine, then made green. The rest follows in the order of §3.2.

### 3.1 API

```csharp
namespace Microsoft.UI.Reactor.Maui;

public static partial class Factories
{
    // WinUI's shape and name (src/Reactor/Elements/Dsl.cs 1158–1160): the factory runs once per mount; the updater runs after
    // creation and on every update of a differing element (XH4). typeKey: two hosts update in place only when they match.
    public static XamlHostElement XamlHost(Func<View> factory, Action<View>? updater = null, string? typeKey = null);

    // The app's own instance (R2): app-owned by definition (.Retain() implied, OW3, OW6). Compared by reference on every
    // render: a different instance unmounts the old one (releasing its claim) and hosts the new one (XH10).
    public static XamlHostElement XamlHost(View view, string? typeKey = null);

    // The typed overload (decision Q3): typed props compared by value, and a live context for events (XH5, XH6).
    public static XamlHostElement<TView, TProps> XamlHost<TView, TProps>(
        TProps props, Func<XamlHostContext<TProps>, TView> factory, Action<TView, TProps>? update = null, string? typeKey = null)
        where TView : View;
}

public abstract record XamlHostElementBase : ViewElement     // one handler, registered for the derived types (XH1)
{
    public string? TypeKey { get; init; }
    public bool Retain { get; init; }                         // .Retain() or the instance form: the app owns the view (XH3, OW3, OW6)
}
public sealed record XamlHostElement : XamlHostElementBase { /* Factory, Updater */ }
public sealed record XamlHostElement<TView, TProps> : XamlHostElementBase where TView : View { /* Props, Factory, Update */ }

public sealed class XamlHostContext<TProps>
{
    public TProps? Props { get; }          // the current owner's props, for synchronous use in a native event handler (XH5)
    public bool IsMounted { get; }
    public XamlHostTicket<TProps> Capture();                  // for work that runs later: valid only in the epoch it was taken (XH6)
    public ReactorView CreateReactorView(Element content);   // a nested tree inheriting context, window, services, boundaries (RV8)
    public void ReportError(Exception error);
}
public readonly struct XamlHostTicket<TProps>
{
    public bool TryGetProps(out TProps props);                // false once the element was unmounted, exited, rebound or its native replaced
}

public static partial class ViewElementExtensions
{
    public static T Retain<T>(this T element) where T : XamlHostElementBase;   // the factory returns a view the app keeps (XH3); mount-once

    // WinUI's mount-only hooks (src/Reactor/Elements/ElementExtensions.cs 2949–2986), on every view element (OM).
    public static T OnMount<T>(this T element, Action<View> action) where T : ViewElement;
    public static T OnMountAdd<T>(this T element, Action<View> action) where T : ViewElement;
    public static T OnUnmount<T>(this T element, Action<View> action) where T : ViewElement;
    public static T OnUnmountAdd<T>(this T element, Action<View> action) where T : ViewElement;
}
```

```csharp
namespace Microsoft.UI.Reactor.Maui.Hosting;

/// <summary>Reactor inside a XAML page or layout: WinUI's ReactorHostControl under MAUI's *View naming.</summary>
public class ReactorView : ContentView
{
    public ReactorView();                                                          // XAML: set ComponentType or ComponentFactory, and Props
    public ReactorView(Element root, ElementHandlerRegistry? registry = null, IServiceProvider? services = null);
    public static readonly BindableProperty PropsProperty;                         // object?; WinUI's Props (IPropsReceiver)
    public Type? ComponentType { get; set; }                                       // plain (as WinUI's), annotated: see §3.8.2 item 16
    public object? Props { get; set; }
    public Func<Component>? ComponentFactory { get; set; }                         // wins over ComponentType, as on WinUI
    public ElementHandlerRegistry? Registry { get; set; }
    public void Render(Element root);
    public void Mount(Component component);
    public void Mount(Func<RenderContext, Element> render);
    public void Unmount();                                                         // explicit: stays unmounted until Render or Mount (RV4)
    public event Action<Exception>? UnhandledException;
}

public class ReactorPage : ContentPage
{
    public ReactorPage(Element root, ElementHandlerRegistry? registry = null, IServiceProvider? services = null);   // services: new, optional
    // unchanged members; lifecycle changed by RP1 (decision Q2)
}

public class ReactorWindow : Window
{
    public ReactorWindow(Element root, ElementHandlerRegistry? registry = null);                           // unchanged
    public ReactorWindow(Element root, IActivationState? activationState, ElementHandlerRegistry? registry = null);   // new (SV2)
}
```

```csharp
// Shared core (Microsoft.UI.Reactor.Core.dll), namespace Microsoft.UI.Reactor.Core: additive (decision Q6).
public sealed class ServiceScope                                    // what a host provides: a provider with a stable identity (SV1)
{
    public ServiceScope(IServiceProvider provider, string? name = null);
    public IServiceProvider Provider { get; }
}
public static class ReactorServices
{
    public static readonly Context<ServiceScope?> Scope;            // provided by hosts; null: no scope yet (SV3)
    public static ServiceScope? Default { get; set; }               // an explicit process-wide fallback the app opts into (SV4)
}
public static class ServiceHooks
{
    public static T UseService<T>(this RenderContext context) where T : notnull;    // throws if no scope or not registered (SV1, SV3)
    public static T? UseOptionalService<T>(this RenderContext context);            // default if not registered; throws if no scope
}
// On the core's ReactorComponent beside UseState, so WinUI's and MAUI's components both have them (SV7):
//   protected T UseService<T>() where T : notnull;   protected T? UseOptionalService<T>();
```

**Ports, mapped:**

| Port pattern | Reactor |
|---|---|
| PointOfSale's signature page (`SignaturePage.xaml` 22–26) | `XamlHost(() => new BlazorWebView { HostPage = "wwwroot/index.html", RootComponents = { new RootComponent { Selector = "#app", ComponentType = typeof(Main) } } }).Grid(1, 0)` with `builder.Services.AddMauiBlazorWebView()`; Clear and Done reach the component through a singleton both sides get (`UseService<SignatureService>()`, `[Inject]`) instead of `WeakReferenceMessenger` |
| PointOfSale's `ChartView : SKCanvasView` | `XamlHost(new ChartProps(data), ctx => new ChartView(), (v, p) => { v.Data = p.Data; v.InvalidateSurface(); }).Height(200)` |
| DeveloperBalance's `SfSegmentedControl` (4f-1, until 4f-3's wrapper) | `XamlHost(new SegmentProps(index, onChange), ctx => { var s = new SfSegmentedControl(); s.SelectionChanged += (_, e) => ctx.Props?.OnChange(e.NewIndex); return s; }, (s, p) => …)` with the items written once the control has a parent (X2b; §3.5) |
| A view the app keeps (a `BlazorWebView` reused across pages) | `XamlHost(app.SignatureView)` (the instance form; switching to another instance remounts) |
| A view model from the container | `var store = UseService<OrderStore>();` |

### 3.2 Rules

#### 3.2.1 XamlHost (XH)

- **XH1. A Controls view, both registries.** One built-in handler, registered with
  `RegisterForDerivedTypes<XamlHostElementBase, View>` on both registries; on the direct registry the hosted view is a
  Controls view in a direct layout, bridged like any Controls view ⟨N1, N5⟩.
- **XH2. Initialization order**, at mount: (1) the factory; (2) the updater, or `update(view, props)`; (3) the element's
  modifiers (so a declared modifier wins over a property the updater wrote); (4) `.OnMount` actions; (5) Reactor's event
  wiring (`XamlHostContext` live); (6) the engine inserts the view into its parent; (7) an app-owned view's OW6 claim is
  taken (OW3). On update: (2), then (3). This is `ControlDescriptor`'s order (entries, modifiers, events) with OM between,
  and WinUI's (`OnMountAction` runs inside the modifiers' application, `Reconciler.Modifiers.cs` 843–856). A factory or
  updater that needs the view to have a parent (X2) does that work in a handler of the view's own `ParentChanged`, through
  a ticket (XH6); 4f-3's descriptors do it with WG11.
- **XH3. Ownership.** The factory form without `.Retain()`: Reactor owns the view; the factory runs once per mount, and
  at unmount the view is released (its handlers disconnected) under OW. The factory form with `.Retain()`, and the
  instance form `XamlHost(view)`: the app owns it; Reactor never disconnects it, and OW3 and OW6 keep MAUI's own teardown
  walks off it while Reactor hosts it. WinUI's `XamlHost` never releases its control (its
  unmount only detaches Reactor's state, `XamlInterop.cs` 135–145): MAUI's default differs because a MAUI view keeps
  platform resources and app-wide subscriptions until its handler is disconnected (spec 900 §5); `.Retain()` is WinUI's
  behavior, opted into.
- **XH4. The untyped updater** runs after creation and on every render, WinUI's semantics (amended by PR #28's review,
  H4: a closure over `this`, such as a component's `Props`, compares equal from render to render while what it reads
  changes, so element equality can't decide). **The typed `update`** runs after creation and whenever `props` changes by
  `EqualityComparer<TProps>.Default`, and not for equal props.
- **XH5. Synchronous events read the current owner.** A native event handler wired in the factory reads
  `XamlHostContext.Props` while it runs: the props of the element that owns the native at that moment, `default` once it
  is unmounted or exiting (spec 900 §5's `context.Live`). The native shows the current owner's item, so a synchronous
  event belongs to it.
- **XH6. Deferred work is bound to its epoch** (blocker 1; spec 906 OW2). Work that runs after the event (a posted report,
  an `await`, a timer) takes a `Capture()` ticket in the handler and calls `TryGetProps` when it runs. The ticket records
  the node's ownership epoch (906 OW1: a rebind, a native change, retirement, unmount, exit start each increment it); if
  the epoch moved, `TryGetProps` returns false and the work is discarded: **delivered to neither the old item nor the new
  one**. Reactor's own deferred reports from hosted views (4f-2's HybridWebView events, 4f-3's generated events through
  `PostReport`) use the same rule. A fresh event raised after the rebind reaches the new item (the positive control).
- **XH7. Recycled cells.** In a reused cell tree the native stays and `update`/the updater run with the new item's values
  ⟨N4⟩; the epoch increments (XH6). Without reused trees each item mounts its own view ⟨N4⟩.
- **XH8. The logical tree is MAUI's** ⟨N5⟩: `Parent`, `Window`, `BindingContext`, resources and implicit styles reach the
  hosted view through Reactor's layouts and bridges. Reactor sets no `BindingContext`.
- **XH9. Size.** A view without an intrinsic size collapses in a stack ⟨N3, X3⟩; the docs say to size it or give it a
  filling slot, and a Debug-only diagnostic reports a visible hosted view without a size request whose first layout gave
  it 0 width or 0 height, once per call site.
- **XH10. Identity and remounts** (R2). The factory form is **mount-once**: the factory runs only at mount, so its result
  is never compared again, and a changed factory delegate changes nothing (as on WinUI). It is replaced only by a remount:
  a changed `TypeKey`, a changed element `Key`, or a different element type (`TView`, `TProps`). The **instance form**
  compares its `view` by reference on every render: a different instance (or a changed `TypeKey` or `Key`) unmounts the
  old instance under OW3 (detached, never released, its OW6 claim released) and hosts the new one, which takes its own
  claim.
- **XH11. Accessibility and refs.** `.Semantics`, `.AutomationId` and the inclusion modifiers apply to the hosted view
  ⟨N6⟩; `.Ref(ElementRef<TView>)` binds it (spec 904 §2.2), and a retained view's ref is released at unmount though the
  view lives on.
- **XH12. Errors stay with the element.** A throw from the factory, the updater, `update`, or a hosted control's setter
  during them is that element's render error: it goes to the error boundaries above it, else to the root's
  `UnhandledException` ⟨X2: without a boundary the whole Android tree stayed unmounted⟩. The docs put an `ErrorBoundary`
  around third-party content. A platform exception the control throws later on the main looper (Maps without a key ⟨X4⟩)
  is out of Reactor's reach; the docs name it.

#### 3.2.2 The release of natives (OW; the first commit, decision Q8)

The engine releases a removed node's top-most native after the pass (`ReactorRoot.ReleaseRemoved`, 1071–1092), on the
invariant "the engine never reuses an unmounted node's native". N7 shows the invariant is false whenever a handler returns
an object it returned before (a public `ControlDescriptor` whose `create` returns a cached view, or `XamlHost(...).Retain()`).
OW replaces the invariant with ownership by object, for every handler.

- **OW1. Identity by object.** The engine keeps, per native object, a `MountRecord` (the node that mounts it now and that
  node's epoch), in a table shared by every root, so a native that moves between roots is the same object ⟨N10⟩. Mounting
  an object that another live node mounts is a **move**: before the new node inserts it, the engine removes it from the
  old node's parent's native children (by object) and retires the old record, whichever root or parent the pass reaches
  first. Without this step, when the new parent is synchronized first, Android throws `IllegalStateException: The specified
  child already has a parent` (and the view ends disconnected), and iOS ends with the view in no window: the old parent's
  later sync removed it from under its new parent ⟨N10⟩. Synchronized in the other order, both platforms are fine.
  Positions, keys and handlers never decide ownership. If the table's cost shows in gate premise 7, the record moves onto
  the native (an attached property on a Controls view, a field on a `DirectView`), keyed the same way.
- **OW2. The exact retired mount, on both release paths.** A release names the `MountRecord` it retires and disconnects
  only if, when it runs, that record is still the object's latest and retired. This holds on the **immediate path** (the
  view isn't loaded at release time: `RemovedViews.Release` disconnects at once, `ViewHandler.cs` 342) and on the
  **deferred path** (the view is loaded: the disconnect waits for its next `Unloaded`, `ViewHandler.cs` 325–340), where the
  record is captured at deferral and checked again at `Unloaded`; a re-mount in between cancels it and the handler
  unsubscribes either way. ⟨N7: Apple reaches the deferred path at the next cover; Android during the move itself (its
  `Unloaded`/`Loaded` flicker); a move into a root that isn't in a window reaches the immediate path, §3.6⟩
- **OW3. Retained views: an ancestor-safe lifetime** (blocker 2). Reactor's release skipping a retained view protects it
  from its own removal only. N9 measured a non-releasing host (the prototype skips the release of app-owned views):

  | Teardown of a retained view | Without Manual | With `HandlerDisconnectPolicy.Manual` |
  |---|---|---|
  | its own removal (a leaf) | kept ⟨N9a⟩ | kept |
  | its Reactor ancestor removed (the engine releases the ancestor; MAUI's `DisconnectHandlers` recurses, `ViewExtensions.cs` 31–65) | **disconnected** ⟨N9b⟩ | kept; re-hosted in the same root with the same handler ⟨N9b⟩ |
  | its page popped (MAUI disconnects the page's tree) | **disconnected** ⟨N9c⟩ | kept; re-hosted in another root: the same handler on iOS, **a new handler on Android** (MAUI makes one for the other root's context) ⟨N9c⟩ |

  So the contract has two parts, kept apart in the rules and the tests:
  - **Leaf removal, re-parenting, replacement and remount** are Reactor's: the node's unmount detaches the view from its
    native parent (by object, before any ancestor's release) and never releases it; a move is OW1's; a replacement (the
    instance form given another instance, XH10) unmounts the old one under this rule and mounts the new one.
  - **Ancestor and page or window disconnection** are MAUI's walks. While Reactor hosts a retained view it holds an OW6
    claim on it, so its `HandlerDisconnectPolicy` is `Manual` (MAUI's walk then skips it and its subtree,
    `ViewExtensions.cs` 49–52), and at unmount it ends that claim; the app's policy comes back when the view's last claim
    ends (OW6). If the app set `Manual` itself, the snapshot holds `Manual` and it stays. A retained view whose ancestor Reactor removes is detached
    from that ancestor before the ancestor's release, so the walk can't reach it either way. (Without that detach its
    platform view can stay under the detached parent's, a `LayoutView` or `LayoutViewGroup` in N9c's direct case; the
    re-host moved it without an error on both platforms ⟨N9⟩, but nothing promises that.)
  - **Cross-context re-hosting** (another root under another navigation context) gave the view **a new handler on
    Android** even with `Manual`, and kept it on iOS ⟨N9c⟩: MAUI's, documented; the platform state the old handler held is
    rebuilt there.
- **OW4. `HandlerDisconnectPolicy.Manual` stays honored** for Reactor-owned views (Reactor never releases them). The drag
  lease (906 DD5) is an OW6 claim like a retained host's.
- **OW5. Ghosts.** A retained view mounted again while its old node plays an exit transition (spec 905 §3.4.5) moves: the
  exit ends at once (its cleanups run, without a release), then the new node mounts it. Reactor-owned views are never
  mounted twice, so their exits are unchanged.
- **OW6. One counted claim per view** (R1). Today 4e-1's drag lease (`DragSessions.Acquire`/`ReleaseLease`,
  `DragSessions.cs` 92–128) snapshots a view's policy, sets `Manual`, and restores the snapshot when its own count ends;
  a retained host doing the same on its own would let whichever ends first restore the policy under the other, and the
  lease's last end releases a view a release reached meanwhile, which would release an app-owned view. 4f-1 replaces both
  with one per-view record, `DisconnectClaims` (keyed by object, as OW1):
  - **Count and snapshot.** The first claim of any kind (a retained host, a drag source's session, a drop target's visit,
    and any later claimant) takes **the one snapshot** of the view's policy (whether it was set, and its value) and sets
    `Manual`; later claims only count. `Manual` holds while any claim lives.
  - **The last end** restores the snapshot (the app's value, or cleared if it was unset), then decides a held-back
    release: a release that reached the view while claimed (the lease's `Released`, or its node unmounted) is carried out
    **only if the view's `MountRecord` says Reactor owns it and is retired** (OW2); a view an app owns (the instance form,
    `.Retain()`) is **never released**, whichever claim ended last.
  - **Claim kinds** are recorded for diagnostics and tests, never for precedence: no claim can end another's.
  - **The refactor.** `DragSessions`' lease becomes two claim kinds on `DisconnectClaims`; its `Released` flag becomes the
    record's pending release; `RemovedViews.Release`'s note (`NoteRelease`) marks the record. 4e-1's headless lease tests
    (spec 906 §3.6, "The lease") and device `DragDrop_Lease` stay green unchanged, the evidence that the refactor kept
    DD5's behavior.

#### 3.2.3 Mount-only hooks (OM; approved, P3)

- **OM1. Once per native.** `.OnMount(action)` runs once per native at XH2's step 4 (after the modifiers, before the
  events are wired and before the view has a parent, as on WinUI), on every element type; a recycled cell's rebind doesn't
  run it again. `.OnUnmount(action)` runs once when the native leaves Reactor (unmount, a remount's old native, a retired
  cell, an exit's end), before the release. `OnMountAdd`/`OnUnmountAdd` compose, the existing action first (WinUI's order).
- **OM2. Both registries.** The action takes a `View` (WinUI's takes a `FrameworkElement`), so on the direct registry
  either modifier makes the element a Controls view, the `NeedsControls` rule `.Set` already follows ⟨B1⟩. (An
  `Action<IView>` overload beside it would make a lambda that uses only `IView` members ambiguous.)
- **OM3. Errors.** A throwing action is reported to the error boundaries above (`ReportError`), never into MAUI's
  callback; an unmount action's failure doesn't skip the release.

#### 3.2.4 ReactorView (RV; approved, P4)

- **RV1. Activation** (R4). Two forms, two rules:
  - **`new ReactorView(root, registry, services)`** has its whole configuration at construction. It activates when ready
    (SV3): at construction when given `services` or when `ReactorServices.Default` is set, else at its first handler
    connection.
  - **The parameterless (XAML) form** activates **only at its first handler connection**, never at construction and never
    in a property setter, whether or not `ReactorServices.Default` is set: XAML assigns `ComponentType`, `ComponentFactory`
    and `Props` after the constructor, in source order, and only a connected view has all of them. (A view XAML builds is
    connected when its page is, before it shows, so nothing renders earlier or later than a user can see.) At activation
    it reads `ComponentFactory` (which wins), else `ComponentType`, and `Props`; the component receives `Props` through
    `IPropsReceiver` **before its first render** (WinUI: `ReactorHostControl.cs` 747–748), so state initialized from props
    sees them. A parameterless view used from code activates the same way, or at `Render`/`Mount`.
  - Before activation the content is empty.
- **RV2. Changes after activation.** A new `ComponentFactory` or `ComponentType` remounts with the new component; a new
  `Props` re-renders the same component with them (its state kept); `Render(root)` and `Mount(...)` replace the root as
  `ReactorPage.Render` does.
- **RV3. `Unloaded` never unmounts** (WinUI #344, ⟨V2⟩): a covered page or a view moved between layouts keeps its tree
  and state.
- **RV4. Two kinds of end.** **Disconnect-triggered:** when MAUI disconnects the view's handler (a popped page ⟨V2⟩, a
  replaced window page ⟨N8⟩, an app's `DisconnectHandlers`), the tree unmounts unless the view's policy is `Manual`; if MAUI
  connects it again, the tree **remounts fresh** with the same root (like any MAUI view that comes back, its state is
  rebuilt ⟨N2⟩). **Explicit:** `Unmount()` runs every cleanup and the view **stays unmounted**, across reconnects, until a
  later `Render` or `Mount`.
- **RV5. Window teardown.** While connected, the view subscribes to its window's `Destroying` and unmounts there:
  MAUI raises `Destroying` before it disconnects the window and disposes the window's scope (`Window.cs` 572–593), and a
  tree's cleanups must run while its scope is alive (SV6).
- **RV6. Size and dispatcher.** It measures as a `ContentView` of its content ⟨V1⟩ and schedules on its own dispatcher.
- **RV7. Contexts.** It provides `MauiContexts.Window` (its window, re-provided when that changes), `MauiContexts.Page`
  (the nearest page ancestor) and `ReactorServices.Scope` (SV2).
- **RV8. Nested in Reactor.** A view made by `XamlHostContext.CreateReactorView` is a child root of the host's node
  (`HandlerContext.CreateChildRoot`, as list cells are): it inherits context, window, scope and error boundaries ⟨V3: a
  standalone root inherits none⟩. A standalone `ReactorView` that a XAML control declares inside a Reactor tree stays a
  separate root; the docs say so.
- **RV9. Errors** nothing catches raise `UnhandledException`.

#### 3.2.5 ReactorPage (RP; decision Q2)

- **RP1. The same lifecycle as RV**: activation when ready (RV1; with `services` or `ReactorServices.Default`, at
  construction, which is how the headless tests construct it), disconnect-triggered unmount and remount (RV4), explicit
  `Unmount()` permanent until `Render` (RV4), the window's `Destroying` (RV5). **Changed behavior**: today a `ReactorPage`
  renders in its constructor and unmounts only on `Unmount()`, so a popped page's effects never cleaned up (V2's shape).
  The CHANGELOG says so, and that a page that must keep its tree across a pop sets `HandlerDisconnectPolicy.Manual`.
- **RP2. N8.** The direct-registry page that MAUI disconnects and reconnects (N8, iPhone and iPad) remounts fresh under
  RP1. Step 0 still finds N8's root cause (decision Q1): if it is Reactor's (the bridges' reconnect path), 4f-1 fixes it,
  so a direct tree under any host (including `ReactorWindow`'s own pages) reconnects; if it is MAUI's, 4f-1 keeps RP1's
  remount as the workaround and the issue joins §9.

### 3.3 Both registries

`XamlHost` is a Controls view in every registry (XH1). `.OnMount`/`.OnUnmount` make an element a Controls view, as `.Set`
does (OM2). `ReactorView` and `ReactorPage` take a registry. Each device fixture in §3.6 runs on both.

### 3.4 Services (SV; blocker 3)

- **SV1. A scope with identity.** Hosts provide a `ServiceScope`: a provider and a stable identity, the object itself.
  `UseService<T>()` resolves once per component instance and memoizes the result with the `ServiceScope` it came from; it
  never compares resolved services. On MAUI a host's `ServiceScope` wraps **its window's** `Window.Handler.MauiContext.Services`,
  one object per window, never a view's (on Android a view's `MauiContext.Services` is a different object that resolves
  the same scope ⟨S1, §2.2.9⟩). The host creates the `ServiceScope` once per window it is connected to.
- **SV2. Where a scope comes from.**
  - `ReactorWindow(root, activationState)`: `activationState.Context.Services`, MAUI's window scope, which MAUI creates
    before `CreateWindow` and passes in (`ApplicationExtensions.cs` (iOS) 113–131; `MauiContextExtensions.cs` 47–60).
  - `ReactorWindow(root)`: its own handler's `MauiContext.Services`, at connection (MAUI connects the window right after
    `CreateWindow` returns, before anything shows).
  - `ReactorPage` and `ReactorView`: the `services` given to the constructor, else their window's provider when they connect.
- **SV3. Readiness.** A host with no scope yet is not ready and mounts nothing (RV1, RP1; `ReactorWindow(root)` defers its
  first mount to its connection). So no component ever renders before its scope exists, and nothing can capture a
  root-scoped instance in `UseState` or an effect. `UseService` in a tree that has no `ServiceScope` (a root created
  directly, or a provider explicitly given `null`) throws `InvalidOperationException` naming the host and the two fixes
  (pass the activation state or `services`, or set `ReactorServices.Default`). **There is no silent fallback** to
  `IPlatformApplication.Current.Services`.
- **SV4. An explicit fallback.** `ReactorServices.Default` is the app's choice of a process-wide scope (WinUI apps until 4g,
  tests, an app with one window that accepts root lifetimes). Hosts use it only when set, and a Debug diagnostic names it
  once per host. A tree that mounted with `Default` (or with given services) keeps that scope when its host first joins a
  window: only a move from one window's scope to another's switches it (SV5). So it mounts once (amended by PR #28's
  review). Every host decides readiness with one helper, `WindowScopes.Resolve`.
- **SV5. Provider changes remount.** A host moved to another window is disconnected and reconnected by MAUI (S2 measures
  it on the Mac in step 0), so RV4 remounts its tree under the new window's scope. Within a tree,
  `ReactorServices.Scope.Provide(scope, subtree)` with a **different** `ServiceScope` object keys the subtree by that
  identity, so the subtree remounts instead of re-rendering with instances captured from the old scope. The same object
  re-provided changes nothing.
- **SV6. Disposal.** A tree's cleanups run before its scope is disposed: `ReactorWindow` unmounts in `OnDestroying`, and
  `ReactorPage`/`ReactorView` at their window's `Destroying` (RV5), all before MAUI disposes the window scope
  (`Window.cs` 586–593). On Android MAUI keeps the window scope across `Activity` recreation (the same lines); a scope the
  app provides with `Provide` is the app's to dispose, after the subtree under it unmounts.
- **SV7. WinUI and the core.** `ServiceScope`, `ReactorServices` and the hooks are additive core types (decision Q6); the
  component shortcuts live on the core's `ReactorComponent` (where `UseState` is), so WinUI's `Component` has them without
  a change to `src/Reactor`. Until 4g gives WinUI's hosts a `Services` property, a WinUI app sets
  `ReactorServices.Default`. The API index is regenerated; both copies byte-identical.
- **SV8. No Blazor bridge.** A BlazorWebView's components get services from the web view's own scope ⟨W1⟩; state shared
  with them is a singleton or an app-owned scope.

### 3.5 The acceptance cases

1. **PointOfSale's signature page** through `XamlHost` (W1's shape plus `Ril.BlazorSignatureCanvas`, and a singleton
   shared with the Reactor page through `UseService`): the canvas draws, Clear clears it, Done reads its bytes, on all four
   devices. W0's build requirement documented.
2. **A Syncfusion control through `XamlHost`**: the segmented control's items and a non-zero selection written in one turn
   at its first `ParentChanged` (X2b: clean on Android and iOS, `SelectionChanged` raised inside the write), its
   `SelectionChanged` reaching the live props (XH5).
3. **A Map through `XamlHost`** on the iPhone, iPad and Mac (MapKit). **Android: PENDING-MANUAL** (decision Q5): without
   a Google Maps key the app crashes ⟨X4⟩; the Android map fixture skips without a key, and a person records it with one.

### 3.6 Tests, with the mutant each must catch

**Step 0** (decisions Q1, Q7), recorded in the as-built section before product code: every §2 row on Mac Catalyst
(with S2's two windows); N8's root cause. A Mac result that contradicts a rule stops the work for a revision.

**Headless** (`tests/Reactor.Maui.Engine.Tests` with its fake renderer; `tests/Reactor.Maui.Tests` for Controls objects;
every zero oracle has a positive control in the same test). The OW rows are committed first, red against today's engine.

| Test | Oracle | Mutants (each alone must turn it red) |
|---|---|---|
| OW1 move | the same object unmounted by node A and mounted by node B in one pass, **with A's parent synchronized before B's and after it**, and across two roots in both orders: released 0 times; afterwards in B's parent's native children and not A's; B's record current, A's retired | release every removed native (today); decide by key; skip the detach-first step (the fake parent rejects a child that has a parent, as Android does) |
| OW2 immediate | the object not loaded at release time, re-mounted by another node in the pass: not disconnected; positive control: removed for good, disconnected once | drop the record check on the immediate path only |
| OW2 deferred | release deferred to `Unloaded`, the object re-mounted, `Unloaded` raised (once, and Android's twice): not disconnected, the handler unsubscribed; positive control: a real removal then `Unloaded`: disconnected once | drop the record check on the deferred path only |
| OW3 leaf | a retained view unmounted: detached from its parent, never released, its policy restored; positive control: a Reactor-owned sibling released | release retained views |
| OW3 ancestor | a retained view whose ancestor is removed: detached from the ancestor **before** the ancestor's release; the recorded `DisconnectHandlers` walk from the ancestor doesn't reach it; positive control: a Reactor-owned child of the same ancestor is disconnected | detach after the release; don't set `Manual` |
| OW3 page | the recorded walk from the page (MAUI's pop) skips the retained view while hosted (`Manual`); after the host's unmount its policy is the app's again (`Automatic`, or `Manual` if the app had set it) | restore before the walk; overwrite the app's `Manual` |
| OW5 ghost | a retained view removed with an exit transition and mounted elsewhere before the exit ends: the exit's cleanups ran, no release, the view in the new parent only; a Reactor-owned view's exit unchanged (positive control) | keep the ghost's claim; release at the exit's end |
| XH2 order | the recorded order factory → update → modifiers → `OnMount` → events → insertion → policy, at mount; update → modifiers on update | modifiers before update; `OnMount` after insertion |
| XH4 update | the untyped updater at mount and on every render, including one whose closures compare equal (a component's updater reading `Props` through `this`); typed `update` only when props change | skip the untyped updater for an equal element; run the typed one unconditionally; compare props by reference |
| XH5 sync | a native event raised after an update reads the new props; after unmount and during an exit, `default` | capture props at the factory |
| **XH6 epochs** (blocker 1) | a ticket captured at epoch e; a rebind (e+1); the deferred work runs: `TryGetProps` false and **neither** the old item's nor the new item's callback runs; the same for unmount, exit start and a native change; **positive control:** an event raised after the rebind, its ticket captured at e+1, delivers to the new item | read the live element at delivery (delivers to the new item); read the element captured at raise (delivers to the old one) |
| XH10 identity (R2) | factory form: a type key, `Key`, `TView` or `TProps` change remounts; a factory delegate change and a factory that would now return another object change nothing (the factory isn't called again: counted); instance form: the same instance across renders, no remount; a different instance (by reference): the old one detached, not released, its claim gone and its policy back, the new one hosted with a claim | remount on a delegate change; call the factory again on update; compare instances by `Equals`; keep the old instance's claim |
| OW6 claims (R1) | **both orders**: (1) a retained host unmounts during an active drag from the view, then the drag ends; (2) the drag ends, then the host unmounts. In each: `Manual` while either claim lives; after the last, the snapshot restored (a view whose policy was unset: cleared; one the app set to `Automatic`: `Automatic`; one set to `Manual`: `Manual`); **the app-owned view never released** (the recorded release hook: zero calls on it, with a positive control: a Reactor-owned drag source removed mid-drag released once at the drag's end). A Reactor-owned view with two drag claims and a release in between: released once, at the last claim's end | restore at the first claim's end; snapshot per claim (the second snapshot reads `Manual`); release at the last end regardless of owner |
| XH12 errors | a throwing factory, updater and `update` inside an `ErrorBoundary`: the fallback shown, siblings outside mounted (positive control: no throw, the view mounts) | swallow; report outside the element's boundaries |
| OM1–OM3 | `OnMount` once per native across three renders and a rebind; `OnUnmount` once before the release, for a retired cell and an exit too; `Add` order; a throwing action reported, the release still runs | run per render; unmount after the release |
| RV1–RV2 (R4) | the parameterless form **with `ReactorServices.Default` set**, in both orders (`ComponentType` then `Props`, and `Props` then `ComponentType`): no render before the handler connects (the component's constructor and `Render` counted: zero, with a positive control at connection); at connection one activation, and a component whose `UseState` initial value comes from its props renders that value first (never the default); the element-constructor form with `Default` activates at construction (the contrast); `Props` changed later: one re-render, state kept; `ComponentType` changed later: a remount | activate at construction when `Default` is set; activate at the first setter; set `Props` after the first render; remount on a `Props` change |
| RV4 kinds | disconnect: unmounted (cleanups ran), reconnect remounts fresh; `Manual`: kept; explicit `Unmount()` then a reconnect: still unmounted; then `Render`: mounted | remount after an explicit `Unmount`; keep the tree across a disconnect |
| RV5, SV6 | a fake window's `Destroying`, then its scope's disposal: the tree's cleanups recorded before the disposal (each host) | unmount at disconnect only (after the disposal) |
| RP1 | as RV1–RV5 for `ReactorPage`; the existing headless `ReactorPage` tests pass with `services` given | keep the constructor render without a scope |
| SV1 memo | one resolution per component per `ServiceScope` across 10 renders (a counting provider) | resolve per render |
| SV3 readiness | a host without a scope mounts nothing; `UseService` under a root with no scope throws the named error; no resolution from the app's root provider ever happens (a provider that records every call: zero calls on it, with a positive control that the window's records the resolution) | fall back to the root provider |
| SV5 change | `Provide` with a different `ServiceScope`: the subtree remounted (a fresh `UseState`); the same object again: no remount | re-render in place; compare resolved services |
| SV7 compile | a linked-source component calling `UseService<T>()` compiles against `Reactor.Maui` and (Windows CI) `Reactor` | MAUI-only placement |
| Census | `XamlHost`, `.Retain`, `OnMount`, `OnUnmount` claimed in spec 904's census | drop a claim |

**Device** (`InteropFixtures.cs`, both registries; no assertion retries; every zero check with its positive control):

| Fixture | Devices | Oracle | Device mutant |
|---|---|---|---|
| **`Release_CachedDescriptor`** (decision Q8; red first) | all four | a public `ControlDescriptor` whose `create` returns one cached probe (the releasing shape that exists today): moved between parents in one render, then (Apple) its page covered and uncovered, then a later removal. Asserts **the moved handler is the same object** after the move, after the cover and after the pop (identity, not just non-null), Android's flicker included; the later removal raises no exception and disconnects it exactly once. A second case moves it into a nested root that isn't in a window (the immediate path) and back | today's engine (red: Apple at the cover, Android at the move); OW2's immediate-path check removed (the nested-root case red); OW2's deferred-path check removed (the cover case red) |
| `N8_Recovery` | iPhone, iPad (the bug's platforms), Android and Mac as controls | N8 with a `ReactorPage` on the direct registry: after the page returns, **the sibling's platform view is in the window with a non-empty frame**, a later removal of a child raises nothing (`UnhandledErrors` empty and no exception from `Render`), and the removed child is disconnected once | without step 0's fix or RP1's remount (red as N8) |
| `XamlHost_Lifecycle` | all four | N1's sequence: created once, updated per differing render, no events on an equal render or a keyed move, disconnected at removal | release on every render |
| `Retained_DragClaims` (R1) | iPhone, iPad, Android (real drags, spec 906's drivers); Mac PENDING-MANUAL (no drag driver, spec 906 §2) | a retained `XamlHost` that is a drag source: the host unmounted mid-drag then the drag dropped, and the drag dropped then the host unmounted: after each, the view's policy reads the app's original value, its handler is the same object, and it was never disconnected; re-hosting it works | restore at the first end; release at the last end |
| `XamlHost_Retained` | all four | N9 through `.Retain()`: a leaf removal, an ancestor removal and a page pop keep **the same handler**; re-hosted in the same root, the same handler and the platform view in the window; positive control a Reactor-owned sibling disconnected each time | don't set `Manual`; detach after the ancestor's release |
| `XamlHost_CrossRoot` | all four | N10 through `.Retain()`, both orders: no exception, the view under its new parent in the window, the same handler | skip OW1's detach-first step (red on Android) |
| `XamlHost_Cells` | all four | N4 with the typed overload: reused trees create ≤ the platform's cells; **a ticket captured before a rebind delivers nothing to either item; an event after it reaches the new item** | read the live element at delivery |
| `XamlHost_Libraries` | all four (Android's map PENDING-MANUAL) | §3.5 | — |
| `OnMount_Behaviors` | all four | B1 through `.OnMount`/`.OnUnmount`: one behavior after three renders; the plain behavior detached by `OnUnmount` | `.Set` semantics |
| `ReactorView_Lifecycle`, `ReactorPage_Lifecycle` | all four | V2 through each host: cover keeps, pop unmounts (cleanup ran) and a re-push remounts fresh, removal from a layout keeps, `Manual` keeps, an explicit `Unmount` survives a reconnect | unmount at `Unloaded`; remount after an explicit `Unmount` |
| `ReactorView_Sizing`, `ReactorView_Nested` | all four | V1; V3 through `CreateReactorView` (context, window and scope read) | standalone child root |
| `Services_Scope` | all four | S1 through `UseService` in each host: the window's scope from the first render; no host mounts before it has a scope | fall back to the root provider |
| `Services_TwoWindows` | Mac; iPad PENDING-MANUAL (§8) | two windows, each host resolving its own window's scope; a `ReactorView` moved from one window to the other remounts under the second's scope; closing the second window runs its trees' cleanups **before** its scope's `Dispose` (a disposable scoped service records the order) | memoize across scopes; unmount after the disposal |

### 3.7 Gate premises

1. **OW**: `Release_CachedDescriptor` red on today's engine and green after the first commit, with each of its three mutants
   red; the full device suite unchanged on all four (the change touches every removal). **OW6**: the claims tests in both
   orders, `Retained_DragClaims`, and 4e-1's lease tests (headless and `DragDrop_Lease`) green after the refactor.
2. **N8**: `N8_Recovery` on all four (step 0's fix, or RP1's remount with the MAUI issue filed).
3. **XamlHost**: its fixtures on all four, both registries.
4. **Hosts**: the `ReactorView` and `ReactorPage` fixtures on all four; the headless `ReactorPage` tests pass.
5. **Services**: `Services_Scope` on all four; `Services_TwoWindows` on the Mac; the linked-source consumer against both
   renderers (Windows CI).
6. **Acceptance**: §3.5 (Android's map PENDING-MANUAL).
7. **Performance**, paired and interleaved as spec 906 §7.7 (5 pairs, median; allocations by
   `GC.GetAllocatedBytesForCurrentThread()` on the main thread). **Both sides perform identical, verified, changing writes;
   no comparison against a no-op**:
   - **the unanimated tree** within tolerance of the 4e-2 head on every metric, both registries (OW adds a lookup to every
     mount and release);
   - **200 rows**, each a Controls `Label` whose text changes on every update: `XamlHost(() => new Label(), l => ((Label)l).Text = text)`
     against Reactor's own `Label(text)` on the Controls registry. Mount and update-all each within 1.25×; **both sides
     verified** after each sample by reading every platform label's text back (the samples whose texts don't all match are
     discarded and counted, and the run fails if any are);
   - **`UseService` in 200 components** re-rendered: 0 bytes in the hook per render after the first (boundary: the hook's
     entry to its return; comparator: `UseState` read the same way, which also allocates nothing);
   - **a `ReactorView` mount** of the benchmark tree within 1.1× of the same tree in a `ReactorPage`, both given the same
     `services`, the trees' platform texts verified; each sample is 10 mounts, so it is tens of milliseconds.
   - **Runs and samples** (added by PR #28's review): a sample counts only when both sides verified; a discarded sample,
     or a bound missed, fails the run (the bench prints an error line, so `run.sh` exits non-zero). Three runs of 25
     iterations per platform; a premise fails only if it misses in two runs (rule 1), and the medians over the runs must
     pass.
8. **WinUI**: `src/Reactor` unchanged; `src/Reactor.Core` gains only §3.1's additive types; the API index regenerated, both
   copies byte-identical; WinUI CI green.

### 3.8 As built (4f-1)

#### 3.8.1 Step 0

- **N8's root cause is Reactor's** (decision Q1). MAUI's `DisconnectHandlers` (`ViewExtensions.cs` 31–65) walks
  `Element.GetVisualChildren`, which for a Controls layout is its logical children (`Element.cs` 616–617). In a
  Controls layout a direct view is represented by its `ReactorBridge` (spec 905 §2.11.1 rule 3): the walk met the bridge
  (no handler) and then the bridge's visual children, which are **the presented direct view's children, not the view**.
  So the bridged direct layout kept its handler while its children lost theirs. When the page came back with the same
  `MauiContext`, `ToHandler` reused the bridged layout's stale handler without `SetVirtualView` (`ElementExtensions.cs`
  60–100), so none of its children got a handler again; a later removal reached `LayoutHandler.Remove`, whose
  `child.ToPlatform()` threw "MauiContext should have been set on parent" (`ElementExtensions.cs` 111). Android gets a
  new context on reconnect (§2.2.9), so it re-created everything. **Fix** (commit 2): the bridge watches its parent's
  `HandlerChanging`; when the parent is disconnected (old handler → none) it disconnects its presented view's tree with
  the same walk (`HandlerDisconnectPolicy.Manual` honored). Headless `BridgedDisconnectTests` was red (the bridged
  layout disconnected 0 times) and is green; device `N8_Recovery [direct]` was red on the iPhone (the sibling never
  got a platform view again) and is green on the iPhone, iPad and Android. RP1's remount stays (it is RV4's contract),
  not a workaround: N8 is fixed below it. No MAUI issue joins §9 for N8.
- **Mac Catalyst** (decision Q7): every §2 row ran on this Mac in a `ReactorInterop=true` build, 55/55
  (`runs/step0-mac.full.log`, the tree at `55b5625d1`, so N7 and N8 were measured on the fixed engine). No row
  contradicts a rule:

  | Row | Mac Catalyst |
  |---|---|
  | N1–N6 | as iPhone and iPad: a hosted view joins a connected parent and gets a handler; collapsed sizes without a size request (`GraphicsView` 0 high in a stack, 684 in a star row); the logical tree's `Parent`, `Window`, `BindingContext`, resources and implicit styles reach it through Reactor's layouts and bridges; the modifiers apply |
  | N4 | fresh trees: 110 creations, every retired cell disconnected; reused trees: 47 creations for 80 items, none disconnected until the unmount (47) |
  | N7 | the moved probe keeps its handler through the move, the cover and the uncover (OW1/OW2's fix) |
  | N8 | all three hosts reconnect, the sibling is on screen, the later removal raises nothing (commit 2's fix) |
  | N9 | as iOS: a leaf removal keeps an app-owned view's handler; an ancestor removal and a page pop disconnect it unless `Manual`; with `Manual` it is re-hosted with the same handler, also in another root |
  | N10 | both orders clean, the same handler, in the window |
  | V1–V3 | as iOS: sizes with its content; `Unloaded` at a cover and at a removal from a layout (handler kept), the handler gone at a pop; a standalone nested root inherits no context |
  | S1 | the window's provider is not the root's and is one object per window; a view's `MauiContext.Services` is the window's object (as on iOS, unlike Android) |
  | **S2** | the two windows' scopes differ (scoped #5, #11). **A `ReactorView` moved to the other window gets a new handler without a disconnect** (its log: `Unloaded`, `Handler set`, `Loaded`; no `Handler null`), so SV5's remount comes from the window change (`HostedTree` follows `Window` and provides the new window's `ServiceScope`, which replaces the subtree), not from RV4. Closing the second window: `Destroying`, then the scope's disposal (`scope disposed (#10)`), the order SV6 relies on |
  | B1–B6 | as iOS (B5: no status bar on the Mac; B6: a late `PlatformBehavior` attaches synchronously) |
  | T1, T2, T2b | as iOS: a Snackbar outlives its unmounted anchor until it expires |
  | H1, W1 | as iOS |
  | X1–X3, X2b | as iOS: `SelectionChanged` for Reactor's own write arrives after load, outside the write; the first-parent write is clean |
  | X4 | MapKit: the map mounts (2245×240), `MoveToRegion` moves it, removal disconnects it |


#### 3.8.2 Deviations from §3.1–§3.7, with the reason

1. **The mount record is the host node itself** (OW1). `MountRecords` maps a native to the live node that mounts it: a
   field on a `DirectView` (`MountOwner`), a `ConditionalWeakTable` for any other object, so an abandoned tree stays
   collectable (a strong per-thread dictionary, tried first, kept two trees alive: `ARootNotUnmounted_IsStillCollectable`
   and `APendingRequestForAViewThatNeverJoinsAWindow_DoesntKeepItsTreeAlive` went red). An entry exists only while its
   node is live; a move marks the old node `MovedAway` (it no longer places the native, `CollectNatives` skips it). A
   release asks `MayRelease(native, node)`: no node mounts the native now (or only the node being released, for an exit's
   ledger), and the node isn't app-owned.
2. **Detach-first by each host's last synchronization** (OW1). Every host keeps what its children strategy was last
   given (`Node.Synced`: the natives, or a slotted host's element and groups); a move re-synchronizes the old host with
   that list minus the object, which is the native tree as it is whatever the logical tree is doing mid-pass. It also
   reaches a host that is already unmounted (its native still holds the object), which is OW3's ancestor case.
   **As built after `8a7be293`:** a sync gathers the natives into a scratch list and hands the kept list out again while
   they are the same objects in the same order; a structural change hands a new one. A list once handed to a strategy is
   never changed. (A fresh list per sync, kept until the next one, was promoted at every collection: item 18.)
3. **OW2's two checks**: the engine checks at release time (the immediate path, and the same-pass move); `RemovedViews`
   re-checks at `Unloaded` (the deferred path). On a device, a same-pass move is caught by the release-time check before
   any deferral, so the device cover case does not distinguish the deferred check: its mutant is caught headless
   (`OW2_Deferred`, the release deferred through a seam and the view mounted again in a later pass before `Unloaded`).
   The release-time check's mutant is red headless and on the device's off-window case.
4. **A releasing (Reactor-owned) view moved across roots with the old root rendered first is released once** (OW1's
   "both orders" oracle): when the old root's pass ends nothing mounts it, and Reactor can't know a later root will. The
   "released 0 times" oracle holds for every same-pass move and for retained views across roots in both orders (tested).
5. **OW6's held-back release** is `MayRelease(view, claimed node)`: a release that reached a still-mounted view through
   its page or an ancestor (4e-1's "page" case) is carried out at the last claim's end, unless another node mounts the
   view now or it is app-owned. A separate app-owned guard on the claims record was an equivalent mutant (it survived:
   the mounting node already says so) and was removed; mutating `MayRelease`'s app-owned check turns OW6's both orders red.
6. **XH2's step 5**: `XamlHost` wires no events of its own beyond the modifiers' recognizers (step 3). The recorded
   order is factory → update → modifiers → `OnMount` → insertion → claim. `XamlHostContext` is live from creation.
7. **OM3**: an unmount action's failure is reported like an effect cleanup's (the root's `UnhandledException` after the
   teardown): the boundaries above are unmounting too. A mount action's failure is the element's render error.
8. **OW5**: an exit decided after the move skips the moved native (exit candidates skip `MovedAway` hosts); an exit
   already playing has the moved native's tweens torn down at once and ends at the old root's next drain (its
   cleanups run, its ledger skips the native).
9. **SV5 is the MAUI engine's**: a `ReactorServices.Scope` provider whose value changes identity replaces its subtree.
   WinUI's engine is unchanged in 4f (WinUI apps use `ReactorServices.Default` until 4g).
10. **`ReactorView.ComponentFactory`**: the element names `Component` as its type (the factory's type is known only once
    it runs) and each mount calls the factory; `Mount(Component)` gives the instance fresh hook state at each mount.
11. **Hosts always provide `MauiContexts.Window`** (null until known), so the tree's shape never depends on the value
    (a window arriving re-renders, never remounts); `WindowTracking`'s watch no longer re-attaches after its cleanup
    when a host's re-render ran first in the same `PropertyChanged` dispatch.
12. **The API index was regenerated with the repository's generator on macOS** (as sync-01 did,
    `docs/reports/2026-12-05-upstream-sync-01.md` §5): `tools/Reactor.SignaturesGen` built for ARM64 with XAML pages
    skipped, its DLL run on the tree. Its output against the committed index: the two additions below, plus the
    removal of the members the WinUI XAML compiler generates, which only exist on Windows
    (`ReactorApplication.Connect`/`GetBindingConnector`/`InitializeComponent`, `XamlMetaDataProvider`); those were kept.
    Added: `ServiceScope` and `ReactorServices.Default`. `ReactorServices.Scope` is a field (the generator lists none),
    and `ServiceHooks`' methods are core `RenderContext` extensions (the generator's Hooks section reads
    `Microsoft.UI.Reactor.dll` only), so neither appears. Both copies are byte-identical; Windows CI's generator check is
    the authority.
13. **`ReactorPage(root, registry, services)` replaces the two-parameter constructor** (source-compatible, a binary
    change in a preview package); `ReactorWindow` gains the activation-state overload beside the old one.
14. **The signature acceptance's canvas** is a stand-in component (`Ril.BlazorSignatureCanvas` isn't in the offline
    feed): the page's hosting, DI and messaging shape (a singleton both sides get through `UseService` and `[Inject]`;
    Draw, Clear and Done) is PointOfSale's.

15. **A new rule, OW7, found by a device fixture's positive control.** `XamlHost_Retained [direct]`'s Reactor-owned
    sibling on a popped page was never disconnected (iPhone and Android). The cause was in 4e-2 already: a direct view in
    a Controls view is represented in MAUI's walk by its bridge, and the bridge retires at the view's unmount (spec 905
    §2.11.1 rule 7), so a walk from the removed top-most native (Reactor's release of a Controls ancestor, or MAUI's
    disconnect of a page it pops) no longer reached the direct view or the Controls views it hosts. **OW7**: such direct
    views are released with their top-most native, at once, or when MAUI disconnects the page they were on (never while
    it animates out). Headless `BridgedReleaseTests` (both cases) were red on the 4e-2 engine; the same scenario reproduced
    on the base worktree.

16. **`ComponentType` is a plain property, not a bindable one** (found by the shipping gate's NativeAOT XAML consumer).
    XamlC assigns a bindable property with `SetValue(ComponentTypeProperty, typeof(T))`, which carries no trimming
    annotation, so NativeAOT dropped the XAML-named component's constructor (`MissingMethodException: No parameterless
    constructor defined for type 'ShipApp.Greeter'`, iPhone). As a plain property (WinUI's shape), XamlC calls the
    annotated setter and the trimmer keeps the constructor. `Props` stays bindable. Three suppressions, each with its
    reason: IL2078 on the getter (only the annotated setter writes the field, which is unannotated because a base type's
    type-level annotation reflects on fields: an annotated field draws IL2114); IL2111 in `ReactorView`'s static
    constructor (`BindableProperty.Create`'s declaring-type annotation marks the public properties; `ComponentType` isn't
    bindable, so MAUI never sets it by reflection); IL2072 in `Mount(Component)` (the element carries a factory; the
    engine never constructs the type). The trimmed and NativeAOT consumers report 0 IL warnings with them (§3.8.4).
17. **PR #28's review** (seven Claude dimensions and a gpt-6.1-sol cross-check), fixed in `34407e46`, `2a4b0018` and
    `8121d6e6`:
    - **H1, OW7 at every crossing:** a direct view under a Controls view under a direct view (alternating backends) has
      a retired bridge at each crossing; every one is collected, with its page. OW7's deferred page release asks
      `MayRelease` again when the page goes (a node may have mounted the view since).
    - **H2:** `ReactorView` creates its root at the first mount, from `Registry` (an object initializer or XAML sets it);
      a different registry after that throws.
    - **H3:** a typed `XamlHost`'s nested trees end with the mount that created them (`Node.MountCleanup`), not with the
      view; a node another one took the native from runs no handler unmount (a descriptor's `WithUnmount`).
    - **H4 (XH4 amended):** the untyped updater runs on every render, WinUI's semantics.
    - **H5 (OW1 amended):** a mount that ended earlier in its root's pass is remembered until the pass ends
      (`MountRecords.Retire`/`EndPass`), so a node mounting the same object later in that pass still detaches it from
      its old native parent first: a removal reconciled before the mount, a root replace, SV5's remount, a keyed
      ancestor replaced.
    - **H6:** tap and swipe recognizers read the sender's current owner (static callbacks); a view another node mounts
      retires the old node's context menu and keyboard-order declarations and builds its own; a retained view leaving
      Reactor for good gets what Reactor wrote taken back (`IRetainingHandler.Leave`: its modifiers cleared, its
      recognizers removed, `Desktop.Released`).
    - **OM1 amended:** `.OnUnmount` is decided when the pass ends: a native another node mounts in the same pass, in
      either order, runs none.
    - **SV4 amended** (above); **`ValidateComponentType`** from WinUI; the core's no-scope error names
      `ReactorServices.Scope.Provide(new ServiceScope(provider), tree)` and `ReactorServices.Default` (renderer-neutral).
    - **RV3** has no headless form (MAUI raises `Unloaded` from the platform only); its stub test was removed, and the
      device fixtures `ReactorView_Lifecycle` and `ReactorPage_Lifecycle` cover it.
    - **API index:** `tools/Reactor.ApiIndex`'s `EmitHooks` now also scans the neutral core, so the core's extension
      hooks (`RenderContext.UseService<T>()`, `UseOptionalService<T>()`) are listed under Hooks. **This changes upstream's
      tool: check it in every future upstream sync.**
    - **Docs:** the services hooks and types have a reference category; the services guide uses the built-in hook (its
      own `UseService` collided) and documents `ReactorServices.Default` and a root `Provide` as WinUI's path until 4g.
    - **WinUI:** `NeutralCoreBoundaryTests` lists the core-born services types explicitly (a type that moved and lost its
      forward still fails: checked on the built assemblies' metadata with `RenderContext`'s forward dropped); the
      `Conformance_Services` selftest runs the shared `ServiceReader` under a provided scope, `Default`, and neither.
    - **CI:** the Mac device job runs the interop acceptance in a `ReactorInterop=true` build.
    - **Not done (low, optional):** a shared `Node.PlacesNative` helper for the five walks, `UseService` over `UseMemo`,
      and a runtime warning for an instance form given a new instance every render.
18. **4f-1's UpdateOne cost, found after the review and fixed in `8a7be293`.** Android's paired UpdateOne/direct/render
    read +12.1% and +23.8% against `861ebb59` after the review (rule 1 passed: neither run's miss repeated). It was not
    waived. A headless microbench of the device benchmark's tree (1,000 keyed rows of `HStack(Label.Width(80), Label,
    Button)`, row 500 changed, trees built outside the timer, both registries, 6 rotated rounds, under
    `BENCH_EXCLUSIVE`), bisected over `861ebb59..486d72db`:

    | Tree | controls loop / min (ms) | direct loop / min (ms) | bytes per render | cold render, controls / direct (ms) |
    |---|--:|--:|--:|--:|
    | `861ebb59` (4e-2's final head) | 0.586 / 0.558 | 0.616 / 0.594 | 535,080 | 0.83 / 0.69 |
    | `f173dc3a` (4f-1's base) | 0.590 / 0.563 | 0.613 / 0.595 | 535,080 | 0.82 / 0.69 |
    | `de00beaa` (OW1, ownership by object) | **0.629 / 0.602** | **0.645 / 0.623** | 535,080 | 0.82 / 0.70 |
    | `486d72db` (merged, before the review) | 0.635 / 0.601 | 0.649 / 0.623 | **535,112** | 0.82 / 0.71 |
    | HEAD with the closure fix only | 0.635 / 0.595 | 0.644 / 0.613 | 535,080 | 0.82 / 0.69 |
    | the same without keeping `Node.Synced` (experiment) | 0.576 / 0.555 | 0.614 / 0.599 | 535,080 | 0.82 / 0.70 |
    | **`8a7be293` (both fixes)** | **0.587 / 0.559** | **0.609 / 0.604** | **430,480** | 0.81 / 0.71 |

    - **+7% (loop) at `de00beaa`.** OW1 kept each host's freshly allocated natives list in `Node.Synced` until the next
      sync. The engine syncs every host it updates, so on every update every host's list outlived a collection and was
      promoted (the bytes didn't change; their lifetime did). Without the retention the loop is `861ebb59`'s. A single
      render after a full collection (the device protocol's shape, "cold") shows no difference on any tree, which is why
      the device effect was small against its noise. **Fix:** the natives are gathered into a scratch list and the kept
      list is handed out again while they are the same objects in order (item 2 above). This also removes the per-sync
      lists `861ebb59` allocated: **19.5% fewer bytes per UpdateOne render than 4e-2** (430,480 against 535,080).
    - **+32 B per render at `90f58966`.** OW7's page callback in `ReleaseRemoved` captured a pattern variable of the
      method's outer scope (`releaseBridged`), so its closure was allocated on entry to every pass, removal or not. The
      paired gate's allocation metrics read it as +0.0% (571.398 → 571.430 KB). **Fix:** the loop moved to
      `ReleaseBridged`.
    - Tests: `SyncedListReuseTests` (an unchanged update hands the kept list again on both registries, a structural
      change hands a new one and leaves the old one as it was; a pass over an unchanged tree allocates 240 bytes, which
      is `861ebb59`'s number, measured there). Mutants in §3.8.3.
    - Device confirmation under `BENCH_EXCLUSIVE`: §3.8.4. The focused leg is new tooling: `REACTOR_BENCH_SCENARIOS` and
      `paired.py --scenarios` run only the named scenarios on both builds with an injection sized for them, and count
      their render and allocation metrics toward the positive control (`77204ed4`). The full run's "unreachable" label
      for UpdateOne was wrong in fact (its injection moves UpdateOne by +20,000% to +70,000%, since an update projects
      every node); it stays excluded there because that injection is far above a regression of UpdateOne's size.

19. **PR #28's verification, round 1** (both model families on `4a184e01`), fixed in `e70fc214`:
    - **V1 (OW1/H5 amended): a pass ends once, at its outer boundary.** A replacement in place (a restyle that changes a
      surviving host's backend, `ReplaceInPlace`) ran the root's pass end in the middle of its reconciliation, so a mount
      retired earlier in the pass was forgotten and its removal released the view the pass then mounted elsewhere. A pass
      end asked for while any root of the tree reconciles (that replacement, a nested root's unmount or failure) now
      waits for the outer pass's end, which runs every waiting root's. Every reconciliation is followed by its root's
      pass end (`CommitCore`'s or `FailRoot`'s), so nothing waits longer.
    - **V2 (H6 amended): a take-over diffs from the previous owner.** A node that mounts a view another node applied its
      modifiers to (a move, in either order) diffs from that owner's modifiers (`ViewApplier.HandOver`): a margin, grid
      cell, recognizer, menu or keyboard-order declaration the new declaration drops is taken back. Before, the new mount
      diffed from nothing and the moved-away node ran no `Leave`, so a new-first move kept them all.
    - **V3: a retained view leaving Reactor ends only its own declarations** (`Desktop.Left`): `Desktop.Released`'s walk
      of its subtree also ended the menus and keyboard order of an independent tree the app nests in it (a
      `ReactorView`, still mounted).
    - **V4: taking back is by ownership.** `Leave` and `HandOver` clear a property only while it still holds the value
      Reactor wrote; a value the app wrote since stays. (A binding lives in another layer of the property, which a
      clear never removes.)
    - **V5: a pass end finishes before it reports.** A throwing `.OnUnmount` or release, with an `UnhandledException`
      handler that rethrows, used to skip the other hooks, the releases and the retired records (on an explicit
      `Unmount`, for good). They are collected, everything finishes, then one report (or an aggregate) goes out.

20. **PR #28's verification, round 2** (both families on `e70fc214`: V1 and V3 fixed, V5 fixed or partly, V2 and V4
    partly), fixed in `e510c32f`:
    - **N1 (V2 amended): the hand-over runs inside the mount.** Replayed after the mount, it overwrote what the new
      declaration's `.Set` or `.OnMount` wrote (a move to `.Margin(8).OnMount(v => v.Margin = 23)` ended at 8). It now
      runs in `ViewApplier.Apply`, after the declaration's modifiers and before its configuration and mount hook, against
      the previous owner `MountRecords.Previous` names (live, or retired earlier in the pass); the engine hands over only
      for a handler that applies no modifiers.
    - **N2 (V4 amended): every take-back path checks ownership**: `StyleClass`, the semantic description, hint and heading
      level, and the tooltip too.
    - **N3 (V5 amended): a page MAUI already disconnected releases its bridged content now**, collected with the pass
      end's failures; `AtPageDisconnect` ran it synchronously and reported a failure (a rethrowing handler) in the middle
      of the pass end, skipping the later releases.
    - **N4: a pass end's failures go through the root they happened in.** Merged into the outer root's report, a deferred
      child root's failure (a realized cell's `.OnUnmount` during a parent render) skipped the child's handler and so the
      boundary above its owner. Each root's failures are now reported through it, after every pass end finished, each
      report isolated (a handler that throws doesn't keep the others from theirs; the first exception is thrown after).

21. **PR #28's verification, rounds 3 and 3b** (gpt-6.1-sol approved N1–N4; Claude found N5, then N6 and N7 in the
    first fix), fixed in `96c406e0` and `5a1c7f62`:
    - **N5–N7: a takeover is a transaction.** The hand-over in the mount (N1) changes a live owner's view before the new
      declaration's configuration and hook run, and those can throw (an error boundary then shows its fallback, and the
      view stays the owner's). `96c406e0` reversed the diff of declarations, which overwrote a value the app wrote (N6)
      and did nothing when both declarations were one object (N7: the source's tap, menu and keyboard order kept pointing
      at the failed, unmounted node). As built (`5a1c7f62`): a mount that takes a view over from a live owner is a
      journal (`TakeOverJournal`). From its modifiers to the end of its hand-over, every property write to the view is
      recorded with the value it replaced (`Props.Write`/`Clear`, `StyleClass`), and the view's interaction, desktop and
      inclusion state is captured before. The engine reports the mount's outcome: on failure, properties go back last
      write first, each only while it still holds the takeover's write (V4's guard), and the ownership state goes back
      unconditionally (the recognizers the takeover added go and those it removed come back, a tap through `AddTap` so
      the native's focusability is recorded again; the interaction state's owner and fields; the desktop state's node,
      menu, installed anew if the takeover retired it, and keyboard order; the inclusion declarations). On success the
      journal is dropped. Writes by the handler's own code or by the hook itself aren't the takeover's and aren't undone.

22. **PR #28's verification, round 3c: the journal's exception safety** (both families on `5a1c7f62`), fixed in
    `194079d7`. The orchestrator closed this path after it: later findings on the failed-takeover path are recorded as
    limitations (§3.8.6) unless they reach the normal path.
    - **J1: a rolled-back takeover's deferred changes never run.** Inside a gesture's dispatch, recognizer changes are
      queued; a takeover that failed there had queued the removal of the source's tap, which ran after the undo and
      deleted the restored owner's tap. Each change queued for the takeover's view now carries the journal's ticket, which
      the undo cancels (`Interaction.Mutate(node, view, …)`, the recognizer adds and removes, a tap's focusability restore).
    - **J2: recorded before the write.** An entry is added before `SetValue`/`ClearValue` and completed in a `finally`,
      so a write whose change notification throws is undone too (with L-2's limit).
    - **J3: each undo step is isolated.** A restore that throws (a change notification) doesn't stop the others or the
      ownership restore, and doesn't replace the mount's exception, which stays primary (the boundary shows it); the
      undo's own failures are reported with the root's pass end.
    - **J4: recording is scoped and nests.** Only writes to the takeover's own view are recorded, by the innermost
      journal recording that view; a change notification that renders another root records nothing into this takeover,
      and a nested takeover ending its recording doesn't end the outer one's.
23. **PR #28's final verification** (both families approved `194079d7`). Claude's one non-blocking medium, fixed in
    `76b8cd06` rather than recorded: without an error boundary, `FailRoot`'s teardown pass end reported its own failures
    (a failed takeover's undo, J3) before the error that failed the root, so an `UnhandledException` handler that
    rethrows never saw the primary error. `FailRoot` now collects this root's pass-end failures into its report, behind
    the primary error (an `AggregateException` whose first inner exception is the primary); other roots' failures still go
    through their own handlers (N4).

#### 3.8.3 Tests and mutants

Headless (Release), all green: `Reactor.Maui.Engine.Tests` 80 at `997d8369` → 88 at `90f58966` → 92 at `8c666489`;
`Reactor.Maui.Tests` 2278 at `997d8369` → 2329 at `90f58966` → 2349 on the merged tree at `486d72db` (4e-2's final
head brought 20) → 2368 at `8c666489` (PR #28's review) → 2372 at `8a7be293` (item 18) → 2383 at `e70fc214` (item 19) → 2391 with item 20's tests → 2399 at `5a1c7f62` (item 21) → 2403 at `194079d7` (item 22) → 2404 at `76b8cd06` (item 23).
Changed existing tests: the hosts' headless tests pass `services` (RP1) or an activation state (SV2); the
`ViewModifiers` copy size gate 560 → 568 bytes (the mount hooks' one reference); the census and look inventory claim
the new members. 4e-1's lease and interaction tests pass unchanged (74/74).

| Mutant | Result | Test that turns red |
|---|---|---|
| release every removed native (no OW2 check) | killed | Engine `OW1_*` (3 tests) |
| skip the detach-first step | killed | Engine `OW1_AMoveBetweenParents(new parent first)`, `OW1_AMoveOutOfARemovedAncestor`, cross-root |
| OW2's deferred re-check removed | killed | `OW2_Deferred_AViewMountedAgainBeforeItUnloads_IsNotDisconnected_AndARealRemovalIs` |
| decide by key | not applicable | no key enters the ownership code (by object only) |
| OW3 release retained views | killed | `OW3_Leaf`, `XH10_TheInstanceForm`, `OW6_*` |
| OW3 detach after the release (no detach) | killed | `OW3_Ancestor` (equivalent for a leaf and across roots: the host's own sync detaches) |
| OW3 don't set Manual | killed | `OW3_Page`, `OW6_*`, `XH2` |
| OW3 overwrite the app's Manual | killed | `OW3_Page(appManual)` |
| OW5 no early end of the exit | killed | `OW5_ARetainedViewMountedElsewhereMidExit` |
| OW5 exit animates a moved native | killed | `OW5_…(newParentFirst)` |
| OW5 keep the ghost's claim | killed | `OW5_*` |
| OW5 release at the exit's end | killed | `OW5_ARetainedViewTheExitDetachedIntoItsLedger` |
| OW6 restore at the first claim's end | killed | `OW6_ARetainedDragSource(both orders)` |
| OW6 snapshot per claim | killed | `OW6_ARetainedDragSource` |
| OW6 release at the last end regardless of owner | killed (in `MayRelease`); equivalent on the claims record | `OW6_ARetainedDragSource(both orders)` |
| XH2 modifiers before update; `OnMount` before modifiers | killed | `XH2_*` |
| XH4 run unconditionally; compare props by reference | killed | `XH4_*` |
| XH5 capture props at the factory | killed | `XH5_*` |
| XH6 read the live element at delivery | killed | `XH6_*` |
| XH6 read the element captured at raise | killed | `XH6_*` |
| XH10 remount on a delegate change; call the factory again | killed | `XH10_TheFactoryForm` |
| XH10 a `CanUpdate` that ignores the type key | killed | `XH10_TheFactoryForm`, `XH6_*` |
| XH10 compare instances by `Equals` | equivalent | MAUI's `View` doesn't override `Equals` (reference equality); kept `ReferenceEquals` for intent |
| XH10 keep the old instance's claim | killed | `XH10_TheInstanceForm`, `OW3_*` |
| XH12 swallow | killed | `XH12_*` |
| OM run per render; unmount after the release | killed | `OM1_*` |
| RV1 activate at construction when `Default` is set | killed | `RV1_TheXamlForm(both orders)` |
| RV2 remount on a `Props` change | killed | `RV2_*` |
| RV4 remount after an explicit `Unmount`; keep the tree across a disconnect | killed | `RV4_*`, `RP1_*` |
| RV5 unmount at disconnect only | killed | `RV5_*(view, page)` |
| RP1/SV3 mount without a scope (a silent fallback) | killed | `RP1_*`, `RV1_TheElementForm` |
| SV1 resolve per render | killed | `SV1_*` |
| SV3 fall back silently | killed | `SV3_*` |
| SV5 re-render in place | killed | `SV5_*` |
| RV8 standalone child root | killed | `RV8_*` |
| OW7 no release of bridged direct views (4e-2's behavior) | killed | `OW7_*` (both) |
| OW7 released at once even under a page | killed | `OW7_APoppedPagesDirectContent_IsDisconnectedWithThePage_NotBefore` |

PR #28's review (all killed; batches 6–8, in a copy of the tree at `8c666489`'s code):

| Mutant | Result | Test that turns red |
|---|---|---|
| H1 stop at the first crossing | killed | `OW7_AlternatingBackendsOnAPoppedPage_…` |
| OW7's deferred page release without the re-check | killed (after the test re-mounts in a later pass) | `OW7_TheDeferredPageRelease_AsksAgainWhenThePageGoes(remounted)` |
| H2 the root built in the constructor (registry ignored) | killed | `H2_*` |
| H3 a moved-away node runs its handler unmount | killed (after a counting handler test) | `H3_AMovedAwayNode_RunsNoHandlerUnmount_…` |
| H3 nested cleanup skipped for a moved node (keyed by the view) | killed | `H3_ATypedRetainedViewMoved…` (both orders) |
| H4 skip the untyped updater for an equal element | killed | `XH4_AComponentsUpdaterReadingPropsThroughThis_…`, `XH4_TheUntypedUpdater_…` |
| H4 run the typed update unconditionally | killed | `XH4_TheTypedUpdate_…` |
| H5 no retired-mount memory; forgotten at once | killed, killed | `H5_*` (root replace, SV5, keyed ancestor) |
| H6 the view's state keeps the old node | killed | `H6_ARetainedViewReHosted…` |
| H6 no `Leave` for a retained view | killed | `H6_ARetainedViewReHosted…` |
| H6 keep the old node's menu on a re-host | killed (after a same-pass move test) | `H6_ARetainedViewMovedBetweenHostsInOnePass_…` |
| OM1 `.OnUnmount` at unmount, not at the pass end | killed | `H3_ATypedRetainedViewMoved…(old first)` |
| SV4 a `Default`-mounted tree switches to its first window | killed (after the window has services before the join) | `SV4_*` |
| SV4 never switch on a window-to-window move | killed | `SV4_*` |
| H7 no `HandlerChanged` activation | killed | `H7_*` |
| H8 `UseOptionalService` throws for a miss; no memo | killed, killed | `H8_*` |
| H9 `Mount(Component)` reuses hook state; the factory loses to `ComponentType` | killed, killed | `H9_*` |
| `ValidateComponentType` removed | killed | `ComponentType_RejectsANonComponent…` |
| item 18: a fresh natives list per sync (`8a7be293` reverted) | killed (2/2) | `OW1_AnUpdateKeepingEveryNative_HandsTheKeptListAgain_…` |
| item 18: the page callback's closure back in `ReleaseRemoved`'s outer scope | killed (2/2; 280 B against 240) | `AnUpdatePass_AllocatesNoClosureForTheReleasesItHasNone` |
| V1: a pass end mid-reconciliation runs at once | killed (2 of 4 orders) | `V1_AReplacementInPlaceMidPass_KeepsTheRetiredMountAndTheCachedViewsHandler` |
| V2: no hand-over | killed (3 of 4; the old-first instance case is `Leave`'s) | `V2_AMoveToADeclarationWithoutTheOldOnes_…` |
| V3: `Leave` walks the subtree | killed | `V3_ARetainedHostLeavingReactor_LeavesAnIndependentTreeNestedInItsViewAlone` |
| V4: no ownership check when taking back | killed | `V4_LeavingTakesBackOnlyWhatStillHoldsReactorsValue` |
| V5: each hook failure reported at once | killed | `V5_AThrowingOnUnmount_StopsNeitherTheOtherHooksNorTheReleasesNorTheRecords_AndIsReported` |
| N1: the hand-over after the configuration and hooks (the engine's, for every node) | killed (4/4) | `N1_AMovedViewsNewDeclaration_HasTheLastWord_…` (both orders, `.Set` and `.OnMount`) |
| N2: `StyleClass`, the semantics, the tooltip each cleared without the check | killed, killed, killed | `N2_LeavingTakesBackSemanticsStyleClassAndToolTip_…` |
| N3: a disconnected page's bridged release through `AtPageDisconnect` | killed | `N3_AThrowingBridgedReleaseUnderADisconnectedPage_IsReportedAfterTheLaterReleases` |
| N4: every root's failures reported through the calling root | killed | `N4_ADeferredCellRootsFailure_GoesToTheBoundaryAboveItsCollection` |
| N4: one root's report not isolated from the next's | killed | `N4_EachRootsReportIsIsolated_AThrowingOuterHandlerDoesntSkipTheCellRootsReport` |
| N5–N7: no undo | killed (6 tests) | `N5_*`, `N6_*`, `N7_ASharedDeclaration…` |
| N6: the undo without the value guard | killed | `N6_TheUndoRestoresOnlyWhatStillHoldsTheTakeOversWrite` |
| N7: no ownership restore | killed (3) | `N7_ASharedDeclaration…`, `N5_*` |
| N7: the interaction state's copy drops a field | killed | `N7_TheInteractionStatesCopy_CarriesEveryField` (reflection over every field, each set to a non-default value) |
| N6: the journal records no property | killed (5) | `N5_*`, `N6_*` |
| N5–N7 against `96c406e0` (the reverse diff) | 4 red | `N6_AFailedTakeOver_LeavesAValueTheAppWroteAlone`, `N6_…(appChanged)`, `N6_TheUndoRestoresOnly…`, `N7_ASharedDeclaration…`; the N5 tests pass on both |
| J1: the undo cancels no deferred change | killed | `J1_ATakeOverFailingInsideATapCallback_LeavesNoQueuedRemovalOfTheSourcesTap` |
| J2: recorded after the write | killed (7) | `J2_*`, `J3_*`, `J4_*`, `N5_*`, `N6_*` |
| J3: a property restore's failure not isolated | killed | `J3_AFailingRestore_StopsNotTheOwnershipRestore_AndTheMountsErrorStaysPrimary` |
| J4: any target recorded; a nested journal ends the outer one's recording | killed, killed | `J4_WritesToAnotherNativeDuringTheTakeOver_…` |
| J1–J4 against `5a1c7f62` | 4 red | the four J tests |
| L-3 (item 23): `FailRoot`'s pass end reports before the primary error | killed | `L3_WithoutABoundary_TheMountsErrorIsReportedFirst_WithTheUndosFailuresBehindIt` |
| V1: a second flush at the outermost transaction exit, removed | survived the full suite: unreachable (every reconciliation is followed by its root's pass end), so the line was removed | — |

The SV3 "silent fallback to `IPlatformApplication.Current.Services`" mutant can't be written: the core references no MAUI
(spec 901), which is the property the recording application's positive control guards from the MAUI side.

Device mutants (the release-time OW2 check, the deferred check, today's engine): `Release_CachedDescriptor` was red on
the 4e-2 engine on the iPhone and Android (4/4 cases, `~/.cache/wt-4f-red`) and is green; `N8_Recovery [direct]` was red
on the iPhone before commit 2; `XamlHost_Retained [direct]` was red on the iPhone and Android before OW7. OW2's deferred
re-check can't be told apart on a device (the release-time check sees a same-pass re-mount first): it is killed
headless only (`OW2_Deferred_…`).

#### 3.8.4 Devices, benchmarks, shipping gate

**The final gate after PR #28's verification (code at `76b8cd06`, the branch at `128cc7c9`)**, every device run, the
shipping gate and the benchmark holding `BENCH_EXCLUSIVE` (the orchestrator's rule since round 3c; builds and headless
tests ran at background QoS while another agent held it):

- **Headless:** `Reactor.Maui.Engine.Tests` 92/92, `Reactor.Maui.Tests` 2404/2404. **Release** (`Reactor.Maui.slnx`,
  split restore and build): 0 warnings, 0 errors.
- **Devices** (full suites on the iPhone and Android, the interop, `Interaction_` and `Desktop_` fixtures on Mac
  Catalyst and the iPad, four suites in parallel): Android **368 + 35 skipped, 0 failed**; the iPad **53 + 5, 0 failed**;
  Mac Catalyst 44 + 18, 0 failed; the iPhone 364 + 38, 1 failed. Then the Mac's and iPad's **full** suites (V1–J4
  touched shared paths): Mac Catalyst **353 + 50 skipped, 0 failed**; the iPad **373 + 26, 0 failed** and its interop
  acceptance 4 + 1. The evidence reruns, alone on a quiet machine:
  - the iPhone's failure, `Interaction_DragDrop_Reactor [controls]` ("the target receives the source's payload
    instance"): **10 of 10** cases passed in 5 runs. The same fixture failed once on the iPad under another agent's
    suites (load 250–900) and passed **15 of 15** cases in 5 quiet runs there. It is load-sensitive (4e's drag driver,
    unchanged here), not a regression.
  - the Mac's one extra skip, `Desktop_MenuBar_Lifecycles` ("the app couldn't become active", the shared Mac's screen):
    **passed** alone.
- **Shipping gate** (`final`: pack, headless 12/12, published Mac Catalyst C# 23/23): pass, 0 IL warnings.
- **Focused paired leg** (Android, UpdateOne and UpdateAll, 15 quadruplets, X = 3 µs and 128 B per projection, the bytes
  sized for UpdateAll after `e70fc214`'s run showed 16 B short of power there): **the gate passes outright**. Render
  −1.7% to −5.5% (UpdateAll/direct/layout +1.3%, T 18.5%), allocations UpdateOne −17.9% and UpdateAll −9.0% / −10.8%;
  the baseline control clean everywhere; the injection adequate on every render and allocation metric (UpdateAll
  allocations +43% / +52%). An outside session's MAUI device tests ran on another emulator for the first 50 minutes; the
  baseline control stayed clean.
- Earlier on this round's path (superseded code): `e70fc214`'s focused leg passed every candidate and control metric,
  with the 16 B injection short of power on UpdateAll's allocations only.

**Device suites on verification round 1's fixes (`e70fc214`)**: iPhone (interop build) **365 + 38 skipped, 0 failed**;
Android (interop build) **368 + 35 skipped, 0 failed**; the interop, `Interaction_` and `Desktop_` fixtures
(`XamlHost_|ReactorView_|ReactorPage_|Services_|Retained_|Release_|N8_|OnMount_|Interaction_|Desktop_`) on Mac Catalyst
(interop build) **45 + 17 skipped, 0 failed** and the iPad **53 + 5 skipped, 0 failed**. The shipping gate's pack,
headless (12/12) and published Mac Catalyst C# leg (23/23, 0 IL warnings) pass on its packages.

**Device suites on the UpdateOne fix (`8a7be293`, §3.8.2 item 18; the sync path every host takes changed)**, full suites:
Mac Catalyst (interop build) 352 + 50 skipped, 1 failed; iPhone (interop build) **365 + 38 skipped, 0 failed**; iPad
(plain build) **373 + 26 skipped, 0 failed**, the acceptance 4 + 1 skipped; Android (interop build) **368 + 35 skipped,
0 failed**.

- The Mac's one failure, `Animation_ThemeMidTween [direct]`: the themed opacity read 0.5 at its end check, 700 ms after
  a 600 ms tween started, with 55 mid-way frames, while four device suites ran at once. Three isolated runs on the same
  build passed, 59–60 mid-way frames each and an end of 0.4: the tween was late, not wrong. The fixture is 4d's and reads
  its end with a 100 ms margin (a follow-up: wait for the tween's completion instead).
- The iPhone's first run hung after fixture 17: the simulator was on its home screen (the app backgrounded as its
  WebDriverAgent started), so the app was suspended and the runner's own 30 s timeout never fired. The rerun, alone on
  the iPhone, was clean.

**Shipping gate on `8a7be293`'s packages: all 14 legs pass with 0 IL warnings** (pack; headless 12/12; C# 25 on the
iPhone with keyboard events, 24 on Mac Catalyst and Android, 22 published; XAML 14/14 everywhere).

**Device suites after PR #28's review** (full suites; engine paths changed): the code at `8c666489` (`full5`), then the
`XamlHost_Lifecycle` fixture's fix at `145f0294`:

| Device | Passed | Skipped | Failed | Then |
|---|--:|--:|--:|---|
| Mac Catalyst (interop build) | 351 | 50 | 2 | `XamlHost_Lifecycle` ×2 at `145f0294`: 2/2 |
| iPhone FBB64EA5 (interop build) | 358 | 38 | 7 | a clean full rerun at `145f0294`: **365 + 38 skipped, 0 failed** |
| iPad 222A93E8 (plain build) | 371 | 26 | 2 | `XamlHost_Lifecycle` ×2 at `145f0294`: 2/2; the acceptance 4 + 1 skipped |
| Android emulator-5560 (interop build) | 366 | 35 | 2 | `XamlHost_Lifecycle` ×2 at `145f0294`: 2/2 |

The two failures everywhere were the device fixture's own expectation of XH4's old rule (the updater skipped for an equal
element), fixed in `145f0294`. The iPhone's other five (`Interaction_DragDrop_Reactor` ×2, `_Lease`, `_Matrix`,
`_WindowObserver`) came from its first drag delivering nothing while this machine ran four device suites, a mutation
batch and builds at once: the session it left made every later "no session left" check fail. In isolation they passed
8/8 at `145f0294`, and the iPhone's full rerun was clean; the drag code is 4e-2's, unchanged by the review, and the iPad
(also driven by XCUITest) passed them in `full5`.

**Device suites on the merged tree** (`486d72db`, 4e-2's final head `861ebb59` merged; full suites, so every
`Interaction_`, `Desktop_` and interop fixture; Mac, iPhone and Android in a `ReactorInterop=true` build, which adds the
library acceptance):

| Device | Passed | Skipped | Failed |
|---|--:|--:|--:|
| Mac Catalyst (interop build) | 353 | 50 | 0 |
| iPhone FBB64EA5 (interop build, XCUITest gestures, WDA port 8113) | 365 | 38 | 0 |
| iPad 222A93E8 (plain build, WDA port 8112) | 373 | 26 | 0 |
| iPad, the acceptance (interop build) | 4 | 1 | 0 |
| Android emulator-5560 (interop build) | 368 | 35 | 0 |

The iPad runs the acceptance separately: in an interop build (`UIApplicationSupportsMultipleScenes`, for
`Services_TwoWindows`) UIKit refuses programmatic rotation ("the current windowing mode does not allow for programmatic
changes to interface orientation"), which seven rotation fixtures need; the first merged iPad run showed it.

**Device suites before the merge** (full, at `90f58966`, the tree with OW7):

| Device | Passed | Skipped | Failed |
|---|--:|--:|--:|
| Mac Catalyst | 348 | 51 | 0 |
| iPhone FBB64EA5 (iOS 27.0, XCUITest gestures) | 361 | 38 | 0 |
| iPad 222A93E8 (iPadOS 27.2) | 373 | 26 | 0 |
| Android emulator-5560 (API 37) | 365 | 34 | 0 |

Later commits change the library fixtures (a layout wait for the signature's web view on Apple), the interop bench's
oracle, the shipping consumers and `ReactorView.ComponentType` (item 16). Covered by:
- **the acceptance** (`ReactorInterop=true`, `XamlHost_Libraries|Services_TwoWindows`): Mac 5/5; iPhone 4 + 1 skipped;
  iPad 4 + 1 skipped (`Services_TwoWindows`, PENDING-MANUAL); Android 3 + 2 skipped (no second window; the map,
  PENDING-MANUAL);
- **a rerun of every host, service and `XamlHost` fixture** on the iPhone after item 16: 22 passed, 1 skipped, 0 failed.

**Interop bench** (premise 7; 5 pairs, medians, both sides verified):

Three runs per platform of 25 measured iterations each (2 warm-up), medians; ratios are candidate ÷ baseline. Every run
verified every platform text (0 failures) and resolved each service once per component (200).

| Run | rows mount (≤ 1.25) | rows update-all (≤ 1.25) | `ReactorView` ÷ `ReactorPage` mount (≤ 1.10) | `UseService` bytes per render after the first (control) |
|---|--:|--:|--:|--:|
| iPhone r1 | 1.005 | 1.004 | 0.990 | 0 (24) |
| iPhone r2 | 1.010 | 0.949 | **1.116** | 0 (24) |
| iPhone r3 | 0.882 | 0.818 | 1.025 | 0 (24) |
| Android r1 | 1.019 | 1.025 | 0.987 | 0 (24) |
| Android r2 | 1.008 | 1.188 | 0.942 | 0 (24) |
| Android r3 | 1.121 | 1.023 | 0.902 | 0 (24) |
| Mac Catalyst r1 | 1.001 | 0.996 | **1.165** | 0 (24) |
| Mac Catalyst r2 | 0.992 | 1.011 | 0.992 | 0 (24) |
| Mac Catalyst r3 | 1.000 | 1.004 | 0.896 | 0 (24) |

- **Allocations, deterministic in every run**: `XamlHost` rows allocate less than Reactor's `Label` rows (iPhone mount
  1,923,064 B against 1,969,408 B, update-all 225,232 B against 271,632 B; Android 1,767,536/1,813,880 and
  85,720/132,120), and a `ReactorView` mount allocates what the page's does (1,105,912 B against 1,106,104 B on the
  iPhone; Android 1,123,176/1,123,272; Mac 1,111,576/1,111,760; the Mac's rows 2,406,960/2,453,304 and
  499,856/546,256).
- **The two misses** (the host mount on iPhone r2, 1.116, and Mac r1, 1.165, against 1.10) are timing noise on a
  ~3 ms measurement: each platform's other runs are 0.990/1.025 and 0.992/0.896 (earlier 9-iteration runs 0.906, 1.079,
  0.879, 0.980, 1.015), the bytes are equal, and the machine was shared with paired runs and another agent's suites. No
  miss repeats (rule 1), and the medians over the three runs pass every bound.
- **The zero reads' positive control**: the same `GC.GetAllocatedBytesForCurrentThread()` reads around a known
  `new object()` measure 24 B per render, so the hook's 0 B is a measurement. The comparator (`UseState`) also reads 0.
- An earlier 9-iteration iPhone and Android run each missed update-all once (1.308, 1.307), and passed on the next (iPhone
  1.004; Android 1.025): the reason for the 25-iteration runs above.

**Interop bench v2, on `8a7be293`** (the review's bench: 10 mounts per host sample, only verified samples count, an error
line on any failed premise; 3 runs of 25 iterations per platform, each run holding `BENCH_EXCLUSIVE`): **every run passes
every bound**, 0 verification failures, 0 `REACTOR_BENCH_ERROR` lines, 200 resolutions per run.

| Run | rows mount (≤ 1.25) | rows update-all (≤ 1.25) | `ReactorView` ÷ `ReactorPage` mount (≤ 1.10) | `UseService` bytes (control) |
|---|--:|--:|--:|--:|
| iPhone r1 / r2 / r3 | 0.979 / 0.989 / 0.997 | 1.032 / 0.989 / 1.031 | 1.071 / 0.994 / 0.988 | 0 (24) |
| Mac Catalyst r1 / r2 / r3 | 0.998 / 0.989 / 1.010 | 0.998 / 1.001 / 1.014 | 0.996 / 0.916 / 0.993 | 0 (24) |
| Android r1 / r2 / r3 | 1.129 / 0.814 / 1.078 | 1.132 / 1.126 / 1.207 | 1.012 / 0.814 / 1.012 | 0 (24) |

The bytes, identical in every run of a platform: `XamlHost` rows against `Label` rows, mount 1,922,032 / 1,968,376 B
(iPhone), 2,405,928 / 2,452,272 (Mac), 1,766,504 / 1,812,848 (Android); update-all 220,936 / 267,336, 495,560 / 541,960,
81,424 / 127,824; a `ReactorView` mount against a page's 1,101,076 / 1,101,286, 1,106,404 / 1,106,606, 1,153,171 /
1,153,372. Android's rows update-all reads 1.13–1.21 in all three runs (1.02–1.19 before), inside the 1.25 bound with
fewer bytes on the `XamlHost` side; the per-sample time is the native views' own (the rows host a MAUI `Label` each), so
it is recorded as a margin to watch, not a miss.

**Paired bench** (the unanimated tree, `paired.py`, 9 quadruplets after 2 warm-ups, rule 1):

- **Against 4f-1's base (`997d8369`), before the merge of 4e-2's final head**: the candidate passes every metric in
  all four runs. Each run's baseline-against-baseline control missed somewhere (Mac run 1 UpdateAll/controls/render, run 2
  UpdateAll/direct/render; Android run 1 Mount/direct/layout, Reverse/controls and direct render, UpdateOne/direct/render,
  run 2 UpdateOne/controls/layout); no miss repeats, so both platforms **pass under rule 1** (`--combine`). The injected
  overhead fails the gate adequately on every reachable metric in every run. UpdateOne and UpdateAll, run 1 / run 2:

  | Metric | Mac Catalyst | Android |
  |---|--:|--:|
  | UpdateAll/controls/render | +2.5% / +0.8% | +3.8% / −0.7% |
  | UpdateAll/direct/render | −0.7% / −0.0% | −14.8% / −7.4% |
  | UpdateOne/controls/render | +4.8% / −4.0% | +21.4% / −17.4% (run 1: noise 53%, T 107%) |
  | UpdateOne/direct/render | −2.3% / +9.2% | +24.3% / −10.7% |
  | every alloc metric | +0.0% | +0.0% |

  Android's first run lost one launch to another agent's `am force-stop` (07:40:17); it was the X arm of warm-up
  quadruplet 0, which `paired.py` relaunched and never counts.
- **Against 4e-2's final head (`861ebb59`), on the merged tree (`486d72db`)**:
  - **Mac Catalyst: the gate passes outright** (candidate, baseline against baseline, and the injection's power on
    every reachable metric). UpdateAll render +2.6% (controls, T 3%) and +0.5% (direct); UpdateOne render −4.9% and
    −1.4%; every allocation metric +0.0%. UpdateAll/controls/render reads +0.8% to +2.6% in all three Mac runs, a small,
    consistent cost within tolerance; the likely source then was the children sync recording what each host was given
    (`Node.Synced`, OW1's detach-first), measured and fixed later (§3.8.2 item 18).
  - **Android: passes under rule 1.** Run 1: the candidate passed every metric; the control missed Reverse/direct
    layout and render (noise up to 47%). Run 2 (the one rerun): **the gate passes outright**. UpdateOne/UpdateAll render,
    run 1 / run 2: UpdateAll controls +6.3% / −28.4%, direct −3.7% / −1.6%; UpdateOne controls +11.9% / −3.5%, direct
    +14.8% / +5.9% (T 30–111%: the emulator shares this machine); every allocation metric +0.0%.
- **After PR #28's review (`8c666489`), Android against `861ebb59`: passes under rule 1, with a trend that was then
  settled.** Run 1 (beside other device runs) missed Reverse/direct/render +24.7%, UpdateOne/controls/layout +28.9% and
  UpdateOne/controls/render +40.8%; the baseline control missed Reverse/controls/layout. Run 2 (a quiet machine) missed
  only UpdateOne/direct/render +23.8% (T 19.3%). No miss repeated (`--combine`). UpdateOne render was positive in both
  runs (controls +40.8% / +67.9%, direct +12.1% / +23.8%), so it was bisected rather than waived (§3.8.2 item 18).
- **The focused UpdateOne leg on the fix (`8a7be293`) against `861ebb59`, under `BENCH_EXCLUSIVE`** (Android, 15
  quadruplets after 2 warm-ups, fastest of 5 per launch, X = 3 µs and 16 B per projection; the machine's only other
  processes were two idle WebDriverAgent runners started hours before, at 0% CPU): **the gate passes outright.**

  | Metric | C vs B | noise s | T | B vs B | X vs B2 | X adequate |
  |---|--:|--:|--:|---|--:|---|
  | UpdateOne/controls/render | −10.6% | 14.6% | 29.3% | ✅ | +358.7% | yes |
  | UpdateOne/direct/render | +3.2% | 33.7% | 67.4% | ✅ | +1030.2% | yes |
  | UpdateOne/controls/alloc | **−17.9%** | 0.0% | 3.0% | ✅ | +9.5% | yes |
  | UpdateOne/direct/alloc | **−17.9%** | 0.0% | 3.0% | ✅ | +9.5% | yes |
  | UpdateOne/controls/layout | −7.8% | 21.8% | 43.6% | ✅ | −5.4% | n/a (no projection) |
  | UpdateOne/direct/layout | +2.3% | 26.2% | 52.4% | ✅ | −2.1% | n/a |

  The three runs together: UpdateOne/direct/render +12.1%, +23.8%, then +3.2% on the fix; controls +40.8%, +67.9%, then
  −10.6%; the allocations +0.006% (the 32 B), then −17.9%.
- **The full paired run on the fix (`8a7be293`) against `861ebb59`, under `BENCH_EXCLUSIVE`** (Android, 9 quadruplets,
  the same quiet machine): **the gate passes outright**, every metric, the baseline control everywhere, the injection
  adequate on every reachable metric. Render: Mount +0.7% / +0.4% (controls / direct), UpdateAll −6.7% / +2.6%, UpdateOne
  −7.5% / −2.2%, Reverse +2.8% / −1.7%. Allocations: Mount +0.3% / +0.7% (OW1's mount records), UpdateAll −9.0% /
  −10.8%, UpdateOne −17.9% / −17.9%, Reverse −0.9% / −8.7% (the per-sync lists the fix no longer allocates).

**Shipping gate**, all 14 legs, before the merge and again on the merged tree (`486d72db`, the C# consumer with
4e-2's final checks: 25 on the iPhone, 24 on the Mac and Android, 22–23 published): pack; headless 12/12; C# 23/23 and XAML 14/14 on Mac Catalyst,
iPhone and Android; NativeAOT on Mac Catalyst and iPhone and trimmed Android (C# 21/21, XAML 14/14); every leg 0 IL
warnings. The consumers gained 4f-1's checks (`XamlHost`'s typed and instance forms, the mount hooks, `UseService`
through the window's services and an explicit scope, the no-scope error, a `ReactorView` declared in XAML). The first
runs of the XAML check found item 16.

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

#### 3.8.6 Known limitations

- **L-1: a property a style set, rolled back after a failed cross-root takeover, becomes a local value** (PR #28 J5). The
  journal records whether a property was set (`BindableObject.IsSet`) and its value, and the undo writes the value back
  with `SetValue` when it was set. `IsSet` is true for a value a style provides too, and MAUI has no public API that tells
  its setter layers apart (style, binding, local), so such a value comes back as a local value: the right value, at the
  manual layer, so a later change to the style no longer reaches that property of that view. It happens only after a
  takeover that failed, from another live owner, of a property the takeover changed.
- **L-2: MAUI can't take a write back after a change notification of it threw.** `BindableObject.SetValueCore` marks the
  property as being set, raises the change, and clears the mark after, without a `finally`
  (`BindableObject.cs` 671–703 at the pinned MAUI): when a `PropertyChanged` handler throws, the mark stays and every later
  `SetValue` of that property on that object is queued for good. The journal records such a write (J2) and the undo's
  `ClearValue` takes it back when the owner had not set the property; a value the owner had set can't be written back.
  Listed for filing (§9).
- **L-3 (fixed, item 23):** without a boundary, a failed root's own pass-end failures went out before its error.
- **L-4 (4f-2, PR #31's verification): after a failed cross-root takeover, a shared behavior configured only by its
  owner's `create` keeps values the takeover's `update` wrote; an owner `update` restores them.** The rollback keeps the
  behavior's identity (the same instance, never re-created, since `create` would replace it) and re-runs the owner's
  declaration, whose `update` is the only thing that can write the owner's values again. Confined to a takeover that
  failed, from another live owner, of a behavior both declarations identify the same way. Pinned by
  `BehaviorTests.L4_AFailedTakeOver_RestoresASharedBehaviorsValuesOnlyThroughTheOwnersUpdate`.

#### 3.8.5 PENDING-MANUAL

- `Services_TwoWindows` on the iPad (the simulator backgrounds the app on `OpenWindow`; decided in §8).
- `XamlHost_Libraries_Map` on Android (needs a Google Maps API key, X4; decision Q5).
- `Retained_DragClaims` on Mac Catalyst (no drag driver, spec 906 §2).
- The WinUI side of SV7 (the linked-source `ServiceReader` compiling against `Reactor`) and the API index's generator
  check: Windows CI.

## 4. 4f-2: behaviors, web views, alerts

### 4.1 Behaviors (BH)

```csharp
public static T Behavior<T, TBehavior>(this T element, Func<TBehavior> create, Action<TBehavior>? update = null, string? key = null)
    where T : ViewElement where TBehavior : Microsoft.Maui.Controls.Behavior;
// and on PageElement, for StatusBarBehavior and page behaviors.
```

- **BH1. Once per native, by key.** A behavior is created and added once per native view and never by a render ⟨B1:
  `.Set` added one per render⟩. Its identity is its `key` when given; without one, its type and its occurrence among the
  element's behaviors of that type (the first `IconTintColorBehavior`, the second, …). Between two renders Reactor keeps a
  behavior whose identity is in both, removes one that is gone and adds one that is new. **Without keys only that guarantee
  holds:** inserting a second behavior of a type before an existing one changes the existing one's occurrence, so it is
  removed and the new one takes its place; the docs say to key behaviors whose position changes.
- **BH2. Order in `Behaviors`.** New behaviors are inserted in declaration order relative to Reactor's other behaviors;
  behaviors the app added itself (in `.OnMount`, or a control's own) are never touched.
- **BH3. Detached at unmount.** `OnUnmount`'s point removes each Reactor behavior from `Behaviors`, which runs
  `OnDetachingFrom` ⟨B1: MAUI never does⟩, before the release. A `PlatformBehavior` also detaches at MAUI's `Unloaded`
  ⟨B1⟩; the removal is idempotent with it.
- **BH4. Late insertion.** A behavior added to a view that is already loaded (a `.Behavior` call added by a later render)
  attaches at once: MAUI invoked a `PlatformBehavior`'s `OnAttachedTo(view, platformView)` synchronously inside the add,
  with and without another `Loaded` subscriber on the view, on iOS and Android ⟨B6⟩ (MAUI's `Loaded` accessor raises a
  late subscriber at once, `VisualElement.cs` 2447–2471). A device fixture keeps it so; Mac in step 0.
- **BH5. Updated in place.** `update(behavior)` runs at mount and whenever the element differs (XH4's rule), writing the
  behavior's properties ⟨B2⟩; a render never recreates it.
- **BH6. A Controls view.** `.Behavior` makes the element a Controls view on the direct registry, as `.Set` does ⟨B1⟩.
- **BH7. Recycled cells.** A reused cell's view keeps its behaviors across items ⟨B1b⟩ and `update` runs with the new
  item's values. On Android a `PlatformBehavior` still detaches and attaches again as RecyclerView detaches and attaches
  the view ⟨B1b, §2.2.9⟩: MAUI's `Loaded`/`Unloaded` contract, documented.
- **BH8. Collisions with Reactor's writes** (narrowed to the evidence). What B3 showed is precedence between a **local
  value and a style's setter**: Reactor writes a declared property as a local value, so a behavior that changes the view's
  `Style` (the toolkit's `InvalidStyle`) can't override it; the style's setters show only for properties Reactor leaves
  undeclared ⟨B3⟩. For a behavior that writes **a local value** itself: Reactor writes a declared property only when its
  declaration changes (an equal render writes nothing, spec 904 §4.14), so the behavior's value holds until the
  declaration next changes and Reactor's replaces it; a behavior that writes `Style` keeps it until Reactor declares a
  style. A property both write is a collision; the docs say to leave it undeclared or to show the state from Reactor
  (`IsValid` read in `update` or subscribed in `.OnMount`). No claim beyond these is made.

Ports: `EventToCommandBehavior` on pages (`Appearing`, `NavigatedTo`, `NavigatedFrom`) maps to Reactor's page lifecycle
(spec 903's `UseNavigationLifecycle`); on views it works as is ⟨B4⟩. `StatusBarBehavior` is a page behavior on iOS and
Android: removing it restores nothing ⟨B5⟩, and on Android 15+ edge-to-edge it shows nothing ⟨§2.2.9⟩. PointOfSale's
`CursorBehavior` is a `PlatformBehavior` and works through `.Behavior`.

### 4.2 HybridWebView (HW)

```csharp
public static HybridWebViewElement HybridWebView(string hybridRoot = "wwwroot", string defaultFile = "index.html",
    Action<string>? onRawMessage = null);
// .Ref(ElementRef<HybridWebView>) for SendRawMessage, EvaluateJavaScriptAsync, InvokeJavaScriptAsync.
```

- **HW1.** A `ControlDescriptor` over MAUI's `HybridWebView`: `HybridRoot` and `DefaultFile` as `Initial` entries, with
  `WithCanUpdate` remounting when either changes (MAUI loads the root once); `RawMessageReceived` reported through
  `PostReport` under XH6's epoch rule; `.Ref` for the methods (spec 904 §2).
- **HW2.** `SetInvokeJavaScriptTarget` through `.OnMount`.
- **HW3.** A message sent after unmount is dropped by MAUI without error ⟨H1⟩; the ref is released at unmount.
- **HW4.** Shown again after removal, the page reloads ⟨H1⟩; `XamlHost(...).Retain()` keeps one across removals (OW3).
- **HW5.** Both registries.

### 4.3 BlazorWebView

Through `XamlHost` (§3.5; spec 902 row 68's ⛔ stands). The docs cover W0 (a Razor SDK project, `HostPage` under
`wwwroot`), W1's scopes (SV8), parameters fixed after start, disposal at removal, and the instance form `XamlHost(view)`
to keep a component's state across removals (a retained factory runs again at each mount: §4.6.2 item 7).

### 4.4 Toast and Snackbar (TS)

- **TS1. No API.** `Toast.Make(…).Show()` and `Snackbar.Make(…).Show()` work from Reactor callbacks and effects ⟨T1, T2⟩.
- **TS2. Anchors are refs.** `Snackbar.Make(…, anchor: ref.Current)` with an `ElementRef<IView>` anchors to a direct or a
  Controls view ⟨T2⟩.
- **TS3. An unmounted anchor** (narrowed, review). Revision 0 said the Snackbar was dismissed; its 4.5 s wait covered the
  Snackbar's 4 s. Measured before expiry ⟨T2b⟩: with a 10 s Snackbar whose anchor Reactor unmounts at 1 s, at 2.5 s it is
  **still shown** (`IsShown` true, no `Dismissed`) on the iPhone, iPad and Android, exactly as with the anchor intact (the
  control), with no error or unhandled exception. On Apple it no longer sits by the anchor at 2.5 s (y 765 on the iPhone,
  against 214 beside the intact anchor). So the promise is only: **no error, and it ends at its duration or the app's
  `Dismiss()`**; the docs say to dismiss it when its anchor goes. Device fixture `Alerts_Toolkit` keeps that.

### 4.5 Tests and gate

Headless: BH1 (keyed and unkeyed identity across renders: an unkeyed insertion before an existing behavior of the same
type replaces it, a keyed one doesn't; mutants: identify by position only, recreate per render), BH2–BH3 (app behaviors
untouched; `OnDetachingFrom` before the release), BH5 (updated in place), HW1–HW3 (events under the epoch rule; `Initial`
entries remount). Device: `Behaviors_Toolkit` (B2–B5 through `.Behavior`; B3's declared-color case documented as BH8),
`Behavior_Late` (B6 through `.Behavior` added by a later render: attached once at the add, detached once at removal, with
an already-attached control behavior untouched), `HybridWebView_Messages` (H1 through the element, both registries),
`Alerts_Toolkit` (T1; T2b with the intact-anchor control), `Blazor_Signature` (§3.5).

Performance: **200 rows each attaching one `IconTintColorBehavior` with a color that changes every update**, through
`.Behavior(create, b => b.TintColor = color)` against the same rows written by hand (`.OnMount` adds the behavior, and
`.Set` writes its `TintColor` from the same changing value on every update); mount and update-all within 1.25×, and
**both sides verified**
after each sample (every behavior's `TintColor` read back equal to the declared color; a mismatching sample fails the run).

### 4.6 As built (4f-2)

#### 4.6.1 Step 0: the premises, re-checked on five platforms

Before any 4f-2 code, §2's rows that 4f-2's rules cite (B1, B1b, B2–B6, T1, T2, T2b, H1, W1, L1; 19 fixtures) ran again
on #30's head (`4d628be7`, plus only CI files at `8165833f`), in a `ReactorInterop=true` build, under `BENCH_EXCLUSIVE`
(`~/.cache/devruns/4f2/runs/char-{android,iphone,ipad,mac}.tap`), and on Windows through `maui-windows.yml` (a new
`interop` dispatch input; runs `48240598680`, `48242106072`, `48243805554`).

- **Android, iPhone, iPad, Mac Catalyst: 19/19 each, every row as §2 records it.** B1: `.Set` adds one per render (4
  after three), a mount-only add stays at 1, Reactor's removal detaches the platform behavior and never the plain one;
  B1b: fresh trees 58 attaches and 14 platform detaches while scrolling (iOS, Mac), reused trees none; B2: the tint
  applied, kept across a source change, blue after the color change; B3: the declared color beats the invalid style; B4:
  the command once per tap; B5: iOS's status bar view stays after the removal, Android shows nothing (`StatusBarColor`
  0), the Mac none; B6: a late plain and platform behavior attach synchronously inside the add, with and without another
  `Loaded` subscriber; T1/T2: shown, dismissed at expiry, no error when the anchor unmounts; T2b: still shown at 2.5 s
  with the anchor unmounted at 1 s (the control likewise); H1: ready, echo, `add(2, 3)` = 5, a send after removal raises
  nothing, shown again the page reloads; W1: the web view's own scope, parameters fixed after start, disposed at removal;
  L1: `MetadataUpdater.IsSupported` true in Debug, `UpdateApplication` re-renders. The Mac's console was locked (the merge
  report's §"Evidence"); these rows don't need frames and all passed.
- **Windows: 14 of 19 as on the other platforms; the five T rows differ** (§4.7).

No premise failed on the four local platforms. On Windows the T rows' premise (TS1: Toast and Snackbar work from Reactor
callbacks and effects) does not hold in Reactor's unpackaged test app; Reactor has no TS code, so this is recorded, and
`Alerts_Toolkit_*` skip on Windows, inventoried (§4.7, §9; the orchestrator's decision).

#### 4.6.2 Deviations from §4.1–§4.5, with the reason

1. **BH5's "whenever the element differs" is XH4's rule as amended (PR #28 H4): `update` runs on every render that
   reaches the element**, an equal declaration's too. A behavior's `update` is an untyped closure like `XamlHost`'s
   updater: one over `this` (a component's `Props`) compares equal from render to render while what it reads changes, so
   equality can't decide. The first test (`BH5_…EvenWhenTheDeclarationIsEqual`) was written to the narrower reading and
   failed on that case; it now pins the amended rule. Never recreated: an update writes the existing instance.
2. **Behaviors are kept per native, not per node** (`ReactorBehaviors`, a `ConditionalWeakTable<VisualElement, …>`), so a
   view another node takes over (a move in either order, a recycled cell) keeps every behavior whose identity both
   declarations share, and a takeover whose declaration has none removes the previous owner's at the mount
   (`BH1_AViewMovedToADeclarationWithoutBehaviors_…`). A retained view's take-back (`Leave`) leaves its behaviors to the
   pass end, which removes them only if no node mounts the view then: removing them at `Leave` recreated them on an
   old-host-first move (mutant BM10).
3. **Identity.** A keyed behavior is identified by its type and key (the same key on two types is two behaviors); an
   unkeyed one by its type and its occurrence among the element's **unkeyed** behaviors of that type, so a keyed one
   never shifts an unkeyed one's occurrence. A key repeated for one type is an `ArgumentException` at the `.Behavior`
   call. **BH1's "replaced", precisely** (PR #31 D3): an unkeyed insertion before an existing behavior
   of the same type doesn't detach the existing instance; the instance keeps its identity (type, occurrence 0), so it
   now serves the inserted declaration (its `update` runs; what it set up at creation stays), and the original
   declaration, now occurrence 1, gets a new instance. The docs keep the keying advice.
4. **Order (BH2).** A new behavior is inserted after the nearest earlier Reactor declaration in `Behaviors`, or before
   the first Reactor behavior already there; kept ones are never moved (moving one would detach and attach it again).
   Behaviors are applied with the modifiers, before `.Set`'s configuration and `.OnMount`, so both see them; at the
   view's unmount they are removed after `.OnUnmount` and before the release (BH3).
5. **The takeover journal (spec 907 §3.8.2 item 21) covers behaviors**: a failed takeover gives the owner its behaviors
   back (the same instances) and removes the ones the takeover attached. Not in §4; the journal's contract required it
   (mutant BM9).
6. **HW1's epoch rule is a helper** (`EpochReports.Post`): the report is posted with the ownership epoch taken when the
   platform raised it (`XamlHostOwner`, XH6) and delivered only if it hasn't moved, to the element that owner declares
   **then** (a render between the raise and the delivery, same item, reaches the new callback). 4f-3's generated
   events can use it.
7. **HW4 and §4.3, precisely:** a factory with `.Retain()` still runs at every mount (XH3), so it keeps a page (or a
   Blazor component's state) across removals only if it returns the app's instance; the README, the element's doc and
   the fixture use the instance form, `XamlHost(webView)`
   (`HybridWebView_Retained`: the page's script state survives a removal and a re-show, no new `ready`).
8. **Hot reload (§6).** Each root's hot-reload pass migrates, before it renders and inside the pass flag the core's
   migration requires, its own live contexts (component, function and memo nodes) **and those of every root below it** (a
   realized cell, a `XamlHost`'s nested tree), which its flush can render synchronously before their own pass runs (PR #31
   M3); one set shared by the reload's passes migrates each context once. The migration's call sits behind WinUI's gate,
   `MetadataUpdater.IsSupported` (PR #31 M4: a feature switch the trimmer folds under NativeAOT, so the
   reflection-bearing migration is removed there, as `ReactorHost.MigrateHotReloadState` is on WinUI; the shipping gate's
   AOT legs are the check, owed at the final head). Tests drive the same pass through an internal entry that bypasses
   only the gate, which no app reaches. No change to the core: the WinUI path (`HotReloadService.UpdatedTypes`) is
   untouched. MAUI has no source map, so there is nothing to invalidate.
9. **The device fixtures, by name.** `Behaviors_Toolkit [controls|direct]` (B2–B4) and `Behaviors_Toolkit_StatusBar` (B5;
   iOS and Android, skipped elsewhere: CA1416); `Behavior_Late [controls|direct]`; `HybridWebView_Messages
   [controls|direct]` and `HybridWebView_Retained` (HW4); `Alerts_Toolkit_Toast` (T1) and `Alerts_Toolkit_Snackbar
   [controls|direct]` (T2b with the intact-anchor control). `Blazor_Signature` is 4f-1's `XamlHost_Libraries_Signature`
   (§3.5), unchanged. `Behavior_Late` and the two HybridWebView fixtures need no library and run in the **default
   suite** on every platform (the test app's `hybrid` root is now a `MauiAsset` of every build); the toolkit fixtures
   run in interop builds (local runs, Apple CI's Mac interop leg, the Windows gate's new interop leg, where
   `Behaviors_Toolkit_StatusBar` and `Alerts_Toolkit_*` skip, inventoried `not-applicable`).
10. **The §4.5 benchmark is the interop mode's `behaviors` leg** (`InteropBench.cs`), built only with
    `ReactorBenchToolkit=true` (it references CommunityToolkit.Maui), so the paired renderers gate builds as before on
    both arms. Both arms write the same changing color on every render (each generation moves every row's color) and
    are verified after each sample.
11. **The shipping gate's consumers** gained `.Behavior` and `HybridWebView` checks (headless; the published C# app).
12. **`run.ps1 -Interop`** (and the workflow's `interop` input) builds the Windows device app with
    `ReactorInterop=true`, which the premise check and the gate's interop leg need.
13. **PR #31's review** (seven Claude dimensions, a gpt-6.1-sol cross-check; 0 critical, 0 high, 14 medium, 9 low), fixed
    in `5432837b` and the rename after it:
    - **M1:** behaviors are reconciled outside the applier's equal-modifiers shortcut, so `template with { … }` (one
      modifiers object) still runs the updates (item 1's rule).
    - **M2:** a first mount that attaches behaviors and then fails (its hook, a later factory that throws or returns
      null, an update that throws) takes back what it attached (`ReactorBehaviors.BeginMount`/`EndMount`): an app-owned
      view outlives the failed mount.
    - **M5:** a failed takeover's undo re-runs the owner's declaration after restoring the instances, so an identity both
      declarations share gets the owner's values back through the owner's `update`; a create-only owner keeps the
      takeover's writes (L-4, §3.8.6, from the verification round).
    - **M2 for pages** (the verification round): a page mount takes the same failed-mount record as a view's, so a page
      whose later behavior factory or update throws doesn't keep the behaviors attached before it.
    - **M6: `OnRawMessage` is `OnRawMessageReceived`** (and the factory's `onRawMessageReceived`), before it ships:
      MAUI's `RawMessageReceived`, WinUI's `OnWebMessageReceived`. §4.2's signature is the approved design; this is the
      shipped name.
    - **M7:** Windows' Toast/Snackbar decision (§4.7).
    - **M3, M4:** item 8. **D1–D4, T1–T3** and the lows: the docs (BH1's "replaced", item 3; the element's and README's
      `XamlHost(webView)`; spec 902's rows 🟡 until §4.6.4 is filled; raw messages are untrusted input; a recycled cell's
      page keeps its script state; Android raises raw messages off the UI thread), and tests (a page behavior dropped by a
      render, failed mounts). T3 (the shipping gate at the head) is owed at the final head.

#### 4.6.3 Tests and mutants

Headless (Release): `Reactor.Maui.Tests` 2452 → 2481 → 2489 after PR #31's review → **2499** with #30's MF1/MF2 and the
verification round (`BehaviorTests` 28,
`HybridWebViewTests` 7, `HotReloadMigrationTests` 4, two README snippet tests), `Reactor.Maui.Engine.Tests` 92. Changed existing tests: the
element census and the look inventory claim `HybridWebViewElement`'s three properties.

Each mutant applied alone in the working tree, `Reactor.Maui.Tests` rebuilt and the three 4f-2 classes run
(`~/.cache/devruns/4f2/mut/mutants.log`):

| Mutant | Result | Tests that turn red |
|---|---|---|
| BM1 recreate per render (every identity new) | killed | BH1 once-per-native, BH1 insertion, BH2, BH3 retained move, BH5, the page test |
| BM2 identity by position only | killed | BH1 insertion (keyed), BH2, the journal test |
| BM3 no detach at unmount (4f-1's behavior) | killed | BH3 (three tests) |
| BM4 detach after the release | killed | `BH3_AtUnmount_…BeforeTheRelease…` |
| BM5 no update in place | killed | BH1, BH1 insertion, BH5, the page test |
| BM6 new ones appended (order ignored) | killed | BH1 insertion, BH2 |
| BM7 the app's behaviors removed too | killed | BH1 moved, BH2, BH3, BH4 |
| BM8 no detach when a takeover declares none | killed | `BH1_AViewMovedToADeclarationWithoutBehaviors_…` |
| BM9 the journal restores no behavior | killed | `AFailedTakeOver_GivesTheOwnerItsBehaviorsBack_…` |
| BM10 a take-back removes at once | killed | `BH3_ARetainedViewMovedBetweenHostsInOnePass_…(old first)` |
| BM11 page: no detach at unmount | killed | the page test |
| BM12 page: no update | killed | the page test |
| HW-M1 `CanUpdate` ignores the root | killed | `HW1_TheRootAndStartFile_…` |
| HW-M2 `CanUpdate` ignores the start file | killed | `HW1_TheRootAndStartFile_…` |
| HW-M3 no epoch check | killed | `HW1_AMessageRaisedBeforeARebind_…` |
| HW-M4 the element captured at raise | killed | `HW1_ARawMessage_IsReportedAfterThePlatformsCallback_…` |
| HW-M5 delivered synchronously | killed | four HW tests |
| HR-M1 no migration | killed | `APassWithAnEditedType_…` |
| HR-M2 the root node only | killed | `APassWithAnEditedType_…` |
| HR-M3 migrated outside the pass flag | killed | `APassWithAnEditedType_…` |
| HR-M4 types without a live runtime | killed | `TheTypesToMigrate_…`, removed with M4's fix (the gate moved to the call: RM4 below) |
| **PR #31's review fixes** (`mut/mutants-review.log`) | | |
| RM1 behaviors back inside the equal-modifiers shortcut | killed | `M1_SharedModifiers_StillRunTheUpdate_…` |
| RM2 no first-mount record | killed | `M2_AFailedFirstMountOfAnAppOwnedView_…` (4 cases) |
| RM2b a failed first mount restores nothing | killed | `M2_…` |
| RM5 the owner's update not re-run after an undo | killed | `M5_AFailedTakeOver_GivesASharedIdentityTheOwnersValuesBack` |
| RT1 a dropped page behavior not reconciled | killed | `T1_APageBehaviorDroppedByARender_…` |
| RM3 migrate only the pass's own root | killed | `ARealizedCellTheParentsFlushRenders_SeesMigratedState_…` |
| RM4 no runtime gate at the call | killed | `WithoutTheRuntimesMetadataUpdates_APassMigratesNothing_…` |
| BM3 again, on the fixed tree | killed | BH3 (three tests) |
| RM2p page mounts without the failed-mount record (verification round) | killed | `M2_AFailedPageMount_…` (`mut/mutants-verify.log`) |

Device mutants (iPhone, interop build, each in a copy of the tree; `runs/dmut/`): **DM1** no detach at unmount:
`Behavior_Late` ×2 ("the plain behavior to detach at the removal" timed out) and `Behaviors_Toolkit` ×2 (3 behaviors
left); **DM2** recreate per render: the same four (a behavior attached per render; `Single()` found two); **DM3** no raw
message reported: `HybridWebView_Messages` ×2 (no `ready`). 3/3 killed. Positive controls: the unmutated tree passes
the same fixtures (§4.6.4).

#### 4.6.4 Devices, benchmarks, shipping gate

**The final gate (code at `39bd07c6`: PR #31's review and verification fixes, #30 merged up to `d286bbbc`).** Every local
run held `BENCH_EXCLUSIVE`; builds and headless tests ran at background QoS.

- **Headless (Release):** `Reactor.Maui.Tests` **2499/2499**, `Reactor.Maui.Engine.Tests` **92/92**. **Release build**
  (`Reactor.Maui.slnx`, split restore and build): **0 warnings, 0 errors**. No change to `src/Reactor.Core` or
  `src/Reactor`.
- **Local devices** (default suites, plain builds, iOS with the host gestures driver; each followed by its interop leg in a
  `ReactorInterop=true` build: `XamlHost_Libraries`, `Behaviors_Toolkit`, `Alerts_Toolkit`; on the Mac also
  `Services_TwoWindows`):

  | Device | Default suite | Interop leg |
  |---|---|---|
  | Android emulator-5560 | **378 passed, 44 skipped, 0 failed** | **9 / 1 / 0** (`XamlHost_Libraries_Map`: no Maps key, Q5) |
  | iPhone FBB64EA5 | **374 / 48 / 0** | **10 / 0 / 0** |
  | iPad 222A93E8 | **386 / 36 / 0** | **10 / 0 / 0** |
  | Mac Catalyst | not run locally (below) | **10 / 1 / 0** (`Behaviors_Toolkit_StatusBar`: iOS and Android only) |

  **The local Mac Catalyst full suite was skipped** by the orchestrator's decision: on this Mac it hangs in
  `Flow_Walk`/`Inclusion_DelegateChain` on MAUI's TemplatedCell2 defect, which predates 4f-2 (#30's `a9fa7e77` hangs too;
  the merge report's bisect) and whose mitigation is #33. **Apple CI's Mac job is the Mac evidence** (below).
- **Windows gate** (gate mode, pull request run `48643884628` at `39bd07c6`): default suite **343 passed, 79 skipped (all
  inventoried), 0 failed**; interop leg **2 passed, 4 skipped** (`Behaviors_Toolkit_StatusBar` and the three
  `Alerts_Toolkit_*`, inventoried `not-applicable`), 0 failed. Earlier: `48413898406` at `ef5750e3`, the same counts.
- **Apple CI** (`maui.yml`, `48643884851` at `39bd07c6`): Mac Catalyst **362 / 60 / 0** and its interop leg **10 / 1 / 0**
  (within the 4200 s limit, no time-out). iOS attempt 1: 351 / 70 / 1, `CollectionView_RefsInItemComponents_FollowTheirCells
  [controls]` ("at least one cell was recycled for another item", the CI simulator's known flake, recorded on 4e-2, 4g-1
  and the merge line; no 4f-2 code runs in it); attempt 2 (`--failed`): the same fixture, the same signature ("item trees 87, recycled cells 0, unmounted trees 0": the
  scroll recycled no cell, so the fixture's premise wasn't met; 14 earlier occurrences in the flake ledger, recorded on
  sync 1, 4g-1 and the merge line). **iOS CI is not counted as evidence here**; the iPhone and iPad local suites are (the
  fixture passes in both). **The `Build and test (macOS)` job hit its 60-minute limit in both attempts**, in the Release
  build of `Reactor.Maui.slnx` after the headless steps (2499 and 92 passed, no warning or error logged before the
  cut); its earlier passes took 39 and 52 minutes, so the job outgrew its limit as the device job did. Not counted as
  evidence; the local Release build (0 warnings, 0 errors) is.
  Earlier: `48413913538` at `ef5750e3`, green (Mac 362/60/0 + 10/1/0, iOS 352/70/0 on attempt 2).
- **Shipping gate** (14 legs, `REACTOR_SHIP_PUBLISH=1` legs included: NativeAOT on the iPhone and Mac Catalyst, trimmed
  Android; packages from `39bd07c6`): **all 14 pass, 0 IL warnings in every leg** (pack; headless 14/14; C# iPhone 28/28
  and NativeAOT 26/26; XAML 14/14 everywhere; C# Android 27/27 and trimmed 25/25; C# Mac 27/27 and NativeAOT 25/25). The
  consumers' 4f-2 checks pass in every leg: `.Behavior` attaches once and updates in place, unmount detaches it, the
  `HybridWebView` element mounts MAUI's control with its handler, a raw message reaches the callback (headless). This is
  T3, and M4's trimming claim: the NativeAOT legs publish with the migration behind `MetadataUpdater.IsSupported` and
  report 0 IL warnings.
- **`Animation_CellsReuse`** (Apple CI attempt 1's Mac failure at `d8d2c4c3`), 5 runs on the Mac on this branch and on #30's
  `d286bbbc`: **10/10 and 10/10** (both variants each run). Not reproduced; with its later CI passes, a load flake.
- **The behaviors leg** (§4.5's budget): 6/6 runs pass (mount 0.885–1.012×, update-all 0.728–1.088×; Android and iPhone,
  `d8d2c4c3`'s code; the review fixes since don't touch the behavior update path's cost: M1 moves the reconcile out of the
  shortcut, which the leg's distinct modifiers never took). **Its positive control** (the candidate's update writing
  nothing, `39bd07c6`'s harness): **every sample rejected by the read-back** (`samples 0`, `pass: false` on mount and
  update-all, 44 verify failures, `run.sh` exit 1): the leg's oracle catches a broken update. **The leg at the final code**,
  from a clean build (`ce9cc16a`, Android): mount 0.979×, update-all 0.877×, 0 verification failures: pass. (The 02:26
  rerun's behaviors legs are void: rsync kept the restored source's older mtime, so MSBuild's incremental build kept the
  positive control's mutant binary; every later bench run deletes `bin`/`obj` first.)
- **4f-1's `hosts/mount` (`ReactorView` ÷ `ReactorPage` mount, bound 1.10; no 4f-2 code on that path): environmental, not
  a regression.** It missed at 1.40× (the positive control's run) and again at 1.19× (rule 1's rerun); #30's
  `04da98a1` missed too (1.24×). Attribution against 4f-1's gated head `57c1119e`, clean Release builds installed side by
  side on emulator-5560 and interleaved A B A B A B in one session:

  | Measured iterations | 57c1119e (4f-1, gated) | 04da98a1 (#30) |
  |---|---|---|
  | 25 (4f-1's interop bench v2 shape, §3.8.4) | 0.994, 1.001, 0.981: pass | 0.982, 0.997, 1.030: pass |
  | 9 (the bench's default; every miss above ran at 9) | 0.993, **1.106 (miss)**, 1.003 | 1.033, 1.043, 1.014 |

  4f-1's own gated head misses at 9 iterations on this emulator today, and both heads pass at 25. A run's ~5 ms sample
  lands in one of two timing modes (3.3–4.2 ms or 4.8–5.1 ms; the A/B's sixth run measured 3.39/3.30), and the median of 9
  can put the two arms in different modes; 25 iterations (4f-1's v2) can't be moved that way by one mode switch.
  **Measurement note (re-baseline):** `hosts/mount` is a 25-iteration measurement (`REACTOR_BENCH_MEASURED=25`), as 4f-1
  gated it; a 9-iteration miss alone is not evidence. Its 1.10 bound stands.
- **Paired renderers gate** (Android, against #30's `2cee7b18d`): the full run passes every candidate metric with the
  injection adequate; the baseline control missed UpdateOne/controls layout and render once. **The rule-1 rerun**
  (focused UpdateOne, 15 quadruplets, X = 3 µs and 128 B per projection, 4f-1's shape): every candidate metric passes, X
  adequate on every reachable metric; its one control miss is UpdateOne/direct/layout (noise s 33.7%; X can't reach
  layout), which passed in the first run. **No metric missed twice: the gate passes under rule 1.** #30's later product
  changes (MF1/MF2) are its own, measured on #30.
- **Signal from `df8fc0c7`** (before the review, not gate evidence): Android 376/44/0 + 9/1/0, iPhone 372/48/0 + 10/0/0.

#### 4.6.5 Known limitations

- **Toast and Snackbar on Windows** (§4.7): unverified in an unpackaged app; a packaged app's measurement is phase 9's.
- **BH8** is a documented collision rule, not code: a property both Reactor and a behavior write is the app's to avoid.
- **A behavior's factory or `update` that throws** is the element's render error (as a modifier's). On a first mount (a
  view or a page) the behaviors attached before it are taken back (PR #31 M2); on an update, those already attached stay
  and the rest of the declaration isn't applied.
- **L-4** (§3.8.6): after a failed cross-root takeover, a shared behavior configured only by its owner's `create` keeps
  values the takeover's `update` wrote; an owner `update` restores them.

### 4.7 Windows: where 4f-2's rules differ

Measured with the premise rows (§4.6.1) and the gate fixtures, on GitHub's `windows-latest` (WinUI-backed MAUI, the test
app unpackaged):

| Rule | Windows |
|---|---|
| BH1–BH7 | as on the other platforms: B1 (4 per render through `.Set`, 1 once, the plain behavior never detached by MAUI), B1b (fresh trees: 60 attaches, 2 platform detaches while scrolling; reused: none), B2–B4 (the tint behavior kept and updated, the declared color beating the invalid style, the command once per tap), B6 (a late `PlatformBehavior` attaches synchronously with its `FrameworkElement`). `Behavior_Late` and `Behaviors_Toolkit` pass. There is no platform reader for the tint or the text color on Windows: the behaviors' own properties are the oracle there |
| BH (StatusBarBehavior) | iOS and Android only (CA1416); `Behaviors_Toolkit_StatusBar` skips, inventoried `not-applicable` |
| HW1–HW5 | as on the other platforms (H1: ready after 1.9 s, the echo, `add(2, 3)` = 5, a send after removal raises nothing, the page reloads when shown again). `HybridWebView_Messages` and `HybridWebView_Retained` pass |
| §4.3 (BlazorWebView) | W1 as on the other platforms (rendered after 6.1 s on the runner) |
| **TS1–TS3** | **don't hold in an unpackaged app.** Without the toolkit's opt-in, `Toast.Make`/`Snackbar.Make` throw `InvalidOperationException` ("call `UseMauiCommunityToolkit(options => options.SetShouldEnableSnackbarOnWindows(true))`"). With it, `Show` throws `ArgumentNullException` inside the toolkit (`AppNotificationListing.IsListedAsync`, `Enumerable.Any` over a null notification list), and still does when the app first calls `AppNotificationManager.Default.Register()`. Reactor has no TS code; the README and spec 902 say so. **Decided (the orchestrator, option a):** a documented Windows limitation; `Alerts_Toolkit_*` run in the Windows gate's interop leg and skip there, inventoried `not-applicable` ("CommunityToolkit defect on unpackaged Windows, pending upstream"), so the gate shows the exclusion. Measured: it throws inside the toolkit in an unpackaged app; a packaged (MSIX) app is unmeasured (phase 9's list). §9 |
| §6 (hot reload) | L1: `MetadataUpdater.IsSupported` is false in the CI app (launched without a debugger or `DOTNET_MODIFIABLE_ASSEMBLIES`), so `TypesToMigrate` gives none there; `UpdateApplication` still re-renders. An edit applied by an IDE is spec 908 WH1's PENDING-MANUAL |

## 5. 4f-3: the MAUI wrapper generator (WG)

### 5.1 Decision: a MAUI mode of the existing generator

| Option | For | Against |
|---|---|---|
| A. Extend `Reactor.Wrappers.Generator` with a MAUI mode, chosen per target | one attribute vocabulary (`Reactor.Wrappers.Abstractions`, framework-neutral); one source-map interception; spec 058's resolved decisions (partial-fill records Q2, parameterized factories Q6, the static factory host Q1, process-wide registration) carry over | the emitter is WinUI-shaped (53 WinUI-type mentions in `WrapperGenerator.cs`): the MAUI emitter is a second emitter |
| B. A separate MAUI generator assembly | independent | two attribute surfaces or one shared anyway; duplicated source-map logic; drift |

**A.** Model building (attributes, include and exclude, naming, factory parameters, slots, source map) is shared (as built: §5.5.2 item 27); emission
splits by target (`WrapperGenerator.Maui.cs`). The assembly stays `netstandard2.0`; `Reactor.Maui`'s package carries it in
`analyzers/dotnet/cs` (as `Reactor.Analyzers`, `Reactor.Maui.csproj` 64–65). The WinUI emitter is unchanged; its output for
its corpus stays byte-identical.

### 5.2 The target model (blocker 4)

The validation set has two kinds of target ⟨X1⟩, and the MAUI mode handles both:

| Kind | Examples ⟨X1⟩ | Element record | Handler |
|---|---|---|---|
| **Visual**: derives from `Microsoft.Maui.Controls.View` | `SfSegmentedControl`, `SfTextInputLayout`, `SfShimmer`, `SfCircularChart`, `SKCanvasView`, `Map`, `Expander` | derives from `ViewElement` (modifiers apply) | `ControlDescriptor<TElement, TView>` (exists; `TView : View`) |
| **Non-visual**: a `BindableObject` that isn't a `View`, created by the app and placed in a parent control's collection | `DoughnutSeries` (`PieSeries` < `ChartSeries` < `Element`), `Pin` (`Element`), `SfSegmentItem` | derives from a new MAUI `ObjectElement` (no `ViewModifiers`, no visual tree) | a new **`ObjectDescriptor<TElement, TObject>`** (`TObject : BindableObject`): the same `Property`/`OneWay`/`Initial`/`Event` entries as `ControlDescriptor`, no modifiers, no release |

**The engine contract for non-visual children.** An `ObjectElement` mounts a native that is not an `IView`. It may be the
child only of a **collection slot** (below) of a visual parent; anywhere else the engine reports an error naming the
element. Its native is never inserted into a layout, never bridged, never measured, and never released (it has no
handler): its unmount only removes it from the collection. Ownership epochs, refs and keys work as for views.

**Slots.** A target's members become slots by their declared type:

- **WG7a. `View` slots** (`SfTextInputLayout.Content`, `LeadingView`, `TrailingView`; `SfShimmer.Content`, `CustomView`):
  one child element, **always mounted as a Controls view** ⟨X2: SfTextInputLayout doesn't see an `Entry` wrapped in a
  `ContentView`, which is what bridging a direct view into a `View`-typed slot makes⟩. The engine contract: a slotted
  children strategy declares per slot `RequiresControls`; the engine then mounts that slot's child through the hybrid
  handler's `MountAs(…, direct: false)` (spec 905 §2.11's backend choice), so a direct-capable element (an `Entry`) becomes
  its Controls form; a component or group child resolves to its single host element, which is mounted the same way (a
  slot with more than one host element is an error naming the slot); the backend choice is part of the slot, so it never
  changes on update. Elements with no Controls form can't fill such a slot (an error naming both).
- **WG7b. `IView` slots** (`Expander.Content`, `Expander.Header` ⟨X1⟩): one child element mounted on whatever backend it
  chooses; a direct view goes in as itself, since an `IView` slot accepts any `IView`.
- **WG7c. Collection slots** (`SfCircularChart.Series`, `SfCartesianChart.Series`, `Map.Pins`, a segmented control's items
  when declared as children): `[WrapCollection(nameof(Series))]`, for a **getter-only** collection property ⟨X1:
  `Series` is a `ChartSeriesCollection` with no setter⟩. Children are `ObjectElement`s (or views, for a collection of
  views); the strategy never replaces the collection: it applies the keyed child diff as `Insert`, `RemoveAt` and `Move`
  (or `RemoveAt` + `Insert` when the collection has no `Move`) on the existing instance, in the minimal steps the core's
  keyed diff yields; unkeyed children reconcile by position.
- **WG7d. Templates** (`DataTemplate` members) are excluded unless annotated; a `[WrapTemplate]` member takes a Reactor
  render function through spec 904's item-template machinery (as built: child roots of the element, §5.5.2 item 22).

### 5.3 Rules

- **WG1. Targets.** A non-abstract class with a public parameterless constructor, deriving from `View` (visual) or from
  `BindableObject` but not `View` (non-visual, emitted only when annotated `[GenerateReactorObject(typeof(T))]`); anything
  else is REACTORGEN001, whose message names the three bases.
- **WG2. Inheritance cutoff.** Bindable properties declared below `View`, `Layout`, `ContentView` and `TemplatedView`
  (visual) or below `Element` (non-visual), and below a vendor base (`SfView`, `SfContentView`, `ChartSeries`) only when
  annotated; `ViewModifiers` covers MAUI's own.
- **WG3. CLR-only members** (`BlazorWebView.HostPage` ⟨X1⟩) are excluded unless annotated `[WrapOneWay]` or `[WrapInitial]`.
- **WG4. Process-wide registration** (decision Q4, mirroring spec 058's Pattern A). `ElementHandlerRegistry` gains a
  process-wide layer (`ElementHandlerRegistry.RegisterShared`) that the generated element's static constructor calls. The
  lookup order is a root's exact registration, the root's derived-type registration, then the shared layer's exact and
  derived ones, so a root's own override still wins. **A registration made after an earlier lookup is seen**: the core's
  `HandlerTable` caches derived-type lookups with a generation (`HandlerTable.cs` 22–43); the shared layer has its own
  generation, and a root's lookup that fell through to it records both, so a later shared registration invalidates it.
- **WG5. Controlled values are annotated.** `[WrapControlled(nameof(SelectedIndex), Event = nameof(SelectionChanged),
  Value = "NewIndex")]` (as built: `ChangedEvent` and `Arg`, §5.5.2 item 23). WinUI's `{P}`/`{P}Changed` pairing stays as a fallback but finds nothing in the validation set
  ⟨X1⟩; a two-way default without an annotation is an info diagnostic, never inferred.
- **WG6. Echoes: an armed, consumable, epoch-bound match** (R3; WinUI's value-diff arm, spec 047 §8.3:
  `ArmExpectedEcho`/`ShouldSuppressEcho`, `ReactorState.PendingEchoMatch`). X2 and X2b show why a write scope isn't
  enough: on iOS the `SelectionChanged` for Reactor's own write arrives later, outside the write (`inWrite False`, after
  load ⟨X2b⟩), as does the one for a selection set at creation ⟨X2⟩; on Android it arrives inside the write ⟨X2b⟩. The rule:
  - **Arm only on Reactor's own write**, and only when the write changes the control (its read-back differs from the value
    written; an equal value raises nothing and arms nothing). The arm is a one-shot predicate on the written value, owned
    by the entry and the node's epoch (XH6).
  - **Consume on the first matching echo**: the first change event whose value equals the armed value is dropped and the
    arm cleared, whether it arrives inside the write (Android) or later, outside it (iOS). It is consumed **once**: a second
    event with the same value reports.
  - **A mismatch clears it**: the first event with a different value is the user's (it superseded the pending write); the
    arm is cleared and the event reports.
  - **Epoch-bound**: an unmount, a rebind, a native replacement or a new write (which re-arms with its own value) discards
    the arm.
  - **Never a blacklist** of the last value Reactor wrote: the user may legitimately select it again.
- **WG8. Events.** `EventHandler` and `EventHandler<T>` events become `On{Event}` callbacks with the args' public
  properties or the args (WinUI's `WrapEvent` projections), reported synchronously through the live element, or through
  `PostReport` under XH6's epoch rule when the target raises them during layout or from a background thread.
- **WG9. AOT.** No reflection in emitted code; the descriptor is the trim root (spec 058 §9).
- **WG10. Diagnostics.** WinUI-specific analyzers (`WrapEventAnalyzer`'s routed-event checks) skip MAUI targets;
  MAUI-specific ones report a two-way default without `[WrapControlled]` (info), and a `WrapAfterParent` member whose
  dependency isn't another `WrapAfterParent` member (warning).
- **WG11. Writes that need a parent** (blocker 5). `[WrapAfterParent(nameof(ItemsSource))]` and
  `[WrapAfterParent(nameof(SelectedIndex), After = nameof(ItemsSource))]` mark entries whose writes must wait for the
  control's first non-null `Parent` ⟨X2: `ItemsSource` set unparented throws on Android⟩. X2b measured the shape such a
  write takes: on a fresh `SfSegmentedControl`, `ItemsSource` and `SelectedIndex = 2` written in one turn at its first
  `ParentChanged` (handler not yet connected) were **exception-free on iOS and Android, in both orders**, and left
  `SelectedIndex` 2 with three segments ⟨X2b⟩. The rules:
  - **Ordering.** Deferred entries are written in one turn at the first non-null `Parent`, dependencies first (`After`),
    otherwise in declaration order; non-deferred entries are written at mount as today.
  - **Latest value.** If the element updates before the parent arrives, only the latest declared value of each deferred
    entry is written then (one write per entry, never a replay of the history).
  - **Cancellation by epoch.** The pending writes belong to the mount that scheduled them: an unmount, a remount or a
    native replacement before the parent arrives cancels them (the epoch check of XH6), and a later parent of a retired
    native writes nothing.
  - **Subscriptions.** The `ParentChanged` handler is added once per mount, removed after it fires and at unmount,
    whichever comes first.
  - **Failures.** A deferred write that throws is reported to the element's error boundaries (`ReportError`), never into
    MAUI's `ParentChanged` callback; the entries after it in the same turn are skipped and the error names the member.
  - **Echoes.** The change events those writes raise are Reactor's own and don't report (WG6), inside the write (Android)
    or after load (iOS) ⟨X2b⟩.

### 5.4 Validation set and tests

Generated wrappers, each with a device fixture on all four: `SfSegmentedControl` (controlled, WG6, WG11's deferred items
and selection, Android included), `SfTextInputLayout` (`View` slots, WG7a: the layout's `Text` follows a direct-registry
`Entry` child), `SfShimmer` (two `View` slots), `SfCircularChart` with generated `DoughnutSeries` children (WG7c: a series
added, removed, moved and its data replaced), `SKCanvasView` (`PaintSurface`; XH9's size rule), `Map` with generated
`Pin` children (WG7c; Android PENDING-MANUAL, decision Q5), CommunityToolkit's `AvatarView` and `Expander` (WG7b: a direct
view as `Header`; `IsExpanded` with `ExpandedChanged`).

Headless: snapshot tests per target (the emitted source); the WinUI generator's tests unchanged and its corpus's output
byte-identical; a compile test of every generated wrapper against the real packages; the engine contracts against fakes:
an `ObjectElement` outside a collection slot errors; a `RequiresControls` slot mounts a direct-capable child as Controls
(mutant: let it choose); a collection slot's diff applies `Insert`/`RemoveAt`/`Move` on the same collection instance
(mutant: replace the collection; the getter-only fake rejects a set); WG4's registration after a lookup is resolved
(mutant: cache forever) and a root's own registration still wins; WG6 (R3: Reactor's write armed and its echo consumed once
inside the write and, through the stub, outside it after load; a mismatched event reports and clears the arm; a write
that changes nothing arms nothing; an arm dies with a rebind; **accepted user input 0 → 1 → 0 delivers both changes**, the
regression case; mutants: a last-written blacklist (red on 0 → 1 → 0), a write-scope-only rule (red on the late echo),
an arm that isn't consumed (red on a repeated user value), an arm that survives a rebind); WG11 (deferred writes in
dependency order at the first parent, the latest value only, cancelled by an unmount before the parent, the handler gone
after it fires and after an unmount, a throwing write reported with the member named; mutants: write at mount, replay
every value, keep the handler, throw into the callback).

### 5.5 As built (4f-3)

#### 5.5.1 Step 0: the premises, re-checked on five platforms

Before any 4f-3 code, the §2 rows 4f-3's rules cite (X1, X2, X2b, X3, X4, and N3 for XH9's size rule) ran again on #31's
head (`777cea4e`), in a `ReactorInterop=true` build, under `BENCH_EXCLUSIVE` (`~/.cache/devruns/4f3/runs/char-*.tap`), and
on Windows through `maui-windows.yml` (run `48719379559`, `Characterize_Iop_X|Characterize_Iop_N3`, interop).

- **Android 10/10, iPhone 11/11, iPad 11/11, Mac Catalyst 11/11, Windows 11/11; every row as §2 records it.** X1: the
  census unchanged (no `{P}`/`{P}Changed` pair on any target; two-way defaults only `ShowHelperText`, `ExplodeIndex`,
  `IsVisible`, `Lines`). X2: `SelectedIndex = 2` from code raised `SelectionChanged(2)` inside the write on every platform;
  the initial selection's event arrived later, outside the write (iOS, iPadOS, Windows after load; the Mac before load,
  `phase created`; Android never, its in-write event having fired before the handler was subscribed); `SfTextInputLayout.Text`
  followed an `Entry` that is its content (`'typed'`) and not one wrapped in a `ContentView` (`''`); on Android
  `ItemsSource` set before a parent still throws `NullReferenceException` (`SegmentViewHelper.GetEffectiveFlowDirection`).
  X2b: the first-parent write is clean on all five; the selection's event inside the write on Android, outside it
  (after load) on iOS, iPadOS and Windows, outside it before load on the Mac. X3: with a height `PaintSurface` at mount and
  after Reactor's height change; without one 0 high and never painted. X4: MapKit mounts, moves to the region and
  disconnects at removal (iPhone, iPad, Mac); Android not run (it crashes without a key, decision Q5). N3: the collapse
  in stacks, a star row's size.
- **Windows, new:** X2's `ItemsSource` before a parent doesn't throw; the selection's late event is iOS's. X4: the map
  mounts (`MapHandler` over `MapControl`, 752 × 240) and disconnects at removal, but `MoveToRegion` leaves
  `VisibleRegion` empty (no visible region without a map service key on the runner), so the generated `Map`'s fixture
  checks its pins, not the region.
- **A citation corrected, the rule unaffected:** §5.2 says `SfCircularChart.Series` has no setter ⟨X1⟩. It has one
  (`SeriesProperty` is bindable, and X1's census lists `Series` among the bindable collections, not as getter-only). WG7c
  never sets a collection, so the rule holds as written; `Map.Pins` is the validation set's getter-only collection.

No premise failed.

#### 5.5.2 Deviations from §5.1–§5.4, with the reason

1. **WG2's vendor-base annotation is a cutoff, and the default includes the vendor bases.** `InheritanceCutoff =
   typeof(SfView)` (on `[GenerateReactorWrapper]` and `[GenerateReactorObject]`) stops the walk at a vendor base. The
   default surfaces every property declared below MAUI's `View`, `Layout`, `ContentView`, `TemplatedView` (and the
   compatibility `Layout`), or below `Element` for a non-visual target, vendor bases included: `DoughnutSeries` needs
   `ChartSeries`'s `ItemsSource`, `XBindingPath` and `YBindingPath`, and `SfSegmentedControl` `SfView`'s `Padding`.
2. **WG5's info diagnostic (REACTORGEN030) reads only targets compiled from source.** A two-way default is the
   `defaultBindingMode` argument of `BindableProperty.Create` in a static initializer; for a referenced assembly that is
   IL, which a source generator can't read. The validation set is all referenced packages, so it reports none (X1: none
   of its two-way defaults is a value a port controls). `MauiGeneratorTests.ATwoWayDefault_IsREACTORGEN030_AndStaysOneWay`
   covers a source target.
3. **WG5: a controlled value that is `null` in the element leaves the value to the control** (no write, no arm), the
   meaning of `null` everywhere else in a generated element. MAUI has no `Optional<T>`.
4. **WG6: the mount's write runs once events are wired, armed** (`DescriptorEntry.Wired`). Every other entry still writes
   before events are wired. Written before the wiring, Android's in-write event for the mount's write had no subscriber,
   so its arm outlived it and swallowed the next event with that value (found by
   `ArmedEchoTests.AWriteThatChangesNothing_ArmsNothing`). Written after, both Android's in-write echo and iOS's late one
   are consumed.
5. **WG8: on the render thread a report is synchronous; from another thread it is posted under XH6's epoch** (a rebind
   drops it). MAUI has no "during layout" signal, and SkiaSharp's `PaintSurface` (raised during a draw) must run inside
   the event: its surface is only valid there. `HandlerContext.Report(Action<TElement>)` is the public form.
6. **WG7a/WG7b: an empty single slot that Reactor never filled is left alone.** A slot syncs `null` only after Reactor put
   a view there; otherwise the control's own content stays (`AvatarView` fills its `Border.Content` with its initials;
   writing `null` at mount erased them). Found by the `AvatarView` snapshot and `Wrappers_Avatar`.
7. **WG4 is two tables, not one cache.** `ElementHandlerRegistry.Get` consults the registry's own `HandlerTable` (exact,
   then derived types) and then the process-wide one (`RegisterShared`, `RegisterSharedForDerivedTypes`). Each table
   caches its derived-type lookups under its own generation (`HandlerTable.cs` 22–43), and no result is cached across the
   two, so a registration after a lookup is seen and a root's own registration wins; the core is unchanged.
8. **WG7c: each collection slot is one declared child** (a group of its children), so keys are per slot and the core's keyed
   diff matches them within it. The native sync keeps the longest run of items already in order where they are and
   moves the others (`Move` on an `ObservableCollection<T>`, else `RemoveAt` + `Insert`), so a sync takes
   present − LIS moves, the minimum; a first sync appends in order. The views a generated wrapper gives a collection slot
   go in as they are.
9. **WG11's pending writes belong to the mount, not to its rebind count.** An unmount, a remount or a native another
   mount took over cancels them (as §5.3 lists); a rebind (a recycled cell showing another item before its first parent)
   keeps them, and the latest item's values are written (`AfterParentTests.ARebindBeforeTheParent_…`). The unmount
   cancels only its own mount's writes.
10. **CLR-only members (`[WrapOneWay]`, `[WrapInitial]`) write only a non-`null` value**, so an undeclared member never
    overwrites the control's default; such a member can't be cleared back to `null` from Reactor.
11. **No source map and no per-member fluent modifiers on MAUI.** Reactor.Maui has no `ReactorSourceMap` (spec 010), so the
    MAUI mode emits no interceptor; the factory (named after the control) and `with` set members, and the shared
    `ViewModifiers` apply. The WinUI mode's source map and `{Element}Extensions` are unchanged.
12. **Release tracking.** `Reactor.Wrappers.Generator` has no `AnalyzerReleases` files: it isn't its own analyzer package
    and its project suppresses `RS2008` (`Reactor.Wrappers.Generator.csproj`). The new ids are listed in the README and
    here: REACTORGEN030 (info), REACTORGEN031 (warning), REACTORGEN032 (warning), REACTORGEN033 (error), REACTORGEN034
    (warning); REACTORGEN001 has a MAUI message naming the three bases.
13. **WG10:** the WinUI-only analyzers (`WrapAlias`, `WrapContent`, `WrapControlled`, `WrapConvert`, `WrapElementSlot`,
    `WrapLifecycle`, and `WrapEvent`'s `Enables` check) skip MAUI targets; the generator reports a WinUI-only attribute on
    a MAUI target as REACTORGEN032, and `[GenerateReactorDescriptor]` (WinUI's descriptor-only mode) too. The
    `Include`/`Exclude` analyzer accepts a MAUI target's event names, which select its callbacks.
14. **Names.** An attribute on the record binds names in the record's scope, where the factory is named after the control,
    so `nameof(SfSegmentedControl.SelectedIndex)` names the factory: the README says to name the control through an alias.
    The tests name the `Map` wrapper `MapViewElement`: `MapElement` is a MAUI Maps type.
15. **The descriptors share their entries** (`DescriptorEntries.cs`): `ControlDescriptor`'s `Property`, `OneWay`,
    `Initial`, `Controlled` and `Event` moved there unchanged in behavior, beside `ControlledArmed`, `AfterParent` and the
    non-visual `ObjectDescriptor`.

16. **WG7a covers the slot's whole subtree, not only its child.** Every host anywhere under a Controls-view slot mounts
    as Controls (`ReactorRoot.ControlsSlotAbove`); the envelope chooses again below any other slot. `SfShimmer`'s
    `ShimmerDrawable.DrawCustomViewChildren` walks its `CustomView`'s children and casts each to `View`: a direct `Label`
    inside the Controls stack crashed Android at the first draw (`InvalidCastException`, iteration `runs/iter1-android`).
    A static count of live slotted hosts gates the walk, so a tree without a generated wrapper pays nothing
    (`WrapperSlotTests.ControlsViewSlot_MountsItsWholeSubtree_AsControls`). Alternatives considered: a
    per-slot opt-in (`[WrapSlot(Subtree = true)]`), or the child-only rule with a documented "wrap it in a Controls
    view" note. **Decided (orchestrator, PR #34 review): approved.**
17. **WG7b: a direct view goes into an `IView` slot through its host view** (`Props.AsView`, the `DirectViewHost` Reactor's
    Controls-only containers already use), not as itself. The toolkit's `Expander` declares `IView` but handles only a
    `View` (`OnHeaderPropertyChanged`: `newValue is View`), so a direct header was never displayed; the device oracle
    now checks the header is laid out. The direct view stays direct. Alternative considered: WG7b mounts its child as
    Controls (WG7a), losing the direct path for `IView` slots that do handle it. **Decided (PR #34 review): approved.**
18. **WG8: generated handlers are held for the control's lifetime** (`HeldHandlers.Hold`, a weak table keyed by the
    control). `Expander.ExpandedChanged` is raised through a `WeakEventManager`, which holds a handler weakly: the
    generated lambda was collected and the user's change stopped reaching the element (Windows gate `48736575666`,
    `Wrappers_Expander [controls]`). `HeldHandlerTests` covers it with a positive control that an unheld lambda is lost.
19. **`Wrappers_Map` on Windows checks the mount, an insert and the removal of the map with its pins (emptied after
    MAUI disconnected it, item 20), then skips** (`windows-skips.tsv`, not-applicable): removing a pin from a connected
    `Map` crashes a Windows app (§9, X4b, X4c; runs `48730194121`, `48732142262`). **Decided (PR #34 review): the skip
    stands once a plain-MAUI repro without a Reactor root exists** (`Characterize_Iop_X4c_PlainMapPins`, §9). The `Move`
    question is resolved by item 24: `[WrapCollection(Move = false)]`, which the `Map` declarations use.

20. **A host's unmount empties its collection slots once its release completes** (`ReactorRoot.ClearCollectionsWhenReleased`,
    review H3, H4), so its items leave the control's collection as §5.2's "its unmount only removes it from the
    collection" says, once per host rather than once per item, and only from a disconnected control. A release
    "completes" when MAUI disconnects the native: at once for a view without a handler, at its `Unloaded` for a loaded
    view (`RemovedViews.Release`'s deferred path), at the pop for a page's content. The clear runs only if the unmounted
    host still owns its native then (`MountRecords.MayRelease`): a remount of the same native, in the same pass or before
    the disconnect, keeps the replacement's items. Only the collection slots are touched (`ISlotLayout.ClearCollections`),
    and only the items Reactor put there (item 25). A native MAUI never disconnects (`HandlerDisconnectPolicy.Manual`, an
    app that keeps it) keeps its items. Found by the shipping gate's headless check on Apple CI (`48736585239`); emptied
    before the release, the Windows gate's `Wrappers_Map` crashed (runs `48765310707`, `48765335076`, `48765361876`), and
    a pass-end clear after `Release` returned (this item's first form) still ran before a loaded view's deferred
    disconnect (review H3). Tests: `CollectionSlot_TheHostsUnmount_EmptiesTheCollection_Once_AfterTheRelease`,
    `CollectionReleaseTests` (the deferred release; a same-native remount), the device `Wrappers_Map` recording
    `Handler == null` at each removal (mutants M23, M29, M30).
21. **WG6's arms are a queue per native** (review H1). Each write arms its value, in order, within the mount's epoch; a
    change event consumes the arms up to and including the first that matches it (a control that coalesces its late
    echoes raises only the last), and one that matches none is the user's: it is reported, and the outstanding arms are
    dropped. One arm per native (the first form) reported the first of two late echoes when two writes preceded them
    (`ArmedEchoTests.TwoWrites_BeforeTheirLateEchoes_ReportNothing_AndTheUsersSelectionAfter_Reports`, M25).
22. **WG7d's template views are child roots of the element** (review H2; `ControlDescriptor.Template`, `TemplateEntry`): as
    a list's cells, each view renders its item in `HandlerContext.CreateChildRoot`, so contexts and services above the
    element reach it and its errors reach the element's boundaries; the render function is guarded (a throw goes to the
    boundary, not into the control's binding); a view rebound to another item renders it on the same tree (state kept);
    a `null` item unmounts its tree, and every tree unmounts with the element. The first form (`ReactorTemplates.Create`,
    a standalone `ReactorView` per item) had none of this and is removed (`TemplateSlotTests`, M26–M28).
23. **Attribute vocabulary** (review M2, M3, M4). `[WrapControlled]` names the event with `ChangedEvent` (the WinUI mode's
    member; the first form's `Event` synonym is removed) and the argument with `Arg` (as `[WrapEvent]`); `Events` and
    `Deferred` on a MAUI target, and the WinUI mode's `GenerateModifiers`, `ObjectProperties`, `RegisterAssembly` and
    `[WrapEvent(Enables)]` when set, are REACTORGEN032. An annotation naming something that doesn't exist, or a property
    that can't be surfaced as asked, is **REACTORGEN033** (an error naming the failing part); a `[WrapOneWay]` naming no
    settable property stays REACTORGEN006's (the analyzer), one diagnostic per mistake. The MAUI mode's attributes and
    arguments on a WinUI target (`[WrapCollection]`, `[WrapTemplate]`, `[WrapInitial]`, `[WrapAfterParent]`,
    `InheritanceCutoff`, `WrapControlled.Arg`) are **REACTORGEN034** (a warning); the WinUI output is unchanged
    (`MauiOnlyAnnotations_OnAWinUITarget_AreREACTORGEN034_AndChangeNoOutput`).
24. **`[WrapCollection(Move = false)]`** (review M6; decision 4): a slot whose owner mishandles `ObservableCollection.Move`
    syncs a reorder by `RemoveAt` + `Insert` (the run of items in order still stays). The `Map` declarations use it:
    MAUI's `Map.PinsOnCollectionChanged` clears a moved pin's `Parent` (X4b). The default keeps WG7c's `Move`.
25. **A collection slot places only the items Reactor put there** (review M7): items the control or the app added
    (pins from an `ItemsSource`) are never moved or removed, by a sync or by the host's unmount.
26. **The descriptors share their core and the reconciler's LIS** (review M10, M11): `DescriptorCore` holds the entries,
    WG11's writes and the order of a mount, an update and an unmount; a control descriptor adds the modifiers. The
    collection sync uses the core reconciler's `ChildReconcilerShared.ComputeLISInto`.
27. **What the two modes share** (review M9; §5.1 A's "model building is shared", corrected): the attribute vocabulary and
    its parsing helpers (`CommonOptions`, `ParseControlled`, `ToStringSet`) and the name-based type tests
    (`DerivesFrom`); model building is per mode (the WinUI mode's `CollectMembers` and the MAUI mode's
    `ClassifyMauiMember` classify different member shapes), and emission is per mode. The WinUI corpus guards the WinUI
    output (byte-identical at the final head).
28. **XH6's epoch is one type** (review M13): `MountEpoch` replaces `XamlHostOwner` (`XamlHostTicket`, `EpochReports`), and
    `HandlerContext.Report` posts through `PostReport` with the epoch check.
29. **WG7a's walk is kept and measured** (review M12): a per-node link fixed at creation can't follow a keyed child that
    moves between slots (its backend must follow the slot it fills now), so the walk up the slotted ancestors stays,
    gated by the process-wide count. `REACTOR_BENCH_MODE=wrappers` measures it (§5.5.4).
30. **Non-visual elements take refs** (review L6): `ObjectElement` is a ref target, `.Ref(ElementRef<TObject>)` binds its
    object (`ElementRef<T>`'s constraint relaxed from `IView` to a class).
31. **`After` names a member** (review L1): one naming no surfaced member is REACTORGEN033; the emitted names are C#
    literals (`SymbolDisplay.FormatLiteral`).
32. **An older arm needs the control's read-back** (verification V1, X1; refines item 21). The latest arm matches its
    value as before; an older arm matches while the control shows another value (its late echo arrives while a later
    write shows) or shows the latest write's value (per-write late echoes of 1 → 2 → 1, the first echo of 1 being the
    oldest arm's: `PerWriteLateEchoes_…`). On a control that never raises an event for Reactor's writes, the user
    choosing an earlier written value finds the control showing it and not the latest write's, and is reported
    (`ArmedEchoTests.OnAControlThatNeverEchoes_…`). A coalesced echo of 1 → 2 → 1 consumes the oldest arm and leaves
    two, which can't swallow a later choice of 2. A native keeps at most `MaxArms` (8) arms, a new write dropping the
    oldest (`TheOutstandingArms_AreBounded`). With more than eight writes before their per-write late echoes, the first
    echo whose arm was dropped matches no arm when the values are distinct: it is reported and clears every arm, so the
    rest of that burst is reported too. With alternating values it matches a later write's arm and consumes the arms up
    to it, so the burst's last echoes find none and are reported.
33. **A template view is the element's from its first bind** (verification V2; refines item 22). Views a template
    creates are tracked once they hold a tree, not at creation (a view created before another and bound after still
    unmounts with the element); a replaced template (a render function made anew each render) ends its views' trees,
    and a view of a replaced template renders nothing when bound again (`TemplateSlotTests`).
34. **A child that crosses a Controls-view slot's edge mounts again** (verification V3; refines item 29). A slotted
    host's child declared at a Controls-view slot before and at another slot now (or the reverse) is replaced, even when
    it is the same element object (the child diff's identity skip and `Update` both ask), so its subtree takes its new
    slot's backend (`WrapperSlotTests.ControlsViewSlot_ACachedKeyedElement_MovedAcrossTheSlotsEdge_…`).
35. **`[WrapOneWay]` on an object wrapper** (verification V4): REACTORGEN006 (`WrapOneWayAnalyzer`) reads
    `[GenerateReactorObject]` too, so a name that isn't a public settable property of the target is reported once.
36. **A remount ends a pending collection clear** (verification V5, V6; refines item 20). The clear a deferred release
    waits for is registered by native (`PendingCollectionClears`); `MountRecords.Claim` cancels it, so the
    `HandlerChanged` subscription no longer keeps the old host node alive while the native lives on (the test's
    weak-reference oracle: held while waiting, collected after the remount;
    `CollectionReleaseTests.ARemountBeforeADeferredReleasesDisconnect_…`). The ownership check at the disconnect is
    still needed (verification X2): a `HandlerChanged` subscriber ahead of the clear can mount the native again inside
    the same dispatch, and the claim's unsubscribe doesn't reach the in-flight multicast
    (`ARemountInsideTheDisconnectDispatch_KeepsTheReplacementsItems`).

#### 5.5.3 Tests and mutants

- **Generator** (`tests/Reactor.Maui.Wrappers.Tests`, 149): `WinUICorpusTests` (96 WinUI inputs whose goldens #31's
  generator recorded: the WinUI emitter's output byte-identical, diagnostics included, at the final head);
  `MauiSnapshotTests` (the ten acceptance declarations; the compile filter's positive controls); `MauiGeneratorTests`
  (WG1–WG11, REACTORGEN001 and 030–034, the review's M1–M6 and L1); `MauiAnalyzerTests` (the WinUI-only analyzers
  silent on MAUI targets, each firing on a WinUI stub; Include/Exclude on MAUI; `[WrapOneWay]` on an object wrapper); `ReadmeWrapperSnippetTests` (the
  README's fenced block compiled through the generator, its old CS0119 as the positive control). A one-off differential
  run of the 209 WinUI generator and analyzer tests against #31's generator gave the same results (129 files and 8
  diagnostics byte-identical; a one-character emitter mutant: 206 lines differ).
- **Engine** (`tests/Reactor.Maui.Tests/WrapperEngineTests.cs`): `WrapperSlotTests` (16: WG7a's Controls subtree, a cached keyed element crossing the Controls slot's edge, WG7b's
  host view, WG7c's keyed sync on the existing collection with `Move` and without, Reactor's own items only, 400 seeded
  random syncs against an independent bound, the non-visual placement error), `CollectionReleaseTests` (the deferred
  release, a same-native remount, a remount before the deferred disconnect and one inside it), `TemplateSlotTests` (6),
  `SharedRegistrationTests` (3), `ArmedEchoTests` (15),
  `AfterParentTests` (6), `ReportTests` (3), `SlotOwnershipTests` (1), `HeldHandlerTests` (2), `ObjectRefTests` (1).
- **Devices** (`WrapperFixtures.Libraries.cs`, `ReactorInterop=true`): `Wrappers_Segmented`, `_TextInputLayout`,
  `_Shimmer` and `_Expander` on both registries, `_Chart`, `_Canvas`, `_Map` (pins' `Parent` after a reorder; the map's
  removal records `Handler == null` at each pin's removal), `_Avatar`; on-demand `Characterize_Iop_X4b_MapPinMove` and
  `Characterize_Iop_X4c_PlainMapPins` (no Reactor root); the shipping gate's apps use generated wrappers on both
  registries (`Shared/Wrappers.cs`).
- **Mutants** (headless, each in a copy; `~/.cache/devruns/4f3/mut/results.md`): M1–M15, M16b, M17, M17b, M18–M33 and
  G1–G14 killed; M16 (no ownership check when the parent arrives) survives as an equivalent mutant: the unmount's cancel
  already removes a retired native's pending writes. Verification round 1: V1a, V1b, V2a–V2c, V3a–V3c, V4, V6, V6c and
  V5b+V6c killed; round 2: X1a (the latest-write disjunct dropped) killed. V5b (no ownership check at the disconnect)
  is killed by the reentrant remount (X2), not equivalent as round 1 claimed. Device mutants DM1–DM6 killed (§5.5.4).

#### 5.5.4 Devices, benchmarks, shipping gate

Verification round 1, head `57db475c` (the Android legs and the iPhone default leg at `d5416695`, one `global::`
qualifier earlier): Android 378/44/0 and interop 21/2/0; iPhone, on a fresh simulator, 374/48/0 twice and interop 23/0/0
(#31's head on that simulator, between the two: 361/48/13 in the drag and pointer fixtures, with the host-gesture driver
and the interaction code identical at both heads); iPad 386/36/0 and 23/0/0; Mac Catalyst 361/61/0 (no hang) and 23/1/0;
Windows gate ×4: 343/79/0 + 14/5/0 three times, once 342/79/1 (`Entry_InputBeforeRender [controls]`, a fixture that also
fails on 4g-3's branch); shipping gate 14 legs, 0 failures, 0 IL warnings. The paired renderers gate against `777cea4e`
passes on Android and on Mac Catalyst under rule 1 (one candidate miss each, cleared by the one rerun; the report's
table, with the two runs another agent's device session overlapped and that were run again).

Review round, code head `ab186631` (later commits: an on-demand fixture's steps and the README test's file access):

| Platform | Default suite | Interop leg (`ReactorInterop=true`, `Wrappers_` included) |
|---|---|---|
| Android (emulator-5560) | 377 / 44 skipped / 1 failed (`CarouselView_Fling [direct]`, a gesture flake; isolated reruns 3/3) | 21 / 2 / 0 (`Wrappers_Map`, `XamlHost_Libraries_Map`: PENDING-MANUAL without a key) |
| iPhone | 369 / 48 / 5 (`Interaction_DragDrop_*`, `Interaction_Matrix`: the simulator's drag sessions: interleaved runs at #31's head fail the same way, 1 of 3 clean there and 1 of 4 at the head) | 23 / 0 / 0 |
| iPad | 386 / 36 / 0 | 23 / 0 / 0 |
| Mac Catalyst | 361 / 61 / 0 | 23 / 1 / 0 |
| Windows (`maui-windows.yml`, `gate=true`, ×3 at `192436c6`: `48894710349`, `48894734365`, `48894757199`) | 343 / 79 / 0 each | 14 / 5 / 0 each, no crash or hang |

- **The Wrappers_ iteration** on all four (14/14 each), X4c included: on iPhone and Mac a plain page's map keeps its pins'
  `Parent` through `RemoveAt` and loses it on `Move` (§9).
- **Device mutants** (first round, iPhone unless named, each killed by its fixture's oracle): DM1 a write-scope-only echo
  rule, DM2 the deferred writes at mount (Android), DM3 WG7a's child choosing its backend, DM4 an empty slot written, DM5
  a direct view set as itself in an `IView` slot, DM6 handlers not held.
- **Shipping gate** at `ab186631` (`REACTOR_SHIP_PUBLISH=1` legs included): 14 legs, 0 failures, 0 IL warnings; the
  package carries the generator in `analyzers/dotnet/cs` and the attributes in every `lib/` folder.
- **WG7a's walk** (`REACTOR_BENCH_MODE=wrappers`, 1000 direct labels updated, 9 measured samples per arm, read back):
  Android 6.15 ms with no slotted host, 6.01 ms with a wrapper mounted elsewhere (0.98×), 6.32 ms inside a wrapper's slot
  (1.03×); Mac Catalyst 104.6, 104.0 (0.99×) and 102.7 ms (0.98×).
- **Benchmark (first round).** The paired Android renderers gate against #31's head (`777cea4e`), rule 1: the candidate
  passes 24/24 in both runs (`4b6389f9`, then `4254935f`), the injection is detected on every reachable metric, and the
  B-vs-B control missed one metric per run, a different one each time: pass. The spec sets no generated-wrapper bound.
- **Mac Catalyst:** a first local full run (at `e05cbba2`) hung on MAUI's `TemplatedCell2` marshal failure (the known
  hang; mitigation in PR #33); the runs since completed.

#### 5.5.5 Known limitations and PENDING-MANUAL

- **Maps on Android: PENDING-MANUAL** (decision Q5): without a Google Maps key the app crashes in the Maps SDK (X4), so
  `Wrappers_Map` skips on Android, inventoried.
- Template members (`[WrapTemplate]`) render each item in a child root of the element (item 22); a new render function
  replaces the template, so pass a cached one. No validation-set control needed one (headless only).
- REACTORGEN030 can't see a referenced assembly's two-way defaults (item 2).
- **Maps on Windows:** removing a pin from a connected `Map` crashes the app (MAUI, §9); Reactor removes a map's pins only
  after MAUI disconnected it (item 20), but an app that changes the pins of a shown map on Windows meets MAUI's crash.
- **No per-member fluent modifiers on MAUI** (item 11, review M4): set members through the factory or `with`; the shared
  `ViewModifiers` apply. **Phase 9:** emit `{Element}Extensions` for the MAUI mode as the WinUI mode does.

## 6. The developer loop (L)

**What works ⟨L1⟩:** on the iOS simulators in Debug the runtime supports metadata updates, Reactor.Maui's handler is
registered, and `UpdateApplication` re-renders every live root. Spec 902 row 138's 🟡 stands until an IDE's edit is
seen on a device (4g).

**As built in 4f-2** (§4.6.2 item 8, the Windows column in §4.7): the gap below is closed.

**The gap.** WinUI's `HotReloadService` passes the updated types to the core's `MigrateHooksForHotReload` (spec 049 §6:
state of an edited record type migrated), invalidates the source map's static facts, and offers a reset. MAUI's
`HotReload.UpdateApplication` ignores `updatedTypes` (`Engine/HotReload.cs`), so an edited state record keeps its old
shape. **Proposal (4f-2):** pass the updated types through the same core path (`HotReloadState`, already shared), with a
headless test per spec 049 case. Small.

**Templates.** There is no `dotnet new` template for a Reactor MAUI app (`dotnet new list` shows MAUI's own; WinUI's
`reactor` template ships in the Windows App SDK pack). **Proposal: defer to phase 9** (packaging), because a template
pins package versions that don't exist until the packages publish, and the template pack's home (this repo or MAUI's) is
a release decision. Until then the README's quick start and `samples/maui/Reactor.Maui.Sample` serve.

## 7. Decisions, with evidence

The orchestrator's decisions on revision 0's questions are Q1–Q8 (header table). The design's own:

- **D1. Spec 902 row 135 is corrected:** WinUI has `XamlHost` and `XamlPage` (`XamlInterop.cs` 56–87,
  `docs/guide/xaml-developers.md`), not only `InlineUI`.
- **D2. One API, WinUI's** (Q3): `XamlHost` with WinUI's shape on both renderers; the typed overload is additive on both
  (WinUI's in 4g). MAUI's default releases the hosted view (XH3) because a MAUI view holds platform resources until its
  handler is disconnected; `.Retain()` is WinUI's never-release behavior, opted into.
- **D3. OW changes the engine for every handler** ⟨N7, N10⟩: the release invariant is false today through the public
  descriptor API, and cross-parent moves need the old parent to let go first.
- **D4. App-owned views are ancestor-safe through MAUI's own `Manual` policy** ⟨N9⟩, set while hosted and restored after,
  the mechanism 4e-1's drag lease uses; skipping Reactor's release alone protects only a leaf.
- **D5. Deferred native work is epoch-bound** (B1, spec 906 OW2): stale work reaches neither item.
- **D6. `.OnMount`/`.OnUnmount` are WinUI's.**
- **D7. Hosts end at MAUI's disconnect, never at `Unloaded`** ⟨V2, N8⟩, remount on reconnect, and stay unmounted after an
  explicit `Unmount()`; `ReactorPage` included (Q2).
- **D8. Services are ready before anything renders** (B3): hosts mount only with a `ServiceScope`, the window's on MAUI ⟨S1⟩;
  no silent root fallback; a provider change remounts; cleanups run before the scope is disposed (`Window.cs` 572–593).
- **D9. Behaviors are a keyed modifier**, not `.Set` ⟨B1⟩; late insertion attaches at once ⟨B6⟩.
- **D10. Toast and Snackbar need no API** ⟨T1, T2, T2b⟩; HybridWebView gets an element; BlazorWebView stays `XamlHost` ⟨W1⟩.
- **D11. The generator gets a MAUI mode** (§5.1) with visual and non-visual targets, collection, `IView` and Controls-only
  slots (§5.2), annotated controlled values ⟨X1⟩, deferred writes ⟨X2, X2b⟩ and a process-wide registration (Q4).
- **D12. Templates wait for phase 9**; the hot-reload gap closes in 4f-2 (§6).

## 8. Questions, closed

Revision 1's two remaining questions were decided with the approval of revision 2:
1. **Two windows:** the Mac's measurement (step 0) is the evidence for `Services_TwoWindows`; the iPad's row is
   PENDING-MANUAL (on the simulator `OpenWindow` backgrounded the app, S2).
2. **`ReactorWindow(root)` defers its first mount to its connection** (SV3), with a CHANGELOG note, as `ReactorPage`'s (Q2).

(Revision 1's third question, `.Retain()` setting `Manual`, was answered by R1: the policy is a shared, counted claim.)

## 9. Pending approval (issues worth filing upstream)

- **dotnet/maui:** a removed-but-loaded view's deferred `DisconnectHandlers` (`Window.cs` 761–768 has the same pattern
  for pages) can hit a view re-added before its `Unloaded`; worth a note for MAUI's own window-page path. (Draft only;
  Reactor's case is fixed by OW.)
- ~~**dotnet/maui:** N8, if step 0 finds MAUI's cause (Q1).~~ Step 0 found Reactor's cause (§3.8.1); nothing to file.
- **dotnet/maui (BlazorWebView), found in 4f-1:** on iOS and Mac Catalyst, a `BlazorWebView` disconnected while its first
  navigation is in flight crashes the app: WebKit still calls the handler's `WebViewNavigationDelegate.DecidePolicy`,
  which calls `BlazorWebViewHandler.UrlLoading` → `VirtualView` ("VirtualView cannot be null here",
  `IOSWebViewManager.cs` 281–303, `BlazorWebViewHandler.cs` 92–93; `DisconnectHandler` only calls `StopLoading`). Seen
  when `XamlHost_Libraries_Signature` failed early and the runner replaced the page (iPhone and Mac,
  `runs/lib-iphone.tap`, `runs/lib-mac.log`). A null-checked `UrlLoading` (cancel the navigation) would fix it. Not yet reproduced
  without Reactor: a plain-MAUI repro (replace the window's page right after showing a `BlazorWebView`) is the filing's
  first step. Reactor's
  release is the same disconnect MAUI performs at a pop, so there is nothing for Reactor to work around; the fixture
  prints its failure before the teardown so the crash can't hide it.
- **CommunityToolkit.Maui:** `TextValidationBehavior` keeps `InvalidStyle` once the text is valid when no `ValidStyle` is
  set ⟨B3 baseline⟩; `StatusBarBehavior` doesn't restore the status bar when removed ⟨B5⟩.
- **Syncfusion.Maui.Toolkit:** `SfSegmentedControl` raises `SelectionChanged` for its initial `SelectedIndex` after load,
  outside any write ⟨X2⟩; on Android, setting `ItemsSource` before the control has a parent throws
  `NullReferenceException` in `SegmentViewHelper.GetEffectiveFlowDirection` ⟨X2, §2.2.9⟩ (a write at the first parent is
  clean, X2b).
- **dotnet/maui (Maps):** on Android a `Map` without an API key crashes the app from the main looper ⟨X4⟩; a managed
  error at handler creation would let apps contain it.
- **dotnet/maui (bindable properties), found in PR #28's round 3c:** `BindableObject.SetValueCore` sets
  `BindableContextAttributes.IsBeingSet`, calls `SetValueActual` (which raises `PropertyChanged`), then clears the flag, with
  no `finally` (`BindableObject.cs` 671–703): a handler that throws leaves the flag set, and every later `SetValue` of that
  property on that object is queued in `DelayedSetters` and never applied (L-2). A `try`/`finally` would fix it.
- **CommunityToolkit.Maui (Windows), found in 4f-2:** in an unpackaged Windows app with
  `SetShouldEnableSnackbarOnWindows(true)`, `Toast.Show()` and `Snackbar.Show()` throw `ArgumentNullException` from
  `AppNotificationListing.IsListedAsync` (`Enumerable.Any` over the null list the notification manager returned), with or
  without `AppNotificationManager.Default.Register()` (§4.7; `maui-windows.yml` runs `48242106072`, `48243805554`). Not
  yet reproduced without Reactor (a plain unpackaged MAUI app calling `Toast.Make(...).Show()` is the filing's first
  step); the toolkit documents only the packaged setup. A null check, or a documented packaged-only requirement, would
  fix it.
- **dotnet/maui (Maps), found in 4f-3:** `Map.PinsOnCollectionChanged` sets `Parent` on the `NewItems` and then clears it
  on the `OldItems`, so an `ObservableCollection.Move` on a connected map's `Pins` leaves the moved pin's `Parent` `null`
  (iPhone and Mac; X4b in a Reactor root, and **X4c without one**: a plain page holding the map,
  `Characterize_Iop_X4c_PlainMapPins`); `RemoveAt` + `Insert` keeps it. Clearing first would fix it. Reactor's `Map`
  declarations reorder by `RemoveAt` + `Insert` (`[WrapCollection(Move = false)]`).
- **dotnet/maui (Maps, Windows), found in 4f-3:** changing a connected `Map`'s `Pins` crashes the app (0xC000027B).
  **It reproduces without Reactor** (X4c, a plain page with no Reactor root): after an `Insert` in the middle, a
  `RemoveAt` crashes (`maui-windows.yml` run `48883300136`); on a map with no insert, a `RemoveAt` passed and an
  `ObservableCollection.Move` crashed (run `48879722682`). X4b in a Reactor root crashed at the same `RemoveAt` after an
  insert (runs `48730194121`, `48732142262`). A disconnected map's pins can be removed (`Wrappers_Map`'s removal of the
  map, Windows gate). On the runner `MoveToRegion` also shows no visible region (an observation).
- **Syncfusion.Maui.Toolkit, found in 4f-3:** `SfShimmer` casts its `CustomView`'s children to `View` when it draws
  (`ShimmerDrawable.DrawCustomViewChildren`), so any `IView` that isn't one crashes the draw (`InvalidCastException`).
- **CommunityToolkit.Maui, found in 4f-3:** `Expander` declares `Header` and `Content` as `IView` but displays only a
  `View`; its `ExpandedChanged` is a weak event, so a lambda subscribed to it alone is collected.
- **dotnet/maui (BlazorWebView):** `Microsoft.AspNetCore.Components.WebView.Maui`'s targets fail with MSB4057 in a project
  without the static web assets SDK ⟨W0⟩; a clear error would help.

## 10. Out of scope

- `XamlPage` on MAUI (pages go through spec 903's navigation).
- A declarative Toast or Snackbar element.
- Windows (4g): WinUI hosts' `Services`, the typed `XamlHost` overload on WinUI, Windows' runs of every fixture.
- `dotnet new` templates (phase 9).
