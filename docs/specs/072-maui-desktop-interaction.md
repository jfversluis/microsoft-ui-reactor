# Spec 072: MAUI desktop interaction (phase 4e)

Phase 4e gives Reactor's MAUI renderer the interaction features spec 068 lists for it: pinch, pointer (hover, press,
move), drag and drop, context menus, the menu bar on desktop, tooltips, keyboard accelerators and keyboard navigation,
and it converges `OnPan` with WinUI's gesture records (spec 071 §4.9 decision 9). It stacks on 4d-3 (spec 071 §4), whose
gated head is `cb43959d`.

**Why a new spec.** Spec 071 is the look spec: themes, styles, fonts, animations, direction and accessibility inclusion.
4e adds no look property and shares none of 071's machinery except its interaction rules (bridges, eligibility, ghosts,
RTL, inclusion), which this spec cites. Its structure follows spec 071 §4.

**Status: revision 0, characterized on four devices (§2), proposed, not built.** It proposes two sub-phases (§1.2) and
waits for a two-family design review. Nothing in this revision changes product code.

**How claims are marked.** A claim about device behaviour is marked **⟨In⟩**, the §2 row that settles it. Code is cited
at Reactor `cb43959d` and MAUI 11.0.0 `4e6582f7397a5736bc85984228c549d09a85a1de` (paths under `dotnet/maui`).

## 1. The phase

### 1.1 Scope

From spec 068's inventory (the Interaction rows, and the two ⛔ rows that point at 4e):

| Item | Spec 068 row | WinUI counterpart | Sub-phase |
|---|---|---|---|
| Pinch | ⬜ 4e | `.OnPinch(onChanged, onEnded, onBegan, onCancelled, withInertia)` | 4e-1 |
| Pointer: hover, press, move | ⬜ 4e | `.OnPointerPressed/Moved/Released/Entered/Exited` | 4e-1 |
| `OnPan` with WinUI's records | — (spec 071 §4.9 decision 9) | `.OnPan(onChanged, …, minimumDistance, axis, withInertia)` | 4e-1 |
| Drag and drop | ⬜ 4e | `.OnDragStart`, `.OnDrop`, `.OnDragEnter`, `.OnDragOver`, `.OnDragLeave`, `.DraggableWhen` | 4e-1 |
| ContextFlyout (context menus) | ⬜ 4e | `.WithContextFlyout(MenuItems(…))` | 4e-2 |
| MenuBar (desktop) | ⬜ 4e | `MenuBar(Menu(…), …)` | 4e-2 (Mac Catalyst and iPad; Windows in 4g) |
| ToolTip | ⬜ 4e | `.ToolTip(string)` | 4e-2 |
| Keyboard accelerators | ⬜ 4e | `Accelerator(key, modifiers)` on menu items | 4e-2 |
| Keyboard navigation (`TabIndex`, `IsTabStop`) | ⬜ 4e | `.TabIndex(int)`, `.IsTabStop(bool)` | 4e-2 |
| VisualStateManager's `PointerOver` and `AcceptDrop` | ⛔ (row 102: "pointer events (4e)", "drag and drop (4e)") | — | 4e-1 provides the events |

**Ports** (from the `maui-samples` 11.0 sources; BaristaNotes and eShop are counted before the gate, as in spec 071 §3.1):

| Port | Uses |
|---|---|
| PointOfSale | a `DragGestureRecognizer` on product cards carrying the product in `Data.Properties`, a custom preview image, `DropCompleted`; a `DropGestureRecognizer` on the cart with an `AcceptDrop` visual state and, on Apple, `PlatformArgs.SetDropProposal(Copy)` (`HomePage.xaml` 40, 185; `HomePage.xaml.cs` 77–133; `OrderCartView.xaml` 9); a `MenuFlyout` context flyout on each card (`HomePage.xaml` 58–63); `MenuBarItems` with an item carrying two accelerators, `Cmd,Shift+A` and `Ctrl+A`, and a font icon (`HomePage.xaml` 6–20); `ToolTipProperties.Text` on the Shell's radio buttons (`AppShell.xaml` 90–117); `PointerOver` visual states |
| WeatherTwentyOne | `MenuBarItems` (File, Locations, View) with `MenuFlyout` items (`HomePage.xaml` 16–27) |
| DeveloperBalance | `IsTabStop` on WinUI's own `contentPanel` in a Windows handler customization (`MauiProgram.cs` 33): native WinUI, not MAUI's API (4g) |
| WordPuzzle, DeveloperBalance, PointOfSale | `PointerOver` in the template's `Styles.xaml` button states: Controls views keep their own visual states (spec 068 row 102) |

### 1.2 Two sub-phases

The scope is too big for one PR: two independent machineries with different risks.

1. **4e-1: pointer, pinch, pan convergence, drag and drop** (§3). Gesture recognizers on Controls views, the values
   WinUI's records carry computed from MAUI's events, and the only change outside the MAUI renderer: five
   framework-neutral types move into the shared core (§3.1), the way 4d-2 moved the animation types.
2. **4e-2: context menus, MenuBar, tooltips, accelerators, keyboard navigation** (§4). Menus (MAUI's menu builder and
   context-menu interaction), tooltips through MAUI's core interfaces, and a Reactor-owned tab order on Android and
   Apple platforms. Nothing outside the MAUI renderer changes.

They share one rule (a secondary pointer button against a context flyout on Mac Catalyst, PT2 and CM5) and no other code or
review dependency. By port count 4e-2 comes first (two ports against one), but 4e-1 carries the
only change that touches WinUI's assembly, so decision 2 proposes landing 4e-1 first and reviewing 4e-2 in parallel.

### 1.3 WinUI names

