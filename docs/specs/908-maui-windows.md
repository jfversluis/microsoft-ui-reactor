# Spec 908: Reactor's MAUI renderer on Windows (phase 4g)

Phase 4g closes the gap spec 902 leaves for Windows: the MAUI renderer has been built and gated on Mac Catalyst, iOS,
iPadOS and Android only, and its WinUI-backed MAUI target has never been compiled, let alone run. 4g verifies it, fixes
what Windows breaks, and adds the desktop window features spec 902 assigns to it: the title bar, window properties,
a second window, and the menu bar on Windows. It stacks on 4e-2's gated head (`861ebb59`).

**Status: revision 0, characterization and design for review by two model families. No product code.** The
runner, the Windows branches of the device tests' platform helpers and the on-demand characterization fixtures are
committed (§9.1); product code changes are only described. Two Dev Box runs, the full baseline with crash isolation and
the characterization (W1–W15), were queued and blocked behind another task on the box (§2.1 E7); their rows are marked
**⟨pending⟩** and the decisions that depend on them say so.

**How claims are marked.** A claim about Windows behaviour cites its row: **⟨En⟩** environment, **⟨Cn⟩** compilation,
**⟨Bn⟩** the baseline run, **⟨Wn⟩** characterization, **⟨An⟩** analyzers. Code is cited at Reactor `861ebb59` and MAUI
11.0.0 (`dotnet/maui` paths).

| Decision (proposed) | Topic | Where |
|---|---|---|
| G-1 | Fix the Windows compile break by qualifying `System` (`global::`), and make CI build the Windows TFM so it can't return | §4.1 WC1–WC2 |
| G-2 | Device tests on Windows run on GitHub's `windows-latest` (an interactive session, as the WinUI selftests already use), with `run.ps1`; the Dev Box is for characterization only | §4.2 WR1–WR4 |
| G-3 | On Windows the dialog queue holds while **any** `ContentDialog` is open in the window's XAML root, the queue's own or not: WinUI allows one, and MAUI's `DisplayAlert` then crashes the process | §4.3 WD1–WD4 |
| G-4 | Split 4g in two (three if the carousel port is wanted now): 4g-1 Windows baseline, 4g-2 desktop window features | §8 |
| G-5 | `TitleBar(...)` keeps WinUI's name and its placement anywhere in the tree; it mounts into the window's `TitleBar` slot through a window portal | §5.2 WT1–WT6 |
| G-6 | Window properties take WinUI's `WindowSpec` names on a MAUI-side record; declared values are owned, cleared to MAUI's defaults when undeclared, and the user's moves and resizes are reported, never fought | §5.1 WW1–WW7 |
| G-7 | Input on Windows tests: UI Automation patterns in process where they exist; injected input only in an active session, never claimed from a disconnected one | §4.6 WI1–WI3, Q-1 |

## 1. The phase

### 1.1 Scope

From spec 902 (rows 64, 87, 88, 101, 121, 138, 139, 140; plan item 7) and the earlier phases' follow-ups:

| Item | Spec 902 row | WinUI counterpart | Sub-phase |
|---|---|---|---|
| Windows (WinUI-backed MAUI): the renderer compiles, the device suite runs, both registries | 140 ⬜ | — | 4g-1 |
| The path transform reset's `WINDOWS` branch (spec 904 §4.13) | 140 | — | 4g-1 |
| Whether MAUI's Windows progress bar clears a color (spec 904 §4.15) | 140 | — | 4g-1 |
| The carousel's Windows port (spec 904 §5.4); until then MAUI's `Position` fallback | 56, 140 | — | 4g-3 (proposed) |
| Animations on Windows (spec 905 §3) | 101 "Windows (4g)" | spec 014 | 4g-1 |
| Analyzers (hook rules) on MAUI code | 139 ⬜ | `src/Reactor.Analyzers` | 4g-1 |
| Hot reload verified with real edits | 138 🟡 | `HotReload.cs` | 4g-1 |
| TitleBar (Windows) | 64 ⬜ | `TitleBar(title)` → `TitleBarElement` (`Dsl.cs` 901, `Element.cs` 5141) | 4g-2 |
| Window properties: title, size, minimum and maximum size, position | 87 ⬜ | `WindowSpec` (`Hosting/WindowSpec.cs` 72–340) | 4g-2 |
| Multi-window: a second `ReactorWindow` | 88 ⬜ | `ReactorApp.OpenWindow(WindowSpec, …)` (`ReactorApp.cs` 758, 776) | 4g-2 |
| MenuBar on Windows (4e-2 built Apple) | 121 🟡 | `MenuBar(Menu(…))` | 4g-2 |
| Context menus, tooltips, accelerators, Tab order (4e-2) and pointer, pan, pinch, drag and drop (4e-1) on Windows | 4e rows | spec 906 | verified in 4g-1 where in-process, 4g-2 where input is needed |
| WinUI's `PanGesture` doc fix (velocity in DIP per millisecond; `Began`'s delta is the latest increment), docs regenerated on Windows | — (spec 906 R2) | `src/Reactor/Input/Gestures.cs` 9–19 | 4g-1 |
| The macOS CI runner's Reduce Motion skips the animation fixtures | — (4d-2 report) | — | 4g-1 (§6.2) |

### 1.2 WinUI names

Spec 902 §1's rule holds: where WinUI Reactor has the feature, the MAUI API takes its name and shape, and a difference
needs a reason here.

| Feature | WinUI Reactor | MAUI renderer (proposed) | Why it differs |
|---|---|---|---|
| Title bar | `TitleBar(string title)` → `TitleBarElement { Subtitle, Content, LeftHeader, RightHeader, IsBackButtonVisible, OnBackRequested, IsPaneToggleButtonVisible, HeightOption, AutoRefreshDragRegions, … }`, an element anywhere in the window's tree; Reactor calls `SetTitleBar` on it | `TitleBar(string title)` → a MAUI `TitleBarElement { Subtitle, Content, LeftHeader, RightHeader, Icon }`, anywhere in the tree, mounted into `Window.TitleBar` (WT1) | MAUI's `TitleBar` is a window property (`Window.TitleBar`), with `LeadingContent`, `Content`, `TrailingContent`; it has no back button, pane toggle or height option (WT6) |
| Window properties | `WindowSpec { Title, Width, Height, MinWidth, MinHeight, MaxWidth, MaxHeight, StartPosition, ManualPosition, … }` (immutable, diffed on update) | a MAUI `WindowSpec` record with the subset MAUI's `Window` carries, the same property names (WW1) | MAUI's `Window` has no presenter, backdrop, taskbar, level or embedding; WinUI's record lives in the WinUI assembly |
| Opening a window | `ReactorApp.OpenWindow(WindowSpec, Func<Component>)` | `ReactorWindow.Open(WindowSpec, Element)` over `Application.OpenWindow` (WM1) | MAUI apps own their `Application`; Reactor has no `ReactorApp` on MAUI |
| Menu bar | `MenuBar(Menu(…))` element | `Page(…).MenuBar(Menu(…))` (spec 906 MB1), unchanged | spec 906 §1.3 |

### 1.3 Principles

Spec 906 §1.4's, and the lessons of 4e that apply directly to Windows:

- **Characterize on the device first**, and a measurement names its driver (UI Automation in process, `SendInput`,
  `InputInjector`, a programmatic call); a disconnected session is not an active one (E4).
- **Ownership epochs**: a callback from a retired build, window or dialog runs nothing (spec 906 R4, MB4).
- **Deferred cleanup of the exact retired instance**: what a removal must undo is recorded at the add and undone on
  that object, even after its handler or native changed (spec 906 CX3).
- **Identity held by object**, never by position or lookup: a window, a `ContentDialog`, a menu item.
- **Positive controls on every zero or no-match check**: a readback that can come back empty is shown, in the same
  fixture, to see a value.
