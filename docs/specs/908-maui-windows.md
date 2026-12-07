# Spec 908: Reactor's MAUI renderer on Windows (phase 4g)

Phase 4g closes the gap spec 902 leaves for Windows: the MAUI renderer has been built and gated on Mac Catalyst, iOS,
iPadOS and Android only, and its WinUI-backed MAUI target has never been compiled, let alone run. 4g verifies it, fixes
what Windows breaks, and adds the desktop window features spec 902 assigns to it: the title bar, window properties,
a second window, and the menu bar on Windows. It stacks on 4e-2's gated head (`861ebb59`).

**Status: revision 0, characterization and design for review by two model families.** One product change has
landed, because it is a plain bug: G-1, the Windows compile fix (`49cd9c11`). Everything else here is test code, CI and
design (§9.1). **All Windows evidence comes from GitHub Actions `windows-latest`** (`.github/workflows/maui-windows.yml`,
an interactive desktop with an input desktop, ⟨E9⟩). The Dev Box is **parked** until a user signs in once (⟨E7⟩): its
queue is blocked behind a `runAs: User` task, its earlier queued runs persist, and it isn't used for any row below.

**How claims are marked.** A claim about Windows behaviour cites its row: **⟨En⟩** environment, **⟨Cn⟩** compilation,
**⟨Bn⟩** the baseline run, **⟨Wn⟩** characterization, **⟨An⟩** analyzers. Code is cited at Reactor `861ebb59` and MAUI
11.0.0 (`dotnet/maui` paths).

| Decision | Topic | Where |
|---|---|---|
| G-1 (**landed**, `49cd9c11`) | Fix the Windows compile break by qualifying `System` (`global::`) and the 33 `CsWinRT1032` warnings, and make CI build the Windows TFM in Release so neither can return | §4.1 WC1–WC2 |
| G-2 (decided) | Windows evidence and gates on GitHub's `windows-latest` with `run.ps1` (`maui-windows.yml`); the Dev Box is parked | §4.2 WR1–WR5 |
| G-3 | On Windows the dialog queue holds while **any** `ContentDialog` is open in the window's XAML root, the queue's own or not: WinUI allows one, and MAUI's `DisplayAlert` then crashes the process | §4.3 WD1–WD4 |
| G-4 (decided) | Split 4g in three: 4g-1 Windows baseline, 4g-2 desktop window features, 4g-3 the carousel's Windows port | §8 |
| G-5 | `TitleBar(...)` keeps WinUI's name and its placement anywhere in the tree; it mounts into the window's `TitleBar` slot through a window portal | §5.2 WT1–WT6 |
| G-6 | Window properties take WinUI's `WindowSpec` names on a MAUI-side record; declared values are owned, cleared to MAUI's defaults when undeclared, and the user's moves and resizes are reported, never fought | §5.1 WW1–WW7 |
| G-7 (decided) | Input in Windows tests from CI: `SendInput`/`InputInjector` into the app's own window (both work there, ⟨W2⟩), UI Automation in process where a pattern exists; never `tscon` | §4.6 WI1–WI3 |
| G-8 | Reactor's context flyout and keyboard order are **inert on Windows today** ⟨W7, W9⟩: 4g-2 gives them Windows ports on WinUI's native `ContextFlyout`, `TabIndex` and `IsTabStop` | §5.5 WCX1–WCX3, WK1–WK3 |
| G-9 | The progress bar's color clear gets its Windows branch: MAUI's Windows handler leaves a cleared color drawn, and so does Reactor today ⟨W10⟩ | §4.7 WPB1 |

## 1. The phase

### 1.1 Scope

From spec 902 (rows 64, 87, 88, 101, 121, 138, 139, 140; plan item 7) and the earlier phases' follow-ups:

| Item | Spec 902 row | WinUI counterpart | Sub-phase |
|---|---|---|---|
| Windows (WinUI-backed MAUI): the renderer compiles, the device suite runs, both registries | 140 ⬜ | — | 4g-1 |
| The path transform reset's `WINDOWS` branch (spec 904 §4.13) | 140 | — | 4g-1 |
| Whether MAUI's Windows progress bar clears a color (spec 904 §4.15) | 140 | — | 4g-1 |
| The carousel's Windows port (spec 904 §5.4); until then MAUI's `Position` fallback | 56, 140 | — | 4g-3 (decided: after 4g-2) |
| Animations on Windows (spec 905 §3) | 101 "Windows (4g)" | spec 014 | 4g-1 |
| Analyzers (hook rules) on MAUI code: the package's analyzers load in MAUI projects, with a positive test | 139 ⬜ | `src/Reactor.Analyzers` | 4g-1 (the DSL analyzers on MAUI's factories: phase 9's audit) |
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
| Title bar | `TitleBar(string title)` → `TitleBarElement { Subtitle, Content, LeftHeader, RightHeader, IsBackButtonVisible, OnBackRequested, IsPaneToggleButtonVisible, HeightOption, AutoRefreshDragRegions, … }`, an element anywhere in the window's tree; Reactor calls `SetTitleBar` on it | `TitleBar(string title)` → a MAUI `TitleBarElement { Subtitle, Content, LeftHeader, RightHeader, Icon }`, anywhere in the tree, mounted into `Window.TitleBar` (WT1) | MAUI's `TitleBar` is a window property (`Window.TitleBar`), with `LeadingContent`, `Content`, `TrailingContent`; WinUI's back button, pane toggle, height option, drag-region refresh and theme are **not on the MAUI record** (decided, WT6), a gap documented here and in the README |
| Window properties | `WindowSpec { Title, Width, Height, MinWidth, MinHeight, MaxWidth, MaxHeight, StartPosition, ManualPosition, … }` (immutable, diffed on update) | a MAUI `WindowSpec` record with the subset MAUI's `Window` carries, the same property names (WW1) | MAUI's `Window` has no presenter, backdrop, taskbar, level or embedding; WinUI's record lives in the WinUI assembly |
| Opening a window | `ReactorApp.OpenWindow(WindowSpec, Func<Component>)` and `(WindowSpec, Func<RenderContext, Element>)` (`ReactorApp.cs` 758, 776); `ReactorApp.Windows`; `ReactorWindow.Update(WindowSpec)`, `Close()`, `Activate()` (`ReactorWindow.cs` 2805–2900) | **the same names** on a MAUI-side `ReactorApp` (decided, WM1) over MAUI's `Application.OpenWindow`; MAUI's gated `new ReactorWindow(Element)` stays as it is | — |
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
| **E7** The queue | tasks queued after 13:57Z | **blocked** behind a `runAs: User` probe waiting for an active RDP session; the API has no cancel and a restart didn't clear it. **The Dev Box is stopped and parked until a user signs in once**; its queued runs (`301f9816`, `1d6c2659`) persist and will run then. Nothing below depends on them |
| **E9** GitHub Actions `windows-latest` | the device job's first step, and W1 | the job runs as `runneradmin` in **session 2, Active**, with `explorer.exe` and a 1024×768 display; the input desktop is open, the app's window is the foreground window, 96 DPI (rasterization scale 1), XAML renders (31 frames in 500 ms). `run.ps1` launches the app directly (session ≠ 0). nuget.org works |
| **E10** Animation effects on the runner | `SPI_GETCLIENTAREAANIMATION` and W1.6 | **off** on the hosted image, so `UISettings.AnimationsEnabled` is false and MAUI's ticker reports `SystemEnabled` false: every tween lands at once (W12: `FadeToAsync` done in 7 ms, no samples). The workflow turns them on (`SPI_SETCLIENTAREAANIMATION`); after it both read true (W1.6) and a 600 ms fade samples 10 interpolated values (W12). Positive control both ways |
| **E11** Suite duration | runs 1 and 3 | run 1: 111 of 373 fixtures in 2583 s, ~35 min of it one hung fixture (B112). Run 3, with hang isolation (420 s without a new fixture ends the app): all 373 in 36 minutes, 3 crashes and 1 hang isolated. The device job has 80 minutes |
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
| host requests (`REACTOR-KEY-BACK`, `-TAP`, `-HOLD`, `-KEY`, `-KEYCOMBO`, `-DND`, `-MOUSE`, `-SEQ`, `-GESTURE`, `-LOOK-TOGGLE-SYSTEM`, `-ANIM-MOTION`, `-A11Y-DUMP`, `-BRING-TO-FRONT`) | **not answered**: on Windows the app injects input into its own window, in process (`SendInput` and `InputInjector` both work on the runner ⟨W2⟩), so the drivers move into the app (WI1); motion is the workflow's step (E10); theme and the UIA tree dump are WR3 |
| one process per run, the app's own fixture timeouts | **hang isolation** as well: a blocked UI thread stops the app's own timeouts too, so `run.ps1` ends the app when no new fixture starts for `-StallSeconds` (420) and reports a hang against the running fixture, then resumes, as for a crash |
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
  maximum length): each names spec 908 WI1, the driver 4g-1 adds (SendInput works on the CI runner, W2).

