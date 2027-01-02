# Spec 909: The parity harness (phase 5)

Phases 6–8 port real .NET MAUI apps to Reactor and must prove that each port behaves and looks like its original on
iOS, Android, Mac Catalyst and Windows. Phase 5 builds the machine that produces that proof: an Appium harness that
drives the original and the port with **one script**, compares what each shows (text, control states, navigation,
semantics, pixels) and writes a report a reviewer can read. It stacks on 4g-3's head (`d00b3b5f5`).

**Status: revision 2.6 (approved at 2.3; 2.4 is a docs update from PR #39's review, §0.6; 2.5 records the orchestrator's decisions on 5-1's first premise results, §0.7; 2.6 records the page-id rule, §0.8; 2.7 records 5-1 implementation choices, §0.9; 2.8 records 5-1's first results after the pause, §0.10; 2.9 adds Windows input normalization and the Android theme finding, §0.11; 3.0 answers the rev 2.5 → 2.9 diff review, §0.12; 3.1 closes the harness-enforcement gaps of its diff check, §0.13; 3.2 closes four more, §0.14; 3.3 closes K1–K2, §0.15; 3.4 recorded V-15 on Android with a standing intentional difference, §0.16, withdrawn by 3.5, which verifies launch-in-theme parity instead and closes G4, §0.17; 3.6 records the orchestrator's decisions on 3.5's results, §0.18; 3.7 answers its diff check, §0.19; 3.8 answers 3.7's, §0.20; 3.9 answers 3.8's, §0.21; 3.10 answers 3.9's, §0.22; 3.11 answers 3.10's, §0.23; 3.12 folds in spec 910's amendments A909-0, -1, -2 and -4, §0.24). 5-1 (the harness skeleton and the premises) is in progress.** Revision 0 (`407cbbeef`) was reviewed in
round 1 (R1–R18, m1–m11; §0.1); revision 1 (`fbb984aab`) in round 2, where both families confirmed R4–R7, R9, R10,
R12, R13 and R18 resolved and asked for a small revision 2 (T1–T13 and minors; §0.2). §2 is the characterization
(step 1 of the gate); §2.7 is the field × platform × role observability matrix, read from the probe's recorded page
sources and Appium logs, in which revision 2 marks **no** cell observed until V-2 shows it flip. Every premise the
recorded evidence can't settle is a *5-1 premise*: §9.6 lists each with its pass/fail criterion, and nothing that
depends on one is built before it passes. No new device runs were made for revisions 1 or 2. The probe that produced
§2 lives on the scratch branch `scratch/parity-probe` and is never merged.

**How claims are marked.** A claim about a platform cites its row: **⟨Hn⟩** host and runner, **⟨Kn⟩** client and
drivers, **⟨Dn⟩** how a driver finds and reads an element, **⟨Sn⟩** screenshots and their determinism, **⟨An⟩** the
candidate apps, **⟨Fn⟩** the observability matrix (§2.7). **⟨Vn⟩** is a 5-1 premise (§9.6).

| Decision | Topic | Where |
|---|---|---|
| P-1 | The harness is a .NET 11 console tool, `tools/Reactor.Parity`, on **Appium 4** with the .NET client `Appium.WebDriver` 9.1.0, the drivers XCUITest, UiAutomator2, Mac2 and **WinCore**, all pinned in a lockfile and installed hermetically per run; the SDK and the workload set are pinned too | §3.1 PH1–PH6 |
| P-2 | A flow is C#, addresses elements **only by AutomationId**, and runs unchanged against the original and the port | §3.2 PF1–PF8 |
| P-3 (rev 1) | **The patch's id manifest is the universe** of compared elements: per page, the union of the original's existing ids and the ids the patch adds (rev 2), which the port must declare too. Other ids are reported, never compared. Items of a template get identities from a mechanically checked binding policy on stable keys, or container + ordinal | §3.3 PI1–PI7 |
| P-4 (rev 1) | Text, state, navigation, roles, range values and accessibility fields compare **exactly**, through one platform-neutral observation: a page source plus **scoped supplementary reads** where a field isn't in the source. A field is compared for a role on a platform only after V-2 shows it observed there (rev 2); otherwise it is reported *not observed* or *uncovered*, **never compared as null** | §2.7, §3.4 PO1–PO12 |
| P-5 | Screenshots are normalized **at the source** (status bar overrides, the app's maximized client area on Windows, focus ended before a capture, the caret's blink off where the OS allows), then masked only where measured (the caret's own strip, the status-bar icon cluster), then diffed against thresholds **calibrated per capture profile** from the original against itself | §3.5 PX1–PX11, §4 |
| P-6 | Originals are git submodules at pinned SHAs, built **in their own build closure** with the fork's SDK, workload and `MauiVersion`; a reviewed patch adds AutomationIds and nothing else, which a mechanical check proves and a pixel check confirms | §3.6 PA1–PA9 |
| P-7 (rev 1) | **Every "no difference" has a positive control** that shows the instrument can see a difference there (non-vacuity), and **every oracle has mutants** that its run fails, per observed field and per platform, with the other oracles ablated; every mutant's full gate run exits non-zero | §5 |
| P-8 (rev 1) | CI: `xcode-27` for iOS and **Mac Catalyst (mandatory, hosted; no local substitute)**, `windows-latest` for Windows, `ubuntu-latest` with KVM for Android; Android alone has a fallback (this Mac's `emulator-5560`) through a validated ingestion contract | §6 |
| P-9 (rev 1) | Retries only for **allowlisted, diagnosed** infrastructure signatures with their owning process and lifecycle phase; an app crash, an app-requested dialog and any observed assertion are never retried; every retry and dismissal goes to a durable ledger | §3.8 PK1–PK7 |
| P-10 | Calculator is the first control app (text, state, pixels); WeatherTwentyOne carries navigation, templates and dynamic data, which are resolved (item identity, determinism fixtures) before it is a control | §2.5, §5.1 |
| P-11 (rev 1) | **Release builds are the only gate evidence**; Debug runs are PR feedback | §3.6 PA5 |
| P-12 (rev 1) | Accessibility fields are collected now as a fifth, semantic oracle; real VoiceOver and TalkBack output stays a manual check, shown as *unverified* in every report, scheduled per app in phase 6 | §3.4 PO9 |

## 0. What changed and why

### 0.1 Revision 1 (review round 1 of revision 0)

Two families reviewed `407cbbeef` (Claude: B1–B4, M1–M10, m1–m11; gpt-6.1-sol: D1–D17); the orchestrator consolidated
them as R1–R18 and decided the open questions. "Resolved" means the design now says what the item asks; "premise"
means the design depends on a measurement that 5-1 makes first, with the criterion in §9.6.

| # | Finding (source) | Change in revision 1 | Where | Status |
|---|---|---|---|---|
| R1 | State fields unreadable in one page source; `null == null` passes (B2, D1) | §2.7 builds the field × platform observability matrix from the recorded sources: what each source carries, what needs a supplementary read, what no driver exposes. PO1 adds scoped supplementary reads (only manifest ids, only the fields the matrix marks *read*); a field marked *not observed* is reported and never compared; PO3 compares only observed fields. §5.3 adds a state mutant per field per platform where observed (enabled, checked, selected, value) | §2.7, PO1, PO3, §5.3 | resolved; V-1, V-2 (the reads' cost and the Windows range value) |
| R2 | The id universe: chrome, template and menu ids; iOS label fallback; Android's package prefix; repeated template ids (B1, M4, D9) | PI1: the manifest (emitted by `patch-check` per page) is the universe; the port declares the same; other ids are reported. PI2: Android strips `<package>:id/`; iOS accepts an element as a manifest id only when no manifest-shaped label collides (the ambiguity rule). PI4–PI6: item identity by a binding-id policy on allowlisted stable keys, or container + ordinal; runtime uniqueness; realized and visible items only; `ScrollTo` rules. PI7: a headless test on a recorded chrome-heavy source. Proven on WeatherTwentyOne in phase 5 | §3.3 | resolved; V-3, V-4 |
| R3 | Positive controls for every "no match" (B3, D16) | §5.2 adds non-vacuity guards (every manifest id present in the original's observation; the screenshot not uniform; every compared field observed at least once), and positive controls for the foreign-window check (an injected foreign window per platform), the status-bar normalization (a deliberately missing override), the settle check (an animated element must read *unsettled*), PA6 (a margin patch must fail) and the cluster connectivity (a fixture whose 4- and 8-connected answers differ). Every mutant's full gate run exits non-zero (m6) | §5.2, §5.3, §5.4 | resolved; V-5 (the foreign-window injection per platform) |
| R4 | Hosted Mac Catalyst mandatory; the Android fallback needs a contract (B4, D12) | The local Mac fallback is removed everywhere. Handling S11 (the runner agent's dialog) is a gate item; if 5-1 can't solve it, the owner is asked with options then. Android's fallback is accepted only through PR6's ingestion contract (current SHA, device fingerprint, harness version, both controls, its own calibration profile), checked by the `report` job | §6, PR6, §9 | resolved; V-6, V-14 |
| R5 | The caret mask covered the whole focused input (D3, M3) | PX4: focus is ended by a declared action before a capture; where a checkpoint must keep focus, only the measured caret or handle geometry is masked (pixels that vary across the original's own captures, inside the focused input, at most a caret-width strip); Windows' caret blink is turned off at the source; Android's status-bar mask is the icon-cluster rectangle only; navigation and home-indicator masks cover the glyph, never app-controlled colour. NC-input-style must stay detectable with the masks on | §3.5 PX4, §5.3 | resolved; V-7, V-8 |
| R6 | The infrastructure class was too broad (D14, M8) | PK1: an allowlist of diagnosed signatures, each with its owning process or window and its lifecycle phase. PK2: the app's own crash is checked first. PK3: a dialog the app requested is scenario behaviour (an assertion), never dismissed. PK4: an observed assertion is never retried. Every dismissal is ledgered | §3.8 | resolved |
| R7 | Windows capture (M2, D4) | PX1: both apps maximized; the capture is the window's client area, including navigation, tab and flyout chrome; size recorded; the content origin checked against the client rectangle. Mutants: nav chrome, whole-content offset | PX1, §5.3 | resolved; V-9 |
| R8 | Calibration (M6, D6, D7) | §4: all pairs across N runs; per-checkpoint statistics and outlier handling before platform thresholds; a graded mutant ladder (one glyph, a 1-px border colour, a 1-px shift, a low-contrast global colour shift); `tol` capped and a mean-delta check; the percentage and cluster branches exercised independently; thresholds keyed by a full **capture profile** fingerprint, and a run whose profile differs from its calibration's is rejected | §4, PX6–PX8 | resolved |
| R9 | The navigation signature (M5, D8) | PO4 defines each field by its source per driver; a 5-1 characterization (Shell tabs and selection, title, back affordance, modal depth, multi-level back, on all four drivers) settles which are observed; mutants: wrong tab, missing back, wrong pop target, modal return | PO4, §5.3 | premise V-10 |
| R10 | App identity and build context (M1, D10) | PA4: the port carries the original's ApplicationId, title, version and icon assets; the two are installed one at a time. PA5: the original builds inside a copy of its upstream build closure (ancestor props and targets, `global.json`, NuGet config, references); both apps' resolved dependency graphs are recorded and the shared MAUI set must match | PA4, PA5 | resolved |
| R11 | Semantic coverage (D2) | PO5: roles are compared (a normalized role per element); PO6: platform-native range values compared exactly where observed (§2.7); PO11: every interactive control on a manifest page has an id, or an exemption the patch review accepts; pixels cover the rest | PO5, PO6, PO11 | resolved; V-2 |
| R12 | Masks and `textToo` (D5, M7) | PX5: a declared mask and `textToo` each need an owner-approved, scoped exception record; the masked element's geometry is compared between the apps; a missing or ambiguous target fails; settling is mask-aware; PC2's dynamic data is defined (§5.1) | PX5, PO10, §5.1 | resolved |
| R13 | App-scoped reset (D11) | PR1–PR3: one reset adapter per platform, app-scoped (never a simulator- or emulator-wide erase on shared local devices; the simulator's WDA survives), proven by contaminate-then-reset | §3.7 | premise V-11 |
| R14 | CI triggers and stale controls (D13) | §6: triggers cover the renderer's dependency and build closure; both control families run nightly; the gate rejects control evidence that is missing, from another harness version or capture profile, or older than the head | §6, §9 | resolved |
| R15 | Determinism fixtures before an app is accepted (D15) | §10.2: an app's sources of nondeterminism are inventoried and each gets a fixture (clock, random seed, data, network, environment) before the app is accepted; masking a core feature isn't parity; coverage a fixture can't give needs the owner's explicit approval | §10.2 | resolved; V-12 (the clock fixture per platform) |
| R16 | CI cost and time (M9) | K7 records the measured page-source and screenshot times per driver; §6 sets per-job budgets, one job per platform, WDA and WDA-Mac reused (a cached or downloaded runner), app-scoped sources where the driver allows | K7, §6 | premise V-13 |
| R17 | Accessibility now (M10, Q-9) | PO9: label, hint, heading and traits collected (Android `content-desc`, `hint`, `heading`; iOS `label`, `traits`; Mac `label`, `title`; UIA `Name`, `HelpText`) as a fifth oracle; spoken output manual and marked *unverified* | PO9 | resolved; V-2 |
| R18 | Ledger persistence (D17) | PK5: retry and dismissal records are immutable JSON in the run's artifact and appended by the `report` job to an append-only `parity-ledger` branch; PK6's recurrence rule is computed from that history | PK5, PK6 | resolved |
| m1 | Slider value through `windows: getValue` / RangeValue | §8, V-2 | | premise V-2 |
| m2 | Pin the SDK and the workload, with a rollback | PH6 | | resolved |
| m3 | The patch rule: literals, initializers, whitespace | PA2, PA3 | | resolved |
| m4 | RGBA or a fixed background for alpha | PX6 | | resolved |
| m5 | The local iOS WDA version isn't gate evidence | K6, PH5 | | resolved |
| m6 | Every mutant's full gate run exits non-zero | §5.3 | | resolved |
| m7 | NC-pixels' exact change(s) | §5.3 (the ladder) | | resolved |
| m8 | The focused element's id in the observation | PO7 | | resolved |
| m9 | Android's hint vs text (`showing-hint`) | PO8 | | resolved |
| m10 | Fallback provenance | PR6 | | resolved |
| m11 | Window-handle polling; the emulator's `-no-snapshot-save` | PR4, §6 | | resolved |
| Q-1…Q-12 | The orchestrator's decisions | recorded in §12 | | decided |

### 0.2 Revision 2 (review round 2 of revision 1)

Both families confirmed R4, R5, R6, R7, R9, R10, R12, R13 and R18 resolved in revision 1 and raised T1–T13 and
minors; the orchestrator's decisions are applied as follows.

| # | Finding (source) | Change in revision 2 | Where | Status |
|---|---|---|---|---|
| T1 | Windows F6/F7 marked measured but weren't (`SelectionItem.IsSelected` `false` on two ON controls; `Toggle.ToggleState` unknown); Mac `selected` `false` everywhere (Claude N1, gpt N5) | §2.7 rewritten: no cell is observed until V-2 shows the field **flip per role** in all three ParityFixture variants; the Windows and Mac cells corrected to what the probe actually read. V-2 now covers **every** cell an oracle uses (src, read, read?). One mutant per field and control shape (the combined NC-checked, NC-range and NC-a11y split into nine). Unobservable accessibility metadata is reported **uncovered**, never handed to pixels | §2.7, PO3, PO9, §5.3, V-2 | resolved; V-2 |
| T2 | NC-role unobservable on iOS (Switch and CheckBox share a native role) | Native-role aliases recorded in F2 and PO5; NC-role-alias caught by pixels on the aliased platforms (stated); NC-role (Button → Label) added, distinguished on every platform | F2, PO5, §5.3 | resolved |
| T3 | iOS identifier authenticity; V-4 must test the sole-fallback case (gpt N1, Claude) | PI2 reads the real identifier: one predicate lookup per page (`identifier IN {manifest}`) or WDA's JSON source raw identifier; a `name` outside the authentic set is a label fallback (*missing id*); if neither route works, any manifest-name/label collision is rejected conservatively. V-4 includes the sole-fallback mutant | PI2, §5.4, V-4 | resolved; V-4 |
| T4 | The manifest must include pre-existing ids (gpt N2) | PI1: the manifest is the union of the original's existing AutomationIds and the patch's, each marked; ParityFixture's manifest is generated by the same path with an empty patch | PI1 | resolved |
| T5 | Ordinals are viewport slots; recycling (gpt N3, Claude N8, N12) | PI4.2 renamed **viewport slots**: positions, not items; no `ScrollTo` or logical claims on them. PI5 adds recycling (V-3 scrolls past the recycle window and back); NC-item-missing and NC-item-reorder | PI4–PI6, §5.3, V-3 | resolved; V-3 |
| T6 | Android range (gpt N6) | F9 on Android is the raw native progress, compared exactly where V-2 shows it stable and moving; NC-range-small (a change that leaves the thumb pixel-identical) must fail where F9 is observed, and is reported uncaught where it isn't | F9, PO6, §5.3, V-2 | resolved; V-2 |
| T7 | PC-pa6 must test patch rejection and the PA6 comparator independently (gpt N7) | PC-pa6 split: (a) `patch-check` rejects the margin patch; (b) the comparator fails on two deliberately different captures (the L3 mutant through the mutant path); no production bypass | §5.2 | resolved |
| T8 | The outlier rule at a zero median (Claude N3) | Unstable = any maximum > max(10 × median, 4 × floor); a headless test with median 0 | §4.2, §5.4 | resolved |
| T9 | Hard and soft profile fields; automatic recalibration (Claude N4) | PX7 splits the profile; a hard change needs a calibration first; a soft change triggers the `calibrate` job and proceeds within 2× without blocking | PX7, §4.6, §5.4 | resolved |
| T10 | Control currency by content hash; mutant-build cache; V-13 with builds (Claude N5, gpt) | §6: control evidence keyed by a content hash (harness, toolchain, originals and patches, ParityFixture, mutants, hard profile fields), not by the PR head or a timestamp; builds cached by it; V-13 measures complete `controls` mode with builds on a cold cache, calibration separately | §6, V-13, §5.4 | resolved; V-13 |
| T11 | V-14 needs successful runs (gpt) | Ten completed, successful calibration runs, retry counts reported | V-14 | resolved; V-14 |
| T12 | V-6 time-boxed, with a reproduced prompt (gpt, Claude (e)) | Time-boxed to the end of 5-1; the prompt actually reproduced (or a validated replay), its owner identified, handling demonstrated; the escalation options listed and measured | V-6 | resolved; V-6 |
| T13 | The clock fixture's order | V-12 measures, in order: a per-launch time-zone offset; bounded paired runs within a verified hour or day (a scheduling fixture, stated as such); clock interposition on Apple; `sudo date` only on a disposable runner after the builds. The fixed instant recorded and the rendered values verified | V-12 | resolved; V-12 |
| N6 | PC-fw injects both a system alert and a foreground change | PC-fw, V-5 | | resolved |
| N7 | Mac container deletion may raise a privacy prompt or `EPERM` | PR1, V-11 (a failure case, with the `defaults delete` route proven instead) | | resolved |
| N9 | Masked-element geometry exact or calibrated | PX5 | | resolved |
| N10 | PX1's title-bar crop wording | PX1 (the caption region inside the client area, MAUI's title row) | | resolved |
| N11 | Android's hint cell | F12 (no `hint` attribute in the source; V-2 decides between `content-desc` and the node's hint text) | | resolved; V-2 |
| R6 minor | Apple permission-prompt ownership | PK3: the requester's name in the prompt's text, with the reported owning process | | resolved |
| R17 minor | Separate accessibility-field mutants | NC-a11y-label, -hint, -heading | | resolved |

### 0.3 Revision 2.1 (the orchestrator's decisions on revision 2)

| # | Decision | Change | Where |
|---|---|---|---|
| D-1 | ParityFixture is confirmed as the third control app | stated in §5.1 | §5.1 |
| D-2 | The control-currency hash includes the renderer | `src/Reactor.Maui/**`, `src/Reactor.Core/**` and the build and props files they depend on join the hash, so a renderer change re-runs the controls | §6 |
| D-3 | T13 accepted: the TZ offset fixes the hour and date only | apps rendering minutes use the paired-runs fixture or an approved coverage record (superseded in revision 2.3: a proven matching-granularity window or an uncovered record, §0.5); §10.4 says which per app; §10.2 states the rule | V-12, §10.2, §10.4 |

### 0.4 Revision 2.2 (review round 3 of revision 2.1; text only)

| # | Finding (source) | Change in revision 2.2 | Where |
|---|---|---|---|
| Y1 | Android's `rd_entry` (Reactor direct) carries `hint=""`, absent on `x_entry` and `rc_entry`, on API 35 and API 37 (Claude blocker) | A full attribute diff of the recorded sources confirms it is the only variant difference besides initial focus; D5 and §2.6 corrected, D9 added, F12 says `hint` is in the source when present; recorded as a renderer fixture before phase 6 (Q-13); V-2 diffs the three variants' full sources attribute by attribute. **Resolved (rev 2.4)** by PR #39 (`90856f203`): V-2 expects the three variants' entries to match, `hint` included | D5, D9, §2.6, F12, V-2, Q-13 |
| Y2 | Observability decided on the XAML variant only | §2.7 and V-2: a field is observed when it flips on ParityFixture's XAML variant; a disagreeing Reactor variant is a renderer finding, never a reason to stop comparing | §2.7, V-2 |
| Y3 | Per-platform range precision | PO6: precision per platform, measured in V-2; NC-range-small sized per platform above precision and below one thumb pixel, verified per profile; sub-precision changes reported uncovered where no such amount exists | PO6, §5.3, V-2 |
| Y4 | One currency hash per control app; the renderer in ParityFixture's only; `build-apple`'s own budget | §6 and V-13 | §6, V-13 |
| Y5 | V-12 per launch on Android and Windows; a deterministic PC-fx | V-12: Android per launch through `adb root`; Windows per launch with `Set-Date`/`tzutil` (.NET ignores `TZ`); "hour and date within one run"; PC-fx: 10:00 vs 11:00 must fail, the same target twice must pass | V-12, §5.2 |
| U1 | The evidence hash covers the scenario and configuration closure | §6: flow projects and sources, `app.json`, manifests, fixtures and `differences.md` records join each app's hash; build-cache keys are separate from evidence keys | §6 |
| U2 | Soft changes invalidate non-pixel evidence | PX7: a soft-field change re-runs V-2, V-4, V-5, V-6 and the non-pixel controls before a gate; pixel recalibration alone never authorizes reuse | PX7 |
| U3 | Clock granularity; elapsed timers | V-12, §10.2 and §10.4: each fixture stabilizes only its clock class (hours and dates); WeatherTwentyOne's proof certifies no other class; an elapsed timer needs a proven pause/replay/virtual-time mechanism or an approved *uncovered timer* record; rescheduling never erases an observed assertion | V-12, §10.2, §10.4 |
| Y6 | Present versus absent | PO3: an attribute present in one app and absent in the other on an observed field is a value difference of that field's oracle | PO3 |
| Y7 | §8's Android range; PO1's **read?** routes | §8 shows the raw progress (T6); PO1 allows a **read?** route once V-2 proves it | §8, PO1 |
| N4 | Where `calibrate` writes, and what a run uses meanwhile | §4.6: an append-only `parity-calibration` branch per profile hash; a pending calibration runs first in the same workflow and a run never borrows another profile's thresholds | §4.6 |
| N10 | The title row not pixel-compared | PX1 and §11: the caption region and title row are listed in every report's coverage section | PX1, §11 |
| PI1/PA2 | Existing-id renames contradicted the add-only patch | PI1: existing ids are grandfathered; never renamed by the patch; a non-unique one is excluded from field comparison, listed and covered by pixels | PI1 |
| Corpus | The calibration corpus | §4.1: the three control apps' normal flows, ParityFixture's included; its diagnostic flows excluded | §4.1 |

### 0.5 Revision 2.3 (review round 4: mechanical fixes)

| # | Finding | Change in revision 2.3 | Where |
|---|---|---|---|
| 1 | Revision 2.2's V-12 text landed in §0.2's T13 row and broke that table | The T13 row restored to its five cells; the revised V-12 (Android per launch through `adb root`; Windows per launch with `Set-Date`/`tzutil`; "within one run"; the U3 clock classes; rescheduling never erases an observed assertion; the deterministic PC-fx) now replaces the old V-12 row and its pass criterion in §9.6 | §0.2, §9.6 |
| 2 | §10.2 and §10.4 still sent minute-rendering apps to hour- or day-bounded paired runs | V-12 (2) is now a run window **shorter than the smallest unit the app renders**, with a deadline before its next boundary, proven per clock class; §10.2 and §10.4 require that window or an explicit uncovered record; same-hour execution never covers minutes | V-12, §10.2, §10.4, §0.3 D-3 note |
| 3 | PO3's leftover sentence | Narrowed to "a read that errors on a role V-2 marked observed is a harness error" | PO3 |
| 4 | U2's automation | A harness `premises` mode, scoped per changed soft field, invoked by the `calibrate` job | PH1, PX7 |
| 5 | Which thresholds are authoritative | The `parity-calibration` branch; `report` checks `parity/thresholds.json` equals it for every profile used | §4.6 |
| 6 | ParityFixture's build key | Includes the renderer explicitly | §6 |
| 7 | D9: the initial-focus difference is Windows only | **Not changed**: the recorded Android source shows it too (`x_button` `focused="true"`, `rd_button`/`rc_button` `"false"`, ⟨CI-5⟩), so D9 keeps "Windows and Android" | D9 |

### 0.6 Revision 2.4 (docs only, from PR #39's review, M1 and M2)

| # | Item | Change | Where |
|---|---|---|---|
| M2 | D9's `hint=""` is fixed | PR #39 (`90856f203`) gives the Reactor direct entry MAUI's `null` placeholder; covered by the headless `EntryPlaceholderParityTests` and the device fixture `Entry_NoPlaceholder_IsMauisPlatformPlaceholder`. D9 and Q-13 marked resolved; D5, F12 and Y1 now expect the three variants equal, and V-2 checks it | D5, D9, F12, Y1, Q-13 |
| M1 | D8 isn't reproduced in process | The 2026-12-13 in-process characterization (Mac Catalyst and iPhone, fixtures `Characterize_Entry_Autocap*`, on demand) finds identical native traits on all three entries and no correction bubble from in-app key events; the correction-bubble hypothesis is recorded as unconfirmed; Q-12 moves to 5-1's CI Mac driver run (both typing orders, blur, read back) | D8, Q-12 |

### 0.7 Revision 2.5 (the orchestrator's decisions on 5-1's first premise results)

| # | Finding (5-1) | Decision | Where |
|---|---|---|---|
| 1 | V-8 fails on Windows: WinUI's caret ignores `SetCaretBlinkTime(INFINITE)`, set mid-session or before launch (run 49188653274, 10/10 blinking); V-7 measures the varying region as a fixed 1 × 19 px strip (run 49185120734) | V-8's fail branch: PX4.2 becomes a narrow, Windows-only measured caret-strip mask; NC-input-style must still fail with it active | PX4.2, V-8 |
| 2 | Reactor's `Tabs` element has no `AutomationId`, so a TabbedPage id (`fx_tabs`) can't be declared by a port | A renderer change (impl-4g3, separate PR); until it lands, `fx_tabs` is a **known missing id** (reported, not a parity failure), pending that PR | PI1 |
| 3 | A stepper's value is observed on no platform; on Windows MAUI's stepper is two buttons `<id>Minus` / `<id>Plus` with no `<id>` element | F9 on the stepper role is *not observed* everywhere; NC-range-stepper is covered by pixels; PI3a maps Windows' derived ids to the logical id, compared for presence and enabled state | §2.7 F9, PI3a, §5.3 |
| 4 | V-1 on iOS: page source median 731 ms, max 2.4 s, plus the JSON source for PI2 → a checkpoint ≈ 1.5 s median, ~5 s worst (run 49174787835) | iOS bound raised to 6 s | V-1 |
| 5 | Tapping a Button doesn't end editing on Mac Catalyst (the entry keeps focus) | Mac's `EndFocus` is a key press through Mac2 (Escape, else Tab); a V-7/V-8 sub-premise verifies the caret is gone in 10/10 captures | PX4.1, V-7 |
| 6 | D8 on hosted Mac (4 sessions, both orders): all three entries read `xyz` right after typing and `Xyz` after the correction lands, with identical native editing sequences | D8 closed as a capture-timing artifact; PF5 must wait for autocorrection to land | D8, Q-12, PF5 |

### 0.8 Revision 2.6 (page ids, confirmed by the orchestrator)

| # | Finding (5-1) | Decision | Where |
|---|---|---|---|
| 1 | On iOS and Mac Catalyst MAUI gives a page's AutomationId to its tab-bar item too, so every page id was an *ambiguous id* as an element (apple-runs, run 49194431096) | Page-type ids are **navigation subjects** (PI1a): not compared field by field; their presence is the navigation oracle's `pages` field, so a missing page id still fails (NC-missing-page-id); the headless tests cover the split on a recorded iOS source | PI1a, PO4, §5.3, §5.4 |

### 0.9 Revision 2.7 (5-1 implementation choices; no rule weakened)

| # | Choice | Why | Where |
|---|---|---|---|
| 1 | ParityFixture's negative controls are **selected at launch** (`PARITY_MUTANT`, `--mutant`, a `mutant` intent extra), applied to its XAML variant only, instead of one Release build per mutant | the fixture is its own original, so a launch switch gives the same observable difference with one build per platform instead of fifteen (V-13's `build-apple` budget); the switch lives in the fixture, never in the harness, so PC-pa6's "no production bypass" is untouched. Calculator and WeatherTwentyOne mutants stay patches built as the port | §5.3 |
| 2 | A negative control is **caught only when its target oracle fails** at some checkpoint; a non-zero exit for any other reason (a flow error, a checkpoint the port never reached, a session that didn't start) is *inconclusive* | a crash is not an oracle (headless test `OnlyTheTargetOracleCatches`) | §5.3, §9 item 4 |
| 3 | Flows carry a **diagnostic** flag: the fixture's `settle-control` (PC-st), its looping animation started by a button so the normal flows settle; diagnostic flows never enter calibration and run only when named | §4.1's corpus rule made mechanical | §4.1, §5.2 |
| 4 | ParityFixture grew a **Nav** tab (a `NavigationPage`/`NavigationStack` with two levels and a modal; NC-nav-back, NC-nav-pop, NC-nav-modal) and an **Extras** tab (an unkeyed list named by viewport slots, PI4.2, for NC-item-reorder) | V-10 and the slot rule need something to observe | §5.1 |
| 5 | The harness reinstalls each app per session (`enforceAppInstall`, PA4) | the original and a Calculator mutant share an id and version, so the drivers skipped the install and the "port" was the original (Android's NC-text "survived" twice that way) | PA4 |

### 0.10 Revision 2.8 (5-1 results after the pause; no rule weakened)

| # | Finding (5-1) | Change | Where |
|---|---|---|---|
| 1 | NC-role and NC-role-alias survived on Windows and Android: no role cell was ever in the observability matrix, so the role oracle compared nothing (run 53173525539) | The role is the source's own element type on every driver and needs no V-2 flip: every element record carries it. An element whose role differs between the apps reports the role alone; its other fields are not comparable across roles and are not reported as harness errors. Headless test on the recorded Windows source | PO5, §5.4 |
| 2 | PO4's chrome fields were `not observed` everywhere, so NC-nav-back (Windows, Android) and NC-nav-modal (Windows) could not be caught | V-10 on Windows and Android: **title** (the command bar's title text / the app bar's toolbar TextView), **back** (`NavigationViewBackButton` / the toolbar's "Navigate up" button), **tab** (the selected `NavigationViewItem`, one `SelectionItem.IsSelected` read / the selected item of the top or bottom tabs by `content-desc`); **modal depth has no trace** in either tree (a modal replaces the window's content) and stays `not observed`, reported in coverage; NC-nav-modal is caught there by title, back and tab. Windows: all three NC-nav caught (run 53179472509). Apple: from the nav flow's recorded sources | PO4, §5.3, V-10 |
| 3 | NC-range-stepper (1 → 2) was 0 px on Windows: no platform shows a stepper's value | The mutant starts the stepper at its **minimum**, where the disabled minus is visible (caught, 862 px, Windows); an **interior stepper value change is uncovered on every platform**, a standing coverage record | §5.3 |
| 4 | V-5 on Windows: the system alert (a `ServiceNotification` message box from another process) was shown 10/10 but never took the foreground, so the foreground detector saw it 0/10 (run 53171677888) | V-5's own fail branch: the Windows detector also reports any visible, uncloaked window of another process above the app's in z-order and over its visible frame. Re-measured: alert 10/10, foreground 10/10, clean 10/10 nothing (run 53177356863) | PR3, V-5 |
| 5 | The port can't declare the TabbedPage's id until PR #40 (`fx_tabs`, known missing); on Android that id surfaces as a **page** id, so every checkpoint failed on `pages` | A known-missing id excuses a page id only when it is the whole `pages` difference; anything else in `pages` still fails; a port that now declares it makes the entry stale (headless test) | PI3a, PI1a |
| 6 | MAUI doesn't carry a Shell `Tab`'s AutomationId onto Android's bottom-navigation item (WeatherTwentyOne, run 53176329519) | Flows get a **Tab(title)** chrome step, like Back: the platform's own tab item by its title. The Tab ids stay in the manifest and are compared where they surface | PF2 |
| 7 | Calibration exited 0 with a flow that failed in all ten sessions (WeatherTwentyOne's favorites) | A calibration counts only when every flow finished in every session; flow errors are listed in `calibration.json` and fail it | §4, V-14 |
| 8 | V-12 on Windows: `Set-Date` read back the target, but the app launched after it rendered the real hour and the runner's clock ended 8 h ahead (the VM's time sync undid the move; run 53179472509) | Windows takes V-12 (1)'s `tzutil` route: a fixed-offset, no-DST system zone per offset, restored after the run. Android's `persist.sys.timezone` route rendered the target hour in both apps (run 53176329519) | V-12 |

### 0.11 Revision 2.9 (V-9 on Windows; no rule weakened)

| # | Finding (5-1) | Change | Where |
|---|---|---|---|
| 1 | WinUI draws the initially focused element's focus rectangle only when the desktop's last input was the keyboard, and that varied between sessions: WeatherTwentyOne's Home flyout item had it in some launches and not others (PC port vs original, 804 px; all ten calibration captures with it in run 53179472509, without it in run 53189383136) | **PR4a. Windows input normalization:** before every launch the harness moves the mouse one pixel and back, so the rectangle is never drawn (Calculator 12/12 and WeatherTwentyOne 12/12 sessions, run 53195489938); a Shift tap instead drew it in every session (run 53191956541), kept as a measurement switch only. Both apps get the same normalization | PR4, V-9 |
| 2 | V-9 measured on Calculator and WeatherTwentyOne (runs 53191956541, 53195489938): client 1024 × 688 at (8, 40) in every capture; ten launches 0 px apart on all eight Calculator checkpoints; NC-offset-win (26,791 px) and NC-chrome-win (46,256 px) caught | V-9 **passes** with PR4a | V-9 |
| 3 | V-15 on Android: `cmd uimode night` changes only text colours (MAUI's activity handles the uiMode change itself; the page background keeps its light colour), 10/10 stable — and ParityFixture's XAML and Reactor direct variants respond **differently** (XAML: the entry text turns white; direct: the labels turn white and the button text black) | A renderer finding, filed with the evidence (run 53174419925), not a harness change; Android's theme flows compare what the switch shows (**superseded by §0.16 and §0.17**: a runtime-switch artifact — `SetTheme` relaunches, and launch-in-dark parity is what's compared; the direct entry is a Reactor bug) | V-15 |

### 0.12 Revision 3.0 (the rev 2.5 → 2.9 diff review: S1–S4 and the non-blocking items)

| # | Finding | Change | Where |
|---|---|---|---|
| S1 | On Apple `pages` held every tab's id whichever page showed, so removing only the content page's id (its tab alias kept) could pass; `pages` bypassed identifier authenticity | `pages` is now the **current content page(s)**: manifest page ids on nodes **outside the tab bar**, authentic only (an iOS label fallback never counts; with the JSON source's identifier set, an id no element genuinely carries doesn't either). A new field **`tabs`** holds the tab bar's manifest ids. Controls (headless, on the recorded iOS identity source): the content id removed with its tab alias kept fails `pages`; a page id present only as a label fallback is rejected. V-10 per field on iOS and Mac is recorded in §9.6 | PI1a, PO4, §5.4, V-10 |
| S2 | The chrome steps had no contract | PF2/PF3: **`Tab(title)`** — the one exception to id-only addressing, for chrome MAUI doesn't give an id; exactly one item must carry the title, none or several fails the step. **`Flyout(index, itemId, pageId)`** — the template id where the platform exposes it (unique), else the platform's n-th item (Windows); the step **fails unless `pageId` becomes the validated current page**. **`WaitForPage(pageId?)`** — waits on the validated current page (`pages`): for the named page, or without one for a page different from the one before the last navigating step; **a timeout fails the step**. A failed step stops the flow and captures its next checkpoint as the app stands, so the oracles still compare where the port went (a navigation mutant fails navigation there); the flow error stands | PF2, PF3 |
| S3 | Android V-7's failure wasn't recorded; Android's `EndFocus` was unproven; NC-input-style on Android was unstated | V-7 Android **failed** (run 53174419925: caret and handle 53 × 112 px in 18/20 series, the whole screen in 2/20); the fail branch applies (PX4.1), accepted by the owner. New Android sub-premise: an `EndFocus` route (a tap on a neutral element, `mobile: hideKeyboard`, or both) ends editing with the caret gone 10/10. NC-input-style is caught on Android on the **unfocused** checkpoint (fields/initial, 105,768 px, run 53187234539); kept-focus appearance is **unvalidated** on Android (a named coverage loss) | V-7, PX4.1, §5.3, §11 |
| S4 | Coverage losses were scattered in notes | **Named coverage losses** (`parity/coverage-losses.json`) are first-class entries in every consolidated report's coverage section: the interior stepper value (its control NC-range-stepper-interior stays *Uncovered*, apart from the caught boundary mutant), Android kept-focus captures, modal depth, the Apple accessibility hint, the Windows launch focus visual (PR4a). The negative controls' verdicts are merged into the consolidated report | §11, §5.3 |
| a | The V-5 detector's rule wasn't in the rules | PK3: top-level windows of other processes only; a window of the app's own process is behaviour (an assertion path, never dismissed); checked **before the source and after the screenshot** at every observation; a sighting is an error of that checkpoint, retried only when PK1's allowlist names it (the runner agent's prompt) | PK3, V-5 |
| b | PO7 on Windows | F10 on Windows from the source's `HasKeyboardfocus`: the focused manifest element or none, so a port that focuses another control at launch fails PO7 (headless test); V-2's Windows F10 flip to be measured in the next Windows premises run. `report --gate` fails a leg that ran with the measurement-only Shift tap | PO7, PR4a |
| f | V-12 still named `Set-Date` | Struck on Windows (run 53179472509: the VM's time sync undid it and left the runner 8 h ahead); `tzutil` only, and the job restores the runner's zone in an always-run step | V-12 |
| g | Ports and Android theme | §10.2: a port gives a stepper's bound value label an id (the stepper's value is otherwise uncovered); Android's `SetTheme` covers launching in dark by switching `uimode` and relaunching | §10.2, PF3 |

### 0.13 Revision 3.1 (the rev 3.0 diff check: H1–H6 and the minors — enforcement, not design)

| # | Gap (rev 3.0) | Change | Where |
|---|---|---|---|
| H1 | A failed flow could pass the merged report and the gate: failures were notes, and the gate step's `|| echo` swallowed the exit | Every run writes **structured flow failures** (a flow defect on the original, a port error, a navigation divergence, a checkpoint not reached, an unsettled capture, a skipped step, a stale known-missing entry) and its matrix cell; the merge and the gate **fail on any of them and on any Failed cell**, in both modes; the merge job's exit is the gate's (no `|| echo`). Headless: every checkpoint present and passing but a step failed (or a flow error after the last checkpoint, or a Failed cell) → fails | §11, §9, PK5 |
| H2 | The capture after a failed step could count as a reached checkpoint | Only a **validated navigation divergence** (a navigating step that arrived on a validated page other than the one it names) captures the flow's next checkpoint, marked **diagnostic**: compared, never *reached*, never passing, evidence for the navigation oracle alone; every other failure (an action, a session, a checkpoint itself) captures nothing and leaves the control *Inconclusive*. Control: **NC-noop-action** (navigation unchanged, the flow's action fails) must stay *Inconclusive*; headless: a diagnostic capture failing text is *Inconclusive* | PF3, §5.3 |
| H3 | The Mac dialog retry could hide an app-requested prompt | The detector records each dialog's **text**; the allowlist signature and the watcher both require the runner agent's requester text (`hosted-compute-`, S11): a UserNotificationCenter dialog naming the app is an **assertion** (headless test); the watcher's answers are ledgered into the report (PK5); the app must be **alive** before a retry; the **assertion flag persists** across attempts — an attempt with a failed expectation, an unsettled capture, or (on the port) a difference in what it already captured is never retried | PK3, PK4, PK5 |
| H4 | The gate didn't check the control set | Gate mode checks, per expected app × platform, **every applicable mutant exactly once, as required** (missing, duplicate, undeclared, none run, wrong outcome — *Caught*, *Uncovered* where a coverage loss names it, or the declared expectation), and fails when `parity/coverage-losses.json` is missing | §9 item 4, §11 |
| H5 | *Unsettled* was a note; unsupported steps were silent coverage; PF3 claimed Android `SetTheme` | An unsettled capture **fails its checkpoint** (and calibration); an unsupported step is a `skipped-step` flow failure the gate rejects unless `parity/skip-inventory.json` names it (app, platform, flow, step, reason); `SetTheme` is implemented on Android (`uimode`, then the app terminated and activated) and iOS (`mobile: setAppearance`); on Windows and Mac Catalyst it is a skipped step | PF3, PF5 |
| H6 | ParityFixture's evidence was a Debug build | Every gate leg builds ParityFixture, the originals and their mutants in **Release** (P-11); each report records both apps' configuration and gate mode rejects anything but Release | PA5, §9 |
| minor | `WaitForPage` validated pages without the identifier set; Android `EndFocus` | `WaitForPage` computes the current page exactly as the observer does (on iOS with the JSON source's identifier set); Android `EndFocus` taps the neutral element and hides the keyboard until V-7's Android sub-premise selects its route | PF2, V-7 |

### 0.14 Revision 3.2 (the rev 3.1 diff check: J1–J4 and the non-blocking items)

| # | Gap (rev 3.1) | Change | Where |
|---|---|---|---|
| J1 | A port's failed `Expect` was a note: a mid-flow failure followed by an equal final checkpoint passed | Every port expectation failure is a structured failure (`expectation`), whatever the checkpoints after it show; the original's stays a flow defect (PF7). Headless regression: an intermediate port expectation failure with a passing final checkpoint fails the merge and the gate | PF7, §11 |
| J2 | A retry could erase a pixel-only failure | A retry is allowed only when **every enabled oracle, pixels included** (judged with the run's thresholds), passes on the captures the attempt completed; otherwise the attempt is the flow's result. Headless: a pixel mismatch, then an allowlisted sighting → no retry, and the port error stands | PK4 |
| J3 | A missing `mutants.json` dropped an app's control obligation | The control registries of ParityFixture, Calculator and WeatherTwentyOne are **required**: gate mode loads each through one loader, and a missing or empty registry, or a mandatory app absent from `--expect`, fails (tested through the loader, on the repository and on a bare directory) | §9 item 4 |
| J4 | `SetTheme` could silently no-op or persist into the next flow | The switch's command must exit 0 and its **read-back must show the theme** (Android `cmd uimode night`, the simulator's `simctl ui … appearance`), else the step fails; **light is applied and read back before every launch and at teardown** (PR1), in `run` and `calibrate`; the launch theme is in every report's fingerprint. Headless: a failing command, a switch that doesn't take, and a theme left from the previous flow | PF3, PR1, PX7 |
| n-b | Inventoried skips; the Mac detector; renderer-variant legs; NC-noop-action | An inventoried skip needs an **approver** (PO10), doesn't fail its cell and is listed under coverage; the Mac detector leaves out the app's own windows (an in-app alert is behaviour); the **renderer-variant legs** (ParityFixture XAML vs direct / Controls) are **characterization**: their differences are renderer findings for the backlog, listed and counted in the report, never a verdict, and excluded from the gate's worst exit; NC-noop-action must be Inconclusive **because of a port error** (`expectFailure`), else `InconclusiveOtherCause` | PF3, PK3, §11, §5.3 |

### 0.15 Revision 3.3 (the rev 3.2 diff check: K1–K2 and two fixes)

| # | Gap (rev 3.2) | Change | Where |
|---|---|---|---|
| K1 | The gate accepted legs whose pixels were never judged: every CI leg ran `--pixels measure`, missing pixel evidence counted as passed, and the profile was a constant | Every report records its **pixel mode** (`judged`, `measure`, `uncalibrated`, `unversioned`, `off`), its own **capture profile** (the hard fields the harness collects the same way in `run` and `calibrate`, with the capture size, launch theme and configuration), and the **thresholds' source** (the book, the entry's profile and calibration run). A run looks its thresholds up by its own profile in a thresholds book (`--thresholds-book`; the reviewed copy is `parity/thresholds.json`). Gate mode rejects a gated leg that isn't `judged`, whose thresholds are another profile's, that records no calibration run, or with a checkpoint lacking pixel evidence — so **until calibration exists the gate fails for exactly this reason**. A new `thresholds` mode derives each profile's thresholds from every calibration of that profile (the control apps sharing it are one corpus, §4.1), and a `[calibrate]` CI job appends them to the `parity-calibration` branch. A `[gate]` run judges with the book; other runs measure | PX7, §4.6, §9, §11 |
| K2 | NC-noop-action accepted missing evidence, and a session or theme failure read as a port error | A control's verdict comes only from a **fresh report** of this run and this mutant (the report dir is cleared first; the header's date and `portMutant`/`portApp` are checked); an expected-Inconclusive control must show its declared **kind, step and cause** (`expectFailure: {kind, step, cause}`), else `InconclusiveOtherCause`. Session and theme failures are their own kinds (`session`, `theme`) with their causes; every step failure records its step label (`3:WaitFor(fx_push)`) and cause | §5.3, PF3 |
| fixes | J4's exit case; approved skips | A theme switch whose command fails is rejected even when the device already reads the theme (test); an approved, inventoried skip doesn't make a control's run unclean | PF3, §5.3 |

### 0.16 Revision 3.4 (V-15 on Android: impl-4f3's characterization and the orchestrator's decisions)

impl-4f3 compared ParityFixture's Android night-mode behaviour (§0.11 #3) against plain MAUI. The three observations
split three ways:

| # | Observation (Android, `cmd uimode night yes`) | Decision | Where |
|---|---|---|---|
| 1 | The page background stays white | **Plain MAUI behaviour, a platform characteristic:** MAUI's activity handles the uiMode change itself and nothing re-reads the window background. Default-coloured text can end up white on white — plain MAUI's `Entry` included. Both apps show it, so it compares equal; it's recorded, not excused | §2 (this row), V-15 |
| 2 | Labels turn white and button text inverts | Recorded in 3.4 as a standing intentional difference (spec 905 §2.9) with a pixel colour-only excuse; **withdrawn in rev 3.5** (§0.17): the excuse was unsafe, and the observation is a runtime-switch artifact, which the harness no longer exercises | §0.17 |
| 3 | The direct `Entry` keeps its light-theme text colour | **A Reactor bug**, fixed by the upcoming PR from `maui/fix-android-theme`. Until it lands, a **known renderer finding** on the XAML-vs-direct characterization leg (rev 3.2: never a verdict) | §11 renderer findings |
| 4 | There was no gated dark checkpoint | ParityFixture gets a `theme` flow (light → **dark** → light) declared for Android and iOS (PF1's new `Platforms`); elsewhere it isn't run or expected by the merge (rev 3.5: an inventoried, approved skip) | PF1, §9 V-15 |
| 5 | Devices (orchestrator, 2027-01-01) | This Mac's `emulator-5560` is a new AVD on API 35 (API 36 crashes on the Maps key); the standard iPhone is now the iPhone 18 Pro simulator `6B8971B9`. The ids in §2 are the historical evidence's and stay as they were | PR6 |

iOS follows the theme fully and identically in all three variants, so V-15 passes there with no record.

### 0.17 Revision 3.5 (the rev 3.3/3.4 diff check: PO10a withdrawn, G4, and two reviewer items)

Both families found K1 and K2 resolved, and PO10a's glyph-colour excuse unsafe: invisible text failed open; an added
stroke was excused through a background-valued inferred text colour (G1); the ±0.25 coverage allowance hid thin
strokes (G2); role equality wasn't enforced (G3); excused pixels still counted in the mean delta (G5). The
orchestrator's decision supersedes the approval of §0.16 #2:

| # | Finding | Change | Where |
|---|---|---|---|
| P1 | PO10a (G1, G2, G3, G5, invisible text) | **Removed entirely:** the colour-only comparison, the standing record, `parity/differences.json` and PO10a's text. No excuse exists for Android's dark theme | PO10, §5.4, §11 |
| P2 | What the white background was | A **runtime-switch artifact**: `SetTheme` relaunches the app in the target theme, on Android and now on iOS too (`mobile: terminateApp`/`activateApp`), so both apps are compared **as launched in that theme**. ParityFixture's `theme` flow measures launch-in-dark parity of the XAML, direct and Controls variants on Android and iOS, pixels and text; if they match, V-15 on Android closes with no excuse; if they differ, the evidence goes to the orchestrator before any new mechanism | PF3, V-15 |
| P3 | The runtime switch | A **named coverage loss**, `loss:runtime-theme-switch` (Android, iOS): the harness doesn't exercise a theme switch without a relaunch. Reactor's runtime-switch behaviour (white-on-white labels after Android's night switch) is a renderer defect, fixed in the renderer by impl-4f3 with device fixtures: spec 905 §2.9's repair must also make the page background follow the theme | `parity/coverage-losses.json`, §11 |
| G4 | With a thresholds book, the profile — and so the thresholds — was resolved only at comparison time, after the port's first retry decision, which then judged no pixels | `RunPixels` resolves the profile and the book's thresholds from the **original's first capture, before the port runs**; a headless regression goes through `ThresholdsBook.Load`: before resolving, a pixel-only mismatch can't block a retry (the control), after it, it does | K1, PK4, §5.4 |
| r1 | Exceptions should say where they applied | Every applied approved difference reports its **flow, checkpoint and element** (`DifferenceRegistry.Result.Applied`, the report's *applied at* column) | PO10, §11 |
| r3 | SetTheme's relaunch dropped the launch configuration (found on device, run 53220181446) | A bare `activateApp` started ParityFixture without its variant and mutant, so the direct and Controls legs' dark checkpoints showed the XAML variant (the stale known-missing `fx_tabs` gave it away). The relaunch now carries the session's launch configuration: Android `mobile: startActivity` with the current activity and the variant/mutant extras, iOS `mobile: launchApp` with the environment. **NC-theme-dark** (Android, iOS; pixels): `fx_status` red only when the app launched dark — V-15's theme mutant, and the control that the relaunch kept both the theme and the configuration | PF3, §5.3, V-15 |
| r4 | Partial calibration runs overwrote a profile (found on the branch: runs 53210097334, 53220181446 recorded Android's profile from ParityFixture alone) | The `thresholds` mode records a profile only when its corpus has **all three control apps** (§4.1); an incomplete one is reported and left out (test) | §4.1, §4.6 |
| r2 | Platform-restricted flows bypassed approval | A flow not run on a platform (PF1's `Platforms`) is a **skipped step named `Flow`**: it fails unless `parity/skip-inventory.json` names it (app, platform, flow, `Flow`) with an approver, and is then listed under coverage. The `theme` flow's Windows and Mac Catalyst entries (fixture and its two variants) are proposed, **awaiting approval** | PF1, PF3 |

### 0.18 Revision 3.6 (the orchestrator's decisions on rev 3.5's results; 5-1 fixes)

| # | Finding | Change | Where |
|---|---|---|---|
| 1 | The theme flow's Windows and Mac Catalyst skips were proposed for approval | **Not approved; launch-in-dark tried first**, the same relaunch model as Android and iOS. On a **CI runner only** (`CI=true` or `GITHUB_ACTIONS=true`; never a developer machine, where it is the user's own setting): Windows sets `HKCU\…\Themes\Personalize\AppsUseLightTheme` (`reg add`, read back with `reg query`), Mac Catalyst `defaults write -g AppleInterfaceStyle Dark` (light: `defaults delete`, read back with `defaults read`). Light is applied and read back before every launch and at teardown (PR1). The relaunch is a new session on Windows (WinCore attaches to a window) and Mac2's `macos: terminateApp`/`launchApp` with the environment on Mac. NC-theme-dark now runs on all four platforms as the positive control that the app really rendered dark. A platform that still can't gets an approved skip as `loss:theme-<platform>` with its evidence | PF3, PR1, V-15 |
| 2 | WeatherTwentyOne's Favourites are empty in the original on iOS and Mac | Accepted as the named loss **`loss:w21-favourites-apple`**; WeatherTwentyOne's NC-item-missing is required Uncovered there. ParityFixture carries the control on every platform: a new **`list`** flow (the keyed list's viewport) and **NC-item-missing** (the first keyed item left out), required **Caught on all four platforms**. Likely cause, recorded in the loss: the original's CollectionView sits in a VerticalStackLayout inside a ScrollView, where MAUI's Apple CollectionView gets no height | §5.3, `parity/coverage-losses.json` |
| 3 | Mac Catalyst evidence (run 53224664399) | System Events' empty "frontmost" answer is asked again (then a detector error, never a foreign window); every Mac session's window is set to one frame (PX1); the Mac accessibility heading is the named loss `loss:a11y-heading-mac` (§2.7 anticipated it) | PK3, PX1, §2.7 |
| 5 | The clock fixture was per run, not per launch (V-12 says per launch) | WeatherTwentyOne's iOS calibration spanned two hours under one zone, and "Next 24 Hours" moved on in 6 of 10 sessions (3,609 px, run 53244691588). The offset is now recomputed before every session (`DeviceClock.PerLaunch`): iOS and Mac Catalyst take it as the launch's `TZ`; Android and Windows set it on the device when it changes and restore the first zone found at the end | V-12 |
| 6 | (the luminance check superseded by rev 3.7's theme sentinels, §0.19) Mac Catalyst's `defaults write -g AppleInterfaceStyle Dark` read back Dark, but the relaunched app rendered **light** (run 53247985791); NC-theme-dark only read as caught through a window-size mismatch | Mac's theme is set through System Events' appearance preferences (`dark mode`), read back the same way; **after a SetTheme every checkpoint must render in that theme** by its median luminance (dark < 96, light > 160) or it's a failed expectation (a flow defect on the original) — the pixel check the orchestrator asked for; the Mac window is set to 1024 × 640 (677 couldn't be reached from a 674 launch) and a frame that doesn't take fails the session | PF3, PX1, V-15 |
| 7 | Windows (run 53244691588) | **Launch-in-dark works:** XAML vs direct and vs Controls 0 px on `theme/dark`, NC-theme-dark caught (152 px). ParityFixture's list differed 442 px from itself (the ScrollViewer's indicator under the resting pointer): Windows parks the pointer in the screen's corner after every click (PR4a) | PR4a, V-15 |
| 8 | iOS's calibration could never record a profile: every tab-bar checkpoint was unstable at tolerance 0 (262 px at Δ2, 52 px at Δ1, run 53244691588) | **The orchestrator's decision (a), with guards:** §4.2 judges stability at the stability tolerance (the smallest ≤ the cap at which 99 % of all pairs are identical), the cap lowered from 16 to **3** so tolerance can't quietly grow (noise that needs more stays unstable); what the tolerance absorbs is recorded per checkpoint and shown in the reports; every pixel-only control is re-judged at the calibrated thresholds with its margin, and one that isn't caught fails the profile (§4.3a). Headless: stability at the capped tolerance, the Δ8 blob above the cap unstable, the control re-judgement (each mutation-checked) | §4.1–§4.3a, PX7 |
| 4 | CI mechanics found on the way | The Apple matrix variable `PLATFORM` became MSBuild's `Platform` (outputs under `bin/mac/Release/`): renamed; a profile is recorded only from a corpus with all three control apps (§4.1); NC-noop-action's push button gets its mutant id at creation (MAUI sets an AutomationId once); an unsettled capture names where the pixels kept changing and keeps its last two frames; every structured flow failure is also printed to the log | §4.1, PF5, §6 |

### 0.19 Revision 3.7 (the rev 3.4 → 3.6 diff check)

Both families requested changes; the orchestrator's decisions:

| # | Finding | Change | Where |
|---|---|---|---|
| 1 | **Clock** (both, blocking): `_restore ??= Set(…)` set the Android/Windows zone only once; no read-back; only the hour was validated (UTC 19:59 → −9 and 20:01 → +14 reach 10h on different dates); a relaunch reused a stale `TZ` | `ClockSession` (Core, injectable clock and device): before **every launch and relaunch** it picks, among the offsets in −12…+14 that reach the target hour, the one on the run's **date and hour bucket** (the first launch's); none → the launch fails (`clock`); on a device the zone is set at every change and **read back** (`getprop`, `tzutil /g`), a zone that doesn't take fails; the first zone found is restored. Tests cross an hour and a date boundary (mutation-checked) | V-12, PF3 |
| 2 | **§4.3a** (both, blocking): missing or other-profile control reports were skipped; only an empty set failed; unreached or unsettled evidence was re-judged | The expected pixel controls come from the registries, exactly; each must be present once, of this profile, reached and settled; anything else fails the profile (tests: missing, duplicated, other profile, unsettled, unreached, not caught) | §4.3a |
| 3 | **Theme oracle** (both): rev 3.6's absolute cut-offs passed a theme-invariant dark screen and failed a mid-grey themed one | **Theme sentinels**, declared per app, validated at calibration (§4.3b), judged against the pre-switch capture in the expected direction by half the calibrated minimum; no validated sentinel → named theme-invariant coverage. Tests: the theme-invariant dark screen fails, the mid-grey themed screen passes, an unvalidated sentinel is invariant | PF3, §4.3b |
| 4 | Calibration ignored the original's failed expectations (both) | Every failed expectation (and error, unsettled capture, skipped step) is a calibration flow error (`FlowEvaluation.CalibrationErrors`, tested) | §4.3c |
| 5 | A relaunch's variant wasn't verified (Claude) | ParityFixture reports its variant and mutant on a hidden, id'd, text-less label (`parity_launch`, kept out of the manifest); the harness verifies it after every launch and relaunch (`launch` failure on a mismatch); not applicable to an original app | PF3 |
| 6 | Minors | A control margin under the ladder's 4× is flagged; `loss:runtime-theme-switch` covers all four platforms; PF3's desktop wording | §4.3a, `parity/coverage-losses.json`, PF3 |

### 0.20 Revision 3.8 (the rev 3.7 diff check)

Both families requested changes on the clock and sentinel work; the orchestrator's decisions:

| # | Finding | Change | Where |
|---|---|---|---|
| 1 | A missing sentinel reading (`WebDriverException`, not found, no screenshot) fell to theme-invariant coverage and passed; the port's was never judged (Claude N1/N4, gpt P1) | The book records, per sentinel, the **checkpoints where calibration validated it**; there it is obligated, and a missing reading fails, on either side; theme-invariant only where nothing was validated, reported for both sides. Tests: a miss where validated fails (with its reason), where never validated is invariant | PF3, §4.3b |
| 2 | The sentinel was a text label's whole screenshot: content could fake a theme move (gpt P2) | ParityFixture's sentinel is `parity_surface`, an ink-free label; calibration validates a sentinel only on a **uniform** region (≥ 95 % within Δ8 of its median, both themes), and runs require the same; a duplicated or missing sentinel id is refused. Control: content that changes without a theme change neither validates nor passes (tested) | §4.3b |
| 3 | The sentinel verdict came after the retries (gpt P3) | It is part of the assertion state before every retry decision (`FlowEvaluation.AssertionObserved`); regression: a sentinel failure followed by a sighting is never retried | PK4 |
| 4 | Launch verification depended on the variant flag and a Launch step (Claude N3, gpt P4) | By fixture identity (bundle id), defaults xaml/none, at the start of every run and after every relaunch (tested, including mutant-only) | PF3 |
| 5 | The clock bucket was proven before a long session or WDA start (gpt P5) | `ClockSession.Check` once the session is ready and at every capture; outside the bucket a `clock` failure, retried as infrastructure only without an observed assertion (tests: a fake clock crossing the hour during session creation; the retry rule) | V-12, PK4 |
| 6a | The harness's ids matched ParityFixture's bound-key format `fx_{0}` and were compared (run 53271997980: XAML vs direct failed on the launch label's text) | Renamed `parity_launch` and `parity_surface`, outside the fixture's id formats, so never compared | PF3 |
| 6 | §4.3a counted a control's reports across all profiles before filtering (Claude N2) | Filtered by profile first, then exactly one (tested with the same control on two profiles) | §4.3a |

### 0.21 Revision 3.9 (the rev 3.8 diff check)

Both families confirmed rev 3.8's obligations, retries, identity and the rename; the remaining items:

| # | Finding | Change | Where |
|---|---|---|---|
| 1 | The sentinel sat below the fold (the last of ~20 controls in a ScrollView) or under a tab bar; a clipped or 1-px sample is uniform by construction, and a band under the chrome follows its theme (Claude S1, gpt R38-1) | `parity_surface` (and `parity_launch`) move to the top of the fields page, right after the heading, in every variant. `SentinelRegion.Check`: a reading counts only when the screenshot is the element's whole bounds at a device scale (1–3), the bounds are inside the visible content area and overlap no chrome (Android: the app bar, tabs and `mobile: getSystemBars`; iOS: tab, navigation and tool bars and `mobile: deviceScreenInfo`'s status bar; Mac: the window and its bars; Windows: the window, title bar and tabs), and the sample is ≥ 24 px high, ≥ ½ the area's width and ≥ 2,000 px; bounds and sample size recorded with each reading. Tests: a 2×2 sample, a clipped one, one past the edge, one under the tab bar and under the status bar (mutation-checked) | PF3, §4.3b |
| 2 | The clock was checked before a capture only (gpt R38-2, Claude) | `ClockBracket.Capture`: checked before the settle and after the source and screenshot; the capture is kept only when both pass. Test: the fake clock crosses the hour during the settle (mutation-checked) | V-12 |
| 3 | The §4.6 authority check didn't cover the sentinel records (gpt R38-3) | `BookMatchesBranch` compares every sentinel record — the set, the minima and the validated checkpoints. Tests: a changed minimum, a removed checkpoint, a missing record (mutation-checked) | §4.6 |
| 4 | Minors | "This is ParityFixture" also from its flows assembly (`[assembly: ParityFixtureFlows]`), so `--bundle` can't skip the launch check; `Restore` reads the zone back (both tested) | PF3, V-12 |

The real regions on all four drivers (bounds and sample sizes) are characterized by the next device runs (§0.21 follow-up).

### 0.22 Revision 3.10 (the rev 3.9 diff check)

Claude approved pending evidence; gpt requested changes. Both confirmed the clock bracket, the authority check and the
minors. The orchestrator's decisions:

| # | Finding | Change | Where |
|---|---|---|---|
| 1 | The scale was inferred from the screenshot under judgement, so a wrong-scale capture passed (gpt R39-1) | The platform's scale, independently: iOS `deviceScreenInfo`, Mac `NSScreen.backingScaleFactor`, Windows `GetDpiForSystem()/96`, Android 1 (UiAutomator2's bounds are physical pixels); the screenshot must equal bounds × scale within ±1 px; unknown → a miss. Tests: a wrong integer scale, fractional clipping (2 px short), an unknown scale (mutation-checked) | PF3 |
| 2 | Chrome extraction: Windows' selector missed the real tabs (`TabItem`, the full class name) and the command bar; no Mac title bar; only synthetic tests (gpt R39-2, Claude) | `Chrome.Extract` from the page source, per driver (PF3's list), tested against **recorded sources**: Android (`android-nav-level1.xml`), iOS (`ios-nav-level1.xml`, the full-window Toolbar excluded), Mac Catalyst (ParityFixture's recorded fields page: the 31-pt title bar, the tab bar), Windows (`windows-nav-level1.xml`: AppTitle's row, the tabs' row, the command bar's row) — the old Windows selector fails its test | PF3 |
| 3 | Missing system-bar metadata was silently "no chrome" (both) | Android `getSystemBars` must describe both bars, iOS `deviceScreenInfo` the status bar and the scale; missing or malformed → a miss (tested) | PF3 |
| 4 | Characterization (run 53282773000): iOS and Mac Catalyst never found `parity_launch` — XCUITest leaves a zero-height element out of the tree (probe on the iPhone 18 Pro simulator: found at height 2, label = the configuration) | `parity_launch` is 2 high in every variant (nothing drawn) | PF3, fixture |
| 5 | Characterization: the launch checks' lines in the report's notes made NC-range-stepper-interior Inconclusive instead of its required Uncovered (a control reads notes as an unclean run) | what a run measured — sentinel readings, their regions, the launch checks — goes to the header's `evidence`, never `notes` | §6 |
| 6 | Characterization: Mac PX1 read an empty answer from an `osascript` that had answered (a timed `WaitForExit` doesn't drain redirected output) | the output is drained; the window frame is asked again for up to 10 s until it is the target | PX1 |
| 7 | The launch check's positive control (superseded by rev 3.11's registered NC-launch-config, §0.23) | every fixture leg runs `fields` with the port expected as a variant that doesn't exist (`--control-launch-mismatch`); it must fail as `launch` (Windows and Android: it does, run 53282773000) | §5.3 |
| 8 | Characterization (run 53300938602): Mac Catalyst's hosted runner is 1× and Catalyst scales the page, so the 32-pt sentinel sampled **26 px** high — 2 px above the 24-px minimum | `parity_surface` is 48 high in every variant | PF3, fixture |
| 9 | Characterization (run 53282773000): WeatherTwentyOne's iOS home took 46–92 s per XCUITest source (the app never goes idle), so PF5's 10-s settle could never see two reads | iOS sessions set `waitForIdleTimeout` 0 — the harness's settle, not XCUITest's idle wait, decides stability; an original's flow defect keeps the runner's notes | PF5 |

The device evidence (every platform × variant × theme: bounds, sample, scale, content area, chrome, gap, system bars,
uniformity, medians, minimum move, book checkpoints, `parity_launch` incl. after relaunch and a mismatch control)
follows from the characterization run.

### 0.23 Revision 3.11 (the rev 3.10 diff check)

Both families confirmed R39-1–R39-3 and the chrome gaps resolved, scale 1 on Android correct, and iOS's idle timeout 0
no fail path; each requested one narrow change. The orchestrator's decisions:

| # | Finding | Change | Where |
|---|---|---|---|
| 1 | The cell's verdict was computed before the clock zone's restore, so a failed restore left the matrix Passed and the exit 0 (gpt R310-1) | `RunVerdict.Finish`: every teardown step first (the launch theme, the status bar, the clock zone; each that throws is a `<teardown>` failure of its kind, and every step runs), then the verdict and the exit code. Tests: every checkpoint passed and the restore fails → Failed, exit ≠ 0; a clean teardown passes; every step runs after one throws (the old order mutation-checked) | §6 |
| 2 | The launch check's control (rev 3.10) was only logged, so a `VerifyLaunch` that always passed went unnoticed; and its report merged as a fixture leg (a `launch` failure, duplicate `fields` checkpoints, its exit in `worst`), so `[gate]` could never pass (Claude G1) | A **registered fixture control**, **NC-launch-config**: a launch-selected mutant whose `parity_launch` reports the fixture unmutated; `expect: Inconclusive`, `expectFailure: { kind: launch, step: VerifyLaunch(parity_launch), cause: launch }` — the start-of-run check is now a step label of its own. It runs under `controls/`, so H4 requires it once per platform and K2 its fresh `launch` cause. The ad-hoc runs and their logging are removed from `parity.yml`, `android-fixture-run.sh` and `apple-app-run.sh`. Tests over the real registry: registered on all four platforms; a run whose check passed (Survived) or failed for another cause (InconclusiveOtherCause) isn't as required; the merged gate fails when it is missing or any outcome but Inconclusive | §5.3 |
| 3 | Android's content area was the source's root: 2400 at a launch, 2201 after a relaunch (the app's window) — safe, but wrong (Claude) | The display, from `mobile: deviceInfo`'s `realDisplaySize`, at a launch and a relaunch alike; missing or malformed is a miss (tested) | PF3 |
| 4 | Calibration (run 53327281615): Windows' Calculator and WeatherTwentyOne legs passed no `--bundle`, so the harness defaulted to ParityFixture's id and verified a launch they don't report (every flow: missing `parity_launch`) — rev 3.9's bundle rule, first exercised on Windows apps here | ParityFixture's id is the default **only for ParityFixture's flows**; another app must name its own (`--bundle`, required off Windows); Windows' app legs pass their `applicationId` (tested) | PF3 |
| 6 | Calibration (run 53334991257): the thresholds job (Linux) read every Windows control's evidence as missing — a report written on Windows names it `theme\original\dark.png` — so §4.3a left the Windows profile out | evidence paths are written with `/` and read with either separator (tested) | §4.3a |
| 9 | The Android profile was left out (run 53327281615): Calculator's `nine-times-four` differed in one session of ten (2,520 px at Δ3 or less); 99.4 % of the profile's pairs were identical at tolerance 0, so rev 3.6's single tolerance judged stability there and flagged it unstable (**orchestrator's decision 2**) | **A tolerance per checkpoint** (§4.2–§4.4): the smallest ≤ 3 at which 99 % of its pairs are identical; the others keep theirs; what each absorbs is recorded; §4.3a re-judges each pixel control at the tolerance of the checkpoint it fires on; a checkpoint whose noise needs more than the cap is unstable. Tests: a Δ3 checkpoint doesn't raise its neighbours (tol 3 vs 0, 0); a Δ2 control on a tol-3 checkpoint isn't caught (calibration fails), a Δ40 one is, with its margin (mutation-checked: one tolerance for all) | §4.2–§4.4 |
| 10 | Mac Catalyst calibration failed the cap (run 53322688861): ParityFixture `nav/level2` (24 of 45 pairs, 494 px, up to Δ11) and four Calculator checkpoints (9–24 of 45 pairs, 64 px, up to Δ7) switch between two renderings across sessions — single-pixel rows at content y 7, 238, 392, 469 (9.1 pt + k × 100 pt at Catalyst's 77 %) in both apps, plus the keypad's edge and the tab bar's top (**orchestrator's decision 1**) | The cap stays 3. **An unstable checkpoint is a named per-checkpoint pixel loss** (`loss:pixels-unstable:<profile>:<app>/<checkpoint>`, with its pixels and Δ), its other oracles compared, listed in every report, and the gate requires each approved in `parity/coverage-losses.json` (`approvedBy`; tested, with the authority check over tolerances and unstable checkpoints). One bounded attempt at the cause first: the Mac window sized so Catalyst's scaled dimensions are integral (1001 × 647: 13 × 77 wide, an 8 × 77 content area) | §4.2, PX1 |
| 8 | Calibration (run 53322688861): WeatherTwentyOne's iOS home was still unsettled with the idle wait off — each XCUITest source took 40–53 s (1 read per 10-s settle). A local probe (the iPhone 18 Pro simulator, the same build): 21.7 s for the full source, **0.7 s** without the `visible` attribute (XCUITest computes it per element, slowly where it can't natively) | PF5's settle reads the iOS source without `visible`; the checkpoint's observation (which uses `visible` for the navigation bar, list slots and duplicate ids) still reads the full source once. The settle's screenshots still see any visibility change | PF5 |
| 7 | Calibration (run 53322688861): WeatherTwentyOne's iOS calibration ran two hours, so two sessions' clocks left the bucket and counted as flow errors, which left the iOS profile out | a calibration session that only lost its clock bucket runs again (at most twice), its captures discarded — never when the attempt already showed a failed expectation, an unsettled checkpoint or a skipped step (tested); the retries are listed in `calibration.json` | §4.1, V-12 |
| 5 | Calibration (run 53327281615): ParityFixture's Windows `list/list` was unstable — WinUI's scroll indicator holds, then fades out seconds after the page appears, and two frames 250 ms apart matched mid-transient (three sessions shown or half-faded, seven gone; Δ109 in a 3-px column) | PF5 on Windows: the two screenshots that must match are **3 s** apart (`Settle.WindowsQuiet`), so a page counts as settled only after the indicator is gone (tested on a simulated hold-and-fade) | PF5 |

### 0.24 Revision 3.12 (spec 910's amendments A909-0, -1, -2 and -4)

Spec 910 rev 1.1 (phase 6, the ports) was approved with its amendments to this spec; the two design families accepted
A909-0 to A909-4. The orchestrator's decision: fold A909-0, -1, -2 and -4 in now; **A909-3** (the anchored elapsed-timer
oracle) is being revised in spec 910 rev 1.2 and follows when final; **A909-5** (app dialogs) and **A909-6** (the region
activity oracle) are implemented on `maui/phase-06-ports` with the shared machinery.

| # | Amendment | Change | Where |
|---|---|---|---|
| A909-0 | PA4's wording: the port links | "copied from the pinned original by the port's project" becomes "**linked** (MSBuild items pointing at the original's files, spec 910 PL4, PL9), never copied or redrawn" | PA4 |
| A909-1 | The seed seam | PA2b: at a site `app.json`'s `seedSites` lists, an argument-less `new Random()` gains one integer literal, verified on the Roslyn tree; an unlisted or unseeded site, a computed seed or any other change fails (tested); its controls are the app's | PA2b, PA3 |
| A909-2 | Ids in a repeated view's constructor | PI4c: `<target>.AutomationId = string.Format("<prefix>…{0}…", <key>);` in the constructor, the target the view or a member it creates, the key allowlisted, assigned from a parameter before the statement and never again (tested) | PI4c, PA3 |
| A909-4 | A named baseline change | PA2c: `baseline.patch` (a package version, or a listed source fix for a class-3 defect with its evidence, fixture, approval, upstream fix and expiry), applied before the AutomationId patch, checked by `patch-check --baseline`, both hashes and the named changes in every report (tested) | PA2c, PA3, §6 |

## 1. The phase

### 1.1 Scope

- **In:** the harness tool and its tests; the flow DSL; the id manifest and item identity; the observation and
  comparison of text, state, navigation, roles, range values and accessibility fields; screenshot normalization, masks,
  the pixel diff, threshold calibration per capture profile; app-scoped resets; the HTML and JSON report; the
  submodule, build-closure and patch machinery; the positive and negative controls on Calculator and WeatherTwentyOne;
  the CI workflow; the durable flake ledger; how phases 6–8 add an app (§10).
- **Out:** any port (phase 6+); performance comparison (startup, memory, scrolling: phase 6 adds it on the harness's
  hooks, §10.3); spoken output from real VoiceOver and TalkBack (a manual check per app in phase 6, PO9);
  maui-devflow (interactive investigation only, never evidence for a gate).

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
6. **Never compare what wasn't observed** (rev 1). A field a driver can't read is reported *not observed*; two
   absences are not a match. Every comparison that can pass has a positive control that shows it can fail (§5.2).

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
| K6 | **This Mac's simulators already run WebDriverAgent** (`com.facebook.WebDriverAgentRunner.xctrunner`, WDA 11.1.4) for the device-test host. An XCUITest session that builds its own WDA reinstalls that bundle and kills the host's runner, so local runs **attach** with `appium:webDriverAgentUrl` (8113 or 8112) under the lock and install nothing. **Confirmed locally**: Appium 4 attached to 8113 (sessions 8.8–10.7 s), ran the probe twice, and left the host's WDA `ready` ⟨L-1⟩. The local WDA (11.1.4, built by the host) differs from the hosted runners' (built by xcuitest 13.8.6), so a local iOS run is never gate evidence (m5); it is investigation only. |
| K7 | **Per-call costs** (from the recorded Appium logs, ⟨CI-5, CI-10, L-1⟩): a page source takes 0.5–1.35 s on iOS (hosted; 0.2–0.56 s locally), 0.8–1.4 s on Mac Catalyst, 13–89 ms on Android, 37–152 ms on Windows; a screenshot 234 ms (iOS), 197 ms (Mac), 272 ms (Android), 43 ms (Windows); a Mac2 element lookup 1.26 s on average (27 calls), a WinCore lookup 84 ms. A checkpoint is therefore one source and one or two screenshots (PF5) plus the supplementary reads PO1 allows, budgeted per platform (V-1, V-13) |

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
| D5 | Android (UiAutomator2) | **the AutomationId is the view's resource id**, `<package>:id/<AutomationId>`: `id` (~25 ms), UiSelector `resourceIdMatches` and `//*[ends-with(@resource-id,'…')]` find all 24; **`accessibility id` finds none** and `content-desc` is null (so MAUI doesn't hand the id to TalkBack); `name` is unsupported ⟨CI-5⟩ | `text`; switch and check box: `checked` `true`/`false`; `enabled`; **a slider's `text` is UiAutomator2's raw progress (`6.4424512E8` for 0.3), not a value**. XAML, direct and Controls identical **except one attribute** in the probe: the Reactor direct entry (`rd_entry`) carried `hint=""`, which the XAML and Controls entries don't (D9, **fixed by PR #39**, so the three are expected identical); the same behaviour as iOS; `x_page2` found after the push; the Back key works |
| D6 | Mac Catalyst (Mac2) | `accessibility id`, `//*[@identifier='…']` and predicate `identifier == '…'` find all 24; **`id` and `name` are unsupported (an error)**; **every lookup takes 0.5–1.4 s** (the probe's 120 lookups made its run 16 min) ⟨CI-3⟩ | label: `label` = the text, `value` empty (elementType 48); button: `label` (9); entry: `value` (49); switch: `value` `1`/`0` (40); **check box: a button (9) with `value` `1`/`0`**; slider: `value` `0.3`; `enabled`. XAML, direct and Controls identical; the same behaviour as iOS; `x_page` found; **W3C *back* isn't implemented** ("Unhandled endpoint"), so *back* taps the navigation bar's button |
| D7 | All | `Toggle.ToggleState` and `RangeValue.Value` aren't WinCore attribute names; a slider's value needs `LegacyValue` or `windows: getValue` *(to measure in 5-1)*. `hideKeyboard` fails on iOS ("Did not know how to dismiss the keyboard": the keyboard stays up after typing), isn't a Mac2 method, and isn't implemented on Windows; the harness dismisses the keyboard by the app's own means (a tap on a neutral element the flow names) or keeps it in the screenshot on both apps | — |
| D8 | Mac Catalyst | **Closed (rev 2.5): a capture-timing artifact.** The probe saw the XAML entry `xyz` and Reactor's `Xyz` in a later screenshot ⟨CI-3, CI-5⟩. In process (2026-12-13, Mac Catalyst and iPhone, fixtures `Characterize_Entry_Autocap*`) the three entries' native traits are identical. On hosted Mac through Mac2 (5-1, run 49173843430, ParityFixture's `d8` variant, 2 runs × both typing orders), **all three entries, MAUI's included,** read `xyz` right after typing and `Xyz` a moment later, with identical native editing sequences (begin → changes → `Xyz` while still first responder → end); the probe's screenshot raced the correction. PF5 waits for it to land | — |
| D9 | Android | **A second candidate renderer difference (rev 2.2, Y1).** A full attribute-by-attribute diff of the three variants' recorded page sources (geometry and ids excluded) finds them identical on iOS and Mac Catalyst; on Windows and Android the only differences are the initial keyboard focus (on the first focusable control, which is the XAML column's button by position: expected) and, on Android, **`hint=""` on the Reactor direct entry only**, absent from the XAML and Controls entries, on API 35 in CI and API 37 locally ⟨CI-5, L-1⟩. A present-but-empty hint versus an absent one is a value difference for the accessibility-hint field (PO9, Y6). **Resolved (rev 2.4)** by PR #39 (`90856f203`): the direct entry's placeholder was `""` where MAUI's is `null`; covered by the headless `EntryPlaceholderParityTests` and the device fixture `Entry_NoPlaceholder_IsMauisPlatformPlaceholder`. 5-1 repeats the full-source diff on ParityFixture's three variants for every control (V-2) and expects them equal | — |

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
   renders. The exceptions seen are two candidate renderer differences — D8 (Mac Catalyst's entry capitalization) and D9
   (Android's direct entry exposing `hint=""`) — which is what the harness is for.
3. **Screenshots are deterministic once normalized at the source.** With the status bar overridden (iOS), demo mode
   (Android), the window element (Mac Catalyst) and the page element (Windows), idle and relaunch captures of the probe
   and of Calculator are **0 px** apart on every platform (S2, S4, S5b, S6, S9). What remains is the caret (19–358 px)
   and Android's text handle (S5b), masked structurally, and the input mode on Windows after a relaunch (S8), which
   the harness fixes.
4. **The hazards are infrastructure, not the drivers.** Each hosted platform showed one environment problem that would
   read as a parity failure if unclassified: a launcher ANR dialog (Android, S12), a runner agent's TCC dialog (Mac,
   S11), the console window behind the app (Windows, S7), and feed outages during the workload install (all jobs,
   CI-7 to CI-9). §3.8 allowlists each by signature and owner, and the harness checks for foreign windows before it observes.
5. **Costs that shape the design.** Mac2 lookups take 0.5–1.4 s (one page-source read per checkpoint, PO1); WDA's first
   build takes up to ~9 minutes on a fresh runner (prebuilt, longer session timeout, K5); Android's emulator is cheap
   once its hazards are handled (S10).
6. **Originals build on this fork's MAUI.** All five maui-samples apps build on Windows with both 11.0.20 and 11.0.0
   (A2); Calculator and WeatherTwentyOne build for the iOS simulator, Mac Catalyst and Android with both (A3).
   Windows apps need two build-time accommodations, neither a source patch: self-contained Windows App SDK, and the
   harness attaching to an untitled window by handle (A2).

**Risks to the plan**, each with its alternative (revision 1: the local Mac Catalyst fallback is removed, R4):

| Risk | Evidence | Alternative |
|---|---|---|
| Hosted Mac Catalyst is the flakiest leg: slow lookups, a TCC dialog from the runner's agent, no window resize | D6, K7, S11, Q-11 | The dialog's handling is a gate item (V-6). If 5-1 can't make it reliable, the owner is asked then, with the options measured (e.g. another macOS image, a pre-answered TCC entry, a self-hosted Mac runner); no local substitute is used meanwhile |
| WDA and WDA-Mac builds per run (minutes; a failed `build-wda` prebuild in CI-5) | K5 | A cached or downloaded runner keyed by driver and Xcode versions (V-13) |
| The emulator action's shutdown hang and the launcher ANR | S10, S12 | Handled (S10, PK1's allowlist); if hosted Android fails V-14, this Mac's `emulator-5560` through PR6's contract |
| Windows: WinCore can't find an untitled window; focus visuals after relaunch | A2, S8 | Launch and attach by handle with polling (PR4); maximized client capture and a fresh launch per flow (PX1, V-9) |
| Feed outages during `dotnet workload install` | CI-7 to CI-9: Azure-storage 500s for about two hours (18:10–20:10 UTC), every job on both OSes, and the fork's other MAUI runs too | PK1's allowlisted `workload-feed-5xx` signature with bounded retries; the job then fails as infrastructure, not as a parity result |
| Fields a driver can't read (§2.7) leave a state or semantic oracle blind on a platform | F-rows | Supplementary reads (PO1, V-1, V-2); what stays unobservable is reported per platform and covered by pixels only where a mutant proves pixels catch it (§5.3) |

### 2.7 What each driver can observe (F, revisions 1 and 2)

Read from the probe's recorded page sources (`source-initial.xml` of ⟨CI-3⟩ Windows, ⟨CI-3⟩ iOS and Mac Catalyst,
⟨CI-5⟩ Android) and its per-element reads (`report.jsonl`). **src** = in the page source (one call per checkpoint);
**read** = a per-element call (an attribute or a W3C endpoint) that returned a plausible value; **read?** = a call the
driver documents but the probe didn't make; **derived** = computed by the harness from source fields; **—** = no driver
surface (reported *not observed*, never compared). **Revision 2 (T1): no cell is "observed" yet.** A cell says where
a value comes from; a field is *observed* **for a role** on a platform only after V-2 has shown it flip on that role
(off → on → off, or one value → another) **on ParityFixture's XAML variant** — the original's side (Y2). A Reactor
direct or Controls variant that disagrees with the XAML variant is a **renderer finding** (a fixture to write and fix),
never a reason to stop comparing the field. The probe read each state once, at its
initial value, so it proved none of them: on Windows, W3C *Is Element Selected* read `True` on two ON controls (never
read OFF), `SelectionItem.IsSelected` read `false` on the same ON controls (so it isn't a toggle source at all), and
`Toggle.ToggleState` is no WinCore attribute (D7); on Mac Catalyst `selected` read `false` on every element.

| Row | Field | iOS (XCUITest) | Android (UiAutomator2) | Mac Catalyst (Mac2) | Windows (WinCore) |
|---|---|---|---|---|---|
| F1 | id | src `name` (falls back to the label when no identifier: PI2) | src `resource-id` (package-prefixed) | src `identifier` | src `AutomationId` |
| F2 | role | src `type` + `traits`; **aliases**: `Switch` and `CheckBox` are both `XCUIElementTypeSwitch` with `ToggleButton, Button` (D4) | src `class` | src `elementType`; **alias**: a `CheckBox` is a button (9) with a `value` (D6) | src `ControlType` / `LocalizedControlType` |
| F3 | text | src `label` (labels, buttons) | src `text` | src `label` | src `Name` |
| F4 | entry text | src `value` | src `text` (the hint when `showing-hint` is true: PO8) | src `value` | src `Value` |
| F5 | enabled | src `enabled` (and `NotEnabled` in `traits`) | src `enabled` | src `enabled` | src `IsEnabled` |
| F6 | checked (switch, check box) | src `value` `1`/`0` | src `checked` | src `value` `1`/`0` | **read** W3C *Is Element Selected* (`True` on ON controls; OFF never read); **read?** the UIA Toggle pattern through a WinCore attribute or execute method, if one exists (V-2); not in the source |
| F7 | selected (tab, list item, radio) | src `traits` contains `Selected`; **read** `selected` (`false` on unselected elements only) | src `selected` | src `selected` (`false` everywhere in the probe, including nothing selected: unproven) | **read** `SelectionItem.IsSelected` (`false` on the ON switch and check box: it is the selection pattern, for tabs, list items and radio buttons only) |
| F8 | visible | src `visible` | src `displayed` | **derived** from the frame (`x`, `y`, `width`, `height`) against the window's | src `IsOffscreen` |
| F9 | range value (slider, stepper, progress) | src `value` (`30%`, a percentage string) | src `text`: UiAutomator2's raw progress (`6.4424512E8` for 0.3, D5); compared exactly as a raw native value where V-2 shows it stable and moving with the value (T6) | src `value` (`0.3`) | **read?** `windows: getValue` / `LegacyValue` (`Value` is empty, D7) **Stepper (rev 2.5): not observed on any platform** (iOS and Mac expose `XCUIElementTypeStepper` with no value, Android a layout, Windows only two buttons, PI3a); NC-range-stepper is caught by pixels. |
| F10 | focused | **read?** (`hasFocus`) | src `focused` | **read?** | src `HasKeyboardfocus` |
| F11 | accessibility label | src `label` | src `content-desc` | src `label`, `title` | src `Name` |
| F12 | accessibility hint | **—** (XCUITest exposes no hint) | src `hint` **when present**; the three variants are expected to match (the direct entry's `hint=""`, D9, is fixed by PR #39); a placeholder also shows as `text` with `showing-hint` (F14); V-2 decides whether `SemanticProperties.Hint` surfaces here or in `content-desc` | **read?** (`help`) | src `HelpText` |
| F13 | heading | src `traits` `Header` | src `heading` | **—** | **read?** `HeadingLevel` |
| F14 | placeholder | src `placeholderValue` | src `text` with `showing-hint` | src `placeholderValue` | **—** |

Consequences (revision 2): the state oracle uses a field for a role on a platform only where V-2 marks it observed;
V-2 covers **every cell a state, range, role or accessibility oracle uses** — **src**, **read** and **read?** alike —
per role. Until then every cell is a candidate. A field that stays unobservable is reported per platform and role:
a state or range field may then be covered by pixels **only where a mutant of that field on that role proves the
pixels catch it** (§5.3); accessibility metadata that is unobservable (a hint on iOS, a heading on Mac Catalyst) is
reported as **uncovered**, never handed to pixels, which can't see it. The page source is never the only input for
a field whose cell says **read**.
## 3. Rules

### 3.1 The harness and its stack (PH)

- **PH1. One tool.** `tools/Reactor.Parity` is a `net11.0` console app (`dotnet run --project tools/Reactor.Parity --
  <command>`): `run` (flows against two builds), `calibrate` (§4), `controls` (§5), `premises` (re-runs the §9.6 premises a change can affect, scoped by the changed
  soft fields: a driver or client change → V-2, V-4 and V-5 for that platform; a runner-image change → V-5 and V-6
  for that platform; rev 2.3), `report` (re-render from JSON),
  `patch-check` (PA3), `doctor` (prerequisites per platform, printed and failing closed). It references
  `Appium.WebDriver` 9.1.0 and pins `Selenium.WebDriver` 4.50.0 explicitly. Its PNG decoder and encoder are managed
  (Q-4: StbImageSharp 2.30.16 and StbImageWriteSharp 1.16.7, pinned, their licences checked into
  `ThirdPartyNoticeText.txt`; alpha handled per PX6).
- **PH2. A pinned, hermetic Appium.** `tools/Reactor.Parity/appium/package.json` and `package-lock.json` pin
  `appium` 4.0.2; `drivers.json` pins xcuitest 13.8.6, uiautomator2 10.5.0, mac2 5.3.0 and wincore 6.1.1, installed
  into `APPIUM_HOME=tools/Reactor.Parity/appium/home` (git-ignored) by `doctor --install`. The server binds
  `127.0.0.1` only, on a port the harness picks (never 4723, which this Mac's device-test host uses), with no
  `--allow-insecure` feature except Android's `adb_shell` (demo mode, `pm clear`, PX2, PR1), listed by name. A driver
  upgrade is its own PR with a recalibration (§4).
- **PH3. Driver sessions** are created by one factory per platform with §8's capabilities; the server's readiness is
  polled on `/status` (never a fixed sleep, K5); WDA and WDA-Mac come from a cached or downloaded runner (V-13); every
  session records the server, driver, client, device and app versions into the report.
- **PH4. Appium for gated runs, maui-devflow never.** A gate's evidence comes only from `tools/Reactor.Parity` runs in
  CI (and, for Android only, PR6's ingested fallback). maui-devflow and the appium-mcp tools may be used to investigate
  a difference; their output is never cited as parity evidence.
- **PH5. Local runs are investigation.** `parity/run.sh` takes `~/.cache/devruns/BENCH_EXCLUSIVE` (the lockrun
  rules), uses `emulator-5560` and the two simulators through their existing WDA (K6), never `emulator-5554`, and
  builds at background QoS. A local run is never gate evidence, except Android through PR6 (m5).
- **PH6. A pinned toolchain** (m2). The parity workflow installs the SDK named in `parity/toolchain.json` (an exact
  version, `rollForward: disable` in a parity-only `global.json`) and the workload set by version (`dotnet workload
  install maui --version <workload set>`; the rollback file is committed beside it), not "11.0.x" and "latest" (CI
  moved from SDK 11.0.100 to 11.0.101 during the characterization, H2). The report records both, and both apps
  build with them. Moving either is its own PR with a recalibration.

### 3.2 Flows (PF)

- **PF1. A flow is C#.** A static method taking a `FlowBuilder`, in `parity/apps/<app>/flows/*.cs`, compiled by a small
  project per app against the harness's flow API (Q-10). A flow may declare `Platforms` (rev 3.4; e.g. the theme flow,
  `Platforms = "Android,Ios"`, where the harness controls the theme): it runs, calibrates and is expected by the merge
  only there; on every other platform it is a skipped step named `Flow`, which fails unless the skip inventory names it
  with an approver (rev 3.5), and is then listed under coverage.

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

- **PF2. Addressing is by AutomationId only**, through each driver's exact strategy (§8), never by text, XPath
  position or coordinates. A gesture that needs geometry takes the element's rectangle by id. An item of a template is
  addressed by its PI4 identity. **The chrome exception** (rev 3.0, S2): where MAUI gives the platform's own navigation
  chrome no id (Android's Shell bottom navigation, Windows' flyout items), the chrome steps below address it, each
  with a contract that fails rather than guesses: `Tab(title)` — exactly one tab item carries the title, else the
  step fails; `Flyout(index, itemId, pageId)` — the template's `itemId` where the platform exposes it (it must be
  unique), else the platform's `index`-th flyout item, and the step fails unless `pageId` becomes the validated
  current page (PO4's `pages`); `WaitForPage(pageId?)` — waits until the validated current page is `pageId`, or,
  without one, is a page different from the one before the last navigating step; a timeout fails the step.
- **PF3. Steps:** `Launch`, `Tap(id)`, `LongPress(id)`, `Type(id, text)`, `Clear(id)`, `Swipe(id, direction)`,
  `ScrollTo(containerId, itemId)` (PI6), `Back()` (Android's key, W3C *back* on iOS, the navigation bar's button on
  Mac Catalyst, `NavigationViewBackButton` on Windows; D3–D6), `EndFocus(id)` (taps the named neutral element, PX4),
  `SetTheme(light|dark)`, `Rotate(portrait|landscape)` (iOS, Android), `Resize(w, h)` (Windows; Mac Catalyst can't on
  the runner, Q-11), `AnswerSystemPrompt(kind, choice)` (a prompt the app requested, PK3), `WaitFor(id)`,
  `Expect(id, …)`, `Checkpoint(name, masks…)`, and the chrome steps `Tab`, `Flyout`, `WaitForPage` (PF2). A step a
  platform can't perform is never silent (rev 3.1: a flow failure unless inventoried, below); a step that changes coverage (a skipped `Resize`) is listed in
  the report's coverage section. **A failed step** (rev 3.0, 3.1) stops the flow and is a structured flow failure in
  the report and the gate. Only a **validated navigation divergence** — a navigating step (`WaitForPage`, `Flyout`)
  that arrived on a validated page other than the one it names — captures the flow's next checkpoint, as a
  **diagnostic** capture: compared, never reached, never passing, evidence for the navigation oracle only (H2). Any
  other failure captures nothing. **A step a platform can't perform** is a `skipped-step` failure unless the skip
  inventory (`parity/skip-inventory.json`) names it (H5). `SetTheme` (rev 3.1, 3.2): on Android `cmd uimode night`
  and the app terminated and activated, so it launches in that theme; on iOS the simulator's `simctl ui … appearance`, and (rev 3.5) the app terminated and activated likewise, so a
  runtime switch is never exercised (named coverage loss `loss:runtime-theme-switch`);
  the command must exit 0 and the read-back must show the theme, else the step fails (J4). On Windows
  (`AppsUseLightTheme`, a new session) and Mac Catalyst (System Events' appearance preferences, Mac2's terminate and
  launch) the harness controls the theme **only on a CI runner** (rev 3.5, 3.6); on a developer machine `SetTheme` is a
  skipped step there. Every relaunch recomputes the clock fixture (V-12, rev 3.7), and ParityFixture's launch
  configuration (variant and mutant, on its hidden `parity_launch` element) is verified **whenever the app is ParityFixture**
  (by its flows assembly's marker or its bundle id, so a `--bundle` override can't skip it, rev 3.9; whatever the run's
  flags; defaults xaml and none), at the start of every run and after every
  relaunch — a mismatch fails the side as a `launch` failure, never a comparison (rev 3.7, 3.8). **The theme oracle** (rev 3.7; it replaces
  rev 3.6's absolute luminance cut-offs): an app declares **theme sentinels** in its flows assembly
  (`[assembly: ThemeSentinels(…)]` — ParityFixture's `parity_surface`, an **ink-free** label whose region is the page
  surface, rev 3.8, **at the top of the fields page, right after the heading**, rev 3.9), elements whose rendered region
  must follow the theme. **A reading counts only when** (rev 3.9, 3.10) the element screenshot is the element's whole
  on-screen bounds at the **device's scale, established independently of the sample** (iOS `deviceScreenInfo`'s scale,
  Mac's backing scale factor, Windows' system DPI / 96; Android's bounds are physical pixels, so 1), within ±1 px per
  dimension — an unknown scale is a miss; the bounds lie inside the visible content area and overlap none of its
  chrome, both **extracted from the page source** (Android: the display, `mobile: deviceInfo`'s `realDisplaySize` (rev 3.11), and the app bar and tabs; iOS: the outermost
  window, tab, navigation and tool bars — never the full-window "Toolbar" wrapper; Mac Catalyst: the same plus the
  window's title bar, as rows of the window; Windows: the content site and the title row (`AppTitle`, caption
  controls, back button), the NavigationView tabs (`TabItem`, `Microsoft.UI.Xaml.Controls.NavigationViewItem`) and the
  command bar, as rows of the window) plus the system bars from the driver (Android `getSystemBars`, iOS
  `deviceScreenInfo`'s status bar) — **missing or malformed metadata is a miss, never "no chrome"**; and the sample is at
  least 24 px high, half the content area's width and 2,000 px. Every reading records its bounds, sample size and scale. Their element screenshots' median luminance
  and uniformity are read just before every `SetTheme` and at every checkpoint after it. The sentinels calibration
  validated **at a checkpoint** are obligated there (§4.3b): each must be read — a sentinel not found, duplicated or
  without a screenshot is a failure, on either side (rev 3.8) — on a region uniform in both readings, and have moved the
  expected way by at least half its calibrated minimum. A post-switch checkpoint where nothing was validated is named
  **theme-invariant** coverage for each side, never a pass. A failure is a flow defect on the original and an
  expectation failure on the port, and it is part of the assertion state **before any retry decision** (rev 3.8).
- **PF4. One script, both apps, four platforms.** The same compiled flow runs against both apps; a branch on platform
  or idiom (`f.On(Idiom.Phone, …)`) is the same for both by construction.
- **PF5. A checkpoint settles before it observes** (mask-aware, R12): the page source, restricted to manifest ids
  and their observed fields, stops changing for two consecutive reads 250 ms apart, then two screenshots 250 ms apart
  are pixel-identical **outside the masks**, within a bound (a platform's settle bound, calibrated, default 10 s). A
  checkpoint that never settles fails as *unsettled* (an assertion, PK4; enforced in rev 3.1: the checkpoint fails,
  the flow failure is recorded, and calibration fails on it), with the manifest lines that kept changing written
  beside the capture; §5.2's animated-element control proves the check can fail. **Text input settles only after autocorrection lands** (rev 2.5, D8): on Mac Catalyst an entry
  reads `xyz` right after typing and `Xyz` a moment later, in MAUI's entry and Reactor's alike, so a checkpoint after
  typing re-reads the source until it is stable, never trusting the read taken at the keystroke.
- **PF6. A flow starts from a fresh, reset launch**: a new session per flow, the app reset by PR1's adapter, the
  harness launching the app (on Windows, PR4), so flows are independent and run in any order.
- **PF7. Expectations are validated on the original.** An `Expect` that fails on the original fails the run as a
  *flow defect* before the port is compared.
- **PF8. Determinism fixtures are part of the flow's environment** (R15, §10.2): the clock, seed, data and network
  fixtures an app's `app.json` declares are applied by the harness before `Launch`, identically for both apps.

### 3.3 Identity: the manifest and items (PI, revision 1)

- **PI1. The manifest is the universe** (R2, T4). `patch-check` emits `parity/apps/<app>/manifest.json`: per page (the
  page's own AutomationId), the **union** of the AutomationIds the original already declares (XAML attributes and C#
  assignments found by the same parser as PA3) and the ids the patch adds, each marked `existing` or `added`, with its
  element type and, for template items, its PI4 rule. **Existing ids are grandfathered** (rev 2.2): the patch stays
  add-only (PA2, PA3) and never renames or removes one. An existing id that breaks PI2's alphabet is compared as it is
  (only Android's package prefix is stripped); one that is not unique at runtime (PI3) is excluded from field
  comparison, listed in the coverage section with its elements, and covered by pixels, and the patch review accepts
  that listing.
  **ParityFixture's** manifest is generated the same way from its own sources with an empty patch (every id
  `existing`), so the fixture and the apps go through one code path.
  Only manifest ids are compared. The port must declare every manifest id on the same page (`.AutomationId(…)`), and
  no other id that collides with the manifest's namespace. Every other id the drivers report (MAUI's and the
  platform's chrome, template internals, menus, `NavigationViewBackButton`) is listed in the report and never
  compared field by field; the pixels cover it.
- **PI1a. Page ids are navigation subjects** (rev 2.6). A manifest id that is a page's own id (the manifest's page
  key) or whose element type is a page (`ContentPage`, `TabbedPage`, `FlyoutPage`, `NavigationPage`, `Shell`, …) is
  not an element: on iOS and Mac Catalyst MAUI also gives it to the page's tab-bar item, so it can't be unique (5-1).
  It is compared by the navigation oracle (PO4). **Rev 3.0 (S1):** `pages` is the sorted set of manifest page ids on
  nodes **outside the tab bar** — the current content page(s) — and authentic only (an iOS label fallback never
  counts; with the JSON source's identifier set, an id no element genuinely carries doesn't either); `tabs` is the
  sorted set of manifest ids on the tab bar's items. So a page id the port lacks fails navigation even when its tab
  alias survives (NC-missing-page-id, §5.3; the headless control removes only the content occurrence).
- **PI2. Normalization of the id.** Android: `<package>:id/` is stripped, and a resource id from another package is
  never a manifest id. Manifest ids are prefixed per app (`calc_`, `w21_`) and match `^[a-z][a-z0-9]*_[a-z0-9_]+$`.
  **iOS identifier authenticity** (T3): the source's `name` is the identifier when one is set and the label otherwise
  (D4), so a `name` alone can't prove an id. The harness reads the **real identifier** once per page snapshot, by the
  first of these that V-4 proves: (1) one predicate lookup per page, `identifier IN {<the page's manifest ids>}`,
  whose result set is the authentic elements; (2) WDA's JSON source (`mobile: source` with `format: json`), whose
  nodes carry the raw identifier separately from the label. An element whose `name` equals a manifest id but isn't in
  the authentic set is a **label fallback**: the id is *missing* (and the impostor reported). If neither route works,
  the harness rejects conservatively: any element whose `name` equals a manifest id while its `label` equals the
  same string fails the checkpoint as *ambiguous id*, whether or not a genuine one also exists.
- **PI3. Uniqueness at runtime.** A non-template manifest id must match exactly one element in every snapshot of its
  page; zero is *missing id* (text oracle, PO2), two or more is *ambiguous id*.
- **PI3a. Derived ids** (rev 2.5). On Windows, MAUI's `Stepper` exposes no element with its AutomationId, only two
  buttons `<id>Minus` and `<id>Plus` (5-1, V-2). The normalizer maps them to the logical `<id>`: present when both
  are, enabled when both are; nothing else of them is compared (its value is observed on no platform, F9).
  **Known missing ids**: an id the port can't declare yet because of a tracked renderer gap (today `fx_tabs`, the
  `Tabs` element's missing `AutomationId`, pending impl-4g3's PR) is listed in the app's known-missing set with the
  PR; it is reported in the coverage section, not counted as a parity failure, and the entry fails as *stale* once the
  port declares the id.
- **PI4. Item identity in templates.** An element inside a `DataTemplate` (a `CollectionView`, `ListView`,
  `BindableLayout`, `CarouselView` item) gets its id one of two ways, chosen per template in `app.json`:
  1. **Bound key** (preferred): the patch sets `AutomationId="{Binding <Key>, StringFormat='w21_fav_{0}'}"` (or the
     C# equivalent), where `<Key>` is on the app's allowlist of **stable item keys** (`app.json`: `itemKeys`, e.g.
     `Location.Name`) — a property that identifies the item, not its position, and that the original doesn't
     mutate during a flow. `patch-check` verifies mechanically that the binding path is allowlisted, the format is a
     literal with one placeholder and the manifest prefix, and that nothing else in the template changed. The key's
     values are sanitized by the harness to the id alphabet (PI2) the same way for both apps.
  2. **Viewport slots** (T5; when no stable key exists): the patch ids the item's root element with a literal
     template id (`w21_hour`); the harness names the realized, **visible** (F8) items `w21_hour@0`, `w21_hour@1`, … in
     the order of their position along the container's scroll axis. A slot is a **position in the viewport, not an
     item**: it has no logical identity, `ScrollTo` can't target it, and a comparison of slot `n` says only that the
     two apps show the same thing at the same place after the same steps. Lists whose items a flow must find, scroll
     to or follow across scrolls need a bound key; a list that has none is covered by slots and pixels, reported as
     such in the coverage section.
- **PI4c. Ids assigned in a repeated view's constructor** (rev 3.12, A909-2). A view type the app instantiates
  repeatedly in code (WordPuzzle's `GameSquare`) may get statements **in its constructor** of the form
  `<target>.AutomationId = string.Format("wp_tile_{0}_letter", <key>);`, where `<target>` is the view itself (`this`,
  or a bare `AutomationId = …`) or a member the constructor creates (its letter label, its number label), one statement
  per element the flows need, and `<key>` is a member on `app.json`'s `itemKeys` allowlist (`GameSquare.Index` or
  `Index`) that the constructor assigns from its arguments **before** the statement and nothing reassigns;
  `patch-check` verifies the placement, the format (a literal with one placeholder and the app's prefix) and the key.
  At runtime the ids must stay **unique after moves** (PI3, checked at every checkpoint).
- **PI5. Realization, virtualization and recycling.** Only realized, visible items are observed. The set of visible
  bound-key ids (or the slot count) at a checkpoint must be equal between the apps; a realized-but-invisible item is
  reported, not compared. Recycled cells must carry their **current** item's id: V-3 scrolls past the platform's
  recycle window and back and requires every visible keyed item's id, text and state to match its data, 10/10, in both
  apps; NC-item-missing and NC-item-reorder (§5.3) prove a missing keyed item and a reordered unkeyed list are caught.
- **PI6. `ScrollTo(container, keyId)`** (bound keys only) scrolls the container in fixed steps, the same steps for both
  apps, until the key's id is visible or the container's end is reached; *not found* is an assertion. The step count is
  recorded and compared (a different scroll extent is a layout difference).
- **PI7. Tests.** A headless test replays a recorded chrome-heavy source per platform (Shell with tabs, a navigation
  bar, a flyout, a list with repeated template ids, menu items) and asserts the manifest filter, Android's prefix
  strip, iOS's ambiguity rule, both item-identity rules (bound keys, viewport slots), recycled cells and the uniqueness errors (§5.4). On devices, PI4–PI6 are
  proven on WeatherTwentyOne's lists in phase 5 (V-3).

### 3.4 Observations and the exact oracles (PO)

- **PO1. An observation** at a checkpoint is: the navigation signature (PO4); the focused element's id (PO7); for
  **every manifest id** present, a record `{ id, role, text, value, enabled, checked, selected, visible, range, a11y }`
  in which each field is either a normalized value or **`not observed`**; and the screenshot (§3.5). The record is
  built from **one page-source read** plus **scoped supplementary reads**: per-element calls only for manifest ids and
  only for the fields §2.7 marks **read** — or **read?** once V-2 has proven that route (Y7) — for that platform and
  role (R1), issued after the source and before the screenshot,
  each timed. An enriched snapshot (a driver call returning more fields at once) replaces the reads where V-1 shows one.
- **PO2. Text oracle**: the same set of manifest ids present (a missing or extra one fails), and for each the same
  `text` and `value` (F3, F4), compared as strings after Unicode NFC only.
- **PO3. State oracle**: `enabled`, `checked`, `selected`, `visible` (F5–F8), each compared **only for the roles on
  which V-2 has shown it observed on that platform** (T1); `not observed` on a platform is reported in the coverage table, never compared, never a pass. **Present versus absent** (Y6): on a field the platform observes, an attribute present in
  one app and absent in the other (D9's `hint=""` against no `hint`) is a **value difference** of that field's oracle,
  not a `not observed`. A read that
  errors on a role V-2 marked observed is a harness error.
- **PO4. Navigation oracle** (R9): the signature `{ pages: the current content page ids (PI1a); tabs: the tab bar's
  manifest ids (rev 3.0); title: the navigation bar's
  title text; back: a back affordance present; tab: the selected tab's id or title; modal: the modal depth }`,
  compared exactly after every step that can navigate. Each field's source per driver is set by V-10's
  characterization (Shell tabs and selection, title, back affordance, modal depth, multi-level back); until then a
  field is `not observed`. Measured (rev 2.8): Windows and Android observe title, back and tab from MAUI's own
  navigation chrome (§0.10 #2); modal depth is `not observed` on both. Navigation mutants (§5.3) must each be caught on every platform by at least one observed
  field.
- **PO5. Roles** (R11): a normalized role per manifest element (`text`, `button`, `entry`, `switch`, `checkbox`,
  `slider`, `radio`, `tab`, `list-item`, `image`, `page`, …) from F2 through the normalizer's table, compared exactly.
  The platform's own mapping is the same for both apps (D2, D4–D6). **Native-role aliases** (T2, §2.7 F2): where a
  platform maps two MAUI controls to one native role (iOS: `Switch` and `CheckBox`; Mac Catalyst: `CheckBox` and
  `Button` apart from its value), the role oracle can't tell them apart there; the alias is listed per platform, and a
  role mutant between aliased controls is caught on that platform by pixels only (stated in §5.3). **Rev 2.8:** the
  role is read from every source without a V-2 flip and compared as the **native** role itself (the stricter form: a
  different native class for the same MAUI control is a role difference); an element whose role differs reports the
  role alone (§0.10 #1).
- **PO6. Range values** (R11, m1, T6): F9 compared exactly as the platform reports it (`30%`, `0.3`, the UIA range
  value, and on Android the raw native progress) where V-2 shows it observed. **Read precision** is per platform (Y3):
  V-2 measures it (iOS reports whole percents, `30%`; Mac Catalyst a decimal; Android the raw progress; Windows the
  UIA value), and a change below a platform's precision is **uncovered** there, reported as such, never a pass.
- **PO7. Focus** (m8): the focused manifest id (F10) or none, compared where observed. **Windows** (rev 3.0): from the
  source's `HasKeyboardfocus`; with PR4a the launch focus visual isn't drawn, but the focused element is still
  compared, so a port that focuses another control fails here.
- **PO8. Hints** (m9): on Android an `EditText` whose `showing-hint` is true reports its `text` as the placeholder
  (F14), not as the entry's text; on the other platforms placeholder and value are separate fields.
- **PO9. Accessibility, the fifth oracle** (R17): label (F11), hint (F12), heading (F13) and the platform's traits
  (iOS `traits`, Android `checkable`/`clickable`/`heading`/`live-region`, UIA `HelpText`/`ItemStatus`), compared
  exactly where V-2 shows each observed, per field; a field that isn't is reported **uncovered** on that platform
  (never handed to pixels, which can't see it). Spoken output (real VoiceOver and TalkBack) isn't machine-verified: every report carries
  *spoken output: unverified* per app and platform until phase 6's manual check for that app is recorded.
- **PO10. Approved differences** (R12): `parity/apps/<app>/differences.md` entries name the oracle, the id(s), the
  platform(s), both values, the reason and the owner's approval (name, date, the review that accepted it). An entry
  is scoped: it covers exactly its ids, platforms and oracle; one that matches nothing in a run is *stale* and fails.
  Every use is reported with its flow, checkpoint and element (rev 3.5).
- **PO11. Coverage of unidentified controls** (R11): `patch-check` lists every interactive element (a type in the
  harness's interactive list: buttons, entries, switches, check boxes, sliders, steppers, pickers, radio buttons,
  tabs, gesture-bearing views) on a page that the patch leaves without an id; the list must be empty or each entry
  carry an exemption reason that the patch review accepts. Static elements without ids are covered by pixels.
- **PO12. Normalization is the harness's**, one tested table (§8, §5.4), the same for both apps.

### 3.5 Pixels (PX)

- **PX1. Capture the app, not the desktop.** iOS and Android: the device screenshot, status bar normalized (PX2).
  Mac Catalyst: the app window's element screenshot at the window's default size (S6), recorded and required equal
  for both apps (Q-11). **Windows** (R7): the harness launches the app (PR4) and maximizes it (`Window.Maximize()`,
  S7), and captures the window's **client area** from the window screenshot, cropped to the client rectangle and then
  below the **caption region** (N10: MAUI on Windows draws its title row inside the client area, extended into the
  title bar, with the system caption buttons over it; the crop's top is the bottom of that row, read from the window's
  title-bar element and required equal for both apps), so the frame, caption buttons and title row are excluded — and **listed in every report's coverage section as not
  pixel-compared** (N10; the title's text is compared by PO4) — while MAUI's navigation, tab and flyout chrome below
  them is included; the cropped size is recorded and must be equal for
  both apps, and the content's origin (the top page element's rectangle) must sit at the client origin
  plus the chrome's height, equal for both apps (V-9). The title's text is compared by PO4.
- **PX2. Status bars normalized at the source.** iOS: `xcrun simctl status_bar <udid> override --time 9:41
  --dataNetwork wifi --wifiBars 3 --cellularBars 4 --batteryState charged --batteryLevel 100`, cleared after. Android:
  System UI demo mode (clock 1200, battery 100, wifi 4, notifications hidden), exited after. §5.2's missing-override
  control proves the clock would otherwise differ (S3, S5).
- **PX3. A deterministic input mode on Windows.** The harness never relaunches through `windows: launchApp` (S8);
  before each checkpoint it moves the pointer to a fixed point of the title bar (no click). V-9 proves no focus
  rectangle appears in 10 fresh launches, with S8's 1,668 px rectangle as the positive control.
- **PX4. Focus, the caret and structural masks** (R5).
  1. **End focus first.** Before a checkpoint, a focused text input is unfocused by the flow's declared
     `EndFocus(neutralId)` step (a tap on a non-interactive manifest element, the same for both apps); the keyboard is
     dismissed the same way (D7). On **Mac Catalyst** a tap doesn't end editing (a button isn't a first responder
     there; 5-1's D8 run), so `EndFocus` is a key press through Mac2 — Escape, else Tab — verified by V-7's Mac
     sub-premise (rev 2.5). Most checkpoints then need no caret mask.
  2. **Windows: the measured caret strip** (rev 2.5, V-8's fail branch). WinUI ignores the system caret blink time
     (`SetCaretBlinkTime(INFINITE)` mid-session or before launch, run 49188653274), so a focused input's caret keeps
     blinking. A Windows checkpoint with a focused input masks only the strip V-7 measured (1 × 19 px at 100 %, the
     caret's column inside the input, run 49185120734) — a narrow, Windows-only mask under item 3's bound, never the
     input; NC-input-style (§5.3) must still fail with it active.
  3. **A checkpoint that must keep focus** (the flow says so) masks only the **measured caret strip**: during
     calibration, the pixels that vary across the original's own captures of that checkpoint, inside the focused
     input's rectangle, bounded to a strip at most the platform's caret width plus 2 px wide (S1: 1 px, S4: 6 px at
     3×, S6: 2 px, S5b: 5 px) and the input's text height; on Android the selection handle's measured rectangle beneath
     it (S5b) is added. A varying region larger than that bound fails calibration (V-7). The rest of the input — its
     border, background and text — stays compared; NC-input-style (§5.3) proves it.
  4. **Android's status bar**: the mask is the measured icon-cluster rectangle that demo mode doesn't freeze on the
     platform's image (S10b: x 899–918, y 48–79 on API 37; none on API 35 in CI, S5b), never the whole bar.
  5. **Navigation bar and home indicator**: masked only where calibration shows variance, and only the indicator's
     glyph; the bar's background is app-controlled colour (the status bar and system bars take the app's theme) and
     stays compared.
- **PX5. Declared masks** (dynamic data, R12) are by AutomationId on the checkpoint (`Checkpoint("home",
  Mask("w21_hour_label"))`), never by coordinates. Each needs an **exception record** in `differences.md` (PO10)
  naming the id, the platforms, the reason (which fixture can't cover it, §10.2) and the owner's approval. The masked
  element's rectangle is compared between the apps **exactly**, unless calibration shows the original's own
  rectangle varying, in which case the tolerance is that measured variation (N9): a mask hides content, not layout. A target that is missing or ambiguous (PI3) fails the checkpoint. A masked element's text is still compared
  by PO2 unless its record says `textToo`, which needs its own approval. Settling ignores masked regions (PF5). The
  report draws every mask with its record.
- **PX6. The diff** (R8, m4). Both images must have the same size, else the checkpoint fails. Images are compared in
  **RGBA**; a pixel with alpha below 255 in either image is first composited over a fixed opaque background
  (`#FF00FF`) in both, so transparency differences show. A pixel differs when any channel differs by more than `tol`
  (calibrated, capped at 16). The checkpoint passes when, outside the masks, all three hold: (a) the differing pixels
  are at most `maxPct` of the unmasked area; (b) the largest **8-connected** cluster of differing pixels is at most
  `maxBlob`; (c) the mean absolute channel delta over the unmasked area is at most `maxMean` (catches a low-contrast
  global shift that stays under `tol`).
- **PX7. Thresholds per capture profile** (R8, T9). `parity/thresholds.json` holds `{tol, maxPct, maxBlob, maxMean}`
  per **capture profile**, a fingerprint in two parts. **Hard fields** change what is drawn: device model, OS runtime,
  capture size, scale and DPI, theme, locale, font scale, build configuration, MAUI version and the structural mask
  set's hash; a run whose hard fields have no calibration fails as *stale calibration* before comparing. **Soft
  fields** change the tools around it: runner image version, SDK patch, workload set, Appium and driver versions,
  client version; a soft-field change triggers the automatic `calibrate` job (§4.6), and the run proceeds with the new
  thresholds when they are within 2× of the recorded ones, without blocking; beyond that, it blocks for investigation.
  **A soft-field change also invalidates the non-pixel evidence it can affect** (U2): V-2 (observability), V-4
  (identifier authenticity), V-5 (foreign windows), V-6 (the Mac dialog) and the non-pixel controls are re-run for the
  changed driver, client or runner image before a gate — automatically, by the `calibrate` job invoking the harness's
  `premises` mode scoped to the changed soft fields (PH1); pixel recalibration alone never authorizes reusing them.
  A flow may tighten thresholds, never loosen them. **Rev 3.3 (K1):** a run computes its own profile from its first
  capture (the collected device fields plus the capture size, launch theme and configuration) and takes its
  thresholds from the book entry of exactly that profile; its report records the pixel mode, the profile, the
  entry's profile and calibration run. Only `judged` pixels are gate evidence.
- **PX8. Same pixels from the same build.** The original against itself, at every checkpoint, must be under the
  thresholds with §4's margin, else the run fails as *unstable original*.
- **PX9. Masked area is bounded.** A checkpoint whose masks (structural and declared) cover more than 5 % of the
  image fails as *over-masked*; a screen that needs more is not ready for comparison (R15: a fixture is missing).
- **PX10. Element-level captures are not substitutes.** The comparison is on the PX1 capture; an element screenshot is
  used only for the report's zoomed views.
- **PX11. The background on Windows.** Before the session the harness minimizes the runner's console window (S7);
  maximization (PX1) keeps the desktop out of the client area in any case.

### 3.6 Originals, patches and builds (PA)

- **PA1. Submodules, one per source repository**, at `parity/originals/<repo>` (`maui-samples`; later `eShop`,
  BaristaNotes' repository), each at a pinned SHA, `shallow = true`. `app.json` names the project inside one. The
  repo's own builds never initialize them; only the parity workflow does.
- **PA2. The patch** (`parity/apps/<app>/original.patch`) is applied with `git apply --check`, then `git apply`, to a
  copy (PA5). It may only: insert an `AutomationId="<literal>"` attribute into an existing XAML start tag, or a
  `{Binding …}` id under PI4's rule; add `AutomationId = "<literal>"` to an existing C# object initializer, or one
  statement `<existing view variable>.AutomationId = "<literal>";` on its own line directly after the view's
  creation. Ids are string literals (or PI4 bindings), never expressions. No other token changes; no whitespace-only,
  reflowed or reordered lines (m3).
- **PA2b. The seed seam** (rev 3.12, A909-1). A second patch kind besides AutomationIds: at a site listed in
  `app.json`'s `seedSites` (file and the original's line), an **argument-less** `new Random()` gains exactly one integer
  literal argument (`new Random(909)`); nothing else changes. `patch-check` verifies it on the Roslyn tree (the listed
  site, the empty argument list before, one literal after, no other token changed) and fails on an unlisted site, a
  listed site the patch doesn't seed, or any other change. The port uses the same literal at the matching site and
  consumes the generator in the same order. Its controls (the app's, with its port): the patched original launched
  twice gives identical boards; the unpatched original launched twice gives different boards (P6-15); a flow's tap
  sequence derived offline is **replayed at runtime** and must reach the win in both apps.
- **PA2c. A named baseline change** (rev 3.12, A909-4). An original may carry one `baseline.patch`, separate from its
  AutomationId patch, that together with the pinned submodule forms its **baseline root** (spec 910 PL2a): the tree every
  port links from and the original's closure builds on (the AutomationId patch applied on top; `fetch-original.sh`
  applies it first). Both patches' hashes are recorded in every report (`originalPatch`, `baselinePatch`); PA6 compares
  the baseline root's build with the original's closure's build. A baseline change is one of two kinds, each **named**
  in `app.json`'s `baseline` (id, reason, the upstream issue) and listed in every report's header (`baselineChanges`):
  1. **a package version**: only a `PackageReference`'s `Version` attribute changes, to a release that fixes a defect the
     original hits on the fork's toolchain (DeveloperBalance: Syncfusion.Maui.Toolkit 1.0.12 → 1.0.13,
     syncfusion/maui-toolkit#436, the Android launch crash); `patch-check` verifies one attribute and nothing else;
  2. **a source fix**, only for a **PC13 class-3 defect (a crash or data loss) in linked non-UI code**: it needs the
     defect's characterization evidence, a fixture that fails without the change, the owner's approval, an upstream fix
     on the owner's pending-approval list, and an **expiry when the pinned original moves**; its listed edits are exact
     (file, before, after) and `patch-check` verifies exactly those and nothing else. (None exists today: spec 910
     rev 1's candidate, O3, was withdrawn, spec 910 ⟨C21⟩.)

  A baseline change never touches UI code, and an upstream fix to the pinned original (PA8) retires it. `patch-check
  --baseline <patch> --app-json <app.json>` checks the baseline patch against the listed changes (an unlisted file, an
  added or deleted file, a second change or a missing field fails), then judges the AutomationId patch against the
  baseline root.
- **PA3. The patch proves itself.** `patch-check` parses every patched XAML file and compares its element tree with
  the original's: identical except the added `AutomationId` attributes; for C#, the patched files' Roslyn syntax trees
  equal the originals' after removing exactly the added initializer members and statements, with trivia compared too
  (whitespace changes fail). It emits the manifest (PI1) and the coverage list (PO11), checks the id rules (PI2,
  PI4), and runs in the harness's tests with fixture patches that smuggle a `Margin`, reflow a line, use a computed id
  or bind a non-allowlisted key — each must fail; rev 3.12 adds the seed seam's (an unlisted site, a computed seed, a
  second change on the line, two arguments, a string that reads like a site), PI4c's (a key off the allowlist, the id
  before the key's assignment, a member the constructor doesn't create, the prefix missing, two placeholders, a key
  assigned again, an id outside a constructor) and PA2c's (a second bump, an unlisted or added file, a listed change
  not made, an unnamed change, a source fix without its approval or expiry, UI code).
- **PA4. One identity for both apps** (R10). The port uses the original's `ApplicationId`, `ApplicationTitle`,
  display version and icon and splash assets (**linked** from the pinned original by the port's project — MSBuild items
  pointing at the original's files, spec 910 PL4 and PL9 — never copied or redrawn; rev 3.12, A909-0),
  so the OS chrome, window title and launcher show the same; the harness installs one app at a time (uninstall, then
  install) and records both apps' installed identity.
- **PA5. The same build, in the original's own closure** (R10, Q-2, Q-3). The original builds from a copy of its
  **repository subtree from the submodule's root down to the project** (every ancestor `Directory.Build.props` and
  `.targets`, `global.json` replaced by PH6's, the repository's `nuget.config` and the project's references), with the
  patch applied, with PH6's SDK and workload, `-p:MauiVersion=<the fork's>` (11.0.0 today, A1), **Release** (the
  only gate evidence; Debug only as PR feedback), the same RIDs, `-p:EmbedAssembliesIntoApk=true` on Android,
  `-p:WindowsAppSDKSelfContained=true` and unpackaged on Windows (A2). Build properties only; a source patch for a
  build concern violates PA2. Both apps' resolved dependency graphs (`project.assets.json`) are recorded; the shared
  MAUI and Windows App SDK packages must resolve to the same versions, else the run fails before comparing.
- **PA6. The patch's pixel check.** The unpatched and patched originals' launch screens are compared under PX (they
  can't run a flow without ids); a difference fails. §5.2's margin-patch control proves it can fail. AutomationId isn't
  spoken (D5; Apple's identifier isn't read by VoiceOver).
- **PA7. The patch is reviewed** like code: in the app's PR, `patch-check` green, PA6's pair in the PR.
- **PA8. Upgrading an original** moves its submodule SHA in its own PR: the patch re-applied (a conflict re-reviewed),
  recalibration, the controls rerun.
- **PA9. App acceptance.** An app is accepted for comparison only with its determinism fixtures (§10.2) and its
  manifest's coverage (PO11) reviewed.

### 3.7 Resets and device handling (PR, revision 1)

- **PR1. App-scoped reset adapters** (R13), one per platform, run before every `Launch` — and, where the harness
  controls the theme (Android, iOS; rev 3.2, J4), **light applied and read back** before every launch and at
  teardown, so no theme carries from one flow into the next; the launch theme is recorded in the report's fingerprint: iOS: terminate, then
  `xcrun simctl uninstall <udid> <bundle>` and reinstall (the app's container goes with it; the simulator and its WDA
  are untouched); Android: `am force-stop` and `pm clear <package>`; Mac Catalyst: terminate, then remove the app's
  container (`~/Library/Containers/<bundle>`), its preferences (`defaults delete <bundle>`) and saved state;
  Windows unpackaged: terminate, then remove the app's data directories (`%LOCALAPPDATA%\<publisher>\<app>` and the
  Windows App SDK's unpackaged settings for the app), resolved per app in `app.json`. On Mac Catalyst, deleting another
  app's container can raise a privacy prompt or fail with `EPERM` (macOS protects containers): that is a V-11 failure
  case, and the adapter then falls back to `defaults delete <bundle>` plus the app's own documented data paths, with
  the contamination proof rerun on that route (N7). Never a simulator, emulator or
  user-wide erase on shared devices.
- **PR2. Proof by contamination** (V-11): per platform, a flow writes a preference and a file through the app, the
  adapter resets, and a relaunch shows the defaults; on this Mac the simulators' WDA (8113, 8112) still answers
  `ready` afterwards. An adapter without that proof is not used.
- **PR3. Device fingerprint.** Every run records the device's model, OS build, screen size and density, locale, font
  scale, theme and animation scales; a fingerprint that differs from the calibration's fails (PX7).
- **PR4. Windows launch** (m11): the harness starts the exe, polls the process's main window handle every 250 ms for
  up to 60 s (an untitled window has one, A2), then attaches WinCore with `appTopLevelWindow`; no handle in 60 s is
  *app did not show a window* (an assertion, unless PK1's allowlist names the cause).
- **PR4a. Windows input normalization** (rev 2.9, V-9): before every launch the harness moves the mouse one pixel and
  back, so WinUI never draws the initial focus rectangle (it draws it only after keyboard input, which varied between
  sessions); the same for both apps.
- **PR5. Emulator lifecycle** (m11): the emulator runs with `-no-snapshot-save`; the harness kills it itself at the
  end (`adb emu kill`, then the process), within a bounded step (S10).
- **PR6. Android's fallback ingestion contract** (R4, m10). A local Android run (this Mac's `emulator-5560`) is
  accepted as Android's gate evidence only if its report bundle carries, and the `report` job verifies: the head SHA
  of the PR, the harness version and its own build hash, the device fingerprint (PR3), a calibration profile keyed to
  that emulator (never CI's), **both** control families run in the same session (PC and NC, §5), every app × flow ×
  checkpoint present, and the lock's journal line. A bundle missing any field is rejected. Mac Catalyst has no
  fallback.

### 3.8 Infrastructure, retries and the ledger (PK)

- **PK1. An allowlist of diagnosed infrastructure signatures** (R6). Each entry: a name, the matching rule (error
  text or state), the **owning process or window** (the Appium server, WDA, WDA-Mac, the UiAutomator2 server, the
  emulator, the runner agent, the package feed, a named system process) and the **lifecycle phase** where it may
  occur (`setup`, `session`, `install`, `launch`, `step`, `observe`, `teardown`). Seeded from the characterization:
  `appium-not-listening` (setup), `wda-build-timeout` (session), `mac2-server-startup` (session),
  `workload-feed-5xx` (setup), `launcher-anr` (owner `com.google.android.apps.nexuslauncher`, setup or launch),
  `runner-agent-tcc-dialog` (owner `hosted-compute-agent`, any phase, S11), `emulator-shutdown-hang` (teardown). An
  error matching no entry, or matching one outside its phase or owner, is an assertion.
- **PK2. The app first.** Before classifying any error, the harness checks the app under test: alive and foreground
  (`mobile: queryAppState`, `macos: queryAppState`, the Windows process). An app that crashed or exited is an
  assertion (*app crash*), whatever the driver error says.
- **PK3. App-requested dialogs are behaviour.** A system dialog owned by the app's process or raised on its behalf
  (a permission prompt, a share sheet, an alert the app shows) is part of the scenario. On iOS and Mac Catalyst a
  system prompt's requester is identified by the name in its text (`“Calculator” Would Like to …` vs `“hosted-compute-”
  …`, S11) together with the owning process the driver reports; a prompt naming the app is the app's: the flow answers it with
  `AnswerSystemPrompt` (the same for both apps), and an unexpected one is an assertion. The harness never dismisses
  it. Only a foreign window owned by an allowlisted owner is dismissed, once, and the dismissal is ledgered.
  **The foreign-window detector** (rev 3.0, V-5): at every observation, before the page source and again after the
  screenshot, the harness asks the platform what is in front — Android's focused window's package; iOS's active app and
  any alert; Mac Catalyst's frontmost process and any process showing a dialog; Windows' foreground window's process and
  any **top-level** window of another process that is visible, uncloaked, above the app's in z-order and overlapping its
  visible frame. A window of the app's own process is behaviour (this rule's first paragraph), never a foreign window.
  A sighting makes that checkpoint an error; the flow is retried only when PK1's allowlist names it (the runner agent's
  prompt, `runner-agent-dialog-at-observation`, which requires the dialog's **text** to name the requester
  `hosted-compute-` — rev 3.1, H3), never its assertions (PK4), and only with the app still alive. A dialog whose text
  names the app is the app's (this rule's first paragraph): an assertion. On Mac Catalyst the detector leaves out the
  app's own windows altogether (rev 3.2): an in-app alert is behaviour, compared by the oracles. The Mac watcher answers only the runner
  agent's prompt, and each answer is a dismissal in the report (PK5).
- **PK4. Never retry an observed assertion.** A flow that has produced any assertion failure (a comparison, an
  `Expect`, *unsettled*, *missing id*) is never retried, even if an infrastructure error follows; the flag persists
  across attempts (rev 3.1, 3.2): on the port, what an attempt already captured is compared before any retry under
  **every enabled oracle, pixels included** (judged with the run's thresholds), and a failure there is an observed
  assertion (J2). Retries: at most 2
  per flow per platform, from a fresh session and a reset launch, never resuming mid-flow; a flow that passes on a
  retry is *passed after retry* in the report.
- **PK5. A durable ledger** (R18). Every retry and every dismissal writes an immutable JSON record (run, job,
  attempt, app, platform, flow, step, phase, signature, owner, outcome, timestamps) into the run's artifact; the
  `report` job appends the run's records as one commit to the fork's append-only `parity-ledger` branch (no
  force-push; the job verifies the parent) and renders `flake-ledger.md` from that branch's history.
- **PK6. Recurrence.** A signature seen 3 times in 30 days of ledger history needs a root-cause entry (fixed, upstream
  issue, or a runner limitation with the owner's acceptance) before the next gate; the `report` job computes it from
  the branch and fails a gate run that lacks one.
- **PK7. No quarantine.** A flaky comparison is an unstable checkpoint (PX8) or a real nondeterminism in the port;
  both are fixed, never skipped.

## 4. Threshold calibration (revision 1, R8)

1. **Noise, all pairs.** Per capture profile (PX7) and platform, run every **normal** flow of the three control apps
   (Calculator, WeatherTwentyOne and ParityFixture; ParityFixture's **diagnostic** flows — the looping animation, the
   sole-fallback page, the injected windows — are excluded from the calibration corpus and run only as controls)
   **original against original** `N = 10` times (fresh sessions, reset launches), and diff **every pair** of the N captures of
   each checkpoint (45 pairs), recording per pair the differing-pixel count, the largest 8-connected cluster and the
   mean delta at each tolerance from 0 to the cap (**3**, rev 3.6; was 16).
2. **A tolerance per checkpoint** (T8; rev 3.6, **rev 3.11**). Each checkpoint gets **its own tolerance**: the smallest
   (≤ the cap of **3**) at which at least 99 % of **its** pairs show 0 differing pixels — so noise under what a checkpoint
   needs isn't instability (iOS 27's floating tab bar redraws its glass ±1–2 per channel between sessions: 262 px at Δ2,
   run 53244691588; Android's Calculator `nine-times-four`, one session in ten: 2,520 px at Δ3, run 53327281615), and **one
   noisy checkpoint never loosens another** (rev 3.6's single profile-wide tolerance judged stability at tolerance 0
   when 99 % of all pairs were identical and left the Android profile out). A checkpoint **no tolerance up to the cap**
   settles is **unstable** (PX8), and so is one whose maxima at its own tolerance exceed **max(10 × the platform's
   median checkpoint, 4 × that metric's floor)** — 0.04 % of pixels, 16 px of cluster, 0.2 of mean delta — so a platform
   whose median is 0 (the usual case, §2.4) still has a finite, floor-derived limit. **An unstable checkpoint is a named
   per-checkpoint pixel coverage loss** on its profile (rev 3.11), `loss:pixels-unstable:<profile>:<app>/<flow>/<checkpoint>`
   (the profile's first 12 hex digits) with its tolerance-0 noise (pixels, largest delta): its pixels are not compared
   (every report judged with the profile lists it, `pixelLosses`, and its runs record it under coverage), its other
   oracles are, and **the gate requires each to be approved** in `parity/coverage-losses.json` (an `approvedBy`) — an
   unapproved one fails the gate. The profile is recorded with it.
3. **`tol`** (rev 3.11): per checkpoint, as above, recorded with the profile (`tolerances`); a checkpoint the calibration
   never saw is judged at tolerance **0**. **What it absorbs is recorded** (rev 3.6): per checkpoint whose tolerance is
   above 0, the tolerance-0 noise — differing pixels and the largest channel delta — and the tolerance, in the profile's
   record and every report judged with it (`tolAbsorbs`), e.g. *iOS tab bar 262 px at Δ2 (tol 2)*. The tolerances and the
   unstable checkpoints are part of the §4.6 authority check.
3a. **The positive control at the calibrated tolerance** (rev 3.6). In the same calibration run, every **pixel-only**
   negative control required *Caught* on the profile (NC-theme-dark, NC-input-style, NC-range-stepper where pixels carry
   it, NC-offset-win, NC-chrome-win, …) is re-diffed from its images at the derived thresholds — **at the tolerance of
   the checkpoint it fires on** (rev 3.11), an unstable checkpoint being no evidence — and must still be caught;
   its **margin** (the largest ratio of a branch's value to its threshold) is recorded with the profile and shown in every
   report judged with it (`controlMargins`). A control that drops to not caught because of `tol` — or a profile with no
   pixel-only control in the run — **fails calibration for the profile**; a size mismatch is never a control's evidence.
   **The expected set is exact** (rev 3.7): every mandatory app's control that applies to the platform, is required
   *Caught* there and is caught by pixels there (its alias included) must be present **exactly once among the reports of
   this profile** (filtered by profile first: a calibration run holds every platform's legs, rev 3.8), with a report whose checkpoints are all **reached and settled** and whose images load — a missing, duplicated,
   other-profile, unreached or unsettled control fails the profile. A margin under the mutant ladder's 4× (§4.5) is
   reported and flagged.
3b. **Theme sentinels** (rev 3.7, 3.8). In the same run, each declared sentinel of each app is validated on the
   original's light and dark launches (ParityFixture's `theme` flow, N sessions), **per post-switch checkpoint**: read in
   every session, **uniform** in both readings (at least 95 % of its region's pixels within Δ8 of the region's median —
   an ink-free surface; a region whose content changes is never validated), moving the expected way, by at least 24
   (luminance, 0–255). The checkpoints where it validated and its smallest move are recorded with the profile: the runs
   are obligated to read it there and judge with half the move. A duplicated sentinel id, a declared sentinel validated
   nowhere, or one read but failing at a checkpoint, fails the profile. A reading that isn't the visible page surface
   (clipped, outside the content area, under the chrome, too small — rev 3.9) is a miss, so never validates. The
   sentinel records are part of the §4.6 authority check: `parity/thresholds.json` must carry the branch's sentinels,
   minima and validated checkpoints exactly (rev 3.9).
3c. **The original runs clean** (rev 3.7): a calibration session with an error, **any failed expectation**, an unsettled
   capture or a skipped step is a flow error, and a profile with a flow error isn't recorded.
4. **`maxPct`, `maxBlob`, `maxMean`**: 2 × the maximum over the stable checkpoints' pairs, each at its checkpoint's
   `tol`, with floors of 0.01 %, 4 px and 0.05.
5. **The mutant ladder must clear them** on every platform and both control apps where it applies, each with the other
   oracles ablated (§5.3): L1 one glyph (a label's single character replaced by one of the same advance width, the
   text oracle ablated); L2 a 1-px border's colour (Δ 32 in one channel); L3 a 1-px shift of one element; L4 a
   low-contrast global colour shift (the page background Δ 6 in one channel, under `tol` per pixel). Each rung must
   exceed at least one threshold by 4×, and the ladder must trip **each** branch alone at least once (L1 or L3 the
   cluster branch with `maxPct` and `maxMean` relaxed to infinity; L4 the mean branch with the others relaxed; a
   rung or a synthetic fixture the percentage branch alone), so no branch is dead. A rung that doesn't clear fails
   calibration: the fix is better normalization.
6. **Record and recalibrate** (T9, N4). The `calibrate` job writes the thresholds and noise table for a profile as one
   commit to the fork's append-only `parity-calibration` branch (`thresholds/<profile-hash>.json`; the repo's
   `parity/thresholds.json` is a reviewed copy for the profiles a gate uses). **The branch is authoritative**; the
   `report` job checks that `parity/thresholds.json` equals the branch's entry for every profile the run used, and a
   mismatch fails the run (rev 2.3; implemented in rev 3.5: `report --gate --calibration <the branch's thresholds/>`
   compares calibration run, platform, hard fields and thresholds; a profile missing on either side fails). A run looks its profile up there; when a
   calibration is pending, the run's pixel comparisons wait for the `calibrate` job, which runs first in the same
   workflow (a run never compares with another profile's thresholds), and its non-pixel oracles follow U2 (PX7). A **hard-field**
   change needs a new calibration before any comparison in that profile. A **soft-field** change starts the automatic
   `calibrate` job: thresholds within 2× of the recorded ones are recorded and used without blocking (the drift is
   reported); beyond 2× the profile is blocked for investigation. Monthly, the same job runs unprompted.

## 5. The controls (the gate's tests)

### 5.1 The control apps

Calculator (A4) first: deterministic, one page, text, buttons, enabled state, pixels. **ParityFixture** (revision 1)
is the harness's own plain-MAUI app, grown from the probe (`samples/maui/ParityProbe`): one page per field family —
switch, check box, radio buttons, slider, stepper, entry with a placeholder, picker, tabs, a two-level stack, a modal
page, a templated list with keys and one without, a page with a looping animation — with AutomationIds of its own (it
is its own original, so it has no patch). It carries the field-level mutants and the premises that Calculator and
WeatherTwentyOne can't exercise; it is never a parity target. It is the **third control app** (confirmed by the
orchestrator after revision 2). WeatherTwentyOne (A5) adds
navigation (tabs on phone, flyout on desktop), a Settings page with radio buttons, templated lists (item identity,
PI4–PI6) and dynamic data. Before it is a control, its dynamic data is resolved (Q-1, R15): the clock fixture (V-12)
for its `DateTime.Now`-derived hours; the live-wind timer (every platform but Android) and `Task.Delay` panel by
checkpoints that settle (PF5) or, where they never do, an approved mask record (PX5) on the wind widget only; the Map
tab's `WebView` (network) excluded from every flow with an approved coverage record. PC2's flows are Home, Favorites
and Settings, with those fixtures; its dynamic data is "defined" when its declared masks total ≤ 5 % (PX9).

### 5.2 Positive controls (every "no difference" can see a difference)

| Control | Run | Must |
|---|---|---|
| PC1 | Calculator original vs itself, every flow, four platforms | 100 % of checkpoints pass on every oracle; 0 differences used; PX8's margin |
| PC2 | WeatherTwentyOne original vs itself (§5.1) | as PC1, with its approved masks only |
| PC3 | The patch: unpatched vs patched launch screen, both apps, four platforms | equal within the thresholds; `patch-check` green |
| PC-nv | **Non-vacuity**, on every PC1/PC2 run | every manifest id of the page present in the original's observation; every compared field observed at least once per platform (else it is listed *not observed*, not counted as compared); no capture uniform (a single colour over more than 95 % of the unmasked area fails) |
| PC-fw | **Foreign window**, per platform (N6) | two injections each: a **system alert** over the app (iOS: an alert from another app or `simctl` push; Android: a system dialog from another package; Mac Catalyst: an `osascript` dialog; Windows: a message box from another process) and a **foreground change** (another app or window brought to the front); each is detected before the next observation, every time (V-5) |
| PC-sb | **Status bar**, iOS and Android | the same checkpoint captured with PX2's normalization deliberately off across a minute boundary fails pixels (S3, S5) |
| PC-st | **Settle**, every platform | ParityFixture's looping-animation page reads *unsettled* |
| PC5 | ParityFixture original vs itself, four platforms | as PC1 |
| PC-pa6 | **PA6, two independent halves** (T7) | (a) `patch-check` rejects a fixture patch adding `Margin="1"` (headless); (b) the PA6 comparator, fed two **deliberately different launch captures** (the patched original and the NC-pixels L3 build, which takes the mutant path, not the patch path), fails. Neither half uses a production bypass: there is no switch that skips `patch-check` or forces PA6 to compare a rejected patch |
| PC-fx | **Fixtures, deterministically** (Y5) | WeatherTwentyOne run twice with the clock fixture set to two different targets, 10:00 and 11:00 local, must fail text on the hour labels; the same target twice must pass (V-12) |
| PC4 | The harness's headless tests (§5.4) | green |

### 5.3 Negative controls (mutants)

Each mutant is a patch on top of the AutomationId patch, built as the "port" in Release and run against the
unmutated original. Each must fail **its target oracle with the others ablated** (`--oracles <name>`), on every
platform where V-2 shows that field observed **for that role**; where it isn't, the table says whether pixels must
catch it (state and range fields) or the field is reported uncovered (accessibility metadata). One mutant per field and
control shape (T1), so a failure names one cause; **its full gate run must exit non-zero** (m6).

| Mutant | Change | Must fail |
|---|---|---|
| NC-text | Calculator: the `C` button reads `AC` | text |
| NC-missing-id | Calculator: one button's AutomationId removed | text (*missing id*) |
| NC-missing-page-id | Calculator: the page's AutomationId (`calc_page`) removed (rev 2.6) | navigation (`pages`, PI1a) |
| NC-enabled | Calculator: the `%` button starts disabled | state (F5) |
| NC-checked-switch | ParityFixture: the switch starts ON instead of OFF | state (F6 on the switch role) |
| NC-checked-checkbox | ParityFixture: the check box starts checked | state (F6 on the check-box role) |
| NC-selected-radio | WeatherTwentyOne Settings: another theme radio button checked at launch; ParityFixture: the same on its radio group | state (F7 on the radio role) |
| NC-selected-tab | WeatherTwentyOne: another tab selected at launch (phone) / flyout item (desktop) | state (F7 on the tab role) and navigation (tab) |
| NC-range-slider | ParityFixture: the slider's initial value 0.3 → 0.4 | range (F9 on the slider role; Android's raw progress included) |
| NC-range-stepper | ParityFixture: the stepper starts at its minimum (0) instead of 1 (rev 2.8) | **pixels** (rev 2.5: F9 on the stepper role is observed on no platform; only the bound, a disabled minus, is visible) |
| NC-range-stepper-interior | ParityFixture: the stepper starts at 2 instead of 1 (rev 3.0) | **Uncovered** on every platform (it must survive: a catch makes the coverage loss `loss:stepper-interior-value` stale) |
| NC-range-small | ParityFixture: the slider's value changed by an amount **sized per platform** (Y3): above that platform's read precision (V-2; iOS: at least 1 %) and below one pixel of thumb travel in that capture profile, pixel identity of the thumb verified per profile | range on every platform where such an amount exists; where none exists (the precision is coarser than a pixel of travel), sub-precision changes are reported **uncovered** for that platform |
| NC-role-alias | ParityFixture: a `Switch` replaced by a `CheckBox` with the same id and state | role where F2 distinguishes them; on iOS (and Mac Catalyst, if aliased there) **pixels only**, stated (T2) |
| NC-role | ParityFixture: a `Button` replaced by a `Label` with the same id and text | role, on every platform (each distinguishes them) |
| NC-a11y-label | ParityFixture: one button's `SemanticProperties.Description` changed | accessibility (F11) |
| NC-a11y-hint | ParityFixture: one entry's `SemanticProperties.Hint` changed | accessibility (F12) where observed; else reported **uncovered** (never pixels) |
| NC-a11y-heading | ParityFixture: one label's `SemanticProperties.HeadingLevel` removed | accessibility (F13) where observed; else **uncovered** |
| NC-item-missing | WeatherTwentyOne: one keyed favourite left out of the list | text (*missing id* of the keyed item, PI5) (T5) |
| NC-item-reorder | ParityFixture: its unkeyed list's items reordered | text on the viewport slots (T5) |
| NC-nav-tab | WeatherTwentyOne: the Favorites tab shows the Settings page | navigation (pages) |
| NC-nav-back | ParityFixture: the pushed page with `NavigationPage.HasBackButton = false` | navigation (back) |
| NC-nav-pop | ParityFixture: the second level's back goes to the root (`PopToRootAsync`) | navigation (pages after `Back`) |
| NC-noop-action | ParityFixture: navigation unchanged; the nav flow's action fails (the push button's id renamed) (rev 3.1, H2) | **Inconclusive, because of a port error at `WaitFor(fx_push)` with `NoSuchElementException`**, shown by a fresh report of this mutant (`expectFailure`, rev 3.2, 3.3; no capture after a failed action; a catch would mean a failed action counted as evidence) |
| NC-launch-config | ParityFixture: `parity_launch` reports the fixture unmutated (rev 3.11) | **Inconclusive, because of a `launch` failure at `VerifyLaunch(parity_launch)`**, from a fresh report of this mutant (`expectFailure`): the launch check's positive control, required once per platform; a check that always passed would leave it Survived |
| NC-nav-modal | ParityFixture: the stack's page pushed modally instead | navigation (modal where observed; on Windows and Android, where modal depth has no trace, title, back and tab, rev 2.8) |
| NC-pixels L1–L4 | §4's ladder | pixels, each branch |
| NC-input-style | ParityFixture: the entry's border colour changed (Δ 32), checkpoint with the entry focused and the caret strip masked | pixels (PX4.3 keeps the border compared); **on Android** (rev 3.0, S3; no kept focus there) on the unfocused checkpoint |
| NC-chrome-win | Windows: the navigation bar's background colour changed | pixels (PX1's client area includes chrome) |
| NC-offset-win | Windows: the whole content offset 2 px down | pixels and PX1's origin check |
| NC-mask | WeatherTwentyOne: a masked element's text changed | text (PX5: masks don't hide text) |
| NC-mask-geometry | a masked element 4 px wider | PX5's geometry check |

### 5.4 Headless tests (`tests/Reactor.Parity.Tests`), with the mutant each must catch

| Test | Oracle | Mutants |
|---|---|---|
| Diff engine | identical → 0; one pixel over `tol` → 1, under → 0; inside a mask → 0, the same outside → counted; a diagonal pair of pixels whose 4- and 8-connected cluster sizes differ (2 vs 1+1) → `maxBlob` 2 (positive control of the connectivity, R3); RGBA: an alpha-only change counted; size mismatch fails | equal-returning comparator; mask after counting; 4-connectivity; alpha ignored |
| Thresholds | each of (a), (b), (c) alone at, under and over its limit with the other two relaxed | `or` for `and`; a dropped branch; `<` for `<=` |
| Calibration | synthetic noise tables → documented thresholds; an outlier checkpoint excluded and reported; **a platform whose median checkpoint is 0 with one checkpoint at 5× a floor → that checkpoint unstable (T8)**, and one at 2× a floor → stable; a ladder rung that doesn't clear fails | floors dropped; outliers absorbed; a pure 10×-median rule (vacuous at median 0); the 4× separation unchecked |
| Profile | a hard-field change without a calibration is rejected; a soft-field change triggers `calibrate` and passes within 2×, blocks beyond (T9); the control-currency hash changes when any of its inputs changes and only then (T10) | a partial fingerprint; soft fields treated as hard (blocking) or hard as soft; a hash missing an input |
| Manifest and identity (PI7) | recorded chrome-heavy sources per platform → only manifest ids compared; Android prefix stripped; iOS ambiguity detected; bound-key items, viewport slots and a recycled cell carrying its current item; the union manifest (existing + added ids); iOS label fallback without a genuine id (sole fallback) rejected; duplicate and missing ids; page ids split off as navigation subjects, a missing page id failing navigation (rev 2.6, PI1a); **rev 3.0 (S1):** on the recorded iOS identity source `pages` is the content page only and `tabs` the tab bar's ids, the content id removed with its tab alias kept fails `pages`, a page id present only as a label fallback (or absent from the identifier set) is rejected; iOS slots authentic by their base id | a filter that admits chrome ids; prefix kept; slots ordered by document order without visibility; a fallback `name` accepted as the id; tab aliases counted as pages |
| Normalizer and observability | each platform's recorded record → the neutral record; a field marked *read* absent from the source is fetched, one marked `—` is `not observed`; `not observed == not observed` is never a pass | null-equals-null; a switch's `0` read as true |
| Observation compare | each of missing id, extra id, text, state field, role, range, focus, a11y, nav field changed alone → exactly its oracle fails | an extra id ignored; trimming |
| differences.md | a scoped entry covers exactly its scope; a stale one fails; one without approval is rejected | scope ignored |
| patch-check | the real patches pass; PA3's smuggling fixtures fail; the manifest and coverage lists emitted | a check that greps added lines |
| Navigation chrome and focus (rev 3.0) | recorded level-1 sources per platform (Windows, Android, iOS): title, back and tab read; NC-nav-back's port differs on back alone; NC-nav-modal's port loses title, back and tabs; Shell bottom tabs name the selected tab; Windows' focused manifest element (PO7) | back always true; tab read from the wrong container; HasKeyboardfocus ignored |
| Report merge and gate (rev 3.0, 3.1) | legs merged with images rebased; gate mode wants exactly the flows' checkpoints per idiom (missing, duplicate, unexpected and a disagreeing exit code each fail); named coverage losses and control verdicts listed; **rev 3.1:** a step failure with every checkpoint passing, a flow error after the last checkpoint and a Failed cell each fail (H1); a skipped step fails unless inventoried (H5); the exact control set — missing, duplicate, undeclared, none run, wrong outcome (H4); Debug evidence rejected (H6); a diagnostic or unsettled capture never passes and is evidence for navigation only (H2) | flow failures ignored; duplicates allowed; expected keys ignored; a diagnostic capture counted for every oracle |
| Platform-scoped flows (rev 3.4, 3.5; PF1) | a flow declared for Android and iOS is expected by the merge only there; elsewhere it's a skipped `Flow` step that fails unless inventoried with an approver (unapproved or another platform's entry: still fails) | the platform filter removed: the Windows expectation fails; approval ignored: the unapproved case passes |
| Independent scale, recorded-source chrome, required metadata (rev 3.10) | a 2× capture at a 3× device, a 1× claim of a 3× capture, 2 px of fractional clipping and an unknown scale are misses; ±1 px passes; the four recorded sources give their content areas and bars (Windows' title row, tabs and command bar; Mac's title bar and tab bar; iOS without the full-window Toolbar); a sentinel across them is a miss, one below them counts; Android's and iOS's missing or malformed metadata is a miss | the scale inferred from the sample, the old Windows selector, missing bars accepted: their tests fail (mutation-checked) |
| Sentinel region, clock bracket, sentinel authority, fixture identity (rev 3.9) | a whole visible surface at 3× counts; a 2×2, a too-low or too-narrow sample, a clipped one, one past the screen's edge, one under the tab bar or the status bar is a miss; a capture crossing the hour during its settle fails; a changed minimum, a removed checkpoint or a missing sentinel record fails the authority check; ParityFixture's flows force the launch check; a restore that doesn't take fails | the chrome exclusion, the second clock check and the sentinel comparison removed: their tests fail (mutation-checked) |
| Sentinel obligations, uniformity, retries, identity, clock re-check, profile filter (rev 3.8) | a miss where validated fails, never-validated is invariant; a text-bearing region neither validates nor passes, a duplicated id is refused, a partially read sentinel isn't validated; a sentinel failure or an observed assertion blocks a retry, a clock failure is retried only without one; a mutant-only fixture run expects xaml; the clock leaving its bucket during a session start fails and the retry lands back in it; a control on two profiles is one per profile | a miss read as invariant, uniformity ignored, the sentinel verdict left out of the retry decision: their tests fail (mutation-checked) |
| Clock, controls, theme, calibration (rev 3.7) | the zone set at every change and read back, a zone that doesn't take failing; an hour boundary; the date bucket kept across UTC 19:59/20:01 (−9, then −10, never +14); a run past its bucket failing; the first zone restored — the exact pixel-control set from the registries (aliases, platforms, Uncovered excluded), and missing, duplicated, other-profile, unsettled, unreached or uncaught controls failing; a margin under 4× flagged — theme sentinels: a theme-invariant dark screen failing, a mid-grey themed screen passing, an unvalidated sentinel invariant, calibration validation (never read, wrong way, under the floor) — a failed expectation failing a calibration session | set-once and hour-only buckets: their tests fail (mutation-checked) |
| Calibration guards (rev 3.6) | a large blob under the platform's tolerance (Δ2) is stable and recorded as absorbed; the same blob at Δ8, above the cap of 3, is unstable and never absorbed; a pixel control at or under `tol` drops to not caught, one over it is caught with its margin, a size mismatch is no evidence | stability judged at tol 0: the Δ2 blob unstable (the test fails); a size mismatch counted as caught |
| Thresholds before retries (rev 3.5, G4) | with a book loaded through `ThresholdsBook.Load`, resolving from the first capture makes a pixel-only mismatch block the retry (before resolving it can't — the control); another profile stays uncalibrated, and the first capture fixes the profile | resolution deferred to comparison time: the retry is allowed |
| Flow evaluation and theme (rev 3.2) | a port's intermediate failed expectation with an equal final checkpoint fails (J1); a pixel-only mismatch before an allowlisted sighting forbids the retry and the port error stands, and without pixels enabled the same pair passes (J2); the three control registries load through the loader, a missing or empty one throws (J3); a failing theme command, a switch that doesn't take and a theme left dark are each rejected, and the launch reset restores light (J4); an inventoried skip needs an approver; an expected Inconclusive needs its failure kind | expectations as notes; pixels left out of the retry check; a missing registry read as no controls; the read-back skipped; no reset between flows |
| Error taxonomy | each allowlisted signature in and out of its phase and owner; the runner agent's prompt seen at an observation is infrastructure only when its text names `hosted-compute-`, an app-named UserNotificationCenter dialog, a dead app and another phase are assertions, and an observed assertion is never retried (rev 3.1); an app crash under a driver error → assertion; an app dialog → assertion; an unknown error → assertion; no retry after an assertion | unknown errors retried; owner ignored |
| Ledger | records appended immutably; the recurrence rule over a synthetic history | overwritten records |
| Gate verdict | cardinality (every app × platform × flow × checkpoint once), PC and NC evidence present, current and of this profile; a missing platform; a stale control; an ingested Android bundle missing a PR6 field | a missing platform passes |

## 6. CI (revision 1: R4, R14, R16)

`.github/workflows/parity.yml`. **Triggers**: pull requests touching `parity/**`, `tools/Reactor.Parity/**`,
`tests/Reactor.Parity.Tests/**`, the workflow, `src/Reactor.Core/**`, `src/Reactor.Maui/**`,
`src/Reactor.Maui.Packaging.props`, `Directory.Build.props`, `Directory.Build.targets`, `Directory.Packages.props`,
`global.json`, `nuget.config` and `parity/toolchain.json` (the renderer's dependency and build closure); a **nightly
schedule** that runs both control families (`controls` mode) on the fork's `main` and on every open parity PR's head;
dispatch (`app`, `platforms`, `mode: run|calibrate|controls`).

| Job | Runner | Does |
|---|---|---|
| `headless` | `ubuntu-latest` | `tests/Reactor.Parity.Tests`; `patch-check` for every app |
| `build-apple` | `xcode-27` | submodules; PH6's SDK and workload set; Xcode 27.2; both apps and, in `controls` mode, the mutants, **Release**, for the iOS simulator, Mac Catalyst and Android (APK); dependency graphs; artifacts |
| `ios` | `xcode-27` | the hermetic Appium (PH2); a cached or downloaded WDA (V-13); an iPhone 18 Pro on iOS 27.2; PX2; `run` |
| `maccatalyst` | `xcode-27` | WDA-Mac from cache (V-13); `automationmodetool enable-automationmode-without-authentication`; the runner agent's dialog handled before the session (V-6, a gate item); `run`. **Mandatory, hosted; no local substitute** |
| `android` | `ubuntu-latest` | KVM; the emulator (API 35 `google_apis` x86_64, `pixel_7`, 4 cores, 4 GB, `-no-snapshot-save`, animations off); `hide_error_dialogs`; the ANR settle loop; demo mode; `run`; the emulator killed by the harness (PR5) |
| `windows` | `windows-latest` | PH6's toolchain; both apps Release, self-contained, unpackaged, x64; the console minimized; the caret blink off (PX4); launch-and-attach (PR4); `run` |
| `report` | `ubuntu-latest` | merges the fragments (and a PR6 bundle if Android fell back); verifies profiles, cardinality and control currency; renders the HTML; appends the ledger (PK5); applies the gate verdict (§9) |

**Control currency** (R14, T10, rev 2.1, Y4, U1): control evidence is keyed by **one content hash per control app**,
covering its complete scenario and configuration closure: the harness's source, `parity/toolchain.json`, the capture
profile's hard fields, and for that app its original's submodule SHA and patch, its flow project and sources,
`app.json`, the emitted manifest, its fixtures and its `differences.md` records (approved differences, masks and
coverage records), and its mutant patches. **The renderer** (`src/Reactor.Maui/**`, `src/Reactor.Core/**` and the
build and props files they depend on: `src/Reactor.Maui.Packaging.props`, `Directory.Build.props`,
`Directory.Build.targets`, `Directory.Packages.props`, `global.json`, `nuget.config`) is in **ParityFixture's hash only**:
its Reactor variants are built from it, while Calculator's and WeatherTwentyOne's originals and mutants aren't. A gate
run is rejected if, for its apps and platforms, no passing control evidence carries the current hash. The nightly run
executes all controls regardless. **Build-cache keys are separate from evidence keys**: builds are cached by their
build inputs only (sources, patch, toolchain, configuration; for **ParityFixture, the renderer too**: its Reactor
variants are built from `src/Reactor.Maui/**`, `src/Reactor.Core/**` and their build and props files, rev 2.3), so a flow or record change re-runs the controls without
rebuilding, and a cached build never stands in for evidence.

**Budgets** (R16, T10): each platform job ≤ 60 minutes for one app's `run` mode and ≤ 120 minutes for complete `controls` mode (Calculator, WeatherTwentyOne and ParityFixture, every PC and NC, **builds included, cold cache**), calibration budgeted separately, and `build-apple` with its own budget (Y4), all measured in 5-1 (V-13); a
job that exceeds it is split by flow (matrix), never by dropping checkpoints. The levers, by K7's measurements: one
page source per checkpoint (PO1); supplementary reads only where §2.7 requires them; WDA and WDA-Mac reused (cache
keyed by driver version and Xcode build, or `download-wda-sim`); app-scoped sources on Mac2 where its source
capabilities allow (V-13); one job per platform, in parallel.

**Android's fallback** is PR6's contract only. **Mac Catalyst has none** (R4): if V-6 can't make the runner agent's
dialog reliable in 5-1, the gate stops and the owner chooses among the measured options.

## 7. Flakes

PK1–PK7 (§3.8) are the flake policy. In short: retries only for allowlisted infrastructure signatures with their
owner and phase, never for an assertion or after one; the app's own crash and dialogs are behaviour; every retry and
dismissal is an immutable, durable ledger record; recurrence forces a root cause before the next gate.

## 8. Per-driver table (the harness's adapters)

| | iOS (XCUITest) | Android (UiAutomator2) | Mac Catalyst (Mac2) | Windows (WinCore) |
|---|---|---|---|---|
| Find by AutomationId | `accessibility id` (D4; PI2's ambiguity rule) | `id`, package prefix stripped (D5) | `accessibility id` (0.5–1.4 s, D6) | `accessibility id` (D1) |
| Observation | source + F7 read where `traits` lacks it | source | source; F8 derived | source + F6, F7 reads; F9 read (V-2) |
| Range value | `value` (`30%`, whole percents) | the raw native progress from `text` (T6), compared exactly where V-2 shows it stable | `value` (`0.3`) | `windows: getValue` / `LegacyValue` (V-2, m1) |
| Back | W3C *back* | the Back key | the navigation bar's back button | `NavigationViewBackButton` |
| Screenshot | device, status bar overridden | device, demo mode, icon-cluster mask | window element, default size | maximized client area (PX1) |
| Reset | uninstall + install (PR1) | `pm clear` | container + defaults | app data directories |
| Launch | `activateApp` | `activateApp` | `macos: activateApp` | exe + handle poll + attach (PR4) |
| Theme | `mobile: setAppearance` (V-15) | `cmd uimode night` (V-15) | system appearance (V-15) | system or app setting (V-15) |

## 9. The gate

Phase 5 passes when, **in CI** (Android by PR6's contract if V-14 fails; Mac Catalyst hosted only):

1. `headless` green; `patch-check` green for Calculator and WeatherTwentyOne, their manifests and coverage reviewed;
   ParityFixture built and its own manifest emitted.
2. Calibration (§4) has run on all four platforms with N = 10 and written `thresholds.json` per capture profile; the
   ladder clears on every platform; no checkpoint of PC1/PC2 is unstable.
3. PC1, PC2, PC3, PC5, PC-nv, PC-fw, PC-sb, PC-st, PC-pa6 and PC-fx pass on all four platforms (PC-sb on iOS and Android),
   in **gate mode**: every app × platform × flow × checkpoint present exactly once, no skip outside the inventory,
   the verdict and the exit code agreeing, the controls current (§6).
4. Every mutant of §5.3 fails as required on every platform it applies to, with the ablation, and its full gate run
   exits non-zero. Gate mode (rev 3.1, H1, H4, H6) checks the exact control set per app × platform (each applicable
   mutant once, as required), rejects any structured flow failure or Failed cell outside the skip inventory, requires
   `parity/coverage-losses.json`, and accepts Release evidence only; its exit is the job's. It also rejects any gated
   leg whose pixels weren't judged with thresholds of its own capture profile (rev 3.3, K1). The control registries of
   ParityFixture, Calculator and WeatherTwentyOne are required: a missing or empty one fails (rev 3.2, J3).
5. The reports for (3) and (4) are attached to the PR (§11).
6. Every 5-1 premise below has passed, or the design has been revised and re-reviewed for the one that didn't.
7. pr-review (both families) and verification rounds as for every phase.

### 9.6 5-1 premises (each with its pass/fail criterion)

Nothing that depends on a premise is built before it passes. "10/10" means ten fresh, reset launches; premises on
fields run on ParityFixture (§5.1), whose pages exist in a XAML, a Reactor direct and a Reactor Controls variant so the
three are compared as in §2.3.

| # | Premise | From | Pass | Fail → |
|---|---|---|---|---|
| V-1 | Supplementary reads are affordable, or an enriched snapshot exists | R1, K7 | on each platform, a checkpoint with 20 manifest ids and §2.7's **read** fields observes in ≤ 3 s (≤ 6 s on iOS, rev 2.5: page source median 731 ms, max 2.4 s, plus the JSON source → ≈ 1.5 s median, ~5 s worst, run 49174787835; ≤ 15 s on Mac Catalyst), measured on ParityFixture 10/10 | an enriched snapshot per driver (e.g. a source with extra attributes), else the budget is revised and re-reviewed |
| V-2 | Every §2.7 cell an oracle uses is observed, **per role**, on the XAML variant (T1, T6, Y1–Y3) | R1, R11, R17, m1, T1, T6, Y1–Y3 | for **every** cell a state, range, role or accessibility oracle would use (**src**, **read** and **read?**), on each role ParityFixture has for it (switch, check box, radio, tab, list item, slider, stepper, entry, button, label), the field flips with the control (off → on → off; value A → B → A) **on the XAML variant**, 10/10 (Y2); the Reactor direct and Controls variants are then diffed against it, **attribute by attribute over their full page sources** (geometry and ids excluded), and every disagreement is filed as a renderer finding with a fixture (Y1, D9), without stopping the comparison; each range cell's **read precision** is measured (Y3); Android's raw slider progress is stable across launches for a fixed value and moves with it | the cell becomes `—` for that role: a state or range field moves to pixels **only if** its mutant is then caught by pixels on that platform, else the role is reported uncovered; accessibility metadata is reported uncovered; the matrix is updated in the spec |
| V-3 | Item identity works on devices, through recycling (T5) | R2, T5 | on WeatherTwentyOne's lists and ParityFixture's keyed list, the bound-key ids are unique, equal to the expected set for the visible items and stable across 10/10 on all four platforms; scrolling past the platform's recycle window and back leaves every visible keyed item's id, text and state matching its data, 10/10 in both apps; `ScrollTo` reaches an out-of-view key with the same step count in both apps; NC-item-missing and NC-item-reorder fail | the binding route is dropped for that platform (viewport slots and pixels only, reported) |
| V-4 | iOS identifier authenticity (T3) | R2, T3 | route (1) (`identifier IN {…}`) or (2) (JSON source raw identifier) returns exactly the genuine elements on ParityFixture 10/10, and in particular the **sole-fallback mutant** — the genuine id removed and a label whose text equals that id left in place — reports *missing id* (with the impostor named), never a match; no false rejection on Calculator or WeatherTwentyOne | the conservative rule (any `name` = `label` = manifest id fails as *ambiguous id*), verified on the same mutant |
| V-5 | Foreign windows are detected (N6) | R3 | both PC-fw injections (a system alert and a foreground change) detected 10/10 per platform, and nothing flagged on 10 clean runs. **Windows passed** after the fail branch (run 53177356863: alert and foreground 10/10, clean 10/10; the detector rule is PK3's, rev 3.0) | the detector per platform is redesigned before any flow relies on it |
| V-6 | The runner agent's dialog on hosted Mac Catalyst is handled (T12) | R4, S11, T12 | **time-boxed to the end of 5-1.** The prompt is **actually reproduced** on the hosted runner (or its recorded signature is replayed and the replay validated against a real occurrence), its owner identified by the requester name in its text (`“hosted-compute-”`) and the process the driver reports, and a handling route **demonstrated**: 10 consecutive hosted Mac sessions in which it never covers the app at an observation, or is cleared before one (ledgered), with PC1 passing each time | **escalate to the owner** at the time-box with the options measured: another hosted macOS image (e.g. `macos-26-arm64`, `macos-15-arm64`) and whether the prompt appears there; pre-session dismissal by requester text (and whether the runner's accessibility grant allows it); a pre-answered TCC entry; a self-hosted Mac runner. The gate waits; no local substitute |
| V-7 | The caret strip is narrow | R5 | per platform, a focused checkpoint's varying region across the original's own captures fits the PX4.3 bound 10/10, and NC-input-style fails with the strip masked; **on Mac Catalyst also** (rev 2.5) `EndFocus` by key press (Escape, else Tab) ends editing with the caret gone in 10/10 captures (**passed**: Escape 20/20 series, run 53174419925; Tab moves focus to the next entry); **on Android also** (rev 3.0, S3) an `EndFocus` route (a neutral tap, `mobile: hideKeyboard`, or both) ends editing with the caret gone in 10/10. Results: iOS passed (6 × 60 px, 20/20); **Android failed** (53 × 112 px in 18/20 series, the whole screen in 2/20, run 53174419925) — the fail branch applies there, accepted by the owner | the checkpoint must end focus (PX4.1); keeping focus there is not supported, and its appearance is a named coverage loss (§11) |
| V-8 | Windows' caret stops blinking at the source (**failed in 5-1**, rev 2.5: the fail branch applies, PX4.2) | R5 | with the blink set infinite, 10 captures of a focused entry differ by 0 px, 10/10 | the caret strip (PX4.3) applies on Windows too |
| V-9 | The Windows maximized client capture is stable | R7, S7, S8 | both apps maximized: client size equal, content origin equal, 10/10 launches 0 px apart on Calculator; no focus rectangle in 10 fresh launches; NC-chrome-win and NC-offset-win fail | the capture rule is revised and re-reviewed |
| V-10 | The navigation signature is observable | R9 | per platform and field (pages, tabs, title, back, tab, modal), observed on Shell tabs and flyout, a pushed stack, a modal and a two-level back, or marked `not observed`; every NC-nav mutant caught on every platform by at least one observed field. **Measured** (rev 3.0): Windows — pages, title (command bar), back (`NavigationViewBackButton`), tab (`SelectionItem.IsSelected`); modal not observed; NC-nav-back/pop/modal caught (run 53179472509). Android — pages, title (app-bar toolbar), back ("Navigate up"), tab (top or bottom tabs' selected item); modal not observed; NC-nav-back/pop/modal caught (run 53187234539). iOS — pages (content, authentic), tabs (tab-bar ids), title (navigation bar), back (`BackButton`), tab (the tab bar's selected button); modal not observed (the recorded nav sources, run 53176349380; the controls re-run with these fields is pending). Mac Catalyst — pending its nav sources. WeatherTwentyOne's NC-nav-tab and NC-selected-tab caught by pages and title on Windows and Android (runs 53191956541, 53189685021); on Apple by pages (content) — pending the Apple controls run | a missing field's mutant is caught by pixels with an approved record, else the oracle is redesigned |
| V-11 | App-scoped resets work (N7) | R13 | PR2's contamination test 10/10 per platform (rev 3.3: ParityFixture's `reset` flow runs it in every session — the app's preference and file must read `none/nofile` at launch, then it writes both, so every PC, control and calibration session after the first proves the previous one's reset; PR1 is implemented per platform: iOS uninstall, Android `pm clear`, Mac Catalyst preferences/container/Application Support, Windows the app's `%LOCALAPPDATA%` folders); this Mac's WDA `ready` afterwards; on Mac Catalyst a privacy prompt or `EPERM` on the container is recorded as a failure of that route and the `defaults delete` route is proven instead | the adapter is redesigned; no app depending on state runs on that platform meanwhile |
| V-12 | A clock fixture exists per platform, **for the clock class it covers** (T13, Y5, U3) | R15, T13, Y5, U3 | **Rev 3.7: per launch and relaunch, on the run's date and hour bucket, a device zone read back after every set (§0.19, `ClockSession`); rev 3.8: the wall clock re-checked against the bucket once the session is ready and **around** every capture (rev 3.9: before the settle and after the source and screenshot; the capture is kept only when both pass), the first zone restored and read back — outside it is a `clock` failure, retried as infrastructure only when no assertion was observed.** Measured in this order, stopping at the first that works per platform, each recording the fixed instant and verifying the rendered values in both apps: **(1) a per-launch time-zone offset** chosen so the app's local time is a fixed target (iOS: `SIMCTL_CHILD_TZ` or `processArguments.env`; Mac Catalyst: the `macos: launchApp` environment); on **Android** the clock and zone are set **per launch** through `adb root` on the `google_apis` emulator (`date` and `persist.sys.timezone`), not at boot; on **Windows**, where .NET ignores `TZ`, per launch with `tzutil` (a fixed-offset, no-DST zone per offset; `Set-Date` is struck — the VM's time sync undid it and left the runner 8 h ahead, run 53179472509), after the builds and before the paired runs, restored after in an always-run step — fixing the **hour and date within one run**, not the minutes; **(2) bounded paired runs at the rendered granularity**: both apps run within one verified window **shorter than the smallest time unit the app renders** (an hour for hour labels, a minute for minute labels), with a pinned time zone and a hard deadline before the next boundary of that unit, aborting and rescheduling otherwise; it is proven per clock class (the deadline met and the rendered values equal, 10/10) — a **scheduling fixture, not a frozen clock**, stated so in the report; same-hour execution never covers minutes; **rescheduling never erases an observed assertion** (a failure already observed stands, PK4); **(3) clock interposition** on Apple (a `DYLD_INSERT_LIBRARIES` shim, simulator and Mac Catalyst only); **(4) `sudo date`** only on a disposable runner, after the builds, restored before teardown, the runner agent's connection checked. **Clock classes** (U3): (1), (2) and (4) stabilize only the granularity they cover — hours and dates; WeatherTwentyOne's proof certifies that class and no other; an **elapsed timer** (WordPuzzle's) needs its own separately proven pause, replay or virtual-time mechanism, or an owner-approved *uncovered timer* record. Pass: PC-fx (10:00 vs 11:00 fails text; the same target twice passes), and WeatherTwentyOne's time-derived text identical between the apps 10/10 | the platform's time-derived elements need an owner-approved coverage record (R15); no silent mask |
| V-13 | CI fits its budgets (T10, Y4) | R16, K5, T10, Y4 | per platform, with a **cold cache**: one app's `run` ≤ 60 min, complete `controls` mode (three apps, every PC and NC) ≤ 120 min, `build-apple` (every app, original and mutants, Release, three Apple and Android targets) measured against **its own budget** of ≤ 90 min, calibration measured and budgeted separately; with a warm build cache the controls rebuild nothing; the first iOS session ≤ 90 s with a cached or downloaded WDA; the first Mac2 session ≤ 60 s with a cached WDA-Mac | split by flow, by mutant or by build target; if a single flow exceeds it, re-review |
| V-14 | Hosted Android is stable (T11) | Q-5, T11 | **ten completed, successful** calibration runs (every flow of every control app finished, no unallowlisted infrastructure failure), boots ≤ 5 min, with every run's retry count reported | PR6's fallback, with the owner informed |
| V-15 | Theme switching works per driver | §8 | light → dark → light through the harness on each platform changes the app's appearance in both apps 10/10, with a theme mutant caught. **Status (rev 3.5):** iOS passes at runtime (the three variants follow the theme identically); `SetTheme` relaunches on Android and iOS, and V-15's pass on Android requires **launch-in-dark parity** of ParityFixture's XAML, direct and Controls variants (the `theme` flow), pixels and text, with no excuse (§0.17). **Android passes** (run 53232525314, API 35 emulator): launched dark, XAML vs direct and XAML vs Controls are **0 px** apart at tol 0 on `theme/dark` and `theme/light-again`, every other oracle equal, and NC-theme-dark caught (1,066 px) — so the relaunch kept both the theme and the variant; iOS's launch-in-dark leg is pending; a runtime switch is the named coverage loss `loss:runtime-theme-switch`; the direct entry's stale colour is a renderer finding pending `maui/fix-android-theme`. **Status (rev 3.10): launch-in-dark works on all four platforms, no theme skip** — iOS 52 px (the same tab-bar noise as XAML vs XAML), NC-theme-dark caught (1,305 px); Windows 0 px (run 53244691588; CI runners only), NC-theme-dark caught (152 px), `parity_surface` 244 → 39 → 244 (run 53282773000); Mac Catalyst 0 px through System Events (run 53269337460: dark captures' median luminance 30, light 255), NC-theme-dark caught (269 px) | the theme flows run where it works; a platform that can't launch in dark would be a named loss `loss:theme-<platform>` with the orchestrator's approval (none needed) |

## 10. How phases 6–8 plug in

### 10.1 Directory layout

```
tools/Reactor.Parity/                 the harness (PH1)
  appium/package.json, package-lock.json, drivers.json
tests/Reactor.Parity.Tests/           headless tests (§5.4)
parity/
  README.md                           how to run, add an app, calibrate
  toolchain.json, global.json         the pinned SDK and workload set (PH6)
  thresholds.json                     per capture profile (§4)
  run.sh                              local investigation under the lock (PH5); Android fallback bundles (PR6)
  originals/<repo>/                   git submodules (PA1)
  apps/<app>/
    app.json                          projects, identity, build properties, itemKeys, fixtures, reset paths, mutants
    original.patch                    AutomationIds only (PA2)
    manifest.json                     emitted by patch-check (PI1)
    flows/*.cs, Flows.csproj          the flows (PF1)
    differences.md                    approved differences, masks and coverage records (PO10, PX5)
    port/                             the Reactor port (phase 6+)
    mutants/*.patch                   control apps only (§5.3)
  fixture/                            ParityFixture, the harness's own control app (§5.1)
artifacts/parity/<run>/               (git-ignored) builds, captures, report.html, report.json, ledger records
parity-ledger (branch)                append-only ledger history (PK5)
```

### 10.2 Adding an app (phases 6–8; R15)

1. The submodule and `app.json` (identity, build properties, reset paths).
2. **Determinism inventory and fixtures** (rev 2.1: the clock rule — V-12's time-zone offset fixes the hour and date an
   app shows, not its minutes; an app that renders minutes needs a **proven matching-granularity window** (V-12 (2): a
   run window shorter than the rendered unit, with a deadline before its next boundary, proven for that clock class)
   or an explicit owner-approved *uncovered* coverage record — running both apps in the same hour never covers minutes; an **elapsed timer** needs a separately proven pause, replay or virtual-time mechanism or an
   owner-approved *uncovered timer* record (U3); each clock class is proven on its own, and §10.4 says which per app): list every source of nondeterminism (clock, random, network, stored data,
   animations and timers, environment such as locale and location); give each a fixture the harness applies
   identically to both apps (a device clock, a seeded store through the app's own data path, the network blocked or
   the app's mock mode, Q-8), or a settle rule. A source no fixture covers needs an owner-approved coverage record;
   masking a core feature of the app is not parity and is not accepted. **Steppers** (rev 3.0): a stepper's value is
   shown and exposed by no platform, so the port gives the label that shows the bound value an id (the value is then
   compared as text); otherwise it is the named coverage loss `loss:stepper-interior-value`.
3. The patch; `patch-check`; the manifest and coverage reviewed; PC3.
4. Flows against the original: every screen, the main interactions, theme, rotation or resize, back navigation.
5. The original against itself on four platforms (its PC1, PC-nv), in the existing capture profiles.
6. The port, with the same identity (PA4) and manifest.
7. Original vs port. Every difference fixed in the renderer (with a fixture that fails without the fix) or recorded
   in `differences.md` for the owner's approval. Never worked around in the app.

### 10.3 Hooks for phase 6's other measures

The harness records per flow: launch-to-first-id time, each step's latency, and the device's memory figure where the
driver exposes it. Phase 6 designs the startup, memory and scrolling comparison on these.

### 10.4 The apps

| Wave | App | Original | Notes | Clock (V-12, rev 2.1) |
|---|---|---|---|---|
| 1 | Calculator | maui-samples `11.0/Apps/Calculator` | the first control | none rendered |
| 1 | WordPuzzle | maui-samples `11.0/Apps/WordPuzzle` | `Random` and a timer (A6): a seed fixture through the app's own path, or an approved coverage record | **an elapsed timer** (minutes and seconds since start): a separately proven pause, replay or virtual-time mechanism, or an owner-approved *uncovered timer* record (U3); paired runs don't cover it |
| 1 | DeveloperBalance | maui-samples `11.0/Apps/DeveloperBalance` | a database: seeded data fixture; `davidortinau/BalanceReactor` is a reference, never an oracle | dates: the TZ offset if it renders dates only; minutes → a proven minute-granularity window (V-12 (2)) or an uncovered coverage record; decided by its §10.2 inventory |
| 1 | WeatherTwentyOne | maui-samples `11.0/Apps/WeatherTwentyOne` | the second control (§5.1) | **hours** (forecast labels from `DateTime.Now`): the TZ offset, else an hour-granularity window (V-12 (2)) |
| 2 | PointOfSale | maui-samples `11.0/Apps/PointOfSale` | charts; the barcode scanner (camera) needs a coverage record | decided by its §10.2 inventory (order times that render minutes → a proven minute-granularity window or an uncovered coverage record) |
| 2 | BaristaNotes | `davidortinau/BaristaNotes` | characterized at phase 7's start (Q-7) | decided at phase 7's start |
| Capstone | eShop ClientApp | `dotnet/eShop` `src/ClientApp`, mock services by default | Q-8: conditional on V-11's reset proof (its `UseMocks` is a stored preference) | decided at phase 8's start (order dates and times) |

## 11. The report

`artifacts/parity/<run>/report.json` (schema `parity-report/1`) and `report.html` rendered from it, plus a TAP file.

- **Header:** the run (commit, workflow run, date); the capture profile (PX7) and its calibration run; the pixel mode
  and the thresholds' source and profile (rev 3.3, K1); the launch theme (J4); both apps'
  identity (PA4), build properties and resolved MAUI packages (PA5); host, device fingerprint, runtime, Appium
  server, drivers and client versions; the provenance of an ingested Android bundle (PR6).
- **Matrix:** app × platform, each cell `passed / failed / passed after retry / not run`.
- **Coverage:** per platform, which fields (§2.7) and oracles were compared and which were `not observed` or
  `uncovered` (sub-precision ranges, unobservable accessibility fields); regions not pixel-compared (Windows' caption
  region and title row, masks); skipped steps (PF3); *spoken output: unverified* (PO9); approved coverage records.
  **Named coverage losses** (rev 3.0, S4) from `parity/coverage-losses.json`, each with its platforms, reason,
  evidence and control, listed in every consolidated report: the interior stepper value, Android kept-focus captures,
  modal depth, the Apple accessibility hint, the Windows launch focus visual; the Mac Catalyst accessibility heading
  and the runtime theme switch (rev 3.5).
- **Negative controls** (rev 3.0, S4): every control's verdict per app and platform (*Caught*, *Uncovered* where
  required, else a failure), merged from the legs; the gate requires each as required.
- **Per flow and checkpoint:** a row per oracle (text, state, navigation, roles and ranges, accessibility, pixels);
  for a failure, the differing ids (original's value | port's value); for pixels, **original | port | diff** (a heat
  map over a dimmed original, masks hatched with their records), the numbers per branch (`%`, cluster, mean) against
  the thresholds, and a toggle overlay.
- **Exceptions:** approved differences, masks and coverage records used, each with its approval and **where it
  applied** — flow, checkpoint and element (rev 3.5); stale entries.
- **Retries and dismissals** (PK5) with their ledger records — the flow retries and the Mac watcher's answers (rev
  3.1) — and the recurrence status (PK6).
- **Flow failures** (rev 3.1, H1): every structured flow failure (app, platform, flow, side, kind, detail; a port's
  failed expectation included, rev 3.2), any of them and any Failed matrix cell fails the merged report and the gate,
  except a skipped step the skip inventory names with an approver — listed under coverage instead.
- **Renderer findings** (rev 3.2): ParityFixture's XAML vs direct / Controls legs are characterization; their
  differences are listed and counted for the renderer backlog, never a verdict, and their exits are not the gate's.
- Images are PNG files beside the HTML.

## 12. Questions: decided in review round 1

- **Q-1 (decided).** Calculator first, WeatherTwentyOne second, after its template ids (PI4–PI6, V-3) and dynamic
  data (§5.1, V-12) are resolved.
- **Q-2 (decided).** Release is the only gate evidence; Debug only as PR feedback (PA5).
- **Q-3 (decided).** The oracle is the pinned original rebuilt on the fork's MAUI (PA5).
- **Q-4 (decided).** StbImageSharp and StbImageWriteSharp, pinned, licences checked, alpha per PX6 (PH1).
- **Q-5 (decided).** Hosted Android, with PR6's validated fallback (V-14).
- **Q-6 (decided).** WinCore.
- **Q-7 (decided).** BaristaNotes deferred to phase 7's start.
- **Q-8 (decided).** eShop's mock mode as shipped, conditional on V-11's reset proof.
- **Q-9 (decided).** Accessibility fields now as a fifth oracle; spoken output manual, marked unverified (PO9).
- **Q-10 (decided).** Flows beside each app.
- **Q-11 (decided).** Equal default sizes for baseline captures; resize coverage reported separately; never a local
  substitute for the hosted Mac gate.
- **Q-12 (closed; rev 2.5).** D8 did not reproduce in process (2026-12-13) nor through Mac2 on hosted Mac (5-1, run
  49173843430: all three entries become `Xyz` alike once the correction lands). Closed as a capture-timing artifact;
  PF5 waits for autocorrection to land.
- **Q-13 (decided in round 3, Y1; resolved in rev 2.4).** D9 (Android's Reactor direct entry exposing `hint=""`) is
  fixed in the renderer by PR #39 (`90856f203`), covered by `EntryPlaceholderParityTests` (headless) and
  `Entry_NoPlaceholder_IsMauisPlatformPlaceholder` (device); no normalization or exception.
