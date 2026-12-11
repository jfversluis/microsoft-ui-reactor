#!/usr/bin/env python3
"""Spec 905 §2.14 premise 6 (i): the paired, noise-calibrated gate between a baseline build and the candidate.

    tests/Reactor.Maui.Benchmark/paired.py <platform> [device] --baseline <worktree> [--pairs 9] [--warmups 2]
        [--inject-ns 200000] [--inject-bytes 3072]

Builds the baseline worktree's benchmark under its own application id and this tree's, then launches them
(without rebuilding) in rotated quadruplets of the four arms
    B   the baseline,
    C   the candidate,
    B2  the baseline again (the calibration and the baseline-vs-baseline control),
    X   the candidate with injected overhead in its projection path (the positive control),
each launch running the default renderers benchmark (both registries, four scenarios, 1,000 rows), each scenario
as the fastest of --short-repeat consecutive runs (a single 10 ms UpdateOne lands on either of two timing modes, and
Android's longer scenarios have heavy tails).

For every metric (scenario x registry x render/layout/allocations), with r_i the ratio within quadruplet i:
    effect  = median_i(C/B - 1)
    noise s = median_i |B2/B - 1|
    (allocations: each arm's minimum instead of the paired median, below)
    T       = max(3%, 2 s)                                  the tolerance
    pass    = effect <= T                                   (an improvement always passes)
    B vs B  = cross-validated: T from the odd quadruplets must pass the even ones' median(B2/B - 1), and
              the reverse, so the negative control is not the calibration data testing itself
    X       = median_i(X/B2 - 1) must exceed T, and the injection is adequate only where it reaches 3 T + s.
The gate passes only if every metric passes, B vs B passes everywhere, and X fails the gate with power: on every
render and allocation metric the injection can reach, X both exceeds T and is adequate. The injection is a fixed cost
per projection, so it can't reach layout (no projection) or UpdateOne (one projection per scenario): those metrics are
listed as unproven power, not counted as shown.
Writes artifacts/maui-bench/paired/<platform>/{runs/*.jsonl, summary.json, summary.md}.

    tests/Reactor.Maui.Benchmark/paired.py --mixed artifacts/maui-bench/<platform>-mixed.jsonl

Premise 7, gated the same way in process: the mixed benchmark's four rotated arms per iteration give B (controls),
B2 (controls2), C (mixed: the direct prefix with its bridges) and X (heavier: all-Controls with 10% more views), and
the native child operations of C must equal B's, with no position inserted at more than once per sync.

    tests/Reactor.Maui.Benchmark/paired.py --look artifacts/maui-bench/<platform>-look.jsonl

Premise 6 (ii) and (iii): the styled and themed tree against the same visuals declared as literals (render within
10%; the allocation residual reported, its bound being the copy-counting test), the theme switch against MAUI's
AppThemeBinding (within 1.2x), and on Android the resolver's first and later passes (5 ms and 1 ms).

    tests/Reactor.Maui.Benchmark/paired.py --anim artifacts/maui-bench/<platform>-anim.jsonl

Spec 905 §3.8 premise 8, the animation budgets fixed before measuring: per tick, Reactor <= 1.2x MAUI's FadeToAsync at
1, 10, 100 and 300 tweens (bytes per fire reported; Reactor's own code allocating nothing is the headless gate); a fling
with enter fades <= 2 long frames (> 1.5x nominal) per second more than without, none longer than the unanimated
fling's longest frame + 5 ms (restated from 50 ms, spec 905 §3.12.7), both over the frames without a garbage
collection in them (round 3; runs that recorded none use every frame), and the enter fades' allocation per fling <= 1.03x
the arm without; with the plain-MAUI control arm in the run (round 5, MAUI's FadeToAsync on the same cells), the
ceiling is that arm's longest frame + 5 ms and the allocation bound its ratio over the arm without + 0.03; a cell rebind or retirement with 4 tweens in flight
on top of the same cell idle: per animated host median <= max(25 us, 1.25x MAUI's abort per host) and p95 <= max(50 us,
1.25x), the abort4 control from the same run (restated from 25/50 us), per cell median <= 0.25 ms and p95 <= 0.5 ms; the unanimated cell's rebind (force-establish only) within max(3%, 2 s) of
its plain render, s the plain-render2 calibration's |ratio - 1|.

    tests/Reactor.Maui.Benchmark/paired.py --combine <run 1 summary.json|.gate.json> <run 2 ...>

    tests/Reactor.Maui.Benchmark/paired.py --reanalyze artifacts/maui-bench/paired/<run>

An earlier paired run's samples analyzed again by this script, written to summary.reanalyzed.{json,md} beside its
summary. (tests/Reactor.Maui.Benchmark/test_paired.py checks the analysis: python3 -m unittest, from that folder.)

Rule 1: a single miss (candidate or baseline-vs-baseline) triggers exactly one rerun of that leg; a metric fails
only if it misses in both runs.
"""
import argparse
import json
import math
import os
import statistics
import shutil
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
CANDIDATE_ID = "com.microsoft.reactor.maui.benchmark"
BASELINE_ID = "com.microsoft.reactor.maui.benchmark.base"
# A Williams square: each arm runs in every position once and follows every other arm once per cycle, so a carryover
# (the injected arm heating the device, say) doesn't fall on one arm. (A cyclic rotation put B after X every time.)
ORDERS = [["B", "C", "X", "B2"], ["C", "B2", "B", "X"], ["B2", "X", "C", "B"], ["X", "B", "B2", "C"]]
METRICS = {"render": "RenderMs", "layout": "LayoutMs", "alloc": "AllocatedKB"}