## 3. What Windows shows

### 3.1 Compilation (C-rows)

| Row | Measure | Result | Triage |
|---|---|---|---|
| **C1** `src/Reactor.Maui` for `net11.0-windows10.0.19041.0` | `dotnet build` on the box | **20 compiler errors** (the fix touches 63 lines in 26 files): inside `namespace Microsoft.UI.Reactor.Maui…`, a qualified `System.Runtime…`, `System.Collections…`, `System.ComponentModel…` binds to the Windows App SDK's `Microsoft.UI.System` namespace (CS0234, then CS0538/CS0738 on explicit `IEnumerable` implementations, and CS0103 where an interpolation hole held `System.Runtime.CompilerServices.RuntimeHelpers`). The same trap the repo's instructions note for the WinUI tests. With every such reference qualified `global::System` (63 lines; box-only, not committed) it builds with 0 errors | **renderer bug, fixed** (`49cd9c11`) |
| **C1a** Warnings once it compiles | Debug build | **33 warnings**, among them `CsWinRT1032` (a collection expression targeting `IReadOnlyList<Page>`, not AOT-safe under WinRT, `ShellSectionNavigator.cs` 689). The repo's Release builds treat warnings as errors (`Directory.Build.props` 72), so a Release Windows build fails until they are fixed or justified. All 33 are `CsWinRT1032` (collection expressions targeting a read-only interface, at 33 sites in 15 files) | **renderer bug, fixed** (`49cd9c11`: each targets an explicit array, the fix the analyzer names; 0 warnings after, 33 before) |
| **C1b** Why nobody saw it | `.github/workflows/maui.yml` | every MAUI job runs on `xcode-27` (macOS); the Windows TFM is added only `IsOSPlatform('windows')`, so **no CI job compiles it** | **process gap** (WC2) |
| **C2** the device-test project | build after C1 | 58 errors in 6 files (`CarouselCharacterization.cs`, `CarouselFixtures.cs`, `DialogFixtures.cs`, `ShellAuditFixtures.cs`, `ItemsPlatformInput.cs` and the `CarouselPlatform` partial): helpers that exist only under `IOS`/`ANDROID` | **test assumes Apple/Android** (fixed, §2.3) |
| **C2a** the test apps in Release | `maui-windows.yml`'s build | Windows-only warnings as errors in the device tests (a field used only under the Apple branches, an unused constant, an empty switch, unreachable code after a skip), ~90 `CsWinRT1032` in the device tests and 9 in the sample and benchmark | **test code**, fixed (`733cd3ca`, `ba9af8e5`: the device tests turn `CsWinRT1032` off with their AOT analysis, `ReactorSkipAotAnalysis`; the sample and benchmark are fixed at the source) |
| **C2b** CI | `maui-windows.yml` at `ba9af8e5` | the five MAUI projects build for Windows in Release with **0 warnings, 0 errors**; `Reactor.Maui.Tests` (2298) and `Reactor.Maui.Engine.Tests` (80) pass on Windows | — |
| **C3** the shadow-layout library | MakePri as SYSTEM | E3 | environment (Dev Box only) |

### 3.2 The baseline (B-rows)

`run.ps1` with the default suite on `windows-latest` (both registries: each core fixture runs `[controls]` and
`[direct]`), 373 fixtures. **Run 1** (`47852908082`, at `c6394cbb`, animation effects off) reached fixture 111, then
fixture 112 hung the UI thread until the limit. **Run 3** (`47863525810`, at `3e273a91`, animation effects on, crash
and hang isolation) ran all 373 in 36 minutes: **124 pass, 82 skip, 167 fail, of which 3 crashes and 1 hang**. Rows
B1–B112 hold for both runs except B30 and B65 (intermittent, below). Triage classes: **R** a Windows renderer bug, **M** MAUI-on-Windows behaviour
Reactor must design for, **T** a test that assumes Apple or Android (fixed in the test, or a Windows premise), **I** a
missing Windows readback or driver in the test platform (fix first, then read the row).

