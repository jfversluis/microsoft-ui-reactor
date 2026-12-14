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

## The independent injector and the "during the hold" rows (PR #38 review)

`WinTouch.Drag` now paces its frames on its own thread, so a characterization that acts "during the hold" from
UI-thread continuations (W54.12 and W60.22 in `WindowsCharacterization5.cs`) could, after a UI-thread stall, act after
the contacts were released. `WinTouch.IsDown(gesture)` says whether a gesture's contacts are down, from its first frame
until just before its release frame. Those rows check it at each record and write, and a row whose contacts were
already up is recorded as `SkipException: PREMISE UNMET …`, never read as the hold's behaviour.

## The carousel's own touch driver

4g-3's carousel swipe, hold and fling fixtures (`CarouselView_Fling` and the others in the default suite) don't use
`WinTouch`: they drag through `CarouselPlatform.Drag`. Its move phase was paced by UI-thread continuations; it is now
injected from its own thread, the press included, in a no-GC region started before the press, with #37's gap check (a
gap of 300 ms or more fails as the driver's premise). The hold phase stays on the UI thread: its work must run under the
finger. Evidence (the `CarouselView_` filter on Windows): the port 50 of 50 twice, frames at most 32 ms apart; a 600 ms
gap in the injector, 14 red as the driver's premise; the UI thread blocked 600 ms during the move, 50 of 50. A 600 ms
UI-thread stall mid-move didn't fail the carousel fixtures with the old driver either (50 of 50), so
`CarouselView_Fling [direct]`'s "the resting item, once: got 0" stays open (the ledger, integration-2).

## The verification round (PR #38)

- W54.12 and W60.22 read or write first and check the held contacts after it, the final reads included. A late stall
  until the release marks all three rows `PREMISE UNMET`.
- `CarouselView_MauiQuiet_Windows` bounds each frame's content step by the finger's own movement (the injected frames'
  timestamps), since the moves go on through a UI-thread stall: a 500 ms block mid-drag passes (8 of 8 drags; the old
  fixed 60-DIP bound saw 54.9–73.5), and a 200-DIP jump of the item still fails.
- `CarouselPlatform.Drag` releases a drag without a hold from the injector, inside its gap check, and fails as the
  driver's premise when the first frame after the move comes 300 ms or more after it. The suspected `CarouselView_Fling`
  mechanism (a stall between the move and the release) didn't reproduce with either driver; that failure stays open.

The ledger's integration-2 section has the runs.
