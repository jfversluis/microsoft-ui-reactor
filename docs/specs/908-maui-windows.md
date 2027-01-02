# Spec 908: Reactor's MAUI renderer on Windows (phase 4g)

Phase 4g closes the gap spec 902 leaves for Windows: the MAUI renderer has been built and gated on Mac Catalyst, iOS,
iPadOS and Android only, and its WinUI-backed MAUI target has never been compiled, let alone run. 4g verifies it, fixes
what Windows breaks, and adds the desktop window features spec 902 assigns to it: the title bar, window properties,
a second window, and the menu bar on Windows. It stacks on 4e-2's gated head (`861ebb59`).

**Status: revision 9, with 4g-1 (§0.5), 4g-2 (§0.6, §5.6) and 4g-3 (§5.7, §5.7.1) as built.** 4g-1's and 4g-2's Windows default suites
pass in gate mode on `windows-latest` (reports: `docs/reports/2026-12-08-phase-4g1-windows.md`,
`docs/reports/2026-12-09-phase-4g2-desktop.md`); 4g-2's `Interaction_Pan_Values [direct]` residual is explained
(§5.6.1, T5). WT2 was revised (§0.4) and confirmed before any 4g-2 code. Revision 3 changed only WT2's attribution (§0.3);
everything else is revision 2's. **4g-3 (the carousel's port) is designed in §5.7 (revision 9, approved by both families), from W52–W75, and built (WCP1–WCP13): §5.7.1 lists the deviations (report: `docs/reports/2026-12-11-phase-4g3-carousel.md`).**

**Revision 2 status, kept for the record.** Revision 0 was reviewed by two model families, who approved G-1 to
G-9 in direction and the 4g-1 → 4g-2 → 4g-3 split, and raised six blockers and nine further items; revision 1 resolved
them (confirmed), WD2 was accepted and WE4/WSel2 stay in 4g-1 on every platform they apply to. Revision 2 fixes the
confirmation round's four remaining blockers (§0.2). §0 lists what changed and the evidence (W16–W26, the gate's own
tests). One product change has landed, because it
is a plain bug: G-1, the Windows compile fix (`49cd9c11`). Everything else here is test code, CI and design (§9.1). **All Windows evidence comes from GitHub Actions `windows-latest`** (`.github/workflows/maui-windows.yml`,
an interactive desktop with an input desktop, ⟨E9⟩). The Dev Box is **parked** until a user signs in once (⟨E7⟩): its
queue is blocked behind a `runAs: User` task, its earlier queued runs persist, and it isn't used for any row below.

**How claims are marked.** A claim about Windows behaviour cites its row: **⟨En⟩** environment, **⟨Cn⟩** compilation,
**⟨Bn⟩** the baseline run, **⟨Wn⟩** characterization, **⟨An⟩** analyzers. Code is cited at Reactor `861ebb59` and MAUI
11.0.0 (`dotnet/maui` paths).

