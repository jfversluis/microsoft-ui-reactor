# Spec 907: MAUI interop and extensibility (phase 4f)

Phase 4f lets a Reactor MAUI app use what the MAUI ecosystem already has: any MAUI view inside a Reactor tree
(`Native<TView>`), Reactor inside an existing MAUI app (`ReactorView`), the app's dependency-injection container
(`UseService<T>()`), behaviors, HybridWebView, CommunityToolkit's Toast and Snackbar, a wrapper generator for third-party
controls, and the developer loop (hot reload, templates). It stacks on the local 4e-2 head (`997d8369`, not yet gated).

**Why a new spec.** Specs 903–906 add Reactor's own features. 4f is the opposite direction: other code's views, services
and lifecycles inside Reactor's tree, and Reactor's tree inside other code. It shares one piece of machinery with the
earlier specs (the engine's release of removed views, spec 900 §5 and spec 901 §16), and §2 shows that piece has to change.

**Status: revision 0, the design for review by both families. Characterization only; no product code.** The fixtures
are committed (`69e0a940`, §2); this spec is the design. Nothing below is built.

| Proposal | Topic | Where |
|---|---|---|
| P1 | `Native<TView>` with WinUI's `XamlHost` shape beside it; Reactor-owned and app-owned views; props-driven updates with a live context for events | §3.1, NV1–NV12 |
| P2 | A removed native is released only if it is still the exact retired mount: identity by object, a mount token, deferred cleanup bound to that token (fixes N7 for every handler) | OW1–OW4 |
| P3 | WinUI's `.OnMount`/`.OnUnmount` on the MAUI renderer: the mount-only hook `.Set` is not | OM1–OM3 |
| P4 | `ReactorView`: WinUI `ReactorHostControl`'s lifecycle (Unloaded never unmounts), plus MAUI's own end-of-life signal (handler disconnected) | RV1–RV8 |
| P5 | `UseService<T>()` in the shared core over a `Context<IServiceProvider?>` the hosts provide: the window's scope on MAUI | SV1–SV7 |
| P6 | `.Behavior(...)`: attached once per native view, updated in place, detached at unmount | BH1–BH6 |
| P7 | HybridWebView as a first-class element; Toast and Snackbar need no API; BlazorWebView through `Native` | §4 |
| P8 | The MAUI wrapper generator as a MAUI mode of the existing generator, emitting `ControlDescriptor`s and a process-wide registration | §5, WG1–WG11 |
| P9 | Dev loop: pass the updated types through MAUI's hot reload (spec 049's migration), verify IDE edits in 4g, templates in phase 9 | §6 |
| P10 | Three PRs: 4f-1 (Native, OnMount, ReactorView, UseService), 4f-2 (behaviors, web views, alerts, dev loop), 4f-3 (generator) | §1.2 |

**How claims are marked.** A claim about device behaviour cites the §2 row that settles it as **⟨Nn⟩**. Code is cited at
Reactor `997d8369` and MAUI 11.0.0 `4e6582f7397a5736bc85984228c549d09a85a1de` (paths under `dotnet/maui`).

## 1. The phase

### 1.1 Scope

From spec 902's inventory (rows 63, 65, 68, 83, 133–136, 138) and its phase-4 plan item 6:

| Item | Spec 902 row | WinUI counterpart | Sub-phase |
|---|---|---|---|
| `Native<TView>`: any MAUI view or XAML content in a Reactor tree | 135 (⬜ 4f) | `XamlHost(factory, updater, typeKey)` and `XamlPage(type, parameter)` (`src/Reactor/Hosting/XamlInterop.cs` 56–87, `Dsl.cs` 1158–1160). **Row 135 says WinUI has only `InlineUI`; that is wrong** (decision D1) | 4f-1 |
| Mount-only hook | 133 ("needs a mount-only hook or a `.Behavior(...)` modifier") | `.OnMount`, `.OnMountAdd`, `.OnUnmount`, `.OnUnmountAdd` (`ElementExtensions.cs` 2949–2986) | 4f-1 |
| `ReactorView`: Reactor inside XAML | 135 | `ReactorHostControl` (`ComponentType`, `ComponentFactory`, `Mount`, `Dispose`) | 4f-1 |
| `UseService<T>()` | 134 (⬜ 4f) | none: WinUI Reactor has no DI hook (no `IServiceProvider` in `src/Reactor` or `src/Reactor.Core`) | 4f-1 (core and MAUI); WinUI hosts in 4g |
| Behaviors | 133 (⬜ 4f) | none (WinUI has no behaviors; `.OnMount` is how WinUI attaches imperative helpers) | 4f-2 |
| HybridWebView (MAUI 9+) | 63 (⬜ 4f) | `WebView2` element | 4f-2 |
| Toast and Snackbar (CommunityToolkit) | 83 (⬜ 4f) | none | 4f-2 |
| BlazorWebView | 68 (⛔, through `Native`; PointOfSale's signature page is 4f's acceptance case) | — | 4f-1 (the acceptance case), 4f-2 (docs) |
| Map | 65 (⬜ 4f, through `Native` and the generator) | — | 4f-1 (through `Native`), 4f-3 (generated) |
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

1. **4f-1: `Native<TView>`, `.OnMount`/`.OnUnmount`, `ReactorView`, `UseService<T>()`** (§3). The engine change (OW, the
   exact-mount release) lands here, because `Native` with an app-held view is the first built-in way to mount a native
   Reactor has mounted before. The shared core gains `UseService<T>()` and its context (§3.4); WinUI's hosts provide it
   in 4g. Acceptance: PointOfSale's signature page through `Native` (W1), a Syncfusion control and a Map through
   `Native` (X2, X4).
2. **4f-2: behaviors, HybridWebView, Toast and Snackbar, BlazorWebView's docs, the hot-reload gap** (§4, §6). Depends on
   4f-1: `.Behavior` is built on OM's mount and unmount and on OW's ownership; HybridWebView's ref and events on NV's
   live context.
3. **4f-3: the MAUI wrapper generator** (§5). Depends on 4f-1 only (the process-wide registration WG4, and `Native`'s
   slot rules for generated content slots). Can be reviewed in parallel with 4f-2.

### 1.3 WinUI names

Spec 902 §1's rule: where WinUI Reactor has the feature, the MAUI API takes its name and shape; a MAUI-side name or shape
needs a reason here.

| Feature | WinUI Reactor | MAUI renderer (proposed) | Why it differs |
|---|---|---|---|
| A framework view in the tree | `XamlHost(Func<FrameworkElement> factory, Action<FrameworkElement>? updater, string? typeKey)` | the same factory with `View` (`XamlHost(Func<View>, Action<View>?, string?)`), **and** `Native<TView>(…)` (§3.1) | `Native<TView>` adds a typed view, props-driven updates and a live context for events, which XamlHost's untyped updater can't give (decision D2); 4g proposes `Native<T>` for WinUI too |
| A XAML page in the tree | `XamlPage(Type pageType, object? parameter)`: a `Frame` navigated to the page | none | MAUI pages aren't views; a MAUI app pushes a page through Reactor's navigation (spec 903) or hosts a `ContentView` with `Native` |
| Mount-only setup | `.OnMount(Action<FrameworkElement>)`, `.OnMountAdd`, `.OnUnmount`, `.OnUnmountAdd` | the same four, with `Action<View>` | — |
| Reactor inside XAML | `ReactorHostControl : ContentControl` (`ComponentType`, `ComponentFactory`, `Props`, `Mount(Component)`, `Mount(Func<RenderContext, Element>)`, `Dispose`) | `ReactorView : ContentView` with the same members, plus a constructor taking an element | MAUI's `*View` naming (902 row 135); the constructor matches `ReactorPage` |
| Services | — | `UseService<T>()` in the shared core | WinUI has none; 4g gives WinUI's hosts a provider (§3.4) |

### 1.4 Principles

