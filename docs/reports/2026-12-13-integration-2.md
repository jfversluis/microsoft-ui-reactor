# MAUI integration-2 (2026-12-13)

`maui/integration-2` is `maui/integration-1` (`f552c22c9`) with `maui/flake-fixes-2` (PR #37, `372ec4701`) merged in
`--no-ff`. #37 is based on #33, which integration-1 already contains, so the merge brings only #37's round 2 of the
flake work: the Windows touch driver's own-thread pacing in a no-GC region, `DirectEntryHandler` (Android), the iOS host
gesture driver's follower, four Windows fixture timings, `Pinch_UIThreadBlocked_Windows`, and the ledger's round 2
(`docs/reports/2026-12-09-flake-ledger.md`).

## Conflicts

Both were additive lists, and both sides were kept:

| File | integration-1's side | #37's side | Resolution |
|---|---|---|---|
| `.github/workflows/maui.yml` | the step "Headless wrapper generator tests (spec 907 §5)" | the step "Host gesture driver's log follower" (`python3 -m unittest test_host_gestures`) | both steps, integration-1's first |
| `tests/Reactor.Maui.DeviceTests/Fixtures.cs` | `WindowsDesktopFixtures()`, `CarouselWindowsFixtures()` | `WindowsTouchFixtures()` | all three, integration-1's first |

## Merged without a conflict, checked by hand

- `WindowsPlatform.cs`: #37's `WinTouch.Drag` (frames computed when the gesture starts, injected from a thread-pool
  thread in a no-GC region, a driver-premise failure at a gap of 300 ms or more) replaces integration-1's UI-thread-paced
  one. Every integration-1 caller drags on an element that stays where it is during the gesture (a list, the window
  content, a box that records the events), so a path fixed on the screen when the gesture starts changes nothing for
  them: 4g-3's carousel characterizations (`WindowsCharacterization5.cs`), the
  W32/W48 characterizations, `ItemsPlatformInput`. #37's pinch fix was verified on #35's line, with 4g-3's carousel
  fixtures in the full suites (3 runs).
- `DirectHandlers.cs` and `Inclusion.cs`: `DirectEntry` gets `DirectEntryHandler`, and its `DirectMapper` joins the
  inclusion seam's mappers.