| Decision | Topic | Where |
|---|---|---|
| G-1 (**landed**, `49cd9c11`) | Fix the Windows compile break by qualifying `System` (`global::`) and the 33 `CsWinRT1032` warnings, and make CI build the Windows TFM in Release so neither can return | §4.1 WC1–WC2 |
| G-2 (decided) | Windows evidence and gates on GitHub's `windows-latest` with `run.ps1` (`maui-windows.yml`); the Dev Box is parked | §4.2 WR1–WR6 |
| G-3 (revised in rev 1) | On Windows the dialog queue holds while **any** `ContentDialog` is open in the window's XAML root, and Reactor **presents its alerts and prompts itself** through MAUI's public Windows dialog types, so the one busy case no check can see (a foreign `ShowAsync` in the same turn, W16.2) is a caught, synchronous exception that re-queues, not a crash | §4.3 WD1–WD6 |
| G-4 (decided) | Split 4g in three: 4g-1 Windows baseline, 4g-2 desktop window features, 4g-3 the carousel's Windows port | §8 |
| G-5 | `TitleBar(...)` keeps WinUI's name and its placement anywhere in the tree; it mounts into the window's `TitleBar` slot through a window portal | §5.2 WT1–WT6 |
| G-6 | Window properties take WinUI's `WindowSpec` names on a MAUI-side record; declared values are owned, cleared to MAUI's defaults when undeclared, and the user's moves and resizes are reported, never fought | §5.1 WW1–WW7 |
| G-7 (decided) | Input in Windows tests from CI: `SendInput`/`InputInjector` into the app's own window (both work there, ⟨W2⟩), UI Automation in process where a pattern exists; never `tscon` | §4.6 WI1–WI3 |
| G-8 | Reactor's context flyout and keyboard order are **inert on Windows today** ⟨W7, W9⟩: 4g-2 gives them Windows ports on WinUI's native `ContextFlyout`, `TabIndex` and `IsTabStop` | §5.5 WCX1–WCX3, WK1–WK3 |
| G-9 (revised in rev 1) | The progress bar's color clear gets its Windows branch, scoped to the bars Reactor colored: the prior local value is restored (none: `ClearValue`, so the theme resource returns and follows theme changes, W24.10) while Reactor still owns the write ⟨W10, W24⟩ | §4.7 WPB1 |
| G-10 (rev 1) | The Windows gate **fails closed**: exit, marker and TAP cardinality agree, motion and an input desktop are effective in the app's session, and every skip is inventoried with a class | §4.2 WR2, WR5, WR6 |
| G-11 (rev 1) | The menu bar's dispatch guards get Windows implementations: the current page (as Apple's) and the **active window** (WinUI's activation state, by window object) ⟨W17⟩ | §5.4 WMB6–WMB7 |
| G-12 (rev 1) | Reactor's content-only radio button is as wide as its content on Windows: Reactor writes `MinimumWidthRequest = 0` for the template it owns, unless the app declared one ⟨W19⟩ | §4.7 WRB1 |
| G-13 (rev 1) | The scroll bridge's finish accounting is per platform: on Windows overlapping requests produce **one** finish ⟨W20⟩ | §4.7 WSB1 |
| G-14 (rev 1) | Restoring a native value Reactor wrote (the title bar's regions, the context flyout, Tab order, the progress color) records the prior local value and the exact native at the add and restores only while Reactor still owns the value ⟨W18, W24⟩ | §5.2 WT2, §5.5 WCX2, WK2, §4.7 WPB1 |
| G-15 (rev 9, approved; built, §5.7.1) | The carousel's Windows port: MAUI's own writes told apart by structure (Reactor's handler subclass brackets MAUI's entry points in MAUI's own statements) and its answer to Reactor's projections never made, so no app write is skipped, whatever its value, and an app command made during Reactor's own call supersedes it; the list placed at any declaration and isolated, its whole UIA subtree included, until it shows it; a verified input-free barrier completion projects at once, unreported; projections go through the `ScrollViewer`, items use `KeepScrollOffset` and a barrier without a same-turn jump, and the portless fallback retires ⟨W52–W71⟩ | §5.7 WCP1–WCP13 |

## 0. What changed and why

### 0.1 Revision 1

The two families' review of revision 0, item by item. "Evidence" names the new rows (§3.3) or tests; nothing below
changes product code (the rules are 4g's to implement).

| # | Review item | Change in revision 1 | Where | Evidence |
|---|---|---|---|---|
| B1 | The gate fails open: `run.ps1` accepted the done marker without the exit; the workflow only warned when it couldn't turn animations on | **Gate mode fails closed**: exit, marker and cardinality agree; prerequisites (animations, input desktop) measured in the app's session; an inventoried skip with an accepted class; the verdict a pure, tested function; the workflow's motion step exits 1 in gate mode; characterization stays diagnostic | §2.2, §4.2 WR2, WR5, WR6; §7.2 | `RunGate.Tests.ps1` (18 cases, green locally and in CI's build job; two mutants caught); on CI: a passing filter passes the gate (`47882558540`), the same with a `pending-4g-1` skip is refused (`47877009967`); the full default suite in gate mode (`47876854042`, 375 fixtures: 125 pass, 103 skip, 147 fail, 4 crashes and hangs) fails with every skip inventoried (no unlisted skip, no reason mismatch, the 57 `pending-4g-1` refused) |
| B2 | Windows MenuBar guards: the base port's `IsCurrentPage`/`InKeyWindow` are `true` | Windows current-page (Apple's walk) and **active-window** (WinUI activation state, by window object) guards, moved into **4g-1** (the menu bar already works on Windows); retained-token tests after navigation, deactivation and close, each with the active owner's positive control | §5.4 WMB6, WMB7; §8 | **W17**: a covered page's and an inactive window's retained items dispatch today; a closed window's doesn't |
| B3 | Title-bar removal contradicted Q-3 | Reactor restores the regions its bar caused, through `InputNonClientPointerSource`'s public API, guarded by window and instance ownership; a newer or foreign owner's set is left; the captured handler disconnected; content-slot and whole-bar removal both tested | §5.2 WT2, WT5 | **W18**: MAUI replaces the whole set at install and leaves it after either removal and after disconnecting |
| B4a | Carousel fixtures need a port Windows lacks | port-dependent fixtures skip as `deferred-4g-3` (21 rows), `CarouselView_Fallback_NoPort` covers MAUI's fallback now; it **found a fallback bug** (WCar2: MAUI's load-time reset reported as input), a 4g-1 fix | §4.7 WCar, WCar2, §4.2 WR5 | the fallback fixture on CI (`47881169150`: fails, at mount `Position 0`, `reports [0]`) |
| B4b | Images B153/B161/B168 are instrument gaps | reclassified **I** | §3.2 | `VisualsCharacterization.cs` 12–31 returns `null` on Windows |
| B4c | B88/B99: the bridge's two-finish premise | reclassified **R**; `FinishesAccumulate` per platform, `false` on Windows | §3.2, §4.7 WSB1 | **W20**: one finish in five overlap shapes on both registries, two when sequential |
| B4d | Remaining I classifications provisional | stated as a rule: provisional until the family's positive control works on Windows | §3.2 | — |
| B5 | Radio B126/B144 violate spec 904's contract | reclassified **R**; Reactor writes `MinimumWidthRequest = 0` for its content-only template on Windows; the expectation unchanged | §3.2, §4.7 WRB1 | **W19**: 120 → 72 (and 90 after widening) |
| B6 | Dialog occupancy: a same-turn foreign `ShowAsync` evades WD1 | the exact ordering characterized; Reactor presents through MAUI's **public** `AlertDialog`/`PromptDialog` and catches the busy exception, re-queuing; the review's mutant; the healthy queue held across ≥ 5 counted checks | §4.3 WD1–WD6 | **W16**: popups 0 in that turn; the second `ShowAsync` throws synchronously (`0x80000019`), catchable |
| A1 | Navigation: a short window isn't an absent one | mid-flight coverage kept by deterministic interposition (the incoming page's `Appearing`, the push's own turn), asserting the push was incomplete at the request | §4.5 WN1 | **W21**: every interposed request lands, deterministically |
| A2 | B109: prove Reactor's explicit-selection path first | proven: no declared case reports the late echo; B109 keeps M with a Windows expectation and Reactor's path gets its own gate fixture; a lost-input case found and given a rule (WSel2) | §4.7 WSel1, WSel2 | **W23** |
| A3 | WE3: trace before prescribing | traced on both registries; the deferred arm dropped (delayed and coerced echoes are absorbed by value); a new rule for input before a render (WE4); retirement covered; B2 reclassified I (the at-load `TextBox.Text` driver raises no event) | §4.4 WE3, WE4; §3.2 | **W22**, **W25** |
| A4 | WCX2/WK2: `ClearValue` isn't a restore | the prior local value, the exact native and an ownership callback recorded; restore only while Reactor owns; custom prior, handler replacement and newer owner tested; `ReadLocalValue`, `IsEnabled`, callback removal asserted | §5.5 WCX2, WK2 | **W24.1–W24.8** |
| A5 | G-9 scope and theme | scoped to bars Reactor colored; restore by WCX2's rule, so the theme resource returns | §4.7 WPB1 | **W24.9–W24.11**: `ClearValue` follows the theme, a written-back brush doesn't |
| A6 | Perf: pinned revisions, one harness, A/A gate, injections, inconclusive ≠ green | rewritten | §7.3 PF1–PF6 | — |
| A7 | 4g-1's green baseline must distinguish supported, instrument gaps and deferred ports | the gate report's four classes; `pending-4g-1` must be empty at 4g-1's gate | §4.2 WR6, §7.2 | the inventory (`windows-skips.tsv`: 25 not applicable, 21 deferred to 4g-3, 57 pending 4g-1 at this revision) |
| Q | Q-1 no truncation by Reactor; Q-2 position units PENDING; Q-3 Reactor fixes what it causes | recorded; Q-3 applied (WT2, WRB1, WSB1, WE4, WSel2, WPB1) | §9.3 | — |

### 0.2 Revision 2 (the confirmation round's blockers)

| # | Item | Change | Where | Evidence |
|---|---|---|---|---|
| C1 | Automatic runs bypassed the gate: PR and `main` pushes ran `suite=selected`, and with `inputs.gate` unset both `GATE` expressions gave `false` | Automatic runs take the **default** suite (`selected` only on dispatch), and **one** tested function, `Get-RunMode` in `RunGate.ps1`, decides gate mode and the filter for every step: every automatic event is a gate unless it runs the characterization, a dispatch only when asked, an unknown event a gate; a missing step output reads as a gate | §4.2 WR2 (7) | `RunGate.Tests.ps1`: PR (default, and the old `selected`), push to `main` (both), push characterization, dispatch with and without `gate`, an unknown event; the old expression as a mutant fails three. On CI the push run `47885557525` logs `mode: event push, suite default, gate True, filter ''` and ran the whole default suite in gate mode (375: 131 pass, 103 skip all inventoried, 141 fail, 4 crashes and hangs; refused, as it must be), and its characterization `gate False`. A PR run isn't shown live: opening PRs is outside this phase's permissions, so the PR combination is proven by the same function's tests, which CI's build job runs (29 cases, green on Windows) |
| C2 | Matching non-zero exits passed (`RunGate.ps1` 64–67) | success needs **both** the marker's and the app's exit to be 0, in gate mode and outside it | §4.2 WR2 (2) | the new case (marker and app both 1, a complete passing TAP) fails; with the check removed it passes (the mutant) |
| C3 | Title-bar region ownership: the baseline lost across replacements, foreign writes adopted by layout sampling, the slot repair unchecked | (attribution superseded by revision 3, F1) WT2 rewritten: one record per window whose baseline survives replacements (B inherits the original, A's delayed cleanup writes nothing); writes **attributed** through `RegionsChanged` (synchronous inside `SetRegionRects`), never sampled on layout; Reactor only ever removes the stale rects it recorded or writes the baseline; one ownership check before every write, slot repair included; the two regressions specified | §5.2 WT2, §7.1 | **W26**: MAUI rewrites the whole set on every layout (unrelated, title, resize) and overwrites other writers; keeps a removed slot's stale rect; nobody writes after whole removal; `RegionsChanged` attributable ("during our write") |
| C4 | Perf: zero is legitimate for `longFrames` and equal-render allocations | validity per metric (only impossible values rejected: negative, `NaN`, ±∞, a zero frame count over a non-zero duration, a zero duration of real work); absolute tolerances wherever the baseline can be zero; per-form injections; the repo's paired harness reused | §7.3 PF3–PF5 | — |

### 0.3 Revision 3 (the final confirmation's one blocker)

| # | Item | Change | Where | Evidence |
|---|---|---|---|---|
| F1 | WT2 attribution: `RegionsChanged` separates Reactor's writes from outside ones, not MAUI's from foreign code's; containment would take a foreign rect inside the bar (W26.7's `100,2,10×10`) for MAUI's and restore the baseline over it | an ownership contract **by subtraction**: every outside write is unknown (no geometric attribution); removals subtract only the rects Reactor proved from its own bar's layout, by exact value, leaving every other rect; the baseline is written only over the exact set of Reactor's last own write with no outside write since; residuals documented (a foreign rect identical to a stale bar rect is removed) | §5.2 WT2, WT5; §7.1 | W26 (MAUI rewrites on every layout, so the baseline restore is rare); new regressions: a foreign rect inside the bar then an immediate slot or whole removal (preserved, no baseline write), plus A → B → none and foreign-then-layout; mutants: containment attribution, restore over an unknown write |

### 0.4 Revision 4 (WT2 only; 4g-1 approved)

| # | Item | Change | Where |
|---|---|---|---|
| R1 | A subtraction over an unknown set must not make the baseline restorable | `Restorable` tracked separately: true only from the record's capture until the first outside write; Reactor writes never set it; the baseline written only when it is true and the set is exactly Reactor's last; regression foreign → slot removal → whole removal (no baseline write) | §5.2 WT2.5 |
| R2 | Durable repair | while stale rects remain, an outside `RegionsChanged` that reintroduces one triggers one exact subtraction, epoch-bound, ignoring Reactor's own notifications, unsubscribed at retirement; regression slot removal → unrelated MAUI layout; mutants: no trigger, recursion | §5.2 WT2.4b |

### 0.5 4g-1 as built

4g-1 is implemented on this branch (commits in §9.1). Every rule below landed with a headless test whose mutant was
checked, or, where only a live WinUI control shows it, a device fixture whose positive control is named; the W-rows
after W26 are the characterizations the implementation needed (`WindowsCharacterization3.cs`, on demand), all run on
`windows-latest`.

**Renderer fixes beyond §4 (found by the Windows suite; each is Reactor's to fix by Q-3):**

| Rule | What Windows showed | Fix | Evidence |
|---|---|---|---|
| **WE2 (direct)** | the direct entry's MAUI-side text kept a value past `MaxLength` after MAUI's late truncation | `DirectEntry` remaps the reported text when it is at `MaxLength` (CoercedEcho) | `CoercedEchoTests` |
| **WSF1** | MAUI's Windows Shell reports the flyout pane's own open/close back as a user change | the pane's echo is recorded at Reactor's write and settled when the pane is | `ShellFlyoutPresentationTests` ×2 |
| **WSel2 (refined), WSel3** | MAUI forwards a native selection a turn late (W23.8); a write's own native change came back as input | input is in flight only after a native change MAUI hasn't reported; the late report of a write's own selection is its echo | `InputInFlightTests` |
| **WDM1** | the direct progress bar laid out 0 high (W39) | a direct view's undeclared minimum is `Dimension.Unset`, as a Controls view's | `AuditCoverageTests` |
| **WN2** | a refused pop's page pushed back while still loaded was disconnected by MAUI's later unload (`Page.SendNavigatedFrom` registers `OnUnloaded(DisconnectHandlers)`; B30) | the page goes back only after it unloads | `NavigationHostTests` |
| **WIB1** | WinUI names a list's item containers after the item's text (ElementWrapper), and Reactor's item box had none | `ItemBox.ToString()` is the item's text, as plain MAUI's list reads | Items fixtures (UIA names) |
| **WX1** | WinUI has no subtree exclusion and MAUI's Windows mapping ignores `ExcludedWithChildren` | Reactor's declared exclusion hides the subtree (each layout pass re-hides new descendants), lifting restores only Reactor's own `Raw` | Inclusion fixtures |
| **Ghosts** | a ghost's focus, accessibility and direction weren't isolated on Windows | `GhostPlatform` (focus inside, clear focus, the subtree `Raw` and re-hidden until it unloads, so a reconnect during the exit stays out, AX7); the ghost freeze reads XAML's inherited `FlowDirection` (a direct view has no Controls `EffectiveFlowDirection`) | `Flow_Ghosts`, `Ghost_Isolation` |
| **Theme divergence** | the divergence check had no Windows frame source or appearance | `CompositionTarget.Rendering` frames; the content's `ActualTheme` | `Theme_Divergence` |
| **WTh1** | a theme switch in the turn a tree mounts for a page the window hasn't shown yet crashed: XAML reports no parent for a native in a panel outside the live tree, MAUI's container setup finds the panel only through that parent, and `WrapperView.Child` throws "No installed components were detected" (W45; `Theme_Eligibility`) | the theme pass holds such a node's patch until its native loads, then patches against the theme then | `Theme_SwitchBeforeAttach` (Windows: the wait engages, then no error and the gradient applied); W45.1 is the unfixed run |
| **B365, WS1, WE2, Inclusion** | as §4.4–4.5 and the earlier record | as there | as there |

**Characterization after W26** (`WindowsCharacterization3.cs`; each asserts only its instrument):

| Row | Measure | Result |
|---|---|---|
| **W27** Grouping | Reactor's grouped list | works on Windows; B117/B135 were the instrument's |
| **W28, W30, W31** Shell section changes | rapid taps; a switch while a section's navigation is pending; which signal lets a restore land | plain MAUI throws "Pending Navigations" too; a section switched away from mid-navigation keeps its task forever; only a restore after the arriving section's page has loaded and a turn has passed is safe (WS1) |
| **W29** Modal dismissal | a user's `PopModalAsync` | MAUI removes the modal before the platform pop and reloads the navigation page, whose `Loaded` re-ran the navigator: B365 |
| **W32** Recognizer input | real input on MAUI's recognizers | recorded per recognizer; WI3 is 4g-2's |
| **W33** SwipeView | MAUI's Windows swipe view | maps only menu items (no `SwipeItemView`), no `Open`, no `Threshold` (WinUI's `SwipeControl` decides) |
| **W34, W38** List selection | the native selection's timing; a selection made before load | MAUI forwards a native change a turn late; unpackaged plain MAUI loses a native selection made before its load-time apply |
| **W35** Flyout presentation | each `FlyoutBehavior` | presented state per behavior; Locked is always presented |
| **W36** System toggles | animation and color settings changed at runtime | no `UISettings` change event reaches the unpackaged app on the runner: MAUI's ticker and `RequestedTheme` don't follow runtime changes (RequestedTheme lags a step) |
| **W37** Clip and shadow | composition clip and drop shadow; Win2D | set on the visual, but neither shows in GDI capture or `RenderTargetBitmap` on the runner, plain MAUI included; Win2D's shared device works. Fixtures check them structurally on Windows |
| **W39** Progress bar height | the direct bar | 0 high: WDM1 |
| **W40, W43, W44** Retention | Reactor views after removal, by shape and by what ran before | collected in isolation; kept alive only while the pointer rests over the removed tree: **XAML keeps the element under a resting pointer alive**, and through MAUI's handler its view and the stack holding it; a plain MAUI stack removed whole under the pointer is kept the same way (W43.5); moving the pointer frees it (W43.6). `Transition_TornDown` moves the pointer off the window first |
| **W41, W45** Themed wrapper | a themed gradient switched before and after the native is live | after: fine on both registries and plain MAUI; before (a page not shown yet): the throw WTh1 fixes. Plain MAUI on a live page doesn't hit it (W45.2) |
| **W46** An RTL language | the app launched in Arabic (`run.ps1 -AppLocale ar`, the workflow's `app_locale`), against English | MAUI reads the locale (culture `ar`, `RequestedLayoutDirection` RightToLeft, the page's and a plain stack's managed `EffectiveFlowDirection` RightToLeft) and the window's chrome mirrors (`WS_EX_LAYOUTRTL`), but **the XAML content and every layout stay left to right**, plain MAUI's stack and Reactor's alike (first child at 0 of 300). FD10's locale mirroring isn't MAUI's on Windows: `Flow_Locale` is not applicable there, and the gate's locale pass is removed |
| **W42** RTL coordinates | XAML's bounds under an RTL Shell; plain MAUI's transforms under RTL | XAML's coordinates are physical, but MAUI mirrors an RTL window's layout (`WS_EX_LAYOUTRTL`), so user32's `ClientToScreen` mirrors: the test platform maps through the client rectangle instead. **Plain MAUI applies `TranslationX` and `Rotation` in the element's mirrored space**: +30 moves left, a rotation turns counter-clockwise (W42.2) |

**Decisions recorded while building (open to the orchestrator, §9.3):**

- **WG1, geometry under RTL on Windows** (W42.2): FD9 (spec 905) says translation and rotation are physical; plain MAUI
  on Windows mirrors them. Reactor doesn't compensate (it would rewrite MAUI's transform on every direction change and
  every animation frame); `Geometry_Modifiers` asserts Reactor reads as plain MAUI does on Windows, measured in the same
  run (positive control: plain's translation moves by 30). Q-5 asks whether to compensate later.
- **Not applicable on Windows** (inventoried in `windows-skips.tsv`): `SwipeView_Threshold`, `SwipeView_ContentItems`
  (W33); `NavigationStack_TwoStacks` (W29: the modal takes the window's content); `Animation_ReducedMotion` ×2,
  `Theme_SystemAppearance`, `Theme_ForcedTheme` (W36); `Dialogs_AForeignAlertTitledTheSame` (W15.3); `Flow_Locale` ×2
  (W46: MAUI doesn't mirror an RTL-language app's content on Windows; Q-6). The style
  matrix's AbsoluteLayout kind isn't run on Windows (B300: plain MAUI's arrange throws on its styled cases).
- **WCar3, WCar4** (recorded): without the port, MAUI's Windows carousel doesn't scroll back to a position restored
  while its own animated scroll to the refused one is in flight (WCar3), and once on CI it didn't scroll to a `Position`
  set on MAUI's view directly (offset still on the previous item, Position 2; WCar4). The fallback fixture asserts
  Reactor's part (reported once, declared, MAUI's `Position`) and records the native; bringing the native along is the
  port's (4g-3).
- **WH1: PENDING-MANUAL** (decided): §4.7.
- **Deferred to 4g-2** (inventoried): `SystemBack_*` (the title bar's back), `Interaction_*` (WI3), the 4e-2 desktop
  fixtures with Windows ports in §5.5.

### 0.6 4g-2 as built

4g-2 is implemented on branch `maui/phase-04g2-desktop` (PR #32 on #30): §5.6 records it, with its deviations (WT1's
waiting bar, WMB1b's host set from W47, Windows' back through the pages, WI3's product fixes), the characterizations
W47–W51, Q-2 decided (DIPs, W49) and the open `InputTransparent` question under MAUI 11.0.0.


### 0.7 Revision 5 (4g-3's design)

§5.7 adds the carousel's Windows port, characterized first on `windows-latest` (W52–W63, three runs, all rows
with their positive controls). Nothing else changes; the one shared-code change is the controller's skip of its
same-turn jump for a port that says so (WCP7b). The design was approved before any product code; §5.7.1 records how it was built.

### 0.8 Revision 6 (the design review of revision 5)

Both families accepted Q-WCP5's oracle change and the fallback tests' retirement, and raised two blockers:

| # | Finding | Resolution | Evidence |
|---|---|---|---|
| B1 | WCP2's bracket suppressed every mapping inside MAUI's `Scrolled` dispatch and Reactor's writes, so an app's write from code running there (its `Scrolled` handler, a `PositionChanged` or `CurrentItemChanged` handler MAUI raises synchronously) lost its scroll | WCP2 rewritten: one mapping skipped per MAUI answer, **predicted** from what MAUI derived (three shapes) and **matched by value**; frames from notification to mapping; the opener moved to just before MAUI's handler at `HandlerChanging`; Reactor's operations bracketed with `finally`; the echo scope no longer suppresses; residuals R1 (MAUI's own pre-write throw) and R2 (MAUI's stuck `IsBeingSet` after a throwing handler) | W65 (a prototype on MAUI's real handler: the refusal and five acceptances held; W65.4, the one lost, is the order value-matching fixes); MAUI's order and queueing read and measured (W65.8, W65.3, W65.4) |
| B2 | WCP6's Loop exception rested on Loop at 1, which MAUI places right by coincidence | WCP6 places every declaration: an absolute jump (not looping), jumps by the centred container's **index** (never content), the scroll viewer hidden until the declared item's cell is bound | W64 (MAUI's own looping placement wrong at 3 and 4 and with peek; recycled content stale for a frame), W66 (14 cases, no visible wrong or empty frame) |


### 0.9 Revision 7 (the confirmation round of revision 6)

Both families confirmed B2's placement evidence and accepted R1 and R2, and raised:

| # | Finding | Resolution | Evidence |
|---|---|---|---|
| B1′ | "The first matching change" isn't provenance: an app `Scrolled` handler installed from `HandlerChanging` (between Reactor's opener and MAUI's), or an app `CollectionChanged` subscriber registered before MAUI's, can make the first change, and value matching against that change proves nothing | WCP2 rewritten: Reactor **computes** MAUI's answer from MAUI's inputs in its own first subscriber (the `Scrolled` arguments MAUI computed from the visible range; MAUI's collection formula on its `Position`, `CurrentItem` and the change; `item(Position)` at load) and skips a `CurrentItem` mapping **only when its value equals that prediction**; no order or adjacency rule remains (the `HandlerChanging` re-subscription is removed). An equal app write (R3) is skipped like MAUI's and isn't reported, by spec 904 rule 4 and rule 3's window limitation; R1 is subsumed by R3; R4 records an app write that changes MAUI's inputs before MAUI runs | W67: the prediction matched MAUI's writes 8 of 8; the `HandlerChanging` handler's other value kept, its equal value skipped; the `CollectionChanged` subscriber's other item kept, its equal item a no-op on screen; W67.4's logged writes, which the formula reproduces |
| B3 | Opacity alone isn't isolation; the cap rode on `LayoutUpdated` | WCP6: the hidden list is isolated (no drawing, no hit, no focus, no item in the control view) with owned values restored to their recorded priors on reveal, expiry and retirement; the cap is a watchdog on frames and a timer, which releases isolation and readiness and logs | W68 (only `IsEnabled` keeps Tab out; `IsHitTestVisible` moves the hit; the template's `Raw` lost by `ClearValue`), W69.2 (`Raw` on each container takes the items out of the control view; restored exactly) |

Also revised by the evidence: WCP7c's barrier completes in the same callback as MAUI's drained work, so the first
rendered frame after an items change is the declared item (W69: 14 of 14 with MAUI's collection answers not skipped,
where revision 5's two quiet frames showed another item, W67.4), and WCP2 keeps skipping MAUI's collection and load
answers because unskipped they raise `ScrollToRequested` (taken for a ref command) and, at load, defeat the placement
(W67.5).


### 0.10 Revision 8 (the confirmation round of revision 7)

Both families accepted the watchdog, the timeout recovery, retirement and owned restoration, and raised:

| # | Finding | Resolution | Evidence |
|---|---|---|---|
| B1″ | R3 loses navigation: an app's `Position = 1` while Reactor's projection heads for 2 was skipped (1 was MAUI's predicted centre) and the carousel went on to 2 unreported, against spec 904 rule 8 | WCP2 rewritten: no write is skipped by value. Reactor's own handler subclass brackets MAUI's three entry points in MAUI's own statements, so a change is MAUI's only when MAUI's handler code makes it; during Reactor's projections MAUI's `Scrolled` answer is never made (MAUI's `Position` holds the target), so an equal app write is the target and any other write retargets. R3 and R4 withdrawn; the one equality left is MAUI's own equal-set rule, on every platform | W70: W67.2b's case lands on 1; the target written during a projection lands on it, the start on the start; every nested, earlier and later app write lands where it asked; MAUI's answers, collection answer and load answer skipped |
| B2 | Publication's notifications leave the controller in `Watching`, and `BarrierDone` projects only from `Resting`; W69 projected by hand | WCP7e: `ApplyTransaction` without a same-turn jump sets `rest = Unknown`; `BarrierDone` from `Resting` or input-free `Watching` decides at once (an unreported jump), input in the window or in the sample still reported; headless and device tests | the transition is the design; W69 measured the first frame it must produce |
| B3′ | `Raw` on containers leaves their accessible descendants in UIA | WCP6.1: the whole realized subtree through the renderer's one `SubtreeHide` (WX1's instance: acquisitions with priors, re-hidden at layout, `Reconcile`, composition with app exclusions), the list's own view owned | W71: containers only leave 9 controls; `SubtreeHide` leaves 0, also after realization while hidden |


### 0.11 Revision 9 (the confirmation round of revision 8)

Both families confirmed WCP7e (the barrier's completion from `Watching`) and WCP6's subtree isolation, and raised one
blocker:

| # | Finding | Resolution | Evidence |
|---|---|---|---|
| B4 | An app command made **during Reactor's own call** is lost: (gpt) Reactor's `Position = 2` raises the app's `PositionChanged`, whose `Position = 4` MAUI queues and drains before Reactor's setter returns, and the prototype's whole-setter flag takes it for Reactor's (its scroll skipped); (Claude) the app's `Position = 1` or `ScrollTo(1)` passes the owner check but `OnScrollToRequested` discards it while `_inOwnScroll` is set, and the call then issues the old target and the next rest corrects back, unreported. W70.5 tested nesting in MAUI's answer only | WCP2.3: Reactor owns **one** change per setter call (a one-shot token, the first top-level change of the property with the value set); WCP2.5: the projection's order, the `ChangeView` withheld once superseded; **WCP13** (shared controller): the own call is a token expecting at most its own request, every other request is an app command that supersedes the call (the port withholds the old scroll; where MAUI's handler issues it after the app's, the controller re-issues the app's command last), no rest corrects back, reported once; equal `Position` sets stay equal sets, an equal `ScrollTo` is a command | MAUI 11's `BindableObject.SetValueCore` 672–699 (the queue drained before the setter returns), `CarouselViewHandler.Windows` 216–235 and 435 (its `ScrollTo`'s `Position` write and guard), `ItemsView.ScrollTo` 223–245 (the request raised synchronously); W70.2–W70.5 for the paths after the call; the tests and mutants are the device proof |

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
| **E5** Launching into the session | a scheduled task as the explorer owner, `LogonType Interactive`, from SYSTEM | works: `run.ps1` registers, starts, follows and removes it (§2.2); since PR #29 R1 the task runs the whole runner |
| **E6** Task execution | the Dev Box task API | tasks run **serially**; a task's log is readable after it ends; long sleeps in a polling program are capped at 30 s by the shell tool, so polls loop |
| **E7** The queue | tasks queued after 13:57Z | **blocked** behind a `runAs: User` probe waiting for an active RDP session; the API has no cancel and a restart didn't clear it. **The Dev Box is stopped and parked until a user signs in once**; its queued runs (`301f9816`, `1d6c2659`) persist and will run then. Nothing below depends on them |
| **E9** GitHub Actions `windows-latest` | the device job's first step, and W1 | the job runs as `runneradmin` in **session 2, Active**, with `explorer.exe` and a 1024×768 display; the input desktop is open, the app's window is the foreground window, 96 DPI (rasterization scale 1), XAML renders (31 frames in 500 ms). `run.ps1` launches the app directly (session ≠ 0). nuget.org works |
| **E10** Animation effects on the runner | `SPI_GETCLIENTAREAANIMATION` and W1.6 | **off** on the hosted image, so `UISettings.AnimationsEnabled` is false and MAUI's ticker reports `SystemEnabled` false: every tween lands at once (W12: `FadeToAsync` done in 7 ms, no samples). The workflow turns them on (`SPI_SETCLIENTAREAANIMATION`); after it both read true (W1.6) and a 600 ms fade samples 10 interpolated values (W12). Positive control both ways |
| **E11** Suite duration | runs 1 and 3 | run 1: 111 of 373 fixtures in 2583 s, ~35 min of it one hung fixture (B112). Run 3, with hang isolation (420 s without a new fixture ends the app): all 373 in 36 minutes, 3 crashes and 1 hang isolated. The device job has 110 minutes (the run itself 80) |
| **E8** Local compile check | the Windows TFM on macOS | possible for C#: a scratch copy (outside the repo) with the Windows TFM forced, `EnableWindowsTargeting`, `AppxGeneratePriEnabled=false` and a stub entry point instead of `App.xaml` (MakePri and the XAML compiler are Windows executables); a planted error was caught (positive control). Not a gate: the CI build (WC2) is |

### 2.2 `run.ps1` (built: `tests/Reactor.Maui.DeviceTests/run.ps1`)

The PowerShell counterpart of `run.sh`. Mapping:

| `run.sh` | `run.ps1` |
|---|---|
| `dotnet build -f net11.0-<platform>` | `dotnet build -f net11.0-windows10.0.19041.0` (unpackaged: `WindowsPackageType None`; the app is a plain process) |
| launch: `open -W`, `simctl launch --console-pty`, `adb shell am start` | `Start-Process` with stdout and stderr redirected, in the current session. From session 0 (a Dev Box task, a service) SYSTEM touches no path the user can write (PR #29 R1): it registers and starts a scheduled task as the explorer owner (E5, Limited) that runs **the whole runner** in the user's session (build, launch, stream, resume, merge, verdict, the report in `$out`), waits on the Task Scheduler, takes the verdict from `LastTaskResult`, stops the task and the process tree the Task Scheduler names on a timeout, removes the task, and shows the report (a read); no logged-on user stops the run with that reason |
| the console log (NSLog, logcat) | stdout (`windows.<segment>.log`) **and** `REACTOR_DEVICE_TEST_TAP_FILE`, which the runner appends each TAP line to as it emits it, so a crash keeps the report so far |
| one process per run | **crash isolation**: the runner writes the fixture it is running to `REACTOR_DEVICE_TEST_CURRENT_FILE`; when the app exits without the done marker, `run.ps1` reports that fixture `not ok` with the exit code (`0xC000027B`, a stowed WinRT exception, ends the process) and starts the app again at the next one (`REACTOR_DEVICE_TEST_FROM`, 1-based, same filter, so numbers match); segments are merged into one report with one plan, a recomputed summary (`crashes n`) and one done marker |
| `REACTOR_DEVICE_TEST_FILTER`, `REACTOR_DEVICE_TEST_TIMEOUT` | `-Filter`, `-TimeoutSeconds` (the variables are read as defaults) |
| host requests (`REACTOR-KEY-BACK`, `-TAP`, `-HOLD`, `-KEY`, `-KEYCOMBO`, `-DND`, `-MOUSE`, `-SEQ`, `-GESTURE`, `-LOOK-TOGGLE-SYSTEM`, `-ANIM-MOTION`, `-A11Y-DUMP`, `-BRING-TO-FRONT`) | **not answered**: on Windows the app injects input into its own window (`SendInput` and `InputInjector` both work on the runner ⟨W2⟩), so the drivers move into the app (WI1). Touch is the exception, since the flake ledger's round 3 (PR #43): it is injected from a helper process, below. Motion is the workflow's step (E10); theme and the UIA tree dump are WR3 |
| one process per run, the app's own fixture timeouts | **hang isolation** as well: a blocked UI thread stops the app's own timeouts too, so `run.ps1` ends the app when no new fixture starts for `-StallSeconds` (420) and reports a hang against the running fixture, then resumes, as for a crash |
| `artifacts/device-tests/<platform>.tap`, exit non-zero unless exactly one passing report | `artifacts/device-tests/windows.tap`; **gate mode** (`-Gate`, revision 1) fails closed on every condition of WR2, outside it those conditions are warnings in the report; `windows.skips.tsv` lists the run's skips |

The runner (`Runner.cs`) reads environment variables that are inert when unset:
- `REACTOR_DEVICE_TEST_TAP_FILE`, `REACTOR_DEVICE_TEST_CURRENT_FILE` and `REACTOR_DEVICE_TEST_FROM`, above;
- since the flake ledger's round 3 (PR #43), the diagnostic knobs on every platform:
  - `REACTOR_DEVICE_TEST_REPEAT`: the selected fixtures *n* times in one process;
  - `REACTOR_GC_STRESS_MS`: a background full collection every *n* ms;
  - `REACTOR_MARSHAL_DIAG=1`: Apple's registry of connected layout natives, for the marshal diagnostics.

It also writes a Windows-only `# windows prerequisites:` line after the plan (revision 1), and, since round 3, three
diagnostic comment lines on every platform. None of them is a result line, so the report's verdict is unchanged:
- `# stall witness, <fixture>: …` after a fixture that failed, or in which the main thread waited, or a background thread woke late, by 200 ms or more: the main
  thread's longest wait, a background thread's lateness, and the runtime's GC events (generation, reason, pause);
- `# leak census after fixture <n>: …` every 25 fixtures and at the end: the fixture contexts still alive 20 or more
  fixtures later, and the last collection's GC handle count;
- `# the run's GC events: …` and `# the run's GC: …` before the summary.

**The touch injector** (`tests/Reactor.Maui.DeviceTests.Injector`, a console project `run.ps1` builds after the app).
A full collection pauses every managed thread in the app, an injecting thread too (300–900 ms on the runner), and
Windows lifts a contact left without a frame for about half a second. So `WinTouch.Drag` and `CarouselPlatform.Drag`
send their frames to this process, which paces and injects them (`InputInjector` touch).
`Interaction_PanVelocity_UIStall_Windows` sends its mouse there too (`SendInput`; the flake ledger, round 4: a 271 ms
collection paused its in-process driver mid-drag).

*Protocol:* one line per command on stdin, one reply line per event on stdout.
- `gesture <id> <stepMs> <contacts> <frames> <keep> <hwnd> x y …` starts a gesture. The injector replies
  `moved <id> <maxGapMs> <qpc…>` after the last move, then `released <id> <maxGapMs> <qpc>`.
- `up <id>` releases a kept gesture. The injector repeats its last frame every 16 ms until then, for at most 10 s.
- `mouse <id> <hwnd> <op>;<op>;…` runs a mouse script: `m x y` an absolute move (physical pixels), `d` and `u` the left
  button, each at the script's time; `w <ms>` moves that time on; `f <slot> <ms>` waits, at most 3 s, for the app to
  set signal 0 or 1 (`TouchInjector.Signal`, its QPC in the shared memory), then moves the time to at least that QPC
  plus ms. Each input is spun to its time for the last 20 ms (a `Sleep(1)` can take a 15.6 ms tick). The injector
  replies `mousedone <id> <latestMs> <qpc…>`: how late the latest input went, and each input's time. The window check
  below applies before every input, and a script that stops with the button down releases it.
- `error <id> <reason>` replaces a gesture's later replies. The injector sends it, releasing (cancelling) any contact,
  when a command is bad, an injection throws, or the hold reaches its 10 s cap. It also sends it when a window check
  fails. On every frame, the window in front must belong to the app and have the same root owner
  (`GetAncestor(GA_ROOTOWNER)`) as `<hwnd>`, so the target's own popups pass and another window of the app doesn't. A
  missing or invalid `<hwnd>` fails closed. No window in front, as during an activation handoff, counts as unknown
  until 3 checks in a row (about 50 ms). `Touch_InjectorWindowGuard_Windows` covers both cases: a second app window in
  front cancels a held gesture, and the main window in front lets it be released.

A shared memory-mapped file, `Local\ReactorTouchInjector-<app pid>`, holds the current gesture's id, press QPC and
release QPC, written before each event, and the two mouse-script signals. The app reads whether the contacts are down, the frames injected so far and
the release time without a reply: `WinTouch.IsDown`, `FramesInjected`, and `CarouselPlatform.LastLiftAt` for the
current gesture.

*Lifetime:*
- the injector ends, releasing any contact it holds, when its stdin ends or the app's process exits;
- the app puts it in a kill-on-close job object;
- the app fails the pending replies of an injector process whose output ends (that process's own, never its
  replacement's), and bounds each wait.

*Location and fallback:* `run.ps1` sets `REACTOR_TOUCH_INJECTOR` to its build. Without that variable, the app looks
only at `tests\Reactor.Maui.DeviceTests.Injector\bin\<configuration>\net11.0-windows10.0.19041.0\`. When there is
no build (an IDE launch, `-NoBuild` without one), it injects in process, as before. `REACTOR_TOUCH_INJECTOR=inprocess`
forces that, and is the mutant. `WinTouch.LastInjector` names which injector a gesture used.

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
missing Windows readback or driver in the test platform (fix first, then read the row), **D** a product port the
split defers (revision 1: the carousel's, 4g-3). **Revision 1:** every I classification is **provisional** until that
family's Windows instrument exists and its positive control has been seen to work on Windows; a row whose control
then fails, or whose oracle then fails, is re-triaged, never kept as I by default.

| Row | Fixture(s) | Result | Class | Reading |
|---|---|---|---|---|
| **B1** | 1–65 not listed below (`Counter_*`, `Grid_*`, `Keyed_*`, `Label_*` on both registries; `Echo_ProgrammaticWrites_*`, `Echo_InputAfterUnmount_*`; `Page_Disappearing_*`; `Theme_*`; `Removal_*`; `NavigationHost_*` (9 of 10); `Shell_*` (13 of 16); `Dialogs_OneButtonAlert`, `TwoButtonAlert`, `Prompt`, `Declarative`, `OnAModalOpenedAfterAnEarlierDialog`) | **49 pass**, the same on the Dev Box and on CI | — | the renderer mounts, updates, keys, navigates, runs Shell and the queue's own dialogs on WinUI-backed MAUI |
| **B2** | `Entry_ControlledValue_IsCorrectedOnThePlatform` [controls], [direct] | fail: "timed out after 5000 ms waiting for the state to take the corrected value" | **I** (rev 1, provisional; was R?) — W22, W25: the correction works with every driver that raises the native event; `Platform.Type` moves to real typing (WE3) | W13.3 shows the instrument's path works: `TextBox.Text` reaches MAUI's `Entry.Text` (asynchronously, through `MauiPasswordTextBox.Password`, `TextChanged` raised twice). So the typed value reaches MAUI and Reactor doesn't take it into state: the controlled entry's echo handling on Windows is the suspect (WE3, step 0 of 4g-1) |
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
| **B79–B103** (except B83, B94, B88, B99) | `Ref_Focus*`, `ScrollView_ScrollTo*`, `ScrollView_ScrollBars_*`, `Entry_Selection_*`, `Entry_ReturnType_*`, on both registries | fail: "no platform scroll view", "no platform entry", "no platform target", "waiting for … platform focus"; a password entry read as its mask | **I** | `RefPlatform` has no Windows branch (focus, offsets, selection, return key, insets); `Entry_Selection_Characterization_Unfocused` read the `MauiPasswordTextBox`'s masked `Text` instead of `Password`. `ScrollView_ScrollToAnElement_Superseded` is B88/B99 (rev 1: R) |
| **B83, B94** | `RefreshView_UserRefresh_*` | skip: "this platform's refresh view offers no pull-to-refresh to trigger (WinUI)" | — | correct: WinUI's `RefreshContainer` needs touch or a programmatic `RequestRefresh` (a 4g-1 driver) |
| **B104–B108** | `WebView_*` (4), `CollectionView_RefsInItemComponents_*` [controls] | **pass** | — | WebView2 navigations, commands and cancellation work |
| **B109** | `Gate_CollectionView_SelectionChanged_InsideTheWrite` | fail: "a SelectionChanged caused by a write arrived after the write returned: selected item removed, selection left: [in selection b; LATE selection ]" | **M**, with Reactor's path proven (rev 1) | a spec 904 gate characterization of plain MAUI: on Windows one case's `SelectionChanged` arrives after the write. Before a Windows expectation is accepted, Reactor's declared-selection path is proven safe against that late echo (WSel1, W23) |
| **B110** | `Gate_CollectionView_BatchCompletionOrder` | skip: UIKit only | — | |
| **B111** | `Gate_RadioButton_CheckedChanged_InsideTheWrite` | **pass** | — | |
| **B112** | `Gate_RadioButton_NestedWrite_IsDelayed` | **hang**: the UI thread never returned (the app's own 30 s fixture timeout never fired); 35 minutes until the job's limit | **M** | plain MAUI templated radio buttons whose `CheckedChanged` handlers write each other's `IsChecked` (no Reactor): on Windows the nested writes never settle, as Android's native radio button did (the fixture's own comment). Spec 904's radio-button nested-write delay is re-checked on Windows, and the fixture gets a Windows premise or a bounded form |
| **B300, B301** | `Layouts_StyleMatrix` [controls], [direct] | **the process crashed** on both registries (`0xC000027B`) | **R?** | spec 905's style matrix (implicit styles over projected layouts) ends the process on Windows; a stowed WinRT exception, so a native layout or style write MAUI's Windows handler rejects. Step 0 bisects the matrix's cases (the fixture's own log names the case it reached) |
| **B365** | `NavigationStack_ModalIsShown_AndDismissalIsReported` | fail: "timed out waiting for the modal stack to empty" | **R?** | a modal's dismissal on Windows never empties MAUI's modal stack in this fixture; step 0: the dismissal path the fixture uses (`Platform.NativeBack`'s Windows fallback) against MAUI's Windows modal navigation |
| **B117, B135** | `CollectionView_Grouping` [controls], [direct] | fail: "no IView found on screen" | **R?** | a grouped `CollectionView` shows no item view on Windows (MAUI's Windows grouping is a `CollectionViewSource`); step 0 reads the native tree |
| **B113, B131** | `CollectionView_Layouts_Geometry` | fail: "the item spacing between rows: expected 10 ± 1, got 31.38" | **M** | WinUI's `ListViewItem` adds its own minimum height and padding around each item; Reactor shows MAUI's layout, so the expectation is per platform, or the item container's chrome is a Windows design question (step 0 measures the container) |
| **B126, B144** | `RadioButton_Content` | fail: "a content-only radio button is as wide as its content: expected 72 ± 2, got 120" | **R** (rev 1; was M) | WinUI's `RadioButton` style has `MinWidth` 120 (W19.1); spec 904's contract makes the content-only button its content's width, so Reactor's Windows template handles it (WRB1: `MinimumWidthRequest = 0`, W19.3); the expectation is unchanged |
| **B88, B99** | `ScrollView_ScrollToAnElement_Superseded` [controls], [direct] | fail: "finishes from two overlapping requests on WinUI: expected <2>, got <1>" | **R** (rev 1; was I) | the fixture's count is the bridge's own premise, `ScrollBridge.FinishesAccumulate` (`ScrollBridge.cs` 106): Windows gives one finish for overlapping requests in every shape (W20), so the renderer's expectation is wrong there (WSB1) |
| **B153, B161, B168** | `Characterize_StreamImage_LoadCount`, `Image_EqualSourceDoesNotReload` | fail: "timed out waiting for the decoded image" | **I** (rev 1; was M?) | the decode readback the fixtures wait on (`VisualsCharacterization.cs` 12–31) returns `null` on Windows: an instrument gap, not a MAUI defect; the readback gets its Windows branch (the `Image`'s `BitmapSource` pixel size after `ImageOpened`) and its positive control first |
| **I-rows, 113–373** (111 fixtures, both registries) | `CollectionView_*` selection and taps; `SwipeView_*`; `RadioButton_Groups`/`_Accessibility`; `Picker_ItemDisplay` (a `ComboBox`); `Label_Spans_Platform`; `ActivityIndicator_Platform`, `ProgressBar_Platform`, `DirectToggleColors` ("unsupported platform"); `FlyoutPage_*` and `Shell_FlyoutBehaviors_*` ("unknown platform"); `ToolbarItems_Platform`; ~~`CarouselView_*` and `Gate_CarouselView_*` (18: "waiting for the carousel's cells to be laid out")~~ (rev 1: **D**, deferred to 4g-3 as skips, WCar); `Animate_Channels`, `Animate_RenderMidTween`, `Transition_EnterExit`, `Animation_ThemeMidTween`, `Animation_Ports` (the animation readers return NaN on Windows); `Ghost_Isolation`, `Geometry_Presented`, `Input_Transparency`, `Gestures_Real`, `Bridges_LeafPrimitives` (hit-testing and taps: no driver); `Bridges_Topology`; `Layout_MixedInsert`, `Layouts_FirstDirectChild` (focus readback); `Theme_SameFrame`, `Theme_LiteralWins`, `Theme_Divergence`, `Theme_Eligibility`, `Styles_*` (native color readers return null); `Fonts_*` (no native text measurement); `Desktop_ToolTip_Readback` (`DesktopPlatform`); `Flow_*`, `Lifecycle_RTL`, `Semantics_Readback`, `Inclusion_Readback` (flow-direction and accessibility readers) | fail with "unsupported platform", "unknown platform", "n/a", NaN, "no platform view", or a positive control that can't see | **I** | the device tests' platform helpers (`Platform`, `RefPlatform`, `DesktopPlatform`, `AnimationInstruments`, `A11yPlatform`, `Pixels`, the look readers) have no Windows branch; each family's positive control failed rather than passing vacuously, which is the instruments working as designed. These are 4g-1's test-platform port, family by family, before their rows can be read |
| **Passing families, 113–373** | `NavigationHost_*` (10 of 12), `NavigationStack_*` (9 of 10), `Shell_*` (15 of 21), `WebView_*`, `Removal_*`, `Replacement_*`, `Disabled_*`, `Enabling_*`, `Spacing_*`, `FlexLayout_*`, `AbsoluteLayout_*`, `ContentView_*`, `Grid_*`, `Keyed_*`, `Counter_*`, `ErrorBoundary_*`, `Effects_*`, `Hooks_*`, `Tabs_*`, `Page_*`, `Inclusion_*` (4), `Theme_*` (4), `Animation_*` (4) and `Transition_*` (2), `Bridges_*` (3), `Interaction_*` (2), `Dialogs_*` (5), 15 characterizations | **124 pass in all** | — | |
| **Skips, 82** | no pixel capture on Windows (18: `Shapes_*`, `Gradients_*`, look rows); no host input driver (13); rotation (10, a phone or tablet's); `SystemBack_*` (6, "no back key", B71–B76); the dialog barrier rows (4, B67–B70); one platform's own rows (Android's theme defaults and repair hook, Apple's and Android's context menus, menu bar and keyboard order, window observers: 13); host-driven motion, appearance, locale and tree dumps (8); the indicator's pointer path and the prompt's typing (3, this revision's Windows skips); pull-to-refresh (2); others (5) | — | **T** where the reason names another platform (WR5), **I** where a Windows driver or capture is missing | the pixel capture (`RenderTargetBitmap`) and the input driver (W2) unlock 31 of them |

**Triage** (run 3, 373 fixtures): **124 pass, 82 skip, 167 fail.** Revision 1's classes for the 167: **renderer bugs or
suspects 12** (B6, B30, B66's crash, B88/B99, B117/B135, B126/B144, B300/B301's crash, B365),
**MAUI-on-Windows behaviours 8** (B3 ×2, B4 ×2, B109, B112's hang, B113/B131), **test premises 6** (B5 ×5, B78),
**deferred port 18** (the carousel, 4g-3, now skips), **missing Windows instruments 123, provisional** (B2 ×2, 25 in
B7–B103, 93 in 113–373, B153/B161/B168). Revision 0 had 10 R, 13 M, 6 T, 138 I. No family that has its Windows
instruments fails for an unexplained reason. New in revision 1's default suite: `CarouselView_Fallback_NoPort` ×2,
failing (R, WCar2).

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

**Revision 1's rows** (`WindowsCharacterization2.cs`, the same on-demand filter), run on `windows-latest`
(`47876854042`'s characterization job, at `12142147`, animation effects on; W25 at `051129d5`, `47879202082`; W23 with
its native readback at `61bab775`, `47881169150`). Each
answers a review item; each asserts only its positive control.

| Row | Measure | Result | Positive control |
|---|---|---|---|
| **W16** Dialog occupancy in one turn (blocker 6) | `foreign.ShowAsync()`, then in the same turn MAUI's public `AlertDialog.ShowAsync()`; per-frame popups; retries | same turn: **popups 0**, the foreign dialog not loaded, its operation `WaitingForActivation` (W16.2); the second `ShowAsync` **throws synchronously** `COMException 0x80000019` (W16.2), and again while the foreign one is open (W16.4); the foreign popup is open from the first frame (W16.3); after it closes a presentation succeeds (W16.5); a `ShowAsync` in the turn of the previous dialog's `Hide()` is accepted (W16.6). `AlertDialog` is public (W16.1) | the lone `AlertDialog`'s popups seen (2: the dialog and its smoke layer) |
| **W17** Retained menu-bar items (blocker 2) | Reactor's `NavigationStack` with a menu per page; the WinUI item captured, invoked through UIA and by its accelerator (`SendInput`) after a push, a second window's activation and its close | page a current: invoke and Ctrl+K run `a Copy` (W17.1–W17.2); **b pushed over a: a's retained item, invoked, runs `a Copy`** (W17.3), the bar shows b's menu and Ctrl+K runs nothing, Ctrl+J runs `b Copy` (W17.4); back on a the item is the same instance (W17.5); a second window active (`first Deactivated`, `second Activated`, W17.6): **the first window's item, invoked, runs `a Copy`** (W17.7), Ctrl+K nothing (W17.8); reactivated, Ctrl+K runs it (W17.10, `CodeActivated`); **the closed window's retained item runs nothing** (W17.11) | the current page's item runs (W17.1), the second window's own item runs (W17.9) |
| **W18** Title-bar regions (blocker 3) | `InputNonClientPointerSource` passthrough set around MAUI's `TitleBar` | a foreign region set first (W18.1) is **dropped when MAUI's bar installs** (it replaces the set, W18.2); content-slot removal leaves the removed button's rect (W18.3); refilling rewrites it (W18.4); whole-bar removal leaves the set, the handler still connected (W18.5); `DisconnectHandler()` leaves the set too (W18.6); a stale set carries over between fixtures (W18.0 holds W4's rect); a newer bar's set differs from the older's by value here but can coincide (W18.8) | the foreign region read back (W18.1) |
| **W19** The content-only radio button (blocker 5) | MAUI `RadioButton` with a `ContentPresenter` template around a 72-wide content; `MinimumWidthRequest`, native `MinWidth` | native `RadioButton`, `MinWidth` 120 from the style (no local value), **120 wide**, no glyph (W19.1); the default template also 120 (W19.2); **`MinimumWidthRequest = 0` → native `MinWidth` 0 (local), 72 wide**, as the content (W19.3); widening the content to 90 follows (W19.5) | both widths read |
| **W20** Overlapping scroll finishes (B88/B99) | Reactor's `ScrollView` on both registries, `ScrollToAsync` pairs; the bridge's `FinishCount`, the native `ScrollViewer`'s final `ViewChanged` | sequential: 2 finishes, 2 final views (W20.1); **overlapping 50 ms apart, same turn, animated then unanimated, 150 ms apart, unanimated twice: 1 finish and 1 final view every time**, and MAUI leaves the first request's task incomplete (W20.2–W20.6), on both registries | two sequential scrolls finish twice |
| **W21** Requests during a navigation (W14/WN1) | a request from inside the incoming page's `Appearing`, or in the push's own turn | `Appearing` at 7–8 ms, the push complete at 14–17 ms; a pop, a pop to root, a second push from `Appearing` land with stacks `[root]`, `[root]`, `[root,detail,another]` (W21.1–W21.4); a window-page swap from `Appearing` lands (W21.5); an alert from `Appearing` is shown (W21.6); a pop or push in the push's turn land (W21.7–W21.8); nothing crashed | no request: `[root,detail]` (W21.0) |
| **W22** The controlled entry, traced (B2, WE3) | Reactor's uppercase-five entry on both registries; native `TextChanged`, MAUI's `TextChanged`, `onChanged`, renders, with times | **real keys (`SendInput`) reach it on both registries**: `onChanged 'abcxy'`, render `'ABCXY'`, the native follows (W22.3); a declared value raises MAUI's and the native `TextChanged` (1–5 ms later, after the write returned) and **no `onChanged`** on either registry (W22.2, W22.5): the delayed echo is absorbed; **a declared value and an input before its render: the input is overwritten and never reported** (W22.4: `'typed'` lost, both registries); input then unmount in one turn: the native event arrives, nothing reported (W22.6). `TextBox.Text` right after load reached Reactor on `[direct]` (W22.1: `HELLO`) but raised **no** native `TextChanged` on `[controls]` (W22.1) | an `onChanged` seen (W22.3) |
| **W23** Declared selection vs a late echo (B109) | Reactor's single-selection `CollectionView` with an accepting `onSelectionChanged`; MAUI's `SelectionChanged`, the native `ItemsView`'s, Reactor's reports | MAUI 11's Windows `CollectionView` is **WinUI's `ItemsView`** (`Items2.MauiItemsView`, W23.0), whose source is an `ICollectionView`; MAUI's `SelectionChanged` for a declared write **arrives after the write**, in a later turn (W23.1, W23.3; in W23.2 c's arrives before d is declared), the native selection follows the declaration (`0:1`, `0:3`, `0:5`, none), yet **Reactor reports nothing** for any declared change: one key, two across frames, two in a turn, none, B109's own case (the selected item removed and the selection cleared in one render, W23.5) and a declared item removed (W23.6); a native selection outside Reactor's write is reported **once** (W23.7); **a native selection made before a pending declared write's render is overwritten and never reported** (W23.8: b lost, the native ends `0:0`) | the native selection reported (W23.7) |
| **W24** Restoring native values (WCX2, WK2, G-9) | a text block's `ContextFlyout`, a text box's `TabIndex`/`IsTabStop`/`IsEnabled`, a progress bar's foreground across a theme change | flyout default `TextCommandBarFlyout`, no local value (W24.1); **a custom prior value is lost by `ClearValue`** (W24.2) and restored by writing back the recorded local value (W24.3); no prior: `ClearValue` returns the same default instance (W24.4); a handler replacement creates a new native and **the old one keeps Reactor's flyout** (W24.5); text box defaults `int.MaxValue`/`true`, **`IsEnabled` a local value set by MAUI** (W24.6, W24.8); a custom `TabIndex` lost by `ClearValue` (W24.7); progress: `ClearValue` returns the theme brush and **follows a theme change like a fresh bar** (`#FF4CC2FF` in dark), **writing the old brush back stays on the old theme** (W24.9–W24.11) | the red read back |
| **W26** When MAUI writes the regions (WT2, revision 2) | `RegionsChanged` with a write-scope flag; the set after MAUI's install, a Reactor-style write, an unrelated layout, a title change, a resize, a foreign write, a slot removal and refill, whole removal (`47885557525`) | `RegionsChanged` is raised **inside** `SetRegionRects` (W26.1, W26.3); MAUI's install replaces the set (W26.2); **MAUI rewrites the whole set on every layout** — unrelated (W26.4), title (W26.5), resize (W26.6, the rect moves to `690,0`) — overwriting a Reactor-style write (W26.4 after W26.3) and a foreign one (W26.8 after W26.7); after the trailing slot's removal it rewrites the **stale** `570,0,32×32` (W26.9) until a slot is filled (W26.10: `563,0,39×32`); after whole removal nothing writes and the set stays (W26.11) | the probe's own write read back (W26.1) |
| **W25** B2's drivers | the baseline's uppercase entry, typed by `TextBox.Text` at load, after focus, after a settle, and by `SendInput` | every driver reaches the state and the correction (`State: HELLO`, the field `HELLO`) on both registries, **except `TextBox.Text` at load on `[controls]`**: there the native text box raises **no** `TextChanged` (0 events, `IEntry` empty), so nothing reaches MAUI or Reactor; `SendInput` typing raises 7 and works on both | the state reached (`SendInput`, both registries) |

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
6. **Revision 1's rows sharpen four rules into Reactor fixes** (Q-3): the menu bar's guards are open on Windows today
   (W17), MAUI's title bar overwrites and then strands the window's regions (W18), the content-only radio button's
   width and the scroll bridge's finish count are Reactor premises WinUI breaks (W19, W20), and a declared entry write
   can swallow input that hasn't been reported yet (W22.4). The same-turn dialog race has no public barrier, but the
   presentation itself throws synchronously and catchably (W16), which makes Reactor's own presentation the barrier.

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
- **WR2 (built in revision 1). The gate fails closed.** Revision 0's verdict accepted the app's done marker without
  checking how the app exited, and the workflow only warned when it couldn't turn animations on, after which the
  animation and input fixtures skipped and the run read green. In **gate mode** (`run.ps1 -Gate`; the push's default
  suite always, a dispatch with `gate=true`) the run passes only when **all** of these agree:
  1. **one** TAP plan `1..N`, and results numbered exactly `1..N`, each once (no gap, duplicate or extra);
  2. the last segment printed **exactly one** done marker, and its `exit=` equals the process's exit code (a marker
     with `exit=0` from an app that then exited `0xC000027B`, or never exited, fails);
  3. no `not ok`, and `crashes and hangs 0` (a crash or a hang is a failure of the fixture that was running, never a
     missing report);
  4. the **prerequisites are effective in the app's own session**: the runner prints `# windows prerequisites:
     animations True; input desktop open; foreground …`, measured by the APIs the fixtures use (`UISettings`,
     `OpenInputDesktop`); a missing line, animations off or no input desktop fails the gate. The workflow's
     animation step also exits non-zero in gate mode when `SPI_GETCLIENTAREAANIMATION` still reads off after the set;
  5. every skip is listed in the **skip inventory** (`windows-skips.tsv`: fixture, class, the reason's text) with an
     accepted class and the same reason; an unlisted skip, a listed one with another reason, or one of class
     `pending-4g-1` fails.
  6. **success**: the marker's exit **and** the app's exit are both `0` (revision 2: agreement alone isn't success; a
     marker and an app both exiting 1 fail even with every line `ok`), in gate mode and outside it;
  7. **which runs are gates** (revision 2): `Get-RunMode` (in `RunGate.ps1`) decides it once per job for every step
     (the motion step and the run): **every automatic run — a pull request, a push to any branch — is a gate unless it
     runs the characterization suite**; a manual dispatch is diagnostic unless it asks for the gate; an unknown event is
     a gate; if the decision's output is missing, the steps read it as a gate. Automatic runs take the default suite
     (the matrix's `selected` exists only for dispatches) and ignore any filter.
  The verdict is a pure function (`RunGate.ps1`) with its own tests (`RunGate.Tests.ps1`, in the build job): a
  complete passing run passes (positive control), each of 17 fail-open cases fails (revision 2 adds the matching
  non-zero exits, in and out of gate mode), and 9 cases fix `Get-RunMode`'s table; four checks were mutation-checked
  (the exit agreement, the cardinality, the success rule and revision 0's gate expression → their tests fail).
  Characterization and diagnostic dispatches stay diagnostic: the same checks are printed as `# warning:` lines and
  don't fail the job.
- **WR3. Host settings on Windows.** Motion is the workflow's step (E10), logged before and after; a fixture that needs
  reduced motion sets the system value itself through `SystemParametersInfo` and restores it (the app may, unlike on
  iOS and Android), opt-in like `run.sh`'s `REACTOR_HOST_MOTION`. Theme (`REACTOR-LOOK-TOGGLE-SYSTEM`) likewise, through
  the personalization setting, saved and restored. The accessibility dump is UI Automation's tree from outside the
  process (`winapp ui`), opt-in.
- **WR4. One report, both registries**: the default suite's `[controls]`/`[direct]` pairs run in the same process, as on
  the other platforms.
- **WR5. Skip reasons name Windows, and the inventory classifies them.** Every `#else` branch that skips gets a
  Windows reason (B67–B77 say "Android" or "iOS and Mac Catalyst" today). `windows-skips.tsv` gives each a class:
  **not-applicable** (the platform has no such thing: rotation, an iPad's sheet, Android's repair hook), **deferred-4g-2**
  or **deferred-4g-3** (a product port explicitly scheduled later: the carousel's port-dependent fixtures, 21 rows), or
  **pending-4g-1** (an instrument or driver 4g-1 must add: pixel capture, host input; 57 rows at revision 1). The gate
  accepts the first three and refuses the last, so 4g-1 can't close with an instrument gap hidden as a skip; the report
  lists every skip with its class (WR6).
- **WR6. A green 4g-1 baseline says what it covers.** The gate report sorts every fixture into **supported** (passes on
  Windows), **not applicable**, **deferred port** (named sub-phase) and — only before 4g-1's gate — **instrument gap**
  (pending-4g-1); 4g-1's gate requires the last to be empty. A deferred port's fixture keeps a falsifiable Windows
  fixture for what Windows does today (WCar's `CarouselView_Fallback_NoPort`).

### 4.3 Dialogs (WD) ⟨B66, W15, W16⟩

Revision 0's WD3 left one ordering to MAUI: a foreign `ShowAsync` and Reactor's presentation in the **same turn**. W16
characterizes exactly that ordering: right after `foreign.ShowAsync()` returns, **no popup is open yet** (`popups 0`,
the dialog not loaded, its operation `WaitingForActivation`; W16.2), so no check of the open popups can see the
reservation; the popup is there by the next frame (W16.3, every frame `2L`). A second `ShowAsync` in that turn, on
MAUI's **public** `Microsoft.Maui.Controls.Platform.AlertDialog`, **throws synchronously**: `COMException 0x80000019`
("An async operation was not properly started", W16.2), and keeps throwing synchronously while the foreign dialog is
open (W16.4); after it closes, a presentation succeeds (W16.5). A `ShowAsync` in the same turn as the previous dialog's
`Hide()` is accepted (W16.6). MAUI's path dies because that synchronous throw happens inside `async void
OnAlertRequested`; called by Reactor, it is an ordinary, catchable exception. No public API exposes WinUI's
reservation, so the barrier is the presentation itself.

- **WD1. One dialog per XAML root, checked each turn.** On Windows `IDialogPlatform.IsDialogShown(window)` is true while
  **any** `ContentDialog` is open among the window's XAML root's popups (`VisualTreeHelper.GetOpenPopupsForXamlRoot`),
  the queue's own or a foreign one; the queue's frame-scheduled re-check (`ScheduleFrame`) resumes it when none is. An
  action-sheet flyout doesn't count (it isn't a `ContentDialog`; W15.1). This check catches every dialog opened in an
  earlier turn.
- **WD2. Reactor presents alerts and prompts itself, through MAUI's public Windows types** (revised G-3). On Windows the
  dialog platform builds MAUI's public `AlertDialog` (alerts) or `PromptDialog` (prompts) with the configuration MAUI's
  `AlertManager.Windows` applies (title, message, primary = accept, secondary = cancel, `VerticalScrollBarVisibility
  Auto`, the window content's `RequestedTheme`, the flow direction from the request or the page, the window's
  `XamlRoot`; for prompts input, placeholder, `MaxLength`, keyboard and the primary default button), all public
  members, and calls `ShowAsync()` itself inside `try`, so the same-turn ordering of W16.2 is a caught exception. MAUI's
  `DisplayAlertAsync`/`DisplayPromptAsync` path, and its `async void`, are no longer on Reactor's Windows path. Action
  sheets stay MAUI's (a `Flyout`, which doesn't take the single-dialog slot). No private MAUI member is touched.
- **WD3. The busy exception re-queues; nothing is dropped or doubled.** A presentation that throws the busy
  `COMException` (HRESULT `0x80000019`, matched exactly, whether thrown by the call, as W16 measured, or faulting the
  awaited operation; any other exception propagates as today) leaves the request at
  the head of the queue, **not presented** (its dialog object is discarded, never shown twice), and the queue waits for
  the next scheduled check, where WD1 sees the foreign dialog and holds. The request is released only when a check finds
  **no** open `ContentDialog` **and** the presentation itself succeeds. *Mutant (the review's): release without
  rechecking occupancy* — re-present at the next frame regardless of WD1, or treat the caught exception as "shown" → the
  device fixture sees a second throw logged or the request answered without a dialog.
- **WD4. Identity by object.** The held state is the open `ContentDialog` instances, read each check, never a count or
  a title; a foreign dialog titled like the queue's is never taken for it (spec 903's rule, unchanged). The queue's own
  presentation is the dialog object WD2 created, kept for the answer.
- **WD5. The healthy queue stays blocked across several checks.** The device fixture opens a foreign `ContentDialog`
  and, **in the same turn**, requests a Reactor alert; then it lets **at least five** scheduled checks pass (counted by
  a test seam on the queue's check, not by time) while the foreign dialog stays open, and asserts at each: one dialog
  open (the foreign one), the request unanswered, no further busy exception after the first. Then it closes the foreign
  dialog and asserts Reactor's alert is shown **once**, answered through its button, and the process alive. Positive
  control: the same fixture's alert without a foreign dialog is shown at the first check. Variants: the foreign dialog
  opened in an earlier turn (WD1's path), a prompt instead of an alert, and the foreign dialog hidden in the same turn
  as Reactor's request (W16.6: presented at once).
- **WD6. Parity with MAUI's own alert.** A fixture presents the same alert through plain MAUI (`DisplayAlertAsync`, no
  foreign dialog) and through Reactor, and compares the two dialogs' title, content, button texts, theme, flow
  direction and scroll setting (positive control: the comparison sees a deliberately different title). The fixtures'
  Windows premises (B8's action-sheet walk, B9's sampler on the popup's `Opened` event) are fixed before the dialog rows
  are read.

### 4.4 Entry text and echoes (WE) ⟨B2–B4, W13⟩

- **WE1. The platform's order.** Windows raises the entry's change after the synchronous controls' (B4); the fixtures
  compare reports per input, not their interleaving across controls, on every platform.
- **WE2. Coercion is per platform; Reactor doesn't truncate** (Q-1 decided). Reactor shows what MAUI's handler shows:
  MAUI's Windows entry truncates to `MaxLength` a text changed after load but keeps one declared before load (W13.1–
  W13.2); Reactor doesn't coerce the declared value itself. The coerced-writes fixture expects the platform's value on
  Windows and still asserts that nothing is reported; the difference is to be filed upstream (pending approval, §9.4).
- **WE3. The controlled entry on Windows: traced first, then designed** (revised; revision 0 prescribed a deferred echo
  arm without a trace). W22 traces both registries with the native `TextChanged`, MAUI's `TextChanged`, Reactor's
  `onChanged` and the renders, timed:
  - **Real input works on both registries** (W22.3: `SendInput` keys → `onChanged 'abcxy'` → render `'ABCXY'` → the
    native shows it). The controlled correction is a **coerced echo**: its own `TextChanged` reports nothing.
  - **Delayed echoes are absorbed**: a declared value's native `TextChanged` arrives 1–5 ms **after** the write returned
    (outside `EchoGuard`'s synchronous scope, `EchoGuard.cs` 11), and reports nothing on either registry (W22.2,
    W22.5), because the value it carries is already the declared one (MAUI's `Entry.Text` on `[controls]`, the direct
    entry's value on `[direct]`). The rule stays value-matched, not scope-matched; no deferred arm is added. The device
    fixture asserts it with a declared value and a declared value equal to the current one.
  - **Retirement**: input followed by an unmount in the same turn raises the native event after the unmount and reports
    nothing (W22.6).
  - **B2** is the instrument, not the renderer (provisional, I): the controlled correction works with every driver
    that makes the native text box raise `TextChanged` (W25: focus first, a settle, or real keys, both registries),
    and the only failing path is `TextBox.Text` written at load on `[controls]`, where the native raises no event at
    all (W25, W22.1). `Platform.Type` on Windows types the real way (focus, then `SendInput` keys, as WI1), and B2 is
    re-read with it; a failure then is R.
- **WE4. Input that arrives before a declared write's render is reported, not overwritten** (new; W22.4). On Windows the
  native text changes before its `TextChanged` is delivered, so a render that writes a declared text in between
  overwrites the user's text, and the late `TextChanged` then carries the declared value: the input is lost and never
  reported (W22.4: `'typed'` lost on both registries). On Apple and Android the change is reported synchronously, so
  the app answers it first. The rule: before writing a declared text to a Windows entry, Reactor compares the native
  text with the **last text it reconciled** on that native (the last it wrote or reported); a difference is input in
  flight, which Reactor reports through `onChanged` first (once: its own later `TextChanged` then matches and reports
  nothing) and the write proceeds with the render that follows the app's answer. *Mutant:* write without the check →
  the input-before-render fixture loses the typed text and reports nothing. *Oracle* (`Entry_InputBeforeRender_Windows`,
  both registries, input by `SendInput` and by `TextBox.Text`): the typed text is reported exactly once and the field
  ends with the app's answer to it; positive control: the same input without a pending declared write is reported once.

### 4.5 Navigation, Shell (WN, WS) ⟨B5, B6, W14⟩

- **WN1. In-flight coverage by deterministic interposition** (revised: a short window isn't an absent one). A Windows
  push completes a few milliseconds after it returns (W14), too short to hit by waiting, but it has fixed points inside
  it: the incoming page's `Appearing` runs **before** the push completes (W14: 8 ms against 13 ms; W21: 7 ms against
  14–17 ms), and a request made in the push's own turn is also made while it runs. W21 shows each kind of request
  landing there, every time, with a defined end state: a pop, a pop to root and a second push from inside
  `Appearing` (W21.1–W21.4), the window's page replaced from inside `Appearing` (W21.5), an alert requested there
  (W21.6), and a pop or a push in the push's own turn (W21.7–W21.8); the positive control (no request) ends `[root,
  detail]` (W21.0). The five B5 fixtures keep their mid-flight phases on Windows by issuing their request from the
  incoming page's `Appearing` (or, for "during repeated pushes", from each push's turn), event-driven, never by a delay,
  and assert that the request was made while the push was incomplete (the push task's state at the request, logged) —
  so a fixture that misses the window fails instead of passing vacuously. `WindowPageSetter`'s wait (an Android
  workaround) stays inert on Windows. No interposition crashed.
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
- **WM2'. Plain-MAUI behaviours** (B113, B112): B113's item spacing gets a Windows expectation with the measured
  container chrome (step 0 measures `ItemContainer`'s padding and minimum height) unless the measurement shows Reactor
  adds it; B112's nested write is checked against Reactor's own radio-button delay (Q-3's rule: Reactor fixes what it
  causes; a plain-MAUI loop Reactor's path can't reach is to be filed upstream, pending approval). B109 is WSel1; B126/B144 WRB1;
  B153/B161/B168 are instrument gaps (§3.2).
- **WPB1. The progress bar's color, for the bars Reactor colored** (spec 904 §4.15, G-9, revised). MAUI's Windows
  handler leaves a cleared `ProgressColor` drawn (W10.3: red stays, a local value), and so does Reactor's removal
  (W10.5: green stays). Scope: only a progress bar whose `ProgressColor` **Reactor** set (a declared color later
  removed); a plain MAUI bar, or one whose color the app set outside Reactor, is MAUI's. The restore is WCX2's rule on
  `Control.ForegroundProperty` of the recorded native: the prior local value is recorded before Reactor's first color
  write (on every default bar: none, W24.9), and at the clear, while Reactor still owns the foreground, `ClearValue`
  (no prior) or the prior value is restored. `ClearValue` is what brings the **theme resource** back: the cleared bar
  follows a theme change exactly like a fresh bar (W24.10: both `#FF4CC2FF` in dark), while writing back the brush read
  before (`#FF0067C0`) stays on the old theme (W24.11). *Mutants:* the branch off (the old color stays); restore by
  writing the default brush (stuck across a theme change); clear a bar Reactor never colored; clear over a newer
  owner. *Oracle* (`ProgressColor_Clears_Windows`): after the clear, `ReadLocalValue` is unset and the foreground equals
  a fresh bar's, **in both themes** (the theme flipped on the window content and back); positive control: the declared
  color read back while set.
- **WRB1. The content-only radio button is as wide as its content on Windows** (blocker 5; G-12). Spec 904 (the
  template, and `RadioButton_Content`'s oracle) makes a content-only radio button's frame its content's; WinUI's
  `RadioButton` style has `MinWidth` 120 (W19.1: no local value, native and MAUI 120 wide around 72 of content; no
  glyph drawn, the native content a `ContentPanel`), which violates Reactor's contract, so Reactor fixes it. W19.3:
  MAUI maps `MinimumWidthRequest = 0` to the native `MinWidth` (local 0), and the button is then exactly its content's
  width (72, and 90 when the content widens, W19.5). The rule: for a radio button whose template Reactor sets to the
  content-only `ContentPresenter` (`IsIndicatorVisible = false`), Reactor writes `MinimumWidthRequest = 0` on Windows
  **unless the element declares a minimum width**, and clears it (MAUI's default returns) when the radio button stops
  being content-only or the app declares one; the default template (with the glyph) keeps WinUI's 120, like WinUI's own
  radio button. Public MAUI property only; no native write. The expectation is unchanged. *Mutants:* no write (B126's
  120); write it on the default template too (the glyph's button shrinks below WinUI's); overwrite a declared minimum.
- **WSB1. The scroll bridge's finishes on Windows** (B88/B99; G-13). `ScrollBridge.FinishesAccumulate` is `true`
  everywhere today (spec 904 §2.15: one finish per request on Apple and Android), and the bridge expects one more finish
  per overlapping request (`Expect()`). On Windows two overlapping animated requests produce **one** finish and one
  final `ViewChanged`, in every shape W20 measured on both registries: 50 ms apart, the same turn, animated then
  unanimated, 150 ms apart, two unanimated in one turn (W20.2–W20.6), while two sequential requests produce two (the
  positive control, W20.1); MAUI never completes the superseded request's own task (`WaitingForActivation`). So the
  bridge's expected count after an overlap stays at 2 and the second request resolves only by the settle bound — a
  broken premise in the renderer, not a MAUI defect. The rule: `FinishesAccumulate` is a per-platform constant, `false`
  on Windows (`Expect()` sets 1), with the W20 shapes as its evidence; `ScrollView_ScrollToAnElement_Superseded`'s
  oracle stays `FinishesAccumulate ? 2 : 1`, now 1 on Windows. *Mutant:* `true` on Windows → the superseded fixture's
  count fails and the second scroll's completion waits for the settle bound (its timing assertion fails).
- **WSel1. Declared selection against a late echo** (B109). The review asked for proof that Reactor's explicit-selection
  path stays safe against the late echo before a Windows expectation is accepted for B109's plain-MAUI
  characterization. W23 is that proof: on Windows MAUI's `SelectionChanged` for a declared write arrives after the write
  (MAUI 11's `ItemsView`-based handler forwards it a turn later), and Reactor reported **nothing** in every declared case,
  including B109's own (the selected item removed and the selection cleared in one render) and a declared item removed,
  while a native selection outside its write was reported once (the positive control). So B109 keeps its
  classification (M, plain MAUI's ordering) and gets a Windows expectation ("late" allowed on Windows for that case),
  **and** Reactor's path gets its own Windows gate fixture: `CollectionView_DeclaredSelection_LateEcho_Windows` (W23.1–
  W23.7 as assertions, both registries) whose mutant — Reactor's selection echo matched only inside the synchronous write
  scope — reports the late echoes. The value-matched echo rule (the declared keys compared with what MAUI reports) is
  the one that holds.
- **WSel2. A native selection before a pending declared write is reported, not overwritten** (new, W23.8; WE4's rule
  for selection). MAUI's Windows handler forwards a native selection a turn later, so a render that writes a declared
  selection in between overwrites the user's choice and its late event matches the declared value: the choice is lost
  unreported (W23.8: b lost). Before writing a declared selection on Windows, Reactor compares the native
  `ItemsView`'s selection (its public `SelectedItems`, mapped to keys) with the last selection it reconciled; a
  difference is input in flight, reported through `onSelectionChanged` first, once. *Mutant:* write without the check
  → W23.8's shape loses the selection. *Oracle:* the native choice is reported exactly once and the list ends with the
  app's answer; positive control: W23.7's plain native selection reported once.
- **WA1–WA3. Animations on Windows** (spec 905 §3): Reactor's animations run on MAUI's Tweener, which is
  platform-neutral, and they animate on Windows (W12: 10 interpolated opacities over 600 ms). Reduced motion follows
  MAUI's ticker, whose Windows source is `UISettings.AnimationsEnabled` (W1.6, both ways), so Reactor's existing
  `SystemEnabled` path covers Windows; the device-test sampler and the benchmark's frame timer got Windows branches
  (`CompositionTarget.Rendering`). In run 3, 4 `Animation_*` and 2 `Transition_*` fixtures pass; the rest fail because
  the animation readers (`AnimationInstruments`' native value reads) return NaN on Windows (I-rows), each caught by its
  positive control. Once the readers exist, row 101's "Windows (4g)" leaves the unsupported list, or the specific gaps
  replace it.
- **WCar. The carousel on Windows** stays on MAUI's `Position` fallback (spec 904 §5.13) until 4g-3 (decided, after
  4g-2). Its port-dependent fixtures (21 rows: 9 `CarouselView_*` on both registries and 3 `Gate_CarouselView_*`, which drive or read the port,
  `CarouselFixtures.cs` 88's `ShowCarouselApp`) **skip with "deferred to 4g-3: needs the carousel's Windows port"**,
  inventoried as `deferred-4g-3` (WR5), instead of failing as instrument gaps; the fallback is covered now by
  `CarouselView_Fallback_NoPort` (both registries; Windows only, where no port exists): no port (the premise); the
  declared position centered natively at mount, nothing reported; a declared change shown, nothing reported; MAUI's own
  `Position` change reported once and accepted; a refused change reported once and MAUI's `Position` restored to the
  declared one, the declared item centered again. *Mutants:* report declared writes (the echo scope off); don't
  restore a refusal.
- **WCar2. MAUI's load-time reset isn't input** (new; R, found by the fallback fixture on CI, `47881169150`). With a
  declared position 1 at mount, MAUI's Windows carousel resets `Position` to 0 while it loads (W11.1's `0 → 1 → 0`), and
  Reactor's fallback **reports that reset as the user's change**: at mount `Position 0`, `reports [0]`, the app (which
  accepts) moved to page 0 and the declared 1 was lost (`CarouselView_Fallback_NoPort`, both registries). The reset is
  MAUI's; reporting it as input is Reactor's. The rule: until the native list has loaded and laid out its scroll viewer
  (the handler's platform view loaded with a non-zero viewport), a `Position` change MAUI makes is not reported; once
  loaded, Reactor writes the declared position in the echo scope if MAUI's differs. *Mutant:* report from mount (today)
  → the fixture's "nothing reported at mount" and "the declared position shown natively" fail. W11 sets its premises: the pager is a `ListViewBase` with a `ScrollViewer` and a looping extent; MAUI reports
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
  **As built: PENDING-MANUAL** (orchestrator's decision). On `windows-latest` `dotnet watch` launches the app and sees
  each edit, but answers every one, a method-body edit to a file the launched project compiles, with "No managed code
  changes to apply"; so the edit's effect never reaches the app and the positive control (the re-render with the edited
  text) can't be shown. One focused attempt checked the two candidates: the edited file is the launched project's (its
  `Compile` items list it) and the edit is a method body; the RuntimeIdentifier on the app project only (a global one
  breaks the design-time build, NETSDK1082) changes nothing. The CI job stays as a **diagnostic** (`continue-on-error`,
  not part of the gate). The automated evidence is the headless hot-reload suite (`NavigationHotReloadTests`,
  `ElementRefHotReloadTests`: Reactor's update handler re-renders every live root and keeps state and refs), which is
  platform-neutral. Owed, manual: Visual Studio Hot Reload on the Dev Box once it is unparked, and `dotnet watch` on a
  local Windows machine, each with a positive control (an edited label text the app shows) and a negative one (a rude
  edit reported as needing a restart).

## 5. 4g-2: the desktop window features

### 5.1 Window properties (WW) ⟨W3⟩

- **WW1. WinUI's names.** A MAUI-side `WindowSpec` record (in `Microsoft.UI.Reactor.Maui.Hosting`): `Title`, `Width`,
  `Height`, `MinWidth`, `MinHeight`, `MaxWidth`, `MaxHeight`, `StartPosition`, `ManualPosition`, with WinUI's meanings
  (DIPs; `null` is "not declared"). *As built (review M9):* `StartPosition` has WinUI's `Default` and `Manual` (the
  positions MAUI's window can honour; WinUI's centring values aren't offered) and WinUI's invariant, `ManualPosition`
  set exactly when it is `Manual`, so one spelling works on both renderers. `ReactorWindow.Update(WindowSpec)` diffs it, as WinUI's (spec 054 G3); `ReactorApp.OpenWindow`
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
- **WT2. Removal is a deferred cleanup of the exact instance, and restores the regions Reactor's bar caused**
  (revision 2: the baseline survives replacements, nothing foreign is adopted, both repairs check ownership). The
  mechanics, with public APIs only (`InputNonClientPointerSource.GetForWindowId(appWindow.Id)`,
  `GetRegionRects`/`SetRegionRects`, `RegionsChanged`):
  - W18: MAUI's `TitleBar` **replaces the window's whole passthrough set** at install (a region set before is dropped,
    W18.2), leaves its last set after its content or the whole bar is removed (W18.3, W18.5) and after
    `DisconnectHandler()` (W18.6), and its handler stays connected (W18.5). A newer bar's rects can equal an older
    one's by value (W18.8).
  - W26: while its bar is installed **MAUI rewrites the set on every layout of the window**, related or not: an
    unrelated layout, a title change, a resize (W26.4–W26.6), and it overwrites any other writer's set at the next
    layout (W26.3: Reactor-style, W26.8: foreign). After a slot is removed it keeps rewriting the removed slot's
    **stale** rect (W26.9: `570,0,32×32` with the slot gone) until a slot is filled (W26.10). After the whole bar is
    removed nobody writes (W26.11). `RegionsChanged` is raised **synchronously inside** `SetRegionRects` (W26.1,
    W26.3: "during our write"), so every write is attributable to whoever was writing.

  The rule (revision 3: an ownership contract by **subtraction**, not restoration; revision 2's bounds-based
  attribution is dropped, because `RegionsChanged` separates Reactor's scoped writes from outside ones but not MAUI's
  from foreign code's: a foreign rect inside the bar, like W26.7's `100,2,10×10`, would have been taken for MAUI's):
  1. **One record per window, carried across replacements.** A record keyed by the MAUI `Window` object (a
     `ConditionalWeakTable`, dropped at the window's `Destroying`, WM4) holds: the **baseline** (the window's set
     captured when a Reactor bar is assigned to a window that has **no** record), the **owner** (the bar instance
     Reactor assigned, with an epoch), the owner's captured handler, the **stale rects** (below), and **`Written`**:
     the exact set of Reactor's last own write for this owner, valid only while no outside write has happened since.
     When bar B is assigned while A still owns the record (A replaced before its deferred cleanup ran), the record and
     its baseline are kept: **B inherits the original baseline**, never A's regions; A is retired (owner B, epoch + 1,
     A's stale rects and `Written` dropped). A's cleanup, whenever it runs, finds it isn't the owner and only
     disconnects A's own captured handler: it writes no region.
  2. **Every outside write is unknown.** `RegionsChanged` raised inside Reactor's write scope is Reactor's; every
     other change — MAUI's handler, foreign code, anything — is **unknown** and invalidates `Written`. Reactor never
     classifies an outside write by its geometry and never adopts a rect from the window's set. It reads the set only
     at its own write points.
  3. **Proven rects.** A rect is Reactor's to remove only if Reactor computed it from **its own element's layout**: the
     native bounds of the owner bar's interactive content (a removed slot's view, or every slot's view at whole
     removal), taken **just before** Reactor removes that content, by `TransformToVisual` to the window content and the
     rasterization scale, in the integer form MAUI writes. A slot's rects computed at its removal are kept as
     **stale** until a slot is filled again (MAUI recomputes then, W26.10).
  4. **Subtract, don't restore.** On a slot removal and on whole-bar removal Reactor writes **the current set minus
     the proven rects** (each removed once per match, by exact value) and leaves every other rect in the current set
     untouched: MAUI's zero-area rects, foreign rects, anything unknown. If no proven rect is present, it writes
     nothing.
  4b. **Durable repair** (revision 4). MAUI rewrites the stale rect on every later layout (W26.9), so a one-time
     subtraction doesn't last. While the record holds stale rects, Reactor's `RegionsChanged` handler for that record
     reacts to every **outside** notification (one raised outside Reactor's write scope) whose resulting set contains a
     stale rect by value: it writes that set minus the stale rects, exactly as rule 4, and nothing else. The handler is
     bound to the record's **epoch** (captured when it subscribed; a notification after the record's owner changed or
     the record was dropped does nothing) and is **unsubscribed when the record retires** (owner replaced, whole-bar
     removal, the window's `Destroying`). Its own write raises `RegionsChanged` **inside** Reactor's write scope (W26.1,
     W26.3), which the handler ignores: one repair write per outside write, never a write in response to Reactor's own.
     Filling a slot again (Reactor's own slot add) clears the stale rects, and with them the repair.
  5. **The baseline only over a restorable set** (revision 4). The record tracks **`Restorable`** separately from
     `Written`. It is true at the record's creation (the set Reactor just captured as the baseline is the current set,
     read in the same turn as the bar's assignment, before anything writes) and becomes **false on any outside write**;
     a Reactor write never makes it true: a subtraction over a restorable set keeps it true (the set is still the
     baseline-derived one Reactor last saw), a subtraction or repair over an unknown set keeps it **false**. At
     whole-bar removal Reactor writes the **baseline** only when `Restorable` is true and the current set equals
     `Written` (or, with no Reactor write yet, the captured baseline) exactly; otherwise it only subtracts (rule 4).
     MAUI's own install write is an outside write (W26.2), so with MAUI's title bar `Restorable` is false from the
     first layout and the baseline is in practice not restored: regions MAUI's install dropped (W18.2) stay dropped.
  6. **Whole-bar removal, in order:** assign `Window.TitleBar = null` only if the slot still holds the owner instance
     (a newer bar is never cleared); compute the proven rects from the bar's content first; disconnect the owner's
     **captured** handler; then rule 5 or rule 4; drop the record.

  *Residuals (documented, here and in the README):* a foreign rect **identical by value** to a proven stale rect is
  removed with it; MAUI's zero-area rects are left (not provably the bar's); baseline regions dropped by MAUI's install
  aren't restored when an unknown write intervened; if Reactor's computed rect doesn't equal MAUI's written rect
  exactly (rounding at a non-integer scale), nothing is subtracted and the stale rect stays (a trace warning; the device
  fixture's positive control checks the equality on the runner, and Q-2's scaled run checks it above 100%).

  *Regressions* (headless through a region port that records Reactor's writes, raises `RegionsChanged` synchronously
  for every writer and can raise a layout with no region change; and on the device with W18/W26's APIs, where the
  assertions are on Reactor's own writes, logged through a test seam):
  - **A foreign rect inside the bar, then an immediate removal**, with no write between: the bar installed, a foreign
    write adding `100,2,10×10` inside the bar's bounds, then (a) the trailing slot removed, and separately (b) the whole
    bar removed. Reactor's only write is the current set minus the slot's (a) or the bar's (b) proven rects: **the
    foreign rect is preserved** and **no baseline write** happens (the foreign write invalidated `Written`).
  - **A → B → none, A's cleanup delayed**, A's and B's rects distinct from each other and from the baseline: A's
    delayed cleanup writes nothing; B's removal removes exactly B's proven rects and never writes A's regions as a
    baseline; with no outside write after Reactor's last own write for B (headless), B's removal writes the
    **original** baseline; with one (headless and device), it subtracts only.
  - **A foreign write, then an unrelated layout, then slot removal, then whole-bar removal**: the foreign rects are
    untouched by every Reactor write (the layout changes no region; Reactor's writes are exact subtractions), and no
    baseline is written.
  - **Positive controls**: with no foreign write, slot removal removes exactly the stale rect and keeps the rest
    (W26.9's `570,0,32×32` gone; the device checks Reactor's computed rect equals MAUI's written one), and with
    Reactor's own write the last one before whole removal, the baseline (a region set before the first bar) is back.
  - **Restore eligibility** (revision 4): a foreign write, then a slot removal, then whole-bar removal, with no write
    in between: the slot removal's subtraction is over an unknown set, so `Restorable` stays false; the foreign rect
    survives both Reactor writes and **no baseline write** happens.
  - **Durable repair** (revision 4): remove a slot, then an unrelated MAUI layout with no Reactor update (MAUI's
    rewrite brings the stale rect back, W26.9): the stale rect is **absent** after Reactor's one repair write, every
    foreign rect is preserved, and Reactor wrote exactly once for that outside write; after the record retires (whole
    removal, or the bar replaced) a further outside write triggers **no** Reactor write.
  *Mutants:* **containment attribution** (a foreign rect inside the bar taken for MAUI's: the first regression's
  foreign rect is restored over); **restore over an unknown write**; **a subtraction making the set restorable** (the
  restore-eligibility regression writes the baseline); **no repair trigger** (the stale rect is back after the
  unrelated layout); **recursion not suppressed** (the handler answers its own notification: more than one write per
  outside write, or a stack overflow); **a repair after retirement** (the epoch check off) (the baseline written when `Written` is invalid:
  the first and third regressions fail); the baseline captured per bar (B's removal writes A's regions); A's delayed
  cleanup writing while B owns; sampling on `LayoutUpdated`; subtracting by containment instead of exact value (a
  foreign rect inside the removed slot lost); clear the slot unconditionally; leave the captured handler connected.
- **WT3. Window change.** A title bar whose element moves to another window's tree (a re-parented subtree) is removed
  from the first window by WT2's rule before it is assigned to the second.
- **WT4. Properties** (`Subtitle`, `Icon`, `Content`, `LeftHeader` → `LeadingContent`, `RightHeader` →
  `TrailingContent`) are written on change; content slots are Reactor subtrees rendered as views (W4.2–W4.3 measure
  live updates and a removed slot).
- **WT5. Interactive content** stays interactive: MAUI computes the passthrough regions from the title bar's content
  (W4.1, W18.2: the trailing button's rect is there); Reactor never adds a rect while a bar is installed (it only
  subtracts the rects it proved from its own bar's layout, WT2.3–WT2.4). *Mutant:* a button in `RightHeader` not in the passthrough rects.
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
- **WMB6. The current-page guard on Windows** (blocker 2). `MenuBars.Dispatch` refuses a token whose page isn't
  current or whose window doesn't own the keyboard, but on Windows both checks are the base port's `true`
  (`InteractionPort.cs` 197–201). W17 shows what that lets through: WinUI **keeps a covered page's menu item object
  alive and invocable** — with page b pushed over a, a UIA invoke of a's retained item ran **a's** command (W17.3),
  while the real accelerator didn't (W17.4: WinUI had swapped the bar) — so only Reactor's guard stands between a
  retained item and a covered page's command. The Windows port's `IsCurrentPage` is Apple's: the page has a handler and
  a window, and `PageVisibility.Shows(window.Navigation.ModalStack.LastOrDefault() ?? window.Page, page)` (the system
  back's walk through Shell, navigation, flyout and tabs). *Mutant:* the base `true` → a retained item of a covered page
  dispatches.
- **WMB7. The active-window guard on Windows.** W17 shows a retained item of an **inactive** window dispatching
  (W17.7: the second window active, the first's current page's item invoked through UIA ran `a Copy`), while WinUI
  routes the real accelerator only to the active window (W17.8: nothing; W17.10: it fires again once the first is
  reactivated). The Windows port's `InKeyWindow(page)` is true only when the page's window is the **one** window whose
  latest native activation (`Microsoft.UI.Xaml.Window.Activated`, `WindowActivationState`) isn't `Deactivated`; the
  state is tracked per window object (a `ConditionalWeakTable` keyed by the native window, subscribed when the window
  is created, unsubscribed at `Destroying`), never by HWND reuse or `Application.Windows` position. W17.6 and W17.10
  show the signal on the runner, in order: `first Deactivated`, `second Activated`; `second Deactivated`, `first
  Activated` (`CodeActivated`). No active window, or more than one, runs nothing, with one trace warning per process
  (Apple's ambiguity rule). A **closed** window's retained item already ran nothing (W17.11, by MB4's retirement);
  WMB7 keeps that with the window's epoch (WM4). *Mutants:* the base `true` → W17.7's dispatch; `GetForegroundWindow`
  instead of the activation state (another app in the foreground then blocks a UIA invoke the user's assistive tool
  makes, and a reused HWND could match a new window).
  *Oracles* (`MenuBar_RetainedTokens_Windows`, both registries): the captured WinUI item of page a, invoked through UIA,
  runs **nothing** after b is pushed over a, after a second window takes activation, and after its own window closes;
  each step's **positive control** is the active owner's item invoked in the same state, which runs its command once
  (a's after popping back, the second window's own item, a's again after the first is reactivated), and the
  accelerator by `SendInput` fires exactly once in the active window.

### 5.5 Context menus, tooltips and Tab order on Windows (WCX, WTT, WK) ⟨W7–W9⟩

Two of 4e-2's features are **inert on Windows today** (G-8): MAUI maps neither Reactor's context flyout nor a Tab order
there, and Reactor's ports exist only for Apple and Android.

- **WCX1. A Windows port on WinUI's own `ContextFlyout`.** Reactor's `.WithContextFlyout(MenuItems(…))` sets the native
  element's `UIElement.ContextFlyout` to a WinUI `MenuFlyout` of Reactor's (MAUI's `FlyoutBase.ContextFlyout` reaches
  the same property, W7.1–W7.3, but builds its items once). The flyout's `Opening` rebuilds its items from the live
  records each presentation (spec 906 CX2), and each item's click runs the record captured at that presentation,
  epoch-checked (K-4, CX4): a retired declaration's item runs nothing.
- **WCX2. Removal restores the prior value, only while Reactor owns it** (revised: `ClearValue` isn't a restore).
  W24 measures why: a `TextBlock`'s `ContextFlyout` is WinUI's `TextCommandBarFlyout` with **no local value**
  (W24.1); with a **custom prior local value** (an app's own flyout set on the native) under Reactor's, `ClearValue`
  **loses the custom one** and brings back the default (W24.2), while writing back the recorded local value restores it
  (W24.3); with no prior local value, `ClearValue` returns the very default instance (W24.4). A handler replacement
  creates a **new** native and the old one **keeps Reactor's flyout** (W24.5). The rule, for each native property
  Reactor writes on Windows (here `UIElement.ContextFlyoutProperty`):
  1. **At the add**, record by object the exact native element, the property, the prior local value
     (`ReadLocalValue`: `UnsetValue` or the value object) and the value Reactor wrote; register a
     `RegisterPropertyChangedCallback` on that native for that property.
  2. **Ownership**: Reactor owns the property while the native's local value is the object it wrote (`ReferenceEquals`;
     for a value type such as `TabIndex`, equal) and no change was seen outside Reactor's own write (the callback marks one outside the write scope as a **newer
     owner**: the app's code, MAUI's mapper, another library).
  3. **At removal** (or the element's unmount, or a handler change: the cleanup runs on the **recorded** native, not the
     current one), if Reactor still owns it: prior `UnsetValue` → `ClearValue` (the default returns and follows theme and
     style); prior value → `SetValue(prior)` (the custom one returns). If a newer owner took it, Reactor writes nothing.
     Either way the callback is unregistered and the record dropped.
  *Mutants:* `ClearValue` always (W24.2's custom flyout lost); set `null` (the text block loses its copy menu); clean up
  the current native after a handler change (the old native keeps Reactor's flyout, W24.5, and the new one is
  touched); restore over a newer owner. *Oracles* (`ContextMenu_Windows`): `ReadLocalValue` after removal is
  `UnsetValue` (no prior) or the custom object (prior); the value is the default instance or the custom one; after a
  handler replacement the old native's value is restored and the new native's untouched; after a newer owner's write
  Reactor's removal leaves it; positive control: Reactor's flyout read back on the native while declared.
- **WCX3. Both registries.** A direct view's native is the same WinUI element; one code path.
- **WTT1. Tooltips work through MAUI** on both registries, set, changed and removed to `null` (W8); spec 906 TT1 holds
  on Windows with no Windows code.
- **WK1. A Windows port on WinUI's native order.** Reactor's `.TabIndex(n)` and `.IsTabStop(false)` write
  `Control.TabIndex` and `Control.IsTabStop` on the view's focus endpoint (the `TextBox` inside an entry; spec 906 KA4's
  endpoint rule), because WinUI already orders Tab by `TabIndex` and skips non-tab-stops; no KA/KO machinery on Windows.
  Today they do nothing (W9.1: `int.MaxValue` and `true` everywhere; traversal in reading order). *Oracle:*
  `FocusManager.TryMoveFocus(Next)` follows the declared order (W9.2's instrument), and a real Tab (`SendInput`) does too.
- **WK2. Removal restores the prior values by WCX2's rule**, on the recorded endpoint, for `Control.TabIndex` and
  `Control.IsTabStop`: W24.6–W24.7 show a `TextBox`'s defaults (`int.MaxValue`, `true`, no local value) and that a
  custom prior `TabIndex` (5) is lost by `ClearValue` under Reactor's (9), so the prior local value is recorded and
  restored, and a value written outside Reactor's write (a newer owner) is left. Reactor never writes the endpoint's
  `IsEnabled`, which MAUI's mapper owns (it is a **local** value on every MAUI text box, W24.6, W24.8); the oracle
  asserts it unchanged across Reactor's add and removal. *Mutants:* write `0`/`true` instead of restoring; `ClearValue`
  over a custom prior; restore over a newer owner; touch `IsEnabled`. *Oracles:* `ReadLocalValue` of both properties
  after removal (unset, or the custom prior), `IsEnabled` and its local value unchanged, the callback unregistered
  (a later write raises nothing in Reactor's record).
- **WK3. Mutant for the port:** the base port on Windows (today's) → `TabOrder_Windows` sees reading order.

### 5.6 4g-2 as built

4g-2 is implemented on branch `maui/phase-04g2-desktop` (base `maui/phase-04fg-merge` at `4d628be7`). The §3 premises
it cites were confirmed on `windows-latest` before coding (run `48239116795`: W3–W9, W17, W18, W24, W26, W29, W32, 15 of
15). Every rule landed with a headless test whose mutant was checked (the report's table) or, where only a live WinUI
control shows it, a device fixture with its positive control. The rows after W46 are the characterizations 4g-2 needed
(`WindowsCharacterization4.cs`, on demand).

**Characterization after W46:**

| Row | Measure | Result |
|---|---|---|
| **W47** Menu-bar hosts | a page's `MenuBarItems` under each host | shown in a `NavigationPage`, a Shell, a `FlyoutPage` whose detail is a `NavigationPage` and a `TabbedPage` child that is one; **not** on a bare page, a `FlyoutPage`'s `ContentPage` detail or a `TabbedPage`'s `ContentPage` child (the toolbar host is the navigation page's) |
| **W48** Injected input on MAUI's recognizers | `SendInput` and `InputInjector` against Reactor's and MAUI's recognizers | a right click reaches Reactor's pointer as `Secondary`; a `SendInput` pan raises many `Running` updates, WinUI's `ManipulationDelta` velocity ≈ 0.25 DIP/ms for an 8 × 75 ms drag; MAUI's pan reports only a translation; a pinch's `Delta.Scale` is the fingers' own ratio, **at any view `Scale`**: Android's inversion (PI2) applied on Windows gave 1.419 for ×2 at `Scale` 2. *Review M10 (evaluated, not adopted in 4g-2; §5.6.1):* the pan keeps the pointer path, now owned by the press's pointer and at rest after 100 ms still; reading `ManipulationDelta` stays the first candidate for the open residual |
| **W49** Q-2 | the window's position and size at a scaled display (the workflow's `display_scale`; 125 %, DPI 120) | MAUI's `X`, `Y`, `Width`, `Height` are DIPs: `X = 100` put the `AppWindow` at 125 px, an `AppWindow.Move` to 300 px read back as `X = 240` |
| **W50** A drop target removed mid-drag (plain MAUI) | the target under the drag removed (posted; inside its own `DragOver`; its handler kept, as Reactor's visit lease; rejecting as it goes), then a drop on the next | the next target takes the drop in every variant (positive control: no removal) |
| **W51** The same with Reactor's source and targets | over a rejecting target, over a target its own enter renders away, over a plain one | the next target takes the drop in each: Negotiation's failure was the fixture's drop point, below the test window (below) |

**Deviations from §5, each with its reason (open to the orchestrator):**

- **WT1, a waiting second bar** (extension). §5.2 says a second mount is ignored with one diagnostic. Built: it waits
  (ignored while the first holds the slot, one diagnostic per window) and **takes the slot when the first leaves**,
  in joining order. A page transition can mount the new page's bar before the old one's unmounts; ignoring it for good
  would leave the window without a bar. `WT1_ASecondBar_WaitsWithOneDiagnostic_AndTakesTheSlotWhenTheFirstGoes`;
  the mutant "last mount wins silently" is killed.
- **WMB1b's host set** (W47). The rule named "a `NavigationStack`, Shell or Flyout"; MAUI shows the bar only through a
  navigation page's toolbar or a Shell, so a Flyout's or a Tabs' page needs a `NavigationStack` too. The diagnostic
  and `HasToolbarHost` follow W47 (`NavigationPage` or `Shell` above the page). Mutant "a Flyout counted as a host"
  killed.
- **Windows' back** (the title bar's back button, `SystemBack_*` deferred from 4g-1). MAUI routes `NavigationView`'s
  `BackRequested` to `IWindow.BackButtonClicked`, then to the top modal's or the window page's
  `SendBackButtonPressed`. Every Reactor page (`ReactorPage`, content, navigation, tabbed and flyout pages, Shell) asks
  the handlers once per back (`SystemBack.PageBack`, `RoutesThroughPages` on Windows), then passes the back on to
  MAUI's behaviour. MAUI shows no back button at a root or on a modal: the fixtures drive `IWindow.BackButtonClicked`
  there, and a real click on the title bar's button elsewhere. `WindowsBackTests` (the mutant "asked again by each
  page MAUI reaches" killed); the six `SystemBack_*` fixtures pass on Windows. The new overrides aren't compiled for
  Android: MAUI enables its Android back callback for any page type that overrides `OnBackButtonPressed`
  (`Page.HasBackButtonPressedOverride`), which took the predictive back-to-home preview from a root without a handler
  (`SystemBack_PageAndTabsRoots` on the emulator caught it).
- **`NavigationStack_TwoStacks`** runs on Windows with a variant (`TwoStacksWindows`): W29's modal takes the window's
  content, so the second stack's own push is asserted on its stack, not on screen.
- **WI3's product fixes** (each Reactor's by Q-3, found by the real-input fixtures):
  - *Pan* (`TracksPanPointer`): MAUI's Windows pan reports only a translation; a pointer recognizer beside it gives the
    position and the velocity (`PointerVelocity`, 100 ms, DIP/ms). WinUI raises the manipulation that starts a pan
    before its pointer move, so until a move arrives the velocity is the translation over the time since the press
    (the first `Changed` read 0 on the device). *Superseded by W48b (below): the update waits for that move and takes
    its timestamped velocity; the estimate is only the backstop.* A sample repeated at one timestamp (one move raised to two listeners)
    is one sample, a sample that didn't move is none, both pointer paths read WinUI's one point, and the two newest
    samples always count, so a move after a pause counts over the pause. A mouse
    that leaves the view during a pan raises no more pointer events on it (no capture) while the manipulation goes on,
    so while a pan runs Windows follows its pointer on the window's content (`FollowPanPointer`, handled moves too),
    let go at the pan's end, its removal, or the next move after its owner changed (gate runs read 0 for the last
    updates). Mutants: no tracking; no estimate; the estimate kept after a move; a repeated timestamp kept; a sample
    without movement kept; 0 after a pause; the pointer not followed; the follow never let go.
  - *Pinch* (`PinchScaleIsRatio`): MAUI passes WinUI's `Delta.Scale`, the fingers' ratio, which the element's
    compositor `Scale` doesn't affect: taken as is. Taking a written `Scale` back out (the first build) compounded to
    a `Scale` of 10,476 and a crash (`0xC000027B`) in `Interaction_Pinch_Dynamic`. Mutants: Android's inversion; a
    written `Scale` taken back out.
  - *Pointer* (PT5 on a mouse): WinUI raises `Exited` and `Entered` while a mouse button is held; a held press keeps
    its owner across the exit (`ButtonsDown`), so a rebound cell's next item gets none of its moves
    (`Interaction_Recycle`); a press released outside ends at the next event with no button down. Mutants killed.
  - *Disabled* (`GatesDisabledInput`): a `TextBlock` or a panel has no enabled state on WinUI and MAUI's Windows
    gestures check `IsEnabled` only for a tap, so a disabled ancestor (a direct layout through its bridge too) didn't
    stop pointer, pan, pinch or drag input. Reactor refuses input to a view MAUI reads disabled on Windows; a disabled
    drop target refuses natively, with no callback. `Interaction_Matrix`'s "native reads disabled" check reads MAUI's
    coerced `IsEnabled` and the gate there. Mutants (pointer, pan, pinch, drag start, drop target, gated on every port)
    killed.
  - *A source's end* (`ObserveDragEnd`): MAUI disposes a view's gesture manager when its window goes, so MAUI's
    `DropCompleted` never came for a source whose ancestor was removed or whose drop unmounted it
    (`Interaction_DragDrop_Lease`: no terminal, sessions left). Reactor also observes WinUI's own `DropCompleted` on the
    element the drag started on (`DragStartKey`); the terminal latches once.
- **Direct views' handler changes, on every platform.** MAUI's `ToHandler` sets a direct view's `Handler` before the
  handler's `SetVirtualView` creates its native (a Controls element's setter connects first), so a replaced handler's
  new native never got Reactor's context flyout or tab order (`ContextMenu_Windows [direct]`). `HandlerEvents` reports
  such a change once the native exists (posted). `ADirectViewsHandlerChange_BeforeItsNativeExists_IsReportedOnceItDoes`;
  mutant killed.
- **Drag and drop stays in process on Windows without Reactor code.** MAUI 11.0.0's `HandleDragStarting` writes text, a
  link or a bitmap into WinUI's package only when `sender is IViewHandler`, which a `UIElement` sender never is, so
  nothing leaves the process (a MAUI defect, §9.4). `Interaction_DragDrop_Reactor` reads the package's formats during
  the drag (`formats []`; positive control: a package with text reads `[Text]`); after a drop the target's OLE feedback
  (`Paste Succeeded`) is on it, which isn't the source's data.
- **`InputTransparent` under MAUI 11.0.0** (open): MAUI makes only the platform view transparent, not the
  `WrapperView` a background puts around it (fixed upstream in MAUI 11.0.10, `MapInputTransparentToContainer`), so
  the view beneath doesn't take the tap. `Interaction_Matrix` asserts parity with plain MAUI's same tree on MAUI
  < 11.0.10 (both `[top pressed]`, for the view and for its parent). Options: keep parity until the MAUI bump;
  write the container's `IsHitTestVisible` from Reactor (G-14's restore rule, a Windows port); bump MAUI.
- **Fixture corrections, not product changes:** `ContextMenu_Windows` expected an earlier presentation's item to run
  nothing; CX4 binds an item to the owner (unchanged by a render) and the record it showed, so it runs that record, and
  only a retired declaration's item runs nothing (both asserted). `Interaction_Pinch_Values` and `_Dynamic` pinch
  within the 240-wide view on Windows (80 ↔ 160). `Interaction_DragDrop_Negotiation`'s column is shorter on Windows
  (56 a target): at 80 the final target's center was below the test window, so the drop landed outside it (WinUI's
  leave, then `None`); the fixture now checks the drop point is inside the window. `Interaction_Recycle`'s drag rebinds
  its cell in place on Windows (WinUI's list didn't scroll the cell away under an OLE drag). The headless
  `SystemBackTests` pin the Apple and Android route (the default follows the OS, and CI runs them on Windows).
- **Instruments:** `run.ps1` records Windows' own crash events after a crash; fixtures can leave breadcrumbs in the
  streamed TAP file (`WinIx.Crumb`), which found the pinch's compounding; `WinIx.WatchDrag` logs WinUI's own drag
  events on a view's container.
- **WT2's retirement mutant** "a repair after retirement (the epoch check and the unsubscription off)" survives: at
  retirement the stale rects are cleared too, and the subtraction is idempotent, so the guards are redundant; with
  every retirement guard off the mutant is killed (`WT2_TheWindowsDestroying_DropsTheRecord_AndItsRepair`). The two
  further WT2 regressions §5.2 asked for (the original baseline across a replacement after Reactor's own subtraction;
  a delayed cleanup sharing the new owner's rect by value) are headless tests.
- **A residual in `Interaction_Pan_Values [direct]`, explained after the review (§5.6.1, T5).** One update of its
  8 × 75 ms drag read velocity "0" (0.04, printed to one decimal) in about one full gate-mode run in five; never in
  isolation. The pointer trace added for T5 caught it three times: each time one injected step arrived 430–525 ms late,
  and the velocity over the stall is the pointer's true speed then (19 DIP in 434 ms, 0.044 DIP/ms), below the
  fixture's band.
- **Q-2 decided: DIPs** (W49). `ManualPosition` ships in DIPs.
- **`windows-skips.tsv`:** every `deferred-4g-2` row is removed (the six `SystemBack_*`, `NavigationStack_TwoStacks`,
  the 13 `Interaction_*` and `Retained_DragClaims`); the fixtures run on Windows.
- **PENDING-MANUAL** (§7.2 premise 7, a checklist there): a real mouse drag of a window's frame (the user's resize and
  move are driven by `AppWindow` on CI), the title bar's drag region by hand, a pinch on a Windows touch screen, and WH1.

#### 5.6.1 After the PR review (pr-review of PR #32)

The review's product findings changed these rules' as-built behaviour; each has a headless test that fails without it
(the report's review table has the mutants):

- **WW (M1).** `WindowSpecWriter` writes in two passes: bounds that relax (a cleared bound, a lowered minimum, a raised
  maximum) before `Width`, `Height` and the position, and bounds that tighten after them. Windows clamps a size written
  while an old bound still holds it and never re-applies it.
- **WW1 (M9).** `StartPosition` (above).
- **WM1 (M3).** `OpenWindow(spec, root, registry = null)`: the window renders with the given registry, Controls' without
  one; a window never takes another's implicitly (a direct app's second window used to render with Controls).
- **WT2 (M4).** The record's `window.Destroying` handler is removed when the record drops, and Windows' region source
  attaches its native `RegionsChanged` handler only while the record listens: install/remove cycles left one of each.
- **WI3 drop (M2).** A target disabled after its last accepted drag-over refuses the drop (no callback, no commit), and
  the post-enter re-check counts a target disabled by its own enter.
- **WI3 pan (M5, M6).** `PointerVelocity` is owned by the press's pointer from its press to its release (verification
  round 1: another pointer's press, moves and release are refused meanwhile, by `TrackPointer` and by the window-wide
  follow, instead of a second press taking the pan over; the owner's release, on either path, ends the ownership, and
  so does its cancellation: the ownership lives as long as the press. At an accepted press the port watches that
  pointer's `PointerReleased` and `PointerCanceled` at the window root (handled events too) until the ownership ends,
  whether or not a pan was recognized (verification round 3: a touch canceled before MAUI's first delta raises no pan
  event at all), and the pan's end, completed or canceled, also ends it through the port's `PanEnded` (verification
  round 2), including a pan ended while its view is disabled and one whose recognizer was removed. No
  `PointerCaptureLost`. A stale owner would otherwise refuse every later touch on the view (each touch has a new id),
  and
  a pointer that rested longer than its 100 ms window has velocity 0, so a pan held still and then released ends at
  rest; the follow also sees the release outside the view. A move without movement reports nothing through the follow
  and leaves the last move's velocity on `TrackPointer` (verification T5: one arriving more than 100 ms into a stall
  read 0 once M5 made a rest count).
- **W48b: the first update's velocity through a UI-thread stall** (flake-hunter, the flake ledger's round 3
  `Interaction_Pan_Values`; branch `maui/windows-carousel-leak`, PR #45. The ledger's round 3 is on
  `maui/flake-fixes-3` and lands with PR #43; the integration that takes both marks its carousel-leak and first-update
  clock entries fixed by #45: integration-4 does, in the ledger's "Fixed by PR #45"). The first update's velocity was the translation over
  the *handling* clock since the press, so a collection between the press and the update read a tenth of the finger's
  speed. `Interaction_PanVelocity_UIStall_Windows` (a background thread's `SendInput` at 0.3 DIP/ms, the UI thread
  blocked 450 ms right after the press, move 1 sent during it) read 0.028–0.031 (runs `53238133468`, `53238143940`).
  As built: an update made before the pan's pointer moved **waits for the move that caused it** and takes the tracker's
  velocity, timed by `PointerPoint.Timestamp`. Two orderings, both measured: (a) unstalled, WinUI raises the
  manipulation first (W48), and the move (`OnPanPointer` or the follower) completes the waiting update; (b) **after a
  stall, XAML raises the move first**, before the manipulation's `Started`, so before the pan's session: the pointer's
  latest move since its press (`State.MoveSincePress`, boxed for the row budget), once it reaches the update's
  translation, is that move and times it at once (a shorter move, the press's jitter, or an earlier press's move
  doesn't). The wait is timed (`PanMoveWait`, 100 ms), not posted: a posted flush ran before XAML's coalesced move and
  timed it by the handling clock again (runs `53239317652`, `53239327084`: 0.031). Only an update no move completes
  (the wait's end, the next update, the end or a new press flushing it) or a move the timestamps can't time completes
  (W48c) is timed by the handling clock, **from its own press** (kept on the waiting update) **to its own handling**, not
  to its delivery. A new press flushes a waiting update before anything of the new press is recorded, so it keeps its
  own press's position and velocity (PR #45's review, L1). These estimates are counted (`t_estimatedPans`):
  `Interaction_Pan_Values` asserts none for its 60 and 75 ms steps and at most one for its 16 ms steps on Windows (M3).
  Device: 0.43–0.60 for the input's timestamped 0.41–0.60, the steady stretch 0.3 (runs `53249697045`,
  `53249706121`); device mutants "no pre-session move" (0.038, run `53249715583`) and "the handling clock" (0.031, run
  `53249725493`) fail. Headless: 17 mutants, 16 killed; the survivor (the estimate read from the state's press time, the
  new press's early flush kept) is equivalent, the waiting update's own press time being defense in depth.
  **Why not WinUI's `ManipulationDelta` (spec M10, §5.6.1) for the first update:** its `Velocities.Linear` would come
  from the manipulation itself, but the manipulation handlers belong to MAUI's gesture manager on MAUI's container,
  whose identity changes with a `WrapperView`: Reactor would subscribe to a native it doesn't own, and the stall's
  order (W48b: the move before the manipulation) would still need the pointer path for the position. M10's reasons
  stand; the pointer path now times the first update by the input's own timestamps.
- **W48c: the press's timestamp runs a fixed 17–30 ms late of the moves'.** Under `SendInput`, the press's
  `PointerPoint.Timestamp` is offset 17–30 ms later relative to the moves' than the input was sent (press to move 1:
  30–43 ms for 60 ms; the moves' own steps exact to 0.1 ms; the stall fixture notes every event's timestamp and
  handling time). It is an offset, not a ratio: a first step of `s` ms with the offset `o` is timed over `s − o`, so the
  first update (timed from the press, stalled or not: the unstalled order W48 has the same first step) reads
  `s / (s − o)` of the finger's speed, up to about 2× for a 60 ms step (0.43–0.60 for 0.3 in the runs) and about 1.67×
  for 75 ms. A first step no longer than the offset has no positive span: the tracker reads 0, and such a move doesn't
  time the update (`Timed`): the waiting update takes the handling clock's estimate instead, and the next update waits
  for a move that can time it (headless `WindowsPan_AFirstMoveTheTimestampsCantTime_…` and the follower's). No handler
  can correct the platform's stamp, so the stall fixture's oracle for the first update is the input's timestamped speed
  within 10%, not the injected speed within 25% (the steady stretch keeps that; decided by the lead). Its positive
  control (that timestamped speed between 0.5× and 3× the finger's) only checks that the two events it reads are the
  press and move 1; its upper bound leaves headroom over the 2× the largest measured offset gives, and isn't this
  bullet's claim. Whether a hardware mouse's press shows the skew is phase 9's (§7 below).
- **WK1 (M7).** KA4 on Windows: a layout, a content host or a scroll view (a `ScrollViewer` is a WinUI `Control`) is
  never an endpoint; a search bar's endpoint is its `AutoSuggestBox`'s text box, re-resolved at the native's `Loaded`
  (the template's part appears then). The container rule is shared by the three ports (`FocusEndpoints.IsContainer`).
  Verification M7, measured (run `48645207622`): the `AutoSuggestBox`'s `TabFocusNavigation` is `Local`, so the inner
  text box's `TabIndex` orders only inside it and Tab went `s3 → s1 → search` against the declared `s3 → search → s1`.
  The port names a `TabIndex` scope around the endpoint (`TabIndexScope`: the `AutoSuggestBox`), which takes the
  declared `TabIndex` too, by WCX2's rule; `TabOrder_Windows` asserts the traversal.
- **WT (M8).** `.Icon(string)` reads its string as `Image(string)` (an `http`/`https` URI or a file); `.Icon(null)`
  binds to the `ImageSource?` overload.
- **M10, evaluated and not adopted in 4g-2** (recorded beside W48 too). Reading WinUI's `ManipulationDelta`
  (`Position`, `Velocities.Linear`) on MAUI's container instead of a pointer recognizer would make the manipulation the
  single source of the pan's samples. It isn't adopted now because (a) M5 and M6 fix the two defects the review proved
  in the pointer path, with headless oracles; (b) the manipulation handlers belong to MAUI's gesture manager, which
  sets the container's `ManipulationMode` and is disposed with the view's window, so Reactor would subscribe to a
  native it doesn't own, whose identity changes with a `WrapperView`, the coupling the pointer path already pays once;
  (c) T5's trace then showed the residual isn't the pointer path's: the injected drag stalls on the runner, and a
  manipulation's velocity over the same stall would be as low. It stays an option for a later design, not a fix.
- **T5: the residual's cause.** Gate runs `48413934207`, `48413954360` and `48415636501` failed `Interaction_Pan_Values
  [direct]` with the new trace: one 75 ms `SendInput` step 434, 484 and 525 ms late; the speeds over those steps
  (0.044, 0.039 and 0.034 DIP/ms) are below the band `[0.05, 1.0]`, and the one update below the band in each run
  came right after the stall. Recorded as a CI input-timing artefact, not a product defect: the velocity is correct.
  The oracle, as revised by verification round 1: the fixture traces the window's presses, moves and releases; a stall
  is a step between two **moving** samples of the pan's **own** pointer (press to release) longer than 225 ms, with
  a speed above 0; each update below the band is matched **one-to-one** to a stall, **arriving at its late step** (the
  window had recorded the move before it or the late move itself), with its X velocity within **±25 %** of the stall's
  speed. Without a stall the band stands as before. A deliberate stall (step 6 of 8 sent 450 ms late) is the oracle's
  positive control on every run; the mutant "velocity 0 after a pause" fails it (`mut/4g2-i`).

### 5.7 4g-3: the carousel's Windows port (WCP) ⟨W11, W52–W75⟩ (revision 9: the design, approved; as built in §5.7.1)

4g-3 gives Windows the carousel port spec 904 §5.4 gives Apple and Android: the platform's resting item is the truth,
Reactor writes only from a verified rest through the port, publishes items and layout only at rest, and reports the
resting item when it is input. The controller (`CarouselPositionController`, spec 904 §5.4.1's state machine) is
shared and changes in one place (WCP7b); everything else is the port, its MAUI guard, and the fallback's retirement.
The 21 `deferred-4g-3` fixtures run on Windows and `CarouselView_Fallback_NoPort` retires (§8's row).

**The characterization** (`WindowsCharacterization5.cs`, on demand: `Characterize_Win_W5`/`W6`; plain MAUI 11.0.0
carousels shaped as Reactor's handler shapes them: Loop off, a horizontal `LinearItemsLayout` snapping
`MandatorySingle` to the center, the element's spacing and peek, 300 × 200, five items). Runs on `windows-latest`:
**R1** `48746172351` (job `149850222210`, at `3a579341`: W52–W58), **R2** `48749926181` (job `149862890722`, at
`d69ad378`: W59–W62), **R3** `48752850239` (job `149872714278`, at `dc22afa4`: W63), and for revision 6 (`WindowsCharacterization6.cs`)
**R4** `48757547453` (job `149888770512`, at `0f2dfafb`: W64, W65), **R5** `48760291264` (job `149898173883`, at `9189ee36`:
W66), and for revision 7 **R6** `48764406207` (job `149912313461`, at `27506943`: W67, W68) and **R7** `48767113185` (job
`149921547319`, at `1d26f506`: W69). **R8** `48772370613` (job `149939514305`, at `7430587f`: W70, W71) for revision 8 (`WindowsCharacterization7.cs`). Every row ran; W67's process crashed (`0xC000027B`) after its last row was logged,
in its teardown, not yet explained (§5.7's open items); W68's UIA tree walk found no peers even in its positive control, so
its UIA column is void and W69.2 measures UIA instead. "Quiet" rows (W59–W63) suppress MAUI's `Position` and `CurrentItem` mappings as WCP2 would; the
others are MAUI as shipped. Frames below are display frames (`CompositionTarget.Rendering`).

| Row | Measure | Result |
|---|---|---|
| **W52.0** What backs it (R1) | the native tree and the scroll viewer as MAUI leaves them | MAUI's `FormsListView` (a WinUI `ListView`, `SelectionMode None`, not a tab stop) on an `ItemsStackPanel`, **with WinUI's default item transitions** (`AddDelete`, `Content`, `Reorder`, `Entrance`); a `ScrollViewer` whose snap points are **`Optional`/`Near`**: the layout's `MandatorySingle`/`Center` **is never applied** (MAUI's `UpdateSnapPointsType` runs in its first `Resize`, before `OnScrollViewerFound`); inertia on; the scroll bar `Auto`. Peek is the list's padding; each `ListViewItem` is **one pitch wide, `viewport − peek.Left − peek.Right`**, and the spacing is the container's padding inside it (`4,0,4,0` for 8) |
| **W52.1–W52.5** MAUI's load (R1) | every event and frame from construction, per declared position | `InitialPositionSet` flips at the first frame and MAUI issues `ScrollTo(Position, animated)` **before the scroll viewer exists**: Position 0 is fine; **Position 1 stays on item 0 for good** with MAUI's `Position` 1 (W52.2); Position 3 jumps to 900, MAUI's own `Scrolled` computes item 4 from the visible range (`[3..4]`, rounded up), sets `Position` 4, whose mapping scrolls, and so on: **it ends on item 0** (W52.3) or, with peek 40 and spacing 8, **on item 1** (W52.4), after ~300 ms of motion; Loop 1 lands on item 1 through MAUI's centred `ScrollIntoView` (W52.5) |
| **W52.6** Unloaded and loaded again (R1) | the view removed and re-added at item 3 | nothing moves, nothing is raised but `Loaded` |
| **W53** Programmatic scrolls, plain (R1; peek 0 and 40/8) | `ChangeView`, MAUI's `ScrollTo`, `Position` | **MAUI's feedback hijacks every scroll it didn't start**: an animated `ChangeView` to item 3 raises `Scrolled`, MAUI sets `Position` 0→1 from the visible range and its mapping issues an animated `ScrollTo(1)` from inside the `Scrolled` dispatch: it **lands on item 1** (W53.1, also W53.6, W53.7, W53p.1, W53p.6); MAUI's own animated `ScrollTo` is clean (it commits `Position` first and guards its own animation, W53.3), its jump is followed by a feedback `ScrollTo` (W53.4) and with peek isn't a jump at all (a jump, then ~12 frames of animation, W53p.4); a `ChangeView` between pages rests there (no snapping, W53.8–9). Every feedback request is raised **inside** MAUI's `Scrolled` dispatch; a ref's `ScrollTo` 60 ms into a `ChangeView` is raised outside it and wins (W53.11): the bracket attributes all of them |
| **W54** Input, plain (R1) | `InputInjector` touch, the wheel, a mouse drag, keys, the scroll bar, a write during a hold | touch starts a **direct manipulation** (`DirectManipulationStarted`, then `PointerCaptureLost`); every frame of a drag raises `ViewChanging` (not inertial while the finger drives, inertial after) and an intermediate `ViewChanged`; a **finger held still** raises nothing, its manipulation stays open (`DirectManipulationCompleted` only at the end of the inertia). MAUI's feedback **moves the content under the finger** (W54.1: 90 → 300 DIPs in one frame) and fights every other input: the wheel and the Right key are scrolled back (W54.6, W54.9). A release without velocity **rests between pages** (W54.2: 708, W54.3: 373). A left-button **mouse drag moves nothing** (W54.8, WinUI's `ScrollViewer` doesn't pan with a mouse). The scroll bar's thumb scrolls (W54.11). A write during a held finger **moves the content under it** (MAUI's `ScrollTo` jumps, a `ChangeView` too, W54.12) |
| **W55** UI Automation (R1) | the list's and items' providers, in process | the list's peer has `IScrollProvider`; `Scroll(LargeIncrement)` jumps a viewport (to between pages), `SmallIncrement` 16 DIPs, `SetScrollPercent` anywhere; each item's peer has `IScrollItemProvider` (`ScrollIntoView` brings a peeking neighbour fully in, 40 off centre), **no `ISelectionItemProvider`**; **every item's name is `Microsoft.Maui.Controls.Platform.ItemTemplateContext`** (the data item's type, W55.0) |
| **W56** Items changes, plain (R1) | the seven cases of spec 904 §5.1 × MAUI's two modes × four shapes, per frame | MAUI's default `KeepItemsInView` shows the **first item** after 6 of 7 changes (its `ItemsViewHandler` scrolls `view[0]` into view from inside the collection change, and its carousel handler sets `CurrentItem` to item 0), overriding a same-turn `ChangeView` (6 of 7 wrong); a `ChangeView` after a barrier (a `DispatcherQueue` low-priority callback, the layout, two quiet frames) lands 7 of 7 |
| **W57** Loop (R1) | `Loop = true` | a virtual list of 655 360 containers (extent ~196 M DIPs, the start near its middle), each mapping to `index % count`; MAUI's jump `ScrollTo` **moves to a virtual index near 0** (W57.5: index 3, extent shrinks), so the loop can end after a few items backwards; a `ChangeView` one pitch past the last item shows item 0's duplicate (W57.3) |
| **W58** Geometry (R1) | peek and spacing; touch rests | every item centres exactly at `index × pitch` (scrollable `= pitch × (n − 1)`, the edge items too); **the spacing is inside the pitch** (an item is `pitch − spacing` wide), unlike iOS and Android where it is between items; a touch swipe with peek rests aligned |
| **W59** A quiet load (R2) | MAUI's mappings suppressed from construction (59.1–59.4), or only inside its `Scrolled` (59.5–59.7) | suppressed from construction: **MAUI doesn't move at all** (no `ScrollToRequested`, offset 0) and a port's jump lands the declared item in one frame (59.1, 59.2, 59.4); Loop: MAUI's centred `ScrollIntoView` (not a mapping) places item 1 (59.3). MAUI's initial positioning allowed: ~650 ms of animation with a stray jump (59.5, 59.6), or nothing (Position 1, 59.7, where the port's later `ChangeView` was **dropped**, as in W58.1 while MAUI's own async scroll was pending) |
| **W60** Quiet motion (R2) | projections and every input with MAUI quiet, with MAUI's scroll viewer as is (`maui`) and with `MandatorySingle`/`Center` applied (`snap`) | quiet: **every `ChangeView` lands exactly** (animated over 2 and 4 pages, a jump to an unrealized item, two in a turn: the last, one superseded after 60 ms: the newest, 60.1–60.5); an animated `ChangeView` is intermediate with a `ViewChanging` **on every frame until it lands** (no still frame on the way); a ref's `ScrollTo` and `Position` still scroll (the mapping passes, 60.6, 60.7); touches move only with the finger, flings land aligned (an over-pan bounce moves the containers while the offset stays, flagged intermediate, 60.10, 60.13); a release without velocity, a wheel notch (45 DIPs, 90 horizontal), UIA scrolls rest **between pages** (60.11, .12, .15, .16, .19–.21); the Right key jumps a page, aligned (60.17). `MandatorySingle` applied: **projections move at most one page or not at all**, swipes stay put (60.1.snap–60.10.snap). Every input raised `ViewChanged` and the `HorizontalOffset` property callback, UIA included; no `ScrollToRequested` of MAUI's own |
| **W61** Quiet items changes (R2) | the seven cases × {`KeepItemsInView`, `KeepScrollOffset`} × {a same-turn jump then the barrier's check, the same-turn jump only, the barrier's jump only} | `KeepItemsInView`: the first item shows before the barrier in 6 of 7 whatever Reactor does; **`KeepScrollOffset` with the barrier's jump only: 7 of 7 right, no frame showing the first item**, often no jump needed (the list keeps the visible item); with a same-turn jump: 3 of 7 wrong alone, and the "replace all" case flashes item 0. Inside the window every change is a jump (non-intermediate `ViewChanged`), never motion; the barrier's two quiet frames come ~30–60 ms after the change |
| **W62** Layout changes (R2) | after the load, at item 3 | `PeekAreaInsets` applies (MAUI recreates its item source: offset 0); **an `ItemsLayout` with new spacing and a `Loop` change do nothing** (MAUI maps neither on Windows; dotnet/maui#29412 for Loop); MAUI's own `PeekAreaInsets` mapping run again (`UpdateValue`) recreates the source with the current `Loop` (655 360 items, 62.4), and with a container style carrying the new padding the spacing applies (62.5); the native view is the same |
| **W63** The initial position before the first frame (R3) | quiet from construction; a jump to `position × pitch` at four hooks | at the **scroll viewer's `Loaded`** the first rendered frame has the target offset and no item yet, the second shows the declared item; the list's `Loaded`, the scroll viewer's `SizeChanged` and the list's `LayoutUpdated` leave one frame with a transient item. No hook shows item 0. With peek the unrealized jump lands 44 short (616 for 660: the panel's estimate), on the declared item but off centre. Loop needs no jump (MAUI's centring) |
| **W64** Placement at any position (R4) | Loop at 0, 1, 3, 4 and not looping at 3, 4, peek 0 and 40; MAUI's own placement against a port's (an absolute jump at the scroll viewer's `Loaded`, then jumps measured from the shown container until the declared item is centred) | MAUI's own looping placement: right at 0 and 1 without peek; **at 3 and 4 it shows item 1** (+1 of an unset `CurrentItem`'s first item), with peek 40 every position is off centre or wrong. The port's placement ends right in all 12; but **a recycled container shows its previous content for one rendered frame** after a far jump (Loop 3/4, not looping 3/4 without peek: `p0`, `p1` or `p2` where the declared item belongs), and corrections steered by that content overshoot (three jumps) |
| **W65** A provenance guard (R4) | the frame model (notification, events, mapping) on MAUI's real handler: MAUI's answer to a programmatic scroll; app writes from a `Scrolled` handler before and after MAUI's, nested in `PositionChanged`, nested in `CurrentItemChanged`; an exception from an app handler inside MAUI's dispatch, caught, then same-turn commands; a ref write at rest; the order of one write | MAUI's answers skipped (lands on 3, 65.1); the app's writes kept in 65.2, 65.3, 65.6, 65.7; **65.4 lost** (the app's `CurrentItem = p4`, queued by MAUI behind its own `item(c)`, was applied inside MAUI's `Position` mapping, and the prototype's context rule took it for MAUI's: WCP2's prediction-by-value fixes it); 65.5: after an app handler threw inside MAUI's set of `Position`, **MAUI never applies another `Position` on that view** (its `IsBeingSet` flag is left set; plain MAUI's behaviour, the guard skipped nothing), while `CurrentItem = p2` applies and scrolls; 65.8: notification → `PositionChanged` → mapping |
| **W66** Placement by index, hidden until bound (R5) | the 14 cases (Loop 0, 1, 3, 4; not looping 0, 3, 4; peek 0 and 40) with WCP6's placement | **right in all 14; no visible frame shows another item or none**; hidden 1–3 frames, 0–2 jumps; the content-bound check waited a frame in the far cases (`content 'p1' not bound yet`) |
| **W67** An independent prediction (R6) | a guard that reads MAUI's computed centre in the first `Scrolled` subscriber and skips a `CurrentItem` mapping only for the item at it: MAUI's answers; an app `Scrolled` handler installed from `HandlerChanging` writing another value and the predicted one; an app `CollectionChanged` subscriber registered before MAUI's writing another item and the item MAUI then writes; the seven items cases and five placements with MAUI's collection and load answers **not** skipped | MAUI's answers skipped, every MAUI `Position` write in scope equal to the prediction (8 of 8, 67.1); the other value kept (67.2a, lands on 4), the predicted value skipped and the projection rests where it was going (67.2b, R3); the app's `p4` scrolls and stays (67.3a), its `p3` is equal to MAUI's answer and the list stays on `p3` (67.3b); MAUI's writes per case logged (67.4), which WCP2's formula reproduces; with MAUI's collection answers unskipped and revision 6's barrier, "replace all" **shows the first item** before the barrier (67.4); with MAUI's load answer unskipped, one placement in five **never lands** (Position 1: MAUI's asynchronous initial scroll overrides the placement's jumps, 67.5) |
| **W68** Isolation (R6) | a button, the carousel, a button; Tab from the first button, a hit test at the carousel's centre, per isolation set, then restored | Tab enters a `ListViewItem` with nothing set, with `Opacity 0`, `IsHitTestVisible false` and either `AccessibilityView Raw`; **only `IsEnabled = false` on the scroll viewer keeps focus out** (Tab goes button → button, 68.5, 68.6); `IsHitTestVisible = false` on the scroll viewer moves the hit outside the carousel (68.2+); the scroll viewer's `AccessibilityView` is `Raw` **from its template, as a local value**, and `ClearValue` turns it into `Content` (68.0, 68.1r) |
| **W69** The barrier before the next frame; UIA (R7) | the seven cases twice, MAUI's collection answers not skipped, a barrier that drains MAUI's work at `Low` priority, lays out, jumps and lays out in one callback; the item peers' control-view, enabled and focusable flags per isolation set | **14 of 14 right, the first rendered frame after the change is the declared item** (69.1); the list's `Raw` alone leaves its five item peers control elements; `Raw` on each realized container takes them out (`n` ×5); the scroll viewer disabled makes them not keyboard-focusable; restoring the recorded priors (the list unset, the scroll viewer `Raw`) brings back exactly the starting state (69.2) |
| **W70** Owners by structure (R8) | a subclass of MAUI's Windows handler, registered for a test carousel: openers and closers in MAUI's own statements (`Scrolled`, the list's `SizeChanged`, the items source), owners from the frames, a projection that writes the target and neutralizes MAUI's `Scrolled` (centre −1 for MAUI's handler only) | refused: a projection 0 → 3, 30 dispatches neutralized, the only `PositionChanged` the target's, lands on 3 (70.1); a foreign scroll's three answers skipped, lands on 3 (70.4a); MAUI's load answer in the `SizeChanged` bracket skipped (70.7). Accepted, each landing where the app asked: an app `Scrolled` handler installed from `HandlerChanging` ran **before the opener** (bracket depth 0) and its `Position = 1` during the projection to 2 **lands on 1** (70.2, W67.2b's case); the target written during the projection is an equal set, lands on 3 (70.3a); `0` lands on 0 (70.3b); the derived centre written during a foreign scroll lands on 1 (70.4b); nested `PositionChanged` and `CurrentItemChanged` writes land on 4 (70.5a, 70.5b: the latter queued behind MAUI's and attributed to the app); an items-source subscriber registered before the handler, `p4` and `p3`, lands on each (70.6a, 70.6b: MAUI's later collection answer was MAUI's and skipped). 70.6c's expectation was the fixture's error (with `KeepScrollOffset` the list kept its offset and rests on `p1` after the current item is removed, and nothing of MAUI's ran in the bracket; in the design the barrier then projects the declaration, WCP7e) |
| **W71** The item subtree in UIA (R8) | an item template of a label, a button and an entry; a recursive walk of the list's peer (control and content views); the list and containers `Raw`, against the renderer's `SubtreeHide` on the scroll viewer, re-hidden at each layout; a far jump while hidden; the lift | visible: 14 control and 14 content elements; containers only: **9 control elements remain** (each item's text, button and entry, lifted into the list's view, 71.1); `SubtreeHide`: **0 and 0**, and still 0 after the far jump realized new containers (71.2, 71.3); lifted: the items' controls back (29: the cache now holds more containers, so the oracle must be per node), the scroll viewer's `Raw` kept (71.4) |
| **W76** A loop swipe's delivery (verification round 3, Y4) | 20 swipes of 240 DIPs forward on a looping carousel at item 4: plain MAUI as created (offsets from 1,624 up), plain MAUI jumped to Reactor's offsets (~9.83e7), and Reactor's declared looping carousel; each witnessed by the scroll viewer (`DirectManipulationStarted`, the furthest `ViewChanging` carried the content) | Plain MAUI as created: the content carried **under half a page in 3 and 2 of 20** swipes (62–86 DIPs for a 240-DIP drag) in two runs, and moved without `DirectManipulationStarted` in 4–5 of 20 (with no snap, its other swipes carry 300–1,500 DIPs). At Reactor's offsets, plain MAUI 0 of 20 and Reactor **0 of 40 short** (two runs, every swipe moved one item, nothing aligned back). A short carry is the input's delivery, not the looping offsets' nor Reactor's: `LayoutChange`'s retry is qualified by the carried distance alone (runs `49063784636`, `49065871000`) |

**Rules** (each with its evidence; the controller and spec 904 §5.4's rules are unchanged unless a rule says so):

- **WCP1. The port's readings** (W52.0, W54, W58, W60). The port is `WinUICarouselPort` on the `ListViewBase` MAUI
  creates (its `Owner`) and the `ScrollViewer` inside it:
  - *Shown*: of the item cells Reactor hosts (`ItemsHost.Cells`), the one whose `ListViewItem` (the nearest container
    above the cell's platform view) has its centre nearest the viewport's centre, mapped through the cell's `ItemBox`
    to its index in the published items. With Loop many containers show the same item; each maps to its item (W57).
  - *Aligned*: that centre within 1 DIP of the viewport's (every item centres exactly, W58.1). *Offset*: the distance.
  - *Moving*: a direct manipulation is open (`DirectManipulationStarted` … `Completed`), or the last `ViewChanged` was
    intermediate (an animation or inertia under way). A lone non-intermediate change is a **jump, not motion** (keys,
    UIA, the list's own corrections in an items change: W60.17, W60.19–21, W61), as a VoiceOver jump on iOS.
  - *UserDragging*: a manipulation is open and its last `ViewChanging` wasn't inertial (reset at each start): a finger
    on the glass, moving or held still (W54.2's `f` frames through a 2.5 s hold).
  - *Not ready* (`Sample()` null) until the list is loaded, the scroll viewer found with a viewport, the port's initial
    placement done (WCP6), and a realized container maps to a Reactor cell.
- **WCP2. MAUI's own writes are told apart by structure, and its answer to Reactor's projection is never made**
  (revision 8: B1″; revisions 6–7: B1, B1′; W52–W54, W59, W60, W65, W67, W70). MAUI's Windows handler answers every
  `Position` and `CurrentItem` change with a scroll, including the ones it makes itself; that feedback hijacks
  programmatic scrolls (W53.1), moves content under a finger (W54.1), undoes the wheel and keys (W54.6, W54.9) and
  scrambles the load (W52.2–W52.4). Revisions 5 to 7 told MAUI's answer from an app's write by where it happened or by
  its value, and each lost some app command (revision 7's R3: an app writing `Position = 1` while Reactor's projection
  heads for 2 was skipped because 1 was MAUI's predicted centre; W67.2b). Revision 8 never skips an app's write, of any
  value, and rule 8 holds unchanged:

  1. **Reactor's own handler** (`ReactorCarouselViewHandler`, a subclass of MAUI 11's Windows `CarouselViewHandler`,
     registered for Reactor's carousel by `UseReactor()` on Windows; `UseReactor()` is already required for the menu bar
     and the keyboard order, and without it the port isn't created and one diagnostic says why). Its own mapper wraps
     the `Position` and `CurrentItem` entries; MAUI's other carousels are untouched (no global `ModifyMapping`).
  2. **Brackets made in MAUI's own statements.** MAUI's handler enters its answering code from three subscriptions:
     `ItemsView.Scrolled` and the list's `SizeChanged` (the first statements of `ConnectHandler`, 44–52), the scroll
     viewer's `SizeChanged` (`OnScrollViewerFound`, 94–111) and, inside `CreateCollectionViewSource` (131–147), the
     template collection's subscription to the items source. Reactor's overrides subscribe an opener in the statement
     before calling MAUI's and a closer in the statement after; MAUI's code in between is straight-line and runs no app
     code, so **nothing can be subscribed between an opener and MAUI's handler** (an app's `HandlerChanging` handler
     runs before `ConnectHandler`; an app subscriber on the items source registered before the handler exists runs
     before the opener, one registered later after the closer: W70.2, W70.6).
  3. **Who made a change**, from `INotifyPropertyChanged` (subscribed at construction, before anyone), each change a
     frame until its mapping closes it (MAUI raises the notification, then the events, then the mapping:
     `BindableObject.SetValueActual` 733–775; W65.8), so nested changes close first:
     - **MAUI's**: inside a bracket, at its top level (no frame open), the **first** change of each property: MAUI's
       handler code writes each property at most once per entry (`CarouselScrolled`: `Position`; the collection
       handler: `CurrentItem`, then `Position`; the initial setup: `CurrentItem`), and a second top-level change of the
       same property is an app's write MAUI queued behind its own (`SetValueCore` 675–702; W65.3);
     - **Reactor's**: exactly **one** change per Reactor setter call (the mount, a projection's target, below): the
       first top-level change of that property during the call whose new value is the value Reactor set (revision 9,
       B4). A setter call opens a one-shot token; the change consumes it; the token closes when the setter returns,
       consumed or not (an equal set makes no change and runs no app code). Every other change during the call is the
       app's, in particular a write an app handler of Reactor's own change makes (nested: a frame is open) and the one
       MAUI queues behind Reactor's set and **drains before the setter returns** (`BindableObject.SetValueCore` 672–699:
       `IsBeingSet` queues it, the loop after `SetValueActual` applies it, at the top level). W70's prototype held its
       own flag across the whole setter (`WindowsCharacterization7.cs` 80, 132–136) and so took that drained write for
       Reactor's; the token is the design, the prototype's flag a recorded mutant;
     - **the same owner as the change being mapped**: the first change inside the mapping of a MAUI or Reactor change
       (MAUI's `UpdatePosition` sets `CurrentItem` once, straight-line, before any app code can run there);
     - **the app's**: everything else — every change made during a change's events, every later change inside a
       mapping (a queued app write), every change outside a bracket and outside Reactor's calls.
  4. **The rule.** A `CurrentItem` mapping (the one that scrolls) is skipped **if and only if** its change is MAUI's or
     Reactor's and the property still holds that change's value. An app's change always maps, scrolls and raises
     `ScrollToRequested`, which the controller takes as a ref command (rule 8). `Position` mappings always run.
  5. **During Reactor's projection MAUI's answer is never made.** At a projection's start Reactor writes MAUI's
     `Position` to the target (Reactor's change: its scroll skipped) and, until the projection rests, its opener sets the
     `Scrolled` event's `CenterItemIndex` to −1 for MAUI's handler alone (the closer puts the value back before any later
     subscriber), so `CarouselScrolled` returns at its "no centre" check (559–562) and writes nothing: MAUI's `Position`
     holds the target throughout (W70.1: 30 dispatches neutralized, the only `PositionChanged` the target's). Hence the
     reviewers' condition holds by construction: an app write **equal to MAUI's `Position`** during a projection is an
     equal set MAUI drops, and it is the target, so it can't change where the carousel ends (W70.3a: lands on 3); **any
     other value** is an app change that scrolls and retargets the motion, reported once at rest (W70.2: `Position = 1`
     during the projection to 2, from a `Scrolled` handler installed in `HandlerChanging`, lands on 1; W70.3b: `0` during
     the projection to 3 lands on 0).
     **The port's projection, in order** (revision 9): (i) the neutralization armed, tied to the controller's own-call
     token (WCP13); (ii) Reactor's `Position := target` (a setter call: one Reactor change, its `CurrentItem` mapping
     skipped; **app code can run here**: `PropertyChanged`, `PositionChanged`, `CurrentItemChanged` handlers, and
     MAUI's drain of what they queued); (iii) if the call was superseded by an app command meanwhile (WCP13), the
     neutralization ends and the `ChangeView` is **not issued**; else (iv) the `ChangeView`. Nothing after (iv) runs app
     code in the call. A superseded projection ends its neutralization at once, so MAUI's own handling of the app's
     command (its `_gotoPosition` guard included) runs as in plain MAUI.
  6. Outside Reactor's projections MAUI derives `Position` from the visible centre as plain MAUI does; its answers are
     MAUI's changes and skipped (W70.4a: a foreign scroll to 3 lands on 3, three answers skipped); an app's write of any
     value, the derived centre included, maps and scrolls (W70.4b: lands on 1); app writes nested in MAUI's answer
     (W70.5a, `PositionChanged`; W70.5b, `CurrentItemChanged`, queued behind MAUI's) and an app's items-source
     subscriber (W70.6a, another item; W70.6b, the item MAUI's handler then picks, which it writes before MAUI's
     handler runs, so it is the app's) all land where the app asked. MAUI's load answer, inside the `SizeChanged`
     bracket, is MAUI's and skipped (W70.7). MAUI's `ScrollTo` handler writes `Position` too, synchronously, for an
     animated index request (`CarouselViewHandler.Windows` 216–235): it is outside the brackets, so the app's; that is
     exact, because the request it carries is an app command (Reactor's own projections never call MAUI's `ScrollTo`
     on Windows), and its mapping's scroll is MAUI's own guarded no-op (`_gotoPosition`, 435).

  *The one remaining equality, stated narrowly.* An app write equal to MAUI's `Position` at that moment is an **equal
  set**, which MAUI drops on every platform before any notification, event or mapping: it is not a write at MAUI's
  level, so there is no command for Reactor to keep or lose. On Windows MAUI's `Position` is then either Reactor's
  projection's target (5: the carousel ends there anyway) or, outside projections, the centre MAUI derived from the
  visible range, exactly as in plain MAUI on Windows (6). Rule 8 ("a `Position` written through the ref is input") is
  unchanged. Revision 7's R3 and R4 are withdrawn: nothing is skipped by value, and an app change to MAUI's inputs
  makes MAUI's later answer MAUI's change (skipped) and the app's write the app's (kept). R2 (MAUI never applying a set
  after a handler for that property threw, W65.5) stands; it is MAUI's, on every platform.

  `Position` is written by Reactor at mount and at each projection's start (rule 1's reasons, iOS's debounce and
  Android's drop, don't apply where Reactor's own write doesn't scroll); MAUI's `Position` after a rest is the item it
  rests on, as on iOS. A seam counts MAUI-owned `CurrentItem` mappings that ran (none should) and app-owned ones that
  were skipped (none can): both 0 in every suite run.
- **WCP3. Projections through the scroll viewer** (W53, W58.1, W59.7, W60.1–5). `ScrollTo(index, animate)` is
  `ChangeView(target, null, null, disableAnimation: !animate)`, the target measured from the shown container: the
  current offset + (index − shown) × pitch + the shown container's offset (Loop: the nearest virtual index for the item,
  the shorter way round). Not MAUI's `ScrollTo`: it is several asynchronous steps (a jump then an animation with peek,
  W53p.4) and its pending work drops a later `ChangeView` (W58.1, W59.7). *Pending* (the controller's `ScrollPending`)
  from the call until the offset is within 0.5 DIP of the target and a non-intermediate `ViewChanged` has arrived, or a
  manipulation starts, or `ScrollBridge.SettleBound` passes. An animated `ChangeView` is intermediate on every frame
  until it lands (W60), so no still frame on its way escapes the pending signal (`Gate_CarouselView_RestDetection`).
- **WCP4. No snap points; alignment by spec 904 rule 6** (W52.0, W60). The scroll viewer stays as MAUI leaves it
  (`Optional`/`Near`): applying the layout's `MandatorySingle` breaks projections and swipes (W60.*.snap). Rests between
  pages (a slow release, the wheel, UIA scrolls, the scroll bar) are what Android's slow release already is: the
  controller reports the nearest item if it changed and aligns it with an animated projection. *Consequence:* one wheel
  notch (45 DIPs) is aligned back, so the wheel doesn't page (plain MAUI's doesn't either, W54.6); Q-WCP1.
- **WCP5. Signals** (W54, W60). The port's `Watch` hears `DirectManipulationStarted`/`Completed`, `ViewChanging`,
  `ViewChanged` and the `HorizontalOffset` property callback (every input raised the last two, UIA included, W60); the
  handler keeps forwarding MAUI's `Scrolled`, `PositionChanged`, `CurrentItemChanged` and `ScrollToRequested` (rule
  4's triggers). `NextFrame` is a one-shot `CompositionTarget.Rendering`, with a 250 ms timer as its fallback (the
  device runner's frame source does the same: a session that stops rendering mustn't stall the poll).
- **WCP6. The platform starts at the declared position, whatever it is, isolated until it does** (spec 904 rule 1;
  revision 6, B2; revision 7, B3; revision 8, B3′: W52, W59, W63, W64, W66, W68, W69, W71). MAUI's load answer is skipped (MAUI's change
  in the `SizeChanged` bracket, WCP2) and leaves the list at item 0, or, looping, centres the virtual index `middle + 1 + index(CurrentItem ??
  first item)` (`LoopableCollectionView.IndexOf` 39–56): right only by coincidence (W64). The port places **every**
  declaration, looping or not, with the list **isolated** until it shows it:
  1. **Isolation** at the scroll viewer's `Loaded`, on natives MAUI's mappings don't own:
     - the scroll viewer (a template part), each an `OwnedNativeValue` (G-14: the prior local value recorded, restored on
       the recorded native only while Reactor still owns it): `Opacity = 0` (nothing drawn), `IsHitTestVisible = false`
       (no pointer: W68.2's hit test lands outside), `IsEnabled = false` (no keyboard focus: Tab skips the carousel,
       W68.5; the item peers stop being keyboard-focusable, W69.2);
     - the list's own `AccessibilityView = Raw`, an `OwnedNativeValue`;
     - **the whole realized subtree out of UI Automation** (revision 8, B3′): WinUI lifts a `Raw` element's accessible
       descendants into the nearest included ancestor (`GhostPlatform.cs` 36), so containers alone leave each item's
       label, button and entry in the control view (W71.1: 9 control elements); the port acquires the scroll viewer's
       descendants through the renderer's one `SubtreeHide<UIElement>` (4g-1's WX1 instance, `Inclusion.cs` 578–635,
       its acquisitions per node with their priors, MF2's `Reconcile` and `Claim`), not a walker of its own: an
       `Exclude` of the scroll viewer at isolation, a `Rehide` at each layout pass of the list while isolated (so
       containers realized and content bound meanwhile go `Raw` too), a `Lift` at the end. W71.2–W71.3: 0 control and 0
       content elements under the list while hidden, also after a far jump realized new containers. Sharing the instance
       makes it compose with the app's own exclusions: a node the app's exclusion already hid isn't acquired again, and an
       app exclusion lifted during placement hands its nodes to the placement's record (SubtreeHide's rules), so each
       restore goes to the value from before the first hide.

     The recorded priors matter: the scroll viewer's template sets its `AccessibilityView` to `Raw` locally, and
     `ClearValue` would turn it into `Content` (W68.0, W68.1r); every restore writes the recorded value back (W69.2,
     W71.4: the scroll viewer's view is `Raw` again).
  2. **Placement.** Not looping, a jump to the declaration × pitch at the same `Loaded` (W63); then at each
     `LayoutUpdated` of the list until revealed, from the **centred container's index** (`IndexFromContainer`, modulo the
     count when looping), never its content, a jump of the difference × pitch, the shorter way round when looping, at
     most three (W64: a recycled container shows its previous content for a frame after a far jump, so content can't
     steer).
  3. **Reveal** once the centred container is the declared item's, centred, **and** its cell is bound to the declared
     item (the cell's `ItemBox`): every isolation value is released (restored while owned) and the subtree lifted (each
     node's acquisition restored while it holds), then the port is ready.
  4. **The watchdog**, independent of layout: frames counted by a one-shot `CompositionTarget.Rendering` chain, and a
     `DispatcherQueueTimer` at 500 ms in case rendering stops; whichever reaches its bound first (30 frames, 500 ms)
     **expires** the placement: the isolation is released and the subtree lifted, the port becomes ready (the controller's first rest then
     projects or aligns: a jump, `jumpNext`), and one `DiagnosticLog` warning names the case (`CarouselView.Placement`:
     never bound, jumps exhausted, layout stopped). It covers a placement whose content never binds, whose three jumps
     are spent, and a list that stops raising `LayoutUpdated`.
  5. **Retirement before reveal** (a handler replacement, an unmount, the port's owner changing): the watchdog stops and
     every isolation value is released on its recorded native while owned and the subtree lifted (a native already gone
     needs nothing; `SubtreeHide` drops acquisitions on nodes that left the tree, MF2).

  W66 (placement, 14 cases: Loop at 0, 1, 3, 4; not looping at 0, 3, 4; peek 0 and 40): **no visible frame shows another
  item or none**; 1–3 frames hidden. The target is MAUI's `Position` as it stands at each step: the mounted declaration,
  or a value an app wrote through the ref before the port was ready (the app's change: its mapping runs),
  which the controller then treats as a ref command (input, reported once at its first rest, rule 8). Nothing else is
  reported: the first rest is a new view's (`rest` Unknown, no input).
- **WCP7. Items transactions** (W56, W61).
  - a. **`ItemsUpdatingScrollMode = KeepScrollOffset` on Windows**, set by the handler at creation (the element doesn't
    expose the mode; spec 904 §5.12). MAUI's default scrolls to the first item from inside every change, before any
    barrier (W61: 6 of 7 show it); with `KeepScrollOffset` the list keeps the visible item. Not on Apple or Android:
    `KeepScrollOffset` crashes there on two removals in a turn (spec 904 §5.1).
  - b. **No same-turn jump on Windows.** A jump in the publication's turn lands before the list has settled (W61: 3 of
    7 wrong alone, "replace all" flashes item 0). The port says so (`ICarouselPort.JumpsInTheSameTurn`, false on
    Windows, true on iOS, Mac Catalyst and Android, where Android needs it, spec 904 §5.4 rule 3); the controller then
    skips `ApplyTransaction`'s jump and the barrier's completion projects (rest Unknown → *Decide* → a jump, with
    `jumpNext`). This is the one controller change.
  - c. **The barrier, before the next frame** (revision 7: W69; its controller transition is e): a `DispatcherQueue` callback at `Low` priority (after
    MAUI's deferred work, queued at `Normal`), then a synchronous layout of the list (`UpdateLayout`); the completion
    runs there, so the controller's jump (*Decide*, `jumpNext`) is issued in the same callback, and the port lays the
    list out once more after a jump, so it applies before rendering. W69, the seven cases twice with MAUI's collection
    answers **not** skipped: in all 14 **the first rendered frame after the change already shows the declared item**
    (the callback ran 3–13 ms after the change, before any frame), nothing moved afterwards in 900 ms. Revision 5's
    two quiet frames left 30–60 ms of whatever the list showed (W61: y2 in "replace all"; W67.4: the first item, with
    MAUI's answers unskipped). Bounded: if the callback hasn't run within 500 ms (a `DispatcherQueueTimer`), the barrier
    completes from the timer, with a trace line. In the window every change of the list's is a jump (W61), so it isn't
    taken for input (WCP1's *Moving*).
  - d. The list's item transitions (W52.0) animate in composition, not in layout: the geometry is final at once (W61's
    frames), so they're left as MAUI's (Q-WCP2).
  - e. **The controller at a verified, input-free completion** (revision 8, B2). A publication's own notifications
    (MAUI's `PositionChanged`, `CurrentItemChanged` and `Scrolled` from the change and the list's layout) call
    `OnTrigger`, which leaves the controller in `Watching{input: false}`; `BarrierDone` (`CarouselPosition.cs` 468)
    projected only from `Resting`, and with no same-turn jump `_rest` still held the pre-change index, so the next rest
    would have **reported** the declared item's new index. Revised transitions (shared code, every port):
    - `ApplyTransaction` without a same-turn jump sets `_rest = Unknown` (the indices moved with the items) and
      `_jumpNext`; the motion region is unchanged.
    - `BarrierDone` for the current epoch, the port and owner unchanged: the window closes; if the window recorded input
      (`_windowInput`: a finger, motion, or a ref's `ScrollToRequested` in the window), as today: `Watching{input}`,
      reported at its verified rest; **else, from `Resting` or from `Watching` with `_input == false`**: `Resting`,
      `rest = Unknown`, *Decide*(`port.Sample()`) at once — *Decide* still sees a finger or motion in that sample (then
      `Watching`, input, reported at rest), else projects the declaration as a jump, **unreported**. `OwnProjecting`
      and `AwaitingAnswer` are unchanged (their rest or answer decides). Obsolete epochs and a changed port or owner are
      ignored as today.
    - Why it's sound: nothing between the publication and the completion set `_input` or `_windowInput`, and the sample
      at completion shows no finger or motion, so whatever moved was MAUI's processing of the change (spec 904 rule 3);
      a motionless user jump inside the window is overwritten, the input-priority limitation spec 904 accepted (review
      6, decision 4). On Apple and Android (same-turn jumps) the motion at completion is normally `OwnProjecting`; when
      it is `Watching` without input (an own jump rested inside the window, then a MAUI notification), the projection
      the next rest would have made happens at the completion instead.
- **WCP8. Layout changes apply on Windows** (W62). MAUI's Windows handler ignores a new `Loop` and a new `ItemsLayout`
  (spacing) after creation. In the transaction (published at rest, rule 3), after the publication, the port refreshes
  in the echo scope when `Loop` or `ItemSpacing` changed: the list's container style with MAUI's padding
  (`spacing / 2` each side, the shape of MAUI's `GetItemContainerStyle`), the scroll bars hidden for Loop (MAUI's
  `UpdateScrollBarVisibilityForLoop`), then `Handler.UpdateValue(PeekAreaInsets)`, MAUI's own mapping, which rebuilds
  its item source with the current `Loop` and spacing (W62.4, W62.5). The list returns to item 0; the barrier projects
  the declaration. A seam `CarouselPorts.AfterPublish(view, previous, next)`, a no-op elsewhere. **Superseded after
  verification round 1 (AB31):** a `Loop` or spacing change remounts the carousel on Windows; the refresh, the seam and
  WCP-R1's re-placement are removed.
- **WCP9. Nothing moves under a finger** (W54.12, W60.22: a write during a hold moves the content under it). Spec 904
  rules 2 and 3 hold through WCP1's *Moving* and *UserDragging*; the long-hold fixture is the oracle.
- **WCP10. The fallback retires** (WCar, WCar2; spec 904 §5.13 deviation 6). `CarouselPorts.IsSupported` is true on
  Windows; `ReactorCarouselView.Portless`, `FallbackSettled`, `SettleFallback`, `UnsettleFallback` and the handler's
  `Fallback`, `ApplyFallback`, `ReportFallback`, `SettleFallback` and its load handlers are removed. Where no platform
  exists (the plain `net11.0` target, headless only) the controller has no port: `Position` is written at mount and
  nothing else happens. WCar2's rule is subsumed: MAUI's load answer is skipped (WCP2's third shape) and nothing is reported before
  the port is ready. **Retired tests** (the code they test is deleted): headless `M1_WithoutAPort_PositionIsWritten_AndPositionChangedReported`,
  `WCar2_AResetBeforeTheListSettles_IsNotReported_AndTheDeclaredPositionIsWrittenBack`,
  `WCar2_AfterAnUnload_TheNextLoadsResetIsNotReportedEither`; device `CarouselView_Fallback_NoPort` ×2; spec 904's
  mutants H9 and H10. What they guarded moves to WCP6's and WCP2's fixtures (the declared item from the first frame,
  nothing reported at load, a ref's change reported once and refused back).
- **WCP11. Echo and ownership** (spec 904's carousel rules, on Windows). Reactor's writes are its `ChangeView`s (the
  controller's own scroll, inside `writeSuppressed`), the placement (WCP6), the layout refresh (WCP8) and the items
  publication: all in the echo scope. None of them writes `Position` or `CurrentItem` itself; what MAUI writes in answer
  to the publication is MAUI's change in the items-source bracket (WCP2), skipped, and an app's write nested in it, or made before it, passes. MAUI's
  events are triggers only, never values
  (rule 4). The port's subscriptions belong to its native (a handler replacement makes a new port, `Owner` changes, and
  the old port's barrier and pending scroll are ignored, as today); WCP2's brackets belong to Reactor's handler (made in
  `ConnectHandler` and `CreateCollectionViewSource`, removed in `DisconnectHandler` and with the old source); unmount retires the controller (rule 7).
- **WCP12. Item names for UI Automation** (W55.0; proposed, reviewers may defer). Narrator reads each page as
  `Microsoft.Maui.Controls.Platform.ItemTemplateContext` (MAUI's wrapper has no `ToString`). On the list's
  `ContainerContentChanging` the port sets the container's `AutomationProperties.Name` to the item's text (WIB1's
  `ItemBox.ToString()`), and clears it when the container is recycled to an item without text.
- **WCP13. An app command made during Reactor's own call is kept, and supersedes the call** (revision 9, B4; shared
  controller, every port; spec 904 rule 8 unchanged). Reactor's own call (`OwnScroll` → `port.ScrollTo`) can run app
  code synchronously: on Windows Reactor's `Position := target` raises the app's `PositionChanged` and the rest
  (WCP2.5 ii); on Android and on iOS's fallback MAUI's `view.ScrollTo` raises `ScrollToRequested` to app subscribers
  before MAUI's own handler; on iOS a jump's `setContentOffset` raises `Scrolled` synchronously. An app command made
  there reaches the controller as a `ScrollToRequested` (an app `Position` or `CurrentItem` change maps to MAUI's
  `ItemsView.ScrollTo`; a ref `ScrollTo` is one). Today `OnScrollToRequested` returns while `_inOwnScroll` is set
  (`CarouselPosition.cs` 239, 492–499), the call goes on to issue the old target's scroll, and the next rest corrects
  back to it unreported: a lost command. Revised:
  1. **The own call is a token** (`CarouselOwnCall`: an id, the request it expects, consumed, superseded, the app's
     last command), replacing `_inOwnScroll`. A port that raises a request itself (Android's and iOS's fallback
     `view.ScrollTo`) calls `call.ExpectRequest(index)` in the statement before; Windows and iOS's offset path raise
     none.
  2. **`OnScrollToRequested(index, animate)`** (the handler passes the request's index, or the item's index in MAUI's
     items, or none): the **first** request during the call equal to the expected one is the call's own and is
     consumed; every other request — any request on Windows, a second one, one of another index, one after the call
     returned — is an app command (a request for an item not in MAUI's items is none: MAUI ignores it, and so does
     the controller): the existing `Input()` (`OwnProjecting` → `Watching`, input, the window's input,
     `_jumpNext` and the give-up cleared) and, while the own call is current, `call.Superseded = true` with the command
     recorded. Two requests of equal value can't be told apart and needn't be: whichever is taken as the own one, one
     input is recorded, both land on the same item, and it is reported once.
  3. **Supersession withholds the old scroll.** Each port checks `call.Superseded` in the statement before issuing
     its native scroll and returns without issuing it (Windows: step iii; iOS's offset path: before
     `setContentOffset`; Android: before `view.ScrollTo`). After a superseded call the controller is `Watching` with
     input, so no rest projects or corrects back to the old target (`OwnRested` only runs from `OwnProjecting`); the
     app's command lands and is reported once at its verified rest (rule 8), then answered as any input is.
  4. **When the old scroll is issued after the app's** (only where MAUI's own handler issues the port's scroll: Android
     and iOS's fallback, whose `view.ScrollTo` dispatch runs app subscribers registered before MAUI's handler, and so
     before MAUI's scroll of the old target), the controller, after the port call returns, issues the recorded app
     command once more through the port as **the app's** (a new token expecting it; the motion stays `Watching` with
     input), so the app's target is the last native scroll. Its one visible trace: an app `ScrollToRequested`
     subscriber sees that request twice. **Corrected after PR #35's review (H3):** the replay is a call too, so a command
     the app makes inside it (a handler that redirects again, in the same dispatch order) supersedes the replay; the
     controller replays in turn while a replay was superseded and its own native scroll issued after the app's, up to
     `MaxReplays` (3), so the newest command is the last native scroll. Revision 9's "it can't lose a command" held only
     for one nested command; with the loop it holds for up to three in a chain, and a handler redirecting forever stops
     after three replays (its last command's native scroll may then precede an older dispatch's).
  5. **Later turns.** An app command while `OwnProjecting` after the call returned supersedes it too (the call's
     token is still current until its rest): the port's pending own scroll stops counting (`ScrollPending` false) and
     Windows ends the neutralization; the app's native scroll replaces the in-flight one (W70.2, W70.3b).
  6. **Equal values.** An app `Position` write equal to Reactor's target, during the call (queued, drained) or later,
     is an equal set: MAUI drops it (`SetValueActual`, no notification, no mapping, no request), so nothing is
     superseded, the projection lands on the target, nothing is reported (no double report). An app **`ScrollTo`**
     equal to the target is a request, so a command: it supersedes the call, lands on the target, and is reported
     once.

**The seam.** `ICarouselPort` (spec 904 §5.13) unchanged but for `bool JumpsInTheSameTurn { get; }` (WCP7b) and
`ScrollTo(int index, bool animate, CarouselOwnCall call)` (WCP13: the port calls `ExpectRequest` before a request it
raises itself and checks `Superseded` before its native scroll; Apple's and Android's ports gain those two
statements); the controller changes in three places (WCP7b's skip, WCP7e's completion, WCP13's token replacing
`_inOwnScroll`, with `OnScrollToRequested(int? index, bool animate)`). The
port is split so that its logic is headless-testable: platform-neutral `CarouselPaging` (shown from a list of
containers, the target offset, Loop's nearest virtual index, aligned), `ScrollViewerMotion` (moving and user-dragging
from the four events), `OwnScroll` (pending: target, final `ViewChanged`, manipulation, bound) and `QuietFrames` (the
barrier's frame rule), plus `MauiWriteOwners` (WCP2's frames, brackets and owners, platform-neutral: the handler feeds it the notifications, the brackets' openers and closers, Reactor's own setter calls and the mappings' begin and end, and asks it at each `CurrentItem` mapping), and `PlacementIsolation` (WCP6's owned values, the `SubtreeHide` acquisition, reveal and watchdog, over `INativeValuePort`, `ISubtreeHost` and a frame/timer clock); the handler subclass `ReactorCarouselViewHandler` (WCP2.1–2.2, its overrides and mapper); the WinUI adapter
`WinUICarouselPort` (`#if WINDOWS`) only reads and writes the native through them.

**Tests** (each oracle names the mutant that must turn it red; every zero oracle has its positive control):

| Headless (`tests/Reactor.Maui.Tests`) | Oracle | Mutant |
|---|---|---|
| `CarouselPaging` shown | the nearest container's item wins over the first visible and the leftmost; Loop's duplicates map to their item; ties at 0.5 DIP pick one deterministically | first visible container; virtual index unmapped |
| `CarouselPaging` target | relative to the shown container (offset + Δindex × pitch + delta); Loop takes the shorter way round the five items (4 → 0 is +1) | absolute `index × pitch`; no wrap |
| `ScrollViewerMotion` | a held manipulation with no `ViewChanging` is user-dragging; inertia isn't; a non-intermediate change isn't moving; an intermediate one is until the final; a new manipulation resets the inertial flag | user = manipulating; a lone `ViewChanging` counts as motion |
| `OwnScroll` pending | pending until within 0.5 and a final `ViewChanged`; ended by a manipulation; ended by the bound (an injectable clock); positive control: pending on the frame after the call | pending ends at the call; never ends |
| `QuietFrames` barrier | completes after two equal, eventless, non-intermediate frames after the low-priority callback; an event restarts the count; bounded at 60 | one frame; no restart on an event |
| WCP2 owners (`MauiWriteOwners`, driven in MAUI's measured order: notification, events, mapping; same-property sets queued behind the outer set) | MAUI's: the first top-level change per property in a bracket; Reactor's: its own setter call; the first change inside a MAUI or Reactor mapping shares its owner; the app's: a change during events, a second change inside a mapping, a second top-level change of a property in a bracket, anything outside | first-change-per-bracket dropped (a queued app write taken for MAUI's); mapping ownership not inherited (MAUI's `UpdatePosition` taken for the app's) |
| WCP2 refused (positive control) | MAUI's answer in each bracket (`Scrolled`, the items source, `SizeChanged`) is skipped exactly once and still holds its value; Reactor's target write is skipped; with the owners off they map and scroll | owners off |
| WCP2 accepted (B1, B1′, B1″; every app write keeps its scroll and is reported once by the controller) | (a) an app `Scrolled` handler subscribed before connecting, (b) after, (c) **installed from `HandlerChanging`**, each writing `Position = 1` **during Reactor's projection to 2** (W67.2b's case: lands on 1, reported once) and, separately, the derived centre during a foreign scroll; (d) a `PositionChanged` handler nested in MAUI's answer, (e) a `CurrentItemChanged` handler nested in MAUI's mapping (queued), each writing 4; (f) an app subscriber on the items source registered before the handler writing another item, and (g) the item MAUI's handler then picks; (h) a write at a later turn during a projection: the target (an equal set: lands on the target, nothing reported) and the start (lands on the start, reported once); (i) a write before ready of any value (placement targets it, reported once); (j) an exception thrown by an app handler nested in MAUI's answer, caught, then a same-turn write of another property | revision 7's value rule (W67.2b skipped: (c) lands on 2, unreported); any adjacency taken from app-reachable subscriptions; a bracket left open by the closer's absence (a later app write taken for MAUI's) |
| WCP7b controller | a port with `JumpsInTheSameTurn = false`: an items transaction issues **no** scroll in its turn; with `true` (positive control) the same-turn jump is issued, as today; every existing `CarouselPositionTests` case unchanged with `true` | the flag ignored |
| WCP7e controller (B2) | (1) a publication, then `OnTrigger` (a MAUI notification: `Watching{input: false}`), then the barrier completes **before any poll frame**: one jump to the declaration in the completion's turn, nothing reported, then the verified rest reports nothing; (2) as (1) with a ref's `ScrollToRequested` between the publication and the completion: no projection, the ref's item reported once at its rest; (3) as (1) with a finger in the sample at completion: no projection, reported once at rest; (4) as (1) with motion frames polled before the completion (`_input` set): reported once, not projected over; (5) an obsolete epoch's completion while `Watching`: nothing; (6) without a same-turn jump `_rest` is `Unknown` after the transaction (the declared item's new index isn't reported at the next rest) | `BarrierDone` projecting only from `Resting` (revision 7: (1) makes no jump at completion and reports the new index at rest); `_rest` kept (6); the input guard dropped ((2)–(4) projected over) |
| WCP13 controller (B4; a fake port whose `ScrollTo` runs a callback in the middle of the call, as Windows' setter, Android's dispatch and iOS's synchronous `Scrolled` do) | (1) during the projection to 2 the callback raises an app request for 4 (gpt's sequence: the app's `Position = 4`, queued and drained, mapped to `ScrollTo(4)`): the port's `ScrollTo` returns **without issuing 2**, the controller is `Watching` with input, the fake lands on 4, reported once (4), and no rest projects 2; (2) during the projection to 3 a ref `ScrollTo(1)` (Claude's sequence): as (1), lands on 1, reported once; (3) on an Android-shaped port (expects its own request; the callback runs inside its dispatch, after which the fake issues 3): the controller re-issues 1 after the call, the last native scroll is 1, reported once; (4) the own request alone (positive control): consumed, nothing reported, lands on the target unreported; (5) an app request equal to the target inside the call: one input, lands on the target, reported once; an app equal `Position` write (no request): nothing superseded, nothing reported; (6) an app request a turn later while `OwnProjecting`: superseded, `ScrollPending` false, lands on the app's item, reported once | `_inOwnScroll` discard kept ((1), (2) land on the old target unreported); the superseded scroll not withheld ((1) ends on 2); no re-issue ((3) ends on 3); every request in the call taken as own ((5) unreported); no request taken as own ((4) reported) |
| WCP2 single-change ownership (B4; `MauiWriteOwners`) | Reactor's setter: its one change is Reactor's; a write by its `PositionChanged` handler (nested) and one queued and drained before the setter returns (top level) are the app's; an equal Reactor set opens and closes the token with no change, and a change after it is the app's | ownership spanning the whole setter (the drained write taken for Reactor's: its scroll skipped) |
| WCP8 seam (superseded by AB31) | `AfterPublish` runs for a `Loop` or `ItemSpacing` change, inside the echo scope and at rest; not for an items-only or peek-only change; not while moving (the transaction waits) | run on every publication; run outside the scope |
| WCP10 | the retired tests are removed with the code; the plain-target controller with no port writes `Position` at mount and never reports (a `PositionChanged` raised outside the scope reports nothing) | — |

| Device (`windows-latest`, both registries where listed) | Oracle | Mutants |
|---|---|---|
| The 21 `deferred-4g-3` rows (3 gates; 9 `CarouselView_*` × 2) | spec 904 §5.8's oracles, unchanged, on Windows. Drivers: `CarouselPlatform.Drag` is `InputInjector` touch (a real direct manipulation, W54), injected from the touch injector's process since PR #43 (§2.2; in process without it), its hold re-injecting the contact while the hold's work runs and failing if the manipulation closed before or during it; `Fling` is a touch flick; `Accessibility` is UIA's `ScrollItem.ScrollIntoView` on the peeking neighbour (W55.4); `CarouselView_Swipe`'s positive witness extends to Windows (MAUI raised `PositionChanged` while moving, W60.10). **One oracle per platform** (Q-WCP5): `CarouselView_Geometry`'s item width on Windows is `width − peeks − spacing` (W58.1: MAUI's Windows pitch includes the spacing), its other two oracles unchanged | per rule below |
| `CarouselView_Load_Windows` (new, both; replaces the load coverage `CarouselView_Fallback_NoPort` had) | W66's 14 cases through Reactor (Loop at 0, 1, 3 and the last; not looping at 0, 3 and the last; each without and with peek 40; spacing 8 on the peek cases): **from the first rendered frame, no visible frame shows another item or none**, aligned at the first rest, nothing reported. **While hidden** (sampled every frame): the scroll viewer's `Opacity` 0, `IsHitTestVisible` false, `IsEnabled` false; a hit test at the carousel's centre lands outside it; Tab from a button before the carousel lands on the button after it (the hidden period held open by a test seam that delays the reveal); a **recursive** walk of the list's peer finds **no control and no content element** (an item template of a label, a button and an entry; a far jump while hidden realizes new containers, and they and their content are out too: W71); **after the reveal**: Tab lands on an item, the item peers are control elements, the hit lands on a cell, every node the placement acquired has exactly its recorded prior local value back (the scroll viewer's `AccessibilityView` `Raw`, the containers' and their descendants' values as before), nodes it didn't acquire untouched, and the visible items' label, button and entry are control elements again (counts differ with the virtualization cache, W71.4, so the oracle is per node). Positive controls: MAUI's own looping placement at 3 is wrong (a plain carousel in the same run, W64) and the guard skipped MAUI's load answer (a seam count > 0) | WCP6 off (Loop 3 shows item 1; not looping shows item 0); placement steered by content (a stale frame visible or an overshoot); **containers only instead of the subtree** (the items' buttons and entries stay in the control view, W71.1); no isolation, or each of its parts off (a stale frame visible; the hit lands inside; Tab enters an item; the item peers stay control elements); restore by `ClearValue` (the scroll viewer's view becomes `Content`) |
| `CarouselView_Placement_Watchdog_Windows` (new, both) | forced through seams: (1) the content never binds (the bound check always false), (2) the jumps exhausted (each jump's target off by a page), (3) layout stops (the port's `LayoutUpdated` handler detached after the first): in each, **at the bound** (30 frames, or 500 ms) the isolation is released to its recorded priors, the port is ready, one diagnostic names the case, and the controller's first rest lands the declared item, nothing reported; (4) **retired before the reveal** (the carousel unmounted, and separately its handler replaced, while hidden): every isolation value restored on the old native, the watchdog stopped (no diagnostic afterwards, no write to the old native after the retirement) | the watchdog driven by `LayoutUpdated` (case 3 never reveals); no release at expiry; readiness kept false at expiry (the controller never recovers); no release at retirement |
| `CarouselView_ItemsChange_FirstFrame_Windows` (new, both; B2's device half) | the seven cases through Reactor (the controller, not a hand `ChangeView`): the first rendered frame after each change is the declared item (W69's oracle), nothing reported; and once more with a ref `ScrollTo` issued between the change and the completion: reported once, not projected over | WCP7e's mutants; WCP7c's |
| `CarouselView_OwnCallCommands_Windows` (new, both; B4's device half) | through Reactor, the app's handler on Reactor's carousel (`.Set`) reacting **inside Reactor's own `Position := target` setter**: (a) a `PositionChanged` handler writes `Position = 4` during the projection to 2 (MAUI queues it and drains it before the setter returns): lands on 4, reported once (4), no frame after it heads back to 2; (b) the same handler calls `ScrollTo(1)` during the projection to 3: lands on 1, reported once; (c) the handler writes `Position = 2` during the projection to 2: lands on 2, nothing reported; (d) a `CurrentItemChanged` handler writes `CurrentItem = p4` during the projection to 2: lands on 4, reported once; each also in an app that refuses (back to the declaration after the report) | WCP13's mutants; WCP2's ownership spanning the setter ((a) lands on 2 unreported) |
| `CarouselView_MauiQuiet_Windows` (new, both) | W53.1's case through Reactor: declared 0 → 3 lands on 3 with one projection (refused: MAUI's answer); during a touch drag no frame moves the offset more than the finger's step (W54.1's jump); accepted, through the ref, each reported once and then refused back to the declaration (and, in an accepting app, kept): `Position = 1` during Reactor's projection to 2 (lands on 1: W70.2) and the projection's target during it (an equal set: lands on the target, nothing reported: W70.3a); `Position = 2` at rest; `Position = 4` from an app `Scrolled` handler installed **from `HandlerChanging`** during a scroll; `Position = 4` from a `PositionChanged` handler nested in MAUI's answer; `CurrentItem = p4` from a `CurrentItemChanged` handler nested in MAUI's mapping; `CurrentItem` set to another item from an app `CollectionChanged` subscriber **registered before MAUI's** during an items change (reported once at the barrier's completion); `CurrentItem` set to the item MAUI's handler then picks, from the same subscriber (the app's: reported once, it stays) | WCP2's mutants above; the guard always on (no ref write scrolls) |
| `CarouselView_LayoutChange_Windows` (new, both) | after mount: Loop on (the list's items > the count; a swipe from the last item shows item 0) and `ItemSpacing` 10 (the container's padding 5), each then the declared item shown, nothing reported | WCP8 off |
| `CarouselView_Keyboard_Windows` (new, both) | the shown item's container focused, Right: `[1]` once, aligned; refused: back | (WCP1's jump-as-input) Moving required for a report |
| `CarouselView_Wheel_Windows` (new, both) | one notch: nothing reported, realigned to the declaration; three notches past half a page: `[1]` once, aligned (pins WCP4 and Q-WCP1) | alignment skipped (rests between pages) |
| `CarouselView_ItemNames_Windows` (WCP12, both) | the items' UIA names are their texts (`ItemBox`), positive control: the plain MAUI carousel's are the wrapper's type name | WCP12 off |
| **Removed**: `CarouselView_Fallback_NoPort` ×2 (WCP10) | — | — |

**Mutants per rule** (device unless marked headless; each must turn the named test red):

| Rule | Mutant | Red |
|---|---|---|
| WCP1 | shown = the first visible container | `Gate_CarouselView_ShownGeometry` (peek) |
| WCP1 | *Moving* ignores intermediate | `Gate_CarouselView_RestDetection` (uncovered motion); headless `ScrollViewerMotion` |
| WCP1 | *UserDragging* = manipulating (inertia as a finger) | headless `ScrollViewerMotion`; on the device it is equivalent (a deceleration is input as motion either way), recorded as such |
| WCP2 | owners off (every mapping runs) | `CarouselView_MauiQuiet_Windows`'s refused half, `CarouselView_Swipe`, `CarouselView_DeclaredChange`; headless refused |
| WCP2 | revision 7's rule: skip on a value match regardless of the target in flight | headless accepted (c); `CarouselView_MauiQuiet_Windows` (W70.2's case lands on 2, unreported) |
| WCP2 | no neutralization during projections (MAUI's `Position` drifts to derived centres) | headless accepted (h) (a write of a passed centre becomes an equal set); `CarouselView_MauiQuiet_Windows` |
| WCP2 | an opener subscribed outside MAUI's statements (in `Create`, or at `HandlerChanging`) | headless accepted (c) |
| WCP2 | every mapping skipped | `CarouselView_MauiQuiet_Windows`'s accepted half, `CarouselView_RefScrollTo` |
| WCP2 | the closer not restoring the centre | headless (a later subscriber sees −1) |
| WCP3 | MAUI's `ScrollTo` instead of `ChangeView` | `Gate_CarouselView_ShownGeometry` (peek: off centre after a jump that animates; dropped scrolls) |
| WCP3 | never pending | `Gate_CarouselView_RestDetection` |
| WCP4 | `MandatorySingle` applied | `CarouselView_DeclaredChange` (lands one page short) |
| WCP5 | no `ViewChanged`/offset watch | equivalent on the device while MAUI raises `Scrolled` for every `ViewChanged` (W60's signals: the counts are equal), so the port's watch is a defence against MAUI's plumbing, recorded as equivalent; headless: the adapter's subscriptions are counted by a seam |
| WCP6 | no placement | `CarouselView_Load_Windows` (Loop 3, not looping 3) |
| WCP6 | placement steered by the container's content, not its index | `CarouselView_Load_Windows` (an overshoot, W64's three jumps, or a stale frame) |
| WCP6 | no isolation (each of `Opacity`, `IsHitTestVisible`, `IsEnabled`, the subtree's `Raw`, in turn) | `CarouselView_Load_Windows`'s hidden-state checks |
| WCP6 | containers only (no subtree) | `CarouselView_Load_Windows`'s recursive UIA walk (W71.1) |
| WCP6 | no `Rehide` while isolated | `CarouselView_Load_Windows`'s far-jump case (new containers in the control view) |
| WCP6 | restore by `ClearValue` | `CarouselView_Load_Windows` (the scroll viewer's view after the reveal) |
| WCP6 | the watchdog on `LayoutUpdated`; no release at expiry; readiness kept at expiry; no release at retirement | `CarouselView_Placement_Watchdog_Windows` (3), (1), (1)–(3), (4); headless `PlacementIsolation` |
| WCP7a | MAUI's default mode | `Gate_CarouselView_ItemsBarrier`, `CarouselView_ItemsChange` (the first item shows) |
| WCP7b | same-turn jump on Windows | `CarouselView_ItemsChange` ("replace all": a frame of the first item); headless WCP7b |
| WCP7c | two quiet frames instead of the same callback; no layout after the jump | `CarouselView_ItemsChange` (frames of another item before the projection, W67.4); `Gate_CarouselView_ItemsBarrier` |
| WCP7e | `BarrierDone` only from `Resting`; `_rest` kept; the input guard dropped | headless WCP7e (1), (6), (2)–(4); `CarouselView_ItemsChange_FirstFrame_Windows` |
| WCP2 | Reactor's ownership spanning the whole setter (W70's prototype flag) | headless WCP2 single-change ownership; `CarouselView_OwnCallCommands_Windows` (a) |
| WCP13 | the `_inOwnScroll` discard kept | headless WCP13 (1), (2); `CarouselView_OwnCallCommands_Windows` (a), (b), (d) |
| WCP13 | the superseded scroll issued (no `Superseded` check in the port) | headless WCP13 (1); `CarouselView_OwnCallCommands_Windows` (a), (b) |
| WCP13 | no re-issue after a call whose own scroll followed the app's | headless WCP13 (3) |
| WCP13 | every request during the call taken as own / none taken as own | headless WCP13 (5) / (4) |
| WCP8 | no refresh | `CarouselView_LayoutChange_Windows` |
| WCP12 | no names | `CarouselView_ItemNames_Windows` |

**Gate premises** (characterized; if one fails in implementation, stop and report):

1. **Shown is the visual centre** on Windows with peek, spacing and Loop (`Gate_CarouselView_ShownGeometry`; W58).
2. **Rest detection covers own motion** (`Gate_CarouselView_RestDetection`; W60: intermediate every frame).
3. **The barrier**: the seven cases land on the declared item with no frame showing the first item (`Gate_CarouselView_ItemsBarrier`; W61's `KeepScrollOffset` row).
4. **Ownership holds for the whole suite**: the seam's two counts (MAUI-owned `CurrentItem` mappings that ran; app-owned ones skipped) are 0 at the end of every Windows run.
4a. **The first visible frame is the declared item** at every position, looping or not, with and without peek, and **the hidden list is isolated** (no hit, no focus, no item in the control view) (`CarouselView_Load_Windows`; W66, W68, W69).
4b. **The publication's first frame is the declared item** in the seven cases (`Gate_CarouselView_ItemsBarrier`; W69).
5. **Touch reaches a direct manipulation in the runner's session** (W54, W60: `DirectManipulationStarted` on every drag).
6. **The Windows gate ×3** in gate mode with **0 `deferred-4g-3` skips**: the 21 rows leave `windows-skips.tsv` as their fixtures pass, the class stays defined with no rows.
7. **Apple and Android unchanged** (the controller and the handler are shared): full local suites on the iPhone, the iPad and Android, Apple CI's Mac job, and the shipping gate; every `CarouselPositionTests` case passes unchanged.
8. Release build of `Reactor.Maui.slnx` with 0 warnings; headless green on macOS and on Windows.

**Performance premises.** The port works only while the controller polls (a signal to two still frames): its sample
walks the realized cells (three to five) with one `TransformToVisual` each, as the other ports do; measured in
`Gate_CarouselView_RestDetection` (the median `Sample()` cost, reported, expected well under 0.5 ms). WCP2 adds, for Reactor's carousel, a frame push and pop per `Position`/`CurrentItem` change, an owner check per
mapping and, during its own projections, one field write per `Scrolled` dispatch (no allocation on the hot path: a fixed-depth array of frames), and nothing for every other carousel (Reactor's mapper is its own handler's). The paired Windows benchmark (§7.3, PF1–PF5) runs the
PR head against 4g-2's head: no metric outside its tolerance (no bench has a carousel, so it proves the shared code
didn't regress; the carousel's own cost is the sample figure above).

**Questions for the review:**

- **Q-WCP1. The wheel.** One notch moves 45 DIPs (90 horizontal) and is aligned back (WCP4), so a mouse can page only
  with fast multiple notches, the scroll bar, the keyboard or the app's buttons (and the indicator); plain MAUI's wheel
  doesn't page either (W54.6). The alternative, a port that pages per notch (`PointerWheelChanged` over the carousel →
  a page in the wheel's direction, reported at rest as input), adds an input path of Reactor's own. Recommended: no, as
  MAUI; revisit with a real user's mouse.
- **Q-WCP2. The list's item transitions** (WinUI's entrance, add/delete, reorder, content) animate pages on every items
  change. Keep (MAUI's look, recommended) or clear for the carousel?
- **Q-WCP3. Loop through MAUI's `ScrollTo`** moves to a virtual index near the start (W57.5), so a ref's jump can leave
  only a few items to swipe back through before the list ends. Reactor's own projections are relative (WCP3) and don't;
  a ref's `ScrollTo` is MAUI's. Recorded, upstream.
- **Q-WCP4. The fourth way MAUI's Windows carousel differs**: its pitch includes the spacing (W58.1). Matching iOS would
  mean containers wider than `viewport − peeks`, so different neighbour widths and offsets than plain MAUI on Windows.
  Recommended: keep MAUI's Windows geometry, the device oracle per platform (Q-WCP5 is that oracle change).
- **Q-WCP5. The one oracle change**: `CarouselView_Geometry`'s "the item is the width minus both peeks" becomes, on
  Windows only, "minus both peeks and the spacing" (MAUI's Windows layout, W58.1). It is a platform fact, not a weaker
  test: the oracle still fails on any other width, and the other two oracles are unchanged.
- **Q-WCP6. WCP12 in 4g-3 or later** (it is accessibility, not position).
- **Open item, not a question: W67's teardown crash.** W67's process exited with `0xC000027B` after its last row was
  logged (R6), in a fixture that leaves a `CompositionTarget.Rendering` handler, plain MAUI carousels mid-scroll and a
  guard mapping behind; the next fixture ran normally. The implementation's first step reruns W67 alone with crumbs
  (`WinIx.Crumb`) around its teardown; if Reactor's carousel reproduces it, it is a gate blocker, reported before going on.
- **Ordering that remains, and why it is safe.** WCP2's brackets rest on one ordering only: MAUI's own subscription sits
  between two of Reactor's statements in Reactor's override, with only MAUI's straight-line code between them (WCP2.2),
  which a MAUI upgrade could change; the handler's tests pin it (a bracket that saw no MAUI subscription, or a MAUI
  handler outside a bracket, fails the seam's counts), and a MAUI bump re-runs W70 (by hand: `Characterize_Win_W70_OwnedWrites`
  on demand; no automated pin of the MAUI version, PR #35's review L6). App subscribers anywhere else, before
  or after, are the app's by construction (W70.2, W70.6). The `INotifyPropertyChanged` subscriber is made at
  construction, before anyone, and only orders frames; a later one would see the same changes.

**Upstream (MAUI) issues found, to be filed (pending approval; none filed):** the Windows carousel's feedback loop (its
`Scrolled` sets `Position`, whose mapping scrolls: programmatic scrolls hijacked, content moved under a finger, wheel and
keys undone; W53, W54); its initial position isn't shown (Position 1 stays on item 0; 3 lands on 0 or 1; W52); the
layout's snap points are never applied (W52.0), and applied by hand they restrict `ChangeView` to one page (W60); `Loop`
and `ItemsLayout` changes after creation are ignored (W62; #29412 covers Loop); `KeepItemsInView` shows the first item
after every change (W56); a `ChangeView` is dropped while MAUI's own asynchronous `ScrollTo` is pending (W58.1, W59.7);
the items' UI Automation names are the wrapper's type name (W55.0); a jump `ScrollTo` with Loop resets the virtual index
near the start (W57.5); the looping initial placement centres one past the current (or first) item (W64,
`LoopableCollectionView.IndexOf`'s `+ 1`); after a `PositionChanged` or `CurrentItemChanged` handler throws, that property
is never set again on the view (`BindableObject.SetValueCore` leaves `IsBeingSet`, W65.5; Controls-wide, not the carousel's).

Found in implementation (same status): MAUI's animated `ScrollTo` (jump to the item, measure, jump back, animate by the
measured distance) lands short or elsewhere when anything moves the list in between, and plain MAUI loses a `CurrentItem`
written in a `CurrentItemChanged` handler (it rests on the item before; W72); its Windows handler, disconnected while its
list stays in the tree, throws from its scroll handler (`ItemsViewHandler.HandleScroll`: "PlatformView cannot be null",
run `48788311009`).

#### 5.7.1 As built (4g-3)

The rules hold as designed; these are the deviations, each with the evidence that forced it (the device runs are
`maui-windows.yml` dispatches on `maui/phase-04g3-carousel`; the port keeps a trace when `CarouselPlacementSeams.Trace` is
set, which the carousel fixtures print).

| # | Rule | As built | Why (evidence) |
|---|---|---|---|
| AB1 | WCP1 *Shown* | The container **in view** nearest the viewport's centre, by the list's own index for it (`IndexFromContainer`; looping, modulo the count), not by the cell's `ItemBox`. | A cell keeps a removed item until MAUI rebinds it (8 frames with no sample after a publication) and recycled containers keep stale positions (−15000 DIPs at MAUI's loop offsets): run `48788311009`. MAUI's geometry alone (`v × pitch`) is wrong while the panel estimates its extent and anchors its content (the offset moved 212 DIPs under a centred item, reported twice: run `48792035325`). `Gate_CarouselView_ShownGeometry` checks it against the platform's centred text. |
| AB2 | WCP1 *Aligned* | Within `max(1, the offset's single-precision step + 0.5)` DIPs. | WinUI keeps the offset in single precision; MAUI's looping list starts near 9.8e7 DIPs, where offsets are 8 DIPs apart: item 4 rested 4.1 off after six projections (run `48784764981`). The gate's oracle uses the same tolerance on Windows; non-looping it is 1. |
| AB3 | WCP6.2 placement | Steered by the container in view (AB1), a jump waits for its layout pass (the offset unchanged and fewer than two passes since), at most three corrective jumps; a jump past the panel's estimated end is a plain jump (AB4's realize-first path was removed after PR #35's review, M11). | Steering by a far container overshot at loop offsets (run `48788311009`, loop position 1 revealed on p0); the 14 cases now reveal with no wrong visible frame (run `48795377937`). |
| AB4 | WCP3, WCP7c | Targets aren't clamped to `ScrollableWidth`; the barrier asks the controller's own jump again (twice at most) inside its callback. **The realize-first path is removed after PR #35's review (M11):** a jump past the panel's estimated end is a plain jump, and the placement's corrective jumps, the barrier's asks and AB14's per-frame chase take it the rest of the way. | The virtualizing panel estimates its extent: "shrink below" stopped at 388 for 600 (run `48788311009`). The realize-first path had no discriminating oracle: device mutant m22 survived (`48848480505`, the only difference fewer hidden placement frames, which healthy runs also show), so it isn't shipped. |
| AB5 | WCP2, WCP13 | MAUI's `ScrollTo` for an index or an item on Reactor's carousel is served by Reactor's handler through the scroll viewer once the port is ready (`ReactorCarouselViewHandler.ScrollTo` → `WinUICarouselPort.AppScroll`): MAUI's `Scrolled` answers neutralized until it lands, then MAUI's `Position` written to the landed item (MAUI's write, in a bracket). A request made inside Reactor's publication waits for its barrier; one made in an app's `CurrentItem` mapping is resolved through the item (MAUI's index is stale during a collection change). | MAUI's own animated `ScrollTo` landed at 1030 for 1200, at 812 then 600, and at 0 for 900 (run `48788311009`); plain MAUI loses a nested `CurrentItem` write (W72, run `48792035325`). App commands now land where asked (WCP13's (a)–(d) and the MAUI-quiet cases, run `48802336945`). |
| AB6 | WCP7e | A completion with nothing laid out (no sample) watches: the first verified rest projects, unreported. | A layout change rebuilds MAUI's item source; deciding on nothing left the list at item 0 with no poll (run `48784764981`). Headless `WCP7e_ACompletionWithNothingLaidOut…`. |
| AB7 | WCP2.5 | MAUI's `Scrolled` is neutralized during the initial placement too. | MAUI's `Position` holds the declaration through the placement's jumps. |
| AB8 | WCP13.6, WCP2 accepted (g) | An app's command to the declared item is one input and lands there, but isn't reported: the controller reports a rest only where it differs from the declaration (spec 904's rule). | No double report and nothing lost: the carousel is where both asked (`WCP13_AnAppRequestEqualToTheTarget…`; the MAUI-quiet fixture's "the item MAUI's handler then picks"). |
| AB9 | WCP6.4–6.5 tests | The forced cases: "never bound" (the bound check off), "jumps exhausted" (each jump a page off, alternately), "layout stops" (the port's layout handler never attached); retirement by unmount and by the port's own retirement (the path a handler replacement takes). | Detaching MAUI's handler with its list in the tree throws inside MAUI (above). |
| AB10 | Seam | No `QuietFrames`: revision 7's WCP7c replaced revision 5's quiet frames; the seam's list kept the old name. | — |
| AB11 | WCP1 keyboard (test) | The keyboard fixture lets the focus's own bring-into-view requests run before pressing Right. | A programmatic `Focus` brings its item into view asynchronously; pressed at once, Right reached item 1 and those late requests took the list back to item 0 (run `48812766812`'s trace: 300 at 155 ms, 0 at 167 ms). A user's focus and key are never that close. |
| AB12 | Device tests | `PositionChanged` and `CurrentItemChanged` app handlers are subscribed on the view after mount (the same event order as `.Set`); `HandlerChanging` and the items-source subscriber through `.Set` at mount, as specified; the nested-write MAUI-quiet cases scroll by a programmatic foreign scroll (W70.4's shape); the touch drag is the no-jump-under-a-finger oracle, measured on the content (a container's position), not the offset; the wheel's "past half a page" is one event of four notches. | Deterministic drivers: the panel shifts its offset 212 DIPs under unchanged content when a manipulation starts (run `48815434666`), and between separate notches the controller sees a rest short of half a page and aligns it back (run `48818160883`). |
| AB14 | WCP7c | When the controller's jump is still short after the barrier's asks (the panel's estimated end holding it), the scroll viewer is hidden (an owned `Opacity`, as the placement's) and the jump asked again every frame (the panel's measure invalidated first) until it lands on its item, a manipulation starts, or 500 ms pass. The first-frame fixture judges the visible frames and records past a hidden stretch. | "Shrink below" stopped at 388 for 600 through every ask, realizing included, about one run in three (runs `48815434666`, `48818160883`), and its first frame showed the item before. Hidden with only the controller's next projection asking, it was still at 388 at the bound and showed the item before for a second (run `48830952266`); asked every frame, it lands within two frames (run `48834866420`). |
| AB15 | AB5 | An app's animated scroll that stops short of its item (at the panel's estimated end) is asked again from there, twice at most, as the controller asks its own projections again. | 776 for 1200 (run `48818160883`). |
| AB16 | AB5, WCP7e | An app's request made after a publication's turn but before its barrier completes waits for the barrier too, as one made inside the publication does (AB5), and is measured on the laid-out list. | Measured before the list laid the change out, a ref's `ScrollTo(1)` in that window landed on item 0 (runs `48821190708`, `48821210667`); deferred, it lands on item 1, reported once (runs `48824893647` on). |
| AB17 | WCP6.4 | The watchdog's 500 ms bound counts while frames flow: at the bound it expires only once 3 frames have rendered since the placement started, and otherwise checks again 50 ms later. The 30-frame cap is unchanged. **Verification round 2 (`WatchdogClock`):** the bound waits for 10 frames since the last stall (a gap of more than 100 ms between frames), not 3 since the start. **Round 3, Y1:** the bound's check reads the clock: a gap since the last frame is a stall whose frames haven't come yet, so the timer running before the first frame after a stall doesn't expire on the frames before it; rendering stopped while the UI thread is free (10 of the timer's checks with no frame between them, a minimized window) expires. | Round 2: a 670 ms stall at a remount's start, the bound 3 frames after it, one frame of another item (`49004864365`). Round 3: headless `Y1_*` (the timer before the first post-stall frame; rendering stopped), each with its positive control. A 730 ms UI-thread stall at a placement's start fired the timer in the same burst as the delayed layout pass, which then revealed the item before for two frames (gate run `48858780973`). The watchdog fixture's stall case kills the old bound (`48869742378`). |
| AB18 | WCP7c | The scroll viewer is hidden (an owned `Opacity`) from a publication until its barrier completes. The completion normally runs before any frame, so nothing is hidden on screen. | A frame rendered before a barrier that ran 700 ms late showed MAUI's clamp, the declared item's neighbour, for two frames (gate run `48846178239`, "replace all"). |
| WCP-R1 | WCP8 (was R4) | **Closed by AB31 (verification round 1, S1).** Before: a list MAUI rebuilt at runtime (a `Loop` or spacing change, also while `Loop` was already on) was placed again by the port (`PlaceAgain` from `RefreshLayout`), but MAUI's private `LoopableCollectionView.CenterMode` runs only at creation, so a looping list sat about 10 items from its loop range's start and a swipe backwards stopped wrapping there (documented as a limitation in the review round; no reflection into MAUI internals). Now the carousel remounts, and MAUI's creation centres the new list. | W73: in the window after the rebuild, MAUI's containers moved under the offset while the panel re-estimated, and a swipe there bounced or landed on the item before (2 of 4 runs swiped one frame after the change). Recentring was tried twice and dropped (`48893918436`, `48893932312`, `48904960250`). After AB31, `CarouselView_LayoutChange_Windows`: a new view, its list at index 327,679 of 655,360 (the middle), the declared item on every visible frame, nothing reported, a swipe at the first touchable frame forward and back (`48945193548`). |
| AB19 | §5.7 premise (UseReactor) | **Without `UseReactor()` the failure is loud** (PR #35's review, M3): at the first Reactor carousel rendered by MAUI's own handler, an error on the trace listeners naming `UseReactor()` and the handler, and the warning on Reactor's event source, once per process; the carousel has no port (its position is written at mount only). MAUI 11.0.0's `MauiHandlersFactory.GetHandler` resolves a registered handler of a base type (`CarouselView`'s) before an `[ElementHandler]` on the subclass, so the view can't choose its handler through the registry (MAUI's main branch checks a direct attribute first: revisit at the MAUI bump). **After verification round 1 the error is the fallback only:** AB32 gives the carousel Reactor's handler ahead of MAUI's `ToHandler`; the error remains where that can't happen (a handler assigned before the carousel's parent is seen). | `CarouselView_MissingHandler_Windows`: MAUI's handler on Reactor's carousel, no port and one error naming `UseReactor()`; Reactor's handler, a port and none (positive control). |
| AB20 | AB5, AB15 | **An app's scroll ends** (PR #35's review, H1; `AppScrollTarget`): a scroll that changes nothing (the shown item asked for at rest) is over at once (no `ChangeView` would end it); a non-intermediate change off its path (a key, the wheel, UI Automation) is someone else's and ends it without an ask; Reactor's own scroll and `ScrollBridge.SettleBound` end it; a stop on its path short of its target, or at its target offset with another item there, is asked again twice at most, **re-planned from the item shown**; until it is over it is motion in the port's sample. A final the ask's own layout pass raises is the stop being asked about, not a second stop. **After verification round 1 (V1, V3, V5; `AppScrollDriver`, headless through `IAppScrollSurface`):** a request that changes nothing ends at once only with nothing in flight (no projection, no motion, no app scroll, no change issued and not final); in flight it is issued (it retargets), and a `ChangeView` WinUI refuses there is the imminent view's target (its current-or-imminent rule), so the scroll stays on its way. The user's navigation key or wheel during the app's scroll ends it when it happens (round 2: round 1's "a stop short is the scroll's own only at the panel's edge" lost a command whose stop the panel's re-estimate moved off the edge, `49045508679`; UI Automation's scroll raises no event, a residual). **Round 2:** each ask (and a request in flight) is probed each frame while nothing moves and no final came: laid out again, re-planned from the item shown, issued again; a refusal off the current view is the imminent view's (on its way); after 10 motionless frames it is over (round 1's clamp prediction was wrong where the ask did animate, `49017616294`). No timer. **Round 3, Y2:** a probe is issued again only when its re-plan moved past the tolerance or the panel's extent changed (the same `ChangeView` under the same extent does what the first did); after 10 probes it is only watched, still the app's until its final, a cancellation or `SettleBound`, which ends it where it stands (an accepted animation may start later); every re-entrant call into the scroll viewer (the layout pass, a `ChangeView`) is followed by a check that the scroll is still the driver's own (not cleared, replaced or retired inside it), and the port's retirement retires the driver. **Round 3, Y3:** the in-dispatch flag is exception-safe: its opener also posts a clear (ahead of normal work) that resets it after the dispatch, unless a newer one opened, so a dispatch a handler threw out of before the closer doesn't leave it set (round 2's reset in the port's own `ViewChanged` handler, a later subscriber an aborted dispatch never reaches, is withdrawn). **Round 3's gate (`49065932445`):** a stop past its target in the scroll's own direction, its item not there, is asked again (the panel re-anchored its content under the scroll: a `CurrentItem` command landed at 1181.7 for 969.7 with item 3 shown and was lost); a stop against the scroll's direction stays someone else's. **Residual (tracked):** a UI Automation scroll in the same direction during an app's scroll raises no event that tells it from the app's own scroll, so the scroll continues to the app's item (README caveat; §9.3 Q-7). A request made inside a final's dispatch (MAUI's `Scrolled` answer, with app code in it, runs in `ViewChanged` before the port's handler) doesn't take that final for its stop. **Round 2, W7:** Reactor's own jump held short of its target (the panel's estimated end; the controller or the chase asks it again) counts as in flight too. | Before: `ScrollTo(shown)` at rest left its target set, and the next key's rest was asked back to it. The target offset reached with the panel's anchoring having moved the content left the rest on the item before (W75-like, run `48902395071`: reported 1 for 2). Two still frames before an animation started read as a rest on the item it was leaving (`48902409585`: reported 1, 3). `CarouselView_Keyboard_Windows` (an app's `ScrollTo(shown)`, then Right, then a declared change); `CarouselView_MauiQuiet_Windows`; headless `H1_*`. Both asks spent at one stop, the second by the next-frame recheck before the re-ask's animation started, lost an app's `Position` = 4 inside Reactor's 2 (`48920792455`, `OwnCallCommands [direct]`, 1 of 8 runs); timing-dependent on device; after verification round 1 the guard and the re-plan are killed headless (`V3_*`: the `_inAsk` removal, r10's "the ask keeps the old target", a recheck at every next frame, no clamp prediction, an obsolete recheck). |
| AB21 | WCP7c | **The port's barriers have generations** (PR #35's review, H2; `PortBarriers`): only the newest barrier's completion closes the port's window, runs its deferred request and releases its hide; an older completion arriving while a newer barrier is pending is obsolete for the port, as its epoch is for the controller. | `CarouselView_ItemsChange_FirstFrame_Windows`'s "overlapping publications, the older barrier first, a stall between": with any completion closing the window the frames between the two completions show MAUI's clamp; headless `H2_*`. |
| AB22 | WCP13.4 | **Replays are looped**, bounded by `MaxReplays` (3) (PR #35's review, H3): a command the app makes inside a replay (a redirecting handler, Android's and UIKit's fallback dispatch order) is replayed in turn. The rule's text is corrected above. | Headless `WCP13_ACommandMadeInsideTheReplay_IsReplayedInTurn_TheNewestCommandIsTheLastNativeScroll` (3 → 1 → 4: the last native scroll is 4, reported once) and `WCP13_AHandlerRedirectingForever_IsReplayedAtMostMaxReplaysTimes`. Windows never replays (its port withholds the superseded scroll). |
| AB23 | WCP3, WCP2.5 | **A projection rests within the offset's resolution** (`AlignTolerance`, up to 4 DIPs at a looping list's offsets), not within 0.5 DIP, in the port and in `OwnScrollPending`; MAUI's `Scrolled` neutralization ends there, and is bounded by the pending signal's bound (PR #35's review, M1). | Before: a looping projection landing 4 off kept MAUI's answers neutralized, MAUI's `Position` didn't follow a key's move, and an app's later write of the old position was an equal set MAUI dropped. `CarouselView_MauiQuiet_Windows`'s Loop case; headless `M1_AnOwnScrollAtALoopingOffset_LandsWithinTheOffsetsResolution`. The device case projects the pages whose target offset is off the 8-DIP step (one or two, from the start's residue; a start on the step landed exactly in `48919949961`) and checks that premise against the asked offset; with 0.5 DIP the foreign scroll's rest is never reported (`48926135313`). |
| AB24 | AB16 | **A deferred item request waits as its item** (PR #35's review, M2), resolved at the completion **by its key** (verification round 1, V4: MAUI's items are re-boxed when an item's content changes) and dropped if the item is gone; an index request as its index, **its kind kept** (verification round 2, W2: it had been turned into the item at its index when asked). | Round 2: `ItemsChange_FirstFrame`'s index request then an insert before it lands on the index; an item request whose content then changes under its key (re-boxed) lands on the item. `CarouselView_ItemsChange_FirstFrame_Windows`'s "an item request in the window, then an insert before it": lands on its item, reported at its new index. |
| AB25 | WCP1 | **`Measure()` picks through `CarouselPaging.Nearest`** (PR #35's review, M6), the tested helper (ties: the first in the panel's order). | — |
| AB26 | WCP6.5 | **A list loaded again is placed again** (PR #35's review, M12): WinUI's list loads again at offset 0 after it leaves the tree (the declared item lost, and its rest at 0 read as input), so the port hides it at the reload, samples nothing until its first frame, and places it again, isolated, only if the offset moved (a MAUI re-parent may keep it). **Verification round 1, V2:** an app's request made while the list is out of the tree, deciding its reload or being placed again waits (as a barrier's does) and runs once the list is shown; one on its way when the list is placed again is kept the same way. **Round 2, W4:** an `Unloaded` raised while the list is loaded (a re-parent can raise the new parent's `Loaded` first) isn't an unload. | `CarouselView_Reload_Windows`: before, the reload showed p0 and reported 0 (`48904960250`); placed again, every visible frame is the declared item and nothing is reported. A real handler replacement (the old port retired, a new one placed) is the same fixture's second case. |
| AB27 | Gate premise 4 | **Implemented as a suite-end fixture** (PR #35's review, M5): `CarouselView_OwnershipPremise_Windows`, the last of the Windows carousel fixtures, reads the process's counts over every Reactor carousel the run mounted: MAUI-owned `CurrentItem` mappings skipped (more than 0: the positive control) and run (0). App-owned mappings are never skipped by construction (`MauiWriteOwners.Begin`). | The fixture; it needs the carousel fixtures before it (alone, its positive control fails). |
| AB28 | WCP1 (test) | **`ShownGeometry`'s oracle reads the item container nearest the centre and its text** (W74), not the text block nearest it. | W74: at a looping list's 8-DIP offsets a left-aligned label sat 145 DIPs left of its container's centre, so the next item's label was nearer the centre in 10 of 50 steps while the containers (and the screen) showed the declared item. The two earlier misses were this. |
| AB29 | Tests | The watchdog fixture runs on one registry: the placement is the port's, independent of the cell renderer (PR #35's review, L9). The device mutant "restore by `ClearValue`" is N/A: the scroll viewer's root is never written. W75 repeated the nested `CurrentItem` command 20 times on both registries: 0 lost; the gate run's one loss (`48846178239`) didn't recur, and the case keeps its trace. | W75 (`48897863036`). |
| AB31 | WCP8, WCP-R1 | **A `Loop` or spacing change, or a peek change on a looping carousel, remounts it on Windows** (verification round 1, S1; round 2, W1: MAUI's peek mapping rebuilds a looping list without centring it; `CarouselViewHandler.CanUpdate`): MAUI's Windows carousel applies `Loop` and the spacing only at creation (W73 plain: it ignores a later change), and only its creation centres a looping list. The new view is hidden until it is placed at the declared item (WCP6), nothing is reported, and the old view's port retires. Costs (README): item component state reset, focus inside lost, one-off changes made through the ref and handlers attached outside the declaration gone (the declaration, `.Set(...)` included, is applied to the new view: round 3, Y6), a remount at each spacing breakpoint. **Deviation from spec 904 rule 3** (published at rest): the remount is at the render, so a gesture in progress on the carousel ends; a peek or items change is still a transaction at rest. | `CarouselView_LayoutChange_Windows` (`48945193548`): Loop on, a new view in the middle of its loop range, every visible frame the declared item, nothing reported, swipes forward and back at once; spacing 10, a new view with MAUI's container padding. |
| AB32 | AB19 | **The carousel's Windows handler without `UseReactor()`** (verification round 1, S2; `CarouselHandlerBinding`): MAUI 11.0.0's `ToHandler` keeps a handler a view already has when its `MauiContext` is the one it is called with, and creates a child's handler inside its parent's. When the carousel's parent gets its handler (a Controls parent's `HandlerChanging`; a direct layout's `HandlerChanged`, through its bridge), or already has one when the carousel is added, the carousel gets `ReactorCarouselViewHandler` with that context first, only where MAUI's registrations resolve another handler. **Round 2, W3:** a handler the binding gave, for another context than the parent's new one (the carousel moved to another window), is given again for the new context (MAUI's `ToHandler` would drop it for its stock handler); a handler the app or MAUI's registration gave is left alone. | `CarouselView_WithoutUseReactor_Windows`: a Reactor tree in a `ReactorView` whose context resolves handlers as an app without `UseReactor()` does; with the binding, Reactor's handler, placed at the declared item, a declared change projected; off (the positive control), MAUI's handler and no port. |
| AB33 | Spec 904 §5.4 rule 8 (shared) | **An app's command is input wherever it rests** (verification round 1, V1(a)): the controller forgets its last verified rest at an app's `ScrollTo`, so a command back to that item made during a projection (the item still shown) is reported, not projected over; a rest on the declared item still reports nothing. **Round 2, W5:** with a transaction waiting (the shown index and the declaration in different item lists) the declared item is told by key, so a command to the item already shown isn't reported; before, any move was. | Headless `V1_ARefCommandBackToTheLastRest_DuringAProjection_IsReported` (fails without it: nothing reported, the projection re-issued); device `CarouselView_AppScrollInFlight_Windows` (a). All platforms. |
| AB34 | Tests (verification round 3, Y4, Y5) | **Y4:** `LayoutChange`'s loop swipe is made again (twice at most) only when the scroll viewer carried the content under half the pitch (the viewport less both peeks: round 4, Z2) plus twice the offset's resolution (167 DIPs at the looping offsets, where offsets are 8 DIPs apart: AB2; gate `49072598957` carried 160 with the item 152 off, either item the nearest within that resolution), a witness of the input's delivery independent of the item shown; a swipe carried past that which aligned back fails. The run's swipes and retries are reported by `CarouselView_OwnershipPremise_Windows`. **Y5 (a tracked residual, waived):** `ItemsChange_FirstFrame` "shrink below the position", whose stalled jump's chase stopped after one ask twice in the gates (`49038760140`, `48950103722`), didn't recur in 100 repetitions with the trace on (`CarouselView_ShrinkBelow_Stress_Windows`, 50 per registry, on demand). If it recurs, what a user sees: the hide's bound releases the list at 500 ms showing the neighbouring item, and the controller projects the declared item at its next rest (a transient neighbouring item); the chase logs why it ends or waits each frame. | W76 (plain MAUI's swipes also carry under half a page, 2–3 of 20). The y4 device mutant (a looping carousel's first swipe taken back) is the witness's (result in the report). Stress run `49063777745`: 100 of 100. |
| AB35 | WCP6.5, AB26 (shared: `CarouselPositionController.PlacedAgain`) | **A list placed again tells the controller its next rest is the placement's** (verification round 3's gate): projected to the declaration, never reported, as a new port's first rest is. Called only by the Windows port's re-placement (a reload, a rebuild); the Apple and Android ports never call it. | Gate `49065940297` (`Reload [controls]`): a list loaded again was placed again, its three jumps didn't converge (the panel re-estimating after the reload), the watchdog revealed item 2 for the declared 3, and the controller, at rest on 3 before, took 2 for a move and reported it. `Reload`'s forced case (each jump a page off: the re-placement expires) lands the declared item, nothing reported; device mutant ab35 (the call removed); headless `AB35_*` (without it, reported: positive control). |
| AB36 | WCP6.2–6.3 | **A placement jump the panel's estimated end stopped short is refunded** (verification round 3's gates): it doesn't count as one of the three corrective jumps, at most 6 times (`CarouselPlacement.Refund`; the watchdog still bounds the placement), and the panel is measured again (its items panel's measure and the scroll info invalidated) so its estimate can grow toward the target. | A list loaded again re-estimates for several passes: every reload's placement jumped past the estimated end (50 of 50), 48 of 50 used 2 of the 3 corrective jumps, 2 used all 3 and 1 failed (`CarouselView_Reload_Stress_Windows`, `49074192266`; the gates' `49065940297`, `49072566927`). With refunds 50 of 50 pass, 6 of them needing 5 jumps (4 refunded) (`49074474925`). Headless `AB36_*` (without refunds the placement waits after 3: positive control); mutants: no refund, unbounded refunds. |
| AB37 | AB26, AB35, V2 (shared: `CarouselPositionController.HeldCommandRuns`) | **A held app command states its provenance when it runs** (verification round 4, Z1): the port's deferred command (made while the list was out of the tree, being placed again, or behind a barrier) tells the controller it is input as it is issued, since `PlacedAgain` cleared the input and a jump raises no moving frame to show it again. | Headless `Z1_AHeldCommandRunAfterAPlacementAgain_IsReported_EvenAsAJump` (not stated: projected over, nothing reported, the positive control); mutants: the call does nothing, states no input. Device: `Reload`'s held command also as a jump (placed again first: positive control), device mutant z1 (the port's call removed). |
| AB30 | Gate 3 (test) | **`RestDetection` allows nothing laid out at a far animation's first frames** (at most 2, on Windows only; 0 elsewhere; the count is in the fixture's note), never once the port has shown the way. A null sample is "nothing laid out", which the controller keeps looking past (`IdleFrameLimit`); WinUI re-realizes the panel at a far animated `ChangeView`'s first frame. | `48926147557`: one leading null frame (the fixture's `!` dereference crashed on it before the review round). |
| AB38 | WCP2 (the port's lifetime) | **The view holds no reference to its port** (flake-hunter's diagnostic census: 62 of 66 disposed ports and their native lists alive; PR #45): the handler's `ScrolledOpen` reads whether MAUI's answer is neutralized through the controller (`Controller.Port` is a `WinUICarouselPort { Neutralizing: true }`), which lets go of the port with the handler. As first built, the port set a `Func<bool>` on the view's owners (`MauiWriteOwners.Neutralizing`) that captured it, and `Dispose` never reset it: that back-reference kept every unmounted carousel alive, port, view and native list, with no managed root (held from the native side, through the XAML tree, which the collector can't see into). The first fix reset it at `Dispose`; PR #45's review (L7) removed it. | `CarouselView_Unmounted_IsCollected_Windows` (6 mounts and unmounts, a forced full collection, plain MAUI's carousel as the control): 6/6 alive before (run `53236253207`), 0/6 after (runs `53239977921`, `53239987466`); device mutant "no reset" 6/6 (run `53240514074`). After L7 (no back-reference at all): 0/6 (run `53278417696`, and the gate's three runs), and the mutant "the port keeps a view back-reference" 6/6 (run `53278409097`). A seam bisection (runs `53236352699`, `53238547559`) collected only with the delegate never set or no port at all. The flake-fixes-3 suite's leak census: 58 of 445 fixture contexts alive at the end, 45 of them carousel fixtures, 490,625 GC handles and a 52 MB heap (run `53240024070`), against 13, none a carousel, 191,080 and 22 MB with the fix (run `53240032918`). |
| AB13 | W67 | Its teardown crash (`0xC000027B`) was the fixture's own `LayoutUpdated` handler outliving the case and throwing; guarded, it reran with no crash (run `48778870113`). Not the carousel's. | — |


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

**As built: option 2 works** (`66dd13bae`). With the accessibility domain written and its notification posted, the
Mac Catalyst job's animation fixtures run (`47900702881`: 329 passed, 54 skipped, 0 failed; `Animate_Channels` and
`Transition_EnterExit` ran, the only motion skips are `Animation_ReducedMotion`'s, which need a host toggle the Mac
doesn't have); option 1 isn't needed. Either way the job logs the effective value and the number of fixtures that
skipped for it. **Windows had the same
problem and has its fix** (E10): the hosted image turns animation effects off, which MAUI's ticker reads as reduced
motion, and `maui-windows.yml` turns them on with `SPI_SETCLIENTAREAANIMATION` before the run, which works because
WinUI reads the setting live (W1.6, W12).

## 7. Tests, gates and performance

### 7.1 Tests, with the mutant each must catch

**Headless** (`tests/Reactor.Maui.Tests`, through ports; every zero or no-match oracle with a positive control):

| Test | Oracle | Mutants |
|---|---|---|
| WD1 queue on Windows | a port reporting a foreign open dialog holds the queue; its closing resumes it at the next frame check; the queue's own dialog holds (positive control) | Apple's "own only" rule on Windows; resume on a timer |
| WD3 busy presentation | a port whose presentation throws the busy `COMException` once: the request stays at the head, unanswered, its dialog object discarded; the next check with the port reporting the foreign dialog holds it; released only when a check sees none **and** the presentation succeeds; another exception propagates; positive control: a presentation that succeeds answers at once | release without rechecking occupancy; treat the throw as shown; swallow every exception |
| WMB6–WMB7 guards | through an `InteractionPort` override on Windows' rules: a covered page's token, an inactive window's token, a destroyed window's token run nothing; zero or two active windows run nothing with one warning; positive control: the active current page's token runs once | the base `true`; foreground HWND instead of activation state |
| WSB1 finishes | the bridge with `FinishesAccumulate = false`: two overlapping requests and one finish resolve the second by the finish (not the settle bound), the first `false`; with `true` the same sequence waits for the bound (positive control that the knob matters) | `true` on Windows |
| WE4 input before render | a fake Windows entry port whose native text differs from the last reconciled text at a declared write: `onChanged` once with the native text before the write, nothing for its later event; positive control: equal texts write without a report | write without the check; report twice |
| WT1–WT3 portal | one live title bar per window by identity; a second mount ignored with one diagnostic; unmount clears only its own instance (a newer one survives); a move between windows clears the first | clear unconditionally; last mount wins silently; clear by type |
| WT2 regions (a region port: recorded writes, synchronous `RegionsChanged` for every writer, layouts with no region change) | revision 4: foreign write → slot removal → whole removal with no writes between (foreign rect kept, no baseline write); slot removal → an outside rewrite reintroducing the stale rect (one repair write, stale absent, foreign kept; none after retirement); a foreign rect inside the bar then an immediate slot removal, and separately an immediate whole removal: the foreign rect preserved, no baseline write; A → B → none with A's cleanup delayed and distinct rects: A's cleanup writes nothing, B's rects removed exactly, the original baseline only with no outside write after Reactor's last; a foreign write, an unrelated layout, slot removal, whole removal: foreign rects untouched, no baseline write; positive controls: the stale rect removed exactly, the baseline restored over a known set | containment attribution; restore over an unknown write; a subtraction making the set restorable; no repair trigger; recursion not suppressed; a repair after retirement; the baseline per bar; a retired owner writing; layout sampling; subtraction by containment |
| WW1–WW3, WW7 | declared → written once; undeclared → cleared (not written as a default); a platform change reported, not re-asserted; equal render writes nothing (positive control: a changed title writes) | write defaults; re-assert on render; write every render |
| WM3–WM5 | close unmounts once; a token, a dialog and a title-bar slot of a destroyed window run nothing; two windows' tokens never cross | unmount twice; key by index |
| WMB2 | a disabled record's item has `IsEnabled = false` (positive control: an enabled one true) | the Apple-only `Disabled` |
| WAN1 | the three diagnostics on a MAUI-shaped component; none on the clean one | (the analyzer's own tests) |

**Device** (`run.ps1`; both registries where a registry matters; WI1's drivers, the driver named in each check; no
assertion retries):

| Fixture | Oracle | Mutants |
|---|---|---|
| `Dialogs_AForeignDialog_HoldsTheQueue_Windows` | a foreign `ContentDialog` open, a Reactor alert requested: no second dialog while the first is open, the alert shown once after it closes, the process alive, both answers delivered | WD1's mutant (crash) |
| `Dialogs_ForeignShownInTheSameTurn_Windows` (WD5) | `foreign.ShowAsync()` and Reactor's alert in one turn: ≥ 5 counted checks with one dialog open and the request unanswered, one busy exception at most; then shown once, answered, process alive; variants: earlier turn, a prompt, foreign hidden in the same turn | WD3's mutants |
| `Dialogs_Parity_Windows` (WD6) | Reactor's and MAUI's alert compared field by field | a missing field (theme, flow direction) |
| `MenuBar_RetainedTokens_Windows` (WMB6–7) | W17's sequence as assertions, both registries | the guards' mutants |
| `TitleBar_Regions_Windows` (WT2) | Reactor's own writes, logged by a test seam: the positive controls (the removed slot's stale rect gone and the rest kept; Reactor's computed rect equals MAUI's written one); a foreign rect inside the bar then an immediate slot or whole removal (Reactor's write keeps it; no baseline write); A → B → none with A's cleanup delayed (A writes nothing, B's rects subtracted); a foreign write, an unrelated layout, slot removal, whole removal (no Reactor write removes a foreign rect; no baseline write); the captured handler disconnected | WT2's mutants |
| `Entry_InputBeforeRender_Windows` (WE4) | the typed text reported once and answered, both drivers, both registries | WE4's mutant fails the **programmatic** driver's half (the input written in the declared write's turn); the real-key half (PR #29 M8) can't reach that turn (SendInput is processed after it), so it shows real keys are reported and answered, not WE4's rule (PR #29 R7) |
| `CollectionView_DeclaredSelection_LateEcho_Windows` (WSel1–WSel2) | W23.1–W23.8 as assertions, both registries: declared changes report nothing; a native selection reports once; a native selection before a pending declared write is reported once and answered | the scope-only echo match; WSel2's mutant |
| `CarouselView_Fallback_NoPort` (WCar) | the fallback's declared, MAUI and refused changes | the echo scope off; no restore |
| `Shapes_UpdateInPlace` (Windows pixels) | as on the other platforms, with a Windows snapshot | WP1's mutant |
| `ProgressColor_Clears_Windows` | after the clear: no local value, the foreground a fresh bar's in both themes; a bar Reactor never colored untouched; a newer owner's color kept (positive control: the declared color read back) | WPB1's mutants |
| `Window_Spec_Windows` | each declared property read back on `AppWindow`; an undeclared minimum frees a resize; a platform resize reported once and not undone | WW2, WW3 mutants |
| `TitleBar_Portal_Windows` | the bar in `Window.TitleBar`, its texts, passthrough rects include the trailing button; removal restores W4.0's state | WT2, WT5 mutants |
| `Windows_Second_ReactorWindow` | the second window renders, its effects run and clean up exactly once at close, the first window untouched | WM3, WM4 mutants |
| `MenuBar_Windows` | in a navigation stack: Reactor's menus as WinUI's `MenuBar`; UIA invoke runs the captured record; a retired build's item runs nothing; a disabled item doesn't invoke; an accelerator key (`SendInput`) fires once; on a bare page: one diagnostic | WMB1b, WMB2, WMB4 mutants |
| `TabOrder_Windows` | native `TabIndex`/`IsTabStop` on each endpoint; traversal through `FocusManager.TryMoveFocus` and a real Tab (`SendInput`) follows the declared order; removal restores WinUI's defaults | WK1–WK3 mutants |
| `ContextMenu_Windows` | the native `ContextFlyout` is Reactor's `MenuFlyout`; opened (`ShowAt`, and a real right-click by `SendInput`), its items are the live records; a UIA invoke runs the captured record; a retired declaration's item runs nothing; removal restores per WCX2 (no prior: `ReadLocalValue` unset and the default instance; a custom prior: that object; a handler replacement: the old native restored, the new untouched; a newer owner: left) | WCX1–WCX2 mutants |
| `Entry_ControlledValue` (Windows) | as on the other platforms, typed by `SendInput` and by `TextBox.Text` | WE3's mutant |
| the 4e-1 interaction fixtures with `SendInput` | pointer, pan (velocity and delta per R2), drag and drop | 4e-1's mutants |

### 7.2 Gate premises

1. **Compilation:** `maui-windows.yml`'s `build` green (WC2: Release, 0 warnings; headless tests on Windows).
2. **The baseline:** the full default suite on `windows-latest` **in gate mode** (WR2: exit, marker and cardinality
   agree; `crashes and hangs 0`; animations and the input desktop effective in the app's session); every failure of
   §3.2 closed as fixed (R), designed (M), given a Windows premise (T, the reason naming Windows) or fixed in the
   instrument (I, each family's positive control seen working first); the skip inventory with **no pending-4g-1
   entry** and every deferred port named with its sub-phase and its fallback fixture (WR5, WR6); **both registries**.
3. **Apple and Android unchanged:** the existing jobs green; the runner's new variables inert there.
4. **Dialogs:** WD1's and WD5's device fixtures with their mutants failing (WD1's crashes; WD3's re-presents without
   the check or answers without a dialog), WD6's parity.
5. **Analyzers:** WAN1's test; the device tests built with the analyzer and warning-clean.
6. **Hot reload:** WH1 on the CI runner (its session is active); the IDE path PENDING-MANUAL. *Waived in 4g-1 by Q-4:*
   the runner's `dotnet watch` applies no edit, so WH1 is PENDING-MANUAL as a whole and the headless hot-reload tests
   are the automated evidence (§7.4).
7. **4g-2:** every §7.1 fixture with its mutant failing (as run: §5.6 and the report's mutant tables, which say which
   ran on a device and which headless only); the manual rows are PENDING-MANUAL, as a checklist:
   - [ ] a real mouse drag of a window's frame (the user's resize and move; CI drives them through `AppWindow`);
   - [ ] the title bar's drag region dragged by hand (WT5's drag half);
   - [ ] a pinch on a Windows touch screen (CI injects touch through `InputInjector`);
   - [ ] WH1, hot reload with real edits (Q-4).
8. **WinUI unchanged** except `Gestures.cs`'s doc comment; the API index byte-identical.

### 7.3 Performance on Windows (rewritten in revision 1)

There is no Windows MAUI baseline yet. The plan creates one and gates against it, with every source of noise or drift
named and controlled:

- **PF1. Two pinned product revisions, one harness.** Arm A is the 4g baseline (4e-2's head with WC1, `49cd9c11`'s
  product tree); arm B is the PR's head. Both are built from a worktree at their own commit **with the same measurement
  overlay applied on top**: the benchmark project, its Windows frame sampler (`CompositionTarget.Rendering`), its
  `run.ps1` and the Release build fixes it needs (C2a) are taken from one harness commit and copied over both trees
  before building, so the arms differ only in product code. The overlay's commit and both product OIDs are printed in
  the result; an arm whose product OID doesn't match the request fails the run.
- **PF2. Interleaved Release arms on one runner.** Both arms are built in Release once, then run on the same
  `windows-latest` machine in one job, interleaved in the paired harness's rotated quadruplets (the baseline A as B and
  B2, the PR as C, the injected PR as X; at least 9 quadruplets, PF4), each run a fresh process with the same mode (mount/update stress, `anim`, the look benches, the menu-bar replacement
  bench). The job logs the session state, DPI, animation setting and CPU model with the results; pairs from different
  machines are never combined.
- **PF3. Validity is per metric** (revision 2: zero is often a real value). A sample is rejected only when it is
  **impossible** for its metric, never because it is zero where zero is legitimate. Each metric the Windows run reads
  (the benchmark's existing JSON lines) has a declared kind:

  | Metric (benchmark field) | Kind | Legitimate values | Impossible → the sample is rejected | Tolerance form |
  |---|---|---|---|---|
  | render, layout, reconcile times (ms; renderers, look, flow benches) | duration of real work | finite, **> 0** (a 1,000-row mount or update can't take zero ticks) | negative, `NaN`, ±∞, 0 | relative |
  | allocated bytes per scenario or render (`alloc`, `allocDelta`, `allocatedKb`) | count | finite, **≥ 0**; **0 is legitimate** (an equal render allocates nothing) | negative, `NaN`, ±∞ | **absolute** (bytes) whenever the A/A baseline's median is 0 or below the absolute floor, relative otherwise |
  | `equalBytes` (the menu-bar equal render) | count | ≥ 0, normally 0 | negative, `NaN` | **absolute**, its own existing rule: `equalBytes − floor ≤ 0` |
  | `longFrames` (fling, anim) | count | integer ≥ 0; **0 is legitimate** (a smooth fling) | negative, non-integer, `NaN` | **absolute** (frames) |
  | `frames` with `nominalMs` (the frame sampler) | count over a duration | integer ≥ 0 | negative, `NaN`, or **0 frames over a non-zero duration** (the sampler saw nothing while time passed: its positive control failed) | not gated (validity only) |
  | `maxFrameMs`, `maxFrameNoGcMs` | duration | finite, ≥ 0, and **> 0 when `frames` > 0** | negative, `NaN`, 0 with frames counted | relative (absolute floor 1 ms) |
  | `gcFrameMs` | list of durations | possibly empty | a negative or `NaN` entry | reported |
  | title-bar portal writes per render | count | integer ≥ 0, normally 0 for an equal render | negative | **exact** (any increase fails) |
  | second window open-to-first-render (ms) | duration | finite, > 0 | negative, `NaN`, 0 | reported, not gated |

  A rejected sample discards its pair, which is repeated (at most twice, each discard logged with the metric, the value
  and the rule); a bench that can't produce a valid pair is a failed run, never a skipped one.
- **PF4. The gate comes from an A/A run, in each metric's form.** The Windows run reuses the repo's paired harness
  (`tests/Reactor.Maui.Benchmark/paired.py`, spec 905 §2.14: rotated quadruplets of the baseline B, the candidate C, the
  baseline again B2 and the injected candidate X) through a Windows launcher. For a **relative** metric the noise is
  `s = median |B2/B − 1|` and the tolerance `T = max(3%, 2s)`, as on the other platforms. For an **absolute** metric
  the noise is `s_abs = median |B2 − B|` in the metric's unit and `T_abs = max(floor, 2·s_abs)`, where the floor is the
  metric's resolution (allocations: 0 bytes for the equal-render contracts, which must stay allocation-free, and the
  A/A run's largest observed |B2 − B| otherwise; `longFrames`: 1 frame); a ratio is never formed against a zero
  baseline. The tolerance is checked to be able to fail, per form: the time injection (a calibrated spin per
  projection, the harness's `--inject-ns`) must exceed `T` on the relative metrics it reaches; the allocation injection
  (`--inject-bytes`) must exceed `T_abs` on the zero-baseline allocation metrics and `T` on the others; a frame-time
  injection in the anim bench (a spin of 2× the long-frame threshold in one frame callback of every k) must raise
  `longFrames` by more than `T_abs`. A metric a given injection can't reach is listed as unproven power, never counted
  as shown (the harness's existing rule).
- **PF5. Verdicts.** C regresses a metric when its effect exceeds that metric's tolerance and the injection reaching it
  was detected; it passes when within tolerance and the injection was detected; anything else (an A/A spread the run
  can't resolve, a missed injection, too few valid pairs) is **inconclusive**, which is never green: the comparison is
  rerun, and a second inconclusive result moves to a quieter machine (a Dev Box with an active session, once one is
  available) before anything is claimed.
- **PF6. Feature paths:** menu-bar replacement on Windows (spec 906 §7.7's shape and comparator, plain MAUI built by
  hand), the title-bar portal's write count per render (a count, gated exactly), a second window's open-to-first-render
  time (reported, not gated).

### 7.4 As built (4g-1)

- **The paired renderers gate passes** (PF1–PF5): candidate `506bbdcba` (the final product code) against `49cd9c11`, 9
  rotated quadruplets on one `windows-latest` runner (run `47972328912`): every metric within tolerance, B against B2
  within tolerance, the injected candidate adequately failing on every reachable metric; layout and UpdateOne are
  unproven power (listed). The earlier candidate `08a45feef` passed too (`47938664057`).
- **PF2's anim and look modes** (two runs each, rule 1): spec 905's premise 8 rows (the unanimated cell's rebind, the
  fling's longest frame, a rebind's p95) and premise 6's controls/UpdateAll render **miss on both arms** on the hosted
  VM (`47999440677` candidate, `48019928937` baseline); interleaved on one runner (`48043717846`) the candidate's rebind
  ratio is at or below the baseline's. Not a 4g regression. **Decided:** recorded as pre-existing, following 4d-1's
  precedent for Android's slow mode, with no Windows-specific allowances; the cell-rebind cost goes to phase 9's audit.
- **PF6's menu-bar replacement passes on Windows** (run `48059566628` at `ec7da46d0`, two runs combined under rule 1):
  Reactor 1.07 / 1.04 ms and 816,072 B against the hand-built MAUI comparator's 0.94 / 0.91 ms and 737,192 B (bounds
  1.67 / 1.64 ms and 921,490 B); an equal render allocates 40 B, the counter's floor. The keyboard-order row is
  reported only (writes 0 of a bound of 200: Windows' Tab order is WK's, 4g-2). The first dispatch (`48056807373`)
  measured the same replacement figures (0.85 / 0.84 ms against 0.73 ms) but its order leg serialized an empty median
  as infinity; the bench now writes null for it. The title-bar portal and the second window are 4g-2's, measured there.
- **Gate premise 6 (WH1 on CI) is waived by Q-4** (decided): WH1 is PENDING-MANUAL.

#### 7.4.1 PR #29 review (2 high, 17 medium, 22 low at `c2adcaf28`)

Every finding is fixed or deferred with a reason. A product fix has a test that fails without it, mutation-checked
(the mutant is named); a test-only or CI fix is checked by the run that exercises it.

| Finding | Fix | Commit | Test (fails without the fix) | Mutant killed |
|---|---|---|---|---|
| H1 B112 silent pass | `Gate_RadioButton_NestedWrite_IsDelayed` skips with B112's reason on Windows; inventoried not-applicable | `6d7e0a3e7` | the gate refuses an uninventoried skip (WR2) | — (test-only) |
| H2 SYSTEM-mode runner | the user writes only to its drop folder; SYSTEM copies it into its own output; only the launched app is stopped (path, session, start time) | `6d7e0a3e7` | `run.ps1` parse; CI runs the non-SYSTEM path | — (Dev Box path) |
| M1 lift over a later hide | `SubtreeHide<TNode>` (Claim; Lift to a still-excluded ancestor), used by the Windows inclusion port | `0c6a857f8` | `SubtreeHideTests` (6) | Claim no-op; no transfer |
| M2 `_themeAtLoad` leak | one cancellable wait per node, replaced or cancelled, cancelled at unmount | `0c6a857f8` | `ThemeAtLoadTests` | no cancel at unmount |
| M3 TornDown control | the positive control fails off Windows, skips (inventoried) on Windows | `6d7e0a3e7` | device suites | — |
| M4 AbsoluteLayout n/a | only B300's crashing C5 and R1 cases excluded on Windows, counted in a note | `6d7e0a3e7` | Windows gate | — |
| M5 font image | the fallback is Windows-only (NOT-CHECKED note); a missing image fails elsewhere | `6d7e0a3e7` | device suites | — |
| M6 WTh1 vacuous | `detached` checked first on Windows | `6d7e0a3e7` | Windows gate | — |
| M7 clip differential | none before, a `CompositionGeometricClip` when set, none after clear | `6d7e0a3e7` | Windows gate | — |
| M8 one entry driver | a real-key (SendInput) variant of the in-flight entry on Windows; the programmatic driver kept for the same-turn case, with the reason | `6d7e0a3e7` | Windows gate | — |
| M9 WIB1 untested | `ItemBoxTests`; `Items_ContainerNames_Windows [controls/direct]` against plain MAUI's names | `6d7e0a3e7`, `5562432e7` (MAUI 11's `ItemContainer`) | headless + Windows gate | no `ItemBox.ToString` |
| M10 echo records | **deferred to phase 9's echo audit** (reason in spec 908 §7.4) | — | — | — |
| M11 Windows TFM not packed | a Windows pack step asserting the `net11.0-windows10.0.19041.0` assets (NuGet's folder `lib/net11.0-windows10.0.19041`) and `lib/net11.0`; merging the macOS and Windows packs and a Windows consumer leg are phase 9 | `86dbb9823`, `dd176b7be`, `50660a3ee`, `5e3a85b81` | the pack step | — |
| M12 CHANGELOG | Added (MAUI on Windows), Changed (WDM1, WIB1), Fixed | `1c268d95d` | — | — |
| M13 spec 902 rows | rows 18, 101, 121, 138–140 and plan item 7 updated | `1c268d95d` | — | — |
| M14 README | reduced motion includes Windows' animation effects (W36); Windows removed from the unsupported animation list; accessibility covers Windows; the RTL locale's Windows exception (W46) | `1c268d95d` | — | — |
| M15 swipe content items | a content item is a text `SwipeItem` where the platform shows none, reported once; README: Open via a ref, pointer/pan/pinch/drag unverified, `PanGesture.Velocity` 0 until 4g-2 | `97f58eb70`, `3c4473492` (the WinUI target, not the host OS) | `SwipeViewTests` | always `SwipeItemView` |
| M16 `locale-pass` | removed from the accepted classes, the TSV header, `run.ps1` and the fixture message | `6d7e0a3e7` | `RunGate.Tests.ps1` | locale-pass accepted |
| M17 manual transaction | `EnterTransaction`/`ExitTransaction` around the load's patch | `0c6a857f8` | `ThemeAtLoadTests` | manual depth without the drain |
| L1 `FallbackSettled` | reset on unload and handler change | `97f58eb70` | `CarouselFallbackLoadTests` | no unsettle |
| L2 requeue on terminal | cancelled outside the lock | `97f58eb70` | `DialogTests.WD3_ABusyPresentation_OnAQueueThatTurnedTerminal_…` | requeue drops |
| L3 WN2 timeout | the timed-out wait ends | `97f58eb70` | `NavigationHostTests.AnUnloadWaitThatTimedOut_…` | the wait kept |
| L4 radio minimum | Reactor's 0 tracked as its own, withdrawn when the indicator returns, never an app's value | `97f58eb70`, `3c4473492` | `AuditCoverageTests.RadioContentOnly_ZeroMinimum_…` | in-place update without the clear (today `CanUpdate` remounts) |
| L5 install gate | the lock gate; ownership shared across Android and Windows | `97f58eb70`, `e17899aef` | `ProgressColorClearTests` | flag before install |
| L6 two walkers | one `SubtreeHide` (M1) | `0c6a857f8` | `SubtreeHideTests` | — |
| L7 SPI block twice | `tests/Reactor.Maui.DeviceTests/AnimationEffects.ps1` used by both jobs | `86dbb9823` | CI | — |
| L8 hot reload on PRs | dispatch-only | `86dbb9823` | — | — |
| L9 `NuGetAudit=false` | `WarningsNotAsErrors=NU1900`, as `ci.yml` | `86dbb9823` | CI | — |
| L10 branch trigger | kept; recorded: **remove before merging into main** | `1c268d95d` | — | — |
| L11 SendInput foreground | keys and buttons only with the app's window in front, pointer input only with the test window confirmed in front; else a skip the gate refuses | `6d7e0a3e7` | Windows gate | — |
| L12 SPI not restored | the setting the run found is restored at its end (and by W36's fixture) | `6d7e0a3e7` | — | — |
| L13 loosened thresholds | `changes ≥ 3` and the 2 s end read on Windows only; 5 and none elsewhere. Also: `Transition_EnterExit`'s mid-way count got its positive control (a UI-thread stall as long as the tween; then the start frame is the evidence), after one Windows stall | `6d7e0a3e7`, `172065493` | device suites | — |
| L14 font warnings | the count off Windows; a multiset on Windows | `6d7e0a3e7` | device suites | — |
| L15 device reruns | the four local devices at the final head | r3 at the final head | — | — |
| L16 foreground | the gate refuses a background window | `6d7e0a3e7` | `RunGate.Tests.ps1` | foreground not enforced |
| L17 WSB1 test | headless, with the per-request model as control | `97f58eb70` | `ScrollBridgeProtocolTests.OverlappingRequests_…` | `Expect` ignores the platform |
| L18 TwoStacks | deferred to 4g-2, not inapplicable | `6d7e0a3e7` | — | — |
| L19 WS1 epoch | tested | `97f58eb70` | `ShellTests.RefusedSwitch_OnWindows_ALaterTapsArrival_…` | no epoch check |
| L20 `PanGesture.Delta` | precise on WinUI and MAUI; the gestures topic updated, checked by the Windows docs compile | `a43917b10` | docs compile | — |
| L21 suppressions | the comment names all five; `REACTOR_DIALOG_001` added to phase 9's MAUI analyzer audit | `6d7e0a3e7` | — | — |
| L22 wording | README TitleBar one line; "to be filed (pending approval)"; §9.3 heading; premise 6 waived by Q-4; the gate runs cited by ID | `1c268d95d` | — | — |

**Verification round 1** (at `122b2694a`: Claude approved; gpt-6.1-sol's remaining items), each fixed:

| Item | Fix | Commit | Test (fails without the fix) | Mutant killed |
|---|---|---|---|---|
| R1 SYSTEM-mode outputs (H2's rest; restructured in verification round 2) | **SYSTEM touches no user-writable path**: it only registers and starts a scheduled task under the logged-on user (Limited) that runs the whole runner and writes the report to `$out`; SYSTEM waits on the Task Scheduler, takes the verdict from `LastTaskResult`, on a timeout stops the task and ends the process tree whose root the Task Scheduler names (`IRunningTask.EnginePID`; each process in the user's session and started after the launch), never a PID from a file, and only reads the report. The ProgramData private folder and the drop folders are gone | `d2b7458e3`, `17bb56d30` (round 1, superseded), `bfd343a99` | `RunGate.Tests.ps1`: a static check over `Invoke-SystemMode`'s AST (only the Task Scheduler, process lookups, the timeout's stop and reads; no redirection, no file-writing call, `New-Object` only for the Task Scheduler) with a planted-write positive control (5 of 5 caught); SYSTEM's dispatch before the runner's first write; `-SystemDryRun`'s step list | a `Set-Content` planted in `Invoke-SystemMode` |
| R2 the load wait (M2's rest) | cancelled at every unmount and at un-enrolment | `e8aa23614` | `ThemeAtLoadTests.ANodeNoLongerThemed_CancelsItsWait_AndAnUnmountAfterLeavesNothing` | cancel only at an enrolled unmount |
| R3 claim then re-hide (M1's rest) | one acquisition per hide, held by object; only the node's current one is restored | `e8aa23614` | `SubtreeHideTests.ADescendantClaimedThenHiddenAgain_…` | the old record (stale entry kept) |
| R4 the swipe fallback's color and icon | the structure comparison counts them where content items show as text | `e8aa23614` | `SwipeViewTests.AContentItemShownAsText_FollowsItsColorAndIcon_ChangedAndCleared` | content items' color and icon ignored |
| R5 the theme pass off Windows | the port's `Holds` first (a constant false off Windows), the binding lookup after | `e8aa23614` | LookBench's theme switch, baseline `c2adcaf28` against the candidate, Mac Catalyst and Android (below) | — (cost) |
| R6 the radio's 0 for text content (L4's rest) | the withdrawal runs before the text-content return | `e8aa23614` | `AuditCoverageTests.RadioContentOnly_ZeroMinimum_…` (R6 step) | in-place update with the early return (control: in-place update alone passes) |
| R7 WE4's device credit | the mutant is credited to the programmatic driver only (§7.2) | `f90afc717` | — | — |
| S1–S3 (round 3) | SYSTEM mode moved to `SystemMode.ps1`: `Invoke-SystemMode`'s success stream is exactly the exit code (diagnostics to the host), so `exit (Invoke-SystemMode …)` carries the task's verdict (S1); SYSTEM prints the report's path and the task's result, and reads no file the user controls (S2); `LastTaskResult` is read as the unsigned 32-bit value it is and printed in hex (S3) | `0e6447903` | `RunGate.Tests.ps1`: Invoke-SystemMode against stubbed Task Scheduler and process cmdlets (a passing task exits 0 with nothing else on the success stream; a failing one, an 0x80070005 given as Int32 and as UInt32, and a timed-out one exit 1, the timeout ending only the tree in the user's session started after the launch); the static check now also refuses reads | a status line on the success stream (5 cases fail); `[int]` on the result (3 fail) |
| S4 (round 3) | the background-thread dialog's "never more than one" has its positive control: a sampler that saw no dialog gives a countable `NOT-CHECKED` note, not a pass | `0e6447903` | the Windows gate | — (instrument) |
| Also (round 1's gate) | `Dialogs_RequestedFromABackgroundThread_IsShownOnce` counted 0 dialogs at once while the dialog was found ready and answered: the fire-and-forget sampler ends at a readback that throws; it now records the error and keeps sampling, and the count names its samples. That wasn't it: the push gate at `ccb70123a` saw it again (20 samples, none threw), so the fixture counts the dialogs where it finds the dialog ready (the deterministic positive read: exactly 1) and keeps the sampler only for "never more than one", reporting its samples and threads | `7dd7c0828`, `5417c4603` | the Windows gate | — (instrument) |
| Late (Apple CI) | the runner's iOS SDK pack floated from 27.2.11039 to 27.2.11078, which obsoletes `UIScreen.MainScreen` on iOS and Mac Catalyst 26+ (CA1422, an error in Release): the scroll bridge's pixel size comes from the view's own scale, the device tests' from the window scene | `b5f60e740` (product, the iOS fallback only), `56aff2ad4` (tests) | Apple CI's Release build | — |
| Late (Windows gate) | `MenuBar_RetainedTokens_Windows [direct]` read no click after Ctrl+K on two runs at `56aff2ad4`. Root cause (the merge agent's, PR #30): the fixture invoked items through a `MenuFlyoutItemAutomationPeer` it constructed, while WinUI's accelerator invokes through the element's cached peer; a GC between the two left the accelerator running nothing (forced-GC runs `48192853793` red, `48192869594` green). Cherry-picked: the item's own peer. The interim 2 s wait (`66cd0ace4`) is reverted to the 400 ms oracle; the focus note stays | `13b4020eb` (= `70528e86`), `c6d1bdba3` | the Windows gate at `c6d1bdba3` (three runs) | the constructed peer (the forced-GC run) |

- **Evidence at the fixes' head `172065493`:** the Windows gate passes on the push run `48086570999` and the
  pull-request run `48086582060` (311 passed, 78 skipped, all inventoried, 0 failed; gate mode, no problem), with the
  Windows pack, Release build and headless suites green; Apple CI (`48086581914`) green; headless on the Mac 2,343 + 80;
  the four local devices (r3, under `BENCH_EXCLUSIVE`): Android 346/43/0, iPhone 342/47/0, iPad 354/35/0, Mac Catalyst
  330/59/0; the shipping gate 9/9 legs, 0 IL warnings.
- **After both families approved** (round 3, `64bc18fc4`): the Windows gate passes in gate mode at `c6d1bdba3` (dispatch
  `48204145393`, pull request `48204115661`, push `48204109358`); r4 on the four devices (iPhone 342/47/0, iPad 354/35/0,
  Mac 330/59/0 at `7dd7c0828`; Android 346/43/0 at `56aff2ad4`); `Dialogs_` on the iPhone, iPad and Mac at `56aff2ad4`
  (14/2/0 each); R5's theme switch unchanged against `c2adcaf28` on the iPhone simulator and Android. Apple CI's iOS job
  failed on two attempts with different simulator-timing fixtures (the report lists them). The report's "Final evidence".
- **M10, deferred to phase 9's echo audit** (decided by the rule "do it if contained"): the three MAUI echo records
  aren't one primitive in disguise. `CoercedEcho` is consumed by any report and matches a prefix (the platform's
  truncation); the lists' `NativeEcho` matches a set across a turn; Shell's `_paneEcho` is a flag cleared when the pane
  settles. One `EchoGuard` arm would need all three matching rules and lifetimes, and core's `PendingEchoMatch` lives in
  the WinUI engine (`src/Reactor`), which 4g doesn't change. Consolidating them is a cross-platform refactor of three
  gated paths with no Windows defect behind it, so phase 9's echo audit owns it (with core's primitive in scope).
- **M11's remainder, phase 9:** merging the macOS and Windows pack outputs into one published package, and a Windows
  consumer leg (trimmed or AOT) in the shipping gate. Until then the published package lacks the Windows assets
  (CHANGELOG, README).
- **L10: remove before merging into main.** `maui-windows.yml`'s `push` trigger on `maui/phase-04g*` exists only
  because a dispatch needs the workflow on the default branch; it goes when the workflow lands on `main`.
- **W48c, phase 9:** whether a hardware mouse's (and a touch's or pen's) press carries the ~1-frame timestamp skew
  `SendInput`'s shows (W48c), measured on real hardware against the moves' timestamps. If it does, the first pan update
  can read up to about 2× the finger's speed on real input too, and phase 9 decides whether to time the first step some
  other way (for example from the pointer's last rest before the press).
- **L21:** `REACTOR_DIALOG_001` (an imperative `ContentDialog.ShowAsync`) is suppressed in the device tests only,
  where the foreign dialog is the oracle (WD1–WD3); phase 9's MAUI analyzer audit decides what it means for MAUI code.

## 8. Proposed split

| Sub-phase | Contents | Depends on |
|---|---|---|
| **4g-1 Windows baseline** | WC1 (**landed**) and WC2, WR1–WR6 (built in rev 1: gate mode, skip inventory; skip reasons), the test platform's Windows readbacks and drivers (`RefPlatform`, `DesktopPlatform`, `NativeDialogs`' action sheet, `NavBarShown`, the image decode readback; WI1–WI2), every §3.2 triage item (WD1–WD6, WE1–WE4, WN1, WS1, WSel1–WSel2, WSB1, WRB1, WCar2, B112, B113), **WMB6–WMB7** (the menu bar's Windows guards: the menu bar already works on Windows, so its safety can't wait for 4g-2), WP1, WPB1, WA (animations on Windows), WCar's deferral and fallback fixture, WAN1 (analyzers load, positive test), WH1 (hot reload), §6.1 (the `PanGesture` doc), §6.2 (Reduce Motion on the Mac), the Windows perf baseline (§7.3). Its gate: §7.2 with **no `pending-4g-1` skip** | nothing |
| **4g-2 desktop window features** | WW (window properties), WT (title bar, WT2's region restore), WM (multi-window, `ReactorApp.OpenWindow`), WMB1–WMB5 (menu bar on Windows: host diagnostic, accelerators, replacement), WCX and WK (Windows ports of 4e-2's context flyout and Tab order, with WCX2's restore), WTT's evidence, the 4e-1 interaction features on Windows through `SendInput`/`InputInjector` (WI3) | 4g-1 (a green Windows baseline) |
| **4g-3 carousel port** (decided: after 4g-2; designed in §5.7; **built**, §5.7.1) | the Windows carousel port (spec 904 §5.4) from W11's and W52–W75's rows (WCP1–WCP13); the 21 `deferred-4g-3` fixtures move from skips to passes, and `CarouselView_Fallback_NoPort` retires with the fallback (WCP10) | 4g-2 |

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
| `31137a6a`, `051129d5`, `61bab775` (rev 1) | W16–W25 (`WindowsCharacterization2.cs`); the carousel's 4g-3 deferral and `CarouselView_Fallback_NoPort`; `ItemsPlatform.NativeSelection` on WinUI's `ItemsView`; the carousel readback before layout |
| `a564f612` (rev 1) | the gate: `RunGate.ps1`, `RunGate.Tests.ps1`, `run.ps1 -Gate -SkipInventory`, `windows-skips.tsv`, the runner's prerequisites line |
| `6f7437a1`, `d91c025a` (rev 2) | success needs exit 0 from both; `Get-RunMode` (every automatic run a gate) used by the workflow's steps; automatic runs take the default suite; W26 |
| `12142147` (rev 1) | `maui-windows.yml`: the default suite gated, the motion step failing in gate mode, the verdict's tests in the build job, a `gate` dispatch input |
| `162de81f3`, `b0b2f4f68`, `e47a75d98` (4g-1) | **product**: WSB1, WRB1, WP1, WPB1; WMB6–WMB7, WE4/WSel2, WCar2; WD1–WD6 |
| `dd98eea80`, `66dd13bae`, `ae7fdff6f` (4g-1) | WAN1 (analyzers in MAUI projects, `REACTOR_HOOKS_001` in the shipping gate); §6.1 (the `PanGesture` doc, regenerated on Windows); §6.2 |
| `856bbbaa6`, `157dd6ddf`, `c565318cd`, `ca2ddbdc7`, `b4f63f3fe` (4g-1) | **product**: B365, WE2 (CoercedEcho), WS1, the inclusion port on WinUI's accessibility view, the mapper wraps installed once |
| `036622d40`, `be99fb3f3`, `f8c883cce`, `9be81f431`, `ac0a55dc4`, `2d99b1608`, `8539d31c3`, `64f6da160`, `2e522fbf1`, `a38e9887f` (4g-1) | **product**: WE2 (direct), ghosts, WX1, theme divergence on Windows; WSF1, WSel2 refined; WSel3; WDM1; WN2; WIB1; the ghost freeze and durable isolation; WTh1 |
| `ca43f90b4`, `72701e9bb`, `988d9475d`, `26d04a985`, `08a45feef`, `9e1c7c211` (4g-1) | the Windows benchmark (§7.3): `run.sh`/`paired.py` on Windows, per-metric validity, `UpdateLayout` inside the timer, UTF-8 summaries; the anim and look budgets in the perf job |
| `b527ccaf9` … `e724715b8` (4g-1) | WH1's CI job, diagnostic (PENDING-MANUAL) |
| the rest (4g-1) | the Windows test platform, premises and gate fixtures, W27–W45 (`WindowsCharacterization3.cs`), the skip inventory |
| `0c6a857f8`, `97f58eb70`, `a43917b10`, `6d7e0a3e7`, `86dbb9823` | PR #29's review fixes (§7.4.1): look, handlers, the `PanGesture` doc, device tests, CI |

CI runs read: `47852908082` (run 1: build, characterization with animation effects off, default suite 1–112),
`47852996752` (W1, W10–W15), `47855300109` (characterization, 21/21), `47859347560` (the green build), `47863525810`
(run 3: the full baseline, 373 fixtures in 36 minutes; its build and characterization green too). Revision 1:
`47876854042` (at `12142147`: the build with `RunGate.Tests.ps1` green on Windows; the characterization with W16–W24;
**the default suite in gate mode**, 375 fixtures: 125 pass, 103 skip — 25 not applicable, 21 deferred to 4g-3, 57
pending 4g-1, all inventoried — 147 fail, 4 crashes and hangs, B66, B112, B300/B301 as in run 3: the gate fails, as it
must), `47879202082` (W25), `47881169150` (W23 with its native readback; the fallback's mount state), gate demos
`47876976658`/`47879216117` (refused: the fallback's failure), `47877009967` (refused: a `pending-4g-1` skip),
`47882558540` (passed: six passing fixtures). Box-only and never committed: the feed-proxy `nuget.config` (E2) and `TEMP` (E3).

### 9.2 Decisions (with evidence)

- **G-1** (C1, C1a): landed. Alternative rejected: renaming Reactor's MAUI namespaces out of `Microsoft.UI.*`, public
  API churn for a compile-time trap the compiler already reports.
- **G-2** (decided; E7, E9): CI on `windows-latest` for evidence and gates; the Dev Box parked.
- **G-3** (B66, W15.3, W16): WD1 plus Reactor's own presentation through MAUI's public `AlertDialog`/`PromptDialog`
  (WD2–WD3). Revision 0 rejected presenting Reactor's own dialog as a divergence from MAUI's look; W16 shows the race it
  left (WD3 of rev 0) is real and has no public barrier, and MAUI's own types with MAUI's configuration keep the look
  (WD6 checks it). Still rejected: process-wide exception handlers (they would swallow the app's own crashes), and
  reaching into `AlertManager` (private).
- **G-10 to G-14** (rev 1): WR2/WR5/WR6 (B1 of the review); WMB6–WMB7 (W17); WRB1 (W19); WSB1 (W20); WT2, WCX2,
  WK2, WPB1's restoration rule (W18, W24).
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

### 9.3 Questions (Q-1 and Q-3 decided in the review of revision 0, Q-4 to Q-6 in 4g-1's, Q-2 in 4g-2)

- **Q-1 (decided): no `MaxLength` truncation by Reactor** (B3, W13.1). Reactor shows MAUI's value; the fixture expects
  the platform's (WE2); the MAUI difference is to be filed upstream (pending approval).
- **Q-2 (decided in 4g-2: DIPs).** The hosted runner is 96 DPI (W1.5), so W3 couldn't tell whether MAUI's `X`/`Y` are
  DIPs or pixels on Windows. W49 measured it with the display scaled on the runner (the workflow's `display_scale`,
  125 %, DPI 120): `X = 100` put the `AppWindow` at 125 px and a move to 300 px read back as `X = 240`. MAUI's position
  and size are DIPs, and `ManualPosition` ships in DIPs (WW5).
- **Q-3 (decided): Reactor fixes what it causes.** Where Reactor's own write or premise produces the defect, Reactor
  fixes it on Windows (WT2's regions after its bar, WRB1's width for its template, WSB1's finish premise, WE4's and
  WSel2's lost input, WCar2's reported reset, WPB1's color); MAUI's own defects that Reactor doesn't cause are to be filed upstream (pending approval) and documented (§9.4), never
  patched through MAUI's internals. B112 (plain-MAUI radio buttons writing each other) is checked against Reactor's own
  nested-write delay in 4g-1: if Reactor's path can reach the loop it's Reactor's to fix, else upstream.

- **Q-4 (PENDING-MANUAL, decided): WH1.** Hot reload on Windows with real edits is verified by hand (Visual Studio on
  the Dev Box once it is unparked, `dotnet watch` on a Windows desktop); CI's job is diagnostic (§4.7).
- **Q-5 (decided: keep plain MAUI's behaviour, upstream issue pending approval): geometry under RTL on Windows** (WG1, W42.2). Plain MAUI on Windows applies `TranslationX` and
  `Rotation` in the element's mirrored space under RTL; FD9 says Reactor's are physical. 4g-1 matches plain MAUI on
  Windows and documents it (README, §0.5). Compensating (negating the written translation and angle while the native's
  effective direction is RTL, rewritten on every direction change and on every animation frame) is possible without
  MAUI's internals; it isn't done: Reactor keeps MAUI's own Windows behaviour.

- **Q-7 (open, tracked follow-up after 4g-3): a UI Automation scroll during an app's scroll** (AB20). WinUI raises
  `DirectManipulationStarted`, key and wheel events for the user's other inputs, which end the app's scroll; a UIA
  scroll pattern's scroll raises only `ViewChanging`/`ViewChanged`, like the app's own animation, so one in the same
  direction is taken as part of the app's scroll. Documented in the README's carousel section; a follow-up looks for a
  signal (the automation peer's scroll provider, or a peer subclass that marks its own calls).

- **Q-6 (decided: match MAUI, upstream issue pending approval): an RTL language on Windows** (W46). MAUI resolves the managed direction right to left but leaves the
  XAML content left to right; Reactor reads as plain MAUI. Reactor could write its root's native direction from
  `RequestedLayoutDirection`, but that would diverge from plain MAUI pages beside it; `Flow_Locale` stays not
  applicable on Windows.

### 9.4 Upstream (MAUI) issues to be filed (pending approval; none filed yet)

- `AlertManager.Windows.OnAlertRequested`/`OnPromptRequested` are `async void` around `ContentDialog.ShowAsync`: a
  second open `ContentDialog` (any source, including one whose `ShowAsync` was called earlier in the same turn) makes
  `ShowAsync` throw synchronously and crashes the process (B66, W15.3, W16.2).
- `ShellSectionHandler` (Windows) throws "Pending Navigations still processing" from a section change during a pending
  navigation (B6), to be confirmed with a plain-MAUI repro.
- The Windows entry doesn't apply `MaxLength` to a text set before load (B3, W13.1).
- The Windows progress bar keeps a cleared `ProgressColor` (W10.3).
- The Windows `TitleBar` replaces the window's whole passthrough set at install (a region set by other code is
  dropped) and leaves its last set and its handler after its content or the bar is removed, even after
  `DisconnectHandler` (W4.3, W4.4, W18).
- The Windows `ScrollView` never completes a superseded `ScrollToAsync`'s task (W20).
- `TextBox.Text` set programmatically right after load raised no `TextChanged` on MAUI's Windows entry in one case
  (W22.1 `[controls]`), to confirm with a plain-MAUI repro.
- A Windows menu bar needs a navigation toolbar: a bare `ContentPage`'s `MenuBarItems` show nothing (W6.1).
- Templated radio buttons whose `CheckedChanged` handlers write each other hang the UI thread on Windows (B112).
- MAUI 11's entry automation peer has no UIA value pattern (W2.6).
- The Windows container setup (`ViewHandler<T>.SetupContainer`) finds the native's panel through
  `FrameworkElement.Parent`, which is null while the panel isn't in a live tree; a background, shadow or clip given to a
  view in such a panel throws "No installed components were detected" from `WrapperView.Child` and leaves an empty
  wrapper (W45; Reactor avoids it for its theme pass, WTh1).
- The Windows swipe view maps only menu items: no `SwipeItemView`, no `Open`, no `Threshold` (W33).
- The Windows `AbsoluteLayout` arrange throws for a stale negative size under padding styles (B300).
- `FontImageSource` produces no image in an unpackaged Windows app on the runner (plain MAUI).
- A popped page's handler is disconnected at its later `Unloaded` (`Page.SendNavigatedFrom` registers
  `OnUnloaded(DisconnectHandlers)`), so a page pushed back before it unloads loses its handler (WN2).
- An unpackaged Windows app gets no `UISettings` change events: MAUI's ticker and `RequestedTheme` don't follow the
  animation or theme settings changed at run time, and `RequestedTheme` lags a step (W36, on the runner).
- A Windows list's native selection made before MAUI's load-time apply is lost (W38); a native selection change is
  forwarded a turn late (W23.8).
- `TranslationX` and `Rotation` are applied in the mirrored space under RTL on Windows (W42.2; Q-5), unlike iOS and
  Android.
- A text box loaded in the same turn refuses programmatic focus on Windows.
- An app launched in a right-to-left language isn't mirrored on Windows: the managed `EffectiveFlowDirection` is right
  to left, the window chrome mirrors, the XAML content doesn't (W46).
- 4g-2: MAUI 11.0.0's Windows `HandleDragStarting` never writes the drag's text, link or bitmap into WinUI's package
  (its `sender is IViewHandler` check can't hold for a `UIElement`); MAUI's Windows pan reports no position or velocity
  (W48); MAUI's Windows gesture manager checks `IsEnabled` only for a tap, so a disabled `Label` (or a view under a
  disabled layout) still raises pointer, pan, pinch and drag events; MAUI disposes a view's gesture manager when its
  window goes, so a drag source removed mid-drag never gets `DropCompleted`; `InputTransparent` misses the
  `WrapperView` on MAUI 11.0.0 (fixed upstream in 11.0.10).
- 4g-3: MAUI 11.0.0's Windows `CarouselView` ignores `Loop` (and `ItemSpacing`) changed after creation. Plain-MAUI repro
  (W73 plain, `Characterize_Win_R4_LoopOnSwipe_PlainMaui`, run `48897838224`): a 5-item carousel at item 4 with `Loop`
  set to true keeps 5 list items (extent 1,500, scrollable 1,200), and a swipe forward from the last item doesn't wrap
  (it rests on item 4) in each of 8 runs. Reactor remounts the carousel for either change (AB31; before,
  it rebuilt the list and couldn't centre it without MAUI's private `CenterMode`: WCP-R1). Also found in 4g-3
  (§5.7): the animated `ScrollTo` landing short or elsewhere, a `CurrentItem` written in a nested `CurrentItemChanged`
  lost (W72), and `ItemsViewHandler.HandleScroll` throwing after a disconnect with the list in the tree.

## 10. Out of scope

Packaged (MSIX) MAUI apps on Windows (the device tests are unpackaged; a packaged run is a later tier, as the WinUI
selftests' packaged tier); WinUI-only window features (backdrop, presenter kinds, taskbar, tray, docking, embedding,
`WindowKey`/`FindWindow`, owners); the DSL analyzers on MAUI's factories and `REACTOR_DIALOG_001`'s meaning for MAUI
code (phase 9's analyzer audit); one published package with the Windows assets and a Windows consumer leg (phase 9,
M11); the echo records' consolidation (phase 9, M10);
the XAML Islands and WinUI-in-MAUI interop (spec 907); a Windows pixel baseline for the look fixtures beyond what WP1
needs.