def launch(args, arm, out_dir, index, build):
    worktree = Path(args.baseline).resolve() if arm.startswith("B") else ROOT
    env = dict(os.environ, NuGetAudit="false", REACTOR_BENCH_WARMUP=str(args.inner_warmup),
               REACTOR_BENCH_MEASURED=str(args.inner_measured), REACTOR_BENCH_SHORT_REPEAT=str(args.short_repeat), REACTOR_BENCH_MODE="",
               REACTOR_BENCH_APP_ID=BASELINE_ID if arm.startswith("B") else CANDIDATE_ID,
               REACTOR_BENCH_NAME=f"paired-{args.platform}", REACTOR_BENCH_INJECT_NS="", REACTOR_BENCH_INJECT_BYTES="",
               REACTOR_BENCH_SCENARIOS=args.scenarios or "")
    if arm == "X":
        env.update(REACTOR_BENCH_INJECT_NS=str(args.inject_ns), REACTOR_BENCH_INJECT_BYTES=str(args.inject_bytes))
    if not build:
        env["REACTOR_BENCH_NO_BUILD"] = "1"
    command = [str(worktree / "tests/Reactor.Maui.Benchmark/run.sh"), args.platform] + ([args.device] if args.device else [])
    if os.name == "nt":
        # Windows (spec 908 §7.3): run.sh through Git Bash. A bare "bash" resolves to System32's WSL launcher on the
        # runner (no distribution installed), so the bash running this job is named explicitly.
        bash = os.environ.get("REACTOR_BASH") or shutil.which("bash", path=r"C:\Program Files\Git\bin") or "bash"
        command = [bash] + command
    for attempt in range(2):
        result = subprocess.run(command, env=env, cwd=worktree, capture_output=True, text=True)
        produced = worktree / "artifacts/maui-bench" / f"paired-{args.platform}.jsonl"
        if result.returncode == 0 and produced.exists():
            target = out_dir / "runs" / f"{index:02d}-{arm}.jsonl"
            target.write_text(produced.read_text(), encoding="utf-8")
            try:
                read(target)
            except InvalidSample as invalid:
                print(f"  {arm} discarded (attempt {attempt + 1}): {invalid}", flush=True)
                continue
            return target
        print(f"  {arm} launch failed (attempt {attempt + 1}):\n{result.stdout[-2000:]}\n{result.stderr[-2000:]}", flush=True)
    sys.exit(f"{arm} failed twice")


class InvalidSample(Exception):
    """A value impossible for its metric (spec 908 PF3): the run is discarded and repeated, never analyzed."""


def valid(key, value):
    """Spec 908 PF3, per metric: a time of real work is finite and above zero (a 1,000-row scenario can't take zero
    ticks); an allocation is finite and at least zero (zero is a real value: an equal render allocates nothing)."""
    if not isinstance(value, (int, float)) or math.isnan(value) or math.isinf(value) or value < 0:
        return False
    return value > 0 if not key.endswith("/alloc") else True


def read(path):
    values = {}
    for line in Path(path).read_text().splitlines():
        record = json.loads(line)
        if record.get("kind") != "RESULT":
            continue
        for registry in ("controls", "direct"):
            for metric, field in METRICS.items():
                key = f"{record['scenario']}/{registry}/{metric}"
                value = record[registry][field]
                if not valid(key, value):
                    raise InvalidSample(f"{path}: {key} = {value!r}")
                values[key] = value
    return values


def ratios(quads, a, b, key):
    return [q[a][key] / q[b][key] - 1 for q in quads]


def reachable(key, focused=False):
    """Whether the injected overhead (a fixed cost per projection) can move the metric: not a layout (no projection
    runs in it), and in the full run not UpdateOne (its default injection lands far above UpdateOne's few
    milliseconds, so it shows nothing about a regression of that size). A focused run (--scenarios) sizes the
    injection for its scenarios, and there their render and allocation metrics count."""
    return not key.endswith("/layout") and (focused or not key.startswith("UpdateOne/"))


def floor_ratio(quads, a, b, key):
    return min(q[a][key] for q in quads) / min(q[b][key] for q in quads) - 1