Spec 068 §1's rule: where WinUI Reactor has the feature, the MAUI API takes its name and shape; a MAUI-side name or shape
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

These carry over from spec 071 §1.4:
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

**Setup.** As spec 071 §4.1:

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
| **Dispatch-only recognizer driver** (Apple) | MAUI's attached UIKit recognizers driven through `setState:` (spec 071 §4.1) | that a recognizer's callback reaches the element; **no position, distance or touch count** | — (labelled wherever used) |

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
  either a Controls view (spec 071 GS1) or recognizers of Reactor's own, which work on its native ⟨I1⟩.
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
the menu bar under Shell and a navigation stack, and Tab order under RTL (§6).

## 3. 4e-1: pointer, pinch, pan convergence, drag and drop

### 3.1 What WinUI has, and what moves to the core

| Feature | WinUI as built | MAUI's own | 4e-1 |
|---|---|---|---|
| Pointer | `ElementModifiers.OnPointerPressed` … `OnPointerExited`, raw `PointerRoutedEventArgs`; any pointer, any button | `PointerGestureRecognizer` (`Buttons` mask, default primary), `PointerEventArgs` (`GetPosition(Element?)`, `Button`, `PlatformArgs`) | WinUI's five names over MAUI's recognizer and args (PT1–PT5) |
| Pinch | `PinchGestureConfig` → manipulation events; `PinchGesture(Scale cumulative, ScaleDelta, Center element-local, Phase, IsInertial)`; `GesturePhase` Began → Changed* → Ended or Cancelled | `PinchGestureRecognizer`, per-update `Scale`, normalized `ScaleOrigin`, `GestureStatus` | WinUI's shape; Reactor computes the values (PI1–PI4) |
| Pan | `PanGestureConfig`: `MinimumDistance` gating, `Axis`, `WithInertia`; `PanGesture(Translation, Delta, Velocity, Position, StartPosition, Phase, IsInertial)` | `PanGestureRecognizer`, `PanUpdatedEventArgs(StatusType, TotalX, TotalY)`; shipped in Reactor as `.OnPan(Action<PanUpdatedEventArgs>)` | WinUI's shape added, MAUI's kept (PN1–PN5; decision 4) |
| Drag and drop | `DragSourceConfig`, `DropTargetConfig`, `DragData` (typed payloads, text, URIs, HTML, RTF, files, bitmaps, custom formats; WinRT `DataPackage`), `DragTargetArgs` (`Data`, `Position`, `AllowedOperations`, `Modifiers`, `AcceptedOperation`, `UIOverride`), `DragOperations` (Copy, Move, Link), `DragEndContext`, `DragOperationNegotiation` | `DragGestureRecognizer` (`DragStarting`, `DropCompleted`), `DropGestureRecognizer` (`DragOver`, `DragLeave`, `Drop`), `DataPackage` (`Text`, `Image`, `Properties`), `DataPackageOperation` (None, Copy) | WinUI's names and shapes; typed payloads and text in process (DD1–DD7) |

**What moves.** WinUI's gesture and drag records are not framework-neutral: `PanGesture`, `PinchGesture` and
`DragTargetArgs` hold `Windows.Foundation.Point`, `DragData` and `DragTargetArgs` use WinRT data-transfer types
(`StandardDataFormats`, `IStorageItem`, `RandomAccessStreamReference`, `DragDropModifiers`), and the configs reference
them. Moving them to the core would change their member types, which breaks WinUI binary compatibility, so they don't
move. Five types reference only `System` and move into `Microsoft.UI.Reactor.Core.dll`, namespace
`Microsoft.UI.Reactor.Input`, in `src/Reactor.Core/Input/`:

- `GesturePhase` and `PanAxis` (`Input/Gestures.cs` 13–37);
- `DragOperations` and `DragEndContext` (`Input/DragOperations.cs`);
- `DragOperationNegotiation` (`Input/DragConfigs.cs` 65–80).

**How WinUI stays compatible** (spec 071 §3.2's procedure):

- **Type forwards:** five `TypeForwardedTo` entries in `src/Reactor/TypeForwards.cs`. The `// <snippet:gesture-phases>`
  region moves with `GesturePhase`; the template that extracts it (`focus-and-input-internals.md.dt` 175) changes only
  its source path, and its compiled page must be identical.
- **API index:** `skills/reactor.api.txt` and its plugin copy must be **byte-identical** after the move. The index already
  emits the core's public types; the check runs SignaturesGen before and after the move on the same machine (§3.6).
- **Binary compatibility:** a consumer precompiled against the pre-move `Reactor.dll` runs unchanged against the post-move
  pair; positive control: the same run without the forwards fails with `TypeLoadException`.
- **Behaviour:** nothing in WinUI changes; `Reactor.Tests` and the WinUI selftests run on CI.

**What MAUI declares** under WinUI's full names (spec 067 §13.1: an app references one renderer, so the names never meet),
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
Overload resolution between the two `OnPan`s: an implicitly typed lambda binds to the overload whose parameter type its
body compiles against; when it compiles against both (`e => Log(e)`), C# prefers the overload without defaulted optional
parameters, MAUI's. So shipped MAUI code keeps its meaning and WinUI code that reads `PanGesture` members binds to WinUI's.
A headless compile test pins both (§3.6).

**Ports, mapped:**

| Port pattern | Reactor |
|---|---|
| PointOfSale's product card dragged to the cart (`HomePage.xaml` 40, 185; `.xaml.cs` 77–133) | `Card(item).OnDragStart(() => item, onEnd: _ => setDragging(false))`; the cart `.OnDrop<CartView, Item>(addToOrder)` |
| PointOfSale's `AcceptDrop` visual state (`OrderCartView.xaml` 9) | `.OnDragEnter(_ => setAccepting(true)).OnDragLeave(_ => setAccepting(false))`, the look from state |
| `PointerOver` states on custom content | `.OnPointerEntered((_, _) => setHover(true)).OnPointerExited((_, _) => setHover(false))` |

### 3.3 Rules

#### 3.3.1 Pointer

- **PT1. Controls views.** Any pointer modifier adds one `PointerGestureRecognizer` to the Controls view (added once,
  removed when all five clear, the callback read from the live element, spec 071 GS3). On the direct registry a pointer
  modifier makes the view a Controls view, like tap, swipe and pan (spec 071 GS1, decision 8) ⟨I1⟩.
- **PT2. Buttons.** The recognizer's mask is primary and secondary, so `OnPointerPressed` sees both buttons as on WinUI;
  `PointerEventArgs.Button` says which. **Exception (Mac Catalyst):** a secondary mask adds MAUI's
  `FakeRightClickPointerInteraction`, a context-menu interaction that MAUI never removes ⟨I1⟩ and that would compete with a
  declared context flyout. So on Mac Catalyst the mask is primary only while the element declares a context flyout, and
  Reactor removes the leftover interaction and its recognizers when it removes or re-masks the recognizer (decision 7).
- **PT3. Platform semantics are MAUI's, documented** ⟨I2⟩: hover requires a real pointer (Mac, an iPad with a pointer,
  Android with a mouse); a touch on iOS reports no `Entered`; a press dragged out of the view reports `Exited` and nothing
  more on iOS, and `Moved` past the bounds then `Released` on Android; with a tap recognizer the order is `Pressed,
  Released, Tapped` on iOS and `Pressed, Tapped, Released` on Android. Reactor doesn't normalize them (decision 7).