- **No assertion retries**; only a driver's "reached nothing" is retried, with its reason logged.
- **No patching of MAUI's private internals**: public types and handlers only; MAUI defects are documented and worked
  around above MAUI, or left to MAUI.
- **WinUI unchanged** except the documentation fix in §6.1; the API index stays byte-identical.

## 2. The Dev Box and the runner (step 0, built)

### 2.1 Environment (E-rows)

The Dev Box `CopilotWindowsValidation` (project EngThrive, 16 vCPU, 64 GB, image 1ES-DevBox-Default-Image 2026.1119.1),
driven only through the Dev Box task API as SYSTEM.

| Row | Measure | Result |
|---|---|---|
| **E1** Software | OS, SDKs, workloads | Windows 11 Enterprise 10.0.26200; .NET SDK 11.0.100 with runtimes 8.0.34, 10.0.15, 11.0.0; workloads `maui-windows` 11.0.0, android, ios, maccatalyst (installed by VS 18.12); git 2.56.1; Windows SDK 10.0.26100; Developer Mode on (`AllowDevelopmentWithoutDevLicense` 1); Windows App Runtime 1.8 (8000.994) and **2.x (2.7.0.0)**, which MAUI 11's apps load (`Microsoft.UI.Xaml.dll` from `Microsoft.WindowsAppRuntime.2_2.7.0.0`, B66); 884 GB free. Nothing installed |
| **E2** Package feed | `dotnet restore` against nuget.org | **blocked**: a TLS handshake alert from schannel, curl and .NET alike (the 1ES image's network policy); the user's own NuGet.Config uses the 1ES proxy `packagefeedproxy.microsoft.io`, which works. The box's checkout gets a local `nuget.config` with that feed (never committed) |
| **E3** SYSTEM's temp folder | MakePri during a WinUI library build | `C:\Windows\system32\config\systemprofile\AppData\Local\Temp` **doesn't exist**, so MakePri fails with `0x80070003` (path not found); the scripts point `TEMP`/`TMP` at `C:\w\r4g-tmp` |
| **E4** The user's session | `explorer.exe`, `quser`, WTS | `EUROPE\joverslu`, session 2, **Disconnected** (last logon 11/25); no console user. A WinUI window runs there: the app launched, rendered its fixtures and reported TAP (B1–B65). Whether input reaches a disconnected session is W2 ⟨pending⟩ |
| **E5** Launching into the session | a scheduled task as the explorer owner, `LogonType Interactive`, from SYSTEM | works: `run.ps1` registers, starts, follows and removes it (§2.2) |
| **E6** Task execution | the Dev Box task API | tasks run **serially**; a task's log is readable after it ends; long sleeps in a polling program are capped at 30 s by the shell tool, so polls loop |
| **E7** The queue | tasks queued after 13:57Z | **blocked** behind another agent's `runAs: User` task, `WaitingForUserSession` (it starts only with an active RDP session). The baseline (B, full suite) and characterization (W) runs are queued (`301f9816`, `1d6c2659`) and self-contained; their output lands in `C:\w\r4g-logs` |
| **E8** Local compile check | the Windows TFM on macOS | possible for C#: a scratch copy (outside the repo) with the Windows TFM forced, `EnableWindowsTargeting`, `AppxGeneratePriEnabled=false` and a stub entry point instead of `App.xaml` (MakePri and the XAML compiler are Windows executables); a planted error was caught (positive control). Not a gate: the CI build (WC2) is |

### 2.2 `run.ps1` (built: `tests/Reactor.Maui.DeviceTests/run.ps1`)

The PowerShell counterpart of `run.sh`. Mapping:

| `run.sh` | `run.ps1` |
|---|---|
| `dotnet build -f net11.0-<platform>` | `dotnet build -f net11.0-windows10.0.19041.0` (unpackaged: `WindowsPackageType None`; the app is a plain process) |
| launch: `open -W`, `simctl launch --console-pty`, `adb shell am start` | `Start-Process` with stdout and stderr redirected, in the current session; from session 0 (a Dev Box task, a service) through a scheduled task as the explorer owner (E5), removed when the run ends; no logged-on user stops the run with that reason |
| the console log (NSLog, logcat) | stdout (`windows.<segment>.log`) **and** `REACTOR_DEVICE_TEST_TAP_FILE`, which the runner appends each TAP line to as it emits it, so a crash keeps the report so far |
| one process per run | **crash isolation**: the runner writes the fixture it is running to `REACTOR_DEVICE_TEST_CURRENT_FILE`; when the app exits without the done marker, `run.ps1` reports that fixture `not ok` with the exit code (`0xC000027B`, a stowed WinRT exception, ends the process) and starts the app again at the next one (`REACTOR_DEVICE_TEST_FROM`, 1-based, same filter, so numbers match); segments are merged into one report with one plan, a recomputed summary (`crashes n`) and one done marker |
| `REACTOR_DEVICE_TEST_FILTER`, `REACTOR_DEVICE_TEST_TIMEOUT` | `-Filter`, `-TimeoutSeconds` (the variables are read as defaults) |
| host requests (`REACTOR-KEY-BACK`, `-TAP`, `-HOLD`, `-KEY`, `-KEYCOMBO`, `-DND`, `-MOUSE`, `-SEQ`, `-GESTURE`, `-LOOK-TOGGLE-SYSTEM`, `-ANIM-MOTION`, `-A11Y-DUMP`, `-BRING-TO-FRONT`) | **not answered yet**. On Windows an app *can* inject input into its own window (unlike iOS and Android), so the design keeps drivers in process (WI1); the host requests that remain (theme, motion, the UIA tree dump) are WR3 |
| `artifacts/device-tests/<platform>.tap`, exit non-zero unless exactly one passing report | `artifacts/device-tests/windows.tap`, the same rule |

The runner change (`Runner.cs`) is three environment variables, inert when unset, so the Apple and Android runs are
unchanged.

### 2.3 The device-test project on Windows (built)

The project already targeted `net11.0-windows10.0.19041.0` on Windows but had never been compiled there: **58 errors in
6 files** ⟨C2⟩, all Apple- or Android-only helpers without a Windows branch. Fixed in test code:

- `WindowsPlatform.cs`: `WinUITree` (a breadth-first walk of the WinUI visual tree); `CarouselPlatform`'s Windows
  readback through the `ScrollViewer` MAUI's Windows handler pages with (offset, a manipulation or intermediate view
  change as "moving", the text block nearest the viewport's center); `WinNative` (session state, input desktop,
  `SendInput`, cursor), for W1–W2.
- `NativeDialogs`: MAUI's Windows dialogs are a `ContentDialog` (alerts: accept is the primary button, cancel the
  secondary; prompts: `PromptDialog`, its value in `MauiPasswordTextBox.Password`) or a `Flyout` of `ActionSheetContent`
  (action sheets) (`AlertManager.Windows.cs`); found among the XAML root's open popups and answered through UI
  Automation's invoke on the button; `PresentForeign` shows a `ContentDialog` outside the queue.
