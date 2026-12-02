# Phase 4d-2 gate: animations (spec 071 §3)

4d-2 brings WinUI's animation model to the MAUI renderer:

- implicit `.Animate(curve)`;
- enter and exit `.Transition(...)`;
- explicit `WithAnimation` / `WithAnimationAsync`.

Everything uses WinUI's names and semantics (spec 014) and runs on MAUI's own ticker, so it composes with an app's `FadeToAsync`. PR #23 is stacked on #22.

The one WinUI change is that `Curve`, `Transition` and the related records move to the shared core, with 16 type forwards. The move is source and binary compatible, and the API index is byte-identical.

## What changed

- **Characterization first:** C1–C18 on Mac Catalyst, iPhone, iPad and Android (`AnimationCharacterization.cs`).
  - **Ticker rate:** the Mac panel runs at 120 Hz and MAUI's ticker at 120/s, but the rate stays at 16 ms (60/s), because rate 1 costs 1.5×. No 120 Hz smoothness is claimed.
  - **Reentrancy:** MAUI's own reentrancy hazards reproduce in plain MAUI: a start inside the final callback is orphaned, and the abort loops.
  - **Transforms on Apple:** they read as identity until the first arrange.
  - **Android:** plain MAUI enter fades cost 24 long frames during a scroll; battery saver doesn't disable animators; and an animation ticks once inside its own start turn when the ticker is idle (C18).
- **Design review:** three rounds on paper by Claude and gpt-6.1-sol before any device work.
- **API:**
  - `.Animate(curve, properties)` and `.Transition(transition, curve)` on views;
  - `AnimationScope.WithAnimation` / `WithAnimationAsync`, with WinUI's full name;
  - `Curve.Ease(ms, Microsoft.Maui.Easing)` through `MauiCurves`;
  - global-using aliases for `Curve`, `Transition`, `Edge`, `AnimateProperty` and `AnimationScope`;
  - Reactor's analyzers ship in the MAUI package, so `REACTOR_ANIM_003` flags async lambdas passed to `WithAnimationAsync`.
- **Engine:**
  - **Channel ownership:** a state machine per view and property, with generations, a start barrier, sealed operation manifests, deferral out of MAUI callbacks, and exactly-once settlement.
  - **Exits:** an Exiting state with cleanup deferred until the exit ends (WinUI parity), a ledger of detached natives, and ghost isolation for input, accessibility and focus.
  - **Direct views:** presented values for the four animated properties, with a geometry contract.
  - **Recycled cells:** each rebind starts a new epoch, and only drifted channels are force-established.
  - **Reduced motion and springs:** reduced motion follows MAUI's ticker. Springs are validated and capped at 3 s.
  - **Waiters:** `WithAnimationAsync` has batch identity with per-capture ownership.
  - **Errors:** routed through 4d-1's error paths.
- **Docs:**
  - spec 071 §3, including §3.12, the as-built record with 39 deviations;
  - spec 068 Animations row 🟡, with the unsupported list (stagger, keyframes, layout animation, spring velocity);
  - the README Animations section and the CHANGELOG.

## Tests

| Tier | Before (4d-1) | 4d-2 | Notes |
|---|--:|--:|---|
| MAUI renderer (headless) | 1679 | 1975 | ownership, presentation, exits, curves, verification rounds; a manual `IAnimationManager` drives MAUI's real Tweener |
| MAUI engine (headless) | 80 | 80 | |
| `paired.py` gate tests | 6 | 12 | |
| Device, Mac Catalyst | 273 + 26 skipped | 293 + 28 skipped | on the round-7 code |
| Device, Android 37 | 280 + 18 skipped | 301 + 20 skipped | on the round-7 code |
| Device, iPhone / iPad | 272 / 282 | 292 / 302 | round 6; later rounds changed no Apple-specific code |
| Release build | 0 warnings | 0 warnings | |
| Shipping gate | pass | pass | animated consumer: headless, Mac Catalyst Debug and NativeAOT, 0 IL warnings; `REACTOR_ANIM_003` fires in the consumer |

**Mutants:** 138 in total. The one survivor is masked (O15b), and the rest of the total is equivalent, masked, re-anchored or superseded, as listed in §3.12.4.

## Performance (premise 8; 4d-1's protocol and rule 1)

**Passes:**
- **Per-tick cost:** 0.58–1.19× of MAUI's own `FadeToAsync`.
- **Allocation:** 0 bytes per tick in Reactor's code.
- **Long frames during a fling:** ≤ 0.67 extra per second.
- **Cell rebind and retirement with tweens in flight:** within budget per cell.
- **Unanimated cell rebind:** passes after the drift-only force-establish.
- **Unanimated tree vs the 4d-1 head:** passes on Mac and Android (iPhone and iPad rely on these plus headless).