def analyze(quads, focused=False):
    """Time metrics: paired medians. Allocations are deterministic but for additive positive steps (Mac Catalyst's
    attach state, Mono's occasional extra chunk) that land on any arm, so each arm's floor (its minimum) is compared."""
    keys = sorted(quads[0]["B"].keys())
    rows, gate, negative = [], True, True
    for key in keys:
        floor = key.endswith("/alloc")
        if floor and min(q["B"][key] for q in quads) == 0:
            # Spec 908 PF4: a baseline that can be zero gets an absolute tolerance, never a ratio. The zero-allocation
            # contract's floor is 0 KB: any allocation the candidate adds fails; the injection must exceed it.
            def lowest(qs, arm):
                return min(q[arm][key] for q in qs)
            effect = lowest(quads, "C") - lowest(quads, "B")
            noise = abs(lowest(quads, "B2") - lowest(quads, "B"))
            tolerance = 2 * noise
            odd, even = quads[0::2], quads[1::2]
            bvb = len(quads) >= 2 and all(lowest(test, "B2") - lowest(test, "B") <= 2 * abs(lowest(train, "B2") - lowest(train, "B"))
                                          for train, test in ((odd, even), (even, odd)))
            injected = lowest(quads, "X") - lowest(quads, "B2")
            rows.append(dict(metric=key, effect=effect, noise=noise, tolerance=tolerance, passes=effect <= tolerance,
                             baselineVsBaseline=bvb, injected=injected, injectedFails=injected > tolerance,
                             injectionAdequate=injected > 3 * tolerance + noise, reachable=reachable(key), absolute=True))
            gate &= effect <= tolerance
            negative &= bvb
            continue
        if floor:
            effect = floor_ratio(quads, "C", "B", key)
            noise = abs(floor_ratio(quads, "B2", "B", key))
        else:
            effect = statistics.median(ratios(quads, "C", "B", key))
            noise = statistics.median(abs(r) for r in ratios(quads, "B2", "B", key))
        tolerance = max(0.03, 2 * noise)
        odd, even = quads[0::2], quads[1::2]
        def holds(train, test):
            if floor:
                t = max(0.03, 2 * abs(floor_ratio(train, "B2", "B", key)))
                return floor_ratio(test, "B2", "B", key) <= t
            t = max(0.03, 2 * statistics.median(abs(r) for r in ratios(train, "B2", "B", key)))
            return statistics.median(ratios(test, "B2", "B", key)) <= t
        bvb = len(quads) >= 2 and holds(odd, even) and holds(even, odd)
        injected = floor_ratio(quads, "X", "B2", key) if floor else statistics.median(ratios(quads, "X", "B2", key))
        rows.append(dict(metric=key, effect=effect, noise=noise, tolerance=tolerance, passes=effect <= tolerance,
                         baselineVsBaseline=bvb, injected=injected, injectedFails=injected > tolerance,
                         injectionAdequate=injected >= 3 * tolerance + noise, reachable=reachable(key, focused)))
        gate &= effect <= tolerance
        negative &= bvb
    # The positive control shows power only where the injection reaches: there it must fail the gate, adequately, on
    # every metric (one metric exceeding T proved nothing about the others).
    shown = [r for r in rows if r["reachable"]]
    misses = [r["metric"] for r in shown if not (r["injectedFails"] and r["injectionAdequate"])]
    positive = bool(shown) and not misses
    return dict(rows=rows, candidatePasses=gate, baselineVsBaselinePasses=negative, injectedFails=positive,
                positiveMisses=misses, unprovenPower=[r["metric"] for r in rows if not r["reachable"]],
                gatePasses=gate and negative and positive)


def markdown(platform, summary, pairs):
    lines = [f"# {platform}: {pairs} quadruplets", "",
             f"candidate passes: {summary['candidatePasses']}; B vs B passes: {summary['baselineVsBaselinePasses']}; "
             f"X fails adequately on every reachable metric: {summary['injectedFails']}; gate: {summary['gatePasses']}", "",
             f"X short of power (reachable, not failing adequately): {', '.join(summary.get('positiveMisses', [])) or 'none'}", "",
             f"Unproven power (the injection can't reach them): {', '.join(summary.get('unprovenPower', [])) or 'none'}", "",
             "| metric | C vs B | noise s | T | pass | B vs B | X vs B2 | X ≥ 3T+s |", "|---|---|---|---|---|---|---|---|"]
    for r in summary["rows"]:
        adequate = "n/a" if not r.get("reachable", True) else "yes" if r["injectionAdequate"] else "no"
        lines.append(f"| {r['metric']} | {r['effect']:+.1%} | {r['noise']:.1%} | {r['tolerance']:.1%} | {'✅' if r['passes'] else '❌'} | "
                     f"{'✅' if r['baselineVsBaseline'] else '❌'} | {r['injected']:+.1%} | {adequate} |")
    return "\n".join(lines) + "\n"


def analyze_mixed(path):
    keyed = {}
    for line in Path(path).read_text().splitlines():
        record = json.loads(line)
        if record.get("kind") == "RESULT" and record.get("leg") == "mixed":
            keyed[record["key"]] = record
    scenarios = sorted({key.split("/")[0] for key in keyed})
    arms = {"B": "controls", "B2": "controls2", "C": "mixed", "X": "heavier"}
    count = min(len(keyed[f"{s}/{a}"]["render"]) for s in scenarios for a in arms.values())
    quads = [{slot: {f"{s}/{metric}": keyed[f"{s}/{arm}"][metric][i] for s in scenarios for metric in ("render", "layout", "alloc")}
              for slot, arm in arms.items()} for i in range(count)]
    summary = analyze(quads)
    operations = {}
    for scenario in scenarios:
        mixed, controls = keyed[f"{scenario}/mixed"]["ops"], keyed[f"{scenario}/controls"]["ops"]
        touches = int(mixed.rsplit(":", 1)[1])
        operations[scenario] = dict(mixed=mixed, controls=controls, equal=mixed == controls, maxInsertsAtOneIndex=touches)
    summary["operations"] = operations
    summary["operationsPass"] = all(o["equal"] and o["maxInsertsAtOneIndex"] <= 1 for o in operations.values())
    summary["gatePasses"] = summary["gatePasses"] and summary["operationsPass"]
    summary["iterations"] = count
    return summary


