# Spec 906: MAUI desktop interaction (phase 4e)

Phase 4e gives Reactor's MAUI renderer the interaction features spec 902 lists for it: pinch, pointer (hover, press,
move), drag and drop, context menus, the menu bar on desktop, tooltips, keyboard accelerators and keyboard navigation,
and it converges `OnPan` with WinUI's gesture records (spec 905 §4.9 decision 9). It stacks on 4d-3 (spec 905 §4), whose
gated head is `cb43959d`.

**Why a new spec.** Spec 905 is the look spec: themes, styles, fonts, animations, direction and accessibility inclusion.
4e adds no look property and shares none of 071's machinery except its interaction rules (bridges, eligibility, ghosts,
RTL, inclusion), which this spec cites. Its structure follows spec 905 §4.

**Status: 4e-1 built and reviewed (§3.8, as built; PR #25's review fixed in §3.8.9); 4e-2 built (§7, revision 3; §7.11,
as built; PR #27's review fixed in §7.11.9), with the 4e-1 erratum its characterization found (§7.4.8, DL) fixed in it.**
History: characterized on four devices (§2); revision 0 (`ec42a2ff`) reviewed by both families (Claude and gpt-6.1-sol,
both "revise"), whose decisions R1–R11 are applied below; revision 1 confirmed and implemented (§3.8). 4e-2's open design
(R7–R11) is the **§7 addendum**: revision 1 (`05058721`, characterization I13–I17) was reviewed by both families;
**revision 2** (`2b57e82d`, `300be83a`) answered its blockers B1–B7 with characterization I18–I21, and **revision 3**
decides the confirmation round's C1–C4 (§7.0), for the final confirmation before any
4e-2 code. 4e-1 depends on nothing in §4 or §7 except the erratum DL (§7.4.8).

| Decision | Topic | Where |
|---|---|---|
| R1 (A) | `OnPan`'s two shapes: the shipped overload gets `[OverloadResolutionPriority(1)]`; a compile-test corpus is the first implementation step; a distinct name for WinUI's shape is the fallback, never ambiguity | §3.2; PN1; §3.6 |
| R2 (B) | Pan values as WinUI's reconciler builds them: the last translation tracked before gating, the native event position, velocity in DIP per millisecond; oracles independent of the implementation's equations | PN2–PN6; §3.6 |
| R3 (C) | An ancestor-safe native-session lease for drag sources: every recursive disconnect path respects it | DD5, DD6; §3.6 |
| R4 (D) | Ownership epochs for continuous gestures and drags in recycled cells; stale drag callbacks reject or cancel natively | OW1–OW4; §3.6 |
| R5 (E) | Drag negotiation and terminal state: the default before callbacks, proposed versus committed, per-session identity, every terminal path clears | DD2–DD4, DD7; §3.6 |
| R6 (F) | Pinch: the cumulative normalization kept; gates for a scale change mid-pinch, cancel and restart, handler replacement, nested scrolling | PI2–PI6; §3.7 |
| — | 4e-1's integration matrix (native outcomes); the linked-source consumer per renderer; manual evidence labelled PENDING-MANUAL; the context-flyout combinations moved to 4e-2 | §3.3.7; §3.1; §3.7 |
| R7 (G) | Apple Tab order: no priority Tab commands; characterize UIKit's focus system first, else a documented 🟡 no-op | §7.4.5 (KA: Mac Catalyst; iPadOS 🟡), I13, I19 |
| R8 (H) | Android Tab order: no excluded-view edges into the cycle; direction-aware departure; deterministic ⇧Tab and no-hang gates | §7.4.6 (KO), I14, I20 |
| R9 (I) | MenuBar: materialization and invalidation for every native rebuild lifecycle; effective enabling; retired callbacks; a performance gate | §7.4.2 (MB: Reactor's own commands, verified at dispatch), §7.7, I15, I18 |
| R10 (J) | iOS context menus: per-presentation rematerialization, a strongly held delegate, epoch-bound actions, reserved submenu titles | §7.4.1 (CX), I16, I17, I20, I21 |
| R11 (K) | The tooltip mutant: a stale tip, or `IsSet` checked headless | §7.6 |

**How claims are marked.** A claim about device behaviour is marked **⟨In⟩**, the §2 row that settles it. Code is cited
at Reactor `cb43959d` and MAUI 11.0.0 `4e6582f7397a5736bc85984228c549d09a85a1de` (paths under `dotnet/maui`).

## 1. The phase

### 1.1 Scope

From spec 902's inventory (the Interaction rows, and the two ⛔ rows that point at 4e):

| Item | Spec 902 row | WinUI counterpart | Sub-phase |
|---|---|---|---|
| Pinch | ⬜ 4e | `.OnPinch(onChanged, onEnded, onBegan, onCancelled, withInertia)` | 4e-1 |
| Pointer: hover, press, move | ⬜ 4e | `.OnPointerPressed/Moved/Released/Entered/Exited` | 4e-1 |
| `OnPan` with WinUI's records | — (spec 905 §4.9 decision 9) | `.OnPan(onChanged, …, minimumDistance, axis, withInertia)` | 4e-1 |
| Drag and drop | ⬜ 4e | `.OnDragStart`, `.OnDrop`, `.OnDragEnter`, `.OnDragOver`, `.OnDragLeave`, `.DraggableWhen` | 4e-1 |
| ContextFlyout (context menus) | ⬜ 4e | `.WithContextFlyout(MenuItems(…))` | 4e-2 |
| MenuBar (desktop) | ⬜ 4e | `MenuBar(Menu(…), …)` | 4e-2 (Mac Catalyst and iPad; Windows in 4g) |
| ToolTip | ⬜ 4e | `.ToolTip(string)` | 4e-2 |
| Keyboard accelerators | ⬜ 4e | `Accelerator(key, modifiers)` on menu items | 4e-2 |
| Keyboard navigation (`TabIndex`, `IsTabStop`) | ⬜ 4e | `.TabIndex(int)`, `.IsTabStop(bool)` | 4e-2 |
| VisualStateManager's `PointerOver` and `AcceptDrop` | ⛔ (row 102: "pointer events (4e)", "drag and drop (4e)") | — | 4e-1 provides the events |

**Ports** (from the `maui-samples` 11.0 sources; BaristaNotes and eShop are counted before the gate, as in spec 905 §3.1):

| Port | Uses |
|---|---|
| PointOfSale | a `DragGestureRecognizer` on product cards carrying the product in `Data.Properties`, a custom preview image, `DropCompleted`; a `DropGestureRecognizer` on the cart with an `AcceptDrop` visual state and, on Apple, `PlatformArgs.SetDropProposal(Copy)` (`HomePage.xaml` 40, 185; `HomePage.xaml.cs` 77–133; `OrderCartView.xaml` 9); a `MenuFlyout` context flyout on each card (`HomePage.xaml` 58–63); `MenuBarItems` with an item carrying two accelerators, `Cmd,Shift+A` and `Ctrl+A`, and a font icon (`HomePage.xaml` 6–20); `ToolTipProperties.Text` on the Shell's radio buttons (`AppShell.xaml` 90–117); `PointerOver` visual states |
| WeatherTwentyOne | `MenuBarItems` (File, Locations, View) with `MenuFlyout` items (`HomePage.xaml` 16–27) |
| DeveloperBalance | `IsTabStop` on WinUI's own `contentPanel` in a Windows handler customization (`MauiProgram.cs` 33): native WinUI, not MAUI's API (4g) |
| WordPuzzle, DeveloperBalance, PointOfSale | `PointerOver` in the template's `Styles.xaml` button states: Controls views keep their own visual states (spec 902 row 102) |

### 1.2 Two sub-phases

The scope is too big for one PR: two independent machineries with different risks.

1. **4e-1: pointer, pinch, pan convergence, drag and drop** (§3). Gesture recognizers on Controls views, the values
   WinUI's records carry computed from MAUI's events, and the only change outside the MAUI renderer: five
   framework-neutral types move into the shared core (§3.1), the way 4d-2 moved the animation types.
2. **4e-2: context menus, MenuBar, tooltips, accelerators, keyboard navigation** (§4). Menus (MAUI's menu builder and
   context-menu interaction), tooltips through MAUI's core interfaces, and a Reactor-owned tab order on Android and
   Apple platforms. Nothing outside the MAUI renderer changes.

4e-1 depends on nothing in 4e-2. The two places where they meet (a secondary pointer button beside a context flyout on Mac
Catalyst; a drag source beside a context menu's long press on iOS) are specified and tested in 4e-2 (§7.4.1), once both
exist. By port count 4e-2 comes first (two ports against one), but 4e-1 carries the
only change that touches WinUI's assembly, so decision 2 proposes landing 4e-1 first and reviewing 4e-2 in parallel.

### 1.3 WinUI names

Spec 902 §1's rule: where WinUI Reactor has the feature, the MAUI API takes its name and shape; a MAUI-side name or shape
needs a reason here.

| Feature | WinUI Reactor | MAUI renderer (proposed) | Why it differs |
|---|---|---|---|
| Pointer events | `.OnPointerPressed(Action<object, PointerRoutedEventArgs>)` and Moved, Released, Entered, Exited (`ElementExtensions.cs` 282–301) | the same names, `Action<object, PointerEventArgs>` with MAUI's `PointerEventArgs` | the args are framework types on both sides; the sender is the Controls view |
| Pinch | `.OnPinch(…)` with `PinchGesture` (`Input/Gestures.cs` 68–73) | the same shape; `PinchGesture` re-declared with MAUI's `Point` | WinUI's records use `Windows.Foundation.Point` (§3.1) |
| Pan | `.OnPan(…)` with `PanGesture` (`Input/Gestures.cs` 51–58) | the same shape, plus MAUI's shipped `.OnPan(Action<PanUpdatedEventArgs>)` | decision 4 |
| Drag and drop | `.OnDragStart<T, TPayload>`, `.OnDrop<T, TPayload>`, `DragData`, `DragTargetArgs`, `DragOperations` (`ElementExtensions.cs` 477–593, `Input/Drag*.cs`) | the same names; `DragData` and `DragTargetArgs` re-declared over MAUI's `DataPackage` | WinUI's use WinRT data-transfer types (§3.1) |
| Context menu | `.WithContextFlyout(Element)` with `MenuItems(…)` (`ElementExtensions.cs` 634; `Dsl.cs` 1188) | `.WithContextFlyout(MenuFlyoutContentElement)`, `MenuItems(…)` | MAUI's context flyout is a menu only; `ContentFlyout` has no MAUI counterpart |
| Menu bar | `MenuBar(Menu(title, items)…)`, an element in the tree (`Dsl.cs` 1196–1240) | `Page(…).MenuBar(Menu(…), …)`, a page modifier | MAUI's menu bar belongs to the page (`ContentPage.MenuBarItems`) and is shown by the system |
| Menu items | `MenuItem`, `MenuSeparator`, `MenuSubItem`, `ToggleMenuItem`, `RadioMenuItem` (`Element.cs` 2945–2986) | `MenuItem`, `MenuSeparator`, `MenuSubItem` | MAUI has no toggle or radio menu item |
| Accelerators | `Accelerator(VirtualKey, VirtualKeyModifiers)` → `KeyboardAcceleratorData` (`Dsl.cs` 2110) | `Accelerator(string key, KeyboardAcceleratorModifiers modifiers)` → `KeyboardAcceleratorData` | MAUI's key is a string and its modifiers MAUI's enum; WinUI's are WinRT enums |
| Tooltip | `.ToolTip(string)`, `.ToolTip(string, PlacementMode)`, `.WithToolTip(Element)` (`ElementExtensions.cs` 597–640) | `.ToolTip(string?)` | MAUI's tooltip is text, without placement |
| Keyboard navigation | `.TabIndex(int)`, `.IsTabStop(bool = true)` (`ElementExtensions.cs` 3011, 3043) | the same | — |

### 1.4 Principles

These carry over from spec 905 §1.4:
- Characterize on devices first.
- Never guess provenance across deferred notifications.
- Prefer reporting over swallowing.
- Every zero oracle needs a positive control.
- Device waits accept only events after the action.
- Mutation-check the key tests.
- WinUI stays unchanged unless a type moves to the shared core. Then it stays source and binary compatible, and the API
  index stays byte-identical.
- Every feature works on both registries.

One more, from §2's drivers: **a measurement names its driver.** Real input (XCUITest, adb), events dispatched in
process, AppKit events sent in process and the dispatch-only recognizer driver prove different things (§2.1), and every
result below says which one produced it.

## 2. Characterization (device, `DesktopCharacterization.cs`, `DesktopPlatform.cs`)

**Setup.** As spec 905 §4.1:

- **Baselines.** Plain MAUI 11.0.0 first (Controls views shown without Reactor), then Reactor's direct registry where the
  question is how MAUI's mechanisms reach a direct view. Where Reactor has no API yet, a prototype in the fixture assembly
  performs **MAUI's own step** (its platform call, its mapping, its menu-bar step) and is labelled a prototype.
- **Devices.** Mac Catalyst 26.7 (this Mac), the iPhone 18 Pro simulator (iOS 27.0, `FBB64EA5-6625-489D-84CB-90A492AE66B1`),
  the iPad simulator (iOS 27.2, `222A93E8-ACFB-4F63-BB9F-9553F0E6A3EB`) and the Android 17 emulator (`emulator-5560`).
- **On demand.** `REACTOR_DEVICE_TEST_FILTER=Characterize_Desk`. Real iOS input needs `host-gestures.py` and
  `REACTOR_HOST_GESTURES=1`; Android's comes from `run.sh`.
- **The Mac's screen was locked** for every Mac run (`CGSSessionScreenIsLocked = 1`, loginwindow frontmost): no window
  scene of the app was ever active. This matters for the menu bar (I6) and is why no Mac row could use the real cursor.

The fixtures log what they measure and assert only that each instrument works. Logs:
`~/.cache/devruns/4e/{mac1–5,iphone1–2,ipad1–2,android1–3}` of each run, at the fixtures' commit.

**Drivers.** Each is validated against its positive control before any row is read.

| Driver | What it is | What it proves | Positive control |
|---|---|---|---|
| **XCUITest** (iPhone, iPad) | `host-gestures.py` answers the fixture's `REACTOR-TAP`, `-HOLD`, `-LDRAG` (press, then drag), `-PINCH` (two fingers on the element `reactor-pinch-target`), `-KEYS` (iPad hardware keyboard, `mobile: keys`) and `-HOVER` (a W3C `mouse` pointer move) requests | real input through the simulator's HID path | a tap on a pointer box reports `Pressed@120,60`, its centre (I2) |
| **adb** (Android) | `run.sh` answers `REACTOR-TAP`, `-HOLD`, `-KEY`, `-KEYCOMBO`, `-DND` (`input draganddrop`), `-MOUSE` (`input mouse motionevent`) and the existing `-GESTURE` | real input injected by the system | a tap reports `Pressed@120,60` (I2) |
| **In-process dispatch** (Android) | `MotionEvent`s dispatched to the decor view: mouse-source hover moves (`dispatchGenericMotionEvent`), mouse clicks with a button state, two-finger pinches | the view system's own dispatch and detectors (ScaleGestureDetector, hover enter and exit synthesis); not the input pipeline | a hover path reports `Entered`, then `Exited` outside (I2) |
| **AppKit events in process** (Mac Catalyst) | `NSEvent`s sent through `-[NSApplication sendEvent:]`. Mouse events built with `+[NSEvent mouseEventWithType:…]`; key events built as Quartz events (`CGEventCreateKeyboardEvent`, `+[NSEvent eventWithCGEvent:]`), each modifier pressed and released as its own key. Menus driven through `-[NSMenu performActionForItemAtIndex:]`, the action a click performs | AppKit's and UIKit's dispatch of an event; not the window server (the cursor never moves: this Mac is shared, and posting window-server events needs an Accessibility permission this process doesn't have, `CGPreflightPostEventAccess` false) | an injected click on a Controls `Button` raises `Clicked` once (I2) |
| **Dispatch-only recognizer driver** (Apple) | MAUI's attached UIKit recognizers driven through `setState:` (spec 905 §4.1) | that a recognizer's callback reaches the element; **no position, distance or touch count** | — (labelled wherever used) |

What the drivers can't do, measured rather than assumed:
- **Mac Catalyst has no driver for UIKit gesture recognizers.** Injected clicks reach `UIControl` tracking (a button's
  `Clicked`) and `UIContextMenuInteraction` (a secondary click opens the menu), but never a `UIGestureRecognizer`: a tap
  recognizer, MAUI's press recognizer, a hover recognizer and drag interactions all stay silent ⟨I1, I2, I4b, I10⟩. Quartz-built
  mouse events reach nothing at all (the button's control reads `Clicked 0`). Hover, tooltips and drags read the window
  server's cursor. **Real pointer input on Mac Catalyst needs a person or a runner granted Accessibility**; every Mac
  pointer result below is either a secondary click, a menu action or the dispatch-only driver.
- **The iPad has no automated hover.** XCUITest's W3C `mouse` pointer acts as a touch on the simulator (`Pressed`,
  `Released`, no `Entered`) ⟨I2⟩.
- **Key events:** `+[NSEvent keyEventWithType:…]` events crash UIKit (`Non-Unicode event without Carbon EventRef`); Quartz
  key events work, but only with their modifiers pressed and released: without the modifier's release UIKit believes it
  held and repeated a `⌘K` key command 40+ times (an injection artifact, gone with the release).

**Rows.**

| Row | Measure | Predicted (cited) | Feeds |
|---|---|---|---|
| **I1 Attachment** | `[native]`: each MAUI 11 recognizer (tap, pan, pinch, swipe, pointer, pointer with the secondary button, long press, drag, drop), a `MenuFlyout` context flyout and a tooltip, added to and removed from a Controls label, button and layout: the native views, recognizers and interactions that result. MAUI 11's keyboard-navigation surface by reflection. `[direct]`: a direct label's native view with recognizers added by hand, MAUI's tooltip call, and a Comet-style view implementing `IContextFlyoutElement` and `IToolTipElement` under the stock `LabelHandler` | Recognizers attach only through `GestureManager(IControlsView)` (`GestureManager.cs` 14–30); `ToolTip` and `ContextFlyout` are mapped by the core `ViewHandler` for any `IView` implementing their interfaces (`ViewHandler.cs` 76–78), the context flyout on Mac Catalyst only (`ViewHandler.iOS.cs` 16–49; Android's is empty, `ViewHandler.Android.cs` 249) | PT1, CM1, TT1 |
| **I2 Pointer** | `PointerGestureRecognizer` (primary and secondary) on a label, a layout with a child, and a label with a tap recognizer too: hover in, across and out; a primary click; a secondary click; a press dragged out of bounds; positions relative to the view, the window and the root | iOS: hover through `UIHoverGestureRecognizer`, presses through MAUI's `CustomPressGestureRecognizer`; a press leaving the bounds reports `Exited` and ends (`GesturePlatformManager.iOS.cs` 536–640). Android: hover listener plus touch (`PointerGestureHandler.cs` 21–110) | PT2–PT4 |
| **I3 Pinch** | `PinchGestureRecognizer` for ×2 and ×0.5, and ×2 again with the view's own `Scale` at 2: each update's status, scale and origin, and their product | iOS: `1 ± |Δs|·k`, `k` the view's `Scale` at start (`GesturePlatformManager.iOS.cs` 298–347); Android: `1 + (r − 1)·k` (`PinchGestureHandler.cs` 36, 63) | PI1–PI3 |
| **I4 Drag and drop** | A source label (text and an in-process object in the package), an accepting target, a rejecting one, a target in another layout, and the source itself: event order, positions, payloads. I4b: the same with AppKit events on the Mac | iOS: `UIDragInteraction`/`UIDropInteraction` with MAUI's delegate (`GesturePlatformManager.iOS.cs` 900–955, `DragAndDropDelegate.cs`) | DD1–DD5 |
| **I5 Context menus** | A `MenuFlyout` (an item with an accelerator, a separator, a sub-item, a disabled item) on a label and a button: a secondary click on the Mac (the menu's items, an item performed), the same after an item's text changes, the flyout replaced and cleared; a real long press on the iPhone, iPad and Android | Mac Catalyst only (I1's citation) | CM1–CM5 |
| **I6 Menu bar** and **I7 Accelerators** | `ContentPage.MenuBarItems` with accelerators (⌘K, ⌃⇧J, ⌘⇧ with an upper-case U, G alone, ⌘⌥D on a sub-item), a separator, a disabled item, and an item added to the existing File menu: AppKit's main menu, items performed, accelerators typed, typing into a focused entry, items renamed, disabled and added at runtime, a page without items, fresh item instances; the iPad with a hardware keyboard; Android | MAUI rebuilds in `BuildMenu` for an active scene only (`MauiUIApplicationDelegate.Menu.cs` 37–86), disconnects the menu handlers right after building (`WindowHandler.iOS.cs` 115–118), and uses an item's first accelerator (`KeyboardAcceleratorExtensions.cs` 18–28) | MB1–MB5, AC1–AC4 |
| **I8 Tooltips** | `ToolTipProperties.Text` on a label, a button and a layout: set, changed, a number, cleared, an empty string; then a tap, a hold, and a hover where a driver exists | `UIToolTipInteraction` (`ViewExtensions.cs` (iOS) 681–700), `TooltipCompat` (`ViewExtensions.cs` (Android) 484–488) | TT1–TT3 |
| **I9 Keyboard navigation** | Four entries in a 2×2 grid declared e1, e3, e2, e4 (reading order e1, e2, e3, e4), a button, a switch and an editor, on plain MAUI and the direct registry: Tab ×7 and ⇧Tab ×2 from e1. Prototypes: Android's next-focus ids and focusability; on Apple a Tab key command on the page's controller, with and without priority over the focus system | MAUI 11 has neither `TabIndex` nor `IsTabStop` | KN1–KN6 |
| **I10 Pan data** | A real drag on a label with a pan and a pointer recognizer: each pan update beside the pointer's positions, and on Apple the native pan recognizer's location and velocity at each update | MAUI's pan events carry totals only | PN1–PN3 |

### 2.1 Results

**I1 [native], attachment.**

| | Mac Catalyst | iPhone, iPad | Android |
|---|---|---|---|
| Where recognizers go | the outer native: the `WrapperView` when the view has one (every label and button here), else the layout's view | the same | MAUI's touch listener on the view (not observable) |
| tap, pan, pinch, swipe, long press | one `UITap/Pan/Pinch/Swipe/LongPressGestureRecognizer` each | the same | — |
| pointer | `UIHoverGestureRecognizer` + `CustomPressGestureRecognizer` | the same | hover listener |
| pointer with the secondary button | also a `FakeRightClickPointerInteraction` (a `UIContextMenuInteraction`) and its four recognizers; **removing the recognizer leaves them** on the view | as pointer | — |
| drag, drop | `UIDragInteraction` (and its long-press recognizers), `UIDropInteraction` | the same | — |
| context flyout | a `MauiUIContextMenuInteraction` on the **inner** native (`MauiLabel`, `UIButton`); removed on clear (a `UIInteractionWrapper` stays) | **nothing** | **nothing** |
| tooltip | a `UIToolTipInteraction` on the outer native; a clear leaves it with an empty tooltip | the same | `View.TooltipText`; cleared to empty |
| Focusability | — | — | adding a tap recognizer makes a label or layout focusable; **removing it leaves it focusable** (MAUI drops the saved default without writing it back, `GesturePlatformManager.Android.cs` 244–256) |
| Keyboard navigation | `VisualElement.TabIndex` and `IsTabStop` are **absent** from MAUI 11; no Controls type has a `TabIndex` | the same | the same |

**I1 [direct].** A `DirectView` isn't a Controls view and has no `GestureRecognizers`: MAUI attaches nothing to it.

| | Mac Catalyst | iPhone, iPad | Android |
|---|---|---|---|
| A tap recognizer added by hand to a direct label's native | no driver (above) | **fires on a real tap** (`taps 1`); the label's user interaction is already on | click and hover listeners added by hand fire (`taps 1`, `HoverEnter, HoverMove, HoverMove, HoverExit`) |
| MAUI's `UpdateToolTip` on the direct native | `'direct tip'`, then empty | the same | the same |
| A Comet-style `IView` with `IContextFlyoutElement` and `IToolTipElement`, stock `LabelHandler` | tooltip and context interaction mapped; **a secondary click opens `Proto Copy; Proto Paste`**; cleared and remapped: the context interaction removed | tooltip mapped; no context interaction (MAUI's) | tooltip mapped |

So MAUI's core mappings reach any `IView` that implements the two interfaces (the prototype derives from Reactor's
`DirectControl`, so a direct view that implements them gets them); its gesture recognizers reach Controls views only.

**I2, pointer.**

| Case | Mac Catalyst | iPhone, iPad (XCUITest) | Android |
|---|---|---|---|
| Hover in, across, out | no driver: injected moves report nothing; the dispatch-only driver reports `Entered, Moved, Exited` **all at 0,0** | no driver: a W3C mouse move reports `Pressed, Released` (a touch) | in process: `Entered@235,60` (the first point inside), `Moved`…, `Exited@300,60` (outside). `adb input mouse motionevent MOVE` reports nothing (not a hover) |
| Layout and its child | — | — | entering the child doesn't exit the layout: both report `Moved` while over the child; the child's `Exited`, then the layout's |
| Primary click or tap | injected: nothing (the recognizer is silent) | `Pressed@120,60`, `Released@120,60` (view-local; window and root positions consistent) | adb tap, adb mouse, in-process mouse: `Pressed@120,60`, `Released@120,60` |
| Secondary click | `Pressed:Secondary@119,59`, `Released:Secondary`, then `Entered@120,60` and `Exited@0,0` (through MAUI's context-menu interaction) | — | in process: `Pressed:Secondary`, `Released:Secondary` |
| Press dragged out of bounds | — | `Pressed`, `Moved` ×17 tracking the finger, **`Exited@240,60` at the edge, no `Released`** | `Pressed`, `Moved` past the bounds (to 345 in a 240 view), **`Released@340,60` outside, no `Exited`** |
| A label with a tap recognizer too | — | `Pressed, Released, Tapped` | `Pressed, Tapped, Released` |

Positions are right where a real driver exists: view-local `GetPosition(view)`, window `GetPosition(null)` and
root-relative agree with the frames.

**I3, pinch.** `Π` is the product of the updates' scales; the true factor is the pinch's.

| Pinch | iPhone (XCUITest) | iPad (XCUITest) | Android (in process, 240 → 480 dp, 30 steps) | Mac Catalyst |
|---|---|---|---|---|
| ×2 | 14 updates ≈1.065 each; **Π 2.476** | **Π 2.765** | 27 updates; **Π 1.818** (the detector starts after its slop) | no driver: the dispatch-only driver reports `Running:1` and `Completed` without `Started` (MAUI's `Began` requires two touches, line 315) |
| ×0.5 | **Π 0.616** | Π 0.603 | **Π 0.526** | — |
| ×2, the view's `Scale` 2 | updates ≈1.127; **Π 5.446** | **Π 6.955** | 17 updates; Π 1.934 | — |

The origin is normalized (0.5, 0.5 at the centre); `Completed` reports scale 1 at (0, 0). The measurements fit the cited
formulas: iOS's updates are **differences** of the recognizer's cumulative scale (`1 + |Δs|·k`), so their product
overshoots; Android's are **ratios** (`1 + (r − 1)·k`); both are multiplied by the view's `Scale` at the start. Neither is
WinUI's cumulative `Scale`, and the products differ by platform. Android's minimum scaling span (27 mm, about 170 dp)
swallows small pinches: the first run's 100 → 200 dp spans reported 3 updates.

**I4, drag and drop.** iPhone and iPad: XCUITest press 1.2 s, drag 0.9 s. Android: `input draganddrop` over 2.5 s.

| Case | iPhone, iPad | Android |
|---|---|---|
| To the accepting target | `DragStarting@100,30` (source-local), `DragOver` 45–46 times, `Drop@100,45` (target-local) with the text **and the in-process object, the same instance**, `Handled false`, then `DropCompleted` | the same; the first `DragOver@0,0`; 144 `DragOver`s |
| To the rejecting target (`AcceptedOperation = None`) | `DragOver`s, then `DropCompleted`; **no `Drop`, no `DragLeave`** | the same |
| To a target in another layout | `DragLeave` on the target passed over, then `DragOver`s and `Drop` on the far one | the same |
| Onto the source | `DragStarting`, `DropCompleted` (a cancel) | the same |
| Unmounted mid-session | **the app crashed**: the first iPhone run tore the tree down while the self-drop's session was ending; `DragAndDropDelegate.SessionWillEnd` dereferences `cdi.View.Handler.PlatformView` (lines 53–61), the handler was gone, and the `NullReferenceException` aborted the app | — |
| Mac Catalyst (I4b), injected drags | no session starts, with either event builder | — |

One iPhone run reported a drop at `-32,45` instead of `100,45`; the iPad's and every later run's were `100,45`.

**I5, context menus.**

| Case | Mac Catalyst (injected secondary click) | iPhone, iPad, Android (real 1.5 s press) |
|---|---|---|
| The label's flyout | an `NSMenu`: `Copy; —; —; More {Deep}; Disabled (disabled)`. **The item's accelerator isn't shown**, and the one separator is drawn twice. Performing `Copy` raises `Clicked` | **nothing presented**; no interaction is attached |
| Opened again | the same menu, `Clicked` again | — |
| The button's flyout | its menu; the item's `Clicked` | a long press raises the button's `Clicked` |
| An item's text changed after mount | the next open shows `Copy changed` (MAUI builds the menu at each presentation) | — |
| The flyout replaced | the new items; performing one raises its `Clicked` | — |
| Cleared | no menu; the interaction removed | — |

**I6 and I7, the menu bar and accelerators.**

*Mac Catalyst.* MAUI's `BuildMenu` ran but added nothing: it picks a window scene whose appearance is active, and the
locked screen left none, so the page's items never reached the menu. The fixture's app delegate then performs MAUI's own
step for the window (the window handler's `MenuBar` mapping while MAUI's menu builder is set, exactly as `BuildMenu` does
for an active scene), labelled a prototype. With it:

| Case | Result |
|---|---|
| AppKit's main menu | `File`: `Reactor File Item [⌘y]` inserted first, then three separators, then AppKit's items. `Reactor` after File: `Gamma; Alpha [⌘k]; Beta [⇧⌃j]; Upper [⌘⇧u]; Bare [g]; —; —; Sub {Deep [⌘⌥d]}; Off [⌘l] (disabled)`. MAUI's `Ctrl` is **Control (⌃), not Command**; an upper-case key with Shift is normalized; one separator is drawn twice |
| Items performed (a click's action) | `Clicked` for each; the disabled item: nothing |
| Accelerators typed | ⌘K, ⌃⇧J, ⌘⇧U, G, ⌘⌥D: one `Clicked` each; ⌘L (disabled): nothing |
| G and H typed into a focused entry | the entry reads `gh`; **the bare-key accelerator doesn't fire** while a text input has focus |
| An item renamed and an item added at runtime | **not reflected, and no rebuild is requested** (the menu handlers were disconnected right after the build); an item disabled at runtime **is** reflected (AppKit validates it live through MAUI's `ValidateCommand`) |
| A rebuild requested by hand after that | **the custom `Reactor` menu disappears**; File keeps its item |
| A page without items, then back | the File item leaves and returns; **the `Reactor` menu stays missing** |
| The page's items replaced by fresh instances (new `MenuBarItem` and `MenuFlyoutItem` objects), twice | both menus rebuilt correctly each time; performing an item raises its `Clicked` |

*iPad, hardware keyboard.* UIKit builds the menu lazily, when it is first needed (the first key). ⌘K, ⌃⇧J and G fire
their items; G typed into a focused entry types (`G`, auto-capitalized) and fires nothing. After the runtime rename and
add, ⌘B (the added item's accelerator) fires nothing and `BuildMenu` doesn't run again. After fresh instances, ⌘K fires the
fresh item and `BuildMenu` runs on that key. *iPhone:* `BuildMenu` never runs. *Android:* nothing: no menu bar; Meta+K,
Ctrl+Shift+J, G and Ctrl+K do nothing; typing into an entry works.

**I8, tooltips.**

| Case | Apple | Android |
|---|---|---|
| Set, changed, a number | `UIToolTipInteraction.DefaultToolTip` `'Hello tip'`, `'Changed tip'`, `'42'` (MAUI calls `ToString`) | `TooltipText`, the same |
| Cleared, empty | the interaction stays with an empty tooltip (shows nothing) | empty |
| Shown | Mac: an injected hover shows no tooltip window (AppKit tracks the real cursor); iPad: no hover driver; iPhone: no pointer at all | not measured (a tooltip popup takes no focus, which the instrument reads) |
| A tap on a label with a tooltip | `Tapped`; a button's `Clicked` | the same |
| A 1.5 s hold on that label | iPhone: nothing; **iPad: `Tapped`** | **`Tapped`** (MAUI's tap fires on release, whatever the duration) |

**I9, keyboard navigation.** Plain MAUI and the direct registry read the same on every device.

| Case | Mac Catalyst (Quartz keys) | iPad (`mobile: keys`) | Android (adb) |
|---|---|---|---|
| Tab ×7 from e1 | `e2, e3, e4, ed`, then the editor keeps focus and **inserts a tab** | the same | `e2, e3, e4, b, s, ed, e1` (wraps) |
| Order | **reading order** (geometry), not declaration order; the button and the switch are skipped (no Full Keyboard Access) | the same | reading order; every focusable view, buttons and switches included |
| ⇧Tab ×2 from the editor / e1 | stays in the editor (no tab inserted) | stays in the editor, **inserts a tab** | from e1: `ed, s` |
| Prototype: a Tab key command with priority on the page's controller | fires on every Tab and the system moves nothing, **inside the editor too** | the same | — |
| The same without priority | never fires; the system moves focus | the same | — |
| Prototype: next-focus ids e1→e2→e3→e4 | — | — | honoured, then `e4 → b` (the default search continues) |
| e3 not focusable | — | — | skipped (and no longer focusable by touch) |
| e1→e2→e4, e3 unchained but focusable | — | — | `e2, e4, e3`: the default search comes back to e3 |
| e2 and e3 both naming e4 | — | — | **the app hangs (ANR)** on the Tab from e4 |

**I10, pan data.** A 150-unit real drag over 600 ms.

| | iPhone, iPad | Android |
|---|---|---|
| Sequence | `Pressed@150,80`, `Moved` 153 … 160, **`Started` after 10 points of hysteresis**, then each `Running` beside one `Moved` | `Pressed@150,80`, `Started` and `Running:19` at once (no hysteresis), each `Running` beside one `Moved` |
| Totals | `Running` totals = the native recognizer's location − its location at `Started` (164 − 160 = 4) | totals = `Moved` − `Pressed` |
| Native | location and velocity readable from MAUI's `UIPanGestureRecognizer` at each update (≈207–276 points/s) | — |
| End | `Completed` with 0, 0 (MAUI's) | `Completed` 0, 0, then `Released` |
| Mac Catalyst | injected drags: nothing | — |

### 2.2 What the measurements establish

- **Gesture recognizers exist only on Controls views**, MAUI attaches them to the outer native, and a direct view needs
  either a Controls view (spec 905 GS1) or recognizers of Reactor's own, which work on its native ⟨I1⟩.
- **Tooltips and context flyouts are core interfaces**: any `IView` implementing `IToolTipElement` or
  `IContextFlyoutElement` gets MAUI's mapping, a direct view included ⟨I1⟩. Context menus exist on Mac Catalyst only;
  iOS, iPadOS and Android show nothing ⟨I5⟩ (Android's `MenuFlyoutHandler` throws `NotImplementedException`).
- **Pointer semantics differ by platform**: hover only with a real pointer; a press dragged out ends in `Exited` on iOS and
  in `Released` on Android; the order of `Tapped` differs ⟨I2⟩.
- **MAUI's pinch updates are not WinUI's**: per-update, differences on iOS and ratios on Android, both scaled by the view's
  own `Scale` ⟨I3⟩.
- **Drag payloads stay in process**: an object in `Data.Properties` arrives as the same instance ⟨I4⟩. **Unmounting a
  drag source while its session ends crashes iOS** ⟨I4⟩.
- **The menu bar must be rebuilt from fresh MAUI objects**: MAUI ignores runtime changes to items it has built, and a
  rebuild with reused objects drops a custom top-level menu ⟨I6⟩. It is lazy on the iPad and is built only for an active
  window scene.
- **MAUI's accelerators are literal**: `Ctrl` is ⌃ on Apple; only the first accelerator counts; context menus drop them
  ⟨I5, I6⟩.
- **Tab order is the platform's reading order**, Apple reaches text inputs only and an editor traps Tab there; Android's
  next-focus ids give full control, but **two predecessors of one view hang the app** ⟨I9⟩. On Apple, a priority key
  command takes Tab before the focus system and the editor ⟨I9⟩.
- **WinUI's pan fields are computable**: positions from the pointer recognizer or the native one, velocity from the native
  one on Apple; MAUI's end carries zero totals ⟨I10⟩.

**What they left open:** real pointer input on Mac Catalyst (hover, primary clicks on recognizers, tooltips, drags,
trackpad pinch), hover on the iPad, a tooltip actually shown, the menu bar of an app that becomes active after a rebuild,
the menu bar under Shell and a navigation stack, and Tab order under RTL (§6, §7.9).

## 3. 4e-1: pointer, pinch, pan convergence, drag and drop

### 3.1 What WinUI has, and what moves to the core

| Feature | WinUI as built | MAUI's own | 4e-1 |
|---|---|---|---|
| Pointer | `ElementModifiers.OnPointerPressed` … `OnPointerExited`, raw `PointerRoutedEventArgs`; any pointer, any button | `PointerGestureRecognizer` (`Buttons` mask, default primary), `PointerEventArgs` (`GetPosition(Element?)`, `Button`, `PlatformArgs`) | WinUI's five names over MAUI's recognizer and args (PT1–PT6) |
| Pinch | `PinchGestureConfig` → manipulation events; `PinchGesture(Scale cumulative, ScaleDelta, Center element-local, Phase, IsInertial)`; `GesturePhase` Began → Changed* → Ended or Cancelled | `PinchGestureRecognizer`, per-update `Scale`, normalized `ScaleOrigin`, `GestureStatus` | WinUI's shape; Reactor computes the values (PI1–PI6) |
| Pan | `PanGestureConfig`: `MinimumDistance` gating, `Axis`, `WithInertia`; `PanGesture(Translation, Delta, Velocity, Position, StartPosition, Phase, IsInertial)` | `PanGestureRecognizer`, `PanUpdatedEventArgs(StatusType, TotalX, TotalY)`; shipped in Reactor as `.OnPan(Action<PanUpdatedEventArgs>)` | WinUI's shape added, MAUI's kept (PN1–PN7; decision 4) |
| Drag and drop | `DragSourceConfig`, `DropTargetConfig`, `DragData` (typed payloads, text, URIs, HTML, RTF, files, bitmaps, custom formats; WinRT `DataPackage`), `DragTargetArgs` (`Data`, `Position`, `AllowedOperations`, `Modifiers`, `AcceptedOperation`, `UIOverride`), `DragOperations` (Copy, Move, Link), `DragEndContext`, `DragOperationNegotiation` | `DragGestureRecognizer` (`DragStarting`, `DropCompleted`), `DropGestureRecognizer` (`DragOver`, `DragLeave`, `Drop`), `DataPackage` (`Text`, `Image`, `Properties`), `DataPackageOperation` (None, Copy) | WinUI's names and shapes; typed payloads and text in process, per-drag sessions, a native lease (DD1–DD8, OW1–OW4) |

**What moves.** WinUI's gesture and drag records are not framework-neutral: `PanGesture`, `PinchGesture` and
`DragTargetArgs` hold `Windows.Foundation.Point`, `DragData` and `DragTargetArgs` use WinRT data-transfer types
(`StandardDataFormats`, `IStorageItem`, `RandomAccessStreamReference`, `DragDropModifiers`), and the configs reference
them. Moving them to the core would change their member types, which breaks WinUI binary compatibility, so they don't
move. Five types reference only `System` and move into `Microsoft.UI.Reactor.Core.dll`, namespace
`Microsoft.UI.Reactor.Input`, in `src/Reactor.Core/Input/`:

- `GesturePhase` and `PanAxis` (`Input/Gestures.cs` 13–37);
- `DragOperations` and `DragEndContext` (`Input/DragOperations.cs`);
- `DragOperationNegotiation` (`Input/DragConfigs.cs` 65–80).

**How WinUI stays compatible** (spec 905 §3.2's procedure):

- **Type forwards:** five `TypeForwardedTo` entries in `src/Reactor/TypeForwards.cs`. The `// <snippet:gesture-phases>`
  region moves with `GesturePhase`; the template that extracts it (`focus-and-input-internals.md.dt` 175) changes only
  its source path, and its compiled page must be identical.
- **API index:** `skills/reactor.api.txt` and its plugin copy must be **byte-identical** after the move. The index already
  emits the core's public types; the check runs SignaturesGen before and after the move on the same machine (§3.6).
- **Binary compatibility:** a consumer precompiled against the pre-move `Reactor.dll` runs unchanged against the post-move
  pair; positive control: the same run without the forwards fails with `TypeLoadException`.
- **Behaviour:** nothing in WinUI changes; `Reactor.Tests` and the WinUI selftests run on CI.
- **Source compatibility of the re-declared records:** a linked-source consumer (one set of `.cs` files that builds
  `PanGesture`, `PinchGesture`, `DragData` and `DragTargetArgs` values, reads their shared members, and calls
  `.OnPan(g => …)`, `.OnPinch(…)`, `.OnDragStart<…>(…)` and `.OnDrop<…>(…)`) compiles separately against each renderer
  (§3.6).

**One renderer per compilation.** The records MAUI re-declares share full names with WinUI's but are different types in
different assemblies: source compatible, **not binary interchangeable**. A library compiled against one renderer doesn't
run against the other; a library that serves both is built twice (multi-targeted or linked source). The README says so.

**What MAUI declares** under WinUI's full names (spec 901 §13.1: an app references one renderer, so the names never meet),
in `src/Reactor.Maui/Input/`: `PanGesture`, `PinchGesture` (with `Microsoft.Maui.Graphics.Point`), `PanGestureConfig`,
`PinchGestureConfig`, `DragData`, `DragSourceConfig`, `DropTargetConfig`, `DragTargetArgs`. Code written against these
names compiles for either renderer as long as it uses the members both have (§3.2).

### 3.2 API

```csharp
// Shared core (moved; forwarded from Reactor.dll). Unchanged members.
namespace Microsoft.UI.Reactor.Input;
public enum GesturePhase { Began, Changed, Ended, Cancelled }
public enum PanAxis { Both, Horizontal, Vertical }
[Flags] public enum DragOperations { None = 0, Copy = 1, Move = 2, Link = 4, All = Copy | Move | Link }
public readonly record struct DragEndContext(DragOperations CompletedOperation, bool WasCancelled);
public static class DragOperationNegotiation { public static DragOperations Negotiate(DragOperations source, DragOperations target); }

// MAUI renderer, WinUI's full names and members; Point is Microsoft.Maui.Graphics.Point.
namespace Microsoft.UI.Reactor.Input;
public readonly record struct PanGesture(Point Translation, Point Delta, Point Velocity, Point Position, Point StartPosition, GesturePhase Phase, bool IsInertial);
public readonly record struct PinchGesture(double Scale, double ScaleDelta, Point Center, GesturePhase Phase, bool IsInertial);
public sealed record PanGestureConfig(Action<PanGesture> OnChanged)
{
    public Action<PanGesture>? OnBegan { get; init; }
    public Action<PanGesture>? OnEnded { get; init; }
    public Action<PanGesture>? OnCancelled { get; init; }
    public double MinimumDistance { get; init; }
    public PanAxis Axis { get; init; } = PanAxis.Both;
    public bool WithInertia { get; init; }   // accepted, not supported: IsInertial is always false (decision 6)
}
public sealed record PinchGestureConfig(Action<PinchGesture> OnChanged) { /* OnBegan, OnEnded, OnCancelled, WithInertia */ }

/// <summary>A drag's payload. In process: typed payloads, text and custom formats; no files, bitmaps or cross-app formats.</summary>
public sealed class DragData
{
    public static DragData Text(string text);
    public static DragData Typed<T>(T payload);
    public static string TypedFormatId<T>();
    public DragData WithText(string text);
    public DragData WithTypedPayload<T>(T payload);
    public DragData WithCustomFormat(string formatId, object payload);
    public IReadOnlyCollection<string> AvailableFormats { get; }
    public bool HasFormat(string formatId);
    public bool TryGetText(out string value);
    public bool TryGetTypedPayload<T>(out T payload);
    public bool TryGetCustomFormat<T>(string formatId, out T value);
}
public sealed record DragSourceConfig(Func<DragData> GetData) { /* AllowedOperations, CanDrag, OnEnd */ }
public sealed record DropTargetConfig { /* OnDrop, TypedDrop, OnDragEnter, OnDragOver, OnDragLeave, AcceptedOperations */ }
public sealed class DragTargetArgs
{
    public DragData Data { get; }
    public Point Position { get; }                       // target-local
    public DragOperations AllowedOperations { get; }
    public DragOperations AcceptedOperation { get; set; }
    // WinUI's Modifiers (DragDropModifiers) and UIOverride (DragUIOverride) have no MAUI counterpart.
}

namespace Microsoft.UI.Reactor.Maui;
public sealed record ViewModifiers
{
    // … existing members …
    public Action<object, PointerEventArgs>? OnPointerPressed { get; init; }
    public Action<object, PointerEventArgs>? OnPointerMoved { get; init; }
    public Action<object, PointerEventArgs>? OnPointerReleased { get; init; }
    public Action<object, PointerEventArgs>? OnPointerEntered { get; init; }
    public Action<object, PointerEventArgs>? OnPointerExited { get; init; }
    public Microsoft.UI.Reactor.Input.PinchGestureConfig? Pinch { get; init; }
    public Microsoft.UI.Reactor.Input.PanGestureConfig? Pan { get; init; }       // beside the shipped OnPan
    public Microsoft.UI.Reactor.Input.DragSourceConfig? DragSource { get; init; }
    public Microsoft.UI.Reactor.Input.DropTargetConfig? DropTarget { get; init; }
}

public static class ViewElementExtensions
{
    public static T OnPointerPressed<T>(this T element, Action<object, PointerEventArgs> handler) where T : ViewElement;
    public static T OnPointerMoved<T>(this T element, Action<object, PointerEventArgs> handler) where T : ViewElement;
    public static T OnPointerReleased<T>(this T element, Action<object, PointerEventArgs> handler) where T : ViewElement;
    public static T OnPointerEntered<T>(this T element, Action<object, PointerEventArgs> handler) where T : ViewElement;
    public static T OnPointerExited<T>(this T element, Action<object, PointerEventArgs> handler) where T : ViewElement;

    public static T OnPinch<T>(this T element, Action<PinchGesture> onChanged, Action<PinchGesture>? onEnded = null,
        Action<PinchGesture>? onBegan = null, Action<PinchGesture>? onCancelled = null, bool withInertia = false) where T : ViewElement;
    public static T OnPan<T>(this T element, Action<PanGesture> onChanged, Action<PanGesture>? onEnded = null,
        Action<PanGesture>? onBegan = null, Action<PanGesture>? onCancelled = null, double minimumDistance = 0,
        PanAxis axis = PanAxis.Both, bool withInertia = false) where T : ViewElement;
    [OverloadResolutionPriority(1)]   // R1: every call that compiled before 4e keeps binding here
    public static T OnPan<T>(this T element, Action<PanUpdatedEventArgs> onPan) where T : ViewElement;   // shipped

    public static T OnDragStart<T, TPayload>(this T element, Func<TPayload> getPayload, DragOperations? allowedOperations = null, Action<DragEndContext>? onEnd = null) where T : ViewElement;
    public static T OnDragStart<T>(this T element, Func<DragData> getData, DragOperations? allowedOperations = null, Action<DragEndContext>? onEnd = null) where T : ViewElement;
    public static T DraggableWhen<T>(this T element, Func<bool> canDrag) where T : ViewElement;
    public static T OnDrop<T, TPayload>(this T element, Action<TPayload> onDrop, DragOperations acceptedOps = DragOperations.All) where T : ViewElement;
    public static T OnDrop<T>(this T element, Action<DragTargetArgs> onDrop, DragOperations acceptedOps = DragOperations.All) where T : ViewElement;
    public static T OnDragEnter<T>(this T element, Action<DragTargetArgs> handler) where T : ViewElement;
    public static T OnDragOver<T>(this T element, Action<DragTargetArgs> handler) where T : ViewElement;
    public static T OnDragLeave<T>(this T element, Action<DragTargetArgs> handler) where T : ViewElement;
}
```

`PointerEventArgs`, `PanUpdatedEventArgs` and `Point` are MAUI's types, already in the package's implicit usings.
**The two `OnPan`s (R1).** Every call that compiled before 4e must keep binding to the shipped overload, and a call that
compiles only against `PanGesture` must reach WinUI's. The shipped overload carries
`[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]`, which C# 13 and later honour among the extension
methods of one static class (both live in `ViewElementExtensions`; the package builds with C# 15 on `net11.0`). A probe
on this SDK (`~/.cache/devruns/4e/orp`, stubs with the real signatures' shapes) bound all fifteen corpus cases as intended,
**with the attribute and also without it**: the optional-parameter tie-break that the reviews doubted held in every case
probed (`_ => {}`, `e => {}`, an object-consuming lambda, both explicitly typed lambdas, both method groups, both named
arguments, `null`, member access on each shape, extra WinUI arguments). The attribute stays: it makes the preference
explicit and keeps it if a later WinUI parameter list loses its optional parameters. The corpus becomes the first
implementation step, compiled against the real package (§3.6). **Fallback:** if any corpus case is ambiguous or binds to
the wrong shape against the real package, WinUI's shape ships under a distinct name, `.OnPanGesture(…)`, documented as a
MAUI-side difference; ambiguity never ships.

**Ports, mapped:**

| Port pattern | Reactor |
|---|---|
| PointOfSale's product card dragged to the cart (`HomePage.xaml` 40, 185; `.xaml.cs` 77–133) | `Card(item).OnDragStart(() => item, onEnd: _ => setDragging(false))`; the cart `.OnDrop<CartView, Item>(addToOrder)` |
| PointOfSale's `AcceptDrop` visual state (`OrderCartView.xaml` 9) | `.OnDragEnter(_ => setAccepting(true)).OnDragLeave(_ => setAccepting(false))`, the look from state |
| `PointerOver` states on custom content | `.OnPointerEntered((_, _) => setHover(true)).OnPointerExited((_, _) => setHover(false))` |

### 3.3 Rules

#### 3.3.1 Pointer

- **PT1. Controls views.** Any pointer modifier adds one `PointerGestureRecognizer` to the Controls view (added once,
  removed when all five clear, the callback read from the live element, spec 905 GS3). On the direct registry a pointer
  modifier makes the view a Controls view, like tap, swipe and pan (spec 905 GS1, decision 8) ⟨I1⟩.
- **PT2. Buttons.** The recognizer's mask is primary and secondary, so `OnPointerPressed` sees both buttons as on WinUI;
  `PointerEventArgs.Button` says which. On Mac Catalyst a secondary mask adds MAUI's `FakeRightClickPointerInteraction`
  and its recognizers, which MAUI never removes ⟨I1⟩: Reactor removes them when it removes the recognizer. How the
  secondary button coexists with a declared context flyout belongs to 4e-2 (§7.4.1); 4e-1 declares no context flyout.
- **PT3. Platform semantics are MAUI's, documented** ⟨I2⟩: hover requires a real pointer (Mac, an iPad with a pointer,
  Android with a mouse); a touch on iOS reports no `Entered`; a press dragged out of the view reports `Exited` and nothing
  more on iOS, and `Moved` past the bounds then `Released` on Android; with a tap recognizer the order is `Pressed,
  Released, Tapped` on iOS and `Pressed, Tapped, Released` on Android. Reactor doesn't normalize them (decision 7).
- **PT4. Positions are MAUI's** `GetPosition(relativeTo)`; the sender is the Controls view, so `e.GetPosition(s as View)`
  is view-local (`(Element)s` doesn't compile under the package's `Element` alias, review of #25). Physical under RTL (spec 905 FD9).
- **PT5. Sequences are owned** (§3.3.5): a press sequence (`Pressed` → `Moved`* → `Released` or `Exited`) and a hover
  sequence (`Entered` → `Moved`* → `Exited`) belong to the epoch they started in; their later events are dropped after
  a change of owner, until the next `Pressed` or `Entered`.
- **PT6. No other pointer events.** WinUI's `OnPointerCanceled`, `OnPointerCaptureLost` and `OnPointerWheelChanged` have
  no MAUI source (§8).

#### 3.3.2 Pinch

- **PI1. Controls views**, one `PinchGestureRecognizer`, as PT1.
- **PI2. Cumulative normalization (R6).** Reactor recovers each update's ratio `r` and keeps the cumulative scale:
  - **Android:** MAUI's value is `d = 1 + (r − 1)·k` (`PinchGestureHandler.cs` 36), with `k` the view's `Scale` MAUI
    captured at `Started` (line 63). Reactor captures `k` at the same `Started` and inverts with it,
    `r = 1 + (d − 1)/k`. A `Scale` the app writes during the pinch (the common "scale the view by the pinch" pattern)
    changes neither MAUI's `k` nor Reactor's: Reactor never re-reads the view's `Scale` mid-pinch.
  - **iOS and Mac Catalyst:** MAUI's value is a difference of UIKit's cumulative scale ⟨I3⟩, so Reactor reads UIKit's
    cumulative scale from the native `UIPinchGestureRecognizer` MAUI attached (its `Scale`, which MAUI never resets,
    lines 306–337) at each update, and `r` is the ratio of consecutive cumulative scales. It doesn't depend on `k`.
  - **As built (§3.8.4 deviation 2):** Android's detector measures the fingers in the view's coordinates, so `r` is
    also multiplied by the ratio of the view's scales at the two events.
  - `Scale` is the product of the ratios on Android and UIKit's own on Apple; `ScaleDelta = r`; `Center = ScaleOrigin ×
    (Width, Height)`, view-local, unscaled ⟨I3⟩ (decision 5).
- **PI3. Phases, as WinUI as built** (`Reconciler.Gestures.cs` 478–510, 561–569): MAUI's `Started` raises nothing; the
  first `Running` raises `onBegan` and then `onChanged` with the same values (WinUI defers `Began` to the first delta so it
  carries real data); each later `Running` raises `onChanged`; `Completed` raises `onEnded` with `Scale 1`, `ScaleDelta 1`
  and the last centre, as WinUI's does (MAUI's own end reports 1 at (0, 0) ⟨I3⟩); `Canceled` raises `onCancelled`, and
  neither end is raised unless `onBegan` was. `IsInertial` is always false (decision 6).
- **PI4. MAUI's iOS bookkeeping.** MAUI doesn't reset its previous scale on `Cancelled` (line 347 resets on `Ended`
  only); reading the native scale (PI2) makes Reactor's values independent of it.
- **PI5. Cancel and restart.** Every `Started` opens a fresh session (cumulative 1, `k` captured, `onBegan` pending). A
  `Started` while a session is still open (a missing end) first closes the old one with `onCancelled` if it began. A
  session never carries state into the next.
- **PI6. Replacement and nesting.** A change of the view's native or container (an eligibility replacement, a wrapper
  added by a clip or shadow, to which MAUI moves its recognizers) retires the open session (§3.3.5): no further callback,
  no end. Inside a scroll view, which input reaches the pinch and which the scroll view keeps is the platform's
  arbitration through MAUI's recognizers; the implementation characterizes it first and gate premise 2 pins it.

#### 3.3.3 Pan

Every rule below is WinUI's reconciler as built (`Reconciler.Gestures.cs` 437, 450–476, 529–558), with MAUI's events
as the source.

- **PN1. One recognizer for both shapes.** WinUI's `.OnPan(…)` and MAUI's `.OnPan(Action<PanUpdatedEventArgs>)` share
  MAUI's one `PanGestureRecognizer`; both may be set, and each receives its own shape. Overload resolution: §3.2 (R1).
- **PN2. Translation and delta.** On every MAUI `Running`, gated or not, `t = (TotalX, TotalY)` restricted by `Axis` (the
  other component 0, as WinUI's manipulation mode does, lines 182–201), `Delta = t − last`, then `last = t` (lines
  459–468: WinUI updates its last translation **before** the threshold test). So the first `Delta` delivered after the
  threshold is the latest platform increment, not the translation since the start. `Translation` counts from where the
  platform's pan began: after UIKit's 10-point hysteresis on Apple, from the press on Android ⟨I10⟩.
- **PN3. Position: the native event's** (line 535, `e.Position`), never `StartPosition + Translation`.
  - **Apple:** the location of MAUI's `UIPanGestureRecognizer` in the view, read in the callback (`LocationInView`)
    ⟨I10⟩.
  - **Android:** MAUI's pan event carries no position, and MAUI raises the pan before the pointer recognizer for the same
    `MotionEvent` ⟨I10⟩. Reactor adds a pointer recognizer beside the pan recognizer and holds each pan update until the
    pointer event with the same `MotionEvent` event time arrives in the same dispatch, whose position (view-local)
    completes it; if none arrives in that dispatch the update is delivered at its end with the last native position and
    counted. The first implementation step confirms the one-to-one pairing on the emulator (§3.6).
- **PN4. Start position** (line 437, the manipulation start): Apple, the native location at MAUI's `Started`; Android, the
  `Pressed` event's position.
- **PN5. Velocity in WinUI's actual unit.** WinUI passes `e.Velocities.Linear` (line 534), which WinUI reports in DIP
  **per millisecond**, while its record documents "per second" (`Input/Gestures.cs` 46). MAUI follows the as-built
  unit: Apple, the native `VelocityInView` (points per second) ÷ 1000; Android, a `VelocityTracker` fed the paired
  `MotionEvent`s, in pixels per millisecond ÷ the density. The documentation discrepancy is a WinUI follow-up (§6
  question 7), not changed here.
- **PN6. Gating and phases.** No callback until `|t| ≥ MinimumDistance`; then `onBegan` once, followed by `onChanged`,
  both with the same `t`, `Delta`, position and velocity (lines 470–475). `Completed` raises `onEnded` with
  `Translation = last`, `Delta` zero, the final native position and velocity (lines 547–558); `Canceled` raises
  `onCancelled` with the last values; neither unless `onBegan` fired; then the state resets (lines 581–585).
  `IsInertial` is always false (decision 6).
- **PN7. Physical** under RTL (spec 905 FD9). **Owned** (§3.3.5).

#### 3.3.4 Drag and drop

- **DD1. Controls views.** A drag source adds one `DragGestureRecognizer`, a drop target one `DropGestureRecognizer`, as
  PT1; the direct registry renders Controls views for them (decision 8).
- **DD2. Sessions.** At `DragStarting` (after `CanDrag`; false cancels) Reactor creates a **drag session**: an identity,
  the **pinned** `DragData` (the source's `GetData` called once), the source's `AllowedOperations`, its owner (node and
  epoch, §3.3.5), and an empty committed operation. The package carries the session in `DataPackage.Properties` under a
  Reactor key, and the payload's text in `DataPackage.Text`. A target reads the session's `DragData`: in process it is the
  same instance ⟨I4⟩, and a render of the source after the start doesn't change it. A package without the key (text
  from elsewhere) is a session-less drag whose `DragData` holds that text; its visit state is keyed by the package
  instance.
- **DD3. Negotiation (R5),** as WinUI's `Reconciler.DragDrop.cs` 261–271. Before invoking `OnDragEnter` or `OnDragOver`,
  Reactor sets `args.AcceptedOperation = Negotiate(allowed, target.AcceptedOperations)`; the callback may change it; the
  result is propagated: `None` (an explicit rejection, or an empty intersection) is written to MAUI as `None` (no `Drop`
  ⟨I4⟩), anything else as Copy (MAUI's only accepting operation). That result is the visit's **proposed** operation. At
  `Drop`, the target's callbacks run with the same pre-populated default (WinUI's typed drop accepts when the payload
  matches, `ElementExtensions.cs` 530–547); a non-`None` result is the session's **committed** operation. Success means
  a committed drop; a proposal alone never completes a session.
- **DD4. Visits.** A visit is (target, session). `OnDragEnter` is raised before the first `DragOver` of a visit (MAUI has
  no enter); `OnDragLeave` on MAUI's `DragLeave`. A visit's state (entered, proposal) is cleared on `DragLeave`, on
  `Drop`, on the session's terminal (which covers a rejected drop, where MAUI raises neither `Drop` nor `DragLeave`
  ⟨I4⟩), and when the target unmounts or changes owner. The next `DragOver` after a clear starts a new visit and raises
  `OnDragEnter` again.
- **DD5. The native-session lease (R3).** A source's native must outlive any disconnect while its platform session runs:
  MAUI's iOS delegate dereferences `cdi.View.Handler.PlatformView` when a session ends (`DragAndDropDelegate.cs` 53–61), and
  a disconnected handler crashed the app ⟨I4⟩.
  - **The mechanism.** At `DragStarting` Reactor sets the source view's `HandlerProperties.DisconnectPolicy` to `Manual`
    (remembering the prior value). MAUI's `DisconnectHandlers` skips a `Manual` view **and its subtree** when it builds the
    list of views to disconnect (`ViewExtensions.cs` (Core) 31–60). Every recursive disconnect path goes through it:
    Reactor's release of the topmost removed native (`ReactorRoot.cs` 1062–1090 → `RemovedViews.Release`,
    `ViewHandler.cs` 296–317, immediately or at unload), a ghost's ledger release (`ReactorRoot.Animations.cs` 1411), and
    MAUI's own disconnect of a popped page and its content. So a source unmount, an ancestor's or page's removal and
    navigation all leave the source's handler connected.
  - **What stays immediate.** Logical unmount, effect cleanups, ref release, removal from the native tree, and the end of
    user callbacks for an unmounted source: the lease holds only the native's handler.
  - **The completion observer is held too.** While leased, clearing `.OnDragStart` or an eligibility change doesn't
    remove the `DragGestureRecognizer` (MAUI would remove its drag interaction mid-session, `GesturePlatformManager.iOS.cs`
    950–951); the recognizer stays, its events routed to the session rather than the element, and its removal is
    deferred to the terminal.
  - **Exits and ghosts.** A source that also exits holds two claims on its native (the lease and the ghost's ledger);
    the native is disconnected when the last is released.
  - **As built (§3.8.4 deviation 5):** a drop target is leased for its visit too (leases are counted per view).
- **DD6. Terminal.** A session ends only on **confirmed native termination**: MAUI's `DropCompleted` on the source
  (after a drop, a rejection and a cancel ⟨I4⟩), or the app's teardown. **The first implementation step** characterizes,
  on the iPhone, iPad and Android, which terminations raise `DropCompleted`: a committed drop, a rejection, a cancel, a
  drop on another app, the app backgrounded mid-drag.
  - **As built (§3.8.4 deviation 3):** on Android the window root's own `ACTION_DRAG_ENDED` for the session is a
    confirmed termination too, latched like `DropCompleted`.
  - **No release backstop.** Inactivity doesn't prove the native drag has ended, and releasing a source whose session is
    still alive recreates the iOS crash. A session that sees no activity for 60 s logs one diagnostic and, where the
    platform allows it, requests cancellation (Android: `View.CancelDragAndDrop()`, API 24+; iOS has no public
    cancellation); it **never** releases the lease. **Trade-off, documented:** a termination MAUI never reports leaks the
    source's handler (and its subtree) until the app ends: bounded to one native subtree per such drag, and preferred to
    a crash.
  - **Latch, then defer (MAUI's enumeration).** MAUI raises `DropCompleted` from inside a `foreach` over
    `view.GestureRecognizers` (`DragAndDropDelegate.cs` 140–153, called at 252–255; Android's handler alike). Removing the
    recognizer there would modify the collection being enumerated (`InvalidOperationException`). So Reactor's
    `DropCompleted` handler only **latches** the termination, synchronously and idempotently (the session's state flips to
    Terminated; a second signal is ignored), and **posts** the rest to the dispatcher, to run after MAUI's dispatch has
    unwound: the recognizer's removal, the disconnect and the lease's release, and the user's `onEnd`.
  - **The posted terminal** runs **exactly once**: it restores the prior disconnect policy; removes the deferred
    recognizer; disconnects the view's handlers if it was released while leased; clears every visit of the session;
    drops the session's references (payload, view, owner); **then**, and only if the source's owner is still current
    (mounted, same epoch), calls `onEnd` with the committed operation, or `(None, cancelled)` without a committed drop.
    Native cleanup never waits for, or depends on, a user callback; a callback's exception is reported after the cleanup
    (spec 905 §3.4.7).
- **DD7. Positions** are target-local (`GetPosition(target)`), physical under RTL.
- **DD8. Not modelled:** WinUI's `Modifiers` and `UIOverride`, the platform preview image (PointOfSale sets one, §6 question 4),
  files, bitmaps, HTML, RTF, URIs and drags between apps.

#### 3.3.5 Ownership epochs (R4)

- **OW1. The epoch.** Each node carrying a 4e-1 modifier has an interaction epoch. It increments when the element is
  rebound to another item (a recycled cell's `RenderRebind`, `ItemsHandlers.cs` 329, `ReactorRoot.Animations.cs` 250),
  when its native or container changes (an eligibility replacement, a new handler, a wrapper added), when its cell is
  retired (`ItemsHandlers.cs` 307–312), and at unmount and exit start.
- **OW2. Continuous gestures.** A pan, pinch or pointer sequence captures the epoch at its start. An event arriving under a
  different epoch retires the sequence: no further callback to the old element or the new one (the new element never saw
  it begin, so it gets no `onCancelled` either), and Reactor drops the sequence's state. The next start under the new
  epoch begins a fresh sequence.
- **OW3. Drags.** A source session keeps its owner's epoch; after a change its `onEnd` isn't called (DD6) and its payload
  stays pinned (DD2). A drop target whose epoch changes during a visit **rejects natively** for the rest of the visit
  (`AcceptedOperation = None` on every further `DragOver`, so the platform doesn't drop on it), and a `Drop` that still
  arrives is refused (no callback, no commit, `Handled` set): a drop can't land on the item the cell now shows.
- **OW4. The lease ignores epochs.** DD5 keeps a native safe whatever its owner does.

#### 3.3.6 Interactions with spec 905's machinery

- **Bridges and eligibility.** The 4e-1 modifiers join `NeedsControls` (`ViewElement.cs` 115–119), like tap, swipe and pan.
  A Controls view replacing a direct one gets its recognizers on its own native; nothing is carried across; the epoch
  changes (OW1). No bridge change.
- **The look patch.** None is a look property; the inventory classes them as events (§3.5). Theme switches and styles
  never touch them.
- **Animations and ghosts.** Exit start increments the epoch, which retires the view's sequences and refuses its drops;
  its recognizers stay attached (the native is MAUI's until cleanup) and raise nothing. A leased source that exits: DD5.
- **RTL.** Positions, translations, pinch centres and drop positions are physical (spec 905 FD9).
- **Inclusion.** MAUI's iOS gesture manager gives a view with a tap or long-press recognizer the button trait (and groups
  a layout's children) for accessibility (`GesturePlatformManager.iOS.cs` 769–800); pointer, pinch, pan, drag and drop
  recognizers don't. Gate premise 6 checks that no 4e-1 recognizer changes a view's inclusion (spec 905 AX5).
- **Android focusability.** MAUI makes a view focusable for a tap or long-press recognizer and never restores it when the
  recognizer is removed ⟨I1⟩. Reactor records the native's focusability before adding its first recognizer and writes it
  back when it removes the last (4e-2's Tab order relies on it).

#### 3.3.7 The integration matrix

Each case asserts a **native outcome** (what real input does, what the platform holds), not a callback count alone.

| Case | Native outcome asserted |
|---|---|
| Inherited disabled through a mixed bridge (a disabled direct layout, a Controls child with pointer, pan and a drag source; spec 905 §2.8) | real input raises no event and starts no drag session; the native reads disabled (iOS `UserInteractionEnabled` or the control's `Enabled`, Android `Enabled`); re-enabled, the same input works (positive control) |
| `InputTransparent` (spec 905 §2.11.2) on the view, then on its direct parent | a real tap reaches the view beneath (its own recognizer fires); the transparent view's recognizers raise nothing |
| Direct ↔ Controls replacement while mounted (a modifier that forces Controls added, then removed) | the recognizers are on the new native and none is left on the old (the natives' recognizer and interaction lists, I1's reader); an open sequence is retired (OW2) |
| Animated transforms (4d-2 `.Animate`, a translation and a scale mid-tween) | a real tap at the presented centre reports the view-local centre (within 2 units); a pan's positions follow the presented frame |
| Ghosts (an exit transition) | real input on the ghost's presented frame raises nothing; a drag can't start on it; a drop on it is refused natively |
| Recycled cells (`ReuseItemTrees`) | OW2 and OW3 as in `Recycle_Interaction` (§3.6) |

### 3.4 Both registries

| | Controls registry | Direct registry |
|---|---|---|
| Pointer, pinch, pan, drag, drop | MAUI's recognizers on the view | a Controls view replaces the direct one (spec 905 GS1, unchanged); its recognizers as on the Controls registry |
| Values (pinch, pan) | Reactor's computation over MAUI's events and the native recognizer | the same |
| Epochs (§3.3.5) | per node, as above | the same; the replacement itself changes the epoch |
| Leases (DD5) | the Controls view's disconnect policy | the replacing Controls view's |

### 3.5 Census and inventory

- **Modifier census** (`ModifierCensusTests`): nine new `ViewModifiers` keys, each claimed once as an **event** case
  (a callback swap without a native write, the recognizer added once and removed on clear, the direct registry rendering a
  Controls view): `OnPointerPressed`, `OnPointerMoved`, `OnPointerReleased`, `OnPointerEntered`, `OnPointerExited`,
  `Pinch`, `Pan`, `DragSource`, `DropTarget`. The floor rises from 48 to 57.
- **Inventory** (`LookInventoryTests`' `NotLook`): the nine under "an event", beside `OnTap`, `TapCount`, `OnSwipe` and
  `OnPan`.
- **Spec 902:** Pinch and pointer, drag and drop become ✅ (with the Mac's manual evidence, §3.7); row 102's `PointerOver`
  and `AcceptDrop` cite 4e-1.

### 3.6 Tests

Each oracle names the mutation that must turn it red; every zero-count oracle has a positive control in the same test.
Device oracles are computed from the driver's input (its path, times and points) and the platform's frames, never from
the equations the implementation uses.

**First implementation steps,** before product code; each result is recorded in the as-built section 4e-1 adds and a failing one stops
the work for a decision:

1. **The `OnPan` compile corpus** against the real package (R1): `_ => {}`, `e => {}`, an object-consuming lambda,
   `e => Console.WriteLine(e)`, an explicitly typed lambda of each shape, a method group of each shape, `onPan:` and
   `onChanged:` named arguments, `null`, member access on each shape (`e.TotalX`, `g.Translation`), WinUI's shape with
   extra arguments (`minimumDistance:`, a second callback). Expected bindings as in the probe (§3.2); the same corpus
   compiled **without** the attribute is recorded (the probe bound it the same way). Any wrong or ambiguous binding:
   the fallback name.
2. **Android's pan and pointer pairing** (PN3): for 200 real and in-process drag updates, the pointer event with the
   same `MotionEvent` event time arrives in the same dispatch as each pan update.
3. **Drag termination** (DD6): which terminations raise `DropCompleted` on the iPhone, iPad and Android.
4. **Baselines for the integration matrix:** plain MAUI's native outcome for a disabled view, an input-transparent view
   and a view mid-tween, so the matrix compares Reactor with MAUI where MAUI is right.

**Headless** (`tests/Reactor.Maui.Tests`; MAUI's recognizers raise their events through their `Send*` methods; the native
pinch scale, pan location and velocity, and Android's `MotionEvent`s come from a recording port).

| Test | Oracle | Mutation |
|---|---|---|
| The `OnPan` corpus (R1) | as step 1, compiled in the test project: each case's binding asserted by which `ViewModifiers` key it sets | remove the attribute **and** make WinUI's parameters required (the probe's only ambiguity risk); swap priorities |
| Pointer recognizer lifecycle (PT1, PT2) | one recognizer for any subset of the five; added once; a callback swap writes nothing and the new callback runs; removed when the last clears; on Mac Catalyst the `FakeRightClickPointerInteraction` and its recognizers removed with it; the direct registry renders a Controls view | add per render; keep the first callback; leave the Mac interaction |
| Pinch values (PI2, PI3) | Android: MAUI values from ratios `r_i` at `k = 1` and `k = 2` give back `r_i` and `Π r_i`; the view's `Scale` written between updates changes nothing (`k` from `Started`); Apple: the port's cumulative scales give back their ratios; `onBegan` and `onChanged` on the first `Running`, none on `Started`; `onEnded` with `Scale 1`, `ScaleDelta 1`, the last centre; none without `onBegan` | MAUI's value as the ratio; re-read `Scale` mid-pinch; multiply MAUI's iOS values; `onBegan` on `Started` |
| Pinch sessions (PI5, PI6) | a second `Started` resets; a `Started` with a session open cancels it first; a container change retires the session (no callback after it) | carry the cumulative scale over; no retirement |
| Pan translation and delta (PN2, PN6) | `MinimumDistance` 40, increments of 18: no callback at 18 and 36; at 54, `onBegan` then `onChanged`, both `Translation 54`, **`Delta 18`**; axis restriction zeroes the other component on every event | update the last translation only after gating (the first `Delta` 54); gate on the unrestricted length |
| Pan position and velocity (PN3–PN5) | Position equals the port's native position, not `StartPosition + Translation` (the port moves the view between updates so the two differ); Apple velocity = native ÷ 1000; Android from the tracker in DIP/ms; Android's held update completed by the paired pointer event, flushed at the dispatch's end without one | `StartPosition + Translation`; points per second; deliver the pan before the pointer event |
| Pan end (PN6) | `onEnded` with the last translation, `Delta 0`, the final position; `onCancelled` likewise; neither without `onBegan`; the state reset for the next pan | MAUI's zeros; `onEnded` without `onBegan` |
| Drag sessions and payload (DD2) | the session's payload is `GetData`'s single result; a source render mid-session doesn't change what the target reads; `CanDrag` false cancels; a foreign package's text arrives as `DragData` text | call `GetData` per `DragOver`; read the live element |
| Negotiation (DD3) | the default is set before the callback (a callback that only reads sees the negotiated value); an explicit `None` writes `None`; the matrix of allowed × accepted gives WinUI's negotiation; `onEnd` succeeds only with a committed drop | set the default after the callback (an explicit `None` overwritten); succeed on a proposal |
| Visits (DD4) | two consecutive rejected visits each raise `OnDragEnter` once and start with no stale proposal; a rejected drop's visit is cleared at the session's terminal; a target unmounted mid-visit is cleared | keep the visit after a rejected drop; enter on every over |
| The lease (DD5, DD6) | the policy set at `DragStarting` and restored at the terminal; a release of the source, of an ancestor and of the page during the session leaves the source's handler connected (the recorded `DisconnectHandlers` walk skips it); at the terminal it is disconnected iff it was released; clearing `.OnDragStart` mid-session keeps the recognizer until the terminal; `DropCompleted` raised twice and teardown: one terminal; 60 s of inactivity logs and requests cancellation but releases nothing (the lease still held); `onEnd` only for a current owner, after the cleanup; a throwing `onEnd` doesn't skip the cleanup; the session registry is empty afterwards | disconnect at unmount; lease only the topmost removed native (an ancestor's release reaches the source); remove the recognizer at clear; run the terminal twice; release on inactivity; call `onEnd` for an unmounted source; clean up after `onEnd` |
| Latch and defer (DD6) | `DropCompleted` raised the way MAUI raises it (from a `foreach` over the view's `GestureRecognizers`): no exception; inside the handler the session is Terminated and the recognizer still present; after the dispatcher runs, the recognizer removed, the lease released and `onEnd` called once | synchronous removal in the handler (`InvalidOperationException` from the enumeration) |
| Epochs (OW1–OW3) | a rebind, a native change, a retirement, an unmount and an exit start each increment the epoch; a pan, a pinch and a pointer sequence open across a rebind deliver nothing afterwards to either element; a target rebound mid-visit writes `None` on every later `DragOver` and refuses its `Drop` | no epoch check; skip the user callback but keep the native acceptance (the drop lands on the new item) |
| Ghosts | an exiting view's pointer, pinch, pan and drop callbacks never run after exit start (positive control: before it); a leased source that exits is disconnected only after both claims end | no exit gate; disconnect at the first claim |
| Focusability (§3.3.6) | the Android port's `Focusable` restored after the last tap recognizer is removed | leave MAUI's value |
| Census | the nine keys claimed; floor 57 | drop a claim |
| Names (a compile test with MAUI's and the package's implicit usings) | `PanGesture`, `PinchGesture`, `GesturePhase`, `PanAxis`, `DragData`, `DragOperations`, `DragTargetArgs` and the modifiers resolve without CS0104 beside `Microsoft.Maui.Controls` (the package imports `Microsoft.UI.Reactor.Input` globally), as spec 905 §3.12.5 checked the animation aliases | a type named like a Controls type |

**Compatibility.** The API index regenerated before and after the move is byte-identical. A consumer precompiled against
the pre-move `Reactor.dll` (gesture phases, pan axes, drag operations, negotiation, end contexts) runs unchanged, and
fails without the forwards (positive control). The **linked-source consumer** (§3.1) builds once against `Reactor`
(Windows CI) and once against `Reactor.Maui` (here), from the same files. `Reactor.Tests` and the WinUI selftests pass on
CI; the `gesture-phases` docs snippet compiles to an identical page.

**Device** (`DesktopFixtures.cs`, both registries). Manual evidence is labelled **PENDING-MANUAL** in the TAP output
and the gate report until a person records it; it never counts as a pass.

| Fixture | Oracle | Device mutant |
|---|---|---|
| `Pointer_Events` | I2's cases through Reactor's modifiers on the iPhone, iPad and Android (real taps, presses dragged out; Android's in-process hover and secondary clicks): each event's view-local position within 2 units of the driver's point; Mac Catalyst: the secondary click; hover on Mac and iPad **PENDING-MANUAL** | callbacks read from the first element |
| `Pinch_Values` | I3's pinches at the view's `Scale` 1 and 2. iOS (XCUITest): the reported cumulative `Scale` within 5 % of the pinch's factor. Android (two fingers in process): within 2 % of the last span ÷ the span at the step that raised `Started` (the driver knows both; the detector's slop makes the nominal factor the wrong oracle, ⟨I3⟩ Π 1.818 for ×2) | MAUI's value as the ratio: iOS misses by 24 % at `Scale` 1 ⟨I3⟩; on Android it matches at `Scale` 1 (there MAUI's value *is* the ratio), so the Android oracle discriminates at `Scale` 2 |
| `Pinch_Dynamic` (R6) | `onChanged` writes the view's `Scale` to the cumulative scale (the common pattern): the reported scale still tracks the driver's factor; two pinches in a row and an Android `ACTION_CANCEL` mid-pinch: each next pinch starts at 1; a shadow added mid-pinch (a new container): no callback after it, the next pinch works; the target inside a vertical `ScrollView`: the pinch reaches the target and the scroll offset is unchanged, or the platform's arbitration (characterized first) is pinned | re-read `Scale` mid-pinch; carry the session over |
| `Pan_Values` (R2) | from the driver's path: with `MinimumDistance` 40 and 18-unit steps (Android in process, exact points), `onBegan`'s translation is the path's displacement at the third step (±2) and its `Delta` one step (18 ± 2), not 54; a **diagonal** drag with `Axis.Horizontal`: every `Translation.Y` is 0 and `X` follows the path; a **moving and scaled** target (translated by a running animation, `Scale` 2): `Position` equals the driver's window point mapped into the view by its presented frame (±2), which differs from `StartPosition + Translation` by more than 10; **velocity**: 150 units over 600 ms gives a mean of 0.25 DIP/ms, every `Changed` velocity's X within [0.05, 1.0] and `|Y|` below 0.05 on the horizontal drag; `onEnded`'s translation equals the last `onChanged`'s (MAUI's is 0) | update the last translation after gating; `StartPosition + Translation`; points per second (1000× out of range) |
| `DragDrop_Reactor` | I4's cases through Reactor: the typed payload the same instance, rejection without `OnDrop`, `OnDragEnter` once per visit, `onEnd`'s operation | enter on every over; succeed on a proposal |
| `DragDrop_Negotiation` (R5) | two consecutive rejected visits on one target (each `OnDragEnter` once, no `Drop`, `onEnd` `(None, cancelled)`); accept on hover then cancel by dropping outside (no commit, `onEnd` `(None, cancelled)`); a target removed by a render mid-session (no callback on it afterwards, the next target works) | keep the visit's proposal; succeed on a proposal |
| `DragDrop_Lease` (R3) | iPhone and iPad (Android run too): during a session, each of: the source unmounted, its ancestor layout removed, its page replaced, a page popped from the navigation stack it lives in, `.OnDragStart` cleared, the drop's own callback unmounting the source, a cancel, and the source exiting with a transition. Each: the app survives, with no `InvalidOperationException`; the source's handler is connected until the session's terminal and disconnected after it (where it was released); the disconnect policy restored; one terminal; no `onEnd` for an unmounted source. I4's crash in plain MAUI is the positive control (on demand) | disconnect at unmount; lease only the topmost native; remove the recognizer synchronously in `DropCompleted` |
| `Recycle_Interaction` (R4) | a `CollectionView` with `ReuseItemTrees`, cells A and B: during a pan, a pinch and a press sequence on A's cell, a scroll from the fixture rebinds it to B: no callback reaches B's element and A's stop; a drag from A whose cell is rebound before the drop: the target receives A's payload, no `onEnd` reaches B; a drop target cell rebound mid-visit: the drop doesn't land (no `OnDrop` on B, the source's `onEnd` cancelled) | no epoch; skip the callback but keep the native acceptance |
| `Interaction_Matrix` | §3.3.7's cases on the iPhone, iPad and Android with real input (Mac Catalyst: the cases a secondary click or the dispatch-only driver can reach, the rest PENDING-MANUAL) | no exit gate; recognizers left on the old native |
| `Gestures_Census` | each 4e-1 modifier on both registries: the native recognizers I1 lists, none left after clearing (Mac: no `FakeRightClickPointerInteraction` left) | leave the interaction |

### 3.7 Gate

Hard premises, characterized first in the implementation. If one fails on a device, stop and report.

1. **Pointer**: `Pointer_Events` passes on the iPhone, the iPad and Android; on Mac Catalyst its secondary-click case.
2. **Pinch**: `Pinch_Values` and `Pinch_Dynamic` on the iPhone, the iPad and Android, at the view's `Scale` 1 and 2,
   including the nested scroll view's pinned arbitration.
3. **Pan**: `Pan_Values` on the iPhone, the iPad and Android: the threshold trace, the axis-restricted diagonal, the moving
   and scaled target and the velocity range.
4. **Drag and drop**: `DragDrop_Reactor` and `DragDrop_Negotiation` on the iPhone, the iPad and Android;
   `DragDrop_Lease` survives every case on the iPhone and the iPad and passes on Android, with no
   `InvalidOperationException` from MAUI's `DropCompleted` enumeration (a source whose `onEnd` unmounts it, or clears
   `.OnDragStart`, included); `Recycle_Interaction` on all three.
5. **The type move**: the API index byte-identical; the precompiled consumer; the linked-source consumer against both
   renderers; WinUI CI green; `git diff cb43959d -- src/Reactor src/Reactor.Core` shows only the five types' move, their
   forwards and the snippet's path.
6. **Inclusion unchanged**: spec 905's `Inclusion_Readback` passes with a 4e-1 recognizer on every view it exercises.
7. **The integration matrix** on the iPhone, the iPad and Android.
8. **Performance**: the unanimated tree within tolerance of the 4d-3 head (`cb43959d`) on every metric, both registries
   (spec 905 §2.14 premise 6); a list of 200 rows each with a pointer and a drag source mounts within tolerance of the
   same list with `OnTap`; a recycled list scrolled under a pan allocates no session state per rebind beyond the epoch.
9. **PENDING-MANUAL, never a pass:** Mac Catalyst's real pointer (hover, a primary click on a recognizer, a drag, a
   trackpad pinch) and the iPad's pointer hover, checked by a person and recorded with the gate report; until then the
   spec 902 rows say so.

Then: full device suites on all four devices; Release builds of `Reactor.Maui.slnx` and `Reactor.slnx` with no warnings;
the mutants of §3.6, headless and on a device; the census; the shipping gate (spec 905 §2.14 premise 10) with a pointer,
a pan and a drag source in the consumer; spec 902's rows; the README (one renderer per compilation, §3.1; velocity's
unit, PN5).

### 3.8 As built

4e-1 was implemented on `maui/phase-04e-desktop` from the confirmation-round fixes (`af0891d9`), on the 4d-3 gated head
(`cb43959d`). `git diff cb43959d -- src/Reactor src/Reactor.Core` shows only the five types' move, their forwards and
the snippet's path (gate premise 5).

#### 3.8.1 Commits

| Commit | What |
|---|---|
| `1c0e1b30` | The core move: `GesturePhase`, `PanAxis` (`Input/GestureTypes.cs`), `DragOperations`, `DragEndContext`, `DragOperationNegotiation` (`Input/DragOperations.cs`) into `Microsoft.UI.Reactor.Core`, five `TypeForwardedTo`, the `gesture-phases` snippet path |
| `73318daf` | The renderer (`Input/Gestures.cs`, `Input/DragData.cs`, `Handlers/Interaction.cs`, `Handlers/DragSessions.cs`, `Handlers/InteractionPort.cs`), the nine `ViewModifiers` keys, the modifiers, `ReactorRoot.RebindGeneration`; `InteractionTests`, census and inventory |
| `aa337a71` | `DesktopFixtures.cs` (`Interaction_*`), `Inclusion_Readback_Interaction`, the Android pinch driver's steps and cancel, the terminal counter |
| `b57a163e` | Deviation 1: recognizer changes wait for the running gesture dispatch |
| `f9c62e50` | Deviations 2–4: Android's view-space pinch, the window's end of a drag, an enter that renders its target away |
| `92ddb2bf` | Device fixtures: MAUI's own pinch steps as the oracle, MAUI's cancel semantics, recycling by scrolling |
| `3802238c` | Deviation 5: a drop target is leased for its visit (counted leases); `InteractionBench`; the rebind structure test |
| `872cd9eb` | Device fixtures: the iPad's first-fixture retry, XCUITest's pinch tolerance (deviation 9) |
| `2f1b6fd5` | The shipping gate's consumers: a pointer, a pan, a drag source and a drop target (C# app and headless); README and CHANGELOG |
| `588f66ab` | Device fixtures: Android's scroll-view arbitration pinned (a pinch along the scroll axis is the scroll view's) |
| `4cc944ee` | The interaction bench's hand-built MAUI arm (Reactor's share of the rows' cost, §3.8.7) |
| `a68cccb4` | The gesture pass allocates nothing for a view without gestures (the paired bench's UpdateOne regression, §3.8.7) |
| `d1f0d74b` | This section's first version; spec 902 |
| `83a126a6` | Per-row state without closures: static callbacks reading MAUI's sender, closure-free adds outside a dispatch, the tap and swipe state only where used, the tap count written only on a change; the allocation test |
| `c67fa9a4`, `8a22acf7`, `063a7607`, `d868340b`, `37291614` | Device fixture oracles: the Apple pan against MAUI's own steps, the mid-tween tween slowed, the iPad's late first tap drained |
| `04ab71a9` | The interaction bench gated against the hand-built MAUI arm on both registries; element records measured apart |
| `51ca81c1` | §3.8.7's attribution and the reruns |
| `4798844a` | The nine interaction fields in one nested internal record (552 bytes a `ViewModifiers` copy); the size and equality test |
| this commit | §3.8.7's verdict, the nested record's numbers |

#### 3.8.2 The API as built

As §3.2. `OnPan(Action<PanUpdatedEventArgs>)` carries `[OverloadResolutionPriority(1)]`; WinUI's shape ships under its
own name (`.OnPan`), the fallback name wasn't needed. `DragData` holds eager values only (WinUI's sync and async
providers, URIs, HTML, RTF, files and bitmaps have no MAUI counterpart) and has no `OriginProcessId` or `reactor/proc-id`
format; `DragTargetArgs` has a public `(DragData, Point, DragOperations)` constructor. `.OnDragStart` replaces the drag
source, so a `.DraggableWhen` before it is dropped, as on WinUI. `ModifierCensusTests`: 57 keys (48 before, nine added),
each of the nine an event claim; the inventory lists them under "an event".

#### 3.8.3 First implementation steps (§3.6)

1. **The `OnPan` corpus** (`TheOnPanCorpus_BindsEveryCallThatCompiledBefore_ToMauisShape_AndPanGestureCalls_ToWinUIs`,
   compiled against the package with its shipped global usings): all fourteen cases and `null` bind as the probe did.
   Without the attribute they bind the same (mutant R1a survives, as the probe predicted); with the priorities swapped
   `_ => {}` and the other shape-neutral calls bind to WinUI's (R1b killed); with no attribute and WinUI's parameters
   required the corpus doesn't compile (R1c). No fallback name.
2. **Android's pan and pointer pairing** (`Interaction_Pan_Values`, Android, both registries, per suite run): every pan
   update was completed by the pointer event of the same touch except one per drag at most, the update whose pointer
   event came after the drag's last step (flushed at the dispatch's end with the last native position); `PN3` holds.
3. **Drag termination** (`Interaction_DragDrop_*`, iPhone, iPad, Android): a committed drop, a rejected drop, a cancel
   (a drop outside every target), the source unmounted, its ancestor removed, the `.OnDragStart` cleared and a drop that
   unmounts its source each raised `DropCompleted` once on all three. **A source whose page was replaced or popped**:
   iOS raised it (the lease keeps the source's interaction alive); **Android didn't** (MAUI hears Android's end only in
   views still attached), which deviation 3 answers. A drop on another app and the app backgrounded mid-drag weren't
   measured (no driver).
4. **Matrix baselines in plain MAUI** weren't run as separate fixtures: §3.3.7's oracles are native outcomes (input
   reaching or not, the platform's enabled flags, recognizer lists), stated without reference to MAUI's own, and they
   hold as built.

#### 3.8.4 Deviations

1. **Recognizer changes wait for the running gesture dispatch** (found on Android). MAUI raises drag, pan, pointer and
   tap events from inside enumerations of the view's `GestureRecognizers` (Android's `DragAndDropGestureHandler.
   HandleDragOver`, `PointerGestureHandler.OnTouch`, `TapAndPanGestureDetector`), as DD6 found for `DropCompleted`. A
   render a callback runs synchronously that adds or removes a recognizer (a drop target's `OnDragEnter` that renders
   the target's drop target away) threw `InvalidOperationException` and killed the app. Every Reactor gesture and drag
   callback (tap and swipe included) now marks its dispatch, and a recognizer change during one is posted to the root
   (`Interaction.Dispatch`, `Interaction.Mutate`). A state update (the usual pattern) renders after the dispatch anyway.
2. **Android's pinch is measured in the view's coordinates** (PI2 amended). `ScaleGestureDetector` sees view-local
   events, so a `Scale` the app writes mid-pinch scales the fingers' spans: an app that scaled the view by the pinch saw
   the square root of its factor (1.359 for ×1.765). The ratio of the view's scales at the two events (MAUI's `Scale`
   times `√(ScaleX·ScaleY)`) puts the fingers' own ratio back; `k` is still MAUI's, captured at `Started`. Apple's
   value is UIKit's touch-space scale and needs nothing.
3. **Android's own end of a drag** (DD6 amended). MAUI reports Android's `ACTION_DRAG_ENDED` only through views still
   attached; a source whose page went never ended its session (the lease held forever, the next sessions waited). The
   Android port now gives the window root a drag listener for each session, interested from `ACTION_DRAG_STARTED`
   (so the platform tells it the end) and refusing everything else (a drop outside every target is refused as it was);
   its `ACTION_DRAG_ENDED` latches the session like `DropCompleted`. It is a confirmed termination, not a timeout; the
   inactivity diagnostic still never releases. iOS needs none: the leased source's interaction outlives its page.
4. **An enter that renders its target away rejects** (DD3). MAUI's one `DragOver` carries WinUI's `DragEnter` and
   `DragOver`; Reactor now re-reads the target's owner and drop target after the enter callback, and an enter that
   removed either stops there with `None` instead of running the stale `OnDragOver`.
5. **A drop target is leased for its visit** (found on iOS; DD5 extended). UIKit told a drop target's delegate the
   session exited after the target's handler had been disconnected (the target unmounted mid-visit), and MAUI's
   `DragAndDropDelegate.SessionDidExit` dereferenced the null handler: the target-side twin of I4's crash. Leases are
   now counted per view and held by a source for its session and by a target for its visit, released after the dispatch
   that ends the visit (a leave, a drop, the session's terminal, or the drop target cleared). **Not mitigated:** a
   container change of a hovered target (a background, shadow or clip added or removed mid-visit) disposes MAUI's
   delegate the same way; MAUI's to fix (§6 question 8), documented in the README.
6. **A container change mid-pinch on Android** (PI6). The view gaining a container mid-gesture (a shadow) reparents the
   native, which cancels the touch: MAUI ends the pinch at the change, under the owner it began with (`Completed`, as for
   any cancel, deviation 7), and nothing follows. In one earlier run MAUI's disposed `TapAndPanGestureDetector` received
   the next move instead (`ObjectDisposedException` inside MAUI); `Interaction_Pinch_Dynamic` reports that as
   `MAUI-LIMITATION` and still checks that nothing of Reactor's came after the change. On iOS the case isn't driven
   (XCUITest's pinch is atomic).
7. **MAUI's pinch cancel on Android** is `Completed`: an `ACTION_CANCEL` mid-pinch raises `onEnded`, not `onCancelled`
   (MAUI's semantics, as PT3); the next pinch starts at 1.
8. **UIKit's residue in the census.** Removing MAUI's right-click interaction (PT2) leaves UIKit's own
   `_UIClickPresentationFeedbackGenerator`, an interaction with no recognizer that UIKit leaves after any context-menu
   interaction; the census ignores it.
9. **Device tolerances.** XCUITest's pinch lands within 5.4% of its nominal factor on the iPad, so the Apple pinch
   oracle is 8% (MAUI's own values miss by 24%, I3); the diagonal pan's lower bound allows UIKit's hysteresis along the
   diagonal (X 108.5 for a 144-point leg). Android keeps 2% against its driver's measured spans, now based on MAUI's
   own `Started` and last `Running` steps (the detector starts after its slop and ends a pinch whose view-local span
   drops below its minimum).
10. **WinUI's `DragOver` default.** With no `OnDragOver` callback, a visit's acceptance is the negotiated default on every
    over, as WinUI's reconciler does; an `OnDragEnter` that sets `None` without an `OnDragOver` doesn't reject.

#### 3.8.5 Tests

**Headless** (`tests/Reactor.Maui.Tests`): 2,147 at `cb43959d` → **2,205** (58 new: `InteractionTests` 57, including
the corpus and the dispatch, lease and observer cases of the deviations, and `InteractionGhostTests` 1), all passing;
the census floor 57. Failing-first: each test was written against the rule and every mutant below was run against the
committed suite (`~/.cache/devruns/4d2-mutate.py`, a separate worktree, the edit, the build, the named tests, the file
restored): **63 mutants, 62 killed** (R1c by the corpus failing to compile), **R1a survives as predicted** (without the
attribute the corpus binds the same: the attribute is the stated preference, not load-bearing on this compiler). Rerun
in full at `83a126a6` (PT-b, FO-a and DS-a re-anchored to the closure-free code, DS-a covering the new add and remove
paths; AL-a–c added) with the same verdicts; NM-a and NM-b (the nested record) run at `4798844a`, killed; the
whole set rerun after the review of #25 (§3.8.9, RV-* and FO-a re-anchored) at `34630caa`, and the eight mutants
touching `590d6781`'s change (RV-H4 re-anchored) rerun there, all killed.

| Mutant | What | Verdict | Red tests |
|---|---|---|---|
| R1a | OnPan: remove [OverloadResolutionPriority] (probe: binds the same; expected to survive) | survives (expected) | the probe bound the same without the attribute |
| R1b | OnPan: swap priorities (attribute on WinUI's overload) | killed | `TheOnPanCorpus…` |
| R1c | OnPan: no attribute and WinUI's parameters required | killed (the corpus doesn't compile) | `TheOnPanCorpus…` (CS1661) |
| PT-a | pointer: add a recognizer per render | killed | `PointerModifiers…` |
| PT-b | pointer: keep the first callback | killed | `PointerModifiers…` |
| PT-c | pointer: leave the Mac interaction | killed | `PointerModifiers…` |
| PI-a | pinch: MAUI's value as the ratio | killed | `AndroidPinch…` |
| PI-b | pinch: re-read Scale mid-pinch | killed | `AndroidPinch…` |
| PI-c | pinch: multiply MAUI's iOS values (ignore UIKit's cumulative scale) | killed | `ApplePinch…` |
| PI-d | pinch: onBegan on Started | killed | `AndroidPinch…` |
| PI-e | pinch: carry the cumulative scale over a Started | killed | `APinchThatNeverRan…` |
| PI-f | pinch: no retirement on an owner change | killed | `APinch…`, `SequencesOpenAcrossARebind…` |
| PN-a | pan: update the last translation after gating | killed | `APan…` |
| PN-b | pan: gate on the unrestricted length | killed | `AnAxisRestriction…` |
| PN-c | pan: Position = StartPosition + Translation | killed | `AndroidPan…`, `ApplePan…` |
| PN-d | pan: deliver before the paired pointer event (Android) | killed | `AndroidPan…` |
| PN-e | pan: MAUI's zeros at the end | killed | `APanEnd…`, `ApplePan…` |
| PN-f | pan: an end without onBegan | killed | `APanEnd…` |
| DD2-a | drag: read the source's live GetData per DragOver | killed | `ADrag…` |
| DD3-a | negotiation: default set after the callback | killed | `Negotiation…` |
| DD3-b | negotiation: succeed on a proposal | killed | `Negotiation…` |
| DD4-a | visits: kept after a rejected drop's terminal | killed | `ADropTarget…`, `TwoRejectedVisits…` |
| DD4-b | visits: enter on every over | killed | `TwoRejectedVisits…` |
| DD5-a | lease: none (disconnect at unmount) | killed | `ARelease…`, `AnExitingViews…` |
| DD5-b | lease: only the topmost removed native (an ancestor's release reaches the source) | killed | `ARelease…` |
| DD5-c | lease: remove the recognizer when .OnDragStart clears | killed | `ClearingOnDragStartMidSession…` |
| DD6-a | terminal: run twice (no latch, no once) | killed | `ClearingOnDragStartMidSession…`, `OnEnd…` |
| DD6-b | terminal: release on inactivity | killed | `Inactivity…` |
| DD6-c | terminal: onEnd for an unmounted source | killed | `OnEnd…` |
| DD6-d | terminal: onEnd before the cleanup | killed | `OnEnd…` |
| DD6-e | latch and defer: synchronous terminal in DropCompleted | killed | `ClearingOnDragStartMidSession…` |
| OW-a | owners: no rebind epoch | killed | `ADropTargetReboundMidVisit…`, `SequencesOpenAcrossARebind…`, `TheOwner…` |
| OW-b | owners: skip the callback but keep the native acceptance | killed | `ADropTargetReboundMidVisit…`, `ADropTarget…` |
| GH-a | ghosts: no exit gate | killed | `AnExitingViews…` |
| GH-b | ghosts: disconnect at the first claim (ledger release ends the lease) | killed | `AnExitingViews…` |
| FO-a | focusability: leave MAUI's value | killed | `TheNativesFocusability…` |
| CE-a | census: drop a claim | killed | `EveryModifier…` |
| DS-a | dispatch: change recognizers inside MAUI's enumeration (no deferral) | killed | `ARenderInsideADragOrPanCallback…` |
| DD5-t | lease: no target lease for a visit | killed | `ADropTargetRemovedMidVisit…` |
| PI-g | pinch: no view-space compensation on Android | killed | `AndroidPinch…` |
| DD6-f | terminal: no platform end-of-drag observer | killed | `APlatformsOwnEndOfDrag…` |
| DD3-c | negotiation: the over runs after an enter rendered the drop target away | killed | `AnEnterThatRendersTheDropTargetAway…` |
| AL-a | per-row state: a pointer callback that captures its view (a closure per apply) | killed | `AnUpdateOfViewsWithRecognizers…` |
| AL-b | per-row state: the tap built inline, capturing the handler context | killed | `AnUpdateOfViewsWithRecognizers…` |
| AL-c | per-row state: the tap count written on every update (boxed) | killed | `AnUpdateOfViewsWithRecognizers…` |
| NM-a | nested record: an all-unset assignment keeps an empty nested record (equality differs) | killed | `AModifierRecordCopy…` |
| NM-b | nested record: the inline layout's eight extra references per copy | killed | `AModifierRecordCopy…` |
| RV-H1a | target: dereference MAUI's missing package | killed | `ADragMauiHasNoPackageFor…` |
| RV-H1b | target: call back for a foreign drag | killed | `ADragMauiHasNoPackageFor…`, `AnotherAppsDrag…` |
| RV-H2a | start: no revalidation after `CanDrag` | killed | `ASourceItsOwnCallbackRendersAway…` |
| RV-H2b | start: no revalidation after `GetData` | killed | `ASourceItsOwnCallbackRendersAway…` |
| RV-H3a | visits: no platform end for a visit no session ends | killed | `ARejectedVisitByAPlainMauiDrag…` |
| RV-H3b | visits: no lease without a Reactor session | killed | `ARejectedVisitByAPlainMauiDrag…`, `ADragMauiHasNoPackageFor…` |
| RV-H3c | visits: the platform's end released inside its dispatch | killed | `ARejectedVisitByAPlainMauiDrag…` |
| RV-H4 | MAUI's pan shape: no owner guard | killed | `MauisPanShape_IsOwnedLikeWinUIs…` |
| RV-PT5 | hover: the sequence's owner not captured | killed | `AHoverAcrossARebind…` |
| RV-SO | session owner: `onEnd` also requires the start's handler | killed | `ASourcesHandlerOrContainerChangingMidSession…` |
| ~~RV-LIFT~~ | removed with its rule (§3.8.10, V3) | — | — |
| RV-DL | lease: only Reactor's walk marks a release | killed | `ASourceInADirectLayoutRemovedMidSession…` |
| RV-SEC | source: no in-process restriction | killed | `AnotherAppsDrag…` |
| RV-TAP | tap: added before the native's birth | killed | `ATapOnAViewWithNoNative…` |
| RV-DD | `DragData`: a provider returned instead of its value | killed | `DragData_ResolvesProviders…` |
| RV-MT | per-row state at mount: a closure per pointer callback | killed | `MountingRowsWithAPointerAndADragSource…` |
| V1 | start: the owner only checked to exist, not compared with the captured one | killed | `ACellReboundByItsOwnDragCallback…` ×2 |
| V2a | start: the text read after the guarded preparation | survived (equivalent: `Resolved()` already ran the provider inside the guard) | — |
| V2b | start: providers not resolved before publishing | killed | `AThrowingTextProvider…` custom format |
| V3 | completion: latches the oldest open session whatever its native identity | killed | `TwoOverlappingDragsOfOneSource…` |
| V7 | tap removal: restores without checking the record is this tap's | killed | `ATapReplacedInOneCallback…` |
| V4-b | window end: every waiting registration ends, whatever its native identity | killed | `ApplesWindowEnd_…` ×2 |
| V4-c | window end: a visit released inside UIKit's dispatch (not deferred) | killed | `ApplesWindowEnd_ReleasesOnly…`, `ARejectedVisitByAPlainMauiDrag…` |
| ~~V4-d~~ | removed with the source registration (a window end no longer reaches a session) | — | — |
| V4-dev-a | device: the window observer never installed | killed | `Interaction_DragDrop_WindowObserver` (iPhone) |
| V4-dev-b | device: the observer accepts every ask | killed | `Interaction_DragDrop_WindowObserver`, the default-height Entry (iPhone) |
| V4-dev-c | device: a source's session also latched at the window's end (`de128172`, the first build) | killed: the app crashed | `Interaction_DragDrop_Lease` (iPhone full suite): `NullReferenceException` in MAUI's `SessionWillEnd` |
| V5-dev | device: the attach hook a no-op | killed | `Interaction_DropTarget_Roots` (Android) |
| S1-a | source: a second lift while the first is live isn't refused | killed | `ASecondLiftWhileTheFirstDragIsLive…` |
| S1-b | source: the second lift cancelled (MAUI then loses the first drag's completion) | killed | `ASecondLiftWhileTheFirstDragIsLive…` |
| S1-c | target: another drag over a busy target uses the live visit | killed | `ATargetWithALiveVisit…` |
| S1-d | drop: not validated against the visit's own drag | killed | `ATargetWithALiveVisit…` |
| S2-a | identity: compared by handle | killed | `ANativeIdentity_MatchesOnlyItsOwnObject…` |
| S2-b | identity: a session's kept after its terminal | killed | `ANativeIdentity_MatchesOnlyItsOwnObject…` |
| S3 | start: the handler and native not part of the preparation's owner | killed | `AHandlerReplacedByTheSourcesOwnGetData…` |
| S5-a | visits: a Reactor session's not registered for the platform's end | killed | `AReactorSessionsVisit…` |
| S5-b | visits: an ended visit stays in its session's list | killed | `AReactorSessionsVisit…` |
| S6-a, S6-b, S6-c | ensure on use: not at a visit, at a start, at every apply | killed | `TheEndOfDragObserver_IsEnsured…` |
| S7-a | tap: the record not the tap's before its watcher is installed | killed | `ATapRemovedBeforeItsNativesBirth…` |
| S7-b | tap: a birth records for a tap that no longer holds the record | killed | `ATapRemovedBeforeItsNativesBirth…` |
| V1 (round 2) | the session owner's comparison removed | survives: equivalent since S3 (the full owner the start compares holds the node and its rebinds) | — |
| V3 (round 2) | completion: latches whatever its native identity | killed | `ASecondLiftWhileTheFirstDragIsLive…` (a completion naming another drag latches nothing; its old test went with V3's rule) |
| R1-a | busy target: no native hold for a refused drag | killed | `ABusyTargetHoldsItsNative…` ×3 |
| R1-b | hold: released inside the platform's dispatch | killed | `ABusyTargetHoldsItsNative…` (exit, window end; the terminal is posted anyway) |
| R1-c | hold: kept after its release (not idempotent) | killed | `ABusyTargetHoldsItsNative…` ×3 |
| R1-d | hold: a refused Reactor drag's terminal doesn't release it | killed | `ABusyTargetHoldsItsNative…` (terminal) |

**Compatibility.** The API index regenerated by SignaturesGen on this Mac before (`cb43959d`) and after the move is
**byte-identical** (the moved types are in it; the committed files are untouched; the Mac's output lacks only the XAML
compiler's members, before and after alike). A consumer compiled against the pre-move `Reactor.dll` (phases, axes,
operations, negotiation, end contexts, WinUI's configs and modifiers) runs unchanged against the post-move pair with
identical output (19 lines), and fails with `TypeLoadException: DragEndContext` without the forwards (the positive
control). The **linked-source consumer** (one `Shared.cs` and `Program.cs`; only the factories' import, `Point` and the
text element's alias under `#if`) compiles against WinUI's post-move `Reactor.dll` and against `Reactor.Maui`, and runs
on MAUI; running the WinUI build needs Windows (WinRT activation). WinUI's typecheck (`winui-typecheck.sh`) of the
post-move `Reactor.csproj`: 0 diagnostics.

#### 3.8.6 Device results

Full suites (`tests/Reactor.Maui.DeviceTests`, 361 fixtures on every platform, 312/311/316/320 at `cb43959d` on the
Mac, the iPhone, the iPad and Android):

| Platform | Commit | Passed | Skipped | Failed | The 4e-1 fixtures |
|---|---|---|---|---|---|
| Mac Catalyst (arm64) | `2f1b6fd5` | 319 | 42 | 0 | `Pointer_Events`, `Gestures_Census` (both registries), `Matrix`, `Inclusion_Readback_Interaction` pass; pinch, pan, drag and drop, `Recycle` skip (no driver: injected input reaches no recognizer, I4b, I10) and print `PENDING-MANUAL` (11 lines) |
| iPhone 18 Pro sim (`FBB64EA5…`, iOS 27.0) | `588f66ab` (two runs: run.sh's time limit stopped the first after 334 fixtures; the last 27 filtered) | 330 | 31 | 0 | all 17 pass (XCUITest pinch, pan and drags through `host-gestures.py`) |
| iPad sim "Reactor iPad" (`222A93E8…`, iPadOS 27.2) | `588f66ab` | 340 | 21 | 0 | all 17 pass; `Pointer_Events` prints `PENDING-MANUAL` for the iPad's hover |
| Android emulator-5560 (API 37) | `2f1b6fd5` | 334 | 26 | 1 | `Pinch_Dynamic` failed: a vertical pinch in a vertical `ScrollView` is the scroll view's (it intercepts the moves); the fixture now pins that and drives the pinch across the axis (`588f66ab`), rerun alone: pass. All other 16 pass. `Pinch_Dynamic` prints `MAUI-LIMITATION` for deviation 6 |

The iPad's first run of the 15 `Interaction_` fixtures (at `3802238c`) passed 11: the first fixture's tap reached the
app before the window had settled (a retry now), XCUITest's pinch landed 5.4% off its nominal factor (deviation 9), and
the diagonal's lower bound didn't allow UIKit's hysteresis; all three were fixtures' oracles (`872cd9eb`), not the
renderer, and the full run above passed them. Every Android failure found before the full suites was the renderer's
and is a deviation (1–4, 6); every iOS one likewise (5).

**After the per-row savings** (`83a126a6`, §3.8.7): `Interaction_`, `Gestures_Real` and `Inclusion_Readback_Interaction`
pass on the Mac (11, 10 skipped), Android (21/21) and the iPad (21/21); on the iPhone 18/19, `Interaction_Pan_Values
[direct]` failing its oracle, not the renderer: UIKit delivered its first step past its own hysteresis at 40.3 with steps
of 21, and the oracle's fixed margin (`delta < translation − 20`) assumed more. The Apple pan oracles now read MAUI's
own steps on the same recognizer (MAUI's shape beside WinUI's, `8a22acf7`, `37291614`): onBegan's delta is the latest
platform step and the restricted diagonal's X is the platform's X, whatever the driver's timing. Two more fixture
oracles were timing-bound and were fixed: the mid-tween tap (a 2.5 s tween moved the view by more than the tolerance
in the driver's latency; now 7.5 s, `063a7607`) and the iPad's first-tap retry (a late first tap landed in the next
case; now drained, `d868340b`). At `37291614`: `Interaction_` 15/15 twice on the iPhone and twice on the iPad; at
`063a7607` 15/15 on Android and 5 passed, 10 skipped on the Mac. (One iPhone run was invalid, not failed: WebDriverAgent
didn't start because the driver was asked for iOS 27.2 on the 27.0 simulator.)

#### 3.8.7 Performance, compatibility and the shipping gate

**The unanimated tree** (premise 8, spec 905 §2.14 premise 6; `paired.py` against `~/.cache/wt-4d3` at `cb43959d`, rule 1,
two runs combined): **passes** on both platforms, at `a68cccb4`. Mac Catalyst: both runs pass every one of the 24 metrics (candidate,
baseline against baseline, and the injected positive control failing adequately on every reachable metric); the
closest is Reverse/controls/layout +2.2% (T 4.8%). Android emulator-5560: run 1 passes all 24; run 2's candidate passes
all 24 and its baseline-against-baseline misses UpdateAll/direct/layout (noise 23.6%), which run 1 passes: rule 1's
verdict is pass. UpdateOne/controls/alloc is **−3.6%** (Mac) and **−7.6%** (Android) against 4d-3, the fix below. The
metrics the injection can't reach (layout everywhere, UpdateOne's) are unproven power, as at 4d-3.

**Rerun after the per-row savings** (`04ab71a9`, which includes `83a126a6`; two runs per platform). The candidate passes
all 24 metrics in all four runs: UpdateOne/controls/alloc −3.6% (Mac) and −7.6% (Android) again, UpdateAll/controls/alloc
−0.5% and −4.0%, UpdateOne and UpdateAll render within T everywhere. **Android: rule 1 passes** (the baseline-against-
baseline control missed once each on Reverse/controls/layout, UpdateOne/controls/render and UpdateAll/direct/render,
never twice). **Mac: passes, instrument-limited on one metric** (gate review's verdict, the class of 4d-1's caveat):
the candidate passes every metric in both runs; only the baseline-against-baseline control missed UpdateOne/direct/layout
twice (the candidate +3.1% and +3.9% against T 26% and 21%; a metric the injection can't reach), so the instrument, not
the candidate, is what can't be judged there. No third run. The tree has no recognizer, and its code path is the one
`a68cccb4`'s two Mac runs passed in full: `83a126a6` changed only what runs past the gesture pass's no-gesture return.

**Android rerun after the nested record** (`4798844a`, two runs; the Mac's paired legs weren't rerun, gate review). The
candidate passes all 24 metrics in both runs; the UpdateOne and UpdateAll legs: UpdateOne/controls/alloc −7.6% and
UpdateAll/controls/alloc −4.0% (both runs; the rows are built outside the timed window, so the nested record's saving
doesn't show here), render −3.0%/−0.1% (UpdateOne/controls), +2.7%/+2.2% (UpdateAll/controls), +3.1%/−3.1%
(UpdateOne/direct), +2.9%/−6.2% (UpdateAll/direct), all within T, and those legs pass rule 1 (the control missed
UpdateAll/controls layout and render once each). Over all 24, rule 1 is instrument-limited the same way as the Mac's:
the control missed Mount/direct/layout in both runs (the candidate +1.6% and +0.4% against T 8.3% and 4.7%; a metric
the injection can't reach; the machine's load average was about 11 during the runs).

The first paired runs (at `4cc944ee`) found a deterministic allocation regression: **UpdateOne/controls/alloc +3.8%** on
Android (+1.8% on the Mac), 618.3 → 641.7 KB on Android and 1,316.8 → 1,340.2 KB on the Mac in every quadruplet (noise
0). Reproduced headless (1,000 rows, the bench's tree: 583,080 bytes at `cb43959d`, 607,080 at `4cc944ee`): the
recognizers' callbacks in `ViewApplier.ApplyGestures` capture its parameters, and C# allocates a closure over parameters
on entry to the method, before its no-gesture return. Every view whose modifiers changed paid it: 48 bytes at 4d-3, 72
with 4e-1's captures. **Fixed** (`a68cccb4`): the work after the return is its own method, and a view without gestures
allocates nothing there (535,080 bytes, 8% under 4d-3 on that tree). The runs were stopped and redone on the fixed head.

**The interaction rows** (premise 8: 200 rows each with a pointer and a drag source; `InteractionBench`, median of 9
rotated iterations, T = max(3%, 2s) with s the noise of two identical tap arms). The first measurement (`a68cccb4`)
gated against the same rows with `.OnTap` and missed by 21–35%, mostly MAUI's own cost: two recognizers against one.
**Decided (gate review):** the gate compares against the like-for-like arm, `maui`, the same two MAUI recognizers
added by hand through `.Set` (a Controls view on both registries); MAUI's second recognizer is not Reactor's overhead.
Reactor's own per-row state was then cut (`83a126a6`, below). At `04ab71a9`, two runs, rule 1:

| Platform, registry | render ix vs maui (T) | layout ix vs maui (T) | **bytes ix vs maui** (T) |
|---|---|---|---|
| Mac, Controls | −0.6%, −0.0% (11.6%, 9.4%) ✅ | −0.6%, +2.3% ✅ | **+10.4%, +10.4% (3.0%) ❌** |
| Mac, direct | −1.2%, −0.4% (4.0%, 29.8%) ✅ | −0.5%, −0.3% ✅ | **+10.4%, +10.4% (3.0%) ❌** |
| Android, Controls | −2.5%, +8.2% (15.0%, 40.8%) ✅ | −6.1%, −0.8% ✅ | **+13.6%, +13.6% (3.0%) ❌** |
| Android, direct | −2.7%, −1.2% (24.4%, 27.1%) ✅ | −10.7%, −2.9% ✅ | **+13.7%, +13.7% (3.0%) ❌** |

**Verdict (gate review): passes.** Reactor's per-row state and its time are within T against the hand-built arm on both
platforms; the bytes that remain are the element records of the existing modifier design, where each chained modifier
copies the record: an attribution and a phase-9 follow-up ("modifier record copy cost"), not a 4e-1 regression.

**The nested interaction record** (`4798844a`, gate review): 4e-1's nine `ViewModifiers` fields live in one internal
`InteractionModifiers` record behind the same public properties, so every copy of the record, on every element with a
modifier, carries one reference for them instead of nine: **552 bytes a copy** (616 with the fields inline; 544 at
4d-3). An assignment that leaves the nine unset stores no nested record, so equality, hashing and the reconciler's skip
are the nine values', as before. `AModifierRecordCopy_CarriesTheNineInteractionFieldsAsOneReference_AndEqualityIsUnchanged`
pins the size and the equality; mutants NM-a (an all-unset assignment keeps an empty nested record) and NM-b (the inline
layout's eight extra references) fail it. For a row of interaction modifiers it is neutral (each such modifier now
allocates the nested record its copy no longer carries); every other element's copies are 64 bytes cheaper, as the
`maui` arm shows (128 bytes a row less: two copies).

The attribution at `4798844a` (bytes per row, Controls registry, two runs each, identical; "records" measured in the
bench outside its timed window, "state" the remainder, the headless probe agreeing):

| Per row | Mac Catalyst | Android | What it is |
|---|---|---|---|
| The `maui` arm (MAUI's two recognizers, by hand) | 21,615 | 15,130 | the baseline (128 less than at `04ab71a9`: the nested record) |
| MAUI's second recognizer (`maui` − `tap`, at `04ab71a9`) | ≈3,695 | ≈1,015 | MAUI's cost, not Reactor's: why the tap gate missed |
| **Reactor's element records** (ix − maui, built) | **2,096** | **1,928** | three modifier calls, each a `ViewModifiers` copy (~550 bytes) plus its config or nested record and closures, against `.Set`'s one copy: the modifier design's copy cost (phase 9) |
| **Reactor's per-row state** | **≈308 (1.4%)** ✅ | **≈308 (2.0%)** ✅ | `Interaction.State` and its `ConditionalWeakTable` entry; 1,072 headless before `83a126a6` |
| Total over `maui` | 2,404 (+11.1%) | 2,236 (+14.6%) | |

| `InteractionBench` at `4798844a`, ix vs maui | render (two runs) | bytes (two runs) |
|---|---|---|
| Mac, Controls | −1.1%, −1.9% (T 14.2%, 8.6%) ✅ | +11.1%, +11.1%: records + state (above) |
| Mac, direct | −4.9%, −0.9% ✅ | +11.1%, +11.1% |
| Android, Controls | +15.3%, +3.6% (T 47.6%, 50.4%) ✅ | +14.6%, +14.6% |
| Android, direct | +11.6%, −10.4% ✅ | +14.8%, +14.8% |

**The per-row savings** (`83a126a6`, no behaviour change): the recognizers' callbacks are static and read their view
from MAUI's sender (the view for pointer, pan, pinch and a drag's start; the recognizer's parent for a drag's end and
the drop events, which MAUI raises only for recognizers the view holds), so a view's seven callbacks allocate nothing;
a recognizer add or removal allocates a closure only when it waits for a running dispatch; the tap and swipe state
exists only for views with a tap or a swipe; the tap count is written only when it changes (the bindable write boxed
the int on every update). Headless per row: 1,072 → 308 bytes of state over `maui`; the tap rows 7,996 → 7,668.
`AnUpdateOfViewsWithRecognizers_AllocatesNothingMoreThanTheSameUpdateWithout` pins it (an update of 50 views with a
pointer, a pan, a drag source, a drop target and a tap allocates exactly what the same update without them does);
mutants AL-a (a capturing pointer callback), AL-b (the tap built inline) and AL-c (the tap count written every update)
fail it. Device: `Interaction_` on all four platforms, `Gestures_Real` and `Inclusion_Readback_Interaction` on
three, green after the change (§3.8.6).

**Recycling** (premise 8's third clause): `ARecycledCell_RebindsWithoutNewSessionStateOrRecognizers` (headless, 50
rebinds) pins that a rebind keeps the same `Interaction.State` and recognizers and opens no session, visit or pending
pan, the root's `RebindGeneration` being a counter; `SequencesOpenAcrossARebind…` that a sequence open across one is
retired, not carried. A time-and-bytes measurement of a recycled list under a pan has no driver in the bench (the
device fixture `Interaction_Recycle` drives it for behaviour only).

**Release build** of `Reactor.Maui.slnx` (`dotnet restore -p:Configuration=Release`, then `dotnet build --no-restore -c
Release`), at `a68cccb4` and again at `04ab71a9`: 0 warnings, 0 errors. `Reactor.slnx` is Windows CI's (§3.8.8).

**Shipping gate** (`tests/Reactor.Maui.ShippingGate/run.sh`, the packed packages in fresh consumers outside the
repository, at `588f66ab` and again at `04ab71a9` with the same results; the consumers now render a pointer, a pan, a drag source and a drop target and check MAUI's
recognizers and the platform's): pack ✅; headless 7/7 ✅; C# Mac Catalyst 18/18 ✅; XAML Mac Catalyst 12/12 ✅; C# iPhone
18/18 ✅; C# Android 18/18 ✅; with `REACTOR_SHIP_PUBLISH=1`: C# Mac Catalyst NativeAOT 16/16 ✅, C# iPhone NativeAOT 16/16 ✅,
C# Android trimmed (`TrimMode=full`) 16/16 ✅ (the published apps skip Hot Reload's two checks); **0 IL warnings** naming
a Reactor assembly in all seven builds.

#### 3.8.8 Pending

- **PENDING-MANUAL (premise 9), not a pass:** on the Mac, a real pointer's hover (`Entered`, `Moved`, `Exited`), a
  primary click on a recognizer, a pan with the pointer, a trackpad pinch and a drag and drop (`Interaction_Pointer_Events`,
  `_Pan_Values`, `_Pinch_Values`, `_DragDrop_*`, `_Matrix` print `PENDING-MANUAL`); the iPad's pointer hover. The spec
  068 rows say so; a person records them with the gate report.
- **Windows CI** (no Windows host here): `tests/Reactor.Tests` (the WinUI unit suite: its typecheck against the post-move
  `Reactor.dll` reports 0 diagnostics on the Mac, but it doesn't run), WinUI selftests, `Reactor.slnx` Release, and
  the linked-source consumer's WinUI run.
- **Phase 9 follow-up: "modifier record copy cost"** (§3.8.7). Each chained modifier copies `ViewModifiers` (552 bytes);
  a row with three interaction modifiers pays three copies against a hand-built row's one, about 2 KB a row. An
  attribution, not a 4e-1 regression (gate review): Reactor's per-row state (1.4%, 2.0%) and time pass.
- **The docs recompile** (`tools/Reactor.DocPipeline` targets Windows): the `gesture-phases` snippet's text is identical
  before and after the move (13 lines), so the compiled guide is unchanged; the pipeline's own check runs in CI.
- **Unmeasured** (no driver): a drop on another app, the app backgrounded mid-drag, a drag that leaves the window on
  the Mac.
- **Not mitigated** (MAUI's, §6 question 8): a container change of a hovered drop target on iOS (deviation 5), a
  container added mid-pinch on Android (deviation 6).
- **4e-2** (§4, §7): context menus, MenuBar, tooltips, accelerators and keyboard navigation, designed and reviewed
  before any code; the PT2-with-a-context-flyout combination and the drag-versus-context-menu arbitration test moved
  there.
- **The device suite's time on CI** (phase 9): PR #25's "Device tests (ios)" hit `REACTOR_DEVICE_TEST_TIMEOUT` (1800 s)
  with 338 of 361 fixtures done, all ok; the slowest on the hosted simulator were the four `Inclusion_Readback` and
  `Inclusion_Readback_Interaction` variants (about 100 s each) and `Layouts_StyleMatrix` ×2 (about 80 s). The timeout is
  now 2700 s and the device job's limit 75 minutes; `Inclusion_Readback_Interaction` no longer repeats the base
  variant's plain-label sections (they never mount the subject carrying the recognizers), keeping every subject
  transition it checks. The suite is approaching the limit: sharding it is a phase-9 item (§3.8 of this spec, renumbered
  906 on the fork).


#### 3.8.9 The review of PR #25

Seven Claude dimensions and gpt-6.1-sol reviewed `ef344037`; the five highs were confirmed by both families. Fixed in
`57322885` and `590d6781` (product), `8d61466f`, `34630caa` and `440900e3` (tests, docs, the shipping gate) and the
device fixtures' corrections listed below, each with a headless test and a mutant (§3.8.5's table, RV-*):

| Finding | Fix | Test (mutant) |
|---|---|---|
| **H1** MAUI passes no package (Apple) for a drag it didn't start; `SessionOf(e.Data.Properties)` threw inside UIKit's delegate | The three target handlers guard it; such a drag is foreign: refused natively, no callback; the visit is keyed by the platform's drop session and still leases the target (MAUI's delegate reads the handler on any session's exit) | `ADragMauiHasNoPackageFor…` (RV-H1a, RV-H1b) |
| **H2** `CanDrag` and `GetData` ran before the session; a render inside them could clear or unmount the source | After each callback the owner, the live drag source and the starting recognizer are revalidated; any change cancels the start, and `GetData` doesn't run after a `CanDrag` that rendered the source away | `ASourceItsOwnCallbackRendersAway…` ×3 (RV-H2a, RV-H2b) |
| **H3** a visit no Reactor session ends (a plain-MAUI source) kept its target lease forever | Released only at the platform's confirmed end, deferred past its dispatch: Apple, MAUI's leave or drop (UIKit tells the drop interaction the session exited even after its view's removal, deviation 5); Android, the window's `ACTION_DRAG_ENDED` through one shared root tracker installed when a drop target is set up (sources' sessions use it too), or the target's detachment, after which Android dispatches nothing to it. Never on unmount, and never skipped for a missing key | `ARejectedVisitByAPlainMauiDrag…` leave and platform end (RV-H3a, RV-H3b, RV-H3c) |
| **H4** MAUI's `OnPan` shape was invoked before the owner check | Its sequence's owner is captured at `Started`; delivery within it only, MAUI's phases kept | `MauisPanShape_IsOwnedLikeWinUIs…` (RV-H4) |
| **H5** the lease fixture's "the drop unmounts the source" could pass without a drop | Requires the drop, the render and the removal, then the released path's checks | device `Interaction_DragDrop_Lease` |
| Cross-app data | In process only: sources carry an empty item provider (Apple) and no global flags (Android); targets refuse drags with no package (Apple) or no local state (Android); a plain-MAUI drag in process still arrives as text. README, `DragData`, `DropTargetConfig`: cross-app drag is a future opt-in | `AnotherAppsDrag…` (RV-SEC, RV-H1b); device `Interaction_DragDrop_Reactor` reads the start's platform arguments (Android flags 0, Apple's provider without types) |
| `onEnd` lost on a container change | Session-level owners (`onEnd`, visits) are the node and its rebinds (`SessionOwner`); pointer, pan and pinch keep the full owner | `ASourcesHandlerOrContainerChangingMidSession…` (RV-SO) |
| An Apple drag MAUI never ends blocked the source | ~~A new lift on the source ends its previous drag~~ — withdrawn in §3.8.10 (V3: UIKit allows simultaneous drags) | ~~RV-LIFT~~ |
| A direct layout's removal never marked the lease released | The last release also releases the view when the lease's node is unmounted | `ASourceInADirectLayoutRemovedMidSession…` (RV-DL) |
| `AfterRemove` ran twice | Gone: focusability is the tap's alone, restored once when the tap goes | `TheNativesFocusability_IsRecordedBeforeTheTap…` (FO-a) |
| Alternatives | One `Interaction.State` per view (the tap and swipes folded in, one table); Android focusability recorded for the tap only: with no native yet, the tap waits for the native's birth (`HandlerChanged`, after MAUI's own gesture manager, which subscribed in the view's constructor and makes a view focusable only for a tap) and is added then; no native rebuilt by reflection | `ATapOnAViewWithNoNative_WaitsForItsBirth…` (RV-TAP) |
| API and docs | README and PT4 `e.GetPosition(sender as View)`; WinUI's pan by `(PanGesture g) =>` or `onChanged:`; `DragData.WithText(Func<string>)`, `WithCustomFormat(string, Func<object>)`, `GetTextAsync`, `GetCustomFormatAsync<T>`; enter only notifies; when `onEnd` isn't called; `DraggableWhen` after `OnDragStart`; renderer-neutral core docs. The headless shipping gate compiles the README's forms | `DragData_ResolvesProviders…` (RV-DD); shipping gate headless |
| Tests | Recycle: a target cell rebound mid-visit, A's callbacks after the rebind checked, an Android pinch across a rebind (Apple's XCUITest pinch is atomic: not driven); Pan_Values: Apple's delta oracle needs two platform steps (slower retries, else `INCONCLUSIVE`), Android's flushed updates at most one a drag; Pinch_Dynamic asserts no stale update up to MAUI's throw; Matrix: re-enabled drag and pan, and the replaced native's recognizer with real input; Census: Android's positive control; hover across a rebind; a mount bound on per-row state; the shipping gate's Android claim narrowed; Inclusion_Readback_Interaction checks the five recognizers | `AHoverAcrossARebind…` (RV-PT5); `MountingRowsWithAPointerAndADragSource…` (RV-MT) |

**Deferred to 4g:** WinUI's `PanGesture` XML doc (velocity in DIP per millisecond, `onBegan`'s delta) needs the
Windows doc pipeline's regeneration; recorded, not changed.

**Verification at the review-fix head** (`590d6781`; the fixtures' corrections after it change no product code):

| Tier | Result |
|---|---|
| Headless | `Reactor.Maui.Tests` 2,205 (2,190 at `ef344037`), `Reactor.Maui.Engine.Tests` 80, all passing |
| Mutants | 63: 61 killed by the tests, R1c by the corpus failing to compile, R1a surviving as predicted |
| Release build | `Reactor.Maui.slnx`, split restore and build: 0 warnings, 0 errors (a first try found two xUnit analyzer errors in a new test, fixed in `440900e3`) |
| Mac Catalyst, full | 361: 319 passed, 42 skipped, 0 failed |
| Android emulator-5560, full | 361: 334 passed, 26 skipped, 1 failed: `Interaction_Pinch_Dynamic`, whose shadow case now really lands mid-pinch (it was added before the pinch, `6463f0ee`) and found that Android ends the pinch at the container change itself: reparenting the native cancels the touch, MAUI reports it as `Completed` (deviation 7) under the owner the pinch began with, and nothing follows. The fixture accepts the end at the change and nothing after (`3f9d60a8`); rerun twice, passed |
| iPhone FBB64EA5 (iOS 27.0), full at `34630caa` | 361: 329 passed, 31 skipped, 1 failed: `Interaction_Recycle`'s new target case, whose scroll moved other cells under the pointer (fresh visits, rightly dropped on); rebuilt in place (`f5d77058`, `059d114f`); `Interaction_` rerun at `590d6781`: 15/15 |
| iPad 222A93E8 (iPadOS 27.2), full at `34630caa` | 361: 338 passed, 21 skipped, 2 failed: the same `Interaction_Recycle` case, and `CollectionView_RefsInItemComponents_FollowTheirCells` (4c-2's, its positive control: no cell recycled in that run); rerun at `590d6781`: the collection fixture passed, `Interaction_` 14/15 with `Interaction_Pointer_Events [controls]`'s first host tap reaching nothing twice (the driver's first-touch latency), which passed 2/2 rerun alone |
| Shipping gate, all 14 legs | pack; headless 8/8 (the README's forms compile); C# and XAML on Mac Catalyst, iPhone and Android; with `REACTOR_SHIP_PUBLISH=1` C# and XAML NativeAOT on Mac Catalyst and iPhone and trimmed on Android: every leg exit 0 and `failures=0`, 0 IL warnings naming a Reactor assembly |
| Interaction bench, Android | ix vs the hand-built arm: render +3.3% (T 92.6%) and +0.2%, layout +2.7% and +16.5% (T 16.9%), passing; bytes +14.8% and +15.0%: 1,928 bytes a row of element records (phase 9) and 340 of state (2.2%, T 3%) |

`Interaction_Recycle`'s target case is `INCONCLUSIVE` on all three drivable devices: replacing the item gave the new
item another cell (MAUI reloads the list), so A's native wasn't rebound under the pointer and the new item's visit was
a fresh one (its drop rightly ran); no driver here rebinds the same native while a drag hovers it, and the headless
`ADropTargetReboundMidVisit…` pins the rule. Android's pinch across a rebind ran: A's pinch ended at the rebind (the
scroll cancels the touch) and nothing reached A or the new item after it. Apple's `Interaction_Pan_Values` needed its
slower retry once (UIKit's first step was already past the minimum), after which the oracle discriminated (five steps).

**Not fixed:** none of the findings. The WinUI `PanGesture` doc (DIP per millisecond, the first delta) waits for 4g's
Windows doc pipeline; the Mac's real pointer and the iPad's hover stay `PENDING-MANUAL`.

#### 3.8.10 Verification round 1 (`2255ce33`)

Both families re-reviewed the fixes; H1, H4, H5, the container-only `onEnd`, the direct-ancestor release, the duplicate
`AfterRemove` and the tap's `HandlerChanged` ordering were confirmed. The rest, fixed in `98e149ce` unless marked:

| Finding | Fix | Test (mutant) |
|---|---|---|
| **V1** `IsCurrent` checked that an owner existed, not that it was the one captured before the callback: a cell rebound inside `CanDrag` or `GetData` started A's lift under B's epoch and `onEnd` | The session-level owner (node and rebind generation) is captured before any user callback and compared after each one | `ACellReboundByItsOwnDragCallback…` canDrag, getData (V1) |
| **V2** the text provider ran after the session was published and the lease acquired, outside the catch | Everything user-supplied (gate, payload, every provider through `DragData.Resolved()`, the text) is resolved in the guarded preparation, revalidated, and only then published, leased and observed | `AThrowingTextProvider…` text, custom format (V2b; V2a, the text read moved after the guard, survives as an equivalent mutant: `Resolved()` already ran the provider inside the guard) |
| **V3** "a new lift cancels the previous" latched the wrong session under UIKit's simultaneous drags | Withdrawn. A source holds a list of sessions, each keyed by its platform identity (Apple: the `UIDragSession` handle, from `PlatformDragStartingEventArgs.DragSession`; at the end `PlatformDropCompletedEventArgs.DragSession`, else `DropSession.LocalDragSession`); a completion latches its own session only, a repeated one nothing; the recognizer's deferred removal waits for the last | `TwoOverlappingDragsOfOneSource…` in either order (V3) |
| **V4** Apple: a session-less visit (a plain-MAUI source) rejected over a mounted target never releases its lease: MAUI's `DragAndDropDelegate` receives UIKit's ends and forwards nothing | The forwarding proxy isn't feasible (below); decided: option (d), a window observer, plus (e) for its residue. `4e5e03e5`, then the first-ask rule after I12 | headless `ApplesWindowEnd_…` ×2 (V4-b, V4-c, V4-d); device `Interaction_DragDrop_WindowObserver`; characterizations I11, I12 |
| **V5** Android's tracker preparation was one-shot (an unattached view's temporary root; no later attach) | `PrepareDropTarget` is persistent: the target's `HandlerChanged` and its native's `ViewAttachedToWindow` install the tracker on every attach; a root is taken only from an attached native | device `Interaction_DropTarget_Roots` (Android): detached, moved into a modal (another window), back; positive control: a window with no target has no tracker |
| **V6** Android's `LocalState` is per window | Docs: Reactor drags stay within one window on Android (flags 0: no `DRAG_FLAG_GLOBAL`); a drag from another window is refused like another app's; cross-window and cross-app drag are a future opt-in (README, `DragData`, `DropTargetConfig`) | — |
| **V7** a tap cleared and re-added in one callback lost its focusability restore (the old tap's queued removal reset the record the new tap reused) | The record names the tap that holds it (`FocusableFor`); a new tap takes it over; a removal restores only for the tap that holds it | `ATapReplacedInOneCallback…` (V7) |

**V4, the evidence.** `UIDragInteraction.delegate` and `UIDropInteraction.delegate` are `readonly, weak`, set only by
`initWithDelegate:` (UIKit headers; the bindings expose no setter, measured). MAUI's `GesturePlatformManager.iOS` finds
its interactions by `interaction.Delegate == _dragAndDropDelegate` on every `LoadRecognizers` (adding them when absent,
removing them by the same match) and `Dispose` removes its own list. A proxy-delegated interaction replacing MAUI's is
therefore invisible to MAUI: the next `LoadRecognizers` adds a duplicate and nothing removes ours. Writing the readonly
ivar by KVC is a private detail and breaks the same match. `I11` (iPhone 27.0 and iPad 27.2) measured the other
option, an observing interaction of Reactor's own beside MAUI's:

| Observer | Plain-MAUI drag over the rejecting target | Observer received |
|---|---|---|
| none (control) | Reactor's `OnDragOver` runs; the source's `DropCompleted` | — |
| a second `UIDropInteraction` **on the target** | **Reactor's `OnDragOver` never runs**: UIKit routes the session to the observer, not MAUI | canHandle, enter, update, (exit), **end** |
| a `UIDropInteraction` **on an ancestor** | Unchanged: Reactor's `OnDragOver`, `DropCompleted` | canHandle, enter, update, exit (entering the target), **end**, for both drops |
| a second `UIDragInteraction` **on a Reactor source** | **The drag breaks**: MAUI's items were asked (a session started) and the observer's empty answer won; no end ever arrived (`sessions 1` left) | items only |

So only an ancestor observer is harmless, and it confirms the end only for sessions that entered it (UIKit's
`sessionDidEnd` goes to interactions that received enter, update or exit); a session that begins over drop targets and
never crosses the ancestor's own area isn't reported. Options, none built:

- **(a) Replace MAUI's interactions** with proxy-delegated ones and re-reconcile after every `LoadRecognizers` and
  handler rebuild: fights MAUI's bookkeeping on every recognizer change; fragile.
- **(b) KVC-write the readonly delegate ivar**: private; still breaks MAUI's identity match.
- **(c) A per-instance dynamic subclass of MAUI's delegate** (KVO's technique: `objc_allocateClassPair` on the
  delegate's class once, overriding `dropInteraction:sessionDidEnd:` and `dragInteraction:session:didEndWithOperation:`
  with `UnmanagedCallersOnly` IMPs that call the superclass's IMP first, then `object_setClass` on MAUI's delegate
  instance). The object's identity is unchanged, so MAUI's `Delegate ==` match, its removals and every other protocol
  method are untouched; both ends (drag source and drop target) are observed with their native sessions, which also
  closes V3's gap (MAUI's recognizer reports one completion per start). AOT- and trim-safe (libobjc P/Invokes, function
  pointers, no reflection). Risks: an ObjC runtime technique in a library; re-applied per handler (a new handler builds
  a new delegate); the managed peer's `Class` reports the subclass. **Recommended.**
- **(d) A window-root observing `UIDropInteraction`** (the Android tracker's twin): harmless, measured, but blind to a
  session that never enters the root's own area; target side only (the source side stays on MAUI's single completion).
- **(e) Accept the bounded retention** on Apple: documented, as now; the inactivity diagnostic names it.

**Decided: (d), with (e) for what it can't see; not (c)** (isa-swizzling MAUI's private delegate is too fragile across
MAUI versions). As built:

- **One observer per window.** `PrepareDragAndDrop` (a drag source's or a drop target's setup; formerly
  `PrepareDropTarget`) installs an observing `UIDropInteraction` on the view's `UIWindow`, again on every
  `HandlerChanged` and `Loaded` (a view moved to another window, a new native), like Android's tracker (V5). The window's
  table keeps the delegate alive (an interaction holds its delegate weakly).
- **It never takes a drop.** While it is the destination it proposes `Cancel`; it never performs. And it accepts only
  a session's **first** ask (`canHandleSession:` once per drop session, until its end): **I12** found that an
  interaction on every view's ancestor that keeps accepting is asked again when UIKit re-routes a drop over a
  default-height Entry (a `UITextField`; trace: exit at the field, then `canHandle` and enter at its layout), takes it and
  cancels it: a plain-MAUI drop onto the Entry was lost in 2 of 2 and 4 of 4 runs, where without the observer it landed.
  Declining every ask (no observer, in effect) gets no end; accepting the first only got the end on every drag (4 of 4)
  and routed like no observer (in I12's layout the Entry's drop failed 1 of 2 both ways, UIKit's own variance).
- **Native identity.** `NativeDragEnds` (neutral, headless-testable) holds registrations by native key, each run once
  for its own drag: a visit by its drop session or the drag it carries (`LocalDragSession`). The window's
  `sessionDidEnd:` ends both keys; a visit's end posts `EndVisit`, so nothing is released inside UIKit's dispatch.
  MAUI's leave and drop still end a visit first where they come; the window's end is idempotent.
- **Targets only, not sources (found by the full iPhone suite at `de128172`).** The first build also latched a
  source's session at the window's end (by its `UIDragSession`). `Interaction_DragDrop_Lease` then crashed the app:
  `NullReferenceException` in MAUI's `DragAndDropDelegate.SessionWillEnd`, reading the unmounted source's
  `cdi.View.Handler`. The drop side's `sessionDidEnd:` comes **before** UIKit asks the drag interaction's delegate
  `dragInteraction:session:willEndWithOperation:`, whose cancel path reads the source's handler, and the posted
  terminal ran in between: the window's end is not the end of the drag side. Nothing on MAUI's drop side reads a
  target's handler after `sessionDidEnd:`, so for targets it is (the H3 case passes, the target removed after it
  disconnects, no crash). On Apple a source's lease therefore waits for MAUI's `DropCompleted` alone
  (`ObserveDragEnd` returns `null`), as before V4; that crash is this rule's device mutant (V4-dev-c, killed).
- **What it closes:** H3 on Apple (a rejected session-less visit, then the target removed: released at the native end).
  **What stays (e):** on Apple, V3's overlapping second drag of one source (MAUI's recognizer reports one completion
  per start, so the second's is swallowed) and a drag MAUI never ends (a copy onto a native text field) keep the
  source's lease and connection; the inactivity diagnostic names them. Their sessions still end by their own
  completion where MAUI reports one (V3).
- **(e) The residue**, documented in the README: a drag that starts on a drop target and never crosses an area no drop
  target covers never enters the observer, so it keeps its lease and connection (the inactivity diagnostic names it).
  Text fields keep their drops: UIKit re-asks the observer only after the drag has left it, so the re-route always meets
  a declined ask.

**Device check** (`Interaction_DragDrop_WindowObserver`, iPhone 27.0): after a warm-up drag, every case runs without
the observer, with it, without and with again, and must land the same in all four: a plain-MAUI drop and a Reactor drop
on Reactor targets, a plain-MAUI drop into a native Entry (tall, and default-height) and Editor, a Reactor drop on an Entry (refused: its item
provider is empty, so `onEnd` cancelled), a Reactor drop on empty space (cancelled). All identical. H3: the rejecting
target's lease after the native end was `held (1)` in both runs without the observer and `released` in both with it;
removed afterwards, its handler disconnected. Overlapping drags aren't drivable (one XCUITest finger); their completions by identity are headless (V3).
Device mutants (iPhone): the observer never installed fails at the window check (and leaves H3 held); an observer
accepting every ask loses the default-height Entry's drop in both runs with it (`[plain:completed]` against the entry's
text). A drop a few points below that Entry landed in it with either observer: not a discriminator, dropped.

**Verification of `98e149ce`:** headless `Reactor.Maui.Tests` 2,210 (2,205), all passing; mutants 67 (RV-LIFT removed;
V1, V2a, V2b, V3, V7 added; DD5-c, FO-a, RV-H2a, RV-H2b, RV-SO re-anchored): 64 killed, R1c by a compile error, R1a and
V2a surviving as predicted (equivalent). Release build (`Reactor.Maui.slnx`, split restore and build): 0 warnings, 0
errors. `Interaction_` at `2fe6ce57`: iPhone 15 passed, 1 skipped (Roots, Android only), 0 failed (Recycle's target case
`INCONCLUSIVE` as before); Mac Catalyst 5 passed, 11 skipped (no drivers), 0 failed; Android 16/16, `DropTarget_Roots`
seeing two distinct window roots and the tracker on each after every attach; its device mutant (the attach hook a no-op)
failed at the mount check: at mount the native isn't attached yet, so only the hook installs the tracker. The iPad's
run, the full suites and the shipping gate wait for V4's decision: every option touches every Apple drag. The iPad was
held by another agent's suite.

**Verification at `c089e82e`** (V4 as built, window end for targets only):

| Tier | Result |
|---|---|
| Headless | `Reactor.Maui.Tests` 2,211, all passing |
| Mutants | 69: 66 killed, R1c by a compile error, R1a and V2a surviving as predicted (equivalent); device: V4-dev-a, V4-dev-b, V4-dev-c, V5-dev killed |
| Release build | `Reactor.Maui.slnx`, split restore and build: 0 warnings, 0 errors |
| iPhone FBB64EA5 (iOS 27.0), full | 363: 331 passed, 32 skipped, 0 failed |
| iPad 222A93E8 (iPadOS 27.2), full | 363: 341 passed, 22 skipped, 0 failed |
| Mac Catalyst, full | 363: 319 passed, 44 skipped, 0 failed |
| Android emulator-5560, full (at `de128172`; no Android code changed after it) | 363: 335 passed, 27 skipped, 1 failed: `Interaction_Matrix`'s re-enabled tap reached nothing (the host's tap, after the disabled case's drags); alone, 3 of 3 passed |
| Shipping gate, all 14 legs | pack; headless 8/8; C# and XAML on Mac Catalyst, iPhone and Android; with `REACTOR_SHIP_PUBLISH=1` NativeAOT on Mac Catalyst and iPhone and trimmed on Android: every leg exit 0 and `failures=0`, 0 IL warnings |

The first full iPhone run (`de128172`) crashed in `Interaction_DragDrop_Lease` (V4-dev-c above); fixed in `c089e82e`.
`Inclusion_Readback_Interaction` takes about 86.8 s here (98.7 s before it skipped the base variant's plain-label
sections, §3.8.8).

#### 3.8.11 Verification round 2 (`6b067c18`)

Both families re-reviewed; V1 (the rebind), V2, V5 and V7 were confirmed. The rest, with a contract simplified at the
root (decided):

| Finding | Fix | Test (mutant) |
|---|---|---|
| **S1** overlapping drags (gpt high: `Over(A)`, `Over(B)`, `Drop(A)` let B end A's visit; V3's per-source session lists) | **One live drag per source and per target, on every platform** — a deliberate contract (README): concurrent multi-touch drags from or onto one view aren't supported. A source with a live session refuses a second lift; the first is left alone (its end isn't synthesized). A target with a live visit refuses another drag's over (`None`, no callback) without touching the visit. A drop ends only its own drag's visit: its Reactor session, and on Apple its native drop session (`DropVisit.NativeKey`; a drop carries a `DataPackageView`, not the visit's package), checked before `EndVisit`. **Found:** MAUI's `SendDragStarting` clears the recognizer's active flag and sets it only for a start that isn't cancelled, so cancelling the second lift made MAUI swallow the **first** drag's completion. `InteractionPort.RefuseDrag` refuses natively without cancelling: Apple, no drag items (`SetDragItems([])`, UIKit begins no drag); elsewhere a cancel (Android routes every touch to a running drag: a source can't be lifted again) | `ASecondLiftWhileTheFirstDragIsLive…` (S1-a, S1-b); `ATargetWithALiveVisit…` (S1-c, S1-d) |
| **S2** native identity by handle (reused once the object is freed) | `NativeIdentity` holds the native object (Apple: its managed peer, `Runtime.GetNSObject`, the same peer for the same live object) and compares by it, never by the handle; a session's is dropped at its terminal, a visit's with the visit, a registration's when it runs or is disposed; the observer's accepted set holds identities until the end | `ANativeIdentity_MatchesOnlyItsOwnObject…` (S2-a: by handle; S2-b: kept after the terminal) |
| **S3** a handler replaced inside `GetData` | Until the session is published, the start compares the full `InteractionOwner` it began with (handler, container, native); after it, session-level comparisons stay node and rebinds | `AHandlerReplacedByTheSourcesOwnGetData…` with its positive control (S3) |
| **S4** accept-once routing | The observer declines an ask while the view under the drag, up to the window, has a drop interaction of its own or is a native text input (`UITextField`, `UITextView`, `IUITextInput`; private interaction classes resolved through their peers), and accepts the first ask over a plain area. A drag that never crosses a plain area isn't observed; its Reactor targets rely on MAUI's leave, drop and the session's completion (README) | device `Interaction_DragDrop_WindowObserver`: a plain source with its own drop interaction, straight into an Entry and an Editor below it (the same with and without the observer), and to the rejecting target (released with the observer: accepted where the drag first crossed a plain area) |
| **S5** Reactor-backed visits | Every visit registers for the platform's end of its drag, independently of its source; an ended visit leaves its session's list | `AReactorSessionsVisit…` (S5-a, S5-b) |
| **S6** Apple window transfer | Ensure on use: `EnsureDragObserver` at the start, at a visit's beginning and at every apply of a drag source or drop target (besides the attach hooks); Android's root tracker likewise. Not drivable on device (one window on iPhone and iPad; no drag driver on Mac Catalyst): headless | `TheEndOfDragObserver_IsEnsured…` (S6-a, S6-b, S6-c) |
| **S7** the tap's birth watcher | The record is the tap's before the watcher is installed; a birth records only for the tap that holds it and is still the view's; the tap's removal disposes its watcher | `ATapRemovedBeforeItsNativesBirth…` (S7-a, S7-b) |

**What this contract costs** (README): on Apple, a source whose drag's end the platform never reports refuses further
drags, and a target whose visit's end is never reported (a drag that never crosses a plain area, rejected over it by a
plain-MAUI source) refuses other drags. Both were bounded retention before; neither is reachable from a Reactor source
in process (its empty item provider makes a native text field refuse, so MAUI reports the cancel).

**Verification** (product at `552ea17a`; `b92a6ca1` and `90e5ae27` change tests only):

| Tier | Result |
|---|---|
| Headless | `Reactor.Maui.Tests` 2,217, all passing in eight consecutive full runs. The mount bound takes the least of three pairs: amortized growth of shared tables put 429 bytes in one run's row against 296 measured; the bound is 340, which RV-MT (376) fails |
| Mutants | 83: 79 killed, R1c by a compile error, R1a, V2a and V1 surviving as equivalents (V1's comparison is contained in S3's full owner) |
| Release build | `Reactor.Maui.slnx`, split restore and build: 0 warnings, 0 errors |
| iPhone FBB64EA5 (iOS 27.0), full | 363: 331 passed, 32 skipped, 0 failed |
| iPad 222A93E8 (iPadOS 27.2), full | 363: 341 passed, 22 skipped, 0 failed |
| Mac Catalyst, full | 363: 319 passed, 44 skipped, 0 failed |
| Android emulator-5560, full | 363: 336 passed, 27 skipped, 0 failed |
| Shipping gate, all 14 legs | every leg exit 0 and `failures=0`, NativeAOT on Mac Catalyst and iPhone and trimmed Android included; 0 IL warnings |

`Interaction_DragDrop_WindowObserver` (iPhone, alone and in both full Apple suites): every case the same in all four runs
without and with the observer, the S4 source's drags into the Entry and Editor below it included; the rejecting
target's lease after a plain-MAUI rejected drop and after the S4 source's: held without the observer, released with it.
Its warm-up now waits for its own end (a late first touch had shifted the first phase's cases by one).

#### 3.8.12 Verification round 3 (`e93ea3d7`)

Both families confirmed S2–S5 and S7; one high remained, raised by both, and one medium.

| Finding | Fix | Test (mutant) |
|---|---|---|
| **R1** a busy target refused a concurrent drag without a lease: after A's visit ended the target was unleased while UIKit still called MAUI's delegate for B, which reads the handler on every exit, refused sessions included (`DragAndDropDelegate.SessionDidExit`); unmounting it then brought the NRE back | The single callback-bearing visit stays; each drag a busy target refuses gets a native-only `DropHold` (one per drag, by its visit key: the Reactor session, MAUI's package, or Apple's drop session as a `NativeIdentity`), acquired at the refusal and released after the dispatch on that drag's own exit, drop, platform end (window observer) or, for a Reactor session, its terminal; idempotent. Platform-neutral: Android has one drag at a time, so no hold arises there | `ABusyTargetHoldsItsNative…` ×3 (B's exit, the window's end, B's terminal): A's visit ends, the target is unmounted, the policy stays Manual and the handler connected until B's end, then both are restored; B's later ends change nothing (R1-a no hold, R1-b released inside the dispatch, R1-c not idempotent, R1-d no release at the terminal). Headless only: two concurrent sessions can't be driven (one XCUITest finger; Android has one drag) |
| **R2** a plain-MAUI source moved to another window in one turn, keeping its loaded state and handler, starts no Reactor hook | Documented (README): the window gets its observer when a Reactor drag source or drop target in it is set up, loaded, given a new handler, starts a drag or is visited, so such a drag installs it only on reaching a Reactor target and is heard ending only if it then crosses a plain area. No cheap, reliable window signal exists on the platform view: `UIView.window` isn't key-value observable, and MAUI's `IUIViewLifeCycleEvents` (`MovedToWindow`) is internal | — |

**Verification at `8771b057`** (only `DragSessions`' target paths changed: `Interaction_` suites, not full ones):

| Tier | Result |
|---|---|
| Headless | `Reactor.Maui.Tests` 2,220, all passing |
| Mutants | 87: 83 killed, R1c by a compile error, R1a, V1 and V2a surviving as equivalents |
| Release build | `Reactor.Maui.slnx`, split restore and build: 0 warnings, 0 errors |
| `Interaction_`, iPhone FBB64EA5 | 17: 16 passed, 1 skipped (Android's roots fixture), 0 failed |
| `Interaction_`, iPad 222A93E8 | 17: 16 passed, 1 skipped, 0 failed |
| `Interaction_`, Mac Catalyst | 17: 5 passed, 12 skipped (no drivers), 0 failed |
| `Interaction_`, Android emulator-5560 | 17: 15 passed, 1 skipped, 1 failed: `Interaction_Matrix`'s mid-tween tap read 90.7,45.4 against 100,50 ± 3 (the tween's progress between the host's tap and its dispatch; no drag code involved); alone, 3 of 3 passed |
| Shipping gate | pack; headless 8/8; C# NativeAOT on iPhone (`REACTOR_SHIP_PUBLISH=1`) 16/16; 0 IL warnings |

#### 3.8.13 Final confirmation (`bfc2fd60`)

gpt-6.1-sol approved; Claude found one high, fixed with the hardening of a flaky device oracle.

| Finding | Fix | Test (mutant) |
|---|---|---|
| **Re-entry before a deferred hold's cleanup** (`Over(A)`, `Over(B)`, `Leave(B)`, `Over(B)` before the queued cleanup: B's re-entry found its old hold and acquired nothing, then the cleanup removed it while B hovered again) | An end retires the matching hold instances synchronously (out of the target's lookup, observer disposed, out of the session's list) and the deferred cleanup releases exactly those instances, once each; a re-entry always acquires a fresh hold. Checked everywhere deferred release exists: a visit's end retires the visit synchronously and its deferred release decrements that visit's own count; the window's end compares the exact visit or hold instance; the terminal runs posted and retires and releases at once | `ARefusedDragReEnteringBeforeItsHoldsCleanup…` (RE-a: the cleanup keyed by the lookup); `AVisitReEnteringBeforeItsReleaseRuns…` (RE-b: a leave's end deferred and keyed by the lookup); R1-b re-anchored |
| **`Interaction_Matrix`'s mid-tween tap flaked on Android** (once a host tap reached nothing; once it read 90.7,45.4 against the fixed 100,50 ± 3: the tween's progress between the driver reading the frame and the touch landing) | No assertion retries. The expected point is the driver's window point mapped through the tween view's own presented frame, sampled in the handler at the press's delivery (never the sender's); a transform at delivery is required, so the oracle discriminates. A tap that reached nothing (the driver's) is retried with its reason logged, as is the re-enabled tap's positive control | Device mutant (the callback's sender the parent, not the transformed view): fails it, expected 99.4,49.7, got 234.7,153.1. (A first version sampled the sender's frame, which that mutant also moves; it failed only through the fixture's size; corrected in `7984fb68`) |

**Verification at `7984fb68`:** headless `Reactor.Maui.Tests` 2,222, all passing; the mutants this touches (R1-a…d,
RE-a, RE-b, S1-c, S1-d, S5-a, S5-b) all killed. `Interaction_Matrix` alone: Android 10 of 10, iPhone 3 of 3, no
retry logged (the expected point under the tap 99.7,49.7 on Android and 99.1,49.6 on the iPhone, whatever the tween's
progress). `Interaction_`: iPhone 16 passed, 1 skipped; iPad 16, 1; Mac Catalyst 5, 12; Android 16, 1; none failed,
no retry logged. Android full: 363, 336 passed, 27 skipped, 0 failed.

## 4. 4e-2: context menus, MenuBar, tooltips, accelerators, keyboard navigation

> **OPEN.** This section is revision 0's 4e-2 design. The reviews' blockers G–K (R7–R11) revise it: their direction is
> in the **§7 addendum**, which governs wherever the two differ (marked "→ §7.n" below). 4e-2 is designed in full and
> reviewed again before any 4e-2 code; 4e-1 depends on none of it.

### 4.1 What WinUI has

| Feature | WinUI as built | MAUI's own | 4e-2 |
|---|---|---|---|
| Context menu | `ElementModifiers.ContextFlyout` (an `Element`: `MenuItems(…)` or `ContentFlyout(…)`), shown on a right-click or a touch-and-hold | `FlyoutBase.ContextFlyout` (`MenuFlyout`), core `IContextFlyoutElement`; Mac Catalyst and Windows only | `MenuItems(…)` on Controls and direct views; Mac Catalyst (MAUI's) and iOS/iPadOS (Reactor's) (CM1–CM6) |
| Menu items | `MenuFlyoutItemData(Text, OnClick, Icon)` with `IsEnabled`, `IconElement`, `KeyboardAccelerators`, `AccessKey`, `Description`; separator; sub-item; toggle; radio | `MenuFlyoutItem` (`Text`, `Clicked`, `Command`, `IconImageSource`, `IsEnabled`, `KeyboardAccelerators`), `MenuFlyoutSeparator`, `MenuFlyoutSubItem` | the first three, WinUI's record names, MAUI's icon type |
| Menu bar | `MenuBarElement` in the tree, `MenuBarItemData(Title, Items)` | `Page.MenuBarItems` (`MenuBarItem`: `Text`, `IsEnabled`, items), shown by the window | a page modifier, rebuilt from fresh MAUI objects (MB1–MB6) |
| Accelerators | `KeyboardAcceleratorData(VirtualKey, VirtualKeyModifiers)` on menu items, app-bar buttons and commands | `KeyboardAccelerator(Modifiers, Key)` on menu items; the first only, menu bar only, on Apple | MAUI's types under WinUI's names (AC1–AC4) |
| Tooltip | `ToolTipService.ToolTip` text or element, `Placement`, `PlacementTarget` | `ToolTipProperties.Text` (object, `ToString`), core `IToolTipElement` | text on Controls and direct views (TT1–TT3) |
| Keyboard navigation | `UIElement.TabIndex` (ascending; ties in tree order), `IsTabStop` | none in MAUI 11 ⟨I1⟩ | Reactor-owned order (KN1–KN7) |

### 4.2 API

```csharp
// Records under WinUI's full names (Element.cs 2945–2986, 6101; spec 901 §13.1), with MAUI's types. Slot values.
namespace Microsoft.UI.Reactor.Core;
public record MenuBarItemData(string Title, MenuFlyoutItemBase[] Items);              // no IsEnabled: WinUI's has none (§7.3, B7)
public abstract record MenuFlyoutItemBase;
public record MenuFlyoutItemData(string Text, Action? OnClick = null, string? Icon = null) : MenuFlyoutItemBase
{
    public bool IsEnabled { get; init; } = true;
    public ImageSource? IconSource { get; init; }                         // MAUI's; Icon is an image file name
    public KeyboardAcceleratorData[]? KeyboardAccelerators { get; init; }
}
public record MenuFlyoutSeparatorData() : MenuFlyoutItemBase;
public record MenuFlyoutSubItemData(string Text, MenuFlyoutItemBase[] Items, string? Icon = null) : MenuFlyoutItemBase;
public record KeyboardAcceleratorData(string Key, KeyboardAcceleratorModifiers Modifiers = KeyboardAcceleratorModifiers.None);
/// <summary>A context menu's items; a slot value for WithContextFlyout, never mounted.</summary>
public sealed record MenuFlyoutContentElement(MenuFlyoutItemBase[] Items) : Element;

namespace Microsoft.UI.Reactor.Maui;
public static partial class Factories
{
    public static MenuFlyoutContentElement MenuItems(params MenuFlyoutItemBase[] items);
    public static MenuBarItemData Menu(string title, params MenuFlyoutItemBase[] items);
    public static MenuFlyoutItemData MenuItem(string text, Action? onClick = null, string? icon = null);
    public static MenuFlyoutSeparatorData MenuSeparator();
    public static MenuFlyoutSubItemData MenuSubItem(string text, params MenuFlyoutItemBase[] items);
    public static KeyboardAcceleratorData Accelerator(string key, KeyboardAcceleratorModifiers modifiers = KeyboardAcceleratorModifiers.None);
}

public sealed record ViewModifiers
{
    // … existing members …
    public MenuFlyoutContentElement? ContextFlyout { get; init; }
    public string? ToolTip { get; init; }
    public int? TabIndex { get; init; }
    public bool? IsTabStop { get; init; }
}
public sealed record PageElement { /* … */ public MenuBarItemData[]? MenuBar { get; init; } }

public static class ViewElementExtensions
{
    public static T WithContextFlyout<T>(this T element, MenuFlyoutContentElement menu) where T : ViewElement;
    public static T ToolTip<T>(this T element, string? tip) where T : ViewElement;              // null clears
    public static T TabIndex<T>(this T element, int index) where T : ViewElement;
    public static T IsTabStop<T>(this T element, bool isTabStop = true) where T : ViewElement;
}
public static class ShellElementExtensions
{
    public static PageElement MenuBar(this PageElement page, params MenuBarItemData[] menus);
}
```

`KeyboardAcceleratorModifiers` and `ImageSource` are MAUI's. WinUI source that builds menus with `MenuItems(MenuItem("Copy",
copy), MenuSeparator())`, `Menu("File", …)` and `.WithContextFlyout(…)` compiles unchanged; accelerators don't (WinUI's
take `VirtualKey`), nor do toggle and radio items.

**Ports, mapped:**

| Port pattern | Reactor |
|---|---|
| WeatherTwentyOne's menus (`HomePage.xaml` 16–27) | `Page("Home", content).MenuBar(Menu("File", MenuItem("Quit", quit)), Menu("Locations", …), Menu("View", …))` |
| PointOfSale's "Add Product" with two accelerators and a font icon (`HomePage.xaml` 11–19) | `MenuItem("Add Product", add) with { KeyboardAccelerators = [Accelerator("A", Cmd \| Shift), Accelerator("A", Ctrl)], IconSource = new FontImageSource { … } }` (Apple uses the first, AC2); as built, menu-bar images are files: a `FontImageSource` is left out with one diagnostic (§7.11.9), so the port names an image file |
| PointOfSale's card context flyout (`HomePage.xaml` 58–63) | `.WithContextFlyout(MenuItems(MenuItem("Edit Details", edit), MenuItem("Remove", remove)))` |
| PointOfSale's tooltips on the Shell's radio buttons (`AppShell.xaml` 90–117) | `RadioButton(…).ToolTip("Home")` |

### 4.3 Rules

#### 4.3.1 Context menus

- **CM1. Both registries, no Controls view required.** On the Controls registry Reactor sets `FlyoutBase.ContextFlyout`
  to a MAUI `MenuFlyout` it owns. A `DirectView` implements `IContextFlyoutElement` and remaps its key, and MAUI's core
  mapping does the rest ⟨I1 [direct]⟩. `ContextFlyout` doesn't join `NeedsControls`.
- **CM2. Items.** Reactor reconciles the `MenuFlyout`'s items with the records: text, enabled and icon updated in place
  (MAUI builds the platform menu at each presentation, so an in-place change shows at the next open ⟨I5⟩), items added,
  removed and reordered structurally. An item's `Clicked` invokes the live record's `OnClick`, so a callback-only change
  writes nothing.
- **CM3. Platforms** (→ §7.4.1). Mac Catalyst: MAUI's interaction, a secondary click ⟨I5⟩. **iOS and iPadOS: Reactor attaches a
  `UIContextMenuInteraction` of its own to the view's native, serving MAUI's `UIMenu`** (the `MenuFlyout` handler's
  platform view, which MAUI builds for iOS too), shown by a long press or an iPad pointer's secondary click, as WinUI's
  touch-and-hold. Android: not supported (MAUI has no menu handler there; decision 10). Windows: 4g.
- **CM4. Accelerators** in a context menu aren't shown or active: MAUI builds context items as actions without keys ⟨I5⟩.
  Documented.
- **CM5. Pointer interplay** (→ §7.4.1): no secondary pointer mask on Mac Catalyst while a context flyout is declared.
- **CM6. Ghosts and recognizers.** An exiting view's context interaction is removed at exit start (isolation). On iOS
  the long press that opens a menu and a drag source's long press coexist under UIKit's own arbitration; gate premise 4
  checks a view with both.

#### 4.3.2 The menu bar

- **MB1. A page modifier.** `PageElement.MenuBar` sets the native page's `MenuBarItems`. MAUI's window shows the current
  page's items (Mac Catalyst; the iPad's menu bar and keyboard shortcuts ⟨I6⟩; Windows in 4g). The iPhone and Android
  have no menu bar: the declaration is kept and inert there.
- **MB2. Fresh objects on change** (→ §7.4.2). On any change to the declared menus other than an item's enabled state, Reactor
  builds **new** `MenuBarItem`, `MenuFlyoutItem`, `MenuFlyoutSubItem` and `MenuFlyoutSeparator` objects and replaces the
  page's collection (clear, then add), which makes MAUI request a rebuild ⟨I6: in-place changes are ignored and reused
  objects lose a custom menu; fresh objects rebuild correctly every time⟩. An equal render writes nothing.
- **MB3. Enabled state in place.** A change limited to `IsEnabled` is written to the existing MAUI item: UIKit validates
  it live ⟨I6⟩, no rebuild.
- **MB4. Clicks** invoke the live record's `OnClick`, so callback-only changes rebuild nothing.
- **MB5. When the menu exists** (→ §7.4.2). UIKit builds lazily on the iPad ⟨I6⟩; MAUI builds the menu bar only for an active window
  scene, so a rebuild while the app is inactive (a locked screen) leaves the page's menus out until the next rebuild ⟨I6⟩.
  Reactor doesn't work around it in 4e-2 (§7.9 question 1).
- **MB6. Ghosts** don't apply (pages don't exit through transitions).

#### 4.3.3 Accelerators

- **AC1. MAUI's literal modifiers.** `Accelerator("S", Ctrl)` is ⌃S on Apple, not ⌘S ⟨I6⟩. Reactor maps nothing
  (decision 13); a cross-platform app chooses per platform, as PointOfSale does with two accelerators.
- **AC2. The first accelerator** of an item is the one Apple platforms use (`KeyboardAcceleratorExtensions.cs` 18–28).
  Reactor passes them all through, in order, for Windows (4g).
- **AC3. Behaviour** as measured ⟨I6⟩: an upper-case key with Shift works; a key without modifiers fires only while no
  text input has focus; a disabled item's accelerator does nothing; Android has none.
- **AC4. Menus only.** Element-level accelerators (WinUI's `Command` and `CommandHost`) are out of scope (§8).

#### 4.3.4 Tooltips

- **TT1. Both registries, no Controls view required.** Controls: `ToolTipProperties.Text` set, and `ClearValue` on clear.
  Direct: `DirectView` implements `IToolTipElement` and remaps its key ⟨I1 [direct]⟩.
- **TT2. Text only.** `ToolTip(null)` and `ToolTip("")` clear. A clear leaves MAUI's interaction with an empty tooltip on
  Apple, which shows nothing ⟨I8⟩.
- **TT3. Where it shows**: a pointer hovering (Mac Catalyst, an iPad with a pointer, Android with a mouse) and Android's
  long press. Not on the iPhone. A tooltip doesn't block taps ⟨I8⟩. The tooltip of an exiting view is cleared at exit
  start.

#### 4.3.5 Keyboard navigation

- **KN1. The order is WinUI's.** Within a page, the views that can take focus are ordered by `TabIndex` ascending; an unset
  `TabIndex` sorts after every set one (WinUI's default is `int.MaxValue`), and ties keep tree order. `IsTabStop(false)`
  removes a view from the order. A view inside a ghost, an invisible or a disabled view is skipped.
- **KN2. Reactor owns the order only when asked.** A page with no `TabIndex` and no `IsTabStop(false)` keeps the
  platform's own order (reading order ⟨I9⟩), and Reactor installs nothing.
- **KN3. Android: a complete cycle** (→ §7.4.6). Reactor writes `NextFocusForwardId` on every focusable view on the page, in the
  order, generating ids where a view has none, and the last view's next is the first (Android's own order wraps ⟨I9⟩).
  With a next on every view, focus search never falls back to the platform's default search, which can reach unchained
  views ⟨I9: `e4 → e3`⟩ and which hung when two views named the same next and the focused view had none ⟨I9⟩. Among the
  views in the order each has exactly one predecessor. ⇧Tab follows the cycle backwards (Android derives it from the
  forward ids). A change re-links its neighbours in the same pass.
- **KN4. Android's `IsTabStop(false)`** (→ §7.4.6) leaves the view out of the cycle (its predecessor's next skips it) and keeps it
  focusable by touch and from code; Reactor doesn't write `Focusable = false`, which would also block touch focus and
  TalkBack's (decision 14). A Tab from the excluded view itself (focused by a touch) needs a next too: the following view
  in the order, which then has a second predecessor. The measured hang combined a second predecessor with a focused view
  that had no next; whether a second predecessor alone hangs when every view has a next is unmeasured. The implementation
  characterizes it first (gate premise 5: random orders, excluded views focused by touch, then Tab); if it hangs, the
  excluded view gets no next and a Tab from it falls back to the platform's search (withdrawn by §7.4.6).
- **KN5. Apple: key commands** (withdrawn, → §7.4.5). While a page has a Reactor order, Reactor adds Tab and ⇧Tab key commands with priority
  over the focus system to the page's controller ⟨I9: they fire before the system and before an editor⟩; each moves the
  first responder to the next or previous text input in the order. UIKit lets text inputs become first responder;
  buttons and switches are reachable only through Full Keyboard Access, which Reactor leaves to the system (decision 15).
  An editor in a page with a Reactor order no longer inserts a tab on Tab (WinUI's multi-line `TextBox` doesn't either).
- **KN6. Both registries**: the order is computed from the elements and written to the natives the same way; the direct
  registry's entries are the same natives ⟨I9⟩.
- **KN7. RTL.** The order is logical (WinUI's): `TabIndex`, then tree order, whatever the direction. The platform's own
  order under RTL is a gate premise (§7.9 question 4).

#### 4.3.6 Interactions with spec 905's machinery

- **Bridges and eligibility.** None of the 4e-2 modifiers joins `NeedsControls`. A direct view replaced by a Controls view
  (another modifier's eligibility) gets its tooltip, context flyout and order on the new native in the same pass.
- **The look patch.** None is a look property ("interaction", §4.5).
- **Animations and ghosts.** At exit start a view's context interaction and tooltip are removed and it leaves the order
  (isolation, spec 905 §3.4.5).
- **RTL.** KN7; menus and tooltips are the system's.
- **Inclusion.** A tooltip is exposed by the platforms as accessibility help on some of them; AX5's layers don't read it.
  Gate premise 6 checks that a tooltip doesn't change a view's inclusion. Android's `IsTabStop(false)` leaves
  `Focusable`, so TalkBack is unaffected (KN4).

### 4.4 Both registries

| | Controls registry | Direct registry |
|---|---|---|
| Context flyout | `FlyoutBase.ContextFlyout`, a Reactor-owned `MenuFlyout`; iOS: Reactor's interaction | `IContextFlyoutElement` on `DirectView`; iOS: Reactor's interaction |
| Tooltip | `ToolTipProperties.Text` | `IToolTipElement` on `DirectView` |
| Tab order | written to the natives (Android ids; Apple key commands on the page) | the same |
| Menu bar | the page (pages are Controls pages on both registries) | the same |

### 4.5 Census and inventory

- **Modifier census:** four new keys: `ContextFlyout` (a structure case: items set, updated in place, replaced, cleared,
  on both registries), `ToolTip` (a matrix case: set, update, equal render, clear, both registries), `TabIndex` and
  `IsTabStop` (covered by `TabOrderTests`, named with mutation evidence). The floor rises to 61.
- **Element census:** `PageElement.MenuBar` (a structure case in `StructureAuditTests`).
- **Inventory:** the four keys under a new class, "interaction".
- **Spec 902:** context menus and MenuBar, tooltips, accelerators and keyboard navigation become ✅, each with its
  platforms.

### 4.6 Tests

**Headless.**

| Test | Oracle | Mutation |
|---|---|---|
| Context flyout, Controls (CM1, CM2) | the `MenuFlyout` built from records; text and enabled updated in place (no new item objects); a callback-only change writes nothing; structure changes add, remove, reorder; clear unsets the attached property | rebuild on every render; keep the first callback; leave the flyout after clear |
| Context flyout, direct (CM1) | `DirectView.ContextFlyout` follows; one remap per change, none on an equal render; the view stays direct | force Controls; remap every render |
| iOS interaction (CM3) | the port attaches one interaction when a flyout is declared on iOS and iPadOS, none on Mac Catalyst (MAUI's) or Android; removed on clear and at exit start | attach on Mac Catalyst too; never remove |
| Menu bar (MB2–MB4) | any text, structure or accelerator change replaces the collection with new objects (reference inequality); an enabled-only change writes `IsEnabled` on the existing object and replaces nothing; an equal render writes nothing (positive control: a text change replaces) | update in place; replace on an enabled change; replace on every render |
| Accelerators (AC1, AC2) | every accelerator passed through in order, modifiers unchanged | map Ctrl to Cmd; drop all but the first |
| Tooltip (TT1, TT2; R11) | Controls: set, update, and on null and on "" the property is **unset** (`IsSet(ToolTipProperties.TextProperty)` false); direct: `IToolTipElement.ToolTip` follows with one remap; neither forces Controls | write "" instead of clearing (caught by `IsSet`); force Controls |
| Tab order (KN1) | WinUI's sort: set before unset, ties in tree order, `IsTabStop(false)` excluded, ghosts, invisible and disabled views skipped | sort unstable; unset first; keep excluded views |
| Android cycle (KN3, KN4) | over random orders and exclusions: every focusable view has a next; each view in the order has exactly one predecessor among the views in the order; an excluded view's next is the following view; wraps; ids generated only where none; a removed view's neighbours re-linked; `Focusable` never written | a view without a next (the hang's shape); two predecessors inside the order; no wrap; write `Focusable = false` |
| Apple commands (KN5) | installed only while the page has a Reactor order (positive control: one `TabIndex`), removed when the last declaration goes; each command moves to the next text input in the order and skips others | install always; include buttons |
| Census | four keys claimed; floor 61; `PageElement.MenuBar` in the element census | drop a claim |
| Names (a compile test, as 4e-1's) | `MenuItem(…)`, `Menu(…)`, `MenuItems(…)`, `MenuSeparator()`, `MenuSubItem(…)` and `Accelerator(…)` called through `using static Factories` beside `Microsoft.Maui.Controls.MenuItem` and `MenuBarItem` resolve to the factories, as `Label(…)` does beside `Microsoft.Maui.Controls.Label` | — |

**Device.**

| Fixture | Oracle | Device mutant |
|---|---|---|
| `ContextMenu_Mac` | I5's cases through Reactor on both registries (a direct label included): the `NSMenu`'s items, an item performed runs the live callback, an in-place text change shown at the next open, cleared: no menu | rebuild with the first callback |
| `ContextMenu_iOS` | iPhone and iPad: a real long press presents the menu (the context-menu view in the window), an item tapped through XCUITest runs its callback; a view with a drag source too: a long press without movement shows the menu, with movement drags | no interaction on iOS |
| `MenuBar_Mac` | I6's cases through `Page(…).MenuBar(…)` with the menu-bar step completed when no scene is active (labelled): items, accelerators, an item renamed, added and removed at runtime appearing in AppKit's menu, a custom top-level menu surviving five rebuilds, an enabled-only change without a rebuild (`BuildMenu` count unchanged) | update MAUI's objects in place (the menu loses the rename; the custom menu disappears) |
| `MenuBar_iPad` | hardware keys from XCUITest: each accelerator fires its live callback; after a rename and an added item, the added item's accelerator fires | in-place updates |
| `ToolTip_Readback` | I8's cases through Reactor on both registries: the native tooltip set, updated, cleared to nothing | → §7.6 |
| `TabOrder` | I9's grid with `TabIndex` reversing the reading order and one `IsTabStop(false)`: the sequence of focused views from real Tab and ⇧Tab keys follows the declared order on the iPad and Android and with Mac Catalyst's injected keys; the excluded view is still focusable by a tap; on Android no hang over 50 random orders with excluded views focused by a tap and then tabbed from | a view without a next (the hang); the platform's order |

### 4.7 Gate

1. **Context menus**: `ContextMenu_Mac` on Mac Catalyst; `ContextMenu_iOS` on the iPhone and the iPad.
2. **Menu bar**: `MenuBar_Mac` (with the active-scene completion labelled) and `MenuBar_iPad`; on a Mac with an unlocked
   screen, the same once without the completion.
3. **Accelerators**: every accelerator in `MenuBar_Mac` and `MenuBar_iPad` fires its live callback exactly once.
4. **Tooltips**: `ToolTip_Readback` on all four devices; shown by a hover on Mac Catalyst and an iPad pointer, checked by
   hand once.
5. **Tab order**: `TabOrder` on the iPad, Android and Mac Catalyst, both registries; under RTL on each (the platform's own
   order recorded first).
6. **Inclusion unchanged**: spec 905's `Inclusion_Readback` with a tooltip, a context flyout and a Tab order on its views.
7. **Performance**: the unanimated tree within tolerance of the 4e-1 head; a page whose 200 entries all declare
   `TabIndex`, re-ordered by a render: the chain's writes bounded by the views whose neighbours changed.
8. **WinUI unchanged**: no file under `src/Reactor` or `src/Reactor.Core` changes in 4e-2.

Then: full device suites; Release builds without warnings; the mutants; the census; the shipping gate with a context
flyout, a menu bar and a Tab order; spec 902's rows; the README.

## 5. Decisions

Decisions 1–3, 6, 8 and 11 stood in the review of revision 0. The rest are decided by R1–R11 as below; 4e-2's (10, 12,
14, 15) move to the §7 addendum and are not final for 4e-2's code.

1. **A new spec, 072**, rather than spec 905 §5: 4e is interaction, not look, and shares only 071's rules.
2. **Two sub-phases** (§1.2), 4e-1 first because it carries the only WinUI-touching change; 4e-2 is designed in the §7
   addendum and reviewed again before its code. 4e-1 depends on none of it.
3. **The type move** (§3.1): `GesturePhase`, `PanAxis`, `DragOperations`, `DragEndContext` and
   `DragOperationNegotiation` move to the core with forwards; the records holding WinRT types (`PanGesture`,
   `PinchGesture`, `DragData`, `DragTargetArgs`) and the configs that reference them are re-declared by the MAUI renderer
   under the same full names: source compatible, one renderer per compilation, not binary interchangeable.
4. **`OnPan`'s two shapes (R1)**: WinUI's added; MAUI's shipped `Action<PanUpdatedEventArgs>` kept with
   `[OverloadResolutionPriority(1)]`; the compile corpus first; `.OnPanGesture(…)` as the fallback name; no ambiguity
   ships.
5. **Pinch and pan values computed by Reactor with WinUI's as-built semantics (R2, R6)**: pinch ratios inverted with the
   `k` captured at `Started` on Android and read from UIKit's cumulative scale on Apple; pan translation and delta tracked
   before gating, the native event's position, velocity in DIP per millisecond (WinUI's actual unit; its record's "per
   second" is a WinUI documentation follow-up); WinUI's phases and end values, including its pinch end with `Scale 1`.
6. **`withInertia` accepted and ignored**; `IsInertial` always false.
7. **Pointer semantics are MAUI's, documented** (PT3); primary and secondary buttons; the Mac's leftover right-click
   interaction removed with the recognizer (PT2). The secondary button beside a context flyout is 4e-2's (§7.4.1).
8. **4e-1's recognizers stay Controls-only** on the direct registry (spec 905 GS1).
9. **A native-session lease (R3)** keeps a drag source's handler connected through every recursive disconnect until its
   session's single terminal, through MAUI's own `Manual` disconnect policy (DD5, DD6).
10. **Ownership epochs (R4)** retire continuous gestures and drags across rebinds, replacements, unmounts and exits; a
    stale drop target rejects natively (§3.3.5).
11. **Drag negotiation (R5)**: WinUI's default before the callbacks, proposed versus committed, per-drag sessions, every
    terminal path clears (DD2–DD4).
12. **Tooltips and context flyouts through MAUI's core interfaces on direct views**, no Controls view forced (4e-2).
13. **Accelerators are MAUI's literal modifiers**; no "primary modifier" helper (4e-2; unchallenged).
14. 4e-2's context menus, menu bar, Tab order and tooltip tests: **the §7 addendum's direction** (R7–R11), not revision 0's
    decisions 10, 12, 14 and 15.

## 6. Open questions

1. **Real pointer input on Mac Catalyst** (hover, primary clicks on recognizers, tooltips shown, drags, trackpad pinch):
   §2's drivers can't produce it. It is **PENDING-MANUAL** (§3.7 premise 9) until a person records it, unless a CI runner
   with Accessibility permission can post window-server events.
2. **Hover on the iPad**: XCUITest's W3C mouse is a touch on the simulator ⟨I2⟩. PENDING-MANUAL, as question 1.
3. **Trackpad pinch on Mac Catalyst**: whether UIKit reports two touches for a trackpad magnification (MAUI's `Began`
   requires two, line 315). If it reports none, MAUI's pinch never starts on a Mac trackpad, and PI2 would need the native
   recognizer's states directly.
4. **A drag's preview image** (PointOfSale sets one through `DragStartingEventArgs.Data.Image` and platform args). A
   `DragSourceConfig.Preview` with MAUI's image type, or out of scope?
5. **Unreported drag terminations** (DD6): a termination MAUI never reports leaks the source's handler until the app ends
   (no release backstop); the first implementation step records which terminations, if any, are unreported.
6. **The Disabled variant and pointer states** (spec 905 §2.16): whether `ElementStyles` gains a pointer-over variant now
   that pointer events exist.
7. **WinUI follow-up:** `PanGesture.Velocity`'s documentation says "per second" while WinUI passes DIP per millisecond
   (`Input/Gestures.cs` 46, `Reconciler.Gestures.cs` 534). Not changed in 4e.
8. **MAUI issues to file** (pending approval):
   - a drag session ending after its source's handler disconnects crashes iOS (`DragAndDropDelegate.SessionWillEnd`);
   - removing a secondary-button pointer recognizer leaves `FakeRightClickPointerInteraction` on Mac Catalyst;
   - removing a tap or long-press recognizer leaves an Android view focusable;
   - runtime changes to menu-bar items are ignored, and a rebuild with the same objects drops a custom top-level menu;
   - the menu bar is built only for an active scene;
   - iOS: `DragStarting` is raised at the lift, but a lift cancelled before the drag begins (released without movement,
     or a context menu takes the touch) reports no end, so `DropCompleted` never follows; `DragAndDropDelegate` could
     implement `dragInteraction:willAnimateLiftWithAnimator:session:` and raise a cancelled `DropCompleted` for a lift
     completed at `Start` (spec 906 §7.4.8, I21; 4e-2);
   - Mac Catalyst and iPadOS: the menu-bar command index resolves a command UIKit retained from an older build to
     whatever item holds that position now (I18a; spec 906 B1, 4e-2);
   - Mac Catalyst: a right click is offered to one context-menu interaction, so a secondary-button pointer recognizer
     beside another context menu misses most presses (spec 906 §7.11.4 deviation 1, 4e-2);
   - Mac Catalyst: `MauiView.ValidateSafeArea` walked the superviews of a CollectionView `TemplatedCell2` whose managed
     peer had been collected (no handle constructor), throwing inside a layout pass (spec 906 §7.11.4 deviation 15);
   - pinch updates are differences on iOS and ratios on Android, both scaled by the view's `Scale`; iOS doesn't reset
     its previous scale on cancel;
   - context-menu items drop their accelerators; one separator is drawn twice in menus;
   - only an item's first accelerator is used on Apple;
   - Android's `MenuFlyoutHandler` throws `NotImplementedException`;
   - `TabIndex` and `IsTabStop` are absent from MAUI 11 (check whether their removal is intended);
   - Android's (not MAUI's): with two views naming the same next-focus id, a Tab from a view without one hangs focus
     search.
   - (4e-1, §3.8.4) MAUI raises gesture and drag events from inside enumerations of the view's `GestureRecognizers`
     (Android's drag, pointer and tap handlers), so a handler that adds or removes a recognizer throws;
   - (4e-1) iOS's `DragAndDropDelegate.SessionDidExit` and `SessionDidUpdate` dereference a drop target's disconnected
     handler (a target removed, or its container changed, while a drag is over it);
   - (4e-1) Android reports a drag's end only through views still attached: a source whose page went never gets
     `DropCompleted`;
   - (4e-1) Android's pinch is measured in the view's coordinates, so a view scaled by its own pinch reports the square
     root of the fingers' factor; an `ACTION_CANCEL` is reported as `Completed`;
   - (4e-1) a view gaining a container mid-gesture on Android leaves MAUI's disposed `TapAndPanGestureDetector` on the
     touch stream (`ObjectDisposedException`).

4e-2's open questions (the menu bar after activation and under Shell, Android context menus, Tab order under RTL, the
excluded views' departure) are closed or reopened in §7.9.

## 7. 4e-2 design addendum (revision 3; built, §7.11)

Revision 0 of this addendum recorded R7–R11's **direction**; revision 1 (`05058721`) was the complete 4e-2 design, built
on characterization rows I13–I17. Both families reviewed it: they accepted K-2, K-4, K-5 and Q-A to Q-D, and raised
blockers B1–B7 and five non-blocking items. Revision 2 (`2b57e82d`, with E-1's decision in `300be83a`) answered them
with new characterization rows I18–I21 (§7.1); its confirmation round resolved every revision-1 blocker and raised C1–C4,
which **revision 3** decides (§7.0). It governs §4 wherever they differ. §4's API (§4.2) stands except where §7.3 says otherwise; §4.3's rules
are replaced by §7.4's (the IDs are new: CX, MB, AC, TT, KA, KO). No 4e-2 code exists until the confirmation round
approves this section.

**One finding reaches back into 4e-1 (§7.4.8, DL; E-1 decided in §7.8).** On Apple, a long press on a Reactor drag
source that never becomes a drag (released without movement, or taken by a context menu) leaks the drag session and the
source's lease, and S1 then refuses every later drag from that source ⟨I21⟩. It needs no 4e-2 feature to happen.

### 7.0 Changelog

**Revision 2 → revision 3** (the confirmation round on `2b57e82d`):

| Item | Revision 3 | Sections |
|---|---|---|
| **C1** MenuBar fallback (P1) | **Fail closed**: if the selector can't be installed, Reactor's menu-bar items aren't installed at all, one diagnostic is logged and the failure counted; never MAUI's index dispatch | §7.4.2 MB3; K-9; §7.6 MB3 |
| **C2** E-1's menu path (P1) | **Absence never authorizes release** by itself. Step 0 first measures whether the observer or a Reactor target is asked about **every** genuine in-window drag, menu-preview drags included, on the iPhone and iPad, with a positive control on every run. Reliable: a menu-path session is released only when the menu ended, the observer was never asked about it and (0, 0) agrees; any ask latches "began" for good; an active preview drag is never released (control); a begun drag reading (0, 0) is device-tested. Not reliable: **no menu-path release**; stop and bring the options. The no-menu path is unchanged | §7.4.8 DL2–DL5, DL0; §7.6; §7.7 |
| **C3** Android exit ghosts (P1) | An attached exiting ghost stays **neutralized** (its link `NoId`; departure by the page dispatcher) until its native detaches, then its recorded original is restored to that native | §7.4.6 KO4; §7.6 |
| **C4** "Act on every heading" (P2) | Moved to a **headless replay** of recorded and synthetic headings; no device mutant for it (the devices never ask a non-Tab `ShouldUpdateFocus` ⟨I19b⟩) | §7.6 KA3, `TabOrder_Apple`; §7.0 B6 |

**Revision 1 → revision 2:**

| Item | Revision 2 | Sections | Evidence |
|---|---|---|---|
| **B1** MenuBar command aliasing | Reactor's menu-bar items carry **Reactor's own native commands**: Reactor's selector, a never-reused token in the property list, created by Reactor's handler, so MAUI's index is never consulted. The selector is hosted on the app delegate's class (a method added the first time a page declares a menu bar, `class_addMethod`; nothing replaced) and verifies the token against the live build before it runs anything, upstream of MAUI. MB7 kept as UX only (an open menu over a replacement), with the action/tracking-end order designed for both orders | §7.4.2 MB2–MB7; K-9 | **I18**: MAUI's retained commands execute the new build's item at their index (iPad, after a replacement *and* after navigation); Reactor-owned tokens of a retired build identified on every host; MAUI's selector with a token is inert; a real ⌘-key with nothing focused reaches the added method |
| **B2** Android tap vs long press | Driver input serialized and acknowledged (`REACTOR-SEQ`, an ack file per step), callbacks correlated by touch down-time. CX9 redesigned on **MAUI's `LongPressGestureRecognizer`**: MAUI's shared detector suppresses the same touch's tap natively; Reactor adds no tap suppression (rev 1's rule and Q-C withdrawn). Context click by the native `ContextClick` listener. A native `LongClick` subscription never fires (MAUI's detector takes the touch) | §7.4.1 CX9; K-8 | **I20** a, b, d |
| **B3** Focus-heading provenance | The full transaction (KA3): an echo flag around Reactor's own `becomeFirstResponder`; a pending move refuses every non-echo ask (UIKit re-asks a refused `Next` up to three times, then retries with `First`/`Last`); First/Last acted on only as a Tab wrap from a page endpoint; a posted move is generation-bound, dropped when the page isn't current, recomputed when its target stopped being a candidate. Proven on a **real MAUI page host** (Reactor's `PageViewController` and `ContentView` subclasses). Programmatic focus, navigation and restoration ask nothing. RTL logical. KA ships on Mac Catalyst; **iPadOS (no focus system) is a 🟡 no-op** on positive evidence | §7.4.5 KA2–KA4; K-10 | **I19** |
| **B4** KO3/KO4 conflict | No per-view key listeners: **one page-level key dispatcher** (Reactor's page host's `DispatchKeyEvent`) handles Tab/⇧Tab from excluded views, so MAUI's re-subscribed `KeyPress` (which sets `Handled = false`) is never composed with. Link ownership separated: while the page owns an order, every view's forward link is Reactor's (candidates in the cycle, excluded views neutralized to `NoId`), originals recorded and restored only on final release. Transitions defined | §7.4.6 KO2–KO4; K-11 | **I20** e–h |
| **B5** Focus endpoint vs wrapper | Interaction anchors (outer native) and focus endpoints (the first-responder or focusable descendant) are distinct; endpoints are re-resolved at every decision and move, never cached across a handler or wrapper change | §7.4.5 KA4, §7.4.6 KO8, §7.4.7 | **I19** (a shadow added live: `WrapperView` > `MauiTextField`), **I20** h (`WrapperView` id −1, inner `EditText` keeps id and next) |
| **B6** Unfalsifiable device mutants | CX3/CX4's device mutant invokes a **retained native `UIAction`** (`performWithSender:target:`) with no menu shown; KA's "act on every heading" mutant moves to a **headless replay** of recorded and synthetic headings (revision 3, C4: the devices never ask a non-Tab `ShouldUpdateFocus`, so a device oracle can't catch it); the device keeps programmatic and navigation focus as behaviour checks | §7.6 | **I21** (the retained action runs its handler after the view's removal), **I19** (programmatic and navigation updates ask nothing) |
| **B7** Sub-item enabling | **Withdrawn**: WinUI's records have no `IsEnabled` on `MenuFlyoutSubItemData` or `MenuBarItemData` (`src/Reactor/Core/Element.cs`); §4.2's `MenuBarItemData.IsEnabled` is removed. Enabling is item-level | §7.3, §7.4.1 CX5, §7.4.2 MB5 | WinUI parity |
| Context menu + drag | Terminal and lease asserted after every case; the result is DL (a 4e-1 erratum; E-1 decided: option (b) hardened, DL1–DL6) | §7.4.1 CX7, §7.4.8 | **I21** |
| Perf | Measurement boundaries pinned; an independent in-process comparator for every gated number | §7.7 | — |
| K-4 | The divergence from WinUI's live dispatch documented | §7.8 | — |
| K-5 | Restated as a scope limitation | §7.8 | — |
| K-7 | A "no-op" needs positive native evidence, never an inactive app or a failed instrument | §7.8 | — |

### 7.1 Characterization (I13–I21)

On-demand fixtures in `tests/Reactor.Maui.DeviceTests/DesktopCharacterization.Menus.cs` (I13–I17) and
`DesktopCharacterization.Rev2.cs` (I18–I21; prototypes in `CharacterizationProbes.cs`), run on Mac Catalyst 26.7
(arm64), the iPad "Reactor iPad" 222A93E8 (iPadOS 27.2, `mobile: keys` and touches through XCUITest), the iPhone 18 Pro
FBB64EA5 (iOS 27.0) and Android emulator-5560 (API 37, `adb` keys and taps). Prototypes are labelled; none is product
code. Each fixture asserts only that its instrument works (a positive control) and logs what it measured; the runs' TAP
is in `~/.cache/devruns/4e2/` (`*-c2*` to `*-c8*`).

**Instruments, and where they failed.** Several runs were confounded and redone with the fixture fixed; the confounds
are worth knowing for 4e-2's gates:

- A page whose flow direction was set back to inherit kept its descendants mirrored on Apple (spec 905 A1), which
  confounded every Apple focus case run after an RTL one: each section now mounts a fresh page.
- The iPad's first hardware keys through XCUITest can reach nothing (a whole first sequence stayed on its first
  field); a warm-up key is not always enough. Its later sequences moved as expected.
- On the iPad, after one `⌘⌥` combination through `mobile: keys`, every later key had no effect (an injection
  artifact, as the Mac's held modifiers in §2): `⌥` combinations go last.
- iOS 27's context-menu views have no class name containing "ContextMenu": presentation is read from the delegate's own
  `willDisplayMenu` and `willEnd`, and rows by their labels.
- **Full Keyboard Access on** couldn't be driven: on the iPad (`com.apple.Accessibility FullKeyboardAccessEnabled` through
  `simctl`) buttons and switches became focusable but no XCUITest key had any effect, not even an editor's Tab; on the
  Mac, the shared machine's system "keyboard navigation" setting wasn't changed, and the app-domain default had no
  effect. **FKA on is PENDING-MANUAL.** VoiceOver has no driver on the simulators: **PENDING-MANUAL**.
- On the Mac the app must be active for keys and `BuildMenu`'s own path. Runs c3 and c4–c8 never became active (the
  shared machine's screen), so the Mac's I18 is **void** (skipped, not measured); I19's keys reach the Mac's window
  directly and ran.
- **Android input was asynchronous** in c2–c3 (`run.sh` started `adb input` and returned): `and-c3`'s `Tapped, Tapped,
  LongClick` mixed two touches. From c4 every driver step is **serialized and acknowledged**: the app logs
  `REACTOR-SEQ <id> <op> <args>`, `run.sh` runs the input synchronously and appends `<id>` to the app's
  `files/reactor-acks`, which the app polls before it reads any callback; each callback is tagged with its touch's
  down-time (`d1`, `d2`, …). ⇧Tab is an acknowledged `input keycombination 59 61`; c4's in-process ⇧Tab (a dispatched
  `KeyEvent` with shift meta) moved nothing and is void.
- A touch on an `Entry` that carries MAUI's tap recognizer doesn't focus it (MAUI takes the touch): I20's departure
  cases focus the excluded view by code.
- I19's first "between the refusal and the move" cases (c5) started where UIKit's proposal already matched the order, so
  their hooks never ran and leaked into a later case; c6 starts them where UIKit is refused, and logs that the hook ran.
- I18's `UIApplication.SendAction` with no first responder reaches nobody (`sent False`): sends are made from a focused
  field; real keys are the oracle for "nothing focused".
- c7's disabled probe item used ⌘U; that build's menu had **no Reactor menu at all** (⌘U is the system Underline
  command) and the fixture stopped: c8 uses ⌘Y. See I18e.
- Android c5 logged one `SIGABRT` at the app's exit, after the TAP plan completed; c6 (the same fixture) didn't. Not
  attributed; watched in the gate's Android runs.

**Revision 1's rows (I13–I17).**

| Row | Measure | Mac Catalyst | iPad | iPhone | Android |
|---|---|---|---|---|---|
| **I13a** UIKit's own Tab order (MAUI page: 2×2 entries, a button, a switch, an entry in a scroll view, an editor) | the focused view after each Tab and ⇧Tab | reading order over text inputs only (`canBecomeFocused` false for the button and switch); the scrolled entry is skipped (`deep`, scroll 0); **the editor keeps Tab** (inserts tabs) and keeps ⇧Tab | the same (the focus system is *absent*: `UIFocusSystem` null, `canBecomeFocused` false everywhere, yet text inputs move) | no keyboard | §I14 |
| **I13b** Focus groups and guides | one group per entry named in reverse; one group with priorities; a guide over e2 preferring e4 | **no effect on the order** (groups: e1 e2 e3 e4; the guide: e1 e2 e3 e4); one group with priorities sent Tab out of the group (to the editor) | the same | — | — |
| **I13c** UIKit's order under RTL | a fresh RTL page | **physical left to right** (e1 at the right edge: e1 → e4 → e3 → editor; e2 unreachable forward) | the same | — | §I14 |
| **I13d** An ancestor focus environment of Reactor's own (prototype: a `UIView` two levels above plain `UITextField`s) | does UIKit ask it about a Tab; can it redirect | **asked on every Tab**, `shouldUpdateFocus` with heading `Next`, ⇧Tab `Previous`, a wrap at the ends `First`/`Last`; refusing the update and making the target first responder **redirects**: order t4 t3 t1 cycled t1→t4→t3→t1→t4, ⇧Tab t4→t1; the wrap (⇧Tab from the geometric first field) came as `Last` and went to UIKit's choice (the prototype handled only `Next`/`Previous`); from an excluded field (t2) Tab went to the order's next. A preferred-environment update (`preferredFocusEnvironments` + `updateFocusIfNeeded`) did the same; `requestFocusUpdate(target)` **didn't** (UIKit chose the first field) | asked with `Next`/`Previous` without a focus system; redirect by first responder: **t1→t4→t3→t1→t4, ⇧Tab t1→t3→t4**: the order, both ways; a button in the order (not focusable with FKA off) **stuck** on the field before it | — | — |
| **I13e** Text views and a page with nothing to focus | a Tab in a `UITextView`; Tabs on a label-only page | the text view inserts a tab and never asks the focus system; nothing focused, no error | the same | — | — |
| **I14a** Android's own order | Tab ×6, ⇧Tab ×2 | — | — | — | reading order with **every** focusable view (the button too), wraps; ⇧Tab backwards; **the multi-line editor doesn't keep Tab** (Tab leaves it) |
| **I14b** Next-focus ids against the reading order | e1→e3→e2→e4→e1 | — | — | — | Tab follows the ids; **⇧Tab follows them backwards** (e4 → e2 → e3 → e1 → e4) |
| **I14c** Departure from a view left out (no next, nobody's next), focused by a touch | Tab, ⇧Tab; then a key listener on it (prototype) | — | — | — | the platform's search leaves it to its *geometric* neighbours (here e4, e2); a key listener on it **sees Tab and ⇧Tab** and its `RequestFocus` decides; it never fires while the view isn't focused |
| **I14d** Android's order under RTL | a fresh RTL page | — | — | — | **mirrored**: logical e1 e2 e3 e4 (the platform's search follows the layout direction) |
| **I14e** A second predecessor while every view has a next (run alone) | e1→e2, e3→e2, e2→e4, e4→e1 | — | — | — | **no hang**: Tab from e3 → e2, from e1 → e2; ⇧Tab from e4 → e2, from e1 → e4. The measured ANR (§2 I9) needs a focused view **without** a next |
| **I15a** The menu bar across repeated rebuilds, unchanged | three rebuilds with the same MAUI objects | **kept**, ⌘K fires each time (perform too) | kept, ⌘K fires | no menu bar | none |
| **I15b** Fresh objects | the page's items replaced, then a rebuild, twice | rebuilt with the new titles; ⌘K reaches the fresh item | the same | — | — |
| **I15c** MAUI's retired command index | MAUI's static `MenuFlyoutItemHandler.menus` after a rebuild; a command of the old build executed | the index restarts at 0 on each build: **a retired command executes the new item at its index** (index 1 → `Replaced Two`) | the same | — | — |
| **I15d** Effective enabling | an item in a disabled submenu; an item in a disabled top-level menu | Controls disables the submenu's item itself (`IsEnabled` false); the top-level menu's item stays `IsEnabled` true but **AppKit shows it disabled and its key and a perform do nothing** (MAUI validates the immediate parent); the third level (an enabled submenu's item in a disabled top-level menu) wasn't measured (the c3 run's app never became active) | the submenu's item disabled; the top-level menu's item **not marked** disabled, its key **inert** | — | — |
| **I15e** Navigation and Shell | a pushed page and a Shell tab with menus of their own | **MAUI rebuilds by itself** on push, pop and tab switch; ⌘K reaches the current page's item | the same, lazily (at the next key) | — | — |
| **I15f** Inactive, then active | the page's menus changed while the app is inactive; then activation | the build without an active scene **drops the page's menus**; activation **doesn't rebuild** (menus still missing 2 s later; a rebuild requested then ran without an active scene too: the run's activation didn't take) | — | — | — |
| **I15g** A second window | a second window opened with its own page's menus | the menu bar keeps the first window's menus (no rebuild on open; a requested rebuild still builds the first) | — | — | — |
| **I15h** Cost and coalescing | 8 top-level menus × (15 items + a 10-item submenu), added in one turn | **one** `BuildMenu` 52 ms later; MAUI's `BuildMenu` 15.2 ms; 1.16 MB on the main thread for building 208 MAUI items and the build | one build at the next key; `BuildMenu` 12.9 ms; 1.13 MB | — | — |
| **I16a** MAUI's own context-flyout path | a `MenuFlyout` with a submenu titled `File`, `Edit`, `None`, `42`, `Reactor Sub`, `file`, built by MAUI's handler | **`NullReferenceException`** for every title `Enum.TryParse(UIMenuIdentifier)` accepts, case-sensitively, **numbers included** (`File`, `Edit`, `None`, `42`); `Reactor Sub` and `file` build | **no `MenuFlyout` handler on iOS** (`HandlerNotFoundException`) | the same as the iPad | no handler either (`HandlerNotFoundException`) |
| **I16b** A `UIContextMenuInteraction` of Reactor's own (prototype), its delegate held by the fixture | presented by a secondary click (Mac) or a 1.5 s press; an item performed | menu shown, **built once per presentation**; `Proto Copy` performed | the same (tapped by its row) | the same | — |
| **I16c** Records changed between presentations | rename and insert, replace, clear | each shown at the next open; **clear** (an empty menu): nothing shown (`willEnd` only) | the same | the same | — |
| **I16d** A submenu titled `File`, built by Reactor (`UIMenu.Create`, identifier `None`) | opened, its item performed | shown | **performed** (`File > Proto Deep`) | performed | — |
| **I16e** A secondary-button pointer recognizer beside the menu (Mac) | a secondary click | with Reactor's interaction: **`PointerPressed(Secondary)` and the menu**; with MAUI's own flyout: the menu only (the press swallowed) | — | — | — |
| **I16f** A drag source beside the menu | a long press without movement; a long-press drag | — | both: the menu shown **and** `DragStarting` (UIKit lifts a drag from the menu's preview), no crash | the same | — |
| **I16g** The view removed while its menu is shown | then the row tapped | — | **the row stays shown and its action runs** after the removal (the prototype's epoch guard reported it stale) | the same | — |
| **I17a** A `PopupMenu` on long click (prototype) | a long press, the first item chosen by keys | — | — | — | shown; the item chosen; dismissed |
| **I17b** With a tap recognizer | a long press | — | — | — | **`Tapped` and the menu**: MAUI's tap fires on the release after the long click (§2 I8) |
| **I17c** With a drag source | a long press | — | — | — | **the drag wins**: `DragStarting`, `DropCompleted`, no long click |

**What they establish.**

1. **Apple's Tab order can be owned natively without consuming Tab** ⟨I13d⟩: an ancestor focus environment is asked
   about every Tab and ⇧Tab (heading `Next`/`Previous`, and `First`/`Last` when UIKit wraps), on the Mac with a focus
   system and on the iPad without one, and a refused update followed by `becomeFirstResponder` on the order's next view
   moves focus there, in both directions. UIKit's own knobs (groups, priorities, guides) express no order ⟨I13b⟩. A text
   view never asks: it keeps Tab ⟨I13e⟩. A redirect to a view that can't take focus strands focus ⟨I13d iPad⟩.
2. **The platforms disagree on RTL**: UIKit's own order is physical left to right ⟨I13c⟩; Android's is mirrored ⟨I14d⟩.
3. **Android's ⇧Tab follows forward next-focus ids backwards** ⟨I14b⟩; a key listener on an excluded view decides its
   departure in both directions ⟨I14c⟩; the hang needs a focused view with no next ⟨I14e, §2 I9⟩.
4. **MAUI has no context-menu path on iOS, iPadOS or Android** ⟨I16a, I17⟩, and its Mac path crashes on a submenu
   titled like a built-in menu or a number ⟨I16a⟩ and swallows the secondary press ⟨I16e⟩. A `UIContextMenuInteraction`
   of Reactor's own works on all three Apple platforms, rematerialized per presentation ⟨I16b–d⟩. A menu outlives its
   view's removal and its actions still run ⟨I16g⟩.
5. **The menu bar keeps unchanged objects across rebuilds** ⟨I15a⟩ (revision 0's "a rebuild with reused objects drops a
   custom menu" happened only after MAUI's built objects were changed in place, §2 I6); fresh objects always rebuild
   ⟨I15b⟩; MAUI follows navigation and Shell by itself ⟨I15e⟩; a build made inactive drops the menus and activation
   doesn't rebuild ⟨I15f⟩; a retired command **aliases** to the new item at its index ⟨I15c⟩; MAUI disables through the
   immediate parent only ⟨I15d⟩; rebuilds coalesce, and one costs ≈15 ms for 208 items ⟨I15h⟩.

I17b and I17c measured revision 1's native-`LongClick` prototype with the asynchronous driver; I20 (acknowledged input)
supersedes them: a native `LongClick` never fires beside MAUI's gestures, and MAUI's own long press suppresses the same
touch's tap.

**Revision 2's rows (I18–I21).**

| Row | Measure | Mac Catalyst | iPad | iPhone | Android |
|---|---|---|---|---|---|
| **I18a** MAUI's own commands, retained and executed natively (B1's oracle) | build 1's `UICommand`s kept by the fixture; a replacement build 2, then navigation to a page with build 3; each retained command sent through the responder chain (`UIApplication.SendAction(cmd.Action, null, cmd, null)`) from a focused field | void (the app never became active, c4–c8) | **aliased**: `Maui A1` ran `Maui A2` after the replacement and `Maui A3` after navigation; `Maui B1` likewise (MAUI resolves the property list's index against its index, which restarts per build) | no menu bar | none |
| **I18b** Reactor-owned identity on a prototype item | a `MenuFlyoutItem` subclass whose handler (a `MenuFlyoutItemHandler` subclass registered through the builder) creates the native command itself: a selector of the prototype's and the token `rx:<build>:<item>` in the property list; MAUI's base `CreatePlatformElement` isn't called | void | built into MAUI's menu like MAUI's own items; current tokens arrive with their build; **every retained build-1 token arrives as build 1's** after the replacement and after navigation, so a check against the live build rejects it, on every host below | — | — |
| **I18c** Hosts for the prototype's selector | the app delegate (an `[Export]`, a stand-in a library can't add); a method added at run time to the app delegate's class (`class_addMethod`, an `UnmanagedCallersOnly` implementation); a view inside the page; MAUI's own selector with a token | void | from a focused field all three hosts receive; **with nothing focused, real ⌘J (the export) and ⌘L (the added method) arrive**; the page view is asked only while its descendant is first responder; MAUI's selector with a token runs **nothing** (MAUI's `Int32.TryParse` fails, `MenuFlyoutItemHandler.iOS.cs:51–56`) | — | — |
| **I18d** A handler-based `UIAction` in the menu bar | the prototype item as a `UIAction` whose closure carries its token; a retired one and the current one performed natively (`performWithSender:target:`) | void | both run their own closure: the retired one's token is identified as retired; no key equivalent is possible on a `UIAction` | — | — |
| **I18e** A command created disabled, nothing validating it | ⌘Y on a prototype command created with `UIMenuElementAttributes.Disabled` on the added-method host; then ⌘L again (positive control) | void | **the key still fired**: ⌘Y reached the host with the disabled command's token (and ⌘L after it): the attribute alone doesn't disable a command's key when its action has a target | — | — |
| **I19a** Reactor's focus environment on a real MAUI page | `PageHandler.ViewController` set to a `PageViewController` subclass whose `CreatePlatformView` returns a `ContentView` subclass overriding `ShouldUpdateFocus`/`DidUpdateFocus`; the transaction of §7.4.5 KA3 as the prototype | the host is attached and **asked on every Tab** (`Next`/`Previous`; a wrap as `First`/`Last`); after a refusal UIKit **re-asks** the same `Next` up to 3 times, then retries with `First`/`Last` (also asked for an internal `UIFocusItemWrapper`) within the same key; the order e4 ws e3 e1 cycled both ways, the wrap included | the host attached; no focus system (`UIFocusSystem` null at every key); **most Tabs asked, not all**: c5 3 of 9 moves weren't asked (e3 → e4, e3 → e2, e1 → editor), c6 1 of 10 (⇧Tab e4 → e3); the unasked moves follow UIKit's order | no keyboard | §I20 |
| **I19b** Programmatic focus, navigation, restoration | MAUI `Focus()`/`Unfocus()`, `becomeFirstResponder`, `resignFirstResponder`, a page pushed and popped | **nothing asked** (`did` only); after the pop nothing is focused (no restoration) | the same | — | — |
| **I19c** The target removed between the refusal and the move | Tab from ws (UIKit proposes the editor; refused; the move targets e3), e3 removed before the posted move runs | the move recomputes from the same origin: **e1** | the same | — | — |
| **I19d** A page change between them | a page pushed before the posted move runs | **dropped** (the page isn't current) | the same | — | — |
| **I19e** A wrapper added live (B5) | a `Shadow` set on ws and e3 while the order is live | ws becomes `WrapperView` > `MauiTextField`; the endpoint (the field) keeps first responder; Tab ×5 cycles correctly over the inner fields | the same | — | — |
| **I19f** RTL | a fresh RTL page with the same order | UIKit proposes the physical neighbour (e4 → e3), refused; the order is followed logically | the same | — | — |
| **I20a** Tap + MAUI's `LongPressGestureRecognizer` (popup on `LongPressed`) | acknowledged hold (no keys), later tap, hold then `DPAD_DOWN ENTER`, `performContextClick`, an in-process secondary-button click | — | — | — | hold: `LongPressed` and the popup, **no `Tapped`** for that touch (d1); a later tap: `Tapped` only (d2); keys: item `A Copy` ran (d3); `performContextClick`: the native `ContextClick` listener fired; the in-process secondary click gave `Tapped ×2` (a synthetic event isn't a context click: instrument) |
| **I20b** Tap + a native `LongClick` subscription (rev 1's CX9) | the same | — | — | — | hold: **`Tapped` only, no `LongClick`** (MAUI's detector consumes the touch); keys after the hold reached the other view |
| **I20c** Drag source + MAUI's long press | the same | — | — | — | hold: **`DragStarting`, `LongPressed`, the popup, then `DropCompleted`** (both fire; the drag ends at the release); a later tap: nothing; keys ran `D Copy` |
| **I20d** Reactor's page key dispatcher (prototype: a `ContentViewGroup` subclass overriding `DispatchKeyEvent`, from a `PageHandler` subclass) | attached; the cycle with the dispatcher installed | — | — | — | attached; the cycle e4 → e2 → e1 → w5 → e4 and ⇧Tab back, unaffected |
| **I20e** Departure from an excluded view (e3, MAUI's tap on it), focused by code | no Reactor handling; a view key listener added after MAUI's; after MAUI re-subscribes its `KeyPress`; the page dispatcher | — | — | — | none: Tab → e4 (geometric); listener: Tab → e2, ⇧Tab → e4 (one change each); **after MAUI re-subscribed: Tab → e1 with two focus changes** (the listener moved to e2, MAUI's handler set `Handled = false`, the platform moved again); **dispatcher: Tab → e2, ⇧Tab → e4, one change each**, MAUI's `KeyPress` still subscribed; it consumed exactly `[Tab, ⇧Tab]` |
| **I20f** A non-default original link (e3 → e1, inside the cycle) | ⇧Tab ×2 from w5 with e3's link as is, then neutralized; then restored | — | — | — | ⇧Tab w5 → e1 → e2 **in both** (here the extra predecessor didn't misroute); the restored link read back as e1 |
| **I20g** A wrapper added live (B5) | a `Shadow` on w5 | — | — | — | the outer becomes `WrapperView` (id −1); the inner `EditText` keeps its id (#5) and its next; e1's next still names #5; Tab ×4 cycles over the inner natives; a touch focuses the inner |
| **I21a** A hold without movement on a Reactor drag source, **no menu** (control) | `.OnDragStart` on a label; a 1.5 s hold, released; a test-only trace of the drag side (optional delegate selectors added to MAUI's delegate class for the trace only; its `willEnd`/`didEnd` wrapped to log then call MAUI's) | — | `DragStarting`, `willAnimateLift`, then the touch **ends**, the lift completes at **`Start`** (cancelled), **no `willEnd`, no `didEnd`**: the session stays, the lease held, 11 s later still | the same | §I20c |
| **I21b–d** The same with a Reactor-style context menu (prototype `UIContextMenuInteraction`) | the menu dismissed programmatically; by a real tap outside; its item chosen | — | the menu shown, `DragStarting`, the touch **cancelled** (by the menu), the lift at `Start`, no end: session and lease leaked in all three | the same | — |
| **I21e** A long-press drag with the menu shown first | press 1.2 s, move to a Reactor target | — | the touch cancelled, `sessionWillBegin`, the lift at **`End`**, the menu ended, **dropped**, `onEnd Move`, `willEnd`/`didEnd`; session and lease released | the menu took the touch (the release landed on its row: `Menu Copy` ran); no drag; leaked as I21b | — |
| **I21f** The same without a menu (positive control) | — | — | the touch **cancelled**, `sessionWillBegin`, lift at `End`, dropped, `onEnd`, released | the same | — |
| **I21g** Candidate "the drag never began" signals | at each moment: the 4e-1 window observer's accepted sessions (V4), the source's touch (a passive recognizer), the native drag session Reactor holds (4e-1's `NativeIdentity`): its items and `locationInView(window)` | — | the observer had accepted **nothing** at any moment, even after a real drag began (I21f): no begin evidence; the touch: **ended** only when no drag began and no menu took it (I21a), **cancelled** both when a drag began (I21e, f) and when the menu took it (I21b–d); the native session: 1 item throughout; its location is the touch's while the lift runs, **(0, 0) once a lift completed at `Start`** (I21a–d, at the menu's `willEnd` too) and **the drag's real position at the menu's `willEnd` when the drag began** (I21e: 256, 190) | — (c4–c7: the same touch and observer results; the location sampled on the iPad only, c8) | — |
| **I21h** A retained `UIAction` invoked after its view's removal, no menu shown (B6) | `performWithSender:target:` on the presentation's action, the view removed and the epoch advanced | — | **the handler ran** (reported stale by the prototype's epoch check) | the same | — |

**What they establish** (revision 1's 1–5, then revision 2's):

1. **Apple's Tab order can be owned natively without consuming Tab** ⟨I13d, I19a⟩: an ancestor focus environment is
   asked about Tabs and can redirect by `becomeFirstResponder`. UIKit's own knobs express no order ⟨I13b⟩; a text view
   keeps Tab ⟨I13e⟩. A redirect to a view that can't take focus strands focus ⟨I13d iPad⟩.
2. **The platforms disagree on RTL**: UIKit's own order is physical ⟨I13c, I19f⟩; Android's is mirrored ⟨I14d⟩.
3. **Android's ⇧Tab follows forward next-focus ids backwards** ⟨I14b⟩; the hang needs a focused view with no next
   ⟨I14e, §2 I9⟩.
4. **MAUI has no context-menu path on iOS, iPadOS or Android** ⟨I16a, I17⟩, and its Mac path crashes on a submenu
   titled like a built-in menu or a number ⟨I16a⟩. Reactor's own `UIContextMenuInteraction` works on all three Apple
   platforms, rematerialized per presentation ⟨I16b–d⟩. **A presented or retained action outlives its view and runs**
   ⟨I16g, I21h⟩: the epoch check is the safety, not dismissal.
5. **The menu bar keeps unchanged objects across rebuilds** ⟨I15a⟩; fresh objects always rebuild ⟨I15b⟩; MAUI follows
   navigation and Shell ⟨I15e⟩; an inactive build drops the menus ⟨I15f⟩; rebuilds coalesce ⟨I15h⟩.
6. **MAUI's command identity is an index that restarts per build**, so any retained native command runs whatever item
   now has its index, after a replacement **and after navigation** ⟨I15c, I18a⟩. **A command Reactor creates carries an
   identity MAUI never reads**, which reaches a Reactor-owned host on every dispatch path, keys with nothing focused
   included ⟨I18b, c⟩: the identity can be checked upstream of MAUI.
7. **On a real MAUI page Reactor can host the focus environment** ⟨I19a⟩ through public, overridable MAUI types. Only Tab
   and UIKit's own retries ask; programmatic focus, navigation and restoration never do ⟨I19b⟩. **On the iPad (no focus
   system) the ask is skipped for some Tabs** ⟨I19a⟩: an order there would apply to some keys and not others.
8. **On Android, MAUI's long press composes with its tap natively** (one detector; the same touch's tap is suppressed)
   ⟨I20a⟩; a native `LongClick` never fires beside MAUI's gestures ⟨I20b⟩; a drag source and a long press both fire
   ⟨I20c⟩.
9. **A view-level key listener can't compose with MAUI's** `KeyPress` once MAUI re-subscribes it (a double move); a
   page-level dispatcher sees the key first and composes with nothing ⟨I20e⟩.
10. **Endpoints differ from anchors**: a wrapper (shadow, clip) is inserted around the control live; the focusable
    native is the inner one on both platforms ⟨I19e, I20g⟩.
11. **On Apple a lift that never becomes a drag reports no end** ⟨I21a–d⟩, menu or not; MAUI raises `DragStarting` at the
    lift and only `willEnd` raises its completion, so 4e-1's session and lease leak (§7.4.8). The lift animator's
    completion position separates "never began" from "began" in every case but is a delegate method of MAUI's delegate;
    Reactor-owned reads separate them too: the touch **ended** without a menu, and with a Reactor menu the native
    session's location at the menu's `willEnd` ⟨I21g⟩.

### 7.2 What changes from revision 0

| Revision 0 (§4) | Revision 2 | Evidence |
|---|---|---|
| CM1, CM3: MAUI's `FlyoutBase.ContextFlyout` on the Mac; on iOS "MAUI's `UIMenu`" from the `MenuFlyout` handler | **Reactor builds every Apple context menu itself** (its own interaction, its own `UIMenu`), the Mac included | I16a, I16b–e |
| CM3: Android not supported | **A `PopupMenu` on MAUI's long press and the native context click** (K-1, K-8) | I17, I20a–c |
| CM5: no secondary pointer mask beside a flyout | **Withdrawn**: with Reactor's interaction the secondary press and the menu both happen (WinUI's order) | I16e |
| KN5 (withdrawn in §7.1 of revision 0) | **A focus environment of Reactor's own on the page** on Mac Catalyst (KA); iPadOS 🟡 | I13d, I19 |
| KN3–KN4 (Android) | **The cycle over included views; excluded views neutralized; a page-level key dispatcher** (KO) | I14, I20d–g |
| MB2 "fresh objects on change", MB5 "no workaround" | **Reactor's own native commands, verified at dispatch** (MB2–MB4); replacement for every change; activation rebuild; a hold while tracking (UX) | I15, I18 |
| MB "enabled state in place", `MenuBarItemData.IsEnabled` | **Item-level enabling, baked into Reactor's command; a change replaces** (WinUI's records have no menu or sub-item enabling) | I18e, B7 |
| TT tests: "write \"\"" mutant on device | stale-tip and no-clear device mutants; `IsSet` headless (R11) | — |

### 7.3 API

§4.2 as written, with these changes:

- **`MenuBarItemData` has no `IsEnabled`** (B7): §4.2's `{ public bool IsEnabled { get; init; } = true; }` is removed,
  and `MenuFlyoutSubItemData` gets none. WinUI Reactor's records have neither (`src/Reactor/Core/Element.cs`,
  `MenuBarItemData(string Title, MenuFlyoutItemBase[] Items)`, `MenuFlyoutSubItemData(Text, Items, Icon)`), so WinUI
  source that disables a menu does it item by item, and so does the MAUI renderer. Adding them would add WinUI surface
  (`src/Reactor`), which this phase doesn't touch.
- `MenuFlyoutItemData.IconSource` (MAUI's `ImageSource`) is **menu-bar only**: a context menu shows `Icon` (an image
  file name, `UIImage.FromBundle` on Apple; as built, Android's popup shows no icons, §7.11.9); an `IconSource` in a
  context menu is ignored with one
  diagnostic per app run (K-5).
- No new public members for the focus environment, the key dispatcher, the menu-bar host or the popup: all internal.
  Reactor's page handler, its `PageViewController`/`ContentView` subclasses (Apple) and `ContentViewGroup` subclass
  (Android), and its `MenuFlyoutItem` subclass and handler are registered by Reactor's existing builder extension.
- `KeyboardAcceleratorData` stays MAUI's literal modifiers (AC1).

### 7.4 Rules

#### 7.4.1 Context menus (CX)

- **CX1. One path per platform, Reactor's own.** Apple (Mac Catalyst, iOS, iPadOS): a `UIContextMenuInteraction` Reactor
  creates and adds to the view's **interaction anchor** (its outer native, `ContainerView ?? PlatformView`, §7.4.7), on
  both registries; MAUI's `FlyoutBase.ContextFlyout` is never set on Apple. Android: CX9. Windows: 4g.
- **CX2. Per-presentation materialization.** The interaction's delegate builds a fresh `UIMenu` from the live element's
  records at every `configurationForMenuAtLocation`: `UIAction`s for items, `UIMenu.Create(title, …,
  UIMenuIdentifier.None, …)` for sub-items, an inline `UIMenu` group for separators. Nothing is updated in place, so an
  item change shows at the next open ⟨I16c⟩. No records (or no `ContextFlyout`): a null configuration, no menu ⟨I16c⟩.
  Reactor never calls MAUI's `ToPlatformMenu`, so a `File`, `Edit`, `None` or numeric title presents ⟨I16a, I16d⟩.
- **CX3. Held strongly, retired exactly.** `UIContextMenuInteraction` holds its delegate weakly; Reactor's per-view
  interaction state (4e-1's `Interaction.State`) holds both. Clearing the flyout, unmounting the view and an exit's start
  retire **that instance**: remove the interaction from the native it was added to (recorded at the add, not re-read),
  dismiss its menu, drop both references; a later re-declaration creates a new instance. A change inside a gesture
  dispatch is posted (4e-1's `Interaction.Mutate`), and the posted work names the retired instance. **Dismissal is
  courtesy, not safety**: a presented or retained `UIAction` still runs after it ⟨I16g, I21h⟩, which CX4 handles.
- **CX4. Epoch-bound actions.** Each `UIAction` captures the record it was built from and the view's `InteractionOwner`
  at the presentation (node, rebind generation, handler, native). Invoked, it runs the captured record's `OnClick` only
  if the owner is still current; otherwise nothing (a rebound cell, a removed or exiting view, a replaced native)
  ⟨I16g, I21h⟩. The captured record, not the live one: the user chose what the menu showed (K-4).
- **CX5. Enabled items.** `MenuFlyoutItemData.IsEnabled` false maps to `UIMenuElementAttributes.Disabled` (Android:
  `MenuItem.SetEnabled(false)`). There is no sub-item or menu enabling (B7, §7.3).
- **CX6. Pointer.** A secondary-button `OnPointerPressed` and a context flyout on one view both happen, the press first
  ⟨I16e⟩ (WinUI's order). 4e-1's PT2 is unchanged; Reactor's interaction is never removed by PT2.
- **CX7. Drag beside a menu (Apple).** UIKit's own arbitration: a long press shows the menu after `DragStarting`; a
  drag begins only if the touch moves on the preview (iPad: it begins, the menu ends, the drop lands and the session
  ends normally ⟨I21e⟩; iPhone: the menu kept the touch ⟨I21e⟩). Reactor adds no arbitration. **A menu presentation
  that doesn't become a drag leaks 4e-1's session** ⟨I21b–d⟩: DL (§7.4.8) must ship before or with CX on Apple, and
  `ContextMenu_Apple` asserts the terminal and the lease after every case.
- **CX8. Accelerators in context menus** aren't shown or active (`UIAction`s carry no key; WinUI shows them). Documented.
- **CX9. Android.**
  - **The long press is MAUI's `LongPressGestureRecognizer`**, added through 4e-1's recognizer path (`AddRecognizer`,
    posted during a dispatch) and owned by `Interaction.State` like the tap; `LongPressed` shows a `PopupMenu` anchored
    to the interaction anchor, built from the live records at each show (sub-items as `SubMenu`s, separators as group
    dividers), its items bound to the owner as CX4. MAUI's one detector suppresses the same touch's tap natively
    ⟨I20a: d1 `LongPressed` and the popup, no `Tapped`; d2 `Tapped`⟩, so Reactor adds **no** tap suppression (revision
    1's trampoline rule is withdrawn, and Q-C with it).
  - **The context click** (a mouse's secondary button, API 23) is the native `View.ContextClick` on the anchor, handled
    (consumed) only while a flyout is declared ⟨I20a: `performContextClick` fired it⟩. A real mouse click isn't drivable
    on the emulator (`adb input` has no secondary button; an in-process synthetic event is not a context click ⟨I20a⟩):
    **PENDING-MANUAL** with a mouse, checked in the gate's manual list.
  - **No native `LongClick`**: beside MAUI's gestures it never fires ⟨I20b⟩.
  - **A drag source on the same view: both fire** — `DragStarting`, `LongPressed` and the popup; the drag completes at the
    release (4e-1's terminal runs), the popup stays and its items run ⟨I20c⟩. Revision 1's "the drag wins" (I17c) was
    the native-`LongClick` path. Documented; `ContextMenu_Android` asserts the session's terminal and the lease.
  - **Registries**: the recognizer is MAUI's, so on Android a context flyout joins spec 905 GS1's `NeedsControls` (a
    direct view is replaced by a Controls view, as for 4e-1's gestures); on Apple it doesn't (the interaction is
    Reactor's own on the outer native) (K-8).
  - **Keyboard and inclusion**: MAUI's long press makes the native `Focusable` and maps a confirm key to `LongPressed`
    when the view has no tap recognizer (`GesturePlatformManager.Android.cs:244–250, 270–290`): a view with a context
    flyout becomes keyboard-focusable and Enter opens its menu (with a tap, Enter taps). That is MAUI's behaviour and
    the intended exposure (WinUI opens a context flyout from the keyboard too); KO treats the view as any focusable view.
  - A shown popup is dismissed by CX3's retirement; its items still check CX4 (a click racing the dismissal).

#### 7.4.2 The menu bar (MB)

- **MB1. A page modifier** (§4.2): `PageElement.MenuBar` sets the native page's `MenuBarItems`. Mac Catalyst and iPadOS
  show it; the iPhone and Android keep it inert ⟨§2 I6⟩.
- **MB2. Reactor's own native commands** (B1). Every item Reactor puts in a menu bar is Reactor's `MenuFlyoutItem`
  subclass, whose handler (a subclass of MAUI's public `MenuFlyoutItemHandler`, registered by Reactor's builder
  extension) overrides `CreatePlatformElement` and creates the native command itself, without calling MAUI's base: a
  `UIKeyCommand` when the item has an accelerator, else a `UICommand`; the action is **Reactor's selector**
  `reactorMenuCommand:`; the property list is a **token** (`NSString`, a process-wide counter that never repeats), the
  key of an entry in the window's **live command table** (token → captured record and the build's generation). MAUI's
  index (`MenuFlyoutItemHandler.menus`) never gets an entry for these, and MAUI's `ValidateCommand` and `Execute` ignore a
  non-numeric property list ⟨I18c: MAUI's selector with a token runs nothing⟩. MAUI still builds the menu tree from the
  handlers' platform elements, as for its own items ⟨I18b⟩. Sub-items and top-level menus stay MAUI's (`UIMenu`s carry
  no action).
- **MB3. The host.** The first time a page declares a menu bar, Reactor adds `reactorMenuCommand:` to the **app
  delegate's class** with
  `class_addMethod` (an `UnmanagedCallersOnly` implementation, types `v@:@`), once, only if no class in the delegate's
  hierarchy responds to the selector already. It replaces and overrides nothing and touches no MAUI type (the app
  delegate's class is the app's, derived from MAUI's public `MauiUIApplicationDelegate`). The app delegate ends UIKit's
  responder chain, so it receives the command from a menu click and from a key, with or without a first responder
  ⟨I18c: real ⌘L with nothing focused; sends from a focused field⟩. **It fails closed** (C1): if the method can't be
  added (the selector already exists anywhere in the hierarchy, or `class_addMethod` fails), **Reactor's menu-bar items
  aren't installed** — no page gets Reactor's `MenuBarItems`, so no command of Reactor's exists to dispatch — one
  diagnostic names the cause and an internal counter (`MenuBarHost.InstallFailures`) records it. Reactor never falls back
  to MAUI's index dispatch, whose aliasing ⟨I18a⟩ is what MB2 removes. Accelerators, which live on the menu-bar items,
  are absent with them (documented with the diagnostic).
- **MB4. Verification upstream of everything.** The host reads the sender's token and looks it up in the live table of
  the window the command came from; a token that isn't there (a retired build, a replaced or navigated-away page,
  another window's) **does nothing**; a live one runs its captured record's `OnClick`. Tokens never repeat, so a retained
  command can't run another item on any path: a replacement, navigation, an inactive build, an open menu ⟨I18b⟩. A
  build's table is retired when the build is replaced (MB6) or its page stops being the window's current page; retirement
  removes that build's entries synchronously and nothing else is keyed by them.
- **MB5. Enabling.** The `Disabled` attribute alone doesn't disable a command whose action has a target: ⌘Y still fired
  ⟨I18e⟩ (MAUI's `ValidateCommand` falls to `UIResponder`'s for a non-numeric property list and nothing else validates).
  So a disabled item (`MenuFlyoutItemData.IsEnabled` false) gets the `Disabled` attribute **and the selector
  `reactorMenuCommandDisabled:`, which no responder implements**: UIKit finds no target, so it shows the item disabled
  and its key does nothing (implementation step 1 confirms both on the Mac and iPad; if either fails, the item is left
  out of the build's key path with one diagnostic). The host also refuses a token whose captured record is disabled
  (defence in depth). **An enabling change is a replacement** (MB6). There is no menu or sub-item enabling (B7);
  revision 1's effective-enabling rule and MAUI's immediate-parent check don't apply to Reactor's commands.
- **MB6. Replacement, not mutation.** Any change to a page's menu-bar records replaces the page's collection with **new**
  MAUI objects (clear, then add) in one render, and retires the previous build's table; Reactor never changes a built
  item in place ⟨§2 I6, I15b⟩. An equal render writes nothing: an unchanged collection survives UIKit's rebuilds
  ⟨I15a⟩.
- **MB7. A hold while a menu is tracking (Mac; UX, not safety).** With MB4 a click on an item of a replaced build does
  nothing; MB7 keeps an open menu's items working. While AppKit's main menu is tracking (`NSMenuDidBeginTracking` /
  `NSMenuDidEndTracking` on the default `NSNotificationCenter`), Reactor holds the newest pending replacement (only the
  latest; an equal one is dropped). At the end it **posts** the replacement to the next main-loop turn and keeps the
  shown build's table live until then, so the clicked item's action runs whether AppKit delivers it before the end
  notification or right after it (implementation step 1 records the order; if the action can come later than one turn,
  the table is kept until the action or the next tracking begins, whichever is first). iPadOS has no tracking
  notification: an open menu over a replacement runs nothing (MB4), documented.
- **MB8. Activation.** When a window's scene becomes foreground-active and its current page declares a Reactor menu bar,
  Reactor requests one rebuild (`UIMenuSystem.MainSystem.SetNeedsRebuild()`), coalesced with any other ⟨I15f⟩.
  Conditional on implementation step 1 (K-7): it ships with its mutant failing on a real reactivation, or is recorded
  as a no-op only with positive native evidence that activation already rebuilds.
- **MB9. Navigation and Shell** need nothing: MAUI rebuilds for the current page ⟨I15e⟩; the old build's table is retired
  (MB4).
- **MB10. Coalescing.** One render produces at most one replacement per page; UIKit coalesces the rebuild requests into
  one `BuildMenu` ⟨I15h⟩.
- **MB11. A second window** shows the first window's menus on the Mac ⟨I15g⟩: MAUI's, documented.
- **MB12. Accelerator collisions.** A key equivalent that the system's menus already use (c7: ⌘U, Underline) left the
  build without the Reactor menu at all ⟨I18e, c7⟩. Implementation step 1 confirms the cause on the Mac and iPad; if
  confirmed, Reactor drops a colliding accelerator (keeps the item) with one diagnostic naming it, and AC's tests add the
  case.

#### 7.4.3 Accelerators (AC)

As §4.3.3 (AC1–AC4): an accelerator is part of its item's Reactor command (MB2), so it fires through MB3–MB4 and a
disabled item's accelerator is inert (MB5); collisions as MB12.

#### 7.4.4 Tooltips (TT)

As §4.3.4 (TT1–TT3). The tests change (R11): §7.6. Tooltips attach to the interaction anchor (§7.4.7).

#### 7.4.5 Keyboard navigation on Apple (KA)

- **KA1. The order** is KN1's (WinUI's): `TabIndex` ascending, unset after set, ties in tree order; `IsTabStop(false)`
  excluded; ghosts, invisible and disabled views skipped. A page with no declaration has no Reactor order (KN2) and
  Reactor does nothing on it.
- **KA2. The host and where it runs.** Pages Reactor creates (`PageElement`'s `ContentPage`, `ReactorPage`,
  `ReactorWindow`'s view host) get Reactor's page handler, which sets `PageHandler.ViewController` to Reactor's subclass
  of MAUI's public `PageViewController`, whose `CreatePlatformView` returns Reactor's subclass of MAUI's `ContentView`
  overriding `ShouldUpdateFocus` and `DidUpdateFocus` ⟨I19a⟩. It engages **only where the window has a focus system**
  (`UIFocusSystem.Create(window)` non-null: Mac Catalyst; iPadOS with Full Keyboard Access on, PENDING-MANUAL). On
  iPadOS without one, UIKit skips the ask for some Tabs ⟨I19a: 3 of 9, 1 of 10⟩, so an order would hold for some keys
  and not others: there KA is a **🟡 no-op** with one diagnostic per app run, and UIKit's order stands (K-10). A page
  Reactor didn't create gets no order: 🟡, one diagnostic (Q-A, accepted).
- **KA3. The transaction.** Per host: `pending` (generation, origin view, direction, target, the page) or none, and
  `echo`.
  1. **Echo.** While Reactor's own `becomeFirstResponder` runs, every update passes.
  2. **Pending.** While a move is pending, every non-echo ask is **refused and posts nothing**: UIKit re-asks a refused
     `Next` up to three times and then retries with `First`/`Last` within the same key ⟨I19a⟩; all belong to the
     keystroke the pending move answers.
  3. **Act only on a Tab from this page.** With nothing pending, an ask is acted on only if the page has an order, the
     previously focused item resolves to an endpoint of a view on this page (KA4), and the heading has `Next` or
     `Previous`, or `First`/`Last` (UIKit's wrap at its geometric ends). Everything else passes. Programmatic focus,
     navigation and restoration never ask ⟨I19b⟩, so they pass by construction; an ask with no previous item, an empty
     heading or a previous item off the page passes too.
  4. **Decide.** The target is the order's next (or previous) candidate from the origin (KA6 for an excluded origin). If
     the target's endpoint is UIKit's proposal, pass. Otherwise refuse and post the move with a new generation.
  5. **The posted move** (next main-loop turn): dropped if its generation is superseded, if the host is detached, or if
     its page isn't the window's current page (`Window.Page`, a `NavigationPage`'s `CurrentPage`, Shell's current page,
     the top modal) ⟨I19d⟩; if the target stopped being a candidate (removed, hidden, disabled, excluded, its endpoint
     gone), **recomputed** from the same origin and direction ⟨I19c⟩, dropped if none; then `becomeFirstResponder` on
     the target's endpoint under `echo`. A dropped move leaves focus where UIKit left it.
  6. Never consumes a key, never adds key commands.
- **KA4. Endpoints, not anchors** (B5). A view's **focus endpoint** is the first descendant of its outer native, in
  depth-first order, that can become first responder now (a `UITextField` or `UITextView` inside MAUI's `WrapperView`), or
  that is `canBecomeFocused` with FKA on. Endpoints are resolved at every decision and at the move, never cached across a
  handler, native or wrapper change ⟨I19e: a shadow added live inserted `WrapperView`; the order followed the inner
  fields⟩. Mapping a focus item back to its view walks up from the item to an endpoint of a view on the page.
- **KA5. Candidates can take focus now.** A view is a candidate only if its endpoint exists, is in a window and can
  become first responder (FKA off) or focused (on); a redirect never targets a non-candidate ⟨I13d iPad: stranded⟩.
- **KA6. From an excluded view** (focused by a tap or code), Tab and ⇧Tab go to the next and previous candidates by tree
  position ⟨I13d, I19a⟩.
- **KA7. Platform behaviour kept.** A text view keeps Tab (it never asks ⟨I13e, I19a⟩; WinUI's multi-line `TextBox`
  doesn't, documented). FKA's own keys and VoiceOver aren't Tab headings and pass through (PENDING-MANUAL). The order is
  logical under RTL ⟨I19f⟩; a page without one keeps UIKit's physical order ⟨I13c⟩.

#### 7.4.6 Keyboard navigation on Android (KO)

- **KO1. The order** is KA1's.
- **KO2. The page key dispatcher** (B4). Reactor's page handler creates Reactor's subclass of MAUI's `ContentViewGroup`,
  whose `DispatchKeyEvent` sees every key before the focused view's own listeners and `KeyPress` (an ancestor dispatches
  first) ⟨I20d⟩. It acts only when the page has an order, the key is Tab with no modifiers or with only Shift, and the
  focused view's endpoint is an **excluded** view of this page: it moves focus to the next (Tab) or previous (⇧Tab)
  candidate by tree position (`RequestFocus` on its endpoint) on the key-down, consumes that key's down and up, and
  returns. Everything else goes to `base` unchanged. **No view-level key listener is used**: one added beside MAUI's
  `KeyPress` double-moves once MAUI re-subscribes and sets `Handled = false` ⟨I20e⟩; the dispatcher composes with
  nothing and leaves MAUI's `KeyPress` subscribed ⟨I20e⟩. A page Reactor didn't create: 🟡 (as KA2).
- **KO3. Link ownership.** While a page owns an order, Reactor owns the `NextFocusForwardId` of every view on it that is
  focusable: each candidate's names the next candidate (the last names the first; Android wraps ⟨I14a⟩), generating ids
  where a view has none; **each excluded view's is neutralized to `View.NoId`**, so no excluded view is anyone's
  predecessor or successor. ⇧Tab needs nothing: Android follows the forward ids backwards ⟨I14b⟩. The first write to a
  native records its original link (and that its id was generated), keyed by that native object.
- **KO4. Transitions.**
  - *included → excluded* (`IsTabStop(false)`, hidden, disabled): its link is neutralized (its original stays recorded);
    its predecessor is relinked to its successor; the dispatcher handles its departure.
  - *excluded → included*: linked into the cycle; its predecessor relinked to it.
  - *unmount*: the recorded original is written back to **the native recorded** (not re-read), the entry dropped; its
    neighbours relinked.
  - *exit* (C3): at the exit's start the view leaves the order like an excluded one — its predecessor is relinked to its
    successor and its own link is **neutralized** (`NoId`), original still recorded — and it **stays neutralized while
    its ghost is attached** (spec 905 §3.4.5: the native stays in the tree while it animates out). A ghost that holds
    focus is departed by the page dispatcher as an excluded view (KO2; no per-view listener is needed). When the ghost's
    native **detaches**, its recorded original is written back to that native and the entry dropped; a ghost cancelled
    back into the tree (re-entry) is re-linked as an *excluded → included* transition, its original still recorded.
  - *native or wrapper replacement* (B5): the old endpoint gets its original back; the new endpoint is recorded and
    linked (KO8).
  - *final release* (the page's last declaration removed, the page released): every recorded original is written back,
    once, to its recorded native; generated ids are left (an id on a view is inert).
  Originals are never written back while the view is attached to a page that still owns an order — ghosts included —
  so a non-default original (here e3 → e1) can't add a second predecessor while the cycle is live ⟨I20f⟩.
- **KO5. Focusability** is never written by Reactor (MAUI writes it for its tap and long press, CX9).
- **KO6. Minimal writes.** A change relinks only the views whose next changed (gate premise 7 of §4.7 kept).
- **KO7. RTL.** Logical order (KN7); the dispatcher's tree-position search is logical; Android's own search, mirrored
  ⟨I14d⟩, is never consulted for an excluded view.
- **KO8. Endpoints** (B5): links, ids and the dispatcher's "focused view" are the endpoint's — the focusable descendant
  inside MAUI's `WrapperView`, which keeps its id and link when the wrapper is inserted ⟨I20g⟩ — resolved at each write
  and each key, never cached across a handler or wrapper change.
- **The ANR's shape can't form**: every candidate has a next, every excluded view has none and is departed by the
  dispatcher, and nobody names an excluded view.

#### 7.4.7 Both registries, anchors and endpoints, and spec 905's machinery

- **Anchors and endpoints** (B5): context interactions, popups, tooltips and recognizers attach to the **interaction
  anchor** (`ContainerView ?? PlatformView`, as 4e-1); focus decisions use the **focus endpoint** (KA4, KO8). Both are
  re-resolved after a handler, native or wrapper change.
- **Registries:** context flyouts, tooltips and the order attach on both registries (`DirectView` implements
  `IToolTipElement` for TT1; Android's context flyout replaces a direct view by GS1, K-8); the menu bar is a page's.
- **Ownership epochs** (4e-1 §3.3.5): context-menu actions (CX4), popup items (CX9), menu-bar commands (MB4, by token)
  and the focus environment's posted moves (KA3) are bound to the owner or generation they were made under.
- **Deferred cleanup targets the retired instance** (4e-1's final round): CX3's interaction, MB4's build table and KO4's
  recorded natives are retired by the instance recorded, never by "whatever is keyed there now".
- **Exits** (spec 905 §3.4.5): at an exit's start the context interaction or popup is retired (CX3), the tooltip cleared
  and the view leaves the order (KA, KO4).
- **Recycled cells:** the interaction and recognizer stay on the native across a rebind; the menu reads the rebound
  element's records at the next presentation; an action from before the rebind does nothing (CX4).
- **Inclusion** (spec 905 AX5): unchanged; Android's long press adds MAUI's focusability and confirm-key action (CX9).

#### 7.4.8 DL: a lift that never becomes a drag (4e-1 erratum, Apple; decided, E-1)

**The defect** ⟨I21a–d, iPhone and iPad⟩. MAUI raises `DragStarting` from `itemsForBeginningSession`, at the lift. When
the lift is cancelled — the finger released without movement, or a context menu takes the touch — UIKit calls neither
`dragInteraction:session:willEndWithOperation:` nor `didEndWithOperation:`, so MAUI never raises `DropCompleted`. 4e-1's
session and the source's lease stay (the inactivity diagnostic reports it after 60 s and never releases), and **S1
refuses every later lift of that source** (a long press on any Reactor drag source disables its dragging until the view
is remounted). 4e-1's window observer (V4) never sees such a session ⟨I21g⟩. Android isn't affected (its drag ends at the
release ⟨I20c⟩).

**Decided (E-1, 2026-12-06): option (b), hardened as DL1–DL6 below; not (a).** It is a 4e-1 defect fixed in 4e-2's PR,
in its own commit, and recorded as an addendum to the 4e-1 gate report (`docs/reports/2026-12-06-phase-4e1-interaction.md`,
written with the fix). The analysis that led to it follows the rules.

- **DL1. No menu: the source's own touch.** A passive recognizer of Reactor's on every Apple drag source's interaction
  anchor (cancels nothing, delays nothing, recognizes alongside everything, never recognizes), owned by
  `Interaction.State` with the drag source and retired with it (the exact instance). When the touch that started a live
  session **ends** — not cancelled — before any end was reported, no drag began ⟨I21a; a drag that begins cancels the
  touch, I21e–f⟩, unless DL2 says otherwise: the session is **latched as cancelled** (`None`, `WasCancelled`) and its
  cleanup deferred, through 4e-1's normal terminal (`Latch` → posted `RunTerminal`), so `onEnd` runs once, the lease and
  the S1 slot are released, and a later `DropCompleted` from MAUI is idempotent. Keyed by the session instance, never "the
  source's current session".
- **DL2. Positive evidence that a drag began wins, always; absence never authorizes release by itself** (C2). 4e-1's
  window observer records **every** `canHandleSession:` ask it gets, by the native drag session it carries
  (`LocalDragSession`, held by object as S2's `NativeIdentity`), **whether it accepts or declines**; any Reactor target's
  `DragOver`, `DragLeave` or `Drop` records the same identity. **Any ask latches "began" for that session, for good**
  (until its terminal). A session seen is never treated as not-begun, by DL1 or DL3: it waits for MAUI's end (or 4e-1's
  existing paths). The *absence* of an ask is evidence only if DL0 proves the asks reliable: I21g read the observer's
  *accepted* set as empty even during genuine drags, so "not accepted" means nothing, and "not asked" is unmeasured.
- **DL0. Step 0 measures the evidence first** (before any other 4e-2 implementation, DL included). On the iPhone and
  iPad, with real touches, for every genuine in-window drag — a plain long-press drag, a drag from a Reactor menu's
  preview, a drag that begins over a Reactor drop target, over a plain-MAUI drop target and over a native text field,
  each dropped and each cancelled — record whether the observer or a Reactor target was asked about that native session,
  and **when** relative to the menu's end. A positive control on every run (a plain drag over a plain area: asked) and
  every case repeated (5×). The asks are **reliable** only if every genuine drag in every case was asked, and every
  menu-preview drag was asked before its menu ended.
  - **Reliable** → DL3 as written.
  - **Not reliable** (any genuine drag unasked, or a preview drag asked only after the menu's end) → **no menu-path
    release at all**: DL3 is not built, the menu case stays the bounded-retention residual, and implementation **stops**
    and brings the options with the evidence to the orchestrator before anything else is built. DL1 (no menu) is
    unaffected either way.
- **DL3. With a Reactor menu on the source** (only if DL0 found the asks reliable; the touch is cancelled whether or not
  a drag begins ⟨I21b–e⟩): when the menu ends (posted from `willEnd`'s animation completion, so a begun drag has been
  routed), a live session of that source that started during this presentation is released by DL1's terminal **only if
  all three hold**: (i) the menu ended, (ii) neither the observer nor a Reactor target was ever asked about its native
  session (DL2), and (iii) the corroborating reading agrees — its native drag session's `locationInView(window)` is
  exactly (0, 0) ⟨I21g: (0, 0) after a cancelled lift; the drag's point after a begin⟩. **An active preview drag is never
  released by this rule** (its ask latched "began"), whatever its location reads — including a begun drag that reads
  (0, 0), which is device-tested.
- **DL4. Disagreement keeps the lease.** Unasked but not (0, 0), or (0, 0) but asked: nothing is released; one diagnostic
  per occurrence (`Reactor: drag session <id> ended its menu without evidence either way; kept`) and an internal counter
  (`DragSessions.UndecidedMenuLifts`) that the device fixtures read and log, so a disagreement surfaces in every device
  run. The session then waits for MAUI's end or 4e-1's inactivity diagnostic, as before DL.
- **DL5. The (0, 0) reading only corroborates.** It is undocumented UIKit behaviour: a device-gated premise (iPhone and
  iPad, every gate run) with its own mutant, and never the sole reason to release.
- **DL6. No runtime technique on MAUI's types**: not (a); nothing is added to MAUI's private delegate class. Android is
  unchanged (its drag ends at the release ⟨I20c⟩).

**Signals measured** ⟨I21g⟩:

| Signal | Lift cancelled, no menu | Menu took the touch | A drag began |
|---|---|---|---|
| the lift animator's completion position (`dragInteraction:willAnimateLiftWithAnimator:session:`, a delegate method MAUI doesn't implement) | `Start` | `Start` | `End` |
| the source's touch (a passive Reactor recognizer) | ended | cancelled | cancelled |
| 4e-1's window observer | nothing | nothing | nothing (at the begin) |
| the native drag session's `locationInView(window)` (Reactor holds it, 4e-1's `NativeIdentity`) | the touch's point at the touch's end (the lift still running), (0, 0) after the lift completed | (0, 0) at the menu's `willEnd` | the drag's point at the menu's `willEnd` |

**Options** (for the orchestrator; none built):

- **(a) The lift completion, by adding the optional delegate method** to the class of MAUI's drag delegate
  (`class_addMethod`, only if the class doesn't respond already; a new selector, no `isa` change, no override, MAUI's
  methods and the object's identity untouched). Exact in every row. It touches MAUI's private class at run time, the
  category §3.8.10 rejected in its `isa` form (c); UIKit may cache a delegate's responses when it is set, so the method
  must be added before the first drag interaction exists. If MAUI ever implements the selector, `class_addMethod`
  returns false and Reactor falls back to (b).
- **(b) Reactor-owned reads only.**
  - *Without a Reactor menu on the source*: a passive touch recognizer on every Apple drag source's anchor (cancels
    nothing, delays nothing, recognizes alongside everything, never recognizes). A live session whose starting touch
    **ended** — not cancelled — before MAUI reported an end never began: its terminal is posted (cancelled, `None`),
    once, for that session's instance ⟨I21a; a drag that begins cancels the touch, I21f⟩.
  - *With a Reactor menu on the source* (the touch is cancelled either way ⟨I21b–e⟩): at the menu's `willEnd` (the
    work posted from it), a live session of that source that started during this presentation, whose native drag session's
    location in its window is exactly (0, 0), never began: its terminal is posted the same way ⟨I21g: (0, 0) after a
    cancelled lift, the drag's point after a begin⟩. The (0, 0) reading is UIKit behaviour, not documented API: a gate
    premise on the iPhone and iPad (no drag driver on the Mac, 4e-1), with a mutant (§7.6, DL).
  Reactor-owned, no runtime technique; the menu half rests on an undocumented reading.
- **(c) An upstream MAUI fix**: MAUI's `DragAndDropDelegate` implements `willAnimateLiftWithAnimator:session:` and
  raises `DropCompleted` (cancelled) for a lift completed at `Start`. Filed in any case; until it ships, (a) or (b).
- **(d) Decline the ambiguity**: on a view that is both a Reactor drag source and has a Reactor context menu, Reactor's
  menu returns no configuration for a long press (a secondary click still opens it on the Mac and on the iPad with a
  pointer), and (b)'s touch rule covers the rest. A behaviour loss; listed for completeness.

**Analysis before the decision** (kept for the record): (b) was recommended with (c) filed upstream; the decision
hardened it (DL2's positive evidence first, DL0's reliability measurement, DL3's three-condition release, DL4's kept
lease on disagreement) and refused
(a). Either way the terminal is posted (never run inside UIKit's dispatch), idempotent with MAUI's own `DropCompleted`,
keyed by the session instance, and S1 is unchanged. This is 4e-1 product code (`DragSessions`, `InteractionPort`) in
`src/Reactor.Maui`, not `src/Reactor` or `src/Reactor.Core`. The upstream issue (c) is in §5's list, pending approval.

### 7.5 Census and inventory

As §4.5: four keys (`ContextFlyout` structure case, `ToolTip` matrix case, `TabIndex` and `IsTabStop` named with mutation
evidence), floor 61; `PageElement.MenuBar` in the element census; spec 902's rows: context menus ✅ Mac Catalyst, iOS,
iPadOS, Android; MenuBar ✅ Mac Catalyst, iPadOS; tooltips ✅ all four; accelerators ✅ Mac Catalyst, iPadOS; keyboard
navigation ✅ Android, ✅ Mac Catalyst with Reactor's pages, 🟡 iPadOS (no focus system, KA2), 🟡 pages Reactor didn't
create, FKA on and VoiceOver PENDING-MANUAL.

### 7.6 Tests, with the mutant each must catch

**Headless** (`tests/Reactor.Maui.Tests`, through ports as 4e-1's `InteractionPort`; every zero or no-match oracle has a
positive control in the same test):

| Test | Oracle | Mutants |
|---|---|---|
| CX2 materialization | the port's presentation builds a menu from the live records each time (counted); an empty or cleared flyout gives a null configuration (after a non-null positive control); `File`, `Edit`, `None` and `42` sub-items build as plain titles | build once and reuse; route titles through a MAUI-like identifier parse |
| CX3 retirement | clear, unmount and exit retire the instance recorded at the add (removed from that native even after a handler change); a re-declaration creates a new one; no reference held after retirement (GC probe); a change inside a dispatch is posted and names the retired instance | remove from the current native; hold the delegate weakly; retire by lookup |
| CX4 epochs | an action built before a rebind, a removal, an exit or a native replacement runs nothing; one built after runs the captured record (positive control); the captured record, not the live one | run the live record; drop the owner check |
| CX9 Android | `LongPressed` and a context click show the popup built from the live records; the long press is MAUI's recognizer, added and removed through the posted path; the context click consumed only while a flyout is declared; items owner-bound; with a drag source, the session's terminal runs and the lease is released at `DropCompleted` | a native `LongClick` path; consume the context click with no flyout; read stale records; no owner check |
| MB2 commands | every menu-bar item Reactor builds is created by Reactor's handler with `reactorMenuCommand:` and a fresh token; MAUI's index gains no entry (read through the port); tokens never repeat across 10 000 builds | call MAUI's base `CreatePlatformElement`; reuse tokens per build (index-like) |
| MB3 host | `class_addMethod` attempted once, only if nothing responds; on failure (the port simulates "already responds" and "add failed") **no Reactor menu-bar item is installed** (the page's `MenuBarItems` untouched, no MAUI `MenuFlyoutItem` created), one diagnostic, `InstallFailures` incremented; on success the items install (positive control) | **fallback to MAUI's path** (items installed through MAUI's handler and index); add over an existing implementation; add on every start; no diagnostic; no count |
| MB4 verification | a retained command of a replaced build, of a navigated-away page and of another window runs nothing; the current build's runs its captured record (positive control); a retired build's entries are removed synchronously at retirement and a new build's identical item gets a different token | look up by item position (index); keep a retired table; run the live record |
| MB5 enabling | a disabled item's command has the unhandled selector and the attribute; the host refuses a disabled record's token; re-enabling is a replacement | attribute only; host check off; in-place enabling |
| MB6 replacement | text, structure, accelerator and enabling changes replace with reference-new objects and retire the table; an equal render writes nothing (positive control: a text change does) | update in place; replace every render |
| MB7 tracking | a replacement during tracking is held, the latest applied once, posted after the end; the shown table stays live until it applies; an action delivered before the end and one delivered right after it both run (positive control: one after the apply runs nothing) | apply immediately; apply synchronously at the end (the post-end click lost); apply every pending one |
| MB8 activation | a scene activation with a Reactor menu bar requests exactly one rebuild; without one, none (positive control: with) | no request; a request without a menu |
| AC1–AC2 | as §4.6; MB12's collision case if step 1 confirms it | as §4.6 |
| TT1–TT2 (R11) | Controls: on `null` and `""` the property is **unset** (`IsSet(ToolTipProperties.TextProperty)` false), after a set that read back (positive control); direct: `IToolTipElement.ToolTip` follows with one remap | write `""` instead of clearing; force Controls |
| KA order | WinUI's sort (as §4.6's "Tab order") | as §4.6 |
| KA3 transaction | through a focus-update port with UIKit's recorded sequences replayed (I19a's re-asks and `First`/`Last` retries, the `UIFocusItemWrapper` asks) **plus synthetic non-Tab asks** (headings `Up`, `Down`, `Left`, `Right`, none; a previous item off the page; no previous item), each with an order whose next differs from the proposal, so acting would refuse: only Tab headings from a page endpoint are acted on; an echo passes; while pending every ask is refused and nothing new posted; a superseded move does nothing; a move whose page isn't current is dropped; a move whose target stopped being a candidate recomputes; a proposal equal to the order's passes; no order: always pass | **act on every heading** (a synthetic non-Tab ask refused: C4's home for this mutant); act on the echo; post a move per re-ask; skip the page check; move to the stale target |
| KA4 endpoints | a wrapper inserted between decisions: the decision and the move use the inner endpoint; mapping a focus item to its view walks up | cache the endpoint; map by the outer native |
| KA2 platform gate | engaged only with a focus system; without one a single diagnostic and no host decisions | engage without a focus system |
| KO2 dispatcher | only Tab/⇧Tab (no other modifiers) on an excluded focused endpoint are handled, down and up consumed, the target the next/previous candidate by tree position; everything else to `base`; no view key listener is ever added | handle on included views; consume other keys; add a view listener |
| KO3–KO4 links | over random orders, exclusions and transitions (included↔excluded, unmount, exit, wrapper replacement, final release): each candidate one next and one predecessor; every excluded view `NoId`; originals restored only on final release or the view's own departure, to the recorded native; minimal relinks; `Focusable` never written | restore originals while owned (the second predecessor); restore to the current native; leave an excluded view's original link; relink all |
| KO4 exit ghosts (C3) | a view with a **non-default original link** (to a candidate) exits: at the exit's start its link reads `NoId` and its predecessor names its successor; **⇧Tab and Tab while the ghost is attached** follow the cycle with one predecessor per candidate (the port's backward search over forward ids, I14b's rule); a focused ghost departs by the dispatcher; at its native's detachment the original is restored to that native (and only then); a re-entering ghost re-links | **restore at the exit's start** (⇧Tab misrouted through the ghost's original link while attached); restore to the current native; never restore |
| DL1 no menu | a live session whose starting touch ended (not cancelled) runs its terminal once, posted, cancelled, `onEnd` once, lease and S1 slot released, then a new lift of the source starts (positive control); a cancelled touch releases nothing; MAUI's later `DropCompleted` is idempotent; the terminal targets the session instance (a second session of a re-created source untouched) | no touch rule (the leak); release on a cancelled touch; run inside the dispatch; end "the source's current session" |
| DL2 evidence | a session the observer was asked about — accepted **or declined** — or a Reactor target saw is never released by DL1 or DL3, even with an ended touch or (0, 0); one ask latches "began" for good (later asks or their absence change nothing); the record dies with the terminal (an ended identity can't mark a new session, S2's handle-reuse seam) | count only accepted asks; ignore target visits; un-latch; **release without observer evidence (DL-a)**: with the DL0 switch off (asks unreliable), the menu path releases |
| DL0 switch | with the asks marked unreliable, a menu-path session is never released, whatever the reading (positive control: reliable, unasked and (0, 0) releases) | release on the menu path while unreliable |
| DL3 menu | at the menu's end, with DL0 reliable: unasked and (0, 0) → released; asked and (0, 0) → kept (the begun drag that reads (0, 0)); unasked and a real point → kept; a drag asked during the menu and still active at its end → kept; only sessions that started during this presentation | **(0, 0) as the sole criterion (DL-b)**: the asked case releases; release at `willEnd` before routing; release sessions from before the presentation |
| DL4 disagreement | each disagreement logs one diagnostic and increments `UndecidedMenuLifts`; agreement increments nothing (positive control: a forced disagreement does) | silent disagreement; release on disagreement |
| Census, names | as §4.6 | as §4.6 |

**Device** (`DesktopFixtures`, both registries where a registry matters; real input where drivable; every zero or
no-match check paired with a positive control in the same fixture; no assertion retries, only a driver's "reached
nothing" retried with its reason logged; Android input acknowledged and correlated by down-time, §7.1):

| Fixture | Devices | Oracle | Device mutant (what must turn it red) |
|---|---|---|---|
| `ContextMenu_Apple` | Mac (secondary click), iPhone, iPad (long press) | I16b–d through Reactor: presented, an item performed runs its record, changes shown at the next open, clear shows nothing (after a shown positive control), `File` and `42` sub-items present and perform; I16e's press and menu both; **after every case the drag source's session ended and its lease released** (I21's cases: menu dismissed programmatically, by a tap outside, an item chosen, a drag from the preview where the platform allows one); **a retained native `UIAction` performed with `performWithSender:target:` after its view's removal, with no menu shown, runs nothing** (B6) | build once (stale menu); **no epoch check** (the retained action runs: I21h's oracle, independent of dismissal); DL off (the session and lease stay) |
| `DragLift_Apple` (DL) | iPhone, iPad | Reactor drag sources, real touches: **a hold released without movement, then a later drag of the same source starts and drops** (`onEnd` once for each; lease released); **a Reactor menu takes the touch (dismissed; an item chosen), then a later drag of the same source works**; **a drag from the menu's preview that really drops completes and releases normally** (iPad; the iPhone's menu keeps the touch ⟨I21e⟩: logged, not asserted), and **is never released while active** (its lease held and no `onEnd` before the drop, sampled at the menu's end); **a begun preview drag held at the window's origin while the menu ends** (location (0, 0)): kept, `onEnd` only at its own end (if the driver can't place the touch at exactly (0, 0), the case is logged void with the reading, never counted as a pass); DL0's measurement repeated as the gate's premise (every genuine drag asked; the plain-area positive control asked); `UndecidedMenuLifts` read and logged after each case | no DL (the later drag refused by S1); **DL-a** release without observer evidence (the preview drag released at the menu's end, before its drop); **DL-b** (0, 0) as the sole criterion (the origin-held drag released) |
| `ContextMenu_Android` | Android | I20a–c through Reactor, acknowledged: a hold shows the popup and runs no `Tapped` for that down-time; a later tap does (positive control); an item by keys runs its record; `performContextClick` shows it; with a drag source both fire and the session's terminal runs, lease released | a native `LongClick` path (nothing shows); Reactor-side tap suppression on (the later tap lost) |
| `MenuBar_Lifecycles` | iPad; Mac if active (else PENDING-MANUAL) | I15a, b, e: unchanged rebuilds keep the menu, replacements show and fire, push/pop/Shell follow; **retained native commands of a replaced build, of a navigated-away page and (Mac) of a build replaced while a menu tracks, executed with `UIApplication.SendAction`, run nothing; the current build's command run the same way fires** (B1's oracle); a disabled item's key is inert, then enabled and firing; MB8 after a real reactivation; MB10's coalescing | look up by index (a retained command runs the new item: I18a's alias); no activation request |
| `Accelerators` | iPad; Mac if active (else PENDING-MANUAL) | every accelerator fires its live callback once; a disabled one doesn't, with a firing positive control after it | attribute-only disabling (I18e: the key fires) |
| `ToolTip_Readback` | all four | set, update (the new text read back), clear (nothing read back after a set positive control), both registries | **stale tip**; **no clear** |
| `TabOrder_Apple` | Mac | the declared order with `TabIndex` reversing reading order, both directions, the wrap, from an excluded field, an RTL page in logical order, an editor keeping Tab, a non-candidate skipped, a wrapped entry (shadow) and a wrapper added live, the target removed before the move (recomputed), a page pushed before the move (dropped); programmatic focus (`Focus`, `becomeFirstResponder`), push and pop: the focused view and the `did` sequence equal a control page without the host (a behaviour check; these updates ask nothing ⟨I19b⟩, so they catch no decision mutant); a page without declarations exactly UIKit's order | post per re-ask; cache endpoints (the wrapper case strands); skip the page check (the page-pushed case moves) — "act on every heading" is headless only (C4) |
| `TabOrder_iPad` | iPad | the 🟡: no focus system, the diagnostic logged once, UIKit's order unchanged (the order equals a page without declarations: positive control the declared order on the Mac fixture) | engage without a focus system (the order differs from UIKit's on some keys) |
| `TabOrder_Android` | Android | the order both directions; departure from an excluded view (focused by code) by Tab and ⇧Tab with **one focus change each**, MAUI's `KeyPress` subscribed on it and re-subscribed by a recognizer change in the fixture; a non-default original link restored only on final release; **an exiting ghost with a non-default original link: ⇧Tab and Tab while it is attached follow the cycle, its link reads `NoId`, and after its detachment the original reads back**; a wrapper added live; RTL logical; **the ANR repro must not hang** (each key's result logged before the next; a 5 s watchdog per key) | a view key listener instead of the dispatcher (two focus changes after MAUI re-subscribes: I20e); restore originals while owned; restore a ghost's original at the exit's start |

### 7.7 Gate premises and performance

1. **Context menus:** `ContextMenu_Apple` on the Mac, iPhone and iPad; `ContextMenu_Android` on Android;
   `DragLift_Apple` on the iPhone and iPad with DL-a and DL-b killed, DL0's asks reliable on every run (else the menu
   path isn't built and the residual is documented), the (0, 0) premise holding and `UndecidedMenuLifts` logged; the Android context click by a real mouse PENDING-MANUAL.
2. **Menu bar:** `MenuBar_Lifecycles` on the iPad, and on the Mac if the shared Mac lets the app become active during
   implementation. If it still won't, the iPad's evidence (the same UIKit menu system) stands in, the Mac's menu-bar rows
   are **PENDING-MANUAL**, and the gate report doesn't claim them as passed (K-7); the step-1 measurements of MB5, MB7
   (action order, Mac only, so PENDING-MANUAL with it), MB8 and MB12 recorded.
3. **Accelerators:** every accelerator fires its live callback exactly once; disabled ones don't.
4. **Tooltips:** `ToolTip_Readback` on all four with both mutants failing; shown by a hover: PENDING-MANUAL (Mac, iPad).
5. **Tab order:** `TabOrder_Apple` (Mac), `TabOrder_iPad` (the 🟡's evidence), `TabOrder_Android`; FKA on and
   VoiceOver PENDING-MANUAL with the checklist in the gate report.
6. **Inclusion unchanged:** spec 905's `Inclusion_Readback` with a tooltip, a context flyout and an order on its views.
7. **Performance.** Every gated number has a pinned boundary and an independent comparator measured in the same process,
   same build, interleaved (A, B, A, B, 5 pairs, median); allocations by `GC.GetAllocatedBytesForCurrentThread()`
   around the boundary, on the main thread:
   - **the unanimated tree** within tolerance of the 4e-1 head (paired, rule 1);
   - **menu bar replacement** (I15h's shape: 8 menus × (15 items + a 10-item submenu), every item text changed in one
     render). *Boundary*: from Reactor's menu-bar diff entry to the return of its last write to `MenuBarItems`, which
     includes building the new MAUI objects and Reactor's handlers' commands; MAUI's `BuildMenu` excluded (measured
     separately by the device-test app's `BuildMenu` override and reported). *Comparator*: the same replacement written
     by hand in the fixture with plain MAUI (`Clear`, new `MenuBarItem`/`MenuFlyoutItem`s, `Add`), measured with the same
     boundary. *Gate*: time ≤ comparator × 1.25 + 0.5 ms and bytes ≤ comparator × 1.25 (Reactor's handler builds the
     native command MAUI's would; the margin covers diffing and the token table); at most one `BuildMenu` per render;
   - **an equal render** allocates 0 bytes inside the menu-bar diff (boundary: the diff entry to its "no change"
     return; comparator: an empty method measured the same way, for the counter's floor);
   - **context-menu presentation** (50 items, 2 submenus). *Boundary*: `configurationForMenuAtLocation` entry to its
     return, including the `UIMenu` tree. *Comparator*: the same 50 `UIAction`s and menus created directly in the
     fixture. *Gate*: ≤ comparator + 1 ms (Mac, iPhone), reported per presentation;
   - **Tab order** (200 entries all declaring `TabIndex`, reversed by a render): Android writes ≤ the views whose
     neighbours changed (counted through the port); per-Tab decision time on the Mac (boundary: `ShouldUpdateFocus`
     entry to return; comparator: the same override returning true without a decision) reported, and headless the
     decision's operation count is O(log n) after an O(n) sort per render;
   - **feature-path measurements kept** from revision 1 (the menu-bar build cost, I15h; the coalescing count).
8. **WinUI unchanged:** nothing under `src/Reactor` or `src/Reactor.Core`.

**Implementation order:** (0) DL0's measurement, before anything else; if the asks aren't reliable, stop and report
the options with the evidence; then DL (4e-1's erratum: DL1, and DL3 only if reliable; its own commit and tests, and the
4e-1 gate report's addendum); (1) the measurements the design
leaves open: MB5's unhandled selector (disabled shown and inert), MB7's action/end order, MB8 with a real reactivation,
MB12's collision, the Mac's I18 on an active Mac (else PENDING-MANUAL, gate premise 2), the iPad with FKA on (does a
focus system appear); (2) CX on Apple,
(3) CX9, (4) MB, (5) TT, (6) KO, (7) KA.

### 7.8 Decisions

Accepted in the review: K-2, K-4, K-5, Q-A to Q-D. Revised or new:

- **K-1. Android context menus ship** (a `PopupMenu`, CX9) — now on MAUI's long press and the native context click (K-8).
- **K-2. Apple context menus are Reactor's own on all three platforms** (accepted).
- **K-3. Apple's Tab order is native integration on Mac Catalyst** (KA), through a page focus environment proven on a
  real MAUI page host ⟨I19⟩; iPadOS is K-10.
- **K-4. The capture rule** (accepted): context-menu and popup actions run the record captured at presentation, and a
  menu-bar command the record captured at its build. **Divergence from WinUI, documented:** WinUI's `MenuFlyoutItem` is a
  live control; a re-render updates it in place and a click raises whatever `Click` handler the item has at that moment,
  so a click on an open WinUI menu runs the *current* callback (and, if the item was removed, nothing). Reactor runs the
  callback the user saw when the menu was built: an item re-rendered with a new `OnClick` while its menu is open runs
  the old one (context menus), or nothing once the build is replaced (menu bar, MB4; on the Mac MB7 keeps the shown build
  live while it tracks). Never another item's.
- **K-5. `IconSource` is menu-bar only** (accepted) — **a scope limitation of this phase, not a platform impossibility**:
  MAUI's image services are asynchronous and a context menu is built synchronously per presentation; a later phase can
  resolve `IconSource` ahead of the presentation (a cache filled at render) and lift it. Context menus take `Icon` file
  names.
- **K-6. Android departure by the page key dispatcher** (KO2), never by an excluded view's next-focus id and never by a
  view key listener ⟨I20e⟩. Reactor writes the candidates' forward links rather than overriding `FocusSearch` on its
  page view group: Android's Tab and ⇧Tab already follow `NextFocusForwardId` both ways ⟨I14b⟩ (so one link per candidate
  is all the order needs, and focus search stays the platform's for everything else), while an override would answer
  for every focus search in the page, arrows and the platform's own restoration included. Not characterized further
  (PR #27's review: keep, record why).
- **K-7. Conditional rules need positive native evidence.** MB5's unhandled selector, MB7's ordering, MB8 and MB12 each
  ship confirmed with their mutant failing, or are recorded as a no-op **only with positive native evidence** that the
  platform already does it (for MB8: a menu present after a real reactivation without Reactor's request, with a
  positive control that the inactive build dropped it). An inactive app, a skipped run or a failed instrument is never
  evidence of a no-op (the Mac's void I18 is such a case: the Mac's MB rows wait for an active run, else stay PENDING-MANUAL with the
  iPad's evidence standing in, gate premise 2).
- **K-8. Android's context flyout rides MAUI's gestures.** The long press is MAUI's `LongPressGestureRecognizer` (its
  detector already arbitrates with the tap ⟨I20a⟩), so the flyout joins GS1's `NeedsControls` on Android only;
  consequences (focusable, Enter opens the menu) documented in CX9.
- **K-9. The menu-bar host is a method added to the app delegate's class.** Alternatives: (i) an opt-in
  `ReactorMauiApplicationDelegate` base class exporting the selector (no run-time addition, but every app's
  `AppDelegate` must change, and an app that doesn't gets MAUI's aliasing); (ii) a host in the page's responder chain
  (Reactor's page view controller): asked only while focus is inside the page ⟨I18c⟩, so a click with nothing focused
  would do nothing; (iii) `UIAction`s: no key equivalent ⟨I18d⟩. The addition touches only the app's own class, adds a
  selector nobody else uses, and fails closed (MB3, C1) rather than overriding anything or falling back to MAUI's
  index.
- **K-10. iPadOS keyboard navigation is a 🟡 no-op** on positive evidence: no focus system at any key, and UIKit skipped
  the ask on 3 of 9 and 1 of 10 Tabs ⟨I19a⟩. With FKA on (a focus system) KA engages; PENDING-MANUAL.
- **K-11. Link ownership while owned** (KO3–KO4): excluded views neutralized, originals restored only at the view's own
  departure or the page's final release.
- **K-12. No sub-item or menu enabling** (B7): WinUI's records have none.

**E-1 (decided 2026-12-06): DL, the 4e-1 erratum (§7.4.8).** Option (b), hardened: the source's ended touch without a
menu (DL1); positive evidence that a drag began always wins, the observer's asks counted whether accepted or declined
(DL2), and their absence never authorizes release by itself; step 0 measures whether the asks are reliable (DL0); only
if they are, a menu-path session is released when the menu ended, it was never asked about **and** the (0, 0) reading
agrees (DL3), else no menu-path release and the options come back to the orchestrator; disagreement keeps the lease
with a diagnostic and a counter (DL4); (0, 0) only corroborates (DL5); not (a) (DL6). Revision 3 (C2). Fixed in 4e-2's PR,
recorded as an addendum to the 4e-1 gate report; the upstream issue added to §5's list, not filed.

### 7.9 Questions

Closed in revision 1 (with I13–I17): the menu bar after activation (MB8), under Shell and `NavigationStack` (MB9),
Android context menus (K-1), Tab order under RTL (logical on both), whether UIKit's focus system can express an order
(through an ancestor environment's `shouldUpdateFocus`). Accepted in the review: Q-A (🟡 for pages Reactor didn't
create), Q-B (PENDING-MANUAL for FKA on and VoiceOver), Q-C (now moot: no Reactor tap suppression, CX9), Q-D (MB7's
hold, now UX only).

**Open:** none. E-1 is decided (§7.8).

### 7.10 Out of scope

As §8, plus: a context menu's preview (`previewProvider`), its accelerators (CX8), menu-bar parity across windows
(MB11), Android's menu bar (none), a tooltip actually shown (PENDING-MANUAL hover only), `IconSource` in context menus
(K-5), and menu or sub-item enabling (K-12).

### 7.11 As built

4e-2 was implemented on `maui/phase-04e2-menus` from revision 3 (`7cec0dde`), after the merge of the upstream sync's
gated head (`77c4575c`). `git diff 77c4575c -- src/Reactor src/Reactor.Core` is empty (gate premise 8): no WinUI or
core surface changed, so the API index wasn't regenerated.

#### 7.11.1 Commits

| Commit | What |
|---|---|
| `0ee22676` | Step 0, DL (4e-1's erratum, its own commit): the ask latch (DL2), the source's touch (DL1), the menu path (DL3, DL0 measured reliable first), disagreement (DL4); `DragLiftTests`; fixture I22; the 4e-1 gate report's addendum |
| `25deee94` | The rest of §7: the records and factories (`Elements/Menus.cs`), the modifiers' nested `DesktopModifiers`, `Desktop.cs` (CX, TT, the exit and removal hooks), `MenuBars.cs`/`MenuBars.Apple.cs` (MB, AC, C1), `TabOrder.cs` (KA, KO), `ReactorPageHandler.cs` (Apple's focus environment, Android's key dispatcher), the port's seams; `DesktopTests`, `MenuBarTests`, `TabOrderTests`; census and inventory |
| `1bb4af7a` | `DesktopFixtures2.cs` (`Desktop_*`), `DesktopBench.cs`; tests strengthened until TT-c, KA3-a and KA3-b were killed |
| `fdfc0260` | README, CHANGELOG, the README's snippet test; device-fixture oracles (deviations 3, 4); Release warnings in the test projects |
| `4d2f8016` | Deviation 1 (CX6's press), deviation 2 (KO3's endpoint watches), MB8's decision factored for a headless test, K-5's diagnostic; Android's non-default original links in the fixture |
| `746befa1` | `Interaction_DragDrop_WindowObserver`: the driver's landing retried (deviation 6); the desktop bench's order leg on a hosted page |
| `6deef793` | Deviation 7 (C3: a ghost neutralized by its link record) |
| `d2faa3d7`, `fca82eb0` | Device fixtures: MB8 on a real iPad deactivation (the host driver's `BACKGROUND`), MB12 measured, gate premise 6 (the inclusion readback with a tooltip, a context flyout and an order) |
| `58b1ef2a` | Deviation 8 (K-10: the iPad's transient focus system) |
| `0fc9f4fc` | Deviation 9 (DL's state beside the row's state; the per-row gate's estimator) |
| `447d4564` | Deviation 14 (MB12 built after step 1 confirmed the collision) |
| `d29dba91`, `699b6fa1` | The shipping gate's consumers: 4e-2's menus, tooltip and keyboard order |
| `7d2fbb09` | README and CHANGELOG for MB12 |
| `a303b4e5` | Deviation 16 (CX1 on a direct view, found by the shipping gate) |
| `997d8369`, `df332168` | This section; spec 902; the 4e-1 report's addendum |

#### 7.11.2 The API as built

As §7.3: `MenuFlyoutItemBase`, `MenuFlyoutItemData`, `MenuFlyoutSeparatorData`, `MenuFlyoutSubItemData`, `MenuBarItemData`,
`KeyboardAcceleratorData` and `MenuFlyoutContentElement` (WinUI's records, in `Microsoft.UI.Reactor.Core`'s namespace,
no `IsEnabled` on a menu or sub-item, K-12); the factories `MenuItems`, `Menu`, `MenuItem`, `MenuSeparator`,
`MenuSubItem`, `Accelerator`; the modifiers `.WithContextFlyout`, `.ToolTip`, `.TabIndex`, `.IsTabStop` and the page's
`.MenuBar(...)`. Everything else (the page handler, the menu-bar item and its handler, the host, the dispatcher, the
focus environment) is internal and registered by `UseReactorDirectViews()`. `ModifierCensusTests` counts the four new
modifier keys (57 → 61); `DirectView` implements MAUI's `IToolTipElement`.

#### 7.11.3 Step 0 and step 1

- **DL0** (I22, the stop gate): the window observer was asked about 40 of 40 genuine drags on the iPad and 30 of 30 on
  the iPhone; 10 of 10 menu-preview drags on the iPad were asked 10–17 ms after `willEnd` and about 940 ms before the
  menu's end animation completed. Reliable, so DL3 was built. The iPhone's menu keeps the touch (no preview drag).
- **MB5's unhandled selector** (the disabled item's key inert): confirmed on the iPad (`MenuBar_Lifecycles`).
- **MB7's action/end order**: Mac only; the shared Mac's app never became active (PENDING-MANUAL, §7.11.8).
- **MB8 with a real reactivation** (the iPad: the host driver's home button, a replacement rendered while in the
  background, the app activated again): UIKit built nothing while inactive or at the reactivation (`BuildMenu` +0, +0)
  and built the current records lazily at the next key (⌘K ran `Alpha 5`), with or without Reactor's request (MB8-dev
  survives): positive evidence that the iPad needs no request. I15f's drop is the Mac's (a foreground app that isn't
  active), so MB8 ships for it (killed headless) and its device check is PENDING-MANUAL with the Mac's rows (K-7).
- **MB12's collision** (⌘U on the iPad): **confirmed**, UIKit's build had no Reactor menu at all. Built (deviation
  14): the item stays, its accelerator is left out, one diagnostic names the system's command (`Underline`).
- **The iPad with FKA on**: PENDING-MANUAL (no driver toggles Full Keyboard Access).

#### 7.11.4 Deviations

1. **CX6 needs Reactor's help on the Mac.** A right click is offered to *one* of the view's context-menu interactions,
   UIKit's choice: MAUI's `FakeRightClickPointerInteraction` (a secondary-button pointer recognizer's) delivers the
   press only when it's the one asked, so with Reactor's interaction beside it the press came in 2 of 8 clicks. When
   Reactor's interaction is asked and has a menu to show, it now asks MAUI's interaction's delegate first (the press,
   then the menu), unless that click's press was already delivered; an empty flyout leaves the click to UIKit. 30 of
   30 right clicks delivered exactly one press (`ContextMenu_Apple`, three runs, both registries).
2. **KO3's endpoints arrive after the commit on Android.** The first device run linked nothing: the order recomputed
   before MAUI created the page's handlers, and no render followed. A page that owns an order now watches each
   possible endpoint's handler (a view with one, or without a handler yet) and recomputes when it changes; the watches
   end with the order (`AnEndpointThatComesAfterTheRender_…`).
3. **`ContextMenu_Apple` finds the iPhone's and iPad's menu rows by their labels** (iOS 27's menu views have no telling
   class name, I16).
4. **`TabOrder_iPad`'s oracle is Reactor's decisions** (`TabOrder.MovesPosted` and the host checks), not a sequence: the
   iPad's own Tab order differs between runs (I19a).
5. **The drag-source cases of `ContextMenu_Apple`** (§7.6: the lease released after each menu case) live in
   `DragLift_Apple`, which drives a drag source with a menu through every case.
6. **`Interaction_DragDrop_WindowObserver` retries the driver's landing.** Under this machine's load a plain drag
   ended short of a short Entry in 2 of 3 runs, once with the observer **off** (so the driver, not the observer):
   a case whose target saw nothing is retried twice with the reason logged. An observer that steals the drop does so on
   every attempt, so V4-dev-b still fails it.
7. **C3: a ghost is neutralized by its link record.** Android's isolation makes an exiting view unfocusable, so it
   stopped being an endpoint and the sweep restored its original link while it was attached (the full Android suite).
   Link records now carry their view; a ghost's record keeps its native at `NoId` until the detachment, which restores
   by record (KO4-e, KO4-f).
8. **K-10 on the iPad needs the recompute's verdict.** UIKit creates a transient focus system for each Tab's own
   update, so `UIFocusSystem` read inside `shouldUpdateFocus` existed on an iPad without one before or after any key,
   and Reactor redirected Tabs there (the full iPad suite: three moves). On iOS and iPadOS the host's verdict at the last
   recompute (outside any update) now decides too; Mac Catalyst and Android are unchanged; a page not yet in a window is
   undecided (no diagnostic) until a later recompute.
9. **DL's state lives beside the row's state.** `Interaction.State.Lift` (a field) cost every row 8 bytes; it is now a
   conditional-weak-table entry, so a row without a lift carries nothing (the Reactor arm of 50 rows: 9,071 → 9,063
   bytes a row, the sync head's figure). The per-row gate (4e-1's, ≤ 340 bytes) took the least pair difference of three,
   which carried a shared table's growth into either arm (282–353 across full-suite runs); it now takes each arm's least
   of five (304–308, 20 of 20 runs green), and still fails a capturing callback (RV-MT2) and +40 bytes a row (DL-f).
10. **A callback-only menu-bar change rebinds** the live build's entries (MB6's "equal render writes nothing" extended:
    no native write, no replacement); any structural change replaces.
11. **`IconSource` on the menu bar** passes a `FileImageSource`'s file to the native command; other sources are left
    out (MAUI's menu-bar items take file names on Apple).
12. **`Reactor.Maui` sets `AllowUnsafeBlocks`** for the host's `UnmanagedCallersOnly` method (MB3).
13. **`ReactorContentPage`**: pages Reactor creates are a `ContentPage` subclass so `UseReactorDirectViews()` can map
    them to Reactor's page handler (KA2, KO2) without touching other pages.
14. **MB12 reads the system's key equivalents from MAUI's builder.** Reactor's menu-bar item handler runs inside MAUI's
    `BuildMenu`; it reads the builder MAUI holds there (`MauiUIApplicationDelegate.MenuBuilder`, internal, by
    reflection with a constant name, trim-safe) and the key commands of the menus UIKit put in it, once per build. If
    the property can't be read, nothing is left out (the collision then behaves as before).
15. **The Mac's full suite hit a MAUI crash once** (not a Reactor defect, not reproduced): at fixture 350 MAUI's
    `MauiView.ValidateSafeArea` walked the superviews of a CollectionView cell whose managed peer had been collected
    (`TemplatedCell2` has no handle constructor), inside a layout pass; AppKit's `_crashOnException` then looped. The
    rerun passed in full (§7.11.6). Added to §5's MAUI issues.
16. **CX1 on a direct view waits for the native** (found by the shipping gate's C# consumer). MAUI's `ToHandler` sets a
    view's handler before the handler creates its native, and a direct view announces its handler at once, so the
    context menu's install found no anchor and nothing told it again: a direct label with a context flyout had no menu
    on Apple platforms. It now looks again once that call has returned (posted, once per handler). The device fixture's
    `[direct]` case had a pointer too (a Controls view, PT1), so it never saw a direct view; it now also checks a direct
    view with only a flyout, attached and presented (CX1-dev kills the fix). Android's flyout needs a Controls view
    (K-8), and KO3's endpoint watches already recompute posted, so neither had the defect.

#### 7.11.5 Tests

**Headless** (`tests/Reactor.Maui.Tests`): 2,222 at `77c4575c` → **2,278** at `4de07b17` → **2,294** after the PR #27
review (16 new, §7.11.9) (the first 56: `DragLiftTests` 9, `DesktopTests`
15, `MenuBarTests` 9, `TabOrderTests` 22, `ReadmeDesktopSnippetTests` 1), all passing; the engine tier
(`tests/Reactor.Maui.Engine.Tests`) 80 → 80. Failing-first: each test was written against its rule, and every mutant
below was run against the finished tests.

**Device** (`tests/Reactor.Maui.DeviceTests`): ten new fixtures, `Desktop_ContextMenu_Apple` and
`Desktop_ToolTip_Readback` on both registries, `Desktop_DragLift_Apple`, `Desktop_ContextMenu_Android`,
`Desktop_MenuBar_Lifecycles`, `Desktop_TabOrder_Apple`, `Desktop_TabOrder_iPad`, `Desktop_TabOrder_Android`; the
characterization I22 (on demand); `Inclusion_Readback_Interaction` with 4e-2's modifiers (premise 6).

**Mutants, headless** (`~/.cache/devruns/4e2/mut-4e2*.md`; 73 run, 72 killed, 1 equivalent):

| Area | Killed |
|---|---|
| DL | DL1-a (no touch rule), DL1-b (release on a cancelled touch), DL1-c (terminal inside the dispatch), DL1-d (the source's current session), DL1-e (watch not retired), DL-a and DL-a2 (no observer evidence), DL-b ((0, 0) alone, at `0ee22676`), DL2-t (targets' asks ignored), DL2-k (an ask marks any session), DL0 (menu path while unreliable), DL3-p (another presentation's sessions), DL4 (silent disagreement), DL-f (+40 bytes a row) |
| CX | CX2-a (build once), CX3-a/b/c (clear, unmount, exit don't retire), CX4-a (the live record), CX4-b (no owner check), CX5 (a disabled item runs), CX9-a (no MAUI long press), K-8 (a direct view on Android), K5-a/b (the IconSource diagnostic silent, or every time) |
| TT | TT-a (`""` instead of a clear), TT-b (a tooltip forces a Controls view), TT-c (written on every render) |
| MB, AC | MB12-a/b/c (the collision silent, said every time, not counted), MB2 (tokens reused), MB3-a (fallback to MAUI's path), MB3-b (failure not counted), MB3-c (no diagnostic), MB4-a (a replaced build's tokens live), MB4-b (no page check), MB4-c (a retired table kept), MB5 (a disabled token runs), MB5-b (enabling in place), MB6-a (replace every render), MB6-b (update in place), MB7-a (apply while tracking), MB7-b (apply synchronously at the end), MB7-c (apply every pending one), MB8-a/b (no request; a request without a menu bar), AC1-a (modifiers dropped) |
| KA | KA1-a (unset first), KA1-b (ties reversed), KA2 (engage without a host), KA2-b (no diagnostic), KA2-c (iOS: the ask's verdict trusted), KA3-a (act on every heading: the headless replay, C4), KA3-b (act on the echo), KA3-c (a move per re-ask), KA3-d (no page check), KA3-e (the stale target), KA5 (a non-candidate targeted) |
| KO | KO2-a (the dispatcher on included views), KO2-b (⇧Tab departs forward), KO3-a (an excluded view keeps a next), KO3-w, -w2, -w3 (no endpoint watch; watches kept; views without a handler unwatched), KO4-a (no restore of a native that left), KO4-b (no final release), KO4-c (a ghost restored at the exit's start), KO4-e (a non-endpoint ghost restored while attached), KO4-f (detachment by entries), KO6 (relink all) |
| 4e-1's gate | RV-MT2 (a capturing pointer callback) |

**Equivalent:** KO4-d (restore to the current native on release): the release's recompute sweeps the recorded native
anyway, so no observable outcome differs.

**Mutants, device** (`dmut-*.md`; each fixture also ran unmutated in the same worktree first):

| Mutant | Device | Fixture | Result |
|---|---|---|---|
| CX2-dev build once | Mac | `ContextMenu_Apple` | killed (the next presentation shows the new records) |
| CX4-dev no epoch check | Mac | `ContextMenu_Apple` | killed (a retained action of a removed view ran) |
| CX6-dev no press forward | Mac | `ContextMenu_Apple` | killed (a right click without its press) |
| KA3-dev-a a move per re-ask | Mac | `TabOrder_Apple` | **survived**: the Mac never re-asks a refused Tab (I19a's re-asks were the iPad's); killed headless (KA3-c) |
| KA4-dev the outer native as endpoint | Mac | `TabOrder_Apple` | killed (the wrapped field strands the order) |
| DL-dev no DL | iPad | `DragLift_Apple` | killed (the lift never ends) |
| DL-ab-dev the menu path on (0, 0) alone | iPad | `DragLift_Apple` | **survived**: the preview drag never reads (0, 0) at the menu's end, so DL-a and DL-b can't be told apart from DL3 on device; killed headless; the begun drag at (0, 0) is void on device (§7.11.6) |
| MB4-dev lookup by position | iPad | `MenuBar_Lifecycles` | killed (a retained command ran the new item) |
| MB5-dev attribute only, host check off | iPad | `MenuBar_Lifecycles` | **survived**: in Reactor's build the disabled command's key wasn't delivered at all (unlike I18e's prototype); MB5 killed headless |
| MB5-dev-sel attribute only | iPad | `MenuBar_Lifecycles` | survived (as above; the host check is the second layer) |
| KA2-dev engage without a focus system | iPad | `TabOrder_iPad` | killed (no diagnostic) |
| KA2-dev2 engage without a focus system (the recompute's verdict) | iPad | `TabOrder_iPad` | killed (no diagnostic) |
| KA2-c-dev the ask's own verdict trusted | iPad | `TabOrder_iPad` | killed (Reactor redirected Tabs) |
| MB8-dev no rebuild request | iPad | `MenuBar_Lifecycles` | **survived**: the iPad builds lazily at the next key, so no request is needed there (§7.11.3); the Mac's case is PENDING-MANUAL; killed headless (MB8-a) |
| MB12-dev no collision check | iPad | `MenuBar_Lifecycles` | killed (the Reactor menu absent from the build) |
| CX1-dev no second look after a direct view's handler | iPhone | `ContextMenu_Apple [direct]` | killed (no interaction on the direct view) |
| CX9-dev-a no MAUI long press | Android | `ContextMenu_Android` | killed |
| CX9-dev-b Reactor-side tap suppression | Android | `ContextMenu_Android` | killed (the later tap lost) |
| TT-dev-a stale tip | Android | `ToolTip_Readback` | killed, both registries |
| TT-dev-b no clear | Android | `ToolTip_Readback` | killed, both registries |
| KO2-dev a view key listener | Android | `TabOrder_Android` | killed (two focus changes after MAUI re-subscribes) |
| KO3-dev originals restored while owned | Android | `TabOrder_Android` | killed (the excluded view's non-default link live) |
| KO4-dev a ghost restored at the exit's start | Android | `TabOrder_Android` | killed |

#### 7.11.6 Device results

Full suites (373 fixtures on each platform; 363 at 4e-1), each from a clean sync of the tree at the commit named:

| Device | Commit | Passed | Skipped | Failed | Notes |
|---|---|--:|--:|--:|---|
| Mac Catalyst | `0fc9f4fc` | 324 | 49 | 0 | the first run (`6deef793`) hung at fixture 350 in MAUI's crash (deviation 15); 349 passed before it, the rerun passed in full |
| iPhone FBB64EA5 (iOS 27.0) | `58b1ef2a` | 336 | 37 | 0 | the first run was void (the iPad's device mutants took its host driver's session) |
| iPad 222A93E8 (iPadOS 27.2) | `6deef793` | 347 | 25 | 1 | `Desktop_TabOrder_iPad` (Reactor redirected Tabs: deviation 8); after `58b1ef2a` it passes (BASE-ipad2, the final run below) |
| Android emulator-5560 (API 37) | `6deef793` | 340 | 33 | 0 | the run before (`746befa1`) failed `Desktop_TabOrder_Android` (deviation 7) |

Later product commits were then covered by the fixtures they touch, at the commit named:

| Run | Commit | Result |
|---|---|---|
| `Desktop_` and `Interaction_` (27 fixtures), iPad | `0fc9f4fc` | 23 passed, 4 skipped (Android's and the Mac's), 0 failed |
| `Desktop_` and `Interaction_`, Android | `0fc9f4fc` | 20 passed, 7 skipped, 0 failed |
| `Desktop_TabOrder_iPad`, `Desktop_MenuBar_Lifecycles`, `Inclusion_Readback_Interaction` ×2, iPad (BASE-ipad2) | `58b1ef2a`+ | 4 passed |
| `Desktop_MenuBar_Lifecycles`, iPad (BASE-ipad3, MB12) | `447d4564` | passed |
| `Inclusion_Readback_Interaction` ×2 and `Desktop_TabOrder_Apple`, Mac (BASE-mac2) | `58b1ef2a`+ | 3 passed |
| `Inclusion_Readback_Interaction` ×2, Android (BASE-and2) | `58b1ef2a`+ | 2 passed |
| `Desktop_` on the Mac (FINAL-mac) | `a303b4e5` | 5 passed, 5 skipped (not the Mac's; the menu bar PENDING-MANUAL), 0 failed |
| `Desktop_` on the iPhone (FINAL-iphone) | `a303b4e5` | 5 passed, 5 skipped, 0 failed |
| `Desktop_` and `Inclusion_Readback_Interaction` ×2 on the iPad (FINAL-ipad) | `a303b4e5` | 9 passed, 3 skipped, 0 failed |

Repeated runs (no assertion retries; the only retries are the drivers' "reached nothing", logged):

- `Desktop_ContextMenu_Apple` on the Mac with CX6's forward: 3 runs, both registries, every right click exactly one
  press (30 of 30); before it, 2 of 8 clicks pressed.
- `Desktop_TabOrder_Apple` on the Mac: 3 of 3 (the order both ways, the wrap, an excluded field, the editor, a wrapper
  added live, RTL logical, programmatic focus, a page without declarations in UIKit's order).
- `Desktop_TabOrder_Android` after deviations 2 and 7: 4 of 4 (`and-r2`–`r5`) and in the full suite; the ANR shape
  (six keys from the excluded view) in about 4 s, no key hung.
- `Interaction_DragDrop_WindowObserver` on the iPhone: 3 of 3 (`iph-r1`–`r3`) and in the full suite with 0 landings
  retried.

What the fixtures showed, per rule:

- **Context menus:** presented by a secondary click (Mac) and a 1.5 s press (iPhone, iPad), `File` and `42` sub-items
  present and performed, renames shown at the next open, an empty flyout shows nothing, a retained `UIAction` performed
  natively after its view's removal runs nothing (and before it, runs: the positive control); Android: a hold shows the
  popup without that touch's `Tapped`, a later tap fires, an item chosen by keys runs its record, `performContextClick`
  shows it, and a drag source's lift ends (`onEnd`, lease released).
- **DL** (iPhone and iPad): a hold released without movement ends the lift and a later drag of the same source drops;
  a menu dismissed or an item chosen ends it and a later drag works; the iPad's preview drag drops and ends normally,
  never released at the menu's end; `UndecidedMenuLifts` 0 in every run.
- **Menu bar** (iPad): Reactor's commands with Reactor's selector and fresh tokens; ⌘K and ⌘L fire once each; a
  disabled item's key is inert and the next key fires; re-enabled it fires; build 1's retained command sent natively
  after a replacement runs nothing while the current build's runs; a modal page over it: nothing; back: it runs; MB8
  and MB12 as §7.11.3; install failures 0.
- **Tooltips:** set, updated and cleared on all four, both registries.
- **Keyboard order:** the Mac's and Android's as above; the iPad keeps UIKit's order (0 moves, one diagnostic).

#### 7.11.7 Performance and the shipping gate

**The desktop leg** (`REACTOR_BENCH_MODE=desktop`, §7.7 premise 7, at `a303b4e5`; each arm's median of 9 after 2
warm-ups, rotated):

| Leg | Mac Catalyst | Android | Gate |
|---|---|---|---|
| Menu bar replacement (8 × (15 + a 10-item submenu), every text changed) | 3.34 ms, 824,000 B against the hand-built MAUI comparator's 2.69 ms, 750,696 B | 2.17 ms, 814,400 B against 2.00 ms, 735,528 B | ≤ ×1.25 + 0.5 ms (3.86, 3.00) and ≤ ×1.25 bytes (938,370, 919,410): **pass** both |
| An equal render (the menu-bar diff) | 40 B, the counter's floor 40 B | 40 B, floor 40 B | 0 above the floor: **pass** |
| Context-menu presentation (50 items, 2 submenus) | 2.29 ms against the direct `UIMenu`'s 2.45 ms (58,664 B, 52,512 B) | — | ≤ comparator + 1 ms: **pass** |
| Keyboard order, 200 entries reversed | owned and hosted, 200 candidates; 0 writes (Apple writes no links); recompute 0.85 ms; a Tab's decision 57 µs against a pass-through's 0.02 µs (reported) | 200 candidates; 200 writes (every neighbour changed; bound 200); recompute 1.42 ms | writes ≤ the views whose neighbours changed: **pass** |

**The unanimated tree, paired against the sync head** (`paired.py` against `~/.cache/wt-4e2-base` at `77c4575c`, rule 1,
two runs each, the candidate at `997d8369`'s tree, which `a303b4e5`'s product code equals):

- **Android: passes.** The candidate passes all 24 metrics in both runs; UpdateOne and UpdateAll allocations +0.0% on
  both registries, their render and layout within T. The baseline-against-baseline control missed Mount/direct/render,
  UpdateAll/direct/render and UpdateOne/direct/render in run 1 and UpdateOne/controls/layout in run 2, never the same
  metric twice; the injected positive control failed adequately on every reachable metric in both.
- **Mac Catalyst: passes.** Run 2 passes the whole gate: all 24 metrics, B against B everywhere, X adequate on every
  reachable metric; UpdateOne/direct/layout +2.5% (T 8.1%), UpdateOne and UpdateAll allocations +0.0% on both
  registries, their render +4.9% to +6.8% within T (9.2%–23.0%). Run 1: 23 of 24; UpdateOne/direct/layout +4.3%
  (T 3.0%, s 1.4%), from three slow launches of C (38.99, 39.91 and 40.57 ms against 32.2–35.1) while X, the
  candidate's own build with the injection (which can't reach layout), read 32.5–33.9 ms on every launch (X against B2
  −1.9%), and the Android legs were running on the same machine; B against B passed every metric and X failed
  adequately on every reachable one. UpdateOne and UpdateAll allocations +0.0%, render within T. Rule 1: the one miss
  didn't repeat.

**The shipping gate** (`tests/Reactor.Maui.ShippingGate/run.sh`, all legs, at `a303b4e5`): pack; headless 9 of 9; C#
Mac Catalyst, iOS and Android 17 to 19 checks each, 0 failures; XAML Mac Catalyst; with `REACTOR_SHIP_PUBLISH=1`, Mac
Catalyst and iOS NativeAOT and Android trimmed (`TrimMode=full`), 0 failures; **0 IL warnings** in all seven builds.
The consumers now exercise 4e-2 through the packed package: headless, a page with a menu bar (an accelerator), a
context flyout with a separator and a sub-item, a tooltip read back, `TabIndex` and `IsTabStop`; the C# app, a direct
view's tooltip read back and its context menu (Apple: Reactor's `UIContextMenuInteraction` on the view; Android: the
flyout on MAUI's long press of a Controls view). That check found deviation 16; an earlier run at `447d4564`, before
the consumers had it, passed every leg.

**Release build:** `dotnet restore Reactor.Maui.slnx -p:Configuration=Release` then
`dotnet build Reactor.Maui.slnx --no-restore -c Release`: 0 warnings, 0 errors.

#### 7.11.8 Pending

- **PENDING-MANUAL, not a pass:** Mac Catalyst's menu-bar rows (MB2–MB8 and accelerators; the shared Mac's app never
  becomes active, so the iPad's evidence, the same UIKit menu system, stands in), MB7's hold and its action/end order
  (a real menu-bar click), MB8 on the Mac; a tooltip shown by a hover (Mac, iPad pointer, Android mouse); the Android
  context menu from a real mouse's secondary click (adb has no secondary button); Full Keyboard Access on and VoiceOver
  (Mac, iPad), TalkBack (Android) with an order. The fixtures print each as `PENDING-MANUAL`.
- **Windows** (4g): the menu bar, context menus, tooltips and the order on WinUI-backed MAUI.
- **The MAUI issues to file** (pending the user's approval) are in §5's list: the cancelled lift, the command index's
  alias, the right click offered to one interaction and the collected cell's peer.

#### 7.11.9 The review of PR #27 (`4de07b17`)

Seven Claude dimensions and a gpt-6.1-sol cross-check. Each finding, its fix and what now tests it (headless mutants in
`mut-pr27*.md`, device mutants in `dmut-pr-*.md`):

| ID | Finding | Fix | Test (mutant) |
|---|---|---|---|
| H1 | While a replacement was held (MB7), a callback-only render rebound the new records onto the shown build by index: a click ran another item | Per-page state: each build keeps its own records; while a replacement is held, an equal render updates the held records; a build is rebound only from its own structure | `H1_ACallbackOnlyChangeOfAHeldReplacement_…`: every shown token runs its own record, the held one applies with the newest (H1-a killed; H1-b equivalent, below) |
| H2 | The posted apply after tracking wasn't revalidated | The held entry carries the page's declaration count; the post applies only if it is still the newest, the node mounted and the page not released; a direct replacement and a release drop the held entry | `H2_…NewerRenderReplacesFirst_…` (no orphan tokens, no held left, the shown build rebinds after), `H2_…PageIsReleasedFirst_…` (H2-b, H2-c killed; H2-a equivalent) |
| H3 | Android: a search bar's query editor never resolved as its endpoint | A control whose platform view isn't focusable, or a search view (focusable itself, but it hands focus to its query editor; the first device run showed the SearchView as the endpoint), takes its first visible focusable descendant, depth first, never inside a MAUI layout or content host; any other focusable control (a collection's recycler) stays its own endpoint | device `Desktop_TabOrder_Android`: a search bar in the order and excluded, departure from its focused query (H3-dev) |
| H4 | Android wrote links on pages Reactor's handler doesn't host | Links only while the page is hosted; losing the host restores the originals; a page not yet materialized counts as hosted (late handlers) | `H4_APageTheHostDoesntServe_…` (H4-a, H4-b killed); device: an unhosted page's non-default link kept, 0 writes (H4-dev) |
| M | `Desktop.Released` retired only a top-level page | Every page under the released native | `ANestedPagesBuild_IsRetiredWhenItsAncestorIsReleased` (MR-a) |
| M | Hidden ancestors ignored by inclusion | Collect carries "under a hidden ancestor"; Apple's candidate rejects any hidden superview | `AViewUnderAHiddenAncestor_IsNoCandidate` (HA-a) |
| M | `IconSource` compared by reference | `Props.SameImage` | `AnEqualIconSource_IsNoChange_…` (IC-a) |
| M (security) | MB4 across windows | `Dispatch` requires the page to be in the foreground-active scene's key window (`InKeyWindow`, through the port) | `MB4_OnlyThePageInTheKeyWindowRuns_…` (MB4-w) |
| M (packaging) | The NativeAOT consumer never built a menu bar | The C# consumer declares one with an accelerator: no install failure reported, the app delegate responds to `reactorMenuCommand:`, an unknown token's command runs nothing | shipping gate, all legs (§7.11.7) |
| M (API) | A non-file `IconSource`; a sub-item's `Icon`; a context menu's accelerators | Said once per run (left out); passed through as the sub-menu's image; said once per run (left out); XML docs and README | `AnEqualIconSource_…` (IC-b), `ASubItemsIcon_IsItsNativeImage` (SI-a), `AContextMenuItemsAccelerators_…` (CA-a) |
| M (API) | `IsTabStop(true)` alone opted a page in | Only a set `TabIndex` or `IsTabStop(false)` declares an order (`TabOrder` and `DeclaresTabOrder`) | `IsTabStopTrueAlone_…`, `IsTabStopTrue_OnAViewThatHasStateForAnotherReason_…` (TS-a, TS-b) |
| M (API) | `UseReactorDirectViews()` needed on both registries | `UseReactor()` registers the page host and menu items; `UseReactorDirectViews()` calls it; README's table | — |
| M (docs) | Android's context-menu icons; the spec's status; "at start-up"; 902's row; the README snippet | Documented as not shown (README, §7.3, 902); status and §7 heading; MB3 and B1 say "the first time a page declares a menu bar"; the context-menu row 🟡 "✅ once recorded"; the snippet's `deleteNote` | `ReadmeDesktopSnippetTests` asserts the menu as presented and the order's exclusion by name |
| M (tests) | `TabOrder_iPad`'s positive control; a focus system present | `declaredAsks > 0`; a focus system present skips (PENDING-MANUAL) | device |
| M (tests) | WindowObserver's retry could mask an observer | Retries counted per observer state; observer-on may retry no more than off | device |
| M (tests) | KO4 ghost's disjunct | The ghost's attachment and link read at one moment: attached (positive control), then `NoId` | device |
| M (tests) | DragLift_Apple trusted I22 | `AskSeam` hooked: every genuine drag asked, a hold without movement never, a drag over a plain area asked by the observer (positive control) | device |
| M (tests) | DragLiftTests gaps | Asked with a real point (kept, not counted); an unread location (kept, counted once); a repeated menu end decides nothing again | `DL3_AskedWithARealPoint_…` (DL3-o) |
| M (tests) | Context-menu sub-menus | Sub-menus `File` and `42`, an item inside each performed natively from the presented menu | device |
| M (found by the device runs) | Android: a search view is focusable itself, so the first device run kept the `SearchView` as the endpoint | The descent also applies to a search view (the H3 row) | `Desktop_TabOrder_Android` (H3-dev) |
| M (found by the bench) | Apple's hidden-superview walk ran to the window: a Tab's decision 54 µs → 106–165 µs on the Mac | The walk stops at the page's own view: 68 µs | the desktop leg |
| M (tests) | `TabOrder_Apple`'s removed target and pushed page | **Headless only** (`AMoveWhoseTargetStoppedBeingACandidate_…`, `ASupersededMove_…`): a device fixture can't act between UIKit's ask and the posted move | — |
| M (tests) | CX3 | Device: a wrapper added live, then the flyout cleared: the interaction leaves the anchor it was added to (CX3-dev); headless: a retired host is collectable (`ARetiredMenuHost_CanBeCollected_…`, GC-b) | device, headless |
| M (tests) | The menu-bar host | Device: a forced failure leaves the menu bar out and the host back installs it; the selector added once (`MenuBarHost.AddAttempts`) | device |
| M (tests) | The desktop bench's "equal" measured only `Same` | It measures `Same` and `Rebind` (the real path); the rebind updates entries in place, so it allocates nothing (`AnEqualRender_AllocatesNothing…`, RB-a) | bench, headless |
| M (tests) | Callback-only rebind through separators and sub-menus | `ACallbackOnlyChange_RebindsEveryItem…`: every token dispatched | headless |
| L | Tab order's per-key cost | Candidates in tree order and their ranks precomputed per recompute; `Collect` dedupes through a set; `ByTree` a binary search (its dead "same position" branch removed: the origin is never a candidate there, BT-a) | the order tests |
| L | `Desktop.State.Ghost`, a double `MarkGhost` | Removed; marked once | the ghost tests |
| L | `IsCurrentPage` vs system back | `PageVisibility.Shows` uses `SystemBack.AddVisible` (tabs of any `MultiPage`) | MB4's tests |
| L | `AnchorOf` beside `Outer` | `Outer(IView)` on both ports | — |
| L | Android `FocusSearch` | K-6 records why links were kept | — |

**Equivalent mutants (guards kept as defense in depth):** H1-b (a rebind without the build's own structure check) — no
path leaves the shown build and the page's last declaration structurally different without a held entry: a structural
render either replaces or holds. H2-a (the post without the declaration check) — any newer declaration either replaces
(dropping the held entry, so the post finds none) or holds again (and only another end applies it). GC-a (the state
kept after a retirement) was an invalid mutant: the state drops the host either way; GC-b replaces it.

**Results** (product at `6674cac7`; `9a5d3037` adds only the host driver's port):

- **Headless:** 2,294 passing (2,278 before). Release build of `Reactor.Maui.slnx`: 0 warnings, 0 errors.
- **Mutants, headless** (`mut-pr27.md`, `mut-pr27b.md`): 21 run; 17 killed (H1-a, H2-b, H2-c, MB4-w, MR-a, IC-a, IC-b,
  SI-a, RB-a, H4-a, H4-b, HA-a, TS-a, TS-b, CA-a, GC-b, DL3-o); H1-b and H2-a equivalent (above); GC-a invalid
  (replaced by GC-b); BT-a survived because its branch was dead, and the branch was removed.
- **Mutants, device** (`dmut-pr-and.md`, `dmut-pr-apple.md`): 3 run, 3 killed. H3-dev (no descendant search: the
  search bar's endpoint stays the `SearchView`) and H4-dev (links written on an unhosted page) on Android; CX3-dev (the
  retirement removes the interaction from the current outer native instead of its anchor) on the iPhone. The unmutated
  Android baseline passed in the same run.
- **Device, full suites** (373 fixtures each):

  | Platform | Result | Notes |
  |---|---|---|
  | Mac Catalyst | 373 ok (49 skip), 0 not ok at `e2ef98ab` | The first run at `0946a09a` had 3 not ok: the CX3 case (a shadow turns a direct label into a Controls view, so the case moved to the Controls registry), `CarouselView_RefScrollTo [direct]` (load; passed on rerun) and `TabOrder_Apple`'s wrapped case (passed 5 of 5 targeted reruns and the next full run; the fixture now logs e3's entry and superviews before the Tabs, so a recurrence shows its state) |
  | iPad | 373 ok (25 skip), 0 not ok at `6674cac7` | Two earlier runs lost all 31 host-driven fixtures: another device's WebDriverAgent held port 8100 and answered the iPad's session ("Session does not exist"); `REACTOR_WDA_PORT` gives each run its own port |
  | iPhone | 373 ok (37 skip), 0 not ok at `6674cac7` | |
  | Android | 372 ok (33 skip), 1 not ok at `e2ef98ab` | `Interaction_Pan_Values [direct]` (4e-1's fixture, untouched code): the loaded emulator coalesced the injected moves into 3 deliveries; it passed on both registries on rerun. The first run's `TabOrder_Android` failure (the search view) is the H3 row above |

- **Desktop bench leg** (at `e2ef98ab`, the Mac's order row at `6674cac7`): menu-bar replacement Mac 3.88 ms against the
  comparator's 2.97 ms (bound 4.21), Android 2.13 ms against 1.65 ms (bound 2.57), bytes within ×1.25 on both:
  **pass**; an equal render (now `Same` and `Rebind`) 40 B against the counter's floor of 40 B on both: **pass**;
  context-menu presentation 3.17 ms against the direct `UIMenu`'s 3.04 ms (bound 4.04): **pass**; keyboard order of
  200 reversed: Mac 0 writes, recompute 0.73 ms, a Tab's decision 68 µs; Android 200 writes (bound 200), recompute
  1.43 ms: **pass**.
- **Shipping gate** (at `9a5d3037`, `REACTOR_SHIP_PUBLISH=1` legs included): pack, headless 9/9, C# Mac 20/20, XAML
  Mac 12/12, C# iOS 20/20, C# Android 20/20, NativeAOT Mac 18/18, NativeAOT iOS 18/18, trimmed Android 18/18; 0 IL
  warnings on every published leg. The menu-bar check ran on every C# leg: on Mac and iOS (both NativeAOT legs too)
  the app delegate responds to `reactorMenuCommand:`, no install failure is reported and an unknown token runs
  nothing; on Android the declaration is inert and reports no failure.

**Verification round 1** (on `73613b3e`): both families confirmed H1, H2, H4 and the mediums, and raised:

| ID | Finding | Fix | Test (mutant) |
|---|---|---|---|
| V1 (high) | Android: H3 resolves a search bar's query editor, but AppCompat gives every one the same id (`search_src_text`), and Android finds a link's target by id searching outwards from the view, so two search bars' links were ambiguous both ways | While the page owns its order, a candidate whose id another endpoint of the page shares gets a unique id (`View.GenerateViewId`), its original recorded with its link and restored with it (KO4: the release, a detachment, a lost host); an excluded endpoint is no link's target and keeps its id. Characterized first: the renamed search view types, submits and clears exactly as the one keeping AppCompat's id (MAUI finds the editor by type, AppCompat holds it in a field), so no dispatcher fallback was needed | `V1_TwoSearchEditorsSharingAnId_…`: distinct ids, Tab and ⇧Tab through both (⇧Tab: exactly one predecessor each), no rename again, the originals back (V1-a, V1-b, V1-c killed; V1-d equivalent: a renamed id is unique, so it is never renamed again and its original is assigned once either way); device `Desktop_TabOrder_Android`: two search bars, real Tab ×3 and ⇧Tab ×3, the differential characterization, the ids back (V1-dev) |
| V2 | A page handler swapped away with no render left Reactor's links | The page's own handler is watched while it owns an order: a change recomputes, and a lost host restores the originals | `V2_APageHandlerLostWithoutARender_…` (V2-a killed) |
| V3 | MB4 with several foreground-active scenes: each has a key window | `KeyWindow.Owner`: among each scene's key window, the one that is foreground-active, the app's key window and not drawn inactive; where the active appearance tells them apart, the one drawn active; none or several: nothing runs, with one diagnostic | `V3_WithSeveralActiveScenes_…` through the port seam (V3-a, V3-b, V3-c killed); device: the iPad's and the shipping gate's dispatches (one scene) still run |
| V4 | The shipping gate's menu page was never shown | The C# consumer shows it as the window's page (MAUI's menu bar follows the window's page, not a modal), reads the commands UIKit's builder holds, and dispatches Reactor's real command (its callback runs: the positive control) beside an unknown token (nothing runs) | shipping gate: the Mac and the iPhone, NativeAOT included. The iPhone builds the commands too (it shows no menu bar): README and 902 corrected. The iPad builds its main menu only at the first hardware-keyboard event, which the gate can't send, so an iPad leg skips (its device fixture drives one) |

**Round 1 results** (product at `5a3a860b`; `0d62fd5c` changes only the Android fixture's characterization):

- **Headless:** 2,297 passing (2,294 before: V1, V2, V3). Release build of `Reactor.Maui.slnx`: 0 warnings.
- **Mutants, headless** (`mut-v1*.md`): 8 run, 7 killed (V1-a, V1-b, V1-c, V2-a, V3-a, V3-b, V3-c; V3-a and V3-c first
  survived, and the test gained the inactive-only and the app's-key-window cases that kill them); V1-d equivalent.
  **Device** (`dmut-v1.md`): V1-dev killed; under it the two search bars cycle `t1 tm t1 tm` on Tab and stay on `t2` on
  ⇧Tab, the ambiguity V1 removes.
- **Device:** Android full suite 372 ok (33 skip), 1 not ok at `5a3a860b`: `Desktop_TabOrder_Android`'s first
  characterization used a controlled search bar without declaring its changes back (the text reverted) and exercised the
  editor that kept AppCompat's id; corrected at `0d62fd5c` to the differential below, the fixture passes. `Desktop_` and
  `Interaction_` at `5a3a860b`: Mac Catalyst 27 ok (16 skip), iPad 27 ok (4 skip), iPhone 27 ok (6 skip), 0 not ok.
- **V1's characterization** (real keys on the emulator): the renamed editor and the one keeping `search_src_text` behave
  identically: typed `a`, `ab`; submitted `ab` twice for one hardware Enter (AppCompat submits from its key listener and
  from the editor's action: both editors, so not the rename); the clear button empties both. The ids come back with the
  release.
- **Shipping gate** (at `5a3a860b`, publish legs included): all nine legs green, 0 IL warnings; the menu-bar positive
  control passes on the Mac and the iPhone, NativeAOT included (`reactorMenuCommand:`, token `rx:1:1`, ⇧⌘K, the callback
  ran once, the unknown token ran nothing).

**Final confirmation** (on `108baccc`): V1, V3 and V4 confirmed. V2's page watch was a no-op: the shared
`HandlerEvents.Subscribe` handled a Controls `View` and a direct view only, and a page is neither (a `VisualElement`), so
the fake port's watcher hid it. Fixed: it subscribes any `VisualElement`'s own `HandlerChanged` (only pages are new to
it; a direct view isn't one). And a hosted page whose handler went null now counts as a lost host, while a page without a
handler from the start stays pending (`PageOrder.Materialized`). Tests: `V2_APageHandlerSwappedWithoutARender_…` sets a
real `Page.Handler` (a stub handler, then another; no render) and `V2_AHostedPageWhoseHandlerGoes_…` (none at first:
written; materialized, then null: restored). Mutants: V2-a (no page watch), V2-b (the no-op subscription), V2-c (a null
handler as a late one) killed. Results at `30cccf13`: headless 2,298 passing; Release build 0 warnings; Android `Desktop_TabOrder` and `Interaction_`: 20 ok (3 skip, the Apple-only order fixtures), 0 not ok. No full suite: the subscription changed only for pages.

## 8. Out of scope

- WinUI's `OnRotate`, `OnLongPress`, `OnTapped`, `OnDoubleTapped`, `OnRightTapped`, `OnHolding`, `OnPointerCanceled`,
  `OnPointerCaptureLost` and `OnPointerWheelChanged` (no spec 902 row; MAUI 11 has a `LongPressGestureRecognizer`, which a
  later phase can map to `OnLongPress`).
- Cursors (PointOfSale's `CursorBehavior` is a behavior, 4f).
- Rich tooltips (`WithToolTip(Element)`), tooltip placement and placement targets.
- Toggle and radio menu items, `CommandBar`, `AccessKey`, menu item descriptions.
- Element-level accelerators and WinUI's `Command`/`CommandHost` scoping.
- `DragData` beyond typed payloads, text and custom in-process formats: files, bitmaps, HTML, RTF, URIs, drags between
  apps, WinUI's `Modifiers` and `UIOverride`.
- Focus visuals, XY focus navigation, access keys.
- Windows (4g), including the menu bar on Windows and WinUI-backed context menus.