- `Platform.cs`: text (`TextBlock`, `TextBox`, a button's text block), typing (`TextBox.Text`, raising `TextChanged`),
  toggles (`ToggleSwitch.IsOn`), sizes and window frames (`TransformToVisual`), a page shown (loaded, laid out,
  visible).
- Skips with a reason where Windows needs input not yet ported (span taps, carousel drags, typing past a prompt's
  maximum length): each names W-Q1.

## 3. What Windows shows

### 3.1 Compilation (C-rows)

| Row | Measure | Result | Triage |
|---|---|---|---|
| **C1** `src/Reactor.Maui` for `net11.0-windows10.0.19041.0` | `dotnet build` on the box | **20 compiler errors** (the fix touches 63 lines in 26 files): inside `namespace Microsoft.UI.Reactor.Maui…`, a qualified `System.Runtime…`, `System.Collections…`, `System.ComponentModel…` binds to the Windows App SDK's `Microsoft.UI.System` namespace (CS0234, then CS0538/CS0738 on explicit `IEnumerable` implementations, and CS0103 where an interpolation hole held `System.Runtime.CompilerServices.RuntimeHelpers`). The same trap the repo's instructions note for the WinUI tests. With every such reference qualified `global::System` (63 lines; box-only, not committed) it builds with 0 errors | **renderer bug** (WC1) |
| **C1a** Warnings once it compiles | Debug build | **33 warnings**, among them `CsWinRT1032` (a collection expression targeting `IReadOnlyList<Page>`, not AOT-safe under WinRT, `ShellSectionNavigator.cs` 689). The repo's Release builds treat warnings as errors (`Directory.Build.props` 72), so a Release Windows build fails until they are fixed or justified | **renderer bug** (WC1) |
| **C1b** Why nobody saw it | `.github/workflows/maui.yml` | every MAUI job runs on `xcode-27` (macOS); the Windows TFM is added only `IsOSPlatform('windows')`, so **no CI job compiles it** | **process gap** (WC2) |
| **C2** the device-test project | build after C1 | 58 errors in 6 files (`CarouselCharacterization.cs`, `CarouselFixtures.cs`, `DialogFixtures.cs`, `ShellAuditFixtures.cs`, `ItemsPlatformInput.cs` and the `CarouselPlatform` partial): helpers that exist only under `IOS`/`ANDROID` | **test assumes Apple/Android** (fixed, §2.3) |
| **C3** the shadow-layout library | MakePri as SYSTEM | E3 | environment |

### 3.2 The baseline (B-rows)

`run.ps1` with the default suite (both registries: each core fixture runs `[controls]` and `[direct]`), 373 fixtures.
The first run (`ed7364f5`, before crash isolation) reached fixture 66 and crashed; the full run with crash isolation is
⟨pending⟩ (E7). Triage classes: **R** a Windows renderer bug, **M** MAUI-on-Windows behaviour Reactor must design for,
**T** a test that assumes Apple or Android (fixed in the test, or a Windows premise), **I** an instrument to fix first.

| Row | Fixture(s) | Result | Class | Reading |
|---|---|---|---|---|
| **B1** | 1–65 not listed below (`Counter_*`, `Grid_*`, `Keyed_*`, `Label_*` on both registries; `Echo_ProgrammaticWrites_*`, `Echo_InputAfterUnmount_*`; `Page_Disappearing_*`; `Theme_*`; `Removal_*`; `NavigationHost_*` (9 of 10); `Shell_*` (13 of 16); `Dialogs_OneButtonAlert`, `TwoButtonAlert`, `Prompt`, `Declarative`, `OnAModalOpenedAfterAnEarlierDialog`) | **49 pass** | — | the renderer mounts, updates, keys, navigates, runs Shell and dialogs on WinUI-backed MAUI, in a disconnected session |
| **B2** | `Entry_ControlledValue_IsCorrectedOnThePlatform` [controls], [direct] | fail: "timed out after 5000 ms waiting for the state to take the corrected value" | **R?** ⟨W13⟩ | WinUI's `TextBox.TextChanged` is raised asynchronously (MAUI's `EntryHandler.Windows` reads `MauiPasswordTextBox.Password` in it); whether the typed value is lost in Reactor's echo handling or in the instrument (`TextBox.Text` from code) is W13's question |
| **B3** | `Echo_CoercedWrites_ShowTheCoercedValue_AndReportNothing` [controls], [direct] | fail: entry `'abcdef'` where `'abc'` was expected (the other three coercions hold) | **M** ⟨W13⟩ | MAUI's Windows entry doesn't truncate a programmatic `Text` to `MaxLength` (`TextBoxExtensions.UpdateText` writes it whole; WinUI's `MaxLength` limits typing only); Reactor shows what MAUI shows, so the expectation is per platform (WE2) |
| **B4** | `Echo_InputTheAppRefuses_IsReportedOnce_AndRestored` [controls], [direct] | fail: the same five reports, the entry's **last** instead of first | **M/T** | the asynchronous `TextChanged` again: the entry's report arrives after the synchronous ones. Each input reported once and no restore reported both hold; the order is the platform's (WE1) |
| **B5** | `Window_ReplacingThePageWhileAStackNavigates_ShowsTheNewPage`; `Window_ReplacingThePageDuringRepeatedPushesAndPops_DoesNotCrash`; `Window_ReplacingTabsWhileTheirStackPushesAndPops_DoesNotCrash`; `NavigationHost_BackKeyDuringAPush_RunsTheGuardOnce`; `Dialogs_RequestedDuringANavigation_WaitForIt` | fail: "timed out waiting for the navigator to start", "at least 4 of 6 pushes still running at the swap, got 0", "the push is still running when the key arrives" | **T** ⟨W14⟩ | premises of an in-flight platform push: on Windows the navigator was never seen busy. No crash on any swap (Android's MAUI crash doesn't exist here). Whether a Windows push has an observable running window at all is W14 (WN1) |
| **B6** | `Shell_TabTap_IsReported_AndARefusalRestoresTheTab` | fail: `InvalidOperationException: Pending Navigations still processing` from `ShellSection.IStackNavigation.RequestNavigation` ← `ShellSectionHandler.SyncNavigationStack` ← `MapCurrentItem`, under the fixture's `ProposeSection` | **R/M** | MAUI's Windows Shell refuses a section change while that section's navigation is pending; a fast tab switch after Reactor's restore reaches it. Reactor's restore must not leave a section mid-navigation when the user (or Reactor) selects it next (WS1, ⟨pending⟩ a characterization row) |
| **B7** | `Shell_NavBarAndTabBarVisibility_UpdateLive` | fail: "the native navigation bar can be read" | **I** | `Platform.NavBarShown` has no Windows readback (MAUI's Windows Shell bar is a `MauiToolbar` in the `NavigationView` header) |
| **B8** | `Dialogs_ActionSheet_ReportsTheNativeButtonChosen`; `Dialogs_TwoQueued_AreNeverShownAtOnce` | fail: the dialog read as `[FlyoutPresenter]:` with no texts | **I** ⟨W15.1⟩ | the action sheet's flyout was found but `NativeDialogs`' text walk read nothing in it; W15.1 dumps its tree to fix the helper |
| **B9** | `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | fail: "native dialogs on screen at once: expected <1>, got <0>" (the answer itself passed) | **I** | the dialog sampler never counted the alert that `Answer` found and answered; the sampler's loop is the suspect (a WinRT call off the UI thread ends it silently) |
| **B66** | `Dialogs_AnAlertOutsideTheQueue_DoesNotHoldReactorsDialogsBack` | **the process crashed**: `0xC000027B` (a stowed exception) in `Microsoft.UI.Xaml.dll` (Windows App Runtime 2.7.0.0), Application Error and WER `APPCRASH` at 13:55:08Z | **M → R** (G-3) | a foreign `ContentDialog` is open, then Reactor's queue shows an alert: MAUI's `OnAlertRequested` is `async void` and awaits `ContentDialog.ShowAsync()`, which fails because WinUI allows one open `ContentDialog` per XAML root (⟨W15.3⟩ measures the exception with an awaited dialog of our own); the failure escapes `async void` and ends the process. On Apple and Android the queue rightly doesn't wait for a foreign alert; on Windows it must (WD1) |
| **B67–B373** | the rest of the default suite (items, visuals, audits, carousel, look, animation, bridges, accessibility, desktop, window observers) | ⟨pending⟩ (E7) | | |

**Triage so far** (fixtures 1–66): 49 pass, 16 fail, 1 crashes. By fixture: B2 R? (2, W13 decides), B3 M (2), B4 M/T
(2), B5 T (5), B6 R/M (1), B7–B9 I (4), B66 M → R (the crash, G-3). Nothing failed in the core mount, update, keyed
reorder, navigation host, Shell structure or the queue's own dialogs.

### 3.3 Characterization (W-rows, `WindowsCharacterization.cs`, on demand: `Characterize_Win`)

Built and compiled ⟨E8⟩; the run is ⟨pending⟩ (E7). Each row logs `#   Wn.k …` and asserts only that its instrument
works, with the positive control named.

| Row | What it measures | Positive control | Feeds |
|---|---|---|---|
| **W1** Environment | MAUI and WinUI versions in the process; session and its connect state; the input desktop; DPI and rasterization scale; whether the window is foreground; `UISettings.AnimationsEnabled` against MAUI's ticker `SystemEnabled`; `CompositionTarget.Rendering` frames in 500 ms (does a disconnected session render?) | the WinUI module is found | WA1, WI1, §7 |
| **W2** Input injection | `SetForegroundWindow`; `GetCursorPos`; `SendInput` absolute moves over a target (inserted count, last error, `PointerMoved` seen); focus then `SendInput` key A (text changed?); `InputInjector.TryCreate` and an injected move; UI Automation's `IValueProvider.SetValue` on the entry and MAUI's `Entry.Text` after it | the UIA value pattern is found | WI1–WI3, Q-1 |
| **W3** Window properties | MAUI `Title`, `X`, `Y`, `Width`, `Height`, minimum and maximum against `AppWindow` title, position, size and client size (pixels, scale); a minimum then `AppWindow.Resize` below it; a maximum then a resize above it; the presenter's `PreferredMinimum*`/`PreferredMaximum*`; clearing min and max; a platform resize and move (the user's path) and `SizeChanged` | MAUI's title read back from `AppWindow` | WW1–WW7 |
| **W4** Title bar | with no `TitleBar`, then MAUI's `TitleBar { Title, Subtitle, TrailingContent }`: `ExtendsContentIntoTitleBar` (window and `AppWindow`), the height option and height, the non-client regions (passthrough, caption); a title change; `TrailingContent` removed; `TitleBar = null` (does everything reset? is the old bar's handler disconnected?) | the title is found in the bar's tree | WT1–WT6 |
| **W5** A second window | `Application.OpenWindow(new ReactorWindow(…))`: window count, distinct HWND, shared dispatcher, the Reactor component's effect, `Created`/`Activated`/`Deactivated` order, its `AppWindow`; a re-render; `CloseWindow`: `Destroying`, the effect's cleanup, the count | the effect ran (for the cleanup check) | WM1–WM6 |
| **W6** Menu bar | MAUI's `MenuBarItems` with an accelerator: the WinUI `MenuBar` found (items, accelerators, enabling), an item invoked by UIA (`Clicked`); Reactor's `Page(…).MenuBar(…)`: the same, a rebuild, an invoke after it, menus removed | MAUI's own menu bar is found | WMB1–WMB5 |
| **W7** Context menus | MAUI's `FlyoutBase.ContextFlyout` → the platform view's `ContextFlyout`; `ShowAt`; an item invoked; Reactor's `.WithContextFlyout`; removed by a re-render | MAUI's own flyout is read back | WCX1 |
| **W8** Tooltips | MAUI's `ToolTipProperties.Text` → `ToolTipService.GetToolTip`; changed; `null`; Reactor's `.ToolTip`; removed by a re-render | MAUI's own tip is read back | WTT1 |
| **W9** Tab order | Reactor's `.TabIndex(3, 1, 2)` and `.IsTabStop(false)` → native `Control.TabIndex`/`IsTabStop`; keyboard focus on b, then `FocusManager.TryMoveFocus(Next)` ×4 (the real focus engine, no input); modifiers removed by a re-render | keyboard focus took | WK1 |
| **W10** Progress color | the default foreground (and whether it is a local value); `ProgressColor` red; `null` (back to the default?); Reactor's `ProgressColor` set and removed | the red is read back | WPB1 |
| **W11** Carousel | the platform tree (`ItemsView`? `ListViewBase`? `ScrollViewer`, snap points), the indicator's platform type; `ScrollTo(3, animated)`, `Position = 1`, a `ScrollViewer.ChangeView` (a platform scroll): `PositionChanged`/`CurrentItemChanged` order and timing, the centered item | an item text is found | WCar1–WCar3 |
| **W12** Animation | `FadeToAsync(0.2, 600)`: the native opacity sampled every 60 ms, completion; the native transform properties | the sampler ran | WA1–WA3 |
| **W13** Entry text | `MaxLength 3` with `Text "abcdef"` before load; `Entry.Text` after load; `TextBox.Text` from code: what each side holds and which events run during the setter and after | the text box's text is read | WE1–WE3, B2–B4 |
| **W14** Navigation timing | an animated push and pop on a MAUI `NavigationPage`: when `PushAsync` returns and completes, `Appearing`, `Loaded`, `Disappearing`, `CurrentPage` | the stack went back | WN1, B5 |
| **W15** Dialogs | the action sheet's popup tree (to fix B8's helper); closing its popup (does `DisplayActionSheetAsync` complete?); a second `ContentDialog.ShowAsync` while one is open, awaited by the fixture | the action sheet is found among the popups | WD1–WD4, B8, B66 |