def summarize_look(path):
    """Spec 905 §2.14 premise 6 (ii) and (iii), as restated: styled against literal, overhead ≤ max(10%, 0.5 µs per styled
    or themed host); the theme switch excluding Android's resolver ≤ 1.2× MAUI's AppThemeBinding (the total reported);
    the resolver ≤ 5 µs per registered view cold and ≤ 2 µs warm."""
    styled, switch, resolver, hosts, retries = {}, {}, None, 3000, "not recorded"
    for line in Path(path).read_text().splitlines():
        record = json.loads(line)
        if record.get("kind") != "RESULT":
            continue
        if record["leg"] == "styled":
            styled[record["key"]] = record["summary"]
        elif record["leg"] == "switch":
            switch[record["key"]] = record
        elif record["leg"] == "resolver":
            resolver = record
        elif record["leg"] == "shape":
            hosts = record["styledHosts"]
            retries = record.get("regionRetries", retries)
    rows = []
    lines = [f"# {Path(path).stem}: premise 6 (ii) and (iii)", "",
             f"Render bound: overhead ≤ max(10%, 0.5 µs × {hosts} styled hosts = {hosts * 0.0005:.2f} ms), the render timed "
             "in a no-GC region, the layout after an untimed collection and wait (since review 11's layout finding). Allocations are "
             "each arm's floor (its minimum: the samples carry additive steps, see analyze).", "",
             "| registry/scenario | render | per host | layout | allocations (residual) | render within bound | layout within bound | literal2 vs literal (control: render, layout) |",
             "|---|---|---|---|---|---|---|---|"]
    ok = True
    def floor_kb(summary):
        return min(float(sample.rsplit("/", 1)[1].removesuffix("KB")) for sample in summary["samples"])
    def within(over_ms, base_ms):
        return over_ms <= max(0.10 * base_ms, 0.0005 * hosts)
    for key in sorted(k for k in styled if k.endswith("/styled")):
        s_, l_ = styled[key], styled[key.replace("/styled", "/literal")]
        over = s_["renderMs"] - l_["renderMs"]
        render = s_["renderMs"] / l_["renderMs"] - 1
        passes = within(over, l_["renderMs"])
        ok &= passes
        layout_over = s_["layoutMs"] - l_["layoutMs"]
        layout = s_["layoutMs"] / l_["layoutMs"] - 1
        layout_passes = within(layout_over, l_["layoutMs"])
        ok &= layout_passes
        sa, la = floor_kb(s_), floor_kb(l_)
        control = key.replace("/styled", "/literal2")
        calibration = styled[control]["renderMs"] / l_["renderMs"] - 1 if control in styled else 0.0
        control_ok = within(abs(calibration) * l_["renderMs"], l_["renderMs"])
        layout_calibration = styled[control]["layoutMs"] / l_["layoutMs"] - 1 if control in styled else 0.0
        layout_control_ok = within(abs(layout_calibration) * l_["layoutMs"], l_["layoutMs"])
        rows.append(dict(metric=key.rsplit("/", 1)[0] + "/render", effect=render, passes=passes,
                         baselineVsBaseline=control_ok, calibration=calibration))
        rows.append(dict(metric=key.rsplit("/", 1)[0] + "/layout", effect=layout, passes=layout_passes,
                         baselineVsBaseline=layout_control_ok, calibration=layout_calibration))
        lines.append(f"| {key.rsplit('/', 1)[0]} | {render:+.1%} ({over:+.2f} ms) | {over * 1000 / hosts:+.2f} µs | {layout:+.1%} ({layout_over:+.2f} ms) | "
                     f"{sa / la - 1:+.1%} ({sa - la:+.0f} KB) | {'✅' if passes else '❌'} | {'✅' if layout_passes else '❌'} | "
                     f"{calibration:+.1%} {'✅' if control_ok else '❌'}, {layout_calibration:+.1%} {'✅' if layout_control_ok else '❌'} |")
    collections = sum(summary["collections"] for summary in styled.values()) if all("collections" in v for v in styled.values()) else "not recorded"
    lines += ["", f"Collections inside the timed regions (run in a no-GC region since the Android GC placement finding): {collections}; "
              f"settles repeated because the region ended during one: {retries}"]
    lines += ["", "| switch | median ms | excluding the resolver | vs MAUI, excluding (gated ≤ 1.2x) | vs MAUI, total (reported) |",
              "|---|---|---|---|---|"]
    maui = switch["maui"]["medianMs"]
    for arm in ("controls", "direct"):
        total = switch[arm]["medianMs"]
        excluding = switch[arm].get("medianExcludingResolverMs", total)
        ratio = excluding / maui
        ok &= ratio <= 1.2
        rows.append(dict(metric=f"switch/{arm}", effect=ratio, passes=ratio <= 1.2, baselineVsBaseline=True))
        lines.append(f"| {arm} | {total:.1f} | {excluding:.1f} | {ratio:.2f}x {'✅' if ratio <= 1.2 else '❌'} | {total / maui:.2f}x |")
    lines.append(f"| maui | {maui:.1f} | | 1.00x | |")
    if resolver:
        cold, warm = resolver["firstMs"], resolver["laterMedianMs"]
        cold_n, warm_n = resolver.get("firstRegistered") or hosts, resolver.get("laterRegistered") or hosts
        cold_us, warm_us = cold * 1000 / cold_n, warm * 1000 / warm_n
        passes = cold_us <= 5 and warm_us <= 2
        ok &= passes
        rows.append(dict(metric="resolver/cold", effect=cold_us / 5, passes=cold_us <= 5, baselineVsBaseline=True))
        rows.append(dict(metric="resolver/warm", effect=warm_us / 2, passes=warm_us <= 2, baselineVsBaseline=True))
        lines += ["", f"Android resolver: first pass {cold:.2f} ms over {cold_n} registered views ({cold_us:.2f} µs each, bound 5), "
                  f"later median {warm:.2f} ms over {warm_n} ({warm_us:.2f} µs each, bound 2), {resolver['firstBuilt']} references "
                  f"built first: {'✅' if passes else '❌'}"]
    Path(path).with_suffix(".gate.json").write_text(json.dumps(dict(rows=rows, gatePasses=ok), indent=1), encoding="utf-8")
    return "\n".join(lines) + "\n", ok


EXPECTED_ANIM_ROWS = (
    [f"tick/{n}/{arm}" for n in (1, 10, 100, 300) for arm in ("controls", "direct")]
    + [f"fling/{r}/{m}" for r in ("controls", "direct") for m in ("long-frames", "longest", "allocation")]
    + [f"cell/{r}/{op}/{m}" for r in ("controls", "direct") for op in ("rebind", "retire") for m in ("per-cell", "per-host")]
    + [f"cell/{r}/unanimated-rebind" for r in ("controls", "direct")])


