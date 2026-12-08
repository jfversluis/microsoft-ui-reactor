"""Checks paired.py's analysis on synthetic samples: python3 -m unittest test_paired (from this folder)."""
import json
import tempfile
import unittest
from pathlib import Path

import paired

KEYS = ["Mount/direct/render", "Mount/direct/alloc", "Mount/direct/layout", "UpdateAll/direct/render",
        "UpdateOne/direct/render"]


def quads(x_over, n=9):
    """B, C and B2 equal (with a little noise); X above B2 by x_over[key] on each key."""
    out = []
    for i in range(n):
        noise = 1 + (0.004 if i % 2 else -0.004)
        base = {k: 100.0 for k in KEYS}
        out.append(dict(B=base, C=dict(base), B2={k: v * noise for k, v in base.items()},
                        X={k: v * noise * (1 + x_over.get(k, 0.0)) for k, v in base.items()}))
    return out


class PositiveControl(unittest.TestCase):
    def test_every_reachable_metric_must_fail_adequately(self):
        # One metric far over T used to satisfy the control; the others show no power.
        summary = paired.analyze(quads({"Mount/direct/render": 1.0}))
        self.assertFalse(summary["injectedFails"])
        self.assertIn("Mount/direct/alloc", summary["positiveMisses"])
        self.assertIn("UpdateAll/direct/render", summary["positiveMisses"])
        self.assertFalse(summary["gatePasses"])

    def test_adequate_everywhere_reachable_passes_and_lists_the_unreachable(self):
        summary = paired.analyze(quads({"Mount/direct/render": 1.0, "Mount/direct/alloc": 1.0, "UpdateAll/direct/render": 1.0}))
        self.assertTrue(summary["injectedFails"])
        self.assertEqual(summary["positiveMisses"], [])
        self.assertEqual(sorted(summary["unprovenPower"]), ["Mount/direct/layout", "UpdateOne/direct/render"])

    def test_a_focused_run_counts_updateone_as_reachable(self):
        # A focused UpdateOne leg sizes the injection for it, so its render must show power there.
        x = {"Mount/direct/render": 1.0, "Mount/direct/alloc": 1.0, "UpdateAll/direct/render": 1.0}
        summary = paired.analyze(quads(x), focused=True)
        self.assertEqual(summary["positiveMisses"], ["UpdateOne/direct/render"])
        self.assertEqual(summary["unprovenPower"], ["Mount/direct/layout"])
        self.assertTrue(paired.analyze(quads(dict(x, **{"UpdateOne/direct/render": 1.0})), focused=True)["injectedFails"])

    def test_exceeding_t_without_adequacy_is_not_power(self):
        # 5% over a 3% tolerance fails the gate but is short of 3T + s.
        summary = paired.analyze(quads({"Mount/direct/render": 1.0, "Mount/direct/alloc": 0.05, "UpdateAll/direct/render": 1.0}))
        self.assertEqual(summary["positiveMisses"], ["Mount/direct/alloc"])


class Validity(unittest.TestCase):
    """Spec 908 PF3/PF4: zero is a real allocation; impossible values are rejected; a zero baseline is compared absolutely."""

    def write(self, folder, values):
        path = Path(folder) / "run.jsonl"
        record = {"kind": "RESULT", "scenario": "Mount"}
        for registry in ("controls", "direct"):
            record[registry] = {"RenderMs": values.get("render", 10.0), "LayoutMs": values.get("layout", 5.0), "AllocatedKB": values.get("alloc", 0.0)}
        path.write_text(json.dumps(record) + "\n")
        return path

    def test_a_zero_allocation_is_valid_and_a_zero_time_is_not(self):
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            self.assertEqual(paired.read(self.write(folder, {"alloc": 0.0}))["Mount/direct/alloc"], 0.0)
            for bad in ({"render": 0.0}, {"alloc": -1.0}, {"layout": float("nan")}, {"render": float("inf")}):
                with self.assertRaises(paired.InvalidSample):
                    paired.read(self.write(folder, bad))

    def test_a_zero_baseline_is_gated_absolutely_and_any_added_allocation_fails(self):
        def zero(c_alloc, x_alloc):
            out = []
            for _ in range(9):
                base = {"Mount/direct/alloc": 0.0, "Mount/direct/render": 100.0}
                out.append(dict(B=base, C={**base, "Mount/direct/alloc": c_alloc}, B2=dict(base),
                                X={"Mount/direct/alloc": x_alloc, "Mount/direct/render": 300.0}))
            return out
        clean = {r["metric"]: r for r in paired.analyze(zero(0.0, 3.0))["rows"]}["Mount/direct/alloc"]
        self.assertTrue(clean["absolute"] and clean["passes"] and clean["injectedFails"])
        leaking = {r["metric"]: r for r in paired.analyze(zero(0.5, 3.0))["rows"]}["Mount/direct/alloc"]
        self.assertFalse(leaking["passes"])