The 4e characterizations that run in process were queued with them (`Characterize_Desk_I1` attachment, `I5` context
menu, `I6` menu bar, `I8` tooltip, `I9` keyboard navigation) to read their Windows rows beside Apple's and Android's.

### 3.4 Analyzers (A-rows, measured locally: compile-time, platform-independent)

A scratch library (outside the repo) referencing `src/Reactor.Maui` and `src/Reactor.Analyzers` as an analyzer, with
three MAUI components: a hook in an `if`, a hook in a `for` and an `async` effect, and a clean one.

| Row | Measure | Result |
|---|---|---|
| **A1** Hook rules on MAUI code | diagnostics | `REACTOR_HOOKS_001` on the `if` and on the `for`, `REACTOR_HOOKS_003` on the async effect; **none** on the clean component (negative control; the positive control is the same build's three). The rules key on `Microsoft.UI.Reactor.Core.Component`/`RenderContext`, which MAUI's components derive from (`HookRulesAnalyzer.cs` 329–371) |
| **A2** DSL analyzers | gating | the factory-shaped analyzers (`ControlledInputAnalyzer` `REACTOR_HOOKS_011`, `MissingWithKeyAnalyzer`, …) match `Microsoft.UI.Reactor.Factories` or core types by namespace (`ControlledInputAnalyzer.cs` 186–187, 235): **inert** on `Microsoft.UI.Reactor.Maui.Factories` — no false positives, and no coverage |
| **A3** Who runs them | the build graph | the MAUI package ships the analyzer (`analyzers/dotnet/cs`, `Reactor.Maui.csproj` 64–65), so a package consumer gets it; the repo's MAUI projects reference `Reactor.Maui` by project, and a `ReferenceOutputAssembly="false"` project reference without `OutputItemType="Analyzer"` doesn't flow, so **no in-repo MAUI project runs the analyzers** (the device tests, the sample, the benchmark) |

### 3.5 What the evidence establishes so far

1. **The renderer works on Windows** once it compiles: 49 of the first 65 fixtures pass on both registries, in a
   disconnected session, with no change to Reactor's engine. The failures cluster in four places: Windows' asynchronous
   text events (B2–B4), the absence of an observable in-flight push (B5), Shell's pending-navigation refusal (B6) and
   WinUI's single `ContentDialog` (B66).
2. **WinUI's single-dialog rule turns a design choice into a crash.** Apple's and Android's queue deliberately ignores
   foreign alerts; on Windows that path ends the process inside MAUI (B66). This is the one finding that needs a
   renderer rule before anything else ships on Windows (WD1).
3. **Windows was never compiled** (C1, C1b). The fix is mechanical; the gate that keeps it fixed is CI (WC2).
4. **An app can inject input into its own window on Windows** (unlike iOS and Android), so 4e's host drivers can become
   in-process drivers there — if the session has an input desktop; W2 decides what the box and CI can claim (Q-1).

## 4. 4g-1: the Windows baseline

### 4.1 Compilation (WC)

- **WC1. `global::System` inside `Microsoft.UI.Reactor.Maui…`.** Every namespace-qualified `System.…` in
  `src/Reactor.Maui` is written `global::System.…` (63 lines, 26 files ⟨C1⟩), including inside interpolation holes
  (parenthesized: `{(global::System.Runtime…)}`). A `using` alias where a file repeats one type. The 33 warnings the
  Windows build then shows (C1a) are fixed or individually justified, so the Release build (warnings as errors) passes.
  *Mutant:* any one reverted → the Windows build fails (CS0234), caught by WC2.
- **WC2. CI compiles Windows.** A `build-windows` job in `maui.yml` on `windows-latest` (workload `maui-windows`) builds
  `Reactor.Maui.slnx`'s projects for `net11.0-windows10.0.19041.0` in Release (warnings as errors, as the WinUI
  solution build). *Mutant:* WC1's revert fails this job. A Roslyn guard is not proposed: the compiler already is one,
  once something compiles the TFM.

