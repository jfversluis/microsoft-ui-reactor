#!/usr/bin/env python3
"""Spec 071 §2.14 premise 6 (i): the paired, noise-calibrated gate between a baseline build and the candidate.

    tests/Reactor.Maui.Benchmark/paired.py <platform> [device] --baseline <worktree> [--pairs 9] [--warmups 2]
        [--inject-ns 60000] [--inject-bytes 2048]

Builds the baseline worktree's benchmark under its own application id and this tree's, then launches them
(without rebuilding) in rotated quadruplets of the four arms
    B   the baseline,
    C   the candidate,
    B2  the baseline again (the calibration and the baseline-vs-baseline control),
    X   the candidate with injected overhead in its projection path (the positive control),
each launch running the default renderers benchmark (both registries, four scenarios, 1,000 rows).

For every metric (scenario x registry x render/layout/allocations), with r_i the ratio within quadruplet i:
    effect  = median_i(C/B - 1)
    noise s = median_i |B2/B - 1|
    T       = max(3%, 2 s)                                  the tolerance
    pass    = effect <= T                                   (an improvement always passes)
    B vs B  = cross-validated: T from the odd quadruplets must pass the even ones' median(B2/B - 1), and
              the reverse, so the negative control is not the calibration data testing itself
    X       = median_i(X/B2 - 1) must exceed T, and the injection is adequate only where it reaches 3 T + s.
The gate passes only if every metric passes, B vs B passes everywhere, and X fails the gate.
Writes artifacts/maui-bench/paired/<platform>/{runs/*.jsonl, summary.json, summary.md}.
"""
import argparse
import json
import os
import statistics
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
CANDIDATE_ID = "com.microsoft.reactor.maui.benchmark"
BASELINE_ID = "com.microsoft.reactor.maui.benchmark.base"
ORDERS = [["B", "C", "B2", "X"], ["C", "B2", "X", "B"], ["B2", "X", "B", "C"], ["X", "B", "C", "B2"]]
METRICS = {"render": "RenderMs", "layout": "LayoutMs", "alloc": "AllocatedKB"}


def launch(args, arm, out_dir, index, build):
    worktree = Path(args.baseline).resolve() if arm.startswith("B") else ROOT
    env = dict(os.environ, NuGetAudit="false", REACTOR_BENCH_WARMUP=str(args.inner_warmup),
               REACTOR_BENCH_MEASURED=str(args.inner_measured), REACTOR_BENCH_MODE="",
               REACTOR_BENCH_APP_ID=BASELINE_ID if arm.startswith("B") else CANDIDATE_ID,
               REACTOR_BENCH_NAME=f"paired-{args.platform}", REACTOR_BENCH_INJECT_NS="", REACTOR_BENCH_INJECT_BYTES="")
    if arm == "X":
        env.update(REACTOR_BENCH_INJECT_NS=str(args.inject_ns), REACTOR_BENCH_INJECT_BYTES=str(args.inject_bytes))
    if not build:
        env["REACTOR_BENCH_NO_BUILD"] = "1"
    command = [str(worktree / "tests/Reactor.Maui.Benchmark/run.sh"), args.platform] + ([args.device] if args.device else [])
    for attempt in range(2):
        result = subprocess.run(command, env=env, cwd=worktree, capture_output=True, text=True)
        produced = worktree / "artifacts/maui-bench" / f"paired-{args.platform}.jsonl"
        if result.returncode == 0 and produced.exists():
            target = out_dir / "runs" / f"{index:02d}-{arm}.jsonl"
            target.write_text(produced.read_text())
            return target
        print(f"  {arm} launch failed (attempt {attempt + 1}):\n{result.stdout[-2000:]}\n{result.stderr[-2000:]}", flush=True)
    sys.exit(f"{arm} failed twice")


