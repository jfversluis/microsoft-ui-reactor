# Spec 909: The parity harness (phase 5)

Phases 6–8 port real .NET MAUI apps to Reactor and must prove that each port behaves and looks like its original on
iOS, Android, Mac Catalyst and Windows. Phase 5 builds the machine that produces that proof: an Appium harness that
drives the original and the port with **one script**, compares what each shows (text, control states, navigation,
pixels) and writes a report a reviewer can read. It stacks on 4g-3's head (`d00b3b5f5`).

**Status: revision 0, the design, for the two-family review. Nothing below is built.** §2 is the characterization
(step 1 of the gate): what the hosted runners and this Mac provide, how each driver sees a MAUI `AutomationId`, how
deterministic each driver's screenshots are, and whether the candidate originals build against this fork's MAUI. The
probe that produced it lives on the scratch branch `scratch/parity-probe` (`samples/maui/ParityProbe`,
`parity-probe/Driver`, `.github/workflows/parity-probe.yml`) and is never merged.

**How claims are marked.** A claim about a platform cites its row: **⟨Hn⟩** host and runner, **⟨Kn⟩** client and
drivers, **⟨Dn⟩** how a driver finds and reads an element, **⟨Sn⟩** screenshots and their determinism, **⟨An⟩** the
candidate apps. Rows marked *(to measure in 5-1)* are design premises the first implementation step must confirm
before anything depends on them; the gate (§9) lists them.