### 4.2 The runner in CI (WR)

- **WR1. `run.ps1` is the Windows runner** (§2.2), on `windows-latest` in a `device-tests-windows` job (the WinUI
  selftests already open real windows there, `ci.yml` 132–313); the Dev Box is for characterization and manual rows.
- **WR2. Crash isolation is part of the gate's evidence**: a crash is a failure of the fixture that was running, never a
  missing report; `crashes 0` is a gate premise.
- **WR3. Host requests on Windows.** Theme (`REACTOR-LOOK-TOGGLE-SYSTEM`) and motion (`REACTOR-ANIM-MOTION`) are user
  settings the app process can't change for itself without side effects; the runner may answer them only behind an
  opt-in (`REACTOR_HOST_APPEARANCE`, `REACTOR_HOST_MOTION`) and must save and restore the user's value, as `run.sh` does.
  The accessibility dump is UI Automation's tree from outside the process (`winapp ui` or a UIA client), opt-in.
- **WR4. One report, both registries**: the default suite's `[controls]`/`[direct]` pairs run in the same process, as on
  the other platforms.

### 4.3 Dialogs (WD) ⟨B66, W15⟩

- **WD1. One dialog per XAML root.** On Windows, `IDialogPlatform.IsDialogShown(window)` is true while **any**
  `ContentDialog` is open among the window's XAML root's popups (`VisualTreeHelper.GetOpenPopupsForXamlRoot`), the
  queue's own or a foreign one; the queue's existing frame-scheduled re-check (`ScheduleFrame`) resumes it when the
  dialog has closed. An action-sheet flyout doesn't count unless W15 shows a `ContentDialog` can't open over it.
  *Mutant:* only the queue's own dialog holds (Apple's rule) → `Dialogs_AnAlertOutsideTheQueue` on Windows crashes
  (B66); the Windows version of that fixture asserts "held until the foreign dialog closes, then shown once, the
  process alive".
- **WD2. Identity by object.** The held state is the open `ContentDialog` instances, read each check, never a count or
  a title; a foreign dialog titled like the queue's is never taken for it (spec 903's rule, unchanged).
- **WD3. The race stays MAUI's.** A foreign dialog opened after the queue's check and before MAUI's `ShowAsync` still
  fails inside MAUI's `async void`; Reactor can't close that window without wrapping MAUI's private `AlertManager`
  (no). Documented, with the MAUI issue to file (§7.4), and minimized: the check runs in the same turn as the
  presentation.
- **WD4. Windows premises in the dialog fixtures.** "A foreign alert doesn't hold the queue back" becomes "does, on
  Windows"; `NativeDialogs`' action-sheet text walk and the sampler (B8, B9) are fixed before the dialog rows are read.

### 4.4 Entry text and echoes (WE) ⟨B2–B4, W13⟩

- **WE1. The platform's order.** Windows raises the entry's change after the synchronous controls' (B4); the fixtures
  compare reports per input, not their interleaving across controls, on every platform.
- **WE2. Coercion is per platform.** Reactor shows what MAUI's handler shows: MAUI's Windows entry keeps a programmatic
  text longer than `MaxLength` (B3, ⟨W13.1–W13.2⟩ to confirm); the coerced-writes fixture expects the platform's value
  and still asserts that nothing is reported.
