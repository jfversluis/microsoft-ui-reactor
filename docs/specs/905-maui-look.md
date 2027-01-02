# Spec 905: MAUI look (phase 4d)

Phase 4d gives Reactor's MAUI renderer the look features spec 902 lists under "Look and theme" and the
remaining 🧪 modifiers: a theme value applied without rendering, styling for direct views, registered
fonts, animations, flow direction, `AutomationProperties`, and tests for every untested modifier. It
stacks on 4c (spec 904), whose head is `1a8d88c6`.

§1 is the outline of the whole phase. §2 is 4d-1's design: characterized on devices, revised after five
design reviews (`bc46b5ea`: D1–D12; `f72f44ae`: E1–E10; `f63bbb5f`: F1–F6; `938621cb`: G1–G4; `da45a0d0`: H1,
H2, M1, cited where they apply), not yet built.
§3 is 4d-2's design (animations), reviewed on paper by both model families over three rounds. §4 is 4d-3's
design (flow direction, `AutomationProperties` and the remaining 🧪 modifiers), characterized on four devices,
revised after one design review (`33cbffce`: R1–R10) and a confirmation round, and built: §4.12 records it as built.

## 1. The phase

### 1.1 Scope

From spec 902's inventory (the "Look and theme" rows, the 🧪 modifier rows, and `AutomationProperties`):

| Item | Spec 902 status | Sub-phase |
|---|---|---|
| An `AppThemeBinding` equivalent: a value per theme, applied without rendering | ⬜ | 4d-1 |
| Styling direct views (they ignore implicit styles) | ⬜ | 4d-1 |
| Registered fonts and their rendering on devices | 🧪 (the element settings are covered; registration and rendering aren't) | 4d-1 |
| Animations: implicit, enter and exit, explicit | ⬜ | 4d-2 |
| Flow direction (right-to-left) | ⬜ (no modifier; the direct view hard-codes `MatchParent`) | 4d-3 |
| `AutomationProperties` (`IsInAccessibleTree`, `ExcludedWithChildren`) | ⬜ | 4d-3 |
| Tests for Opacity, Shadow, Clip, Rotation, Scale, Translation, ZIndex | 🧪 | 4d-3 |
| Tests for swipe and pan | 🧪 (spec 902 §4 placed them in 4e; they move here, with the other gesture modifiers' census) | 4d-3 |
| Tests for semantic description, hint and heading level | 🧪 | 4d-3 |

### 1.2 Three sub-phases

Ordered by how many ports need each item (spec 902 §4).

1. **4d-1: the theme value, styling direct views and fonts** (§2). Every port uses `AppThemeBinding`,
   and every port styles its controls with the template's `Styles.xaml` (26 to 39 implicit styles each,
   §2.1). Styles and theme values are designed together because a style's setters are mostly theme
   values.
2. **4d-2: animations.** 5 of 7 ports animate, mostly with MAUI's explicit `FadeTo`, `TranslateTo`,
   `RotateTo` and `ScaleTo`. WinUI's API is the source of truth (spec 014):
   - implicit `.Animate(curve, properties)`;
   - enter and exit `.Transition(transition, curve)`;
   - explicit `WithAnimation(curve, action)`.

   The characterization comes first:
   - MAUI's `ViewExtensions` animations and its `Animation` class on each platform: the ticker,
     cancellation, what a property write during an animation does, and completion on unmount;
   - how a spring curve maps to MAUI's `Easing`, which is a function of time;
   - how exit transitions interact with the engine's unmount and the removed-view release.

   `Curve`, `Easing`, `Transition` and `Edge` are records and enums with no WinUI dependency
   (`src/Reactor/Animation/Curve.cs` and `Transition.cs`), so 4d-2 proposes moving them to the shared
   core. WinUI stays source compatible (same namespace, type forwards in `Reactor.dll`), and the API
   index only gains entries. `AnimateProperty` names compositor properties (`Offset`, `CenterPoint`),
   so whether it moves is a 4d-2 decision. `AnimationScope` uses `Microsoft.UI.Composition` and stays
   in the WinUI renderer.
3. **4d-3: flow direction, `AutomationProperties` and every 🧪 modifier.**
   - `.FlowDirection(FlowDirection)` on both registries. The direct view's hard-coded `MatchParent`
     becomes a field. MAUI's name: WinUI has the property but no element modifier, only
     `RichTextRun.FlowDirection` and `.Set(...)`.
   - `IsInAccessibleTree` and `ExcludedWithChildren`, with WinUI's counterpart:
     `.AccessibilityView(AccessibilityView.Raw)` and its shorthand `.AccessibilityHidden()`. 4d-3
     decides whether MAUI takes WinUI's names, since MAUI's two properties don't map one to one onto
     WinUI's three views.
   - The shared-modifier census: the property census excludes `ViewElement.Modifiers` today, and
     `PropertyMatrix.cs` already reserves it for 4d. Every modifier gets a set, update, equal-render and
     clear case on both registries. Device geometry and pixel checks cover Opacity, Shadow, Clip,
     Rotation, Scale, Translation and ZIndex, real input covers swipe and pan, and the platform's
     accessibility properties cover the semantic modifiers.

### 1.3 WinUI names

| Feature | WinUI Reactor | MAUI renderer | Why it differs |
|---|---|---|---|
| A themed value on a modifier | `ThemeRef` passed to modifier overloads (`.Background(ThemeRef)`, `.Foreground(ThemeRef)`, `.BorderBrush(ThemeRef)`), stored in `Element.ThemeBindings` | `AppThemeValue<T>` passed to overloads of the same modifiers under MAUI's property names (`.BackgroundColor`, `.TextColor`, …) and to `.Themed(property, value)`, stored in `Element.ThemeBindings` | a different abstraction, so a different name (§2.2): WinUI's `ThemeRef` is a resource key that WinUI resolves with the element's inherited theme; Reactor's MAUI renderer has no theme dictionaries (spec 902: ⛔), so its value is a light and dark pair, named in MAUI's vocabulary (`AppThemeBinding`). The shape (overloads on the modifiers, literal wins) is WinUI's |
| Theme as state | `UseColorScheme()`, `UseIsDarkTheme()` | `UseAppTheme()` (exists) | unchanged |
| Implicit (type-wide) styles | XAML implicit styles, which WinUI's controls honor | `ElementStyles` provided to a subtree (§2.3) | WinUI Reactor has no Reactor-level implicit style. Its spec 015 recommends plain style functions instead (proposal 1). The MAUI renderer needs one because direct views can't read XAML styles |
| Named styles | named-style fluents (`.AccentButton()`), `.ApplyStyle(key)` | style functions, a documented pattern with no API | |
| A subtree's theme | `.RequestedTheme(ElementTheme)` | none (open question, §2.12) | MAUI has no per-view theme |
| Implicit animation | `.Animate(curve, properties)` | same (4d-2) | |
| Enter and exit | `.Transition(transition, curve)` | same (4d-2) | |
| Explicit animation | `WithAnimation(curve, action)` | same (4d-2) | |
| Flow direction | the property only (`.Set`), `RichTextRun.FlowDirection` | `.FlowDirection(direction)` (4d-3) | |
| Hidden from accessibility | `.AccessibilityView(…)`, `.AccessibilityHidden()` | `.AccessibilityHidden()`; MAUI's `.IsInAccessibleTree(bool)` and `.ExcludedWithChildren(bool)` (proposed, §4.2) | WinUI has no counterpart for a view made one element or hidden with its subtree, and MAUI can't express WinUI's Control-only view |
| Transforms under RTL | `.Translation`, `.Rotation`, `.Scale` in a flow-relative space (spec 066 506–507) | the same modifiers, **physical** under RTL (4d-3, FD9) | a behaviour difference, not a name: MAUI's transforms are physical, and reversing them would change every MAUI app's RTL rendering |

### 1.4 Principles

These carry over from 4c:
- Characterize on devices first.
- Never guess provenance across deferred notifications.
- Prefer reporting over swallowing.
- Every zero oracle needs a positive control.
- Device waits accept only events after the action.
- Mutation-check the key tests.
- WinUI stays unchanged unless a type moves to the shared core. Then it stays source compatible and the
  API index only gains entries.
- Every feature works on both registries.

## 2. 4d-1: the theme value, styling direct views and registered fonts

The design review of `bc46b5ea` (two model families) asked for twelve changes (D1–D12); its second round,
on `f72f44ae`, for ten more (E1–E10). Those that needed devices first were characterized before the design
changed: re-entrant theme sets, the Disabled state's precedence, Android's stale defaults and the
instrumentation in round one (§2.1.1–§2.1.4); where a Controls view's value comes from, Android's resolver
inside the change, and divergence, threads and settling in round two (§2.1.5–§2.1.7). A third round, on
`f63bbb5f`, raised F1–F6; the repair hook's ownership and generation and MAUI's own enabling were
characterized on Android (and the latter on Mac Catalyst) first (§2.1.8). A fourth, on `938621cb`, raised
G1–G4; non-detaching insertion and the enabling layers were characterized on all four devices (§2.1.9). A
fifth, on `da45a0d0`, raised H1, H2 and M1; one bridge topology was characterized on all four devices with
the real `IVisualTreeElement` overrides (§2.1.10). A sixth, on `2da9d63c`, raised J1–J4; the projected layouts'
implicit styles, the first direct child, input transparency and the styles that reach Reactor's own nodes were
characterized on all four devices (§2.1.11). A seventh, on `3e8770bb`, rejected the shadow name (c′) as the
shipping design and raised K1–K5. Every projection option ran against one style matrix, and the shield's timing
and leaf bridges with every direct primitive were measured, on all four devices (§2.1.12). An eighth, on
`f640cf88`, accepted option (2) and raised L1–L3; shield ownership was characterized on all four devices
(§2.1.13).

### 2.1 Characterization (device, `LookCharacterization.cs`, `LookReviewCharacterization.cs`, `LookRound2Characterization.cs`, `LookRound3Characterization.cs`, `LookRound4Characterization.cs`, `LookRound5Characterization.cs`, `LookRound6Characterization.cs` with `tests/Reactor.Maui.DeviceTests.Shadow`, `LookRound7Characterization.cs`, `LookRound8Characterization.cs`)

The baseline is plain MAUI 11.0.0 (`4e6582f`), then the same trees through Reactor on both registries.
Devices: Mac Catalyst 26.7, the iPhone simulator (iOS 27.0), the iPad simulator (iOS 27.2) and the
Android 17 emulator.

The fixtures are on demand (`REACTOR_DEVICE_TEST_FILTER=Characterize_Look`). They log what they measure
and assert only that each instrument works:
- **Mapper hook:** appended to every `LabelHandler` and `ButtonHandler` mapping. Its positive control is
  that a `Text` change counts once.
- **Frame sampler:** `CADisplayLink` or `Choreographer`, one watch that both counts and samples, so a
  sample's index is the frame callback it ran in: 0 is the synchronous read right after the action, *n*
  the *n*-th frame callback after it. Its positive control is an observation of a new color made by a
  frame callback after the action (index 1 or more), never by the synchronous read (review D12).
- **Log capture:** an `ILoggerProvider` added in `MauiProgram`. Its positive control is a line logged
  through the app's logger factory.
- **Width oracle:** a registered family measures differently from the default.

The device app now registers its two fonts: `OpenSans-Regular.ttf` as `OpenSansRegular` and
`OpenSans-Semibold.ttf` as `OpenSansSemibold`.

**Platform-started theme changes.** An app can't change the system appearance, so the fixture logs
`REACTOR-LOOK-TOGGLE-SYSTEM` and the host flips it: `xcrun simctl ui <udid> appearance` on the
simulators and `adb shell cmd uimode night` on the emulator. Mac Catalyst wasn't run, because the
flip would change the host Mac's own appearance.

**Themes: what MAUI does at a change.**

| | Mac Catalyst | iPhone, iPad | Android |
|---|---|---|---|
| `AppThemeBinding` values (on the view, in an implicit style's setter, in an explicit style's setter) | re-applied **synchronously inside the `UserAppTheme` setter, before `RequestedThemeChanged` is raised** (MAUI's `TriggerThemeChangedActual` pushes the theme resource down the tree, then raises the event: `Application.cs` 277–300) | the same | the same |
| What the handlers re-map | exactly one `TextColor` mapping per themed view, and nothing else, then or later (one dispatch, 600 ms). The positive control (a `Text` change) re-maps `Text` and, on UIKit's attributed text, `LineHeight`, `TextDecorations`, `CharacterSpacing` and `HorizontalTextAlignment` | the same | the same (`Text` alone in the control) |
| The `UserAppTheme` set with six views | 2.5–4.8 ms | 1.4–5.2 ms | 4–12 ms |
| A `DynamicResource` color (not themed) | unchanged | unchanged | unchanged |
| A view without a color | a dynamic system color (label 85% black or white, button title 50% or 55%) that follows the platform's appearance, whose trait collection flips **by the first frame after the set**, not inside it | the same (label black or white) | **never follows**: it keeps its inflation-time color (`#000000` at 54%) after `UserAppTheme` changes, and after a system change with `UserAppTheme` unspecified, on both registries; the Controls button's text stays white |
| A platform-started change | not run | `RequestedThemeChanged` once per flip, the bindings already applied; at the event the label's trait collection is still the old one; everything shows the new theme by the next frame | once per flip, bindings applied; views without a color don't follow |

**Themes through Reactor.**

| | Mac Catalyst | iPhone, iPad | Android |
|---|---|---|---|
| A `UseAppTheme` component's re-render (posted from the event) | lands before the next frame (the sampled frame 1, the same frame the system colors flip) | the same, for app- and platform-started changes | **lands at frame 2**: one frame is drawn with MAUI's bindings already new and Reactor's colors still old, for app- and platform-started changes |
| A Controls view in a direct layout (the "anchored" view: its `Parent` is the `DirectViewHost`, but it isn't a logical child) | takes implicit styles at mount and updates its `AppThemeBinding` values at a theme change, exactly like a logical child | the same | the same |

The anchored view behaves like a logical child because MAUI's `Element.SetParent` subscribes a child
to its parent's resources-changed listener (`Element.cs` 390–420). Propagation follows `Parent`, not
`LogicalChildren`, so the anchored views have no gap here.

**Implicit styles on Reactor views.** The fixture added an implicit `Label` style and an implicit
`Button` style to `Application.Resources`:
- Label: text color as an `AppThemeBinding`, font size 23, `OpenSansSemibold`.
- Button: teal background, white text, corner radius 3, and a `Disabled` visual state with a gray
  background.

| | Mac Catalyst | iPhone, iPad | Android |
|---|---|---|---|
| Controls registry | every setter applied, including the `Disabled` state and the theme change | the same | the same |
| Direct registry | **none applied**. Label: system font 14, the system text color. Button: no background, a 50% black title, and a 22% title when disabled | none applied. Button: tint-blue title (`#0088FF`), a 45% gray title when disabled | none applied. Button: Material's primary color (`#512BD4`) as background, and a 12% background with 38% text when disabled |
| Reactor's `TextColor` write, then a render without it | the write overrides the style; the clear (`ClearValue`) **brings the style's value back** on the Controls registry and the platform default on the direct registry | the same | the same |
| `Application.Resources.Remove(key)` of both styles | nothing changed on any view within 300 ms | the same | the same |

**Theme-switch cost.** 300 labels, the median of rounds 2–4. Each cell gives the time until the last
label shows the new color, then the display frame it shows at: 0 means before the next frame, so the
same frame as the set. A Reactor re-render's synchronous part is 1–7 ms; the rest is the posted render.

| | Mac Catalyst | iPhone | iPad | Android |
|---|---|---|---|---|
| MAUI `AppThemeBinding` on each label | 39.6 ms, frame 0 | 28.8, 0 | 36.1, 0 | 1.6, 0 |
| MAUI implicit style with an `AppThemeBinding` | 38.6, 0 | 27.8, 0 | 43.4, 0 | 1.7, 0 |
| Plain MAUI, the color written by hand after the set | 33.0, 0 | 35.8, 0 | 22.7, 0 | 1.3, 0 |
| Reactor `UseAppTheme` re-render, Controls registry | 82.1, frame 1 | 85.0, 1 | 63.0, 1 | 29.8, 2 |
| Reactor `UseAppTheme` re-render, direct registry | 62.1, 1 | 92.8, 1 | 74.8, 1 | 26.6, 2 |
| Reactor, the themed color written without a render, Controls registry | 32.1, 0 | 35.6, 0 | 20.7, 0 | 1.3, 0 |
| Reactor, the themed color written without a render, direct registry | 20.5, 0 | 22.8, 0 | 23.5, 0 | 1.3, 0 |
| The same, second run: written after the setter returns, Controls registry | 31.0, 0 | 25.7, 0 | 26.3, 0 | 1.4, 0 |
| The same, written **inside a `RequestedThemeChanged` subscriber** (Reactor's path), Controls registry | 32.0, 0 | 22.7, 0 | 16.5, 0 | 1.3, 0 |
| Written after the setter returns, direct registry | 32.7, 0 | 33.3, 0 | 34.4, 0 | 1.3, 0 |
| Written inside a `RequestedThemeChanged` subscriber, direct registry | 20.3, 0 | 34.6, 0 | 32.2, 0 | 1.1, 0 |

The cost is the platform's text-color writes: about 0.07–0.13 ms a label on UIKit and 5 µs on Android.
Writing only the themed property costs what MAUI's own bindings cost. A re-render costs 2–4 times that
on Apple's platforms and about 20 times on Android, and lands a frame late on Android.

**Fonts.**

| `FontFamily` | Mac Catalyst | iPhone, iPad | Android |
|---|---|---|---|
| The registered alias (`OpenSansRegular`) | `OpenSans-Regular` | the same | the asset's typeface |
| The file name (`OpenSans-Regular.ttf`) | resolves | resolves | resolves |
| The file name without extension (`OpenSans-Regular`) | resolves (it is the PostScript name) | resolves | resolves, after MAUI logs a warning ("Unable to load font 'OpenSans-Regular' from assets") |
| The family name (`Open Sans`) | resolves (registered with Core Text) | resolves | **doesn't**: system sans-serif, a warning logged |
| A missing family (`NoSuchFont`, `NoSuchFont.ttf`) | the system font, **nothing logged** | the same | a sans-serif fallback that **isn't** `Typeface.Default`, and a warning logged |
| Bold or Italic on a family registered with one face | **ignored**: still `OpenSans-Regular` | the same | synthesized: a fake bold (style Bold, weight 700, same advance width) and a skewed italic |
| Direct vs Controls registry | the same font, size and measured width for every spelling, on labels and buttons | the same | the same |
| First resolution, then cached | alias 3 ms, missing 4–28 ms; under 0.1 ms after | alias 5–17 ms, missing about 4 ms | alias 3 ms, without extension 9 ms |

The width oracle at 17 pt for "The quick brown fox 0123456789":

| | Mac Catalyst | iPhone, iPad | Android |
|---|---|---|---|
| Default font | 265.8 | 256.6 | 249.9 |
| Open Sans Regular | 262.6 | 262.6 | 257.9 |
| Open Sans Semibold | 268.1 | 268.1 | 262.9 |

**What the measurements establish:**
- When MAUI's bindings change: synchronously, before `RequestedThemeChanged`.
- When a Reactor re-render lands: a frame later on Android.
- What each mechanism costs.
- That anchored Controls views are styled and themed.
- That direct views ignore XAML styles entirely, including their visual states.
- That font spellings and missing fonts differ by platform.

**What they leave open:**
- Mac Catalyst's platform-started change. Flipping it would change the host Mac's own appearance, and
  no non-disruptive way to give one app a different system appearance was found, so it stays
  uncharacterized (review D12).
- Real Dynamic Type and accessibility font scaling, which these fixtures don't touch.

#### 2.1.1 Re-entrant theme sets (review D5)

`Characterize_Look_Reentrancy`, plain MAUI, all four devices. Three subscribers to
`RequestedThemeChanged` (one before a stand-in for Reactor's, the stand-in, one after), a label with an
`AppThemeBinding`, and a label without a color. During a change from Light to Dark, the app sets
`UserAppTheme = Light`: from the subscriber before, from the subscriber after, or from a `TextColor`
property-changed handler that runs while MAUI applies its bindings (before the event). A control round
sets nothing.

| | Mac Catalyst | iPhone, iPad | Android |
|---|---|---|---|
| The nested set | **suppressed**: MAUI's `TriggerThemeChangedActual` returns while `_themeChangedFiring`, so there is no second event, no binding pass, and no `OnPropertyChanged(UserAppTheme)` (so the application handler doesn't map the new theme). `UserAppTheme` and `RequestedTheme` read Light from then on | the same | the same |
| What the subscribers see | the event's argument stays Dark for every subscriber; `RequestedTheme` reads Light for every subscriber after the nested set, so a subscriber after it sees a disagreement and one before it doesn't | the same | the same |
| From the binding pass | the bound label shows Light briefly (the nested set's value), then MAUI's outer pass overwrites it with Dark | the same | the same |
| Settled: MAUI's bindings | **Dark** (the event's theme) | Dark | Dark |
| Settled: the platform's appearance | **Light** (the label without a color is black) | **Dark** (trait Dark) | **Dark** (AppCompat night mode 2) |
| Recovery | `UserAppTheme = Light` again is a no-op (the setter compares with its field); only a different value (Unspecified) raises an event and re-applies | the same | the same |

A set from inside Reactor's own pass would run inside the same dispatch (Reactor's pass is a subscriber), so
it behaves as the subscriber cases.

After a suppressed nested set, MAUI's three answers disagree: `RequestedTheme` says Light, its bindings say
Dark, and the platform says Light on Mac Catalyst and Dark elsewhere. Nothing reports it.

#### 2.1.2 A forced user theme while the system changes (review D12)

`Characterize_Look_ForcedTheme` and `…_SystemChangedWhileForced`, host-driven, on iPhone, iPad and
Android (Mac Catalyst not run, §2.1). The system goes dark with `UserAppTheme` Unspecified, the app forces
Light, the system changes while forced, and the app returns to Unspecified.

| | iPhone, iPad | Android |
|---|---|---|
| Unspecified under a dark system | one event, Dark; bindings and platform dark | the same |
| The app forces Light | one event, Light; bindings and platform light | the same |
| The system flips while forced | **MAUI doesn't observe it**: `PlatformAppTheme` stays Dark (the forced override hides the system's trait change from MAUI); no event | `PlatformAppTheme` follows the system; no event (`RequestedTheme` stays Light); platform light |
| Back to Unspecified after the system went dark while forced | one event, Dark; correct | the same |
| Back to Unspecified after the system went **light** while forced | **one event, Dark** (the stale `PlatformAppTheme`): bindings Dark while the platform shows Light, never corrected (2 s later, and after another system flip to light: still Dark) | no event (`RequestedTheme` was already Light); correct |

MAUI 11 on iOS: returning to Unspecified after the system changed while a user theme was forced applies a
stale theme for good.

#### 2.1.3 The Disabled state and inherited `IsEnabled` (review D7)

`Characterize_Look_Disabled_Plain` and `…_Disabled_Reactor`, all four devices, the same on each. The style
has a teal background and a `Disabled` state with a gray background and yellow text.

| | Plain MAUI | Reactor, Controls registry | Reactor, direct registry |
|---|---|---|---|
| A local value under a `Disabled` state (implicit style, explicit style, or groups set on the view) | **the state wins while disabled**: a local red background shows gray (`WithFullVsmPriority` promotes a system state's setters above local values, `VisualStateManager.cs` 49–60, 145–165); red again when enabled | the same: Reactor's declared red shows gray while disabled | no visual states: the declared red stays, with the platform's disabled text |
| A parent layout disabled | the child's `IsEnabled` reads false (`IsEnabledCore` ANDs the parent's, `VisualElement.cs` 660–677), it goes to `Disabled`, its platform control is disabled | the same (this registry has no anchored views) | **nothing propagates**: direct children stay enabled on the platform and in look; the **anchored Controls child stays enabled** (its `Parent` is the `DirectViewHost`, so `IsEnabledCore` never sees the direct layout); the layout's own platform view is disabled on Android only (not an input barrier for its children) |
| The child explicitly `IsEnabled = true` under a disabled parent | stays disabled (the parent wins) | the same | stays enabled |
| The parent re-enabled | the child is enabled and `Normal` again | the same | — |

The direct registry has no inherited `IsEnabled` at all today: a disabled direct layout neither disables
nor greys its children, on any platform. That is a defect of the registry, independent of styling.

#### 2.1.4 Android's defaults after a theme change (review D11)

`Characterize_Look_Defaults [controls|direct]` (an app-started change) and `…_Defaults_System [direct]`
(host-started), all four devices. A label, a button, a disabled button and an entry, without colors and
with colors that a render clears after the change.

| | Mac Catalyst, iPhone, iPad | Android |
|---|---|---|
| Views without a color | follow (dynamic system colors) | **stale**: they keep the inflation-time colors (§2.1), both registries, app- and system-started |
| A color cleared after the change (label text, button text and background) | the current theme's default | **the stale inflation-time default**: MAUI restores the color list it cached at the view's first color write (`TextViewExtensions.cs` 66–82, `ButtonHandler.Android.cs` 27–55, 109–119) |
| An entry's placeholder color cleared after the change | the current default | the current default (`#FFFFFF` at 70% in dark) |
| An entry's text color without a value | follows | follows (`#FFFFFF` in dark) |
| The existing view's context after the change | — | **reconfigured**: night mode on, and its theme's attributes re-resolve (`textColorPrimary` white, `textColorSecondary` white at 70%, `textColorHint` white at 70%; disabled variants with them) |
| A fresh view of the same class created on that existing context | — | **the current theme's defaults**, enabled and disabled: `TextView` white at 70% (disabled 21%), `MaterialButton` text black, tint `#512BD4` (disabled white at 38% and 12%), `EditText` hint white at 70%; identical to a fresh view on a context re-themed for the new configuration (`CreateConfigurationContext` + `Maui.MainTheme.NoActionBar`) |

**Amended (spec 909 V-15, which lands with phase 5):** the entry rows hold for a Controls entry, which
follows because MAUI's `InputView` maps its text and placeholder colors again on `RequestedThemeChanged`. A
direct entry, measured later under a host-started change, kept its previous theme's colors on Android (black
text at 87% in dark) until `DirectEntry` did the same re-map, which it now does on every platform (rule 2).

So the current defaults are recoverable natively, without hard-coded colors and without remounting: a
fresh platform view of the same class on the view's own (already reconfigured) context carries them, in
every state. Only views that already exist, and colors MAUI restores from its cache, are stale.

#### 2.1.5 Where a Controls view's value comes from (review round 2, E1)

`Characterize_Look_ValueSources`, all four devices, the same on each. `BindableObject.IsSet` on a label's
`TextColor` (and a button's `TextColor` and `BackgroundColor`):

| Source | `IsSet` | Value |
|---|---|---|
| nothing | **false** | null |
| a local value | true | the value |
| an implicit style | true | the style's |
| a local value cleared over an implicit style (Reactor's clear) | true | the style's |
| an explicit style | true | the style's |
| a themed style setter (`AppThemeBinding` in a setter) | true | the theme's |
| an `AppThemeBinding` on the view | true | the theme's |
| a `DynamicResource` | true | the resource's |
| a `Disabled` state's setter, active | true | the state's |
| the same state unapplied, the style having a normal setter | true | the style's |

`IsSet` is false exactly when no MAUI source supplies the value (`BindableObject.cs` 246–254: any
specificity other than the default counts). It is the test for "the platform's default is what shows".

#### 2.1.6 Android's resolver measured inside the change (review round 2, E1, E2)

`Characterize_Look_AndroidResolver [app|system]`, Android. Reference views are built with MAUI's own
recipes (`MauiTextView`, `MauiMaterialButton`, `MauiAppCompatEditText`) **inside a `RequestedThemeChanged`
subscriber**, disposed after reading, and compared with fresh handler-created views mounted after the change.

| | App-started (`UserAppTheme`) | System-started (`cmd uimode night`) |
|---|---|---|
| The event's thread | main | main |
| The views' contexts at the event | already reconfigured (night): the label's `MainActivity > ContextThemeWrapper > …`; the button's `ContextThemeWrapper > MauiMaterialContextThemeWrapper > MainActivity > …` (MAUI wraps it, a second theme overlay) | the same |
| Reference `MauiTextView` on the label's context | `#FFFFFF` at 70% (disabled 21%), cold 0.4 ms, warm 0.1 ms | the same, cold 0.9 ms |
| Reference `MauiMaterialButton` (MAUI's recipe on the handler's base context) | text black (disabled white 38%), tint `#512BD4` (**disabled black 12%**), 0.5 ms | text black, tint `#512BD4` (**disabled white 12%**), 2.4 ms |
| `MaterialButton` on the button's own wrapped context | the same as the recipe | the same |
| `MauiAppCompatEditText` hint | white 70% | the same; 0.9–4 ms with the button |
| **Fresh handler-created views after the change** | **identical to the in-event references, in every state** (including the black disabled tint) | identical (white disabled tint) |
| Existing views | label and button stale; the entry's hint current | the same |

The in-event references equal what MAUI itself creates after the change, for both overlays and both
starts. App- and system-started changes differ in one Material resource (the disabled tint); the
references follow MAUI either way, so the resolver's target is "what MAUI would create now", not a
guessed color.

**The repair, gated by ownership.** Writing the reference list only where `IsSet` is false: the plain
label is repaired; labels with an implicit style, a local value cleared back to a style, and a themed
style setter are left to MAUI and keep their values. A repaired button's list carries its states: disabled
shows the dark theme's disabled text (white 38%), re-enabled the dark default (black).

**MAUI's own clears.** A button whose only `TextColor` setter is in its `Disabled` state: re-enabling makes
MAUI map `TextColor` with null and restore the list it cached at creation (stale white). A `TextColor`
mapping appended to MAUI's mapper that, for a repaired view whose value is null, re-writes the reference
list after MAUI's mapping, restores the current default (counted: one re-apply); without the appended
mapping the stale cache shows.

#### 2.1.7 Divergence, threads and settling (review round 2, E9, E10)

`Characterize_Look_Divergence`, all four devices, the same pattern on each.

| | Mac Catalyst | iPhone, iPad | Android |
|---|---|---|---|
| The event's thread and dispatchers | main; the window's and the application's dispatchers need no dispatch | the same | the same |
| A normal app-started change: the platform's appearance | the trait collection still old at the event and right after the set; **new at frame 1** | the same | night mode **already new at the event** |
| Four `AppThemeBinding` labels; a nested set from the second one's handler during MAUI's binding pass | **split**: the first two show the announced theme (Dark), **the last two the nested one (Light)**: `AppThemeBinding.GetValue` reads `RequestedTheme` when it applies | the same | the same |
| An `AppThemeBinding` mounted after the divergence | the nested theme (Light) | the same | the same |
| A Reactor root mounted after it | its `AppThemeBinding` label Light; `UseAppTheme` returns Light | the same | the same |
| The platform after it | Light | Dark | Dark |

So after a suppressed nested set there is no consistent answer: MAUI's announcement says Dark, `RequestedTheme`
says Light, bindings applied before the nested set and the platform (except on Mac Catalyst) say Dark, and
bindings applied after it, and everything mounted later, say Light.

#### 2.1.8 The repair hook, and MAUI's own enabling (review round 3, F1, F2)

**The repair hook (F1), `Characterize_Look_RepairHook`, Android.** A stand-in for §2.9's hook: live views
registered as owned at mount and unregistered at unmount; on each `TextColor` mapping it rechecks
registration, the handler's identity and platform view, and `IsSet`, then resolves a reference for the
current generation (built with MAUI's recipe on the view's handler context, cached per generation) and writes
it natively. Each case has a control.

| Case | With the hook | Control |
|---|---|---|
| (a) Mounted disabled under a `Disabled`-only `TextColor` setter, Light→Dark while disabled, enabled | while disabled: 6 mappings, 0 writes (`IsSet`, the state owns it); enabled: one write of the **generation-2 (Dark)** reference: black, the current default | no hook: MAUI's cached Light-era list, white (stale) |
| (b) Repaired in Dark, a `Disabled` setter takes over, Dark→Light while it holds, re-enabled | while held: skipped ("a MAUI source owns the value"); re-enabled: one write of the **Light** reference, white (equal to a fresh reference under Light) | replaying the list retained from Dark: black (wrong) |
| (c) Unregistered (Reactor's unmount) before MAUI maps | 0 writes | the registered positive control: 1 write |

Totals: 15 mappings, 4 writes, 11 skips, 2 snapshots built (one per generation used). Gating on live
ownership plus `IsSet` at each invocation, and resolving for the current generation, gives the right color in
all three cases; replaying a retained list doesn't.

**MAUI's own enabling (F2), `Characterize_Look_MauiEnabling [controls|direct]`, Android and Mac Catalyst,
the same on both.** A Controls button disabled by its XAML style (`.Style`), one disabled by a local write
(`.Set`), and a Controls layout disabled by its XAML style holding a Controls button and a button that is
direct on the direct registry.

| | Controls registry | Direct registry |
|---|---|---|
| A XAML-style or local `IsEnabled = false` on a Controls button | disabled (MAUI) | the same |
| The XAML-disabled layout's Controls children | disabled (MAUI's inheritance) | the same |
| The XAML-disabled layout's **direct** child | — | **enabled**: MAUI propagates to logical children only |
| `IsSet(IsEnabled)` | **true on every view, including children with no own value** (the coerced inherited value counts), so `IsSet` can't separate own from inherited enabling | the same |
| Reading back the source | a local `true` over the style reads true; cleared, the style's false reads back | the same |
| Reactor's parent disabled and re-enabled, an unrelated child render | no change, no `IsEnabled` events (every view stays false) | the same |
| The layout enabled by a local write outside Reactor, then cleared | `PropertyChanged(IsEnabled)` on the layout and on each Controls descendant, both ways | the same on the layout and the Controls child; the direct child stays enabled throughout |

**A MAUI defect found on the way.** A Controls layout on the direct registry (a layout with a Controls-only
setting) whose children are a direct view followed by a Controls view doesn't mount: MAUI's
`Layout.Insert(index, child)` passes the *view* index to `InsertLogicalChild` (`Layout.cs` 245–260), which
counts only `Element`s. When the view index exceeds the number of `Element` children it throws
`ArgumentOutOfRangeException`; otherwise it inserts the logical child at the wrong logical position (§2.1.9).
Every platform. Filed upstream as [dotnet/maui#40758](https://github.com/dotnet/maui/issues/40758). §2.11
works around it without detaching siblings.

#### 2.1.9 Inserting without detaching, and the enabling layers (review round 4, G1, G3, G4)

**Insertion candidates (G1), `Characterize_Look_MixedInsert [S0–S3]`, all four devices.** A Controls
`VerticalStackLayout` holding a direct label, a **focused `Entry` with a selection (2+3) and the soft keyboard
up**, another direct label and a Controls label; a Controls label inserted at index 1. Native and logical
order, the entry's focus, selection and IME, its `Loaded`/`Unloaded`/`Focused`/`Unfocused`/`ParentChanged`/
`HandlerChanging` events, native and handler identity, Android's attach and layout child counters, frames.

| Candidate | Result (all four devices unless noted) |
|---|---|
| S0: MAUI's `Insert` as is | here no throw (the index, 1, doesn't exceed the one `Element` child), but **the logical order is wrong** (`entry, inserted, c3` while the views are `d0, inserted, entry, …`); with no `Element` before it, it throws (§2.1.8) |
| S1: the views after the index removed and re-added | correct order, but **the entry loses focus, the soft keyboard and first-responder status** (`Unfocused`, `Unloaded`, two `Loaded` and two `ParentChanged`; Android: detached and re-attached, 3 children removed and 4 added); cost grows with the suffix |
| **S2: logical stand-ins** for direct children (a logical-only `VisualElement` per direct child, added and removed with the public `AddLogicalChild`/`InsertLogicalChild`/`RemoveLogicalChild` at the same position) | correct native **and** logical order; **the entry keeps focus, selection, the keyboard and first-responder status**; no events but the entry's existing `Loaded`; same native view and handler; Android: 0 children removed, 1 added, the entry neither detached nor re-attached; frames identical to S0's |
| S3: each direct child wrapped in a Controls `Grid` | the same as S2 for the entry and order; frames identical in a stack; but one extra Controls view per direct child (cost below), and grid and flex placement would have to move to the wrapper |

Accessibility focus wasn't measured directly (no screen reader is automated here); S2 performs no native
removal or detach on any sibling (Android's counters: 0 removed, 0 detached), which is the path that clears
it. Reactor component state and effects aren't touched by any candidate: all four only rearrange native
children of one layout, with no node change. On iOS a platform-owned trailing `UIView` sits in the layout's
subviews while the entry is first responder; it vanishes in S1 because the entry loses focus.

**Cost (G1, G4), `Characterize_Look_MixedInsertCost`.** One Controls label inserted at index 1 of a Controls
layout holding one direct label and 300 Controls labels (median of rounds 2–4), and mounting 300 direct
labels into a Controls layout until first layout:

| | Mac Catalyst | iPhone | iPad | Android |
|---|---|---|---|---|
| One insertion, S1 | 166 ms | 141 ms | 152 ms | 6.4 ms (300 children removed, 301 added) |
| One insertion, S2 | 4.5 ms | 5.6 ms | 5.3 ms | 2.7 ms (0 removed, 1 added) |
| Mounting 300 direct labels, bare | 259 ms | 290 ms | 298 ms | 85 ms |
| Mounting with stand-ins (S2) | 291 ms | 298 ms | 318 ms | 64 ms |
| Mounting in wrappers (S3) | 467 ms | 518 ms | 553 ms | 107 ms |

S2 costs the same as bare within noise; S3 costs 60–90% more on Apple's platforms.

**The enabling layers (G3), `Characterize_Look_EnablingLayers`, all four devices, the same on each.**

| Sequence | Result |
|---|---|
| (A) Plain MAUI: a parent disabled, the app writes its child's local `IsEnabled = false`, the parent re-enabled | the child stays disabled (the app's value) |
| (B) The same with Reactor's inherited `false` written on the child's manual layer and cleared on re-enable (F2's design) | **the child is enabled: the app's value is gone**, because `SetValue` and `ClearValue` share the manual layer (`ManualValueSetter`) |
| (C) An owned adapter: a logical-only `VisualElement` whose `IsEnabled` Reactor writes, with the Controls button as **its logical child** (`AddLogicalChild`), the button placed visually in a direct layout | the adapter disabled: the button disabled (MAUI's `IsEnabledCore`), one `IsEnabled` event; the app's local `false`, then the adapter re-enabled: **the button stays disabled (the app's value kept)**; the app clears it: enabled; an implicit style and an `AppThemeBinding` reach the button through the adapter (text yellow, background red → blue on a theme change) |
| (C') The same adapter as the button's `Parent` only, not its logical child (Reactor's anchoring today) | the adapter disabled: **the button stays enabled**: MAUI propagates `IsEnabled` to logical (visual-tree) children only (`VisualElement.cs` 1966–1976), so `Parent` alone carries resources but not enabling |

So MAUI already inherits enabling between Controls views through `IsEnabledCore` and logical children; Reactor
needs to cover only direct views (which it owns) and Controls views whose MAUI chain doesn't reach the
source, and an adapter in that chain does it without writing the child's manual layer.

#### 2.1.10 One bridge topology (review round 5, H1)

`Characterize_Look_Bridges [T1|T3a|T3b]`, all four devices, the same on each. **H**, a Controls stack, holds
`[A, D, C]`; **D**, a direct layout, holds `[B, E, F]`; **F**, a nested direct layout, holds `[G, I]` (A, C, B
and G Controls; D, E, F and I direct). Built off-window, then shown. The traversal is the device runner's
(`Runner.cs` 111–122: down from the window through `IVisualTreeElement.GetVisualChildren`, no dedup); each
node's `GetVisualParent` is compared with the node that enumerated it. Then: a `BindingContext` set on H after
mount and changed; an implicit `Button` style in H's resources; a theme change (an `AppThemeBinding` on B);
H disabled and re-enabled; D's bridge disabled (Reactor's write for D's state); `Window` and `IsLoaded` on B
and G; H's native child count; the bridges' handlers.

| | T1: round 4's separate stand-in (in H, slot-aligned) and adapters (D's under H, F's under D's), MAUI's projection | T3a: **one bridge per direct view** (`bridge(D)` slot-aligned in H; `bridge(F)` under `bridge(D)`; B and G their bridges' logical children); H a Reactor subclass whose projection lists its **views** | T3b: T3a, and each bridge **pulls** MAUI's propagated state when its logical parent's changes |
|---|---|---|---|
| Traversal under H | `H > A > adapter > C > adapter > B > adapter > G`: **bookkeeping enumerated (3), the direct views D, E, F, I never** (a stand-in that presented D would enumerate B twice: through D and through D's adapter) | `H > A > D > B > E > F > G > I > C`: **every real view once, in slot order, no bridge** | the same |
| `GetVisualParent` against the enumerator | consistent, but over bookkeeping nodes | D → H, E → D, F → D, I → F, A and C → H; **B → `bridge(D)` → D and G → `bridge(F)` → F** | the same |
| `BindingContext` set after mount, then changed | B and G follow both | the same (BindingContext follows logical children, which the projection doesn't change) | the same |
| H's implicit style; a theme change | B and G yellow; B's background follows the theme | the same | the same |
| `Window` on B and G | set | **null**: H's projection no longer pushes to the bridge, and the bridge took its `Window` when H had none | set |
| H disabled | A, B and G disabled | **only A**: MAUI's propagation walks `GetVisualChildren`, which now skips the bridge | A, B and G disabled (2 pulls) |
| D's bridge disabled (Reactor's write) | B and G disabled | the same | the same |
| H's native child count; bridges' handlers | 3; null (no native peers) | 3; null | 3; null |

So one bridge per direct view, a projected Controls layout and a pulling bridge give a unique, slot-ordered
enumeration of real views with no bookkeeping in it, live `BindingContext`, resources, styles, themes,
enabling and `Window`, and no native peers. **One difference remains, fixed by MAUI:** a Controls view's
visual parent is its logical parent (`Element.cs` 616–620: `GetVisualParent() => Parent`), and its logical
parent must be an `Element`, which a direct layout isn't. So a Controls view inside a direct layout reports its
bridge as visual parent, and the bridge reports the direct layout: an upward walk from B reaches D through one
bookkeeping hop, while the downward walk never shows it. Wrapping B in a Controls container doesn't help (the
wrapper's visual parent is again its logical parent).

#### 2.1.11 Projected layouts' styles, the first direct child, input transparency (review round 6, J1–J3)

All four devices, the same on each except where stated. The source is MAUI 11 at `4e6582f`.

**What MAUI does.**
- **Implicit styles key on the element's own type.** `StyleableElement`'s constructor builds `MergedStyle(GetType(),
  this)` (`StyleableElement.cs` 20). `MergedStyle.RegisterImplicitStyles` registers one dynamic resource per type
  from `GetType()` up to `View`, keyed by `Type.FullName`. `OnImplicitStyleChanged` applies the first style found,
  and a base type's style only if it has `ApplyToDerivedTypes`. `ReRegisterImplicitStyles`, the only other path,
  is internal and has no callers. A subclass is therefore a different first key: an app's
  `VerticalStackLayout` style without `ApplyToDerivedTypes` doesn't reach it. That is the same gap `ReactorScrollView`
  documents (`ScrollBridge.cs` 5–8).
- **A stock layout enumerates its logical children.** `Element`'s `IVisualTreeElement.GetVisualChildren()` returns
  `LogicalChildrenInternal` (`Element.cs` 616–617), and `Layout` lists the interface without re-implementing it.
- **The input-transparency cascade walks `Parent` through containers only.** `InputTransparentCore`
  (`VisualElement.cs` 688–709) climbs `Parent` while it is an `IInputTransparentContainerElement`, an internal
  interface that Controls' `Layout` implements. A child's explicit `false` doesn't escape a cascading ancestor.
  A container propagates `CascadeInputTransparent` changes only while it is transparent
  (`InputTransparentContainerElement.cs`). Natively a layout's transparency covers only itself (iOS
  `LayoutView.HitTest`; Android `LayoutViewGroup.OnTouchEvent`), so the cascade exists only as each child's
  coerced value.
- **Coerced locals can lose to a style that attaches later.** `SetValue` runs a property's coerce callback before it
  resolves specificity (`BindableObject.cs` 668). `IsEnabled`'s and `InputTransparent`'s callbacks cache the
  incoming value (`_isEnabledExplicit`, `_inputTransparentExplicit`, `VisualElement.cs` 1876–1905), even from a setter
  that doesn't win. The next propagation's `RefreshPropertyValue` writes that cache back at `FromHandler`
  specificity (`BindableObjectExtensions.cs` 14–29). So a local written before an implicit style with the opposite
  setter attaches loses to the style.

**(J1) Implicit styles: stock, a plain subclass and a shadow subclass.** `Characterize_Look_ImplicitStyleIdentity`
runs each scenario on the five layout kinds the direct registry can create with direct children
(`VerticalStackLayout`, `HorizontalStackLayout`, `Grid`, `FlexLayout`, `AbsoluteLayout`). For each kind:
- the **stock** type, which is plain MAUI and the oracle;
- a **plain subclass**, round 5's projection and the negative control;
- a **shadow** subclass (candidate c'). It lives in an assembly that references Controls only through an extern
  alias (`tests/Reactor.Maui.DeviceTests.Shadow`), so its full name is the stock type's, for example
  `Microsoft.Maui.Controls.VerticalStackLayout`.

Each candidate sits alone in a `ContentView` whose resources hold the styles, with a Controls button child.

| Scenario | stock (oracle) | plain subclass | shadow |
|---|---|---|---|
| the kind's style (padding 7, teal) | 7, teal | **none** | = stock |
| the kind's style, `IsEnabled` false | layout and child disabled | **enabled** | = stock |
| a `Layout` style without `ApplyToDerivedTypes` | none | none | = stock |
| a `Layout` style with `ApplyToDerivedTypes` (11, orange) | 11, orange | = stock | = stock |
| the kind's style beside a derived `Layout` style | 7 (the first key wins) | **11** | = stock |
| the kind's style with a themed setter: Light, Dark, Light | red, blue, red | **none** | = stock |
| the kind's style; declared 3; cleared | 7, 3, 7 | **0, 3, 0** | = stock |
| the kind's style replaced (13), restored (7), removed | 7, 13, 7, **7** | **0 throughout** | = stock |

- Over 40 kind × scenario pairs per device, the shadow mismatches stock **0** times; the plain subclass mismatches
  30 (every pair except the `Layout`-typed styles).
- A shadow type has the stock full name and `is VerticalStackLayout` holds. `GetType() == typeof(VerticalStackLayout)`
  doesn't, and the assembly differs.
- The last row also shows that **removing an implicit style from any element's resources leaves it applied**, on
  stock too. This is a MAUI issue (§2.16), not only for `Application.Resources`.

**(J1) Projection: (a), (b), (c').** `Characterize_Look_Projection` uses round 5's tree: H → `[A, D, C]`; D (direct)
→ `[B, E, F]`; F (direct) → `[G, I]`. Afterwards a Controls X is inserted at view index 1 and a Y is added at the
end.

| | (a) stock H, no bridge | (b) stock H; Layout bridges that represent their direct views in enumeration; no pull | (c') shadow H; Layout bridges kept out of enumeration; pull |
|---|---|---|---|
| H's `GetVisualChildren` | A, C | A, bridge(D), C | A, D, C |
| Traversal under H | `H > A > C`: D's whole subtree is missing | `H > A > bridge(D) > B > E > bridge(F) > G > I > C`: no duplicates, but **D and F are never enumerated**: handler-less bridges take their place, and E's `GetVisualParent` is D, not its enumerator | `H > A > D > B > E > F > G > I > C` (round 5's T3b) |
| `Window`, H's button style, `BindingContext` on B and G | none (B keeps the default text color) | all three | all three |
| H disabled | B and G stay enabled | disabled, 0 pulls (H's propagation reaches the bridge in its logical list) | disabled, 2 pulls |
| After `Insert(1, X)`, `Add(Y)` | logical `A, X, C, Y` | logical `A, X, bridge(D), C, Y`; **traversal follows logical order** | the same logical order; traversal follows the views |

- **(a) is ruled out:** stock layouts project logical children.
- **(b)** keeps MAUI's style semantics because the types are stock, and needs no pull. But the bookkeeping becomes
  the managed identity of D and F. A tool looking for D by its `AutomationId` or by its native view can't find it,
  because the bridge has no handler and no frame. The traversal order also becomes the logical order, so under
  §2.11.1 rule 8's tail placement (a fixed #40758) it would be wrong.
- **(c), a supported way for a subclass to keep its base type's style identity, doesn't exist.**
- **(c')**, the full-name shadow, matches stock in every case and keeps T3b's projection.

**(J2) The first direct child.** In `Characterize_Look_FirstDirectChild`, a layout `[Entry e1, Label l2, Entry e3]`,
with e3 focused and a selection of 2+3, gains a direct child at index 1. MAUI raises `Loaded` once for a late
subscriber, so events are counted only after the action.

| | Projection-capable from mount (a shadow layout; the direct view inserted, its bridge placed in the slot) | Replaced on the first direct child (the negative control) |
|---|---|---|
| The layout and its native view | the same | new |
| e3: focus or first responder, selection, IME (Android) | kept: 2+3, the IME shown | **lost**: not focused, the IME hidden (the selection value is kept) |
| e3's events | none | `Unfocused`, `Unloaded`, `Loaded`, `ParentChanged` ×2; e1 `ParentChanged` ×2 |
| Android natively | e3 not detached; the layout gains 1 child and loses none | e3 detached and re-attached; 3 children removed |
| Time, including creating D | 2.3 ms (Android) to 9.0 ms (Mac) | 13 to 36 ms |
| Traversal afterwards | `H > e1 > D > B > l2 > e3` | the same, under the new layout |

**(J3) Input transparency.** `Characterize_Look_InputTransparency` has a Controls layout H → a direct layout D
→ `[Controls button B, direct button E]`; in P, D and E are a `VerticalStackLayout` and a Controls button. A
backdrop button fills the cell under H. Each case sets its inputs after mount and resets them first. Then it
hit-tests natively at B's and E's centers:
- on iOS and Mac Catalyst, UIKit's window hit test;
- on Android, a down/up pair dispatched to the decor view, counting clicks.

The topologies:
- **P**, plain MAUI: the oracle.
- **A**, the current product: B's `Parent` is H, and B isn't H's logical child.
- **V**, round 5's bridge, a `VisualElement` that pulls.
- **L**, a bridge that is a `Layout`. It pulls `CascadeInputTransparent` too, and the direct views' written
  transparency is computed from it as Reactor would.
- **M**, L without the `CascadeInputTransparent` watch.

Results as "tap B → / tap E →"; ✗ marks a mismatch with P:

| Case | P | A | V | L | M |
|---|---|---|---|---|---|
| c1 nothing transparent | B / E | = | = | = | = |
| c2 H transparent, cascading | back / back | ✗ B / E | ✗ B / E | = | = |
| c2' c2, then undone | B / E | = | = | = | = |
| c3 H transparent, not cascading | B / E | = | = | = | = |
| c4 B transparent | back / E (iOS, Mac: H's layout view / E) | = | = | = | = |
| c5 H cascading, B explicitly `false` | back / back | ✗ back / E (iOS, Mac: H's layout view / E) | ✗ B / E | = | = |
| c6 D transparent (cascade defaults to true) | back / back (iOS, Mac: H's layout view for both) | ✗ B / E | ✗ B / E | = | = |
| c7 H transparent, cascade false → true | back / back | ✗ B / E | ✗ B / E | = | ✗ B / E |

What the table shows:
- **L matches plain MAUI** in every case on every device.
- **The current product (A) already diverges.** B, which isn't in H's logical list, is never refreshed after mount
  (c2, c7). D's own transparency never reaches B (c6). The direct button E never cascades.
- **V breaks the cascade** at the bridge, which isn't a container.
- **M shows the `CascadeInputTransparent` watch is load-bearing.** A cascade change on an already-transparent
  parent doesn't change its `InputTransparent`, so nothing else wakes the bridge.
- On iOS and Mac Catalyst, UIKit stops at H's layout view where Android falls through to the backdrop. This is the
  same in every topology, so the comparison is per platform.

**Styles that reach Reactor's own nodes.** `Characterize_Look_StyleShield` uses a `ContentView` whose resources
hold, in turn, three styles:
- a `Layout` style with `ApplyToDerivedTypes`: padding 21, `IsEnabled` false, `InputTransparent` true,
  `CascadeInputTransparent` false;
- a `Grid` style without `ApplyToDerivedTypes`: padding 23;
- a `Grid` style with it: padding 25.

The same resources hold a button style setting `IsEnabled` false and `InputTransparent` true.

| Node | `Layout`, derived | `Grid` | `Grid`, derived |
|---|---|---|---|
| A Layout bridge, bare (the positive control) | 21, disabled, transparent, not cascading | untouched | untouched |
| The bridge with Reactor's three locals written **before** parenting | 21, **disabled, transparent**, cascading | untouched | untouched |
| The same locals written **after** the style applied | 21, enabled, not transparent, cascading | untouched | untouched |
| **Shielded**: an empty style keyed by the bridge's own type in its resources | 0, enabled, not transparent, cascading | untouched | untouched |
| The shielded bridge's Controls `Grid` child (the shield mustn't hide the app's style from it) | 21 | 23 | 25 |
| Reactor's `DirectViewHost`, bare | **21** | 0 | **25** |
| `DirectViewHost`, shielded | 0 | 0 | 0 |
| Stock buttons with local `IsEnabled` true, `InputTransparent` false, written before parenting (the coercion fact above) | disabled, transparent | disabled, transparent | disabled, transparent |
| The same, written after | disabled (its parent is), not transparent | enabled, not transparent | enabled, not transparent |

What the table shows:
- A bridge that is a `Layout` takes the app's derived `Layout` styles.
- Locals don't shield `IsEnabled` or `InputTransparent`, which follows from MAUI's coercion.
- The own-type key does shield, because MAUI's first-match rule takes it before any base type's key. It hides
  nothing from the bridge's children.
- `DirectViewHost`, a node plain MAUI doesn't have, takes derived `Grid` and `Layout` styles today.

#### 2.1.12 Projection options against the full style matrix; shield timing; leaf bridges (review round 7, K1–K4)

All four devices, the same results on each. The MAUI source is at `4e6582f`.

**What MAUI does (beyond §2.1.11).**
- **Class styles compare type identity.** `MergedStyle.OnClassStyleChanged` keeps a class style only if
  `Style.CanBeAppliedTo(GetType())`, which is true for the exact `TargetType`, or for a base type with
  `ApplyToDerivedTypes`. So any subclass misses a non-derived class style for its stock base type.
- **`BasedOn` checks assignability.** `Style.BasedOn` requires `BasedOn.TargetType.IsAssignableFrom(TargetType)`.
  A stock-type style can't be based on a style for a subclass; it throws `ArgumentException`.
- **Dynamic resources fall back to `Application.Current.Resources`** when the element's parent chain doesn't
  resolve them (`ResourcesExtensions.TryGetResource`, about line 169). `MergedStyle` registers its keys in the
  base constructor, so **app-level implicit styles apply during construction, before any derived constructor
  runs**: their setters and behaviors run on a parentless element.
- **`ResourceDictionary.Remove` raises no change** (`ResourceDictionary.cs` 323–326). That is the cause of
  §2.1.11's style that stays applied.

**K1: the style matrix.** `Characterize_Look_StyleMatrix [kind]` runs 23 cases on each of the five layout kinds (this text said 22; the table lists 23).
Each candidate runs alone in its own tree, and stock is the oracle:

| Group | Cases |
|---|---|
| I: implicit | I1–I8: §2.1.11's eight scenarios (the kind's style, an `IsEnabled` setter, `Layout` styles with and without `ApplyToDerivedTypes`, the first key against a derived style, a themed setter, a declared value then cleared, a style replaced, restored and removed) |
| C: style classes | C1 a non-derived class style for the stock type; C2 derived; C3 an implicit style 7 under a class style 15; C4 a declared value over a class style; C5 the class on a stock descendant of the same kind; C6 the class list replaced |
| E: explicit | E1 an explicit stock-type `Style` |
| R: runtime styles from `GetType()` | R1 `new Style(layout.GetType())` added beside the kind's implicit style, with a stock sibling; R2 a `GetType()` style based on the stock style; R3 a stock-type style based on a `GetType()` style |
| A: application | A1 an `Application.Resources` style, with a behavior, present before the layout is constructed |
| N: scopes | N1 nested scopes, the inner replaced, then the outer; N2 the layout moved to a scope without the style and back |
| V, B | V1 the style's `Disabled` visual state (enabled, disabled, enabled); B1 the style's behavior, then the style replaced |

Mismatches against stock, identical on every kind and every device:

| Candidate | Mismatches (of 23 per kind) |
|---|---|
| A plain subclass (round 5's projection; negative control) | 17: I1, I2, I5–I8, C1, C3, C5, C6, R1, R3, A1, N1, N2, V1, B1 |
| (c′) the shadow full name (round 6) | **5: C1, C3, C5, C6, R3.** Every non-derived class style misses it, and a stock style can't be based on its `GetType()` style. In R1 the `GetType()` style's key is the stock key, so it also restyles every stock layout of the kind in scope (equal to the oracle only by that collision). |
| **(1) a uniquely named subclass with implicit-resource aliasing** | **2: R1, R3.** R1: a `GetType()` style reaches the projected layout but not a stock sibling (in the oracle, `GetType()` is the stock type, so it reaches both). R3: as for any subclass. |
| **(2) stock layouts with representing bridges** | **0 by construction:** the layouts *are* stock |

How (1) works, the implementation the matrix ran:
- **Two trackers.** Each projected layout owns two logical-only trackers reading MAUI's own dynamic-resource
  resolution. One is parented to the layout, for the stock key, so the layout's own resources count. The other is
  parented to the layout's parent, for the layout's own key and its style classes, so the alias never reads
  itself.
- **The alias.** It publishes the same `Style` object under the layout's own key in a merged dictionary of the
  layout's resources: the upstream own-key style if any, else the stock-key style.
- **Class styles.** It republishes each class list with a wrapper per non-derived stock-type style
  (`new Style(projected) { BasedOn = s }`) ahead of the original list. The originals keep stock descendants
  correct (C5).

Costs of (1):
- two extra elements, four or more dynamic resources and a merged dictionary per layout;
- class changes must be reported by Reactor's `.StyleClass` path; a `.Set(l => l.StyleClass = …)` bypasses it;
- an app that replaces the layout's `Resources` drops the alias;
- R1 and R3 differ observably for an app holding the layout through `.Ref<Grid>()`.

**K2: when app styles reach a bridge.** `Characterize_Look_ShieldTiming` puts a derived `Layout` style in
`Application.Resources`. The style sets an attached probe, whose changes are counted per target, and carries a
counting behavior. The counts are setter changes / behavior attaches / padding:

| Node | After construction | Parented; live page; theme switch; moved |
|---|---|---|
| A bare bridge (positive control) | 1 / 1 / 21 | unchanged |
| A stock `Grid` (positive control) | 1 / 1 / 21 | unchanged |
| A bridge shielded in its own constructor (per-node dictionary) | **2 / 1 / 0**: applied during the base constructor, then removed | unchanged |
| A bridge shielded in its own constructor, **with the bridge type's shield also in `Application.Resources` before construction** | **0 / 0 / 0** | 0 / 0 / 0 |

So a per-node shield comes too late: the base constructor has already run the setters and attached the behavior.
The app-level entry is resolved by the same fallback during construction, so it wins first.

**K3, K4: leaf bridges with every direct primitive.** In `Characterize_Look_LeafBridges`, a Controls stack H holds:
- label A;
- each direct primitive: label, button, entry, image, check box, switch, slider, progress bar and activity
  indicator;
- a direct `VStack` holding Controls button B and a direct label;
- a direct `Grid` holding Controls label G;
- label C.

Afterwards the entry is removed and re-inserted elsewhere, and a new direct label is inserted at index 1.

| | (2) stock H, each direct child with a representing bridge in its slot (leaves enumerate nothing), shielded | (1) aliased H, bridges out of enumeration |
|---|---|---|
| Traversal (no dedup) | `H > A > bridge(dLabel) > bridge(button) > … > bridge(spinner) > bridge(dStack) > B > dInner > bridge(dGrid) > G > C`: 0 duplicates, 11 bridges, no crash | `H > A > dLabel > button > … > spinner > dStack > B > dInner > dGrid > G > C`: 0 duplicates, no bridges |
| Normalized (a bridge read as the view it presents) | identical to (1)'s traversal | — |
| `GetVisualParent` mismatches | `dInner` (a direct view's parent is its direct layout, not that layout's bridge) | B and G (decision 16's hop) |
| MAUI's `GetVisualTreeDescendants` | 17 nodes, 11 bridges, no exception | 17 nodes, 0 bridges |
| MAUI's hit-test helper `GetVisualTreeElements` at B | `B, H, ScrollView, ContentPage`: the bridge has no frame, so **the direct layout is missing from the chain** | `B, dStack, H, ScrollView, ContentPage` |
| Native taps: the direct button, B | 1, 1 | 1, 1 |
| After the removal, re-insertion and insertion | the same shape, 12 bridges, logical order slot-aligned | the same |
| Bridges' handler attachments; layout-manager calls | 0; 0 (here, in the shield fixture, and after the hit-test helper) | 0; 0 |

**(2) under J2's and J3's fixtures.** Two runs repeat round 6's fixtures with a stock H and a shielded,
representing Layout bridge **that doesn't pull**:
- **First direct child** (`[stock layout, representing bridge]`): the same layout and native view; e3 keeps
  focus, selection, IME and first-responder status; no events; Android: e3 not detached, the layout gains 1
  child and loses none. The traversal is `H > e1 > bridge(D) > B > l2 > e3`, and **every `GetVisualParent` is its
  enumerator**: B's parent is its bridge.
- **Input transparency** (`[S]`): c1–c7 equal plain MAUI's (P) on every device, with 0 pulls. A stock H
  enumerates the bridge, so MAUI's own propagation, `CascadeInputTransparent` included, reaches it, and through
  the bridge's enumeration B.

#### 2.1.13 Shield ownership (review round 8, L1)

`Characterize_Look_ShieldOwnership`, all four devices, identical. Each scenario starts with three live bridges in
the page:
- two with node shields;
- one with only the application shield (the positive control: the mutation path is live);
- and a stock `Grid` (the positive control for application-level styles).

Then the app mutates something, and a new bridge is constructed after Reactor's check. Counts are behavior
attaches / probe-setter changes / padding. The two designs:
- **Round 7:** one shared `Style` object in `Application.Resources` and in every node's dictionary, with a
  key-exists check.
- **Round 8:** a private empty `Style` per node, never published, and a constructor shield that Reactor owns and
  validates (reference and contents), with replace and report on any mismatch.

| Mutation (with live nodes) | Positive controls after it | Round 7: live nodes; the next node | Round 8: live nodes; the next node; report |
|---|---|---|---|
| S1 the application shield's `BasedOn` set in place (to a derived `Layout` style) | application-shield-only bridge 1/1/21 | **1/1/21** (via `Style.BasedOnChanged`); **1/1/21** | 0/0/0; 0/0/0; "owned shield modified" |
| S2 a setter and a behavior added to the application shield in place | application-shield-only 1/0/0 (an added behavior attaches to live targets; an added setter applies only to later ones) | **1/0/0**; **1/1/0** | 0/0/0; 0/0/0; "owned shield modified" |
| S3 `Application.Resources` replaced by one holding a derived `Layout` style | stock `Grid` 1/1/21; application-shield-only bridge 0/0/0 (a replacement doesn't remove the old shield from existing nodes) | 0/0/0; 0/0/0 (the key is missing, so it is re-added) | 0/0/0; 0/0/0; no report |
| S4 `Application.Resources` replaced by one whose merged dictionary holds a bridge-type style | application-shield-only 1/1/21 | 0/0/0; **1/2/0** (the key exists, so it passes) | 0/0/0; 0/0/0; "non-owned entry" |
| S5 an app style for the bridge type written under the reserved key | application-shield-only 1/1/21 | 0/0/0; **1/2/0** | 0/0/0; 0/0/0; "non-owned entry" |

So with one shared object, an in-place change to the published shield reaches every live node, and a key check
lets a foreign entry reach the next node. With private node shields and a validated owner, nothing reaches any
node, and each foreign or modified entry is reported once.

### 2.2 What WinUI has, and why the MAUI value isn't `ThemeRef` (review D1)

WinUI Reactor's theme value is `ThemeRef(string ResourceKey)`, a reference to a WinUI theme resource:
- Typed tokens: `Theme.Accent`, `Theme.CardBackground`, …. Any key: `Theme.Ref(key)`.
- It is passed to modifier overloads (`.Background(ThemeRef)`, `.Foreground(ThemeRef)`,
  `.BorderBrush(ThemeRef)`, `.WithBorder(ThemeRef, …)`), which record it in `Element.ThemeBindings`
  (`IReadOnlyDictionary<string, ThemeRef>`, keyed by property name; `ElementExtensions.cs` 3428–3433,
  `Element.cs` 202). Literals are stored separately (`VisualModifiers`), and **a literal always wins**:
  the bindings are applied as a synthesized `Style` of `{ThemeResource}` setters, which a local value
  overrides whatever the call order (`ElementExtensions.cs` 1358–1388).
- WinUI resolves the key with the **element's own effective theme**, which a subtree's
  `RequestedTheme` can override (`Theme.cs`, `Reconciler.cs` ≈8277), and re-resolves it itself when the
  theme changes.

That is a different abstraction from MAUI's `AppThemeBinding`: an indirection through a theme dictionary,
with an inherited per-element theme. Reactor's MAUI renderer has neither (no theme dictionaries, spec 902
⛔; MAUI has no per-view theme). Its value is a literal light and dark pair for the app's theme, so it
takes MAUI's vocabulary: **`AppThemeValue<T>`**. It keeps WinUI's *shape*: overloads on the same modifiers,
a binding table on the element keyed by property, literals stored apart and always winning.

**A neutral pair in the shared core?** No. WinUI wouldn't use it: its themed values are resource keys
resolved by WinUI, and a literal pair would bypass the element-inherited theme and high-contrast
resources. A type both renderers don't use doesn't belong in the core, so `AppThemeValue<T>` is MAUI-side
and WinUI is unchanged.

For styles WinUI Reactor relies on XAML: implicit styles honored by WinUI's controls, named-style
fluents, lightweight styling (`.Resources(...)`). Spec 015 declined a Reactor-level style type.

### 2.3 The model: look properties; declared, applied and native

**Look properties (review D3, D8).** Every property a theme value or a style can set is a
**`LookProperty`**: a static descriptor with a stable identity that knows

- its owner element type and value type, and its **presence**: whether a declaration has a value (§2.12:
  `null` for nullable properties, a presence bit for the four layout spacings);
- how to read, set and clear it on the element record (typed, no reflection);
- how to write it to each registry's native view: the Controls view's `BindableProperty` (`SetValue`, or
  `ClearValue` for unset), and the direct view's field and the handler key it re-maps;
- whether its value affects size (a font, a spacing, a padding), so its write may invalidate measure;
- whether a value needs a Controls view on the direct registry (§2.11);
- on Android, its platform default's recipe, if the default is theme-derived (§2.9).

The handlers' own writes for look properties go through the same descriptors, so the ordinary update path
and the look patch can't diverge (the census runs both, §2.12). Theme bindings, style merging and the look
patch are keyed by descriptor: one binding is one property.

**Three elements per host node (review D4).**

- **Declared**: `node.Element`, what the app rendered. The reconciler, `HandlerContext.Live`, callbacks and
  every controlled-value rule use it (the carousel reads `Live.Position`; the echo contract restores from
  it). It is never projected.
- **Applied**: the declared element merged with its style, with every theme binding resolved for the
  current theme and with the effective `IsEnabled` (§2.8), as plain scalar values. The handler receives it
  in ordinary mounts, updates and restores and diffs applied-to-applied. Handlers read look values only from
  the element they're given, never from `Live`.
- **Native**: what the platform views hold. After a look patch the node's applied element is updated through
  the descriptors to the values the patch wrote, so the next ordinary update diffs from what is on the view.
  Android's resolved default lists (§2.9) are native state outside the applied record.

**The look patch.** A theme pass, a style pass, a Disabled pass (§2.8) and Android's default resolution
(§2.9) write *only the affected look properties*, through their descriptors' native writers, in the root's
echo scope. A look patch never runs the handler's `Update`: not `Configure` (`.Set(...)`), not a controlled
value's restore against native drift, not child reconciliation, and no invalidation beyond what the written
properties themselves cause. A size-affecting write (a font, a spacing, a padding) invalidates measure, as
the same write does on the ordinary path; a full update's invalidation (a `GraphicsView` redraw, a re-map of
unrelated properties) never happens. When a pass needs a capability the mounted view lacks (§2.11), that
host is routed through the ordinary update path instead of patched.

### 2.4 API

```csharp
namespace Microsoft.UI.Reactor.Maui;

/// <summary>A value per app theme, written by the renderer and rewritten at a theme change, without rendering.</summary>
public readonly record struct AppThemeValue<T>(T Light, T Dark)
{
    /// <summary>Dark for <see cref="AppTheme.Dark"/>, Light otherwise (MAUI's AppThemeBinding rule).</summary>
    public T For(AppTheme theme) => theme == AppTheme.Dark ? Dark : Light;
}

public static class AppThemeValue
{
    public static AppThemeValue<T> Of<T>(T light, T dark) => new(light, dark);
}

/// <summary>A property a theme value or a style can set (§2.12's inventory). Instances are static and compared by reference.</summary>
public abstract class LookProperty
{
    public string Name { get; }
    public Type OwnerType { get; }
    public Type ValueType { get; }
}
public sealed class LookProperty<TOwner, TValue> : LookProperty where TOwner : Element { /* internal get/set/clear, native writers */ }

/// <summary>The descriptors, grouped by owner.</summary>
public static class LookProperties
{
    public static class View { public static readonly LookProperty<ViewElement, Color> BackgroundColor; /* Background, Opacity, IsEnabled, … */ }
    public static class Text { public static readonly LookProperty<TextViewElement, Color> TextColor; /* FontFamily, FontSize, … */ }
    public static class Entry { public static readonly LookProperty<EntryElement, Color> PlaceholderColor; /* … */ }
    public static class Page { public static readonly LookProperty<PageElement, Color> BackgroundColor; }
    public static class Shell { public static readonly LookProperty<ShellElement, Color> TitleColor; /* … */ }
    // … one class per owner, every property of §2.12's inventory
}

// Typed overloads on the existing modifiers (WinUI's shape), each binding its descriptor:
public static T BackgroundColor<T>(this T element, AppThemeValue<Color> color) where T : ViewElement;
public static T Background<T>(this T element, AppThemeValue<Brush> brush) where T : ViewElement;
public static T TextColor<T>(this T element, AppThemeValue<Color> color) where T : TextViewElement;
public static BorderElement Stroke(this BorderElement element, AppThemeValue<Color> color, double thickness = 1);
public static T Fill<T>(this T shape, AppThemeValue<Color> color) where T : ShapeElement;
public static T Stroke<T>(this T shape, AppThemeValue<Color> color, double? thickness = null) where T : ShapeElement;

// Every other property, pages and Shell included (all on public static class ThemedModifiers):
public static TElement Themed<TElement, TOwner, TValue>(this TElement element,
    LookProperty<TOwner, TValue> property, AppThemeValue<TValue> value) where TElement : TOwner where TOwner : Element;
// e.g. Entry(text, setText).Themed(LookProperties.Entry.PlaceholderColor, AppThemeValue.Of(Gray200, Gray500))
// The two values directly; the descriptor fixes the value type, so .Themed(LookProperties.Text.FontSize, 14, 16) binds doubles:
public static TElement Themed<TElement, TOwner, TValue>(this TElement element,
    LookProperty<TOwner, TValue> property, TValue light, TValue dark) where TElement : TOwner where TOwner : Element;

// On the renderer's Element base (namespace Microsoft.UI.Reactor.Core), WinUI's name:
public IReadOnlyDictionary<LookProperty, object>? ThemeBindings { get; }   // value: the boxed AppThemeValue<T>; set only through the methods above

/// <summary>
/// Implicit styles for Reactor elements, by exact element type. Equal by value: the same types, with equal style and
/// variant records (review A1).
/// </summary>
public sealed class ElementStyles : IEquatable<ElementStyles>
{
    public static ElementStyles Empty { get; }

    /// <summary>
    /// <paramref name="style"/>'s set look properties and theme bindings become the type's defaults;
    /// <paramref name="disabled"/>'s apply while the element is effectively disabled (§2.8; a disabled
    /// variant can't set IsEnabled). Replaces an earlier entry for the type. Throws ArgumentException when
    /// TElement is abstract, or style or disabled is of a derived type (the exact-type rule, review A2).
    /// </summary>
    public ElementStyles Add<TElement>(TElement style, TElement? disabled = null) where TElement : ViewElement;

    /// <summary>Returns styles without an entry for <typeparamref name="TElement"/> (the type then falls through to an outer scope).</summary>
    public ElementStyles Remove<TElement>() where TElement : ViewElement;

    public bool Equals(ElementStyles? other);   // and Equals(object), GetHashCode()
}

// Provides styles to a subtree; nested scopes fall through per type (§2.7). A composition primitive, beside ErrorBoundary:
public sealed record StylesElement(ElementStyles Styles, Element? Child) : Element;
public static StylesElement WithStyles(ElementStyles styles, Element? child);

// Android's theme-derived defaults (§2.9). Read once, when the first root mounts; setting it later throws.
public static class ReactorTheme { public static bool ResolveAndroidDefaults { get; set; } = true; }

// Identity normalization for managed visual-tree tools (§2.11.1 rules 12 and 13). Opt-in: Reactor never calls it
// on a tool's behalf, and it changes nothing for tools that don't call it.
public static class ReactorVisualTree
{
    /// <summary>The direct view a live Reactor bridge represents; any other node, itself (the same reference);
    /// <see langword="null"/> for <see langword="null"/> and for a retired bridge.</summary>
    public static IVisualTreeElement? Resolve(IVisualTreeElement? node);

    /// <summary>Whether <paramref name="node"/> is a Reactor bridge, live or retired.</summary>
    public static bool IsBridge(IVisualTreeElement? node);
}
```

**New public API in 4d-1.** `AppThemeValue<T>`, `AppThemeValue`, `LookProperty`/`LookProperties`, `ThemedModifiers`
(both `.Themed` overloads and the typed theme overloads), `Element.ThemeBindings`, `ElementStyles` (with its value
equality), `StylesElement`, `WithStyles`, `ReactorTheme` and `ReactorVisualTree`. The MAUI package
has no generated API index yet; these are its listed public additions, and the README's API section gains them.
WinUI's `skills/reactor.api.txt` is unchanged, byte for byte.

**The layout spacings keep their public `double` contract (review E3).** `VStackElement.Spacing`,
`HStackElement.Spacing`, `GridElement.RowSpacing` and `ColumnSpacing` stay `double` with the same
signatures (getter and `init` accessor: binary and source compatible). Their `init` accessors now also set a
private presence bit next to the backing field:

```csharp
private double _spacing;
private bool _hasSpacing;                       // copied by `with` (record clones copy every field), compared by record equality
public double Spacing { get => _spacing; init { _spacing = value; _hasSpacing = true; } }
internal bool HasSpacing => _hasSpacing;        // the descriptor's presence
```

`VStack(8, …)` and `with { Spacing = 0 }` set it (an explicit 0 is present); `VStack(…)` doesn't (unset: a
style may fill it, else MAUI's default 0 is written). Two elements that differ only in presence are unequal,
so a change between an explicit 0 and unset reaches the handler and re-merges the style: under no style it
writes nothing (0 both ways); **under a style supplying 8, explicit 0 → unset writes 8, and unset → explicit 0
writes 0** (review F5). There is no public way to unset a present spacing (`with { Spacing = 0 }` sets it);
the descriptor's clear operation is an internal method on the record that returns a copy with the bit and
value reset (`ClearSpacing()`: a `with { }` clone whose private fields the record itself resets), used only by
style merging. A **positional** property can't carry the pattern: its constructor
always assigns it, so it is always present. It is styleable only if nullable, with `null` as unset
(`BoxView`'s `Color`); a non-nullable positional property (`RoundRectangle`'s `CornerRadius`) is excluded
from styles (§2.12).

An app's template styles, ported:

```csharp
static readonly ElementStyles AppStyles = ElementStyles.Empty
    .Add(Label("").FontFamily("OpenSansRegular").FontSize(14)
        .TextColor(AppThemeValue.Of(Colors.Black, Colors.White)))
    .Add(Button("").FontFamily("OpenSansSemibold").FontSize(14)
            .TextColor(AppThemeValue.Of(Colors.White, AppColors.Primary))
            .BackgroundColor(AppThemeValue.Of(AppColors.Primary, Colors.White))
            with { CornerRadius = 8, Padding = new Thickness(14, 10) },
        disabled: Button("")
            .TextColor(AppThemeValue.Of(AppColors.Gray950, AppColors.Gray200))
            .BackgroundColor(AppThemeValue.Of(AppColors.Gray200, AppColors.Gray600)));

new ReactorWindow(WithStyles(AppStyles, Component<AppShell>()), DirectHandlers.CreateRegistry());

// A named (keyed) XAML style is a function:
static LabelElement Headline(this LabelElement l) => l.FontSize(32).FontFamily("OpenSansSemibold");
```

### 2.5 Theme values

1. **Literal always wins (review D2).** A declaration's literals and its theme bindings are stored
   independently: literals in the element's fields and modifiers (a `with { TextColor = … }` assignment is a
   literal), bindings in `ThemeBindings`, keyed by descriptor. For each property the applied value is the
   declared literal if present, else the declared binding resolved for the theme, else the style's literal,
   else the style's binding resolved (§2.7), else unset. Call order doesn't matter. Removing the literal in a
   later render reveals the binding. A theme switch writes nothing to a property a literal overrides.
2. **One binding per property.** Binding a descriptor again (a second `.Themed` call, or a typed overload and
   `.Themed` on its descriptor) replaces the earlier binding. Bindings compare by descriptor and value.
3. **The authority is the last announced theme (review D5, E9, F3).** One app-wide `ThemeSource` subscribes to
   `Application.RequestedThemeChanged` and holds the theme MAUI last *announced* (the event's argument) as one
   immutable snapshot, `(Theme, Generation)`, published by a single reference write after the source assigns
   the next generation under its lock; readers read the reference once and use both fields of that snapshot,
   so a reader never pairs one announcement's theme with another's generation. Generations only increase.
   Before its first announcement it holds
   `Application.RequestedTheme` read when it subscribed. It subscribes when the first Reactor host
   (`ReactorWindow`, `ReactorPage`, or a root) is constructed, before any root mounts. Dark resolves the dark
   value, anything else the light one; headless tests supply it through a seam.
4. **The boundary of that authority (§2.1.1, §2.1.7).** Normally announced theme, `RequestedTheme`, MAUI's
   bindings and the platform agree. After a `UserAppTheme` set that MAUI suppressed during a change they
   don't, and nothing Reactor can choose agrees with everything: MAUI's bindings are split (applied before
   the nested set: announced; after: nested), anything mounted later that reads `RequestedTheme` (an
   `AppThemeBinding`, `UseAppTheme`, a root whose `ThemeSource` subscribed after the event) shows the nested
   theme, and the platform shows the announced theme on iOS and Android but the nested one on Mac Catalyst.
   Reactor's themed views follow the announced theme, including views mounted later; this matches the
   platform on iOS and Android and MAUI's bindings applied by the announcement. The divergence is reported
   (rule 5), not repaired.
5. **The divergence diagnostic (review E9).** After each announcement, each top root schedules one check on
   its window, taken from a settled observation: the window's platform appearance two frame callbacks after
   the announcement (iOS and Mac Catalyst settle at frame 1, Android at the event, §2.1.7), and only if the
   `ThemeSource`'s generation hasn't moved since. It compares the announced theme, `RequestedTheme` and that
   window's appearance; a disagreement is reported once per kind and window: a suppressed nested set (the
   remedy: set `UserAppTheme` from a posted callback), or iOS's stale platform theme after a forced theme
   (§2.1.2). A trait still propagating, or a newer announcement, is never reported.
6. **Re-projection without rendering.** On an announcement, each top root runs a theme pass (§2.6) over its
   enrolled hosts: look patches for the descriptors their bindings (own, from their style, from their
   Disabled variant) name. No component renders, no handler `Update` runs. The pass runs inside MAUI's
   event, in the frame MAUI's own bindings change in (frame 0 on all four devices; §2.1's in-event cost
   equals the after-set cost).
7. **Theme enrolment.** A host is in its root's theme set while it has theme bindings (own, from its style
   or Disabled variant) or, on Android, a theme-derived default it owns (§2.9). This set is separate from a
   style scope's membership (§2.7). Nodes leave both at unmount.
8. **Only look properties.** Descriptors exist only for look properties (§2.12), so no controlled value,
   event or content can be themed.

### 2.6 Transactions, re-entrancy and dispatchers (review D5, E10)

1. **One transaction per tree.** The top root holds a transaction depth entered by every operation that
   writes to native views in its tree: a commit (mount, update, unmount), a child root's commit (list cells,
   `CreateChildRoot` content, including a cell the platform realizes outside a Reactor commit), a controlled
   value's restore, teardown, and the theme, style, Disabled and Android-default passes.
2. **A change during a transaction is deferred.** The root records the pending generation; the pass runs when
   the outermost transaction ends, synchronously in the same turn. Nodes a commit mounts after the change are
   projected with the new theme at mount.
3. **A pass settles.** It takes the target theme and generation, iterates a snapshot of the enrolled nodes,
   checks each node's liveness (not unmounted, its root alive) before writing, skips nodes already applied
   for the target, and patches the rest. Nodes mounted during the pass are projected at mount with the
   current theme and enrolled. When the pass ends, if the generation moved, it runs again; only then is the
   root marked applied. A fourth run in one turn is posted with a warning: then, and only then, the
   same-frame guarantee doesn't hold.
4. **Nested sets** from inside a pass are inside MAUI's dispatch, so MAUI suppresses them (§2.1.1); rule 5 of
   §2.5 reports them.
5. **Errors.** A native write that throws goes to the nearest error boundary; the pass continues with the
   other nodes; the failed node is re-projected on the next pass.
6. **Dispatchers (review E10).** MAUI raises the change on the thread that set `UserAppTheme`, or on the main
   thread for a platform change (§2.1.6, §2.1.7). The `ThemeSource` publishes the snapshot there (§2.5 rule 3)
   and notifies each subscribed top root
   through that root's own scheduler: synchronously when the root's dispatcher needs no dispatch (on iOS,
   Mac Catalyst and Android every window shares the main thread, so every root runs in the event, in MAUI's
   frame), and posted to the root's dispatcher otherwise (a root on another window's thread, or a set from a
   background thread). A posted pass lands after MAUI's bindings, so the same-frame guarantee is stated only
   for roots on the announcing thread. Notification iterates a snapshot of subscribers; a root that unmounted
   (a window closed during the notification) is skipped by rule 3's liveness check, and a posted pass checks
   it again on arrival.
7. **Ordering (review F3).** A notification carries no theme: it only wakes the root. The root's pass reads
   the source's current snapshot when it starts, and its pending generation is raised to the larger of the
   pending one and the snapshot's, never lowered. A late or older notification (a posted wake-up arriving
   after a newer synchronous pass) finds the root already applied for a generation at least as new and does
   nothing; a pass that started before a publication sees the newer generation when it settles (rule 3) and
   runs again.

### 2.7 Element styles (review D9, E6)

1. **Fill unset, fieldwise.** A style is an element of the same type; its set look properties and theme
   bindings are its setters. For each descriptor of the element's type (common view properties inside
   `Modifiers` included, field by field), the declaration's literal or binding wins; otherwise the style's
   literal, then its binding (§2.5 rule 1). Content, controlled values and events have no descriptors and
   are never read from a style.
2. **Per-type fall-through.** `WithStyles` scopes nest. A host takes, for its exact type, the entry of the
   nearest scope that has one: an inner scope with only a `Label` entry doesn't hide an outer `Button` entry,
   and `Remove<T>()` in an inner scope falls through to the outer entry.
3. **Resolved once per scope.** A scope node keeps a resolved table, its entries over its outer scope's
   resolved table, computed when the scope mounts or its styles change, never per render. A host finds its
   scope through a pointer fixed at creation (like `NearestProvider`) and reads its type's entry in O(1). A
   render with an equal `ElementStyles` (the same instance, or one equal by value, review A1) does nothing.
4. **Membership (review E6).** Every host below a scope is a member of that scope, by exact element type,
   whether or not it currently has an entry, bindings, a variant or a default: membership is about who a
   restyle may reach, the theme set (§2.5 rule 7) about who a theme switch must reach. A host joins its
   nearest scope at mount and leaves at unmount.
5. **Restyling without rendering.** A scope rendered with an `ElementStyles` not equal to its last recomputes its
   resolved table and its inner scopes', then runs a style pass over the members of each type whose resolved
   entry changed (by value; an equal entry is kept, review A1), beneath skipped components too: look patches for the properties the old or
   new entry names (an entry removed writes the declaration's values or unset). Empty → a literal `Label`
   style → Empty reaches labels that never had a binding. No component renders. A member whose new applied
   element needs a capability its view lacks is routed through the ordinary path (§2.11).
6. **Root boundaries.** Child roots made with `CreateChildRoot` (list cells, item content) continue their
   owner's scope. A standalone root (a `ReactorWindow`, a `ReactorPage` the app creates) starts with no
   styles; the app wraps its content in `WithStyles`.
7. **XAML styles on the Controls registry.** Reactor's applied values are local values: they win over the
   app's XAML implicit styles, and unset properties are cleared and show the XAML style (§2.1, §2.1.5). Two
   exceptions, both MAUI's own behaviour:
   - a XAML `Disabled` state, which MAUI ranks above local values (§2.1.3);
   - `IsEnabled` and `InputTransparent` written before an implicit style with the opposite setter attaches,
     which MAUI's coercion lets the style win (§2.1.11, §2.11.2 rule 7).
8. **Reporting the direct registry's gap.** When a direct view mounts and the app's resources define an
   implicit XAML style for the Controls type it stands for, Reactor warns once per type per app.
9. **Keyed XAML styles are functions** (§2.4).

### 2.8 The Disabled state, own and effective `IsEnabled` (review D7, E4, F2, G3)

MAUI (§2.1.3): a `Disabled` state's setters beat local values; `IsEnabled` is inherited, and a descendant's
own `IsEnabled = true` can't override a disabled ancestor. Reactor matches both, on both registries.

Reactor never writes an inherited `IsEnabled` onto a Controls view's manual layer (review G3): that layer is
shared with the app's own writes, and clearing it on re-enable erases the app's value (§2.1.9 (B)). Instead,
the host tree is treated as segments, and each boundary is bridged by MAUI's own inheritance:

1. **Own enabled.** A host's own `IsEnabled`: the declaration's literal, else its binding, else the style's
   literal, else the style's binding, else unset. A Disabled variant can't set `IsEnabled`: one there is
   ignored and reported once per style entry. On a Controls view the own value, when present, is written as
   a local value like any declared property; when unset, Reactor writes nothing (no `ClearValue` of a value
   it didn't write).
2. **Controls → Controls.** A Controls host below a Controls host is its logical child, so MAUI's
   `IsEnabledCore` inherits; Reactor writes nothing inherited.
3. **Direct → Controls: the bridge** (§2.11.1). The Controls children of a direct layout D are logical
   children of `bridge(D)`, so their `Parent` is the bridge: implicit styles, resources, `AppThemeBinding`s,
   `BindingContext` and enabling reach them through it (§2.1.9 (C), §2.1.10). Reactor writes the bridge's
   `IsEnabled`: D's effective state. This replaces today's `Parent`-only anchoring, which carries resources but
   not enabling (§2.1.9 (C')).
4. **Controls → direct: the same bridge.** When D is a child of a Controls layout H, `bridge(D)` is H's logical
   child at D's slot. It inherits H's enabling from MAUI (XAML styles, app writes, MAUI parents outside Reactor):
   MAUI pushes it to the bridge through its own propagation, with no pull (§2.11.1 rule 6), and Reactor observes
   it: the MAUI part of the bridge's `IsEnabled` (its
   `IsEnabledCore` from H) is the direct subtree's MAUI input. Reactor's own write to the bridge is the direct
   side's state; the bridge's effective value is MAUI's AND of both, so the input Reactor reads is H's own
   `IsEnabled`, never the bridge's (no feedback).
5. **Direct → direct.** Reactor computes and writes: effective = own AND the parent's effective AND, at a
   segment's top, the Controls parent's (or anchor's) MAUI input. Reactor owns direct views, so it writes the effective
   value on every mount, ordinary update, controlled restore and patch (`DirectView.ApplyModifiers` reads the
   applied modifiers' value, no longer `n.IsEnabled ?? true`).
6. **Effective state for the Disabled variant.** A direct host's effective state is rule 5's. A Controls
   host's is MAUI's `IsEnabled` (which includes its own value, the app's writes, XAML styles and the inherited
   state through rules 2 and 3), read after Reactor's own writes and watched through `PropertyChanged`. The
   ancestry crosses components and child roots made with `CreateChildRoot` (cells inherit the list's
   state), not page roots.
7. **The variant.** An effectively disabled host applies its style's `disabled` element: for the properties
   it sets, above the declaration's literals (MAUI's precedence), then the normal rules.
8. **Propagation.** A change of a direct host's effective state, of an adapter's input, or of a watched MAUI
   value raised outside Reactor's own writes runs a Disabled pass over the affected hosts (beneath skipped
   components too): direct views' written `IsEnabled`, adapters' `IsEnabled`, and look patches for variants.
   A host whose variant needs a capability its view lacks is replaced (§2.11).
9. **Themes while disabled.** A theme pass resolves the variant's bindings for disabled hosts.
10. **What this fixes.** The direct registry's missing inheritance (§2.1.3), the XAML-disabled Controls layout
    over direct children (§2.1.8), and the coincident app write (§2.1.9 (B)): Reactor's enabling now behaves
    like plain MAUI's in that sequence, without an ordinary update re-running `Configure` to hide a loss.

### 2.9 Android's theme-derived defaults (review D11, E1, E2)

On Android a view without a value keeps its inflation-time default, and MAUI restores that stale default when
a value is cleared (§2.1.4, §2.1.6). Reactor re-resolves defaults natively; it never remounts and never uses
a hard-coded palette.

1. **Ownership: only when the platform default shows (E1).** A property is repaired only when no source
   supplies a value: on a Controls view, the `BindableProperty` is not `IsSet` (no local value, style, state,
   binding or resource, §2.1.5); on a direct view, Reactor owns every value, so unset in the applied element.
   A XAML style, a themed setter, an `AppThemeBinding` or a `Disabled` state is never overwritten, and a
   Reactor clear back to a XAML style leaves the style's value.
2. **What is written.** The whole `ColorStateList` (every state, enabled and disabled), written natively and
   held out-of-band per view, never in the scalar applied record. The properties: those the gate's per-control
   characterization finds stale (premise 3; so far `TextView` text, `MaterialButton` text and background
   tint). An entry's hint and text aren't the resolver's: the entry maps them again itself when the theme
   changes, on every platform. MAUI's `InputView` does it for a Controls entry, and `DirectEntry` does the
   same while it has a handler (added with the fix for spec 909's V-15, which lands with phase 5; before it
   the direct entry kept its previous theme's colors on Android, §2.1.4).
3. **The reference (E2).** One reference view per recipe and context, built with **MAUI's own creation
   recipe** for the target's handler (`MauiTextView` for a label, `MauiMaterialButton`, which wraps its
   context in `MauiMaterialContextThemeWrapper`, for a button, …) on **the target view's handler base
   context**, its lists read, then disposed at once. The snapshot is keyed by recipe, the context's identity
   (weakly) and the `ThemeSource` generation; a new generation drops the previous snapshots, so the cache
   holds at most one generation and releases contexts that go away. Characterized: in the event, both app-
   and system-started, the references equal fresh handler-created views in every state, for both overlays
   (§2.1.6).
4. **When.** In the theme pass (inside the event), for owned properties of enrolled hosts; when a property
   becomes unset after a theme change (Reactor writes the reference list after MAUI's clear); and after
   MAUI's own mappings, through an appended mapping per repairable key (review F1):
   - **Registration is live ownership.** A host's view is registered at mount, with its handler, for each
     repairable property, and removed at unmount or handler detach; nothing depends on "previously repaired".
   - **Every invocation rechecks**: the view is registered, its handler is the registered one and connected,
     the property is still Reactor-owned (`IsSet` false on a Controls view; unset in the applied element on a
     direct view). Then it resolves the reference for **the current generation** (built if absent, §2.9 rule 3)
     and writes it. This covers a first repair (a view mounted under a `Disabled` setter that releases the
     property after a theme change) and never replays a list from an older generation (§2.1.8 (a), (b)).
   - **A native write**, never `UpdateValue`: the hook runs inside MAUI's mapping and must not re-enter it.
   - It acts only on registered views; an unmounted view's late mapping writes nothing (§2.1.8 (c)).
5. **Cost.** Cold, per recipe, 0.4–2.4 ms in the event; warm 0.1 ms; one snapshot per recipe and context per
   change (§2.1.6). The gate bounds it (§2.14).
6. **Opt-out, startup-only.** `ReactorTheme.ResolveAndroidDefaults` is read when the first root mounts;
   setting it afterwards throws, so a process never mixes repaired and unrepaired views.
7. **Rejected: a built-in default `ElementStyles` palette.** It would hard-code Material's colors (and get the
   app- vs system-started disabled tint wrong, §2.1.6), diverge from the app's own Android theme, and theme
   only the properties it knows.
8. **The page behind the repaired views.** (Found by spec 909's parity harness, V-15; spec 909 lands with
   phase 5.) What shows behind a page with no background is the window's background, which Android inflates
   once with the activity; MAUI handles the night-mode change without recreating the activity, so after a
   runtime switch the window keeps the launch theme's color while the theme resolves the new one
   (characterized on API 35: the decor view stays `#FFFFFF` in dark, the theme's `windowBackground` is
   `#121212`; a launch in dark is `#121212` everywhere, identical to plain MAUI's). Without this rule the labels
   and entries repaired or re-mapped above turned white on that white window, worse than plain MAUI's stale
   black labels.
   - **Which pages.** Each page Reactor creates (a page element's, a `ReactorWindow`'s pages, a `ReactorPage`),
     tracked weakly with the root its errors go to.
   - **Staleness from the switch itself, never from a drawable.** Each activity's window is recorded with the
     system's night mode and its theme's `windowBackground` color when it is inflated: at the activity's
     creation once Reactor watches (`UseReactor` starts watching before the first activity; otherwise the first
     Reactor page or root does, and an activity that already exists is recorded when Reactor first sees it, so
     a switch made before any Reactor code ran isn't seen: plain MAUI's behavior). The window is stale when the
     system's night mode differs from the recorded one.
   - **Ownership (rule 1), three ways.** The page: no source sets its background (`BackgroundColor`,
     `Background`, `BackgroundImageSource` not `IsSet`). The window: it still shows the color its theme gave it
     at inflation; an app's window background (a color it set, or one that isn't a color — a gradient, a
     bitmap, a layer list) is never painted over, and a theme whose `windowBackground` isn't a color is
     skipped. The views between: none of the native parents from the page to the window has a background of its
     own, up to the root of the page's own window (an app's `NavigationPage`, `TabbedPage` or Shell
     background stays visible). And the page's native background is replaced only when it is the drawable
     Reactor wrote — held weakly per view with the color written, and Reactor's only while it is the same object
     *and* still shows that color, since MAUI writes a solid `BackgroundColor` or `SolidColorBrush` into the
     view's existing `ColorDrawable` in place — or, on a modal page only, a theme's window color MAUI gave it
     (below); on any other page a drawable Reactor didn't write is the app's, whatever its color.
   - **What.** While all of that holds, the theme's current `windowBackground` color, resolved on the page
     handler's context, one snapshot per context and generation (rule 3). Otherwise Reactor takes its own
     color back, but only while nothing paints the page (its `IView.Background` null or empty; otherwise the
     record is just forgotten): the page shows the window again when the night mode returns to the inflation
     one, and a page whose app clears its background (`BackgroundColor = null`) loses Reactor's color.
   - **Modal pages.** A modal is in a window of its own, and MAUI gives a modal page with no background the
     theme's window background of the moment it is pushed (`SetWindowBackground`). So a modal page is kept at
     the current theme's color whatever the activity's window shows. Provenance is by identity: the drawable
     MAUI installed is recorded weakly when Reactor first sees the page's background, and only if it is the
     theme's then (its `ConstantState` is the theme window background's, or its color the theme's window
     color). Only that instance is replaced, and only while it shows a theme window color the activity has had
     for a night mode (at inflation, or seen since) that differs from the current one; it is left when already
     current (a modal pushed without a switch is plain MAUI's). Any other drawable on a modal, even a new one of
     exactly a theme color, is the app's.
   - **Failures are cosmetic.** A page whose repair throws is logged (`DiagnosticLog.Warning`) and raised
     through its root's `UnhandledException` only when that has a handler (a subscriber that throws is logged
     too); it is never rethrown (the caller may be Java's attach callback), its tree stays mounted, and the
     sweep continues.
   - **When.** Once per theme generation for all roots (the pass; each page is its own boundary, a failure
     reported to its root), after MAUI maps the page's `Background` (an appended mapping), each time the page's
     platform view is attached to a window (a page not in a window yet is decided then, with its parents), and
     when the resolver starts (a `ReactorPage` whose services come with its window is mapped before the first
     root mounts).
   - **So** until a runtime switch a page is exactly plain MAUI's (no background of its own), and the window
     itself is never written: a plain MAUI page in the same window keeps MAUI's behavior.
   - **Not covered:** Reactor views in a page Reactor didn't create (a `ReactorView` in an app's page), whose
     background is the app's: give that page a theme-aware background (`AppThemeBinding`), or turn the
     resolver off (rule 6, which covers pages too). A page of Reactor's opts out on its own with any background,
     `Colors.Transparent` included.
   **The bar is parity (lead's decision).** The device oracle is WCAG contrast of at least 4.5 for text that
   sits on the page (label, entry), composited over the pixel behind it. A button's text sits on its own fill,
   and MAUI's unstyled default doesn't reach 4.5 there (Android dark: black on `#512BD4`, 2.65; iOS light:
   `#0088FF` on white, 3.52). So the button is compared with a plain MAUI button created in the same theme
   (what a launch in that theme shows), not with the 4.5 bar. Reactor doesn't restyle MAUI's defaults.

### 2.10 Registered fonts (review D10, E8)

1. **No new API.** `FontFamily` takes the alias registered with `ConfigureFonts` (portable), the file name with
   or without extension (portable), on Android MAUI's system aliases, or on iOS and Mac Catalyst the font's
   PostScript or family name (not portable; §2.1).
2. **Normalization (E8).** Before evidence is compared, the family is normalized as MAUI's Android font
   manager does (`FontManager.Android.cs` 143–160, 186–193): case-insensitive; `sansserif`, `sans-serif`,
   `serif` and `monospace` and the `sansserif-*`/`sans-serif-*` families (e.g. `sans-serif-medium`) are
   system aliases; a trailing `-light`, `-medium`, `-black` or `-thin` is a weight suffix on Android 9+, so
   evidence is sought for the name and for the name without the suffix.
3. **Evidence first, no lookups that log.** When a family first reaches a handler (both registries), Reactor
   classifies it: **registered** (`IFontRegistrar.GetFont` returns a file); **available** (iOS, Mac
   Catalyst: `UIFont.FromName` or a non-empty `UIFont.FontNamesForFamilyName`, neither of which logs); **an
   asset** (Android: the name, or with MAUI's extensions, in the asset listing read once); **a system alias**
   (Android, rule 2); **a system family** (Android 14+: the view's resolved `Typeface.SystemFontFamilyName`
   equals the normalized family; Reactor reads the view's typeface, it doesn't resolve again).
4. **Reports.** iOS and Mac Catalyst: no evidence means "isn't registered or installed" (definite). Android:
   no evidence and the view renders the system sans-serif means a **suspected fallback**; below Android 14,
   nothing for an unregistered non-asset family (MAUI's own warning remains). Once per normalized family per
   app and font manager; sizes and attributes don't repeat it.
5. **Traits.** iOS and Mac Catalyst ignore `Bold` and `Italic` on a single-face family: reported once per
   family and trait when the resolved font lacks it. Android fakes them; nothing reported.
6. **Styles carry fonts** like any property.

### 2.11 Both registries and eligibility (review D6, E5)

Projection, styles and the theme, Disabled and default passes run in the engine, before or instead of the
handler, so both registries see the same applied values. Two differences remain, both reported: XAML
implicit styles reach only Controls views (§2.7 rule 8), and a XAML `Disabled` state ranks above Reactor's
values on Controls views (§2.7 rule 7).

**Eligibility (E5).** On the direct registry, the direct view or the Controls fallback is chosen at mount
from the union of: the declaration, its current style entry's normal **and** Disabled variants, and **both**
branches of every theme binding in all of them. A view that needs Controls in any of them is a Controls view
from the start, so a theme switch or a Disabled activation never remounts it. (As built, the states are worked
through only when one of them assigns a property the direct registry's backend checks read; otherwise every
state decides as the declaration does, §2.18.2 deviation 26.)

A later change can still need a capability the mounted view lacks: a style replacement (a new entry with a
gradient `Background`), or a Disabled variant from a style that arrived after mount. Reactor doesn't patch
such a host silently. **Routing (review F4):** each host records the backend it was mounted with (direct or
Controls). A style or Disabled pass computes the host's new eligibility envelope (rule above, for the new
style entry and state) and compares it with the recorded backend, applying `HybridHandler`'s rule in both
directions (an envelope that no longer needs Controls returns to the direct view, as removing a declared
Controls-only property would). On a mismatch the engine **replaces the host with a fresh mount lifetime**
(review G2): it unmounts the old host node (marked unmounted for good, its handler contexts retired, its
subtree's components unmounted) and mounts **a new host node** at the same position in the parent's node
children and the same slot of the parent's native children, from **the same declared element instance**
(the new node's `Live` is the declaration; the projected element goes only to the handler). The old node is
never re-marked as mounted: `HandlerContext.Live`, `IsMounted` and posted reports guard on the node's
`Unmounted`, so reviving it would revive retired contexts. Ordinary `Update` isn't used: it returns early on
a reference-equal declaration, and passing it the projected element would make `Live` the projection. The consequences are the
same as declaring it: a new native view, the host's subtree remounted (its components' state reset, effects
cleaned up and run again, refs rebound to the new views); components above it keep their state. This happens
beneath skipped components too (the pass reaches the host without rendering its owners), and the same rule
applies when a parent's disabling activates a Controls-only variant.

#### 2.11.1 The bridge topology (review G1, G3, G4, H1, H2, M1, J1–J3, K1–K4)

One design replaces round 4's separate stand-ins and adapters: **one bridge per direct view that needs one**.
The bridge, `ReactorBridge`, is a Reactor-owned, logical-only **`Layout`** with no handler, no native view and no
children in its view list (§2.1.10). It:
- fixes MAUI's `Layout.Insert` for mixed layouts ([dotnet/maui#40758](https://github.com/dotnet/maui/issues/40758));
- carries enabling and input transparency between the registries' segments (§2.8, §2.11.2);
- is the logical parent of Controls views inside direct layouts;
- **in a stock layout's managed enumeration, is the node that represents its direct view** (option (2), review
  K1).

It is a `Layout` because MAUI's input-transparency cascade climbs `Parent` only through the internal
`IInputTransparentContainerElement`, which Controls' `Layout` implements. A `VisualElement` bridge breaks the
cascade (§2.1.11 J3, V).

**Why option (2)** (§2.1.12):
- Every Controls layout stays MAUI's own type. So every type-based style contract holds by construction: implicit
  and class styles, `ApplyToDerivedTypes`, styles built from `GetType()`, `BasedOn`, app-level styles at
  construction, scopes, visual states and behaviors.
- MAUI's own propagation needs no pull.
- The price is in managed tools: rule 12 spells it out.
- Rejected: the shadow name (c′), five matrix failures, kept only as a characterization experiment; and implicit
  aliasing (1), two contract differences (R1, R3), two trackers and a merged dictionary per layout, and a class
  path that `.Set` can bypass.

1. **Who has a bridge.** A direct view D has `bridge(D)` when either:
   - D is a child of a Controls layout. That includes leaves such as a label or an image (§2.1.12), and the
     `DirectViewHost` anchor that hosts a direct tree in a Controls slot.
   - D is a direct layout with a Controls descendant reachable through direct layouts.

   One bridge per direct view, never two.
2. **Logical placement.** A bridge has exactly one logical parent:
   - **slot-aligned** in the Controls layout H when D is H's child: at D's position among H's logical children,
     through MAUI's public `InsertLogicalChild` and `RemoveLogicalChild`. Rule 8 keeps the position exact under
     both `Layout.Insert` semantics.
   - **reserved under its direct parent's bridge** otherwise: `bridge(F)` is a logical child of `bridge(D)` when
     F is a child of the direct layout D. A bridge is never a logical child of a Controls layout it doesn't
     occupy a slot in.

   A bridge's logical children are D's Controls children and the bridges of D's direct-layout children. A
   Controls layout's logical children are its Controls children and its direct children's bridges, in slot
   order.
3. **Representation: every real view once, every parent its enumerator.**
   - **Stock layouts list bridges.** Every Controls layout is MAUI's stock type on both registries; no projected
     types exist. A stock layout enumerates its logical children (§2.1.11), so each direct child's slot is
     enumerated as its bridge, in slot order (rule 8).
   - **A bridge lists its view's children.** It enumerates the presented view's own `IVisualTreeElement`
     children, empty for a leaf (no cast to a view list). Each child direct view that has a bridge is replaced by
     that bridge. Its `GetVisualParent` is its `Parent`.
   - **Other direct views list as themselves.** A direct view without a bridge (inside a direct layout, with no
     Controls descendant) is enumerated as itself. `DirectView.GetVisualParent` returns its slot owner's managed
     node: the owner's bridge when it has one, else the owner. This fixes §2.1.12's `dInner` mismatch;
     `DirectView.cs` 23 changes.
   - **`DirectViewHost` drops its `IVisualTreeElement` override** (`ViewHandler.cs` 252–255). As a stock
     `Grid`, it lists its logical children, which is the presented view's bridge.
     - **This is a regression for that case (review L2).** Today the override exposes the real direct root to
       generic managed tools; after it, that root appears as its bridge.
     - **Why it is accepted:** it keeps every Controls view's visual parent equal to its enumerator, and the same
       rule holds for every direct child of a Controls layout. Rule 12 states the trade, which isn't monotonic.
   - **Result:** a unique enumeration, in slot order, in which every node's visual parent is the node that
     enumerated it. Controls views inside direct layouts report the bridge that enumerated them (§2.1.12, stock
     first-direct-child run: no mismatch), so **decision 16's upward hop no longer exists**. The cost is that a
     represented direct view is enumerated as its bridge, not as itself (rule 12).
4. **No native peers; inert by construction** (review K4). Bridges have no handler; a layout's native children are
   exactly its views. A bridge fails fast on any materialization:
   - `OnHandlerChanging` with a handler throws `InvalidOperationException`; a debug counter records it;
   - its layout manager's `Measure` and `ArrangeChildren` throw.

   MAUI's tree helpers (`GetVisualTreeDescendants`, `GetVisualTreeElements`) didn't materialize a bridge or call
   its layout manager (§2.1.12: 0 and 0). The gate keeps both counters at 0 across every fixture.
5. **Live inheritance through the logical graph.** These reach Controls views inside direct layouts, including a
   change after mount (§2.1.10):
   - `BindingContext` propagates through logical children;
   - resources and implicit styles, through each element's `Parent` listener;
   - themes, through both.
6. **MAUI's propagation, natively** (review K1). MAUI pushes `IsEnabled`, `InputTransparent`, `Window`,
   `FlowDirection` and `Visual` through `GetVisualChildren` (`VisualElement.cs` 1966–1976). A stock layout's
   enumeration includes its bridges, and a bridge's includes its Controls children and child bridges, so the push
   reaches every bridge and every Controls view.
   - **No pull and no watch on parents.** §2.1.11 (b): H disabled reaches B and G with 0 pulls; §2.1.12 S: c1–c7,
     a cascade toggle included, with 0 pulls.
   - MAUI's coercion (`IsEnabledCore`, `InputTransparentCore`) reads `Parent`, which is the bridge, a container.
7. **Lifecycle (review H2).** Every bridge operation runs inside the tree's transaction (§2.6):
   - **Attach.** A direct view entering a slot gets its bridge if rule 1 requires one (created on demand up the
     chain of direct parents), placed by rule 2. A Controls view entering a direct layout D becomes a logical
     child of `bridge(D)` (`AddLogicalChild`, which sets its `Parent`). The slot-owner table records its real
     visual parent.
   - **Detach.** The reverse, for every membership:
     - `RemoveLogicalChild` from the bridge or layout (MAUI clears the child's `Parent`);
     - the slot-owner entry removed;
     - Reactor's watch on the bridge (for direct views' enabled and input state) unsubscribed;
     - its presented-view reference cleared.

     A bridge left with no role under rule 1 is retired (removed from its own logical parent, the same cleanup),
     recursively up the chain.
   - **Move.** A keyed move within one parent is a detach and an attach of the moved child only; its bridge moves
     with it, placed by rule 8. No other membership changes.
   - **Backend replacement** (§2.11, review G2). The old host's memberships are detached as above, with its
     subtree's, and the new host is attached at the same slot. A direct → Controls replacement retires
     `bridge(old)`; Controls → direct creates the new view's bridge.
   - **Cell retirement.** A retired cell's tree is unmounted; its direct root's top bridge leaves the cell
     host's logical children, and every bridge below is retired.
   - **Anchor retarget.** The anchor (the `DirectViewHost` or Controls layout that holds a direct tree's top) is
     distinct from a Controls child's logical owner (its bridge).
     - Moving a direct tree to another anchor moves only the top bridge: removed from the old anchor's logical
       children, inserted at the new slot.
     - Controls views keep their bridge as `Parent`, and MAUI re-subscribes the bridge's resource listener when
       its own parent changes.
     - `SetControlsAnchor`/`AnchorChild` (`DirectLayouts.cs` 98–129) no longer set Controls children's
       `Parent`, and `DirectLayout.Detach`'s clear of a child parented to the anchor (131–138) becomes the bridge
       detach above.
   - **After any of these:** no live element keeps a retired bridge or retired control as a logical child or
     parent, and nothing propagates to them, because they are out of every logical list and enumeration. They are
     collectable.
8. **Insertion: slot order under either semantics** (review M1, K1). Enumeration follows logical order, so
   bridges are always slot-aligned. A one-time probe on a scratch layout reads MAUI's `Layout.Insert` semantics:
   a non-`Element` view, then an `Element` A, then an `Element` E inserted at view index 1.
   - **`[A, E]`: view-index semantics** (MAUI 11 today). The view index is the correct logical index, because
     bridges pad the slots. Nothing more is done.
   - **`[E, A]`: Element-count semantics** (#40758 fixed: the logical index counts the `Element` views before the
     index, ignoring bridges). After `Layout.Insert`, Reactor moves **only the just-inserted `Element`** to its slot
     (`RemoveLogicalChild`, then `InsertLogicalChild`) before it is loaded. Siblings are untouched; the new child
     sees two extra `ParentChanged` events.
   - **Anything else** (a throw, a missing logical child): reported once. Reactor then re-places the inserted
     `Element` after each insertion and verifies the logical order.

   The headless tests run both semantics through an injectable insertion strategy.
9. **Operations.**
   - An insertion is one `Layout.Insert` (one native add) and, for a direct child, one bridge placement.
   - A removal is one `Layout.RemoveAt` plus the bridge detach.
   - A keyed move is the moved child's removal and insertion only.
   - Unaffected siblings are never removed, re-added or detached. §2.1.9 showed that re-adding the suffix detaches
     them, dropping focus, selection and the keyboard.
   - Each affected position is touched at most once per sync: a batch of N insertions is N native adds, and a
     reverse of N is at most N−1 moves, as for an all-Controls layout.
10. **Factory policy (review J2).** Both registries create stock layouts; there is no projection capability to
    acquire.
    - **A first direct child is an ordinary insertion** (rule 9): one `Layout.Insert` and one bridge placement.
      Measured with a stock layout (§2.1.12): the layout keeps its identity, and its siblings keep their native
      identity, focus, selection, IME and events.
    - **Custom handler registrations** and mapper changes for stock types apply to direct-registry layouts as
      they do to Controls-registry ones.
11. **Style shields and their ownership (review J1, J3, K2, K4, L1).** Reactor's own nodes, `ReactorBridge` (a
    `Layout`) and `DirectViewHost` (a `Grid`), have no counterpart in plain MAUI, so app styles must never reach
    them. MAUI's first-match rule takes a node's own-type key before any base type's, so an empty style under that
    key shields it, and the node's descendants still resolve the app's styles. A `Style` is mutable (`BasedOn`,
    `Setters`, `Behaviors`, `Triggers`), and MAUI re-applies a changed `BasedOn` to every live target
    (`Style.BasedOnChanged`). So the shields are **separate objects with separate owners** (§2.1.13):
    - **Reserved keys.** The full names of the two internal types, `Microsoft.UI.Reactor.Maui.Direct.ReactorBridge`
      and `Microsoft.UI.Reactor.Maui.Handlers.DirectViewHost`, are reserved in `Application.Resources`. The README
      documents them.
    - **The constructor shield (application-visible).** One per node type: a fresh empty `Style` that Reactor
      creates and owns under the reserved key in the root `Application.Resources`. MAUI resolves it during the base
      constructor (§2.1.12), which is the only reason it is published.
    - **Validated before every construction**, not just looked up. The entry must be **reference-equal to
      Reactor's owned instance** and pristine:
      - `TargetType` exactly the node type;
      - no `Setters`, `Behaviors` or `Triggers`;
      - `BasedOn` and `BaseResourceKey` null;
      - no `Class`, and `ApplyToDerivedTypes` false.

      The checks are O(1) on each construction.
    - **Collision policy: replace and report.** A missing key (the app replaced `Application.Resources`) gets a
      new owned shield, without a report. Any other mismatch (a non-owned entry under the reserved key, in the
      root or in a merged dictionary, or a modified owned shield) is handled the same way:
      - Reactor writes a **fresh** owned shield into the root dictionary, whose own entries take precedence over
        merged ones;
      - it reports once per key and cause (the diagnostic names the key and says what was found);
      - it leaves the app's object untouched.

      Alternatives rejected:
      - *Reject* (throw) would break an app over an internal type.
      - *Report only* would let the entry reach every new node at construction: round 7's key check let a
        bridge-type style and a merged-dictionary entry reach a new bridge (§2.1.13, S4 and S5).
    - **The node shield (private).** Each node's own `ResourceDictionary` holds **its own empty `Style`**. It is
      never published to any app-visible dictionary and is never the constructor shield. Dictionaries aren't
      shared, because `ValuesChanged` is a strong event; neither are node shields, so a mutation reached
      through one node's resources can't spread to another.
      - From the end of the node's constructor its own key resolves to the node shield, and MAUI unapplies the
        constructor shield (its target list no longer holds the node).
      - So no mutation of the application-visible shield reaches a live node: §2.1.13 S1 and S2 show live nodes
        at 0 while an application-shield-only node takes the mutation.
    - **Without `Application.Current`** (headless), nothing resolves during construction, and the node shield
      suffices.
    - **Locals alone aren't a shield:** MAUI's coercion lets a style that attaches after a local `IsEnabled` or
      `InputTransparent` write win (§2.1.11). The bridge's three behavioural properties are Reactor's local
      writes: `IsEnabled` (§2.8 rule 3), and `InputTransparent` and `CascadeInputTransparent` (§2.11.2).
    - **Fixes `DirectViewHost`** taking derived `Grid` and `Layout` styles today.
12. **What managed tools see** (review K1, L2). The trade isn't monotonic:
    - **Where it gains:** every node's visual parent is its enumerator, and the upward hop of §2.1.10 is gone.
    - **Where it loses:** a direct view in a Controls slot, including a `DirectViewHost`'s direct root that the
      override shows today (rule 3), appears as its bridge.

    In detail:
    - **Generic managed tools.** MAUI's `GetVisualTreeDescendants`, Visual Studio's live visual tree, Hot Reload's
      tree, and drivers that walk `IVisualTreeElement` all show a bridge where a direct view occupies a slot in a
      Controls layout, or where a direct layout has Controls descendants:
      - it is a `ReactorBridge` (a handler-less `Layout` with no frame) carrying the direct view's
        `AutomationId`, mirrored once at creation;
      - its children are the direct view's children; a leaf has none;
      - every other node is the real view.
    - **Hit-test helpers.** `GetVisualTreeElements` skips the bridge, which has no frame. So the chain at a point
      omits a represented direct layout while still finding the Controls views inside it (§2.1.12: `B, H, …`).
    - **Native automation is unaffected.** Appium, UI Automation and XCUITest read the native trees, which are
      unchanged: bridges have no native view and no accessibility peer.
    - **Two managed identities.** MAUI's `IVisualTreeElementProvidable` on a platform view returns the direct view
      itself. A represented direct view is therefore its bridge going down and itself coming up from native.
    - **Normalization is opt-in.** `ReactorVisualTree.Resolve` (rule 13) maps both identities to the view. Generic
      tools are unchanged unless they call it. The device runner (`Runner.cs` 111–122) and Reactor's E2E call it.
13. **`ReactorVisualTree.Resolve`'s contract** (review L3; declared in §2.4):
    - `Resolve(null)` is `null`.
    - **Ordinary nodes pass through:** any node that isn't a bridge, direct views and Controls views alike,
      returns the same reference.
    - **A live bridge** returns the direct view it represents, as `IVisualTreeElement` (direct views implement
      it).
    - **A retired bridge** that a tool retained returns `null`. It represents nothing live, and rule 7's detach
      cleared its presented-view reference, so it can never return a stale view. `IsBridge` stays true for it.
    - **Idempotent:** `Resolve(Resolve(x))` equals `Resolve(x)` for every node, because a represented view is
      never a bridge.
    - **Identity only.** It doesn't rewrite a node's parent or children: a tool normalizes every node it reads,
      parents included. For example, B's visual parent is `bridge(D)`, and resolving it gives D.
    - **What it can't do:**
      - change tools that don't call it;
      - put back the direct layout that MAUI's hit-test chain omits (the bridge isn't in the chain, so there is
        nothing to resolve).
    - **Threading:** it runs on the UI thread, like the tree it reads.

#### 2.11.2 Input transparency (review J3)

MAUI's contract (§2.1.11):
- `InputTransparent` on a layout cascades to its descendants while `CascadeInputTransparent` is true, which is
  the default.
- A descendant's explicit `false` doesn't escape a cascading ancestor.
- Natively a layout's transparency covers only itself; the cascade is each child's coerced value.

Reactor matches it on both registries, as for enabling (§2.8), and never writes an inherited value on a Controls
view's manual layer:

1. **Controls → Controls.** MAUI's coercion; nothing written.
2. **Through a bridge.** `ReactorBridge` is a `Layout`, so a Controls view inside a direct layout D coerces from
   its bridge and, through the bridge's `Parent` chain, from every Controls container above.
   - Reactor writes the bridge's `InputTransparent` as D's own declared value and its `CascadeInputTransparent`
     as true. Reactor's direct layouts have no cascade modifier, and true is MAUI's `Layout` default (§2.16).
   - The bridge's coerced `InputTransparent` is then D's effective value: own, or any cascading ancestor's.
   - MAUI's own propagation reaches the bridge through the stock layout's enumeration, including a
     `CascadeInputTransparent` change on an already-transparent parent (§2.11.1 rule 6; §2.1.12 S c7, 0 pulls).
     In §2.1.11's projected design that change needed an explicit watch (M); option (2) needs none.
3. **Direct views.** Reactor computes and writes a direct view's `InputTransparent` as its own value, or its
   direct parent's effective value (direct layouts cascade), or, at a segment's top, its bridge's coerced
   value. A direct layout with a bridge writes that bridge's coerced value, which already includes its own.
   It is written on every mount, ordinary update, controlled restore and patch: `DirectView.ApplyModifiers`
   no longer writes `n.InputTransparent ?? false`.
4. **Pure direct trees.** Between direct views Reactor computes the cascade itself. Today a direct layout's
   transparency covers only the layout itself, which is a direct-registry gap like §2.1.3's. 4d-1 fixes it.
5. **Re-propagation.** A direct ancestor's own value changing, or a bridge's coerced `InputTransparent`
   changing, writes the affected direct views (Reactor watches each bridge's `PropertyChanged`, and unsubscribes
   at detach, §2.11.1 rule 7). It runs as an input pass inside the tree's transaction, beneath skipped
   components too.
6. **What this fixes** (§2.1.11): the current product's anchoring (A), which:
   - never refreshes an anchored Controls child after mount;
   - doesn't carry a direct layout's transparency to Controls children;
   - doesn't cascade to direct views.

   With a Layout bridge every case matches plain MAUI on all four devices, both in the projected layout of
   §2.1.11 (L) and in option (2)'s stock layout with a representing bridge (§2.1.12, S).
7. **MAUI's coercion with styles** (§2.1.11): a Controls view's local `IsEnabled` or `InputTransparent` written
   before an implicit style with the opposite setter attaches loses to the style. Reactor mounts a Controls view
   before inserting it, as plain MAUI code that builds then adds does. So a declared `.IsEnabled(true)` or
   `.InputTransparent(false)` under such an app style behaves as plain MAUI does. That is §2.7 rule 7's one
   exception, which is documented and listed as a MAUI issue (§2.16). Reactor's own nodes are shielded
   (§2.11.1 rule 11).

### 2.12 Census and the styleable inventory (review D8, E3)

**The common-look census moves into 4d-1.** The property census excludes `ViewElement.Modifiers`
(`PropertyMatrix.cs` 348–365). 4d-1 adds the modifiers that are look properties: `BackgroundColor`,
`Background`, `Opacity`, `IsVisible`, `IsEnabled`, `Rotation`, `Scale`, `TranslationX`, `TranslationY`,
`ZIndex`, `Shadow`, `Clip`, `InputTransparent`, `Margin`, `Width`, `Height`, the minimums and maximums,
`HorizontalOptions` and `VerticalOptions`. Each gets the matrix's set, update, equal-render and clear steps on
both registries, a themed step where a typed overload exists, and a style step.

**The inventory.** Every element property is classified, and the census fails on an unclassified one:

| Class | Properties | Presence |
|---|---|---|
| Look: common (`LookProperties.View`) | the modifiers above | `null` = unset |
| Look: text (`LookProperties.Text`) | `FontSize`, `FontAttributes`, `FontFamily`, `TextColor`, `CharacterSpacing` (every text element) | `null` |
| Look: per control | Label: `TextDecorations`, alignments, `LineBreakMode`, `MaxLines`, `LineHeight`, `Padding`, `TextTransform`, `TextType`; Image: `Aspect`; BoxView: `Color` (positional, nullable), `CornerRadius`; ActivityIndicator: `Color`; ProgressBar: `ProgressColor`; Border: `Stroke`, `StrokeThickness`, `CornerRadius`, `Padding`; Button: `CornerRadius`, `BorderColor`, `BorderWidth`, `Padding`; ImageButton: `Aspect`, `CornerRadius`, `Padding`; Entry: `PlaceholderColor`, `HorizontalTextAlignment`, `ClearButtonVisibility`; Editor: `PlaceholderColor`; CheckBox: `Color`; Switch: `OnColor`, `ThumbColor`; Slider: the track and thumb colors; layouts: `Padding`, the flex enums; ScrollView: scroll bar visibilities; RefreshView: `RefreshColor`; IndicatorView: the colors, `IndicatorSize`, `IndicatorsShape`; shapes: `Fill`, `Stroke`, the stroke settings, `Aspect`, `RadiusX`, `RadiusY`, `FillRule`; ContentView: `Padding` | `null` |
| Look: layout spacings | `VStack.Spacing`, `HStack.Spacing`, `Grid.RowSpacing`, `Grid.ColumnSpacing` | a presence bit set by `init` (§2.4); public `double` unchanged |
| Look, theme values only (pages and Shell aren't `ViewElement`s, so not styleable) | Page: `BackgroundColor`; NavigationStack: `BarBackgroundColor`, `BarTextColor`; Tabs: the three colors; Shell: its eleven colors | `null` |
| Excluded: presence can't be told | RadioButton `IsIndicatorVisible`, IndicatorView `HideSingle`, CollectionView and CarouselView `ItemSpacing`, swipe modes (non-nullable, not look-critical: the presence pattern can extend to them later), `RoundRectangle.CornerRadius` (positional, non-nullable) | listed with the reason |
| Not look | content (text, sources, items, children, slots, inlines, data), controlled values, events, behavior (`Keyboard`, `IsReadOnly`, `MaxLength`, `Orientation`, …), identity and placement modifiers (`AutomationId`, grid and flex placement), `Style`, `StyleClass`, `Configure`, `Ref`, semantics | — |

**The spacing cases (E3).** For each spacing: unset with a style of 8 applies 8; explicit 0 with that style
keeps 0; `with { Spacing = 0 }` on an unset element makes it present (and unequal); removing the style entry
returns an unset spacing to MAUI's default (0 written); a declaration going from explicit 8 to unset under no
style returns to 0; `with` copies presence; equality distinguishes present 0 from unset; under an unchanged
style of 8, explicit 0 → unset → explicit 0 writes 0, 8, 0 (F5); the descriptor's clear resets the bit (a
`with { Spacing = 0 }` doesn't).

**Both factory paths (review J4, K1).** With option (2) (§2.11.1) both registries create MAUI's stock layout
types, so the census needs no type exceptions:
- **Unchanged:** the DSL census keys, the type floor (`PropertyMatrix.cs` 346: 58 element types), the exact-type
  assertions (`ScrollBridgeTests.cs` 107's `IsType<VerticalStackLayout>` holds on the direct registry) and
  fresh-view construction (`PropertyMatrix.cs` 249).
- **Both real factory paths.** Every layout case runs through the Controls registry and the direct registry,
  including `HybridHandler`'s Controls side, and both registries' reads are compared with a plain MAUI control.
- **Exact stock types, as a census check.** On both registries a layout case asserts the exact stock type. A
  mutant that introduces a subclass on either registry fails it, and with it the type-based style contracts
  (§2.1.12).
- **The style matrix** (§2.1.12's 23 cases, all five kinds) runs headlessly on `net11.0` against both
  registries' layouts, with plain MAUI layouts as the oracle. MAUI's style resolution is managed code.

**Mutants the census must catch.** Omitting a common field from the fieldwise modifier merge (`Opacity`);
omitting a per-control descriptor (`Entry.PlaceholderColor`); a descriptor whose native writer differs from
the handler's ordinary write (the census runs both and compares); a spacing presence bit not set by `init`
(explicit 0 under a style shows 8).

### 2.13 Tests

Each oracle names the mutation that must turn it red; every zero-write and no-warning oracle has a positive
control in the same test. Headless tests use the theme seam, a stub `ThemeSource`, the stub handlers' write
counters, and counters of `Update`, `Configure`, restore, invalidate-measure and redraw calls. **Write counts
are kept apart (review F6):** *mapper invocations* (MAUI mapping a key, whoever caused it), *primary patch
writes* (a descriptor write by a theme, style, Disabled or default pass) and *corrective writes* (the Android
hook's native writes after MAUI's mapping). An oracle names which count it constrains; "zero writes" never
sums them. Device tests
run on Mac Catalyst, iPhone, iPad and Android, `[controls]` and `[direct]`; their waits accept only
observations made after the action (a frame index or sequence number taken at the action).

**Headless: theme values and the look patch.**

| Test | Oracle | Mutation |
|---|---|---|
| Projection at mount | Light: the light value; Dark: the dark value | always light |
| Literal wins, both orders | `.TextColor(red).TextColor(themed)` and the reverse apply red; a switch writes nothing to `TextColor` (positive: a themed `BackgroundColor` on the same element is written) | last call wins |
| `with` is a literal | `with { TextColor = red }` beside a binding applies red | binding over field |
| Literal removal | a render without the literal applies the binding | keep the stale literal |
| Switching while overridden | two switches: zero writes to it; after removing the literal, the next switch writes it | patch overridden properties |
| One binding per property | two `.Themed` calls on one descriptor: the second's values; a typed overload then `.Themed` on its descriptor: one binding, the later | key by delegate or call site |
| A literal over a themed style setter | red, and a switch writes nothing to it (positive: an unoverridden themed setter is written) | style binding over declared literal |
| Look patch only | a switch on a themed view with a controlled value's native drift pending, a `.Set(...)` counter and a themed `GraphicsView`: drift not restored, `Configure` 0, redraw 0, `Update` 0; positive: an ordinary render restores, configures and redraws once | route the patch through `Update` |
| Invalidation narrowed | a themed font size: one measure invalidation; a themed color: none (positive: the font size case) | invalidate on every patch; never invalidate |
| Declared vs applied | during and after a switch `Live` returns the declared instance; the next ordinary update diffs from the patched applied element (an unchanged themed value writes nothing) | `Live` returns applied; applied not updated by the patch |
| No renders | a switch: render counts unchanged (positive: a state change renders once) | re-render on the event |

**Headless: the theme authority, transactions and dispatchers.**

| Test | Oracle | Mutation |
|---|---|---|
| Last announced theme | stub: announced Dark while `RequestedTheme` reads Light: patches and later mounts use Dark | read `RequestedTheme` |
| Before the first announcement | a source subscribed after a stub divergence starts from `RequestedTheme` | — (boundary documented) |
| Divergence diagnostic | a divergence settled after two frames with the generation unchanged: one report; a trait still old at the event but new at frame 1: no report; a newer announcement before the check: no report (positive: the first case) | report at the event; ignore the generation |
| Flip inside the pass | the stub source announces during the pass: the pass re-runs, every node ends on the newest theme, each patched at most twice | mark applied before settling |
| During first mount | a change while the first commit mounts: later nodes mounted with the new theme, earlier ones patched at the end, none twice | nested pass |
| A recycled cell | a cell rebinding A→null→B (with and without `ReuseItemTrees`) during a flip: no write to the retired tree, B on the new theme | live list, no liveness check |
| A boundary removes later nodes | a write throws; the boundary unmounts later enrolled nodes: no write to them; one error | no liveness check |
| A later switch after a throw | the failed node is patched next time | drop it |
| Two windows, two dispatchers | roots on the announcing dispatcher patched in the event; a root on another stub dispatcher patched by a posted pass, after the event; one closed during notification: no write | patch every root synchronously |
| Background announcement | a stub announcement from a non-UI thread: no write off the root's thread; the posted pass patches | write on the announcing thread |
| Unmount | after unmount the source's subscriber count for the root is 0 (direct proof) and the root is collectable (a `WeakReference` after GC); positive: a live root is counted | rely on MAUI's weak event manager |
| Atomic snapshot (F3) | a stub source that publishes between a reader's two field reads (a controlled interleaving hook): the reader still pairs theme and generation of one announcement (it read one reference); a pass started before a publication settles on the newer generation | separate theme and generation fields |
| Late, older notification (F3) | a posted wake-up for generation 1 arriving after a synchronous pass applied generation 2: no primary writes, the pending generation stays 2 (positive: a wake-up for a newer generation runs a pass) | take the notification's generation; lower the pending one |

**Headless: styles, Disabled, eligibility, spacing, inventory.**

| Test | Oracle | Mutation |
|---|---|---|
| Fill-unset census | every inventory descriptor of every type: style fills it when unset, the declaration keeps it when set; common modifiers fieldwise | omit `Opacity`; omit `Entry.PlaceholderColor` |
| Spacing presence | §2.12's spacing cases | presence bit not set by `init`; `with` not copying |
| Per-type fall-through | outer `{Label, Button}`, inner `{Label}`: buttons use the outer; inner `Remove<Label>()`: labels use the outer | inner hides outer |
| Membership reaches every host | Empty → a literal `Label` style → Empty, beneath a skipped component: the labels (no bindings, variants or defaults) take the style and return to their declaration; zero renders (positive: the same instance writes nothing) | restyle only theme-enrolled hosts |
| Root boundaries | a cell uses the list's scope; a standalone `ReactorPage` without `WithStyles` uses none | inherit across standalone roots |
| MAUI's own enabling (F2) | a Controls `Button` disabled by its XAML style (stub `IsEnabled` false), `ElementStyles` normal teal / disabled gray: the gray variant; the stub turning true outside Reactor's writes: one Disabled pass, teal (positive); a `PropertyChanged(IsEnabled)` raised by Reactor's own write: no pass | effective from Reactor's declaration and style only; ignore outside changes; react to own writes |
| The coincident app write (G3) | a Controls child under a Reactor-disabled parent (Controls → Controls, and Direct → Controls through the adapter): the app writes the child's local `false` (`.Set` run once, then no ordinary update), the parent re-enabled: the child stays disabled, as in plain MAUI (§2.1.9 (A)); Reactor's manual-layer write count on the child is 0 (positive: a declared `.IsEnabled(false)` writes once) | write the inherited state on the child's manual layer and clear it |
| The adapter (G3) | a direct layout disabled → its Controls children disabled through the adapter (MAUI's `IsEnabledCore`), with zero writes to the children; re-enabled → enabled; their implicit styles and `AppThemeBinding`s still resolve through the adapter; nested direct layouts chain adapters | anchor by `Parent` only (no inheritance); write the children |
| The bridge as input (F2, G3) | a Controls layout disabled by its XAML style (stub) over direct descendants: they are written disabled, including after a Reactor parent disable → re-enable and an unrelated child render; the layout's `IsEnabled` changing outside Reactor re-propagates both ways through MAUI's own push to the bridge (positive: an enabled layout leaves them enabled); Reactor's write to the bridge never reads back as the input (the input is the layout's own `IsEnabled`) | direct descendants from Reactor state only; read the bridge's own value as input |
| Own vs effective enabled (direct) | a direct child's state update while its parent stays disabled: written disabled; a controlled restore under a disabled parent: written disabled; an own-disabled value cleared under a disabled parent, then the parent re-enabled: enabled; an explicit child `IsEnabled(true)` stays disabled under the parent | write own; `n.IsEnabled ?? true` on direct views |
| A XAML-disabled anchored child | a Controls child whose XAML style sets `IsEnabled = false`, under a direct layout disabled then re-enabled: Reactor writes nothing to the child, which stays disabled (positive: a child without the style is enabled) | write or clear the child's value |
| `IsEnabled` in a variant | ignored, one report | apply it |
| Disabled precedence | an effectively disabled button: the variant's background above the declared literal; enabled: the literal | literal over variant |
| Propagation | disabling a parent patches descendants' variants below a skipped component and in cells; re-enabling restores | own state only |
| Style-supplied `IsEnabled(false)` | the style disables: variant applied | ignore styled `IsEnabled` |
| Theme while inherited-disabled | a switch resolves the variant's bindings | resolve the normal style |
| Eligibility union | a binding needing Controls only in Dark, and one only in Light; a Disabled variant needing Controls: a Controls view from mount; switches and disabling keep native identity, a child's hook state, its effect (no cleanup) and its ref | decide on the current theme or state |
| Late capability, routed | a style replacement adding a gradient to a mounted direct button, beneath a skipped component; a parent disabling activating a Controls-only variant that arrived after mount: the host is replaced through `CanUpdate` (new native identity, the host's subtree remounted: child state reset, cleanup ran, ref rebound), owners above keep state, zero renders of the skipped owner (positive: a patchable change keeps identity) | patch silently; re-render the owner |
| Routing in place (F4) | the same declared instance across renders: a later style entry needing Controls replaces the direct host (new native identity, the subtree remounted, the slot unchanged among its siblings, `Live` the same declared instance); removing the entry replaces it back with a direct view; then ordinary renders keep identity, theme toggles and Disabled toggles keep identity and write patches only | route through ordinary `Update` (returns early on the equal declaration); pass the projected element as `Live`; lose the slot |
| Fresh mount lifetime (G2) | keep the old node's handler context and native control; replace the backend direct → Controls and back: an event raised on the old control reaches no callback, a report queued by the old context before the replacement is dropped when drained, and the old node stays `Unmounted`; positive: the new node's event reaches the current callback once | re-mark the old node mounted; reuse its context |
| Mixed insert (G1, M1) | a Controls layout's children in every order of direct and Controls views, inserted, removed and moved by key, **under both insertion algorithms** (an injectable insertion strategy simulating MAUI's view-index semantics and the Element-count semantics of a fixed #40758, each driving a view list and a logical list): nothing throws, the views' order matches, bridges stay slot-aligned and the logical order equals the slot order under both, and **no unaffected sibling is removed or re-added** (native child-operation counter) | `Layout.Insert` at the view index; re-add the suffix; trust MAUI's logical index under Element-count |
| The probe (M1) | the one-time probe classifies the stub's view-index algorithm, its Element-count algorithm, and a throwing one (reported once, tail fallback with per-insert verification); it runs once per process (counted) | assume today's algorithm |
| Batched operations (G4) | a direct prefix and a long Controls suffix: N insertions are N native adds; a keyed move is one remove and one add of the moved child; a reverse of N is at most N−1 moves; each affected position is touched at most once per sync (counter per position) | touch a position twice; re-add siblings |
| Representation (H1, K1) | §2.1.10's tree headlessly, stock H: the enumeration lists every slot once, in slot order (a direct child as its bridge, a leaf bridge with no children), every node's `GetVisualParent` is its enumerator (B's is its bridge; an unbridged direct view's is its owner's bridge), and `ReactorVisualTree.Resolve` maps every bridge to its view, normalizing to the real-view shape | enumerate the presented view as a view list (crashes on a leaf); a direct view's parent the direct layout when it is represented |
| Bridge lifecycle (H2) | with the enclosing root alive, each of: a Controls child removed from a direct layout; a direct child removed from a Controls layout; keyed moves; reparenting by anchor retarget; backend replacement both ways; a cell retired (recycled, with and without `ReuseItemTrees`): the old memberships are gone from every logical list and enumeration, the retired bridge has no parent, no logical children, no presented view and no Reactor watch; toggling the old parent's `IsEnabled` and `BindingContext` reaches nothing retired (property-changed counters on the retired nodes, binding-context value); the retired bridges and controls are collected (`WeakReference` after GC; positive: a live bridge's reference survives) | keep a membership; keep a watch; anchor = owner |
| Style matrix (K1) | §2.1.12's 23 cases on the five kinds, headless, through both registries' real factories: every read equals a plain MAUI stock layout's; positive control: a plain subclass differs in 17 cases | a subclass on either registry |
| Exact stock types (K1, J4) | each layout element on both registries mounts the exact stock type; the direct registry's layouts take a custom stock-type handler registered by the app (positive control: a Controls-registry layout takes it too) | a projected type |
| First direct child (J2) | a stock layout with only Controls children gains a direct child later: one view insertion and one bridge placement, the layout's identity, native view and siblings unchanged (native child-operation counter: 1 add, 0 removes; no `ParentChanged` on any sibling) | replace the layout; re-add siblings |
| Style shields (J1, J3, K2, K4) | a counting behavior and a counted attached-property setter in a derived `Layout` style in `Application.Resources`, and derived `Layout` and `Grid` styles in scopes: neither ever reaches a `ReactorBridge` or a `DirectViewHost` (0 setter changes, 0 attaches, from construction through parenting, a theme switch and a move; positive controls: a bare bridge and a stock `Grid` take them); the app-level shield is re-ensured after the app replaces `Application.Resources`; each node owns its dictionary (distinct instances), sharing one `Style` object; the shielded bridge's Controls children still take the app's styles | a per-node shield only (2 setter changes, 1 attach); a shared dictionary; a shield keyed by a base type |
| Shield ownership (L1) | with live nodes and a node constructed next: the application shield's `BasedOn` set in place, a setter and a behavior added in place, the root `Application.Resources` replaced, a merged dictionary holding a bridge-type style, an app style written under the reserved key: live nodes 0 behavior attaches and 0 setter changes in every case; the next node 0 from construction on; one report per key and cause (modified owned shield; non-owned entry), none for a missing key; the replaced app object unmodified; node shields distinct objects, none reference-equal to the application shield; positive control: a node with only the application shield takes the in-place mutations | one shared object for both layers; a key-exists check; report without replacing |
| Input transparency (J3) | §2.1.11's c1–c7 over a Controls layout → direct layout → Controls and direct children, headless (coerced `InputTransparent` of the Controls child; the written `InputTransparent` of the direct views), equal to the same tree in plain MAUI; also a pure direct tree (a direct layout cascading to direct children) and a nested direct layout with its own bridge | a `VisualElement` bridge (cascade broken); no `CascadeInputTransparent` watch (c7 stale); direct views written from their own value only |
| Input re-propagation (J3) | H's `InputTransparent` and `CascadeInputTransparent` toggled outside Reactor: one input pass, the direct views rewritten (counted), no ordinary update; Reactor's write to the bridge doesn't read back as an outside change (positive: an outside change does) | ignore outside changes; react to own writes |
| Inertness (K4) | a bridge whose `Handler` is set throws and counts; its layout manager throws on `Measure` and `ArrangeChildren`; across every headless and device fixture both counters stay 0 (positive control: forcing a handler onto a test bridge counts 1) | a bridge that silently accepts a handler |
| `ReactorVisualTree.Resolve` (L3) | live: a bridge resolves to its view, a direct view and a Controls view to themselves (same reference), a full traversal is idempotent under `Resolve`; retired: a bridge retained after its detach resolves to `null` and `IsBridge` is true; `null` resolves to `null`; parents aren't rewritten (B's parent is still the bridge; resolving it gives D) | return the stale view or the bridge for a retired one; throw on `null`; rewrite parents |
| Insertion under Element-count semantics (K1, M1) | the injectable Element-count strategy: after `Layout.Insert`, only the new `Element` is re-placed (one remove and one insert on it, none on siblings), the logical order and hence the enumeration stay in slot order (positive control: without the re-placement the enumeration is out of order) | rely on MAUI's index; move bridges |
| Inventory | every element property classified | — |

**Headless: Android defaults (stub platform) and fonts.**

| Test | Oracle | Mutation |
|---|---|---|
| Ownership | a Controls view with an implicit style, an explicit style, a themed setter, an `AppThemeBinding` (stub `IsSet` true): not written; none (`IsSet` false): written; a direct view unset: written | repair every unset-in-Reactor property |
| Clear back to a style | a Reactor override cleared over a XAML style: not repaired (positive: cleared with no style: repaired) | repair after every clear |
| Whole lists | the written default carries the disabled state: enabled → disabled → enabled shows each state's color; the applied record is unchanged | write the scalar default |
| Hook: a first repair (F1 a) | a view mounted under a `Disabled`-only setter (stub `IsSet` true while disabled), a theme change while disabled (0 corrective writes), enabled: one corrective write of the current generation's reference (positive: the same view with the opt-out: 0) | gate on "previously repaired" |
| Hook: no retained list (F1 b) | repaired in Dark, the setter takes over, a change to Light while it holds (0 corrective writes), released: the Light reference written | replay the retained list |
| Hook: liveness (F1 c) | unregistered (unmounted) before MAUI's mapping: 0 corrective writes; a replaced handler: 0 to the old view; a registered view: 1 (positive) | keep unmounted views; no handler check |
| Hook: no re-entry | the hook makes no `UpdateValue` calls (counted) and no mapper invocation follows its write | write through `UpdateValue` |
| Snapshot key | two contexts (activity, Material wrapper) give two snapshots; a new generation drops them; reference views disposed (counted) | key by class and configuration |
| Startup-only opt-out | setting it after the first mount throws; off: nothing written (positive: on writes) | read dynamically |
| Font normalization | `sansserif`, `sans-serif`, `sans-serif-medium`, `serif`, `monospace`, `OpenSansRegular-medium` (the alias plus a weight suffix): no report; `NoSuchFont`, `NoSuchFont.ttf`, `no such font`: one report each, once | compare raw names |
| Font evidence | registered alias: no native lookup (counted); iOS PostScript name: available; missing: definite on iOS, suspected on Android 14+, none below | sentinel or fallback equality alone |
| Sizes and traits | one classification per family across sizes and attributes; iOS Bold on a single face: one trait report; Android: none | report per size; never report traits |
| XAML gap | a direct label under an app-level implicit `Label` style: one warning; a second: none; Controls registry: none; no style: none | per view; never |

**Device.**

| Fixture | Oracle |
|---|---|
| `Theme_SameFrame [controls|direct]` | a Reactor-themed label, a MAUI `AppThemeBinding` label and a `UseAppTheme` probe: the themed label's new color at the same frame index as MAUI's (0); the probe (later on Android), observed by a frame callback, is the sampler's positive control |
| `Theme_LookPatchOnly [controls|direct]` | mapper hook: a switch maps each themed property once per view and nothing else; a themed Entry with drift isn't restored; positive: a `Text` change maps once |
| `Theme_LiteralWins [controls|direct]` | both orders, `with`, removal; a switch while overridden changes nothing on the platform (pixels), the themed sibling changes |
| `Theme_Divergence` | a nested set during the change: Reactor's views show the announced theme, the report arrives once after the settled observation; a normal change reports nothing (positive control) |
| `Theme_SystemAppearance`, `Theme_ForcedTheme` (host-driven, iPhone, iPad, Android) | platform-started changes land in MAUI's frame; iOS's stale theme after a forced theme is reported |
| `Theme_Eligibility [direct]` | a binding or variant needing Controls in one state: identity unchanged across switches and disabling; a late style adding one: replaced like a declared change |
| `Styles_Parity` | `ElementStyles` for Label and Button: native font, size, color and width equal on both registries and equal to a plain MAUI view under the equivalent XAML style; override wins, removal shows the style, a switch restyles |
| `Styles_Scopes` | nested scopes fall through per type; restyling patches without rendering (render counter), reaching unthemed labels |
| `Spacing_Presence [controls|direct]` | a style's spacing on an unset stack (geometry), an explicit 0 kept, style removal back to 0 |
| `Disabled_Inherited [controls|direct]` | a disabled parent: children disabled natively and showing the variant, including an anchored Controls child and an explicit-enabled child; a child state update under it stays disabled; re-enabled: back; a XAML-disabled anchored child stays disabled |
| `Android_RepairHook [controls|direct]` (Android) | §2.1.8's cases (a), (b), (c) with the real hook: no write while a Disabled setter owns the color and the current generation's default after release, never the retained list, nothing after unmount (through MAUI's `UpdateValue` while it still maps the removed view, the hook's guard once Reactor disconnected it, as on Android at once; a mounted view's real mapping as the positive control); corrective writes counted apart from mapper invocations |
| `Disabled_MauiSource [controls|direct]` | a XAML-disabled Controls button shows the `ElementStyles` Disabled variant; a XAML-disabled Controls layout disables its direct descendants (native, through the bridges), also after a Reactor parent disable → re-enable and an unrelated child render; the source changed outside Reactor re-propagates both ways |
| `Bridges_Topology [direct]` | §2.1.10's H → D (interleaved Controls and direct children) → F (nested), through Reactor: the runner's traversal (normalized by `ReactorVisualTree.Resolve`) lists every real view once in slot order, and raw, every slot once with each node's parent its enumerator; a `BindingContext` changed after mount reaches B and G; H's implicit style and a theme change reach them; H disabled disables them (Window set, `IsLoaded` true); H's native children are exactly its views |
| `Bridges_Lifecycle [direct]` | the H2 cases on device: after each, the runner's traversal shows no retired view, the old parent's toggles reach nothing retired, and the retired bridges and controls are collected |
| `Layouts_StyleMatrix [controls|direct]` | §2.1.12's 23 cases through each registry's real factories against plain MAUI layouts under the same app styles, all five kinds: every read equal; the plain-subclass negative control differs |
| `Layouts_FirstDirectChild [direct]` | a stock layout with a focused `Entry` after the insertion point gains its first direct child through Reactor: the layout's identity and native view unchanged, the entry keeps focus, selection, the keyboard and first-responder status, no `Unfocused`/`Unloaded`/`ParentChanged`, (Android) not detached and 0 children removed; positive control: the replacement path loses all of them |
| `Input_Transparency [controls|direct]` | §2.1.11's c1–c7, through Reactor on both registries, hit-tested natively (UIKit's window hit test; Android touches dispatched to the decor view): every case equals plain MAUI's on the same platform; positive control: c1 hits B and E |
| `Bridges_StyleShield [direct]` | app-level and scoped derived `Layout` and `Grid` styles with a counting behavior and a counted setter: Reactor's bridges and `DirectViewHost` take none from construction on; Controls views below them take the app's |
| `Bridges_ShieldOwnership [direct]` | §2.1.13's five mutations through Reactor, with live bridges and `DirectViewHost`s and one constructed next: no counting-behavior attach or probe-setter change on any of them; the reports as in the headless test; positive control: an application-shield-only node takes S1, S2, S4, S5 |
| `Bridges_LeafPrimitives [direct]` | §2.1.12's stack with every direct primitive through Reactor: traversal unique (raw and normalized), native taps reach the direct button and B, removal, re-insertion and insertion keep it so, MAUI's tree and hit-test helpers run without materializing a bridge (both counters 0) |
| `Layout_MixedInsert [direct]` | a Controls layout with a direct child before a Controls child mounts, and survives insertions and moves (it threw before); a focused `Entry` after the insertion point keeps focus, selection, the keyboard and first-responder status, gets no `Unloaded`/`ParentChanged`, and (Android) is never detached; native and handler identity unchanged |
| `Enabling_CoincidentWrite [controls|direct]` | §2.1.9's (A) sequence through Reactor on both registries, Controls → Controls and through the adapter: the app's local `false` survives the parent's re-enable, as in plain MAUI |
| `Replacement_Lifetime [direct]` | a late style forcing Controls and its removal: the old native's events reach nothing after each replacement; the new one's work |
| `Android_Defaults [controls|direct]` (Android) | after an app-started change: owned properties show the in-event references (enabled and disabled), cleared colors too; implicit styles, explicit styles and themed setters keep their values; a Reactor override cleared to a XAML style shows the style; a `Disabled`-only setter unapplied shows the reference; with the opt-out, MAUI's stale behavior (the positive control) |
| `Fonts_Registered [controls|direct]`, `Fonts_Evidence [controls|direct]` | spellings render the face (width equals plain MAUI's, differs from default); missing families: definite on iOS, suspected on Android 14+; the system aliases not reported; Reactor adds no MAUI warnings (log capture count) |

### 2.14 Gate

Hard premises, characterized first in the implementation; if one fails on a device, stop and report:

1. **The same frame.** Reactor's in-event look patch shows at the same frame index as MAUI's bindings on all
   four devices for app-started changes, and on iPhone, iPad and Android for platform-started ones.
2. **Look patch only.** A switch produces one primary patch write per themed property per view, one mapper
   invocation each and no other mapper invocation, and runs no `Update`, `Configure`, restore or redraw;
   measure is invalidated only by size-affecting properties. Corrective writes are counted separately and
   occur only for Android-owned defaults (F6).
3. **Android defaults.** For every Android platform class Reactor renders, a per-control characterization
   (app- and system-started, inside the event) lists which defaults go stale; the resolver covers exactly
   those, each reference equals a fresh handler-created view in every state, and no property with a MAUI
   source is written. The hook reproduces §2.1.8's (a), (b) and (c).
4. **Disabled.** Reactor's effective state and variant match plain MAUI's §2.1.3 cases on both registries, and
   MAUI's own enabling (§2.1.8) reaches Reactor's effective state, direct descendants included.
5. **Font evidence.** Every spelling of §2.1 and every alias of §2.10 rule 2 is classified as stated, with no
   extra MAUI warnings.
6. **Performance (E7).** `Reactor.Maui.Benchmark` (1,000 rows, both registries, all four devices):
   - **Method.** Baseline (`1a8d88c6`) and candidate builds run paired and interleaved (B, C, B, C, …), at
     least 9 pairs after 2 warm-ups. Noise is calibrated first by running baseline against baseline the same
     way; the tolerance for a metric is the larger of 3% and twice the calibrated baseline-vs-baseline
     spread of the paired median difference.
   - **Metrics, gated separately:** render (Reactor's reconcile and handler writes), layout (forced native
     measure and arrange), and managed allocations.
   - **Positive and negative controls (F6).** A candidate with injected overhead in the projection path (a test
     switch) sized at three times the tolerance plus the calibrated noise must fail the gate, so a failure is
     never marginal; and baseline against baseline must pass it (no false failure). Without both, the gate's
     power is unproven and it doesn't pass.
   - **Rule 1, a repeated miss (review decision after the first runs).** A metric fails a premise only if it
     misses in two independent runs, as /perf's "flagged twice" rule; the tolerance stays max(3%, 2× noise). A
     single miss triggers exactly one rerun of that leg. The same rule applies to the baseline-vs-baseline
     control, which must not show a repeated miss. Every single miss is reported with its rerun value. (Each
     run tests 24 metrics for this premise and 12 for premise 7 at about a 5% level each, so a stray miss in the
     candidate or the control is expected with no change at all; the first Mac and iPhone runs showed such
     misses that didn't recur, e.g. UpdateOne/controls render +21.6% in one run and −15.5% in the next.)
   - **Measurement fixes (review decision; each fixes a demonstrated defect, §2.18.6):**
     - *A balanced order.* Quadruplets B, C, B2, X run as a Williams square. Evidence: a cyclic rotation put B
       right after the injected arm in every quadruplet, a carryover that favors the candidate.
     - *Allocations by each arm's minimum.* Evidence: allocations are deterministic except for additive steps
       that land on any arm (Mac Catalyst's attach state, 3,179/3,339/3,499 KB for the same tree, also at
       `1a8d88c6` and with identical arms; Mono's 2,560 KB chunks), which inflated the paired medians and
       failed the baseline-vs-baseline control.
     - *UpdateOne as the fastest of three runs per launch, in both builds.* Evidence: a single 10 ms UpdateOne
       lands on one of two timing modes a third apart, in every arm including the baseline's repeat, so its
       median swung ±35% between runs and the control failed.
     - *Every scenario as the fastest of three runs per launch, in both builds* (the rule above, widened). Evidence:
       on Android the baseline-vs-baseline control missed Mount/direct/layout in two runs on the final code (runs 7
       and 8), a heavy tail in every arm: about 25 ms with samples at 40–75 ms in B, B2 and C alike (B2/B from −42%
       to +107%), while the candidate passed every metric in both runs. The allocation is each launch's smallest
       too, as UpdateOne's was. Android's paired runs 9 and 10, Mac Catalyst's run 2 and the iPad's run 2 use it;
       every earlier run used UpdateOne's rule alone. The injected-overhead control still fails the gate (runs 9
       and 10).
     - *A seeded random arm order for the in-process mixed benchmark.* Evidence: a fixed square put the mixed
       arm on the expensive side of the Mac attach step in all nine iterations (+4.9% by floor, never the
       cheap side), which the control caught.
     - *Each in-process arm's sample the fastest of three runs* (mixed and look benchmarks; every arm, both
       baseline copies included). Evidence: on iPhone the all-Controls tree's Reverse render was bimodal in every
       arm (about 105–117 ms or 128 ms, the calibration copy too), and the baseline-vs-baseline control missed on
       it in both runs (rule 1); the injected-overhead control still fails the gate afterwards.
     - *A calibration arm for the look leg* (`literal2`, the literal tree again, in a rotated order with the styled
       and literal trees; reported as the leg's baseline-vs-baseline control under rule 1). Evidence: Android's
       UpdateAll renders are bimodal (about 5 or 25 ms) in both arms even as the fastest of three, and the leg had
       no control to tell that from a cost. Condition (b) of the pre-approval rested here on that demonstrated
       bimodality, not on a control miss (the leg had no control to miss).
     - *The look leg's render and layout in a no-GC region* (every arm; allocations are gated on their own and the
       collections inside the timed regions are reported). Evidence: on Android a collection costs about 150 ms with
       its Java bridge and lands in whichever phase crosses the threshold. The styled tree's few extra kilobytes moved
       one from the layout into the render (direct/Mount styled 808 + 56 ms with three collections in the render and
       none in the layout, literal 616 + 224 ms with two and one), and an untimed 1.5 MB of garbage before the literal
       tree's render did the same with no product change (814 + 52 ms, three and none): the literal-with-garbage arm
       is a control the old timing fails. Run 3's `literal2` control also missed on both registries' UpdateAll and on
       direct Reverse (+37.6%, −32.2%, +23.2%). The injected-overhead control is untouched (the paired protocol doesn't
       use this timing), and a spin inside the region is still timed.
     - *The look leg's no-GC region started before the settle, not just before the timer* (every arm). Evidence:
       starting a region collects, and on Android that collection's Java bridge work runs on after it, so the region
       as first built put it inside the timer, in every arm: Android look runs 4 and 5 timed the Controls UpdateAll
       render at about 103 ms in all three arms (16 ms in run 3, without the region) and the direct UpdateAll layout at
       about 140 ms (15–20 ms), which inflated the base of the 10% bound sixfold. The `modeprobe` diagnostic
       (`REACTOR_BENCH_MODE=modeprobe`; 16 rotations, one process, no collection inside any timed region) measured
       the Controls UpdateAll render at 8.3 ms median with plain timing, 678 ms with the region started just before
       the timer and 11.5 ms with it started before the settle (minimums 5.6, 88 and 5.6 ms); the direct UpdateOne
       layout at 4.3, 82 and 2.5 ms. Two Android runs then failed at their start with no result (their logs were
       overwritten before they were read); a region ending during the settle was the one failure the leg raised
       there, so such a region is now settled again, up to five times, and the repeats are reported (none in the runs
       since). The injected-overhead control is untouched, as above.
     - *The look leg's layout timed after a settle of its own* (review 11, every arm). Evidence: the leg's
       `literal2` layout control missed in five of seven Android runs (10, 12, 14, 15 and 16; run 16: controls/Mount −18.6%,
       controls/Reverse −14.8%, direct/UpdateAll +34.1%), and the styled tree's repeated layout misses (controls/UpdateAll,
       controls/Reverse, direct/Mount, §2.18.6) came with identical native layout work: the `layoutprobe` diagnostic
       counted the same measure invalidations, native views with a layout requested and Controls property changes (names,
       counts and the first row's order) in both arms of every case. Run 16 recorded every repeat: with no collection,
       one arm's layouts of one tree spread 35–69 ms; after a collection in the render, the direct mount's literal
       layout took about 46–50 ms instead of 33. The `gapprobe` diagnostic (`REACTOR_BENCH_MODE=gapprobe`) varied
       what ran, untimed, between the render and the layout: a collection there took the layout from 40–57 ms to
       153–202 (its Java bridge aftermath, which lasts up to about a second and competes for the CPU); a collection and
       150 ms made the control healthy (run 17: every row within 3.6%) but left the layout set by whether the render had
       collected, which the collector decides differently per arm (about 200 ms after a render with none, 55 after one
       with some; the styled mount +254% and +206%); longer idle waits slowed the next layout (90–150 ms), and with a
       second only, a collection landed inside every Controls layout. A collection, a second's wait, a new no-GC region
       (its own small collection) and half a second, then a 100 ms spin before the timer laid out each case within a
       few percent whatever the render collected, with no collection inside the layout (controls Mount 51–56 ms, UpdateAll
       42–46; direct 45–56 and 36–42). The render is timed as before; the injected-overhead control is untouched.
     - *Not adopted: a no-GC region for the paired protocol.* Android's baseline-vs-baseline control missed
       UpdateOne/direct render in runs 2 and 3 (and UpdateAll/controls render in run 3), which looked like the look
       leg's collection placement. It isn't: none of the two runs' B, B2 or C samples had a collection inside its timed
       region (every one `gc0`), so a region has nothing to move; started just before the timer it distorts the
       timing (above), and started before the settle `modeprobe` showed no reliable change (UpdateOne/direct render
       fast, under 2.2 ms, in 12 of 16 samples against 7 of 16 plain, at a host load between 160 and 260; the
       Controls UpdateAll render's median higher, 11.5 against 8.3 ms). The misses are that render's two levels,
       about 1 and 3–4 ms on Android (2.6 and 9 ms on iPad), in every arm and even as the fastest of three; rule 1's
       second run decides them.
   - **Standing pre-approval (review decision).** A further measurement change needs no review if it applies
     identically to every arm, a demonstrated defect justifies it (shown by the baseline-vs-baseline control or a
     positive or negative control), and the injected-overhead control still fails the gate afterwards; each is
     documented here with its evidence.
   - **Unstyled, unthemed tree:** each metric within tolerance of the baseline.
   - **Styled and themed tree** (an app-wide `ElementStyles` for Label and Button with themed colors) against
     the same visuals declared as literals (restated, §2.18.6): render overhead ≤ max(10%, 0.5 µs per styled or
     themed host), on the slowest device under rule 1 (a fixed 10% can't hold where the base is small: Android's
     UpdateAll renders in about 3.5 ms, so its copies cost +30–41% relative, about 1 ms per 3,000 styled hosts);
     allocations bounded at one element copy (and one modifier copy) per styled or themed host per render, none
     for an unstyled host, none when nothing that decides the projection changed, by the copy-counting tests; the
     residual reported; layout within tolerance.
   - **A theme switch** of the styled tree: lands in MAUI's frame; Reactor's projection pass, excluding Android's
     resolver, within 1.2× MAUI's own `AppThemeBinding` switch over the same views (§2.1's cost probe). The total
     including the resolver is reported, not gated: MAUI repairs no defaults at all, so the resolver is extra work
     for a visible fix.
   - **Android's resolver** (restated to scale with what it walks): ≤ 5 µs per registered view cold and ≤ 2 µs warm,
     on the slowest device. If that bound fails under rule 1, the theme pass narrows to hosts that could own a
     default color, ownership tracked per host and rechecked when a Controls view's style changes outside Reactor.
7. **Mixed layouts (G4).** A mixed-layout benchmark on all four devices, both registries, run and gated like
   premise 6 (paired, noise-calibrated, injected-overhead and baseline-vs-baseline controls): a direct prefix
   and a 500-view Controls suffix; batch insertions (50 at scattered positions); keyed moves (50); a reverse of
   500. Against the same edits on an all-Controls layout: native child operations equal (counted), each
   affected position touched at most once per sync, no unaffected sibling removed or detached, and render,
   layout and allocations within tolerance; mounting with bridges within tolerance of mounting without them
   (§2.1.9 measured S2 ≈ bare). As built, in process: four arms per iteration in a seeded random order (the
   all-Controls tree twice for the calibration, the mixed tree, and an all-Controls tree 30% heavier in every
   scenario as the positive control; injected overhead has no path into a bridge), under rule 1. A repeated
   layout miss gets a `1a8d88c6` arm (old anchoring, no bridges) to separate direct views' measure cost from the
   bridges'; only a difference that belongs to direct views is accepted.
8. **The bridge topology (H1, H2, K1, K3).** Through Reactor's own bridges on stock layouts, on all four devices:
   - **Enumeration:** every slot once in slot order, each node's parent its enumerator, and normalized to real
     views once.
   - **Inheritance and propagation:** live `BindingContext`, styles, themes, enabling and `Window`, with no pull.
   - **No native peers;** the inertness counters stay 0.
   - **Every direct primitive** as a leaf.
   - **Every H2 lifecycle case** leaves nothing retired in a logical list or enumeration, reachable by
     propagation, or uncollected.
9. **Plain MAUI's semantics (J1–J3, K1, K2).** Through Reactor's real factories, on all four devices:
   - **The style matrix.** Both registries equal plain MAUI in all 23 cases for all five kinds.
   - **Shields.** No app style, setter or behavior reaches a bridge or a `DirectViewHost`, from construction on,
     including through every §2.1.13 mutation of the published shield or the reserved key.
   - **First direct child.** It disturbs no sibling.
   - **Input transparency.** Every c1–c7 case equals plain MAUI's native hit test.
10. **Shipping (review K5).** A separate gate, run on the packed artifacts rather than project references:
    - **A NuGet-only consumer.** A fresh app that references only the packed `Microsoft.UI.Reactor.Maui` from a
      local feed builds and runs on every target: `net11.0` headless (the unit-test path), Android, iOS, Mac
      Catalyst, and Windows where it is built.
    - **Ordinary C# and compiled XAML.** One consumer is plain C#. The other has compiled-XAML pages that host
      Reactor views under app-level implicit `Layout`, `Grid` and `StyleClass` styles, and both pass the style
      matrix's representative cases.
    - **Trimmed and AOT publish.** Android trimmed; iOS and Mac Catalyst with NativeAOT. Each exercises the
      direct registry's factories, bridges, the shield lookups, the handlers and implicit-style resolution, and
      shows no new trim or AOT warnings.
    - **Custom stock-type handlers.** An app's `AddHandler<Grid, …>` and mapper appends apply to direct-registry
      layouts, and never to a bridge (inertness counters 0).
    - **Hot Reload.** A session that edits a component inside a mixed layout keeps bridges unique and
      memberships consistent. `ReactorHotReloadCopier` sees no type whose full name collides with another (no
      shadow types exist).

Then: full device suites on all four devices with the look fixtures; the Release build of `Reactor.Maui.slnx`
with no warnings; the mutants above; spec 902's rows (the theme value ✅, styling direct views ✅, fonts ✅ for
registration and rendering); README caveats (the reported MAUI divergences, XAML styles on direct views,
Android defaults' limits).

### 2.15 Decisions to review

1. **`AppThemeValue<T>`** (D1), MAUI-side; WinUI's `ThemeRef` is a different abstraction.
2. **Literal always wins**, independent storage (D2), as in WinUI.
3. **Descriptors** (`LookProperty`) key bindings, styles and the look patch (D3); `.Themed` takes a
   descriptor; handlers' look writes go through them.
4. **The look patch** never runs `Update`; declared, applied and native are distinct (D4); invalidation is
   narrowed to size-affecting properties (E7).
5. **The authority is the last announced theme** (D5, E9), with a documented boundary after a suppressed
   nested set (no choice agrees with everything, §2.1.7) and a generation-checked, settled divergence report.
6. **One transaction per tree**, deferred and settling passes (D5); **each root patched on its own
   dispatcher**, synchronously when that is the announcing thread (E10); **an atomic `(theme, generation)`
   snapshot**, notifications that only wake, and generations that never regress (F3).
7. **Eligibility from the union** of normal and Disabled variants and all theme branches (D6, E5); a later
   capability change replaces the host with **a fresh node** at the same slot from the same declared
   instance, with the consequences of declaring it, in both directions (F4, G2).
8. **MAUI's Disabled precedence and inheritance** (D7); **own and effective enabled** computed apart (E4);
   **enabling bridged by MAUI's own inheritance** (F2, G3): Reactor never writes an inherited value on a
   Controls view's manual layer; one bridge per direct view carries a direct layout's state to its Controls
   children and a Controls layout's state (XAML, app writes) to its direct children (G3, H1).
9. **The direct registry gets inherited `IsEnabled`**, fixing §2.1.3's defect in 4d-1.
10. **The common-look census and the inventory in 4d-1** (D8); **spacing presence** by a private bit behind the
    existing `double` (E3): no binary or source break; an internal clear for style merging (F5).
11. **Style scopes**: per-type fall-through, resolved per scope, **membership separate from the theme set**
    (D9, E6).
12. **Font evidence** with MAUI's alias normalization, never a sentinel; "suspected" on Android (D10, E8).
13. **Android defaults**: a native resolver, on by default, startup-only opt-out, gated on `IsSet` ownership,
    whole state lists out-of-band, references by MAUI's recipes on the target's context, re-applied after
    MAUI's clears by a hook gated on live ownership and resolving the current generation at each
    invocation (D11, E1, E2, F1).
14. **Reports**, once each: XAML styles ignored by direct views, theme divergence, font evidence, traits, an
    `IsEnabled` in a Disabled variant.
15. **One bridge topology** (G1, G4, H1, H2, M1, J3, K1): one logical-only bridge per direct view that needs
    one, leaves included.
    - **The bridge** is a `Layout` (MAUI's input cascade needs a container) and is shielded from app styles.
    - **Placement:** slot-aligned in a Controls parent under either `Layout.Insert` semantics, or reserved under
      its direct parent's bridge.
    - **Enumeration and propagation:** a stock layout enumerates the bridge, which enumerates its view's
      children; MAUI's own push reaches it.
    - **Lifecycle:** defined (rule 7).
    - **Insertion:** MAUI's `Layout.Insert` works without detaching any sibling.
    - **Rejected:**
      - re-adding the suffix: it detaches siblings, losing focus, selection and keyboard, and is O(n);
      - Controls wrappers: 60–90% slower mounts on Apple's platforms, placement moves to the wrapper, and the
        wrapper's visual parent is again its logical parent;
      - round 4's separate stand-ins and adapters: bookkeeping in the visual tree, direct views missing from it,
        Controls children reachable twice.

    Upstream: [dotnet/maui#40758](https://github.com/dotnet/maui/issues/40758).
16. **Representation, not projection** (K1, L2, superseding round 6's visual-parent boundary). Represented
    direct views appear to generic managed tools as their bridges. The trade isn't monotonic:
    - **Gains:** every node's visual parent is its enumerator, so the upward hop is gone.
    - **Losses:**
      - a `DirectViewHost`'s direct root, which the host's override exposes today, becomes a bridge: a regression
        for that case;
      - a represented direct view has two managed identities;
      - hit-test helpers omit it.
    - **Native automation** (Appium, UI Automation, XCUITest) is unaffected.
    - **Normalization is opt-in:** `ReactorVisualTree.Resolve` (new public API, contract in §2.11.1 rule 13)
      normalizes identity only. The bridge mirrors the view's `AutomationId`.
17. **Stock layout types on both registries** (K1): every type-based style contract holds by construction (22
    of 23 cases).
    - **(c′), the shadow full name:** retired to a characterization experiment. Five matrix failures (non-derived
      `StyleClass`, reverse `BasedOn`), a key collision for `GetType()` styles, and an unvalidated packaging and
      tooling story.
    - **(1), aliasing:** characterized and rejected. R1 and R3 differ for an app holding the layout through
      `.Ref`; it costs two trackers and a merged dictionary per layout; and `.Set` can bypass its class path.
    - **(a), stock projection:** MAUI projects logical children, not views.
    - **A plain subclass** loses 17 of 23 cases.
    - **No supported MAUI mechanism** keeps a subclass's style identity.
18. **No projection capability to acquire** (J2): both registries create stock layouts; a first direct child is an
    insertion plus a bridge placement and never replaces its parent.
19. **Input transparency matched** (J3): the bridge is a container that MAUI's own propagation reaches. Direct
    views' transparency is computed (their own value, the direct parent's, or the bridge's coerced value) and
    written like enabling. This fixes today's anchoring, which never cascades into direct layouts or to direct
    views.
20. **Style shields in two layers, with separate owners** for Reactor's own nodes (J1, J3, K2, K4, L1):
    - **The constructor shield.** An `Application.Resources` entry under a reserved, documented key. Reactor
      owns it and validates it before every construction (reference and contents). Policy: replace and report.
      It exists because MAUI applies app-level styles inside the base constructor.
    - **The node shield.** A private empty `Style` per node, in the node's own dictionary, never published.
      Mutating the published shield can't reach a live node.

    MAUI's coercion makes locals insufficient. `DirectViewHost` stops taking derived `Grid` and `Layout` styles.
21. **Bridges are inert and fail fast** (K4): a handler or a layout-manager call throws and is counted; the gate
    holds both at 0.
22. **A shipping gate** (K5): NuGet-only consumers on every target including headless `net11.0`, C# and
    compiled XAML, trimmed and AOT publish, custom stock-type handlers, and Hot Reload.

### 2.16 Open questions

- A subtree theme override, like WinUI's `.RequestedTheme(...)`.
- An opt-in fallback to Controls for direct views under XAML implicit styles.
- Theme values and styles in rich-text runs (a label's `Inlines`).
- Styles for pages and Shell (theme values are supported, styles aren't).
- Whether the Disabled variant should also cover other system states once 4e brings pointer and focus.
- Font family evidence below Android 14.
- The presence bit for the excluded non-nullable properties (item spacings, `HideSingle`, …).
- Mac Catalyst's platform-started theme change and forced-theme behavior (uncharacterized, §2.1).
- A window on a thread other than the main thread (Windows, 4g) is designed (§2.6 rule 6) but untested here.
- Whether a represented direct view's two managed identities (§2.11.1 rule 12) matter to the user's tools
  enough to revisit (1). §2.1.12 measured (1)'s costs; the choice is the user's.
- Whether MAUI would accept an extension point that lets a layout enumerate non-`Element` views, which would
  remove the representation trade-off; not proposed upstream without approval.
- A `CascadeInputTransparent` modifier for direct layouts (today always MAUI's default, true).
- `ReactorScrollView` (spec 904 §2.6.1) is a subclass and fails the same class-style and `BasedOn` cases
  (§2.1.12); unchanged in 4d-1, listed for a later phase.
- The bridge's mirrored `AutomationId`: whether any tool treats a duplicate managed `AutomationId` as an error
  (none of MAUI's own helpers do).
- Accessibility focus across an insertion isn't measured directly (no automated screen reader); S2 performs no
  native removal or detach on siblings, which is the path that clears it (§2.1.9).
- MAUI issues (one filed; the rest are listed here only, and filing them waits for approval):
  - a `UserAppTheme` set during a theme change is suppressed and leaves MAUI inconsistent, with split
    bindings (§2.1.1, §2.1.7);
  - iOS applies a stale platform theme when returning to Unspecified after the system changed while forced
    (§2.1.2);
  - Android keeps inflation-time defaults and restores them from a cache after a theme change (§2.1.4,
    §2.1.6);
  - an implicit style removed from any element's resources (not only `Application.Resources`) stays applied,
    because `ResourceDictionary.Remove` raises no change (§2.1.11, §2.1.12);
  - a coerced property's local value (`IsEnabled`, `InputTransparent`) loses to an implicit style that attaches
    after it, because the coerce callback caches a losing setter's value and the next propagation writes it
    back at `FromHandler` specificity (§2.1.11);
  - filed: [dotnet/maui#40758](https://github.com/dotnet/maui/issues/40758), `Layout.Insert` passes the view
    index to `InsertLogicalChild`, throwing or misordering when non-`Element` children precede it (§2.1.8);
  - iOS ignores `Bold` and `Italic` on a single-face registered family silently.

### 2.17 Out of scope

- `ResourceDictionary`, `StaticResource`, `DynamicResource` (spec 902: ⛔); `StyleClass` and CSS.
- Visual states other than `Disabled`; triggers.
- Dynamic Type and font auto-scaling.
- Windows (4g).

### 2.18 As built

4d-1 was implemented on `maui/phase-04d-look` after the round-9 approval (`86367694`), in the order of the
orchestrator's twelve steps. WinUI is unchanged: nothing under `src/Reactor` or `src/Reactor.Core` changed, and no
type moved to the shared core.

#### 2.18.1 Commits

| Step | Commit | What |
|---|---|---|
| 1 | `1af966ca` | The bridge topology, style shields (constructor and node), `ReactorVisualTree`, the `Layout.Insert` probe (§2.11.1) |
| 2–3 | `a5960b80`, `0b3a10f7` | `LookProperty` descriptors, literal-wins storage, `AppThemeValue`, the look patch, the theme authority, transactions, the atomic snapshot and per-root dispatch |
| 4 | `a56a1697`, `b010d3ec` | `ElementStyles`, `WithStyles` scopes, restyling without rendering |
| 5 | `f8e73e58` | Own and effective enabling, `Disabled` variants, input transparency |
| 6 | `8dc344e3`, `0b31520f` | The eligibility envelope, routing, replacement with a fresh node |
| 7 | `6a4c2552` | Android's theme-derived defaults and the repair hook |
| 8 | `3f620b04`, `7c8d4e95` | Font evidence and diagnostics |
| 9 | `ffc1dd88` | The layout spacings' presence bits |
| 10 | `d9448b57`, `2fe0544b` | The full styleable inventory and the common-look census |
| — | `ae61d146`, `05a4ba33`, `6afac79c` | The look device fixtures and what they found (below) |
| 11 | `2cfa811d`, `037a3320`, `1e4616b9`, `6811a39e`, `79d7783c`, `b9fbd998` | The benchmark legs; the single-copy projection; the Mac attach-state finding; the unstyled-update allocation fixes, boxing, and the unstyled fast path |
| 11 | `50817855`, `7c409da4`, `f829e6d7`, `62601e71`, `63ca2918`, `aafbad2e`, `1714d869`, `f0e20b62`, `f0722d90` | The paired driver and its measurement fixes, rule 1, the look leg's calibration arm and the restated look bounds (§2.14) |
| 11 | `4ac3e0f7`, `39b10886`, `a8e9115e` | Android's resolver: one clock read per pass, no write before a theme change since adoption, no per-view allocation (a direct view's registration is one field) |
| — | `b5c68efe`, `63fc9cdf`, `ae7268f3` | README, CHANGELOG, the README snippets' compiled test; §2.14's text |
| 12 | `9a8f4332` | The shipping gate (§2.18.7) |
| 11 | `d2236a60` | Premise 6 (i) on Android: the resolver's host list compacted in place, one adoption record per generation, the node's look state in a side object (deviation 23) |
| 11 | `72ad441d`, `40cdc90c` | The look leg in a no-GC region (deviation 24), the `lookprobe` diagnostic |
| 11 | `6c774ff2` | The look leg's region started before the settle; the `modeprobe` diagnostic; the paired protocol's no-GC region not adopted (deviation 24) |
| 11 | `4de80b9b` | Premise 6 (ii) on Android: the envelope checks a styled host's states only when one can change its backend (deviation 26) |
| 11 | `723330c2` | The look leg settles again when its region ends during the settle (§2.14) |
| 11 | `008695f2` | Premise 6 (i) on Android: a host's node and direct view 8 B smaller each (deviation 27) |
| 11 | `d33b1ead`, `82f58a47` | An Android launch starts from a stopped app; every paired scenario the fastest of three runs per launch (§2.14) |
| 11 | `e14197d3` | Each paired sample reports Android's resolver writes and the theme generation (a diagnostic) |
| — | `186c8283`, `40cdc90c`, the commit that adds this section | Spec 902's rows, README, CHANGELOG; §2.14's measurement fixes; this section |
| review 10 | `1b5d21ed` | One look patch (`PatchLook`) for the enabling, restyle and theme passes: enabling carried to direct descendants (C1, C2), inputs settled in the pass (C3), a variant's transparency (C4), an exception-safe exit (C5), `ProjectFor` gone (L1) |
| review 10 | `d5241a54` | `ElementStyles` equal by value and keyed by exact type; `.Themed(property, light, dark)`; the variant report per type (A1–A3, S3) |
| review 10 | `8f01de67` | Headless oracles: the style matrix and exact stock types (T1), native child operations (T2), font evidence on both registries (T6), the opt-out's seam (T10); a non-allocating font cache (L4) |
| review 10 | `da50e4db`, `7e98d580`, `acd7bffc` | `LookProperty.Set` once, through the projection's writer (L2, D6); one `SyncList` (L3; its struct-adapter form replaced by a mover after a 4× regression, deviation 32) |
| review 10 | `294d480e` | The benchmark's injection internal (S1); the shipping gate's source mapping (S2) and its cheap half in CI (P1); README and spec 902 (D1–D5) |
| review 10 | `f14e4725` | `paired.py`: the positive control needs power on every reachable metric, the look leg's layout gated, a missing control n/a (T8) |
| review 10 | `800a886e`, `e2077729`, `4fb8b720` | The device fixtures the review found missing or unable to fail (T1, T3–T7, T9); the direct font-evidence defect they found on Android (§2.18.3) |
| review 10 | the commit that updates this section | §2.18's deviations, mutants, suites and re-evaluated gates |
| review 11 | `b8d6c849` | A propagated enabling failure goes to the descendant's boundary (V1, deviation 40) |
| review 11 | `c76a7809` | The look leg's layout after a settle of its own (deviation 41); the `layoutprobe` and `gapprobe` diagnostics; the injected control at 200 µs |
| review 11 | the commit that updates this section | §2.18.6's final verdicts |
| review 11 | `4665214b` | A failure the root already rethrew isn't routed again (V2, deviation 42) |
| review 11 | the V3 commit | Nor one thrown by an `UnhandledException` handler (V3, deviation 42) |

#### 2.18.2 Deviations from §2 (accepted in review)

1. **Theme-pass errors are handled synchronously.** A write that throws inside a theme pass goes to the nearest
   boundary in the same pass (`HandleChildError`), not a posted one; a posted handler let the next announcement
   reach the half-patched host first (mutant T22).
2. **A failed node never survives.** The "later switch" case of §2.13 uses the boundary's replacement tree: the
   node whose write threw is unmounted, so nothing of it receives the next switch.
3. **The divergence probe reads the root view's traits on Apple's platforms.** `UIWindow.TraitCollection` lags the
   announcement by a frame on iOS 26 and Mac Catalyst; the root view controller's view has the announced traits
   in the same frame, so the settled check (§2.6 rule 9) reads it.
4. **The envelope is recomputed at restyle, over both states.** §2.11 decides eligibility at mount and on a new
   declaration; a restyle changes the inputs too, so it is recomputed there and a backend change replaces the host
   at the restyle. Disabling never replaces (the envelope already covers the variant).
5. **`HybridHandler.CanUpdate` is always true.** The engine routes a backend change itself from the envelope (F4);
   the handler's old element-only check would have replaced hosts the envelope keeps.
6. **Controls handlers clear an unset spacing.** An unset layout spacing is cleared on the Controls view (not written
   as 0), so an app's XAML style shows (§2.1.11 case S, mutant P3).
7. **Descriptor writers share the handlers' `Props` helpers,** so a descriptor and its handler can't disagree; the
   census compares them (mutant I2).
8. **A `Page.Padding` theme-value descriptor** was added: pages take theme values (not styles, §2.16).
9. **`IsSet` is not an oracle for "Reactor didn't write".** MAUI's coercion marks `IsEnabled` and
   `InputTransparent` set on parenting in plain MAUI too; the enabling tests use re-enable and app-write oracles.
10. **The mixed-layout benchmark compares the same registry.** Both arms use the direct registry, the all-Controls
    arm declaring its prefix as Controls views, so the comparison isolates the bridges.
11. **The historical characterization fixtures** (§2.1.9–§2.1.12) measure the former anchoring through a
    `FormerAnchoring` shim, since the shipping code no longer has it.
12. **§2.8 rule 4's text** said the bridge pulls MAUI's state; MAUI pushes it through its own propagation, with no
    pull (as rule 6 of §2.11.1 and the gate say). Fixed.
13. **Premise 6 restated** (orchestrator decision, §2.18.6): the styled tree's allocations are bounded structurally
    (one element copy per styled or themed host per render, none for an unstyled one, none when nothing that
    decides it changed) rather than within 10% of the literal tree.
14. **The single-copy projection** fills one private copy per host through the descriptors' init-setter accessors
    (`LookAccessors`, `UnsafeAccessor`; hand-maintained, not generated: `LookInventoryTests` checks every descriptor's
    writer, review D6), verified on CoreCLR and on Mono (Mac Catalyst, iOS, Android). Since review L2 a descriptor's
    `Set` (the tests' and the census's) is a clone written through the same in-place writer.
    A host's `ViewModifiers` copy is counted apart (`Look.ModifierCopies`), also at most one per host per render.
    A direct host under a disabled or transparent parent gets its effective values as assignments, so it takes
    the same single copy.
15. **Three per-host allocations removed** that the paired gate's first run exposed (§2.18.6).
16. **The performance protocol, made concrete** (§2.18.6): launch-only quadruplets, the statistics, the
    cross-validated baseline-vs-baseline control, and a spin-plus-allocation injection; premise 7's power control
    is an in-process heavier arm, since bridges have no projection path to inject into.
17. **An unstyled fast path** (premise 6 (i)): a host with no style entry and no theme binding skips the
    projection's builder, its MAUI `IsEnabled` read and the four-state eligibility check; a node records whether
    its native view is direct; the handler adapter tests for a backend choice once; `AfterApplied` returns at once
    for a Controls host outside any scope. A mutant showed no test checked that a host leaves the theme set when
    its last binding goes; one does (`ThemedHostCount`, a test hook).
18. **Accepted residuals** (review decision): headless, an unchanged host's update costs about 20 ns more than at
    `1a8d88c6` (UpdateOne over 4,000 unchanged hosts: +5% on the Controls registry, +8% on the direct one, after
    the fast path; +40% and +30% before it), and a mount allocated 80 B more per host (the node's new fields),
    24 B in the node since deviation 23, 16 B since deviation 27; with the direct view's, the default benchmark's
    direct mount allocates 4,628 KB headless against 4,503 at `1a8d88c6` (+125 KB over 4,001 hosts, 31 B each;
    §2.18.6 gives the measured residuals).
    The unchanged-host path's first test is a reference comparison (`Update` returns on
    `ReferenceEquals(previous, next) && !node.Dirty`), and the theme pass's first is its generation.
19. **Rule 1 and nine measurement fixes** (§2.14), each fixing a defect a control (or, for the look leg's
    calibration arm, a demonstrated bimodality) showed; one further change considered under the standing
    pre-approval was not adopted (a no-GC region for the paired protocol, deviation 24).
20. **§2.9 rule 4: the hook repairs only after a theme change since adoption** (review decision). Rule 4 said
    every invocation writes the current generation's reference. As built, a registration adopts its handler at
    the first mapping together with the theme generation then current, and the hook writes only when the
    generation has changed since: a fresh platform view inflates with the current theme's defaults, and MAUI
    caches its default list at the first color write (§2.1.4), so until a theme change what MAUI restores is
    already right. MAUI's Controls `Label` re-maps `TextColor` (and its font) with every `Text` change on Android,
    so the unconditional write cost a reference lookup and a native write per text change (the first Android
    paired run's UpdateAll render, +56–61%). The theme pass still repairs every registered host, and a first
    repair after a change (§2.1.8 (a)) and the no-replay rule ((b)) are unchanged. Mutants G1–G3, A5′, D1–D6
    (§2.18.4).
21. **The resolver's registrations cost no per-view allocation.** Controls views keep one static weak table entry
    (with a handler-change delegate shared by all views); a direct view holds its registration in one field
    (`DirectView.Defaults`: the resolver, then, from its handler's first mapping, the adoption record every view
    adopted in that generation shares, deviation 23), and the root keeps its registered hosts in a list with a node
    flag. Headless, a 1,000-row direct mount on a fresh root allocates 64 KB more with the resolver on than off (the
    list's growth; it was 371 KB), the Controls one 566 KB (a table entry, a registration and an event subscription
    per label and button). Android only: elsewhere `AndroidDefaults.Current` is null and nothing registers.
22. **Restated bounds for the look leg and the resolver** (review decision, §2.14): styled-versus-literal render
    ≤ max(10%, 0.5 µs per styled or themed host); the theme switch's projection pass excluding the resolver ≤ 1.2×
    MAUI, the total reported; the resolver ≤ 5 µs cold and ≤ 2 µs warm per registered view.
23. **Premise 6 (i) on Android: three allocations removed** (found by the paired gate's repeated Mount/direct/alloc
    miss, §2.18.6). (a) The root's resolver list was compacted only by a theme pass, so a root that mounted and
    unmounted with no theme change grew it without bound and kept the unmounted nodes (and their views) alive; released
    hosts are now dropped in place once they outnumber the live ones (amortized, no allocation). (b) A direct view's
    adoption allocated a 40 B record per view at its handler's first mapping; the record is now one per resolver and
    generation, the adopted handler is the view's own (`DirectView.Handler`, which MAUI assigns before mapping), and the
    handler-change hook gets the previous handler to tell a swap from a re-announce. (c) The node's 4d-1 fields cost
    64 B per host; the look-only ones (style scope, projection source and entry, theme generation, Disabled-variant
    watch) move to a side object created at their first non-default write, and the flags share one field: 24 B. A
    host only the unstyled path projected keeps no projection source, so a later full projection copies afresh (it
    couldn't reuse the declaration anyway: the full path runs because something differs). Mutants L1, A1′–A4′, N1–N3.
24. **The look leg runs render and layout in a no-GC region** (measurement fix, §2.14; evidence in §2.18.6), started
    before the settle: started just before the timer, the region's own collection left Android's Java bridge work
    running into the timed work of every arm (the Controls UpdateAll render 103 ms instead of 16 ms; a second
    measurement fix). The paired protocol keeps its timing: its Android control misses had no collection inside any
    timed region, so a region had nothing to fix there.
25. **The shipping gate as run** (§2.18.7): builds are Debug (Hot Reload's configuration: Release trims
    `MetadataUpdateHandler` away), publishes Release; the iOS simulator's NativeAOT build goes through the SDK's
    publish switch (`PublishAot` with `_IsPublishing`), since `publish` takes only a device RID; the consumers'
    other packages come from a configurable mirror of nuget.org (this machine reaches nuget.org only through
    one); Windows isn't built here (4g). Hot Reload's edit pass is the one the runtime runs after a delta (the
    assembly's `MetadataUpdateHandler`, invoked as the runtime does), not an IDE session. The pack's own restore, the
    benchmarks' builds and the Release build restore through the same mirror (`RestoreSources`), nuget.org being
    unreachable from this machine; the consumers keep their own configuration (the local feed and the mirror).
26. **The envelope works through a host's states only when one can change its backend** (found by the look leg's
    repeated direct/UpdateAll render miss on Android, §2.18.6). §2.11 computes the envelope from the declaration's
    styled and themed states, and every update of a styled or themed direct-registry host collected, applied and
    checked each of them (light and dark, and the Disabled variant's), about 40% of the direct registry's styled
    overhead headless. A state can decide differently from the declaration only through a property the backend checks
    read: `View.Background`, `Shadow` and `Clip` (`ViewModifiers.NeedsControls`) and `Label`'s `LineBreakMode`,
    `MaxLines`, `TextTransform` and `TextType` (the hybrid handlers' own checks). `LookProperty.DecidesBackend` says
    so, a style entry (normal and variant) and a binding set summarize it, and when nothing a reachable state assigns
    is such a property the envelope is the declaration's check alone. Headless, the direct registry's styled UpdateAll
    overhead fell from 0.79 to about 0.45 ms over 3,000 hosts (in-process A/B). A census keeps the flag equal to what
    the checks read (every look property on each of the 12 types with a backend choice, two sample values each).
    Mutants R1–R6.
27. **A host's node and direct view are 8 B smaller each** (found by the paired gate's repeated Mount/direct/alloc
    miss on Android, §2.18.6). A node links once to its nearest provider or style scope, and `NearestProvider` and
    `NearestScope` walk past the other kind (most trees have neither); a direct view's per-view measure-invalidation
    counter became a static test hook (`DirectView.MeasureInvalidated`). Headless, the default benchmark's direct
    mount fell from 4,691 to 4,628 KB (4,503 at `1a8d88c6`). Mutants Q1–Q5.
28. **Every look pass is one patch** (review 10, C1–C3, C5, L1). The enabling refresh, the restyle and the theme pass
    share `PatchLook`: it captures a direct host's effective enabling and transparency, re-projects, writes inside the
    echo guard through a non-allocating `WriteSuppressed<TState>` (no closure per host per theme switch), and carries a
    changed state to the host's direct descendants, beneath skipped components too. As built before, a themed or
    restyled `IsEnabled`/`InputTransparent` on a direct layout left its direct descendants on the old state. A theme pass
    is a transaction that settles the inputs its writes changed before the generation is checked again (§2.6 rule 3): a
    Controls host the pass disabled kept its normal variant until an unrelated flush. `ExitTransaction` leaves the
    transaction in a `finally`, so a failure no boundary caught (the settle rethrowing through `FailRoot`) can't leave the
    depth at 1 and stop every later pass and settle. `ProjectFor` is gone: `Project` takes a Controls host's disabled
    state read from MAUI, and one `SetThemeEnrolled` replaces three enrolment blocks. Mutants C1m–C5m, L1m.
29. **A Disabled variant's `InputTransparent` is the host's own while it applies** (review 10, C4). The projection set
    the own and effective transparency from the normal values and applied the variant after, so a direct host's
    descendants and its bridge never saw the variant's value. The own values are now taken after the variant, the
    ancestor's cascade still wins (effective = own ∨ input), and they return to the normal value when the variant stops
    applying. Mutants C4m–C4m3.
30. **`ElementStyles` compare by value; a style is for its exact type** (review 10, A1, A2, S3). Two instances are equal
    when they have entries for the same types with equal style and variant records (each value compares by its type's
    `Equals`, as record equality does: a gradient brush built anew is a new value), so styles built inside `Render` restyle nothing (§2.7 rules 3 and 5 now say so), and a
    restyle keeps each unchanged entry, so its members reuse their projections. `Add<T>` keys by the style's runtime type
    and throws for an abstract `T` or a style or variant of a derived type (before, `Add((ViewElement)label)` stored an
    entry no host could find); `Remove<T>` rejects an abstract `T`. The variant's `IsEnabled` report is once per element
    type. Mutants A1m1–A1m4, A2m1–A2m3, S3m.
31. **`.Themed(property, light, dark)`** (review 10, A3): the descriptor fixes the value type, so
    `.Themed(LookProperties.Text.FontSize, 14, 16)` binds doubles. Mutant A3m.
32. **One `LookProperty.Set` and one `SyncList`** (review 10, L2, L3). `Set` (the tests' and the census's) is a clone
    written through the descriptor's in-place writer, the projection's path; the 111 `set` lambdas, the elements'
    `Clear*Spacing` copies and six field accessors are gone (each layout record has one internal `Unset*Spacing` for a
    private copy). `ChildrenStrategy.SyncList` takes an optional stateless `IChildMover` that removes and inserts for a
    layout with bridges, so `SyncLayout` no longer copies the algorithm. Not the struct adapter the review proposed: a
    struct generic over a reference type runs in shared code, whose constrained calls cost a runtime lookup each, and a
    headless A/B (2,000 keyed children reversed 20 times, Release) measured it 4× slower on a direct stack (950 ms
    against 231) and about 30% slower on a Controls one; the mover form is at parity (236/250 ms against 232/232; Controls
    453/458 against 470/464). Mutants L2m1–L2m3, L3m, L3m′, T2m′, T2m″.
33. **Font evidence allocates nothing for a known family** (review 10, L4): its caches are keyed by (font manager,
    family as written), compared trimmed and case-insensitively, and a checked trait is a flag; the decision's closure is
    in a separate method. The look benchmark's styles, literal rows and plain-MAUI tree carry a registered `FontFamily`.
    Mutants L4m1–L4m3.
34. **The benchmark's injection is internal** (review 10, S1): `ReactorRoot.InjectProjectionCost`, called by the
    benchmark through `InternalsVisibleTo`, clamped to 1 ms and 64 KiB per projection with checked arithmetic; no
    `AppContext` key reaches it. Mutants S1m1–S1m3.
35. **The shipping gate maps its sources** (review 10, S2, P1): `Microsoft.UI.Reactor.*` only from the packed feed,
    everything else only from upstream; `maui.yml` runs `run.sh pack` and `run.sh headless` after Pack. A Mac Catalyst
    NativeAOT publish in CI was not added (its CI time is unmeasured; the publish takes minutes locally).
36. **The paired gate's positive control needs power everywhere it can reach** (review 10, T8). `paired.py` required only
    that the injected arm exceed T on one metric; it now requires X > T and X ≥ 3T + s on every render and allocation
    metric outside `UpdateOne`, and lists layout and `UpdateOne` (which a fixed per-projection cost can't reach) as
    unproven power. `--combine` reports a missing positive control (the look leg's) as n/a instead of a pass, and the
    look leg gates its layout with the render's bound. §2.18.6 gives the verdicts that changed.
37. **The style matrix has 23 cases** (review 10, T1): §2.1.12's text said 22; its table lists 23 (I1–I8, C1–C6, E1,
    R1–R3, A1, N1, N2, V1, B1). Headless and on the device fixture, a plain subclass misses the same 17.
38. **The opt-out's start has a platform seam** (review 10, T10): `AndroidDefaults.StartPlatform` (Android's platform,
    none elsewhere), so the headless test shows the opt-out off (no resolver) and on (one, kept by later mounts).
39. **Font evidence decides after the handler's setup** (review 10, found by `Fonts_Evidence [direct]` on Android,
    §2.18.3). §2.10 decides "when a family first reaches a handler"; a decision that needs the platform view now waits for
    the handler change and is posted to the UI thread's dispatcher, so it reads the platform view and its font after
    MAUI created and mapped them (a direct view raises the change when MAUI assigns the handler, before either).
    Mutants F7m, F7m′, F7m2, F7m3.
40. **A propagated write failure goes to the descendant's boundary** (verification of `e1116518`, V1). Deviation 1
    routes a pass's failure to the host it was patching; propagation from a look pass (C1, C2) writes descendants the
    pass never visits, so a throwing descendant unwound to the ancestor's boundary, past its own, and with no boundary
    above tore down the root. `PropagateEnabling` now catches each direct descendant's failure and routes it through
    `child.Root.HandleChildError(child, …)`, so a nested boundary catches it and the descendant's siblings, and the
    rest of the pass, go on. Mutants V1m–V1m3.
41. **The look leg times its layout after a settle of its own** (review 11, measurement fix, §2.14): after the render,
    untimed and in every arm, a collection, a second's wait, a new no-GC region and half a second, then a 100 ms spin.
    On Android the layout's speed had followed whether the render collected (a collection's Java bridge aftermath runs
    on for up to a second), which the collector decides differently per arm, while the native layout work of the two
    arms is identical (`layoutprobe`). Each run takes about 16 minutes longer. The Mac Catalyst, iPhone and iPad look
    runs predate it.
42. **A failure the root already rethrew isn't routed again** (verification of `f03aa294`, V2). With no boundary
    and no `UnhandledException` handler, a propagated write's routing (deviation 40) failed the root and rethrew;
    the theme pass's own catch then routed the same error from the ancestor, which the failure had unmounted, and its
    liveness guard dropped it: the root cleared with nothing thrown. The root now records the error it rethrew until
    its next `Render`, and every routing catch in the look passes lets that error through (an exception filter).
    Mutants V2m–V2m3. The same holds for an error that escapes an `UnhandledException` handler (V3: the handler
    rethrowing the reported error, or throwing its own): it is recorded as it escapes, and `FailRoot`, called again
    by an outer catch (a render's, on the restyle path), lets a recorded error go on instead of reporting it twice.
    Mutants V3m, V3m2.

#### 2.18.3 What the device fixtures found

The §2.13 device rows, on both registries, found six defects the headless tier couldn't, all fixed before the
fixtures passed:
- `UIFont.FontNamesForFamilyName` returns null (not empty) for an unknown family on Apple's platforms, so font
  evidence threw for a missing font.
- The divergence probe read `UIWindow` traits, which lag MAUI's override on the root view controller (deviation 3).
- MAUI's `PropertyMapper` caches what a chained mapper resolved, so the Android repair hook has to be on
  `DirectLabelHandler`'s own mapper first, not only the base one.
- On Android a tap gesture consumed a `Button`'s touches in the input-transparency topology; the fixture forces
  the Controls views with a no-op `.Set` instead. `Stepper`'s Android container isn't disabled natively, so the
  fixture reads MAUI's `IsEnabled` there.
- Android's resolver reset a Controls view's adoption on `HandlerChanged`, but MAUI raises it after the handler's
  first mappings, where the view was adopted, so the theme pass found no adopted handler (`Android_RepairHook` (a)
  and `Android_Defaults [controls]`); a change to the same handler keeps the adoption now.
- A bridge wrote MAUI's default values (`IsEnabled` true, `InputTransparent` false) to itself on every placement,
  allocating a local per bridge; it writes only non-default own values now (found by the benchmark's probe mode).

Review 10's fixtures found one more defect and two behaviors worth stating:
- **Android 14+: a direct view never reported a missing font family** (`Fonts_Evidence [direct]`, T6). MAUI assigns a
  direct view's handler before it creates the platform view and maps the font, and a direct view raises its handler
  change at the assignment (a Controls view raises it after the first mappings), so the evidence found no platform view
  and never decided. The handler change now schedules the decision, which reads the platform view once the setup ends
  (posted to the UI thread's dispatcher; the headless oracle models a handler whose platform view comes later). Fixed in
  `4fb8b720`; the first fix, which still read the platform view at the assignment, failed on the device and is mutant
  F7m′.
- **Android: a replaced direct view stays reachable until the next theme pass** (`Bridges_Lifecycle`). The resolver's
  host list keeps a released node, and with it its view, until a theme pass or an in-place compaction once released
  hosts outnumber live ones (deviation 23's design). The removed Controls child and the retired bridge are collected at
  once; the view after a theme pass, which the fixture now asserts on Android. Not changed here: compacting sooner
  trades the amortized cost premise 6 (i) measured.
- **Android: Reactor disconnects a removed Controls view's handler at once** (its `Unloaded` is synchronous there), so
  MAUI can't map it after unmount and §2.1.8 (c)'s late mapping can't be produced through `UpdateValue`;
  `Android_RepairHook` (c) drives the hook's own guard with the captured handler when MAUI no longer maps the view, and
  runs the real mapping on a mounted view as its positive control.
- `Theme_ForcedTheme` reproduces §2.1.2 through Reactor: on the iPhone, returning to Unspecified after the system went
  light while forced announces a stale Dark, Reactor's view follows it and the divergence is reported once; on Android
  nothing is announced and nothing reported. `Theme_SystemAppearance` shows Reactor's label changing in MAUI's frame both
  ways on the iPhone and Android.

#### 2.18.4 Mutants

Every key oracle was mutation-checked: 123 mutants, all killed, plus 11 earlier ones re-run after the single-copy
projection or deviation 23 moved their code (all killed again); review 10 added 57 more (49 headless, 8 on devices) and
its verifications 8 more (V1–V3), all killed, two only after a test was added. Each was applied to the source, the named tests run, and the
source restored; the list below gives the mutant and the tests that killed it.

| Area | Mutants | Killed by (examples) |
|---|---|---|
| Bridges, shields, `ReactorVisualTree` (step 1) | 10 | `BridgeTests` (no bridge in the slot, MAUI's index trusted under Element-count semantics, a retired bridge keeping its membership or presented view, a bridge accepting a handler); `ShieldTests` (a key-exists check without validation, the node shield being the published object, no constructor shield, report without replace) |
| Theme values, the look patch, authority, transactions (steps 2–3) | 22 | `ThemeTests`: last call wins, always light, patch every property, mark applied before settling, nested passes, no liveness check, a live list, every root synchronously, a strong or kept subscription, a pass per wake-up, divergence at the event or without its generation, invalidation on every or no write, `Live` returning the applied element, re-render on the event, reading `RequestedTheme`, the first binding kept, patching through `Update`, a posted failure |
| Styles and scopes (step 4) | 10 | `StyleTests`: inner hides outer, restyle only themed hosts or on every render, style over the declared literal, cells not continuing the scope, an omitted property, `IsEnabled` applied from a variant, the XAML gap reported per view or never, inner scopes not restyled on an outer change |
| Enabling, variants, input transparency (step 5) | 14 | `EnablingTests`: direct views written their own value, no propagation beneath skipped components, the inherited state written on a Controls child's manual layer, a bridge without enabling, direct descendants from Reactor state only, outside changes ignored, Reactor's own bridge writes fed back, a Controls variant from Reactor state only, literal over variant, a styled `IsEnabled` ignored, the normal style while disabled, transparency written own-only, the cascade flag ignored, a bridge without transparency |
| Eligibility and replacement (step 6) | 7 | `EligibilityTests`: the current theme or state only, a silent patch, an ordinary update keeping the backend, reviving the old node, losing the slot, the projection as `Live` |
| Android defaults (step 7) | 9 | `AndroidDefaultsTests` (stub platform): ignoring `IsSet`, gating on "previously repaired", replaying a retained list, keeping unmounted views, no handler check, one snapshot per generation, a dynamic opt-out, no theme-pass repair, direct ownership ignoring the applied value |
| Font evidence (step 8) | 6 | `FontEvidenceTests`: raw names, native lookup first, a report per size, never reporting traits, reporting below Android 14, no weight-suffix candidates |
| Spacing presence (step 9) | 4 | `SpacingTests`: the bit not set by init, not copied by `with`, an unset spacing writing MAUI's default, presence read from the value |
| Inventory and census (step 10) | 4 | `LookInventoryTests`: an omitted descriptor, a writer differing from its handler's, a descriptor writing the wrong property, a setter dropping its value |
| Premise 6 (ii) | 6 | `ProjectionCopyTests`: a copy per value, the eligibility check's copy not continued, no reuse, effective enabling copied into every direct host, a style value or a binding boxed per projection |
| Premise 6 (i) | 2 | the unstyled fast path ignoring a direct host's inherited state (6 `EnablingTests`), or keeping a stale theme enrolment (`AHostWhoseBindingGoes_LeavesTheThemeSet`) |
| Premise 6 (i) on Android: the resolver (deviations 20, 21) | 10 | `AndroidDefaultsTests`: no generation skip, the hook never repairing, the adoption refreshed at every mapping, no handler identity check; for direct views, a handler swap keeping the old adoption, a detach not unregistering, an unmount not unregistering, a refreshed adoption, another handler's mapping repairing, the theme pass's compaction dropping live hosts |
| Premise 6 (i) on Android: the node's context link, the view's hook (deviation 27) | 5 | `StyleTests` (interleaved providers and scopes), the suite at large, `ThemeTests`: either walk stopping at the other kind, the link ignoring scopes or providers, the hook never called |
| Premise 6 (ii) on Android: the envelope's states (deviation 26) | 6 | `EligibilityTests`, `LookInventoryTests`: the flag always false or always true, a variant or a binding set ignored, a property unflagged, `\|\|` for `&&` |
| Premise 6 (i) on Android: the unstyled mount (deviation 23) | 8 | `AndroidDefaultsTests`: no in-place compaction, an adoption record per view, no current-handler check, a swap keeping the adoption, a re-announced handler resetting it; `ProjectionCopyTests`: the unstyled path writing its projection source, a default write creating the look state, an unset own `IsEnabled` read as its value bit |
| Review 10: the look passes (C1–C5, L1) | 8 | `EnablingTests`, `ThemeTests`: a theme pass or restyle without propagation, a pass without its settle, a variant's transparency not own, the effective transparency not recomputed, a variant over the ancestor's cascade, an exit without `finally`, a Controls refresh ignoring MAUI's state |
| Review 10: styles and the API (A1–A3, S3) | 9 | `StyleTests`, `ThemeTests`: styles by reference, an equal entry not kept, equality ignoring the variant or the style, an abstract or mismatched type accepted (three), the report per entry, the overload's themes swapped |
| Review 10: headless oracles (T1, T2, T6, T10, L2–L4, F7) | 24 | `LayoutStyleMatrixTests` (a Grid, FlexLayout or AbsoluteLayout subclass), `BridgeTests` (direct or Controls siblings re-added, before and after L3), `FontEvidenceTests` (the direct branch, a connected direct view, a normalized or case-sensitive key, the trait flags, a decision before the mappings, the seam), `AndroidDefaultsTests` (the opt-out ignored, a resolver per mount, never started), `LookInventoryTests` and `SpacingTests` (`Set` dropping a value, the presence bit kept), the adapter bypassing the bridge |
| Review 10: the benchmark and its gate (S1, T8) | 8 | `ProjectionCopyTests` (an unclamped injection, two ways; no allocation); `test_paired.py` (one metric enough, layout reachable, a missing control a pass, the look layout ungated, adequacy ignored) |
| Review 10: device fixtures | 8 | see the list below |
| Review 10's verification: propagation failures (V1) | 3 | `EnablingTests`: a descendant's failure routed from the host, not caught, or swallowed |
| Review 11's verification: a rethrown failure (V2) | 3 | `EnablingTests`: the rethrown error not recorded, the theme pass's catch unfiltered, the record kept past a render |
| Review 11's verification: a handler that throws (V3) | 2 | `EnablingTests`: the escaping error not recorded, `FailRoot` failing the root again with it |

Seven mutants survived a first run, each exposing a test that couldn't fail; the test was fixed and the mutant then
killed: T3 (primary writes were counted through `PropertyChanged`, which hides equal-value writes), S10 (the inner
instance changed in the same render), V2 (the test's `Ref<VerticalStackLayout>` forced Controls by itself), A3 (the
first mutant never populated its list), F6 (an unknown family is silent at API 30), I2 (uniform sample radii), U2 (no test checked that a host leaves the theme set). C4's
first form was equivalent (an empty state never copies) and was replaced. The full list, with every killing test:
**Step 1 (bridges, shields, ReactorVisualTree) — all killed.**

- no bridge in the slot → 9 BridgeTests
- trust MAUI's index under Element-count → MixedLayouts(elementCount), AFirstDirectChild(elementCount)
- a direct view's parent is its direct layout → Representation
- retire keeps the logical membership → Lifecycle, RetiredBridges_AreCollectable, ADirectLayoutLosing…, MixedLayouts×2
- retire keeps the presented view → Lifecycle (Resolve of a retired bridge)
- a bridge accepts a handler → ABridgeRefusesAHandler
- key-exists check (no validation) → ShieldTests S1, S2, S4, S5, AReportIsMadeOnce
- node shield is the published object → S1, S2, NodeShields_ArePrivate
- no constructor shield → 8 ShieldTests
- report without replacing → S1, S2, S4, S5

**Steps 2–3 (theme values, look patch, authority, transactions) — all killed.**

- T1 last call wins (no literal check) → LiteralWins, AWithAssignment
- T2 always light → Projection_AtMount(Dark)
- T3 patch every look property → LiteralWins (after counting primary writes at the writer; PropertyChanged hid equal-value writes — the first run let it survive)
- T4 mark applied before settling → ASwitchInsideThePass, ASnapshot
- T5 nested pass (ignore transaction) → AChangeDuringTheFirstMount
- T6 no liveness check → ACellRecycledDuringAFlip, AThrowingWrite
- T7 live list → ACellRecycledDuringAFlip ×2
- T8 every root synchronously → ABackgroundAnnouncement, ARootOnAnotherDispatcher
- T9 unmount keeps subscription → Unmount_Unsubscribes
- T10 strong subscription → ARootNotUnmounted_IsStillCollectable
- T11 every wake-up runs a pass → AWakeUpForANewerGeneration
- T12 divergence reported at the event → TheDivergenceDiagnostic
- T13 divergence ignores the generation → TheDivergenceDiagnostic
- T14 invalidate on every look write / T15 never invalidate → AThemedFontSize
- T16 Live returns applied → Live_IsTheDeclaration
- T17 re-render on the event → ASwitch_RewritesThemedViews
- T18 read RequestedTheme → TheAuthority
- T19 first binding kept → OneBindingPerProperty
- T20 patch through Update → TheLookPatch
- T21 applied not updated by the patch → Live_IsTheDeclaration
- T22 failure handled later (posted) → AThrowingWrite

**Step 4 (ElementStyles, scopes, restyle) — all killed.**

- S1 inner hides outer → Scopes_FallThroughPerType ×2
- S2 restyle only theme-enrolled hosts → Restyling_ReachesEveryMember ×2
- S3 restyle on every render → Restyling_ReachesEveryMember ×2
- S4 style over declared literal → AStyle_FillsUnset ×2, ALiteralOverAThemedStyleSetter
- S5 cells don't continue the scope → ACell_UsesTheListsScope
- S6 omit Opacity → AStyle_FillsUnset ×2
- S7 apply IsEnabled in a variant → ADisabledVariantSettingIsEnabled
- S8 XAML gap per view / S9 never → TheXamlGap
- S10 inner scopes not restyled on an outer change → Scopes_FallThroughPerType ×2 (survived the first run: the inner instance changed in the same render, re-resolving it; the test now keeps it)

**Step 5 (enabling, Disabled variants, input transparency) — all killed.**

- E1 direct views written their own value → DirectToDirect, InputTransparency
- E2 no propagation beneath skipped components → DirectToDirect
- E3 write the inherited state on Controls children and clear it → TheAppsCoincidentWrite(direct)
- E4 bridge carries no enabling (anchor by Parent only) → DirectToControls
- E5 direct descendants from Reactor state only → AnXamlDisabledControlsLayout, AControlsLayout_IsTheDirectChildrensInput
- E7 ignore outside changes → AControlsLayout_IsTheDirectChildrensInput, AControlsLayoutsTransparency
- E8 react to own bridge writes → AControlsLayout_IsTheDirectChildrensInput (notification counter; the refresh counter missed it because an unchanged projection returns early)
- E9 Controls variant from Reactor state only → MauisOwnEnabling
- E10 literal over variant → TheVariant ×2
- E11 ignore styled IsEnabled → TheVariant(direct)
- E12 resolve the normal style while disabled → TheVariant ×2, ThemesWhileDisabled
- E13 transparency written own only → InputTransparency, AControlsLayoutsTransparency
- E14 cascade flag ignored → AControlsLayoutsTransparency
- E15 bridge carries no transparency → InputTransparency
- (not run) "read the bridge's own value as input": an equivalent mutant here, since the bridge's local is the own value only (no input feeds back into it), so its coerced value equals own AND the container's.
- Finding: IsSet(IsEnabled/InputTransparent) is no oracle for "Reactor didn't write": MAUI's coercion marks the value set on parenting in plain MAUI too. Re-enable and app-write oracles used instead.

**Step 6 (eligibility envelope, routing, replacement) — all killed.**

- V1 decide on the current theme → ABindingNeedingControlsInOneTheme(dark), ADeclarationGaining
- V2 decide on the current state (no variant in the envelope) → ADisabledVariantNeedingControls (survived the first run: the test's `Ref<VerticalStackLayout>` forced Controls by itself; the ref is now `IView`)
- V3 patch silently → ALateCapability, Routing
- V4 ordinary Update keeps the backend → ADeclarationGaining
- V5 revive the old node → AReplacedHost, AReportQueued
- V6 lose the slot → ALateCapability, Routing
- V7 the projection as Live → Routing

**Step 7 (Android defaults, repair hook; stub platform) — all killed.**

- A1 repair every unset-in-Reactor property (ignore IsSet) → AControlsViewWithAnyMauiSource, AReactorOverrideCleared, AFirstRepair, NoRetainedList
- A2 gate on "previously repaired" → AFirstRepair
- A3 replay the retained list → NoRetainedList (the first version of the mutant never populated its list: a no-op, rewritten)
- A4 keep unmounted views → AnUnmountedView
- A5 no handler check → AnUnmountedView
- A6 one snapshot per generation (not per context) → Snapshots_
- A7 read the opt-out dynamically → TheOptOut
- A8 no theme-pass repair → AViewWithNoSource ×2
- A9 direct ownership ignores the applied value → ADirectViewWithAValue

**Step 8 (font evidence; stub platform) — all killed.**

- F1 compare raw names → AliasesAndWeightSuffixes
- F2 native lookup before the registrar → ARegisteredAlias
- F3 report per size → Sizes_
- F4 never report traits → Sizes_
- F5 report below Android 14 → Missing_
- F6 no weight-suffix candidates → AliasesAndWeightSuffixes (survived at API 30, where an unknown family is silent anyway; the test now runs the aliases at API 34 with connected views)

**Step 9 (spacing presence) — all killed.**

- P1 presence bit not set by init (value != 0) → Presence_, AStyleFillsOnlyAnUnsetSpacing ×2
- P2 presence not copied by `with` (a copy constructor that drops the bit) → Presence_
- P3 an unset spacing writes MAUI's default (overriding the app's XAML style) → AnUnsetSpacing_ShowsTheAppsXamlStyle
- P4 the descriptor reads presence from the value → AStyleFillsOnlyAnUnsetSpacing ×2

**Step 10 (inventory, census, writer parity) — all killed.**

- I1 omit a per-control descriptor (Entry.PlaceholderColor) → EveryProperty_IsClassified
- I2 a writer that differs from the handler's (border corner radius from one corner) → EveryDescriptorsControlsWriter (survived with uniform sample radii; samples are now non-uniform)
- I3 a descriptor writing the wrong property (Slider thumb → max track) → EveryDescriptorsControlsWriter
- I4 a descriptor setter that drops the value (Opacity, the fieldwise merge) → the fill-unset census, ACommonLookProperty ×2

**Premise 6 (ii): the single-copy projection — all killed.**

- C1 a copy per value written → AStyledThemedHost ×2
- C2 the eligibility check not continued by the projection (a second copy on the direct registry's mount) → AStyledThemedHost(direct)
- C3 no reuse of an unchanged projection → AnUnchangedProjection ×2
- C4 effective enabling written into every direct host (a copy for unstyled hosts) → AStyledThemedHost(direct) (a first C4, "copy even when nothing applies", was equivalent: an empty state never creates the copy)

**Re-verified against the single-copy projection (the mutants above whose code moved).**

- T1′ binding over the declared literal → LiteralWins, AWithAssignment
- S4′ style over the declared literal → AStyle_FillsUnset ×2, ALiteralOverAThemedStyleSetter
- E10′ literal over the variant → TheVariant ×2
- E12′ the normal style while disabled → TheVariant ×2, ThemesWhileDisabled
- T16′ Live returns the applied element → Live_IsTheDeclaration
- V1′ eligibility on the current theme → ABindingNeedingControls, ADeclarationGaining
- V2′ eligibility without the variant → ADisabledVariantNeedingControls
- E11′ ignore a styled IsEnabled → TheVariant(direct)
- N1 the bridge doesn't notify its node (after the delegate became an owner reference) → AControlsLayout_IsTheDirectChildrensInput_ChangedOutsideReactorBothWays, AControlsLayoutsTransparency_ChangedOutsideReactor

**Premise 6 (ii): no allocation beyond the copy — all killed.**

- B1 a style value boxed per projection (Get on the style each time) → CollectingAStyledThemedHostsValues_AllocatesNothing
- B2 a binding resolved per projection (IAppThemeValue.For each time) → CollectingAStyledThemedHostsValues_AllocatesNothing

**Premise 6 (i): the unstyled fast path — all killed.**

- U1 the fast path ignores a direct host's inherited state → 6 EnablingTests/InputTransparencyTests (AnXamlDisabledControlsLayout, DirectToDirect, ARestoreUnderADisabledParent, InputTransparency_Cascades, AControlsLayout_IsTheDirectChildrensInput, AControlsLayoutsTransparency)
- U2 the fast path keeps a stale theme enrolment → AHostWhoseBindingGoes_LeavesTheThemeSet ×2 (survived the first run: no test checked that a host leaves the theme set; one does now)

**Premise 6 (i) on Android: the resolver's hook at an unchanged generation (deviation 20) — all killed.**

- G1 no generation skip (a write at every mapping) → ADirectViewWithAValue, Snapshots_, AViewWithNoSource ×2
- G2 the hook never repairs → 7 AndroidDefaultsTests (AFirstRepair, AnUnmountedView, AControlsViewWithAnyMauiSource, NoRetainedList, AReactorOverrideCleared, AViewWithNoSource ×2)
- G3 the adoption generation refreshed at every mapping → the same 7
- A5′ no handler identity check (after the weak reference became a plain one) → AnUnmountedView_OrAnotherHandler

**The direct view's one-field registration (deviation 21) — all killed.**

- D1 a handler swap keeps the old adoption → ADirectView_AdoptsAReplacedHandler_AndAHandlerDetachEndsItsRegistration
- D2 a handler detach doesn't unregister → the same
- D3 an unmount doesn't unregister (the node flag's path) → AnUnmountedView_OrAnotherHandler(direct)
- D4 the adoption refreshed at every mapping → AnUnmountedView(direct), AViewWithNoSource(direct)
- D5 another handler's mapping repairs → AnUnmountedView(direct)
- D6 the theme pass's compaction drops live hosts → Snapshots_AreKeyedByContext_AndDroppedByANewGeneration

**Premise 6 (i) on Android: the unstyled mount (deviation 23) — all killed.**

- L1 no in-place compaction of the resolver list → ARootRemountingWithNoThemeChange_KeepsItsHostListBounded ×2
- A1′ an adoption record per view → ADirectViewsAdoption_AllocatesNothingPerView
- A2′ no current-handler check (another handler's mapping repairs) → AnUnmountedView_OrAnotherHandler(direct)
- A3′ a handler swap keeps the adoption's generation → ADirectView_AdoptsAReplacedHandler_AndAHandlerDetachEndsItsRegistration (extended: a handler replaced after a change writes nothing at its first mappings)
- A4′ the same handler announced again resets the adoption → the same test (extended: a re-announce before a later repair)
- N1 the unstyled path writes its projection source (a side object per host) → AnUnstyledHostsNode_CarriesNoLookState ×2
- N2 a default write creates the look state → AnUnstyledHostsNode_CarriesNoLookState ×2
- N3 an unset own `IsEnabled` read as its value bit → AnUnchangedProjection_IsReused_WithNoCopy(controls), AStyledThemedHost_IsCopiedAtMostOncePerRender(controls)
- re-verified: D4′ the adoption refreshed at every mapping → AnUnmountedView_OrAnotherHandler(direct), ADirectView_AdoptsAReplacedHandler…, AViewWithNoSource(direct); D6′ the theme pass's compaction dropping live hosts → Snapshots_AreKeyedByContext_AndDroppedByANewGeneration

**Review 10 (the PR review of `d018944c`) — all killed; two survived a first run.** Each new oracle was red before its
fix (or, for a test-only finding, let the named mutant survive before it existed).

- C1m the theme pass patches without propagating → AThemePass_FlippingADirectHostsEnabling, …Transparency
- C2m the restyle patches without propagating → ARestyle_FlippingADirectHostsEnabling_ReachesItsDescendants_BeneathASkippedComponent
- C3m the theme pass doesn't settle its inputs → AThemePass_DisablingAControlsLayout_SettlesItsChildsVariantInThePass
- C4m the variant's transparency not the host's own / C4m2 the effective transparency not recomputed / C4m3 the variant over the ancestor's cascade → ADisabledVariantsInputTransparency ×2 (each)
- C5m `ExitTransaction` without `finally` → AThrowingSettle_LeavesNoTransactionOpen_SoALaterSwitchStillRuns
- L1m a Controls refresh projecting from Reactor's estimate, not MAUI's state → AControlsVariant_FollowsMauisState_WhereReactorsEstimateDiffers (survived the first run: the estimate equals MAUI's state unless a command disables a declared-enabled button; the test was added)
- A1m1 a scope compares styles by reference → StylesBuiltInsideRender_AreEqualByValue_AndRestyleNothing ×2
- A1m2 an equal entry not kept → ARestyle_KeepsEveryUnchangedEntry_SoOnlyTheChangedTypesMembersAreReProjected
- A1m3 equality ignoring the variant / A1m4 ignoring the style → StylesBuiltInsideRender ×2 (A1m4 also Scopes_FallThroughPerType ×2, TheVariant ×2)
- A2m1 an abstract type accepted / A2m2 the style's runtime type unchecked / A2m3 the variant's → Add_KeysByTheStylesExactType_AndRejectsAnAbstractOrMismatchedType
- S3m the report keyed by the entry → ADisabledVariantSettingIsEnabled_IsReportedOncePerElementType_NotPerStyles
- A3m the overload's themes swapped → Themed_TakesTheTwoValues_WithTheDescriptorsValueType ×2
- T1m a Grid, FlexLayout or AbsoluteLayout subclass from `LayoutHandler.Create` (each survived all 1,617 tests before) → EachLayoutElement_MountsTheExactStockType ×2, TheStyleMatrix_ReadsAsAStockLayout ×2 (each kind)
- T2m `SyncLayout` re-adding every direct sibling (survived before) → NativeOperations_NInsertsAreNAdds_AKeyedMoveIsOneRemoveAndOneAdd_UnaffectedSiblingsSeeNone ×2; T2m2 re-adding Controls siblings → the same, AFirstDirectChild ×2, MixedLayouts ×2; T2m′ and T2m″ the first again in the shared loop, after L3 and after its rework (deviation 32) → the same ×2
- T6m the direct branch of the handler wait removed → Missing_ (direct), Sizes_ (direct)
- T6m2 a connected direct view not read at once → AFamilyReachingAConnectedView_IsDecidedAtOnce(direct) (survived the first run: no test checked a family reaching a connected view; one does)
- F7m a direct view decided at its handler assignment / F7m′ its platform view read there and the decision deferred (the first fix, which failed on Android) / F7m2 the seam ignored / F7m3 a Controls view decided at the assignment → AViewConnectedBeforeItsMappings_IsDecidedAfterThem (direct; F7m2 both; F7m3 Controls)
- L4m1 the key normalized per check / L4m2 compared case-sensitively / L4m3 the trait flags not consulted → ACheckForAKnownFamily_AllocatesNothing
- T10m1 the opt-out ignored / T10m2 a resolver per mount / T10m3 never started → TheOptOut_IsReadOnce_AtTheFirstMount (T10m2 also 3 more `AndroidDefaultsTests`)
- L2m1 `Set` dropping a modifier value (47 tests) / L2m2 an element value (4) / L2m3 `UnsetSpacing` keeping the presence bit (1)
- L3m the bridged adapter inserting without the bridge → 22 tests; L3m′ the same in the mover form → 22 tests. Not counted,
  equivalent: the mover ignored on a move's removal (the insertion re-places the bridge) or on a removal (a removed
  native is always an unmounted one, whose bridge `Retire` already detached)
- S1m1 nanoseconds unclamped (checked overflow) / S1m2 bytes unclamped / S1m3 no allocation → TheBenchmarksInjection_IsSetOnlyInternally_AndClamped
- T8m1 one metric over T enough / T8m2 layout reachable / T8m3 a missing control a pass / T8m4 the look layout ungated / T8m5 adequacy ignored → `test_paired.py` (each by its own case)
- Device, each applied in a separate worktree and run through the named fixtures (`4fb8b720`):
  - DM1 `LayoutHandler.Create` returning a `Grid` subclass (Mac Catalyst) → Layouts_StyleMatrix [controls] and [direct] (the exact stock type, every Grid case)
  - DM2 a retired bridge kept alive (Mac Catalyst) → Bridges_Lifecycle ("the retired bridge is collected")
  - DM3 a retired bridge left in its parent (Mac Catalyst) → Bridges_Lifecycle (the raw traversal)
  - DM4 the node shield the published shield (Mac Catalyst) → Bridges_ShieldOwnership (S1: a live bridge 1/1/21)
  - DM5 font evidence never waiting for a direct view's handler (Android) → Fonts_Evidence [direct]
  - DM6 the resolver ignoring a setter's ownership (Android) → Android_RepairHook [controls] and [direct] ((a): a write while disabled)
  - DM7 no theme-pass repair (Android) → Android_Defaults [controls] and [direct]
  - DM8 an unmounted Controls view still registered and repairable (Android) → Android_RepairHook [controls] ((c))
- V1m a propagated failure routed to the host / V1m2 not caught (unwinding to the pass) / V1m3 caught and swallowed →
  APropagatedWriteFailure_GoesToTheDescendantsBoundary_AndItsSiblingsSurvive (theme and restyle; red before the fix
  with nothing caught); AThemedWriteFailure_GoesToItsBoundary_PositiveControl is the directly themed control
- V2m the rethrown error not recorded / V2m2 the theme pass's catch without the filter →
  APropagatedWriteFailure_IsNeverDropped_ThemeOrRestyle_WithOrWithoutABoundary (theme, no boundary, no handler: red
  before the fix, nothing thrown; the restyle path, which a render's catch rethrows, and the boundary and handler cases
  were green); AnUnhandledThemedWriteFailure_IsThrown_PositiveControl; V2m3 the record kept past a render →
  ARootFailedOnce_RoutesTheSameErrorAgain_AfterARender
- V3m an error escaping the handler not recorded → AHandlerThatThrows_IsNeverDropped_ThemeOrRestyle (all four: theme
  and restyle, the handler rethrowing or throwing its own; red before the fix, the theme path throwing nothing and the
  restyle path reporting twice); V3m2 `FailRoot` failing the root again with an escaped error → the same (restyle)

**The node's one context link and the view's hook (deviation 27) — all killed.**

- Q1 `NearestScope` stopping at a provider → 280 tests (every scope beneath a provider, navigation's and the window's included)
- Q2 `NearestProvider` stopping at a scope → `ScopesAndContextProviders_Interleaved_EachHostSeesItsNearestOfBoth` ×2, `Restyling_ReachesEveryMember_BeneathASkippedComponent` ×2, …
- Q3 the link ignoring scopes → 81 tests (`ProjectionCopyTests`, `StyleTests`, …)
- Q4 the link ignoring providers → 113 tests (`WindowLifecycleTests`, `CollectionViewTests`, …)
- Q5 the measure hook never called → `AThemedFontSize_InvalidatesMeasureOnce_AThemedColorNever`

**The envelope's states (deviation 26) — all killed.**

- R1 the flag always false (every state decides as the declaration) → 11 tests: the census, `ACommonLookProperty(Background, direct)`, `ALateCapability`, `ADeclarationGainingABindingThatNeedsControls`, `ABindingNeedingControlsInOneTheme` ×2, …
- R2 the flag always true (every state checked) → the census, `TheEnvelope_WorksThroughStatesOnlyWhenAStyleOrBindingSetsAPropertyTheBackendChecksRead`
- R3 a style entry ignoring its Disabled variant → `ADisabledVariantNeedingControls`, `TheEnvelope_…`
- R4 a binding set never deciding → `ACommonLookProperty(Background, Shadow, Clip; direct)`, `ADeclarationGainingABindingThatNeedsControls`, …
- R5 `Label.TextType` unflagged → the census
- R6 `||` for `&&` (a deciding style with no binding skipped) → 12 tests: `ACommonLookProperty(Background, Shadow, Clip; direct)`, `ALateCapability`, …

#### 2.18.5 Device suites

The full device suites, look fixtures included, on the final code (`e14197d3`; its product code is `008695f2`'s),
with nothing else running on each device:

| Device | Fixtures | Passed | Skipped (platform-specific) | Failed |
|---|---|---|---|---|
| Mac Catalyst | 290 | 267 | 23 | 0 |
| iPhone simulator (`FBB64EA5`) | 290 | 264 | 26 | 0 |
| iPad simulator (`222A93E8`) | 290 | 274 | 16 | 0 |
| Android (`emulator-5560`) | 290 | 272 | 18 | 0 |

No known flake (Android's `CarouselView_RefScrollTo [direct]`, `CarouselView_Fling [controls]`) recurred, so none was
rerun. The first iPhone attempt didn't start (the simulator had been shut down outside the run); it ran after a boot.

Premises 1–5, 8 and 9 were the look fixtures' rows (`Theme_*`, `Styles_*`, `Disabled_*`, `Enabling_*`, `Replacement_*`,
`Android_*`, `Fonts_Evidence`, `Bridges_*`, `Input_Transparency`, `Layout*`, `Spacing_Presence`); every one passed on
all four devices. Review 10 found that five of §2.13's device rows had no fixture then (`Theme_SystemAppearance`,
`Theme_ForcedTheme`, `Bridges_ShieldOwnership`, `Fonts_Registered`, `Layouts_StyleMatrix`), so premise 9's style-matrix
claim rested on the characterization alone, and that `Bridges_Lifecycle`, `Android_RepairHook`, `Android_Defaults` and
`Fonts_Evidence` had oracles that couldn't fail or cases missing; all are added or fixed below.

**Review 10, on the final code (`acd7bffc`),** with the host answering the theme fixtures' appearance requests
(`REACTOR_HOST_APPEARANCE=1`) on the simulators and the emulator:

| Device | Fixtures | Passed | Skipped (platform-specific) | Failed |
|---|---|---|---|---|
| Mac Catalyst | 299 | 273 | 26 | 0 |
| iPhone simulator (`FBB64EA5`) | 299 | 272 | 27 | 0 |
| iPad simulator (`222A93E8`) | 299 | 282 | 17 | 0 |
| Android (`emulator-5560`) | 299 | 280 | 18 | 1: `CarouselView_Fling [controls]`, the known flake; it passed alone on the rerun |

The nine fixtures review 10 added (`Layouts_StyleMatrix` ×2, `Theme_SystemAppearance`, `Theme_ForcedTheme`,
`Bridges_ShieldOwnership`, `Fonts_Registered` ×2, and the second registry of `Android_RepairHook` and `Fonts_Evidence`)
passed wherever they apply: the matrix reads as stock in all 23 cases on all five kinds, through both registries, on
every device, with the plain subclass's 17 mismatches as its negative control; the theme fixtures ran on the iPhone, the
iPad and Android (no host flips Mac Catalyst's appearance, so they skip there); the Android fixtures skip off Android.

#### 2.18.6 Performance (premises 6 and 7)

`tests/Reactor.Maui.Benchmark` (1,000 rows, both registries) against `1a8d88c6`, under §2.14's protocol and its
measurement fixes. The devices: Mac Catalyst on the host, the iPhone and iPad simulators, and `emulator-5560`
(Android 17, arm64). The host was shared and often heavily loaded (load averages from about 3 to over 900 during the
runs), which is what rule 1 and the calibrated tolerance absorb; each run's load is in `~/.cache/devruns/chain*.log`. The
paired protocol changed once more at the end (every scenario the fastest of three, §2.14); earlier runs used UpdateOne's
rule alone. Each run measured the code of its time, named below.

**Premise 6 (i), the unstyled tree (paired, 9 quadruplets after 2 warm-ups, 24 metrics).**

| Device | Run 1 | Run 2 | Verdict |
|---|---|---|---|
| Mac Catalyst | `mac-run1` (`b9fbd998`): candidate passes; B vs B single miss UpdateAll/controls/render | `mac-run2` (`82f58a47`, every scenario the fastest of three): every metric and both controls pass | pass |
| iPhone | `iphone-run1` (`b9fbd998`): candidate single miss UpdateOne/controls/layout +3.4% (T 3.0%; run 2 +7.1%, T larger, passes); B vs B single misses Reverse/direct/render, UpdateAll/controls/layout | `iphone-run2`: candidate passes; B vs B single miss UpdateAll/direct/render | pass |
| iPhone, review 11 (the injected control at 200 µs) | `iphone-run3` (`c76a7809`): candidate single misses UpdateOne/direct render +108.5% (T 49.9%) and layout +27.1% (T 20.6%); B vs B passes; the injected control adequate on every reachable metric | `iphone-run4`: candidate passes (UpdateOne/direct render −26.2%, layout −3.9%); B vs B single miss UpdateOne/controls/render; the injected control adequate on every reachable metric | **pass** |
| iPad | `ipad-run1` (`b9fbd998`): candidate passes; B vs B misses UpdateOne/direct render and layout | `ipad-run2` (`82f58a47`, every scenario the fastest of three): candidate passes; B vs B misses UpdateOne/direct/render again | **not passed**: the control's repeated miss (UpdateOne/direct/render) |
| Android | `android-run7` (`008695f2`): candidate passes every metric; B vs B misses Mount/direct render and layout | `android-run8`: candidate passes every metric; B vs B misses Mount/direct/layout again and UpdateOne/controls/layout | **not passed**: the control's repeated miss (Mount/direct/layout) |
| Android, every scenario the fastest of three | `android-run9` (`82f58a47`): candidate passes every metric; B vs B misses Reverse/controls/render, UpdateAll/controls/render, UpdateAll/direct/layout | `android-run10`: candidate single miss UpdateAll/controls/render +90.3% (T 22.3%; run 9 −1.5%); B vs B misses Mount/controls/layout, Reverse/controls/render again, Reverse/direct/render | **not passed**: the control's repeated miss (Reverse/controls/render) |

Android's earlier runs found and fixed three product costs, each a repeated miss with healthy controls:
- runs 1–2 (`b9fbd998`, then `39b10886`): run 1's UpdateAll renders +55.8–61.2% (the resolver's write at every
  mapping, deviation 20, fixed before run 2, whose UpdateAll/controls +36.9% was a single miss: +18.3% in run 3) and
  Mount/direct/alloc +9.5% then +6.0% (per-view registrations, deviations 21 and 23);
- run 3 (`d2236a60`) passed every candidate metric (Mount/direct/alloc +1.6%); its B vs B missed UpdateAll/controls/render
  and UpdateOne/direct/render;
- runs 5–6 (`4de80b9b`): Mount/direct/alloc +3.0% twice against T 3.0% (the candidate's floor 11,960 KB against the
  baseline's 11,611 in every launch; Android adds a 160 KB step both builds show, which landed on every candidate
  launch), fixed by deviation 27; Mount/direct/render +10.0% then +7.2% (a single miss); B vs B single misses
  UpdateAll/direct and UpdateOne/direct render and layout (run 5) and Mount/controls/layout (run 6).
The injected-overhead control failed the gate in every run, adequate (≥ 3T + s) on every render and allocation metric
but Mount/direct/render in `iphone-run1` and `android-run6` (the injection is in the projection path, so layout
metrics aren't expected to move). Android run 10's UpdateAll/controls
render had the candidate at about 26 ms in 8 of 9 launches against 12–15 ms for both baseline copies; a diagnostic of six
candidate launches shaped as paired C arms (`e14197d3`, each sample reporting the resolver's writes and the theme
generation) found no resolver write and no theme announcement in any sample, and the same render at 14, 20, 14, 25, 29
and 16 ms from launch to launch: a launch-level spread both builds show (the baseline's own samples range 12–30 ms in
runs 3–8), not the resolver.

The baseline-vs-baseline control's misses concentrate on the shortest renders (UpdateOne/direct: about 1 or 3–4 ms on
Android, 2.6 or 9 ms on the iPad simulator, in every arm and even as the fastest of three); none of Android's B, B2 or
C samples had a collection inside its timed region, so a no-GC region was considered and not adopted (§2.14).

**Premise 7, mixed layouts (in process, four arms, 12 metrics; runs on `b9fbd998`–`39b10886`).** Every device
passes under rule 1, with the native child operations equal to the all-Controls tree's and at most one insert per
position per sync in every scenario:
- Mac Catalyst (`mac1`, `mac2`): B vs B single misses Insert50 render and layout (run 1);
- iPhone (`iphone2`, `iphone3`): B vs B single misses Mount/layout, Reverse/render (run 1);
- iPad (`ipad1`): every metric and both controls pass in one run;
- Android (`android1`, `android2`): candidate single miss Mount/layout +12.1% (run 2 −0.3%); B vs B single misses
  Insert50/layout, Move50/layout, Reverse/layout, Mount/layout.

**Premise 6 (ii) and (iii), the styled and themed tree (in process; the bound restated, §2.14).** Android, the slowest
device, on the last two product commits:

| Runs (code) | Result under rule 1 |
|---|---|
| 10, 11 (`4de80b9b`) | **pass**: every row within bound in both but controls/Reverse +12.2% (+6.16 ms) once, −1.1% on the rerun; every `literal2` control healthy |
| 12, 13 (`008695f2`) | candidate: no repeated miss (direct/Reverse +18.0% then +3.5%, controls/Mount +1.3% then +11.9%, direct/UpdateAll −39.8% then +71.3%, the direct switch 0.78× then 1.33×); **not passed**: the control missed direct/Reverse in both (+15.4%, +17.0%) |
| 14, 15 (`e14197d3`) | candidate: no repeated miss (controls/Reverse +17.9% then +3.5%, controls/UpdateAll +63.1% then −7.5%, direct/UpdateAll +99.5% then −6.5%); **not passed**: the control missed direct/UpdateAll in both (+52.0%, −40.0%) |
| 19, 20 (`c76a7809`, the layout's settle, deviation 41) | layout: every row within bound in both (at most ±5.9%), its control too (±3.1%); render: controls/UpdateAll +26.6% then +26.9% (+5.21, +5.72 ms; 1.74, 1.91 µs per host), its control healthy in both (−3.2%, +3.2%); single misses controls/Reverse +20.6%, direct/Reverse +14.8% (the control −12.5% in run 19); **not passed**: controls/UpdateAll's render, a repeated miss |

Runs 19 and 20's one repeated miss is the render of an update of every styled Controls host. Each run's fastest
sample (its floor) puts it at styled 5.8–6.5 ms against literal 4.8–5.4, about +1.0 ms or 0.33 µs per host, within the
bound, in runs 10–14, 16 and 20 (in runs 17 and 19 the styled arm never reached the fast mode, in run 15 the literal
one); the direct registry's floors differ by about +0.6 ms. Since run 14 every arm's render sits mostly in
a mode about four times slower (the Controls UpdateAll 15–30 ms instead of 5–7; the host shared, its load about 5
throughout), where the same relative cost (+20–25%) exceeds the bound's absolute allowance, which doesn't scale with
the mode. The control is healthy on that row in both runs, so no measurement fix was applied to the render; the bound
as written isn't met on Android in the slow mode.

On the code of runs 14 and 15 the samples were multimodal in every arm, the control's too (run 14's literal Controls UpdateAll,
fastest of three each: 4.8 to 27.9 ms; its `literal2` 5.4 to 29.0), so a 9-sample median moved by a level from run to run.
The theme switch, excluding the resolver: 0.62–1.05× MAUI's on the Controls registry and 0.58–0.95× on the direct one,
but run 13's 1.33× (direct; 0.85× on its rerun). Android's resolver: 0.80–3.56 µs per registered view on its first pass
(bound 5) and 0.53–1.90 µs warm (bound 2), every run; no reference was built in a first pass.

Android's earlier look runs: run 3 (no region) missed with its `literal2` control also missing; runs 4–5 (a region
started just before the timer) passed, but the region's own collection put Android's Java bridge work inside the timed
work of every arm (the Controls UpdateAll render 103 ms instead of 16), which absorbed real differences; runs 7–8 (the
region before the settle) missed direct/UpdateAll render twice (+1.79 and +1.82 ms, 0.60 µs per host; the control
−10.3% and +5.5%) and controls/UpdateAll once (+1.93 ms, then +0.77), fixed by deviation 26. Mac Catalyst, iPhone and iPad ran the leg before the
region and the restated bound (render within 10%): every row passed (render −5.1% to +8.2%), and the switch was 0.94–1.03×
MAUI's.

**Allocation residuals (reported; the bound is structural, one element copy and one modifier copy per styled host per
render, by `ProjectionCopyTests`).** Styled against literal, by each arm's floor, on Android: Mount +3.4% (Controls) and
+9.8% (direct), about 1,766 KB; Reverse +9.3% and +63.3%, and UpdateAll +39.1% and +68.4%, about 1,133 KB each: one
copy per styled host per render (3,000 hosts, about 387 B each), the larger percentages on the direct registry's
smaller base. Mac Catalyst +1.0% to +22.6%, iPhone and iPad +2.5% to +33.5% (the same ~1,133 KB per update).

**Re-evaluated by review 10's `paired.py` (T8).** The positive control must now fail the gate adequately on every
render and allocation metric it can reach (it used to need one metric over T), the look leg gates its layout, and a run
with no positive control reports n/a. Each earlier run's samples were analyzed again (`--reanalyze`; the look runs'
JSON again with `--look`), and the pairs combined under rule 1:
- premise 6 (i), Mac Catalyst (`mac-run1` + `mac-run2`): **pass**, unchanged;
- premise 6 (i), iPhone (`iphone-run1` + `iphone-run2`): **pass → not passed**: run 1's injected arm was short of power
  on Mount/direct/render (adequate everywhere else), so the positive control no longer holds in both runs. Review
  11 doubled the injection to 200 µs per projection (the same in every arm; F6 sizes it at 3T + s, which run 1's
  Mount/direct/render, needing +35.2% against +25.8%, showed 100 µs could miss) and reran the pair: **pass** (runs 3
  and 4, above);
- premise 6 (i), iPad and Android (runs 5+6, 7+8, 9+10): not passed, unchanged (Android run 6's injected arm was also
  short on Mount/direct/render);
- premise 6 (ii), Android look runs 10 + 11: **pass → not passed**: controls/UpdateAll/layout +17.8% then +24.5%, a
  repeated miss (its `literal2` control also missed in run 10); runs 12 + 13 and 14 + 15 stay not passed, with further
  repeated layout misses (controls/UpdateAll +13.9%, +16.5%; controls/Reverse +24.0%, +25.2%; direct/Mount +11.0%,
  +22.2%); the Mac Catalyst, iPhone and iPad look runs still pass. Android's layout timings are noisy in every arm (the
  `literal2` layout control missed in four of the six runs); review 11 diagnosed them (below);
- every run's unproven power: the layout metrics and UpdateOne (render, layout, allocations).
No gate was rerun on devices for review 10. Of the product changes since `e14197d3`, only `SyncList` (L3) is on the
unstyled path premise 6 (i) measures, and its final form measured at parity headless (deviation 32); the look passes'
propagation and settle, style equality and font evidence are on the styled and themed paths of premise 6 (ii). The look
leg's styles now carry a registered `FontFamily` (L4), so its next run measures the font check too.

**Review 11: the Android layout misses diagnosed.** The layout control was unhealthy, which pointed to the
instrument, and the native layout work of the two arms is identical: `layoutprobe` (`REACTOR_BENCH_MODE=layoutprobe`,
the leg's trees, both registries, every scenario) counted the same measure invalidations, native views with a layout
requested and Controls property changes, by name, count and the first row's order, in both arms of every case (the
Controls UpdateAll 3,000 invalidations, 2,002 views requested, `Label.Text` ×1,000, `Label.Width` ×1,000,
`Button.X` ×1,000 in each), so no extra measure, write order, resolver write, spacing write or bridge cost reaches the
layout. The timing followed the collector instead (§2.14's measurement fix, deviation 41); with the layout timed after
a settle of its own, runs 19 and 20 put every layout row within bound and the control within ±3.1%. Run 16 (before the
fix, every repeat recorded) put every styled layout within bound too; run 17 (an intermediate settle, a collection and
150 ms) found the layout's dependence on the render's collections (the styled mounts +254% and +206%, the control
healthy) and is not counted.

**Verdicts after review 11.** Premise 6 (i): Mac Catalyst pass; iPhone pass (runs 3 + 4); iPad and Android not
passed, unchanged (their controls' repeated misses). Premise 6 (ii) and (iii) on Android (runs 19 + 20): every layout
row and the theme switch pass; the render isn't passed, on one row (controls/UpdateAll, a repeated miss in the slow
mode, above); Mac Catalyst, iPhone and iPad look runs pass, unchanged (on the leg before deviation 41).

**Headless residuals.** An unchanged host's update costs about 20 ns more than at `1a8d88c6` (UpdateOne over 4,000
unchanged hosts: +5% Controls, +8% direct); the default benchmark's direct mount allocates 4,628 KB against 4,503
(+125 KB over 4,001 hosts), the Controls mount 18,410 against 18,386.

#### 2.18.7 The shipping gate (premise 10)

`tests/Reactor.Maui.ShippingGate/run.sh`, on packages packed from the final code (`e14197d3`; earlier passes ran on
`a8e9115e` and `72ad441d`), with the consumers' other packages from a mirror of nuget.org:

| Consumer | Headless `net11.0` | Mac Catalyst | iOS (iPhone simulator) | Android (`emulator-5560`) |
|---|---|---|---|---|
| Headless (the unit-test path) | 3 of 3 checks | | | |
| C#, Debug | | 9 of 9 | 9 of 9 | |
| C#, published | | NativeAOT, 7 of 7, 0 IL warnings | NativeAOT, 7 of 7, 0 IL warnings | trimmed (`TrimMode=full`), 7 of 7, 0 IL warnings |
| Compiled XAML, Debug | | 12 of 12 | 12 of 12 | |
| Compiled XAML, published | | NativeAOT, 12 of 12, 0 IL warnings | NativeAOT, 12 of 12, 0 IL warnings | trimmed, 12 of 12, 0 IL warnings |

- **The checks:** the direct registry's factories (direct and declared Controls views), bridges (one per direct view in a
  Controls slot, every node enumerated once, no handler, each one's parent the layout that enumerates it), an app's
  `AddHandler<Grid, …>` and `LayoutHandler` mapper append reaching direct-registry layouts and never a bridge, styles and
  a theme switch on both registries, and the XAML consumer's implicit `Grid`, `VerticalStackLayout`, `Layout` (without
  `ApplyToDerivedTypes`) and `StyleClass` styles on both registries, a declared value beating the implicit style, and
  the leaves' bridges taking no app style.
- **Hot Reload** (Debug only; a trimmed or AOT publish has none): no Reactor type's full name collides with another
  loaded type (the generated per-assembly names seen as the control), and the edit pass the runtime runs after a delta
  (the `MetadataUpdateHandler`) keeps the bridges unique, the same instances, and their memberships.
- **The IL detector's positive control:** a consumer compiled with a known IL2057 reports 2 IL warnings (Mac Catalyst
  NativeAOT, first pass), so 0 elsewhere is a measurement.
- Windows isn't built here (4g).

## 3. 4d-2: animations

**Status: revision 2, characterized on four devices (§3.1.1, `8bc7eb03`); built, with the deviations, results and
open items in §3.12 (through round 8, the second verification of the pr-review fixes).** Revision 2 applies the round-2 review of revision 1 (reviewed on paper, not
kept in the repo) as decisions F1–F9:

| Decision | Topic | Where |
|---|---|---|
| F1 | Detached ghost natives are tracked and released exactly once | §3.4.5 E2, E5, E6, E12 |
| F2 | An identity rebind force-establishes all four channels | §3.4.6 |
| F3 | Operations are sealed before completing; waiters complete per root | §3.4.2, §3.4.8 |
| F4 | An exit's presentation is kept until its native view is detached | §3.4.4 P3 |
| F5 | The watchdog writes only when ownership is proven | §3.4.3 R-3 |
| F6 | Every spring's duration is capped and rounded | §3.4.9 |
| F7 | The spring reference is convergence-checked | §3.7 |
| F8 | C3's oracles | §3.1 C3, §3.8 |
| F9 | Tail and per-cell budgets | §3.8 premise 8 |

Revision 1 answered both families' review of revision 0 (also reviewed on paper) through the
orchestrator's decisions R1–R11, cited where they apply:

| Decision | Topic | Where |
|---|---|---|
| R1 | Exits get an Exiting state with deferred cleanup, as WinUI does | §3.4.5 |
| R2 | One ownership state machine per channel | §3.4.2–§3.4.3 |
| R3 | Generation-owned direct presentation, and a geometry contract | §3.4.4 |
| R4 | A rebind resets ownership | §3.4.6 |
| R5 | Guarded callbacks | §3.4.7 |
| R6 | `WithAnimationAsync` batches | §3.4.8 |
| R7 | Spring validation | §3.4.9 |
| R8 | Ghost isolation | §3.4.5 rules E9–E11 |
| R9 | Rate from measurement | §3.1 C1 |
| R10 | Tests and gates | §3.7–§3.8 |
| R11 | Partial inventory | §3.6 |

**How claims are marked.** A claim about device behaviour that code can't settle is marked **⟨Cn⟩**, the §3.1 row that
settles it. Code is cited at:

- Reactor `40cdc90c`;
- MAUI 11.0.0 `4e6582f7397a5736bc85984228c549d09a85a1de` (paths under `dotnet/maui`);
- the ports at `maui-samples` `bd087df3`.

**What 4d-2 adds.** The MAUI renderer gets WinUI's three animation features, under WinUI's names (spec 014):

- implicit `.Animate(curve, properties)`;
- enter and exit `.Transition(transition, curve)`;
- explicit `AnimationScope.WithAnimation(curve, action)` and `WithAnimationAsync`.

Ports keep calling MAUI's `FadeToAsync`, `TranslateToAsync`, `ScaleToAsync` and `RotateToAsync` through a ref. One
ownership machine per view and channel decides who writes what, and when.

**Scope.** It stays at a delighter's size:

- four channels;
- MAUI's own tween engine;
- no controlled values and nothing reported;
- exits only where a layout keeps a list of children.

The neutral records move to the shared core. WinUI's behaviour doesn't change.

### 3.1 Characterization plan (device, `AnimationCharacterization.cs`)

**Setup** is as in §2.1:

- **Baselines.** Plain MAUI 11.0.0, then the same trees through Reactor on both registries, with a prototype driver
  in the fixture assembly.
- **Devices.** Mac Catalyst 26.7 on this Mac's own display, the iPhone simulator (iOS 27.0), the iPad simulator
  (iOS 27.2) and the Android 17 emulator.
- **On demand.** `REACTOR_DEVICE_TEST_FILTER=Characterize_Anim`.

The fixtures log their measurements and assert only that each instrument works.

**Instruments.** Each is validated against its positive control before any row is read.

| Instrument | Reads | Positive control |
|---|---|---|
| Frame sampler | §2.1's `FrameWatch`, which records each frame's platform timestamp (`CADisplayLink.Timestamp`/`TargetTimestamp`, `frameTimeNanos`) and its **position relative to MAUI's tick in the same frame**: a sequence number shared with a probe callback in MAUI's `IAnimationManager` | **Ordering validation (R10).** A value written by MAUI's tick at sequence *s* is observed by the sampler in the same frame or the next. The fixture reports which of the two holds on each device, and every later oracle uses that frame offset. It is never assumed |
| Presented-value reader | Apple platforms: `layer.PresentationLayer` opacity and transform, else the model layer. Android: `View.Alpha`, `TranslationX/Y`, `ScaleX/Y`, `Rotation` | A direct `Alpha` write is read on the next frame |
| Three separate counters (R10) | **Attempted writes**: every write call the driver or a handler issues for a channel, counted at the call site whether or not the value changed. **Mapper invocations**: a mapping appended to `ViewHandler`'s channel keys (MAUI `ViewHandler.cs` 57–68). **Presentation changes**: frames on which the presented value differs from the previous frame's. `PropertyChanged` is not a write counter: a `SetValue` of an equal value raises nothing | One write of a new value counts 1, 1, 1. A write of an equal value counts 1, then 0 for direct views (`DirectView.Set` 220–226), then 0 |
| Tick timer | A `Stopwatch` and `GC.GetAllocatedBytesForCurrentThread` around a callback registered first and one registered last in the same MAUI tick | An injected 2 ms spin adds about 2 ms |
| Ticker probe | `Ticker.IsRunning`, `SystemEnabled`, the manager's identity, and how many times `Fire` was called | A tween sets `IsRunning`. It clears within one frame after the last tween |
| Accessibility proxies (R8) | **iOS and Mac Catalyst**: the accessibility element tree that XCUITest exposes through Appium (`page source`), plus the in-process `AccessibilityElementsHidden` and `IsAccessibilityElement` of each native ancestor. **Android**: a `uiautomator dump` and the in-process `AccessibilityNodeInfo` tree. **Real screen readers**: VoiceOver and TalkBack traversal, run once by hand per device and recorded | A plain visible `Label` is listed. One with `AutomationProperties.ExcludedWithChildren` is not |
| Log capture | §2.1's `CapturedLogs` | A line logged through the app's logger |

**Rows.** "Predicted" is what the source says; the row confirms or refutes it.

| Row | Measure | Predicted (cited) | Feeds |
|---|---|---|---|
| **C1 Rate (R9)** | **The display.** On Mac Catalyst, this Mac's panel: `system_profiler SPDisplaysDataType` (its refresh rate, and whether it is a ProMotion panel), `UIScreen.MaximumFramesPerSecond`, and `CADisplayLink`'s measured interval, both default and with `PreferredFrameRateRange` raised. The same on the three simulators.<br>**MAUI's writes.** For `FadeToAsync` and `TranslateToAsync`, and the Reactor driver at `rate` 16 and 1: the attempted writes, mapper calls and presentation changes per display frame | Elapsed time comes from `Environment.TickCount` (`AnimationManager.cs` 67–68, 83–85). `ValueUpdated` fires at most once per 16 ms bucket (`Tweener.Step` 128–132; `Commit(…, 16, …)` in `ViewExtensions.cs` 81). So on a 120 Hz panel, about every other frame would change | §3.4.1 rule D3. **No claim about 120 Hz until C1 has measured it** |
| **C2 Frame alignment** | **Which frame shows a tick.** The tick that wrote and the frame that presents it.<br>**Error.** Progress against the frame timestamp: jitter, and catch-up after 50 ms and 200 ms stalls of the main thread.<br>**Start latency.** The time from start to the first change.<br>**iOS.** Ticks during scroll tracking | Ticks are in `NSRunLoopCommonModes` (`PlatformTicker.iOS.cs` 39–40). Android ticks from a repeating `ValueAnimator` (`PlatformTicker.Android.cs` 22–25). The start value is written synchronously (`AnimationExtensions.cs` 296) | §3.4.2 (start), the gate's frame premises |
| **C3 Start: three oracles (R10, F8)** | For each channel, on both registries, and for enters, at a root's first mount and in a later commit:<br>(a) **No target flash**: no sampled frame, from the action until the first tick has presented, shows the target (or, for an enter, the rest).<br>(b) **The synchronous start write, on its own**: at the end of the start's turn, before any frame callback, the platform's model value is exactly `from`. The model value is iOS's layer model (`Alpha`, the model transform) and Android's `View` property. This checks the write, not a frame.<br>(c) **Frames follow the ticks**: each sampled frame's presented value equals the value of the latest MAUI tick written before that frame commits, within 1/255 alpha or one device pixel. The tick-to-frame offset comes from the sampler's validated ordering, and the ticks are the driver's logged sequence of `(sequence, t, value)`.<br>**Not asserted:** that the first frame shows exactly `from`. The first tick can land before the first frame commits, and 4d-2 doesn't hold the start for a frame | iOS applies transforms only with a non-empty frame and a parent (`TransformationExtensions.cs` 40–46). `MappingFrame` applies them at the first arrange (`ViewHandler.iOS.cs` 55–57). A connect-time opacity of 1 is skipped on iOS, and batched on Android (`ViewHandler.cs` 556–577) | §3.4.2 rule S4, §3.4.4 |
| **C4 A write during an app animation** | `FadeToAsync(1→0, 1000 ms)`, and at 300 ms a declared `Opacity(0.5)`:<br>• through 4d-1's write (`Props.Set`, `ViewHandler.cs` 52–57);<br>• through the proposed abort-then-write.<br>Per frame: the shown value and the final value | The tween overwrites the write on its next tick (`AnimationExtensions.cs` 380–388) | §3.4.2 rule S9 |
| **C5 Cancellation and handles** | `AbortAnimation`, `CancelAnimations`, a token cancelled on and off the UI thread, and a second same-handle start: the task result, whether a final write happens, the value left, when the ticker stops. Then the prototype under `"FadeToAsync"` against the app, in both orders | An abort doesn't write and completes `true` (`AnimationExtensions.cs` 231–254). A same-handle start aborts the earlier animation first (274) | §3.4.2 rules S7–S9 |
| **C6 Manager and handler loss** | **Which manager a view gets.** Attached; bound to a ref before its window exists; a direct view's handler context; two windows.<br>**Losing the handler mid-tween.** A back-gesture pop, a window close, `ReactorPage.Unmount()`: exceptions, writes, the ticker stopping, the view collected | The manager is window-scoped (`Hosting/Animations/AppHostBuilderExtensions.cs` 13–24, `MauiContextExtensions.cs` 47–59). It is found through the handler, then the parents, then the app, and otherwise throws (`ViewExtensions.cs` 501–530) | rules D2, S11 |
| **C7 Direct views** | The driver writes the presentation and remaps it: the platform value, the mapper count and the cost against a Controls view. The iOS preconditions for a direct root under `DirectViewHost` and for a direct child | Fields plus `UpdateValue` (`DirectView.cs` 96–106, 191–196, 237) | §3.4.4 |
| **C8 Ghosts: layout, input, accessibility, focus (R8)** | A ghost during a 300 ms exit in VStack, HStack, Grid, FlexLayout and AbsoluteLayout, on both registries:<br>• a direct ghost in a Controls layout (through its bridge, §2.11.1);<br>• a Controls ghost in a direct layout;<br>• a ghost whose root is a component with two native roots.<br>Measured: siblings' frames; native child operations; taps on the ghost and on its descendants (bridged Controls children included); the accessibility proxies' trees and VoiceOver and TalkBack traversal; a **focused `Entry` inside the ghost** (focus, keyboard, first responder after the exit starts); a **returning-key replacement beside the ghost** (its position, its focusability, and that the proxies list it and not the ghost) | MAUI cascades `InputTransparent` (layouts' `CascadeInputTransparent`). `AutomationProperties.ExcludedWithChildren` and the platform flags hide subtrees (to confirm per platform) | §3.4.5 rules E9–E11 |
| **C9 MAUI removes the view** | During an exit or a tween: a `NavigationStack` back gesture, a Shell tab switch, a window close, `ReactorPage.Unmount()`, a retired cell. Checked for exceptions, for each native released exactly once (`WeakReference` after GC), and for the ticker stopping | The removed-view release disconnects the handler (spec 901 §16; `ReactorRoot.cs` 982–1006) | §3.4.5 rule E7 |
| **C10 Scrolling and cells** | Tweens while scrolling and flinging; a cell recycled mid-tween (Android `RecyclerView`, iOS `TemplatedCell2`); `ReuseItemTrees` A→B; enter fades on every realized cell while flinging 200 items | Tweens are keyed by view and handle, so they survive a rebind unless they are cancelled | §3.4.6 |
| **C11 Reduced motion** | **Toggles.** iOS: `simctl` defaults for `ReduceMotionEnabled`, else XCUITest in Settings. Mac Catalyst: the host's setting, opt-in only (`REACTOR_HOST_MOTION=1`). Android: `animator_duration_scale` at 0, 0.5 and 5, `transition_animation_scale`, "Remove animations", battery saver.<br>**Checked**, at launch and mid-tween: `SystemEnabled`, MAUI's final values and task results, and force-finish | Disabled: the Tweener finishes at once and reports `true` (`Tweener.cs` 162–168, 176–185; `AnimationExtensions.cs` 354, 369). A core `Animation` is ignored when added, and force-finished without `Finished` (`AnimationManager.cs` 37–41, 134–152; `Animation.cs` 377–383). Non-zero scales are ignored (TickCount) | §3.4.2 rule S10 |
| **C12 Cost** | 1, 10, 100 and 300 tweens × each channel × both registries × `rate` 16 and 1, against plain `FadeToAsync` on the same views: µs per tick, bytes per tick, dropped frames | iOS rebuilds the whole transform on every translation write, twice per `TranslateToAsync` tick (`TransformationExtensions.cs` 20–46) | gate premise 8 |
| **C13 A theme switch mid-tween** | §2.1's switch over 300 labels during a 600 ms tween: the progress jump, the channel's attempted writes during the pass, and whether the colors still land in frame 0 | Patches write only changed look properties (`ThemeSource.cs` 188–206) | §3.4.2 rule S6 |
| **C14 Exceptions inside a tick** | A test mapper that throws on the third opacity mapping: under `FadeToAsync`, under a core `Animation`, and under the prototype's guarded callback | The Tweener path doesn't catch the exception (`AnimationExtensions.cs` 380–388); the core path swallows it (`Animation.cs` 234–248) | §3.4.7 |
| **C15 Springs** | Sampled trajectories through the driver against the independent oracles of §3.4.9, for ζ ∈ {0, 0.05, 0.5, 0.8, 1, 1 ± 10⁻⁷, 2, 20} | — | §3.4.9 |
| **C16 Geometry (R3)** | Interactive children that are translated, scaled and rotated, on both registries:<br>• taps at the presented position and at the layout position;<br>• accessibility frames from the proxies;<br>• a transformed parent;<br>• a clipped parent (`Clip`, a `ScrollView`);<br>• a direct child represented by a bridge;<br>• an arrange in the middle of an animation (a sibling's size changes at 50%) | UIKit and Android hit-test through view transforms. MAUI re-applies the transform after an arrange from `IView` values (`ViewHandlerOfT.iOS.cs` 51, 76, 92). Accessibility frames: per platform | §3.4.4 rules G1–G4 |
| **C17 MAUI's reentrancy (R2)** | Two hazards reproduced in plain MAUI and recorded as MAUI issues:<br>**(a)** A same-handle `Animate` started from inside the **final** callback of a finishing animation: does the new animation get orphaned (no writes and no `finished`), and is the old `finished` invoked twice?<br>**(b)** An app's `finished` that restarts a same-handle animation synchronously when it is cancelled: is `AbortAnimation` stuck in a loop? | `HandleTweenerFinished` runs the final callback (`AnimationExtensions.cs` 349) **before** it removes the handle's entry (363), then invokes `finished` (369). A start inside 349 aborts the old entry (274 → 243–253, invoking its `finished`), installs the new one, and 363 then removes **the new** entry. `AbortAnimation` loops while the key exists (243–253) | §3.4.3 |

**Ports, recounted.** Spec 902 counts five of the seven ports as animating. The three in `maui-samples` show the
shapes:

- **WordPuzzle**: `ScaleToAsync` and `RotateToAsync` (`GameSquare.cs` 63–65); a `TranslateToAsync` followed by a
  layout reset (`MainPage.xaml.cs` 166–172).
- **WeatherTwentyOne**: a sequence of awaited `FadeToAsync` calls (`WidgetsPanel.xaml.cs` 14–22); a timer-driven
  `RotateToAsync(…, 50, Easing.SpringOut)` (`WindLiveWidget.xaml.cs` 41); a sequential fade-in (`FavoritesPage.xaml.cs`
  26).
- **PointOfSale**: an off-screen slide with a scrim (`HomePage.xaml.cs` 52–71); an AlohaKit storyboard
  (`OrdersPage.xaml` 74–79).

BaristaNotes and eShop are counted from their own sources before the gate.

#### 3.1.1 Results

Run on demand (`REACTOR_DEVICE_TEST_FILTER=Characterize_Anim`, fixtures in `AnimationCharacterization.cs`,
`AnimationCharacterization2.cs` and `AnimationInstruments.cs`, at `8bc7eb03`) on Mac Catalyst 26.7 (this Mac's
built-in Liquid Retina XDR panel), the iPhone 18 Pro simulator (iOS 27.0), the iPad simulator (iOS 27.2) and the
Android 17 emulator (`emulator-5560`). Every instrument passed its positive control on every device; the first Mac run
found the mapper counter hooked on the wrong mapper (Controls replaces `ViewHandler.ViewMapper` after the stock mappers
chained the original), and its rows were rerun with the counter on each concrete mapper.

**C1 Rate.**

| Device | Panel | Links (default / 120 preferred) | MAUI's ticker | Presentation changes per sampled frame, rate 16 / rate 1 |
|---|---|---|---|---|
| Mac Catalyst | 120 Hz ProMotion (`UIScreen.MaximumFramesPerSecond` 120; 3456×2234) | 8.33 / 8.33 ms | 120 fires/s | 52% / 99% |
| iPhone simulator | 60 Hz | 16.67 / 16.67 ms | 60 fires/s | 98% / 98% |
| iPad simulator | 60 Hz | 16.67 / 16.67 ms | 60 fires/s | 98% / 98% |
| Android emulator | 60 Hz (one mode, 1080×2400@60) | 16.67 ms | 60 fires/s | 98% / 98% |

On the 120 Hz panel MAUI's own `FadeToAsync` and `TranslateToAsync` change the presentation on every other frame, as
predicted. The driver at `rate: 1` changes it on 99% of frames, but at 100 tweens it costs 1.5× `FadeToAsync` per
tick (45.3 against 30.1 µs per tween, because it writes twice as often), outside C12's 1.2× bound, and at 300 tweens it
drops 26 frames against 7. **D3 keeps `rate: 16`.** No 120 Hz smoothness is claimed: on this Mac Reactor's tweens, like
MAUI's, present at 60 Hz.

**C2 Alignment.** On every device the frame sampler's ordering validation matched the latest tick at offset 0 in all
frames (73–148 frames). The start's `callback(0)` is synchronous; the first ticker write follows 1.6–15.5 ms later.
Progress lags the frame's wall clock by one frame on Apple platforms (median 7.8 ms at 120 Hz, 16.8 ms at 60 Hz; the
sampler reads the presentation layer) and by 1.9 ms on Android (read at pre-draw). After a 50 ms and a 200 ms stall the
tween catches up by wall clock: on Android in the first frame after the stall, on Apple platforms one frame later.
Scroll tracking on iOS wasn't measured (it needs a real touch).

**C3 Start.** For every channel, on plain MAUI and both registries, at a root's first mount, a later mount (enters) and a
later commit, on all four devices:

- **(a) no target flash:** 0 frames showed the target (or, for an enter, the rest) before the first tick presented.
- **(c) frames follow the ticks:** 0 mismatches at offset 0 in every case (13–47 frames each).
- **(b) the synchronous start write:** at the end of the start's turn the model value is `from` for opacity everywhere,
  and for every channel on Android. **On Apple platforms a transform written in a mount's turn isn't in the layer's
  model yet**: MAUI applies transforms only to a view with a frame and a parent (`TransformationExtensions.cs` 40–46),
  so the model is identity until the first arrange, which runs before the first frame (and (a) shows no frame at rest).
  On Android a root's first mount has no native at the end of its turn (the window's page swap is posted), and the first
  frame shows `from`. **Refinement of oracle (b)** (not of the design): it reads the view's `IView` value at the end of
  the turn, and the platform's model at the first arrange; (a) covers what is shown.

**C18 A tick inside the start's turn (added after the build, `Characterize_Anim_C18_StartTurn`, Android).** On
Android, a start that finds the manager's ticker idle gets the ticker's first fire **inside its own turn**:
`ValueAnimator.start()` updates its listeners synchronously, so `AnimationManager.Start()` sets `_lastUpdate` and the
fire that follows inside `Ticker.Start()` ticks whatever `Environment.TickCount64` (a coarse clock, 4 ms steps there)
advanced in between. 20 of 20 idle-ticker starts fired once in the turn, for plain MAUI's `FadeToAsync` and Reactor's
`.Animate` alike; with the ticker already running, 0 of 20. Usually the fire carries no elapsed time and the model still
holds `from`; on a loaded emulator (four busy loops inside it) plain `FadeToAsync`'s model held 0.9808 at the end of
its turn (12 ms of a 500 ms fade). So (b) holds on Android in its tick form: the start writes `from`, and the model at
the end of the turn holds the latest value MAUI's tick wrote there. `Animate_Channels` checks that form (§3.12.6).

**C4 A write during an app animation.** A plain write of 0.5 at 300 ms into `FadeToAsync(1→0)` is overwritten by the
tween's next tick on every device (Apple platforms show 0.5 for one frame), and the animation ends at 0. Aborting the
handle first shows 0.5 from the next frame on, and it stays. S9 is needed as designed.

**C5 Cancellation.** `AbortAnimation`, `CancelAnimations` and a token cancelled on or off the UI thread all complete the
task synchronously with `true`, write nothing (0 mapper calls) and leave the value where it was; the ticker stops within
50 ms. A second same-handle `FadeToAsync` completes the first with `true`. The prototype under `"FadeToAsync"` completes
the app's task with `true` at its start (S8); the app's start makes MAUI invoke the prototype's `finished(1, true)` with
no final callback before it (the `AppTookOver` signature, S7).

**C6 Managers.** The manager is the window's (`MauiContext`'s scope) for an attached Controls view and for a direct view's
handler context. A Controls view with no handler and no parent resolves to the **application's** manager, a different
ticker: Reactor takes the manager from the view's handler context, and waits for the handler (S4). Losing the handler
mid-tween (`DisconnectHandler`, removal from the layout, Reactor's unmount) throws nothing; the tween keeps writing to the
view (about 30 writes), finishes normally, and the ticker stops (S11).

**C7 Direct views.** A write of a new value maps once on a Controls view; a direct view maps each remap (so the driver
compares before remapping). A write costs 18–57 µs on the Apple simulators and Mac, 2–3 µs on the Android emulator, with
no difference between the registries beyond noise. Under `DirectViewHost` and as a direct child, a translation written in
the mount's turn is identity in the model until the first arrange on Apple platforms (C3 (b)) and present at once on
Android; after layout it is 30 everywhere.

**C8 Ghosts.** In VStack, HStack, Grid, FlexLayout and AbsoluteLayout, plain MAUI and both registries, on all four
devices:

- siblings kept their frames for the whole fade, and moved (except in AbsoluteLayout) once the ghost was removed;
- **Controls ghosts:** `InputTransparent` with the layout's cascade sends taps at the ghost's button and label to the
  layout beneath (iOS hit-test; Android dispatched touches reach no click handler); `ExcludedWithChildren` plus the
  platform flag hide the ghost's label and button from the in-process proxies; `Unfocus` of a focused `Entry` inside
  it clears the first responder (Apple) and focus and the IME (Android);
- **direct ghosts: a direct layout doesn't cascade transparency.** With only the root's field written, taps still reach
  the ghost's direct button. Written to every direct descendant as well (4d-1's effective transparency, §2.11.2), taps
  reach nothing, including in a FlexLayout where the ghost is represented by its bridge. **E9 is built that way.**
  Accessibility hiding through the root's platform view covers direct descendants without it;
- a replacement beside the ghost is tappable, focusable (its `Entry` takes focus and the keyboard) and listed.

VoiceOver and TalkBack weren't run by hand here; the proxies above are the evidence.

**C9 Removal.** A `NavigationPage` pop and Reactor's unmount (both registries) mid-tween throw nothing; the tween writes
about 30 more values to the removed view, finishes, and the ticker stops. A window close wasn't characterized (the test
app opens no second window: `OpenWindow` timed out on Mac Catalyst). A Shell tab switch wasn't run.

**C10 Cells.** Scrolling 200 items programmatically for 3 s, plain MAUI with `FadeToAsync` enter fades on every bound
cell, against the same scroll without: Mac 12 against 13 long frames; iPhone 3 against 3; **Android 24 against 0 (max
117 ms)**. On the emulator, MAUI's own enter fades during a scroll already exceed premise 8's fling budget (≤ 2 long
frames per second more); Reactor's enters run on the same Tweener, so that budget is at risk there. A cell recycled
mid-tween couldn't be produced in 700 ms on any device (the cell scrolled away kept its item), and its tween kept writing
to it.

**C11 Reduced motion.** iPhone with Reduce Motion set before launch: `SystemEnabled` false; `FadeToAsync` completes
synchronously with `true`; the driver's generation settles inside `Animate` (`callback(0)`, `callback(1)` twice,
`finished(1, true)`), the start barrier's premise; a core `Animation` added then is ignored (no step, never finished).
Toggled mid-tween through the simulator's defaults (570 ms to arrive): MAUI force-finishes to the final value, the
driver's final callback runs and its `finished` reports `true`. Android: `animator_duration_scale` 0 mid-tween arrives in
118 ms with the same force-finish; 0.5 and 5 leave `SystemEnabled` true and durations unchanged (500 and 514 ms);
battery saver doesn't disable animators on the emulator. Mac Catalyst's host setting wasn't toggled (opt-in).

**C12 Cost.** Per tween per tick, the driver at `rate: 16` against MAUI's own call over the same views: Mac 30.5 against
30.1 µs (100 opacity tweens), iPhone 41.9 against 29.8, iPad 19.2 against 17.8 (300), Android 1.5 against 4.2. Bytes per
tick match MAUI's (both box the written double inside MAUI's property setter); `TranslateToAsync` allocates 2.4–2.7× the
driver's. **Transform tweens under a parent with 300 children run at about 40 fps on the Apple platforms, MAUI's own
`TranslateToAsync` included** (opacity stays at the panel's rate): a transform write costs a native layout pass of the
parent there. G1 holds on MAUI's managed side (no measure is invalidated); the native cost is recorded, not designed
around.

**C13 A theme switch mid-tween.** Over 300 themed labels on both registries: the switch takes 2–47 ms; the tweening
subject's opacity is mapped 0 times during it; the new colours land in the first frame after it; the tween catches up on
its next tick.

**C14 Exceptions.** A mapper that throws on the third opacity mapping: under `FadeToAsync` the exception escapes MAUI's
ticker callback (caught only by the probe; unguarded it would reach `CADisplayLink` or `ValueAnimator`), and the property
stops taking writes; under a core `Animation` it is swallowed and the animation finishes; the guarded driver catches it
in its callback and nothing escapes.

**C15 Springs.** For ζ ∈ {0, 0.05, 0.5, 0.8, 1, 1 ± 10⁻⁷, 2, 20}, period 0.4 s, length 1.2 s at `rate: 1`, the driver's
samples follow the closed form at the ticker's wall-clock times within 0.1–2 units of a 100-unit move (the frame's
timing, not the formula; median below 0.8); Tweener time tracks wall time within 1–8 ms.

**C16 Geometry.** On both registries and all four devices: a tap at a translated button's presented centre reaches it, and
at its layout centre doesn't; scaled and rotated buttons are hit at their centre; a child translated out of a clipped
parent isn't hittable; a direct child represented by a bridge is hit where it is presented. Accessibility frames follow
the presentation on Apple platforms and for translation and scale on Android; **Android's accessibility bounds ignore
rotation** (the unrotated box), recorded as a platform limit. A sibling's arrange mid-tween keeps the presented
translation on every frame, except one frame on the iPhone's direct registry that read identity (1 of 12; not seen on
Mac, iPad or Android, nor on the Controls registry); `Geometry_Presented` repeats it after the build. A transformed
parent's child was occluded by the next row on Apple platforms (z-order, not geometry).

**C17 MAUI's reentrancy.** Both hazards reproduce in plain MAUI on all four devices: (a) a same-handle start from inside
the **final** callback invokes the old `finished` twice (`(1, true)`, then `(1, false)`) and orphans the new animation (no
step after its synchronous start, no `finished`, `AnimationIsRunning` false); the same start from the last update
callback doesn't. (b) An app `finished` that restarts its handle when cancelled keeps one `AbortAnimation` looping (five
restarts, capped by the test).

**What this decides.** No design premise is contradicted: the reentrancy hazards are as predicted, exits stay in their
layouts with siblings unmoved, and a Controls ghost is isolated by MAUI's cascade. Refinements built in: D3's rate 16
(C1, C12); oracle (b) read at the first arrange for transforms on Apple platforms (C3); a direct ghost's transparency
written to its direct descendants (C8); the window's manager from the view's handler (C6). Risks carried to the gate:
the Android fling budget (C10), transform cost under large parents (C12), Android's rotated accessibility bounds (C16),
and the iPhone direct arrange frame (C16).

### 3.2 What WinUI has, and what moves to the core

**WinUI's API, and what it does as built.** This is the source of truth for names:

| Feature | WinUI API | Semantics as built |
|---|---|---|
| Curves | `Curve.Spring(0.8f, 0.05f)`, `Curve.Ease(ms, Easing = default)`, `Curve.Linear(ms)`; `SpringCurve`, `EaseCurve`, `LinearCurve`; `Easing`, a cubic Bézier with presets (`Animation/Curve.cs` 7–42) | Compositor springs and key frames (`AnimationHelper.cs` 216–270, 438–493). `default(Easing)` is linear. The factories don't validate their arguments |
| Implicit | `.Animate<T>(Curve, AnimateProperty = All) where T : Element` (`ElementExtensions.cs` 3303–3305) → `Element.AnimationConfig` (`Element.cs` 227–231) | Mount writes don't animate (`Reconciler.Mount.cs` 187, then 243–244). A later change goes through `SetOrAnimate`/`ResolveCurve`: the ambient curve first, then the config (`AnimationHelper.cs` 495–507; `Reconciler.cs` 7088–7130). A clear is immediate. Implicit `Offset` also animates **layout** moves (`Reconciler.cs` 5728–5732). The `properties` filter is honoured only where `respectPropertyFlags` is set (`AnimationHelper.cs` 504–505); a direct change animates every channel. Not verified on Windows |
| Enter and exit | `.Transition<T>(Transition, Curve? = null)` (`ElementExtensions.cs` 3315–3317); Fade, Slide, Scale, `+`, `\|`, `Enter`/`Exit` (`Transition.cs` 9–85) | The default curve is `Ease(300, Decelerate)`. The ambient curve overrides an explicit one (`Reconciler.cs` 5778–5781, 5802–5805), against spec 014's text. Fade animates 0 → 1 on the composition visual (5855–5871); Slide moves 40 px (5873–5898); Scale goes from `from` × rest (5900–5918). **Exit is deferred**: the control stays in the panel, and removal, `UnmountAndPool` and so cleanups run at the batch's completion (4827–4850). A replacement re-inserts the old control after the new one (4928–4970). Exiting controls are tracked (4777–4820) and skipped by the shared diff (core `ChildReconciler.cs` 108–127, 480–496) |
| Explicit | `AnimationScope.WithAnimation(Curve?, Action)`, `WithAnimationAsync` (`AnimationScope.cs` 28–36, 63–82) | A `[ThreadStatic]` scope, captured at `RequestRender` (last writer wins, `ReactorHost.cs` 903–906) and pushed around the next reconcile (1271–1305), where every change animates. `null` doesn't suppress `.Animate`. `WithAnimationAsync` ends its batch before the deferred render runs (not verified on Windows) |

**What moves.** Into `Microsoft.UI.Reactor.Core.dll`, namespace `Microsoft.UI.Reactor.Animation`, in
`src/Reactor.Core/Animation/`:

- the curves: `Curve`, `SpringCurve`, `EaseCurve`, `LinearCurve`, `Easing`;
- the transitions: `Transition` and its six records, `Edge`, `ElementTransition`;
- `AnimateProperty` and `AnimationConfig`.

They reference only `System`, so `NeutralCoreBoundaryTests` holds. `ElementTransition`'s internals stay internal; the
core's `InternalsVisibleTo` already lists both renderers (`Reactor.Core.csproj` 32, 47).

**How WinUI stays compatible.**

- **Type forwards.** Sixteen `TypeForwardedTo` entries go in `src/Reactor/TypeForwards.cs`.
- **API index.** The index already emits the core's public types (`ApiIndexGenerator.cs` 81–85, 394). Compatibility is
  checked against the **pre-move baseline**, not by regenerating the file (§3.7, R10).
- **Docs.** One template path changes (`animation-pipeline.md.dt` 84); that topic is recompiled, and its output must be
  identical.
- **Behaviour.** No WinUI behaviour changes, and that includes the three as-built points above (§3.10).

**What stays per renderer.**

- **`AnimationScope`.** WinUI's uses Composition, and a static class can't be split across assemblies. The MAUI
  renderer declares its own with the same full name and members (spec 901 §13.1's precedent).
- **The time functions** (Bézier, spring) are MAUI-side by §2.2's rule.

### 3.3 API

```csharp
// Shared core, moved unchanged: Curve, SpringCurve, EaseCurve, LinearCurve, Easing, Transition (+ records), Edge,
// ElementTransition, AnimateProperty, AnimationConfig. Namespace Microsoft.UI.Reactor.Animation.

namespace Microsoft.UI.Reactor.Maui;

public sealed record ViewModifiers
{
    // … existing members …
    public AnimationConfig? AnimationConfig { get; init; }       // WinUI's name; set by .Animate
    public ElementTransition? ElementTransition { get; init; }   // WinUI's name; set by .Transition
}

public static class ViewElementExtensions
{
    /// <summary>Animates later changes of opacity, translation, scale and rotation. Offset is translation; CenterPoint has no MAUI channel.</summary>
    public static T Animate<T>(this T element, Curve curve, AnimateProperty properties = AnimateProperty.All) where T : ViewElement;

    /// <summary>Plays the enter side at mount, and the exit side when the view leaves a layout with a list of children.</summary>
    public static T Transition<T>(this T element, Transition transition, Curve? curve = null) where T : ViewElement;
}

namespace Microsoft.UI.Reactor.Animation;   // in Microsoft.UI.Reactor.Maui.dll

public static class AnimationScope
{
    public static Curve? Current { get; }
    public static bool HasScope { get; }
    public static void WithAnimation(Curve? curve, Action action);
    /// <summary>Completes when every tween of the renders this scope caused has settled (§3.4.8). Never faults or cancels.</summary>
    public static Task WithAnimationAsync(Curve? curve, Action action);
}

public sealed record MauiEaseCurve(TimeSpan Duration, Microsoft.Maui.Easing Easing) : Curve;

public static class MauiCurves
{
    extension(Curve) { public static Curve Ease(int durationMs, Microsoft.Maui.Easing easing); }
    public static Curve Ease(int durationMs, Microsoft.Maui.Easing easing);   // the fallback if the extension doesn't resolve (§3.7)
}
```

**Global usings.** The package's global usings gain the aliases `Curve`, `Transition`, `Edge`, `AnimateProperty` and
`AnimationScope`. They don't import the namespace and don't alias `Easing`: MAUI's implicit `using Microsoft.Maui`
already declares one (CS0104).

**Ports, mapped:**

| Port pattern | Reactor |
|---|---|
| A scrim (PointOfSale) | `.Opacity(open ? 0.8 : 0).InputTransparent(!open).Animate(Curve.Ease(800, Easing.CubicOut))` |
| An off-screen panel (PointOfSale) | `.TranslationX(open ? 0 : width).Animate(Curve.Ease(800, Easing.CubicOut), AnimateProperty.Offset)`. `Transition.Slide` moves only 40 units |
| A needle (WeatherTwentyOne) | `.Rotation(angle).Animate(Curve.Ease(50, Easing.SpringOut))` |
| An awaited sequence (WeatherTwentyOne) | `await AnimationScope.WithAnimationAsync(Curve.Ease(200), () => setOpacity(0)); …`, or unchanged through a ref |
| A win effect, tile move, storyboard (WordPuzzle, PointOfSale) | Unchanged MAUI calls through a Controls ref (spec 904 §2.5) |

### 3.4 Rules

#### 3.4.1 Channels and the driver

- **D1. Channels.** Four channels: opacity, translation, scale and rotation. They are already look descriptors
  (`LookProperty.cs` 222–228). `AnimateProperty` maps `Offset` to translation; `CenterPoint` maps to no channel and
  isn't reported. Nothing else animates.
- **D2. The driver is MAUI's Tweener, with a linear easing (R5).** A tween is
  `AnimationExtensions.Animate<double>(animatable, handle, transform: t => t, callback, rate, length,
  easing: Easing.Linear, finished, repeat: null, animationManager)` (`AnimationExtensions.cs` 172–187). Reactor's
  **one guarded callback** evaluates the curve at the linear time `t`, interpolates and writes, inside one `try`
  (§3.4.7). MAUI's `finished` is wrapped the same way.
  - **The handle.** On a Controls view, `animatable` is the `VisualElement` and `handle` is MAUI's name for the
    channel: `"FadeToAsync"`, `"TranslateToAsync"`, `"ScaleToAsync"`, `"RotateToAsync"` (`ViewExtensions.cs` 30–38).
    On a direct view, `animatable` is a Reactor token, and the manager comes from the view's handler context.
  - **Why not a core `Animation`.** It is force-finished without `Finished` (⟨C11⟩).
  - **Why not linear time for the final value.** `HandleTweenerFinished` passes the un-eased value to the final callback
    (`AnimationExtensions.cs` 349, against 385). With linear easing both are `t`, so Reactor's own evaluation is the
    only curve.
- **D3. Rate (R9).** C1 decides, from the Mac's panel and the simulators. The rate stays MAUI's `rate: 16` unless C1
  shows the panel above 60 Hz and the driver at `rate: 1` changes the presentation on every frame within C12's cost
  bound. Reactor makes no smoothness claim for 120 Hz panels unless C1 has measured one.
- **D4. The translation channel's value (R10).** It is a pair `(X?, Y?)`, mirroring `ViewModifiers.TranslationX/Y`.
  - **Animation runs on effective values.** An absent axis is 0.
  - **A one-axis change** (a set or an update) during a two-axis tween retargets the channel. The new generation runs
    from the presented `(x, y)` to `(newX, Y's target)` on the newly resolved curve. The unchanged axis keeps heading to
    its own target.
  - **A one-axis clear** (present → null) is immediate for that axis. The tween is cancelled. The axis is cleared
    (`ClearValue`, or the declared default on a direct view) before mapping. If the other axis wasn't at its target,
    a new generation tweens only that axis from its presented value. The cleared axis is fixed at its cleared value for
    the whole generation, and its value is never computed.
  - **Clearing both axes** is immediate.

#### 3.4.2 One ownership machine per channel (R2)

Each view and channel owns at most one `ChannelState`, allocated lazily: a host without animations pays a null read.

**State.**

- **Phase**: `Idle`, `Starting`, `Running`, `Held`, `Settling`.
- **Owner**: `Implicit`, `Enter`, `Exit`, `App` or `None`.
- **Generation**: a 64-bit `gen`, which only ever increases, per channel.
- **Other fields**: the binding epoch (§3.4.6); the target; the curve; the operation it belongs to (an enter, an exit,
  a batch; §3.4.5, §3.4.8); and a `settled` bit for each generation.

Every MAUI callback closure captures `(state, gen, epoch)`. A callback whose `gen` or `epoch` isn't current is
**stale**: it writes nothing, and only settles its own generation.

**Settlement reasons.** A generation settles exactly once, with one of these reasons:

| Reason | Meaning | Presentation left |
|---|---|---|
| `Completed` | The final callback ran with t = 1 and the ticker enabled | the target, written by the final callback |
| `ReducedMotion` | The final callback ran with t = 1 and `SystemEnabled` false: the Tweener's `FinishImmediately` or `ForceFinish` (`Tweener.cs` 51–63, 162–185) | the target |
| `Superseded` | Reactor replaced it: a retarget, or an enter replaced by an exit | whatever the successor starts from |
| `Cancelled` | Reactor stopped it for an immediate write, a clear or a rebind | whatever the immediate write puts there |
| `AppTookOver` | MAUI aborted it, and Reactor hadn't: the app started a same-handle animation, or called `AbortAnimation`/`CancelAnimations` | the value at cancellation (`Held`) |
| `Teardown` | Its view, root or window went away | nothing more is written |
| `Failed` | A guarded callback threw (§3.4.7) | the target, written once on a best-effort basis |
| `Watchdog` | Not settled by `length` + max(`length`, 500 ms): MAUI lost the animation (§3.4.3) | the target **only when ownership is proven** (a direct view's override is still this generation's); otherwise nothing is written (F5) |

**Telling the reasons apart.** Before Reactor itself calls `AbortAnimation`, it records `(gen, reason)` in
`state.aborting`. In the wrapped `finished`:

- `aborting` is set → that reason;
- otherwise, the final callback for this `gen` ran in this dispatch → `Completed` or `ReducedMotion`, read from the
  manager's `Ticker.SystemEnabled`;
- otherwise → `AppTookOver`, because an abort's `finished(1.0, true)` runs without the callback
  (`AnimationExtensions.cs` 252).

**Events and transitions.** Precedence is top to bottom; a teardown or rebind beats everything.

| Event | Transition |
|---|---|
| Teardown (view, root or window gone) | Mark `Teardown`, abort the animation with no write, then `Idle`. A ghost's teardown follows §3.4.5 |
| Rebind (§3.4.6) | `Cancelled`; the epoch moves on; every channel of every retained host is force-established (F2) |
| Exit starts (§3.4.5) | **S1.** Every channel of the exit: any `Starting` or `Running` generation is `Superseded`. A new `Exit` generation runs **from the current presentation** (an enter interrupted part-way starts its exit where it is). Channels outside the exit keep their running tween, which is aborted at finalization |
| An exiting node's declared change | none: an exiting node takes no reconciliation |
| Applied value → unset (clear) | **S2.** `Cancelled`; then the immediate clear (direct views: the override is removed first, §3.4.4) |
| Applied value changes, curve resolves to `c` | **S3.** Curve resolution: the commit's ambient curve, else the config's curve if `Properties` names the channel, else none. If the change is a mount, a rebind or an exit, or there's no handler: none. **With `c`:** a running generation is `Superseded`, and a new `Implicit` one starts from the presentation (velocity isn't kept). An `Enter` being retargeted keeps owner `Enter` with curve `c`, or the enter's own curve if `c` is none and the change is only to rest. **Without `c`:** `Cancelled`, then the immediate write |
| `.Animate` removed, or `Properties` narrowed (configuration removed) | **S5.** No effect on a running tween, which keeps going to its target; only future changes stop animating. A change in the same render follows S3 with the new configuration |
| Applied value unchanged | nothing. A tween in progress continues, and nothing is written (S6) |
| Enter (§3.4.5) | **S4.** At mount, after the parent's native children have been synchronized: write the start state relative to rest, then start an `Enter` generation. With no handler, the start state is written and the generation starts on `HandlerChanged` |
| MAUI aborts without Reactor | **S7.** `AppTookOver` → `Held(App)`: no write. A declared change then follows S3 from the held presentation |
| Reactor starts, and the app's same-handle animation is aborted by MAUI | **S8.** The app's task completes `true`, as a second `FadeToAsync` would; Reactor owns the channel |
| A declared change while an app animation may run | **S9.** Before the write (animated or immediate), Reactor calls `AbortAnimation(handle)` on Controls views. Only a changed applied value does this; an unchanged render aborts nothing. Declared and app values then follow "latest starter wins" (§3.4.3's guarantee) |
| Reduced motion | **S10.** A start with `SystemEnabled` false settles `ReducedMotion` **during** `Animate` (the barrier below). A runtime switch force-finishes running generations: final values, then `ReducedMotion` |
| Handler lost mid-tween | **S11.** Writes go to a view with no handler. The generation settles normally; the native view's release follows §3.4.5 ⟨C6⟩ |

**S6, echo and the reconciler.**

- Every write by a tween runs inside the root's echo scope (`WriteSuppressed`). No channel is a controlled value or
  watched (`ReactorRoot.cs` 1546–1547 filters `IsEnabled`), so nothing is reported.
- The reconciler never restores a channel from the native view. Controls handlers diff applied against applied
  (`ViewHandler.cs` 168–174). Direct views compare the **declared** fields (§3.4.4).
- Look patches go through the same plan-and-start hook as ordinary updates: `ReactorRoot.cs` 523–526,
  `RefreshEnabling` 1619–1640, `RestyleMembers` 1797–1816, `ThemePass` 1819–1867, `Look.Patch` (`ThemeSource.cs`
  188–206).
- A theme, style or Disabled pass animates a channel only under the host's **own** `.Animate` (S3 never applies the
  ambient curve in a pass). Colors never animate.

**The start-registration barrier.** Starting generation *g* runs these steps:

1. `state.gen = g; phase = Starting`. Any older generation is marked `Superseded` in `state.aborting`.
2. On Controls views, the S9 abort.
3. `Animate(...)`. Inside it, MAUI aborts the old entry, synchronously invoking stale `finished` callbacks, which
   settle their own generations. It then calls the callback with `t = 0`, which writes `from`. It may then finish at
   once (reduced motion), invoking *g*'s final callback and `finished` synchronously: these are recorded as
   **settled-during-start**.
4. After `Animate` returns: `phase = Running`, or, if *g* settled during start, *g*'s settlement is processed now
   (the operation aggregates, and a ghost may finalize).

Nothing settled during start is acted on inside MAUI's call stack (§3.4.3).

**Compound operations: a manifest, then a seal (F3).** An enter, an exit or a batch's contribution from one commit
is an **operation** holding a set of `(channel, gen)` entries.

1. **Manifest first.** Before any channel starts, the operation allocates and registers **every** entry it will start.
   That means every channel of every exit or enter root, generations assigned, each entry `Pending`. The operation is
   `Open`.
2. **Starts.** Each channel then starts through the barrier. Under reduced motion, a channel can settle **inside** its
   own `Animate` call (`Tweener.cs` 162–168). It settles its entry, and that alone can't complete the operation,
   because the operation is still `Open`.
3. **Seal.** After the last start returns, the operation is `Sealed`. A start that throws settles its entry as
   `Failed` before the seal.
4. **Completion.** The operation completes once it is sealed **and** every entry has settled, whatever the reasons.
   The completion is processed after MAUI's stack unwinds (R-1), and exactly once (a `Completed` bit).
   - **Enters and batches** don't distinguish reasons.
   - **An exit** finalizes on `Completed`, `ReducedMotion`, `Superseded`, `AppTookOver`, `Failed` or `Watchdog`. A
     `Teardown` is finalized by the teardown itself.
   - **The app's ref.** An `AppTookOver` on an exit channel happens only through the app's ref, which stays bound
     during the exit (§3.4.5); the exit stops waiting for that channel.
   - **An empty manifest** (every channel already at its target) is sealed and complete at once.

#### 3.4.3 MAUI's reentrancy, and the guarantee's limits (R2)

**R-1. Reactor never starts or aborts a MAUI animation from inside a MAUI callback.**

- Every Reactor callback (step, final, `finished`, `HandlerChanged`) sets `inDriverCallback`. While it is set:
  - a requested start or abort is queued;
  - an exit finalization is queued;
  - `ExitTransaction` does **not** drain theme passes, input settling or queued work.
- Every root drains the queue **after MAUI's callback unwinds**, through a post to its scheduler. A queue that is
  still non-empty after eight drains is reported once and its starts are written immediately.

This blocks C17 (a): a theme pass drained from a final write installs a replacement that MAUI's line 363 then deletes.

**R-2. Exactly once.** `settled[gen]` guards every settlement, so a second `finished` for one generation (C17 (a)'s
double invocation) is ignored. `ExitState` (§3.4.5) guards finalization.

**R-3. The watchdog writes only what it owns (F5).** An orphaned generation (C17 (a) caused by app code) would never
settle, so each generation has a deadline. On expiry it settles as `Watchdog`, and one report goes out per view. The
stale MAUI entry is left alone: no abort, since its key may belong to someone else.

- **It writes the target only when ownership is proven:** on a direct view whose override is still this generation's
  (`Presented.gen == gen`). Only Reactor's private token can animate a direct view.
- **On a Controls view, ownership can't be proven,** because the app's writes and animations aren't observed. It
  writes nothing and leaves the presentation as it is.

An exit still proceeds: its operation counts the `Watchdog` entry as settled, so finalization runs and exits always
end. A later declared change follows S3 from the presentation.

**R-4. The guarantee's limits.**

- **"A declared change wins" (S9)** holds against app animations that don't restart themselves while they are being
  cancelled. If app code restarts a same-handle animation synchronously from its own completion, MAUI's
  `AbortAnimation` loops for as long as the app keeps restarting (`AnimationExtensions.cs` 243–253). Reactor's single
  abort per change can't prevent that, and it is documented.
- **An app that restarts asynchronously** (after an `await`) is the latest starter and wins: the declared value shows
  until then.
- **App code started inside MAUI's own callbacks** (a `FadeToAsync` continuation running inline, since MAUI's
  `TaskCompletionSource` doesn't run continuations asynchronously) can orphan its own animations. Reactor's watchdog
  covers only Reactor's.

#### 3.4.4 Direct presentation and geometry (R3)

**Presentation overrides.** `DirectView` gains, per channel, `Presented: (value, gen)?`. `IView.Opacity`,
`TranslationX/Y`, `Scale` and `Rotation` return the presented value if there is one, else the declared one, and
`ApplyModifiers` compares **declared** fields only. Today it compares the single field (`DirectView.cs` 191–196), so a
re-render would snap the view.

- **P1. Retargeting keeps the presentation.** The new generation adopts the override (`gen` updated) without changing
  its value; the next tick moves it.
- **P2. An immediate write or clear** cancels the generation and **removes the override before mapping**, so the remap
  shows the declared value.
- **P3. Completion** removes the override only if `Presented.gen == gen`, and doesn't remap when it equals the declared
  value. **Exits are the exception (F4).** An `Exit` generation's completion keeps its override, at the exit's final
  value. The override is owned by the ghost and removed only when that exit root's native is detached (E4) or
  released (E12). So between the completion and the queued detachment:
  - a tick of another channel on the same view leaves the exit's presentation alone (a remap of rotation doesn't touch
    scale, and the transform is rebuilt from `IView` values, which still report the exit's scale);
  - an arrange leaves it alone too (`MappingFrame` and `UpdateTransformation` read the overrides).

  On Controls views, the exit's final values are the bindable properties' values, which nothing rewrites, because the
  ghost takes no reconciliation.
- **P4. A cancellation not followed by a write** (`AppTookOver`, or a `Teardown` that keeps the view) keeps the value
  the presentation had at cancellation, as `Held`. The next declared change replaces it.
- **P5. Writes before the handler exists** (an enter's start state) set `Presented`. The handler's connect maps it.

**Controls views** have only one value per property. The start writes `from` synchronously after the handler's write
in the same turn (S4, ⟨C3⟩). Cancellation leaves the property where it was (MAUI writes nothing on an abort), which is
P4's equivalent.

**The geometry contract.**

- **G1. Layout doesn't move.** Transforms don't change layout allocation: no channel write invalidates measure or
  arrange, on either registry (today on direct views as well: `DirectView.cs` 191–196 sets no `measure`).
- **G2. Input and accessibility follow the presentation.** Native hit-testing and accessibility frames follow what is
  shown, transforms included, as UIKit and Android do ⟨C16⟩. A tap at the presented position reaches the view; a tap at
  its layout position doesn't, unless it is presented there too.
- **G3. Clipping isn't bypassed.** A child translated outside a clipping parent isn't hittable outside the clip
  ⟨C16⟩.
- **G4. An arrange mid-tween keeps the presentation.** The presented transform is re-applied from `IView` values
  (presented values on direct views), so the next frame keeps it ⟨C16⟩.

#### 3.4.5 Exits: the Exiting state (R1, R8)

WinUI defers removal and cleanup to the exit's end (`Reconciler.cs` 4827–4850), and 4d-2 matches it.

- **E1. Which nodes exit.** The shared diff removes a child **node** (core `ChildReconciler.cs` 122–131), which may be
  a wrapper (component, function, memo, group, provider, boundary, styles) with any number of native roots. Reactor
  walks the wrappers down to the node's **top-most host nodes** (the native roots, as `CollectNatives` does).
  - **Exit roots**: native roots whose element has an exit side **and** whose parent host keeps a list of children
    (`ChildrenStrategy.List`).
  - **Plain roots**: the other native roots.
  - **No exit roots**: the node is removed and unmounted immediately, as today.
  - **Otherwise**, the removed node enters **Exiting**.
- **E2. What Exiting means.**
  - **Marking.** The node and its subtree are marked `Exiting` (a one-time walk). It stays in its parent's node
    children (`ChildHost.IsExiting`, `HoldsExitingControlIn` and `HasExitingControls` are implemented; today they are
    stubs at `ReactorRoot.cs` 850–866).
  - **Natives.** The exit roots stay in the parent's native list at their slots. Plain roots are **detached** from the
    native list now (they disappear at once, as without a transition), but stay mounted logically. Each detached native
    goes into the ghost's **detached ledger** (E12).
  - **No reconciliation.** The shared diff skips the node (core `ChildReconciler.cs` 108–127, 480–496). `MarkDirty` on
    an exiting node is ignored (the check moves before `ReactorRoot.cs` 243's early return). Provider changes, theme,
    style, Disabled and default passes skip it. The ghost keeps the look it had.
  - **No input** (E9). Controlled values inside it aren't written, restored or reported (`Live` is null for an exiting
    node).
  - **Still mounted.** Component state, effects, refs and subscriptions are **not** cleaned up yet (WinUI's timing). A
    ref to a ghost still names its view.
- **E3. Exit channels.** Each exit root starts its exit generations (S1) on the curve: ambient, else the transition's
  curve, else `Ease(300, Decelerate)`. The node's operation is the set of every exit root's generations.
- **E4. Completion order.**
  1. As each exit root's generations settle, that root's native is removed from the parent's native list and entered
     in the ghost's detached ledger (E12); its exit presentation is kept until then (P3). This is queued (R-1), and
     drained in the order exits started, with one native sync per parent host per drain.
  2. When the **last** root has settled, the node is **finalized** (E5).
- **E5. Finalization: a new path, exactly once.** `ExitState` goes `Exiting → Finalizing → Done`, and only the first
  caller proceeds. Today's `Unmount` returns early for an unmounted node and `NoteRemoved` skips one
  (`ReactorRoot.cs` 913–916, 982–985), so finalization uses a path of its own:
  1. abort every generation of every view in the subtree (`Teardown`);
  2. remove the node from the parent's node children, if it's still there;
  3. `NoteRemoved(node)` while it isn't yet `Unmounted`. For an exiting node, `CollectNatives` collects only the
     natives **still attached** (exit roots not yet detached) and skips every native in the ledger;
  4. `Unmount(node, errors)`, which runs children first, then cleanups, enrolments, refs and `handler.Unmount`;
  5. synchronize the parent host's natives;
  6. `ReleaseRemoved()`, then **release the ledger** (E12).

  These run inside a transaction and, after R-1, not in a MAUI callback. Errors are collected and reported like
  teardown errors.
- **E6. The parent dies first.** The parent's `Unmount` recurses into its children, ghosts included. For each `Exiting`
  child it enters finalization: E5 step 1, step 4, and the ledger's release (E12). The parent's own `NoteRemoved`
  covers only the natives still attached under the parent's native. A late completion finds `Done` and does nothing.
  Root and window teardown, an error-boundary fallback, hot-reload remounts and cell retirement or rebind (§3.4.6) take
  the same path.
- **E7. MAUI removes the views** (a pop, a tab switch, a window close): the Reactor tree is unmounted through E6, or
  later through `ReactorPage.Unmount()`. Until then, writes go to views without handlers. The watchdog bounds any
  generation whose ticker stopped with its window ⟨C6, C9⟩.
- **E8. Keys and moves.**
  - **A returning key.** A key re-added during its exit mounts a **new** node. The diff's keyed map skips exiting nodes
    (core `ChildReconciler.cs` 480–496), and `TryGetMountedKey` is never asked about one, so ghosts are never revived.
    The new node is inserted at its slot, and the ghost keeps its own.
  - **A replacement** (`CanUpdate` false) inserts the new node and puts the ghost right after it (WinUI's shape,
    `Reconciler.cs` 4928–4970).
  - **Keyed moves** move live nodes only. A ghost never moves: its index shifts as live nodes are inserted, removed or
    moved around it, and the native sync moves only what changed (`ChildrenStrategy.SyncList`).
- **E9. Ghost isolation: one ghost-wide operation (R8)** at exit start, on every exit root:
  - **Input.** `InputTransparent = true` with the cascade (Controls: `SetValue`, as layouts cascade by default; direct:
    the field and a remap). A direct root represented by a bridge also writes the bridge's own transparency
    (`ReactorBridge.WriteOwn`, §2.11.2), so bridged Controls descendants are covered ⟨C8⟩.
  - **Accessibility.** On Controls roots, `AutomationProperties.ExcludedWithChildren = true`. On every exit root's
    platform view, iOS and Mac Catalyst set `AccessibilityElementsHidden = true` and Android sets
    `ImportantForAccessibility = NoHideDescendants`. Then iOS posts `UIAccessibility` `LayoutChanged`, and Android sends
    `TYPE_WINDOW_CONTENT_CHANGED` on the parent ⟨C8⟩.
  - **Focus handoff.** If the platform's focus (first responder, or `FindFocus()`) is inside the ghost, Reactor
    unfocuses that view, which dismisses the keyboard, and lets the platform choose the next focus. Reactor doesn't move
    focus to a replacement.
  - **Undone never.** Ghosts aren't reused, so finalization releases them as they are.
- **E10. Exit roots in a ghost only.** A ghost's descendants that have their own exit sides don't exit separately: the
  ghost's exit is the only one.
- **E11. Hosts with a single child or with slots** (`Border`, `ScrollView`, `ContentView`, pages, Shell) remove at
  once.
- **E12. The detached ledger (F1).** Every native a ghost has taken out of the native tree but not yet released is
  recorded in that ghost's ledger, with a `released` flag. That covers plain roots detached at exit start (E2) and exit
  roots detached at their own completion (E4).
  - **Why the ledger is needed.** `CollectNatives` stops at the top-most host of a subtree (`ReactorRoot.cs` 982–986,
    1113). Releasing an ancestor disconnects only the natives still in that ancestor's native subtree
    (`RemovedViews.Release`). So nothing reaches a native that was detached earlier.
  - **Releasing it.** The ledger is released **exactly once per native** by whichever comes first:
    - the ghost's own finalization (E5 step 6);
    - ancestor teardown (E6), meaning any ancestor's `Unmount` that reaches an `Exiting` node, the root's or window's
      teardown, an error-boundary fallback, or a cell's retirement or rebind.

    Each entry is handed to the registry's `ReleaseNative`. Its override is removed and its handler disconnected. A
    failure is reported like a teardown error and doesn't stop the others. The flag makes a second release a no-op.
  - **Backstop.** Each root keeps the set of ghosts with a non-empty ledger, which its own teardown drains.

#### 3.4.6 A rebind is an ownership reset (R4)

A cell's root renders a different item on the same tree (A→B with `ReuseItemTrees`, or a recycled cell rebound).
**Before any equality check** of the rebind commit:

1. The root's **binding epoch** moves on.
2. Every generation in the root's subtree is cancelled: Reactor's own (`Cancelled`) **and** the app's, through
   `CancelAnimations()`-equivalent aborts of the four handles on each Controls view. Pending enters are dropped. Ghosts
   are finalized (E6).
3. **Force-establish all four channels on every retained host (F2)**, whatever its Reactor animation history.
   Animations the app started through a ref leave no Reactor trace, so history can't decide.
   - **Controls views.** For each channel, the commit writes B's applied value even if it equals the previous applied
     value: `SetValue`, or `ClearValue` when unset; both translation axes. A `SetValue` equal to the current native
     value is a no-op in MAUI, so this costs a comparison when nothing drifted.
   - **Direct views.** Overrides are removed (P2), and each channel is remapped once if it had an override or differs
     from its declared field.
   - **Which hosts.** Hosts the rebind mounts fresh are already established by their mount; every retained host is
     force-established.

Then B is applied **immediately**:

- no implicit animation in the commit;
- no enters for nodes the rebind mounts, nested mounts included;
- no exits for nodes it removes.

Callbacks from the old epoch, arriving late (posted completions, watchdog expiries), are stale.

#### 3.4.7 Errors (R5)

- **Guarded points.** Every Reactor-supplied delegate MAUI calls is wrapped: the step (curve evaluation,
  interpolation, write), the final write, `finished`, the `HandlerChanged` start, and the drain. So is every call
  Reactor makes into MAUI: `Animate` (which inside runs the abort of the previous key, `callback(0)` and
  `Tweener.Start`), `AbortAnimation`, and `CancelAnimations` for a rebind.
- **On an exception:**
  1. The generation settles `Failed`. If the view is live and the failure wasn't in the write itself, the target is
     written once, guarded.
  2. Aborting the MAUI animation is queued (R-1).
  3. The exception is queued for the error boundaries.
  4. **After MAUI's callback unwinds**, the drain posts `HandleChildError(host)`. A ghost reports to its parent host;
     a finalized node reports to its former parent, or to the root's `UnhandledException`.
- **Reporting that itself throws** (a boundary's handler, `UnhandledException`) is caught and traced
  (`System.Diagnostics.Trace`), as `ReleaseRemoved` does (`ReactorRoot.cs` 994–1006). Nothing propagates into
  `CADisplayLink` or `ValueAnimator` ⟨C14⟩.
- **Non-finite curve output** (a `MauiEaseCurve` function returning NaN or ∞) is a `Failed` generation.

#### 3.4.8 `WithAnimation` and `WithAnimationAsync` batches (R6)

- **B1. Scopes.**
  - `WithAnimation(curve, action)` pushes `(scopeId, curve, waiter?)` onto a `[ThreadStatic]` stack.
  - `WithAnimationAsync` creates the waiter **before** `action` runs: a `TaskCompletionSource` with
    `RunContinuationsAsynchronously`, never faulted or cancelled, and separate from every MAUI `Task<bool>` (Reactor
    never awaits MAUI's tasks).
- **B2. Capture.** `MarkDirty` (`ReactorRoot.cs` 236–248) captures the stack on the **calling** thread, **before** its
  early returns for unmounted or already-dirty nodes and before posting across threads:
  - the innermost scope's curve, as the root's pending curve (last writer wins, WinUI's rule);
  - **every** waiter on the stack, outer ones included.

  Each waiter **registers the root synchronously, under the waiter's own `Lock`**, as a contribution in state
  `Captured`. This happens on the capturing thread, before `MarkDirty` returns or posts, so the association is visible
  before the scope closes. An already-dirty node still associates its waiters.
- **B3. Commit registration.** The root's next commit takes the pending curve and its `Captured` contributions. Every
  operation the commit creates (implicit, enter, exit; §3.4.2) registers its manifest with each contribution. When the
  commit ends, after every start has returned and every operation is sealed, each contribution becomes `Registered`.
  Scopes captured before one commit share it, and settle together.
- **B4. Completion: sealed, then per root (F3).** A waiter has a scope state, `Open` while `action` runs and `Closed`
  once the scope is popped. Each root it captured has a contribution, `Captured → Registered → Settled`.
  - **A contribution settles** when its root's commit has registered **and** every operation it registered has
    completed, for any reason. A retarget settles the old generation as `Superseded`, so a contribution doesn't wait for
    a successor.
  - **"At once" settles one root's contribution, not the waiter:** the root unmounts before committing; its commit
    fails before starting any tween (the error goes to the boundaries); the commit starts nothing; reduced motion makes
    every operation complete inside its starts.
  - **The waiter completes**, exactly once, when it is `Closed` **and** every contribution has `Settled`. That is
    checked under the waiter's lock whenever the scope closes or a contribution settles, so a contribution registered
    from another thread before `Closed` is always counted.
  - **A waiter that captured no root** completes when the scope closes. Continuations run asynchronously.
  - **A root A that commits and settles while `action` is still running** doesn't complete the waiter; a root B
    captured later in the same action is waited for.
- **B5. Nesting and multiple roots.** An inner `WithAnimation(null, …)` replaces the curve (no ambient) but keeps the
  outer waiters. One waiter can span several roots.
- **B6. As built (§3.12.3).** A capture is owned by the call that made it (deviation 22), and one made off the render
  thread is taken only by a commit after its marshaled work has run there (deviation 34). A child root rendering inside
  its owner's commit also counts toward the owner's waiters, whatever it captured itself (deviations 21 and 35). **A
  waiting enter** (its handler not attached yet, deviation 23) holds its operation open only until the watchdog's
  deadline for its curve (length + max(length, 500 ms)): then its waiters stop waiting, and the enter still plays,
  outside any operation, if the handler arrives later. A scope that renders into a page never attached completes at
  that deadline rather than never (deviation 38).

#### 3.4.9 Curves and springs (R7)

All of these are MAUI-side, internal and pure; the factories in the core stay unchanged and unvalidated (WinUI's
behaviour). Validation happens when a curve is turned into a time function, and a curve that fails it is
**immediate**: no tween, the target written, one report per curve value.

- **Linear and Ease.** The duration must be finite and greater than 0, or the curve is immediate. Durations are capped
  at 10 s (with a report). Bézier control points must be finite. `X1` and `X2` are clamped to [0, 1] (with a report),
  so *x* is monotonic. *x(s) = t* is solved by Newton's method with a bisection fallback, to 1e-7.
- **Conversion to MAUI's length (every curve).** MAUI's `length` is a `uint` of milliseconds, and the Tweener divides
  by it (`Tweener.cs` 124). A length of 0 would make the first progress 0/0, which is NaN. So:
  `lengthMs = (uint)Math.Clamp(Math.Ceiling(seconds × 1000), 1, capMs)`, computed in `double` after checking that
  `seconds` is finite.
  - `Math.Ceiling` never shortens a curve.
  - The time function is evaluated at `t × lengthMs / 1000` seconds, so the rounding stretches nothing.
- **`MauiEaseCurve`.** The duration rules above; non-finite output is `Failed` (§3.4.7).
- **Springs.** ζ must be finite and ≥ 0, and `Period` finite and > 0, or the curve is immediate. The natural frequency
  is ω₀ = 2π / `Period`, and the response is r(t) for x'' + 2ζω₀x' + ω₀²x = ω₀²:
  - **Underdamped** (ζ < 1 − 10⁻⁶): r = 1 − e^(−ζω₀t)(cos ω_d t + (ζω₀/ω_d) sin ω_d t).
  - **Critical** (|ζ − 1| ≤ 10⁻⁶): r = 1 − (1 + ω₀t)e^(−ω₀t). This branch avoids the cancellation in the general
    form near ζ = 1.
  - **Overdamped**: two real poles, evaluated in the form that keeps the slow pole's term exact.
- **The bounded tail: a 3 s cap on every spring (F6).**
  - **The length.** It is the time at which the envelope, |1 − r| including its oscillation bound, stays under 0.1% of
    the distance. It is computed in `double`; a non-finite or overflowing value counts as unbounded.
  - **The cap.** **Every** spring's length is capped at **3 s** before conversion to `uint` milliseconds (`capMs` =
    3000). A spring is capped when its period is so long that it barely moves, or its damping is so small or so large
    that it settles slowly. ζ = 0 is always capped.
  - **The end.** Reactor writes the exact target.
  - **The residual.** |1 − r(lengthMs/1000)| is computed for every spring and kept in the curve's diagnostics. It is
    reported once per curve value when above 0.5%. A capped spring that hardly moves (a huge `Period`) reports a
    residual near 1: it is effectively a jump at 3 s, and the report says so.
  - **Short springs.** A spring that settles in under 1 ms gets `lengthMs` = 1: one tick, then the target.
- **No normalization.** The trajectory is r(t), not r(t)/r(T): dividing by a near-zero endpoint (a truncated undamped
  spring) would explode.
- **Overshoot** is kept, except that opacity is clamped to [0, 1] on both registries.
- **WinUI equivalence is explicitly unproven.** That ω₀ = 2π/`Period` matches the compositor's spring is a hypothesis,
  measured in 4g on Windows (§3.10).

#### 3.4.10 Other rules

- **Theme switches mid-tween.** Patches of other properties land in MAUI's frame. A tween catches up on its next tick,
  since time is wall-clock ⟨C2, C13⟩.
- **Reduced motion** follows MAUI's ticker (S10). WinUI is unchanged.
- **Ref animations** work on Controls views only (`FadeToAsync` takes a `VisualElement`). A Controls ref type renders a
  Controls view on the direct registry (spec 904 §2.5). They are never reported, and S7–S9 and R-4 govern them.
- **Threading.** Everything runs on the root's thread, except B2's capture, which runs on the caller's thread.
- **Cost.** A host without animations pays two null reads (`AnimationConfig`, `ElementTransition`), a null
  `ChannelState`, and a process-wide "any ambient" flag. A tween allocates its state and closures at start, and
  nothing per tick in Reactor's code ⟨C12⟩.

### 3.5 Both registries

- **Nothing forces Controls.** `AnimationConfig` and `ElementTransition` never force a Controls view (`NeedsControls`,
  `ViewElement.cs` 97–102, is unchanged). Eligibility (§2.11) is unaffected.
- **Controls.** Tweens run on the `VisualElement` under MAUI's handles (D2), and interoperate with ref animations
  (S7–S9).
- **Direct.** Tweens run on a Reactor token with the window's manager. Presentation is owned per generation (§3.4.4),
  and MAUI's handlers map `IView` values as today ⟨C7⟩.
- **Bridges.** A direct ghost in a Controls layout keeps its bridge until finalization, and its transparency is
  written through the bridge (E9).
- **Ref animations** need a Controls view on either registry.

### 3.6 Census and inventory (R11)

- **Inventory.** `ViewModifiers.AnimationConfig` and `ElementTransition` are classified "not look: animation
  configuration" (`LookInventoryTests`' `NotLook`).
- **The property matrix.** For each of the four channels, an animated step on both registries:
  - set under `.Animate`;
  - updated mid-tween;
  - an equal render mid-tween (zero **attempted** writes);
  - cleared mid-tween (immediate, override removed);
  - a one-axis update and a one-axis clear for translation (D4);
  - a themed or styled change (animated only with the host's own configuration).
- **Covered-by claims, each with mutants from §3.7:** `AnimationConfig` (§3.4.2), `ElementTransition` (§3.4.5), and
  `AnimationScope` (§3.4.8).
- **Spec 902's Animations row becomes 🟡 partial:** implicit, enter and exit, and explicit with batches, on both
  registries.
  - **Unsupported** (listed in the row and the README): stagger; keyframes; layout animation (WinUI's implicit `Offset`
    on layout moves, `.LayoutAnimation`); spring velocity preservation on retarget; `InteractionStates`;
    `ScrollLinked`; `ConnectedAnimation`; `CenterPoint` and anchors; color, size and margin animation; slides longer
    than WinUI's fixed 40 units; exits in single-child or slotted hosts.
  - **Limits:** the R-4 guarantee boundary; ghosts frozen in look; 120 Hz smoothness unclaimed unless C1 measured it.

### 3.7 Tests

**Conventions.**

- Each oracle names the mutation that must turn it red. Every zero-count oracle has a positive control in the same
  test.
- Oracles name which counter they constrain (R10): **attempted writes**, **mapper invocations** or **presentation
  changes**. They never use `PropertyChanged` as a write count.

**The headless harness (R10)**, in `tests/Reactor.Maui.Tests`:

- **`ManualAnimationManager : IAnimationManager`**: `Add` and `Remove` keep a list. `Advance(ms)` calls the public
  `Animation.Tick(ms)` on each animation, then removes the finished ones (as `AnimationManager.OnFire`, 87–113). Its
  `ManualTicker : ITicker` exposes `SystemEnabled` and `IsRunning`. This drives the **production** path,
  `AnimationExtensions.Animate` → `Tweener` → `TweenerAnimation`, deterministically.
- **Force-finishing.** A runtime switch to disabled uses MAUI's real `AnimationManager` with a fake ticker, so MAUI's
  own internal `ForceFinish` runs (time-insensitive).
- **Dispatching.** `TestDispatcher` serves `DoAction` (`AnimationExtensions.cs` 390–398).
- **Turn boundaries.** The harness records write order **per turn** (a turn ends when the test dispatcher drains), so a
  same-turn write can be told from a next-turn one.

**Headless: the ownership machine.**

| Test | Oracle | Mutation |
|---|---|---|
| Change animates; mount doesn't | the mount: 1 attempted write and no generation; a change: a generation starting at `from`, then the curve's values per tick, final = target | animate mounts; write the target directly |
| Filter | `.Animate(c, Opacity)`: a scale change is immediate (1 write); an opacity change tweens | ignore `Properties` |
| Equal render mid-tween | 0 attempted writes to the channel during ten renders (positive: a changed target retargets) | direct views compare the presentation; the handler re-writes |
| **Redundant writes** | a 300 ms tween at a fixed 16 ms tick: attempted writes = ticks whose value changed + 1 final; completion writes nothing more when the presentation is already the target | write every tick, unchanged values included; write the target again at completion |
| **A one-frame flash** | Controls: within the start's turn, the write order is [target (handler), `from` (driver)], and no turn boundary falls between them; direct: the override is set before the handler's remap, so the first mapping reads `from` | the driver's start posted to the next turn; the override set after the remap |
| Retarget | `Superseded` without a final write; the new generation's first value = the presentation | restart from the old `from`; write the old target |
| Clear, immediate change | `Cancelled`; the override removed **before** the mapping (the mapping log reads the declared value); a stale tick writes nothing | remove the override after mapping; keep ticking |
| Configuration removed | the running tween finishes at its target; the next change is immediate | abort on removal |
| Translation axes (D4) | X changes mid two-axis tween: one new generation, Y still heading to its target; X cleared mid-tween: X written as cleared before mapping, Y tweens alone; both cleared: immediate | snap Y; animate the cleared axis |
| Ambient and configuration | ambient over configuration; `null` keeps `.Animate`; passes ignore the ambient | configuration over ambient; null suppresses all; passes consume the ambient |
| Reasons | for each reason, its settlement and the presentation it leaves (table in §3.4.2), on the real Tweener path, including an app `AbortAnimation` (`AppTookOver`) and an app same-handle start (S7, S8) | collapse `AppTookOver` into `Completed`; write on an abort |
| Start barrier | `SystemEnabled` false: the generation settles during `Animate` and is processed after it returns; a stale `finished` invoked inside `Animate` doesn't settle the new generation | process the settlement inside MAUI's stack; settle by handle instead of by generation |
| **Compound reduced-motion completion (F3)** | `SystemEnabled` false; an exit `Fade + Slide + Scale` (three channels) and an enter of the same shape: each channel settles **inside** its own `Animate`. The operation doesn't complete after the first or second channel (the manifest lists three, the operation still `Open`). It completes exactly once, after the seal; the exit finalizes once, with the final values written. Positive control: the same shape with motion enabled completes at the last tick | register entries as they start (completes after channel 1); complete before sealing |
| S9 | a declared change aborts the handle once (positive: an unchanged render, 0 aborts) | no abort; abort every render |
| **C17 (a) blocked** | a final write whose transaction exit has a pending theme generation that retargets the same channel: the replacement starts **after** unwinding; MAUI's entry for the handle is the replacement's (`AnimationIsRunning` true), and it completes | drain inside the callback |
| C17 (a) in app code | an orphan made by the test (the app's start inside our final callback): the watchdog settles at its deadline and reports once. Controls: **0 attempted writes**; direct: one write of the target (its override was still this generation's) | no watchdog; a Controls watchdog that writes |
| **Watchdog vs a later app animation (F5)** | Controls: an orphaned Reactor generation on opacity; the app then starts `FadeToAsync(→0.2, 2 s)`, still running at the watchdog's deadline. At expiry: settled `Watchdog`, 0 attempted writes by Reactor, the app's animation unaborted and ending at 0.2 (the presentation sampled after the deadline follows the app's ticks). If the orphan was an exit channel, the ghost still finalizes once | the watchdog writes the target; aborts the handle; blocks finalization |
| Exactly once | `finished` invoked twice for one generation (simulated): one settlement | no `settled` bit |
| R-4 limit | an app `finished` that restarts once on cancellation: S9's abort ends after MAUI's second pass, and the declared value shows; the documented infinite case isn't run | — (a boundary, documented) |

**Headless: direct presentation.**

| Test | Oracle | Mutation |
|---|---|---|
| P1 retarget keeps it | no visible jump: the override's value is unchanged at the retarget | reset to declared |
| P2 immediate | override gone before the mapping | after |
| P3 own generation only | a stale completion leaves the newer generation's override | clear unconditionally |
| P4 held | after a cancellation without a write, the presentation stays at the cancellation value until the next declared change | snap to declared |
| G1 no layout | channel writes: 0 measure invalidations (counted, `DirectView.MeasureInvalidations`) | invalidate on a channel write |

**Headless: exits.**

| Test | Oracle | Mutation |
|---|---|---|
| Deferred cleanup | at exit start, the component's cleanup hasn't run, `ref.Current` is still the view, and the node isn't `Unmounted`; at finalization, the cleanup ran once and the ref is released | immediate logical unmount (r0) |
| No reconciliation | the parent re-renders with changed props for the ghost: 0 updates to it; a `setState` inside it: 0 renders; a provider change: 0; a theme pass: 0 writes | update ghosts; honour `MarkDirty` |
| Wrapper roots | a component rendering a group of three hosts (two with exits, one plain): the plain one is detached at once, the two remain; the cleanup runs after the **later** of the two completes | per-host finalization; keep the plain root |
| No exit roots | a component whose roots have no exit: immediate, as today | — |
| Completion order | two ghosts in one parent completing in one tick: one native sync, removals in start order, then finalization | sync per completion inside the callback |
| Exactly-once finalization | completion after the parent's unmount: nothing (`Done`); a double completion: one finalization; the natives released once (counted) | rely on `Unmount`'s early return (finalization silently skipped); release twice |
| Parent dies first | parent unmounted mid-exit: the ghost's cleanups ran exactly once, its natives released with the parent's | skip ghosts in the recursion |
| **A mixed-root ghost whose parent dies late (F1)** | a component with three native roots: P (plain), X1 and X2 (exits). P is detached at exit start and X1's exit completes and is detached; then the parent unmounts while X2 still exits. Each of P, X1 and X2 is handed to `ReleaseNative` **exactly once** (a per-native counter), with handlers disconnected and overrides removed; X2 through the parent's own release, P and X1 through the ledger. `WeakReference`s to all three are collected after GC. Positive: without the parent's death, the ghost's own finalization releases the three once | release the ledger only at the ghost's own finalization (P and X1 leak); release through both paths (twice) |
| **An exit's presentation held until detachment (F4)** | direct and Controls: an exit `Scale(0.5)` on view V completes, its detachment still queued (R-1); in the same tick, a rotation tween on V ticks, then V is arranged (a sibling's size changes). Before the drain, V's presented scale is still the exit's final value: on direct views its `IView.Scale` and the transform `UpdateTransformation` builds; on Controls views the property. Then the drain detaches V once | clear the exit override at completion (scale pops back to rest before removal) |
| Returning key | re-add during the exit: a new node, the ghost stays at its slot, the keyed map never returns the ghost | revive the ghost |
| Keyed moves | live siblings reversed around a ghost: the ghost's native never moves (the operation counter) | move the ghost |
| Enter → exit | removed at 40% of its enter: the exit starts at the current presentation (opacity 0.4) | start from rest |
| Exit channels vs others | an exit Fade with an enter Scale still running: the scale continues; finalization aborts it | freeze or snap the scale |
| App takes over an exit channel | the ref's `FadeToAsync` on the ghost: the exit stops waiting for opacity, and finalization follows the other channels | wait forever |
| Isolation (E9) | the writes for input, accessibility and the bridge are issued at exit start, on every exit root and bridge; focus inside the ghost is cleared (the platform port's stub records it) | the root only; skip bridges; keep focus |
| Non-list hosts | `Border`, `ScrollView`: immediate | ghost them |
| Errors | a throwing step: `Failed`, the boundary handling posted after unwinding (the queue is non-empty during the callback, and the handler runs after it); a throwing finalization: the ghost is out of the lists and released, and the error reported; a throwing reporter: traced, nothing propagates | handle inside MAUI's stack; leave the ghost |

**Headless: rebinds, batches, curves.**

| Test | Oracle | Mutation |
|---|---|---|
| Rebind, equal target | A→B, same declared opacity, tween mid-flight: cancelled, and the target **force-written** (1 attempted write) | equality skips the write (stale presentation) |
| **App-only rebind, mid-animation (F2)** | a cell view with **no** Reactor animation configuration and no Reactor generation ever; the app's ref runs `FadeToAsync(→0.2, 1 s)` and `TranslateToAsync(40, 0)`; at half time, a rebind to B with the same declared values as A (opacity unset, translation unset): both app animations aborted, then all four channels established. Opacity and translation return to their default or the style's value, and scale and rotation are written too (attempted writes: 4 channels, 5 properties, on the retained host). Positive: the same rebind with no app animation leaves the native values unchanged (the writes equal the current values) | establish only channels with Reactor history (app drift survives); skip equal targets |
| **App-only rebind, after completion (F2)** | as above, but the app's animations have completed (opacity 0.2 held, translation 40) before the rebind: after the rebind, opacity and translation show B's declared values | the same |
| Rebind, app animation | an app `FadeToAsync` on a cell view: aborted at the rebind, B's value written | leave the app's animation running |
| Rebind, nested mounts | B mounts children with `.Transition`: no enters; B removes children with exits: immediate | enter on a rebind |
| Late old completion | an old-epoch completion after the rebind: no write | generation-only check |
| Batch: dirty early return | `WithAnimationAsync` whose setter hits an already-dirty node: still associated, completes after that commit's tweens | capture after the early return |
| Batch: nothing dirty | completes at once (the next turn: continuations are asynchronous) | hang |
| Batch: coalescing, nesting, roots | two scopes, one commit: both complete together; nested: the outer waits for the inner's tweens; two roots: completes after both | first scope only; inner only |
| **Batch: a root settles while the action runs (F3)** | a test dispatcher for a second window commits root A synchronously inside `action` (A's tweens reduced to zero length, so A settles at once); `action` then dirties root B. The waiter is incomplete after A settles and after the scope closes, and completes only after B's tweens settle | complete on the first root to settle; complete at scope close |
| **Batch: cross-thread registration (F3)** | the setter runs on a background thread inside `action`; the post to the UI thread is delayed past the scope's close. The waiter doesn't complete at close (the contribution was registered under the lock before `MarkDirty` returned), and completes after the delayed commit's tweens | register on the UI thread when the post runs |
| **Batch: one root unmounts, another animates (F3)** | the scope dirties roots A and B; A unmounts before committing (its contribution settles at once); B is still animating. The waiter is incomplete until B's operations complete | treat "at once" as completing the waiter |
| Batch: failure, retarget | a commit throws: completes, doesn't fault; a later retarget: completes on `Superseded` | fault the task; wait for the successor |
| Batch vs MAUI tasks | the Reactor task never awaits a MAUI `Task<bool>` (the API surface) and completes on the scheduler | chain MAUI's tasks |
| Bézier | presets at 101 points against a high-precision reference solver; `X1`/`X2` outside [0, 1] clamped and reported; non-finite → immediate | linear; no clamp |
| **Springs, independent oracles (F7)** | For ζ ∈ {0, 1e-4, 0.05, 0.5, 0.8, 1 − 1e-7, 1, 1 + 1e-7, 2, 20} and periods {0.01, 0.05, 1}, the closed form is compared with a reference trajectory, with a max error below 1e-5 over [0, length].<br>**The reference** is an **adaptive Dormand–Prince 5(4) integration** (relative tolerance 1e-12, absolute 1e-13, dense output). It is **convergence-checked**: each case is integrated again with tolerances ten times tighter, and the two references must agree within 1e-9 everywhere, or the case fails as an instrument failure, not a product failure.<br>The stiff case that defeated a fixed 0.05 ms RK4 step (ζ = 20, period 0.01: fast pole ≈ −2.5×10⁴ s⁻¹, where RK4's own error is ≈ 1.34e-5) must pass under the adaptive reference. Its fixed-step RK4 result is logged as the instrument's positive control: it must exceed 1e-5, proving the check can fail.<br>**Also:** ζ ≥ 1 is monotonic; ζ < 1 overshoot equals the analytic peak; the length matches the 0.1% envelope or the cap; the final write is the exact target; **no normalization** (ζ = 0 at the cap: values within [−1, 3]) | the general formula at ζ ≈ 1 (cancellation); normalize by r(T); no cap; a closed form perturbed by 1e-4 (must fail) |
| Spring validation | NaN, ±∞, negative ζ, period ≤ 0: immediate, one report per curve | throw; animate with NaN |
| **Spring lengths at the extremes (F6)** | For periods {1e-9, 1e-6, 1e-3, 10, 1e3, 1e6, `float.MaxValue`} × ζ {0, 1e-9, 1e-3, 1, 1e3, 1e6, `float.MaxValue`}, all finite:<br>• `lengthMs` is a `uint` in [1, 3000], with no overflow and no exception;<br>• it equals `Clamp(Ceiling(envelope seconds × 1000), 1, 3000)`;<br>• the Tweener's first progress is finite;<br>• capped cases record their residual, and report it when above 0.5%;<br>• a 1e6 s period reports a residual near 1 | cast without clamping (overflow, or 0 and NaN progress); cap only ζ = 0; round down |

**Compatibility (R10).**

| Check | Oracle |
|---|---|
| API index against the pre-move baseline | `skills/reactor.api.txt` and its plugin copy, regenerated after the move, are byte-identical to the files at the commit **before** the move (not regenerated against themselves) |
| A precompiled old consumer | a test assembly **compiled against the pre-move `Reactor.dll`** and run, without rebuilding, against the new `Reactor.dll` + `Microsoft.UI.Reactor.Core.dll`. It exercises the records, `+` and `\|`, `with`, deconstruction, equality, a user record derived from `Transition`, `Curve.Ease(int, Easing)` and `Easing` presets, `AnimationConfig(…)` and `ElementTransition(…)` constructors, `.Animate`/`.Transition` calls, and `AnimationScope.WithAnimation`. No `TypeLoadException` or `MissingMethodException`; equal results |
| Trimmed and AOT | a WinUI sample publishes trimmed and NativeAOT with no new warnings; the MAUI shipping gate (§2.14 premise 10) gains an animated view |
| Analyzers | `AnimationScopeAsyncAnalyzer` still fires on `WithAnimation(…, async () => …)` (WinUI), and on the MAUI `AnimationScope` |
| MAUI aliases | compile cases with the package's global usings: a port file using `Easing.CubicOut` with `FadeToAsync`, and `Curve.Ease(800, Easing.CubicOut)` (the extension resolves, else the `MauiCurves.Ease` fallback is what the docs use); `Transition.Fade` and `Edge.Left`, also inside a type that has a nested `Transition`; no CS0104 |

**Device** (`AnimationFixtures.cs`, all four devices, `[controls]` and `[direct]`; waits accept only frames after the
action).

| Fixture | Oracle |
|---|---|
| `Animate_Channels` | per channel: C3's oracles (a), (b) and (c); monotonic for an ease; end = declared. As built, (c) tolerates max(1, 10%) of the checked frames not showing the latest write at offset 0 or 1 (a frame sampled across a Core Animation commit); its positive controls require ≥ 5 checked frames and a working model read |
| `Animate_RenderMidTween` | 10 renders: 0 attempted writes and 0 mapper invocations on the channel; presentation changes continue |
| `Animate_Interop` | S7–S9 with real `FadeToAsync`; `CancelAnimations` |
| `Transition_EnterExit` | enter at the first and a later mount: C3's (a), (b) and (c); exit in each list layout: siblings keep their frames, 1 native remove at finalization, cleanup after the exit; a mixed-root ghost's natives each released once (F1) |
| `Ghost_Isolation` | C8: taps at the ghost and its descendants (bridged ones included) reach nothing; the proxies don't list the ghost; VoiceOver and TalkBack (recorded once by hand per device) skip it; a **focused `Entry` inside the ghost** loses focus and the keyboard at exit start; a **returning-key replacement** beside the ghost is listed, focusable and tappable |
| `Geometry_Presented` | C16's cases, both registries |
| `Transition_TornDown` | C9's removals: no exception, natives collected once, ticker stopped |
| `Animation_Cells` | C10: no tween survives a retirement or rebind; equal-target rebinds show B's value, including after **app-only** `FadeToAsync`/`TranslateToAsync` through a cell ref, both mid-animation and after completion (F2) |
| `Animation_ReducedMotion` | C11's toggles |
| `Animation_ThemeMidTween` | C13 |
| `Animation_Ports` | §3.3's mappings against the plain-MAUI sequences within one frame |

### 3.8 Gate

Hard premises, characterized first in the implementation. If one fails on a device, stop and report.

1. **The rate is decided by measurement.** C1 has recorded the Mac's panel (refresh rate, ProMotion or not) and the
   link rates. The rate is the one D3 picks, and no 120 Hz smoothness is claimed without measuring it.
2. **Starts (F8).** For each channel and for enters, on all four devices and both registries, with the sampler's
   ordering validated first:
   - C3 (a): no target flash;
   - C3 (b): the synchronous start write is `from` at the end of its turn;
   - C3 (c): every sampled frame matches the tick progression.

   That the first frame shows exactly `from` isn't a premise.
3. **Ownership.** On all four devices:
   - S7–S9 hold;
   - zero attempted writes to a tweening channel from renders, patches and theme switches;
   - a declared change's value shows at the end, within R-4's boundary;
   - C17's hazards are reproduced in plain MAUI and don't occur through Reactor.
4. **Exits always end, exactly once.** For every E6 cause, every C9 removal, every C11 toggle (a runtime switch
   mid-exit included), and every reason of §3.4.2:
   - each ghost is finalized once;
   - each native is released once, including natives already detached through the ledger (E12) when an ancestor dies
     first;
   - cleanups run once, after the exit (deferred, as in WinUI);
   - nothing is left in node lists, native lists or memory.
5. **Ghost isolation.** `Ghost_Isolation` passes on all four devices, with VoiceOver and TalkBack recorded.
6. **Geometry.** C16's cases pass on both registries.
7. **Reduced motion.** Reactor completes where MAUI completes, on each platform's toggles.
8. **Performance.** Paired and calibrated as §2.14 premise 6 (rule 1, the injected-overhead and baseline-vs-baseline
   controls). The budgets are **fixed now, before measuring**, and each is set independently:
   - **Unanimated tree:** every metric within tolerance of the 4d-1 head.
   - **Per tick:** Reactor ≤ 1.2× plain `FadeToAsync` over the same views and channels at 1, 10, 100 and 300 tweens,
     with 0 bytes allocated per tick in Reactor's code.
   - **A fling with enter fades** (200 items, a 3 s fling, both registries): frames longer than 1.5× nominal ≤ 2 per
     second more than the same fling without animations, and none longer than 50 ms.
   - **Cell rebind or retirement with animations in flight**, on the slowest device, on top of the rebind's own cost
     (F9). Each line is gated separately:
     - per animated host: a median ≤ 25 µs, and **p95 ≤ 50 µs** (2× the median budget);
     - **per cell**, everything added in total, including F2's force-establishing of every retained host: median
       ≤ 0.25 ms and p95 ≤ 0.5 ms, for the benchmark's cell (12 hosts, 4 of them animated);
     - **an unanimated cell's rebind** (force-establish only) within tolerance of the 4d-1 head.
   - **Reported, not gated:** rebind and retirement latency at p50, p95 and p99, and the maximum, per device and
     registry.
9. **WinUI unchanged.** Every §3.7 compatibility check, `Reactor.Tests` (with `NeutralCoreBoundaryTests`) and the
   WinUI selftests on the CI runner, and the docs topic recompiled to identical output.

Then:

- full device suites on all four devices;
- Release builds of `Reactor.Maui.slnx` and `Reactor.slnx` with no warnings;
- the mutants above;
- the census;
- spec 902's row as 🟡, with the unsupported list;
- the README.

### 3.9 Decisions to review

1. **Move the neutral records to the core**, checked against the pre-move index baseline and an old binary.
2. **One `AnimationScope` per renderer**, both with WinUI's full name.
3. **MAUI's Tweener as the one driver, with linear easing and Reactor's guarded evaluation** (D2, R5). It runs under
   MAUI's handle names on Controls views. Rejected:
   - a core `Animation` (no `finished` under force-finish);
   - Reactor's own ticker (a second clock, and reduced motion reimplemented);
   - private handles (Reactor and the app fighting every tick).
4. **A per-channel ownership machine** with generations, a start barrier, explicit reasons, compound operations,
   exactly-once settlement, a post-unwind drain and a watchdog (R2).
5. **"A declared change wins" within R-4's boundary.** Reactor aborts once per change and never loops.
6. **Exits match WinUI's deferral** (R1): an `Exiting` state with no reconciliation and no input. Cleanup runs at
   finalization through a dedicated path. Wrapper nodes exit as a unit, and plain roots are detached at once.
7. **Ghost isolation in 4d-2** (R8): input, accessibility and focus across bridges and descendants.
8. **Presentation owned per generation**, and the geometry contract (R3).
9. **A rebind resets ownership** and force-writes B (R4).
10. **`WithAnimationAsync` batches** with waiters registered before the dirty-state early return, and never faulting
    (R6).
11. **Springs validated, with a capped tail and no normalization.** WinUI equivalence unproven until 4g (R7).
12. **Rate from C1** (R9).
13. **The filter is honoured, and the ambient curve beats an explicit one for transitions**, matching WinUI's code
    where it is deliberate (§3.10 records the mismatches with spec 014).
14. **`MauiEaseCurve`**, and aliases rather than a namespace import.
15. **Animations ship as partial** (R11).
16. **Revision 2 (F1–F9):**
    - a detached ledger per ghost, released exactly once by its own finalization or by an ancestor's teardown;
    - force-establishing all four channels on every retained host at a rebind;
    - an operation manifest and seal, and waiters that complete per root once closed and registered;
    - the exit presentation kept until detachment;
    - a watchdog that writes only when ownership is proven;
    - a 3 s cap on every spring, with ceiling rounding to `uint` milliseconds (at least 1);
    - a convergence-checked adaptive spring reference;
    - C3 split into the start write and the frame-against-tick oracles;
    - tail and per-cell rebind budgets.

### 3.10 Open questions

- **WinUI against spec 014.** Three points get a WinUI selftest on CI; WinUI doesn't change in 4d-2:
  - the filter on modifier writes;
  - the transition curve priority;
  - `WithAnimationAsync` completing before the render.
- **The spring `Period`'s meaning on the compositor** (4g).
- **The watchdog's grace**, `max(length, 500 ms)`: enough under main-thread stalls (C2's 200 ms stall)?
- **A Controls generation the watchdog settles** leaves its presentation wherever MAUI left it (F5). Is a report
  enough, or should the next unchanged render re-establish the channel the way a rebind does?
- **R-1's eight drains.** Is a queue still busy after eight drains a sign of app code to report, or should it be
  posted?
- **A returning-key replacement during an exit**: should it take accessibility focus if the ghost had it? Proposed:
  no; the platform decides.
- **MAUI issues to file:**
  - C17 (a), the orphan and the double `finished`;
  - C17 (b), the abort loop;
  - `TaskCompletionSource` continuations running inline in animation callbacks;
  - the core `Animation`'s missing `Finished` on force-finish.
- **BaristaNotes and eShop** censuses.

### 3.11 Out of scope

- **WinUI features:** `Stagger`, `Keyframes`, `InteractionStates` (4e), `ScrollLinked`, `LayoutAnimation` and layout
  moves, `ConnectedAnimation`, the XAML implicit transitions, spec 042's `Animations.Animate(AnimationKind)`.
- **Other channels and calls:** color, size and margin animation; anchors and `CenterPoint`; `RotationX/Y` and
  `ScaleX/Y`; `LayoutTo`.
- **Motion:** velocity preservation; long slides; page and navigation transitions; gesture-driven animation; a
  storyboard type.
- **Windows (4g):** the same driver over MAUI's Windows ticker.

### 3.12 As built

4d-2 was implemented on `maui/phase-04d2-animations` from the 4d-1 head (`8b3bfd65`), after the characterization
(§3.1.1) confirmed every premise. WinUI changed only by the type move (§3.2): `src/Reactor` gained
`TypeForwards.cs`, and the moved files are byte-identical in `src/Reactor.Core/Animation`.

#### 3.12.1 Commits

| Step | Commit | What |
|---|---|---|
| 1 | `1569d7cd` | §3 (the reviewed design, revision 2) |
| 2–3 | `8bc7eb03`, `8cee7409` | The on-demand characterization C1–C17 (`AnimationCharacterization*.cs`, `AnimationInstruments.cs`, run.sh's `REACTOR-ANIM-MOTION`), and §3.1.1 |
| 5 | `16c9b56d` | The core move: `Curve`, `Transition`, `AnimateProperty` and their records into `Microsoft.UI.Reactor.Core`, 16 `[TypeForwardedTo]` in `Reactor.dll` |
| 5 | `1e717819` | The engine: channels and driver, the ownership machine, the start barrier and manifests, direct presentation, `.Animate`, `.Transition` and exits, rebinds, batches, curves |
| 6 | `8a9f357e`, `c6d19ebe`, `971fb367`, `41025b35` | Headless tests on MAUI's real Tweener (a manual `IAnimationManager`), and the tests round 1's surviving mutants asked for |
| 5–6 | `e32f6e34` | R-1 as designed: starts and aborts requested inside a MAUI callback are queued (deviation 4); scope frames close (deviation 2) |
| 7 | `971fb367`, `1c75424b`, `cf9d37cb`, `f0c9b758`, `2a8877df`, `15a05782`, `6cfde8f7`, `4be707d7` | The device fixtures (`AnimationFixtures.cs`), and what they found: the watchdog's timer kept a torn-down view alive (deviation 10); the fixtures' own instrument fixes |
| 8 | `cf9d37cb`, `f0c9b758` | The `anim` benchmark mode and `paired.py --anim` |
| 9 | `3914a1cc` | README, spec 902, CHANGELOG |
| — | `9ea11eb7` | A scheduler that runs posts inline can't recurse out of a callback (deviation 13) |
| Round 2 | `5b681b99`, `9d9dced7`, `a08906bd` | F2 writes only the channels that drifted or were animating, and probes the handles only while the manager runs something (deviation 14) |
| Round 2 | `b5d03888` | `paired.py --anim`: the restated fling ceiling and per-host budget (deviation 15), rows for rule 1 |
| Round 2 | `1d41c4eb` | The shipping gate's consumers gain an animated view |
| Round 2 | `3bea6c9e` | `Animation_ReducedMotion` reads the model, then the screen after a commit (§3.12.6) |
| Round 2 | `830ba606`, `9e313f97`, `ffdc78c6` | This section's round-2 results |
| Round 3 | `61bc2142`, `916d600a` | C18 and `Animate_Channels`' tick-form oracle; the direct fling located; B accepted |
| Round 4 | `875a6791`, `23dea912`, `696e1efb` | Deviation 16 (the watchdog's ownership by value); measurement change 4 |
| Round 5 | `7aca00e5` | The plain-MAUI fade control; measurement change 5 |
| Round 6 | `3325a665`, `b4b1ad71`, `4f61cff7`, `c2f837bf`, `08a7433e`, `0e97e264` | The pr-review fixes (deviations 19–30), tests, docs and alternatives |
| Round 6 | `bc777b9b`, `ae3636a6` | Android's off-thread force-finish (deviation 31), its tests and the mutant rerun |
| Round 6 | `65d94a16` | The Release-clean force-finish tests; §3.12's round-6 devices, `mac8` and open items |
| Round 7 | `5f342638`, `bb3ca399`, `30d5d8b4` | The verification fixes V1–V6 and L1 (deviations 32–38), their tests, and the tests for their surviving mutants |
| Round 7 | `66528535` | §3.4.8 B6, deviations 32–38, the mutants, round 7's devices; the README's waiting-enter note |
| Round 8 | `06f7c176`, `64e4523d`, this commit | V7 (deviation 39), its tests and mutants |

#### 3.12.2 The API as built

As §3.3, with these placements:

- `AnimationScope` (`Current`, `HasScope`, `WithAnimation`, `WithAnimationAsync`) is in `Microsoft.UI.Reactor.Animation`
  in `Microsoft.UI.Reactor.Maui.dll`, WinUI's full name.
- `MauiEaseCurve(TimeSpan Duration, Microsoft.Maui.Easing Easing) : Curve` and `MauiCurves` (the C# 14 extension
  `extension(Curve) { static Curve Ease(int, Microsoft.Maui.Easing) }`) are in `Microsoft.UI.Reactor.Maui`, not in
  `Microsoft.UI.Reactor.Animation` as §3.3's sketch placed them: the package's global usings import
  `Microsoft.UI.Reactor.Maui` and alias the animation types rather than import their namespace, so only there does
  `Curve.Ease(800, Easing.CubicOut)` resolve in a MAUI app. It does (compiled in `AnimationReadmeTests`, the device
  test project and the analyzer probe), so the docs use it; `MauiCurves.Ease` is the extension's static form.
- `ViewModifiers.AnimationConfig` and `ViewModifiers.ElementTransition`, set by `.Animate(curve, properties)` and
  `.Transition(transition, curve)` on every `ViewElement`.
- `IRenderScheduler.Post`'s contract now says posted work runs after the caller returns (deviation 13).

#### 3.12.3 Deviations

1. **`MauiEaseCurve` and `MauiCurves` live in `Microsoft.UI.Reactor.Maui`** (§3.12.2).
2. **`AnimationScope` flows with the execution context, and a frame closes when its action returns.** B2's
   cross-thread registration (a setter run on another thread inside the action, F3) needs the scope on that thread;
   `[ThreadStatic]` can't carry it. The stack is an `AsyncLocal`, and a closed frame is skipped, so work the action
   left running (code after an `await`, a timer) sees no scope, as on WinUI. The analyzer's message
   (`REACTOR_ANIM_003`) stays true.
3. **The capture for an off-thread setter happens in the root's `RenderThreadEnqueue`.** The core marshals a
   non-thread-safe setter before it reaches `MarkDirty`, so B2's capture runs where the core posts, on the calling
   thread. A marshaled work item that then dirties nothing releases its capture (it can't hold a waiter or leave its
   curve for an unrelated commit).
4. **R-1's queued start keeps C3 (a).** A start requested inside a MAUI callback (app code rendering from a final
   write, `C17a_…(appRenders: True)`) takes ownership at once and shows `from` in the same turn (a Controls view's
   write after the handler's; a direct view's override is set already); `Animate` runs once the callback unwound,
   unless the generation was superseded or torn down meanwhile. A queued abort of an immediate declared change writes
   that value again after the abort, since the aborted animation may tick over it in between.
5. **R-1's guard is also in `WakeForTheme`**, which runs a pass directly when no transaction is open; and the drain
   is posted whenever it was requested outside a commit, not only from callbacks.
6. **Enters start at the end of their commit**, after the natives are synchronized and before effects run
   (`StartPendingEnters`), so an effect sees its view already entering.
7. **A tick that computes the value last written writes nothing** (`Step`), and a final tick whose value was already
   written only marks the final as run. Mutant O4b (the final shortcut removed) is equivalent: the general check
   covers it.
8. **One native sync per parent host per drain for detachments**, plus the sync each finalization does (E5 step 5):
   two ghosts completing in one tick cost three syncs, not four (`HostSyncs`).
9. **Isolation writes every bridge in a direct ghost**, not only the exit root's. MAUI's input-transparency cascade
   climbs the bridge chain, so the root's alone reaches nested Controls views today (mutant E13b is equivalent); the
   extra writes keep that true if a bridge in the chain is missing.
10. **The watchdog's timer holds its generation through a ticket that settlement clears.** Found on device
    (`Transition_TornDown`, Mac Catalyst): the timer's closure kept the view, node and root alive until the deadline
    (length + max(length, 500 ms)).
11. **Cells.** A default `CollectionView` cell is keyed by its item, so "rebinding" it to another item is a retirement
    and a fresh mount (with no enters, being inside a rebind); F2's force-establishing acts on the in-place rebinds of
    `ReuseItemTrees`. `Animation_Cells` checks both modes, and identifies a cell's item by its text: MAUI sets an
    `AutomationId` once, so a view kept across a rebind keeps its first.
12. **MAUI's orphaned tweener, when it ends, finishes whichever entry then holds its key** (`AnimationExtensions`
    looks the key up again): a later same-handle app animation can be finished by the orphan. Recorded with C17 for the
    MAUI issue (§3.10).
13. **A scheduler that runs posted work inline** (against `IRenderScheduler`'s contract) recursed from a MAUI callback
    without end: the drain posted itself from inside the callback, inline. `PostDrain` no longer re-enters while it
    posts; the queue then waits for the next drain. `MauiRenderScheduler` always queues.
14. **F2 writes only what drifted or was animating** (orchestrator decision, round 2). §3.4.6 had every retained host
    write its four channels at a rebind; on Android Controls that cost +14–23% on an unanimated cell's rebind (§3.12.7).
    `BeginRebind` now records, per host, the channels something was animating — a running Reactor generation, or an app
    animation under a channel's handle (MAUI's `AbortAnimation` returns whether one ran; inside a MAUI callback, where
    the abort is queued, the channel counts as animating). `ForceEstablish` writes such a channel whatever it shows;
    any other declared channel only if the native value differs from B's, and an undeclared one is cleared only if it
    holds a local value (an app or animation write). A direct view's override is removed only where one exists. The
    app-only equal-target case stays covered: mid-animation the aborted channels are written, after completion the
    drifted values are. The drift rule alone still cost Android Controls +9.1% and +9.9% (two runs): finding an app
    animation means aborting four handles per retained host, and each `AbortAnimation` allocates MAUI's
    `AnimatableKey` and its `WeakReference`. The handles are therefore probed only while the view's animation manager
    has something running: every MAUI animation under a handle starts its manager's ticker (`Tweener.Start`,
    `AnimateKinetic`), and the manager stops it only once nothing is left, so an idle ticker means no handle has
    anything to abort. A view without a handler (no manager) is probed as before. (Round 6 replaced this ticker gate:
    deviation 26.)
15. **Two budgets restated** (orchestrator decisions, round 2, under the pre-approval rule of §2.14: the change
    applies to every arm, a control demonstrates the defect, and the positive control still fails): the fling's 50 ms
    ceiling becomes "no frame longer than the unanimated fling's longest + 5 ms", and the per-animated-host budget
    becomes max(25 µs, 1.25× MAUI's own abort per host) at the median and max(50 µs, 1.25×) at p95, from the same run's
    abort control. Evidence and verdicts in §3.12.7.
16. **The watchdog proves a Controls channel's ownership by value** (orchestrator decision, round 4; amends F5).
    F5 wrote the target only on a direct view whose override was still the generation's; on a Controls view it settled
    and reported without a write, since an app write through a ref leaves no trace. On Android, MAUI can stop ticking a
    tween without force-finishing it when motion is switched off mid-tween (§3.12.6), and the view then kept the value
    it stopped at. Now, when the property still holds **exactly** the value the generation last wrote, nobody else has
    written it since, so the watchdog writes the target; any other value (an app animation or write meanwhile) keeps
    F5's settle-and-report without a write. The one case it can't tell apart, an app writing that exact value, is the
    value already shown.
17. **The fling's ceiling skips frames with a garbage collection, and allocation is gated** (orchestrator decision,
    round 4, under the pre-approval rule): §3.12.7's measurement change 4.
18. **Both fling gates follow a plain-MAUI control** (orchestrator decision, round 5, under the pre-approval rule):
    §3.12.7's measurement change 5. On iPad the enter fade's costs are the platform's (or the simulator's software
    compositing of translucent layers): MAUI's own `FadeToAsync` on the same cells costs as much or more. Round 6
    (pr-review) narrows it to the Controls registry: the control's cells are Controls labels, so the direct registry
    keeps change 4's bounds (deviation 30).

Round 6, the pr-review of PR #23 (seven Claude reviewers and a gpt-6.1-sol cross-check), each fixed with a failing test
first (the reviewers' probes are `AnimationReviewTests`) and a mutant:

19. **G1: a completed operation holds nothing.** A settled tween keeps a reference to its operation; the operation
    listed its entries, so a surviving channel reached every sibling its commit animated, removed views included. An
    operation now counts its entries (`Registered`, F3's oracle) instead of listing them, and drops its contributions and
    ghost once completion is processed. GC test: a removed animated sibling is collected.
20. **G2: a child root under an exiting node is exiting.** `MarkExiting` walks node children only; a realized cell (a
    child root) inside a ghost kept reconciling state changes and reporting input. `Node.Exiting` now also reads the
    owner's (through `ContextParent`), so dirty processing, passes and handler liveness stop with the ghost's, and no
    cleanup runs early.
21. **G3: a child root rendering inside its owner's commit takes that commit's curve and waiters** (not at a rebind,
    and passes still never take the curve). A scoped parent change re-rendering realized cells animates them with the
    scope's curve, and the waiter waits for them.
22. **G4: each capture owns its share.** `CaptureAnimationScope` returns the capture; a marshaled no-op releases only its
    own contributions (reference-counted across captures), and the pending curve falls back to the latest outstanding
    capture's rather than being cleared under a later setter.
23. **G5: an enter waiting for its handler holds its operation open** (a placeholder count) until it starts or is
    abandoned (teardown, a rebind, or an exit when the handler arrives).
24. **G6: a rejected `MarkDirty` releases its capture.** On an unmounted or exiting node the call's capture was kept:
    its waiter never settled and its curve reached the next unrelated commit.
25. **C3: a host already exiting isn't taken into a new ghost's exit.** Removing a wrapper while a child is already
    exiting no longer supersedes that child's exit (whose settlement then counted toward its own root and made it
    vanish): it finishes through its own ghost, or with its ancestor (E6).
26. **C4: the rebind's app-animation probe is per channel, declared or set** — replacing deviation 14's ticker gate.
    Android's ticker can stop with animations still in the manager's list (motion switched off and on), and MAUI's next
    start restarts it, so an idle ticker didn't prove nothing was running. A channel can hold an app animation only if
    it's declared or its property holds a local value (MAUI's tweens write their start synchronously), so only those
    channels are probed.
27. **S9 applies only to hosts Reactor animates** (animation state, a configuration, a transition, or a change that
    animates now). On a plain view a declared change is written as in 4d-1 and leaves an app animation running: its
    render is posted, so `setOpacity(0); await view.FadeToAsync(…)` in one turn kept losing the fade.
28. **A render's queued abort belongs to that render** (found by the test for deviation 4's queued branch): an abort
    queued inside a MAUI callback ran after a newer generation had started outside it and stopped that generation
    (settled as AppTookOver). It now runs only if no generation has started on MAUI since it was requested.
29. **Bounded by construction** (security review): the drain's fallback runs only what is queued when it starts and posts
    the rest; reports are keyed by element type (watchdog) and by category and curve type (curves), at most 256 per
    process; the device runner changes motion settings only with `REACTOR_HOST_MOTION=1`, saves them first, and puts
    back the saved values (not defaults) of what it changed.
30. **Packaging and the gates**: `Reactor.Analyzers` ships in `Microsoft.UI.Reactor.Maui` (`analyzers/dotnet/cs`), so
    `REACTOR_ANIM_003` flags an async lambda passed to `WithAnimationAsync` (the shipping gate's headless consumer checks
    it fires, and that nothing else does); `paired.py --anim` fails a missing row and judges both runs' rows when
    combining; the direct registry's fling keeps measurement change 4's bounds.
31. **Android's force-finish runs off the UI thread and never calls finished** (found by `Animation_ReducedMotion`'s
    new mid-exit leg, which failed on Android on both registries: the ghost left only at its watchdog deadline). The
    fixture logs a plain MAUI animation's force-finish: its last step ran on another thread (Android delivers the
    duration-scale change on a binder thread, and MAUI fires the ticker there), and its finished never came. Reactor's
    step and finished callbacks now run on its own thread (posted when MAUI calls from another; separate methods, so a
    tick allocates no closure), and with the platform's animations off the final step settles the generation
    (ReducedMotion) instead of waiting for a finished that may not come. When MAUI doesn't force-finish at all (its
    ticker was cancelled first, the 1-in-12 case of round 3), the watchdog lands the tween (deviation 16); the fixture's
    mid-tween leg on Android then waits for that deadline.

Round 7, the verification of round 6 (both model families confirmed every round-6 finding fixed; their adversarial
extensions found these), each fixed with a failing test first (the probes are `AnimationVerificationTests`) and a
mutant:

32. **V1: a rebind's queued abort takes the owner guard.** Deviation 28 (a stale queued abort skips a channel whose
    newer generation has started) covered declared changes only. A rebind inside a MAUI callback queues
    its aborts too, and the next render could start a generation before the drain: the stale abort then settled it as
    `AppTookOver`. Both registries' rebind aborts now carry the host, so the same `StartedGeneration` check applies.
33. **V2: a waiting enter belongs to its binding.** When the handler connects, the enter's start is queued (R-1). A
    rebind before the queue ran gave the host another item, and the queued start then faded the new item in. The queued
    start now checks the binding epoch it saw; if a rebind moved it, the placeholder is released (its waiter settles)
    and nothing starts.
34. **V3: a capture is taken only once its work has run.** A setter called from another thread captures the scope
    there and posts its work. A commit in between (an unrelated render) took every outstanding capture, so the batch's
    waiter completed with nothing animated and the setter's change later animated with `.Animate`'s curve, not the
    scope's. A capture made off the render thread is now ready only when its marshaled work (or posted `MarkDirty`)
    runs; a commit takes only ready captures (the latest one's curve, each contribution once). A contribution that a
    not-yet-ready capture still holds gets the commit's operations but registers later, with that capture's commit or
    release, so a release no longer settles operations an earlier commit gave it.
35. **V4: a child root's own scope doesn't hide its owner's.** G3 (deviation 21) inherited the owner commit's curve and
    waiters only into a child root with nothing captured itself. A cell with its own scope then didn't count toward the
    parent scope's waiter, which completed while the cell still animated the parent's change. The child now inherits
    the owner's waiters whatever it captured (its own curve still wins for its writes), each waiter once.
36. **V5: a child root under an exiting owner doesn't render.** G2 (deviation 20) made a child root's nodes exiting
    with their owner, which stopped state-driven work; an explicit `Render` or `RenderRebind` from the items handler
    (a recycled cell bound to another item) still reconciled the ghost's cell, ran its unmount and mount effects, and
    left stale channels after a rebind. `ReactorRoot.Render` now returns at once when its owner is exiting; the ghost's
    finalization unmounts the child root as it is.
37. **V6: a posted step keeps its force-finish evidence.** Deviation 31 posts an off-thread step to the UI thread; the
    post then read `SystemEnabled` when it ran, and motion back on by then lost the evidence, leaving the generation to
    its watchdog. Step and finished now read it when MAUI calls them (a final step only, so a tick reads nothing more)
    and carry it with the post; the generation and epoch checks still run on the UI thread.
38. **L1: a waiting enter's placeholder has a deadline** (§3.4.8 B6). Deviation 23's placeholder waited for a handler
    that may never come (a scope rendering into a page never attached). Its deadline is the watchdog's for the curve;
    the timer reaches the enter only through a ticket cleared when the placeholder goes (as deviation 10), so a pending
    deadline holds no torn-down view.

Round 8, the second verification (Claude approved with no findings; gpt found one), fixed with failing tests first
(`AnimationVerificationRoundTwoTests`, with gpt's two other probes, which passed) and mutants:

39. **V7: a marshaled setter's capture is released by what it asked for, not by the root's state.** The release
    checked whether the root had anything dirty or a flush scheduled, so a no-op setter in its own scope, marshaled
    behind another scope's real change, kept its capture: the real change animated with the no-op scope's curve (1000 ms
    instead of 80), and the no-op's task waited on it. Each marshaled work item now counts the render requests made
    while it runs (an accepted `MarkDirty`, an already-dirty node's included; a mark a ghost or an unmounted node
    rejects is not one) and releases its capture when it made none.

#### 3.12.4 Tests and mutants

**Headless** (`tests/Reactor.Maui.Tests/Animation`, on MAUI's real `Tweener` through a manual `IAnimationManager` and
ticker, `[Collection(nameof(AnimationState))]`): 296 test cases in 143 methods (round 8 added `AnimationVerificationRoundTwoTests`, 8 cases; round 7 added the verification's probes and their mutants' tests as
`AnimationVerificationTests`, 28 cases; round 6 added the reviewers' probes
as `AnimationReviewTests`, and `AnimationForceFinishTests` on MAUI's real `AnimationManager`) —

| Suite | Covers |
|---|---|
| `AnimationOwnershipTests` (35) | §3.4.1–3.4.3: change vs mount, the filter, equal renders, redundant writes and the step-curve dedupe, the one-frame flash (both registries), retargets, clears, the configuration removed, D4, ambient vs configuration, passes (also inside a scoped commit), every reason on the real Tweener, the start barrier, S9, R-4, exactly once, C17 (a) from a theme pass and from an app render on the same channel, R-1's queued abort, the watchdog (orphan on both registries, a later app animation, a torn-down view, a Controls tween MAUI stopped ticking landed by value, any other value left alone), a scheduler that runs posts inline, a tick allocating no more than MAUI's own animation |
| `AnimationPresentationTests` (23) | §3.4.4 P1–P4, G1; §3.4.6 rebinds (equal targets, F2 mid-animation and after completion, F2's drift rule counted write by write — no write for an unanimated equal target, a drifted declared channel and an app-written undeclared one written — no handle probed on an idle manager and every one while anything runs, nested mounts, late callbacks); §3.4.8 batches (dirty early return, nothing dirty, coalescing, nesting with and without the outer's own change, two roots, a root settling during the action, cross-thread registration, a marshaled setter that changes nothing, work left running after the scope closes, one root unmounting, failure and retarget, Reactor's own task) |
| `AnimationExitTests` (23) | §3.4.5 E1–E12: deferred cleanup, no reconciliation, wrapper roots, completion order and one sync, exactly-once finalization, a parent dying first, an ancestor replaced, the F1 mixed-root ghost both ways, F4 held per work item, returning keys, keyed moves, enter → exit, other channels, an app taking over, isolation (roots, descendants, every bridge, focus), single-child hosts, the F3 compound reduced-motion completion, errors (a throwing step, a throwing finalization, a throwing reporter) |
| `AnimationCurveTests` (11) | §3.4.9: Bézier presets against a 1e-12 bisection reference at 101 points, clamping and its reference, caps, springs against a convergence-checked Dormand–Prince 5(4) reference (the stiff case's RK4 positive control fails at 1e-5 as it must), monotonicity, the analytic peak, no normalization (r(T) = 0 included), the envelope, validation, lengths at the extremes |
| `AnimationMatrixTests` (2, 16 cases) | §3.6's property matrix: each channel on both registries — set, equal render, update, clear; a themed change under the host's own configuration only |
| `AnimationReadmeTests`, `AnimationSmokeTests` | The README's snippets compiled with the package's global usings and rendered |

Whole suites at the end (round 8, Release): `Reactor.Maui.Tests` 1975/1975 (in round 1, one run of four saw a single `NavigationHostTests`
failure under heavy machine load; it passed in the other three and in three runs of its class, and touches no animation
code), `Reactor.Maui.Engine.Tests` 80/80, `test_paired.py` 12/12.

**Mutants.** 138 mutants: round 8's 3 (V7a–V7c) and round 7's 18 (V1a–L1d, below), and 117 before them, every one rerun at the final engine in round 6 (`08a7433e`, then `bc777b9b` for the last
three), each applied to a clean worktree, the tests named for it run, and reverted (`~/.cache/devruns/4d2-mutate.py`):
**102 killed** (G2 by the test host's stack overflow), the same **13 equivalent or masked** as before, 1 replaced (O18)
and 1 superseded (RB2). Earlier rounds' counts, for the record: **83 killed, 13 survive as equivalent or masked, 1 replaced** (its
anchor moved with deviation 10) **and 1 superseded** (RB2's mutation became the design with deviation 14; F2a kills
its inverse). Round 2's F2a–F2d and the re-anchored RB1, RB2a and RB2b ran on `9d9dced7`; F2e–F2g and the
re-anchored RB3 and R1b on `a08906bd`; W2a and W2b on `875a6791`. F2b first survived and was killed once the counting test also drifted a
declared channel. Every masked one names the companion mutant that removes both layers and is killed.
Rounds 1–3 ran on earlier commits; their survivors led to the tests named in commits `971fb367`, `e32f6e34`,
`41025b35`, `1c75424b` and `e07de027`, and to deviations 4 and 10 (the R-1 start deferral and the watchdog
ticket were both found by a test written to kill a surviving mutant or by a device fixture).

| Mutant | Mutation | Verdict | Killed by / why it survives |
|---|---|---|---|
| O1 | every change immediate (write the target directly) | killed | AChange_Animates_FromThePresentation_AndAMount_DoesNot |
| O2 | ignore Properties (filter) | killed | TheFilter_LetsOtherChannelsWrite_AtOnce |
| O3 | direct views compare the presentation (equal render re-writes) | killed | AnEqualRender_MidTween_WritesNothing |
| O4a | write every tick, unchanged values included | killed | AStepCurve_WritesOnlyTheTicksWhoseValueChanged |
| O4b | write the target again at completion | survived | equivalent: the general check skips a value equal to the last written (O4a kills that) |
| O5a | Controls start posted to the next turn | killed | AControlsStart_WritesFrom_RightAfterTheHandlersTarget_InTheSameTurn |
| O5b | direct override set after the remap (not before) | killed | ADirectStart_SetsTheOverride_BeforeTheHandlersRemap |
| O6 | retarget restarts from the old from | killed | ARetarget_SupersedesWithoutAFinalWrite_AndStartsFromThePresentation |
| O7 | clear: override removed after mapping | killed | AClear_IsImmediate_TheOverrideGoesFirst_AndStaleTicksWriteNothing |
| O8 | configuration removed: the next change still animates | killed | RemovingTheConfiguration_LetsTheRunningTweenFinish_AndTheNextChangeIsImmediate |
| O9 | D4: a cleared axis keeps tweening | killed | Translation_AnAxisCleared_IsWrittenAtOnce_AndTheOtherTweensAlone |
| O10 | configuration over ambient | killed | TheAmbientCurve_BeatsTheConfiguration_NullKeepsIt_AndPassesNeverTakeIt |
| O11 | passes consume the ambient | killed | APassInsideAScopedCommit_NeverTakesTheAmbient |
| O12 | collapse AppTookOver into Completed | killed | Reasons_AnAppAbort_IsAppTookOver_AndWritesNothing, Reasons_AnAppSameHandleStart_IsAppTookOver_AndReactorsStart |
| O13 | process the settlement inside MAUI's stack | survived | equivalent: every consequence of a settlement is itself queued (killed with the manifest mutant, O15) |
| O14 | settle by handle instead of by generation | survived | equivalent: S9 aborts the previous generation before Animate, so no stale finished reaches a newer one (O20 kills exactly-once) |
| O15 | F3: register entries as they start + process inside Animate | killed | CompoundReducedMotion_CompletesOnceAfterTheSeal_WithEveryChannelSettledInsideItsAnimate |
| O15b | F3: register entries as they start (barrier intact) | survived | masked by the start barrier (killed together with it: O15) |
| O15c | F3: complete before sealing + process inside Animate | survived | masked by the start barrier (killed together with it: O15) |
| O16 | S9: no abort before a declared write | killed | S9_AChangedValueAbortsTheHandleOnce_AnUnchangedRenderAbortsNothing, S9_ADeclaredChange_StopsAnAppAnimation_And |
| O17 | C17(a): drain inside the callback | killed | C17a_AThemePassRetargetingTheSameChannelFromItsFinalWrite_StartsAfterUnwinding_AndCompletes |
| O18 | no watchdog | replaced | anchor changed with the watchdog ticket; see O18b |
| O19 | a Controls watchdog that writes | killed | TheWatchdog_LeavesALaterAppAnimationAlone, TheWatchdog_SettlesAnOrphan_WritingOnlyWhereOwnershipIsProven |
| O20 | no settled bit | killed | ExactlyOnce_ASecondFinishedForOneGeneration_IsIgnored |
| P1 | reset to declared at a retarget | killed | ARetarget_SupersedesWithoutAFinalWrite_AndStartsFromThePresentation, P1_ARetarget_KeepsThePresentedValue |
| P3 | clear the override unconditionally at completion | survived | masked by the current-generation guard (killed together: P3ab) |
| P4 | snap to declared at teardown | killed | P4_ATeardownKeepsTheValueItHad |
| G1 | invalidate measure on a channel write | killed | G1_ChannelWrites_NeverInvalidateMeasure |
| E1 | immediate logical unmount (no exits) | killed | AnExit_DefersCleanup_UntilFinalization |
| E2 | honour MarkDirty on a ghost | survived | masked by the batch loop's own Exiting check (killed together: E2b) |
| E3 | keep the plain root | killed | AWrapperWithSeveralRoots_DetachesItsPlainRootAtOnce_AndFinalizesAfterTheLaterExit |
| E4 | sync per completion | killed | TwoGhostsCompletingInOneTick_LeaveInStartOrder_ThenFinalize |
| E5a | finalize twice | survived | masked by the ledger's Released bits and Unmount's early return (killed together: E5ab) |
| E5b | release the ledger twice | survived | masked by the finalization phase (killed together: E5ab) |
| E6 | skip ghosts in the parent's recursion | killed | AnAncestorReplaced_FinalizesTheGhostAtOnce |
| E7 | F1: release the ledger only at the ghost's own finalization | killed | AMixedRootGhostWhoseParentDiesLate_ReleasesEveryNativeExactlyOnce |
| E8 | F4: clear the exit override at completion | killed | AnExitsPresentation_IsHeld_UntilItsNativeIsDetached |
| E9 | revive / key-match / move the ghost | killed | AReturningKey_MountsANewNode_AndTheGhostKeepsItsSlot, KeyedMoves_NeverMoveAGhost |
| E10 | exit starts from rest | killed | AnExitDuringItsEnter_StartsFromWhereTheEnterIs |
| E11 | finalization doesn't abort other channels | survived | masked by Unmount's own teardown (killed together: E11b) |
| E12 | wait forever for an app-taken exit channel | killed | AnAppTakingOverAnExitChannel_StopsTheExitWaitingForIt |
| E13a | isolate the root only | killed | Isolation_IsWrittenAtExitStart_OnEveryExitRoot |
| E13b | skip nested bridges | survived | equivalent: MAUI's input-transparency cascade climbs the bridge chain from the exit root (deviation 9) |
| E13c | keep focus | killed | Isolation_IsWrittenAtExitStart_OnEveryExitRoot |
| E14 | ghost non-list hosts | killed | HostsWithASingleChild_RemoveAtOnce |
| E15a | handle the error inside MAUI's stack | killed | AThrowingStep_FailsTheGeneration_WritesTheTargetOnce_AndNothingEscapesTheTick |
| E15b | a throwing finalization isn't reported | killed | ThrowingFinalization_StillRemovesAndReleasesTheGhost_AndReportsTheError |
| E15c | a throwing reporter propagates | killed | AThrowingReporter_IsTraced_AndNothingPropagates |
| RB1 | establish only channels with Reactor history | killed | AnAppOnlyRebind_AfterTheAppsAnimationsCompleted_ShowsBsValues, AnAppOnlyRebind_MidAnimation_WritesTheChannelsTheAppWasAnimating |
| RB2 | skip equal targets | superseded | the design since deviation 14 (F2a kills writing an equal target again) |
| RB3 | leave the app's animation running | killed | AnAppOnlyRebind_MidAnimation_WritesTheChannelsTheAppWasAnimating |
| RB4 | enter on a rebind | killed | ARebind_PlaysNoEntersOrExits_AndALateOldCompletionWritesNothing |
| RB5 | generation-only staleness | killed | ALateCallbackFromTheOldEpoch_IsStale |
| B1 | capture after the early return | killed | ABatch_CompletesAfterItsCommitsTweens_EvenWhenTheNodeWasAlreadyDirty |
| B2 | hang when nothing is dirty | killed | ABatchThatDirtiesNothing_CompletesAtOnce_Asynchronously |
| B3 | capture the innermost scope only | killed | AnOuterScopeWithNoChangeOfItsOwn_WaitsForItsInnerScopesTweens |
| B4 | complete on the first root to settle | killed | ABatch_OneRootUnmountsBeforeCommitting_WaitsForTheOther |
| B5 | complete at scope close | killed | ABatch_CompletesAfterItsCommitsTweens_EvenWhenTheNodeWasAlreadyDirty, ABatch_OneRootUnmountsBeforeCommitting_W |
| B6 | register on the UI thread when the post runs | killed | ABatch_RegisteredFromAnotherThread_BeforeTheScopeCloses_IsWaitedFor |
| B7 | keep a marshaled capture that dirtied nothing (re-anchored to deviation 39's check in round 8) | killed | AMarshaledSetterThatChangesNothing_ReleasesItsCapture, AMarshaledSetterOnAGhost_CompletesItsScopeWithoutAnUnrelatedCommit |
| B8 | wait for the successor of a retarget | killed | ABatch_NeverFaults_AndARetargetCompletesIt |
| K1 | Bézier evaluated as linear | killed | BezierPresets_MatchAHighPrecisionReference |
| K2 | no X clamp | killed | BezierControlPointsOutsideTheUnitRange_AreClampedAndReported_NonFiniteIsImmediate |
| K3 | no 10 s cap | killed | Durations_AreCappedAt10Seconds_AndNeverShortened |
| K4 | general formula at ζ ≈ 1 (cancellation) | killed | OverdampedAndCriticalSprings_AreMonotonic, Springs_MatchAConvergenceCheckedAdaptiveReference |
| K5 | normalize by r(T) | killed | Springs_EndAtTheExactTarget_AndAreNotNormalized |
| K6 | closed form perturbed by 1e-4 | killed | Springs_MatchAConvergenceCheckedAdaptiveReference |
| K7 | no spring cap | killed | SpringLengths_AtTheExtremes_AreBoundedWholeMilliseconds |
| K8 | cast without clamping | killed | SpringLengths_AtTheExtremes_AreBoundedWholeMilliseconds |
| K9 | round down | killed | SpringLengths_AtTheExtremes_AreBoundedWholeMilliseconds, TheSpringsLength_FollowsTheSettleEnvelope |
| K10 | animate an invalid spring | killed | InvalidSprings_AreImmediate_WithOneReportPerCurve |
| O17b | C17(a): the transaction exit drains inside the callback | survived | masked by R-1's queued start (killed: R1a, O17) |
| O17c | C17(a): a theme wake inside the callback runs the pass there | killed | C17a_AThemePassFromInsideTheFinalWrite_StartsAfterUnwinding_AndCompletes |
| E2b | honour MarkDirty on a ghost (both guards) | killed | AGhost_TakesNoReconciliation_NoState_NoProvider_NoThemePass |
| E5ab | finalize twice and release the ledger twice | killed | Finalization_RunsExactlyOnce_AndEachNativeIsReleasedOnce |
| RB2a | a rebind never force-writes a declared value (Controls) | killed | ARebindToAnEqualTarget_CancelsTheTween_AndForceWritesTheTarget, AnUnanimatedEqualTargetRebind_WritesNoChannel_ButADriftedOneIsWritten |
| RB2b | a rebind keeps a direct view's overrides | killed | ARebindToAnEqualTarget_CancelsTheTween_AndForceWritesTheTarget, AnUnanimatedEqualTargetRebind_WritesNoChannel_ButADriftedOneIsWritten |
| R1a | R-1: start inside a MAUI callback | killed | C17a_AThemePassRetargetingTheSameChannelFromItsFinalWrite_StartsAfterUnwinding_AndCompletes |
| R1b | R-1: abort inside a MAUI callback | killed | AnAbortRequestedInsideACallback_IsQueued_AndTheDeclaredValueIsWrittenAgainAfterIt |
| R1c | R-1: no reassert after a queued abort | killed | AnAbortRequestedInsideACallback_IsQueued_AndTheDeclaredValueIsWrittenAgainAfterIt |
| P3b | P3: settle without the current-generation guard | survived | masked by the generation argument (killed together: P3ab) |
| E11b | finalization and unmount don't abort the subtree's tweens | killed | AnExit_LeavesOtherChannelsRunning_AndFinalizationAbortsThem |
| S1 | a closed scope stays visible to flowed contexts | killed | WorkTheActionLeftRunning_SeesNoScopeOnceItCloses |
| W1 | the watchdog's timer holds its generation strongly | killed | APendingWatchdog_KeepsATornDownViewNoLongerAlive |
| G2 | no re-entrancy guard for an inline scheduler | killed | the test host died of a stack overflow (exit 134) |
| P3ab | P3: clear unconditionally and without the current-generation guard | killed | P3_AStaleCompletion_LeavesTheNewerGenerationsOverride |
| RM1 | an async scope that never closes its frame | killed | WorkTheActionLeftRunning_SeesNoScopeOnceItCloses |
| O18b | no watchdog (the timer never scheduled) | killed | TheWatchdog_SettlesAnOrphan_WritingOnlyWhereOwnershipIsProven |
| T1 | a step allocates | killed | ATick_AllocatesNoMoreThanMauisOwnAnimation |
| F2a | write channels already at B's value | killed | AnUnanimatedEqualTargetRebind_WritesNoChannel_ButADriftedOneIsWritten |
| F2b | skip a drifted declared channel | killed | AnUnanimatedEqualTargetRebind_WritesNoChannel_ButADriftedOneIsWritten (survived until the test drifted a declared channel) |
| F2c | leave a drifted undeclared channel (a local value) alone | killed | AnAppOnlyRebind_AfterTheAppsAnimationsCompleted_ShowsBsValues |
| F2d | ignore the channels something was animating | killed | AnAppOnlyRebind_MidAnimation_WritesTheChannelsTheAppWasAnimating |
| F2e | probe the handles even on an idle manager | killed | ARebind_ProbesNoHandle_WhileTheManagerIsIdle_AndEveryHandleWhileAnythingRuns |
| F2f | never probe the handles (every manager idle) | killed | ARebind_ProbesNoHandle_WhileTheManagerIsIdle_AndEveryHandleWhileAnythingRuns, AnAppOnlyRebind_MidAnimation_WritesTheChannelsTheAppWasAnimating |
| F2g | probe only while the ticker is idle (inverted) | killed | ARebind_ProbesNoHandle_WhileTheManagerIsIdle_AndEveryHandleWhileAnythingRuns, AnAppOnlyRebind_MidAnimation_WritesTheChannelsTheAppWasAnimating |
| W2a | the watchdog never writes a Controls view (F5 as designed) | killed | TheWatchdog_LandsAControlsTweenMauiStoppedTicking_WhenTheValueIsStillItsLastWrite, TheWatchdog_SettlesAnOrphan_WritingOnlyWhereOwnershipIsProven |
| W2b | the watchdog writes a Controls view whatever it shows | killed | TheWatchdog_LeavesALaterAppAnimationAlone, TheWatchdog_WritesNothing_WhenTheValueChangedSinceItsLastWrite |
| G2a | a child root ignores its owner's exit (G2) | killed | ACellInsideAGhost_DoesNotReportControlledInput, ACellInsideAGhost_TakesNoStateDrivenReconciliation |
| G3a | a child root doesn't take its owner's commit (G3) | killed | ScopeOnAParentStateChange_TracksTheCellAnimationsItCauses |
| G4a | a release settles every captured contribution (G4) | killed | TwoMarshaledSetters_FirstNoOpDoesNotReleaseTheSecondChangesScope |
| G4b | a release clears the pending curve despite other captures (G4; round 7: drops every outstanding capture) | killed | TwoMarshaledSetters_FirstNoOpDoesNotReleaseTheSecondChangesScope |
| G5a | a waiting enter doesn't hold its operation (G5) | killed | PendingEnter_AsyncWaiterWaitsUntilTheHandlerArrives, AnAbandonedWaitingEnter_ReleasesItsWaiter |
| G5b | an abandoned waiting enter isn't released at teardown (G5) | killed | AnAbandonedWaitingEnter_ReleasesItsWaiter |
| G5c | an abandoned waiting enter isn't released at a rebind (G5) | killed | AnAbandonedWaitingEnter_ReleasesItsWaiter |
| G6a | a rejected mark keeps its capture (G6) | killed | AScopedChangeOnAGhost_LeaksNoCurveIntoTheNextCommit, AScopedChangeOnAnUnmountedNode_SettlesItsWaiter_AndLeaksNoCurve, GhostStateChangeAsync_CompletesWithoutAnUnrelatedCommit |
| C3a | a new ghost takes an already exiting host (C3) | killed | RemovingAWrapper_LetsAnAlreadyExitingChildFinishItsOwnExit |
| S9a | S9 aborts on every Controls view | killed | S9_APlainViewsDeclaredChange_LeavesAnAppFadeStartedInTheSameTurn |
| S9b | S9 aborts only for an animating change | killed | S9_AChangedValueAbortsTheHandleOnce_AnUnchangedRenderAbortsNothing, S9_ADeclaredChange_StopsAnAppAnimation_AndItsValueStays, R4_AnAppThatRestartsOnceWhenCancelled_EndsAfterMauisSecondPass |
| F2e′ | probe every channel (C4) | killed | ARebind_ProbesOnlyChannelsThatAreDeclaredOrSet |
| F2f′ | never probe (C4) | killed | ARebind_ProbesOnlyChannelsThatAreDeclaredOrSet, AnAppAnimationOnAStoppedTicker_IsStillStoppedByARebind, AnAppOnlyRebind_MidAnimation_WritesTheChannelsTheAppWasAnimating |
| F2g′ | probe only declared channels (C4) | killed | the same three |
| C4a | probe only while the ticker runs (deviation 14's gate) | killed | AnAppAnimationOnAStoppedTicker_IsStillStoppedByARebind |
| D4q | a stale queued abort still runs after a newer start (deviation 28) | killed | AQueuedStart_SupersededOrCancelledBeforeTheDrain_NeverAnimates |
| DR1 | the drain fallback runs until the queue is empty | killed | ADrainThatKeepsQueueing_ReportsOnce_RunsBoundedPerPost_AndEmpties |
| K11 | a spring evaluated at half its time | killed | Springs_MatchAConvergenceCheckedAdaptiveReference |
| WD1 | the watchdog's grace is always 500 ms | killed | TheWatchdogsDeadline_IsTheLengthPlusTheLargerOfTheLengthAnd500ms |
| AF1 | Step runs on whatever thread MAUI calls it (deviation 31) | killed | AForceFinishOffTheUIThread_IsMarshaled_ThenLandsAndTheGhostLeaves |
| AF2 | a disabled final step waits for finished (deviation 31) | killed | AForceFinishedStepWithoutFinished_SettlesTheExit |
| AF3 | the marshaling lambda inside Step | killed | ATick_AllocatesNoMoreThanMauisOwnAnimation |
| V1a | a Controls rebind's queued abort has no owner guard (deviation 32) | killed | AQueuedRebindAbort_DoesNotAbortTheGenerationStartedAfterTheRebind |
| V1b | a direct rebind's queued abort has no owner guard (deviation 32) | killed | the same |
| V2 | a queued waiting-enter start ignores a rebind (deviation 33) | killed | AWaitingEnterWhoseHandlerConnectedBeforeRebind_DoesNotStartOnTheNewItem |
| V3a | a marshaled setter's capture is ready at once (deviation 34) | killed | ACommitBeforeTheMarshaledSetterRuns_DoesNotConsumeItsCapture, ATweenCompletingWhileALaterCaptureIsPending_DoesNotSettleTheWaiter |
| V3b | a commit takes captures that aren't ready | killed | the same two |
| V3c | a release settles a contribution an earlier commit gave operations | killed | AMarshaledNoOpAfterAnEarlierCommit_KeepsWaitingForThatCommitsTween |
| V3d | a commit registers a contribution a pending capture holds | killed | ATweenCompletingWhileALaterCaptureIsPending_DoesNotSettleTheWaiter |
| V3e | an off-thread `MarkDirty`'s capture is ready at once | killed | AnOffThreadMarkDirtysCapture_IsNotTakenByACommitBeforeItsPostRuns |
| V4a | a child with its own capture doesn't take its owner's waiters (deviation 35) | killed | AChildWithItsOwnCapturedScope_StillContributesToItsParentScopesWaiter |
| V4b | a child's own curve loses to its owner's | killed | AChildWithItsOwnCapturedScope_AnimatesWithItsOwnCurve |
| V4c | a child's operations don't count toward inherited waiters | killed | AChildWithItsOwnCapturedScope_StillContributesToItsParentScopesWaiter, ScopeOnAParentStateChange_TracksTheCellAnimationsItCauses |
| V5 | a child root renders under an exiting owner (deviation 36) | killed | ACellInsideAGhost_DoesNotRebindOrRunNewEffects |
| V6 | the posted step reads `SystemEnabled` when it runs (deviation 37) | killed | ADisabledFinalStepPostedFromAnotherThread_StillSettlesAfterMotionIsReenabled |
| V6b | the posted finished reads `SystemEnabled` when it runs | killed | AnOffThreadFinished_KeepsItsForceFinishEvidence |
| L1a | no deadline for a waiting enter's placeholder (deviation 38) | killed | AWaitingEntersPlaceholder_ReleasesItsWaiterAtTheDeadline_AndTheEnterStillPlays |
| L1b | the deadline acts on an enter that already started | killed | AWaitingEntersDeadline_AfterTheEnterStarted_ReleasesNothing |
| L1c | a late enter registers with the completed operation | survived | equivalent: a completed operation ignores later registrations (it can't complete again, and G1 cleared its waiters); clearing it is for clarity |
| L1d | the deadline's ticket isn't cleared when the placeholder goes | killed | APendingEnterDeadline_KeepsATornDownViewNoLongerAlive |
| V7a | release only when the whole root has nothing pending (deviation 39) | killed | ANoOpSetter_DoesNotChangeAnAlreadyPendingScopedAnimation (marshaled; its render-thread case is the control, green either way) |
| V7b | an already-dirty node's mark isn't a request | killed | AMarshaledSetterOnAnAlreadyDirtyNode_KeepsItsCapture |
| V7c | a rejected mark counts as a request | killed | AMarshaledSetterOnAGhost_CompletesItsScopeWithoutAnUnrelatedCommit |

G1's fix deleted what its mutant changed (an operation no longer lists its entries), so G1 has no mutant: its guard is
the GC test, which fails on any path that keeps a removed sibling. O15, O15b, O16, O19, the geometry mutant G1, RB1, RB3,
RB2a, RB2b, R1b, B1, B7, E2 and E2b were re-anchored to the round-6 code; F2e–F2g were redefined for deviation 26's
filter (F2e′–F2g′). Round 7 re-anchored AF1–AF3, O15–O15c, G4a, G4b, B1, RB3 and F2e′–F2g′ to its code and reran them
at `bb3ca399` (all as before: O15b and O15c masked, the rest killed); its own 18 mutants are above (V3e, V4b, V6b and L1c rerun at `30d5d8b4`), 17 killed
and L1c equivalent. `test_paired.py`'s own mutants (the missing-row check, the union in `--combine`, the direct
registry's bounds, GC-free maxima) are killed too.

The gate's restated budgets (deviation 15) have their own positive controls in `test_paired.py` (`AnimBudgets`: a
fling over the unanimated longest + 5 ms fails, one far over 50 ms but within it passes; the per-host budget follows the
abort control and falls back to 25 µs; two runs combine under rule 1), and 7 mutants of `summarize_anim` (the ceiling
absolute or loosened, the abort bound dropped, mis-scaled or unbounded, the long-frame rule dropped, the verdict forced)
are all killed.

#### 3.12.5 Compatibility (§3.7)

| Check | Result |
|---|---|
| API index against the pre-move baseline | SignaturesGen run on Mac before (`8bc7eb03`) and after the move: byte-identical outputs; the committed `skills/reactor.api.txt` and its plugin copy are untouched. (The Mac generator drops XAML-generated members both times — the positive control that the instrument reads the real assembly.) |
| A precompiled old consumer | A console app compiled against the **pre-move** `Reactor.dll` (built on Mac) exercising records, `+`, `\|`, `with`, deconstruction, equality, a user record derived from `Transition`, `Curve.Ease(int, Easing)` and the presets, `AnimationConfig(…)`, `ElementTransition(…)`, `.Animate`/`.Transition` and `AnimationScope.WithAnimation`, then run unchanged against the post-move `Reactor.dll` + `Microsoft.UI.Reactor.Core.dll`: identical output (27 lines), exit 0. Positive control: the same run against a post-move build without `TypeForwards.cs` fails with `TypeLoadException` for `Curve` |
| WinUI build and unit tests | `Reactor.csproj` and `Reactor.Tests` (which covers the moved types: `AnimationScopeTests`, `TransitionEngineTests`, `AnimationBugTests`, `AnimationExtrasEqualityTests`, `AnimateScopeDisciplineTests`, the analyzer tests) type-check on Mac with 0 diagnostics. They can't run here (the test host loads `Microsoft.WindowsAppRuntime.dll`): **Windows CI** runs them, with the WinUI selftests |
| The docs topic | The template's only change is its snippet's source path; the region it extracts is byte-identical (the file moved unchanged; the region appears verbatim in the compiled `docs/guide/animation-pipeline.md`). `Reactor.DocPipeline` is a Windows tool: recompiling there is the **Windows CI** step |
| Analyzers | `REACTOR_ANIM_003` fires on the MAUI `AnimationScope` (`WithAnimation` and `WithAnimationAsync` with a post-await mutation) and not on a synchronous lambda: a probe project referencing `Reactor.Analyzers` as an analyzer against `Reactor.Maui`. The MAUI package doesn't ship the analyzers (open item) |
| MAUI aliases | `Easing.CubicOut` with `FadeToAsync` and `Curve.Ease(800, Easing.CubicOut)` compile with MAUI's implicit usings and the package's (the device test project's `Animation_Ports`, the probe, `AnimationReadmeTests`); `Transition.Fade` and `Edge.Left` resolve through the aliases; no CS0104 |
| Release builds | `dotnet restore Reactor.Maui.slnx -p:Configuration=Release`, then `dotnet build Reactor.Maui.slnx --no-restore -c Release`: 0 warnings, 0 errors (`b545c97f`, and again at `b5d03888` after round 2). `Reactor.slnx` in Release is the **Windows CI** step |
| Trimmed and AOT | The WinUI sample's trimmed and NativeAOT publish is Windows-only (**Windows CI**). The MAUI shipping gate (§2.14 premise 10) gained an animated view in round 2 — a label with `.Animate(Curve.Linear(300))` changing its opacity, and one with an exit `.Transition(Transition.Fade + Transition.Slide(Edge.Left), …)` removed — on the packed packages: Mac Catalyst Debug 11/11 (0.69 at 120 ms, 0.2 at the end; the exit kept, then gone), NativeAOT 9/9 plus the hot-reload skip, 0 IL warnings naming Reactor; headless 4/4 (no manager: both land at once) |

#### 3.12.6 Devices

`AnimationFixtures.cs`: 20 fixtures in round 1 (`Animate_Channels`, `Animate_RenderMidTween`, `Transition_EnterExit`,
`Ghost_Isolation`, `Geometry_Presented`, `Transition_TornDown`, `Animation_Cells`, `Animation_ReducedMotion` and
`Animation_ThemeMidTween` on both registries; `Animate_Interop` and `Animation_Ports` on Controls, where MAUI's own
calls live). Full suites at `4be707d7` (every fixture that isn't on demand), the simulators with
`REACTOR_HOST_MOTION=1`:

| Device | Fixtures | Passed | Skipped | Failed |
|---|---|---|---|---|
| Mac Catalyst (this Mac, 120 Hz) | 319 | 291 | 28 | 0 |
| iPhone simulator `FBB64EA5` | 319 | 290 | 29 | 0 |
| iPad simulator `222A93E8` | 319 | 300 | 19 | 0 |
| Android emulator-5560 | 319 | 299 | 20 | 0 |

What the device runs showed, beyond the passes:

- **C3 on every channel, both registries, four devices:** no first moving frame at the target, the model holds
  `from` at the end of the commit's turn, every frame shows the latest written value at offset 0 or 1, linear tweens
  monotonic, the end at the declared value; enters at a first and a later mount alike.
- **Exits in VStack, HStack, Grid, FlexLayout and AbsoluteLayout:** siblings keep their frames, the child count drops
  by one at finalization, the cleanup runs after the exit (≈ 510 ms for a 500 ms exit). The F1 ghost: P and X1 are
  released once through the ledger, X2 with its ancestor (its handler gone), nothing twice.
- **Isolation:** taps at the ghost and its descendants reach nothing (Apple: the hit test lands on the layout;
  Android: no click), the proxies hide it, a focused `Entry` inside loses focus (and on Android the IME), and a
  returning-key replacement beside it takes taps and focus. VoiceOver and TalkBack were not driven by hand (open item).
- **Geometry:** taps at the presented centres of translated, scaled and rotated buttons reach them on all four; an
  arrange in the middle of a translation tween regressed the presented value in 0 frames everywhere (C16's one iPhone
  direct frame didn't recur).
- **S7–S9 and `CancelAnimations`** with MAUI's real calls: Reactor stops writing when the app takes over; a declared
  change cancels the app's animation (its task returns `true`) and its value stays; `CancelAnimations` holds the value
  and the next change starts there.
- **Cells:** no tween survives a retirement (default cells) or a rebind (`ReuseItemTrees`); F2 on device: app-only
  `FadeToAsync`/`TranslateToAsync` on 24–78 cell views, mid-animation and after completion, every rebound view shows
  B's values (1/0).
- **Reduced motion** (iOS simulators and Android, runtime toggles): a tween switched off mid-way completes at its
  target, a change while off lands at once, back on it animates. Mac Catalyst has no host-driven toggle (skipped).
- **A theme switch mid-tween:** Reactor writes nothing to the tweening view inside the switch; the tween keeps its
  progress (MAUI's ticker doesn't catch up a stall, C2); a themed opacity animates under its host's `.Animate`.
- **The ports (§3.3):** Reactor's scrim, panel and needle against `FadeToAsync`, `TranslateToAsync` and
  `RotateToAsync` started in the same turn differ by 0 in every sampled frame; `WithAnimationAsync(Curve.Ease(200))`
  completes after ≈ 207–210 ms.
- **Found on device and fixed:** the watchdog's timer kept a torn-down view alive (deviation 10, `Transition_TornDown`
  on Mac Catalyst).

Round 2 (deviation 14) re-ran the `Animate_`, `Animation_` and `Transition_` fixtures at `b5d03888` on Mac Catalyst
(15 passed, the 2 reduced-motion fixtures skipped as before) and Android emulator-5560 (17 passed), `Animation_Cells`
included on both registries, and at `a08906bd` (Mac Catalyst the same; Android below). Full suites at `9e313f97`, the
simulators with `REACTOR_HOST_MOTION=1`:

| Device | Fixtures | Passed | Skipped | Failed |
|---|---|---|---|---|
| Mac Catalyst | 319 | 291 | 28 | 0 |
| iPhone simulator `FBB64EA5` | 319 | 289 | 29 | 1 (`Animation_ReducedMotion [direct]`, an instrument fix below) |
| iPad simulator `222A93E8` | 319 | 298 | 19 | 2 (`Animation_ReducedMotion`, both registries, the same) |
| Android emulator-5560 | 319 | 298 | 20 | 1 (`Animate_Channels [controls]`, open item) |

- **`Animation_ReducedMotion`'s "a change lands at once" read the presentation layer right after the dispatcher
  barrier.** On a busy simulator Core Animation hadn't committed yet: it read 0 while the model held 0.7 (the next
  phase started from 0.7), in 3 of 6 runs that night and in none of round 1's. The check now reads the model in the render's
  turn and the screen 100 ms later, where the 1500 ms tween it guards against would show ≈ 0.05: 2 + 2 runs on each
  simulator and one on Android, all passing (`AnimationFixtures.cs`).
- **`Animate_Channels [controls]` on Android, oracle (b)**: from 20:46 on 1 December the model was 0.4–1% past `from`
  at the end of the start's turn (0.994 for opacity as the process's first animation, 0.762 for translation in the full
  suite), in 6 runs of 6; it passed at 19:53 and in every earlier run, and failed the same with round 2's change
  reverted (the fixture never rebinds). The emulator's settings were the defaults (`animator_duration_scale` 1, no
  battery saver, thermal status 0). C18 (round 3) found the cause in plain MAUI: on Android the ticker's first fire runs
  inside the start's turn and, under load, ticks elapsed time — plain `FadeToAsync` reproduced it (0.9808). The oracle
  was wrong for Android, not the product: (b) now checks C3's tick form — the start's first write is `from`, the model
  holds the latest value written in the turn, and no write lands without a fire. With the emulator loaded the advance
  recurred (`writes [1, 0.9872]` in one of two runs) and the fixture passes; unloaded, the turn shows the one fire
  and the single `from` write.
- **Round 3's Android full suite** (`380d6292`): 298 passed, 20 skipped, 1 failed — `Animate_Channels` passes on
  both registries; `Animation_ReducedMotion [controls]` failed once: switched off mid-tween at 0.81, the view stopped at
  0.77 instead of completing at 0. It passed in the 9 runs that followed (with C11 beside it) and in every earlier one:
  1 of 12 on Android. The shape is a tween MAUI stopped ticking without force-finishing it. MAUI force-finishes only
  if its ticker is still running when `SystemEnabled` turns false (`Ticker.OnSystemEnabledChanged`), and Android may
  cancel the infinite `ValueAnimator` for a zero duration scale before the scale listener runs — suspected, not
  reproduced in plain MAUI yet. C11 shows plain `FadeToAsync`'s task still pending after the switch in 5 of 9 runs.
  Reactor's watchdog then settled the generation without a write on a Controls view (F5), so the view kept 0.77.
  Round 4 (deviation 16): the watchdog now lands the target when the property still holds the generation's last write
  (`TheWatchdog_LandsAControlsTweenMauiStoppedTicking_WhenTheValueIsStillItsLastWrite`); `Animation_ReducedMotion`
  then passed 10 runs of 10 on Android. The race didn't recur in them, so the device fixture didn't exercise the fix.
  If it recurs, the view lands at the watchdog's deadline (3 s for the fixture's 1500 ms tween), after the fixture's
  300 ms read, which would still flag it.

**Round 6** (the pr-review fixes) split `Animation_Cells` into `Animation_Cells` and `Animation_CellsReuse` (22
animation fixtures; each skips with a reason when a sub-case can't be reached), gave the fixtures positive controls,
and added a mid-exit leg to `Animation_ReducedMotion`. That leg found deviation 31 on Android. Full suites at
`ae3636a6`, every device with `REACTOR_HOST_MOTION=1` (now opt-in in `run.sh`, restoring the host's own values):

| Device | Fixtures | Passed | Skipped | Failed |
|---|---|---|---|---|
| Mac Catalyst | 321 | 293 | 28 | 0 |
| iPhone simulator `FBB64EA5` | 321 | 292 | 29 | 0 |
| iPad simulator `222A93E8` | 321 | 302 | 19 | 0 |
| Android emulator-5560 | 321 | 301 | 20 | 0 |

The shipping gate after round 6 (the analyzers packed into the MAUI package): headless 4 checks, 0 failures, and
`REACTOR_ANIM_003` is the only Reactor diagnostic in the consumer (its `AnalyzerProbe.cs`, 2 hits); Mac Catalyst Debug
12 checks and NativeAOT 10 checks (Hot Reload skipped), 0 failures, 0 IL warnings.

**Round 7** (the verification fixes, deviations 32–38) changed lifecycles shared by both registries and no
Apple-specific code, so the full suites ran again on Mac Catalyst and Android at `30d5d8b4` (`REACTOR_HOST_MOTION=1`);
the iOS simulators rest on round 6's runs and Mac Catalyst:

| Device | Fixtures | Passed | Skipped | Failed |
|---|---|---|---|---|
| Mac Catalyst | 321 | 293 | 28 | 0 |
| Android emulator-5560 | 321 | 301 | 20 | 0 |

**CI (round 9).** The MAUI workflow's Mac Catalyst job (run `46852659630`) failed 15 animation fixtures with motion off:
GitHub's macOS runner image turns Reduce Motion on (`configure-system.sh`: `defaults write com.apple.universalaccess
reduceMotion -bool true`), MAUI's Apple ticker reports `SystemEnabled = !UIAccessibility.IsReduceMotionEnabled`, and
every tween landed at once. The workflow now turns Reduce Motion off before the Mac Catalyst run (the hosted runner is
ephemeral, so nothing is restored); the iOS job's simulator has its own setting, off, and its animation fixtures
passed. Every animation fixture now checks MAUI's ticker first and skips, naming the setting, when the platform's
animations are off, so a host with motion off never reads as a product failure. Locally, with motion on, the full
Mac Catalyst suite ran every animation fixture as before (320 of 321 passed; `CarouselView_RefScrollTo [direct]`, a 4c
fixture this doesn't touch, failed once, as in 2 of 62 earlier runs, and passed on rerun); with Reduce Motion
switched on in the iPhone simulator, the `Animate_` fixtures skipped with the reason, and the setting was restored.
The same iOS CI run failed `CollectionView_RefsInItemComponents_FollowTheirCells [controls]` (4c, untouched here): no
cell was recycled that run (0 of 87 item trees; 16 in the two runs before, which passed).

#### 3.12.7 Performance (premise 8)

Measured with `REACTOR_BENCH_MODE=anim` (`AnimBench.cs`, Release) and gated by `paired.py --anim` against the budgets
§3.8 fixed before measuring, under 4d-1's protocol: rule 1 (a metric fails only if it misses in two runs of the same
instrument), in-process controls, and the measurement-change rule. Runs: Mac Catalyst `mac2`–`mac4` and, in round 2,
`mac5`–`mac6`; iPhone `iphone`/`iphone2`; Android `android`–`android3` and, in round 2, `android4`–`android7`; iPad
`ipad`/`ipad2`, and in round 4 (the fling's measurement change 4) `mac7`, `ipad3` and `ipad4`
(`~/.cache/devruns/4d2/bench`). Nothing of ours ran during a benchmark. `mac5` is void: the shared
machine was loaded by system daemons (`mediaanalysisd`, `PerfPowerServices`), the idle cell's rebind took 12.9 ms
against 6.2 ms in `mac4` and `mac6`, and the fling *without* animations had a 490 ms frame; it was run again as `mac6`.
Round 2's `paired.py --anim` (`b5d03888`) re-gated every earlier run with the restated budgets (deviation 15); the
verdicts below are that gate's, combined under rule 1 with `--combine` on the runs' `.gate.json`.

**Measurement changes** (each applied to every arm, each fixing a defect a control showed):
1. The cell arms first yielded before their timed operation in the arms without tweens and waited 100 ms in the
   in-flight arm. Instrumented on Mac Catalyst, every label's text update (animated or not) cost about 3× in the
   in-flight arm: the labels had been laid out there. Every arm now waits 100 ms.
2. The in-flight arm then still made one more render than the others, and on Android it came out *faster* than its
   idle control. Every arm now makes the same two renders (the second written at once where nothing tweens).
3. A control arm was added: MAUI's own `AbortAnimation` of four running `FadeToAsync`s on plain views — the platform's
   share of stopping animations in flight.
4. (Round 4, deviation 17.) The fling records, at every display-link or Choreographer callback, the garbage-collection
   count and the bytes allocated. The relative ceiling applies to the frames without a collection in either arm; the
   frames with one are reported, and the enter fades' allocation per fling is gated at 1.03× the arm without. The
   control that showed the defect is the unanimated arm itself: round 3's diagnosis found its longest frames as long
   as the enter arm's, in frames a collection landed in. The positive control still fails: `test_paired.py`
   (`test_the_ceiling_skips_frames_with_a_collection_and_allocation_is_gated`) fails a frame without a collection over
   the ceiling and 5% more allocation; mutants that measure every frame again or loosen the bound are killed.
5. (Round 5, deviation 18.) A control arm, `mauifade`: no Reactor animation; the cell's label, a Controls label on
   both registries (the only kind `FadeToAsync` takes), set to 0 and faded in by MAUI's `FadeToAsync(1, 300)` the first
   time it is configured, as an enter would be. With it in the run, the ceiling is that arm's longest frame without a
   collection + 5 ms, and the allocation bound is its ratio over the arm without + 0.03. The ratio comes from the
   Controls registry, where its cells are the arm's own; on the direct registry they are Controls labels, whose bytes
   aren't comparable. Runs without the arm keep change 4's form. The control demonstrating the defect is the arm itself
   on iPad (below). The positive control still fails: `test_with_the_plain_maui_fade_both_gates_follow_it`, where worse
   than the plain fade fails both. Mutants that ignore the arm or loosen the bound are killed.

| Budget | Mac Catalyst | iPhone | iPad | Android | Verdict |
|---|---|---|---|---|---|
| Per tick ≤ 1.2× `FadeToAsync` (1, 10, 100, 300 tweens) | 0.58–1.18×; one single miss (1.32×, Controls at 100 tweens), not repeated | 0.71–1.05× | 0.88–1.09×; one single miss (1.26×), not repeated | 0.72–1.19× | **pass** |
| 0 bytes per tick in Reactor's code | Controls bytes per fire equal MAUI's (direct: fewer); headless `ATick_AllocatesNoMoreThanMauisOwnAnimation` (mutant T1 killed) | equal | equal | equal ±0.3% | **pass** |
| Fling with enter fades: ≤ 2 long frames/s more | −0.67 to +0.67 /s | −0.33 to +0.33 | 0 to +0.67 | 0 to +0.33 | **pass** |
| … and no frame longer than the fling without animations' longest + 5 ms (restated from 50 ms) | Controls: 46/49, 48/44 ✗, 40/48, 46/51 (with/ceiling, ms; one single miss). **Direct: 63/59, 75/66, 65/57, 88/67 — four misses in four runs** | Controls pass; direct 323/304 ✗, 314/337 (single miss) | Controls 302/330, 361/327 ✗ (single); **direct 405/376, 388/379: two misses** | frames quantized at 16.7 ms: seven runs, single misses only (83/38 twice for Controls, 50/38 and 83/38 for direct, never in consecutive runs) | **misses on direct Mac Catalyst and iPad** (repeated, 4–29 ms over the ceiling), located in round 3: not an animation cost — the longest frame is where a garbage collection lands, in both arms (below); passes on Controls everywhere and on iPhone and Android |
| Cell rebind, 4 tweens in flight: per cell ≤ 0.25 ms p50, ≤ 0.5 ms p95 | +0.19–0.22 ms p50, ≤ 0.36 ms p95 (final instrument) | within noise (−0.4 to +0.08 ms) | within noise (in flight faster) | in flight 0.2–0.3 ms *faster* than idle (final instrument) | **pass** (Mac resolved; elsewhere no added cost resolved) |
| … per animated host ≤ max(25 µs, 1.25× MAUI's abort per host) p50 and ≤ max(50 µs, 1.25×) p95 (restated from 25/50 µs) | final instrument, `mac4` and `mac6`, abort control 188 µs p50 and 250–271 µs p95 (budgets 58.7 and 78–85 µs): p50 Controls 54.4 and 11.3, direct 46.6 and 50.7 — pass; **p95 Controls 89.3 and 85.7 (two misses, by 5% and 10%)**, direct 68.0 and 105.2 (single) | not resolvable | not resolvable | no added cost resolved (`android6`/`android7`: in flight 0.15 ms *faster* than idle; abort control 19 µs p50) | **p50 passes; the Controls rebind's p95 misses on Mac** — what Reactor adds over MAUI's abort there is F2's handle probes (four per retained host while anything runs, each allocating MAUI's key) |
| Cell retirement, 4 tweens in flight | −0.12 to +0.05 ms per cell | within noise | within noise | in flight 0.3 ms faster than idle (final instrument) | **pass** where resolved |
| Unanimated cell rebind (force-establish only) within max(3%, 2 s) of its plain render | +1.9 to +4.2% (one single miss); round 2 (`mac6`): −0.1%, direct +0.1% | −0.7 to +7.0% | +0.4 to +2.8% | Controls: round 1 **+20.0%, +22.5%, +13.7%**; the drift rule alone **+9.1%, +9.9%** (`android4`, `android5`); with the idle-manager probe skip **+2.2% and +20.5%** (`android6`, `android7`; tolerances 9.1% and 14.9%, the plain-render calibration moving 4.6% and 7.3% between identical arms); direct −4.0 to +5.1% | **passes on Android Controls by rule 1** after deviation 14 (one single miss on a noisy calibration) |

**Why the two budgets were restated** (deviation 15, orchestrator decisions under §2.14's pre-approval rule):

- *The fling's ceiling.* The control — the same fling without animations, measured in the same run — broke 50 ms on
  every Apple target (Mac Catalyst 39–62 ms, iPhone 289–332, iPad 322–374): an absolute ceiling measured the shared
  host, not Reactor. The relative ceiling applies identically to both arms, and it still fails what it exists for:
  `test_paired.py`'s positive control (an enter fling 9 ms over the unanimated one fails, one far over 50 ms but
  within the control's own worst frame passes), and the real data, where direct Mac Catalyst and iPad fail it.
- *The per-host budget.* On Mac Catalyst MAUI's own `AbortAnimation` of four running animations on plain views (the
  `maui/abort4` arm, in every run) costs 188–196 µs p50 — 47–49 µs per host, twice the 25 µs budget before any Reactor
  code. The restated budget is that control's cost per host plus 25%, never below the original. Its positive control:
  the same in-flight cost fails against a cheap abort control (the 25 µs floor) and passes against Mac's
  (`AnimBudgets.test_the_per_host_budget_is_bounded_by_mauis_own_abort`). Recorded as bounded by the platform.

**Where the direct fling's longest frame goes** (round 3, orchestrator decision A). A temporary diagnostic build
(`REACTOR_BENCH_MODE=flingprobe`; patch kept at `~/.cache/devruns/4d2/r3-flingprobe.patch`, reverted) ran the fling
arms with timers around every engine section — the cell's render and rebind, the commit, `StartPendingEnters`, each
start (MAUI's `Animate`, the watchdog), each step and write, settlement, aborts and the drain — snapshotted with the GC
counts and allocated bytes at every display-link callback, and attributed each of the five longest frames' work:

| | Mac Catalyst (2 runs, 4 measured iterations each) | iPad (1 run, 4 iterations) |
|---|---|---|
| Animation sections in any of the five longest frames | ≤ 1.1 ms (enters, starts, steps, settles, aborts, drains); 0 without enters | ≤ 1.1 ms; 0 without enters |
| The cell rebinds' commits in those frames | 10–30 ms for 15–22 cells, in both arms (direct ≈ 0.74 ms per cell with enters and without) | 71–112 ms, both arms |
| Allocated per 3 s fling | direct 11.4–12.5 MB with enters, 11.3–13.0 MB without; Controls 7.5–9.0 MB | direct 10.3–11.3 and 10.5–11.4 MB; Controls 6.1–7.6 MB |
| Longest frames with a garbage collection in them | direct 2 of 4 with enters, 2 of 4 without (68.3 and 65.0 ms, the arms' longest); Controls 1 of 4 and 0 of 4 | direct 4 of 4 in each arm; Controls 1 of 4 in each |

The enter fades add under 1.1 ms to the frames that set the maximum, and no allocation. What sets each arm's longest
frame is whether a collection lands in a frame that is already long (a burst of 15–22 cell rebinds), and the direct
registry's cells allocate about half as much again as Controls' with or without animations, so its arms meet more
collections: the unanimated direct arm reaches the same lengths (65.0 ms on Mac Catalyst, 371.9 ms on iPad). The
restated ceiling compares two single maxima, so it measures where collections land; with the timers on, the Mac
Catalyst runs gave 73.7 against 58.3 ms (run 1) and 68.3 against 65.0 ms (run 2). No product change follows: there is
no animation cost to remove. The direct registry's higher allocation per cell rebind is
present without animations and outside 4d-2's scope.

**Round 4: the fling under measurement change 4** (`23dea912`; ceiling over frames without a collection; allocation
per fling, enter against none, ≤ 1.03×):

| | Mac Catalyst `mac7` | iPad `ipad3` | iPad `ipad4` | Verdict |
|---|---|---|---|---|
| Controls: longest frame without a GC, with/without enters (all frames) | 46.5/45.6 (46.5/50.3) | 335.2/302.6 (335.2/330.5) ✗ | 266.4/282.5 (374.4/331.7) | pass (single miss on iPad) |
| Direct: the same | 54.0/50.4 (56.3/69.4) | 345.6/299.2 (349.3/366.5) ✗ | 344.9/290.7 (366.0/372.4) ✗ | **passes on Mac Catalyst; repeated miss on iPad** (46–54 ms over the unanimated arm, 41–49 over the ceiling) |
| Frames with a collection (without; with enters) | Controls 4; 6 — direct 5; 5 | Controls 3; 4 — direct 6; 7 | Controls 3; 4 — direct 6; 7 | reported |
| Allocation per fling, with/without enters | Controls 8.29/8.09 MB (1.026), direct 12.71/12.69 MB (1.002) | Controls 6.99/6.57 MB (1.063) ✗, direct 10.99/11.47 MB (0.959) | Controls 7.16/6.50 MB (1.100) ✗, direct 11.28/11.25 MB (1.003) | **direct passes; Controls passes on Mac Catalyst, repeated miss on iPad** |

**Round 5: the plain-MAUI control on iPad** (`ipad5`, `696e1efb` plus the arm):

| | none | Reactor's enter | MAUI's `FadeToAsync` |
|---|---|---|---|
| Controls: longest frame without a collection (ms) | 311.5 | 246.9 | 311.8 |
| Controls: allocated per fling (ratio over none) | 6.23 MB | 6.79 MB (1.090) | 7.56 MB (1.213) |
| Direct: longest frame without a collection (ms) | 283.6 | 292.8 | 327.4 (Controls labels) |
| Direct: allocated per fling | 10.77 MB | 11.10 MB (1.031) | 7.28 MB (Controls labels; not comparable) |

MAUI's own fade costs as much or more than Reactor's enter on every measure that compares: the Controls arm allocates
21% more with it (Reactor's enter 9%), and its longest frames are as long as or longer than Reactor's on both
registries. `ipad3` and `ipad4`'s misses (the direct arm 46–54 ms over the unanimated arm, Controls allocation +6% and
+10%) are within what the platform's own fade costs there. **Platform-bounded.** Under the restated gates (measurement
change 5) `ipad5` passes every fling row (ceilings 316.8 and 332.4 ms; allocation bound 1.243). No second run was
needed.

Long frames per second pass everywhere. `mac7`'s cell leg also missed the per-animated-host median (Controls 68.5 and
direct 103.6 µs against 57.3; per cell 274 and 414 µs against 250), which passed in `mac4` and `mac6`. The engine changed
only in the watchdog since `mac6`, and the cell arms never reach a watchdog. Under rule 1 the median is a single miss;
the p95 is the accepted item B.

**The unanimated tree against the 4d-1 head** (`paired.py maccatalyst --baseline <8b3bfd65>`, nine quadruplets after
two warm-ups, the default renderers benchmark): run 1 — the candidate passes every metric (render, layout and
allocations, four scenarios, both registries; the largest effects +12.0% on UpdateOne/direct/render against a 31.1%
tolerance and −3.1% on UpdateAll/controls/render); the injected arm X fails adequately on every metric it can reach;
the baseline-vs-baseline control misses UpdateOne/direct (layout and render), so under rule 1 the leg ran once more
(below). Run 2: the gate passes outright — the candidate passes every metric, the control is healthy everywhere, and X
fails adequately on every metric it can reach. **Under rule 1 the unanimated tree passes on Mac Catalyst**
(`paired.py --combine`: UpdateOne/direct's control missed only in run 1). As in 4d-1, the layout metrics and UpdateOne
are listed as unproven power (the injection can't reach them).

**On Android** (round 2, `paired.py android emulator-5560 --baseline <8b3bfd65>` at `9e313f97`, the slowest device and
the one where 4d-1 regressed): run 1 — the candidate passes every metric, the injected arm fails adequately on every
metric it can reach, and the baseline-vs-baseline control misses UpdateAll/direct/render (the candidate's +41.7% there
sits inside a 48.4% tolerance); run 2 — the gate passes outright (the largest candidate effects +14.4% on
UpdateOne/direct/render against a 36.8% tolerance and −14.2% on Reverse/direct/render). **Under rule 1 the unanimated
tree passes on Android** (`paired.py --combine`: the control missed only in run 1). The iPhone and iPad simulators
were not run (orchestrator decision): their premise rests on Mac Catalyst and Android, which bracket them (the fastest
and the slowest device), and on the headless engine tests, which run the same code.

**Round 6 on Mac Catalyst** (`mac8`, at `ae3636a6`, after deviation 26's probe filter): every per-tick, fling and
unanimated-rebind row passes, and so do both registries' rebind rows: the Controls per-animated-host p95 is 74.8 µs
against 84.1 (item B, accepted in round 3, is now met), the median −40.7 against 48.0. One row misses: the direct
retirement's median, 534 µs per cell over the idle arm (133 µs per host against 48.0), with a noisy calibration that
run (the identical render arms 5484 and 4218 µs). `mac7` passed it, so under rule 1 it is a single miss;
`paired.py --combine` on `mac7` and `mac8` passes every row (mac7's rebind misses are single misses too). The fling
passes on both registries with the plain-MAUI fade arm present (Controls ceiling 51.5 ms, longest 46.5; direct keeps
change 4's bound, 60.4 ms, longest 50.0; allocation 1.036 against the fade's 1.049 + 0.03, direct 0.979).

On the simulators the cell legs are not resolvable at the budgets' scale: a cell's rebind costs 5–6 ms there with
±2 ms of variation between arms that do the same work. Headless, on MAUI's real Tweener, Reactor's own rebind with four
tweens in flight costs ≈ 5 µs more per cell than without (Controls 23 against 18 µs; direct 38 against 34 µs, 200
rebinds each).

#### 3.12.8 Open items

1. **Windows-only steps** (CI): `Reactor.Tests` (the moved types' tests compile on Mac with 0 diagnostics), the WinUI
   selftests, `dotnet build Reactor.slnx -c Release`, the docs topic recompiled by `Reactor.DocPipeline`, and the
   trimmed and NativeAOT WinUI sample publish.
2. **Premise 8's misses** (the restated budgets, rule 1):
   - **The direct registry's fling on iPad.** Under measurement change 4 (frames without a collection; allocation
     ≤ 1.03×), which the direct registry keeps (deviation 30): its longest frame with enters is 345.6/304.2,
     344.9/295.7 and 292.8/288.6 ms over three runs (with / ceiling), and its allocation +0.3%, −4.1% and +3.1%. A
     repeated miss on the ceiling, by 4–49 ms on frames of about 300 ms. It is recorded as bounded by the platform:
     round 3's timers found at most 1.1 ms of engine work in those frames, and on the Controls registry MAUI's own
     fade costs as much (deviation 18). There is no like-for-like direct control (`FadeToAsync` takes only Controls
     views). Mac Catalyst passes (`mac7`).
   - **The Controls rebind's per-host p95 on Mac Catalyst — accepted as bounded by the platform** (orchestrator
     decision, round 3), **and met since round 6** (`mac8`: 74.8 µs against 84.1, after deviation 26 probes only the
     declared or set channels). Before it: 89.3 µs against a budget of 84.7 (`mac4`) and 85.7 against 78.1
     (`mac6`); the median passed in both (54.4 and 11.3 µs against 58.7). What Reactor added over MAUI's own abort
     there was F2's handle probes, four per retained host while anything ran, each allocating MAUI's `AnimatableKey`
     and `WeakReference`; MAUI has no allocation-free way to ask whether a handle runs (`AnimationIsRunning` builds
     the same key), so the filter skips the probe instead.
   - **The direct retirement's median on Mac Catalyst** (`mac8`): a single miss under rule 1 (`mac7` passed it) on a
     run whose identical calibration arms differed by 30%.
   - The simulators' cell legs, which don't resolve differences at the budgets' scale.
   - The unanimated-tree premise against the 4d-1 head passes on Mac Catalyst and Android (two paired runs each); the
     simulators rely on those and the headless tests.
3. **Assistive technology by hand:** VoiceOver and TalkBack were not driven; the proxies (`AccessibilityElementsHidden`,
   `ImportantForAccessibility`) are checked on every device.
4. **The analyzers' wording on MAUI.** They ship in the MAUI package now (deviation 30); `REACTOR_ANIM_003`'s message
   still says WinUI's scope is `[ThreadStatic]`, where MAUI's flows with the execution context (deviation 2): the
   advice holds, the reason given is WinUI's.
5. **MAUI issues to file** (§3.10), plus deviation 12's hijack of a later same-key animation by an orphaned tweener.
6. **The fling's gates on iPad are platform-bounded** (§3.12.7, round 5): MAUI's own `FadeToAsync` on the same
   cells costs as much or more than Reactor's enter, and the gates now follow it (deviation 18). Mac Catalyst passes
   with the plain-MAUI arm (`mac8`).
7. **§3.10's questions.** Deviation 16 answers one: a Controls channel MAUI stopped ticking is landed by the watchdog
   when its value proves ownership. The rest stand: as built, a returning-key replacement doesn't take accessibility
   focus (the platform decides); the watchdog's grace and R-1's eight drains are covered headless only (their deadline
   and cap are now asserted exactly), and no device fixture provokes them.
8. **Deferred from the pr-review alternatives:** one re-armable watchdog timer per channel (today a `Task.Delay` per
   start): it saves a few allocations per start, not per tick, and re-arming must keep deviation 10's guarantee that a
   pending timer holds no view; left for a later change.

## 4. 4d-3: flow direction, `AutomationProperties` and the 🧪 modifiers

**Status: revision 2, characterized on four devices (§4.1.1 for rows A1–A7, `8d40528e`; §4.1.2 for rows A8–A16,
`cf3e8124`; §4.1.3 for the confirmation round's B1, B2 and B4); built, as recorded in §4.12.** Revision 1 answered both
families' review of revision 0 (`33cbffce`) through the orchestrator's decisions R1–R10, cited where they apply.
Decisions 1, 2, 5, 6, 7, 9 and 10 (§4.9) stand; 3 and 4 are revised and 8 is restated. Revision 2 applies the
confirmation round on revision 1 (`71ed0969`), which approved R1–R10 except three blockers:

| Blocker | Topic | Where |
|---|---|---|
| B1 | Android keeps the delegate chain: only MAUI's semantic wrapper is unwound, never a blanket null | §4.1.3 B1; AX5 |
| B2 | A ghost's freeze reaches its bridge, so Controls' logical propagation stops there | §4.1.3 B2; FD11 |
| B3 | The intrinsic's kind key includes the registry and the managed view's type | AX5; §4.7 |

It also records B4, the gate's Mac Catalyst image premise (§4.10 item 1).

Revision 1's decisions:

| Decision | Topic | Where |
|---|---|---|
| R1 | Inclusion in three layers (intrinsic, semantic promotion, declared), scoped to native identity | §4.1.2 A8, A8b; AX5 |
| R2 | A real post-mapping seam, with precedence over later semantic producers and guarded deferred work | §4.1.2 A9; AX6 |
| R3 | Exiting is the highest owner: the direction frozen at exit start, ghosts excluded from repair and capture | §4.1.2 A10; FD11, AX7 |
| R4 | The FD4 walk covers Shell's handlerless nodes and pages, realized cells and late content, and never prunes | §4.1.2 A11; FD4 |
| R5 | Z-index for bridged Controls children routed through the visual layout owner | §4.1.2 A12; LM1 |
| R6 | FD7 bounded at arrange: before the children's arrange, write on change, counted, benchmarked | FD7; §4.7, §4.8 |
| R7 | Physical geometry is a documented renderer difference from WinUI, not parity | §4.2; FD9 |
| R8 | Instruments: identity apart from the accessible name, pan positive controls, dispatch-only driver, RTL targets asserted, a rotation oracle with a negation mutant | §4.1; §4.1.2 A7, A13, A16 |
| R9 | RTL and inclusion across eligibility replacement, leaf bridges and recycled cells | §4.1.2 A14; FD12 |
| R10 | The system locale's direction characterized (a hard prerequisite); the host's accessibility tree read through XCUITest and uiautomator | §4.1.2 A15, A16; FD10 |

**How claims are marked.** A claim about device behaviour is marked **⟨An⟩**, the §4.1 row that settles it. Code is
cited at Reactor `0d3f78cc` (unchanged by the fixtures) and MAUI 11.0.0 `4e6582f7397a5736bc85984228c549d09a85a1de`
(paths under `dotnet/maui`).

**What 4d-3 adds.**

- **Flow direction.** `.FlowDirection(FlowDirection)` on views, pages and Shell, on both registries. The direct view's
  hard-coded `MatchParent` (`DirectView.cs` 90) becomes a field. On Apple platforms Reactor completes MAUI's
  propagation where it leaves the wrong native direction: a return to inherit, Shell's pages, CollectionView cells,
  and Controls views anchored in direct layouts. The bridge carries a direct view's direction to its Controls
  children. Geometry stays physical, a documented difference from WinUI (§4.4.1).
- **`AutomationProperties`.** WinUI's `.AccessibilityHidden()`, and MAUI's `IsInAccessibleTree` and
  `ExcludedWithChildren`, on both registries. Reactor owns the native write, because MAUI's mapping exists only for
  Controls views, never restores a cleared value, and loses to a later semantic description. Reactor writes it in
  three layers on each native, right after MAUI maps `Semantics` (§4.4.2).
- **The 🧪 modifiers, tested.** Opacity, Shadow, Clip, Rotation, Scale, Translation and ZIndex get device geometry,
  pixel and hit-test oracles; swipe and pan get real input; the semantic description, hint, heading level and
  AutomationId get readback from the platform's accessibility tree and from the host's (XCUITest, uiautomator). The
  characterization found defects in modifiers that the census counted as covered (§4.1.1 A4, A6; §4.1.2 A12): a
  cleared semantic value stays on the platform (on each registry, in a different case), and a z-index update never
  reaches the platform for a direct view or for a Controls view in a direct layout. 4d-3 fixes them.

**Scope.** No new channels, no new gestures, no WinUI change, and nothing in `src/Reactor` or `src/Reactor.Core`.

### 4.1 Characterization (device, `A11yCharacterization.cs`, `A11yCharacterization2.cs`, `A11yCharacterization3.cs`, `A11yReviewCharacterization.cs`, `A11yPlatform.cs`)

**Setup** is as in §2.1 and §3.1:

- **Baselines.** Plain MAUI 11.0.0 first, then the same trees through Reactor on both registries. Where Reactor has
  no API yet (a direct view's direction, `AutomationProperties` on a direct view, the proposed repairs), a prototype
  in the fixture assembly performs **MAUI's own mapping** on the native view (`A11yPlatform.PrototypeDirection`
  reproduces `ViewExtensions.cs` 130–181 line for line), so the rows measure what the design would do.
- **Devices.** Mac Catalyst 26.7 (this Mac's display), the iPhone 18 Pro simulator (iOS 27.0,
  `FBB64EA5-6625-489D-84CB-90A492AE66B1`), the iPad simulator (iOS 27.2, `222A93E8-ACFB-4F63-BB9F-9553F0E6A3EB`) and
  the Android 17 emulator (`emulator-5560`).
- **On demand.** `REACTOR_DEVICE_TEST_FILTER=Characterize_A11y`. Real iOS touches need `host-gestures.py` and
  `REACTOR_HOST_GESTURES=1` (§3.1, spec 904 §5.1).
- **The system locale** (A15). `REACTOR_APP_LOCALE=<tag>` launches the app in that language: iOS through the
  `-AppleLanguages (<tag>)` and `-AppleLocale` launch arguments, Android through the per-app locale
  (`cmd locale set-app-locales`, reset when the run ends). The fixture skips, with the reason, unless the app's layout
  direction is right to left.
- **The host's accessibility tree** (A16). A fixture logs `REACTOR-A11Y-DUMP <id>` and holds the screen for 8 s; on iOS
  `host-gestures.py` saves the XCUITest page source, on Android `run.sh` saves `uiautomator dump --compressed` (which
  keeps only the nodes accessibility services get), both to `artifacts/device-tests/a11y-<id>.xml`.

The fixtures log what they measure and assert only that each instrument works.

**Instruments.** Each is validated against its positive control before any row is read.

| Instrument | Reads | Positive control |
|---|---|---|
| Direction reader | iOS and Mac Catalyst: the native `SemanticContentAttribute` and `EffectiveUserInterfaceLayoutDirection`. Android: the resolved `View.LayoutDirection`. Both: Controls' managed `EffectiveFlowDirection` (`!` marks an explicit one) | A page set to RTL reads `forceRTL/RTL` (Apple) or `RTL` (Android) on its content, and `LTR` with no direction |
| Placement reader | Each child's window-frame left edge relative to its container's, for a `HorizontalStackLayout`, a `Grid`, a `FlexLayout` and an `AbsoluteLayout` of fixed-size boxes | The first stack child moves by 260 units between LTR and a page RTL on every device (the check in `A11yFlowNative`) |
| Ink reader | The horizontal extent of dark pixels in a label's or entry's own snapshot (§2.1's `Snapshot`), as fractions of its width | Black text in a 300-unit label reads `0.00–0.10` under LTR (asserted) |
| Accessibility proxy | iOS and Mac Catalyst, with UIKit's accessibility runtime loaded (`_AXSSetAutomationEnabled`, as spec 904's carousel fixtures): `AccessibilityLabel`, `AccessibilityHint`, the `Header` trait, `AccessibilityIdentifier`, `IsAccessibilityElement`, `AccessibilityElementsHidden`, `ShouldGroupAccessibilityChildren`. Android: `CreateAccessibilityNodeInfo()` (the AndroidX delegate MAUI installs runs in it): content description, text, `HintText`, `Heading`, `ViewIdResourceName`; and the view's raw and resolved `ImportantForAccessibility`. **The accessible name and the diagnostic identity are read apart** (R8): the name is the node's label, or content description, or text, never the identifier; an unnamed element is listed as `<unnamed Type id=…>` | A set description reads back on a label (asserted) |
| Exposure walk | The accessibility elements under a root, in order, by accessible name. iOS: UIKit's container rules (a hidden or zero-alpha subtree is skipped, an element ends the walk, else `accessibilityElements`, else subviews). Android: the framework's own `addChildrenForAccessibility` flattening from the root, keeping `isImportantForAccessibility()` views. In-process, so it models a screen reader's traversal; A16 compares it with the host's tree | A plain screen lists every label; `ExcludedWithChildren` removes a layout's labels (asserted non-empty) |
| Inclusion layers (A8) | The native inclusion flags (iOS `IsAccessibilityElement` and `AccessibilityElementsHidden`; Android the raw `ImportantForAccessibility`), and a three-layer prototype: write the **intrinsic** flags (a fresh native of the same kind with no semantics, read after its first layout), remove Android's accessibility delegate (the platform `SetAccessibilityDelegate(null)`), remap `Semantics` (MAUI's **promotion** recomputed), then apply each **declared** nullable flag on its own. The oracle is a fresh mount of the same final declaration: its flags and its exposure walk | A fresh plain image and a described one differ (promotion observed) on every device |
| Seam probe (A9) | Appends on the `Semantics` key of `ViewHandler.ViewMapper` and of the concrete mappers (`LabelHandler`, `ImageHandler`, `LayoutHandler`, `DirectLabelHandler`), a `Configure` (`.Set`) hook, Controls' `HandlerChanged` and `DirectView`'s handler hook, each logging its order and frame; and a callback posted at each, comparing the handler's platform view then and when it runs | Each probe fires at mount |
| Host tree (A16) | XCUITest's page source (iOS simulators) and uiautomator's compressed dump (Android): each node's class, name or label, content description, resource id and `accessible` | A plain label is listed with its text on both |
| Owner route (A12) | MAUI's layout command `UpdateZIndex` invoked on the child's visual layout owner (`DirectLayout.VisualParentOf`, or the direct parent) | The route raises a direct child |
| Rotation marker (A13) | The centroid of a 12×12 red marker at the start-top corner of an 80×40 white box, centred in a 200×200 white container, read from the container's snapshot; the oracle is the marker's unrotated centroid turned clockwise by θ about the container's centre. The mutant is the negated angle: written on the native, MAUI's next arrange re-applies the declared transform before the snapshot, so the mutant declares −θ | Within 3 units, and the mutant more than 6 units away (asserted to discriminate) |
| Presented-frame reader | The bounds after transforms in window coordinates: iOS `ConvertRectToView` on the outermost native (a clip or shadow wrapper included); Android the view's `Matrix` applied to its bounds, offset by its parent's window location | A 30-unit translation moves the centre by 30 ± 2 (asserted) |
| Pixel sampler | §2.1's `Snapshot` of a white container, sampled at points computed from presented frames | spec 904 §4's `Gate_Pixels_Sampler` (4c-3a) |
| Hit test | §3.1's `AnimTap`: iOS `UIWindow.HitTest` at a window point, mapped back to the named views; Android a real down/up pair dispatched to the decor view, counted by the buttons' click handlers | A tap at an untransformed button's centre reaches it |
| Z-order reader | iOS: the outer native's index among its superview's subviews and its layer `zPosition`. Android: the child index and `Z` | The Controls registry's `ZIndex(1)` moves the button to the top |
| Gesture driver | Android: touch events dispatched to the decor view in eight 16 ms steps (in process), and a real `input motionevent` drag from `run.sh` (`REACTOR-GESTURE`). iOS simulator: a real XCUITest drag from `host-gestures.py`. Apple platforms in process: MAUI's own recognizers driven through `setState:` (and `setTranslation:inView:` for pan), the only option on Mac Catalyst. **The Apple driver is dispatch-only** (R8): it proves that a recognizer's callback reaches the element, not recognition, distance or thresholds, and it can't produce a pan's `Running` updates (MAUI checks `NumberOfTouches`, which is 0 for a driven recognizer), so its pan values are recorded as unproven. A real pan's totals are read only after a non-zero `Running` update (its positive control) | A synthetic right drag on a swipe view reports `Right` (asserted); a target measured "under RTL" reads RTL first (asserted) |

**Rows.**

| Row | Measure | Predicted (cited) | Feeds |
|---|---|---|---|
| **A1 Flow, plain MAUI** | Stack, grid, flex and absolute children; a label's and an entry's alignment and ink; at mount under the page, the window, a layout; an explicit LTR inside RTL; a runtime flip, a later layout pass, a child added under RTL, a flip back to `MatchParent` and to explicit LTR; a layout's own explicit direction cleared | iOS maps `MatchParent` from the parent's native attribute and propagates only explicit ones (`ViewExtensions.cs` 130–181); Android leaves `MatchParent` to native inheritance (`ViewHandler.cs` 538–549, Android `ViewExtensions.cs` 367–389). Arrange mirrors a child within an RTL parent (`ViewHandlerExtensions.iOS.cs` 131–160, `.Android.cs` 104–129) | §4.4.1 FD1–FD5 |
| **A2 Flow through Reactor** | A1's tree as Reactor elements on both registries, plus Controls views anchored in direct layouts (a `BoxView`, a tapped label, the `FlexLayout` and `AbsoluteLayout` the direct registry renders as Controls): a page flip, a re-render, a mount under RTL, a child added by a render, an explicit direction on a stack (Controls: the property; direct: the prototype mapping), its clear, and the proposed repairs | Direct views follow the same mapping through their stock handlers; an anchored Controls view's `Parent` is its layout's bridge (`Bridges.cs` 339–343), which has no handler, so iOS's parent lookup finds nothing | FD3, FD6–FD8 |
| **A2b The anchored repair as a mapping** | A2's direct tree with a repair appended to `ViewHandler.ViewMapper`'s `FlowDirection` key | — | FD7 (rejected design) |
| **A3 Navigation chrome** | A `NavigationPage` with a pushed page, a `Shell` with two tabs and its flyout, LTR and RTL set on the window, the `NavigationPage` or the `Shell`: the bars' native direction, the back button's, tabs' and flyout header's positions | — | FD5 |
| **A4 Semantics** | Description, hint and heading level, and `AutomationId`, on a label, a button, an entry, an image and a layout: set, updated, each cleared, all cleared; a heading alone set and cleared; on plain MAUI (`ClearValue` to unset) and Reactor's two registries; the direct registry's clear and its proposed fix | iOS writes label and hint only from a non-null `Semantics`, and resets a non-layout on nothing (`SemanticExtensions.cs` 89–219); Android reads description and hint live in the node-info delegate, but the heading only from a non-null `Semantics` (Android `SemanticExtensions.cs` 13–118); Controls returns null when nothing `IsSet` (`SemanticProperties.cs` 94–108); a direct view writes null when all three are unset (`DirectView.cs` 291) | AX1–AX3 |
| **A5 AutomationProperties** | `IsInAccessibleTree` and `ExcludedWithChildren` on Controls views (set, updated, cleared; with a description before and after; together); on direct views by the prototype mapping, then renders that remap text and semantics, and MAUI's keys invoked on a direct view | Both mappings skip an unset value (`Element.iOS.cs` 11–42; `AutomationPropertiesProvider.cs` 151–163), and act only on a Controls `Element` (`Element.Mapper.cs` 20–21) | AX4–AX8 |
| **A6 Geometry** | On both registries, LTR then RTL: translation, scale and rotation (layout and presented frames, model values); `ZIndex` on two buttons in one cell (pixel, z order, hit test); opacity (pixel); `Clip` (pixels and taps on each half); `Shadow` (pixels on each side); each set, updated, cleared, and set at mount; the direct registry's z-index fix | Direct views remap `ZIndex` as a property (`DirectView.cs` 282), but MAUI maps it only as a command (`ViewHandler.cs` 95, 715–721), which Controls invokes (`VisualElement.cs` 2102–2106). `Clip` and `Shadow` force a Controls view (`ViewElement.cs` 106) | LM1–LM3, FD9 |
| **A7 Gestures** | `OnSwipe` and `OnPan` on both registries (the direct registry renders Controls views): the views and recognizers that result; synthetic drags in four directions, a drag under the threshold, a rotated view, a layout; real drags; the same under RTL | iOS rotates a swipe's direction by the view's rotation (`GesturePlatformManager.iOS.cs` 275–290) and reports pan in the view's coordinates (355–393); the threshold is 100 (`SwipeGestureRecognizer.cs` 11) | GS1–GS4 |
| **A8 Inclusion layers** (R1) | Per kind (a label, an image, a button, a layout) on both registries: the intrinsic flags at connect and after layout; the promotion by a description, a hint and a heading alone; the sequence description → exclusion → both cleared, by a naive algorithm (the flags captured at the first write, written back on clear) and by the three-layer prototype; every final state (description × `IsInAccessibleTree` × `ExcludedWithChildren`, 18) reached from a dirty native by both, against a fresh mount; and a replacement native (a clip added) | MAUI promotes on a description or hint (iOS `SemanticExtensions.cs` 196–216, Android `ViewHandler.Android.cs` 175–205) and never demotes | AX5 |
| **A8b Inclusion on retained cells** (R1) | A `CollectionView` with `ReuseItemTrees` whose items are images of three kinds — A described, B `AccessibilityHidden()`, C plain — scrolled so retained trees rebind across kinds: each rebound image against a fresh image of its new kind, naive and three-layer | — | AX5 |
| **A9 The seam** (R2) | The seam probe on both registries: the order of `Configure`, the `Semantics` mappings and the handler hooks at mount; a late `SemanticProperties` write, an app style with a semantic setter and a binding, each with Reactor's declarations unchanged; an equal Reactor render after them; a reconnect (the view removed, its handler disconnected, inserted again), with a callback posted before it | `ElementHandler.SetVirtualView` creates the platform view, sets the view's handler, connects, then maps every key (`ElementHandler.cs`); Controls' `HandlerChanged` fires from the handler setter | AX6 |
| **A10 Ghosts** (R3) | A label exiting over 4 s (a linear fade) beside a kept label, on both registries: its direction, place and ink while the page flips to RTL, returns to `MatchParent`, and its parent gets an explicit RTL | Ghosts take no reconciliation (§3.4.5 E2) but stay in their parent's native list and arrange | FD11, AX7 |
| **A11 Traversal** (R4) | (a) A plain MAUI `Shell` with two tabs: the Shell flipped to RTL and back to `MatchParent`; the pages' own `FlowDirection`; the Beta tab realized after the clear; a prototype walk alone, and after restoring the pages' declared direction. (b) A 200-item `CollectionView` on each registry: a page flip, the prototype walk, a clear, cells realized after the clear (scrolled to 150), the walk again, and an explicit LTR as the positive control | iOS's `ShellSectionRootRenderer.cs` 549–565 writes the Shell's direction onto a `MatchParent` page | FD4, FD5 |
| **A12 Bridged z-index** (R5) | Two overlapping buttons in a direct `Grid`, the first a Controls `Button` (its parent is the layout's bridge, `Bridges.cs` 334–343): z-index set directly on the Controls view and back, raised by a Reactor update; the same clip-wrapped and shadow-wrapped; a direct button whose z-index comes from a theme; a direct button replaced by a Controls one (a clip added after mount), then raised. Pixel at the overlap, the tap, and the native order, before and after the owner route | MAUI's `MapZIndex` invokes the layout's `UpdateZIndex` only when `view.Parent is ILayout` (`ViewHandler.cs` 715–721) | LM1 |
| **A13 Rotation** (R8) | The rotation marker at 30° and 90°, LTR and under a page RTL, both registries | Rotation is about the centre, clockwise | FD9, §4.7 |
| **A14 Lifecycle** (R9) | Under a page RTL on the direct registry: a direct label `AccessibilityHidden()` (prototype), then each eligibility replacement in both directions (a clip, a swipe, a style whose setter needs Controls); a leaf bridge (a direct label inside an anchored Controls `FlexLayout`); a 200-row `CollectionView` with `ReuseItemTrees`, scrolled so trees rebind (fresh cells as the positive control). Direction, ink side and inclusion flags | A replacement Controls view's parent is the bridge (FD7's case); a rebind remaps text (§3.4.6) | FD7, FD12, AX5 |
| **A15 System locale** (R10) | Launched in Arabic or Hebrew (`REACTOR_APP_LOCALE`): the app's and MAUI's layout direction; A1's tree on plain MAUI and A2's on both registries with nothing declared, then the page explicit LTR, then back to `MatchParent`; anchored Controls views; placement and ink | `Unspecified` views follow the app's direction on iOS; Android resolves the root's layout direction from the locale (`supportsRtl`) | FD10 |
| **A16 Host tree** (R8, R10) | Three screens, each dumped by the host: plain MAUI (a plain label, a described one, one `IsInAccessibleTree(false)`, a layout `ExcludedWithChildren`, an unnamed image with an `AutomationId`); a direct label with a description; the same after the description is cleared. Against the in-process exposure walk | — | AX1, AX3 |

#### 4.1.1 Results

Run on demand at the fixtures' commit on all four devices (13 fixtures each, every instrument's positive control
passing; A2b on the iPhone), twice: a first round, then a second with the refinements the first suggested (the explicit-LTR restore,
the clears, the proposed repairs, 150-unit vertical swipes). Real iOS touches ran on the iPhone; the iPad and Mac
Catalyst used the recognizer driver. Logs: `artifacts/device-tests/<platform>.tap` of each run.

**A1, plain MAUI.** The same on all four devices, except where noted.

| Case | Native direction (content) | Children's placement | Label, entry |
|---|---|---|---|
| No direction | Apple `unspec/LTR`, Android `LTR` | stack `0,40,80`; grid `10,70,130`; flex `0,40,80`; absolute `10` | left; ink `0.00–0.10` |
| Page RTL at mount | `forceRTL/RTL`, Android `RTL` | **mirrored in every layout**: stack `260,220,180`; grid `250,190,130`; flex `260,220,180`; absolute `250` | **right**; ink `0.90–1.00` (Apple's `TextAlignment` is `Right`; Android keeps `gravity Left, ViewStart`, which resolves right) |
| A layout RTL at mount | the same below it | mirrored | right |
| Window RTL at mount | **unchanged** (`unspec/LTR`, `LTR`), while Controls' managed direction is RTL | **not mirrored** | left |
| Page RTL, a stack explicit LTR | the stack and its children `forceLTR`; the rest `forceRTL` | only the stack unmirrored | right |
| Flip LTR → RTL after mount | as at mount, settled before the first sample (no extra layout pass needed) | mirrored; a child added later lands mirrored (`140`) | right |
| Flip back RTL → `MatchParent` | **Apple: every view stays `forceRTL`**, managed LTR. Android: back to `LTR` | **Apple: stays mirrored.** Android: restored | Apple: stays right |
| Then explicit LTR on the page | `forceLTR/LTR` | restored | left |
| A layout's explicit RTL cleared to `MatchParent` | **Apple: the layout `unspec`, its children stay `forceRTL`** (managed LTR). Android: restored | Apple: the layout's own arrange restores its children's places (`0,40,80`); their own content stays RTL | — |

So on Apple platforms MAUI propagates only an explicit attribute (`ViewExtensions.cs` 183–212): returning to
`MatchParent` leaves every descendant at the old direction, while an explicit value restores them. Android inherits
natively and has neither defect. `Window.FlowDirection` reaches no native view on any platform.

**A2, through Reactor.**

| Case | Controls registry | Direct registry |
|---|---|---|
| Page flip, mount under RTL, re-render, a child added by a render | as A1: every view `forceRTL`/`RTL`, every layout mirrored, text right | direct views as A1. **Apple: Controls views anchored in a direct layout stay `unspec/LTR`** (managed RTL through the bridge): a `FlexLayout` and an `AbsoluteLayout` there **don't mirror their children** (`f0@0`, `a0@10`) and a tapped label's text stays **left** (ink `0.00–0.09`). Android: correct, by native inheritance |
| An explicit RTL on a stack, page unset | the stack and its subtree `forceRTL`/`RTL`, mirrored | the prototype mapping: the direct stack and its direct children `forceRTL`, mirrored. An anchored `BoxView` is placed mirrored (its parent's arrange does it) but its own direction stays `unspec`; its managed direction stays **LTR** on every platform, Android included (the bridge doesn't carry the direct stack's direction) |
| Page RTL, the stack explicit LTR | the stack's subtree `forceLTR`, unmirrored | the same |
| The stack's explicit direction cleared to `MatchParent` | as A1 | as A1 (the prototype's `MatchParent` reproduces it) |
| **The proposed anchored repair** (FD7) after a flip: each Controls view whose parent is a bridge gets its native direction from Controls' effective direction, then MAUI's propagation to its children | — | Apple: the `FlexLayout`'s and `AbsoluteLayout`'s children mirror (`260,220,180`; `250`), the tapped label's text goes right (ink `0.90–1.00`) |

**A2b, the repair as a mapping (rejected; all four devices).** A repair appended to `ViewHandler.ViewMapper`'s
`FlowDirection` key ran for the anchored layouts only on Apple platforms (`FlexLayout`, `AbsoluteLayout`; a `BoxView`
and a `Label` never reached it: Controls replaced the view mapper after their handlers' mappers chained the original,
as §3.1.1's first run found). After a page flip it ran **and was undone** on the Mac, the iPhone and the iPad: MAUI updates Controls' managed direction first, which
maps the anchored view, then its native propagation from the page reaches the anchored view by a direct call
(`UpdateFlowDirection`, not the mapper) and resets it to `unspec` through the bridge. Only a mount under RTL ended
right. The repair has to run after MAUI's propagation, not inside its mapping (FD7). Android needed no repair: its
anchored views were right in every case.

**A3, navigation chrome.**

| | `NavigationPage` | `Shell` tabs | `Shell` flyout |
|---|---|---|---|
| RTL on the window | nothing mirrors | nothing mirrors | opens on the left |
| RTL on the `NavigationPage` / `Shell` | **the bar doesn't mirror** on any platform (iOS's `MauiNavigationBar` stays `LTR/Unspecified`, the back button at the left, x̄ 38 of 402 on the iPhone; Android's `MaterialToolbar` stays `LTR`) | the bars go `ForceRightToLeft`/`RTL` and the tabs swap (Alpha at 244 of 402, Beta at 158) | opens on the right (the header at 241 of 402 on the iPhone, 872 of 1032 on the iPad, 2085 of 2245 on the Mac, 243 of 411 on Android) |

**A4, semantics.** The platform's readback; iOS, iPad and Mac Catalyst agree except that an image isn't an
accessibility element by default on the simulators (it is on the Mac).

| Case | Plain MAUI (`ClearValue`) | Controls registry | Direct registry |
|---|---|---|---|
| Set, updated | label, hint, `Header` trait / content description, `HintText`, `Heading` all follow; a layout with a description becomes one element | the same | the same |
| The description cleared, hint kept | the label's own text returns; a layout synthesizes its children's text | the same | the same |
| **All cleared** after a set | **Apple: the hint and the `Header` trait stay** on non-layouts (the layout is reset). **Android: `Heading` stays** | cleared (Reactor writes `null` with `SetDescription`/`SetHint`, so `IsSet` keeps `Semantics` non-null) | **Apple: the description, hint and trait all stay** (`label=D1 hint=H1 header=True`), so VoiceOver keeps reading the old text. **Android: `Heading` stays** |
| A heading alone, set at mount, then cleared | stays (Apple trait, Android `Heading`) | **stays** (nothing else was ever set, so `Semantics` is null) | stays |
| **Proposed fix** (AX1): an empty `Semantics` written instead of null | — | — | every value cleared on every device |
| `AutomationId` | iOS `AccessibilityIdentifier`; Android `ViewIdResourceName`. MAUI also writes it as the raw content description, and its accessibility delegate removes it from the node it builds, so it is **not** the accessible name (revision 0 read it as one, because the walk then listed names and identifiers together; corrected by A16, §4.1.2) | the same | the same; a changed id is ignored (applied once, spec 904 §4.17) |
| A description cleared on a non-layout that wasn't an element by default (an image on iOS) | it stays an element | — | the same |

**A5, `AutomationProperties`.** Apple and Android agree except where noted.

| Case | Plain MAUI | Direct views (prototype) |
|---|---|---|
| `IsInAccessibleTree` false on a label, button, entry | removed from the exposure walk (Apple `IsAccessibilityElement` false; Android `No`) | the same |
| `true` on a layout | it becomes one element (Apple; its labels are no longer reached); Android `Yes` (its labels still are) | the same |
| **Cleared (`ClearValue`)** | **nothing changes**: the views stay hidden, the layout stays an element | — (no mapping) |
| `ExcludedWithChildren` true on a layout | the layout and its labels leave the walk (Apple `AccessibilityElementsHidden`; Android `NoHideDescendants`) | the same |
| **Then false** | Apple: restored. **Android: stays `NoHideDescendants`** (false falls through to an unset `IsInAccessibleTree`) | — |
| **Cleared** | **stays hidden** on every platform | — |
| **`IsInAccessibleTree` false, then a description set** | **the description wins**: the label is exposed again (Apple's `UpdateSemantics` sets `IsAccessibilityElement`; Android's turns it `Yes`) | **the same, from a re-render that only sets the description** |
| A description first, then `IsInAccessibleTree` false | hidden (the later write wins) | — |
| A later description change | exposed again | the same |
| A text change (Text remapped) | no effect | no effect |
| Both on a layout | Apple: hidden (the hidden flag wins over an element); Android: `NoHideDescendants` | — |
| A child added to an excluded layout | — | hidden with it |
| MAUI's keys invoked on a direct view | — | **no effect**: the keys exist in `ViewHandler.ViewMapper`, and their mappings return for anything that isn't a Controls `Element` |

**A6, geometry.** Identical on all four devices, and on both registries except z-index.

| Modifier | Set / update / clear | Under RTL |
|---|---|---|
| `Translation(30, 0)` → `(50, 10)` → none | the presented centre moves by +30, then +50/+10; the layout frame never moves; the model reads 30, 50, 0 | **physical**: +30 moves right (iPhone centre 342 → 372) |
| `Scale(0.5)` → `1.5` | about the centre (presented 40×20 then 120×60, centre unchanged) | the same |
| `Rotation(30)` → `60` | about the centre (presented bounds 89×75, then 75×89) | the same model angle (no mirroring) |
| `ZIndex(1)` on the first of two buttons in one cell → the second `2` → none | Controls registry: the first goes on top (red at the corner, the tap reaches it, subview index 1 of 2), then the second, then document order. **Direct registry: nothing changes on update** (blue, the tap reaches the second, index unchanged). Set at mount, it works on both | the same |
| **Direct z-index fix** (LM1): MAUI's `ZIndex` command invoked after the update | the first goes on top | — |
| `Opacity(0.5)` → `0.25` | the pixel over white `(1, 0.5, 0.5)`, then `(1, 0.75, 0.75)` | the same |
| `Clip(0,0,50,60)` on a 100×60 button → `(50,0,50,60)` → none | the clipped half shows the background; **a tap on the clipped half still reaches the button** on every platform | **physical**: the left half stays visible under RTL |
| `Shadow` offset `(10,10)` → `(-10,10)` | a dark band below-right, then below-left | **physical**: offset `(10,10)` still falls below-right |
| `Clip` or `Shadow` on the direct registry | a Controls view (`Label`, `Button`) replaces the direct one, and the direct one returns when the clip or shadow is removed (§2.11's routing) | the same |

**A7, gestures.**

Revision 1 (R8) relabels the Apple driver as dispatch-only and adds real drags on the iPad (§4.1.2 A7).

| Case | Mac Catalyst (dispatch-only driver) | iPhone and iPad (real touches; other cases by the driver) | Android (touch events and a real drag) |
|---|---|---|---|
| Views | both registries: a Controls view in a `WrapperView`, four swipe recognizers or one pan recognizer on the wrapper; a direct `VStack` with `.OnSwipe` becomes a Controls `VerticalStackLayout` | the same | a Controls view with MAUI's touch listener |
| Swipe in four directions | the configured direction's callback runs (dispatch only) | real (right only, `host-gestures.py` drags horizontally): `Right` for a 200-unit drag in 150 ms, 3 of 4 on each device (the run's first drag, which WDA took 1.0–1.1 s to perform, wasn't recognized); the other directions dispatch-only, as on the Mac | `Right`, `Left` for 200 units, `Down`, `Up` for 150; nothing for 90 |
| Under the threshold (40 units) | — (the driver can't express distance; a driven 40-unit "swipe" reports `Right`, which proves nothing) | — | nothing (MAUI's threshold of 100) |
| A view rotated 90° | **a right swipe reports `Down`** (MAUI rotates the direction) | the same | **`Right`** (no rotation) |
| Pan | **unproven**: the driver produces no `Running` update (MAUI compares `NumberOfTouches`, which is 0 for a driven recognizer, and reports `Completed` at once) | real, after a `Running` update as the positive control: `Started`, `Running` 4 … 140 along x (iPad 4 … 136), `Completed` with **0, 0**; the iPad's first pan was cut short after one update (the first-drag delay) | `Started`, `Running` 15 … 159 (device-independent units), `Completed` with **0, 0** |
| Under RTL | dispatch only, unproven | **physical**: a real `Right`, and positive `Running` totals; the direct registry's targets read LTR until repaired (§4.1.2 A7) | **physical** |

**What the measurements establish:**

- Layout mirroring, text alignment and Shell's chrome follow MAUI's direction on every platform, on both registries,
  except two Apple-only defects: returning to `MatchParent` leaves descendants stale, and Controls views anchored in
  direct layouts never get a native direction. A third is MAUI's and cross-platform: `NavigationPage` bars never
  mirror, and `Window.FlowDirection` reaches no native view.
- Transforms, clips, shadows, swipe directions and pan translations are physical under RTL.
- Clearing a semantic value or an `AutomationProperties` value doesn't restore the platform on either platform; a
  semantic description defeats `IsInAccessibleTree(false)` when it is written after it.
- The direct registry's z-index updates never reach the platform (nor, §4.1.2 A12 found, do a Controls view's in a
  direct layout).
- Swipe thresholds and rotation differ between Apple platforms and Android.

**What they left open** (revision 0), and where revision 1 answers it:

- The system locale's direction: characterized in A15 (§4.1.2).
- Real VoiceOver and TalkBack traversal: the host's own trees are read in A16 (§4.1.2); no screen reader was driven,
  which stays a phase-5 shipping prerequisite (§4.10).
- Real touches on the iPad: A7 with host drags (§4.1.2). Mac Catalyst stays dispatch-only (no host driver).

#### 4.1.2 Review-round results (A7 revised, A8–A16)

Run on demand with the fixtures committed at `cf3e8124`, on all four devices: Mac Catalyst and Android ran every row;
the iPhone and the iPad ran every row with real drags from `host-gestures.py`; A15 ran on the iPhone (Arabic), the iPad
(Hebrew) and Android (Arabic). A9, A14 and Mac Catalyst's and Android's A11 were rerun after the fixtures' last two
changes (A9's log of the platform view, the ink classifier below); the iPhone's and the iPad's A11 used the earlier
classifier, whose readings agree with their positive controls. Every instrument's positive control passed. Two
fixture defects were found and fixed before these runs were read, and are recorded because they changed earlier
readings:

- **A12 and A13 rendered a different tree from the one they mounted** (without its wrapper), so the render replaced the
  root; revision 0's reading that z-index "works" for an anchored Controls child came from that.
- **The ink-side classifier** first counted a label as right-aligned when its ink string contained `0.9`. Right-aligned
  ink reading `0.84–1.00` counted as left, which made recycled RTL cells look stale on three devices. It now reads the
  ink's two ends (`A11ySide`: right if the ink starts past the middle, left if it ends before it), with fresh cells as
  the positive control.

**A7 revised (R8).** Every Apple driver result is now labelled *dispatch-only* and every driven pan *unproven*; real
pans are read only after a non-zero `Running` update (iPhone `Running` 4 … 140, iPad 4 … 136, Android 15 … 159, all
`Completed` with `0, 0`). Before measuring "under RTL", the fixture asserts the target's direction: **on the direct
registry, both targets read `unspec/LTR` on every Apple device** while the page was RTL. They are Controls views
anchored in a direct layout (`OnSwipe` and `OnPan` force Controls), so they are FD7's case, and revision 0's "under RTL"
measurement on that registry measured an LTR view. With the prototype repair applied first they read `forceRTL/RTL`, and
the real drags remain physical: `Right`, positive `Running` totals.

**A8, inclusion layers (R1).** The same on the iPhone, the iPad and Mac Catalyst except where noted.

| | Apple | Android |
|---|---|---|
| Intrinsic, at connect → after layout | label `element True`; image `False` (Mac Catalyst: the direct registry's image `True`, the Controls registry's `False`); **button `False` at connect, `True` after layout**; layout `False` | label `Yes`, image `Auto`, button `Yes`, layout `Auto`, the same before and after layout |
| Promotion | a description or a hint makes every kind an element; a heading alone promotes the label and the button but not an image or a layout | a description or hint: `Yes` |
| The sequence description → `IsInAccessibleTree(false)` → both cleared, **naive** (capture at the first write) | the image and the layout end as elements (`True`), so the walk lists `<unnamed MauiImageView>` or the layout instead of its children; a fresh one isn't | the image and the layout end `Yes` (fresh: `Auto`) |
| The same, **three-layer** | matches a fresh mount for every kind | matches, **once the platform delegate is removed** (the prototype's first Android run, which cleared it through `ViewCompat`, installed AndroidX's default delegate and kept the cleared image `Yes`) |
| The 18 final states from a dirty native | **three-layer 0 mismatches** on every kind, registry and device; naive 3 each for the image and the layout | three-layer 0; naive 2 each for the image and the layout |
| A replacement native (a clip added; on the Controls registry a wrapper around the same native) | the direct registry's replacement loses the declared `false` (`element True`, the walk lists the description); enforcing the three layers on the new native matches a fresh one | the same |

**Mac Catalyst anomaly.** A direct image's `IsAccessibilityElement` reads `True` even after a `false` write (A8b's fresh
B cell reads `True` there, while the Controls registry's reads `False`). Nothing in the fixtures explains it; it is open
item 1 of the implementation's characterization (§4.10), and gate premise 3 covers it.

**A8b, retained cells.** Fresh cells read A (described) `True`, B (hidden) `False`, C (plain) `False` on Apple (Mac
Catalyst's direct registry: all `True`, the anomaly); `Yes`, `No`, `Auto` on Android. Rebinding a retained image to a
new kind, the **naive** algorithm left every B→A image unexposed (`False`, fresh `True`) on every device and registry
(iPhone 2/2 and 4/4 wrong, Controls and direct; iPad 6/6 and 4/4; Mac Catalyst's Controls registry 5/5; Android 1/1
and 2/2), and most A→C images exposed. The **three-layer** algorithm, with the intrinsic taken from a fresh C cell,
got every rebind right on every device.

**A9, the seam (R2).** The same order on all four devices (frame numbers differ):

| | Controls registry | Direct registry |
|---|---|---|
| Mount | `Configure` runs for each view **before it has a handler**; then, per view, `ViewMapper.Semantics` → the concrete mapper's `Semantics` → Controls' `HandlerChanged`. So `HandlerChanged` comes **after** the bulk mapping | per view, `DirectView`'s handler hook **first** → `ViewMapper.Semantics` → `LabelHandler.Semantics` → `DirectLabelHandler.Semantics`. A callback posted from the hook finds the platform view **null** at the hook (`null → MauiLabel`, the same handler): MAUI's `ToHandler` sets the view's handler before `SetVirtualView` creates the platform view (`ElementExtensions.cs` 97–100), and `DirectView`'s setter only records it |
| A late `SemanticProperties` write, an app style setter, a binding (declarations unchanged) | each remaps `Semantics` through both appends (the binding twice) | — (direct views have no bindable semantics; a ref's `Set` writes the native) |
| An equal Reactor render afterwards | runs `Configure` again and maps nothing: the app's late values (`label=bound again hint=styled hint`) stay | — |
| A reconnect (new native) | `HandlerChanged(null)` → both `Semantics` appends → `HandlerChanged(handler)`; a callback posted before the reconnect runs against the new native | the hook twice, then the three `Semantics` mappings; the same stale callback |

So the `Semantics` key is the one point that runs after MAUI's promotion at every connect, reconnect and late
producer, on both registries; `HandlerChanged` is not (it precedes the mapping on the direct registry and follows the
promotion on the Controls one, but not later producers).

**A10, ghosts (R3).** Both registries alike.

| During the exit | Apple | Android |
|---|---|---|
| The page flipped to RTL | the ghost **moves and mirrors** with the page (`forceRTL`; x 20 → 82 on the iPhone, 1925 on the Mac) | moves and mirrors (`RTL`, ink 0.84–1.00) |
| Back to `MatchParent` | stays `forceRTL` and mirrored (A1's stale clear) | back to `LTR` |
| Its parent explicit RTL | `forceRTL` | `RTL` |

**A11, traversal (R4).**

| | Apple (iPhone, iPad, Mac Catalyst) | Android |
|---|---|---|
| A `Shell` flipped to RTL | content `forceRTL`, tab bar and navigation bar mirrored | mirrored |
| The `Shell` back to `MatchParent` | the bars return; **the page's content stays `forceRTL`**, because iOS's Shell wrote `RightToLeft` onto the `MatchParent` page's own `FlowDirection` (the pages read `RightToLeft, MatchParent`) | restored |
| A walk alone | 0 writes, nothing changes: the page now declares RTL, so the walk stops there | — |
| The pages' declared value restored (`ClearValue`), then the walk | restored, **2 writes**; the walk's trace passes the handlerless `FlyoutItem`, `ShellSection` and `ShellContent` to their pages | — |
| A tab realized after the clear | correct (`unspec/LTR`) | correct |
| A `CollectionView`'s realized cells after a page flip, both registries | **no cell takes the flip**, including cells realized after it (iPhone 20 → 30 realized, all `unspec/LTR`, left) | every cell `RTL`, right |
| The prototype walk including realized cells (bridges resolved on the direct registry) | every cell `forceRTL`, right (60 and 90 writes on the iPhone) | 0 writes |
| The page back to `MatchParent` | the cells stay `forceRTL`; cells realized afterwards are correct | restored |
| The walk again | every cell restored (61 and 91 writes) | 0 writes |

**A12, bridged z-index (R5).** Identical on the four devices: every update below leaves the pixel, the tap and the
native order unchanged, and routing MAUI's `UpdateZIndex` through the visual owner (here the `DirectGrid`) raises the
button (red at the overlap, the tap reaches it, index 1 of 2):

| Case | The Controls view's parent | Update without the route |
|---|---|---|
| `ZIndex` set directly on the Controls `Button`, and back | the bridge | no effect |
| Raised by a Reactor update | the bridge | no effect |
| Clip-wrapped, shadow-wrapped | the bridge (the wrapper is the native that moves) | no effect |
| A direct button whose `ZIndex` comes from a theme | the `DirectGrid` | no effect (revision 0's LM1: a property remap) |
| A direct button replaced by a Controls one (a clip added after mount), then raised | the bridge | no effect |

Mount-time order is right in every case (MAUI's layout inserts by z-index).

**A13, rotation (R8).** Within 0.1–0.6 units of the clockwise prediction at 30° and 90°, LTR and RTL, both registries,
on every device; the mutant (−θ) lands 36.6–36.9 units away at 30° and 73.2–73.7 at 90°. Under RTL the marker starts
at the right (the box's start) and turns the same physical way: rotation isn't mirrored.

**A14, lifecycle (R9).** Under a page RTL, the direct registry:

| | Apple | Android |
|---|---|---|
| The direct label, plain and `AccessibilityHidden()` | `forceRTL`, right; hidden | `RTL`, right; `No` |
| Each replacement (a clip, a swipe, a style setter that needs Controls) | **the Controls replacement is anchored: `unspec/LTR`, left, and `element True`** (its inclusion lost) | `RTL`, right, but `importance Yes` (its inclusion lost) |
| Back to the direct view | `forceRTL`, right, hidden again | restored |
| A leaf bridge (a direct label in an anchored `FlexLayout`) | **`unspec/LTR`, left** | `RTL`, right |
| Recycled cells (`ReuseItemTrees`) | fresh cells `forceRTL` right (positive control); every rebound cell `forceRTL` right (iPhone 23, iPad 42, Mac 20) | fresh and rebound `RTL` right |

**A15, the system locale (R10).** **iOS lays an app out right to left only for a language its bundle declares**: the
first iPhone run (culture `ar`, preferred language `ar`) read the app's layout direction `LeftToRight` and skipped, until
the test app's `Info.plist` declared `CFBundleLocalizations` (en, ar, he). MAUI's templates declare none. Then:

| | iPhone (ar), iPad (he) | Android (ar) |
|---|---|---|
| The app and MAUI | `UIApplication` and `RequestedLayoutDirection` right to left; the page's `EffectiveFlowDirection` RTL; the window's none | the configuration's layout direction and `RequestedLayoutDirection` RTL |
| Nothing declared, plain MAUI and both registries | every view `unspec/RTL`, every layout mirrored, text right; **anchored Controls views too** (they inherit natively) | every view `RTL`, mirrored, right, anchored views too |
| The page explicit LTR | Controls registry: everything `forceLTR`, unmirrored, left. Direct registry: direct views `forceLTR`; **anchored Controls views stay `unspec/RTL`, mirrored, right** (FD7's case, now visible without any declared RTL) | everything `LTR` |
| Back to `MatchParent` | **every view stays `forceLTR`, unmirrored, left** (A1's stale clear: under an RTL locale it leaves the page LTR) | everything `RTL` again |

**A16, the host's trees (R8, R10).**

| | iOS (XCUITest; the iPhone and the iPad agree) | Android (uiautomator, compressed) | In-process walk |
|---|---|---|---|
| Plain MAUI | `plain label`; `Described name` (identifier `host-described`); `hidden label` with **`accessible=false`**; the excluded layout's child absent; the unnamed image **`accessible=true`**, no label | `plain label`; `visible text` with content description `Described name`; the hidden label and the excluded child absent; the image present, **content description empty, resource id `…:id/host-image`** | iOS: `plain label`, `Described name` (no image); Android and Mac Catalyst: those and the unnamed image |
| A direct label described | `Direct name` | content description `Direct name` | the same |
| The description cleared | **`Direct name` stays** (A4's defect, seen by the host) | cleared (text `direct text`) | the same as the host |

So the AutomationId is never the accessible name: Android carries it only as the resource id. The one disagreement is the
unnamed image on iOS, which XCUITest calls accessible and the in-process walk doesn't (UIKit's `IsAccessibilityElement`
reads `false`); a screen reader settles it (§4.10).

**What revision 1's rows establish:**

- Inclusion needs all three layers per native; the naive algorithm fails on images and layouts on every device, on
  fresh, retained and replacement natives.
- The `Semantics` mapping is a seam both registries share, and the only one after every promotion; native identity
  changes under deferred work, and the direct registry has no platform view at its handler hook.
- Ghosts follow direction changes unless something freezes them.
- On Apple platforms MAUI's propagation misses Shell's pages (a one-way write) and CollectionView cells, for flips as
  well as clears.
- Z-index updates reach no Controls view in a direct layout; routing through the visual owner fixes every case.
- Anchored Controls views are wrong on Apple platforms after a replacement, under a leaf bridge, and under an RTL
  locale with an explicit LTR ancestor; recycled cells are right.
- The system locale works on both platforms with nothing declared, once iOS apps declare the language; the stale clear
  then leaves whole pages in the wrong direction.

#### 4.1.3 Confirmation-round results (B1, B2, B4; `A11yConfirmCharacterization.cs`)

**B1, Android's delegate chain** (emulator, both registries alike). A `CollectionView` (its `RecyclerView`'s delegate
gives collection info `60x1` and the scroll actions) and a tapped label (Controls' delegate gives the click action),
each described, hidden with `IsInAccessibleTree(false)`, then cleared and the inclusion toggled again:

| | `CollectionView` | Tapped label |
|---|---|---|
| Fresh | `RecyclerViewAccessibilityDelegate`; collection `60x1`; `scrollForward`, `scrollToPosition` | `ControlsAccessibilityDelegate`; `click` |
| Described | `MauiAccessibilityDelegateCompat > RecyclerViewAccessibilityDelegate`; all kept | `ControlsAccessibilityDelegate > MauiAccessibilityDelegateCompat`; `click` |
| Cleared by MAUI alone | **AndroidX's blank delegate; no collection info, no scroll actions** (MAUI's semantic clear drops the wrapped delegate) | kept (Controls' delegate is on top) |
| Cleared by revision 1's raw null | **no delegate; no collection info, no scroll actions** | **no delegate; no `click`** |
| Cleared with MAUI's wrapper unwound first | `RecyclerViewAccessibilityDelegate`; matches fresh | `ControlsAccessibilityDelegate > …`; `click`; matches fresh |
| Then hidden and restored | matches fresh | matches fresh |

**B4, image hiding** (gate premise 3). On Mac Catalyst a `MauiImageView`'s `IsAccessibilityElement` reads `True`
right after a `false` write, on both registries, with no mapping in between, before and after the image loads, and
with a description too; on the iPhone the same write sticks. `AccessibilityElementsHidden` hides the image on Mac
Catalyst (the exposure walk loses it, and clearing the flag brings it back). AX5's layer 3 uses that fallback for a leaf.

### 4.2 What WinUI has

Spec 902 §1's rule: where WinUI Reactor has the feature, the MAUI API takes its name and shape; a MAUI-only name needs
a reason here.

| Feature | WinUI Reactor | MAUI's own | 4d-3 |
|---|---|---|---|
| Flow direction | the `FrameworkElement.FlowDirection` property, through `.Set(…)` only; `RichTextRun.FlowDirection`; BiDi-aware `MarginInlineStart`/`End` and friends (`ElementExtensions.cs` 91–100) | `VisualElement.FlowDirection` (`MatchParent`, `LeftToRight`, `RightToLeft`), inherited | **`.FlowDirection(FlowDirection)`**: WinUI's property name as a modifier, MAUI's enum (WinUI's has no `MatchParent`) |
| Hidden from assistive technology | `.AccessibilityView(AccessibilityView)` (Content, Control, Raw) and its shorthand `.AccessibilityHidden()` = Raw (`ElementExtensions.cs` 3161–3175). Raw removes the element from the views screen readers use; its children stay | `AutomationProperties.IsInAccessibleTree` (`bool?`): false removes the view, its children stay; true makes the view one element (on iOS its children are no longer reached, ⟨A5⟩) | **`.AccessibilityHidden()`**, WinUI's name, which is exactly `IsInAccessibleTree = false` ⟨A5⟩ |
| A view as one element | none (Content and Control are UIA views, not grouping) | `IsInAccessibleTree = true` | **`.IsInAccessibleTree(bool)`**: MAUI's name, because WinUI has no counterpart for `true` |
| Hidden with its subtree | none (Raw hides one element) | `AutomationProperties.ExcludedWithChildren` | **`.ExcludedWithChildren(bool)`**: MAUI's name, no WinUI counterpart |
| Accessible name, help text, heading | `.AutomationName`, `.HelpText`, `.HeadingLevel(AutomationHeadingLevel)` | `SemanticProperties.Description`, `Hint`, `HeadingLevel` | already shipped as `.Semantics(description, hint, headingLevel)` (MAUI's grouping). Decision 6 proposes adding WinUI's three names |
| AutomationId | `.AutomationId` | `AutomationId` | unchanged |
| Opacity, rotation, scale, translation | `.Opacity`, `.Rotation`, `.Scale`, `.Translation` (compositor). **Under RTL the transform space is flow-relative**: `x = 0` is the leading edge (spec 066 506–507, its `CompositionModel` oracle), so a positive translation moves toward the trailing side | the same names; **physical** under RTL ⟨A6, A13⟩ | names unchanged; **physical**, MAUI's meaning: a documented renderer difference from WinUI (FD9, decision 8), not parity |
| Clip, shadow | no modifier (`.Set(…)` on the control's `Clip`, or a `ThemeShadow`) | `Clip` geometry and `Shadow.Offset`, physical ⟨A6⟩ | physical (FD9) |
| Pan | `.OnPan(onChanged, onEnded, onBegan, onCancelled, minimumDistance, axis, withInertia)` with `PanGesture` records in `src/Reactor/Input` | `PanGestureRecognizer` | **unchanged** (`.OnPan(Action<PanUpdatedEventArgs>)`); adopting WinUI's shape needs its records in the shared core and belongs with 4e's `OnPinch`, which shares them (decision 9) |
| Swipe | none | `SwipeGestureRecognizer` | unchanged (`.OnSwipe`) |

### 4.3 API

```csharp
namespace Microsoft.UI.Reactor.Maui;

public sealed record ViewModifiers
{
    // … existing members …
    /// <summary>The view's own direction; null inherits (MAUI's MatchParent).</summary>
    public FlowDirection? FlowDirection { get; init; }
    /// <summary>MAUI's AutomationProperties.IsInAccessibleTree; null leaves the platform's default.</summary>
    public bool? IsInAccessibleTree { get; init; }
    /// <summary>MAUI's AutomationProperties.ExcludedWithChildren; null leaves the platform's default.</summary>
    public bool? ExcludedWithChildren { get; init; }
}

public sealed record PageElement { /* … */ public FlowDirection? FlowDirection { get; init; } }
public sealed record ShellElement { /* … */ public FlowDirection? FlowDirection { get; init; } }

public static class ViewElementExtensions
{
    /// <summary>Lays the view and its subtree out left to right or right to left; MatchParent clears it.</summary>
    public static T FlowDirection<T>(this T element, FlowDirection direction) where T : ViewElement;

    /// <summary>WinUI's name: the view itself isn't exposed to assistive technology; its children are.</summary>
    public static T AccessibilityHidden<T>(this T element) where T : ViewElement;       // IsInAccessibleTree = false

    /// <summary>MAUI's name. True makes the view one accessibility element; false hides it (its children stay).</summary>
    public static T IsInAccessibleTree<T>(this T element, bool inTree) where T : ViewElement;

    /// <summary>MAUI's name: hides the view and its whole subtree from assistive technology.</summary>
    public static T ExcludedWithChildren<T>(this T element, bool excluded = true) where T : ViewElement;

    // Decision 6 (proposed): WinUI's names for the shipped semantics, each setting one field of .Semantics(...).
    public static T AutomationName<T>(this T element, string? name) where T : ViewElement;              // SemanticDescription
    public static T HelpText<T>(this T element, string? text) where T : ViewElement;                    // SemanticHint
    public static T HeadingLevel<T>(this T element, SemanticHeadingLevel level) where T : ViewElement;  // SemanticHeadingLevel
}

public static class ShellElementExtensions   // the existing class that holds PageElement's Shell modifiers (Shell.cs 97)
{
    public static PageElement FlowDirection(this PageElement page, FlowDirection direction);
    public static ShellElement FlowDirection(this ShellElement shell, FlowDirection direction);
}
```

`FlowDirection` and `SemanticHeadingLevel` are MAUI's enums, already in the package's implicit usings. Nothing moves to
the core and WinUI doesn't change.

**Ports, mapped:**

| Port pattern | Reactor |
|---|---|
| A localized page that flips direction (LocalizationDemo `SettingsPage.xaml.cs` 13–16) | `Page(title, content).FlowDirection(rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight)` (explicit both ways, FD2) |
| A decorative chart or shimmer hidden from screen readers (DeveloperBalance `CategoryChart.xaml` 14; WhatToEat's images and scroll views) | `.AccessibilityHidden()` |
| A check box made one element with a description (DeveloperBalance `TaskView.xaml` 61–62) | `CheckBox(…).IsInAccessibleTree(true).Semantics(description: title)` |

### 4.4 Rules

#### 4.4.1 Flow direction

- **FD1. The value.** `ViewModifiers.FlowDirection` (null = inherit, MAUI's `MatchParent`); `.FlowDirection(MatchParent)`
  stores null. It is **not a look property**: the inventory classifies it "layout direction" (§4.6), so theme values,
  styles and the look patch never touch it (decision 2). It never forces a Controls view (`NeedsControls` unchanged),
  so §2.11's eligibility is unaffected.
- **FD2. The Controls registry** writes `VisualElement.FlowDirectionProperty` with `Props.Set` (a set, an update, a
  clear by `ClearValue`), and MAUI's mapping does the rest: mirroring, text alignment, Shell's chrome ⟨A1, A3⟩.
- **FD3. The direct registry.** `DirectView` gains a declared direction field; `IView.FlowDirection` returns it instead
  of `MatchParent` (`DirectView.cs` 90). `ApplyModifiers` remaps `FlowDirection` (a property in MAUI's mapper,
  `ViewHandler.cs` 49) and invalidates the view's measure, so its parent re-arranges it (MAUI mirrors in the arrange)
  and it re-arranges its children ⟨A2's prototype⟩. MAUI's stock handlers then behave as on Controls views: iOS maps
  every value at connect (`MatchParent` from the parent's native attribute) and Android maps only explicit values
  (`ViewHandler.cs` 538–549).
- **FD4. The completion walk (Apple platforms; R4).** MAUI's Apple propagation leaves the wrong native direction in three
  places: a return to inherit (it propagates only explicit attributes, `ViewExtensions.cs` 183–212 ⟨A1⟩); a
  `CollectionView`'s cells, which take no direction change at all, flip or clear, including cells realized after a
  flip ⟨A11⟩; and Shell's pages, because iOS's Shell writes its direction onto a `MatchParent` page's own property
  (`ShellSectionRootRenderer.cs` 549–565), so a Shell clear leaves the page right to left ⟨A11⟩. So whenever a
  direction Reactor declares changes on a view, a page or a Shell (set, update or clear, on both registries), Reactor
  walks the changed node's subtree after MAUI's mapping, in the same turn.
  - **What it visits.** Every node reached through MAUI's visual children (`IVisualTreeElement`); Controls' logical
    children, which include Shell's handlerless `ShellItem`, `ShellSection` and `ShellContent`; a `ShellContent`'s
    realized page (`IShellContentController.Page`); an items view's realized cells (the cell roots Reactor mounted,
    §3.4.6, which MAUI's visual children don't reach); and bridges, resolved to their direct views
    (`ReactorVisualTree.Resolve`). It **never prunes**: it descends through a node without a handler, and past a node
    whose attribute already matches, because its descendants may not ⟨A11: the cells under a mirrored page⟩.
  - **Where it stops.** At a node with a declared direction of its own, which owns its subtree, and at an Exiting node
    (FD11).
  - **What it writes.** For each node with a native view and no declared direction: its parent's native attribute
    (`Force…` or `Unspecified`; an anchored Controls view takes its owner's, FD7). It writes only on change, and remaps
    `HorizontalTextAlignment` on a text view whose attribute it changed or whose alignment disagrees with its effective
    direction. The `IView`s keep reporting `MatchParent`, so a later ancestor change still reaches them through MAUI.
  - **Shell first.** Before walking a Shell, or a page under one, Reactor restores each of its pages' declared
    direction: `ClearValue` when Reactor declares none, Reactor's value otherwise ⟨A11: a walk alone writes nothing,
    because the page now declares RTL; the restore and the walk fix it in 2 writes⟩.
  - **Late content.** A cell bound or rebound later (realized, recycled, §3.4.6), and a Controls view attached later
    to a direct layout (FD7), are walked from their parent when the items view's or the owner's native attribute is
    `Force…`. With `Unspecified` all the way up (no direction declared, an RTL locale included) nothing runs, because
    UIKit's inheritance is right there ⟨A11, A15⟩. Content MAUI realizes itself (a tab realized after the change)
    resolves through MAUI's own mapping ⟨A11⟩.
  - **Oracle:** after any change, every view reads what a fresh mount under the same declarations reads (direction,
    placement, ink), Shell pages and realized and late cells included.

  Android needs none of it (native inheritance) ⟨A1, A11⟩. A direction the app sets on a page or a Shell outside
  Reactor stays MAUI's behaviour.
- **FD5. Pages and Shell.** `PageElement.FlowDirection` and `ShellElement.FlowDirection` write the page's and the Shell's
  property (both are Controls objects on both registries); FD4 restores Shell's pages and walks them. Shell mirrors its
  tab bar, navigation bar and flyout ⟨A3, A11⟩. A `NavigationPage`'s bar mirrors on no platform ⟨A3⟩: `NavigationStack`,
  `Tabs` and `Flyout` get no property in 4d-3, their pages carry it, and the bar's gap is documented as MAUI's (§4.10).
  The window gets nothing: `Window.FlowDirection` reaches no native view ⟨A1, A3⟩.
- **FD6. Bridges carry a direct view's own direction.** As with enabling (§2.8 rule 3), a direct view's bridge holds its
  declared direction as a local value (`MatchParent` when unset), so Controls' managed propagation gives anchored
  Controls views the right `EffectiveFlowDirection` under an explicit direct direction ⟨A2: LTR today on every platform⟩.
  The bridge stays inert (§2.11.1 rule 4): the write raises managed notifications only, and it happens in
  `ApplyModifiers`, never during an arrange (FD7).
- **FD7. Anchored Controls views get their native direction at arrange (Apple platforms; R6).** MAUI resolves a
  `MatchParent` view through `Parent.Handler.PlatformView` (`ViewExtensions.cs` 162–181). An anchored view's parent is a
  bridge with no handler, so the view stays `Unspecified` ⟨A2⟩. Under an explicit direction its layouts don't mirror and
  its text keeps the wrong side; under an RTL locale an explicit LTR ancestor doesn't reach it ⟨A15⟩. The same holds for
  a Controls view that replaces a direct one (eligibility, §2.11) ⟨A14⟩, and for direct views below an anchored Controls
  layout (a leaf bridge) ⟨A14⟩.
  - **Where.** Inside the direct layout's `CrossPlatformArrange`, **before** it arranges its children. For each
    Controls child with no declared direction, Reactor compares the child's native attribute with the layout's. On a
    difference it writes the layout's, then runs FD4's walk from the child, which reaches leaf bridges (MAUI's own
    `UpdateFlowDirection` doesn't resolve bridges). The child's own arrange, which mirrors its children, then sees the
    right direction in the same pass. MAUI's propagation from an ancestor resets the anchored view through the bridge
    synchronously, before the layout pass ⟨A2b⟩; the arrange runs after it, so the repair lands last. Every direction
    change is mirrored by an arrange that MAUI schedules itself ⟨A1⟩, and FD3 invalidates the direct layout's measure
    for its own changes.
  - **At attach**, too: a Controls child entering a direct layout (`Bridges.Attached`, an eligibility replacement
    included) gets the same write before its first arrange, so a replacement never shows a frame in the wrong
    direction.
  - **Bounded.** It writes only on change, so an unchanged re-arrange performs zero native writes and zero
    invalidations. It never writes managed state during arrange (the Controls view's `FlowDirection`, the bridge). It is
    re-entrancy safe: a write may mark the child for layout but never re-enters the running arrange (a per-layout flag;
    a nested arrange of the same layout skips the repair). A layout without Controls children pays one null check.
  - **Counted** (§4.7): native writes, measure invalidations and arranges, from the change until the tree settles.
  - **Rejected:** a mapping appended to MAUI's `FlowDirection` key, which MAUI's own propagation undoes and some
    handlers never reach ⟨A2b⟩; a repair after the arrange or a frame later, which shows a frame in the wrong
    direction (§4.7's mutant); an explicit direction on the anchored view, which changes what app code reads and stops
    MAUI's inheritance for it.

  Android needs nothing ⟨A2, A14, A15⟩.
- **FD8. Text.** Alignment follows the native direction; Reactor declares nothing for it. `TextAlignment.Start` is
  right under RTL on every platform ⟨A1⟩. FD4 and FD7 remap it with the attribute.
- **FD9. Physical geometry: a documented renderer difference from WinUI (R7).** Translation, scale and rotation, `Clip`
  geometry, `Shadow` offsets, swipe directions and pan translations are physical under RTL on every platform
  ⟨A6, A7, A13⟩, as MAUI defines them. WinUI's transform space is flow-relative (spec 066 506–507: `x = 0` is the
  leading edge), so the same Reactor code translates the other way under RTL there. Reactor keeps MAUI's meaning:
  reversing it would move every MAUI app's transforms under RTL, against MAUI's own handlers. It is recorded as a
  difference between the renderers (the README's list of differences from WinUI), not as parity.
  - **4d-2's animations** share the physical space: the translation channel animates physical values, and
    `Transition.Slide(Edge.Left)` enters from the left edge under RTL too (WinUI's from the leading edge).
  - **Reading-direction choices** (which edge a slide comes from, which way a carousel advances) use the **resolved
    effective direction**, inherited from an ancestor, a Shell or the system locale, never only the declared one
    ⟨A15: with nothing declared, every view is RTL⟩. 4d-3 adds no leading or trailing edge: the shared core's `Edge` is
    physical, and changing it is out of scope. A component reads the resolved direction from a Controls view's
    `EffectiveFlowDirection` (a ref); a hook for it is an open question (§4.10).
- **FD10. The system locale (R10).** Reactor never writes an explicit LTR to mean "inherit". An unset direction is
  MAUI's `MatchParent`, and FD4 and FD7 copy `Unspecified` where the parent is unspecified, so an RTL locale flows
  through UIKit's and Android's inheritance on both registries, anchored views included ⟨A15⟩. FD4 and FD7 fix the two
  cases the locale exposes: a clear that leaves a page `forceLTR`, and an anchored view that misses an explicit LTR
  ancestor ⟨A15⟩. **An iOS app must declare its right-to-left languages** (`CFBundleLocalizations` or `.lproj`
  folders), or iOS lays it out left to right in every locale ⟨A15⟩. The README says so, and the shipping gate's
  consumer declares one.
- **FD11. Exiting is the highest owner of direction (R3).** At exit start (§3.4.5 E2), alongside E9's isolation,
  Reactor freezes each exit root's direction. It writes the root's **resolved effective direction** (`LeftToRight` or
  `RightToLeft`, read from the native) as the root's explicit direction (Controls: `FlowDirection` with `SetValue`;
  direct: the field and a remap). A ghost takes no reconciliation, so nothing reads that managed value back. MAUI's
  propagation treats the root as explicit, so later flips and clears from ancestors stop at it on both platforms
  ⟨A10: without it the ghost's content changes direction mid-exit, and on Apple a clear leaves it stale⟩.
  - Its **slot** still follows its parent's arrange, like a live sibling's (E8 keeps the slot).
  - The freeze goes through the same declared-direction path as an app's `.FlowDirection(…)`, so a direct exit root's
    **bridge carries the frozen value too** (FD6; B2). An ancestor change that Controls propagates through the logical
    tree then stops at the bridge instead of remapping the ghost's anchored Controls descendants, which would reset
    them through the bridge on Apple platforms.
  - FD4's walk stops at Exiting nodes. FD7's repair inside a ghost layout copies the ghost root's frozen attribute to
    its anchored children, which keeps them frozen too.
  - A reconnecting ghost native maps the frozen value through its handler like any explicit direction.
- **FD12. Lifecycle (R9).** A native that replaces another is a new native. That covers eligibility in either direction
  (a clip, a shadow, a gesture or a style that needs Controls, §2.11) and a reconnect.
  - It gets its declared direction through its handler's mapping (FD2, FD3), FD7 at attach when it is anchored, and
    AX5's three layers on its new identity.
  - A leaf bridge is reached by FD7's walk.
  - A rebound cell (§3.4.6) applies a changed declared direction like any modifier. Under an unchanged ancestor
    direction, recycled cells are already right ⟨A14: 20–42 rebinds per device, all right⟩, and FD4's late-content
    rule covers an items view whose native attribute is `Force…`.
- **FD13. Other interactions.** Theme and style passes skip direction (FD1). `ReactorScrollView` and `CollectionView`
  follow MAUI's own RTL handling for scrolling (`MauiScrollView.cs` 652–686, 774–776), which 4d-3 doesn't change.

#### 4.4.2 Accessibility

- **AX1. A semantic clear restores the platform (direct registry).** Once a direct view has had semantics, clearing all
  three writes an **empty** `Semantics` (no description, no hint, `HeadingLevel.None`), never null ⟨A4: with null the
  description, hint and heading stay⟩. A view that never had semantics keeps null (no allocation).
- **AX2. A semantic clear restores the platform (Controls registry).** Reactor never `ClearValue`s a semantic property:
  it writes `null` for the description and hint (as today) and `HeadingLevel.None` for the heading, so MAUI's
  `Semantics` stays non-null and the platform clears ⟨A4: a heading alone, cleared with `ClearValue`, stays⟩.
- **AX3. `AutomationId` is an identity, not a name (R8).** It is unchanged (applied once, spec 904 §4.17). On Android
  MAUI writes it as the raw content description and its delegate removes it from the node it builds, so accessibility
  services see it only as the resource id ⟨A16⟩. Every oracle reads the accessible name and the identity apart (§4.1),
  and an unnamed element stays unnamed in them.
- **AX4. Reactor owns inclusion on both registries.** A view's inclusion is its declared `IsInAccessibleTree` and
  `ExcludedWithChildren`. One platform port writes it on the handler's platform view, MAUI's target (`Element.iOS.cs`
  11–42, `AutomationPropertiesProvider.cs` 151–163), in AX5's layers:
  - iOS and Mac Catalyst: `IsAccessibilityElement` from `IsInAccessibleTree`, `AccessibilityElementsHidden` from
    `ExcludedWithChildren`;
  - Android: `ImportantForAccessibility`: `NoHideDescendants` when excluded (MAUI's precedence), else `Yes` or `No`.

  Reactor doesn't set MAUI's attached properties: their mappings can't clear and act only on Controls views ⟨A5⟩
  (decision 4).
- **AX5. Three layers per native (R1).** Reactor computes a native's inclusion flags from three layers and writes them
  together, in order:
  1. **Intrinsic**: the flags the native has with no semantics and no declaration. Reactor takes it, in order of
     preference:
     - from the native itself, read just before Reactor's first semantic or inclusion write to it, when nothing has
       mapped semantics into it yet (its view had none at mount and has none now), and only once it has been laid out:
       an Apple button reads `False` at connect and `True` after layout ⟨A8⟩. A write needed before the first layout
       (an update in the mount's frame) can't read it, because its own write would change what a later read sees,
       so it falls through to the next source;
     - else from a **kind table** keyed by the registry (Controls or direct), the managed view's type, the handler
       type and the platform-view type (B3), filled by those reads. The registry and the managed type are in the key
       because the Controls and direct images share `ImageHandler`'s mapping and `MauiImageView`, yet differ on Mac
       Catalyst ⟨A8⟩;
     - else from **the platform's documented default for the platform-view type** (revision 2 replaces revision 1's
       probe, which would mount app elements outside their tree): UIKit's standard controls and text views are
       elements (`UIControl`, `UILabel`, `UITextField`, `UITextView`), other views aren't; on Android the read is
       always available, since a fresh native's importance is the same before and after layout ⟨A8⟩.
  2. **Promotion**: MAUI's own, recomputed. Before MAUI maps `Semantics`, Reactor writes layer 1 and, on Android,
     **unwinds only MAUI's semantic wrapper** (B1): when the top delegate is `MauiAccessibilityDelegateCompat`, its
     wrapped delegate is put back, and a raw `View.SetAccessibilityDelegate(null)` is used only when it wrapped none
     (AndroidX's `ViewCompat` null installs a default delegate, which keeps an `Auto` view important ⟨A8⟩). Any other
     delegate stays: a RecyclerView's (collection info, scroll actions) and Controls' tap delegate (the accessible click
     action) can't be rebuilt by a remap ⟨B1⟩. MAUI's mapping then finds no wrapper of its own, wraps what is there when
     the semantics need it, and has nothing to drop when they don't. (MAUI alone drops the wrapped delegate on a
     semantic clear, so a CollectionView loses its collection info; the unwind before the mapping prevents that.)
  3. **Declared**, last, each nullable flag on its own. iOS: `IsInAccessibleTree` → `IsAccessibilityElement`, and
     `ExcludedWithChildren` → `AccessibilityElementsHidden`, each only when set. Android: `ExcludedWithChildren` true
     → `NoHideDescendants`, else `IsInAccessibleTree` → `Yes` or `No`, else layers 1–2 stand. So
     `ExcludedWithChildren(false)` means "not excluded", and A5's Android `NoHideDescendants` is gone.

  **When.** Any change to an input recomputes all three at the next seam (AX6): either declared flag, the semantics (a
  clear included: AX1 and AX2 recompute the promotion, so a cleared view matches a fresh one), or the native's identity
  (a reconnect, an eligibility replacement, a cell rebind, FD12).

  **Scope.** Only natives whose view has had a declared inclusion or a Reactor semantic clear. Any other view costs
  nothing and keeps MAUI's behaviour.

  **Evidence:** 18 final states × 4 kinds × 2 registries on four devices, 0 mismatches against a fresh mount; retained
  cells rebound across kinds, 0 wrong; replacement natives match once enforced ⟨A8, A8b⟩. It also fixes A4's image,
  which MAUI leaves an element after its description is cleared.
- **AX6. The seam: around MAUI's `Semantics` mapping (R2).** Reactor prepends layers 1–2's preparation (the intrinsic
  write and the delegate unwind) and appends layer 3 to the `Semantics` key of `ViewHandler.ViewMapper`, which every
  handler on both registries reaches ⟨A9⟩, so every mapping pass computes the three layers in order without a second
  remap. It also appends to the key of any
  concrete mapper in its registries that owns the key (MAUI lets a derived handler own it, `VisualElement.Mapper.cs`
  40–47). The enforcement is idempotent and runs once per mapping pass per native, so two appends cost one.
  - **Why there.** MAUI's promotion happens in that mapping, so the enforcement sees the promoted flags and applies the
    layers last. It runs at every connect (the bulk mapping), every reconnect (a new native maps `Semantics` again)
    and every later semantic producer that goes through MAUI (`SemanticProperties` writes, app styles, bindings), on
    both registries ⟨A9⟩. So the declared inclusion takes precedence over all of them.
  - **Not `HandlerChanged`.** On the direct registry it fires before the platform view exists; on the Controls
    registry it follows the connect but no later producer ⟨A9⟩.
  - **Reactor's own writes.** Mount and update apply the element's semantics and declarations after `Configure`, the
    `.Set` escape hatch ⟨A9: `Configure` runs first, before a handler exists at mount⟩. A semantic change goes through
    the mapping, and the seam enforces after it. A change to the declarations alone runs the enforcement directly. An
    equal render does nothing ⟨A9⟩.
  - **The escape hatch, delimited.** A write that bypasses MAUI's `Semantics` mapping is the app's until Reactor's
    next seam: the next semantic mapping, declaration change or reconnect, not an equal render. That covers `.Set(…)`
    or a ref writing the native flags, and an app mapper appended after Reactor's. This is documented with `.Set`.
  - **Deferred work is guarded.** Anything that runs later carries the native identity it was issued for, the view's
    binding epoch (each cell rebind increments it, §3.4.6) and its exit state. That covers a layer-1 read and a probe's
    result. It drops itself if the handler's platform view is another native, the epoch moved, or the node is Exiting
    ⟨A9: a callback queued before a reconnect runs against the new native, and a direct view's callback queued at its
    handler hook finds a platform view that didn't exist then⟩.
- **AX7. Exiting wins (R3).** At exit start a ghost's natives take E9's isolation (§3.4.5), and from then on AX5 skips
  them:
  - no layer is computed;
  - no intrinsic is read from a ghost or entered in the kind table;
  - the seam's enforcement on a ghost native writes E9's isolation instead (`AccessibilityElementsHidden`,
    `NoHideDescendants`). The seam fires on a reconnect or a late app producer.

  E9's "undone never" therefore holds across reconnects.
- **AX8. Platform semantics stay the platform's.** `IsInAccessibleTree(true)` on a layout makes it one element on iOS
  (its children are no longer reached) and an important view on Android (its children still are) ⟨A5⟩: MAUI's
  meaning, documented.
- **AX9. Not look.** The three values and the semantics are classified "semantics" (§4.6): no theme values, no styles,
  no eligibility effect.

#### 4.4.3 The 🧪 look modifiers

- **LM1. Z-index reaches the platform through the visual layout owner (R5).** MAUI maps `ZIndex` as a command
  (`ViewHandler.cs` 95), whose mapping asks `view.Parent` for its layout's handler (715–721). Two cases never get there:
  - a direct view, whose `ZIndex` Reactor remaps as a property (`DirectView.cs` 282) that no mapping handles ⟨A6⟩;
  - a Controls view in a direct layout, whose `Parent` is the layout's bridge, not an `ILayout` ⟨A12⟩. That holds
    whether the z-index is set directly, by a Reactor update, on a clip- or shadow-wrapped view, or after an
    eligibility replacement.

  The fix has two parts:
  - **The route.** Reactor appends to the `ZIndex` command on `ViewHandler.ViewCommandMapper` (Controls doesn't
    replace it). When the view's `Parent` isn't an `ILayout` with a handler, the append finds the view's visual layout
    owner (`DirectLayout.VisualParentOf`, the bridge's owner) and invokes MAUI's `UpdateZIndex` on that owner's handler
    with the view. MAUI's layout command then moves the outermost native, a clip or shadow wrapper included ⟨A12: every
    case raises the view — pixel, tap and order⟩. A z-index the app sets on a Controls view goes through Controls' own
    command (`VisualElement.cs` 2102–2106), and so through the append.
  - **Direct views.** `ApplyModifiers` invokes the `ZIndex` command for a changed `ZIndex` instead of remapping a
    property, as Controls does. Look passes go through `ApplyModifiers` (`ThemeSource.cs` 232), so themed and styled
    z-indexes follow ⟨A12: the themed case⟩.

  At mount, MAUI's layout handler already inserts by z-index ⟨A6, A12⟩.
- **LM2. `Clip` and `Shadow` stay Controls-only.** They force a Controls view on the direct registry (§2.11) and return
  to the direct view when removed ⟨A6⟩. A clip clips drawing, not hit testing, on every platform ⟨A6⟩: MAUI's behaviour,
  documented. Giving direct views MAUI's core `IShape`/`IShadow` is an open question (§4.10).
- **LM3. Opacity, rotation, scale and translation** are unchanged (4d-2's presented values, §3.4.4); FD9 for RTL.

#### 4.4.4 Gestures

- **GS1. Swipe and pan stay Controls-only.** MAUI's recognizers exist only on Controls views; the direct registry renders
  a Controls view for them, a layout included ⟨A7⟩. Unchanged.
- **GS2. Physical directions** ⟨A7⟩. Documented differences: iOS rotates a swipe's direction by the view's rotation and
  Android doesn't; Android's threshold is 100 units; a pan's `Completed` carries zero totals on every platform (the last
  `Running` holds the translation). On the direct registry a gesture's target is a Controls view anchored in a direct
  layout, so its direction under RTL is FD7's ⟨A7: LTR on every Apple device until repaired⟩.
- **GS4. What the tests may claim (R8).** The Apple in-process driver is dispatch-only: it proves a callback reaches the
  element, not recognition, distance or thresholds. Pan totals count only after a non-zero `Running` update. A
  measurement "under RTL" first asserts the target reads RTL.
- **GS3. Recognizers** are added once and read the live element (`ViewHandler.cs` 224–249), unchanged.

### 4.5 Both registries

| | Controls registry | Direct registry |
|---|---|---|
| Direction | the bindable property; MAUI maps it; on Apple platforms FD4's walk completes it (clears, Shell's pages, cells, late content) | a `DirectView` field through the same stock mapping (FD3); FD4's walk; the bridge carries it (FD6); anchored Controls views repaired at arrange and attach (FD7) |
| Ghosts | the root's resolved direction frozen as its property (FD11) | the root's field (FD11) |
| Semantics | `SemanticProperties`, never `ClearValue`d (AX2) | `IView.Semantics`, empty rather than null after first use (AX1) |
| Inclusion | Reactor's port, three layers at the `Semantics` seam; MAUI's attached properties stay unset (AX4–AX6) | the same port and seam; MAUI has no mapping for direct views ⟨A5⟩ |
| Z-index | the bindable property (Controls invokes MAUI's command); routed through the owner when anchored in a direct layout (LM1) | MAUI's command, routed through the owner (LM1) |
| Clip, Shadow, swipe, pan | Controls views | a Controls view replaces the direct one (unchanged) |

Nothing in 4d-3 forces a Controls view or changes §2.11's eligibility, routing or bridge topology. FD6 adds one local
value to the bridge, FD7 one loop to the arrange of direct layouts that have Controls children, AX6 an append to MAUI's
`Semantics` key and LM1 one to its `ZIndex` command; AX5's probe mounts through the same registry in a host of its own.

### 4.6 Census and inventory

- **Inventory** (`LookInventoryTests`' `NotLook`): `Modifiers.FlowDirection` under a new class "layout direction";
  `Modifiers.IsInAccessibleTree` and `Modifiers.ExcludedWithChildren` under "identity, placement, semantics or a
  Controls escape hatch", beside the semantic modifiers.
- **The modifier census (new).** `ElementCensusTests` excludes `ViewElement.Modifiers` (`PropertyMatrix.cs` 365), and
  4d-1 covers only the look modifiers (§2.12). 4d-3 adds `ModifierCensusTests`: every public `ViewModifiers` property
  must have exactly one claim, and the test fails on an unclaimed or doubly claimed key, or a claim naming no key:
  - **look** (4d-1's `ACommonLookProperty_IsSetUpdatedClearedThemedAndStyled`): the 22 look modifiers;
  - **4d-3 cases** (set, update, equal render, clear to a fresh view's value, on both registries, with the platform
    write counted): `FlowDirection`, `IsInAccessibleTree`, `ExcludedWithChildren`, `SemanticDescription`, `SemanticHint`,
    `SemanticHeadingLevel`;
  - **events** (a callback swap without a native write, the recognizer added once and removed on clear): `OnTap`,
    `TapCount`, `OnSwipe`, `OnPan`;
  - **covered by** a named test with mutation evidence: `AutomationId` (spec 904 §4.17's tests), `AnimationConfig`,
    `ElementTransition` (§3.6), `Style`, `StyleClass` (§2.7), the placement modifiers (the layout tests), `Configure`;
  - **excluded with a reason**: none expected.
- **Element properties.** `PageElement.FlowDirection` and `ShellElement.FlowDirection` join `ElementCensusTests` with
  matrix cases (a set, an update, an equal render, a clear).
- **The z-index oracle (LM1).** 4d-1's census counts a direct view's write as any `UpdateValue` *or* command
  (`LookInventoryTests.cs` 373), so it passed with the defect. For `ZIndex` it counts the command only, and for a
  Controls view anchored in a direct layout the owner's `UpdateZIndex` with that view (a recorded layout handler).
- **Spec 902 rows** become ✅ with evidence: Opacity … ZIndex (99), flow direction (100), swipe and pan (115),
  accessibility (128), `AutomationProperties` (129). Phase 4's look rows then have no 🧪 left.

### 4.7 Tests

Each oracle names the mutation that must turn it red, and every zero-count oracle has a positive control in the same
test. Write counts name what they count: **property mappings** (`UpdateValue`), **commands** (`Invoke`), **native
writes** (the port's), **invalidations** and **arranges**.

**Headless** (`tests/Reactor.Maui.Tests`; the platform port, the layout handler and the mappers are recording stubs; the
stub's promotion model is MAUI's, A8's table).

| Test | Oracle | Mutation |
|---|---|---|
| Direction set, update, equal render, clear (both registries) | Controls: the property follows, one write each, zero on an equal render, unset after the clear. Direct: `IView.FlowDirection` follows, one `FlowDirection` mapping each, measure invalidated, zero writes on an equal render | the direct view keeps returning `MatchParent`; no invalidation; remap on every render |
| `MatchParent` stores null | `.FlowDirection(MatchParent)` equals an element without it | store the enum |
| The walk (FD4) | A recorded tree: a Shell with handlerless items, sections and contents and two realized pages (one with its property written by the stub's "iOS Shell"); an items view with realized cells; a bridge with direct content; a node without a handler; a node whose attribute matches above a child that doesn't; a nested explicit view; an Exiting node. After a flip and after a clear: every unset node holds its parent's recorded attribute; native writes only where the attribute differed (counted); Shell pages restored before the walk (`ClearValue` when undeclared, Reactor's value otherwise); text remapped once per changed text view; the explicit and Exiting subtrees untouched | prune at a handlerless node; prune at a matching attribute; skip the cells; skip the Shell restore; walk into an Exiting node; write unconditionally |
| Late content (FD4) | a cell bound and a cell rebound under an items view whose attribute is `Force…`: each walked once from its root; under `Unspecified`: zero walks (positive control: the `Force…` case) | walk only at the change, never on bind |
| The bridge carries it (FD6) | a direct stack with `.FlowDirection(RightToLeft)` and a Controls child: the bridge's `FlowDirection` is `RightToLeft`, the child's `EffectiveFlowDirection` is right to left; unset → `MatchParent` and the child's follows its ancestors; the bridge never gets a handler; the write happens in `ApplyModifiers`, never in an arrange | no write to the bridge; write during arrange |
| The anchored repair (FD7) | A recorded direct layout with Controls children (one with an explicit direction, one a layout with a leaf bridge). The arrange records, in order: the repair's write for the unset child, then that child's arrange; none for the explicit child; FD4's walk reaching the leaf bridge. A second, unchanged arrange: zero native writes, zero invalidations (positive control: the first). A write that requests a nested arrange of the same layout doesn't repeat the repair. No managed write (the Controls view's `FlowDirection`, the bridge) during an arrange. A child attached (a replacement included) gets the write before its first arrange. A layout without Controls children: zero port calls (positive control: one child, one call) | repair after the children's arrange; repair a frame later (posted); write unconditionally; write the managed property; repair explicit children; skip attach; propagate with MAUI's `UpdateFlowDirection` (misses the leaf bridge) |
| Ghosts (FD11) | at exit start each exit root's **resolved** direction (an inherited RTL included) becomes its explicit direction (Controls property, direct field); a later parent flip, a clear and an FD4 walk leave it; FD7 skips it; a reconnected ghost native maps it | freeze the declared value (null for an inherited RTL); no freeze; walk into the ghost |
| Not look (FD1, AX9) | a theme switch and a style with every look property set write nothing to direction or inclusion (positive: the themed `Opacity` is written) | classify as look |
| Semantics clear (AX1, AX2) | direct: after set → clear the view holds an empty `Semantics` and remaps it once; a never-set view keeps null. Controls: the heading's clear writes `None` (`IsSet` true), the description and hint `null` | write null; `ClearValue` the heading |
| Inclusion layers (AX4, AX5) | For each of the 18 final states × the four kinds, from every other state on the same native: the port's writes are layer 1 → (Android) the platform delegate removal → `Semantics` remap → layer 3, and the result equals the stub's fresh native; each nullable flag restored on its own; `ExcludedWithChildren(false)` with `IsInAccessibleTree` unset leaves layers 1–2. Layer 1's source: the native's own read before the first write when nothing mapped semantics into it and it has been laid out (an update in the mount's frame skips it); else the kind table, keyed by registry, managed view type, handler type and platform-view type — a Controls image and a direct image sharing a handler type and a platform-view type get separate entries (B3); else the documented default for the platform-view type. On Android the unwind removes only MAUI's semantic wrapper: a recorded RecyclerView delegate and a Controls tap delegate survive a semantic clear and an inclusion toggle (B1); a wrapper with nothing inside is replaced by a raw null. A replacement native and a rebound cell recompute all three on the new identity. MAUI's attached properties stay unset | the naive capture at the first write; skip the remap; remove the delegate through `ViewCompat`; `ExcludedWithChildren(false)` → `NoHideDescendants`; clear both flags when one clears; key the table by handler and platform-view type only (the B3 collision); a blanket delegate null (B1); keep the old native's layers on a replacement |
| The seam (AX6) | The enforcement runs after the `Semantics` mapping at connect, at a reconnect (new native) and after a late `SemanticProperties` write with Reactor's declarations unchanged (the declared `false` wins again), once per pass although two appends fire; a declaration-only change enforces without a remap; an equal render enforces nothing (positive control: a changed declaration). A deferred result issued for native A, epoch 1, does nothing when the platform view is B, the epoch is 2, or the node is Exiting (positive control: A, 1, live) | enforce in `HandlerChanged`; skip reconnects; enforce on every render; no identity, epoch or exit guard; enforce twice per pass |
| Ghosts (AX7) | an exiting ghost's isolation isn't undone by a parent render, a theme pass, a late `SemanticProperties` write or a reconnect (the seam writes the isolation again); no layer computed and no intrinsic read on a ghost; the kind table never takes a ghost's flags | compute layers on a ghost; read the intrinsic from a ghost; skip the reconnect |
| Z-index (LM1) | a direct view's `ZIndex` change invokes the command once and maps no `ZIndex` property; a themed switch does the same. The append routes to the owner's `UpdateZIndex` with the view, once, for a Controls child of a direct layout set directly, by an update, clip- or shadow-wrapped, and after an eligibility replacement; a view whose `Parent` is an `ILayout` with a handler isn't routed by the append (MAUI's own call happens once) | remap the property (today's code); route to `view.Parent`; route twice |
| Gestures (GS3) | `OnSwipe`: four recognizers added once; a callback swap adds none and the new callback runs; removal removes all four; the direct registry renders a Controls view. `OnPan` likewise with one | add per render; keep the first callback |
| Census | `ModifierCensusTests` as §4.6; the floor: 48 `ViewModifiers` keys (45 today, 3 added) | drop a claim; claim twice |

**Device** (`A11yFixtures.cs`, all four devices, `[controls]` and `[direct]`; plain MAUI is the oracle where it has no
defect, a fresh mount of the same declarations where it has; waits accept only observations after the action; every
"under RTL" first asserts the target reads RTL, GS4). Each fixture names the mutant it must catch on a device.

| Fixture | Oracle | Device mutant |
|---|---|---|
| `Flow_Layouts` | A1's and A2's cases: every layout's children's placement and the label's and entry's ink equal plain MAUI's, at mount, after a flip, after a render, with a child added, with an explicit inner direction; on clear, equal to a fresh mount (FD4) | the walk disabled |
| `Flow_Walk` | A11 through Reactor: a Shell flipped and cleared (the pages' content and the bars equal a fresh mount); a `CollectionView` flipped and cleared, with cells realized before, cells realized after a flip and after a clear (late-realized cells), on both registries | skip the Shell restore; skip the cells; skip the bind hook |
| `Flow_Anchored` | A2's anchored `FlexLayout`, `AbsoluteLayout`, `BoxView` and label in a direct layout, a replacement (a clip added and removed) and a leaf bridge: mirrored and right-aligned like their Controls-registry twins after a flip and a clear. **Frame-sampled**: no frame after the change shows the label's ink on the wrong side (§2.1's frame sampler). **Counted** through settling: native writes, invalidations and arranges; an unchanged re-arrange writes nothing | the repair a frame later (posted); the repair after the children's arrange; write unconditionally (the counts) |
| `Flow_Ghosts` | A10 with the fix: during a 3 s exit, a parent explicit flip, then a clear, then a reconnect of the ghost's handler: the ghost's content keeps the direction it had at exit start (its ink side), its slot follows the parent, and its isolation holds (the exposure walk omits it). B2: an RTL→LTR flip during the exit of a direct-layout ghost with anchored Controls children (a `FlexLayout`, a tapped label): the anchored children keep RTL, on Apple and Android | no freeze; freeze the declared value; freeze without the bridge |
| `Flow_Locale` | A15 (`REACTOR_APP_LOCALE=ar`, iPhone and Android; `he` on the iPad; skipped with the reason elsewhere): with nothing declared every view is RTL, mirrored, right, anchored ones included; a page explicit LTR makes every view LTR, anchored ones included (FD7); back to `MatchParent`, every view is RTL again (FD4) | the walk disabled; FD7 disabled |
| `Flow_Chrome` | A3 through Reactor's `Shell` and `PageElement`: Shell's tabs swap and its flyout opens on the right; a page's content mirrors | — (MAUI's) |
| `Semantics_Readback` | A4's cases on every view type: set, update, each clear and all clears read back as a fresh view; the exposure walk lists the description by name, never the `AutomationId` | write null (AX1) |
| `Inclusion_Readback` | B1 on Android (a `CollectionView`'s collection info and scroll actions, a tapped view's click action, through a semantic set and clear and an inclusion toggle); A5's cases, and A8's 18 final states × four kinds from dirty natives, equal to a fresh mount (flags and exposure walk); A8b's retained cells rebound across kinds; a replacement native; a late `SemanticProperties` write after `.AccessibilityHidden()` (still hidden); a reconnect (still hidden); a child added to an excluded layout (hidden) | the naive algorithm; the seam in `HandlerChanged` |
| `Host_Tree` | A16 with the host (`host-gestures.py` on the simulators, `run.sh` on Android; skipped without it): a hidden view is not accessible, an excluded child absent, a cleared description gone from the host's tree, an unnamed image has no name (the `AutomationId` isn't one) | write null (AX1) |
| `Geometry_Modifiers` | A6's cases, LTR and RTL: the presented-frame deltas for translation and scale; **A13's marker oracle for rotation**; opacity's pixel; clip's and shadow's pixels on each side; on both registries | the declared −θ (A13's mutant) |
| `ZIndex_Bridged` | A12's five cases and a direct view: after each update, the pixel at the overlap, the tap and the native order show the raised view | the route disabled; the property remap |
| `Lifecycle_RTL` | A14: under RTL, each replacement in both directions keeps the direction (ink side) and the declared inclusion; the leaf bridge is RTL; recycled cells are right (fresh cells as the positive control) | FD7 skipped at attach; layers kept on the old native |
| `Gestures_Real` | A7 under GS4: Android's in-process and host drags; the iPhone's and iPad's host drags (`REACTOR_HOST_GESTURES=1`; skipped without the host driver, with that reason); the dispatch-only driver on Mac Catalyst, counted as dispatch evidence only; directions, the threshold (Android), rotation, pan totals after a `Running` update, RTL | — |

### 4.8 Gate

Hard premises, characterized first in the implementation. If one fails on a device, stop and report.

1. **Mirroring, alignment and the walk.** On all four devices and both registries, every `Flow_Layouts` and
   `Flow_Walk` case equals plain MAUI's placement and ink where MAUI is right, and a fresh mount where it isn't: clears,
   Shell's pages, realized cells and cells realized later.
2. **Anchored views at arrange.** `Flow_Anchored` passes on Mac Catalyst, the iPhone and the iPad with the frame-sampled
   oracle and the counts (an unchanged re-arrange writes nothing), and on Android unchanged.
3. **Clears restore the platform, in three layers.** Every `Semantics_Readback` and `Inclusion_Readback` case reads as a
   fresh view on all four devices, both registries: the 18 states × four kinds, retained cells and replacement natives.
   Mac Catalyst's direct-image anomaly (§4.1.2 A8) is characterized first: if a direct image can't be hidden there,
   stop and report.
4. **Declared inclusion wins.** After `.AccessibilityHidden()`, the view stays out of the exposure walk on all four
   devices whatever comes next: a description written before or after it, a late `SemanticProperties` write, a style
   setter, a binding, or a reconnect.
5. **Z-index.** `ZIndex_Bridged`'s cases change the pixel, the order and the tap on all four devices.
6. **Ghosts.** `Flow_Ghosts` passes on all four devices: a ghost's content keeps its direction through a flip, a clear
   and a reconnect, and its isolation holds.
7. **The system locale** (R10). `Flow_Locale` passes under Arabic on the iPhone and Android and under Hebrew on the iPad.
8. **The host's trees.** `Host_Tree` passes on the iPhone, the iPad (XCUITest) and Android (uiautomator).
9. **Geometry and gestures** as A6, A7 and A13 on both registries, LTR and RTL, under GS4's claims.
10. **Performance.** Paired and calibrated as in §2.14 premise 6 (rule 1, both controls), with budgets fixed before
    measuring:
    - the unanimated tree within tolerance of the 4d-2 head (`0d3f78cc`) on every metric, both registries;
    - one RTL leg (the same tree under a right-to-left page) within tolerance of its own LTR leg;
    - **R6's benchmark**: a nested mixed tree (direct layouts three deep, each anchoring many Controls children, some
      of them layouts) whose root flips explicit RTL → inherit → explicit LTR repeatedly. Per flip: the time to settle,
      the arranges, the native writes (bounded by the views whose attribute changed) and zero writes on unchanged
      re-arranges.
11. **WinUI unchanged.** No file under `src/Reactor` or `src/Reactor.Core` changes; `Reactor.Tests` and the WinUI
    selftests pass on CI.

Then:
- full device suites on all four devices;
- Release builds of `Reactor.Maui.slnx` and `Reactor.slnx` with no warnings;
- the mutants of §4.7, headless and on a device;
- the census;
- the shipping gate (§2.14 premise 10), with an RTL page, `.AccessibilityHidden()` and a declared RTL localization in
  the consumer;
- spec 902's rows;
- the README (FD9's difference from WinUI, FD10's localization requirement, AX6's escape hatch).

### 4.9 Decisions to review

Decisions 1, 2, 5, 6, 7, 9 and 10 stood in the review of revision 0; 3 and 4 are revised (R1–R6) and 8 is restated (R7).

1. **`.FlowDirection(FlowDirection)`** with MAUI's enum on views, pages and Shell; nothing on `NavigationStack`, `Tabs`,
   `Flyout` or the window, whose MAUI counterparts don't mirror ⟨A1, A3⟩.
2. **Direction isn't a look property** (no theme values, no styles). Alternative: a look descriptor, so `ElementStyles`
   could set a type's direction; no port does, and a direction per theme has no use.
3. **Reactor completes MAUI's Apple propagation** (revised, R3, R4, R6, R9):
   - **FD4's walk**, after every direction Reactor declares changes: it covers Shell's handlerless nodes and its pages,
     which it first restores from iOS's one-way write; realized cells; bridges; and late content under a `Force…`
     parent. It never prunes, and it stops only at explicit and Exiting nodes.
   - **FD7's repair** of anchored Controls views, inside the direct layout's arrange before its children's, and at
     attach: written on change, counted, re-entrancy safe, and never touching managed state.
   - **FD11's freeze**: a ghost's resolved direction, written at exit start.

   The alternatives measured: none (stale views ⟨A1, A2, A11, A15⟩), a mapping (undone ⟨A2b⟩), a later repair (a wrong
   frame), an explicit Controls value on anchored views (changes what app code reads).
4. **Reactor owns the inclusion write on both registries, in three layers at the `Semantics` seam** (revised, R1, R2):
   - the intrinsic is read per native, else from a kind table, else from a probe;
   - MAUI's promotion is recomputed by a remap, with Android's delegate reset;
   - each declared flag is applied last, on its own;
   - the enforcement runs after every `Semantics` mapping (connect, reconnect, late producers) and is guarded by
     native identity, epoch and exit state; Exiting wins (AX7);
   - writes that bypass MAUI's mapping are a delimited escape hatch.

   MAUI's attached properties stay unset. Alternative: set them on Controls views and patch around MAUI's mapping
   (clears, order), which keeps `AutomationProperties.GetIsInAccessibleTree` truthful for app code but runs two
   writers on one flag and still needs the three layers to clear. Alternative for the intrinsic: capture once per
   kind at startup from probes (simpler, but A8 shows it varies by handler, and content may matter).
5. **Names:** WinUI's `.AccessibilityHidden()`; MAUI's `.IsInAccessibleTree(bool)` and `.ExcludedWithChildren(bool)`,
   which WinUI has no counterpart for; no `.AccessibilityView(…)`, since MAUI can't express Control-only exposure.
6. **WinUI's semantic names** (`.AutomationName`, `.HelpText`, `.HeadingLevel`) added beside the shipped `.Semantics(…)`,
   per spec 902's rule. Alternative: keep `.Semantics(…)` only and record it as a MAUI-side name.
7. **The fixes the characterization found**, in 4d-3: semantic clears (AX1, AX2) and z-index (LM1, now also for
   Controls views in direct layouts, R5).
8. **Physical geometry under RTL** (FD9; restated, R7): MAUI's meaning is kept, a **documented renderer difference from
   WinUI**, whose transform space is flow-relative (spec 066 506–507). Nothing mirrors transforms, clips, shadows,
   swipes, pans, the translation channel or 4d-2's slides. Reading-direction choices use the resolved effective
   direction (locale included). Alternative: mirror translations, slide edges and shadow offsets under RTL for parity,
   which would change every MAUI app's RTL rendering and fight MAUI's handlers.
9. **`OnPan`'s shape stays MAUI's** in 4d-3. WinUI's `.OnPan(onChanged, onEnded, …)` with `PanGesture` needs its records
   in the shared core; it belongs with 4e's `OnPinch`, which shares `GesturePhase`.
10. **`Clip` and `Shadow` stay Controls-only**, and a clip doesn't clip hit testing (MAUI's).

### 4.10 Open questions

1. **Mac Catalyst's images** (characterized, B4): `IsAccessibilityElement` reads true immediately after a `false`
   write, on both registries, before and after the image loads, with no mapping in between. UIKit's getter ignores the
   stored value there. `AccessibilityElementsHidden` does hide it (the exposure walk loses it; clearing it brings it
   back). So AX5's layer 3 reads the flag back after writing `false`, and when it didn't stick on a native without
   subviews (a leaf, where hiding the subtree is hiding the element), it writes `AccessibilityElementsHidden` too; the
   intrinsic restores it. Gate premise 3 holds with this fallback.
2. **Real VoiceOver and TalkBack traversal** stays a **shipping prerequisite for phase 5**, by hand once per device. A16
   reads the host's trees (XCUITest, uiautomator), which agree with the in-process walk except one case: XCUITest calls
   an unnamed image on iOS accessible while UIKit's flag reads false. A screen reader settles which is right. A screen
   reader's own traversal wasn't driven: XCUITest exposes the tree, not VoiceOver's focus order (VoiceOver doesn't run
   on the simulators), and TalkBack, which the emulator image has, intercepts touches once enabled, so every other
   fixture's synthetic and `adb` drags on the shared emulator would change. It needs an isolated, manual session.
3. **A hook for the resolved direction** (FD9): a component that picks a reading-direction edge needs the resolved
   effective direction; today it reads `EffectiveFlowDirection` through a Controls ref. A MAUI-side `UseFlowDirection()`
   (resolved, locale included) would cover direct views.
4. **AX5's documented defaults** are the last resort for the intrinsic on Apple platforms (a native mounted with
   semantics or a declaration, of a kind the table hasn't seen clean in a window). A UIKit class whose default differs
   from its documented one would read wrong there; the device tests cover the common kinds.
5. **The window's direction.** `Window.FlowDirection` reaches no native view ⟨A1⟩. Should `ReactorWindow` forward a
   direction to its root page?
6. **`NavigationPage`'s bar** never mirrors ⟨A3⟩. Reactor could set the native bar's attribute (iOS) and the toolbar's
   layout direction (Android), as Shell does, or leave it to MAUI.
7. **Direct views with `Clip` and `Shadow`**, through MAUI's core `IShape`/`IShadow`, which MAUI's handlers already
   wrap.
8. **MAUI issues to file** (pending approval):
   - a return to `MatchParent` leaves descendants stale on iOS;
   - a `MatchParent` view under a parent without a handler never resolves (relevant beyond Reactor wherever a logical
     parent has no handler);
   - iOS's Shell writes its direction onto `MatchParent` pages;
   - CollectionView cells don't take a direction change on iOS;
   - `NavigationPage` bars don't mirror;
   - `Window.FlowDirection` has no native effect;
   - cleared `SemanticProperties` and `AutomationProperties` aren't restored, and the promotion is never undone;
   - `ExcludedWithChildren(false)` keeps `NoHideDescendants` on Android;
   - a later description overrides `IsInAccessibleTree(false)`;
   - `MapZIndex` misses a parent that isn't an `ILayout`;
   - a clip doesn't clip hit testing;
   - a pan's `Completed` carries zero totals;
   - the iOS templates declare no localizations, so an RTL locale lays the app out left to right.

Answered by revision 1: the system locale (A15, FD10, gate premise 7); Android's `AutomationId` (not the name, A16,
AX3); a description cleared on an image (AX5 restores it).

### 4.11 Out of scope

- WinUI's BiDi-aware margins (`MarginInlineStart`, …) and `.AccessibilityView(…)`'s Content/Control distinction.
- WinUI's other accessibility modifiers (`LabeledBy`, `DescribedBy`, `Landmark`, `LiveRegion`, `PositionInSet`,
  `Required`, …): spec 902 has no row for them; a later phase.
- Pinch, pointer, drag and drop and WinUI's gesture shapes (4e).
- Windows (4g).
- A leading or trailing `Edge` for slides (the shared core's `Edge` is physical; FD9).
- Driving VoiceOver or TalkBack (phase 5's shipping prerequisite, §4.10).

### 4.12 As built

4d-3 was implemented on `maui/phase-04d3-a11y` from the 4d-2 head (`0d3f78cc`), after the confirmation round on
revision 1 and revision 2's characterization (§4.1.3). Nothing under `src/Reactor` or `src/Reactor.Core` changed
(`git diff 0d3f78cc -- src/Reactor src/Reactor.Core` is empty), so gate premise 11 holds by construction.

#### 4.12.1 Commits

| Commit | What |
|---|---|
| `96594210` | §4 revision 2 (B1–B3) and the confirmation-round characterization (`A11yConfirmCharacterization.cs`: B1 on Android, B4 on Mac Catalyst, B5's seam trace) |
| `e4337962` | The implementation: the API, `FlowRepair` (FD4, FD5, FD7, FD11), `Inclusion` (AX5–AX7), the z-index route (LM1), the semantic clears (AX1, AX2); the headless tests |
| `693fac52` | The seam on concrete mappers and the kind table's record of clean natives (deviations 1 and 2); the gate's device fixtures (`A11yFixtures.cs`); `REACTOR_BENCH_MODE=flow`; README, spec 902, CHANGELOG |
| `49058f7c` | `Host_Tree` and `host-tree-check.py`; real XCUITest drags in `Gestures_Real`; `Flow_Walk`'s Mac Catalyst teardown (deviation 9) |
| `64fe8e6e` | The seam on the items handlers each platform's lists get (deviation 1); the device tests Release-clean |
| `2a8bac10` | Deviation 1's install tested against MAUI's cached chain (M19, M20); `Flow_Ghosts` reads MAUI's resolution (B2's device oracle) |
| `6939cd94` | The device tests' gesture counter only where a host driver exists (Release on Mac Catalyst) |
| `ed2de21a` | FD7 at connect (deviation 11), from the RTL leg's miss; `FlowBench`'s diagnostic arm |
| `d5a4e89a` | `Flow_Layouts` samples a fresh mount once it is laid out |
| `59440fe8` | This section and the benchmark results |
| `b7bc1544` | Review I1 and I2: a clear by MAUI's promotion rule; the kind table learns only from provably clean natives (deviations 13, 14) |
| `c5600800` | Review: `.Semantics` writes only what it is given; tests through the production call sites; walk and reconnect oracles |
| `413c192e` | Review alternatives: one wrap per mapping pass for both keys, one page table, the arrange repair through the walk's visit (deviation 17) |
| `cbd615dc` | Review: device oracles for every 🧪 claim, the Apple intrinsic read only once laid out (deviation 15), MAUI's own layout demotion (deviation 16), blank names; the gate's RTL page, inclusion and `CFBundleLocalizations`; run.sh's locale trap and opt-in dumps |
| `0bc101d7` | Review: the carousel's accessibility enable saves the automation switch too; `Flow_Layouts`' arrange-only case under an RTL locale |
| `1709235e` | Review: the shipping gate's hidden check gets a positive control |
| `7f95ce78` | Review: the headless gate consumer imports `MauiHandlers`' namespace |
| `e8f97bc7` | §4.12's review round: deviations 12–17, mutants M24–M47 and D9–D11, the final counts, the shipping gate |
| `591e4508` | Verification round: an unknown history is never clean; `AutomationProperties` mappings count as touched (deviation 18) |
| `8b073ac9` | §4.12.7's verification round |
| `f0f0ad32` | The connect probe binds once and treats any bind failure as unavailable |
| `911b424f` | §4.12.7's last finding and the mount leg |
| `eb2246f3` | `Flow_Ghosts` and A10's ghosts skip when the platform's animations are off (CI's Reduce Motion) |
| this commit | §4.12.7's CI round |

#### 4.12.2 The API as built

As §4.3:

- `.FlowDirection(FlowDirection)` on every `ViewElement` (both registries), `PageElement` and `ShellElement`.
  `MatchParent` stores nothing, so an element with it equals one without (`ViewModifiers.FlowDirection`,
  `PageElement.FlowDirection`, `ShellElement.FlowDirection` are `FlowDirection?`).
- `.AutomationName(string?)`, `.HelpText(string?)` and `.HeadingLevel(SemanticHeadingLevel)` (WinUI's names) write the
  same `ViewModifiers` keys as `.Semantics(…)`; `HeadingLevel(None)` stores nothing.
  Since the review round `.Semantics(…)` writes only the arguments it's given (the aliases clear a single field), and
  a blank description or hint is stored as none (deviation 14).
- `.AccessibilityHidden()` (`IsInAccessibleTree = false`), `.IsInAccessibleTree(bool)` and
  `.ExcludedWithChildren(bool = true)`: `ViewModifiers.IsInAccessibleTree` and `ViewModifiers.ExcludedWithChildren`,
  `bool?`, each restored on its own when it goes away.
- `ModifierCensusTests`: 48 `ViewModifiers` keys (45 before, 3 added), 22 of them look keys; neither direction nor
  inclusion is a look key (FD1, AX9).

#### 4.12.3 Deviations

1. **The seam is installed on concrete mappers too, at the first root mount.** MAUI's chained `PropertyMapper` caches
   the actions it resolved per mapper, so a handler type that had mapped once before Reactor modified
   `ViewHandler.ViewMapper` kept the old `Semantics` action. The first Mac Catalyst gate run showed it, with the seam
   installed lazily at the first declaration: every hide failed where a handler of that type had mapped earlier in the
   run. AX6 now installs when the first `ReactorRoot` mounts, which alone reaches every handler in the device app (the
   device mutant D6 survives), and modifies the `Semantics` key of `ViewMapper` and of every concrete mapper Reactor's
   registries render with (28, plus the items handlers each platform's lists get: MAUI's second generation on Apple
   platforms, the first elsewhere), for a handler type that mapped before the first root: an app that shows MAUI pages
   before Reactor's (headless: M19, M20). A thread-static guard keyed by the handler runs the three layers once per
   pass whichever modification fires first. An app handler type that owns the key itself and mapped before the first
   root isn't covered (open item 2).
2. **The kind table also records clean natives.** On Android a `TextView` and a `RecyclerView` set their own importance
   to `Yes` when it is `Auto`, so the documented default (`Auto`) was wrong for them: the first Android gate run failed
   `Semantics_Readback` and `Inclusion_DelegateChain` (a cleared label and list read `Auto`, a fresh one `Yes`). A
   native that nothing has written semantics into, at its first `Semantics` mapping, now records its kind's flags
   (Android always; Apple once it is in a window and laid out, deviation 15), so a later clear restores them. Since the
   review round (deviation 13) "nothing has written semantics into" is tracked per native identity, whoever wrote them,
   and a record fills a missing entry but never replaces one. Headless: the record test and mutant M18.
3. **Documented defaults instead of a probe** (revision 2, §4.10 item 4): the intrinsic's last resort.
4. **`Configure` still runs after Reactor's writes** on the Controls registry (`ViewApplier`), as before 4d-3, where AX6
   said Reactor's declarations apply after it. So `.Set(…)` is re-applied on every render after Reactor's own writes and
   a native flag it writes wins; a write through a ref (outside any render) lasts until the view's next `Semantics`
   mapping. The README describes the two separately, and that MAUI's `AutomationProperties` stay unset (setting them
   through `.Set` beside these modifiers isn't supported; a headless test pins them unset).
5. **Inclusion has no deferred work; the Shell restore has one.** The layers run synchronously inside the mapping, so
   AX6's identity, epoch and exit guards on deferred results have nothing to guard; the headless seam tests cover the
   synchronous cases (connect, reconnect, a late `SemanticProperties` write, a declaration-only change, an equal
   render). FD5's Shell restore, though, also dispatches one recheck after a Shell's declared change (iOS's Shell can
   write its pages again at its next layout): it restores the pages again and walks the Shell if that changed
   anything. It is unguarded by design: it only compares and writes the Shell's own realized pages, and a Shell
   unmounted by then has none Reactor declared that differ.
6. **FD7 at attach** is covered by the arrange: a child attached to a direct layout is arranged before it is shown,
   and the repair runs before that arrange, so no separate attach hook was needed. Headless, the positive control of
   `ALayoutWithoutControlsChildren_NeverReadsADirectionAtArrange` attaches a Controls child by a render and the next
   arrange repairs it; on the devices, `Lifecycle_RTL`'s replacements in both directions.
7. **Late cells** are repaired from Reactor's cell (`ReactorCell`): after it renders its item and when its handler
   connects, it takes its items view's attribute when that is explicit (FD4's late content).
8. **Mac Catalyst's image fallback** (B4, §4.10 item 1): after a `false` write that doesn't stick on a leaf, layer 3
   writes `AccessibilityElementsHidden`.
9. **`Flow_Walk`'s Mac Catalyst teardown.** The full gate run hung on Mac Catalyst at the start of the fixture after
   `Flow_Walk [controls]`: Core Animation laid out a cell's content (`MauiView.LayoutSubviews` → the safe-area walk →
   `Superview`) while the cell's `TemplatedCell2` managed peer was already queued for finalization, so the marshal
   failed and AppKit re-raised it in a loop. **Root-caused and mitigated after the phase** (PR #33; the flake ledger,
   `docs/reports/2026-12-09-flake-ledger.md`, section 4). MAUI's list cells (`TemplatedCell2`, its supplementary views)
   have no `NativeHandle` constructor, so once a cell's peer is collected while the native cell lives, nothing below it
   can walk up to it. Reactor's content sat in such cells both after a list's unmount and while the list was mounted
   (cells the platform let go of, which `FlowRepair` and `RenderKept` still touch: why `Flow_Walk` hit it most). On iOS
   and Mac Catalyst, `ItemsHost` now holds each realized cell's native cell while the list is mounted. At the unmount
   it takes each cell's content out of its cell, walking by handle and never past its own list. It takes the empty
   view out of the wrapper MAUI disposes at its teardown. Tests: `ReleasedCellContentTests` (headless),
   `CollectionView_Released_ContentLeavesItsCells` and `CollectionView_Nested_InnerListsLeaveTheOuterRows` (devices),
   with mutants for each part; the upstream fix (a handle constructor) is pending approval. The same MAUI crash is spec
   906 §7.11.4 deviation 15. Open item 1.
10. **Fixture names.** `Flow_Anchored`'s cases are in `Flow_Layouts`: the anchored views, the frame sampler, and since
    the review round the counts (premise 2: a fresh RTL mount repairs the anchored label at its connect and nothing at
    arrange; a clear writes and invalidates, the positive control; a forced re-arrange runs the arrange check and
    writes and invalidates nothing; and the arrange-only case, a layout's attribute written outside Reactor and MAUI
    while its anchored label is in the window). `Flow_Chrome` is `Flow_Shell`; B1's Android delegate chain is its own
    fixture (`Inclusion_DelegateChain`); `Host_Tree` asserts through `host-tree-check.py`, which run.sh runs when the
    fixture logged its dumps.
11. **FD7 also runs at connect** (`ed2de21a`, from the RTL leg's miss, §4.12.6). MAUI maps a Controls view's unset
    direction from its parent's handler, and a view anchored in a direct layout has a bridge there, so it maps
    unspecified; FD7 then wrote it at the first arrange, with the view already in the window. Now, right after MAUI's
    `FlowDirection` mapping, an anchored view that isn't in a window yet takes its direct layout's attribute (installed
    with the inclusion seam, on the same mappers): its text alignment maps after, so no remap is needed, and the arrange
    finds nothing left at a mount. A remap in a window (a flip reaching it through the bridge) is left to the walk and
    the arrange, so the flips' write counts are unchanged. Headless: the connect-repair test; mutants M21–M23.

12. **The walk remaps alignment only where it wrote.** FD4 said it also remaps a text view "whose alignment disagrees
    with its effective direction" where its attribute is already right. No such case appeared on the four devices (the
    alignment is remapped whenever the attribute changes, by the walk, the arrange repair and MAUI's connect order),
    so the disagreement check wasn't built.
13. **Inclusion's history per native (review I2).** A native is read as clean only if nothing ever mapped semantics
    into it or declared on it — a style, a binding or an app's `SemanticProperties` count as much as Reactor — and its
    view asks for none; the kind table takes a read only to fill a missing entry. Before, a declaration-only change on a
    styled view, or an app's own set-and-clear, taught the kind its promoted flags.
14. **A clear by MAUI's promotion rule (review I1).** A Reactor change is a clear when the previous semantics promoted
    (a non-blank description or hint) and the next don't, so dropping the description while keeping a heading counts;
    a heading going away alone isn't one (MAUI doesn't promote on it). A blank description or hint is stored as none
    (UIKit hides a label whose name is empty, and no explicit flag could restore its computed default).
15. **Apple reads a clean intrinsic only once laid out (review I3).** A MAUI Button and a bare UIButton in the window
    read `IsAccessibilityElement` False before their first layout and True after (characterized on Mac Catalyst,
    `Characterize_A11y_I3_InWindowButton`); a native with empty bounds isn't read, the kind table answers.
16. **MAUI demotes a promoted layout itself (R12, found by the review's layout kind).** MAUI's iOS layout path turns a
    promoted layout's children-synthesized label off only while demoting it, which needs the native still promoted.
    Writing layer 1 first left a cleared hint's synthesized label on (`Characterize_A11y_R12_LayoutLabel`). Where the
    port says MAUI demotes a native itself (an iOS `MauiView` layout that is an element) and the pass promotes nothing,
    layer 1 follows MAUI's mapping; nothing was promoted in that pass for it to undo.
17. **One wrap per mapping pass, for both keys.** `MapperWraps.Install` wraps `Semantics` (the seam) and `FlowDirection`
    (deviation 11) on the view mapper and the concrete mappers and runs each once per pass; the connect repair ran
    twice per pass before. A Shell's pages are its contents' logical children, so the walk's separate
    `IShellContentController` branch (its mutant survived) was removed.
18. **A native's history starts at its connect (verification round).** Deviation 13's "nothing ever mapped semantics
    into it" was only what the seam had seen: a native it first saw partway through its life (created, described and
    promoted before the seam was installed at the first root, then cleared) read as clean and taught its kind promoted
    flags. The seam now records each native's history at its first sight: *born* only when that sight is MAUI's connect
    pass, the one that creates the native (`ElementHandler.SetVirtualView`, `ElementHandlerState.Connecting`, read
    through MAUI's internal `InternalElementHandlerExtensions.IsConnectingHandler` with an `UnsafeAccessor`), otherwise
    *unknown*, and *touched* once anything writes semantics or inclusion into it. Only a born, untouched native is read.
    A handler whose state can't be read (not an `ElementHandler`, or the accessor gone in a later MAUI) reads unknown:
    its kind falls back to another native's read or the documented default (deviation 3), never to a guess. The
    accessor is bound once, lazily (`ConnectProbe`: its first call passes a null handler, which MAUI's method reads as
    not connecting), and any bind failure (`MissingMemberException`, `TypeLoadException`, `FileNotFoundException`,
    `FileLoadException`, `NotSupportedException`, `BadImageFormatException`) makes it unavailable for good.
    MAUI maps `AutomationProperties.IsInAccessibleTree` and `ExcludedWithChildren` under their own keys
    (`Element.Mapper.cs`), never through `Semantics`: the same `MapperWraps` now wraps both keys on the seam's mappers,
    and a mapping of a set value marks the native touched (every connect pass maps every key, so an unset one doesn't).
    A Controls view with either property set, by a style, a binding or `.Set`, is never clean either, which covers a
    concrete mapper that resolved the key before the wrap.
19. **A removed view outlives the commit that lays it out (after the phase, PR #43; the flake ledger, round 3).**
    Deviation 9's hold covers a list's cells. The nested-list hang (`CollectionView_Nested_InnerListsLeaveTheOuterRows`,
    PR #39's and integration-3's Mac Catalyst CI) had two more paths into the same AppKit trap. Both were Core
    Animation's commit laying out a detached native after Reactor released it, with a managed object it needed already
    collected:
    - the native's host, a direct view's `DirectViewHost` Grid, which nothing else keeps once the view is gone: MAUI's
      safe-area walk (`UIView.Superview`) couldn't marshal it;
    - the removed `CollectionView` itself, which MAUI 11's items controller reaches only through a
      `WeakReference<TItemsView>`: `StructuredItemsViewController2.ViewWillLayoutSubviews` reads `ItemsView.Header`
      and threw a `NullReferenceException`.

    A third path was found by the fixture's deterministic layout (PR #43's review): the removed list's controller. It is a
    generic type, so its managed peer can't be constructed again, and once the disconnected handler and the controller's
    peer were collected, the native's layout callback couldn't be marshaled.

    `RemovedViews`' disconnect now holds the native, its superview (read by handle), the view, its visual-tree
    descendants and their handlers in `ReleasedPeers`. The holds of one turn form a batch. A main-queue block queued at the batch's first
    hold closes it, so a later hold starts its own, and a block queued from that one releases it. Each held object
    therefore outlives at least two main-queue dispatches after its hold. No API orders a main-queue block after a
    given commit: UIKit commits at the end of a run-loop turn on iOS and from its update cycle on Mac Catalyst. The two
    dispatches spanned the commit in every measured run, but this is not a commit-boundary guarantee.

    Mutants, through `ReleasedPeersSeams.Mode` (`REACTOR_RELEASED_HOLD`): `natives` holds the natives and hosts only,
    and the NRE returns; `none` holds nothing. The nested fixture does what the commit does, deterministically, in the
    hold's window:
    - one main-queue dispatch after Reactor disconnects an inner list (the batch's first dispatch has run, its second
      hasn't), it collects;
    - then it puts each detached native in the state a cell's growth leaves it in (MAUI's
      `IPlatformMeasureInvalidationController.InvalidateMeasure(true)`) and lays it out.

    A second removal (the lists shown until then) is laid out one dispatch later, past the first batch's release; this
    is H1's case, where a batch shared across turns would already be gone. Every mutant fails it on every run, without
    GC stress. Locally on Mac Catalyst, ×3 in both registries: the hold passed 6 of 6; `natives`, `none` and the shared
    batch each crashed 6 of 6. On the iPhone, the hold passed 6 of 6, and `natives` and `none` failed their first
    execution, which ended the app. On Mac CI, ×10 in both registries: the hold passed 20 of 20, and each mutant
    (`natives`, `none`, the shared batch) crashed 20 of 20. Before this fixture, the same mutants failed only some runs on Mac CI, under 20 ms GC
    stress or by chance. Open item 1.

#### 4.12.4 Tests and mutants

Release: `dotnet restore Reactor.Maui.slnx -p:Configuration=Release`, then `dotnet build Reactor.Maui.slnx --no-restore
-c Release`: 0 warnings, 0 errors at `d5a4e89a`, and again after the review round at `1709235e` (the head differs only
in the shipping gate's consumer, which isn't in the solution). `Reactor.slnx` in Release is the Windows CI step (nothing under
`src/Reactor` or `src/Reactor.Core` changed).

Headless: `Reactor.Maui.Tests` 2,031 (4d-2's head plus `FlowAndAccessibilityTests`, `ModifierCensusTests`,
`ReadmeFlowSnippetTests` and the new matrix and inventory cases), `Reactor.Maui.Engine.Tests` 80, all passing; after
the review round (`1709235e`) 2,138 and 80, all passing, none skipped.
Mutants (`~/.cache/devruns/4d3/mut`), each against the test that names it; all 23 killed again at `d5a4e89a`, and
with the review round's (M24–M47, less M37 and M39) all 45 killed at `cbd615dc`. Since the review, M4 mutates `Visit`
(which the walk and the arrange share, deviation 17), and M19 the shared `MapperWraps`:

| Mutant | Killed by |
|---|---|
| M1 the walk prunes at a matching attribute | the walk test |
| M2 the walk skips the cells | the walk's cell test |
| M3 no Shell restore | the Shell test |
| M4 the arrange writes unconditionally | the arrange test (an unchanged re-arrange writes nothing) |
| M5 the freeze takes the declared value | the ghost tests |
| M6 the naive capture | the 18 states from a dirty native |
| M7 the unwind after MAUI's mapping | the delegate-chain test |
| M8 the kind key without registry and managed type (B3) | the kind-table collision test |
| M9 the direct z-index as a property | the z-index test |
| M10 a direct semantic clear writes null | the direct clear test |
| M11 the Controls heading cleared with `ClearValue` | the heading test |
| M12 the z-index routed to `view.Parent` | the route test |
| M13 layers computed on a ghost | the ghost inclusion test |
| M14 the bridge doesn't carry the direction | the bridge test |
| M15 no enforcement on a declaration-only change | the seam test |
| M16 the arrange repair skipped | the arrange test |
| M17 the census counts the direct z-index as a property | the census |
| M18 no record of clean natives | the record test |
| M19 the install wraps the view mapper only | the cached-chain test (deviation 1) |
| M20 the concrete mappers left out of the list | the list test |
| M21 no repair at connect | the connect-repair test |
| M22 the connect repair ignores the direct layout | the connect-repair test |
| M23 the connect repair also in a window | the connect-repair test |
| M24 clean ignores the native's history (I2) | the styled-semantics and external set-and-clear tests |
| M25 clean ignores the view's semantics (I2) | the styled-semantics test |
| M26 a read replaces the kind entry (I2) | the external set-and-clear test |
| M27 a clear needs every field gone (I1) | the heading-only and blank cases of the 72-state sweep |
| M28 a blank description promotes (I1) | MAUI's own layout demotion, an app's blank `SemanticProperties` |
| M29 `.Semantics` overwrites every field | the both-orders test |
| M30–M32 no walk from the Controls, direct or page call site | the call-site tests through `host.Render` |
| M33 a walk at mount | the mount call-site test |
| M34, M35 no repair at a cell bind, at a cell connect | the `ReactorCell` tests |
| M36 the walk prunes at a node without an attribute | the pass-through test |
| M38 the walk doesn't remap alignment | the pass-through test's recording handler |
| M40 a new native keeps the old intrinsic | the reconnect test (a second native with another intrinsic) |
| M41 an exit doesn't mark the ghost | the real-ghost reconnect test |
| M42 no enforcement on a Controls declaration-only change | the Controls declaration-only test |
| M43 no walk from the Shell call site | the Shell change test |
| M44 no clear is ever a clear | the sweep, asserted unconditionally |
| M45 the wrap runs at every chained mapper | the once-per-pass test |
| M46 layer one always before MAUI | MAUI's own layout demotion (R12) |
| M47 a blank name is a name | the both-orders test |
| M48 a native's first sight is always born | the pre-install description and post-install clear |
| M49 the probe reads every mapping as a connect | the probe on a real `ViewHandler` (`SetVirtualView`, then `UpdateValue`) |
| M50 clean ignores a set `AutomationProperties` value | the styled exclusion mapped outside the wrap |
| M51 an `AutomationProperties` mapping marks nothing | the styled exclusion set then removed; the wrap test |
| M52 the `AutomationProperties` keys unwrapped | the wrap test |
| M53 an unset `AutomationProperties` mapping marks the native | the wrap test (a plain label stays untouched) |
| M54 only `MissingMethodException` is a bind failure | the probe against a missing type and a missing assembly |
| M55 a bind failure leaves the probe available | the probe against a missing type, assembly and method |
| M56 a missing type is not a bind failure | the probe against a missing type |
| M57 a missing assembly is not a bind failure | the probe against a missing assembly |

Device mutants (`~/.cache/devruns/4d3/devmut.py`, the mutant worktree at `64fe8e6e`, `D3` again at `2a8bac10`), each
run on the fixtures it must turn red; the unmutated control is the gate run on the same device (all passing):

| Mutant | Device | Result |
|---|---|---|
| D1 the walk disabled | Mac Catalyst | killed: `Flow_Layouts` and `Flow_Walk`, both registries |
| D2 FD7 disabled | Mac Catalyst | killed: `Flow_Layouts [direct]`, `Lifecycle_RTL` |
| D3 the freeze doesn't reach the bridge (B2) | Mac Catalyst, Android | **survived**, on the native checks and on MAUI's resolution |
| D4 no freeze | Mac Catalyst | killed: `Flow_Ghosts`, both registries |
| D5 the naive capture | Mac Catalyst | killed: `Inclusion_Readback`, both registries |
| D6 the seam on the view mapper only | Mac Catalyst | **survived** |
| D7 the z-index route disabled | Mac Catalyst | killed: `ZIndex_Bridged` |
| D8 a direct semantic clear writes null | Mac Catalyst | killed: `Semantics_Readback [direct]` |
| D9 no repair at connect (at `cbd615dc`) | Mac Catalyst | killed: `Flow_Layouts [direct]` ("repaired at connect": 0 at connect, 4 at arrange) |
| D10 the arrange repair off (at `cbd615dc`) | Mac Catalyst | killed: `Flow_Layouts [direct]` ("the re-arrange ran the arrange check": 0) |
| D11 the arrange check repairs nothing (at `cbd615dc`) | Mac Catalyst | killed: `Flow_Layouts [direct]`, the arrange-only case (`xl` stays LTR; checks 2, repairs counted 3, nothing written) |

- **D3.** B2's hazard (an ancestor's change reaching a frozen ghost's Controls descendants through a `MatchParent`
  bridge) didn't reproduce. MAUI propagates `FlowDirection` over an element's *visual* children
  (`VisualElement.PropagatePropertyChanged`), and a bridge stands in the visual tree for its direct view (rule 3), so an
  ancestor's propagation stops at the ghost's direct view and never reaches its bridge. The natives keep the frozen
  direction on their own (Android inherits natively; on Apple FD7 copies the frozen layout's attribute). The freeze
  still writes the bridge, so what MAUI resolves for the ghost's Controls views stays the frozen direction if anything
  later re-resolves them from their parent; the headless M14 kills the missing write, and `Flow_Ghosts` keeps B2's
  scenario and MAUI's resolution as a regression guard.
- **D2 at head (review test 3).** D2 ran before the connect repair existed, so D9 and D10 split it at `cbd615dc`.
  The arrange repair isn't dead after the connect repair: `Flow_Layouts`' arrange-only case writes a layout's native
  attribute outside Reactor and MAUI while its anchored label is already in the window, and only the arrange check
  repairs it (3 views in a normal run). D10 removes the check (its positive control fails first); D11 keeps the check and
  drops its write, and the anchored label stays LTR. It stays: a ref or a native style can write a layout's attribute, and
  a connect repair only runs once.
- **D6.** The device app's first root mounts before any handler maps, so the view mapper's wrap reaches every handler.
  Deviation 1's concrete mappers matter for a handler type that mapped before the first root (an app that shows MAUI
  pages before Reactor's), which a device fixture can't stage after the process's first root. Its oracles are
  headless: the cached-chain test (M19) and the list test (M20).

**The shipping gate** (`tests/Reactor.Maui.ShippingGate/run.sh`, §2.14 premise 10), packed at `1709235e` (the same `src` as
`cbd615dc` and the head: nothing after `cbd615dc` touches it). The C# app's §4 page: a right-to-left
`ContentPage` with an explicit right-to-left direct stack anchoring a tappable (Controls) label, a named label, a
named `.AccessibilityHidden()` label and an `.ExcludedWithChildren()` stack; its Info.plists declare `en`, `ar` and `he`
(`CFBundleLocalizations`). Both labels are named so MAUI promotes them: the hidden one is out of the tree only by
Reactor's write, and the named sibling is the positive control (without an assistive client UIKit's own default
already leaves a label out, so the check alone passed with nothing written). The headless consumer declares a direct
stack's and a page's direction beside the inclusion modifiers.

| Consumer | Build | Result | Reactor IL warnings |
|---|---|---|---|
| headless (`net11.0`) | Debug | 6/6 (first run: CS0103, `cbd615dc`'s page check lacked `MauiHandlers`' namespace; fixed in `7f95ce78`) | — |
| C# | Mac Catalyst Debug | 16/16 | 0 |
| XAML | Mac Catalyst Debug | 12/12 | 0 |
| C# | iPhone `FBB64EA5` Debug | 16/16 | 0 |
| C# | Mac Catalyst NativeAOT (`REACTOR_SHIP_PUBLISH=1`) | 14/14 (hot reload skips in a published app) | 0 |
| C# | Android emulator-5560 trimmed (`TrimMode=full`) | 14/14 | 0 |

Gate mutant **G1** (`Inclusion.After` never applies the declared layer), packed and run on Mac Catalyst: killed, 2 of
16 fail (the hidden label reads `element True`, MAUI's promotion; the excluded stack `hidden False`), while the named
label's positive control and the direction check pass.

#### 4.12.5 Devices

**The final code** (`ed2de21a`, and `d5a4e89a`'s fixture timing fix), both registries. Full suites (every fixture
that isn't on demand: 4d-2's 321 and 4d-3's 23), the simulators with `REACTOR_HOST_MOTION=1` as in §3.12.6:

| Device | Fixtures | Passed | Skipped | Failed |
|---|---|---|---|---|
| Mac Catalyst | 344 | 312 | 32 | 0 |
| iPhone simulator `FBB64EA5` (iOS 27.0) | 344 | 311 | 33 | 0 |
| iPad simulator `222A93E8` (iOS 27.2) | 344 | 316 | 27 | 1 |
| Android emulator-5560 | 344 | 320 | 24 | 0 |

The iPad's failure is 4d-2's `Animation_ReducedMotion [controls]`: the host didn't turn Reduce Motion back off in time
(`switched back on (False)`), and the next five animation fixtures skipped with that reason. Run again with the host
(`REACTOR_HOST_MOTION=1`, `Animation_`): 10/10. The same suites at `64fe8e6e` (before deviation 11; Mac Catalyst at
`49058f7c`) passed with no failure: 312, 311, 321 and 320.

4d-3's own runs on top of the suites:

| Device | Locale | Host tree (`Host_Tree` + `host-tree-check.py`) | Real drags (`Gestures_Real`) |
|---|---|---|---|
| Mac Catalyst | — (no locale launch) | — (no host driver) | dispatch only |
| iPhone | `ar`: `Flow_Locale`, `Flow_Layouts` 4/4 | XCUITest: 18/18 checks | XCUITest swipes and a pan, `Running` 12 … 140, LTR and RTL |
| iPad | `he`: 3/4, then 4/4 twice after `d5a4e89a` (a run's first mount sampled before its first arrange, every width 0) | XCUITest: 18/18 | as the iPhone |
| Android | `ar`: 4/4 | uiautomator: 18/18 (in the full suite) | in-process and `adb` drags |

What the device runs showed, beyond the passes:

- **XCUITest keeps every element** and marks the ones VoiceOver skips `accessible="false"`: a hidden label is in the
  page source with that mark, so the host check counts a node as listed only without it. uiautomator's compressed
  dump drops them.
- **The host's first drag** also starts its XCUITest session (WebDriverAgent), up to tens of seconds; the fixture waits
  for it, else every later drag's events shift by one.

**After the review round** (`cbd615dc`, §4.12.7), the same suites with the hosts attached (iOS: Appium and
`host-gestures.py`, `REACTOR_HOST_MOTION=1`, `REACTOR_HOST_GESTURES=1`; Android: `REACTOR_HOST_A11Y_DUMP=1`), every
`run.sh` exiting 0, `host-tree-check.py` included:

| Device | Fixtures | Passed | Skipped | Failed | Host tree |
|---|---|---|---|---|---|
| Mac Catalyst | 344 | 312 | 32 | 0 | — |
| iPhone simulator `FBB64EA5` | 344 | 315 | 29 | 0 | XCUITest: 26/26 checks |
| iPad simulator `222A93E8` | 344 | 325 | 19 | 0 | XCUITest: 26/26 |
| Android emulator-5560 | 344 | 320 | 24 | 0 | uiautomator: 22/22 |

The locale runs (`Flow_Locale`, `Flow_Layouts`) then failed one case on both simulators: the review's arrange-only
case (§4.12.3 deviation 10) wrote the root right to left and required the anchored label to still read left to right,
which an `ar` or `he` locale already resolves to right to left (`unspec/RTL`). It now writes the opposite of what the
inherited tree resolved to (`0bc101d7`): `ar` iPhone 4/4, `he` iPad 4/4, Mac Catalyst 2/2 (its two `Flow_Locale`
cases skip, no locale launch), Android `ar` 4/4 (Android has no repairs, so the case doesn't run there). The other
change after `cbd615dc` (the carousel's accessibility enable, §4.12.7) was run on the iPhone with the fixtures it
touches (`CarouselView_Accessibility`, `Semantics_Readback`): 4/4.

#### 4.12.6 Performance (premise 10)

Measured on Mac Catalyst (this Mac) and Android emulator-5560 (`~/.cache/devruns/4d3/bench`), Release, nothing else of
ours running, under 4d-1's protocol: rule 1 (a metric fails only if it misses in two runs of the same instrument),
in-process controls, budgets fixed before measuring (§4.8 premise 10).

**The unanimated tree against the 4d-2 head** (`paired.py <platform> --baseline` at `0d3f78cc`, 9 rotated quadruplets
B/C/B2/X, both registries, four scenarios, render, layout and allocations; candidate `6939cd94`). Both platforms pass
under rule 1 (`paired.py --combine`):

| Platform | Run 1 | Run 2 | Rule 1 |
|---|---|---|---|
| Mac Catalyst | the candidate passes every metric (largest: `Mount/direct/render` +2.9% against T 3.0%); B vs B misses `Reverse/*/layout` | the candidate passes every metric; B vs B misses `UpdateAll/controls/render` | pass: no metric misses twice; X fails the gate adequately on every reachable metric in both runs |
| Android | the candidate passes every metric; B vs B misses `Mount/controls/render` | gate passes outright (candidate, B vs B, X) | pass |

The candidate's only code on the unanimated path is AX6's and FD7's installs (one wrapped mapping per handler type,
returning at once for a view that declares nothing) and FD7's arrange check (a layout without Controls children reads
nothing).

**The RTL leg and R6's flips** (`REACTOR_BENCH_MODE=flow`, `FlowBench.cs`): the tree of §4.8 (eight sections of direct
layouts three deep, 48 Controls views anchored in them, half of them layouts) mounted LTR twice (the control and
its calibration) and under an explicit RTL, rotated, 9 measured iterations; from run 2 on, a diagnostic arm mounts the
RTL tree without Reactor's Apple repairs (`rtlbare`), to attribute the RTL leg's cost.

- **A miss, attributed and fixed.** Mac Catalyst's direct registry laid the RTL tree out 18.8%, 18.0% and 16.0% slower
  than LTR in runs 1–3 (T 3.0–7.5%), and the bare arm attributed 14.7–16.4 points of it to the repairs: FD7 wrote the 48
  anchored views at their first arrange, with the views already in the window, each write a relayout and a text remap.
  Deviation 11 moves that write to the views' connect (`ed2de21a`). Runs 8 and 9, the final code: **+2.9% (T 3.0%) and
  +2.0% (T 4.5%)**, the repairs' share 2.2% and 1.6%; the Controls registry, where Reactor writes nothing at mount,
  measures +2.8% and +3.4% (MAUI's and UIKit's own RTL cost; its one miss isn't repeated). Every other RTL metric passes
  in both runs on both platforms (Android, runs 2 and 3: one `direct/layout` miss in run 3 with a 2 ms layout, not
  repeated; Android has no repairs).
- **R6's flips** (root explicit RTL → inherit → explicit LTR → inherit, 9 times each, Mac Catalyst): the native writes per
  flip are bounded by the views whose attribute changed — the Controls registry 0 for an explicit flip (MAUI propagates
  it) and 184 for a return to inherit (every view MAUI left stale); the direct registry 96 for an explicit flip and 184
  for a return. **An unchanged re-arrange wrote nothing in every flip** (`rearrangeWrites` 0), one walk per flip, no
  arrange repairs left after the walk. A flip settles in 12–26 ms of render and 1–20 ms of layout (the same order as
  the LTR mount's own layout). On Android nothing is written (no repairs).

#### 4.12.7 The review round (PR #24 at `59440fe8`)

Each finding was fixed test-first: the test red at `59440fe8` (or against the mutant named), then green. Resuming the
round (`0bc101d7`, `1709235e`, `7f95ce78`) found three more, each red first: the carousel fixtures' accessibility
enable bypassed the automation switch's save, the review's own arrange-only case assumed a left-to-right locale, and the
shipping gate's hidden check had no positive control (its headless consumer also didn't compile).

| Finding | Red | Fix | Mutants |
|---|---|---|---|
| I1 a partial clear | heading-only and `""` cases of the sweep, both registries (10 failures with I2's) | deviation 14 | M27, M28, M44, M47 |
| I2 cache poisoning | the styled-semantics test; an app's set-and-clear, then Reactor's image of that kind | deviation 13 | M24, M25, M26 |
| I3 Apple read timing | `Characterize_A11y_I3_InWindowButton`: False in the window before layout | deviation 15 | — (device characterization; the stub port's `Windowed`) |
| R12, found by test 12 | the layout kind's cleared hint kept its synthesized label (Mac) | deviation 16 | M46 |
| 1 FlowBench flips | the re-arrange counts `rearrangeChecks`, required > 0 (`InvalidateLayouts` forces it) | — | M4 (the flips leg) |
| 2 flow counts | `Flow_Layouts`' counts (deviation 10) | — | D9, D10, D11 |
| 3 FD7 at head | D9, D10 at `cbd615dc`; the arrange-only case | — | D9, D10, D11 |
| 4 call sites | `host.Render` on each registry and a page; `ReactorCell` bind and connect | the cell hook guarded by `Handler` | M30–M35, M43 |
| 5 walk gaps | a node with no attribute over a stale child; a recording alignment handler | the redundant Shell branch removed (deviation 17) | M36, M38 |
| 6 unconditional sweep | `clears = false` survived the `IsManaged` guard | the guard removed | M44 |
| 7 reconnect oracle | a second native with another intrinsic | — | M40 |
| 8 AX7 ghost reconnect | a real ghost's new native; `Flow_Ghosts`' reconnect on device | — | M41 |
| 9 positive controls | `Flow_Walk`, `Lifecycle_RTL`: reads non-empty and on the expected side; the late read includes a newly realized row | — | — |
| 10 `Host_Tree` | run.sh runs `host-tree-check.py` on a `HOST-TREE` line and fails on its exit; AX3 (an image's AutomationId never a name) | — | — |
| 11 geometry | clear back to fresh (the set read the positive control), z-index lowered, a tap on the clipped-away half still hits | — | — |
| 12 semantics kinds | layout and entry kinds; set → update → clear | R12 | M46 |
| 13 inclusion | a reconnect still hidden, `ReuseItemTrees` rebinds across kinds, a child under `ExcludedWithChildren`, a style after `AccessibilityHidden` | — | — |
| 14 census | the Controls declaration-only test; both registries named | — | M42 |
| 15 delegate chain | Android's fresh read contains `collection` and `click` | — | — |
| `.Semantics` overwrites | the both-orders test | merge (§4.12.2) | M29 |
| attached properties unset | a headless test pins `AutomationProperties` unset | README | — |
| README, spec text | the grouping snippet (`ReadmeFlowSnippetTests`), `.Set` and ref lifetimes, `.Set(FlowDirection)` unrepaired, the Tabs/Flyout claim limited to `NavigationStack`, deviations 4, 5, 12; "half"; spec 902's 4e line | — | — |
| shipping gate | an RTL page, `.AccessibilityHidden()`, `.ExcludedWithChildren()`, `CFBundleLocalizations` en/ar/he; then a named positive control for the hidden check, which passed with nothing written (`1709235e`), and the headless consumer's missing namespace (`7f95ce78`) | — | G1 (§4.12.4) |
| security | run.sh's trap set before `set-app-locales`, the prior locales restored; Android dumps only with `REACTOR_HOST_A11Y_DUMP=1`, in `/data/local/tmp`, removed after the pull; `_AXSSetAutomationEnabled` persists, so the first enable saves it and the runner restores it at the end. The carousel fixtures' own enable bypassed the save (found resuming the round): with a carousel fixture before an A11y one, the iPhone's `com.apple.Accessibility AutomationEnabled` went 0 → 1 across a run (red, which is also the persistence proof), and 0 → 0 once both enables share the save (`0bc101d7`) | the carousel's enable through `A11yPlatform` | — |
| alternatives | `MapperWraps` (deviation 17); one `States` lookup; the arrange through `Visit`; one page table; the cell hook only with a handler; the FlowBench scroll leg | — | M45, M4, M19 |

Decided otherwise, or deferred:

- **A heading going away alone isn't a clear.** The finding suggested it as an example; MAUI promotes only on a non-blank
  description or hint, so by the finding's own rule it doesn't demote, and the sweep pins both.
- **A blank name is stored as none** rather than matching UIKit's hidden-empty-label quirk: an empty
  `accessibilityLabel` hides a `UILabel` and no explicit flag restores its computed default (deviation 14).
- **Tabs and Flyout under RTL** weren't characterized; the README claims only `NavigationStack`.
- **The disagreement remap** wasn't built (deviation 12).
- **The iPad simulator's `AutomationEnabled`** was 1 before the runner saved it (an earlier run's); it was left as found.
- **D3 and D6** still survive on device, for the reasons above; their oracles are headless (M14, M19, M20).
- **The locale fix's mutant.** The arrange-only case writes the opposite of what the inherited tree resolved to; under a
  left-to-right locale that is the same write as before, so D10 and D11 (killed by it at `cbd615dc`) weren't run again.
- **The shipping gate's XAML consumer on iOS, its published runs, and the C# consumer's published iOS run** weren't
  run in this round: the §4 page is only in the C# consumer, which ran Debug on Mac Catalyst and the iPhone, NativeAOT
  on Mac Catalyst and trimmed on Android; the XAML consumer ran Debug on Mac Catalyst.

**The verification round** (on `e8f97bc7`). Both reviewers confirmed I1–I3 fixed and found the same hole left in I2's
"provably clean": a native whose history the seam doesn't know read as clean. Fixed in `591e4508` (deviation 18),
each case red first:

| Finding | Red at `e8f97bc7` | Mutants |
|---|---|---|
| An unknown history is not clean (high, reproduced) | an app's label described before the install, cleared after it: its kind learned the promoted flags, and a Reactor label of that kind, described and cleared, ended promoted | M48, M49; D12 |
| `AutomationProperties` keys count as touched (medium) | a styled `ExcludedWithChildren`, then `.IsInAccessibleTree(true)`: the kind learned the hidden flags, mapped through the wrap, outside it, and with the style set then removed (3 cases) | M50–M53 |

Headless: `Reactor.Maui.Tests` 2,144 (6 new: the two regressions, the probe on a real `ViewHandler`, the wrap on a
mapper), `Reactor.Maui.Engine.Tests` 80, all passing; Release 0 warnings, 0 errors at `591e4508`. Device mutant **D12**
(the probe never reads a connect, so every native is unknown): killed on Android (`Semantics_Readback`,
`Inclusion_Readback`, `Inclusion_DelegateChain` on both registries, 6 of 6 red; unmutated 6/6), which also shows the
`UnsafeAccessor` binds on the device's runtime; it survives on Mac Catalyst (6/6), where the documented defaults already
equal the gate kinds' intrinsics, so the headless M48 and M49 are its oracles there.

Full suites at `591e4508` (Android with `REACTOR_HOST_A11Y_DUMP=1`):

| Device | Passed | Skipped | Failed | Host tree |
|---|---|---|---|---|
| Mac Catalyst | 311 | 32 | 1 | — |
| Android emulator-5560 | 319 | 24 | 1 | uiautomator: 22/22 |

Both failures are timing fixtures outside 4d-3, run while the machine's load average stood at 150–230 (other
sessions' builds). Mac Catalyst's `Characterize_FlyoutPage_LayoutBehaviors` (4b) sampled the flyout mid-animation
(`animating [UIView[position]]`); run alone 2 of 3, then interleaved with the pre-fix commit `e8f97bc7`: 4/4 at each.
Android's `CarouselView_Fling` (a known flake, §2.18.5) saw no deceleration frames after the lift; interleaved,
16/16 at the head and 15/16 at `e8f97bc7`. No mechanism connects either to the change (a history entry per native and
two `IsSet` reads per `AutomationProperties` mapping).

**The probe's bind failures** (the second verification, on `8b073ac9`; medium, both reviewers, reproduced). The
accessor's fallback caught only `MissingMethodException`, but CoreCLR resolves an `UnsafeAccessorType` at the first
call and throws `TypeLoadException` for a moved or renamed type and `FileNotFoundException` for a missing assembly,
which escaped on every `Semantics` mapping. `f0f0ad32` binds the accessor once, lazily, through `ConnectProbe`, and
any bind failure (deviation 18's list) makes it unavailable for good. Red first: the probe's shape against a missing
type and a missing assembly threw those two exceptions (a missing method was already caught); green, all three read
unknown, set `Unavailable` and don't throw, beside a positive control that binds the real member. M54–M57 killed.
Headless 2,147 and 80, all passing; Release 0 warnings, 0 errors at `f0f0ad32`; Android's D12 fixtures
(`Semantics_Readback`, `Inclusion_*`) 6/6 at `f0f0ad32`, so the eager bind still binds on the device.

**The mount leg after the per-native history** (the review asked whether a `ConditionalWeakTable` entry per native at
its connect stays inside tolerance): `paired.py maccatalyst --baseline` against the 4d-2 head `0d3f78cc`, candidate
`f0f0ad32`, the protocol of §4.12.6 (9 rotated quadruplets B/C/B2/X, both registries, four scenarios). The gate passes
in this one run (candidate, B vs B, and X failing adequately on every reachable metric), so rule 1 needs no second:

| Metric | C vs B | T | Run 2 at `6939cd94` |
|---|---|---|---|
| `Mount/controls/render` | +1.4% | 3.0% | +0.8% |
| `Mount/controls/layout` | +1.4% | 3.0% | +0.2% |
| `Mount/controls/alloc` | +0.0% | 3.0% | +0.0% |
| `Mount/direct/render` | +2.4% | 3.0% | +1.2% |
| `Mount/direct/layout` | +0.9% | 3.0% | +0.2% |
| `Mount/direct/alloc` | +0.1% | 3.0% | +0.1% |

The direct registry's mount render moved up about a point, still inside T; every other metric of the run passes too
(largest `UpdateAll/controls/layout` +1.6% against 3.6%). The machine was shared with other sessions' builds when the
run started (load average 335, falling to 6 by its second half).

**CI on `911b424f`** (MAUI workflow run 47175880918; WinUI green after two known flakes were rerun):

- **Mac Catalyst, `Flow_Ghosts [controls|direct]`: "no IView found on screen".** GitHub's macOS runner has Reduce
  Motion on (§3, 4d-2), so an exit finishes at once and the ghost is gone before the fixture reads it. Reproduced on the
  iPhone simulator with Reduce Motion turned on for the run (4 of 4 red, with A10's on-demand ghosts). Both now go
  through 4d-2's `Motion` gate (MAUI's ticker; `SkipException` naming the setting), `eb2246f3`: with Reduce Motion on,
  4 skipped; with it off (restored to the simulator's 0) 4/4, Mac Catalyst 4/4. No other 4d-3 fixture needs a ghost or
  motion (the scan covered every device-test file 4d-3 changed: only these two declare a transition or an animation).
- **iOS, `CollectionView_SelectionInItems_Recycling [direct]` (no cell showed two items) and `Border_Geometry
  [controls]` (timed out after 30 s)**, both from before 4d-3 (4c-2, 4c-3a). On the iPhone simulator, interleaved
  with the 4d-2 head `0d3f78cc`: 10 runs of the pair alone, 0 failures at `911b424f` and 0 at `0d3f78cc`; 5 runs in
  suite context (`CollectionView_`, `SwipeView_`, `Border_`, `ContentView_`, 36 fixtures), 0 and 0. The rates are equal,
  and none of 4d-3's paths acts on them: neither fixture declares a direction, so FD4's cell hook returns after one
  read of the list's attribute and the walk never runs; `Border_Geometry [controls]` has no direct layout, so FD7 (the
  arrange check and the connect repair) never runs; neither changes a z-index. They are recorded as pre-existing CI
  flakes of the slower runner (the same job's history has the collection fixtures' others, e.g.
  `CollectionView_RefsInItemComponents_FollowTheirCells`, before 4d-3).

#### 4.12.8 Open items

1. **The Mac Catalyst teardown race** (deviations 9 and 19): root-caused and mitigated in Reactor (deviation 9, PR #33,
   for the cells; deviation 19, PR #43, for a removed view's host and the view itself). What stays open is MAUI's:
   - its list cell types need a `NativeHandle` constructor, pending upstream approval;
   - its items controllers reach their view through a weak reference, so a plain MAUI app that drops a removed
     `CollectionView` before the commit would hit the same NRE. The plain-MAUI characterizations keep their views
     referenced, so they don't exercise this; it is pending upstream approval.
   - a plain MAUI `CollectionView` whose template hosts a Reactor view isn't covered by Reactor's cell hold.

   `ReleasedPeers`' two dispatches are measured, not a commit boundary (deviation 19). The test host aborts on any
   such exception on Mac Catalyst, so a recurrence is a crash with its stack, not a hang.
2. **An app handler that owns the `Semantics` key** and was created before the first root isn't covered by the seam
   (deviation 1); the README's escape-hatch note covers writes that bypass the mapping.
3. §4.10's items 2–8 stand.
4. **The connect probe reads a MAUI internal** (`IsConnectingHandler`, deviation 18). If a later MAUI renames or moves
   it (the method, its type or its assembly), the probe binds as unavailable without throwing, every native reads
   unknown, and Android's cleared labels fall back to the documented defaults (D12's failures); the headless probe test
   (M49) fails first on a MAUI update. A public connect signal in MAUI would remove it.