def read(path):
    values = {}
    for line in Path(path).read_text().splitlines():
        record = json.loads(line)
        if record.get("kind") != "RESULT":
            continue
        for registry in ("controls", "direct"):
            for metric, field in METRICS.items():
                values[f"{record['scenario']}/{registry}/{metric}"] = record[registry][field]
    return values


def ratios(quads, a, b, key):
    return [q[a][key] / q[b][key] - 1 for q in quads]


def analyze(quads):
    keys = sorted(quads[0]["B"].keys())
    rows, gate, negative, positive = [], True, True, False
    for key in keys:
        effect = statistics.median(ratios(quads, "C", "B", key))
        calibration = ratios(quads, "B2", "B", key)
        noise = statistics.median(abs(r) for r in calibration)
        tolerance = max(0.03, 2 * noise)
        odd, even = quads[0::2], quads[1::2]
        def holds(train, test):
            t = max(0.03, 2 * statistics.median(abs(r) for r in ratios(train, "B2", "B", key)))
            return statistics.median(ratios(test, "B2", "B", key)) <= t
        bvb = len(quads) >= 2 and holds(odd, even) and holds(even, odd)
        injected = statistics.median(ratios(quads, "X", "B2", key))
        rows.append(dict(metric=key, effect=effect, noise=noise, tolerance=tolerance, passes=effect <= tolerance,
                         baselineVsBaseline=bvb, injected=injected, injectedFails=injected > tolerance,
                         injectionAdequate=injected >= 3 * tolerance + noise))
        gate &= effect <= tolerance
        negative &= bvb
        positive |= injected > tolerance
    return dict(rows=rows, candidatePasses=gate, baselineVsBaselinePasses=negative, injectedFails=positive,
                gatePasses=gate and negative and positive)


def markdown(platform, summary, pairs):
    lines = [f"# Premise 6 (i) on {platform}: {pairs} quadruplets", "",
             f"candidate passes: {summary['candidatePasses']}; B vs B passes: {summary['baselineVsBaselinePasses']}; "
             f"X fails: {summary['injectedFails']}; gate: {summary['gatePasses']}", "",
             "| metric | C vs B | noise s | T | pass | B vs B | X vs B2 | X ≥ 3T+s |", "|---|---|---|---|---|---|---|---|"]
    for r in summary["rows"]:
        lines.append(f"| {r['metric']} | {r['effect']:+.1%} | {r['noise']:.1%} | {r['tolerance']:.1%} | {'✅' if r['passes'] else '❌'} | "
                     f"{'✅' if r['baselineVsBaseline'] else '❌'} | {r['injected']:+.1%} | {'yes' if r['injectionAdequate'] else 'no'} |")
    return "\n".join(lines) + "\n"


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("platform")
    parser.add_argument("device", nargs="?")
    parser.add_argument("--baseline", required=True)
    parser.add_argument("--pairs", type=int, default=9)
    parser.add_argument("--warmups", type=int, default=2)
    parser.add_argument("--inner-warmup", type=int, default=1)
    parser.add_argument("--inner-measured", type=int, default=1)
    parser.add_argument("--inject-ns", type=int, default=60000)
    parser.add_argument("--inject-bytes", type=int, default=2048)
    parser.add_argument("--analyze-only", action="store_true")
    args = parser.parse_args()
    out_dir = ROOT / "artifacts/maui-bench/paired" / (args.platform + (f"-{args.device}" if args.device else ""))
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
    summary = analyze(quads)
    summary.update(platform=args.platform, device=args.device, pairs=args.pairs, warmups=args.warmups,
                   injectNs=args.inject_ns, injectBytes=args.inject_bytes)
    (out_dir / "summary.json").write_text(json.dumps(summary, indent=1))
    (out_dir / "summary.md").write_text(markdown(args.platform, summary, args.pairs))
    print(markdown(args.platform, summary, args.pairs))
    return 0 if summary["gatePasses"] else 1


if __name__ == "__main__":
    sys.exit(main())