- **WE3. The controlled entry on Windows** (B2) is decided by W13: if the typed value reaches `Entry.Text` after the
  asynchronous `TextChanged` and Reactor drops it, the echo arm for the entry on Windows is the **deferred** arm (an arm
  that survives until the next platform change, as WinUI's own RichEditBox and AutoSuggestBox use), with the mutant
  "synchronous arm" failing `Entry_ControlledValue`; if the instrument (setting `TextBox.Text` from code) never reaches
  MAUI, the instrument changes to UIA's value pattern (⟨W2.6⟩) and no renderer rule is needed.

### 4.5 Navigation, Shell (WN, WS) ⟨B5, B6, W14⟩

- **WN1. In-flight premises.** If W14 shows a Windows push completes within the turn that requested it (no observable
  running window), the five B5 fixtures skip their mid-flight phase on Windows with that reason, keep their end-state
  checks, and `WindowPageSetter`'s wait (an Android workaround) stays inert on Windows. If a window exists, the fixtures
  get a Windows way to land in it.
- **WS1. Shell's pending navigation.** A section change that MAUI's Windows `ShellSectionHandler` would refuse ("Pending
  Navigations still processing") is deferred by Reactor until the section is idle, the same way the navigator waits for
  a busy platform stack; a user's selection that MAUI itself throws on is MAUI's (documented). Step 0 characterizes
  which of Reactor's writes (the refusal's restore, the tab's stack sync) leave a section pending. *Mutant:* restore
  synchronously → `Shell_TabTap` throws on Windows.

### 4.6 Input in tests (WI) ⟨W2⟩

- **WI1. In-process drivers.** On Windows the app drives its own input: UI Automation patterns (`Invoke`, `Value`,
  `Toggle`, `ExpandCollapse`, `Scroll`) for what they express — the same path an assistive client uses, available
  without an input desktop — and `SendInput` to its own window for pointer, wheel and keys when the session has an
  input desktop. A measurement names which (spec 906 §1.4).
- **WI2. No claim from a disconnected session.** A fixture needing real input checks the input desktop and foreground
  first and skips with that reason otherwise; a `SendInput` that inserts events nobody receives is never a pass
  (positive control: the same fixture's pointer event counter sees an event XAML raised).
- **WI3. Pointer, pan, pinch, drag and drop on Windows** (4e-1's features) are gated on WI1's `SendInput` path in CI
  (`windows-latest` has an input desktop, like the WinUI E2E job's `winapp ui` input) and recorded on the Dev Box only
  when its session is active (Q-1). Pinch needs touch injection (`InjectSyntheticPointerInput` / `InputInjector`'s
  touch); if it isn't available unpackaged, pinch on Windows is PENDING-MANUAL.

### 4.7 The rest of 4g-1

- **WP1. The path transform reset on Windows** (spec 904 §4.13): `ResetDrawnTransform` gets the `WINDOWS` branch — the
  path's platform view `W2DGraphicsView { Drawable: ShapeDrawable }` → `drawable.UpdateRenderTransform(null)`,
  `view.Invalidate()`. *Mutant:* no branch → `Shapes_UpdateInPlace` ("clearing the transform draws the path
  untransformed") fails on Windows — **if** the fixture's pixel snapshot works on Windows (`Pixels.cs` has no Windows
  capture yet; `RenderTargetBitmap` of the view is the candidate, ⟨B: Shapes_UpdateInPlace pending⟩, and W1.7 tells
  whether a disconnected session renders at all).
- **WPB1. The progress bar's color** (spec 904 §4.15): if W10 shows `ProgressColor = null` leaves the color set,
  `ProgressColorClear` gains a Windows branch (clear the local `Foreground` so the theme brush returns); if it resets,
  Windows joins Apple in needing nothing, on that positive evidence. *Mutant:* the branch off → the color stays.
- **WA1–WA3. Animations on Windows** (spec 905 §3): Reactor's animations run on MAUI's Tweener, which is
  platform-neutral; what Windows needs is evidence: the animation fixtures pass (⟨B pending⟩), reduced motion follows
  MAUI's ticker (`SystemEnabled`, whose Windows source is `UISettings.AnimationsEnabled` ⟨W1.6⟩), and the presented
  value is readable (`UIElement.Opacity`, `Translation`, `Scale`, `Rotation`, ⟨W12⟩). Row 101's "Windows (4g)" leaves the
  unsupported list on that evidence, or the specific gaps replace it.
- **WCar. The carousel on Windows** stays on MAUI's `Position` fallback (spec 904 §5.13) in 4g-1; W11 records what a
  Windows port would read (the scroller, its manipulation state, the order of `PositionChanged` against the scroll).
  The port is 4g-3 if wanted now (§8).
- **WAN1. Analyzers on MAUI code** ⟨A1–A3⟩: the in-repo MAUI projects load the analyzer (`OutputItemType="Analyzer"` on
  the project reference, or the packaged path in the shipping gate's consumer, which already consumes the package); a
  test fixes A1's three diagnostics on a MAUI component (the scratch probe becomes a test in `Reactor.Analyzers`' test
  project with a MAUI-shaped `Component`). Extending the DSL analyzers to `Microsoft.UI.Reactor.Maui.Factories` is Q-4.
- **WH1. Hot reload with real edits on Windows**: `dotnet watch` on the sample app in the user's session (the runner's
  scheduled-task path), an edit to a component's render applied by the runner, and the app logging the re-render of
  every live root (`HotReload.cs`'s handler) and keeping state; the IDE path (Visual Studio) is PENDING-MANUAL.

## 5. 4g-2: the desktop window features

### 5.1 Window properties (WW) ⟨W3⟩

- **WW1. WinUI's names.** A MAUI-side `WindowSpec` record (in `Microsoft.UI.Reactor.Maui.Hosting`): `Title`, `Width`,
  `Height`, `MinWidth`, `MinHeight`, `MaxWidth`, `MaxHeight`, `ManualPosition`, with WinUI's meanings (DIPs; `null`
  is "not declared"). `ReactorWindow` takes one at construction and `Update(WindowSpec)` diffs it, as WinUI's
  (spec 054 G3).
- **WW2. Declared values are owned.** A declared value is written to MAUI's `Window` on change only; an undeclared one
  is **cleared** (`ClearValue`), so MAUI's default returns — W3.7 measures whether clearing a minimum or maximum frees
  the platform. *Mutant:* write the default value instead of clearing (MAUI keeps a local value); leave a removed
  minimum in place.
- **WW3. The user's resize and move are reported, never fought.** A platform change (W3.8) updates MAUI's
  `Window.Width`/`X`; Reactor reports it (`UseWindowSize`, existing) and doesn't write the declared size back unless
  the declaration changes. *Mutant:* re-assert the declared size on every render.
- **WW4. Minimum and maximum are the platform's.** Enforced by MAUI on Windows (W3.4–W3.6 measure how: the presenter's
  preferred sizes or `WM_GETMINMAXINFO`); Reactor writes MAUI's properties only.
- **WW5. DIPs.** Sizes are DIPs on every platform; positions are MAUI's (W3.3 measures what unit MAUI's `X`/`Y` are
  on Windows against `AppWindow.Position`'s pixels).
- **WW6. Other platforms.** Mac Catalyst honours size, minimum and maximum through MAUI; position is ignored there;
  iOS and Android ignore window properties (documented per property).
- **WW7. Equal renders write nothing** (the census rule).

### 5.2 The title bar (WT) ⟨W4⟩

- **WT1. Placement: a window portal.** `TitleBar(…)` may appear anywhere in a window's tree (WinUI's shape); its
  native (MAUI's `TitleBar`) is assigned to the hosting `Window.TitleBar`, not added to its parent. At most one live
  title bar per window: a second mount is ignored with one diagnostic (the first keeps the slot), by object identity.
- **WT2. Removal is a deferred cleanup of the exact instance.** Unmounting assigns `Window.TitleBar = null` only if the
  window's slot still holds the instance this element mounted (recorded at the add); a newer title bar is never
  cleared. W4.4 measures what MAUI restores (`ExtendsContentIntoTitleBar`, the non-client regions, the old bar's
  handler). *Mutant:* clear the slot unconditionally; clear by type.
- **WT3. Window change.** A title bar whose element moves to another window's tree (a re-parented subtree) is removed
  from the first window by WT2's rule before it is assigned to the second.
- **WT4. Properties** (`Subtitle`, `Icon`, `Content`, `LeftHeader` → `LeadingContent`, `RightHeader` →
  `TrailingContent`) are written on change; content slots are Reactor subtrees rendered as views (W4.2–W4.3 measure
  live updates and a removed slot).
- **WT5. Interactive content** stays interactive: MAUI computes the passthrough regions from the title bar's content
  (W4.1 reads them); Reactor adds none. *Mutant:* a button in `RightHeader` not in the passthrough rects.
- **WT6. WinUI-only properties** (`IsBackButtonVisible`, `OnBackRequested`, `IsPaneToggleButtonVisible`,
  `HeightOption`, `AutoRefreshDragRegions`, `PreferredTheme`) are not on the MAUI record: MAUI's `TitleBar` has none of
  them (Q-3).

### 5.3 Multi-window (WM) ⟨W5⟩

- **WM1. Opening.** `ReactorWindow.Open(WindowSpec, Element)` creates a `ReactorWindow` and calls
  `Application.Current.OpenWindow`; returns the window (the handle the app closes it with). Platforms without
  multi-window (iPhone, Android) throw `PlatformNotSupportedException` with a reason, as MAUI's own `OpenWindow`
  limitations.
- **WM2. One root per window**, its own `ReactorRoot`, scheduler and dialog queue (existing); contexts don't cross
  windows.
- **WM3. Closing unmounts** (existing `OnDestroying`): every effect cleanup of that window's tree runs, once
  (W5.4's oracle). *Mutant:* unmount on `Deactivated`; unmount twice.
- **WM4. Ownership epochs per window.** Everything bound to a window (menu-bar tokens, dialog presentations, the title
  bar slot, window hooks) is keyed by the window object and retired when it is destroyed; a callback arriving after
  runs nothing. *Mutant:* key by index in `Application.Windows`.
- **WM5. Thread-static state.** 4e-2's menu-bar tables are `[ThreadStatic]`; on Windows every MAUI window shares the UI
  thread (W5.1 measures it), so they must already be per window inside, which MB4 states; a test opens two windows with
  identical menus and proves a token from one never runs in the other.
- **WM6. Hooks.** `UseWindowSize` and `UseWindowLifecycle` read the hosting window (existing); a second window's hooks
  never observe the first.

### 5.4 The menu bar on Windows (WMB) ⟨W6⟩

4e-2's design already reaches Windows through MAUI: `ReactorMenuBarItem` is a MAUI `MenuFlyoutItem` whose `Clicked`
dispatches its token through `MenuBars.Dispatch`, verified against the live builds (MB4); on Windows MAUI's stock
`MenuFlyoutItemHandler` builds a WinUI `MenuFlyoutItem` and raises `Clicked` on the item object, so the item identity
**is** the token's object (`UseReactor()` registers Reactor's handler only on Apple).

- **WMB1. The host on Windows** is MAUI's own (no selector to add): `EnsureMenuBarHost` stays true on Windows; W6.3
  measures that Reactor's build appears as a WinUI `MenuBar`.
- **WMB2. Enabling** (spec 906 MB5): a disabled item maps to MAUI's `IsEnabled = false` on Windows (W6 reads the WinUI
  item's `IsEnabled`); *mutant:* `Disabled` without `IsEnabled` → the item invokes.
- **WMB3. Accelerators** reach the WinUI item (W6.1 reads `KeyboardAccelerators`); one firing per key press is WI1's
  `SendInput` test in CI.
- **WMB4. Replacement and retirement** as MB4 and MB6: a retired build's WinUI item, if WinUI still invokes it (an open
  menu during a rebuild), runs nothing. *Mutant:* look up by position.
- **WMB5. Pages and Shell**: the bar follows the current page (MAUI's), as on Mac Catalyst (MB9).

### 5.5 Context menus, tooltips, accelerators and Tab order on Windows (WCX, WTT, WK)

- **WCX1.** MAUI's `FlyoutBase.ContextFlyout` becomes the platform view's WinUI `ContextFlyout` (W7.1); Reactor's
  context flyout on Windows is the generic path (no Apple interaction, no Android popup): its items are Reactor's own
  `MenuFlyoutItem`s bound to the captured record (spec 906 K-4), retired with the declaration (W7.6: is the native
  `ContextFlyout` cleared?).
- **WTT1.** Tooltips through MAUI's `ToolTipProperties` reach `ToolTipService` (W8); spec 906 TT1's "unset, not empty"
  rule is checked on Windows by reading the native tip after `null` (W8.3, W8.5).
- **WK1. Tab order on Windows is native.** WinUI orders Tab by `TabIndex` and honours `IsTabStop`; MAUI maps both
  (W9.1). Reactor's port does nothing on Windows (no KA/KO machinery), on positive evidence: W9.2's traversal follows
  the declared order through the real focus engine. Removal clears to the platform default (W9.3). *Mutant:* KO's link
  writing enabled on Windows (a port that isn't the base one) → `TabOrder_Windows` sees an order that isn't WinUI's.

## 6. Follow-ups carried into 4g-1

### 6.1 WinUI's `PanGesture` documentation

Spec 906 R2 established that WinUI's reconciler gives `PanGesture.Velocity` in DIP per **millisecond** and that the
`Began` callback's `Delta` is the latest increment, not zero; `src/Reactor/Input/Gestures.cs` 9–19 still says "per
second" and "zero on Began". The fix is the doc comment only (no API or behaviour change, so the API index is
unchanged), and the guide pages generated from it are recompiled on Windows (`dotnet run --project
tools/Reactor.DocPipeline -- compile`, topic only, unrelated churn reverted). Owned by 4g-1 because it needs the Windows
docs build.

### 6.2 Reduce Motion on the macOS CI runner

The runner image turns Reduce Motion on, `defaults write com.apple.universalaccess reduceMotion -bool false`
(`maui.yml` 177–186) doesn't change what UIKit reports at run time, and the animation fixtures skip on the Mac Catalyst
job (4d-2 report). Proposed:

1. **A test-host ticker override, opt-in per fixture.** The device-test app registers a decorating `ITicker` (MAUI's
   public service) whose `SystemEnabled` is forced on **only** while a fixture that doesn't test reduced motion runs
   with `REACTOR_FORCE_MOTION=1`; Reactor's code is unchanged (it reads the manager's ticker, which is the decorator).
   The reduced-motion fixtures keep the real value. *Mutant:* the override left on during `Animation_ReducedMotion` —
   that fixture fails (it expects the system's value) when the runner says Reduce Motion is on.
2. Before that, one cheap attempt in `maui.yml`: the accessibility domain UIKit reads (`com.apple.Accessibility
   ReduceMotionEnabled`, the key the iOS simulator path writes) plus its notification, with a positive control that
   logs what the app reads; if UIKit still reports on, option 1.

Either way the job logs the effective value and the number of fixtures that skipped for it.

## 7. Tests, gates and performance

### 7.1 Tests, with the mutant each must catch

**Headless** (`tests/Reactor.Maui.Tests`, through ports; every zero or no-match oracle with a positive control):

| Test | Oracle | Mutants |
|---|---|---|
| WD1 queue on Windows | a port reporting a foreign open dialog holds the queue; its closing resumes it at the next frame check; the queue's own dialog holds (positive control) | Apple's "own only" rule on Windows; resume on a timer |
| WT1–WT3 portal | one live title bar per window by identity; a second mount ignored with one diagnostic; unmount clears only its own instance (a newer one survives); a move between windows clears the first | clear unconditionally; last mount wins silently; clear by type |
| WW1–WW3, WW7 | declared → written once; undeclared → cleared (not written as a default); a platform change reported, not re-asserted; equal render writes nothing (positive control: a changed title writes) | write defaults; re-assert on render; write every render |
| WM3–WM5 | close unmounts once; a token, a dialog and a title-bar slot of a destroyed window run nothing; two windows' tokens never cross | unmount twice; key by index |
| WMB2 | a disabled record's item has `IsEnabled = false` (positive control: an enabled one true) | the Apple-only `Disabled` |
| WAN1 | the three diagnostics on a MAUI-shaped component; none on the clean one | (the analyzer's own tests) |

**Device** (`run.ps1`; both registries where a registry matters; WI1's drivers, the driver named in each check; no
assertion retries):

| Fixture | Oracle | Mutants |
|---|---|---|
| `Dialogs_AForeignDialog_HoldsTheQueue_Windows` | a foreign `ContentDialog` open, a Reactor alert requested: no second dialog while the first is open, the alert shown once after it closes, the process alive, both answers delivered | WD1's mutant (crash) |
| `Shapes_UpdateInPlace` (Windows pixels) | as on the other platforms, with a Windows snapshot | WP1's mutant |
| `ProgressColor_Clears_Windows` | the native foreground after `null` equals a fresh bar's (positive control: red read back) | WPB1's mutant |
| `Window_Spec_Windows` | each declared property read back on `AppWindow`; an undeclared minimum frees a resize; a platform resize reported once and not undone | WW2, WW3 mutants |
| `TitleBar_Portal_Windows` | the bar in `Window.TitleBar`, its texts, passthrough rects include the trailing button; removal restores W4.0's state | WT2, WT5 mutants |
| `Windows_Second_ReactorWindow` | the second window renders, its effects run and clean up exactly once at close, the first window untouched | WM3, WM4 mutants |
| `MenuBar_Windows` | Reactor's menus as WinUI's `MenuBar`; UIA invoke runs the captured record; a retired build's item runs nothing; a disabled item doesn't invoke; an accelerator key (`SendInput`, CI) fires once | WMB2, WMB4 mutants |
| `TabOrder_Windows` | traversal through `FocusManager.TryMoveFocus` follows the declared order; removal restores the default | WK1's mutant |
| the 4e-1 interaction fixtures with `SendInput` | pointer, pan (velocity and delta per R2), drag and drop | 4e-1's mutants |

### 7.2 Gate premises

1. **Compilation:** `build-windows` green (WC2); WC1's mutant fails it.
2. **The baseline:** the full default suite on `windows-latest` with `crashes 0`; every failure of §3.2 closed as fixed
   (R), designed (M), given a Windows premise (T, the reason in the skip) or fixed in the instrument (I); the skip
   inventory listed in the gate report with reasons; **both registries**.
3. **Apple and Android unchanged:** the existing jobs green; the runner's new variables inert there.
4. **Dialogs:** WD1's device fixture with its mutant crashing.
5. **Analyzers:** WAN1's test; the device tests built with the analyzer and warning-clean.
6. **Hot reload:** WH1 on the Dev Box (active session) or the CI runner; the IDE path PENDING-MANUAL.
7. **4g-2:** every §7.1 fixture with its mutant failing; manual rows (a real mouse drag of the window, the title bar's
   drag region by hand, a pinch on a touch screen) PENDING-MANUAL with a checklist.
8. **WinUI unchanged** except `Gestures.cs`'s doc comment; the API index byte-identical.

### 7.3 Performance on Windows

There is no Windows MAUI baseline yet, so 4g's first job is to create one, then gate against it:

- **The benchmark on Windows.** `tests/Reactor.Maui.Benchmark` already targets `net11.0-windows10.0.19041.0`; a
  `run.ps1` beside its `run.sh` (same launch and capture as §2.2) runs the existing modes (the mount/update stress, `anim`,
  the look benches) on `windows-latest` and on the Dev Box.
- **Noise first.** Five A/A pairs on the same build establish the per-metric spread on each machine; a regression gate
  uses the measured spread, not a guessed tolerance.
- **The 4g baseline is 4e-2's head with WC1 applied** (the smallest change that compiles); every 4g PR compares
  against it interleaved (A, B, A, B, 5 pairs, median), as spec 906 §7.7.
- **Feature paths:** menu-bar replacement on Windows (spec 906 §7.7's shape and comparator, plain MAUI built by hand),
  the title-bar portal's write count per render, a second window's open-to-first-render time (reported, not gated).
- **The disconnected session is not a perf machine**: frames may not render there (W1.7); perf numbers come from an
  active session (CI or an RDP-connected Dev Box), with the session state logged in the result.

## 8. Proposed split

| Sub-phase | Contents | Depends on |
|---|---|---|
| **4g-1 Windows baseline** | WC1–WC2, WR1–WR4 (the runner, CI build and device jobs), the test-platform Windows readbacks and drivers (WI1–WI2), every §3.2 triage item (WD, WE, WN, WS), WP1, WPB1, WA (animations on Windows), WAN1 (analyzers), WH1 (hot reload), §6.1 (the `PanGesture` doc), §6.2 (Reduce Motion), the Windows perf baseline (§7.3) | nothing |
| **4g-2 desktop window features** | WW (window properties), WT (title bar), WM (multi-window), WMB (menu bar on Windows), WCX/WTT/WK on Windows, the 4e-1 interaction features on Windows through `SendInput` (WI3) | 4g-1 (a green Windows baseline) |
| **4g-3 carousel port** (optional) | the Windows carousel port (spec 904 §5.4) from W11's rows | 4g-1 |

4g-1 is mostly evidence and small fixes; its one design rule with crash consequences (WD1) ships first in it. 4g-2 adds
public API (`WindowSpec`, `TitleBar`, `ReactorWindow.Open`) and so gets the API review.

## 9. Decisions, questions and the record

### 9.1 As built in this revision (test code and runner only)

| Commit | What |
|---|---|
| `100f089e` | `run.ps1`; the runner's streamed TAP file; Windows branches for `NativeDialogs` and `CarouselPlatform`; span taps and the prompt's typing skip on Windows |
| `1b3258e6` | `Platform.cs` Windows readbacks; `run.ps1`'s exit code |
| `fce1432e` | crash isolation (`REACTOR_DEVICE_TEST_FROM`, `REACTOR_DEVICE_TEST_CURRENT_FILE`, segments) |
| `e10b2fda`, `169015b6` | `WindowsCharacterization.cs` (W1–W15), `WinNative` |

Box-only (never committed): the `global::System` shim (C1), the feed-proxy `nuget.config` (E2), `TEMP` (E3).

### 9.2 Decisions (proposed, with evidence)

- **G-1** (C1, C1b): `global::System` and a Windows CI build. Alternative: rename Reactor's MAUI namespaces out of
  `Microsoft.UI.*` — rejected: public API churn for a compile-time trap the compiler already reports.
- **G-2** (E4–E7): CI on `windows-latest` for the gate; the Dev Box for characterization. The Dev Box can't be a gate:
  its queue is shared and can stall behind another task (E7), its session is disconnected (E4), and nuget.org is
  blocked there (E2).
- **G-3** (B66): WD1. Alternatives: catch MAUI's failure (impossible from outside an `async void` without process-wide
  handlers, which would swallow the app's own crashes); present Reactor's own `ContentDialog` instead of MAUI's alert
  (diverges from MAUI's look and from the other platforms' path; a later option if MAUI's race (WD3) matters).
- **G-4**: §8.
- **G-5**: WT1's portal keeps WinUI's placement. Alternative: a window-level property (`WindowSpec.TitleBar`) —
  simpler, but WinUI code that renders `TitleBar(...)` inside its tree wouldn't port.
- **G-6**: WW1–WW3.
- **G-7**: WI1–WI3.

### 9.3 Open questions

- **Q-1. Input on the Dev Box.** The user's session is disconnected (E4); W2 ⟨pending⟩ will show whether `SendInput`
  reaches it (expected: no input desktop). Options: (a) the user connects once by RDP while a characterization runs;
  (b) the session is moved to the console (`tscon`) by a SYSTEM task — it works for CI agents but unlocks the user's
  desktop without credentials, so it needs the user's consent; (c) input rows come from CI only. Recommended: (c) for
  gates, (a) for the 4g-2 manual rows.
- **Q-2. The task queue.** Another agent's `runAs: User` task (`38bce47f`) waits for an active session and blocks every
  later task on the box (E7). The orchestrator decides whether to resolve it (an RDP connection lets it start) so the
  queued baseline and characterization runs complete.
- **Q-3. WinUI-only title-bar properties** (WT6): leave them off the MAUI record (recommended), or accept them as inert
  with a diagnostic so WinUI code compiles unchanged.
- **Q-4. DSL analyzers on MAUI's factories** (A2): extend the factory-shaped analyzers to
  `Microsoft.UI.Reactor.Maui.Factories` in 4g-1, or leave them WinUI-only (recommended for 4g: hook rules are the row;
  the DSL ones are a separate audit).
- **Q-5. The carousel's Windows port** now (4g-3) or later.
- **Q-6. `ReactorWindow.Open` vs a MAUI `ReactorApp`** (WM1): a static on `ReactorWindow` (recommended: MAUI apps own
  their `Application`) or a MAUI-side `ReactorApp.OpenWindow` for name parity.

### 9.4 Upstream (MAUI) issues to file later (not filed)

- `AlertManager.Windows.OnAlertRequested`/`OnPromptRequested` are `async void` around `ContentDialog.ShowAsync`: a
  second open `ContentDialog` (any source) crashes the process (B66).
- `ShellSectionHandler` (Windows) throws "Pending Navigations still processing" from a section change during a pending
  navigation (B6), to be confirmed with a plain-MAUI repro.
- The Windows entry doesn't apply `MaxLength` to a programmatic `Text` (B3), if W13 confirms and MAUI's other platforms
  do.

## 10. Out of scope

Packaged (MSIX) MAUI apps on Windows (the device tests are unpackaged; a packaged run is a later tier, as the WinUI
selftests' packaged tier); WinUI-only window features (backdrop, presenter kinds, taskbar, tray, docking, embedding);
the XAML Islands and WinUI-in-MAUI interop (spec 907); a Windows pixel baseline for the look fixtures beyond what WP1
needs.