def summarize_anim(path):
    """Spec 905 §3.8 premise 8's animation budgets (see the module docstring), from one anim-mode run. Writes the rows
    beside the run (.gate.json) for --combine; a row's effect is how far its worst measure sits over its budget."""
    legs = {"tick": {}, "fling": {}, "cell": {}}
    for line in Path(path).read_text().splitlines():
        record = json.loads(line)
        if record.get("kind") == "RESULT" and record.get("leg") in legs:
            legs[record["leg"]][record["key"]] = record["summary"]
    rows = []

    def row(metric, *measured_and_budget):
        effect = max(measured / budget - 1 for measured, budget in measured_and_budget)
        rows.append(dict(metric=metric, effect=effect, passes=effect <= 0, baselineVsBaseline=True))
        return effect <= 0

    lines = [f"# {Path(path).stem}: premise 8 (animations)", "", "## Per tick (Reactor <= 1.2x FadeToAsync)", "",
             "| tweens | MAUI us/fire | controls us/fire (ratio) | direct us/fire (ratio) | bytes/fire MAUI, controls, direct | pass |",
             "|---|---|---|---|---|---|"]
    for n in (1, 10, 100, 300):
        maui = legs["tick"].get(f"{n}/maui")
        if maui is None:
            continue
        cells, passed = [], True
        for arm in ("controls", "direct"):
            r = legs["tick"][f"{n}/{arm}"]
            ratio = r["microsPerFire"] / maui["microsPerFire"]
            passed &= row(f"tick/{n}/{arm}", (ratio, 1.2))
            cells.append(f"{r['microsPerFire']:.1f} ({ratio:.2f}x)")
        b = [legs["tick"][f"{n}/{a}"]["bytesPerFire"] for a in ("maui", "controls", "direct")]
        lines.append(f"| {n} | {maui['microsPerFire']:.1f} | {cells[0]} | {cells[1]} | {b[0]:.0f}, {b[1]:.0f}, {b[2]:.0f} | {'✅' if passed else '❌'} |")
    # The ceiling is relative (spec 905 §3.12.7): the unanimated fling's own worst frame plus 5 ms, measured in the run,
    # over the frames without a garbage collection in either arm (round 3: where a collection lands set the maxima);
    # the frames with one are reported, and the enter fades' allocation is gated instead (<= 3% over the arm without).
    lines += ["", "## Fling, 3 s (enter fades: <= 2 long frames/s more; no frame without a collection longer than the plain-MAUI "
              "fade's (or, without that control, the unanimated fling's) longest such frame + 5 ms; allocation ratio <= the plain "
              "fade's + 0.03 (or 1.03))", "",
              "| registry | long frames without | with enter fades | extra per second | longest without, no GC (all) | longest with, no GC (all) | ceiling (ms) | "
              "frames with a GC (without; with) | KB per fling without, with (ratio) | pass |",
              "|---|---|---|---|---|---|---|---|---|---|"]
    # Round 5: with the plain-MAUI control in the run (MAUI's FadeToAsync on the same cells, no Reactor animation), both
    # gates are relative to it: the longest frame without a collection against the control's + 5 ms, and the allocation
    # ratio over the arm without against the control's own ratio + 0.03 — the Controls registry's, where the control's
    # cells are the arm's own (on the direct registry its cells are Controls labels, so its absolute bytes differ).
    controls_none, controls_maui = legs["fling"].get("controls/none"), legs["fling"].get("controls/mauifade")
    maui_ratio = controls_maui["allocatedKb"] / controls_none["allocatedKb"] if controls_maui and controls_none else None
    for registry in ("controls", "direct"):
        none, enter = legs["fling"].get(f"{registry}/none"), legs["fling"].get(f"{registry}/enter")
        # The plain-MAUI control's cells are Controls labels, so it bounds the Controls registry only; the direct registry
        # keeps change 4's bounds (its own arm without fades, 1.03x allocation) — pr-review.
        maui = legs["fling"].get(f"{registry}/mauifade") if registry == "controls" else None
        if none is None or enter is None:
            continue
        extra = (enter["longFrames"] - none["longFrames"]) / 3
        clean = "maxFrameNoGcMs" in none and "maxFrameNoGcMs" in enter
        longest_none = none["maxFrameNoGcMs"] if clean else none["maxFrameMs"]
        longest_enter = enter["maxFrameNoGcMs"] if clean else enter["maxFrameMs"]
        ceiling = (maui["maxFrameNoGcMs"] if maui is not None and clean else longest_none) + 5
        passed = row(f"fling/{registry}/long-frames", (extra, 2)) & row(f"fling/{registry}/longest", (longest_enter, ceiling))
        ratio = None
        if "allocatedKb" in none and "allocatedKb" in enter and none["allocatedKb"] > 0:
            ratio = enter["allocatedKb"] / none["allocatedKb"]
            passed &= row(f"fling/{registry}/allocation", (ratio, maui_ratio + 0.03 if maui_ratio is not None and registry == "controls" else 1.03))
        gc = f"{none.get('gcFrameMs', 'n/a')}; {enter.get('gcFrameMs', 'n/a')}" if clean else "not recorded"
        alloc = f"{none['allocatedKb']:.0f}, {enter['allocatedKb']:.0f} ({ratio:.3f})" if ratio is not None else "not recorded"
        lines.append(f"| {registry} | {none['longFrames']:.0f} | {enter['longFrames']:.0f} | {extra:.2f} | {longest_none:.1f} ({none['maxFrameMs']:.1f}) | "
                     f"{longest_enter:.1f} ({enter['maxFrameMs']:.1f}) | {ceiling:.1f} | {gc} | {alloc} | {'✅' if passed else '❌'} |")
    # The plain-MAUI control (round 5): the same cells faded in by MAUI's FadeToAsync, no Reactor animation.
    controls_arm = [(r, legs["fling"].get(f"{r}/none"), legs["fling"].get(f"{r}/enter"), legs["fling"].get(f"{r}/mauifade")) for r in ("controls", "direct")]
    if any(m is not None for _, _, _, m in controls_arm):
        lines += ["", "### Control: MAUI's own FadeToAsync on the same cells (reported)", "",
                  "| registry | longest no GC: none, Reactor enter, MAUI fade | KB per fling: none, Reactor enter (ratio), MAUI fade (ratio) | frames with a GC: MAUI fade |", "|---|---|---|---|"]
        for registry, none, enter, maui in controls_arm:
            if none is None or enter is None or maui is None:
                continue
            lines.append(f"| {registry} | {none['maxFrameNoGcMs']:.1f}, {enter['maxFrameNoGcMs']:.1f}, {maui['maxFrameNoGcMs']:.1f} | "
                         f"{none['allocatedKb']:.0f}, {enter['allocatedKb']:.0f} ({enter['allocatedKb'] / none['allocatedKb']:.3f}), "
                         f"{maui['allocatedKb']:.0f} ({maui['allocatedKb'] / none['allocatedKb']:.3f}) | {maui.get('gcFrameMs')} |")
    # The per-host budget is bounded by MAUI's own abort (spec 905 §3.12.7): max(25 us, 1.25x the abort4 control's cost
    # per host) at the median and max(50 us, 1.25x) at p95, both from the same run.
    control = legs["cell"].get("maui/abort4")
    host50 = max(25, 1.25 * control["p50"] / 4) if control else 25
    host95 = max(50, 1.25 * control["p95"] / 4) if control else 50
    lines += ["", "## Cell rebind and retirement with 4 tweens in flight (added over the idle cell)", "",
              f"Per animated host budget: p50 <= {host50:.1f} us, p95 <= {host95:.1f} us"
              + (" (max of 25/50 us and 1.25x MAUI's abort per host)" if control else " (no abort control in this run: 25/50 us)") + "; per cell 250/500 us.", "",
              "| registry/operation | idle p50/p95 (us) | in flight p50/p95 (us) | added per cell p50/p95 (us) | per animated host p50/p95 (us) | in flight p99/max (us) | pass |",
              "|---|---|---|---|---|---|---|"]
    for registry in ("controls", "direct"):
        for op in ("rebind", "retire"):
            idle, inflight = legs["cell"].get(f"{registry}/idle-{op}"), legs["cell"].get(f"{registry}/inflight-{op}")
            if idle is None or inflight is None:
                continue
            add50, add95 = inflight["p50"] - idle["p50"], inflight["p95"] - idle["p95"]
            passed = row(f"cell/{registry}/{op}/per-cell", (add50, 250), (add95, 500)) & row(f"cell/{registry}/{op}/per-host", (add50 / 4, host50), (add95 / 4, host95))
            lines.append(f"| {registry}/{op} | {idle['p50']:.0f}/{idle['p95']:.0f} | {inflight['p50']:.0f}/{inflight['p95']:.0f} | {add50:.0f}/{add95:.0f} | "
                         f"{add50 / 4:.1f}/{add95 / 4:.1f} | {inflight['p99']:.0f}/{inflight['max']:.0f} | {'✅' if passed else '❌'} |")
    if control is not None:
        lines += ["", f"Control: MAUI's own AbortAnimation of 4 running animations on plain views costs p50 {control['p50']:.0f} us, p95 "
                  f"{control['p95']:.0f} us (p99 {control['p99']:.0f}, max {control['max']:.0f}): the in-flight arms pay it before any Reactor code.", ""]
    lines += ["", "## The unanimated cell's rebind (force-establish only) against its plain render", "",
              "| registry | render p50 (us) | render2 p50 (control) | rebind p50 | rebind/render - 1 | tolerance max(3%, 2 s) | pass |", "|---|---|---|---|---|---|---|"]
    for registry in ("controls", "direct"):
        render, render2, rebind = (legs["cell"].get(f"{registry}/{k}") for k in ("plain-render", "plain-render2", "plain-rebind"))
        if render is None or render2 is None or rebind is None:
            continue
        s = abs(render2["p50"] / render["p50"] - 1)
        tolerance = max(0.03, 2 * s)
        effect = rebind["p50"] / render["p50"] - 1
        passed = row(f"cell/{registry}/unanimated-rebind", (1 + effect, 1 + tolerance))
        lines.append(f"| {registry} | {render['p50']:.0f} | {render2['p50']:.0f} | {rebind['p50']:.0f} | {100 * effect:+.1f}% | {100 * tolerance:.1f}% | {'✅' if passed else '❌'} |")
    # Every expected row must be there: a leg that didn't run (a truncated run) fails rather than passing by omission.
    present = {r["metric"] for r in rows}
    for metric in EXPECTED_ANIM_ROWS:
        if metric not in present:
            rows.append(dict(metric=metric, effect=float("inf"), passes=False, baselineVsBaseline=True))
            lines.append(f"- **missing:** {metric}")
    ok = all(r["passes"] for r in rows)
    lines += ["", f"**Premise 8 (animations): {'passes' if ok else 'FAILS'}.** Two runs combine under rule 1 with --combine on their .gate.json.", ""]
    Path(path).with_suffix(".gate.json").write_text(json.dumps(dict(rows=rows, gatePasses=ok), indent=1), encoding="utf-8")
    return "\n".join(lines), ok