class Combine(unittest.TestCase):
    def write(self, folder, name, data):
        path = Path(folder) / name
        path.write_text(json.dumps(data))
        return str(path)

    def test_a_missing_positive_control_is_not_a_pass(self):
        rows = [dict(metric="controls/Mount/render", effect=0.0, passes=True, baselineVsBaseline=True)]
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            a = self.write(folder, "a.gate.json", dict(rows=rows, gatePasses=True))
            b = self.write(folder, "b.gate.json", dict(rows=rows, gatePasses=True))
            text, ok = paired.combine(a, b)
        self.assertIn("n/a", text)
        self.assertNotIn("in both runs: True", text)
        self.assertTrue(ok)

    def test_a_failed_positive_control_fails_the_verdict(self):
        rows = [dict(metric="Mount/direct/render", effect=0.0, passes=True, baselineVsBaseline=True)]
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            a = self.write(folder, "a.json", dict(rows=rows, injectedFails=True))
            b = self.write(folder, "b.json", dict(rows=rows, injectedFails=False))
            _, ok = paired.combine(a, b)
        self.assertFalse(ok)


class LookLayout(unittest.TestCase):
    def test_the_styled_layout_is_gated(self):
        def summary(render, layout):
            return dict(renderMs=render, layoutMs=layout, samples=[f"{render}+{layout}/1000KB"])
        records = [dict(kind="RESULT", leg="shape", styledHosts=3000)]
        for arm, layout in (("literal", 40.0), ("literal2", 40.0), ("styled", 60.0)):
            records.append(dict(kind="RESULT", leg="styled", key=f"direct/UpdateAll/{arm}", summary=summary(20.0, layout)))
        for arm in ("maui", "controls", "direct"):
            records.append(dict(kind="RESULT", leg="switch", key=arm, medianMs=10.0))
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            path = Path(folder) / "x-look.jsonl"
            path.write_text("\n".join(json.dumps(r) for r in records))
            text, ok = paired.summarize_look(str(path))
            gate = json.loads(path.with_suffix(".gate.json").read_text())
        self.assertFalse(ok)
        self.assertIn("direct/UpdateAll/layout", [r["metric"] for r in gate["rows"] if not r["passes"]])


def complete(records):
    """Adds a passing record for every anim leg the test didn't set, so a gate judges only what the test is about."""
    have = {(r["leg"], r["key"]) for r in records}
    cell = lambda p50: dict(p50=p50, p95=p50 * 1.5, p99=p50 * 2, max=p50 * 3)
    base = [("tick", f"{n}/{a}", dict(microsPerFire=10, bytesPerFire=0)) for n in (1, 10, 100, 300) for a in ("maui", "controls", "direct")]
    base += [("fling", f"{r}/{a}", dict(longFrames=3, maxFrameMs=40, maxFrameNoGcMs=40, gcFrameMs=[], allocatedKb=1000, nominalMs=16.7))
             for r in ("controls", "direct") for a in ("none", "enter")]
    base += [("cell", f"{r}/{k}", cell(100)) for r in ("controls", "direct")
             for k in ("idle-rebind", "inflight-rebind", "idle-retire", "inflight-retire", "plain-render", "plain-render2", "plain-rebind")]
    return records + [dict(kind="RESULT", leg=leg, key=key, summary=summary) for leg, key, summary in base if (leg, key) not in have]