- **PT4. Positions are MAUI's** `GetPosition(relativeTo)`; the sender is the Controls view, so `e.GetPosition((Element)s)`
  is view-local. Physical under RTL (spec 071 FD9).
- **PT5. No other pointer events.** WinUI's `OnPointerCanceled`, `OnPointerCaptureLost` and `OnPointerWheelChanged` have
  no MAUI source (§7).

#### 3.3.2 Pinch

- **PI1. Controls views**, one `PinchGestureRecognizer`, as PT1.
- **PI2. The values.** Reactor recovers each update's ratio `r` from MAUI's value `d` and the view's `Scale` at `Started`
  (`k`, read by Reactor at that moment, as MAUI reads it): on Android `r = 1 + (d − 1)/k` (MAUI's ratio); on iOS and Mac
  Catalyst MAUI's value is a difference of UIKit's cumulative scale, so Reactor reads UIKit's cumulative scale from the
  native `UIPinchGestureRecognizer` that MAUI attached (its `Scale`) rather than inverting MAUI's absolute-value formula,
  and `r` is the ratio of consecutive cumulative scales. `Scale` (cumulative) is the product of the ratios on Android and
  UIKit's own on Apple; `ScaleDelta = r`; `Center = ScaleOrigin × (Width, Height)`, view-local, unscaled ⟨I3⟩. Decision 5.
- **PI3. Phases, as WinUI as built** (`Reconciler.Gestures.cs` 478–510, 561–569): MAUI's `Started` raises nothing; the
  first `Running` raises `onBegan` and then `onChanged` with the same values (WinUI defers `Began` to the first delta so it
  carries real data); each later `Running` raises `onChanged`; `Completed` raises `onEnded` with `Scale 1`, `ScaleDelta 1`
  and the last centre, as WinUI's does (MAUI's own end reports 1 at (0, 0) ⟨I3⟩); `Canceled` raises `onCancelled`, and
  neither end is raised unless `onBegan` was. `IsInertial` is always false (decision 6).
- **PI4. MAUI's iOS bookkeeping.** MAUI doesn't reset its previous scale on `Cancelled` (line 347 resets on `Ended` only);
  reading the native scale (PI2) makes Reactor's values independent of it.

#### 3.3.3 Pan

- **PN1. One recognizer for both shapes.** WinUI's `.OnPan(…)` and MAUI's `.OnPan(Action<PanUpdatedEventArgs>)` share
  MAUI's one `PanGestureRecognizer`; both may be set, and each receives its own shape.