**Restated budgets**, under the measurement-change rule and each shown necessary by its control:
- **Fling frame ceiling:** relative to the same fling without animations. On iPad it is relative to MAUI's own fade, which costs as much as ours or more (longest frame 312 vs 247 ms, allocation +21% vs +9%).
- **Per-host rebind budget:** bounded by MAUI's own `AbortAnimation` cost.

**Recorded as platform-bounded:**
- **Direct fling on iPad:** the longest frame without a garbage collection misses the ceiling. Round 3's instrumentation found ≤ 1.1 ms of engine work in those frames; they are where collections land, in both arms.
- **Controls per-host p95 on Mac:** this one now passes after the F2 probe filter (74.8 vs 84.1 µs).

**CI `/perf` (WinUI):** on `da2128e6` ([run 46852655541](https://github.com/jfversluis/microsoft-ui-reactor/actions/runs/46852655541)) every time metric is within noise. Allocation per render is +0.4% (under 1%). Avg Memory is +0.6% to +1.0%: that is the stack-level working-set item already tracked from 4c-4, not specific to this phase.

## Review

**`pr-review` on `7aca00e5`** (7 Claude dimensions plus a gpt-6.1-sol cross-check):

- **High, from gpt, reproduced:**
  - a completed operation retained removed siblings;
  - ghost isolation missed virtualized cells;
  - child-root renders lost the scope curve;
  - marshaled no-op setters released other captures;
  - a deferred enter completed its waiter early;
  - rejected marks left waiters pending.
  - Claude independently reproduced three of these.
- **Medium:**
  - a nested ghost takeover;
  - Android's stopped ticker;
  - a declared change cancelled the app's `FadeToAsync` on plain views (a 4d-1 regression);
  - `run.sh` changed Android's global motion settings without opt-in;
  - the analyzers weren't shipped;
  - several test and gate gaps.

**Verification rounds:**
- **Round 1 (`65d94a16`):** both families confirmed every fix. gpt's adversarial probes found V1–V6:
  - rebind aborts weren't owner-guarded;
  - a queued enter could start after a rebind;
  - an unrelated commit consumed an unapplied capture;
  - a child root didn't merge the owner's waiters;
  - a cell could still be rebound under an exiting owner;
  - force-finish evidence was lost in marshaling.
  
  Claude added a deadline for the enter placeholder.
- **Round 2 (`66528535`):** Claude approved. gpt found V7: a marshaled no-op retimed another scope.
- **Final (`da2128e6`):** gpt: "fixed, approve" (305 tests including the probes). Claude correctness: 0 findings.
- **CI on `b87c7e5b`:** all green. The Windows jobs (WinUI unit tests, selftests, Release build) cover the moved types.
  - **Mac Catalyst device job:** the GitHub macOS runner image turns Reduce Motion on, and `defaults write` doesn't change what UIKit reports at runtime, so the animation fixtures skip there, each with that reason. They run and pass on the CI iOS simulator, where motion is on, and on all four local devices.

All findings were fixed failing-first, each with a mutant.

## Decisions for the gate

1. **MAUI's Tweener as the single driver**, so Reactor animations and the app's `FadeToAsync` follow latest-wins. Recommendation: accept.
2. **Exits defer cleanup until they end**, matching WinUI. Exiting views take no input, aren't in the accessibility tree, and lose focus. Recommendation: accept.
3. **Rate 16 on 120 Hz panels**, with no 120 Hz claim. Recommendation: accept.
4. **S9:** a declared change cancels an app animation only on hosts that have Reactor animation state. Recommendation: accept.
5. **Restated and platform-bounded performance results** (above). Recommendation: accept, as recorded.

## Open issues and follow-ups

- **Windows checks:** the WinUI unit tests, selftests and Release build passed in CI. WinUI AOT and the docs recompile weren't separately run; the docs template's snippet path was updated, and the compiled output is unchanged.
- **Mac Catalyst CI:** animation fixtures skip because the runner has Reduce Motion on; turning it off for the app process is a follow-up.
- **Not automated:** real VoiceOver and TalkBack.
- **To file in dotnet/maui** (§3.10, pending approval):
  - a start inside the final callback is orphaned;
  - the abort loops;
  - Android force-finishes on a binder thread without calling finished;
  - an unhandled exception inside a frame.
- **Deferred:**
  - a re-armable watchdog timer per channel;
  - an analyzer message tailored to MAUI.
- **Next:** 4d-3 (flow direction, AutomationProperties, and every 🧪 modifier).