class AnimBudgets(unittest.TestCase):
    """Spec 905 §3.12.7's restated budgets: each one still fails the case it exists for (the positive control)."""

    @staticmethod
    def cell(p50, p95):
        return dict(p50=p50, p95=p95, p99=p95, max=p95)

    def gate(self, fling_none_max, fling_enter_max, inflight_add_p50, abort4_p50=None, enter_long_frames=3):
        records = [dict(kind="RESULT", leg="fling", key=f"{r}/{arm}", summary=dict(longFrames=n, maxFrameMs=m, nominalMs=16.7, allocatedKb=1000))
                   for r in ("controls", "direct") for arm, m, n in (("none", fling_none_max, 3), ("enter", fling_enter_max, enter_long_frames))]
        for r in ("controls", "direct"):
            records.append(dict(kind="RESULT", leg="cell", key=f"{r}/idle-rebind", summary=self.cell(100, 150)))
            records.append(dict(kind="RESULT", leg="cell", key=f"{r}/inflight-rebind", summary=self.cell(100 + inflight_add_p50, 150 + inflight_add_p50)))
        if abort4_p50 is not None:
            records.append(dict(kind="RESULT", leg="cell", key="maui/abort4", summary=self.cell(abort4_p50, abort4_p50 * 1.4)))
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            path = Path(folder) / "x-anim.jsonl"
            path.write_text("\n".join(json.dumps(r) for r in complete(records)))
            _, ok = paired.summarize_anim(str(path))
            gate = json.loads(path.with_suffix(".gate.json").read_text())
        return ok, {r["metric"]: r["passes"] for r in gate["rows"]}

    def test_the_fling_ceiling_is_the_unanimated_longest_plus_5_ms(self):
        ok, rows = self.gate(fling_none_max=290, fling_enter_max=294, inflight_add_p50=40)
        self.assertTrue(ok)  # far over the old 50 ms, within the control's own worst frame + 5
        ok, rows = self.gate(fling_none_max=54, fling_enter_max=63, inflight_add_p50=40)
        self.assertFalse(ok)
        self.assertFalse(rows["fling/direct/longest"])
        _, rows = self.gate(fling_none_max=54, fling_enter_max=54, inflight_add_p50=40, enter_long_frames=3 + 7)
        self.assertFalse(rows["fling/direct/long-frames"])  # 7 more in 3 s: over 2 per second

    def test_the_per_host_budget_is_bounded_by_mauis_own_abort(self):
        _, rows = self.gate(40, 40, inflight_add_p50=4 * 50, abort4_p50=188)  # 50 us per host <= 1.25 x 47
        self.assertTrue(rows["cell/controls/rebind/per-host"])
        _, rows = self.gate(40, 40, inflight_add_p50=4 * 50, abort4_p50=40)  # a cheap abort: the 25 us floor applies
        self.assertFalse(rows["cell/controls/rebind/per-host"])
        _, rows = self.gate(40, 40, inflight_add_p50=4 * 50)  # no control: the floor
        self.assertFalse(rows["cell/controls/rebind/per-host"])

    def fling(self, none, enter):
        records = [dict(kind="RESULT", leg="fling", key=f"direct/{arm}", summary=dict(longFrames=3, nominalMs=16.7, **m))
                   for arm, m in (("none", none), ("enter", enter))]
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            path = Path(folder) / "x-anim.jsonl"
            path.write_text("\n".join(json.dumps(r) for r in complete(records)))
            paired.summarize_anim(str(path))
            gate = json.loads(path.with_suffix(".gate.json").read_text())
        return {r["metric"]: r["passes"] for r in gate["rows"]}

    def test_the_ceiling_skips_frames_with_a_collection_and_allocation_is_gated(self):
        none = dict(maxFrameMs=65, maxFrameNoGcMs=54, gcFrameMs=[65], allocatedKb=12000)
        # The enter arm's longest frame had a collection in it: its longest without one sets the measure.
        rows = self.fling(none, dict(maxFrameMs=88, maxFrameNoGcMs=56, gcFrameMs=[88], allocatedKb=12100))
        self.assertTrue(rows["fling/direct/longest"])
        self.assertTrue(rows["fling/direct/allocation"])
        # Positive controls: a frame without a collection over the ceiling fails; 5% more allocation fails.
        rows = self.fling(none, dict(maxFrameMs=70, maxFrameNoGcMs=70, gcFrameMs=[], allocatedKb=12600))
        self.assertFalse(rows["fling/direct/longest"])
        self.assertFalse(rows["fling/direct/allocation"])

    def test_with_the_plain_maui_fade_both_gates_follow_it(self):
        def records(enter, maui):
            out = []
            for registry in ("controls", "direct"):
                for arm, m in (("none", dict(maxFrameNoGcMs=300, allocatedKb=10000)), ("enter", enter), ("mauifade", maui)):
                    out.append(dict(kind="RESULT", leg="fling", key=f"{registry}/{arm}",
                                    summary=dict(longFrames=3, nominalMs=16.7, maxFrameMs=m["maxFrameNoGcMs"] + 60, gcFrameMs=[m["maxFrameNoGcMs"] + 60], **m)))
            return out
        def gate(enter, maui):
            with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
                path = Path(folder) / "x-anim.jsonl"
                path.write_text("\n".join(json.dumps(r) for r in complete(records(enter, maui))))
                paired.summarize_anim(str(path))
                rows = json.loads(path.with_suffix(".gate.json").read_text())["rows"]
            return {r["metric"]: r["passes"] for r in rows}
        # The plain fade costs as much as ours: over the unanimated arm's bounds, within the control's.
        rows = gate(dict(maxFrameNoGcMs=340, allocatedKb=11500), dict(maxFrameNoGcMs=338, allocatedKb=12000))
        self.assertTrue(rows["fling/controls/longest"] and rows["fling/controls/allocation"])
        # The direct registry keeps its own bounds: the control's cells are Controls labels.
        self.assertFalse(rows["fling/direct/longest"])
        self.assertFalse(rows["fling/direct/allocation"])
        # Positive control: worse than the plain fade fails both.
        rows = gate(dict(maxFrameNoGcMs=350, allocatedKb=12500), dict(maxFrameNoGcMs=338, allocatedKb=12000))
        self.assertFalse(rows["fling/controls/longest"])
        self.assertFalse(rows["fling/controls/allocation"])

    def test_a_missing_row_fails_and_a_truncated_first_run_fails_the_combination(self):
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            full = Path(folder) / "full-anim.jsonl"
            full.write_text("\n".join(json.dumps(r) for r in complete([])))
            _, ok = paired.summarize_anim(str(full))
            self.assertTrue(ok)
            truncated = Path(folder) / "cut-anim.jsonl"
            truncated.write_text("\n".join(json.dumps(r) for r in complete([]) if r["leg"] != "cell"))
            _, ok = paired.summarize_anim(str(truncated))
            self.assertFalse(ok)
            # The truncated run first: its missing rows fail in both orders' iteration.
            text, ok = paired.combine(str(truncated.with_suffix(".gate.json")), str(full.with_suffix(".gate.json")))
            self.assertTrue(ok, "a metric missing from one run only is a single miss")
            text, ok = paired.combine(str(truncated.with_suffix(".gate.json")), str(truncated.with_suffix(".gate.json")))
            self.assertFalse(ok)
            # A first run that lacks rows the second has: those rows are still judged.
            gate = json.loads(full.with_suffix(".gate.json").read_text())
            gate["rows"] = [r for r in gate["rows"] if not r["metric"].startswith("cell/")]
            first = Path(folder) / "first.gate.json"
            first.write_text(json.dumps(gate))
            second = json.loads(full.with_suffix(".gate.json").read_text())
            for r in second["rows"]:
                if r["metric"].startswith("cell/"):
                    r["passes"] = False
            last = Path(folder) / "second.gate.json"
            last.write_text(json.dumps(second))
            _, ok = paired.combine(str(first), str(last))
            self.assertFalse(ok)

    def test_two_anim_runs_combine_under_rule_1(self):
        with tempfile.TemporaryDirectory(dir=Path(__file__).parent) as folder:
            def run(name, enter_max):
                path = Path(folder) / f"{name}-anim.jsonl"
                records = [dict(kind="RESULT", leg="fling", key=f"direct/{arm}", summary=dict(longFrames=3, maxFrameMs=m, nominalMs=16.7, allocatedKb=1000))
                           for arm, m in (("none", 54), ("enter", enter_max))]
                path.write_text("\n".join(json.dumps(r) for r in complete(records)))
                paired.summarize_anim(str(path))
                return str(path.with_suffix(".gate.json"))
            self.assertTrue(paired.combine(run("a", 63), run("b", 50))[1])  # a single miss
            self.assertFalse(paired.combine(run("c", 63), run("d", 75))[1])  # a repeated miss


if __name__ == "__main__":
    unittest.main()
