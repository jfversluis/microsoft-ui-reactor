# iOS status-bar recursion (diagnostics, not for merge)

Repro (an iPhone simulator on iOS 26+, Appium on 127.0.0.1:4723, WDA on a free port):

    STRAY_ONLY=GESTURE:9001 STRAY_PAUSE=0.5 TIMEOUT=300 \
      diag/iso-run.sh <tag> <udid> <ios version> <wda port> Characterize_PlainMaui_SwipeOnly 3 1 30

`iso-run.sh` hard-codes its worktree, `stray.py` and the requests log; point them at this
directory and `diag/drag-9001.log`. Expect "Stack overflow." in the app log and a
`STATUSBAR-CYCLE` line naming a disposed `NavigationHandlerParentingViewController` with a
null child (`ChildViewControllerForStatusBarHidden() => … ?? this`). The ledger
(`docs/reports/2026-12-09-flake-ledger.md`, round 2) has the trace.