def combine(first, second):
    """Rule 1 (spec 905 §2.14): a metric fails only if it misses in both independent runs; the same for the
    baseline-vs-baseline control. The positive control must fail the gate in each run."""
    a, b = json.loads(Path(first).read_text()), json.loads(Path(second).read_text())
    second_rows = {r["metric"]: r for r in b["rows"]}
    first_rows = {r["metric"]: r for r in a["rows"]}
    missing = dict(effect=float("inf"), passes=False, baselineVsBaseline=True)
    lines = [f"# Rule 1: {Path(first).name} and {Path(second).name}", "",
             "| metric | run 1 | run 2 | candidate | B vs B (run 1, run 2) | verdict |", "|---|---|---|---|---|---|"]
    ok = True
    # A metric either run lacks (a truncated run) counts as a miss in that run.
    for metric in list(first_rows) + [m for m in second_rows if m not in first_rows]:
        r = first_rows.get(metric) or dict(missing, metric=metric)
        r2 = second_rows.get(metric) or dict(missing, metric=metric)
        if r["passes"] and r2["passes"] and r["baselineVsBaseline"] and r2["baselineVsBaseline"]:
            continue
        candidate_fails = not r["passes"] and not r2["passes"]
        control_fails = not r["baselineVsBaseline"] and not r2["baselineVsBaseline"]
        ok &= not candidate_fails and not control_fails
        fmt = (lambda x: f"{x:.2f}x") if r["metric"].startswith(("switch/", "resolver/")) else (lambda x: f"{x:+.1%}")
        lines.append(f"| {r['metric']} | {fmt(r['effect'])}{'' if r['passes'] else ' ✗'} | {fmt(r2['effect'])}{'' if r2['passes'] else ' ✗'} | "
                     f"{'repeated miss ❌' if candidate_fails else 'single miss' if not (r['passes'] and r2['passes']) else 'pass'} | {'✗' if not r['baselineVsBaseline'] else '✓'}, {'✗' if not r2['baselineVsBaseline'] else '✓'} | "
                     f"{'❌' if candidate_fails or control_fails else '✅'} |")
    # A run with no positive control (the look leg's) shows no power: n/a, never a pass by default.
    pa, pb = a.get("injectedFails"), b.get("injectedFails")
    positive = None if pa is None or pb is None else pa and pb
    if positive is not None:
        ok &= positive
    unproven = sorted(set(a.get("unprovenPower", [])) | set(b.get("unprovenPower", [])))
    lines += ["", f"positive control fails the gate adequately on every reachable metric in both runs: "
              f"{'n/a (no positive control in these runs)' if positive is None else positive}"
              + (f"; unproven power: {', '.join(unproven)}" if unproven else ""),
              f"verdict under rule 1: {'pass' if ok else 'FAIL'}"]
    return "\n".join(lines) + "\n", ok