From spec 906 §1.4, unchanged: characterize on devices first; every zero oracle has a positive control; device waits
accept only events after the action; mutation-check the key tests; WinUI stays unchanged unless a type moves to the shared
core, and then it stays source and binary compatible with a byte-identical API index; every feature works on both
registries; a measurement names its driver.

From 4e's lessons, each a rule below:
- **Ownership epochs for recycled cells** (906 OW1–OW4): a native shown by a recycled cell belongs to the item the cell
  shows now; a callback captured for the previous item never runs for the next (NV6).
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
- **Prototypes.** Reactor has no `Native` or `ReactorView` yet. Two prototypes in the fixture assembly perform the step,
  and the logs name them:
  - `ProtoNative(Func<View> Create, Action<View>? Update)`, a `ViewElement` rendered by a public `ControlDescriptor`
    over the factory, with one `OneWay` entry that runs `Update` (WinUI XamlHost's semantics). The descriptor applies the
    element's modifiers, so it is what `Native<TView>` would be built on.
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
  `iphone-n8.tap`, `iphone-x2.tap`, `android-x2d.tap`; `android-x4.tap` is empty because the app crashed (X4).

### 2.1 Rows

| Row | Measure | Predicted (cited) | Feeds |
|---|---|---|---|
| **N1 Lifecycle** | `ProtoNative` creating a `LifeProbe` in a stack, both registries: mount, an equal re-render, a keyed move in the stack, a move to another parent (a remount), removal | MAUI connects a handler when a view joins a connected parent; Reactor disconnects a removed top-most native (`ViewHandler.cs` 318–343) | NV1, NV2, OW |
| **N2 Held instance** | One app-held `LifeProbe` and one `WebView` shown, removed and shown again; the probe moved between two Reactor parents in one render; a `WebView` with `HandlerDisconnectPolicy.Manual` removed and shown again | A disconnected view gets a new handler and a new platform view when it is added again (`ViewExtensions.cs` 31–65 empties the tree) | NV3, OW |
| **N3 Measure** | (a) a hosted label whose text the app changes outside Reactor; (b) a `GraphicsView`, a `WebView` and an empty `ContentView` in a stack, a scroll view's stack and a star row | Reactor's direct layouts measure through MAUI's layout managers | NV8 |
| **N4 Cells** | A `CollectionView` of 80 items in a 400-unit grid row, each item a `ProtoNative` label; scrolled to the end and back; with and without `ReuseItemTrees` | `ReactorCell` remounts per item unless trees are reused (`ItemsHandlers.cs` 253–330) | NV6 |
| **N5 Logical tree** | A hosted label under a stack, a grid, a scroll view and a `ContentView`, both registries: its parents, `Window`, `IsLoaded`, an inherited `BindingContext`, a `DynamicResource` from the app's resources, an implicit style | Bridges are the logical parents of Controls views in direct layouts (spec 905 §2.11.1) | NV7 |
| **N6 Modifiers** | `ProtoNative(...).Margin(30, 10).Semantics(description).AutomationId(…).Opacity(0.5)`, both registries | `ControlDescriptor` applies the modifiers (`ControlDescriptor.cs` 141–154) | NV7 |
| **N7 Moved instance, covered** | N2's move, in a `ReactorPage` on a `NavigationPage`; then a page pushed over it and popped. Positive control: an unmoved probe beside it | — (the question the N2 move raised) | OW |
| **N8 Window page replaced** | A page with a probe and a sibling (plain MAUI; a `ReactorPage` on either registry) replaced as the window's page and shown again; then a child removed | MAUI disconnects a replaced page's handlers once it unloads (`Window.cs` 761–768) | RV4, §8 |
| **V1 ReactorView sizing** | `ProtoReactorView` in a MAUI grid's `Auto` row, its Reactor content growing from 1 to 5 rows and shrinking to 2 | a `ContentView` measures its content | RV5 |
| **V2 ReactorView lifecycle** | `ProtoReactorView` on a pushed page: covered by a push, uncovered, popped; then removed from a plain layout and added back | MAUI disconnects a popped page (`NavigationPage.cs` 1048 for a removed page; the pop path likewise) | RV2–RV4 |
| **V3 Nesting** | Reactor → `ProtoNative` → `ProtoReactorView` → Reactor: does the inner tree see the outer tree's context and window? | separate roots share nothing | RV7 |
| **S1 Services** | A singleton, a scoped and a transient service resolved from `IPlatformApplication.Current.Services`, the application handler's, the window handler's and a view handler's `MauiContext.Services` | MAUI makes one scope per window (`MauiContextExtensions.cs` 47–60; `ApplicationExtensions.cs` (iOS) 113–131 passes it to `CreateWindow` in the activation state) | SV1–SV4 |
| **B1 Behavior attach** | A behavior added in `.Set` and one added once (in `ProtoNative`'s factory): counts after three renders; what a plain `Behavior` and a `PlatformBehavior` see when Reactor removes the view; both registries | `.Set` runs after every mount and update (`Modifiers.cs` 404–409); a `Behavior` detaches only when removed from `Behaviors` (`Behavior.cs` 26–35); a `PlatformBehavior` attaches at `Loaded`, detaches at `Unloaded` (`PlatformBehavior.cs` 43–117) | BH1–BH4 |
| **B1b Behaviors in cells** | B1's behaviors on `ProtoNative` labels in N4's list, both modes | — | BH5 |
| **B2 IconTintColorBehavior** | On a Reactor `Image`, added once: the platform tint; after Reactor changes the source; after the behavior's color changes | — | BH3 |
| **B3 TextValidationBehavior** | DeveloperBalance's `InvalidStyle` on a controlled Reactor `Entry`, with and without a declared `TextColor`; baseline: the same on a plain `Entry` | — | BH6 |
| **B4 EventToCommandBehavior** | `EventName = Clicked` on a Reactor button | — | BH, §4.1 |
| **B5 StatusBarBehavior** | On the fixture's page: what it changes, what removing it restores | CA1416: iOS and Android only | §4.1 |
| **T1 Toast**, **T2 Snackbar** | Presentation (the overlay views), duration, a render while it shows; a Snackbar anchored to a Reactor label (direct and Controls), its events, its anchor unmounted while it shows | — | TS1–TS3 |
| **H1 HybridWebView** | Hosted by `ProtoNative`: the page's ready message, a .NET → JS → .NET echo, `EvaluateJavaScriptAsync`; removed, a send after removal, shown again | `HybridWebViewHandler.cs` 68 serves `_framework/hybridwebview.js` | HW1–HW5 |
| **W0 Build**, **W1 BlazorWebView** | What a BlazorWebView app needs to build. PointOfSale's shape through `ProtoNative`: a root component injecting a scoped and a singleton service; which scope they come from; `Parameters` replaced after start; removal; shown again | — | §3.5, §4.3 |
| **X1 Census** | By reflection: the controls the ports use, their base chain, content property, bindable properties by kind (declared below MAUI's base views), two-way defaults, `{P}`/`{P}Changed` pairs, events | — | WG |
| **X2 Syncfusion** | `SfSegmentedControl` (`SelectedIndex` written from code; when `SelectionChanged` is raised), `SfTextInputLayout` with an `Entry` as its content and wrapped in a `ContentView`, `SfShimmer`, `SfCircularChart` (data replaced); both registries | — | WG6, WG7 |
| **X3 SkiaSharp** | `SKCanvasView` with and without a height: `PaintSurface` at mount, on `InvalidateSurface`, after Reactor changes its height | — | NV8, WG |
| **X4 Maps** | A `Map` with a pin: handler, platform view, `MoveToRegion`, removal | Android needs a Google Maps key | §3.5 |
| **L1 Hot reload** | `MetadataUpdater.IsSupported`, `DOTNET_MODIFIABLE_ASSEMBLIES`, Reactor.Maui's `MetadataUpdateHandler`, and a simulated edit (a static the render reads, then `HotReload.UpdateApplication`) | `ReactorRoot.RerenderAll` (`ReactorRoot.cs` 238–244) | §6 |

### 2.2 Results

§2.2.1–2.2.8 give the iPhone and iPad results; §2.2.9 gives Android's where they differ, and Mac Catalyst's.

#### 2.2.1 Native views under Reactor (N1–N6)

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
`ControlDescriptor` whose `create` returns a cached view does it. `Native` with an app-held view makes it routine. OW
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
again. §8 Q1 asks whether 4f-1 fixes it. RV4 makes it unreachable for
Reactor's hosts either way: a host whose handler MAUI disconnects unmounts its tree, and remounts fresh if reconnected.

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
| T2 | a Material `SnackbarLayout` in the decor view; the same events; the anchor unmounted while shown dismissed it without error |
| H1, W1 | ready in 85 ms, rendered in 155 ms; otherwise identical (the web view's own scope 7, then 8) |
| X2 | **`SfSegmentedControl.ItemsSource` set before the control has a parent throws `NullReferenceException`** (`SegmentViewHelper.GetEffectiveFlowDirection`, from `OnItemsSourceChanged`). The value is stored anyway and the control shows its segments once attached, but the exception escaped `ProtoNative`'s factory as a render error and **nothing in the tree mounted** (the first run's timeout). Set inside a `try`, the rest of X2 matched iOS (`SelectionChanged(2)` inside the write; the text layout and the wrapped `Entry` as on iOS) |
| X4 | **the app crashed**: without a Google Maps API key the Maps fragment throws `RuntimeException: API key not found` on the main looper, where nothing can catch it. `UseMauiMaps` also logs it, caught, at startup |
| L1 | the same; `DOTNET_MODIFIABLE_ASSEMBLIES=Debug` |

**Mac Catalyst: not measured in this revision.** impl-4e's paired Mac Catalyst benchmarks held the Mac for the whole
session (one run measures for about three hours), and a device-test app beside them would have disturbed their timings.
The Mac rows are the first implementation step (§3.6, step 1); §8 Q7 asks whether the design may proceed without them.

### 2.3 What the measurements establish

1. **Hosting a MAUI view works on both registries without bridging work** (N1, N5, N6, X2–X4): MAUI connects it,
   resources, bindings, styles and the window reach it, Reactor's modifiers apply. `Native` is a small handler, not a
   bridge.
2. **The release of removed natives is unsafe once a native can be mounted again** (N7). On Apple platforms a moved view
   is disconnected at its next cover; on Android during the move itself, and Reactor's next removal of it throws. Every
   app-held `Native`, and any descriptor that returns a cached view, needs OW.
3. **A disconnected view comes back rebuilt** (N2, H1, W1): its platform state (a page load, a web view's scripts, a
   Blazor component) is lost. An app-held view that must keep its state needs `HandlerDisconnectPolicy.Manual` and an app
   that disconnects it itself (NV3).
4. **Views without intrinsic size collapse in stacks** (N3, X3): a documented rule with a diagnostic, not a layout change.
5. **Recycled cells call for updates, not remounts** (N4, B1b): reused trees create a hosted view once per platform cell.
6. **`Unloaded` never means done; MAUI's disconnect does** (V2, N8), except for a view removed from a layout, which is
   only unloaded.
7. **The window's scope is the right provider, and it isn't reachable at a host's first render** (S1).
8. **Behaviors need an owner that attaches once and detaches** (B1): `.Set` can't, and MAUI detaches only platform
   behaviors.
9. **Third-party controls' shapes defeat name-based inference** (X1, X2): controlled values, content slots and
   collections need annotations, and a control may raise its change event outside any write.
10. **Third-party code fails in ways Reactor must contain** (X2, X4 on Android): a setter that throws before the control
    has a parent takes the whole tree down unless the error stays with its element, and a platform exception thrown on
    the main looper (Maps without a key) can't be caught at all.

## 3. 4f-1: `Native`, `.OnMount`, `ReactorView`, `UseService`

### 3.1 API

```csharp
namespace Microsoft.UI.Reactor.Maui;

public static partial class Factories
{
    // Reactor owns the view: created at mount, released at unmount (its handlers disconnected, NV2), never reused.
    // `update` runs after creation and whenever this element differs from the last render's (WinUI XamlHost's rule, NV4).
    public static NativeElement<TView> Native<TView>(Func<TView> create, Action<TView>? update = null) where TView : View;

    // Props-driven: `apply` runs after creation and whenever `props` changes (EqualityComparer<TProps>.Default). The
    // context gives event handlers the live props (null once unmounted) and nested Reactor content (NV5, RV7).
    public static NativeElement<TView, TProps> Native<TView, TProps>(
        TProps props, Func<NativeContext<TProps>, TView> create, Action<TView, TProps>? apply = null) where TView : View;

    // The app owns the view: Reactor adds it to the tree and removes it, and never disconnects or reuses it (NV3).
    public static NativeElement<TView> Native<TView>(TView view) where TView : View;

    // WinUI's shape, for ported code: Native<View>(factory, updater) with a type key (NV9).
    public static NativeElement<View> XamlHost(Func<View> factory, Action<View>? updater = null, string? typeKey = null);
}

public abstract record NativeElementBase : ViewElement      // the handler is registered for its derived types
{
    public string? TypeKey { get; init; }                     // a change remounts (NV9)
}
public sealed record NativeElement<TView> : NativeElementBase where TView : View { /* Create or View, Update */ }
public sealed record NativeElement<TView, TProps> : NativeElementBase where TView : View { /* Props, Create, Apply */ }

public sealed class NativeContext<TProps>
{
    public TProps? Props { get; }      // the live element's props: default once unmounted or exiting; after a rebind, the new item's (NV5, NV6)
    public bool IsMounted { get; }
    public ReactorView CreateReactorView(Element content);   // a nested tree that inherits context, window and boundaries (RV7)
    public void ReportError(Exception error);                // to the error boundaries above (HandlerContext.ReportError)
}

public static partial class ViewElementExtensions
{
    // WinUI's mount-only hooks (ElementExtensions.cs 2949–2986), on every view element (OM1–OM3).
    public static T OnMount<T>(this T element, Action<View> action) where T : ViewElement;
    public static T OnMountAdd<T>(this T element, Action<View> action) where T : ViewElement;
    public static T OnUnmount<T>(this T element, Action<View> action) where T : ViewElement;
    public static T OnUnmountAdd<T>(this T element, Action<View> action) where T : ViewElement;
}

namespace Microsoft.UI.Reactor.Maui.Hosting;

/// <summary>A ContentView whose content is a Reactor tree: Reactor inside a XAML page or layout (WinUI's ReactorHostControl).</summary>
public class ReactorView : ContentView
{
    public ReactorView();                                                     // for XAML: set ComponentType or ComponentFactory
    public ReactorView(Element root, ElementHandlerRegistry? registry = null);
    public static readonly BindableProperty ComponentTypeProperty;            // Type; read once, at the first render (RV1)
    public Type? ComponentType { get; set; }
    public Func<Component>? ComponentFactory { get; set; }                    // wins over ComponentType
    public ElementHandlerRegistry? Registry { get; set; }                     // before the first render
    public void Render(Element root);
    public void Mount(Component component);
    public void Mount(Func<RenderContext, Element> render);
    public void Unmount();                                                    // runs every cleanup; a later render mounts fresh
    public event Action<Exception>? UnhandledException;
}
```

```csharp
// Shared core (Microsoft.UI.Reactor.Core.dll), namespace Microsoft.UI.Reactor.Core; WinUI gets it unchanged (§3.4).
public static class ReactorServices
{
    public static readonly Context<IServiceProvider?> Provider;   // what hosts provide (SV2)
    public static IServiceProvider? Default { get; set; }          // the process fallback (SV3)
}
public static class ServiceHooks
{
    public static T UseService<T>(this RenderContext context) where T : notnull;    // throws if not registered (SV1)
    public static T? UseOptionalService<T>(this RenderContext context);
}
// and on the core's ReactorComponent, beside UseState (ReactorComponent.cs's hook shortcuts), so WinUI's and MAUI's
// component classes both get them: protected T UseService<T>(), protected T? UseOptionalService<T>().
```

`ReactorWindow` gains `ReactorWindow(Element root, IActivationState? activationState, ElementHandlerRegistry? registry =
null)` (SV2).

**Ports, mapped:**

| Port pattern | Reactor |
|---|---|
| PointOfSale's signature page (`SignaturePage.xaml` 22–26) | `Native(() => new BlazorWebView { HostPage = "wwwroot/index.html", RootComponents = { new RootComponent { Selector = "#app", ComponentType = typeof(Main) } } }).Grid(1, 0)` with `builder.Services.AddMauiBlazorWebView()`; the page's Clear and Done buttons talk to the component through a singleton both sides get (`UseService<SignatureService>()` and `[Inject]`), instead of `WeakReferenceMessenger` |
| PointOfSale's `ChartView : SKCanvasView` | `Native(new { data }, ctx => new ChartView(), (v, p) => { v.Data = p.data; v.InvalidateSurface(); }).Height(200)` |
| DeveloperBalance's `SfSegmentedControl` | `Native(new { index, onChange }, ctx => { var s = new SfSegmentedControl { ItemsSource = items }; s.SelectionChanged += (_, e) => ctx.Props?.onChange(e.NewIndex); return s; }, (s, p) => s.SelectedIndex = p.index)` in 4f-1; the generated wrapper in 4f-3 |
| eShop's map | `Native(() => new Map(), m => SyncPins(m, pins)).Height(240)` |
| A view model from the container | `var store = UseService<OrderStore>();` |

### 3.2 Rules

#### 3.2.1 Native (NV)

- **NV1. A Controls view, both registries.** A native element is a `ViewElement` rendered by one built-in handler,
  registered with `RegisterForDerivedTypes<NativeElementBase, View>` on both registries; on the direct registry it is a
  Controls view in a direct layout, bridged as any Controls view is ⟨N1, N5⟩. Every `ViewModifiers` member applies to the
  hosted view ⟨N6⟩, after `update` or `apply` at mount and on each update (the descriptor's order: entries, then
  modifiers, then events), so a declared modifier wins over the same property written by them.
- **NV2. Reactor owns a created view.** `create` runs once per mount. At unmount the view is released through the engine's
  release (its handlers disconnected, OW). It is never reused: a remount (key, type key or parent change) calls `create`
  again ⟨N1⟩.
- **NV3. The app owns a given view.** `Native(view)` mounts the object the app holds. Reactor adds and removes it and
  applies the modifiers (clearing them at unmount, so the next host starts clean), and **never disconnects it**: the app
  decides its handlers' lifetime. Shown again later, it comes back as MAUI rebuilds it (new handler and platform view,
  its platform state lost ⟨N2, H1, W1⟩) unless the app set `HandlerDisconnectPolicy.Manual` ⟨N2⟩. The docs say so. A
  different object in the same position remounts. One object shown in two places moves to the last one that mounts it
  (OW1), so an app-held view doesn't belong in an item template; a Debug diagnostic reports an object two nodes that both
  stay mounted claim (two cells, or two places in one render); a move whose old node unmounts in the same pass (N2) is fine.
- **NV4. `update` and `apply`.** `update(view)` runs after creation and on every update where the element differs from
  the last render's, which in practice is every render whose closures capture new values; an element with the same
  closures compares equal and runs nothing ⟨N1⟩ (WinUI XamlHost's "every render" holds for the same reason).
  `apply(view, props)` runs after creation and whenever `props` changes by `EqualityComparer<TProps>.Default`. Neither
  runs for an equal render; neither runs during `create`.
- **NV5. Events read the live element.** A handler wired in `create` reaches the element's current props through
  `NativeContext.Props`, which is `default` once the element is unmounted or exiting (spec 900 §5's `context.Live`
  rule). `create` never captures a render's callbacks directly; the docs show the pattern.
- **NV6. Recycled cells.** In a reused cell tree the native stays and `update`/`apply` run with the new item's values
  ⟨N4⟩. The node's ownership epoch (906 OW1: a rebind, a native change, retirement, unmount, exit start) increments, and
  `NativeContext.Props` reads the element that owns the native now. An event raised during a rebind reaches the new
  item's props, never the old one's callbacks.
- **NV7. The logical tree is MAUI's.** The hosted view's `Parent`, `Window`, `BindingContext`, resources and implicit
  styles come from MAUI's inheritance through Reactor's layouts and bridges ⟨N5⟩. Reactor sets no `BindingContext`.
- **NV8. Size.** A view without an intrinsic size collapses in a stack ⟨N3, X3⟩. Reactor doesn't change MAUI's layout;
  the docs say to give such a view a size or a filling slot, and a Debug-only diagnostic reports a visible native
  element without a size request whose first layout arranged it 0 wide or 0 high (402 × 0 in N3), once per call site.
- **NV9. WinUI's shape.** `XamlHost(factory, updater, typeKey)` is `Native<View>(factory, updater)` with `TypeKey`: two
  hosts update in place only when their type keys match. A changed `TypeKey`, a different `TView`, a different props
  type or an app-held view replaced by another object remounts; a changed `create` delegate doesn't (WinUI's factory runs
  once).
- **NV10. Accessibility.** The hosted view's own semantics are MAUI's; `.Semantics`, `.AutomationId` and the inclusion
  modifiers apply to it like any Controls view ⟨N6⟩ (spec 905 §4).
- **NV11. Refs.** `.Ref(ElementRef<TView>)` binds the hosted view as for any element (spec 904 §2.2); an app-held view's
  ref is released at unmount even though the view lives on.
- **NV12. Errors stay with the element.** An exception from `create`, `update`, `apply` or a hosted control's own setter
  during them is that element's render error: it goes to the error boundaries above it, and without one to the root's
  `UnhandledException`, as any handler's (spec 900 §5). Without a boundary one such throw left the whole Android tree
  unmounted ⟨X2⟩, as any render error does; the docs put an `ErrorBoundary` around third-party content. A platform exception the control throws later on the main
  looper (Maps without a key ⟨X4⟩) is outside Reactor's reach; the docs name it.

#### 3.2.2 Ownership of natives (OW, P2)

Spec 900 §5 says removed views are disconnected, and `ReleaseRemoved` assumes a removed native is never mounted again.
N7 breaks the assumption.

- **OW1. Identity by object.** The engine keeps, per native object, the node that mounts it now (a
  `ConditionalWeakTable<object, MountRecord>` shared by every root, so a native moving between two roots is the same
  object). A mount of an object that another live node mounts is a **move**: the old node gives it up first (removed
  from its parent's native children by object, not released), its epoch increments, and the new node owns it; the old
  parent's later child sync no longer lists it, so it never removes the view from its new parent. That holds whichever
  parent the pass reaches first (N2 reached the old one first; nothing guarantees it). Positions, keys and handlers
  never decide ownership. If gate premise 6 finds the table's cost on every mount, the record moves onto the native
  itself (an attached property on a Controls view, a field on a `DirectView`), keyed the same way.
- **OW2. The exact retired mount.** A release captures the `MountRecord` it retires. It disconnects only if, when it runs,
  that record is still the object's latest and is retired. The deferred path (a loaded view's `Unloaded`,
  `ViewHandler.cs` 325–340) captures the same record and re-checks it at `Unloaded`; a re-mount in between cancels it
  (the handler unsubscribes itself either way).
- **OW3. App-owned natives are never released** (NV3); OW2's record says who owns it.
- **OW4. `HandlerDisconnectPolicy.Manual` stays honored**, and the drag lease (906 DD5) is unchanged: it is a separate
  claim on the same release.
- **OW5. Ghosts.** An app-held view mounted again while its old node plays an exit transition (spec 905 §3.4.5) moves:
  the exit ends at once (its cleanups run, without the release), then the new node mounts it. A Reactor-owned view is
  never mounted twice, so its exits are unchanged.

#### 3.2.3 Mount-only hooks (OM, P3)

- **OM1. `.OnMount(action)`** runs once per native, after the modifiers are applied and before the element's events are
  wired, on every element type. A recycled cell's rebind doesn't run it again (NV6). **`.OnUnmount(action)`** runs once,
  when the native leaves Reactor (unmount, a remount's old native, a retired cell, an exit's end), before the release.
  `OnMountAdd`/`OnUnmountAdd` compose, the existing action first (WinUI's order).
- **OM2. Both registries.** The action takes a `View` (WinUI's takes a `FrameworkElement`), so on the direct registry
  either modifier makes the element a Controls view, the `NeedsControls` rule `.Set` already follows ⟨B1⟩. (An
  `Action<IView>` overload beside it would make a lambda that uses only `IView` members ambiguous.) The docs point at `.Set` only for writes
  that must follow every render.
- **OM3. A throwing action** is reported to the error boundaries above (`ReportError`), never into MAUI's callback; an
  unmount action's failure doesn't skip the release.

#### 3.2.4 ReactorView (RV, P4)

- **RV1. Creation.** `new ReactorView(root)` renders at once, as `ReactorPage` does ⟨V1⟩. The XAML form renders when
  `ComponentType` or `ComponentFactory` is first set and the view has a dispatcher (V1: in the constructor); setting either
  again later re-mounts with the new component (WinUI reads them once at `Loaded`; MAUI's XAML sets properties right after
  construction, so the earliest time is the setter).
- **RV2. `Unloaded` never unmounts** (WinUI #344, ⟨V2⟩): a covered page or a view moved between layouts keeps its tree
  and state, and `Loaded` resumes nothing because nothing stopped.
- **RV3. Explicit end.** `Unmount()` runs every cleanup; a later `Render` or `Mount` mounts fresh.
- **RV4. MAUI's end.** When MAUI disconnects the view's handler (a popped page ⟨V2⟩, a replaced window page ⟨N8⟩, an app's
  `DisconnectHandlers`), the tree unmounts, unless the view's `HandlerDisconnectPolicy` is `Manual`. If MAUI connects it
  again, the tree mounts fresh with the same root element: like every MAUI view that comes back, its state is rebuilt
  ⟨N2⟩. This also keeps a hosted direct tree off N8's broken reconnect path.
- **RV5. Size and dispatcher.** The view measures as a `ContentView` of its content ⟨V1⟩. Its scheduler is its own
  dispatcher, as `ReactorPage`'s.
- **RV6. Window and page.** It provides `MauiContexts.Window` (its `Window`, re-provided when that changes) and
  `MauiContexts.Page` (the nearest page ancestor), so `UseWindowSize`, `UseDialogs` and `UseSystemBackButton` work inside
  it; and `ReactorServices.Provider` (SV2). `ReactorPage` keeps its current behavior; §8 Q2 asks whether it adopts RV4.
- **RV7. Nested in Reactor.** A `ReactorView` created through `NativeContext.CreateReactorView` is a child root of the
  native's node (`HandlerContext.CreateChildRoot`, as list cells are): it inherits context, window, services and error
  boundaries ⟨V3: a standalone root inherits none⟩. A standalone `ReactorView` found inside a Reactor tree (a XAML control
  declared it) stays a separate root; the docs say so.
- **RV8. Errors.** A render or effect error nothing catches raises `UnhandledException` (as `ReactorPage`).

### 3.3 Both registries

`Native` is a Controls view in every registry (NV1). `.OnMount`/`.OnUnmount` make an element a Controls view, as `.Set` does (OM2).
`ReactorView` takes a registry like `ReactorPage`. Each device fixture in §3.6 runs on both.

### 3.4 Services (SV, P5)

- **SV1. One hook, both renderers.** `UseService<T>()` returns the provider's `T` or throws `InvalidOperationException`
  naming the type and the provider in use; `UseOptionalService<T>()` returns `default`. Each resolves **once per component
  instance and provider** (memoized in hook state): a transient isn't recreated per render, and a component sees the same
  instance until the provider changes.
- **SV2. MAUI's provider is the window's scope.** `ReactorWindow` provides `activationState.Context.Services` when given
  the activation state (MAUI's window scope ⟨S1⟩; the overload is what the template and docs use), else its handler's
  `MauiContext.Services` once connected. `ReactorPage` and `ReactorView` provide their handler's `MauiContext.Services`
  once connected (the window's scope ⟨S1⟩). "Connected" is the host's own `HandlerChanged`, never a child's: on Android an
  effect can run before a child view has a handler ⟨S1, §2.2.9⟩, and a view's provider there is a different object that
  resolves the same scope, so hosts compare scopes by what they resolve, never by reference.
- **SV3. Before a scope exists.** Until then a host provides `ReactorServices.Default ?? IPlatformApplication.Current.Services`.
  When the window's scope arrives, the host re-provides it; `Context<T>` already re-renders its readers, and SV1's memo
  re-resolves. A scoped service read in a host's first render therefore changes instance once, from the root's (which
  MAUI resolves silently ⟨S1⟩) to the window's. The docs say to pass the activation state, or to read scoped services in
  effects and callbacks; a Debug diagnostic reports a re-resolution that returned a different instance.
- **SV4. Providers nest.** `ReactorServices.Provider.Provide(scope.ServiceProvider, subtree)` gives a subtree its own
  scope; the app owns that scope's disposal.
- **SV5. WinUI.** The hook and context are core types (`Microsoft.UI.Reactor.Core.dll`), so WinUI compiles them unchanged.
  The component shortcuts live on the core's `ReactorComponent`, where `UseState` and the other shared shortcuts are, so
  WinUI's `Component` has them without a change to `src/Reactor`. Until 4g gives `ReactorHostControl` and `ReactorWindow`
  a `Services` property, a WinUI app sets `ReactorServices.Default`. A component library calls `UseService<T>()` on
  either renderer from 4f-1 on.
- **SV6. No Blazor bridge.** A BlazorWebView's components get services from its own scope ⟨W1⟩, so a scoped service is a
  different instance on each side. State shared with Blazor is a singleton (or the app's own scope); the docs say so.
- **SV7. Compatibility.** New public core types change the API index: both copies regenerate (`mur --regen-api`) and stay
  byte-identical; no existing member changes, so WinUI stays binary compatible without forwards.

### 3.5 The acceptance cases

1. **PointOfSale's signature page** through `Native` (W1's shape, plus PointOfSale's `Ril.BlazorSignatureCanvas` and a
   singleton shared with the Reactor page through `UseService`): the canvas draws, Clear clears it, Done reads its bytes,
   on the iPhone, iPad, Mac and Android. W0's build requirement documented.
2. **A Syncfusion control and a Map through `Native`** (X2's segmented control controlled through `apply` and
   `NativeContext.Props`, its items set in `apply`, which runs before the control has a parent, so on Android inside the
   app's `try` or after attachment until 4f-3's WG11 handles it, and the spurious initial `SelectionChanged` suppressed by
   the app's own comparison until WG6 does; X4's map with pins, which on Android needs an API key in the manifest ⟨X4⟩).

### 3.6 Tests, with the mutant each must catch

**First implementation steps**, before product code; a failing one stops the work for a decision:

1. Every §2 row on Mac Catalyst (§2.2.9: not measured in revision 0), with N7, N8, X2 and X4 first.
2. OW's probe on the current engine: N7 as a headless engine test against the fake renderer, red before OW.
3. The SV3 sequence on a device: a `ReactorWindow` without the activation state reading a scoped service in its first
   render, re-rendered once its window connects (the instance changes once; positive control: with the activation state
   it doesn't).

**Headless** (`tests/Reactor.Maui.Engine.Tests` for the engine with its fake renderer; `tests/Reactor.Maui.Tests` for
Controls objects; every zero oracle has a positive control in the same test):

| Test | Oracle | Mutants |
|---|---|---|
| OW1 move | the same object unmounted by node A and mounted by node B in one pass, **with A's parent synchronized before B's and after it**: released 0 times (positive control: removed without a re-mount, released once); afterwards the object is in B's parent's native children and not in A's; B owns it; A's epoch incremented; also across two roots | release every removed native (today's code); decide ownership by key; let A's parent sync remove it after B added it |
| OW2 deferred | a release deferred to `Unloaded`, then the object re-mounted, then `Unloaded` raised: not disconnected; the handler unsubscribed; raised again after a real removal: disconnected once | re-check by "is loaded"; leave the handler subscribed |
| OW3 app-owned | `Native(view)` unmounted: never disconnected (positive control: `Native(create)` disconnected) | release app-owned views |
| OW5 ghost | an app-held view removed with an exit transition and mounted elsewhere before the exit ends: the exit's cleanups ran, no release, the view in the new parent only; a Reactor-owned view's exit unchanged (positive control) | keep the ghost's claim (the view in two parents); release at the exit's end |
| NV2/NV9 remount | a key, type key, `TView`, props-type or object change creates again; a `create` delegate change doesn't | remount on a delegate change; update across type keys |
| NV4 update | `update` once at mount; again for a differing element; not for an equal element (positive control: a closure over a changed value runs it); `apply` only when props change | run `update` unconditionally; compare props by reference |
| NV5 live props | an event raised after unmount and during an exit reads `default`; after an update, the new props | capture props at `create` |
| NV6 rebind | a reused cell's rebind keeps the native, runs `apply` with the new item's props, increments the epoch; an event raised before the rebind but delivered after it reads the new props | remount on rebind; read the captured element |
| NV12 errors | a throwing `create`, `update` and `apply` inside an `ErrorBoundary`: the fallback shown, the siblings outside it mounted (positive control: without the throw, the native mounts) | swallow the error; report it outside the element's boundaries |
| OM1–OM3 | `OnMount` once per native across three renders and a rebind; `OnUnmount` once before the release, also for a retired cell and an exit; `Add` order; a throwing action reported, release still runs | run per render (`.Set`); unmount after release |
| RV1–RV4 | through a fake handler lifecycle: `Unloaded` changes nothing; handler `null` unmounts (cleanups run); a reconnect mounts fresh; `Manual` keeps the tree; `ComponentType` set twice re-mounts | unmount at `Unloaded`; ignore disconnect |
| RV6, RV7 | the window, page and provider contexts provided; a child-root view reads the outer context (positive control: a standalone one reads the default) | provide nothing; a standalone root for `CreateReactorView` |
| SV1 memo | one resolution per component per provider across 10 renders (a counting provider); a provider change re-resolves once | resolve per render |
| SV2/SV3 | `ReactorWindow` with the activation state provides its scope at the first render; without it the root, then the window's scope after connection (readers re-render once) | never re-provide; provide the root forever |
| SV5 compile | a linked-source component calling `UseService<T>()` compiles against `Reactor.Maui` and (Windows CI) `Reactor` | MAUI-only placement |
| Census | the native element, `OnMount` and `OnUnmount` claimed in spec 904's census | drop a claim |

**Device** (`InteropFixtures.cs`, both registries; no assertion retries):

| Fixture | Devices | Oracle | Device mutant |
|---|---|---|---|
| `Native_Lifecycle` | all four | N1's sequence through `Native`: created once, updated per differing render, no events on an equal render or a keyed move, disconnected at removal (positive control for each zero) | release on every render |
| `Native_MovedInstance` | all four | N7 through `Native(view)`: the moved instance stays connected through a cover and a pop; the unmoved control too | today's release (red, as N7) |
| `Native_AppOwned` | all four | N2 through `Native(view)`: never disconnected by Reactor; with `Manual` the same platform view and no reload; without it, the documented rebuild | release app-owned views |
| `Native_Cells` | all four | N4 through `Native` with props: reused trees create ≤ the platform's cell count, `apply` per item; an event during a rebind reaches the new item | remount on rebind |
| `Native_Libraries` | all four | the acceptance cases (§3.5) | — |
| `OnMount_Behaviors` | all four | B1 through `.OnMount`/`.OnUnmount`: one behavior after three renders; the plain behavior detached by `OnUnmount` | `.Set` semantics |
| `ReactorView_Lifecycle` | all four | V2 through `ReactorView`: cover keeps, pop unmounts (cleanup ran), removal from a layout keeps, `Manual` keeps; N8 with a direct-registry `ReactorView`: re-shown, mounted fresh and on screen | unmount at `Unloaded`; ignore disconnect |
| `ReactorView_Sizing`, `ReactorView_Nested` | all four | V1; V3 through `CreateReactorView` (context and window read) | standalone child root |
| `Services_Scope` | all four | S1 through `UseService`: the window's scope in a `ReactorView`, a `ReactorPage` and a `ReactorWindow` with the activation state; first-render re-resolution once without it | provide the root |

### 3.7 Gate premises

1. **OW**: `Native_MovedInstance` passes on all four with today's release red (N7), and no device fixture of the full
   suite changes (the engine change touches every removal).
2. **Native**: `Native_Lifecycle`, `Native_AppOwned`, `Native_Cells` on all four, both registries.
3. **ReactorView**: its fixtures on all four, including the direct-registry page replacement (N8's path, through RV4).
4. **Services**: `Services_Scope` on all four; the linked-source consumer compiles against both renderers (Windows CI).
5. **Acceptance**: §3.5 on all four (Android's map: with a key, else PENDING-MANUAL with the reason).
6. **Performance**, paired and interleaved as spec 906 §7.7 (5 pairs, median; allocations by
   `GC.GetAllocatedBytesForCurrentThread()` on the main thread):
   - **the unanimated tree** within tolerance of the 4e-2 head on every metric, both registries (OW adds a table lookup to
     every mount and release);
   - **200 rows of `Native(() => new Label())`** mount and update-all within 1.25× of 200 rows of Reactor's `Label` on the
     Controls registry (the same native type; the margin covers the descriptor's closure);
   - **`UseService` in 200 components** re-rendered: 0 bytes per render in the hook after the first (boundary: the hook's
     entry to its return; comparator: an empty hook);
   - **a `ReactorView` mount** of the benchmark tree within 1.1× of the same tree in a `ReactorPage`.
7. **WinUI**: `src/Reactor` unchanged; `src/Reactor.Core` gains only §3.1's core types; the API index regenerated, both
   copies identical; WinUI CI green.

## 4. 4f-2: behaviors, web views, alerts

### 4.1 Behaviors (BH, P6)

```csharp
public static T Behavior<T, TBehavior>(this T element, Func<TBehavior> create, Action<TBehavior>? update = null)
    where T : ViewElement where TBehavior : Microsoft.Maui.Controls.Behavior;
// and on PageElement, for StatusBarBehavior and page-level behaviors.
```

- **BH1. Once per native.** The behavior is created and added at mount (OM1's point), once per native view ⟨B1⟩; a
  render never adds another. Several `.Behavior` calls on one element are distinct, identified by their position among
  the element's behaviors and their type; a structural change (a call added or removed) adds or removes only that one.
- **BH2. Detached at unmount.** `OnUnmount`'s point removes it from `Behaviors`, which runs `OnDetachingFrom` ⟨B1: MAUI
  never does⟩, before the release. A `PlatformBehavior` also sees MAUI's `Unloaded` detach ⟨B1⟩; removal is idempotent
  with it.
- **BH3. Updated in place.** `update(behavior)` runs at mount and whenever the element differs (NV4's rule), writing the
  behavior's bindable properties ⟨B2: a color change applies⟩. Never recreated by a render.
- **BH4. Forces a Controls view** on the direct registry, as `.Set` does ⟨B1⟩: behaviors need a `BindableObject`.
- **BH5. Recycled cells.** A reused cell's view keeps its behaviors across items ⟨B1b⟩; `update` runs with the new item's
  values (NV6). On Android a `PlatformBehavior` still detaches and attaches again as RecyclerView detaches and attaches
  the view ⟨B1b, §2.2.9⟩; that is MAUI's `Loaded`/`Unloaded` contract, documented, and Reactor neither adds nor removes
  the behavior then.
- **BH6. Look ownership.** A behavior that writes a property Reactor declares loses to Reactor's local value ⟨B3⟩; one
  that writes `Style` keeps it until Reactor declares a style. The docs list the toolkit's validation behaviors and
  recommend showing validity from state (`IsValid` read through `update`'s instance or an `.OnMount` subscription).

Ports: `EventToCommandBehavior` on pages (`Appearing`, `NavigatedTo`, `NavigatedFrom`) maps to Reactor's page lifecycle
(spec 903's `UseNavigationLifecycle`), not to a behavior; on views it works as is ⟨B4⟩. `StatusBarBehavior` is a page
behavior on iOS and Android; removing it restores nothing ⟨B5⟩, so a Reactor page that sets it keeps it for the page's
life. `CursorBehavior` (PointOfSale) is a `PlatformBehavior` and works through `.Behavior` ⟨B1⟩.

### 4.2 HybridWebView (HW)

```csharp
public static HybridWebViewElement HybridWebView(string hybridRoot = "wwwroot", string defaultFile = "index.html",
    Action<string>? onRawMessage = null);
// .Ref(ElementRef<HybridWebView>) for SendRawMessage, EvaluateJavaScriptAsync, InvokeJavaScriptAsync.
```

- **HW1.** A `ControlDescriptor` over MAUI's `HybridWebView`: `HybridRoot` and `DefaultFile` as `Initial` entries, with
  `WithCanUpdate` remounting when either changes (MAUI loads the root once), `RawMessageReceived` as an event reaching the live element (NV5's rule), `.Ref` for
  the methods (spec 904 §2's refs).
- **HW2.** `SetInvokeJavaScriptTarget` through `.OnMount` (an app object; the docs show it).
- **HW3.** A message the app sends after unmount is dropped by MAUI without error ⟨H1⟩; the ref is released at unmount
  (spec 904), so `ref.Current` is null and the app sees that.
- **HW4.** Shown again after removal, the page reloads ⟨H1⟩: documented, `Native(view)` with `Manual` for apps that must
  keep it.
- **HW5.** Both registries (a Controls view).

### 4.3 BlazorWebView

Through `Native` (§3.5; spec 902 row 68's ⛔ stands). The docs cover W0 (a Razor SDK project, `HostPage` under `wwwroot`),
W1's scopes (SV6), parameters fixed after start, disposal at removal, and `Native(view)` with `Manual` to keep a
component's state across removals.

### 4.4 Toast and Snackbar (TS)

- **TS1. No API.** CommunityToolkit's `Toast.Make(…).Show()` and `Snackbar.Make(…).Show()` work from Reactor callbacks
  and effects as they are ⟨T1, T2⟩; Reactor adds nothing.
- **TS2. Anchors are refs.** `Snackbar.Make(…, anchor: ref.Current)` with an `ElementRef<IView>` anchors to a direct or a
  Controls view ⟨T2⟩.
- **TS3. An anchor unmounted while the Snackbar shows** dismisses it without error ⟨T2⟩; the docs say so. Device fixture
  `Alerts_Toolkit` keeps it true on all four.

### 4.5 Tests and gate

Headless: BH1–BH5 (counts across renders, structural changes, rebinds; `OnDetachingFrom` before release; the mutant
`.Set`-style addition), HW1–HW3 (events through the live element; `Initial` entries remount). Device: `Behaviors_Toolkit`
(B2–B5 through `.Behavior`; B3's declared-color case documented, not failed), `HybridWebView_Messages` (H1 through the
element, both registries), `Alerts_Toolkit` (T1, T2), `Blazor_Signature` (§3.5's case kept green). Gate: all four
devices; performance: 200 rows each with a `.Behavior` mount within 1.25× of the same rows with `.OnMount` adding the
same behavior.

## 5. 4f-3: the MAUI wrapper generator (WG, P8)

### 5.1 Decision: a MAUI mode of the existing generator

Options:

| Option | For | Against |
|---|---|---|
| A. Extend `Reactor.Wrappers.Generator` with a MAUI mode, selected by the wrapped type deriving from `Microsoft.Maui.Controls.View` | one attribute vocabulary (`Reactor.Wrappers.Abstractions` is framework-neutral, `net10.0`); one source-map interception; spec 058's resolved decisions (partial-fill records Q2, parameterized factories Q6, the static factory host Q1) apply as they are | the emitter is WinUI-shaped: 53 WinUI-type mentions in `WrapperGenerator.cs`, a `DependencyProperty`-based controlled state, `RoutedEventHandler` events; the MAUI emitter is a second emitter |
| B. A separate MAUI generator assembly | independent | two attribute surfaces or a shared one anyway; duplicated source-map logic; drift |

**Proposal: A.** The model building (attributes, include and exclude, naming, factory parameters, slots, source map)
is shared; emission splits in two files (`WrapperGenerator.Maui.cs` beside the WinUI emitter), chosen per target. The
assembly stays `netstandard2.0`. A MAUI app references the generator through `Reactor.Maui`'s package (`analyzers/dotnet/cs`,
as `Reactor.Analyzers` is today, `Reactor.Maui.csproj` 64–65), with `Reactor.Wrappers.Abstractions` as a dependency.
The WinUI emitter is unchanged; its tests are the regression gate.

### 5.2 What the MAUI mode emits

For `[GenerateReactorWrapper(typeof(SfSegmentedControl))] public partial record SegmentedControlElement;`:
- the record's init properties (one per included bindable property, and CLR-settable ones only when annotated, WG3),
  deriving from `ViewElement`;
- a `ControlDescriptor<SegmentedControlElement, SfSegmentedControl>`: `Property` entries for bindable properties,
  `OneWay` for annotated CLR properties, `Controlled` for annotated controlled pairs, `Event` entries reaching the live
  element, slots through a children strategy (WG7);
- a static constructor registering the descriptor in the **process-wide registry** (WG4), and the parameterized factory
  (`SegmentedControl(itemsSource: …, selectedIndex: …, onSelectedIndexChanged: …)`) and typed fluent modifiers, as on
  WinUI.

### 5.3 Rules

- **WG1. Targets.** A non-abstract class deriving from `Microsoft.Maui.Controls.View` with a public parameterless
  constructor ⟨X1: all thirteen have one⟩; otherwise REACTORGEN001 (its message names both frameworks' bases).
- **WG2. Inheritance cutoff.** Bindable properties declared below `View`, `Layout`, `ContentView` and `TemplatedView`
  (and below `SfView`/`SfContentView`-style vendor bases only when annotated); `ViewModifiers` covers MAUI's own.
- **WG3. CLR-only members** (`BlazorWebView.HostPage`, `RootComponents` ⟨X1⟩) are excluded unless annotated
  `[WrapOneWay]`/`[WrapInitial]`, which emit `OneWay`/`Initial` entries.
- **WG4. Process-wide registration.** MAUI's registry is per root (spec 900 §5), so a generated element can't register
  into every registry an app creates. `ElementHandlerRegistry` gains a process-wide layer consulted after a root's own
  registrations (`ElementHandlerRegistry.RegisterShared`), which the generated static constructor calls. The lookup order
  is the root's exact registration, the root's derived-type registration, then the shared layer's exact and derived ones,
  so an app's per-root override still wins (spec 900's "last registration wins" per root).
- **WG5. Controlled values are annotated.** `[WrapControlled(nameof(SelectedIndex), Event = nameof(SelectionChanged),
  Value = "NewIndex")]`. WinUI's `{P}`/`{P}Changed` pairing is kept as a fallback but finds nothing in the validation set
  ⟨X1⟩; a two-way default without an annotation is an info diagnostic, never inferred.
- **WG6. Changes outside a write.** A controlled entry wires its event after mount, and a control that raises its change
  event later with a value equal to the declared one (X2's initial `SelectionChanged(0)`) must not report: the entry
  compares the reported value with the element's declared value and the view's current value before reporting (the
  `Controlled` entry's `readBack` already exists; the generated entry reports only a value that differs from the
  declaration). Device fixture `Generated_SegmentedEcho`.
- **WG7. Slots.** A `View`-typed bindable property becomes an element slot. **A slot's child is mounted as a Controls view
  on both registries** (no `DirectViewHost` wrapper), because a control may need the view itself ⟨X2: SfTextInputLayout
  doesn't see an Entry wrapped in a ContentView⟩. A collection of non-view elements (`Series`) is a `[WrapCollection]` of
  child element records (generated for `DoughnutSeries` and friends) applied by a keyed list diff; templates
  (`DataTemplate`) take a Reactor render function through spec 904's template machinery, or are excluded.
- **WG8. Events.** `EventHandler` and `EventHandler<T>` events become `On{Event}` callbacks with the args' public
  properties or the args themselves (WinUI's `WrapEvent` projections); invoked through the live element.
- **WG9. AOT.** No reflection in emitted code; the descriptor is the trim root (spec 058 §9).
- **WG10. Diagnostics.** The WinUI analyzers that are framework-specific (`WrapEventAnalyzer`'s routed-event checks) skip
  MAUI targets; MAUI-specific ones: a two-way default without `[WrapControlled]` (info), a `View` slot typed as an input
  view's container (warning when the slot's documented content is an `InputView`, from an annotation).
- **WG11. Writes after attachment.** `[WrapAfterParent(nameof(ItemsSource))]` defers an entry's mount-time write to the
  view's first non-null `Parent` (then it behaves as any entry), for controls that throw when written unparented
  ⟨X2: `SfSegmentedControl.ItemsSource` on Android⟩. The validation wrapper for `SfSegmentedControl` uses it; a device
  fixture keeps the Android case green.

### 5.4 Validation set and tests

Generated wrappers, each with a device fixture on all four: `SfSegmentedControl` (controlled, WG6), `SfTextInputLayout`
(slots, WG7), `SfShimmer` (two slots), `SfCircularChart` with `DoughnutSeries` (a collection, data replaced),
`SKCanvasView` (`PaintSurface` as an event with a size rule from NV8), `Map` (pins as a collection), CommunityToolkit's
`AvatarView` and `Expander` (`IsExpanded` with `ExpandedChanged`). Headless: generator snapshot tests per target (the
emitted source), the WinUI generator's existing tests unchanged, a compile test of every generated wrapper against
the real packages, and WG6's and WG11's entries against stub controls (a change event raised after mount with the
declared value reports nothing, a differing one reports once; a deferred write lands at the first parent and not before;
mutants: report every event, write at mount). Gate: all four devices; the WinUI generator's output byte-identical for its corpus.

## 6. The developer loop (L)

**What works ⟨L1⟩:** on the iOS simulators in Debug the runtime supports metadata updates, Reactor.Maui's handler is
registered, and `UpdateApplication` re-renders every live root. Spec 902 row 138's 🟡 stands until an IDE's edit is
seen on a device (4g).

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

- **D1. Spec 902 row 135 is corrected:** WinUI has `XamlHost` and `XamlPage` (`XamlInterop.cs` 56–87, documented in
  `docs/guide/xaml-developers.md`), not only `InlineUI`. 4f takes WinUI's names where they exist.
- **D2. `Native<TView>` and `XamlHost` both ship on MAUI.** `XamlHost` keeps ported code compiling; `Native<TView>` gives
  a typed view, props-driven updates and live props for events (NV4, NV5), which WinUI's untyped updater can't. 4g
  proposes `Native<T>` for WinUI (an additive overload over `XamlHostElement`).
- **D3. OW changes the engine for every handler** ⟨N7⟩: the release invariant is broken by the public descriptor API today.
- **D4. `.OnMount`/`.OnUnmount` are WinUI's**, not a new name.
- **D5. ReactorView unmounts at MAUI's disconnect, not at `Unloaded`** ⟨V2, N8⟩.
- **D6. `UseService` lives in the shared core** (SV5), resolves from the window's scope on MAUI ⟨S1⟩, and accepts a
  one-time re-resolution before the scope exists (SV3) rather than delaying hosts' first renders.
- **D7. Behaviors are a modifier, not `.Set`** ⟨B1⟩.
- **D8. Toast and Snackbar need no API** ⟨T1, T2⟩; HybridWebView gets an element; BlazorWebView stays `Native` ⟨W1⟩.
- **D9. The generator gets a MAUI mode** (§5.1) with annotated controlled values ⟨X1⟩, Controls slots ⟨X2⟩ and a
  process-wide registration.
- **D10. Templates wait for phase 9**; the hot-reload gap closes in 4f-2 (§6).

## 8. Open questions for the orchestrator

1. **N8** (a direct-registry tree not reconnected after MAUI disconnects its page) is a pre-existing bug. Fix it in 4f-1
   (it touches the bridges, spec 905 §2.11), or file it and rely on RV4 for Reactor's hosts?
2. Should `ReactorPage` adopt RV4 (unmount at MAUI's disconnect)? It fixes a popped `ReactorPage`'s leaked effects (V2's
   shape), but changes a shipped behavior: today it unmounts only on `Unmount()`.
3. `Native<TView>` and `XamlHost` both, or `XamlHost` only (WinUI's name) with a typed overload?
4. WG4's process-wide registry: acceptable as a public MAUI API, or generated registration through an app call
   (`builder.UseReactorWrappers()`)?
5. Android's Map crashes the app without a Google Maps key ⟨X4⟩. Is a test key available for the device suite, or is
   Android's map acceptance PENDING-MANUAL (and the Map fixture skipped on Android without a key)?
6. Can the shared core gain public types in 4f-1 (SV7), with the API index regenerated where SignaturesGen runs?
7. Mac Catalyst wasn't characterized (§2.2.9). May the reviews proceed on three devices, with the Mac rows as 4f-1's first
   step and a revision if they differ, or should revision 0 wait for a Mac window?
8. OW is an engine change found by 4f but present today (N7 through any descriptor that returns a cached view; on Android
   an unhandled render error). Land it in 4f-1 as designed, or as a separate fix PR ahead of 4f-1?

## 9. Pending approval (issues worth filing upstream)

- **dotnet/maui:** a removed-but-loaded view's deferred `DisconnectHandlers` (`Window.cs` 761–768 has the same pattern
  for pages) can hit a view re-added before its `Unloaded`; worth a note for MAUI's own window-page path. (Draft only;
  Reactor's case is fixed by OW.)
- **CommunityToolkit.Maui:** `TextValidationBehavior` keeps `InvalidStyle` once the text is valid when no `ValidStyle` is
  set ⟨B3 baseline⟩; `StatusBarBehavior` doesn't restore the status bar when removed ⟨B5⟩.
- **Syncfusion.Maui.Toolkit:** `SfSegmentedControl` raises `SelectionChanged` for its initial `SelectedIndex` after load,
  outside any write ⟨X2⟩; on Android, setting `ItemsSource` before the control has a parent throws
  `NullReferenceException` in `SegmentViewHelper.GetEffectiveFlowDirection` ⟨X2, §2.2.9⟩.
- **dotnet/maui (Maps):** on Android a `Map` without an API key crashes the app from the main looper ⟨X4⟩; a managed
  error at handler creation would let apps contain it.
- **dotnet/maui (BlazorWebView):** `Microsoft.AspNetCore.Components.WebView.Maui`'s targets fail with MSB4057 in a project
  without the static web assets SDK ⟨W0⟩; a clear error would help.

## 10. Out of scope

- `XamlPage` on MAUI (pages go through spec 903's navigation).
- A declarative Toast or Snackbar element.
- Windows (4g): WinUI hosts' `Services`, `Native<T>` on WinUI, Windows' runs of every fixture.
- `dotnet new` templates (phase 9).