| Decision | Topic | Where |
|---|---|---|
| P-1 | The harness is a .NET 11 console tool, `tools/Reactor.Parity`, on **Appium 4** with the .NET client `Appium.WebDriver` 9.1.0, the drivers XCUITest, UiAutomator2, Mac2 and **WinCore** (not the deprecated WinAppDriver-based Windows driver), all pinned in a lockfile and installed hermetically per run | §3.1 PH1–PH3 |
| P-2 | A flow is C#, addresses elements **only by AutomationId**, and runs unchanged against the original and the port; it compares **every AutomationId'd element** at each checkpoint, not only what it asserts | §3.2 PF1–PF7 |
| P-3 | Text, control states and navigation compare **exactly**, through one platform-neutral observation; any difference fails unless a documented, approved difference covers it | §3.3 PO1–PO7 |
| P-4 | Screenshots are normalized **at the source** (status bar overrides, the app's own content rectangle, a deterministic input mode), then masked, then diffed against **per-platform thresholds calibrated from the original against itself** | §3.4 PX1–PX9 |
| P-5 | Originals are git submodules at pinned SHAs; a reviewed patch adds AutomationIds and nothing else, which a mechanical check proves (strip the ids, the files are byte-identical) and a pixel check confirms | §3.5 PA1–PA7 |
| P-6 | Both apps build with the same SDK, workload, `MauiVersion` (the fork's), configuration and packaging; the original's pins are overridden by build properties, never by patching | §3.5 PA4 |
| P-7 | Positive control: the original against itself passes 100% on all four platforms. Negative controls: mutants of the original for text, state, navigation and pixels (plus a missing id and a masked text), each failing **its own oracle with the others ablated** | §5 |
| P-8 | CI: `xcode-27` for iOS and Mac Catalyst, `windows-latest` for Windows, `ubuntu-latest` with KVM for the Android emulator; this Mac's `emulator-5560` is the fallback | §6 |
| P-9 | Retries only for classified infrastructure errors, never for an assertion; every retry is written to a flake ledger | §7 |
| P-10 | Calculator is the first control app (text, state, pixels); WeatherTwentyOne's tabs carry the navigation and dynamic-mask controls | §2.5, §5.1 |

## 1. The phase

### 1.1 Scope

- **In:** the harness tool and its tests; the flow DSL; the observation and comparison of text, state and navigation;
  screenshot normalization, masks, the pixel diff, threshold calibration; the HTML and JSON report; the submodule and
  patch machinery; the positive and negative controls on Calculator and WeatherTwentyOne; the CI workflow; the flake
  ledger; how phases 6–8 add an app (§10).
- **Out:** any port (phase 6+); performance comparison (startup, memory, scrolling: phase 6 adds it on the harness's
  hooks, §10.3); screen-reader verification with real VoiceOver and TalkBack (Q-9); maui-devflow (interactive
  investigation only, never evidence for a gate).

### 1.2 Principles

1. **The original is the oracle.** The harness never encodes what an app should show; it records what the original
   shows and requires the port to show the same. A flow's own `Expect` steps exist to prove the flow drove the original
   where it meant to (they run against both apps).
2. **Same everything except the UI code.** Same device, runtime, SDK, workload, MAUI version, configuration,
   packaging, locale, theme, window size and input sequence. A difference in any of those is a harness defect, not
   a parity finding.
3. **Normalize at the source, mask what remains, threshold what is left.** A mask hides information; it is the last
   resort, scoped to an element, and documented.
4. **Every oracle has a positive control and a mutant.** No comparison is trusted until it has been seen to pass on
   the original against itself and fail on a deliberately broken port.
5. **Fail closed.** A missing platform, flow, checkpoint or screenshot fails the run; a skip is inventoried.

## 2. Characterization

All CI numbers are from the probe's workflow runs on `jfversluis/microsoft-ui-reactor` (`scratch/parity-probe`):
⟨CI-1⟩ `49129317692`, ⟨CI-2⟩ `49131934467`, ⟨CI-3⟩ `49134112750`, ⟨CI-5⟩ `49140596397`, ⟨CI-6⟩ `49142662683`,
⟨CI-10⟩ `49157787854` (⟨CI-4⟩ `49138184561` was cancelled as stale; ⟨CI-7⟩ `49144786148`, ⟨CI-8⟩ `49145717395`,
⟨CI-9⟩ `49146806630` and `49150349274`, `49153889301` were lost to a workload-feed outage, §2.6). Local rows are from this Mac under
`BENCH_EXCLUSIVE` (⟨L-1⟩: 2026-12-13 19:36–19:57, iPhone `FBB64EA5` on iOS 27.0 and `emulator-5560` on API 37). The evidence and the raw screenshots are in `~/.cache/devruns/5/` and the run artifacts; the journal
is `~/.cache/devruns/5-progress.md`.

### 2.1 Hosts and runners (H)

| Row | Host | What it provides |
|---|---|---|
| H1 | This Mac | macOS 26.7.3 arm64, 12 cores, 32 GB; Xcode 27.2 (27.1 also installed); iOS runtimes 27.0/27.1/27.2; iPhone 18 Pro `FBB64EA5` (iOS 27.0, WDA 8113) and iPad `222A93E8` (iOS 27.2, WDA 8112) booted; `emulator-5560` (API 37, 1080x2400 @420 dpi, `sdk_gphone16k_arm64`); JDK 21; Node 24.15.0; a global Appium **3.2.0** (xcuitest 10.19.1, uiautomator2 8.2.2, mac2 4.1.0) on :4723 used by the device-test host's `host-gestures.py` |
| H2 | `xcode-27` (image `xcode-27-arm64` 20261123.0387.2, macOS 27.0.1, arm64) | .NET 11.0.100 preinstalled (`setup-dotnet` 11.0.x now resolves 11.0.101); Node 24.22.3; Java 21 default; Xcode 27.0/27.1 (default)/27.2; iPhone 17/17e/18 Pro/18 Pro Max/Air/Duo and iPads on iOS 27.0 and 27.2; Android SDK and emulator 37.3.10 (but an arm64 macOS runner has no nested virtualization, so no Android emulator, H4). **No Appium.** Accessibility is pre-granted to `com.apple.dt.Xcode-Helper` (runner-images `configure-tccdb-macos.sh`), which Mac2 requires |
| H3 | `windows-latest` (image `windows-2025-vs2026` 20261207.335.1, Server 2025) | **1024x768 at 96 DPI** ⟨CI-2⟩; Node 22.23.5; **WinAppDriver 1.2.2009 preinstalled** (unused: P-1); Java 8–25; VS 2026 with the MAUI components; an interactive desktop (the repo's WinUI E2E and MAUI Windows suites already rely on it). **No Appium.** The runner's own console window sits on the desktop behind the app (S7) |
| H4 | `ubuntu-latest` (Ubuntu 24.04) | Node 22; Android command-line tools 12.0, platform-tools 37.0.3; `/dev/kvm` usable after a udev rule, the documented route for hosted Android emulators (`reactivecircus/android-emulator-runner`) — see S10 for what the probe measured |

### 2.2 Client and drivers (K)

| Row | Finding |
|---|---|
| K1 | **Appium 4.0.2** (2026-12-05) is current. Every current driver requires it: xcuitest 13.8.6, uiautomator2 10.5.0, mac2 5.3.0, wincore 6.1.1 (`peerDependencies: appium ^4`). |
| K2 | **`appium-windows-driver` is deprecated** and peers Appium 3 only; it needs WinAppDriver, which Microsoft no longer maintains and which speaks no W3C. Its official replacement is **WinCore** (`appium-wincore-driver`, UI Automation in process, no WinAppDriver). `appium-novawindows-driver` 1.5.0 is Appium 3 only. |
| K3 | **`Appium.WebDriver` 9.1.0** (2026-12-01, `netstandard2.0`, Selenium.WebDriver ≥ 4.50.0) restores and compiles for **net10.0 and net11.0** and runs on .NET 11.0.1 on all three hosted OSes ⟨CI-2⟩. `WindowsDriver` is `[Obsolete]`; `WincoreDriver` ships in the same package. maui-samples' own `BasicAppiumNunitSample` still pins 5.0.0-rc.5. |
| K4 | A hermetic install (`npm install appium@4.0.2` into a tool directory, `APPIUM_HOME` beside it, `appium driver install <driver>@<version>`) takes ~1 minute and leaves the machine's global Appium untouched (H1's 3.2.0 keeps serving the device-test host). |
| K5 | **Session start costs.** WinCore: 2.1–2.9 s ⟨CI-2, CI-3⟩. Mac2 on a fresh runner builds WebDriverAgentMac with `xcodebuild` first and exceeded its default 120 s `serverStartupTimeout` ⟨CI-1⟩, so the harness prebuilds it (`xcodebuild build-for-testing … COMPILER_INDEX_STORE_ENABLE=NO`) and raises the timeout; then the first Mac2 session took 43.7 s and the next 5.3 s ⟨CI-3⟩. XCUITest builds WebDriverAgent at the first session: on a fresh runner the first session took **~9.2 minutes** (app installed after 4.6 min, `TEST BUILD SUCCEEDED` after 8.5 min), longer than the .NET client's 6-minute command timeout, so that session was lost; with WDA built, a session takes 27–54 s ⟨CI-3, CI-5⟩. A prebuild with `appium driver run xcuitest build-wda --sdk=27.2` failed (exit 13 after 105 s) and the first session then took 376 s ⟨CI-5⟩, so the prebuild is a 5-1 item (or a cached or downloaded runner, §2.6's risks); the client gets a 15-minute timeout for session creation only. An Appium server needs up to ~30 s to listen on a cold runner (`npx` resolution); the harness polls `/status`, never a fixed sleep ⟨CI-1: a client started after an 8 s sleep found no server⟩. |
| K6 | **This Mac's simulators already run WebDriverAgent** (`com.facebook.WebDriverAgentRunner.xctrunner`, WDA 11.1.4) for the device-test host. An XCUITest session that builds its own WDA reinstalls that bundle and kills the host's runner, so local runs **attach** with `appium:webDriverAgentUrl` (8113 or 8112) under the lock and install nothing. **Confirmed locally**: Appium 4 attached to 8113 (sessions 8.8–10.7 s), ran the probe twice, and left the host's WDA `ready` ⟨L-1⟩. |

### 2.3 Finding and reading elements (D)

The probe app (`samples/maui/ParityProbe`) shows one page with three columns of the same eight controls — a label,
a button, a count label, an entry, a switch, a check box, a slider and a disabled button — once as plain MAUI XAML
(`x_*`), once as Reactor on the **direct** registry (`rd_*`), once as Reactor on the **Controls** registry (`rc_*`); the
XAML page has `AutomationId="x_page"`, and a button pushes a second page (`x_page2`, a label `x_second`).

| Row | Platform | How the AutomationId is found | What it reads |
|---|---|---|---|
| D1 | Windows (WinCore) | `accessibility id` and `id` find all 24 ids (~25–40 ms); `name` finds none; `//*[@AutomationId='…']` finds all (~65–120 ms) ⟨CI-2, CI-3⟩ | `Name` = the label's or button's text; `Value.Value` = the entry's text; `IsEnabled`; W3C *Is Element Selected* = the switch's and the check box's state; ControlType Text, Button, Edit, Button (`toggle switch`), CheckBox, Slider |
| D2 | Windows | **XAML, direct and Controls columns are indistinguishable**: the same ControlType, ClassName (`TextBlock`, `Button`, `TextBox`, `ToggleSwitch`, `CheckBox`, `Slider`), `Name`, value, enabled and selected state for every control ⟨CI-2⟩ | two taps give `2` in every column; *Clear* + *SendKeys* `xyz` reads back `xyz` in every column |
| D3 | Windows | The page's AutomationId surfaces (`x_page`, `x_page2`, ControlType `Custom`) ⟨CI-2⟩ | navigation is observable by page id; the back button is `NavigationViewBackButton` (W3C *back* does nothing) |
| D4 | iOS (XCUITest) | all five strategies find all 24 ids: `accessibility id` (~90–240 ms), `id`, `name`, predicate `name == '…'`, `//*[@name='…']` ⟨CI-3⟩; the AutomationId is the element's `name` | label: `label` = `value` = the text; button: `label` = the text, `value` null; entry: `value` = the text; switch: `value` `1`/`0`; **check box: an `XCUIElementTypeSwitch`, `value` `1`/`0`**; slider: `value` `30%`; `enabled`. XAML, direct and Controls identical (types, names, values, states); two taps → `2`, switch and check box 1 → 0, entry `xyz`, in every column; `x_page` and `x_page2` found; W3C *back* works |
| D5 | Android (UiAutomator2) | **the AutomationId is the view's resource id**, `<package>:id/<AutomationId>`: `id` (~25 ms), UiSelector `resourceIdMatches` and `//*[ends-with(@resource-id,'…')]` find all 24; **`accessibility id` finds none** and `content-desc` is null (so MAUI doesn't hand the id to TalkBack); `name` is unsupported ⟨CI-5⟩ | `text`; switch and check box: `checked` `true`/`false`; `enabled`; **a slider's `text` is UiAutomator2's raw progress (`6.4424512E8` for 0.3), not a value**. XAML, direct and Controls identical; the same behaviour as iOS; `x_page2` found after the push; the Back key works |
| D6 | Mac Catalyst (Mac2) | `accessibility id`, `//*[@identifier='…']` and predicate `identifier == '…'` find all 24; **`id` and `name` are unsupported (an error)**; **every lookup takes 0.5–1.4 s** (the probe's 120 lookups made its run 16 min) ⟨CI-3⟩ | label: `label` = the text, `value` empty (elementType 48); button: `label` (9); entry: `value` (49); switch: `value` `1`/`0` (40); **check box: a button (9) with `value` `1`/`0`**; slider: `value` `0.3`; `enabled`. XAML, direct and Controls identical; the same behaviour as iOS; `x_page` found; **W3C *back* isn't implemented** ("Unhandled endpoint"), so *back* taps the navigation bar's button |
| D7 | All | `Toggle.ToggleState` and `RangeValue.Value` aren't WinCore attribute names; a slider's value needs `LegacyValue` or `windows: getValue` *(to measure in 5-1)*. `hideKeyboard` fails on iOS ("Did not know how to dismiss the keyboard": the keyboard stays up after typing), isn't a Mac2 method, and isn't implemented on Windows; the harness dismisses the keyboard by the app's own means (a tap on a neutral element the flow names) or keeps it in the screenshot on both apps | — |
| D8 | Mac Catalyst | **A candidate real difference (2 of 2 runs).** After *Clear* + *SendKeys* `xyz` in each column, left to right, the immediate reads were `xyz` in all three, but the later screenshot shows the XAML entry `xyz` and Reactor's direct and Controls entries **`Xyz`** ⟨CI-3, CI-5, `mac/nav-second*.png`⟩: an end-of-editing capitalization that Reactor's `Entry` gets and MAUI's doesn't, or an artifact of the typing order. To reproduce in a device fixture (both orders) before phase 6; the harness's text oracle would report it | — |

### 2.4 Screenshots and their determinism (S)

Method: the probe takes five screenshots one second apart in one session (*idle*), five 370 ms apart with an entry
focused (*caret*, off the caret's blink period), and one after each of five relaunches (*relaunch*), and diffs every
one against the first, pixel by pixel (any channel differing, tolerance 0; `parity-probe/pdiff.py`).

| Row | Platform | Capture | idle ×5 | caret ×5 | relaunch ×5 |
|---|---|---|---|---|---|
| S1 | Windows | W3C screenshot = the window's screen rectangle (768x519 at 0,0), frame included | **0 px** | **19 px** (the 1x19 caret) in 2 of 4 | **6,305–12,097 px (1.6–3.0 %)**, max Δ 218–243 |
| S2 | Windows | the page element's screenshot (`x_page`, 752x431) | **0 px** | — | cropped to the page: **1,668 px (0.51 %)** in relaunches 1–4, all in one box: the keyboard focus rectangle on the first button (S8) |
| S3 | iOS, status bar not overridden | device screenshot, 1206x2622 | **0 px** | **358 px** | 0, 0, 0, then **528 px** (Δ 255) in the status bar's clock when the minute rolled over ⟨CI-5⟩ |
| S4 | iOS, status bar overridden (9:41) | device screenshot, 1206x2622 | **0 px** | **358 px** (the 6x60 caret) in 2 of 4 | **0 px** ⟨CI-3, CI-5⟩ |
| S5 | Android, no demo mode | device screenshot, 1080x2400 | 0, then 351 px (the status bar's clock) | 24 % (the soft keyboard animating in) | 279–588 px, all in the clock (x 109–149, y 54–81) ⟨CI-5⟩ |
| S5b | Android, System UI demo mode | device screenshot, 1080x2400 | **0 px** | **250 px** (the caret), once **2,621 px** (the caret and its selection handle) | **0 px**; Calculator idle **0**, relaunch **0** ⟨CI-5⟩ |
| S6 | Mac Catalyst | the window element, 1024x679 (the default window fills the 1024x768 display's width) | **0 px** | **36 px** in 2 of 4 | **0 px** ⟨CI-3, CI-5⟩ |
| S6b | Mac Catalyst | the full screen (W3C) | 0–1,369 px: the menu-bar clock (52–122 px) and, once, the window's activation tint (1,369 px, Δ ≤ 9) | 36–122 px | 52–67 px (the clock) |
| S7 | Windows | **Bleed-through.** The window's rectangle includes the invisible 7–8 px resize frame, through which the runner's console window shows; its text changes between captures. A capture of the app's content element (S2) or a maximized window (`Window.Maximize()` works, 1040x736) excludes it | | | |
| S8 | Windows | **Input mode.** After `windows: closeApp` + `windows: launchApp`, WinUI starts in keyboard-focus-visual mode (the first relaunch doesn't, later ones do), so the first focusable control wears a focus rectangle. A flow's checkpoint therefore depends on the last input device, and the harness fixes it (PX3) | | | |
| S9 | Calculator (MauiVersion 11.0.0), the original against itself | iOS (overridden) and Mac Catalyst (window) | **0 px** | — | **0 px** ⟨CI-3, CI-5⟩; Android (demo mode) idle **0**, relaunch **0** ⟨CI-5⟩; Windows, attached by handle: idle **0 px** (relaunches not measured: the harness relaunches by launching anew and re-attaching) ⟨CI-10⟩ |
| S10 | Android on `ubuntu-latest` | **Works**, with two runner-level hazards. KVM boots the emulator (API 35 `google_apis` x86_64, `pixel_7`, 4 cores, 4 GB) in 25–36 s; UiAutomator2 sessions take 6–13 s; lookups ~25 ms. Hazard 1: the launcher's first-boot ANR dialog (S12) — gone after `settings put global hide_error_dialogs 1` and one dismissal in a settle loop ⟨CI-5⟩. Hazard 2: after the script, the action's `emu kill` hung the job for 40 minutes until its timeout ⟨CI-5⟩, so the harness kills the emulator itself and bounds the step | | | |
| S10b | Android, this Mac's `emulator-5560` (API 37, arm64) | device screenshot, 1080x2400 | **0 px** | 245 px (the caret) | no demo mode: 351–1,022 px (clock and icons); **demo mode: 0 or 209–246 px, a status-bar icon at the right (x 899–918, y 48–79) that demo mode doesn't freeze on API 37** ⟨L-1⟩ — so Android keeps a structural status-bar mask (PX4) even in demo mode |
| S4b | iOS, this Mac's iPhone (iOS 27.0) | device screenshot | overridden: **0 px**; not overridden: 2,078–2,111 px, the clock across a minute boundary | 358 px | overridden: **0 px** ⟨L-1⟩ |
| S11 | Mac Catalyst, hosted | **A system dialog over the app**: "Allow “hosted-compute-” to find devices on local networks?" (the runner's own agent) appeared mid-run in 2 of 2 runs, inside the window capture, and the tap on `x_nav` under it didn't navigate ⟨CI-3, CI-5⟩ | | | |
| S12 | Android, hosted | **A system ANR dialog over the app**: "Pixel Launcher isn't responding" covered the app for a whole 20-minute run (UiAutomator2 saw only the dialog's window; the app rendered behind it) ⟨CI-2⟩ | | | |

### 2.5 The candidate apps (A)

| Row | Finding |
|---|---|
| A1 | `dotnet/maui-samples` at `a04fa61c` (2026-12-11) has `11.0/Apps/{Calculator, WeatherTwentyOne, WordPuzzle, DeveloperBalance, PointOfSale}`, all `net11.0`, unpackaged on Windows (`WindowsPackageType=None`), and **none has a single AutomationId** (the patch is real work for every app). `11.0/Directory.Build.props` pins `MauiVersion` **11.0.20**; this fork resolves **11.0.0** from the installed workload, locally and in CI (workload 11.0.101.1 installs `Microsoft.Maui.Sdk` 11.0.0). |
| A2 | **Windows** ⟨CI-2⟩: all five build (Debug x64) with both `MauiVersion=11.0.20` and `-p:MauiVersion=11.0.0`. Calculator as built is framework-dependent on the Windows App SDK, which the runner doesn't have; with `-p:WindowsAppSDKSelfContained=true` (a build property) it **runs** (a desktop capture shows it, ⟨CI-6⟩), but **its window has an empty title** (MAUI's `Window.Title` unset), and WinCore's PID-based window search doesn't find an untitled window ("Failed to locate window of the app", with a 60 s launch wait). So the harness launches a Windows app itself and attaches by handle (`appTopLevelWindow` = the process's main window handle): the session then starts in **350 ms** and Calculator's captures are stable (S9) ⟨CI-10⟩. |
| A3 | **This Mac**: Calculator builds for Mac Catalyst, iOS simulator and Android with 11.0.20 (0 warnings), and WeatherTwentyOne too (2–4 warnings), each with both 11.0.20 and `-p:MauiVersion=11.0.0`; on `xcode-27` Calculator with 11.0.0 builds in 39 s (iOS), 94 s (Mac Catalyst), 83 s (Android) ⟨CI-5⟩. An Android Debug APK installed by Appium needs `-p:EmbedAssembliesIntoApk=true` (Debug's fast deployment keeps the assemblies outside the APK). A global `RuntimeIdentifiers` list breaks the build (it reaches the `net10.0` libraries), so the APK keeps the default RIDs. |
| A4 | **Calculator** is one page: a `Grid` of 20 `Button`s and two `Label`s, no navigation, no time, no randomness, no network. The ideal first oracle for text, state and pixels; it can't exercise navigation. |
| A5 | **WeatherTwentyOne** is a `Shell` with a phone `TabBar` (Home, Favorites, Map, Settings) and a desktop flyout; Settings has `RadioButton`s and a theme switch. It is **not deterministic**: hourly forecasts from `DateTime.Now`, a 300 ms timer animating the live wind on every platform but Android, `Task.Delay` in its widgets panel, and a `WebView` on `https://embed.windy.com` (network). It is the right second control for navigation and dynamic masks, and the wrong first one. |
| A6 | WordPuzzle (a timer from `DateTime.Now`, `Random`), DeveloperBalance (CommunityToolkit 12.3.0, a database) and PointOfSale (Microcharts, ZXing, SkiaSharp) are worse first choices. |

### 2.6 What the characterization establishes

1. **One script can drive both apps on all four platforms.** Every driver finds a MAUI `AutomationId` exactly, but not
   by the same strategy: `accessibility id` on iOS, Mac Catalyst and Windows, the resource id (`id`) on Android, where
   `accessibility id` finds nothing (D1, D4–D6). The harness owns that mapping (§8); flows never see it.
2. **Reactor is transparent to the oracle.** On all four platforms, the same control declared in XAML, through Reactor's
   direct registry and through its Controls registry exposes the same type, id, text, value, enabled and checked state,
   and behaves the same under taps and typing (D2, D4–D6). The comparison can be exact without knowing how a port
   renders. The single exception seen is D8, a candidate real difference, which is what the harness is for.
3. **Screenshots are deterministic once normalized at the source.** With the status bar overridden (iOS), demo mode
   (Android), the window element (Mac Catalyst) and the page element (Windows), idle and relaunch captures of the probe
   and of Calculator are **0 px** apart on every platform (S2, S4, S5b, S6, S9). What remains is the caret (19–358 px)
   and Android's text handle (S5b), masked structurally, and the input mode on Windows after a relaunch (S8), which
   the harness fixes.
4. **The hazards are infrastructure, not the drivers.** Each hosted platform showed one environment problem that would
   read as a parity failure if unclassified: a launcher ANR dialog (Android, S12), a runner agent's TCC dialog (Mac,
   S11), the console window behind the app (Windows, S7), and feed outages during the workload install (all jobs,
   CI-7 to CI-9). §7 classifies each and the harness checks for foreign windows before it observes.
5. **Costs that shape the design.** Mac2 lookups take 0.5–1.4 s (one page-source read per checkpoint, PO1); WDA's first
   build takes up to ~9 minutes on a fresh runner (prebuilt, longer session timeout, K5); Android's emulator is cheap
   once its hazards are handled (S10).
6. **Originals build on this fork's MAUI.** All five maui-samples apps build on Windows with both 11.0.20 and 11.0.0
   (A2); Calculator and WeatherTwentyOne build for the iOS simulator, Mac Catalyst and Android with both (A3).
   Windows apps need two build-time accommodations, neither a source patch: self-contained Windows App SDK, and the
   harness attaching to an untitled window by handle (A2).

**Risks to the plan**, each with its alternative:

| Risk | Evidence | Alternative |
|---|---|---|
| Hosted Mac Catalyst is the flakiest leg: slow lookups, a TCC dialog from the runner's agent, no window resize | D6, S11, Q-11 | Dismiss the dialog by its known signature before the session (5-1 measures it); if it can't be cleared reliably, Mac Catalyst's gate evidence runs locally under the lock, where Automation Mode and the Accessibility grant are set once (needs the owner's one-time `sudo automationmodetool enable-automationmode-without-authentication` on this Mac) |
| WDA and WDA-Mac builds per run (minutes, and a failed `build-wda` prebuild in CI-5) | K5 | Cache the built runners keyed by driver and Xcode version (`actions/cache` of the DerivedData products), or `download-wda-sim` prebuilt runners |
| The emulator action's shutdown hang and the launcher ANR | S10, S12 | Handled (S10); if they recur, this Mac's `emulator-5560` (Q-5) |
| Windows: WinCore can't find an untitled window; focus visuals after relaunch | A2, S8 | Attach by handle (A2); a fresh session per flow (PF6) |
| Feed outages during `dotnet workload install` | CI-7 to CI-9: Azure-storage 500s for about two hours (18:10–20:10 UTC), every job on both OSes, and the fork's other MAUI runs too | Bounded retries (PK1), then the job fails as infrastructure; caching the workload packs is a phase-9 item |
| A slider's value isn't readable on Android, nor yet on Windows | D5, D7 | Compared by pixels there; a `value` mismatch on the other platforms still fails |

## 3. Rules

### 3.1 The harness and its stack (PH)

- **PH1. One tool.** `tools/Reactor.Parity` is a `net11.0` console app (`dotnet run --project tools/Reactor.Parity --
  <command>`): `run` (flows against two builds), `calibrate` (the original against itself, §4), `report` (re-render a
  report from its JSON), `patch-check` (PA3), `doctor` (prerequisites per platform, printed and failing closed). It
  references `Appium.WebDriver` 9.1.0 and pins `Selenium.WebDriver` 4.50.0 explicitly (the client's README
  recommends pinning Selenium for deterministic builds). Its decoder and diff are managed code (Q-4).
- **PH2. A pinned, hermetic Appium.** `tools/Reactor.Parity/appium/package.json` and `package-lock.json` pin
  `appium` 4.0.2; the drivers are pinned in `drivers.json` (xcuitest 13.8.6, uiautomator2 10.5.0, mac2 5.3.0, wincore
  6.1.1) and installed into `APPIUM_HOME=tools/Reactor.Parity/appium/home` (git-ignored) by `doctor --install`. The
  server binds `127.0.0.1` only, on a port the harness picks (never 4723, which H1's host uses), with no
  `--allow-insecure` features except, on Android, the `adb_shell` the demo mode needs (PX2), listed by name. A driver
  upgrade is its own PR with a recalibration (§4).
- **PH3. Driver sessions** are created by one factory per platform with the capabilities of §8; WDA is prebuilt (or
  attached to locally, K6); the server's readiness is polled; every session records the server, driver, client,
  device and app versions into the report.
- **PH4. Appium for gated runs, maui-devflow never.** A gate's evidence comes only from `tools/Reactor.Parity` runs.
  maui-devflow (and the appium-mcp tools) may be used to investigate a difference, and their output is never cited
  as parity evidence.
- **PH5. Local runs hold the device lock.** `parity/run.sh` takes `~/.cache/devruns/BENCH_EXCLUSIVE` (the lockrun
  rules), uses `emulator-5560` and the two simulators through their existing WDA (K6), never `emulator-5554`, and
  builds at background QoS.

### 3.2 Flows (PF)

- **PF1. A flow is C#.** A static method taking a `FlowBuilder`, in `parity/apps/<app>/flows/*.cs`, compiled into the
  harness run (a small project per app that references the harness's flow API). No YAML: flows need loops, helpers
  and platform branches, and a compiler catches a typo'd step.

  ```csharp
  [Flow("arithmetic")]
  public static void Arithmetic(FlowBuilder f) => f
      .Launch()
      .Checkpoint("start")
      .Tap("calc_7").Tap("calc_plus").Tap("calc_8").Tap("calc_equals")
      .Expect("calc_result", Text("15"))
      .Checkpoint("seven-plus-eight")
      .Tap("calc_clear")
      .Checkpoint("cleared");
  ```

- **PF2. Addressing is by AutomationId only**, through each driver's fastest exact strategy (§8: `accessibility id`
  where it matches the id, otherwise the driver's id strategy), never by text, XPath position or coordinates.
  Gestures that need geometry (a swipe, a drag) take an element's rectangle by id.
- **PF3. Steps:** `Launch`, `Tap(id)`, `LongPress(id)`, `Type(id, text)` (replaces the text), `Clear(id)`,
  `Swipe(id, direction)`, `ScrollTo(containerId, id)`, `Back()` (the platform's own back: Android's key, W3C *back* on
  iOS, the navigation bar's button on Mac Catalyst, `NavigationViewBackButton` on Windows; D3–D6), `SetTheme(light|dark)`,
  `Rotate(portrait|landscape)` (iOS, Android), `Resize(w, h)` (Mac Catalyst, Windows), `WaitFor(id)`,
  `Expect(id, …)`, `Checkpoint(name, masks…)`. Platform-specific steps are no-ops with a report note where a
  platform has no such thing (rotation on desktop), never silent.
- **PF4. One script, both apps, four platforms.** The same compiled flow runs against both apps. A flow may branch
  on platform or idiom (`f.On(Idiom.Phone, …)` for WeatherTwentyOne's tabs vs its flyout), and the branch is the
  same for both apps by construction.
- **PF5. A checkpoint settles before it observes**: the page source stops changing for two consecutive reads 250 ms
  apart, then two screenshots 250 ms apart are pixel-identical outside the masks (up to a bound; a checkpoint that
  never settles fails as *unsettled*, never retried, PK2). No fixed sleeps.
- **PF6. A flow starts from a fresh launch** (a new session per flow, the app's data reset: `noReset=false` and
  `fullReset` where the original keeps state on disk), so flows are independent and can run in any order.
- **PF7. Expectations are validated on the original.** An `Expect` that fails on the original fails the run as a
  *flow defect*, before the port is compared: a flow that doesn't drive the original where it says is not evidence.

### 3.3 Observations and the exact oracles (PO)

- **PO1. An observation** at a checkpoint is: the navigation signature (PO4); and for **every element that has an
  AutomationId** in the page source, a record `{ id, role, text, enabled, checked?, selected?, value?, visible }`
  normalized from the driver's attributes by §8's table; and the screenshot (§3.4). Elements without an id are not
  compared field by field (the pixels cover them). The records come from **one page-source read per checkpoint**,
  parsed by the harness, not from one lookup per id: a Mac2 lookup costs 0.5–1.4 s (D6), and one read is also one
  consistent snapshot. Lookups are for actions (PF2).
- **PO2. Text oracle**: the same set of ids, and for each id the same `text` and `value`, compared as strings after
  Unicode NFC and nothing else (no trimming, no case folding). A missing or extra id is a text failure.
- **PO3. State oracle**: the same `enabled`, `checked`, `selected` and `visible` for each id.
- **PO4. Navigation oracle**: the signature `{ page id(s) on screen, the title text, back affordance present,
  selected tab, modal depth }`; the page ids come from the patch's page AutomationIds, which surface on all four platforms (D3–D6).
  Compared exactly after each step that can navigate, not only at checkpoints.
- **PO5. A difference is allowed only by `parity/apps/<app>/differences.md`**: an entry names the oracle, the id(s),
  the platform(s), the original's and the port's value, the reason, and the approval (the owner's, recorded with a
  date). The report shows matched entries; an entry that matches nothing is a failure (stale).
- **PO6. Platform normalization is the harness's**, not the flow's: e.g. a switch reads `1`/`0` on iOS and Mac
  Catalyst, `true`/`false` on Android and *Is Element Selected* on Windows; a slider `30%` or `0.3`. The normalizer is one tested table (§8) and is the same for
  both apps.
- **PO7. Both renderers' registries.** A port renders with whichever registry it chooses; D2 shows that, on Windows,
  XAML, Reactor direct and Reactor Controls expose identical records, so the oracle doesn't need to know;
  the same holds on iOS, Mac Catalyst and Android (D4–D6). The normalizer carries the platforms' own
  differences, which are the same for both apps: a check box is a switch on iOS and a button on Mac Catalyst, both
  with `value` `1`/`0`; a slider reads `30%` on iOS and `0.3` on Mac Catalyst, and on Android only a raw progress (so a slider's value is compared
  by pixels there, not by PO2).

### 3.4 Pixels (PX)

- **PX1. Capture the app, not the desktop.** iOS and Android: the device screenshot, status bar normalized (PX2).
  Mac Catalyst: the app window's element screenshot (S6: 0 px across idles and relaunches; the full screen carries the
  menu-bar clock and the window's activation tint, S6b). The window can't be resized on the hosted runner (`macos:
  adjustWindow` needs an Accessibility grant for WebDriverAgentMac, which the image doesn't give, ⟨CI-3⟩); its default
  size (1024x679 on the 1024x768 display) is recorded and must be equal for both apps. Windows: the harness launches
  the app itself and attaches WinCore to its window by handle (`appTopLevelWindow`, A2), then captures the top page's
  content element (S2), never the window's rectangle (S7). The window's title bar and frame are chrome: the title's
  text is compared by PO4, its pixels aren't.
- **PX2. Normalize the status bar at the source.** iOS: `xcrun simctl status_bar <udid> override --time 9:41
  --dataNetwork wifi --wifiBars 3 --cellularBars 4 --batteryState charged --batteryLevel 100` (cleared after). Android:
  System UI demo mode (clock 1200, battery 100, wifi 4, notifications hidden; exited after). A residual status-bar
  difference is masked structurally (PX4). With them, iOS and Android relaunches are pixel-identical (S4, S5b);
  without, the clock alone differs (S3, S5).
- **PX3. A deterministic input mode.** S8's focus rectangle followed `windows: launchApp`; the harness never uses it
  (each flow launches the app anew and attaches, PX1, PF6), and before every checkpoint on Windows it moves the
  pointer to a fixed point of the window's title bar (no click) *(that this is enough is measured in 5-1, with the
  focus rectangle's 1,668 px as the oracle's positive control)*. On every platform the
  keyboard is dismissed before a checkpoint unless the flow declares it part of the screen.
- **PX4. Structural masks**, the same for both apps, declared by the harness per platform: the caret (the focused
  text input's rectangle, from its id, when one is focused: S1's 19 px), the home indicator, and any status-bar
  residue the override leaves (none on iOS, S4; on Android a status-bar icon that API 37's demo mode doesn't freeze,
  S10b, so Android masks its status bar band, from the driver's reported system-bar insets), and Android's
  text-selection handle beside a focused input (S5b).
- **PX5. Declared masks** (dynamic data) are by AutomationId on the checkpoint (`Checkpoint("home",
  Mask("hour_0", "hour_1"))`), never by coordinates, so they follow layout. Each needs a reason in the flow; a
  masked element's text is still compared by PO2 unless the mask says `textToo`, which then needs a
  `differences.md`-style reason. The report draws every mask.
- **PX6. The diff.** Both images must have the same size (else fail). A pixel differs when any channel differs by
  more than `tol` (per platform, calibrated; antialiasing noise); the checkpoint passes when, outside the masks, (a)
  the differing pixels are at most `maxPct` of the unmasked area **and** (b) the largest 8-connected cluster of
  differing pixels is at most `maxBlob` pixels. (b) catches a small real change (a 1-px border, a glyph) that (a)
  alone would average away.
- **PX7. Thresholds are per platform, from calibration** (§4), stored in `parity/thresholds.json` with the
  calibration's run id; a flow may tighten them, never loosen them without a `differences.md` entry.
- **PX8. Same pixels from the same build.** The original against itself, at every checkpoint, must be under the
  thresholds with margin (§4's rule), else the checkpoint is unstable and the run fails as *unstable original*
  (a harness or app determinism defect to fix, not to threshold away).
- **PX9. Masked area is bounded.** A checkpoint whose masks cover more than 25 % of the image fails as
  *over-masked*: such a screen is compared by its text and state, and its pixels by a dedicated flow that freezes the
  dynamic data (where the app allows it without a patch) or by an approved difference.

### 3.5 Originals, patches and builds (PA)

- **PA1. Submodules, one per source repository**, at `parity/originals/<repo>` (`maui-samples`, later `eShop` and
  BaristaNotes' repository), each at a pinned SHA, `shallow = true` in `.gitmodules`. An app names its project inside
  one (`parity/apps/calculator/app.json`: `"original": "originals/maui-samples/11.0/Apps/Calculator/src/Calculator/Calculator.csproj"`).
  The repo's own builds and CI never initialize them; only the parity workflow does (`git submodule update --init
  --depth 1 parity/originals/<repo>`).
- **PA2. The patch** is `parity/apps/<app>/original.patch`, applied with `git apply --check` then `git apply` to a
  **copy** of the app's directory under `artifacts/parity/<app>/original-src` (the submodule's checkout is never
  modified). It may only add `AutomationId` attributes to existing XAML elements, set `AutomationId` on views created
  in C# (one assignment per view, no other statement), and add `AutomationId` to pages, Shell items and toolbar items.
- **PA3. The patch proves itself.** `patch-check` strips every `AutomationId="…"` attribute and every
  `.AutomationId = "…";` assignment the patch added from the patched files and requires them byte-identical to the
  originals; it also requires every id to be unique per page and to match `^[a-z][a-z0-9_]*$`. It runs in the
  harness's unit tests (a fixture patch with a smuggled `Margin` change fails it) and in CI before any build.
- **PA4. The same build for both.** The original builds with the fork's SDK and workload and
  `-p:MauiVersion=<the fork's MauiVersion>` (11.0.0 today, A1), the same configuration (Release in CI, Q-2), the same
  RIDs, `-p:EmbedAssembliesIntoApk=true` on Android, `-p:WindowsAppSDKSelfContained=true` and unpackaged on Windows
  (A2), signing as the harness sets it. Build properties only: a source patch for a build concern violates PA2.
  The report records both apps' build properties, and any difference between them fails the run.
- **PA5. The patch is reviewed** like code: it is in the app's PR, `patch-check` green, with a screenshot pair
  (unpatched vs patched launch screen, PA6) in the PR.
- **PA6. The patch's pixel check.** The unpatched and patched originals' launch screens are compared under PX (they
  can't run a flow without ids, so this covers the first screen only); a difference fails. AutomationId isn't
  visual, so this is a control on the build, not the patch. Nor is it spoken: Android maps it to the resource id,
  not the content description (D5), and Apple to the accessibility identifier, which VoiceOver doesn't read.
- **PA7. Upgrading an original** moves its submodule SHA in its own PR: re-apply the patch (a conflict is resolved and
  re-reviewed), recalibrate, rerun the controls.

## 4. Threshold calibration

1. **Noise.** For each platform, run every flow of the control app **original against original** `N = 10` times on
   the CI host (fresh sessions, fresh launches), collecting for every checkpoint the per-pixel maximum channel delta
   and the differing-pixel count and largest cluster at each tolerance 0–32.
2. **Pick `tol`**: the smallest tolerance at which at least 99 % of checkpoints show 0 differing pixels outside the
   masks; if none up to 32, the platform is unstable (PX8) and calibration fails.
3. **Pick `maxPct` and `maxBlob`**: 2 × the maximum observed over all runs and checkpoints at that `tol`, with floors
   of 0.01 % and 4 px, so zero noise doesn't mean zero tolerance for a single antialiased edge.
4. **Check against the mutants.** The pixel mutant (§5.3) must exceed **both** thresholds by at least 4 × on every
   platform; if the noise ceiling and the mutant's signal are closer, the oracle can't tell them apart and
   calibration fails (the fix is better normalization, not a different threshold).
5. **Record** `parity/thresholds.json` (`{platform: {tol, maxPct, maxBlob, runId, date, drivers}}`) and the noise
   table in the calibration report. Recalibrate when a driver, runner image, simulator runtime or MAUI version
   changes, and monthly on a schedule (the run fails if the thresholds it would set differ from the recorded ones
   by more than 2 ×: drift is investigated, not absorbed).

## 5. The controls (the gate's tests)

### 5.1 The control apps

Calculator (A4) is the first control: deterministic, one page, text, buttons, enabled state, pixels. WeatherTwentyOne
(A5) adds what Calculator can't: navigation between tabs (phone) or flyout items (desktop), a Settings page with radio
buttons, and dynamic data that needs declared masks. Both are patched (PA2) for the controls; the same patches serve
the phase-6 ports.

### 5.2 Positive controls

| Control | Run | Must |
|---|---|---|
| PC1 | Calculator original vs itself, every flow, four platforms | 100 % of checkpoints pass on text, state, navigation and pixels; 0 differences used; every checkpoint's pixel noise under PX8's margin |
| PC2 | WeatherTwentyOne original vs itself (Home, Favorites, Settings; never Map's WebView) | as PC1, with its declared masks; the mask budget PX9 respected |
| PC3 | The patch: unpatched vs patched launch screen, both apps, four platforms | pixel-identical within the thresholds (PA6); `patch-check` green |
| PC4 | The harness's headless tests (§5.4) | green |

### 5.3 Negative controls (mutants)

Each mutant is a patch on top of the AutomationId patch, built as the "port" and run against the unmutated original.
Each must fail **its own oracle with the other three disabled** (oracle ablation, `--oracles text` etc.), on every
platform; the pixel mutant must also pass the other three (it is invisible to them).

| Mutant | Change | Must fail |
|---|---|---|
| NC-text | Calculator: the `C` button reads `AC` | text (PO2) |
| NC-state | Calculator: the `%` button starts disabled | state (PO3) |
| NC-nav | WeatherTwentyOne: the Favorites tab shows the Settings page (the `ShellContent` swapped) | navigation (PO4) |
| NC-pixels | Calculator: one button's corner radius or a 1-px margin change, nothing else | pixels (PX6), and passes text, state, navigation |
| NC-missing-id | Calculator: one button's AutomationId removed | text (a missing id, PO2) |
| NC-mask | WeatherTwentyOne: a masked element's text changes, unmasked text elsewhere unchanged | passes pixels (masked), fails text (PX5: masks don't hide text) |

### 5.4 Headless tests (`tests/Reactor.Parity.Tests`), with the mutant each must catch

| Test | Oracle | Mutants |
|---|---|---|
| Diff engine | identical images → 0; one pixel over `tol` → 1, under → 0; a change inside a mask → 0, the same change outside → counted (positive control); a 3x3 cluster → `maxBlob` 9; size mismatch → fail | a comparator that returns equal; mask applied after counting; 4-connectivity |
| Thresholds | the PX6 verdict at, just under and just over `maxPct` and `maxBlob`; both must hold | `or` for `and`; `<` for `<=` |
| Calibration | synthetic noise tables → the documented `tol`, `maxPct`, `maxBlob`; noise above the mutant floor → calibration fails | floors dropped; the 4 × separation not checked |
| Normalizer | each driver's attribute set (recorded from the probe's page sources) → the neutral record; unknown attribute shapes fail loudly | a switch's `0` read as true; a missing `enabled` read as true |
| Observation compare | missing id, extra id, changed text, changed state, changed nav signature: each the one failing oracle; NFC-equal strings equal | an extra id ignored; trimming |
| differences.md | an entry covering a difference passes it; a stale entry fails; an entry without approval is rejected | stale entries ignored |
| patch-check | the real patch passes; a smuggled attribute, a removed line, a duplicate id each fail | a check that only greps added lines |
| Error taxonomy | each recorded driver error → infrastructure or assertion (§7); an unknown error → assertion | unknown errors retried |
| Gate verdict | cardinality (every app × platform × flow × checkpoint once), no unlisted skip, exit codes agree | a missing platform passes |

## 6. CI

`.github/workflows/parity.yml`, triggered by pull requests touching `parity/**`, `tools/Reactor.Parity/**`,
`tests/Reactor.Parity.Tests/**` or the workflow, by a nightly schedule against the fork's `main` (once ports exist,
also by `src/Reactor.Maui/**`), and by dispatch (`app`, `platforms`, `mode: run|calibrate|controls`).

| Job | Runner | Does |
|---|---|---|
| `headless` | `ubuntu-latest` | `tests/Reactor.Parity.Tests`; `patch-check` for every app |
| `build-apple` | `xcode-27` | submodules; the maui workload; Xcode 27.2 selected as `maui.yml` does; both apps (and the mutants in `controls` mode) for the iOS simulator, Mac Catalyst and Android (APK); artifacts |
| `ios` | `xcode-27` | the hermetic Appium (PH2), WDA (K5), an iPhone 18 Pro on iOS 27.2 booted, the status bar overridden (PX2); `run`; the report fragment |
| `maccatalyst` | `xcode-27` | WDA-Mac prebuilt, `automationmodetool enable-automationmode-without-authentication`, the runner agent's network dialog cleared before the session (S11), the window's default size recorded (PX1); `run` |
| `android` | `ubuntu-latest` | KVM, `reactivecircus/android-emulator-runner` (API 35 `google_apis` x86_64, `pixel_7`, 4 cores, 4 GB, animations off), `hide_error_dialogs`, a settle loop that clears the launcher's ANR, demo mode; `run`; the emulator killed by the harness and the step bounded (S10) |
| `windows` | `windows-latest` | the maui workload; both apps self-contained, unpackaged, x64; the runner's console minimized; each flow launches the app and attaches WinCore by handle (A2); `run` |
| `report` | `ubuntu-latest` | merges the fragments, renders the HTML, writes the job summary, applies the gate verdict (§9) |

**Fallback for Android** (and for Mac Catalyst if S11 can't be handled on the runner): `parity/run.sh android` on this Mac's `emulator-5560` under the lock, the same harness and
thresholds calibrated on that emulator, the report attached to the PR by hand and named as local evidence.
**Cost** (the probe, Debug): the Apple job 61 min for three iOS and two Mac Catalyst sessions (Mac2's slow lookups dominate: 19 min for the probe's 120 lookups and four phases), Windows 17 min including five sample builds ⟨CI-5⟩; a parity run's cost scales with lookups, so the harness reads the page source once per checkpoint (one call) instead of one lookup per id (PO1). **Caching**: the npm cache for Appium and the drivers; NuGet as the
repo's workflows do; no cached app builds (the build is part of what's compared).

## 7. Flakes

- **PK1. Two error classes.** *Infrastructure*: the server not listening, a session that can't be created, WDA,
  WDA-Mac or the UiAutomator2 server failing to start or dropping, an emulator or simulator offline, an install that
  fails, a driver 5xx whose message is on the harness's list of known infrastructure signatures, a workload or
  package restore failing with a feed 5xx (seen: CI-7 to CI-9, every job), and **a foreign system window over the app**
  (S11, S12), which the harness checks before every step and checkpoint (Android: `dumpsys window` `mCurrentFocus`
  is the app; Mac Catalyst and iOS: the app is frontmost and no system alert is in the source; Windows: the attached
  window is the foreground window) and, where it can, dismisses once before classifying. *Assertion*:
  everything else, including an element not found, an `Expect` failing, an unsettled checkpoint, an app crash and
  any comparison failure. An error not on the infrastructure list is an assertion.
- **PK2. Retries only for infrastructure**, at most 2 per flow per platform, each from a fresh session and a fresh
  launch, never resuming mid-flow. An assertion failure is never retried, and a flow that needs a retry to pass is
  marked *passed after retry* in the report.
- **PK3. The ledger.** Every retry appends a row to `parity/flake-ledger.md` (date, run, app, platform, flow,
  step, class, signature, outcome). A signature seen 3 times in 30 days gets a root-cause entry (fixed, upstream
  issue, or a documented runner limitation with the owner's acceptance) before the next gate.
- **PK4. No quarantine of assertions.** A flaky comparison is an unstable checkpoint (PX8) or a real nondeterminism
  in the port; both are fixed, never skipped. A platform that can't run (S10's fallback) is a documented gap, not a
  skip.

## 8. Per-driver table (the harness's adapters)

| | iOS (XCUITest) | Android (UiAutomator2) | Mac Catalyst (Mac2) | Windows (WinCore) |
|---|---|---|---|---|
| Find by AutomationId | `accessibility id` (D4) | `id` (the resource id; **not** `accessibility id`, D5) | `accessibility id` (0.5–1.4 s each, D6) | `accessibility id` (D1) |
| Text | `label`; entries `value` | `text` | `label`; entries `value` | `Name`; entries `Value.Value` |
| Enabled | `enabled` | `enabled` | `enabled` | `IsEnabled` |
| Checked / toggled | `value` `1`/`0` (switch and check box) | `checked` | `value` `1`/`0` | W3C *Is Element Selected* |
| Page id | the page's AutomationId | the page's resource id | the page's AutomationId | the page's AutomationId (`Custom`) |
| Back | W3C *back* | the Back key | the navigation bar's back button (no W3C *back*) | `NavigationViewBackButton` |
| Screenshot | device, status bar overridden | device, demo mode | window element, default size | page element |
| Relaunch | `terminateApp`/`activateApp` | `terminateApp`/`activateApp` | `macos: terminateApp`/`activateApp` | a new session (S8) |
| Theme | `mobile: setAppearance` *(5-1)* | `cmd uimode night` *(5-1)* | system appearance *(5-1)* | the app setting or system theme *(5-1)* |

## 9. The gate

Phase 5 passes when, **in CI** (P-8; Android by the fallback if S10 says so):

1. `headless` green; `patch-check` green for Calculator and WeatherTwentyOne.
2. Calibration has run on all four platforms (N = 10) and written `parity/thresholds.json`; the separation rule (§4.4)
   holds on every platform.
3. PC1–PC3 pass on all four platforms, in **gate mode**: every app × platform × flow × checkpoint present exactly
   once, no skip outside the inventory, the report's verdict and the job's exit code agree.
4. NC-text, NC-state, NC-nav, NC-pixels, NC-missing-id and NC-mask each fail as §5.3 requires, on all four
   platforms, with the oracle ablation.
5. The report for (3) and (4) is attached to the PR, readable (§11).
6. The *(to measure in 5-1)* premises are confirmed or the design revised: D7's slider value on Windows, S11's
   dialog handling on Mac Catalyst, K5's WDA prebuild (or cache), PX3's input-mode reset, §8's theme rows; and K6
   (attaching to the simulators' running WDA locally) if the local fallback is used.
7. pr-review (both families) and verification rounds as for every phase.

## 10. How phases 6–8 plug in

### 10.1 Directory layout

```
tools/Reactor.Parity/                 the harness (PH1)
  appium/package.json, package-lock.json, drivers.json
tests/Reactor.Parity.Tests/           headless tests (§5.4)
parity/
  README.md                           how to run, add an app, calibrate
  thresholds.json                     per-platform thresholds (§4)
  flake-ledger.md                     PK3
  run.sh                              local runs under the lock (PH5)
  originals/<repo>/                   git submodules (PA1)
  apps/<app>/
    app.json                          projects, bundle ids, build properties, idioms, the mutants
    original.patch                    AutomationIds only (PA2)
    flows/*.cs, Flows.csproj          the flows (PF1)
    differences.md                    approved differences (PO5)
    port/                             the Reactor port (phase 6+), a normal project
    mutants/{text,state,nav,pixels,missing-id,mask}.patch   control apps only
artifacts/parity/<run>/               (git-ignored) builds, screenshots, report.html, report.json
```

### 10.2 Adding an app (phases 6–8)

1. Add the submodule (or reuse `maui-samples`) and `app.json`.
2. Write the patch; `patch-check`; PC3 for it.
3. Write the flows against the original: every screen, the main interactions, theme changes, rotation or resize,
   back navigation (the plan's bar). PF7 validates them on the original.
4. Run the original against itself on four platforms (its PC1); declare masks where needed; the thresholds are the
   platform's, unless the app's noise exceeds them, which is a PX8 finding.
5. Write the port in `parity/apps/<app>/port`, with the same AutomationIds.
6. Run original vs port. Every difference is fixed in the renderer (with a fixture that fails without the fix) or
   entered in `differences.md` for approval. Never worked around in the app.
7. The app's parity report is its phase's gate evidence.

### 10.3 Hooks for phase 6's other measures

The harness records per flow: launch-to-first-id time (the first checkpoint's id found), each step's latency, and
the device's memory figure where the driver exposes it (`mobile: getPerformanceData` on Android, *(5-1)* elsewhere).
Phase 6 designs the startup, memory and scrolling comparison on these; phase 5 only records them.

### 10.4 The apps

| Wave | App | Original | Notes |
|---|---|---|---|
| 1 | Calculator | maui-samples `11.0/Apps/Calculator` | also the first control |
| 1 | WordPuzzle | maui-samples `11.0/Apps/WordPuzzle` | a timer and `Random` (A6): masks, or a seed through a launch argument if the app has one (else a difference) |
| 1 | DeveloperBalance | maui-samples `11.0/Apps/DeveloperBalance` | `davidortinau/BalanceReactor` is a reference for the port's author, never an oracle |
| 1 | WeatherTwentyOne | maui-samples `11.0/Apps/WeatherTwentyOne` | also the second control; Map's WebView excluded (network) |
| 2 | PointOfSale | maui-samples `11.0/Apps/PointOfSale` | charts and a barcode scanner (camera: excluded) |
| 2 | BaristaNotes | ⟨its repository⟩ | Q-7 |
| Capstone | eShop ClientApp | `dotnet/eShop` `src/ClientApp`, mock services | Q-8 |

## 11. The report

`artifacts/parity/<run>/report.json` (schema `parity-report/1`, versioned) and `report.html` rendered from it, plus a
TAP file for CI's summary.

- **Header:** the run (commit, workflow run, date), the apps' build properties side by side (PA4), the host, device,
  runtime, Appium server, drivers and client versions, the thresholds used and their calibration run.
- **Matrix:** app × platform, each cell `passed / failed / passed after retry / not run`, linking to its section.
- **Per flow and checkpoint:** a row per oracle (text, state, navigation, pixels) with the verdict; for a failure, a
  table of the differing ids (original's value | port's value); for pixels, three images side by side, **original |
  port | diff** (the diff as a heat map over a dimmed original, masks hatched and labeled with their reasons), the
  numbers (`differing px`, `%`, `largest cluster`, the thresholds), and a click-to-toggle overlay.
- **Differences used**, each with its `differences.md` entry; **stale entries**; **retries** (PK2) with their ledger
  rows; **masks** with their area.
- Images are PNG files beside the HTML (no base64 inlining), so a run's report is a directory artifact.

## 12. Questions (each with a recommendation)

- **Q-1. Which first app?** *Recommended:* Calculator for text, state and pixels, WeatherTwentyOne for navigation and
  masks (A4, A5). Calculator alone can't exercise the navigation oracle; WeatherTwentyOne alone is too dynamic to
  calibrate the pixel oracle first.
- **Q-2. Debug or Release for gated runs?** *Recommended:* Release for both apps in CI (what users run; trimming and
  AOT differences are part of parity), Debug allowed locally. Release builds weren't measured here (Debug Calculator:
  39–94 s per platform, A3); if Release pushes the jobs past their limits, Debug in PR runs and Release nightly.
- **Q-3. Which MAUI version for the originals?** *Recommended:* the fork's (11.0.0, A1) through `-p:MauiVersion`,
  so a difference is never MAUI's own between versions; bump the fork to the samples' 11.0.20 as a separate change
  with its own gate, not inside phase 5.
- **Q-4. The image library.** *Recommended:* a managed PNG decoder and encoder (`StbImageSharp` 2.30.16, public
  domain, and `StbImageWriteSharp`), no native dependency on any runner. ImageSharp's split licence and SkiaSharp's
  native assets per OS are avoidable costs.
- **Q-5. Android in CI.** *Recommended:* `ubuntu-latest` with KVM if S10 shows boots under 5 minutes and no
  infrastructure failure in 10 calibration runs; otherwise this Mac's `emulator-5560` as the gate's Android
  evidence, with the hosted job kept as a diagnostic.
- **Q-6. WinCore or the legacy Windows driver?** *Recommended:* WinCore (K2: the legacy driver doesn't run on
  Appium 4 and needs an unmaintained WinAppDriver). WinAppDriver's presence on the image (H3) is not a reason.
- **Q-7. BaristaNotes' original.** `davidortinau/BaristaNotes` is MIT-licensed and active (updated 2026-12-10); it
  carries an Aspire configuration, so it may expect a backend. Whether it builds on MAUI 11 and runs without one is
  unchecked. *Recommended:* characterize it at the start of phase 7, like A1–A3 here; it doesn't block phase 5.
- **Q-8. eShop's mock mode.** `dotnet/eShop` (MIT) `src/ClientApp/Services/Settings/SettingsService.cs` defaults
  `UseMocks` to `true` (a preference), so mock mode needs no patch. *Recommended:* run it as shipped, with the
  preference reset per flow (PF6); characterize its build on MAUI 11 at the start of phase 8.
- **Q-9. Real VoiceOver and TalkBack.** The plan's earlier note put them in phase 5. Appium reads the accessibility
  tree (what a screen reader would be given) but not what VoiceOver or TalkBack announce. *Recommended:* compare the
  accessibility tree's labels, hints and traits as a fifth oracle in phase 6 (the harness collects them already,
  PO1), and keep spoken-output verification as a PENDING-MANUAL check per port.
- **Q-10. Where do flows live?** *Recommended:* next to the app (`parity/apps/<app>/flows`), compiled by a small
  project per app against the harness's flow API, so an app's PR carries its flows, patch, port and differences
  together.
- **Q-11. Mac Catalyst window size.** `macos: adjustWindow` fails on the hosted runner (no Accessibility grant for
  WebDriverAgentMac, ⟨CI-3⟩). *Recommended:* accept the default size (1024x679), record it, and fail a run where it
  differs between the two apps; resize flows (the plan's "resize") run on Windows in CI and on Mac Catalyst only
  locally, where the grant can be given once.
- **Q-12. The Mac Catalyst entry difference (D8).** *Recommended:* reproduce it as a device fixture (both typing
  orders, both registries) before phase 6; if it is Reactor's, fix it in the renderer with that fixture (the plan's
  rule), not in the harness.