- **PN2. Values, as WinUI as built** (`Reconciler.Gestures.cs` 437, 455–475, 530–538): `Translation` is cumulative from
  the gesture's start, `(TotalX, TotalY)` of each `Running`, restricted by `Axis` (the other component 0, as WinUI's
  manipulation mode does); `Delta` the change since the last report; `StartPosition` the view-local position where the
  gesture started (WinUI's manipulation start). On Apple that is the native recognizer's location at `Started` (after
  UIKit's 10-point hysteresis, from which UIKit's translation also counts ⟨I10⟩); on Android the press position, where
  MAUI's pan starts without hysteresis ⟨I10⟩. `Position = StartPosition + Translation`. `Velocity` is the native
  recognizer's on Apple ⟨I10⟩ and a finite difference over the last two updates on Android. On Android a pointer
  recognizer is added beside the pan recognizer for the press position (decision 5).
- **PN3. Gating, as WinUI:** no callback until the translation's length crosses `MinimumDistance`, then `onBegan` once and
  an `onChanged`, both with the translation from the start (not from the crossing). Below it, the gesture's end reports
  nothing.
- **PN4. The end, as WinUI** (lines 547–558): `Completed` → `onEnded` with the **last** translation (not MAUI's zeros
  ⟨I10; spec 071 GS2⟩), `Delta` zero, the last position; `Canceled` → `onCancelled`; neither unless `onBegan` fired.
- **PN5. Physical** under RTL (spec 071 FD9).

#### 3.3.4 Drag and drop

- **DD1. Controls views.** A drag source adds one `DragGestureRecognizer`, a drop target one `DropGestureRecognizer`, as
  PT1; the direct registry renders Controls views for them (decision 8).
- **DD2. The payload.** At `DragStarting` Reactor calls `GetData` (after `CanDrag`; false cancels), and puts the
  `DragData` itself in `DataPackage.Properties` under a Reactor key, plus its text in `DataPackage.Text` for targets and
  apps that read text. The target reads the `DragData` back from `Properties`: in process it is the same instance ⟨I4⟩.
  A drag whose package has no Reactor key (text from elsewhere) reaches the target as a `DragData` holding that text.
- **DD3. Operations.** MAUI's platform operation is Copy or None. Reactor negotiates WinUI's operations itself:
  `AllowedOperations` comes from the source's config, a target's `AcceptedOperation` defaults to
  `Negotiate(allowed, acceptedOps)` after its callback, and None is written to MAUI as `AcceptedOperation = None`
  (rejected: no `Drop` ⟨I4⟩), anything else as Copy. The source's `onEnd` receives the target's accepted operation, kept
  by Reactor for the session, or `None`/cancelled when no Reactor target accepted.
- **DD4. Enter and leave.** MAUI has no `DragEnter`: Reactor raises `OnDragEnter` before the first `DragOver` of each
  visit (the first, or the first after a `DragLeave` or a drop) and `OnDragLeave` on MAUI's `DragLeave` ⟨I4⟩.
- **DD5. A session outlives its source** (the crash ⟨I4⟩). While a drag that started on a Reactor source is in flight,
  that source's native view stays connected even if the element unmounts: Reactor defers its disconnection (and the
  handler's release) until `DropCompleted` or the platform's session end, as an exiting view's cleanup waits for its exit
  (spec 071 §3.4.5); its callbacks are no longer invoked once the element is gone. Decision 9.
- **DD6. Positions** are target-local (`GetPosition(target)`), physical under RTL.
- **DD7. Not modelled:** WinUI's `Modifiers` and `UIOverride`, the platform preview image (PointOfSale sets one, §6),
  files, bitmaps, HTML, RTF, URIs and drags between apps.

#### 3.3.5 Interactions with spec 071's machinery

- **Bridges and eligibility.** The 4e-1 modifiers join `NeedsControls` (`ViewElement.cs` 115–119), like tap, swipe and pan.
  A Controls view replacing a direct one gets its recognizers on its own native; nothing is carried across. No bridge
  change.
- **The look patch.** None is a look property; the inventory classes them as events (§3.5). Theme switches and styles
  never touch them.
- **Animations and ghosts.** An exiting view (spec 071 §3.4.5) is isolated from input: its recognizers stay attached (the
  native is MAUI's until cleanup) but Reactor invokes none of its callbacks after exit start. DD5's retained drag source
  is the one view that stays connected past its unmount for a reason other than an exit.
- **RTL.** Positions, translations, pinch centres and drop positions are physical (spec 071 FD9).
- **Inclusion.** MAUI's iOS gesture manager gives a view with a tap or long-press recognizer the button trait (and groups
  a layout's children) for accessibility (`GesturePlatformManager.iOS.cs` 769–800); pointer, pinch, pan, drag and drop
  recognizers don't. Spec 071's three
  inclusion layers (AX5) already recompute MAUI's promotion; gate premise 6 checks that no 4e-1 recognizer changes a
  view's inclusion.
- **Android focusability.** MAUI makes a view focusable for a tap or long-press recognizer and never restores it when the
  recognizer is removed ⟨I1⟩. That bug predates 4e (it affects `OnTap`), but it now matters for Tab order (§4.3.5): Reactor
  records the native's focusability before adding its first recognizer and writes it back when it removes the last.

### 3.4 Both registries

| | Controls registry | Direct registry |
|---|---|---|
| Pointer, pinch, pan, drag, drop | MAUI's recognizers on the view | a Controls view replaces the direct one (spec 071 GS1, unchanged); its recognizers as on the Controls registry |
| Values (pinch, pan) | Reactor's computation over MAUI's events and the native recognizer | the same |
| Retained drag sources (DD5) | the Controls view's native | the replacing Controls view's native |

### 3.5 Census and inventory

- **Modifier census** (`ModifierCensusTests`): nine new `ViewModifiers` keys, each claimed once as an **event** case
  (a callback swap without a native write, the recognizer added once and removed on clear, the direct registry rendering a
  Controls view): `OnPointerPressed`, `OnPointerMoved`, `OnPointerReleased`, `OnPointerEntered`, `OnPointerExited`,
  `Pinch`, `Pan`, `DragSource`, `DropTarget`. The floor rises from 48 to 57.
- **Inventory** (`LookInventoryTests`' `NotLook`): the nine under "an event", beside `OnTap`, `TapCount`, `OnSwipe` and
  `OnPan`.
- **Spec 068:** Pinch and pointer, drag and drop become ✅; row 102's `PointerOver` and `AcceptDrop` cite 4e-1.

### 3.6 Tests

Each oracle names the mutation that must turn it red; every zero-count oracle has a positive control in the same test.

**Headless** (`tests/Reactor.Maui.Tests`; MAUI's recognizers raise their events through their `Send*` methods; the
native pinch scale and pan location come from a recording port).

| Test | Oracle | Mutation |
|---|---|---|
| Pointer recognizer lifecycle (PT1) | one recognizer for any subset of the five; added once across renders; callback swap writes nothing and the new callback runs; removed when the last clears; the direct registry renders a Controls view | add per render; keep the first callback; remove when one of several clears |
| Buttons (PT2) | mask primary and secondary; on Mac Catalyst primary only while a context flyout is declared, and the leftover interaction removed on re-mask and on removal (a recording port lists interactions) | mask primary only; skip the Mac exception; leave the interaction |
| Pinch values (PI2, PI3) | Android: MAUI values from ratios `r_i` at `k = 1` and `k = 2` give back `r_i`, cumulative `Π r_i`, `Center` from the origin; Apple: the port's cumulative scales give back their ratios; `onBegan` and `onChanged` on the first `Running`, none on `Started`; `onEnded` with `Scale 1`, `ScaleDelta 1` and the last centre (WinUI's), none without `onBegan` | use MAUI's value as the ratio; ignore `k`; multiply MAUI's iOS values; raise `onBegan` on `Started`; end with MAUI's `(0, 0)` centre |
| Pan values (PN2–PN4) | translation restricted by axis; delta; positions from the start; velocity; `MinimumDistance` gating with `onBegan` once; `onEnded` with the last translation; `onCancelled` only after `onBegan` | report MAUI's zeros at the end; gate on the unrestricted translation; fire `onBegan` twice |
| The two `OnPan`s (PN1) | both set on one element: one recognizer, each callback its shape; overload resolution: a lambda reading `TotalX` binds MAUI's, one reading `Translation` binds WinUI's, `e => Log(e)` binds MAUI's (a compile-time test) | two recognizers; one shape overwrites the other |
| Drag payload (DD2) | typed payload and text through a recorded `DataPackage`: the same instance read back; `CanDrag` false cancels; a foreign package's text arrives as `DragData` text | serialize the payload; ignore `CanDrag` |
| Operations (DD3) | the matrix of allowed × accepted gives WinUI's negotiation; None written as None (no drop), others as Copy; `onEnd` gets the accepted operation or `None, cancelled` | write Copy for None; report Copy for Move |
| Enter and leave (DD4) | `OnDragEnter` once per visit before the first `OnDragOver`; again after a leave; `OnDragLeave` on MAUI's leave | enter on every over; never re-enter |
| Retention (DD5) | an element unmounted during a recorded session: its handler is not disconnected until the session ends, then it is; no callback runs after the unmount; a session that never started retains nothing (positive control: a started one does) | disconnect at unmount; retain forever; invoke callbacks after unmount |
| Ghosts | an exiting view's pointer, pinch, pan and drop callbacks never run after exit start (positive control: before it) | no exit gate |
| Focusability (§3.3.5) | the Android port's `Focusable` is restored after the last tap recognizer is removed | leave MAUI's value |
| Census | the nine keys claimed; floor 57 | drop a claim |
| Names (a compile test with MAUI's and the package's implicit usings) | `PanGesture`, `PinchGesture`, `GesturePhase`, `PanAxis`, `DragData`, `DragOperations`, `DragTargetArgs` and the modifiers resolve without CS0104 beside `Microsoft.Maui.Controls` (the package imports `Microsoft.UI.Reactor.Input` globally), as spec 071 §3.12.5 checked the animation aliases | a type named like a Controls type |

**Compatibility** (the type move): the API index regenerated before and after is byte-identical; a precompiled consumer of
the pre-move `Reactor.dll` (gesture phases, pan axes, drag operations, negotiation, end contexts) runs unchanged, and fails
without the forwards; `Reactor.Tests` and the WinUI selftests pass on CI; the `gesture-phases` docs snippet compiles to an
identical page.

**Device** (`DesktopFixtures.cs`, both registries; Mac Catalyst rows run only what §2's drivers can drive, and say so).

| Fixture | Oracle | Device mutant |
|---|---|---|
| `Pointer_Events` | I2's cases through Reactor's modifiers on the iPhone, iPad and Android (real taps, presses dragged out; Android's in-process hover and secondary clicks): each event's view-local position within 2 units of the driver's point; Mac Catalyst: the secondary click, dispatch-only hover | the callbacks read from the first element |
| `Pinch_Values` | I3's pinches at the view's `Scale` 1 and 2. iOS (XCUITest): the reported cumulative `Scale` within 5 % of the pinch's factor and within 1 % of UIKit's own. Android (two fingers in process): within 2 % of the last span ÷ the span at the step that raised `Started` (the driver knows both; the detector's slop makes the pinch's nominal factor the wrong oracle, ⟨I3⟩ Π 1.818 for ×2) | MAUI's per-update value used as the ratio: iOS misses by 24 % at `Scale` 1 ⟨I3⟩; on Android it matches at `Scale` 1 (there MAUI's value *is* the ratio), so the Android oracle discriminates at `Scale` 2 only |
| `Pan_Values` | I10's drags: `Position − StartPosition = Translation`, `onEnded`'s translation equals the last `onChanged`'s (MAUI's is 0), `MinimumDistance` 40 delays `onBegan` | report MAUI's end values |
| `DragDrop_Reactor` | I4's cases through Reactor: the typed payload the same instance, rejection without `OnDrop`, `OnDragEnter` once per visit, `onEnd`'s operation | serialize; enter on every over |
| `DragDrop_UnmountMidSession` | iPhone and iPad: a source unmounted by a render during its session, then the drag cancelled: the app survives, the native is released after the session (I4's crash as the positive control in plain MAUI, run on demand) | disconnect at unmount |
| `Gestures_Census` | each 4e-1 modifier on both registries: the native recognizers I1 lists, none left after clearing (Mac: no `FakeRightClickPointerInteraction` left) | leave the interaction |

### 3.7 Gate

Hard premises, characterized first in the implementation. If one fails on a device, stop and report.

1. **Pointer**: `Pointer_Events` passes on the iPhone, the iPad and Android; on Mac Catalyst its secondary-click case.
2. **Pinch**: `Pinch_Values` on the iPhone, the iPad and Android, at the view's `Scale` 1 and 2.
3. **Pan**: `Pan_Values` on the iPhone, the iPad and Android.
4. **Drag and drop**: `DragDrop_Reactor` on the iPhone, the iPad and Android; `DragDrop_UnmountMidSession` survives on
   the iPhone and the iPad.
5. **The type move**: the API index byte-identical; the precompiled consumer; WinUI CI green; `git diff cb43959d --
   src/Reactor src/Reactor.Core` shows only the five types' move, their forwards and the snippet's path.
6. **Inclusion unchanged**: spec 071's `Inclusion_Readback` passes with a 4e-1 recognizer on every view it exercises.
7. **Performance**: the unanimated tree within tolerance of the 4d-3 head (`cb43959d`) on every metric, both registries
   (spec 071 §2.14 premise 6); a list of 200 rows each with a pointer and a drag source mounts within tolerance of the
   same list with `OnTap`.
8. **Mac Catalyst's real pointer**: hover, a primary click on a recognizer, a drag and a trackpad pinch, checked once by
   hand (§2's drivers can't), recorded with the gate report.

Then: full device suites on all four devices; Release builds of `Reactor.Maui.slnx` and `Reactor.slnx` with no warnings;
the mutants of §3.6, headless and on a device; the census; the shipping gate (spec 071 §2.14 premise 10) with a pointer,
a pan and a drag source in the consumer; spec 068's rows; the README.

## 4. 4e-2: context menus, MenuBar, tooltips, accelerators, keyboard navigation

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
// Records under WinUI's full names (Element.cs 2945–2986, 6101; spec 067 §13.1), with MAUI's types. Slot values.
namespace Microsoft.UI.Reactor.Core;
public record MenuBarItemData(string Title, MenuFlyoutItemBase[] Items) { public bool IsEnabled { get; init; } = true; }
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
| PointOfSale's "Add Product" with two accelerators and a font icon (`HomePage.xaml` 11–19) | `MenuItem("Add Product", add) with { KeyboardAccelerators = [Accelerator("A", Cmd \| Shift), Accelerator("A", Ctrl)], IconSource = new FontImageSource { … } }` (Apple uses the first, AC2) |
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
- **CM3. Platforms.** Mac Catalyst: MAUI's interaction, a secondary click ⟨I5⟩. **iOS and iPadOS: Reactor attaches a
  `UIContextMenuInteraction` of its own to the view's native, serving MAUI's `UIMenu`** (the `MenuFlyout` handler's
  platform view, which MAUI builds for iOS too), shown by a long press or an iPad pointer's secondary click, as WinUI's
  touch-and-hold. Android: not supported (MAUI has no menu handler there; decision 10). Windows: 4g.
- **CM4. Accelerators** in a context menu aren't shown or active: MAUI builds context items as actions without keys ⟨I5⟩.
  Documented.
- **CM5. Pointer interplay** (PT2): no secondary pointer mask on Mac Catalyst while a context flyout is declared.
- **CM6. Ghosts and recognizers.** An exiting view's context interaction is removed at exit start (isolation). On iOS
  the long press that opens a menu and a drag source's long press coexist under UIKit's own arbitration; gate premise 4
  checks a view with both.

#### 4.3.2 The menu bar

- **MB1. A page modifier.** `PageElement.MenuBar` sets the native page's `MenuBarItems`. MAUI's window shows the current
  page's items (Mac Catalyst; the iPad's menu bar and keyboard shortcuts ⟨I6⟩; Windows in 4g). The iPhone and Android
  have no menu bar: the declaration is kept and inert there.
- **MB2. Fresh objects on change.** On any change to the declared menus other than an item's enabled state, Reactor
  builds **new** `MenuBarItem`, `MenuFlyoutItem`, `MenuFlyoutSubItem` and `MenuFlyoutSeparator` objects and replaces the
  page's collection (clear, then add), which makes MAUI request a rebuild ⟨I6: in-place changes are ignored and reused
  objects lose a custom menu; fresh objects rebuild correctly every time⟩. An equal render writes nothing.
- **MB3. Enabled state in place.** A change limited to `IsEnabled` is written to the existing MAUI item: UIKit validates
  it live ⟨I6⟩, no rebuild.
- **MB4. Clicks** invoke the live record's `OnClick`, so callback-only changes rebuild nothing.
- **MB5. When the menu exists.** UIKit builds lazily on the iPad ⟨I6⟩; MAUI builds the menu bar only for an active window
  scene, so a rebuild while the app is inactive (a locked screen) leaves the page's menus out until the next rebuild ⟨I6⟩.
  Reactor doesn't work around it in 4e-2 (§6 question 4).
- **MB6. Ghosts** don't apply (pages don't exit through transitions).

#### 4.3.3 Accelerators

- **AC1. MAUI's literal modifiers.** `Accelerator("S", Ctrl)` is ⌃S on Apple, not ⌘S ⟨I6⟩. Reactor maps nothing
  (decision 13); a cross-platform app chooses per platform, as PointOfSale does with two accelerators.
- **AC2. The first accelerator** of an item is the one Apple platforms use (`KeyboardAcceleratorExtensions.cs` 18–28).
  Reactor passes them all through, in order, for Windows (4g).
- **AC3. Behaviour** as measured ⟨I6⟩: an upper-case key with Shift works; a key without modifiers fires only while no
  text input has focus; a disabled item's accelerator does nothing; Android has none.
- **AC4. Menus only.** Element-level accelerators (WinUI's `Command` and `CommandHost`) are out of scope (§7).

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
- **KN3. Android: a complete cycle.** Reactor writes `NextFocusForwardId` on every focusable view on the page, in the
  order, generating ids where a view has none, and the last view's next is the first (Android's own order wraps ⟨I9⟩).
  With a next on every view, focus search never falls back to the platform's default search, which can reach unchained
  views ⟨I9: `e4 → e3`⟩ and which hung when two views named the same next and the focused view had none ⟨I9⟩. Among the
  views in the order each has exactly one predecessor. ⇧Tab follows the cycle backwards (Android derives it from the
  forward ids). A change re-links its neighbours in the same pass.
- **KN4. Android's `IsTabStop(false)`** leaves the view out of the cycle (its predecessor's next skips it) and keeps it
  focusable by touch and from code; Reactor doesn't write `Focusable = false`, which would also block touch focus and
  TalkBack's (decision 14). A Tab from the excluded view itself (focused by a touch) needs a next too: the following view
  in the order, which then has a second predecessor. The measured hang combined a second predecessor with a focused view
  that had no next; whether a second predecessor alone hangs when every view has a next is unmeasured. The implementation
  characterizes it first (gate premise 5: random orders, excluded views focused by touch, then Tab); if it hangs, the
  excluded view gets no next and a Tab from it falls back to the platform's search (§6 question 11).