| Row | Fixture(s) | Result | Class | Reading |
|---|---|---|---|---|
| **B1** | 1–65 not listed below (`Counter_*`, `Grid_*`, `Keyed_*`, `Label_*` on both registries; `Echo_ProgrammaticWrites_*`, `Echo_InputAfterUnmount_*`; `Page_Disappearing_*`; `Theme_*`; `Removal_*`; `NavigationHost_*` (9 of 10); `Shell_*` (13 of 16); `Dialogs_OneButtonAlert`, `TwoButtonAlert`, `Prompt`, `Declarative`, `OnAModalOpenedAfterAnEarlierDialog`) | **49 pass**, the same on the Dev Box and on CI | — | the renderer mounts, updates, keys, navigates, runs Shell and the queue's own dialogs on WinUI-backed MAUI |
| **B2** | `Entry_ControlledValue_IsCorrectedOnThePlatform` [controls], [direct] | fail: "timed out after 5000 ms waiting for the state to take the corrected value" | **R?** | W13.3 shows the instrument's path works: `TextBox.Text` reaches MAUI's `Entry.Text` (asynchronously, through `MauiPasswordTextBox.Password`, `TextChanged` raised twice). So the typed value reaches MAUI and Reactor doesn't take it into state: the controlled entry's echo handling on Windows is the suspect (WE3, step 0 of 4g-1) |
| **B3** | `Echo_CoercedWrites_ShowTheCoercedValue_AndReportNothing` [controls], [direct] | fail: entry `'abcdef'` where `'abc'` was expected (three other coercions hold) | **M** | W13.1–W13.2: MAUI's Windows entry applies `MaxLength` to a text **changed after load** (`'xyz123'` → `'xyz'`, through a second `TextChanged`) but not to a text set **before load** (`'abcdef'` kept). The fixture declares its text at mount: Windows shows what MAUI's handler shows (WE2) |
| **B4** | `Echo_InputTheAppRefuses_IsReportedOnce_AndRestored` [controls], [direct] | fail: the same five reports, the entry's **last** | **M/T** | the entry's change is asynchronous on Windows (W13.3); each input is still reported once and no restore is (WE1) |
| **B5** | `Window_ReplacingThePageWhileAStackNavigates_*`, `…DuringRepeatedPushesAndPops_*`, `…TabsWhileTheirStackPushesAndPops_*`; `NavigationHost_BackKeyDuringAPush_*`; `Dialogs_RequestedDuringANavigation_*` | fail: "the navigator to start", "at least 4 of 6 pushes still running at the swap, got 0", "the push is still running when the key arrives" | **T** | W14: an animated push or pop completes 3–4 ms after `PushAsync` returns (13 ms in all); no fixture can land in it reliably, and no swap crashed. These fixtures' mid-flight phases get a Windows premise (WN1) |
| **B6** | `Shell_TabTap_IsReported_AndARefusalRestoresTheTab` | fail: `InvalidOperationException: Pending Navigations still processing` from `ShellSection.IStackNavigation.RequestNavigation` ← `ShellSectionHandler.SyncNavigationStack` ← `MapCurrentItem`, under the fixture's `ProposeSection` | **R/M** | MAUI's Windows Shell refuses a section change while that section's navigation is pending; a tab switch right after Reactor's restore reaches it (WS1; a characterization row is 4g-1's step 0) |
| **B7** | `Shell_NavBarAndTabBarVisibility_UpdateLive` | fail: "the native navigation bar can be read" | **I** | `Platform.NavBarShown` has no Windows readback |
| **B8** | `Dialogs_ActionSheet_*`; `Dialogs_TwoQueued_*` | fail: the dialog read as `[FlyoutPresenter]:` with no texts | **I** | W15.1: the action sheet is `ActionSheetContent` in the flyout (title `TextBlock 'Share'`, the options in a `ListView`, a `Cancel` button); the helper's walk is fixed from that tree |
| **B9** | `Dialogs_RequestedFromABackgroundThread_IsShownOnce` | **intermittent**: passed in run 1, failed in run 3 and on the Dev Box ("native dialogs on screen at once: expected <1>, got <0>"; the answer itself passed) | **I** | the dialog sampler (an 8 ms poll) misses a short-lived alert; the sampler moves to the popup's `Opened` event |
| **B30** | `NavigationHost_PlatformBackTheGuardRefuses_PushesThePageBack` | **intermittent**: passed in run 1, failed in run 3 ("timed out after 10000 ms waiting for the page pushed back (home,detail)") | **R?** | the refused platform back's re-push didn't land once in two runs; with Windows' 3–4 ms navigations (W14) a race in the navigator's restore is the suspect; step 0 repeats it (a loop of 20) before deciding |
| **B66** | `Dialogs_AnAlertOutsideTheQueue_DoesNotHoldReactorsDialogsBack` | **the process crashed**: `0xC000027B` (a stowed exception) in `Microsoft.UI.Xaml.dll`, on the Dev Box (WinAppRuntime 2.7) and on CI (self-contained WinUI 3.2.3) alike; `run.ps1` reported it and resumed | **M → R** (G-3) | a foreign `ContentDialog` is open when Reactor's queue shows an alert; MAUI's `OnAlertRequested` is `async void` around `ContentDialog.ShowAsync()`, and a second open `ContentDialog` throws (W15.3: `COMException: An async operation was not properly started`), which escapes `async void` and ends the process. On Apple and Android the queue rightly ignores a foreign alert; on Windows it must wait (WD1) |
| **B67–B70** | `Dialogs_AnAnswerArrivingBeforeTheAlertHasGone_*`, `…TheQueuesOwnAlert_…`, `…AnAlertOnClosedOpens_…`, `…AForeignAlertTitledTheSame_…` | skip: "Android's barrier is the posted turn" | **T** | the `#else` branch is Android's wording; on Windows the queue's barrier is WD1's, and these rows are rewritten for it |
| **B71–B76** | `SystemBack_*` | skip: "iOS and Mac Catalyst have no back key" | **T** | Windows has a back button (MAUI's title-bar back on a navigation page); whether the system back reaches Reactor's handlers on Windows is 4g-1's step 0, and the skip reason names Windows either way |
| **B77** | `WindowLifecycle_StoppedAndResumed_WhenTheAppIsBackgrounded` | skip: "iOS and Mac Catalyst apps can't background themselves" | **T** | on Windows minimizing the window (`AppWindow`'s presenter) is the background; 4g-1 measures `Stopped`/`Resumed` there |
| **B78** | `ModalPresentationStyle_PageSheet_OnIOS` | fail: "timed out waiting for the NavigationPage to load" | **T** | an iOS fixture without an iOS guard |
| **B79–B103** (except B83, B94) | `Ref_Focus*`, `ScrollView_ScrollTo*`, `ScrollView_ScrollBars_*`, `Entry_Selection_*`, `Entry_ReturnType_*`, on both registries | fail: "no platform scroll view", "no platform entry", "no platform target", "waiting for … platform focus"; a password entry read as its mask | **I** | `RefPlatform` has no Windows branch (focus, offsets, selection, return key, insets); `Entry_Selection_Characterization_Unfocused` read the `MauiPasswordTextBox`'s masked `Text` instead of `Password`. `ScrollView_ScrollToAnElement_Superseded` ("the superseded scroll's result: expected False, got True") may be real once the readback exists |
| **B83, B94** | `RefreshView_UserRefresh_*` | skip: "this platform's refresh view offers no pull-to-refresh to trigger (WinUI)" | — | correct: WinUI's `RefreshContainer` needs touch or a programmatic `RequestRefresh` (a 4g-1 driver) |
| **B104–B108** | `WebView_*` (4), `CollectionView_RefsInItemComponents_*` [controls] | **pass** | — | WebView2 navigations, commands and cancellation work |
| **B109** | `Gate_CollectionView_SelectionChanged_InsideTheWrite` | fail: "a SelectionChanged caused by a write arrived after the write returned: selected item removed, selection left: [in selection b; LATE selection ]" | **M** | a spec 904 gate characterization: on Windows one case's `SelectionChanged` arrives after the write (the native list's selection change is posted); spec 904's write-scope rule needs a Windows note or a deferred path, 4g-1 step 0 |
| **B110** | `Gate_CollectionView_BatchCompletionOrder` | skip: UIKit only | — | |
| **B111** | `Gate_RadioButton_CheckedChanged_InsideTheWrite` | **pass** | — | |
| **B112** | `Gate_RadioButton_NestedWrite_IsDelayed` | **hang**: the UI thread never returned (the app's own 30 s fixture timeout never fired); 35 minutes until the job's limit | **M** | plain MAUI templated radio buttons whose `CheckedChanged` handlers write each other's `IsChecked` (no Reactor): on Windows the nested writes never settle, as Android's native radio button did (the fixture's own comment). Spec 904's radio-button nested-write delay is re-checked on Windows, and the fixture gets a Windows premise or a bounded form |
| **B300, B301** | `Layouts_StyleMatrix` [controls], [direct] | **the process crashed** on both registries (`0xC000027B`) | **R?** | spec 905's style matrix (implicit styles over projected layouts) ends the process on Windows; a stowed WinRT exception, so a native layout or style write MAUI's Windows handler rejects. Step 0 bisects the matrix's cases (the fixture's own log names the case it reached) |
| **B365** | `NavigationStack_ModalIsShown_AndDismissalIsReported` | fail: "timed out waiting for the modal stack to empty" | **R?** | a modal's dismissal on Windows never empties MAUI's modal stack in this fixture; step 0: the dismissal path the fixture uses (`Platform.NativeBack`'s Windows fallback) against MAUI's Windows modal navigation |
| **B117, B135** | `CollectionView_Grouping` [controls], [direct] | fail: "no IView found on screen" | **R?** | a grouped `CollectionView` shows no item view on Windows (MAUI's Windows grouping is a `CollectionViewSource`); step 0 reads the native tree |
| **B113, B131** | `CollectionView_Layouts_Geometry` | fail: "the item spacing between rows: expected 10 ± 1, got 31.38" | **M** | WinUI's `ListViewItem` adds its own minimum height and padding around each item; Reactor shows MAUI's layout, so the expectation is per platform, or the item container's chrome is a Windows design question (step 0 measures the container) |
| **B126, B144** | `RadioButton_Content` | fail: "a content-only radio button is as wide as its content: expected 72 ± 2, got 120" | **M** | WinUI's `RadioButton` has `MinWidth` 120 by default |
| **B153, B161, B168** | `Characterize_StreamImage_LoadCount`, `Image_EqualSourceDoesNotReload` | fail: "timed out waiting for the decoded image" | **M?** | a `StreamImageSource` never reports decoded on Windows in these fixtures; MAUI's Windows image loading or the instrument's decode readback, step 0 |
| **I-rows, 113–373** (111 fixtures, both registries) | `CollectionView_*` selection and taps; `SwipeView_*`; `RadioButton_Groups`/`_Accessibility`; `Picker_ItemDisplay` (a `ComboBox`); `Label_Spans_Platform`; `ActivityIndicator_Platform`, `ProgressBar_Platform`, `DirectToggleColors` ("unsupported platform"); `FlyoutPage_*` and `Shell_FlyoutBehaviors_*` ("unknown platform"); `ToolbarItems_Platform`; `CarouselView_*` and `Gate_CarouselView_*` (18: "waiting for the carousel's cells to be laid out"); `Animate_Channels`, `Animate_RenderMidTween`, `Transition_EnterExit`, `Animation_ThemeMidTween`, `Animation_Ports` (the animation readers return NaN on Windows); `Ghost_Isolation`, `Geometry_Presented`, `Input_Transparency`, `Gestures_Real`, `Bridges_LeafPrimitives` (hit-testing and taps: no driver); `Bridges_Topology`; `Layout_MixedInsert`, `Layouts_FirstDirectChild` (focus readback); `Theme_SameFrame`, `Theme_LiteralWins`, `Theme_Divergence`, `Theme_Eligibility`, `Styles_*` (native color readers return null); `Fonts_*` (no native text measurement); `Desktop_ToolTip_Readback` (`DesktopPlatform`); `Flow_*`, `Lifecycle_RTL`, `Semantics_Readback`, `Inclusion_Readback` (flow-direction and accessibility readers) | fail with "unsupported platform", "unknown platform", "n/a", NaN, "no platform view", or a positive control that can't see | **I** | the device tests' platform helpers (`Platform`, `RefPlatform`, `DesktopPlatform`, `AnimationInstruments`, `A11yPlatform`, `Pixels`, the look readers) have no Windows branch; each family's positive control failed rather than passing vacuously, which is the instruments working as designed. These are 4g-1's test-platform port, family by family, before their rows can be read |
| **Passing families, 113–373** | `NavigationHost_*` (10 of 12), `NavigationStack_*` (9 of 10), `Shell_*` (15 of 21), `WebView_*`, `Removal_*`, `Replacement_*`, `Disabled_*`, `Enabling_*`, `Spacing_*`, `FlexLayout_*`, `AbsoluteLayout_*`, `ContentView_*`, `Grid_*`, `Keyed_*`, `Counter_*`, `ErrorBoundary_*`, `Effects_*`, `Hooks_*`, `Tabs_*`, `Page_*`, `Inclusion_*` (4), `Theme_*` (4), `Animation_*` (4) and `Transition_*` (2), `Bridges_*` (3), `Interaction_*` (2), `Dialogs_*` (5), 15 characterizations | **124 pass in all** | — | |
| **Skips, 82** | no pixel capture on Windows (18: `Shapes_*`, `Gradients_*`, look rows); no host input driver (13); rotation (10, a phone or tablet's); `SystemBack_*` (6, "no back key", B71–B76); the dialog barrier rows (4, B67–B70); one platform's own rows (Android's theme defaults and repair hook, Apple's and Android's context menus, menu bar and keyboard order, window observers: 13); host-driven motion, appearance, locale and tree dumps (8); the indicator's pointer path and the prompt's typing (3, this revision's Windows skips); pull-to-refresh (2); others (5) | — | **T** where the reason names another platform (WR5), **I** where a Windows driver or capture is missing | the pixel capture (`RenderTargetBitmap`) and the input driver (W2) unlock 31 of them |

**Triage** (run 3, 373 fixtures): **124 pass, 82 skip, 167 fail.** The 167 by class: **renderer suspects or bugs
10** (B2 ×2, B6, B30, B66's crash, B117/B135, B300/B301's crash, B365), **MAUI-on-Windows behaviours 13** (B3 ×2,
B4 ×2, B109, B112's hang, B113/B131, B126/B144, B153/B161/B168), **test premises 6** (B5 ×5, B78), **missing Windows
instruments 138** (27 in B7–B103, 111 in 113–373). No family that has its Windows instruments fails for an unexplained
reason.

### 3.3 Characterization (W-rows, `WindowsCharacterization.cs`, on demand: `Characterize_Win`)

Run on `windows-latest` (`47855300109`, at `53cfd2fd`, animation effects on; W1.6/W12 also at `c6394cbb`, off); 21
pass, 0 fail. Each row asserts only that its instrument works, with the positive control named.

| Row | Measure | Result | Positive control |
|---|---|---|---|
| **W1** Environment | versions, session, desktop, DPI, motion, frames | MAUI 11.0.0 (`4e6582f7`); WinUI 3.2.3 (self-contained, from the app's folder); session 2 **Active**, unpackaged; input desktop open; 96 DPI, scale 1, the app's window in the foreground; `UISettings.AnimationsEnabled` **= MAUI's ticker `SystemEnabled`** (false, false with the image's setting; true, true after the workflow's step); 31 frames in 500 ms | the WinUI module found; motion read both ways |
| **W2** Input injection | `SendInput`, `InputInjector`, UIA | `SetForegroundWindow` true; `SendInput` moves inserted 2/2 and **XAML raised `PointerMoved`**; focus, then `SendInput` key A: **the entry's text became `a`**; `InputInjector.TryCreate` works unpackaged and an injected move raised `PointerMoved`; **MAUI's entry has no UIA value pattern** (`MauiPasswordTextBoxAutomationPeer`) | the peer found |
| **W3** Window properties | MAUI `Window` against `AppWindow` | Title, `Width`/`Height` (the **outer** size: client 16×8 smaller) and `X`/`Y` reach `AppWindow` (equal at scale 1; DIP against pixels untested above 96 DPI, Q-2). A **minimum** holds against a platform resize (400×300 → 700×500, MAUI's `Width` updated) and a **maximum** too (1200×1000 → 900×700); the presenter's `PreferredMinimum*`/`PreferredMaximum*` stay null (MAUI enforces them itself). **Clearing** min and max frees the platform (a later resize to 640×480 holds). A platform resize and move (the user's path) update MAUI's `Width`/`X` and raise `SizeChanged` once | MAUI's title read back |
| **W4** Title bar | MAUI's `TitleBar` | MAUI's Windows window **already extends content into the title bar** (`AppWindow.TitleBar.ExtendsContentIntoTitleBar` true with no `TitleBar`; one caption region 752×32). With a `TitleBar` the platform view is a `ContentPanel` 752×32 with `[W4 title, sub, T]`; the passthrough regions include the trailing button (570,0,32×32); a title change shows. **Removing `TrailingContent` or the whole `TitleBar` leaves the button's passthrough rect in place**, and the removed bar's **handler stays connected** (off the tree) | the title read in the bar's tree |
| **W5** A second window | `Application.OpenWindow(new ReactorWindow(…))` | 1 → 2 windows, distinct HWNDs, **the same dispatcher** (one UI thread); the Reactor component rendered, its effect mounted; `second Created`, `first Deactivated`, `second Activated`; a re-render shows; `CloseWindow`: `second Destroying`, `first Activated`, **the effect's cleanup ran once**, 1 window | the effect ran |
| **W6** Menu bar | MAUI's `MenuBarItems`; Reactor's `Page(…).MenuBar(…)` | on a **bare page** neither MAUI's nor Reactor's bar appears (no WinUI `MenuBar` anywhere); **in a navigation page** both do: MAUI's `File[Open(Control-O)]`, Reactor's `Edit[Copy(Control-C)]` (the accelerator reaches WinUI); a UIA invoke runs MAUI's `Clicked` and **Reactor's captured record**; Reactor's rebuild shows `Edit[Paste(Control-V)]` and its invoke runs Paste | MAUI's own bar found in a navigation page |
| **W7** Context menus | MAUI's `FlyoutBase.ContextFlyout`; Reactor's `.WithContextFlyout` | MAUI's: the `TextBlock`'s `ContextFlyout` is a `MenuFlyout [Copy]`, `ShowAt` opens it, a UIA invoke runs `Clicked` and closes it. **Reactor's: the `TextBlock` keeps WinUI's default `TextCommandBarFlyout`** — Reactor's context flyout doesn't reach Windows at all | MAUI's own flyout read back |
| **W8** Tooltips | MAUI's `ToolTipProperties`; Reactor's `.ToolTip` | MAUI's `'tip one'`, changed `'tip two'`, `null` clears to null; Reactor's `'reactor tip'`, removed by a re-render to null | MAUI's own tip read back |
| **W9** Tab order | Reactor's `.TabIndex(3, 1, 2)`, `.IsTabStop(false)` | **no effect on WinUI**: every entry's native `TabIndex` stays `int.MaxValue` and `IsTabStop` true; focus b, then `TryMoveFocus(Next)` ×4: `b → c → d → a → b` (reading order, the excluded c included). MAUI 11 has no `VisualElement.TabIndex`/`IsTabStop` (4e's I1, on this runner too), so nothing maps them; Reactor's order is its own port on Apple and Android, and Windows has none | keyboard focus took |
| **W10** Progress color | `ProgressColor` set and cleared | default `#FF0067C0` (theme, no local value); red → `#FFFF0000` (local); **`null` leaves red** (local); Reactor's green, then **removed by a re-render: still green** | the red read back |
| **W11** Carousel | MAUI's Windows carousel | a `FormsListView` (`ListViewBase`) paging with a `ScrollViewer` (viewport 300×200, a looping extent of 196 608 016, optional snap points), the indicator a `MauiPageControl`; at load `Position` goes 0 → 1 → 0; `ScrollTo(3)` and `Position = 1` raise `PositionChanged`/`CurrentItemChanged` **synchronously, before the scroll**; **a platform scroll (`ChangeView` to page 2) raises nothing and leaves `Position` at 1** | an item text found |
| **W12** Animation | `FadeToAsync(0.2, 600)` | animation effects off (the image): done in 7 ms, no intermediate values; on: done in 629 ms, the native `Opacity` sampled `1, 0.93, 0.84, … 0.25` every ~60 ms. The native transform is a `MatrixTransform`; `Translation`, `Scale`, `Rotation` are WinUI's compositor properties | the sampler ran |
| **W13** Entry text | `MaxLength`; the event timing | `MaxLength 3`, `Text 'abcdef'` before load: both sides keep `'abcdef'`; `Entry.Text = 'xyz123'` after load: `TextChanged 'abcdef'→'xyz123'` during the setter, then `'xyz123'→'xyz'` and two `TextBox.TextChanged` after; `TextBox.Text = 'hello world'`: nothing during the setter, then `Entry.TextChanged 'xyz'→'hel'` (MAUI truncates) | the text box's text read |
| **W14** Navigation timing | an animated push and pop | push: `root Disappearing` and `detail Appearing` at 8 ms, `PushAsync` returns (incomplete) at 10 ms with `CurrentPage` already the detail, `detail Loaded` 12 ms, complete 13 ms; pop: returns at 11 ms, complete at 14 ms | the stack went back |
| **W15** Dialogs | action sheet; a second `ContentDialog` | the action sheet is `FlyoutPresenter` → `ActionSheetContent` (title `TextBlock`, a `ListView` of options, a `Cancel` button); closing its popup completes `DisplayActionSheetAsync` with `null`; **a second `ContentDialog.ShowAsync` while one is open throws `COMException: An async operation was not properly started`** | the action sheet found |

The 4e characterizations that run in process were queued with them (`Characterize_Desk_I1`, `I5`, `I6`, `I8`, `I9`,
`I10`): they ran, but `DesktopPlatform` has no Windows readbacks, so their rows read "-" (I1's one Windows fact is
above: no `VisualElement.TabIndex`). The W-rows supersede them on Windows.

### 3.4 Analyzers (A-rows, measured locally: compile-time, platform-independent)

A scratch library (outside the repo) referencing `src/Reactor.Maui` and `src/Reactor.Analyzers` as an analyzer, with
three MAUI components: a hook in an `if`, a hook in a `for` and an `async` effect, and a clean one.

| Row | Measure | Result |
|---|---|---|
| **A1** Hook rules on MAUI code | diagnostics | `REACTOR_HOOKS_001` on the `if` and on the `for`, `REACTOR_HOOKS_003` on the async effect; **none** on the clean component (negative control; the positive control is the same build's three). The rules key on `Microsoft.UI.Reactor.Core.Component`/`RenderContext`, which MAUI's components derive from (`HookRulesAnalyzer.cs` 329–371) |
| **A2** DSL analyzers | gating | the factory-shaped analyzers (`ControlledInputAnalyzer` `REACTOR_HOOKS_011`, `MissingWithKeyAnalyzer`, …) match `Microsoft.UI.Reactor.Factories` or core types by namespace (`ControlledInputAnalyzer.cs` 186–187, 235): **inert** on `Microsoft.UI.Reactor.Maui.Factories` — no false positives, and no coverage |
| **A3** Who runs them | the build graph | the MAUI package ships the analyzer (`analyzers/dotnet/cs`, `Reactor.Maui.csproj` 64–65), so a package consumer gets it; the repo's MAUI projects reference `Reactor.Maui` by project, and a `ReferenceOutputAssembly="false"` project reference without `OutputItemType="Analyzer"` doesn't flow, so **no in-repo MAUI project runs the analyzers** (the device tests, the sample, the benchmark) |

### 3.5 What the evidence establishes

1. **The renderer works on Windows** once it compiles: 124 of 373 fixtures pass on both registries with no change to
   Reactor's engine, and every failure has a named class. 138 of the 167 failures are the test platform's missing
   Windows instruments (each caught by its own positive control), 6 are test premises; the 23 that remain cluster in
   Windows' asynchronous text events (B2–B4), Shell's pending navigation and a navigation guard's timing (B6, B30), WinUI's single `ContentDialog`
   (B66), two crashes in the style matrix (B300/B301), grouping and modal dismissal (B117, B365), WinUI's own control
   metrics (B113, B126) and plain-MAUI behaviours (B109, B112, B153).
2. **WinUI's single-dialog rule turns a design choice into a crash** (B66, W15.3). Apple's and Android's queue
   deliberately ignores foreign alerts; on Windows that path ends the process inside MAUI. It needs a renderer rule
   before anything ships on Windows (WD1).
3. **Three of 4e's features are silently inert on Windows**: Reactor's context flyout (W7), Tab order (W9) and the
   progress color's clear (W10). MAUI has no Windows mapping for the first two and leaves the third, and Reactor's
   ports exist only for Apple and Android. The tooltip (W8) and the menu bar (W6, in a navigation page) work through
   MAUI.
4. **The window features have solid MAUI ground** (W3, W5): properties round-trip, minimum and maximum are enforced and
   freed, the user's resize is reported, a second window renders and cleans up. The title bar needs care at removal:
   MAUI leaves a stale passthrough rect and a connected handler (W4).
5. **CI can drive real input** (W2) and animations once the runner's animation effects are on (E10, W12): the Windows
   gates don't need the Dev Box.

## 4. 4g-1: the Windows baseline

### 4.1 Compilation (WC)

- **WC1 (landed, `49cd9c11`). `global::System` inside `Microsoft.UI.Reactor.Maui…`.** Every namespace-qualified
  `System.…` in `src/Reactor.Maui` is `global::System.…` (63 lines, 26 files ⟨C1⟩), parenthesized inside interpolation
  holes; the 33 `CsWinRT1032` sites target explicit arrays (C1a). *Mutant:* any one reverted → the Windows Release
  build fails (CS0234, or CsWinRT1032 as an error), caught by WC2 (verified: the first CI build failed on C2a's test
  warnings and passed once they were fixed).
- **WC2 (built). CI compiles Windows.** `maui-windows.yml`'s `build` job on `windows-latest` (workload
  `maui-windows`) builds the five MAUI projects for `net11.0-windows10.0.19041.0` in Release (warnings as errors) and
  runs the headless MAUI tests on Windows (C2b). A Roslyn guard is not proposed: the compiler is one, once something
  compiles the TFM.

### 4.2 The runner in CI (WR)

- **WR1 (built). `run.ps1` is the Windows runner** (§2.2), in `maui-windows.yml`'s `device-tests` job on
  `windows-latest`: a dispatch takes a fixture filter (`gh workflow run maui-windows.yml --ref <branch> -f
  filter=…`), a push to a 4g branch runs the default suite and the characterization, and the TAP report and logs are
  artifacts. The device-test app is self-contained on Windows (no installed runtime needed), as the repo's other test
  hosts.
- **WR2 (built). Crash and hang isolation are part of the gate's evidence**: a crash or a hang is a failure of the
  fixture that was running, never a missing report; `crashes and hangs 0` is a gate premise.
- **WR3. Host settings on Windows.** Motion is the workflow's step (E10), logged before and after; a fixture that needs
  reduced motion sets the system value itself through `SystemParametersInfo` and restores it (the app may, unlike on
  iOS and Android), opt-in like `run.sh`'s `REACTOR_HOST_MOTION`. Theme (`REACTOR-LOOK-TOGGLE-SYSTEM`) likewise, through
  the personalization setting, saved and restored. The accessibility dump is UI Automation's tree from outside the
  process (`winapp ui`), opt-in.
- **WR4. One report, both registries**: the default suite's `[controls]`/`[direct]` pairs run in the same process, as on
  the other platforms.
- **WR5. Skip reasons name Windows.** Every `#else` branch that skips gets a Windows reason (B67–B77 say "Android" or
  "iOS and Mac Catalyst" today); a skip inventory with reasons is part of the gate report.

### 4.3 Dialogs (WD) ⟨B66, W15⟩

- **WD1. One dialog per XAML root.** On Windows, `IDialogPlatform.IsDialogShown(window)` is true while **any**
  `ContentDialog` is open among the window's XAML root's popups (`VisualTreeHelper.GetOpenPopupsForXamlRoot`), the
  queue's own or a foreign one; the queue's existing frame-scheduled re-check (`ScheduleFrame`) resumes it when the
  dialog has closed (W15.3: a second `ShowAsync` throws). An action-sheet flyout doesn't count (it isn't a
  `ContentDialog`; W15.1).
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
- **WE2. Coercion is per platform.** Reactor shows what MAUI's handler shows: MAUI's Windows entry truncates to
  `MaxLength` a text changed after load but keeps one declared before load (W13.1–W13.2); the coerced-writes fixture
  expects the platform's value and still asserts that nothing is reported. Whether Reactor should coerce a declared
  value itself for parity is Q-1.
- **WE3. The controlled entry on Windows** (B2): the typed value reaches `Entry.Text` asynchronously, after two native
  `TextChanged`s (W13.3), so the instrument works and Reactor loses the value. The echo arm for the entry on Windows is
  the **deferred** arm (it survives until the next platform change, as WinUI's own RichEditBox and AutoSuggestBox use)
  and an echo is matched by value, not by being inside the write; step 0 traces which of Reactor's checks drops it. The
  mutant "synchronous arm" fails `Entry_ControlledValue` on Windows; Apple and Android unchanged (their change is
  synchronous).

### 4.5 Navigation, Shell (WN, WS) ⟨B5, B6, W14⟩

- **WN1. In-flight premises.** A Windows push or pop completes 3–4 ms after it returns (W14), too short for a fixture
  to land in: the five B5 fixtures skip their mid-flight phase on Windows with that reason and keep their end-state
  checks; `WindowPageSetter`'s wait (an Android workaround) stays inert on Windows. No swap crashed.
- **WS1. Shell's pending navigation.** A section change that MAUI's Windows `ShellSectionHandler` would refuse ("Pending
  Navigations still processing") is deferred by Reactor until the section is idle, the same way the navigator waits for
  a busy platform stack; a user's selection that MAUI itself throws on is MAUI's (documented). Step 0 characterizes
  which of Reactor's writes (the refusal's restore, the tab's stack sync) leave a section pending. *Mutant:* restore
  synchronously → `Shell_TabTap` throws on Windows.

### 4.6 Input in tests (WI) ⟨W2⟩

- **WI1. In-process drivers** (decided, G-7). On Windows the app drives its own input on CI: `SendInput` to its own
  window for pointer, wheel and keys (W2: moves reach XAML, a key reaches the focused entry) and `InputInjector` where
  `SendInput` can't express it (touch, pen; `TryCreate` works unpackaged, W2.5); UI Automation patterns (`Invoke`,
  `Toggle`, `ExpandCollapse`, `Scroll`) where a fixture means an assistive client's path. MAUI's entry has no value
  pattern (W2.6), so typing is `SendInput` or `TextBox.Text`. Each measurement names its driver (spec 906 §1.4). No
  `tscon`.
- **WI2. A claim needs its positive control.** A fixture that injects checks the input desktop and foreground first and
  skips with that reason otherwise; an inserted event nobody receives is never a pass (the same fixture's counter sees
  an event XAML raised).
- **WI3. Pointer, pan, pinch, drag and drop on Windows** (4e-1's features) are gated on WI1 in CI. Pinch through
  `InputInjector`'s touch injection (two contacts); drag and drop through `SendInput`'s button down, moves and up across
  two views (WinUI's OLE drag runs a modal loop: step 0 checks that injected moves drive it; else PENDING-MANUAL).

### 4.7 The rest of 4g-1

- **WP1. The path transform reset on Windows** (spec 904 §4.13): `ResetDrawnTransform` gets the `WINDOWS` branch — the
  path's platform view `W2DGraphicsView { Drawable: ShapeDrawable }` → `drawable.UpdateRenderTransform(null)`,
  `view.Invalidate()`. *Mutant:* no branch → `Shapes_UpdateInPlace` ("clearing the transform draws the path
  untransformed") fails on Windows. It skips today ("no pixel capture on this platform", with 17 other pixel rows):
  `Pixels.cs` gets a Windows capture first (`RenderTargetBitmap` of the view; the runner renders, W1.7).
- **WX. The remaining renderer suspects** (B30, B117/B135, B300/B301, B365) are 4g-1's step 0: each characterized
  (B300/B301's crash bisected to its case) and then fixed with a mutant, or reclassified with evidence.
- **WM2'. Plain-MAUI behaviours** (B109, B113, B126, B153): each gets a Windows expectation in its fixture with the
  measured value, and B112's nested write is checked against Reactor's own radio-button delay (Q-3).
- **WPB1. The progress bar's color** (spec 904 §4.15, G-9): MAUI's Windows handler leaves a cleared `ProgressColor`
  drawn (W10.3: red stays, a local value), and so does Reactor's removal (W10.5: green stays). `ProgressColorClear`
  gains a Windows branch: when the color goes to `null`, `ClearValue(Control.ForegroundProperty)` on the native
  `ProgressBar` (the exact native recorded at the write), so the theme brush (`#FF0067C0`, W10.1) returns. *Mutant:*
  the branch off → `ProgressColor_Clears_Windows` reads the old color.
- **WA1–WA3. Animations on Windows** (spec 905 §3): Reactor's animations run on MAUI's Tweener, which is
  platform-neutral, and they animate on Windows (W12: 10 interpolated opacities over 600 ms). Reduced motion follows
  MAUI's ticker, whose Windows source is `UISettings.AnimationsEnabled` (W1.6, both ways), so Reactor's existing
  `SystemEnabled` path covers Windows; the device-test sampler and the benchmark's frame timer got Windows branches
  (`CompositionTarget.Rendering`). In run 3, 4 `Animation_*` and 2 `Transition_*` fixtures pass; the rest fail because
  the animation readers (`AnimationInstruments`' native value reads) return NaN on Windows (I-rows), each caught by its
  positive control. Once the readers exist, row 101's "Windows (4g)" leaves the unsupported list, or the specific gaps
  replace it.
- **WCar. The carousel on Windows** stays on MAUI's `Position` fallback (spec 904 §5.13) until 4g-3 (decided, after
  4g-2). W11 sets its premises: the pager is a `ListViewBase` with a `ScrollViewer` and a looping extent; MAUI reports
  a programmatic move **synchronously, before the scroll**, and **nothing** for a platform scroll that isn't a
  manipulation (`ChangeView`), so the port reads the `ScrollViewer` (`ViewChanged` non-intermediate, its manipulation
  events) for rest and input, as the Apple and Android ports read theirs.
- **WAN1. Analyzers load in MAUI projects** (decided) ⟨A1–A3⟩: the in-repo MAUI projects load the analyzer
  (`OutputItemType="Analyzer"` on their `Reactor.Analyzers` project reference), and a **positive test in a MAUI
  consumer** shows `REACTOR_HOOKS_001` firing: the shipping gate's consumer (which consumes the packed package) gets a
  component with a conditional hook and asserts the diagnostic in its build output, with a clean component as the
  negative control. *Mutant:* the package without `analyzers/dotnet/cs` → the gate finds no diagnostic. The DSL
  analyzers on `Microsoft.UI.Reactor.Maui.Factories` (A2) are **phase 9's audit** (recorded, not 4g).
- **WH1. Hot reload with real edits on Windows**: `dotnet watch` on the sample app in the user's session (the runner's
  scheduled-task path), an edit to a component's render applied by the runner, and the app logging the re-render of
  every live root (`HotReload.cs`'s handler) and keeping state; the IDE path (Visual Studio) is PENDING-MANUAL.

## 5. 4g-2: the desktop window features

### 5.1 Window properties (WW) ⟨W3⟩

- **WW1. WinUI's names.** A MAUI-side `WindowSpec` record (in `Microsoft.UI.Reactor.Maui.Hosting`): `Title`, `Width`,
  `Height`, `MinWidth`, `MinHeight`, `MaxWidth`, `MaxHeight`, `ManualPosition`, with WinUI's meanings (DIPs; `null`
  is "not declared"). `ReactorWindow.Update(WindowSpec)` diffs it, as WinUI's (spec 054 G3); `ReactorApp.OpenWindow`
  takes one (WM1). `Width`/`Height` are the **outer** size on Windows, as MAUI's (W3.2: the client is 16×8 smaller).
- **WW2. Declared values are owned.** A declared value is written to MAUI's `Window` on change only; an undeclared one
  is **cleared** (`ClearValue`), so MAUI's default returns, and clearing frees the platform (W3.7–W3.8). *Mutant:* write
  the default value instead of clearing (a local value stays); leave a removed minimum in place → a later resize below
  it is refused.
- **WW3. The user's resize and move are reported, never fought.** A platform change updates MAUI's `Width`/`X` and
  raises `SizeChanged` once (W3.8); Reactor reports it (`UseWindowSize`, existing) and doesn't write the declared size
  back unless the declaration changes. *Mutant:* re-assert the declared size on every render.
- **WW4. Minimum and maximum are MAUI's.** MAUI enforces them on Windows itself (W3.4, W3.6: a platform resize is
  clamped, the presenter's preferred sizes stay null); Reactor writes MAUI's properties only.
- **WW5. DIPs.** Sizes are DIPs on every platform. At scale 1 (the runner) DIPs and pixels coincide (W3), so the unit of
  MAUI's `X`/`Y` above 100% scaling is Q-2's measurement, on a runner with a scaled display.
- **WW6. Other platforms.** Mac Catalyst honours size, minimum and maximum through MAUI; position is ignored there;
  iOS and Android ignore window properties (documented per property).
- **WW7. Equal renders write nothing** (the census rule).

### 5.2 The title bar (WT) ⟨W4⟩

- **WT1. Placement: a window portal.** `TitleBar(…)` may appear anywhere in a window's tree (WinUI's shape); its
  native (MAUI's `TitleBar`) is assigned to the hosting `Window.TitleBar`, not added to its parent. At most one live
  title bar per window: a second mount is ignored with one diagnostic (the first keeps the slot), by object identity.
- **WT2. Removal is a deferred cleanup of the exact instance.** Unmounting assigns `Window.TitleBar = null` only if the
  window's slot still holds the instance this element mounted (recorded at the add); a newer title bar is never
  cleared. MAUI then leaves the removed bar's **handler connected** (W4.4): Reactor disconnects that instance's handler
  (`DisconnectHandler()`, public) after the slot is cleared. MAUI also leaves the bar's **passthrough rects** (W4.3,
  W4.4): a MAUI defect (§9.4), not patched by Reactor (it owns those regions); its effect, a 32×32 dead spot in the
  caption where a button was, is documented. *Mutants:* clear the slot unconditionally; clear by type; leave the
  handler connected.
- **WT3. Window change.** A title bar whose element moves to another window's tree (a re-parented subtree) is removed
  from the first window by WT2's rule before it is assigned to the second.
- **WT4. Properties** (`Subtitle`, `Icon`, `Content`, `LeftHeader` → `LeadingContent`, `RightHeader` →
  `TrailingContent`) are written on change; content slots are Reactor subtrees rendered as views (W4.2–W4.3 measure
  live updates and a removed slot).
- **WT5. Interactive content** stays interactive: MAUI computes the passthrough regions from the title bar's content
  (W4.1: the trailing button's rect is there); Reactor adds none. *Mutant:* a button in `RightHeader` not in the
  passthrough rects.
- **WT6. WinUI-only properties are left off** (decided): `IsBackButtonVisible`, `IsBackButtonEnabled`,
  `OnBackRequested`, `IsPaneToggleButtonVisible`, `OnPaneToggleRequested`, `HeightOption`, `AutoRefreshDragRegions`,
  `PreferredTheme` aren't on the MAUI `TitleBarElement`, because MAUI's `TitleBar` has none of them; a WinUI app that
  uses them doesn't compile on MAUI until it drops them. The gap is listed here and in the MAUI README's differences
  from WinUI.
- **WT7. MAUI's default title bar.** MAUI's Windows window extends its content into the title bar even without a
  `TitleBar` (W4.0); Reactor changes nothing about that default.

### 5.3 Multi-window (WM) ⟨W5⟩

- **WM1. Opening, with WinUI's names** (decided). A MAUI-side `ReactorApp` (`Microsoft.UI.Reactor.Maui.Hosting`) with
  `OpenWindow(WindowSpec, Func<Component>)` and `OpenWindow(WindowSpec, Func<RenderContext, Element>)` (WinUI's two
  shapes), `Windows` (the open Reactor windows), and on `ReactorWindow`: `Update(WindowSpec)`, `Close()`, `Activate()`.
  `OpenWindow` creates a `ReactorWindow` and calls `Application.Current.OpenWindow` (W5: a distinct native window on the
  same UI thread). MAUI's gated `new ReactorWindow(Element)` (the app's first window, from `CreateWindow`) stays as is;
  no other MAUI window API exists to alias. Platforms without multi-window (iPhone, Android) throw
  `PlatformNotSupportedException` with a reason. WinUI's `WindowKey`/`FindWindow`, owners and embedding are out of
  scope (§10).
- **WM2. One root per window**, its own `ReactorRoot`, scheduler and dialog queue (existing); contexts don't cross
  windows.
- **WM3. Closing unmounts** (existing `OnDestroying`): every effect cleanup of that window's tree runs, once
  (W5.4's oracle). *Mutant:* unmount on `Deactivated`; unmount twice.
- **WM4. Ownership epochs per window.** Everything bound to a window (menu-bar tokens, dialog presentations, the title
  bar slot, window hooks) is keyed by the window object and retired when it is destroyed; a callback arriving after
  runs nothing. *Mutant:* key by index in `Application.Windows`.
- **WM5. Thread-static state.** 4e-2's menu-bar tables are `[ThreadStatic]`, and every MAUI window on Windows shares
  the UI thread (W5.1), so they must already be per window inside, which MB4 states; a test opens two windows with
  identical menus and proves a token from one never runs in the other.
- **WM6. Hooks.** `UseWindowSize` and `UseWindowLifecycle` read the hosting window (existing); a second window's hooks
  never observe the first.

### 5.4 The menu bar on Windows (WMB) ⟨W6⟩

4e-2's design already reaches Windows through MAUI: `ReactorMenuBarItem` is a MAUI `MenuFlyoutItem` whose `Clicked`
dispatches its token through `MenuBars.Dispatch`, verified against the live builds (MB4); on Windows MAUI's stock
`MenuFlyoutItemHandler` builds a WinUI `MenuFlyoutItem` and raises `Clicked` on the item object, so the item identity
**is** the token's object (`UseReactor()` registers Reactor's handler only on Apple).

- **WMB1. The host on Windows** is MAUI's own (no selector to add): `EnsureMenuBarHost` stays true on Windows, and
  Reactor's build appears as a WinUI `MenuBar` whose invoke runs the captured record (W6.10–W6.12).
- **WMB1b. A toolbar host is required.** MAUI shows a page's menu bar on Windows only inside a navigation page (Shell
  and `FlyoutPage` to confirm), never on a bare page (W6.1, W6.3 against W6.8, W6.10). Reactor follows MAUI: a
  `Page(…).MenuBar(…)` that isn't inside a `NavigationStack`, Shell or Flyout logs one diagnostic on Windows (the
  menus would be invisible) and the README states it. *Mutant:* no diagnostic → the bare-page fixture finds none.
- **WMB2. Enabling** (spec 906 MB5): a disabled item maps to MAUI's `IsEnabled = false` on Windows (W6 reads the WinUI
  item's `IsEnabled`); *mutant:* `Disabled` without `IsEnabled` → the item invokes.
- **WMB3. Accelerators** reach the WinUI item (W6.8: `Control-O`; W6.10: Reactor's `Control-C`); one firing per real
  key press is WI1's `SendInput` test in CI.
- **WMB4. Replacement and retirement** as MB4 and MB6: a retired build's WinUI item, if WinUI still invokes it (an open
  menu during a rebuild), runs nothing. *Mutant:* look up by position.
- **WMB5. Pages and Shell**: the bar follows the current page (MAUI's), as on Mac Catalyst (MB9).

### 5.5 Context menus, tooltips and Tab order on Windows (WCX, WTT, WK) ⟨W7–W9⟩

Two of 4e-2's features are **inert on Windows today** (G-8): MAUI maps neither Reactor's context flyout nor a Tab order
there, and Reactor's ports exist only for Apple and Android.

- **WCX1. A Windows port on WinUI's own `ContextFlyout`.** Reactor's `.WithContextFlyout(MenuItems(…))` sets the native
  element's `UIElement.ContextFlyout` to a WinUI `MenuFlyout` of Reactor's (MAUI's `FlyoutBase.ContextFlyout` reaches
  the same property, W7.1–W7.3, but builds its items once). The flyout's `Opening` rebuilds its items from the live
  records each presentation (spec 906 CX2), and each item's click runs the record captured at that presentation,
  epoch-checked (K-4, CX4): a retired declaration's item runs nothing.
- **WCX2. Removal restores the default exactly.** The native's prior value is recorded at the add (a `TextBlock`'s is
  WinUI's `TextCommandBarFlyout`, W7.4) and restored on removal by `ClearValue` on that native instance, even after a
  handler change (CX3's deferred cleanup). *Mutants:* set `null` (the text block loses its copy menu); clear the current
  native instead of the recorded one.
- **WCX3. Both registries.** A direct view's native is the same WinUI element; one code path.
- **WTT1. Tooltips work through MAUI** on both registries, set, changed and removed to `null` (W8); spec 906 TT1 holds
  on Windows with no Windows code.
- **WK1. A Windows port on WinUI's native order.** Reactor's `.TabIndex(n)` and `.IsTabStop(false)` write
  `Control.TabIndex` and `Control.IsTabStop` on the view's focus endpoint (the `TextBox` inside an entry; spec 906 KA4's
  endpoint rule), because WinUI already orders Tab by `TabIndex` and skips non-tab-stops; no KA/KO machinery on Windows.
  Today they do nothing (W9.1: `int.MaxValue` and `true` everywhere; traversal in reading order). *Oracle:*
  `FocusManager.TryMoveFocus(Next)` follows the declared order (W9.2's instrument), and a real Tab (`SendInput`) does too.
- **WK2. Removal restores** WinUI's defaults by `ClearValue` on the recorded endpoint. *Mutant:* write `0`/`true`
  instead of clearing.
- **WK3. Mutant for the port:** the base port on Windows (today's) → `TabOrder_Windows` sees reading order.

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

Either way the job logs the effective value and the number of fixtures that skipped for it. **Windows had the same
problem and has its fix** (E10): the hosted image turns animation effects off, which MAUI's ticker reads as reduced
motion, and `maui-windows.yml` turns them on with `SPI_SETCLIENTAREAANIMATION` before the run, which works because
WinUI reads the setting live (W1.6, W12).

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
| `MenuBar_Windows` | in a navigation stack: Reactor's menus as WinUI's `MenuBar`; UIA invoke runs the captured record; a retired build's item runs nothing; a disabled item doesn't invoke; an accelerator key (`SendInput`) fires once; on a bare page: one diagnostic | WMB1b, WMB2, WMB4 mutants |
| `TabOrder_Windows` | native `TabIndex`/`IsTabStop` on each endpoint; traversal through `FocusManager.TryMoveFocus` and a real Tab (`SendInput`) follows the declared order; removal restores WinUI's defaults | WK1–WK3 mutants |
| `ContextMenu_Windows` | the native `ContextFlyout` is Reactor's `MenuFlyout`; opened (`ShowAt`, and a real right-click by `SendInput`), its items are the live records; a UIA invoke runs the captured record; a retired declaration's item runs nothing; removal restores the text block's `TextCommandBarFlyout` | WCX1–WCX2 mutants |
| `Entry_ControlledValue` (Windows) | as on the other platforms, typed by `SendInput` and by `TextBox.Text` | WE3's mutant |
| the 4e-1 interaction fixtures with `SendInput` | pointer, pan (velocity and delta per R2), drag and drop | 4e-1's mutants |

### 7.2 Gate premises

1. **Compilation:** `maui-windows.yml`'s `build` green (WC2: Release, 0 warnings; headless tests on Windows).
2. **The baseline:** the full default suite on `windows-latest` with `crashes and hangs 0`, animation effects on; every
   failure of §3.2 closed as fixed (R), designed (M), given a Windows premise (T, the reason naming Windows) or fixed in
   the instrument (I); the skip inventory with reasons in the gate report; **both registries**.
3. **Apple and Android unchanged:** the existing jobs green; the runner's new variables inert there.
4. **Dialogs:** WD1's device fixture with its mutant crashing.
5. **Analyzers:** WAN1's test; the device tests built with the analyzer and warning-clean.
6. **Hot reload:** WH1 on the CI runner (its session is active); the IDE path PENDING-MANUAL.
7. **4g-2:** every §7.1 fixture with its mutant failing; manual rows (a real mouse drag of the window, the title bar's
   drag region by hand, a pinch on a touch screen) PENDING-MANUAL with a checklist.
8. **WinUI unchanged** except `Gestures.cs`'s doc comment; the API index byte-identical.

### 7.3 Performance on Windows

There is no Windows MAUI baseline yet, so 4g's first job is to create one, then gate against it:

- **The benchmark on Windows.** `tests/Reactor.Maui.Benchmark` already targets `net11.0-windows10.0.19041.0` and now
  builds warning-clean in Release with a Windows frame timer (C2a); a `run.ps1` beside its `run.sh` (same launch and
  capture as §2.2) runs the existing modes (the mount/update stress, `anim`, the look benches) on `windows-latest`, as a
  `maui-windows.yml` dispatch input.
- **Noise first.** Five A/A pairs on the same build establish the per-metric spread on each machine; a regression gate
  uses the measured spread, not a guessed tolerance.
- **The 4g baseline is 4e-2's head with WC1 applied** (the smallest change that compiles); every 4g PR compares
  against it interleaved (A, B, A, B, 5 pairs, median), as spec 906 §7.7.
- **Feature paths:** menu-bar replacement on Windows (spec 906 §7.7's shape and comparator, plain MAUI built by hand),
  the title-bar portal's write count per render, a second window's open-to-first-render time (reported, not gated).
- **Hosted runners are noisy**: the A/A spread decides the tolerance; a regression the spread can't resolve is rerun
  on a quieter machine (a Dev Box with an active session, once one is available) before it is claimed. The session state,
  DPI and animation setting are logged with every result.

## 8. Proposed split

| Sub-phase | Contents | Depends on |
|---|---|---|
| **4g-1 Windows baseline** | WC1 (**landed**) and WC2, WR1–WR5 (built; skip reasons), the test platform's Windows readbacks and drivers (`RefPlatform`, `DesktopPlatform`, `NativeDialogs`' action sheet, `NavBarShown`; WI1–WI2), every §3.2 triage item (WD, WE, WN, WS, B109, B112), WP1, WPB1, WA (animations on Windows), WAN1 (analyzers load, positive test), WH1 (hot reload), §6.1 (the `PanGesture` doc), §6.2 (Reduce Motion on the Mac), the Windows perf baseline (§7.3) | nothing |
| **4g-2 desktop window features** | WW (window properties), WT (title bar), WM (multi-window, `ReactorApp.OpenWindow`), WMB (menu bar on Windows), WCX and WK (Windows ports of 4e-2's context flyout and Tab order), WTT's evidence, the 4e-1 interaction features on Windows through `SendInput`/`InputInjector` (WI3) | 4g-1 (a green Windows baseline) |
| **4g-3 carousel port** (decided: after 4g-2) | the Windows carousel port (spec 904 §5.4) from W11's rows | 4g-2 |

4g-1 is mostly evidence and small fixes; its one design rule with crash consequences (WD1) ships first in it. 4g-2 adds
public API (`WindowSpec`, `TitleBar`, `ReactorApp.OpenWindow`) and so gets the API review.

## 9. Decisions, questions and the record

### 9.1 As built in this revision

| Commit | What |
|---|---|
| `100f089e`, `1b3258e6`, `fce1432e`, `3e273a91` | `run.ps1` (launch, streamed TAP, crash and hang isolation); `Runner.cs`'s three variables; Windows branches for `NativeDialogs`, `CarouselPlatform`, `Platform.cs` |
| `e10b2fda`, `169015b6`, `53cfd2fd` | `WindowsCharacterization.cs` (W1–W15), `WinNative` |
| **`49cd9c11`** | **G-1, product code**: `global::System` (C1) and the 33 `CsWinRT1032` sites (C1a) |
| `c6394cbb`, `53cfd2fd`, `3e273a91` | `maui-windows.yml` (Release build, headless tests and the device suite on `windows-latest`; animation effects on; 80 minutes); the device-test app self-contained on Windows |
| `733cd3ca`, `ba9af8e5` | the test apps warning-clean in Release on Windows (C2a); Windows frame samplers for the animation fixtures and the benchmark |

CI runs read: `47852908082` (run 1: build, characterization with animation effects off, default suite 1–112),
`47852996752` (W1, W10–W15), `47855300109` (characterization, 21/21), `47859347560` (the green build), `47863525810`
(run 3: the full baseline, 373 fixtures in 36 minutes; its build and characterization green too). Box-only and never committed: the feed-proxy `nuget.config` (E2) and `TEMP` (E3).

### 9.2 Decisions (with evidence)

- **G-1** (C1, C1a): landed. Alternative rejected: renaming Reactor's MAUI namespaces out of `Microsoft.UI.*`, public
  API churn for a compile-time trap the compiler already reports.
- **G-2** (decided; E7, E9): CI on `windows-latest` for evidence and gates; the Dev Box parked.
- **G-3** (B66, W15.3): WD1. Alternatives: catch MAUI's failure (impossible from outside an `async void` without
  process-wide handlers, which would swallow the app's own crashes); present Reactor's own `ContentDialog` instead of
  MAUI's alert (diverges from MAUI's look and from the other platforms' path; a later option if WD3's race matters).
- **G-4** (decided): §8, 4g-3 after 4g-2.
- **G-5**: WT1's portal keeps WinUI's placement. Alternative: a window-level property (`WindowSpec.TitleBar`), simpler,
  but WinUI code that renders `TitleBar(...)` inside its tree wouldn't port. WinUI-only title-bar properties are left off
  (decided, WT6).
- **G-6**: WW1–WW5 on W3's evidence.
- **G-7** (decided; W2): CI input by `SendInput`/`InputInjector`, UIA in process otherwise; no `tscon`.
- **G-8** (W7, W9): Windows ports for the context flyout and Tab order on WinUI's native properties (WCX, WK), in 4g-2.
- **G-9** (W10): WPB1 in 4g-1.
- **Analyzers** (decided): WAN1 in 4g-1; the DSL analyzers on MAUI's factories in phase 9's audit.
- **Window opening** (decided): WinUI's names (`ReactorApp.OpenWindow`, `ReactorWindow.Update/Close/Activate`), WM1.

### 9.3 Open questions

- **Q-1. Coercing a declared entry text to `MaxLength` on Windows** (B3, W13.1): MAUI's Windows entry keeps a text
  declared before load longer than `MaxLength`, while Apple and Android truncate it. Reactor can show MAUI's value
  (WE2, proposed: no Reactor-side coercion, the fixture expects the platform's) or truncate the declared value itself
  for parity (an app-visible divergence from MAUI's own `Entry`).
- **Q-2. DIPs above 100% scaling.** The hosted runner is 96 DPI (W1.5), so W3 can't tell whether MAUI's `X`/`Y` are
  DIPs or pixels on Windows. A scaled run needs a display scale the hosted image doesn't offer; options: set the
  per-monitor scale in the runner before launch (if the image allows), or a Dev Box run once a user signs in.
- **Q-3. MAUI defects to work around or leave** (§9.4): the stale title-bar passthrough rect (WT2 proposes: leave,
  document) and the radio button's nested-write hang (B112: a MAUI loop Reactor's radio buttons may reach through their
  own nested-write delay; step 0 checks whether Reactor's path can).

### 9.4 Upstream (MAUI) issues to file later (not filed)

- `AlertManager.Windows.OnAlertRequested`/`OnPromptRequested` are `async void` around `ContentDialog.ShowAsync`: a
  second open `ContentDialog` (any source) crashes the process (B66, W15.3).
- `ShellSectionHandler` (Windows) throws "Pending Navigations still processing" from a section change during a pending
  navigation (B6), to be confirmed with a plain-MAUI repro.
- The Windows entry doesn't apply `MaxLength` to a text set before load (B3, W13.1).
- The Windows progress bar keeps a cleared `ProgressColor` (W10.3).
- The Windows `TitleBar` leaves its passthrough rects and its handler after its content or the bar is removed (W4.3,
  W4.4).
- A Windows menu bar needs a navigation toolbar: a bare `ContentPage`'s `MenuBarItems` show nothing (W6.1).
- Templated radio buttons whose `CheckedChanged` handlers write each other hang the UI thread on Windows (B112).
- MAUI 11's entry automation peer has no UIA value pattern (W2.6).

## 10. Out of scope

Packaged (MSIX) MAUI apps on Windows (the device tests are unpackaged; a packaged run is a later tier, as the WinUI
selftests' packaged tier); WinUI-only window features (backdrop, presenter kinds, taskbar, tray, docking, embedding,
`WindowKey`/`FindWindow`, owners); the DSL analyzers on MAUI's factories (phase 9);
the XAML Islands and WinUI-in-MAUI interop (spec 907); a Windows pixel baseline for the look fixtures beyond what WP1
needs.