def summarize_desktop(path):
    """Spec 906 §7.7 premise 7 (spec 908 PF6 on Windows): the desktop mode's gated rows, one run."""
    rows = {}
    for line in Path(path).read_text(encoding="utf-8").splitlines():
        record = json.loads(line)
        if record.get("kind") == "RESULT":
            rows[f"{record['leg']}/{record['key']}"] = record["summary"]
    lines = [f"# {Path(path).stem}: premise 7 (desktop)", ""]
    gates = {}
    if (r := rows.get("menubar/replacement")) is not None:
        lines.append(f"- menu-bar replacement: Reactor {r['reactorMs']:.2f} ms, {r['reactorBytes']:.0f} B against the hand-built MAUI "
                     f"comparator's {r['mauiMs']:.2f} ms, {r['mauiBytes']:.0f} B; bounds {r['timeBound']:.2f} ms, {r['bytesBound']:.0f} B; "
                     f"time {'pass' if r['passTime'] else 'FAIL'}, bytes {'pass' if r['passBytes'] else 'FAIL'}")
        gates["menubar/time"] = r["passTime"]
        gates["menubar/bytes"] = r["passBytes"]
    if (r := rows.get("menubar/equal")) is not None:
        lines.append(f"- an equal render: {r['equalBytes']:.0f} B, the counter's floor {r['floor']:.0f} B: {'pass' if r['pass'] else 'FAIL'}")
        gates["menubar/equal"] = r["pass"]
    if (r := rows.get("contextmenu/presentation")) is not None:
        lines.append(f"- context-menu presentation: {json.dumps(r)}")
    if (r := rows.get("order/reverse200")) is not None:
        lines.append(f"- keyboard order, 200 reversed (reported): owned {r['owned']}, writes {r['writes']:.0f} "
                     f"(bound {r['bound']}), recompute {r['recomputeMs']:.2f} ms")
        gates["order/writes"] = r["passWrites"]
        if "nativeWrites" in r:
            lines.append(f"- keyboard order on endpoints (spec 908 WK1, reported): {r['nativeWrites']} writes")
    if (r := rows.get("titlebar/portal")) is not None:
        # Spec 908 PF6: an exact count; any write in an equal render fails.
        lines.append(f"- title-bar portal (spec 908 PF6): installed {r['installed']}, an equal render's native writes {r['equalWrites']} "
                     f"(gated exactly: 0), a changed title's {r['changedWrites']}: {'pass' if r['pass'] else 'FAIL'}")
        gates["titlebar/equal"] = r["pass"]
    if (r := rows.get("window/open")) is not None:
        open_ms = r['openToFirstRenderMs']
        lines.append(f"- a second window's open-to-first-render (spec 908 PF6, reported): "
                     f"{'no window rendered' if open_ms is None else f'{open_ms:.1f} ms'} over {r['samples']} opens")
    if "menubar/time" not in gates:
        lines.append("- the menu-bar rows are missing: the run is incomplete")
        gates["menubar/missing"] = False
    return lines, gates