- **KN5. Apple: key commands.** While a page has a Reactor order, Reactor adds Tab and ⇧Tab key commands with priority
  over the focus system to the page's controller ⟨I9: they fire before the system and before an editor⟩; each moves the
  first responder to the next or previous text input in the order. UIKit lets text inputs become first responder;
  buttons and switches are reachable only through Full Keyboard Access, which Reactor leaves to the system (decision 15).
  An editor in a page with a Reactor order no longer inserts a tab on Tab (WinUI's multi-line `TextBox` doesn't either).
- **KN6. Both registries**: the order is computed from the elements and written to the natives the same way; the direct
  registry's entries are the same natives ⟨I9⟩.
- **KN7. RTL.** The order is logical (WinUI's): `TabIndex`, then tree order, whatever the direction. The platform's own
  order under RTL is a gate premise (§6 question 8).

#### 4.3.6 Interactions with spec 071's machinery

- **Bridges and eligibility.** None of the 4e-2 modifiers joins `NeedsControls`. A direct view replaced by a Controls view
  (another modifier's eligibility) gets its tooltip, context flyout and order on the new native in the same pass.
- **The look patch.** None is a look property ("interaction", §4.5).
- **Animations and ghosts.** At exit start a view's context interaction and tooltip are removed and it leaves the order
  (isolation, spec 071 §3.4.5).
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
- **Spec 068:** context menus and MenuBar, tooltips, accelerators and keyboard navigation become ✅, each with its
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
| Tooltip (TT1, TT2) | Controls: set, update, `ClearValue` on null and on ""; direct: `IToolTipElement.ToolTip` follows with one remap; neither forces Controls | write "" instead of clearing; force Controls |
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
| `ToolTip_Readback` | I8's cases through Reactor on both registries: the native tooltip set, updated, cleared to nothing | write "" |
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
6. **Inclusion unchanged**: spec 071's `Inclusion_Readback` with a tooltip, a context flyout and a Tab order on its views.
7. **Performance**: the unanimated tree within tolerance of the 4e-1 head; a page whose 200 entries all declare
   `TabIndex`, re-ordered by a render: the chain's writes bounded by the views whose neighbours changed.
8. **WinUI unchanged**: no file under `src/Reactor` or `src/Reactor.Core` changes in 4e-2.

Then: full device suites; Release builds without warnings; the mutants; the census; the shipping gate with a context
flyout, a menu bar and a Tab order; spec 068's rows; the README.

## 5. Decisions to review

1. **A new spec, 072**, rather than spec 071 §5: 4e is interaction, not look, and shares only 071's rules.
2. **Two sub-phases** (§1.2), 4e-1 landing first because it carries the only WinUI-touching change; 4e-2 is reviewable in
   parallel. Alternative: 4e-2 first, by port count.
3. **The type move** (§3.1): `GesturePhase`, `PanAxis`, `DragOperations`, `DragEndContext` and
   `DragOperationNegotiation` move to the core with forwards; the records holding WinRT types (`PanGesture`,
   `PinchGesture`, `DragData`, `DragTargetArgs`) and the configs that reference them are re-declared by the MAUI renderer
   under the same full names. Alternatives: move nothing (MAUI twins for all; no WinUI change at all, two copies of five
   neutral types); move the records with a core point type (a binary break for WinUI: rejected).
4. **`OnPan`'s two shapes**: WinUI's added, MAUI's shipped `Action<PanUpdatedEventArgs>` kept (overload resolution keeps
   both meanings). Alternatives: replace MAUI's (a break in the preview package); keep MAUI's only (spec 071 decision 9's
   status quo).
5. **Pinch and pan values computed by Reactor, with WinUI's as-built semantics**: pinch ratios from MAUI's values and
   the view's scale on Android, from the native recognizer's cumulative scale on Apple; pan positions from the native
   recognizer on Apple and a pointer recognizer on Android, velocity likewise; the phases and end values exactly as WinUI's
   reconciler raises them, including its pinch end with `Scale 1` (PI3, PN2–PN4). Alternatives: pass MAUI's values
   through (WinUI's names with MAUI's meanings: a cumulative `Scale` that isn't); end a pinch with its last values (more
   useful, but not WinUI's); Reactor-native recognizers for everything (bypasses MAUI's dispatch).
6. **`withInertia` accepted and ignored**; `IsInertial` always false. Alternative: omit the parameter (WinUI call sites
   that pass it stop compiling).
7. **Pointer semantics are MAUI's, documented** (PT3); primary and secondary buttons, except on Mac Catalyst while a
   context flyout is declared (PT2). Alternative: normalize (synthesize iOS's missing `Released`, Android's missing
   `Exited`): more code on paths §2 can't drive on the Mac.
8. **4e-1's recognizers stay Controls-only** on the direct registry (spec 071 GS1). Alternative: Reactor's own native
   recognizers on direct views, which I1 shows work, at the cost of re-implementing MAUI's five gesture managers per
   platform.
9. **A drag source outlives its unmount until its session ends** (DD5), to avoid MAUI's iOS crash. Alternatives: Reactor's
   own `UIDragInteraction` delegate (no crash, more platform code); document the crash.
10. **Context menus on Mac Catalyst (MAUI's) and iOS/iPadOS (Reactor's interaction serving MAUI's menu); not on
    Android.** Alternatives: MAUI's parity (Mac Catalyst only); an Android `PopupMenu` on long press (competes with
    Android's long-press drag start and tooltip).
11. **Tooltips and context flyouts through MAUI's core interfaces on direct views**, no Controls view forced.
12. **The menu bar on `PageElement`, rebuilt from fresh MAUI objects** (MB2), the enabled state in place (MB3).
    Alternative: Reactor builds UIKit's menus itself in `BuildMenu` (independent of MAUI's handlers, but a second
    menu-bar implementation beside MAUI's on Windows in 4g).
13. **Accelerators are MAUI's literal modifiers**; no "primary modifier" helper. Alternative: `Accelerator.Primary(key)`
    meaning ⌘ on Apple and Ctrl elsewhere (a Reactor-only name).
14. **`IsTabStop(false)` removes a view from Tab only**; it stays focusable by touch and from code (WinUI's control also
    refuses focus). Alternative: WinUI's meaning through `Focusable = false` on Android, which also blocks touch focus
    and TalkBack, and has no Apple counterpart.
15. **Apple's Reactor order covers text inputs only**; buttons and switches stay with Full Keyboard Access.

## 6. Open questions

1. **Real pointer input on Mac Catalyst** (hover, primary clicks on recognizers, tooltips shown, drags, trackpad pinch):
   §2's drivers can't produce it. A person checks it once per gate (premises 4e-1.8, 4e-2.4), unless a CI runner with
   Accessibility permission can post window-server events.
2. **Hover on the iPad**: XCUITest's W3C mouse is a touch on the simulator ⟨I2⟩. Same answer as question 1 for iPad
   pointer rows.
3. **Trackpad pinch on Mac Catalyst**: whether UIKit reports two touches for a trackpad magnification (MAUI's `Began`
   requires two, line 315). If it reports none, MAUI's pinch never starts on a Mac trackpad, and PI2 would need the native
   recognizer's states directly.
4. **The menu bar after activation** (MB5): whether UIKit rebuilds the menu when the app becomes active after a rebuild
   made while inactive. The locked screen kept every run inactive. If it doesn't, Reactor could request a rebuild when a
   scene activates.
5. **The menu bar under Shell and `NavigationStack`**: MAUI's tracker follows the window's current page; which page that
   is inside Shell's sections and a navigation stack is untested.
6. **A drag's preview image** (PointOfSale sets one through `DragStartingEventArgs.Data.Image` and platform args). A
   `DragSourceConfig.Preview` with MAUI's image type, or out of scope?
7. **Android context menus** (decision 10's alternative).
8. **Tab order under RTL**: the platforms' own order under a right-to-left page, before KN7 is gated.
9. **The Disabled variant and pointer states** (spec 071 §2.16): whether `ElementStyles` gains a pointer-over variant now
   that pointer events exist.
10. **MAUI issues to file** (pending approval):
    - a drag session ending after its source's handler disconnects crashes iOS (`DragAndDropDelegate.SessionWillEnd`);
    - removing a secondary-button pointer recognizer leaves `FakeRightClickPointerInteraction` on Mac Catalyst;
    - removing a tap or long-press recognizer leaves an Android view focusable;
    - runtime changes to menu-bar items are ignored, and a rebuild with the same objects drops a custom top-level menu;
    - the menu bar is built only for an active scene;
    - pinch updates are differences on iOS and ratios on Android, both scaled by the view's `Scale`; iOS doesn't reset
      its previous scale on cancel;
    - context-menu items drop their accelerators; one separator is drawn twice in menus;
    - only an item's first accelerator is used on Apple;
    - Android's `MenuFlyoutHandler` throws `NotImplementedException`;
    - `TabIndex` and `IsTabStop` are absent from MAUI 11 (check whether their removal is intended);
    - Android's (not MAUI's): with two views naming the same next-focus id, a Tab from a view without one hangs focus
      search.
11. **Android's excluded views** (KN4): whether a Tab from a touch-focused `IsTabStop(false)` view, whose next gives the
    following view a second predecessor, can hang focus search when every view has a next.

## 7. Out of scope

- WinUI's `OnRotate`, `OnLongPress`, `OnTapped`, `OnDoubleTapped`, `OnRightTapped`, `OnHolding`, `OnPointerCanceled`,
  `OnPointerCaptureLost` and `OnPointerWheelChanged` (no spec 068 row; MAUI 11 has a `LongPressGestureRecognizer`, which a
  later phase can map to `OnLongPress`).
- Cursors (PointOfSale's `CursorBehavior` is a behavior, 4f).
- Rich tooltips (`WithToolTip(Element)`), tooltip placement and placement targets.
- Toggle and radio menu items, `CommandBar`, `AccessKey`, menu item descriptions.
- Element-level accelerators and WinUI's `Command`/`CommandHost` scoping.
- `DragData` beyond typed payloads, text and custom in-process formats: files, bitmaps, HTML, RTF, URIs, drags between
  apps, WinUI's `Modifiers` and `UIOverride`.
- Focus visuals, XY focus navigation, access keys.
- Windows (4g), including the menu bar on Windows and WinUI-backed context menus.
