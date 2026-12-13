# MAUI integration-1: 4f-3, 4g-3 and the flake fixes on one head (2026-12-13)

`maui/integration-1` combines the three gated lines stacked on #30 (`maui/phase-04fg-merge`), so every line has every fix and phase 5 (the parity harness) starts from one head. No gated branch was rewritten: the branch starts at 4g-3's head and takes the other two lines as `--no-ff` merge commits.

| Step | Commit | What |
|---|---|---|
| base | `d00b3b5f5` | #35 `maui/phase-04g3-carousel` (4g-3, with #32 4g-2 below it) |
| merge 1 | `ede9992ad` | #34 `maui/phase-04f3-wrappers` @`3f116b4ca` (4f-3, with #31 4f-2 below it) |
| merge 2 | `d12eb9d21` | #33 `maui/flake-fixes` @`ac4f9d35c` |
| trigger | `7db0f9d08` | `maui-windows.yml`: `maui/integration*` pushes run the Windows gate (temporary) |

All three lines contain #30's head `04da98a1f` (#30 moved past `d286bbbc` with the 90-minute macOS limit; #33's 150 minutes supersedes it). The merge base of every pair is `04da98a1f`.

## Conflicts: 5 files, 7 hunks

| # | File | Hunk | Resolution | Why |
|---|---|---|---|---|
| 1 | `.github/workflows/maui-windows.yml` | push `branches` and their comments | The union: `main`, `maui/phase-04g*`, `maui/phase-04fg*`, `maui/phase-04f2*`, `maui/phase-04f3*`, with every side's TEMPORARY comment; then `maui/integration*` added (commit `7db0f9d08`) | Every temporary trigger is kept until its line reaches main; the integration branch needs its own |
| 2 | `.github/workflows/maui-windows.yml` | `workflow_dispatch` inputs | Both: 4g-2's `display_scale` (and its step, which merged cleanly) and 4f-2's `interop` (its `-Interop` argument and `INTEROP` env merged cleanly) | Independent inputs; 14 inputs in all; GitHub accepted the `gate=true` dispatches of this file. The path filters (4f's `Reactor.Wrappers.*`, `Reactor.Maui.Wrappers.Tests`) merged cleanly |
| 3 | `docs/specs/902-maui-feature-inventory.md` | HybridWebView, TitleBar, Map rows | HybridWebView ✅ (4f-2), TitleBar ✅ (4g-2), Map 🟡 4f-3 (the generated wrapper) | Each line's own row is the newer one; the other side still had the pre-phase placeholder |
| 4 | `docs/specs/902-maui-feature-inventory.md` | Toast/Snackbar, Android back rows | Toast/Snackbar 🟡 4f-2 (4f); Android back from 4g-2 (with the Windows title bar's back button) | As above: 4f's side had the old Android-back text, 4g's the old Toast placeholder |
| 5 | `tests/Reactor.Maui.Tests/MatrixCases.cs` | property-matrix rows | Both: 4g-2's six `TitleBarElement` rows, then 4f-2's three `HybridWebViewElement` rows | Different element types at the same insertion point; every row names its own test |
| 6 | `.github/workflows/maui.yml` | the Mac interop leg's command | 4f's filter (`XamlHost_Libraries\|Services_TwoWindows\|Behaviors_Toolkit\|Alerts_Toolkit\|Wrappers_`), preceded by #33's copy of the suite's log, segments and hang samples into `artifacts/device-tests/suite/` | #33 changed the lines around the filter, 4f the filter; both kept. #33's 150-minute limit, build heartbeat and binlog upload merged cleanly, as did 4f's wrapper-generator headless step and package check |
| 7 | `tests/Reactor.Maui.DeviceTests/windows-skips.tsv` | appended rows | Both: 4f's five rows (`Behaviors_Toolkit_StatusBar`, `Alerts_Toolkit_Toast`, `Alerts_Toolkit_Snackbar` ×2, `Wrappers_Map`) and #33's four (`CollectionView_Released_ContentLeavesItsCells` ×2, `CollectionView_Nested_InnerListsLeaveTheOuterRows` ×2) | Disjoint fixtures; every row keeps its class (`not-applicable`) and reason |

No test, skip row or fix was dropped. `ItemsHandlers.cs`, `ReactorRoot.cs`, `README.md`, `CHANGELOG.md`, `run.sh`, `run.ps1`, `Fixtures.cs` and `MauiProgram.cs` merged without conflicts; the semantic checks below cover them.

## Non-conflicting interactions checked

Files more than one line changed since `04da98a1f`: 4f ∩ 4g, 13 files (the workflow, `CHANGELOG.md`, spec 902, `Factories.cs`, `MauiHandlers.cs`, `PageHandlers.cs`, the README, the benchmark project, `Fixtures.cs`, `run.ps1`, `windows-skips.tsv`, `LookInventoryTests.cs`, `MatrixCases.cs`); #33 ∩ 4g, 5 (`CHANGELOG.md`, `ItemsHandlers.cs`, the README, `Fixtures.cs`, `windows-skips.tsv`); #33 ∩ 4f, 6 (`maui.yml`, `CHANGELOG.md`, the README, `Fixtures.cs`, `MauiProgram.cs`, `windows-skips.tsv`). 4f-3 doesn't touch `ItemsHandlers.cs`; 4g-3 and #33 don't touch `ReactorRoot.cs`, `Slots.cs` or the descriptors.

1. **`ItemsHandlers.cs`: #33's cell hold and release against 4g-3's carousel.** The two sides change different members. #33: `ItemsHost.UnmountAll` (each cell's content released by native handle, then unmounted, its held `Shell` dropped), `ItemsHost.Hold`, `CellContent`, `NativeCell` (bounded walk, `MaxDepth` 4, stops at a `UICollectionView`), `ReactorCell.Shell`, `ReactorCell.Render` (a cell bound after the unmount releases its content; otherwise it is held before the template runs), `SlotRoot`'s `inCell` and its release at `Unmount`. 4g-3: `ReactorCarouselView` (`Owners`, `MappingCurrentItem`, `Publishing`, the Windows-only `CarouselHandlerBinding` in `OnParentSet`), the carousel handler's mount (`declaredItem`, `KeepScrollOffset` on Windows, `RequestedIndex`), its Windows-only `CanUpdate` and `Unmount` (`Controller.Retire()`, then the port's `Dispose`, then `Host.UnmountAll()`).
   - **Carousel cells on iOS and Mac Catalyst.** The carousel renders through the same `ItemsHost` and `ReactorCell`, so #33's hold covers its cells too: MAUI's CV2 carousel cells are `UICollectionViewCell`s, which `NativeCell.Find` stops at. This was already so at #33's own head (the carousel existed on #30); 4g-3 changes nothing in the cell path on Apple. The hold keeps the native cell alive while the list is mounted and doesn't change UIKit's reuse, so the Apple port's reads of the visible cells and the page scroller (`Sample()`) see the same cells.
   - **Unmount order.** `CarouselViewHandler.Unmount` retires the controller and disposes the port first, then `Host.UnmountAll()` takes each cell's content out of its cell (Apple) and unmounts it. A cell MAUI binds after that sees `Stopped` and releases its content instead of rendering. The port is gone before any content moves, so no port callback sees half-released cells.
   - **4g-3's remount** (a runtime `Loop`, spacing, or a looping carousel's peek change; `CanUpdate` is `#if WINDOWS`) is an unmount plus a mount: the old view's `UnmountAll` runs #33's release, which on Windows only calls the test hook (`CellContent.Release` is a no-op there; `Hold` and `NativeCell` are compiled for iOS and Mac Catalyst only). No Apple remount exists.
   - **`Publishing`.** `Host.Sync` inside `Publishing` can make MAUI bind cells synchronously; `ReactorCell.Render` then calls `Hold` (Apple), which only reads `superview` and `isKindOfClass:` by handle: no re-entry into the controller.
   - **Empty view.** The carousel has no header, footer or empty slot (`SlotRoot` is the collection view's only), so #33's `inCell: false` empty-view wrapper fix doesn't reach it.
2. **4f-3's slot and template child roots against #33's hold.** #33's mitigation covers Reactor's own lists (`ItemsHost`'s `ReactorCell`s and `SlotRoot`s), including any wrapper content rendered inside them: the cell boundary is the `ReactorCell`, whose content is held while mounted and released at teardown whatever it contains. 4f-3's `[WrapTemplate]` views (`TemplateView`, child roots of the wrapper's node) are not `ReactorCell`s, so neither `ItemsHost.Hold` nor `CellContent.Release` sees them. Their content would sit in a MAUI `TemplatedCell2` only if a generated wrapper put a `[WrapTemplate]` on a MAUI `ItemsView` subclass (its `ItemTemplate`) on iOS or Mac Catalyst. 4f-3's `View`/`IView` slots are not affected: an `ItemsView`'s `Header`, `Footer` and `EmptyView` are `object` members, which the generator doesn't surface as view slots. None of 4f-3's validated wrappers uses `[WrapTemplate]` on an `ItemsView` (no device fixture uses `[WrapTemplate]`; it is covered headlessly by `WrapperEngineTests`). This exposure is 4f-3's own, not created or widened by the merge; the MAUI README's wrapper section documents the limit. **Follow-up (not a merge defect):** `[WrapTemplate]` on an `ItemsView` subclass. The fix must cover both halves of #33's mitigation for `TemplateView`s: the hold of each realized native cell while the wrapper is mounted, and the release of their content from the cells at teardown (`TemplateHost.Stop` and `Retire`).
   - **Rebinds and epochs.** 4f-3's `MountEpoch` sums the roots' `RebindGeneration`; `ReactorCell.Render(rebind: true)` still uses `RenderRebind`, unchanged by #33, so a recycled cell's posted reports (`HandlerContext.Report`, HybridWebView's raw messages) are dropped across a rebind as 4f-3 intends. #33's release happens before `cell.Unmount()`, so behaviors (4f-2) still detach at the unmount, after the content has left its native cell; detaching doesn't need the native hierarchy.
   - **`ElementRef<T>` relaxed to any class** (4f-3): neither 4g-3 nor #33 adds an `ElementRef<…>` use, and a relaxed constraint admits every existing one; the Release builds compile them all.
3. **AB32's handler binding (4g-3) against 4f-3's slots.** `CarouselHandlerBinding` (Windows only) watches the carousel's `Parent` (a Controls parent's `HandlerChanging`, a direct layout's `HandlerChanged` through `ReactorBridge`). A carousel in a generated wrapper's `View` slot gets the wrapped control as its parent when the control makes it a logical child, and the binding works as for any Controls parent. Where a third-party control doesn't set the parent, the binding never runs and AB19's missing-handler error remains; that only matters without `UseReactor()` (with it, MAUI's registration gives Reactor's handler anyway). Nothing in #33 runs on Windows here.
4. **The workflows.** `maui.yml`: the build-and-test job has #33's 150 minutes, heartbeat and binlog, and 4f's wrapper headless step and package check; the Mac device job keeps 4f's interop filter and #33's suite artifact copy. `maui-windows.yml`: the interop step (`Behaviors_Toolkit|Alerts_Toolkit|Wrappers_`, `-Interop -ReportName windows-interop`) and the `display_scale` step coexist; the push matrix's characterization still runs only for `maui/phase-04g*`, so `maui/integration*` pushes run the default suite, as the other temporary triggers do.
5. **The test apps.** `MauiProgram.cs` has #33's `MarshalManagedException` logger (iOS, Mac Catalyst) and 4f-2's `UseMauiCommunityToolkit(SetShouldEnableSnackbarOnWindows)`; `Fixtures.cs` registers #33's `CellReleaseFixtures` and `SupervisorFixtures`, 4f's `Interop2Fixtures`, and 4g's Windows characterizations, desktop and carousel fixtures, each once. #33's `run.sh` (the supervisor) passes `ReactorInterop` through unchanged, so the interop legs build as before.
6. **Docs.** `CHANGELOG.md` and the MAUI README hold every line's entries and sections once; spec 902's rows are per line (conflicts 3 and 4) and the auto-merged rows (CarouselView, window properties, multi-window, behaviors, the wrapper generator, hot reload) are each side's newest.

## Evidence

All at `7db0f9d08` (the merges plus the trigger; the code is unchanged after it, this report is docs only).

### Builds and headless (Mac, clean bin/obj)

- `dotnet restore Reactor.Maui.slnx -p:Configuration=Release`, then `dotnet build Reactor.Maui.slnx --no-restore -c Release -m:2` (at background QoS; `NuGetAudit=false`, `RestoreIgnoreFailedSources=true`: api.nuget.org is unreachable from this Mac, every package came from the global cache): **0 warnings, 0 errors** (85 min on a loaded Mac).
- `dotnet test tests/Reactor.Maui.Tests --no-build -c Release`: **2,703 / 2,703**; `Reactor.Maui.Engine.Tests`: **92 / 92**; `Reactor.Maui.Wrappers.Tests` (with the WinUI corpus byte-identity, `WinUICorpusTests`): **149 / 149**.
- **No test lost** (`--list-tests` at every head, each built Release): `Reactor.Maui.Tests` lists 2,416 at the base `04da98a1f`, 2,560 at 4g-3, 2,513 at 4f-3, 2,420 at #33 and **2,661 at integration-1 = 2,416 + 144 + 97 + 4**. Integration-1 lists every test of the three parents except the three 4g-3 retired with the fallback (`CarouselFallbackLoadTests` ×2, `CarouselPositionTests.M1_WithoutAPort_…`), which 4g-3 doesn't list either, and nothing outside their union. `Reactor.Maui.Engine.Tests` lists 92 everywhere; `Reactor.Maui.Wrappers.Tests` 149, as at 4f-3. (Theory rows expand at run time, so the run counts 2,703.)
- `Reactor.slnx` can't build on macOS: its evidence is `ci.yml` on PR #36, run `49126425407`: **success**.

### Device suites (local, under `BENCH_EXCLUSIVE`, `run.sh`, a clean Debug build per leg)

| Device | Default suite | Interop leg (`ReactorInterop=true`) |
|---|---|---|
| Android `emulator-5560` | **378 / 81 / 0** | **21 / 2 / 0** (`XamlHost_Libraries\|Behaviors_Toolkit\|Alerts_Toolkit\|Wrappers_`) |
| iPhone `FBB64EA5…` (host gestures, WDA 8113) | **378 / 81 / 0** | **23 / 0 / 0** |
| iPad `222A93E8…` (host gestures, WDA 8112) | **390 / 69 / 0** | **23 / 0 / 0** |
| Mac Catalyst | **365 / 94 / 0** (30 min, no hang) | **23 / 1 / 0** (with `Services_TwoWindows`) |

passed / skipped / failed. Each suite plans 459 fixtures, 9 more than 4g-3's 450 (its last local runs: iPhone 369/81/0, iPad 381/69/0, Android 372/77/1), from #33's cell-release and supervisor fixtures and 4f's default-suite additions. The interop legs equal 4f-3's final ones (Android 21/2/0, iPhone 23/0/0, iPad 23/0/0, Mac 23/1/0). Before each iOS run `artifacts/device-tests/ios.log` was deleted before `host-gestures.py` started (the stale-log replay), and the driver reported ready before the run.

### Shipping gate (`tests/Reactor.Maui.ShippingGate/run.sh`, 14 legs, under `BENCH_EXCLUSIVE`)

Every leg exited 0 with `failures=0` and **0 IL warnings**: pack; headless (22 checks); C# iOS (36), XAML iOS (14), C# iOS NativeAOT (34), XAML iOS NativeAOT (14); C# Android (35), XAML Android (14), C# Android trimmed (33), XAML Android trimmed (14); C# Mac Catalyst (36), XAML Mac Catalyst (14), C# Mac Catalyst NativeAOT (34), XAML Mac Catalyst NativeAOT (14). The C# iOS legs ran with Left-Shift HID events, so UIKit built the main menu and the menu-bar dispatch check ran rather than skipping.

### CI on PR #36

- **Apple** (`maui.yml`), run `49126425458`: build and test (macOS) green in 31 min; iOS **356 / 103 / 0**; Mac Catalyst **366 / 93 / 0**, its interop leg **23 / 1 / 0**.
- **ci.yml** `49126425407`, Coverage, Package, Bootstrap, Node, Build metrics and props: green.
- **Windows** (`maui-windows.yml`): the Release build and headless job is green in every run (2,703 + 92 in the pull request run's log). Device suite, default (459 fixtures) plus the interop step (19):

  | Run | Kind | Result | Failed |
  |---|---|---|---|
  | `49126425426` | pull request | **418 / 41 / 0**, interop 14 / 5 / 0 | — |
  | `49126440911` | dispatch, `gate=true` | **418 / 41 / 0**, interop 14 / 5 / 0 | — |
  | `49134309431` | dispatch, `gate=true` | **418 / 41 / 0**, interop 14 / 5 / 0 | — |
  | `49134300661` | dispatch, `gate=true` | **418 / 41 / 0**, interop 14 / 5 / 0 | — |
  | `49126397412` | push | 417 / 41 / 1 | `Transition_EnterExit [controls]` (known) |
  | `49126431194` | dispatch, `gate=true` | 416 / 41 / 2 | `Animation_ThemeMidTween [direct]`; `Interaction_Pinch_Values [direct]` (known) |
  | `49126450140` | dispatch, `gate=true` | 417 / 41 / 1 | `Interaction_Pan_Values [direct]` |
  | `49134317836` | dispatch, `gate=true` | 416 / 41 / 2 | `CarouselView_Fling [controls]`; `CarouselView_AppScrollInFlight_Windows [direct]` |

### Attribution of the Windows failures

Every failure was rerun alone at integration-1 and at its parent head (4g-3, `d00b3b5f5`, the only line that changes any of these fixtures or the code under them) on the same runner image, and the parent's in-suite rate was measured with three more gates:

- **Alone, ×3 at each head** (`Interaction_Pan_Values|Animation_ThemeMidTween|Interaction_Pinch_Values|Transition_EnterExit`, both registries): integration `49132117878`, `49132125587`, `49132133839` and 4g-3 `49132141579`, `49132149625`, `49132157374`: **8 / 8 in all six**.
- **The carousel group in context, ×3 at each head** (`CarouselView_|Ghost_Isolation`, 52 fixtures with the on-demand stress): integration `49139518949` 51/0/1, `49139526746` **52/0/0**, `49139535492` 51/0/1; 4g-3 `49139544181` **52/0/0**, `49139552705` 51/0/1, `49139560382` 51/0/1. `CarouselView_Fling`, `CarouselView_AppScrollInFlight_Windows`, `CarouselView_MauiQuiet_Windows` and `Ghost_Isolation` passed in all six. The failures there are `CarouselView_ShrinkBelow_Stress_Windows [direct]` (on demand, one of 50 iterations shows the previous item: 4g-3's waived Y5 residual) at both heads (integration 2, 4g-3 1) and `CarouselView_Reload_Windows [controls]` (the re-placement's expiry timed out) at 4g-3.
- **The parent's own gates today** (`gate=true` at `d00b3b5f5`): `49134325908` 412/37/1 and `49134341633` 412/37/1 (`Interaction_Pinch_Values [direct]` both), `49134333851` 411/37/2 (`Ghost_Isolation [direct]`, `CarouselView_MauiQuiet_Windows [direct]`): 0 of 3 green, against PR #35's 2 of 3. Integration-1: 4 of 8 runs green (3 of 6 gates).
- **Mechanisms.** `Interaction_Pinch_Values` and `Transition_EnterExit` are on the known list. `Animation_ThemeMidTween [direct]` ("0 mid-way frames") is the UI-thread stall #30 recorded (`48179867631`, a 518 ms switch stall). `Interaction_Pan_Values [direct]`: its trace shows the runner's injected drag stalled 571 ms between the press and the first move, and the first `Changed` velocity was 4.227 DIP/ms, above the band; the fixture's stall matching (review T5) accounts only for velocities below the band. That is 4g-2's Windows pointer velocity path (`PointerVelocity`) and its fixture, which no other line changes; a likely cause is a pointer move WinUI raises at a sub-DIP-different position just before the delayed move, which makes the window's span a few milliseconds (recorded for the flake ledger, not changed here). `CarouselView_Fling [controls]` failed its positive witness (no deceleration after the lift: input timing) and `CarouselView_AppScrollInFlight_Windows [direct]`'s case (d) saw a 976 ms animated scroll stop short and be asked again; both are 4g-3's Windows carousel fixtures over code no other line touches, both passed in all six group runs, and the parent's gates fail the same family (`CarouselView_MauiQuiet_Windows`, `CarouselView_Reload_Windows`).
- **Verdict.** No failure reproduces alone, none is specific to integration-1, and the parent fails at the same or a higher rate on today's runners. On Windows, #33 compiles to the `CellContent.ReleasedForTests` hook only, and 4f-3's engine changes (behaviors, slots, descriptors) don't run in these fixtures' paths beyond the shared `ViewApplier`, which the 418-pass runs exercise.

## Follow-ups (not merge defects)

- `[WrapTemplate]` on an `ItemsView` subclass (iOS, Mac Catalyst): outside #33's TemplatedCell2 mitigation; the fix needs both the mounted-cell hold and the release at teardown (interaction 2). Slots are not affected.
- `Interaction_Pan_Values [direct]` over the band after a stall before the first move: a new flake-ledger row.
- The temporary `maui/integration*` trigger in `maui-windows.yml` goes before main, with the other temporary triggers.