def main():
    if len(sys.argv) == 4 and sys.argv[1] == "--combine-desktop":
        # Rule 1: a row fails only when it misses in both runs.
        (l1, g1), (l2, g2) = summarize_desktop(sys.argv[2]), summarize_desktop(sys.argv[3])
        failed = [k for k in sorted(set(g1) | set(g2)) if not g1.get(k, False) and not g2.get(k, False)]
        print("\n".join(l1 + [""] + l2 + ["", f"verdict under rule 1: {'FAIL: ' + ', '.join(failed) if failed else 'pass'}"]))
        return 1 if failed else 0
    if len(sys.argv) == 3 and sys.argv[1] == "--desktop":
        lines, gates = summarize_desktop(sys.argv[2])
        print("\n".join(lines))
        return 0 if all(gates.values()) else 1
    if len(sys.argv) == 4 and sys.argv[1] == "--combine":
        text, ok = combine(sys.argv[2], sys.argv[3])
        print(text)
        return 0 if ok else 1
    if len(sys.argv) == 3 and sys.argv[1] == "--reanalyze":
        # An earlier run's samples, analyzed again by this script; written beside its summary, which is kept.
        run = Path(sys.argv[2])
        earlier = json.loads((run / "summary.json").read_text())
        warmups, pairs = earlier.get("warmups", 2), earlier.get("pairs", 9)
        quads = [{arm: read(run / "runs" / f"{index:02d}-{arm}.jsonl") for arm in ("B", "C", "B2", "X")}
                 for index in range(warmups, warmups + pairs)]
        summary = analyze(quads, focused=bool(earlier.get("scenarios")))
        summary.update({k: earlier[k] for k in ("scenarios", "platform", "device", "pairs", "warmups", "injectNs", "injectBytes") if k in earlier})
        (run / "summary.reanalyzed.json").write_text(json.dumps(summary, indent=1), encoding="utf-8")
        text = markdown(earlier.get("platform", run.name), summary, pairs)
        (run / "summary.reanalyzed.md").write_text(text, encoding="utf-8")
        print(text)
        return 0 if summary["gatePasses"] else 1
    if len(sys.argv) == 3 and sys.argv[1] == "--anim":
        text, ok = summarize_anim(sys.argv[2])
        Path(sys.argv[2]).with_suffix(".gate.md").write_text(text, encoding="utf-8")
        print(text)
        return 0 if ok else 1
    if len(sys.argv) == 3 and sys.argv[1] == "--look":
        text, ok = summarize_look(sys.argv[2])
        Path(sys.argv[2]).with_suffix(".gate.md").write_text(text, encoding="utf-8")
        print(text)
        return 0 if ok else 1
    if len(sys.argv) == 3 and sys.argv[1] == "--mixed":
        summary = analyze_mixed(sys.argv[2])
        text = markdown(f"{Path(sys.argv[2]).stem} (premise 7, C = mixed, X = heavier)", summary, summary["iterations"])
        text += "\n| scenario | native operations (mixed) | equal to all-Controls | max inserts at one index |\n|---|---|---|---|\n"
        text += "".join(f"| {s} | {o['mixed']} | {'✅' if o['equal'] else '❌'} | {o['maxInsertsAtOneIndex']} |\n" for s, o in summary["operations"].items())
        out = Path(sys.argv[2]).with_suffix(".gate.md")
        out.write_text(text, encoding="utf-8")
        Path(sys.argv[2]).with_suffix(".gate.json").write_text(json.dumps(summary, indent=1), encoding="utf-8")
        print(text)
        return 0 if summary["gatePasses"] else 1
    parser = argparse.ArgumentParser()
    parser.add_argument("platform")
    parser.add_argument("device", nargs="?")
    parser.add_argument("--baseline", required=True)
    parser.add_argument("--pairs", type=int, default=9)
    parser.add_argument("--warmups", type=int, default=2)
    parser.add_argument("--inner-warmup", type=int, default=1)
    parser.add_argument("--inner-measured", type=int, default=1)
    parser.add_argument("--short-repeat", type=int, default=3)
    parser.add_argument("--inject-ns", type=int, default=200000)
    parser.add_argument("--inject-bytes", type=int, default=3072)
    parser.add_argument("--analyze-only", action="store_true")
    # A focused leg: only these scenarios (comma-separated), on both builds, e.g. --scenarios UpdateOne with an
    # injection sized for it (--inject-ns 2000 --inject-bytes 16). Its runs go to their own folder.
    parser.add_argument("--scenarios")
    args = parser.parse_args()
    out_dir = ROOT / "artifacts/maui-bench/paired" / (args.platform + (f"-{args.device}" if args.device else "")
                                                     + (f"-{args.scenarios.replace(',', '+')}" if args.scenarios else ""))
    (out_dir / "runs").mkdir(parents=True, exist_ok=True)
    total = args.warmups + args.pairs
    if not args.analyze_only:
        built = set()
        for index in range(total):
            for arm in ORDERS[index % len(ORDERS)]:
                app = "B" if arm.startswith("B") else "C"
                print(f"quadruplet {index + 1}/{total}: {arm}", flush=True)
                launch(args, arm, out_dir, index, build=app not in built)
                built.add(app)
    quads = [{arm: read(out_dir / "runs" / f"{index:02d}-{arm}.jsonl") for arm in ("B", "C", "B2", "X")}
             for index in range(args.warmups, total)]
    summary = analyze(quads, focused=bool(args.scenarios))
    summary.update(scenarios=args.scenarios, platform=args.platform, device=args.device, pairs=args.pairs, warmups=args.warmups,
                   injectNs=args.inject_ns, injectBytes=args.inject_bytes)
    (out_dir / "summary.json").write_text(json.dumps(summary, indent=1), encoding="utf-8")
    (out_dir / "summary.md").write_text(markdown(args.platform, summary, args.pairs), encoding="utf-8")
    print(markdown(args.platform, summary, args.pairs))
    return 0 if summary["gatePasses"] else 1


if __name__ == "__main__":
    sys.exit(main())
